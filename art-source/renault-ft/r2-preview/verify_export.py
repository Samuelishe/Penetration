from argparse import ArgumentParser
from array import array
from hashlib import sha256
import json
from math import radians
from pathlib import Path
import sys

import bpy


def fingerprint(parts):
    signature = sha256()
    for part in sorted(parts, key=lambda obj: obj.name):
        parent = part.parent.name if part.parent else None
        matrix = [round(value, 6) for row in part.matrix_local for value in row]
        data = {"name": part.name, "parent": parent, "matrix": matrix}
        if part.type == "MESH":
            data["vertices"] = [[round(value, 6) for value in vertex.co] for vertex in part.data.vertices]
            data["faces"] = [[list(poly.vertices), poly.material_index, poly.use_smooth] for poly in part.data.polygons]
            data["materials"] = [slot.name for slot in part.material_slots]
        signature.update(json.dumps(data, sort_keys=True).encode())
    return signature.hexdigest()


def inspect():
    objects = bpy.context.scene.objects
    root = objects["Renault_FT_Char_Canon_Girod"]
    parts = root.children_recursive
    mesh_parts = [obj for obj in parts if obj.type == "MESH"]
    assert len([obj for obj in mesh_parts if obj.name.startswith("Track_")]) == 64
    assert len([obj for obj in mesh_parts if obj.name.startswith("RoadWheel_")]) == 18
    assert all(obj.scale.x > 0 and obj.scale.y > 0 and obj.scale.z > 0 for obj in parts)
    for track in (obj for obj in mesh_parts if obj.name.startswith("Track_")):
        assert len(track.data.materials) == 3
        assert {poly.material_index for poly in track.data.polygons} == {0, 1, 2}

    bpy.context.view_layer.update()
    points = [part.matrix_world @ point.co for part in mesh_parts for point in part.data.vertices]
    low = [min(point[i] for point in points) for i in range(3)]
    high = [max(point[i] for point in points) for i in range(3)]
    size = [high[i] - low[i] for i in range(3)]
    assert abs(low[2]) < 0.003, low
    assert abs(size[0] - 1.74) < 0.005 and abs(size[1] - 5.0) < 0.08 and abs(size[2] - 2.14) < 0.035, size

    hull = objects["Hull"]
    turret = objects["Turret_Yaw"]
    gun = objects["Gun_Pitch_SA18"]
    muzzle = objects["Muzzle"]
    assert turret.parent == hull and gun.parent == turret and muzzle.parent == gun
    assert objects["Driver_Hatch_L"].parent == hull and objects["Turret_Rear_Hatch_L"].parent == turret
    yaw_axis = turret.matrix_world.to_quaternion() @ turret.rotation_euler.to_matrix().inverted().col[2]
    assert abs(yaw_axis.z) > 0.99, yaw_axis
    gun_axis = gun.matrix_world.to_quaternion() @ gun.rotation_euler.to_matrix().inverted().col[0]
    assert abs(gun_axis.x) > 0.99, gun_axis
    assert muzzle.matrix_world.translation.y > gun.matrix_world.translation.y
    digest = fingerprint(parts)
    original_location = muzzle.matrix_world.translation.copy()
    original_hull = hull.matrix_world.copy()
    gun.rotation_euler.x += radians(15)
    turret.rotation_euler.z += radians(20)
    bpy.context.view_layer.update()
    assert (muzzle.matrix_world.translation - original_location).length > 0.08
    assert hull.matrix_world == original_hull
    return {"size_xyz_m": size, "part_meshes": len(mesh_parts), "root": root.name, "geometry_sha256": digest}


def inspect_fbx(directory):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(directory / "renault-ft-preview.fbx"), use_custom_props=True)
    assert not any(obj.type in ("CAMERA", "LIGHT") for obj in bpy.context.scene.objects)
    return inspect()


def pixel_delta(reference, current):
    images = [bpy.data.images.load(str(path), check_existing=False) for path in (reference, current)]
    try:
        assert tuple(images[0].size) == tuple(images[1].size)
        buffers = [array("f", [0]) * len(img.pixels) for img in images]
        for image, pixels in zip(images, buffers):
            image.pixels.foreach_get(pixels)
        count = 0
        maximum = 0.0
        total = 0.0
        for left, right in zip(*buffers):
            if left != right:
                count += 1
                delta = abs(left - right)
                total += delta
                maximum = max(maximum, delta)
        channels = len(buffers[0])
        return {"changed_channels": count, "channel_fraction": count / channels,
                "max_delta": maximum, "mean_delta": total / channels}
    finally:
        for image in images:
            bpy.data.images.remove(image)


def main():
    parser = ArgumentParser(description="Проверка префабной структуры и повторного импорта FBX Renault FT в Blender.")
    parser.add_argument("directory", type=Path)
    parser.add_argument("--reference", type=Path)
    parser.add_argument("--renders", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    directory = args.directory.resolve()
    bpy.ops.wm.open_mainfile(filepath=str(directory / "renault-ft-preview.blend"))
    blend = inspect()
    fbx = inspect_fbx(directory)
    assert blend["part_meshes"] == fbx["part_meshes"]
    assert all(abs(x - y) < 0.006 for x, y in zip(blend["size_xyz_m"], fbx["size_xyz_m"]))
    result = {"blend": blend, "fbx_round_trip": fbx}
    if args.reference:
        reference = args.reference.resolve()
        accepted = inspect_fbx(reference)
        assert accepted["geometry_sha256"] == fbx["geometry_sha256"], "Геометрия или иерархия FBX изменилась."
        result["reference_fbx_match"] = True
        if args.renders:
            filenames = ("front-three-quarter.png", "side.png", "rear-three-quarter.png")
            comparison = {name: pixel_delta(reference / name, args.renders.resolve() / name) for name in filenames}
            result["render_comparison"] = comparison
            print(json.dumps(comparison, ensure_ascii=True), flush=True)
            assert all(metrics["channel_fraction"] < 0.005 and metrics["mean_delta"] < 0.0001
                       for metrics in comparison.values()), "Изменился вид принятой модели."
    print(json.dumps(result, ensure_ascii=True), flush=True)


if __name__ == "__main__":
    main()
