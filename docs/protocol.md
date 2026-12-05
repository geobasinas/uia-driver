# uia-driver protocol

Newline-delimited JSON-RPC 2.0 over the named pipe `\\.\pipe\uia-driver`.
One message per line, UTF-8, no embedded newlines. Every response is a single line.

## Authentication

The pipe is ACL'd to the owning user. In addition, the first message on every connection
must be the hello handshake with the token from `%LOCALAPPDATA%\uia-driver\token`
(readable only by the owning user):

```json
{"jsonrpc":"2.0","id":1,"method":"session.hello","params":{"token":"<hex>"}}
```

All other methods return `-32004` until the handshake succeeds.

## Element addressing model

`uia.snapshot` returns a tree where every node has an opaque short id (`"e42"`).
Ids are valid only for the current snapshot **generation**. Any mutating action
(`invoke`, `setValue`, typing, clicks) invalidates the generation; using an old id
afterwards fails with error `-32001` (`stale_element`) — re-snapshot and continue.
This is deliberate: silently clicking the wrong element is worse than a loud failure.

Selectors (`uia.find`, or `selector` inside `uia.action`/`wait.for`) are the escape hatch
for when you can't snapshot first. They resolve fresh against the live tree.

## Methods

### system.ping
No params. Returns `{version, pid, elevated, uptimeSeconds}`.
`elevated` tells you whether admin-app raw input will work.

### system.listWindows
No params. Returns `[{hwnd, pid, title, processName, rect, minimized}]` —
visible top-level windows. `rect` is `[x, y, width, height]` in screen coordinates.

### session.attach / session.detach
Attach: params are a target spec (below). Returns `{session, hwnd, pid, title}`.
Detach: `{session}`. Sessions expire automatically when their window closes.

### Target specs

Everywhere a `target` is accepted it is an object with any of:

| field | meaning |
|---|---|
| `hwnd` | exact window handle (decimal or the JSON number of it) |
| `pid` | process id — note some apps (Win11 notepad!) share one process across windows |
| `processName` | case-insensitive process name, e.g. `"notepad"` |
| `title` | exact window title, case-insensitive |
| `titleContains` | substring match |
| `session` | session id from `session.attach` |

Resolution yielding zero or multiple windows is an error (`-32000`) with the
ambiguous matches listed so you can disambiguate.

### uia.snapshot

```json
{"method":"uia.snapshot","params":{
  "target": {"pid": 1234},
  "depth": 50, "maxNodes": 800,
  "fidelity": "compact",
  "includeOffscreen": false,
  "scope": "e17"
}}
```

All fields optional except a resolvable target. `scope` re-roots the snapshot at a
previously returned element id. `fidelity: "full"` disables compaction (raw view,
class names, no container collapsing).

Returns:

```json
{"generation": 3, "tree": {...}, "truncated": false, "nodeCount": 45, "elapsedMs": 61}
```

Node shape — nulls/defaults omitted throughout:

| key | meaning |
|---|---|
| `id` | opaque element id for actions |
| `role` | control type: `button`, `edit`, `menuItem`, `document`, … |
| `name` | accessible name, truncated at 150 chars |
| `aid` | automation id, when non-empty |
| `rect` | `[x, y, w, h]` screen coords — note: minimized windows report the parked position |
| `en` | only written when `false` (disabled) |
| `off` | only written when `true` (offscreen) |
| `acts` | action verbs the element supports |
| `val` | value/text content, truncated at 200 chars |
| `cls` | window class — full fidelity only |
| `kids` | child nodes |

Compaction rules (default): unnamed panes/groups without semantic actions collapse
(children are hoisted); offscreen subtrees are pruned; the tree is capped by
`depth`/`maxNodes` with `truncated: true` signalling the cap.

`acts` vocabulary: `invoke`, `setValue`, `toggle`, `select`, `expand`, `scroll`,
`scrollIntoView`, `window`, `setRange`, `legacy`, `click` (always present when the
element has a non-empty rect — means spatial clicking is possible).

### uia.find

```json
{"method":"uia.find","params":{"target":{...},"selector":{"role":"menuItem","name":"File"}}}
```

Returns `{ids, count, ambiguous}`. Ids are registered in the current generation
and usable for actions. Selector fields: `name`, `nameContains`, `role`,
`automationId`, `className`, `index` (pick nth match).

### uia.action

```json
{"method":"uia.action","params":{"id":"e42","action":"invoke"}}
```

or with a selector instead of an id. Actions:
`invoke` (falls back: legacy default action → center click),
`toggle`, `setValue` (needs `value`), `select`, `expand`, `collapse`,
`scrollIntoView`, `focus`, `setRange` (numeric `value`), `click` (center or `x`/`y`),
`closeWindow`, `legacyInvoke`.

Returns `{ok, via}` — `via` tells you what actually happened (`invoke`, `legacyInvoke`,
`mouseClick`…). Errors: `-32001` stale, `-32002` not found, `-32003` action failed.

### input.type / input.key / input.click / input.scroll

```json
{"method":"input.type","params":{"id":"e42","text":"hello","clearFirst":true}}
{"method":"input.key","params":{"chord":"ctrl+s"}}
{"method":"input.click","params":{"x":500,"y":300}}
{"method":"input.scroll","params":{"id":"e42","delta":-360}}
```

`input.type` focuses the element first when `id` is given; uses ValuePattern-clearing
when `clearFirst` is set. Unicode is full-fidelity (KEYEVENTF_UNICODE). Chords:
`ctrl`, `shift`, `alt`, `win` modifiers plus key names (`enter`, `f4`, `a`…).
Scroll `delta` is in wheel units (120 per notch), negative = down.

Note: injected keystrokes land in whatever has foreground focus and are processed by the
target at its own pace — verify outcomes through a fresh snapshot or `wait.for`.
When typing with `id`, the server verifies focus actually landed and fails loudly rather
than spray keystrokes into the wrong window; Windows blocks focus stealing, so for
background windows prefer semantic text entry (`uia.action` `setValue`), which does not
depend on focus or foreground state at all.

### wait.for

```json
{"method":"wait.for","params":{
  "target": {...},
  "timeoutMs": 10000,
  "condition": {"type":"exists","selector":{"nameContains":"Save"}}
}}
```

Condition types:

| type | extra fields | semantics |
|---|---|---|
| `exists` | selector or id | element present in tree |
| `notExists` | selector or id | element gone |
| `property` | selector/id + `property`, `op`, `value` | property matches; ops `equals`/`ne`/`contains` |
| `settled` | `quietMs` (default 400) | no structure/property mutations for the quiet period |
| `windowClosed` | — | the target window no longer exists |
| `windowOpened` | `titleContains` | a matching top-level window appears |

Property names: `name`, `value`, `toggleState`, `expandCollapseState`, `isEnabled`,
`isOffscreen`, `hasKeyboardFocus`, `isSelected`, `controlType`, `className`, `automationId`…

Returns `{matched, timedOut, elapsedMs, elementId}` — for `exists`/`property` matches
the element id is registered and directly actionable.

Waits are event-driven (UIA structure/property events) with a 500ms safety
re-evaluation; expect match latency in the tens of milliseconds.

### ocr.read / ocr.click

```json
{"method":"ocr.read","params":{"target":{...}}}
{"method":"ocr.click","params":{"target":{...},"text":"Sign in","occurrence":0}}
```

`ocr.read` captures the window with `PrintWindow` (works for occluded windows; the
window must not be minimized) and runs the in-box Windows OCR engine.
Returns `{blocks: [{text, rect, confidence}], elapsedMs}` — rects in screen coordinates.

`ocr.click` finds the Nth occurrence of the text (multi-word phrases match across words,
case-insensitive by default — `"fuzzy": false` for exact), and clicks its center.
Errors `-32002` when the text isn't found.

## Error codes

| code | meaning |
|---|---|
| `-32700` | invalid JSON |
| `-32601` | unknown method |
| `-32602` | invalid params |
| `-32000` | target not found / ambiguous |
| `-32001` | stale element — re-snapshot |
| `-32002` | element not found |
| `-32003` | action failed (detail in message) |
| `-32004` | unauthorized |
| `-32005` | OCR failure |
| `-32006` | session not found / expired |
