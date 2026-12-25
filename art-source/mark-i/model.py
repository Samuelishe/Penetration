"""Оригинальная модель серийного Mark I Male, Blender 5.2.5."""

import argparse
from math import cos, sin, tau, radians
from pathlib import Path
import sys

import bpy
from mathutils import Vector

SOURCE = Path(__file__).resolve().parent
sys.path.insert(0, str(SOURCE.parent))
from vehicle_modeling import Geometry, Model, TrackLoop, X, Y, Z, bounds, export_fbx, line_rivets, material


def rounded_path(vertices, cut, subdivisions=12):
    vertices = list(map(Vector, vertices))
    path = []
    for i, corner in enumerate(vertices):
        entering = vertices[i - 1] - corner
        leaving = vertices[(i + 1) % len(vertices)] - corner
        radius = min(cut[i], entering.length * .46, leaving.length * .46)
        before = corner + entering.normalized() * radius
        after = corner + leaving.normalized() * radius
        for step in range(subdivisions + 1):
            t = step / subdivisions
            path.append(before.lerp(corner, t).lerp(corner.lerp(after, t), t))
    return path


def plate(model, parent, name, points, shift, mat, bevel=.007):
    geo = Geometry()
    geo.plate([Vector(point) for point in points], shift, mat)
    return model.add(name, parent, geometry=geo, bevel=bevel)


def seam(geo, first, last, outward, mat, spacing=.105, radius=.012):
    first, last = Vector(first), Vector(last)
    line_rivets(geo, first, last, max(2, round((last - first).length / spacing)), outward, mat, radius)


def rounded_rectangle(width, height, corner):
    return [(-width / 2 + corner, -height / 2), (width / 2 - corner, -height / 2),
            (width / 2, -height / 2 + corner), (width / 2, height / 2 - corner),
            (width / 2 - corner, height / 2), (-width / 2 + corner, height / 2),
            (-width / 2, height / 2 - corner), (-width / 2, -height / 2 + corner)]


def hull(model, root, m):
    section = [(-3.22, .37), (-2.87, 1.17), (-1.2, 2.14), (1.83, 2.18),
               (3.39, 1.65), (3.43, 1.08), (1.06, .39), (-1.48, .32)]
    side = 1.025
    names = ('RearLower', 'RearSlope', 'Roof', 'Glacis', 'Nose', 'FrontLower', 'Floor', 'FloorRear')
    fittings = Geometry()
    for index, ((y, z), name) in enumerate(zip(section, names)):
        ny, nz = section[(index + 1) % len(section)]
        edge = Vector((0, ny - y, nz - z))
        outward = X.cross(edge).normalized()
        points = [(-side, y, z), (side, y, z), (side, ny, nz), (-side, ny, nz)]
        plate(model, root, 'Armor_' + name, points, -outward * .046, m['paint'], .004)
        for x in (-.98, .98):
            line_rivets(fittings, Vector((x, y, z)).lerp(Vector((x, ny, nz)), .07),
                        Vector((x, y, z)).lerp(Vector((x, ny, nz)), .93),
                        max(4, round(edge.length / .105)), outward, m['rivet'])
        for t in (.06, .94):
            yy, zz = y + t * (ny - y), z + t * (nz - z)
            line_rivets(fittings, (-.90, yy, zz), (.90, yy, zz), 18, outward, m['rivet'])
    for sign, side_name in ((-1, 'L'), (1, 'R')):
        plate(model, root, 'Armor_HullSide_' + side_name,
              [(sign * side, y, z) for y, z in section], -sign * X * .048, m['paint'])

    # Отдельная клёпаная рубка с двумя откидными смотровыми щитками.
    front, rear = 2.135, 1.12
    cabin = Geometry()
    cabin.loft([[(-.855, rear, 2.095), (.855, rear, 2.095), (.855, front - .044, 1.999),
                 (-.855, front - .044, 1.999)],
                [(-.765, rear + .178, 2.455), (.765, rear + .178, 2.455), (.765, front, 2.414),
                 (-.765, front, 2.414)]], m['paint'])
    model.add('Armor_Cabin', root, geometry=cabin, bevel=.008)
    for x, side_name in ((-.408, 'L'), (.408, 'R')):
        visor = Geometry()
        plate_outline = rounded_rectangle(.470, .216, .062)
        visor.plate([(x + dx, front + .010, 2.215 + dz) for dx, dz in plate_outline], .020 * Y, m['dark'])
        cover = rounded_rectangle(.448, .151, .047)
        visor.plate([(x + dx, front + .041 - dz * .31, 2.250 + dz) for dx, dz in cover],
                    .026 * Y, m['paint'])
        visor.plate([(x + dx, front + .024, 2.160 + dz) for dx, dz in rounded_rectangle(.392, .060, .024)],
                    .028 * Y, m['paint'])
        for offset in (-.172, .172):
            visor.pin((x + offset - .035, front + .058, 2.334), (x + offset + .035, front + .058, 2.334),
                      .025, m['steel'], 10)
            visor.rivet((x + offset, front + .065, 2.274), Y, m['rivet'], .011)
        visor.pin((x - .232, front + .059, 2.334), (x + .232, front + .059, 2.334), .012, m['wear'])
        visor.tube([(x - .055, front + .071, 2.179), (x - .055, front + .115, 2.179),
                    (x + .052, front + .115, 2.179), (x + .052, front + .071, 2.179)], .011, m['steel'])
        model.add('Armor_Visor_' + side_name, root, geometry=visor, bevel=.003)
        lid = Geometry()
        lid_outline = rounded_rectangle(.603, .453, .038)
        lid.plate([(x + dx, 1.657 + dy, 2.471 - .053 * (dy + .226)) for dx, dy in lid_outline],
                  -.027 * Z, m['paint'])
        lid.pin((x - .301, 1.43, 2.468), (x + .301, 1.43, 2.468), .018, m['steel'], 10)
        lid.tube([(x - .097, 1.785, 2.466), (x - .095, 1.785, 2.511),
                  (x + .095, 1.785, 2.511), (x + .097, 1.785, 2.466)], .011, m['steel'])
        model.add('Armor_CabinHatch_' + side_name, root, geometry=lid, bevel=.004)
        for z in (2.06, 2.388):
            seam(fittings, (x - .33, front + .006, z), (x + .33, front + .006, z), Y, m['rivet'], .093)
    seam(fittings, (-.78, front + .025, 2.417), (.78, front + .025, 2.417), Y, m['rivet'], .089)
    fittings.beam((-.78, front + .011, 2.416), (.78, front + .011, 2.416), .048, .036, m['paint'], lateral=Y)
    hatch = Geometry()
    hatch.box((0, .42, 2.183), (.76, .66, .046), m['paint'])
    hatch.pin((-.4, .17, 2.214), (.4, .17, 2.214), .032, m['steel'])
    hatch.tube([(-.14, .62, 2.212), (-.14, .62, 2.266), (.14, .62, 2.266), (.14, .62, 2.212)],
               .015, m['steel'])
    model.add('Armor_RoofHatch', root, geometry=hatch, bevel=.005)
    for y in (-1.11, -.62, -.19, .80, 1.03):
        fittings.beam((-.977, y, 2.162), (.977, y, 2.162), .030, .028, m['paint'], lateral=Y)
        seam(fittings, (-.956, y - .036, 2.16), (.956, y - .036, 2.16), Z, m['rivet'], .125)
    for x in (-.54, .54):
        fittings.turn((x, -.26, 2.16), Z, [(0, .075), (.023, .075), (.028, .049)], m['steel'], 14)
        fittings.tube([(x, -.26, 2.17), (x, -.27, 2.25), (x, -.34, 2.30), (x, -.57, 2.30),
                       (x, -1.22, 2.275), (x, -1.49, 2.22), (x, -1.72, 2.13)], .048, m['oxide'], 14)
        for y in (-.58, -1.15):
            fittings.box((x, y, 2.173), (.16, .067, .036), m['paint'])
            fittings.pin((x, y + .026, 2.291), (x, y - .026, 2.291), .057, m['steel'])
        fittings.turn((x, -1.70, 2.135), -Y, [(0, .050), (.044, .052), (.048, .036), (.014, .033)],
                      m['oxide'], 16, cap=False)
        fittings.pin((x, -1.714, 2.135), (x, -1.717, 2.135), .035, m['dark'])
    for y in (-.44, -.94):
        fittings.box((0, y, 2.16), (.478, .282, .059), m['paint'])
        fittings.box((0, y, 2.192), (.379, .204, .009), m['dark'])
        for x in (-.158, -.093, -.031, .031, .093, .158):
            fittings.box((x, y, 2.205), (.024, .209, .015), m['steel'])
        seam(fittings, (-.214, y - .12, 2.191), (.214, y - .12, 2.191), Z, m['rivet'], .11)
    for x in (-.71, .71):
        fittings.turn((x, 2.15, 1.798), Y, [(0, .074), (.075, .068), (.092, .046)], m['steel'], 14)
    model.add('Hull_Fittings', root, geometry=fittings)


def machine_gun(geo, center, direction, m):
    p, axis = Vector(center), Vector(direction).normalized()
    geo.turn(p, axis, [(-.075, .091), (.016, .084), (.083, .045)], m['steel'], 14)
    geo.turn(p, axis, [(0, .038), (.26, .033), (.39, .020), (.43, .021)], m['gun'], 12)
    geo.pin(p + axis * .430, p + axis * .431, .013, m['dark'])


def sponson(model, root, sign, side, m):
    # Боковая стенка и передний скос образуют прямоугольный проём вокруг цапф.
    shape = [(1.035, -1.09), (1.55, -1.15), (1.873, -1.106), (2.049, -.925),
             (2.053, .255), (2.045, .421), (2.026, .600), (1.934, .868), (1.651, 1.079),
             (1.283, 1.113), (1.035, 1.073)]
    outline = [(x * sign, y) for x, y in shape]
    top, bottom = 2.066, .665
    opening_bottom, opening_top = 1.119, 1.793
    plate(model, root, 'Armor_SponsonRoof_' + side,
          [(x, y, top) for x, y in outline], -Z * .064, m['paint'])
    plate(model, root, 'Armor_SponsonFloor_' + side,
          [(x * .92, y - .006, .553) for x, y in outline], Z * .050, m['paint'])
    fittings = Geometry()
    for index, (x, y) in enumerate(outline):
        nx, ny = outline[(index + 1) % len(outline)]
        if index == len(outline) - 1:
            continue
        direction = Vector((nx - x, ny - y, 0))
        outward = direction.cross(Z).normalized() * sign
        aperture = 5 <= index <= 8
        bands = [(bottom, opening_bottom), (opening_top, top)] if aperture else [(bottom, top)]
        for band, (low, high) in enumerate(bands):
            plate(model, root, f'Armor_Sponson_{side}_{index}_{band}',
                  [(x, y, low), (nx, ny, low), (nx, ny, high), (x, y, high)], -outward * .062, m['paint'], .004)
            unit = direction.normalized() * min(.036, direction.length * .20)
            for z in (low + .037, high - .037):
                seam(fittings, Vector((x, y, z)) + unit, Vector((nx, ny, z)) - unit,
                     outward, m['rivet'], .076, .013)
            if direction.length > .21:
                for endpoint in (Vector((x, y, 0)) + unit, Vector((nx, ny, 0)) - unit):
                    seam(fittings, endpoint + Z * (low + .075), endpoint + Z * (high - .075), outward,
                         m['rivet'], .096)
            if aperture:
                lip = low if band else high
                fittings.beam(Vector((x, y, lip)) - outward * .048,
                              Vector((nx, ny, lip)) - outward * .048, .103, .023, m['steel'], lateral=Z)
        plate(model, root, f'Armor_Sponson_{side}_Lower_{index}',
              [(x * .92, y - .006, .553), (nx * .92, ny - .006, .553), (nx, ny, bottom), (x, y, bottom)],
              -outward * .043, m['paint'], .004)
        seam(fittings, (x * .963, y - .003, .616), (nx * .963, ny - .003, .616),
             outward, m['rivet'], .095)

    # Петли и крышка амбразуры пулемёта находятся на глухом заднем листе.
    mg = Vector((sign * 2.047, -.505, 1.553))
    outer = X * sign
    mount_plate = [(mg.x, mg.y + u, mg.z + v) for u, v in rounded_rectangle(.31, .270, .041)]
    fittings.plate(mount_plate, outer * .021, m['paint'])
    machine_gun(fittings, mg + outer * .022, (sign, -.15, 0), m)
    for y in (-.109, .109):
        fittings.rivet(mg + outer * .030 + Y * y + Z * .092, outer, m['rivet'], .013)
    fittings.pin(mg + outer * .028 + Vector((0, -.156, .146)),
                 mg + outer * .028 + Vector((0, .156, .146)), .021, m['steel'])
    step = Vector((sign * 1.89, -1.057, .74))
    fittings.beam(step + Y * -.166, step + Y * .020, .257, .055, m['steel'])
    fittings.beam(step + Y * -.145 - Z * .025, step + Y * -.056 + Z * .159, .041, .063, m['steel'])

    hatch = Geometry()
    rear = rounded_rectangle(.51, 1.19, .044)
    hatch.plate([(sign * 1.46 + u, -1.151, 1.33 + v) for u, v in rear], -Y * .031, m['paint'])
    seam(hatch, (sign * 1.66, -1.184, .805), (sign * 1.66, -1.184, 1.842), -Y, m['rivet'], .087)
    for z in (.875, 1.713):
        hatch.box((sign * 1.24, -1.185, z), (.113, .026, .184), m['paint'])
        hatch.pin((sign * 1.24, -1.208, z - .084), (sign * 1.24, -1.208, z + .084), .027, m['steel'])
    hatch.tube([(sign * 1.608, -1.185, 1.29), (sign * 1.608, -1.239, 1.29),
                (sign * 1.608, -1.239, 1.43), (sign * 1.608, -1.185, 1.43)], .013, m['steel'])
    model.add('Armor_SponsonDoor_' + side, root, geometry=hatch, bevel=.008)
    for x in (1.19, 1.51, 1.88):
        seam(fittings, (sign * x, -.92, top), (sign * x, .22, top), Z, m['rivet'], .115)
    for y in (-.93, .17):
        fittings.beam((sign * 1.195, y, top + .009), (sign * 1.846, y, top + .009),
                      .05, .032, m['paint'], lateral=Y)
    model.add('Sponson_Fittings_' + side, root, geometry=fittings)

    origin = Vector((1.625 * sign, .59, 1.445))
    yaw = model.add('Yaw_' + side, root, origin)
    shield = Geometry()
    # Почти вертикальный стальной щит утоплен за рамкой; у торцов он заходит под листы.
    shield.turn(origin, Z, [(-.379, .361), (-.365, .374), (.353, .374), (.367, .36)],
                m['shield'], 56)
    model.add('Armor_Shield_' + side, yaw, origin, shield)
    angle = radians(49)
    bore = Vector((sign * sin(angle), cos(angle), 0))
    barrel = Geometry()
    barrel.turn(origin, bore, [(.266, .114), (.37, .108), (.42, .098), (.433, .079),
                               (.659, .075), (.669, .070), (.697, .070), (.704, .057),
                               (.91, .052), (1.624, .0468), (1.648, .047),
                               (1.659, .041), (1.662, .031), (1.601, .029)],
                m['gun'], 24, cap=False)
    barrel.turn(origin, bore, [(.334, .127), (.391, .115), (.403, .103)], m['steel'], 24, cap=False)
    barrel.pin(origin + bore * 1.598, origin + bore * 1.602, .029, m['dark'], 20)
    gun = model.add('Gun_' + side, yaw, origin, barrel)
    model.add('Muzzle_' + side, gun, origin + bore * 1.665)


def running_gear(model, root, m):
    path = rounded_path([(-4.006, .237), (-3.789, .590), (-1.909, 1.986), (-.823, 2.286),
                         (1.642, 2.319), (3.785, 1.978), (4.039, 1.643), (3.868, 1.270),
                         (1.275, .224), (.366, .050), (-3.558, .050)],
                        [.31, .28, .38, .29, .43, .31, .32, .41, .34, .33, .32])
    track = TrackLoop(path, 88)
    shoe = Geometry()
    p = track.pitch / 2
    # Загибы штампованной пластины опираются на поперечный шарнир. Оси шарниров под краями трака.
    edge = [(-p + .006, -.026), (-p + .007, .006), (-p + .024, .024),
            (p - .022, .024), (p - .008, .012), (p - .006, -.023)]
    inner = [(-p + .006, -.032), (-p + .008, .020), (-p + .025, .029),
             (p - .020, .022), (p - .006, .013), (p - .004, -.031)]
    shoe.loft([[(x, y, z) for y, z in profile] for x, profile in
               ((-.255, edge), (-.216, inner), (.216, inner), (.255, edge))], m['track'])
    shoe.beam((-.231, -.048, .028), (.231, -.048, .028), .018, .012, m['wear'], lateral=Y)
    for sign in (-1, 1):
        x = sign * .191
        shoe.box((x, p - .019, -.034), (.084, .059, .040), m['track'])
        shoe.box((x + sign * .023, -p + .014, -.034), (.036, .061, .042), m['track'])
        shoe.pin((sign * .180, p - .002, -.033), (sign * .260, p - .002, -.033), .016, m['wear'], 8)
        for y in (-.051, .046):
            shoe.turn((x - sign * .068, y, .024), Z, [(0, .013), (.006, .011)], m['wear'], 6)
    mesh = shoe.mesh('Pressed track shoe', (0, 0, 0))
    for sign, side in ((-1, 'L'), (1, 'R')):
        x = sign * 1.32
        track.place(model, root, 'Track_' + side, x, mesh)
        track_guides(model, root, path, x, side, m)
        # Наружная рама повторяет рисунок гусеницы с отступом под звенья.
        center = Vector((-.1, 1.16))
        inset = [point.lerp(center, .055) for point in path]
        frame = Geometry()
        points = [(x + sign * .224, y, z) for y, z in inset]
        points.append((x + sign * .224, *center))
        frame.add(points, [(i, (i + 1) % len(inset), len(inset)) if sign < 0
                           else ((i + 1) % len(inset), i, len(inset)) for i in range(len(inset))], m['paint'])
        # Внутренняя щека несёт вторую направляющую. Она утоплена по ширине башмака,
        # а кромка приходит к основанию стальной направляющей, оставляя ход траку.
        inner_side = []
        for i, point in enumerate(path):
            tangent = (path[(i + 1) % len(path)] - path[i - 1]).normalized()
            inset_point = point - Vector((-tangent.y, tangent.x)) * .102
            inner_side.append((x - sign * .222, *inset_point))
        inner_side.append((x - sign * .222, *center))
        frame.add(inner_side, [((i + 1) % len(inset), i, len(inset)) if sign < 0
                               else (i, (i + 1) % len(inset), len(inset)) for i in range(len(inset))],
                  m['paint'])
        flange = []
        for point, inner in zip(path, inset):
            outer = point.lerp(center, .020)
            flange.extend(((x + sign * .225, *inner), (x + sign * .221, *outer)))
        loops = len(flange)
        quads = [(2 * i, 2 * i + 1, (2 * i + 3) % loops, (2 * i + 2) % loops) for i in range(len(path))]
        frame.add(flange, quads if sign < 0 else [tuple(reversed(face)) for face in quads], m['steel'])
        band = []
        for i, point in enumerate(path):
            tangent = (path[(i + 1) % len(path)] - path[i - 1]).normalized()
            y, z = point + Vector((-tangent.y, tangent.x)) * .005
            band.extend(((x - .233, y, z), (x + .233, y, z)))
        frame.add(band, [(2 * i, 2 * i + 1, (2 * i + 3) % len(band), (2 * i + 2) % len(band))
                         for i in range(len(path))], m['track'])
        model.add('Armor_TrackFrame_' + side, root, geometry=frame)
        detail = Geometry()
        last = 0
        for i, point in enumerate(inset):
            last += (point - inset[i - 1]).length
            if last < .105:
                continue
            y, z = point.lerp(center, .043)
            detail.rivet((x + sign * .227, y, z), X * sign, m['rivet'], .013)
            last = 0
        for y, low, high in [(-3.08, .32, 1.04), (-2.32, .27, 1.57), (-1.55, .24, 2.02),
                              (-.94, .23, 2.14), (-.24, .23, 2.16), (.64, .27, 2.17),
                              (1.47, .35, 2.15), (2.39, .71, 2.02), (3.1, 1.03, 1.87)]:
            detail.box((x + sign * .226, y, (low + high) / 2), (.016, .026, high - low), m['dark'])
            for offset in (-.042, .042):
                line_rivets(detail, (x + sign * .232, y + offset, low), (x + sign * .232, y + offset, high),
                            max(5, round((high - low) / .104)), X * sign, m['rivet'], .013)
        for y, z, radius in ((-3.49, .47, .14), (-2.46, .93, .086), (-1.46, 1.07, .117),
                             (-1.68, .84, .083)):
            pivot = Vector((x + sign * .231, y, z))
            detail.turn(pivot, sign * X, [(0, radius * 1.37), (.025, radius * 1.21),
                                         (.05, radius), (.073, radius * .9)], m['steel'], 16)
            for i in range(8):
                angle = tau * i / 8
                detail.rivet(pivot + Vector((sign * .062, radius * .70 * cos(angle), radius * .70 * sin(angle))),
                             X * sign, m['rivet'], .017)
        # Единая накладка крепления катков с группами осевых крышек, винтами и стыками.
        y_values = [-3.24, -2.67, -2.06, -1.44, -.80, -.19, .43, 1.06, 1.57, 2.07, 2.61, 3.06]
        z_values = [.237, .228, .225, .224, .227, .239, .265, .343, .438, .64, .851, 1.045]
        for i, ((y, z), (ny, nz)) in enumerate(zip(zip(y_values, z_values), zip(y_values[1:], z_values[1:]))):
            first = Vector((x + sign * .246, y + .018, z))
            last = Vector((x + sign * .246, ny - .018, nz))
            detail.beam(first, last, .166, .057, m['paint'], lateral=X)
            detail.beam(first + Z * -.070, last + Z * -.070, .042, .079, m['steel'], lateral=X)
            seam(detail, first + Z * .065 + X * sign * .027, last + Z * .065 + X * sign * .027,
                 X * sign, m['rivet'], .079, .010)
            for fraction in (.25, .72):
                point = first.lerp(last, fraction) + X * sign * .033 - Z * .006
                detail.turn(point, X * sign, [(0, .048), (.018, .048), (.031, .035)], m['steel'], 10)
                detail.pin(point + X * sign * .031, point + X * sign * .045, .024, m['wear'], 6)
            if i in (2, 5, 8):
                detail.box(last + Vector((sign * .039, -.014, .021)), (.057, .102, .257), m['paint'])
        # Натяжитель на носу под косой двухрядной накладкой.
        tangent = Vector((0, .846, .533))
        normal = X * sign
        center_plate = Vector((x + sign * .239, 3.465, 1.582))
        detail.box(center_plate, (.047, .474, .267), m['paint'],
                   (normal, tangent, normal.cross(tangent)))
        detail.tube([center_plate + normal * .039 - tangent * .18,
                     center_plate + normal * .116 - tangent * .186,
                     center_plate + normal * .112 + tangent * .158,
                     center_plate + normal * .040 + tangent * .179], .029, m['steel'], 10)
        detail.turn(center_plate, normal, [(0, .074), (.046, .074), (.095, .054)], m['wear'], 16)
        for lateral in (-.090, .090):
            u = normal.cross(tangent) * lateral
            seam(detail, center_plate + normal * .025 + u - tangent * .210,
                 center_plate + normal * .025 + u + tangent * .21, normal, m['rivet'], .118)
        # Круглая сервисная крышка и задний наружный смотровой щиток.
        panel = Vector((x + sign * .242, -2.63, .54))
        detail.box(panel, (.048, .373, .216), m['paint'])
        detail.beam(panel + Vector((sign * .031, -.169, .06)), panel + Vector((sign * .031, .167, .06)),
                    .045, .026, m['steel'], lateral=X)
        for y in (-.15, .15):
            for z in (-.076, .076):
                detail.rivet(panel + Vector((sign * .035, y, z)), X * sign, m['rivet'], .011)
        model.add('Track_Fittings_' + side, root, geometry=detail)


def track_guides(model, root, path, x, side, m):
    """Парные направляющие приближены к внутренней плоскости башмака по всему обводу."""
    guides = Geometry()
    outward = []
    for i, point in enumerate(path):
        tangent = (path[(i + 1) % len(path)] - path[i - 1]).normalized()
        outward.append(Vector((-tangent.y, tangent.x)))
    for rail in (-1, 1):
        rings = []
        for point, normal in zip(path, outward):
            inner = point - normal * .111
            bearing = point - normal * .036
            rings.append([(x + rail * .096, *inner), (x + rail * .238, *inner),
                          (x + rail * .238, *bearing), (x + rail * .096, *bearing)])
        for i, ring in enumerate(rings):
            next_ring = rings[(i + 1) % len(rings)]
            bottom = (path[i].y + path[(i + 1) % len(path)].y) * .5 < .48
            for face in range(4):
                after = (face + 1) % 4
                material_slot = m['wear'] if face == 2 else m['dust'] if bottom else m['steel']
                guides.add((ring[face], ring[after], next_ring[after], next_ring[face]),
                           ((3, 2, 1, 0),) if rail > 0 else ((0, 1, 2, 3),), material_slot)
    model.add('Track_Guide_' + side, root, geometry=guides)
    for name, y, z in (('Idler', 3.643, 1.623), ('Drive', -3.533, .348)):
        center = Vector((y, z))
        radius = min((point - center).length for point in path) - .038
        assert radius > .23, (name, radius)
        axle = Vector((x, y, z))
        wheel = Geometry()
        for rail in (-1, 1):
            rim = axle + X * rail * .172
            wheel.turn(rim, X, [(-.052, radius * .92), (-.045, radius),
                                 (.045, radius), (.052, radius * .92),
                                 (.045, radius * .79), (-.045, radius * .79),
                                 (-.052, radius * .92)], m['wear'], 40, cap=False)
            wheel.turn(rim, X, [(-.040, radius * .33), (-.028, radius * .77),
                                 (.028, radius * .77), (.043, radius * .34)], m['steel'], 36)
            for i in range(8):
                angle = tau * i / 8
                offset = Vector((0, cos(angle), sin(angle))) * radius * .65
                wheel.rivet(rim + offset + X * rail * .038, X * rail, m['rivet'], .015)
        wheel.turn(axle, X, [(-.218, .092), (-.157, .131), (.157, .131), (.218, .092)], m['steel'], 24)
        model.add('TrackWheel_' + name + '_' + side, root, axle, wheel)


def accessories(model, root, m):
    front = Geometry()
    machine_gun(front, (0, 2.168, 2.202), (0, 1, -.08), m)
    front.box((0, 2.165, 2.280), (.216, .049, .064), m['paint'])
    for x in (-.139, .139):
        front.rivet((x, 2.163, 2.282), Y, m['rivet'], .012)
    front.pin((-.22, 3.04, 1.71), (.22, 3.04, 1.71), .038, m['steel'])
    model.add('Bow_Fittings', root, geometry=front)
    tail = Geometry()
    for x in (-.57, .57):
        tail.beam((x * .77, -3.00, .68), (x, -4.99, .90), .131, .123, m['steel'])
        for z in (-.075, .075):
            tail.beam((x * .77, -3.00, .68 + z), (x, -4.95, .897 + z), .190, .039, m['steel'])
        tail.beam((x * 1.44, -3.15, .52), (x * 1.3, -4.47, .81), .094, .092, m['paint'])
        tail.box((x, -4.951, .908), (.264, .293, .242), m['steel'])
        for y in (-4.864, -5.056):
            tail.pin((x - .147, y, .932), (x + .147, y, .932), .028, m['wear'], 8)
        linkage = -1 if x < 0 else 1
        tail.pin((x, -3.39, .766), (x + linkage * .132, -4.679, .862), .024, m['wear'])
        for index in range(7):
            y = -3.27 - index * .105
            tail.beam((x * .80 - .107, y, .741), (x * .80 + .114, y - .055, .800), .065, .024,
                      m['steel'], lateral=Y)
    tail.turn((0, -4.99, .90), X, [(-1.03, .073), (-.71, .072), (-.58, .107), (.58, .107),
                                   (.71, .072), (1.03, .073)], m['steel'], 20)
    tail.beam((-.72, -3.78, .80), (.72, -3.78, .80), .134, .19, m['paint'], lateral=Y)
    tail.pin((0, -2.92, 1.28), (0, -3.55, 1.02), .092, m['steel'], 18)
    tail.pin((0, -3.49, 1.045), (0, -4.03, .82), .041, m['wear'], 16)
    tail.box((0, -4.42, .815), (.511, .655, .069), m['paint'])
    for x in (-.186, .186):
        seam(tail, (x, -4.684, .851), (x, -4.154, .851), Z, m['rivet'], .135, .017)
    for sign in (-1, 1):
        tail.tube([(sign * .082, -2.96, 1.221), (sign * .171, -3.079, 1.19),
                   (sign * .202, -3.263, 1.097), (sign * .135, -3.406, 1.06)],
                  .022, m['oxide'], 10)
    model.add('Steering_Tail', root, geometry=tail)
    for x, side in ((-.96, 'L'), (.96, 'R')):
        center = Vector((x, -4.99, .90))
        wheel = Geometry()
        wheel.turn(center, X, [(-.077, .606), (-.069, .633), (.069, .633), (.077, .606),
                               (.068, .574), (-.068, .574), (-.077, .606)], m['steel'], 56, cap=False)
        wheel.turn(center, X, [(-.065, .633), (-.050, .641), (.050, .641), (.065, .633)],
                   m['wear'], 56, cap=False)
        wheel.turn(center, X, [(-.154, .084), (-.143, .118), (-.104, .164), (.104, .164),
                               (.133, .129), (.153, .098)], m['steel'], 28)
        wheel.turn(center, X * (1 if x > 0 else -1), [(.146, .081), (.171, .078), (.181, .052)], m['wear'], 18)
        for i in range(12):
            a = i * tau / 12
            radial = Vector((0, cos(a), sin(a)))
            across = X.cross(radial)
            outline = [center + radial * r + across * offset for r, offset in
                       ((.109, -.044), (.28, -.024), (.49, -.020), (.595, -.032),
                        (.596, .033), (.42, .022), (.24, .031), (.109, .042))]
            wheel.plate([point - X * .022 for point in outline], X * .044, m['steel'])
            wheel.beam(center + radial * .19 + X * .024, center + radial * .535 + X * .024,
                       .031, .023, m['steel'], lateral=X)
            for normal in (X, -X):
                wheel.rivet(center + radial * .588 + normal * .067, normal, m['rivet'], .010)
                if i % 2 == 0:
                    wheel.rivet(center + radial * .118 + normal * .131, normal, m['wear'], .014)
        model.add('Tail_Wheel_' + side, root, center, wheel)
    cage = Geometry()
    frames = (-1.82, -.72, .63, 1.92)
    eaves, ridge = 2.438, 2.838
    for y in frames:
        for x in (-.992, .992):
            mount_z = 2.115 - .37 * max(0, -1.20 - y)
            cage.box((x, y, mount_z), (.147, .126, .037), m['paint'])
            cage.beam((x, y, mount_z), (x, y, eaves), .044, .048, m['steel'], lateral=Y)
            cage.beam((x, y, eaves), (0, y, ridge), .048, .041, m['steel'])
            gusset = [(x, y - .024, eaves), (x * .845, y - .024, eaves + .056), (x, y - .024, eaves - .123)]
            cage.plate(gusset, .044 * Y, m['steel'])
            cage.rivet((x, y - .033, eaves - .043), -Y, m['rivet'], .011)
    for x, z in ((-.992, eaves), (0, ridge), (.992, eaves)):
        cage.beam((x, frames[0], z), (x, frames[-1], z), .045, .049, m['steel'])
    for section, (first, second) in enumerate(zip(frames, frames[1:])):
        for sign in (-1, 1):
            start, end = (first, second) if section != 1 else (second, first)
            cage.beam((sign * .992, start, eaves - .018), (0, end, ridge - .018), .027, .023, m['steel'])
            if section == 1:
                cage.pin((sign * .992, end, eaves - .024), (0, start, ridge - .024), .011, m['steel'], 8)
    for index in range(1, 51):
        y = frames[0] + index * (frames[-1] - frames[0]) / 51
        for x in (-.992, .992):
            cage.pin((x, y, eaves + .008), (0, y, ridge + .008), .0028, m['dark'], 4)
    for index in range(1, 17):
        x = index * .058
        z = ridge + .008 - (ridge - eaves) * x / .992
        for sign in (-1, 1):
            cage.pin((x * sign, frames[0], z), (x * sign, frames[-1], z), .0028, m['dark'], 4)
    model.add('Grenade_Screen', root, geometry=cage)


def markings(model, root, m):
    """Небольшой номер экипажа на носовой раме. Независимый слой выбранной окраски."""
    marks = Geometry()
    glyphs = [
        [(.075, .17), (.022, .17), (0, .143), (0, .041), (.019, .012), (.073, .012)],
        [(.103, .015), (.114, .015)],
        [(.148, .139), (.177, .168), (.177, .011)],
        [(.282, .17), (.223, .17), (.217, .091), (.267, .091), (.285, .066), (.285, .031),
         (.267, .011), (.221, .011)],
    ]
    for sign in (-1, 1):
        for glyph in glyphs:
            for (u, v), (next_u, next_v) in zip(glyph, glyph[1:]):
                # Номер читается спереди назад на правой раме, слева компенсируется зеркало.
                a = Vector((sign * 1.559, 3.270 + sign * (u - .144), 1.777 + v * .84))
                b = Vector((sign * 1.559, 3.270 + sign * (next_u - .144), 1.777 + next_v * .84))
                marks.beam(a, b, .002, .014, m['stencil'], lateral=X)
    return model.add('Finish_Stencil', root, geometry=marks)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--renders', type=Path)
    parser.add_argument('--finish', choices=('Service', 'Grey', 'Solomon'), default='Service')
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [])
    if args.renders:
        args.renders = args.renders.resolve()
    output = SOURCE.parents[1] / 'Assets/Penetration/Art/Vehicles/MarkI'
    output.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1
    m = {key: material(name, rgb, metal, rough) for key, (name, rgb, metal, rough) in {
        'paint': ('MarkI_Paint', (101, 95, 73), .08, .66),
        'rivet': ('MarkI_Rivets', (104, 99, 82), .33, .63),
        'track': ('MarkI_Track', (67, 63, 57), .48, .74),
        'wear': ('MarkI_Wear', (120, 112, 104), .73, .47),
        'steel': ('MarkI_Steel', (81, 79, 70), .67, .56),
        'shield': ('MarkI_Shield', (105, 103, 92), .75, .49),
        'gun': ('MarkI_Gun', (75, 78, 75), .74, .47),
        'dark': ('MarkI_Dark', (34, 34, 29), .08, .84),
        'dust': ('MarkI_Dust', (84, 71, 55), .38, .83),
        'oxide': ('MarkI_Exhaust', (92, 67, 47), .44, .81),
        'stencil': ('MarkI_Stencil', (174, 166, 137), .06, .78),
    }.items()}
    asset = bpy.data.collections.new('Mark I Male | Somme 1916')
    scene.collection.children.link(asset)
    model = Model(asset)
    root = model.add('Mark_I_Male_1916')
    hull(model, root, m)
    sponson(model, root, -1, 'L', m)
    sponson(model, root, 1, 'R', m)
    running_gear(model, root, m)
    accessories(model, root, m)
    stencil = markings(model, root, m)
    validate_sponsons(asset)
    print('Visual bounds (Blender axes)', bounds(asset.objects), flush=True)
    for obj in asset.objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root
    export_fbx(asset, output / 'MarkI.fbx')
    for obj in asset.objects:
        obj.select_set(False)
    attach_maps(m, output / 'Textures', args.finish)
    stencil.hide_render = args.finish != 'Solomon'
    stencil.hide_set(stencil.hide_render)
    root.select_set(True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / 'MarkI.blend'), compress=True)
    if args.renders:
        render(scene, args.renders)


def validate_sponsons(asset):
    bpy.context.view_layer.update()
    for sign, name in ((-1, 'L'), (1, 'R')):
        pivot = asset.objects['Gun_' + name].matrix_world.translation
        assert (pivot - Vector((sign * 1.625, .59, 1.445))).length < .001
        parts = [obj for obj in asset.objects if obj.name.startswith('Armor_Sponson_' + name + '_')]
        for yaw in (3.2, 21, 49, 73, 94.8):
            for elevation in (-11.9, 0, 19.9):
                pitch = radians(elevation)
                direction = Vector((sign * sin(radians(yaw)) * cos(pitch),
                                    cos(radians(yaw)) * cos(pitch), sin(pitch)))
                for part in parts:
                    inverse = part.matrix_world.inverted()
                    source = inverse @ pivot
                    local_direction = inverse.to_3x3() @ direction
                    assert not part.ray_cast(source, local_direction, distance=1.662)[0], (
                        name, yaw, elevation, part.name)
    print('Sponson apertures: 30 checked barrel axes, including travel limits', flush=True)


def attach_maps(palette, path, finish):
    if not (path / 'Service.png').exists():
        return
    for n in ('Service', 'Grey', 'Solomon'):
        bpy.data.images.load(str(path / (n + '.png')), check_existing=True).pack()
    for key, mat in palette.items():
        is_paint = key == 'paint'
        maps = (finish if is_paint else 'Steel', 'PaintMS' if is_paint else 'SteelMS', 'Relief')
        nodes, links = mat.node_tree.nodes, mat.node_tree.links
        shader = nodes.get('Principled BSDF')
        color, packed, normal = [nodes.new('ShaderNodeTexImage') for _ in maps]
        for node, name in zip((color, packed, normal), maps):
            node.image = bpy.data.images.load(str(path / (name + '.png')), check_existing=True)
            if node != color:
                node.image.colorspace_settings.name = 'Non-Color'
            node.image.pack()
        if is_paint:
            links.new(color.outputs['Color'], shader.inputs['Base Color'])
        else:
            tint = nodes.new('ShaderNodeMixRGB')
            tint.blend_type = 'MULTIPLY'
            tint.inputs[0].default_value = .75
            tint.inputs[1].default_value = mat.diffuse_color
            links.new(color.outputs['Color'], tint.inputs[2])
            links.new(tint.outputs[0], shader.inputs['Base Color'])
        separate = nodes.new('ShaderNodeSeparateColor')
        links.new(packed.outputs['Color'], separate.inputs[0])
        links.new(separate.outputs[0], shader.inputs['Metallic'])
        invert = nodes.new('ShaderNodeInvert')
        links.new(packed.outputs['Alpha'], invert.inputs['Color'])
        links.new(invert.outputs[0], shader.inputs['Roughness'])
        normals = nodes.new('ShaderNodeNormalMap')
        normals.inputs['Strength'].default_value = .23 if is_paint else .42
        links.new(normal.outputs['Color'], normals.inputs['Color'])
        links.new(normals.outputs[0], shader.inputs['Normal'])


def render(scene, output, only=None):
    output.mkdir(parents=True, exist_ok=True)
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 12
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 1152, 720
    scene.world = bpy.data.worlds.new('Studio')
    scene.world.node_tree.nodes['Background'].inputs['Color'].default_value = (.31, .37, .44, 1)
    scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value = .42
    bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0, -.017))
    bpy.context.object.data.materials.append(material('Studio floor', (115, 114, 104), 0, .82))
    key_data = bpy.data.lights.new('Overcast sun', 'AREA')
    key_data.energy = 2600
    key_data.shape = 'DISK'
    key_data.size = 7
    key = bpy.data.objects.new('Overcast sun', key_data)
    scene.collection.objects.link(key)
    key.location = (2, 4, 9)
    key.rotation_euler = (-key.location).to_track_quat('-Z', 'Y').to_euler()
    camera_data = bpy.data.cameras.new('Review')
    camera_data.type = 'ORTHO'
    camera_data.ortho_scale = 10.7
    camera = bpy.data.objects.new('Review', camera_data)
    scene.collection.objects.link(camera)
    scene.camera = camera
    center = (0, -.59, 1.18)
    views = [('front', (0, 12, 2.89), center, 7.0), ('quarter', (8, 7, 5), center, 10.7),
             ('side', (12, -.59, 1.18), center, 10.7), ('rear', (-3, -11, 3.65), center, 8.5),
             ('roof', (0, -.59, 13), center, 16.8),
             ('sponson', (7, 5, 3.4), (1.79, .22, 1.45), 4.35),
             ('running-gear', (6.6, 2.6, 1.67), (1.38, 1.98, .79), 5.1)]
    for name, position, target, zoom in views:
        if only is not None and name not in only:
            continue
        camera.location = position
        camera_data.ortho_scale = zoom
        camera.rotation_euler = (Vector(target) - camera.location).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = str(output / (name + '.png'))
        bpy.ops.render.render(write_still=True)


if __name__ == '__main__':
    main()
