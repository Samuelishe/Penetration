"""Воспроизводимые карты брони и стали. Фотографии в карты не входят."""

from importlib.util import module_from_spec, spec_from_file_location
from math import sin, tau, sqrt
from pathlib import Path
from random import Random

SOURCE = Path(__file__).resolve().parent
spec = spec_from_file_location('vehicle_png', SOURCE.parent / 'renault-ft/r2-preview/textures.py')
png = module_from_spec(spec)
spec.loader.exec_module(png)


def generate(directory, size=512):
    directory.mkdir(parents=True, exist_ok=True)
    noise = Random(191609)
    coarse, fields, smudges, streak, chip, pitting = (png.tile_noise(scale, noise) for scale in (7, 15, 23, 37, 79, 167))
    palettes = {
        'Service': [(110, 103, 80)],
        'Grey': [(112, 120, 116)],
        'Solomon': [(143, 123, 82), (84, 90, 70), (112, 82, 65), (72, 68, 59)],
    }
    maps = {name: (3, bytearray()) for name in (*palettes, 'Steel', 'Relief', 'Occlusion')}
    maps.update({name: (4, bytearray()) for name in ('PaintMS', 'SteelMS')})

    def height(u, v):
        return .70 * pitting(u, v) + .30 * chip(u, v)

    for y in range(size):
        v = y / size
        for x in range(size):
            u = x / size
            mineral = coarse(u, v) - .5
            smoke = fields(u, v)
            fine = height(u, v)
            drips = max(0., streak(u, v * .55) - .72) * max(0., smoke - .32) * 1.6
            loss = max(0., chip(u, v) - .88) * 4.8 * max(.08, pitting(u, v))
            grime = max(0., .67 * smudges(u + mineral * .06, v) + .33 * smoke - .58)
            dust = max(0., smoke + .45 * mineral - .42) * (.97 - .42 * (v % 1))
            worn = 10 * mineral + 3 * (fine - .5) - 13 * drips - 36 * grime
            pattern = sin(tau * (u + .27 * sin(tau * v))) + .52 * sin(tau * (v - u)) + 1.2 * mineral
            zone = 0 if pattern > .16 else 1 if pattern > -.48 else 2
            if abs(pattern - .16) < .018 or abs(pattern + .48) < .020:
                zone = 3
            for name, palette in palettes.items():
                base = palette[0 if len(palette) == 1 else zone]
                maps[name][1].extend(png.byte(channel + worn + dust * delta + loss * (153 - channel))
                                      for channel, delta in zip(base, (33, 25, 14)))
            maps['Steel'][1].extend(png.byte(channel + worn * 1.4 + dust * delta + loss * 60)
                                    for channel, delta in zip((173, 169, 157), (17, 10, 3)))
            maps['PaintMS'][1].extend((png.byte(13 + loss * 206), 0, 0,
                                      png.byte(92 + mineral * 35 + (fine - .5) * 17 - dust * 53 + loss * 128)))
            maps['SteelMS'][1].extend((png.byte(196 - dust * 78 + loss * 103), 0, 0,
                                      png.byte(117 + mineral * 23 + (fine - .5) * 24 - dust * 63 + loss * 91)))
            dx = (height(u - 1 / size, v) - height(u + 1 / size, v)) * .15
            dy = (height(u, v - 1 / size) - height(u, v + 1 / size)) * .15
            nz = 1 / sqrt(1 + dx * dx + dy * dy)
            maps['Relief'][1].extend(png.byte(127.5 * (1 + component * nz)) for component in (dx, dy, 1))
            ao = png.byte(251 - 29 * drips - 15 * max(0, .52 - fine) - 18 * dust - 22 * grime)
            maps['Occlusion'][1].extend((ao, ao, ao))
    for name, (channels, pixels) in maps.items():
        png.save_png(directory / (name + '.png'), size, size, channels, pixels)


if __name__ == '__main__':
    generate(SOURCE.parents[1] / 'Assets/Penetration/Art/Vehicles/MarkI/Textures')
