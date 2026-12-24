"""Short undercoat for the Blender portrait. The real-time mesh stays lightweight."""
import bpy


def add_fur(objects):
    fur = bpy.data.materials.new('Paopao | Short down')
    tree = fur.node_tree
    bs = tree.nodes.get('Principled BSDF')
    bs.inputs['Roughness'].default_value = .82
    bs.inputs['Sheen Weight'].default_value = .18
    color = tree.nodes.new('ShaderNodeAttribute')
    color.attribute_name = 'Coat'
    color.location = (-300,250)
    tree.links.new(color.outputs['Color'], bs.inputs['Base Color'])

    group = bpy.data.node_groups.new('Paopao | Fine guard hairs', 'GeometryNodeTree')
    group.interface.new_socket(name='Geometry', in_out='INPUT', socket_type='NodeSocketGeometry')
    group.interface.new_socket(name='Geometry', in_out='OUTPUT', socket_type='NodeSocketGeometry')

    def make(kind, x, y):
        node = group.nodes.new(kind)
        node.location = (x,y)
        return node

    join = group.links.new
    source = make('NodeGroupInput', -920, 420)
    points = make('GeometryNodeDistributePointsOnFaces', -640, 200)
    points.inputs['Density'].default_value = 48000
    join(source.outputs[0], points.inputs['Mesh'])
    hair = make('GeometryNodeMeshCone', -680,-110)
    hair.inputs['Vertices'].default_value = 3
    hair.inputs['Radius Bottom'].default_value = .00076
    hair.inputs['Radius Top'].default_value = .000035
    hair.inputs['Depth'].default_value = .0105
    shift = make('GeometryNodeTransform', -450,-92)
    shift.inputs['Translation'].default_value = (0,0,-.0008)
    shift.inputs['Rotation'].default_value = (0,.26,0)
    join(hair.outputs['Mesh'], shift.inputs['Geometry'])
    material = make('GeometryNodeSetMaterial', -260,-82)
    material.inputs['Material'].default_value = fur
    join(shift.outputs[0], material.inputs[0])
    size = make('FunctionNodeRandomValue', -230,-262)
    size.data_type = 'FLOAT'
    size.inputs['Min'].default_value = .52
    size.inputs['Max'].default_value = 1.24
    inst = make('GeometryNodeInstanceOnPoints',0,200)
    join(points.outputs['Points'], inst.inputs['Points'])
    join(points.outputs['Rotation'], inst.inputs['Rotation'])
    join(material.outputs[0], inst.inputs['Instance'])
    join(size.outputs['Value'], inst.inputs['Scale'])
    realize = make('GeometryNodeRealizeInstances',208,186)
    join(inst.outputs[0],realize.inputs[0])
    merge = make('GeometryNodeJoinGeometry',422,430)
    join(source.outputs[0],merge.inputs[0])
    join(realize.outputs[0],merge.inputs[0])
    end = make('NodeGroupOutput',622,428)
    join(merge.outputs[0],end.inputs[0])
    for ob in objects:
        mod = ob.modifiers.new('Short coat · render', 'NODES')
        mod.node_group = group
        mod.show_viewport = False
