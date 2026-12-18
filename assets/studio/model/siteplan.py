"""Metres in right-handed Three coordinates. Ground rows run from far to near."""
from math import cos, hypot, sin


def limits(site, z):
    rows = site['rows']
    for a, b in zip(rows, rows[1:]):
        if a[0] <= z <= b[0]:
            t = (z - a[0]) / (b[0] - a[0])
            return a[1] + (b[1] - a[1])*t, a[2] + (b[2] - a[2])*t
    raise ValueError(f'z={z} is outside the site')


def height(site, x, z):
    ripple = 0.6*sin(x*0.46 + z*0.21) + 0.34*cos(z*0.67 - x*0.12) + 0.14*sin(x*1.1 + z)
    for px, pz, radius in site['pads']:
        ripple *= max(0, min(1, (hypot(x-px, z-pz) - radius)/1.6))
    return site['base'] + site['relief'] * ripple


def smooth_path(points, steps=6):
    extended = [points[0], *points, points[-1]]
    result = []
    for index in range(1, len(extended) - 2):
        segment = extended[index-1:index+3]
        for part in range(steps):
            t = part / steps
            result.append([0.5 * (2*b + (c-a)*t + (2*a-5*b+4*c-d)*t*t + (3*b-a-3*c+d)*t*t*t)
                           for a, b, c, d in zip(*segment)])
    return result + [points[-1]]


def near_path(site, x, z, extra=0.0):
    for path in site['paths']:
        for a, b in zip(path['points'], path['points'][1:]):
            dx, dz = b[0] - a[0], b[1] - a[1]
            t = max(0, min(1, ((x-a[0])*dx + (z-a[1])*dz) / max(dx*dx + dz*dz, 1e-8)))
            if hypot(x-a[0]-dx*t, z-a[1]-dz*t) < path['width']/2 + extra:
                return True
    return False
