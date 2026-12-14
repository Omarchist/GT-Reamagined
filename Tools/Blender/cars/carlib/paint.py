"""Texture painter.

Every texel of the car's atlas is painted from the 3D point it maps to (plus the
face normal and face "kind"), so details such as lights, window frames, panel
lines, plates and liveries are described in car coordinates, not in UV space.
Pure numpy: runs inside Blender's bundled Python.
"""
import math

import numpy as np

from . import font
from .shape import (K_BACKLIGHT, K_BLACK, K_EXHAUST, K_FASCIA_F, K_FASCIA_R, K_MIRROR,
                    K_MIRROR_GLASS, K_NOSE, K_PILLAR, K_RIM, K_ROOF, K_SIDE, K_SIDEGLASS,
                    K_TAILPANEL, K_TOP, K_TREAD, K_TYRE_INNER, K_TYRE_WALL, K_UNDER, K_WELL,
                    K_WINDSHIELD, K_WING)

GLASS = np.array([0.10, 0.12, 0.15])
SEAL = np.array([0.035, 0.035, 0.04])
CHROME = np.array([0.78, 0.79, 0.80])
RED_LAMP = np.array([0.78, 0.06, 0.05])
AMBER = np.array([0.98, 0.55, 0.08])
LENS = np.array([0.82, 0.85, 0.88])


# ---------------------------------------------------------------- 2D signed distances
def sd_box(px, py, cx, cy, hx, hy, r=0.0):
    qx = np.abs(px - cx) - hx + r
    qy = np.abs(py - cy) - hy + r
    outside = np.sqrt(np.maximum(qx, 0.0) ** 2 + np.maximum(qy, 0.0) ** 2)
    inside = np.minimum(np.maximum(qx, qy), 0.0)
    return outside + inside - r


def sd_circle(px, py, cx, cy, r):
    return np.hypot(px - cx, py - cy) - r


def point_in_poly(px, py, poly):
    inside = np.zeros(px.shape, dtype=bool)
    n = len(poly)
    for i in range(n):
        x1, y1 = poly[i]
        x2, y2 = poly[(i + 1) % n]
        cond = (y1 > py) != (y2 > py)
        xint = (x2 - x1) * (py - y1) / ((y2 - y1) if abs(y2 - y1) > 1e-12 else 1e-12) + x1
        inside ^= cond & (px < xint)
    return inside


def dist_to_poly(px, py, poly):
    d = np.full(px.shape, np.inf)
    n = len(poly)
    for i in range(n):
        x1, y1 = poly[i]
        x2, y2 = poly[(i + 1) % n]
        dx, dy = x2 - x1, y2 - y1
        L2 = dx * dx + dy * dy
        if L2 < 1e-12:
            continue
        t = np.clip(((px - x1) * dx + (py - y1) * dy) / L2, 0.0, 1.0)
        d = np.minimum(d, np.hypot(px - (x1 + t * dx), py - (y1 + t * dy)))
    return d


def sd_poly(px, py, poly):
    d = dist_to_poly(px, py, poly)
    return np.where(point_in_poly(px, py, poly), -d, d)


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


# ---------------------------------------------------------------- rasteriser
def rasterize(tri_uv, size):
    """Returns (tri index, pixel row, pixel col, barycentrics) for texel centres inside triangles."""
    out_t, out_r, out_c, out_b = [], [], [], []
    for t in range(tri_uv.shape[0]):
        uv = tri_uv[t] * size
        x0, y0 = uv[0]
        x1, y1 = uv[1]
        x2, y2 = uv[2]
        det = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
        if abs(det) < 1e-9:
            continue
        cmin = max(int(math.floor(min(x0, x1, x2))) - 1, 0)
        cmax = min(int(math.ceil(max(x0, x1, x2))) + 1, size - 1)
        rmin = max(int(math.floor(min(y0, y1, y2))) - 1, 0)
        rmax = min(int(math.ceil(max(y0, y1, y2))) + 1, size - 1)
        cols = np.arange(cmin, cmax + 1)
        rows = np.arange(rmin, rmax + 1)
        C, R = np.meshgrid(cols, rows)
        X = C + 0.5
        Y = R + 0.5
        l0 = ((y1 - y2) * (X - x2) + (x2 - x1) * (Y - y2)) / det
        l1 = ((y2 - y0) * (X - x2) + (x0 - x2) * (Y - y2)) / det
        l2 = 1.0 - l0 - l1
        eps = -1e-4
        m = (l0 >= eps) & (l1 >= eps) & (l2 >= eps)
        if not m.any():
            continue
        n = int(m.sum())
        out_t.append(np.full(n, t))
        out_r.append(R[m])
        out_c.append(C[m])
        out_b.append(np.stack([l0[m], l1[m], l2[m]], axis=1))
    if not out_t:
        return (np.zeros(0, int),) * 3 + (np.zeros((0, 3)),)
    return np.concatenate(out_t), np.concatenate(out_r), np.concatenate(out_c), np.concatenate(out_b)


def dilate(img, filled, iterations=6):
    img = img.copy()
    filled = filled.copy()
    for _ in range(iterations):
        acc = np.zeros_like(img)
        cnt = np.zeros(filled.shape, dtype=float)
        for dr, dc in ((1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1)):
            sh_f = np.roll(np.roll(filled, dr, axis=0), dc, axis=1)
            sh_i = np.roll(np.roll(img, dr, axis=0), dc, axis=1)
            acc += sh_i * sh_f[..., None]
            cnt += sh_f
        grow = (~filled) & (cnt > 0)
        img[grow] = acc[grow] / cnt[grow][:, None]
        filled = filled | grow
    return img, filled


# ---------------------------------------------------------------- painter
class Painter:
    def __init__(self, spec, shape):
        self.s = spec
        self.sh = shape
        self.rng = np.random.default_rng(abs(hash(spec["id"])) % (2 ** 32))
        self._regions()

    # ---------------------------------------------------- regions from the geometry
    def _regions(self):
        sh = self.sh
        rows = sh.cabin
        self.band_lower = [(p[0][1], p[0][2]) for _, p in rows]   # (y, z) along the belt
        self.band_upper = [(p[1][1], p[1][2]) for _, p in rows]   # (y, z) along the rail
        self.band_poly = self.band_lower + list(reversed(self.band_upper))

        def panel(i0, i1):
            a, b = rows[i0][1], rows[i1][1]
            pts3 = [a[2], a[3], a[4], (-a[3][0], a[3][1], a[3][2]), (-a[2][0], a[2][1], a[2][2]),
                    (-b[2][0], b[2][1], b[2][2]), (-b[3][0], b[3][1], b[3][2]), b[4], b[3], b[2]]
            base = np.array(a[4])
            top = np.array(b[4])
            e2 = top - base
            e2 /= np.linalg.norm(e2)
            poly = [(p[0], float(np.dot(np.array(p) - base, e2))) for p in pts3]
            return dict(origin=base, e2=e2, poly=poly, length=float(np.dot(top - base, e2)))
        self.windshield = panel(0, 1)
        self.backlight = panel(len(rows) - 2, len(rows) - 1)

    def band_floor(self, y):
        pts = sorted(self.band_lower)
        ys = np.array([p[0] for p in pts])
        zs = np.array([p[1] for p in pts])
        return np.interp(y, ys, zs)

    def band_ceiling(self, y):
        pts = sorted(self.band_upper)
        ys = np.array([p[0] for p in pts])
        zs = np.array([p[1] for p in pts])
        return np.interp(y, ys, zs)

    # ---------------------------------------------------- main entry
    def paint(self, P, N, kind, part, texel):
        """P, N: (n,3) arrays; kind, part: (n,) ints; texel: (n,) texel size in metres."""
        col = np.zeros((P.shape[0], 3))
        # Lamp mask, same layout as the paint: R = headlamps, G = tail lamps. Unity lights
        # them up at night and when braking (see docs/WEATHER.md).
        self.glow = np.zeros((P.shape[0], 3))
        body = part == 0
        if body.any():
            col[body] = self.paint_body(P[body], N[body], kind[body], texel[body])
            self.glow[body] = self._glow
        wh = part == 1
        if wh.any():
            col[wh] = self.paint_wheel(P[wh], N[wh], kind[wh], texel[wh])
        return col

    # ---------------------------------------------------- body
    def paint_body(self, P, N, kind, texel):
        s, sh = self.s, self.sh
        n = P.shape[0]
        x, y, z = P[:, 0], P[:, 1], P[:, 2]
        ax = np.abs(x)
        nx, ny, nz = N[:, 0], N[:, 1], N[:, 2]
        lw = np.maximum(texel * 0.55, 0.004)   # panel line half width
        paint = np.array(s["paint"], dtype=float)
        col = np.tile(paint, (n, 1))
        self._glow = np.zeros((n, 3))

        def K(*ks):
            m = np.zeros(n, dtype=bool)
            for k in ks:
                m |= kind == k
            return m

        painted = K(K_SIDE, K_TOP, K_NOSE, K_FASCIA_F, K_TAILPANEL, K_FASCIA_R, K_PILLAR, K_ROOF,
                    K_MIRROR, K_SIDEGLASS)

        # ---------------- two-tone and bumpers
        if s["paint2"] is not None and s["two_tone"] == "lower":
            zline = sh.f_low(y) + 0.06 + 0.0 * y
            m = painted & (z < zline)
            col[m] = s["paint2"]
            m = painted & (np.abs(z - zline) < lw * 0.9) & (np.abs(nz) < 0.7)
            col[m] = s["stripe_color"]
        if s["paint2"] is not None and s["two_tone"] == "roof":
            m = K(K_ROOF)
            col[m] = s["paint2"]
        if s["bumper_color"] is not None:
            bc = np.array(s["bumper_color"], dtype=float)
            fb = (y > sh.yFA + sh.Ra * 0.9) & (z < s["bumper_top_z"] + 0.005) & painted
            rb = (y < sh.yRA - sh.Ra * 0.9) & (z < s["tail_btop_z"] + 0.005) & painted
            col[fb | rb | K(K_FASCIA_F, K_FASCIA_R)] = bc

        # ---------------- stripes / livery graphics
        self._livery(col, P, N, kind, painted, lw)

        # ---------------- dark parts
        col[K(K_UNDER)] = (0.06, 0.06, 0.065)
        col[K(K_WELL)] = (0.03, 0.03, 0.035)
        col[K(K_BLACK)] = s["trim_color"]
        m = K(K_MIRROR_GLASS)
        col[m] = (0.55, 0.60, 0.66)
        if s["mirrors"] == "race":
            col[K(K_MIRROR)] = s["trim_color"] if s["pillar_color"] == "black" else col[K(K_MIRROR)]
        m = K(K_WING)
        if s["wing"] and s["wing"].get("color") == "black":
            col[m] = s["trim_color"]
        m = K(K_EXHAUST)
        if m.any():
            end = m & (ny < -0.7)
            col[m] = CHROME * 0.85
            cx = s["exhaust"].get("x", 0.45)
            rr = s["exhaust"].get("r", 0.035)
            ez = s["exhaust"].get("z", s["tail_lip_z"] - 0.02)
            inner = end & (np.hypot(np.minimum(np.abs(ax - cx), np.abs(ax - cx + 0.05)), z - ez) < rr * 0.72)
            col[end] = CHROME * 0.6
            col[inner] = (0.03, 0.03, 0.03)

        # ---------------- glass
        self._glass(col, P, N, kind, lw)

        # ---------------- panel lines and small details
        self._panel_lines(col, P, N, kind, painted, lw)

        # ---------------- lights, grille, plates
        self._front(col, P, N, kind, lw)
        self._rear(col, P, N, kind, lw)

        # ---------------- baked shading
        shade = np.ones(n)
        side = K(K_SIDE, K_FASCIA_F, K_FASCIA_R)
        zs = sh.f_sill(y) if False else np.interp(y, [sh.yR, sh.yRA, sh.yFA, sh.yF],
                                                   [s["tail_lip_z"], s["sill_z"], s["sill_z"], s["lip_z"]])
        zb = np.interp(y, [sh.yR, sh.yRA, sh.yFA, sh.yF],
                       [s["belt_tail"], s["belt_rw"], s["belt_fw"], s["belt_front"]])
        shade[side] *= 0.80 + 0.20 * smoothstep(zs[side], zb[side], z[side])
        for yw in (sh.yFA, sh.yRA):
            d = np.hypot(y - yw, z - sh.zc) - sh.Ra
            m = side & (d > 0) & (d < 0.07)
            shade[m] *= 0.80 + 0.20 * (d[m] / 0.07)
        top = K(K_TOP, K_ROOF)
        shade[top] *= 1.04
        under = K(K_UNDER, K_WELL)
        shade[under] *= 1.0
        col *= shade[:, None]
        # paint grain
        painted_now = painted & ~K(K_SIDEGLASS)
        grain = 1.0 + (self.rng.random(n) - 0.5) * 0.018
        col[painted_now] *= grain[painted_now, None]
        return np.clip(col, 0.0, 1.0)

    # ---------------------------------------------------- livery
    def _livery(self, col, P, N, kind, painted, lw):
        s, sh = self.s, self.sh
        x, y, z = P[:, 0], P[:, 1], P[:, 2]
        ax = np.abs(x)
        nx, ny, nz = N[:, 0], N[:, 1], N[:, 2]
        stc = np.array(s["stripe_color"], dtype=float)
        stripes = s["stripes"]
        sidef = painted & (np.abs(nx) > 0.45) & (kind != K_SIDEGLASS)
        if stripes in ("twin", "twin_side"):
            m = painted & (np.abs(nx) < 0.55) & (((ax > 0.06) & (ax < 0.17)))
            m &= ~((kind == K_SIDEGLASS))
            col[m] = stc
        if stripes in ("side", "twin_side"):
            zl = np.interp(y, [sh.yR, sh.yF], [s["low_crease_z"] + 0.10, s["low_crease_z"] + 0.10])
            m = sidef & (z > zl) & (z < zl + 0.05)
            col[m] = stc
        if stripes == "rally":
            t = (sh.yF - y) / s["length"]
            zl = s["sill_z"] + 0.06 + t * (s["belt_rw"] - s["sill_z"] - 0.25)
            m = sidef & (z > zl) & (z < zl + 0.10)
            col[m] = stc
            m = sidef & (z > zl + 0.12) & (z < zl + 0.145)
            col[m] = s["paint2"] if s["paint2"] is not None else stc
        if stripes == "race":
            # wide band over the car + side panel
            m = painted & (np.abs(nx) < 0.55) & (ax < 0.24) & (kind != K_SIDEGLASS)
            col[m] = stc
            m = painted & (np.abs(nx) < 0.55) & (ax > 0.24) & (ax < 0.27) & (kind != K_SIDEGLASS)
            col[m] = s["paint2"] if s["paint2"] is not None else (0.05, 0.05, 0.05)
            zl = s["low_crease_z"]
            m = sidef & (z < zl + 0.02)
            col[m] = s["paint2"] if s["paint2"] is not None else (0.1, 0.1, 0.1)

        if s["side_intake"]:
            si = s["side_intake"]
            ya, yb = sh.yRA + si["y0"], sh.yRA + si["y1"]
            za, zb_ = si["z0"], si["z1"]
            poly = [(ya, za), (yb, za + 0.02), (yb, zb_), (ya + (yb - ya) * 0.35, zb_)]
            m = sidef & point_in_poly(y, z, poly)
            col[m] = (0.04, 0.04, 0.045)
            fins = m & ((((z - za) * 100) % 3.0) < 0.9)
            col[fins] = (0.12, 0.12, 0.13)
        if s["engine_louvers"]:
            xs = sh.top_xs(sh.y_deck)
            m = painted & (nz > 0.5) & (y < sh.y_deck - 0.06) & (y > sh.yR1 + 0.22) & (ax < xs[3])
            slats = m & ((((y - sh.y_deck) * 100) % 4.0) < 2.0)
            col[slats] = (0.05, 0.05, 0.055)

        # race number roundels on the doors and the hood
        if s["race_number"] is not None:
            num = str(s["race_number"])
            yd = sh.yFA + (s["door_front_dyf"] + s["door_rear_dyf"]) / 2.0
            zd = (s["low_crease_z"] + s["belt_cowl"]) / 2.0 + 0.02
            for sgn in (1, -1):
                m = sidef & (np.sign(x) == sgn)
                u = (y - yd) * sgn
                v = z - zd
                circ = m & (np.hypot(u, v) < 0.19)
                col[circ] = (0.96, 0.96, 0.94)
                ring = m & (np.abs(np.hypot(u, v) - 0.19) < 0.008)
                col[ring] = (0.05, 0.05, 0.05)
                tm = circ & font.text_mask(u, v, num, 0.20, bold=True)
                col[tm] = (0.04, 0.04, 0.05)
            # hood
            yh = (sh.yT1 + sh.y_cowl) / 2.0
            m = painted & (nz > 0.6) & (y > sh.y_cowl)
            u = -x            # readable when standing in front of the car
            v = -(y - yh)
            circ = m & (np.hypot(u, v) < 0.20)
            col[circ] = (0.96, 0.96, 0.94)
            tm = circ & font.text_mask(u, v, num, 0.22, bold=True)
            col[tm] = (0.04, 0.04, 0.05)
        if s["livery_text"]:
            # sponsor text on the rear quarters
            txt = s["livery_text"]
            yq = (sh.yRA + sh.Ra + sh.yFA + s["door_rear_dyf"]) / 2.0 - 0.05
            zq = s["low_crease_z"] + 0.05
            for sgn in (1, -1):
                m = sidef & (np.sign(x) == sgn)
                u = (y - yq) * sgn
                v = z - zq
                hgt = 0.11
                wdt = font.text_width(txt, hgt) + 0.05
                box = m & (np.abs(u) < wdt / 2) & (np.abs(v) < hgt / 2 + 0.02)
                col[box] = (0.05, 0.05, 0.06)
                tm = box & font.text_mask(u, v, txt, hgt)
                col[tm] = (0.98, 0.85, 0.10)

    # ---------------------------------------------------- glass
    def _glass(self, col, P, N, kind, lw):
        s, sh = self.s, self.sh
        x, y, z = P[:, 0], P[:, 1], P[:, 2]
        ax = np.abs(x)
        paint = np.array(s["paint"], dtype=float)
        trim = np.array(s["trim_color"], dtype=float)
        frame = s["frame_w"]

        # side windows
        m = kind == K_SIDEGLASS
        if m.any():
            yy, zz = y[m], z[m]
            inside = point_in_poly(yy, zz, self.band_poly)
            dist = dist_to_poly(yy, zz, self.band_poly)
            floor = self.band_floor(yy)
            # rear edge of the daylight opening
            yb = sh.yRA + s["dlo_rear_dyr"][0]
            yt = sh.yRA + s["dlo_rear_dyr"][1]
            ceil = self.band_ceiling(yy)
            tz = np.clip((zz - floor) / np.maximum(ceil - floor, 1e-3), 0, 1)
            y_cut = yb + (yt - yb) * tz
            d_rear = yy - y_cut
            above = zz - floor - 0.034
            glass = inside & (dist > frame) & (above > 0) & (d_rear > frame * 0.6)
            seal = inside & ~glass & (above > -0.012) & (d_rear > -frame * 0.4)
            pillar_col = trim if s["pillar_color"] == "black" else paint
            if s["soft_top"]:
                pillar_col = np.array(s["paint2"], dtype=float)
            c = np.tile(pillar_col, (yy.shape[0], 1))
            c[seal] = SEAL
            # pillars inside the opening
            pillars = []
            if s["bpillar_dyf"] is not None:
                pillars.append((sh.yFA + s["bpillar_dyf"], s["bpillar_w"]))
            if s["quarter_pillar_dyr"] is not None:
                pillars.append((sh.yRA + s["quarter_pillar_dyr"], 0.05))
            for yp, pw in pillars:
                bp = inside & (above > -0.012) & (np.abs(yy - yp) < pw / 2 + frame * 0.5) & (d_rear > -frame * 0.4)
                glass &= ~bp
                seal &= ~bp
                c[bp] = trim if s["bpillar_color"] == "black" else paint
            gcol = self._glass_color(yy, zz, x[m], side=True)
            c[glass] = gcol[glass]
            col[m] = c

        # windscreen and rear glass
        for panel, k, is_front in ((self.windshield, K_WINDSHIELD, True), (self.backlight, K_BACKLIGHT, False)):
            m = kind == k
            if not m.any():
                continue
            rel = P[m] - panel["origin"]
            u = rel[:, 0]
            v = rel @ panel["e2"]
            d = dist_to_poly(u, v, panel["poly"])
            inside = point_in_poly(u, v, panel["poly"])
            frit = 0.035 if is_front else 0.03
            glass = inside & (d > frit)
            c = np.tile(SEAL, (u.shape[0], 1))
            g = self._glass_color(P[m, 1], P[m, 2], u, side=False)
            c[glass] = g[glass]
            if is_front and s["sun_strip"]:
                top = panel["length"]
                band = glass & (v > top - 0.15)
                c[band] = (0.06, 0.10, 0.20)
                tm = band & font.text_mask(-u, v - (top - 0.08), s["sun_strip"], 0.07)
                c[tm] = (0.95, 0.95, 0.95)
            elif is_front:
                top = panel["length"]
                band = glass & (v > top - 0.10)
                c[band] = c[band] * 0.55 + np.array([0.02, 0.05, 0.10]) * 0.45
            if not is_front:
                # demister lines
                lines = glass & (np.abs(((v * 100) % 3.0) - 1.5) < 0.18) & (np.abs(u) < 0.5)
                c[lines] *= 0.75
            col[m] = c

        if s["soft_top"]:
            top = np.array(s["paint2"], dtype=float)
            m = (kind == K_ROOF) | (kind == K_PILLAR)
            ap = m & (kind == K_PILLAR) & (y > sh.y_header - s["header_sweep"] - 0.02)
            weave = 1.0 + 0.10 * (((np.floor(y * 160) + np.floor(z * 160)) % 2) - 0.5)
            col[m] = top[None, :] * weave[m, None]
            col[ap] = trim if s["pillar_color"] == "black" else paint
            seams = m & (np.abs(((y - sh.y_header) % 0.30) - 0.15) > 0.145)
            col[seams] *= 0.6
            sb = kind == K_SIDEGLASS
            col[sb & (np.abs(col - paint).sum(axis=1) < 1e-6)] = top

        # wipers
        if s["wipers"]:
            m = kind == K_WINDSHIELD
            if m.any():
                rel = P[m] - self.windshield["origin"]
                u = rel[:, 0]
                v = rel @ self.windshield["e2"]
                c = col[m]
                for x0 in (-0.42, 0.10):
                    # each wiper lies along a slight diagonal near the base
                    t = (u - x0) / 0.50
                    on = (t > 0) & (t < 1) & (np.abs(v - (0.05 + 0.05 * t)) < 0.008)
                    c[on] = (0.02, 0.02, 0.02)
                col[m] = c

        # pillar band: A pillars, roof rails, C pillars
        m = kind == K_PILLAR
        if m.any() and s["pillar_color"] == "black":
            yy = y[m]
            ap = yy > sh.y_header - s["header_sweep"] - 0.02
            cp = yy < sh.y_rr + 0.02
            c = col[m]
            c[ap | cp] = trim
            col[m] = c

    def _glass_color(self, y, z, u, side):
        n = y.shape[0]
        c = np.tile(GLASS, (n, 1)).astype(float)
        # sky reflection gradient (lighter near the top)
        t = smoothstep(self.s["belt_cowl"], self.s["roof_z"], z)
        c += np.outer(t, [0.10, 0.12, 0.14])
        # two soft diagonal highlight streaks
        k = (y * 0.9 + z * 1.3) if side else (u * 0.8 + z * 1.4)
        ph = (k * 0.9) % 1.0
        streak = np.exp(-((ph - 0.30) / 0.035) ** 2) + 0.6 * np.exp(-((ph - 0.42) / 0.018) ** 2)
        c += np.outer(streak, [0.10, 0.11, 0.12])
        return np.clip(c, 0, 1)

    # ---------------------------------------------------- panel lines / small details
    def _panel_lines(self, col, P, N, kind, painted, lw):
        s, sh = self.s, self.sh
        x, y, z = P[:, 0], P[:, 1], P[:, 2]
        ax = np.abs(x)
        nx, ny, nz = N[:, 0], N[:, 1], N[:, 2]
        line_col = np.array(s["paint"]) * 0.30
        dark = np.array([0.03, 0.03, 0.035])

        def draw(m, c=None):
            col[m] = col[m] * 0.35 if c is None else c

        side = ((kind == K_SIDE) | (kind == K_TOP)) & (np.abs(nx) > 0.5)
        zb = sh.f_belt(y) + s["sh_h"]
        zsill = np.array([sh.f_sill(v) for v in y]) if y.shape[0] < 0 else None
        # door lines
        doors = [sh.yFA + s["door_front_dyf"], sh.yFA + s["door_rear_dyf"]]
        if s["doors"] == 4 and s["rear_door_rear_dyr"] is not None:
            doors.append(sh.yRA + s["rear_door_rear_dyr"])
        for yd in doors:
            m = side & (np.abs(y - yd) < lw) & (z < zb + 0.01) & (z > s["sill_z"] + 0.03)
            draw(m)
        # door bottom line
        m = side & (y < doors[0]) & (y > doors[-1]) & (np.abs(z - (s["sill_z"] + 0.075)) < lw * 0.8)
        draw(m)
        # door handles (rear edge of each door)
        handle_ys = [doors[1] + 0.10] if s["doors"] == 2 else [doors[1] + 0.10]
        if s["doors"] == 4 and len(doors) > 2:
            handle_ys.append(doors[2] + 0.10)
        for yh in handle_ys:
            zh = np.interp(yh, [sh.yRA, sh.yFA], [s["belt_rw"], s["belt_fw"]]) - 0.07
            zh = sh.belt(yh) - 0.065
            m = side & (np.abs(y - yh) < 0.065) & (np.abs(z - zh) < 0.013)
            col[m] = np.array(s["paint"]) * 0.45 + 0.08
            m2 = side & (np.abs(y - yh) < 0.065) & (np.abs(z - zh + 0.013) < lw * 0.7)
            col[m2] = dark
        # bumper split lines
        yfb = sh.yF - s["front_overhang"] * 0.42
        m = side & (np.abs(y - yfb) < lw) & (z < s["bumper_top_z"] + 0.01) & (y > sh.yFA)
        draw(m)
        m = painted & (y > yfb) & (np.abs(z - s["bumper_top_z"]) < lw) & (np.abs(nz) < 0.6)
        draw(m)
        yrb = sh.yR + sh.rear_overhang * 0.40
        m = side & (np.abs(y - yrb) < lw) & (z < s["tail_btop_z"] + 0.01) & (y < sh.yRA)
        draw(m)
        m = painted & (y < yrb) & (np.abs(z - s["tail_btop_z"]) < lw) & (np.abs(nz) < 0.6)
        draw(m)
        # hood shut lines
        top = (kind == K_TOP) & (nz > 0.35) & (y > sh.y_cowl - 0.02)
        xs = sh.top_xs(sh.y_cowl)
        xh = xs[3] + 0.015
        yh = sh.y_cowl + 0.05 + s["ws_sweep"] * (1 - np.clip(ax / xs[2], 0, 1) ** 2)
        m = top & (np.abs(y - yh) < lw) & (ax < xh)
        draw(m)
        m = top & (np.abs(ax - xh) < lw) & (y > yh)
        draw(m)
        # cowl / wiper area: dark strip right in front of the windscreen
        m = top & (y < yh - lw) & (y > sh.y_cowl - 0.05) & (ax < xh)
        col[m] = dark * 1.5
        # pop-up headlight lids
        if s["headlight"] == "popup":
            x0, x1 = s["headlight_box"][0], s["headlight_box"][1]
            yf = sh.yT1 - 0.03
            L = 0.30
            m = top & (y > yf - L) & (y < yf + 0.05) & (
                (np.abs(ax - x0) < lw) | (np.abs(ax - x1) < lw) | (np.abs(y - (yf - L)) < lw)) & (ax > x0 - lw) & (ax < x1 + lw)
            draw(m)
        # hood vents
        if s["hood_vents"]:
            yv = sh.y_cowl + 0.25
            m = top & (ax > 0.18) & (ax < 0.42) & (np.abs(y - yv) < 0.09)
            slats = m & ((((y - yv) * 100) % 2.4) < 1.2)
            col[m] = dark * 2
            col[slats] = dark
        # trunk lid / hatch
        if s["rear_style"] in ("notch",):
            topr = (kind == K_TOP) & (nz > 0.3) & (y < sh.y_deck_corner + 0.01)
            xs = sh.top_xs(sh.y_deck)
            xt = xs[3] + 0.01
            yt = sh.y_deck - 0.04 + s["deck_sweep"] * np.clip(ax / xs[2], 0, 1) ** 2
            m = topr & (np.abs(y - yt) < lw) & (ax < xt)
            draw(m)
            m = topr & (np.abs(ax - xt) < lw) & (y < yt)
            draw(m)
            tail = kind == K_TAILPANEL
            m = tail & (np.abs(ax - xt) < lw)
            draw(m)
        else:
            tail = kind == K_TAILPANEL
            xs = sh.top_xs(sh.yR1)
            xt = xs[3]
            m = tail & (np.abs(ax - xt) < lw)
            draw(m)
        m = (kind == K_TAILPANEL) & (np.abs(z - (s["tail_btop_z"] + 0.035)) < lw) & (ax < xt)
        draw(m)
        # fuel filler
        sgn = 1 if s["fuel_side"] == "right" else -1
        yf = sh.yRA + sh.Ra + 0.16
        zf = sh.belt(yf) - 0.11
        m = side & (np.sign(x) == sgn) & (np.abs(y - yf) < 0.06) & (np.abs(z - zf) < 0.06)
        edge = m & ((np.abs(np.abs(y - yf) - 0.06) < lw) | (np.abs(np.abs(z - zf) - 0.06) < lw))
        draw(edge)
        # side markers and repeaters
        m = side & (np.abs(y - (sh.yF - 0.20)) < 0.04) & (np.abs(z - (s["bumper_mid_z"] + 0.04)) < 0.014)
        col[m] = AMBER
        m = side & (np.abs(y - (sh.yFA - sh.Ra - 0.12)) < 0.025) & (np.abs(z - (s["low_crease_z"] + 0.16)) < 0.010)
        col[m] = AMBER * 0.9
        m = side & (np.abs(y - (sh.yR + 0.18)) < 0.04) & (np.abs(z - (s["tail_mid_z"] + 0.04)) < 0.014)
        col[m] = RED_LAMP

    # ---------------------------------------------------- front end
    def _front(self, col, P, N, kind, lw):
        s, sh = self.s, self.sh
        x, y, z = P[:, 0], P[:, 1], P[:, 2]
        ax = np.abs(x)
        ny = N[:, 1]
        front = (ny > 0.22) & (y > sh.yFA + sh.Ra * 0.6) & (kind != K_WINDSHIELD) & (kind != K_SIDEGLASS) \
            & (kind != K_MIRROR) & (kind != K_MIRROR_GLASS) & (kind != K_UNDER) & (kind != K_WELL)
        if not front.any():
            return
        fx, fz = ax[front], z[front]
        c = col[front]
        head = np.zeros(fx.shape[0])
        trim = np.array(s["trim_color"], dtype=float)
        x0, x1, z0, z1 = s["headlight_box"]
        style = s["headlight"]

        # grille
        g = s["grille"]
        if g != "none":
            gx0, gx1, gz0, gz1 = s["grille_box"]
            d = sd_box(fx, fz, (gx0 + gx1) / 2 if gx0 > 0 else 0.0, (gz0 + gz1) / 2,
                       (gx1 - gx0) / 2 if gx0 > 0 else gx1, (gz1 - gz0) / 2, 0.012)
            m = d < 0
            c[m] = (0.04, 0.04, 0.045)
            if g in ("slats", "wide"):
                sl = m & ((((fz - gz0) * 100) % 2.0) < 0.8)
                c[sl] = (0.16, 0.16, 0.17)
            elif g == "mesh":
                mm = m & (((((fz * 100) + (fx * 100)) % 2.2) < 0.7) | ((((fz * 100) - (fx * 100)) % 2.2) < 0.7))
                c[mm] = (0.14, 0.14, 0.15)
            rim = (np.abs(d) < 0.006)
            c[rim] = CHROME * 0.7 if s["badge_color"] is not None else trim
        # lower intake
        ix0, ix1, iz0, iz1 = s["intake_box"]
        if ix1 > 0:
            d = sd_box(fx, fz, (ix0 + ix1) / 2 if ix0 > 0 else 0.0, (iz0 + iz1) / 2,
                       (ix1 - ix0) / 2 if ix0 > 0 else ix1, (iz1 - iz0) / 2, 0.02)
            m = d < 0
            c[m] = (0.035, 0.035, 0.04)
            mm = m & (((((fz * 90) + (fx * 90)) % 2.0) < 0.6) | ((((fz * 90) - (fx * 90)) % 2.0) < 0.6))
            c[mm] = (0.11, 0.11, 0.12)
        # fog lights
        if s["foglights"]:
            fzc = (iz0 + iz1) / 2
            d = sd_box(fx, fz, ix1 + 0.10, fzc, 0.06, 0.03, 0.015)
            c[d < 0] = (0.85, 0.82, 0.55)
            head[d < 0] = 0.8
            c[np.abs(d) < 0.006] = trim

        # headlights
        if style in ("rect", "slim"):
            poly = [(x0, z0), (x1, z0 + s["headlight_slant"] * 0.3), (x1, z1 - s["headlight_slant"]), (x0, z1)]
            d = sd_poly(fx, fz, poly)
            m = d < 0
            c[m] = LENS
            head[m] = 1.0
            inner = m & (d < -0.012)
            # reflector bowls
            w = x1 - x0
            nb = 2 if style == "rect" else 3
            for i in range(nb):
                bx = x0 + w * (i + 0.5) / nb
                bz = (z0 + z1) / 2
                rb = min(w / nb * 0.42, (z1 - z0) * 0.42)
                db = sd_circle(fx, fz, bx, bz, rb)
                c[inner & (db < 0)] = (0.62, 0.65, 0.70)
                c[inner & (np.abs(db) < 0.006)] = (0.95, 0.96, 0.98)
                c[inner & (db < -rb * 0.65)] = (0.98, 0.98, 1.0)
            flutes = inner & ((((fx * 100) % 1.6) < 0.35))
            c[flutes] *= 0.92
            if s["indicator"] in ("outboard", "inboard"):
                xi = x1 - 0.07 if s["indicator"] == "outboard" else x0 + 0.07
                ind = m & ((fx > xi) if s["indicator"] == "outboard" else (fx < xi))
                c[ind] = AMBER
                head[ind] = 0.0
            c[(d > -0.008) & (d < 0.0)] = trim * 1.2
            c[(d >= 0) & (d < 0.004)] = trim
        elif style == "twin_round":
            r = (z1 - z0) / 2
            zc = (z0 + z1) / 2
            for xc in (x1 - r, x1 - 3 * r - 0.03):
                d = sd_circle(fx, fz, xc, zc, r)
                m = d < 0
                c[m] = LENS
                head[m] = 1.0
                c[m & (d < -r * 0.55)] = (0.98, 0.98, 1.0)
                c[m & (np.abs(d + r * 0.3) < 0.005)] = (0.6, 0.62, 0.66)
                c[(d > -0.010) & (d < 0.002)] = CHROME
            # surround
            box = sd_box(fx, fz, (x1 - 2 * r - 0.015 + x1 - 0.0) / 2 - r * 0.0, zc, (4 * r + 0.03) / 2 + 0.012, r + 0.012, 0.03)
            ring = (box < 0) & (box > -0.012)
            c[ring & ~((sd_circle(fx, fz, x1 - r, zc, r) < 0) | (sd_circle(fx, fz, x1 - 3 * r - 0.03, zc, r) < 0))] = trim
        elif style == "single_round":
            r = (z1 - z0) / 2
            zc = (z0 + z1) / 2
            xc = (x0 + x1) / 2
            d = sd_circle(fx, fz, xc, zc, r)
            m = d < 0
            c[m] = LENS
            head[m] = 1.0
            c[m & (d < -r * 0.5)] = (0.98, 0.98, 1.0)
            c[m & (np.abs(d + r * 0.25) < 0.006)] = (0.6, 0.62, 0.66)
            c[(d > -0.012) & (d < 0.002)] = CHROME
        elif style == "popup":
            pass

        # indicators in the bumper
        if s["indicator"] == "bumper":
            zc = (s["bumper_mid_z"] + s["bumper_top_z"]) / 2 - 0.02
            d = sd_box(fx, fz, x1 - 0.10, zc, 0.075, 0.022, 0.01)
            c[d < 0] = AMBER
            c[np.abs(d) < 0.004] = trim
            if style == "popup":
                d2 = sd_box(fx, fz, x1 - 0.27, zc, 0.09, 0.022, 0.01)
                c[d2 < 0] = LENS * 0.95
                head[d2 < 0] = 1.0  # pop-ups stay shut: these lamps do the work
                c[np.abs(d2) < 0.004] = trim

        # number plate
        if s["plates"] and s["plate_front"]:
            self._plate(c, -x[front], fz, s["plate_front_z"], s["plate_text"], front=True)
        # badge
        if g != "none":
            bz = s["grille_box"][3] + 0.03
        else:
            bz = s["bumper_top_z"] + 0.04
        db = sd_circle(fx, fz, 0.0, bz, 0.025)
        c[db < 0] = s["badge_color"]
        c[np.abs(db) < 0.004] = trim
        tm = (db < -0.004) & font.text_mask(-x[front], fz - bz, s["make"][0], 0.026, bold=True)
        c[tm] = trim
        col[front] = c
        self._glow[front, 0] = head

    def _plate(self, c, u, fz, zc, text, front):
        w, h = 0.26, 0.055
        d = sd_box(u, fz, 0.0, zc, w, h, 0.008)
        m = d < 0
        c[m] = (0.92, 0.92, 0.86)
        c[(d > -0.008) & (d < 0.003)] = (0.05, 0.05, 0.05)
        tm = m & font.text_mask(u, fz - zc, text, 0.056, bold=True)
        c[tm] = (0.08, 0.10, 0.14)

    # ---------------------------------------------------- rear end
    def _rear(self, col, P, N, kind, lw):
        s, sh = self.s, self.sh
        x, y, z = P[:, 0], P[:, 1], P[:, 2]
        ax = np.abs(x)
        ny = N[:, 1]
        rear = (ny < -0.22) & (y < sh.yRA - sh.Ra * 0.6) & (kind != K_BACKLIGHT) & (kind != K_SIDEGLASS) \
            & (kind != K_UNDER) & (kind != K_WELL) & (kind != K_EXHAUST) & (kind != K_WING) & (kind != K_BLACK)
        if not rear.any():
            return
        rx, rz = ax[rear], z[rear]
        u = x[rear]
        c = col[rear]
        tail = np.zeros(rx.shape[0])
        trim = np.array(s["trim_color"], dtype=float)
        x0, x1, z0, z1 = s["taillight_box"]
        style = s["taillight"]
        if style == "blocks":
            poly = [(x0, z0), (x1, z0), (x1, z1), (x0, z1)]
            d = sd_poly(rx, rz, poly)
            m = d < 0
            c[m] = RED_LAMP
            w = x1 - x0
            tail[m & (rx >= x0 + w * 0.5) & (d < -0.01)] = 1.0
            c[m & (rx < x0 + w * 0.28)] = (0.85, 0.84, 0.82)
            c[m & (rx >= x0 + w * 0.28) & (rx < x0 + w * 0.50)] = AMBER
            ribs = m & ((((rz * 100) % 2.4) < 0.5)) & (rx >= x0 + w * 0.5)
            c[ribs] *= 0.7
            c[m & (d > -0.01)] = trim
            div = m & ((np.abs(rx - (x0 + w * 0.28)) < 0.004) | (np.abs(rx - (x0 + w * 0.5)) < 0.004))
            c[div] = trim
        elif style == "bar":
            d = sd_box(rx, rz, 0.0, (z0 + z1) / 2, x1, (z1 - z0) / 2, 0.012)
            m = d < 0
            c[m] = RED_LAMP * 0.9
            centre = m & (rx < x0)
            c[centre] = RED_LAMP * 0.45
            tail[m & ((rx < x0) | (rx >= x0 + 0.17)) & (d < -0.008)] = 1.0
            tail[centre] = 0.6
            ribs = m & ((((rz * 100) % 2.0) < 0.45))
            c[ribs] *= 0.75
            c[m & (rx > x0) & (rx < x0 + 0.09)] = (0.86, 0.85, 0.84)
            c[m & (rx > x0 + 0.09) & (rx < x0 + 0.17)] = AMBER
            c[(d > -0.008) & (d < 0.004)] = trim
            tm = centre & font.text_mask(u, rz - (z0 + z1) / 2, s["make"], (z1 - z0) * 0.45)
            c[tm] = (0.85, 0.85, 0.85)
        elif style == "round":
            r = (z1 - z0) / 2
            zc = (z0 + z1) / 2
            for i, xc in enumerate((x1 - r, x1 - 3 * r - 0.03)):
                d = sd_circle(rx, rz, xc, zc, r)
                m = d < 0
                c[m] = RED_LAMP if i == 0 else RED_LAMP * 0.95
                tail[m & ((d >= -r * 0.55) | (i == 0))] = 1.0
                c[m & (d < -r * 0.55)] = RED_LAMP * 1.15 if i == 0 else (0.86, 0.85, 0.84)
                c[m & (np.abs(d + r * 0.5) < 0.006)] = RED_LAMP * 0.6
                c[(d > -0.008) & (d < 0.003)] = CHROME * 0.6
        elif style == "slim":
            d = sd_box(rx, rz, 0.0, (z0 + z1) / 2, x1, (z1 - z0) / 2, 0.008)
            m = d < 0
            c[m] = RED_LAMP
            tail[m] = 1.0
            tail[m & (rx < x0)] = 0.6
            c[m & (rx < x0)] = RED_LAMP * 0.5
            c[(d > -0.006) & (d < 0.004)] = trim
        # plate
        if s["plates"]:
            self._plate(c, u, rz, s["plate_rear_z"], s["plate_text"], front=False)
            plate_lamp = (np.abs(u) < 0.06) & (np.abs(rz - (s["plate_rear_z"] + 0.075)) < 0.008)
            c[plate_lamp] = (0.6, 0.6, 0.6)
        # emblem and a model script badge
        zt = min(z1 + 0.05, s["tail_top_z"] - 0.04)
        if style != "bar":
            db = sd_circle(rx, rz, 0.0, zt, 0.024)
            c[db < 0] = s["badge_color"]
            c[np.abs(db) < 0.004] = trim
        zm = s["plate_rear_z"] + 0.10
        badge = (np.abs(u + 0.50) < 0.09) & (np.abs(rz - zm) < 0.010)
        c[badge] = CHROME
        c[badge & (((u * 100) % 2.0) < 0.6)] = CHROME * 0.6
        col[rear] = c
        self._glow[rear, 1] = tail

    # ---------------------------------------------------- wheels
    def paint_wheel(self, P, N, kind, texel):
        s = self.s
        n = P.shape[0]
        x, y, z = P[:, 0], P[:, 1], P[:, 2]
        r = np.hypot(y, z)
        th = np.arctan2(z, y)
        R = s["wheel_r"]
        rr = R * s["rim_frac"]
        col = np.zeros((n, 3))
        col[:] = (0.075, 0.075, 0.08)
        # tyre wall with lettering
        m = kind == K_TYRE_WALL
        if m.any():
            rm = (rr + R) / 2.0 + 0.008
            uu = th[m] * rm
            vv = r[m] - rm
            txt = "GTR RADIAL"
            arc = math.pi * rm
            ul = np.mod(uu + arc / 2, arc) - arc / 2
            tm = font.text_mask(ul * np.sign(x[m] + 1e-6), vv, txt, 0.022)
            c = col[m]
            c[tm & (x[m] > 0)] = (0.28, 0.28, 0.29)
            col[m] = c
        m = kind == K_TREAD
        if m.any():
            c = col[m]
            c[:] = (0.065, 0.065, 0.07)
            grooves = (np.abs(np.abs(x[m]) - 0.045) < 0.006) | (np.abs(x[m]) < 0.006)
            c[grooves] = (0.025, 0.025, 0.03)
            sipes = ((th[m] * 40 / (2 * math.pi) + x[m] * 6) % 1.0) < 0.18
            c[sipes & ~grooves] *= 0.7
            col[m] = c
        col[kind == K_TYRE_INNER] = (0.04, 0.04, 0.045)
        m = kind == K_RIM
        if m.any():
            col[m] = self._rim(r[m], th[m], N[m], rr)
        return np.clip(col, 0, 1)

    def _rim(self, r, th, N, rr):
        s = self.s
        n = r.shape[0]
        base = np.array(s["rim_color"], dtype=float)
        col = np.tile(base, (n, 1))
        style = s["rim_style"]
        face = N[:, 0] > 0.6
        t = r / rr
        gap_col = np.zeros((n, 3))
        gap_col[:] = (0.05, 0.05, 0.055)
        disc = (t > 0.36) & (t < 0.80)
        gap_col[disc] = (0.30, 0.30, 0.31)
        gap_col[(t > 0.36) & (t < 0.80) & ((((t * 40) % 1.0) < 0.2))] = (0.24, 0.24, 0.25)

        def spokes(nsp, hw_in, hw_out, twist=0.0, t0=0.30, t1=0.93):
            ang = th - twist * t
            k = np.round(ang / (2 * math.pi / nsp))
            d_ang = ang - k * (2 * math.pi / nsp)
            perp = np.abs(np.sin(d_ang)) * r
            hw = hw_in + (hw_out - hw_in) * np.clip((t - t0) / (t1 - t0), 0, 1)
            return (perp < hw) & (np.cos(d_ang) > 0) & (t >= t0) & (t <= t1)

        if style in ("5spoke", "6spoke", "multispoke", "turbofan", "mesh"):
            if style == "5spoke":
                sp = spokes(5, rr * 0.16, rr * 0.10)
            elif style == "6spoke":
                sp = spokes(6, rr * 0.12, rr * 0.08)
            elif style == "multispoke":
                sp = spokes(10, rr * 0.055, rr * 0.040)
            elif style == "turbofan":
                sp = spokes(12, rr * 0.06, rr * 0.07, twist=0.9)
                sp |= (t > 0.80)
            else:
                sp = spokes(8, rr * 0.035, rr * 0.03)
                a = th * 16 / (2 * math.pi)
                b = t * 5.5
                lattice = ((np.abs(((a + b) % 1.0) - 0.5) > 0.36) | (np.abs(((a - b) % 1.0) - 0.5) > 0.36)) & (t > 0.32) & (t < 0.90)
                sp |= lattice
            spoke_face = face & (t < 0.93)
            gap = spoke_face & ~sp & (t > 0.29)
            col[gap] = gap_col[gap]
            # spoke shading
            col[spoke_face & sp] *= 0.92 + 0.08 * np.cos(th[spoke_face & sp] * 3)[:, None] ** 2
        elif style == "dish":
            for i in range(8):
                a = 2 * math.pi * i / 8
                hx, hz = rr * 0.62 * math.cos(a), rr * 0.62 * math.sin(a)
                d = np.hypot(r * np.cos(th) - hx, r * np.sin(th) - hz)
                hole = face & (d < rr * 0.12)
                col[hole] = gap_col[hole]
            col[face & (np.abs(t - 0.45) < 0.01)] *= 0.8
        elif style == "steel":
            col[:] = (0.20, 0.20, 0.21)
            for i in range(8):
                a = 2 * math.pi * (i + 0.5) / 8
                d_ang = np.angle(np.exp(1j * (th - a)))
                slot = face & (np.abs(d_ang) < 0.13) & (t > 0.60) & (t < 0.76)
                col[slot] = gap_col[slot]
            cap = face & (t < 0.42)
            col[cap] = (0.72, 0.73, 0.75)
            col[face & (np.abs(t - 0.42) < 0.015)] = (0.4, 0.4, 0.42)
        # hub, lug nuts, centre cap
        hub = face & (t < 0.30)
        if style != "steel":
            col[hub] = base * 0.95
        lugs = s["lug_count"]
        for i in range(lugs):
            a = 2 * math.pi * i / lugs + 0.3
            lx, lz = rr * 0.19 * math.cos(a), rr * 0.19 * math.sin(a)
            d = np.hypot(r * np.cos(th) - lx, r * np.sin(th) - lz)
            col[face & (d < rr * 0.035)] = (0.55, 0.55, 0.57) if style != "steel" else (0.3, 0.3, 0.3)
        cap = face & (t < 0.10)
        col[cap] = (0.12, 0.12, 0.13)
        col[face & (t < 0.05)] = s["badge_color"]
        # polished lip
        lip = (t > 0.93) | ~face
        col[lip] = np.clip(base * 1.12 + 0.05, 0, 1)
        col[face & (np.abs(t - 0.93) < 0.012)] = base * 0.55
        return col
