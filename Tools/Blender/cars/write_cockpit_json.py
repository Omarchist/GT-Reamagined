"""Writes only the cars' <id>_Cockpit.json files, without Blender.

The cockpit data (eye, steering, dials, mirrors) comes from the pure-Python shape code, so it can
be refreshed without rebuilding the models, their atlases or the .blend files:

    python Tools/Blender/cars/write_cockpit_json.py [--cars id1,id2] [--check]

--check compares with the files on disk and reports any that would change, without writing.
A full build (build_cars.py) writes the same files.
"""
import argparse
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

from carlib import interior as IN  # noqa: E402
from carlib import parts, roster  # noqa: E402
from carlib import shape as SH  # noqa: E402
from carlib.spec import make_spec  # noqa: E402


def cockpit_metadata(spec):
    """The same steps as build.build_geometry, minus the Blender objects."""
    cs = SH.CarShape(spec)
    cs.build_body()
    cs.build_cabin()
    parts.build_mirrors(cs)
    ck = IN.Cockpit(spec, cs)
    ck.build_interior()
    ck.build_gauges()
    ck.build_steering_wheel()
    return ck.metadata()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--cars", default="")
    ap.add_argument("--out", default=os.path.join(REPO, "Assets", "_Project", "Art", "Cars"))
    ap.add_argument("--check", action="store_true")
    args = ap.parse_args()
    wanted = [c for c in args.cars.split(",") if c]
    changed = 0
    for entry in roster.ROSTER:
        if wanted and entry["id"] not in wanted:
            continue
        spec = make_spec(entry)
        text = json.dumps(cockpit_metadata(spec), indent=1) + "\n"
        path = os.path.join(args.out, spec["id"], spec["id"] + "_Cockpit.json")
        old = open(path).read() if os.path.exists(path) else None
        if old == text:
            continue
        changed += 1
        print(("would change " if args.check else "wrote ") + os.path.relpath(path, REPO))
        if not args.check:
            os.makedirs(os.path.dirname(path), exist_ok=True)
            with open(path, "w") as f:
                f.write(text)
    print("%d file(s) %s" % (changed, "differ" if args.check else "written"))


if __name__ == "__main__":
    main()
