"""Generate the original star artwork used by the Inno Setup wizard."""

import math
import random
import struct
from pathlib import Path


def write_art(name, width, height):
    rng = random.Random(217)
    stars = [(rng.random(), rng.random(), rng.uniform(0.35, 1))
             for _ in range(90 if height > width else 20)]
    stride = (width * 3 + 3) & ~3
    pixels = bytearray(stride * height)
    for y in range(height):
        py = y / height
        for x in range(width):
            px = x / width
            glow = math.exp(-((px - 0.58) ** 2 + (py - 0.46) ** 2) * 7)
            dx = abs(px - 0.5)
            dy = abs(py - 0.43) * height / width
            ring = abs(math.hypot(dx, dy) - 0.29) < 0.004
            color = (int(8 + 18 * glow), int(19 + 40 * glow), int(40 + 63 * glow))
            if ring:
                color = (49, 106, 158)
            if dx + dy * 0.7 < 0.07 or dx * 0.7 + dy < 0.07:
                color = (230, 245, 255)
            elif dx < 0.006 and dy < 0.24 or dy < 0.006 and dx < 0.19:
                color = (143, 207, 255)
            offset = (height - 1 - y) * stride + x * 3
            pixels[offset:offset + 3] = bytes(reversed(color))

    for px, py, brightness in stars:
        x, y = int(px * width), int(py * height)
        shade = 0.55 + brightness * 0.45
        color = (int(175 * shade), int(211 * shade), int(246 * shade))
        radius = max(1, round(width / 230)) if brightness > 0.78 else 0
        for dy in range(-radius, radius + 1):
            for dx in range(-radius, radius + 1):
                if abs(dx) + abs(dy) <= radius and 0 <= x + dx < width and 0 <= y + dy < height:
                    offset = (height - 1 - y - dy) * stride + (x + dx) * 3
                    pixels[offset:offset + 3] = bytes(reversed(color))

    file_header = struct.pack("<2sIHHI", b"BM", 54 + len(pixels), 0, 0, 54)
    info_header = struct.pack("<IiiHHIIiiII", 40, width, height, 1, 24, 0,
                              len(pixels), 0, 0, 0, 0)
    Path(__file__).with_name(name).write_bytes(file_header + info_header + pixels)


if __name__ == "__main__":
    write_art("setup-stars.bmp", 492, 942)
    write_art("setup-stars-small.bmp", 160, 160)
