"""Car interiors: cockpit, dashboard and gauges, seats, steering wheel (pure Python, no bpy).

The cockpit is laid out from the driver's eye. The eye sits a little behind the windscreen
header and below the roof; the steering wheel hangs in front of it; the gauge cluster sits
behind the upper half of the wheel, where a line from the eye through the wheel lands, so the
dials are read through the wheel like in a real car. Everything else (dash, door cards,
seats, console, headliner) is placed from the body's shape (CarShape) so it fits every car.

The interior is only drawn when the camera is inside the car (Unity's in-car view). From
inside, the body's outward-facing panels are back faces and aren't drawn, so the windows are
clear; what you see is this mesh, plus the hood, wings and mirrors outside.

Outputs three meshes, all in the generator's car frame (x right, y forward, z up):
  Interior      everything that doesn't move (dial faces included)
  Gauges        the dial faces (joined into Interior after texturing; kept apart so they get
                more texels)
  SteeringWheel the wheel, about its hub (Unity turns it about the column axis)
plus metadata for Unity (eye point, steering axis, gauge positions and scales) in Unity's
frame, written next to the FBX as <id>_Cockpit.json.
"""
import math

import numpy as np

from .shape import MeshData

# ---------------------------------------------------------------- face kinds (interior)
K_I_DASH = 100          # dash top
K_I_DASH_FACE = 101     # dash face, lower dash
K_I_TRIM = 102          # door cards, pillars, kick panels
K_I_CARPET = 103
K_I_HEADLINER = 104
K_I_SEAT = 105          # seat bolsters and sides
K_I_SEAT_INSERT = 106   # seat centre panels (patterned)
K_I_METAL = 107         # pedals, bare metal
K_I_DIAL = 108          # dial faces (painted from the gauge list)
K_I_PANEL = 109         # face of the gauge binnacle around the dials
K_I_WHEEL_RIM = 110
K_I_WHEEL_HUB = 111
K_I_SPOKE = 112
K_I_KNOB = 113
K_I_MIRROR = 114
K_I_MIRROR_GLASS = 115
K_I_CONSOLE = 116       # centre stack face (radio, switches)
K_I_CAGE = 117          # roll cage tubes
K_I_PAINT = 118         # body-coloured metal (stripped race interior)
K_I_DOOR = 119          # door card face (gets the door details)
K_I_BLACK = 120

PART_INTERIOR, PART_GAUGES, PART_STEERING = 2, 3, 4

INTERIOR_DEFAULTS = dict(
    rhd=False,               # driver on the right
    layout="twin",           # gauge cluster: twin | quad | race | centre
    tach_left=True,          # twin/quad: tachometer on the left
    speedo_max=260,          # km/h at the end of the speedometer
    speedo_step=20,          # km/h between numbers
    tach_max=8,              # x1000 rpm at the end of the tachometer
    redline=7000,            # rpm where the red band starts
    small_gauges=("temp", "fuel"),
    dial_face=(0.05, 0.05, 0.055),
    dial_mark=(0.94, 0.94, 0.90),
    dial_accent=(0.90, 0.16, 0.10),
    needle=(0.98, 0.42, 0.10),
    dash=(0.13, 0.13, 0.14),
    dash2=(0.10, 0.10, 0.11),
    trim=(0.16, 0.16, 0.17),
    carpet=(0.08, 0.08, 0.09),
    headliner=(0.55, 0.55, 0.53),
    seat=(0.10, 0.10, 0.11),
    seat_insert=(0.20, 0.20, 0.22),
    seat_pattern="plain",    # plain | stripes | check | confetti | pleats | race
    seat_accent=(0.75, 0.10, 0.08),
    seat_type="sport",       # sport | comfort | bucket
    rear_seats=True,
    passenger_seat=True,
    wood=None,               # colour of a wood strip across the dash and doors
    wheel_r=0.185,
    wheel_spokes=3,          # 2 | 3 | 4
    wheel_rim=(0.18, 0.18, 0.19),   # lighter than the dash so the wheel reads against it
    wheel_spoke=(0.26, 0.26, 0.27),
    wheel_mark=None,         # colour of a mark on top of the rim (race)
    wheel_reach=0.47,        # hub ahead of the eye
    wheel_drop=0.32,         # hub below the eye
    wheel_tilt=22.0,         # column below horizontal (degrees)
    steer_ratio=15.0,        # steering wheel degrees per front-wheel degree
    eye_dy=-0.34,            # eye relative to the windscreen header (y)
    seat_h=0.24,             # hip point above the cabin floor
    headroom=0.13,           # eye below the roof, at least
    fov=56.0,                # Unity camera field of view (vertical)
    pitch=5.0,               # in-car camera looks down this much (degrees)
    cage=None,               # colour of a roll cage
    shift_light=False,
    console=(0.12, 0.12, 0.13),
    stripped=False,          # bare painted metal instead of trim (race car)
    radio=True,
    extinguisher=False,
)


def interior_spec(spec):
    out = dict(INTERIOR_DEFAULTS)
    over = spec.get("interior") or {}
    unknown = set(over) - set(INTERIOR_DEFAULTS)
    if unknown:
        raise KeyError("Unknown interior keys: %s" % ", ".join(sorted(unknown)))
    out.update(over)
    return out


# ---------------------------------------------------------------- vector helpers
def V(*a):
    return np.array(a if len(a) == 3 else a[0], dtype=float)


def unit(v):
    v = np.asarray(v, dtype=float)
    n = np.linalg.norm(v)
    return v / n if n > 1e-12 else v


def to_unity(p):
    """Generator frame (x right, y forward, z up) -> Unity (x right, y up, z forward)."""
    return {"x": round(float(p[0]), 5), "y": round(float(p[2]), 5), "z": round(float(p[1]), 5)}


# ---------------------------------------------------------------- solid helpers
def _face_normal(pts):
    n = np.zeros(3)
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n += np.cross(a, b)
    return n


def signed_volume(md):
    vol = 0.0
    P = [np.array(p) for p in md.verts]
    for idx, _ in md.faces:
        a = P[idx[0]]
        for i in range(1, len(idx) - 1):
            vol += np.dot(a, np.cross(P[idx[i]], P[idx[i + 1]])) / 6.0
    return vol


def flipped(md):
    out = MeshData()
    out.verts = list(md.verts)
    out.faces = [(tuple(reversed(idx)), k) for idx, k in md.faces]
    return out


def solid(md):
    """A closed part with its faces turned outwards."""
    return flipped(md) if signed_volume(md) < 0 else md


def facing(md, ref):
    """An open surface with every face turned towards a point."""
    out = MeshData()
    out.verts = list(md.verts)
    ref = np.array(ref)
    for idx, k in md.faces:
        pts = [np.array(md.verts[i]) for i in idx]
        c = sum(pts) / len(pts)
        if np.dot(_face_normal(pts), ref - c) < 0:
            idx = tuple(reversed(idx))
        out.faces.append((tuple(idx), k))
    return out


def loft(sections, side_kind, cap_kinds=None, closed=True):
    """Closed solid through polygons (same point count) placed one after another."""
    md = MeshData()
    ids = [[md.v(p) for p in sec] for sec in sections]
    n = len(sections[0])
    for i in range(len(sections) - 1):
        for j in range(n):
            j2 = (j + 1) % n
            k = side_kind(i, j) if callable(side_kind) else side_kind
            md.quad_or_tri(ids[i][j], ids[i][j2], ids[i + 1][j2], ids[i + 1][j], k)
    if closed:
        c0, c1 = (cap_kinds or (side_kind if not callable(side_kind) else K_I_TRIM,) * 2)
        md.f(list(reversed(ids[0])), c0)
        md.f(ids[-1], c1)
    return md


def obox(origin, ax, ay, az, xr, yr, zr, kinds):
    """Box in a frame: origin + x*ax + y*ay + z*az for x in xr, y in yr, z in zr.
    kinds: one kind, or a dict with keys -x +x -y +y -z +z."""
    o, ax, ay, az = np.array(origin, float), np.array(ax, float), np.array(ay, float), np.array(az, float)

    def P(x, y, z):
        return o + ax * x + ay * y + az * z
    md = MeshData()
    v = {}
    for xi, x in enumerate(xr):
        for yi, y in enumerate(yr):
            for zi, z in enumerate(zr):
                v[(xi, yi, zi)] = md.v(P(x, y, z))
    quads = {
        "-x": [(0, 0, 0), (0, 0, 1), (0, 1, 1), (0, 1, 0)],
        "+x": [(1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1)],
        "-y": [(0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1)],
        "+y": [(0, 1, 0), (0, 1, 1), (1, 1, 1), (1, 1, 0)],
        "-z": [(0, 0, 0), (0, 1, 0), (1, 1, 0), (1, 0, 0)],
        "+z": [(0, 0, 1), (1, 0, 1), (1, 1, 1), (0, 1, 1)],
    }
    # A left-handed frame turns every face inside out.
    flip = np.dot(np.cross(ax, ay), az) < 0
    for key, q in quads.items():
        k = kinds.get(key, kinds.get("*", K_I_TRIM)) if isinstance(kinds, dict) else kinds
        idx = [v[c] for c in q]
        md.f(list(reversed(idx)) if flip else idx, k)
    return md


def abox(x0, x1, y0, y1, z0, z1, kinds):
    return obox((0, 0, 0), (1, 0, 0), (0, 1, 0), (0, 0, 1), (x0, x1), (y0, y1), (z0, z1), kinds)


def tube(p0, p1, r, kind, sides=6, up=(0, 0, 1)):
    p0, p1 = np.array(p0, float), np.array(p1, float)
    d = unit(p1 - p0)
    a = np.cross(d, up)
    if np.linalg.norm(a) < 1e-6:
        a = np.cross(d, (1, 0, 0))
    a = unit(a)
    b = np.cross(d, a)
    rings = []
    for p in (p0, p1):
        rings.append([p + r * (math.cos(2 * math.pi * (i + 0.5) / sides) * a +
                               math.sin(2 * math.pi * (i + 0.5) / sides) * b) for i in range(sides)])
    return solid(loft(rings, kind, (kind, kind)))


def disk(centre, n, u, r, kind, segments=20):
    """Flat polygon facing +n."""
    c, n, u = np.array(centre, float), unit(n), unit(u)
    rt = np.cross(-n, u)
    md = MeshData()
    ids = [md.v(c + r * (math.sin(2 * math.pi * i / segments) * rt + math.cos(2 * math.pi * i / segments) * u))
           for i in range(segments)]
    md.f(ids, kind)
    return facing(md, c + n)


# ---------------------------------------------------------------- the cockpit
class Cockpit:
    def __init__(self, spec, shape):
        self.s = spec
        self.cs = cs = shape
        self.i = I = interior_spec(spec)
        self.warnings = []
        s = spec

        self.sd = 1.0 if I["rhd"] else -1.0          # driver's side (+x = right)
        self.z_floor = s["floor_z"] + 0.07

        # Cabin length: windscreen base to the back of the cabin.
        self.y_ws_c = cs.y_ws_centre
        self.x7 = cs.top_xs(cs.y_cowl)[2]
        y_ws_c = self.y_ws_c
        self.y_header = cs.y_header

        # The eye.
        y_eye = self.y_header + I["eye_dy"]
        roof = cs.f_roof(y_eye)
        z_eye = min(self.z_floor + I["seat_h"] + 0.71, roof - I["headroom"])
        self.x_in = min(self.door_x(y) for y in np.linspace(cs.y_header - 0.6, y_ws_c - 0.2, 6)) - 0.035
        x_drv = self.sd * min(0.37, self.x_in * 0.52)
        self.eye = V(x_drv, y_eye, z_eye)
        self.hip = V(x_drv, y_eye + 0.18, max(z_eye - 0.68, self.z_floor + 0.10))
        if roof - z_eye < 0.10:
            self.warnings.append("eye only %.2f m below the roof" % (roof - z_eye))

        # Steering wheel: hub, column axis (pointing away from the driver), wheel plane up.
        t = math.radians(I["wheel_tilt"])
        self.hub = self.eye + V(0, I["wheel_reach"], -I["wheel_drop"])
        self.axis = V(0, math.cos(t), -math.sin(t))
        self.wheel_up = V(0, math.sin(t), math.cos(t))
        self.wheel_r = I["wheel_r"]

        # Gauge cluster: on the line from the eye through the upper half of the wheel.
        target = self.hub + self.wheel_up * (0.55 * self.wheel_r)
        ray = target - self.eye
        k = (self.hub[1] + 0.20 - self.eye[1]) / ray[1]
        self.cluster = self.eye + ray * k
        self.cn = unit(self.eye - self.cluster)                    # towards the driver
        up = V(0, 0, 1)
        self.cu = unit(up - np.dot(up, self.cn) * self.cn)
        self.cr = np.cross(-self.cn, self.cu)                     # to the driver's right
        self.gauges = self._gauge_layout()
        xs = [g["off"][0] for g in self.gauges]
        ys = [g["off"][1] for g in self.gauges]
        rs = [g["r"] for g in self.gauges]
        self.cl_x = (min(x - r for x, r in zip(xs, rs)) - 0.018, max(x + r for x, r in zip(xs, rs)) + 0.018)
        self.cl_y = (min(y - r for y, r in zip(ys, rs)) - 0.016, max(y + r for y, r in zip(ys, rs)) + 0.022)

        # Dash: its rear edge in front of the driver sits just under the line of sight to the
        # bottom of the dials, so the whole cluster shows over it.
        self.y_dash = self.cluster[1] - 0.035
        low = self.cluster + self.cu * self.cl_y[0]
        f = (self.y_dash - self.eye[1]) / (low[1] - self.eye[1])
        z_los = self.eye[2] + (low[2] - self.eye[2]) * f
        self.z_dash = min(self.eye[2] - 0.29, z_los - 0.006)
        # Toe board: ahead of the dash face, behind the front wheel arches.
        y_max = min(y_ws_c - 0.02, cs.yFA - cs.Ra - 0.02)
        self.y_fw = max(self.y_dash + 0.30, min(self.y_dash + 0.55, y_max))

        # Back of the cabin.
        if I["rear_seats"]:
            self.rear_hip = V(0, self.hip[1] - (0.80 if s["doors"] == 4 else 0.70), self.z_floor + 0.20)
            self.y_back = self.rear_hip[1] - 0.42
        else:
            self.rear_hip = None
            self.y_back = self.hip[1] - 0.55
        self.y_back = max(self.y_back, cs.yRA + cs.Ra * 0.2)

    # ------------------------------------------------------------ body references
    def door_x(self, y):
        """Inner face of the window sill (body column c9) at station y."""
        return self.cs.top_xs(y)[3]

    def sill_z(self, y):
        return self.cs.belt(y) + self.s["sh_h"] - 0.05

    def ws_base(self, x):
        """Windscreen base (y, z) across the car."""
        cs, s = self.cs, self.s
        xx = min(abs(x), self.x7)
        y = cs.y_cowl + s["ws_sweep"] * (1.0 - (xx / self.x7) ** 2)
        return y, cs.top_z(xx, y) - 0.02

    def glass_z(self, x, y):
        """Height of the windscreen at (x, y)."""
        yb, zb = self.ws_base(x)
        yh = self.y_header
        zh = self.cs.f_roof(yh) - self.s["roof_front_drop"]
        if y >= yb:
            return zb
        t = min(1.0, (yb - y) / max(yb - yh, 0.1))
        return zb + (zh - zb) * t

    def cframe(self, x, y, z=0.0):
        """Point in the gauge cluster's frame: x right, y up, z towards the driver."""
        return self.cluster + self.cr * x + self.cu * y + self.cn * z

    # ------------------------------------------------------------ gauges
    def _gauge_layout(self):
        I = self.i
        speed = dict(kind="speed", min=0.0, max=float(I["speedo_max"]), a0=-135.0, a1=135.0,
                     step=I["speedo_step"], label="KM/H")
        rpm = dict(kind="rpm", min=0.0, max=I["tach_max"] * 1000.0, a0=-135.0, a1=135.0,
                   step=1000, label="X1000", red=float(I["redline"]))
        smalls = []
        for kind in I["small_gauges"]:
            g = dict(kind=kind, a0=-60.0, a1=60.0)
            if kind == "boost":
                g.update(min=-1.0, max=1.0, a0=-120.0, a1=120.0, label="TURBO")
            elif kind == "oil":
                g.update(min=0.0, max=8.0, label="OIL")
            elif kind == "volt":
                g.update(min=8.0, max=16.0, label="V")
            elif kind == "temp":
                g.update(min=0.0, max=1.0, label="TEMP")
            else:
                g.update(min=0.0, max=1.0, label="FUEL")
            smalls.append(g)
        L = I["layout"]
        out = []
        left, right = (rpm, speed) if I["tach_left"] else (speed, rpm)
        if L == "twin":
            out.append(dict(left, off=(-0.082, 0.0), r=0.058))
            out.append(dict(right, off=(0.082, 0.0), r=0.058))
            for i, g in enumerate(smalls[:2]):
                out.append(dict(g, off=((-1 if i == 0 else 1) * 0.168, -0.012), r=0.032))
        elif L == "quad":
            out.append(dict(left, off=(-0.076, 0.0), r=0.054))
            out.append(dict(right, off=(0.076, 0.0), r=0.054))
            pos = [(-0.158, 0.026), (-0.158, -0.030), (0.158, 0.026), (0.158, -0.030)]
            for g, p in zip(smalls[:4], pos):
                out.append(dict(g, off=p, r=0.025))
        elif L == "race":
            out.append(dict(rpm, off=(0.0, 0.004), r=0.068, a0=-120.0, a1=150.0))
            out.append(dict(speed, off=(0.118, -0.012), r=0.040))
            pos = [(-0.112, 0.020), (-0.112, -0.036)]
            for g, p in zip(smalls[:2], pos):
                out.append(dict(g, off=p, r=0.025))
        else:  # centre: big speedo in the middle (economy car)
            out.append(dict(speed, off=(0.0, 0.0), r=0.064))
            out.append(dict(rpm, off=(-0.118, -0.008), r=0.042))
            for g in smalls[:1]:
                out.append(dict(g, off=(0.118, -0.008), r=0.042))
        return out

    def gauge_centre(self, g):
        return self.cframe(g["off"][0], g["off"][1], 0.003)

    # ------------------------------------------------------------ build
    def build_interior(self):
        md = MeshData()
        for part in (self._dash(), self._binnacle(), self._floor(), self._doors(), self._seats(),
                     self._console(), self._column(), self._pedals(), self._headliner(), self._pillars(),
                     self._mirror(), self._bulkhead(), self._extras()):
            md.append(part)
        return md

    def build_gauges(self):
        md = MeshData()
        for g in self.gauges:
            md.append(disk(self.gauge_centre(g), self.cn, self.cu, g["r"], K_I_DIAL, segments=20))
        return md

    # --- dash
    def _dash(self):
        x_in = self.x_in
        sections = []
        n = 9
        for i in range(n):
            x = -x_in + 2 * x_in * i / (n - 1)
            yb, zb = self.ws_base(x)
            ya = yb + 0.05
            za = zb - 0.035
            yd, zd = self.y_dash, self.z_dash
            # Keep the dash top under the glass.
            zd = min(zd, self.glass_z(x, yd) - 0.03)
            ya = max(ya, self.y_fw + 0.02)
            z_low = zd - 0.34
            sec = [
                (x, ya, za),                    # front, under the glass base
                (x, yd + 0.015, zd),            # top rear edge
                (x, yd - 0.005, zd - 0.025),    # lip
                (x, yd + 0.06, zd - 0.13),      # dash face
                (x, yd + 0.13, z_low + 0.04),   # knee panel
                (x, self.y_fw, z_low),          # bottom at the toe board
                (x, ya, z_low),
            ]
            sections.append(sec)

        def kind(i, j):
            return K_I_DASH if j == 0 else K_I_DASH_FACE
        return solid(loft(sections, kind, (K_I_TRIM, K_I_TRIM)))

    def _binnacle(self):
        x0, x1 = self.cl_x
        y0, y1 = self.cl_y
        md = MeshData()
        body = obox(self.cluster, self.cr, self.cu, self.cn, (x0, x1), (y0, y1), (-0.22, 0.0),
                    {"+z": K_I_PANEL, "*": K_I_DASH})
        md.append(solid(body))
        # Visor over the dials and cheeks at the sides.
        md.append(solid(obox(self.cluster, self.cr, self.cu, self.cn, (x0 - 0.012, x1 + 0.012),
                             (y1 - 0.004, y1 + 0.016), (-0.22, 0.065), K_I_DASH)))
        for xa, xb in ((x0 - 0.012, x0 + 0.004), (x1 - 0.004, x1 + 0.012)):
            md.append(solid(obox(self.cluster, self.cr, self.cu, self.cn, (xa, xb),
                                 (y0 + 0.01, y1 + 0.004), (-0.22, 0.045), K_I_DASH)))
        return md

    # --- floor, footwell
    def _floor(self):
        x = self.x_in + 0.03
        md = MeshData()
        md.append(solid(abox(-x, x, self.y_back - 0.05, self.y_fw + 0.04, self.z_floor - 0.04, self.z_floor,
                             {"+z": K_I_CARPET, "*": K_I_BLACK})))
        # Toe board up to the dash.
        md.append(solid(abox(-x, x, self.y_fw, self.y_fw + 0.05, self.z_floor - 0.02, self.z_dash - 0.30,
                             {"-y": K_I_CARPET, "*": K_I_BLACK})))
        return md

    # --- door cards
    def _doors(self):
        md = MeshData()
        y0, y1 = self.y_back - 0.04, self.y_fw + 0.06
        ys = np.linspace(y0, y1, 7)
        for side in (-1.0, 1.0):
            secs = []
            for y in ys:
                xd = self.door_x(y)
                zt = self.sill_z(y)
                xi, xo = xd - 0.035, xd + 0.012
                secs.append([(side * xi, y, self.z_floor - 0.02), (side * xi, y, zt),
                             (side * xo, y, zt), (side * xo, y, self.z_floor - 0.02)])

            def kind(i, j):
                return K_I_DOOR if j == 0 else K_I_TRIM if j == 1 else K_I_BLACK
            md.append(solid(loft(secs, kind, (K_I_TRIM, K_I_TRIM))))
            # Armrest.
            ya, yb = self.hip[1] - 0.15, self.hip[1] + 0.32
            xa = self.door_x(self.hip[1]) - 0.035
            za = self.hip[2] + 0.12
            md.append(solid(abox(side * xa, side * (xa - 0.065), ya, yb, za, za + 0.045,
                                 {"+z": K_I_TRIM, "*": K_I_TRIM})))
        return md

    # --- seats
    def _seat(self, x, hip, width, bucket=False, comfort=False):
        md = MeshData()
        I = self.i
        z_cush = hip[2] - 0.03
        y_front = hip[1] + 0.34
        y_rear = hip[1] - 0.10
        hw = width / 2
        bol = 0.075 if not comfort else 0.05
        # Cushion: centre and bolsters.
        md.append(solid(obox((x, 0, 0), (1, 0, 0), (0, 1, 0), (0, 0, 1), (-hw + bol, hw - bol), (y_rear, y_front),
                             (self.z_floor + 0.06, z_cush), {"+z": K_I_SEAT_INSERT, "*": K_I_SEAT})))
        for sgn in (-1, 1):
            xa, xb = sgn * (hw - bol), sgn * hw
            md.append(solid(abox(x + min(xa, xb), x + max(xa, xb), y_rear, y_front - 0.03,
                                 self.z_floor + 0.06, z_cush + (0.035 if not comfort else 0.015), K_I_SEAT)))
        # Backrest, reclined.
        rec = math.radians(22 if not bucket else 18)
        up = V(0, -math.sin(rec), math.cos(rec))
        fwd = V(0, math.cos(rec), math.sin(rec))
        base = V(x, y_rear + 0.02, z_cush - 0.02)
        h = 0.62 if not bucket else 0.80
        md.append(solid(obox(base, (1, 0, 0), up, fwd, (-hw + bol, hw - bol), (0.0, h * (0.92 if not bucket else 1.0)),
                             (-0.11, 0.0), {"+z": K_I_SEAT_INSERT, "*": K_I_SEAT})))
        side_h = h * (0.75 if not bucket else 1.0)
        for sgn in (-1, 1):
            xa, xb = sgn * (hw - bol), sgn * hw
            md.append(solid(obox(base, (1, 0, 0), up, fwd, (min(xa, xb), max(xa, xb)), (0.0, side_h),
                                 (-0.11, 0.05 if not comfort else 0.025), K_I_SEAT)))
        if not bucket:
            # Headrest.
            md.append(solid(obox(base, (1, 0, 0), up, fwd, (-0.13, 0.13), (h + 0.04, h + 0.24), (-0.09, -0.01),
                                 {"+z": K_I_SEAT_INSERT, "*": K_I_SEAT})))
        return md

    def _seats(self):
        I = self.i
        md = MeshData()
        bucket = I["seat_type"] == "bucket"
        comfort = I["seat_type"] == "comfort"
        width = min(0.54, self.x_in - 0.05) if not bucket else 0.50
        md.append(self._seat(self.eye[0], self.hip, width, bucket, comfort))
        if I["passenger_seat"]:
            md.append(self._seat(-self.eye[0], V(-self.eye[0], self.hip[1], self.hip[2]), width, bucket, comfort))
        if self.rear_hip is not None:
            rh = self.rear_hip
            roof = self.cs.f_roof(rh[1] - 0.2)
            x = self.x_in - 0.06
            md.append(solid(abox(-x, x, rh[1] - 0.12, rh[1] + 0.38, self.z_floor, rh[2],
                                 {"+z": K_I_SEAT_INSERT, "*": K_I_SEAT})))
            rec = math.radians(26)
            up = V(0, -math.sin(rec), math.cos(rec))
            fwd = V(0, math.cos(rec), math.sin(rec))
            h = min(0.60, (roof - 0.12 - rh[2]) / math.cos(rec))
            if h > 0.2:
                md.append(solid(obox(V(0, rh[1] - 0.10, rh[2] - 0.02), (1, 0, 0), up, fwd, (-x, x), (0.0, h),
                                     (-0.12, 0.0), {"+z": K_I_SEAT_INSERT, "*": K_I_SEAT})))
        return md

    # --- console
    def _console(self):
        md = MeshData()
        zf = self.z_floor
        y_front = self.y_dash + 0.30
        # Transmission tunnel and centre console between the seats.
        md.append(solid(abox(-0.11, 0.11, self.hip[1] - 0.25, self.y_fw, zf - 0.01, zf + 0.17,
                             {"+z": K_I_TRIM, "*": K_I_TRIM})))
        md.append(solid(abox(-0.085, 0.085, self.hip[1] - 0.20, self.hip[1] + 0.22, zf + 0.17, zf + 0.25,
                             K_I_TRIM)))
        # Centre stack under the dash: radio and switches on its face.
        top = self.z_dash - 0.06
        stack = obox(V(0, self.y_dash + 0.07, zf + 0.15), (1, 0, 0), (0, 0, 1), (0, 1, 0),
                     (-0.12, 0.12), (0.0, top - zf - 0.15), (-0.015, 0.30), {"-z": K_I_CONSOLE, "*": K_I_TRIM})
        md.append(solid(stack))
        # Gear lever and knob.
        base = V(0, self.hip[1] + 0.36, zf + 0.17)
        top_p = V(0, self.hip[1] + 0.31, zf + 0.39)
        md.append(tube(base, top_p, 0.009, K_I_METAL))
        md.append(solid(abox(-0.022, 0.022, top_p[1] - 0.022, top_p[1] + 0.022, top_p[2] - 0.01, top_p[2] + 0.035,
                             K_I_KNOB)))
        md.append(solid(abox(-0.05, 0.05, base[1] - 0.06, base[1] + 0.06, zf + 0.17, zf + 0.20, K_I_BLACK)))
        # Handbrake.
        hb0 = V(-self.sd * 0.0, self.hip[1] + 0.05, zf + 0.25)
        md.append(tube(hb0, hb0 + V(0, 0.22, 0.08), 0.016, K_I_BLACK))
        return md

    def _column(self):
        # Column shroud from the hub into the dash (it doesn't turn).
        a = self.hub + self.axis * 0.06
        b = self.hub + self.axis * 0.36
        md = MeshData()
        md.append(tube(a, b, 0.040, K_I_DASH_FACE, sides=8))
        # Stalks (indicators, wipers).
        for sgn in (-1, 1):
            p0 = self.hub + self.axis * 0.10
            p1 = p0 + V(sgn * 0.13, -0.02, 0.01)
            md.append(tube(p0, p1, 0.007, K_I_BLACK, sides=4))
        return md

    def _pedals(self):
        md = MeshData()
        x = self.eye[0]
        y = self.y_fw - 0.10
        zf = self.z_floor
        for dx, w in ((-0.13, 0.05), (-0.03, 0.06), (0.09, 0.04)):
            md.append(solid(abox(x + dx - w / 2, x + dx + w / 2, y - 0.015, y + 0.005, zf + 0.05, zf + 0.15, K_I_METAL)))
        return md

    # --- greenhouse inside: headliner, pillars, visors
    def _headliner(self):
        cs = self.cs
        rows = [pts for tag, pts in cs.cabin if tag in ("B", "M", "C")]
        md = MeshData()
        drop = 0.025
        kind = K_I_PAINT if self.i["stripped"] else K_I_HEADLINER
        grid = []
        for pts in rows:
            ring = []
            # rail (k1) .. centre (k4), then mirrored
            half = [np.array(p) for p in pts[1:]]
            half = [V(p[0] - 0.02 * np.sign(p[0]), p[1], p[2] - drop) for p in half]
            ring = half + [V(-p[0], p[1], p[2]) for p in reversed(half[:-1])]
            grid.append([md.v(p) for p in ring])
        for i in range(len(grid) - 1):
            for j in range(len(grid[i]) - 1):
                md.quad_or_tri(grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j], kind)
        out = facing(md, V(0, (cs.y_header + cs.y_rr) / 2, self.z_floor))
        # Visors folded up against the headliner, and the header rail above the screen.
        for side in (-1, 1):
            xa, xb = side * 0.10, side * (cs.f_roof_hw(self.y_header) - 0.06)
            z = cs.f_roof(self.y_header - 0.1) - drop - 0.012
            out.append(solid(abox(min(xa, xb), max(xa, xb), self.y_header - 0.19, self.y_header - 0.03,
                                  z - 0.018, z, K_I_TRIM if not self.i["stripped"] else K_I_BLACK)))
        return out

    def _pillars(self):
        """A-pillar trim on the inside of the windscreen pillars (the body's are one-sided)."""
        cs = self.cs
        rows = dict((tag, pts) for tag, pts in cs.cabin)
        A, B = rows["A"], rows["B"]
        md = MeshData()
        for side in (-1.0, 1.0):
            def m(p):
                return V(side * p[0], p[1], p[2])
            # Outer edge: glass-belt corner to rail; inner edge: into the windscreen a little.
            o0, o1 = m(A[1]), m(B[1])
            i0, i1 = m(A[2]), m(B[2])
            i0 = i0 + (i0 - o0) * 0.25
            i1 = i1 + (i1 - o1) * 0.25
            pts = [o0, o1, i1, i0]
            n = unit(np.cross(o1 - o0, i0 - o0))
            if np.dot(n, V(0, self.eye[1], self.eye[2]) - o0) > 0:
                n = -n          # n points out of the car
            front = [p - n * 0.018 for p in pts]
            back = [p - n * 0.004 for p in pts]
            md.append(solid(loft([back, front], K_I_TRIM if not self.i["stripped"] else K_I_PAINT,
                                 (K_I_TRIM, K_I_TRIM))))
        return md

    def _mirror(self):
        md = MeshData()
        y = self.y_header - 0.07
        z_roof = self.cs.f_roof(y) - 0.025
        zc = z_roof - 0.085
        w, h = 0.24, 0.06
        # Angled to show the driver the rear window.
        yaw = math.atan2(-self.eye[0], 1.0) * 0.5
        ax = V(math.cos(yaw), math.sin(yaw), 0)
        az = V(-math.sin(yaw), math.cos(yaw), 0)   # away from the driver
        md.append(solid(obox(V(0, y, zc), ax, (0, 0, 1), az, (-w / 2, w / 2), (-h / 2, h / 2), (-0.004, 0.025),
                             {"-z": K_I_MIRROR_GLASS, "*": K_I_MIRROR})))
        md.append(tube(V(0, y + 0.012, zc + h / 2 - 0.005), V(0, y + 0.03, z_roof + 0.01), 0.008, K_I_MIRROR, sides=4))
        self.mirror = dict(centre=V(0, y, zc) - az * 0.005, normal=-az, up=V(0, 0, 1), w=w - 0.012, h=h - 0.012)
        return md

    def _bulkhead(self):
        """Back wall of the cabin (behind the seats, or behind the rear bench)."""
        x = self.x_in + 0.03
        y = self.y_back - 0.05
        top = self.sill_z(y) + (0.0 if self.rear_hip is None else 0.04)
        kind = K_I_PAINT if self.i["stripped"] else K_I_TRIM
        return solid(abox(-x, x, y - 0.03, y, self.z_floor - 0.03, top, {"+y": kind, "+z": K_I_TRIM, "*": K_I_BLACK}))

    def _extras(self):
        I = self.i
        md = MeshData()
        if I["cage"] is not None:
            md.append(self._cage())
        if I["extinguisher"]:
            p = V(-self.eye[0] * 0.8, self.hip[1] + 0.12, self.z_floor + 0.07)
            md.append(tube(p, p + V(0, 0.30, 0), 0.055, K_I_PAINT, sides=8))
        return md

    def _cage(self):
        md = MeshData()
        cs = self.cs
        r = 0.022
        k = K_I_CAGE
        y_hoop = self.hip[1] - 0.42
        roof_h = cs.f_roof(y_hoop) - 0.07
        xw = self.x_in - 0.05
        # Main hoop behind the seats, and its diagonal.
        a, b = V(-xw, y_hoop, self.z_floor), V(-xw + 0.04, y_hoop, roof_h)
        c, d = V(xw - 0.04, y_hoop, roof_h), V(xw, y_hoop, self.z_floor)
        for p0, p1 in ((a, b), (b, c), (c, d), (a, c)):
            md.append(tube(p0, p1, r, k))
        # A-pillar bars, following the pillar trim, and roof bars back to the hoop.
        rows = dict((tag, pts) for tag, pts in cs.cabin)
        A, B = rows["A"], rows["B"]
        for side in (-1.0, 1.0):
            base = V(side * (abs(A[2][0]) - 0.07), A[2][1] - 0.05, self.z_dash - 0.05)
            top = V(side * (abs(B[1][0]) - 0.08), B[1][1] - 0.12, B[1][2] - 0.02)  # header corner
            hoop = b if side < 0 else c
            md.append(tube(base, top, r, k))
            md.append(tube(top, hoop, r, k))
            # Door bar.
            md.append(tube(V(side * xw, self.y_fw - 0.05, self.z_floor + 0.20),
                           V(side * xw, y_hoop, self.z_floor + 0.30), r, k))
        # Cross bar over the screen, tucked up against the roof.
        md.append(tube(V(-abs(B[1][0]) + 0.08, B[1][1] - 0.12, B[1][2] - 0.02),
                       V(abs(B[1][0]) - 0.08, B[1][1] - 0.12, B[1][2] - 0.02), r, k))
        return md

    # ------------------------------------------------------------ steering wheel
    def build_steering_wheel(self):
        """The wheel about its hub (positions relative to the hub, car-frame axes)."""
        I = self.i
        R = self.wheel_r
        a, up = self.axis, self.wheel_up
        # a points away from the driver, so the driver's right in the wheel plane is a x up.
        rt = unit(np.cross(a, up))
        md = MeshData()
        rr = 0.016 if I["wheel_spokes"] != 2 else 0.017
        if I["layout"] == "race":
            rr = 0.019
        seg, sides = 20, 6
        rings = []
        for i in range(seg):
            th = 2 * math.pi * i / seg
            c = math.cos(th) * up + math.sin(th) * rt
            ring = []
            for j in range(sides):
                ph = 2 * math.pi * j / sides
                ring.append(R * c + rr * (math.cos(ph) * c + math.sin(ph) * a))
            rings.append(ring)
        ids = [[md.v(p) for p in ring] for ring in rings]
        for i in range(seg):
            i2 = (i + 1) % seg
            for j in range(sides):
                j2 = (j + 1) % sides
                md.quad_or_tri(ids[i][j], ids[i][j2], ids[i2][j2], ids[i2][j], K_I_WHEEL_RIM)
        if signed_volume(md) < 0:
            md = flipped(md)
        # Hub.
        hub_r = 0.065 if I["layout"] != "race" else 0.04
        hub_rings = []
        for depth in (-0.035, 0.02):
            hub_rings.append([a * (-depth) + hub_r * (math.cos(2 * math.pi * k / 10) * up +
                                                      math.sin(2 * math.pi * k / 10) * rt) for k in range(10)])
        md.append(solid(loft(hub_rings, K_I_SPOKE, (K_I_SPOKE, K_I_WHEEL_HUB))))
        # Spokes.
        n = I["wheel_spokes"]
        if n == 2:
            angles = [100, 260]
        elif n == 4:
            angles = [60, 120, 240, 300]
        else:
            angles = [90, 270, 180]
        for deg in angles:
            th = math.radians(deg)
            d = unit(math.cos(th) * up + math.sin(th) * rt)
            side = unit(np.cross(d, a))
            w = 0.022 if n != 2 else 0.03
            md.append(solid(obox(V(0, 0, 0), d, side, -a, (hub_r - 0.01, R - 0.004), (-w, w), (-0.006, 0.010),
                                 {"+z": K_I_SPOKE, "*": K_I_SPOKE})))
        return md

    # ------------------------------------------------------------ metadata
    def metadata(self):
        I = self.i
        gauges = []
        for g in self.gauges:
            gauges.append(dict(kind=g["kind"], centre=to_unity(self.gauge_centre(g)), normal=to_unity(self.cn),
                               up=to_unity(self.cu), radius=round(g["r"], 4), min=g["min"], max=g["max"],
                               angleMin=g["a0"], angleMax=g["a1"], needle=_color(I["needle"])))
        data = dict(
            id=self.s["id"], rhd=bool(I["rhd"]), eye=to_unity(self.eye), pitch=I["pitch"], fov=I["fov"],
            steeringHub=to_unity(self.hub), steeringAxis=to_unity(self.axis), steeringRatio=I["steer_ratio"],
            gauges=gauges,
            mirrorCentre=to_unity(self.mirror["centre"]), mirrorNormal=to_unity(self.mirror["normal"]),
            mirrorSize={"x": round(self.mirror["w"], 4), "y": round(self.mirror["h"], 4)},
            doorMirrors=self._door_mirrors(),
            shiftLight=bool(I["shift_light"]),
            shiftLightCentre=to_unity(self.cframe(0.0, self.cl_y[1] - 0.010, 0.004)),
            shiftLightRpm=float(I["redline"]) - 300.0,
        )
        return data

    def _door_mirrors(self):
        """Door mirror glass, left then right, facing back towards the driver (Unity space)."""
        m = getattr(self.cs, "door_mirror", None)
        if not m:
            return []
        out = []
        for side in (-1, 1):
            c = m["centre"]
            out.append(dict(centre=to_unity(V(side * c[0], c[1] - 0.002, c[2])), normal=to_unity(V(0, -1, 0)),
                            size={"x": round(m["w"], 4), "y": round(m["h"], 4)}))
        return out


def _color(c):
    return {"r": round(c[0], 4), "g": round(c[1], 4), "b": round(c[2], 4), "a": 1.0}
