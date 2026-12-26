"""Faces of the dealership cars: the headlamps, grilles, intakes and tail lamps that make a Gentra look like a Gentra.

Each shape is drawn flat, as seen from straight ahead (or from behind, or from the side), and then projected onto
the finished body along the line of sight, lifted a few millimetres off the paint. That way a lamp follows the
curve of the nose and wraps round a corner just as the real one does, whatever the body mesh looks like.

Front and rear canvases: x runs from the centre line (0) to the side of the body (1, half the width), t from the
bottom of the bumper (0) to the top of the nose, or of the boot / tailgate (1). The side canvas is in metres:
y along the car (front axle at -wb/2, front is -y), z up.

Fifteen of them follow the photos the owner of the game supplied (PHOTO below).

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
            self.lo, self.hi = low, spec.get("face_top") or st[1][3] - 0.005
            self.ref, self.dir = st[0][0] + 0.15, 1.0
        elif view == "rear":
            self.lo, self.hi = low, spec["rear_top"]
            self.ref, self.dir = st[-1][0] - 0.15, -1.0
        else:
            self.lo, self.hi = 0.0, 1.0
        self.faces = 0
        self.traced = False

    def photo(self, bottom, top):
        """From here on heights are given in metres as measured on a photo; bottom and top of the photographed
        face are laid on the bottom and top of this one."""
        k = (self.hi - self.lo) / (top - bottom)
        self.traced = True
        self.lo, self.hi = self.lo - bottom * k, self.lo - bottom * k + k
        return self

    # canvas -> metres in the plane of projection
    def m(self, poly):
        if self.view == "side":
            return [tuple(p) for p in poly]
        if self.traced:  # the photo is taken from near by: what it shows at the very edge is round the corner already
            poly = [(math.copysign(min(abs(x), 0.80) + max(abs(x) - 0.80, 0.0) * 0.72, x), t) for x, t in poly]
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
            elif (hit - origin).dot(d) - 3.0 > (0.42 if self.traced else 0.6):  # flew past the face onto the bonnet, the boot lid or the glass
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
        n = len(flat) // 2
        lift = 0.003 + 0.0022 * layer
        for i in range(n - 1):  # piece by piece: a long bent strip does not clip cleanly
            quad = [flat[i], flat[i + 1], flat[-2 - i], flat[-1 - i]]
            self.stamp(quad, mat, lift, 1, yaw, pitch, metres=True)
            if pair and not centred:
                self.stamp(quad if self.view == "side" else mirror(quad), mat, lift, -1, yaw, pitch, metres=True)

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
    if "joints" in globals():
        joints(side, spec)
    return front.faces + rear.faces + side.faces


# ================================================================== the cars
# Materials: PAINT, PAINT2 (second colour), TRIM (black plastic), HEAD (bright lens), LAMP (dark lamp glass),
# TAIL (red), WHITE (reverse lamps, plates), CHROME, AMBER (corner markers; only where build_real_cars lists it).

# --- drawn from the owner's photos: x in half widths, heights in metres on the photo -----------------
# lowest and highest point of the face on the photo, middle of the number plate; the same from behind
PHOTO = {
    "matiz": ((0.17, 0.89, 0.42), (0.25, 1.05, 0.775)), "nexia2": ((0.21, 0.74, 0.42), (0.22, 1.00, 0.42)),
    "spark": ((0.17, 0.99, 0.425), (0.24, 1.07, 0.79)), "nexia3": ((0.19, 0.82, 0.42), (0.22, 1.07, 0.74)),
    "lacetti": ((0.19, 0.80, 0.41), (0.21, 1.05, 0.735)), "cobalt": ((0.19, 0.87, 0.41), (0.22, 1.09, 0.41)),
    "gentra": ((0.19, 0.78, 0.395), (0.20, 0.95, 0.65)), "onix": ((0.18, 0.79, 0.405), (0.20, 1.06, 0.40)),
    "monza": ((0.19, 0.79, 0.395), (0.20, 1.08, 0.75)), "tahoe": ((0.25, 1.00, 0.49), (0.27, 1.10, 0.77)),
    "malibu1": ((0.20, 0.83, 0.415), (0.20, 1.06, 0.77)), "malibu2": ((0.15, 0.69, 0.315), (0.15, 1.00, 0.70)),
    "champion": ((0.13, 0.71, 0.27), (0.15, 0.92, 0.265)), "chazor": ((0.15, 0.80, 0.33), (0.18, 1.00, 0.34)),
    "songplus": ((0.20, 0.92, 0.41), (0.20, 1.10, 0.485)),
}


def _open(f, r, name):
    front, rear = PHOTO[name]
    f.photo(*front[:2])
    r.photo(*rear[:2])


def _lid(r, *points):
    """The gap round the boot lid or tailgate, from the middle of its lower edge up to the glass."""
    r.line(points, 0.007, "TRIM", -0.6, rounds=1, centred=True)


def _under(r, *half):
    """The black underside of the rear bumper."""
    r.centre(half, "TRIM", -0.6)


def _fog(f, outline, x, z, size=0.030, ring="CHROME"):
    f.shape(outline, "TRIM", 0, rounds=1)
    f.disc(x, z, size, "HEAD", 1, ring=ring, ring_width=0.008)


def _lens(f, x, z, size, layer=3):
    """A projector: a chrome ring, a dark gap and the bright lens."""
    f.disc(x, z, size, "LAMP", layer, ring="CHROME", ring_width=0.007, yaw=12)
    f.disc(x, z, size * 0.62, "HEAD", layer + 1, yaw=12)


def matiz(f, r, s, spec):
    _open(f, r, "matiz")
    f.lamp([(0.82, 0.885), (0.74, 0.86), (0.61, 0.70), (0.55, 0.62), (0.62, 0.61), (0.82, 0.67), (0.885, 0.73), (0.88, 0.83)], "HEAD",
           rim="TRIM", rim_width=0.010, yaw=12)
    _lens(f, 0.755, 0.745, 0.058)
    f.framed([(0, 0.70), (0.44, 0.70), (0.475, 0.67), (0.42, 0.54), (0, 0.535)], "CHROME", "TRIM", 0.007, rounds=1)
    f.line([(0, 0.640), (0.30, 0.648), (0.455, 0.665)], 0.016, "CHROME", 3, centred=True)
    _fog(f, [(0.66, 0.30), (0.86, 0.27), (0.89, 0.32), (0.88, 0.46), (0.82, 0.46), (0.70, 0.36)], 0.80, 0.34)
    f.centre([(0, 0.345), (0.47, 0.345), (0.42, 0.22), (0, 0.205)], "TRIM", 0)
    r.lamp([(0.71, 1.00), (0.80, 1.03), (0.88, 1.00), (0.89, 0.79), (0.80, 0.755), (0.61, 0.75), (0.64, 0.84)], "TAIL", rim="TRIM",
           rim_width=0.007, yaw=15)
    r.disc(0.755, 0.89, 0.050, "WHITE", 3, ring="LAMP", yaw=15)
    _lid(r, (0, 0.645), (0.52, 0.645), (0.585, 0.70), (0.62, 0.78), (0.73, 1.04))
    r.line([(0, 0.875), (0.43, 0.875)], 0.016, "TRIM", 1, rounds=0, centred=True)
    r.line([(0, 0.385), (0.60, 0.385), (0.72, 0.26)], 0.008, "TRIM", 0, rounds=1, centred=True)
    r.shape([(0.62, 0.36), (0.70, 0.36), (0.72, 0.31), (0.64, 0.33)], "TAIL", 1)


def spark(f, r, s, spec):
    _open(f, r, "spark")
    f.lamp([(0.84, 0.985), (0.79, 0.93), (0.66, 0.76), (0.56, 0.61), (0.70, 0.635), (0.86, 0.71), (0.91, 0.79), (0.90, 0.92)], "HEAD",
           rim="TRIM", rim_width=0.014, rounds=1, yaw=14, pitch=6)
    _lens(f, 0.79, 0.79, 0.050)
    _lens(f, 0.69, 0.69, 0.034)
    f.framed([(0, 0.715), (0.44, 0.715), (0.48, 0.69), (0.43, 0.54), (0, 0.53)], "CHROME", "TRIM", 0.007, rounds=1)
    f.line([(0, 0.640), (0.30, 0.650), (0.46, 0.670)], 0.016, "CHROME", 3, centred=True)
    _fog(f, [(0.62, 0.30), (0.65, 0.27), (0.87, 0.26), (0.92, 0.34), (0.93, 0.52), (0.90, 0.51), (0.70, 0.36)], 0.80, 0.355)
    f.centre([(0, 0.335), (0.47, 0.335), (0.50, 0.30), (0.42, 0.22), (0, 0.21)], "TRIM", 0)
    r.lamp([(0.72, 1.04), (0.80, 1.075), (0.87, 1.04), (0.89, 0.86), (0.85, 0.80), (0.61, 0.765), (0.66, 0.90)], "TAIL", rim="TRIM",
           rim_width=0.007, yaw=16)
    r.disc(0.765, 0.92, 0.050, "WHITE", 3, ring="LAMP", yaw=16)
    _lid(r, (0, 0.65), (0.50, 0.65), (0.57, 0.70), (0.61, 0.78), (0.73, 1.06))
    r.line([(0, 0.893), (0.41, 0.893)], 0.016, "TRIM", 1, rounds=0, centred=True)
    _under(r, (0, 0.385), (0.66, 0.385), (0.74, 0.31), (0, 0.325))
    r.shape([(0.58, 0.375), (0.68, 0.375), (0.70, 0.34), (0.58, 0.34)], "TAIL", 1)


def nexia2(f, r, s, spec):
    _open(f, r, "nexia2")
    f.lamp([(0.425, 0.60), (0.45, 0.65), (0.41, 0.705), (0.78, 0.73), (0.91, 0.715), (0.925, 0.60)], "HEAD", rounds=1, rim="CHROME",
           rim_width=0.007, inner=[(rect(0.80, 0.612, 0.905, 0.708), "AMBER")])
    f.shape(f.c(0.66, 0.655, 0.036), "LAMP", 3)
    f.shape(f.c(0.66, 0.655, 0.024), "HEAD", 4)
    f.shape(rect(0.49, 0.625, 0.56, 0.69), "LAMP", 3, rounds=1)
    f.framed([(0, 0.695), (0.41, 0.695), (0.36, 0.565), (0, 0.555)], "CHROME", "TRIM", 0.008, rounds=1, pattern=("h", "LAMP", 4, 0.25))
    f.line([(0, 0.525), (0.55, 0.535), (0.93, 0.56)], 0.007, "TRIM", 0, centred=True)
    f.centre([(0, 0.36), (0.86, 0.36), (0.84, 0.27), (0.52, 0.235), (0, 0.225)], "TRIM", 0)
    f.disc(0.66, 0.305, 0.028, "HEAD", 1, ring="CHROME", ring_width=0.006)
    r.lamp([(0.69, 0.89), (0.87, 0.90), (0.91, 0.86), (0.92, 0.70), (0.58, 0.69), (0.62, 0.77)], "TAIL", rounds=1, rim="TRIM", rim_width=0.006,
           yaw=10, inner=[([(0.67, 0.77), (0.86, 0.78), (0.86, 0.84), (0.70, 0.83)], "WHITE", 1)])
    _lid(r, (0, 0.595), (0.52, 0.595), (0.58, 0.68), (0.68, 0.90), (0.72, 0.99))
    r.line([(0, 0.835), (0.42, 0.835)], 0.012, "CHROME", 1, rounds=0, centred=True)
    r.line([(0.36, 0.505), (0.42, 0.505), (0.34, 0.33), (0, 0.325)][::-1], 0.006, "TRIM", 0, rounds=0, centred=True)
    _under(r, (0, 0.30), (0.60, 0.30), (0.70, 0.22), (0, 0.22))


def nexia3(f, r, s, spec):
    _open(f, r, "nexia3")
    f.lamp([(0.87, 0.82), (0.72, 0.78), (0.58, 0.735), (0.60, 0.66), (0.56, 0.575), (0.74, 0.60), (0.90, 0.66), (0.915, 0.76)], "LAMP",
           rounds=1, rim="TRIM", rim_width=0.010, yaw=14, inner=[([(0.57, 0.59), (0.74, 0.615), (0.89, 0.67), (0.88, 0.685), (0.73, 0.632), (0.58, 0.608)], "HEAD")])
    _lens(f, 0.78, 0.71, 0.046)
    _lens(f, 0.655, 0.67, 0.032)
    f.framed([(0, 0.72), (0.50, 0.72), (0.47, 0.62), (0.42, 0.52), (0, 0.505)], "TRIM", "TRIM", 0.01, rounds=1, pattern=("h", "LAMP", 5, 0.2))
    f.line([(0, 0.650), (0.30, 0.655), (0.475, 0.668)], 0.020, "CHROME", 3, centred=True)
    _fog(f, [(0.62, 0.345), (0.88, 0.40), (0.91, 0.36), (0.90, 0.28), (0.70, 0.26)], 0.81, 0.33)
    f.centre([(0, 0.345), (0.44, 0.345), (0.52, 0.23), (0, 0.215)], "TRIM", 0)
    r.lamp([(0.70, 0.955), (0.76, 0.965), (0.88, 0.93), (0.915, 0.86), (0.92, 0.765), (0.64, 0.76), (0.52, 0.80), (0.46, 0.87), (0.56, 0.91), (0.67, 0.90)],
           "TAIL", rim="TRIM", rim_width=0.007, yaw=10, inner=[([(0.52, 0.87), (0.55, 0.82), (0.66, 0.80), (0.66, 0.88)], "WHITE", 1),
                                                              ([(0.72, 0.83), (0.87, 0.83), (0.87, 0.88), (0.72, 0.90)], "WHITE", 1)])
    r.line([(0, 0.858), (0.43, 0.858)], 0.012, "CHROME", 1, rounds=0, centred=True)
    _lid(r, (0, 0.59), (0.50, 0.59), (0.58, 0.64), (0.66, 0.90), (0.73, 1.05))
    _under(r, (0, 0.265), (0.62, 0.265), (0.72, 0.215), (0, 0.215))


def lacetti(f, r, s, spec):
    _open(f, r, "lacetti")
    f.lamp([(0.87, 0.80), (0.70, 0.745), (0.60, 0.72), (0.55, 0.60), (0.72, 0.605), (0.90, 0.64), (0.915, 0.73)], "HEAD", rounds=1,
           rim="CHROME", rim_width=0.008, yaw=12)
    _lens(f, 0.79, 0.69, 0.050)
    _lens(f, 0.655, 0.665, 0.034)
    f.framed([(0, 0.71), (0.49, 0.71), (0.46, 0.61), (0.38, 0.54), (0, 0.53)], "CHROME", "TRIM", 0.007, rounds=1, pattern=("h", "LAMP", 5, 0.2))
    f.line([(0, 0.632), (0.30, 0.642), (0.47, 0.662)], 0.018, "CHROME", 4, centred=True)
    _fog(f, [(0.66, 0.36), (0.90, 0.41), (0.92, 0.30), (0.72, 0.27)], 0.82, 0.33)
    f.centre([(0, 0.36), (0.52, 0.34), (0.46, 0.21), (0, 0.20)], "TRIM", 0)
    r.lamp([(0.69, 0.925), (0.84, 0.92), (0.90, 0.84), (0.92, 0.73), (0.63, 0.70), (0.66, 0.80)], "TAIL", rounds=1, rim="TRIM",
           rim_width=0.006, yaw=10, inner=[([(0.70, 0.79), (0.76, 0.79), (0.77, 0.88), (0.72, 0.88)], "WHITE", 1), (rect(0.80, 0.77, 0.87, 0.86), "LAMP", 1)])
    r.line([(0, 0.872), (0.45, 0.872)], 0.016, "CHROME", 1, rounds=0, centred=True)
    _lid(r, (0, 0.565), (0.56, 0.565), (0.66, 0.82), (0.71, 1.02))
    r.shape(rect(0.70, 0.30, 0.82, 0.325), "TAIL", 0)
    _under(r, (0, 0.285), (0.62, 0.285), (0.78, 0.21), (0, 0.21))


def cobalt(f, r, s, spec):
    _open(f, r, "cobalt")
    f.lamp([(0.87, 0.87), (0.84, 0.85), (0.73, 0.73), (0.66, 0.57), (0.78, 0.575), (0.91, 0.62), (0.935, 0.70), (0.92, 0.80)], "LAMP",
           rounds=1, rim="TRIM", rim_width=0.012, yaw=12, inner=[([(0.70, 0.60), (0.79, 0.605), (0.89, 0.64), (0.88, 0.66), (0.79, 0.625), (0.71, 0.62)], "HEAD")])
    _lens(f, 0.83, 0.715, 0.062)
    f.framed([(0, 0.755), (0.53, 0.755), (0.555, 0.72), (0.46, 0.55), (0.36, 0.52), (0, 0.515)], "CHROME", "TRIM", 0.010, rounds=1,
             pattern=("h", "LAMP", 5, 0.2))
    f.line([(0, 0.672), (0.30, 0.680), (0.53, 0.700)], 0.034, "CHROME", 4, centred=True)
    _fog(f, [(0.74, 0.37), (0.90, 0.385), (0.92, 0.30), (0.76, 0.285)], 0.83, 0.33)
    f.framed([(0, 0.37), (0.48, 0.37), (0.42, 0.25), (0, 0.24)], "TRIM", "TRIM", 0.006, pattern=("h", "CHROME", 2, 0.16))
    r.lamp([(0.74, 0.975), (0.86, 0.985), (0.91, 0.90), (0.92, 0.71), (0.64, 0.695), (0.68, 0.84)], "TAIL", rounds=1, rim="TRIM",
           rim_width=0.007, yaw=8, inner=[([(0.725, 0.80), (0.835, 0.80), (0.845, 0.90), (0.75, 0.90)], "WHITE", 1)])
    _lid(r, (0, 0.595), (0.56, 0.60), (0.62, 0.68), (0.70, 0.95), (0.75, 1.04))
    r.line([(0, 0.505), (0.48, 0.505), (0.37, 0.33), (0, 0.325)], 0.006, "TRIM", 0, rounds=0, centred=True)
    _under(r, (0, 0.25), (0.64, 0.25), (0.74, 0.215), (0, 0.215))


def gentra(f, r, s, spec):
    _open(f, r, "gentra")
    f.lamp([(0.90, 0.79), (0.72, 0.725), (0.62, 0.685), (0.57, 0.605), (0.72, 0.60), (0.90, 0.64), (0.93, 0.71)], "HEAD", rounds=1,
           rim="CHROME", rim_width=0.007, yaw=12)
    _lens(f, 0.81, 0.68, 0.046)
    _lens(f, 0.68, 0.65, 0.030)
    f.framed([(0, 0.72), (0.55, 0.68), (0.50, 0.62), (0.43, 0.54), (0, 0.53)], "TRIM", "TRIM", 0.006, pattern=("h", "LAMP", 5, 0.2))
    f.line([(0, 0.538), (0.43, 0.545), (0.505, 0.635), (0.545, 0.68)], 0.015, "CHROME", 3, rounds=1, centred=True)
    f.disc(0.84, 0.33, 0.034, "HEAD", 1, ring="CHROME", ring_width=0.010)
    f.centre([(0, 0.36), (0.52, 0.36), (0.46, 0.21), (0, 0.21)], "TRIM", 0)
    f.line([(0.58, 0.235), (0.90, 0.24)], 0.010, "CHROME", 0, rounds=0)
    r.lamp([(0.89, 0.86), (0.80, 0.83), (0.42, 0.80), (0.50, 0.71), (0.66, 0.70), (0.90, 0.67), (0.91, 0.76)], "TAIL", rounds=1, rim="TRIM",
           rim_width=0.006, yaw=10, inner=[([(0.52, 0.76), (0.55, 0.725), (0.64, 0.73), (0.65, 0.77)], "WHITE", 1), (rect(0.675, 0.68, 0.69, 0.84), "LAMP"),
                                          (rect(0.74, 0.73, 0.87, 0.78), "LAMP", 1)])
    _lid(r, (0, 0.475), (0.50, 0.49), (0.60, 0.56), (0.69, 0.80), (0.75, 0.93))
    r.line([(0, 0.745), (0.40, 0.745)], 0.012, "CHROME", 1, rounds=0, centred=True)
    r.shape(rect(0.70, 0.265, 0.82, 0.285), "TAIL", 0)
    r.framed([(0.48, 0.16), (0.74, 0.16), (0.76, 0.20), (0.50, 0.205)], "CHROME", "TRIM", 0.008, pair=True)


def onix(f, r, s, spec):
    _open(f, r, "onix")
    f.lamp([(0.89, 0.79), (0.66, 0.71), (0.56, 0.695), (0.48, 0.625), (0.66, 0.595), (0.90, 0.60), (0.925, 0.68)], "LAMP", rounds=1,
           rim="TRIM", rim_width=0.010, yaw=14, inner=[([(0.60, 0.625), (0.90, 0.62), (0.90, 0.638), (0.61, 0.642)], "HEAD")])
    _lens(f, 0.81, 0.69, 0.040)
    _lens(f, 0.68, 0.672, 0.028)
    f.framed([(0, 0.69), (0.54, 0.70), (0.45, 0.615), (0, 0.58)], "TRIM", "TRIM", 0.006, pattern=("h", "LAMP", 3, 0.25))
    f.line([(0, 0.565), (0.44, 0.600), (0.50, 0.625)], 0.008, "CHROME", 2, centred=True)
    f.framed([(0, 0.54), (0.52, 0.54), (0.595, 0.49), (0.46, 0.23), (0, 0.215)], "TRIM", "TRIM", 0.012, rounds=1, pattern=("mesh", "LAMP", 0.04, 0.45))
    _fog(f, [(0.62, 0.30), (0.64, 0.25), (0.93, 0.245), (0.94, 0.39), (0.89, 0.39)], 0.85, 0.315)
    r.lamp([(0.71, 0.92), (0.84, 0.93), (0.90, 0.88), (0.92, 0.73), (0.63, 0.70), (0.67, 0.82)], "TAIL", rounds=1, rim="TRIM", rim_width=0.007, yaw=10)
    r.disc(0.775, 0.835, 0.036, "WHITE", 3, ring="LAMP", yaw=10)
    _lid(r, (0, 0.595), (0.56, 0.595), (0.62, 0.66), (0.71, 0.95), (0.73, 1.03))
    r.line([(0, 0.490), (0.46, 0.490)], 0.012, "TRIM", 0, rounds=0, centred=True)
    _under(r, (0, 0.25), (0.66, 0.25), (0.73, 0.20), (0, 0.20))


def monza(f, r, s, spec):
    _open(f, r, "monza")
    f.lamp([(0.90, 0.79), (0.72, 0.725), (0.56, 0.695), (0.60, 0.62), (0.90, 0.595), (0.93, 0.68)], "LAMP", rounds=1, rim="CHROME",
           rim_width=0.010, yaw=14, inner=[([(0.63, 0.635), (0.90, 0.615), (0.90, 0.635), (0.64, 0.652)], "HEAD")])
    _lens(f, 0.81, 0.69, 0.036)
    _lens(f, 0.69, 0.68, 0.028)
    f.framed([(0, 0.70), (0.50, 0.71), (0.575, 0.67), (0.46, 0.52), (0.38, 0.505), (0, 0.49)], "TRIM", "TRIM", 0.006, pattern=("h", "LAMP", 6, 0.25))
    f.line([(0, 0.484), (0.38, 0.498), (0.46, 0.515), (0.58, 0.67), (0.53, 0.705)], 0.014, "CHROME", 3, rounds=1, centred=True)
    _fog(f, [(0.60, 0.34), (0.72, 0.385), (0.90, 0.40), (0.92, 0.30), (0.70, 0.275)], 0.85, 0.335)
    f.centre([(0, 0.36), (0.48, 0.34), (0.58, 0.24), (0, 0.22)], "TRIM", 0)
    f.line([(0.56, 0.225), (0.92, 0.245)], 0.012, "CHROME", 1, rounds=0)
    r.lamp([(0.89, 0.955), (0.66, 0.91), (0.44, 0.875), (0.56, 0.825), (0.90, 0.79), (0.92, 0.88)], "TAIL", rounds=1, rim="TRIM", rim_width=0.006,
           yaw=10, inner=[([(0.56, 0.86), (0.66, 0.85), (0.66, 0.872), (0.58, 0.878)], "WHITE"), ([(0.74, 0.855), (0.89, 0.86), (0.89, 0.885), (0.74, 0.878)], "WHITE"),
                          (rect(0.69, 0.80, 0.703, 0.92), "LAMP")])
    _lid(r, (0, 0.585), (0.56, 0.60), (0.66, 0.72), (0.70, 0.95), (0.74, 1.05))
    r.shape(rect(0.66, 0.33, 0.86, 0.355), "TAIL", 0)
    _under(r, (0, 0.29), (0.70, 0.27), (0.80, 0.21), (0, 0.20))


def malibu1(f, r, s, spec):
    _open(f, r, "malibu1")
    f.lamp([(0.93, 0.85), (0.74, 0.775), (0.60, 0.72), (0.56, 0.69), (0.66, 0.665), (0.92, 0.665), (0.945, 0.75)], "LAMP", rounds=1,
           rim="CHROME", rim_width=0.008, yaw=12, inner=[([(0.64, 0.69), (0.92, 0.685), (0.92, 0.702), (0.65, 0.705)], "HEAD")])
    _lens(f, 0.84, 0.75, 0.036)
    _lens(f, 0.725, 0.728, 0.026)
    f.framed([(0, 0.74), (0.48, 0.745), (0.555, 0.685), (0.50, 0.61), (0.36, 0.565), (0, 0.55)], "CHROME", "TRIM", 0.018, rounds=1,
             pattern=("h", "LAMP", 5, 0.25))
    _fog(f, [(0.56, 0.35), (0.74, 0.42), (0.92, 0.47), (0.94, 0.33), (0.70, 0.28)], 0.84, 0.375, 0.036)
    f.centre([(0, 0.34), (0.48, 0.34), (0.55, 0.24), (0, 0.22)], "TRIM", 0)
    f.line([(0.58, 0.225), (0.93, 0.27)], 0.012, "CHROME", 1, rounds=0)
    r.lamp([(0.87, 0.97), (0.74, 0.92), (0.42, 0.875), (0.46, 0.82), (0.66, 0.80), (0.93, 0.765), (0.95, 0.88)], "TAIL", rounds=1, rim="TRIM",
           rim_width=0.006, yaw=10, inner=[([(0.50, 0.85), (0.53, 0.83), (0.65, 0.825), (0.65, 0.865)], "WHITE", 1), (rect(0.685, 0.78, 0.70, 0.93), "LAMP"),
                                          ([(0.75, 0.88), (0.89, 0.92), (0.89, 0.89), (0.75, 0.86)], "WHITE")])
    _lid(r, (0, 0.565), (0.50, 0.58), (0.64, 0.66), (0.71, 0.92), (0.77, 1.04))
    r.shape(rect(0.70, 0.305, 0.84, 0.327), "TAIL", 0)
    r.framed([(0.50, 0.225), (0.74, 0.225), (0.80, 0.27), (0.54, 0.28)], "CHROME", "TRIM", 0.008, pair=True)


def malibu2(f, r, s, spec):
    _open(f, r, "malibu2")
    f.lamp([(0.92, 0.70), (0.70, 0.64), (0.60, 0.575), (0.66, 0.535), (0.91, 0.55), (0.955, 0.62)], "LAMP", rounds=1, rim="CHROME",
           rim_width=0.007, yaw=14, inner=[([(0.65, 0.548), (0.90, 0.562), (0.935, 0.655), (0.915, 0.66), (0.885, 0.58), (0.66, 0.565)], "HEAD")])
    _lens(f, 0.82, 0.625, 0.030)
    _lens(f, 0.71, 0.60, 0.024)
    f.framed([(0, 0.625), (0.60, 0.60), (0.52, 0.50), (0, 0.48)], "TRIM", "TRIM", 0.005, pattern=("h", "LAMP", 4, 0.3))
    f.line([(0, 0.472), (0.48, 0.492), (0.60, 0.545)], 0.012, "CHROME", 3, rounds=1, centred=True)
    f.framed([(0, 0.44), (0.56, 0.455), (0.62, 0.41), (0.52, 0.25), (0.38, 0.20), (0, 0.185)], "TRIM", "TRIM", 0.006, pattern=("h", "CHROME", 6, 0.16))
    f.shape([(0.70, 0.30), (0.95, 0.42), (0.95, 0.27), (0.80, 0.21)], "TRIM", 0)
    f.line([(0.76, 0.300), (0.92, 0.365)], 0.036, "HEAD", 1, rounds=0)
    f.line([(0.76, 0.265), (0.93, 0.325)], 0.008, "CHROME", 1, rounds=0)
    r.lamp([(0.90, 0.90), (0.80, 0.87), (0.42, 0.83), (0.47, 0.765), (0.66, 0.755), (0.95, 0.72), (0.965, 0.80)], "TAIL", rounds=1, rim="TRIM",
           rim_width=0.007, yaw=10, inner=[([(0.52, 0.80), (0.54, 0.778), (0.66, 0.77), (0.65, 0.80)], "WHITE", 1), (rect(0.695, 0.73, 0.71, 0.88), "LAMP"),
                                          ([(0.76, 0.77), (0.90, 0.75), (0.91, 0.79), (0.77, 0.80)], "LAMP", 1)])
    r.line([(0, 0.835), (0.42, 0.832)], 0.010, "CHROME", 1, rounds=0, centred=True)
    _lid(r, (0, 0.505), (0.50, 0.53), (0.64, 0.62), (0.70, 0.76), (0.75, 0.97))
    r.shape(rect(0.72, 0.25, 0.88, 0.27), "TAIL", 0)
    _under(r, (0, 0.27), (0.48, 0.27), (0.54, 0.155), (0, 0.15))
    r.framed([(0.50, 0.235), (0.57, 0.165), (0.80, 0.165), (0.84, 0.235)], "CHROME", "TRIM", 0.008, pair=True)


def champion(f, r, s, spec):
    _open(f, r, "champion")
    f.lamp([(0.92, 0.715), (0.75, 0.645), (0.62, 0.61), (0.58, 0.53), (0.66, 0.505), (0.93, 0.555), (0.95, 0.64)], "LAMP", rounds=1, rim="TRIM",
           rim_width=0.007, yaw=14, inner=[([(0.60, 0.532), (0.66, 0.515), (0.92, 0.565), (0.915, 0.582), (0.66, 0.533), (0.61, 0.548)], "HEAD")])
    _lens(f, 0.82, 0.620, 0.030)
    _lens(f, 0.71, 0.590, 0.028)
    f.framed([(0, 0.625), (0.61, 0.61), (0.55, 0.53), (0.48, 0.47), (0, 0.445)], "TRIM", "TRIM", 0.006, pattern=("h", "LAMP", 6, 0.25))
    f.line([(0, 0.438), (0.48, 0.462), (0.55, 0.52), (0.60, 0.585)], 0.010, "CHROME", 3, rounds=1, centred=True)
    f.shape([(0.71, 0.22), (0.78, 0.30), (0.92, 0.33), (0.95, 0.30), (0.94, 0.19), (0.76, 0.18)], "TRIM", 0, rounds=1)
    f.line([(0.76, 0.235), (0.93, 0.255)], 0.008, "LAMP", 1, rounds=0)
    f.centre([(0, 0.20), (0.57, 0.215), (0.56, 0.15), (0, 0.14)], "TRIM", 0)
    _light_bar(r, 0.813, [(0, 0.85), (0.70, 0.85), (0.88, 0.875), (0.95, 0.845), (0.96, 0.74), (0.75, 0.755), (0.42, 0.775), (0, 0.78)],
               [(0.46, 0.825), (0.92, 0.858), (0.95, 0.755), (0.80, 0.768), (0.48, 0.788)])
    _lid(r, (0, 0.455), (0.58, 0.465), (0.68, 0.53), (0.72, 0.66), (0.73, 0.92))
    r.shape(rect(0.64, 0.285, 0.92, 0.305), "TAIL", 0)
    _under(r, (0, 0.19), (0.74, 0.18), (0.80, 0.15), (0, 0.15))


def _light_bar(r, z, band, lamp):
    """Tail lamps joined by a red line across the boot, in a black band."""
    r.centre(band, "TRIM", 0)
    r.lamp(lamp, "TAIL", 1, rounds=1, yaw=10)
    x0, z1 = lamp[0]
    z0 = lamp[-1][1]
    r.shape([(x0 + 0.05, (z0 + z1) / 2 - 0.006), (0.90, (z0 + z1) / 2 - 0.004), (0.90, (z0 + z1) / 2 + 0.008), (x0 + 0.05, (z0 + z1) / 2 + 0.004)], "LAMP", 3, yaw=10)
    r.line([(0, z), (x0 + 0.02, z)], 0.020, "TAIL", 1, rounds=0, centred=True)


def chazor(f, r, s, spec):
    _open(f, r, "chazor")
    f.lamp([(0.92, 0.80), (0.72, 0.705), (0.60, 0.625), (0.50, 0.595), (0.62, 0.575), (0.92, 0.64), (0.95, 0.715)], "LAMP", rounds=1, rim="TRIM",
           rim_width=0.007, yaw=14, inner=[([(0.54, 0.595), (0.62, 0.587), (0.91, 0.65), (0.905, 0.668), (0.62, 0.605)], "HEAD")])
    _lens(f, 0.84, 0.700, 0.030)
    _lens(f, 0.73, 0.665, 0.026)
    f.centre([(0, 0.68), (0.57, 0.67), (0.49, 0.595), (0.60, 0.50), (0, 0.50)], "TRIM", 0)
    f.framed([(0, 0.52), (0.58, 0.51), (0.72, 0.37), (0.59, 0.215), (0, 0.20)], "TRIM", "TRIM", 0.006, layer=1, pattern=("h", "CHROME", 7, 0.15))
    f.line([(0.64, 0.46), (0.725, 0.37), (0.62, 0.245)], 0.014, "CHROME", 4, rounds=1)
    f.shape([(0.84, 0.31), (0.95, 0.27), (0.96, 0.47), (0.90, 0.46)], "TRIM", 0)
    _light_bar(r, 0.880, [(0, 0.905), (0.70, 0.905), (0.90, 0.925), (0.95, 0.89), (0.96, 0.80), (0.75, 0.80), (0.42, 0.82), (0.36, 0.855), (0, 0.858)],
               [(0.44, 0.868), (0.92, 0.908), (0.95, 0.815), (0.76, 0.815), (0.46, 0.832)])
    r.line([(0, 0.902), (0.44, 0.902)], 0.008, "CHROME", 2, rounds=0, centred=True)
    _lid(r, (0, 0.515), (0.56, 0.52), (0.66, 0.60), (0.70, 0.80), (0.72, 0.97))
    r.shape(rect(0.64, 0.235, 0.87, 0.256), "TAIL", 1)
    _under(r, (0, 0.222), (0.84, 0.215), (0.86, 0.18), (0, 0.18))


def songplus(f, r, s, spec):
    _open(f, r, "songplus")
    f.lamp([(0.93, 0.91), (0.70, 0.835), (0.56, 0.79), (0.62, 0.735), (0.92, 0.76), (0.95, 0.83)], "LAMP", rounds=1, rim="CHROME", rim_width=0.008,
           yaw=14, inner=[([(0.62, 0.750), (0.91, 0.775), (0.91, 0.795), (0.63, 0.770)], "HEAD")])
    _lens(f, 0.82, 0.832, 0.030)
    _lens(f, 0.71, 0.807, 0.026)
    f.line([(0, 0.775), (0.40, 0.785), (0.58, 0.805)], 0.028, "CHROME", 2, centred=True)
    f.framed([(0, 0.72), (0.68, 0.69), (0.65, 0.58), (0.52, 0.36), (0.44, 0.34), (0, 0.33)], "TRIM", "TRIM", 0.006, pattern=("h", "LAMP", 8, 0.25))
    f.line([(0, 0.335), (0.44, 0.342), (0.52, 0.362), (0.62, 0.50), (0.66, 0.60)], 0.016, "CHROME", 3, rounds=1, centred=True)
    f.shape([(0.74, 0.37), (0.90, 0.39), (0.96, 0.62), (0.90, 0.58)], "TRIM", 0)
    f.line([(0, 0.255), (0.50, 0.265), (0.72, 0.33)], 0.016, "CHROME", 1, rounds=1, centred=True)
    r.lamp([(0.93, 1.07), (0.76, 1.05), (0.50, 1.02), (0.44, 0.99), (0.52, 0.935), (0.78, 0.92), (0.95, 0.92), (0.965, 1.00)], "TAIL", rounds=1,
           rim="TRIM", rim_width=0.007, yaw=10, inner=[([(0.52, 0.965), (0.94, 0.965), (0.94, 0.977), (0.52, 0.977)], "LAMP")])
    r.line([(0, 1.045), (0.78, 1.055)], 0.022, "CHROME", 2, rounds=0, centred=True)
    r.line([(0, 0.985), (0.48, 0.985)], 0.016, "TAIL", 1, rounds=0, centred=True)
    _lid(r, (0, 0.61), (0.62, 0.62), (0.72, 0.72), (0.76, 0.92))
    r.shape(rect(0.68, 0.30, 0.87, 0.325), "TAIL", 1)
    r.line([(0, 0.262), (0.55, 0.262), (0.70, 0.29)], 0.022, "CHROME", 1, rounds=1, centred=True)


def tahoe(f, r, s, spec):
    # the photo shows its nose and tail; the body stays the long estate the real car is
    _open(f, r, "tahoe")
    f.lamp([(0.655, 0.97), (0.90, 0.995), (0.925, 0.875), (0.655, 0.865)], "HEAD", rounds=0, rim="CHROME", rim_width=0.010, yaw=10,
           inner=[(rect(0.69, 0.895, 0.77, 0.95), "LAMP", 1), (rect(0.80, 0.90, 0.88, 0.955), "LAMP", 1)])
    f.lamp([(0.655, 0.850), (0.925, 0.855), (0.905, 0.745), (0.665, 0.735)], "HEAD", rounds=0, rim="CHROME", rim_width=0.010, yaw=10,
           inner=[(rect(0.69, 0.765, 0.80, 0.815), "AMBER", 1), (rect(0.82, 0.775, 0.885, 0.83), "LAMP", 1)])
    f.framed([(0, 0.965), (0.625, 0.965), (0.585, 0.865), (0, 0.860)], "CHROME", "TRIM", 0.014, pattern=("h", "LAMP", 3, 0.25))
    f.framed([(0, 0.845), (0.575, 0.850), (0.53, 0.70), (0.48, 0.655), (0, 0.635)], "CHROME", "TRIM", 0.020, rounds=1, pattern=("h", "LAMP", 5, 0.25))
    f.disc(0.84, 0.44, 0.030, "HEAD", 1, ring="CHROME", ring_width=0.008)
    f.centre([(0, 0.39), (0.60, 0.39), (0.64, 0.29), (0, 0.28)], "TRIM", 0)
    f.line([(0.66, 0.325), (0.92, 0.345)], 0.012, "CHROME", 0, rounds=0)
    r.lamp([(0.79, 1.06), (0.90, 1.045), (0.945, 1.00), (0.94, 0.82), (0.79, 0.80), (0.56, 0.86), (0.56, 0.945), (0.78, 0.985)], "TAIL", rounds=1,
           rim="TRIM", rim_width=0.007, yaw=16, inner=[([(0.60, 0.895), (0.75, 0.885), (0.75, 0.915), (0.60, 0.92)], "WHITE"), (rect(0.80, 0.86, 0.91, 0.90), "WHITE")])
    _lid(r, (0, 0.515), (0.70, 0.525), (0.78, 0.64), (0.80, 1.05))
    r.shape(rect(0.74, 0.43, 0.88, 0.46), "TAIL", 0)
    _under(r, (0, 0.36), (0.80, 0.36), (0.84, 0.27), (0, 0.27))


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


FACES = {name: fn for name, fn in list(globals().items()) if not name.startswith("_") and callable(fn) and hasattr(fn, "__code__")
         and fn.__code__.co_argcount == 4 and fn.__code__.co_varnames[:4] == ("f", "r", "s", "spec")}
