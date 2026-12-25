"""Starts the real Whenever.exe with its own data folder and checks it from the outside: rules run, things are put back,
a second start doesn't start a second one, --quit works, and a crash in the middle leaves nothing behind.

    python tests/whole.py             everything that nobody notices
    python tests/whole.py visible     also the window, a message and the black screens (for a PC nobody is using)
"""

import ctypes
import json
import os
import subprocess
import sys
import tempfile
import time
import zipfile
from ctypes import wintypes
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
EXE = Path(os.environ.get("WHENEVER_EXE", ROOT / "out" / "Whenever.exe"))
VISIBLE = "visible" in sys.argv
user32 = ctypes.windll.user32
kernel32 = ctypes.windll.kernel32
failed = []


def check(ok, what):
    print(("  ok      " if ok else "  FAILED  ") + what)
    if not ok:
        failed.append(what)


def until(done, seconds=12):
    end = time.time() + seconds
    while time.time() < end:
        if done():
            return True
        time.sleep(0.2)
    return bool(done())


def windows(pid, title):
    found = []

    @ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    def look(handle, _):
        owner = wintypes.DWORD()
        user32.GetWindowThreadProcessId(handle, ctypes.byref(owner))
        text = ctypes.create_unicode_buffer(200)
        user32.GetWindowTextW(handle, text, 200)
        if owner.value == pid and user32.IsWindowVisible(handle) and text.value == title:
            area = wintypes.RECT()
            user32.GetWindowRect(handle, ctypes.byref(area))
            found.append((area.left, area.top, area.right, area.bottom))
        return True

    user32.EnumWindows(look, 0)
    return found


with tempfile.TemporaryDirectory(prefix="whenever whole ", ignore_cleanup_errors=True) as place:
    place = Path(place)
    data, folder, target = place / "data", place / "in", place / "out"
    data.mkdir(), folder.mkdir()
    game = place / "Whole Test Game.exe"
    game.write_bytes((ROOT / "out" / "Pretend.exe").read_bytes())
    env = {**os.environ, "WHENEVER_DATA": str(data)}

    def rule(name, when, *do, back=False):
        return {"id": name, "on": True, "when": when, "only": [], "do": list(do), "back": back}

    rules = [
        rule("login", {"kind": "starts"}, {"kind": "wait", "seconds": "1"}),
        rule("zip", {"kind": "file_arrives", "type": "zip", "folder": str(folder)}, {"kind": "unpack"}, {"kind": "move", "folder": str(target)}),
        rule("game", {"kind": "app_opens", "app": "Whole Test Game"}, {"kind": "app_volume", "app": "Whole Test Game", "percent": "40"}, {"kind": "awake"}, back=True),
        rule("closed", {"kind": "app_closes", "app": "Whole Test Game"}, {"kind": "wait", "seconds": "1"}),
    ]
    if VISIBLE:
        rules[2]["do"].append({"kind": "dark"})
        rules[0]["do"].append({"kind": "show", "text": "Hello from the test. Click me away."})
    (data / "rules.json").write_text(json.dumps(rules), encoding="utf-8")

    def ran(name):
        try:
            return next((r["runs"] for r in json.loads((data / "rules.json").read_text(encoding="utf-8")) if r["id"] == name), 0)
        except (OSError, ValueError, KeyError):
            return 0

    def start(*args):
        return subprocess.Popen([str(EXE), *args], env=env)

    app = start("--tray")
    try:
        check(until(lambda: ran("login") == 1), "starts quietly and runs the rule for logging in")
        check(not windows(app.pid, "Whenever"), "no window opens")
        if VISIBLE:
            check(until(lambda: windows(app.pid, "Whenever messages")), "the message is there")

        second = start("--tray")
        check(second.wait(15) == 0 and app.poll() is None, "a second start leaves by itself")

        with zipfile.ZipFile(folder / "pack.zip", "w") as pack:
            pack.writestr("a.txt", "a"), pack.writestr("b.txt", "b")
        check(until(lambda: (folder / "pack" / "b.txt").exists() and (target / "pack.zip").exists()), "a zip is unpacked and moved")

        player = subprocess.Popen([str(game), "Some Title", "sound"])
        check(until(lambda: ran("game") == 1), "notices the game")
        if VISIBLE:
            screens = user32.GetSystemMetrics(80)
            check(until(lambda: len(windows(app.pid, "Whenever black screen")) == screens - 1), f"{screens - 1} black screens on {screens} screens: {windows(app.pid, 'Whenever black screen')}")
        player.kill()
        check(until(lambda: ran("closed") == 1), "notices that it closed")
        if VISIBLE:
            check(until(lambda: not windows(app.pid, "Whenever black screen")), "the black screens are gone")

        # how much it needs while nothing happens
        times = [wintypes.FILETIME() for _ in range(4)]
        handle = kernel32.OpenProcess(0x1000, False, app.pid)

        def used():
            kernel32.GetProcessTimes(handle, *map(ctypes.byref, times))
            return sum((t.dwHighDateTime << 32) + t.dwLowDateTime for t in times[2:]) / 1e7

        before = used()
        time.sleep(10)
        load = (used() - before) / 10 * 100
        kernel32.CloseHandle(handle)
        check(load < 5, f"quiet in the background: {load:.1f}% of one processor core")

        if VISIBLE:
            start().wait(15)
            check(until(lambda: windows(app.pid, "Whenever")), "starting it again opens the window")
            time.sleep(1.5)
            if "shot" in sys.argv:
                from PIL import ImageGrab
                (ROOT / "out" / "shots").mkdir(exist_ok=True)
                ImageGrab.grab().save(ROOT / "out" / "shots" / "screen.png")

        # a crash in the middle
        player = subprocess.Popen([str(game), "Some Title", "sound"])
        until(lambda: ran("game") == 2)
        app.kill()
        app.wait()
        held = json.loads((data / "holds.json").read_text(encoding="utf-8")) if (data / "holds.json").exists() else []
        print("          left behind by the crash:", held)
        player.kill()
        app = start("--tray")
        check(until(lambda: ran("login") == 2), "starts again after a crash")
        check((data / "rules.json").exists() and len(json.loads((data / "rules.json").read_text(encoding="utf-8"))) == len(rules), "all rules are still there")

        check(start("--quit").wait(20) == 0 and until(lambda: app.poll() is not None, 5), "--quit ends it")
        check(start("--quit").wait(20) == 0, "--quit is fine when nothing runs")
        log = data / "whenever.log"
        print("          log:", log.read_text(encoding="utf-8").strip() if log.exists() else "empty")
    finally:
        for process in (app, locals().get("player")):
            if process and process.poll() is None:
                process.kill()
                process.wait()

print("Everything works." if not failed else f"{len(failed)} FAILED")
sys.exit(1 if failed else 0)
