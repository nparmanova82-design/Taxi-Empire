"""Taxi Empire 0.8 line-up: cars people know from the streets of Tashkent, from a Matiz to an Aurus.

Every car is built from its real size (length, width, height, wheelbase, overhang, wheel) and a few
shape choices: how boxy it is, where the glass starts, how the roof falls, which grille and lamps it has.
Each one gets its own face from car_faces.py: lamps, grilles and tail lamps projected onto the body.
Fifteen cars follow the photos of the owner of the game: faces and tails are traced in car_faces.py, the
side view is in the numbers below. No logos or badges are modelled. The Karvon S1 cabin (dashboard, seats) is shared; Unity scales it to
fit each body with the numbers written to real_cars.json.

Front is -Y, up +Z, metres; the driver sits at x = +0.36 (Unity x = -0.36).
Run headless:  blender -b TaxiEmpire.blend --python build_real_cars.py [-- only_id ...]
"""
import json
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import delaunay_2d_cdt

ROOT = r"C:\Users\admin\Desktop\Taxi Empire"
ART = os.path.join(ROOT, "TaxiEmpire3D", "Assets", "Art", "Cars")
PREVIEW = os.path.join(ROOT, "Docs", "cars")

V = {"__name__": "shop"}
_p = os.path.join(ROOT, "Blender", "build_vehicles.py")
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), V)
H = V["H"]
_new_object = H["new_object"]
PREFIX = [""]
V["new_object"] = lambda name, *a, **k: _new_object(PREFIX[0] + name, *a, **k)
obj = V["new_object"]
add_box, add_cyl, loft, cut = H["add_box"], H["add_cyl"], H["loft"], H["cut"]
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
RX, RZ = V["RX"], V["RZ"]
mid = lambda f: f.calc_center_median()
F = {"__name__": "car_faces"}
_p = os.path.join(ROOT, "Blender", "car_faces.py")
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), F)

R = {"__name__": "real_nexia"}
_p = os.path.join(ROOT, "Blender", "real_nexia.py")
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), R)
R["G"].update(ROOT=ROOT, add_box=add_box, obj=lambda *a, **k: obj(*a, **k))

# Karvon S1 cabin, the one every car shares: windscreen base, belt, eye, half width of the tub
M = {"__name__": "real_models"}
_p = os.path.join(ROOT, "Blender", "real_models.py")
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), M)
M["G"].update(ROOT=ROOT, add_box=add_box, cut=cut, obj=lambda *a, **k: obj(*a, **k))

T = {"__name__": "traffic_cars"}
_p = os.path.join(ROOT, "Blender", "traffic_cars.py")
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), T)
T["G"].update(H=H, add_box=add_box, PREFIX=PREFIX, obj=lambda *a, **k: obj(*a, **k))

P = {"__name__": "car_parts"}
_p = os.path.join(ROOT, "Blender", "car_parts.py")
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), P)
P["G"].update(F=F, R=R, cut=cut)
P["install"]()

KARVON = dict(ws=-1.00, belt=0.90, eye=1.222, eye_y=0.27, tub=0.80, floor=0.27, shelf=1.60, roof=1.40, seat_x=0.36)

# ------------------------------------------------------------------ the line-up
# kind: sedan | hatch | suv.  ws: windscreen base behind the front axle.  rake: windscreen run.
# grille: small | wing | bars | split | kidney | star | tall | byd.  box: 0 rounded .. 1 square
CARS = [
    # start: the three cars a new career may take for free
    dict(id="matiz", brand="Daewoo", name="Matiz", kind="hatch", L=3.495, W=1.495, H=1.485, wb=2.34, fo=0.62, r=0.280, tire=0.155,
         box=0.15, ws=0.2, rake=0.78, belt=0.90, nose=0.9, grille="wing", lamp=(0.56, 0.72), lampx=0.50, spokes=5,
         paint=(0.60, 0.80, 0.12), metal=0.2, smooth=0.75, roofw=0.06, rim=("alloy", 7),
         win=dict(b="paint", end=(-0.10, -0.24)),
         mirror="trim"),
    dict(id="nexia2", brand="Daewoo", name="Nexia 2", kind="sedan", L=4.482, W=1.662, H=1.393, wb=2.52, fo=0.86, r=0.288, tire=0.175,
         box=0.5, ws=0.36, rake=0.66, belt=0.84, nose=0.78, grille="bars", lamp=(0.55, 0.66), lampx=0.38, spokes=6,
         paint=(0.66, 0.67, 0.72), metal=0.6, smooth=0.8, deck=0.98, trunk=1.0, rim=("hubcap", 8), real=True,
         win=dict(b="paint", end=(0.04, -0.32)),
         mirror="trim"),
    dict(id="spark", brand="Chevrolet", name="Spark", kind="hatch", L=3.640, W=1.597, H=1.522, wb=2.375, fo=0.70, r=0.285, tire=0.165,
         box=0.3, ws=0.18, rake=0.88, belt=0.92, nose=0.96, grille="split", lamp=(0.60, 0.76), lampx=0.42, spokes=5,
         paint=(0.94, 0.94, 0.93), metal=0.0, smooth=0.8, roofw=0.05, rim=("alloy", 7),
         win=dict(b="paint", end=(-0.10, -0.24)),
         mirror="trim"),
    # comfort
    dict(id="nexia3", brand="Chevrolet", name="Nexia 3", kind="sedan", L=4.31, W=1.71, H=1.505, wb=2.48, fo=0.80, r=0.300, tire=0.185,
         box=0.25, ws=0.30, rake=0.80, belt=0.91, nose=0.86, grille="split", lamp=(0.62, 0.76), lampx=0.36, spokes=7,
         paint=(0.96, 0.96, 0.95), metal=0.0, smooth=0.85, deck=1.06, trunk=1.08, rim=("alloy", 8),
         win=dict(end=(0.10, -0.36))),
    dict(id="lacetti", brand="Chevrolet", name="Lacetti", kind="sedan", L=4.515, W=1.725, H=1.445, wb=2.60, fo=0.86, r=0.310, tire=0.195,
         box=0.3, ws=0.32, rake=0.80, belt=0.89, nose=0.83, grille="wing", lamp=(0.59, 0.71), lampx=0.36, spokes=10,
         paint=(0.05, 0.17, 0.58), metal=0.6, smooth=0.85, deck=1.04, trunk=1.05, rim=("alloy", 8),
         win=dict(end=(0.10, -0.36))),
    dict(id="cobalt", brand="Chevrolet", name="Cobalt", kind="sedan", L=4.48, W=1.735, H=1.514, wb=2.62, fo=0.84, r=0.305, tire=0.185,
         box=0.45, ws=0.34, rake=0.78, belt=0.92, nose=0.89, grille="split", lamp=(0.62, 0.75), lampx=0.38, spokes=8,
         paint=(0.97, 0.97, 0.96), metal=0.0, smooth=0.85, deck=1.08, trunk=1.1, rim=("alloy", 8),
         win=dict(end=(0.08, -0.36))),
    # comfort+
    dict(id="gentra", brand="Chevrolet", name="Gentra", kind="sedan", L=4.515, W=1.725, H=1.445, wb=2.60, fo=0.86, r=0.310, tire=0.195,
         box=0.3, ws=0.32, rake=0.80, belt=0.89, nose=0.83, grille="split", lamp=(0.60, 0.72), lampx=0.36, spokes=6,
         paint=(0.035, 0.035, 0.04), metal=0.5, smooth=0.88, deck=1.03, trunk=1.04, rim=("alloy", 8),
         win=dict(end=(0.14, -0.34), chrome=True)),
    dict(id="onix", brand="Chevrolet", name="Onix", kind="sedan", L=4.474, W=1.730, H=1.471, wb=2.60, fo=0.88, r=0.310, tire=0.185,
         box=0.25, ws=0.30, rake=0.92, belt=0.90, nose=0.84, grille="split", lamp=(0.66, 0.74), lampx=0.32, spokes=10,
         paint=(0.96, 0.96, 0.95), metal=0.0, smooth=0.9, deck=1.05, trunk=1.07, rim=("alloy", 8),
         win=dict(end=(0.10, -0.36))),
    dict(id="monza", brand="Chevrolet", name="Monza", kind="sedan", L=4.656, W=1.798, H=1.465, wb=2.64, fo=0.92, r=0.316, tire=0.205,
         box=0.2, ws=0.32, rake=0.96, belt=0.91, nose=0.85, grille="byd", lamp=(0.68, 0.74), lampx=0.36, spokes=5,
         paint=(0.22, 0.22, 0.26), metal=0.7, smooth=0.9, fastback=True, deck=1.06, trunk=1.08, rim=("alloy", 9),
         win=dict(end=(0.14, -0.38))),
    # business
    dict(id="malibu1", brand="Chevrolet", name="Malibu", kind="sedan", L=4.865, W=1.855, H=1.465, wb=2.737, fo=0.94, r=0.340, tire=0.225,
         box=0.35, ws=0.40, rake=0.86, belt=0.92, nose=0.87, grille="split", lamp=(0.66, 0.77), lampx=0.36, spokes=10,
         paint=(0.035, 0.035, 0.04), metal=0.5, smooth=0.9, deck=1.06, trunk=1.08, chrome=True, rim=("alloy", 9),
         win=dict(end=(0.12, -0.38), chrome=True)),
    dict(id="malibu2", brand="Chevrolet", name="Malibu 2", kind="sedan", L=4.922, W=1.854, H=1.464, wb=2.829, fo=0.95, r=0.345, tire=0.235,
         box=0.15, ws=0.38, rake=0.96, belt=0.92, nose=0.83, grille="split", lamp=(0.67, 0.74), lampx=0.40, spokes=5,
         paint=(0.03, 0.032, 0.04), metal=0.75, smooth=0.9, fastback=True, deck=1.06, chrome=True, trunk=1.08, rim=("alloy", 10),
         win=dict(end=(0.20, -0.40), chrome=True, kick=0.05, div=0.02)),
    dict(id="champion", brand="BYD", name="Champion", kind="sedan", L=4.765, W=1.837, H=1.495, wb=2.718, fo=0.95, r=0.330, tire=0.215,
         box=0.2, ws=0.36, rake=0.92, belt=0.94, nose=0.86, grille="byd", lamp=(0.66, 0.73), lampx=0.32, spokes=5,
         paint=(0.95, 0.95, 0.96), metal=0.2, smooth=0.9, deck=1.09, trunk=1.1, rim=("alloy", 10),
         win=dict(end=(0.14, -0.44), chrome=True, kick=0.05),
         fastback=True),
    dict(id="chazor", brand="BYD", name="Chazor", kind="sedan", L=4.785, W=1.890, H=1.495, wb=2.72, fo=0.98, r=0.340, tire=0.225,
         box=0.1, ws=0.36, rake=0.98, belt=0.94, nose=0.88, grille="byd", lamp=(0.66, 0.71), lampx=0.30, spokes=12,
         paint=(0.20, 0.29, 0.43), metal=0.7, smooth=0.9, fastback=True, deck=1.08, trunk=1.1, rim=("alloy", 10),
         win=dict(end=(0.14, -0.44), chrome=True, kick=0.05)),
    dict(id="songplus", brand="BYD", name="Song Plus", kind="suv", L=4.775, W=1.890, H=1.670, wb=2.765, fo=0.95, r=0.365, tire=0.235,
         box=0.25, ws=0.32, rake=0.90, belt=1.06, nose=0.99, clear=0.30, grille="byd", lamp=(0.80, 0.86), lampx=0.32, spokes=10,
         paint=(0.03, 0.03, 0.035), metal=0.7, smooth=0.9, rails=True, rim=("alloy", 10),
         gate=(0.66, 0.16), win=dict(end=(0.44, -0.02), chrome=True, kick=0.05, div=-0.14)),
    dict(id="leapmotor", brand="Leapmotor", name="C11", kind="suv", L=4.750, W=1.905, H=1.675, wb=2.93, fo=0.90, r=0.370, tire=0.235,
         box=0.15, ws=0.30, rake=0.94, belt=1.12, nose=0.92, clear=0.28, grille="byd", lamp=(0.80, 0.86), lampx=0.36, spokes=5,
         paint=(0.70, 0.74, 0.72), paint2=(0.02, 0.02, 0.025), metal=0.5, smooth=0.9, handles="paint", rim=("aero", 5),
         win=dict(end=(0.22, -0.10), div=-0.18)),
    # premium
    dict(id="mercedes_w221", brand="Mercedes-Benz", name="S-Class W221", kind="sedan", L=5.206, W=1.871, H=1.485, wb=3.165, fo=0.93,
         r=0.345, tire=0.255, box=0.25, ws=0.62, rake=0.92, belt=0.99, nose=0.84, grille="star", lamp=(0.66, 0.76), lampx=0.36,
         spokes=10, paint=(0.02, 0.02, 0.025), metal=0.6, smooth=0.95, deck=1.07, chrome=True, rim=("double", 5),
         win=dict(end=(0.10, -0.30), chrome=True, div=-0.12)),
    dict(id="mercedes_s", brand="Mercedes-Benz", name="S-Class W222", kind="sedan", L=5.246, W=1.905, H=1.494, wb=3.165, fo=0.86,
         model="sclass", plates=((-2.460, 0.415), (2.680, 0.825)), tailz=(0.72, 0.97),
         r=0.353, tire=0.255, box=0.2, ws=0.515, rake=0.91, belt=0.985, nose=0.85, grille="star", lamp=(0.58, 0.82), lampx=0.38,
         spokes=10, paint=(0.62, 0.64, 0.67), metal=0.8, smooth=0.95, deck=1.07, chrome=True, handles="paint", rim=("multi", 10),
         win=dict(end=(0.14, -0.30), chrome=True, div=-0.10)),
    dict(id="maybach", brand="Mercedes-Maybach", name="S-Class", kind="sedan", L=5.453, W=1.905, H=1.498, wb=3.365, fo=0.86,
         model="sclass", longer=0.20, fine=True, plates=((-2.460, 0.415), (2.680, 0.825)), tailz=(0.72, 0.97),
         r=0.353, tire=0.255, box=0.3, ws=0.515, rake=0.91, belt=0.985, nose=0.87, grille="tall", lamp=(0.58, 0.82), lampx=0.38,
         spokes=10, paint=(0.025, 0.025, 0.03), paint2=(0.60, 0.61, 0.63), split=0.93, metal=0.6, smooth=0.96, deck=1.08,
         chrome=True, handles="paint", rim=("disc", 10),
         win=dict(end=(0.16, -0.26), chrome=True, div=-0.08)),
    dict(id="phantom", brand="Rolls-Royce", name="Phantom", kind="sedan", L=5.762, W=2.018, H=1.646, wb=3.552, fo=0.98, r=0.399, tire=0.255,
         model="phantom", plates=((-2.560, 0.36), (3.030, 0.62)), tailz=(0.72, 0.95),
         box=0.65, ws=0.762, rake=0.86, belt=1.155, nose=0.98, grille="tall", lamp=(0.76, 0.94), lampx=0.36, spokes=8,
         paint=(0.03, 0.035, 0.06), paint2=(0.55, 0.56, 0.58), split=1.02, metal=0.5, smooth=0.96, deck=1.12, trunk=1.10,
         chrome=True, rim=("disc", 8),
         win=dict(end=(-0.02, -0.30), chrome=True)),
    dict(id="aurus", brand="Aurus", name="Senat", kind="sedan", L=5.631, W=2.000, H=1.650, wb=3.30, fo=1.00, r=0.375, tire=0.275,
         box=0.6, ws=0.80, rake=0.92, belt=1.10, nose=1.00, grille="tall", lamp=(0.80, 0.90), lampx=0.40, spokes=10,
         paint=(0.015, 0.015, 0.02), metal=0.6, smooth=0.96, deck=1.13, trunk=1.12, chrome=True, rim=("multi", 14),
         win=dict(end=(0.02, -0.28), chrome=True)),
    # the gift for seven days in a row
    dict(id="tahoe", brand="Chevrolet", name="Tahoe", kind="suv", L=5.351, W=2.058, H=1.916, wb=3.072, fo=0.975, r=0.412, tire=0.265,
         model="tahoe", covers=[((0, 2.742, 1.306), (0.24, 0.02, 0.075))], plates=((-2.515, 0.565), (2.700, 1.070)), tailz=(0.98, 1.34),
         box=0.85, ws=0.345, rake=0.95, belt=1.27, nose=1.12, clear=0.34, grille="split", lamp=(0.90, 0.98), lampx=0.42, spokes=6,
         paint=(0.03, 0.03, 0.035), metal=0.5, smooth=0.9, chrome=True, rim=("alloy", 6),
         win=dict(end=(0.62, 0.42), chrome=True, div=-0.02)),
]


# ------------------------------------------------------------------ dimensions to a body plan
def plan(c):
    """Turns real dimensions into the station and pillar lists the body and glass builders use."""
    kind, hw, wb, r = c["kind"], c["W"] / 2, c["wb"], c["r"]
    yF, yR = -wb / 2, wb / 2
    yf, yr = yF - c["fo"], yR + (c["L"] - wb - c["fo"])
    roof = c["H"] - 0.055
    clear = c.get("clear", 0.19 if c["H"] > 1.42 else 0.18)
    belt, nose = c["belt"], c["nose"]
    cowl = belt + 0.035
    deck = c.get("deck", belt + 0.07)
    a = yF + c["ws"]                      # windscreen base
    a_top = a + c["rake"]
    b = yF + wb * (0.575 if kind != "hatch" else 0.56)
    if kind == "sedan":
        if c.get("fastback"):
            rg = yR + 0.56
            cols = [(a, 0.78, a_top, 0.60), (b, 0.865, b + 0.05, 0.65), (yR - 0.34, 0.855, yR - 0.48, 0.63), (rg, 0.73, rg - 0.95, 0.58)]
        else:
            rg = yR + 0.36
            cols = [(a, 0.78, a_top, 0.605), (b, 0.865, b + 0.04, 0.65), (yR - 0.34, 0.855, yR - 0.52, 0.64), (rg, 0.735, rg - 0.62, 0.585)]
    elif kind == "hatch":
        d = yr - 0.13
        cols = [(a, 0.78, a_top, 0.62), (b, 0.865, b, 0.66), (yR - 0.25, 0.865, yR - 0.31, 0.66), (d, 0.79, d - 0.34, 0.64)]
    else:
        d = yr - 0.22
        cols = [(a, 0.81, a_top, 0.66), (b, 0.88, b + 0.02, 0.70), (yR - 0.16, 0.88, yR - 0.20, 0.70), (d, 0.82, d - 0.19, 0.68)]
    if "gate" in c:  # a slanted tailgate: its glass at the belt and at the roof, metres behind the rear axle
        cols[-1] = (yR + c["gate"][0], cols[-1][1], yR + c["gate"][1], cols[-1][3])
    wide = c.get("roofw", 0.0) + 0.05 * c["box"]
    cols = [(round(by, 3), round(bw * hw, 3), round(ry, 3), round(min(bw, rw + wide) * hw, 3)) for by, bw, ry, rw in cols]

    if kind == "sedan":
        trunk = c.get("trunk", deck)
        rear = [(yR + 0.12, 0.985, 0.0, (belt + 0.06 + deck) / 2), (yr - 0.31, 0.95, 0.02, trunk), (yr - 0.07, 0.875, 0.08, trunk - 0.04),
                (yr, 0.78, 0.21, trunk - 0.13)]
    else:
        top = belt + 0.11
        rear = [(yR + 0.10, 0.985, 0.0, top), (yr - 0.22, 0.955, 0.01, top + 0.02), (yr - 0.05, 0.88, 0.09, top - 0.03),
                (yr, 0.80, 0.21, belt - 0.05)]
    if c.get("soft"):  # a 1990s nose, rounded all the way down
        front = [(yf, 0.80, 0.13, nose - 0.10), (yf + 0.06, 0.90, 0.04, nose - 0.035), (yf + 0.31, 0.96, 0.0, nose),
                 (yF - 0.07, 0.985, 0.0, nose + (cowl - nose) * 0.55), (a + 0.10, 0.995, 0.0, cowl)]
    else:  # a modern, upright face with room for lamps and grilles
        front = [(yf, 0.84, 0.12, nose - 0.06), (yf + 0.05, 0.93, 0.03, nose - 0.018), (yf + 0.30, 0.97, 0.0, nose + 0.01),
                 (yF - 0.07, 0.985, 0.0, nose + (cowl - nose) * 0.55), (a + 0.10, 0.995, 0.0, cowl)]
    if kind == "sedan":
        rear[-1] = (yr, 0.80, 0.20, rear[-1][3] + 0.04)
    drawn = c["id"] in F["PHOTO"]
    if drawn:  # raked: the bumper leads, the lamps and the bonnet edge lean back from it, round in plan view
        rise = nose - clear
        e = 0.03 if kind == "suv" else 0.0
        front[:3] = [(yf, 0.76 + e, 0.10, clear + 0.52 * rise), (yf + 0.07, 0.885 + e, 0.02, clear + 0.80 * rise),
                     (yf + 0.26, 0.955 + e / 2, 0.0, nose)]
        front[3] = (yF - 0.07, 0.985, 0.0, nose + (cowl - nose) * 0.68)
        top = rear[-2][3] + (0.04 if kind == "sedan" else 0.03)
        rise = top - clear
        lean = 0.17 if kind == "sedan" else 0.12
        rear[-3:] = [(yr - 0.40, 0.955, 0.0, top), (yr - lean, 0.905, 0.02, top - 0.030), (yr, 0.80, 0.11, clear + 0.55 * rise)]
    elif c["box"] > 0.6 or kind == "suv":  # square ends: blunt corners, upright nose
        front[0] = (yf, 0.85, 0.11, nose - 0.06)
        front[1] = (yf + 0.05, 0.94, 0.02, nose - 0.018)
        rear[-1] = (yr, 0.86, 0.16, rear[-1][3] + 0.04)
    middle = [((a + 0.10 + yR + 0.12) / 2 - 0.25, 1.0, 0.0, cowl + 0.01), ((a + 0.10 + yR + 0.12) / 2 + 0.35, 1.0, 0.0, cowl + 0.025)]
    stations = [(round(y, 3), round(w * hw, 3), round(clear + zb, 3), round(zt, 3)) for y, w, zb, zt in front + middle + rear]
    for p, q in zip(stations, stations[1:]):
        assert q[0] > p[0] + 0.02, (c["id"], stations)

    l0, l1 = c["lamp"]
    if c["id"] in F["PHOTO"]:  # the drawn lamps fill the upper part of the face
        l0, l1 = (round(clear + 0.03 + k * (nose - clear - 0.05), 3) for k in (0.66, 0.98))
    if kind == "sedan":
        t1 = deck - 0.14
    else:
        t1 = belt + 0.02
    tail = (round(t1 - 0.12, 3), round(t1, 3))
    track = round(hw - 0.06 - c["tire"] / 2 + 0.02, 3)
    spec = dict(stations=stations, axles=(round(yF, 3), round(yR, 3)), wheel=r, track=track, belt=belt, roof=round(roof, 3), cols=cols,
                lamp=(l0, l1), tail=tail, pillar=kind == "sedan", hw=hw, clear=clear, hood=round(yF - 0.08 + 0.0, 3),
                boot=round(cols[-1][0] + 0.10, 3), face_top=round(nose - 0.005, 3) if drawn else None, box=c["box"], grille=c["grille"], lampx=c["lampx"], kind=kind)
    return spec


def interior(c, spec):
    """Where the shared Karvon cabin goes in this body.

    tub: the dashboard, seats and door panels, stretched to the body (its dashboard meets the windscreen
    and its floor the sills). crew: the driver, the steering wheel and the eye of the cabin camera, scaled
    evenly so nobody looks squashed, sitting on the stretched seat and kept under the roof."""
    hw, belt, roof, clear = spec["hw"], spec["belt"], spec["roof"], spec["clear"]
    ws = spec["cols"][0][0]
    sx = min(1.10, (hw - 0.10) / KARVON["tub"])
    sz = min(1.45, max(0.80, (belt + 0.03 - (clear + 0.06)) / (0.955 - KARVON["floor"])))
    tz = clear + 0.06 - KARVON["floor"] * sz
    sy = min(1.10, max(0.88, c["wb"] / 2.76))
    ty = ws - KARVON["ws"] * sy
    seat = 0.55 * sz + tz
    s = min(1.05, max(0.90, (hw - 0.10) / KARVON["tub"] + 0.08))
    while True:
        cz = seat - 0.55 * s
        eye = KARVON["eye"] * s + cz
        if eye <= roof - 0.15 or s <= 0.86:
            break
        s -= 0.01
    if eye > roof - 0.15:  # a low roof: sink the seat a little rather than shrink the driver more
        cz -= eye - (roof - 0.15)
    cy = ws - KARVON["ws"] * s
    r = lambda v: round(v, 3)
    return dict(tub=dict(sx=r(sx), sy=r(sy), sz=r(sz), dy=r(ty), dz=r(tz)), crew=dict(s=r(s), dy=r(cy), dz=r(cz)))


# ------------------------------------------------------------------ body
def body(name, spec, col, player):
    levels = 2 if player else 1
    hw, k = spec["hw"], spec["hw"] / 0.925
    box = spec["box"]
    bm = bmesh.new()
    rings = []
    for y, w, zb, zt in spec["stations"]:
        h, sq = zt - zb, box
        half = [((0.84 + 0.08 * sq) * w, zb), ((0.97 + 0.02 * sq) * w, zb + (0.16 - 0.06 * sq) * h), (w, zb + 0.50 * h),
                ((0.985 + 0.01 * sq) * w, zb + (0.80 + 0.06 * sq) * h), ((0.90 + 0.05 * sq) * w, zt - 0.012),
                ((0.45 + 0.04 * sq) * w, zt + 0.025 - 0.012 * sq)]
        rings.append([(x, y, z) for x, z in half + [(-x, z) for x, z in reversed(half)]])
    rows = loft(bm, rings)
    V["crease_body"](bm, rows)
    face = spec.get("face") if player else None
    mats = ["CarPaint", "CarTrim", "CarHeadlight" if player else "NpcHeadlight", "CarTaillight" if player else "NpcTaillight",
            "CarWhite", "CarChrome"] + (["CarLampGlass"] if player else []) + (["CarPaint2"] if spec.get("paint2") else [])
    AMBER = len(mats)
    if player and spec["id"] in ("nexia2", "tahoe"):
        mats.append("CarAmber")
    LENS = len(mats)
    if player:
        mats.append("CarLens")
    PAINT, TRIM, HEAD, TAIL, WHITE, CHROME, LAMP, PAINT2 = range(8)
    base = obj("_body", bm, mats, col)
    sub = base.modifiers.new("Sub", "SUBSURF")
    sub.levels = sub.render_levels = levels
    cbm = bmesh.new()
    r = spec["wheel"]
    for y in spec["axles"]:
        for s in (-1, 1):
            add_cyl(cbm, (s * (spec["track"] + 0.07), y, r + 0.012), r + 0.055, 0.56, "X", 36 if player else 20, TRIM)
    cutter = obj("_cutter", cbm, mats, col)
    boo = base.modifiers.new("Arches", "BOOLEAN")
    boo.operation, boo.object, boo.solver = "DIFFERENCE", cutter, "EXACT"
    bpy.context.view_layer.update()
    bm = bmesh.new()
    bm.from_mesh(base.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh())
    bpy.data.objects.remove(base, do_unlink=True)
    bpy.data.objects.remove(cutter, do_unlink=True)
    bm.normal_update()

    if player:
        P["sculpt"](bm, spec, PAINT)
        P["arches"](bm, spec, PAINT)

    front_y, rear_y = spec["stations"][0][0], spec["stations"][-1][0]
    paint = lambda: [f for f in bm.faces if f.material_index == PAINT]
    front = lambda: [f for f in paint() if mid(f).y < front_y + 0.36]
    rear = lambda: [f for f in paint() if mid(f).y > rear_y - 0.33]
    l0, l1 = spec["lamp"]
    t0, t1 = spec["tail"]
    low = spec["stations"][1][2]
    grille = spec["grille"]
    gx = spec["lampx"] * hw            # inner edge of the headlamps
    ix = 0.65 * hw                     # lower intake half width
    tx = 0.50 * hw                     # inner edge of the tail lamps
    gz0 = {"tall": low + 0.10, "split": l0 - 0.05, "kidney": l0 - 0.10, "byd": low + 0.07}.get(grille, l0 - 0.125)
    gz1 = {"tall": spec["stations"][2][3] - 0.02, "kidney": l1 + 0.02, "wing": l1 - 0.01, "small": l1 - 0.03}.get(grille, l1)
    if grille == "tall":
        gx2 = 0.30 * hw
    elif grille == "kidney":
        gx2 = 0.21 * hw
    elif grille == "byd":
        gx2 = 0.55 * hw
    else:
        gx2 = gx
    if face:  # the lamps and grilles are drawn on later; only the black lower edge of the rear bumper is cut here
        cut(bm, (0, 0, low + 0.13), Z, rear())
    else:
        for z in sorted({low + 0.04, low + 0.14, gz0, l0, l1, gz1, l0 - 0.02, l0 + 0.03}):
            cut(bm, (0, 0, z), Z, front())
        for x in sorted({gx, ix, gx2, 0.035}):
            for s in (-1, 1):
                cut(bm, (s * x, 0, 0), X, front())
        for z in (low + 0.13, t0, t1):
            cut(bm, (0, 0, z), Z, rear())
        for s in (-1, 1):
            cut(bm, (s * tx, 0, 0), X, rear())
    if player:
        panel_gaps(bm, spec, PAINT, TRIM)
    if player and not face:
        cut(bm, (0, 0, l0 + 0.020), Z, front())
        for s in (-1, 1):
            cut(bm, (s * (tx + 0.10 * k), 0, 0), X, rear())
        cut(bm, (0, 0, (t0 + t1) / 2 - 0.01), Z, rear())
    nose_zone = front_y + (0.22 if grille == "tall" else 0.16)
    for f in ([] if face else front()):
        c = mid(f)
        ax = abs(c.x)
        if l0 < c.z < l1 and gx < ax < hw * 0.97:
            f.material_index = LAMP if player and c.z > l0 + 0.020 else HEAD
        elif c.y < nose_zone and gz0 < c.z < gz1:
            if grille == "kidney" and 0.035 < ax < gx2:
                f.material_index = CHROME if (c.z > gz1 - 0.025 or c.z < gz0 + 0.03 or ax > gx2 - 0.02) else TRIM
            elif grille == "tall" and ax < gx2:
                f.material_index = CHROME
            elif grille == "star" and ax < gx:
                f.material_index = CHROME if l0 - 0.02 < c.z < l0 + 0.03 else TRIM
            elif grille == "split" and ax < gx:
                f.material_index = CHROME if l0 - 0.02 < c.z < l0 + 0.03 else TRIM
            elif grille == "bars" and ax < gx:
                f.material_index = CHROME if int((c.z - gz0) / 0.03) % 2 else TRIM
            elif grille in ("wing", "small") and ax < gx:
                f.material_index = CHROME if grille == "wing" and c.z > gz1 - 0.03 else TRIM
            elif grille == "byd" and ax < gx2 and c.z < l0 - 0.02:
                f.material_index = TRIM
        elif low + 0.04 < c.z < low + 0.14 and ax < ix and c.y < front_y + 0.21:
            f.material_index = TRIM
    for f in rear():
        c = mid(f)
        if not face and t0 < c.z < t1 and abs(c.x) > tx and abs(c.x) < hw * 0.985:
            f.material_index = WHITE if player and abs(c.x) < tx + 0.10 * k and c.z < (t0 + t1) / 2 - 0.01 else TAIL
        elif c.z < low + 0.13 and not (face and spec["id"] in F["PHOTO"]):
            f.material_index = TRIM
    if spec["kind"] == "suv" and spec["id"] != "tahoe":
        cut(bm, (0, 0, spec["clear"] + 0.22), Z, paint())
        for f in paint():
            c = mid(f)
            if c.z < spec["clear"] + 0.22 and abs(f.normal.z) < 0.7:
                f.material_index = TRIM
    if player:
        decorate(bm, spec, PAINT, TRIM, WHITE, spec.get("decor", False))
        # open the deck under the glass, so the shared cabin shows through the windows
        cols = spec["cols"]
        y0, y1 = cols[0][0] + 0.07, min(cols[-1][0] - 0.24, spec["deck_end"])
        dx = hw - 0.16
        top = lambda: [f for f in bm.faces if f.normal.z > 0.5 and abs(mid(f).x) < hw - 0.06 and cols[0][0] - 0.1 < mid(f).y < cols[-1][0] + 0.1
                       and mid(f).z > spec["belt"] - 0.12]
        for x in (-dx, dx):
            cut(bm, (x, 0, 0), X, top())
        for y in (y0, y1):
            cut(bm, (0, y, 0), Y, top())
        bmesh.ops.delete(bm, geom=[f for f in top() if abs(mid(f).x) < dx and y0 < mid(f).y < y1], context="FACES")
        # what is left under the glass behind the seats is a dark parcel shelf, not painted metal
        if spec["id"] in F["PHOTO"] and spec["kind"] != "sedan":
            cut(bm, (0, cols[-1][0] - 0.12, 0), Y, top())
        for f in top():
            c = mid(f)
            if abs(c.x) < dx and c.y >= y1 and c.y < cols[-1][0] - (0.12 if spec["id"] in F["PHOTO"] and spec["kind"] != "sedan" else 0.0):
                f.material_index = TRIM

    if face:
        if spec.get("split"):  # two-tone: the upper body in the second colour, with a clean line between them
            cut(bm, (0, 0, spec["split"]), Z, paint())
        F["stamp_face"](bm, spec, dict(PAINT=PAINT, TRIM=TRIM, HEAD=HEAD, TAIL=TAIL, WHITE=WHITE, CHROME=CHROME, LAMP=LAMP,
                                       PAINT2=PAINT2 if spec.get("paint2") else PAINT, AMBER=AMBER, LENS=LENS), face)
        if spec["id"] != "leapmotor":
            P["exhaust"](bm, spec, dict(CHROME=CHROME, TRIM=TRIM), (-1, 1) if spec["hw"] > 0.92 else (1,))

    # trim: sills, door handles, mirrors, exhaust, number plates
    w = spec["stations"][5][1]
    belt = spec["belt"]
    cols = spec["cols"]
    doors = spec["doors"]
    sill = spec["axles"][1] - spec["axles"][0] - 2 * spec["wheel"] - 0.26
    for s in (-1, 1):
        if spec["id"] in F["PHOTO"]:
            add_box(bm, (s * (w - 0.105), 0, low + 0.005), (0.10, sill + 0.10, 0.07), TRIM, 0.012)
        else:
            add_box(bm, (s * (w - 0.065), 0, low - 0.01), (0.10, sill, 0.09), TRIM, 0.015)
        for y in (doors[1] - 0.14, doors[2] - 0.12):
            if spec.get("handles") == "paint":  # flush handles that lie in the door skin
                add_box(bm, (s * (w - 0.026), y, belt - 0.10), (0.012, 0.20, 0.022), PAINT, 0.004)
            else:
                add_box(bm, (s * (w - 0.008), y, belt - 0.10), (0.035, 0.18, 0.026), CHROME if player else TRIM, 0.008)
        my = cols[0][0] + 0.28
        if player:
            mirror(bm, s, w, my, belt + 0.115, TRIM if spec.get("mirror") == "trim" else PAINT, TRIM, CHROME)
        else:
            add_box(bm, (s * (w + 0.075), my, belt + 0.11), (0.21, 0.11, 0.135), PAINT, 0.035, segments=1)
            add_box(bm, (s * (w + 0.075), my + 0.057, belt + 0.11), (0.165, 0.006, 0.10), CHROME)
            add_box(bm, (s * (w - 0.05), my - 0.01, belt + 0.05), (0.12, 0.05, 0.04), TRIM)
        if spec["id"] not in F["PHOTO"]:
            add_cyl(bm, (s * 0.55 * k, rear_y - 0.16, low + 0.035), 0.036, 0.20, "Y", 12, CHROME if player else TRIM)
    plate_z = low + 0.14 if grille in ("tall", "byd", "kidney") else l0 - 0.19
    if face or "plate" in spec:  # cars with a drawn face carry the plate low, on the lower grille
        plate_z = low + spec.get("plate", 0.22) * (spec["stations"][1][3] - low)
    shot = F["PHOTO"].get(spec["id"]) if face else None
    if shot:  # plates where the photo has them, standing on the bumper or the boot lid
        shell = BVHTree.FromBMesh(bm)
        for (z0, z1, zp), sign_y, lo, hi in ((shot[0], -1, low, spec["face_top"]), (shot[1], 1, low, spec["rear_top"])):
            z = lo + (zp - z0) / (z1 - z0) * (hi - lo)
            hits = [shell.ray_cast(Vector((x, sign_y * 6, z + dz)), Vector((0, -sign_y, 0)))[0] for x in (0, 0.24) for dz in (-0.05, -0.035, -0.02, -0.005, 0.01, 0.025, 0.045)]
            y = sign_y * (max(sign_y * h.y for h in hits if h) + ((0.032 if spec["id"] in ("chazor", "malibu2", "onix") else 0.014) if sign_y < 0 else 0.002))
            add_box(bm, (0, y + sign_y * 0.004, z), (0.53, 0.016, 0.125), TRIM, 0.004)
            add_box(bm, (0, y + sign_y * 0.010, z), (0.51, 0.016, 0.108), WHITE, 0.004)
    else:
        add_box(bm, (0, front_y - 0.012, max(plate_z, low + 0.09)), (0.53, 0.024, 0.125), TRIM, 0.004)
        add_box(bm, (0, front_y - 0.020, max(plate_z, low + 0.09)), (0.51, 0.020, 0.108), WHITE, 0.004)
    if "rplate" not in spec and face and spec["kind"] != "sedan":
        spec["rplate"] = 0.42
    rplate = t0 - 0.10 if "rplate" not in spec else low + spec["rplate"] * (spec["rear_top"] - low)
    if not shot:
        add_box(bm, (0, rear_y + 0.006, rplate), (0.50, 0.025, 0.11), WHITE, 0.006)
    if player:
        details(bm, spec, HEAD, TAIL, CHROME, TRIM, PAINT, lamps=not face)
    if spec.get("split"):  # above the shoulder line, and the bonnet and boot lid, in the second colour
        bm.normal_update()
        nose = spec["stations"][2][3]
        for f in bm.faces:
            if f.material_index == PAINT and (mid(f).z > spec["split"] or (f.normal.z > 0.55 and mid(f).z > nose - 0.03)):
                f.material_index = PAINT2
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0004)
    return obj(name, bm, mats, col, 42, recalc=False)


def panel_gaps(bm, spec, PAINT, TRIM):
    """Dark seams around the bonnet, the boot lid and the bumpers."""
    g, hw = 0.0045, spec["hw"]
    rear_y, front_y = spec["stations"][-1][0], spec["stations"][0][0]
    bumper = spec["tail"][0] - 0.185

    def seam(axis, value, region):
        faces = lambda: [f for f in bm.faces if f.material_index == PAINT and region(mid(f), f.normal)]
        for e in (-g, g):
            point = Vector((value + e, 0, 0)) if axis == 0 else Vector((0, 0, value + e))
            cut(bm, point, X if axis == 0 else Z, faces())
        for f in faces():
            if abs(mid(f)[axis] - value) < g:
                f.material_index = TRIM

    bm.normal_update()
    boot, hood = spec["boot"], spec["hood"]
    drawn = spec["id"] in F["PHOTO"]
    if not drawn:
        seam(2, bumper, lambda c, n: c.y > rear_y - 0.55 and c.z < spec["tail"][0] + 0.05)
    if not drawn:
        seam(2, spec["lamp"][0] - 0.150, lambda c, n: c.y < front_y + 0.50 and c.z < spec["lamp"][0] and abs(c.x) > spec["lampx"] * hw)
    for s in (-1, 1):
        seam(0, s * 0.68 * hw, lambda c, n: c.y > boot and c.z > bumper and (n.z > (0.75 if drawn else 0.35) or (n.y > 0.35 and not drawn)))
        seam(0, s * 0.76 * hw, lambda c, n: hood < c.y < spec["cols"][0][0] + 0.07 and n.z > 0.5)


def decorate(bm, spec, PAINT, TRIM, WHITE, checker):
    """Door shut lines, bonnet and boot gaps, and the chequered taxi band."""
    bm.normal_update()
    hw = spec["hw"]
    d0, d1, d2 = spec["doors"]
    clear, belt = spec["clear"], spec["belt"]
    zc = clear + 0.66 * (belt - clear)
    side = lambda: [f for f in bm.faces if f.material_index == PAINT and abs(f.normal.x) > 0.6 and d0 + 0.03 < mid(f).y < d2 - 0.01]
    if checker:
        count = max(8, int((d2 - d0 - 0.04) / 0.14))
        step = (d2 - d0 - 0.04) / count
        y0 = d0 + 0.03
        z0, zm, z1 = zc - 0.07, zc, zc + 0.07
        for z in (z0, zm, z1):
            cut(bm, (0, 0, z), Z, side())
        for i in range(count + 1):
            cut(bm, (0, y0 + i * step, 0), Y, side())
        for f in side():
            c = mid(f)
            if z0 < c.z < z1 and y0 < c.y < y0 + count * step:
                f.material_index = TRIM if (int((c.y - y0) / step) + int(c.z > zm)) % 2 else WHITE
    gap = 0.0045
    doors = lambda: [f for f in bm.faces if f.material_index in (PAINT, WHITE, TRIM) and abs(f.normal.x) > 0.6
                     and mid(f).z > clear + 0.11 and d0 - 0.12 < mid(f).y < d2 + 0.05 and abs(mid(f).x) > hw - 0.18]
    for y in (d0, d1, d2):
        cut(bm, (0, y - gap, 0), Y, doors())
        cut(bm, (0, y + gap, 0), Y, doors())
        for f in doors():
            if abs(mid(f).y - y) < gap:
                f.material_index = TRIM
    top = lambda: [f for f in bm.faces if f.material_index == PAINT and f.normal.z > 0.6]
    ends = [spec["hood"]] + ([spec["boot"]] if spec["kind"] == "sedan" else [])
    for y in ends:
        cut(bm, (0, y - gap, 0), Y, top())
        cut(bm, (0, y + gap, 0), Y, top())
        for f in top():
            if abs(mid(f).y - y) < gap:
                f.material_index = TRIM


def details(bm, spec, HEAD, TAIL, CHROME, TRIM, PAINT, lamps=True):
    """Lamp lenses, fog lamps, the boot strip and the high brake light (only the last for cars with a drawn face)."""
    if not lamps:
        add_box(bm, (0, spec["cols"][-1][2] + 0.045, spec["roof"] - 0.012), (0.34, 0.03, 0.018), TAIL, 0.004)
        return
    tree = BVHTree.FromBMesh(bm)
    hw = spec["hw"]
    front_y, rear_y = spec["stations"][0][0], spec["stations"][-1][0]

    def disc(x, z, rings, sign):
        hit, normal, _, _ = tree.ray_cast(Vector((x, sign * 6, z)), Vector((0, -sign, 0)))
        if hit is None:
            return
        turn = normal.to_track_quat("Z", "Y").to_matrix().to_4x4()
        for radius, lift, m in rings:
            made = bmesh.ops.create_circle(bm, cap_ends=True, segments=20, radius=radius, matrix=Matrix.Translation(hit + normal * lift) @ turn)
            for f in {f for v in made["verts"] for f in v.link_faces}:
                f.material_index = m
                f.normal_update()
                if f.normal.dot(normal) < 0:
                    f.normal_flip()

    l0, l1 = spec["lamp"]
    z = (l0 + l1) / 2 + 0.012
    inner, outer = spec["lampx"] * hw, hw * 0.92
    size = min(0.05, (l1 - l0) * 0.42)
    for s in (-1, 1):
        if spec.get("round_lamps"):
            disc(s * (inner + outer) / 2, z, ((size * 1.5, 0.008, CHROME), (size * 1.2, 0.012, HEAD)), -1)
        else:
            for t in (0.30, 0.62):
                disc(s * (inner + (outer - inner) * t), z, ((size, 0.008, CHROME), (size * 0.77, 0.011, HEAD)), -1)
        disc(s * 0.56 * hw, spec["stations"][1][2] + 0.10, ((0.036, 0.008, CHROME), (0.028, 0.011, HEAD)), -1)
    t0 = spec["tail"][0]
    if spec["kind"] == "sedan":
        add_box(bm, (0, rear_y - 0.012, t0 + 0.012), (0.88 * hw, 0.03, 0.016), CHROME, 0.004)
    add_box(bm, (0, spec["cols"][-1][2] + 0.045, spec["roof"] - 0.012), (0.34, 0.03, 0.018), TAIL, 0.004)


def lamp_patch(bm, body, mats, box):
    """Copies the part of the lamps inside box ((x0, y0, z0), (x1, y1, z1)) a hair above the glass: that is what blinks."""
    names = [m.name.split("_", 1)[-1] for m in body.data.materials]
    lo, hi = Vector(box[0]), Vector(box[1])
    part = bmesh.new()
    made = {}
    for p in body.data.polygons:
        if names[p.material_index] not in mats or not all(a - 0.15 <= c <= b + 0.15 for a, c, b in zip(lo, p.center, hi)):
            continue
        corner = []
        for v in p.vertices:
            if v not in made:
                made[v] = part.verts.new(body.data.vertices[v].co)
            corner.append(made[v])
        try:
            part.faces.new(corner)
        except ValueError:
            pass
    for axis in range(3):
        for co, sign_ in ((lo, -1), (hi, 1)):
            no = Vector((0, 0, 0))
            no[axis] = sign_
            geom = list(part.verts) + list(part.edges) + list(part.faces)
            if geom:
                bmesh.ops.bisect_plane(part, geom=geom, dist=1e-5, plane_co=co, plane_no=no, clear_outer=True)
    part.normal_update()
    size = sum(f.calc_area() for f in part.faces)
    if size > 1e-5:
        end = Vector((0, 1 if lo.y > 0 else -1, 0))
        for v in part.verts:
            v.co += (v.normal if v.normal.dot(end) > -0.2 else -v.normal) * 0.0035 + end * 0.002
        fresh = {v: bm.verts.new(v.co) for v in part.verts}
        for f in part.faces:
            bm.faces.new([fresh[v] for v in (f.verts if f.normal.dot(end) > -0.2 else reversed(f.verts))])
    part.free()
    return size


def signals(col, spec):
    """The turn lamps sit where the real ones do: in the outer end of the head and tail lamps, and on the wing or mirror."""
    front_y, rear_y = spec["stations"][0][0], spec["stations"][-1][0]
    w, hw = spec["stations"][5][1], spec["hw"]
    body = bpy.data.objects[PREFIX[0] + "Body"]
    names = [m.name.split("_", 1)[-1] for m in body.data.materials]
    for name, s in (("Signal_L", 1), ("Signal_R", -1)):
        bm = bmesh.new()

        def box(x0, x1, y0, y1, z0, z1):
            return (min(s * x0, s * x1), y0, z0), (max(s * x0, s * x1), y1, z1)

        if spec["real"]:
            areas = [lamp_patch(bm, body, ("CarLens",), box(0.602, 0.95, -2.4, -1.5, 0.61, 0.735)),
                     lamp_patch(bm, body, ("CarLens", "CarLensRed"), box(0.590, 0.654, 1.9, 2.4, 0.692, 0.766)),
                     lamp_patch(bm, body, ("CarAmber",), box(0.70, 0.95, -1.0, -0.86, 0.70, 0.79))]
        else:
            areas = []
            for end, mats, (z0, z1) in ((-1, ("CarHeadlight",) if spec["id"] in ("phantom", "leapmotor", "tahoe") else ("CarLens",), spec["lamp"]),
                                        (1, ("CarTaillight", "CarWhite", "CarLampGlass"), spec["tail"])):
                z0, z1 = z0 - 0.02, z1 + 0.03
                y0, y1 = (front_y - 0.3, front_y + 0.9) if end < 0 else (rear_y - 0.9, rear_y + 0.3)
                seen = [(p.center.x * s, p.center.z, names[p.material_index]) for p in body.data.polygons
                        if names[p.material_index] in mats and p.center.x * s > 0.30 * hw and y0 < p.center.y < y1 and z0 < p.center.z < z1]
                amber = [q for q in seen if q[2] == "CarAmber"]
                if amber:
                    x0, x1 = min(q[0] for q in amber) - 0.03, max(q[0] for q in amber) + 0.03
                    areas.append(lamp_patch(bm, body, ("CarAmber",), box(x0, x1, y0, y1, z0, z1)))
                    continue
                if not seen:
                    areas.append(0)
                    continue
                x1, xi = max(q[0] for q in seen) + 0.06, min(q[0] for q in seen)
                cut = x1 - 0.06 - 0.34 * (x1 - 0.06 - xi)
                low, high = min(q[1] for q in seen if q[0] > cut), max(q[1] for q in seen if q[0] > cut)
                if end > 0 and high - low > 0.09:      # behind, only the lower half: the rest is the brake lamp
                    high = low + (high - low) * 0.5
                areas.append(lamp_patch(bm, body, mats, box(cut, x1, y0, y1, low - 0.03, high + (0.03 if end < 0 else 0.0))))
            if spec["model"]:
                areas.append(lamp_patch(bm, body, ("CarAmber",), box(0.5, 1.4, -2.9, 0.2, 0.7, 1.5)))
            else:
                add_box(bm, (s * (w + 0.18), spec["cols"][0][0] + 0.28, spec["belt"] + 0.11), (0.02, 0.07, 0.03), 0, 0.005)
        print("signal", PREFIX[0], name, [round(a * 1e4) for a in areas], "cm2")
        assert min(areas) > 2e-4, (PREFIX[0], areas)
        obj(name, bm, ["CarSignal"], col, recalc=False)


def sign(col, spec):
    V["build_sign"](col)
    y = spec["cols"][0][2] * 0.4 + spec["cols"][-1][2] * 0.6 if spec["kind"] != "sedan" else (spec["cols"][0][2] + spec["cols"][2][2]) / 2
    # it stands on the metal itself: the roofs are crowned, each in its own way
    cabin = bpy.data.objects[PREFIX[0] + ("Body" if spec["real"] or spec["model"] else "Cabin")]
    bpy.context.view_layer.update()
    down = [cabin.ray_cast(Vector((x, y + dy, 4)), Vector((0, 0, -1))) for x in (-0.2, 0, 0.2) for dy in (-0.08, 0, 0.08)]
    top = max(at.z for hit, at, *_ in down if hit)
    assert abs(top - spec["roof"]) < 0.12, (PREFIX[0], top, spec["roof"])
    for n in ("TaxiSign", "TaxiSignText"):
        bpy.data.objects[PREFIX[0] + n].location = (0, round(y, 3), top)
    return y


def rails(col, spec):
    bm = bmesh.new()
    roof = spec["roof"] + 0.03
    y0, y1 = spec["cols"][0][2] + 0.15, spec["cols"][-1][2] - 0.10
    x = spec["cols"][1][3] - 0.10
    for s in (-1, 1):
        add_box(bm, (s * x, (y0 + y1) / 2, roof + 0.045), (0.035, y1 - y0, 0.028), 1, 0.010)
        for y in (y0 + 0.1, (y0 + y1) / 2, y1 - 0.1):
            add_box(bm, (s * x, y, roof + 0.016), (0.04, 0.09, 0.04), 0, 0.008)
    obj("RoofRails", bm, ["CarTrim", "CarChrome"], col)


def mirror(bm, s, w, y, z, shell, trim, glass):
    """A rounded door mirror on a short foot."""
    at = Vector((s * (w + 0.035), y, z))
    made = bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=10, radius=1.0,
                                     matrix=Matrix.Translation(at) @ Matrix.Diagonal((0.125, 0.085, 0.078, 1.0)))["verts"]
    for v in made:
        if v.co.y > y + 0.022:  # flat towards the driver
            v.co.y = y + 0.022
        if s * (v.co.x - at.x) < 0:  # lower and slimmer towards the door
            v.co.z -= 0.10 * abs(v.co.x - at.x)
    for f in {f for v in made for f in v.link_faces}:
        f.material_index = shell
    face = bmesh.ops.create_circle(bm, cap_ends=True, segments=20, radius=1.0, matrix=Matrix.Translation(at + Vector((0, 0.0245, -0.002)))
                                   @ Matrix.Rotation(-math.pi / 2, 4, "X") @ Matrix.Diagonal((0.105, 0.058, 1.0, 1.0)))["verts"]
    for f in {f for v in face for f in v.link_faces}:
        f.material_index = glass
        f.normal_update()
        if f.normal.y < 0:
            f.normal_flip()
    add_box(bm, (s * (w - 0.075), y - 0.015, z - 0.050), (0.20, 0.055, 0.036), trim, 0.010)


def greenhouse(col, spec, c):
    """Roof, pillars and windows. The sides are one curved panel with the windows cut out of it, so the pillars, the
    door frames and the line of the glass are as wide and as slanted as on the real car; the screens close both ends.
    c["win"]: b (B pillar "black" or "paint"), end (rear end of the side glass at the belt and at the roof, metres behind
    the rear axle), kick (how far its lower edge climbs at the back), chrome (bright surround), div (an extra pillar there)."""
    win = c["win"]
    cols, zb, zr, yR = spec["cols"], spec["belt"], spec["roof"], spec["axles"][1]
    PAINT, GLASS, TRIM, CHROME = range(4)
    (a0, wa, a1, ra), (c0, wc, c1, rc) = cols[0], cols[-1]
    swell_b = cols[1][1] - (wa + wc) / 2
    swell_r = cols[1][3] - (ra + rc) / 2
    arch = 0.042
    lerp = lambda a, b, t: a + (b - a) * t
    top_z = lambda s: zr + arch * 4 * s * (1 - s)

    def skin(y, z):
        v = min(1.0, max(0.0, (z - zb) / (zr - zb)))
        ya, yc = lerp(a0, a1, v), lerp(c0, c1, v)
        u = min(1.0, max(0.0, (y - ya) / (yc - ya)))
        hump = 4 * u * (1 - u)
        x = lerp(lerp(wa, wc, u) + swell_b * hump, lerp(ra, rc, u) + swell_r * hump, v)
        return x + 0.030 * math.sin(math.pi * v) * min(1.0, 8 * u, 8 * (1 - u))

    # --- the side panel as a flat drawing (y, z)
    n = 26
    tops = [(lerp(a1, c1, i / n), top_z(i / n)) for i in range(n + 1)]
    base = [(lerp(a0, c0, i / 14), zb) for i in range(15)]
    front = [(lerp(a0, a1, i / 6), lerp(zb, zr, i / 6)) for i in range(1, 6)]
    back = [(lerp(c0, c1, i / 6), lerp(zb, zr, i / 6)) for i in range(1, 6)]
    outline = base + back + list(reversed(tops)) + list(reversed(front))

    lo = zb + 0.060
    hi = lambda y: top_z(min(1.0, max(0.0, (y - a1) / (c1 - a1)))) - 0.042
    run = (a1 - a0) / (zr - zb)
    inn = 0.055 * math.sqrt(1 + run * run)  # the A pillar, measured across
    ya = lambda z: a0 + inn + (z - zb) * run
    e0, e1 = yR + win["end"][0], yR + win["end"][1]
    e0, e1 = min(e0, lerp(c0, c1, 0.12) - 0.09), min(e1, lerp(c0, c1, 0.9) - 0.09)
    kick = win.get("kick", 0.02)
    s_top = ya(zr - 0.040) + 0.02
    opening = [(ya(lo) + 0.02, lo), (e0 - 0.30, lo + kick * 0.25), (e0 - 0.06, lo + kick)]
    opening += [(e0, lo + kick + 0.022), (lerp(e0, e1, 0.55), lerp(lo + kick, hi(e1), 0.60)), (e1, hi(e1) - 0.012)]
    opening += [(lerp(e1, s_top, i / 8), hi(lerp(e1, s_top, i / 8))) for i in range(1, 9)]
    opening = F["ccw"](F["chaikin"](opening, 2))
    ring = F["inset"](opening, -0.013)
    b_low, b_top = cols[1][0], cols[1][2]
    pillars = [(b_low + 0.02, b_top + 0.02, 0.085 if win.get("b") == "paint" else 0.075)]
    if "div" in win:
        pillars.append((yR + win["div"], yR + win["div"] - 0.05, 0.040))
    edge = lambda k, side, z: lerp(pillars[k][0], pillars[k][1], (z - zb) / (zr - zb)) + side * pillars[k][2] / 2
    panes = []
    marks = [None] + list(range(len(pillars))) + [None]
    for k0, k1 in zip(marks, marks[1:]):
        z0, z1 = zb - 1, zr + 1
        left = [(edge(k0, 1, z), z) for z in (z0, z1)] if k0 is not None else [(-9, z0), (-9, z1)]
        right = [(edge(k1, -1, z), z) for z in (z0, z1)] if k1 is not None else [(9, z0), (9, z1)]
        pane = F["clip"](opening, F["ccw"]([left[0], right[0], right[1], left[1]]))
        pane = [q for i, q in enumerate(pane) if (Vector(q) - Vector(pane[i - 1])).length > 1e-4]
        if len(pane) > 2 and F["area"](F["ccw"](pane)) > 0.004:
            panes.append(F["ccw"](pane))
    glass = [F["inset"](q, 0.013) for q in panes]
    seals = [F["inset"](q, -0.006) for q in panes]

    points, edges = [], []

    def closed(poly):
        first = len(points)
        points.extend(Vector(q) for q in poly)
        edges.extend((first + i, first + (i + 1) % len(poly)) for i in range(len(poly)))

    for poly in [outline, opening, ring] + glass + (seals if win.get("b") == "paint" else []):
        closed(poly)
    y = min(a0, a1)
    inside = lambda q, poly: sum((a[1] > q[1]) != (b[1] > q[1]) and q[0] < (b[0] - a[0]) * (q[1] - a[1]) / (b[1] - a[1]) + a[0]
                                 for a, b in zip(poly, poly[1:] + poly[:1])) % 2 == 1
    shrunk = F["inset"](F["ccw"](outline), 0.03)
    while y < c0:
        for k in range(1, 7):
            q = (y, lerp(zb, zr, k / 7))
            if inside(q, shrunk):
                points.append(Vector(q))
        y += 0.075
    verts, _, tris, *_ = delaunay_2d_cdt(points, edges, [], 0, 1e-5)

    bm = bmesh.new()
    for s in (-1, 1):
        made = [bm.verts.new((s * skin(v.x, v.y), v.x, v.y)) for v in verts]
        for t in tris:
            q = sum((verts[i] for i in t), Vector((0, 0))) / 3
            if not inside(q, outline):
                continue
            if any(inside(q, g) for g in glass):
                m = GLASS
            elif inside(q, opening):
                m = PAINT if win.get("b") == "paint" and not any(inside(q, g) for g in seals) else TRIM
            elif inside(q, ring):
                m = CHROME if win.get("chrome") else TRIM
            else:
                m = PAINT
            f = bm.faces.new([made[i] for i in (t if s > 0 else reversed(t))])
            f.material_index = m
            f.normal_update()
            if f.normal.x * s < 0:
                f.normal_flip()

    # --- the roof, springing from the tops of both sides
    nu = 12
    rows = []
    for i, (y, z) in enumerate(tops):
        t = i / n
        w = skin(y, zr)
        end = -0.07 * max(0.0, 1 - 4 * t) + 0.07 * max(0.0, 4 * t - 3)
        rows.append([bm.verts.new((w * (k / nu * 2 - 1), y + end * (1 - (k / nu * 2 - 1) ** 2), z + 0.035 * (1 - (k / nu * 2 - 1) ** 2)))
                     for k in range(nu + 1)])
    for p, q in zip(rows, rows[1:]):
        for k in range(nu):
            f = bm.faces.new((p[k], p[k + 1], q[k + 1], q[k]))
            f.material_index = PAINT
            f.normal_update()
            if f.normal.z < 0:
                f.normal_flip()
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0005)
    bm.normal_update()

    inner = bm.copy()
    bmesh.ops.delete(inner, geom=[f for f in inner.faces if f.material_index == GLASS], context="FACES")
    for v in inner.verts:
        v.co -= v.normal * 0.014
    bmesh.ops.reverse_faces(inner, faces=inner.faces)
    for f in inner.faces:
        f.material_index = 0
    obj("Lining", inner, ["CarLining"], col, 45, recalc=False)

    add_box(bm, (0, c1 - 0.10, zr + 0.052), (0.035, 0.14, 0.045), PAINT, 0.014)  # aerial
    if spec["kind"] != "sedan":  # a lip over the tailgate glass
        add_box(bm, (0, c1 + 0.085, zr + 0.018), (rc * 1.72, 0.20, 0.030), PAINT, 0.012, RX(-7))
    uv = bm.loops.layers.uv.verify()
    screen(bm, spec, True, uv, (PAINT, TRIM, GLASS))
    mats = ["CarPaint2" if c.get("paint2") else "CarPaint", "CarGlass", "CarTrim"] + (["CarChrome"] if win.get("chrome") else [])
    obj("Cabin", bm, mats, col, 45, recalc=False)
    wbm = bmesh.new()
    screen(wbm, spec, False, wbm.loops.layers.uv.verify(), (1, 1, 0))
    obj("Windshield", wbm, ["Windshield", "CarTrim"], col, 60, recalc=False, keep_uv=(0, 1))


def screen(bm, spec, rear, uv, mats):
    """Curved wind- or rear screen: body-coloured edge (rear), printed black border, glass. UV runs 0..1 across and up."""
    by, bw, ry, rw = spec["cols"][-1 if rear else 0]
    s = 1 if rear else -1
    zb, zr = spec["belt"], spec["roof"]
    rim_, frit = (0.045, 0.028) if rear else (0.0, 0.034)
    a, b = rim_ / bw, (rim_ + frit) / bw
    side = [0.0, a, b] if rear else [0.0, b]
    us = [-1 + t for t in side] + [(-1 + b) + (2 - 2 * b) * i / 14 for i in range(1, 14)] + [1 - t for t in reversed(side)]
    length = math.hypot(by - ry, zr - zb)
    p, q = 0.030 / length, 0.060 / length
    vs = ([0.0] if rear else [0.0]) + [(0.22 if rear else 0.09)] + [lerp_ for lerp_ in ((0.22 if rear else 0.09) + (1 - q - (0.22 if rear else 0.09)) * i / 10 for i in range(1, 10))] + [1 - q, 1 - p, 1.0]

    def point(u, v):
        bow = 1 - u * u
        base = Vector((bw * u, by + s * 0.10 * bow, zb + (0.015 * bow if rear else 0)))
        top = Vector((rw * u, ry + s * 0.07 * bow, zr + 0.035 * bow))
        return base.lerp(top, v) + Vector((0, s * 0.35, 0.65)) * (0.05 * math.sin(math.pi * v) * math.sqrt(bow))

    grid = [[bm.verts.new(point(u, v)) for v in vs] for u in us]
    where = {grid[i][j]: (us[i], vs[j]) for i in range(len(us)) for j in range(len(vs))}
    for i in range(len(us) - 1):
        for j in range(len(vs) - 1):
            quad = (grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1])
            f = bm.faces.new(tuple(reversed(quad)) if rear else quad)
            across, up = abs(us[i] + us[i + 1]) / 2, (vs[j] + vs[j + 1]) / 2
            f.material_index = mats[0] if (rear and across > 1 - a) or up > 1 - p else mats[1] if across > 1 - b or up > 1 - q or j == 0 else mats[2]
            f.normal_update()
            for loop in f.loops:
                u, v = where[loop.vert]
                loop[uv].uv = ((u + 1) / 2 if rear else (1 - u) / 2, v)


RIM_SHARE = 0.71  # of the wheel radius


def rim(bm, r, w, style, n):
    """The face of a wheel (the tyre, barrel and hub come from wheel_mesh). Axle along x, outer face at +w/2."""
    RIM, TRIM = 1, 2
    hw, rr = w / 2, r * RIM_SHARE
    spoke = lambda angle, width, depth=0.022, reach=0.92, x=hw - 0.018, mat=RIM, tilt=0.0: add_box(
        bm, Matrix.Rotation(angle, 4, "X") @ Vector((x, 0, rr * (0.12 + reach / 2))), (depth, width, rr * reach), mat, 0.004,
        Matrix.Rotation(angle, 4, "X") @ Matrix.Rotation(tilt, 4, "Z"))
    if style == "alloy":  # n forked spokes, polished on a dark barrel, as on every car of the photos
        add_cyl(bm, (hw - 0.050, 0, 0), rr * 0.99, 0.02, "X", 40, TRIM)
        add_cyl(bm, (hw - 0.016, 0, 0), rr * 0.17, 0.034, "X", 16, RIM)

        def arm(a0, r0, w0, a1, r1, w1):
            at = lambda ang, rad, off, x: bm.verts.new((x, rad * math.sin(ang) + off * math.cos(ang), rad * math.cos(ang) - off * math.sin(ang)))
            face, back = hw - 0.004, hw - 0.040
            near = [at(a0, r0, o, x) for o, x in ((-w0, back), (-w0 * 0.7, face), (w0 * 0.7, face), (w0, back))]
            far = [at(a1, r1, o, x - 0.004) for o, x in ((-w1, back), (-w1 * 0.7, face), (w1 * 0.7, face), (w1, back))]
            for k in range(3):
                f = bm.faces.new((near[k], near[k + 1], far[k + 1], far[k]))
                f.material_index = RIM
                f.normal_update()
                if f.normal.dot(f.calc_center_median() - Vector((hw - 0.045, *(Vector((0, (r0 + r1) / 2 * math.sin((a0 + a1) / 2), (r0 + r1) / 2 * math.cos((a0 + a1) / 2))).yz)))) < 0:
                    f.normal_flip()

        for k in range(n):
            a = 2 * math.pi * k / n
            fork = math.pi / n * 0.42
            arm(a, rr * 0.10, rr * 0.075, a, rr * 0.46, rr * 0.062)
            for o in (-1, 1):
                arm(a + o * 0.035, rr * 0.40, rr * 0.040, a + o * fork, rr * 0.98, rr * 0.036)
    elif style == "spokes":
        for k in range(n):
            spoke(2 * math.pi * k / n, rr * 0.20)
    elif style == "double":
        for k in range(n):
            for o in (-1, 1):
                spoke(2 * math.pi * k / n + o * 0.13, rr * 0.11)
    elif style == "multi":
        for k in range(n):
            spoke(2 * math.pi * k / n, rr * 0.075, 0.018)
        add_cyl(bm, (hw - 0.012, 0, 0), rr * 0.36, 0.02, "X", 20, RIM)
    elif style == "turbine":
        for k in range(n):
            spoke(2 * math.pi * k / n, rr * 0.16, 0.02, tilt=0.35)
    elif style in ("disc", "hubcap", "aero"):
        # a closed face: a polished disc (rolls along with a ring of holes), a plastic hubcap with slots, an aero cover
        add_cyl(bm, (hw - 0.03, 0, 0), rr * 0.98, 0.03, "X", 40, RIM)
        holes = {"disc": (n, 0.62, 0.13), "hubcap": (n, 0.70, 0.10), "aero": (n, 0.58, 0.17)}[style]
        for k in range(holes[0]):
            a = 2 * math.pi * (k + 0.5) / holes[0]
            c = Matrix.Rotation(a, 4, "X") @ Vector((hw - 0.006, 0, rr * holes[1]))
            if style == "hubcap":
                add_box(bm, c, (0.012, rr * 0.08, rr * 0.30), TRIM, 0, Matrix.Rotation(a, 4, "X"))
            else:
                add_cyl(bm, c, rr * holes[2], 0.012, "X", 12, TRIM)
        if style == "aero":
            for k in range(n):
                spoke(2 * math.pi * k / n, rr * 0.10, 0.012, 0.80, hw - 0.004, RIM)


def wheels(col, spec, c):
    style, n = c.get("rim", ("spokes", c["spokes"]))
    r, (fy, ry), track = spec["wheel"], spec["axles"], spec["track"]
    for name, s, y in (("Wheel_FL", 1, fy), ("Wheel_FR", -1, fy), ("Wheel_RL", 1, ry), ("Wheel_RR", -1, ry)):
        bm = bmesh.new()
        V["wheel_mesh"](bm, r, c["tire"], 40, 0, RIM_SHARE)
        rim(bm, r, c["tire"], style, n)
        if s < 0:
            bm.transform(RZ(180))
        obj(name, bm, ["CarTire", "CarRim", "CarTrim"], col).location = (s * track, y, r)


# ------------------------------------------------------------------ one car
def build(c, scene, player=True):
    col = H["get_collection"](("Real_" if player else "Npc_") + c["id"], scene)
    PREFIX[0] = c["id"] + "_" if player else "Npc_" + c["id"] + "_"
    spec = plan(c)
    spec["id"], spec["real"] = c["id"], bool(player and c.get("real"))
    fit = interior(c, spec)
    a, yR = spec["cols"][0][0], spec["axles"][1]
    spec["doors"] = (a + 0.17, spec["cols"][1][0], min(spec["cols"][2][0] - 0.10, yR - spec["wheel"] - 0.08))
    spec["deck_end"] = KARVON["shelf"] * fit["tub"]["sy"] + fit["tub"]["dy"] + 0.02
    spec["decor"] = c.get("decor", False)
    spec["face"] = F["FACES"].get(c["id"])
    spec["rear_top"] = F["rear_top"](spec)
    for key in ("paint2", "handles", "plate", "rplate", "mirror"):
        if key in c:
            spec[key] = c[key]
    if c.get("paint2") and c.get("split"):
        spec["split"] = c["split"]
    if "tailz" in c:
        spec["tail"] = c["tailz"]
    spec["model"] = bool(c.get("model"))
    real = player and (c.get("real") or c.get("model"))
    if player and c.get("model"):
        M["build"](col, spec, c)
    elif real:
        R["build"](col, spec)
    else:
        body("Body", spec, col, player)
    if player:
        if not real:
            greenhouse(col, spec, c)
        sign_y = sign(col, spec)
        signals(col, spec)
        wheels(col, spec, c)
        if c.get("rails"):
            rails(col, spec)
    else:
        V["build_cabin"](spec, col, ("Cabin",), False)
        sign_y = 0
    PREFIX[0] = ""
    print(c["id"], "tris", H["triangles"](col))
    return col, spec, fit, sign_y


def export(col, path):
    bpy.ops.export_scene.fbx(
        filepath=path, collection=col.name, object_types={"MESH"}, apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        mesh_smooth_type="EDGE", use_triangles=True, bake_anim=False, path_mode="STRIP")
    print(os.path.basename(path), os.path.getsize(path) // 1024, "KB")


def preview(scene, made, path):
    """Each car alone from the front three-quarter and from behind, in its own paint, put together in one sheet."""
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.show_shadows = True
    scene.display.shading.show_cavity = True
    scene.render.resolution_x, scene.render.resolution_y = 640, 420
    scene.render.film_transparent = False
    cam = bpy.data.objects.get("RealCam") or bpy.data.objects.new("RealCam", bpy.data.cameras.new("RealCam"))
    if cam.name not in scene.collection.objects:
        scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.type = "PERSP"
    cam.data.lens = 50
    paint = bpy.data.materials[H["PREFIX"] + "CarPaint"]
    paint2 = H["material"]("CarPaint2")
    keep = tuple(paint.diffuse_color)
    everything = [o for o in scene.objects if o.type == "MESH"]
    hidden = {o.name: o.hide_render for o in everything}
    shots = []
    for col, c in made:
        for o in everything:
            o.hide_render = o.name not in col.objects
        paint.diffuse_color = (*c["paint"], 1.0)
        paint2.diffuse_color = (*c.get("paint2", c["paint"]), 1.0)
        for name, view in (("front", (-0.62, -1.0, 0.36)), ("rear", (0.70, 1.0, 0.40))):
            d = Vector(view).normalized()
            target = Vector((0, 0, c["H"] * 0.45))
            cam.location = target + d * (c["L"] * 1.55 + 2.2)
            cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
            out = path + "_%s_%s.png" % (c["id"], name)
            scene.render.filepath = out
            bpy.ops.render.render(write_still=True)
            shots.append(out)
    for o in everything:
        o.hide_render = hidden[o.name]
    paint.diffuse_color = keep
    print("previews", len(shots))


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if argv[:1] == ["--read"]:
        return M["read"](*argv[1:3])
    only = [a for a in argv if not a.startswith("-")]
    look = "--look" in argv
    scene = H["get_scene"]("TaxiEmpire_RealCars")
    os.makedirs(PREVIEW, exist_ok=True)
    with bpy.context.temp_override(scene=scene, view_layer=scene.view_layers[0]):
        table, made = [], []
        for c in CARS:
            if only and c["id"] not in only:
                continue
            col, spec, fit, sign_y = build(c, scene)
            made.append((col, c))
            if not look:
                export(col, os.path.join(ART, "Real_" + c["id"] + ".fbx"))
            plate = T["plates"](col, c["id"] + "_")
            if c["id"] in T["IDS"]:
                light = T["build"](col, spec, c)
                if not look:
                    export(light, os.path.join(ART, "Traffic_" + c["id"] + ".fbx"))
            cols = spec["cols"]
            # Unity: x = -blender x, y = blender z, z = -blender y
            glass_base = Vector((0, -cols[0][0], spec["belt"]))
            glass_top = Vector((0, -cols[0][2], spec["roof"]))
            table.append({
                "id": c["id"], "brand": c["brand"], "name": c["name"], "kind": c["kind"], "prefix": c["id"] + "_",
                "model": "Assets/Art/Cars/Real_" + c["id"] + ".fbx",
                "front": spec["stations"][0][0], "rear": spec["stations"][-1][0], "wheel": spec["wheel"], "track": spec["track"],
                "axles": list(spec["axles"]), "lamp": spec["lamp"][0], "halfWidth": spec["hw"], "height": c["H"],
                "belt": spec["belt"], "roof": spec["roof"], "clear": spec["clear"],
                "glassBase": [0, round(glass_base.z, 3), round(glass_base.y, 3)], "glassTop": [0, round(glass_top.z, 3), round(glass_top.y, 3)],
                "glassHalfWidth": round(cols[0][1], 3), "glassRear": round(-cols[-1][0], 3), "interior": fit, "signZ": round(-sign_y, 3),
                "paint": list(c["paint"]), "paint2": list(c.get("paint2", ())), "metallic": c["metal"], "smoothness": c["smooth"],
                "checker": c.get("decor", False), "traffic": c["id"] in T["IDS"], "plateFront": plate[0], "plateRear": plate[1],
            })
        if "--save" in argv:
            bpy.ops.wm.save_mainfile()
            return
        if look or not only:
            preview(scene, made, os.path.join(PREVIEW, "car"))
        if not look:
            # several copies of Blender may each build one car: then every one writes a table of its own
            path = os.environ.get("TAXI_CARS_TABLE") or os.path.join(ART, "real_cars.json")
            old = {}
            if only and os.path.exists(path):
                old = {c["id"]: c for c in json.load(open(path, encoding="utf-8"))["cars"]}
            for row in table:
                old[row["id"]] = row
            order = [c["id"] for c in CARS if c["id"] in old]
            with open(path, "w", encoding="utf-8") as f:
                json.dump({"cars": [old[i] for i in order]}, f, indent=1)
    if not look:
        bpy.ops.wm.save_mainfile()


main()
