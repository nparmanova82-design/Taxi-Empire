"""Pedestrians, passengers and drivers: six men and six women made of limb parts whose origins are the joints.

Unity merges the parts into one skinned mesh per look and animates the joints; the joints of all men (and of all women)
are the same, so a person can change into any other. Facing -Y, feet at z = 0. The heads come from people_heads.py.
UVs point into people_c.png: the columns are CELLS of people_heads.py, the rows are outfits (the material shifts the row).
Parts named ...Far are simple versions for people further away.

Every limb ends in a rounded cap around its joint, so elbows, knees and hips stay closed when they bend.
Run headless: blender -b TaxiEmpire.blend --python build_people.py  (writes Art/People/People.fbx)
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
P = {"__name__": "people_heads"}
_p = os.path.join(ROOT, "Blender", "people_heads.py")
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), P)
SKIN, HAIR, TOP, SLEEVE, LEGS, SHOES, DETAIL, BAG = "SKIN", "HAIR", "TOP", "SLEEVE", "LEGS", "SHOES", "DETAIL", "BAG"
# cloth is laid round the limb and along it, between these heights
CLOTH = {TOP: (0.95, 1.50), SLEEVE: (0.88, 1.46), LEGS: (0.06, 1.06)}


def plain(cell):
    return P["cell_uv"](cell, 0.5, 0.5)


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
        if color in CLOTH:
            low, high = CLOTH[color]
            cx, cy = rings[0][4], rings[0][5]
            for f in faces:
                for loop in f.loops:
                    co = loop.vert.co
                    turn = abs(math.atan2(co.x - cx, -(co.y - cy))) / math.pi
                    loop[self.uv].uv = P["cell_uv"](color, turn, (co.z - low) / (high - low))
        return faces

    def finger(self, color, points, radii, n=7):
        """A finger: a rounded tube along a bent line."""
        start = len(self.bm.faces)
        pts = [Vector(p) for p in points]
        tip = pts[-1] + (pts[-1] - pts[-2]).normalized() * radii[-1] * 0.8
        pts.append(tip)
        radii = list(radii) + [radii[-1] * 0.35]
        rings, side = [], None
        for k, p in enumerate(pts):
            t = (pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)]).normalized()
            if side is None:
                side = t.cross(Vector((0, 1, 0)) if abs(t.y) < 0.8 else Vector((1, 0, 0))).normalized()
            side = (side - t * side.dot(t)).normalized()
            up = t.cross(side)
            rings.append([p + (side * math.cos(a) + up * math.sin(a)) * radii[k] for a in (2 * math.pi * i / n for i in range(n))])
        H["loft"](self.bm, rings)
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

    def finish(self, prefix, col, outward=()):
        bm = self.bm
        bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces if f not in outward])
        bm.normal_update()
        bm.transform(Matrix.Translation(-self.joint))
        obj = H["new_object"](prefix + self.name, bm, ["People"], col, 60, recalc=False, keep_uv=(0,))
        obj.location = self.joint
        return obj


WRIST = 0.905
RIM = 0.0187                          # half the thickness of the steering wheel rim, at the scale of a person
GRIP_IN, GRIP_DOWN = 0.026, 0.082     # where the rim runs through the closed hand: towards the palm and below the wrist


def hand_shape(part, ax, s, grip):
    """A hand with four fingers and a thumb, hanging down with the palm towards the body: open, or closed round a wheel rim
    that runs along Y (the thumb is at -Y). CarDriver.cs knows the same GRIP numbers."""
    across = (-0.031, -0.0105, 0.0105, 0.031)          # index, middle, ring, little finger
    if not grip:
        part.tube(SKIN, [R(0.925, 0.021, 0.026, 0.025, ax), R(0.885, 0.018, 0.031, 0.030, ax), R(0.855, 0.0155, 0.041, 0.040, ax),
                         R(0.828, 0.0135, 0.042, 0.041, ax)], 12, bottom=0.010)
        for y, length in zip(across, (0.072, 0.080, 0.074, 0.058)):
            x, z, pts = ax, 0.832, []
            for k, bend in enumerate((4, 14, 26, 36)):
                pts.append((x, y * (1 + 0.05 * k), z))
                step = (0.010, 0.42 * length, 0.32 * length, 0.26 * length)[min(k + 1, 3)]
                x -= s * step * math.sin(math.radians(bend))
                z -= step * math.cos(math.radians(bend))
            part.finger(SKIN, pts + [(x, y * 1.2, z)], (0.0105, 0.0098, 0.0092, 0.0084, 0.0074))
        part.finger(SKIN, [(ax, -0.022, 0.888), (ax - s * 0.004, -0.042, 0.862), (ax - s * 0.009, -0.055, 0.835), (ax - s * 0.013, -0.058, 0.808)],
                    (0.0130, 0.0122, 0.0105, 0.0085))
        return
    cx, cz = ax - s * GRIP_IN, WRIST - GRIP_DOWN
    part.tube(SKIN, [R(0.925, 0.021, 0.026, 0.025, ax), R(0.885, 0.018, 0.033, 0.031, ax + s * 0.002), R(0.856, 0.0155, 0.041, 0.040, ax + s * 0.006),
                     R(0.826, 0.0130, 0.042, 0.041, ax + s * 0.008)], 12, bottom=0.010)
    for y, last in zip(across, (196, 204, 200, 186)):
        pts = []
        for k in range(8):
            a = math.radians(-14 + (last + 14) * k / 7)
            r = RIM + 0.0088 + (0.006 if k == 0 else 0.0025 if k == 1 else 0)
            pts.append((cx + s * r * math.cos(a), y, cz - r * math.sin(a)))
        part.finger(SKIN, pts, (0.0112, 0.0108, 0.0102, 0.0100, 0.0096, 0.0092, 0.0088, 0.0078))
    r = RIM + 0.0095
    part.finger(SKIN, [(ax - s * 0.002, -0.020, 0.890), (cx + s * 0.008, -0.040, cz + r + 0.008), (cx - s * 0.012, -0.050, cz + r * 0.86),
                       (cx - s * r, -0.055, cz + 0.004), (cx - s * r * 0.90, -0.056, cz - 0.016)], (0.0135, 0.0126, 0.0116, 0.0104, 0.0086))


#        belly  sleeves   shoulders of the cloth
MEN = [(0.000, "long"), (0.006, "long"), (0.000, "short"), (0.030, "short"), (0.016, "long"), (0.020, "long")]
WOMEN = [(0.000, "short"), (0.004, "long"), (0.000, "long"), (0.006, "short"), (0.018, "long"), (0.000, "short")]


def mitten(part, ax, s):
    """A hand for the distance."""
    part.tube(SKIN, [R(0.925, 0.021, 0.026, 0.025, ax), R(0.855, 0.016, 0.040, 0.040, ax), R(0.790, 0.013, 0.036, 0.034, ax - s * 0.010)], 6, bottom=0.02)


def person(prefix, col, woman, number):
    sh, hip, waist = (0.146, 0.165, 0.116) if woman else (0.176, 0.156, 0.136)
    belly, sleeves = (WOMEN if woman else MEN)[number]
    waist += belly * 0.7
    hip += belly * 0.25
    objs = []

    pelvis = Part("Pelvis", (0, 0, 0.93))
    pelvis.tube(LEGS, [R(1.045, waist - 0.004, 0.094 + belly, 0.090), R(1.00, waist + 0.006, 0.100 + belly, 0.098),
                       R(0.95, hip * 0.97, 0.108 + belly * 0.4, 0.118 if woman else 0.108),
                       R(0.89, hip, 0.110, 0.128 if woman else 0.116, 0, 0.004),
                       R(0.845, hip * 0.93, 0.103, 0.116, 0, 0.005), R(0.81, hip * 0.62, 0.080, 0.090, 0, 0.004)], 20, bottom=0.03)
    if not woman:  # belt with a buckle
        pelvis.tube(BAG, [R(0.985, waist + 0.010, 0.105 + belly, 0.102), R(1.018, waist + 0.009, 0.102 + belly, 0.099)], 14)
        pelvis.along_y(DETAIL, [(-0.114 - belly, 0, 1.001, 0.014, 0.012, 6), (-0.106 - belly, 0, 1.001, 0.014, 0.012, 6)], 6)
    objs.append(pelvis.finish(prefix, col))

    chest = Part("Chest", (0, 0, 1.04))
    bust = 0.132 if woman else 0.116
    chest.tube(TOP, [R(0.975, waist + 0.016, 0.104 + belly, 0.102), R(1.06, waist + 0.012, 0.106 + belly * 1.35, 0.100),
                     R(1.16, max(sh * 0.80, waist), (0.116 if not woman else 0.110) + belly, 0.104), R(1.26, sh * 0.93, bust, 0.108, 0, -0.004),
                     R(1.33, sh * 0.99, 0.118, 0.110), R(1.372, sh * 1.08, 0.104, 0.104), R(1.398, sh * 1.10, 0.092, 0.096, 0, 0.002),
                     R(1.419, sh * 1.03, 0.080, 0.088, 0, 0.003), R(1.434, sh * 0.88, 0.073, 0.082, 0, 0.004), R(1.449, sh * 0.67, 0.069, 0.078, 0, 0.005),
                     R(1.463, sh * 0.47, 0.066, 0.073, 0, 0.006), R(1.478, 0.064, 0.061, 0.067, 0, 0.006)], 24)
    # collar round the neck, and for men a placket down the front
    chest.tube(DETAIL if not woman else TOP, [R(1.462, 0.071, 0.067, 0.073, 0, 0.005), R(1.492, 0.062, 0.060, 0.066, 0, 0.006)], 18)
    chest.tube(SKIN, [R(1.46, 0.054, 0.054, 0.058, 0, 0.004), R(1.51, 0.050, 0.050, 0.055, 0, 0.004),
                      R(1.56, 0.047, 0.046, 0.052, 0, 0.006)], 16)
    if woman:  # a bag on a strap across the body
        chest.along_y(BAG, [(0.150, -0.176, 0.965, 0.028, 0.075, 5), (-0.010, -0.176, 0.965, 0.028, 0.075, 5)], 10)
        chest.finger(BAG, [(-0.172, 0.02, 1.03), (-0.128, -0.092 - belly, 1.09), (-0.070, -0.121 - belly, 1.17), (-0.012, -0.139, 1.265), (0.040, -0.116, 1.36),
                           (0.066, -0.076, 1.436), (0.070, 0.0, 1.466), (0.052, 0.088, 1.425), (0.0, 0.118, 1.30), (-0.085, 0.112, 1.13), (-0.172, 0.08, 1.03)], [0.0075] * 11, 6)
    objs.append(chest.finish(prefix, col))

    for name, low in (("Head", False), ("HeadFar", True)):
        head = Part(name, (0, 0, 1.53))
        objs.append(head.finish(prefix, col, outward=P["build"](head, woman, number, low)))

    for side, s in (("L", 1), ("R", -1)):  # the person's left is +X when facing -Y
        ax = s * (sh + 0.018)
        upper = Part("UpperArm_" + side, (ax, 0, 1.405))
        mx = ax - s * 0.014
        upper.tube(SLEEVE, [R(1.392, 0.043, 0.050, 0.050, mx), R(1.35, 0.048, 0.052, 0.051, mx),
                            R(1.28, 0.043, 0.045, 0.043, mx), R(1.20, 0.040, 0.042, 0.041, mx),
                            R(1.125, 0.039, 0.041, 0.040, ax - s * 0.004)] if sleeves == "long" else
                   [R(1.392, 0.043, 0.050, 0.050, mx), R(1.35, 0.049, 0.054, 0.053, mx), R(1.28, 0.050, 0.053, 0.051, mx), R(1.235, 0.050, 0.053, 0.051, mx)], 14,
                   top=0.026, bottom=0.038 if sleeves == "long" else 0.0)
        if sleeves == "short":
            upper.tube(SKIN, [R(1.30, 0.040, 0.043, 0.041, mx), R(1.22, 0.041, 0.043, 0.041, mx), R(1.125, 0.037, 0.039, 0.038, ax - s * 0.004)], 12, bottom=0.036)
        objs.append(upper.finish(prefix, col))

        lower = Part("LowerArm_" + side, (ax, 0, 1.125))
        sleeve = SLEEVE if sleeves == "long" else SKIN
        lower.tube(sleeve, [R(1.125, 0.037, 0.039, 0.039, ax), R(1.07, 0.037, 0.042, 0.040, ax),
                            R(1.00, 0.033, 0.037, 0.034, ax), R(0.925, 0.029, 0.032, 0.030, ax)] if sleeves == "long" else
                   [R(1.125, 0.036, 0.038, 0.037, ax), R(1.075, 0.036, 0.041, 0.038, ax), R(1.00, 0.030, 0.035, 0.032, ax), R(0.905, 0.021, 0.026, 0.025, ax)], 12, top=0.036)
        if sleeves == "long":  # cuff
            lower.tube(SLEEVE, [R(0.935, 0.032, 0.035, 0.033, ax), R(0.905, 0.032, 0.035, 0.033, ax)], 10)
        objs.append(lower.finish(prefix, col))
        for name, grip in (("Hand_", False), ("Grip_", True)):
            hand = Part(name + side, (ax, 0, WRIST))
            hand_shape(hand, ax, s, grip)
            objs.append(hand.finish(prefix, col))

        far = Part("HandFar_" + side, (ax, 0, WRIST))
        mitten(far, ax, s)
        objs.append(far.finish(prefix, col))

        lx = s * 0.088
        thigh = Part("Thigh_" + side, (lx, 0, 0.90))
        thigh.tube(LEGS, [R(0.95, 0.070, 0.098, 0.104, lx), R(0.88, hip - 0.083, 0.105, 0.114 if not woman else 0.122, lx, 0.004),
                          R(0.79, 0.076, 0.093, 0.098, lx, 0.002), R(0.72, 0.070, 0.079, 0.083, lx), R(0.66, 0.064, 0.070, 0.074, lx),
                          R(0.56, 0.056, 0.060, 0.062, lx), R(0.50, 0.054, 0.058, 0.058, lx)], 16, top=0.04, bottom=0.05)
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


def main():
    scene = H["get_scene"]("TaxiEmpire_People")
    col = H["get_collection"]("People", scene)
    for o in list(col.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    with bpy.context.temp_override(scene=scene, view_layer=scene.view_layers[0]):
        objs = []
        for k in range(6):
            objs += person(f"Man{k}_", col, False, k) + person(f"Woman{k}_", col, True, k)

        def tris(prefix, skip):
            return sum(len(f.vertices) - 2 for o in objs if o.name.startswith(prefix) and not any(w in o.name for w in skip) for f in o.data.polygons)
        for kind in ("Man", "Woman"):
            for k in range(6):
                near, far = tris(f"{kind}{k}_", ("Far", "Grip")), tris(f"{kind}{k}_", ("Head_", "Hand_", "Grip")) - tris(f"{kind}{k}_Head", ("Far",))
                print(f"{kind}{k}: {near} triangles close up, {far} further away")
        path = os.path.join(ROOT, "TaxiEmpire3D", "Assets", "Art", "People", "People.fbx")
        bpy.ops.export_scene.fbx(
            filepath=path, collection=col.name, object_types={"MESH"}, apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
            mesh_smooth_type="EDGE", use_triangles=True, bake_anim=False, path_mode="STRIP")
        print(os.path.basename(path), os.path.getsize(path) // 1024, "KB,", len(objs), "objects")
    bpy.ops.wm.save_mainfile()


main()
