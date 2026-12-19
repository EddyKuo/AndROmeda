"""Checks that the web links in the docs still open. Run by hand, not in CI.

  python tools/docs/check_urls.py [--all]      --all: docs/9-archive too

Each address is asked for once, one site at a time with a pause between requests.
Sites that do not want automated requests (MANUAL) are listed, not asked. Relative
links are checked by build_index.py. Exit 1 when a page is gone (404, 410, no such host).
"""
import argparse
import concurrent.futures
import os
import re
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
MANUAL = ("ptt.cc", "irowiki.org", "fandom.com", "rathena.org", "discord.gg")
URL = re.compile(r"https?://[^\s\"'<>`|\\（）「」，。；、｜]+")
PAUSE = 1.0


def urls(path):
    with open(os.path.join(ROOT, path), encoding="utf-8") as f:
        text = re.sub(r"^\s*```.*?^\s*```", "", f.read(), flags=re.S | re.M)
    for u in URL.findall(text):
        u = re.sub(r"[\])].*$", "", u) if "(" not in u else u[:u.rindex(")") + 1] if u.count("(") == u.count(")") else u.rsplit(")", 1)[0]
        u = u.rstrip(".,;:*").split("#")[0]
        host = urllib.parse.urlsplit(u).hostname or ""
        if "." in host and not u.endswith(".wiki.git") and not re.fullmatch(r"[\d.]+", host) and not re.search(r"[{}$…]", u):
            yield u


def ask(url):
    quoted = urllib.parse.quote(url, safe=":/?&=%#+,;@!~*'()[]-._$")
    for method in ("HEAD", "GET"):
        try:
            req = urllib.request.Request(quoted, method=method, headers={"User-Agent": "Mozilla/5.0 (link check)"})
            with urllib.request.urlopen(req, timeout=20) as r:
                return r.status, r.url
        except urllib.error.HTTPError as e:
            result = (e.code, "")
        except Exception as e:  # timeouts, certificates, refused connections
            result = (0, str(getattr(e, "reason", e)))
        time.sleep(PAUSE)
    return result


def site(items):
    out = []
    for u in items:
        out.append((u, *ask(u)))
        time.sleep(PAUSE)
    return out


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--all", action="store_true")
    args = ap.parse_args()
    files = subprocess.run(["git", "ls-files", "README.md", "CONTRIBUTING.md", "THIRD_PARTY_NOTICES.md", "upstream/README.md", "docs/*.md"],
                           cwd=ROOT, check=True, stdout=subprocess.PIPE).stdout.decode("utf-8").split()
    where = {}
    for f in files:
        if (args.all or not f.startswith("docs/9-archive/")) and os.path.isfile(os.path.join(ROOT, f)):
            for u in urls(f):
                where.setdefault(u, set()).add(f)
    hosts, manual = {}, []
    for u in sorted(where):
        host = urllib.parse.urlsplit(u).hostname
        if any(host == m or host.endswith("." + m) for m in MANUAL):
            manual.append(u)
        else:
            hosts.setdefault(host, []).append(u)
    with concurrent.futures.ThreadPoolExecutor(8) as pool:
        results = [r for rows in pool.map(site, hosts.values()) for r in rows]
    gone = [r for r in results if r[1] in (404, 410) or (r[1] == 0 and "getaddrinfo" in r[2])]
    unsure = [r for r in results if r not in gone and not 200 <= r[1] < 400]
    for label, rows in (("GONE", gone), ("UNSURE", unsure)):
        for u, code, note in rows:
            print(f"{label} {code or note} {u}  ({', '.join(sorted(where[u]))})")
    for u in manual:
        print(f"MANUAL {u}")
    print(f"{len(where)} addresses: {len(results) - len(gone) - len(unsure)} open, {len(gone)} gone, "
          f"{len(unsure)} unsure, {len(manual)} to open by hand")
    return 1 if gone else 0


if __name__ == "__main__":
    sys.exit(main())
