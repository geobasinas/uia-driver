# uia-driver

A Windows daemon that lets AI agents control GUI applications through **UI Automation
semantics** instead of pixel clicking. Agents click named elements — buttons, menus,
text fields — so automation keeps working when windows are moved, occluded, or minimized.

- **Compact JSON tree dumps** — a typical app window in tens of KB, not megabytes
- **Action layer over UIA patterns** — invoke, toggle, setValue, select, expand… with raw-input fallback
- **Event-driven wait-for-condition** — element appears/vanishes, property changes, UI settles
- **OCR fallback** — for custom-drawn elements, using the in-box Windows OCR engine (zero dependencies)
- **JSON-RPC over named pipe** — consumable from any language; CLI included for humans and scripts

## Why not pixel clicking

Pixel automation breaks when a window moves, gets occluded, or minimizes. UIA asks the
application for its semantic tree and tells elements what to do — a button click is an
`Invoke()` call on the button, not a mouse event at coordinates. It works on minimized
windows because no pixels are involved at all.

## Building

Requires a .NET SDK that can target .NET 8 (8.x or newer). Everything else restores from NuGet.

```
dotnet build
dotnet test                        # unit + notepad integration tests (interactive session)
dotnet publish src/UiaDriver -c Release
```

The publish output is a **single self-contained `uia-driver.exe`** (~50 MB compressed)
that needs no .NET installation on the target machine.

## Running

```
uia-driver serve                   # foreground daemon
uia-driver install                 # autostart at logon, elevated (Task Scheduler)
```

Elevation matters: raw input injection (typing, mouse) into **administrator** apps only
works when uia-driver itself runs elevated. UIA tree reading and pattern actions work
either way. Run from an elevated shell when installing.

## Quickstart

```
uia-driver windows                                        # what's on screen
uia-driver snapshot --process notepad                     # compact tree dump
uia-driver action invoke --id e12                         # click element from the snapshot
uia-driver type "hello" --id e6                           # type into an element
uia-driver key ctrl+s                                     # key chord
uia-driver wait --process notepad --type exists --name-contains Save
uia-driver ocr-click --process somegame --text "PLAY"     # custom-drawn UIs
```

Typical agent loop: snapshot → pick element id → act → re-snapshot (ids go stale on
purpose when the UI mutates; error `-32001` tells you to re-snapshot).

## Architecture

```
src/UiaDriver/            the daemon + CLI (single exe)
  Server/                 named-pipe JSON-RPC, token auth, user ACL
  Uia/                    all UIA COM interop, serialized through one MTA dispatcher thread
    SnapshotEngine.cs     CacheRequest bulk-fetch: whole tree in few cross-process trips
    ElementStore.cs       generation-tracked ids; loud failure on staleness
  Actions/                UIA pattern executor + SendInput injection
  Wait/                   event-driven condition engine (structure/property UIA events)
  Ocr/                    PrintWindow capture + Windows.Media.Ocr
src/UiaDriver.Protocol/   wire types with source-generated JSON
tests/UiaDriver.Tests/    unit tests + end-to-end notepad automation test
docs/protocol.md          the full JSON-RPC API reference
```

Design decisions worth knowing:

1. **One thread owns UIA.** All COM access is serialized through a dedicated MTA thread.
   Naive multi-threaded UIA access causes cross-process marshalling collapse.
2. **CacheRequest bulk-fetching.** `TreeScope.Subtree` caching pulls the whole tree in a
   small number of cross-process transfers — typically ~60 ms for a full app window,
   versus seconds for naive per-node property reads.
3. **Stale-is-loud.** Element ids are generation-scoped. Mutations invalidate them.
   A loud `re-snapshot` error beats a silent click on the wrong button.
4. **Security posture.** The daemon runs elevated (to automate admin apps), so the pipe
   is ACL'd to the owning user *and* requires a token from a user-only-readable file.

## Consuming from other languages

Open `\\.\pipe\uia-driver`, read the token from `%LOCALAPPDATA%\uia-driver\token`,
send the `session.hello` handshake, then newline-delimited JSON-RPC.
See [docs/protocol.md](docs/protocol.md) for the complete method reference.
