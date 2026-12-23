"""Procedural, tileable textures for Taxi Empire 3D. Needs numpy: run with Blender's bundled python.exe.

For every surface: <name>_c.png (colour), <name>_n.png (normal), <name>_m.png (R metal, G occlusion, A smoothness)
and, for facades, <name>_e.png (windows that light up at night).
"""
import os
import struct
import sys
import zlib
from concurrent.futures import ThreadPoolExecutor

import numpy as np

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "TaxiEmpire3D", "Assets", "Art", "Textures")


def save(name, img):
    a = (np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8)
    h, w, ch = a.shape
    raw = np.concatenate([np.zeros((h, 1), np.uint8), a.reshape(h, w * ch)], axis=1).tobytes()

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))

    with open(os.path.join(OUT, name + ".png"), "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, {3: 2, 4: 6}[ch], 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


# ---------------------------------------------------------------- building blocks
def noise(n, beta, seed, lo=1, hi=None):
    """Tileable spectral noise, 0..1, mean about 0.5."""
    f = np.fft.rfft2(np.random.default_rng(seed).standard_normal((n, n)))
    r = np.hypot(np.fft.fftfreq(n)[:, None] * n, np.fft.rfftfreq(n)[None, :] * n)
    r[0, 0] = 1
    amp = r ** (-beta / 2)
    amp[r < lo] = 0
    if hi:
        amp[r > hi] = 0
    amp[0, 0] = 0
    out = np.fft.irfft2(f * amp, s=(n, n))
    return np.clip(out / (out.std() * 5) + 0.5, 0, 1)


def blur(h, px):
    n, m = h.shape
    k = np.exp(-2 * (np.pi * px) ** 2 * (np.fft.fftfreq(n)[:, None] ** 2 + np.fft.rfftfreq(m)[None, :] ** 2))
    return np.fft.irfft2(np.fft.rfft2(h) * k, s=h.shape)


def normal(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * strength
    n = np.stack([-dx, dy, np.ones_like(h)], -1)
    return n / np.linalg.norm(n, axis=-1, keepdims=True) * 0.5 + 0.5


def rgb(*c):
    return np.array(c, float)


def mix(a, b, t):
    return a + (b - a) * (t[..., None] if np.ndim(t) == 2 else t)


def grey(v):
    return np.repeat(v[..., None], 3, -1)


def write(name, color, height, smooth, strength, metal=0.0, ao=0.0, ao_px=6, emission=None):
    occ = np.clip(1 - np.clip(blur(height, ao_px) - height, 0, 1) * ao, 0.25, 1) if ao else np.ones_like(height)
    full = lambda v: np.broadcast_to(v, height.shape)
    save(name + "_c", color)
    save(name + "_n", normal(height, strength))
    save(name + "_m", np.stack([full(metal), occ, full(0.0), full(smooth)], -1))
    if emission is not None:
        save(name + "_e", emission)


# ---------------------------------------------------------------- ground
def asphalt():
    n = 1024
    grain, fine, stains = noise(n, 0.4, 1, 60), noise(n, 0.0, 2, 160), noise(n, 2.6, 3)
    stones = np.clip((fine - 0.58) * 5, 0, 1)
    ridge = np.abs(noise(n, 2.3, 4, 2, 60) - 0.5)
    crack = np.clip(1 - ridge / 0.0045, 0, 1) * (noise(n, 2.5, 5) > 0.56)
    v = 0.235 + (grain - 0.5) * 0.11 + stones * 0.12 + (stains - 0.5) * 0.09 - crack * 0.11
    write("asphalt", grey(v) * rgb(1.0, 1.0, 1.025), grain * 0.5 + stones * 0.5 - crack * 0.9,
          np.clip(0.16 + (stains - 0.5) * 0.18, 0.05, 0.4), 1.5)


def pavers():
    n, cells = 1024, 10
    y, x = np.mgrid[0:n, 0:n] / n * cells
    iy = y.astype(int)
    x2 = (x * 0.5 + (iy % 2) * 0.5) % (cells / 2)
    ix = x2.astype(int)
    fx, fy = (x2 - ix) * 2, y - iy
    edge = np.minimum(np.minimum(fx, 2 - fx), np.minimum(fy, 1 - fy))
    top = np.clip((edge - 0.035) / 0.06, 0, 1)
    tone = np.random.default_rng(8).random((cells, cells))[iy, ix]
    g, s = noise(n, 0.7, 9, 30), noise(n, 2.5, 10)
    base = mix(rgb(0.50, 0.48, 0.455), rgb(0.62, 0.595, 0.56), tone) * (0.84 + 0.22 * g + 0.16 * (s - 0.5))[..., None]
    write("pavers", mix(rgb(0.20, 0.19, 0.175), base, top), top * 0.8 + g * 0.18, 0.16 + 0.1 * s, 3.0, ao=1.2)


def concrete():
    n = 512
    g, s = noise(n, 0.8, 11, 20), noise(n, 2.6, 12)
    pits = np.clip((noise(n, 0.3, 13, 40) - 0.70) * 8, 0, 1)
    v = 0.62 + (g - 0.5) * 0.10 + (s - 0.5) * 0.20 - pits * 0.14
    write("concrete", grey(v) * rgb(1, 0.985, 0.96), g * 0.4 - pits, 0.2, 1.6)


def plaster():
    n = 512
    g, s = noise(n, 0.9, 14, 14), noise(n, 2.7, 15)
    write("plaster", grey(0.90 + (g - 0.5) * 0.10 + (s - 0.5) * 0.14), g, 0.12, 2.4)


def grass():
    n = 1024
    blade, clump, patch = noise(n, 0.25, 16, 70), noise(n, 1.6, 17, 6, 90), noise(n, 2.6, 18)
    c = mix(rgb(0.13, 0.20, 0.045), rgb(0.36, 0.43, 0.13), np.clip(blade * 0.75 + clump * 0.45 - 0.12, 0, 1))
    c = mix(c, rgb(0.44, 0.40, 0.19), np.clip((patch - 0.56) * 1.6, 0, 0.45))
    write("grass", c, blade * 0.7 + clump * 0.6, 0.12, 4.0, ao=0.9)


def brick_field(n, rows, per_row, seed):
    y, x = np.mgrid[0:n, 0:n] / n
    iy = (y * rows).astype(int)
    sx = (x * per_row + (iy % 2) * 0.5) % per_row
    ix = sx.astype(int)
    fx, fy = (sx - ix) * (rows / per_row), y * rows - iy
    edge = np.minimum(np.minimum(fx, rows / per_row - fx), np.minimum(fy, 1 - fy))
    tone = np.random.default_rng(seed).random((rows, per_row))[iy, ix]
    return np.clip((edge - 0.06) / 0.07, 0, 1), tone


def bricks():
    n = 1024
    top, tone = brick_field(n, 24, 8, 19)
    g = noise(n, 0.8, 20, 20)
    c = mix(rgb(0.36, 0.145, 0.09), rgb(0.56, 0.27, 0.175), tone) * (0.80 + 0.4 * g)[..., None]
    write("bricks", mix(rgb(0.60, 0.57, 0.52), c, top), top * 0.8 + g * 0.2, 0.15, 3.0, ao=1.0)


def roof_tiles():
    n, rows = 512, 8
    y, x = np.mgrid[0:n, 0:n] / n * rows
    iy = y.astype(int)
    fx, fy = (x + (iy % 2) * 0.5) % 1, y - iy
    tone = np.random.default_rng(21).random((rows, rows + 1))[iy, ((x + (iy % 2) * 0.5) % rows).astype(int)]
    curve = np.sqrt(np.clip(1 - (2 * fx - 1) ** 2, 0, 1))
    h = curve * 0.5 + fy * 0.7
    c = mix(rgb(0.44, 0.165, 0.10), rgb(0.62, 0.28, 0.17), tone) * (0.60 + 0.42 * curve)[..., None]
    write("rooftile", c * (0.85 + 0.3 * noise(n, 1.5, 22, 6))[..., None], h, 0.22, 3.4, ao=0.7)


def bark():
    n = 256
    g = noise(n, 1.0, 23, 4)
    ridges = np.abs(np.sin((np.mgrid[0:n, 0:n][1] / n * 9 + (g - 0.5) * 2.2) * np.pi))
    write("bark", mix(rgb(0.15, 0.11, 0.075), rgb(0.40, 0.32, 0.24), ridges * 0.7 + g * 0.3), ridges, 0.1, 4.0)


# ---------------------------------------------------------------- cabin materials
def cabin():
    n = 256
    y, x = np.mgrid[0:n, 0:n] / n
    weave = np.abs(np.sin(x * np.pi * 32)) * 0.5 + np.abs(np.sin(y * np.pi * 32)) * 0.5
    g = noise(n, 0.8, 24, 10)
    write("fabric", grey(0.62 + weave * 0.28 + (g - 0.5) * 0.12), weave, 0.08, 2.2)
    pebble = noise(n, 1.1, 25, 22, 70)
    write("grain", grey(0.86 + (pebble - 0.5) * 0.18), np.clip(pebble * 1.4 - 0.2, 0, 1), 0.32, 2.6)


# ---------------------------------------------------------------- foliage
def leaves():
    n = 512
    img, depth = np.zeros((n, n, 3)), np.zeros((n, n))
    alpha = np.zeros((n, n))
    rng = np.random.default_rng(26)
    yy, xx = np.mgrid[0:n, 0:n]
    img[:] = rgb(0.16, 0.25, 0.06)
    for k in range(330):
        r = n * 0.44 * np.sqrt(rng.random())
        a = rng.random() * 2 * np.pi
        cx, cy, t = n / 2 + r * np.cos(a), n / 2 + r * np.sin(a), rng.random() * 2 * np.pi
        length, width = rng.uniform(20, 32), rng.uniform(8, 12)
        x0, x1 = int(max(cx - 34, 0)), int(min(cx + 34, n))
        y0, y1 = int(max(cy - 34, 0)), int(min(cy + 34, n))
        dx, dy = xx[y0:y1, x0:x1] - cx, yy[y0:y1, x0:x1] - cy
        u, v = (dx * np.cos(t) + dy * np.sin(t)) / length, (-dx * np.sin(t) + dy * np.cos(t)) / width
        inside = np.abs(v) < np.clip(1 - u * u, 0, 1) * (1 - 0.3 * u)
        shade = (0.50 + 0.55 * k / 330) * (1 - 0.35 * (np.abs(v) < 0.10)) * (0.92 + 0.12 * np.sign(v))
        tint = mix(rgb(0.17, 0.30, 0.065), rgb(0.40, 0.50, 0.14), rng.random())
        region = img[y0:y1, x0:x1]
        region[inside] = (tint[None, None] * shade[..., None])[inside]
        alpha[y0:y1, x0:x1][inside] = 1
        depth[y0:y1, x0:x1][inside] = 0.4 + 0.6 * k / 330
    save("leaves_c", np.dstack([img, alpha]))
    save("leaves_n", normal(blur(depth, 1.5), 2.0))


# ---------------------------------------------------------------- facades: 4 bays x 4 floors per texture
def facade(name, seed, wall, windows, frame, panes, lit=0.42, sill=True, strength=5.0, wall_smooth=0.14,
           joints=0.0, wall_height=None, glass_tint=(1.0, 1.0, 1.0), bars=0.02, ac=0.0, shop=False):
    """windows: list of (x0, x1, y0, y1) inside one bay/floor cell. panes: (columns, rows)."""
    n = 1024
    rows = 1 if shop else 4
    yy, xx = np.mgrid[0:n if not shop else n // 2, 0:n]
    hpx = yy.shape[0]
    X, Y = (xx + 0.5) / n * 4, (hpx - yy - 0.5) / hpx * rows
    ix, iy = X.astype(int) % 4, Y.astype(int) % rows
    fx, fy = X - np.floor(X), Y - np.floor(Y)
    rng = np.random.default_rng(seed)
    sub = lambda f: f[:hpx, :]

    color = np.array(wall, float).copy() if np.ndim(wall) == 3 else np.broadcast_to(np.array(wall, float), (hpx, n, 3)).copy()
    if color.shape[0] != hpx:
        color = color[:hpx]
    g, dirt = sub(noise(n, 0.9, seed + 100, 10)), sub(noise(n, 2.4, seed + 101))
    color *= (0.90 + 0.12 * g + 0.22 * (dirt - 0.5))[..., None]
    height = (np.full((hpx, n), 0.6) if wall_height is None else wall_height[:hpx].copy()) + g * 0.03
    smooth = np.full((hpx, n), wall_smooth)
    emission = np.zeros((hpx, n, 3))
    metal = np.zeros((hpx, n))   # glass mirrors the street, so it is stored as a dark metal
    if joints:
        gap = np.minimum(np.minimum(fx, 1 - fx), np.minimum(fy, 1 - fy) * 0.86) < joints
        color[gap] *= 0.55
        height[gap] -= 0.25

    for w, (x0, x1, y0, y1) in enumerate(windows):
        inside = (fx > x0) & (fx < x1) & (fy > y0) & (fy < y1)
        u, v = (fx - x0) / (x1 - x0), (fy - y0) / (y1 - y0)
        if sill:
            ledge = (fx > x0 - 0.03) & (fx < x1 + 0.03) & (fy > y0 - 0.045) & (fy < y0)
            color[ledge], height[ledge] = np.array(frame) * 0.92, 1.0
            # rain streaks under the sill and shade from the reveal above
            below = (fx > x0) & (fx < x1) & (fy <= y0 - 0.045)
            color[below] *= (0.90 + 0.10 * np.clip((y0 - 0.045 - fy) / 0.12, 0, 1))[below][:, None]
        cell = rng.random((rows, 4, 4))
        kind, on, tone, warm = (cell[iy, ix, k] for k in range(4))
        fw, fh = 0.035 / (x1 - x0), 0.035 / (y1 - y0)
        border = (u < fw) | (u > 1 - fw) | (v < fh) | (v > 1 - fh)
        for k in range(1, panes[0]):
            border |= np.abs(u - k / panes[0]) < bars / (x1 - x0)
        for k in range(1, panes[1]):
            border |= np.abs(v - k / panes[1]) < bars / (y1 - y0)
        glass = inside & ~border

        sky = mix(rgb(0.055, 0.075, 0.10), rgb(0.21, 0.28, 0.35), np.clip(v * 0.9 + (tone - 0.5) * 0.4, 0, 1))
        room = sky * np.array(glass_tint)
        fold = 0.82 + 0.18 * np.sin(u * 90)
        curtain = ((kind < 0.34) & ((u < 0.24) | (u > 0.76))) | ((kind > 0.82) & (v > 0.45))
        cloth = mix(rgb(0.60, 0.56, 0.49), rgb(0.44, 0.45, 0.48), tone) * fold[..., None] * 0.62
        room = np.where((curtain & (not shop))[..., None], cloth, room)
        lamp = mix(rgb(1.0, 0.70, 0.36), rgb(0.86, 0.90, 1.0), np.clip((warm - 0.72) * 4, 0, 1))
        glow = np.where(on < lit, 0.42 + 0.58 * tone, 0.0) * (0.55 + 0.45 * np.clip(v * 1.3, 0, 1))
        glow = np.where(curtain & (not shop), glow * 0.5, glow)
        # what stands inside: shelves with goods in shops, furniture and ceiling lights in rooms
        count = 5 if shop else 3
        shelf, column = np.clip((v * 1.5 * count).astype(int), 0, 9), np.clip((u * (13 if shop else 5)).astype(int), 0, 15)
        goods, hue = rng.random((rows, 4, 10, 16)), rng.random((rows, 4, 10, 16, 3))
        item, paint_ = goods[iy, ix, shelf, column], hue[iy, ix, shelf, column]
        within = v * 1.5 * count - shelf
        stocked = (v < 0.66) if shop else (v < 0.24)
        seen = np.ones((hpx, n, 3))
        if shop:
            shown = stocked & (kind < 0.72)
            seen[shown & (within < item * 0.75 + 0.12)] = (0.25 + 0.75 * paint_)[shown & (within < item * 0.75 + 0.12)] * 0.62
            seen[shown & (within < 0.10)] = 0.16
            seen[(kind >= 0.72) & (v < 0.34) & (item > 0.45)] = 0.22
            seen[v > 0.90] = 1.25
        else:
            seen[stocked & (item > 0.5)] = 0.30
            seen[v > 0.93] = 1.2

        color[inside], height[inside] = np.array(frame), 0.42
        color[glass], height[glass] = room[glass], 0.20
        smooth[inside], smooth[glass] = 0.45, 0.93
        mirror = glass & (shop | ~curtain)
        metal[mirror] = 0.80
        color[mirror] = np.clip(room[mirror] * 1.55 + 0.06, 0, 1)
        emission[glass] = np.clip(lamp * glow[..., None] * seen, 0, 1)[glass]

    if ac:
        units = rng.random((rows, 4)) < ac
        box = units[iy, ix] & (fx > 0.03) & (fx < 0.19) & (fy > 0.10) & (fy < 0.24)
        fan = np.hypot((fx - 0.11) / 0.8, fy - 0.17) < 0.05
        color[box], height[box] = rgb(0.74, 0.74, 0.72), 1.15
        color[box & fan] = rgb(0.26, 0.27, 0.28)

    def occlusion(h):
        pad = np.vstack([h, h])[:n] if shop else h
        return np.clip(1 - np.clip(blur(pad, 9) - pad, 0, 1) * 1.6, 0.3, 1)[:hpx]

    occ = occlusion(height)
    color *= (0.45 + 0.55 * occ)[..., None]
    save(name + "_c", color)
    save(name + "_n", normal(np.clip(height, 0, 1.2), strength))
    save(name + "_m", np.stack([metal, occ, np.zeros_like(height), smooth], -1))
    save(name + "_e", emission)


def facades():
    n = 1024
    one = lambda *w: [w]
    brick_top, tone = brick_field(n, 160, 48, 31)
    red = mix(rgb(0.56, 0.52, 0.46), mix(rgb(0.36, 0.15, 0.095), rgb(0.54, 0.255, 0.165), tone), brick_top)
    stripes = np.abs(((np.mgrid[0:n, 0:n][0] / n * 32) % 1) - 0.5) > 0.46
    stone = np.where(stripes[..., None], rgb(0.50, 0.40, 0.28), rgb(0.74, 0.62, 0.46))
    white = (0.93, 0.93, 0.91)
    return [
        lambda: facade("facade_panel", 41, (0.70, 0.64, 0.54), one(0.20, 0.80, 0.30, 0.82), white, (2, 1), joints=0.011, ac=0.22),
        lambda: facade("facade_brick", 42, red, one(0.26, 0.74, 0.24, 0.80), white, (2, 2), ac=0.12,
                       wall_height=0.52 + brick_top * 0.10),
        lambda: facade("facade_office", 43, (0.30, 0.335, 0.36), one(0.025, 0.975, 0.16, 0.985), (0.20, 0.215, 0.23),
                       (2, 1), lit=0.5, sill=False, strength=3.0, wall_smooth=0.6, glass_tint=(0.72, 0.95, 1.18), bars=0.012),
        lambda: facade("facade_hotel", 44, stone, one(0.30, 0.70, 0.10, 0.84), (0.25, 0.21, 0.17), (2, 1),
                       wall_height=0.6 - stripes * 0.12),
        lambda: facade("facade_modern", 45, (0.80, 0.80, 0.785), [(0.05, 0.60, 0.26, 0.84), (0.70, 0.92, 0.26, 0.84)],
                       (0.14, 0.145, 0.15), (2, 1), sill=False),
        lambda: facade("facade_house", 46, (0.83, 0.75, 0.62), one(0.28, 0.72, 0.28, 0.78), white, (2, 2), lit=0.5, ac=0.15),
        lambda: facade("facade_shop", 47, (0.42, 0.41, 0.395), one(0.05, 0.95, 0.10, 0.74), (0.10, 0.105, 0.11), (2, 1),
                       lit=0.9, sill=False, shop=True),
    ]


# ---------------------------------------------------------------- effects and helpers
def effects():
    n = 256
    save("noise", np.dstack([noise(n, 2.2, 51), noise(n, 1.6, 52, 3), noise(n, 0.6, 53, 12)]))
    y, x = (np.mgrid[0:128, 0:128] + 0.5) / 64 - 1
    soft = np.clip(1 - np.hypot(x, y), 0, 1) ** 2
    save("glow", np.dstack([np.ones((128, 128, 3)), soft]))
    # light thrown on the road by headlamps: narrow at the car (bottom), wide ahead
    v = (1 - y) / 2
    beam = np.exp(-((x / (0.18 + 0.75 * v)) ** 2) * 2.2) * np.clip(v * 9, 0, 1) * (1 - v) ** 1.3
    save("beam", np.dstack([np.ones((128, 128, 3)), np.clip(beam, 0, 1)]))
    yy, xx = (np.mgrid[0:128, 0:16] + 0.5)
    streak = np.exp(-((xx / 8 - 1) / 0.35) ** 2) * np.sin(yy / 128 * np.pi)
    save("streak", np.dstack([np.ones((128, 16, 3)), streak]))


def face(skin, hair, eye, size):
    """One skin cell: plain skin below v = 0.3 (hands, neck), a face above it, v up like Unity's UVs.

    Matches build_people.py: u = 0.5 + x / 0.17 and v = 0.30 + (z - 1.50) / 0.28 * 0.68.
    """
    y, x = (np.mgrid[size - 1:-1:-1, 0:size] + 0.5) / size   # y = v, 1 at the top row
    skin = np.array(skin)
    img = np.ones((size, size, 3)) * skin

    def blob(cx, cy, rx, ry):
        return np.exp(-(((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2))

    def mix(mask, color, k=1.0):
        m = np.clip(mask * k, 0, 1)[..., None]
        img[:] = img * (1 - m) + np.asarray(color) * m

    for ex in (0.318, 0.682):
        mix(blob(ex, 0.655 + 0.04, 0.10, 0.05), skin * 0.86, 0.45)            # the socket's shadow
    for ex in (0.27, 0.73):
        mix(blob(ex, 0.55, 0.09, 0.06), skin * np.array([1.06, 0.88, 0.86]), 0.30)  # cheeks
    mix(blob(0.5, 0.6, 0.035, 0.06), skin * 1.06, 0.35)                         # the bridge of the nose catches light
    mix(blob(0.5, 0.33, 0.16, 0.06), skin * 0.9, 0.35)                          # under the chin
    for ex, side in ((0.318, -1), (0.682, 1)):
        dx, dy = (x - ex) / 0.072, (y - 0.693) / 0.027
        eye_shape = np.abs(dx) ** 1.7 + dy ** 2
        inside = eye_shape < 1
        img[inside] = [0.92, 0.90, 0.87]
        iris = np.hypot(x - ex, (y - 0.692) * 1.0) < 0.030
        img[inside & iris] = eye
        img[inside & (np.hypot(x - ex, y - 0.692) < 0.013)] = [0.04, 0.03, 0.03]
        lid = (eye_shape > 0.75) & (eye_shape < 1.5) & (y > 0.69)
        img[lid] = skin * 0.32                                                  # lashes along the upper lid
        # the brow: an arch above the eye, thicker near the nose
        t = (x - ex) * side / 0.09
        arch = 0.757 + 0.012 * (1 - t ** 2) - 0.004 * t
        thick = 0.011 * (1.25 - 0.45 * t)
        brow = (np.abs(t) < 1) & (np.abs(y - arch) < thick)
        img[brow] = np.asarray(hair) * 0.85 + skin * 0.15
    for nx in (0.46, 0.54):
        mix(blob(nx, 0.572, 0.018, 0.010), skin * 0.5, 0.9)                     # nostrils
    lips = skin * np.array([0.86, 0.6, 0.6])
    t = (x - 0.5) / 0.115
    upper = (np.abs(t) < 1) & (y > 0.509) & (y < 0.509 + 0.020 * np.clip(1 - t ** 2, 0, 1) ** 0.5 + 0.004 * np.cos(t * 6))
    lower = (np.abs(t) < 0.9) & (y < 0.509) & (y > 0.509 - 0.026 * np.clip(1 - (t / 0.9) ** 2, 0, 1) ** 0.5)
    img[upper | lower] = lips
    img[(np.abs(t) < 1) & (np.abs(y - 0.509) < 0.004)] = skin * 0.38            # the line of the mouth
    return img


def people():
    """Atlas, 8 x 8 cells of 64 px: columns are skin, hair, top, sleeves, trousers, shoes, detail, bag; rows are outfits.

    Every skin cell holds a face in its upper part; the rest of each cell is one flat colour.
    Unity's row r (material offset r / 8) is the r-th cell from the bottom of the image.
    """
    hexes = [
        "E0AC85 2B1B12 2F4B6E 2F4B6E 2A2D33 1A1A1A D8D8D4 5B3A22", "C98F68 17110D 8E2F2B 8E2F2B 3C4A63 E6E6E2 F0EDE4 222222",
        "EABF9C 5A3A20 D9D4C7 D9D4C7 5A5348 4A2F1E 3A6B63 8A6A48", "B97F58 120D0A 3D5A44 3D5A44 23262B 2A2A2A C9A14A 33373D",
        "DDA27A 2A1A10 1F2227 1F2227 1F2227 0F0F0F E9E9E9 7A1F28", "F0C8A8 8A5A2C 6C4C7F 6C4C7F 2E3A55 EDEAE2 F2D7C9 C7A27C",
        "C88C64 0F0C0A B87A3C B87A3C 4B4F57 D9D9D9 E9E2D2 111111", "E5B48F 3A2415 5E8BA8 E8E6E0 6B5A45 5A3A22 E8E6E0 2E4A3A",
    ]
    eyes = ["3B2414", "24160C", "4A6A3A", "1E140C", "2C1C10", "4F7593", "21150D", "5A4024"]
    cell, ss = 64, 4
    rows = [[[int(h[k:k + 2], 16) / 255 for k in (0, 2, 4)] for h in line.split()] for line in hexes]
    img = np.zeros((cell * 8, cell * 8, 3))
    for r, colours in enumerate(rows):
        top = cell * (7 - r)
        for c, colour in enumerate(colours):
            img[top:top + cell, c * cell:(c + 1) * cell] = colour
        eye = [int(eyes[r][k:k + 2], 16) / 255 for k in (0, 2, 4)]
        big = face(colours[0], colours[1], eye, cell * ss)
        img[top:top + cell, 0:cell] = big.reshape(cell, ss, cell, ss, 3).mean(axis=(1, 3))
    save("people_c", img)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    jobs = [asphalt, pavers, concrete, plaster, grass, bricks, roof_tiles, bark, cabin, leaves, effects, people, *facades()]
    with ThreadPoolExecutor(4) as pool:
        for job in [pool.submit(j) for j in jobs]:
            job.result()
    files = os.listdir(OUT)
    total = sum(os.path.getsize(os.path.join(OUT, f)) for f in files if f.endswith(".png"))
    print(len([f for f in files if f.endswith(".png")]), "textures,", total // 1048576, "MB", file=sys.stdout)
