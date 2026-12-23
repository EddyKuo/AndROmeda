"""Yuno's materials: pale limestone, brass, autumn leaves. Only Yuno's modules import this.

The pictures come from grade_yuno.py. Sizes are cells one repeat of the picture covers.
"""
import bpy

import builder

builder.MATERIALS.update({
    "yuno_stone": (3.2, 0.9), "yuno_ashlar": (2.5, 0.9), "yuno_rock": (7, 0.95), "yuno_slab": (3, 0.85),
    "yuno_masonry": (4, 0.95), "yuno_limestone": (3, 0.9), "yuno_granite": (4, 0.95), "yuno_scale": (1.6, 0.85),
    "yuno_crest": (1, 0.9), "yuno_lily": (1, 0.9), "yuno_foot": (1, 0.9), "yuno_tracery": (1, 0.9), "yuno_lace": (1, 0.9), "yuno_arches": (1, 0.9),
    "yuno_rail": (6.95, 0.9), "yuno_cross": (1, 0.6), "lattice_yuno_tower": (1, 0.35), "yuno_moon": (1, 0.4),
})
builder.PLAIN.update({
    "yuno_brass": ((0.40, 0.27, 0.12), 0.4, 0.7),
    "yuno_bronze": ((0.15, 0.093, 0.058), 0.5, 0.4),  # the wall's finials
    "yuno_iron": ((0.06, 0.06, 0.065), 0.55, 0.5),
    "yuno_recess": ((0.040, 0.032, 0.027), 1, 0),  # the dark behind a window's tracery
})
builder.CUT_OUT.update({"yuno_moon", "yuno_leaves_brown", "yuno_leaves_red",
                        "yuno_leaves_gold", "yuno_bush_sage", "yuno_bush_rust", "yuno_bush_pale"})
# Worn edges on the dressed stone; the rock of the island's edge has none.
builder.BEVEL.update({"yuno_stone": 0.05, "yuno_ashlar": 0.06, "yuno_slab": 0.04})
builder.GRIME.update({"yuno_stone": 0.35, "yuno_ashlar": 0.3})
builder.GRIME.update({"yuno_masonry": 0.2})
builder.RELIEF.update({"yuno_masonry": 0.7})
# The mouldings' tones, measured on sage_wall, sage_pole and sage_mmu04 (tints work on linear colour).
_TINTED = {
    "yuno_trim": ("yuno_limestone", (0.60, 0.52, 0.43)), "yuno_trim_grey": ("yuno_limestone", (0.62, 0.61, 0.64)),
    "yuno_trim_base": ("yuno_limestone", (0.32, 0.29, 0.26)), "yuno_trim_dark": ("yuno_limestone", (0.15, 0.15, 0.17)),
    "yuno_edge": ("yuno_limestone", (0.86, 0.96, 0.93)), "yuno_masonry_brown": ("yuno_masonry", (0.66, 0.57, 0.53)),
    "yuno_moss": ("yuno_rail", (0.62, 0.70, 0.56)), "yuno_shaft": ("yuno_limestone", (0.68, 0.68, 0.76)), "yuno_flute": ("yuno_granite", (0.12, 0.12, 0.11)),
}
builder.ALIAS.update(_TINTED)
builder.MATERIALS.update({name: builder.MATERIALS[shown] for name, (shown, _) in _TINTED.items()})  # the same size


def tower_glass():
    """The turrets' glass is dark by day, as the original's; the picture of its glow (grade_yuno.py) lights it by
    night, the way refine.py's windows are lit. builder.material() then finds the material made."""
    name = "lattice_yuno_tower"
    if name in bpy.data.materials:
        return name
    made = builder.material(name)
    nodes, links = made.node_tree.nodes, made.node_tree.links
    shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    glow = nodes.new("ShaderNodeTexImage")
    glow.image = bpy.data.images.load(str(builder._folder / f"{name}_glow.jpg"), check_existing=True)
    links.new(glow.outputs["Color"], shader.inputs["Emission Color"])
    shader.inputs["Emission Strength"].default_value = 1
    return name
