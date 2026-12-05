# uia-driver — agent notes

## Verify commands
- Build: `dotnet build`
- Test: `dotnet test tests/UiaDriver.Tests` (integration tests need an interactive Windows session; they spawn and close their own notepad window. Set UIADRIVER_SKIP_INTEGRATION=1 to skip)
- Publish single-file exe: `dotnet publish src/UiaDriver -c Release` → `src/UiaDriver/bin/Release/net8.0-windows10.0.19041.0/win-x64/publish/uia-driver.exe`
- Manual smoke: start `uia-driver serve` in one shell, then `uia-driver ping` / `uia-driver windows` / `uia-driver snapshot --process notepad` in another

## Hard-won facts (don't relearn these)
- UIA COM interface vtables are positional; if you touch Interop/UiaCom.cs, verify against the SDK uiautomationclient.h. Wrong order = silent corruption.
- All UIA COM access must go through UiaDispatcher (single MTA thread). Never call IUIAutomation* methods from random threads.
- Win11 notepad multiplexes ALL windows into one shared process — pid targeting is ambiguous by design; use hwnd. Never kill notepad processes in tests (the user's windows die too); close individual windows with WM_CLOSE.
- Injected keystrokes are processed at the target's own pace — always settle or use wait.for before verifying typed input.
- .NET 10 SDK templates only offer net10.0; we target net8.0-windows10.0.19041.0 by editing the csproj. Builds fine, no extra installs needed.
- OCR uses DataWriter→DetachBuffer→SoftwareBitmap.CopyFromBuffer path because AsBuffer() extension availability is unreliable in non-packaged apps.
- artifacts/cycle.sh rebuilds+restarts the dev daemon (it locks the DLLs while running, so builds fail if you skip killing it).

## Improvement round lessons (post-v0.1.0)

- NEVER run `dotnet test` while a dev daemon is serving: the fixed pipe name means multiple
  server instances coexist and client connections round-robin between them, producing phantom
  "unknown element id" failures. scripts/kill-daemon.ps1 first.
- Keystroke typing into a background window silently lands in whatever IS foreground. input.type
  with an id now verifies the target window is the actual foreground window and fails loudly
  otherwise. HasKeyboardFocus is NOT proof — elements hold logical focus in background windows.
  Use uia.action setValue for background text entry.
- settled waits count injected input as activity — otherwise they match in the false silence
  before the target processes its input queue.
- win11 notepad restores prior session content asynchronously at startup; tests must poll,
  not fixed-delay.
