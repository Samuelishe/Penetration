"""Геометрические операции Blender для процедурных моделей техники."""

import bmesh
import bpy
from math import atan2, cos, pi, sin
from mathutils import Vector


X = Vector((1, 0, 0))
Y = Vector((0, 1, 0))
Z = Vector((0, 0, 1))


def linear_channel(value):
    s = value / 255
    return s / 12.92 if s < 0.04045 else ((s + 0.055) / 1.055) ** 2.4


def material(name, rgb, metallic, roughness, cast=False):
    mat = bpy.data.materials.new(name)
    rgba = (*map(linear_channel, rgb), 1.0)
    mat.diffuse_color = rgba
    mat.metallic = metallic
    mat.roughness = roughness
    nodes = mat.node_tree.nodes
    shader = nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = rgba
    shader.inputs["Metallic"].default_value = metallic
    shader.inputs["Roughness"].default_value = roughness
    if cast:
        noise = nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value = 78
        noise.inputs["Detail"].default_value = 2
        bump = nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 0.23
        bump.inputs["Distance"].default_value = 0.002
        mat.node_tree.links.new(noise.outputs["Fac"], bump.inputs["Height"])
        mat.node_tree.links.new(bump.outputs["Normal"], shader.inputs["Normal"])
    return mat


class Geometry:
    def __init__(self):
        self.vertices = []
        self.faces = []
        self.materials = []
        self.styles = []

    def add(self, points, faces, mat, smooth=()):
        start = len(self.vertices)
        if mat not in self.materials:
            self.materials.append(mat)
        self.vertices.extend(Vector(point) for point in points)
        self.faces.extend(tuple(start + index for index in face) for face in faces)
        slot = self.materials.index(mat)
        self.styles.extend((slot, index in smooth) for index in range(len(faces)))

    def loft(self, rings, mat, smooth=False, cap=True):
        count = len(rings[0])
        faces = []
        for row in range(len(rings) - 1):
            for index in range(count):
                next_index = (index + 1) % count
                base = count * row
                faces.append((base + index, base + next_index, base + count + next_index, base + count + index))
        side_count = len(faces)
        if cap:
            faces.append(tuple(reversed(range(count))))
            faces.append(tuple(range(count * (len(rings) - 1), count * len(rings))))
        self.add([point for ring in rings for point in ring], faces, mat, range(side_count) if smooth else ())

    def box(self, center, size, mat, frame=(X, Y, Z)):
        center = Vector(center)
        width, length, height = [axis * extent / 2 for axis, extent in zip(frame, size)]
        boundary = (-width - length, width - length, width + length, -width + length)
        self.loft([[center + point - height for point in boundary],
                   [center + point + height for point in boundary]], mat)

    def beam(self, first, last, width, height, mat, lateral=X):
        first, last = Vector(first), Vector(last)
        direction = last - first
        along = direction.normalized()
        normal = lateral.cross(along).normalized()
        across = along.cross(normal).normalized()
        self.box((first + last) / 2, (width, direction.length, height), mat, (across, along, normal))

    def plate(self, outline, shift, mat):
        self.loft([outline, [Vector(point) + Vector(shift) for point in outline]], mat)

    def turn(self, center, axis, profile, mat, steps=20, smooth=True, cap=True):
        center, axis = Vector(center), Vector(axis).normalized()
        swivel = axis.to_track_quat("Z", "Y")
        rings = [[center + swivel @ Vector((radius * cos(i * 2 * pi / steps),
                                           radius * sin(i * 2 * pi / steps), distance))
                  for i in range(steps)] for distance, radius in profile]
        self.loft(rings, mat, smooth, cap)

    def pin(self, start, end, radius, mat, steps=12, smooth=True):
        span = Vector(end) - Vector(start)
        self.turn(start, span, [(0, radius), (span.length, radius)], mat, steps, smooth)

    def rivet(self, surface, normal, mat, radius=0.015):
        self.turn(surface, normal, [(-0.002, radius), (0.004, radius), (0.010, radius * 0.55)], mat, 8)

    def tube(self, points, radius, mat, steps=8):
        points = list(map(Vector, points))
        rings = []
        for i, point in enumerate(points):
            tangent = points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]
            swivel = tangent.to_track_quat("Z", "Y")
            rings.append([point + swivel @ Vector((radius * cos(2 * pi * j / steps),
                                                   radius * sin(2 * pi * j / steps), 0))
                          for j in range(steps)])
        self.loft(rings, mat, True)

    def mesh(self, name, origin):
        origin = Vector(origin)
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([vertex - origin for vertex in self.vertices], [], self.faces)
        for mat in self.materials:
            mesh.materials.append(mat)
        for polygon, (slot, smooth) in zip(mesh.polygons, self.styles):
            polygon.material_index = slot
            polygon.use_smooth = smooth
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        uv = mesh.uv_layers.new(name="Surface UV")
        for polygon in mesh.polygons:
            for loop in polygon.loop_indices:
                x, y, z = mesh.vertices[mesh.loops[loop].vertex_index].co + origin
                # Единое направление рисунка на бронелистах и отдельных подвижных деталях.
                uv.data[loop].uv = (0.207 * y + 0.151 * x + 0.5, 0.355 * z + 0.235 * x)
        return mesh


class Model:
    def __init__(self, collection):
        self.collection = collection
        self.origins = {}

    def add(self, name, parent=None, origin=(0, 0, 0), geometry=None, bevel=0):
        origin = Vector(origin)
        mesh = geometry.mesh(name, origin) if geometry else None
        obj = bpy.data.objects.new(name, mesh)
        self.collection.objects.link(obj)
        self.origins[name] = origin
        obj.parent = parent
        obj.location = origin - self.origins[parent.name] if parent else origin
        if mesh is None:
            obj.empty_display_type = "PLAIN_AXES"
            obj.empty_display_size = 0.14
        if bevel:
            rounded = obj.modifiers.new("Plate edges", "BEVEL")
            rounded.width = bevel
            rounded.segments = 2
            rounded.limit_method = "ANGLE"
        return obj


def line_rivets(geometry, start, end, count, outward, mat, radius=0.015):
    start, end = Vector(start), Vector(end)
    for i in range(count):
        geometry.rivet(start.lerp(end, i / (count - 1)), outward, mat, radius)


def hinged_hatch(geometry, center, size, panel, frame, hinge, hinge_axis, hinge_length, hinge_radius, metal):
    geometry.box(center, size, panel, frame)
    half = hinge_axis * (hinge_length / 2)
    geometry.pin(hinge - half, hinge + half, hinge_radius, metal)


def louvered_grille(geometry, center, recess_size, recess, frame, slat_size, slat, count, spacing, lift):
    geometry.box(center, recess_size, recess, frame)
    _, along, normal = frame
    for index in range(count):
        y = (index - (count - 1) / 2) * spacing
        geometry.box(center + along * y + normal * lift, slat_size, slat, frame)


def wheel_and_hub(geometry, pivot, axle, rim, hub, rim_profile, hub_profile, rim_steps, hub_steps, hub_axis=None):
    geometry.turn(pivot, axle, rim_profile, rim, rim_steps)
    geometry.turn(pivot, axle if hub_axis is None else hub_axis, hub_profile, hub, hub_steps)


class TrackLoop:
    """Замкнутый контур в плоскости YZ и повторение башмаков по длине дуги."""

    def __init__(self, path, count):
        self.spans = [(point, path[(i + 1) % len(path)] - point) for i, point in enumerate(path)]
        self.length = sum(span.length for _, span in self.spans)
        self.count = count
        self.pitch = self.length / count

    def sample(self, distance):
        distance %= self.length
        for start, span in self.spans:
            if distance <= span.length:
                return start + span * (distance / span.length)
            distance -= span.length
        return self.spans[0][0]

    def place(self, model, parent, name, lateral, shoe):
        belt = model.add(name, parent, (lateral, 0, 0))
        belt["path_length_m"] = self.length
        for index in range(self.count):
            distance = self.pitch * (index + 0.5)
            y, z = self.sample(distance)
            direction = self.sample(distance + self.pitch * 0.4) - self.sample(distance - self.pitch * 0.4)
            part = bpy.data.objects.new(f"{name}_Link_{index + 1:02}", shoe)
            model.collection.objects.link(part)
            part.parent = belt
            part.location = (0, y, z)
            part.rotation_euler.x = atan2(direction.y, direction.x)
        return belt


def bounds(objects):
    bpy.context.view_layer.update()
    world = [obj.matrix_world @ vertex.co for obj in objects if obj.type == "MESH" for vertex in obj.data.vertices]
    return ([min(point[i] for point in world) for i in range(3)], [max(point[i] for point in world) for i in range(3)])


def export_fbx(asset, path):
    # FBX Blender 5.2 предупреждает о слотах материалов связанных мешей.
    # Экспортируем копии траков, а в исходнике оставляем один общий меш.
    copies = {}
    try:
        for obj in asset.objects:
            if obj.type == "MESH" and obj.data.users > 1:
                original = obj.data
                obj.data = original.copy()
                copies[obj] = original
        bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True, object_types={"MESH", "EMPTY"},
                                 axis_forward="Z", axis_up="Y", apply_unit_scale=True,
                                 apply_scale_options="FBX_SCALE_UNITS", bake_anim=False,
                                 mesh_smooth_type="OFF", use_custom_props=True, use_mesh_modifiers=True)
    finally:
        for obj, original in copies.items():
            exported_mesh = obj.data
            obj.data = original
            bpy.data.meshes.remove(exported_mesh)
