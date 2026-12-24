# Blender 5.2 / millimetres. PrismDock R8: horizontal USB-C carriers with captive rigid rails; dimensions in mm. See README.
from pathlib import Path
import math, sys, json, zipfile, struct, os
from math import cos,sin,pi
import bpy, bmesh
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

OUT=Path(__file__).resolve().parents[1]
PRINT=OUT/'print'
RENDER=OUT/'preview'
PRINT.mkdir(exist_ok=True)
RENDER.mkdir(exist_ok=True)
ARGS=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
if '--parts-blend' in ARGS and '--fast' in ARGS:
    raise ValueError('--parts-blend requires the full set of replacement slides. Omit --fast.')
# ----- Fit parameters / all lengths in mm -----
W,L=45.90,65.24                       # p4 general table. p5 gives L=65.2 +/-0.1
AA_W,AA_L,AA_EDGE=43.2,57.6,1.05      # p5 drawing. +Y is the external white DSI ribbon end
OFFSET=L/2-AA_EDGE-AA_L/2
# Fixed upper rim. The electronics proxy does not drive the printed part.
BASE_HEIGHT=15.8                       # local parametric Z for the optical stack only
FLOOR=2.0
POST_H=7.10                             # from integral screen support shoulders
REF_STACK=4.0                           # illustration only, actual top height must be checked
BOARD_GAP=.40                           # width clearance per side, unchanged
CAVITY_LENGTH=67.00                     # finished straight section, no extra allowance
FPC_DEPTH=1.40                          # keep the v1 flex pocket beyond the new front wall
PRISM=40.0
GLASS_GAP=.30                           # each edge
CLEAR=38.2                              # unobscured window (416 px * 0.09 = 37.44)
GROOVE=3.20
DECK=1.60
RIBBON=26.0                         # minimum front FPC clearance target
LID_GAP=.25
PAD_X,PAD_Y=19.0,28.8
PAD_R=3.30
CW,CL=W+BOARD_GAP*2,CAVITY_LENGTH
# +Y is the USB end. The optical stack is measured from the LCD centre.
HI,LO=11.2,5.6                     # P4 PCB underside
DY=19.8
SHOULDER=11.0                      # relative to the P4 underside
ZREF=SHOULDER-FLOOR
SX,SY=56.8,96.7
CY=10.25                           # -38.10 .. +58.60
SW,SL=SX-4.4,SY-4.4
LW,LL=SW-2*LID_GAP,SL-2*LID_GAP
SILL=2.15
LIP=28.52
FACE=58.6
U=(-5.87046,6.58494)
USB_Z=3.26616
USB_W,USB_H=11.65,7.40
PORT=40.2
AXES=(-14.83790,15.38816)    # header center lines along Y
TIP=-19.25
CAL=OUT/'calibration'
CAL.mkdir(exist_ok=True)
# Adjust after the dry fit. Positive offsets loosen the four contacts.
PIN_ADJUST=0.0
PCB_ADJUST=0.0
KEYS=[(-10.139,DY+22.717,'RESET'),(10.435,DY+22.543,'BOOT')]
FENCE=17.60                        # clear central passage during horizontal insertion
BEARING=FLOOR+POST_H
LAND=BASE_HEIGHT
SHELF=LAND-DECK
AVAILABLE=SHELF-BEARING
LCD_TOP=BEARING+REF_STACK
REF_GAP=AVAILABLE-REF_STACK
TOP=LAND+GROOVE
POCKET=PRISM+GLASS_GAP*2
assert CLEAR<PRISM-2*GLASS_GAP and POCKET+6<LW and abs(OFFSET)+POCKET/2+3<LL/2
assert POST_H>=1 and REF_STACK>=3.95 and DECK>=1.2 and GROOVE>=1.4 and REF_GAP>0
assert PAD_X+PAD_R<CW/2 and PAD_Y+PAD_R<CL/2 and RIBBON<2*(PAD_X-PAD_R)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
sc.name='01   No pins   |   无排针'
sc.unit_settings.system='METRIC'
sc.unit_settings.scale_length=.001
sc.unit_settings.length_unit='MILLIMETERS'
bpy.context.preferences.filepaths.save_version=0
sc.render.use_stamp_filename=False
# The default File Browser can store the current user's Documents folder.
for screen in bpy.data.screens:
    for area in screen.areas:
        for space in area.spaces:
            if space.type=='FILE_BROWSER' and space.params:
                # The .blend format retains bytes past the directory's terminator.
                space.params.directory=b'/'*1023
                space.params.directory=b'//'
def collection(name):
    col=bpy.data.collections.new(name)
    sc.collection.children.link(col)
    return col
parts=collection('01   PRINT   |   Slim 底座、挡板与上盖')
board=collection('02   REF   |   屏幕总成 · 非打印')
optic=collection('03   REF   |   分光棱镜 · 非打印')
studio=collection('06   STUDIO   |   渲染场景')
def mat(name,c,rough=.44,metal=.0):
    m=bpy.data.materials.new(name)
    m.diffuse_color=(*c,1)
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=(*c,1)
    p.inputs['Metallic'].default_value=metal
    p.inputs['Roughness'].default_value=rough
    return m
milk=mat('Graphite  /  石墨黑',(.043,.052,.063),.47)
ink=mat('Lagoon  /  墨青',(.022,.095,.105),.39)
black=mat('Graphite',(.009,.013,.024),.34)
silver=mat('Satin  /  Al',(.32,.36,.38),.38,.6)
violet=mat('PCB  /  Violet',(.212,.028,.29),.43)
gold=mat('Copper',(.69,.31,.066),.3,.55)
white=mat('Cable  /  柔白',(.86,.87,.82),.43)
def mesh(name,v,f,ma=None,col=parts):
    me=bpy.data.meshes.new(name)
    me.from_pydata(v,[],f)
    me.update()
    obj=bpy.data.objects.new(name,me)
    col.objects.link(obj)
    if ma:me.materials.append(ma)
    return obj
def rr(w,d,r,z,dy=0,dx=0,n=16):
    assert 0<r<=min(w,d)/2
    pts=[]
    for i,(u,v) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1))):
        for j in range(n+1):
            t=pi*.5*(i+j/n)
            pts.append((dx+u*(w/2-r)+cos(t)*r,dy+v*(d/2-r)+sin(t)*r,z))
    return pts
def circle(x,y,z,rx,ry=None,a=0,n=64):
    ry=ry or rx
    return [(x+rx*cos(t)*cos(a)-ry*sin(t)*sin(a),y+rx*cos(t)*sin(a)+ry*sin(t)*cos(a),z) for t in (2*pi*i/n for i in range(n))]
def loft(name,rings,ma=None,col=parts,tube=False):
    k=len(rings[0])
    assert all(len(q)==k for q in rings)
    v=[c for q in rings for c in q]
    f=[]
    for i in range(len(rings)-1+int(tube)):
        a,b=i*k,((i+1)*k)%len(v)
        for j in range(k):
            l=(j+1)%k
            f.append((a+j,a+l,b+l,b+j))
    if not tube:
        f+=[tuple(reversed(range(k))),tuple(range(len(v)-k,len(v)))]
    return mesh(name,v,f,ma,col)
def box(name,w,d,z1,z2,r=.3,y=0,x=0,ma=None,col=parts,bevel=0):
    levels=[(z1,0),(z2,0)] if not bevel else [(z1,bevel),(z1+bevel,0),(z2-bevel,0),(z2,bevel)]
    return loft(name,[rr(w-2*t,d-2*t,r-t,z,y,x) for z,t in levels],ma,col)
def boolop(target,cutter,op='DIFFERENCE'):
    md=target.modifiers.new('Precision','BOOLEAN')
    md.operation=op
    md.solver='EXACT'
    md.object=cutter
    bpy.context.view_layer.objects.active=target
    bpy.ops.object.modifier_apply(modifier=md.name)
    old=cutter.data
    bpy.data.objects.remove(cutter,do_unlink=True)
    if not old.users:bpy.data.meshes.remove(old)
def optimize(obj):
    bm=bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.00002)
    bmesh.ops.dissolve_degenerate(bm,edges=bm.edges[:],dist=.00001)
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
def digit(obj,key,num):obj[key]=round(num,3)
# Lift-off deck. An open square optical path below a level ledge, then a short collar.
def sq(size,r,z):return rr(size,size,r,z,OFFSET)
lid=loft('02   Prism Deck   |   棱镜上盖',[
    rr(LW-.56,LL-.56,3.22,SHELF,CY),
    rr(LW,LL,3.50,SHELF+.28,CY),
    rr(LW,LL,3.50,LAND-.3,CY),
    rr(LW-.24,LL-.24,3.38,LAND-.10,CY),
    rr(LW-.64,LL-.64,3.18,LAND,CY),
    sq(POCKET+5.8,4.8,LAND),
    sq(POCKET+5.4,4.6,LAND+.055),
    sq(POCKET+5.0,4.4,LAND+.24),
    sq(POCKET+4.5,4.15,LAND+.66),
    sq(POCKET+4.5,4.15,TOP-.64),
    sq(POCKET+4.36,4.08,TOP-.32),
    sq(POCKET+4.02,3.91,TOP-.11),
    sq(POCKET+3.4,3.60,TOP),
    sq(POCKET+.86,1.05,TOP),
    sq(POCKET,.62,TOP-.43),
    sq(POCKET,.62,LAND),
    sq(CLEAR,.75,LAND),
    sq(CLEAR,.75,SHELF+.32),
    sq(CLEAR+.64,1.07,SHELF)],ink,tube=True)
# Small relief paw and whiskers on the viewer's side. All part of the same print.
mark_y=(CY-LL/2+OFFSET-(POCKET+5.8)/2)/2
def emboss(x,y,rx,ry,angle):
    obj=loft('Toe',[circle(x,y,z,rx-b,ry-b,angle) for z,b in
          [(LAND-.12,0),(LAND+.23,0),(LAND+.38,.12),(LAND+.42,.21)]])
    boolop(lid,obj,'UNION')
for sign in (-1,1):
    emboss(sign*3.23,mark_y+.48,.81,1.20,-sign*.54)
    emboss(sign*1.17,mark_y+2.10,.88,1.30,-sign*.19)
    for k in (-1,1):
        deco=box('Whisker',7.4 if k>0 else 5.6,1.04,LAND-.16,LAND+.40,.50,0,0,bevel=.13)
        deco.data.transform(Matrix.Translation((sign*(11.7 if k>0 else 10.8),mark_y+k*1.05,0)) @ Matrix.Rotation(sign*k*.102,4,'Z'))
        boolop(lid,deco,'UNION')
# Soft lobed pad outline with a small central indent.
def paw(z,s):
    return [(s*2.56*cos(a)*(1-.18*sin(a)),mark_y-1.48+s*(1.68*sin(a)+.32*cos(4*a)),z)
        for a in (i*2*pi/96 for i in range(96))]
boolop(lid,loft('Paw',[paw(LAND-.12,1),paw(LAND+.22,1),paw(LAND+.36,.946),paw(LAND+.42,.88)]),'UNION')
# Unobstructed button access. Raised dots distinguish the two service holes by touch.
for x,y,kind in KEYS:
    cutter=loft(kind,[circle(x,y,z,r) for z,r in [
       (SHELF-.45,2.38),(SHELF,2.12),(SHELF+.22,1.90),(LAND-.38,1.90),(LAND,2.28),(LAND+.32,2.45)]])
    boolop(lid,cutter)
    for dx in ([0] if kind=='BOOT' else [-1.25,1.25]):
        bead=loft('Dot',[circle(x+dx,y+4.4,z,r, n=32) for z,r in [
           (LAND-.12,.78),(LAND+.16,.78),(LAND+.36,.59),(LAND+.42,.36)]])
        boolop(lid,bead,'UNION')
# Pairs of oblong vents stay outside the FPC band.
for side in [-1,1]:
    for j in range(3):
        q=15.4+j*3.4
        boolop(lid,box('Vent',1.72,12.-j*1.6,SHELF-.45,LAND+.55,.85,42.45,side*q,bevel=.22))
optimize(lid)
for key,num in [('Prism width / mm',PRISM),('Pocket / mm',POCKET),('Optical aperture / mm',CLEAR),
                ('AA center from PCB center +Y / mm',OFFSET),('Depth / mm',GROOVE)]:
    digit(lid,key,num)



# Make all outputs from the same applied mesh. Test the final STL triangles in print coordinates.
def export_part(obj,stem,zbase=0,folder=PRINT):
    obj.data.update()
    bpy.context.view_layer.update()
    bm=bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.translate(bm,vec=(0,0,-zbase),verts=bm.verts[:])
    bmesh.ops.triangulate(bm,faces=bm.faces[:],quad_method='BEAUTY',ngon_method='BEAUTY')
    bm.verts.index_update();bm.faces.index_update()
    bm.verts.ensure_lookup_table();bm.faces.ensure_lookup_table()
    bad=sum(not e.is_manifold or not e.is_contiguous for e in bm.edges)
    tiny=sum(f.calc_area()<1.e-7 for f in bm.faces)
    bv=BVHTree.FromBMesh(bm)
    idx=[set(v.index for v in f.verts) for f in bm.faces]
    crosses=[(i,j) for i,j in bv.overlap(bv) if i<j and idx[i].isdisjoint(idx[j])]
    vol=bm.calc_volume(signed=True)
    stats=dict(size_mm=[round(q,3) for q in obj.dimensions],triangles=len(bm.faces),
        volume_cm3=round(vol/1000,3),nonmanifold_or_misoriented_edges=bad,
        tiny_faces=tiny,nonadjacent_triangle_intersections=len(crosses),
        euler=len(bm.verts)-len(bm.edges)+len(bm.faces))
    print(stem,stats,flush=True)
    if crosses: print([[tuple(bm.verts[v].co) for face in pair for v in idx[face]] for pair in crosses[:1]])
    assert bad==0 and tiny==0 and not crosses and vol>0
    v=[tuple(float(f'{q:.6f}') for q in n.co) for n in bm.verts]
    f=[tuple(n.index for n in face.verts) for face in bm.faces]
    with (folder/(stem+'.stl')).open('wb') as out:
        out.write(struct.pack('<80sI',('PrismDock | mm | '+stem).encode('ascii'),len(f)))
        for face,(a,b,c) in zip(bm.faces,f):
            out.write(struct.pack('<12fH',*face.normal,*v[a],*v[b],*v[c],0))
    bm.free()
    return (v,f,stats)
# ----- Assembly references. These never enter the export list. -----
def ref(name,w,d,z1,z2,r,y,x,m,b=.0):
    return box(name,w,d,z1,z2,r,y,x,m,board,b)
def sheet(name,pts,ma,col,uv=None):
    ob=mesh(name,pts,[(0,1,2,3)],ma,col)
    if uv:
        u=ob.data.uv_layers.new(name='Screen')
        for q,p in enumerate(uv):u.data[q].uv=p
    return ob
pcb=ref('PCB   |   四角支承面',W,L,BEARING,BEARING+1.6,.38,0,0,violet,.085)
for x in (-19.15,19.15):
    for y in (-28.85,28.85):
        boolop(pcb,loft('Drill',[circle(x,y,z,1.83) for z in (BEARING-.4,BEARING+2)],col=board))
        loft('Plated hole   |   示意', [circle(x,y,z,r) for z,r in
            [(BEARING,3.10),(BEARING+1.62,3.10),(BEARING+1.62,1.84),(BEARING,1.84)]],gold,board,True)
screen_jack=ref('DSI socket   |   估测外形',22.4,6.6,BEARING-2.85,BEARING,.45,L/2-2.9,0,white,.18)
boolop(screen_jack,box('FFC entrance',16.65,4.2,BEARING-1.72,BEARING-1.18,.1,L/2-.90))
ref('DSI latch',20,2.4,BEARING-2.96,BEARING-2.80,.2,L/2-3.0,0,black)
ref('DSI2',15,4.35,BEARING-2.24,BEARING,.2,12.0,0,white,.1)
ref('LCD flex socket',14.45,4.0,BEARING-2.12,BEARING,.18,-4.75,0,white,.1)
ref('LCD spacer   |   支承面至屏顶按 4 mm 示意',W-2.6,L-2.6,BEARING+1.6,LCD_TOP-2,.67,0,0,black,.15)
ref('Folded flex   |   折弯占位',28.0,.62,BEARING+1.85,LCD_TOP-1.36,.21,-L/2-.31,0,gold,.08)
ref('LCM   |   W280BF055I-20Z',W,L,LCD_TOP-2,LCD_TOP-.39,.33,0,0,silver,.16)
ref('Polarizer   |   黑边',W-.4,L-.44,LCD_TOP-.39,LCD_TOP-.013,.35,.03,0,black,.11)
panel=mat('LCD   |   PetLink · 480 x 640',(.052,.073,.092))
nt=panel.node_tree;p=nt.nodes.get('Principled BSDF')
img=OUT/'src'/'Prism-LCD.jpg'
if img.exists() and '--parts-blend' not in ARGS and '--geometry' not in ARGS:
    t=nt.nodes.new('ShaderNodeTexImage')
    t.image=bpy.data.images.load(str(img))
    t.image.pack()
    t.extension='CLIP'
    t.location=(-430,75)
    gamma=nt.nodes.new('ShaderNodeGamma')
    gamma.location=(-200,90)
    gamma.inputs[1].default_value=.69
    nt.links.new(t.outputs['Color'],gamma.inputs[0])
    nt.links.new(gamma.outputs[0],p.inputs['Emission Color'])
    p.inputs['Emission Strength'].default_value=3.9
p.inputs['Base Color'].default_value=(.004,.008,.014,1)
p.inputs['Roughness'].default_value=.21
p.inputs['Specular IOR Level'].default_value=.135
screen=sheet('Active area   |   43.20 × 57.60',[(x*AA_W/2,OFFSET+y*AA_L/2,LCD_TOP)
    for x,y in [(-1,-1),(1,-1),(1,1),(-1,1)]],panel,board,
    # Example view-angle correction in the render only. No device settings are changed.
    [(.5+(.5*x+20/480)*416/376,.5+(.5*y-24/640)*416/376) for x,y in [(-1,-1),(1,-1),(1,1),(-1,1)]])
glass=mat('Optical glass   |   示意',(.875,.970,.985),.035)
glass.diffuse_color=(.42,.83,.94,.18)
gp=glass.node_tree.nodes.get('Principled BSDF')
gp.inputs['Transmission Weight'].default_value=1
gp.inputs['IOR'].default_value=1.51
gp.inputs['Coat Weight'].default_value=.08
gp.inputs['Coat Tint'].default_value=(.5,.9,1,1)
cube=box('40 mm   |   分光立方体',PRISM,PRISM,LAND,LAND+PRISM,.47,OFFSET,0,glass,optic,.35)
cube.display_type='WIRE'
cube.visible_shadow=False
split=mat('Half mirror   |   效果示意',(.055,.105,.17))
nt=split.node_tree
nodes=nt.nodes;links=nt.links
def n(t,x,y):
    a=nodes.new(t)
    a.location=(x,y)
    return a
m=n('ShaderNodeMixShader',30,100)
reflect=n('ShaderNodeBsdfAnisotropic',-210,0)
reflect.inputs['Color'].default_value=(.86,.94,1.0,1)
reflect.inputs['Roughness'].default_value=.018
trans=n('ShaderNodeBsdfTransparent',-210,200)
trans.inputs[0].default_value=(.15,.22,.29,1)
m.inputs[0].default_value=.63
links.new(trans.outputs[0],m.inputs[1]);links.new(reflect.outputs[0],m.inputs[2])
o=nodes.get('Material Output');o.location=(300,100)
links.new(m.outputs[0],o.inputs[0])
d=PRISM/2-.30
mirror=sheet('45°   |   分光面示意',[(u*d,OFFSET+v*d,LAND+PRISM/2-v*d)
    for u,v in [(-1,-1),(1,-1),(1,1),(-1,1)]],split,optic)
mirror.display_type='WIRE'
mirror.visible_shadow=False
# Set the origin of each selectable component at its own center, keeping the assembly in mm.
for col in [parts,board,optic]:
    for obj in col.objects:
        lo=Vector(tuple(min(v.co[i] for v in obj.data.vertices) for i in range(3)))
        hi=Vector(tuple(max(v.co[i] for v in obj.data.vertices) for i in range(3)))
        ctr=(lo+hi)*.5
        obj.data.transform(Matrix.Translation(-ctr))
        obj.location=ctr
        obj.data.name=obj.name
lid.data.transform(Matrix.Translation(lid.location-Vector((0,0,SHELF))))
lid.location=(0,0,SHELF)
bpy.context.view_layer.update()



import gzip
ctrl=collection('04   STEP   |   WT9932P4C61-TINY V1.1')
flex=collection('05   REF   |   100 mm FPC')
refcols=[board,optic]
bodymat=mat('Slate  /  深青灰',(.050,.088,.103),.43)
def feature(ob,w,d,z1,z2,r,y,x=0,mode='UNION',bev=0):
    boolop(ob,box('Tool',w,d,z1,z2,r,y,x,bevel=bev),mode)
def make_base(pb,label):
    height=pb+ZREF+LAND
    shelf=height-DECK
    foot=pb+SHOULDER
    obj=loft(label,[
      rr(SX-3.0,SY-3.0,4.45,0,CY),rr(SX-2.2,SY-2.2,4.85,.40,CY),
      rr(SX-2.2,SY-2.2,4.85,1.02,CY),rr(SX-.50,SY-.50,5.70,1.87,CY),
      rr(SX-.1,SY-.1,5.90,2.18,CY),rr(SX,SY,5.95,2.42,CY),
      rr(SX,SY,5.95,height-.97,CY),rr(SX-.1,SY-.1,5.90,height-.62,CY),
      rr(SX-.5,SY-.5,5.70,height-.29,CY),rr(SX-1.10,SY-1.10,5.40,height-.08,CY),
      rr(SX-1.80,SY-1.80,5.05,height,CY),
      rr(SW+.46,SL+.46,3.98,height,CY),rr(SW,SL,3.75,height-.23,CY),
      rr(SW,SL,3.75,shelf,CY),
      rr(CW+.50,88.70,1.45,shelf,10.6),rr(CW,88.2,1.20,shelf-.25,10.6),
      rr(CW,88.2,1.20,foot+3.75,10.6),
      rr(51.8,90.30,3.72,foot+.60,9.55),
      rr(51.8,90.30,3.72,FLOOR,9.55)],bodymat)
    # Front relief leaves 1.4 mm extra for the folded display flex. Stops stay at -33.50.
    feature(obj,38.6,4,foot+.4,shelf+1.9,.85,-CL/2+2-FPC_DEPTH,mode='DIFFERENCE',bev=.22)
    # Rectangular horizontal entrance. Both the pin tips and the bottom runners must pass.
    feature(obj,PORT,10.6,SILL,height+1,.25,56.15,0,'DIFFERENCE')
    for sgn,x in zip((-1,1),AXES):
        # The central rear rebate sets the Y stop at the two side shoulders.
        feature(obj,5.25,5.0,1.66,shelf-.32,.64,51.83,sgn*21.00,bev=.18)
        for yi,wd in [(-8.8,8.6),(14.6,6.8),(33.5,7.6)]:
            feature(obj,4.6,wd,1.65,pb,.84,yi,sgn*10.15,bev=.18)
        # Three pairs of side cheeks open only toward the USB end.
        # Stepped Z sections form a horizontal channel under a small anti-lift lip.
        for yi in (-8.4,15.2,43.0):
            def rib(z,inner,rd):
                outer=19.74
                return rr(outer-inner,7.8,rd,z,yi,sgn*(inner+outer)/2)
            edge=abs(x)
            guide=loft('Longitudinal guide',[rib(z,edge+k,r) for z,k,r in [
                    (1.66,1.92,.41),(12.48,1.92,.41),(13.23,1.99,.41),
                    (19.15,1.99,.41),(19.76,1.38,.29),(19.88,.84,.27),
                    (20.96,.84,.27),(21.16,1.04,.23)]])
            boolop(obj,guide,'UNION')
        # Nose stop by J1. Master rectangular mortise on the +X side; left stop for the PCB.
        if sgn>0:
            feature(obj,6.32,6.58,1.67,21.56,.60,-18.36,x,bev=.22)
            feature(obj,3.98,6.20,16.30,19.70,.30,-16.70,x,'DIFFERENCE',.13)
        else:
            feature(obj,5.56,4.0,1.70,13.50,.65,-17.07,x,bev=.22)
        # Rear stops provide the +33.50 LCD datum. The 35.20 mm central opening clears P4 and pins.
        feature(obj,9,3.50,1.61,shelf-.26,.78,CL/2+1.75,sgn*(FENCE+4.5),bev=.25)
        for yi in (-PAD_Y,PAD_Y):
            # Monolithic piers rise from the same floor as the controller. No closed partition.
            inner=(FENCE if yi>0 else 15.15)
            w=26.60-inner
            feature(obj,w,7.95,1.73,foot,1.20,yi,sgn*(inner+w/2),bev=.27)
            x=sgn*PAD_X
            post=loft('LCD bearing',[circle(x,yi,foot+z,r) for z,r in [
                    (-.28,3.65),(.10,3.65),(.45,PAD_R),(POST_H-.20,PAD_R),(POST_H,PAD_R-.20)]])
            if yi>0:
                boolop(post,box('P4 path',2*FENCE,15,foot-.55,foot+POST_H+.5,.4,yi))
            boolop(obj,post,'UNION')
        # Side and floor ventilation; flat bridges over narrow slots only.
        for k in range(5):
            yi=1.6+k*4.85
            slot=box('Air',7,2.6,-5.7,5.7,.64,yi,sgn*27.0,bevel=.42)
            slot.data.transform(Matrix.Translation((0,0,pb+5.25)))
            boolop(obj,slot)
    feature(obj,8,5.6,pb+3.5,pb+9.9,.68,-16.45,-27,'DIFFERENCE',.46)
    for x in (-12,-6,0,6,12):
        feature(obj,2.5,8.6,-.6,2.5,1.24,-30.6,x,'DIFFERENCE')
    optimize(obj)
    obj.data.materials.clear()
    obj.data.materials.append(bodymat)
    for polygon in obj.data.polygons:polygon.material_index=0
    for k,v in [('PCB Z no headers',pb),('PCB Z pinned',HI),('Rim Z',height),('Gate width',PORT),('LCD support Z',foot+POST_H),
                ('LCD support height',POST_H),('Prism deck Z',shelf),('P4 passage',2*FENCE),
                ('LCD width',CW),('LCD length between stops',CL),('PCB center Y',DY)]:
        digit(obj,k+' / mm',v)
    return obj

shell=make_base(LO,'01   Slim R8   |   后装横向导槽底座')
out_shell=export_part(shell,'01_Slim_R8')
out_deck=export_part(lid,'02_Prism_Deck')
slide_mat=mat('Blue slate  /  雾蓝',(.087,.201,.235),.43)
pin_mat=mat('Burnt orange  /  陶橙',(.56,.158,.043),.41)

# Build in print coordinates. Print (+x,+z,FACE-y) -> assembly (+x,y,+z).
def fit_slide(obj):
    obj.rotation_euler.x=pi/2
    obj.location=(0,FACE,0)
def slide(pb,name,material,raised,adjust=None):
    # First layer is the flat outer face. The top strip meets the step behind the prism lid.
    def outline(d,half,top,r=.36,bottom=SILL):
        return rr(2*half,top-bottom,r,d,(bottom+top)/2)
    obj=loft(name,[outline(0,19.50,29.89,.22,SILL+.29),
                   outline(.29,19.80,30.18,.45),
                   outline(1.87,19.80,30.18,.45),
                   outline(2.07,19.80,29.98,.37),
                   outline(4.05,19.80,29.98,.37)],material)
    # Step for the existing R6 deck. Level with the case perimeter behind the deck.
    feature(obj,49,6,2.08,4.45,.15,LIP+3,0,'DIFFERENCE')

    # Only two plug apertures. The small entry flare opens outwards while preserving the septum.
    for x in U:
        mid=pb+USB_Z
        rings=[]
        for d,g in [(-.60,.28),(0,.28),(.36,0),(3.86,0),(4.05,.10),(4.6,.10)]:
            # One-sided flare at the septum, with an outward shift toward the outer edges.
            rings.append(rr(USB_W+g,USB_H+2*g,2.12+g,d,mid,x+math.copysign(g*.50,x)))
        boolop(obj,loft('USB-C plug tunnel',rings))
    # The insert is printed with the outside face on the bed. The two sides of the
    # pressure frame grow in the build direction, leaving the full centre open for FPC.
    touch=(14.20+PIN_ADJUST) if raised else (7.20+PCB_ADJUST)
    if adjust is not None:touch=(14.2 if raised else 7.2)+adjust
    for sign,x in zip([-1,1],AXES):
        # Both ends have a flat land. The sloping transition avoids a shelf under the front shoe.
        def rail(y,lo,hi=19.40,w=3.24,rad=.35):
            return rr(w,hi-lo,rad,FACE-y,(hi+lo)/2,x)
        length=(16.6-touch)*1.1
        stack=[rail(55.01,touch),rail(51.90,touch),rail(51.90-length,16.60),
               rail(-12.35+length,16.60),rail(-12.35,touch),rail(-13.93,touch),
               rail(-14.24 if sign>0 else -14.55,touch+.47)]
        if sign>0:
            stack.extend([rail(-14.68,16.6),rail(-18.50,16.6),
                          rail(TIP,17.14,18.86,2.16,.22)])
        else:
            stack.append(rail(-14.80,touch+.78,19.18,2.80,.27))
        boolop(obj,loft('Rigid pressure beam',stack),'UNION')
        # Sliding ribs enter the rear ends of the existing inner two vents on the prism deck.
        # Their vertical shoulders block withdrawal after the lid is seated.
        def lock(y,w,t,r):
            return rr(w,t-26.26,r,FACE-y,(26.26+t)*.5,sign*15.4)
        locks=[lock(55.1,2.94,28.46,.24),lock(49.55,2.94,28.46,.24),
               lock(48.40,1.18,28.46,.20),lock(48.11,1.14,28.46,.18),
               lock(47.94,1.14,29.52,.23),lock(47.66,1.14,29.97,.23),
               lock(42.15,1.14,29.97,.23),lock(41.8,1.0,29.60,.19)]
        boolop(obj,loft('Vent key',locks),'UNION')
        # Guides on the last 6 mm of travel centre the PCB relative to the two plug apertures.
        # They stop short of the shell shoulders. Edges include the manufacturer's header carrier.
        inside=16.34 if sign<0 else 16.90
        def cheek(y,d):
            return rr(1.12-2*d,1.96-2*d,.29-d,FACE-y,pb+.04,sign*(inside+.56))
        boolop(obj,loft('PCB side guide',[cheek(54.95,0),cheek(48.55,0),cheek(48.25,.21)]),'UNION')
        if raised:
            # Full-length card-cage relief. The +X bearing strip is outside the SD envelope.
            def lower(y,inner,outer,z0,z1,r):
                return rr(outer-inner,z1-z0,r,FACE-y,(z0+z1)/2,sign*(inner+outer)/2)
            cap=HI-2.65 if sign>0 else HI
            profile=[lower(y,5.95,13.07,LO,cap-cut,.4) for y,cut in [(54.96,.70),(54.04,.70),(53.22,0.),(-13.45,0.)]]
            profile.append(lower(-13.99,6.20,12.83,LO+.26,cap-.32,.28))
            boolop(obj,loft('Pin runner',profile),'UNION')
            if sign>0:
                hi_step=[lower(y,11.45,13.12,HI-3.55,HI-cut,.29) for y,cut in
                         [(54.87,.70),(54.04,.70),(53.22,0.),(-13.52,0.),(-13.78,.26)]]
                boolop(obj,loft('SD bearing',hi_step),'UNION')
        else:
            # Bare PCB sits on the original six supports. Outboard runners retain it in transit.
            # Flush with all six seats so the leading PCB edge cannot snag on a step.
            inside=12.90
            outside=15.63 if sign<0 else 16.04
            def side(y,a,b,bot,top):
                return rr(b-a,top-bot,.22,FACE-y,(top+bot)/2,sign*(a+b)/2)
            boolop(obj,loft('Blade side bearer',[side(54.95,inside,outside,3.36,5.60),
              side(-13.44,inside,outside,3.36,5.60),side(-13.95,inside+.23,outside-.23,3.72,5.26)]),'UNION')
    # Identification pips on the inside. Outside remains plain.
    for x in ([-2.15,2.15] if raised else [0.]):
        boolop(obj,loft('ID',[circle(x,24.78,d,r,n=32) for d,r in [(3.9,.97),(4.33,.97),(4.65,.69)]]),'UNION')
    optimize(obj)
    obj.data.materials.clear()
    obj.data.materials.append(material)
    for f in obj.data.polygons:f.material_index=0
    for k,v in [('PCB Z',pb),('USB-C centre Z',pb+USB_Z),('USB-C pitch',U[1]-U[0]),
                ('USB-C aperture width',USB_W),('USB-C aperture height',USB_H)]:
        digit(obj,k+' / mm',v)
    return obj
plain=slide(LO,'03   Plain   |   无排针横压条',slide_mat,False)
pin=slide(HI,'03   Headers   |   排针横压条',pin_mat,True)
out_plain=export_part(plain,'03_No_Pins')
out_pin=export_part(pin,'03_With_Pins')

def plate(title,items,folder=PRINT):
    rels='<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Target="/3D/3dmodel.model" Id="r0" Type="http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel"/></Relationships>'
    types='<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="model" ContentType="application/vnd.ms-package.3dmanufacturing-3dmodel+xml"/></Types>'
    data=['<?xml version="1.0" encoding="utf-8"?>','<model unit="millimeter" xml:lang="en-US" xmlns="http://schemas.microsoft.com/3dmanufacturing/core/2015/02"><resources>']
    for k,(name,(vs,fs,_),x,y,turn) in enumerate(items,1):
        data.append(f'<object id="{k}" type="model" name="{name}"><mesh><vertices>')
        data.extend(f'<vertex x="{x}" y="{y}" z="{z}"/>' for x,y,z in vs)
        data.append('</vertices><triangles>')
        data.extend(f'<triangle v1="{a}" v2="{b}" v3="{c}"/>' for a,b,c in fs)
        data.append('</triangles></mesh></object>')
    data.append('</resources><build>')
    for k,(_,_,x,y,turn) in enumerate(items,1):
        rotation='0 1 0 -1 0 0 0 0 1' if turn else '1 0 0 0 1 0 0 0 1'
        data.append(f'<item objectid="{k}" transform="{rotation} {x:.3f} {y:.3f} 0"/>')
    data.append('</build></model>')
    with zipfile.ZipFile(folder/(title+'.3mf'),'w',zipfile.ZIP_DEFLATED) as z:
        for path,body in [('[Content_Types].xml',types),('_rels/.rels',rels),('3D/3dmodel.model',''.join(data))]:
            z.writestr(path,body)


def layout(tag,obj):
    return [('Slim_R8',out_shell,34,44,0),('Prism_Deck_40mm',out_deck,97,44,0),(tag,obj,96,116,0)]
plate('Slim_No_Pins',layout('Slide_No_Pins',out_plain))
plate('Slim_With_Pins',layout('Slide_With_Pins',out_pin))
plate('Slides_Only',[('Slide_No_Pins',out_plain,28,5,0),('Slide_With_Pins',out_pin,81,5,0)])
def upgrade():
    return [('Slim_R8',out_shell,34,44,0),('Slide_No_Pins',out_plain,96,12,0),('Slide_With_Pins',out_pin,96,56,0)]
plate('Slim_R8_Upgrade',upgrade())

# Compact J1-end gauges. Face down, equivalent print orientation to the carrier.
# From print to use: (x,y,z) -> (-x, z-16.268, y). The flat web stops at PCB front.
gauges=[]
extras=[]
def coupon(raised,level,delta):
    pb=HI if raised else LO
    touch=(14.20 if raised else 7.20)+delta
    low=2.0 if raised else 3.0
    high=touch+3.26
    obj=box('J1 fit '+str(level),36.4,high-low,0,1.8,.80,(high+low)/2,bevel=.16)
    for s,x in zip([-1,1],AXES):
        # The X axis is reversed because this coupon slides in from the J1 end.
        def strip(a,w,bottom,top):
            return loft('Finger',[rr(w-2*t,top-bottom-2*t,.31-t,h,(top+bottom)/2,-a,n=8)
                 for h,t in [(1.57,0),(8.42,0),(8.85,.21)]])
        boolop(obj,strip(x,3.24,touch,touch+2.86),'UNION')
        if raised:
            boolop(obj,strip(12.12*s,1.88,pb-3.54,pb),'UNION')
        else:
            boolop(obj,strip(14.36*s,2.38,pb-2.14,pb),'UNION')
    for j in range(level):
        boolop(obj,loft('Dot',[circle((j-(level-1)/2)*3.3,low+1.80,z,.92,n=32) for z in (-.40,2.25)]))
    optimize(obj)
    tag='Pins' if raised else 'Bare'
    stem=f'{tag}_{level}_{round(touch*100):04d}'
    obj.name=stem
    digit(obj,'Pressure Z (mm)',touch)
    obj.data.materials.clear()
    obj.data.materials.append(pin_mat if raised else slide_mat)
    for f in obj.data.polygons:f.material_index=0
    gauges.append((obj,pb,touch))
    return (stem,export_part(obj,stem,0,CAL),23+(level-1)*42,3,0)
for raised in (False,True):
    tag='Pins' if raised else 'Bare'
    plate(tag+'_Fit',[coupon(raised,i,d) for i,d in enumerate((0,.15,.30),1)],CAL)
    # Optional ready-to-print carriers matched to the two looser gauges.
    if '--fast' not in ARGS:
        alt=CAL/'matched'
        alt.mkdir(exist_ok=True)
        for i,adj in [(2,.15),(3,.30)]:
            pb=HI if raised else LO
            nm=f'{tag}_{i}_Slide'
            adjust=slide(pb,nm,slide_mat,raised,adj)
            export_part(adjust,nm,0,alt)
            fit_slide(adjust)
            extras.append((adjust,pb,adj))
def save_parts():
    """Keep the original editable meshes, before importing the optional board."""
    groups = [
        ('01   Parts   |   底座、上盖和两种插片', [
            (shell, -63, -13), (lid, 0, -13), (plain, 59, -35), (pin, 59, 12)]),
        ('02   Gauges   |   六个试配件', [
            (obj, (n%3-1)*42, 3 if pb==HI else -20)
            for n,(obj,pb,z) in enumerate(gauges)]),
        ('03   Slides   |   二、三档替换插片', [
            (obj, (n%2-.5)*53, 5 if pb==HI else -34)
            for n,(obj,pb,adj) in enumerate(extras)]),
    ]
    scenes=[]
    for title,items in groups:
        scene=bpy.data.scenes.new(title)
        scene.use_fake_user=True
        scene.unit_settings.system='METRIC'
        scene.unit_settings.scale_length=.001
        scene.unit_settings.length_unit='MILLIMETERS'
        scene.render.filepath='//preview/'
        scene.render.use_stamp_filename=False
        for obj,x,y in items:
            scene.collection.objects.link(obj)
            obj.rotation_euler=(0,0,0)
            obj.location=(x,y,0)
            obj.data.name=obj.name
        scenes.append(scene)
    bpy.context.window.scene=scenes[0]
    bpy.data.scenes.remove(sc)
    bpy.data.orphans_purge(do_recursive=True)
    assert len(bpy.data.meshes)==len(bpy.data.objects)==14
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            space=area.spaces.active
            space.clip_end=10000
            space.overlay.show_overlays=False
            space.shading.color_type='MATERIAL'
            space.shading.show_cavity=True
            space.shading.cavity_type='BOTH'
            space.shading.show_shadows=True
            view=space.region_3d
            view.view_distance=180
            view.view_rotation=Vector((-73,148,-157)).to_track_quat('-Z','Y')
            view.view_location=(0,0,18)
            view.view_perspective='ORTHO'
    bpy.context.view_layer.update()
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'PrismDock_40_R8_Parts.blend'),compress=True)

if '--parts-blend' in ARGS:
    save_parts()
    sys.exit(0)
if '--geometry' in ARGS:sys.exit(0)
# Map the actual tessellated STEP solids into one selectable engineering reference per component.
# STEP original XYZ mm -> (-Y-6.32888, X+16.62055, Z) with USB at +Y.
solder=mat('Gold pads',(.56,.292,.062),.3,.52)
green=mat('PCB  /  Carbon',(.014,.019,.022),.41)
cream=mat('J1  /  DSI',(.83,.78,.62),.44)
steel=mat('Shield',(.45,.48,.51),.32,.68)
metal2=mat('Type C',(.38,.4,.45),.28,.72)
dark=mat('SMD',(.023,.026,.031),.5,.1)
legend=mat('Legend',(.72,.74,.72),.6)
colors={0:green,1:solder,2:solder,3:legend,4:legend,54:metal2,55:metal2,56:steel,
    57:cream,58:cream,59:dark,60:cream,61:steel,62:cream,63:solder,64:solder}
names={0:'PCB',1:'Pads top',2:'Pads below',3:'Silk top',4:'Silk below',54:'J10 HUSB',55:'J9 FUSB',
    56:'J11 microSD',57:'J8 BOOT',58:'J7 RESET',59:'J2 CSI',60:'RGB',61:'P4 + C61',62:'J1 DSI',63:'Header R',64:'Header L'}
pcparts={}
with gzip.open(OUT/'src'/'WT9932P4C61-TINY_V1.1.json.gz','rt') as fi:
    for idx,vs,fs in json.load(fi):
        ob=mesh('P4 %02d   |   '%idx+names.get(idx,'SMD'),vs,fs,colors.get(idx,dark),ctrl)
        pcparts[idx]=ob
        ob.location=(0,DY,LO)
        ob['STEP component index']=idx
        ob.data.name=ob.name
headers={pcparts[63],pcparts[64]}
# 15 way FFC. Use smooth semicircles in the YZ plane instead of folding at a sharp edge.
FW=16.10
FT=.30
TAILS=(3.5,3.5)              # nominal inserted lengths in the two ZIF connectors
FLEN=100.
Y0=DY-34.31654
Y1=L/2+.40
Z1=LO+ZREF+BEARING-1.45
free=FLEN-sum(TAILS)
def ribbon_path(raised):
    z0=(HI if raised else LO)+2.35616
    r1,r2=(3.68,3.00) if raised else (3.52192,3.625)
    rear=39.05 if raised else 38.20
    # Solve the common tangent of two opposite bends at a fixed free length.
    # Arc one starts heading -Y and ends slightly downward. Arc two returns to the screen.
    def calc(angle):
        front=(Y0+2*rear-Y1+(r1+r2)*(pi-angle)-free+(r1+r2)*math.sin(angle)/math.cos(angle)+rear*(1/math.cos(angle)-1))/(1+1/math.cos(angle))
        flat=(rear-front+(r1+r2)*math.sin(angle))/math.cos(angle)
        err=z0+(r1+r2)*(1+math.cos(angle))+flat*math.sin(angle)-Z1
        return err,front,flat
    a,b=-.3,.3
    for _ in range(60):
        m=(a+b)/2
        if calc(m)[0]<0:a=m
        else:b=m
    err,front,flat=calc(m)
    assert abs(err)<1e-6 and min(Y0-front,rear-Y1)>3.0
    path=[(Y0,z0,0.,1.)]
    for i in range(81):
        t=(pi-m)*i/80
        path.append((front-r1*sin(t),z0+r1*(1.-cos(t)),sin(t),cos(t)))
    for i in range(81):
        t=m+(pi-m)*i/80
        path.append((rear+r2*sin(t),Z1-r2*(1.+cos(t)),sin(t),-cos(t)))
    path.append((Y1,Z1,0.,1.))
    actual=sum(math.hypot(j[0]-i[0],j[1]-i[1]) for i,j in zip(path,path[1:]))
    print('FFC',raised,actual,front,rear,m,flush=True)
    assert abs(actual-free)<.01
    rings=[[(u*FW/2,y+v*FT/2*ny,z+v*FT/2*nz) for u,v in
            [(-1,-1),(1,-1),(1,1),(-1,1)]] for y,z,ny,nz in path]
    o=loft('100 mm   |   '+('带排针' if raised else '无排针'),rings,white,flex)
    optimize(o)
    for k,v in [('Length',FLEN),('Free',free),('R front',r1),('R rear',r2)]:digit(o,k,v)
    return o,dict(bend_radii=[r1,r2],free=round(actual,4),total=FLEN,width=FW,thickness=FT,
        angle_deg=round(math.degrees(m),3),front_Y=round(front,4),rear_Y=rear)
ffc,routeA=ribbon_path(False)
ffc_hi,routeB=ribbon_path(True)
for co in refcols:
    for o in co.objects:o.location.z+=LO+ZREF
lid.location.z+=LO+ZREF
fit_slide(plain)
fit_slide(pin)
bpy.context.view_layer.update()

def BV(ob,shift=(0,0,0)):
    me=ob.data
    me.calc_loop_triangles()
    m=Matrix.Translation(shift)@ob.matrix_world
    return BVHTree.FromPolygons([m@v.co for v in me.vertices],
        [tuple(t.vertices) for t in me.loop_triangles],all_triangles=True)
functional={}
def validate():
    clashes=[]
    def cmp(label,t1,t2):
        hit=t1.overlap(t2)
        if hit:
            print('CLASH',label,hit[:2],flush=True)
            clashes.append([label,len(hit)])
            return True
    def remove(ob):
        bpy.data.objects.remove(ob,do_unlink=True)
    b=BV(shell)
    cap=BV(lid)
    cmp('lid vs base',BV(lid,(0,0,.02)),b)
    cmp('prism vs ledge',BV(cube,(0,0,.02)),cap)
    for o in board.objects:
        cmp(o.name+' vs base',BV(o,(0,0,.02)),b)
        cmp(o.name+' vs lid',BV(o),cap)
    # Reorient each sliding gauge over the actual two front pad positions.
    for obj,pb,z in gauges:
        obj.rotation_euler=(pi/2,0,pi)
        obj.location=(0,-14.66784-1.80-.015,0)
        bpy.context.view_layer.update()
        for x in AXES:
            g=BV(obj)
            for s,h,at in [(1,z,x),(-1,pb,math.copysign(12.12 if pb==HI else 14.36,x))]:
                p=g.ray_cast(Vector((at,-13.28847,pb+1.50)),Vector((0,0,s)))[0]
                assert p and abs(p.z-h)<.001,(obj.name,p,h)
        for idx,o in pcparts.items():
            if o in headers and pb==LO:continue
            if idx in [0,1,2,3,4,63,64]:continue
            cmp('gauge '+obj.name+' '+o.name,g,BV(o,(0,0,pb-LO)))
    for obj,pb,adj in extras:
        g=BV(obj)
        for x in AXES:
            for y in (-13.28847,52.75153):
                p=g.ray_cast(Vector((x,y,pb+1.50)),Vector((0,0,1)))[0]
                assert p and abs(p.z-adj-(14.2 if pb==HI else 7.2))<.001
        cmp(obj.name+' vs base',BV(obj,(0,0,.015)),b)
        cmp(obj.name+' vs lid',g,cap)
    for name,pb,gate,cable in [('Bare',LO,plain,ffc),('Pins',HI,pin,ffc_hi)]:
        dz=pb-LO
        g=BV(gate)
        f=BV(cable)
        cmp(name+' cable base',f,b)
        cmp(name+' cable lid',f,cap)
        cmp(name+' cable slide',f,g)
        cmp(name+' slide lid',g,cap)
        # Measure all four actual pressure faces, then verify positive anti-lift
        # and anti-withdrawal contact (the latter depends on the lid staying down).
        target=(14.20+PIN_ADJUST) if pb==HI else (7.20+PCB_ADJUST)
        pads=[]
        for x in AXES:
            for y in (-13.28847,52.75153):
                point=g.ray_cast(Vector((x,y,pb+1.50)),Vector((0,0,1.)))[0]
                assert point and abs(point.z-target)<.001, (x,y,point,target)
                pads.append(round(point.z,3))
        assert cap.overlap(BV(gate,(0,.90,0))), 'lid stop'
        assert b.overlap(BV(gate,(0,0,.50))), 'lift stop'
        # Free end of ribbon travels above the PCB, before screen installation.
        for i in range(171):
            if cmp(name+' FPC insertion '+str(i),b,BV(cable,(0,i*.50,0))):break
        def contact_at(other,vec):
            lo,hi=0.,1.
            def blocked(a):
                return other.overlap(BV(gate,Vector((0,0,.015))+Vector(vec)*a))
            assert blocked(hi) and not blocked(0.)
            for _ in range(13):
                mid=(lo+hi)*.5
                if blocked(mid):hi=mid
                else:lo=mid
            return round(hi,3)
        backswing=contact_at(cap,(0,1,0))
        forward=contact_at(b,(0,-1,0))
        uplift=round(contact_at(b,(0,0,1))+.015,3)
        print('Travel from flush (in, out, up)',name,forward,backswing,uplift,flush=True)
        assert .1<forward<.35 and .10<backswing<.9 and .1<uplift<.45
        functional[name]=dict(contact_faces_z=pads, gate_movement_from_flush_mm=dict(inward=forward,
                       rearward_with_lid=backswing,upward_in_base=uplift))
        for o in board.objects:
            cmp(name+' screen FPC '+o.name,f,BV(o))
            cmp(name+' screen slide '+o.name,g,BV(o))
        # Full-stroke conservative bounds for all STEP components. Contacts at bearing planes
        # are backed off by 0.012 mm only. Copper/silk are graphic layers.
        for idx,o in pcparts.items():
            if o in headers and pb==LO:continue
            if idx in [1,2,3,4]:continue
            t=BV(o,(0,0,dz))
            cmp(name+' FPC '+o.name,t,f)
            cmp(name+' lid '+o.name,t,cap)
            xx,yy,zz=zip(*(o.matrix_world@Vector(p) for p in o.bound_box))
            x0,x1=min(xx),max(xx)
            y0,y1=min(yy),max(yy)
            z0,z1=min(zz)+dz,max(zz)+dz
            if idx==0:z0+=.012
            if idx in [63,64]:z1-=.012
            if idx not in [0,63,64]:cmp(name+' seated '+o.name,t,g)
            for phase,obj,start,finish in [('PCB to carrier',g,y0-76.,y1),('module to shell',b,y0,y1+85.)]:
                p=box('swept envelope',x1-x0,finish-start,z0,z1,.004,(start+finish)/2,(x0+x1)/2)
                cmp(name+' '+phase+' '+o.name,obj,BV(p))
                remove(p)
        # Exact carrier at 0.25 mm intervals, including both ends and the last part of engagement.
        for i in range(341):
            if cmp(name+' insertion '+str(i),b,BV(gate,(0,i*.25,.015))):break
        for i in range(12):
            cmp(name+' cover down '+str(i),g,BV(lid,(0,0,.25+i*.25)))
        for x in U:
            # Rounded plug boot, 11.0 x 6.6 mm from the receptacle face to outside.
            p=loft('USB test',[rr(11,6.6,1.9,z,pb+USB_Z,x) for z in (-22,FACE-54.13)])
            fit_slide(p)
            bpy.context.view_layer.update()
            cmp(name+' boot vs base',BV(p),b)
            cmp(name+' boot vs slide',BV(p),g)
            remove(p)
        for x,y,key in KEYS:
            p=loft('probe',[circle(x,y,z,1.0) for z in (pb+4.13,33.0)])
            for label,obj in [('FFC',f),('lid',cap),('slide',g),('base',b)]:
                cmp(name+' probe '+key+' '+label,BV(p),obj)
            remove(p)
    return clashes
clashes=validate()
report=dict(blender=bpy.app.version_string,unit='mm',USB_center_x=U,
        USB_center_z=[round(p+USB_Z,4) for p in (LO,HI)],PCB_bottom=[LO,HI],header_length=8.54,
        pin_clearance=round(HI-8.54-FLOOR,3),nominal_contact_z=[7.20+PCB_ADJUST,14.20+PIN_ADJUST],opening=[USB_W,USB_H],
        central_web=round(U[1]-U[0]-USB_W,4),plug_test=[11.,6.6,1.9],ledge_to_lid=round(28.8-LIP,3),
        assembly_test=dict(board_sweep=76.,module_sweep=85.,rail_step=.25,rail_samples=341,cable_step=.5,cable_samples=171,board_contact_offset=.012,rail_contact_offset=.015),
        FFC=[routeA,routeB],mesh={k:o[2] for k,o in zip(['shell','deck','plain','pinned'],[out_shell,out_deck,out_plain,out_pin])},
        features=functional,digital_clashes=clashes)
print('Clashes:',len(clashes),flush=True)
(OUT/'src'/'mesh_check.json').write_text(json.dumps(report,indent=2,ensure_ascii=False),encoding='utf-8')
assert not clashes
if '--check' in ARGS:sys.exit(0)
# ---- Studio ----
sc.render.engine='CYCLES'
sc.cycles.samples=48
sc.cycles.use_denoising=True
sc.cycles.adaptive_threshold=.027
sc.cycles.max_bounces=12
sc.cycles.glossy_bounces=6
sc.cycles.transmission_bounces=9
sc.cycles.transparent_max_bounces=8
sc.cycles.sample_clamp_indirect=7
sc.cycles.use_light_tree=True
def accelerate():
    pref=bpy.context.preferences.addons['cycles'].preferences
    for kind in ['OPTIX','CUDA','HIP','METAL','ONEAPI']:
        try:
            pref.compute_device_type=kind
            pref.get_devices()
            found=False
            for dev in pref.devices:
                dev.use=(dev.type==kind)
                if dev.use:found=True
            if found:
                sc.cycles.device='GPU'
                return
        except (RuntimeError,TypeError):
            pass
    sc.cycles.device='CPU'
accelerate()
sc.view_settings.view_transform='AgX'
sc.view_settings.look='AgX - Medium High Contrast'
sc.view_settings.exposure=-.25
sc.render.resolution_percentage=100
sc.render.image_settings.file_format='PNG'
sc.render.image_settings.color_mode='RGB'
sc.world=bpy.data.worlds.new('Soft daylight')
sc.world.use_nodes=True
bg=sc.world.node_tree.nodes['Background']
bg.inputs[0].default_value=(.76,.86,1,1)
bg.inputs[1].default_value=.42
def area(name,pos,target,w,h,power,c,sp=1):
    light=bpy.data.lights.new(name,'AREA')
    light.energy=power
    light.color=c
    light.shape='RECTANGLE'
    light.size=w
    light.size_y=h
    light.specular_factor=sp
    light.use_shadow=True
    lamp=bpy.data.objects.new(name,light)
    studio.objects.link(lamp)
    lamp.location=pos
    lamp.rotation_euler=(Vector(target)-Vector(pos)).to_track_quat('-Z','Y').to_euler()
    return lamp
area('Key',(-76,-68,134),(0,0,17),106,84,290000,(1,.89,.76))
area('Top strip',(52,74,108),(0,10,23),94,16,215000,(.83,.945,1))
area('Cool fill',(110,-23,76),(0,0,25),48,96,118000,(.68,.84,1))
area('Edge strip',(-79,57,63),(0,0,35),19,85,110000,(.86,1,.985))
area('Bounce',(-77,-100,56),(0,0,23),26,84,29000,(1,.91,.77))
bgmat=mat('Studio   |   Mist',(.34,.41,.445),.74)
sheet('Ground',[(-2000,-2000,-.045),(2000,-2000,-.045),(2000,2000,-.045),(-2000,2000,-.045)],bgmat,studio)
def camera(name,origin,aim,scale):
    camdata=bpy.data.cameras.new(name)
    camdata.type='ORTHO'
    camdata.ortho_scale=scale
    camdata.lens=60
    camdata.clip_start=.1;camdata.clip_end=5000
    cm=bpy.data.objects.new(name,camdata)
    studio.objects.link(cm)
    cm.location=origin
    cm.rotation_euler=(Vector(aim)-Vector(origin)).to_track_quat('-Z','Y').to_euler()
    return cm

def clone(ob,name,co):
    t=ob.copy()
    t.name=name
    co.objects.link(t)
    return t
def at(ob,offset,co,label):
    t=clone(ob,label+' / '+ob.name,co)
    t.location+=Vector(offset)
    return t
for obj,pb,z in gauges:
    parts.objects.unlink(obj)
for obj,pb,z in extras:
    bpy.data.objects.remove(obj,do_unlink=True)
for o in headers:ctrl.objects.unlink(o)
parts.objects.unlink(pin)
flex.objects.unlink(ffc_hi)
area('Port light',(20,146,69),(0,56,17),160,57,97000,(1,.96,.92))
rearcam=camera('A   |   背面',(-52,212,100),(0,11,30),131)
paircam=camera('B   |   低位与高位',(-12,260,55),(0,37,18),158)
incam=camera('C   |   两款插片',(62,-202,175),(0,-3,10),146)
partcam=camera('D   |   水平推入',(-152,221,202),(0,32,14),165)
slidecam=camera('E   |   排针托臂',(129,-124,103),(0,20,12),105)
pcam=camera('F   |   装盘',(77,-155,366),(0,-4,14),200)
topcam=camera('G   |   走线',(52,-90,329),(0,9,16),129)
camfront=camera('H   |   正面',(62,-207,111),(0,7,33),134)
sc.camera=rearcam
sc.render.resolution_x=1400
sc.render.resolution_y=1180
sc.render.filepath='//preview/01_No_Pins.png'
studio.hide_select=True
for ob in studio.objects:ob.hide_set(True)
bpy.ops.object.select_all(action='DESELECT')
bpy.context.view_layer.objects.active=lid
for workspace in bpy.data.screens:
    for ar in workspace.areas:
        if ar.type=='VIEW_3D':
            space=ar.spaces.active
            space.clip_start=.05
            space.clip_end=10000
            space.overlay.show_overlays=False
            space.shading.type='SOLID'
            space.shading.color_type='MATERIAL'
            space.shading.light='STUDIO'
            space.shading.studio_light='paint.sl'
            space.shading.show_cavity=True
            space.shading.cavity_type='BOTH'
            space.shading.curvature_ridge_factor=1.4
            space.shading.show_shadows=True
            space.shading.show_object_outline=False
            space.region_3d.view_distance=142
            space.region_3d.view_rotation=(Vector((84,-145,142))).to_track_quat('Z','Y')
            space.region_3d.view_location=(0,8,20)
            space.region_3d.view_perspective='ORTHO'
bpy.context.view_layer.update()
def render(scene,path,w,h,samples):
    scene.render.resolution_x=w
    scene.render.resolution_y=h
    scene.cycles.samples=samples
    scene.render.filepath=str(path)
    bpy.ops.render.render(scene=scene.name,write_still=True)

# All scenes share the same source mesh for each part. Only the transforms differ.

def scene_new(title,cam,filename,w,h):
    dst=sc.copy()
    dst.name=title
    for co in list(dst.collection.children):
        if co!=studio or cam is None:dst.collection.children.unlink(co)
    dst.camera=cam
    dst.render.filepath='//preview/'+filename+'.png'
    dst.render.resolution_x=w
    dst.render.resolution_y=h
    return dst
def assemble(dst,high,label,origin=(0,0,0),mode='all'):
    def group(tag):
        c=bpy.data.collections.new(label+'   |   '+tag)
        dst.collection.children.link(c)
        return c
    solids=group('打印件')
    PC=group('开发板')
    def item(o,col,xyz=(0,0,0)):
        return at(o,Vector(origin)+Vector(xyz),col,label)
    dz=HI-LO if high else 0
    travel=47 if mode=='drop' else 0
    if mode!='sled':item(shell,solids)
    item(pin if high else plain,solids,(0,travel,0))
    for k,o in pcparts.items():
        if not high and o in headers:continue
        item(o,PC,(0,travel,dz))
    if mode=='sled':return
    elec=group('排线与屏幕')
    item(ffc_hi if high else ffc,elec,(0,travel,0))
    if mode in ('route','drop'):return
    item(lid,solids)
    for o in board.objects:item(o,elec)
    if mode!='pair':
        for o in optic.objects:item(o,elec)
ps=scene_new('02   Headers   |   向下排针',rearcam,'02_With_Pins',1400,1180)
assemble(ps,True,'B')
both=scene_new('03   USB   |   左无针 · 右有针',paircam,'03_Compare',1780,790)
assemble(both,False,'Left',(34,0,0),'pair')
assemble(both,True,'Right',(-34,0,0),'pair')
backs=scene_new('04   Slides   |   插片内侧',incam,'04_Slides',1520,1210)
at(plain,(-27,-23,-SILL),backs.collection,'Inside A')
at(pin,(27,-23,-SILL),backs.collection,'Inside B')
drop=scene_new('05   Install   |   水平推入',partcam,'05_Install',1380,1510)
assemble(drop,True,'Install',mode='drop')
sled=scene_new('06   Hold   |   开发板与排针托臂',slidecam,'06_Hold',1340,1300)
assemble(sled,True,'Tray',(0,0,-1.95),mode='sled')
routing=scene_new('07   FPC   |   带针走线',topcam,'07_Routing',1260,1400)
assemble(routing,True,'FPC',mode='route')
pn=scene_new('08   Print A   |   无针打印',None,'08_Print_No_Pins',1390,1320)
pp=scene_new('09   Print B   |   带针打印',None,'09_Print_With_Pins',1390,1320)
for scene,ins in [(pn,plain),(pp,pin)]:
    for ob,(_,_,x,y,turn) in zip([shell,lid,ins],layout('Back',None)):
        twin=clone(ob,ob.name+'  /  flat',scene.collection)
        twin.rotation_euler=(0,0,0)
        twin.location=(x-64.275,y-75,0)
kit=scene_new('10   Upgrade   |   新底座和两种插片',None,'10_Upgrade',1480,1230)
for ob,(_,_,x,y,turn) in zip([shell,plain,pin],upgrade()):
    twin=clone(ob,ob.name+'  /  upgrade',kit.collection)
    twin.rotation_euler=(0,0,0)
    twin.location=(x-62,y-55,0)
kitcam=camera('I   |   升级套装',(94,-125,332),(0,1,18),185)
gcam=camera('J   |   试片',(22,-138,202),(0,0,4),149)
proof=scene_new('11   Gauges   |   六个局部量规',gcam,'11_Gauges',1700,887)
for n,(ob,pb,z) in enumerate(gauges):
    proof.collection.objects.link(ob)
    ob.rotation_euler=(0,0,0)
    ob.location=(((n%3)-1)*42,3 if pb==HI else -20,0)
explcam=camera('K   |   装配分解',(-158,254,182),(0,22,57),191)
expl=scene_new('12   Assembly   |   装配分解',explcam,'12_Assembly',1500,1720)
assemble(expl,True,'Assembly',mode='drop')
at(lid,(0,0,48),expl.collection,'Top')
for o in board.objects:at(o,(0,0,27),expl.collection,'LCD')
for o in optic.objects:at(o,(0,0,61),expl.collection,'Optics')
scenes=(sc,ps,both,backs,drop,sled,routing,pn,pp,kit,proof,expl)
for scene in scenes:
    scene.use_fake_user=True
    scene.render.film_transparent=False
    scene.render.image_settings.color_depth='8'
    scene.render.resolution_percentage=100
    scene.render.use_file_extension=True
    scene.cycles.samples=48
    bpy.context.window.scene=scene
    bpy.context.view_layer.update()
    if studio.name in scene.collection.children:
        for ob in studio.objects:ob.hide_set(True,view_layer=scene.view_layers[0])
bpy.context.window.scene=drop
bpy.context.view_layer.update()
for area_ in bpy.context.screen.areas:
    if area_.type=='VIEW_3D':
        region=area_.spaces.active.region_3d
        region.view_distance=183
        region.view_location=(0,32,13)
        region.view_rotation=(Vector((-141,203,185))).to_track_quat('Z','Y')

info=bpy.data.texts.new('使用说明  |  README')
info.use_fake_user=True
info.write("""PrismDock 40   /   R8  ·  Slim  /  mm

01、02   分别装入无排针和带向下排针的开发板。
03   从双 USB-C 一面看，左边无排针，右边带排针。
04   看两款插片内侧。一点为无排针，两点为带排针。
05、06   在底座外，USB 端先行，沿压条内侧将板卡推向挡板。托住一整组从背面沿导槽水平推入。\n前端插榫对准 J1 旁固定孔。屏幕就位后，盖板内侧两条通风槽对准插片的止退键。
07   带排针版 100 mm 排线示意。排线向前折回，从黑色 J2 上方跨过。
08、09   打印场景各含三个模型。上盖沿用 Slim R6，底座为新滑槽版，两种插片只选一种。
10   保留已打印的 Slim R6 上盖，打印新底座和两种插片，使用时二选一。
11   J1 端试配件。1、2、3 个圆孔依次表示原高、提高 0.15、0.30 mm。\n12   分解示意，装配顺序详见 README.md。
挡板关闭 microSD 开口。突出板边的存储卡可能干涉，装入前须核实。
""")
if '--test' not in ARGS:
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'PrismDock_40_R8.blend'),compress=True)
if '--no-render' not in ARGS:
    for scene in (drop,sled,backs,expl,proof,kit,both,ps,sc,routing,pp,pn):
        if scene in [pn,pp,kit]:
            scene.collection.children.link(studio)
            scene.camera=kitcam if scene==kit else pcam
        is_test='--test' in ARGS
        res=scene.render
        fn=res.filepath.replace(chr(92),'/').rsplit('/',1)[-1]
        render(scene,(OUT.parent/'tmp'/'r8' if is_test else RENDER)/fn,
               res.resolution_x//(2 if is_test else 1),res.resolution_y//(2 if is_test else 1),10 if is_test else 36)
