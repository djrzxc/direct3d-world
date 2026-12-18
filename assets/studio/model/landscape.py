from math import atan2, ceil, cos, hypot, sin, tau

from kit import tint
from siteplan import limits, smooth_path


def meadow(k, spec):
    rows = k.site['rows']
    step = 0.78 if k.final else 2.2
    columns = ceil(max(right-left for _, left, right in rows)/step)
    depths = []
    for a, b in zip(rows, rows[1:]):
        count = ceil((b[0]-a[0])/step)
        depths.extend(a[0] + i*(b[0]-a[0])/count for i in range(count))
    depths.append(rows[-1][0])
    grid = []
    for z in depths:
        left, right = limits(k.site, z)
        line = []
        for i in range(columns+1):
            x = left + (right-left)*i/columns
            line.append((x, k.ground(x, z), z))
        grid.append(line)
    for a, b in zip(grid, grid[1:]):
        for i in range(columns):
            x, _, z = a[i]
            value = 1 + 0.072*sin(x*0.94+z*0.72) + 0.08*cos(x*0.51-z*0.47) + k.rng.uniform(-0.035, 0.035)
            k.face('Ground', (a[i], b[i], b[i+1], a[i+1]), tint(spec['grass'], value))
    return [line[0] for line in grid] + grid[-1][1:] + [line[-1] for line in grid[-2::-1]] + grid[0][-2:0:-1]


def bluffs(k, spec, rim):
    rng = k.rng
    low = spec['waterLevel'] - 0.8
    point = rim[0]
    for i, a in enumerate(rim):
        b = rim[i-1]
        base_a = (a[0], low, a[2])
        base_b = (b[0], low, b[2])
        k.face('Rock', (a, b, base_b, base_a), tint(spec['rock'], 0.67))
        x, y, z = a
        if hypot(x-point[0], z-point[2]) < rng.uniform(0.83, 1.45):
            continue
        point = a
        radius = rng.uniform(0.94, 1.54)
        width = radius*rng.uniform(0.7, 1.22)
        angle = rng.random()*tau
        top = y + rng.uniform(-0.23, 0.08)
        lean = rng.uniform(-0.88, 0.88)
        layers = rng.randint(2, 4) if k.final else 1
        for level in range(layers):
            h0 = low + (top-low)*level/layers
            h1 = low + (top-low)*(level+1)/layers
            rings = []
            for h, factor in ((h0-0.24, 1.02), (h1-0.27, 1), (h1, 0.82)):
                f = (h-top)/(top-low)
                ring = []
                for n in range(7):
                    ang = angle+tau*n/7
                    amp = factor*rng.uniform(0.83, 1.1)*(1-f*0.42)
                    ring.append((x + lean*f + cos(ang)*radius*amp, h + 0.17*sin(ang*2+angle), z + sin(ang)*width*amp))
                rings.append(ring)
            color = tint(spec['rock'], rng.uniform(0.81, 1.17)*(0.74+0.26*(level+1)/layers))
            k.bands('Rock', rings, color, variation=0.075, shadow=0.18)
        k.meta['reefs'].append([x-lean, z, radius*1.24])
        if k.final and rng.random() < 0.64:
            k.blob('GrassBank', (x, y-0.07, z), (radius*0.83, 0.21, width*0.78), tint(spec['grass'], rng.uniform(0.7, 1.0)))


def trail(k, spec, path, offset):
    rng = k.rng
    centers = smooth_path(path['points'])
    k.meta.setdefault('paths', []).append({'points': centers, 'width': path['width']})
    last = None
    for i, (x, z) in enumerate(centers):
        a = centers[max(i-1, 0)]
        b = centers[min(i+1, len(centers)-1)]
        length = hypot(b[0]-a[0], b[1]-a[1])
        if length < 0.001:
            continue
        nx, nz = (a[1]-b[1])/length, (b[0]-a[0])/length
        w = path['width'] * rng.uniform(0.44, 0.53)
        row = []
        for f in (-1, -0.66, 0, 0.66, 1):
            u, v = x+f*w*nx, z+f*w*nz
            row.append((u, k.ground(u, v)+0.039+offset, v))
        if last:
            for n in range(4):
                col = tint(spec['path'], rng.uniform(0.93, 1.05) * (0.93 if n in (0, 3) else 1))
                k.face('Dirt', (last[n], last[n+1], row[n+1], row[n]), col, (x, -1000, z))
        last = row
        if not k.final:
            continue
        for _ in range(8):
            side = rng.choice((-1, 1))*rng.uniform(0.68, 1.19)
            u, v = x+side*w*nx+rng.uniform(-0.2, 0.2), z+side*w*nz+rng.uniform(-0.2, 0.2)
            r = rng.uniform(0.025, 0.135)
            k.blob('Gravel', (u, k.ground(u, v)+0.035+offset, v), (r, r*0.32, r*0.8), tint(spec['path'], rng.uniform(0.66, 1.14)), 4)
        if i % 2 == 0:
            u, v = x+rng.uniform(-0.34, 0.34), z+rng.uniform(-0.16, 0.16)
            k.blob('Gravel', (u, k.ground(u, v)+0.045+offset, v), (rng.uniform(0.19, 0.39), 0.044, 0.23), tint(spec['path'], rng.uniform(0.86, 1.1)), 6)


def fence(k, points):
    rng = k.rng
    previous = None
    for x, z in points:
        y = k.ground(x, z)
        h = rng.uniform(0.91, 1.09)
        k.box('Timber', (x, y+h/2-0.04, z), (0.145, h+0.15, 0.15), '#754728', (rng.uniform(-0.09, 0.09), rng.random(), 0.03))
        if previous:
            px, py, pz = previous
            length = hypot(x-px, z-pz)
            angle = atan2(x-px, z-pz)
            for lift in (0.32, 0.76):
                k.beam('Timber', (px, py+lift, pz), (x, y+lift, z), 0.075, '#a87140', 5)
            k.collide(((x+px)/2, (y+py)/2+0.46, (z+pz)/2), (0.19, 1.06, length+0.1), angle)
        previous = x, y, z


def build(k, spec):
    rim = meadow(k, spec)
    bluffs(k, spec, rim)
    for i, path in enumerate(k.site['paths']):
        trail(k, spec, path, i*0.016)
    for points in k.site['fences']:
        fence(k, points)
    rng = k.rng
    for x, z, r in spec.get('reefs', []):
        for n in range(7 if k.final else 1):
            size = r if not n else r*rng.uniform(0.14, 0.57)
            px = x + (0 if not n else rng.uniform(-r*1.75, r*1.75))
            pz = z + (0 if not n else rng.uniform(-r, r))
            k.blob('Rock', (px, spec['waterLevel']-size*0.26, pz), (size, size*rng.uniform(0.56, 1.24), size*0.8), tint(spec['rock'], rng.uniform(0.47, 0.78)))
            k.meta['reefs'].append([px, pz, size*0.91])
    for x, z, radius, high in spec.get('ridges', []):
        for n in range(13):
            t = (n-6)/6
            h = high*(1.1-abs(t)*0.65)*rng.uniform(0.58, 1.16)
            y = spec['waterLevel'] - 2
            width = radius*rng.uniform(0.21, 0.37)
            k.blob('Distant', (x+radius*t, y, z+rng.uniform(-0.16, 0.16)*radius), (width, h+1.6, width*0.77), rng.choice(['#42776d', '#6c9074', '#426867', '#647f70']), 9, 0.32)
