"""Blender 5.2. Export the editable Paopao meshes and attachment surfaces for KuroCat."""
import json
from pathlib import Path
import bpy
from mathutils.bvhtree import BVHTree


def export():
    root = Path(__file__).resolve().parents[2]
    output = root / 'KuroCat/src/paopaoMesh.json'
    body = bpy.data.objects['Paopao.Body'].data
    ear = bpy.data.objects['Paopao.Ear.R'].data

    def triangles(mesh, ear=False):
        # Blender +Z up and -Y forward -> engine +Y up and +Z forward.
        # Both ear mounts already apply a 0.56 depth scale during animation.
        scale = .56 if ear else 1
        mesh.calc_loop_triangles()
        colors = mesh.color_attributes['Coat']
        assert colors.domain == 'POINT' and len(colors.data) == len(mesh.vertices)
        return dict(coat=[round(255 * v) for point in colors.data for v in point.color[:3]],
                    positions=[round(10000 * v) for vert in mesh.vertices
                               for v in (vert.co.x, vert.co.z, -vert.co.y / scale)],
                    indices=[i for tri in mesh.loop_triangles for i in tri.vertices])

    tree = BVHTree.FromPolygons([v.co for v in body.vertices], [p.vertices[:] for p in body.polygons])

    def sample(origin, direction, axis):
        point = tree.ray_cast(origin, direction, 4)[0]
        return round(abs(point[axis]) * 10000) if point is not None else 0

    # Collar and face conform to the *actual* edited surface. Bake these queries once,
    # avoiding thousands of ray casts when the desktop cat switches.
    outline = [sample((2, 0, i / 100), (-1, 0, 0), 0) for i in range(201)]
    face = [sample((x / 50, -2, y / 50), (0, 1, 0), 1)
            for y in range(60, 101) for x in range(-32, 33)]
    assert 4000 < outline[130] < 7000 and face[18 * 65 + 32] > 4200
    data = dict(body=triangles(body), ear=triangles(ear, True), outline=outline, face=face)
    output.write_text(json.dumps(data, separators=(',', ':')) + '\n', encoding='utf8')
    print(f'Paopao export: {output} ({len(body.vertices)} body, {len(ear.vertices)} ear vertices)')


if __name__ == '__main__':
    export()
