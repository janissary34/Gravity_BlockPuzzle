"""A toy as coloured blocks in space, and the two pictures the game reads from it.

x runs right, y up and z away from the viewer, so the front is the lowest z.
Places may be negative or fractional; saving moves the toy to the origin.
"""
import math
import struct
import zlib

PALETTE = {
    'R': 'e83030', 'r': 'b01e2a', 'O': 'ff8c1a', 'Y': 'ffd026', 'G': '5cc834', 'g': '2f9a35',
    'T': '26ced0', 'C': '84d8ff', 'B': '2e84ee', 'b': '1e56b0', 'V': 'a05ae8', 'P': 'ff78b4',
    'H': 'ffcf9e', 'D': 'd9a060', 'N': '9a5c30', 'n': '6b3d1f',
    'W': 'fcfcfc', 'L': 'e8eefa', 'S': 'b8c4dc', 's': '68708a', 'K': '383a4e',
}


class Toy:
    def __init__(self):
        self.cells = {}

    # ---- solids

    def box(self, color, x0, x1, y0, y1, z0, z1):
        for x in range(x0, x1 + 1):
            for y in range(y0, y1 + 1):
                for z in range(z0, z1 + 1):
                    self.put(color, x, y, z)

    def put(self, color, x, y, z):
        if color == ' ':
            self.cells.pop((x, y, z), None)
        else:
            self.cells[(x, y, z)] = color

    def ball(self, color, cx, cy, cz, rx, ry=None, rz=None):
        ry, rz = ry or rx, rz or rx
        for x in _span(cx, rx):
            for y in _span(cy, ry):
                for z in _span(cz, rz):
                    if ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 + ((z - cz) / rz) ** 2 <= 1:
                        self.put(color, x, y, z)

    def disc(self, axis, color, a, b, radius, start, end):
        """A cylinder along an axis; a and b are its middle on the other two axes, in x, y, z order."""
        for u in _span(a, radius):
            for v in _span(b, radius):
                if (u - a) ** 2 + (v - b) ** 2 <= radius * radius:
                    for w in range(start, end + 1):
                        self.put(color, *{'x': (w, u, v), 'y': (u, w, v), 'z': (u, v, w)}[axis])

    def line(self, color, start, end, radius=.5):
        steps = int(max(abs(e - s) for s, e in zip(start, end)) * 3) + 1
        for step in range(steps + 1):
            x, y, z = (s + (e - s) * step / steps for s, e in zip(start, end))
            if radius <= .5:
                self.put(color, _round(x), _round(y), _round(z))
            else:
                self.ball(color, x, y, z, radius)

    def art(self, rows, x, y, z0, z1):
        """Rows from the top down, repeated from z0 to z1; x and y are the lower left corner."""
        for px, py, color in _pixels(rows):
            for z in range(z0, z1 + 1):
                self.put(color, x + px, y + py, z)

    # ---- colour on the surface

    def paint(self, side, rows, u, v):
        """Recolours the outermost block. Front and back use x, left and right use z, top uses x and z."""
        axis, first = {'front': (2, min), 'back': (2, max), 'left': (0, min), 'right': (0, max), 'top': (1, max)}[side]
        others = [index for index in range(3) if index != axis]
        if axis == 0:
            others = [2, 1]
        for pu, pv, color in _pixels(rows):
            line = [c for c in self.cells if c[others[0]] == u + pu and c[others[1]] == v + pv]
            if line:
                self.cells[first(line, key=lambda c: c[axis])] = color

    def sides(self, rows, x, y):
        self.paint('front', rows, x, y)
        self.paint('back', rows, x, y)

    def recolor(self, where, color):
        for cell in self.cells:
            if where(*cell):
                self.cells[cell] = color

    # ---- pictures

    def layers(self):
        """The toy moved to the origin: its size and its blocks."""
        low = [min(c[i] for c in self.cells) for i in range(3)]
        high = [max(c[i] for c in self.cells) for i in range(3)]
        size = tuple(h - l + 1 for l, h in zip(low, high))
        return size, {(x - low[0], y - low[1], z - low[2]): c for (x, y, z), c in self.cells.items()}

    def save(self, path):
        """The front view as path.png, and every layer from front to back side by side as path_solid.png."""
        (w, h, d), cells = self.layers()
        front = {}
        for (x, y, z) in sorted(cells, key=lambda c: -c[2]):
            front[(x, y)] = cells[(x, y, z)]
        _write(path + '.png', w, h, front)
        _write(path + '_solid.png', w * d, h, {(x + w * z, y): c for (x, y, z), c in cells.items()})
        return len(front), (w, h, d)


def _round(value):
    return math.floor(value + .5)


def _span(middle, radius):
    return range(math.ceil(middle - radius), math.floor(middle + radius) + 1)


def _pixels(rows):
    for index, row in enumerate(rows):
        for x, color in enumerate(row):
            if color != '.':
                yield x, len(rows) - 1 - index, color


def _write(path, width, height, pixels):
    raw = bytearray()
    for y in range(height - 1, -1, -1):
        raw.append(0)
        for x in range(width):
            color = pixels.get((x, y))
            raw += bytes.fromhex(PALETTE[color]) + b'\xff' if color else b'\0\0\0\0'

    def chunk(kind, data):
        return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))

    with open(path, 'wb') as file:
        file.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', width, height, 8, 6, 0, 0, 0))
                   + chunk(b'IDAT', zlib.compress(bytes(raw), 9)) + chunk(b'IEND', b''))
