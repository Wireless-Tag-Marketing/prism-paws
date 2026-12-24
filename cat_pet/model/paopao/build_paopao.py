"""Build the editable Paopao in Blender 5.2. Run with --background --factory-startup."""
from pathlib import Path
from math import sin, cos, pi, atan2, hypot, exp, sqrt
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
import bpy
import json
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import export_mesh

assert bpy.app.version[:2] == (5, 2), 'Use Blender 5.2'
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
config = json.loads((HERE.parents[1] / 'KuroCat/src/paopao.json').read_text(encoding='utf8'))
sc.name = 'Paopao | 泡泡 · 美短银虎斑加白'
sc.unit_settings.system = 'NONE'
sc['character'] = '泡泡 / paopao'
sc['axes'] = 'Z up, -Y front. The desktop mesh uses the base cage of Paopao.Body and Paopao.Ear.R.'


def collection(name):
    col = bpy.data.collections.new(name)
    sc.collection.children.link(col)
    return col


body_col = collection('01   Coat  ·  头身与耳朵')
face_col = collection('02   Expression  ·  眼睛与口鼻')
legs_col = collection('03   Paws & tail  ·  四肢和尾巴')
gear_col = collection('04   Paopao  ·  项圈与名牌')
studio = collection('05   Studio  ·  相机和灯光')


def clamp(v):
    return min(1., max(0., v))


def s(a, b, x):
    t = clamp((x-a)/(b-a))
    return t*t*(3-2*t)


def rgb(code):
    return Vector(tuple(bytes.fromhex(code.lstrip('#')))) / 255


def linear(color):
    return tuple(c / 12.92 if c <= .04045 else ((c+.055)/1.055)**2.4 for c in color) + (1.,)


def mat(name, code, rough=.53, painted=False, fuzzy=False, spec=.32):
    m = bpy.data.materials.new(name)
    tree = m.node_tree
    bs = tree.nodes.get('Principled BSDF')
    bs.inputs['Base Color'].default_value = m.diffuse_color = linear(rgb(code))
    bs.inputs['Roughness'].default_value = rough
    bs.inputs['Specular IOR Level'].default_value = spec
    if painted:
        attr = tree.nodes.new('ShaderNodeVertexColor')
        attr.layer_name = 'Coat'
        attr.location = (-350, 370)
        tree.links.new(attr.outputs['Color'], bs.inputs['Base Color'])
    if fuzzy:
        bs.inputs['Sheen Weight'].default_value = .16
        bs.inputs['Sheen Roughness'].default_value = .72
        coords = tree.nodes.new('ShaderNodeTexCoord')
        coords.location = (-870, -200)
        noise = tree.nodes.new('ShaderNodeTexNoise')
        noise.location = (-610, -180)
        noise.inputs['Scale'].default_value = 205
        noise.inputs['Detail'].default_value = 2.
        tree.links.new(coords.outputs['Object'], noise.inputs['Vector'])
        bump = tree.nodes.new('ShaderNodeBump')
        bump.location = (-310, -150)
        bump.inputs['Strength'].default_value = .22
        bump.inputs['Distance'].default_value = .00135
        tree.links.new(noise.outputs['Fac'], bump.inputs['Height'])
        tree.links.new(bump.outputs['Normal'], bs.inputs['Normal'])
    return m


silver, cream, ink, pink, smoke = (rgb(config[k]) for k in (
    'furColor', 'bellyBibColor', 'stripeColor', 'earInnerColor', 'furSecondaryColor'))
coat = mat('Paopao | Silver & charcoal · Coat', config['furColor'], .73, True, True)
ivory = mat('Paopao | White mittens · Coat', config['pawColor'], .74, False, True)
thread = mat('Paopao | Whiskers', '#FFFEFB')
liner = mat('Paopao | Lash line', '#1d1b25', .48)
smile = mat('Paopao | Smile', config['mouthColor'], .48)
nose = mat('Paopao | Rose nose', config['noseColor'], .39, True)
pawpink = mat('Paopao | Toe beans', '#e4a3a6', .65)
dots = mat('Paopao | Whisker roots', '#afa8a1', .8)
iris = mat('Paopao | Sage iris', '#92a77e', .31, True, False, .26)
pupil = mat('Paopao | Pupil', config['pupilColor'], .22, False, False, .20)
shine = mat('Paopao | Catchlights', '#fffdf5', .19)
shine.node_tree.nodes.get('Principled BSDF').inputs['Emission Color'].default_value = (1, .99, .98, 1)
shine.node_tree.nodes.get('Principled BSDF').inputs['Emission Strength'].default_value = .65


def obj(name, data, col, material=None):
    ob = bpy.data.objects.new(name, data)
    col.objects.link(ob)
    if material:
        data.materials.append(material)
    return ob


def mesh(name, verts, faces, col, material, colors=None, subdiv=1):
    geo = bpy.data.meshes.new(name)
    geo.from_pydata(verts, [], faces)
    geo.update()
    assert not geo.validate(), name
    ob = obj(name, geo, col, material)
    geo.polygons.foreach_set('use_smooth', [True] * len(geo.polygons))
    if colors:
        a = geo.color_attributes.new(name='Coat', type='BYTE_COLOR', domain='POINT')
        for d, c in zip(a.data, colors):
            d.color_srgb = tuple(c) + (1.,)
    if subdiv:
        mod = ob.modifiers.new('Surface · smooth', 'SUBSURF')
        mod.levels = mod.render_levels = subdiv
    return ob


def spline(controls, steps):
    """Cubic cross-sections with a shared seam on the back of each loop."""
    pts = list(map(Vector, controls))
    for j in range(len(pts)-1):
        a,b,c,d = pts[max(0,j-1)],pts[j],pts[j+1],pts[min(len(pts)-1,j+2)]
        for k in range(steps):
            t = k / steps
            yield b + .5*t*((c-a)+t*((2*a - 5*b + 4*c - d)+t*(-a+3*b-3*c+d)))
    yield pts[-1]


def rings(name, rows, n, point, col, material, paint=None, subdiv=1):
    verts, faces, colors = [], [], []
    for j, row in enumerate(rows):
        for i in range(n):
            angle = 2*pi*i/n
            p = point(row, angle)
            verts.append(p)
            if paint:
                colors.append(paint(p, row, angle))
            if j:
                a = (j-1)*n+i
                b = (j-1)*n+(i+1)%n
                faces.append((a,b,b+n,a+n))
    faces.append(tuple(reversed(range(n))))
    faces.append(tuple(range(len(verts)-n,len(verts))))
    return mesh(name, verts, faces, col, material, colors, subdiv)


def sphere(name, pos, size, material, col=face_col, segments=32):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=max(12,segments//2), location=pos)
    ob = bpy.context.object
    ob.name = name
    for other in list(ob.users_collection):
        other.objects.unlink(ob)
    col.objects.link(ob)
    ob.scale = size
    ob.data.materials.append(material)
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


def curve(name, knots, radius, material, col=face_col, radii=None):
    data = bpy.data.curves.new(name, type='CURVE')
    data.dimensions = '3D'
    data.resolution_u = 14
    data.bevel_depth = radius
    data.bevel_resolution = 4
    data.use_fill_caps = True
    line = data.splines.new('BEZIER')
    line.bezier_points.add(len(knots)-1)
    for i, (p,co) in enumerate(zip(line.bezier_points, knots)):
        p.co = co
        p.handle_left_type = p.handle_right_type = 'AUTO'
        if radii:
            p.radius = radii[i]
    return obj(name, data, col, material)


# Profile height, half-width, depth, and fore/aft shift. Model the shoulders,
# haunches, cheek pads, bridge and eye sockets in the same continuous cage.
sections = [
    (.004,.14,.12,.064),(.009,.384,.35,.066),(.039,.552,.453,.077),
    (.136,.673,.568,.072),(.292,.759,.636,.056),(.46,.778,.654,.044),
    (.66,.739,.612,.030),(.873,.653,.549,.012),(1.04,.608,.525,0),
    (1.17,.588,.491,0),(1.305,.549,.449,0),(1.385,.597,.485,0),
    (1.46,.635,.513,0),(1.535,.646,.523,0),(1.628,.624,.508,0),
    (1.718,.592,.482,0),(1.80,.563,.452,0),(1.86,.515,.398,0),
    (1.914,.435,.331,0),(1.955,.322,.241,0),(1.977,.169,.125,0),
    (1.98,.039,.030,0)]


def torso(row, a):
    z,w,d,offset = row
    x = sin(a)*w
    y = -cos(a)*d + offset
    if y < 0:
        t = z - 1.56
        pad = hypot((abs(x)-.115)/.216, (t+.073)/.156)
        bridge = hypot(x/.133,(t-.022)/.19)
        socket = hypot((abs(x)-.237)/.19, (t-.112)/.128)
        y -= .067*(1-s(0,1,pad)) + .040*(1-s(0,1,bridge)) - .014*(1-s(0,1,socket))
        # A gentle breastbone and two soft shoulder ridges above the animated legs.
        y -= .023*exp(-((abs(x)-.325)/.154)**2 - ((z-.836)/.235)**2)*s(0,.27,-y)
    return x,y,z


def stroke(x, y, path, r):
    # A bent, tapering motif. Leave enough width for interpolation on the cage.
    mask = 0.
    for i, (a, b) in enumerate(zip(path, path[1:])):
        dx, dy = b[0] - a[0], b[1] - a[1]
        f = clamp(((x - a[0])*dx + (y - a[1])*dy)/(dx*dx + dy*dy))
        dist = hypot(x - a[0] - f*dx, y - a[1] - f*dy)
        t = (i + f)/(len(path)-1)
        radius = r * (.75 + .25*sin(pi*t))
        mask = max(mask, (1-s(.30*radius, radius, dist))*s(-.08,.14,t)*(1-s(.80,1.08,t)))
    return mask


def pattern(p, row, angle):
    x,y,z = p
    a = abs(atan2(x,-y))
    h = (z-1.56)/.44
    u = abs(x/.62 + .012*h)
    v = abs(x/.62)
    edge = .013*sin(x*26+z*19) + .008*sin(x*65+z*37) + .011*sin(37*y+9*x)
    h += .45*edge
    v += .45*edge

    # The white bib narrows between silver forelegs. The dorsal spine and
    # marbled bullseye follow the side profile so no stripe crosses the seam.
    bib = .36 + .42*s(.53,1.32,z) + .59*(1-s(.14,.43,z)) + .043*sin(z*9+4*x)
    white = 1-s(-.088,.088,a-bib+edge)
    q = (a-1.52)/.91 + .22*(z-.55)
    k = (z-.53)/.435 - .11*q
    radius = hypot(q,k+.105*sin(q*3.2))
    radial = radius + .048*sin(5*q+3*k) + .056*sin(7*k) + .033*sin(9*q-5*k) + edge
    eye = 1-s(.15,.43,radial)
    ring = 1-s(.096,.235,abs(radial-.78))
    shoulder = 1-s(.12,.29,abs(1.30-radial-.19*k))
    dorsal = 1-s(.12,.32,abs(pi-a)+edge+.05*sin(12*z))
    spine = 1-s(.10,.24,abs(a-2.55-.05*sin(13*z)-.08*sin(4*z))+edge)
    body = max(eye,ring,shoulder,s(.93,1.44,z)*.39,dorsal,spine)
    under = silver.lerp(smoke, .35+.30*s(.55,1.30,z))
    # Let the shoulder stripes flow into the animated upper foreleg.
    socket = (1-s(.84,1.42,a))*exp(-((z-.844)/.216)**2)
    saddle = under.lerp(ink,body).lerp(smoke,.59*socket).lerp(cream,white)
    if z<1.285:
        return saddle

    # A central white spear up to the M, double black eyeliner, and two
    # radiating cheek bars. Each black mark tapers towards the muzzle.
    front = s(.015,.205,-y)
    bridge = .18 + .17*(1-s(-.12,.15,h)) - .18*s(.28,.65,h)
    blaze = (1-s(-.045,.038,u-bridge+edge))*(1-s(.47,.67,h))
    pads = 1-s(.89,1.06,hypot((u-.224)/.376,(h+.224)/.33)+edge)
    chin = 1-s(-.58,-.38,h+.16*u*u+edge)
    white_face = max(chin, pads, blaze)*front
    brow = stroke(v,h,[(.20,.34),(.162,.576),(.225,.785),(.292,.99)],.095)
    wing = stroke(v,h,[(.30,.42),(.324,.62),(.43,.754),(.52,.90)],.087)
    peak = stroke(v,h,[(.01,.948),(.018,.780),(.072,.668),(.146,.56)],.081)
    outer = stroke(v,h,[(.365,.402),(.51,.444),(.669,.515)],.053)
    edge_eye = stroke(v,h,[(.54,.35),(.68,.419),(.857,.38),(1.04,.105)],.077)
    cheek1 = stroke(v,h,[(.506,.086),(.67,.065),(.845,.163),(.98,.177)],.095)
    cheek2 = stroke(v,h,[(.47,-.034),(.67,-.116),(.89,-.067),(1.05,.053)],.099)
    top = max(brow,wing,peak,.57*outer,edge_eye,cheek1,cheek2)
    back = .86*(1-s(.14,.34,abs((a*1.52+h*.28+edge)%1-.5)))
    # Merge the brow into the stripes extending over the crown, then sweep
    # the dark stripes in the direction of the fur instead of converging at the pole.
    crown = 1-s(.052,.198,abs((x*4.44+.08*sin(y*15)+.09*sin(17*x)+edge)%1-.5))
    dark = max(top*front, back*(1-front), .42*s(.48,.97,h))
    dark += (.48+.50*crown-dark)*s(.67,.91,h)
    brow_silver = 1-s(.87,1.58,hypot((u-.394)/.245,(h-.261)/.227))
    base = silver.lerp(smoke,.29+.39*s(.48,.95,h)).lerp(cream,brow_silver*.50)
    color = base.lerp(ink,clamp(dark)).lerp(cream,white_face)
    if front:
        # Distinct uneven brownish spots on either side of the nose.
        left = hypot((x+.102+edge*.18)/.047,(z-1.487)/.031)
        right = hypot((x-.093)/.027,(z-1.501+edge*.15)/.024)
        freckles = max(1-s(.50,1.25,left),.78*(1-s(.44,1.29,right)))
        color = color.lerp(rgb('#645449'),freckles)
        chin_bar = stroke(u,h,[(.015,-.459),(.208,-.468),(.385,-.38),(.538,-.306)],.037)
        color = color.lerp(smoke,chin_bar*.63)
    return saddle.lerp(color,s(1.285,1.406,z))


body = rings('Paopao.Body', spline(sections,5), 128, torso, body_col, coat, pattern)
body['role'] = 'Desktop · continuous rest mesh'
surface = BVHTree.FromPolygons([v.co for v in body.data.vertices],[p.vertices[:] for p in body.data.polygons])


def front(x, z, extra=0):
    point = surface.ray_cast((x,-2,z),(0,1,0),4)[0]
    return x, point.y-extra, z


def pinna(row,a):
    z, w = row
    x = w*sin(a)
    y = -.56*w*cos(a)
    scoop = s(.015,.095,z)*(1-s(.182,.327,z))*s(.18,.96,cos(a))
    return x, y+.059*scoop, z


def inner(p, row, a):
    x,y,z = p
    # Fade the inner down into the dark outer edge over most of the ear
    # height. The slightly scalloped border stops the tip looking dipped.
    tip = s(.153,.395,z+.006*sin(4*a))
    edge = s(.46,.79,cos(a)) * s(.005,.111,z) * (1-.90*tip)
    pink_base = pink.lerp(rgb('#d7cbc8'),s(.035,.33,z))
    outer = rgb(config['earOuterColor']).lerp(rgb(config['earTipColor']),.60*s(.08,.38,z))
    return outer.lerp(pink_base,edge)


for sign, side in [(-1,'L'), (1,'R')]:
    ear = rings('Paopao.Ear.'+side, spline([(-.064,.197),(.025,.191),(.124,.168),
                (.22,.130),(.307,.078),(.363,.034),(.373,.006)],4), 36,
                pinna, body_col, coat, inner)
    ear.location = (sign*.352, .015, 1.815)
    ear.rotation_euler = (-.06, sign*.25, 0)
    ear.scale = (1.11,1.11,1.1544)
    tuft = mat('Paopao | Ear down '+side,'#d7c6ba',.67)
    # Tufts spring in from the outer rim, attached to the local ear cage.
    for i in range(10):
        z = .086 + .020*i + .005*sin(4.5*i+sign)
        w = .186-.198*z-.55*z*z
        tip = -.022+.039*sin(i*2.6+sign)
        start = pinna((z,w),sign*.86)
        span = [start,(sign*.58*w, -w*.49, z+.013),
                (sign*w*(.26+.123*sin(i)), -w*.36, z+.017+.009*sin(2*i)),
                (sign*(tip+.14*w),-w*.33, z+.005+.013*cos(3*i))]
        guide = curve('Ear tuft.'+side+' | '+str(i+1),span,.0019,tuft,body_col,(.96,.81,.62,.06))
        guide.parent = ear
export_mesh.export()



# Almond-shaped glass eyes conform to the sockets. Each layer has its own
# curvature so the dark limbus, sage iris, pupil and highlight stay legible in profile.
for sign, side in [(-1,'L'), (1,'R')]:
    cx, cz = sign*.237, 1.672

    def eye_surface(u, v, lift):
        x = cx + .137*u
        z = cz + .109*v + sign*.013*u
        return front(x, z, .010+.047*max(0.,1-u*u-v*v)+lift)

    def lens(label, rx, ry, lift, material, pinched, color=None):
        def xyz(row, a):
            r = row[0]
            u, v = cos(a)*r, sin(a)*r
            if pinched:
                v *= (1-.24*u*u)
            else:
                u -= sign*.051
            return eye_surface(u*rx, v*ry, lift)
        # From outside to centre. Each surface is a shallow dome, so remove the outer cap.
        vs, fs, colors = [], [], []
        n = 64
        for j in range(13):
            r = max(.001,1-j/12)
            for i in range(n):
                a = 2*pi*i/n
                p = xyz([r],a)
                vs.append(p)
                if color:
                    colors.append(color(r,a))
                if j:
                    k = (j-1)*n+i
                    l = (j-1)*n+(i+1)%n
                    fs.append((k,l,l+n,k+n))
        fs.append(tuple(range(len(vs)-n,len(vs))))
        if label == 'Limbus':
            # Seal the rim against the cheek with a narrow skirt.
            start = len(vs)
            vs.extend((x, y+.024, z) for x,y,z in vs[:n])
            for i in range(n):
                b = (i+1)%n
                fs.append((i,start+i,start+b,b))
        mesh('Eye.'+side+' | '+label,vs,fs,face_col,material,colors,1)

    def sage(r, a):
        c = rgb(config['eyeColorTop']).lerp(rgb(config['eyeColorBottom']),.54-.46*sin(a)*r)
        return c*(1+.105*sin(47*a+2*sin(7*a))*s(.3,.75,r) - .24*s(.73,1,r))

    lens('Limbus',1.077,1.087,0,liner,True)
    lens('Sage iris',1.,.992,.002,iris,True,sage)
    lens('Pupil',.467,.731,.005,pupil,False)
    lashes = [eye_surface(sign*u,v,.005) for u,v in
              [(-1.042,-.193),(-1.01,.19),(-.65,.73),(-.11,1.034),(.6,.81),(1.025,.175),(1.16,.19)]]
    curve('Eye.'+side+' | Outer lid',lashes,.0067,liner,radii=(.16,1,1.1,1.08,1.19,.925,.145))
    sphere('Eye.'+side+' | Window',eye_surface(-.235,.32,.008),(.017,.009,.017),shine)
    sphere('Eye.'+side+' | Glint',eye_surface(.22,-.32,.006),(.005,.004,.005),shine)
    for i,(dx,dz) in enumerate(((.129,1.505),(.174,1.492),(.143,1.472))):
        sphere('Muzzle.'+side+' | '+str(i+1),front(sign*dx,dz,.005),(.007,.006,.007),dots,segments=16)
    for i in range(3):
        x, y, z = front(sign*.202,1.504-i*.033,.008)
        curve('Whisker.'+side+' | '+str(i+1),
              [(x,y,z), (sign*.352,y-.029,z+.014-i*.009),
               (sign*.57,y-.051,z+.02-i*.021), (sign*(.804-i*.036),y-.049,z-.014-.051*i)],
              .0046,thread,radii=(.80,1.,.72,.15))
    pts = [(0.,1.469),(.027,1.45),(.057,1.448),(.091,1.468)]
    curve('Smile.'+side, [front(sign*x,z,.010) for x,z in pts], .0068, smile, radii=(.9,1.,.84,.25))

curve('Muzzle | Philtrum',[front(0,z,.011) for z in (1.51,1.49,1.469)],.0055,smile)
nose_profile = [(1.479,.006,.005),(1.485,.019,.012),(1.505,.045,.02),
                (1.521,.054,.021),(1.528,.04,.016),(1.53,.014,.006)]
def nose_color(p, row, angle):
    x,y,z = p
    # Charcoal stain biased to the right of the pink nose, as in the photos.
    patch = 1-s(.74,1.03,hypot((x-.034)/.034,(z-1.528)/.017))
    nostril = 1-s(.55,1,hypot((abs(x)-.038)/.014,(z-1.511)/.008))
    return rgb(config['noseColor']).lerp(rgb('#3b3033'),max(patch,nostril))


rings('Muzzle | Rose',spline(nose_profile,5),48,
      lambda r,a:front(r[1]*sin(a),r[0],.006+r[2]*cos(a)), face_col, nose, nose_color)


def stocking(p, row, angle):
    x,y,z = p
    wave = .120*sin(angle+z*4.8)+.065*sin(11*z-3*angle)+.09*sin(z*18)+.035*sin(42*z+5*angle)
    glove = (1-s(.180,.240,z+.016*cos(angle)+.020*sin(2*angle)))
    bar = 1-s(.079,.285,abs((z*4.62+wave+.140)%1-.5))
    color = rgb(config['armColor']).lerp(ink,.89*bar)
    # Light at the armpit, darker on the outer edge.
    color = color.lerp(cream,(1-s(.159,.272,abs(x)))*.38)
    # Blend each shoulder with the exact nearest point of the chest.
    if z>.42:
        closest, normal, _, dist = surface.find_nearest(p)
        blend = s(.42,.72,z) * (1-s(.006,.159,dist))
        color = color.lerp(pattern(closest,None,angle),blend)
    return color.lerp(cream,glove)


# Slightly staggered forepaws and seated hocks. Pads sit just inside the sole.
for sign,side in [(-1,'L'),(1,'R')]:
    shift = -.018*sign
    leg = [(.064,.217,.634,.096),(.14,.223,.638,.115),(.295,.249,.621,.13),
           (.503,.289,.563,.144),(.673,.30,.474,.168),(.81,.298,.387,.175),
           (.913,.301,.349,.135),(.994,.296,.328,.04)]
    rings('Foreleg.'+side, spline(leg,5), 36,
          lambda r,a:(sign*r[1]+r[3]*sin(a), -r[2]-r[3]*.95*cos(a)+shift*(1-s(.14,.6,r[0])),r[0]),
          legs_col, coat, stocking)
    for hind in (False,True):
        label = ('Hindpaw.' if hind else 'Forepaw.')+side
        x,y = (sign*.548,-.375) if hind else (sign*.219,-.688+shift)
        w = .177 if hind else .148
        sphere(label, (x,y,.097),(w,.18,.099),ivory,legs_col)
        for i in (-1,0,1):
            tx,ty = x+w*.526*i,y-.112+.021*abs(i)
            sphere(label+' | Toe',(tx,ty,.074),(.48*w,.083,.073),ivory,legs_col,24)
            sphere(label+' | Pad',(tx,ty,.012),(.036,.039,.012),pawpink,legs_col,16)
        sphere(label+' | Pad',(x,y+.011,.008),(.068,.063,.011),pawpink,legs_col,24)

# Sweep a round tapered tube along a relaxed upward hook. Its rings follow arc length.
path = [(.41,.309,.253),(.706,.368,.227),(.98,.365,.238),
        (1.219,.348,.347),(1.38,.316,.538),(1.457,.256,.743),
        (1.433,.171,.897),(1.333,.071,.963),(1.239,-.008,.946)]
points = list(spline(path,10))
dist = [0.]
for a,b in zip(points,points[1:]):
    dist.append(dist[-1]+(b-a).length)
rows = []
for i, p in enumerate(points):
    t = dist[i]/dist[-1]
    tangent = (points[min(len(points)-1,i+1)]-points[max(0,i-1)]).normalized()
    across = Vector((0,1,0)).cross(tangent).normalized()
    up = tangent.cross(across)
    r = .106-.015*t
    rows.append((p,across,up,r,t))
for i in range(1,7):
    alpha = i*pi/12.3
    rows.append((p+tangent*(r*sin(alpha)),across,up,r*cos(alpha),1.))


def tail_color(p, row, a):
    t = row[4]
    f = 5.3*t+.08*sin(10*t)+.042*sin(2*a+17*t)
    band = 1-s(.108,.32,abs(f%1-.5))
    return rgb(config['tailColor']).lerp(rgb(config['tailTipColor']),max(band,s(.88,.957,t)))


rings('Tail | Charcoal rings', rows, 32, lambda r,a:r[0]+r[3]*(r[1]*cos(a)+r[2]*sin(a)),
      legs_col, coat, tail_color)
import collar
collar.build(gear_col)

# Matte seamless studio, hidden in modeling view. All assets are embedded.
ground_mat = mat('Studio | Mist', '#d1caca', .93)
ground = mesh('Studio | Seamless',[(-90,-90,-.004),(90,-90,-.004),(90,90,-.004),(-90,90,-.004)],
              [(0,1,2,3)],studio,ground_mat,subdiv=0)
ground.hide_set(True)
world = bpy.data.worlds.new('Studio | Ambient')
sc.world = world
world.node_tree.nodes.get('Background').inputs[0].default_value = (.78,.82,.93,1.)
world.node_tree.nodes.get('Background').inputs[1].default_value = .46


def point_at(ob, target):
    ob.rotation_euler = (Vector(target)-ob.location).to_track_quat('-Z','Y').to_euler()


def softbox(label, pos, watts, size, color):
    data = bpy.data.lights.new(label,'AREA')
    data.energy, data.shape, data.size, data.color = watts, 'DISK', size, color
    ob = obj(label,data,studio)
    ob.location = pos
    point_at(ob,(0,0,1))
    ob.hide_set(True)


softbox('Key | Linen',(-3.7,-4.5,5.5), 480, 4.1, (1.,.87,.74))
softbox('Fill | Sky',(3.6,-2.5,3.8),245,3.1,(.83,.92,1.))
softbox('Rim | Silk',(1.2,3.5,4.6),535,3.2,(1.,.85,.64))


def camera(label,pos,target,scale):
    cam = obj(label,bpy.data.cameras.new(label),studio)
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = scale
    cam.location = pos
    point_at(cam,target)
    cam.hide_set(True)
    return cam


hero = camera('Camera | Paopao', (1.95,-8.4,2.88),(.335,0,1.076),3.12)
camera('Camera | Front',(0,-8,2.4),(.335,0,1.08),3.12)
camera('Camera | Three-quarter',(-5.4,-7.,3.1),(.26,0,1.1),3.12)
camera('Camera | Back',(4,7,3.1),(.28,0,1.095),3.12)
sc.camera = hero
sc.render.engine = 'CYCLES'
sc.render.resolution_x = 1440
sc.render.resolution_y = 1350
sc.render.resolution_percentage = 100
sc.render.image_settings.file_format = 'PNG'
sc.render.filepath = '//Paopao.png'
sc.render.use_stamp_filename = False
sc.cycles.samples = 64
sc.cycles.use_denoising = True
sc.cycles.max_bounces = 5
sc.view_settings.view_transform = 'AgX'
sc.view_settings.look = 'AgX - Medium High Contrast'
sc.view_settings.exposure = -.20
# Keep the coat pattern visible immediately in the lightweight solid viewport.
for ob in [*body_col.objects, *legs_col.objects, *face_col.objects, *gear_col.objects]:
    if ob.type == 'MESH' and not ob.data.color_attributes.get('Coat'):
        layer = 'Base'
        if ob.active_material == ivory:
            # Work in model units so the down on the toe lobes matches the legs.
            ob.data.transform(Matrix.Diagonal((*ob.scale,1.)))
            ob.scale = (1,1,1)
            layer = 'Coat'
        attr = ob.data.color_attributes.new(name=layer, type='BYTE_COLOR', domain='POINT')
        attr.data.foreach_set('color', list(ob.active_material.diffuse_color) * len(attr.data))
from coat import add_fur
add_fur([*(ob for ob in body_col.objects if ob.type=='MESH'),
         *(ob for ob in legs_col.objects if ob.data.color_attributes.get('Coat'))])
bpy.ops.object.select_all(action='DESELECT')
bpy.context.view_layer.objects.active = body
bpy.context.preferences.filepaths.save_version = 0
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type == 'VIEW_3D':
            space = area.spaces.active
            space.region_3d.view_rotation = hero.rotation_euler.to_quaternion()
            space.region_3d.view_location = (.31,0,1.12)
            space.region_3d.view_distance = 4.45
            space.region_3d.view_perspective = 'ORTHO'
            space.overlay.show_overlays = False
            space.shading.color_type = 'VERTEX'
            space.shading.show_cavity = True
            space.shading.show_object_outline = False

bpy.ops.wm.save_as_mainfile(filepath=str(HERE/'Paopao.blend'), compress=True)
if 'preview' in sys.argv or 'render' in sys.argv:
    preview = 'preview' in sys.argv
    prefs = bpy.context.preferences.addons['cycles'].preferences
    try:
        prefs.compute_device_type = 'OPTIX'
        prefs.refresh_devices()
        for d in prefs.devices:
            d.use = d.type == 'OPTIX'
        if any(d.use for d in prefs.devices):
            sc.cycles.device = 'GPU'
    except TypeError:
        pass
    if preview:
        sc.render.resolution_percentage = 55
        sc.cycles.samples = 8
        sc.render.filepath = str(HERE.parents[1] / '.tools/paopao/model/studio.png')
    bpy.ops.render.render(write_still=True)
