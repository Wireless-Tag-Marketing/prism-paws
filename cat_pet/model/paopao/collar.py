"""Paopao's collar and fish tag. All dimensions use the cat's model space."""

from math import cos, radians, sin, tau
from pathlib import Path

import bmesh
import bpy
from mathutils import Euler, Vector


_TAG = Vector((0, -0.570, 1.103))
_PITCH = Euler((radians(80), 0, 0))


def _finish(name, rgb, roughness, metal=0, clearcoat=0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    shader = mat.node_tree.nodes.get("Principled BSDF")
    mat.diffuse_color = (*rgb, 1.0)
    shader.inputs["Base Color"].default_value = mat.diffuse_color
    shader.inputs["Roughness"].default_value = roughness
    shader.inputs["Metallic"].default_value = metal
    shader.inputs["Coat Weight"].default_value = clearcoat
    return mat


def _place(collection, name, mesh, mat, center, pendant=False):
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    mesh.materials.append(mat)
    if pendant:
        obj.rotation_euler = _PITCH
        obj.location = _TAG + _PITCH.to_matrix() @ Vector(center)
    else:
        obj.location = center
    return obj


def _ring(collection, name, mat, center, axis_u, axis_v, wire, steps=48, sides=12, pendant=False):
    """Sweep a circular wire section along an ellipse without flattening the wire."""
    u, v = Vector(axis_u), Vector(axis_v)
    normal = u.cross(v).normalized()
    vertices, faces = [], []
    for i in range(steps):
        a = tau * i / steps
        p = u * cos(a) + v * sin(a)
        outward = (v * cos(a) - u * sin(a)).cross(normal).normalized()
        for j in range(sides):
            b = tau * j / sides
            vertices.append(p + wire * (cos(b) * outward + sin(b) * normal))
            row, nxt, col = sides * i, sides * ((i + 1) % steps), (j + 1) % sides
            faces.append((row + j, nxt + j, nxt + col, row + col))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces, shade_flat=False)
    return _place(collection, name, mesh, mat, center, pendant)


def _ball(collection, name, mat, center, radius, pendant=False):
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=32, v_segments=16, radius=radius)
    for face in bm.faces:
        face.smooth = True
    bm.to_mesh(mesh)
    bm.free()
    return _place(collection, name, mesh, mat, center, pendant)


def _relief(collection, curve, mat, center, pendant=True):
    # Freeze the lettering and bevels for glTF, with no external font or active object required.
    temp = bpy.data.objects.new(curve.name, curve)
    mesh = bpy.data.meshes.new_from_object(temp)
    bpy.data.objects.remove(temp)
    bpy.data.curves.remove(curve)
    return _place(collection, mesh.name, mesh, mat, center, pendant)


def _enamel(collection, plate, trim, silver, ink):
    # Cubic segments from the nose around the lower fin to the notch in the tail.
    # Reflect the control points to keep a single continuous, rounded perimeter.
    lower = [
        (-.221, 0),
        (-.221, -.067), (-.142, -.116), (-.044, -.116),
        (.029, -.116), (.091, -.084), (.123, -.033),
        (.127, -.027), (.130, -.026), (.136, -.031),
        (.153, -.055), (.186, -.087), (.211, -.094),
        (.223, -.098), (.223, -.079), (.217, -.058),
        (.210, -.037), (.198, -.015), (.187, -.004),
        (.185, -.002), (.185, -.001), (.185, 0),
    ]
    outline = lower + [(x, -y) for x, y in reversed(lower[1:-1])]
    body = bpy.data.curves.new("Paopao • Silver enamel", "CURVE")
    body.dimensions = '2D'
    body.fill_mode = 'BOTH'
    body.resolution_u = 10
    body.extrude = .010
    body.bevel_depth = .004
    body.bevel_resolution = 4
    edge = body.splines.new('BEZIER')
    edge.use_cyclic_u = True
    edge.bezier_points.add(len(outline) // 3 - 1)
    for i, point in enumerate(edge.bezier_points):
        point.co = (*outline[i * 3], 0)
        point.handle_left = (*outline[i * 3 - 1], 0)
        point.handle_right = (*outline[i * 3 + 1], 0)
    _relief(collection, body, plate, (0, 0, 0))

    _ring(collection, "Paopao • Enamel pinstripe", trim, (-.041, 0, .014),
          (.150, 0, 0), (0, .095, 0), .0018, 96, 8, True)
    for y in (-.058, .058):
        line = bpy.data.curves.new("Paopao • Fin detail", 'CURVE')
        line.dimensions = '3D'
        line.bevel_depth = .0018
        line.bevel_resolution = 2
        line.use_fill_caps = True
        fin = line.splines.new('POLY')
        fin.points.add(1)
        fin.points[0].co = (.126, 0, 0, 1)
        fin.points[1].co = (.197, y, 0, 1)
        _relief(collection, line, trim, (0, 0, .014))
    _ball(collection, "Paopao • Fish eye", silver, (-.169, 0, .013), .009, True)
    _ball(collection, "Paopao • Fish pupil", ink, (-.169, 0, .020), .0045, True)

    text = bpy.data.curves.new("Paopao • Raised lettering", 'FONT')
    font = bpy.data.fonts.load(str(Path("C:/Windows/Fonts/msyhbd.ttc")))
    text.font = font
    text.body = "泡泡"
    text.align_x = text.align_y = 'CENTER'
    text.size = .108
    text.offset = .0002
    text.extrude = .0018
    text.bevel_depth = .00028
    text.bevel_resolution = 2
    _relief(collection, text, ink, (-.031, -.004, .016))
    bpy.data.fonts.remove(font)


def build(collection):
    """Add an exportable mesh assembly to a Blender collection without changing selection."""
    red = _finish("Paopao • Scarlet cord", (.67, .026, .035), .42)
    plate = _finish("Paopao • Satin silver", (.68, .74, .82), .32, .52, .25)
    trim = _finish("Paopao • Beaded trim", (.18, .24, .33), .32, .18)
    ink = _finish("Paopao • Recess", (.014, .016, .020), .45)
    silver = _finish("Paopao • Silver", (.79, .84, .93), .21, .68)
    gold = _finish("Paopao • Brass", (1, .48, .047), .23, .62)

    _ring(collection, "Paopao • Red collar", red, (0, 0, 1.30),
          (.569, 0, 0), (0, .470, 0), .024, 160, 20)
    _ring(collection, "Paopao • Bail", silver, (0, -.498, 1.278),
          (0, -.049, -.046), (0, -.022, .0235), .0058)
    _ring(collection, "Paopao • Jump ring", silver, (0, -.548, 1.228),
          (.024, 0, 0), (0, .0045, .026), .005)
    _enamel(collection, plate, trim, silver, ink)

    _ring(collection, "Paopao • Bell bail", gold, (.175, -.468, 1.281),
          (0, -.035, -.035), (0, -.022, .022), .0048)
    _ring(collection, "Paopao • Bell loop", gold, (.175, -.497, 1.257),
          (.012, 0, 0), (0, .003, .013), .004)
    center = (.175, -.499, 1.218)
    _ball(collection, "Paopao • Jingle bell", gold, center, .040)
    _ring(collection, "Paopao • Rolled rim", gold, center, (.040, 0, 0), (0, .040, 0), .0023)
    _ball(collection, "Paopao • Bell opening", ink, (.175, -.533, 1.206), .006)
    _ball(collection, "Paopao • Bell opening", ink, (.175, -.465, 1.206), .006)
    slit = bpy.data.curves.new("Paopao • Bell slit", 'CURVE')
    slit.dimensions = '3D'
    slit.bevel_depth = .0012
    slit.bevel_resolution = 2
    slit.use_fill_caps = True
    cut = slit.splines.new('POLY')
    cut.points.add(24)
    for i, point in enumerate(cut.points):
        a = radians(18 + i * 6)
        point.co = (0, -.0396 * cos(a), -.0396 * sin(a), 1)
    _relief(collection, slit, ink, center, pendant=False)
