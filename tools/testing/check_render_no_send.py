#!/usr/bin/env python3
"""Fails when drawing code sends packets.

ClientApp::frame() draws after handle_events(); packets go out from the
update and event steps (send_window_commands(), client_app.cpp). A send from
ro_client/src/render/ would happen in the middle of drawing and depend on
which windows were drawn. Checked by ctest ro_render_no_send.

  python tools/testing/check_render_no_send.py [ROOT]
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

# Calls that put bytes on the wire or queue a typed command.
SENDS = re.compile(r'\b(send_typed|send_window_commands|send_raw|send_packet)\s*\(|->send\s*\(|\.send\s*\(|'
                   r'\bencode_\w+\s*\(|take_replay\s*\(|take_commands\s*\(')


def main() -> int:
    root = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[2]
    render = root / 'ro_client' / 'src' / 'render'
    files = sorted(render.glob('*.cpp')) + sorted(render.glob('*.hpp'))
    if not files:
        print(f'no files under {render}')
        return 1
    bad = []
    for path in files:
        for number, line in enumerate(path.read_text(encoding='utf-8').splitlines(), 1):
            code = line.split('//', 1)[0]
            if SENDS.search(code):
                bad.append(f'{path.relative_to(root).as_posix()}:{number}: {line.strip()}')
    for line in bad:
        print(line)
    print(f'{len(files)} render files, {len(bad)} sends')
    return 1 if bad else 0


if __name__ == '__main__':
    sys.exit(main())
