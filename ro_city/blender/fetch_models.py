"""Download the CC0 plant pictures that make_plants.py turns into leaf and flower cards.

python fetch_models.py FOLDER            download what is missing, check the rest
python fetch_models.py FOLDER --record   also write new checksums into models.json

models.json lists the Poly Haven model assets (https://polyhaven.com, all CC0) and which of
their maps are used, with the SHA-256 of each file. A file that does not match is refused.
Only the pictures are fetched: the models themselves have millions of triangles, too many for
130 trees, so the plants are grown by plants.py / prontera/garden.py and dressed in these.
"""
import argparse
import concurrent.futures
import hashlib
import json
import pathlib
import urllib.request

HERE = pathlib.Path(__file__).resolve().parent
HEADERS = {"User-Agent": "city-model-fetch/1.0"}


def get(url):
    with urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=120) as reply:
        return reply.read()


def fetch(name, entry, folder, size, record):
    files = None
    for label in entry["maps"]:
        path = folder / f"{entry['id']}_{label}_{size}.png"
        known = entry.setdefault("sha256", {}).get(label)
        if path.exists():
            data = path.read_bytes()
        else:
            files = files or json.loads(get(f"https://api.polyhaven.com/files/{entry['id']}"))
            data = get(files[label][size]["png"]["url"])
        digest = hashlib.sha256(data).hexdigest()
        if known and digest != known:
            raise SystemExit(f"{path.name}: the checksum does not match models.json")
        if not known and not record:
            raise SystemExit(f"{path.name}: no checksum in models.json; check the file and use --record")
        entry["sha256"][label] = digest
        if not path.exists():
            path.write_bytes(data)
    return name


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("folder", type=pathlib.Path)
    parser.add_argument("--record", action="store_true")
    args = parser.parse_args()
    manifest_path = HERE / "models.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    args.folder.mkdir(parents=True, exist_ok=True)
    with concurrent.futures.ThreadPoolExecutor(4) as pool:
        jobs = [pool.submit(fetch, name, entry, args.folder, manifest["size"], args.record)
                for name, entry in manifest["sets"].items()]
        for job in concurrent.futures.as_completed(jobs):
            job.result()
    if args.record:
        manifest_path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"{len(jobs)} model picture sets in {args.folder}")


if __name__ == "__main__":
    main()
