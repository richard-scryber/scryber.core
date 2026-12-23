# Writes a corpus of PNGs covering every colour type and bit depth, palettes with tRNS, colour-key tRNS,
# interlaced (Adam7) and 16-bit, with rows cycling through all five filter types.
import zlib, struct, sys, os, math
out = sys.argv[1]
def chunk(t, d): return struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d) & 0xffffffff)
CH = {0:1, 2:3, 3:1, 4:2, 6:4}
def pack_row(samples, depth):
    if depth == 8: return bytes(samples)
    if depth == 16: return b''.join(struct.pack('>H', s) for s in samples)
    per = 8 // depth; out = bytearray(); acc = 0; n = 0
    for s in samples:
        acc = (acc << depth) | s; n += 1
        if n == per: out.append(acc); acc = 0; n = 0
    if n: out.append(acc << (depth * (per - n)))
    return bytes(out)
def paeth(a, b, c):
    p = a + b - c; pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
    return a if pa <= pb and pa <= pc else (b if pb <= pc else c)
def filt(raw, prev, ft, bpp):
    o = bytearray()
    for i, x in enumerate(raw):
        a = raw[i - bpp] if i >= bpp else 0; b = prev[i] if prev else 0; c = prev[i - bpp] if prev and i >= bpp else 0
        o.append((x - [0, a, b, (a + b) // 2, paeth(a, b, c)][ft]) & 0xff)
    return bytes([ft]) + bytes(o)
def encode(rows, ct, depth):
    bpp = max(1, (CH[ct] * depth) // 8); data = b''; prev = None
    for y, r in enumerate(rows):
        raw = pack_row(r, depth); data += filt(raw, prev, y % 5, bpp); prev = raw
    return data
ADAM7 = [(0,0,8,8),(4,0,8,8),(0,4,4,8),(2,0,4,4),(0,2,2,4),(1,0,2,2),(0,1,1,2)]
def png(name, w, h, ct, depth, pixel, plte=None, trns=None, interlace=False, phys=None):
    ihdr = struct.pack('>IIBBBBB', w, h, depth, ct, 0, 0, 1 if interlace else 0)
    if interlace:
        data = b''
        for (x0, y0, dx, dy) in ADAM7:
            rows = [[s for x in range(x0, w, dx) for s in pixel(x, y)] for y in range(y0, h, dy)]
            if rows and rows[0]: data += encode(rows, ct, depth)
    else:
        data = encode([[s for x in range(w) for s in pixel(x, y)] for y in range(h)], ct, depth)
    b = b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', ihdr)
    if phys: b += chunk(b'pHYs', struct.pack('>IIB', *phys))
    if plte: b += chunk(b'PLTE', bytes(v for c in plte for v in c))
    if trns is not None: b += chunk(b'tRNS', trns)
    z = zlib.compress(data, 9); half = len(z) // 2
    b += chunk(b'IDAT', z[:half]) + chunk(b'IDAT', z[half:]) + chunk(b'IEND', b'')   # split across two IDATs
    open(os.path.join(out, name + '.png'), 'wb').write(b)
W, H = 37, 23
def g(d): return lambda x, y: [((x * 7 + y * 3) % (1 << d))]
def rgb(d): m = (1 << d) - 1; return lambda x, y: [(x * m) // (W - 1), (y * m) // (H - 1), ((x + y) * m) // (W + H - 2)]
def ga(d): m = (1 << d) - 1; return lambda x, y: [(x * m) // (W - 1), (y * m) // (H - 1)]
def rgba(d): m = (1 << d) - 1; return lambda x, y: [(x * m) // (W - 1), (y * m) // (H - 1), m // 2, ((x + y) * m) // (W + H - 2)]
def pal(n): return [((i * 53) % 256, (i * 97) % 256, (i * 151) % 256) for i in range(n)]
def idx(d): return lambda x, y: [((x + y * 2) % (1 << d))]
for d in (1, 2, 4, 8, 16): png('grey%d' % d, W, H, 0, d, g(d))
png('grey8-key', W, H, 0, 8, g(8), trns=struct.pack('>H', 5))
png('grey2-key', W, H, 0, 2, g(2), trns=struct.pack('>H', 1))
for d in (8, 16): png('rgb%d' % d, W, H, 2, d, rgb(d))
png('rgb8-key', W, H, 2, 8, lambda x, y: [255, 0, 0] if (x + y) % 4 == 0 else rgb(8)(x, y), trns=struct.pack('>HHH', 255, 0, 0))
for d in (1, 2, 4, 8): png('pal%d' % d, W, H, 3, d, idx(d), plte=pal(1 << d))
png('pal8-trns', W, H, 3, 8, idx(8), plte=pal(256), trns=bytes((i * 37) % 256 for i in range(40)))   # shorter than the palette
png('pal4-trns-binary', W, H, 3, 4, idx(4), plte=pal(16), trns=bytes([0, 255, 0]))
for d in (8, 16): png('greyalpha%d' % d, W, H, 4, d, ga(d))
for d in (8, 16): png('rgba%d' % d, W, H, 6, d, rgba(d))
png('rgb8-interlaced', W, H, 2, 8, rgb(8), interlace=True)
png('rgba8-interlaced', W, H, 6, 8, rgba(8), interlace=True)
png('pal4-interlaced', W, H, 3, 4, idx(4), plte=pal(16), interlace=True)
png('rgb8-300dpi', W, H, 2, 8, rgb(8), phys=(11811, 11811, 1))
png('rgb8-aspect', W, H, 2, 8, rgb(8), phys=(2, 1, 0))
png('rgb8-1px', 1, 1, 2, 8, lambda x, y: [10, 20, 30])
png('rgba8-wide', 1000, 3, 6, 8, lambda x, y: [x % 256, y * 80, 128, (x * 7) % 256])
