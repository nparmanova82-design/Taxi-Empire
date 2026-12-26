"""Real parts instead of drawn ones: turns the flat shapes of car_faces.py into lamps with a housing, reflectors and a
clear cover, grilles with slats in an opening, air intakes with depth, raised tail lamps, chrome bars, and gives the
smooth body its character lines, wheel arch lips and bonnet creases. Executed by build_real_cars.py, which passes in
F (car_faces), R (real_nexia: bowls and lathes) and the material numbers."""
import math

import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree

G = {}


def inside(p, poly):
    x, z = p
    hit = False
    for (x0, z0), (x1, z1) in zip(poly, poly[1:] + poly[:1]):
        if (z0 > z) != (z1 > z) and x < (x1 - x0) * (z - z0) / (z1 - z0) + x0:
            hit = not hit
    return hit


def centre_of(poly):
    return sum(p[0] for p in poly) / len(poly), sum(p[1] for p in poly) / len(poly)


def roundish(poly):
    """Radius of an outline that is a circle, else None."""
    if len(poly) < 16:
        return None
    c = centre_of(poly)
    r = [math.dist(p, c) for p in poly]
    return sum(r) / len(r) if max(r) < min(r) * 1.12 else None


def solid(Canvas):
    F, R = G["F"], G["R"]

    class Solid(Canvas):
        """The canvas of car_faces.py, but every word of it builds a part."""

        def __init__(self, bm, tree, spec, view, mats):
            super().__init__(bm, tree, spec, view, mats)
            self.open = []       # (outline, side, yaw, pitch, kind)
            self.tag = bm.faces.layers.int.get("part") or bm.faces.layers.int.new("part")

        # ---------------------------------------------------------- where things are
        def at(self, a, b, side=1, yaw=0.0, pitch=0.0, off=0.0):
            """Point of the skin seen at (a, b), its normal, moved off metres outwards."""
            origin, d = self.ray(a, b, side, yaw, pitch)
            hit, n, _, _ = self.tree.ray_cast(origin, d, 6.0)
            if hit is None or (hit - origin).dot(d) - 3.0 > 0.62:
                return None
            if n.dot(d) > 0:
                n = -n
            return hit + n * off if off >= 0 else hit + (d * 0.75 - n * 0.25).normalized() * -off, n

        def pocket_at(self, p):
            return next((o for o in reversed(self.open) if inside(p, o[0])), None)

        def finish(self, start, fix=True):
            self.bm.faces.ensure_lookup_table()
            new = self.bm.faces[start:]
            for f in new:
                f[self.tag] = 1
            if fix and new:
                bmesh.ops.recalc_face_normals(self.bm, faces=new)
            self.faces += len(new)

        # ---------------------------------------------------------- building blocks
        def bar(self, flat, w, h, mat, side=1, yaw=0.0, pitch=0.0, off=0.0, closed=False, step=0.03):
            """A rounded bar w wide and h high that lies on the skin along a flat line."""
            pts = []
            for p, q in zip(flat, flat[1:] + (flat[:1] if closed else [])):
                n = max(1, math.ceil(math.dist(p, q) / step))
                pts += [(p[0] + (q[0] - p[0]) * k / n, p[1] + (q[1] - p[1]) * k / n) for k in range(n)]
            if not closed:
                pts.append(flat[-1])
            found = [self.at(a, b, side, yaw, pitch, off) for a, b in pts]
            runs, run = [], []
            for f in found:
                if f and (not run or (f[0] - run[-1][0]).length < 0.12):
                    run.append(f)
                else:
                    if len(run) > 1:
                        runs.append(run)
                    run = [f] if f else []
            if len(run) > 1:
                runs.append(run)
            closed = closed and len(runs) == 1 and len(runs[0]) == len(pts)
            prof = [(-0.5, -0.4), (-0.5, 0.12), (-0.28, 0.44), (0.28, 0.44), (0.5, 0.12), (0.5, -0.4)]
            m = self.mats[mat]
            for run in runs:
                start, rows, n = len(self.bm.faces), [], len(run)
                for i, (p, no) in enumerate(run):
                    t = run[(i + 1) % n if closed else min(n - 1, i + 1)][0] - run[(i - 1) % n if closed else max(0, i - 1)][0]
                    if t.length < 1e-6:
                        continue
                    s = t.normalized().cross(no).normalized()
                    rows.append([self.bm.verts.new(p + s * (u * w) + no * (v * h)) for u, v in prof])
                for i in range(len(rows) if closed else len(rows) - 1):
                    a, b = rows[i], rows[(i + 1) % len(rows)]
                    for k in range(len(prof)):
                        if k == len(prof) - 1:
                            continue
                        self.bm.faces.new((a[k], a[k + 1], b[k + 1], b[k])).material_index = m
                if not closed and rows:
                    for r in (rows[0], rows[-1]):
                        self.bm.faces.new(r).material_index = m
                self.finish(start)

        def pad(self, flat, mat, lift, side=1, yaw=0.0, pitch=0.0, base=0.0):
            """A plate with an edge: its face lies lift above base (both off the skin), rounded where it meets the edge."""
            flat = F["ccw"](flat)
            face = F["inset"](flat, min(0.003, lift * 0.5)) if len(flat) > 3 else flat
            start = len(self.bm.faces)
            keep = self.at
            self.stamp_at(face, mat, base + lift, side, yaw, pitch)
            m = self.mats[mat]
            n = min(len(flat), len(face))
            if len(flat) == len(face):
                dense, dface = [], []
                for i in range(n):
                    p, q, a, b = flat[i], flat[(i + 1) % n], face[i], face[(i + 1) % n]
                    c = max(1, math.ceil(math.dist(p, q) / 0.03))
                    dense += [(p[0] + (q[0] - p[0]) * k / c, p[1] + (q[1] - p[1]) * k / c) for k in range(c)]
                    dface += [(a[0] + (b[0] - a[0]) * k / c, a[1] + (b[1] - a[1]) * k / c) for k in range(c)]
                low = [keep(a, b, side, yaw, pitch, base - 0.002) for a, b in dense]
                top = [keep(a, b, side, yaw, pitch, base + lift) for a, b in dface]
                for i in range(len(dense)):
                    j = (i + 1) % len(dense)
                    if None in (low[i], low[j], top[i], top[j]) or (low[i][0] - low[j][0]).length > 0.12:
                        continue
                    f = self.bm.faces.new([self.bm.verts.new(v[0]) for v in (low[i], low[j], top[j], top[i])])
                    f.material_index = m
                    f.normal_update()
                    cx, cz = centre_of(flat)
                    mid = keep(cx, cz, side, yaw, pitch, 0.0)
                    if mid and f.normal.dot(f.calc_center_median() - mid[0]) < 0:
                        f.normal_flip()
            self.finish(start, False)

        def stamp_at(self, flat, mat, off, side, yaw, pitch):
            """The old stamp at any distance off the skin, also below it."""
            if off >= 0:
                self.stamp(flat, mat, off, side, yaw, pitch, metres=True)
                return
            tree, start = self.tree, len(self.bm.faces)
            self.stamp(flat, mat, 0.0, side, yaw, pitch, metres=True)
            self.bm.faces.ensure_lookup_table()
            d = self.ray(0, 0, side, yaw, pitch)[1]
            for f in self.bm.faces[start:]:
                n = f.normal.copy()
                for v in f.verts:
                    v.co += (d * 0.75 - n * 0.25).normalized() * -off

        def cut_out(self, flat, side=1, yaw=0.0, pitch=0.0):
            """Opens the skin along a flat outline of any shape; returns copies of what was there and the edge of the hole."""
            bm, tag = self.bm, self.tag
            flat = F["ccw"](flat)
            d = self.ray(0, 0, side, yaw, pitch)[1]
            flatten = lambda p: (p.x - (p.y - self.ref) / d.y * d.x, p.z - (p.y - self.ref) / d.y * d.z)
            lo = [min(p[k] for p in flat) for k in (0, 1)]
            hi = [max(p[k] for p in flat) for k in (0, 1)]
            end = self.spec["stations"][0 if self.view == "front" else -1][0]

            def near(f):
                if f[tag] or f.normal.dot(d) > -0.03 or abs(f.calc_center_median().y - end) > 0.62:
                    return None
                q = [flatten(v.co) for v in f.verts]
                xs, zs = [p[0] for p in q], [p[1] for p in q]
                return (min(xs), min(zs), max(xs), max(zs)) if max(xs) > lo[0] and min(xs) < hi[0] and max(zs) > lo[1] and min(zs) < hi[1] else None

            zone = {f for f in bm.faces if near(f)}
            for (x0, z0), (x1, z1) in zip(flat, flat[1:] + flat[:1]):
                if math.dist((x0, z0), (x1, z1)) < 1e-5:
                    continue
                e = 1e-4
                hit = []
                for f in list(zone):
                    if not f.is_valid:
                        zone.discard(f)
                        continue
                    b = near(f)
                    if b and b[2] > min(x0, x1) - e and b[0] < max(x0, x1) + e and b[3] > min(z0, z1) - e and b[1] < max(z0, z1) + e:
                        hit.append(f)
                if not hit:
                    continue
                along = Vector((x1 - x0, 0, z1 - z0)).normalized()
                geom = hit + list({q for f in hit for q in f.edges}) + list({q for f in hit for q in f.verts})
                out = bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-5, plane_co=(x0, self.ref, z0), plane_no=along.cross(d))
                zone.update(q for q in out["geom"] if isinstance(q, bmesh.types.BMFace))
            gone = [f for f in zone if f.is_valid and near(f) and inside(flatten(f.calc_center_median()), flat)]
            return gone

        def opening(self, flat, depth, wall, back, side=1, yaw=0.0, pitch=0.0, taper=0.06, cover=None, kind="hole"):
            """A hole in the skin with walls and a floor, maybe behind a clear cover."""
            bm = self.bm
            gone = self.cut_out(flat, side, yaw, pitch)
            if not gone:
                return False
            start = len(bm.faces) - len(gone)
            keep = [([v.co.copy() for v in f.verts], f.normal.copy()) for f in gone]
            into = -sum((f.normal * f.calc_area() for f in gone), Vector()).normalized()
            into = (into + self.ray(0, 0, side, yaw, pitch)[1]).normalized()
            rim = R["rim_edges"](gone)
            verts = {v for f in gone for v in f.verts}
            c = sum((v.co for v in verts), Vector()) / len(verts)
            deep = {}
            for v in verts:
                q = v.co - c
                q -= into * q.dot(into)
                deep[v] = bm.verts.new(v.co + into * depth - q * taper)
            made = []
            for e in rim:
                a, b = e.verts
                f = bm.faces.new((a, b, deep[b], deep[a]))
                f.material_index = self.mats[wall]
                f.normal_update()
                if f.normal.dot(c - f.calc_center_median()) < 0:
                    f.normal_flip()
                made.append(f)
            for f in gone:
                g = bm.faces.new([deep[v] for v in f.verts])
                g.material_index = self.mats[back]
                made.append(g)
            bmesh.ops.delete(bm, geom=gone, context="FACES_ONLY")
            if cover:
                for cos, n in keep:
                    g = bm.faces.new([bm.verts.new(p - n * 0.0015) for p in cos])
                    g.material_index = self.mats[cover]
                    made.append(g)
            for f in made:
                f[self.tag] = 1
            self.faces += len(made)
            self.open.append((flat, side, yaw, pitch, kind))
            return True

        def bowl(self, a, b, r, side=1, yaw=0.0, pitch=0.0, lens=True, sink=0.018):
            spot = self.at(a, b, side, yaw, pitch, -sink)
            if spot is None:
                return
            p, n = spot
            axis = (n * 0.45 - self.ray(0, 0, side, yaw * 0.6, 0)[1]).normalized()
            start = len(self.bm.faces)
            m = self.mats
            CH, TR, HD = m["CHROME"], m["TRIM"], m["HEAD"]
            lathe = R["lathe"]
            dish = [(r * 1.10, -r * 0.2, TR), (r * 1.10, 0.002, CH), (r, 0.003, CH)] + [(r * k, -r * 0.8 * (1 - k * k), CH) for k in (0.88, 0.68, 0.46)]
            lathe(self.bm, p, dish + [(0.0, -r * 0.8, CH)], axis, 20)
            if lens:
                q = r * 0.60
                lathe(self.bm, p, [(q * 1.12, -r * 0.7, TR), (q * 1.12, 0.0, CH), (q, 0.002, HD), (q * 0.8, q * 0.25, HD), (q * 0.45, q * 0.42, HD), (0.0, q * 0.48, HD)], axis, 18)
            else:
                q = r * 0.34
                lathe(self.bm, p, [(q, -r * 0.8, HD), (q * 0.9, -r * 0.2, HD), (0.0, -r * 0.05, HD)], axis, 12)
            self.bm.faces.ensure_lookup_table()
            for f in self.bm.faces[start:]:
                f[self.tag] = 1

        def button(self, a, b, r, mat, ring, ring_width, side, yaw, off=0.006):
            spot = self.at(a, b, side, yaw, 0.0, off)
            if spot is None:
                return
            start = len(self.bm.faces)
            m, rim = self.mats[mat], self.mats[ring] if ring else self.mats[mat]
            R["lathe"](self.bm, spot[0], [(r + ring_width, -0.010, rim), (r + ring_width, 0.002, rim), (r, 0.004, m), (r * 0.7, 0.0065, m), (r * 0.35, 0.0078, m), (0.0, 0.0082, m)],
                       spot[1], 20)
            self.bm.faces.ensure_lookup_table()
            for f in self.bm.faces[start:]:
                f[self.tag] = 1

        def slats(self, flat, pattern, side=1, yaw=0.0, pitch=0.0):
            """Bars across an opening, each as long as the opening is there."""
            kind, mat = pattern[0], pattern[1]
            xs, zs = [p[0] for p in flat], [p[1] for p in flat]
            box = (min(xs), min(zs), max(xs), max(zs))
            if kind in ("mesh", "dots"):
                size = pattern[2]
                rows = max(2, round((box[3] - box[1]) / size / 1.0))
                cols = max(3, round((box[2] - box[0]) / size / 1.6))
                self.slats(flat, ("h", "TRIM", rows, 0.2), side, yaw, pitch)
                self.slats(flat, ("v", "TRIM", cols, 0.1), side, yaw, pitch)
                return
            count, fill = pattern[2], pattern[3] if len(pattern) > 3 else 0.45
            mat = "TRIM" if mat == "LAMP" else mat
            k0 = 1 if kind == "h" else 0
            step = (box[k0 + 2] - box[k0]) / count
            thick = max(0.004, min(step * fill, 0.030))
            for k in range(count):
                level = box[k0] + step * (k + 0.5)
                cross = sorted(p[1 - k0] + (q[1 - k0] - p[1 - k0]) * (level - p[k0]) / (q[k0] - p[k0])
                               for p, q in zip(flat, flat[1:] + flat[:1]) if (p[k0] > level) != (q[k0] > level))
                for a, b in zip(cross[::2], cross[1::2]):
                    if b - a > 0.02:
                        ends = [(a, level), (b, level)] if kind == "h" else [(level, a), (level, b)]
                        self.bar(ends, thick, 0.026 if mat == "TRIM" else 0.018, mat, side, yaw, pitch, -0.016 if mat == "TRIM" else -0.008, step=0.06)

        # ---------------------------------------------------------- the words of car_faces.py
        def lamp(self, poly, base, layer=0, pair=True, yaw=0.0, pitch=0.0, rounds=2, rim=None, rim_width=0.012, inner=()):
            outline = F["chaikin"](poly, rounds) if rounds else poly
            flat = self.m(outline)
            for side, f in [(1, flat)] + ([(-1, F["mirror"](flat))] if pair else []):
                put = (lambda q: q) if side > 0 else F["mirror"]
                if self.view == "front":
                    if not self.opening(f, 0.062, "TRIM", "CHROME" if base == "HEAD" else "LAMP", side, yaw, pitch, cover="LENS", kind="lamp"):
                        raise RuntimeError(self.spec["id"] + ": no headlamp")
                    if rim:
                        self.bar(F["ccw"](f), min(rim_width, 0.010), 0.007, rim, side, yaw, pitch, 0.0005, closed=True, step=0.02)
                else:
                    self.pad(F["inset"](f, -0.005), rim or "TRIM", 0.003, side, yaw, pitch)
                    self.pad(f, base, 0.010 if layer else 0.008, side, yaw, pitch)
                for part in inner:
                    p = F["chaikin"](part[0], part[2]) if len(part) > 2 and part[2] else part[0]
                    q, mat = put(self.m(p)), part[1]
                    if self.view == "front":
                        r = roundish(q)
                        if r and mat == "HEAD":
                            self.bowl(*centre_of(q), r, side, yaw, pitch)
                        elif not r:
                            self.pad(q, mat, 0.010, side, yaw, pitch, base=-0.024)
                    else:
                        self.pad(q, mat, 0.0035, side, yaw, pitch, base=0.009)

        def framed(self, half, frame, inner, width=0.018, layer=0, rounds=0, pattern=None, pitch=0.0, pair=False, yaw=0.0):
            poly = list(half) if pair else F["sym"](half)
            if rounds:
                poly = F["chaikin"](poly, rounds)
            flat = F["ccw"](self.m(poly))
            for side, f in ([(1, flat), (-1, F["ccw"](F["mirror"](flat)))] if pair else [(1, flat)]):
                if self.view == "rear":      # exhaust trims and the like
                    self.pad(f, frame, 0.012, side, yaw, pitch)
                    self.pad(F["inset"](f, width), inner, 0.002, side, yaw, pitch, base=0.0115)
                    continue
                if not self.opening(f, 0.085, "TRIM", "TRIM", side, yaw, pitch):
                    raise RuntimeError(self.spec["id"] + ": no grille")
                hole = F["inset"](f, width * 0.5)
                self.slats(hole, pattern if pattern and inner != "CHROME" else ("v", "CHROME", 15, 0.4) if inner == "CHROME" else ("h", "LAMP", 3, 0.18), side, yaw, pitch)
                if frame != "TRIM":
                    self.bar(f, max(0.010, width), 0.014, frame, side, yaw, pitch, 0.001, closed=True)

        def centre(self, half, mat, layer=0, rounds=0, pitch=0.0, cell=None):
            poly = F["sym"](half)
            if rounds:
                poly = F["chaikin"](poly, rounds)
            flat = F["ccw"](self.m(poly))
            if self.view == "front" and mat == "TRIM" and layer >= 0:
                if self.opening(flat, 0.075, "TRIM", "TRIM", 1, 0.0, pitch):
                    self.slats(F["inset"](flat, 0.004), ("h", "LAMP", 3, 0.16))
                return
            # seen from straight behind, the ends of a wide band would run off round the corner
            wide = 0.86 * self.hw
            self.pad([(max(-wide, min(wide, x)), z) for x, z in flat], mat, 0.004 if layer >= 0 else 0.002, 1, 0.0, pitch)

        def shape(self, poly, mat, layer=0, pair=True, yaw=0.0, pitch=0.0, rounds=0, cell=None):
            if self.view == "side":
                return super().shape(poly, mat, layer, pair, yaw, pitch, rounds, cell)
            flat = self.m(F["chaikin"](poly, rounds) if rounds else poly)
            for side, f in [(1, flat)] + ([(-1, F["mirror"](flat))] if pair else []):
                if self.view == "front" and mat == "TRIM":
                    self.opening(f, 0.05, "TRIM", "TRIM", side, yaw, pitch)
                else:
                    self.pad(f, mat, 0.004, side, yaw, pitch, base=0.0105 if layer >= 3 else 0.0)

        def disc(self, x, t, r, mat, layer=1, pair=True, ring=None, ring_width=0.01, yaw=0.0, n=20):
            cx, cz = self.m([(x, t)])[0]
            for side in ((1, -1) if pair else (1,)):
                a = side * cx
                if self.view == "front" and mat in ("HEAD", "LAMP"):
                    if not self.pocket_at((a, cz)):
                        self.opening(F["circle"](a, cz, r * 1.12, 20), 0.045, "TRIM", "TRIM", side, yaw)
                        if ring:
                            self.bar(F["circle"](a, cz, r * 1.12 + ring_width / 2, 24), ring_width, 0.008, ring, side, yaw, 0.0, 0.0, closed=True)
                    self.bowl(a, cz, r, side, yaw, lens=False, sink=0.012)
                else:
                    self.button(a, cz, r, mat, ring, ring_width, side, yaw, 0.010 if layer >= 3 else 0.002)

        def projector(self, x, t, size):
            cx, cz = self.m([(x, t)])[0]
            for side in (1, -1):
                hole = self.pocket_at((side * cx, cz))
                self.bowl(side * cx, cz, size * 0.95, side, hole[2] if hole else 12, hole[3] if hole else 0.0, sink=0.020)

        def line(self, points, width, mat, layer=1, pair=True, yaw=0.0, pitch=0.0, rounds=2, centred=False):
            if self.view == "side" or layer < 0 or (mat == "TRIM" and width < 0.0125 and layer <= 0):
                return super().line(points, width, mat, layer, pair, yaw, pitch, rounds, centred)
            pts = F["smooth_line"](points, rounds) if rounds else list(points)
            if centred:
                pts = [(-x, z) for x, z in reversed(pts)] + [p for p in pts if p[0] > 1e-6]
            flat = self.m(pts)
            for side, f in [(1, flat)] + ([(-1, F["mirror"](flat))] if pair and not centred else []):
                hole = self.pocket_at(centre_of(f))
                in_lamp = hole is not None and hole[4] == "lamp"
                self.bar(f, width, 0.010 if hole is None else 0.018, mat, side, yaw, pitch, -0.022 if in_lamp else 0.003 if hole is None else 0.0)

    return Solid


def install():
    """Makes car_faces.py build parts: its drawing words, its projectors and fog lamps."""
    F = G["F"]
    F["Canvas"] = solid(F["Canvas"])
    F["_lens"] = lambda f, x, z, size, layer=3: f.projector(x, z, size)

    def fog(f, outline, x, z, size=0.030, ring="CHROME"):
        f.shape(outline, "TRIM", 0, rounds=1)
        f.disc(x, z, size, "HEAD", 1, ring=ring, ring_width=0.008)

    F["_fog"] = fog
    F["joints"] = joints


# ------------------------------------------------------------------ the metal
def fade(v, a, b):
    t = min(1.0, max(0.0, (v - a) / (b - a)))
    return t * t * (3 - 2 * t)


def curve(v, points):
    """Piecewise linear value at v."""
    if v <= points[0][0]:
        return points[0][1]
    for (a, x), (b, y) in zip(points, points[1:]):
        if v <= b:
            return x + (y - x) * (v - a) / (b - a)
    return points[-1][1]


def sculpt(bm, spec, paint):
    """Character lines pressed into the smooth body: a sharp shoulder line, a scoop low in the doors, creases in the bonnet."""
    cut = G["cut"]
    hw, belt, clear = spec["hw"], spec["belt"], spec["clear"]
    yf, yr = spec["stations"][0][0], spec["stations"][-1][0]
    yF, yR = spec["axles"]
    soft = 1.0 - 0.35 * spec["box"]
    tall = belt - clear
    rise = 0.022
    shoulder = lambda y: belt - 0.150 * tall / 0.70 + rise * y
    rocker = lambda y: clear + 0.24 * tall + 0.012 * y
    TOP = [(-0.150, 0.0), (-0.095, -0.004), (-0.040, -0.0085), (-0.010, -0.0090), (0.0, 0.0035), (0.022, 0.0005), (0.040, 0.0)]
    LOW = [(-0.075, 0.0), (-0.050, 0.004), (0.0, 0.006), (0.014, -0.006), (0.060, -0.0085), (0.130, 0.0)]
    bm.normal_update()
    side = lambda: [f for f in bm.faces if f.material_index == paint and abs(f.normal.x) > 0.45 and abs(f.calc_center_median().x) > hw * 0.72]
    for line, prof, slope in ((shoulder, TOP, rise), (rocker, LOW, 0.012)):
        for dz, _ in prof:
            cut(bm, Vector((0, 0, line(0) + dz)), Vector((0, -slope, 1)).normalized(), side())
    bm.normal_update()
    for v in {v for f in side() for v in f.verts}:
        y, z = v.co.y, v.co.z
        ends = fade(y, yf + 0.20, yf + 0.75) * (1 - fade(y, yr - 0.62, yr - 0.16))
        mid = fade(y, yF + 0.30, yF + 0.55) * (1 - fade(y, yR - 0.55, yR - 0.30))
        push = curve(z - shoulder(y), TOP) * ends * soft * 1.25 + curve(z - rocker(y), LOW) * mid * soft * 1.2
        v.co.x += math.copysign(push, v.co.x)
    # the bonnet: a raised middle between two creases that run from the screen to the lamps
    hood = spec["cols"][0][0]
    top = lambda: [f for f in bm.faces if f.material_index == paint and f.normal.z > 0.5 and yf < f.calc_center_median().y < hood + 0.02]
    for s in (-1, 1):
        for w in (0.50, 0.545, 0.60):
            cut(bm, Vector((s * w * hw, hood, 0)), Vector((1, -s * 0.10, 0)).normalized(), top())
    bm.normal_update()
    for v in {v for f in top() for v in f.verts}:
        w = (abs(v.co.x) - 0.10 * (v.co.y - hood)) / hw
        v.co.z += 0.013 * (1 - fade(w, 0.50, 0.545)) * fade(v.co.y, yf + 0.22, yf + 0.55) * (1 - fade(v.co.y, hood - 0.22, hood - 0.04)) + \
            -0.004 * fade(w, 0.50, 0.545) * (1 - fade(w, 0.60, 0.75)) * fade(v.co.y, yf + 0.22, yf + 0.55) * (1 - fade(v.co.y, hood - 0.22, hood - 0.04))
    bm.normal_update()
    # the rear bumper stands out from the metal above it, right round to the wheels
    zb = spec["bumper"] = spec["stations"][-2][2] + 0.40 * (spec["stations"][-2][3] - spec["stations"][-2][2])
    back = lambda: [f for f in bm.faces if f.material_index == paint and f.calc_center_median().y > yR + spec["wheel"] + 0.07 and abs(f.normal.z) < 0.8]
    for dz in (-0.055, -0.020, -0.003, 0.006, 0.030):
        cut(bm, Vector((0, 0, zb + dz)), Vector((0, 0, 1)), back())
    bm.normal_update()
    for v in {v for f in back() for v in f.verts}:
        n = Vector((v.normal.x, v.normal.y, 0))
        if n.length > 0.2:
            v.co += n.normalized() * curve(v.co.z - zb, [(-0.30, 0.004), (-0.055, 0.012), (-0.020, 0.013), (-0.003, 0.008), (0.006, -0.004), (0.030, 0.0)])
    bm.normal_update()


def arches(bm, spec, mat):
    """A folded lip round every wheel opening."""
    tree = BVHTree.FromBMesh(bm)
    r = spec["wheel"]
    zc, edge = r + 0.012, r + 0.055
    start = len(bm.faces)
    low = spec["clear"] + 0.03
    for yc in spec["axles"]:
        for s in (-1, 1):
            rows = []
            for k in range(41):
                t = math.radians(-20 + 220 * k / 40)
                u, w = math.cos(t), math.sin(t)
                if zc + edge * w < low:
                    rows.append(None)
                    continue
                probe = lambda q: tree.ray_cast(Vector((s * 3, yc + u * q, zc + w * q)), Vector((-s, 0, 0)), 3.0)[0]
                a, b = probe(edge + 0.012), probe(edge + 0.040)
                if a is None or b is None or abs(a.x) < spec["hw"] * 0.7:
                    rows.append(None)
                    continue
                x, xb = abs(a.x), abs(b.x)
                prof = [(edge - 0.010, x - 0.050), (edge - 0.007, x + 0.003), (edge + 0.002, x + 0.0085), (edge + 0.014, x + 0.0080), (edge + 0.030, xb + 0.0035), (edge + 0.040, xb - 0.002)]
                rows.append([bm.verts.new((s * px, yc + u * q, zc + w * q)) for q, px in prof])
            for p, q in zip(rows, rows[1:]):
                if p and q:
                    for i in range(len(p) - 1):
                        f = bm.faces.new((p[i], p[i + 1], q[i + 1], q[i]))
                        f.material_index = mat
                        f.normal_update()
                        c = f.calc_center_median()
                        want = Vector((s, 0, 0)) if i else Vector((s * 0.3, yc - c.y, zc - c.z))
                        if f.normal.dot(want) < 0:
                            f.normal_flip()
    return len(bm.faces) - start


def exhaust(bm, spec, mats, sides):
    """Tail pipes with an open end under the rear bumper."""
    low, y = spec["stations"][-2][2], spec["stations"][-1][0]
    for s in sides:
        at = Vector((s * 0.52 * spec["hw"], y - 0.150, low + 0.012))
        G["R"]["lathe"](bm, at, [(0.031, -0.30, mats["CHROME"]), (0.031, 0.05, mats["CHROME"]), (0.026, 0.05, mats["TRIM"]), (0.025, -0.08, mats["TRIM"]), (0.0, -0.08, mats["TRIM"])],
                        Vector((0, 1, 0)), 18)


def joints(side, spec):
    """Gaps between the bumpers and the wings."""
    yF, yR = spec["axles"]
    r = spec["wheel"] + 0.105
    yf, yr = spec["stations"][0][0], spec["stations"][-1][0]
    z = spec["lamp"][0] + 0.005
    lift = min(0.9, max(0.1, (z - spec["wheel"]) / r))
    side.line([(yF - r * math.sqrt(1 - lift * lift), z), (yf + 0.12, z + 0.01)], 0.006, "TRIM", -0.6, rounds=0)
