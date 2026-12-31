"""Checks that every folder's README.md names the files that lie in it.

    python tools/docs/check_readmes.py [--upstream DIR] [FOLDER ...]

For each folder of the repo (only those under FOLDER, if given):

1. it has a README.md; under docs/ the document beside it will do (151-solo-routes.md for 151-solo-routes/);
2. the README names each of the folder's files in `backticks`: by its name, by its
   name without the ending, by a pattern (`GmCommands.*.cs`, `map_water.*`) or by
   the end of a split class's name (`.Castles.cs`);
3. a source file's name in `backticks` is one that some file of the repo has, or of
   the projects in --upstream (default: upstream/), whose files a README may point to.
   Not checked for docs/, nor where no upstream project is checked out.

Dot files count for nothing, nor does what .gitattributes keeps out of a release. Prints what is wrong; exit 1 if there is anything.
"""
import argparse
import fnmatch
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
# .github: GitHub would show its README in place of the repo's. The others hold no code of the programs.
SKIP = (".github", ".claude", "sop", "docs/9-archive", "upstream")
CODE = r"cpp|hpp|h|cs|csproj|py|sql|ps1|sh|glsl|cmake"


def tokens(text):
    """What stands in backticks, a list like `a.hpp`／`.cpp` with its short second half made whole."""
    out, last = [], ""
    for t in re.findall(r"`([^`\n]+)`", text):
        for part in re.split(r"[\s,、]+", t):
            if re.fullmatch(r"\.(?:cpp|hpp|h|cs)", part) and re.search(r"\.(?:cpp|hpp|h|cs|\*)$", last):
                part = os.path.splitext(last)[0] + part
            out.append(part.replace("\\", "/"))
            last = os.path.basename(out[-1])
    return out


def named(name, words):
    stem = os.path.splitext(name)[0]
    for w in words:
        w = w.rsplit("/", 1)[-1]
        if w in (name, stem) or re.fullmatch(r"\.\w+\.cs|\.csproj", w) and name.endswith(w):
            return True
        if "*" in w and w.strip("*.") and fnmatch.fnmatchcase(name, w):
            return True
    return False


def unpublished():
    """The files and folders that .gitattributes keeps out of a release."""
    path = os.path.join(ROOT, ".gitattributes")
    if not os.path.isfile(path):
        return ()
    with open(path, encoding="utf-8") as f:
        return tuple(re.findall(r"^/?(\S+?)/?\s+export-ignore", f.read(), flags=re.M))


def listed(folder, *more):
    out = subprocess.run(["git", "ls-files", "-z", *more], cwd=folder, check=True, stdout=subprocess.PIPE).stdout.decode("utf-8", "replace")
    return [f for f in out.split("\0") if f]


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("folders", nargs="*")
    ap.add_argument("--upstream", default=os.path.join(ROOT, "upstream"))
    args = ap.parse_args()
    files = sorted({f for f in listed(ROOT, "--cached", "--others", "--exclude-standard") if os.path.isfile(os.path.join(ROOT, f))})
    projects = [e.path for e in os.scandir(args.upstream) if os.path.exists(os.path.join(e.path, ".git"))]
    every = {os.path.basename(f) for f in files} | {os.path.basename(f) for p in projects for f in listed(p)}
    folders = {""}
    for f in files:
        while f := os.path.dirname(f):
            folders.add(f)
    only = [a.replace("\\", "/").rstrip("/") for a in args.folders]
    private = unpublished()
    wrong = checked = 0
    for d in sorted(folders):
        if any(d == s or d.startswith(s + "/") for s in SKIP + private) or only and not any(d == o or d.startswith(o + "/") for o in only):
            continue
        checked += 1
        path = os.path.join(ROOT, d, "README.md")
        if not os.path.isfile(path) and d.startswith("docs/"):
            path = os.path.join(ROOT, d + ".md")  # 151-solo-routes.md speaks for the tables in 151-solo-routes/
        if not os.path.isfile(path):
            print(f"{d}: no README.md")
            wrong += 1
            continue
        with open(path, encoding="utf-8") as f:
            text = f.read()
        words = tokens(text) + [os.path.basename(u) for u in re.findall(r"\]\(([^)#\s]+)", text)]
        here = [os.path.basename(f) for f in files if os.path.dirname(f) == d]
        missing = [n for n in here if n != "README.md" and not n.startswith(".") and not (d == "" and n in private)
                   and not named(n, words)]
        unknown = sorted({w for w in tokens(re.sub(r"```.*?```", "", text, flags=re.S))
                          if re.fullmatch(rf"[\w./-]+\.(?:{CODE})", w) and os.path.basename(w) not in every
                          and not os.path.basename(w).startswith(".")}) if projects and not d.startswith("docs/") else []
        if missing:
            print(f"{d or '.'}: {len(missing)} of {len(here)} files not named: {', '.join(missing[:12])}{' …' if len(missing) > 12 else ''}")
        if unknown:
            print(f"{d or '.'}: names files that are not in the repo: {', '.join(unknown[:12])}")
        wrong += bool(missing) + bool(unknown)
    print(f"{checked} folders, {wrong} problems")
    return 1 if wrong else 0


if __name__ == "__main__":
    sys.exit(main())
