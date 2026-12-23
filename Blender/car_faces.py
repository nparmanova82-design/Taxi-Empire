"""Faces of the dealership cars: the headlamps, grilles, intakes and tail lamps that make a Gentra look like a Gentra.

Each shape is drawn flat, as seen from straight ahead (or from behind, or from the side), and then projected onto
the finished body along the line of sight, lifted a few millimetres off the paint. That way a lamp follows the
curve of the nose and wraps round a corner just as the real one does, whatever the body mesh looks like.

Front and rear canvases: x runs from the centre line (0) to the side of the body (1, half the width), t from the
bottom of the bumper (0) to the top of the nose, or of the boot / tailgate (1). The side canvas is in metres:
y along the car (front axle at -wb/2, front is -y), z up.

Used by build_real_cars.py; no logos or lettering are drawn.
"""
import math

import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree


# ------------------------------------------------------------------ flat geometry (lists of (x, z) points)
def area(poly):
    return 0.5 * sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(poly, poly[1:] + poly[:1]))


def ccw(poly):
    return poly if area(poly) >= 0 else list(reversed(poly))


def clip(subject, clipper):
    """Sutherland-Hodgman: the part of any polygon inside a convex counter-clockwise one."""
    out = list(subject)
    n = len(clipper)
    for i in range(n):
        a, b = clipper[i], clipper[(i + 1) % n]
        inside = lambda p: (b[0] - a[0]) * (p[1] - a[1]) - (b[1] - a[1]) * (p[0] - a[0]) >= 0

        def cross(p, q):
            dx1, dy1 = q[0] - p[0], q[1] - p[1]
            dx2, dy2 = b[0] - a[0], b[1] - a[1]
            den = dx1 * dy2 - dy1 * dx2
            if abs(den) < 1e-12:
                return q
            s = ((a[0] - p[0]) * dy2 - (a[1] - p[1]) * dx2) / den
            return (p[0] + s * dx1, p[1] + s * dy1)

        src, out = out, []
        if not src:
            break
        prev = src[-1]
        for cur in src:
            if inside(cur):
                if not inside(prev):
                    out.append(cross(prev, cur))
                out.append(cur)
            elif inside(prev):
                out.append(cross(prev, cur))
            prev = cur
    return out


def rect(x0, z0, x1, z1):
    return [(x0, z0), (x1, z0), (x1, z1), (x0, z1)]


def chaikin(poly, rounds=2):
    """Rounds the corners of a closed outline."""
    for _ in range(rounds):
        out = []
        for a, b in zip(poly, poly[1:] + poly[:1]):
            out += [(0.75 * a[0] + 0.25 * b[0], 0.75 * a[1] + 0.25 * b[1]), (0.25 * a[0] + 0.75 * b[0], 0.25 * a[1] + 0.75 * b[1])]
        poly = out
    return poly


def inset(poly, d):
    """Moves every edge of the outline inwards by d (outwards when d < 0)."""
    poly = ccw(poly)
    n = len(poly)
    out = []
    for i in range(n):
        p0, p1, p2 = Vector(poly[i - 1]), Vector(poly[i]), Vector(poly[(i + 1) % n])
        e1, e2 = (p1 - p0), (p2 - p1)
        if e1.length < 1e-9 or e2.length < 1e-9:
            continue
        n1 = Vector((-e1.y, e1.x)).normalized()
        n2 = Vector((-e2.y, e2.x)).normalized()
        m = n1 + n2
        if m.length < 1e-6:
            m = n1
        m.normalize()
        k = d / max(0.35, m.dot(n1))
        q = p1 + m * k
        out.append((q.x, q.y))
    return out


def circle(cx, cz, r, n=20, rz=None):
    rz = r if rz is None else rz
    return [(cx + r * math.cos(2 * math.pi * i / n), cz + rz * math.sin(2 * math.pi * i / n)) for i in range(n)]


def strip(points, width):
    """An outline around a polyline, width wide (ends square)."""
    pts = [Vector(p) for p in points]
    left, right = [], []
    for i, p in enumerate(pts):
        a = pts[max(0, i - 1)]
        b = pts[min(len(pts) - 1, i + 1)]
        t = (b - a).normalized()
        nrm = Vector((-t.y, t.x))
        if 0 < i < len(pts) - 1:
            t1, t2 = (p - pts[i - 1]).normalized(), (pts[i + 1] - p).normalized()
            n1, n2 = Vector((-t1.y, t1.x)), Vector((-t2.y, t2.x))
            nrm = (n1 + n2).normalized()
            nrm = nrm / max(0.4, nrm.dot(n1))
        left.append(p + nrm * width / 2)
        right.append(p - nrm * width / 2)
    return [(v.x, v.y) for v in left + list(reversed(right))]


def smooth_line(points, rounds=2):
    """Open polyline with rounded bends (ends stay put)."""
    for _ in range(rounds):
        out = [points[0]]
        for a, b in zip(points, points[1:]):
            out += [(0.75 * a[0] + 0.25 * b[0], 0.75 * a[1] + 0.25 * b[1]), (0.25 * a[0] + 0.75 * b[0], 0.25 * a[1] + 0.75 * b[1])]
        out.append(points[-1])
        points = out
    return points


def mirror(poly):
    return [(-x, z) for x, z in reversed(poly)]


def sym(half):
    """A centred outline from its left half, listed from the centre line round to the centre line."""
    half = list(half)
    return half + [(-x, z) for x, z in reversed(half) if abs(x) > 1e-6]


# ------------------------------------------------------------------ the canvas that stamps onto the body
class Canvas:
    def __init__(self, bm, tree, spec, view, mats):
        self.bm, self.tree, self.spec, self.view, self.mats = bm, tree, spec, view, mats
        st = spec["stations"]
        self.hw = spec["hw"]
        low = st[1][2]
        if view == "front":
            self.lo, self.hi = low, st[1][3] - 0.005
            self.ref, self.dir = st[0][0] + 0.15, 1.0
        elif view == "rear":
            self.lo, self.hi = low, spec["rear_top"]
            self.ref, self.dir = st[-1][0] - 0.15, -1.0
        else:
            self.lo, self.hi = 0.0, 1.0
        self.faces = 0

    # canvas -> metres in the plane of projection
    def m(self, poly):
        if self.view == "side":
            return [tuple(p) for p in poly]
        return [(x * self.hw, self.lo + t * (self.hi - self.lo)) for x, t in poly]

    def ray(self, a, b, side, yaw, pitch):
        if self.view == "side":
            d = Vector((-side, 0.0, -math.tan(math.radians(pitch))))
            origin = Vector((side * 3.0, a, b))
        else:
            d = Vector((-side * math.tan(math.radians(yaw)), self.dir, -math.tan(math.radians(pitch))))
            origin = Vector((a, self.ref, b))
        d.normalize()
        return origin - d * 3.0, d

    def stamp(self, poly, mat, lift=0.003, side=1, yaw=0.0, pitch=0.0, cell=None, metres=False):
        """Projects one flat outline (already placed on its side) onto the body."""
        poly = ccw(poly if metres else self.m(poly))
        if len(poly) < 3 or abs(area(poly)) < 1e-7:
            return
        xs, zs = [p[0] for p in poly], [p[1] for p in poly]
        x0, x1, z0, z1 = min(xs), max(xs), min(zs), max(zs)
        size = cell or max(0.012, min(0.035, min(x1 - x0, z1 - z0) / 2.5))
        nx, nz = max(1, math.ceil((x1 - x0) / size)), max(1, math.ceil((z1 - z0) / size))
        sx, sz = (x1 - x0) / nx, (z1 - z0) / nz
        index = self.mats[mat]
        for i in range(nx):
            for j in range(nz):
                piece = clip(poly, rect(x0 + i * sx, z0 + j * sz, x0 + (i + 1) * sx, z0 + (j + 1) * sz))
                if len(piece) < 3 or abs(area(piece)) < 1e-8:
                    continue
                self.put(piece, index, lift, side, yaw, pitch)

    def put(self, piece, index, lift, side, yaw, pitch):
        cos = []
        for a, b in piece:
            origin, d = self.ray(a, b, side, yaw, pitch)
            hit, normal, _, _ = self.tree.ray_cast(origin, d, 6.0)
            if hit is None:
                return
            if self.view == "side":
                if abs(hit.x) < self.hw - 0.3:
                    return
            elif (hit - origin).dot(d) - 3.0 > 0.6:  # flew past the face onto the bonnet, the boot lid or the glass
                return
            if normal.dot(d) > 0:
                normal = -normal
            co = hit + normal * lift
            if cos and (co - cos[-1]).length < 1e-6:
                continue
            cos.append(co)
        if len(cos) > 2 and (cos[0] - cos[-1]).length < 1e-6:
            cos.pop()
        if len(cos) < 3:
            return
        try:
            f = self.bm.faces.new([self.bm.verts.new(c) for c in cos])
        except ValueError:
            return
        f.material_index = index
        f.normal_update()
        if f.normal.dot(d) > 0:
            f.normal_flip()
        self.faces += 1

    def c(self, x, t, r, n=20):
        """A true circle of radius r metres around a canvas point, in canvas units."""
        return circle(x, t, r / self.hw, n, r / (self.hi - self.lo)) if self.view != "side" else circle(x, t, r, n)

    # -------------------------------------------------------------- drawing words
    def shape(self, poly, mat, layer=0, pair=True, yaw=0.0, pitch=0.0, rounds=0, cell=None):
        """A lamp-like outline on the left of the car (x > 0), mirrored to the right when pair is set."""
        if rounds:
            poly = chaikin(poly, rounds)
        flat = self.m(poly)
        lift = 0.003 + 0.0022 * layer
        self.stamp(flat, mat, lift, 1, yaw, pitch, cell, metres=True)
        if pair:
            if self.view == "side":
                self.stamp(flat, mat, lift, -1, yaw, pitch, cell, metres=True)
            else:
                self.stamp(mirror(flat), mat, lift, -1, yaw, pitch, cell, metres=True)

    def centre(self, half, mat, layer=0, rounds=0, pitch=0.0, cell=None):
        """A centred outline (grille, intake) from its left half."""
        poly = sym(half)
        if rounds:
            poly = chaikin(poly, rounds)
        self.stamp(self.m(poly), mat, 0.003 + 0.0022 * layer, 1, 0.0, pitch, cell, metres=True)

    def framed(self, half, frame, inner, width=0.018, layer=0, rounds=0, pattern=None, pitch=0.0, pair=False, yaw=0.0):
        """A grille: an outer rim in one material, the opening inside it in another, maybe with bars or a mesh.
        Centred (given by its left half) unless pair is set: then a whole outline on the left, mirrored to the right."""
        poly = list(half) if pair else sym(half)
        if rounds:
            poly = chaikin(poly, rounds)
        flat = self.m(poly)
        for side, outline in ([(1, flat), (-1, mirror(flat))] if pair else [(1, flat)]):
            self.stamp(outline, frame, 0.003 + 0.0022 * layer, side, yaw, pitch, metres=True)
            hole = inset(outline, width)
            self.stamp(hole, inner, 0.003 + 0.0022 * (layer + 1), side, yaw, pitch, metres=True)
            if pattern:
                self.pattern(hole, pattern, layer + 2, side, yaw, pitch)

    def pattern(self, flat, pattern, layer, side=1, yaw=0.0, pitch=0.0):
        """Bars, slats or a mesh inside an outline given in metres."""
        kind, mat = pattern[0], pattern[1]
        lift = 0.003 + 0.0022 * layer
        xs, zs = [p[0] for p in flat], [p[1] for p in flat]
        x0, x1, z0, z1 = min(xs), max(xs), min(zs), max(zs)
        if kind in ("h", "v"):
            count, fill = pattern[2], pattern[3] if len(pattern) > 3 else 0.45
            lo, hi = (z0, z1) if kind == "h" else (x0, x1)
            step = (hi - lo) / count
            for k in range(count):
                a = lo + step * (k + 0.5 - fill / 2)
                b = lo + step * (k + 0.5 + fill / 2)
                band = rect(x0 - 1, a, x1 + 1, b) if kind == "h" else rect(a, z0 - 1, b, z1 + 1)
                piece = clip(flat, band)
                if len(piece) > 2:
                    self.stamp(piece, mat, lift, side, yaw, pitch, metres=True)
        elif kind in ("mesh", "dots"):
            size = pattern[2]
            gap = pattern[3] if len(pattern) > 3 else 0.35
            r = size * (1 - gap) / 2
            k = 0
            z = z0 + size / 2
            while z < z1:
                x = x0 + (size / 2 if k % 2 else 0)
                while x < x1 + size:
                    if kind == "mesh":
                        cell = [(x, z - r), (x + r, z), (x, z + r), (x - r, z)]
                    else:
                        cell = rect(x - r, z - r * 0.6, x + r, z + r * 0.6)
                    piece = clip(flat, cell)
                    if len(piece) > 2 and abs(area(piece)) > 1e-7:
                        self.put(piece, self.mats[mat], lift, side, yaw, pitch)
                    x += size
                z += size * 0.5
                k += 1

    def lamp(self, poly, base, layer=0, pair=True, yaw=0.0, pitch=0.0, rounds=2, rim=None, rim_width=0.012, inner=()):
        """A lamp: its outline (maybe with a rim), then the parts drawn inside it, all in canvas units."""
        outline = chaikin(poly, rounds) if rounds else poly
        flat = self.m(outline)
        sides = [(1, flat)] + ([(-1, mirror(flat))] if pair and self.view != "side" else [(-1, flat)] if pair else [])
        for side, f in sides:
            if rim:
                self.stamp(f, rim, 0.003 + 0.0022 * layer, side, yaw, pitch, metres=True)
                self.stamp(inset(f, rim_width), base, 0.003 + 0.0022 * (layer + 1), side, yaw, pitch, metres=True)
            else:
                self.stamp(f, base, 0.003 + 0.0022 * layer, side, yaw, pitch, metres=True)
        for part in inner:
            p_poly, p_mat = part[0], part[1]
            p_round = part[2] if len(part) > 2 else 0
            p = chaikin(p_poly, p_round) if p_round else p_poly
            pf = self.m(p)
            for side, _ in sides:
                q = pf if side > 0 or self.view == "side" else mirror(pf)
                self.stamp(q, p_mat, 0.003 + 0.0022 * (layer + 2), side, yaw, pitch, metres=True)

    def line(self, points, width, mat, layer=1, pair=True, yaw=0.0, pitch=0.0, rounds=2, centred=False):
        """A thin strip (LED, chrome line) along a polyline in canvas units; width in metres."""
        pts = smooth_line(points, rounds) if rounds else points
        if centred:
            pts = [(-x, z) for x, z in reversed(pts)] + [p for p in pts if p[0] > 1e-6]
        flat = strip(self.m(pts), width)
        self.stamp(flat, mat, 0.003 + 0.0022 * layer, 1, yaw, pitch, metres=True)
        if pair and not centred:
            if self.view == "side":
                self.stamp(flat, mat, 0.003 + 0.0022 * layer, -1, yaw, pitch, metres=True)
            else:
                self.stamp(mirror(flat), mat, 0.003 + 0.0022 * layer, -1, yaw, pitch, metres=True)

    def disc(self, x, t, r, mat, layer=1, pair=True, ring=None, ring_width=0.01, yaw=0.0, n=20):
        """A round lens (radius in metres), maybe in a ring."""
        cx, cz = self.m([(x, t)])[0]
        for side in ((1, -1) if pair else (1,)):
            c = circle(side * cx if self.view != "side" else cx, cz, r, n)
            if ring:
                self.stamp(circle(side * cx if self.view != "side" else cx, cz, r + ring_width, n), ring,
                           0.003 + 0.0022 * layer, side, yaw, 0, metres=True)
            self.stamp(c, mat, 0.003 + 0.0022 * (layer + 1), side, yaw, 0, metres=True)


def rear_top(spec):
    """Top of the rear face: where the boot lid or tailgate turns forward."""
    st = spec["stations"]
    return st[-2][3] - 0.03


def stamp_face(bm, spec, mats, draw):
    """Runs one car's drawing function on the finished body bmesh."""
    bm.normal_update()
    tree = BVHTree.FromBMesh(bm)
    spec["rear_top"] = rear_top(spec)
    front = Canvas(bm, tree, spec, "front", mats)
    rear = Canvas(bm, tree, spec, "rear", mats)
    side = Canvas(bm, tree, spec, "side", mats)
    draw(front, rear, side, spec)
    return front.faces + rear.faces + side.faces


# ================================================================== the cars
# Materials: PAINT, PAINT2 (second colour), TRIM (black plastic), HEAD (bright lens), LAMP (dark lamp glass),
# TAIL (red), WHITE (reverse lamps, plates), CHROME.

def _chevy_bar(f, t, half, width=0.030, layer=2):
    """The chrome bar across a Chevrolet split grille: t its height on the canvas, half its half length, width in metres."""
    dt = width / (f.hi - f.lo) / 2
    f.centre([(0, t + dt), (half, t + dt), (half + 0.02, t - dt), (0, t - dt)], "CHROME", layer)


def matiz(f, r, s, spec):
    # front: round-cornered teardrop lamps, a small smiling grille under the bonnet's V, a wide low intake
    f.lamp([(0.40, 0.64), (0.52, 0.86), (0.72, 1.02), (0.92, 1.06), (1.02, 0.92), (1.00, 0.64), (0.86, 0.54), (0.60, 0.54)], "HEAD",
           rim="CHROME", inner=[(f.c(0.75, 0.80, 0.075), "LAMP"), (f.c(0.75, 0.80, 0.05), "HEAD")], yaw=12)
    f.framed([(0, 0.80), (0.20, 0.79), (0.33, 0.73), (0.30, 0.64), (0.16, 0.62), (0, 0.62)], "CHROME", "TRIM", 0.014, rounds=2)
    f.framed([(0, 0.40), (0.46, 0.40), (0.54, 0.32), (0.50, 0.12), (0, 0.12)], "TRIM", "TRIM", 0.01, rounds=1,
             pattern=("h", "LAMP", 3, 0.35))
    # rear: tall lamps either side of the hatch, the plate between them
    r.lamp([(0.72, 0.98), (0.97, 0.99), (1.00, 0.60), (0.95, 0.44), (0.74, 0.48)], "TAIL", rounds=2, yaw=15,
           inner=[(rect(0.76, 0.55, 0.95, 0.66), "WHITE")])


def spark(f, r, s, spec):
    # front: big lamps sweeping up the wings, a narrow upper grille, a big lower one with two bars, round fog lamps
    f.lamp([(0.40, 0.62), (0.52, 0.80), (0.62, 0.98), (0.80, 1.10), (0.97, 1.08), (1.02, 0.86), (0.98, 0.64), (0.78, 0.56), (0.52, 0.56)],
           "LAMP", rim="CHROME", rim_width=0.008, yaw=14, pitch=8,
           inner=[(f.c(0.62, 0.76, 0.055), "HEAD"), (f.c(0.84, 0.82, 0.06), "HEAD"), (rect(0.86, 0.62, 0.97, 0.68), "WHITE")])
    f.framed([(0, 0.88), (0.26, 0.86), (0.32, 0.74), (0.22, 0.70), (0, 0.70)], "CHROME", "TRIM", 0.012, rounds=1)
    f.framed([(0, 0.52), (0.40, 0.52), (0.54, 0.44), (0.48, 0.12), (0, 0.10)], "TRIM", "TRIM", 0.012, rounds=1,
             pattern=("mesh", "LAMP", 0.045, 0.4))
    f.disc(0.76, 0.26, 0.042, "HEAD", ring="TRIM", ring_width=0.016)
    # rear: tall lamps up the corners
    r.lamp([(0.70, 1.00), (0.98, 1.02), (1.00, 0.55), (0.93, 0.42), (0.72, 0.46)], "TAIL", yaw=18,
           inner=[(r.c(0.84, 0.82, 0.045), "LAMP"), (rect(0.76, 0.52, 0.94, 0.60), "WHITE")])


def nexia2(f, r, s, spec):
    # front: slim slanted lamps, chrome-framed grille with a bar, a ribbed intake in the bumper
    f.lamp([(0.38, 0.62), (0.44, 0.96), (0.95, 0.98), (1.00, 0.74), (0.96, 0.62)], "LAMP", rounds=1, rim="CHROME", rim_width=0.01,
           inner=[(rect(0.48, 0.68, 0.66, 0.92), "HEAD"), (f.c(0.80, 0.80, 0.055), "HEAD"), (rect(0.92, 0.66, 0.98, 0.92), "WHITE")])
    f.framed([(0, 0.93), (0.30, 0.93), (0.36, 0.72), (0, 0.70)], "CHROME", "TRIM", 0.016, rounds=1, pattern=("mesh", "LAMP", 0.03, 0.45))
    _chevy_bar(f, 0.84, 0.34, 0.020)
    f.framed([(0, 0.40), (0.66, 0.40), (0.70, 0.30), (0.62, 0.14), (0, 0.14)], "TRIM", "TRIM", 0.01, pattern=("h", "LAMP", 4, 0.3))
    # rear: wide lamps across the wings, a chrome strip on the boot lid
    r.lamp([(0.50, 0.60), (0.50, 0.90), (0.98, 0.92), (1.00, 0.62)], "TAIL", rounds=1,
           inner=[(rect(0.54, 0.64, 0.98, 0.70), "WHITE"), (rect(0.54, 0.80, 0.98, 0.84), "LAMP")])
    r.line([(0.0, 0.80), (0.48, 0.80)], 0.018, "CHROME", centred=True, rounds=0)


def nexia3(f, r, s, spec):
    # Aveo sedan: tall swept lamps, a slim chrome-rimmed upper grille, a broad lower one
    f.lamp([(0.38, 0.70), (0.46, 0.94), (0.70, 1.02), (0.96, 1.00), (1.00, 0.80), (0.94, 0.66), (0.70, 0.62)], "LAMP", rim="CHROME",
           rim_width=0.008, yaw=14, inner=[(f.c(0.58, 0.82, 0.05), "HEAD"), (f.c(0.80, 0.85, 0.055), "HEAD"),
                                          (rect(0.86, 0.68, 0.95, 0.74), "WHITE")])
    f.framed([(0, 0.92), (0.30, 0.92), (0.36, 0.76), (0, 0.74)], "CHROME", "TRIM", 0.012, rounds=1)
    _chevy_bar(f, 0.84, 0.33, 0.026)
    f.framed([(0, 0.56), (0.42, 0.56), (0.52, 0.42), (0.46, 0.14), (0, 0.12)], "TRIM", "TRIM", 0.012, rounds=1,
             pattern=("h", "CHROME", 3, 0.18))
    f.disc(0.72, 0.28, 0.04, "HEAD", ring="TRIM", ring_width=0.02)
    r.lamp([(0.46, 0.62), (0.48, 0.92), (0.96, 0.98), (1.00, 0.70), (0.92, 0.58)], "TAIL", rounds=2, yaw=10,
           inner=[(r.c(0.66, 0.78, 0.05), "LAMP"), (r.c(0.86, 0.80, 0.05), "WHITE")])


def lacetti(f, r, s, spec):
    # Pininfarina sedan: big teardrop lamps, a chrome winged grille with a bar, round fog lamps
    f.lamp([(0.36, 0.74), (0.44, 0.92), (0.70, 1.00), (0.95, 0.99), (1.00, 0.82), (0.92, 0.66), (0.62, 0.64)], "HEAD", rim="CHROME",
           rim_width=0.008, yaw=12, inner=[(f.c(0.58, 0.82, 0.06), "LAMP"), (f.c(0.80, 0.84, 0.065), "LAMP"),
                                         (f.c(0.58, 0.82, 0.035), "HEAD"), (f.c(0.80, 0.84, 0.04), "HEAD")])
    f.framed([(0, 0.94), (0.28, 0.92), (0.34, 0.78), (0.20, 0.70), (0, 0.70)], "CHROME", "TRIM", 0.02, rounds=2,
             pattern=("h", "CHROME", 3, 0.22))
    f.framed([(0, 0.42), (0.52, 0.42), (0.58, 0.30), (0.50, 0.12), (0, 0.12)], "TRIM", "TRIM", 0.01, rounds=1,
             pattern=("h", "LAMP", 3, 0.3))
    f.disc(0.76, 0.28, 0.045, "HEAD", ring="CHROME", ring_width=0.01)
    r.lamp([(0.40, 0.62), (0.42, 0.92), (0.96, 0.96), (1.00, 0.66), (0.90, 0.56)], "TAIL", rounds=2, yaw=10,
           inner=[(r.c(0.62, 0.77, 0.055), "LAMP"), (r.c(0.84, 0.78, 0.055), "WHITE")])
    r.line([(0.0, 0.70), (0.40, 0.70)], 0.022, "CHROME", centred=True, rounds=0)


def gentra(f, r, s, spec):
    # the Lacetti's body with the newer Chevrolet face: a chrome bar through a split grille, a big lower grille
    f.lamp([(0.38, 0.72), (0.44, 0.94), (0.70, 1.00), (0.95, 0.99), (1.00, 0.82), (0.92, 0.66), (0.62, 0.64)], "LAMP", rim="CHROME",
           rim_width=0.008, yaw=12, inner=[(f.c(0.56, 0.84, 0.05), "HEAD"), (f.c(0.79, 0.85, 0.065), "HEAD"),
                                         (rect(0.84, 0.68, 0.95, 0.73), "WHITE")])
    f.framed([(0, 0.94), (0.30, 0.94), (0.35, 0.80), (0, 0.78)], "CHROME", "TRIM", 0.012, rounds=1, pattern=("mesh", "LAMP", 0.03, 0.4))
    _chevy_bar(f, 0.86, 0.36, 0.034)
    f.framed([(0, 0.62), (0.40, 0.62), (0.50, 0.46), (0.44, 0.14), (0, 0.12)], "CHROME", "TRIM", 0.014, rounds=1,
             pattern=("mesh", "LAMP", 0.04, 0.35))
    f.disc(0.72, 0.26, 0.04, "HEAD", ring="CHROME", ring_width=0.012)
    r.lamp([(0.42, 0.62), (0.44, 0.92), (0.96, 0.97), (1.00, 0.66), (0.90, 0.56)], "TAIL", rounds=2, yaw=10,
           inner=[(rect(0.50, 0.66, 0.70, 0.86), "LAMP"), (rect(0.76, 0.64, 0.94, 0.74), "WHITE")])
    r.line([(0.0, 0.72), (0.42, 0.72)], 0.03, "CHROME", centred=True, rounds=0)


def cobalt(f, r, s, spec):
    # tall nose: big two-chamber lamps, a slim upper grille with a bar, a large lower grille
    f.lamp([(0.40, 0.66), (0.44, 0.92), (0.66, 1.02), (0.96, 1.02), (1.00, 0.80), (0.92, 0.62), (0.66, 0.60)], "LAMP", rim="CHROME",
           rim_width=0.008, yaw=12, inner=[(f.c(0.57, 0.81, 0.055), "HEAD"), (f.c(0.80, 0.84, 0.06), "HEAD"),
                                         (rect(0.86, 0.64, 0.96, 0.69), "WHITE")])
    f.framed([(0, 0.92), (0.34, 0.92), (0.38, 0.78), (0, 0.76)], "CHROME", "TRIM", 0.01, rounds=1, pattern=("h", "LAMP", 2, 0.3))
    _chevy_bar(f, 0.85, 0.38, 0.032)
    f.framed([(0, 0.58), (0.50, 0.58), (0.58, 0.44), (0.50, 0.12), (0, 0.10)], "TRIM", "TRIM", 0.012, rounds=1,
             pattern=("mesh", "LAMP", 0.05, 0.4))
    f.lamp(rect(0.70, 0.20, 0.86, 0.32), "TRIM", rounds=1, inner=[(f.c(0.78, 0.26, 0.032), "HEAD")])
    r.lamp([(0.50, 0.60), (0.50, 0.94), (0.97, 0.98), (1.00, 0.58), (0.90, 0.54)], "TAIL", rounds=1, yaw=8,
           inner=[(rect(0.56, 0.64, 0.74, 0.88), "LAMP"), (rect(0.80, 0.62, 0.95, 0.72), "WHITE")])
    r.line([(0.0, 0.76), (0.48, 0.76)], 0.03, "CHROME", centred=True, rounds=0)


def onix(f, r, s, spec):
    # slim lamps joined by a chrome bar, a big hex lower grille, C-shaped fog surrounds
    f.lamp([(0.32, 0.80), (0.36, 0.98), (0.70, 1.02), (0.98, 0.98), (1.00, 0.80), (0.80, 0.72), (0.46, 0.74)], "LAMP", rim="CHROME",
           rim_width=0.006, yaw=14, inner=[(rect(0.42, 0.88, 0.94, 0.93), "HEAD"), (f.c(0.66, 0.87, 0.035), "HEAD")])
    f.framed([(0, 0.97), (0.34, 0.96), (0.34, 0.82), (0, 0.82)], "CHROME", "TRIM", 0.01, pattern=("h", "LAMP", 2, 0.3))
    _chevy_bar(f, 0.89, 0.33, 0.03)
    f.framed([(0, 0.70), (0.42, 0.70), (0.56, 0.48), (0.46, 0.12), (0, 0.10)], "TRIM", "TRIM", 0.012, rounds=1,
             pattern=("mesh", "LAMP", 0.04, 0.35))
    f.line([(0.66, 0.50), (0.80, 0.52), (0.84, 0.36), (0.80, 0.20), (0.68, 0.18)], 0.03, "TRIM", 1, rounds=1)
    f.disc(0.76, 0.36, 0.032, "HEAD", layer=2)
    r.lamp([(0.34, 0.76), (0.36, 0.92), (0.96, 0.96), (1.00, 0.76), (0.90, 0.70)], "TAIL", rounds=1, yaw=10,
           inner=[(rect(0.50, 0.80, 0.96, 0.84), "LAMP"), (rect(0.40, 0.78, 0.48, 0.90), "WHITE")])
    r.line([(0.0, 0.86), (0.34, 0.86)], 0.014, "CHROME", centred=True, rounds=0)


def monza(f, r, s, spec):
    # slim lamps above a wide hexagonal grille that fills the nose; a gloss bar between the lamps
    f.lamp([(0.36, 0.84), (0.40, 1.00), (0.98, 1.00), (1.00, 0.82), (0.66, 0.76)], "LAMP", rounds=1, yaw=14,
           inner=[(rect(0.42, 0.92, 0.96, 0.955), "HEAD"), (f.c(0.60, 0.89, 0.03), "HEAD"), (f.c(0.76, 0.89, 0.03), "HEAD")])
    f.centre([(0, 0.98), (0.36, 0.97), (0.36, 0.86), (0, 0.86)], "TRIM", 1)
    f.framed([(0, 0.82), (0.50, 0.82), (0.66, 0.60), (0.56, 0.18), (0, 0.16)], "CHROME", "TRIM", 0.012, rounds=1,
             pattern=("dots", "CHROME", 0.045, 0.55))
    f.line([(0.72, 0.52), (0.88, 0.40), (0.88, 0.18)], 0.03, "TRIM", 1, rounds=1)
    r.lamp([(0.30, 0.78), (0.30, 0.92), (0.98, 0.94), (1.00, 0.80), (0.86, 0.74)], "TAIL", rounds=1, yaw=10,
           inner=[(rect(0.34, 0.84, 0.96, 0.87), "LAMP"), (rect(0.36, 0.79, 0.46, 0.83), "WHITE")])
    r.line([(0.0, 0.85), (0.30, 0.85)], 0.016, "TRIM", centred=True, rounds=0)


def malibu1(f, r, s, spec):
    # 2012 Malibu: swept lamps, a chrome-framed split grille, and the twin square tail lamps
    f.lamp([(0.36, 0.72), (0.42, 0.96), (0.80, 1.00), (0.98, 0.96), (1.00, 0.80), (0.86, 0.66), (0.56, 0.64)], "LAMP", rim="CHROME",
           rim_width=0.008, yaw=12, inner=[(f.c(0.56, 0.82, 0.055), "HEAD"), (f.c(0.78, 0.85, 0.06), "HEAD")])
    f.framed([(0, 0.95), (0.30, 0.94), (0.36, 0.80), (0, 0.78)], "CHROME", "TRIM", 0.014, rounds=1, pattern=("h", "LAMP", 2, 0.3))
    _chevy_bar(f, 0.86, 0.36, 0.03)
    f.framed([(0, 0.62), (0.48, 0.62), (0.58, 0.44), (0.50, 0.14), (0, 0.12)], "CHROME", "TRIM", 0.014, rounds=1,
             pattern=("h", "LAMP", 4, 0.3))
    r.lamp([(0.44, 0.58), (0.44, 0.94), (0.98, 0.98), (1.00, 0.58)], "LAMP", rounds=1, rim="CHROME", rim_width=0.008, yaw=8,
           inner=[(rect(0.50, 0.64, 0.70, 0.88), "TAIL", 1), (rect(0.76, 0.64, 0.95, 0.88), "TAIL", 1)])
    r.line([(0.0, 0.80), (0.44, 0.80)], 0.03, "CHROME", centred=True, rounds=0)


def malibu2(f, r, s, spec):
    # 2019 Malibu: slim LED lamps running into the upper grille, a large lower grille, slim wrapped tail lamps
    f.lamp([(0.34, 0.78), (0.38, 1.00), (0.96, 1.00), (1.00, 0.82), (0.80, 0.70), (0.50, 0.72)], "LAMP", rounds=1, rim="CHROME",
           rim_width=0.006, yaw=14, inner=[(rect(0.44, 0.79, 0.94, 0.82), "HEAD"), (f.c(0.62, 0.90, 0.034), "HEAD"),
                                          (f.c(0.80, 0.91, 0.034), "HEAD")])
    f.framed([(0, 0.98), (0.34, 0.97), (0.34, 0.84), (0, 0.84)], "CHROME", "TRIM", 0.01, pattern=("h", "LAMP", 2, 0.3))
    _chevy_bar(f, 0.91, 0.33, 0.026)
    f.framed([(0, 0.72), (0.52, 0.72), (0.64, 0.46), (0.54, 0.12), (0, 0.10)], "TRIM", "TRIM", 0.012, rounds=1,
             pattern=("mesh", "CHROME", 0.06, 0.6))
    f.line([(0.70, 0.36), (0.90, 0.30)], 0.022, "HEAD", 1, rounds=0)
    r.lamp([(0.36, 0.74), (0.36, 0.94), (0.98, 0.98), (1.00, 0.76), (0.84, 0.70)], "TAIL", rounds=1, yaw=10,
           inner=[(rect(0.40, 0.80, 0.96, 0.84), "LAMP"), (rect(0.40, 0.88, 0.70, 0.91), "WHITE")])
    r.line([(0.0, 0.86), (0.36, 0.86)], 0.022, "CHROME", centred=True, rounds=0)


def _dragon(f, closed):
    """BYD 'dragon face': slim lamps, chrome whiskers sweeping down from them, a wide grille low in the nose."""
    f.lamp([(0.34, 0.82), (0.40, 1.00), (0.96, 1.00), (1.00, 0.84), (0.80, 0.74), (0.52, 0.76)], "LAMP", rounds=1, yaw=14,
           inner=[(rect(0.40, 0.92, 0.96, 0.96), "HEAD"), (f.c(0.62, 0.85, 0.035), "HEAD"), (f.c(0.78, 0.85, 0.035), "HEAD")])
    f.line([(0.36, 0.84), (0.40, 0.70), (0.52, 0.62), (0.70, 0.58), (0.86, 0.52)], 0.016, "CHROME", 1, rounds=2)
    f.centre([(0, 0.98), (0.34, 0.97), (0.34, 0.88), (0, 0.88)], "CHROME", 1)
    if closed:
        f.framed([(0, 0.46), (0.62, 0.48), (0.74, 0.34), (0.64, 0.12), (0, 0.10)], "TRIM", "TRIM", 0.01, rounds=1,
                 pattern=("h", "LAMP", 3, 0.3))
    else:
        f.framed([(0, 0.74), (0.34, 0.74), (0.66, 0.56), (0.74, 0.32), (0.62, 0.12), (0, 0.10)], "CHROME", "TRIM", 0.012, rounds=1,
                 pattern=("dots", "CHROME", 0.05, 0.6))


def _dragon_tail(r, top=0.86):
    """A tail lamp that runs right across the boot."""
    r.lamp([(0.40, top - 0.10), (0.40, top + 0.08), (0.98, top + 0.10), (1.00, top - 0.12), (0.84, top - 0.16)], "TAIL", rounds=1, yaw=10,
           inner=[(rect(0.46, top - 0.02, 0.94, top + 0.02), "LAMP")])
    r.centre([(0, top + 0.025), (0.41, top + 0.025), (0.41, top - 0.025), (0, top - 0.025)], "TAIL", 1)


def champion(f, r, s, spec):
    _dragon(f, closed=True)
    _dragon_tail(r)


def chazor(f, r, s, spec):
    _dragon(f, closed=False)
    _dragon_tail(r, 0.84)


def songplus(f, r, s, spec):
    _dragon(f, closed=False)
    _dragon_tail(r, 0.74)


def leapmotor(f, r, s, spec):
    # one LED line across the whole nose; small lamp units under it, no grille, a black trapezoid low down
    f.line([(0.0, 0.90), (0.60, 0.90), (0.92, 0.86), (1.00, 0.80)], 0.055, "TRIM", 0, rounds=1, centred=True)
    f.line([(0.0, 0.90), (0.60, 0.90), (0.92, 0.86), (1.00, 0.80)], 0.018, "HEAD", 2, rounds=1, centred=True)
    f.lamp([(0.60, 0.58), (0.62, 0.76), (0.96, 0.74), (1.00, 0.60), (0.90, 0.54)], "LAMP", rounds=1, yaw=14,
           inner=[(f.c(0.72, 0.66, 0.035), "HEAD"), (f.c(0.86, 0.66, 0.035), "HEAD")])
    f.framed([(0, 0.40), (0.50, 0.40), (0.62, 0.24), (0.54, 0.08), (0, 0.08)], "TRIM", "TRIM", 0.01, rounds=1,
             pattern=("h", "LAMP", 3, 0.25))
    f.line([(0.70, 0.44), (0.90, 0.30)], 0.03, "TRIM", 1, rounds=0)
    r.line([(0.0, 0.88), (0.80, 0.88), (1.00, 0.84)], 0.03, "TAIL", 1, rounds=1, centred=True)
    r.lamp([(0.70, 0.80), (0.70, 0.94), (0.98, 0.94), (1.00, 0.80)], "TAIL", rounds=1, yaw=14,
           inner=[(rect(0.74, 0.82, 0.96, 0.84), "WHITE")])


def mercedes_w221(f, r, s, spec):
    # S-Class 2005: large lamps with a rounded inner end, an upright chrome grille with three slats, big intakes
    f.lamp([(0.40, 0.78), (0.44, 0.96), (0.72, 1.00), (0.96, 0.94), (1.00, 0.78), (0.90, 0.68), (0.64, 0.66), (0.46, 0.68)], "LAMP",
           rounds=2, rim="CHROME", rim_width=0.007, yaw=14,
           inner=[(f.c(0.56, 0.84, 0.05), "HEAD"), (f.c(0.76, 0.86, 0.06), "HEAD"), (rect(0.86, 0.70, 0.97, 0.75), "WHITE")])
    f.framed([(0, 1.00), (0.28, 1.00), (0.32, 0.92), (0.32, 0.60), (0, 0.58)], "CHROME", "TRIM", 0.03, rounds=1,
             pattern=("h", "CHROME", 3, 0.25))
    f.framed([(0, 0.34), (0.40, 0.34), (0.44, 0.14), (0, 0.12)], "TRIM", "TRIM", 0.01, rounds=1)
    f.framed([(0.52, 0.46), (0.86, 0.50), (0.90, 0.18), (0.56, 0.16)], "CHROME", "TRIM", 0.008, rounds=1, pair=True)
    f.line([(0.58, 0.32), (0.86, 0.34)], 0.014, "CHROME", 2, rounds=0)
    # rear: wide lamps that bend down where they meet the boot lid, a chrome strip above the plate
    r.lamp([(0.36, 0.70), (0.38, 0.94), (0.98, 0.98), (1.00, 0.70), (0.80, 0.62), (0.56, 0.62)], "TAIL", rounds=2, yaw=10,
           inner=[(rect(0.44, 0.74, 0.66, 0.82), "WHITE"), (rect(0.70, 0.84, 0.96, 0.90), "LAMP")])
    r.line([(0.0, 0.66), (0.36, 0.66)], 0.022, "CHROME", centred=True, rounds=0)
    r.line([(0.0, 0.22), (0.66, 0.22)], 0.016, "CHROME", centred=True, rounds=0)


def _w223_lamps(f):
    f.lamp([(0.40, 0.80), (0.44, 1.00), (0.96, 0.98), (1.00, 0.80), (0.78, 0.70), (0.54, 0.72)], "LAMP", rounds=1, rim="CHROME",
           rim_width=0.005, yaw=14,
           inner=[(f.c(0.58, 0.89, 0.022), "HEAD"), (f.c(0.70, 0.90, 0.022), "HEAD"), (f.c(0.82, 0.90, 0.022), "HEAD"),
                  (rect(0.48, 0.80, 0.92, 0.82), "HEAD")])


def _w223_rear(r, chrome_low=True):
    r.lamp([(0.30, 0.74), (0.32, 0.90), (0.98, 0.96), (1.00, 0.74), (0.62, 0.70)], "TAIL", rounds=1, yaw=10,
           inner=[(rect(0.38, 0.78, 0.94, 0.80), "LAMP"), (rect(0.38, 0.84, 0.94, 0.86), "LAMP")])
    r.line([(0.0, 0.80), (0.30, 0.80)], 0.018, "CHROME", centred=True, rounds=0)
    if chrome_low:
        r.line([(0.0, 0.20), (0.72, 0.20), (0.80, 0.26)], 0.02, "CHROME", centred=True, rounds=1)


def mercedes_s(f, r, s, spec):
    # S-Class 2021: slim lamps with three LED dots, a big chrome grille with horizontal slats, chrome in the intakes
    _w223_lamps(f)
    f.framed([(0, 1.00), (0.34, 1.00), (0.36, 0.62), (0, 0.60)], "CHROME", "TRIM", 0.02, rounds=1, pattern=("h", "CHROME", 4, 0.22))
    f.framed([(0, 0.40), (0.36, 0.40), (0.42, 0.14), (0, 0.12)], "TRIM", "TRIM", 0.01, rounds=1, pattern=("h", "CHROME", 2, 0.12))
    f.framed([(0.52, 0.52), (0.86, 0.56), (0.92, 0.20), (0.56, 0.18)], "TRIM", "TRIM", 0.008, rounds=1, pair=True, pattern=("h", "CHROME", 3, 0.12))
    _w223_rear(r)


def maybach(f, r, s, spec):
    # Maybach S: the same lamps, a taller grille of fine vertical chrome pinstripes, chrome everywhere, two-tone
    _w223_lamps(f)
    f.framed([(0, 1.02), (0.34, 1.02), (0.36, 0.56), (0, 0.54)], "CHROME", "TRIM", 0.022, rounds=1, pattern=("v", "CHROME", 16, 0.35))
    f.framed([(0, 0.40), (0.38, 0.40), (0.42, 0.14), (0, 0.12)], "CHROME", "TRIM", 0.012, rounds=1, pattern=("v", "CHROME", 10, 0.3))
    f.framed([(0.52, 0.50), (0.86, 0.54), (0.92, 0.20), (0.56, 0.18)], "CHROME", "TRIM", 0.01, rounds=1, pair=True, pattern=("v", "CHROME", 6, 0.3))
    _w223_rear(r)
    # chrome line between the two paints, along the shoulder
    z = spec["split"]
    y0, y1 = spec["stations"][2][0] + 0.10, spec["stations"][-2][0] - 0.10
    s.line([(y0, z), (y1, z)], 0.012, "CHROME", 3, rounds=0)


def phantom(f, r, s, spec):
    # the tall vertical-barred grille, square lamps with an LED line over them, square tail lamps at the corners
    f.framed([(0, 1.06), (0.30, 1.06), (0.30, 0.48), (0, 0.48)], "CHROME", "CHROME", 0.03, pattern=("v", "LAMP", 11, 0.5))
    f.lamp(rect(0.42, 0.72, 0.96, 0.98), "LAMP", rounds=1, rim="CHROME", rim_width=0.012, yaw=10,
           inner=[(rect(0.46, 0.92, 0.92, 0.95), "HEAD"), (f.c(0.60, 0.82, 0.045), "HEAD"), (f.c(0.80, 0.82, 0.045), "HEAD")])
    f.framed([(0, 0.32), (0.60, 0.32), (0.64, 0.12), (0, 0.10)], "CHROME", "TRIM", 0.014, rounds=1, pattern=("h", "CHROME", 2, 0.12))
    r.lamp(rect(0.74, 0.50, 0.98, 0.94), "TAIL", rounds=1, rim="CHROME", rim_width=0.008, yaw=12,
           inner=[(rect(0.78, 0.62, 0.94, 0.66), "WHITE"), (rect(0.78, 0.80, 0.94, 0.83), "LAMP")])
    r.line([(0.0, 0.58), (0.74, 0.58)], 0.018, "CHROME", centred=True, rounds=0)
    z = spec["split"]
    y0, y1 = spec["stations"][2][0] + 0.10, spec["stations"][-2][0] - 0.10
    s.line([(y0, z), (y1, z)], 0.010, "CHROME", 3, rounds=0)


def aurus(f, r, s, spec):
    # Senat: a huge upright grille of vertical chrome bars, tall lamps with round lenses, chrome intakes
    f.framed([(0, 1.06), (0.36, 1.06), (0.40, 0.90), (0.40, 0.36), (0, 0.32)], "CHROME", "TRIM", 0.03, rounds=1,
             pattern=("v", "CHROME", 14, 0.4))
    f.lamp([(0.48, 0.66), (0.48, 0.98), (0.70, 1.02), (0.96, 0.98), (1.00, 0.76), (0.88, 0.64)], "LAMP", rounds=2, rim="CHROME",
           rim_width=0.01, yaw=14, inner=[(f.c(0.60, 0.86, 0.045), "HEAD"), (f.c(0.80, 0.86, 0.045), "HEAD"),
                                         (f.c(0.60, 0.86, 0.06), "CHROME"), (rect(0.56, 0.70, 0.94, 0.73), "HEAD")])
    f.framed([(0.52, 0.50), (0.90, 0.52), (0.94, 0.16), (0.52, 0.14)], "CHROME", "TRIM", 0.012, rounds=1, pair=True, pattern=("h", "CHROME", 3, 0.2))
    f.framed([(0, 0.24), (0.42, 0.24), (0.44, 0.10), (0, 0.08)], "CHROME", "TRIM", 0.01)
    r.lamp([(0.56, 0.52), (0.56, 0.94), (0.98, 0.98), (1.00, 0.52)], "TAIL", rounds=1, rim="CHROME", rim_width=0.008, yaw=12,
           inner=[(rect(0.60, 0.62, 0.96, 0.64), "LAMP"), (rect(0.60, 0.74, 0.96, 0.76), "LAMP"), (rect(0.60, 0.86, 0.96, 0.88), "LAMP")])
    r.line([(0.0, 0.76), (0.56, 0.76)], 0.03, "CHROME", centred=True, rounds=0)
    r.line([(0.0, 0.20), (0.70, 0.20)], 0.02, "CHROME", centred=True, rounds=0)


def tahoe(f, r, s, spec):
    # big chrome split grille with a wide bar, square lamps, tall tail lamps
    f.framed([(0, 0.98), (0.44, 0.98), (0.46, 0.50), (0, 0.48)], "CHROME", "TRIM", 0.026, pattern=("mesh", "LAMP", 0.05, 0.4))
    _chevy_bar(f, 0.74, 0.46, 0.06)
    f.lamp(rect(0.50, 0.66, 0.98, 0.96), "LAMP", rounds=1, rim="CHROME", rim_width=0.01, yaw=10,
           inner=[(f.c(0.64, 0.82, 0.05), "HEAD"), (f.c(0.84, 0.82, 0.05), "HEAD"), (rect(0.54, 0.69, 0.94, 0.72), "HEAD")])
    f.framed([(0, 0.34), (0.56, 0.34), (0.60, 0.10), (0, 0.10)], "TRIM", "TRIM", 0.01, pattern=("h", "LAMP", 3, 0.3))
    r.lamp(rect(0.72, 0.36, 1.00, 1.00), "TAIL", rounds=1, yaw=20, inner=[(rect(0.76, 0.50, 0.96, 0.58), "WHITE")])
    r.line([(0.0, 0.70), (0.60, 0.70)], 0.04, "CHROME", centred=True, rounds=0)


FACES = {name: fn for name, fn in list(globals().items()) if not name.startswith("_") and callable(fn) and hasattr(fn, "__code__")
         and fn.__code__.co_argcount == 4 and fn.__code__.co_varnames[:4] == ("f", "r", "s", "spec")}
