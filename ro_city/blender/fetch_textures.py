"""Download the CC0 textures the city uses (docs/2-dev/24-city/241-payon-city-plan.md section 5).

python fetch_textures.py FOLDER            download what is missing, check the rest
python fetch_textures.py FOLDER --record   also write new checksums into textures.json
python fetch_textures.py FOLDER NAME ...  only those sets

textures.json lists every set: where it comes from, its licence and the
SHA-256 of each file. A file that does not match its checksum is refused.
The assets come from Poly Haven (https://polyhaven.com), all CC0.
"""
import argparse
import concurrent.futures
import hashlib
import json
import pathlib
import urllib.request

HERE = pathlib.Path(__file__).resolve().parent
HEADERS = {"User-Agent": "city-texture-fetch/1.0"}
MAPS = {"color": "Diffuse", "normal": "nor_gl", "arm": "arm"}


def get(url):
    with urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=120) as reply:
        return reply.read()


def fetch(name, entry, folder, size, record):
    files = None
    for kind, label in MAPS.items():
        path = folder / f"{name}_{kind}.jpg"
        known = entry.setdefault("sha256", {}).get(kind)
        if path.exists():
            data = path.read_bytes()
        else:
            files = files or json.loads(get(f"https://api.polyhaven.com/files/{entry['id']}"))
            data = get(files[label][size]["jpg"]["url"])
        digest = hashlib.sha256(data).hexdigest()
        if known and digest != known:
            raise SystemExit(f"{path.name}: the checksum does not match textures.json")
        if not known and not record:
            raise SystemExit(f"{path.name}: no checksum in textures.json; check the file and use --record")
        entry["sha256"][kind] = digest
        if not path.exists():
            path.write_bytes(data)
    return name


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("folder", type=pathlib.Path)
    parser.add_argument("names", nargs="*", help="only these sets")
    parser.add_argument("--record", action="store_true")
    args = parser.parse_args()
    manifest_path = HERE / "textures.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    args.folder.mkdir(parents=True, exist_ok=True)
    with concurrent.futures.ThreadPoolExecutor(4) as pool:
        jobs = [pool.submit(fetch, name, entry, args.folder, entry.get("size", manifest["size"]), args.record)
                for name, entry in manifest["sets"].items() if not args.names or name in args.names]
        for job in concurrent.futures.as_completed(jobs):
            job.result()
    if args.record:
        manifest_path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"{len(jobs)} texture sets in {args.folder}")


if __name__ == "__main__":
    main()
