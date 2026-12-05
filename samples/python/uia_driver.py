r"""
uia-driver Python client — proof that the pipe API is consumable from any language.

Zero dependencies, stdlib only. Windows named pipes are just files:
open(r'\\.\pipe\uia-driver') with read-write access and go.

Usage:
    from uia_driver import UiaDriver

    uia = UiaDriver()
    print(uia.ping())
    snap = uia.snapshot(processName="notepad")
    doc = find_first(snap["tree"], role="document")
    uia.type_text("hello from python", id=doc["id"])
"""

from __future__ import annotations

import json
import os
from typing import Any, Optional


class UiaDriverError(Exception):
    def __init__(self, code: int, message: str):
        super().__init__(message)
        self.code = code


class StaleElementError(UiaDriverError):
    """The UI mutated since your snapshot. Re-snapshot and retry."""


def _raise_for_error(resp: dict) -> None:
    err = resp.get("error")
    if not err:
        return
    if err["code"] == -32001:
        raise StaleElementError(err["code"], err["message"])
    raise UiaDriverError(err["code"], err["message"])


class UiaDriver:
    def __init__(self, pipe_path: str = r"\\.\pipe\uia-driver", timeout: float = 30.0):
        self._id = 0
        # newline-delimited JSON-RPC: the pipe is a plain file object in binary mode
        self._pipe = os.open(pipe_path, os.O_RDWR | os.O_BINARY)
        token = self._read_token()
        self._call_raw("session.hello", {"token": token})

    @staticmethod
    def _read_token() -> str:
        path = os.path.join(os.environ["LOCALAPPDATA"], "uia-driver", "token")
        with open(path, "r", encoding="utf-8") as f:
            return f.read().strip()

    def close(self) -> None:
        try:
            os.close(self._pipe)
        except OSError:
            pass

    def __enter__(self) -> "UiaDriver":
        return self

    def __exit__(self, *exc: object) -> None:
        self.close()

    # ---- transport ----

    def _next_id(self) -> int:
        self._id += 1
        return self._id

    def _write_line(self, obj: dict) -> None:
        data = (json.dumps(obj, separators=(",", ":")) + "\n").encode("utf-8")
        os.write(self._pipe, data)

    def _read_line(self) -> dict:
        # pipes don't offer readline through os; buffer a byte at a time.
        # messages are small — snapshots aside — and the alternative (selectors,
        # overlapped IO) buys nothing here. snapshot responses can be ~100KB,
        # still fine at this scale.
        buf = bytearray()
        while True:
            chunk = os.read(self._pipe, 4096)
            if not chunk:
                raise UiaDriverError(-1, "daemon closed the pipe")
            nl = chunk.find(b"\n")
            if nl >= 0:
                buf.extend(chunk[:nl])
                # note: any bytes after the newline are lost — the daemon never
                # pipelined-sends two responses to one request, so this is safe
                # for the strict request/response pattern this client uses.
                break
            buf.extend(chunk)
        return json.loads(buf.decode("utf-8"))

    def _call_raw(self, method: str, params: Optional[dict] = None) -> Any:
        msg: dict[str, Any] = {"jsonrpc": "2.0", "id": self._next_id(), "method": method}
        if params is not None:
            msg["params"] = params
        self._write_line(msg)
        resp = self._read_line()
        _raise_for_error(resp)
        return resp.get("result")

    # ---- typed API ----

    def ping(self) -> dict:
        return self._call_raw("system.ping")

    def list_windows(self) -> list[dict]:
        return self._call_raw("system.listWindows")

    def attach(self, **target: Any) -> dict:
        """Attach a session: attach(pid=1234) / attach(processName="notepad") / ..."""
        return self._call_raw("session.attach", target)

    def detach(self, session: str) -> dict:
        return self._call_raw("session.detach", {"session": session})

    def snapshot(self, fidelity: str = "compact", **target_or_opts: Any) -> dict:
        """
        Snapshot a window tree. Target fields as kwargs:
        snapshot(pid=1234) / snapshot(hwnd=0x123) / snapshot(processName="notepad")
        or snapshot(session="s1"). Extra opts: depth, maxNodes, includeOffscreen, scope.
        """
        params: dict[str, Any] = {"fidelity": fidelity}
        target = {}
        for key in ("hwnd", "pid", "processName", "title", "titleContains", "session"):
            if key in target_or_opts:
                target[key] = target_or_opts.pop(key)
        if target:
            params["target"] = target
        params.update({k: v for k, v in target_or_opts.items() if v is not None})
        return self._call_raw("uia.snapshot", params)

    def find(self, selector: dict, **target: Any) -> list[str]:
        result = self._call_raw("uia.find", {"target": target, "selector": selector})
        return result["ids"]

    def action(self, action: str, id: Optional[str] = None, value: Optional[str] = None,
               selector: Optional[dict] = None, **target: Any) -> dict:
        params: dict[str, Any] = {"action": action}
        if id:
            params["id"] = id
        if value is not None:
            params["value"] = value
        if selector:
            params["selector"] = selector
        if target:
            params["target"] = target
        return self._call_raw("uia.action", params)

    def type_text(self, text: str, id: Optional[str] = None, clear_first: bool = False) -> dict:
        params: dict[str, Any] = {"text": text}
        if id:
            params["id"] = id
        if clear_first:
            params["clearFirst"] = True
        return self._call_raw("input.type", params)

    def key(self, chord: str) -> dict:
        return self._call_raw("input.key", {"chord": chord})

    def click(self, x: int, y: int) -> dict:
        return self._call_raw("input.click", {"x": x, "y": y})

    def scroll(self, id: Optional[str] = None, delta: int = -360, **kw: Any) -> dict:
        params: dict[str, Any] = {"delta": delta}
        if id:
            params["id"] = id
        params.update(kw)
        return self._call_raw("input.scroll", params)

    def wait(self, condition: dict, timeout_ms: int = 10000, **target: Any) -> dict:
        params: dict[str, Any] = {"condition": condition, "timeoutMs": timeout_ms}
        if target:
            params["target"] = target
        return self._call_raw("wait.for", params)

    def ocr_read(self, **target: Any) -> dict:
        return self._call_raw("ocr.read", {"target": target})

    def ocr_click(self, text: str, occurrence: int = 0, **target: Any) -> dict:
        params: dict[str, Any] = {"text": text, "occurrence": occurrence, "target": target}
        return self._call_raw("ocr.click", params)


# ---- tree helpers ----

def walk(node: dict):
    """Yield every node in a snapshot tree, depth-first."""
    yield node
    for kid in node.get("kids", []):
        yield from walk(kid)


def find_first(node: dict, **criteria: str) -> Optional[dict]:
    """find_first(tree, role="document") / find_first(tree, name="Save")"""
    for n in walk(node):
        if all(n.get(k) == v for k, v in criteria.items()):
            return n
    return None
