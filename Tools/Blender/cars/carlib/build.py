"""Builds one car in the current Blender scene: geometry, UVs, texture, materials, export."""
import math
import os

import json

import bpy  # noqa: F401  (must come before bmesh when run as a module)
import bmesh
import numpy as np
from mathutils import Matrix

from . import blend as B
from . import interior as IN
from . import parts, shape as SH
from .interior_paint import InteriorPainter
from .paint import Painter, dilate, rasterize

PART_BODY, PART_WHEEL = 0, 1
INTERIOR_TEX = 1024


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
    _triangulate_ngons(body)
    _set_int_attr(body, "part", PART_BODY)

    wheels = {}
    for axle, idx in (("F", 0), ("R", 1)):
        wmd = parts.build_wheel(spec["wheel_r"], spec["tyre_w"][idx], spec["rim_frac"], segments=16)
        w = B.mesh_object("WheelMesh_" + axle, wmd)
        _set_int_attr(w, "part", PART_WHEEL)
        wheels[axle] = w

    # Cockpit (needs the greenhouse rows from build_cabin).
    ck = IN.Cockpit(spec, cs)
    interior = B.mesh_object("Interior", ck.build_interior())
    _triangulate_ngons(interior)
    _set_int_attr(interior, "part", IN.PART_INTERIOR)
    gauges = B.mesh_object("Gauges", ck.build_gauges())
    _triangulate_ngons(gauges)
    _set_int_attr(gauges, "part", IN.PART_GAUGES)
    steering = B.mesh_object("SteeringWheel", ck.build_steering_wheel())
    _triangulate_ngons(steering)
    _set_int_attr(steering, "part", IN.PART_STEERING)
    return dict(shape=cs, body=body, wheels=wheels, cockpit=ck, interior=interior, gauges=gauges,
                steering=steering)


def _triangulate_ngons(obj):
    """Triangulates caps and bumper faces with more than four corners, nicely."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    ngons = [f for f in bm.faces if len(f.verts) > 4]
    if ngons:
        bmesh.ops.triangulate(bm, faces=ngons, quad_method="BEAUTY", ngon_method="BEAUTY")
    bm.to_mesh(obj.data)
    bm.free()


def unwrap(objs, scales, margin=0.004):
    """Smart-projects all objects into one shared UV atlas. scales: {object: texel boost}."""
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
    # give some parts (wheels, dials) more texels than their real size would
    for o, factor in scales.items():
        uv = o.data.uv_layers.active.data
        co = np.zeros(len(uv) * 2)
        uv.foreach_get("uv", co)
        co *= factor
        uv.foreach_set("uv", co)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(udim_source="CLOSEST_UDIM", rotate=True, rotate_method="CARDINAL", scale=True,
                            margin_method="FRACTION", margin=margin, shape_method="CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")


def bake_texture(spec, painter, objs, size):
    """Paints the shared atlas from every object's triangles."""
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
        part = part_attr.data[0].value if part_attr else PART_BODY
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


def make_material(name, image, roughness=0.45, specular=0.35):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.interpolation = "Closest"
    bsdf.inputs["Roughness"].default_value = roughness
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = specular
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    # Back faces are see-through, like the game's (Retro Lit culls them): from inside the car
    # the body vanishes and the windows are clear.
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    clear = nt.nodes.new("ShaderNodeBsdfTransparent")
    mix = nt.nodes.new("ShaderNodeMixShader")
    nt.links.new(geo.outputs["Backfacing"], mix.inputs["Fac"])
    nt.links.new(bsdf.outputs["BSDF"], mix.inputs[1])
    nt.links.new(clear.outputs["BSDF"], mix.inputs[2])
    nt.links.new(mix.outputs["Shader"], out.inputs["Surface"])
    if hasattr(mat, "use_backface_culling"):
        mat.use_backface_culling = True
    out.location = (500, 0)
    mix.location = (300, 0)
    tex.location = (-400, 0)
    return mat


def assemble(spec, geo, mat, interior_mat=None):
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

    # Interior: rotated like the body. The steering wheel's mesh is about its hub, and the
    # object sits at the hub (Unity turns it about the column axis from the cockpit data).
    interior = geo.get("interior")
    if interior is not None:
        for o in (interior, geo["steering"]):
            o.data.transform(rot)
            o.data.update()
            o.parent = root
            o.data.materials.clear()
            o.data.materials.append(interior_mat or mat)
        B.set_smooth_by_angle(interior, 30.0)
        B.set_smooth_by_angle(geo["steering"], 50.0)
        hx, hy, hz = geo["cockpit"].hub
        geo["steering"].location = (-hx, -hy, hz)
    bpy.context.view_layer.update()
    return root


def join_into(target, other):
    """Merges one mesh object into another (keeps UVs and attributes)."""
    view_layer = bpy.context.view_layer
    for o in view_layer.objects:
        o.select_set(False)
    target.select_set(True)
    other.select_set(True)
    view_layer.objects.active = target
    bpy.ops.object.join()
    return target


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
    car_id = spec["id"]

    # Body and wheels share the paint atlas.
    objs = [geo["body"]] + list(geo["wheels"].values())
    unwrap(objs, {w: 1.8 for w in geo["wheels"].values()})
    img, glow = bake_texture(spec, Painter(spec, geo["shape"]), objs, size)
    tex_path = os.path.join(out_dir, car_id + "_Paint.png")
    image = save_png(img, tex_path, car_id + "_Paint")
    # Lamp mask for Unity (R = headlamps, G = tail lamps), a quarter of the paint's size.
    glow_path = os.path.join(out_dir, car_id + "_Glow.png")
    save_png(np.clip(shrink_max(glow, 4), 0.0, 1.0), glow_path, car_id + "_Glow")
    mat = make_material(car_id + "_Paint", image)

    # The cockpit has its own atlas; the dials get far more texels than their size.
    ck = geo["cockpit"]
    iobjs = [geo["interior"], geo["gauges"], geo["steering"]]
    unwrap(iobjs, {geo["gauges"]: 6.0, geo["steering"]: 1.4}, margin=0.003)
    iimg, iglow = bake_texture(spec, InteriorPainter(spec, ck), iobjs, INTERIOR_TEX)
    itex_path = os.path.join(out_dir, car_id + "_Interior.png")
    iimage = save_png(iimg, itex_path, car_id + "_Interior")
    # Dash-light mask at the atlas's own size: the dial numbers are a few texels wide, and
    # shrinking the mask like the lamps' turned them into glowing blocks.
    iglow_path = os.path.join(out_dir, car_id + "_Interior_Glow.png")
    save_png(np.clip(iglow, 0.0, 1.0), iglow_path, car_id + "_Interior_Glow")
    imat = make_material(car_id + "_Interior", iimage, roughness=0.85, specular=0.1)
    join_into(geo["interior"], geo["gauges"])
    geo.pop("gauges")

    root = assemble(spec, geo, mat, imat)
    fbx_path = os.path.join(out_dir, car_id + ".fbx")
    export_fbx(root, fbx_path)

    # Cockpit data for Unity (eye, steering axis, gauges), next to the model.
    meta = ck.metadata()
    meta_path = os.path.join(out_dir, car_id + "_Cockpit.json")
    with open(meta_path, "w") as f:
        json.dump(meta, f, indent=1)
        f.write("\n")

    info = dict(id=car_id, fbx=fbx_path, texture=tex_path, glow=glow_path, interior=itex_path,
                cockpit=meta_path, tris=stats(root), interior_tris=_tris(geo["interior"]) + _tris(geo["steering"]),
                warnings=ck.warnings, cockpit_obj=ck)
    if blend_dir:
        os.makedirs(blend_dir, exist_ok=True)
        blend_path = os.path.join(blend_dir, car_id + ".blend")
        image.filepath = tex_path
        iimage.filepath = itex_path
        bpy.context.preferences.filepaths.save_version = 0  # no .blend1 backups next to the files
        bpy.ops.wm.save_as_mainfile(filepath=blend_path, compress=True, relative_remap=True)
        info["blend"] = blend_path
    return info


def _tris(obj):
    obj.data.calc_loop_triangles()
    return len(obj.data.loop_triangles)
