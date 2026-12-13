"""bpy helpers: turn MeshData into Blender objects, clean them up, scene setup."""
import math

import bpy
import bmesh


def mesh_object(name, md, collection=None, merge_dist=1e-4, smooth_angle=None):
    """Creates an object from MeshData; stores face kinds in the int attribute "kind"."""
    bm = bmesh.new()
    kind_layer = bm.faces.layers.int.new("kind")
    verts = [bm.verts.new(p) for p in md.verts]
    for idx, kind in md.faces:
        if len(set(idx)) < 3:
            continue
        try:
            f = bm.faces.new([verts[i] for i in idx])
        except ValueError:
            continue  # duplicate face
        f[kind_layer] = kind
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=merge_dist)
    bmesh.ops.dissolve_degenerate(bm, dist=merge_dist, edges=bm.edges)
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context="VERTS")
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)
    (collection or bpy.context.scene.collection).objects.link(obj)
    if smooth_angle is not None:
        set_smooth_by_angle(obj, smooth_angle)
    return obj


def set_smooth_by_angle(obj, angle_deg):
    me = obj.data
    for p in me.polygons:
        p.use_smooth = True
    if hasattr(me, "set_sharp_from_angle"):
        me.set_sharp_from_angle(angle=math.radians(angle_deg))


def kinds_of(obj):
    attr = obj.data.attributes.get("kind")
    vals = [0] * len(obj.data.polygons)
    if attr is not None:
        attr.data.foreach_get("value", vals)
    return vals


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def look_at(obj, target):
    from mathutils import Vector
    d = Vector(target) - obj.location
    obj.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
