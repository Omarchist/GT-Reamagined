"""Builds one car in the current Blender scene: geometry, UVs, texture, materials, export."""
import math
import os

import bpy  # noqa: F401  (must come before bmesh when run as a module)
import bmesh
import numpy as np
from mathutils import Matrix

from . import blend as B
from . import parts, shape as SH
from .paint import Painter, dilate, rasterize

PART_BODY, PART_WHEEL = 0, 1


def _set_int_attr(obj, name, value):
    me = obj.data
    attr = me.attributes.get(name) or me.attributes.new(name, "INT", "FACE")
    attr.data.foreach_set("value", [value] * len(me.polygons))


def build_geometry(spec):
    """Creates Body + wheel prototype objects (car frame: +Y forward). Returns dict."""
    cs = SH.CarShape(spec)
    md = cs.build_body()
    md.append(cs.build_cabin())
    md.append(parts.build_mirrors(cs))
    md.append(parts.build_wing(cs))
    md.append(parts.build_exhausts(cs))
    md.append(parts.build_scoop(cs))
    md.append(parts.build_roof_rails(cs))
    md.append(parts.build_splitter(cs))
    body = B.mesh_object("Body", md)
    # triangulate the bumper n-gons nicely
    bm = bmesh.new()
    bm.from_mesh(body.data)
    ngons = [f for f in bm.faces if len(f.verts) > 4]
    if ngons:
        bmesh.ops.triangulate(bm, faces=ngons, quad_method="BEAUTY", ngon_method="BEAUTY")
    bm.to_mesh(body.data)
    bm.free()
    _set_int_attr(body, "part", PART_BODY)

    wheels = {}
    for axle, idx in (("F", 0), ("R", 1)):
        wmd = parts.build_wheel(spec["wheel_r"], spec["tyre_w"][idx], spec["rim_frac"], segments=16)
        w = B.mesh_object("WheelMesh_" + axle, wmd)
        _set_int_attr(w, "part", PART_WHEEL)
        wheels[axle] = w
    return dict(shape=cs, body=body, wheels=wheels)


def unwrap(objs, wheel_objs, wheel_scale=1.8, margin=0.004):
    """Smart-projects all objects into one shared UV atlas."""
    view_layer = bpy.context.view_layer
    for o in view_layer.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    view_layer.objects.active = objs[0]
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(58), island_margin=0.0, area_weight=0.0,
                             correct_aspect=True, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    # give the wheels more texels than their real size would
    for o in wheel_objs:
        uv = o.data.uv_layers.active.data
        co = np.zeros(len(uv) * 2)
        uv.foreach_get("uv", co)
        co *= wheel_scale
        uv.foreach_set("uv", co)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(udim_source="CLOSEST_UDIM", rotate=True, rotate_method="CARDINAL", scale=True,
                            margin_method="FRACTION", margin=margin, shape_method="CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")


def bake_texture(spec, cs, objs, size):
    """Paints the shared atlas from every object's triangles."""
    painter = Painter(spec, cs)
    all_t = []
    tri_uv, tri_p, tri_n, tri_k, tri_part, tri_ts = [], [], [], [], [], []
    for o in objs:
        me = o.data
        me.calc_loop_triangles()
        kinds = np.array(B.kinds_of(o))
        part_attr = me.attributes.get("part")
        nt = len(me.loop_triangles)
        loops = np.zeros(nt * 3, dtype=int)
        me.loop_triangles.foreach_get("loops", loops)
        verts = np.zeros(nt * 3, dtype=int)
        me.loop_triangles.foreach_get("vertices", verts)
        polys = np.zeros(nt, dtype=int)
        me.loop_triangles.foreach_get("polygon_index", polys)
        co = np.zeros(len(me.vertices) * 3)
        me.vertices.foreach_get("co", co)
        co = co.reshape(-1, 3)
        uv = np.zeros(len(me.loops) * 2)
        me.uv_layers.active.data.foreach_get("uv", uv)
        uv = uv.reshape(-1, 2)
        pn = np.zeros(len(me.polygons) * 3)
        me.polygons.foreach_get("normal", pn)
        pn = pn.reshape(-1, 3)
        part = PART_WHEEL if (part_attr and part_attr.data[0].value == PART_WHEEL) else PART_BODY
        P = co[verts].reshape(nt, 3, 3)
        UV = uv[loops].reshape(nt, 3, 2)
        tri_uv.append(UV)
        tri_p.append(P)
        tri_n.append(pn[polys])
        tri_k.append(kinds[polys])
        tri_part.append(np.full(nt, part))
        a3 = 0.5 * np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1)
        e1 = (UV[:, 1] - UV[:, 0]) * size
        e2 = (UV[:, 2] - UV[:, 0]) * size
        auv = 0.5 * np.abs(e1[:, 0] * e2[:, 1] - e1[:, 1] * e2[:, 0])
        tri_ts.append(np.sqrt(a3 / np.maximum(auv, 1e-9)))
    UV = np.concatenate(tri_uv)
    Pt = np.concatenate(tri_p)
    Nt = np.concatenate(tri_n)
    Kt = np.concatenate(tri_k)
    Partt = np.concatenate(tri_part)
    TS = np.concatenate(tri_ts)
    t_idx, rows, cols, bary = rasterize(UV, size)
    P = np.einsum("ij,ijk->ik", bary, Pt[t_idx])
    img = np.zeros((size, size, 3))
    filled = np.zeros((size, size), dtype=bool)
    col = painter.paint(P, Nt[t_idx], Kt[t_idx], Partt[t_idx], TS[t_idx])
    img[rows, cols] = col
    filled[rows, cols] = True
    glow = np.zeros((size, size, 3))
    glow[rows, cols] = painter.glow
    glow, _ = dilate(glow, filled.copy(), iterations=4)
    img, filled = dilate(img, filled, iterations=4)
    img[~filled] = (0.06, 0.06, 0.06)
    if spec.get("quantize", True):
        img = np.round(img * 31.0) / 31.0
    return img, glow


def shrink_max(img, factor):
    """Downsamples by taking the brightest texel of each block, so small lamps survive."""
    size = img.shape[0] // factor
    return img[:size * factor, :size * factor].reshape(size, factor, size, factor, -1).max(axis=(1, 3))


def save_png(img, path, name):
    size = img.shape[0]
    rgba = np.ones((size, size, 4), dtype=np.float32)
    rgba[..., :3] = img
    im = bpy.data.images.get(name) or bpy.data.images.new(name, size, size, alpha=False)
    if im.size[0] != size:
        im.scale(size, size)
    im.colorspace_settings.name = "sRGB"
    im.pixels.foreach_set(rgba.ravel())
    os.makedirs(os.path.dirname(path), exist_ok=True)
    im.filepath_raw = path
    im.file_format = "PNG"
    im.save()
    return im


def make_material(name, image):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.interpolation = "Closest"
    bsdf.inputs["Roughness"].default_value = 0.45
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.35
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    out.location = (300, 0)
    tex.location = (-400, 0)
    return mat


def assemble(spec, geo, mat):
    """Final hierarchy, facing -Y in Blender (= +Z in Unity), all transforms unrotated:

        Car_<id>         empty at the ground, midway between the axles
          Body           body, glass, mirrors, wing...
          Wheel_FL ...   one object per wheel, origin at the wheel centre

    Wheel meshes already face outwards (the right-side copies are turned 180 degrees in
    the mesh data), so every wheel spins about its local X axis and steers about local Y.
    Only one level of children: the FBX exporter's "apply transform" breaks deeper ones.
    """
    cs = geo["shape"]
    rot = Matrix.Rotation(math.pi, 4, "Z")
    body = geo["body"]
    body.data.transform(rot)
    body.data.update()
    root = bpy.data.objects.new("Car_" + spec["id"], None)
    root.empty_display_type = "PLAIN_AXES"
    bpy.context.scene.collection.objects.link(root)
    body.parent = root
    body.data.materials.clear()
    body.data.materials.append(mat)
    B.set_smooth_by_angle(body, spec["smooth_angle"])
    for w in geo["wheels"].values():
        w.data.materials.clear()
        w.data.materials.append(mat)
        B.set_smooth_by_angle(w, 40.0)
    for wd in cs.wheels:
        name = wd["name"]
        x, y, z = wd["pos"]
        src = geo["wheels"][name[0]].data
        me = src.copy()
        me.name = "Wheel_%s_%s" % (name, spec["id"])
        # The wheel mesh faces +X. In the final frame the car's right side is -X.
        if name.endswith("R"):
            me.transform(rot)
            me.update()
        wheel = bpy.data.objects.new("Wheel_" + name, me)
        bpy.context.scene.collection.objects.link(wheel)
        wheel.parent = root
        wheel.location = (-x, -y, z)    # rotated 180 degrees about Z
    for w in geo["wheels"].values():
        bpy.data.objects.remove(w, do_unlink=True)
    bpy.context.view_layer.update()
    return root


def export_fbx(root, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.context.view_layer.update()
    for o in bpy.context.view_layer.objects:
        if o is not None:
            o.select_set(False)
    stack = [root]
    while stack:
        o = stack.pop()
        o.select_set(True)
        stack.extend(o.children)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"EMPTY", "MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
        axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, mesh_smooth_type="FACE",
        use_triangles=True, use_tspace=False, use_custom_props=False, add_leaf_bones=False,
        bake_anim=False, path_mode="STRIP", embed_textures=False, use_metadata=True)


def stats(root):
    tris = 0
    for o in [root] + list(root.children_recursive):
        if o.type == "MESH":
            o.data.calc_loop_triangles()
            tris += len(o.data.loop_triangles)
    return tris


def build_car(spec, out_dir, blend_dir=None, tex_size=None):
    """Builds, textures and exports one car. Returns info dict."""
    B.clear_scene()
    size = tex_size or spec["tex_size"]
    geo = build_geometry(spec)
    objs = [geo["body"]] + list(geo["wheels"].values())
    unwrap(objs, list(geo["wheels"].values()))
    img, glow = bake_texture(spec, geo["shape"], objs, size)
    car_id = spec["id"]
    tex_path = os.path.join(out_dir, car_id + "_Paint.png")
    image = save_png(img, tex_path, car_id + "_Paint")
    # Lamp mask for Unity (R = headlamps, G = tail lamps), a quarter of the paint's size.
    glow_path = os.path.join(out_dir, car_id + "_Glow.png")
    save_png(np.clip(shrink_max(glow, 4), 0.0, 1.0), glow_path, car_id + "_Glow")
    mat = make_material(car_id + "_Paint", image)
    root = assemble(spec, geo, mat)
    fbx_path = os.path.join(out_dir, car_id + ".fbx")
    export_fbx(root, fbx_path)
    info = dict(id=car_id, fbx=fbx_path, texture=tex_path, glow=glow_path, tris=stats(root))
    if blend_dir:
        os.makedirs(blend_dir, exist_ok=True)
        blend_path = os.path.join(blend_dir, car_id + ".blend")
        image.filepath = tex_path
        bpy.context.preferences.filepaths.save_version = 0  # no .blend1 backups next to the files
        bpy.ops.wm.save_as_mainfile(filepath=blend_path, compress=True, relative_remap=True)
        info["blend"] = blend_path
    return info
