"""Version 0.11 of the kit: a midibus and its stop, small ships and jet skis, the tuning centre, the farm and its crops.

Executed by build_city.py, which passes its helpers in. Vehicles and boats face -Y and stand on (or float at) z = 0.
"""
import math

import bmesh
import bpy
from mathutils import Matrix, Vector


def text(bm, words, at, size, m, col, depth=0.02, turn=0.0):
    """Raised upright letters read from -Y (turned about Z by `turn` degrees)."""
    curve = bpy.data.curves.new("_txt", "FONT")
    curve.body, curve.size, curve.extrude, curve.offset, curve.resolution_u = words, size, depth, size * 0.02, 2
    curve.align_x, curve.align_y = "CENTER", "CENTER"
    tmp = bpy.data.objects.new("_txt", curve)
    col.objects.link(tmp)
    bpy.context.view_layer.update()
    mesh = bpy.data.meshes.new_from_object(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    before = set(bm.faces)
    mesh.transform(Matrix.Translation(at) @ Matrix.Rotation(math.radians(turn), 4, "Z") @ Matrix.Rotation(math.pi / 2, 4, "X"))
    bm.from_mesh(mesh)
    for f in bm.faces:
        if f not in before:
            f.material_index = m
    bpy.data.meshes.remove(mesh)
    bpy.data.objects.remove(tmp, do_unlink=True)
    bpy.data.curves.remove(curve)


def plate(bm, outline, thick, m):
    """An upright plate parallel to YZ: outline of (y, z) at x, `thick` metres towards the middle."""
    x, pts = outline
    a = [bm.verts.new((x, y, z)) for y, z in pts]
    b = [bm.verts.new((x - math.copysign(thick, x), y, z)) for y, z in pts]
    faces = [bm.faces.new(a), bm.faces.new(list(reversed(b)))]
    n = len(pts)
    faces += [bm.faces.new((a[i], b[i], b[(i + 1) % n], a[(i + 1) % n])) for i in range(n)]
    for f in faces:
        f.material_index = m


def torus(bm, at, radius, thick, m, rot=None, major=20, minor=8):
    rows = []
    turn = Matrix.Translation(at) @ (rot or Matrix.Identity(4))
    for i in range(major):
        a = 2 * math.pi * i / major
        rows.append([bm.verts.new(turn @ Vector(((radius + thick * math.cos(b)) * math.cos(a), (radius + thick * math.cos(b)) * math.sin(a), thick * math.sin(b))))
                     for b in (2 * math.pi * k / minor for k in range(minor))])
    for i in range(major):
        for k in range(minor):
            f = bm.faces.new((rows[i][k], rows[(i + 1) % major][k], rows[(i + 1) % major][(k + 1) % minor], rows[i][(k + 1) % minor]))
            f.material_index = m


# ================================================================ the bus
BUS_HALF, BUS_W = 4.3, 1.15
BUS_AXLES, BUS_WHEEL = (-2.35, 2.15), 0.42
FLOOR, BELT, HEAD = 0.55, 1.20, 2.36
DOORS = ((-3.95, -3.05), (0.05, 1.15))


def bus(H, col):
    new_object, add_box, add_cyl, loft = (H[k] for k in ("new_object", "add_box", "add_cyl", "loft"))
    bm = bmesh.new()
    GREEN, WHITE, TRIM, HEADL, TAIL, PLASTIC, SEAT, LIME, METAL, YELLOW = range(10)

    def side(x, y0, y1, z0, z1, m, arches=()):
        pts = [(y0, z1), (y0, z0)]
        for c in arches:
            if y0 < c < y1:
                r = BUS_WHEEL + 0.11
                lift = math.asin(min(1.0, (BUS_WHEEL - z0) / r)) if BUS_WHEEL > z0 else 0.0
                for k in range(11):
                    a = math.pi + lift - (math.pi + 2 * lift) * k / 10
                    pts.append((c + r * math.cos(a), BUS_WHEEL + r * math.sin(a)))
        pts += [(y1, z0), (y1, z1)]
        plate(bm, (x, pts), 0.05, m)

    ends = (-4.0, 4.12)
    side(BUS_W, *ends, 0.32, 1.02, GREEN, BUS_AXLES)
    side(BUS_W, *ends, 1.02, BELT, GREEN)
    side(BUS_W, *ends, HEAD, 2.52, TRIM)
    cuts = [ends[0], *DOORS[0], *DOORS[1], ends[1]]
    for a, b in zip(cuts[0::2], cuts[1::2]):
        side(-BUS_W, a, b, 0.32, 1.02, GREEN, BUS_AXLES)
        side(-BUS_W, a, b, 1.02, BELT, GREEN)
    side(-BUS_W, *ends, HEAD, 2.52, TRIM)
    for c in BUS_AXLES:                                     # dark wheel houses
        for s in (-1, 1):
            add_cyl(bm, (s * 0.68, c, BUS_WHEEL), BUS_WHEEL + 0.10, 0.34, "X", 18, TRIM)
    for s in (-1, 1):                                       # window pillars
        for y in (-4.0, -2.95, -1.75, -0.55, 0.05 if s < 0 else 0.62, 1.15 if s < 0 else 1.75, 2.35, 3.25, 4.12):
            add_box(bm, (s * (BUS_W - 0.025), y, (BELT + HEAD) / 2), (0.05, 0.085, HEAD - BELT), TRIM)

    def cap(y, bulge, levels, m, inset=0.0):
        """A rounded front or rear: plan curve from side to side at several heights (z, how far it leans in)."""
        rows = []
        for z, lean in levels:
            row = []
            for k in range(13):
                a = math.pi * k / 12
                c = math.cos(a)
                x = (BUS_W - inset) * math.copysign(abs(c) ** 0.45, c)
                row.append((x, y + math.copysign(1, y) * (bulge * math.sin(a) ** 0.55 - lean), z))
            rows.append(row)
        loft(bm, rows, m, cap=False, closed=False)

    # the face of a Yutong: one big pane from a low black sill to the roof, slanting lamps that run round the corners
    cap(-4.0, 0.30, ((0.30, 0.07), (0.42, 0.0), (0.86, 0.0)), GREEN)
    cap(-4.0, 0.30, ((0.86, -0.012), (1.02, -0.012)), TRIM)
    cap(-4.0, 0.30, ((HEAD + 0.06, 0.148), (2.52, 0.17)), TRIM)

    def wrap(y, bulge, lift, a0, a1, low, high, m, steps=8):
        """A strip of the rounded end between two angles (0 = the side of the bus, 90 = its middle), `low` and `high` give its edges."""
        for s in (-1, 1):
            rows = []
            for k in range(steps + 1):
                t = k / steps
                a = math.radians(a0 + (a1 - a0) * t)
                x = s * (BUS_W * math.cos(a) ** 0.45 + lift * math.cos(a))
                yy = y + math.copysign(1, y) * (bulge * math.sin(a) ** 0.55 + lift * math.sin(a))
                rows.append([bm.verts.new((x, yy, z)) for z in (low(t), high(t))])
            for p, q in zip(rows, rows[1:]):
                f = bm.faces.new((p[0], q[0], q[1], p[1]))
                f.material_index = m
                f.normal_update()
                if f.normal.y * y < 0 or (abs(f.normal.y) < 0.2 and f.normal.x * s < 0):
                    f.normal_flip()

    wrap(-4.0, 0.30, 0.012, 4, 58, lambda t: 0.62 + 0.02 * t, lambda t: 0.93 - 0.13 * t, HEADL)                # lamps
    wrap(-4.0, 0.30, 0.022, 4, 58, lambda t: 0.93 - 0.13 * t, lambda t: 0.955 - 0.13 * t, METAL)               # a bright brow over them
    wrap(-4.0, 0.30, 0.016, 10, 50, lambda t: 0.44, lambda t: 0.53, TRIM)                                       # fog lamp recesses
    wrap(4.12, 0.18, 0.012, 6, 30, lambda t: 0.62, lambda t: 1.36, TRIM, 4)                                     # upright tail lamps
    cap(4.12, 0.18, ((0.32, 0.05), (0.45, 0.0), (1.02, 0.0)), GREEN)
    cap(4.12, 0.18, ((1.02, 0.0), (1.45, 0.0)), GREEN)
    cap(4.12, 0.18, ((HEAD, 0.03), (2.52, 0.05)), TRIM)
    # bumpers, lamps, plates
    add_box(bm, (0, -4.27, 0.40), (1.96, 0.12, 0.17), TRIM, 0.03)
    add_box(bm, (0, 4.28, 0.42), (1.96, 0.10, 0.17), TRIM, 0.03)
    for s in (-1, 1):
        add_box(bm, (s * 0.93, 4.268, 0.98), (0.17, 0.06, 0.66), TAIL, 0.02)
        add_cyl(bm, (s * 0.90, -4.285, 0.485), 0.035, 0.03, "Y", 10, METAL)
        # wipers rest on the sill, a lime swoosh runs up to the rear wheels
        add_box(bm, (s * 0.42, -4.318, 1.10), (0.74, 0.014, 0.022), TRIM, 0, Matrix.Rotation(math.radians(s * -7), 4, "Y"))
        for a, b, c, d in ((0.9, 1.35, 3.1, 3.55), (1.75, 1.95, 3.75, 3.95)):
            plate(bm, (s * (BUS_W + 0.004), [(a, 1.03), (b, 1.03), (d, BELT + 0.0), (c, BELT + 0.0)]), 0.003, LIME)
        plate(bm, (s * (BUS_W + 0.004), [(-3.0 if s < 0 else -3.9, 0.98), (-3.0 if s < 0 else -3.9, 1.03), (4.1 if s > 0 else 0.0, 1.03), (4.1 if s > 0 else 0.0, 0.98)]), 0.003, LIME)
        # mirrors on long arms
        add_cyl(bm, (s * 1.24, -4.22, 2.30), 0.018, 0.34, "X", 8, TRIM)
        add_box(bm, (s * 1.38, -4.24, 2.08), (0.20, 0.08, 0.40), TRIM, 0.03)
    for y, z in ((-4.315, 0.56), (4.315, 0.62)):
        add_box(bm, (0, y, z), (0.52, 0.02, 0.115), WHITE)
    add_box(bm, (0, -4.305, 0.79), (0.95, 0.02, 0.022), METAL)
    add_box(bm, (0, -4.302, 0.71), (0.80, 0.02, 0.06), TRIM)
    for k in range(7):                                      # the louvres of the engine at the back
        add_box(bm, (0, 4.298, 0.80 + 0.075 * k), (1.40, 0.02, 0.035), TRIM)
    STATION["bus_signs"](H, col, BUS_HALF, BUS_W)
    # floor, seats, rails, the driver's place
    add_box(bm, (0, 0.05, FLOOR - 0.03), (2.18, 8.2, 0.06), PLASTIC)
    add_box(bm, (0, -3.96, 0.86), (2.02, 0.34, 0.66), PLASTIC, 0.05)
    torus(bm, (0.36, -3.665, 1.23), 0.19, 0.016, TRIM, Matrix.Rotation(math.radians(22), 4, "X"))
    add_cyl(bm, (0.36, -3.74, 1.05), 0.03, 0.40, "Z", 8, TRIM, rot=Matrix.Rotation(math.radians(22), 4, "X"))
    add_box(bm, (0.36, -2.93, 0.80), (0.48, 0.46, 0.12), SEAT, 0.04)
    add_box(bm, (0.36, -2.72, 1.18), (0.46, 0.10, 0.70), SEAT, 0.04)
    add_box(bm, (0.52, -2.55, 1.0), (1.1, 0.04, 0.9), PLASTIC)
    for s, xs in ((1, (0.86, 0.42)), (-1, (-0.86,))):
        for y in (-1.7, -0.85, 0.0, 0.85, 1.75, 2.6, 3.45):
            if s < 0 and -0.5 < y < 1.5:
                continue
            for x in xs:
                add_box(bm, (x, y, 0.98), (0.42, 0.42, 0.09), SEAT, 0.03, segments=1)
                add_box(bm, (x, y + 0.22, 1.32), (0.42, 0.08, 0.62), SEAT, 0.03, segments=1)
                add_box(bm, (x, y + 0.02, 0.74), (0.06, 0.30, 0.38), TRIM)
    for x, y in ((-0.45, -2.9), (-0.45, -0.1), (-0.45, 1.3), (0.15, -0.4), (0.15, 1.3)):
        add_cyl(bm, (x, y, 1.45), 0.018, 1.8, "Z", 8, YELLOW)
    for x in (-0.45, 0.15):
        add_cyl(bm, (x, 0.4, 2.2), 0.016, 6.4, "Y", 8, YELLOW)
    new_object("Npc_Bus", bm, ["BusGreen", "HullWhite", "CarTrim", "NpcHeadlight", "NpcTaillight", "CarPlastic", "BusSeat", "BusLime", "MetalLight", "TaxiYellow"], col, 40)

    bm = bmesh.new()                                        # roof and glass
    PAINT, GLASS, GREY = range(3)
    rows = []
    for y, k in ((-4.17, 0.93), (-4.0, 1.0), (4.1, 1.0), (4.24, 0.95)):
        shape = [(-BUS_W, 2.52), (-1.13, 2.66), (-1.03, 2.79), (-0.80, 2.86), (0.80, 2.86), (1.03, 2.79), (1.13, 2.66), (BUS_W, 2.52)]
        rows.append([(x * k, y, 2.52 + (z - 2.52) * (1.0 if k == 1.0 else 0.75)) for x, z in shape])
    loft(bm, rows, PAINT)
    add_box(bm, (0, 1.6, 2.96), (1.55, 2.5, 0.24), PAINT, 0.09)              # the air conditioner
    add_box(bm, (0, -1.6, 2.95), (1.70, 2.9, 0.22), PAINT, 0.09)             # the batteries
    for k in range(6):
        add_box(bm, (0, 0.75 + 0.34 * k, 3.085), (1.0, 0.16, 0.02), GREY)
    for s in (-1, 1):
        for a, b in ((-3.95, -0.0), (0.0, 4.08)) if s > 0 else ((DOORS[0][1], DOORS[1][0]), (DOORS[1][1], 4.08)):
            add_box(bm, (s * (BUS_W - 0.03), (a + b) / 2, (BELT + HEAD) / 2), (0.012, b - a, HEAD - BELT), GLASS)

    def pane(y, bulge, low, high):
        rows = []
        for z, lean in (low, ((low[0] + high[0]) / 2, (low[1] + high[1]) / 2), high):
            row = []
            for k in range(13):
                a = math.pi * k / 12
                c = math.cos(a)
                row.append((BUS_W * 0.985 * math.copysign(abs(c) ** 0.45, c), y + math.copysign(1, y) * (bulge * math.sin(a) ** 0.55 - lean), z))
            rows.append(row)
        loft(bm, rows, GLASS, cap=False, closed=False)
    pane(-4.0, 0.29, (1.02, 0.0), (HEAD + 0.06, 0.142))
    pane(4.12, 0.17, (1.45, 0.0), (HEAD, 0.03))
    new_object("Npc_Bus_Cabin", bm, ["HullWhite", "NpcGlass", "MetalLight"], col, 40, recalc=True)

    for name, (a, b) in zip(("Npc_Bus_DoorF", "Npc_Bus_DoorR"), DOORS):
        bm = bmesh.new()                                    # two leaves in one frame; the origin is the middle of the sill
        w, z0, z1 = b - a, 0.36, HEAD
        for y in (-w / 2 + 0.03, 0.0, w / 2 - 0.03):
            add_box(bm, (0, y, (z0 + z1) / 2), (0.045, 0.06, z1 - z0), 0)
        for z in (z0 + 0.04, 1.0, z1 - 0.04):
            add_box(bm, (0, 0, z), (0.045, w, 0.08), 0)
        add_box(bm, (0, 0, (z0 + z1) / 2), (0.012, w - 0.05, z1 - z0 - 0.05), 1)
        new_object(name, bm, ["CarTrim", "NpcGlass"], col, 35)


def bus_stop(H, col):
    new_object, add_box, add_cyl, loft = (H[k] for k in ("new_object", "add_box", "add_cyl", "loft"))
    bm = bmesh.new()                                        # open towards -Y
    METAL, GREEN, GLASS, WOOD, WHITE, GLOW = range(6)
    for x in (-2.4, 0.0, 2.4):
        add_box(bm, (x, 0.62, 1.22), (0.08, 0.08, 2.44), METAL, 0.01)
    rows = []
    for x in (-2.75, 2.75):                                 # a curved roof
        up = [(x, -0.95 + 1.8 * k / 8, 2.44 + 0.20 * math.sin(math.pi * (0.15 + 0.6 * k / 8))) for k in range(9)]
        rows.append(up + [(px, py, pz - 0.06) for px, py, pz in reversed(up)])
    loft(bm, rows, GREEN)
    for x in (-1.2, 1.2):
        add_box(bm, (x, 0.62, 1.30), (2.3, 0.02, 1.95), GLASS)
    add_box(bm, (-2.4, 0.05, 1.30), (0.02, 1.05, 1.95), GLASS)
    add_box(bm, (2.4, 0.0, 1.25), (0.16, 1.15, 2.05), METAL, 0.02)      # the poster case
    for s in (-1, 1):
        add_box(bm, (2.4 + s * 0.085, 0.0, 1.28), (0.012, 0.98, 1.78), GLOW)
    add_box(bm, (-0.5, 0.36, 0.46), (3.0, 0.40, 0.05), WOOD, 0.01)
    for x in (-1.7, 0.7):
        add_box(bm, (x, 0.36, 0.22), (0.06, 0.34, 0.44), METAL)
    add_cyl(bm, (3.5, -0.55, 1.5), 0.04, 3.0, "Z", 10, METAL)
    add_box(bm, (3.5, -0.55, 2.70), (0.70, 0.06, 0.70), GREEN, 0.03)
    text(bm, "A", (3.5, -0.585, 2.70), 0.62, WHITE, col, 0.006)
    text(bm, "A", (3.5, -0.515, 2.70), 0.62, WHITE, col, 0.006, 180)
    add_box(bm, (3.5, -0.55, 1.75), (0.42, 0.04, 0.55), WHITE, 0.01)
    text(bm, "AVTOBUS", (-0.2, -0.97, 2.56), 0.20, WHITE, col, 0.006)
    new_object("BusStop", bm, ["Metal", "SignGreen", "GlassRail", "Wood", "PlasterWhite", "SignWarm"], col, 35)


# ================================================================ on the water
def hull(H, bm, stations, m_side, m_low, m_deck):
    """Stations (y, half beam, keel z, chine z, sheer z), bow first; the deck closes the top."""
    rows = []
    for y, w, keel, chine, sheer in stations:
        rows.append([bm.verts.new(p) for p in ((0, y, keel), (w * 0.80, y, chine), (w, y, (chine + sheer) / 2 + 0.03), (w * 1.02, y, sheer),
                                               (-w * 1.02, y, sheer), (-w, y, (chine + sheer) / 2 + 0.03), (-w * 0.80, y, chine))])
    marks = (m_low, m_side, m_side, m_deck, m_side, m_side, m_low)
    for a, b in zip(rows, rows[1:]):
        for i in range(7):
            f = bm.faces.new((a[i], a[(i + 1) % 7], b[(i + 1) % 7], b[i]))
            f.material_index = marks[i]
    bm.faces.new(rows[0]).material_index = m_side
    bm.faces.new(list(reversed(rows[-1]))).material_index = m_side


def boats(H, col):
    new_object, add_box, add_cyl, loft = (H[k] for k in ("new_object", "add_box", "add_cyl", "loft"))
    RX = lambda d: Matrix.Rotation(math.radians(d), 4, "X")
    RY = lambda d: Matrix.Rotation(math.radians(d), 4, "Y")

    bm = bmesh.new()                                        # a little river ship: low enough for the stone bridges
    WHITE, BLUE, WOOD, METAL, GLASS, RED, SEAT, GLOW, DARK = range(9)
    hull(H, bm, [(-4.6, 0.06, 0.10, 0.45, 0.78), (-4.1, 0.55, -0.25, 0.10, 0.70), (-3.2, 0.98, -0.42, -0.10, 0.62), (-1.8, 1.17, -0.46, -0.16, 0.56),
                 (1.5, 1.20, -0.46, -0.16, 0.54), (3.4, 1.16, -0.42, -0.14, 0.56), (4.2, 1.06, -0.30, -0.06, 0.60)], WHITE, BLUE, WOOD)
    for s in (-1, 1):
        for a, b in (((-4.05, 0.57, 0.52), (-3.2, 1.0, 0.45)), ((-3.2, 1.0, 0.45), (-1.8, 1.195, 0.40)), ((-1.8, 1.195, 0.40), (3.4, 1.19, 0.38))):
            p, q = Vector((s * a[1], a[0], a[2])), Vector((s * b[1], b[0], b[2]))
            turn = (q - p).to_track_quat("Y", "Z").to_matrix().to_4x4()
            add_box(bm, (p + q) / 2, (0.05, (q - p).length + 0.02, 0.09), BLUE, 0, turn)
        for y in (-1.5, 0.0, 1.5, 3.0):
            add_cyl(bm, (s * 1.08, y, 1.10), 0.022, 1.16, "Z", 8, METAL)
        for z in (0.80, 1.02):
            add_cyl(bm, (s * 1.10, 0.85, z), 0.014, 4.9, "Y", 8, METAL)
        for y in (-0.7, 2.2):
            torus(bm, (s * 1.15, y, 0.88), 0.20, 0.045, RED, RY(90), 18, 8)
    add_box(bm, (0, 0.85, 1.74), (2.36, 5.3, 0.09), WHITE, 0.03)
    add_box(bm, (0, 0.85, 1.69), (2.42, 5.36, 0.04), BLUE)
    for y in (-0.8, 1.0, 2.8):
        add_box(bm, (0, y, 1.665), (0.6, 0.12, 0.02), GLOW)
    for y in (-0.55, 0.45, 1.45, 2.45):
        for s in (-1, 1):
            add_box(bm, (s * 0.60, y, 0.80), (0.72, 0.36, 0.06), SEAT, 0.02)
            add_box(bm, (s * 0.60, y + 0.19, 1.05), (0.72, 0.05, 0.44), SEAT, 0.02)
            add_box(bm, (s * 0.60, y, 0.67), (0.60, 0.06, 0.24), DARK)
    add_box(bm, (0.32, -2.15, 0.86), (0.95, 0.50, 0.60), WHITE, 0.06)            # the helm
    torus(bm, (0.36, -1.80, 1.20), 0.19, 0.016, DARK, RX(22))
    add_cyl(bm, (0.36, -1.94, 1.08), 0.03, 0.34, "Y", 8, DARK, rot=RX(35))
    add_box(bm, (0, -2.42, 1.33), (1.9, 0.03, 0.66), GLASS, 0, RX(-14))
    for s in (-1, 1):
        add_box(bm, (s * 0.97, -2.40, 1.32), (0.04, 0.05, 0.72), METAL, 0, RX(-14))
    add_box(bm, (0.36, -1.20, 0.68), (0.44, 0.40, 0.24), SEAT, 0.04)
    for s in (-1, 1):                                       # bow rail
        add_cyl(bm, (s * 0.50, -3.45, 1.0), 0.015, 0.75, "Z", 8, METAL)
    add_cyl(bm, (0, -3.45, 1.36), 0.015, 1.0, "X", 8, METAL)
    add_cyl(bm, (0, 4.05, 1.15), 0.018, 1.15, "Z", 8, METAL)
    add_box(bm, (0, 4.32, 1.55), (0.012, 0.50, 0.30), BLUE)
    for s in (-1, 1):
        text(bm, "ANHOR", (s * 1.215, 1.0, 0.16), 0.26, BLUE, col, 0.004, 90 * s)
    new_object("Boat_Ship", bm, ["HullWhite", "HullBlue", "Wood", "MetalLight", "NpcGlass", "HullRed", "BusSeat", "LampGlow", "HullDark"], col, 35)

    bm = bmesh.new()                                        # an open motorboat
    WHITE, RED, DARK, METAL, GLASS, SEAT = range(6)
    hull(H, bm, [(-2.7, 0.05, 0.22, 0.42, 0.58), (-2.3, 0.42, -0.08, 0.20, 0.56), (-1.5, 0.76, -0.26, 0.04, 0.53), (-0.3, 0.92, -0.30, -0.04, 0.50),
                 (1.6, 0.94, -0.28, -0.04, 0.47), (2.4, 0.88, -0.22, 0.0, 0.46)], RED, WHITE, WHITE)
    for s in (-1, 1):
        add_box(bm, (s * 0.86, 0.75, 0.52), (0.16, 3.2, 0.14), WHITE, 0.04)
    add_box(bm, (0, 0.95, 0.485), (1.50, 2.70, 0.02), DARK)
    add_box(bm, (0, -0.72, 0.62), (1.55, 0.42, 0.28), WHITE, 0.08)
    for k in range(7):                                      # curved windscreen
        a = math.radians(-60 + 20 * k)
        add_box(bm, (0.80 * math.sin(a), -0.52 - 0.42 * math.cos(a), 0.92), (0.30, 0.02, 0.40), GLASS, 0,
                Matrix.Rotation(a, 4, "Z") @ RX(-32))
    torus(bm, (0.36, -0.40, 1.0), 0.19, 0.016, DARK, RX(22))
    add_cyl(bm, (0.36, -0.52, 0.86), 0.025, 0.36, "Y", 8, DARK, rot=RX(40))
    for x in (0.38, -0.38):
        add_box(bm, (x, 0.30, 0.62), (0.46, 0.46, 0.18), SEAT, 0.05)
        add_box(bm, (x, 0.54, 0.86), (0.46, 0.12, 0.46), SEAT, 0.05)
    add_box(bm, (0, 1.65, 0.62), (1.40, 0.48, 0.18), SEAT, 0.05)
    add_box(bm, (0, 1.93, 0.82), (1.40, 0.12, 0.36), SEAT, 0.05)
    add_box(bm, (0, 2.62, 0.72), (0.36, 0.46, 0.44), DARK, 0.08)                 # outboard motor
    add_box(bm, (0, 2.62, 0.20), (0.14, 0.24, 0.90), DARK, 0.04)
    for s in (-1, 1):
        add_cyl(bm, (s * 0.50, -1.90, 0.70), 0.013, 0.86, "Y", 8, METAL, rot=Matrix.Rotation(math.radians(-s * 23), 4, "Z"))
        for x, y in ((0.655, -1.53), (0.345, -2.27)):
            add_cyl(bm, (s * x, y, 0.61), 0.011, 0.18, "Z", 6, METAL)
    new_object("Boat_Motor", bm, ["HullWhite", "HullRed", "HullDark", "MetalLight", "NpcGlass", "CarSeatLeather"], col, 35)

    for name, body in (("JetSki_Blue", "HullBlue"), ("JetSki_Red", "HullRed")):
        bm = bmesh.new()
        BODY, WHITE, DARK, SEAT, METAL = range(5)
        hull(H, bm, [(-1.62, 0.05, 0.14, 0.26, 0.36), (-1.35, 0.32, -0.04, 0.14, 0.36), (-0.75, 0.52, -0.16, 0.04, 0.33), (0.3, 0.56, -0.18, 0.0, 0.29),
                     (1.35, 0.54, -0.14, 0.02, 0.29)], WHITE, DARK, DARK)
        loft(bm, [[(sx * w, y, z) for sx, z in ((-1, z0), (-0.92, (z0 + z1) / 2), (-0.55, z1), (0.55, z1), (0.92, (z0 + z1) / 2), (1, z0))]
                  for y, w, z0, z1 in ((-1.45, 0.16, 0.33, 0.42), (-1.1, 0.34, 0.31, 0.58), (-0.72, 0.36, 0.30, 0.76), (-0.45, 0.30, 0.30, 0.84), (-0.28, 0.22, 0.30, 0.78))], BODY)
        loft(bm, [[(sx * w, y, z) for sx, z in ((-1, 0.28), (-0.95, z1 - 0.10), (-0.62, z1), (0.62, z1), (0.95, z1 - 0.10), (1, 0.28))]
                  for y, w, z1 in ((-0.30, 0.17, 0.74), (0.0, 0.18, 0.70), (0.45, 0.20, 0.71), (0.85, 0.22, 0.78), (1.18, 0.18, 0.74), (1.25, 0.14, 0.60))], SEAT)
        for s in (-1, 1):
            add_box(bm, (s * 0.50, 0.35, 0.36), (0.10, 1.9, 0.16), BODY, 0.04)
            add_cyl(bm, (s * 0.24, -0.42, 1.0), 0.018, 0.34, "X", 8, DARK)
            add_cyl(bm, (s * 0.36, -0.42, 1.0), 0.026, 0.14, "X", 8, SEAT)
            add_box(bm, (s * 0.31, -0.78, 0.80), (0.13, 0.05, 0.10), DARK, 0.02)
        add_box(bm, (0, -0.44, 0.92), (0.16, 0.12, 0.20), DARK, 0.03)
        add_box(bm, (0, -0.62, 0.95), (0.44, 0.02, 0.17), METAL, 0, RX(-40))
        new_object(name, bm, [body, "HullWhite", "HullDark", "CarSeatLeather", "NpcGlass"], col, 35)


# ================================================================ the tuning centre
def tuning(H, col):
    """Three open bays and a show room; opens towards -Y. The drive-in bays are 5.6 m wide with middles at x = -9.4, -3.4 and 2.6."""
    new_object, add_box, add_cyl, loft = (H[k] for k in ("new_object", "add_box", "add_cyl", "loft"))
    bm = bmesh.new()
    WALL, DARK, RED, FLOOR_, GLASS, BLUE, METAL, TIRE, RIM, LAMP, YELLOW, NRED = range(12)
    x0, x1, front, back, top = -12.5, 12.5, 3.0, 15.0, 5.2
    mid, deep = (front + back) / 2, back - front
    add_box(bm, (0, mid, 0.01), (x1 - x0, deep, 0.03), FLOOR_)
    add_box(bm, (0, back, top / 2), (x1 - x0, 0.3, top), WALL)
    for x in (x0, 5.6, x1):
        add_box(bm, (x, mid, top / 2), (0.3, deep, top), WALL)
    for x in (-6.4, -0.4):
        add_box(bm, (x, front + 0.3, 2.0), (0.40, 0.6, 4.0), DARK)
    add_box(bm, (0, mid, top + 0.12), (x1 - x0 + 0.6, deep + 0.6, 0.24), DARK)
    add_box(bm, (0, front - 0.10, 4.75), (x1 - x0 + 0.5, 0.5, 1.5), DARK, 0.04)
    for z in (4.02, 5.46):
        add_box(bm, (0, front - 0.38, z), (x1 - x0 + 0.5, 0.06, 0.05), NRED if z < 5 else BLUE)
    text(bm, "TUNING CENTER", (-2.6, front - 0.38, 4.75), 1.15, 12, col, 0.05)
    text(bm, "TAXI EMPIRE", (9.1, front - 0.38, 4.75), 0.55, BLUE, col, 0.04)
    # rolled-up shutters, zebra on the sill
    for x in (-9.4, -3.4, 2.6):
        add_cyl(bm, (x, front + 0.35, 3.85), 0.22, 5.5, "X", 14, METAL)
        for k in range(8):
            add_box(bm, (x - 2.45 + 0.7 * k, front + 0.12, 0.035), (0.34, 0.22, 0.012), YELLOW, 0, Matrix.Rotation(0.6, 4, "Z"))
        for s in (-1, 1):                                   # strip lights along each bay
            add_box(bm, (x + s * 1.7, mid, top - 0.06), (0.16, 8.5, 0.06), LAMP)
        text(bm, {-9.4: "1", -3.4: "2", 2.6: "3"}[x], (x, back - 0.17, 3.9), 1.0, RED, col, 0.02)
    # bay 1: a two-post lift; bay 2: a turntable with a light ring; bay 3: the paint booth
    for s in (-1, 1):
        add_box(bm, (-9.4 + s * 1.65, 9.0, 1.7), (0.30, 0.34, 3.4), RED, 0.03)
        add_box(bm, (-9.4 + s * 1.65, 9.0, 0.05), (0.62, 0.70, 0.05), DARK)
        for t in (-1, 1):
            add_box(bm, (-9.4 + s * 1.25, 9.0 + t * 0.55, 0.10), (0.12, 1.15, 0.08), DARK, 0.01, Matrix.Rotation(s * t * 0.5, 4, "Z"))
    add_box(bm, (-9.4, 9.0, 3.45), (3.6, 0.30, 0.16), RED, 0.02)
    add_cyl(bm, (-3.4, 8.6, 0.035), 2.65, 0.03, "Z", 48, METAL)
    torus(bm, (-3.4, 8.6, 0.05), 2.68, 0.035, BLUE, None, 48, 6)
    for s in (-1, 1):
        for y in (5.0, 8.5, 12.0):
            add_box(bm, (2.6 + s * 2.72, y, 1.9), (0.05, 0.16, 2.6), LAMP)
        add_box(bm, (2.6 + s * 2.78, 8.5, 1.9), (0.03, 9.5, 3.2), METAL)
    # the back wall: red tool chests, a bench, shelves with wheels, spoilers on hooks
    for x in (-11.2, -7.6, -5.2, -1.6):
        add_box(bm, (x, back - 0.55, 0.62), (1.15, 0.62, 1.16), RED, 0.03)
        for k in range(5):
            add_box(bm, (x, back - 0.875, 0.24 + 0.20 * k), (1.0, 0.02, 0.03), METAL)
        add_box(bm, (x, back - 0.55, 1.23), (1.2, 0.66, 0.05), DARK)
    add_box(bm, (2.6, back - 0.6, 0.9), (3.6, 0.8, 0.08), METAL)
    for x in (0.95, 4.25):
        add_box(bm, (x, back - 0.6, 0.45), (0.08, 0.7, 0.9), DARK)
    for k in range(5):
        add_cyl(bm, (1.2 + 0.7 * k, back - 0.55, 1.10), 0.12, 0.30, "Z", 12, (RED, BLUE, YELLOW, METAL, NRED)[k])

    def wheel(at, r=0.33):
        add_cyl(bm, at, r, 0.22, "Y", 22, TIRE)
        add_cyl(bm, Vector(at) + Vector((0, -0.10, 0)), r * 0.70, 0.05, "Y", 22, RIM)
        for q in range(5):
            rot = Matrix.Rotation(2 * math.pi * q / 5, 4, "Y")
            add_box(bm, Vector(at) + rot @ Vector((0, -0.135, r * 0.34)), (0.07, 0.03, r * 0.6), DARK, 0, rot)
    for x in (-9.4, -3.4):
        for z in (2.05, 2.90):
            add_box(bm, (x, back - 0.40, z - 0.36), (3.4, 0.42, 0.05), METAL)
            for k in range(4):
                wheel((x - 1.2 + 0.8 * k, back - 0.42, z))
    # the show room behind glass: a counter, rims on stands, a sofa
    add_box(bm, (9.05, front + 0.10, 2.0), (6.6, 0.05, 3.9), GLASS)
    for x in (5.95, 8.0, 10.1, 12.2):
        add_box(bm, (x, front + 0.08, 2.0), (0.10, 0.12, 4.0), DARK)
    add_box(bm, (9.1, 11.5, 0.55), (4.2, 0.7, 1.1), RED, 0.05)
    add_box(bm, (9.1, 11.5, 1.12), (4.4, 0.85, 0.06), DARK)
    for k in range(4):
        add_cyl(bm, (6.9 + 1.45 * k, 5.4, 0.35), 0.20, 0.7, "Z", 14, DARK)
        wheel((6.9 + 1.45 * k, 5.4, 1.10), 0.36)
    for y in (6.0, 10.0):
        add_box(bm, (9.05, y, top - 0.06), (5.0, 0.16, 0.06), LAMP)
    text(bm, "GT SPORT TURBO", (9.05, back - 0.17, 2.9), 0.6, NRED, col, 0.03)
    # outside: flags of tyres and a price pole
    for x, n in ((-13.6, 4), (13.6, 3)):
        for k in range(n):
            torus(bm, (x, 2.2, 0.13 + 0.24 * k), 0.24, 0.115, TIRE, None, 20, 8)
    add_box(bm, (-17.5, -19, 3.6), (0.32, 0.32, 7.2), METAL)
    add_box(bm, (-17.5, -19, 6.0), (3.4, 0.4, 2.3), DARK, 0.05)
    text(bm, "TUNING", (-17.5, -19.22, 6.35), 0.72, NRED, col, 0.03)
    text(bm, "CENTER", (-17.5, -19.22, 5.60), 0.60, BLUE, col, 0.03)
    text(bm, "TUNING", (-17.5, -18.78, 6.35), 0.72, NRED, col, 0.03, 180)
    text(bm, "CENTER", (-17.5, -18.78, 5.60), 0.60, BLUE, col, 0.03, 180)
    new_object("TuningCentre", bm, ["PlasterWhite", "CarTrim", "ShopRed", "ShopFloor", "GlassRail", "NeonBlue", "MetalLight", "CarTire", "CarRim", "LampGlow",
                                    "TaxiYellow", "NeonRed", "HullWhite"], col, 35)


# ================================================================ the fields
def farm(H, col):
    new_object, add_box, add_cyl, loft = (H[k] for k in ("new_object", "add_box", "add_cyl", "loft"))
    import random
    for kind, (name, height, wide, rows, across) in enumerate((("Crop_Wheat", 1.0, 1.35, 8, 6), ("Crop_Maize", 2.2, 1.6, 5, 5), ("Crop_Sunflower", 1.75, 1.6, 5, 5))):
        rnd = random.Random(kind)
        bm = bmesh.new()
        uv = bm.loops.layers.uv.verify()
        for r in range(rows):
            for k in range(across):
                x = -4 + 8 * (k + 0.5) / across + rnd.uniform(-0.12, 0.12)
                y = -4 + 8 * (r + 0.5) / rows + rnd.uniform(-0.15, 0.15)
                a, h = rnd.uniform(-0.35, 0.35), height * rnd.uniform(0.9, 1.1)
                d = Vector((math.cos(a), math.sin(a), 0)) * (wide * 0.58)
                c, lean = Vector((x, y, -0.06)), Vector((0, rnd.uniform(-0.10, 0.10), h))
                f = bm.faces.new([bm.verts.new(p) for p in (c - d, c + d, c + d + lean, c - d + lean)])
                u0, u1 = kind / 3 + 0.004, (kind + 1) / 3 - 0.004
                if rnd.random() < 0.5:
                    u0, u1 = u1, u0
                for loop, q in zip(f.loops, ((u0, 0.004), (u1, 0.004), (u1, 0.996), (u0, 0.996))):
                    loop[uv].uv = q
        new_object(name, bm, ["Crops"], col, 60, recalc=False, keep_uv=(0,))
    bm = bmesh.new()
    add_cyl(bm, (0, 0, 0.62), 0.65, 1.25, "X", 22, 0)
    new_object("HayBale", bm, ["Hay"], col, 35)

    bm = bmesh.new()                                        # a red barn, doors towards -Y
    RED_, WHITE, ROOF, DARK = range(4)
    w, d, eave, ridge = 5.0, 7.0, 4.0, 7.4
    prof = [(-w, 0), (w, 0), (w, eave), (w * 0.62, eave + 2.0), (0, ridge), (-w * 0.62, eave + 2.0), (-w, eave)]
    loft(bm, [[(x, y, z) for x, z in prof] for y in (-d, d)], RED_)
    for a, b in ((prof[2], prof[3]), (prof[3], prof[4]), (prof[4], prof[5]), (prof[5], prof[6])):
        p, q = Vector((a[0], 0, a[1])), Vector((b[0], 0, b[1]))
        n = Vector((0, 1, 0)).cross(q - p).normalized()
        n = n if n.z > 0 else -n
        ext = (q - p).normalized() * 0.22
        loft(bm, [[v + Vector((0, y, 0)) for v in (p - ext, q + ext, q + ext + n * 0.14, p - ext + n * 0.14)] for y in (-d - 0.45, d + 0.45)], ROOF)
    add_box(bm, (0, -d - 0.03, 1.7), (3.6, 0.08, 3.4), DARK)
    for s in (-1, 1):
        add_box(bm, (s * 0.92, -d - 0.09, 1.7), (1.75, 0.08, 3.4), RED_)
        for z in (0.1, 3.35):
            add_box(bm, (s * 0.92, -d - 0.15, z), (1.75, 0.05, 0.16), WHITE)
        for x in (0.10, 1.74):
            add_box(bm, (s * x, -d - 0.15, 1.72), (0.14, 0.05, 3.3), WHITE)
        add_box(bm, (s * 0.92, -d - 0.15, 1.72), (0.14, 0.05, 3.55), WHITE, 0, Matrix.Rotation(s * 0.46, 4, "Y"))
        for z in (0.0, 1.0):
            add_box(bm, (s * w, 0, 0.12 + z * (eave - 0.1)), (0.12, 2 * d, 0.22), WHITE)
    add_box(bm, (0, -d - 0.06, 5.0), (1.5, 0.08, 1.4), DARK)
    for z in (4.3, 5.7):
        add_box(bm, (0, -d - 0.12, z), (1.7, 0.06, 0.14), WHITE)
    for x in (-0.8, 0.8):
        add_box(bm, (x, -d - 0.12, 5.0), (0.14, 0.06, 1.5), WHITE)
    new_object("Barn", bm, ["BarnRed", "PlasterWhite", "RoofTile", "CanvasDark"], col, 30)

    bm = bmesh.new()                                        # a grain silo
    add_cyl(bm, (0, 0, 4.0), 1.9, 8.0, "Z", 28, 0)
    add_cyl(bm, (0, 0, 8.7), 2.0, 1.4, "Z", 28, 0, 0.25)
    for k in range(8):
        torus(bm, (0, 0, 0.6 + k), 1.91, 0.035, 0, None, 28, 3)
    new_object("Silo", bm, ["MetalLight"], col, 35)


def build(H, col):
    bus(H, col)
    bus_stop(H, col)
    boats(H, col)
    tuning(H, col)
    farm(H, col)
