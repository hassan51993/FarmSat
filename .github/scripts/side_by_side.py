"""Prints two PNG maps of the same field side by side as text, to check by eye that the radar lands on the field.

Usage: side_by_side.py a.png b.png. Each cell shows how green the pixel is: ' ' none, '.' a little, '+' more, '#' most.
"""
import struct, sys, zlib

def read_png(path):
    data = open(path, "rb").read()
    pos, chunks = 8, []
    w = h = 0
    while pos < len(data):
        n = struct.unpack(">I", data[pos:pos + 4])[0]
        kind = data[pos + 4:pos + 8]
        body = data[pos + 8:pos + 8 + n]
        if kind == b"IHDR": w, h = struct.unpack(">II", body[:8])
        if kind == b"IDAT": chunks.append(body)
        pos += 12 + n
    raw = zlib.decompress(b"".join(chunks))
    stride, bpp = w * 4, 4
    rows, prev = [], bytearray(stride)
    for y in range(h):
        f = raw[y * (stride + 1)]
        line = bytearray(raw[y * (stride + 1) + 1:(y + 1) * (stride + 1)])
        for x in range(stride):
            a = line[x - bpp] if x >= bpp else 0
            b = prev[x]
            c = prev[x - bpp] if x >= bpp else 0
            if f == 1: line[x] = (line[x] + a) & 255
            elif f == 2: line[x] = (line[x] + b) & 255
            elif f == 3: line[x] = (line[x] + (a + b) // 2) & 255
            elif f == 4:
                p = a + b - c; pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                line[x] = (line[x] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        rows.append(bytes(line)); prev = line
    return w, h, rows

def cells(path, size=28):
    w, h, rows = read_png(path)
    out = []
    for cy in range(size):
        s = ""
        for cx in range(size):
            x, y = min(w - 1, cx * w // size), min(h - 1, cy * h // size)
            r, g, b, a = rows[y][x * 4:x * 4 + 4]
            if a == 0: s += " "; continue
            green = g - max(r, b)
            s += "#" if green > 60 else "+" if green > 25 else "." if green > 0 else "-"
        out.append(s)
    return out

a, b = cells(sys.argv[1]), cells(sys.argv[2])
print(f"{sys.argv[1]:<30}{sys.argv[2]}")
for l, r in zip(a, b): print(f"{l}  |  {r}")
