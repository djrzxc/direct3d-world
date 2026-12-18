from math import cos, hypot, sin, tau

from kit import tint
from siteplan import limits, near_path


def pine(k, x, z, h, leaves):
    rng = k.rng
    y = k.ground(x, z)
    lean = h * rng.uniform(-0.19, 0.06)
    k.collide((x, y+h*0.34, z), (h*0.094, h*0.77, h*0.094))
    k.contact(x, z, h*0.34, h*0.28)
    trunk = [(x, y-0.2, z), (x-0.037*h, y+h*0.24, z+0.015*h),
             (x+lean*0.45, y+h*0.47, z-0.053*h), (x+lean, y+h*0.72, z)]
    for i in range(3):
        k.beam('Bark', trunk[i], trunk[i+1], h*(0.058-0.012*i), '#694027', 8, h*(0.048-0.012*i))
    if k.final:
        for i in range(5):
            a = i*tau/5
            k.beam('Bark', (x, y+0.09*h, z), (x+cos(a)*0.14*h, y-0.06, z+sin(a)*0.14*h), 0.037*h, '#684226', 5, 0.011*h)
    for i in range(7 if k.final else 3):
        a = i*2.4+rng.uniform(-0.25, 0.25)
        offset = rng.uniform(0.2, 0.37)*h if i else 0
        px, pz = x + lean + offset*cos(a), z + offset*sin(a)
        py = y + h*(rng.uniform(0.67, 0.91) if i else 0.975)
        mid = ((trunk[2][0]+px)/2, py-0.15*h, (trunk[2][2]+pz)/2)
        k.beam('Bark', trunk[2 if i % 2 else 3], mid, 0.025*h, '#63412d', 6, 0.017*h)
        k.beam('Bark', mid, (px, py, pz), 0.017*h, '#795234', 6, 0.008*h)
        radius = rng.uniform(0.19, 0.28)*h
        tone = tint(leaves, 1.17 if not i else rng.uniform(0.72, 1.06))
        k.blob('Leaves', (px, py, pz), (radius, h*0.123, radius*0.92), tone, 9, 0.24, 0.31)
        if k.final:
            for j in range(7):
                angle = j*tau/7
                size = rng.uniform(0.35, 0.62)*radius
                pt = (px+radius*0.72*cos(angle), py+rng.uniform(-0.04, 0.063)*h, pz+radius*0.75*sin(angle))
                k.blob('Leaves', pt, (size, size*0.69, size), tint(tone, rng.uniform(0.76, 1.19)), 6, 0.28, 0.3)


def cypress(k, x, z, h):
    y = k.ground(x, z)
    rng = k.rng
    k.collide((x, y+h/2, z), (0.17*h, h, 0.17*h))
    k.contact(x, z, h*0.24, h*0.24)
    k.column('Bark', x, z, y-0.1, y+h*0.71, h*0.039, '#694535', 7, h*0.024)
    for i in range(12 if k.final else 3):
        along = rng.uniform(0.14, 0.84)
        width = h*(1.2-along)*0.082
        k.blob('Leaves', (x+width*cos(i), y+along*h, z+width*sin(i)), (width, h*0.21, width),
               tint('#386331', rng.uniform(0.82, 1.19)), 5, 0.28, 0.32)
    k.blob('Leaves', (x, y+h*0.54, z), (0.103*h, 0.51*h, 0.103*h), '#315b38', 6, 0.22)


def build(k, spec):
    for x, z, h in spec['trees']:
        pine(k, x, z, h, spec['leaves'])
    for x, z, h in spec.get('spires', []):
        cypress(k, x, z, h)
    if not k.final:
        return
    rng = k.rng
    rows = k.site['rows']
    for _ in range(spec.get('bushes', 0)):
        z = rng.uniform(rows[0][0], rows[-1][0])
        left, right = limits(k.site, z)
        x = rng.uniform(left, right)
        if near_path(k.site, x, z, 1.05) or any(hypot(x-u, z-v) < r+0.54 for u, v, r in k.site['pads']):
            continue
        y = k.ground(x, z)
        size = rng.uniform(0.28, 1.04)
        if rng.random() < 0.34:
            k.blob('Stone', (x, y, z), (size, size*0.69, size*0.82), tint('#9e9173', rng.uniform(0.72, 1.12)), 7)
            if size > 0.63:
                k.collide((x, y+0.12, z), (1.43*size, 0.86*size, 1.14*size))
        else:
            for i in range(4):
                r = rng.uniform(0.43, 0.79)*size
                k.blob('Leaves', (x+cos(i*1.7)*size*0.53, y+size*0.24, z+sin(i*1.7)*size*0.53),
                       (r, r*rng.uniform(0.7, 1.46), r), tint(spec['leaves'], rng.uniform(0.86, 1.28)), 6)
