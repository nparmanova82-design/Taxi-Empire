"""Player taxi "Karvon S1" with a full interior, and four traffic bodies. All designs are original.

Front is -Y, up +Z, metres. The car's left side is +X, so the driver sits at x = +0.36.
"""
import math
import os

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

H = {"__name__": "helpers"}
_p = r"C:\Users\admin\Desktop\Taxi Empire\Blender\helpers.py"
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), H)
new_object, add_box, add_cyl, loft, cut = (H[k] for k in ("new_object", "add_box", "add_cyl", "loft", "cut"))

X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
RX = lambda deg: Matrix.Rotation(math.radians(deg), 4, "X")
RY = lambda deg: Matrix.Rotation(math.radians(deg), 4, "Y")
RZ = lambda deg: Matrix.Rotation(math.radians(deg), 4, "Z")
mid = lambda f: f.calc_center_median()

# stations: y, half width, bottom z, top z.  cabin: front/rear base and roof.  axles: y positions.
SEDAN = dict(
    stations=[(-2.31, 0.70, 0.34, 0.60), (-2.25, 0.80, 0.23, 0.69), (-2.00, 0.88, 0.19, 0.77), (-1.45, 0.91, 0.19, 0.86),
              (-0.90, 0.92, 0.19, 0.92), (0.00, 0.925, 0.19, 0.94), (0.90, 0.925, 0.19, 0.96), (1.50, 0.91, 0.19, 0.98),
              (2.02, 0.88, 0.21, 0.97), (2.26, 0.81, 0.27, 0.93), (2.33, 0.72, 0.40, 0.84)],
    axles=(-1.38, 1.38), wheel=0.33, track=0.79, belt=0.90, roof=1.40,
    cols=[(-1.00, 0.72, -0.24, 0.56), (0.16, 0.80, 0.20, 0.60), (1.04, 0.79, 0.86, 0.59), (1.74, 0.68, 1.12, 0.54)],
    lamp=(0.555, 0.665), tail=(0.71, 0.83))
HATCH = dict(
    stations=[(-1.98, 0.68, 0.34, 0.62), (-1.92, 0.78, 0.24, 0.72), (-1.68, 0.85, 0.20, 0.82), (-1.20, 0.88, 0.20, 0.92),
              (-0.80, 0.89, 0.20, 0.97), (0.00, 0.89, 0.20, 0.99), (0.80, 0.89, 0.20, 1.01), (1.40, 0.88, 0.20, 1.03),
              (1.78, 0.85, 0.22, 1.03), (1.94, 0.79, 0.28, 0.98), (1.99, 0.71, 0.40, 0.86)],
    axles=(-1.22, 1.22), wheel=0.32, track=0.76, belt=0.94, roof=1.50,
    cols=[(-0.98, 0.70, -0.30, 0.57), (0.12, 0.78, 0.12, 0.61), (0.92, 0.78, 0.86, 0.60), (1.86, 0.70, 1.48, 0.56)],
    lamp=(0.60, 0.72), tail=(0.74, 0.92))
SUV = dict(
    stations=[(-2.28, 0.76, 0.46, 0.80), (-2.22, 0.87, 0.34, 0.92), (-1.98, 0.94, 0.28, 1.02), (-1.45, 0.96, 0.28, 1.10),
              (-0.95, 0.97, 0.28, 1.14), (0.00, 0.97, 0.28, 1.16), (0.90, 0.97, 0.28, 1.17), (1.50, 0.96, 0.28, 1.18),
              (2.02, 0.94, 0.30, 1.18), (2.22, 0.88, 0.38, 1.12), (2.28, 0.80, 0.50, 1.00)],
    axles=(-1.40, 1.40), wheel=0.38, track=0.83, belt=1.10, roof=1.72,
    cols=[(-1.06, 0.78, -0.42, 0.63), (0.10, 0.86, 0.12, 0.68), (1.04, 0.86, 1.00, 0.67), (2.06, 0.78, 1.78, 0.63)],
    lamp=(0.78, 0.92), tail=(0.86, 1.06))
VAN = dict(
    stations=[(-2.42, 0.80, 0.42, 0.78), (-2.36, 0.90, 0.30, 0.92), (-2.12, 0.96, 0.25, 1.04), (-1.70, 0.98, 0.25, 1.12),
              (-1.20, 0.99, 0.25, 1.15), (0.00, 0.99, 0.25, 1.16), (1.00, 0.99, 0.25, 1.16), (1.80, 0.99, 0.25, 1.16),
              (2.28, 0.97, 0.27, 1.16), (2.44, 0.93, 0.34, 1.12), (2.48, 0.86, 0.46, 1.02)],
    axles=(-1.58, 1.50), wheel=0.34, track=0.85, belt=1.08, roof=2.02,
    cols=[(-1.78, 0.84, -1.12, 0.76), (-0.42, 0.93, -0.40, 0.84), (0.95, 0.93, 0.95, 0.84), (2.40, 0.90, 2.28, 0.80)],
    lamp=(0.76, 0.90), tail=(0.80, 1.06))


# ================================================================ bodies
def build_body(name, spec, col, taxi, decor=True):
    levels = 2 if taxi else 1
    bm = bmesh.new()
    rings = []
    for y, w, zb, zt in spec["stations"]:
        h = zt - zb
        half = [(0.84 * w, zb), (0.97 * w, zb + 0.16 * h), (w, zb + 0.50 * h), (0.985 * w, zb + 0.80 * h),
                (0.90 * w, zt - 0.012), (0.45 * w, zt + 0.025)]
        rings.append([(x, y, z) for x, z in half + [(-x, z) for x, z in reversed(half)]])
    rows = loft(bm, rings)
    crease_body(bm, rows)
    mats = ["CarPaint", "CarTrim", "CarHeadlight" if taxi else "NpcHeadlight",
            "CarTaillight" if taxi else "NpcTaillight", "CarWhite", "CarChrome"] + (["CarLampGlass"] if taxi else [])
    PAINT, TRIM, HEAD, TAIL, WHITE, CHROME, LAMP = range(7)
    base = new_object("_body", bm, mats, col)
    sub = base.modifiers.new("Sub", "SUBSURF")
    sub.levels = sub.render_levels = levels
    cbm = bmesh.new()
    r = spec["wheel"]
    for y in spec["axles"]:
        for s in (-1, 1):
            add_cyl(cbm, (s * (spec["track"] + 0.07), y, r + 0.015), r + 0.07, 0.56, "X", 36 if taxi else 20, TRIM)
    cutter = new_object("_cutter", cbm, mats, col)
    boo = base.modifiers.new("Arches", "BOOLEAN")
    boo.operation, boo.object, boo.solver = "DIFFERENCE", cutter, "EXACT"
    bpy.context.view_layer.update()
    bm = bmesh.new()
    bm.from_mesh(base.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh())
    bpy.data.objects.remove(base, do_unlink=True)
    bpy.data.objects.remove(cutter, do_unlink=True)
    bm.normal_update()

    front_y, rear_y = spec["stations"][0][0], spec["stations"][-1][0]
    paint = lambda: [f for f in bm.faces if f.material_index == PAINT]
    front = lambda: [f for f in paint() if mid(f).y < front_y + 0.33]
    rear = lambda: [f for f in paint() if mid(f).y > rear_y - 0.33]
    l0, l1 = spec["lamp"]
    t0, t1 = spec["tail"]
    low = spec["stations"][1][2]
    for z in (low + 0.04, low + 0.14, l0 - 0.125, l0, l1):
        cut(bm, (0, 0, z), Z, front())
    for x in (-0.60, -0.42, 0.42, 0.60):
        cut(bm, (x, 0, 0), X, front())
    for z in (low + 0.13, t0, t1):
        cut(bm, (0, 0, z), Z, rear())
    for x in (-0.46, 0.46):
        cut(bm, (x, 0, 0), X, rear())
    if taxi:
        panel_gaps(bm, spec, PAINT, TRIM)
        cut(bm, (0, 0, l0 + 0.020), Z, front())
        for x in (-0.56, 0.56):
            cut(bm, (x, 0, 0), X, rear())
        cut(bm, (0, 0, (t0 + t1) / 2 - 0.01), Z, rear())
    for f in front():
        c = mid(f)
        if l0 < c.z < l1 and abs(c.x) > 0.42:
            f.material_index = LAMP if taxi and c.z > l0 + 0.020 else HEAD
        elif l0 - 0.125 < c.z < l1 and abs(c.x) < 0.42 and c.y < front_y + 0.16:
            f.material_index = CHROME if spec.get("grille") == "chrome" else TRIM
        elif low + 0.04 < c.z < low + 0.14 and abs(c.x) < 0.60 and c.y < front_y + 0.21:
            f.material_index = TRIM
    for f in rear():
        c = mid(f)
        if t0 < c.z < t1 and abs(c.x) > 0.46:
            f.material_index = WHITE if taxi and abs(c.x) < 0.56 and c.z < (t0 + t1) / 2 - 0.01 else TAIL
        elif c.z < low + 0.13:
            f.material_index = TRIM

    if spec.get("cladding"):
        # crossover: unpainted lower body and wheel arches
        for f in paint():
            c = mid(f)
            if c.z < spec["cladding"] and abs(f.normal.z) < 0.7:
                f.material_index = TRIM
    if taxi:
        decorate_taxi(bm, PAINT, TRIM, WHITE, spec, decor)
        # open the deck under the cabin, so the interior is real
        deck = lambda: [f for f in bm.faces if f.normal.z > 0.5 and abs(mid(f).x) < 0.86 and -1.1 < mid(f).y < 1.7 and mid(f).z > 0.8]
        for x in (-0.765, 0.765):
            cut(bm, (x, 0, 0), X, deck())
        for y in (-0.93, 1.50):
            cut(bm, (0, y, 0), Y, deck())
        bmesh.ops.delete(bm, geom=[f for f in deck() if abs(mid(f).x) < 0.765 and -0.93 < mid(f).y < 1.50], context="FACES")

    # trim parts
    w = spec["stations"][5][1]
    belt = spec["belt"]
    for s in (-1, 1):
        add_box(bm, (s * (w - 0.065), 0, low - 0.01), (0.10, 1.75, 0.09), TRIM, 0.015)
        for y in (0.03, 0.82):
            add_box(bm, (s * (w - 0.008), y, belt - 0.10), (0.035, 0.18, 0.026), CHROME if taxi else TRIM, 0.008)
        my = spec["cols"][0][0] + 0.28
        add_box(bm, (s * (w + 0.075), my, belt + 0.11), (0.21, 0.11, 0.135), PAINT, 0.035, segments=3 if taxi else 1)
        add_box(bm, (s * (w + 0.075), my + 0.057, belt + 0.11), (0.165, 0.006, 0.10), CHROME)
        add_box(bm, (s * (w - 0.05), my - 0.01, belt + 0.05), (0.12, 0.05, 0.04), TRIM)
        add_cyl(bm, (s * 0.55, rear_y - 0.16, low + 0.035), 0.036, 0.20, "Y", 12, CHROME if taxi else TRIM)
    add_box(bm, (0, front_y - 0.004, l0 - 0.19), (0.50, 0.025, 0.11), WHITE, 0.006)
    add_box(bm, (0, rear_y + 0.006, t0 - 0.10), (0.50, 0.025, 0.11), WHITE, 0.006)
    if taxi:
        lamp_details(bm, spec, HEAD, TAIL, CHROME, TRIM)
        for k in range(4):
            add_box(bm, (0, front_y - 0.002 + 0.004 * k, l0 - 0.095 + 0.05 * k), (0.80, 0.02, 0.011), CHROME, 0.003)
        add_box(bm, (0, front_y + 0.005, l0 + 0.03), (0.12, 0.03, 0.06), CHROME, 0.012)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0004)
    return new_object(name, bm, mats, col, 42, recalc=False)


def crease_body(bm, rows):
    """Keeps the shoulder line, the sill and both ends of the body crisp when the surface is smoothed."""
    layer = bm.edges.layers.float.get("crease_edge") or bm.edges.layers.float.new("crease_edge")

    def crease(a, b, value):
        edge = bm.edges.get((a, b))
        if edge:
            edge[layer] = max(edge[layer], value)

    n = len(rows[0])
    for a, b in zip(rows[1:-1], rows[2:-1]):
        for i, value in ((1, 0.35), (3, 0.55), (4, 0.62)):
            crease(a[i], b[i], value)
            crease(a[n - 1 - i], b[n - 1 - i], value)
    for row, value in ((rows[1], 0.35), (rows[-2], 0.45)):
        for i in range(n):
            crease(row[i], row[(i + 1) % n], value)


def panel_gaps(bm, spec, PAINT, TRIM):
    """Dark seams around the bonnet, the boot lid and the bumpers."""
    g = 0.0045
    rear_y, front_y = spec["stations"][-1][0], spec["stations"][0][0]
    bumper = spec["tail"][0] - 0.185

    def seam(axis, value, region):
        faces = lambda: [f for f in bm.faces if f.material_index == PAINT and region(mid(f), f.normal)]
        co, no = [(Vector((value + e, 0, 0)), X) if axis == 0 else (Vector((0, 0, value + e)), Z) for e in (-g, g)], None
        for point, normal in co:
            cut(bm, point, normal, faces())
        for f in faces():
            if abs(mid(f)[axis] - value) < g:
                f.material_index = TRIM

    bm.normal_update()
    boot, hood = spec.get("boot", 1.80), spec.get("hood", -2.02)
    seam(2, bumper, lambda c, n: c.y > rear_y - 0.55 and c.z < 0.75)
    seam(2, spec["lamp"][0] - 0.150, lambda c, n: c.y < front_y + 0.50 and c.z < 0.60 and abs(c.x) > 0.43)
    for s in (-1, 1):
        seam(0, s * 0.63, lambda c, n: c.y > boot and c.z > bumper and (n.z > 0.35 or n.y > 0.35))
        seam(0, s * 0.70, lambda c, n: hood < c.y < -0.93 and n.z > 0.5)


def lamp_details(bm, spec, HEAD, TAIL, CHROME, TRIM):
    """Headlight lenses, fog lamps, boot strip, badge and the high brake light."""
    tree = BVHTree.FromBMesh(bm)
    front_y, rear_y = spec["stations"][0][0], spec["stations"][-1][0]

    def disc(x, z, rings, sign):
        hit, normal, _, _ = tree.ray_cast(Vector((x, sign * 5, z)), Vector((0, -sign, 0)))
        if hit is None:
            return
        turn = normal.to_track_quat("Z", "Y").to_matrix().to_4x4()
        for k, (radius, lift, m) in enumerate(rings):
            made = bmesh.ops.create_circle(bm, cap_ends=True, segments=20, radius=radius, matrix=Matrix.Translation(hit + normal * lift) @ turn)
            for f in {f for v in made["verts"] for f in v.link_faces}:
                f.material_index = m
                f.normal_update()
                if f.normal.dot(normal) < 0:
                    f.normal_flip()

    l0, l1 = spec["lamp"]
    z = (l0 + l1) / 2 + 0.012
    for s in (-1, 1):
        for x in (0.500, 0.605):
            disc(s * x, z, ((0.044, 0.008, CHROME), (0.034, 0.011, HEAD)), -1)
        disc(s * 0.52, spec["stations"][1][2] + 0.10, ((0.036, 0.008, CHROME), (0.028, 0.011, HEAD)), -1)
    t0 = spec["tail"][0]
    add_box(bm, (0, rear_y - 0.012, t0 + 0.012), (0.82, 0.03, 0.016), CHROME, 0.004)
    disc(0, t0 + 0.065, ((0.032, 0.006, CHROME), (0.022, 0.009, TRIM)), 1)
    add_box(bm, (0, spec["cols"][-1][2] + 0.045, spec["roof"] - 0.012), (0.34, 0.03, 0.018), TAIL, 0.004)


def decorate_taxi(bm, PAINT, TRIM, WHITE, spec, checker=True):
    bm.normal_update()
    side = lambda: [f for f in bm.faces if f.material_index == PAINT and abs(f.normal.x) > 0.6 and -0.86 < mid(f).y < 0.97]
    y0, step, count = -0.80, 0.1433, 12
    if checker:
        for z in (0.585, 0.655, 0.725):
            cut(bm, (0, 0, z), Z, side())
        for i in range(count + 1):
            cut(bm, (0, y0 + i * step, 0), Y, side())
        for f in side():
            c = mid(f)
            if 0.585 < c.z < 0.725 and y0 < c.y < y0 + count * step:
                f.material_index = TRIM if (int((c.y - y0) / step) + int(c.z > 0.655)) % 2 else WHITE
    gap = 0.0045
    doors = lambda: [f for f in bm.faces if f.material_index in (PAINT, WHITE, TRIM) and abs(f.normal.x) > 0.6
                     and mid(f).z > 0.30 and -0.95 < mid(f).y < 0.98 and abs(mid(f).x) > 0.75]
    for y in (-0.83, 0.16, 0.93):
        cut(bm, (0, y - gap, 0), Y, doors())
        cut(bm, (0, y + gap, 0), Y, doors())
        for f in doors():
            if abs(mid(f).y - y) < gap:
                f.material_index = TRIM
    top = lambda: [f for f in bm.faces if f.material_index == PAINT and f.normal.z > 0.6]
    for y in (spec.get("hood", -2.02), spec.get("boot", 1.80)):
        cut(bm, (0, y - gap, 0), Y, top())
        cut(bm, (0, y + gap, 0), Y, top())
        for f in top():
            if abs(mid(f).y - y) < gap:
                f.material_index = TRIM


# ================================================================ glasshouse
def glass_surface(bm, spec, rear, nx, ny, glass, frit, uv):
    """Curved wind- or rear screen with a black printed border; UV runs 0..1 across and up."""
    by, bw, ry, rw = spec["cols"][-1 if rear else 0]
    s = 1 if rear else -1
    zb, zr = spec["belt"], spec["roof"]

    def point(i, j):
        u, v = i / nx * 2 - 1, j / ny
        bow = 1 - u * u
        base = Vector((bw * u, by + s * 0.10 * bow, zb + (0.015 * bow if rear else 0)))
        top = Vector((rw * u, ry + s * 0.07 * bow, zr + 0.035 * bow))
        return base.lerp(top, v) + Vector((0, s * 0.35, 0.65)) * (0.05 * math.sin(math.pi * v))

    grid = [[bm.verts.new(point(i, j)) for j in range(ny + 1)] for i in range(nx + 1)]
    for i in range(nx):
        for j in range(ny):
            q = (grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1])
            f = bm.faces.new(tuple(reversed(q)) if rear else q)
            edge = i in (0, nx - 1) or j in (0, ny - 1)
            f.material_index = frit if edge else glass
            f.normal_update()
            for loop in f.loops:
                c = loop.vert
                for a in range(nx + 1):
                    if c in grid[a]:
                        loop[uv].uv = (1 - a / nx if not rear else a / nx, grid[a].index(c) / ny)
                        break


def build_cabin(spec, col, names, taxi):
    """Roof and pillars, side glass, wind- and rear screen, and (for the taxi) an inner lining."""
    cols, zb, zr = spec["cols"], spec["belt"], spec["roof"]
    glass = "CarGlass" if taxi else "NpcGlass"
    bm = bmesh.new()
    PAINT, GLASS, TRIM = 0, 1, 2
    nu = 8 if taxi else 4
    sides = {}
    for s in (-1, 1):
        sides[s] = [(bm.verts.new((s * bw, by, zb)), bm.verts.new((s * rw, ry, zr))) for by, bw, ry, rw in cols]
    roof = []
    for k, (_, _, ry, rw) in enumerate(cols):
        row = [sides[-1][k][1]]
        for i in range(1, nu):
            u = i / nu * 2 - 1
            bow = 1 - u * u
            end = -0.07 if k == 0 else 0.07 if k == len(cols) - 1 else 0.0
            lift = 0.035 if k in (0, len(cols) - 1) else 0.055
            row.append(bm.verts.new((rw * u, ry + end * bow, zr + lift * bow)))
        roof.append(row + [sides[1][k][1]])
    for a, b in zip(roof, roof[1:]):
        for i in range(nu):
            bm.faces.new((a[i], a[i + 1], b[i + 1], b[i])).material_index = PAINT
    windows = []
    for s in (-1, 1):
        p = sides[s]
        for i in range(len(cols) - 1):
            q = (p[i][0], p[i][1], p[i + 1][1], p[i + 1][0])
            windows.append(bm.faces.new(q if s > 0 else tuple(reversed(q))))
    bm.normal_update()
    for f in windows:
        if f.normal.x * mid(f).x < 0:
            f.normal_flip()
    for f in roof and [f for f in bm.faces if f not in windows]:
        if f.normal.z < 0:
            f.normal_flip()
    bm.normal_update()
    for k, f in enumerate(windows):
        # black frames around the doors; a saloon gets a solid body-coloured rear pillar
        pillar = spec.get("pillar", spec is SEDAN) and k % (len(cols) - 1) == len(cols) - 2
        ring = bmesh.ops.inset_individual(bm, faces=[f], thickness=0.095 if pillar else 0.046, depth=-0.006)["faces"]
        for q in ring:
            q.material_index = PAINT if pillar else TRIM
        f.material_index = GLASS
    bm.normal_update()

    if taxi:
        inner = bm.copy()
        bmesh.ops.delete(inner, geom=[f for f in inner.faces if f.material_index == GLASS], context="FACES")
        for v in inner.verts:
            v.co -= v.normal * 0.014
        bmesh.ops.reverse_faces(inner, faces=inner.faces)
        for f in inner.faces:
            f.material_index = 0
        new_object("Lining", inner, ["CarLining"], col, 45, recalc=False)
        add_box(bm, (0, 1.02, zr + 0.06), (0.05, 0.16, 0.05), TRIM, 0.015)

    uv = bm.loops.layers.uv.verify()
    glass_surface(bm, spec, True, 16 if taxi else 8, 12 if taxi else 6, GLASS, TRIM, uv)
    if not taxi:
        glass_surface(bm, spec, False, 8, 6, GLASS, TRIM, uv)
    new_object(names[0], bm, ["CarPaint", glass, "CarTrim"], col, 45, recalc=False)
    if taxi:
        wbm = bmesh.new()
        glass_surface(wbm, spec, False, 16, 10, 0, 1, wbm.loops.layers.uv.verify())
        new_object("Windshield", wbm, ["Windshield", "CarTrim"], col, 60, recalc=False, keep_uv=(0, 1))


# ================================================================ taxi interior
GATE = (-0.420, -0.370, -0.320, -0.270)   # where P, R, N and D lie along the console; CabinControls.cs knows them too


def flat_text(bm, text, at, size, m, col):
    """Raised letters lying on a horizontal plate, read from the driver's seat."""
    curve = bpy.data.curves.new("_txt", "FONT")
    curve.body, curve.size, curve.extrude, curve.offset, curve.resolution_u = text, size, 0.0008, 0.0008, 2
    curve.align_x, curve.align_y = "CENTER", "CENTER"
    tmp = bpy.data.objects.new("_txt", curve)
    col.objects.link(tmp)
    bpy.context.view_layer.update()
    mesh = bpy.data.meshes.new_from_object(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    start = len(bm.faces)
    mesh.transform(Matrix.Translation(at) @ RZ(180))
    bm.from_mesh(mesh)
    bm.faces.ensure_lookup_table()
    for f in list(bm.faces)[start:]:
        f.material_index = m
    bpy.data.meshes.remove(mesh)
    bpy.data.objects.remove(tmp, do_unlink=True)
    bpy.data.curves.remove(curve)


def controls(col, mats):
    """What moves under the driver's hands and feet. Every object's origin is its hinge; Unity turns it there."""
    PL, PLL, SEAT, CARPET, CHROME, SCREEN, LEATHER, TRIM = range(8)
    for name, x, wide, tall in (("PedalGas", 0.26, 0.052, 0.125), ("PedalBrake", 0.395, 0.105, 0.062)):
        bm = bmesh.new()  # hangs from the bulkhead: arm, pad with rubber ribs
        hinge, pad = Vector((x, -0.690, 0.680)), Vector((x, -0.585, 0.400))
        d = pad - hinge
        tilt = RX(48)
        turn = d.to_track_quat("Z", "Y").to_matrix().to_4x4()
        add_cyl(bm, (0, 0, 0), 0.016, wide * 0.8, "X", 14, 7)
        add_box(bm, d * 0.5 + Vector((0, -0.012, 0)), (0.014, 0.026, d.length), 4, 0.004, turn)
        add_box(bm, d, (wide, 0.010, tall), 4, 0.004, tilt)
        add_box(bm, d + tilt @ Vector((0, 0.007, 0)), (wide * 0.90, 0.008, tall * 0.90), 7, 0.003, tilt)
        n = 6 if tall > 0.1 else 4
        for k in range(n):
            z = tall * 0.78 * (k / (n - 1) - 0.5)
            add_box(bm, d + tilt @ Vector((0, 0.0125, z)), (wide * 0.80, 0.004, 0.005), 4, 0.001, tilt)
        new_object(name, bm, mats, col, 38).location = hinge

    bm = bmesh.new()  # selector: boot, shaft, knob with its button
    add_box(bm, (0, 0, 0.022), (0.050, 0.060, 0.034), LEATHER, 0.014, segments=3)
    add_cyl(bm, (0, 0, 0.075), 0.008, 0.10, "Z", 14, CHROME)
    add_cyl(bm, (0, 0, 0.118), 0.014, 0.012, "Z", 18, CHROME)
    add_box(bm, (0, 0.004, 0.148), (0.046, 0.066, 0.056), LEATHER, 0.020, RX(-8), 4)
    add_box(bm, (0, 0.004, 0.176), (0.026, 0.042, 0.004), CHROME, 0.0015, RX(-8))
    add_box(bm, (0.0235, -0.004, 0.150), (0.004, 0.018, 0.022), CHROME, 0.0015)
    new_object("GearLever", bm, mats, col, 38).location = (-0.018, -0.345, 0.606)

    bm = bmesh.new()  # the little lamp beside the chosen letter
    add_box(bm, (0, 0, 0), (0.007, 0.024, 0.003), 0, 0.001)
    new_object("GearMark", bm, ["LightRed"], col, 38, recalc=False).location = (0.060, GATE[0], 0.6125)

    bm = bmesh.new()  # handbrake: hinge at its rear end, grip and button at the front
    add_box(bm, (0, -0.045, 0.010), (0.024, 0.11, 0.026), TRIM, 0.006)
    add_box(bm, (0, -0.170, 0.016), (0.034, 0.165, 0.034), LEATHER, 0.014, segments=3)
    add_cyl(bm, (0, -0.258, 0.016), 0.0135, 0.014, "Y", 18, CHROME)
    add_cyl(bm, (0, -0.268, 0.016), 0.0085, 0.014, "Y", 16, TRIM)
    new_object("Handbrake", bm, mats, col, 38).location = (0.062, 0.150, 0.612)


def build_interior(col):
    PL, PLL, SEAT, CARPET, CHROME, SCREEN, LEATHER, TRIM = range(8)
    mats = ["CarPlastic", "CarPlasticLight", "CarSeat", "CarCarpet", "CarChrome", "CarScreen", "CarSeatLeather", "CarTrim"]

    # tub: inward-facing floor, doors, firewall and rear wall
    tub = bmesh.new()
    x, y0, y1, z0, z1 = 0.80, -0.95, 1.52, 0.27, 0.965

    def wall(points, m):
        tub.faces.new([tub.verts.new(p) for p in points]).material_index = m

    wall(((-x, y0, z0), (x, y0, z0), (x, y1, z0), (-x, y1, z0)), CARPET)
    for s in (-1, 1):
        for za, zb, m in ((z0, 0.60, PL), (0.60, 0.86, PLL), (0.86, z1, PL)):
            q = ((s * x, y0, za), (s * x, y1, za), (s * x, y1, zb), (s * x, y0, zb))
            wall(q if s < 0 else tuple(reversed(q)), m)
    wall(((-x, y0, z0), (-x, y0, z1), (x, y0, z1), (x, y0, z0)), PL)
    wall(((x, y1, z0), (x, y1, z1), (-x, y1, z1), (-x, y1, z0)), CARPET)
    tub.normal_update()
    center = Vector((0, 0.3, 0.62))
    for f in tub.faces:
        if f.normal.dot(center - mid(f)) < 0:
            f.normal_flip()
    new_object("Tub", tub, mats, col, 20, recalc=False)

    bm = bmesh.new()
    for s in (-1, 1):  # door furniture and wheel housings
        for y in (-0.32, 0.62):
            add_box(bm, (s * 0.765, y, 0.665), (0.085, 0.46, 0.05), PL, 0.018)
            add_box(bm, (s * 0.775, y - 0.26, 0.78), (0.03, 0.12, 0.03), CHROME, 0.008)
            add_cyl(bm, (s * 0.792, y - 0.20, 0.42), 0.085, 0.015, "X", 20, TRIM)
        add_box(bm, (s * 0.70, 1.36, 0.50), (0.24, 0.86, 0.50), CARPET, 0.06)

    # dashboard profile (y, z) swept across the car
    profile = [(-1.06, 0.90), (-0.98, 0.945), (-0.72, 0.955), (-0.655, 0.93), (-0.635, 0.86), (-0.66, 0.76),
               (-0.70, 0.62), (-0.93, 0.58), (-1.0, 0.70)]
    recess = {2: 0.900, 3: 0.892}  # the dash dips in front of the dials so the driver can read them
    loft(bm, [[(px, y + 0.05 * (px / 0.79) ** 2 * (1 if z > 0.8 else 0), recess.get(k, z) if low else z)
               for k, (y, z) in enumerate(profile)]
              for px, low in ((-0.79, 0), (-0.5, 0), (-0.2, 0), (0.1, 0), (0.145, 0), (0.152, 1), (0.36, 1),
                              (0.568, 1), (0.575, 0), (0.68, 0), (0.79, 0))], PL)
    add_box(bm, (0.0, -0.640, 0.835), (1.50, 0.02, 0.035), PLL, 0.006)
    # instrument binnacle: hood, sides and dark back plate; the dials are drawn in Unity on this plate
    add_box(bm, (0.36, -0.675, 1.076), (0.43, 0.19, 0.022), PL, 0.010, RX(-7))
    for s in (-1, 1):
        add_box(bm, (0.36 + s * 0.208, -0.675, 0.995), (0.020, 0.18, 0.160), PL, 0.008)
    add_box(bm, (0.36, -0.700, 0.980), (0.41, 0.02, 0.17), SCREEN, 0, RX(12))
    # centre screen, vents, climate knobs, glovebox
    add_box(bm, (0, -0.655, 0.985), (0.285, 0.022, 0.185), TRIM, 0.008, RX(10))
    for px in (-0.68, -0.235, 0.70):
        add_box(bm, (px, -0.628, 0.885), (0.15, 0.03, 0.065), TRIM, 0.008)
        for k in range(4):
            add_box(bm, (px, -0.612, 0.863 + 0.015 * k), (0.135, 0.012, 0.004), CHROME)
    for k in range(3):
        add_cyl(bm, (-0.08 + 0.08 * k, -0.638, 0.775), 0.024, 0.03, "Y", 20, CHROME)
    add_box(bm, (-0.46, -0.655, 0.735), (0.46, 0.02, 0.14), PLL, 0.010, RX(14))
    add_box(bm, (-0.46, -0.640, 0.785), (0.10, 0.02, 0.018), CHROME, 0.005)
    # console with the selector's gate, cup holders, a rest for the left foot
    add_box(bm, (0.505, -0.60, 0.33), (0.075, 0.16, 0.10), TRIM, 0.012, RX(-32))
    add_box(bm, (0, -0.20, 0.44), (0.23, 0.95, 0.32), PL, 0.035)
    add_box(bm, (0, 0.42, 0.52), (0.22, 0.42, 0.28), LEATHER, 0.04)
    add_box(bm, (0, -0.345, 0.603), (0.150, 0.245, 0.010), CHROME, 0.004)
    add_box(bm, (0, -0.345, 0.608), (0.138, 0.233, 0.006), SCREEN, 0.002)
    add_box(bm, (-0.018, -0.345, 0.6115), (0.020, 0.200, 0.002), TRIM)          # the slot the lever runs in
    for k, letter in enumerate("PRND"):
        flat_text(bm, letter, (0.034, GATE[k], 0.6115), 0.036, CHROME, col)
    for y in (-0.16, -0.05):
        add_cyl(bm, (-0.045, y, 0.603), 0.040, 0.012, "Z", 20, TRIM)
    add_box(bm, (0.062, 0.03, 0.604), (0.058, 0.27, 0.012), TRIM, 0.004)          # the opening of the handbrake

    # seats
    for px in (-0.36, 0.36):
        add_box(bm, (px, 0.15, 0.36), (0.40, 0.46, 0.12), TRIM, 0.02)
        add_box(bm, (px, 0.14, 0.475), (0.50, 0.54, 0.15), SEAT, 0.055, RX(-4), 3)
        for s in (-1, 1):
            add_box(bm, (px + s * 0.215, 0.14, 0.505), (0.085, 0.50, 0.14), LEATHER, 0.038, RX(-4), 3)
            add_box(bm, (px + s * 0.205, 0.475, 0.80), (0.085, 0.15, 0.50), LEATHER, 0.038, RX(-14), 3)
        add_box(bm, (px, 0.50, 0.81), (0.44, 0.13, 0.64), SEAT, 0.05, RX(-14), 3)
        for s in (-1, 1):
            add_cyl(bm, (px + s * 0.06, 0.585, 1.12), 0.008, 0.12, "Z", 8, CHROME)
        add_box(bm, (px, 0.605, 1.195), (0.27, 0.10, 0.16), SEAT, 0.04, RX(-10), 3)
    add_box(bm, (0, 1.06, 0.455), (1.16, 0.52, 0.17), SEAT, 0.055, RX(-5), 3)
    add_box(bm, (0, 1.37, 0.78), (1.24, 0.14, 0.60), SEAT, 0.05, RX(-16), 3)
    for px in (-0.40, 0.40):
        add_box(bm, (px, 1.455, 1.10), (0.25, 0.09, 0.13), SEAT, 0.035, RX(-12), 3)
    add_box(bm, (0, 1.60, 0.985), (1.30, 0.24, 0.03), CARPET, 0.008)

    controls(col, mats)

    # mirror housing, visors, roof lamp
    add_box(bm, (0, -0.215, 1.318), (0.25, 0.035, 0.078), TRIM, 0.016, RX(-6))
    add_cyl(bm, (0, -0.235, 1.375), 0.010, 0.08, "Z", 8, TRIM)
    for px in (-0.32, 0.32):
        add_box(bm, (px, -0.10, 1.388), (0.36, 0.15, 0.016), PLL, 0.006, RX(4))
    add_box(bm, (0, 0.34, 1.425), (0.16, 0.10, 0.02), PLL, 0.006)
    new_object("Interior", bm, mats, col, 38)

    # rear-view mirror glass: its picture comes from a camera in Unity
    mbm = bmesh.new()
    quad = [(-0.113, 0.031), (0.113, 0.031), (0.113, -0.031), (-0.113, -0.031)]
    tilt = Matrix.Translation((0, -0.195, 1.318)) @ RX(-6)
    f = mbm.faces.new([mbm.verts.new(tilt @ Vector((px, 0, pz))) for px, pz in quad])
    mbm.normal_update()
    if f.normal.y < 0:
        f.normal_flip()
    uv = mbm.loops.layers.uv.verify()
    for loop in f.loops:
        c = loop.vert.co
        loop[uv].uv = ((c.x + 0.113) / 0.226, 1.0 if c.z > 1.318 else 0.0)
    new_object("MirrorGlass", mbm, ["CarMirror"], col, recalc=False, keep_uv=(0,))

    # steering wheel: modelled upright around its own centre, tilted in Unity
    bm = bmesh.new()
    ring, tube, segs, n = 0.182, 0.0155, 40, 10
    rows = []
    for i in range(segs):
        a = 2 * math.pi * i / segs
        rows.append([bm.verts.new(((ring + tube * math.cos(b)) * math.cos(a), tube * math.sin(b) * 1.15,
                                   (ring + tube * math.cos(b)) * math.sin(a)))
                     for b in (2 * math.pi * j / n for j in range(n))])
    for i in range(segs):
        for j in range(n):
            bm.faces.new((rows[i][j], rows[(i + 1) % segs][j], rows[(i + 1) % segs][(j + 1) % n], rows[i][(j + 1) % n]))
    add_box(bm, (0, -0.004, -0.004), (0.345, 0.014, 0.040), 2, 0.006)
    add_box(bm, (0, -0.004, -0.09), (0.052, 0.014, 0.17), 2, 0.006)
    add_box(bm, (0, 0.004, -0.10), (0.018, 0.008, 0.12), 1, 0.003)
    add_box(bm, (0, 0.008, -0.010), (0.165, 0.052, 0.122), 0, 0.024, segments=4)
    add_cyl(bm, (0, 0.034, 0.0), 0.018, 0.004, "Y", 24, 1)
    add_cyl(bm, (0, 0.036, 0.0), 0.0145, 0.004, "Y", 24, 2)
    add_box(bm, (0, 0.0385, 0.0), (0.016, 0.002, 0.004), 1)
    for s in (-1, 1):
        add_box(bm, (s * 0.118, 0.006, -0.002), (0.050, 0.014, 0.030), 1, 0.005)
        for dz in (-0.006, 0.008):
            add_box(bm, (s * 0.118, 0.014, dz - 0.002), (0.030, 0.006, 0.009), 2, 0.002)
    new_object("SteeringWheel", bm, ["CarSeatLeather", "CarChrome", "CarTrim"], col, 45).location = (0.36, -0.385, 0.930)

    # steering column with its two stalks, along the axis of the wheel; it moves with the wheel from car to car
    bm = bmesh.new()
    add_box(bm, (0, -0.190, -0.012), (0.105, 0.30, 0.095), 0, 0.028)
    for s in (-1, 1):
        add_cyl(bm, (s * 0.115, -0.075, 0.004), 0.008, 0.15, "X", 10, 1)
    bmesh.ops.transform(bm, matrix=RX(22), verts=bm.verts)
    new_object("SteeringColumn", bm, [mats[PL], mats[TRIM]], col, 38).location = (0.36, -0.385, 0.930)


def build_sign(col):
    bm = bmesh.new()
    add_box(bm, (0, 0, 0.07), (0.46, 0.15, 0.12), 0, 0.028, segments=3)
    add_box(bm, (0, 0, 0.005), (0.50, 0.18, 0.025), 1, 0.006)
    sign = new_object("TaxiSign", bm, ["TaxiSign", "CarTrim"], col)
    sign.location = (0, 0.28, 1.452)
    tbm = bmesh.new()
    for side in (-1, 1):
        curve = bpy.data.curves.new("_txt", "FONT")
        curve.body, curve.size, curve.extrude, curve.offset = "TAXI", 0.125, 0.003, 0.0035
        curve.align_x, curve.align_y, curve.resolution_u = "CENTER", "CENTER", 2
        tmp = bpy.data.objects.new("_txt", curve)
        col.objects.link(tmp)
        bpy.context.view_layer.update()
        part = bmesh.new()
        part.from_mesh(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh())
        turn = RX(90) if side < 0 else RZ(180) @ RX(90)
        part.transform(Matrix.Translation((0, side * 0.076, 0.072)) @ turn)
        mesh = bpy.data.meshes.new("_t")
        part.to_mesh(mesh)
        part.free()
        tbm.from_mesh(mesh)
        bpy.data.meshes.remove(mesh)
        bpy.data.objects.remove(tmp, do_unlink=True)
        bpy.data.curves.remove(curve)
    for f in tbm.faces:
        f.material_index = 0
    new_object("TaxiSignText", tbm, ["CarTrim"], col).location = sign.location


def build_signals(col, spec=SEDAN):
    front_y, rear_y = spec["stations"][0][0], spec["stations"][-1][0]
    for name, s in (("Signal_L", 1), ("Signal_R", -1)):
        bm = bmesh.new()
        add_box(bm, (s * 0.775, front_y + 0.16, spec["lamp"][0] - 0.055), (0.12, 0.14, 0.05), 0, 0.012)
        add_box(bm, (s * 0.80, rear_y - 0.17, spec["tail"][0] - 0.055), (0.12, 0.14, 0.05), 0, 0.012)
        add_box(bm, (s * 1.105, -0.72, 1.01), (0.02, 0.07, 0.03), 0, 0.005)
        new_object(name, bm, ["CarSignal"], col)


def wheel_mesh(bm, r, w, segs, spokes, rim=0.66):
    TIRE, RIM, TRIM = 0, 1, 2
    hw, rr = w / 2, r * rim
    prof = [(-hw, rr), (-hw, r * 0.91), (-hw * 0.80, r * 0.985), (-hw * 0.4, r), (hw * 0.4, r), (hw * 0.80, r * 0.985),
            (hw, r * 0.91), (hw * 1.02, r * 0.80), (hw, rr)]
    lip = [(hw + 0.004, rr + 0.008), (hw + 0.004, rr - 0.018), (hw - 0.03, rr - 0.018)]
    for shape, m in ((prof, TIRE), (lip, RIM)):
        rows = [[bm.verts.new((x, q * math.cos(a), q * math.sin(a))) for x, q in shape]
                for a in (2 * math.pi * i / segs for i in range(segs))]
        for i in range(segs):
            for j in range(len(shape)):
                k = (j + 1) % len(shape)
                bm.faces.new((rows[i][j], rows[i][k], rows[(i + 1) % segs][k], rows[(i + 1) % segs][j])).material_index = m
    add_cyl(bm, (hw - 0.10, 0, 0), rr + 0.004, 0.12, "X", segs, TRIM)
    for k in range(spokes):
        rot = Matrix.Rotation(2 * math.pi * k / spokes, 4, "X")
        add_box(bm, rot @ Vector((hw - 0.018, 0, rr * 0.52)), (0.022, rr * 0.20, rr * 0.92), RIM, 0.006 if spokes > 5 else 0, rot)
    add_cyl(bm, (hw - 0.016, 0, 0), rr * 0.23, 0.035, "X", 14, RIM)


def build_wheels(col, spec=SEDAN, spokes=10, width=0.215):
    r, (fy, ry), track = spec["wheel"], spec["axles"], spec["track"]
    for name, s, y in (("Wheel_FL", 1, fy), ("Wheel_FR", -1, fy), ("Wheel_RL", 1, ry), ("Wheel_RR", -1, ry)):
        bm = bmesh.new()
        wheel_mesh(bm, r, width, 40, spokes)
        if s < 0:
            bm.transform(RZ(180))
        new_object(name, bm, ["CarTire", "CarRim", "CarTrim"], col).location = (s * track, y, r)


def build_traffic(col):
    """Each body sits at the origin; NpcWheel has radius 1 and is scaled per car in Unity."""
    for name, spec in (("Npc_Sedan", SEDAN), ("Npc_Hatch", HATCH), ("Npc_Suv", SUV), ("Npc_Van", VAN)):
        build_body(name, spec, col, False)
        build_cabin(spec, col, (name + "_Cabin",), False)
    bm = bmesh.new()
    wheel_mesh(bm, 0.33, 0.21, 18, 5)
    bm.transform(Matrix.Scale(1 / 0.33, 4))
    new_object("NpcWheel", bm, ["CarTire", "CarRim", "CarTrim"], col)


def build_stage(scene):
    stage = H["get_collection"]("Car_Stage", scene)
    sun = bpy.data.lights.get("CarSun") or bpy.data.lights.new("CarSun", "SUN")
    sun.energy, sun.angle = 3.2, 0.03
    so = bpy.data.objects.new("CarSun", sun)
    so.rotation_euler = (math.radians(48), math.radians(12), math.radians(-35))
    stage.objects.link(so)
    cam = bpy.data.cameras.get("CarCamera") or bpy.data.cameras.new("CarCamera")
    cam.lens = 50
    co = bpy.data.objects.new("CarCamera", cam)
    co.location = (4.9, -6.2, 2.5)
    co.rotation_euler = (Vector((0, 0, 0.65)) - co.location).to_track_quat("-Z", "Y").to_euler()
    stage.objects.link(co)
    scene.camera = co
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=14)
    new_object("CarGround", bm, ["Asphalt"], stage)


def main():
    taxi = H["get_scene"]("TaxiEmpire_Car")
    H["show_scene"](taxi)
    col = H["get_collection"]("KarvonS1", taxi)
    build_body("Body", SEDAN, col, True)
    build_cabin(SEDAN, col, ("Cabin",), True)
    build_interior(col)
    build_sign(col)
    build_signals(col)
    build_wheels(col)
    build_stage(taxi)
    print("taxi tris:", H["triangles"](col))
    traffic = H["get_scene"]("TaxiEmpire_Traffic")
    H["show_scene"](traffic)
    tcol = H["get_collection"]("TrafficCars", traffic)
    build_traffic(tcol)
    print("traffic:", {o.name: len(o.data.polygons) for o in tcol.objects})
    H["show_scene"](taxi)


if __name__ != "shop":
    main()
