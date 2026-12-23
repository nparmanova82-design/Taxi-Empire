"""Pedestrians and passengers: a man and a woman made of limb parts whose origins are the joints.

Unity merges the parts into one skinned mesh and animates the joints. Facing -Y, feet at z = 0.
UVs point into people_c.png, 8 x 8 cells: columns skin, hair, top, sleeves, trousers, shoes, detail, bag; rows are
outfits (the material shifts the row). The front of the head is mapped onto the face drawn in the skin cell
(tools/make_textures.py); everything else takes the flat lower part of its cell.

Every limb ends in a rounded cap around its joint, so elbows, knees and hips stay closed when they bend.
Run headless: blender -b TaxiEmpire.blend --python build_people.py  (writes Art/People/People.fbx and Docs/people*.png)
"""
import math
import os

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = r"C:\Users\admin\Desktop\Taxi Empire"
H = {"__name__": "helpers"}
_p = os.path.join(ROOT, "Blender", "helpers.py")
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), H)
SKIN, HAIR, TOP, SLEEVE, LEGS, SHOES, DETAIL, BAG = range(8)
PLAIN_V = 0.25                        # flat colour, clear of the face and of the next row at small mip levels
FACE_U, FACE_Z0, FACE_Z1 = 0.17, 1.50, 1.78


def plain(color):
    return (color + 0.5) / 8, PLAIN_V / 8


def face_uv(co):
    u = min(max(0.5 + co.x / FACE_U, 0.04), 0.96)
    v = min(max(0.30 + (co.z - FACE_Z0) / (FACE_Z1 - FACE_Z0) * 0.68, 0.27), 0.98)
    return u / 8, v / 8


def ring(z, rx, ryf, ryb=None, cx=0.0, cy=0.0, n=16):
    """A horizontal ring, rounder at the front (ryf, towards -Y) or the back (ryb)."""
    ryb = ryf if ryb is None else ryb
    pts = []
    for i in range(n):
        a = 2 * math.pi * i / n
        c = math.cos(a)
        pts.append((cx + rx * math.sin(a), cy - (ryf if c > 0 else ryb) * c, z))
    return pts


def capped(rings, top=0.0, bottom=0.0):
    """Adds rounded ends: rings shrink like a sphere over `top` metres above the first ring and `bottom` below the last."""
    out = list(rings)
    if top:
        z, rx, ryf, ryb, cx, cy = rings[0]
        out = [(z + top * math.sin(a), rx * math.cos(a), ryf * math.cos(a), ryb * math.cos(a), cx, cy)
               for a in (math.radians(75), math.radians(40))] + out
    if bottom:
        z, rx, ryf, ryb, cx, cy = rings[-1]
        out += [(z - bottom * math.sin(a), rx * math.cos(a), ryf * math.cos(a), ryb * math.cos(a), cx, cy)
                for a in (math.radians(40), math.radians(75))]
    return out


def R(z, rx, ryf, ryb=None, cx=0.0, cy=0.0):
    return z, rx, ryf, ryf if ryb is None else ryb, cx, cy


class Part:
    def __init__(self, name, joint):
        self.name, self.joint, self.bm = name, Vector(joint), bmesh.new()
        self.uv = self.bm.loops.layers.uv.verify()

    def _new(self, start):
        self.bm.faces.ensure_lookup_table()
        return list(self.bm.faces)[start:]

    def paint(self, faces, color):
        for f in faces:
            for loop in f.loops:
                loop[self.uv].uv = plain(color)

    def tube(self, color, rings, n=16, top=0.0, bottom=0.0):
        start = len(self.bm.faces)
        rings = capped(rings, top, bottom)
        H["loft"](self.bm, [ring(z, rx, ryf, ryb, cx, cy, n) for z, rx, ryf, ryb, cx, cy in rings])
        faces = self._new(start)
        self.paint(faces, color)
        return faces

    def along_y(self, color, sections, n=14):
        """A loft along the foot: sections are (y, x centre, z centre, half width, half height, squareness)."""
        start = len(self.bm.faces)
        rings = []
        for y, cx, cz, hw, hh, sq in sections:
            pts = []
            for i in range(n):
                a = 2 * math.pi * i / n
                c, s = math.cos(a), math.sin(a)
                k = 2.0 / sq
                pts.append((cx + hw * math.copysign(abs(s) ** k, s), y, cz + hh * math.copysign(abs(c) ** k, c)))
            rings.append(pts)
        H["loft"](self.bm, rings)
        faces = self._new(start)
        self.paint(faces, color)
        return faces

    def solid(self, color, verts, faces_idx):
        vs = [self.bm.verts.new(v) for v in verts]
        made = [self.bm.faces.new([vs[i] for i in f]) for f in faces_idx]
        self.paint(made, color)
        return made

    def hair_shell(self, rings, n=12):
        """An open shell over the skull: each ring is an arc round the back, open at the front by `gap` radians."""
        rows = []
        for z, rx, ryf, ryb, cy, gap in rings:
            row = []
            for i in range(n + 1):
                a = gap + (2 * math.pi - 2 * gap) * i / n
                c = math.cos(a)
                row.append(self.bm.verts.new((rx * math.sin(a), cy - (ryf if c > 0 else ryb) * c, z)))
            rows.append(row)
        made = []
        for a, b in zip(rows, rows[1:]):
            for i in range(n):
                made.append(self.bm.faces.new((a[i], a[i + 1], b[i + 1], b[i])))
        self.paint(made, HAIR)
        return made

    def face_map(self, faces):
        """The front of the head shows the face drawn in the skin cell."""
        for f in faces:
            if f.calc_center_median().z > 1.495 and f.normal.y < -0.30:
                for loop in f.loops:
                    loop[self.uv].uv = face_uv(loop.vert.co)

    def finish(self, prefix, col, outward=()):
        bm = self.bm
        bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces if f not in outward])
        # open shells (hair) face away from the skull's centre
        for f in outward:
            c = f.calc_center_median()
            if f.normal.dot(c - Vector((0, 0.01, 1.63))) < 0:
                f.normal_flip()
        bm.normal_update()
        bm.transform(Matrix.Translation(-self.joint))
        obj = H["new_object"](prefix + self.name, bm, ["People"], col, 60, recalc=False, keep_uv=(0,))
        obj.location = self.joint
        return obj


def head_part(woman):
    head = Part("Head", (0, 0, 1.53))
    # (z, half width, front, back, centre y): chin, jaw, cheeks, eyes, brow, forehead, crown
    skull = [R(1.502, 0.020, 0.014, 0.012, 0, -0.074), R(1.512, 0.036, 0.022, 0.030, 0, -0.062),
             R(1.530, 0.054, 0.040, 0.058, 0, -0.034), R(1.560, 0.064, 0.072, 0.084, 0, -0.012),
             R(1.595, 0.070, 0.090, 0.094, 0, -0.002), R(1.632, 0.074, 0.097, 0.100, 0, 0.002),
             R(1.665, 0.076, 0.097, 0.102, 0, 0.004), R(1.697, 0.077, 0.094, 0.102, 0, 0.006),
             R(1.727, 0.072, 0.086, 0.096, 0, 0.008), R(1.751, 0.058, 0.066, 0.078, 0, 0.010),
             R(1.768, 0.034, 0.040, 0.048, 0, 0.012)]
    if woman:  # a little narrower and softer
        skull = [(z, rx * 0.95, f * 0.97, b * 0.97, cx, cy) for z, rx, f, b, cx, cy in skull]
    faces = head.tube(SKIN, skull, 16, top=0.008)
    head.bm.normal_update()
    head.face_map(faces)
    # nose: bridge, tip, wings
    nose = head.solid(SKIN, [(0, -0.090, 1.674), (0, -0.109, 1.619), (-0.015, -0.094, 1.607), (0.015, -0.094, 1.607),
                             (0, -0.098, 1.603), (0, -0.084, 1.640)],
                      [(0, 2, 1), (0, 1, 3), (2, 4, 1), (4, 3, 1), (0, 5, 2), (0, 3, 5), (5, 4, 2), (5, 3, 4)])
    bmesh.ops.recalc_face_normals(head.bm, faces=nose)
    head.bm.normal_update()
    head.face_map(nose)
    for s in (-1, 1):  # ears
        head.tube(SKIN, [R(1.605, 0.010, 0.012, 0.016, s * 0.074, 0.010), R(1.635, 0.013, 0.016, 0.020, s * 0.077, 0.012),
                         R(1.668, 0.011, 0.014, 0.018, s * 0.076, 0.012)], 6, top=0.008, bottom=0.008)
    if woman:
        hair = head.hair_shell([
            (1.785, 0.012, 0.014, 0.016, 0.012, 0.0), (1.774, 0.050, 0.054, 0.066, 0.010, 0.0),
            (1.752, 0.072, 0.082, 0.094, 0.008, 0.0), (1.722, 0.086, 0.100, 0.110, 0.006, 0.55),
            (1.690, 0.089, 0.103, 0.114, 0.006, 0.95), (1.640, 0.090, 0.100, 0.116, 0.006, 1.10),
            (1.580, 0.088, 0.090, 0.112, 0.010, 1.20), (1.510, 0.090, 0.060, 0.100, 0.026, 1.25),
            (1.440, 0.095, 0.040, 0.080, 0.045, 1.35), (1.405, 0.090, 0.030, 0.060, 0.052, 1.45)])
        # a fringe swept to one side
        hair += head.hair_shell([(1.760, 0.070, 0.082, 0.082, 0.004, 2.2), (1.735, 0.081, 0.102, 0.102, 0.004, 2.3),
                                 (1.712, 0.078, 0.104, 0.104, 0.004, 2.5)], 6)
    else:
        hair = head.hair_shell([
            (1.783, 0.012, 0.014, 0.016, 0.012, 0.0), (1.773, 0.046, 0.052, 0.062, 0.010, 0.0),
            (1.754, 0.068, 0.078, 0.090, 0.008, 0.0), (1.730, 0.082, 0.096, 0.106, 0.008, 0.45),
            (1.700, 0.084, 0.100, 0.108, 0.006, 0.85), (1.660, 0.083, 0.094, 0.108, 0.006, 1.30),
            (1.620, 0.080, 0.080, 0.104, 0.006, 1.55), (1.590, 0.070, 0.060, 0.096, 0.006, 1.75)])
    return head, hair


def person(prefix, col, woman):
    sh, hip, waist = (0.172, 0.165, 0.116) if woman else (0.205, 0.156, 0.140)
    objs = []

    pelvis = Part("Pelvis", (0, 0, 0.93))
    pelvis.tube(LEGS, [R(1.045, waist - 0.004, 0.094, 0.090), R(1.00, waist + 0.006, 0.100, 0.098),
                       R(0.95, hip * 0.97, 0.108, 0.118 if woman else 0.108),
                       R(0.89, hip, 0.110, 0.128 if woman else 0.116, 0, 0.004),
                       R(0.83, hip * 0.88, 0.098, 0.110, 0, 0.006), R(0.79, hip * 0.62, 0.075, 0.080, 0, 0.004)], 14, bottom=0.03)
    if not woman:  # belt with a buckle
        pelvis.tube(BAG, [R(0.985, waist + 0.010, 0.105, 0.102), R(1.018, waist + 0.009, 0.102, 0.099)], 14)
        pelvis.along_y(DETAIL, [(-0.114, 0, 1.001, 0.014, 0.012, 6), (-0.106, 0, 1.001, 0.014, 0.012, 6)], 6)
    objs.append(pelvis.finish(prefix, col))

    chest = Part("Chest", (0, 0, 1.04))
    bust = 0.132 if woman else 0.116
    chest.tube(TOP, [R(0.975, waist + 0.016, 0.104, 0.102), R(1.06, waist + 0.012, 0.106, 0.100),
                     R(1.16, sh * 0.80, 0.116 if not woman else 0.110, 0.104), R(1.26, sh * 0.88, bust, 0.108, 0, -0.004),
                     R(1.33, sh * 0.95, 0.118, 0.110), R(1.395, sh * 1.0, 0.104, 0.102),
                     R(1.432, sh * 0.88, 0.090, 0.092), R(1.458, sh * 0.62, 0.078, 0.082, 0, 0.004),
                     R(1.478, 0.068, 0.062, 0.066, 0, 0.006)], 14)
    # collar round the neck, and for men a placket down the front
    chest.tube(DETAIL if not woman else TOP, [R(1.452, 0.074, 0.070, 0.074, 0, 0.004), R(1.492, 0.066, 0.064, 0.068, 0, 0.006)], 12)
    chest.tube(SKIN, [R(1.46, 0.054, 0.054, 0.058, 0, 0.004), R(1.51, 0.050, 0.050, 0.055, 0, 0.004),
                      R(1.56, 0.047, 0.046, 0.052, 0, 0.006)], 10)
    if woman:  # shoulder bag on a strap
        chest.along_y(BAG, [(-0.085, -0.218, 0.99, 0.030, 0.07, 5), (0.085, -0.218, 0.99, 0.030, 0.07, 5)], 8)
        chest.tube(BAG, [R(1.44, 0.006, 0.012, 0.012, -0.180), R(1.05, 0.006, 0.012, 0.012, -0.214)], 5)
    objs.append(chest.finish(prefix, col))

    head, hair = head_part(woman)
    objs.append(head.finish(prefix, col, outward=set(hair)))

    for side, s in (("L", 1), ("R", -1)):  # the person's left is +X when facing -Y
        ax = s * (sh + 0.018)
        upper = Part("UpperArm_" + side, (ax, 0, 1.405))
        mx = ax - s * 0.014
        upper.tube(SLEEVE, [R(1.405, 0.046, 0.050, 0.050, mx), R(1.36, 0.048, 0.050, 0.048, mx),
                            R(1.28, 0.043, 0.045, 0.043, mx), R(1.20, 0.040, 0.042, 0.041, mx),
                            R(1.125, 0.039, 0.041, 0.040, ax - s * 0.004)], 10, top=0.03, bottom=0.038)
        objs.append(upper.finish(prefix, col))

        lower = Part("LowerArm_" + side, (ax, 0, 1.125))
        sleeve = SLEEVE if not woman else SKIN
        lower.tube(sleeve, [R(1.125, 0.037, 0.039, 0.039, ax), R(1.07, 0.037, 0.042, 0.040, ax),
                            R(1.00, 0.033, 0.037, 0.034, ax), R(0.925, 0.029, 0.032, 0.030, ax)], 10, top=0.037)
        if not woman:  # cuff
            lower.tube(SLEEVE, [R(0.935, 0.032, 0.035, 0.033, ax), R(0.905, 0.032, 0.035, 0.033, ax)], 10)
        # hand: wrist, palm (wide front to back, thin side to side), fingers, and a thumb on the front
        lower.tube(SKIN, [R(0.925, 0.022, 0.027, 0.025, ax), R(0.885, 0.021, 0.029, 0.027, ax),
                          R(0.845, 0.020, 0.043, 0.040, ax, -0.002), R(0.800, 0.018, 0.043, 0.040, ax, -0.004),
                          R(0.760, 0.015, 0.038, 0.036, ax, -0.006)], 8, bottom=0.03)
        tx = ax - s * 0.010
        lower.tube(SKIN, [R(0.860, 0.012, 0.013, 0.013, tx, -0.034), R(0.825, 0.010, 0.011, 0.011, tx, -0.048),
                          R(0.795, 0.009, 0.010, 0.010, tx, -0.052)], 6, top=0.01, bottom=0.01)
        objs.append(lower.finish(prefix, col))

        lx = s * 0.088
        thigh = Part("Thigh_" + side, (lx, 0, 0.90))
        thigh.tube(LEGS, [R(0.95, 0.070, 0.084, 0.090, lx), R(0.88, 0.080, 0.090, 0.098, lx, 0.004),
                          R(0.78, 0.074, 0.082, 0.086, lx), R(0.66, 0.064, 0.070, 0.074, lx),
                          R(0.56, 0.056, 0.060, 0.062, lx), R(0.50, 0.054, 0.058, 0.058, lx)], 12, top=0.04, bottom=0.05)
        objs.append(thigh.finish(prefix, col))

        shin = Part("Shin_" + side, (lx, 0, 0.50))
        shin.tube(LEGS, [R(0.50, 0.053, 0.058, 0.058, lx), R(0.43, 0.054, 0.058, 0.070, lx, 0.006),
                         R(0.35, 0.053, 0.056, 0.070, lx, 0.008), R(0.24, 0.046, 0.050, 0.054, lx, 0.004),
                         R(0.14, 0.044, 0.048, 0.050, lx), R(0.095, 0.047, 0.050, 0.052, lx)], 12, top=0.05, bottom=0.02)
        objs.append(shin.finish(prefix, col))

        foot = Part("Foot_" + side, (lx, 0, 0.085))
        # a trainer: heel at +Y, toe at -Y; (y, x, z centre, half width, half height, squareness)
        foot.along_y(SHOES, [(0.070, lx, 0.060, 0.030, 0.040, 3.0), (0.058, lx, 0.064, 0.043, 0.058, 3.2),
                             (0.020, lx, 0.064, 0.047, 0.062, 3.4), (-0.030, lx, 0.052, 0.050, 0.048, 3.4),
                             (-0.090, lx, 0.040, 0.050, 0.036, 3.2), (-0.140, lx, 0.034, 0.045, 0.030, 3.0),
                             (-0.172, lx, 0.030, 0.033, 0.022, 2.6), (-0.184, lx, 0.026, 0.015, 0.012, 2.4)], 10)
        foot.along_y(DETAIL, [(0.076, lx, 0.012, 0.036, 0.012, 5), (0.060, lx, 0.012, 0.047, 0.013, 5),
                              (-0.150, lx, 0.012, 0.050, 0.013, 5), (-0.186, lx, 0.012, 0.030, 0.011, 5)], 8)
        foot.tube(LEGS, [R(0.125, 0.046, 0.049, 0.051, lx), R(0.090, 0.044, 0.047, 0.048, lx)], 12)
        objs.append(foot.finish(prefix, col))
    return objs


def render(scene, col):
    """A quick look with the real atlas (outfit rows 0 and 5): Docs/people.png and Docs/people_faces.png."""
    img = bpy.data.images.load(os.path.join(ROOT, "TaxiEmpire3D", "Assets", "Art", "Textures", "people_c.png"), check_existing=True)
    img.reload()
    looks = []
    for row in (0, 5):
        m = bpy.data.materials.get(f"PeoplePreview{row}") or bpy.data.materials.new(f"PeoplePreview{row}")
        m.use_nodes = True
        nt = m.node_tree
        nt.nodes.clear()
        out = nt.nodes.new("ShaderNodeOutputMaterial")
        bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
        bsdf.inputs["Roughness"].default_value = 0.8
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image, tex.interpolation = img, "Linear"
        uv = nt.nodes.new("ShaderNodeUVMap")
        shift = nt.nodes.new("ShaderNodeVectorMath")
        shift.operation = "ADD"
        shift.inputs[1].default_value = (0, row / 8, 0)
        nt.links.new(uv.outputs["UV"], shift.inputs[0])
        nt.links.new(shift.outputs[0], tex.inputs["Vector"])
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        nt.links.new(bsdf.outputs[0], out.inputs["Surface"])
        looks.append(m)
    preview = bpy.data.collections.get("PeoplePreview") or bpy.data.collections.new("PeoplePreview")
    if preview.name not in scene.collection.children:
        scene.collection.children.link(preview)
    for o in list(preview.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for k, (kind, dx, yaw) in enumerate((("Man_", -0.45, 0), ("Woman_", 0.45, 0), ("Man_", -1.3, 70), ("Woman_", 1.3, -70))):
        for o in col.objects:
            if o.name.startswith(kind):
                c = o.copy()
                c.data = o.data.copy()
                c.data.materials.clear()
                c.data.materials.append(looks[k % 2])
                c.matrix_world = Matrix.Translation((dx, 0, 0)) @ Matrix.Rotation(math.radians(yaw), 4, "Z") @ o.matrix_world
                preview.objects.link(c)
    col.hide_render = True
    try:
        scene.render.engine = "BLENDER_EEVEE"
    except TypeError:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x, scene.render.resolution_y = 1200, 900
    world = scene.world or bpy.data.worlds.new("PeopleWorld")
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.6, 0.68, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.0
    sun = bpy.data.objects.get("PeopleSun") or bpy.data.objects.new("PeopleSun", bpy.data.lights.new("PeopleSun", "SUN"))
    if sun.name not in scene.collection.objects:
        scene.collection.objects.link(sun)
    sun.data.energy = 3.5
    sun.rotation_euler = (math.radians(50), 0, math.radians(-30))
    cam = bpy.data.objects.get("PeopleCam") or bpy.data.objects.new("PeopleCam", bpy.data.cameras.new("PeopleCam"))
    if cam.name not in scene.collection.objects:
        scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.lens = 50
    cam.location = Vector((0.0, -4.6, 1.25))
    cam.rotation_euler = (Vector((0, 0, 0.95)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(ROOT, "Docs", "people.png")
    bpy.ops.render.render(write_still=True)
    # and a close look at the faces
    cam.data.lens = 35
    cam.location = Vector((0.0, -1.25, 1.64))
    cam.rotation_euler = (Vector((0, 0, 1.63)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(ROOT, "Docs", "people_faces.png")
    bpy.ops.render.render(write_still=True)
    col.hide_render = False
    for o in list(preview.objects):
        bpy.data.objects.remove(o, do_unlink=True)


def main():
    scene = H["get_scene"]("TaxiEmpire_People")
    col = H["get_collection"]("People", scene)
    for o in list(col.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    with bpy.context.temp_override(scene=scene, view_layer=scene.view_layers[0]):
        objs = person("Man_", col, False) + person("Woman_", col, True)
        print("people tris (both):", H["triangles"](col))
        path = os.path.join(ROOT, "TaxiEmpire3D", "Assets", "Art", "People", "People.fbx")
        bpy.ops.export_scene.fbx(
            filepath=path, collection=col.name, object_types={"MESH"}, apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
            mesh_smooth_type="EDGE", use_triangles=True, bake_anim=False, path_mode="STRIP")
        print(os.path.basename(path), os.path.getsize(path) // 1024, "KB,", len(objs), "objects")
        if os.environ.get("PEOPLE_RENDER", "1") == "1":
            render(scene, col)
    bpy.ops.wm.save_mainfile()


main()
