"""Low-poly modelling primitives grouped by material, with vertex tint and metre UVs."""
import random
from math import cos, sin, tau

import bpy
from mathutils import Euler, Matrix, Vector

from siteplan import height


def tint(color, factor=1):
    if isinstance(color, str):
        color = bytes.fromhex(color.lstrip('#'))
    return tuple(min(255, max(0, value*factor)) for value in color)


def rotate(yaw):
    return Matrix.Rotation(yaw, 3, 'Y')


class Part:
    def __init__(self, name):
        self.name = name
        self.vertices = []
        self.faces = []
        self.colors = []
        self.uvs = []

    def polygon(self, points, color):
        normal = (points[1] - points[0]).cross(points[2] - points[0])
        if normal.length_squared < 1e-14:
            return
        axes = sorted(range(3), key=lambda i: abs(normal[i]))[:2]
        u, v = sorted(axes)
        self.faces.append(tuple(range(len(self.vertices), len(self.vertices) + len(points))))
        rgb = tint(color)
        rgba = (*[c / 255.0 for c in rgb], 1.0)
        for x, y, z in points:
            self.vertices.append((x, -z, y))
            self.colors.extend(rgba)
            self.uvs.extend(((x, y, z)[u], (x, y, z)[v]))

    def commit(self):
        data = bpy.data.meshes.new(self.name)
        data.from_pydata(self.vertices, [], self.faces)
        data.update()
        uv = data.uv_layers.new(name='Meters')
        uv.data.foreach_set('uv', self.uvs)
        colors = data.color_attributes.new(name='Tint', type='BYTE_COLOR', domain='CORNER')
        colors.data.foreach_set('color_srgb', self.colors)
        data.color_attributes.active_color = colors
        material = bpy.data.materials.new(self.name)
        material.use_nodes = True
        material.use_backface_culling = True
        shader = material.node_tree.nodes.get('Principled BSDF')
        shader.inputs['Roughness'].default_value = {'Metal': 0.37, 'Light': 0.18, 'Window': 0.22}.get(self.name, 0.87)
        shader.inputs['Metallic'].default_value = 0.35 if self.name == 'Metal' else 0
        paint = material.node_tree.nodes.new('ShaderNodeVertexColor')
        paint.layer_name = 'Tint'
        material.node_tree.links.new(paint.outputs['Color'], shader.inputs['Base Color'])
        data.materials.append(material)
        obj = bpy.data.objects.new(self.name, data)
        bpy.context.collection.objects.link(obj)


class Kit:
    def __init__(self, spec, name):
        self.site = spec['site']
        self.final = spec['detail'] == 'final'
        self.rng = random.Random(f"{spec['seed']}:{name}")
        self.parts = {}
        self.transform()
        self.meta = {'id': name, 'colliders': [], 'lights': [], 'contacts': [], 'reefs': []}

    def ground(self, x, z):
        return height(self.site, x, z)

    def transform(self, origin=(0, 0, 0), yaw=0, scale=1):
        self.origin = Vector(origin)
        self.rotation = rotate(yaw) * scale
        self.yaw = yaw
        self.scale = scale

    def world(self, point):
        return self.origin + self.rotation @ Vector(point)

    def collide(self, center, size, yaw=0):
        self.meta['colliders'].append({'at': list(self.world(center)), 'size': [v*self.scale for v in size], 'yaw': self.yaw + yaw})

    def contact(self, x, z, rx, rz):
        px, _, pz = self.world((x, 0, z))
        self.meta['contacts'].append([px, self.ground(px, pz) + 0.058, pz, rx*self.scale, rz*self.scale, self.yaw])

    def light(self, point, kind, switch):
        self.meta['lights'].append({'at': list(self.world(point)), 'kind': kind, 'switch': list(self.world(switch))})

    def face(self, material, points, color, interior=None):
        corners = [Vector(p) for p in points]
        if interior is not None:
            normal = (corners[1]-corners[0]).cross(corners[2]-corners[0])
            if normal.dot(corners[0]-Vector(interior)) < 0:
                corners.reverse()
        if material not in self.parts:
            self.parts[material] = Part(material)
        self.parts[material].polygon([self.world(p) for p in corners], color)

    def box(self, mat, center, size, color, angles=(0, 0, 0)):
        basis = Euler(angles, 'XYZ').to_matrix()
        middle = Vector(center)
        x, y, z = (s/2 for s in size)
        p = [middle + basis @ Vector((a, b, c)) for a in (-x, x) for b in (-y, y) for c in (-z, z)]
        for face in ((0, 1, 3, 2), (4, 6, 7, 5), (1, 5, 7, 3), (0, 2, 6, 4), (2, 3, 7, 6), (0, 4, 5, 1)):
            self.face(mat, [p[i] for i in face], color)

    def beam(self, mat, start, end, radius, color, sides=7, tip=None):
        a, b = Vector(start), Vector(end)
        axis = (b-a).normalized()
        u = axis.orthogonal().normalized()
        v = axis.cross(u)
        if tip is None:
            tip = radius
        offsets = [cos(tau*i/sides)*u + sin(tau*i/sides)*v for i in range(sides)]
        lower = [a + radius*d for d in offsets]
        upper = [b + tip*d for d in offsets]
        self.face(mat, lower[::-1], color)
        self.face(mat, upper, color)
        for i in range(sides):
            self.face(mat, (lower[i-1], lower[i], upper[i], upper[i-1]), color)

    def column(self, mat, x, z, bottom, top, radius, color, sides=24, tip=None):
        self.beam(mat, (x, bottom, z), (x, top, z), radius, color, sides, tip)

    def bands(self, mat, rings, color, variation=0.04, shadow=0.0):
        """Rings are in bottom-to-top order, positive x towards positive z."""
        self.face(mat, rings[0], tint(color, 1-shadow))
        self.face(mat, rings[-1][::-1], tint(color, 1.04))
        for layer, (lo, hi) in enumerate(zip(rings, rings[1:])):
            for i in range(len(lo)):
                factor = 1 - shadow*(1-layer/max(1, len(rings)-2)) + self.rng.uniform(-variation, variation)
                self.face(mat, (lo[i], lo[i-1], hi[i-1], hi[i]), tint(color, factor))

    def blob(self, mat, center, radii, color, sides=7, jitter=0.18, shadow=0.14):
        x, y, z = center
        rx, ry, rz = radii
        phase = self.rng.random() * tau
        rings = []
        for h, width in ((-0.92, 0.6), (0.12, 1), (0.88, 0.56)):
            ring = []
            for i in range(sides):
                angle = phase + tau*i/sides + h*0.17
                scale = width * self.rng.uniform(1-jitter, 1+jitter)
                ring.append((x + rx*scale*cos(angle), y + ry*(h+self.rng.uniform(-0.12, 0.12)), z + rz*scale*sin(angle)))
            rings.append(ring)
        self.bands(mat, rings, color, 0.055, shadow)

    def finish(self):
        for part in self.parts.values():
            part.commit()
