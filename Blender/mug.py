"""Build the University of Oulu white ceramic mug and export Assets/Spacewalk/Models/Crew/Mug.obj.

Run from the Unity project root:
    blender -b --factory-startup --python-exit-code 1 -P Blender/mug.py

Optional preview render (saves front + 3/4 views to a directory):
    blender -b --factory-startup --python-exit-code 1 -P Blender/mug.py -- --preview /path/to/dir

Dimensions in millimetres, Y up, front logo on -Z, handle on +X.
Matches Blender/crew.py export convention (Unity mirrors OBJ X and reverses winding).
"""
import sys
from math import pi, sin, cos, atan2, copysign
from pathlib import Path
import bpy
import bmesh
from mathutils import Vector

OUT_OBJ = Path("Assets/Spacewalk/Models/Crew/Mug.obj")
TEX_PATH = Path("Assets/Spacewalk/Textures/T_OuluMug.png")

MUG_SCALE = 1.28
R_OUT = 47.0
R_IN = 42.5
WALL_Y_MIN = -51.0
WALL_Y_MAX = 51.0
RADIAL_SEGS = 64

UV_OUTER = (0.18, 0.12)
UV_INNER = (0.52, 0.12)
UV_FOOT = (0.84, 0.12)


def clear_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()


def build_mug_body():
    """Create a watertight lathe ceramic mug body around the Y axis (in mm)."""
    # Profile points: (radius_mm, y_mm, uv_region)
    profile = [
        (0.0, -54.2, "outer"),
        (35.5, -54.2, "outer"),
        (37.4, -56.0, "foot"),
        (41.8, -56.0, "foot"),
        (43.9, -55.4, "outer"),
        (45.6, -54.1, "outer"),
        (46.6, -52.6, "outer"),
    ]

    # Straight outer printable cylindrical wall (y = -51 .. +51)
    wall_steps = 8
    for s in range(wall_steps + 1):
        y = WALL_Y_MIN + (WALL_Y_MAX - WALL_Y_MIN) * (s / wall_steps)
        profile.append((R_OUT, y, "wall"))

    # Upper lip transition + smooth semicircular rim (radius 2.25 mm centered at r=44.75, y=53.75)
    rim_r_center = 0.5 * (R_OUT + R_IN)
    rim_rad = 0.5 * (R_OUT - R_IN)
    rim_y_center = 53.75
    rim_steps = 10
    for s in range(rim_steps + 1):
        ang = pi * (s / rim_steps)
        r = rim_r_center + rim_rad * cos(ang)
        y = rim_y_center + rim_rad * sin(ang)
        kind = "outer" if s <= 6 else "inner"
        profile.append((r, y, kind))

    # Inner vertical wall down to inner bottom cove
    for y in (34.0, 12.0, -14.0, -41.5):
        profile.append((R_IN, y, "inner"))

    # Smooth inner bottom cove fillet (radius 6.5 mm centered at r=36.0, y=-41.5)
    cove_r, cove_y, cove_rad = 36.0, -41.5, 6.5
    for s in range(1, 5):
        ang = (pi * 0.5) * (s / 4.0)
        r = cove_r + cove_rad * cos(ang)
        y = cove_y - cove_rad * sin(ang)
        profile.append((r, y, "inner"))

    profile.append((18.0, -48.0, "inner"))
    profile.append((0.0, -48.0, "inner"))

    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    rings = []
    for r, y, kind in profile:
        if r <= 1e-6:
            v = bm.verts.new((0.0, y, 0.0))
            rings.append(([v], kind))
        else:
            ring = []
            for k in range(RADIAL_SEGS):
                u = k / RADIAL_SEGS
                phi = 2.0 * pi * u
                x = -r * sin(phi)
                z = r * cos(phi)
                ring.append(bm.verts.new((x, y, z)))
            rings.append((ring, kind))

    def loop_uv(y_val, u_val, kind):
        if kind == "wall":
            t = max(0.0, min(1.0, (y_val - WALL_Y_MIN) / (WALL_Y_MAX - WALL_Y_MIN)))
            return (u_val, 0.25 + 0.75 * t)
        if kind == "inner":
            return UV_INNER
        if kind == "foot":
            return UV_FOOT
        return UV_OUTER

    for j in range(len(rings) - 1):
        r0, k0 = rings[j]
        r1, k1 = rings[j + 1]
        y0 = profile[j][1]
        y1 = profile[j + 1][1]
        face_kind = "wall" if (k0 == "wall" and k1 == "wall") else (
            "foot" if (k0 == "foot" and k1 == "foot") else (
                "inner" if (k0 == "inner" or k1 == "inner") else "outer"
            )
        )

        if len(r0) == 1 and len(r1) > 1:
            c = r0[0]
            for k in range(RADIAL_SEGS):
                kn = (k + 1) % RADIAL_SEGS
                f = bm.faces.new((c, r1[k], r1[kn]))
                f.smooth = True
                for lp in f.loops:
                    lp[uv_layer].uv = loop_uv(lp.vert.co.y, 0.0, face_kind)
        elif len(r0) > 1 and len(r1) == 1:
            c = r1[0]
            for k in range(RADIAL_SEGS):
                kn = (k + 1) % RADIAL_SEGS
                f = bm.faces.new((r0[k], c, r0[kn]))
                f.smooth = True
                for lp in f.loops:
                    lp[uv_layer].uv = loop_uv(lp.vert.co.y, 0.0, face_kind)
        else:
            for k in range(RADIAL_SEGS):
                kn = (k + 1) % RADIAL_SEGS
                u0 = k / RADIAL_SEGS
                u1 = (k + 1) / RADIAL_SEGS
                f = bm.faces.new((r0[k], r1[k], r1[kn], r0[kn]))
                f.smooth = True
                uvs = [
                    loop_uv(y0, u0, face_kind),
                    loop_uv(y1, u0, face_kind),
                    loop_uv(y1, u1, face_kind),
                    loop_uv(y0, u1, face_kind),
                ]
                for lp, uv in zip(f.loops, uvs):
                    lp[uv_layer].uv = uv

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("MugBody")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new("MugBody", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def bezier_point(p0, p1, p2, p3, t):
    u = 1.0 - t
    return (u**3) * p0 + 3.0 * (u**2) * t * p1 + 3.0 * u * (t**2) * p2 + (t**3) * p3


def bezier_tangent(p0, p1, p2, p3, t):
    u = 1.0 - t
    return (
        3.0 * (u**2) * (p1 - p0)
        + 6.0 * u * t * (p2 - p1)
        + 3.0 * (t**2) * (p3 - p2)
    ).normalized()


def build_mug_handle():
    """Create a smooth ergonomic ceramic handle on +X (right side when viewing -Z logo)."""
    p0 = Vector((44.6, 33.0, 0.0))
    p1 = Vector((92.0, 44.0, 0.0))
    p2 = Vector((91.0, -42.0, 0.0))
    p3 = Vector((44.6, -33.0, 0.0))

    path_steps = 32
    ring_segs = 18

    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    rings = []
    for i in range(path_steps + 1):
        t = i / path_steps
        center = bezier_point(p0, p1, p2, p3, t)
        tang = bezier_tangent(p0, p1, p2, p3, t)
        # Curve lies in XY plane, so binormal is +Z and in-plane normal is tang x Z
        binorm = Vector((0.0, 0.0, 1.0))
        norm = tang.cross(binorm).normalized()

        # Subtle flare where the handle joins the mug wall
        end_dist = min(t, 1.0 - t)
        flare = 1.0 + 0.18 * max(0.0, 1.0 - end_dist / 0.14) ** 2
        rad_n = 4.9 * flare   # thickness in XY plane (~9.8 mm)
        rad_b = 7.8 * flare   # width along Z (~15.6 mm)

        ring = []
        for s in range(ring_segs):
            a = 2.0 * pi * (s / ring_segs)
            ca, sa = cos(a), sin(a)
            # Soft superellipse (n=2.4) for comfortable ceramic strap handle profile
            cn = copysign(abs(ca) ** 0.85, ca)
            sn = copysign(abs(sa) ** 0.85, sa)
            pt = center + norm * (rad_n * cn) + binorm * (rad_b * sn)
            ring.append(bm.verts.new(pt))
        rings.append(ring)

    for i in range(path_steps):
        r0 = rings[i]
        r1 = rings[i + 1]
        for s in range(ring_segs):
            sn = (s + 1) % ring_segs
            f = bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
            f.smooth = True
            for lp in f.loops:
                lp[uv_layer].uv = UV_OUTER

    # Cap embedded ends cleanly
    for cap_ring, rev in ((rings[0], True), (rings[-1], False)):
        verts = list(reversed(cap_ring)) if rev else list(cap_ring)
        f = bm.faces.new(verts)
        f.smooth = False
        for lp in f.loops:
            lp[uv_layer].uv = UV_OUTER

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("MugHandle")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new("MugHandle", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def export_unity_obj(objects, out_path):
    """Export combined mesh to OBJ matching Blender/crew.py Unity coordinate convention."""
    bpy.context.view_layer.update()
    out_path.parent.mkdir(parents=True, exist_ok=True)
    idx = 1
    tri_count = 0
    with open(out_path, "w") as f:
        print("o Mug", file=f)
        for o in objects:
            mesh = o.data
            mesh.calc_loop_triangles()
            uv_data = mesh.uv_layers.active.data
            mat = o.matrix_world
            nmat = mat.to_3x3()
            ids = {}
            for face in mesh.loop_triangles:
                ids_face = []
                for l_idx in face.loops:
                    v = mesh.vertices[mesh.loops[l_idx].vertex_index]
                    p = (mat @ v.co) * (MUG_SCALE / 1000.0)
                    normal = (nmat @ mesh.corner_normals[l_idx].vector).normalized()
                    uv = tuple(uv_data[l_idx].uv)
                    key = (
                        round(p.x, 6), round(p.y, 6), round(p.z, 6),
                        round(normal.x, 5), round(normal.y, 5), round(normal.z, 5),
                        round(uv[0], 6), round(uv[1], 6),
                    )
                    if key not in ids:
                        ids[key] = idx
                        idx += 1
                        # Unity mirrors OBJ X and reverses face winding
                        print("v %.6f %.6f %.6f" % (-p.x, p.y, p.z), file=f)
                        print("vn %.5f %.5f %.5f" % (-normal.x, normal.y, normal.z), file=f)
                        print("vt %.6f %.6f" % uv, file=f)
                    ids_face.append("/".join([str(ids[key])] * 3))
                print("f", *ids_face[::-1], file=f)
                tri_count += 1
    print(f"Exported {out_path}: {idx - 1} vertices, {tri_count} triangles")


def render_previews(objects, preview_dir):
    """Render front (-Z looking toward +Z) and 3/4 views to verify logo & geometry."""
    preview_dir = Path(preview_dir)
    preview_dir.mkdir(parents=True, exist_ok=True)

    # Create glazed ceramic material using T_OuluMug.png
    mat = bpy.data.materials.new("OuluMugPreview")
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    bsdf.inputs["Roughness"].default_value = 0.18
    tex_node = nt.nodes.new("ShaderNodeTexImage")
    tex_node.image = bpy.data.images.load(str(TEX_PATH.resolve()))
    nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])

    # Mirror X in Blender preview to match Unity's left-handed view (OBJ importer mirrors X).
    for o in objects:
        o.data.materials.append(mat)
        o.scale.x = -1.0

    # Dark studio background so white mug stands out clearly
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 32
    scene.render.resolution_x = 640
    scene.render.resolution_y = 640
    scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.04, 0.06, 0.10, 1.0)
    scene.world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.8

    # Soft studio lights (note: geometry is in mm, Y-up!)
    for name, loc, energy, color in [
        ("Key", (-180, 160, -240), 120000, (1.0, 0.98, 0.96)),
        ("Fill", (220, 40, -180), 45000, (0.72, 0.86, 1.0)),
        ("Rim", (60, 200, 220), 60000, (0.9, 0.95, 1.0)),
    ]:
        ldata = bpy.data.lights.new(name, type="AREA")
        ldata.energy = energy
        ldata.size = 180.0
        ldata.color = color
        lobj = bpy.data.objects.new(name, ldata)
        lobj.location = loc
        direction = Vector((0, 0, 0)) - Vector(loc)
        lobj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        bpy.context.collection.objects.link(lobj)

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = 55.0
    cam_obj = bpy.data.objects.new("Cam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    views = [
        ("mug_front.png", Vector((-12, 18, -280)), Vector((-12, 0, 0))),
        ("mug_threequarter.png", Vector((160, 130, -230)), Vector((-10, 0, 0))),
    ]
    for fname, loc, target in views:
        cam_obj.location = loc
        direction = target - loc
        # Up axis is +Y (matching Y-up mesh!)
        cam_obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(preview_dir / fname)
        bpy.ops.render.render(write_still=True)
        print("Rendered preview:", scene.render.filepath)


def main():
    clear_scene()
    body = build_mug_body()
    handle = build_mug_handle()
    export_unity_obj([body, handle], OUT_OBJ)

    if "--preview" in sys.argv:
        idx = sys.argv.index("--preview")
        if idx + 1 < len(sys.argv):
            render_previews([body, handle], sys.argv[idx + 1])


if __name__ == "__main__":
    main()
