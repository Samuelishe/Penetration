"""Original rural objects for ProvingGround, authored in metres."""
import argparse
import math
from pathlib import Path
import random
import sys

import bpy
from mathutils import Vector


PALETTE = {
    "Bark": (0.27, 0.19, 0.12), "Pale bark": (0.52, 0.46, 0.34),
    "Leaf shade": (0.16, 0.26, 0.089), "Leaf middle": (0.26, 0.39, 0.118),
    "Leaf light": (0.42, 0.50, 0.165), "Hedge": (0.28, 0.36, 0.14),
    "Meadow": (0.40, 0.46, 0.16), "Dry grass": (0.55, 0.49, 0.25),
    "Stone shade": (0.37, 0.38, 0.33), "Stone light": (0.55, 0.53, 0.45),
    "Oak": (0.38, 0.26, 0.16), "Weathered wood": (0.53, 0.39, 0.25),
    "Dark timber": (0.29, 0.21, 0.14), "Roof": (0.32, 0.31, 0.24),
    "Limewash": (0.64, 0.55, 0.38),
}


class Kit:
    def __init__(self):
        self.random = random.Random(1432)
        self.materials = {}
        for name, color in PALETTE.items():
            material = bpy.data.materials.new(name)
            material.diffuse_color = (*color, 1)
            self.materials[name] = material
        self.collection = None

    def surface(self, name):
        self.collection = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(self.collection)

    def finish(self, material, name):
        obj = bpy.context.object
        obj.name = name
        for link in list(obj.users_collection):
            link.objects.unlink(obj)
        self.collection.objects.link(obj)
        obj.data.materials.append(self.materials[material])
        return obj

    def board(self, name, material, position, size, roof_angle=0):
        bpy.ops.mesh.primitive_cube_add(size=1, location=position, rotation=(0, roof_angle, 0))
        obj = self.finish(material, name)
        obj.scale = size
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        bevel = obj.modifiers.new("Worn edges", "BEVEL")
        bevel.width, bevel.segments = 0.012, 1
        return obj

    def beam(self, start, end, base, tip, material):
        direction = Vector(end) - Vector(start)
        bpy.ops.mesh.primitive_cone_add(vertices=8, radius1=base, radius2=tip, depth=direction.length,
                                       location=Vector(start) + direction * 0.5)
        obj = self.finish(material, "Branch")
        obj.rotation_euler = direction.to_track_quat('Z', 'Y').to_euler()
        return obj

    def organic(self, position, radii, material, subdivisions=2):
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=subdivisions, radius=1, location=position)
        obj = self.finish(material, "Lobe")
        for vertex in obj.data.vertices:
            direction = vertex.co.normalized()
            variation = 1 + .12 * math.sin(direction.x * 11 + direction.z * 8) * math.cos(direction.y * 9)
            for axis in range(3):
                vertex.co[axis] *= radii[axis] * variation
        for polygon in obj.data.polygons:
            polygon.use_smooth = True
        obj.rotation_euler.z = self.random.uniform(-math.pi, math.pi)
        return obj

    def combine(self, name, origin=(0, 0, 0)):
        bpy.ops.object.select_all(action='DESELECT')
        for obj in self.collection.objects:
            obj.select_set(True)
        bpy.context.view_layer.objects.active = list(self.collection.objects)[0]
        bpy.ops.object.join()
        obj = bpy.context.object
        obj.name = name
        bpy.context.scene.cursor.location = origin
        bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

    def tree(self, name, height, radius, crown, bark, lean):
        self.surface(name)
        hip, top = (0, 0, height * .48), (lean, .06, height * .89)
        self.beam((0, 0, -.08), hip, radius, radius * .64, bark)
        self.beam(hip, top, radius * .64, radius * .13, bark)
        leaves = ("Leaf shade", "Leaf middle", "Leaf light")
        for step in range(9):
            angle = step * 2.39996 + lean * 5
            spread = crown * (.56 - .34 * (step / 8) ** 2)
            end = (lean + math.cos(angle)*spread, math.sin(angle)*spread, height*(.60 + .038*step))
            self.beam((0, 0, height*(.38+.035*step)), end, radius*.34, radius*.08, bark)
            self.organic(end, (crown*.41, crown*.43, height*(.12+.004*step)), leaves[step % 3], 3)
            for branch in (-1, 1):
                twig = (end[0] + branch * math.cos(angle+.72)*crown*.29,
                        end[1] + branch * math.sin(angle+.72)*crown*.26,
                        end[2] + height * (.025 + .014 * branch))
                self.organic(twig, (crown*.24, crown*.25, height*.071), leaves[(step + branch) % 3], 2)
        self.combine(name)

    def bush(self, name, width, height):
        self.surface(name)
        for step in range(12):
            angle = step * 2.39996
            radius = width * (.38 - .018 * step)
            center = (math.cos(angle)*radius, math.sin(angle)*radius, height*(.31 + .033*step))
            self.beam((0, 0, 0), center, .018, .008, "Bark")
            self.organic(center, (width*.23, width*.20, height*.28), ("Hedge", "Leaf middle", "Leaf light")[step % 3])
        self.combine(name)

    def rock(self, name, size):
        self.surface(name)
        obj = self.organic((0, 0, 0), size, "Stone shade", 3)
        for vertex in obj.data.vertices:
            if name == "Boulder":
                # Широкий высокий уступ сохраняет роль ограничителя маршрута.
                vertex.co.z = max(-.09, size[2] * .91 + vertex.co.z)
                if vertex.co.z < size[2] * 1.05:
                    vertex.co.y *= 1.24
            else:
                vertex.co.z += size[2] * .21
                vertex.co.z = max(-size[2] * .38, vertex.co.z)
        obj.data.materials.append(self.materials["Stone light"])
        for poly in obj.data.polygons:
            poly.material_index = int(poly.center.z > size[2] * .48 and
                                      math.sin(poly.center.x * 8 + poly.center.y * 11) > -.36)
        self.combine(name)

    def grass(self, name, count, width, height, material):
        self.surface(name)
        vertices, faces = [], []
        for _ in range(count):
            x, y = [self.random.uniform(-width, width) for _ in range(2)]
            angle = self.random.uniform(0, math.tau)
            w = width * self.random.uniform(.068, .13)
            dx, dy = w * math.cos(angle), w * math.sin(angle)
            h = height * self.random.uniform(.41, 1)
            base = len(vertices)
            vertices.extend(((x-dx, y-dy, -.025), (x+dx, y+dy, -.025),
                             (x+dx*.68-dy, y+dy*.68+dx, h*.65),
                             (x-dx*.68-dy, y-dy*.68+dx, h*.65),
                             (x-dy*2, y+dx*2, h)))
            faces.extend(((base, base+1, base+2, base+3), (base+3, base+2, base+4)))
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(vertices, [], faces)
        mesh.materials.append(self.materials[material])
        mesh.normals_split_custom_set([(0, 0, 1)] * len(mesh.loops))
        self.collection.objects.link(bpy.data.objects.new(name, mesh))

    def fence(self, name, close=False, gate=False):
        self.surface(name)
        for i in (-1, 1):
            self.board("Post", "Dark timber", (1.36*i, 0, .64), (.16, .17, 1.4))
        if close:
            for index in range(11):
                self.board("Pale", ("Oak", "Weathered wood")[index % 2], ((index-5)*.23, .032, .57),
                           (.185, .085, 1.09+(index % 3)*.025))
        else:
            for index in range(2 if gate else 3):
                self.board("Rail", ("Oak", "Weathered wood")[index % 2],
                           (0, -.045, .33+.32*index), (2.46, .13, .126))
            if gate:
                self.board("Brace", "Dark timber", (0, -.115, .51), (2.36, .076, .115), -.25)

    def shed(self):
        self.surface("FieldShed")
        for side in (-1, 1):
            self.board("Wall side", "Weathered wood", (side*1.32, 0, 1.01), (.13, 2.9, 2.02))
            self.board("Roof half", "Roof", (side*.74, 0, 2.28), (1.70, 3.28, .12), side*.34)
        self.board("Wall rear", "Oak", (0, 1.44, 1.01), (2.58, .13, 2.02))
        for side in (-1, 1):
            self.board("Wall front", "Oak", (side*.92, -1.44, 1.01), (.76, .13, 2.02))
            self.board("Door", "Dark timber", (side*.29, -1.48, .90), (.54, .10, 1.77))
        self.board("Lintel", "Limewash", (0, -1.45, 1.94), (1.19, .14, .17))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[2])
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = 'METRIC'
    kit = Kit()
    kit.tree("YoungBirch", 4.5, .13, 1.37, "Pale bark", .25)
    kit.tree("FieldElm", 6.4, .25, 2.12, "Bark", -.32)
    kit.tree("OldOak", 8.5, .46, 3.05, "Bark", .20)
    kit.bush("Hawthorn", 1.65, 1.29)
    kit.bush("LowScrub", 1.31, .68)
    kit.rock("Flint", (.43, .36, .245))
    kit.rock("Boulder", (1.24, .91, 1.10))
    kit.rock("SplitStone", (.83, .65, .59))
    kit.grass("MeadowTuft", 15, .35, .33, "Meadow")
    kit.grass("DryTuft", 11, .28, .27, "Dry grass")
    kit.fence("RailFence")
    kit.fence("PaleFence", close=True)
    kit.fence("FieldGate", gate=True)
    kit.shed()
    source = args.root / "art-source/proving-ground"
    export = args.root / "Assets/Penetration/Art/Countryside/Models"
    source.mkdir(parents=True, exist_ok=True)
    export.mkdir(parents=True, exist_ok=True)
    for collection in bpy.context.scene.collection.children:
        bpy.ops.object.select_all(action='DESELECT')
        for obj in collection.objects:
            obj.select_set(True)
        bpy.ops.export_scene.fbx(filepath=str(export / (collection.name + ".fbx")), use_selection=True,
                                 object_types={'MESH'}, axis_forward='Z', axis_up='Y', apply_unit_scale=True,
                                 add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
        print(f"{collection.name}: {len(collection.objects)} meshes")
    for index, collection in enumerate(bpy.context.scene.collection.children):
        row, column = divmod(index, 5)
        for obj in collection.objects:
            obj.location.x += 8 * column
            obj.location.y += 8 * row
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(source / "countryside.blend"))


if __name__ == "__main__":
    main()
