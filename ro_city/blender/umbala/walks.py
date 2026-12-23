"""The walkways in the trees: board floors, the round platforms about the trunks, rope bridges, posts and rope rails.

Sizes from originals.py describe (cells, the model's own frame):
  움발라-짧은바닥   box x -1.7..1.7, y -5.5..5.5, z 0..0.4 (fr_f)
  움발라-바닥2      box x -5.5..5.5, y -5.5..5.5, z 0..0.4 (fr_f)
  움발라-바닥       a ring of twelve sectors about a trunk, inner corners at radius 4.78, outer at 11.9, z 0..0.4;
                    a sector's middle at 0, 30, 60 ... degrees (fr_big_f01..03)
  움발라-나무다리2  deck x -4..4, y -3..3 at z 0; the rope rail drawn on upright faces at y = +-2.6, z 0.2..1.6
  움발라-나무다리3  two posts 0.6 across at y = +-2.6, z 0..4.4 (fr_bd01, its cut top fr_bd02)
  움발라-바닥기둥   a post 0.4 across, z 0..1.5 (fr_weapon04)
  움발라-바닥로프   the rope rail drawn on one upright face x -2.8..2.8 at y 0, z 0..1.4 (fr_weapon07)
People walk on the floors and bridges, so their tops stay where the original's are and nothing reaches out further.
"""
import math
import random

from mathutils import Vector

from . import kit, stands_for

SECTORS = 12
INNER, OUTER = 4.78, 11.4597 / math.cos(math.pi / 12)  # corners of the ring platform (outer edges at 11.46)


@stands_for("움발라-짧은바닥")
def short_floor(b):
    """A walkway of boards laid across it, on a dark floor."""
    kit.boards(b, -1.6647, 1.6647, -5.5, 5.5, 0.4153, 0.11, 0.62, 3, along_y=True)


@stands_for("움발라-바닥2")
def square_floor(b):
    kit.boards(b, -5.5, 5.5, -5.5, 5.5, 0.4153, 0.11, 0.92, 5, along_y=True)


@stands_for("움발라-바닥")
def ring_floor(b):
    """Twelve sectors of boards round the trunk, each board along the sector's outer edge, beams on the joints."""
    rng = random.Random(7)
    half = math.pi / SECTORS
    top, thick = 0.4247, 0.11
    d_in, d_out = INNER * math.cos(half), OUTER * math.cos(half)
    ring_in = [Vector((INNER * math.cos(half + 2 * half * k), INNER * math.sin(half + 2 * half * k), 0)) for k in range(SECTORS)]
    ring_out = [Vector((OUTER * math.cos(half + 2 * half * k), OUTER * math.sin(half + 2 * half * k), 0)) for k in range(SECTORS)]
    for k in range(SECTORS):  # the dark floor under the gaps
        p, q = ring_in[k - 1], ring_in[k]
        r, s = ring_out[k], ring_out[k - 1]
        z = top - 0.012
        b.tint = (0.42, 0.40, 0.34)
        b.face("um_planks", [(p.x, p.y, z), (s.x, s.y, z), (r.x, r.y, z), (q.x, q.y, z)])
        b.tint = 1.0
    rows = 13
    for k in range(SECTORS):
        mid = 2 * half * k
        out = Vector((math.cos(mid), math.sin(mid), 0))
        side = Vector((-out.y, out.x, 0))
        step = (d_out - d_in) / rows
        for i in range(rows):
            d0, d1 = d_in + i * step + 0.015, d_in + (i + 1) * step - 0.015
            w0, w1 = d0 * math.tan(half) - 0.09, d1 * math.tan(half) - 0.09  # clear of the joint beams
            corners = [out * d0 - side * w0, out * d0 + side * w0, out * d1 + side * w1, out * d1 - side * w1]
            tone = rng.uniform(0.78, 1.1) * (0.9 if i % 3 == 0 else 1.0)
            t = i / (rows - 1)  # the original's rings: warm brown boards near the trunk, pale weathered ones outside
            warm = (0.80 + 0.32 * t, 0.58 + 0.5 * t, 0.42 + 0.56 * t)
            moss = (0.9, 1.0, 0.78) if rng.random() < 0.2 else (1, 1, 1)
            b.tint = tuple(tone * w * m for w, m in zip(warm, moss))
            kit.board(b, "um_boards", [(p.x, p.y) for p in corners[::-1]], top - thick, top - rng.uniform(0, 0.008), rng,
                      strips=9, along=0)
        b.tint = 1.0
    for k in range(SECTORS):  # a beam on each joint, flush with the boards
        p, q = ring_in[k], ring_out[k]
        along = (q - p).normalized()
        side = Vector((-along.y, along.x, 0)) * 0.09
        inset = along * 0.02
        kit.board(b, "um_pole", [(c.x, c.y) for c in (p + inset - side, q - inset - side, q - inset + side, p + inset + side)],
                  top - thick, top, rng, strips=7, along=0)


def bridge_deck(b, rng):
    """Boards across the bridge (along y), one after another along x, on two rope-bound stringers."""
    x0, x1, n = -4.005, 4.005, 17
    step = (x1 - x0) / n
    for i in range(n):
        a, c = x0 + i * step + 0.02, x0 + (i + 1) * step - 0.02
        tone = rng.uniform(0.78, 1.05)
        b.tint = (tone * 0.9, tone, tone * 0.78) if rng.random() < 0.25 else (tone, tone, tone * 0.95)
        lean = rng.uniform(-0.02, 0.02)
        e0, e1 = -3.006 + rng.uniform(0, 0.1), 3.006 - rng.uniform(0, 0.1)
        kit.board(b, "um_planks", [(c, e0), (c + lean, e1), (a + lean, e1), (a, e0)], -0.09, 0.0, rng)
    b.tint = 1.0
    kit.under_floor(b, x0, x1, -3.006, 3.006, 0.0)                    # the floor under the gaps
    for y in (-2.25, 2.25):                                         # stringers
        kit.tube(b, "um_pole", [(x0, y, -0.14), (x1, y, -0.14)], 0.06, sides=6)


def bridge_rail(b, side, rng):
    """A hand rope and a lower rope on one side (side = 1 north, -1 south), with V-shaped lacing down to the boards'
    ends and knots where they meet. Each rope lies just outside the original's drawn rail (y = +-2.6), never inside it:
    the cells on the bridge must stay as free as they were."""
    def at(r):
        return side * (2.6 + r)
    hand = kit.hanging((-4.0, at(0.065), 1.45), (4.0, at(0.065), 1.45), 0.06, 8)
    low = kit.hanging((-4.0, at(0.05), 0.62), (4.0, at(0.05), 0.62), 0.03, 8)
    kit.tube(b, "um_rope", hand, 0.065, 7)
    kit.tube(b, "um_rope", low, 0.05, 6)
    for k in range(4):
        x = -3.0 + 2.0 * k
        t = (x + 4.0) / 8.0
        top = Vector((x, at(0.042), 1.45 - 0.06 * 4 * t * (1 - t)))
        kit.tube(b, "um_rope", [top, (x - 0.5, at(0.042), 0.02)], 0.042, 5)   # the V of the lacing, as the drawn rail
        kit.tube(b, "um_rope", [top, (x + 0.5, at(0.042), 0.02)], 0.042, 5)
        kit.knot(b, Vector((x, at(0.08), top.z)), 0.08)


@stands_for("움발라-나무다리2", "움발라-나무다리1")
def bridge(b):
    rng = random.Random(11 + getattr(b, "variant", 0))
    bridge_deck(b, rng)
    for side in (-1, 1):
        bridge_rail(b, side, rng)


bridge.variants = 2


def post(b, y, seed):
    """A six-sided peeled log post exactly in the original's place (sides 0.21 from its middle, flaring a little at the
    top, cut flat at 4.42 where people may stand); rope lashed round it above head height."""
    b.lathe("um_pole", [(0.24, 0.0), (0.235, 2.0), (0.24, 4.07)], n=6, x=0, y=y, caps=False)
    # The cut end is the original's: a flat six-sided top at 4.42, 0.6 across both ways, where people may stand.
    ring = [(0.24 * math.cos(math.radians(a)), 0.24 * math.sin(math.radians(a))) for a in range(0, 360, 60)]
    top = [(0.3, 0.0), (0.2, 0.3), (-0.2, 0.3), (-0.3, 0.0), (-0.2, -0.3), (0.2, -0.3)]
    for k in range(6):
        j = (k + 1) % 6
        (ax, ay), (bx, by), (cx, cy), (dx, dy) = ring[k], ring[j], top[j], top[k]
        b.face("um_pole", [(ax, y + ay, 4.07), (bx, y + by, 4.07), (cx * 0.97, y + cy * 0.97, 4.34), (dx * 0.97, y + dy * 0.97, 4.34)])
        b.face("um_pole", [(dx * 0.97, y + dy * 0.97, 4.34), (cx * 0.97, y + cy * 0.97, 4.34), (cx, y + cy, 4.42), (dx, y + dy, 4.42)])
    b.face("um_pole", [(x, y + v, 4.42) for x, v in top])
    kit.lashing(b, 0, y, 3.55, 0.215, turns=3, rope=0.03)
    kit.lashing(b, 0, y, 2.85, 0.215, turns=2, rope=0.03)


@stands_for("움발라-나무다리3")
def bridge_posts(b):
    for k, y in enumerate((-2.61, 2.61)):
        post(b, y, k)


@stands_for("움발라-바닥기둥")
def rail_post(b):
    kit.log(b, 0, 0, 0.0, 1.5, 0.19, sides=7, mat="um_post", taper=0.92)
    kit.lashing(b, 0, 0, 1.18, 0.17, turns=2, rope=0.017)


def ribbon(b, p, q, w=0.035):
    """A rope seen from the side: a strip of rope picture in the plane y = 0 (the original rail is flat there, and
    anything thicker blocks cells people walk along)."""
    (x0, z0), (x1, z1) = p, q
    d = Vector((x1 - x0, 0, z1 - z0)).normalized()
    n = Vector((-d.z, 0, d.x)) * w
    quad = [(x0 - n.x, 0, z0 - n.z), (x1 - n.x, 0, z1 - n.z), (x1 + n.x, 0, z1 + n.z), (x0 + n.x, 0, z0 + n.z)]
    b.face("um_rope", quad)
    b.face("um_rope", quad[::-1])


@stands_for("움발라-바닥로프")
def rail_rope(b):
    """The platforms' rail as the original draws it: a thick hand rope and a low rope between the posts, crossed
    ropes between them with knots, a few turns of vine round the hand rope."""
    rng = random.Random(4)
    hand = kit.hanging((-2.8, 0, 1.3), (2.8, 0, 1.3), 0.06, 10)
    low = kit.hanging((-2.8, 0, 0.42), (2.8, 0, 0.42), 0.03, 8)
    kit.tube(b, "um_rope", hand, 0.065, 7)
    kit.tube(b, "um_rope", low, 0.05, 6)
    for k in range(3):
        x0, x1 = -2.8 + 5.6 * k / 3 + 0.12, -2.8 + 5.6 * (k + 1) / 3 - 0.12
        mid = (x0 + x1) / 2
        ribbon(b, (x0, 1.22), (x1, 0.47))   # the crossed ropes lie in the rail's own plane, as drawn
        ribbon(b, (x0, 0.47), (x1, 1.22))
        kit.knot(b, (mid, 0, 0.84), 0.08)
        kit.knot(b, (x0, 0, 1.25), 0.075)
    vine = []
    for i in range(41):  # a green creeper winding round the hand rope
        t = i / 40
        x = -2.7 + 5.4 * t
        a = t * 2 * math.pi * 7
        z = 1.3 - 0.06 * 4 * t * (1 - t)
        vine.append((x, 0.075 * math.cos(a), z + 0.075 * math.sin(a)))
    b.tint = (0.75, 1.0, 0.7)
    kit.tube(b, "um_vine", vine, 0.02, 4)
    b.tint = 1.0
