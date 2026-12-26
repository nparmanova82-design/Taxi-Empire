"""Version 0.12 of the kit: the filling station (pumps with hoses, price board, a shop one can look into) and the face and
the line displays of the city bus. Executed by build_city.py, which passes its helpers in (H). Everything faces -Y."""
import math
import random

import bmesh
import bpy
from mathutils import Matrix, Vector


def quad(bm, m, corners, uv, tile=(1.0, 1.0)):
    """A sign: four corners from the lower left one anticlockwise as the reader sees them, uv = (x0, y0, x1, y1) in pixels
    of a 1024 wide atlas counted from its top left corner; `tile` is the size of the atlas in units of 1024."""
    layer = bm.loops.layers.uv.verify()
    f = bm.faces.new([bm.verts.new(c) for c in corners])
    f.material_index = m
    x0, y0, x1, y1 = uv
    for loop, (u, v) in zip(f.loops, ((x0, y1), (x1, y1), (x1, y0), (x0, y0))):
        loop[layer].uv = (u / (1024 * tile[0]), 1 - v / (1024 * tile[1]))
    return f


def facing(at, w, h, turn=0.0, tilt=0.0):
    """Corners of a w x h sign whose middle is `at`; it looks to -Y, turned about Z by `turn` degrees."""
    r = Matrix.Rotation(math.radians(turn), 4, "Z") @ Matrix.Rotation(math.radians(tilt), 4, "X")
    return [Vector(at) + r @ Vector(p) for p in ((-w / 2, 0, -h / 2), (w / 2, 0, -h / 2), (w / 2, 0, h / 2), (-w / 2, 0, h / 2))]


def tube(bm, points, radius, m, sides=6):
    points = [Vector(p) for p in points]
    rows = []
    for i, p in enumerate(points):
        d = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
        a = d.orthogonal().normalized()
        b = d.cross(a)
        rows.append([bm.verts.new(p + (a * math.cos(t) + b * math.sin(t)) * radius) for t in (2 * math.pi * k / sides for k in range(sides))])
        if i:   # keep the seam straight
            best = min(range(sides), key=lambda k: (rows[-1][k].co - rows[-2][0].co).length)
            rows[-1] = rows[-1][best:] + rows[-1][:best]
    for u, v in zip(rows, rows[1:]):
        for k in range(sides):
            bm.faces.new((u[k], u[(k + 1) % sides], v[(k + 1) % sides], v[k])).material_index = m
    for end in (rows[0], rows[-1]):
        bm.faces.new(end).material_index = m


# ================================================================ the filling station
MATS = ["HullWhite", "StationGreen", "MetalLight", "LampGlow", "ShopGlass", "Concrete", "CarTrim", "ShopRed", "HullBlue", "TaxiYellow",
        "ShopTiles", "Wood", "FuelSigns", "NeonBlue", "HullDark", "ShopWall"]
WHITE, GREEN, METAL, GLOW, GLASS, GREY, BLACK, RED, BLUE, YELLOW, FLOOR, WOOD, SIGN, NEON, DARK, WALL = range(len(MATS))


def pump(add_box, add_cyl, bm, x, y, number):
    """One dispenser on its island: cars stop on both sides of it (+X and -X)."""
    add_box(bm, (x, y, 0.09), (1.15, 3.4, 0.18), GREY, 0.05)
    add_box(bm, (x, y, 0.185), (1.0, 3.2, 0.012), YELLOW)
    add_box(bm, (x, y, 0.187), (0.9, 3.06, 0.014), GREY)
    for s in (-1, 1):                                       # steel hoops keep cars off
        tube(bm, [(x - 0.42, y + s * 1.48, 0.15), (x - 0.42, y + s * 1.48, 0.62), (x - 0.36, y + s * 1.48, 0.74), (x + 0.36, y + s * 1.48, 0.74),
                  (x + 0.42, y + s * 1.48, 0.62), (x + 0.42, y + s * 1.48, 0.15)], 0.038, YELLOW, 8)
        for sx in (-1, 1):
            add_cyl(bm, (x + sx * 0.42, y + s * 1.48, 0.42), 0.040, 0.10, "Z", 8, BLACK)
    add_box(bm, (x, y, 0.25), (0.52, 1.36, 0.14), BLACK, 0.01)
    add_box(bm, (x, y, 0.74), (0.50, 1.32, 0.86), WHITE, 0.035)               # the hydraulics behind steel doors
    for s in (-1, 1):
        add_box(bm, (x + s * 0.252, y, 0.60), (0.012, 1.18, 0.50), METAL, 0.004)
        add_box(bm, (x + s * 0.258, y, 0.60), (0.012, 0.012, 0.50), BLACK)
        for k in range(5):
            add_box(bm, (x + s * 0.259, y + 0.38, 0.45 + 0.035 * k), (0.008, 0.26, 0.012), BLACK)
        add_box(bm, (x + s * 0.258, y - 0.08, 0.66), (0.014, 0.035, 0.05), BLACK)
    for s in (-1, 1):                                       # two posts carry the head
        add_box(bm, (x, y + s * 0.60, 1.62), (0.30, 0.13, 0.98), GREEN, 0.03)
    add_box(bm, (x, y, 1.30), (0.26, 1.08, 0.30), BLACK, 0.01)               # the panel with the nozzles
    add_box(bm, (x, y, 1.72), (0.40, 1.08, 0.50), WHITE, 0.04)               # the head with the counters
    add_box(bm, (x, y, 2.14), (0.42, 1.36, 0.14), GREEN, 0.03)
    add_box(bm, (x, y, 2.035), (0.34, 1.10, 0.06), GLOW)
    add_box(bm, (x, y, 2.40), (0.10, 0.44, 0.40), GREEN, 0.03)
    for s in (-1, 1):
        turn = 90 if s > 0 else -90
        quad(bm, SIGN, facing((x + s * 0.207, y - s * 0.10, 1.74), 0.72, 0.38, turn), (512, 0, 1024, 256))
        add_box(bm, (x + s * 0.202, y + s * 0.41, 1.78), (0.012, 0.16, 0.20), BLACK, 0.004)      # keypad and card slot
        for i in range(3):
            for j in range(4):
                add_box(bm, (x + s * 0.210, y + s * (0.41 + 0.04 * (i - 1)), 1.72 + 0.038 * j), (0.008, 0.026, 0.024), METAL)
        quad(bm, SIGN, facing((x + s * 0.056, y, 2.40), 0.34, 0.34, turn), ((number - 1) * 128, 896, number * 128, 1024))
        for k, colour in enumerate((GREEN, BLUE, BLACK)):
            ny = y + s * (k - 1) * 0.33
            px = x + s * 0.13
            add_box(bm, (px + s * 0.006, ny, 1.30), (0.02, 0.17, 0.27), METAL, 0.006)              # the holster
            add_box(bm, (px + s * 0.060, ny, 1.34), (0.085, 0.065, 0.15), colour, 0.02, Matrix.Rotation(s * 0.35, 4, "Y"))   # grip cover
            add_box(bm, (px + s * 0.105, ny, 1.25), (0.030, 0.045, 0.15), BLACK, 0.012, Matrix.Rotation(s * 0.25, 4, "Y"))
            tube(bm, [(px + s * 0.045, ny, 1.40), (px + s * 0.03, ny, 1.455), (px + s * 0.005, ny, 1.47)], 0.013, METAL)
            tube(bm, [(px + s * 0.125, ny, 1.31), (px + s * 0.150, ny, 1.25), (px + s * 0.128, ny, 1.185)], 0.007, METAL, 5)   # the trigger guard
            # the hose hangs from the nozzle almost to the ground and climbs to the post
            end = (x + s * 0.17, y + s * 0.60 * (1 if k else -1), 1.96)
            path = []
            a, b = Vector((px + s * 0.10, ny, 1.17)), Vector(end)
            for i in range(13):
                t = i / 12
                p = a.lerp(b, t)
                p.z = a.z * (1 - t) ** 2 + 2 * (-0.62) * t * (1 - t) + b.z * t * t
                p.x += s * (0.20 + 0.05 * k) * math.sin(math.pi * t) ** 0.8
                path.append(p)
            tube(bm, path, 0.017, BLACK)
    add_box(bm, (x + 0.02, y + 1.15, 0.52), (0.30, 0.30, 0.66), RED, 0.03)   # sand and an extinguisher
    add_cyl(bm, (x + 0.02, y - 1.13, 0.46), 0.075, 0.52, "Z", 12, RED)
    add_cyl(bm, (x + 0.02, y - 1.13, 0.76), 0.03, 0.10, "Z", 8, BLACK)
    add_box(bm, (x, y + 1.15, 0.87), (0.33, 0.33, 0.04), WHITE, 0.01)


def goods(add_box, bm, rnd, x0, x1, y, z, deep, high):
    """A row of packets, boxes and tins on a shelf."""
    x = x0
    while x < x1 - 0.06:
        w, h = rnd.uniform(0.07, 0.17), high * rnd.uniform(0.55, 0.95)
        m = rnd.choice((RED, BLUE, YELLOW, GREEN, WHITE, WOOD, RED, YELLOW))
        for _ in range(rnd.randint(1, 3)):
            if x + w > x1:
                return
            add_box(bm, (x + w / 2, y, z + h / 2), (w * 0.94, deep, h), m)
            add_box(bm, (x + w / 2, y - math.copysign(deep / 2, 1) * 1.0, z + h * 0.6), (w * 0.70, deep * 0.08, h * 0.28), WHITE if m != WHITE else RED)
            x += w
        x += rnd.uniform(0.0, 0.03)


def fuel_station(H, col):
    add_box, add_cyl = H["add_box"], H["add_cyl"]
    rnd = random.Random(7)
    bm = bmesh.new()
    # ---- the canopy
    for x in (-7.5, 7.5):
        for y in (-13, -3):
            add_box(bm, (x, y, 2.5), (0.42, 0.42, 5.0), WHITE, 0.04)
            add_box(bm, (x, y, 0.55), (0.50, 0.50, 1.1), GREEN, 0.04)
            add_box(bm, (x, y, 4.80), (0.62, 0.62, 0.30), METAL, 0.04)
    add_box(bm, (0, -8, 5.36), (21, 15, 0.72), WHITE, 0.05)
    for s in (-1, 1):
        add_box(bm, (0, -8 + s * 7.55, 5.38), (21.3, 0.16, 0.66), GREEN, 0.04)
        add_box(bm, (s * 10.58, -8, 5.38), (0.16, 15.3, 0.66), GREEN, 0.04)
        add_box(bm, (0, -8 + s * 7.60, 5.02), (21.3, 0.16, 0.06), GLOW)
        add_box(bm, (s * 10.63, -8, 5.02), (0.16, 15.3, 0.06), GLOW)
    quad(bm, SIGN, facing((0, -15.65, 5.39), 4.6, 0.575), (0, 768, 1024, 896))
    quad(bm, SIGN, facing((10.68, -8, 5.39), 4.6, 0.575, 90), (0, 768, 1024, 896))
    quad(bm, SIGN, facing((-10.68, -8, 5.39), 4.6, 0.575, -90), (0, 768, 1024, 896))
    for x in (-8, -4.2, 0, 4.2, 8):
        for y in (-12.5, -8, -3.5):
            add_box(bm, (x, y, 4.985), (0.72, 0.72, 0.05), METAL, 0.01)
            add_box(bm, (x, y, 4.965), (0.58, 0.58, 0.05), GLOW)
    for k in range(1, 20):                                  # the ceiling is made of long sheets
        add_box(bm, (-10.4 + k * 1.04, -8, 4.998), (0.02, 14.8, 0.012), GREY)
    for k, (x, y) in enumerate(((-4.2, -11), (4.2, -11), (-4.2, -5), (4.2, -5))):
        pump(add_box, add_cyl, bm, x, y, k + 1)
    # ---- the price board at the street
    for x in (-17.9, -16.1):
        add_box(bm, (x, -20, 3.5), (0.22, 0.30, 7.0), METAL, 0.03)
    add_box(bm, (-17, -20, 4.85), (2.5, 0.34, 3.2), GREEN, 0.08)
    for s, turn in ((-1, 0), (1, 180)):
        quad(bm, SIGN, facing((-17, -20 + s * 0.178, 4.85), 2.36, 2.95, turn), (0, 0, 512, 640))
    add_box(bm, (-17, -20, 0.25), (2.4, 0.9, 0.5), GREY, 0.06)
    new("FuelStation", bm, H, col)

    # ---- the shop: a room behind glass
    bm = bmesh.new()
    x0, x1, y0, y1, top = -9.0, 9.0, 3.5, 10.5, 3.3
    add_box(bm, (0, 7, 0.03), (18, 7, 0.06), FLOOR)
    for k in range(1, 15):
        add_box(bm, (x0 + k * 1.2, 7, 0.062), (0.012, 6.9, 0.004), GREY)
    for k in range(1, 6):
        add_box(bm, (0, y0 + k * 1.2, 0.062), (17.9, 0.012, 0.004), GREY)
    add_box(bm, (0, y1 - 0.1, 1.9), (18, 0.2, 3.8), WHITE)
    for s in (-1, 1):
        add_box(bm, (s * 8.9, 7, 1.9), (0.2, 7, 3.8), WHITE)
        add_box(bm, (s * 8.72, y0 + 0.12, 1.65), (0.56, 0.24, 3.3), GREEN, 0.02)
    add_box(bm, (0, 7, top + 0.32), (18, 7, 0.5), WHITE)
    add_box(bm, (0, 6.85, 3.95), (18.5, 7.6, 0.18), GREY, 0.02)
    add_box(bm, (0, y0 - 0.14, 3.42), (18.4, 0.36, 0.84), GREEN, 0.05)
    quad(bm, SIGN, facing((0, y0 - 0.325, 3.42), 6.0, 0.75), (0, 640, 1024, 768))
    add_box(bm, (0, y0 - 0.33, 2.985), (18.2, 0.05, 0.04), GLOW)
    add_box(bm, (0, y0 - 1.0, 2.94), (4.4, 1.7, 0.10), METAL, 0.03)          # a little roof over the door
    # what is seen of the walls and the ceiling from inside
    add_box(bm, (0, y1 - 0.21, 1.7), (17.6, 0.02, 3.2), WALL)
    for s in (-1, 1):
        add_box(bm, (s * 8.79, 7, 1.7), (0.02, 6.7, 3.2), WALL)
    add_box(bm, (0, 7, top + 0.065), (17.6, 6.8, 0.02), WALL)
    # the glass front: posts, rails, a pair of sliding doors in the middle
    posts = [-8.4, -6.3, -4.2, -2.1, -1.0, 1.0, 2.1, 4.2, 6.3, 8.4]
    for x in posts:
        add_box(bm, (x, y0 + 0.06, 1.5), (0.07, 0.10, 3.0), METAL)
    for a, b in zip(posts, posts[1:]):
        door = a == -1.0
        add_box(bm, ((a + b) / 2, y0 + 0.06, 0.12 if not door else 0.05), (b - a, 0.10, 0.16 if not door else 0.03), METAL)
        add_box(bm, ((a + b) / 2, y0 + 0.06, 2.45), (b - a, 0.10, 0.07), METAL)
        add_box(bm, ((a + b) / 2, y0 + 0.06, 1.33 if not door else 1.26), (b - a - 0.06, 0.016, 2.22 if not door else 2.36), GLASS)
        add_box(bm, ((a + b) / 2, y0 + 0.06, 2.74), (b - a - 0.06, 0.016, 0.52), GLASS)
    add_box(bm, (0, y0 + 0.02, 1.25), (0.09, 0.08, 2.4), METAL)
    for s in (-1, 1):
        add_box(bm, (s * 0.12, y0 - 0.04, 1.15), (0.03, 0.05, 0.42), BLACK, 0.01)
    quad(bm, SIGN, facing((-1.55, y0 - 0.005, 1.62), 0.62, 0.46), (512, 448, 768, 640))
    quad(bm, SIGN, facing((7.35, y0 - 0.005, 1.45), 1.0, 1.5), (768, 256, 1024, 640))
    for x in (-7, -3.5, 0, 3.5, 7):                         # ceiling lights
        for y in (5.2, 8.6):
            add_box(bm, (x, y, top + 0.05), (1.5, 0.34, 0.05), GLOW)
    # two islands of shelves
    for y in (5.75, 7.75):
        add_box(bm, (-3.4, y, 0.14), (6.4, 0.92, 0.16), BLACK)
        add_box(bm, (-3.4, y, 0.88), (6.4, 0.05, 1.40), WALL)
        for ex in (-6.62, -0.18):
            add_box(bm, (ex, y, 0.88), (0.05, 0.90, 1.44), GREEN)
        for s in (-1, 1):
            for z in (0.22, 0.62, 0.98, 1.32):
                deep = 0.36 if z > 0.3 else 0.42
                add_box(bm, (-3.4, y + s * (0.03 + deep / 2), z), (6.38, deep, 0.025), METAL)
                add_box(bm, (-3.4, y + s * (0.045 + deep), z), (6.38, 0.012, 0.045), YELLOW)
                if s < 0 or z > 0.9:                        # the rear side shows only over the top
                    goods(add_box, bm, rnd, -6.5, -0.3, y + s * (0.03 + deep * 0.5), z + 0.013, deep * 0.62, 0.30)
    # the wall of fridges
    for k in range(9):
        x = -8.2 + k * 1.22
        add_box(bm, (x, 10.24, 1.10), (1.20, 0.06, 2.20), WALL)
        add_box(bm, (x - 0.585, 9.98, 1.10), (0.03, 0.62, 2.20), BLACK)
        add_box(bm, (x, 9.98, 0.12), (1.20, 0.62, 0.24), BLACK)
        add_box(bm, (x, 9.98, 2.28), (1.20, 0.66, 0.18), (RED, BLUE, GREEN)[k // 3], 0.02)
        add_box(bm, (x, 9.70, 2.165), (1.12, 0.04, 0.04), NEON)
        for s in (-1, 1):
            add_box(bm, (x + s * 0.57, 9.68, 1.2), (0.035, 0.04, 1.94), METAL)
        add_box(bm, (x + 0.50, 9.64, 1.2), (0.02, 0.03, 0.5), BLACK)
        for z in (0.26, 0.72, 1.16, 1.58):
            add_box(bm, (x, 9.98, z), (1.12, 0.46, 0.02), METAL)
            colour = rnd.choice((RED, BLUE, YELLOW, GREEN, WHITE, DARK))
            for i in range(9):
                if i % 3 == 0:
                    colour = rnd.choice((RED, BLUE, YELLOW, GREEN, WHITE, DARK))
                bx = x - 0.48 + i * 0.12
                add_cyl(bm, (bx, 9.82, z + 0.13), 0.042, 0.24, "Z", 6, colour)
                add_cyl(bm, (bx, 9.82, z + 0.28), 0.018, 0.08, "Z", 5, WHITE if colour != WHITE else BLUE)
    # the counter with the till; the cashier stands behind it at (6.1, 6.75)
    add_box(bm, (6.1, 5.95, 0.52), (3.8, 0.62, 0.92), WOOD, 0.02)
    add_box(bm, (6.1, 5.93, 1.00), (3.95, 0.74, 0.05), BLACK, 0.015)
    add_box(bm, (6.1, 5.62, 0.50), (3.7, 0.03, 0.30), GREEN)
    add_box(bm, (4.25, 7.0, 0.52), (0.55, 1.6, 0.92), WOOD, 0.02)
    add_box(bm, (4.25, 7.0, 1.00), (0.64, 1.7, 0.05), BLACK, 0.015)
    add_box(bm, (6.75, 6.02, 1.06), (0.42, 0.42, 0.09), DARK, 0.01)          # till: drawer, screen for the cashier, one for the client
    add_cyl(bm, (6.75, 6.05, 1.20), 0.025, 0.22, "Z", 8, DARK)
    add_box(bm, (6.75, 6.05, 1.42), (0.38, 0.035, 0.28), DARK, 0.01, Matrix.Rotation(math.radians(12), 4, "X"))
    quad(bm, SIGN, facing((6.75, 6.075, 1.42), 0.34, 0.24, 180, 12), (512, 256, 768, 448))
    quad(bm, SIGN, facing((6.75, 6.020, 1.42), 0.30, 0.20, 0, -12), (512, 256, 768, 448))
    add_box(bm, (6.25, 5.80, 1.06), (0.10, 0.17, 0.05), DARK, 0.01, Matrix.Rotation(math.radians(20), 4, "X"))    # card reader
    add_box(bm, (5.55, 5.78, 1.16), (0.44, 0.26, 0.26), RED, 0.02)           # sweets at the till
    for i in range(5):
        add_box(bm, (5.38 + i * 0.085, 5.74, 1.32), (0.07, 0.16, 0.10), (YELLOW, BLUE, GREEN, WHITE, YELLOW)[i])
    add_box(bm, (4.22, 7.35, 1.30), (0.44, 0.46, 0.56), DARK, 0.03)          # coffee machine
    add_box(bm, (4.22, 7.10, 1.40), (0.34, 0.02, 0.18), NEON)
    add_box(bm, (4.22, 7.08, 1.10), (0.30, 0.12, 0.03), METAL)
    for i in range(3):
        add_cyl(bm, (4.14 + i * 0.08, 6.72, 1.08), 0.035, 0.10, "Z", 8, WHITE)
    for z in (0.95, 1.35, 1.75, 2.15):                      # the shelf behind the cashier
        add_box(bm, (6.3, 8.55, z), (3.6, 0.32, 0.03), WOOD)
        goods(add_box, bm, rnd, 4.6, 8.0, 8.52, z + 0.015, 0.18, 0.30)
    add_box(bm, (6.3, 8.73, 1.30), (3.7, 0.05, 2.5), WALL)
    for ex in (4.48, 8.12):
        add_box(bm, (ex, 8.55, 1.30), (0.05, 0.36, 2.5), WOOD)
    # outside, by the wall
    add_box(bm, (-7.3, y0 - 0.55, 0.50), (1.5, 0.72, 0.86), WHITE, 0.05)     # ice cream
    add_box(bm, (-7.3, y0 - 0.55, 0.95), (1.44, 0.66, 0.05), GLASS)
    add_box(bm, (-7.3, y0 - 0.915, 0.55), (1.3, 0.01, 0.42), BLUE)
    add_box(bm, (-5.2, y0 - 0.40, 0.85), (0.62, 0.46, 1.60), BLUE, 0.04)     # a terminal for payments
    quad(bm, SIGN, facing((-5.2, y0 - 0.636, 1.28), 0.44, 0.33), (512, 256, 768, 448))
    add_box(bm, (3.0, y0 - 0.45, 0.45), (0.40, 0.40, 0.80), DARK, 0.04)      # bin
    add_box(bm, (3.0, y0 - 0.45, 0.88), (0.42, 0.42, 0.06), GREEN, 0.02)
    for i in range(4):                                      # gas bottles in a cage
        for j in range(2):
            add_cyl(bm, (5.0 + i * 0.34, y0 - 0.32 - j * 0.34, 0.45), 0.14, 0.62, "Z", 10, RED)
            add_cyl(bm, (5.0 + i * 0.34, y0 - 0.32 - j * 0.34, 0.80), 0.05, 0.10, "Z", 8, METAL)
    for z in (0.10, 0.55, 1.02):
        add_box(bm, (5.5, y0 - 0.86, z), (1.5, 0.03, 0.03), METAL)
    for i in range(6):
        add_box(bm, (4.76 + i * 0.30, y0 - 0.86, 0.55), (0.02, 0.03, 0.92), METAL)
    new("FuelShop", bm, H, col)


def new(name, bm, H, col):
    """Only the materials that are really used go into the file: every one of them costs a draw call."""
    used = sorted({f.material_index for f in bm.faces})
    keep = used.index(SIGN) if SIGN in used else -1
    for f in bm.faces:
        f.material_index = used.index(f.material_index)
    H["new_object"](name, bm, [MATS[k] for k in used], col, 35, keep_uv=(keep,), recalc=False)


# ================================================================ the bus
def bus_signs(H, col, half, w):
    """The displays with the number of the line. Every quad shows the first row of the atlas; the game picks the row."""
    bm = bmesh.new()
    big, small = (256, 0, 1024, 128), (0, 0, 256, 128)
    quad(bm, 0, facing((0, -half - 0.035, 2.30), 1.50, 0.25), big, (1.0, 0.5))
    quad(bm, 0, facing((-w - 0.012, -2.35, 2.40), 1.02, 0.17, -90), big, (1.0, 0.5))
    quad(bm, 0, facing((w + 0.012, -2.35, 2.40), 1.02, 0.17, 90), big, (1.0, 0.5))
    quad(bm, 0, facing((0, half + 0.012, 2.30), 0.50, 0.25, 180), small, (1.0, 0.5))
    H["new_object"]("Npc_Bus_Signs", bm, ["BusLine"], col, 35, keep_uv=(0,), recalc=False)
