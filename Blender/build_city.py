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


def road_straight(col, length=60.0, name="Road_Straight"):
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

    grid_tile(name, xs, ys, cell, TILE, col)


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


STATION = {"__name__": "station_kit"}
_p = os.path.join(H["ROOT"], "Blender", "station_kit.py")
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), STATION)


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

    STATION["fuel_station"](H, col)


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


# ================================================================ walks, river, bridges
def alleys(col):
    """Walking streets where the traffic streets were taken out: paving, two long lawns."""
    mats = ["Paving", "Grass", "ConcreteDark", "Curb"]
    grid_tile("Alley", [-10, -7.2, -3.0, 3.0, 7.2, 10], [-30, -26, -3, 3, 26, 30],
              lambda x, y: (1 if 3.0 < abs(x) < 7.2 and 3 < abs(y) < 26 else 0, WALK_H), mats, col)
    grid_tile("Alley_Square", [-10, 10], [-10, 10], lambda x, y: (0, WALK_H), mats, col)


def railing(bm, a, b, z, mat, height=1.05, every=2.0):
    """Posts and three rails from a to b (x, y)."""
    a, b = Vector((*a, 0)), Vector((*b, 0))
    d = b - a
    turn = Matrix.Rotation(math.atan2(d.y, d.x), 4, "Z")
    n = max(1, round(d.length / every))
    for k in range(n + 1):
        add_box(bm, a + d * (k / n) + Vector((0, 0, z + height / 2)), (0.07, 0.07, height), mat)
    for h, t in ((height, 0.08), (height * 0.62, 0.04), (height * 0.28, 0.04)):
        add_box(bm, (a + b) / 2 + Vector((0, 0, z + h)), (d.length, t, t), mat, 0, turn)


def bridges(col):
    """Both lie under and beside an ordinary 60 m street; the road runs along Y, the water is 3.4 m below."""
    bm = bmesh.new()  # steel arches with hangers
    STEEL, CONC, DARK = range(3)
    add_box(bm, (0, 0, -0.42), (20.6, 60, 0.70), CONC)
    for k in range(-4, 5):
        add_box(bm, (0, k * 7, -0.95), (19.6, 0.4, 0.5), DARK)
    span, rise, n = 28.6, 9.5, 22
    curve = [Vector((0, -span + 2 * span * k / n, rise * (1 - (2 * k / n - 1) ** 2) - 0.2)) for k in range(n + 1)]
    for s in (-1, 1):
        x = Vector((s * 10.75, 0, 0))
        rows = []
        for k, p in enumerate(curve):
            t = (curve[min(k + 1, n)] - curve[max(k - 1, 0)]).normalized()
            up = Vector((1, 0, 0)).cross(t)
            rows.append([p + x + Vector((dx, 0, 0)) + up * dz for dx, dz in ((-0.32, -0.40), (0.32, -0.40), (0.32, 0.40), (-0.32, 0.40))])
        loft(bm, rows, STEEL)
        for k in range(2, n - 1, 2):
            p = curve[k] + x
            add_cyl(bm, (p.x, p.y, p.z / 2), 0.055, p.z, "Z", 8, STEEL)
        add_box(bm, x + Vector((0, 0, -0.35)), (0.75, 60, 0.95), STEEL, 0.03)
        railing(bm, (s * 10.15, -29.9), (s * 10.15, 29.9), 0.10, DARK)
    for k in (8, 10, 12, 14):
        add_box(bm, curve[k], (21.0, 0.45, 0.45), STEEL, 0.03)
    for s in (-1, 1):
        add_box(bm, (0, s * 29.3, -2.2), (22.4, 1.4, 4.0), CONC, 0.05)
    new_object("Bridge_Arch", bm, ["BridgeSteel", "Concrete", "Metal"], col, 30)

    bm = bmesh.new()  # stone: three vaults and a parapet
    STONE, TOP, METAL, GLOW = range(4)
    edge, pier, water, width = 30.0, 2.2, -4.0, 10.5
    clear = (2 * edge - 2 * pier) / 3
    for b in range(3):
        y0 = -edge + b * (clear + pier)
        arc = []
        for k in range(15):
            a = math.pi * k / 14
            arc.append((y0 + clear / 2 - math.cos(a) * clear / 2, -3.4 + 2.75 * math.sin(a)))
        for (ya, za), (yb, zb) in zip(arc, arc[1:]):
            q = [bm.verts.new(p) for p in ((-width, ya, za), (width, ya, za), (width, yb, zb), (-width, yb, zb))]
            bm.faces.new(list(reversed(q)))      # seen from below
            for s in (-1, 1):
                q = [bm.verts.new(p) for p in ((s * width, ya, za), (s * width, yb, zb), (s * width, yb, 0.1), (s * width, ya, 0.1))]
                bm.faces.new(q if s > 0 else list(reversed(q)))
    for b in (0, 1):
        y = -edge + (b + 1) * clear + (b + 0.5) * pier
        add_box(bm, (0, y, water / 2), (2 * width + 0.02, pier + 0.02, -water), STONE)
        for s in (-1, 1):
            add_cyl(bm, (s * width, y, water / 2 + 0.1), 1.25, -water + 0.2, "Z", 14, STONE, 1.05)
    for s in (-1, 1):
        add_box(bm, (s * 10.3, 0, 0.14), (0.7, 60, 0.12), TOP, 0.02)
        for k in range(10):
            add_box(bm, (s * 10.3, -27 + 6 * k, 0.60), (0.30, 5.3, 0.80), STONE, 0.03)
        add_box(bm, (s * 10.3, 0, 1.06), (0.5, 60, 0.14), TOP, 0.03)
        for k in range(11):
            y = -29.7 + 5.94 * k
            add_box(bm, (s * 10.3, y, 0.66), (0.62, 0.62, 1.15), STONE, 0.04)
            if k % 2 == 0:
                add_cyl(bm, (s * 10.3, y, 1.75), 0.05, 1.1, "Z", 8, METAL)
                made = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.22, matrix=Matrix.Translation((s * 10.3, y, 2.45)))
                for f in {f for v in made["verts"] for f in v.link_faces}:
                    f.material_index = GLOW
    new_object("Bridge_Stone", bm, ["Stone", "Concrete", "Metal", "LampGlow"], col, 30, recalc=False)

    for name, length in (("Quay_60", 60.0), ("Quay_20", 20.0)):   # the water is at -Y
        bm = bmesh.new()
        add_box(bm, (0, 0.35, -2.0), (length, 0.70, 4.2), 0)
        add_box(bm, (0, 0.30, 0.15), (length, 0.95, 0.14), 1, 0.02)
        for k in range(int(length / 10)):
            add_box(bm, (-length / 2 + 5 + 10 * k, -0.06, -2.0), (0.9, 0.35, 4.2), 0, 0.03)
        railing(bm, (-length / 2 + 0.05, 0.30), (length / 2 - 0.05, 0.30), 0.20, 2, 0.95)
        new_object(name, bm, ["Stone", "Concrete", "Metal"], col, 30)


# ================================================================ mountains and the camp
def camp(col):
    for name, canvas, w, d, h in (("Tent_Orange", "CanvasOrange", 2.6, 3.4, 1.9), ("Tent_Green", "CanvasGreen", 3.2, 4.4, 2.2)):
        bm = bmesh.new()  # a ridge tent: sagging slopes, a porch, an open door towards -Y
        rows = []
        for i in range(9):
            y = -d / 2 + d * i / 8
            ridge = h - 0.10 * math.sin(math.pi * i / 8)
            row = []
            for j in range(13):
                u = j / 6 - 1
                x = u * w / 2
                z = ridge * (1 - abs(u)) - 0.10 * math.sin(math.pi * abs(u)) * (1 - 0.4 * abs(math.cos(math.pi * i / 2)))
                row.append((x, y, max(0.02, z)))
            rows.append(row)
        outer = loft(bm, rows, 0, cap=False, closed=False)
        inner = loft(bm, [[(x * 0.985, y, z - 0.012) for x, y, z in row] for row in rows], 1, cap=False, closed=False)
        for f in {f for row in inner for v in row for f in v.link_faces}:
            f.normal_flip()
        back = [bm.verts.new(p) for p in rows[-1]]
        bm.faces.new(back).material_index = 0
        inside = [bm.verts.new((x * 0.97, y - 0.05, z)) for x, y, z in rows[-1]]
        bm.faces.new(list(reversed(inside))).material_index = 1
        for s in (-1, 1):  # door flaps, tied open
            flap = [bm.verts.new(p) for p in ((0, -d / 2 + 0.01, h - 0.02), (s * w / 2, -d / 2, 0.02), (s * w * 0.27, -d / 2 - 0.05, 0.02), (s * w * 0.13, -d / 2 - 0.10, h * 0.45))]
            bm.faces.new(flap).material_index = 0
            twin = [bm.verts.new(v.co + Vector((0, 0.01, 0))) for v in flap]
            bm.faces.new(list(reversed(twin))).material_index = 1
        for y in (-d / 2, d / 2):
            add_cyl(bm, (0, y, h / 2), 0.025, h + 0.1, "Z", 8, 2)
            for s in (-1, 1):  # guy ropes and pegs
                a, b = Vector((0, y, h)), Vector((s * w * 0.55, y * 1.5, 0.0))
                add_cyl(bm, (a + b) / 2, 0.008, (b - a).length, "Z", 5, 3, None, (b - a).to_track_quat("Z", "Y").to_matrix().to_4x4())
        add_box(bm, (0, 0, 0.02), (w * 0.96, d * 0.98, 0.03), 1)
        add_box(bm, (-w * 0.22, 0.3, 0.09), (w * 0.28, d * 0.6, 0.12), 4, 0.05)
        new_object(name, bm, [canvas, "CanvasDark", "Metal", "Felt", "CanvasBlue"], col, 40, recalc=False)

    bm = bmesh.new()  # dome tent
    rings = []
    for k in range(9):
        a = math.radians(90 * k / 8)
        rings.append([(1.55 * math.cos(t) * max(0.02, math.cos(a) ** 0.8), 1.35 * math.sin(t) * max(0.02, math.cos(a) ** 0.8), 0.02 + 1.45 * math.sin(a)) for t in (2 * math.pi * i / 24 for i in range(24))])
    rows = loft(bm, rings, 0, cap=False)
    for f in bm.faces:
        c = f.calc_center_median()
        if c.y < -0.4 and abs(c.x) < 0.42 and c.z < 1.0:
            f.material_index = 1
    for q in (0.6, -0.6):
        pole = [Vector((1.58 * math.cos(math.pi * i / 16) * math.cos(q), 1.38 * math.cos(math.pi * i / 16) * math.sin(q), 0.02 + 1.49 * math.sin(math.pi * i / 16))) for i in range(17)]
        for a, b in zip(pole, pole[1:]):
            add_cyl(bm, (a + b) / 2, 0.014, (b - a).length, "Z", 6, 2, None, (b - a).to_track_quat("Z", "Y").to_matrix().to_4x4())
    new_object("Tent_Dome", bm, ["CanvasBlue", "CanvasDark", "MetalLight"], col, 50)

    bm = bmesh.new()  # yurt
    circle = lambda r, z, n=28: [(r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n), z) for i in range(n)]
    loft(bm, [circle(2.70, 0.0), circle(2.72, 1.55)], 0, cap=False)
    loft(bm, [circle(2.84, 1.52), circle(2.35, 1.95), circle(1.65, 2.38), circle(0.95, 2.68), circle(0.55, 2.78)], 0, cap=False)
    loft(bm, [circle(0.60, 2.74), circle(0.62, 2.92), circle(0.35, 3.02)], 2)
    for z in (0.35, 1.40):
        loft(bm, [circle(2.74, z), circle(2.75, z + 0.16)], 1, cap=False)
    for k in range(14):
        a = 2 * math.pi * k / 14
        add_box(bm, (2.62 * math.cos(a), 2.62 * math.sin(a), 1.72), (0.10, 0.34, 0.20), 1, 0, Matrix.Rotation(a, 4, "Z"))
    add_box(bm, (0, -2.68, 0.85), (1.15, 0.16, 1.70), 2, 0.03)
    for s in (-1, 1):
        add_box(bm, (s * 0.25, -2.78, 0.82), (0.46, 0.05, 1.50), 1, 0.02)
    new_object("Yurt", bm, ["Felt", "FeltRed", "Wood"], col, 40)

    rnd = random.Random(5)
    bm = bmesh.new()  # camp fire with a pot over it
    for k in range(11):
        a = 2 * math.pi * k / 11
        add_box(bm, (0.62 * math.cos(a), 0.62 * math.sin(a), 0.09), (0.26, 0.20, 0.20), 0, 0.06, Matrix.Rotation(a + rnd.random(), 4, "Z"))
    for k in range(5):
        a = 2 * math.pi * k / 5
        r = Matrix.Rotation(a, 4, "Z") @ Matrix.Rotation(math.radians(62), 4, "Y")
        add_cyl(bm, (0.19 * math.cos(a), 0.19 * math.sin(a), 0.18), 0.05, 0.62, "Z", 8, 1, None, r)
    for k in range(6):
        a = 2 * math.pi * k / 6
        add_cyl(bm, (0.11 * math.cos(a), 0.11 * math.sin(a), 0.34 + 0.05 * (k % 3)), 0.085, 0.42 + 0.12 * (k % 2), "Z", 7, 2, 0.004)
    for k in range(3):
        a = 2 * math.pi * k / 3 + 0.4
        p, q = Vector((0.85 * math.cos(a), 0.85 * math.sin(a), 0)), Vector((0, 0, 1.55))
        add_cyl(bm, (p + q) / 2, 0.022, (q - p).length, "Z", 7, 3, None, (q - p).to_track_quat("Z", "Y").to_matrix().to_4x4())
    add_cyl(bm, (0, 0, 1.20), 0.008, 0.6, "Z", 5, 3)
    add_cyl(bm, (0, 0, 0.86), 0.15, 0.20, "Z", 16, 3, 0.18)
    new_object("Campfire", bm, ["Rock", "Bark", "Fire", "Metal"], col, 35)

    bm = bmesh.new()  # half a log to sit on
    add_cyl(bm, (0, 0, 0.27), 0.24, 1.9, "X", 14, 0)
    for s in (-1, 1):
        add_cyl(bm, (s * 0.955, 0, 0.27), 0.215, 0.02, "X", 14, 1)
        add_box(bm, (s * 0.6, 0, 0.06), (0.16, 0.5, 0.12), 0, 0.02)
    new_object("LogSeat", bm, ["Bark", "Wood"], col, 40)

    bm = bmesh.new()  # the board at the entrance
    for x in (-1.3, 1.3):
        add_cyl(bm, (x, 0, 1.3), 0.09, 2.6, "Z", 10, 0)
    add_box(bm, (0, 0, 2.05), (3.1, 0.10, 0.95), 1, 0.03)
    add_box(bm, (0, -0.055, 2.05), (2.9, 0.02, 0.78), 2)
    tri = [bm.verts.new(p) for p in ((-0.50, -0.07, 1.74), (0.50, -0.07, 1.74), (0, -0.07, 2.36))]
    bm.faces.new(tri).material_index = 3
    tri = [bm.verts.new(p) for p in ((-0.14, -0.075, 1.74), (0.14, -0.075, 1.74), (0, -0.075, 2.06))]
    bm.faces.new(tri).material_index = 2
    new_object("CampSign", bm, ["Bark", "Wood", "CanvasGreen", "Felt"], col, 30, recalc=False)

    for name, seed, height, layers in (("Tree_Pine", 3, 9.5, 7), ("Tree_PineSmall", 8, 5.2, 5)):
        rnd = random.Random(seed)
        bm = bmesh.new()  # drooping tiers with a ragged hem
        add_cyl(bm, (0, 0, height * 0.42), height * 0.022, height * 0.84, "Z", 8, 0, height * 0.006)
        for k in range(layers):
            t = k / layers
            z, r = height * (0.16 + 0.72 * t), height * 0.21 * (1 - t) ** 0.85 + 0.12
            n, tip = 18, bm.verts.new((0, 0, z + height * 0.20))
            hem, mid = [], []
            for i in range(n):
                a = 2 * math.pi * i / n + k
                q = r * (1.0 if i % 2 else 0.70) * rnd.uniform(0.86, 1.10)
                hem.append(bm.verts.new((q * math.cos(a), q * math.sin(a), z - (0.10 if i % 2 else 0.0) * height * 0.35 * (1 - t))))
                mid.append(bm.verts.new((q * 0.52 * math.cos(a), q * 0.52 * math.sin(a), z + height * 0.075)))
            core = bm.verts.new((0, 0, z + height * 0.05))
            for i in range(n):
                j = (i + 1) % n
                bm.faces.new((hem[i], hem[j], mid[j], mid[i])).material_index = 1 + (k + i // 3) % 2
                bm.faces.new((mid[i], mid[j], tip)).material_index = 1 + (k + i // 3) % 2
                bm.faces.new((hem[j], hem[i], core)).material_index = 1
        new_object(name, bm, ["Bark", "Pine", "PineLight"], col, 60, recalc=False)

    for k, (sx, sy, sz) in enumerate(((1.0, 0.8, 0.7), (1.6, 1.1, 1.3))):
        rnd = random.Random(20 + k)
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1.0)
        dents = [(Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-0.6, 1))).normalized(), rnd.uniform(0.55, 0.92)) for _ in range(16)]
        for v in bm.verts:   # flat faces, as if chipped
            for n, d in dents:
                over = v.co.dot(n) - d
                if over > 0:
                    v.co -= n * over
            v.co = Vector((v.co.x * sx, v.co.y * sy, v.co.z * sz))
        new_object("Rock_" + "AB"[k], bm, ["Rock"], col, 28)

    bm = bmesh.new()  # crash barrier, 4 m along Y, the road at -X
    for y in (-1, 1):
        add_box(bm, (0.10, y, 0.36), (0.10, 0.12, 0.80), 0)
    prof = [(0.0, 0.42), (-0.06, 0.48), (-0.06, 0.53), (0.0, 0.58), (-0.06, 0.63), (-0.06, 0.68), (0.0, 0.74), (0.03, 0.74), (0.03, 0.42)]
    loft(bm, [[(x, y, z) for x, z in prof] for y in (-2.02, 2.02)], 1)
    new_object("Guardrail", bm, ["Metal", "MetalLight"], col, 30)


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
    road_straight(col, 20.0, "Road_Through")
    road_junction("Road_Cross", "NSEW", True, col)
    road_junction("Road_T", "SEW", True, col)
    road_junction("Road_Corner", "SE", False, col)
    ground_blocks(col)
    buildings(col)
    landmarks(col)
    props(col)
    alleys(col)
    bridges(col)
    camp(col)
    extras = {"__name__": "extras"}
    path = os.path.join(H["ROOT"], "Blender", "city_extras.py")
    exec(compile(open(path, encoding="utf-8").read(), path, "exec"), extras)
    extras["STATION"] = STATION
    extras["build"](H, col)
    for o in col.objects:
        o.data.calc_loop_triangles()
        print(f"{o.name}:{len(o.data.loop_triangles)}", end=" ")
    with open(os.path.join(H["ROOT"], "TaxiEmpire3D", "Assets", "Art", "kit.json"), "w", encoding="utf-8") as f:
        json.dump({"buildings": [dict(name=k, width=v[0], depth=v[1], height=v[2]) for k, v in FOOTPRINTS.items()]}, f, indent=1)
    H["show_scene"](build_preview())
    if bpy.app.background:
        H["show_scene"](scene)
        with bpy.context.temp_override(scene=scene, view_layer=scene.view_layers[0]):
            path = os.path.join(H["ROOT"], "TaxiEmpire3D", "Assets", "Art", "Environment", "CityKit.fbx")
            bpy.ops.export_scene.fbx(filepath=path, collection=col.name, object_types={"MESH"}, apply_unit_scale=True,
                                     apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
                                     mesh_smooth_type="EDGE", use_triangles=True, bake_anim=False, path_mode="STRIP")
            print("CityKit.fbx", os.path.getsize(path) // 1024, "KB")


main()
