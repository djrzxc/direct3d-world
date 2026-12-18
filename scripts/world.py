"""Install the Direct3D workshop, create projects and exchange Blender modules."""
import argparse
import hashlib
import json
import os
import re
import shutil
import tempfile
from contextlib import contextmanager
from pathlib import Path

SKILL = Path(__file__).resolve().parents[1]
ASSETS = SKILL / 'assets'
IGNORE = shutil.ignore_patterns('.world', '__pycache__', '*.pyc', 'dist', 'obj', 'bin', '.tools')
IDENTIFIER = re.compile(r'[a-z][a-z0-9_-]{0,55}')


@contextmanager
def project_files(directory):
    """Serialize library operations against the scene CLI using the same OS lock."""
    path = directory.resolve()
    if not (path / 'scene.json').is_file():
        raise SystemExit(f'找不到项目 {path}')
    (path / '.world').mkdir(exist_ok=True)
    with (path / '.world/lock').open('a+b') as handle:
        try:
            if os.name == 'nt':
                import msvcrt
                msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(handle.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError as exc:
            raise SystemExit(f'项目正在构建 {path}') from exc
        spec = json.loads((path / 'scene.json').read_text(encoding='utf-8-sig'))
        yield path, spec


def dependencies(root, module):
    if not IDENTIFIER.fullmatch(module['kind']):
        raise SystemExit('模块类型无效')
    model = (root / 'model').resolve()
    if not model.is_relative_to(root.resolve()):
        raise SystemExit('资产目录超出项目范围')
    result = {}
    for name in [module['kind'] + '.py', *module.get('inputs', [])]:
        file = (model / name).resolve()
        if not file.is_relative_to(model) or not file.is_file():
            raise SystemExit(f'无法读取模块依赖 {name}')
        result[file.relative_to(model)] = file.read_bytes()
    return result


def hashes(content):
    return {key.as_posix(): hashlib.sha256(data).hexdigest() for key, data in content.items()}


def save_module(args):
    target = args.folder.resolve()
    if target.exists():
        raise SystemExit('请选择新的资产版本目录')
    with project_files(args.project) as (root, scene):
        module = next((item for item in scene['modules'] if item['id'] == args.id), None)
        if not module:
            raise SystemExit(f'没有名为 {args.id} 的模块')
        content = dependencies(root, module)
        record = {'version': scene['version'], 'from': scene['title'], 'module': module, 'files': hashes(content)}
        target.parent.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=target.parent) as tmp:
            directory = Path(tmp) / 'asset'
            for key, data in content.items():
                output = directory / 'model' / key
                output.parent.mkdir(parents=True, exist_ok=True)
                output.write_bytes(data)
            (directory / 'module.json').write_text(json.dumps(record, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
            directory.rename(target)
    return target


def add_module(args):
    folder = args.folder.resolve()
    entry = json.loads((folder / 'module.json').read_text(encoding='utf-8-sig'))
    module = entry['module']
    content = dependencies(folder, module)
    if hashes(content) != entry['files']:
        raise SystemExit('资产内容已变化，请重新保存模块后再导入')
    with project_files(args.project) as (root, scene):
        if scene['version'] != entry['version']:
            raise SystemExit('项目与模块的规格版本不同')
        module['id'] = args.id or module['id']
        if not IDENTIFIER.fullmatch(module['id']) or any(item['id'] == module['id'] for item in scene['modules']):
            raise SystemExit('请用 --id 指定尚未使用的模块 id')
        pending = []
        for key, data in content.items():
            dest = (root / 'model' / key).resolve()
            if not dest.is_relative_to(root / 'model') or (dest.exists() and dest.read_bytes() != data):
                raise SystemExit(f'已有同名不同版本的文件或路径冲突 {key}')
            if not dest.exists():
                pending.append((dest, data))
        scene['modules'].append(module)
        with tempfile.TemporaryDirectory(dir=root / '.world') as tmp:
            draft = Path(tmp) / 'scene.json'
            draft.write_text(json.dumps(scene, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
            # Publish the manifest last. A retry reuses identical dependencies.
            for dest, data in pending:
                dest.parent.mkdir(parents=True, exist_ok=True)
                staged = Path(tmp) / 'dependency'
                staged.write_bytes(data)
                staged.rename(dest)
            draft.replace(root / 'scene.json')
        return root / 'scene.json'


def local_sdk():
    for folder in (SKILL, *SKILL.parents):
        dotnet = folder / '.tools/dotnet/dotnet.exe'
        if dotnet.is_file():
            return dotnet
    hint = SKILL / 'sdk.local'
    if hint.is_file():
        dotnet = Path(hint.read_text(encoding='utf-8').strip())
        if dotnet.is_file():
            return dotnet


def install():
    base = Path(os.environ.get('CODEX_HOME') or Path.home() / '.codex') / 'skills'
    # GitHub names downloaded source folders after the branch or tag.
    destination = base / 'direct3d-world'
    if destination.resolve() == SKILL:
        return destination
    if destination.exists():
        raise SystemExit(f'目标已存在，请先确认版本并备份 {destination}')
    base.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=base) as staging:
        src = Path(staging) / destination.name
        src.mkdir()
        shutil.copy2(SKILL / 'SKILL.md', src)
        for name in ('agents', 'assets', 'references', 'scripts'):
            shutil.copytree(SKILL / name, src / name, ignore=IGNORE)
        if sdk := local_sdk():
            (src / 'sdk.local').write_text(str(sdk), encoding='utf-8')
        src.rename(destination)
    return destination


def init(args):
    target = args.path.resolve()
    if target.exists() and (not target.is_dir() or any(target.iterdir())):
        raise SystemExit(f'请选择新目录或空目录，已有文件 {target}')
    if target.is_relative_to(ASSETS):
        raise SystemExit('请在模板目录之外创建项目')
    preset = ASSETS / 'presets' / f'{args.preset}.json'
    scene = json.loads(preset.read_text(encoding='utf-8'))
    if args.title:
        scene['title'] = args.title
    if args.seed is not None:
        scene['seed'] = args.seed
    target.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=target.parent) as staging:
        src = shutil.copytree(ASSETS / 'studio', Path(staging) / 'project', ignore=IGNORE)
        if sdk := local_sdk():
            (src / '.world').mkdir()
            (src / '.world/sdk.local').write_text(str(sdk), encoding='utf-8')
        refs = src / 'references'
        refs.mkdir()
        scene['references'] = []
        for index, image in enumerate(args.reference, 1):
            ext = image.suffix.lower()
            if ext not in ('.png', '.jpg', '.jpeg', '.webp') or not image.is_file():
                raise SystemExit(f'找不到可用参考图 {image}')
            saved = refs / f'{index:02d}-{image.name}'
            shutil.copyfile(image, saved)
            scene['references'].append(saved.relative_to(src).as_posix())
        brief = args.brief_file.read_text(encoding='utf-8-sig') if args.brief_file else args.brief
        (src / 'brief.md').write_text((brief or scene['art']['intent']).strip() + '\n', encoding='utf-8')
        (src / 'scene.json').write_text(json.dumps(scene, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
        if target.exists():
            target.rmdir()  # The OS also checks that the target is still empty.
        src.rename(target)
    return target


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest='action', required=True)
    commands.add_parser('install', help='安装到本机 Codex Skills 目录').set_defaults(handler=lambda args: install())
    save = commands.add_parser('save-module', help='保存可复用生成器、配置和显式依赖到新目录')
    save.add_argument('project', type=Path)
    save.add_argument('id')
    save.add_argument('folder', type=Path)
    save.set_defaults(handler=save_module)
    add = commands.add_parser('add-module', help='复用已保存的资产模块')
    add.add_argument('project', type=Path)
    add.add_argument('folder', type=Path)
    add.add_argument('--id')
    add.set_defaults(handler=add_module)
    create = commands.add_parser('init', help='生成可独立编辑、构建和验收的项目')
    create.set_defaults(handler=init)
    create.add_argument('path', type=Path)
    create.add_argument('--preset', choices=sorted(p.stem for p in (ASSETS / 'presets').glob('*.json')), default='grove')
    create.add_argument('--title')
    create.add_argument('--seed', type=int)
    brief = create.add_mutually_exclusive_group()
    brief.add_argument('--brief')
    brief.add_argument('--brief-file', type=Path)
    create.add_argument('--reference', action='append', type=Path, default=[])
    args = parser.parse_args()
    print(args.handler(args))


if __name__ == '__main__':
    main()
