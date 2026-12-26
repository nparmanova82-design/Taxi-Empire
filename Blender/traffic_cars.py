"""The light copy of a dealership car that drives in the traffic: the same real body, glass and wheels with fewer faces and
materials. Executed by build_real_cars.py, which passes its own names in (G); objects are called Npc_<id>, _Cabin, _Wheel."""
import bmesh
import bpy
from mathutils import Matrix, Vector

G = {}
# the cars one meets in the streets of Tashkent
IDS = ("matiz", "spark", "nexia2", "nexia3", "lacetti", "cobalt", "gentra", "onix", "monza", "malibu2", "songplus", "tahoe")
BODY = ["CarPaint", "CarTrim", "NpcHeadlight", "NpcTaillight", "CarChrome"]
SLOT = {"CarPaint": 0, "CarPaint2": 1, "CarHeadlight": 2, "CarTaillight": 3, "CarLensRed": 3, "CarChrome": 4, "CarWhite": 4, "CarAmber": 4}
GONE = {"CarLens", "CarLining"}
FACES, WHEEL_FACES = 7500, 420


def plain(name):
    return name.split("_", 1)[1].split(".")[0]


def thin(bm, faces):
    """Fewer faces, the same shape."""
    bmesh.ops.triangulate(bm, faces=bm.faces)
    if len(bm.faces) <= faces:
        return bm
    me = bpy.data.meshes.new("thin")
    for m in BODY:
        me.materials.append(None)
    bm.to_mesh(me)
    tmp = bpy.data.objects.new("thin", me)
    bpy.context.scene.collection.objects.link(tmp)
    mod = tmp.modifiers.new("d", "DECIMATE")
    mod.ratio = faces / len(bm.faces)
    bpy.context.view_layer.update()
    out = bmesh.new()
    out.from_mesh(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh())
    bm.free()
    bpy.data.objects.remove(tmp)
    return out


def plates(col, prefix):
    """The middle of the front and the rear number plate and which way they look: [x, y, z, nx, ny, nz] in Blender axes."""
    body = bpy.data.objects[prefix + "Body"]
    white = [k for k, m in enumerate(body.data.materials) if plain(m.name) == "CarWhite"]
    found = []
    for s in (-1, 1):
        faces = [p for p in body.data.polygons if p.material_index in white and abs(p.center.x) < 0.30 and p.center.y * s > 1.0 and p.normal.y * s > 0.8]
        faces = [p for p in faces if p.area > 0.004]
        if not faces:
            raise RuntimeError(prefix + " has no plate at the end %d" % s)
        out = max(p.center.y * s for p in faces)
        faces = [p for p in faces if p.center.y * s > out - 0.03]
        area = sum(p.area for p in faces)
        at = sum((p.center * p.area for p in faces), Vector()) / area
        n = sum((p.normal * p.area for p in faces), Vector()).normalized()
        found.append([round(v, 4) for v in (*at, *n)])
        print("plate", prefix, found[-1], "area", round(area, 4))
    return found


def build(col, spec, c):
    prefix, name = c["id"] + "_", "Npc_" + c["id"]
    out = G["H"]["get_collection"](name, bpy.context.scene)
    body, glass = bmesh.new(), bmesh.new()
    for o in list(col.objects):
        part = o.name[len(prefix):]
        if o.type != "MESH" or part.startswith(("Wheel", "Signal", "TaxiSign", "Lining")):
            continue
        names = [plain(m.name) for m in o.data.materials]
        for bm, keep in ((body, lambda n: "Glass" not in n and n != "Windshield" or n == "CarLampGlass"), (glass, lambda n: n in ("CarGlass", "Windshield"))):
            me = o.data.copy()
            me.transform(o.matrix_world)
            one = bmesh.new()
            one.from_mesh(me)
            drop = [f for f in one.faces if not keep(names[f.material_index]) or names[f.material_index] in GONE]
            bmesh.ops.delete(one, geom=drop, context="FACES")
            for f in one.faces:
                f.material_index = SLOT.get(names[f.material_index], 1) if bm is body else 0
            me.materials.clear()   # this also forgets which face wears what, so it comes before the faces
            for m in BODY:
                me.materials.append(None)
            one.to_mesh(me)
            one.free()
            bm.from_mesh(me)
    bmesh.ops.remove_doubles(body, verts=body.verts, dist=2e-4)
    body = thin(body, FACES * (2 if c["id"] == "tahoe" else 1))
    glass = thin(glass, 500)
    # a plain dark cabin behind the tinted glass: floor, dashboard, seats
    hw, belt, (a, _, b) = spec["hw"], spec["belt"], (spec["cols"][0][0], 0, min(spec["cols"][-1][0], spec["stations"][-1][0] - 0.45))
    box = G["add_box"]
    box(body, (0, (a + b) / 2 + 0.1, belt - 0.62), (hw * 1.7, b - a + 0.1, 0.04), 1)
    box(body, (0, a + 0.30, belt - 0.16), (hw * 1.7, 0.42, 0.24), 1, 0.05)
    box(body, (0, b - 0.1, belt - 0.10), (hw * 1.6, 0.5, 0.05), 1)
    for x in (-0.36, 0.36):
        box(body, (x, a + 1.27, belt - 0.42), (0.48, 0.50, 0.16), 1, 0.05)
        box(body, (x, a + 1.53, belt - 0.06), (0.46, 0.12, 0.66), 1, 0.05, Matrix.Rotation(-0.2, 4, "X"))
        box(body, (x, a + 1.62, belt + 0.33), (0.24, 0.08, 0.16), 1, 0.03)
    box(body, (0, min(b - 0.35, a + 2.45), belt - 0.12), (hw * 1.45, 0.14, 0.56), 1, 0.05, Matrix.Rotation(-0.25, 4, "X"))
    G["PREFIX"][0] = ""
    G["obj"](name, body, BODY, out, 40, recalc=False)
    G["obj"](name + "_Cabin", glass, ["NpcGlass"], out, 45, recalc=False)
    wheel = bmesh.new()
    src = bpy.data.objects[prefix + "Wheel_FL"]
    wheel.from_mesh(src.data)
    marks = [plain(m.name) for m in src.data.materials]
    for f in wheel.faces:
        f.material_index = 1 if marks[f.material_index] == "CarRim" else 0
    wheel = thin(wheel, WHEEL_FACES * 2)
    G["obj"](name + "_Wheel", wheel, ["CarTire", "CarRim"], out, 40, recalc=False)
    print("traffic", name, [sum(1 for p in o.data.polygons) for o in out.objects])
    return out
