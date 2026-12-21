"""Write the numbered pictures that refine_pictures.py and build_town.py read, from your own exported maps.

python extract_pictures.py SOURCE PICTURES

SOURCE holds the <map>_original.glb files of ro_city_export. PICTURES gets ID.png for every picture of labels/index.json
whose map was exported, and copies of labels/index.json, marks.json and glow.json. The labels name each picture by its
path in the game's GRF; the picture itself comes from the map file, so nothing of the game ships with this repo.
A picture is looked for in the map the index names first, then in every other exported map.
"""
import json
import pathlib
import shutil
import struct
import sys

LABELS = pathlib.Path(__file__).parent / "labels"


def read_glb(path):
    """The glTF JSON and the binary chunk of a .glb."""
    data = path.read_bytes()
    size = struct.unpack_from("<I", data, 12)[0]
    doc = json.loads(data[20:20 + size])
    return doc, data[28 + size:]


def images_of(path):
    """{picture path: bytes} of one map file."""
    doc, binary = read_glb(path)
    out = {}
    for image in doc.get("images", []):
        if "bufferView" not in image:
            continue
        view = doc["bufferViews"][image["bufferView"]]
        start = view.get("byteOffset", 0)
        out[image.get("name", "")] = binary[start:start + view["byteLength"]]
    return out


def main(source, pictures):
    source, pictures = pathlib.Path(source), pathlib.Path(pictures)
    pictures.mkdir(parents=True, exist_ok=True)
    index = json.loads((LABELS / "index.json").read_text(encoding="utf-8"))
    maps = {p.name.removesuffix("_original.glb"): p for p in source.glob("*_original.glb")}
    wanted = {}
    for entry in index:
        if not (pictures / f"{entry['id']}.png").exists():
            wanted.setdefault(entry["town"], []).append(entry)

    missing = []
    for town, entries in sorted(wanted.items()):
        if town not in maps:
            missing += entries
            continue
        found = images_of(maps[town])
        for entry in entries:
            if entry["name"] in found:
                (pictures / f"{entry['id']}.png").write_bytes(found[entry["name"]])
            else:
                missing.append(entry)

    if missing:  # the picture may be in another exported map
        left = {e["name"]: e for e in missing}
        for path in maps.values():
            if not left:
                break
            for name, data in images_of(path).items():
                if name in left:
                    (pictures / f"{left.pop(name)['id']}.png").write_bytes(data)
        missing = list(left.values())

    for name in ("index.json", "marks.json", "glow.json"):
        shutil.copyfile(LABELS / name, pictures / name)
    print(f"{len(index) - len(missing)} of {len(index)} pictures in {pictures}")
    if missing:
        towns = sorted({e["town"] for e in missing})
        print(f"{len(missing)} not found; export these maps first: {' '.join(towns[:20])}{' ...' if len(towns) > 20 else ''}")
    return 0


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    sys.exit(main(sys.argv[1], sys.argv[2]))
