from math import atan2, ceil, cos, hypot, pi, sin, tau

from kit import tint

IVORY = '#ffe8ba'
TRIM = '#edc383'
IRON = '#193843'
BRASS = '#e19736'
WOOD = '#80422b'
SLATE = '#706354'


def radial_box(k, mat, angle, distance, y, size, color):
    k.box(mat, (distance*sin(angle), y, distance*cos(angle)), size, color, (0, angle, 0))


def ring(k, radius, y, thickness, color, count=24):
    for i in range(count):
        a = i*tau/count
        b = (i+1)*tau/count
        k.beam('Metal', (sin(a)*radius, y, cos(a)*radius), (sin(b)*radius, y, cos(b)*radius), thickness, color, 5)


def tower(k, item):
    red = item.get('red', '#de3b29')
    k.collide((0, 4, 0), (3.05, 8.4, 3.05))
    k.contact(0, 0, 2.85, 2.85)
    k.column('Stone', 0, 0, -0.35, 0.96, 1.86, '#8a725c', 32, 1.71)
    for y, top, r1, r2, color in [
        (0.84, 4.22, 1.6, 1.32, IVORY), (4.22, 6.1, 1.32, 1.16, red),
        (6.1, 7.48, 1.16, 1.03, IVORY), (7.48, 7.72, 1.08, 1.45, TRIM),
        (7.72, 7.88, 1.52, 1.52, IRON), (7.88, 8.46, 0.99, 0.92, '#25616b'),
        (8.46, 8.56, 1.02, 1.02, IRON), (9.53, 9.61, 1.07, 1.07, IRON),
        (9.61, 10.3, 1.07, 0.16, red), (10.3, 10.43, 0.16, 0.145, '#bf3321')]:
        k.column('Plaster' if top < 7.8 else 'Metal', 0, 0, y, top, r1, color, 32, r2)
    k.blob('Light', (0, 9.02, 0), (0.52, 0.53, 0.52), '#ffda78', 14, 0, 0)
    k.light((0, 9, 0), 'beacon', (0, 1.35, 1.97))
    k.column('Metal', 0, 0, 10.34, 11.1, 0.033, IRON, 8)
    k.blob('Metal', (0, 10.53, 0), (0.135, 0.135, 0.135), BRASS, 9, 0)
    if not k.final:
        return
    for layer in range(4):
        count = 21 if layer % 2 else 22
        radius = 1.82 - 0.033*layer
        for i in range(count):
            angle = (i+0.5*layer)*tau/count
            if min(angle, tau-angle) < 0.31:
                continue
            radial_box(k, 'Stone', angle, radius, 0.13+layer*0.24, (tau*radius/count*0.965, 0.223, 0.16), tint('#bc9d79', k.rng.uniform(0.65, 1.12)))
    k.column('Stone', 0, 0, 0.96, 1.1, 1.82, '#ddbc8e', 36, 1.81)
    for i in range(16):
        a = tau*i/16
        k.column('Metal', 1.426*sin(a), 1.426*cos(a), 7.85, 8.61, 0.028, IRON, 6)
        k.beam('Timber', (1.04*sin(a), 7.17, 1.04*cos(a)), (1.42*sin(a), 7.73, 1.42*cos(a)), 0.073, '#835035', 5)
    for y in (7.97, 8.32, 8.6):
        ring(k, 1.426, y, 0.031, IRON, 16)
    for i in range(10):
        a = tau*i/10
        k.column('Metal', 0.87*sin(a), 0.87*cos(a), 8.49, 9.61, 0.041, IRON, 6)
        k.beam('Metal', (0.99*sin(a), 9.64, 0.99*cos(a)), (0.15*sin(a), 10.33, 0.15*cos(a)), 0.023, '#9a3029', 5)
    ring(k, 0.88, 9.04, 0.02, BRASS, 10)
    for y in (8.65, 8.79, 9.24, 9.39):
        ring(k, 0.48, y, 0.033, BRASS, 10)
    for index, y in enumerate((1.95, 3.25, 5.18, 6.8)):
        for s in range(6):
            a = tau*s/6 + (0.48 if index == 0 else 0.19)
            if index == 0 and s in (0, 5):
                continue
            dist = 1.6 - 0.085*(y-0.84)
            radial_box(k, 'Stone', a, dist, y, (0.42, 0.74, 0.12), '#c99864' if index != 2 else '#9c412b')
            radial_box(k, 'Timber', a, dist+0.064, y, (0.29, 0.59, 0.039), IRON)
            radial_box(k, 'Window', a, dist+0.087, y, (0.16, 0.46, 0.024), '#c9954e')
            radial_box(k, 'Stone', a, dist+0.082, y-0.35, (0.5, 0.073, 0.156), TRIM)
    k.box('Timber', (0, 1.05, 1.6), (1.09, 2.12, 0.37), '#70422e')
    k.box('Paint', (0, 1.04, 1.807), (0.89, 1.91, 0.085), '#225c62')
    for i in range(6):
        k.box('Paint', ((i-2.5)*0.141, 1.02, 1.863), (0.127, 1.81, 0.03), tint('#34787b', k.rng.uniform(0.81, 1.05)))
    k.box('Metal', (0.28, 1, 1.92), (0.083, 0.12, 0.09), BRASS)
    k.box('Stone', (0, 0.092, 2.01), (1.37, 0.19, 0.46), '#c6aa81')


def window(k, x, y, z, angle, paint, w=0.86, h=1.13):
    def piece(mat, dx, dy, dz, sx, sy, sz, color):
        pt = (x+cos(angle)*dx+sin(angle)*dz, y+dy, z-sin(angle)*dx+cos(angle)*dz)
        k.box(mat, pt, (sx, sy, sz), color, (0, angle, 0))
    piece('Timber', 0, 0, 0.038, w+0.13, h+0.14, 0.096, WOOD)
    piece('Window', 0, 0, 0.092, w-0.042, h-0.042, 0.029, '#ffbe5e')
    piece('Timber', 0, 0, 0.114, w, 0.047, 0.065, '#92552d')
    piece('Timber', 0, 0, 0.114, 0.045, h, 0.065, '#92552d')
    piece('Stone', 0, -h/2-0.09, 0.06, w+0.32, 0.114, 0.31, '#deb789')
    for side in (-1, 1):
        dx = (w/2+0.224)*side
        piece('Paint', dx, 0, 0.059, 0.273, h+0.07, 0.068, paint)
        for dy in (-h*0.31, h*0.31):
            piece('Paint', dx, dy, 0.104, 0.28, 0.085, 0.044, tint(paint, 1.27))


def roof(k, x, y, z, width, depth, rise, color):
    pitch = atan2(rise, depth)
    length = hypot(rise, depth)
    for sign in (-1, 1):
        k.box('Tile', (x, y-rise/2, z+sign*depth/2), (width, 0.17, length), color, (sign*pitch, 0, 0))
        if k.final:
            count = ceil(width/0.157)
            for i in range(count):
                xx = x-width/2+(i+0.5)*width/count
                k.beam('Tile', (xx, y+0.093, z), (xx, y-rise+0.093, z+sign*depth), 0.078,
                       tint(color, k.rng.uniform(0.84, 1.27)), 6)
            for i in range(1, ceil(length/0.37)):
                t = i/ceil(length/0.37)
                k.box('Tile', (x, y-rise*t+0.141, z+sign*t*depth), (width, 0.04, 0.049), tint(color, 0.85), (sign*pitch, 0, 0))
        k.box('Timber', (x, y-rise-0.085, z+sign*depth), (width+0.05, 0.142, 0.141), WOOD)
        for edge in (-1, 1):
            k.box('Timber', (x+edge*width/2, y-rise/2-0.04, z+sign*depth/2), (0.15, 0.26, length+0.14), tint(WOOD, 1.16), (sign*pitch, 0, 0))
    k.beam('Tile', (x-width/2-0.08, y+0.13, z), (x+width/2+0.08, y+0.13, z), 0.15, tint(color, 1.17), 10)


def cottage(k, item):
    paint = item.get('paint', '#286464')
    tile = item.get('roof', '#b94024')
    wall = item.get('wall', '#ffe2ad')
    k.collide((0, 1.58, 0), (5.16, 3.43, 3.96))
    k.contact(0, 0, 4.95, 3.86)
    k.box('Stone', (0, 0.135, 0), (5.31, 0.6, 4.12), '#887460')
    k.box('Plaster', (0, 1.689, 0), (5.14, 2.56, 3.96), wall)
    for sign in (-1, 1):
        x = 2.57*sign
        k.face('Plaster', [(x, 2.96, -1.98), (x, 2.96, 1.98), (x, 4.86, 0)], wall, (0, 3, 0))
    roof(k, 0, 4.94, 0, 5.91, 2.39, 2.11, tile)
    k.box('Stone', (1.87, 4.53, -0.56), (0.62, 2.35, 0.66), '#dfb98b')
    k.box('Stone', (1.87, 5.68, -0.56), (0.75, 0.17, 0.81), '#aa7854')
    for xx in (1.71, 2.03):
        k.column('Tile', xx, -0.56, 5.71, 6.09, 0.124, tile, 9)
    k.light((0.67, 2.02, 2.54), 'porch', (-0.2, 1.31, 2.44))
    if not k.final:
        return
    # Local gable facing the porch. Keep the roof tiles in the same generator as the main roof.
    origin, yaw, scale = k.origin, k.yaw, k.scale
    k.transform(k.world((-0.55, 0, 1.42)), yaw-pi/2, scale)
    k.box('Plaster', (0, 3.69, 0), (1.46, 1.29, 1.56), wall)
    k.face('Plaster', [(0.73, 4.32, -0.78), (0.73, 4.32, 0.78), (0.73, 5.09, 0)], wall, (0, 4.4, 0))
    roof(k, 0, 5.14, 0, 1.95, 1.01, 0.91, tile)
    window(k, 0.73, 3.83, 0, pi/2, paint, 0.64, 0.76)
    k.transform(origin, yaw, scale)
    for sign in (-1, 1):
        for z in (-0.99, 0.99):
            window(k, sign*2.57, 1.61, z, sign*pi/2, paint, 0.74, 1.1)
        window(k, sign*2.57, 3.63, 0, sign*pi/2, paint, 0.58, 0.78)
    for x in (-1.69, 1.52):
        window(k, x, 1.63, 1.98, 0, paint, 0.77, 1.21)
    for x in (-1.48, 0.35, 1.79):
        window(k, x, 1.62, -1.98, pi, paint, 0.69, 1.16)
    for i in range(12):
        x = -2.42 + 0.439*i
        for sign in (-1, 1):
            k.box('Stone', (x, 0.251, 2.068*sign), (0.417, 0.36, 0.103), tint('#bf9e79', k.rng.uniform(0.74, 1.07)))
    k.box('Timber', (-0.14, 1.32, 2.05), (1.21, 2.17, 0.134), WOOD)
    for i in range(7):
        k.box('Paint', (-0.566+i*0.142, 1.318, 2.136), (0.138, 1.95, 0.113), tint(paint, k.rng.uniform(0.89, 1.14)))
    k.box('Metal', (0.196, 1.21, 2.224), (0.084, 0.12, 0.13), BRASS)
    k.box('Timber', (-0.14, 1.853, 2.24), (0.63, 0.59, 0.1), WOOD)
    k.box('Window', (-0.14, 1.853, 2.302), (0.54, 0.48, 0.05), '#ffbb5e')
    for i in range(3):
        k.box('Stone', (-0.14, 0.058*(3-i), 2.323+0.314*i), (1.74, 0.116*(3-i), 0.334), tint('#cea87c', 1-i*0.084))
    k.box('Tile', (0, 2.706, 2.59), (5.49, 0.124, 1.48), tile, (0.245, 0, 0))
    for i in range(34):
        x = -2.64+i*0.16
        k.beam('Tile', (x, 2.966, 1.89), (x, 2.599, 3.33), 0.07, tint(tile, k.rng.uniform(0.82, 1.25)), 6)
    k.box('Timber', (0, 2.438, 3.19), (5.46, 0.183, 0.159), WOOD)
    for x in (-2.365, 2.365):
        k.box('Timber', (x, 1.253, 3.064), (0.142, 2.504, 0.142), '#a66d3f')
        k.box('Stone', (x, 0.283, 3.064), (0.36, 0.56, 0.36), SLATE)
        k.beam('Timber', (x, 2.034, 3.07), (x*0.77, 2.44, 3.07), 0.072, WOOD, 4)
        k.collide((x, 1.2, 3.064), (0.33, 2.6, 0.33))
        for n in range(2):
            xx = x*0.71+n*0.35
            k.column('Tile', xx, 3.22, -0.02, 0.42, 0.139, '#b25932', 9, 0.234)
            k.blob('Leaves', (xx, 0.55, 3.22), (0.26, 0.34, 0.26), '#789636', 7)
    k.box('Metal', (0.67, 2, 2.29), (0.24, 0.39, 0.24), IRON)
    k.box('Window', (0.67, 2, 2.31), (0.257, 0.284, 0.25), '#ffb749')
    for i in range(8):
        x = -2.42+i*0.69
        k.beam('Timber', (x, 2.76, -1.87), (x, 2.76, -2.4), 0.082, WOOD, 4)


def arch(k, item):
    color = item.get('stone', '#a79370')
    for side in (-1, 1):
        for layer in range(7):
            k.box('Stone', (side*1.73, 0.185+layer*0.37, 0), (0.71 if layer else 0.94, 0.37, 0.95), tint(color, k.rng.uniform(0.78, 1.11)))
        k.collide((side*1.73, 1.24, 0), (0.78, 2.8, 1))
        k.contact(side*1.73, 0, 1.3, 1.5)
    for i in range(17):
        a, b = i*pi/17, (i+1)*pi/17
        inner, outer = 1.37, 2.21 if i == 8 else 2.09
        points = [(r*cos(t), 2.58+r*sin(t), z) for z in (-0.5, 0.5) for t in (a, b) for r in (inner, outer)]
        center = (1.71*cos((a+b)/2), 2.58+1.71*sin((a+b)/2), 0)
        for face in ((0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5)):
            k.face('Stone', [points[n] for n in face], tint(color, k.rng.uniform(0.85, 1.1)), center)
    k.collide((0, 3.9, 0), (3.1, 1.5, 1))


def build(k, spec):
    builders = {'tower': tower, 'cottage': cottage, 'arch': arch}
    for item in spec['items']:
        x, z = item['at']
        k.transform((x, k.ground(x, z), z), item.get('yaw', 0), item.get('scale', 1))
        builders[item['type']](k, item)
