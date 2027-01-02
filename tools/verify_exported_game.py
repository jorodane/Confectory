"""Linux follow-up for a trusted NativeAcceptance --section=mesh-play run.

Pass its captured stdout and a dedicated, otherwise unused local X11 display.
Requires SDL2, Pillow, xwininfo, xprop, libX11 and libXtst. No Home is started.
"""
import argparse
import ctypes as c
import hashlib
import json
import os
from pathlib import Path
import re
import signal
import subprocess
import tempfile
import time

from PIL import ImageGrab


def verify(log, display):
    if not re.fullmatch(r':[0-9]+', display):
        raise ValueError('Use a private local X11 test display')
    text = log.read_text()
    evidence = Path(text.splitlines()[0].removeprefix('Evidence directory: '))
    status = json.loads((evidence / 'status.json').read_text())
    if not status['success'] or status['completed_sections'] != ['mesh-play'] or status['linux_remaining']:
        raise ValueError('Expected completed mesh-play evidence')
    game, = (evidence / 'mesh-distribution').glob('assembly-*')
    manifest = json.loads((game / 'runtime-package.json').read_text())
    if manifest['target'] != 'linux' or manifest['entry'] not in (['./run'], ['./assembly']):
        raise ValueError('Expected a Linux game export')
    entry = manifest['entry'][0]
    if (manifest['player'].get('apphost') == 'linux-x64') != (entry == './assembly'):
        raise ValueError('Unexpected native launcher')
    revision = int(manifest['revision'])
    initial, final = re.findall(rf'Mesh Play r{revision} (?:start|end) RGBA ([a-f0-9]{{64}})', text)
    os.environ['DISPLAY'] = display
    x = c.CDLL('libX11.so.6')
    test = c.CDLL('libXtst.so.6')
    x.XOpenDisplay.restype = c.c_void_p
    conn = c.c_void_p(x.XOpenDisplay(None))
    if not conn:
        raise RuntimeError('No X display')

    def window():
        tree = subprocess.check_output(['xwininfo', '-root', '-tree'], text=True)
        match = re.search(r'(0x[0-9a-f]+) "Confectory":.*? (\d+)x(\d+)\+(\d+)\+(\d+)', tree)
        if match:
            return (int(match[1], 16), *map(int, match.groups()[1:]))

    def close(w):
        message = (c.c_long * 24)()
        message[0], message[4] = 33, w  # ClientMessage, Window
        message[5], message[6] = x.XInternAtom(conn, b'WM_PROTOCOLS', False), 32
        message[7] = x.XInternAtom(conn, b'WM_DELETE_WINDOW', False)
        x.XSendEvent(conn, w, False, 0, c.byref(message))
        x.XFlush(conn)

    if window():
        raise RuntimeError('Test display already has a game window')
    env = {k: v for k, v in os.environ.items() if not k.startswith('CONFECTORY_')}
    env.update(SDL_VIDEODRIVER='x11', SDL_AUDIODRIVER='dummy')
    with tempfile.TemporaryDirectory() as work:
        proc = subprocess.Popen([str(game.resolve() / entry)], env=env, cwd=work,
                                start_new_session=True, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE)
        try:
            deadline = time.monotonic() + 35
            while not (found := window()):
                if proc.poll() is not None or time.monotonic() > deadline:
                    raise RuntimeError('Export did not open a window')
                time.sleep(.05)
            w, width, height, left, top = found
            pid = subprocess.check_output(['xprop', '-id', str(w), '_NET_WM_PID'], text=True)
            if pid.split()[-1] != str(proc.pid):
                raise RuntimeError('Unexpected game window owner')
            x.XSetInputFocus(conn, w, 1, 0)
            x.XFlush(conn)

            def expect(expected, minimum):
                seen = set()
                until = time.monotonic() + 8
                while time.monotonic() < until:
                    pixels = ImageGrab.grab((left, top, left + width, top + height), xdisplay=display)
                    digest = hashlib.sha256(pixels.convert('RGBA').tobytes()).hexdigest()
                    seen.add(digest)
                    if digest == expected and len(seen) >= minimum:
                        return len(seen)
                    time.sleep(.025)
                raise RuntimeError(f'Expected {expected}, observed {len(seen)} distinct frames')

            expect(initial, 1)
            key = x.XKeysymToKeycode(conn, 0xff0d)
            for state in (1, 0):
                test.XTestFakeKeyEvent(conn, key, state, 0)
            x.XFlush(conn)
            keyboard = expect(final, 3)
            test.XTestFakeMotionEvent(conn, 0, left + width // 2, top + height // 2, 0)
            for state in (1, 0):
                test.XTestFakeButtonEvent(conn, 1, state, 0)
            x.XFlush(conn)
            pointer = expect(final, 3)
            close(w)
            output, _ = proc.communicate(timeout=10)
            if proc.returncode or output or window():
                raise RuntimeError('Unexpected output, exit code or remaining game window')
            print(f'PASS exported r{revision} matched Play, key frames={keyboard}, click frames={pointer}, clean exit')
        finally:
            if proc.poll() is None:
                os.killpg(proc.pid, signal.SIGKILL)
                proc.wait()
            x.XCloseDisplay(conn)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('log', type=Path)
    parser.add_argument('--isolated-display', required=True)
    args = parser.parse_args()
    verify(args.log, args.isolated_display)
