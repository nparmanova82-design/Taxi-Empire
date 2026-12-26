"""Nexia 2 with real parts: the body of "Daewoo - Nexia\\Cielo" by vsevolod_smoki (CC BY 4.0, Models/CREDITS.md)
and a front and a rear modelled after the four-view photo: lamps with a housing, reflectors and a cover,
a grille and air intakes with depth. Executed by build_real_cars.py, which passes its own names in (G)."""
import math
import os

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

G = {}
SCALE = Vector((1.013, 1.084, 1.070))   # the model is a little short and low; these give the real 4.48 x 1.66 x 1.39 m
MATS = ["CarPaint", "CarTrim", "CarHeadlight", "CarTaillight", "CarWhite", "CarChrome", "CarAmber", "CarLens", "CarLensRed", "CarLining"]
PAINT, TRIM, HEAD, TAIL, WHITE, CHROME, AMBER, LENS, RED, LINING = range(10)


def load():
    """Bare geometry of the model; the first run reads the big textured file, later ones a small copy beside it."""
    path = os.path.join(G["ROOT"], "Blender", "Models", "nexia_cielo.npz")
    if not os.path.exists(path):
        data = {}
        for key, bm in zip(("body", "glass"), read()):
            bm.verts.index_update()
            bmesh.ops.triangulate(bm, faces=bm.faces)
            data[key + "_v"] = np.array([v.co[:] for v in bm.verts], "f4")
            data[key + "_f"] = np.array([[v.index for v in f.verts] for f in bm.faces], "i4")
            bm.free()
        np.savez_compressed(path, **data)
    data, out = np.load(path), []
    for key in ("body", "glass"):
        bm = bmesh.new()
        vs = [bm.verts.new(c) for c in data[key + "_v"].tolist()]
        for f in data[key + "_f"].tolist():
            try:
                bm.faces.new([vs[i] for i in f])
            except ValueError:
                pass
        bm.normal_update()
        out.append(bm)
    return out


def read():
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(G["ROOT"], "Blender", "Models", "nexia_cielo_vsevolod_smoki.glb"))
    new = [o for o in bpy.data.objects if o not in before]
    bpy.context.view_layer.update()
    body, glass = bmesh.new(), bmesh.new()
    for o in new:
        if o.type != "MESH" or "Wheel" in o.name:
            continue
        me = o.data.copy()
        me.transform(Matrix.Diagonal((*SCALE, 1)) @ o.matrix_world)
        if "Glass" in o.name:
            glass.from_mesh(me)
        elif len(me.polygons) > 5000:
            body.from_mesh(me)
    for o in new:
        bpy.data.objects.remove(o, do_unlink=True)
    for bm in (body, glass):
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=2e-5)
        for layer in list(bm.loops.layers.uv):
            bm.loops.layers.uv.remove(layer)
        for f in bm.faces:
            f.material_index = 0
    return body, glass


def islands(bm):
    bm.faces.ensure_lookup_table()
    seen, out = set(), []
    for f in bm.faces:
        if f in seen:
            continue
        stack, part = [f], []
        seen.add(f)
        while stack:
            a = stack.pop()
            part.append(a)
            for e in a.edges:
                for b in e.link_faces:
                    if b not in seen:
                        seen.add(b)
                        stack.append(b)
        out.append(part)
    return sorted(out, key=len, reverse=True)


def box(faces):
    p = [v.co for f in faces for v in f.verts]
    return Vector([min(q[i] for q in p) for i in range(3)]), Vector([max(q[i] for q in p) for i in range(3)])


def take(bm, faces):
    """A new bmesh with copies of these faces."""
    out, made = bmesh.new(), {}
    for f in faces:
        for v in f.verts:
            if v not in made:
                made[v] = out.verts.new(v.co)
        try:
            out.faces.new([made[v] for v in f.verts]).material_index = f.material_index
        except ValueError:
            pass
    out.normal_update()
    return out


def pour(src, dst, mat=None, shift=Vector()):
    """Adds src to dst."""
    made = {v: dst.verts.new(v.co + shift) for v in src.verts}
    out = []
    for f in src.faces:
        n = dst.faces.new([made[v] for v in f.verts])
        n.material_index = f.material_index if mat is None else mat
        out.append(n)
    return out


def window(bm, poly, keep=lambda c: True):
    """Cuts a convex outline, given in (x, z), through the skin along Y; returns the faces inside it."""
    n = len(poly)
    area = sum(poly[i][0] * poly[(i + 1) % n][1] - poly[(i + 1) % n][0] * poly[i][1] for i in range(n))
    if area < 0:
        poly = poly[::-1]
    lo = [min(p[k] for p in poly) - 0.02 for k in (0, 1)]
    hi = [max(p[k] for p in poly) + 0.02 for k in (0, 1)]

    def near(f):
        xs, zs = [v.co.x for v in f.verts], [v.co.z for v in f.verts]
        return max(xs) > lo[0] and min(xs) < hi[0] and max(zs) > lo[1] and min(zs) < hi[1] and keep(f.calc_center_median())

    planes = []
    for i in range(n):
        a, b = poly[i], poly[(i + 1) % n]
        planes.append((Vector((a[0], 0, a[1])), Vector((b[1] - a[1], 0, a[0] - b[0])).normalized()))
    for co, no in planes:
        faces = [f for f in bm.faces if near(f)]
        geom = faces + list({e for f in faces for e in f.edges}) + list({v for f in faces for v in f.verts})
        bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-5, plane_co=co, plane_no=no)
    return [f for f in bm.faces if near(f) and all((f.calc_center_median() - co).dot(no) < 1e-5 for co, no in planes)]


def rim_edges(faces):
    inside = set(faces)
    return [e for f in faces for e in f.edges if sum(g in inside for g in e.link_faces) == 1]


def pocket(bm, faces, depth, wall, back=None, taper=0.0):
    """Pushes the outline of these faces into the car: walls, and a floor when back is given. The faces are removed."""
    edges = rim_edges(faces)
    verts = {v for e in edges for v in e.verts}
    c = sum((v.co for v in verts), Vector()) / len(verts)
    lip = {v: bm.verts.new(v.co + Vector((0, 0.006 * (1 if depth > 0 else -1), 0)) + Vector((c.x - v.co.x, 0, c.z - v.co.z)).normalized() * 0.004) for v in verts}
    deep = {v: bm.verts.new(v.co + Vector(((c.x - v.co.x) * taper, depth, (c.z - v.co.z) * taper))) for v in verts}
    ring = [(e, e.verts[0], e.verts[1]) for e in edges]
    floor = []
    if back is not None:
        inner = {v: deep[v] if v in deep else bm.verts.new(v.co + Vector(((c.x - v.co.x) * taper, depth, (c.z - v.co.z) * taper)))
                 for v in {v for f in faces for v in f.verts}}
        for f in faces:
            g = bm.faces.new([inner[v] for v in f.verts])
            g.material_index = back
            floor.append(g)
    toward = Vector((c.x, c.y - depth, c.z))
    for _, a, b in ring:
        for p, q, m in (((a, b), (lip[a], lip[b]), wall), ((lip[a], lip[b]), (deep[a], deep[b]), wall)):
            f = bm.faces.new((p[0], p[1], q[1], q[0]))
            f.material_index = m
            f.normal_update()
            if f.normal.dot(toward - f.calc_center_median()) < 0:
                f.normal_flip()
    bmesh.ops.delete(bm, geom=faces, context="FACES_ONLY")
    return floor


def lathe(bm, at, profile, axis, segments, facets=0):
    """profile: (radius, distance towards the viewer, material of the ring up to the next point)."""
    side = Vector((0, 0, 1)).cross(axis).normalized()
    up = axis.cross(side)
    rings = []
    for r, d, _ in profile:
        if r < 1e-6:
            rings.append([bm.verts.new(at + axis * d)])
            continue
        rings.append([bm.verts.new(at + axis * d + (side * math.cos(t) + up * math.sin(t)) * r)
                      for t in (2 * math.pi * k / segments for k in range(segments))])
    for (a, b), (_, _, m) in zip(zip(rings, rings[1:]), profile):
        for k in range(segments):
            j = (k + 1) % segments
            q = [a[k % len(a)], a[j % len(a)], b[j % len(b)], b[k % len(b)]]
            q = list(dict.fromkeys(q))
            f = bm.faces.new(q)
            f.material_index = m
            f.normal_update()
            c = f.calc_center_median()
            if f.normal.dot(axis) < -1e-4 or (abs(f.normal.dot(axis)) < 1e-4 and f.normal.dot(c - at) < 0):
                f.normal_flip()


def bowl(bm, at, r, depth, axis, lens=None, mat=CHROME):
    """A reflector: polished dish and bulb or a projector lens in the middle."""
    dish = [(r, 0.0, CHROME), (r * 0.94, 0.004, mat)] + [(r * k, -depth * (1 - k * k), mat) for k in (0.92, 0.75, 0.55, 0.36)]
    lathe(bm, at, dish + [(r * 0.2, -depth, mat), (0.0, -depth, mat)], axis, 28)
    if lens:
        ball = [(lens * 1.16, -depth * 0.85, TRIM), (lens * 1.16, -0.012, CHROME), (lens, -0.010, HEAD)]
        ball += [(lens * math.cos(t), -0.010 + lens * 0.55 * math.sin(t), HEAD) for t in (0.4, 0.8, 1.2)] + [(0.0, -0.010 + lens * 0.55, HEAD)]
        lathe(bm, at, ball, axis, 28)
    else:
        lathe(bm, at, [(r * 0.24, -depth, HEAD), (r * 0.22, -depth * 0.25, HEAD), (0.0, -depth * 0.1, HEAD)], axis, 14)


def tube(bm, points, w, h, mat, normal=Vector((0, -1, 0)), closed=False, tilt=0.0):
    """A bar of w x h (h along the normal, rounded on top) that follows the points."""
    prof = [(-0.5, -0.5), (-0.5, 0.15), (-0.32, 0.42), (0, 0.5), (0.32, 0.42), (0.5, 0.15), (0.5, -0.5)]
    rows, n = [], len(points)
    for i, p in enumerate(points):
        a = points[(i - 1) % n] if closed or i else p
        b = points[(i + 1) % n] if closed or i < n - 1 else p
        t = (b - a).normalized()
        s = t.cross(normal).normalized()
        rows.append([bm.verts.new(p + s * (u * w) + normal * (v * h)) for u, v in prof])
    for i in range(n if closed else n - 1):
        a, b = rows[i], rows[(i + 1) % n]
        for k in range(len(prof) - 1):
            bm.faces.new((a[k], a[k + 1], b[k + 1], b[k])).material_index = mat
    if not closed:
        for r in (rows[0], rows[-1]):
            bm.faces.new(r).material_index = mat


def recalc(bm, faces):
    bmesh.ops.recalc_face_normals(bm, faces=faces)


def skin_of(tree, end, z0, z1, nv, shape):
    """A smooth bumper over whatever is there now: end = -1 front, 1 rear. shape(z) adds a profile. It ends at the wheel arch."""
    wy, wz, wr = G["axles"][0 if end < 0 else 1], G["wheel"], G["wheel"] + 0.066
    axis, nu, side = Vector((0, wy + end * 0.06, 0)), 170, 89.0
    zs, ts = np.linspace(z0, z1, nv + 1), np.radians(np.linspace(-side, side, nu + 1))
    grid = np.full((nv + 1, nu + 1), np.nan)
    for j, z in enumerate(zs):
        for i, t in enumerate(ts):
            d = Vector((math.sin(t), end * math.cos(t), 0))
            hit = tree.ray_cast(axis + Vector((0, 0, z)) + d * 2.0, -d)[0]
            if hit and (hit.xy - axis.xy).length > 0.5:
                grid[j, i] = (hit.xy - axis.xy).length
    grid = np.nanmean(np.stack([grid, grid[:, ::-1]]), axis=0)
    if end > 0:   # one calm surface through the whole old bumper
        T, Z = np.meshgrid(ts, zs - 0.45)
        ok = ~np.isnan(grid) & (np.abs(T) < 1.12) & (zs[:, None] > 0.30) & (zs[:, None] < 0.56)
        basis = np.stack([T ** (2 * i) * Z ** j for i in range(5) for j in range(2)], axis=-1)
        for _ in range(5):
            fit = np.linalg.lstsq(basis[ok], grid[ok], rcond=None)[0]
            rest = np.abs(np.nan_to_num(grid, nan=9) - basis @ fit)
            ok &= rest < max(0.008, 2.0 * rest[ok].std())
        inside = np.abs(T) < 1.12
        calm = np.stack([T ** (2 * i) * np.minimum(Z * 0.35, 0.02) ** j for i in range(5) for j in range(2)], axis=-1)
        grid = np.where(inside, calm @ fit, np.nan)
    out = np.empty_like(grid)
    for i in range(nu + 1):   # every column becomes a gentle curve, so old intakes, strips and recesses vanish
        ok, k = ~np.isnan(grid[:, i]), None
        for _ in range(4):
            if ok.sum() < 8:
                break
            k = np.polyfit(zs[ok] - 0.45, grid[ok, i], 3 if end < 0 else 2)
            rest = grid[:, i] - np.polyval(k, zs - 0.45)
            ok = ok & (np.abs(np.nan_to_num(rest, nan=9)) < max(0.006, 1.6 * np.nanstd(rest[ok])))
        out[:, i] = np.polyval(k, zs - 0.45) if k is not None else (out[:, i - 1] if i else 0.82)
    out = (out + out[:, ::-1]) / 2
    # beside the arch there is little metal to look at: the bumper runs on straight back from the last full column
    reach = np.array([abs(math.cos(t)) for t in ts]) * out[nv // 2] + 0.06
    good = np.where(reach > wr + 0.05)[0]
    a, b = good[0], good[-1]
    for i in list(range(a)) + list(range(b + 1, nu + 1)):
        k = a if i < a else b
        out[:, i] = out[:, k] * abs(math.sin(ts[k])) / abs(math.sin(ts[i]))
    for i, t in enumerate(ts):   # at the sides its upper part lies flush with the wings
        k = min(1.0, max(0.0, (abs(math.degrees(t)) - 66) / 10)) * np.clip((zs - 0.40) / 0.14, 0, 1)
        out[:, i] += np.maximum(0.0, 0.822 / max(0.5, abs(math.sin(t))) - out[:, i]) * k
    for _ in range(8 if end < 0 else 24):
        pad = np.pad(out, ((0, 0), (2, 2)), mode="edge")
        out = (pad[:, :-4] + 2 * pad[:, 1:-3] + 3 * pad[:, 2:-2] + 2 * pad[:, 3:-1] + pad[:, 4:]) / 9
    p, vs = bmesh.new(), []
    for j, z in enumerate(zs):
        line = []
        for i, t in enumerate(ts):
            rr = out[j, i] + shape(z)
            q = axis + Vector((math.sin(t) * rr, end * math.cos(t) * rr, z))
            dy, dz = q.y - wy, q.z - wz
            dist = math.hypot(dy, dz)
            dead = dy * end < 0.03 or dist < wr - 0.035
            if not dead and dist < wr:
                q.y = wy + end * math.sqrt(max(0.0, wr * wr - dz * dz))
            line.append(None if dead else p.verts.new(q))
        vs.append(line)
    for j in range(nv):
        for i in range(nu):
            q = (vs[j][i], vs[j][i + 1], vs[j + 1][i + 1], vs[j + 1][i])
            if None not in q:
                p.faces.new(q)
    p.normal_update()
    if sum(f.normal.y for f in p.faces) * end < 0:
        bmesh.ops.reverse_faces(p, faces=p.faces)
    for a, b in zip(vs[nv], vs[nv][1:]):   # a shelf on top, so nothing shows between the bumper and the metal above
        if a and b:
            f = p.faces.new((a, b, *(p.verts.new(axis + (v.co - axis) * 0.86 + Vector((0, 0, v.co.z * 0.14))) for v in (b, a))))
            f.normal_update()
            if f.normal.z < 0:
                f.normal_flip()
    # the edge of the arch turns inwards
    for e in [e for e in p.edges if len(e.link_faces) == 1 and all(abs(math.hypot(v.co.y - wy, v.co.z - wz) - wr) < 0.012 for v in e.verts)]:
        a, b = e.verts
        ins = [p.verts.new(v.co - Vector((math.copysign(0.05, v.co.x), 0, 0))) for v in (b, a)]
        f = p.faces.new((a, b, *ins))
        f.normal_update()
        if f.normal.dot(Vector((0, wy, wz)) - Vector((0, a.co.y, a.co.z))) < 0:
            f.normal_flip()
    return p


def front(bm, shell, lampglass, skin_tree):
    """The mask and bumper: one smooth skin over the old nose, then openings and what is inside them."""
    p = skin_of(skin_tree, -1, 0.252, 0.722, 40, lambda z: 0.008 * math.exp(-((z - 0.560) / 0.030) ** 2) - 0.022 * max(0.0, (0.315 - z) / 0.063) ** 2)
    tree = lambda: BVHTree.FromBMesh(p)

    def at(x, z, off=0.0):
        hit = tree_.ray_cast(Vector((x, -4, z)), Vector((0, 1, 0)))[0]
        return Vector((x, (hit.y if hit else -2.1) + off, z))

    tree_ = tree()
    for s in (-1, 1):
        gone = window(p, [(s * 0.318, 0.604), (s * 0.302, 0.740), (s * 0.95, 0.740), (s * 0.95, 0.665), (s * 0.73, 0.604)])
        pocket(p, gone, 0.05, PAINT)
    wing = BVHTree.FromBMesh(bm)
    over = {}
    for v in p.verts:
        if abs(v.co.x) > 0.66 and v.co.z > 0.59:
            k = math.copysign(1, v.co.x)
            hit = wing.ray_cast(Vector((k * 2, v.co.y, v.co.z)), Vector((-k, 0, 0)))[0]
            if hit and abs(hit.x) > 0.6:
                over[v] = k * (abs(hit.x) - 0.006)
    bmesh.ops.delete(p, geom=[f for f in p.faces if all(v in over for v in f.verts)], context="FACES")
    for v, x in over.items():   # the last row tucks in behind the edge of the wing
        if v.is_valid and abs(v.co.x) > abs(x):
            v.co.x = x
    grille = [(-0.318, 0.694), (0.318, 0.694), (0.290, 0.618), (0.225, 0.560), (-0.225, 0.560), (-0.290, 0.618)]
    ring = []
    for a, b in zip(grille, grille[1:] + grille[:1]):
        ring += [at(a[0] + (b[0] - a[0]) * k / 8, a[1] + (b[1] - a[1]) * k / 8, -0.003) for k in range(8)]
    pocket(p, window(p, grille), 0.075, TRIM, TRIM, 0.04)
    low = [(-0.365, 0.372), (0.365, 0.372), (0.435, 0.300), (-0.435, 0.300)]
    pocket(p, window(p, low), 0.07, TRIM, TRIM, 0.04)
    for s in (-1, 1):
        fog = [(s * 0.505, 0.388), (s * 0.452, 0.303), (s * 0.660, 0.296), (s * 0.735, 0.330), (s * 0.735, 0.392)]
        pocket(p, window(p, fog), 0.045, TRIM, TRIM, 0.05)
    recalc_from = len(p.faces)
    tube(p, ring, 0.018, 0.016, CHROME, closed=True)
    # grille: the broad chrome bar, thin black ribs with gaps between them
    for z, w, h, m, back in ((0.632, 0.026, 0.020, CHROME, 0.012), (0.674, 0.007, 0.030, TRIM, 0.030), (0.655, 0.007, 0.030, TRIM, 0.030),
                             (0.609, 0.007, 0.030, TRIM, 0.030), (0.592, 0.007, 0.030, TRIM, 0.030), (0.576, 0.007, 0.030, TRIM, 0.030)):
        half = next(a[0] + (b[0] - a[0]) * (a[1] - z) / (a[1] - b[1]) for a, b in zip(grille[1:4], grille[2:5]) if b[1] <= z <= a[1])
        tube(p, [at(half * k / 10, z, back) for k in range(-10, 11)], w, h, m)
    for k in range(-4, 5):
        x = k * 0.062
        tube(p, [at(x, 0.685 - 0.012 * j, 0.040) for j in range(11)], 0.005, 0.020, TRIM)
    for x in (-0.24, -0.08, 0.08, 0.24):
        tube(p, [at(x, 0.300 + 0.012 * j, 0.022) for j in range(7)], 0.010, 0.03, PAINT)
    for z in (0.325, 0.348):
        tube(p, [at(0.40 * k / 10, z, 0.040) for k in range(-10, 11)], 0.006, 0.03, TRIM)
    recalc(p, list(p.faces)[recalc_from:])
    for s in (-1, 1):
        x = s * 0.625
        bowl(p, at(x, 0.345, 0.012), 0.036, 0.026, Vector((s * 0.12, -1, 0)).normalized())
        lathe(p, at(x, 0.345, 0.012), [(0.046, -0.02, TRIM), (0.046, 0.004, TRIM), (0.037, 0.006, TRIM), (0.036, 0.0, TRIM)], Vector((s * 0.12, -1, 0)).normalized(), 28)
    # number plate in a frame
    c = at(0, 0.440, -0.012)
    G["add_box"](p, c, (0.545, 0.022, 0.132), TRIM, 0.005)
    G["add_box"](p, c + Vector((0, -0.007, 0)), (0.520, 0.014, 0.112), WHITE, 0.003)
    pour(p, bm)
    p.free()

    # headlamps: a housing behind the original cover glass, two reflectors and the amber turn lamp
    for s in (-1, 1):
        cover = take(lampglass, [f for f in lampglass.faces if f.calc_center_median().x * s > 0])
        flip = [f for f in cover.faces if f.normal.y > 0.05]
        if len(flip) > len(cover.faces) / 2:
            bmesh.ops.reverse_faces(cover, faces=cover.faces)
        bmesh.ops.subdivide_edges(cover, edges=cover.edges, cuts=1, use_grid_fill=True)
        glass = BVHTree.FromBMesh(cover)

        def spot(x, z, off):
            hit = glass.ray_cast(Vector((s * x, -4, z)), Vector((0, 1, 0)))[0]
            return Vector((s * x, hit.y + off if hit else -1.80, z))

        housing = cover.copy()
        pocket(housing, list(housing.faces), 0.085, TRIM, LENSBACK, 0.05)
        pour(housing, bm)
        out = Vector((s * 0.10, -1, 0)).normalized()
        bowl(bm, spot(0.560, 0.662, 0.034), 0.050, 0.045, out, lens=0.030)
        bowl(bm, spot(0.435, 0.660, 0.030), 0.043, 0.040, out)
        bowl(bm, spot(0.352, 0.660, 0.028), 0.030, 0.028, out)
        lo = spot(0.645, 0.662, 0.040)
        bowl(bm, lo, 0.034, 0.028, Vector((s * 0.55, -1, 0)).normalized(), mat=AMBER)
        pour(cover, bm, LENS, Vector((0, -0.002, 0)))
        cover.free()
        housing.free()


LENSBACK = CHROME


def rear(bm):
    """Tail lamps that wrap round the corners, the lid with its plate recess, all cut into the shell."""
    start = 2.330 - 0.21
    for s in (-1, 1):
        lamp = [(s * 0.430, 0.628), (s * 0.545, 0.832), (s * 0.95, 0.842), (s * 0.95, 0.628)]
        inside = window(bm, lamp, lambda c: c.y > start - 0.06 and c.x * s > 0)
        geom = inside + list({e for f in inside for e in f.edges}) + list({v for f in inside for v in f.verts})
        bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-5, plane_co=(0, start, 0), plane_no=(0, 1, 0))
        inside = [f for f in window(bm, lamp, lambda c: c.y > start and c.x * s > 0)]
        cover = take(bm, inside)
        cuts = [((0, 0, 0.768), (0, 0, 1)), ((0, 0, 0.690), (0, 0, 1)), ((s * 0.655, 0, 0), (1, 0, 0)), ((s * 0.520, 0, 0), (1, 0, 0))]
        for co, no in cuts:
            bmesh.ops.bisect_plane(cover, geom=list(cover.faces) + list(cover.edges) + list(cover.verts), dist=1e-5, plane_co=co, plane_no=no)
        # the shell opens inwards; the lamp is a coloured cover over ribbed reflectors
        c = sum((v.co for f in inside for v in f.verts), Vector()) / sum(len(f.verts) for f in inside)
        centre = Vector((s * 0.45, 2.0, 0.73))
        edges = rim_edges(inside)
        deep = {v: bm.verts.new(v.co + (centre - v.co).normalized() * 0.035) for e in edges for v in e.verts}
        walls = [(e.verts[0], e.verts[1]) for e in edges]
        for a, b in walls:
            f = bm.faces.new((a, b, deep[b], deep[a]))
            f.material_index = TRIM
            f.normal_update()
            if f.normal.dot(c - f.calc_center_median()) < 0:
                f.normal_flip()
        bmesh.ops.delete(bm, geom=inside, context="FACES_ONLY")
        for f in cover.faces:
            m = f.calc_center_median()
            clear = 0.690 < m.z < 0.768 and 0.520 < m.x * s < 0.655 and m.y > start + 0.02
            f.material_index = LENS if clear else RED
        back = cover.copy()
        for v in back.verts:
            v.co += (centre - v.co).normalized() * 0.022
        for f in back.faces:
            f.material_index = WHITE if f.material_index == LENS else TAIL
        pour(back, bm)
        pour(cover, bm)
        tree = BVHTree.FromBMesh(cover)
        at = lambda x, z, o: (tree.ray_cast(Vector((s * x, 4, z)), Vector((0, -1, 0)))[0] or Vector((s * x, 2.2, z))) + Vector((0, o, 0))
        n = len(bm.faces)
        for z in (0.768, 0.690):
            tube(bm, [at(0.47 + 0.24 * k / 8, z, 0.0) for k in range(9) if 0.47 + 0.24 * k / 8 > 0.43 + (z - 0.628) * 0.56 + 0.006], 0.006, 0.006, TAIL, Vector((0, 1, 0)))
        for x, r in ((0.555, 0.030), (0.622, 0.030)):
            bowl(bm, at(x, 0.729, -0.006), r, 0.012, Vector((0, 1, 0)), mat=AMBER if x > 0.6 else CHROME)
        bm.faces.ensure_lookup_table()
        recalc(bm, bm.faces[n:n + 200])
        cover.free()
        back.free()
    skin = BVHTree.FromBMesh(bm)
    at = lambda x, z, o=0.0: Vector((x, skin.ray_cast(Vector((x, 4, z)), Vector((0, -1, 0)))[0].y + o, z))
    n = len(bm.faces)
    tube(bm, [at(0.335 * k / 12, 0.798, 0.004) for k in range(-12, 13)], 0.040, 0.026, PAINT, Vector((0, 1, 0)))
    c = at(0, 0.702, 0.006)
    G["add_box"](bm, c, (0.545, 0.016, 0.132), TRIM, 0.004)
    G["add_box"](bm, c + Vector((0, 0.005, 0)), (0.520, 0.014, 0.112), WHITE, 0.003)
    for x in (-0.16, 0.16):
        G["add_box"](bm, at(x, 0.780, 0.004), (0.05, 0.02, 0.012), WHITE, 0.003)
    lathe(bm, Vector((0.46, 2.235, 0.240)), [(0.030, -0.12, CHROME), (0.030, 0.03, CHROME), (0.025, 0.03, TRIM), (0.024, -0.06, TRIM), (0, -0.06, TRIM)],
          Vector((0, 1, 0)), 20)


def ribbon(bm, tree, points, origin, direction, w=0.005, mat=TRIM, off=0.0008):
    """A narrow dark gap drawn on the metal, for the joints of doors, bonnet and boot."""
    pts = []
    for a, b in zip(points, points[1:]):
        n = max(1, int((b - a).length / 0.02))
        pts += [a + (b - a) * k / n for k in range(n)]
    pts.append(points[-1])
    hits = []
    for q in pts:
        h, no, _, _ = tree.ray_cast(q + origin, direction)
        if h:
            hits.append((h, no if no.dot(direction) < 0 else -no))
    rows = []
    for i, (h, no) in enumerate(hits):
        t = hits[min(i + 1, len(hits) - 1)][0] - hits[max(i - 1, 0)][0]
        s = t.cross(no).normalized() * w / 2
        rows.append((bm.verts.new(h + s + no * off), bm.verts.new(h - s + no * off), no))
    for a, b in zip(rows, rows[1:]):
        f = bm.faces.new((a[0], a[1], b[1], b[0]))
        f.material_index = mat
        f.normal_update()
        if f.normal.dot(a[2]) < 0:
            f.normal_flip()


def build(col, spec):
    import time
    t0 = time.time()
    tick = lambda n: print("small step", n, round(time.time() - t0, 1))
    G["axle"], G["axles"], G["wheel"] = spec["axles"][0], spec["axles"], spec["wheel"]
    src, glass = load()
    parts = islands(src)
    shell, under = parts[0], parts[1]
    under = next(p for p in parts if box(p)[1].z < 0.68 and box(p)[1].y - box(p)[0].y > 4)
    bm = take(src, shell)
    # faces that look into the cabin belong to the interior, not to the painted outside
    hull = take(src, list(shell) + list(under))
    pour(glass, hull)
    tree = BVHTree.FromBMesh(hull)
    hull.free()
    bm.normal_update()
    dash = []
    for f in bm.faces:
        c = f.calc_center_median()
        if c.z < 0.55 or not -1.15 < c.y < 1.9:
            continue
        if c.y < -0.30 and abs(c.x) < 0.70 and c.z < 1.02 and tree.ray_cast(c + Vector((0, 0, 0.012)), Vector((0, 0, 1)))[0]:
            dash.append(f)
            continue
        hit = tree.ray_cast(c + f.normal * 0.004, f.normal)
        if hit[0] is None or hit[3] < 0.35:
            continue
        if c.y < -0.35 and abs(c.x) < 0.70 and c.z < 1.02 or c.y > 1.0 and c.z < 1.02 and abs(c.x) < 0.68:
            dash.append(f)   # its own dashboard and shelf; the game has a working one
        else:
            f.material_index = LINING if c.z > 0.95 else TRIM
    print("small interior faces removed", len(dash))
    bmesh.ops.delete(bm, geom=dash, context="FACES")
    # rubber round every window: a bead along the edge of each pane
    for pane in islands(glass):
        lo, hi = box(pane)
        if lo.y < -1.55 or hi.z - lo.z < 0.15:
            continue
        loose = set(rim_edges(pane))
        while loose:
            e = loose.pop()
            first, v = e.verts
            chain = [first]
            while v is not first:
                chain.append(v)
                e = next((g for g in v.link_edges if g in loose), None)
                if e is None:
                    break
                loose.discard(e)
                v = e.other_vert(v)
            pts = [q.co.copy() for q in chain]
            mid = sum(pts, Vector()) / len(pts)
            no = sum((a.cross(b) for a, b in zip(pts, pts[1:] + pts[:1])), Vector())
            if v is not first or len(pts) < 4 or no.length < 0.02:
                continue
            if no.dot(mid - Vector((0, 0.3, 0.9))) < 0:
                no.negate()
            no.normalize()
            n = len(bm.faces)
            tube(bm, [q + no * 0.004 for q in pts], 0.026, 0.012, TRIM, no, closed=True)
            bm.faces.ensure_lookup_table()
            recalc(bm, bm.faces[n:])
    print("shell", len(shell), "under", len(under), [tuple(round(v, 2) for v in b) for b in box(shell)])

    lamps = [f for f in glass.faces if f.calc_center_median().y < -1.55]
    lampglass = take(glass, lamps)
    nose_skin = take(src, under)
    wide = [p for p in parts if p is not shell and p is not under and box(p)[1].x - box(p)[0].x > 0.6 and box(p)[1].z > 0.56]
    pour(take(src, [f for p in wide for f in p if 0.25 < f.calc_center_median().z < 0.75 and f.calc_center_median().y < -1.85]), nose_skin)
    pour(lampglass, nose_skin)
    tick("load")
    front(bm, shell, lampglass, BVHTree.FromBMesh(nose_skin))
    tick("front")

    # the rest of the lower part: floor, arches and the rear bumper, which is painted on this model
    def spare(f):
        c = f.calc_center_median()
        for axle, end in ((G["axles"][0], -1), (G["axles"][1], 1)):
            if (c.y - axle) * end > 0 and max(v.co.z for v in f.verts) > 0.262:
                if (c.y - axle) * end > G["wheel"] + 0.02 or (abs(c.x) > 0.74 and math.hypot(c.y - axle, c.z - G["wheel"]) > G["wheel"] + 0.03):
                    return end
        return 0

    low = take(src, [f for f in under if spare(f) == 0])
    rump = take(src, [f for f in under if spare(f) == 1])
    low.normal_update()
    for f in low.faces:
        f.material_index = TRIM
    back = skin_of(BVHTree.FromBMesh(rump), 1, 0.262, 0.602, 30,
                   lambda z: 0.006 * math.exp(-((z - 0.575) / 0.02) ** 2) - 0.006 * math.exp(-((z - 0.385) / 0.012) ** 2) - 0.02 * max(0.0, (0.31 - z) / 0.05) ** 2)
    rump.free()
    pour(back, bm)
    back.free()
    pour(low, bm)
    low.free()
    kept = 0
    for p in parts:
        lo, hi = box(p)
        size = hi - lo
        far = max(abs(lo.x), abs(hi.x))
        if p is shell or p is under or lo.y < -1.6 or hi.y > 1.62 or far < 0.672 or hi.z < 0.50 or size.y < 0.02:
            continue
        paint = (size.y > 0.12 and hi.z < 0.66) or size.y > 0.5
        q = take(src, p)
        pour(q, bm, PAINT if paint else TRIM)
        q.free()
        kept += 1
    print("small parts kept", kept)
    rear(bm)
    tick("rear")

    skin = BVHTree.FromBMesh(bm)
    side = lambda *pts: [Vector((0, y, z)) for y, z in pts]
    for s in (-1, 1):
        o, d = Vector((s * 2, 0, 0)), Vector((-s, 0, 0))
        for line in G["SEAMS"]:
            ribbon(bm, skin, side(*line), o, d)
    for s in (-1, 1):
        ribbon(bm, skin, [Vector((s * x, y, 0)) for x, y in ((0.600, -1.93), (0.640, -1.72), (0.665, -1.30), (0.655, -0.95))], Vector((0, 0, 3)), Vector((0, 0, -1)))
        h = skin.ray_cast(Vector((s * 2, -0.93, 0.745)), Vector((-s, 0, 0)))[0]
        G["add_box"](bm, h, (0.016, 0.055, 0.026), AMBER, 0.005)
    o, d = Vector((0, 4, 0)), Vector((0, -1, 0))
    v = lambda x, z: Vector((x, 0, z))
    ribbon(bm, skin, [v(-0.575, 0.905), v(-0.535, 0.840), v(-0.415, 0.622), v(-0.39, 0.606), v(0.39, 0.606), v(0.415, 0.622), v(0.535, 0.840), v(0.575, 0.905)], o, d)

    zones = [f for f in glass.faces if f.calc_center_median().y >= -1.55]
    screen = [f for f in zones if abs(f.calc_center_median().x) < 0.62 and f.calc_center_median().y < 0.0 and abs(f.normal.x) < 0.6]
    chosen = set(screen)
    cab = take(glass, [f for f in zones if f not in chosen])
    G["obj"]("Body", bm, MATS, col, 38, recalc=False)

    # what the driver sees from the seat: the inside of the roof and the pillars
    up = take(src, [f for f in shell if f.calc_center_median().z > 0.86 and -1.25 < f.calc_center_median().y < 1.75
                    and not (f.calc_center_median().z < 1.02 and f.calc_center_median().y < -0.30 and abs(f.calc_center_median().x) < 0.70)])
    up.normal_update()
    for w in up.verts:
        w.co -= w.normal * 0.014
    bmesh.ops.reverse_faces(up, faces=up.faces)
    G["obj"]("Lining", up, ["CarLining"], col, 45, recalc=False)
    for f in cab.faces:
        f.material_index = 0
    G["obj"]("Cabin", cab, ["CarGlass"], col, 45, recalc=False)
    ws = take(glass, screen)
    uv = ws.loops.layers.uv.verify()
    lo, hi = box(ws.faces)
    for f in ws.faces:
        for l in f.loops:
            l[uv].uv = ((l.vert.co.x - lo.x) / (hi.x - lo.x), (l.vert.co.z - lo.z) / (hi.z - lo.z))
    print("windscreen", [round(c, 3) for c in (*lo, *hi)], "faces", len(screen))
    G["obj"]("Windshield", ws, ["Windshield"], col, 60, recalc=False, keep_uv=(0,))
    src.free()
    glass.free()


G["SEAMS"] = [
    [(-0.74, 0.90), (-0.78, 0.80), (-0.77, 0.34)],
    [(0.345, 0.93), (0.350, 0.70), (0.350, 0.34)],
    [(1.22, 0.93), (1.19, 0.80), (1.03, 0.62), (0.97, 0.50), (0.93, 0.34)],
    [(-0.77, 0.335), (0.93, 0.335)],
]
