"""Run inside Blender. Each module gets its own editable .blend and portable GLB."""
import importlib
import json
import sys
from pathlib import Path

import bpy

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'model'))
sys.dont_write_bytecode = True
from kit import Kit


def generate():
    target, *selected = sys.argv[sys.argv.index('--') + 1:]
    target = Path(target)
    spec = json.loads((ROOT / 'scene.json').read_text(encoding='utf-8-sig'))
    for item in spec['modules']:
        name = item['id']
        if name not in selected:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.context.scene.unit_settings.system = 'METRIC'
        kit = Kit(spec, name)
        importlib.import_module(item['kind']).build(kit, item)
        kit.finish()
        bpy.ops.wm.save_as_mainfile(filepath=str(target / (name + '.blend')), compress=True)
        result = bpy.ops.export_scene.gltf(
            filepath=str(target / (name + '.glb')), export_format='GLB', export_yup=True,
            export_vertex_color='ACTIVE', export_normals=True, export_texcoords=True,
            export_animations=False, export_cameras=False, export_lights=False)
        if 'FINISHED' not in result:
            raise RuntimeError(f'Failed to export {name}')
        (target / (name + '.json')).write_text(json.dumps(kit.meta, allow_nan=False), encoding='utf-8')
        print(f'Exported {name} | {len(kit.parts)} material groups', flush=True)


if __name__ == '__main__':
    generate()
