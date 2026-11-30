"""Reduce el GLB CC0 y conserva posición, normal y UV para Unity.
Uso: python preparar_modelo.py origen.glb carpetaResources
Requiere bpy. El GLB original se mantiene fuera del proyecto.
"""
import pathlib
import struct
import sys

import bpy

origin, directory = map(pathlib.Path, sys.argv[-2:])
directory.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(origin.resolve()))
animal = next(obj for obj in bpy.context.scene.objects if obj.type == "MESH")
bpy.context.view_layer.objects.active = animal
cut = animal.modifiers.new("Geometría móvil", "DECIMATE")
cut.ratio = 0.072
bpy.ops.object.modifier_apply(modifier=cut.name)
mesh = animal.data
mesh.calc_loop_triangles()
uv = mesh.uv_layers.active.data
vertices, triangles, lookup = [], [], {}
for tri in mesh.loop_triangles:
    for loop_index in tri.loops:
        loop = mesh.loops[loop_index]
        v = mesh.vertices[loop.vertex_index]
        key = (v.index, *uv[loop_index].uv)
        if key not in lookup:
            lookup[key] = len(vertices)
            p, n = v.co, v.normal
            vertices.append((p.x, p.z, -p.y, n.x, n.z, -n.y, *uv[loop_index].uv))
        triangles.append(lookup[key])
with (directory / "Lynx.bytes").open("wb") as stream:
    stream.write(struct.pack("<II", len(vertices), len(triangles)))
    for row in vertices:
        stream.write(struct.pack("<8f", *row))
    for index in triangles:
        stream.write(struct.pack("<I", index))
for node in animal.active_material.node_tree.nodes:
    if node.type == "BSDF_PRINCIPLED":
        image = node.inputs["Base Color"].links[0].from_node.image
        (directory / "LynxAlbedo.jpg").write_bytes(image.packed_file.data)
        break
print(len(vertices), len(triangles) // 3)
