"""Verify the R8 exported files, independently of Blender. Run: python src/check_files.py"""

from collections import Counter, defaultdict
from hashlib import sha256
from itertools import chain, combinations
import json
import math
from pathlib import Path
import struct
import xml.etree.ElementTree as ET
from zipfile import ZipFile


ROOT = Path(__file__).resolve().parents[1]
PRINT = ROOT / 'print'
CAL = ROOT / 'calibration'
# SHA256 of the ordered 3 x 3 little-endian float32 triangle coordinates only.
# This reference still works when the R6 folder is not distributed with R8.
R6_HASH = '51ca637aa1b822f99d0564d872c5cab7273fdf2671de60e8dce44e1c5ad9a5c7'
BASE, DECK, BARE, PINS = ('01_Slim_R8', '02_Prism_Deck', '03_No_Pins', '03_With_Pins')
SETS = {
    'Slim_No_Pins': (BASE, DECK, BARE),
    'Slim_With_Pins': (BASE, DECK, PINS),
    'Slim_R8_Upgrade': (BASE, BARE, PINS),
    'Slides_Only': (BARE, PINS),
}
TOL = 1e-5


def check(ok, what):
    if not ok:
        raise ValueError(what)


def near(actual, expected, what):
    ok = len(actual) == len(expected) and all(abs(x-y) <= TOL for x,y in zip(actual,expected))
    check(ok, f'{what}: got {actual}, expected {expected}')


def read_stl(file):
    raw = file.read_bytes()
    count, = struct.unpack_from('<I', raw, 80)
    check(count > 0 and len(raw) == 84 + 50*count, f'{file}: invalid binary STL')
    return [(v[3:6], v[6:9], v[9:12]) for v in struct.iter_unpack('<12fH', raw[84:])]


def deck_hash(faces):
    return sha256(b''.join(struct.pack('<9f', *a, *b, *c) for a,b,c in faces)).hexdigest()


def bounds(vertices):
    return [[round(min(axis), 5), round(max(axis), 5)] for axis in zip(*vertices)]


def mesh(faces, label):
    """Prove consistent orientation, single-cycle vertex links and one closed component."""
    links = defaultdict(dict)
    six_volume, bed_area = 0., 0.
    for a,b,c in faces:
        u,v,w = (x-y for x,y in zip(b,a))
        p,q,r = (x-y for x,y in zip(c,a))
        nx,ny,nz = v*r-w*q, w*p-u*r, u*q-v*p
        check(math.hypot(nx,ny,nz) > 1e-10, f'{label}: degenerate triangle')
        six_volume += a[0]*nx + a[1]*ny + a[2]*nz
        if max(abs(a[2]), abs(b[2]), abs(c[2])) < 1e-7:
            check(nz < 0, f'{label}: inverted first layer')
            bed_area -= nz/2
        for i,j,k in ((a,b,c),(b,c,a),(c,a,b)):
            check(j not in links[i], f'{label}: duplicate directed edge')
            links[i][j] = k
    check(links and six_volume > 0 and bed_area > 0, f'{label}: volume or bed contact')
    check(all(math.isfinite(x) for v in links for x in v), f'{label}: nonfinite vertex')
    for vertex, ring in links.items():
        start = cur = next(iter(ring))
        for i in range(len(ring)):
            check(cur in ring and vertex in links[cur], f'{label}: unpaired edge')
            cur = ring[cur]
            check((cur == start) == (i == len(ring)-1), f'{label}: nonmanifold vertex')
    todo, seen = [next(iter(links))], set()
    while todo:
        vertex = todo.pop()
        if vertex not in seen:
            seen.add(vertex)
            todo.extend(links[vertex].keys() - seen)
    check(len(seen) == len(links), f'{label}: disconnected shells')
    box = bounds(links)
    near([box[2][0]], [0], f'{label}: Z origin')
    return dict(triangles=len(faces), vertices=len(links), connected_shells=1,
                open_edges=0, size_mm=[round(b-a,5) for a,b in box], bounds_mm=box,
                bed_contact_mm2=round(bed_area,4), volume_mm3=round(six_volume/6,4))


def section(faces, axis, x, y):
    """Intersect the actual facets with a line along axis, fixing the other axes cyclically."""
    j,k = (axis+1)%3, (axis+2)%3
    hits = set()
    for a,b,c in faces:
        p,q = b[j]-a[j], b[k]-a[k]
        r,s = c[j]-a[j], c[k]-a[k]
        det = p*s - q*r
        if abs(det) < 1e-12:
            continue
        u,v = ((x-a[j])*s-(y-a[k])*r)/det, ((y-a[k])*p-(x-a[j])*q)/det
        if min(u,v,1-u-v) >= -1e-8:
            hits.add(round(a[axis]+u*(b[axis]-a[axis])+v*(c[axis]-a[axis]),5))
    return sorted(hits)


def measure(key, faces, size):
    """Thickness and key dimensions at specified sections, not a global thickness estimate."""
    if key == BASE:
        near(size, [56.8,96.7,30.4], key)
        floor = section(faces,2,.125,.574)
        walls = section(faces,0,-6.655,22.69)
        ledge = section(faces,2,24.8,11.67)[-1]
        near(floor, [0,2], 'floor')
        near(walls, [-28.4,-23.35,23.35,28.4], 'LCD sidewalls')
        near([ledge], [28.8], 'deck ledge')
        return dict(floor=floor[1], display_width=round(walls[2]-walls[1],5), ledge_z=ledge)
    if key == DECK:
        near(size, [51.9,91.8,4.8], key)
        plate = section(faces,2,23.6,.865)
        clear = section(faces,0,2.77,.6)[1:-1]
        prism = section(faces,0,2.77,3.8)[1:-1]
        near(plate, [0,1.6], 'deck plate')
        near(clear, [-19.1,19.1], 'optical window')
        near(prism, [-20.3,20.3], 'prism seat')
        return dict(deck=plate[1], clear=clear[1]-clear[0], pocket=prism[1]-prism[0])
    panel = section(faces,2,.125,20.87)
    near(panel, [0,4.05], f'{key} USB panel thickness')
    mid = 8.86616 if key == BARE else 14.46616
    ports = section(faces,0,mid,2.45)[1:-1]
    near(ports, [-11.69546,-.04546,.75994,12.40994], f'{key} USB apertures')
    for pos in (-5.87046,6.58494):
        near(section(faces,1,2.45,pos)[1:-1], [mid-3.7,mid+3.7], f'{key} USB heights')
    return dict(panel=panel[1], usb_center_z=mid, usb_width=round(ports[1]-ports[0],5),
                usb_height=7.4, usb_septum=round(ports[2]-ports[1],5))


def xml_mesh(obj):
    vertices = [tuple(float(v.get(k)) for k in 'xyz') for v in obj.findall('./{*}mesh/{*}vertices/{*}vertex')]
    indexes = [tuple(int(t.get(k)) for k in ('v1','v2','v3')) for t in obj.findall('./{*}mesh/{*}triangles/{*}triangle')]
    check(vertices and len(set(vertices)) == len(vertices), 'missing or duplicate 3MF vertices')
    check(set(chain.from_iterable(indexes)) == set(range(len(vertices))), '3MF vertex indexes')
    return vertices, [tuple(vertices[i] for i in face) for face in indexes]


def placement(item, vertices):
    m = list(map(float, item.get('transform', '1 0 0 0 1 0 0 0 1 0 0 0').split()))
    check(len(m)==12 and all(map(math.isfinite,m)), 'invalid 3MF transform')
    a,b,c,d,e,f,g,h,i,tx,ty,tz = m
    near([a*a+b*b, d, e, c,f,g,h,i,tz], [1,-b,a,0,0,0,0,1,0], 'expected XY rotation + XY translation')
    # 3MF uses row vectors. Recompute the footprint after rotation, not by translating old bounds.
    box = bounds((a*x+d*y+tx, b*x+e*y+ty, z+tz) for x,y,z in vertices)
    near([box[2][0]], [0], 'first layer at Z=0')
    return box


def compare(src, dst):
    # Blender exports both formats from the same ordered triangle sequence.
    if len(src) != len(dst):
        return math.inf
    return max(abs(x-y) for a,b in zip(src,dst) for p,q in zip(a,b) for x,y in zip(p,q))


def plate(path, sources, expected=None):
    with ZipFile(path) as z:
        check(z.testzip() is None, f'{path}: archive CRC')
        check({'[Content_Types].xml','_rels/.rels'}.issubset(z.namelist()), f'{path}: packaging')
        root = ET.fromstring(z.read('3D/3dmodel.model'))
    check(root.get('unit','millimeter') == 'millimeter', f'{path}: units')
    objects = root.findall('./{*}resources/{*}object')
    items = root.findall('./{*}build/{*}item')
    ids = {obj.get('id'):obj for obj in objects}
    check(len(ids)==len(objects)>0 and set(ids)=={i.get('objectid') for i in items}, f'{path}: resources')
    if expected:
        check(len(ids)==len(items)==len(expected), f'{path}: wrong part count')
    details, matched = {}, []
    for obj in objects:
        vertices, faces = xml_mesh(obj)
        error, ident = min((compare(source,faces),tag) for tag,source in sources.items())
        check(error < TOL, f'{path}: unmatched STL for {obj.get("name")} ({error:g} mm)')
        stats = mesh(faces, f'{path.name}:{ident}')
        details[obj.get('id')] = (ident, vertices, stats, error, obj.get('name'))
    parts = []
    for item in items:
        ident, vertices, stats, error, label = details[item.get('objectid')]
        matched.append(ident)
        parts.append(dict(name=label, stl=ident+'.stl', triangles=stats['triangles'],
                          max_delta_mm=error, bounds_on_plate=placement(item,vertices)))
    if expected:
        check(Counter(matched)==Counter(expected), f'{path}: incorrect STL parts {matched}')
    gaps = []
    for u,v in combinations(parts,2):
        # XY axis-aligned bounding boxes give a conservative lower bound on real spacing.
        xy = zip(u['bounds_on_plate'][:2],v['bounds_on_plate'][:2])
        gap = math.hypot(*(max(0.,a-c1,c-a1) for (a,a1),(c,c1) in xy))
        check(gap > TOL, f'{path}: overlapping or touching XY bounds for {u["name"]} and {v["name"]}')
        gaps.append(round(gap,5))
    print(path.name, 'OK', matched, 'minimum XY box gap (mm):', min(gaps,default=None))
    return dict(part_count=len(items), parts=parts, minimum_xy_box_gap_mm=min(gaps,default=None))


def main():
    report = {'units':'millimeter','stl':{},'plates':{},'calibration':{}}
    sources = {}
    for name in (BASE, DECK, BARE, PINS):
        faces = read_stl(PRINT/(name+'.stl'))
        sources[name] = faces
        stats = mesh(faces,name)
        stats['sections_mm'] = measure(name,faces,stats['size_mm'])
        report['stl'][name] = stats
    digest = deck_hash(sources[DECK])
    old = ROOT.parent/'PrismDock_R6'/'print'/(DECK+'.stl')
    check(digest == R6_HASH, 'R6 deck coordinate checksum mismatch')
    if old.exists():
        check(read_stl(old)==sources[DECK], 'R6 deck triangle mismatch')
    report['same_deck_as_Slim_R6'] = True
    report['deck_geometry_sha256'] = digest
    for title, expected in SETS.items():
        report['plates'][title] = plate(PRINT/(title+'.3mf'),sources,expected)
    cal = {}
    paths = sorted(f for f in CAL.rglob('*') if f.is_file())
    for file in paths:
        if file.suffix.lower() == '.stl':
            key = file.relative_to(CAL).with_suffix('').as_posix()
            cal[key] = read_stl(file)
            report['calibration'][file.relative_to(CAL).as_posix()] = mesh(cal[key],key)
    for file in paths:
        if file.suffix.lower() == '.3mf':
            check(cal, 'calibration 3MF has no corresponding STLs')
            report['calibration'][file.relative_to(CAL).as_posix()] = plate(file,cal)
    (ROOT/'src'/'print_check.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
    print('PASS: closed oriented meshes, XY placement, thickness sections and R6 deck')


if __name__ == '__main__':
    main()
