#!/usr/bin/env python3
"""Draws every toy into Assets/Art/Toys. The order here is the order the player builds them in.

After a change run Gravity Puzzle/Art/Refresh Build Structures in Unity. Vehicles look right.
"""
import math
import os

from voxel import Toy

OUTPUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', 'Art', 'Toys')


# ---------------------------------------------------------------- classic

def spinning_top():
    t = Toy()
    for y, (color, radius) in enumerate([
            ('s', .5), ('R', 1.5), ('W', 2.5), ('B', 3.5), ('Y', 4.4), ('R', 3.5), ('Y', 1.5), ('N', .5), ('N', .5)]):
        t.disc('y', color, 0, 0, radius, y, y)
    return t


def stacking_rings():
    t = Toy()
    t.disc('y', 'N', 0, 0, 5.4, 0, 0)
    for y, (color, radius) in enumerate([('O', 5.4), ('Y', 4.4), ('G', 3.5), ('B', 2.5)]):
        t.disc('y', color, 0, 0, radius, 1 + y * 2, 2 + y * 2)
    t.ball('R', 0, 10, 0, 1.5)
    return t


def wind_up_duck():
    t = Toy()
    t.ball('Y', 0, 0, 0, 5.9, 3.4, 3.4)
    t.box('Y', -6, -5, 1, 2, -1, 1)
    t.ball('Y', 4, 5, 0, 2.95)
    t.box('O', 7, 8, 4, 4, -1, 1)
    t.box('O', 7, 7, 5, 5, -1, 1)
    t.sides(['K'], 5, 6)
    t.sides(['OOOO.', '.OOOO', '..OO.'], -3, -1)
    for x in (-3, 3):
        t.box('s', x, x, -4, -4, -2, 2)
        for z in (-3, 2):
            t.disc('z', 'R', x, -4, 1.5, z, z + 1)
        t.sides(['Y'], x, -4)
    t.box('s', -3, -3, 3, 4, 0, 0)
    t.art(['SS.SS', 'S.S.S', 'SS.SS'], -5, 5, 0, 0)
    return t


def matryoshka():
    t = Toy()
    for y, radius in enumerate([3.2, 4.2, 4.5, 4.5, 4.5, 4.2, 3.6, 3.2, 3.6, 3.6, 3.6, 3.2, 2.3]):
        t.disc('y', 'r' if y == 0 else 'R' if y < 7 else 'Y', 0, 0, radius, y, y)
    t.paint('front', ['.nnn.', 'nHHHn', 'HKHKH', 'PHRHP'], -2, 8)
    t.paint('front', ['..W..', '.WPW.', 'WPYPW', '.WPW.', '.gWg.'], -2, 2)
    t.paint('back', ['..P..', '.PWP.', '..P..'], -2, 8)
    return t


def abacus():
    t = Toy()
    t.box('N', 0, 14, 0, 12, -1, 1)
    t.box(' ', 1, 13, 1, 11, -1, 1)
    for x in (0, 13):
        t.box('n', x, x + 1, -1, -1, -3, 3)
    for y, beads in zip(range(2, 11, 2), ['BBBB....BBB', 'GG......GGGGG', 'YYYYY..YY', 'O.....OOOOOO', 'RRR...RRRR']):
        t.box('S', 1, 13, y, y, 0, 0)
        for x, bead in enumerate(beads.ljust(13, '.')):
            if bead != '.':
                t.box(bead, x + 1, x + 1, y, y, -1, 1)
    return t


def rocking_horse():
    t = Toy()
    for z in (-3, 3):
        for x in range(-1, 18):
            y = round(((x - 8) / 9) ** 2 * 3.4)
            t.box('R', x, x, y - 1, y, z, z)
    for x in (4, 12):
        t.box('Y', x, x, 1, 1, -3, 3)
    for x in (4, 11):
        for z in (-2, 1):
            t.box('D', x, x + 1, 2, 5, z, z + 1)
            t.box('n', x, x + 1, 2, 2, z, z + 1)
    t.box('D', 4, 12, 6, 9, -2, 2)
    t.box('D', 11, 13, 10, 13, -1, 1)
    t.box('D', 12, 16, 12, 14, -1, 1)
    t.box('H', 16, 16, 12, 13, -1, 1)
    t.box('n', 10, 10, 10, 14, 0, 0)
    t.box('n', 11, 12, 15, 15, 0, 0)
    t.box('D', 13, 13, 15, 15, -1, -1)
    t.box('D', 13, 13, 15, 15, 1, 1)
    t.sides(['K'], 14, 13)
    t.box('n', 2, 3, 5, 8, 0, 0)
    t.box('n', 3, 3, 9, 9, 0, 0)
    t.box('R', 6, 9, 10, 10, -2, 2)
    t.box('R', 6, 6, 11, 11, -2, 2)
    t.sides(['RRRR', 'RRRR', '.YY.'], 6, 7)
    t.box('Y', 12, 12, 11, 11, -3, 3)
    return t


def jack_in_the_box():
    t = Toy()
    t.box('B', 0, 8, 0, 7, -4, 4)
    for y in (0, 7):
        t.box('Y', 0, 8, y, y, -4, 4)
    t.box('K', 1, 7, 7, 7, -3, 3)
    star = ['..Y..', 'YYYYY', '.YYY.', '.Y.Y.']
    t.sides(star, 2, 2)
    t.paint('left', star, -2, 2)
    t.paint('right', star, -2, 2)
    t.box('R', 0, 8, 8, 14, 4, 4)
    t.paint('back', star, 2, 9)
    for y in range(8, 11):
        t.disc('y', 'S' if y % 2 else 's', 4, 0, 1.5 if y % 2 else 1, y, y)
    t.disc('y', 'W', 4, 0, 3.2, 11, 11)
    t.disc('y', 'G', 4, 0, 2.3, 12, 12)
    t.ball('H', 4, 15, 0, 3.1, 3.1, 3.1)
    for x in (0, 8):
        t.ball('O', x, 15, 0, 1.5)
    t.paint('front', ['K.K', '...', 'RRR'], 3, 14)
    t.put('R', 4, 15, -4)
    for y, radius in enumerate([2.5, 2, 1.2, .5]):
        t.disc('y', 'V', 4, 0, radius, 18 + y, 18 + y)
    t.put('Y', 4, 22, 0)
    t.box('s', 9, 10, 4, 4, 0, 0)
    t.box('s', 10, 10, 2, 3, 0, 0)
    t.box('R', 10, 11, 1, 1, 0, 0)
    return t


def nutcracker():
    t = Toy()
    t.box('g', 0, 10, -1, -1, -3, 3)
    for x in (2, 6):
        t.box('K', x, x + 2, 0, 2, -2, 1)
        t.box('K', x, x + 2, 0, 0, -3, 1)
        t.box('W', x, x + 2, 3, 6, -1, 1)
    t.box('R', 2, 8, 7, 13, -2, 2)
    t.box('K', 2, 8, 8, 8, -2, 2)
    for x in (0, 9):
        t.box('R', x, x + 1, 9, 12, -1, 1)
        t.box('H', x, x + 1, 8, 8, -1, 1)
        t.box('Y', x, x + 1, 13, 13, -1, 1)
    t.box('H', 3, 7, 14, 18, -2, 2)
    t.box('W', 3, 7, 14, 17, 2, 2)
    t.paint('front', ['..Y..', 'Y.Y.Y', '.YYY.', 'Y.Y.Y', '..Y..', '..Y..'], 3, 8)
    t.paint('front', ['.B.B.', '..P..', 'KKKKK', 'WWWWW', '.WWW.'], 3, 14)
    t.box('K', 2, 8, 19, 23, -2, 2)
    t.box('Y', 2, 8, 19, 19, -2, 2)
    t.box('K', 2, 8, 19, 19, -3, -3)
    t.paint('front', ['..Y..', '.YRY.', '..Y..'], 3, 20)
    t.box('R', 5, 5, 24, 25, 0, 0)
    return t


# ---------------------------------------------------------------- vehicles

def wheels(t, places, y, radius, z, thickness=2, hub='S', color='K'):
    """One pair for each place; z is the outer side."""
    for x in places:
        t.disc('z', color, x, y, radius, -z, -z + thickness - 1)
        t.disc('z', color, x, y, radius, z - thickness + 1, z)
        t.sides([hub], x, y)


def race_car():
    t = Toy()
    t.box('D', 0, 16, 2, 3, -2, 2)
    t.box(' ', 14, 16, 3, 3, -2, 2)
    t.box('R', 5, 13, 3, 3, -2, 2)
    t.box('R', 4, 9, 4, 4, -2, 2)
    t.box('R', 4, 5, 5, 5, -1, 1)
    t.box('K', 6, 8, 4, 4, -1, 1)
    t.box('C', 9, 9, 5, 5, -1, 1)
    t.box('W', 7, 7, 5, 6, 0, 0)
    t.box('R', 7, 7, 7, 7, 0, 0)
    t.box('b', 0, 1, 4, 5, 0, 0)
    t.box('b', -1, 2, 6, 6, -4, 4)
    t.box('b', 15, 17, 1, 1, -4, 4)
    t.box('s', 3, 3, 1, 1, -4, 4)
    t.box('s', 12, 12, 1, 1, -4, 4)
    wheels(t, (3, 12), 1, 2.3, 5, hub='Y')
    return t


def airplane():
    t = Toy()
    t.box('R', 0, 14, 5, 7, -1, 1)
    t.box('R', 5, 14, 4, 4, -1, 1)
    t.box(' ', 0, 2, 5, 5, -1, 1)
    t.box('W', 4, 5, 5, 7, -1, 1)
    t.box('S', 15, 15, 4, 7, -1, 1)
    t.box('N', 16, 16, 2, 9, 0, 0)
    t.put('Y', 17, 5, 0)
    t.put('Y', 17, 6, 0)
    t.box('H', 7, 7, 8, 8, 0, 0)
    t.box('N', 7, 7, 9, 9, 0, 0)
    t.box('C', 9, 9, 8, 8, -1, 1)
    for y in (4, 11):
        t.box('Y', 7, 12, y, y, -8, 8)
        for z in (-8, 8):
            t.box('B', 7, 12, y, y, z, z)
    for x in (8, 11):
        for z in (-6, 6):
            t.box('s', x, x, 5, 10, z, z)
    t.box('B', 0, 2, 8, 10, 0, 0)
    t.put(' ', 2, 10, 0)
    t.box('Y', 0, 2, 7, 7, -4, 4)
    t.box('s', 11, 11, 2, 3, -2, 2)
    wheels(t, (11,), 1, 1.5, 3, 1)
    return t


def helicopter():
    t = Toy()
    t.ball('B', 9, 6, 0, 5.2, 4.2, 4.2)
    t.recolor(lambda x, y, z: x >= 10 and y >= 6 and y <= 8, 'C')
    t.recolor(lambda x, y, z: y == 5, 'W')
    t.box('B', -4, 4, 7, 8, -1, 1)
    t.box('B', -4, 0, 7, 8, 0, 0)
    for x in range(-4, 0):
        for z in (-1, 1):
            t.box(' ', x, x, 7, 8, z, z)
    t.box('Y', -5, -4, 8, 11, 0, 0)
    t.box('Y', -3, -2, 7, 7, -2, 2)
    t.art(['S.S', '.R.', 'S.S'], -6, 9, -1, -1)
    t.box('s', 9, 9, 10, 11, 0, 0)
    t.box('S', 1, 17, 12, 12, 0, 0)
    t.box('S', 9, 9, 12, 12, -8, 8)
    t.box('R', 8, 10, 12, 12, -1, 1)
    t.sides(['CC', 'CC'], 7, 6)
    for z in (-4, 4):
        t.box('s', 4, 14, 0, 0, z, z)
        t.box('s', 15, 15, 1, 1, z, z)
        for x in (6, 12):
            t.line('s', (x, 1, z), (x, 3, z / 2))
    return t


def excavator():
    t = Toy()
    for z in (-4, 2):
        t.box('K', 0, 11, 0, 3, z, z + 2)
        for x in (0, 11):
            for y in (0, 3):
                t.box(' ', x, x, y, y, z, z + 2)
    t.sides(['S..S..S..S'], 1, 1)
    t.box('s', 2, 9, 3, 4, -2, 2)
    t.box('Y', 0, 9, 5, 8, -4, 4)
    t.box('K', -1, -1, 5, 7, -3, 3)
    t.sides(['KKKKKKKKKK'], 0, 5)
    t.box('Y', 5, 9, 9, 13, -4, 0)
    t.box('C', 6, 8, 9, 12, -4, 0)
    t.box('C', 9, 9, 10, 12, -3, -1)
    t.box('O', 4, 10, 14, 14, -4, 0)
    t.box('s', 2, 2, 9, 11, 2, 2)
    t.line('O', (8, 8, 2.5), (14, 15, 2.5), 1.2)
    t.line('O', (14, 15, 2.5), (19, 9, 2.5), 1.2)
    t.disc('z', 's', 14, 15, 1, 1, 4)
    t.art(['ssss.', 'sssss', '.ssss', '.S.S.'], 16, 4, 1, 4)
    return t


def double_decker_bus():
    t = Toy()
    t.box('R', 0, 16, 2, 13, -3, 3)
    t.box('r', 0, 16, 2, 2, -3, 3)
    t.box('W', 0, 16, 7, 7, -3, 3)
    t.box(' ', 16, 16, 13, 13, -3, 3)
    t.box(' ', 0, 0, 13, 13, -3, 3)
    t.sides(['CC.CC.CC.CC.CCC'] * 2, 1, 9)
    t.sides(['CC.CC.CC.CC.CCC'] * 2, 1, 4)
    t.paint('front', ['sCCs'] * 4, 13, 3)
    t.paint('right', ['CCCCC', 'CCCCC', '.....', 'KYYYK', 'CCCCC', 'CCCCC', '.....', 'Y...Y'], -2, 3)
    t.paint('left', ['CCCCC', 'CCCCC', '.....', '.....', 'CCCCC', 'CCCCC', '.....', 'Y...Y'], -2, 3)
    wheels(t, (3, 12), 1, 2.3, 3)
    return t


def fire_truck():
    t = Toy()
    t.art(['RRRRRRRRRRRRRRRR......'] + ['R' * 22] * 4 + ['W' * 22, 'R' * 22, 'r' * 22], 0, 3, -3, 3)
    t.box('R', 15, 20, 10, 11, -3, 3)
    t.box('R', 16, 21, 10, 10, -3, 3)
    t.sides(['SSSS.SSSS.SSSS.CC.CC'] * 2, 1, 7)
    t.sides(['CC.CC'], 16, 9)
    t.paint('right', ['CCCCC', 'CCCCC', 'CCCCC', '.....', '.....', 'Y.S.Y'], -2, 4)
    t.box('B', 17, 18, 12, 12, -2, 2)
    t.box('S', 17, 18, 12, 12, 0, 0)
    for z in (-2, 2):
        for x in (3, 11):
            t.box('s', x, x + 1, 11, 11, z, z)
        t.art(['LLLLLLLLLLLLLL', 'L..L..L..L..LL', 'LLLLLLLLLLLLLL'], 1, 12, z, z)
    t.box('s', 7, 8, 11, 12, 0, 0)
    t.line('S', (8, 13, 0), (12, 13, 0))
    wheels(t, (4, 16), 2, 2.3, 3)
    return t


def train():
    t = Toy()
    t.box('R', 11, 15, 4, 10, -3, 3)
    t.sides(['CCC', 'CCC'], 12, 8)
    t.paint('left', ['CC.CC', 'CC.CC'], -2, 8)
    t.box('N', 0, 9, 3, 7, -3, 3)
    t.box(' ', 1, 8, 6, 7, -2, 2)
    t.sides(['Y........Y', 'YYYYYYYYYY'], 0, 6)
    t.ball('K', 4.5, 6, 0, 4, 2.8, 2.6)
    t.box('s', 10, 10, 3, 3, 0, 0)
    t.box('K', 11, 23, 3, 3, -2, 2)
    t.sides(['YYY'], 12, 5)
    t.box('r', 10, 16, 11, 11, -4, 4)
    t.disc('x', 'B', 6, 0, 2.6, 16, 22)
    t.disc('x', 'Y', 6, 0, 2.6, 19, 19)
    t.disc('x', 's', 6, 0, 2.3, 23, 23)
    t.put('Y', 24, 6, 0)
    t.disc('y', 'Y', 17.5, 0, 1, 9, 9)
    t.disc('y', 'K', 21, 0, 1, 9, 10)
    t.disc('y', 'R', 21, 0, 1.5, 11, 11)
    t.box('r', 24, 24, 1, 3, -2, 2)
    t.box('r', 25, 25, 1, 1, -2, 2)
    wheels(t, (2, 7), 1, 1.5, 3, 1, 'Y', 'r')
    wheels(t, (13, 18, 22), 1, 1.5, 3, 1, 'Y', 'r')
    for x in (2, 7, 13, 18, 22):
        t.box('s', x, x, 1, 1, -2, 2)
    return t


# ---------------------------------------------------------------- music

def maracas():
    t = Toy()
    for side, z, color, band in ((1, -1, 'R', 'Y'), (-1, 1, 'G', 'W')):
        t.line('N', (-5 * side, 0, z), (4 * side, 9, z), .8)
        t.ball(color, 6 * side, 12, z, 3.6)
        t.recolor(lambda x, y, z, s=side: x * s > 2 and y == 12 and (x * s > 3), band)
        t.recolor(lambda x, y, z, s=side: x * s > 2 and y == 14, band)
    return t


def guitar():
    t = Toy()
    t.disc('z', 'O', 0, 4, 4.5, -1, 1)
    t.disc('z', 'O', 0, 10, 3.5, -1, 1)
    t.box('O', -3, 3, 6, 8, -1, 1)
    t.recolor(lambda x, y, z: z == 0, 'N')
    t.disc('z', 'K', 0, 8, 1.5, -1, -1)
    t.box('n', -2, 2, 3, 3, -2, -2)
    t.box('n', -1, 1, 11, 20, -2, -1)
    for y in range(12, 20, 2):
        t.box('S', -1, 1, y, y, -2, -2)
    t.box('W', 0, 0, 4, 20, -2, -2)
    t.box('R', -2, 2, 21, 24, -2, -1)
    t.box(' ', 0, 0, 24, 24, -2, -1)
    for y in (21, 23):
        for x in (-3, 3):
            t.put('Y', x, y, -1)
    return t


def music_box():
    t = Toy()
    t.disc('y', 'V', 0, 0, 6.4, 0, 1)
    t.disc('y', 'Y', 0, 0, 5.5, 2, 2)
    t.disc('y', 'P', 0, 0, 1.5, 3, 9)
    for x, z in ((4, 0), (-4, 0), (0, 4), (0, -4)):
        t.box('Y', x, x, 3, 9, z, z)
    for x, z, color in ((4, 0, 'B'), (-4, 0, 'G'), (0, -4, 'O'), (0, 4, 'R')):
        y = 3 if x else 5
        t.art(['...W', 'WWWW', 'W..W'], x - 2, y, z, z)
        t.put(color, x, y + 2, z)
    for y, radius in enumerate([6.4, 5.4, 4.2, 3, 1.6]):
        for cell in _ring(radius):
            stripe = int((math.atan2(cell[1], cell[0]) / math.pi + 1) * 6) % 2
            t.put('P' if stripe else 'W', cell[0], 10 + y, cell[1])
    t.box('Y', 0, 0, 15, 16, 0, 0)
    t.box('s', 7, 7, 1, 1, 0, 0)
    t.art(['SSS', 'S.S', 'SSS'], 8, 0, 0, 0)
    return t


def _ring(radius):
    reach = int(radius)
    return [(x, z) for x in range(-reach, reach + 1) for z in range(-reach, reach + 1)
            if x * x + z * z <= radius * radius]


def drum():
    t = Toy()
    t.disc('y', 'R', 0, 0, 6.4, 0, 8)
    inside = set(_ring(6.4))
    shell = [(x, z) for x, z in inside if not {(x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1)} <= inside]
    shell.sort(key=lambda cell: math.atan2(cell[1], cell[0]))
    for index, (x, z) in enumerate(shell):
        wave = index * 48 // len(shell) % 12
        t.put('W', x, 1 + min(wave, 12 - wave), z)
    for y in (0, 8):
        t.disc('y', 'Y', 0, 0, 6.4, y, y)
    t.disc('y', 'W', 0, 0, 5.4, 8, 8)
    for side, z in ((1, -2), (-1, 2)):
        t.line('D', (-6 * side, 9, z), (4 * side, 13, z))
        t.ball('B', 5 * side, 14, z, 1.5)
    return t


def xylophone():
    t = Toy()
    for index, color in enumerate('ROYGTBVP'):
        reach = 6 - index * .5
        x = index * 3
        bottom, top = math.ceil(-reach), math.floor(reach)
        t.box(color, x, x + 1, bottom, top, -1, -1)
        for y in (bottom + 1, top - 1):
            t.put('W', x, y, -1)
    for side in (-1, 1):
        t.line('N', (0, 4 * side, 0), (22, 1.6 * side, 0), .5)
    for x in (0, 22):
        t.line('N', (x, 0, 1), (x, -6 if x == 0 else -3, 3))
        t.box('N', x, x, -4 if x == 0 else -2, 4 if x == 0 else 2, 0, 0)
    return t


def piano():
    t = Toy()
    t.box('V', 0, 13, 0, 12, 0, 3)
    t.box('b', 0, 13, 13, 13, -1, 3)
    t.box('V', 0, 13, 5, 5, -4, -1)
    t.box('W', 1, 12, 6, 6, -4, -1)
    for x in (0, 13):
        t.box('V', x, x, 6, 6, -4, -1)
        t.box('Y', x, x, 0, 4, -4, -4)
    for x in (2, 3, 5, 6, 7, 9, 10, 12):
        t.box('K', x, x, 7, 7, -2, -1)
    t.paint('front', ['WWWWWW', 'WssWss', 'WWWWWW'], 4, 9)
    t.paint('front', ['Y', 'Y'], 1, 10)
    t.paint('front', ['Y', 'Y'], 12, 10)
    t.box('Y', 5, 5, 0, 0, -1, -1)
    t.box('Y', 8, 8, 0, 0, -1, -1)
    return t


def accordion():
    t = Toy()
    for x in (0, 14):
        t.box('R', x, x + 3, 0, 11, -3, 3)
    for x in range(4, 14):
        fold = x % 2
        t.box('W' if fold else 'r', x, x, fold, 11 - fold, -3 + fold, 3 - fold)
    t.paint('front', ['Y.Y', '.Y.', 'Y.Y', '.Y.', 'Y.Y'], 0, 4)
    for y in range(1, 11):
        t.box('W', 16, 18, y, y, -4, -4)
    for y in (2, 4, 7, 9):
        t.box('K', 16, 17, y, y, -5, -5)
    t.paint('front', ['Y', 'Y', '.', 'Y', 'Y'], 14, 3)
    for x in (1, 15):
        t.box('N', x, x, 1, 10, 5, 5)
        for y in (1, 10):
            t.box('N', x, x, y, y, 4, 4)
    return t


# ---------------------------------------------------------------- space

def ray_gun():
    t = Toy()
    t.ball('V', 4, 8, 0, 5, 3.3, 2.7)
    t.disc('x', 'S', 8, 0, 1, 9, 16)
    for x, radius in ((10, 2.6), (12, 2.2), (14, 1.6)):
        t.disc('x', 'T', 8, 0, radius, x, x)
    t.ball('R', 17, 8, 0, 1.2)
    for y in range(0, 6):
        start = 1 + y // 3
        t.box('O', start, start + 2, y, y, -1, 1)
    t.box('s', 5, 5, 3, 3, 0, 0)
    t.box('s', 6, 6, 3, 5, 0, 0)
    t.art(['YY..', 'YYYY'], 0, 11, 0, 0)
    t.sides(['.Y.', 'YRY', '.Y.'], 3, 7)
    t.put('G', -2, 8, 0)
    return t


def ufo():
    t = Toy()
    for angle in (90, 210, 330):
        x, z = math.cos(math.radians(angle)), -math.sin(math.radians(angle))
        t.line('s', (4 * x, 3, 4 * z), (6 * x, 0, 6 * z))
    for y, (color, radius) in enumerate([('s', 4.4), ('S', 7), ('V', 8.6), ('S', 7.3), ('S', 5.2)]):
        t.disc('y', color, 0, 0, radius, 3 + y, 3 + y)
    for x, z in _ring(8.6):
        if x * x + z * z > 56 and int((math.atan2(z, x) / math.pi + 1) * 8 + .5) % 2:
            t.put('Y', x, 5, z)
    t.ball('C', 0, 8, 0, 4, 4.4, 4)
    t.disc('y', 'S', 0, 0, 5.2, 7, 7)
    t.paint('front', ['.GGG.', 'GKGKG', '.GGG.'], -2, 8)
    t.box('s', 0, 0, 13, 13, 0, 0)
    t.put('R', 0, 14, 0)
    return t


def wind_up_robot():
    t = Toy()
    for x in (-4, 1):
        t.box('O', x, x + 3, 0, 0, -3, 2)
    for x in (-3, 2):
        t.box('S', x, x + 1, 1, 2, -1, 1)
    t.box('R', -4, 4, 3, 9, -2, 2)
    t.box('r', -4, 4, 3, 3, -2, 2)
    t.box('O', -4, 4, 9, 9, -2, 2)
    for x in (-6, 5):
        t.box('O', x, x + 1, 8, 9, -1, 1)
        t.box('S', x, x + 1, 6, 7, -1, 1)
        t.box('O', x, x + 1, 5, 5, -1, 1)
    t.box('s', -2, 2, 10, 10, -1, 1)
    t.box('T', -4, 4, 11, 17, -2, 2)
    for x in (-5, 5):
        t.box('S', x, x, 14, 15, -1, 1)
    t.box('s', 0, 0, 18, 18, 0, 0)
    t.box('Y', 0, 0, 19, 19, 0, 0)
    t.paint('front', ['.WWW.WWW.', '.WKW.WKW.', '.WWW.WWW.', '.........', '.KWKWKWK.'], -4, 12)
    t.paint('front', ['Y.BBB.G', '..BBB..'], -3, 6)
    t.paint('back', ['s.s.s', '.....', 's.s.s'], -2, 5)
    t.box('s', 5, 7, 4, 4, 0, 0)
    t.art(['YY.', 'Y.Y', 'YYY', 'Y.Y', 'YY.'], 8, 2, 0, 0)
    return t


def astronaut():
    t = Toy()
    for x in (-4, 1):
        t.box('S', x, x + 3, 0, 1, -2, 1)
        t.box('W', x, x + 3, 2, 5, -1, 1)
        t.box('O', x, x + 3, 4, 4, -1, 1)
    t.box(' ', -1, -1, 0, 4, -2, 2)
    t.box(' ', 1, 1, 0, 4, -2, 2)
    t.box('W', -4, 4, 6, 12, -2, 2)
    t.box('S', -3, 3, 6, 13, 3, 4)
    t.paint('back', ['O.O', '...', 'O.O'], -1, 8)
    for x in (-7, 5):
        t.box('W', x, x + 2, 7, 12, -1, 1)
        t.box('O', x, x + 2, 9, 9, -1, 1)
        t.box('S', x, x + 2, 6, 6, -1, 1)
    t.paint('front', ['SSSSS', 'SRGBS', 'SSSSS'], -2, 8)
    t.paint('front', ['ssssssss' + 's'], -4, 6)
    t.ball('W', 0, 16, 0, 4.4, 4.2, 4)
    t.paint('front', ['.bbbbb.', 'bCCbbbb', 'bCbbbbb', '.bbbbb.'], -3, 15)
    for x in (-5, 5):
        t.box('S', x, x, 15, 17, -1, 1)
    t.box('s', 4, 4, 20, 21, 0, 0)
    t.put('R', 4, 22, 0)
    return t


def rocket():
    t = Toy()
    t.disc('y', 's', 0, 0, 2.3, 1, 2)
    t.disc('y', 'O', 0, 0, 1.5, 0, 0)
    for y, radius in enumerate([3.6] + [4.4] * 11 + [3.6]):
        t.disc('y', 'W', 0, 0, radius, 3 + y, 3 + y)
    t.disc('y', 'B', 0, 0, 4.4, 6, 6)
    t.disc('y', 'R', 0, 0, 3.6, 15, 15)
    for y, radius in enumerate([3.6, 3.2, 2.5, 2.2, 1.5, 1, .5]):
        t.disc('y', 'R', 0, 0, radius, 16 + y, 16 + y)
    t.put('Y', 0, 23, 0)
    fin = [(5, 2, 9), (6, 1, 7), (7, 0, 5)]
    for reach, low, high in fin:
        for x, z in ((reach, 0), (-reach, 0), (0, reach), (0, -reach)):
            t.box('R', x, x, low, high, z, z)
    t.paint('front', ['.bbb.', 'bCWCb', 'bCCCb', 'bCCCb', '.bbb.'], -2, 9)
    t.paint('back', ['.bbb.', 'bCWCb', 'bCCCb', 'bCCCb', '.bbb.'], -2, 9)
    return t


CATEGORIES = [
    ('1_Classic', [spinning_top, stacking_rings, wind_up_duck, matryoshka, abacus, rocking_horse,
                   jack_in_the_box, nutcracker]),
    ('2_Vehicles', [race_car, airplane, helicopter, excavator, double_decker_bus, fire_truck, train]),
    ('3_Music', [maracas, guitar, music_box, drum, xylophone, piano, accordion]),
    ('4_Space', [ray_gun, ufo, wind_up_robot, astronaut, rocket]),
]


def names():
    """Folder, file name and toy, numbered through all categories."""
    number = 0
    for folder, toys in CATEGORIES:
        for toy in toys:
            number += 1
            name = 'UFO' if toy is ufo else toy.__name__.title().replace('_', '')
            yield folder, f'{number:02d}_{name}', toy()


if __name__ == '__main__':
    total = 0
    for folder, name, toy in names():
        os.makedirs(os.path.join(OUTPUT, folder), exist_ok=True)
        blocks, size = toy.save(os.path.join(OUTPUT, folder, name))
        total += blocks
        print(f'{folder}/{name}: {blocks} blocks, {size[0]} x {size[1]} x {size[2]}')
    print(f'{total} blocks in all')
