"""Checks the numbered docs and writes the full list in docs/README.md.

  python tools/docs/build_index.py            rewrite the list, then check
  python tools/docs/build_index.py --check    check only (the list must be current)

Rules (docs/README.md): a document NNN-name.md lives in the folder whose number
starts its own (231 is in 2-dev/23-story), a number is used once, the title starts
with the number, and each category's README links every document of the category.
Relative Markdown links and #anchors in the repo must resolve. Any problem: exit 1.
"""
import argparse
import os
import re
import subprocess
import sys
from urllib.parse import unquote

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
INDEX = "docs/README.md"
BEGIN, END = "<!-- index:begin (tools/docs/build_index.py) -->", "<!-- index:end -->"
DOC = re.compile(r"^docs/(\d)-[^/]+/(?:(\d\d)-[^/]+/)?(\d{3})-([^/]+)\.md$")
FOLDER = re.compile(r"^docs/(\d)-[^/]+/(\d\d)-[^/]+/(\d{3})-([^/]+)/README\.md$")
LINK = re.compile(r"\]\(([^()\s]*(?:\([^()]*\)[^()\s]*)*)\)")


def read(path):
    with open(os.path.join(ROOT, path), encoding="utf-8") as f:
        return f.read()


def title(path):
    m = re.search(r"^\ufeff?# (.+)$", read(path), re.M)
    return m[1].strip() if m else ""


def slug(heading):
    heading = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", heading.strip().lower())
    return "".join(c for c in heading.replace(" ", "-") if c.isalnum() or c in "-_")


def anchors(path):
    text = re.sub(r"^```.*?^```", "", read(path), flags=re.S | re.M)
    seen, out = {}, set(re.findall(r'(?:id|name)="([^"]+)"', text))
    for h in re.findall(r"^#+ (.+)$", text, re.M):
        s = slug(h)
        out.add(s if s not in seen else f"{s}-{seen[s]}")
        seen[s] = seen.get(s, 0) + 1
    return out


def links(path):
    text = re.sub(r"^\s*```.*?^\s*```", "", read(path), flags=re.S | re.M)
    text = re.sub(r"`[^`\n]*`", "", text)
    for url in LINK.findall(text):
        if url and not re.match(r"[a-z][a-z0-9+.-]*:", url, re.I):
            file, _, anchor = unquote(url).partition("#")
            base = os.path.dirname(path)
            yield url, os.path.normpath(os.path.join(base, file)).replace("\\", "/") if file else path, anchor


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--check", action="store_true")
    args = ap.parse_args()
    out = subprocess.run(["git", "ls-files", "-co", "--exclude-standard", "*.md"], cwd=ROOT, check=True,
                         stdout=subprocess.PIPE).stdout.decode("utf-8")
    files = sorted(f for f in set(out.split("\n"))
                   if f and (f == "upstream/README.md" or not f.startswith("upstream/")) and os.path.isfile(os.path.join(ROOT, f)))
    problems, used, groups = [], {}, {}
    for f in files:
        m, folder = DOC.match(f), FOLDER.match(f)
        if m:
            top, sub, num = m[1], m[2], m[3]
            name = title(f)
            if not name.startswith(num + " "):
                problems.append(f"{f}: the title does not start with {num}")
            name = name[4:]
        elif folder:
            top, sub, num, name = folder[1], folder[2], folder[3], folder[4]
        else:
            continue
        if not num.startswith(sub or top):
            problems.append(f"{f}: {num} is in the wrong folder")
        if num in used:
            problems.append(f"{num} is used twice: {used[num]}, {f}")
        used[num] = f
        groups.setdefault(top, {}).setdefault(os.path.dirname(f) if m else os.path.dirname(os.path.dirname(f)),
                                              []).append((num, name, f))

    lines = [BEGIN]
    for top in sorted(groups):
        home = next(f for f in files if re.fullmatch(rf"docs/{top}-[^/]+/README\.md", f))
        lines += ["", f"### {title(home)}"]
        covered = {t for _, t, _ in links(home)}
        for sub in groups[top]:  # a folder with its own README lists its documents there
            if sub + "/README.md" in covered:
                covered |= {t for _, t, _ in links(sub + "/README.md")}
        for sub in sorted(groups[top]):
            if os.path.basename(sub)[:2].isdigit():
                lines += ["", f"**{os.path.basename(sub).replace('-', ' ', 1)}**"]
            lines += ["", "| 編號 | 文件 |", "| --- | --- |"]
            for num, name, f in sorted(groups[top][sub]):
                lines.append(f"| {num} | [{name.replace('|', chr(92) + '|')}]({f[5:]}) |")
                if f not in covered:
                    problems.append(f"{home}: no link to {num} ({f})")
    lines += ["", END]
    text = read(INDEX)
    i, j = text.index(BEGIN), text.index(END) + len(END)
    new = text[:i] + "\n".join(lines) + text[j:]
    if new != text:
        if args.check:
            problems.append(f"{INDEX}: the list is out of date, run tools/docs/build_index.py")
        else:
            with open(os.path.join(ROOT, INDEX), "w", encoding="utf-8", newline="\n") as f:
                f.write(new)

    cache = {}
    for f in files:
        for url, target, anchor in links(f):
            if target.startswith("upstream/") and target.count("/") > 1:
                repo = os.path.join(ROOT, *target.split("/")[:2])
                if not os.path.isdir(repo) or not os.listdir(repo):
                    continue  # a submodule that is not checked out
            if not os.path.exists(os.path.join(ROOT, target)):
                problems.append(f"{f}: broken link {url}")
            elif anchor and target.endswith(".md") and not target.startswith("upstream/"):
                if target not in cache:
                    cache[target] = anchors(target)
                if anchor.lower() not in cache[target]:
                    problems.append(f"{f}: no heading for {url}")
    print("\n".join(problems))
    print(f"{len(used)} numbered documents, {len(files)} Markdown files, {len(problems)} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
