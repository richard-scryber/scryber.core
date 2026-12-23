# Derives JPEG variants from make-jpegs.swift's output, run in the same folder:
# exif-first (JFIF segment removed), bare (no APPn segments), JFIF aspect-ratio-only and dots-per-cm headers.
import struct
def segs(b):
    i = 2; out = []
    while i < len(b):
        assert b[i] == 0xFF; m = b[i+1]
        if m == 0xDA: out.append((m, b[i:])); break
        L = struct.unpack('>H', b[i+2:i+4])[0]; out.append((m, b[i:i+2+L])); i += 2 + L
    return out
def build(parts): return b'\xff\xd8' + b''.join(p for _, p in parts)
def jfif(units, dx, dy):
    body = b'JFIF\x00' + bytes([1, 1, units]) + struct.pack('>HH', dx, dy) + b'\x00\x00'
    return (0xE0, b'\xff\xe0' + struct.pack('>H', len(body) + 2) + body)
s = segs(open('rgb-exif.jpg','rb').read()); open('exif-first.jpg','wb').write(build([p for p in s if p[0] != 0xE0]))
s = segs(open('rgb-baseline.jpg','rb').read()); open('bare.jpg','wb').write(build([p for p in s if not (0xE0 <= p[0] <= 0xEF)]))
open('jfif-dpcm.jpg','wb').write(build([jfif(2, 118, 118)] + [p for p in s if p[0] != 0xE0]))
sp = segs(open('rgb-progressive.jpg','rb').read()); open('progressive-aspect.jpg','wb').write(build([jfif(0, 1, 1)] + [p for p in sp if p[0] != 0xE0]))
