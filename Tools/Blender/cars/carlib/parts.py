"""Separate parts: wheels, mirrors, wing, exhausts, hood scoop (pure Python)."""
import math

from .shape import (K_BLACK, K_EXHAUST, K_MIRROR, K_MIRROR_GLASS, K_RIM, K_RIM_INNER, K_TOP,
                    K_TREAD, K_TYRE_INNER, K_TYRE_WALL, K_WING, MeshData)


# ---------------------------------------------------------------- generic helpers
def loft_rings(md, rings, kinds, closed=True):
    """rings: list of lists of vertex positions (same length); kinds: per band."""
    ids = [[md.v(p) for p in ring] for ring in rings]
    n = len(rings[0])
    for i in range(len(rings) - 1):
        for j in range(n if closed else n - 1):
            j2 = (j + 1) % n
            md.quad_or_tri(ids[i][j], ids[i][j2], ids[i + 1][j2], ids[i + 1][j], kinds[i])
    return ids


def box(md, x0, x1, y0, y1, z0, z1, kind, faces="all", taper_front=None):
    """Axis-aligned box. taper_front=(sx, sz) shrinks the +y face."""
    cx, cz = (x0 + x1) / 2, (z0 + z1) / 2

    def p(x, y, z, front):
        if front and taper_front:
            x = cx + (x - cx) * taper_front[0]
            z = cz + (z - cz) * taper_front[1]
        return (x, y, z)
    v = {}
    for xi, x in enumerate((x0, x1)):
        for yi, y in enumerate((y0, y1)):
            for zi, z in enumerate((z0, z1)):
                v[(xi, yi, zi)] = md.v(p(x, y, z, yi == 1))
    quads = {
        "-x": [(0, 0, 0), (0, 0, 1), (0, 1, 1), (0, 1, 0)],
        "+x": [(1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1)],
        "-y": [(0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1)],
        "+y": [(0, 1, 0), (0, 1, 1), (1, 1, 1), (1, 1, 0)],
        "-z": [(0, 0, 0), (0, 1, 0), (1, 1, 0), (1, 0, 0)],
        "+z": [(0, 0, 1), (1, 0, 1), (1, 1, 1), (0, 1, 1)],
    }
    out = {}
    for key, q in quads.items():
        if faces != "all" and key not in faces:
            continue
        k = kind[key] if isinstance(kind, dict) else kind
        md.f([v[c] for c in q], k)
        out[key] = len(md.faces) - 1
    return out


def mirror_x(md):
    """Returns a copy of md mirrored across x=0 (winding flipped)."""
    out = MeshData()
    for x, y, z in md.verts:
        out.verts.append((-x, y, z))
    for idx, kind in md.faces:
        out.faces.append((tuple(reversed(idx)), kind))
    return out


# ---------------------------------------------------------------- wheel
def build_wheel(radius, width, rim_frac, segments=16):
    """Wheel in its own frame: axle along +x (outer face at +x), centre at origin."""
    md = MeshData()
    r = radius
    rr = radius * rim_frac
    h = width / 2.0
    dish = min(0.035, width * 0.16)
    face_x = h * 0.88 - dish
    profile = [
        # (x, radius, kind of band to next ring)
        (-h * 0.55, 0.0, K_TYRE_INNER),
        (-h * 0.80, rr * 0.92, K_TYRE_INNER),
        (-h * 0.97, rr + 0.02, K_TYRE_WALL),
        (-h, r - 0.03, K_TYRE_WALL),
        (-h * 0.93, r, K_TREAD),
        (h * 0.93, r, K_TYRE_WALL),
        (h, r - 0.03, K_TYRE_WALL),
        (h * 0.96, rr + 0.016, K_RIM),
        (h * 0.90, rr, K_RIM),
        (face_x + 0.006, rr * 0.95, K_RIM),
        (face_x, rr * 0.90, K_RIM),
        (face_x + 0.012, rr * 0.30, K_RIM),
        (face_x + 0.022, 0.0, None),
    ]
    rings = []
    kinds = []
    for x, rad, kind in profile:
        ring = []
        for i in range(segments):
            a = 2 * math.pi * (i + 0.5) / segments
            ring.append((x, rad * math.cos(a), rad * math.sin(a)))
        rings.append(ring)
        if kind is not None:
            kinds.append(kind)
    # winding: ring order goes -x -> +x, angle increases about +x
    ids = [[md.v(p) for p in ring] for ring in rings]
    for i in range(len(rings) - 1):
        for j in range(segments):
            j2 = (j + 1) % segments
            md.quad_or_tri(ids[i][j], ids[i][j2], ids[i + 1][j2], ids[i + 1][j], kinds[i])
    return md


# ---------------------------------------------------------------- mirrors
def build_mirrors(shape):
    """Door mirrors: a housing whose inner end narrows into a stalk on the window corner."""
    s = shape.s
    style = s["mirrors"]
    if style == "none":
        return MeshData()
    md = MeshData()
    y_m = shape.y_cowl - 0.15 + s["mirror_dy"]
    W = shape.W(y_m)
    zb = shape.belt(y_m) + s["sh_h"]
    x_in = shape.top_xs(y_m)[2] - 0.015
    if style == "race":
        h_out, d_out, reach, z0 = 0.065, 0.10, 0.10, zb + 0.07
    else:
        h_out, d_out, reach, z0 = 0.095, 0.085, 0.12, zb + 0.045
    x_out = W + reach
    x_mid = W - 0.01
    # outer housing (x_mid..x_out) with a slightly tapered nose
    pts = {}
    for xi, x in enumerate((x_mid, x_out)):
        for yi, y in enumerate((y_m - d_out / 2, y_m + d_out / 2)):
            for zi, z in enumerate((z0, z0 + h_out)):
                yy = y
                zz = z
                if yi == 1:  # front face smaller
                    zz = z0 + h_out / 2 + (z - (z0 + h_out / 2)) * 0.72
                if xi == 0:  # inner end narrower
                    zz = z0 + h_out / 2 + (zz - (z0 + h_out / 2)) * 0.8
                pts[(xi, yi, zi)] = md.v((x, yy, zz))
    quads = {
        "+x": ([(1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1)], K_MIRROR),
        "-y": ([(0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1)], K_MIRROR_GLASS),
        "+y": ([(0, 1, 0), (0, 1, 1), (1, 1, 1), (1, 1, 0)], K_MIRROR),
        "-z": ([(0, 0, 0), (0, 1, 0), (1, 1, 0), (1, 0, 0)], K_MIRROR),
        "+z": ([(0, 0, 1), (1, 0, 1), (1, 1, 1), (0, 1, 1)], K_MIRROR),
    }
    for key, (q, kind) in quads.items():
        md.f([pts[c] for c in q], kind)
    # The glass (the -y face) for the live mirrors in the game: centre, width and height of the
    # right-hand one; the left is its mirror image. The face narrows towards the car, so use its
    # average height, and keep a little frame showing round the edge.
    h_glass = h_out * (1.0 + 0.8) / 2
    shape.door_mirror = dict(
        centre=((x_mid + x_out) / 2, y_m - d_out / 2, z0 + h_out / 2),
        w=(x_out - x_mid) - 0.014, h=h_glass - 0.012)
    # stalk from the window corner to the housing
    zc = z0 + h_out * 0.35
    box(md, x_in, x_mid + 0.005, y_m - 0.02, y_m + 0.025, zc - 0.018, zc + 0.018, K_MIRROR,
        faces=("+y", "-y", "+z", "-z"))
    out = MeshData()
    out.append(md)
    out.append(mirror_x(md))
    return out


# ---------------------------------------------------------------- roof rails / splitter
def build_roof_rails(shape):
    s = shape.s
    md = MeshData()
    if not s["roof_rails"]:
        return md
    y0 = shape.y_header - 0.12
    y1 = shape.y_rr + 0.08
    xr = min(shape.f_roof_hw(y0), shape.f_roof_hw(y1)) - 0.10
    for sx in (-1, 1):
        x = sx * xr
        z0 = shape.f_roof(y0) - 0.01
        z1 = shape.f_roof(y1) - 0.01
        zt = max(z0, z1) + 0.05
        box(md, x - 0.018, x + 0.018, y1, y0, min(z0, z1), zt, K_BLACK, faces=("-x", "+x", "+z", "-y", "+y"))
    return md


def build_splitter(shape):
    s = shape.s
    md = MeshData()
    d = s["splitter"]
    if not d:
        return md
    w = shape.W(shape.yF) * 0.98
    box(md, -w, w, shape.yF - 0.25, shape.yF + d, s["lip_z"] - 0.018, s["lip_z"] - 0.002, K_BLACK)
    return md


# ---------------------------------------------------------------- wing
def build_wing(shape):
    s = shape.s
    cfg = s["wing"]
    if not cfg:
        return MeshData()
    md = MeshData()
    chord = cfg.get("chord", 0.26)
    span = cfg.get("span", s["width"] - 0.16)
    h = cfg.get("h", 0.20)
    y_le = shape.yRA + cfg.get("dyr", -0.70)
    angle = math.radians(cfg.get("angle", 8.0))
    thick = cfg.get("thick", 0.035)
    deck_z = shape.top_z(0.0, y_le - chord / 2)
    base_z = deck_z + h
    # airfoil in (y, z), leading edge at y_le
    af = [(0.0, 0.0), (-0.12, 0.55), (-0.45, 0.60), (-1.0, 0.12), (-0.55, -0.18), (-0.15, -0.30)]
    pts = []
    for fy, fz in af:
        y = fy * chord
        z = fz * thick
        # tilt: trailing edge up
        yr = y * math.cos(angle) - z * math.sin(angle)
        zr = -y * math.sin(angle) + z * math.cos(angle)
        pts.append((y_le + yr, base_z + zr))
    xl, xr = -span / 2, span / 2
    left = [md.v((xl, y, z)) for y, z in pts]
    right = [md.v((xr, y, z)) for y, z in pts]
    n = len(pts)
    for j in range(n):
        j2 = (j + 1) % n
        md.f([left[j], left[j2], right[j2], right[j]], K_WING)
    md.f(list(reversed(left)), K_WING)
    md.f(right, K_WING)
    # uprights
    ux = cfg.get("uprights", 0.62) * span / 2
    for sx in (-1, 1):
        x = sx * ux
        ytop = y_le - chord * 0.35
        zt = base_z - thick * 0.2
        zb = shape.top_z(x, ytop) - 0.02
        box(md, x - 0.012, x + 0.012, ytop - chord * 0.35, ytop + chord * 0.1, zb, zt, K_BLACK,
            faces=("-x", "+x", "-y", "+y"))
    if cfg.get("endplates"):
        for sx in (-1, 1):
            x = sx * span / 2
            box(md, min(x, x + sx * 0.012), max(x, x + sx * 0.012), y_le - chord * 1.1, y_le + 0.02,
                base_z - 0.07, base_z + 0.05, K_WING)
    return md


# ---------------------------------------------------------------- exhaust
def build_exhausts(shape):
    s = shape.s
    cfg = s["exhaust"]
    md = MeshData()
    if not cfg or cfg.get("n", 0) == 0:
        return md
    r = cfg.get("r", 0.035)
    n = cfg.get("n", 1)
    side = cfg.get("side", "right")
    x0 = cfg.get("x", 0.45)
    xs = []
    if side == "both":
        xs = [x0, -x0]
    elif side == "centre":
        xs = [0.0]
    else:
        xs = [x0 if side == "right" else -x0]
    if n == 2 and side != "both":
        xs = [xs[0] - 0.05, xs[0] + 0.05] if xs[0] > 0 else [xs[0] + 0.05, xs[0] - 0.05]
    if n == 2 and side == "both":
        xs = [x0, -x0]
    if n == 4:
        xs = [x0 - 0.05, x0 + 0.05, -x0 + 0.05, -x0 - 0.05]
    z = cfg.get("z", s["tail_lip_z"] - 0.02)
    y_out = shape.yR - cfg.get("stick_out", 0.03)
    y_in = shape.yR + 0.18
    seg = 8
    for x in xs:
        rings = []
        for yy in (y_in, y_out):
            ring = []
            for i in range(seg):
                a = 2 * math.pi * (i + 0.5) / seg
                ring.append((x + r * math.cos(a), yy, z + r * math.sin(a)))
            rings.append(ring)
        ids = [[md.v(p) for p in ring] for ring in rings]
        for j in range(seg):
            j2 = (j + 1) % seg
            md.f([ids[0][j], ids[0][j2], ids[1][j2], ids[1][j]], K_EXHAUST)
        md.f(list(ids[1]), K_EXHAUST)
    return md


# ---------------------------------------------------------------- hood scoop
def build_scoop(shape):
    s = shape.s
    cfg = s["hood_scoop"]
    md = MeshData()
    if not cfg:
        return md
    w = cfg.get("w", 0.50) / 2
    l = cfg.get("l", 0.45)
    h = cfg.get("h", 0.06)
    yc = shape.yFA + cfg.get("dyf", -0.15)
    yf, yr = yc + l / 2, yc - l / 2
    z_f = shape.top_z(0.0, yf) - 0.01
    z_r = shape.top_z(0.0, yr) - 0.01
    # front mouth (vertical) + top slope + sides
    p = {
        "fl": md.v((-w, yf, z_f)), "fr": md.v((w, yf, z_f)),
        "ftl": md.v((-w * 0.95, yf - 0.02, z_f + h)), "ftr": md.v((w * 0.95, yf - 0.02, z_f + h)),
        "rl": md.v((-w * 0.8, yr, z_r)), "rr": md.v((w * 0.8, yr, z_r)),
    }
    md.f([p["fl"], p["ftl"], p["ftr"], p["fr"]], K_BLACK)
    md.f([p["ftl"], p["rl"], p["rr"], p["ftr"]], K_TOP)
    md.f([p["fr"], p["ftr"], p["rr"]], K_TOP)
    md.f([p["fl"], p["rl"], p["ftl"]], K_TOP)
    return md
