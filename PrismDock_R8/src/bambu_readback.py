"""Windows, Python 3.10+. Run check_files.py first, then python -B src/bambu_readback.py."""

from collections import defaultdict
from itertools import chain, product
import json
import math
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory

from check_files import ROOT, PRINT, CAL, check, read_stl


BAMBU = Path(r'C:\Program Files\Bambu Studio\bambu-studio.exe')
WORK = ROOT.parent / 'tmp' / 'r8'
TOL = 0.0001  # mm, accommodates float32 rounding on the build plate
ROTATE = ((1, 0), (0, 1), (-1, 0), (0, -1))


def extent(faces):
    axes = list(zip(*set(chain.from_iterable(faces))))
    check(len(axes) == 3 and all(map(math.isfinite, chain.from_iterable(axes))), 'Invalid coordinates')
    return [(min(a), max(a)) for a in axes]


def bucket(face):
    # Nearby centroids restrict the candidate set without relying on STL facet order.
    return tuple(math.floor(sum(a) / (3 * TOL)) for a in zip(*face))


def compare_faces(source, returned, transform):
    """Match every oriented facet once, allowing cyclic changes of starting vertex."""
    cells = defaultdict(list)
    for tri in returned:
        cells[bucket(tri)].append(tri)
    maximum = 0.0
    for original in source:
        target = tuple(map(transform, original))
        i, j, k = bucket(target)
        best = math.inf
        for key in product((i-1, i, i+1), (j-1, j, j+1), (k-1, k, k+1)):
            for tri in cells.get(key, ()):
                for start in range(3):
                    err = max(math.dist(target[n], tri[(start+n) % 3]) for n in range(3))
                    if err < best:
                        best, match, cell = err, tri, key
        if best > TOL:
            return None
        cells[cell].remove(match)
        maximum = max(maximum, best)
    return maximum


def align(source, returned):
    if len(source) != len(returned):
        return None
    original, actual = extent(source), extent(returned)
    size = [hi-lo for lo, hi in actual]
    center = [sum(a)/2 for a in actual]
    x0, y0, z0 = (sum(a)/2 for a in original)
    for step, (c, s) in enumerate(ROTATE):
        axes = (1, 0, 2) if s else (0, 1, 2)
        delta = max(abs(size[n] - (original[a][1]-original[a][0])) for n, a in enumerate(axes))
        if delta > TOL:
            continue
        tx, ty, tz = center[0]-c*x0+s*y0, center[1]-s*x0-c*y0, center[2]-z0

        def place(vertex):
            x, y, z = vertex
            return (c*x-s*y+tx, s*x+c*y+ty, z+tz)

        error = compare_faces(source, returned, place)
        if error is not None:
            return dict(size_mm=[round(v, 5) for v in size], alignment_deg=step*90,
                        max_size_error_mm=round(delta, 9), max_vertex_error_mm=round(error, 9))
    return None


def read_plate(path, info, folder):
    with TemporaryDirectory(prefix='bambu_', dir=WORK) as tmp:
        proc = subprocess.run([str(BAMBU), '--export-stl', '--outputdir', tmp, str(path.resolve())],
                              creationflags=subprocess.CREATE_NO_WINDOW, cwd=tmp, timeout=180,
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        status = Path(tmp) / 'result.json'
        result = json.loads(status.read_text(encoding='utf-8-sig')) if status.exists() else {}
        check(proc.returncode == 0 and result.get('return_code') == 0,
              f'{path.name}: Bambu Studio exit {proc.returncode}, '
              f'{result.get("error_string", "missing result.json")}, {proc.stdout[-500:]!r}')
        files = sorted(p for p in Path(tmp).rglob('*') if p.is_file() and p.suffix.lower() == '.stl')
        check(len(files) == info['part_count'] == len(info['parts']) > 0,
              f'{path.name}: expected {info["part_count"]} parts, got {len(files)}')
        outputs = {file.name: read_stl(file) for file in files}
        check(len(outputs) == len(files), f'{path.name}: duplicate output names')
        parts = []
        for part in info['parts']:
            source = read_stl(folder / part['stl'])
            check(len(source) == part['triangles'], f'{part["stl"]}: rerun check_files.py')
            # Bambu may prepend "model_" or "obj_1_" or reorder parts. Verify the geometry.
            suffix = (part['name'] or '') + '.stl'
            for filename in sorted(outputs, key=lambda n: not n.endswith(suffix)):
                aligned = align(source, outputs[filename])
                if aligned is not None:
                    parts.append(dict(name=part['name'], stl=part['stl'], exported=filename,
                                      triangles=len(outputs.pop(filename)), **aligned))
                    break
            else:
                counts = {n: len(f) for n, f in outputs.items()}
                raise ValueError(f'{path.name}: no match for {part["stl"]} ({len(source)} triangles), '
                                 f'remaining outputs: {counts}')
    print(path.name, 'OK', len(parts), 'parts, max vertex error (mm):',
          max(p['max_vertex_error_mm'] for p in parts))
    return dict(return_code=result['return_code'], status=result.get('error_string'),
                part_count=len(parts), parts=parts)


def main():
    check(BAMBU.is_file(), f'Bambu Studio not found at {BAMBU}')
    manifest = ROOT / 'src' / 'print_check.json'
    check(manifest.exists(), 'Run check_files.py before this script')
    expected = json.loads(manifest.read_text(encoding='utf-8'))
    report = dict(units='millimeter', tolerance_mm=TOL, plates={}, calibration={})
    WORK.mkdir(parents=True, exist_ok=True)
    for section, folder in [('plates', PRINT), ('calibration', CAL)]:
        paths = {p.relative_to(folder).as_posix(): p for p in folder.rglob('*')
                 if p.is_file() and p.suffix.lower() == '.3mf'}
        references = ({name+'.3mf': info for name, info in expected[section].items()}
                      if folder == PRINT else
                      {k: v for k, v in expected[section].items() if k.lower().endswith('.3mf')})
        check(paths.keys() == references.keys() and paths,
              f'{section}: check 3MF inventory and rerun check_files.py, '
              f'differences {paths.keys() ^ references.keys()}')
        for name, path in sorted(paths.items()):
            key = path.stem if folder == PRINT else name
            report[section][key] = read_plate(path, references[name], folder)
    (ROOT / 'src' / 'bambu_check.json').write_text(
        json.dumps(report, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
    print('PASS: Bambu Studio STL round trip for all plates and calibration files')


if __name__ == '__main__':
    main()
