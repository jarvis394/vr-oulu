"""Run in a fresh Blender scene from the Unity project root.
Build one glTF mesh per moving assembly. Dimensions in metres, +Y into panel.
"""
import bpy
import bmesh
from math import sin, cos, pi, radians
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from pathlib import Path
import random

bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
rng = random.Random(42)
steel, alloy, white = '65717b', 'abb3b4', 'deded4'
seal, ink, blue = '202830', '10161e', '294964'
red, amber, brass = 'a03622', 'd7972d', 'ae7a42'
parts = {}


def part(name, x=0, y=0, d=0):
    global verts, faces, colors
    verts, faces, colors = [], [], []
    parts[name] = (verts, faces, colors, (x,d,y))


def add(points, polys, color):
    base = len(verts)
    verts.extend(points)
    faces.extend(tuple(i+base for i in f) for f in polys)
    colors.extend([color]*len(points))


def primitive(bm, color, pos, rotation):
    bm.verts.index_update()
    add([rotation @ v.co + Vector(pos) for v in bm.verts],
        [[v.index for v in f.verts] for f in bm.faces], color)
    bm.free()


def box(x,y,d,w,h,t,color,b=.003,a=0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm,size=1)
    bmesh.ops.scale(bm,vec=(w,t,h),verts=list(bm.verts))
    if b:
        bmesh.ops.bevel(bm,geom=list(bm.edges),offset=min(b,min(w,t,h)*.35),segments=1,affect='EDGES')
    primitive(bm,color,(x,d,y),Matrix.Rotation(-a,3,'Y'))


def rod(p,q,r,color,n=12):
    start,end = [Vector((x,d,y)) for x,y,d in (p,q)]
    bm = bmesh.new()
    bmesh.ops.create_cone(bm,cap_ends=True,segments=n,radius1=r,radius2=r,depth=(end-start).length)
    primitive(bm,color,(start+end)/2,(end-start).to_track_quat('Z','Y').to_matrix())


def disc(x,y,d,r,t,color,n=24):
    rod((x,y,d-t/2),(x,y,d+t/2),r,color,n)


def ring(x,y,d,r,t,color,n=40):
    points,polys=[],[]
    for i in range(n):
        a=i*2*pi/n
        for j in range(8):
            b=j*pi/4
            radius=r+t*cos(b)
            points.append((x+radius*cos(a),d-t*sin(b),y+radius*sin(a)))
            k=i*8+j
            l=i*8+(j+1)%8
            polys.append((k,(k+8)%(8*n),(l+8)%(8*n),l))
    add(points,polys,color)


def label(x,y,d,text,size,color=white):
    font=bpy.data.curves.new('Stencil','FONT')
    font.body=text
    font.size=size
    font.align_x='CENTER'
    font.align_y='CENTER'
    font.resolution_u=2
    obj=bpy.data.objects.new('Legend',font)
    bpy.context.collection.objects.link(obj)
    mesh=obj.to_mesh()
    add([(x+v.co.x,d,y+v.co.y) for v in mesh.vertices],
        [tuple(f.vertices) for f in mesh.polygons],color)
    obj.to_mesh_clear()
    bpy.data.objects.remove(obj,do_unlink=True)


def bolt(x,y,d,r=.016):
    disc(x,y,d,r*1.35,.006,seal,12)
    disc(x,y,d-.008,r,.013,alloy,6)
    disc(x,y,d-.015,r*.49,.002,ink,6)


def case(w,h):
    box(0,0,.052,w,h,.19,steel,.025)
    box(0,0,-.045,w-.02,h-.02,.022,ink,.01)
    box(0,0,-.065,w-.031,h-.031,.025,alloy,.009)
    for s in (-1,1):
        for j in range(5):
            bolt(s*(w/2-.05),j*(h-.11)/4-h/2+.055,-.079)
        for j in range(6):
            box(s*w/2,0,j*.025,.026,h-.15,.012,steel)
        for y in (-.26,.26):
            rod((s*(w/2+.05),y,-.12),(s*(w/2-.025),y,.02),.023,steel)
        rod((s*(w/2+.05),-.26,-.12),(s*(w/2+.05),.26,-.12),.021,amber)


def cradle(hull=False, coolant=False):
    for s in (-1,1):
        x=.56*s
        if hull:
            for y in (-.39,.39):
                box(x,y,.23,.16,.17,.22,steel,.016)
                box(x,y,.34,.21,.23,.065,alloy,.01)
            rod((x,-.39,.24),(x,-1.41,-.38),.034,steel)
            rod((x,-.48,.06),(x,-1.41,-.38),.025,alloy)
            rod((x,-1.41,-.38),(x,-1.17,-.44),.025,steel)
        else:
            # S0 slopes away beneath the front pair of shoes.
            for d in (-.16,.16):
                floor = (-1.04 if d<0 else -.82) if coolant else -.80
                box(x,(-.42+floor)/2,d,.102,-.42-floor,.102,steel,.01)
                begin=len(verts)
                box(x,floor,d,.24,.07,.21,alloy,.009)
                if coolant:
                    for i in range(begin,len(verts)):
                        u,v,z=verts[i]
                        verts[i]=(u,v,z+.67*(v-d))
                for side in (-1,1):
                    rod((x+side*.084,floor,d),(x+side*.084,floor+.045,d),.021,seal,6)
            box(x,-.447,0,.151,.078,.46,steel)
            rod((x,-.46,-.14),(x,-.51,-1.41),.034,steel)
            rod((x,-.74,-.16),(x,-.51,-1.41),.025,alloy)
            rod((x,-.51,-1.41),(x,-.45,-1.17),.025,steel)


part('Harmony')
cradle(hull=True)
case(1.46,1.08)
box(0,0,-.085,1.21,.86,.025,seal)
for s in (-1,1):
    box(0,s*.457,-.09,1.18,.042,.022,steel)
    for j in range(8):
        bolt((j-3.5)*.15,s*.457,-.105,.01)
    # Captive guide pins keep the unsecured blanket attached while it lifts.
    for y in (-.20,.20):
        disc(s*.477,y,-.154,.017,.155,steel)
        disc(s*.477,y,-.232,.026,.008,alloy)
for x,y in ((0,.42),(.54,-.28),(-.54,-.28)):
    disc(x,y,-.143,.107,.118,steel)
    disc(x,y,-.207,.094,.018,seal)
    disc(x,y,-.226,.064,.034,alloy,6)
    disc(x,y,-.244,.034,.004,ink,6)
part('ClampLamp')
ring(0,0,0,.079,.011,amber,24)

part('Blanket',0,0,-.115)
box(0,0,0,1.06,.69,.031,brass,.012)
# Embossed, quilted multi-layer insulation, with folded binding and webbing.
for i in range(8):
    for j in range(5):
        points=[]
        for v in range(7):
            for u in range(7):
                puff=sin(u*pi/6)*sin(v*pi/6)
                points.append(((i+u/6-4)*.125,-.016-puff*.019-rng.uniform(0,.005),(j+v/6-2.5)*.126))
        add(points,[(k,k+1,k+8,k+7) for k in range(42) if k%7<6],rng.choice(['be8848','c28d4c','ce9850']))
for s in (-1,1):
    box(s*.515,0,-.022,.03,.68,.018,white)
    box(0,s*.332,-.022,1.01,.028,.018,white)
    box(s*.29,0,-.04,.046,.68,.017,alloy)
    for y in (-.20,.20):
        ring(s*.477,y,-.035,.029,.007,seal,16)
    rod((s*.19,0,-.025),(s*.19,0,-.124),.025,steel)
rod((-.19,0,-.12),(.19,0,-.12),.027,amber)
box(0,.18,-.045,.43,.094,.01,seal)
label(0,.18,-.052,'N2   /   MLI   04',.057)

part('Receiver')
cradle()
case(1.38,.96)
box(0,0,-.082,1.21,.85,.02,blue)
box(0,.15,-.104,1.075,.535,.044,ink,.012)
for s in (-1,1):
    for y in (-.08,.38):
        bolt(.516*s,y,-.126,.009)
    x=s*.36
    disc(x,-.25,-.11,.139,.04,seal)
    for i in range(-3,4):
        a=radians(i*35)
        box(x-.154*sin(a),-.25+.154*cos(a),-.108,.009,.027,.01,white,.001,a)
    label(s*.15,-.23,-.098,'FREQ' if s<0 else 'AMP',.036)
    rod((s*.48,-.41,.11),(s*.48,-.41,.72),.048,steel)
    rod((s*.48,-.41,.72),(0,-.41,.72),.048,steel)
    rod((s*.48,-.35,.70),(0,.35,.70),.033,alloy)
label(0,-.355,-.098,'Z1   /   KU BAND',.041)
rod((0,-.44,.70),(0,.93,.70),.085,steel,20)
for h in (.25,.32,.76,.83):
    rod((0,h,.70),(0,h+.033,.70),.113,alloy,24)
disc(0,.93,.70,.124,.18,seal)
part('Tuner')
disc(0,0,0,.105,.106,steel,32)
for i in range(24):
    a=i*pi/12
    box(.105*cos(a),.105*sin(a),0,.014,.017,.089,alloy,.003,a)
disc(0,0,-.056,.098,.014,alloy,32)
disc(0,0,-.065,.082,.009,seal,32)
box(0,.054,-.073,.017,.085,.01,white)
bolt(0,0,-.071,.019)
part('IndexLight')
disc(0,0,0,.022,.009,amber,16)

part('Reflector',0,.93,.70)
# Spun reflector with a rolled edge, rear radial stiffeners and tripod feed.
def bowl(r,a):
    return r*cos(a),r*sin(a),-.51*r*r
for side in (0,1):
    points=[(0,.018*side,0)]
    polys=[]
    for j in range(9):
        for i in range(48):
            x,y,d=bowl(.059*(j+1),i*pi/24)
            points.append((x,d+side*.018,y))
            k=1+48*j+i
            l=1+48*j+(i+1)%48
            f=(0,k,l) if not j else (k-48,k,l,l-48)
            polys.append(f[::-1] if side else f)
    add(points,polys,alloy if side else white)
ring(0,0,-.134,.531,.017,steel,48)
for j in range(12):
    a=j*pi/6
    x,y,d=bowl(.53,a)
    rod((0,0,.13),(x,y,d+.016),.012,steel,8)
    if j%4==1:
        rod((x,y,d),(0,0,-.48),.012,steel)
disc(0,0,-.487,.052,.13,brass)
disc(0,0,-.43,.071,.016,seal)
disc(0,0,-.56,.045,.02,steel)

# Dish centre sits ahead of the bearing throughout its yaw and pitch travel.
for i,(x,d,y) in enumerate(verts):
    verts[i]=(x,d-.19,y)
disc(0,0,-.116,.065,.132,alloy)

part('Manifold')
cradle(coolant=True)
case(1.48,.93)
box(.34,0,-.09,.61,.77,.038,steel)
for y in (-.29,.29):
    rod((-.182,y,-.152),(.62,y,-.152),.042,alloy,20)
    for x in (-.13,.14,.53):
        rod((x-.04,y,-.152),(x+.04,y,-.152),.06,seal,8)
        rod((x-.019,y,-.152),(x+.019,y,-.152),.063,brass,12)
for x in (-.177,.42):
    rod((x,-.29,-.15),(x,.48,-.15),.049,steel,20)
    for y in (-.2,.19,.39,.455):
        rod((x,y,-.15),(x,y+.035,-.15),.071,alloy,8)
rod((-.78,.38,-.1),(-.17,.38,-.1),.039,steel)
for x in (-.75,-.26):
    rod((x,.38,-.1),(x+.055,.38,-.1),.057,brass,8)
disc(.42,0,-.188,.141,.174,seal)
disc(.42,0,-.277,.121,.023,alloy)
for i in range(8):
    bolt(.42+.093*cos(i*pi/4),.093*sin(i*pi/4),-.291,.012)
disc(-.46,.14,-.146,.185,.134,seal,40)
ring(-.46,.14,-.215,.164,.015,alloy)
disc(-.46,.14,-.215,.154,.009,white,40)
for i in range(31):
    a=radians(65-i*130/30)
    box(-.46-.129*sin(a),.14+.129*cos(a),-.222,.006,.034 if i%5==0 else .019,.003,red if i>19 else ink,0,a)
label(-.46,.082,-.222,'LINE   P',.036,ink)
box(-.46,-.226,-.11,.37,.229,.064,seal)
label(-.46,-.15,-.146,'NH3   /   BLEED',.04)
for x in (-.582,-.338):
    rod((x,-.255,-.14),(x,-.255,-.29),.032,steel)
box(.029,.006,-.119,.174,.26,.064,seal)
label(.029,-.063,-.155,'S0   B',.033)
part('PressureLamp',.029,.04,-.16)
disc(0,0,0,.042,.018,red)
part('Bleed',-.46,-.255,-.289)
rod((-.16,0,0),(.16,0,0),.038,amber,20)
for x in (-.15,.15):
    rod((x-.012,0,0),(x+.012,0,0),.044,seal)
part('Needle',-.46,.14,-.233)
box(0,.044,0,.009,.159,.009,red)
disc(0,0,-.009,.022,.015,ink)
part('Wheel',.42,0,-.351)
ring(0,0,0,.238,.027,red,48)
for i in range(6):
    a=i*pi/3
    rod((0,0,.026),(.24*cos(a),.24*sin(a),0),.018,steel)
    disc(.239*cos(a),.239*sin(a),0,.029,.059,red,12)
disc(0,0,.018,.069,.11,steel,8)
bolt(0,0,-.04,.04)
box(0,.239,-.031,.035,.042,.009,white)

# One material and one draw per moving part. Bake short-range cavity shading
# into vertex colours so the mobile renderer doesn't need screen-space AO.
mat=bpy.data.materials.new('Hardware')
mat.use_nodes=True
nodes=mat.node_tree.nodes
attr=nodes.new('ShaderNodeVertexColor')
attr.layer_name='Color'
mat.node_tree.links.new(attr.outputs[0],nodes.get('Principled BSDF').inputs['Base Color'])
for name,(points,polys,palette,offset) in parts.items():
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(points,[],polys)
    mesh.update()
    mesh.materials.append(mat)
    layer=mesh.color_attributes.new(name='Color',type='FLOAT_COLOR',domain='POINT')
    tree=BVHTree.FromPolygons(points,polys)
    for v,c in zip(mesh.vertices,palette):
        normal=v.normal
        start=v.co+normal*.002
        occ=0
        for j in range(10):
            direction=Vector([rng.uniform(-1,1) for _ in range(3)]).normalized()
            if direction.dot(normal)<0:
                direction.negate()
            distance=tree.ray_cast(start,direction,.105)[3]
            if distance is not None:
                occ+=1-distance/.105
        layer.data[v.index].color_srgb=tuple(int(c[i:i+2],16)/255*(1-.055*occ) for i in (0,2,4))+(1,)
    mesh.color_attributes.active_color=layer
    uv=mesh.uv_layers.new()
    for f in mesh.polygons:
        axes=sorted(range(3),key=lambda i:abs(f.normal[i]))[:2]
        for k in f.loop_indices:
            p=mesh.vertices[mesh.loops[k].vertex_index].co
            uv.data[k].uv=(p[axes[0]]*1.7,p[axes[1]]*1.7)
    # glTFast mirrors X on import. Bake a half-turn for Unity's -Z front.
    mesh.transform(Matrix.Rotation(pi,4,'Z'))
    obj=bpy.data.objects.new(name,mesh)
    bpy.context.collection.objects.link(obj)
    obj.location=(-offset[0],-offset[1],offset[2])

out=Path.cwd()/'Assets/Spacewalk/Models/ServiceHardware.glb'
bpy.ops.export_scene.gltf(filepath=str(out),export_format='GLB',export_materials='NONE',
                          export_vertex_color='ACTIVE',export_animations=False,export_cameras=False)
print(out, out.stat().st_size)
