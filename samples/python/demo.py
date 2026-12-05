"""End-to-end demo of the uia-driver Python client.

Launches its own throwaway notepad window — it never touches windows you have open.
A newly launched window is in the foreground, so keystroke typing works; for
background windows you'd use the semantic `setValue` action instead.
"""

import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from uia_driver import UiaDriver, find_first, StaleElementError, UiaDriverError


def launch_own_notepad(uia: UiaDriver) -> dict:
    """Launch notepad and return the NEW window (diffing the window list)."""
    before = {w["hwnd"] for w in uia.list_windows() if w["processName"].lower() == "notepad"}
    subprocess.Popen(["notepad.exe"])
    for _ in range(30):
        time.sleep(0.3)
        for w in uia.list_windows():
            if w["processName"].lower() == "notepad" and w["hwnd"] not in before:
                return w
    raise RuntimeError("new notepad window never appeared")


def main() -> None:
    with UiaDriver() as uia:
        info = uia.ping()
        print(f"daemon v{info['version']} pid={info['pid']} elevated={info['elevated']}")

        win = launch_own_notepad(uia)
        hwnd = win["hwnd"]
        print(f"launched throwaway notepad: hwnd=0x{hwnd:x}")

        snap = uia.snapshot(hwnd=hwnd)
        print(f"snapshot: {snap['nodeCount']} nodes in {snap['elapsedMs']}ms "
              f"(generation {snap['generation']}, truncated={snap['truncated']})")

        doc = find_first(snap["tree"], role="document")
        print(f"document id={doc['id']}")

        # the agent loop in miniature: act, wait for settled, verify.
        # keystroke typing requires the foreground; if Windows refuses focus,
        # the daemon fails loudly and the correct fallback is semantic setValue.
        try:
            uia.type_text("python was here\n", id=doc["id"])
            print("typed via keystrokes")
        except UiaDriverError as e:
            print(f"keystroke typing refused ({e}); falling back to semantic setValue")
            uia.action("setValue", id=doc["id"], value="python was here\n")
        result = uia.wait({"type": "settled", "quietMs": 300}, timeoutMs=2000, hwnd=hwnd)
        print(f"settled in {result['elapsedMs']}ms")

        snap2 = uia.snapshot(hwnd=hwnd)
        doc2 = find_first(snap2["tree"], role="document")
        val = (doc2 or {}).get("val") or ""
        print(f"typed text visible: {'python was here' in val}")

        # demonstrate staleness honesty — the first snapshot's ids are dead by now
        try:
            uia.action("invoke", id=doc["id"])
            print("WARNING: stale id was accepted — this should not happen")
        except StaleElementError as e:
            print(f"staleness correctly rejected: {e}")

        # close the throwaway window; a save dialog may appear since it has content —
        # answer it via UIA rather than leaving anything behind
        uia.action("closeWindow", id=find_first(uia.snapshot(hwnd=hwnd)["tree"], role="window")["id"])
        time.sleep(0.8)
        try:
            save_snap = uia.snapshot(hwnd=hwnd)
            dont_save = find_first(save_snap["tree"], name="Don't Save") or find_first(save_snap["tree"], name="Don't save")
            if dont_save:
                uia.action("invoke", id=dont_save["id"])
                print("closed (declined save)")
        except UiaDriverError:
            pass  # window already gone


if __name__ == "__main__":
    main()
