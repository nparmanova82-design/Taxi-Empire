"""Pedestrians and passengers: a man and a woman made of limb parts whose origins are the joints.

Unity merges the parts into one skinned mesh and animates the joints. Facing -Y, feet at z = 0.
UVs point at a column of people_c.png (skin, hair, top, sleeves, trousers, shoes, detail, bag); rows are outfits.
"""
import math

import bmesh
import bpy
from mathutils import Matrix, Vector

H = {"__name__": "helpers"}
_p = r"C:\Users\admin\Desktop\Taxi Empire\Blender\helpers.py"
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), H)
SKIN, HAIR, TOP, SLEEVE, LEGS, SHOES, DETAIL, BAG = range(8)


def ring(z, rx, ry, cx=0.0, cy=0.0, n=12):
    return [(cx + rx * math.cos(2 * math.pi * i / n), cy + ry * math.sin(2 * math.pi * i / n), z) for i in range(n)]


class Part:
    def __init__(self, name, joint):
        self.name, self.joint, self.bm = name, Vector(joint), bmesh.new()
        self.uv = self.bm.loops.layers.uv.verify()

    def paint(self, color, start):
        for f in list(self.bm.faces)[start:]:
            for loop in f.loops:
                loop[self.uv].uv = ((color + 0.5) / 8, 0.5 / 8)

    def tube(self, color, rings, n=12):
        start = len(self.bm.faces)
        H["loft"](self.bm, [ring(*r, n=n) for r in rings])
        self.bm.faces.ensure_lookup_table()
        self.paint(color, start)
        return self

    def box(self, color, center, size, bevel=0.0, rot=None):
        start = len(self.bm.faces)
        H["add_box"](self.bm, center, size, 0, bevel, rot)
        self.bm.faces.ensure_lookup_table()
        if bevel:  # bevel reorders faces, so colour by position instead
            lo = [center[k] - size[k] * 0.75 for k in range(3)]
            hi = [center[k] + size[k] * 0.75 for k in range(3)]
            for f in self.bm.faces:
                c = f.calc_center_median()
                if all(lo[k] <= c[k] <= hi[k] for k in range(3)):
                    for loop in f.loops:
                        loop[self.uv].uv = ((color + 0.5) / 8, 0.5 / 8)
        else:
            self.paint(color, start)
        return self

    def finish(self, prefix, col):
        self.bm.transform(Matrix.Translation(-self.joint))
        H["new_object"](prefix + self.name, self.bm, ["People"], col, 70, keep_uv=(0,)).location = self.joint


def person(prefix, col, woman):
    sh, hip, waist = (0.172, 0.168, 0.118) if woman else (0.205, 0.158, 0.142)
    pelvis = Part("Pelvis", (0, 0, 0.93))
    pelvis.tube(LEGS, [(0.80, hip * 0.80, 0.085), (0.86, hip, 0.112), (0.95, hip * 0.97, 0.112), (1.03, waist, 0.098)])
    pelvis.tube(DETAIL if not woman else TOP, [(1.00, waist + 0.012, 0.105), (1.035, waist + 0.012, 0.105)])

    chest = Part("Chest", (0, 0, 1.04))
    bust = 0.135 if woman else 0.122
    chest.tube(TOP, [(0.98, waist + 0.022, 0.112), (1.10, waist + 0.016, 0.112), (1.24, sh * 0.86, bust, 0, -0.008),
                     (1.36, sh * 0.96, 0.118), (1.425, sh * 0.80, 0.092), (1.465, 0.085, 0.072), (1.480, 0.062, 0.060)])
    chest.tube(SKIN, [(1.45, 0.055, 0.055), (1.555, 0.050, 0.052)])
    if woman:
        chest.box(BAG, (-0.235, 0.0, 1.00), (0.08, 0.24, 0.19), 0.025)
        chest.box(BAG, (-0.205, 0.0, 1.24), (0.012, 0.03, 0.34), 0, Matrix.Rotation(math.radians(-10), 4, "Y"))
    else:
        chest.box(DETAIL, (0, -0.108, 1.36), (0.07, 0.03, 0.13), 0.010)

    head = Part("Head", (0, 0, 1.53))
    head.tube(SKIN, [(1.520, 0.030, 0.034, 0, -0.030), (1.545, 0.056, 0.066, 0, -0.018), (1.585, 0.070, 0.086, 0, -0.008),
                     (1.640, 0.077, 0.096), (1.700, 0.074, 0.092, 0, 0.004), (1.740, 0.052, 0.066, 0, 0.008),
                     (1.757, 0.018, 0.024, 0, 0.010)], 14)
    head.box(SKIN, (0, -0.103, 1.622), (0.021, 0.028, 0.040), 0, Matrix.Rotation(math.radians(-14), 4, "X"))
    for s in (-1, 1):
        head.box(SKIN, (s * 0.079, 0.006, 1.632), (0.014, 0.034, 0.050), 0)
        head.box(HAIR, (s * 0.029, -0.0905, 1.650), (0.019, 0.010, 0.009), 0)
        head.box(HAIR, (s * 0.030, -0.0910, 1.669), (0.031, 0.010, 0.006), 0)
    head.box(HAIR if not woman else BAG, (0, -0.088, 1.586), (0.034, 0.010, 0.006), 0)
    if woman:
        head.tube(HAIR, [(1.44, 0.075, 0.030, 0, 0.078), (1.52, 0.092, 0.052, 0, 0.060), (1.62, 0.091, 0.078, 0, 0.034),
                         (1.70, 0.088, 0.100, 0, 0.012), (1.752, 0.064, 0.078, 0, 0.010), (1.772, 0.020, 0.026, 0, 0.012)], 14)
    else:
        head.tube(HAIR, [(1.60, 0.078, 0.060, 0, 0.044), (1.66, 0.084, 0.082, 0, 0.022), (1.71, 0.083, 0.099, 0, 0.004),
                         (1.752, 0.060, 0.076, 0, 0.006), (1.770, 0.020, 0.026, 0, 0.010)], 14)

    parts = [pelvis, chest, head]
    for side, s in (("L", 1), ("R", -1)):  # the person's left is +X when facing -Y
        ax = s * (sh + 0.018)
        upper = Part("UpperArm_" + side, (ax, 0, 1.405))
        upper.tube(SLEEVE, [(1.425, 0.036, 0.042, ax), (1.39, 0.056, 0.058, ax), (1.25, 0.047, 0.050, ax), (1.10, 0.042, 0.044, ax)], 10)
        lower = Part("LowerArm_" + side, (ax, 0, 1.125))
        lower.tube(SLEEVE if not woman else SKIN, [(1.15, 0.041, 0.043, ax), (1.02, 0.037, 0.038, ax), (0.885, 0.030, 0.031, ax)], 10)
        lower.tube(SKIN, [(0.90, 0.021, 0.027, ax), (0.83, 0.022, 0.042, ax, -0.005), (0.765, 0.015, 0.034, ax, -0.012), (0.735, 0.008, 0.016, ax, -0.014)], 10)
        lx = s * 0.088
        thigh = Part("Thigh_" + side, (lx, 0, 0.90))
        thigh.tube(LEGS, [(0.94, 0.062, 0.080, lx), (0.86, 0.083, 0.094, lx), (0.68, 0.070, 0.079, lx), (0.49, 0.054, 0.061, lx)], 10)
        shin = Part("Shin_" + side, (lx, 0, 0.50))
        shin.tube(LEGS, [(0.53, 0.053, 0.060, lx), (0.38, 0.054, 0.062, lx, 0.008), (0.20, 0.047, 0.052, lx, 0.004), (0.075, 0.050, 0.056, lx)], 10)
        foot = Part("Foot_" + side, (lx, 0, 0.085))
        foot.box(SHOES, (lx, -0.055, 0.045), (0.090, 0.255, 0.085), 0.028)
        foot.box(DETAIL, (lx, -0.055, 0.008), (0.092, 0.262, 0.016), 0)
        parts += [upper, lower, thigh, shin, foot]
    for part in parts:
        part.finish(prefix, col)


def main():
    scene = H["get_scene"]("TaxiEmpire_People")
    H["show_scene"](scene)
    col = H["get_collection"]("People", scene)
    person("Man_", col, False)
    person("Woman_", col, True)
    print("people tris (both):", H["triangles"](col))


main()
