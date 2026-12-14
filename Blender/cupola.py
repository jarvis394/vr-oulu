"""Run from project root with blender -b --factory-startup -P Blender/cupola.py."""
import bpy
import os
from math import sin, cos, pi, sqrt, atan2, hypot, tau, tan
from mathutils import Vector as V, Matrix

scene = bpy.context.scene
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
scene.render.engine = 'CYCLES'
scene.cycles.samples = 32
scene.cycles.max_bounces = 4
scene.cycles.diffuse_bounces = 3
scene.cycles.use_denoising = True
scene.world = bpy.data.worlds.new("Orbital night")
scene.world.color = (.001, .002, .004)
base = os.path.abspath("Assets/Spacewalk")
surfaces = []

def material(name, rgb, metal, rough, power=0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    p = m.node_tree.nodes.get('Principled BSDF')
    color = tuple((c/255)**2.2 for c in bytes.fromhex(rgb)) + (1,)
    m.diffuse_color = color
    p.inputs['Base Color'].default_value = color
    p.inputs['Roughness'].default_value = rough
    p.inputs['Metallic'].default_value = metal
    if power:
        p.inputs['Emission Color'].default_value = color
        p.inputs['Emission Strength'].default_value = power
    surfaces.append(m)
    return m

shell = material("Anthracite tool plate", "30343c", .43, .48)
black = material("Anodized bezel", "1b1f26", .55, .34)
rubber = material("EPDM", "131419", .0, .68)
alloy = material("Machined aluminium", "c4c6c7", .81, .29)
nickel = material("Socket head", "d8d3c9", .88, .22)
steel = material("Brushed steel", "73767a", .76, .35)
seal = material("Vermilion silicone", "c54a24", .08, .45)
blue = material("Cobalt IVA grip", "097dc6", .58, .26)
hose = material("PTFE braid", "85cbea", .14, .45)
linen = material("Nomex duck", "be946d", 0, .87)
web = material("Binding tape", "795840", 0, .74)
decal = material("Window markings", "ffffff", 0, .56)
white = material("ID tape", "e7e4dc", 0, .52)
gold = material("Kapton tabs", "f59112", .32, .3)
lamp = material("Warm diffuser", "ffca91", 0, .41, 12)

# Each station uses an orthonormal frame. Local +Z points into the cabin.
def frame(x=0, y=0, z=0, a=0, tilt=0):
    return Matrix.Translation((x,y,z)) @ Matrix.Rotation(a,4,'Z') @ Matrix.Rotation(tilt,4,'X')

verts, faces, mats, smooth, labels = [], [], [], [], {}
atlas = bpy.data.images.load(base+'/Textures/T_CupolaPlates.png')
tree = decal.node_tree
image = tree.nodes.new("ShaderNodeTexImage")
image.image = atlas
tree.links.new(image.outputs[0],tree.nodes.get('Principled BSDF').inputs['Base Color'])

def finish(name):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    for m in surfaces:
        mesh.materials.append(m)
    for p,m,s in zip(mesh.polygons,mats,smooth):
        p.material_index = surfaces.index(m)
        p.use_smooth = s
    uv = mesh.uv_layers.new(name='Plates',do_init=False)
    for f,row in labels.items():
        for i,(u,v) in zip(mesh.polygons[f].loop_indices, [(0,0),(1,0),(1,1),(0,1)]):
            uv.data[i].uv = (.01+.98*u, 1-(row+.96-.92*v)/16)
    mesh.update()
    assert not mesh.validate(), name
    obj["cupola_surface"] = True
    for group in (verts,faces,mats,smooth,labels):
        group.clear()

def face(indices, mat, soft=False):
    faces.append(indices)
    mats.append(mat)
    smooth.append(soft)

def ring(t, points):
    start = len(verts)
    verts.extend(t @ V(p) for p in points)
    return list(range(start,len(verts)))

def bridge(a,b,m,soft=False):
    for i in range(len(a)):
        face([a[i-1],a[i],b[i],b[i-1]],m,soft)

def circle(r,z,n):
    return [(r*cos(i*tau/n),r*sin(i*tau/n),z) for i in range(n)]

def lathe(t,profile,n=16,cap=True):
    prev = None
    for r,z,m in profile:
        loop = ring(t,circle(r,z,n))
        if prev:
            bridge(prev,loop,m,True)
        elif cap:
            face(loop[::-1],m)
        prev = loop
    if cap:
        face(prev,m)

def bolt(t,r=.017):
    # Seated washer, chamfer, dark hex recess.
    lathe(t,[(r*1.27,0,steel),(r*1.22,.003,steel),(r,.004,alloy),
             (.84*r,.011,nickel),(.47*r,.012,nickel),(.38*r,.007,rubber)],6,False)
    face(list(range(len(verts)-6,len(verts))),rubber)

def rect(w,h,r,z,n=3):
    return [(sx*(w/2-r)+r*cos(a),sy*(h/2-r)+r*sin(a),z)
            for k,(sx,sy) in enumerate([(1,1),(-1,1),(-1,-1),(1,-1)])
            for j in range(n+1) for a in [(k+j/n)*pi/2]]

def box(t,w,h,d,m,r=.006):
    r = min(r,w*.45,h*.45)
    e = min(r*.48,d*.34)
    a = ring(t,rect(w,h,r,-d/2,2))
    b = ring(t,rect(w,h,r,d/2-e,2))
    c = ring(t,rect(w-2*e,h-2*e,r-e,d/2,2))
    face(a[::-1],m)
    bridge(a,b,m,True)
    bridge(b,c,m)
    face(c,m)

def tag(t,row,w=.137,h=.031):
    labels[len(faces)] = row
    face(ring(t,[(-w/2,-h/2,0),(w/2,-h/2,0),(w/2,h/2,0),(-w/2,h/2,0)]),decal)

def tube(t,path,r,m,n=10):
    pts = list(map(V,path))
    axis = V((0,0,1))
    for j,p in enumerate(pts):
        tangent = (pts[min(j+1,len(pts)-1)]-pts[max(0,j-1)]).normalized()
        if abs(axis.dot(tangent))>.99:
            axis = V((1,0,0))
        side = tangent.cross(axis).normalized()
        axis = side.cross(tangent)
        loop = ring(t,[p+r*(axis*cos(i*tau/n)+side*sin(i*tau/n)) for i in range(n)])
        if j:
            bridge(last,loop,m,True)
        last = loop

R, B, F = 1.53, 2.15, 2.73
ap = sqrt(3)/2
dy, dz = (B-R)*ap, F-1.5
length = hypot(dy,dz)
front = frame(z=-F)
def bay(i):
    return frame(a=i*pi/3)

# Flat front plate transitions to the stepped circular seal.
N = 144
outer = ring(front,[(x*R*ap/cos((i*tau/N)%(pi/3)-pi/6),
                     y*R*ap/cos((i*tau/N)%(pi/3)-pi/6),z)
                    for i,(x,y,z) in enumerate(circle(1,0,N))])
# Hexagon corners at 0,60,... degrees.
for radius,z,m in [(1.275,0,shell),(1.238,0,shell),(1.227,.012,black),
                   (1.209,.018,steel),(1.202,.021,black),(1.094,.021,black),
                   (1.085,.024,steel),(1.065,.024,alloy),(1.055,.014,nickel),
                   (1.055,-.023,steel),(1.047,-.033,alloy),(1.037,-.033,seal),
                   (1.037,-.063,seal),(1.021,-.078,black),(1.021,-.111,rubber),
                   (1.009,-.12,steel),(.995,-.12,seal),(.987,-.136,seal),
                   (.987,-.171,alloy),(.979,-.18,nickel),(.979,-.213,rubber)]:
    inner = ring(front,circle(radius,z,N))
    bridge(outer,inner,m,True)
    outer = inner
for j in range(72):
    t = front @ frame(a=j*tau/72)
    bolt(t @ frame(0,1.15,.021),.021)
    if j%12==0:
        tag(t @ frame(0,1.253,.003),6)
        box(t @ frame(0,1.044,.027),.038,.114,.012,gold)
    if j%12 in (4,8):
        box(t @ frame(0,1.15,.032),.063,.102,.024,alloy)
        bolt(t @ frame(0,1.15,.044))
# Three manual shutter drives with a bowed pipe, flexible tail and ferrules.
for a in (-pi/6,pi/6,5*pi/6):
    t = front @ frame(a=a)
    path = [(-.29+.58*u,1.252+.061*sin(u*pi),.048+.073*sin(pi*u))
            for u in [j/24 for j in range(25)]]
    for x in (-.29,.29):
        lathe(t @ frame(x,1.252,.001),[(.045,0,steel),(.045,.018,steel),
              (.034,.022,nickel),(.034,.056,alloy),(.025,.061,steel)],12)
    tube(t,path,.016,hose,10)
    tube(t,path[:15],.024,steel,12)
    for k,m,r in [(1,nickel,.03),(3,black,.029),(11,nickel,.03),(13,black,.028),
                  (15,white,.019),(21,black,.02)]:
        tube(t,path[k:k+2],r,m,12)
    for x in (-.128,.128):
        bolt(t @ frame(x,1.268,.001),.012)
finish("W7 • Crown and pressure stack")

# Rounded trapezoids in the true sloping plane of each window.
def pane(inset,z):
    return [(x*(R+(B-R)*y/length-2*inset),y,z)
            for u,v,_ in rect(1,length-2*inset,.082,z,5)
            for x,y in [(u,v+length/2)]]

for i in range(6):
    t = bay(i) @ frame(0,R*ap,-F,tilt=atan2(dz,dy))
    outside = ring(t,[(x*(R+(B-R)*y/length),y,0)
                      for x,v,_ in rect(1,length,0,0,5) for y in [v+length/2]])
    # Fan the outer corners into the rounded opening.
    for j,(gap,z,m) in enumerate([
        (.071,0,shell),(.079,.012,black),(.087,.016,steel),(.092,.016,black),
        (.166,.016,black),(.171,.014,rubber),(.177,.018,steel),(.195,.018,alloy),
        (.205,.009,nickel),(.205,-.033,steel),(.212,-.041,alloy),(.224,-.041,seal),
        (.224,-.059,seal),(.228,-.064,black),(.228,-.101,rubber),(.235,-.11,alloy),
        (.241,-.11,nickel),(.241,-.154,steel),(.248,-.161,white),(.248,-.19,rubber)]):
        inside = ring(t,pane(gap,z))
        if j==0:
            for k in range(24):
                if k%6==0:
                    face([outside[k-1],outside[k],inside[k],inside[k-1]],m)
                else:
                    face([outside[k],inside[k],inside[k-1]],m)
        else:
            bridge(outside,inside,m,True)
        outside = inside
    for side in (-1,1):
        for j in range(9):
            y = .199+j*(length-.398)/8
            x = R/2+(B-R)/2*y/length-.128
            bolt(t @ frame(side*x,y,.016))
        for j in range(13 if side==1 else 9):
            y = length-.126 if side==1 else .126
            x = (R/2+(B-R)/2*y/length-.195)*(2*j/(12 if side==1 else 8)-1)
            if abs(x)>.09:
                bolt(t @ frame(x,y,.016))
        box(t @ frame(0,y,.024),.045,.136,.013,gold)
        tag(t @ frame(.255,y+side*.074,.004),7,.194,.028)
    for side in (-1,1):
        for j in range(4):
            y = .28+.258*j
            x = R/2+(B-R)/2*y/length-.06
            tag(t @ frame(side*x,y,.003,pi/2),10+j,.041,.026)
        for k in range(3):
            y = .39+.25*k
            x = R/2+(B-R)/2*y/length-.102
            lathe(t @ frame(side*x,y,.016),[(.014,0,steel),(.013,.029,shell),(.01,.033,steel)],8)
    tag(t @ frame(0,.05,.003),i)
    tag(t @ frame(-.33,length-.05,.003),8,.208,.034)
    # Coupling between the hexagonal sill and the existing round module.
    a,b = [],[]
    for k in range(17):
        angle = (k-8)*pi/48
        a.append((B*ap*tan(angle),B*ap,-1.5))
        b.append((2.15*sin(angle),2.15*cos(angle),-1.5))
    ia = ring(bay(i),a)
    # The hex touches the circular hull at both ends of each facet.
    ib = [ia[0], *ring(bay(i),b[1:-1]), ia[-1]]
    for k in range(16):
        face(list(dict.fromkeys([ia[k],ia[k+1],ib[k+1],ib[k]])),shell)
    finish("W%d • Recessed viewport"%(i+1))

for i in range(6):
    t = bay(i) @ frame(a=-pi/6) @ frame(0,R,-F,tilt=atan2(dz,B-R))
    # Blue handles run along the bisector of each pair of adjacent panels.
    l = hypot(B-R,dz)
    box(t @ frame(0,l*.5,.038),.156,l-.04,.063,shell,.036)
    box(t @ frame(0,.692,.077),.127,.817,.021,black,.023)
    for y in (.39,.99):
        c = t @ frame(0,y,.085)
        box(c @ frame(z=.021),.116,.138,.049,alloy,.02)
        lathe(c,[(.05,.043,steel),(.05,.06,steel),(.039,.071,nickel),(.033,.144,alloy)])
        for x in (-.039,.039):
            bolt(c @ frame(x,.044,.048),.011)
    handle = t @ frame(0,.33,.222,tilt=-pi/2)
    lathe(handle,[(.028,0,steel),(.041,.01,nickel),(.041,.081,alloy),
                  (.037,.086,steel),(.037,.095,rubber),(.04,.1,blue),(.04,.62,blue),
                  (.037,.625,steel),(.037,.634,rubber),(.041,.64,alloy),(.041,.71,alloy),
                  (.028,.72,nickel)],24)
    if i%2:
        lathe(handle,[(.041,.247,white),(.041,.327,white)])
    tag(t @ frame(0,1.173,.071),9,.12,.038)
    for y in (.14,1.093,1.25):
        bolt(t @ frame(0,y,.07))
    for j in range(2):
        # Individually sleeved service lines with compression fittings and tape.
        path = [(.052-.102*j+.075*sin(u*pi*1.6),l-.08+.068*j+.26*u,
                 .082+.13*sin(pi*u)+.027*j) for u in [k/18 for k in range(19)]]
        tube(t,path,.019 if j==0 else .014,alloy if j==0 else hose)
        for k,m in [(0,steel),(2,black),(6,white),(13,black),(16,alloy)]:
            tube(t,path[k:k+3],.026 if not j else .019,m)
    # Recessed strip with aluminium end caps on each facet.
    sill = bay(i) @ frame(0,B*ap-.087,-1.49,tilt=.54)
    box(sill,1.79,.124,.088,black,.025)
    box(sill @ frame(z=.047),1.46,.06,.021,steel)
    box(sill @ frame(z=.059),1.39,.033,.014,lamp)
    for side in (-1,1):
        box(sill @ frame(side*.748,0,.052),.063,.09,.04,alloy)
        bolt(sill @ frame(side*.748,0,.073))
        for k in range(4):
            bolt(sill @ frame(side*(.21+k*.14),.046,.044),.009)
    finish("Strut %d • Grip, service loop and sill light"%(i+1))

# Two soft, tucked fabric bolsters. Superellipse cross sections gather at the seams.
def signed(x,exponent):
    return abs(x)**exponent * (1 if x>=0 else -1)

for j in range(2):
    t = front @ frame(a=pi+.57+j*.468) @ frame(0,1.207,.117)
    def pad(u,v):
        x = .273*signed(sin(u),.52)
        f = abs(cos(u))**.45
        fold = .008*cos(41*x+2*sin(3*v))+.004*sin(76*x+v)
        return (x,(.148*f+fold)*signed(cos(v),.61)-.39*x*x,
                (.101*f+fold*.75)*signed(sin(v),.64)+.015*cos(x*12))
    for k in range(33):
        u = 3.10*(k/32-.5)
        loop = ring(t,[pad(u,a*tau/24) for a in range(24)])
        if k:
            bridge(prev,loop,linen,True)
        else:
            face(loop[::-1],web)
        prev = loop
    face(prev,web)
    for side in (-1,1):
        path = [pad(3.1*(a/48-.5),.26 if side>0 else pi-.26) for a in range(49)]
        tube(t,path,.006,web,6)
        for k in range(0,48,2):
            tube(t,[(x,y,z+.006) for x,y,z in path[k:k+2]],.0016,white,4)
        box(t @ frame(side*.276,-.024,-.009,.12*side),.093,.218,.048,web,.023)
        bolt(t @ frame(side*.303,-.02,.016),.012)
    for x in (-.178,.178):
        strap = [pad(.46*(1 if x>0 else -1),k*pi/16) for k in range(17)]
        a = ring(t,[(x-.016,y,z+.007) for _,y,z in strap])
        b = ring(t,[(x+.016,y,z+.007) for _,y,z in strap])
        for k in range(16):
            face([a[k],a[k+1],b[k+1],b[k]],web)
    finish("Nomex • Pad %d"%(j+1))

# Diffuse transport from the Earth disc and a warm practical rig.
# The lobby's relative Earth centre is (0,-316,+450) in Unity.
bpy.ops.mesh.primitive_uv_sphere_add(segments=96,ring_count=48,radius=500,
                                      location=(0,-316,-450))
earth = bpy.context.object
earth.name = "Earth • lighting proxy"
em = bpy.data.materials.new("Earthshine")
em.use_nodes = True
nodes = em.node_tree.nodes
nodes.clear()
emit = nodes.new("ShaderNodeEmission")
emit.inputs[0].default_value = (.39,.675,1,1)
emit.inputs[1].default_value = 3.0
em.node_tree.links.new(emit.outputs[0],nodes.new("ShaderNodeOutputMaterial").inputs[0])
earth.data.materials.append(em)

def area(name,pos,target,width,height,color,energy):
    ld = bpy.data.lights.new(name,'AREA')
    ld.shape,ld.size,ld.size_y = 'RECTANGLE',width,height
    ld.energy,ld.color = energy,color
    ob = bpy.data.objects.new(name,ld)
    scene.collection.objects.link(ob)
    ob.location = pos
    ob.rotation_euler = (V(target)-V(pos)).to_track_quat('-Z','Y').to_euler()
    return ob

area("Cabin softbox",(-.65,1.25,.25),(0,0,-2.6),2,.46,(1,.63,.36),94)
area("Deck bounce",(.65,-1.1,.12),(0,0,-2.1),2,1.2,(.64,.8,1),44)
# Light-coloured cabin surrogate behind the viewer for secondary rays.
bpy.ops.mesh.primitive_cylinder_add(vertices=48,radius=2.15,depth=4.1,location=(0,0,.55))
cabin = bpy.context.object
cabin.name = "Cabin • indirect reflector"
cabin.data.materials.append(white)
import bmesh
bm = bmesh.new()
bm.from_mesh(cabin.data)
bm.faces.remove(min(bm.faces,key=lambda f:f.calc_center_median().z))
bm.to_mesh(cabin.data)
bm.free()
bpy.ops.object.camera_add(location=(0,0,.45))
scene.camera = bpy.context.object
scene.camera.data.lens = 14
scene.camera.data.clip_end = 2000
scene.render.resolution_x,scene.render.resolution_y = 1500,1300
scene.render.resolution_percentage = 100
scene.render.filepath = '//Cupola.png'
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type == 'VIEW_3D':
            view = area.spaces.active
            view.region_3d.view_perspective = 'CAMERA'
            view.overlay.show_overlays = False
            view.shading.color_type = 'MATERIAL'
            view.clip_end = 2000
scene.render.image_settings.file_format = 'PNG'
bpy.context.preferences.filepaths.save_version = 0
atlas.filepath = "//../Assets/Spacewalk/Textures/T_CupolaPlates.png"
bpy.ops.wm.save_as_mainfile(relative_remap=False,filepath=os.path.abspath('Blender/Cupola.blend'),compress=True)
