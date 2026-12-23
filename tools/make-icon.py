"""Draws the app icon (a charge ring on a dark rounded square) as a 1024px PNG using only the standard library."""
import math, struct, sys, zlib

SIZE = 1024
SS = 3  # supersampling per axis

def smooth(edge0, edge1, x):
    t = max(0.0, min(1.0, (x - edge0) / (edge1 - edge0)))
    return t * t * (3 - 2 * t)

def pixel(px, py):
    cx = cy = SIZE / 2
    # rounded square mask
    half, rad = SIZE * 0.44, SIZE * 0.2
    dx, dy = abs(px - cx) - (half - rad), abs(py - cy) - (half - rad)
    d = math.hypot(max(dx, 0), max(dy, 0)) + min(max(dx, dy), 0) - rad
    mask = 1 - smooth(-1.5, 1.5, d)
    if mask <= 0:
        return (0, 0, 0, 0)
    # background gradient
    t = py / SIZE
    bg = (15 + 10 * t, 19 + 12 * t, 24 + 16 * t)
    # ring
    r = math.hypot(px - cx, py - cy)
    ang = (math.degrees(math.atan2(py - cy, px - cx)) - 135) % 360
    ring_r, ring_w = SIZE * 0.27, SIZE * 0.07
    on_ring = 1 - smooth(ring_w - 1.5, ring_w + 1.5, abs(r - ring_r))
    in_track = ang <= 270
    col = bg
    if on_ring and in_track:
        value = ang <= 270 * 0.72
        target = (61, 220, 151) if value else (46, 56, 68)
        col = tuple(bg[i] * (1 - on_ring) + target[i] * on_ring for i in range(3))
    # round end caps of the value arc
    for a_deg in (0, 270 * 0.72):
        a = math.radians(a_deg + 135)
        ex, ey = cx + ring_r * math.cos(a), cy + ring_r * math.sin(a)
        cap = 1 - smooth(ring_w - 1.5, ring_w + 1.5, math.hypot(px - ex, py - ey))
        target = (61, 220, 151)
        col = tuple(col[i] * (1 - cap) + target[i] * cap for i in range(3))
    # bolt
    bolt = [(0.53, 0.40), (0.45, 0.52), (0.505, 0.52), (0.47, 0.64), (0.56, 0.50), (0.50, 0.50)]
    pts = [(cx + (x - 0.5) * SIZE * 1.0, cy + (y - 0.5) * SIZE * 1.0) for x, y in bolt]
    if inside(pts, px, py):
        col = (232, 236, 241)
    return (col[0], col[1], col[2], 255 * mask)

def inside(poly, x, y):
    c = False
    j = len(poly) - 1
    for i in range(len(poly)):
        xi, yi = poly[i]; xj, yj = poly[j]
        if (yi > y) != (yj > y) and x < (xj - xi) * (y - yi) / (yj - yi) + xi:
            c = not c
        j = i
    return c

def render(path):
    rows = []
    for y in range(SIZE):
        row = bytearray([0])
        for x in range(SIZE):
            acc = [0.0, 0.0, 0.0, 0.0]
            for sy in range(SS):
                for sx in range(SS):
                    p = pixel(x + (sx + 0.5) / SS, y + (sy + 0.5) / SS)
                    a = p[3] / 255
                    acc[0] += p[0] * a; acc[1] += p[1] * a; acc[2] += p[2] * a; acc[3] += a
            n = SS * SS
            a = acc[3] / n
            if a > 0:
                row += bytes((int(acc[0] / acc[3]), int(acc[1] / acc[3]), int(acc[2] / acc[3]), int(a * 255)))
            else:
                row += bytes((0, 0, 0, 0))
        rows.append(bytes(row))
    raw = b"".join(rows)
    def chunk(tag, data):
        c = struct.pack(">I", len(data)) + tag + data
        return c + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", SIZE, SIZE, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")
    open(path, "wb").write(png)

if __name__ == "__main__":
    render(sys.argv[1])
