"""Создаёт Renault FT char canon (Girod) и три проверочных вида в Blender 5.2."""

import argparse
import json
from math import cos, pi, radians, sin
from pathlib import Path
import sys

import bpy
from mathutils import Vector


sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from vehicle_modeling import (Geometry, Model, TrackLoop, X, Y, Z, bounds, export_fbx,
                              line_rivets, louvered_grille, material, hinged_hatch, wheel_and_hub)

TRACK_CENTER = 0.70
TRACK_WIDTH = 0.34
LINK_COUNT = 32
VARIANT = "Renault FT char canon — tourelle Girod, SA18, France, 1918"


def hull(model, root, palette):
    armor, panel, rivet, dark, edge = (palette[key] for key in ("paint", "panel", "rivet", "dark", "rim"))
    form = Geometry()
    stations = [(-1.76, 0.405, 0.49, 0.94), (-1.46, 0.455, 0.46, 1.13),
                (-0.83, 0.477, 0.45, 1.37), (-0.42, 0.493, 0.45, 1.41),
                (0.68, 0.493, 0.45, 1.41), (0.99, 0.445, 0.46, 1.13),
                (1.46, 0.375, 0.49, 0.93), (1.67, 0.337, 0.62, 0.75)]
    sections = []
    for y, width, bottom, top in stations:
        lower_bevel = min(0.13, (top - bottom) * 0.37)
        upper_bevel = min(0.05, (top - bottom) * 0.24)
        sections.append([(-width * 0.90, y, bottom), (width * 0.90, y, bottom),
                         (width, y, bottom + lower_bevel), (width, y, top - upper_bevel),
                         (width - 0.05, y, top), (-width + 0.05, y, top),
                         (-width, y, top - upper_bevel), (-width, y, bottom + lower_bevel)])
    form.loft(sections, armor)
    hull_object = model.add("Hull", root, origin=(0, 0, 0.70), geometry=form, bevel=0.009)

    fittings = Geometry()
    for side in (-1, 1):
        outward = side * X
        for i, (y, width, bottom, top) in enumerate(stations[:-1]):
            next_y, next_width, next_bottom, next_top = stations[i + 1]
            # Ряд идёт вдоль верхнего края каждой сборной бронеплиты.
            rivet_count = max(3, int(abs(next_y - y) / 0.125) + 1)
            a = Vector((side * (width + 0.004), y, top - 0.09))
            b = Vector((side * (next_width + 0.004), next_y, next_top - 0.09))
            line_rivets(fittings, a.lerp(b, 0.10), a.lerp(b, 0.90), rivet_count, outward, rivet)
            if i in (1, 2, 3, 4, 5):
                for offset in (-0.023, 0.023):
                    line_rivets(fittings, (side * (width + 0.004), y + offset, bottom + 0.23),
                                (side * (width + 0.004), y + offset, top - 0.15), 4, outward, rivet, 0.013)
        fittings.box((side * 0.468, -1.16, 1.08), (0.032, 0.41, 0.13), panel)
        fittings.box((side * 0.486, -1.16, 1.13), (0.015, 0.43, 0.021), edge)
        for y in (-1.31, -1.01):
            fittings.rivet((side * 0.488, y, 1.06), outward, rivet, 0.014)

    deck_axis = Vector((0, 0.934, 0.358)).normalized()
    deck_normal = X.cross(deck_axis)
    deck = Vector((0, -1.140, 1.250)) + deck_normal * 0.012
    fittings.box(deck, (0.73, 0.53, 0.028), panel, (X, deck_axis, deck_normal))
    grille = deck - deck_axis * 0.065 + deck_normal * 0.015
    louvered_grille(fittings, grille, (0.44, 0.25, 0.016), dark, (X, deck_axis, deck_normal),
                    (0.45, 0.017, 0.017), edge, 7, 0.034, 0.012)
    fittings.box((0, -0.86, 1.398), (0.42, 0.21, 0.055), panel)
    fittings.pin((0.11, -0.85, 1.421), (0.11, -0.85, 1.452), 0.053, edge, 16)
    for x in (-0.29, 0.29):
        fittings.tube([(x - 0.05, -1.47, 1.129), (x - 0.038, -1.47, 1.176),
                       (x + 0.038, -1.47, 1.176), (x + 0.05, -1.47, 1.129)], 0.010, edge)
    fittings.turn((0.499, -1.61, 1.025), Y, [(0, 0.035), (0.045, 0.046),
                                             (0.555, 0.046), (0.590, 0.035)], palette["oxide"], 20)
    fittings.tube([(0.499, -1.60, 1.025), (0.506, -1.68, 1.023),
                   (0.495, -1.71, 0.970)], 0.019, edge)
    for y in (-1.50, -1.14):
        fittings.pin((0.448, y, 1.031), (0.534, y, 1.031), 0.025, edge)
        fittings.pin((0.499, y - 0.027, 1.025), (0.499, y + 0.027, 1.025), 0.049, edge, 20)

    for side in (-1, 1):
        x = side * 0.24
        fittings.box((x, -1.757, 0.75), (0.13, 0.043, 0.17), panel)
        fittings.pin((x - 0.057, -1.795, 0.65), (x + 0.057, -1.795, 0.65), 0.020, edge)
        fittings.box((x, 1.61, 0.73), (0.12, 0.11, 0.054), edge)
        fittings.pin((x - 0.056, 1.68, 0.729), (x + 0.056, 1.68, 0.729), 0.017, edge)
        for y, z in ((0.09, 1.01), (-0.35, 1.01)):
            fittings.tube([(side * 0.492, y - 0.064, z), (side * 0.524, y - 0.046, z - 0.053),
                           (side * 0.524, y + 0.046, z - 0.053), (side * 0.492, y + 0.064, z)],
                          0.010, edge)
    fittings.beam((-0.29, 1.678, 0.671), (0.29, 1.678, 0.671), 0.043, 0.043, panel, Y)
    model.add("Hull_Fittings", hull_object, origin=(0, 0, 0.70), geometry=fittings)

    axis = Vector((0, 0.65, -0.76)).normalized()
    normal = X.cross(axis)
    visor = Geometry()
    visor_center = Vector((0, 0.849, 1.280)) + normal * 0.020
    visor.box(visor_center, (0.55, 0.235, 0.030), panel, (X, axis, normal))
    visor.box(visor_center + normal * 0.017 + axis * 0.010, (0.205, 0.018, 0.005), dark, (X, axis, normal))
    hinge = visor_center - axis * 0.12
    visor.pin(hinge - X * 0.22, hinge + X * 0.22, 0.023, edge)
    model.add("Driver_Visor_Hinge", hull_object, hinge, visor)

    slope = Vector((0, 0.919, -0.394))
    normal = X.cross(slope)
    for side, label in ((-1, "L"), (1, "R")):
        hatch = Geometry()
        center = Vector((side * 0.178, 1.225, 1.047)) + normal * 0.018
        hinge = center + X * (side * 0.164) + normal * 0.018
        hinged_hatch(hatch, center, (0.335, 0.37, 0.026), panel, (X, slope, normal),
                     hinge, slope, 0.306, 0.017, edge)
        grip = center + normal * 0.019 - X * (side * 0.09) + slope * 0.085
        hatch.tube([grip - slope * 0.061, grip - slope * 0.049 + normal * 0.037,
                    grip + slope * 0.049 + normal * 0.037, grip + slope * 0.061], 0.010, edge)
        for delta in (-0.135, 0.135):
            hatch.rivet(center + slope * delta + X * (side * 0.113) + normal * 0.013, normal, rivet)
        model.add(f"Driver_Hatch_{label}", hull_object, hinge, hatch, bevel=0.004)
    return hull_object


def turret(model, hull_object, palette):
    dark, steel, paint, rim, rivet = (palette[key] for key in ("dark", "gun", "cast", "rim", "rivet"))
    center_y = 0.285
    ring_pivot = (0, center_y, 1.408)
    turret_yaw = model.add("Turret_Yaw", hull_object, ring_pivot)
    turret_yaw["rotation_axis"] = "local Z (Blender)"
    ring = Geometry()
    ring.turn((0, center_y, 1.412), Z, [(0, 0.505), (0.021, 0.505), (0.028, 0.48)], dark, 40)
    model.add("Turret_Ring", hull_object, ring_pivot, ring)

    shell = Geometry()
    profile = [(1.441, 0.525, 0.000), (1.468, 0.520, 0.000),
               (1.821, 0.450, 0.035), (1.866, 0.434, 0.047),
               (1.914, 0.349, 0.054), (1.942, 0.208, 0.041)]
    sections = [[(r * cos(2 * pi * i / 40), center_y + min(r * sin(2 * pi * i / 40), 0.43),
                  z - slope * sin(2 * pi * i / 40)) for i in range(40)] for z, r, slope in profile]
    shell.loft(sections, paint, True)
    for angle in (12, 39, 145, 170, 198, 226, 315, 346):
        radial = Vector((cos(radians(angle)), sin(radians(angle)), 0))
        shell.rivet(Vector((0, center_y, 1.503)) + radial * 0.515, radial, rivet, 0.012)
    shell.box((0, center_y + 0.440, 1.653), (0.41, 0.065, 0.350), palette["panel"])
    shell.box((0, center_y + 0.475, 1.656), (0.317, 0.018, 0.267), dark)
    for x in (-0.16, 0.16):
        for z in (1.51, 1.78):
            shell.rivet((x, center_y + 0.473, z), Y, rivet, 0.014)
    model.add("Turret_Girod_Casting", turret_yaw, ring_pivot, shell, bevel=0.004)

    cupola_center = (-0.046, center_y - 0.201, 1.922)
    cupola = Geometry()
    cupola.turn(cupola_center, Z, [(0, 0.149), (0.025, 0.145), (0.088, 0.145)], paint, 32)
    for i in range(5):
        angle = 2 * pi * i / 5 + 0.27
        radial = Vector((cos(angle), sin(angle), 0))
        tangential = Z.cross(radial)
        cupola.box(Vector(cupola_center) + radial * 0.145 + Z * 0.049,
                   (0.056, 0.007, 0.012), dark, (tangential, -radial, Z))
    model.add("Cupola_Base", turret_yaw, cupola_center, cupola)
    lid = Geometry()
    lid.turn(cupola_center, Z, [(0.074, 0.168), (0.086, 0.177), (0.112, 0.170),
                               (0.154, 0.143), (0.186, 0.088), (0.199, 0.020),
                               (0.201, 0.002)], paint, 32)
    model.add("Cupola_Lid", turret_yaw, (cupola_center[0], cupola_center[1] - 0.13, 2.005), lid)

    for side, label in ((-1, "L"), (1, "R")):
        hatch = Geometry()
        x = side * 0.107
        hatch.box((x, center_y - 0.481, 1.654), (0.204, 0.074, 0.351), palette["panel"])
        hinge = (side * 0.196, center_y - 0.522, 1.655)
        for z in (1.53, 1.754):
            hatch.pin((hinge[0], hinge[1], z - 0.029), (hinge[0], hinge[1], z + 0.029), 0.015, rim)
        hatch.tube([(x - 0.039, center_y - 0.521, 1.642), (x - 0.028, center_y - 0.556, 1.665),
                    (x + 0.028, center_y - 0.553, 1.671), (x + 0.039, center_y - 0.521, 1.655)], 0.011, rim)
        model.add(f"Turret_Rear_Hatch_{label}", turret_yaw, hinge, hatch, bevel=0.005)

    pitch = (0, center_y + 0.466, 1.650)
    gun = Geometry()
    gun.box((0, center_y + 0.488, 1.653), (0.268, 0.060, 0.225), palette["panel"])
    upper = Vector((-0.033, center_y + 0.510, 1.694))
    gun.turn(upper, Y, [(0, 0.063), (0.065, 0.052), (0.160, 0.044),
                        (0.166, 0.050), (0.244, 0.047), (0.251, 0.043),
                        (0.251, 0.028), (0.219, 0.027)], steel, 24)
    # Тёмная заглушка создаёт глубину в игровом силуэте дульного среза.
    gun.pin(upper + Y * 0.217, upper + Y * 0.218, 0.027, dark, 24)
    gun.turn((upper.x, upper.y, 1.603), Y, [(0, 0.049), (0.123, 0.045),
                                          (0.172, 0.043), (0.195, 0.032), (0.206, 0.003)], steel, 20)
    gun.pin((0.072, upper.y, 1.704), (0.072, upper.y + 0.108, 1.704), 0.026, steel, 18)
    gun.pin((0.072, upper.y + 0.109, 1.704), (0.072, upper.y + 0.111, 1.704), 0.016, dark, 16)
    gun_object = model.add("Gun_Pitch_SA18", turret_yaw, pitch, gun, bevel=0.003)
    gun_object["rotation_axis"] = "local X (Blender)"
    model.add("Muzzle", gun_object, upper + Y * 0.251)


def track_path():
    # Координаты (вперёд, вверх) описывают середину толщины замкнутой ленты.
    front = [(1.465 + 0.555 * cos(radians(a)), 0.663 + 0.555 * sin(radians(a)))
             for a in range(90, -43, -11)]
    rear = [(-1.541 + 0.438 * cos(radians(a)), 0.472 + 0.438 * sin(radians(a)))
            for a in range(-115, -272, -12)]
    return [Vector(point) for point in [(-0.58, 1.015), (0.54, 1.158), *front,
                                       (1.410, 0.143), (1.158, 0.057),
                                       (-1.222, 0.057), *rear]]


def track_links(model, root, palette):
    loop = TrackLoop(track_path(), LINK_COUNT)
    step = loop.pitch

    track = Geometry()
    rings = []
    for z, width, shoe_length in ((-0.031, 0.327, step * 0.92), (-0.019, TRACK_WIDTH, step * 0.98),
                                  (0.019, TRACK_WIDTH, step * 0.98), (0.029, 0.329, step * 0.93)):
        rings.append([(-width / 2, -shoe_length / 2, z), (width / 2, -shoe_length / 2, z),
                      (width / 2, shoe_length / 2, z), (-width / 2, shoe_length / 2, z)])
    track.loft(rings, palette["track"])
    track.box((0, step * 0.286, 0.037), (0.314, 0.046, 0.034), palette["rim"])
    for x in (-0.109, 0.109):
        track.box((x, -0.006, -0.041), (0.055, step * 0.83, 0.042), palette["track"])
        track.box((x, step * 0.44, -0.044), (0.052, step * 0.47, 0.043), palette["rim"])
    track.pin((-0.141, step * 0.470, -0.028), (0.141, step * 0.470, -0.028), 0.017, palette["gun"], 10)
    for sign in (-1, 1):
        track.turn((sign * 0.137, step * 0.428, -0.023), sign * X,
                   [(0, 0.027), (0.029, 0.027), (0.029, 0.014), (0, 0.014), (0, 0.027)],
                   palette["rim"], 10, cap=False)
        track.box((sign * 0.081, step * -0.22, -0.043), (0.042, step * 0.26, 0.024), palette["gun"])
    track.box((0, 0.005, -0.043), (0.038, 0.084, 0.034), palette["track"])
    shared_link = track.mesh("Shared_Track_Shoe", (0, 0, 0))
    for side, label in ((-1, "L"), (1, "R")):
        loop.place(model, root, f"Track_{label}", side * TRACK_CENTER, shared_link)
    return loop.length


def suspension(model, root, palette):
    rim, paint, track, bolts = (palette[key] for key in ("rim", "paint", "track", "rivet"))
    for side, label in ((-1, "L"), (1, "R")):
        x = side * TRACK_CENTER
        along_axle = side * X
        assembly = model.add(f"Suspension_{label}", root, (x, 0, 0.50))
        armor = Geometry()
        # Нижняя штампованная щека несёт механизмы и охватывает обе концевые оси.
        shield = [(-1.72, 0.469), (-1.57, 0.302), (-1.40, 0.221), (-1.19, 0.188),
                  (0.99, 0.188), (1.22, 0.218), (1.59, 0.333), (1.75, 0.448),
                  (1.76, 0.562), (1.45, 0.554), (0.88, 0.474), (-1.28, 0.453), (-1.52, 0.507)]
        inset = [(-1.58, 0.424), (-1.38, 0.276), (-1.17, 0.230), (0.99, 0.230),
                 (1.25, 0.270), (1.57, 0.390), (1.63, 0.472), (1.36, 0.475),
                 (0.86, 0.421), (-1.37, 0.409)]
        armor.plate([(x + side * 0.083, y, z) for y, z in shield], along_axle * 0.054, paint)
        armor.plate([(x + side * 0.132, y, z) for y, z in inset], along_axle * 0.010, palette["panel"])
        for first, last in zip(shield[:8], shield[1:9]):
            armor.beam((x + side * 0.125, *first), (x + side * 0.125, *last),
                       0.028, 0.027, rim)
        armor.beam((x + side * 0.113, -1.52, 0.455), (x + side * 0.113, 1.64, 0.484),
                   0.071, 0.042, rim)
        armor.beam((x + side * 0.075, -1.48, 0.818), (x + side * 0.075, 1.21, 1.077),
                   0.095, 0.111, paint)
        for index, y in enumerate((-1.30, -0.83, -0.36, 0.11, 0.58, 1.05), 1):
            z = 0.818 + (y + 1.48) * 0.259 / 2.69
            roller = Geometry()
            roller.pin((x - side * 0.089, y, z + 0.018), (x + side * 0.076, y, z + 0.018),
                       0.080, rim, 16)
            roller.pin((x + side * 0.076, y, z + 0.018), (x + side * 0.104, y, z + 0.018),
                       0.041, track, 12)
            model.add(f"ReturnRoller_{label}_{index:02}", assembly, (x, y, z + 0.018), roller)
            armor.turn((x + side * 0.126, y, z), along_axle, [(0, 0.035), (0.021, 0.035)], bolts, 6, False)
        for y in (-1.23, -0.97, -0.70, -0.43, -0.16, 0.11, 0.38, 0.65, 0.92, 1.19):
            armor.rivet((x + side * 0.142, y, 0.276), along_axle, bolts, 0.014)
        for y in (-1.13, -0.57, -0.01, 0.52):
            armor.box((x + side * 0.132, y, 0.43), (0.022, 0.129, 0.047), paint)
            for offset in (-0.041, 0.041):
                armor.rivet((x + side * 0.143, y + offset, 0.432), along_axle, bolts, 0.011)
        for y1, y2, z1, z2 in ((0.98, 1.16, 0.46, 1.056), (0.73, 0.91, 0.46, 1.027),
                               (-1.44, -1.28, 0.46, 0.86), (-1.09, -1.28, 0.46, 0.86)):
            armor.beam((x + side * 0.069, y1, z1), (x + side * 0.069, y2, z2), 0.055, 0.063, paint)
        for y, z, mount_y in ((1.465, 0.663, 0.83), (-1.541, 0.472, -1.04)):
            armor.plate([(x + side * 0.087, mount_y, 0.39),
                         (x + side * 0.087, mount_y, 0.49),
                         (x + side * 0.087, y, z + 0.056),
                         (x + side * 0.087, y, z - 0.047)], along_axle * 0.048, paint)
            armor.pin((x, y, z), (x + side * 0.129, y, z), 0.062, rim, 16)
        spring_geometry = Geometry()
        spring_x, spring_y = x + side * 0.034, 0.805
        spring = [(spring_x + 0.063 * cos(i * 2 * pi / 12), spring_y + 0.063 * sin(i * 2 * pi / 12),
                   0.533 + i * 0.0061) for i in range(73)]
        spring_geometry.tube(spring, 0.014, rim, 8)
        for z in (0.527, 0.981):
            spring_geometry.pin((spring_x, spring_y, z - 0.010), (spring_x, spring_y, z + 0.010), 0.086, track, 20)
        model.add(f"Spring_{label}", assembly, (spring_x, spring_y, 0.981), spring_geometry)
        armor.pin((spring_x, spring_y, 0.47), (spring_x, spring_y, 1.057), 0.023, track)
        for y in (0.563, 0.678):
            armor.plate([(x + side * 0.097, y - 0.032, 0.471),
                         (x + side * 0.097, y + 0.022, 0.471),
                         (x + side * 0.097, y + 0.079, 0.982),
                         (x + side * 0.097, y + 0.026, 1.019)], along_axle * 0.035, paint)
            for z in (0.50, 0.963):
                armor.rivet((x + side * 0.132, y + 0.014, z), along_axle, bolts, 0.017)
        armor.beam((x + side * 0.103, 0.56, 0.493), (x + side * 0.103, 0.95, 0.495), 0.087, 0.048, paint)
        armor.beam((x + side * 0.119, 0.867, 0.546), (x + side * 0.119, 1.465, 0.648), 0.051, 0.058, palette["panel"])
        armor.beam((x + side * 0.124, 0.914, 0.532), (x + side * 0.124, 1.374, 0.615), 0.028, 0.020, rim)
        for y, z in ((0.881, 0.546), (0.959, 0.562), (1.361, 0.63)):
            armor.rivet((x + side * 0.148, y, z), along_axle, bolts, 0.018)
        model.add(f"Suspension_{label}_Carrier", assembly, (x, 0, 0.50), armor, bevel=0.004)

        groups = ((1.06, 0.795, 0.53), (0.25, -0.017), (-0.286, -0.554), (-0.83, -1.102))
        wheel_index = 0
        for group_index, ys in enumerate(groups, 1):
            pivot_y = sum(ys) / len(ys)
            bogie = model.add(f"Bogie_{label}_{group_index}", assembly, (x, pivot_y, 0.37))
            support = Geometry()
            support.beam((x, ys[-1], 0.255), (x, ys[0], 0.255), 0.110, 0.105, paint)
            support.pin((x - 0.05, pivot_y, 0.267), (x - 0.05, pivot_y, 0.425), 0.047, rim)
            for endpoint in (ys[0], ys[-1]):
                support.beam((x + side * 0.048, pivot_y, 0.367), (x + side * 0.048, endpoint, 0.221),
                             0.057, 0.063, palette["panel"])
                support.pin((x - side * 0.058, endpoint, 0.206), (x + side * 0.104, endpoint, 0.206), 0.021, bolts)
            model.add(f"Bogie_{label}_{group_index}_Frame", bogie, (x, pivot_y, 0.37), support)
            for y in ys:
                wheel_index += 1
                pivot = (x, y, 0.206)
                wheel = Geometry()
                wheel_and_hub(wheel, pivot, X, rim, paint,
                              [(-0.097, 0.119), (-0.087, 0.127), (-0.042, 0.127),
                               (-0.031, 0.102), (0.031, 0.102), (0.042, 0.127),
                               (0.087, 0.127), (0.097, 0.119)],
                              [(0.089, 0.046), (0.108, 0.046), (0.113, 0.035)], 18, 12, hub_axis=along_axle)
                model.add(f"RoadWheel_{label}_{wheel_index:02}", bogie, pivot, wheel)

        pivot = (x, 1.465, 0.663)
        idler = Geometry()
        wheel_and_hub(idler, pivot, along_axle, paint, rim,
                      [(-0.105, 0.458), (-0.087, 0.490), (0.082, 0.490), (0.109, 0.453),
                       (0.114, 0.396), (0.113, 0.330), (0.128, 0.099)],
                      [(0.121, 0.108), (0.146, 0.108), (0.153, 0.068)], 40, 28)
        for index in range(6):
            angle = 2 * pi * index / 6 + 0.23
            def spoke(radius, offset):
                return (x + side * offset, pivot[1] + radius * cos(angle), pivot[2] + radius * sin(angle))
            idler.beam(spoke(0.116, 0.125), spoke(0.415, 0.116), 0.007, 0.015, rim)
            idler.rivet(spoke(0.420, 0.114), along_axle, bolts, 0.013)
            idler.rivet(spoke(0.081, 0.153), along_axle, bolts, 0.012)
        model.add(f"Idler_{label}", assembly, pivot, idler)

        pivot = Vector((x, -1.541, 0.472))
        sprocket = Geometry()
        sprocket.turn(pivot, along_axle, [(-0.108, 0.297), (-0.087, 0.353), (0.079, 0.353),
                                         (0.108, 0.308), (0.122, 0.135)], track, 32)
        for i in range(13):
            angle = i * 2 * pi / 13
            radial = Vector((0, cos(angle), sin(angle)))
            sprocket.box(pivot + 0.359 * radial, (0.108, 0.075, 0.044), rim, (X, radial.cross(X), radial))
        sprocket.turn(pivot, along_axle, [(0.113, 0.111), (0.147, 0.110), (0.157, 0.064)], rim, 24)
        sprocket.turn(pivot, along_axle, [(0.101, 0.285), (0.126, 0.285), (0.126, 0.253),
                                         (0.101, 0.253), (0.101, 0.285)], rim, 32, cap=False)
        for i in range(6):
            angle = i * pi / 3
            radial = Vector((0, cos(angle), sin(angle)))
            sprocket.beam(pivot + 0.114 * along_axle + .122 * radial,
                          pivot + 0.118 * along_axle + .261 * radial, .033, .031, palette["panel"])
            sprocket.rivet(pivot + .147 * along_axle + .084 * radial, along_axle, bolts, .014)
        model.add(f"Sprocket_{label}", assembly, pivot, sprocket)


def tail(model, hull_object, palette):
    sled = Geometry()
    path = [(-1.73, 0.52), (-2.24, 0.61), (-2.62, 0.78), (-2.81, 0.938), (-2.91, 1.054)]
    sled.loft([[(-0.30, y, z - 0.021), (0.30, y, z - 0.021),
                (0.30, y, z + 0.021), (-0.30, y, z + 0.021)] for y, z in path], palette["paint"])
    for side in (-1, 1):
        for (y, z), (next_y, next_z) in zip(path, path[1:]):
            sled.beam((side * 0.273, y, z + 0.044), (side * 0.273, next_y, next_z + 0.044),
                      0.056, 0.075, palette["rim"])
        sled.beam((side * 0.252, -1.76, 0.845), (side * 0.263, -2.75, 0.937), 0.043, 0.061, palette["panel"])
        sled.beam((side * 0.252, -1.76, 0.845), (side * 0.263, -2.31, 0.685), 0.043, 0.061, palette["panel"])
        for y, z in path[1:]:
            sled.rivet((side * 0.274, y, z + 0.083), Z, palette["rivet"], 0.014)
    model.add("Trench_Tail", hull_object, (0, -1.73, 0.78), sled, bevel=0.005)


def studio(collection, lighting_mat):
    floor = Geometry()
    floor.box((0, 0, -0.055), (200, 200, 0.095), lighting_mat)
    Model(collection).add("Studio_Floor", geometry=floor)

    def area(name, position, strength, size, color):
        data = bpy.data.lights.new(name, "AREA")
        data.energy, data.size, data.color = strength, size, color
        obj = bpy.data.objects.new(name, data)
        collection.objects.link(obj)
        obj.location = position
        obj.rotation_euler = (Vector((0, 0, 0.85)) - obj.location).to_track_quat("-Z", "Y").to_euler()

    area("Key", (3.8, 3.6, 7.2), 1550, 5.0, (1.00, 0.94, 0.83))
    area("Fill", (-5.0, 2.0, 4.2), 1150, 5.0, (0.81, 0.90, 1.0))
    area("Rim", (-2.0, -4.2, 5.0), 1800, 4.0, (1.0, 0.92, 0.79))
    cameras = {}
    for name, position, target, scale in (
        ("front-three-quarter", (4.2, 6.65, 3.22), (0, -0.27, 1.02), 5.85),
        ("side", (20.0, -0.38, 2.59), (0, -0.38, 0.99), 5.62),
        ("rear-three-quarter", (-4.7, -6.0, 3.00), (0, -0.32, 0.99), 5.88),
    ):
        camera = bpy.data.cameras.new(name)
        camera.type = "ORTHO"
        camera.ortho_scale = scale
        obj = bpy.data.objects.new(name, camera)
        collection.objects.link(obj)
        obj.location = position
        obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()
        cameras[name] = obj
    return cameras


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=Path(__file__).resolve().parent)
    parser.add_argument("--renders", type=Path)
    parser.add_argument("--engine", choices=("eevee", "cycles"), default="eevee")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    args.output.mkdir(parents=True, exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1
    scene.render.image_settings.file_format = "PNG"
    scene.render.resolution_x, scene.render.resolution_y, scene.render.resolution_percentage = 1000, 660, 100
    scene.render.threads_mode, scene.render.threads = "FIXED", 4
    scene.render.engine = "BLENDER_EEVEE" if args.engine == "eevee" else "CYCLES"
    if args.engine == "cycles":
        scene.cycles.device, scene.cycles.samples, scene.cycles.use_denoising = "CPU", 16, True
    elif hasattr(scene.eevee, "taa_render_samples"):
        scene.eevee.taa_render_samples = 24
    scene.view_settings.view_transform = "AgX"
    scene.world = bpy.data.worlds.new("Studio Ambient")
    background = scene.world.node_tree.nodes.get("Background")
    background.inputs["Color"].default_value = (0.27, 0.32, 0.37, 1)
    background.inputs["Strength"].default_value = 0.35

    palette_specs = {
        "paint": ("Olive armour", (72, 80, 56), 0.24, 0.63),
        "panel": ("Olive fittings", (87, 91, 65), 0.28, 0.58),
        "cast": ("Olive cast steel", (71, 79, 60), 0.29, 0.63),
        "rivet": ("Rivets and fasteners", (88, 90, 70), 0.43, 0.52),
        "rim": ("Worn steel", (101, 102, 91), 0.60, 0.53),
        "track": ("Dark track steel", (65, 61, 53), 0.58, 0.64),
        "gun": ("Blued steel", (56, 62, 61), 0.71, 0.43),
        "dark": ("Recesses", (26, 28, 26), 0.08, 0.82),
        "oxide": ("Oxidised exhaust", (105, 72, 51), 0.41, 0.69),
    }
    palette = {key: material(*spec, cast=key == "cast") for key, spec in palette_specs.items()}
    asset = bpy.data.collections.new("Renault FT | R2")
    scene.collection.children.link(asset)
    model = Model(asset)
    root = model.add("Renault_FT_Char_Canon_Girod")
    root["variant"] = VARIANT
    root["units"] = "metres; Blender +Y forward, +Z up"
    root["status"] = "R2"
    chassis = hull(model, root, palette)
    turret(model, chassis, palette)
    tail(model, chassis, palette)
    suspension(model, root, palette)
    track_length = track_links(model, root, palette)
    low, _ = bounds(asset.objects)
    for child in root.children:
        child.location.z -= low[2]
    low, high = bounds(asset.objects)
    length, width, height = (high[1] - low[1], high[0] - low[0], high[2] - low[2])
    assert abs(length - 5.0) < 0.08 and abs(width - 1.74) < 0.005 and abs(height - 2.14) < 0.035, (
        length, width, height)
    assert sum(name.name.startswith("RoadWheel_") for name in asset.objects) == 18

    bpy.ops.object.select_all(action="DESELECT")
    for obj in asset.objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root
    export_fbx(asset, args.output / "renault-ft-preview.fbx")
    materials = [{"name": name, "srgb": list(rgb), "metallic": metal, "smoothness": round(1 - roughness, 4)}
                 for name, rgb, metal, roughness in palette_specs.values()]
    (args.output / "renault-ft-materials.json").write_text(json.dumps({"materials": materials}, indent=2) + "\n",
                                                         encoding="utf-8", newline="\n")

    presentation = bpy.data.collections.new("Studio | print only")
    scene.collection.children.link(presentation)
    cameras = studio(presentation, material("Backdrop", (100, 109, 111), 0.0, 0.88))
    scene.camera = cameras["front-three-quarter"]
    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    bpy.context.view_layer.objects.active = root
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == "VIEW_3D":
                area.spaces.active.region_3d.view_perspective = "CAMERA"
                area.spaces.active.overlay.show_extras = False
                area.spaces.active.shading.color_type = "MATERIAL"
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(args.output / "renault-ft-preview.blend"), compress=True)
    evaluated = bpy.context.evaluated_depsgraph_get()
    triangles = 0
    for obj in asset.objects:
        if obj.type == "MESH":
            mesh = obj.evaluated_get(evaluated).data
            mesh.calc_loop_triangles()
            triangles += len(mesh.loop_triangles)
    print(json.dumps({"variant": VARIANT, "bounds_m": [length, width, height], "triangles": triangles,
                      "mesh_objects": sum(obj.type == "MESH" for obj in asset.objects),
                      "track_m": track_length, "links_per_side": LINK_COUNT}, ensure_ascii=True), flush=True)
    if args.renders:
        args.renders.mkdir(parents=True, exist_ok=True)
        for name, camera in cameras.items():
            scene.camera = camera
            scene.render.filepath = str(args.renders / f"{name}.png")
            bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    main()
