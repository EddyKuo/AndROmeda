"""Roofs: curved tiles with lifted corners, pointed pavilions, rounded thatch."""
import math
import random

from mathutils import Vector, noise

from builder import turn

# One row of tiles across: a shallow pan, then a round tile. (across, up, u)
TILE_ROW = [(0, -0.05, 0), (0.17, -0.03, 0.17), (0.27, 0.0, 0.27), (0.31, 0.12, 0.32), (0.39, 0.22, 0.40),
            (0.5, 0.26, 0.5), (0.61, 0.22, 0.60), (0.69, 0.12, 0.68), (0.73, 0.0, 0.73), (0.83, -0.03, 0.83), (1, -0.05, 1)]
# The low ridge down a hip or a gable's edge. (right, up, v)
HIP_BAR = [(-0.26, -0.3, 0), (-0.24, 0.12, 0.4), (-0.17, 0.2, 0.5), (0, 0.27, 0.6), (0.17, 0.2, 0.5), (0.24, 0.12, 0.4),
           (0.26, -0.3, 0)]
COURSE = 0.62  # cells a round tile is long
COURSES_SHOWN = 6  # courses in one height of the tile picture
LAP = 0.075  # how high a course's lower end stands on the one below, at a pitch of 0.62


def tile_tone(rng, x, y, seed):
    """The colour of one tile: grey, each a little different, in patches of newer darker tiles,
    older paler ones and some with lichen."""
    at = Vector((x * 0.16, y * 0.16, seed * 1.7))
    grey = rng.uniform(0.84, 1.08) * (1.0 + 0.10 * noise.noise(at * 2.5))
    age = noise.noise(at)
    if age > 0.28:  # replaced not long ago: darker, a little blue
        k = min(1.0, (age - 0.28) * 4)
        tone = (1 - 0.20 * k, 1 - 0.18 * k, 1 - 0.12 * k)
    elif age < -0.25:  # old: paler and warmer
        k = min(1.0, (-0.25 - age) * 4)
        tone = (1 + 0.10 * k, 1 + 0.07 * k, 1 + 0.01 * k)
    else:
        tone = (1.0, 1.0, 1.0)
    lichen = noise.noise(at * 1.9 + Vector((7.3, 1.1, 0)))
    if lichen > 0.35:
        k = min(1.0, (lichen - 0.35) * 3) * rng.uniform(0.4, 1.0)
        tone = (tone[0] * (1 - 0.08 * k), tone[1] * (1 + 0.02 * k), tone[2] * (1 - 0.20 * k))
    return tuple(c * grey for c in tone)


def hip_bar(pitch):
    """The hip ridge, slimmer where the tiles are small."""
    k = min(1.0, pitch / 0.62)
    return [(x * k, up * k, v) for x, up, v in HIP_BAR]


class Roof:
    """A curved tiled roof over a rectangle.

    w, d      size at the eaves
    z, rise   height of the eaves, and from there to the top
    inset     None for a ridge; a number for a skirt roof that deep
    gable     0 hipped; 0..1 hip-and-gable, the share of the slope the end
              roofs climb; None plain gables without hips
    tone      the colour of one tile, as tile_tone()
    ridge     what the ridge and the hips are made of
    """

    def __init__(self, w, d, z, rise, inset=None, gable=0.45, curve=0.45, lift=0.9, push=0.35, pitch=0.62, steps=7,
                 tone=tile_tone, ridge="ridge"):
        rows = max(4, 2 * round(w / pitch / 2))
        self.pitch = w / rows
        self.hw, self.hd, self.z, self.rise = w / 2, d / 2, z, rise
        self.curve, self.steps = curve, steps
        self.tone, self.ridge = tone, ridge
        self.seed, self.faces = round(w * 7 + d * 3 + z * 11 + rise), 0
        self.deep = self.hd if inset is None else inset
        self.skirt, self.plain = inset is not None, inset is None and gable is None
        if self.skirt:
            self.tg, self.end = 1.0, self.deep
        elif self.plain:
            self.tg, self.end = 0.0, 0.0
        else:
            self.tg = gable or 1.0
            end = self.hd * gable * 0.95 if gable else min(self.hd, self.hw * 0.8)
            self.end = max(1, round(end / self.pitch)) * self.pitch
        self.lift, self.push = (0.0, 0.0) if self.plain else (lift, push)
        self.reach = max(2.0, min(self.hw, self.hd) * 0.95)
        self.corner = 1.0  # how far a corner moves along the eave for each cell outwards

    def height(self, t):
        return self.z + self.rise * ((1 - self.curve) * t + self.curve * t * t)

    def place(self, along, half, t, out):
        """A point of the slope facing -y; its hip is at `half` for this t. Corners rise and reach out."""
        near = 0.0 if self.plain else max(0.0, 1 - max(0.0, half - abs(along)) / self.reach)
        k = near ** 2.4 * (1 - t) ** 1.6
        side = math.copysign(1, along) if along else 0
        return Vector((along + side * self.push * self.corner * k, -out - self.push * k, self.height(t) + self.lift * k))

    def slope(self, b, half0, out0, deep, end, tg, full):
        """One face towards -y. half0 is half the eave, out0 its distance from the middle of the roof."""
        rows = max(2, round(2 * half0 / self.pitch))
        pitch = 2 * half0 / rows
        rng = random.Random(rows)

        def point(x, t):
            return self.place(x, half0 - (end * t / tg if tg else 0), t, out0 - deep * t / (1 if full or not tg else tg))

        self.faces += 1
        span = 1.0 if full else tg
        slope_long = sum((point(0, span * (i + 1) / 16) - point(0, span * i / 16)).length for i in range(16))
        courses = max(2, round(slope_long / COURSE))
        # Each course of tiles lies on the one below: its lower end stands proud, its upper end tucks under.
        marks = []  # (t, lift share, v, course)
        for k in range(courses):
            marks += [(span * k / courses, 1.0, k / COURSES_SHOWN, k), (span * (k + 0.94) / courses, 0.12, (k + 0.94) / COURSES_SHOWN, k)]
        marks.append((span, 0.0, courses / COURSES_SHOWN, courses - 1))
        for r in range(rows):
            x0 = -half0 + r * pitch
            inside = abs(x0 + pitch / 2) < half0 - end + 1e-6
            laps = [LAP * pitch / 0.62 * rng.uniform(0.7, 1.3) for _ in range(courses)]
            lines = []
            for across, up, u in TILE_ROW:
                x = x0 + across * pitch
                if inside:
                    top = 1.0 if full else tg
                else:
                    top = tg * min(1.0, (half0 - abs(x)) / end)
                line = []
                for t, share, v, k in marks:
                    if t > top:
                        t, share = top, 0.0
                    p = point(x, t)
                    ahead = point(x, min(t + 0.02, 1)) - point(x, max(t - 0.02, 0))
                    n = Vector((0, -ahead.z, math.hypot(ahead.x, ahead.y))).normalized()
                    line.append((p + n * (up * pitch + laps[k] * share), ((u + r % 4) / 4, v)))
                lines.append(line)
            tones = [self.tone(rng, x0, k * COURSE, self.seed + self.faces * 5.3) for k in range(courses + 1)]
            for left, right in zip(lines, lines[1:]):
                for j in range(len(marks) - 1):
                    corners = [left[j], right[j], right[j + 1], left[j + 1]]
                    if (corners[0][0] - corners[3][0]).length < 1e-4 and (corners[1][0] - corners[2][0]).length < 1e-4:
                        continue
                    # Even steps are a tile's face; odd ones the butt of the next course up, half in its shadow.
                    tone = tones[j // 2] if j % 2 == 0 else tuple(c * 0.8 for c in tones[j // 2 + 1])
                    b.tint = tone
                    b.face("tile", [c[0] for c in corners], [c[1] for c in corners])
            b.tint = 1.0
            # The edge: a disc closes each round tile, a drip plate hangs between.
            eave = [line[0][0] for line in lines]
            centre = (eave[3] + eave[7]) / 2 - Vector((0, 0, 0.02))
            b.face("tile_plain", [centre + Vector((0.25 * pitch * math.cos(a), -0.05, 0.25 * pitch * math.sin(a)))
                                  for a in (math.pi * k / 4 for k in range(8))])
            low = Vector((0, 0.02, -0.16))
            b.face("tile_plain", [eave[0] + low, eave[2] + low * 0.8, eave[2], eave[0]])
            b.face("tile_plain", [eave[8] + low * 0.8, eave[10] + low, eave[10], eave[8]])
        # Under the tiles: painted rafter ends, then boards back to the wall.
        n = max(4, rows // 2)
        xs = [-half0 + 2 * half0 * i / n for i in range(n + 1)]
        shrink = (half0 - min(end, 1.6)) / half0
        edge = [point(x, 0) + Vector((0, 0.12, -0.08)) for x in xs]
        for i in range(n):
            a, c = edge[i], edge[i + 1]
            e, d = a + Vector((0, 0.1, -0.42)), c + Vector((0, 0.1, -0.42))
            b.quad("rafters", e, d, c, a, (xs[i] / 3, xs[i + 1] / 3))
            b.face("red_wood", [(xs[i] * shrink, -out0 + 1.6, e.z + 0.1), (xs[i + 1] * shrink, -out0 + 1.6, d.z + 0.1), d, e])

    def hip_line(self, sx, sy, steps=9, up=0.2):
        points = []
        for j in range(steps + 1):
            t = self.tg * j / steps
            half = self.hw - self.end * t / self.tg
            p = self.place(half, half, t, self.hd - self.deep * t)
            points.append(Vector((sx * p.x, -sy * p.y, p.z + up)))
        return points

    def build(self, b, beasts=3, ridge_height=0.9, ornaments=True, gable_wall="red_wood"):
        for flip in (0, 180):
            with b.within(turn(flip)):
                self.slope(b, self.hw, self.hd, self.deep, self.end, self.tg, not self.skirt)
            if not self.plain:
                with b.within(turn(90 + flip)):
                    self.slope(b, self.hd, self.hw, self.end, self.deep * self.tg, self.tg, False)
        if not self.plain:
            for sx in (-1, 1):
                for sy in (-1, 1):
                    line = self.hip_line(sx, sy)
                    tip = line[0] + (line[0] - line[1]).normalized() * 0.35 + Vector((0, 0, 0.16))
                    b.sweep(self.ridge, [tip] + line, hip_bar(self.pitch), cap_mat="tile_plain")
                    beast_row(b, line, beasts)
        top = self.z + self.rise
        if self.skirt:
            w, d = self.hw - self.end, self.hd - self.deep
            for p, q in (((-w, -d), (w, -d)), ((w, -d), (w, d)), ((w, d), (-w, d)), ((-w, d), (-w, -d))):
                b.sweep(self.ridge, [(*p, top + 0.1), (*q, top + 0.1)], HIP_BAR)
            return
        half, h = self.hw - self.end, ridge_height
        block = [(-0.3, -0.35, 0), (-0.26, h * 0.8, 0.85), (-0.34, h * 0.82, 0.87), (-0.3, h, 1),
                 (0.3, h, 1), (0.34, h * 0.82, 0.87), (0.26, h * 0.8, 0.85), (0.3, -0.35, 0)]
        if half > 0.2:
            b.sweep(self.ridge, [(-half, 0, top), (half, 0, top)], block, cap_mat="tile_plain")
        if ornaments:
            for side in (-1, 1):
                owl_tail(b, side * half, top, h * 1.9, side)
        if self.tg < 1:
            self.gables(b, half, gable_wall)

    def gables(self, b, half, wall):
        ts = [self.tg + (1 - self.tg) * j / 8 for j in range(9)]
        line = [(self.hd - self.deep * t, self.height(t)) for t in ts]
        bottom = line[0][1] - 0.15
        for side in (-1, 1):
            x = side * (half - 0.25)
            outline = [(-y, z) for y, z in line] + [(y, z) for y, z in reversed(line[:-1])]
            outline = [(-line[0][0], bottom), *outline, (line[0][0], bottom)]  # over the top, from -y to +y
            points = [(x, y, z) for y, z in outline]
            b.face(wall, points[::-1] if side > 0 else points)
            for s in (-1, 1):
                edge = [Vector((side * (half + 0.04), s * y, z)) for y, z in line]
                for p, q in zip(edge, edge[1:]):  # the bargeboard
                    down = Vector((0, 0, -0.62))
                    quad = [p + down, q + down, q, p]
                    b.face("red_wood", quad if s * side < 0 else quad[::-1])
                b.sweep(self.ridge, [Vector((side * (half - 0.15), p.y, p.z + 0.2)) for p in edge], hip_bar(self.pitch), cap_mat="tile_plain")
            top = self.height(1)
            if not self.plain:  # a gold drop under the peak
                b.lathe("gold", [(0.0, top - 1.5), (0.2, top - 1.2), (0.0, top - 0.8)], 6, side * (half + 0.05), 0)


def beast_row(b, line, count):
    """Small figures along a hip; the game camera sees them as knobs."""
    for k in range(count):
        p = line[0].lerp(line[-1], 0.05 + 0.075 * k)
        b.lathe("tile_plain", [(0.13, p.z + 0.2), (0.16, p.z + 0.38), (0.09, p.z + 0.5), (0.12, p.z + 0.62), (0, p.z + 0.78)],
                6, p.x, p.y)


def owl_tail(b, x, z, size, side):
    """The ridge end: a tail that curls back over the ridge."""
    outline = [(-0.25, -0.3), (0.42, -0.3), (0.5, 0.25), (0.42, 0.62), (0.22, 0.9), (-0.06, 1.0), (-0.24, 0.9),
               (-0.22, 0.72), (-0.06, 0.74), (0.04, 0.6), (-0.02, 0.42), (-0.3, 0.34)]
    points = [(x + side * p * size, z + q * size) for p, q in outline]
    b.extrude("tile_plain", points if side > 0 else points[::-1], 0.42)


def spire_roof(b, sides, radius, z, rise, start=0, curve=0.5, lift=0.8, push=0.35, pitch=0.6, finial=True, top=0.0, steps=7):
    """A pointed roof over a regular polygon. start: angle of the first corner; top: share left open."""
    half0, out0 = radius * math.sin(math.pi / sides), radius * math.cos(math.pi / sides)
    roof = Roof(half0 * 2, 4, z, rise, gable=0, curve=curve, lift=lift, push=push, pitch=pitch, steps=steps)
    roof.reach, roof.corner = half0 * 0.95, math.tan(math.pi / sides)
    keep = 1 - top
    for i in range(sides):
        with b.within(turn(start + 90 + (i + 0.5) * 360 / sides)):
            roof.slope(b, half0, out0, out0 * keep, half0 * keep, 1.0, False)
    for i in range(sides):
        a = math.radians(start + i * 360 / sides)
        line = []
        for j in range(9):
            t = j / 8
            k = (1 - t) ** 1.6
            r = radius * (1 - keep * t) + push / math.cos(math.pi / sides) * k
            line.append(Vector((r * math.cos(a), r * math.sin(a), roof.height(t) + lift * k + 0.18)))
        tip = line[0] + (line[0] - line[1]).normalized() * 0.3 + Vector((0, 0, 0.14))
        b.sweep("ridge", [tip] + line, hip_bar(pitch * 0.85), cap_mat="tile_plain")
    if finial:
        h = z + rise
        b.lathe("tile_plain", [(0.75, h - 0.35), (0.8, h + 0.1), (0.45, h + 0.3), (0.55, h + 0.55)], 12)
        b.lathe("gold", [(0.3, h + 0.5), (0.5, h + 0.85), (0.42, h + 1.2), (0.16, h + 1.4), (0.26, h + 1.65), (0, h + 2.1)], 12)


def _rounded_ring(w, d, r, height, rough, rng, n=44):
    """n points round a rectangle with round corners, counter-clockwise from the south side."""
    hw, hd = w / 2, d / 2
    r = min(r, hw * 0.98, hd * 0.98)
    long = [2 * (hw - r), math.pi * r / 2, 2 * (hd - r), math.pi * r / 2] * 2
    centres = [(hw - r, r - hd), (hw - r, hd - r), (r - hw, hd - r), (r - hw, r - hd)]
    points = []
    for i in range(n):
        s, part = sum(long) * i / n, 0
        while part < 7 and s > long[part]:
            s -= long[part]
            part += 1
        side = part // 2
        cx, cy = centres[side]
        if part % 2 == 0:
            x, y = [(r - hw + s, -hd), (hw, r - hd + s), (hw - r - s, hd), (-hw, hd - r - s)][side]
        else:
            angle = math.radians(-90 + 90 * side) + s / r
            x, y = cx + r * math.cos(angle), cy + r * math.sin(angle)
        points.append((x, y, height + rng.uniform(-rough, rough)))
    return points


def thatch_roof(b, w, d, z, rise, seed=1, corner=0.55, layers=4, thick=0.6, ridge=True, vines=0):
    """A straw roof in thick tiers, each hanging ragged over the one below and tied down with a rope."""
    rng = random.Random(seed)
    n, full = 88, min(w, d) / 2
    sag = 0.22  # how far a tier's hem stands out from the tier below

    def ring(t, out, drop, rough):
        inset = full * 0.96 * t - out
        return _rounded_ring(max(0.12, w - 2 * inset), max(0.12, d - 2 * inset), corner + inset * 0.05,
                             z + rise * (1 - (1 - t) ** 1.35) - drop, rough, rng, n)
    around = 2 * (w + d) / 3
    under = ring(0, -0.5, 0.15, 0)
    b.face("dark_wood", under[::-1])
    climbing = []  # rings that vines can lie on
    for k in range(layers):
        t0, t1 = k / layers, (k + 1) / layers
        shift = rng.random()
        rows = [ring(t0, 0, thick * 0.75 if k == 0 else 0.10, 0)]           # tucked under the hem
        rows.append(ring(t0, sag, thick * 0.80 if k == 0 else 0.16, 0.085))  # the ragged hem
        rows.append(ring(t0, sag * 1.05, -0.12, 0.03))
        rows += [ring(t0 + (t1 - t0) * j / 3, sag * (1 - j / 3), -0.22 * (1 - j / 3), 0.035) for j in (1, 2, 3)]
        run = 0.02
        for j, (a, c) in enumerate(zip(rows, rows[1:])):
            step = max(0.02, (Vector(a[0]) - Vector(c[0])).length / 3)
            for i in range(n):
                m = (i + 1) % n
                u0, u1 = shift + around * i / n, shift + around * (i + 1) / n
                # The hem is in its own shadow; the straw bleaches towards the top of a tier.
                tone = (0.34, 0.50, 0.88, 1.16, 1.02)[j] * rng.uniform(0.90, 1.08) * (0.90 + 0.10 * t1)
                b.tint = straw_tone(Vector(a[i]), seed, tone, (1.0, 0.75, 0.45, 0.3)[min(k, 3)] * (1 if j >= 2 else 0.6))
                b.face("thatch", [a[i], a[m], c[m], c[i]], [(u0, run), (u1, run), (u1, run + step), (u0, run + step)])
            run += step
        b.tint = 1.0
        hem = [Vector(p).lerp(Vector(q), 0.35) for p, q in zip(rows[1], rows[2])]
        fringe(b, hem + hem[:1], thick * 0.55 if k == 0 else 0.32, random.Random(seed * 31 + k), seed,
               (0.95, 0.75, 0.55, 0.4)[min(k, 3)])  # its own numbers, so the vines grow where they did
        climbing.append(rows[2:])
        tie = [Vector(p) + Vector((0, 0, 0.05)) for p in rows[2]]
        for i in range(0, n, 2):
            b.beam("rope", tie[i], tie[(i + 2) % n], 0.09, 0.09)
        last = rows[-1]
    b.face("thatch", last)
    leaves(b, climbing, n, vines, rng)
    if not ridge:
        return
    # A straw roll on top, tied at every step.
    long = max(0.5, max(w, d) / 2 - full * 0.96 + 0.3)
    roll = [(-0.50, -0.25, 0), (-0.44, 0.12, 0.15), (0, 0.36, 0.3), (0.44, 0.12, 0.45), (0.50, -0.25, 0.6)]
    with b.within(turn(0 if w >= d else 90, 0, 0, z + rise + 0.05)):
        b.sweep("thatch", [(-long, 0, 0), (long, 0, 0)], roll)
        count = max(2, int(long * 2 / 0.9))
        for k in range(count):
            x = long * (2 * (k + 0.5) / count - 1)
            for s in (-1, 1):
                b.beam("rope", (x, s * 0.5, -0.2), (x, 0, 0.38), 0.1, 0.1)


FRINGE_WIDE = 1.6  # cells across one width of the fringe picture


def straw_tone(at, seed, tone, moss_share):
    """Old straw: greyer in broad patches, moss where it stays damp."""
    q = at * 0.22 + Vector((seed * 3.1, seed * 1.3, 0))
    grey = max(0.0, noise.noise(q))
    colour = (1 - 0.10 * grey, 1 - 0.08 * grey, 1 - 0.02 * grey)
    moss = max(0.0, min(1.0, (noise.noise(at * 0.38 + Vector((5.7, seed * 0.9, 2.2))) - 0.08) * 2.4)) * moss_share
    colour = tuple(c * (1 - 0.6 * moss + 0.6 * moss * g) for c, g in zip(colour, (0.62, 0.80, 0.42)))
    return tuple(c * tone for c in colour)


def fringe(b, line, length, rng, seed, moss_share=0.5, out=None):
    """Straw ends hanging ragged below a hem: a strip of the cut-out fringe picture along a line of points.

    out(point) is the way out from the roof there; by default away from the z axis.
    """
    run = rng.random()
    down = Vector((0, 0, -1))
    ends = []
    for p in line:
        way = out(p) if out else Vector((p.x, p.y, 0)).normalized()
        ends.append(p + down * length * rng.uniform(0.8, 1.2) + way * length * 0.3)
    for i in range(len(line) - 1):
        p, q = line[i], line[i + 1]
        step = (q - p).length / FRINGE_WIDE
        if step < 1e-4:
            continue
        b.tint = straw_tone(p, seed, rng.uniform(0.85, 1.05), moss_share * 0.5)
        b.face("thatch_fringe", [ends[i], ends[i + 1], q, p], [(run, 0), (run + step, 0), (run + step, 1), (run, 1)])
        run += step
    b.tint = 1.0


def leaves(b, climbing, n, vines, rng):
    """Gourd vines that wander over the tiers from where they reach the eave."""
    for v in range(vines):
        at, height, way = rng.uniform(0, n), 0.1, rng.choice((-1, 1))
        for _ in range(70):
            at += way * rng.uniform(-0.15, 0.55)
            height = min(len(climbing) * 0.8, max(0, height + rng.uniform(-0.09, 0.13)))
            tier = climbing[int(height)]
            k = (height % 1) * (len(tier) - 1)
            i, j = int(at) % n, min(int(k), len(tier) - 2)
            f, g = at % 1, k - j
            low = Vector(tier[j][i]).lerp(Vector(tier[j][(i + 1) % n]), f)
            p = low.lerp(Vector(tier[j + 1][i]).lerp(Vector(tier[j + 1][(i + 1) % n]), f), g)
            p += Vector((0, 0, 0.12)) + Vector((p.x, p.y, 0)).normalized() * 0.08
            a, s = rng.uniform(0, 6.28), rng.uniform(0.16, 0.34)
            x, y = Vector((math.cos(a), math.sin(a), 0.1)) * s, Vector((-math.sin(a), math.cos(a), 0.25)) * s * 0.8
            b.tint = rng.uniform(0.7, 1.7)
            b.face("leaf_green", [p - x, p - y * 0.9 + x * 0.2, p + x * 1.1, p + y * 0.9 + x * 0.2])
    b.tint = 1.0


