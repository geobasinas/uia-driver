using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using UiaDriver.Interop;

namespace UiaDriver.Uia;

/// <summary>
/// All UIA COM access is serialized through a single dedicated MTA thread.
/// UIA client COM objects are thread-affine in practice; naive multi-threaded access
/// causes cross-process marshalling, massive slowdowns, and reentrancy bugs.
/// Everything that touches IUIAutomation* objects must run inside Run()/RunAsync().
/// </summary>
public sealed class UiaDispatcher : IDisposable
{
    private readonly BlockingCollection<WorkItem> _queue = new(new ConcurrentQueue<WorkItem>());
    private readonly Thread _thread;
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private abstract class WorkItem
    {
        public IUIAutomation Uia = null!;
        public abstract void Execute();
    }

    private sealed class WorkItem<T>(Func<IUIAutomation, T> fn, TaskCompletionSource<T> tcs, CancellationTokenRegistration ctReg) : WorkItem
    {
        public override void Execute()
        {
            try
            {
                if (!tcs.Task.IsCanceled)
                    tcs.TrySetResult(fn(Uia));
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
            finally
            {
                ctReg.Dispose();
            }
        }
    }

    public UiaDispatcher()
    {
        _thread = new Thread(ThreadMain)
        {
            IsBackground = true,
            Name = "uia-dispatcher",
        };
        _thread.Start();
        if (!_ready.Task.Wait(TimeSpan.FromSeconds(10)))
            throw new InvalidOperationException("UIA dispatcher thread failed to initialize");
        if (_ready.Task.IsFaulted)
            throw _ready.Task.Exception!;
    }

    public IUIAutomation? Automation { get; private set; }

    private void ThreadMain()
    {
        try
        {
            var hr = Win32.CoInitializeEx(IntPtr.Zero, Win32.COINIT_MULTITHREADED);
            // S_FALSE (1) means already initialized — fine
            if (hr < 0)
                Marshal.ThrowExceptionForHR(hr);

            var clsid = UiaIds.CLSID_CUIAutomation;
            var iid = typeof(IUIAutomation).GUID;
            hr = Win32.CoCreateInstance(clsid, IntPtr.Zero, Win32.CLSCTX_INPROC_SERVER | Win32.CLSCTX_LOCAL_SERVER, iid, out object comObj);
            if (hr < 0)
                Marshal.ThrowExceptionForHR(hr);

            Automation = (IUIAutomation)comObj;
            _ready.TrySetResult();

            foreach (var item in _queue.GetConsumingEnumerable())
            {
                item.Uia = Automation;
                item.Execute();
            }
        }
        catch (Exception ex)
        {
            _ready.TrySetException(ex);
            // poisoned: fail anything still queued rather than hang callers
            foreach (var item in _queue.GetConsumingEnumerable())
                item.Execute();
        }
        finally
        {
            Win32.CoUninitialize();
        }
    }

    /// <summary>Run a function on the UIA thread. The IUIAutomation instance is passed in.</summary>
    public Task<T> RunAsync<T>(Func<IUIAutomation, T> fn, CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ctReg = ct.CanBeCanceled ? ct.Register(() => tcs.TrySetCanceled(ct)) : default;
        _queue.Add(new WorkItem<T>(fn, tcs, ctReg));
        return tcs.Task;
    }

    public Task RunAsync(Action<IUIAutomation> fn, CancellationToken ct = default) =>
        RunAsync<object?>(uia => { fn(uia); return null; }, ct);

    /// <summary>Synchronous convenience wrapper. Only call from non-UIA threads.</summary>
    public T Run<T>(Func<IUIAutomation, T> fn) => RunAsync(fn).GetAwaiter().GetResult();

    public void Dispose()
    {
        _queue.CompleteAdding();
        // a cross-process call into a hung target can stall the thread forever;
        // don't block shutdown on it — process exit reaps everything
        _thread.Join(TimeSpan.FromSeconds(3));
        _queue.Dispose();
    }
}
