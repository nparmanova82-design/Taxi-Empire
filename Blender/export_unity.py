"""Exports the car, the city kit and the shared material palette into the Unity project."""
import json
import os

import bpy

ROOT = r"C:\Users\admin\Desktop\Taxi Empire"
ART = os.path.join(ROOT, "TaxiEmpire3D", "Assets", "Art")
PREFIX = "KS1_"


def srgb(c):
    return round(12.92 * c if c <= 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055, 4)


def export(scene_name, collection, path):
    scene = bpy.data.scenes[scene_name]
    window = bpy.context.window or bpy.context.window_manager.windows[0]
    window.scene = scene
    layer = scene.view_layers[0]
    names = {o.name for o in bpy.data.collections[collection].objects}
    for o in scene.objects:
        o.select_set(o.name in names, view_layer=layer)
    layer.objects.active = scene.objects[sorted(names)[0]]
    area = next(a for a in window.screen.areas if a.type == "VIEW_3D")
    region = next(r for r in area.regions if r.type == "WINDOW")
    with bpy.context.temp_override(window=window, area=area, region=region, scene=scene, view_layer=layer):
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, object_types={"MESH"}, apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
            mesh_smooth_type="EDGE", use_triangles=True, bake_anim=False, path_mode="STRIP")
    print(os.path.basename(path), os.path.getsize(path) // 1024, "KB,", len(names), "objects")


def export_palette(path):
    """Writes the palette itself (not the preview nodes), so Unity gets texture names, tiling and night glow."""
    helpers = {"__name__": "helpers"}
    p = os.path.join(ROOT, "Blender", "helpers.py")
    exec(compile(open(p, encoding="utf-8").read(), p, "exec"), helpers)
    table = dict(helpers["MATERIALS"])
    for lens in ("Red", "Green"):
        table["Walk" + lens] = dict(table["Light" + lens])
    rows = []
    for name, d in table.items():
        rows.append({
            "name": name, "source": PREFIX + name,
            "r": srgb(d["color"][0]), "g": srgb(d["color"][1]), "b": srgb(d["color"][2]), "alpha": d["alpha"],
            "metallic": d["metallic"], "smoothness": round(1 - d["rough"], 3), "emission": d["emission"],
            "tex": d["tex"] or "", "tile": d["tile"], "bump": d["bump"], "cutout": d["cutout"], "glow": d["glow"],
        })
    with open(path, "w", encoding="utf-8") as f:
        json.dump({"materials": rows}, f, indent=1)
    print("palette:", len(rows), "materials")


def main():
    os.makedirs(os.path.join(ART, "People"), exist_ok=True)
    export("TaxiEmpire_Car", "KarvonS1", os.path.join(ART, "Cars", "KarvonS1.fbx"))
    export("TaxiEmpire_Traffic", "TrafficCars", os.path.join(ART, "Cars", "Traffic.fbx"))
    export("TaxiEmpire_People", "People", os.path.join(ART, "People", "People.fbx"))
    export("TaxiEmpire_CityKit", "CityKit", os.path.join(ART, "Environment", "CityKit.fbx"))
    export_palette(os.path.join(ART, "palette.json"))
    window = bpy.context.window or bpy.context.window_manager.windows[0]
    window.scene = bpy.data.scenes["TaxiEmpire_Street"]
    bpy.ops.wm.save_mainfile()


main()
