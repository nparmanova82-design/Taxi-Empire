"""Modular city kit: roads, textured buildings, trees and street furniture, plus a preview street.

Road tiles are 20 x 20 m with a 12 m carriageway; traffic drives on the right. Buildings are light boxes whose
windows live in the facade textures (one repeat = 4 bays x 4 floors) with real geometry for what catches the light.
"""
import json
import math
import os
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

H = {"__name__": "helpers"}
_p = r"C:\Users\admin\Desktop\Taxi Empire\Blender\helpers.py"
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), H)
new_object, add_box, add_cyl, loft = (H[k] for k in ("new_object", "add_box", "add_cyl", "loft"))

ROAD, CURB_W, HALF, WALK_H = 6.0, 0.3, 10.0, 0.12
FOOTPRINTS = {}


# ================================================================ ground tiles
def grid_tile(name, xs, ys, cell, mats, col):
    """Flat tile from a grid; cell(x, y) -> (material index, height). Steps get a curb face."""
    xs, ys = sorted({round(v, 4) for v in xs}), sorted({round(v, 4) for v in ys})
    info = [[cell((a + b) / 2, (c + d) / 2) for c, d in zip(ys, ys[1:])] for a, b in zip(xs, xs[1:])]
    curb = mats.index("Curb") if "Curb" in mats else 0
    bm = bmesh.new()

    def quad(points, m):
        bm.faces.new([bm.verts.new(p) for p in points]).material_index = m

    for i, (a, b) in enumerate(zip(xs, xs[1:])):
        for j, (c, d) in enumerate(zip(ys, ys[1:])):
            m, z = info[i][j]
            quad(((a, c, z), (b, c, z), (b, d, z), (a, d, z)), m)
            if i + 1 < len(info) and info[i + 1][j][1] != z:
                z2 = info[i + 1][j][1]
                quad(((b, c, z), (b, c, z2), (b, d, z2), (b, d, z)), curb)
            if j + 1 < len(info[i]) and info[i][j + 1][1] != z:
                z2 = info[i][j + 1][1]
                quad(((a, d, z), (b, d, z), (b, d, z2), (a, d, z2)), curb)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0005)
    bm.normal_update()
    bmesh.ops.dissolve_limit(bm, angle_limit=0.01, verts=bm.verts, edges=bm.edges, delimit={"MATERIAL"})
    return new_object(name, bm, mats, col, 20, recalc=False)


TILE = ["Asphalt", "RoadMark", "Sidewalk", "Curb"]
ASPH, MARK, WALK, CURB = range(4)


def road_straight(col, length=60.0):
    """One piece between two junction tiles."""
    end = length / 2
    xs = [-HALF, -ROAD - CURB_W, -ROAD, ROAD, ROAD + CURB_W, HALF]
    for v in (0.08, 0.20, 2.93, 3.07, 5.55, 5.67):
        xs += [v, -v]
    ys = [-end, end] + [y for k in range(int(length / 5)) for y in (-end + 5 * k + 1.25, -end + 5 * k + 3.75)]

    def cell(x, y):
        ax = abs(x)
        if ax > ROAD:
            return (CURB if ax < ROAD + CURB_W else WALK), WALK_H
        dash = 2.93 < ax < 3.07 and 1.25 < (y + end) % 5 < 3.75
        return (MARK if dash or 0.08 < ax < 0.20 or 5.55 < ax < 5.67 else ASPH), 0.0

    grid_tile("Road_Straight", xs, ys, cell, TILE, col)


def road_junction(name, arms, crossings, col):
    """arms: subset of N(+Y) S(-Y) E(+X) W(-X)."""
    cuts = [-HALF, -ROAD - CURB_W, -ROAD, ROAD, ROAD + CURB_W, HALF, -0.2, -0.08, 0.08, 0.2]
    if crossings:
        cuts += [s * v for v in (6.6, 8.9, 9.35, 9.75) for s in (-1, 1)] + [-ROAD + 0.5 * k for k in range(25)]

    def in_arm(x, y):
        if abs(x) < ROAD and abs(y) > ROAD:
            return ("N" if y > 0 else "S"), x, y
        if abs(y) < ROAD and abs(x) > ROAD:
            return ("E" if x > 0 else "W"), y, x
        return None, 0, 0

    def is_road(x, y):
        return (abs(x) < ROAD and abs(y) < ROAD) or in_arm(x, y)[0] in tuple(arms)

    def cell(x, y):
        if not is_road(x, y):
            near = any(is_road(x + dx, y + dy) for dx in (-CURB_W, 0, CURB_W) for dy in (-CURB_W, 0, CURB_W))
            return (CURB if near else WALK), WALK_H
        arm, across, along = in_arm(x, y)
        if arm and crossings:
            dist = abs(along)
            if 6.6 < dist < 8.9:
                return (MARK if int((across + ROAD) / 0.5) % 2 else ASPH), 0.0
            approach = {"S": x > 0.2, "N": x < -0.2, "W": y < -0.2, "E": y > 0.2}[arm]
            if 9.35 < dist < 9.75 and approach:
                return MARK, 0.0
        return ASPH, 0.0

    grid_tile(name, cuts, cuts, cell, TILE, col)


def ground_blocks(col):
    """60 x 60 m inside of a city block."""
    def yard(x, y):
        m = max(abs(x), abs(y))
        return (0 if m > 13.5 else 2 if m > 10.5 else 1), WALK_H

    def park(x, y):
        path = min(abs(x), abs(y)) < 1.6 or max(abs(x), abs(y)) > 27
        return (0 if path or math.hypot(x, y) < 7.5 else 1), WALK_H

    mats = ["Paving", "Grass", "ConcreteDark", "Curb"]
    edges = [-30, -13.5, -10.5, 10.5, 13.5, 30]
    grid_tile("Ground_Block", edges, edges, yard, mats, col)
    cuts = [-30, -27, 27, 30, -1.6, 1.6] + [v * s for v in (3, 4.5, 6, 7.5) for s in (-1, 1)]
    grid_tile("Ground_Park", cuts, cuts, park, mats, col)
    grid_tile("Ground_Plaza", [-30, 30], [-30, 30], lambda x, y: (0, WALK_H), mats, col)

    def station(x, y):  # filling station: open to the road along -Y, level with the carriageway
        if y < -26 and 9 < abs(x) < 21:
            return 2, WALK_H * 0.5
        return (1, WALK_H) if y > 12 or abs(x) > 26 else (2, WALK_H)

    grid_tile("Ground_Fuel", [-30, -26, -21, -9, 9, 21, 26, 30], [-30, -26, 12, 30], station, mats, col)


# ================================================================ buildings
def building(name, bays, deep, floors, facade, col, wall, bay=3.6, fh=3.1, shop=True, roof="flat", loggias=(),
             awning=None, sign=None, pilasters=False, accent="PlasterWhite", setback=0):
    mats = [facade, wall, accent, "FacadeShop", "Metal", "RoofTile", awning or "AwningRed", "GlassRail", "ConcreteDark",
            sign or "SignWarm", "Glass"]
    FAC, WALL, ACC, SHOP, METAL, TILE_, AWN, RAIL, TAR, SIGN, GLASS = range(11)
    w, d = bays * bay, deep * bay
    ground_h = 4.2 if shop else 1.1
    top = ground_h + fh * (floors - 1 if shop else floors)
    rnd = random.Random(name)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()

    def panel(a, b, z0, z1, m, rect):
        f = bm.faces.new([bm.verts.new(p) for p in ((*a, z0), (*b, z0), (*b, z1), (*a, z1))])
        f.material_index = m
        for loop, c in zip(f.loops, ((rect[0], rect[1]), (rect[2], rect[1]), (rect[2], rect[3]), (rect[0], rect[3]))):
            loop[uv].uv = c

    corners = [(-w / 2, -d / 2), (w / 2, -d / 2), (w / 2, d / 2), (-w / 2, d / 2)]
    count_v = (floors - 1 if shop else floors) / 4
    for k in range(4):
        a, b = corners[k], corners[(k + 1) % 4]
        n = (bays if k % 2 == 0 else deep) / 4
        shift, lift = rnd.randrange(4) / 4, rnd.randrange(4) / 4
        panel(a, b, ground_h, top, FAC, (shift, lift, shift + n, lift + count_v))
        if shop:
            panel(a, b, 0, ground_h, SHOP, (shift, 0, shift + n, 1))
        else:
            panel(a, b, 0, ground_h, WALL, (0, 0, n, 1))

    def band(z, h, out, m):
        for s in (-1, 1):
            add_box(bm, (0, s * (d / 2 + out / 2), z), (w + 2 * out, out, h), m)
            add_box(bm, (s * (w / 2 + out / 2), 0, z), (out, d, h), m)

    band(ground_h - 0.02, 0.34 if shop else 0.14, 0.14, ACC)
    if pilasters:
        for x, y in corners:
            add_box(bm, (x, y, (ground_h + top) / 2), (0.55, 0.55, top - ground_h), ACC)
    if shop:
        for s in (-1, 1):
            n = max(1, bays // 4)
            for k in range(n):
                x = (k - (n - 1) / 2) * w / n
                add_box(bm, (x, s * (d / 2 + 0.10), ground_h - 0.62), (w / n * 0.62, 0.14, 0.52), SIGN if (k + (s > 0)) % 2 == 0 else METAL, 0.02)
            if awning:
                slope = Matrix.Rotation(math.radians(s * -16), 4, "X")
                add_box(bm, (0, s * (d / 2 + 0.75), ground_h - 1.05), (w * 0.94, 1.5, 0.05), AWN, 0, slope)
    else:
        for s in (-1, 1):  # entrances with a canopy
            for k in range(max(1, bays // 5)):
                x = (k - (max(1, bays // 5) - 1) / 2) * bay * 4
                add_box(bm, (x, s * (d / 2 + 0.05), 1.22), (1.5, 0.16, 2.4), METAL)
                add_box(bm, (x, s * (d / 2 + 0.14), 1.22), (1.2, 0.02, 2.1), GLASS)
                add_box(bm, (x, s * (d / 2 + 0.75), 2.62), (2.5, 1.5, 0.14), ACC)
                add_box(bm, (x, s * (d / 2 + 0.6), 0.12), (2.3, 1.2, 0.24), TAR)
    for bay_i in loggias:
        x = -w / 2 + (bay_i + 0.5) * bay
        for s in (-1, 1):
            for f in range(floors - 1 if shop else floors):
                z = ground_h + f * fh
                add_box(bm, (x, s * (d / 2 + 0.6), z + 0.06), (bay * 0.94, 1.2, 0.14), ACC)
                add_box(bm, (x, s * (d / 2 + 1.17), z + 0.60), (bay * 0.94, 0.05, 0.95), RAIL if floors > 9 or shop else ACC)
                for e in (-1, 1):
                    add_box(bm, (x + e * bay * 0.455, s * (d / 2 + 0.6), z + fh / 2), (0.08, 1.2, fh), ACC)

    if roof == "flat":
        f = bm.faces.new([bm.verts.new((x, y, top)) for x, y in corners])
        f.material_index = TAR
        band(top + 0.30, 0.75, 0.16, ACC)
        for s in (-1, 1):
            add_box(bm, (0, s * (d / 2 - 0.13), top + 0.33), (w, 0.26, 0.66), ACC)
            add_box(bm, (s * (w / 2 - 0.13), 0, top + 0.33), (0.26, d, 0.66), ACC)
        add_box(bm, (w * 0.18, d * 0.08, top + 1.35), (4.2, 3.4, 2.7), ACC)
        add_box(bm, (w * 0.18, d * 0.08, top + 2.75), (4.5, 3.7, 0.12), TAR)
        for k in range(4):
            add_box(bm, (-w * 0.33 + k * 1.9, -d * 0.16, top + 0.62), (1.3, 1.1, 0.95), METAL, 0.04, segments=1)
        add_cyl(bm, (-w * 0.12, d * 0.22, top + 2.3), 0.035, 4.6, "Z", 6, METAL)
        if setback:
            sw, sd, sh = w * 0.62, d * 0.62, fh * setback
            for k in range(4):
                a, b = ((corners[k][0] * 0.62, corners[k][1] * 0.62), (corners[(k + 1) % 4][0] * 0.62, corners[(k + 1) % 4][1] * 0.62))
                n = round((bays if k % 2 == 0 else deep) * 0.62) / 4
                panel(a, b, top, top + sh, FAC, (0, 0, n, setback / 4))
            add_box(bm, (0, 0, top + sh + 0.15), (sw + 0.5, sd + 0.5, 0.3), ACC)
            add_cyl(bm, (0, 0, top + sh + 5), 0.12, 10, "Z", 8, METAL, 0.04)
    else:
        e, ridge = 0.7, d * 0.30
        a = [Vector((sx * (w / 2 + e), sy * (d / 2 + e), top)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        r0, r1 = Vector((-w / 2 + d * 0.32, 0, top + ridge)), Vector((w / 2 - d * 0.32, 0, top + ridge))
        for pts in ((a[0], a[1], r1, r0), (a[2], a[3], r0, r1), (a[1], a[2], r1), (a[3], a[0], r0)):
            bm.faces.new([bm.verts.new(p) for p in pts]).material_index = TILE_
        bm.faces.new([bm.verts.new(p) for p in reversed(a)]).material_index = ACC
        band(top - 0.12, 0.22, 0.30, ACC)
        for s in (-1, 1):
            add_box(bm, (s * w * 0.22, d * 0.12, top + ridge * 0.9), (0.8, 0.8, 1.9), WALL)
    FOOTPRINTS[name] = [round(w, 2), round(d, 2), round(top, 2)]
    return new_object(name, bm, mats, col, 25, recalc=False, keep_uv=(FAC, SHOP))


def buildings(col):
    building("Bld_Panel9", 10, 4, 9, "FacadePanel", col, "Concrete", shop=False, loggias=(1, 4, 5, 8))
    building("Bld_Panel5", 8, 3, 5, "FacadePanel", col, "Concrete", shop=False, loggias=(1, 6), roof="flat")
    building("Bld_Office", 5, 5, 12, "FacadeOffice", col, "ConcreteDark", fh=3.5, accent="Concrete", sign="SignBlue")
    building("Bld_Tower", 6, 6, 21, "FacadeOffice", col, "ConcreteDark", fh=3.5, accent="Concrete", sign="SignBlue", setback=4)
    building("Bld_Brick5", 6, 4, 5, "FacadeBrick", col, "Bricks", roof="hip", awning="AwningTeal", pilasters=True, sign="SignGreen")
    building("Bld_Hotel", 5, 4, 8, "FacadeHotel", col, "PlasterSand", awning="AwningRed", pilasters=True, accent="PlasterSand")
    building("Bld_Modern", 6, 4, 7, "FacadeModern", col, "PlasterWhite", loggias=(2, 3), sign="SignGreen", accent="Concrete")
    building("Bld_House3", 4, 3, 3, "FacadeHouse", col, "PlasterSand", shop=False, roof="hip", pilasters=True)
    building("Bld_Shop", 5, 3, 2, "FacadeModern", col, "PlasterWhite", awning="AwningRed")
    building("Bld_Mall", 13, 8, 4, "FacadeOffice", col, "ConcreteDark", fh=4.0, accent="PlasterWhite", sign="SignWarm")


def landmarks(col):
    """Railway station with a clock tower, and a filling station. Both face -Y."""
    building("Bld_Station", 13, 4, 3, "FacadeHotel", col, "PlasterSand", fh=4.0, pilasters=True, accent="PlasterSand", sign="SignBlue")
    bm = bmesh.new()
    SAND, WHITE, TILE_, CLOCK, METAL = range(5)
    add_box(bm, (0, 0, 9), (5.2, 5.2, 18), SAND)
    for z in (12.3, 17.9):
        add_box(bm, (0, 0, z), (5.8, 5.8, 0.4), WHITE)
    loft(bm, [[(sx * r, sy * r, z) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))] for r, z in ((2.9, 18.1), (0.15, 22.5))], TILE_)
    for turn in range(4):
        rot = Matrix.Rotation(math.pi / 2 * turn, 4, "Z")
        add_cyl(bm, rot @ Vector((0, -2.62, 15)), 1.7, 0.12, "Y", 28, WHITE, rot=rot)
        add_cyl(bm, rot @ Vector((0, -2.70, 15)), 1.45, 0.06, "Y", 28, CLOCK, rot=rot)
        add_box(bm, rot @ Vector((0, -2.76, 15.45)), (0.12, 0.05, 1.0), METAL, 0, rot)
        add_box(bm, rot @ Vector((0.35, -2.76, 15)), (0.75, 0.05, 0.10), METAL, 0, rot)
    new_object("ClockTower", bm, ["PlasterSand", "PlasterWhite", "RoofTile", "SignWarm", "Metal"], col)
    FOOTPRINTS["ClockTower"] = [5.2, 5.2, 18]

    bm = bmesh.new()
    WHITE, GREEN, METAL, GLOW, GLASS, GREY = range(6)
    for x in (-7.5, 7.5):
        for y in (-13, -3):
            add_box(bm, (x, y, 2.5), (0.45, 0.45, 5.0), WHITE)
    add_box(bm, (0, -8, 5.35), (21, 15, 0.75), WHITE, 0.05)
    for s in (-1, 1):
        add_box(bm, (0, -8 + s * 7.55, 5.35), (21.2, 0.12, 0.5), GREEN)
        add_box(bm, (s * 10.55, -8, 5.35), (0.12, 15.2, 0.5), GREEN)
    for x in (-5, 0, 5):
        for y in (-11, -5):
            add_box(bm, (x, y, 4.96), (1.3, 0.5, 0.05), GLOW)
    for x in (-4.2, 4.2):
        for y in (-11, -5):
            add_box(bm, (x, y, 0.11), (1.2, 3.4, 0.22), GREY, 0.03)
            add_box(bm, (x, y, 1.15), (0.62, 1.0, 1.9), WHITE, 0.05)
            add_box(bm, (x, y, 1.62), (0.66, 0.62, 0.42), GLASS)
            add_box(bm, (x, y, 2.18), (0.66, 1.04, 0.18), GREEN, 0.02)
            for s in (-1, 1):
                add_cyl(bm, (x + s * 0.34, y + 0.3, 1.15), 0.035, 0.55, "Z", 8, METAL)
    add_box(bm, (0, 7, 1.9), (18, 7, 3.8), WHITE)
    add_box(bm, (0, 3.45, 1.55), (14, 0.1, 2.5), GLASS)
    add_box(bm, (0, 3.35, 3.35), (18.2, 0.14, 0.7), GREEN)
    add_box(bm, (0, 7, 3.95), (18.4, 7.4, 0.2), GREY)
    add_box(bm, (-17, -20, 3.4), (0.3, 0.3, 6.8), METAL)
    add_box(bm, (-17, -20, 5.6), (2.6, 0.35, 2.9), GREEN, 0.05)
    add_box(bm, (-17, -20, 5.6), (2.1, 0.40, 2.3), GLOW)
    new_object("FuelStation", bm, ["PlasterWhite", "SignGreen", "Metal", "LampGlow", "Glass", "Concrete"], col)


# ================================================================ trees and street furniture
def tree(name, seed, trunk_h, crown, cards, size, col, leaves):
    """Trunk with boughs plus crossed leaf cards. Normals point out of the crown, so it shades like a volume."""
    rnd = random.Random(seed)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()
    rx, rz = crown
    center = Vector((0, 0, trunk_h + rz * 0.80))
    add_cyl(bm, (0, 0, trunk_h * 0.5), 0.17, trunk_h + 0.02, "Z", 9, 0, 0.115)
    for k in range(4):
        a = k * 1.7 + seed
        tip = center + Vector((math.cos(a) * rx * 0.55, math.sin(a) * rx * 0.55, rnd.uniform(-0.2, 0.5) * rz))
        base = Vector((0, 0, trunk_h * 0.94))
        axis = tip - base
        add_cyl(bm, base + axis / 2, 0.085, axis.length, "Z", 6, 0, 0.025, axis.to_track_quat("Z", "Y").to_matrix().to_4x4())
    bark_verts = len(bm.verts)
    for k in range(cards):
        t = (k + 0.5) / cards
        h, a = 1 - 2 * t, k * 2.39996
        r = math.sqrt(max(0.0, 1 - h * h))
        shell = rnd.uniform(0.45, 0.86)
        out = Vector((math.cos(a) * r, math.sin(a) * r, h))
        p = center + Vector((out.x * rx, out.y * rx, out.z * rz)) * shell
        facing = (out + Vector((rnd.uniform(-0.8, 0.8), rnd.uniform(-0.8, 0.8), rnd.uniform(-0.5, 0.8)))).normalized()
        m = facing.to_track_quat("Z", "Y").to_matrix() @ Matrix.Rotation(rnd.uniform(0, 6.28), 3, "Z")
        s = size * rnd.uniform(0.8, 1.15)
        f = bm.faces.new([bm.verts.new(p + m @ Vector((x * s / 2, y * s / 2, 0))) for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
        f.material_index = 1
        for loop, c in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
            loop[uv].uv = c
    obj = new_object(name, bm, ["Bark", leaves], col, 60, recalc=False, keep_uv=(1,))
    normals = []
    for v in obj.data.vertices:
        if v.index < bark_verts:
            normals.append(Vector((v.co.x, v.co.y, 0)).normalized() if v.co.xy.length > 1e-4 else Vector((0, 0, 1)))
        else:
            n = v.co - center
            normals.append(Vector((n.x / rx, n.y / rx, n.z / rz + 0.25)).normalized())
    obj.data.normals_split_custom_set_from_vertices(normals)


def driveway(col):
    """Ramp over the kerb; lies on a road edge at y = 0 and leads towards +Y."""
    bm = bmesh.new()
    w = 6.0
    rows = [(-0.02, 0.004), (0.75, 0.135), (4.0, 0.135)]
    pts = [[bm.verts.new((s * w, y, z)) for s in (-1, 1)] for y, z in rows]
    for k, m in ((0, 1), (1, 0)):
        bm.faces.new((pts[k][0], pts[k][1], pts[k + 1][1], pts[k + 1][0])).material_index = m
    for s, i in ((-1, 0), (1, 1)):
        low = bm.verts.new((s * w, 0.75, 0.0))
        tri = (pts[0][i], low, pts[1][i]) if s > 0 else (pts[0][i], pts[1][i], low)
        bm.faces.new(tri).material_index = 1
    new_object("Driveway", bm, ["ConcreteDark", "Curb"], col, 20, recalc=False)


def street_lamp(col):
    bm = bmesh.new()  # the arm points to +Y, towards the road once placed
    add_cyl(bm, (0, 0, 0.35), 0.13, 0.7, "Z", 12, 0, 0.10)
    add_cyl(bm, (0, 0, 4.0), 0.075, 8.0, "Z", 10, 0, 0.05)
    for k in range(5):
        a0, a1 = math.radians(18 * k), math.radians(18 * (k + 1))
        p0, p1 = (Vector((0, 1.5 * math.sin(a), 7.95 + 0.6 * math.sin(a) * 0.9 - 0.0)) for a in (a0, a1))
        add_cyl(bm, (p0 + p1) / 2, 0.035, (p1 - p0).length + 0.02, "Z", 8, 0, None, (p1 - p0).to_track_quat("Z", "Y").to_matrix().to_4x4())
    # rounded "cobra" head with a domed glass lens underneath
    head = [(1.38, 0.036, 0.036, 8.485), (1.50, 0.075, 0.050, 8.495), (1.72, 0.145, 0.074, 8.510), (1.98, 0.170, 0.082, 8.512),
            (2.22, 0.140, 0.068, 8.505), (2.38, 0.075, 0.040, 8.495), (2.43, 0.020, 0.012, 8.490)]
    loft(bm, [[(rx * math.cos(a), y, z + rz * math.sin(a)) for a in (2 * math.pi * k / 16 for k in range(16))] for y, rx, rz, z in head])
    made = bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=8, radius=1.0,
                                     matrix=Matrix.Translation((0, 1.99, 8.452)) @ Matrix.Diagonal((0.130, 0.250, 0.075, 1.0)))
    for f in {f for v in made["verts"] for f in v.link_faces}:
        f.material_index = 1
    new_object("Lamp", bm, ["Metal", "LampGlow"], col)


def props(col):
    driveway(col)
    tree("Tree_A", 1, 2.5, (1.9, 1.9), 64, 1.75, col, "Leaves")
    tree("Tree_B", 6, 2.9, (2.3, 2.2), 78, 1.85, col, "LeavesWarm")
    tree("Tree_Poplar", 9, 2.2, (1.05, 4.2), 78, 1.45, col, "Leaves")
    tree("Bush", 4, 0.1, (0.8, 0.55), 20, 0.95, col, "Leaves")

    street_lamp(col)

    # vehicle signal: lenses face -Y; slots 1..3 are red, amber, green, 4..5 the walkers' red and green (facing +X)
    bm = bmesh.new()
    add_cyl(bm, (0, 0, 0.3), 0.12, 0.6, "Z", 12, 0, 0.09)
    add_cyl(bm, (0, 0, 2.75), 0.07, 5.5, "Z", 10, 0)
    add_cyl(bm, (-2.4, 0, 5.4), 0.05, 4.8, "X", 8, 0)
    for x, z in ((0.0, 3.3), (-4.4, 5.35)):
        add_box(bm, (x, -0.16, z), (0.38, 0.22, 1.10), 0, 0.04)
        add_box(bm, (x, -0.045, z), (0.62, 0.02, 1.34), 0, 0.008)
        for k in range(3):
            c = Vector((x, -0.275, z + 0.34 - 0.34 * k))
            add_cyl(bm, c, 0.125, 0.03, "Y", 20, 1 + k)
            add_box(bm, c + Vector((0, -0.09, 0.135)), (0.29, 0.20, 0.018), 0)
    add_box(bm, (0.16, 0.0, 2.45), (0.20, 0.28, 0.62), 0, 0.03)
    for k in range(2):
        add_cyl(bm, (0.265, 0, 2.59 - 0.28 * k), 0.10, 0.02, "X", 18, 4 + k)
    new_object("TrafficLight", bm, ["Metal", "LightRed", "LightAmber", "LightGreen", "LightRed", "LightGreen"], col, 35)
    # the importer merges equal materials, so the walkers' lenses get their own names
    ped = bpy.data.objects["TrafficLight"].data
    for slot, src in ((4, "LightRed"), (5, "LightGreen")):
        key = "Walk" + src[5:]
        H["MATERIALS"][key] = dict(H["MATERIALS"][src])
        ped.materials[slot] = H["material"](key)

    bm = bmesh.new()
    for s in (-0.75, 0.75):
        add_box(bm, (s, 0, 0.22), (0.06, 0.46, 0.44), 0, 0.01, segments=1)
    for k in range(4):
        add_box(bm, (0, -0.17 + 0.115 * k, 0.46), (1.9, 0.095, 0.035), 1, 0.008, segments=1)
    for k in range(3):
        add_box(bm, (0, 0.25 + 0.02 * k, 0.62 + 0.125 * k), (1.9, 0.03, 0.10), 1, 0.008, segments=1)
    new_object("Bench", bm, ["Metal", "Wood"], col)
    bm = bmesh.new()
    add_cyl(bm, (0, 0, 0.45), 0.24, 0.9, "Z", 14, 0, 0.27)
    add_cyl(bm, (0, 0, 0.92), 0.28, 0.06, "Z", 14, 1)
    new_object("Bin", bm, ["Metal", "MetalLight"], col)

    bm = bmesh.new()  # taxi rank: shelter open towards -Y
    for x in (-1.9, 1.9):
        for y in (-0.6, 0.6):
            add_cyl(bm, (x, y, 1.25), 0.04, 2.5, "Z", 10, 0)
    add_box(bm, (0, 0, 2.55), (4.3, 1.8, 0.10), 0, 0.03)
    add_box(bm, (0, 0.62, 1.30), (3.7, 0.02, 1.9), 2)
    for s in (-1, 1):
        add_box(bm, (s * 1.9, 0.0, 1.30), (0.02, 1.1, 1.9), 2)
    add_box(bm, (0, 0.35, 0.45), (2.8, 0.4, 0.06), 3, 0.015)
    for s in (-1, 1):
        add_box(bm, (s * 1.1, 0.35, 0.22), (0.06, 0.34, 0.42), 0)
    add_cyl(bm, (2.75, -0.4, 1.5), 0.045, 3.0, "Z", 10, 0)
    add_box(bm, (2.75, -0.4, 2.78), (0.80, 0.09, 0.80), 1, 0.03)
    for i in range(4):
        for j in range(2):
            if (i + j) % 2 == 0:
                add_box(bm, (2.75 - 0.27 + 0.18 * i, -0.4, 2.50 + 0.12 * j), (0.18, 0.11, 0.12), 0)
    new_object("TaxiStop", bm, ["Metal", "TaxiYellow", "GlassRail", "Wood"], col)

    bm = bmesh.new()
    add_cyl(bm, (0, 0, 0.22), 3.2, 0.44, "Z", 36, 0)
    add_cyl(bm, (0, 0, 0.45), 2.85, 0.03, "Z", 36, 1)
    add_cyl(bm, (0, 0, 0.9), 0.35, 1.4, "Z", 16, 0, 0.25)
    add_cyl(bm, (0, 0, 1.6), 0.25, 0.18, "Z", 24, 0, 1.15)
    new_object("Fountain", bm, ["Concrete", "Glass"], col)


# ================================================================ preview street
def build_preview():
    scene = H["get_scene"]("TaxiEmpire_Street")
    col = H["get_collection"]("StreetPreview", scene)

    def put(name, x, y, deg=0, z=0.0):
        o = bpy.data.objects.new("P_" + name, bpy.data.objects[name].data)
        o.matrix_world = Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(deg), 4, "Z")
        col.objects.link(o)

    put("Road_Cross", 0, 0)
    for s in (-1, 1):
        put("Road_Straight", 0, s * 40)
        put("Road_Straight", s * 40, 0, 90)
    for sx in (-1, 1):
        for sy in (-1, 1):
            put("Ground_Park" if (sx, sy) == (1, 1) else "Ground_Block", sx * 40, sy * 40)
    W = WALK_H
    for name, x, y, deg in (("Bld_Office", -22, 22, 0), ("Bld_Panel9", -20, 52, 90), ("Bld_Shop", -43, 18, 0),
                            ("Bld_Hotel", -22, -21, 0), ("Bld_Panel5", -19, -46, 90), ("Bld_Brick5", -46, -20, 0),
                            ("Bld_Modern", 24, -20, 0), ("Bld_Brick5", 20, -46, 90), ("Bld_House3", 48, -18, 0),
                            ("Bld_Tower", 60, 84, 0), ("Bld_Office", 30, 88, 0)):
        put(name, x, y, deg, W)
    for k in range(5):
        for x, y in ((8.7, 16 + 11 * k), (-8.7, -16 - 11 * k), (16 + 11 * k, 8.7), (-16 - 11 * k, -8.7), (8.7, -22 - 11 * k), (-8.7, 16 + 11 * k)):
            put(("Tree_B", "Tree_A")[k % 2], x, y, 70 * k, W)
    for k in range(3):
        for s in (-1, 1):
            put("Lamp", 7.0, s * (21 + 18 * k), 90, W)
            put("Lamp", -7.0, s * (21 + 18 * k), -90, W)
    for k in range(9):
        a = math.radians(40 * k + 20)
        put("Tree_Poplar" if k % 3 == 0 else "Tree_A", 40 + 15 * math.cos(a), 40 + 15 * math.sin(a), 50 * k, W)
    put("Fountain", 40, 40, 0, W)
    for x, y, deg in ((7.2, 9.6, 0), (-7.2, -9.6, 180), (9.6, -7.2, -90), (-9.6, 7.2, 90)):
        put("TrafficLight", x, y, deg, W)
    car = bpy.data.collections.get("KarvonS1")
    if car:
        holder = bpy.data.objects.new("P_Taxi", None)
        holder.instance_type, holder.instance_collection = "COLLECTION", car
        holder.location, holder.rotation_euler = (4.4, -17.5, 0), (0, 0, math.pi)
        col.objects.link(holder)
    for body, x, y, deg in (("Npc_Suv", -1.6, 24, 0), ("Npc_Hatch", -4.5, 14, 0), ("Npc_Van", 1.6, -13, 180)):
        for part in (body, body + "_Cabin"):
            put(part, x, y, deg)
    for person, x, y, deg in (("Man_", 9.6, -16, 200), ("Woman_", 10.4, -14.6, 160)):
        base = Matrix.Translation((x, y, W)) @ Matrix.Rotation(math.radians(deg), 4, "Z")
        for src in bpy.data.collections["People"].objects:
            if src.name.startswith(person):
                o = bpy.data.objects.new("P_" + src.name, src.data)
                o.matrix_world = base @ Matrix.Translation(src.location)
                col.objects.link(o)
    sun = bpy.data.lights.get("StreetSun") or bpy.data.lights.new("StreetSun", "SUN")
    sun.energy, sun.angle, sun.color = 4.2, 0.01, (1.0, 0.92, 0.80)
    so = bpy.data.objects.new("StreetSun", sun)
    so.rotation_euler = (math.radians(50), 0, math.radians(38))
    col.objects.link(so)
    cam = bpy.data.cameras.get("StreetCamera") or bpy.data.cameras.new("StreetCamera")
    cam.lens = 30
    co = bpy.data.objects.new("StreetCamera", cam)
    co.location = (1.2, -31.0, 3.4)
    co.rotation_euler = (Vector((1.0, 0, 5.2)) - co.location).to_track_quat("-Z", "Y").to_euler()
    col.objects.link(co)
    scene.camera = co
    scene.render.resolution_x, scene.render.resolution_y = 1600, 900
    return scene


def main():
    scene = H["get_scene"]("TaxiEmpire_CityKit")
    H["show_scene"](scene)
    col = H["get_collection"]("CityKit", scene)
    road_straight(col)
    road_junction("Road_Cross", "NSEW", True, col)
    road_junction("Road_T", "SEW", True, col)
    road_junction("Road_Corner", "SE", False, col)
    ground_blocks(col)
    buildings(col)
    landmarks(col)
    props(col)
    for o in col.objects:
        o.data.calc_loop_triangles()
        print(f"{o.name}:{len(o.data.loop_triangles)}", end=" ")
    with open(os.path.join(H["ROOT"], "TaxiEmpire3D", "Assets", "Art", "kit.json"), "w", encoding="utf-8") as f:
        json.dump({"buildings": [dict(name=k, width=v[0], depth=v[1], height=v[2]) for k, v in FOOTPRINTS.items()]}, f, indent=1)
    H["show_scene"](build_preview())


main()
