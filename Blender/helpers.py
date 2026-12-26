"""Shared modelling helpers and the material palette. Loaded with load() by every build script."""
import math
import os

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = r"C:\Users\admin\Desktop\Taxi Empire"
TEX = os.path.join(ROOT, "TaxiEmpire3D", "Assets", "Art", "Textures")
PREFIX = "KS1_"


def mat(color, metallic=0.0, rough=0.8, emission=0.0, alpha=1.0, tex=None, tile=1.0, bump=1.0, cutout=False, glow=None):
    """tex: texture set name; tile: metres covered by one texture repeat (0 = UVs are already 0..1);
    glow: emission strength reached at night by the matching _e texture or by the flat colour."""
    return dict(color=color, metallic=metallic, rough=rough, emission=emission, alpha=alpha, tex=tex, tile=tile,
                bump=bump, cutout=cutout, glow=glow or 0.0)


MATERIALS = {
    # cars
    "CarPaint": mat((1.0, 0.52, 0.008), 0.0, 0.10),
    "CarPaint2": mat((0.60, 0.61, 0.63), 0.0, 0.10),  # the upper colour of two-tone cars, set per car in Unity
    "CarTrim": mat((0.018, 0.018, 0.02), 0.0, 0.5),
    "CarChrome": mat((0.75, 0.76, 0.78), 1.0, 0.16),
    "CarGlass": mat((0.02, 0.03, 0.04), 0.0, 0.04, alpha=0.38),
    "Windshield": mat((0.02, 0.03, 0.04), 0.0, 0.04, alpha=0.10),
    "CarWhite": mat((0.85, 0.85, 0.83), 0.0, 0.4),
    "CarHeadlight": mat((0.9, 0.93, 0.97), 0.2, 0.08),
    "CarLampGlass": mat((0.12, 0.125, 0.135), 0.6, 0.06),
    "CarTaillight": mat((0.55, 0.012, 0.012), 0.0, 0.12),
    "CarTire": mat((0.018, 0.018, 0.019), 0.0, 0.88),
    "CarRim": mat((0.58, 0.60, 0.63), 0.9, 0.28),
    "TaxiSign": mat((1.0, 0.85, 0.40), 0.0, 0.4, glow=2.2),
    "CarLens": mat((0.80, 0.85, 0.90), 0.0, 0.03, alpha=0.14),  # clear lamp covers
    "CarLensRed": mat((0.50, 0.006, 0.010), 0.0, 0.05, alpha=0.62),
    "CarAmber": mat((0.85, 0.24, 0.02), 0.0, 0.12),
    "CarSignal": mat((1.0, 0.125, 0.0), 0.0, 0.3, 1.9),
    "CarReverse": mat((0.72, 0.73, 0.74), 0.0, 0.08),
    "CarReverseOn": mat((1.0, 0.98, 0.94), 0.0, 0.2, 3.2),
    "CarLining": mat((0.42, 0.41, 0.385), 0.0, 0.95),
    "CarPlastic": mat((0.070, 0.071, 0.075), 0.0, 0.6, tex="grain", tile=0.09, bump=0.35),
    "CarPlasticLight": mat((0.31, 0.29, 0.255), 0.0, 0.7, tex="grain", tile=0.09, bump=0.35),
    "CarSeat": mat((0.12, 0.12, 0.13), 0.0, 0.9, tex="fabric", tile=0.22, bump=0.7),
    "CarSeatLeather": mat((0.075, 0.060, 0.050), 0.0, 0.5, tex="grain", tile=0.10, bump=0.25),
    "CarCarpet": mat((0.03, 0.03, 0.033), 0.0, 1.0, tex="fabric", tile=0.10, bump=0.9),
    "CarScreen": mat((0.004, 0.004, 0.005), 0.0, 0.2),
    "CarMirror": mat((0.85, 0.87, 0.9), 1.0, 0.03),
    "NpcGlass": mat((0.012, 0.016, 0.022), 0.0, 0.05, alpha=0.62),  # tinted, but the driver shows through
    "NpcHeadlight": mat((0.88, 0.9, 0.95), 0.1, 0.1, glow=5.0),
    "NpcTaillight": mat((0.50, 0.012, 0.012), 0.0, 0.15, glow=1.2),
    "NpcTaillightOn": mat((0.80, 0.02, 0.015), 0.0, 0.15, 2.4),
    # streets
    "Asphalt": mat((0.80, 0.80, 0.80), 0.0, 1.0, tex="asphalt", tile=5.0, bump=0.8),
    "RoadMark": mat((0.72, 0.72, 0.69), 0.0, 0.75, tex="concrete", tile=2.5, bump=0.4),
    "Sidewalk": mat((0.80, 0.80, 0.80), 0.0, 1.0, tex="pavers", tile=2.2),
    "Paving": mat((0.62, 0.60, 0.58), 0.0, 1.0, tex="pavers", tile=3.4),
    "Curb": mat((0.66, 0.65, 0.63), 0.0, 1.0, tex="concrete", tile=2.0),
    "Grass": mat((1.0, 1.0, 1.0), 0.0, 1.0, tex="grass", tile=6.0),
    "Concrete": mat((0.60, 0.60, 0.60), 0.0, 1.0, tex="concrete", tile=3.0),
    "ConcreteDark": mat((0.22, 0.22, 0.225), 0.0, 1.0, tex="concrete", tile=4.0),
    "PlasterWhite": mat((0.80, 0.79, 0.76), 0.0, 1.0, tex="plaster", tile=3.0),
    "PlasterSand": mat((0.60, 0.46, 0.29), 0.0, 1.0, tex="plaster", tile=3.0),
    "Bricks": mat((0.85, 0.85, 0.85), 0.0, 1.0, tex="bricks", tile=1.6),
    "RoofTile": mat((0.85, 0.85, 0.85), 0.0, 1.0, tex="rooftile", tile=2.4),
    "AwningRed": mat((0.42, 0.030, 0.026), 0.0, 0.75, tex="fabric", tile=0.8, bump=0.3),
    "AwningTeal": mat((0.018, 0.20, 0.21), 0.0, 0.75, tex="fabric", tile=0.8, bump=0.3),
    "SignWarm": mat((0.95, 0.62, 0.20), 0.0, 0.5, glow=2.5),
    "SignBlue": mat((0.10, 0.36, 0.80), 0.0, 0.5, glow=2.5),
    "SignGreen": mat((0.05, 0.48, 0.20), 0.0, 0.5, glow=2.5),
    "Metal": mat((0.085, 0.09, 0.095), 0.5, 0.45),
    "MetalLight": mat((0.42, 0.43, 0.44), 0.7, 0.4),
    "GlassRail": mat((0.10, 0.15, 0.17), 0.0, 0.08, alpha=0.45),
    "Glass": mat((0.03, 0.05, 0.065), 0.0, 0.05),
    "Wood": mat((0.60, 0.42, 0.26), 0.0, 1.0, tex="bark", tile=1.2, bump=0.3),
    "Bark": mat((0.9, 0.9, 0.9), 0.0, 1.0, tex="bark", tile=1.0),
    "Leaves": mat((0.95, 1.0, 0.9), 0.0, 0.85, tex="leaves", tile=0, cutout=True),
    "LeavesWarm": mat((1.0, 0.88, 0.62), 0.0, 0.85, tex="leaves", tile=0, cutout=True),
    "LampGlow": mat((1.0, 0.80, 0.50), 0.0, 0.4, glow=7.0),
    "LightOff": mat((0.035, 0.035, 0.035), 0.0, 0.3),
    "LightRed": mat((1.0, 0.03, 0.015), 0.0, 0.4, 5.0),
    "LightAmber": mat((1.0, 0.42, 0.01), 0.0, 0.4, 5.0),
    "LightGreen": mat((0.02, 0.85, 0.25), 0.0, 0.4, 4.5),
    "TaxiYellow": mat((0.95, 0.52, 0.01), 0.0, 0.5),
    # river, bridges and mountains
    "Stone": mat((0.62, 0.58, 0.52), 0.0, 1.0, tex="concrete", tile=2.4),
    "Rock": mat((0.40, 0.385, 0.36), 0.0, 1.0, tex="concrete", tile=5.0, bump=1.6),
    "BridgeSteel": mat((0.36, 0.055, 0.035), 0.3, 0.45),
    "Pine": mat((0.030, 0.085, 0.038), 0.0, 0.95),
    "PineLight": mat((0.050, 0.120, 0.050), 0.0, 0.95),
    "CanvasOrange": mat((0.78, 0.23, 0.03), 0.0, 0.85, tex="fabric", tile=0.6, bump=0.4),
    "CanvasBlue": mat((0.05, 0.20, 0.48), 0.0, 0.85, tex="fabric", tile=0.6, bump=0.4),
    "CanvasGreen": mat((0.10, 0.24, 0.08), 0.0, 0.85, tex="fabric", tile=0.6, bump=0.4),
    "CanvasDark": mat((0.05, 0.045, 0.04), 0.0, 0.95),
    "Felt": mat((0.80, 0.76, 0.67), 0.0, 1.0, tex="fabric", tile=0.8, bump=0.8),
    "FeltRed": mat((0.45, 0.05, 0.04), 0.0, 1.0, tex="fabric", tile=0.8, bump=0.6),
    "Fire": mat((1.0, 0.27, 0.03), 0.0, 0.6, glow=3.0),
    # water, buses, tuning centre and farm
    # signs drawn by tools/make_signs.py
    "Plates": mat((0.92, 0.92, 0.92), 0.0, 0.45, tex="plates", tile=0),
    "BusLine": mat((1.0, 1.0, 1.0), 0.0, 0.35, emission=1.9, tex="busline", tile=0),
    "FuelSigns": mat((1.0, 1.0, 1.0), 0.0, 0.5, tex="fuelsigns", tile=0, glow=1.5),
    "BusLime": mat((0.42, 0.66, 0.06), 0.0, 0.16),
    # inside the shop of a filling station it is light at any hour
    "ShopWall": mat((0.86, 0.87, 0.86), 0.0, 0.35, glow=0.40),
    "ShopTiles": mat((0.62, 0.62, 0.60), 0.0, 0.7, glow=0.22),
    "ShopGlass": mat((0.10, 0.15, 0.17), 0.0, 0.06, alpha=0.14),
    "StationGreen": mat((0.02, 0.30, 0.13), 0.0, 0.4, glow=0.35),
    "HullWhite": mat((0.86, 0.87, 0.88), 0.0, 0.18),
    "HullBlue": mat((0.03, 0.14, 0.36), 0.0, 0.16),
    "HullRed": mat((0.55, 0.035, 0.03), 0.0, 0.16),
    "HullDark": mat((0.03, 0.032, 0.036), 0.0, 0.45),
    "BusGreen": mat((0.045, 0.30, 0.13), 0.0, 0.16),
    "BusSeat": mat((0.05, 0.13, 0.32), 0.0, 0.9, tex="fabric", tile=0.22, bump=0.7),
    "ShopRed": mat((0.62, 0.028, 0.022), 0.1, 0.3),
    "ShopFloor": mat((0.36, 0.37, 0.39), 0.0, 0.35),
    "NeonBlue": mat((0.12, 0.45, 1.0), 0.0, 0.4, 1.2, glow=5.0),
    "NeonRed": mat((1.0, 0.07, 0.05), 0.0, 0.4, 1.2, glow=5.0),
    "Hay": mat((0.72, 0.55, 0.24), 0.0, 1.0, tex="bark", tile=0.7, bump=0.8),
    "BarnRed": mat((0.95, 0.20, 0.13), 0.0, 0.9, tex="bark", tile=1.4, bump=0.3),
    "Crops": mat((1.0, 1.0, 1.0), 0.0, 1.0, tex="crops", tile=0, cutout=True),
    # people
    "People": mat((1.0, 1.0, 1.0), 0.0, 0.85, tex="people", tile=0),
}
for _name in ("panel", "brick", "office", "hotel", "modern", "house", "shop"):
    MATERIALS["Facade" + _name.capitalize()] = mat((1.0, 1.0, 1.0), 0.0, 1.0, tex="facade_" + _name, tile=0,
                                                  glow=3.2 if _name == "shop" else 2.2)


def material(name):
    """Blender preview of a palette entry: same colours and colour textures as in Unity."""
    d = MATERIALS[name]
    m = bpy.data.materials.get(PREFIX + name) or bpy.data.materials.new(PREFIX + name)
    if m.node_tree is None:
        m.use_nodes = True
    tree = m.node_tree
    bsdf = next(n for n in tree.nodes if n.type == "BSDF_PRINCIPLED")
    for n in list(tree.nodes):
        if n.type in {"TEX_IMAGE", "MAPPING", "UVMAP", "MIX", "TEX_COORD"}:
            tree.nodes.remove(n)
    rgba = (*d["color"], 1.0)
    bsdf.inputs["Base Color"].default_value = rgba
    bsdf.inputs["Metallic"].default_value = d["metallic"]
    bsdf.inputs["Roughness"].default_value = d["rough"]
    bsdf.inputs["Alpha"].default_value = d["alpha"]
    bsdf.inputs["Emission Color"].default_value = rgba
    bsdf.inputs["Emission Strength"].default_value = min(d["emission"], 2.0)
    m.diffuse_color = (*d["color"], d["alpha"])
    m.use_backface_culling = not d["cutout"]
    if d["tex"]:
        path = os.path.join(TEX, d["tex"] + "_c.png")
        img = bpy.data.images.load(path, check_existing=True)
        coord, mapping, tex = (tree.nodes.new(t) for t in ("ShaderNodeTexCoord", "ShaderNodeMapping", "ShaderNodeTexImage"))
        tex.image = img
        scale = 1.0 / d["tile"] if d["tile"] else 1.0
        mapping.inputs["Scale"].default_value = (scale, scale, scale)
        tree.links.new(coord.outputs["UV"], mapping.inputs["Vector"])
        tree.links.new(mapping.outputs["Vector"], tex.inputs["Vector"])
        tint = tree.nodes.new("ShaderNodeMix")
        tint.data_type, tint.blend_type = "RGBA", "MULTIPLY"
        tint.inputs[0].default_value = 1.0
        colors = [i for i in tint.inputs if i.type == "RGBA"]
        colors[0].default_value = rgba
        tree.links.new(tex.outputs["Color"], colors[1])
        tree.links.new(next(o for o in tint.outputs if o.type == "RGBA"), bsdf.inputs["Base Color"])
        if d["cutout"]:
            tree.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    return m


def box_uv(bm, skip=()):
    """UVs in metres, projected along the strongest axis of each face. Faces whose material is in skip keep theirs."""
    layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        if f.material_index in skip:
            continue
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            c = loop.vert.co
            if az >= ax and az >= ay:
                loop[layer].uv = (c.x, c.y)
            elif ax >= ay:
                loop[layer].uv = (c.y, c.z)
            else:
                loop[layer].uv = (c.x, c.z)


def new_object(name, bm, mats, collection, smooth_angle=35, recalc=True, keep_uv=()):
    old = bpy.data.objects.get(name)
    if old:
        bpy.data.objects.remove(old, do_unlink=True)
    mesh = bpy.data.meshes.new(name)
    if recalc:
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    box_uv(bm, keep_uv)
    limit = math.radians(smooth_angle)
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(0) < limit
    bm.to_mesh(mesh)
    bm.free()
    for m in mats:
        mesh.materials.append(material(m))
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    return obj


def add_box(bm, center, size, mat=0, bevel=0.0, rot=None, segments=2):
    m = Matrix.Translation(center)
    if rot:
        m = m @ rot
    verts = bmesh.ops.create_cube(bm, size=1.0, matrix=m @ Matrix.Diagonal((*size, 1.0)))["verts"]
    for f in {f for v in verts for f in v.link_faces}:
        f.material_index = mat
    if bevel:
        edges = list({e for v in verts for e in v.link_edges})
        res = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=segments, affect="EDGES", profile=0.5)
        for f in res["faces"]:
            f.material_index = mat


def add_cyl(bm, center, radius, depth, axis="X", segs=24, mat=0, r2=None, rot=None):
    turn = {"X": Matrix.Rotation(math.pi / 2, 4, "Y"), "Y": Matrix.Rotation(math.pi / 2, 4, "X"),
            "Z": Matrix.Identity(4)}[axis]
    m = Matrix.Translation(center) @ (rot or Matrix.Identity(4)) @ turn
    verts = bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=radius,
                                  radius2=radius if r2 is None else r2, depth=depth, matrix=m)["verts"]
    for f in {f for v in verts for f in v.link_faces}:
        f.material_index = mat


def loft(bm, rings, mat=0, cap=True, closed=True):
    """Skins a list of rings (equal length lists of points)."""
    rows = [[bm.verts.new(p) for p in ring] for ring in rings]
    n = len(rows[0])
    faces = []
    for a, b in zip(rows, rows[1:]):
        for i in range(n if closed else n - 1):
            faces.append(bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i])))
    if cap and closed:
        faces += [bm.faces.new(rows[0]), bm.faces.new(list(reversed(rows[-1])))]
    for f in faces:
        f.material_index = mat
    return rows


def cut(bm, co, no, faces):
    """Slice only the given faces with a plane (neighbours stay watertight)."""
    faces = [f for f in faces if f.is_valid]
    geom = set(faces)
    for f in faces:
        geom.update(f.edges)
        geom.update(f.verts)
    bmesh.ops.bisect_plane(bm, geom=list(geom), dist=1e-5, plane_co=co, plane_no=no)


def get_scene(name):
    return bpy.data.scenes.get(name) or bpy.data.scenes.new(name)


def show_scene(scene):
    (bpy.context.window or bpy.context.window_manager.windows[0]).scene = scene


def get_collection(name, scene):
    """Empties (or creates) a collection that only these scripts use."""
    col = bpy.data.collections.get(name) or bpy.data.collections.new(name)
    if col.name not in scene.collection.children:
        scene.collection.children.link(col)
    for o in list(col.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    return col


def triangles(col):
    total = 0
    for o in col.objects:
        if o.type == "MESH":
            o.data.calc_loop_triangles()
            total += len(o.data.loop_triangles)
    return total
