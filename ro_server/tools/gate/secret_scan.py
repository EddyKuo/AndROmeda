#!/usr/bin/env python3
"""Secret scan for the local gate (docs/2-dev/22-server/227-csharp-server-prd.md §9.6; team rule: no hardcoded secrets).

  python ro_server/tools/gate/secret_scan.py [--baseline FILE] [--json OUT] [PATH ...]

Scans the files git would commit under PATH (default: ro_server protocol), i.e.
`git ls-files -co --exclude-standard`, without obj/ and bin/. Looks for private
keys, cloud/API tokens and passwords or secrets written as literals. Each finding
has a fingerprint (rule, path, hash of the matched text, no line number) so it
survives edits elsewhere in the file. Reviewed findings, such as the local-only
development database password, are listed in the baseline under "secretAllow":
[{"fingerprint": ..., "path": ..., "reason": ...}]. A finding that is not listed
fails. Exit 0 when nothing fails. Written for ro_server.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]

RULES = [
    ('private-key', re.compile(r'-----BEGIN (?:RSA |EC |DSA |OPENSSH |PGP |ENCRYPTED )?PRIVATE KEY')),
    ('aws-access-key', re.compile(r'\b(?:AKIA|ASIA)[0-9A-Z]{16}\b')),
    ('github-token', re.compile(r'\b(?:gh[pousr]_[A-Za-z0-9]{36,}|github_pat_[A-Za-z0-9_]{40,})\b')),
    ('slack-token', re.compile(r'\bxox[abprs]-[A-Za-z0-9-]{10,}')),
    ('anthropic-key', re.compile(r'\bsk-ant-[A-Za-z0-9_-]{20,}')),
    ('openai-key', re.compile(r'\bsk-(?:proj-)?[A-Za-z0-9]{32,}')),
    ('google-api-key', re.compile(r'\bAIza[0-9A-Za-z_-]{35}\b')),
    ('jwt', re.compile(r'\beyJ[A-Za-z0-9_-]{10,}\.eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}')),
    ('url-credentials', re.compile(r'\b[a-z][a-z0-9+.-]*://[^\s/:@"\']+:([^\s/@"\']{3,})@[^\s/"\']+', re.I)),
    # Inside a connection string: "...;Password=x;..." (a C# `Password = x` assignment is not one).
    ('connection-string-password', re.compile(r'(?i)(?:^|[;"\'])\s*(?:password|pwd)=([^;"\'\s]{2,})')),
    ('literal-secret', re.compile(
        r'(?i)\b[\w.-]*(?:password|passwd|secret|token|api[_-]?key|access[_-]?key|client[_-]?secret|private[_-]?key)[\w.-]*'
        r'["\']?\s*(?::|=|=>)\s*@?["\']([^"\'\s]{8,})["\']')),
]
# Values that are clearly placeholders, not secrets.
PLACEHOLDER = re.compile(r'(?i)^(?:\$\{?\w+\}?|%\w+%|<[^>]+>|\{\w+\}|x{4,}|\*{4,}|changeme|example|placeholder|your[_-].*|dummy.*|test.*|fake.*)$')
SKIP_EXT = {'.png', '.jpg', '.bin', '.dll', '.exe', '.pdb', '.zip', '.gz', '.grf', '.spr', '.act'}


def files(paths: list[str]) -> list[str]:
    out = subprocess.run(['git', '-C', str(ROOT), 'ls-files', '-z', '-co', '--exclude-standard', '--', *paths],
                         capture_output=True, check=True).stdout.decode('utf-8', 'surrogateescape')
    return [p for p in out.split('\0') if p and '/obj/' not in p and '/bin/' not in p and not p.startswith('ro_server/rathena/')]


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('--baseline', default=str(Path(__file__).with_name('baseline.json')))
    ap.add_argument('--json')
    ap.add_argument('paths', nargs='*', default=['ro_server', 'protocol'])
    args = ap.parse_args()
    allow = {}
    if Path(args.baseline).exists():
        allow = {a['fingerprint']: a for a in json.loads(Path(args.baseline).read_text(encoding='utf-8')).get('secretAllow', [])}

    findings, scanned = [], 0
    for rel in files(args.paths):
        p = ROOT / rel
        if p.suffix.lower() in SKIP_EXT or not p.is_file() or p.stat().st_size > 8 * 1024 * 1024:
            continue
        raw = p.read_bytes()
        if b'\0' in raw[:8192]:
            continue
        scanned += 1
        text = raw.decode('utf-8', 'replace')
        for no, line in enumerate(text.splitlines(), 1):
            for rule, rx in RULES:
                for m in rx.finditer(line):
                    value = m.group(1) if m.groups() else m.group(0)
                    if PLACEHOLDER.match(value):
                        continue
                    fp = f'{rule}:{rel}:{hashlib.sha256(m.group(0).encode()).hexdigest()[:12]}'
                    masked = m.group(0).replace(value, value[:2] + '…' if len(value) > 2 else '…')
                    findings.append({'fingerprint': fp, 'rule': rule, 'path': rel, 'line': no, 'match': masked,
                                     'allowed': fp in allow, 'reason': allow.get(fp, {}).get('reason')})
    fails = [f for f in findings if not f['allowed']]
    seen = {f['fingerprint'] for f in findings}
    stale = [fp for fp in allow if fp not in seen]
    if args.json:
        Path(args.json).write_text(json.dumps({'passed': not fails, 'scanned': scanned, 'findings': findings, 'staleAllow': stale}, indent=1), encoding='utf-8')
    for f in fails:
        print(f"FAIL {f['rule']}: {f['path']}:{f['line']}: {f['match']}  (fingerprint {f['fingerprint']})")
    for f in findings:
        if f['allowed']:
            print(f"allowed {f['rule']}: {f['path']}:{f['line']}: {f['reason']}")
    for fp in stale:
        print(f'note: allow entry no longer matches anything, remove it from the baseline: {fp}')
    print(f'secret scan: {scanned} files in {", ".join(args.paths)}; {len(fails)} new findings, {len(findings) - len(fails)} allowed')
    return 0 if not fails else 1


if __name__ == '__main__':
    sys.exit(main())
