"""Preview renders of a built car (studio views and a low-res 'retro' view)."""
import math
import os

import bpy
from mathutils import Vector

VIEWS = {
    # name: (azimuth deg from the car's front, elevation deg, distance)
    "front34": (35, 14, 7.2),
    "rear34": (150, 16, 7.2),
    "side": (90, 4, 8.8),
    "front": (0, 6, 8.5),
    "rear": (180, 8, 8.5),
    "top": (90, 89, 9.0),
}


def setup_scene(engine="CYCLES", samples=48, res=(960, 600)):
    sc = bpy.context.scene
    sc.render.engine = engine
    if engine == "CYCLES":
        sc.cycles.samples = samples
        sc.cycles.device = "CPU"
        sc.cycles.use_denoising = True
        sc.cycles.max_bounces = 4
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.film_transparent = False
    sc.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.get("PreviewWorld") or bpy.data.worlds.new("PreviewWorld")
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.55, 0.62, 0.72, 1.0)
    bg.inputs["Strength"].default_value = 0.65
    sc.world = world
    if not bpy.data.objects.get("PreviewSun"):
        sun = bpy.data.objects.new("PreviewSun", bpy.data.lights.new("PreviewSun", "SUN"))
        sun.data.energy = 3.2
        sun.data.angle = math.radians(8)
        sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(-35))
        sc.collection.objects.link(sun)
    if not bpy.data.objects.get("PreviewGround"):
        me = bpy.data.meshes.new("PreviewGround")
        s = 30
        me.from_pydata([(-s, -s, 0), (s, -s, 0), (s, s, 0), (-s, s, 0)], [], [(0, 1, 2, 3)])
        g = bpy.data.objects.new("PreviewGround", me)
        mat = bpy.data.materials.new("PreviewGround")
        mat.use_nodes = True
        p = mat.node_tree.nodes.get("Principled BSDF")
        p.inputs["Base Color"].default_value = (0.36, 0.36, 0.37, 1)
        p.inputs["Roughness"].default_value = 0.9
        me.materials.append(mat)
        sc.collection.objects.link(g)
    cam = bpy.data.objects.get("PreviewCam")
    if not cam:
        cam = bpy.data.objects.new("PreviewCam", bpy.data.cameras.new("PreviewCam"))
        sc.collection.objects.link(cam)
    sc.camera = cam
    return cam


def place_camera(cam, az, el, dist, target=(0, 0, 0.62), lens=50, ortho=None):
    # car faces -Y in the final scene: azimuth 0 looks at the nose
    a = math.radians(az)
    e = math.radians(el)
    t = Vector(target)
    d = Vector((-math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e)))
    cam.location = t + d * dist
    cam.rotation_euler = (t - cam.location).to_track_quat("-Z", "Y").to_euler()
    if ortho:
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = ortho
    else:
        cam.data.type = "PERSP"
        cam.data.lens = lens


def render_views(out_dir, prefix, views=("front34", "rear34", "side", "front", "rear", "top"),
                 res=(960, 600), samples=48, ortho_side=None):
    cam = setup_scene(res=res, samples=samples)
    paths = []
    os.makedirs(out_dir, exist_ok=True)
    for v in views:
        az, el, dist = VIEWS[v]
        ortho = ortho_side if v in ("side", "front", "rear", "top") else None
        place_camera(cam, az, el, dist, ortho=ortho)
        path = os.path.join(out_dir, "%s_%s.png" % (prefix, v))
        bpy.context.scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        paths.append(path)
    return paths


def _final(p):
    """Generator frame -> the exported scene (turned 180 degrees about Z)."""
    return Vector((-p[0], -p[1], p[2]))


def _aim(cam, eye, target, fov_v=None, lens=None):
    cam.location = eye
    cam.rotation_euler = (Vector(target) - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
    cam.data.type = "PERSP"
    if fov_v:
        cam.data.sensor_fit = "VERTICAL"
        cam.data.angle_y = math.radians(fov_v)
    else:
        cam.data.sensor_fit = "AUTO"
        cam.data.lens = lens or 50


def render_cockpit(out_dir, prefix, cockpit, res=(960, 540), samples=48):
    """In-car views: the driver's view (as Unity's in-car camera), a wide look at the dash from
    the passenger seat, and a cutaway of the whole interior with the body hidden."""
    cam = setup_scene(res=res, samples=samples)
    os.makedirs(out_dir, exist_ok=True)
    paths = []
    eye = cockpit.eye
    pitch = math.radians(cockpit.i["pitch"])
    look = eye + [0.0, math.cos(pitch) * 5.0, -math.sin(pitch) * 5.0]
    body = bpy.data.objects.get("Body")
    wheels = [o for o in bpy.data.objects if o.name.startswith("Wheel_")]
    shots = [
        ("cockpit", _final(eye), _final(look), cockpit.i["fov"], None, False),
        ("dash", _final(eye + [-cockpit.eye[0] * 2.0 + cockpit.sd * -0.05, -0.25, 0.02]),
         _final(cockpit.hub + [0, 0.15, 0.0]), None, 16, False),
        ("cutaway", _final((2.2 * (1 if cockpit.sd < 0 else -1), cockpit.hip[1] - 2.0, 3.4)),
         _final((0.0, cockpit.hip[1] + 0.25, 0.55)), None, 30, True),
    ]
    for name, at, target, fov, lens, cut in shots:
        _aim(cam, at, target, fov, lens)
        if body is not None:
            body.hide_render = cut
        for w in wheels:
            w.hide_render = False
        path = os.path.join(out_dir, "%s_%s.png" % (prefix, name))
        bpy.context.scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        paths.append(path)
    if body is not None:
        body.hide_render = False
    return paths
