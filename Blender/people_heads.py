"""Heads for build_people.py: modelled faces with eyeballs, lids, lashes, brows, lips and ears, and hair made of locks.

All faces grow from one template (a table of head sections and bumps for every feature). The numbers of a look change the
bumps, never the places, so one drawn skin fits them all. Facing -Y, metres, the neck joint is at z = 1.53.
"""
import math

import numpy as np
from mathutils import Matrix, Vector

# columns of the atlas in 1/16 of its width: (first, count); rows are outfits, 1/8 of the height
CELLS = {"FACE_W": (0, 2), "FACE_M": (2, 2), "SKIN": (4, 1), "HAIR": (5, 1), "GREY": (6, 1), "EYE": (7, 1), "SHOES": (8, 1), "DETAIL": (9, 1),
         "BAG": (10, 1), "DARK": (11, 1), "TOP": (12, 2), "SLEEVE": (14, 1), "LEGS": (15, 1)}


def cell_uv(cell, u, v):
    """A place inside a cell (0..1), kept clear of its neighbours."""
    first, count = CELLS[cell]
    u, v = min(max(u, 0.0), 1.0), min(max(v, 0.0), 1.0)
    pad = 0.05 / count
    return (first + count * (pad + u * (1 - 2 * pad))) / 16, (0.03 + v * 0.94) / 8


# ---------------------------------------------------------------- the skull
#        z      half w  front    back    middle
SECTIONS = np.array([
    (1.4990, 0.0090, -0.0740, -0.0560, -0.066), (1.5025, 0.0200, -0.0820, -0.0420, -0.062), (1.5090, 0.0300, -0.0880, -0.0220, -0.054),
    (1.5210, 0.0410, -0.0915, 0.0060, -0.040), (1.5370, 0.0515, -0.0905, 0.0400, -0.022), (1.5560, 0.0595, -0.0895, 0.0660, -0.006),
    (1.5750, 0.0655, -0.0900, 0.0820, 0.003), (1.5950, 0.0690, -0.0900, 0.0920, 0.007), (1.6150, 0.0715, -0.0890, 0.0980, 0.008),
    (1.6320, 0.0730, -0.0885, 0.1010, 0.008), (1.6520, 0.0745, -0.0910, 0.1035, 0.008), (1.6720, 0.0755, -0.0925, 0.1040, 0.008),
    (1.6920, 0.0750, -0.0900, 0.1020, 0.008), (1.7100, 0.0715, -0.0830, 0.0960, 0.008), (1.7260, 0.0630, -0.0700, 0.0840, 0.008),
    (1.7390, 0.0480, -0.0510, 0.0650, 0.008), (1.7470, 0.0280, -0.0270, 0.0400, 0.008), (1.7500, 0.0080, -0.0040, 0.0180, 0.008)])
EYE_X, EYE_Z, EYE_R = 0.0315, 1.632, 0.0122
MOUTH_Z, MOUTH_W = 1.5655, 0.0245
CROWN = 1.7497


def section(z):
    return [float(np.interp(z, SECTIONS[:, 0], SECTIONS[:, k])) for k in range(1, 5)]


def bump(x, z, cx, cz, sx, sz):
    return math.exp(-((x - cx) / sx) ** 2 - ((z - cz) / sz) ** 2)


def twin(x, z, cx, cz, sx, sz):
    return bump(abs(x), z, cx, cz, sx, sz)


def smooth(a, b, x):
    t = min(max((x - a) / (b - a), 0.0), 1.0)
    return t * t * (3 - 2 * t)


DEFAULT = dict(wide=1.0, jaw=1.0, nose=1.0, nose_w=1.0, hook=0.0, lips=1.0, chin=1.0, brow=1.0, cheek=1.0, hollow=1.0, eye=1.0, slant=0.0, age=0.0, long=1.0)


def relief(x, z, f):
    """How far the face stands out at a place, metres."""
    d = -0.0105 * twin(x, z, EYE_X, EYE_Z, 0.0165, 0.0105)
    d += 0.0036 * f["brow"] * twin(x, z, 0.030, 1.6515, 0.021, 0.0060)
    d -= 0.0015 * bump(x, z, 0, 1.6490, 0.010, 0.0050)
    # the nose: a ridge that grows from the bridge to the tip, wings beside it
    low, high = 1.5865, 1.6460
    if low - 0.010 < z < high + 0.012:
        t = (high - z) / (high - low)
        up = smooth(-0.25, 0.10, t) * (0.0065 + 0.0145 * max(t, 0) ** 1.25) + f["hook"] * 0.004 * math.exp(-((t - 0.42) / 0.2) ** 2)
        up *= 1 - smooth(0.90, 1.13, t)
        width = (0.0062 + 0.0040 * max(t, 0) ** 2) * f["nose_w"]
        d += f["nose"] * up * math.exp(-(abs(x) / width) ** 2.2)
    d += 0.0085 * twin(x, z, 0.0125 * f["nose_w"], 1.5915, 0.0056, 0.0058)
    d += 0.0030 * bump(x, z, 0, 1.5965, 0.0065, 0.0060) * f["nose"]
    d -= 0.0016 * bump(x, z, 0, 1.5785, 0.0030, 0.0050)                             # under the nose
    # the mouth
    d += 0.0028 * bump(x, z, 0, 1.5660, 0.0260, 0.0130)
    side = max(0.0, 1 - (x / MOUTH_W) ** 2)
    bow = 0.0012 * (math.exp(-((abs(x) - 0.006) / 0.005) ** 2) - math.exp(-(x / 0.0028) ** 2))
    d += 0.0036 * f["lips"] * side ** 0.6 * math.exp(-((z - 1.5695 - bow) / 0.0034) ** 2)
    d += 0.0050 * f["lips"] * max(0.0, 1 - (x / 0.0215) ** 2) ** 0.6 * math.exp(-((z - 1.5605) / 0.0040) ** 2)
    line = MOUTH_Z + 0.0006 * math.cos(x / 0.0055) + (x / MOUTH_W) ** 2 * 0.0008
    d -= 0.0046 * smooth(1.16, 0.85, abs(x) / MOUTH_W) * math.exp(-((z - line) / 0.0011) ** 2)
    d -= 0.0022 * twin(x, z, 0.0265, 1.5650, 0.0040, 0.0045)                         # corners
    d -= 0.0038 * bump(x, z, 0, 1.5505, 0.0170, 0.0045)
    d += 0.0055 * f["chin"] * bump(x, z, 0, 1.5235, 0.0165, 0.0110)
    # cheeks
    d += 0.0038 * f["cheek"] * twin(x, z, 0.0450, 1.6100, 0.0150, 0.0120)
    d -= 0.0030 * f["hollow"] * twin(x, z, 0.0480, 1.5780, 0.0120, 0.0140)
    if f["age"]:
        for k in range(12):                                                           # folds from the nose to the mouth, bags, forehead lines
            t = k / 11
            d -= 0.0011 * f["age"] * twin(x, z, 0.0195 + 0.0125 * t ** 0.8, 1.5930 - 0.0300 * t, 0.0022, 0.0034)
        d += 0.0016 * f["age"] * twin(x, z, 0.0320, 1.6180, 0.0110, 0.0030)
        for zf in (1.668, 1.677, 1.686):
            d -= 0.0007 * f["age"] * math.exp(-((z - zf) / 0.0016) ** 2) * smooth(0.045, 0.02, abs(x))
    return d


def surface(a, z, f, face=True):
    """A point of the head at azimuth a (0 = front, positive to +X) and template height z; also its place on the drawn face."""
    hw, front, back, mid = section(z)
    s, c = math.sin(a), math.cos(a)
    e = 2 / 2.25 if c > 0 else 1.0
    x = hw * math.copysign(abs(s) ** e, s)
    y = mid + ((front - mid) * c ** e if c > 0 else (back - mid) * -c)
    tx = x
    if face and c > 0:
        y -= relief(x, z, f) * smooth(0.0, 0.35, c)
    jaw = 1 + (f["jaw"] - 1) * smooth(1.60, 1.53, z)
    x *= f["wide"] * jaw
    # the chin is modelled a little long to give its bumps room, and drawn up here
    zz = z if z > 1.560 else 1.560 - (1.560 - z) * 0.80 * f["long"]
    return Vector((x, y, zz)), tx


def outward(p):
    return Vector((p.x / 0.0765 ** 2, (p.y - 0.008) / 0.098 ** 2, (p.z - 1.628) / 0.125 ** 2)).normalized()


class Head:
    """Collects the faces of one head in a Part of build_people.py."""

    def __init__(self, part, f, woman, seed):
        self.part, self.bm, self.uv, self.woman = part, part.bm, part.uv, woman
        self.f = {**DEFAULT, **f}
        self.open = set()                 # faces whose direction is already right
        self.rnd = np.random.default_rng(seed)
        self.hair = "HAIR"

    def face(self, verts, uvs, out=None):
        f = self.bm.faces.new(verts)
        for loop, uv in zip(f.loops, uvs):
            loop[self.uv].uv = uv
        if out is not None:
            f.normal_update()
            if f.normal.dot(out) < 0:
                f.normal_flip()
            self.open.add(f)
        return f

    # ------------------------------------------------------------ skin
    def skull(self, low=False):
        if low:
            angles = [0, 5, 11, 20, 33, 50, 72, 100, 140]
            rows = [1.499, 1.5025, 1.512, 1.530, 1.5505, 1.5605, 1.5695, 1.583, 1.5945, 1.612, 1.632, 1.6515, 1.674, 1.700, 1.726, 1.742, 1.7497]
        else:
            angles = [2.0 * k for k in range(1, 13)] + [27, 30.5, 35, 40, 46, 53, 61, 70, 80, 92, 107, 125, 150]
            angles = [0] + angles
            rows = [1.499, 1.5010, 1.5035, 1.508, 1.514, 1.521, 1.528, 1.535, 1.5415, 1.5465, 1.5505, 1.554, 1.557, 1.5595, 1.5615, 1.5632,
                    1.5645, 1.5655, 1.5665, 1.5678, 1.5695, 1.5715, 1.574, 1.577, 1.580, 1.583, 1.5855, 1.588, 1.5905, 1.593, 1.5958, 1.599, 1.6025, 1.6065,
                    1.611, 1.616, 1.621, 1.626, 1.631, 1.636, 1.641, 1.646, 1.651, 1.656, 1.662, 1.670, 1.680, 1.692, 1.706, 1.721, 1.735, 1.7497]
        ring = [-a for a in reversed(angles[1:])] + angles + [180]
        cell = "FACE_W" if self.woman else "FACE_M"
        grid = []
        for z in rows:
            row = []
            for a in ring:
                p, tx = surface(math.radians(a), z, self.f)
                row.append((self.bm.verts.new(p), tx, z, abs(a)))
            grid.append(row)
        n = len(ring)

        def uv(v):
            return cell_uv(cell, 0.5 + v[1] / 0.17, (v[2] - 1.49) / 0.27)
        for lo, hi in zip(grid, grid[1:]):
            for i in range(n):
                quad = [lo[i], lo[(i + 1) % n], hi[(i + 1) % n], hi[i]]
                front = max(v[3] for v in quad) <= 90
                self.face([v[0] for v in quad], [uv(v) if front else cell_uv("SKIN", 0.5, 0.5) for v in quad])
        self.grid = grid
        for row in (grid[0], grid[-1]):
            self.face([v[0] for v in row], [cell_uv("SKIN", 0.5, 0.5)] * n)

    def blob(self, at, size, cell, turn=None, seg=10, rings=6, uv=(0.5, 0.5)):
        turn = turn or Matrix.Identity(3)
        at = Vector(at)
        rows = []
        for r in range(1, rings):
            t = math.pi * r / rings
            rows.append([self.bm.verts.new(at + turn @ Vector((size[0] * math.sin(t) * math.cos(a), size[1] * math.sin(t) * math.sin(a), size[2] * math.cos(t))))
                         for a in (2 * math.pi * k / seg for k in range(seg))])
        ends = [self.bm.verts.new(at + turn @ Vector((0, 0, s * size[2]))) for s in (1, -1)]
        c = cell_uv(cell, *uv)

        def put(vs):
            mid = sum((v.co for v in vs), Vector()) / len(vs)
            self.face(vs, [c] * len(vs), mid - at)
        for a, b in zip(rows, rows[1:]):
            for i in range(seg):
                put((a[i], a[(i + 1) % seg], b[(i + 1) % seg], b[i]))
        for end, row in zip(ends, (rows[0], rows[-1])):
            for i in range(seg):
                put((end, row[i], row[(i + 1) % seg]))

    def tube(self, pts, radii, cell, n=6, uv=(0.5, 0.5), flat=1.0):
        pts = [Vector(p) for p in pts]
        rows, side = [], None
        for k, p in enumerate(pts):
            t = (pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)]).normalized()
            if side is None:
                side = t.cross(Vector((0, 0, 1)) if abs(t.z) < 0.8 else Vector((1, 0, 0))).normalized()
            side = (side - t * side.dot(t)).normalized()
            up = t.cross(side)
            rows.append((p, [self.bm.verts.new(p + (side * math.cos(a) + up * math.sin(a) * flat) * radii[k]) for a in (2 * math.pi * i / n for i in range(n))]))
        c = cell_uv(cell, *uv)
        for (pa, a), (pb, b) in zip(rows, rows[1:]):
            for i in range(n):
                vs = (a[i], a[(i + 1) % n], b[(i + 1) % n], b[i])
                self.face(vs, [c] * 4, sum((v.co for v in vs), Vector()) / 4 - (pa + pb) / 2)
        for (p, row), k in ((rows[0], 1), (rows[-1], -2)):
            self.face(row, [c] * n, p - rows[k][0])

    # ------------------------------------------------------------ eyes
    def eyes(self):
        f = self.f
        for s in (-1, 1):
            socket, _ = surface(math.asin(min(0.99, EYE_X / 0.073)), EYE_Z, {**f, "wide": 1.0, "jaw": 1.0})
            r = EYE_R * (0.97 + 0.03 * f["eye"])
            at = Vector((s * EYE_X * f["wide"], socket.y + 0.0058, EYE_Z))
            # the ball: the drawing of the iris is laid on it from the front
            rows, seg = [], 20
            look = Matrix.Rotation(math.radians(s * 2.5), 3, "Z")
            for t in (0, 7, 14, 21, 28, 31, 40, 52, 68, 88):
                t = math.radians(t)
                lift = 1 + 0.045 * smooth(math.radians(31), math.radians(10), t)       # the cornea stands out a little
                rows.append([(math.sin(t) * math.cos(a), -math.cos(t), math.sin(t) * math.sin(a), lift) for a in (2 * math.pi * k / seg for k in range(seg))])
            made = [[self.bm.verts.new(at + look @ Vector(p[:3]) * r * p[3]) for p in row] for row in rows[1:]]
            pole = self.bm.verts.new(at + look @ Vector((0, -1, 0)) * r * rows[0][0][3])

            def uv(p):
                return cell_uv("EYE", 0.5 + p[0] * 0.48, 0.5 + p[2] * 0.48)
            for i in range(seg):
                j = (i + 1) % seg
                self.face((pole, made[0][i], made[0][j]), [uv((0, 0, 0)), uv(rows[1][i]), uv(rows[1][j])], look @ Vector((0, -1, 0)))
                for k in range(len(made) - 1):
                    vs = (made[k][i], made[k][j], made[k + 1][j], made[k + 1][i])
                    self.face(vs, [uv(rows[k + 1][i]), uv(rows[k + 1][j]), uv(rows[k + 2][j]), uv(rows[k + 2][i])], sum((v.co for v in vs), Vector()) / 4 - at)
            # the lids: shells just above the ball, with a real edge
            outer, cuts = 66, 16

            def ball(phi, el, rad):
                phi, el = math.radians(phi), math.radians(el)
                return at + Vector((s * math.sin(phi) * math.cos(el), -math.cos(phi) * math.cos(el), math.sin(el))) * rad
            tilt = 3 + f["slant"]
            edges = {}
            for up in (1, -1):
                strip = []
                for k in range(cuts + 1):
                    phi = -outer + 2 * outer * k / cuts                              # negative = towards the nose
                    arc = math.cos(math.radians(phi / outer * 90)) ** (0.62 if up > 0 else 0.8)
                    corner = tilt * phi / outer
                    edge = corner + (25 * f["eye"] if up > 0 else -19 * f["eye"]) * arc
                    if up > 0 and f["age"]:
                        edge -= 5 * f["age"] * smooth(-10, 50, phi)
                    far = 82 if up > 0 else -80
                    col = [ball(phi, edge, r * 1.012), ball(phi, edge, r * 1.095)]
                    crease = edge + (far - edge) * 0.30
                    col += [ball(phi, edge + (far - edge) * 0.12, r * 1.125), ball(phi, crease, r * (1.115 if up > 0 else 1.12)), ball(phi, edge + (far - edge) * 0.42, r * 1.10),
                            ball(phi, edge + (far - edge) * 0.7, r * 1.06), ball(phi, far, r * 0.95)]
                    strip.append(col)
                edges[up] = [c[1] for c in strip]
                vs = [[self.bm.verts.new(p) for p in col] for col in strip]
                skin = [cell_uv("SKIN", 0.5, 0.5)] * 4
                rim = [cell_uv("SKIN", 0.5, 0.97)] * 4
                for a, b in zip(vs, vs[1:]):
                    for i in range(len(a) - 1):
                        q = (a[i], b[i], b[i + 1], a[i + 1])
                        mid = sum((v.co for v in q), Vector()) / 4
                        self.face(q, rim if i == 0 else skin, Vector((0, 0, -up)) if i == 0 else mid - at)
            # tear corner
            self.blob(ball(-outer + 6, -tilt * 0.8, r * 1.0), (0.0016, 0.0016, 0.0014), "SKIN", seg=6, rings=4, uv=(0.5, 0.97))
            # lashes: fine curved spikes along both edges
            dark = [cell_uv("DARK", 0.5, 0.5)] * 3
            for up, count, length in ((1, 26, 0.0062 if self.woman else 0.0036), (-1, 16, 0.0026 if self.woman else 0.0016)):
                line = edges[up]
                for k in range(count):
                    t = (0.10 + 0.88 * k / (count - 1)) * cuts
                    i = min(int(t), cuts - 1)
                    p = line[i].lerp(line[i + 1], t - i)
                    along = (line[i + 1] - line[i]).normalized()
                    out = (p - at).normalized()
                    grow = (out * 0.9 + Vector((s * 0.55 * (t / cuts - 0.35), 0, up * 0.35))).normalized()
                    size = length * (0.65 + 0.5 * t / cuts)
                    a, b = p - along * 0.00042, p + along * 0.00042
                    mid = p + grow * size * 0.55
                    tip = mid + (grow + Vector((0, 0, up * 0.8))).normalized() * size * 0.5
                    v = [self.bm.verts.new(q) for q in (a, b, mid + along * 0.0003, mid - along * 0.0003, tip)]
                    self.face((v[0], v[1], v[2], v[3]), dark + dark[:1], Vector((0, 0, up)))
                    self.face((v[3], v[2], v[4]), dark, Vector((0, 0, up)))
            # the dark line where the lashes grow
            v = [(self.bm.verts.new(p + (p - at).normalized() * 0.00025), self.bm.verts.new(p + (p - at).normalized() * 0.0004 + Vector((0, 0, 0.0007 if self.woman else 0.0004)))) for p in edges[1]]
            for a, b in zip(v[1:], v[2:]):
                self.face((a[0], b[0], b[1], a[1]), dark + dark[:1], a[0].co - at)

    def brows(self, thick=1.0):
        f = self.f
        for s in (-1, 1):
            for k in range(46 if thick > 0.8 else 34):
                t = (k + self.rnd.uniform(-0.4, 0.4)) / (46 if thick > 0.8 else 34)
                x = 0.0125 + 0.0375 * t
                arch = 1.6478 + 0.0062 * math.sin(math.radians(28 + 108 * t)) + f["slant"] * 0.0002
                half = 0.0030 * thick * (1.0 - 0.72 * max(0, t - 0.25) / 0.75) * (0.75 + 0.25 * min(1, t * 6))
                z = arch + self.rnd.uniform(-half, half)
                p, _ = surface(math.asin(min(0.98, (x / 0.0745))) if x < 0.0745 else 1.5, z, f)
                p.x *= s
                d = Vector((s, 0.30 + 0.5 * t, 1.1 - 1.7 * t)).normalized()
                n = outward(p)
                d = (d - n * d.dot(n)).normalized()
                size = self.rnd.uniform(0.0062, 0.0092)
                self.lock([p + n * 0.0002, p + d * size * 0.5 + n * 0.0011, p + d * size + n * 0.0003], [0.0014, 0.0013, 0.0002], n)

    def nostrils(self):
        f = self.f
        for s in (-1, 1):
            p, _ = surface(math.asin(0.0072 * f["nose_w"] / 0.069), 1.5895, f)
            self.blob((s * 0.0068 * f["nose_w"], p.y + 0.0062, 1.5862), (0.0030, 0.0046, 0.0022), "DARK", seg=8, rings=5)

    def ears(self, size=1.0):
        for s in (-1, 1):
            base = Vector((s * 0.0725 * self.f["wide"], 0.014, 1.622))
            turn = Matrix.Rotation(math.radians(s * -24), 3, "Z") @ Matrix.Rotation(math.radians(10), 3, "X")

            def at(y, z, out):
                return base + turn @ Vector((s * out, y, z)) * size
            # the rim runs from the front over the top down to the lobe
            line = [(-0.004, 0.006, 0.003), (-0.009, 0.014, 0.006), (-0.007, 0.024, 0.009), (0.002, 0.0305, 0.011), (0.012, 0.028, 0.0125), (0.018, 0.018, 0.0135),
                    (0.0175, 0.006, 0.013), (0.013, -0.006, 0.011), (0.008, -0.016, 0.009), (0.002, -0.024, 0.0075), (-0.004, -0.022, 0.005), (-0.006, -0.014, 0.003)]
            self.tube([at(*p) for p in line], [0.0022, 0.0028, 0.0030, 0.0031, 0.0032, 0.0031, 0.0029, 0.0028, 0.0032, 0.0040, 0.0034, 0.0020], "SKIN", 7)
            # inner ridge, the bowl and the tragus
            self.tube([at(*p) for p in ((0.004, 0.020, 0.008), (0.011, 0.013, 0.0105), (0.0115, 0.002, 0.0105), (0.007, -0.009, 0.009), (0.0, -0.013, 0.007))],
                      [0.0018, 0.0030, 0.0031, 0.0028, 0.0018], "SKIN", 6)
            self.blob(at(0.003, 0.003, 0.0035), (0.0050, 0.0150, 0.0270), "SKIN", turn, 10, 6, uv=(0.5, 0.06))
            self.blob(at(-0.006, -0.002, 0.0055), (0.0028, 0.0034, 0.0060), "SKIN", turn, 6, 5)

    # ------------------------------------------------------------ hair
    def lock(self, pts, widths, normal, back=False, cell=None):
        """A lock of hair: a ribbon with a raised middle, `back` closes it underneath."""
        cell = cell or self.hair
        rows = []
        u = self.rnd.uniform(0.06, 0.80)
        for k, p in enumerate(pts):
            t = (pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)])
            t = t.normalized() if t.length > 1e-7 else Vector((0, 0, -1))
            n = outward(p) if len(pts) > 3 else normal
            side = t.cross(n)
            side = side.normalized() if side.length > 1e-6 else Vector((1, 0, 0))
            n = side.cross(t).normalized()
            w = widths[k]
            rows.append(([self.bm.verts.new(q) for q in (p - side * w / 2, p + n * w * 0.30, p + side * w / 2)], n, k / (len(pts) - 1)))
        for (a, na, ta), (b, nb, tb) in zip(rows, rows[1:]):
            for i in (0, 1):
                self.face((a[i], a[i + 1], b[i + 1], b[i]), [cell_uv(cell, u + 0.07 * i, 1 - ta), cell_uv(cell, u + 0.07 * i + 0.07, 1 - ta),
                                                              cell_uv(cell, u + 0.07 * i + 0.07, 1 - tb), cell_uv(cell, u + 0.07 * i, 1 - tb)], na + nb)
            if back:
                self.face([self.bm.verts.new(v.co) for v in (a[0], b[0], b[2], a[2])], [cell_uv(cell, u, 1 - ta), cell_uv(cell, u, 1 - tb), cell_uv(cell, u + 0.14, 1 - tb),
                                                                                       cell_uv(cell, u + 0.14, 1 - ta)], -(na + nb))

    @staticmethod
    def hairline(a, front=1.699, temple=1.674, nape=1.553, burn=1.618):
        a = abs(math.degrees(a))
        return float(np.interp(a, [0, 22, 40, 55, 68, 78, 84, 92, 106, 120, 145, 180],
                               [front, front - 0.0005, front - 0.005, temple, temple - 0.014, burn, burn, 1.652, 1.640, 1.606, nape + 0.008, nape]))

    def scalp(self, a, t, line, lift=0.0):
        """A place on the hairy part: t = 0 at the hairline, 1 on the crown."""
        z0 = self.hairline(a, **line)
        z = z0 + (CROWN - z0) * math.sin(t * math.pi / 2)
        p, _ = surface(a, z, self.f, False)
        n = outward(p)
        return p + n * lift, n

    def cap(self, thick, line, columns=56, rows=9, edge=0.0010, cell=None):
        """The body of the hair: a skin over the scalp, thin at the hairline."""
        cell = cell or self.hair
        self.body, self.line = (lambda a, t: edge + ((thick(a, t) if callable(thick) else thick) - edge) * smooth(0, 0.22, t)), line
        grid = []
        for r in range(rows):
            t = (r / rows) ** 0.9
            row = []
            for k in range(columns):
                a = 2 * math.pi * k / columns - math.pi
                h = thick(a, t) if callable(thick) else thick
                h = edge + (h - edge) * smooth(0, 0.22, t)
                row.append(self.bm.verts.new(self.scalp(a, t, line, h if r else -0.0012)[0]))
            grid.append(row)
        h = thick(0.0, 1.0) if callable(thick) else thick
        top = self.bm.verts.new(self.scalp(0.0, 1.0, line, h)[0])
        c = Vector((0, 0.008, 1.628))

        def uv(k, r):
            return cell_uv(cell, abs((k * 5 / columns) % 2 - 1) * 0.9 + 0.05, 1 - r / rows * 0.8)
        for r in range(rows - 1):
            for k in range(columns):
                j = (k + 1) % columns
                q = (grid[r][k], grid[r][j], grid[r + 1][j], grid[r + 1][k])
                self.face(q, [uv(k, r), uv(k + 1, r), uv(k + 1, r + 1), uv(k, r + 1)], q[0].co - c)
        for k in range(columns):
            self.face((grid[-1][k], grid[-1][(k + 1) % columns], top), [uv(k, rows - 1), uv(k + 1, rows - 1), uv(k, rows)], grid[-1][k].co - c + Vector((0, 0, 0.2)))

    def roots(self, count, line, top=1.0, bottom=0.0):
        """Places spread evenly over the scalp."""
        out = []
        for k in range(count):
            t = bottom + (top - bottom) * (1 - math.sqrt(1 - (k + 0.5) / count))
            a = (k * 2.399963 + self.rnd.uniform(-0.12, 0.12)) % (2 * math.pi) - math.pi
            out.append((a, t))
        return out

    def on_hair(self, p):
        """The scale of the skull's ellipsoid at which a point would lie on top of the cap of hair."""
        a = math.atan2(p.x / 0.0755, -(p.y - 0.008) / 0.098)
        q = Vector((p.x / (0.0765 * self.f["wide"]), (p.y - 0.008) / 0.098, (p.z - 1.628) / 0.125))
        rise = q.z / max(q.length, 1e-6)
        low, high = 1.500, CROWN                          # where the line from the middle of the head through the point leaves the scalp
        for _ in range(11):
            z = (low + high) / 2
            s, _x = surface(a, z, self.f, False)
            s = Vector((s.x / (0.0765 * self.f["wide"]), (s.y - 0.008) / 0.098, (z - 1.628) / 0.125))
            low, high = (z, high) if s.z / s.length < rise else (low, z)
        level = s.length
        z0 = self.hairline(a, **self.line)
        t = 0.0 if z <= z0 else math.asin(min(1.0, (z - z0) / (CROWN - z0))) / (math.pi / 2)
        return level * (1 + self.body(a, t) / 0.098)

    def grow(self, p, d, length, steps, weight=0.25, layer=0.06, curl=0.0, guard=True, turns=2.0, hug=1.60):
        """A lock's line: starts along d, bends under its weight, slides over the head, the neck and the shoulders."""
        pts, d, step = [p.copy()], d.normalized(), length / steps
        phase = self.rnd.uniform(0, 6.28)
        base = p.copy()
        for k in range(steps):
            d = (d + Vector((0, 0, -weight))).normalized()
            if base.z < hug - 0.02:
                d = d.lerp(Vector((0, 0, -1)), 0.45).normalized()
            base = base + d * step
            q = Vector((base.x / (0.0765 * self.f["wide"]), (base.y - 0.008) / 0.098, (base.z - 1.628) / 0.125))
            # above `hug` a lock lies on the head: it rises to its own layer and stays there
            rise = self.on_hair(base) + layer * min(1, (k + 1) / (steps * 0.6)) if base.z > 1.545 else 1 + layer
            if q.length < rise or base.z > hug:
                q = q * (rise / max(q.length, 1e-6))
                base = Vector((q.x * 0.0765 * self.f["wide"], q.y * 0.098 + 0.008, q.z * 0.125 + 1.628))
            if guard and base.y < -0.030 and base.z < 1.690:
                side = math.copysign(1, base.x if abs(base.x) > 0.002 else p.x)
                base.x = side * max(abs(base.x), 0.0665 * self.f["wide"] + layer * 0.05)
                base.y = max(base.y, -0.066)
            if base.z < 1.52:
                r = math.hypot(base.x, base.y - 0.012)
                need = 0.074 + 0.030 * smooth(1.50, 1.42, base.z) + layer * 0.06
                if r < need:
                    base.x, base.y = base.x * need / r, (base.y - 0.012) * need / r + 0.012
            d = (base - pts[-1]).normalized() if (base - pts[-1]).length > 1e-6 and not curl else d
            q = base.copy()
            if curl:
                n = outward(base)
                w = phase + turns * 2 * math.pi * (k + 1) / steps
                q += (d.cross(n).normalized() * math.cos(w) + n * (0.6 + 0.6 * math.sin(w))) * curl
            pts.append(q)
        return pts

    @staticmethod
    def taper(width, steps, tip=0.15):
        return [width * (0.75 + 0.25 * min(1, k * 2 / steps)) * (1 if k < steps * 0.45 else 1 - (1 - tip) * ((k / steps - 0.45) / 0.55) ** 1.4) for k in range(steps + 1)]

    def short(self, count, line, comb, length, width=0.011, layer=0.05, lift=0.4, weight=0.10, steps=4, curl=0.0, thick=0.0):
        """Short hair: comb(a, t, p) says where each lock lies."""
        for a, t in self.roots(count, line, 0.99, 0.015):
            p, n = self.scalp(a, t, line, thick * smooth(0, 0.25, t))
            d = comb(a, t, p)
            d = (d - n * d.dot(n)).normalized() + n * lift
            size = (length(a, t) if callable(length) else length) * self.rnd.uniform(0.8, 1.2)
            pts = self.grow(p, d, size, steps, weight, layer * self.rnd.uniform(0.6, 1.4), curl, False, 1.4, 1.53)
            self.lock(pts, self.taper(width * self.rnd.uniform(0.8, 1.2), steps), n)

    def long(self, count, line, length, width=0.017, parting=0.0, layer=(0.05, 0.16), steps=9, curl=0.0, weight=0.22, back=True, turns=3.0, sweep=0.0):
        """Long hair falling from a parting."""
        for a, t in self.roots(count, line, 1.0, 0.0):
            p, n = self.scalp(a, t, line, 0.004)
            side = 1 if p.x > parting else -1
            d = Vector((side * (0.9 if p.y < 0.03 else 0.35), 0.25 + sweep if p.y < 0.03 else 0.5, -0.25))
            d = d - n * d.dot(n) + n * 0.12
            size = (length(a, t) if callable(length) else length) * self.rnd.uniform(0.92, 1.06)
            lay = layer[0] + (layer[1] - layer[0]) * t * self.rnd.uniform(0.75, 1.15)
            size += max(0.0, p.z - 1.66) * 0.9
            pts = self.grow(p, d, size, steps, weight, lay, curl, True, turns, 1.585)
            self.lock(pts, self.taper(width * self.rnd.uniform(0.8, 1.2), steps, 0.5), n, back)

    def beard(self, count, length, low=1.500, high=1.605, moustache=True, chin_only=False):
        """Short locks on the jaw, the chin and above the lip, over a skin of hair."""
        def edge(deg):
            return float(np.interp(deg, [0, 14, 22, 40, 62, 80], [1.5525, 1.5530, 1.5600, 1.572, 1.594, 1.612]))
        copies = {}

        def lifted(v):
            if v not in copies:
                copies[v] = self.bm.verts.new(v.co + outward(v.co) * 0.0014)
            return copies[v]
        c = cell_uv(self.hair, 0.4, 0.4)
        for lo, hi in zip(self.grid, self.grid[1:]):
            for i in range(len(lo)):
                q = (lo[i], lo[(i + 1) % len(lo)], hi[(i + 1) % len(lo)], hi[i])
                if all(v[3] < 84 and v[2] < edge(v[3]) - 0.001 for v in q):
                    self.face([lifted(v[0]) for v in q], [c] * 4, outward(q[0][0].co))
        made = 0
        while made < count:
            a, z = self.rnd.uniform(-1.45, 1.45), self.rnd.uniform(low, high)
            deg = abs(math.degrees(a))
            top = edge(deg)
            if z > top or (chin_only and deg > 24):
                continue
            made += 1
            p, _ = surface(a, z, self.f)
            n = outward(p)
            n = Vector((n.x, n.y, n.z * 0.4)).normalized()
            d = Vector((-0.15 * math.copysign(1, a) if deg > 20 else 0, -0.12, -1))
            size = length * (1.0 + 0.8 * smooth(45, 0, deg)) * self.rnd.uniform(0.75, 1.25)
            pts = [p - n * 0.0006]
            for k in range(2):
                pts.append(pts[-1] + (d + n * (0.50 - 0.35 * k)).normalized() * size / 2)
            self.lock(pts, [0.0054, 0.0054, 0.0008], n)
        if moustache:
            self.moustache()

    def moustache(self, size=1.0):
        for k in range(70):
            s = -1 if k % 2 else 1
            x = self.rnd.uniform(0.0008, 0.0225)
            z = 1.5765 + self.rnd.uniform(-0.0022, 0.0040) * (1 - x / 0.034) - 0.14 * max(0, x - 0.010)
            p, _ = surface(math.asin(x / 0.0655), z, self.f)
            p.x *= s
            n = Vector((s * x * 9, -1, 0)).normalized()
            d = Vector((s * (0.35 + 26 * x), 0, -0.9)).normalized()
            q = [p, p + d * 0.0048 * size + n * 0.0020, p + d * 0.0098 * size + n * 0.0014]
            self.lock(q, [0.0030, 0.0032, 0.0006], n)

    def glasses(self, round_=True):
        c = cell = "DARK"
        y = surface(0.0, 1.6430, self.f)[0].y - 0.0016
        for s in (-1, 1):
            w, h = (0.0215, 0.0205) if round_ else (0.0250, 0.0165)
            pts = []
            for k in range(25):
                a = 2 * math.pi * k / 24
                e = 1.0 if round_ else 0.62
                x = w * math.copysign(abs(math.cos(a)) ** e, math.cos(a))
                pts.append(Vector((s * (0.0325 * self.f["wide"] + x), y - 0.0050 + 0.006 * ((x + w) / (2 * w)) ** 2, 1.6310 + h * math.copysign(abs(math.sin(a)) ** e, math.sin(a)))))
            self.tube(pts, [0.0011] * 25, c, 5)
            hinge = Vector((s * (0.0325 * self.f["wide"] + w), y + 0.001, 1.637))
            self.tube([hinge, Vector((s * 0.0775 * self.f["wide"], -0.045, 1.638)), Vector((s * 0.0790 * self.f["wide"], 0.004, 1.640)), Vector((s * 0.0785 * self.f["wide"], 0.024, 1.628))],
                      [0.0012, 0.0014, 0.0014, 0.0011], cell, 5)
        self.tube([(-0.0115, y - 0.0050, 1.634), (0, y - 0.0066, 1.6365), (0.0115, y - 0.0050, 1.634)], [0.0011, 0.0012, 0.0011], c, 5)

    def doppi(self):
        """The four-sided cap: black with white embroidery."""
        rows = []
        n = 40
        for z, r, sq, up in ((1.688, 1.0, 0.0, 0), (1.713, 1.01, 0.25, 0), (1.735, 0.985, 0.7, 0), (1.744, 0.93, 0.9, 0), (1.763, 0.52, 0.9, 1), (1.772, 0.05, 0.9, 1)):
            row = []
            for k in range(n):
                a = 2 * math.pi * k / n + math.pi / 4
                e = 1 - 0.30 * sq
                x, y = math.copysign(abs(math.cos(a)) ** e, math.cos(a)), math.copysign(abs(math.sin(a)) ** e, math.sin(a))
                fold = 0.004 * up * (abs(math.cos(2 * a)) ** 6 if r > 0.1 else 0)
                row.append(self.bm.verts.new(Vector((x * 0.0815 * r * self.f["wide"], y * 0.101 * r + 0.008, z + fold + (0.004 if y < 0 and z < 1.70 else 0)))))
            rows.append(row)
        c = Vector((0, 0.008, 1.66))
        for a, b in zip(rows, rows[1:]):
            for i in range(n):
                q = (a[i], a[(i + 1) % n], b[(i + 1) % n], b[i])
                self.face(q, [cell_uv("DARK", 0.5, 0.5)] * 4, sum((v.co for v in q), Vector()) / 4 - c)
        self.face(rows[-1], [cell_uv("DARK", 0.5, 0.5)] * n, Vector((0, 0, 1)))
        white = cell_uv("EYE", 0.02, 0.02)

        def stitch(pts, w):
            pts = [Vector(p) for p in pts]
            verts = []
            for k, p in enumerate(pts):
                t = (pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)]).normalized()
                o = (p - c).normalized()
                verts.append([self.bm.verts.new(p + o * 0.0009 + t.cross(o).normalized() * x * w[k]) for x in (-0.5, 0.5)])
            for a, b in zip(verts, verts[1:]):
                self.face((a[0], a[1], b[1], b[0]), [white] * 4, a[0].co - c)

        def wall(a, z):
            sq = float(np.interp(z, [1.688, 1.713, 1.735], [0, 0.25, 0.7]))
            r = float(np.interp(z, [1.688, 1.713, 1.735, 1.744], [1.0, 1.01, 0.985, 0.93]))
            e = 1 - 0.30 * sq
            x, y = math.copysign(abs(math.cos(a)) ** e, math.cos(a)), math.copysign(abs(math.sin(a)) ** e, math.sin(a))
            return Vector((x * 0.0815 * r * self.f["wide"], y * 0.101 * r + 0.008, z + (0.004 if y < 0 and z < 1.70 else 0)))
        for k in range(16):                                                           # little arches round the band
            m = 2 * math.pi * k / 16
            stitch([wall(m + math.radians(9.5) * math.cos(t), 1.699 + 0.016 * math.sin(t)) for t in (math.pi * i / 8 for i in range(9))], [0.0018] * 9)
            stitch([wall(m, 1.701), wall(m, 1.7045), wall(m, 1.709)], [0.0010, 0.0034, 0.0008])
        for k in range(4):                                                            # a pepper on every side of the top
            a = math.pi / 2 * k
            d, s = Vector((math.cos(a) * 0.0815, math.sin(a) * 0.101, 0)), Vector((-math.sin(a), math.cos(a), 0))
            pts, w = [], []
            for i in range(11):
                t = i / 10
                pts.append(Vector((0, 0.008, 0)) + d * (0.80 - 0.50 * t) + s * (0.016 * math.sin(t * 3.4) - 0.006) + Vector((0, 0, float(np.interp(0.80 - 0.50 * t, [0.05, 0.52, 0.93], [1.772, 1.7645, 1.7455])))))
                w.append(0.0008 + 0.0105 * math.sin(math.pi * min(1, t * 1.05) ** 0.75))
            stitch(pts, w)

    def scarf(self, cell="TOP"):
        """A headscarf: tied at the nape, folds round the face and down on the shoulders."""
        columns, rows = 60, 15
        grid = []
        for r in range(rows):
            t = r / (rows - 1)
            row = []
            for k in range(columns):
                a = 2 * math.pi * k / columns - math.pi
                deg = abs(math.degrees(a))
                z0 = float(np.interp(deg, [0, 25, 45, 60, 75, 90, 120, 180], [1.700, 1.697, 1.684, 1.655, 1.600, 1.560, 1.500, 1.455]))
                z = z0 + (CROWN - z0) * math.sin(t * math.pi / 2)
                p, _ = surface(a, max(z, 1.560), self.f, False)
                p.z = z
                n = outward(Vector((p.x, p.y, max(z, 1.60))))
                fold = 0.0022 * math.sin(deg * 0.35 + z * 90) * smooth(20, 90, deg) + 0.0012 * math.sin(deg * 0.9 + z * 160)
                h = 0.0085 + fold - 0.0070 * smooth(0.10, 0.0, t)
                p = p + n * h
                if z < 1.56 and deg > 60:                                              # drawn in to the neck
                    q = smooth(1.56, 1.46, z)
                    p.x *= 1 - 0.18 * q
                    p.y = p.y * (1 - 0.25 * q)
                row.append(self.bm.verts.new(p))
            grid.append(row)
        c = Vector((0, 0.008, 1.62))

        def uv(k, r):
            return cell_uv(cell, 0.15 + 0.8 * abs((k * 2 / columns) % 2 - 1), 0.15 + 0.7 * r / rows)
        for r in range(rows - 1):
            for k in range(columns):
                j = (k + 1) % columns
                q = (grid[r][k], grid[r][j], grid[r + 1][j], grid[r + 1][k])
                self.face(q, [uv(k, r), uv(k + 1, r), uv(k + 1, r + 1), uv(k, r + 1)], sum((v.co for v in q), Vector()) / 4 - Vector((0, 0.008, min(q[0].co.z, 1.62))))
        self.blob((0, 0.092, 1.500), (0.022, 0.016, 0.016), cell, seg=10, rings=6)
        for s in (-1, 1):
            q = [Vector((0, 0.098, 1.500)), Vector((s * 0.016, 0.112, 1.470)), Vector((s * 0.026, 0.118, 1.430)), Vector((s * 0.032, 0.122, 1.390))]
            self.lock(q, [0.018, 0.034, 0.042, 0.050], Vector((0, 1, 0)), True, "BAG" if cell == "BAG" else cell)

    def bun(self, at, size):
        self.blob(at, size, self.hair, seg=14, rings=8, uv=(0.5, 0.6))
        c = Vector(at)
        for k in range(34):
            a, tilt = k * 2.4, self.rnd.uniform(-0.9, 0.9)
            pts = []
            for i in range(6):
                w = a + i * 0.42
                p = Vector((math.cos(w) * math.cos(tilt), 0.62 * math.sin(tilt) + 0.25, math.sin(w) * math.cos(tilt)))
                pts.append(c + Vector((p.x * size[0], p.y * size[1], p.z * size[2])) * 1.05)
            rows = self.taper(0.011, 5)
            for q in range(1):
                self.ribbon(pts, rows, c)

    def ribbon(self, pts, widths, centre):
        u = self.rnd.uniform(0.06, 0.8)
        rows = []
        for k, p in enumerate(pts):
            t = (pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)]).normalized()
            n = (p - centre).normalized()
            s = t.cross(n).normalized()
            rows.append([self.bm.verts.new(q) for q in (p - s * widths[k] / 2, p + n * widths[k] * 0.3, p + s * widths[k] / 2)])
        for k, (a, b) in enumerate(zip(rows, rows[1:])):
            for i in (0, 1):
                self.face((a[i], a[i + 1], b[i + 1], b[i]), [cell_uv(self.hair, u + 0.07 * i, 1 - k / 6), cell_uv(self.hair, u + 0.07 + 0.07 * i, 1 - k / 6),
                                                              cell_uv(self.hair, u + 0.07 + 0.07 * i, 0.85 - k / 6), cell_uv(self.hair, u + 0.07 * i, 0.85 - k / 6)], a[1].co - centre)


# ---------------------------------------------------------------- the looks
def side_comb(a, t, p):
    if t < 0.42 or abs(math.degrees(a)) > 110:
        return Vector((0, 0.45, -1))
    return Vector((-1.0, 0.55, 0.1)) if p.x < 0.028 else Vector((0.8, 0.5, -0.4))


def back_comb(a, t, p):
    return Vector((p.x * 3, 1.0, 0.05)) if t > 0.30 and abs(math.degrees(a)) < 100 else Vector((0, 0.7, -0.75))


def forward_comb(a, t, p):
    return Vector((p.x * 2 + 0.25, -1.0, 0)) if t > 0.40 else Vector((0, 0.3, -1))


MEN = [
    dict(face=dict(), brow=1.0, style="side"),
    dict(face=dict(wide=1.03, jaw=1.07, nose=1.08, hook=0.6, lips=0.85, chin=1.2, brow=1.4), brow=1.25, style="slick", beard=(480, 0.0095)),
    dict(face=dict(wide=0.98, jaw=0.95, nose=0.95, nose_w=1.15, lips=1.25, cheek=1.2, hollow=0.4, eye=1.06), brow=1.0, style="curly"),
    dict(face=dict(wide=1.05, jaw=1.10, nose=0.98, nose_w=1.12, lips=0.95, brow=1.3, hollow=0.2, chin=0.9), brow=1.1, style="buzz", glasses=False),
    dict(face=dict(wide=1.0, jaw=1.02, nose=1.12, hook=0.8, nose_w=1.1, lips=0.75, age=0.8, hollow=1.3, eye=0.93), brow=1.1, style="receding", moustache=True, glasses=True, grey=True),
    dict(face=dict(wide=1.0, jaw=0.98, nose=1.1, nose_w=1.12, lips=0.7, age=1.0, hollow=1.5, eye=0.9), brow=1.2, style="doppi", beard=(460, 0.018), grey=True),
]
WOMEN = [
    dict(face=dict(wide=0.95, jaw=0.90, nose=0.82, nose_w=0.88, lips=1.35, chin=0.8, brow=0.35, cheek=1.2, hollow=0.7, eye=1.16, slant=2), brow=0.62, style="long"),
    dict(face=dict(wide=0.97, jaw=0.92, nose=0.86, nose_w=0.95, lips=1.2, chin=0.7, brow=0.3, cheek=1.35, hollow=0.3, eye=1.14, slant=3), brow=0.6, style="bob"),
    dict(face=dict(wide=0.94, jaw=0.88, nose=0.90, nose_w=0.86, lips=1.15, chin=0.95, brow=0.4, cheek=1.1, hollow=1.0, eye=1.10, slant=1), brow=0.55, style="bun", glasses=True),
    dict(face=dict(wide=0.96, jaw=0.93, nose=0.88, nose_w=0.98, lips=1.5, chin=0.75, brow=0.3, cheek=1.25, hollow=0.5, eye=1.18, slant=2), brow=0.65, style="wavy"),
    dict(face=dict(wide=0.98, jaw=0.96, nose=0.95, nose_w=1.0, lips=0.95, chin=0.8, brow=0.4, cheek=1.1, hollow=0.8, eye=1.0, age=0.55), brow=0.6, style="scarf"),
    dict(face=dict(wide=0.95, jaw=0.91, nose=0.84, nose_w=0.90, lips=1.2, chin=0.9, brow=0.35, cheek=1.2, hollow=0.8, eye=1.15, slant=4), brow=0.6, style="tail"),
]


def build(part, woman, number, low=False):
    """Fills `part` with head `number`; returns the faces that must keep their direction."""
    look = (WOMEN if woman else MEN)[number]
    h = Head(part, look["face"], woman, 40 + number + (100 if woman else 0))
    if look.get("grey"):
        h.hair = "GREY"
    h.skull(low)
    style = look["style"]
    if not low:
        h.eyes()
        h.brows(look["brow"])
        h.nostrils()
    if style != "scarf":
        if style in ("long", "bob", "wavy"):
            pass                                                                        # the hair covers them
        elif low:
            for s in (-1, 1):
                h.blob((s * 0.080 * h.f["wide"], 0.018, 1.623), (0.006, 0.016, 0.029), "SKIN", Matrix.Rotation(math.radians(s * -24), 3, "Z"), 6, 4)
        else:
            h.ears(0.94 if woman else 1.0)
    k = 0.16 if low else 1.0          # share of the locks that is left for the distance
    w = 2.3 if low else 1.0           # ... and how much wider they are
    grid = dict(columns=20, rows=5) if low else {}
    n = lambda c: max(6, int(c * k))
    line = {}
    if style == "side":
        h.cap(lambda a, t: 0.007 + 0.013 * smooth(0.35, 0.8, t) + 0.004 * smooth(70, 0, abs(math.degrees(a))), line, **grid)
        h.short(n(420), line, side_comb, lambda a, t: 0.020 + 0.034 * smooth(0.3, 0.7, t), 0.011 * w, 0.045, 0.30, thick=0.004)
    elif style == "slick":
        line = dict(front=1.703, temple=1.684)
        h.cap(lambda a, t: 0.006 + 0.010 * smooth(0.2, 0.7, t), line, **grid)
        h.short(n(400), line, back_comb, lambda a, t: 0.026 + 0.045 * smooth(0.2, 0.6, t), 0.012 * w, 0.040, 0.22, thick=0.004, steps=5)
    elif style == "curly":
        h.cap(0.014, line, **grid)
        h.short(n(420), line, lambda a, t, p: Vector((h.rnd.uniform(-1, 1), h.rnd.uniform(-1, 1), h.rnd.uniform(-1, 0.5))), 0.030, 0.0085 * w, 0.045, 0.8, 0.05, 3 if low else 6,
                0.0 if low else 0.0050, 0.008)
    elif style == "buzz":
        h.cap(0.0032, line, **grid)
        if not low:
            h.short(520, line, forward_comb, 0.0085, 0.0060, 0.012, 0.35, steps=2, thick=0.002)
    elif style == "receding":
        line = dict(front=1.727, temple=1.700)
        h.cap(0.0055, line, **grid)
        h.short(n(330), line, back_comb, 0.022, 0.0095 * w, 0.030, 0.3, thick=0.003)
    elif style == "doppi":
        h.cap(0.0045, line, **grid)
        h.short(n(260), line, lambda a, t, p: Vector((0, 0.35, -1)), 0.016, 0.009 * w, 0.030, 0.3, thick=0.003)
        h.doppi()
    elif style == "long":
        h.cap(0.009, line, **grid)
        h.long(n(300), line, 0.27, 0.0145 * w, 0.004, (0.03, 0.10), 5 if low else 9, back=False)
    elif style == "bob":
        h.cap(0.012, line, **grid)
        h.long(n(280), line, 0.120, 0.0145 * w, -0.03, (0.03, 0.11), 4 if low else 7, weight=0.30, back=False)
        for i in range(n(34)):                                                         # the fringe
            x = -1 + 2 * (i + 0.5) / n(34)
            p, m = h.scalp(x * 0.62, 0.30, line, 0.012)
            q, o = h.scalp(x * 0.66, 0.05, line, 0.011)
            e = surface(x * 0.60, 1.664 + 0.004 * abs(x), h.f, False)[0]
            h.lock([p, p.lerp(q, 0.55) + m * 0.006, q + o * 0.003, e + outward(e) * h.rnd.uniform(0.005, 0.009)], [0.012 * w, 0.014 * w, 0.013 * w, 0.005 * w], o)
    elif style == "bun":
        h.cap(lambda a, t: 0.006 + 0.005 * t, line, **grid)
        h.short(n(330), line, lambda a, t, p: Vector((-p.x * 7, 1.0, (1.700 - p.z) * 7)), lambda a, t: 0.060, 0.0105 * w, 0.022, 0.12, 0.0, 5, thick=0.003)
        if low:
            h.blob((0, 0.112, 1.700), (0.034, 0.028, 0.034), h.hair, seg=8, rings=5)
        else:
            h.bun((0, 0.112, 1.700), (0.034, 0.028, 0.034))
    elif style == "wavy":
        h.cap(0.012, line, **grid)
        h.long(n(260), line, 0.200, 0.0155 * w, 0.028, (0.04, 0.14), 5 if low else 11, 0.0 if low else 0.0055, 0.26, turns=2.0, back=False)
    elif style == "scarf":
        h.cap(0.004, line, **grid)
        h.scarf()
    elif style == "tail":
        h.cap(lambda a, t: 0.006 + 0.005 * t, line, **grid)
        h.short(n(330), line, lambda a, t, p: Vector((-p.x * 7, 1.0, (1.680 - p.z) * 7)), lambda a, t: 0.060, 0.0105 * w, 0.022, 0.12, 0.0, 5, thick=0.003)
        root = Vector((0, 0.108, 1.682))
        h.blob(root, (0.015, 0.012, 0.015), "DARK", seg=8, rings=5)
        for i in range(n(60)):
            a = i * 2.4
            r = 0.013 * math.sqrt((i + 0.5) / n(60))
            p = root + Vector((r * math.cos(a), 0.006, r * math.sin(a)))
            pts, d = [p], Vector((math.cos(a) * 0.25, 0.9, 0.25 + 0.2 * math.sin(a)))
            for j in range(4 if low else 9):
                d = (d + Vector((0, -0.10, -0.42))).normalized()
                q = pts[-1] + d * 0.24 / (4 if low else 9)
                q.y = max(q.y, 0.112 + r * 0.8)
                pts.append(q)
            h.lock(pts, h.taper(0.015 * w, len(pts) - 1), Vector((0, 1, 0)))
    if look.get("beard"):
        count, size = look["beard"]
        h.beard(n(count), size)
    elif look.get("moustache") and not low:
        h.moustache(1.15)
    if look.get("glasses") and not low:
        h.glasses(not woman)
    return h.open
