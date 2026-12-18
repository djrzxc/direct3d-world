from kit import tint


def build(k, spec):
    x, z = spec['at']
    y = spec['waterLevel']
    k.transform((x, y, z), spec.get('yaw', 0), spec.get('scale', 1))
    k.meta['float'] = [x, y, z]
    hull = [(-1.62, -0.38), (0.45, -0.55), (1.35, -0.33), (1.99, 0), (1.35, 0.33), (0.45, 0.55), (-1.62, 0.38)]
    for bottom, top, scale, edge, color in [(-0.31, 0.36, 0.78, 1, '#573733'), (0.36, 0.49, 1, 1.045, '#f4d6a2')]:
        rings = [[(a*r, h+abs(a)**2*0.026, b*r) for a, b in hull] for r, h in [(scale, bottom), (edge, top)]]
        k.bands('Boat', rings, color)
    k.box('Boat', (-0.74, 0.62, 0), (0.98, 0.38, 0.68), '#ad603c')
    k.column('Boat', 0, 0, 0.38, 4.88, 0.048, '#60402c', 7, 0.024)
    k.beam('Boat', (-1.93, 1.04, 0), (0, 1.04, 0), 0.044, '#8f5933', 6)
    for side, foot, edge, height in [(-1, 1.11, -1.88, 4.68), (1, 0.96, 1.58, 3.87)]:
        a, b, c = (0.082*side, foot, 0), (edge, foot+0.11, 0), (0.075*side, height, 0)
        mid = (edge*0.36, foot+(height-foot)*0.32, 0.279)
        for i, tri in enumerate([(a, b, mid), (b, c, mid), (c, a, mid)]):
            shade = tint('#fff2cb', 1-0.087*i)
            k.face('Canvas', tri, shade)
            k.face('Canvas', tri[::-1], shade)
        k.beam('Boat', c, b, 0.014, '#935f3d', 4)
    flag = [(0, 4.87, 0), (-0.72, 4.69, 0.09), (0, 4.53, 0)]
    for face in (flag, flag[::-1]):
        k.face('Canvas', face, '#ee4b31')
