"""Direct3D 11 scene builder. Run with Python 3.10+ on Windows x64."""
import argparse
import contextlib
import hashlib
import json
import math
import os
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import time
import zipfile
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parent
WORK = ROOT / '.world'
RUNS = ROOT / 'runs'
STATE = ROOT / 'state.json'
SOURCES = ('brief.md', 'scene.json', 'model', 'engine', 'shaders', 'tools', 'references', 'world.py')
NAME = re.compile(r'[a-z][a-z0-9_-]{0,55}')


def now():
    return datetime.now(timezone.utc).isoformat(timespec='seconds')


def read(path, default=None):
    if not path.exists() and default is not None:
        return default
    return json.loads(path.read_text(encoding='utf-8-sig'))


def write(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_suffix('.tmp')
    tmp.write_text(json.dumps(data, ensure_ascii=False, indent=2, allow_nan=False) + '\n', encoding='utf-8')
    tmp.replace(path)


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


@contextlib.contextmanager
def lock():
    WORK.mkdir(exist_ok=True)
    with (WORK / 'lock').open('a+b') as handle:
        try:
            if os.name == 'nt':
                import msvcrt
                msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(handle.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError as exc:
            raise ValueError('另一个进程正在修改项目') from exc
        yield


def files(base=ROOT):
    for name in SOURCES:
        item = base / name
        for path in sorted(item.rglob('*')) if item.is_dir() else [item]:
            if path.is_file() and not {'__pycache__', 'bin', 'obj', '.vs'}.intersection(path.relative_to(base).parts) and path.suffix not in ('.pyc', '.blend1'):
                yield path


def signature(paths, config=None):
    digest = hashlib.sha256(json.dumps(config, sort_keys=True, ensure_ascii=False).encode())
    for path in paths:
        digest.update(path.relative_to(ROOT).as_posix().encode() + b'\0')
        digest.update(hashlib.sha256(path.read_bytes()).digest())
    return digest.hexdigest()


def output_signature(spec, number):
    folder = RUNS / f'{number:03d}'
    paths = [ROOT / 'dist/World.exe', ROOT / 'dist/scene.json', folder / 'report.json', folder / 'source.zip']
    paths.extend(sorted(p for p in (ROOT / 'dist').rglob('*') if p.is_file() and p not in paths))
    paths.extend(sorted(folder.glob('_*.png')))
    paths.extend(folder / (view['id'] + '.png') for view in spec['cameras'])
    for module in spec['modules']:
        paths.extend(WORK / 'models' / (module['id'] + ext) for ext in ('.blend', '.glb', '.json'))
    return signature(paths) if all(path.is_file() for path in paths) else None


def reusable(state, spec):
    if state['phase'] not in ('review', 'accepted', 'revise') or not state.get('outputs'):
        return False
    return state['outputs'] == output_signature(spec, state['lastCapture'])


def snapshot(target):
    target.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(target, 'x', compression=zipfile.ZIP_DEFLATED) as archive:
        for path in files():
            archive.write(path, path.relative_to(ROOT))


def restore(number, state):
    archive = RUNS / f'{number:03d}' / 'source.zip'
    require(archive.is_file(), f'找不到第 {number} 轮快照')
    safety = WORK / 'backups' / f'before-restore-{time.time_ns()}.zip'
    with tempfile.TemporaryDirectory(dir=WORK) as stage:
        stage = Path(stage)
        with zipfile.ZipFile(archive) as saved:
            for entry in saved.namelist():
                path = Path(entry)
                require(not path.is_absolute() and '..' not in path.parts and path.parts[0] in SOURCES, '快照路径异常')
            saved.extractall(stage)
        validate(read(stage / 'scene.json'), stage)
        snapshot(safety)
        old = stage / 'previous'
        old.mkdir()
        exchanged = []
        try:
            for name in SOURCES:
                current = ROOT / name
                if current.exists():
                    current.rename(old / name)
                exchanged.append(name)
                if (stage / name).exists():
                    (stage / name).rename(current)
        except Exception:
            for name in reversed(exchanged):
                if (ROOT / name).exists():
                    (ROOT / name).rename(stage / name)
                if (old / name).exists():
                    (old / name).rename(ROOT / name)
            raise
    state.pop('error', None)
    state.pop('lastReview', None)
    state.update(phase='restored', next='run', restored=number, source=signature(files()), backup=str(safety.relative_to(ROOT)))
    print(f'已还原第 {number} 轮源码。原稿已备份到 {safety}，执行 run 重建输出')


def vector(value, length):
    return isinstance(value, list) and len(value) == length and all(
        isinstance(n, (int, float)) and math.isfinite(n) for n in value)


def validate(spec, base=ROOT):
    require(spec['version'] == 1 and spec['detail'] in ('blockout', 'final'), '检查 version 和 detail')
    require(isinstance(spec['seed'], int) and -2**31 <= spec['seed'] < 2**31 and spec['title'].strip(), '标题或种子无效')
    for name in spec['references']:
        path = (base / name).resolve()
        require(path.is_relative_to((base / 'references').resolve()) and path.is_file(), f'缺少参考图 {name}')
    for key in ['modules', 'cameras']:
        ids = [entry['id'] for entry in spec[key]]
        require(ids and len(ids) == len(set(ids)) and all(NAME.fullmatch(k) for k in ids), f'{key} 需要唯一的英文小写 id')
    for mod in spec['modules']:
        require(NAME.fullmatch(mod['kind']) and (base / 'model' / (mod['kind'] + '.py')).is_file(), f"找不到模块 {mod['kind']}")
    rows = spec['site']['rows']
    require(len(rows) >= 2 and all(vector(row, 3) and row[1] < row[2] for row in rows), '地形行格式为 [z, left, right]')
    require(all(a[0] < b[0] for a, b in zip(rows, rows[1:])), '地形行必须按 z 递增')
    for camera in spec['cameras']:
        require(vector(camera['eye'], 3) and vector(camera['target'], 3) and camera['eye'] != camera['target'], '机位坐标不合法')
        require(8 <= camera['fov'] <= 110 and camera['time'] in ['day', 'dusk', 'night'], '机位视场角或时段不合法')
        for marker in camera.get('markers', []):
            require(vector(marker['at'], 3) and vector(marker['rect'], 4), '锚点需要世界坐标和归一化矩形')
            x0, y0, x1, y1 = marker['rect']
            require(0 <= x0 < x1 <= 1 and 0 <= y0 < y1 <= 1, f"锚点矩形越界 {marker['id']}")
    require(vector(spec['spawn']['at'], 2) and vector(spec['spawn']['look'], 2), '出生点和朝向需要 [x,z]')
    require(spec['spawn']['at'] != spec['spawn']['look'], '出生方向与位置重合')
    spawn = spec['spawn']
    require(all(vector(p, 2) for p in spawn.get('route', [])), 'spawn.route 需要 [x,z] 经过点')
    if 'interact' in spawn:
        require(spawn.get('route') and any(m['id'] == spawn['interact'] for m in spec['modules']), '请检查 spawn.route 与 interact 目标模块')
    for key in ['grass', 'flowers', 'birds']:
        n = spec['environment'][key]
        require(isinstance(n, int) and n >= 0, f'数量无效 {key}')
    require(vector(spec['environment']['sun'], 3) and spec['environment']['sun'][1] > 0, 'sun 需要向上的三维向量')
    require(not spec['environment']['flowers'] or spec['environment']['bloomColors'], '请为野花指定颜色')
    require((base / 'engine/World.csproj').is_file() and (base / 'shaders/World.hlsl').is_file(), '缺少原生工程或 HLSL 入口')
    for key in ['maxRuns', 'seconds', 'tokens', 'paidUSD']:
        n = spec['budget'][key]
        require(isinstance(n, (int, float)) and math.isfinite(n) and n >= 0, f'预算无效 {key}')
    q = spec['quality']
    require(all(isinstance(q[k], int) for k in ('width', 'height', 'frames')) and 320 <= q['width'] <= 4096 and 200 <= q['height'] <= 4096 and 10 <= q['frames'] <= 600, '验收分辨率或帧数超出范围')
    for key in ['drawCalls', 'triangles', 'bundleMiB', 'p95ms', 'loadMs']:
        require(math.isfinite(q[key]) and q[key] > 0, f'验收上限无效 {key}')


def executable(env, names, patterns):
    if os.environ.get(env):
        explicit = shutil.which(os.environ[env])
        require(explicit, f'找不到 {env} 指向的程序')
        return explicit
    for name in names:
        if result := shutil.which(name):
            return result
    for folder, pattern in patterns:
        if folder and (matches := sorted(Path(folder).glob(pattern))):
            return str(matches[-1])
    return None


def environment():
    blender = executable('BLENDER_BIN', ['blender'], [
        (os.getenv('ProgramFiles'), 'Blender Foundation/Blender */blender.exe'),
        ('D:/Blender', 'Blender */blender.exe')])
    hint = WORK / 'sdk.local'
    local = [hint.read_text(encoding='utf-8').strip()] if hint.is_file() else []
    local.extend(str(folder / '.tools/dotnet/dotnet.exe') for folder in (ROOT, *ROOT.parents))
    dotnet = executable('DOTNET_BIN', [*local, 'dotnet'], [(os.getenv('DOTNET_ROOT'), 'dotnet.exe')])
    return {'blender': blender, 'dotnet': dotnet}


def build_environment(dotnet):
    process = os.environ.copy()
    sdk = Path(dotnet).resolve().parent
    cache = sdk.parent if sdk.parent.name == '.tools' else WORK / 'dotnet-cache'
    process.update(DOTNET_ROOT=str(sdk), DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_NOLOGO='1')
    process.setdefault('DOTNET_CLI_HOME', str(cache / 'cli'))
    process.setdefault('NUGET_PACKAGES', str(cache / 'packages'))
    process.setdefault('NUGET_HTTP_CACHE_PATH', str(cache / 'http'))
    process.setdefault('DOTNET_BUNDLE_EXTRACT_BASE_DIR', str(cache / 'bundles'))
    return process


def sdk_version(dotnet):
    require(os.name == 'nt' and dotnet, '需要 Windows x64 和 .NET 10 SDK，可设置 DOTNET_BIN')
    version = subprocess.check_output([dotnet, '--version'], cwd=ROOT, text=True, env=build_environment(dotnet)).strip()
    require(int(version.split('.')[0]) >= 10, '需要 .NET 10 或更新版本的 SDK')
    return version


def inspect_glb(path):
    raw = path.read_bytes()
    magic, version, size, length, kind = struct.unpack_from('<4sIII4s', raw)
    require(magic == b'glTF' and version == 2 and size == len(raw) and kind == b'JSON', f'无效 GLB {path}')
    gltf = json.loads(raw[20:20 + length])
    require(not any('uri' in b for b in gltf['buffers'] + gltf.get('images', [])), 'GLB 含外部资源')
    triangles = 0
    for mesh in gltf['meshes']:
        for part in mesh['primitives']:
            attrs = part['attributes']
            require({'POSITION', 'NORMAL', 'COLOR_0', 'TEXCOORD_0'} <= attrs.keys(), f"{path.name} 缺少顶点属性 {list(attrs)}")
            require(0 <= part['material'] < len(gltf['materials']), '材质索引越界')
            pos = gltf['accessors'][attrs['POSITION']]
            require(all(math.isfinite(v) for v in pos['min'] + pos['max']), '模型包含非有限坐标')
            triangles += gltf['accessors'][part['indices']]['count'] // 3
    require(triangles > 0, '导出模型为空')
    return {'triangles': triangles, 'bytes': size, 'meshes': len(gltf['meshes'])}


def check_budget(state, spec, runs=0, tokens=0, paid=0):
    budget = spec['budget']
    additions = {'maxRuns': runs, 'tokens': tokens, 'paidUSD': paid, 'seconds': 0}
    for key, amount in additions.items():
        used = state['usage'].get(key, 0)
        require(amount >= 0 and used + amount <= budget[key], f'预算不足 {key}，已用 {used}，申请 {amount}，上限 {budget[key]}')


def models(spec, env, execute):
    require(env['blender'], '需要 Blender，可设置 BLENDER_BIN')
    cache = WORK / 'models'
    cache.mkdir(exist_ok=True)
    manifest = {}
    dirty = []
    shared = [ROOT / name for name in ('tools/generate.py', 'model/kit.py', 'model/siteplan.py')]
    version = [env['blender'], Path(env['blender']).stat().st_mtime_ns]
    for mod in spec['modules']:
        name = mod['id']
        sources = [*shared, ROOT / 'model' / (mod['kind'] + '.py')]
        for rel in mod.get('inputs', []):
            dep = (ROOT / 'model' / rel).resolve()
            require(dep.is_relative_to(ROOT / 'model') and dep.is_file(), f'额外建模输入不存在 {rel}')
            sources.append(dep)
        key = signature(sources, [version, spec['site'], spec['seed'], spec['detail'], mod])
        outputs = [cache / (name + ext) for ext in ['.glb', '.blend', '.json']]
        record = read(cache / f'{name}.cache', {})
        if record.get('key') != key or not all(p.is_file() for p in outputs) or record.get('outputs') != signature(outputs):
            dirty.append(name)
        manifest[name] = {'key': key, 'files': outputs}
    print('重建模块', dirty or '无，使用已有模型', flush=True)
    with tempfile.TemporaryDirectory(dir=WORK) as temp:
        stage = Path(temp)
        if dirty:
            execute([env['blender'], '--background', '--factory-startup', '--python-exit-code', '1',
                     '--python', str(ROOT / 'tools/generate.py'), '--', str(stage), *dirty])
        for name, mod in manifest.items():
            paths = [stage / p.name for p in mod['files']] if name in dirty else mod['files']
            mod['stats'] = inspect_glb(paths[0])
            require(paths[1].stat().st_size > 64 and read(paths[2])['id'] == name, f'{name} 输出不完整')
        for name in dirty:
            for path in manifest[name]['files']:
                (stage / path.name).replace(path)
            write(cache / f'{name}.cache', {'key': manifest[name]['key'], 'outputs': signature(manifest[name]['files'])})
    config = {k: spec[k] for k in ['seed', 'site', 'detail', 'modules']}
    ready = WORK / 'models.ready'
    if dirty or read(ready, {}) != config:
        write(ready, config)
    return {'rebuilt': dirty, 'models': {name: m['stats'] for name, m in manifest.items()}}


def publish(env, execute, stage):
    version = sdk_version(env['dotnet'])
    project = ROOT / 'engine/World.csproj'
    key = signature([p for p in files() if p.is_relative_to(project.parent)], version)
    cache = WORK / 'engine/World.exe'
    record = read(cache.with_suffix('.json'), {})
    if cache.is_file() and record.get('key') == key and record.get('hash') == signature([cache]):
        print('复用原生引擎', flush=True)
        return cache, False
    artifacts = WORK / 'artifacts'
    execute([env['dotnet'], 'restore', project, '--locked-mode', '--artifacts-path', artifacts])
    execute([env['dotnet'], 'publish', project, '-c', 'Release', '--no-restore', '--artifacts-path', artifacts, '-o', stage])
    cache.parent.mkdir(exist_ok=True)
    (stage / 'World.exe').replace(cache)
    write(cache.with_suffix('.json'), {'key': key, 'hash': signature([cache])})
    return cache, True


def build(spec, env, execute, digest, only_models=False):
    info = models(spec, env, execute)
    if only_models:
        return info
    with tempfile.TemporaryDirectory(dir=WORK) as tmp:
        stage = Path(tmp)
        cache, info['compiled'] = publish(env, execute, stage / 'publish')
        ready = stage / 'release'
        (ready / 'models').mkdir(parents=True)
        shutil.copy2(cache, ready / 'World.exe')
        shutil.copytree(ROOT / 'shaders', ready / 'shaders')
        shutil.copy2(ROOT / 'scene.json', ready / 'scene.json')
        for module in spec['modules']:
            for ext in ['.glb', '.json']:
                shutil.copy2(WORK / 'models' / (module['id'] + ext), ready / 'models')
        info['bundleMiB'] = round(sum(p.stat().st_size for p in ready.rglob('*') if p.is_file()) / 1048576, 3)
        execute([ready / 'World.exe', '--check'])
        require(signature(files()) == digest, '构建时源码发生变化，请重新运行')
        out = ROOT / 'dist'
        old = stage / 'previous'
        if out.exists():
            require(not out.is_symlink() and out.resolve() == out and (not any(out.iterdir()) or (out / 'World.exe').is_file()), '请检查 dist 目录内的现有文件')
            out.rename(old)
        try:
            ready.rename(out)
        except OSError:
            if old.exists():
                old.rename(out)
            raise
    return info


def produce(args, state, spec):
    run = args.action == 'run'
    digest = signature(files())
    if run and not args.repeat and state.get('source') == digest and reusable(state, spec):
        print('源码未改动，复用已有结果。如需重新采样请使用 run --repeat')
        print(json.dumps(state, ensure_ascii=False, indent=2))
        return 2 if state['phase'] == 'revise' else 0
    env = environment()
    require(args.action == 'models' or env['dotnet'], '找不到 .NET SDK，可设置 DOTNET_BIN')
    check_budget(state, spec, runs=int(run))
    remaining = spec['budget']['seconds'] - state['usage'].get('seconds', 0)
    require(remaining > 0, '自动化执行时间预算已耗尽')
    start = time.monotonic()

    def execute(cmd):
        limit = remaining - (time.monotonic() - start)
        require(limit > 0, '自动化执行时间预算已耗尽')
        process = build_environment(env['dotnet']) if env['dotnet'] else os.environ.copy()
        error_log = WORK / 'error.log'
        process['WORLD_ERROR_LOG'] = str(error_log)
        error_log.unlink(missing_ok=True)
        result = subprocess.run(cmd, cwd=ROOT, timeout=limit, env=process)
        if result.returncode and error_log.exists():
            raise ValueError(error_log.read_text(encoding='utf-8-sig'))
        result.check_returncode()

    state.update(phase='building', source=digest, next=args.action)
    state.pop('error', None)
    state.pop('lastReview', None)
    if run:
        number = max([int(p.name) for p in RUNS.glob('[0-9]*') if p.name.isdigit()] + [0]) + 1
        dest = RUNS / f'{number:03d}'
        snapshot(dest / 'source.zip')
        previous = state.get('lastCapture', 0)
        state['attempt'] = number
        state['usage']['maxRuns'] = state['usage'].get('maxRuns', 0) + 1
    write(STATE, state)
    try:
        state['build'] = build(spec, env, execute, digest, args.action == 'models')
        require(signature(files()) == digest, '构建时源码发生变化，请重新运行')
        state.update(phase='models' if args.action == 'models' else 'built', next='run')
        if run:
            state.update(phase='capturing')
            write(STATE, state)
            execute([ROOT / 'dist/World.exe', '--capture', dest, '--previous', RUNS / f'{previous:03d}', '--project', ROOT])
            report = read(dest / 'report.json')
            require(signature(files()) == digest, '采样时源码发生变化，请重新运行')
            if state['build']['bundleMiB'] > spec['quality']['bundleMiB']:
                report['issues'].append('发布目录超过 quality.bundleMiB')
            report['passed'] = not report['issues']
            report.update(source=digest, build=state['build'], created=now())
            write(dest / 'report.json', report)
            state['outputs'] = output_signature(spec, number)
            require(state['outputs'], '采样未生成完整的画面与交付文件')
            state.update(lastCapture=number, phase='review' if report['passed'] else 'revise',
                         next=f'review {number}' if report['passed'] else 'fix and run')
            print(f'验收报告 {dest / "report.json"}，视觉审查待记录')
            if not report['passed']:
                print(*report['issues'], sep='\n')
                return 2
    except Exception as err:
        state.update(phase='failed', error=str(err), next=args.action)
        raise
    finally:
        state['usage']['seconds'] = round(state['usage'].get('seconds', 0) + time.monotonic() - start, 3)
        state['updated'] = now()
        write(STATE, state)
    return 0


def review(args, state, spec):
    folder = RUNS / f'{args.number:03d}'
    report = read(folder / 'report.json')
    require(args.number == state.get('lastCapture') and signature(files()) == report['source'], '只能审查与当前源文件一致的最近采样')
    require(reusable(state, spec), '项目产物、快照或截图已变化，请重新运行 run')
    require(args.note.strip(), '请记录目视判断依据')
    if args.decision == 'accept':
        require(report['passed'] and spec['detail'] == 'final', '仅通过技术验收的成品可签收')
    else:
        require(args.fix and args.fix.strip(), '请用 --fix 给出下一次修改方向')
    data = {'time': now(), 'decision': args.decision, 'note': args.note, 'fix': args.fix, 'source': report['source']}
    write(folder / 'review.json', data)
    state.update(phase='accepted' if args.decision == 'accept' else 'revise', next=args.fix or 'deliver', lastReview=data)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(required=True, dest='action')
    for name in ('doctor', 'status', 'models', 'build', 'play'):
        sub.add_parser(name)
    sub.add_parser('run').add_argument('--repeat', action='store_true', help='同版重新采样')
    assess = sub.add_parser('review')
    assess.add_argument('number', type=int)
    assess.add_argument('decision', choices=['accept', 'revise'])
    assess.add_argument('--note', required=True)
    assess.add_argument('--fix')
    sub.add_parser('restore').add_argument('number', type=int)
    charge = sub.add_parser('charge')
    charge.add_argument('--tokens', type=int, default=0)
    charge.add_argument('--usd', type=float, default=0)
    args = parser.parse_args()
    with lock():
        state = read(STATE, {'phase': 'new', 'usage': {}, 'next': 'run'})
        if args.action == 'restore':
            restore(args.number, state)
        elif args.action == 'status':
            if state.get('source') != signature(files()):
                state.update(phase='modified', next='run')
            elif state['phase'] in ('review', 'accepted', 'revise') and not reusable(state, read(ROOT / 'scene.json')):
                state.update(phase='incomplete', next='run')
            print(json.dumps(state, ensure_ascii=False, indent=2))
            return
        else:
            spec = read(ROOT / 'scene.json')
            validate(spec)
            if args.action == 'doctor':
                env = environment()
                print(json.dumps(env, ensure_ascii=False, indent=2))
                require(env['blender'], '找不到 Blender，可设置 BLENDER_BIN')
                print(f".NET SDK {sdk_version(env['dotnet'])}，场景规格校验通过")
                return
            if args.action == 'play':
                require((WORK / 'engine/World.exe').is_file(), '先执行 build 或 run')
                preview = os.environ.copy()
                preview['WORLD_ERROR_LOG'] = str(WORK / 'live.log')
                subprocess.Popen([WORK / 'engine/World.exe', '--live', ROOT], cwd=ROOT, env=preview)
                print(f'已启动预览，日志位于 {WORK / "live.log"}')
                return
            if args.action in ('run', 'build', 'models'):
                return produce(args, state, spec)
            if args.action == 'review':
                review(args, state, spec)
            if args.action == 'charge':
                check_budget(state, spec, tokens=args.tokens, paid=args.usd)
                for key, amount in [('tokens', args.tokens), ('paidUSD', args.usd)]:
                    state['usage'][key] = state['usage'].get(key, 0) + amount
                print(state['usage'])
        state['updated'] = now()
        write(STATE, state)


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (ValueError, KeyError, TypeError, OSError, subprocess.SubprocessError, struct.error, zipfile.BadZipFile) as error:
        sys.exit(f'world: {error}')
