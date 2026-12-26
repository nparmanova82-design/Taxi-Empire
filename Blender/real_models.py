"""Bodies taken from openly licensed models (CC BY 4.0, see Models/CREDITS.md): S-Class W222 (also the base of the
Maybach) and Phantom. Badges, bonnet figures, wheels and lettering are left out; the parts are sorted by material and
fitted to the size of the car. Executed by build_real_cars.py, which passes its own names in (G).

The big original files are read once (python -- --read name file.glb); the game keeps the small copies in Models/*.npz."""
import math
import os

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

G = {}
MATS = ["CarPaint", "CarTrim", "CarHeadlight", "CarTaillight", "CarWhite", "CarChrome", "CarAmber", "CarLens", "CarLampGlass", "CarPaint2"]
PAINT, TRIM, HEAD, TAIL, WHITE, CHROME, AMBER, LENS, LAMP, PAINT2 = range(10)
GLASS, SCREEN = 20, 21


def sclass_part(name, mat):
    if mat in ("Tires", "white") or name.startswith(("Cylinder11", "Circle_", "Plane.030", "Plane.032")):
        return None
    if mat == "Material.011":   # the inner, opaque side of the panes
        return None
    if name.startswith("Plane.021"):
        return SCREEN
    if mat == "Material.006":
        return TRIM if name.startswith(("Plane.001", "Plane.016")) else GLASS
    if name.startswith("Plane.029_Headlight") or mat == "Material.004":
        return AMBER
    if name.startswith("Plane.037"):
        return LAMP
    return {"Carpaint": PAINT, "Headlight_glass": LENS, "Headlight": HEAD, "Light": HEAD, "red_light": TAIL, "grey": WHITE,
            "Mettalic": CHROME, "metalic": CHROME, "grey_Mettal": CHROME, "Material": CHROME}.get(mat, TRIM)


def tahoe_face(name, p, n):
    """The Tahoe shares one material: its parts are told apart by the object and the place (p in metres)."""
    if any(abs(p.y - y) < 0.44 and (p.y - y) ** 2 + (p.z - 0.412) ** 2 < 0.425 ** 2 and abs(p.x) > 0.62 for y in (-1.536, 1.536)):
        return None                                                     # the wheels
    slope = abs(n.y)
    n = int(name.split(".")[1]) if "." in name else 0
    if n in (30, 19, 28, 29):
        return None
    if n == 23:
        return SCREEN if p.y < 0 and slope > 0.3 else GLASS
    if n in (8, 10, 11):
        return HEAD if p.y < 0 else TAIL
    if n in (22, 24, 26):
        return TAIL
    if n == 25:
        return WHITE
    if n == 9:
        return AMBER if p.y < 1.5 else TAIL
    return {4: CHROME, 6: PAINT}.get(n, TRIM)


def tahoe_badge(lo, hi):
    """A loose piece that is a letter or a maker's mark: small, on the middle of the nose, the tailgate or a door."""
    size, mid = hi - lo, (lo + hi) / 2
    if max(size) > 0.34 or mid.z < 0.70:
        return False
    if mid.y < -2.1:
        return abs(mid.x) < 0.10 and 0.12 < size.x and 0.80 < mid.z < 1.15
    if mid.y > 2.45:
        return abs(mid.x) < 0.75 and size.z < 0.14 and mid.z < 1.5
    return abs(mid.x) > 0.80 and max(size) < 0.32 and size.z < 0.06 and -1.25 < mid.y < -0.45 and 0.85 < mid.z < 1.15


PHANTOM = {4: PAINT, 5: PAINT2, 7: PAINT, 9: CHROME, 16: CHROME, 18: AMBER, 20: PAINT, 22: PAINT, 24: TAIL, 26: GLASS, 28: GLASS, 30: SCREEN, 32: GLASS, 34: CHROME,
           36: PAINT, 42: GLASS, 46: TAIL, 48: CHROME, 72: HEAD}

# scale, origin (the point between the axles on the ground), faces to keep, how parts are recognised
MODELS = {
    "sclass": dict(scale=0.005476, origin=(0, -19.0, -60.0), part=sclass_part, faces=99999, screen=((-0.731, 0.731), (0.985, 1.392))),
    "phantom": dict(scale=0.1470, origin=(0, -1.8175, -5.57), part=lambda n, m: PHANTOM.get(int(n.split("_")[1].split(".")[0])) if n.startswith("Object_") else None,
                    faces=1900, screen=None),
    "tahoe": dict(scale=0.027443, origin=(44.275, 91.5, 0.0), face=tahoe_face, badge=tahoe_badge, faces=99999, total=42000),
}


def read(name, path):
    """Reads the original file, sorts and thins it, writes Models/<name>.npz."""
    info = MODELS[name]
    if "face" in info:
        return read_shell(name, path, info)
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    bpy.context.view_layer.update()
    data = {}
    for o in [o for o in bpy.data.objects if o not in before and o.type == "MESH"]:
        kind = info["part"](o.name, o.data.materials[0].name.split(".0")[0] if False else o.data.materials[0].name if o.data.materials else "")
        if kind is None:
            continue
        me = o.data.copy()
        me.transform(Matrix.Scale(info["scale"], 4) @ Matrix.Translation(-Vector(info["origin"])) @ o.matrix_world)
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
        bmesh.ops.triangulate(bm, faces=bm.faces)
        want = info["faces"] * (9 if len(bm.faces) > 80000 and kind == PAINT else 1)
        if len(bm.faces) > want:
            bm.to_mesh(me)
            tmp = bpy.data.objects.new("thin", me)
            bpy.context.scene.collection.objects.link(tmp)
            mod = tmp.modifiers.new("d", "DECIMATE")
            mod.ratio = want / len(bm.faces)
            bpy.context.view_layer.update()
            bm.free()
            bm = bmesh.new()
            bm.from_mesh(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh())
            bmesh.ops.triangulate(bm, faces=bm.faces)
            bpy.data.objects.remove(tmp)
        bm.verts.index_update()
        key = "%02d_%s" % (kind, o.name.replace(".", "-"))
        data[key + "|v"] = np.array([v.co[:] for v in bm.verts], "f4")
        data[key + "|f"] = np.array([[v.index for v in f.verts] for f in bm.faces], "i4")
        print("part", key, len(bm.faces))
        bm.free()
    np.savez_compressed(os.path.join(G["ROOT"], "Blender", "Models", name + ".npz"), **data)


def read_shell(name, path, info):
    """For a model with a full interior: keeps only the faces that can be seen from outside (the game has its own cabin)."""
    from mathutils.bvhtree import BVHTree
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    bpy.context.view_layer.update()
    kinds, every = {}, bmesh.new()
    for o in [o for o in bpy.data.objects if o not in before and o.type == "MESH" and len(o.data.polygons)]:
        me = o.data.copy()
        me.transform(Matrix.Scale(info["scale"], 4) @ Matrix.Translation(-Vector(info["origin"])) @ o.matrix_world)
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
        bmesh.ops.triangulate(bm, faces=bm.faces)
        done, drop = set(), []
        for v in bm.verts:
            if v in done:
                continue
            done.add(v)
            piece = [v]
            for w in piece:
                for e in w.link_edges:
                    u = e.other_vert(w)
                    if u not in done:
                        done.add(u)
                        piece.append(u)
            lo, hi = (Vector([pick(w.co[i] for w in piece) for i in range(3)]) for pick in (min, max))
            if info["badge"](lo, hi):
                print("badge", o.name, [round(q, 2) for q in (*lo, *hi)])
                drop += piece
        bmesh.ops.delete(bm, geom=drop, context="VERTS")
        for f in bm.faces:
            kind = info["face"](o.name, f.calc_center_median(), f.normal)
            if kind is not None:
                kinds.setdefault(kind, []).append([v.co.copy() for v in f.verts])
        bm.to_mesh(me)
        every.from_mesh(me)
        bm.free()
    bmesh.ops.triangulate(every, faces=every.faces)
    tree = BVHTree.FromBMesh(every)
    rays = []
    for k in range(48):
        z = 1 - 1.35 * (k + 0.5) / 48
        a = k * 2.399963
        rays.append(Vector((math.sqrt(1 - z * z) * math.cos(a), math.sqrt(1 - z * z) * math.sin(a), z)))

    def seen(tri):
        # a big plate may be hidden in the middle and still show at its edges
        spots = [(1 / 3, 1 / 3, 1 / 3)]
        if (tri[1] - tri[0]).cross(tri[2] - tri[0]).length > 0.004:
            spots += [(a / 6, b / 6, (6 - a - b) / 6) for a in range(1, 5) for b in range(1, 6 - a)]
        for a, b, c in spots:
            p = tri[0] * a + tri[1] * b + tri[2] * c
            for d in rays:
                if tree.ray_cast(p + d * 0.0015, d)[0] is None:
                    return True
        return False

    data, shells = {}, {}
    for kind, tris in kinds.items():
        bm = bmesh.new()
        for t in tris:
            if seen(t):
                bm.faces.new([bm.verts.new(v) for v in t])
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=2e-4)
        shells[kind] = bm
    total = sum(len(b.faces) for k, b in shells.items())
    print("seen", {k: len(b.faces) for k, b in shells.items()}, total)
    for kind, bm in shells.items():
        me = bpy.data.meshes.new("thin")
        bm.to_mesh(me)
        bm.free()
        if total > info["total"] and len(me.polygons) > 1500:
            tmp = bpy.data.objects.new("thin", me)
            bpy.context.scene.collection.objects.link(tmp)
            tmp.modifiers.new("d", "DECIMATE").ratio = info["total"] / total * (1.25 if kind == PAINT else 0.85)
            bpy.context.view_layer.update()
            me = bpy.data.meshes.new_from_object(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()))
            bpy.data.objects.remove(tmp)
        me.calc_loop_triangles()
        key = "%02d_shell" % kind
        data[key + "|v"] = np.array([v.co[:] for v in me.vertices], "f4")
        data[key + "|f"] = np.array([t.vertices[:] for t in me.loop_triangles], "i4")
        print("part", key, len(me.loop_triangles))
    np.savez_compressed(os.path.join(G["ROOT"], "Blender", "Models", name + ".npz"), **data)


def build(col, spec, c):
    name, longer = c["model"], c.get("longer", 0.0)
    info = MODELS[name]
    data = np.load(os.path.join(G["ROOT"], "Blender", "Models", name + ".npz"))
    body, glass, screen = bmesh.new(), bmesh.new(), bmesh.new()
    split = c.get("split")
    half = longer / 2

    def place(v):
        # a longer car grows between the front seats and the rear wheels
        t = min(1.0, max(0.0, (v[1] + 0.10) / 0.95))
        return (float(v[0]), float(v[1]) - half + longer * t * t * (3 - 2 * t), float(v[2]))

    for key in sorted({k[:-2] for k in data.files}):
        kind = int(key[:2])
        bm = {GLASS: glass, SCREEN: screen}.get(kind, body)
        start = len(bm.faces)
        vs = [bm.verts.new(place(v)) for v in data[key + "|v"].tolist()]
        for f in data[key + "|f"].tolist():
            try:
                bm.faces.new([vs[i] for i in f]).material_index = kind if kind < 20 else 0
            except ValueError:
                pass
        bm.faces.ensure_lookup_table()
        new = bm.faces[start:]
        if kind in (PAINT, PAINT2, GLASS, SCREEN, LENS, TAIL):
            bm.normal_update()
            for f in new:
                p = f.calc_center_median()
                axis = Vector((0, max(-1.9, min(1.9, p.y)), 0.62))
                if f.normal.dot(p - axis) < 0:
                    f.normal_flip()
        else:
            bmesh.ops.recalc_face_normals(bm, faces=new)
    if name == "tahoe":  # the lettering on the front doors
        word = [f for f in body.faces if f.material_index != PAINT and abs(f.calc_center_median().x) > 0.8
                and -1.25 < f.calc_center_median().y < -0.45 and 0.88 < f.calc_center_median().z < 1.12]
        bmesh.ops.delete(body, geom=word, context="FACES")
    for v in list(body.verts):
        if not v.link_faces:
            body.verts.remove(v)
    body.normal_update()
    if split:  # two paints with a clean line between them
        paint = [f for f in body.faces if f.material_index == PAINT]
        G["cut"](body, (0, 0, split), Vector((0, 0, 1)), paint)
        for f in body.faces:
            if f.material_index == PAINT and (f.calc_center_median().z > split or f.normal.z > 0.62 and f.calc_center_median().z > split - 0.25):
                f.material_index = PAINT2
    if c.get("fine"):  # the upright pinstripes of the Maybach grille in front of the slats
        from mathutils.bvhtree import BVHTree
        tree = BVHTree.FromBMesh(body)
        for k in range(-17, 18):
            x = k * 0.0245
            rows = []
            for i in range(9):
                z = 0.545 + 0.215 * i / 8
                hit = tree.ray_cast(Vector((x, -4, z)), Vector((0, 1, 0)))[0]
                if hit:
                    rows.append(hit.y)
            if len(rows) > 5:
                y0, y1 = min(rows[:3]), min(rows[-3:])
                G["add_box"](body, (x, (y0 + y1) / 2 - 0.004, 0.652), (0.005, 0.012, 0.215), CHROME, 0, Matrix.Rotation(math.atan2(-(y1 - y0), 0.215), 4, "X"))
    for (y, z), s in ((c["plates"][0], -1), (c["plates"][1], 1)):
        y += s * half
        G["add_box"](body, (0, y, z), (0.53, 0.020, 0.125), TRIM, 0.004)
        G["add_box"](body, (0, y + s * 0.007, z), (0.51, 0.016, 0.108), WHITE, 0.004)
    # dark metal behind the gaps between the panels, and liners in the wheel arches
    back = [f for f in body.faces if f.material_index in (PAINT, PAINT2) and abs(f.normal.x) > 0.5 and f.calc_center_median().z < spec["belt"] + 0.05
            and abs(f.calc_center_median().x) > spec["hw"] * 0.7]
    twin = {}
    for f in back:
        for v in f.verts:
            if v not in twin:
                twin[v] = body.verts.new(v.co - Vector((math.copysign(0.030, v.co.x), 0, 0)))
        body.faces.new([twin[v] for v in f.verts]).material_index = TRIM
    r = spec["wheel"]
    for y in spec["axles"]:
        for s in (-1, 1):
            ring = [(y + (r + 0.075) * math.cos(t), r + 0.01 + (r + 0.075) * math.sin(t)) for t in (math.radians(-12 + 204 * k / 16) for k in range(17))]
            rows = [[body.verts.new((s * x, a, b)) for a, b in ring] for x in (spec["hw"] - 0.035, spec["hw"] - 0.42)]
            for k in range(16):
                f = body.faces.new((rows[0][k], rows[0][k + 1], rows[1][k + 1], rows[1][k]))
                f.material_index = TRIM
                f.normal_update()
                if f.normal.dot(Vector((f.calc_center_median().x, y, r)) - f.calc_center_median()) < 0:
                    f.normal_flip()
            wall = body.faces.new(rows[1])
            wall.material_index = TRIM
            wall.normal_update()
            if wall.normal.x * s < 0:
                wall.normal_flip()
    # a joint in the bonnet is only as deep as the dark plate under it
    top = [f for f in body.faces if f.material_index in (PAINT, PAINT2) and f.normal.z > 0.5 and f.calc_center_median().z < spec["belt"] + 0.12]
    twin = {}
    for f in top:
        for v in f.verts:
            if v not in twin:
                twin[v] = body.verts.new(v.co - Vector((0, 0, 0.030)))
        body.faces.new([twin[v] for v in f.verts]).material_index = TRIM
    body.normal_update()
    for at, size in c.get("covers", ()):  # a plain plate where the maker's mark was
        G["add_box"](body, at, size, CHROME, 0.006)
    lining = bmesh.new()
    made = {}
    y0, y1 = spec["cols"][0][0], spec["cols"][-1][0] + 0.2
    for f in body.faces:
        p = f.calc_center_median()
        if f.material_index in (PAINT, PAINT2, TRIM) and p.z > spec["belt"] + 0.02 and y0 < p.y < y1 and abs(p.x) < spec["hw"] - 0.10:
            for v in f.verts:
                if v not in made:
                    made[v] = lining.verts.new(v.co - v.normal * 0.014)
            try:
                lining.faces.new([made[v] for v in reversed(f.verts)])
            except ValueError:
                pass
    G["obj"]("Lining", lining, ["CarLining"], col, 45, recalc=False)
    G["obj"]("Body", body, MATS, col, 36, recalc=False)
    G["obj"]("Cabin", glass, ["CarGlass"], col, 45, recalc=False)
    uv = screen.loops.layers.uv.verify()
    lo = [min(v.co[i] for v in screen.verts) for i in range(3)]
    hi = [max(v.co[i] for v in screen.verts) for i in range(3)]
    print("windscreen", [round(v, 3) for v in (*lo, *hi)])
    for f in screen.faces:
        for l in f.loops:
            l[uv].uv = ((l.vert.co.x - lo[0]) / (hi[0] - lo[0]), (l.vert.co.z - lo[2]) / (hi[2] - lo[2]))
    G["obj"]("Windshield", screen, ["Windshield"], col, 60, recalc=False, keep_uv=(0,))
