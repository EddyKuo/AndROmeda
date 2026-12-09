#!/usr/bin/env python3
"""Turn the camera online with and without the HD texture pack
(docs/development/hd-camera-check.md).

For each mode (--hd-pack on, then off) the client logs in as skilltest1 /
SkillTest1 (char_id 150008) with --no-prefs and drives the camera through the
control socket the way a user does (input kinds with button / mods,
docs/development/ro-client-features/mcp-control.md §3.1):

  yaw     8 right drags of 112.5 px (45 degrees each, 0.4 degrees a pixel)
  tilt    Shift + right drag to 30 and to 75 degrees
  zoom    6 wheel notches out, then 12 in
  slow    16 frames, each a 3 px right drag (1.2 degrees; --slow-px), at
          pitch 40 and distance 262, to look for shimmer between frames
          (--parts slow --slow-px 1 for the 0.4-degree pass)

on prontera, veins and umbala (moved with @warp; nothing is spawned). Every
step's state.canvas.camera is kept in report.json. The images
(OUT/{mode}/{map}_*.png) are Gravity's art and stay out of git; --images
builds OUT/sbs/ (off left, on right) and OUT/strips/ (the slow frames) and
OUT/shimmer.json (frame-to-frame change of fine detail, see shimmer()).

Before the first run the character's rows are saved (manual_shots_case
snapshot), and after the last run they are put back and compared
(report.json "restored_equal").

  python tools/mcp/scenarios/camera_hd_case.py --client build/ro_client/Release/ro_client.exe \\
      --cwd . --out <hd-tools>/report/camera
"""
import argparse
import base64
import json
import os
import subprocess
import sys
import tempfile
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))  # tools/mcp/scenarios/ -> repo root
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402
from manual_shots_case import put_back, snapshot  # noqa: E402

# Cells: prontera as in manual_shots_case; veins and umbala are the steepest
# walkable spots of hd-texture-pack-report.md §6 (steep_spots.py).
MAPS = {"prontera": (156, 191), "veins": (257, 219), "umbala": (130, 212)}
DEG_PER_PX = 0.4      # client_events.cpp: camera.yaw += xrel * 0.4
TILT_PER_PX = 0.5     # camera_tilt.hpp degrees_per_pixel


class Cam:
    def __init__(self, client, out, report):
        self.c, self.out, self.report = client, out, report
        canvas = client.state(["canvas"])["canvas"]
        self.w, self.h = canvas["width"], canvas["height"]
        # Drags start a little above the hero (centre) and away from the
        # windows (basic info top left, minimap top right, chat bottom left).
        self.x, self.y = self.w * 0.5, self.h * 0.38

    def camera(self):
        return self.c.state(["canvas"])["canvas"]["camera"]

    def free_point(self):
        """A press point with no unit and no window under it: a right press
        on another player opens their menu instead of turning the camera
        (client_events.cpp), and other test runners may stand on the same
        cell. Tried from the default point outwards."""
        s = self.c.state(["units", "windows"])
        boxes = [u["box"] for u in s.get("units", []) if "box" in u]
        frames = [(f[0], f[1], f[0] + f[2], f[1] + f[3]) for f in s.get("window_frames", {}).values()]
        pad = 12
        def free(x, y):
            return not any(b[0] - pad <= x <= b[2] + pad and b[1] - pad <= y <= b[3] + pad for b in boxes + frames)
        cands = [(self.w * (0.5 + dx), self.h * (0.38 + dy)) for dy in (0, -0.08, 0.08, -0.14, 0.14, 0.2)
                 for dx in (0, -0.1, 0.1, -0.2, 0.2, -0.28, 0.28)]
        for x, y in cands:
            if free(x, y):
                return x, y
        raise RuntimeError("no free point for a right press")

    def drag(self, dx, dy, mods=None, steps=4):
        """A right drag of dx, dy pixels in `steps` motions, released where it ends."""
        x, y = self.free_point()
        actions = [{"kind": "down", "x": x, "y": y, "button": "right"}]
        for i in range(1, steps + 1):
            move = {"kind": "move", "x": x + dx * i / steps, "y": y + dy * i / steps}
            if mods:
                move["mods"] = mods
            actions.append(move)
        actions.append({"kind": "up", "x": x + dx, "y": y + dy, "button": "right"})
        self.c.input(actions)
        # Back to the start without a button (no turn: rotating is off).
        self.c.input([{"kind": "move", "x": x, "y": y}])
        self.report.append({"drag": [round(x), round(y), dx, dy], "mods": mods})
        time.sleep(0.25)

    def wheel(self, dy, notches):
        for _ in range(notches):
            self.c.input([{"kind": "wheel", "x": self.x, "y": self.y, "dy": dy}])
            time.sleep(0.08)
        time.sleep(0.3)

    def reset(self):
        """Right double clicks: turn (plain), tilt (Shift), zoom (Ctrl)."""
        x, y = self.free_point()
        for mods in (None, ["shift"], ["ctrl"]):
            action = {"kind": "click", "x": x, "y": y, "button": "right", "clicks": 2}
            if mods:
                action["mods"] = mods
            self.c.input([action])
            time.sleep(0.2)
        # Away from the hero's head so the cursor and its tooltip are off the scene.
        self.c.input([{"kind": "move", "x": self.w - 5, "y": self.h * 0.5}])
        time.sleep(0.4)

    def shot(self, name, settle=0.6):
        # The cursor (drawn by the client) off the scene, at the right edge.
        self.c.input([{"kind": "move", "x": self.w - 5, "y": self.h * 0.5}])
        time.sleep(settle)
        cam = self.camera()
        data = self.c.screenshot(native=True)
        with open(os.path.join(self.out, name + ".png"), "wb") as f:
            f.write(base64.b64decode(data["png_base64"]))
        self.report.append({"shot": name, "camera": cam, "frame_seq": data.get("frame_seq")})
        return cam


def run_map(cam, client, name, cell, checks, prefix, parts, slow_px):
    client.input([{"kind": "say", "text": f"@warp {name} {cell[0]} {cell[1]}"}])
    time.sleep(1.5)
    wait_until(lambda: not client.state(["scene"]).get("loading"), 30)
    time.sleep(3)
    scene = client.state(["scene", "hd_textures"])
    checks[f"{prefix} map"] = scene.get("map") == name
    cam.report.append({"map": name, "hd_textures": scene.get("hd_textures")})
    cam.reset()
    start = cam.camera()
    # yaw: 8 x 45 degrees
    for k in range(8 if "yaw" in parts else 0):
        got = cam.shot(f"{name}_yaw{k * 45:03d}")
        checks[f"{prefix} yaw {k * 45}"] = abs(got["yaw"] - start["yaw"] - k * 45) < 0.5
        cam.drag(45 / DEG_PER_PX, 0)
    if "yaw" in parts:
        checks[f"{prefix} yaw 360"] = abs(cam.camera()["yaw"] - start["yaw"] - 360) < 0.5
        cam.reset()
    if "tilt" in parts:
        tilt(cam, name, start, checks, prefix)
    if "zoom" in parts:
        zoom(cam, name, start, checks, prefix)
    if "slow" in parts:
        slow(cam, name, start, checks, prefix, slow_px)


def tilt(cam, name, start, checks, prefix):
    # Shift + right drag down tilts down: larger pitch
    cam.drag(0, (30 - start["pitch"]) / TILT_PER_PX, mods=["shift"])
    checks[f"{prefix} pitch 30"] = abs(cam.shot(f"{name}_pitch30")["pitch"] - 30) < 0.5
    cam.drag(0, (75 - 30) / TILT_PER_PX, mods=["shift"])
    checks[f"{prefix} pitch 75"] = abs(cam.shot(f"{name}_pitch75")["pitch"] - 75) < 0.5
    cam.reset()


def zoom(cam, name, start, checks, prefix):
    cam.wheel(-1, 6)
    far = cam.shot(f"{name}_zoom_far")
    cam.wheel(1, 12)
    near = cam.shot(f"{name}_zoom_near")
    checks[f"{prefix} zoom"] = far["distance"] > start["distance"] > near["distance"]
    cam.reset()


def slow(cam, name, start, checks, prefix, px):
    # slow turn: low and near, so the ground and walls fill the frame
    cam.drag(0, (40 - start["pitch"]) / TILT_PER_PX, mods=["shift"])
    cam.wheel(1, 4)  # 400 * 0.9^4 = 262
    cam.drag(30 / DEG_PER_PX, 0)  # a side view of the same place for every map
    before = cam.camera()
    for k in range(16):
        cam.shot(f"{name}_slow{k:02d}", settle=0.35)
        cam.drag(px, 0, steps=1)
    checks[f"{prefix} slow turn"] = abs(cam.camera()["yaw"] - before["yaw"] - 16 * px * DEG_PER_PX) < 0.5
    cam.reset()


def run_mode(args, mode, out, cwd, checks, report):
    mode_out = os.path.join(out, mode)
    os.makedirs(mode_out, exist_ok=True)
    control = os.path.join(mode_out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(mode_out, "client.log")
    command = [args.client, "--online", "--user", args.user, "--password", args.password, "--char", args.char_name,
               "--no-prefs", "--no-bgm", "--mute", "--hd-pack", mode, "--control", control, "--control-mode", "input"]
    proc = subprocess.Popen(command, cwd=cwd, stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    steps = report.setdefault(mode, [])
    try:
        client = ControlClient(control, connect_timeout=90)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 90):
            raise RuntimeError("not in game")
        time.sleep(3)
        cam = Cam(client, mode_out, steps)
        report.setdefault("canvas", client.state(["canvas"])["canvas"])
        for name in args.maps.split(","):
            try:
                run_map(cam, client, name, MAPS[name], checks, f"{mode} {name}", args.parts.split(","), args.slow_px)
            except Exception as error:
                report["errors"].append(f"{mode} {name}: {error!r}")
    except Exception as error:
        report["errors"].append(f"{mode}: {error!r}")
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)


def images(out, maps):
    """Side-by-side (off left, on right, half size) and frame strips."""
    from PIL import Image, ImageDraw
    os.makedirs(os.path.join(out, "sbs"), exist_ok=True)
    os.makedirs(os.path.join(out, "strips"), exist_ok=True)
    names = sorted(f[:-4] for f in os.listdir(os.path.join(out, "on")) if f.endswith(".png"))
    for name in names:
        if name.split("_")[0] not in maps or "_slow" in name:
            continue
        off_p, on_p = (os.path.join(out, m, name + ".png") for m in ("off", "on"))
        if not os.path.exists(off_p):
            continue
        off, on = Image.open(off_p).convert("RGB"), Image.open(on_p).convert("RGB")
        w, h = off.width // 2, off.height // 2
        sheet = Image.new("RGB", (w * 2 + 8, h), (255, 255, 255))
        sheet.paste(off.resize((w, h), Image.LANCZOS), (0, 0))
        sheet.paste(on.resize((on.width // 2, on.height // 2), Image.LANCZOS), (w + 8, 0))
        sheet.save(os.path.join(out, "sbs", name + "_sbs.png"))
    # Strips: the centre 640x360 of every other slow frame, off row above on row.
    for name in maps:
        rows = []
        for mode in ("off", "on"):
            frames = [os.path.join(out, mode, f"{name}_slow{k:02d}.png") for k in range(0, 16, 2)]
            frames = [Image.open(p).convert("RGB") for p in frames if os.path.exists(p)]
            if not frames:
                continue
            crops = []
            for f in frames:
                cw, ch = 640, 360
                left, top = (f.width - cw) // 2, (f.height - ch) // 2 + f.height // 8
                crops.append(f.crop((left, top, left + cw, top + ch)).resize((cw // 2, ch // 2), Image.LANCZOS))
            row = Image.new("RGB", (len(crops) * (crops[0].width + 4), crops[0].height + 18), (255, 255, 255))
            ImageDraw.Draw(row).text((4, 2), f"{name} {mode}", fill=(0, 0, 0))
            for i, c in enumerate(crops):
                row.paste(c, (i * (c.width + 4), 18))
            rows.append(row)
        if rows:
            strip = Image.new("RGB", (max(r.width for r in rows), sum(r.height for r in rows)), (255, 255, 255))
            y = 0
            for r in rows:
                strip.paste(r, (0, y))
                y += r.height
            strip.save(os.path.join(out, "strips", f"{name}_slow_strip.png"))
        # Full-size neighbours for close looks: frame 6 and 7, off and on.
        for mode in ("off", "on"):
            pair = [os.path.join(out, mode, f"{name}_slow{k:02d}.png") for k in (6, 7)]
            if all(os.path.exists(p) for p in pair):
                a, b = (Image.open(p).convert("RGB") for p in pair)
                cw, ch = 480, 300
                left, top = (a.width - cw) // 2, (a.height - ch) // 2 + a.height // 8
                both = Image.new("RGB", (cw * 2 + 4, ch), (255, 255, 255))
                both.paste(a.crop((left, top, left + cw, top + ch)), (0, 0))
                both.paste(b.crop((left, top, left + cw, top + ch)), (cw + 4, 0))
                both.save(os.path.join(out, "strips", f"{name}_slow06_07_{mode}.png"))


def shimmer(out, maps):
    """A rough number for shimmer between the slow frames: in the centre
    640x360 (no windows), the high-pass detail (|pixel minus its 3x3 mean|) of
    each frame, and how much of it changes from one frame to the next.
    `change / detail` near the same value for on and off means the sharper
    textures do not flicker more than the originals; a much larger value for
    on would be shimmer. Only a hint: the camera turn moves every pixel too."""
    from PIL import Image, ImageChops, ImageFilter, ImageStat
    result = {}
    for name in maps:
        for mode in ("off", "on"):
            details, changes, prev = [], [], None
            for k in range(16):
                p = os.path.join(out, mode, f"{name}_slow{k:02d}.png")
                if not os.path.exists(p):
                    break
                img = Image.open(p).convert("L")
                left, top = (img.width - 640) // 2, (img.height - 360) // 2 + img.height // 8
                img = img.crop((left, top, left + 640, top + 360))
                hp = ImageChops.difference(img, img.filter(ImageFilter.BoxBlur(1)))  # |pixel - 3x3 mean|
                details.append(ImageStat.Stat(hp).mean[0])
                if prev is not None:
                    changes.append(ImageStat.Stat(ImageChops.difference(hp, prev)).mean[0])
                prev = hp
            if changes:
                d, c = sum(details) / len(details), sum(changes) / len(changes)
                result[f"{name} {mode}"] = {"detail": round(d, 3), "change": round(c, 3), "ratio": round(c / d, 3),
                                            "max_change": round(max(changes), 3)}
    with open(os.path.join(out, "shimmer.json"), "w", encoding="utf-8") as f:
        json.dump(result, f, indent=1)
    return result


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", default="build/ro_client/Release/ro_client.exe")
    parser.add_argument("--cwd", default=REPO_ROOT, help="the folder with assets/twro and assets/hd")
    parser.add_argument("--out", default=os.path.join(tempfile.gettempdir(), "camera_hd"))
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-name", default="SkillTest1")
    parser.add_argument("--char-id", type=int, default=150008)
    parser.add_argument("--modes", default="on,off")
    parser.add_argument("--maps", default="prontera,veins,umbala")
    parser.add_argument("--parts", default="yaw,tilt,zoom,slow")
    parser.add_argument("--slow-px", type=float, default=3, help="right drag per slow frame (0.4 degrees a pixel)")
    parser.add_argument("--images-only", action="store_true", help="only build sbs/ and strips/ from earlier shots")
    args = parser.parse_args()
    args.client = os.path.abspath(args.client)
    cwd, out = os.path.abspath(args.cwd), os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    maps = args.maps.split(",")
    if args.images_only:
        images(out, maps)
        print(json.dumps(shimmer(out, maps), indent=1))
        return 0

    report = {"checks": {}, "errors": []}
    checks = report["checks"]
    cid = args.char_id
    account = sql(f"select account_id from `char` where char_id={cid}")
    if sql(f"select online from `char` where char_id={cid}") != "0":
        raise SystemExit("the character must be offline")
    snap = snapshot(cid, account)
    with open(os.path.join(out, "snapshot.json"), "w", encoding="utf-8") as f:
        json.dump(snap, f, indent=1, ensure_ascii=False)
    try:
        for mode in args.modes.split(","):
            run_mode(args, mode, out, cwd, checks, report)
            wait_until(lambda: sql(f"select online from `char` where char_id={cid}") == "0", 30)
            time.sleep(3)
    finally:
        wait_until(lambda: sql(f"select online from `char` where char_id={cid}") == "0", 30)
        time.sleep(3)
        put_back(cid, account, snap)
        now = snapshot(cid, account)
        report["restored_equal"] = now == snap
        if now != snap:
            report["restored_diff"] = {k: {"before": snap[k]["rows"], "after": now[k]["rows"]}
                                       for k in snap if now[k] != snap[k]}
    images(out, maps)
    report["shimmer"] = shimmer(out, maps)
    report["passed"] = bool(checks) and all(checks.values()) and not report["errors"] and report["restored_equal"]
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    print(json.dumps({k: report.get(k) for k in ("errors", "restored_equal", "passed")}, ensure_ascii=False, indent=1))
    print("failed checks:", [k for k, v in checks.items() if not v])
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
