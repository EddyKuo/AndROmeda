"""Only for originals.py compare: the buildings that _build.py reroofs, shown as the original's faces (not refined)
with the new slates. Off unless ALD_PREVIEW_ROOFS is set, so that a town build never takes them as models."""
import os

import bpy

from . import stands_for
from .kit import ROOFS, reroof, roof_faces


def preview(b):
    mesh = bpy.data.meshes[b.model]
    faces = set(roof_faces(mesh, b.model))
    uv = mesh.uv_layers[0].data
    for p in mesh.polygons:
        if p.index not in faces:
            b.face(mesh.materials[p.material_index].name, [tuple(mesh.vertices[v].co) for v in p.vertices],
                   [tuple(uv[i].uv) for i in p.loop_indices])
    reroof(b, mesh, faces)


if os.environ.get("ALD_PREVIEW_ROOFS"):
    stands_for(*ROOFS)(preview)
