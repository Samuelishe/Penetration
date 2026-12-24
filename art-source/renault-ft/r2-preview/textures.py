"""Создаёт собственные карты краски и стали Renault FT без исходных фотографий."""

import argparse
import math
from pathlib import Path
import random
import struct
import zlib


def save_png(destination, width, height, channels, pixels):
    def chunk(name, data):
        block = name + data
        return struct.pack(">I", len(data)) + block + struct.pack(">I", zlib.crc32(block))

    rows = b"".join(b"\0" + bytes(pixels[i:i + width * channels])
                    for i in range(0, len(pixels), width * channels))
    header = struct.pack(">IIBBBBB", width, height, 8, 2 if channels == 3 else 6, 0, 0, 0)
    destination.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
                            + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


def tile_noise(size, rng):
    lattice = [rng.random() for _ in range(size * size)]

    def sample(u, v):
        x, y = (u % 1) * size, (v % 1) * size
        ix, iy = int(x), int(y)
        a, b = x - ix, y - iy
        a, b = a * a * (3 - 2 * a), b * b * (3 - 2 * b)
        x1, y1 = (ix + 1) % size, (iy + 1) % size
        first = lattice[iy * size + ix] * (1 - a) + lattice[iy * size + x1] * a
        second = lattice[y1 * size + ix] * (1 - a) + lattice[y1 * size + x1] * a
        return first * (1 - b) + second * b

    return sample


def byte(x):
    return max(0, min(255, round(x)))


def generate(output, size):
    rng = random.Random(73523)
    broad, grain, grit = (tile_noise(n, rng) for n in (8, 61, 135))
    skins = {
        "Olive": [(100, 109, 77)],
        "TwoTone": [(82, 104, 65), (152, 126, 79)],
        "ThreeTone": [(77, 98, 64), (155, 135, 83), (115, 79, 60)],
    }
    maps = {name: (3, bytearray()) for name in skins}
    maps.update({name: (4 if name.endswith("Metallic") else 3, bytearray()) for name in
                 ("Steel", "PaintMetallic", "SteelMetallic", "SurfaceNormal", "SurfaceOcclusion")})

    def elevation(u, v):
        return .70 * grain(u, v) + .30 * grit(u, v)

    for row in range(size):
        v = row / size
        for column in range(size):
            u = column / size
            mineral, micro = broad(u, v), elevation(u, v)
            waves = math.sin(math.tau * (u + .47 * math.sin(math.tau * v)))
            pattern = waves + .60 * math.cos(math.tau * (u + v)) + .56 * (mineral - .5)
            worn = max(0., (grain(u + .18, v + .21) - .83) * 3)
            shade = 13 * (mineral - .5) + 10 * (micro - .5) - 7 * max(0., 1 - v * 4)
            for name, palette in skins.items():
                index = 0 if len(palette) == 1 else int(pattern > .05)
                if len(palette) == 3 and pattern < -.62:
                    index = 2
                colour = palette[index]
                maps[name][1].extend(byte(value + shade + worn * 20) for value in colour)

            maps["Steel"][1].extend(byte(value + shade * 1.5 + worn * 28) for value in (181, 175, 164))
            for name, metallic, smoothness in (("PaintMetallic", 28, 105), ("SteelMetallic", 168, 117)):
                maps[name][1].extend((byte(metallic + worn * 72), 0, 0,
                                      byte(smoothness + 26 * (micro - .5) + 35 * worn)))
            dx = (elevation(u - 1 / size, v) - elevation(u + 1 / size, v)) * .27
            dy = (elevation(u, v - 1 / size) - elevation(u, v + 1 / size)) * .27
            nz = 1 / math.sqrt(dx * dx + dy * dy + 1)
            maps["SurfaceNormal"][1].extend(byte(127.5 * (1 + value * nz)) for value in (dx, dy, 1))
            ao = byte(249 - 26 * max(0., .55 - mineral) - 25 * max(0., .40 - micro))
            maps["SurfaceOcclusion"][1].extend((ao, ao, ao))

    output.mkdir(parents=True, exist_ok=True)
    for name, (channels, pixels) in maps.items():
        save_png(output / f"{name}.png", size, size, channels, pixels)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    root = Path(__file__).resolve().parents[3]
    parser.add_argument("--output", type=Path, default=root / "Assets/Penetration/Art/Vehicles/RenaultFT/Textures")
    args = parser.parse_args()
    generate(args.output, 512)
