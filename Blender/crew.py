"""blender -b --factory-startup -P Blender/crew.py. Dimensions in millimetres, Y up."""
import bpy
from math import pi, sin, cos, atan2, asin
from mathutils import Vector
from pathlib import Path
out=Path('Assets/Spacewalk/Models/Crew')
out.mkdir(exist_ok=True)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
def finish(i,bevel=0):
    ob=bpy.context.object
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    if bevel:
        mod=ob.modifiers.new('Edges','BEVEL')
        mod.width=bevel
        mod.segments=2 if bevel>2 else 1
        mod.harden_normals=True
        bpy.ops.object.modifier_apply(modifier=mod.name)
    ob['tile']=i
    return ob
def box(pos,size,i,b=1,a=0):
    bpy.ops.mesh.primitive_cube_add(size=1,location=pos)
    bpy.context.object.dimensions=size
    o=finish(i,b)
    o.rotation_euler.z=a
    return o
def cyl(pos,r,d,i,axis='z',n=24,b=.6):
    bpy.ops.mesh.primitive_cylinder_add(vertices=n,radius=r,depth=d,location=pos)
    o=finish(i,b)
    if axis=='x':o.rotation_euler.y=pi/2
    if axis=='y':o.rotation_euler.x=pi/2
    return o
def ball(pos,size,i,n=20):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=n,ring_count=n//2,location=pos)
    bpy.context.object.dimensions=size
    ob=finish(i)
    for p in ob.data.polygons:p.use_smooth=True
def line(points,r,i):
    curve=bpy.data.curves.new('Tube','CURVE')
    curve.dimensions='3D'
    curve.bevel_depth=r
    curve.bevel_resolution=2
    curve.resolution_u=4
    curve.use_fill_caps=True
    sp=curve.splines.new('BEZIER')
    sp.bezier_points.add(len(points)-1)
    for k,p in enumerate(sp.bezier_points):
        p.co=points[k]
        p.handle_left_type=p.handle_right_type='AUTO'
    ob=bpy.data.objects.new('Tube',curve)
    bpy.context.collection.objects.link(ob)
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active=ob
    ob.select_set(True)
    bpy.ops.object.convert(target='MESH')
    finish(i)
def export(name):
    bpy.context.view_layer.update()
    idx=1
    with open(out/(name+'.obj'),'w') as f:
        print('o',name,file=f)
        for o in bpy.context.scene.objects:
            i=o['tile']
            mesh=o.data
            mesh.calc_loop_triangles()
            size=[max(.001,max(abs(v.co[k]) for v in mesh.vertices)*2) for k in range(3)]
            mat=o.matrix_world
            # Unity mirrors OBJ's X coordinate. Weld corners with matching UV and normal.
            ids={}
            for face in mesh.loop_triangles:
                idsFace=[]
                for l in face.loops:
                    v=mesh.vertices[mesh.loops[l].vertex_index]
                    p=mat@v.co/1000
                    normal=mat.to_3x3()@mesh.corner_normals[l].vector
                    u,vv=[v.co[k]/size[k]+.5 for k in range(2)]
                    if i==8:
                        u=atan2(v.co.x,-v.co.z)/(2*pi)+.5
                        vv=.5+asin(v.co.normalized().y)/pi
                        if abs(v.co.x)<.001 and u>.9 and sum(mesh.vertices[j].co.x for j in face.vertices)<0:u-=1
                        if abs(v.co.x)<.001 and u<.1 and sum(mesh.vertices[j].co.x for j in face.vertices)>0:u+=1
                    uv=((i%4+.02+.96*u)/4,(3-i//4+.02+.96*vv)/4)
                    key=(tuple(p),tuple(normal),uv)
                    if key not in ids:
                        ids[key]=idx
                        idx+=1
                        print('v %.6f %.6f %.6f'%(-p.x,p.y,p.z),file=f)
                        print('vn %.5f %.5f %.5f'%(-normal.x,normal.y,normal.z),file=f)
                        print('vt %.6f %.6f'%uv,file=f)
                    idsFace.append('/'.join([str(ids[key])]*3))
                print('f',*idsFace[::-1],file=f)
    print(name,idx)
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
ball((0,0,0),(166,162,166),8,48)
line([(-13,78,0),(-8,100,0),(8,100,0),(13,78,0)],3,4)
box((0,80,0),(32,8,11),5,2)
for x in [-22,22]:
    ball((x,4,-79),(13,16,6),0)
    ball((x-2,7,-82),(4,5,2),3)
line([(-11,-9,-82),(0,-14,-82),(11,-9,-82)],1.8,0)
export('Globe')
box((0,-15,0),(125,163,9),9,4)
ob=box((0,-15,0),(112,144,36),9,17)
for v in ob.data.vertices:
    x,y,z=v.co
    v.co.z*=1-.32*(y/72)**2+.05*sin(.24*x+.15*y)
for y in [-92,62]:
    for j in [-2,1,4]:box((0,y+j,0),(123,1.3,10),2,.5)
box((0,-15,-19),(77,86,2),11,.8)
for y,r,d,i in [(61,14,12,1),(70,13,9,5),(77,7,6,3)]:cyl((18,y,0),r,d,i,'y')
line([(18,78,0),(18,100,0),(9,109,-3),(-38,121,-8)],4,3)
for j in range(5):cyl((18,84+j*3,0),4.8,1.6,6,'y',16,.2)
export('Juice')
box((0,0,0),(226,29,17),2,7)
box((-6,0,0),(161,34,22),4,8)
for x in [-68,-58,-48,42,52,62]:box((x,0,0),(4,35,23),0,1.8)
box((-4,0,-11.5),(55,23,1.5),13,.5)
for y in [-1,1]:
    box((118,22*y,0),(53,18,19),2,5,.25*y)
cyl((98,0,0),22,20,1)
cyl((98,0,-11),13,4,2,n=6)
bpy.ops.mesh.primitive_torus_add(major_radius=21,minor_radius=8,major_segments=32,minor_segments=10,location=(-126,0,0))
finish(2)
export('Spanner')
box((0,0,0),(252,177,20),0,9)
box((0,0,9),(225,151,7),1,3)
box((0,0,13),(65,42,2),14,.6)
box((0,0,-10),(224,151,3),10,1)
for x in [-113,113]:
    for y in [-76,76]:
        box((x,y,0),(32,32,25),6,7)
        cyl((x,y,-13),4,2,2,n=6)
for x in [-45,-14,17]:box((x,88,0),(24,5,7),2,2)
cyl((119,0,-11),3,2,15)
export('Tablet')
box((0,0,26),(156,99,66),0,14)
box((-61,-1,6),(44,104,75),7,17)
box((4,51,29),(58,33,58),1,9)
box((4,53,-1),(46,16,3),14,1)
box((0,0,60),(100,70,3),10,1)
for x in [-56,54]:cyl((x,53,25),16,12,1,'y')
cyl((-59,53,-8),9,7,5,'y')
for z,r,d,i in [(-8,45,11,2),(-26,42,29,0),(-44,42,6,5),(-65,45,35,0),(-86,46,8,1),(-91,37,4,12)]:
    cyl((5,0,z),r,d,i)
for j in range(36):
    a=j*pi/18
    box((5+45*cos(a),45*sin(a),-65),(3,4,27),1,0,a)
export('Camera')
for side in [-1,1]:
    for x,r,d,i in [(71,41,20,7),(88,43,20,0),(99,32,6,2),(103,26,6,6)]:
        cyl((x*side,-22,0),r,d,i,'x')
    box((side*89,36,0),(15,52,24),1,5)
    box((side*90,41,0),(18,14,27),5,3)
line([(-90,54,0),(-74,89,0),(0,111,0),(74,89,0),(90,54,0)],9,0)
line([(-65,84,0),(0,98,0),(65,84,0)],12,7)
line([(-96,-29,0),(-99,-54,-52),(-64,-60,-96),(-24,-62,-106)],3,2)
ball((-22,-62,-106),(42,23,23),0)
export('Headset')
