"""Build an HD texture pack (assets/hd/*.grf) for one or more maps with a 4x
AI upscaler. See docs/3-features/31-render/313-hd-texture-pack.md (step 3) for the tool
and model choice, and docs/1-guide/103-tools-usage.md for setup.

The pack and every image this writes are derived from Gravity's assets:
keep them on this machine (WORK and the output GRF must stay out of git).

Steps per map texture (ro_grf_tool map-textures lists them the way the
client resolves them: GND ground textures, the placed RSMs' textures, water
frames):
  1. extract from the twRO GRFs into WORK/orig/<archive path>
  2. magenta key (read_bmp's rule, ro_core/src/texture.cpp) -> alpha, then
     every keyed texel takes the colour of the nearest visible texel, so the
     upscaler never sees magenta (step 2: magenta upscaled gives pink fringes
     and green ringing)
  3. pad the edges (--pad-ground / --pad-model) so the model sees context at
     the border, upscale RGB 4x with the model, crop the padding off
  4. alpha upscaled separately (--alpha lanczos|model); cut-out textures get
     the dark rim the original shows round its edges (--rim)
  5. textures over --max-side at 4x, or in a map over --budget-mb, are
     made at 2x instead (the 4x result box-filtered down) or left out
  6. WebP (--webp lossless or a quality 1-100), stored under the original
     .bmp/.tga/.jpg archive path; the client tells WebP by its header
  7. ro_grf_tool pack --list ... --level 0 (WebP is already compressed)

Results are cached in WORK/cache by a hash of the source bytes and the
settings, so a rerun only does what changed; stop it any time and run again.

needs (outside the repo, e.g. <hd-tools>/venv):
  torch with CUDA, spandrel, Pillow, numpy, scipy

usage:
  python -I tools/hd/build_hd_pack.py --map prontera --work <hd-tools>/work
      --model <hd-tools>/models/4x-PBRify_RPLKSRd_V3.pth
      [--model-ground <hd-tools>/models/4x-PBRify_UpscalerDAT2_V1.pth]
      [--out assets/hd/prontera-hd.grf] [--assets assets/twro] [--grf-tool PATH]
      [--map ... | --all-maps] [--pad-ground wrap] [--pad-model reflect] [--pad 8]
      [--alpha model|lanczos] [--rim 0.5] [--color-fix 2] [--webp 90|lossless] [--tile 512] [--jobs N]
      [--max-side 2048] [--budget-mb 1024]
      [--limit N] [--stats FILE.json]
"""
import argparse
import hashlib
import json
import os
import subprocess
import sys
import time
from concurrent.futures import ThreadPoolExecutor

import numpy as np
from PIL import Image

SCALE = 4
# Bump when the image processing changes so old cache entries are not reused.
PIPELINE_VERSION = 1


def find_repo_root():
    here = os.path.dirname(os.path.abspath(__file__))
    return os.path.dirname(os.path.dirname(here))


def default_grf_tool(root):
    for build in ("build/tools/Release/ro_grf_tool.exe", "build/tools/ro_grf_tool", "dist/ro_grf_tool.exe"):
        path = os.path.join(root, build)
        if os.path.exists(path):
            return path
    return "ro_grf_tool"


def base_grfs(assets):
    # Mount order of hd_pack::order_base_grfs() (ro_client/src/app/hd_pack.hpp):
    # data0.grf first, data.grf last, the others in between by name.
    names = sorted((n for n in os.listdir(assets) if n.lower().endswith(".grf")), key=str.lower)
    first = [n for n in names if n.lower() == "data0.grf"]
    last = [n for n in names if n.lower() == "data.grf"]
    middle = [n for n in names if n not in first and n not in last]
    return [os.path.join(assets, n) for n in first + middle + last]


def list_textures(args):
    """The textures (kind, archive path) and each map's own paths."""
    per_map_file = os.path.join(args.work, "per_map.tsv")
    cmd = [args.grf_tool, "map-textures", "--per-map", per_map_file]
    for grf in base_grfs(args.assets):
        cmd += ["--grf", grf]
    if args.all_maps:
        cmd.append("--all-maps")
    for name in args.map:
        cmd += ["--map", name]
    cmd += ["--extract", os.path.join(args.work, "orig")]
    run = subprocess.run(cmd, capture_output=True)
    sys.stderr.write(run.stderr.decode("utf-8", "replace"))
    if run.returncode != 0:
        raise SystemExit("map-textures failed")
    rows = []
    for line in run.stdout.decode("utf-8").splitlines():
        kind, path, status = line.split("\t")
        if status == "ok":
            rows.append((kind, path))
    per_map = {}
    with open(per_map_file, encoding="utf-8") as f:
        for line in f:
            name, _, path = line.rstrip("\n").split("\t")
            per_map.setdefault(name, []).append(path)
    return rows, per_map


# Video memory of an RGBA8 texture with its full mipmap chain: 4 bytes per
# texel, x 4/3 for the mipmaps (1 + 1/4 + 1/16 + ...). The client uploads HD
# textures as GL_RGBA8 (ro_client/src/render/map_renderer.cpp upload_texture).
def vram_mb(w, h, scale):
    return w * h * scale * scale * 4 * 4 / 3 / 2**20


def plan_scales(sizes, per_map, max_side, budget_mb):
    """Scale per texture: 4, 2, or 1 (left out, the client reads the original).

    --max-side: a texture whose 4x result would be wider or taller than
    max_side is made at 2x, and left out when 2x is still too big. Then, per
    map, while the estimated video memory of its textures is over budget_mb,
    the largest 4x texture goes to 2x, and once none is left at 4x, the
    largest 2x texture is left out. A texture shared by several maps keeps
    the lowest scale any of them gave it. Returns the scales and the
    per-map estimate with them."""
    scale = {}
    for path, (w, h) in sizes.items():
        side = max(w, h)
        scale[path] = SCALE if side * SCALE <= max_side else 2 if side * 2 <= max_side else 1
    if budget_mb > 0:
        for paths in per_map.values():
            # Ties (same size) go by path: a set's order changes with Python's
            # per-process string hashing, and the plan must not change between
            # runs (each change re-upscales textures the cache already has).
            own = sorted({p for p in paths if p in sizes}, key=lambda p: (-sizes[p][0] * sizes[p][1], p))
            local = {p: scale[p] for p in own}
            total = sum(vram_mb(*sizes[p], local[p]) for p in own)
            for lower_to in (2, 1):
                for p in own:
                    if total <= budget_mb:
                        break
                    if local[p] > lower_to:
                        total -= vram_mb(*sizes[p], local[p]) - vram_mb(*sizes[p], lower_to)
                        local[p] = lower_to
            for p in own:
                scale[p] = min(scale[p], local[p])
    estimate = {name: sum(vram_mb(*sizes[p], scale[p]) for p in set(paths) if p in sizes)
                for name, paths in per_map.items()}
    return scale, estimate


def magenta_key(rgb):
    # read_bmp (ro_core/src/texture.cpp), after roBrowserLegacy
    # src/Utils/Texture.js removeMagenta: R > 230, G < 20, B > 230.
    return (rgb[..., 0] > 230) & (rgb[..., 1] < 20) & (rgb[..., 2] > 230)


def bleed(rgb, hidden):
    """Every hidden texel takes the colour of the nearest visible one."""
    if not hidden.any() or hidden.all():
        return rgb
    from scipy import ndimage
    rows, cols = ndimage.distance_transform_edt(hidden, return_distances=False, return_indices=True)
    return rgb[rows, cols]


def load_source(path):
    """RGB (uint8 HxWx3) and alpha (uint8 HxW or None when fully opaque)."""
    image = Image.open(path)
    image.load()
    ext = os.path.splitext(path)[1].lower()
    if ext == ".tga":  # TGA keeps its own alpha channel (read_tga, no colour key)
        rgba = np.asarray(image.convert("RGBA"))
        rgb, alpha = rgba[..., :3].copy(), rgba[..., 3].copy()
    else:
        rgb = np.asarray(image.convert("RGB")).copy()
        alpha = None
        if ext == ".bmp":
            key = magenta_key(rgb)
            if key.any():
                alpha = np.where(key, 0, 255).astype(np.uint8)
    if alpha is not None and alpha.min() == 255:
        alpha = None
    if alpha is not None:
        rgb = bleed(rgb, alpha == 0)
    return rgb, alpha


class Upscaler:
    def __init__(self, model_path, tile):
        import torch
        import spandrel
        self.torch = torch
        descriptor = spandrel.ModelLoader().load_from_file(model_path)
        if descriptor.scale != SCALE:
            raise SystemExit(f"{model_path}: scale {descriptor.scale}, need {SCALE}")
        self.model = descriptor.model.cuda().eval()
        self.tile = tile

    def _run(self, x):
        torch = self.torch
        # fp32: bfloat16 autocast was slower on an RTX 3090 (prontera: 34.9 s vs 21-23 s).
        with torch.inference_mode():
            return self.model(x)

    def __call__(self, rgb):
        """uint8 HxWx3 -> uint8 (4H)x(4W)x3."""
        torch = self.torch
        x = torch.from_numpy(rgb).cuda().permute(2, 0, 1)[None].float().div_(255)
        h, w = rgb.shape[:2]
        if h <= self.tile and w <= self.tile:
            y = self._run(x)
        else:
            # Tiles with 16 texels of overlap; each keeps its centre part.
            overlap = 16
            y = torch.zeros((1, 3, h * SCALE, w * SCALE), device="cuda")
            step = self.tile - 2 * overlap
            for top in range(0, h, step):
                for left in range(0, w, step):
                    t0, l0 = max(0, top - overlap), max(0, left - overlap)
                    t1, l1 = min(h, top + step + overlap), min(w, left + step + overlap)
                    part = self._run(x[..., t0:t1, l0:l1])
                    bt, bl = min(h, top + step), min(w, left + step)
                    y[..., top * SCALE:bt * SCALE, left * SCALE:bl * SCALE] = part[
                        ..., (top - t0) * SCALE:(bt - t0) * SCALE, (left - l0) * SCALE:(bl - l0) * SCALE]
        out = y[0].clamp(0, 1).mul(255).round().byte().permute(1, 2, 0).cpu().numpy()
        return out


def pad_image(a, pad, mode):
    if mode == "none" or pad == 0:
        return a
    numpy_mode = {"wrap": "wrap", "reflect": "reflect", "edge": "edge"}[mode]
    pad = min(pad, a.shape[0] - 1, a.shape[1] - 1) if numpy_mode == "reflect" else pad
    widths = ((pad, pad), (pad, pad)) + (((0, 0),) if a.ndim == 3 else ())
    return np.pad(a, widths, mode=numpy_mode)


def crop(a, pad, mode):
    if mode == "none" or pad == 0:
        return a
    s = pad * SCALE
    return a[s:-s, s:-s]


def color_fix(big, rgb, sigma, mode):
    """Low-frequency colour transfer back to the source. The PBRify models
    brighten and tint (prt_도시01: mean RGB 219,212,204 -> 226,216,211); this
    adds blur(source) - blur(downscaled result), upsampled, so local average
    colours match the original and the model's detail stays."""
    from scipy import ndimage
    h, w = rgb.shape[:2]
    small = np.asarray(Image.fromarray(big).resize((w, h), Image.BOX)).astype(np.float32)
    nd_mode = {"wrap": "wrap", "reflect": "mirror", "edge": "nearest", "none": "nearest"}[mode]
    diff = (ndimage.gaussian_filter(rgb.astype(np.float32), (sigma, sigma, 0), mode=nd_mode)
            - ndimage.gaussian_filter(small, (sigma, sigma, 0), mode=nd_mode))
    diff = ndimage.zoom(diff, (SCALE, SCALE, 1), order=1, mode="nearest", grid_mode=True)
    return np.clip(big.astype(np.float32) + diff, 0, 255).round().astype(np.uint8)


def upscale_texture(up, rgb, alpha, pad, mode, alpha_mode):
    h, w = rgb.shape[:2]
    p = pad if mode != "reflect" else min(pad, h - 1, w - 1)
    big = crop(up(pad_image(rgb, p, mode)), p, mode)
    if alpha is None:
        return big, None
    if alpha_mode == "model":
        grey = np.repeat(alpha[..., None], 3, axis=2)
        a = crop(up(pad_image(grey, p, mode)), p, mode).mean(axis=2).round().astype(np.uint8)
    else:
        a = np.asarray(Image.fromarray(alpha).resize((w * SCALE, h * SCALE), Image.LANCZOS))
    return big, a


def rim_darken(rgb, alpha, scale, width):
    """Darken the rim of a cut-out the way the original texture looks.

    The original BMP's keyed texels are (0, 0, 0, 0) (read_bmp,
    ro_core/src/texture.cpp) and the client samples it bilinearly
    (map_renderer.cpp, GL_LINEAR), so round every cut-out edge the colour is
    mixed with black: at the alpha 0.5 edge (alpha to coverage) it is half as
    bright, and full colour half a source texel in. That rim reads as the
    dark outline of leaves, vines and ropes. A 4x texture has the same mix
    over a quarter of the width, so the outline all but goes
    (docs/3-features/31-render/314-hd-texture-pack-report.md section 11.6). This puts it
    back: a texel d HD texels inside the edge is multiplied by
    0.5 + 0.5 * d / (width * scale), up to 1, with d from a distance transform
    of the upscaled alpha (so the rim follows the model's smooth outline, not
    the original's stair steps). width is in source texels; 0 = off."""
    if alpha is None or width <= 0:
        return rgb
    from scipy import ndimage
    inside = alpha >= 128
    if inside.all() or not inside.any():
        return rgb
    # Distance from a visible texel's centre to the nearest hidden texel's
    # centre, less half a texel: the distance to the edge between them.
    d = np.maximum(ndimage.distance_transform_edt(inside) - 0.5, 0.0)
    factor = np.clip(0.5 + 0.5 * d / (width * scale), 0.0, 1.0)
    return (rgb.astype(np.float32) * factor[..., None]).round().astype(np.uint8)


def rim_width(vpath, alpha, rim):
    """--rim for this texture: only colour-keyed BMPs, whose keyed texels the
    original reads as black. A TGA keeps the colour stored under its alpha
    (read_tga), so its original has no black rim."""
    return rim if alpha is not None and vpath.lower().endswith(".bmp") else 0.0


def cache_settings(model_id, pad, mode, alpha_mode, webp, color_fix, scale, rim):
    """The settings part of a cache key. rim is this texture's own width
    (rim_width), so textures it does not touch keep their key and cache."""
    return (f"v{PIPELINE_VERSION}|{model_id}|{pad}|{mode}|{alpha_mode}|{webp}|{color_fix}"
            + ("|x2" if scale == 2 else "") + (f"|rim{rim:g}" if rim > 0 else ""))


def halve(rgb, alpha):
    """A 4x result taken down to 2x: 2 x 2 box average (the client's mipmap
    filter, ro::half_texture), which keeps thin cut-outs' coverage."""
    h, w = rgb.shape[0] // 2, rgb.shape[1] // 2
    rgb = np.asarray(Image.fromarray(rgb).resize((w, h), Image.BOX))
    if alpha is not None:
        alpha = np.asarray(Image.fromarray(alpha).resize((w, h), Image.BOX))
    return rgb, alpha


def encode_webp(rgb, alpha, path, webp):
    image = Image.fromarray(rgb) if alpha is None else Image.fromarray(np.dstack([rgb, alpha]))
    tmp = path + ".part"
    if webp == "lossless":
        image.save(tmp, "WEBP", lossless=True, quality=100, method=4, exact=False)
    else:
        image.save(tmp, "WEBP", quality=int(webp), alpha_quality=100, method=6, exact=False)
    os.replace(tmp, path)


def peak_ram_mb():
    """Peak working set of this process (Windows), else peak RSS."""
    try:
        if os.name == "nt":
            import ctypes
            from ctypes import wintypes

            class Counters(ctypes.Structure):
                _fields_ = [("cb", wintypes.DWORD), ("PageFaultCount", wintypes.DWORD)] + [
                    (n, ctypes.c_size_t) for n in ("PeakWorkingSetSize", "WorkingSetSize", "QuotaPeakPagedPoolUsage",
                                                   "QuotaPagedPoolUsage", "QuotaPeakNonPagedPoolUsage",
                                                   "QuotaNonPagedPoolUsage", "PagefileUsage", "PeakPagefileUsage")]
            counters = Counters()
            counters.cb = ctypes.sizeof(counters)
            psapi = ctypes.WinDLL("psapi")
            kernel32 = ctypes.WinDLL("kernel32")
            kernel32.GetCurrentProcess.restype = wintypes.HANDLE
            psapi.GetProcessMemoryInfo.argtypes = [wintypes.HANDLE, ctypes.POINTER(Counters), wintypes.DWORD]
            psapi.GetProcessMemoryInfo(kernel32.GetCurrentProcess(), ctypes.byref(counters), counters.cb)
            return round(counters.PeakWorkingSetSize / 2**20)
        import resource
        return round(resource.getrusage(resource.RUSAGE_SELF).ru_maxrss / 1024)
    except Exception:
        return None


def file_sha1(path):
    with open(path, "rb") as f:
        return hashlib.sha1(f.read()).hexdigest()


def main():
    sys.stdout.reconfigure(encoding="utf-8")  # Hangul archive paths on a CP950 console
    root = find_repo_root()
    ap =argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--map", action="append", default=[])
    ap.add_argument("--all-maps", action="store_true")
    ap.add_argument("--work", required=True, help="cache folder outside the repo")
    ap.add_argument("--model", required=True, help="4x model file spandrel can load (.pth/.safetensors)")
    ap.add_argument("--model-ground",
                    help="another 4x model for the ground (GND) textures; default: --model. Water and "
                         "RSM model textures always use --model")
    ap.add_argument("--out", help="output GRF (default: <repo>/assets/hd/<map>-hd.grf)")
    ap.add_argument("--assets", default=os.path.join(root, "assets", "twro"))
    ap.add_argument("--grf-tool", default=default_grf_tool(root))
    ap.add_argument("--pad", type=int, default=8, help="source texels padded on each side")
    ap.add_argument("--pad-ground", default="wrap", choices=["wrap", "reflect", "edge", "none"])
    ap.add_argument("--pad-model", default="reflect", choices=["wrap", "reflect", "edge", "none"])
    ap.add_argument("--alpha", default="model", choices=["lanczos", "model"])
    ap.add_argument("--rim", type=float, default=0.5,
                    help="dark rim round cut-out edges, in source texels, like the original's bilinear "
                         "mix with its black keyed texels; 0 = off")
    ap.add_argument("--color-fix", type=float, default=2.0,
                    help="blur radius (source texels) of the colour transfer back to the source; 0 = off")
    ap.add_argument("--webp", default="90", help="lossless or a quality 1-100")
    ap.add_argument("--tile", type=int, default=512, help="largest side run in one piece")
    ap.add_argument("--max-side", type=int, default=2048,
                    help="largest side after upscaling: 4x results over it are made at 2x, 2x over it are "
                         "left out (client decode limit: 4096x4096)")
    ap.add_argument("--budget-mb", type=float, default=1024,
                    help="estimated video memory per map (RGBA8 + mipmaps); over it the largest textures "
                         "go to 2x, then are left out; 0 = no budget")
    ap.add_argument("--jobs", type=int, default=max(1, (os.cpu_count() or 2) - 2), help="WebP encoder threads")
    ap.add_argument("--limit",type=int, default=0, help="only the first N textures (testing)")
    ap.add_argument("--stats", help="write timings and sizes as JSON")
    args = ap.parse_args()
    if not args.map and not args.all_maps:
        ap.error("--map NAME or --all-maps")
    if args.webp != "lossless" and not (args.webp.isdigit() and 1 <= int(args.webp) <= 100):
        ap.error("--webp must be lossless or 1..100")
    out = args.out or os.path.join(root, "assets", "hd", ("all" if args.all_maps else "_".join(args.map)) + "-hd.grf")

    t_start = time.time()
    os.makedirs(args.work, exist_ok=True)  # map-textures writes per_map.tsv there
    rows, per_map = list_textures(args)
    if args.limit:
        rows = rows[:args.limit]
    sizes = {}
    for _, vpath in rows:
        with Image.open(os.path.join(args.work, "orig", vpath)) as probe:
            sizes[vpath] = probe.size
    scales, estimate = plan_scales(sizes, per_map, args.max_side, args.budget_mb)
    t_list = time.time() - t_start
    model_ids = {"": file_sha1(args.model)[:12]}
    if args.model_ground:
        model_ids["ground"] = file_sha1(args.model_ground)[:12]
    cache = os.path.join(args.work, "cache")
    os.makedirs(cache, exist_ok=True)

    ups = {}  # model file -> Upscaler, loaded on first use
    worst = sorted(estimate.items(), key=lambda item: -item[1])[:10]
    stats = {"textures": len(rows), "cached": 0, "same_as_other": 0, "upscaled": 0, "skipped": 0,
             "src_px": 0, "hd_px": 0, "webp_bytes": 0,
             "at_4x": sum(s == SCALE for s in scales.values()), "at_2x": sum(s == 2 for s in scales.values()),
             "left_out": sum(s == 1 for s in scales.values()),
             "vram_worst_mb": {name: round(mb) for name, mb in worst},
             "load_s": 0.0, "gpu_s": 0.0, "fix_s": 0.0, "encode_s": 0.0, "list_extract_s": round(t_list, 2),
             "max_vram_mb": 0, "failed": [], "per_texture": []}
    entries, pending = [], []  # (cache file, archive path) for the pack
    started = set()  # cache files being made in this run

    def failed(vpath, error):
        # One bad texture must not lose an hour of work: it is left out of the
        # pack (the client then reads the original) and listed in the stats.
        stats["failed"].append({"path": vpath, "error": f"{type(error).__name__}: {error}"})
        print(f"FAILED {vpath}: {type(error).__name__}: {error}", flush=True)

    def encode_job(big, big_alpha, rgb, mode, dest, record, scale, rim):
        record.update(fix_s=0.0, encode_s=0.0)
        try:
            t = time.time()
            if args.color_fix > 0:
                big = color_fix(big, rgb, args.color_fix, mode)
            big = rim_darken(big, big_alpha, SCALE, rim)
            if scale == 2:
                big, big_alpha = halve(big, big_alpha)
            record["fix_s"] = round(time.time() - t, 3)
            t = time.time()
            encode_webp(big, big_alpha, dest, args.webp)
            record["encode_s"] = round(time.time() - t, 3)
            record["bytes"] = os.path.getsize(dest)
        except Exception as error:  # noqa: BLE001 - reported, the texture is left out
            record["error"] = error
        return record

    # The GPU part is short (~0.1 s for 256x256); the colour fix and WebP
    # encoding are CPU-bound and mostly run outside the GIL (scipy, libwebp),
    # so they go to a thread pool.
    with ThreadPoolExecutor(max_workers=args.jobs) as pool:
        for i, (kind, vpath) in enumerate(rows):
            src = os.path.join(args.work, "orig", vpath)
            mode = args.pad_model if kind == "model" else args.pad_ground
            scale = scales[vpath]
            if scale == 1:
                print(f"[{i + 1}/{len(rows)}] {vpath}: {sizes[vpath][0]}x{sizes[vpath][1]} left out "
                      f"(--max-side {args.max_side}, --budget-mb {args.budget_mb:g})", flush=True)
                stats["skipped"] += 1
                continue
            model_path = args.model_ground if kind == "ground" and args.model_ground else args.model
            try:
                # Read first: whether it has alpha decides the key (--rim).
                t0 = time.time()
                rgb, alpha = load_source(src)
                t_load = time.time() - t0
            except Exception as error:  # noqa: BLE001 - reported, the texture is left out
                failed(vpath, error)
                continue
            rim = rim_width(vpath, alpha, args.rim)
            settings = cache_settings(model_ids["ground" if model_path != args.model else ""], args.pad, mode,
                                      args.alpha, args.webp, args.color_fix, scale, rim)
            key = hashlib.sha1((file_sha1(src) + settings).encode()).hexdigest()
            dest = os.path.join(cache, key[:2], key + ".webp")
            entries.append((dest, vpath))
            if os.path.exists(dest):
                stats["cached"] += 1
                continue
            # The same bytes under another path (e.g. water frames shared by
            # two water types) give the same key: make it once. Two encoders
            # writing one .part file at the same time fail the rename.
            if dest in started:
                stats["same_as_other"] += 1
                continue
            started.add(dest)
            os.makedirs(os.path.dirname(dest), exist_ok=True)
            t1 = time.time()
            try:
                if model_path not in ups:
                    ups[model_path] = Upscaler(model_path, args.tile)
                big, big_alpha = upscale_texture(ups[model_path], rgb, alpha, args.pad, mode, args.alpha)
            except Exception as error:  # noqa: BLE001 - reported, the texture is left out
                entries.pop()
                failed(vpath, error)
                continue
            t2 = time.time()
            stats["load_s"] += t_load
            stats["gpu_s"] += t2 - t1
            stats["upscaled"] += 1
            record = {"path": vpath, "kind": kind, "model": os.path.basename(model_path),
                      "w": int(rgb.shape[1]), "h": int(rgb.shape[0]), "alpha": alpha is not None,
                      "scale": scale, "gpu_s": round(t2 - t1, 3)}
            pending.append(pool.submit(encode_job, big, big_alpha, rgb, mode, dest, record, scale, rim))
            # Keep at most a few images per worker in memory (all maps: ~11k).
            while sum(not job.done() for job in pending) > 4 * args.jobs:
                time.sleep(0.05)
            print(f"[{i + 1}/{len(rows)}] {vpath} {rgb.shape[1]}x{rgb.shape[0]} x{scale} gpu {t2 - t1:.2f}s",
                  flush=True)
        t_wait = time.time()
        for job in pending:
            record = job.result()
            if "error" in record:
                failed(record.pop("path"), record.pop("error"))
                continue
            stats["encode_s"] += record["encode_s"]
            stats["fix_s"] += record["fix_s"]
            stats["per_texture"].append(record)
        stats["encode_wait_s"] = round(time.time() - t_wait, 2)
    entries = [(dest, vpath) for dest, vpath in entries if os.path.exists(dest)]
    for dest, vpath in entries:
        with Image.open(dest) as im:
            stats["hd_px"] += im.size[0] * im.size[1]
        stats["src_px"] += sizes[vpath][0] * sizes[vpath][1]
        stats["webp_bytes"] += os.path.getsize(dest)
    if ups:
        stats["max_vram_mb"] = round(next(iter(ups.values())).torch.cuda.max_memory_allocated() / 2**20)
    stats["peak_ram_mb"] = peak_ram_mb()

    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    list_file = os.path.join(args.work, "pack.list")
    with open(list_file, "w", encoding="utf-8") as f:
        f.write("".join(f"{os.path.abspath(dest)}\t{vpath}\n" for dest, vpath in entries))
    tmp = out + ".part"
    if os.path.exists(tmp):
        os.remove(tmp)
    t0 = time.time()
    subprocess.run([args.grf_tool, "pack", tmp, "--list", list_file, "--level", "0"], check=True)
    os.replace(tmp, out)
    stats["pack_s"] = round(time.time() - t0, 2)
    stats["grf_bytes"] = os.path.getsize(out)
    stats["total_s"] = round(time.time() - t_start, 2)
    for k in ("load_s", "gpu_s", "fix_s", "encode_s"):
        stats[k] = round(stats[k], 2)
    print(json.dumps({k: v for k, v in stats.items() if k != "per_texture"}, ensure_ascii=False))
    print("wrote", out)
    if args.stats:
        with open(args.stats, "w", encoding="utf-8") as f:
            json.dump(stats, f, ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main()
