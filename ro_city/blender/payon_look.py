"""What Payon's buildings are made of, seen close: photographs in place of the old pictures, worn edges, dirty feet.

buildings.py imports this, so only Payon gets it; Prontera and the other towns build as before.
grade_payon.py makes the pictures named here from the Poly Haven downloads (textures.json).
"""
import builder

# The material the models ask for -> the picture that shows it. Window lattices keep the lattice_ prefix,
# which the viewer reads as a window that lights up at night.
PHOTOS = {
    "thatch": "pay_thatch", "ochre_wall": "pay_mud", "white_wall": "pay_plaster", "rubble": "pay_rubble",
    "blocks": "pay_blocks", "grey_brick": "pay_brick", "stone": "pay_stone", "red_wood": "pay_red_wood",
    "brown_wood": "pay_brown_wood", "planks": "pay_planks", "deck": "pay_deck", "dark_wood": "pay_dark_wood",
    "tile": "pay_tile", "gate_door": "pay_gate_door", "lattice_red": "lattice_pay_red",
    "lattice_steps": "lattice_pay_steps", "lattice_brown": "lattice_pay_brown",
    "lattice_brown_steps": "lattice_pay_brown_steps",
}
# Cells one repeat of the picture covers, where the photograph wants more room than the old picture had.
SIZES = {"ochre_wall": 6, "white_wall": 6, "rubble": 5, "blocks": 5, "grey_brick": 4}
# Worn, rounded edges: width in cells.
# What the palace's painted doors and the town gate are made of. grade_payon.py makes the first three from
# photographs, take_pictures.py cuts the others out of the original pictures. name -> cells one repeat covers, roughness
OWN = {"pay_gold_wood": (2, 0.75), "pay_blue_wood": (2, 0.75), "pay_ashlar": (2, 1), "lattice_pay_gold": (1, 0.8),
       "lattice_pay_green": (1, 0.8), "pay_dancheong_a": (1, 0.8), "pay_dancheong_b": (1, 0.8), "pay_fret": (4.6, 0.9),
       "pay_carved_panel": (1, 0.9), "pay_pillar": (2.6, 0.75)}
BEVEL = {"pay_gold_wood": 0.02, "pay_blue_wood": 0.02, "stone": 0.05, "blocks": 0.06, "grey_brick": 0.05, "rubble": 0.06, "red_wood": 0.03, "brown_wood": 0.03,
         "dark_wood": 0.03, "beam": 0.03}  # not the floor boards: a groove at a cell's middle lets the walk check fall through
# Splashed mud and damp at the foot of walls, posts and bases: how dark at the ground.
GRIME = {"pay_gold_wood": 0.25, "pay_blue_wood": 0.25, "pay_ashlar": 0.35, "ochre_wall": 0.55, "white_wall": 0.6, "rubble": 0.5, "blocks": 0.45, "grey_brick": 0.45, "stone": 0.35,
         "red_wood": 0.4, "brown_wood": 0.45, "planks": 0.4, "dark_wood": 0.3, "gate_door": 0.4, "lattice_brown": 0.3,
         "lattice_red": 0.3}

for old, new in PHOTOS.items():
    builder.ALIAS[old] = (new, (1.0, 1.0, 1.0))
    if old in SIZES:
        builder.MATERIALS[old] = (SIZES[old], builder.MATERIALS[old][1])
    builder.MATERIALS[new] = builder.MATERIALS[old]
builder.MATERIALS.update(OWN)
builder.MATERIALS["thatch_fringe"] = (1.6, 1.0)
builder.CUT_OUT.add("thatch_fringe")
builder.BEVEL.update(BEVEL)
builder.GRIME.update(GRIME)
