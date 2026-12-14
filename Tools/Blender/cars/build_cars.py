"""Builds the GT Reamagined car models.

Run with Blender (4.2 or newer):

    blender --background --python Tools/Blender/cars/build_cars.py -- [options]

or with the `bpy` Python module (pip install bpy):

    python Tools/Blender/cars/build_cars.py [options]

Options:
    --cars id1,id2     only build these cars (default: all)
    --previews         also render preview images (outside and in-car)
    --cockpit-previews only render the in-car previews
    --list             list the roster and exit

Outputs (relative to the repository root):
    Assets/_Project/Art/Cars/<id>/<id>.fbx         model for Unity
    Assets/_Project/Art/Cars/<id>/<id>_Paint.png   texture atlas
    Assets/_Project/Art/Cars/<id>/<id>_Glow.png    lamp mask (R headlamps, G tail lamps)
    Art/Blender/Cars/<id>.blend                    Blender source scene
    Screenshots/Blender/Cars/<id>_*.png            preview renders (with --previews; gitignored)
"""
import argparse
import json
import os
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import bpy  # noqa: E402,F401

from carlib import build, preview, roster  # noqa: E402
from carlib.spec import make_spec  # noqa: E402


def parse_args():
    argv = sys.argv
    argv = argv[argv.index("--") + 1:] if "--" in argv else argv[1:]
    ap = argparse.ArgumentParser()
    ap.add_argument("--cars", default="")
    ap.add_argument("--previews", action="store_true")
    ap.add_argument("--cockpit-previews", action="store_true", help="only the in-car previews")
    ap.add_argument("--views", default="front34,rear34,side")
    ap.add_argument("--samples", type=int, default=48)
    ap.add_argument("--out", default=os.path.join(REPO, "Assets", "_Project", "Art", "Cars"))
    ap.add_argument("--blend-dir", default=os.path.join(REPO, "Art", "Blender", "Cars"))
    ap.add_argument("--preview-dir", default=os.path.join(REPO, "Screenshots", "Blender", "Cars"))
    ap.add_argument("--no-blend", action="store_true")
    ap.add_argument("--list", action="store_true")
    return ap.parse_args(argv)


def main():
    args = parse_args()
    if args.list:
        for c in roster.ROSTER:
            print("%-24s %s %s (%s)" % (c["id"], c["make"], c["model"], c.get("klass", "")))
        return
    wanted = [c for c in args.cars.split(",") if c]
    cars = [c for c in roster.ROSTER if not wanted or c["id"] in wanted]
    report = []
    for entry in cars:
        t0 = time.time()
        spec = make_spec(entry)
        out_dir = os.path.join(args.out, spec["id"])
        info = build.build_car(spec, out_dir, None if args.no_blend else args.blend_dir)
        if args.previews:
            views = [v for v in args.views.split(",") if v]
            info["previews"] = preview.render_views(args.preview_dir, spec["id"], views=views,
                                                    samples=args.samples)
        if args.previews or args.cockpit_previews:
            info["cockpit_previews"] = preview.render_cockpit(args.preview_dir, spec["id"], info["cockpit_obj"],
                                                              samples=args.samples)
        info.pop("cockpit_obj", None)
        info["seconds"] = round(time.time() - t0, 1)
        print("built %(id)s: %(tris)d triangles in %(seconds)ss" % info)
        report.append(info)
    print(json.dumps(report, indent=1))


if __name__ == "__main__":
    main()
