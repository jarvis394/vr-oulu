"""Export from a copy of the open Blender scene. The file on disk stays editable."""
import bpy
import numpy as np
import os
import struct
from math import sqrt

scene = bpy.context.scene
parts = [obj for obj in scene.objects if obj.get('cupola_surface')]
surfaces = {}
for obj in parts:
    for mat in obj.data.materials:
        inputs = mat.node_tree.nodes.get('Principled BSDF').inputs
        surfaces[mat] = tuple(inputs[name].default_value
                              for name in ('Metallic','Roughness','Emission Strength'))
lamp = bpy.data.materials['Warm diffuser']
emit = next(n for n in bpy.data.materials['Earthshine'].node_tree.nodes if n.type == 'EMISSION')
base = os.path.abspath('Assets/Spacewalk')

# Bake the two illumination sources separately so orbital night attenuates only Earth.
bpy.ops.object.select_all(action='DESELECT')
for ob in parts:
    ob.select_set(True)
bpy.context.view_layer.objects.active = parts[0]
bpy.ops.object.join()
obj = bpy.context.active_object
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
mesh = obj.data
for m in surfaces:
    m.node_tree.nodes.get('Principled BSDF').inputs['Metallic'].default_value = 0
scene.render.bake.target = 'VERTEX_COLORS'
scene.cycles.samples = int(os.getenv("CUPOLA_SAMPLES","128"))
lights = list(bpy.data.lights)
for name in ['Cabin','Earth']:
    day = name=='Earth'
    emit.inputs[1].default_value = 3 if day else 0
    lamp.node_tree.nodes.get('Principled BSDF').inputs['Emission Strength'].default_value = 0 if day else 12
    if day:
        for light in lights:
            light.energy = 0
    attr = mesh.color_attributes.new(name=name,type='FLOAT_COLOR',domain='CORNER')
    mesh.color_attributes.active_color = attr
    bpy.ops.object.bake(type='DIFFUSE',pass_filter={'DIRECT','INDIRECT'},target='VERTEX_COLORS')
    print(name,len(attr.data),sum(v.color[0] for v in attr.data)/len(attr.data),flush=True)

# Store irradiance with square-root encoding for shadow precision. Unity's importer
# expands these offline records into a single static mesh, no runtime parsing.
def pack(color):
    return [round(255*min(1,sqrt(max(0,c)/4))) for c in color[:3]]

mesh.calc_loop_triangles()
indices = []
unique = {}
uvs = mesh.uv_layers[0].data
warm,cool = [mesh.color_attributes[n].data for n in ('Cabin','Earth')]
# Adjacent corners of a smooth surface share an irradiance sample. Keep hard edges split.
keys = [(loop.vertex_index, tuple(mesh.corner_normals[loop.index].vector))
        for loop in mesh.loops]
samples = {}
for k,key in enumerate(keys):
    value = np.array([*warm[k].color[:3],*cool[k].color[:3],1.0])
    if key in samples:
        samples[key] += value
    else:
        samples[key] = value
for key,v in samples.items():
    samples[key] = pack(v[:3]/v[6])+pack(v[3:6]/v[6])
for tri in mesh.loop_triangles:
    mat = mesh.materials[tri.material_index]
    metal,rough,power = surfaces[mat]
    albedo = mat.node_tree.nodes.get('Principled BSDF').inputs['Base Color'].default_value[:3]
    for k in reversed(tri.loops):
        p = mesh.vertices[mesh.loops[k].vertex_index].co
        n = mesh.corner_normals[k].vector
        record = struct.pack('<3f3h2H12B',p.x,p.y,-p.z,
            *(round(v*32767) for v in (n.x,n.y,-n.z)),
            *(round(v*65535) for v in uvs[k].uv),
            *[round(c**(1/2.2)*255) for c in albedo],
            round(255*metal),round(255*rough),int(power),
            *samples[keys[k]])
        indices.append(unique.setdefault(record,len(unique)))
print(len(unique),"vertices",len(indices)//3,"triangles")
target = base+'/Models/ObservationDome.cupola'
with open(target+'.tmp','wb') as f:
    f.write(struct.pack('<II',len(unique),len(indices)))
    f.writelines(unique)
    f.write(struct.pack('<%dI'%len(indices),*indices))
os.replace(target+'.tmp',target)
