"""The city stadium for football matches and concerts: a rounded bowl of stands around a pitch, a roof ring
and four floodlight masts. It fills one 60 x 60 m block; the street side is -Y.

Run headless:  blender -b TaxiEmpire.blend --python build_stadium.py
Writes TaxiEmpire3D/Assets/Art/Environment/Stadium.fbx and Docs/stadium.png.
"""
import math
import os

import bmesh
import bpy
from mathutils import Vector

ROOT = r"C:\Users\admin\Desktop\Taxi Empire"
H = {"__name__": "helpers"}
_p = os.path.join(ROOT, "Blender", "helpers.py")
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), H)
new_object, add_box, add_cyl, loft = (H[k] for k in ("new_object", "add_box", "add_cyl", "loft"))

SEGS = 64
WALK = 0.12


def oval(a, b, z, n=4.0):
    """Rounded rectangle (superellipse) of half sizes a, b at height z."""
    pts = []
    for k in range(SEGS):
        t = 2 * math.pi * k / SEGS
        c, s = math.cos(t), math.sin(t)
        pts.append((a * math.copysign(abs(c) ** (2 / n), c), b * math.copysign(abs(s) ** (2 / n), s), z))
    return pts


def stadium(col):
    bm = bmesh.new()
    CONCRETE, DARK, WHITE, RED, GRASS, METAL, GLOW, ROOF, SIGN = range(9)
    mats = ["Concrete", "ConcreteDark", "PlasterWhite", "AwningRed", "Grass", "Metal", "LampGlow", "MetalLight", "SignWarm"]

    # pitch with its white lines
    add_box(bm, (0, 0, WALK + 0.02), (36, 24, 0.04), GRASS)
    for x in (-17.6, 17.6):
        add_box(bm, (x, 0, WALK + 0.045), (0.16, 22.4, 0.01), WHITE)
    for y in (-11.1, 11.1):
        add_box(bm, (0, y, WALK + 0.045), (35.3, 0.16, 0.01), WHITE)
    add_box(bm, (0, 0, WALK + 0.045), (0.16, 22.4, 0.01), WHITE)
    for x in (-15.0, 15.0):
        add_box(bm, (x, 0, WALK + 0.045), (5.2, 8.6, 0.012), WHITE)
        add_box(bm, (x, 0, WALK + 0.05), (5.0, 8.3, 0.012), GRASS)
        add_box(bm, (math.copysign(18.2, x), 0, WALK + 1.2), (0.1, 7.3, 2.4), WHITE)   # goal

    # stands: tiers that climb outward, red and white rows
    tiers = 6
    inner_a, inner_b, outer_a, outer_b = 19.5, 13.5, 26.0, 21.0
    rings = []
    for k in range(tiers + 1):
        f = k / tiers
        a, b = inner_a + (outer_a - inner_a) * f, inner_b + (outer_b - inner_b) * f
        z = WALK + 0.9 + 9.0 * f
        rings.append(oval(a, b, z - (0 if k == 0 else 1.5)))
        rings.append(oval(a, b, z))
    bm.faces.ensure_lookup_table()
    before = set(bm.faces)
    loft(bm, rings, CONCRETE, cap=False)
    # front wall of the stands
    loft(bm, [oval(inner_a, inner_b, WALK), oval(inner_a, inner_b, WALK + 0.9)], DARK, cap=False)
    inside = set(bm.faces) - before
    # outer facade
    before = set(bm.faces)
    loft(bm, [oval(outer_a, outer_b, WALK), oval(outer_a + 1.2, outer_b + 1.2, WALK + 6.0), oval(outer_a + 1.4, outer_b + 1.4, WALK + 12.0),
              oval(outer_a, outer_b, WALK + 12.0)], CONCRETE, cap=False)
    outside = set(bm.faces) - before
    roof = [oval(outer_a + 1.6, outer_b + 1.6, WALK + 12.6), oval(outer_a - 4.5, outer_b - 4.5, WALK + 13.4),
            oval(outer_a - 4.5, outer_b - 4.5, WALK + 13.0), oval(outer_a + 1.6, outer_b + 1.6, WALK + 12.2)]
    loft(bm, roof + [roof[0]], ROOF, cap=False)   # a closed band, open in the middle
    # pillars under the roof
    for k in range(0, SEGS, 8):
        x, y, _ = oval(outer_a - 4.0, outer_b - 4.0, 0)[k]
        add_box(bm, (x, y, WALK + 11.2), (0.4, 0.4, 3.6), METAL)
    # gates and a lit sign on the street side (-Y)
    for x in (-9.0, 0.0, 9.0):
        add_box(bm, (x, -outer_b - 1.25, WALK + 1.7), (3.6, 0.3, 3.4), DARK)
    add_box(bm, (0, -outer_b - 1.75, WALK + 8.5), (14.0, 0.3, 2.0), SIGN)
    # floodlight masts on the corners
    for sx in (-1, 1):
        for sy in (-1, 1):
            x, y = sx * 26.5, sy * 21.5
            add_cyl(bm, (x, y, WALK + 11.0), 0.35, 22.0, "Z", 12, METAL, r2=0.22)
            add_box(bm, (x, y, WALK + 22.5), (3.4, 0.5, 2.2), METAL)
            add_box(bm, (x - sx * 0.05, y - sy * 0.3, WALK + 22.5), (3.0, 0.1, 1.8), GLOW)
    # closed parts get their normals worked out; the open stands face the sky over the pitch, the facade faces the street
    bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces if f not in inside and f not in outside])
    bm.normal_update()
    above = Vector((0, 0, 30))
    for f in inside:
        if f.normal.dot(above - f.calc_center_median()) < 0:
            f.normal_flip()
    for f in outside:
        c = f.calc_center_median()
        if f.normal.dot(Vector((c.x, c.y, 0))) < 0:
            f.normal_flip()
    bm.normal_update()
    # red and white rows on the flat treads
    for f in inside:
        if f.material_index == CONCRETE and f.normal.z > 0.9:
            f.material_index = RED if int(round(f.calc_center_median().z * 2)) % 3 else WHITE
    obj = new_object("Stadium", bm, mats, col, recalc=False)
    return obj


def main():
    scene = bpy.data.scenes.get("TaxiEmpire_Stadium") or bpy.data.scenes.new("TaxiEmpire_Stadium")
    col = bpy.data.collections.get("Stadium") or bpy.data.collections.new("Stadium")
    if col.name not in scene.collection.children:
        scene.collection.children.link(col)
    for o in list(col.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    with bpy.context.temp_override(scene=scene, view_layer=scene.view_layers[0]):
        obj = stadium(col)
        obj.data.calc_loop_triangles()
        print("Stadium:", len(obj.data.loop_triangles), "triangles")
        path = os.path.join(ROOT, "TaxiEmpire3D", "Assets", "Art", "Environment", "Stadium.fbx")
        bpy.ops.export_scene.fbx(
            filepath=path, collection=col.name, object_types={"MESH"}, apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
            mesh_smooth_type="EDGE", use_triangles=True, bake_anim=False, path_mode="STRIP")
        print(os.path.basename(path), os.path.getsize(path) // 1024, "KB")
        # a quick look
        scene.render.engine = "BLENDER_WORKBENCH"
        scene.display.shading.light = "STUDIO"
        scene.display.shading.color_type = "MATERIAL"
        scene.display.shading.show_shadows = True
        scene.render.resolution_x, scene.render.resolution_y = 900, 560
        cam = bpy.data.objects.get("StadiumCam") or bpy.data.objects.new("StadiumCam", bpy.data.cameras.new("StadiumCam"))
        if cam.name not in scene.collection.objects:
            scene.collection.objects.link(cam)
        scene.camera = cam
        cam.location = Vector((-70, -95, 70))
        cam.rotation_euler = (Vector((0, 0, 3)) - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(ROOT, "Docs", "stadium.png")
        bpy.ops.render.render(write_still=True)


main()
