"""Cars for the dealership: five original taxis from comfort to luxury class, built on the Karvon S1 platform.

They share its cabin, dashboard and seats (Unity keeps one interior for all), so every body keeps the
Karvon's glasshouse base, belt line and deck opening, and changes the nose, tail, wheels, paint and trim.
Run headless:  blender -b TaxiEmpire.blend --python build_shop_cars.py
"""
import json
import math
import os

import bmesh
import bpy

ROOT = r"C:\Users\admin\Desktop\Taxi Empire"
ART = os.path.join(ROOT, "TaxiEmpire3D", "Assets", "Art", "Cars")

V = {"__name__": "shop"}
_p = os.path.join(ROOT, "Blender", "build_vehicles.py")
exec(compile(open(_p, encoding="utf-8").read(), _p, "exec"), V)
H, SEDAN = V["H"], V["SEDAN"]
_new_object = H["new_object"]
PREFIX = [""]
# every object of a shop car gets its own prefix, so building one never replaces the Karvon's parts
V["new_object"] = lambda name, *a, **k: _new_object(PREFIX[0] + name, *a, **k)


def derive(front=0.0, rear=0.0, wheel=0.33, nose=0.0, tail=0.0, track=0.79, wagon=False, **extra):
    """A Karvon body with a longer or shorter nose and tail; the part between the pillars never moves."""
    stations = []
    for y, w, zb, zt in SEDAN["stations"]:
        if y < -0.9:
            far = y < -1.6
            y, zt = y - front * (1.0 if far else 0.5), zt + nose * (1.0 if far else 0.4)
            zb = zb + (0.0 if far else 0.0)
        elif y > 1.5:
            far = y > 2.1
            y, zt = y + rear * (1.0 if far else 0.55), zt + tail * (1.0 if far else 0.5)
            if wagon:
                zt = max(zt, 0.95 if far else 0.97)
        stations.append((round(y, 3), w, zb, round(zt, 3)))
    spec = dict(SEDAN, stations=stations, wheel=wheel, track=track, pillar=not wagon,
                axles=(round(-1.38 - front * 0.55, 3), round(1.38 + rear * 0.55, 3)),
                hood=round(-2.02 - front, 3), boot=round(1.80 + rear * 0.55, 3))
    if wagon:
        cols = list(SEDAN["cols"])
        cols[-1] = (2.02 + rear * 0.6, 0.74, 1.86 + rear * 0.5, 0.58)
        spec["cols"] = cols
        spec["boot"] = round(2.12 + rear * 0.6, 3)
    spec.update(extra)
    return spec


CARS = [
    dict(id="bahor_c4", prefix="BahorC4_", name="Bahor C4", spec=derive(0.05, 0.04, 0.335), decor=True, spokes=7, width=0.215,
         paint=(0.90, 0.91, 0.92), metal=0.0, smooth=0.9),
    dict(id="lochin_b6", prefix="LochinB6_", name="Lochin B6", spec=derive(0.14, 0.12, 0.345, grille="chrome"), decor=False,
         spokes=12, width=0.225, paint=(0.56, 0.58, 0.61), metal=0.75, smooth=0.86),
    dict(id="qoya_x5", prefix="QoyaX5_", name="Qoya X5", spec=derive(0.06, 0.06, 0.37, track=0.80, wagon=True, cladding=0.44),
         decor=False, spokes=6, width=0.245, paint=(0.20, 0.27, 0.25), metal=0.5, smooth=0.82, rails=True),
    dict(id="tulpor_p7", prefix="TulporP7_", name="Tulpor P7", spec=derive(0.12, 0.06, 0.35, nose=-0.03, tail=0.02), decor=False,
         spokes=5, width=0.235, paint=(0.05, 0.13, 0.38), metal=0.7, smooth=0.9),
    dict(id="shohona_l9", prefix="ShohonaL9_", name="Shohona L9", spec=derive(0.24, 0.24, 0.355, grille="chrome"), decor=False,
         spokes=14, width=0.235, paint=(0.025, 0.027, 0.032), metal=0.6, smooth=0.93),
]


def rails(col, spec):
    bm = bmesh.new()
    add_box = H["add_box"]
    roof = spec["roof"] + 0.03
    for s in (-1, 1):
        add_box(bm, (s * 0.50, 0.45, roof + 0.045), (0.035, 2.25, 0.028), 1, 0.010)
        for y in (-0.55, 0.45, 1.45):
            add_box(bm, (s * 0.50, y, roof + 0.016), (0.04, 0.09, 0.04), 0, 0.008)
    V["new_object"]("RoofRails", bm, ["CarTrim", "CarChrome"], col)


def build(car, scene):
    col = H["get_collection"]("Shop_" + car["id"], scene)
    PREFIX[0] = car["prefix"]
    spec = car["spec"]
    V["build_body"]("Body", spec, col, True, car["decor"])
    V["build_cabin"](spec, col, ("Cabin",), True)
    # the shared interior and windscreen come from the Karvon; drop the copies build_cabin made
    for leftover in ("Windshield",):
        o = bpy.data.objects.get(PREFIX[0] + leftover)
        if o:
            bpy.data.objects.remove(o, do_unlink=True)
    V["build_sign"](col)
    V["build_signals"](col, spec)
    V["build_wheels"](col, spec, car["spokes"], car["width"])
    if car.get("rails"):
        rails(col, spec)
    PREFIX[0] = ""
    tris = H["triangles"](col)
    print(car["id"], "tris", tris, "objects", sorted(o.name for o in col.objects))
    return col


def export(scene, col, path):
    # background Blender has no window to select in, so the exporter reads the collection itself
    bpy.ops.export_scene.fbx(
        filepath=path, collection=col.name, object_types={"MESH"}, apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        mesh_smooth_type="EDGE", use_triangles=True, bake_anim=False, path_mode="STRIP")
    print(os.path.basename(path), os.path.getsize(path) // 1024, "KB")


def main():
    scene = H["get_scene"]("TaxiEmpire_Shop")
    with bpy.context.temp_override(scene=scene, view_layer=scene.view_layers[0]):
        run(scene)
    bpy.ops.wm.save_mainfile()
    print("saved", bpy.data.filepath)


def run(scene):
    table = []
    for k, car in enumerate(CARS):
        col = build(car, scene)
        # side by side for a look in Blender
        for o in col.objects:
            o.location.x += (k - 2) * 2.6
        bpy.context.view_layer.update()
        path = os.path.join(ART, "Shop_" + car["id"] + ".fbx")
        for o in col.objects:
            o.location.x -= (k - 2) * 2.6
        export(scene, col, path)
        for o in col.objects:
            o.location.x += (k - 2) * 2.6
        s = car["spec"]
        table.append({
            "id": car["id"], "name": car["name"], "prefix": car["prefix"], "model": "Assets/Art/Cars/Shop_" + car["id"] + ".fbx",
            "front": s["stations"][0][0], "rear": s["stations"][-1][0], "wheel": s["wheel"], "track": s["track"],
            "axles": list(s["axles"]), "lamp": s["lamp"][0], "paint": list(car["paint"]), "metallic": car["metal"],
            "smoothness": car["smooth"], "checker": car["decor"],
        })
    with open(os.path.join(ART, "shop_cars.json"), "w", encoding="utf-8") as f:
        json.dump({"cars": table}, f, indent=1)


main()
