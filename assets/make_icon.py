"""Create the original, NASA-free icon used by the app and installer."""
import struct
import zlib
from pathlib import Path

size = 64
pixels = []
for y in range(size):
    row = bytearray()
    for x in range(size):
        dx, dy = x - 31.5, y - 31.5
        radius = (dx * dx + dy * dy) ** 0.5
        color = (15, 29, 61, 255)
        if 25 < radius < 28:
            color = (83, 171, 230, 255)
        if (abs(dx) < 2 and abs(dy) < 17) or (abs(dy) < 2 and abs(dx) < 17):
            color = (246, 248, 255, 255)
        if abs(dx) + abs(dy) < 12:
            color = (246, 248, 255, 255)
        if (x - 16) ** 2 + (y - 14) ** 2 < 5 or (x - 48) ** 2 + (y - 47) ** 2 < 4:
            color = (255, 211, 125, 255)
        row.extend(color)
    pixels.append(b"\0" + row)

def chunk(kind, data):
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

png = (b"\x89PNG\r\n\x1a\n" +
       chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)) +
       chunk(b"IDAT", zlib.compress(b"".join(pixels))) + chunk(b"IEND", b""))
ico = struct.pack("<HHH", 0, 1, 1) + struct.pack("<BBBBHHII", size, size, 0, 0, 1, 32, len(png), 22) + png
Path(__file__).with_name("apod-wallpaper.ico").write_bytes(ico)
