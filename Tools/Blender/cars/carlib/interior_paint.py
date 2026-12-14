"""Paints the interior atlas: trim colours, seat fabric, dash details and the gauge dials.

Like the body painter, every texel is painted from the 3D point it maps to, so details are
placed in car coordinates. The dials are drawn from the same gauge list the Unity side uses
for its needles (scale, sweep angles), so the needles point at the right numbers.

Also returns a glow mask (R channel) with the dial markings and displays, which the Retro
Lit shader lights up with the headlamps (the dash lights come on with them).
"""
import math

import numpy as np

from . import font
from .interior import (K_I_BLACK, K_I_CAGE, K_I_CARPET, K_I_CONSOLE, K_I_DASH, K_I_DASH_FACE, K_I_DIAL,
                       K_I_DOOR, K_I_HEADLINER, K_I_KNOB, K_I_METAL, K_I_MIRROR, K_I_MIRROR_GLASS, K_I_PAINT,
                       K_I_PANEL, K_I_SEAT, K_I_SEAT_INSERT, K_I_SPOKE, K_I_TRIM, K_I_WHEEL_HUB,
                       K_I_WHEEL_RIM, PART_STEERING)

CHROME = np.array([0.62, 0.63, 0.65])


def _c(v):
    return np.array(v, dtype=float)


def _hash(P, scale, seed=0):
    """Repeatable 0..1 noise per cell of a 3D grid."""
    q = np.floor(P / scale).astype(np.int64)
    h = (q[:, 0] * 73856093) ^ (q[:, 1] * 19349663) ^ (q[:, 2] * 83492791) ^ (seed * 2654435761)
    h = (h ^ (h >> 13)) * 1274126177
    return ((h ^ (h >> 16)) & 0xFFFF) / 65535.0


class InteriorPainter:
    def __init__(self, spec, cockpit):
        self.s = spec
        self.ck = cockpit
        self.i = cockpit.i

    def paint(self, P, N, kind, part, texel):
        I, ck = self.i, self.ck
        n = P.shape[0]
        col = np.zeros((n, 3))
        glow = np.zeros(n)
        base = {
            K_I_DASH: I["dash"], K_I_DASH_FACE: I["dash2"], K_I_TRIM: I["trim"], K_I_DOOR: I["trim"],
            K_I_CARPET: I["carpet"], K_I_HEADLINER: I["headliner"], K_I_SEAT: I["seat"],
            K_I_SEAT_INSERT: I["seat_insert"], K_I_METAL: (0.42, 0.43, 0.45), K_I_PANEL: (0.035, 0.035, 0.04),
            K_I_WHEEL_RIM: I["wheel_rim"], K_I_WHEEL_HUB: I["wheel_spoke"], K_I_SPOKE: I["wheel_spoke"],
            K_I_KNOB: (0.05, 0.05, 0.05), K_I_MIRROR: (0.05, 0.05, 0.055), K_I_MIRROR_GLASS: (0.45, 0.52, 0.60),
            K_I_CONSOLE: I["console"], K_I_CAGE: I["cage"] or (0.3, 0.3, 0.3), K_I_PAINT: self.s["paint"],
            K_I_BLACK: (0.03, 0.03, 0.035), K_I_DIAL: I["dial_face"],
        }
        if I["stripped"]:
            base[K_I_TRIM] = self.s["paint"]
            base[K_I_DOOR] = self.s["paint"]
            base[K_I_CARPET] = (0.20, 0.20, 0.21)
        for k, c in base.items():
            m = kind == k
            if m.any():
                col[m] = c
        steering = part == PART_STEERING
        world = ~steering

        # Fabric and plastic grain.
        g = _hash(P, 0.004, 1)
        rough = np.isin(kind, (K_I_CARPET, K_I_SEAT, K_I_SEAT_INSERT, K_I_HEADLINER))
        col *= (1.0 + (g[:, None] - 0.5) * np.where(rough, 0.16, 0.05)[:, None])

        m = (kind == K_I_SEAT_INSERT) & world
        if m.any():
            col[m] = self._fabric(P[m], col[m], N[m])
        m = (kind == K_I_DOOR) & world
        if m.any():
            col[m] = self._door(P[m], col[m])
        m = np.isin(kind, (K_I_DASH_FACE, K_I_DASH)) & world
        if m.any():
            col[m] = self._dash(P[m], N[m], col[m], kind[m])
        m = (kind == K_I_CONSOLE) & world
        if m.any():
            col[m], glow[m] = self._console(P[m], col[m])
        m = (kind == K_I_PANEL) & world
        if m.any():
            col[m] = self._panel(P[m], col[m])
        m = kind == K_I_DIAL
        if m.any():
            col[m], glow[m] = self._dials(P[m], texel[m])
        m = (kind == K_I_HEADLINER) & world
        if m.any():
            dots = (_hash(P[m], 0.012, 5) > 0.82)
            col[m] *= np.where(dots, 0.9, 1.0)[:, None]
        m = (kind == K_I_MIRROR_GLASS)
        if m.any():
            t = np.clip((P[m, 2] - (ck.mirror["centre"][2] - ck.mirror["h"] / 2)) / ck.mirror["h"], 0, 1)
            col[m] = _c((0.30, 0.32, 0.30)) * (1 - t[:, None]) + _c((0.62, 0.70, 0.80)) * t[:, None]
        m = (kind == K_I_METAL) & world
        if m.any():
            ridge = (np.floor(P[m, 2] / 0.012) % 2 == 0)
            col[m] *= np.where(ridge, 0.75, 1.0)[:, None]
        if steering.any():
            col[steering] = self._wheel(P[steering], col[steering], kind[steering])

        # Baked shading: darker low down and under the dash, like a cabin lit from the windows.
        z0, z1 = ck.z_floor, ck.eye[2]
        lit = 0.62 + 0.38 * np.clip((P[:, 2] - z0) / (z1 - z0), 0.0, 1.0)
        under = (P[:, 1] > ck.y_dash + 0.05) & (P[:, 2] < ck.z_dash - 0.05)
        lit = np.where(under, lit * 0.8, lit)
        keep = np.isin(kind, (K_I_DIAL, K_I_MIRROR_GLASS)) | steering
        col = np.where(keep[:, None], col, col * lit[:, None])
        self.glow = np.stack([glow, np.zeros(n), np.zeros(n)], axis=1)
        return np.clip(col, 0.0, 1.0)

    # ------------------------------------------------------------ seats
    def _fabric(self, P, col, N):
        I = self.i
        pat = I["seat_pattern"]
        acc = _c(I["seat_accent"])
        x = P[:, 0]
        v = P[:, 1] + P[:, 2]
        xs = x
        if pat == "stripes":
            band = np.floor(xs / 0.028) % 2 == 0
            col = np.where(band[:, None], col * 1.25, col * 0.85)
            pin = np.abs(((xs / 0.112) % 1.0) - 0.5) < 0.045
            col = np.where(pin[:, None], acc, col)
        elif pat == "check":
            c = (np.floor(x / 0.02) + np.floor(v / 0.02)) % 2 == 0
            col = np.where(c[:, None], col * 1.3, col * 0.8)
        elif pat == "confetti":
            h = _hash(P, 0.014, 9)
            h2 = _hash(P, 0.014, 11)
            palette = np.array([[0.90, 0.30, 0.55], [0.25, 0.70, 0.90], [0.98, 0.80, 0.20], [0.40, 0.85, 0.45]])
            pick = palette[(h2 * 3.999).astype(int)]
            col = np.where((h > 0.80)[:, None], pick, col)
        elif pat == "pleats":
            pl = np.abs(((v / 0.065) % 1.0) - 0.5) < 0.08
            col = np.where(pl[:, None], col * 0.72, col)
        elif pat == "race":
            # Harness straps on the backrest and over the cushion.
            sx = self.ck.eye[0]
            strap = (np.abs(np.abs(x - sx) - 0.085) < 0.024) & (P[:, 2] > self.ck.hip[2] - 0.02)
            col = np.where(strap[:, None], acc, col)
            buckle = strap & (np.abs(P[:, 2] - (self.ck.hip[2] + 0.18)) < 0.022)
            col = np.where(buckle[:, None], CHROME, col)
        return col

    # ------------------------------------------------------------ doors
    def _door(self, P, col):
        ck, I = self.ck, self.i
        y, z = P[:, 1], P[:, 2]
        hip = ck.hip
        # Upper and lower halves: a seam and a darker carpet strip at the bottom.
        seam = np.abs(z - (hip[2] + 0.19)) < 0.006
        col = np.where(seam[:, None], col * 0.6, col)
        low = z < ck.z_floor + 0.10
        col = np.where(low[:, None], _c(I["carpet"]) * 1.3, col)
        if I["wood"] is not None:
            wood = (z > hip[2] + 0.21) & (z < hip[2] + 0.25)
            col = np.where(wood[:, None], self._woodgrain(P), col)
        # Handle and pull.
        handle = (np.abs(y - (hip[1] + 0.42)) < 0.05) & (np.abs(z - (hip[2] + 0.24)) < 0.014)
        col = np.where(handle[:, None], CHROME, col)
        # Speaker grille, low at the front.
        cy, cz = ck.y_fw - 0.20, ck.z_floor + 0.20
        r = np.hypot(y - cy, z - cz)
        spk = r < 0.075
        holes = spk & (((np.floor((y - cy) / 0.008) + np.floor((z - cz) / 0.008)) % 2) == 0)
        col = np.where(spk[:, None], col * 0.55, col)
        col = np.where(holes[:, None], col * 0.5, col)
        if not I["stripped"] and I["seat_type"] == "comfort":
            # Window winder.
            wy, wz = hip[1] + 0.12, hip[2] + 0.26
            crank = np.hypot(y - wy, z - wz) < 0.03
            col = np.where(crank[:, None], CHROME * 0.8, col)
        return col

    def _woodgrain(self, P):
        t = np.sin(P[:, 1] * 90.0 + np.sin(P[:, 0] * 23.0) * 2.0 + P[:, 2] * 40.0) * 0.5 + 0.5
        return _c(self.i["wood"]) * (0.80 + 0.30 * t[:, None])

    # ------------------------------------------------------------ dash
    def _dash(self, P, N, col, kind):
        ck, I = self.ck, self.i
        x, y, z = P[:, 0], P[:, 1], P[:, 2]
        face = (N[:, 1] < -0.25) & (kind == K_I_DASH_FACE)
        zd = ck.z_dash
        sd = ck.sd

        def vent(x0, x1, z0, z1):
            m = face & (x >= x0) & (x <= x1) & (z >= z0) & (z <= z1)
            slat = m & (((z - z0) / 0.0085) % 1.0 < 0.45)
            return m, slat

        vents = []
        for s in (-1, 1):
            vents.append((min(s * 0.025, s * 0.115), max(s * 0.025, s * 0.115), zd - 0.10, zd - 0.045))
            xo = ck.x_in - 0.07
            vents.append((min(s * xo, s * (xo - 0.10)), max(s * xo, s * (xo - 0.10)), zd - 0.10, zd - 0.05))
        for v in vents:
            m, slat = vent(*v)
            col = np.where(m[:, None], _c((0.03, 0.03, 0.035)), col)
            col = np.where(slat[:, None], _c((0.12, 0.12, 0.13)), col)
            edge = face & (np.abs(x - v[0]) < 0.004) | face & (np.abs(x - v[1]) < 0.004)
            edge &= (z >= v[2]) & (z <= v[3])
            col = np.where(edge[:, None], CHROME * 0.5, col)
        # Glovebox outline and the maker's name above it, on the passenger side.
        gx0, gx1 = sorted((-sd * 0.20, -sd * 0.50))
        gz0, gz1 = zd - 0.27, zd - 0.13
        line = face & (((np.abs(x - gx0) < 0.003) | (np.abs(x - gx1) < 0.003)) & (z > gz0) & (z < gz1) |
                       ((np.abs(z - gz0) < 0.003) | (np.abs(z - gz1) < 0.003)) & (x > gx0) & (x < gx1))
        col = np.where(line[:, None], col * 0.5, col)
        if I["wood"] is not None:
            wood = face & (z > zd - 0.125) & (z < zd - 0.105) & (np.abs(x) < ck.x_in - 0.02)
            col = np.where(wood[:, None], self._woodgrain(P), col)
        name = self.s["make"].upper()
        tx = (gx0 + gx1) / 2
        tz = zd - 0.105 if I["wood"] is None else zd - 0.145
        txt = face & font.text_mask(x - tx, z - tz, name, 0.016)
        col = np.where(txt[:, None], CHROME, col)
        return col

    def _console(self, P, col):
        ck, I = self.ck, self.i
        x, z = P[:, 0], P[:, 2]
        glow = np.zeros(len(x))
        top = ck.z_dash - 0.06
        if I["radio"]:
            radio = (np.abs(x) < 0.09) & (z > top - 0.11) & (z < top - 0.05)
            col = np.where(radio[:, None], _c((0.04, 0.04, 0.045)), col)
            lcd = (np.abs(x + 0.02) < 0.045) & (z > top - 0.09) & (z < top - 0.07)
            col = np.where(lcd[:, None], _c((0.25, 0.55, 0.40)), col)
            digits = lcd & font.text_mask(x + 0.02, z - (top - 0.08), "88.6", 0.013)
            col = np.where(digits[:, None], _c((0.75, 1.0, 0.80)), col)
            glow = np.where(lcd, 0.35, glow)
            glow = np.where(digits, 1.0, glow)
            for bx in (0.045, 0.062, 0.079):
                b = (np.abs(x - bx) < 0.006) & (np.abs(z - (top - 0.08)) < 0.009)
                col = np.where(b[:, None], _c((0.30, 0.30, 0.32)), col)
        # Heater controls: three knobs.
        for kx in (-0.06, 0.0, 0.06):
            r = np.hypot(x - kx, z - (top - 0.17))
            knob = r < 0.02
            col = np.where(knob[:, None], _c((0.05, 0.05, 0.05)), col)
            mark = knob & (np.abs(x - kx) < 0.003) & (z > top - 0.17)
            col = np.where(mark[:, None], _c((0.9, 0.9, 0.9)), col)
        # Hazard switch.
        hz = (np.abs(x) < 0.012) & (np.abs(z - (top - 0.025)) < 0.009)
        col = np.where(hz[:, None], _c((0.8, 0.12, 0.08)), col)
        return col, glow

    # ------------------------------------------------------------ gauges
    def _local(self, P, centre):
        ck = self.ck
        d = P - centre
        return d @ ck.cr, d @ ck.cu

    def _panel(self, P, col):
        ck = self.ck
        px, py = self._local(P, ck.cluster)
        # Warning lamps in a row under the dials.
        y0 = ck.cl_y[0] + 0.009
        lamps = [(0.55, 0.08, 0.06), (0.55, 0.40, 0.05), (0.10, 0.45, 0.12), (0.12, 0.20, 0.55), (0.55, 0.08, 0.06)]
        for i, c in enumerate(lamps):
            lx = (i - 2) * 0.018
            m = (np.abs(px - lx) < 0.0055) & (np.abs(py - y0) < 0.004)
            col = np.where(m[:, None], _c(c), col)
        return col

    def _dials(self, P, texel):
        ck, I = self.ck, self.i
        face = _c(I["dial_face"])
        mark = _c(I["dial_mark"])
        accent = _c(I["dial_accent"])
        light_face = face.mean() > 0.5
        col = np.tile(face, (P.shape[0], 1))
        glow = np.zeros(P.shape[0])
        centres = np.array([ck.gauge_centre(g) for g in ck.gauges])
        which = np.argmin(((P[:, None, :] - centres[None, :, :]) ** 2).sum(-1), axis=1)
        for gi, g in enumerate(ck.gauges):
            m = which == gi
            if not m.any():
                continue
            c, gl = self._dial(g, P[m], col[m], face, mark, accent)
            col[m] = c
            glow[m] = gl
        if light_face:
            glow = np.where(glow > 0, 0.4, 0.8)
        return col, glow

    def _dial(self, g, P, col, face, mark, accent):
        R = g["r"]
        px, py = self._local(P, self.ck.gauge_centre(g))
        rho = np.hypot(px, py)
        ang = np.degrees(np.arctan2(px, py))
        glow = np.zeros(len(px))
        lo, hi, a0, a1 = g["min"], g["max"], g["a0"], g["a1"]

        def angle(v):
            return a0 + (v - lo) / (hi - lo) * (a1 - a0)

        def tick(v, r0, r1, w, c):
            nonlocal col, glow
            at = angle(v)
            d = np.radians((ang - at + 180.0) % 360.0 - 180.0)
            m = (np.abs(d) < math.pi / 2) & (rho * np.abs(np.sin(d)) < w / 2) & (rho > r0) & (rho < r1)
            col = np.where(m[:, None], c, col)
            glow = np.where(m, 1.0, glow)

        def text(s, cx, cy, h, c):
            nonlocal col, glow
            m = font.text_mask(px - cx, py - cy, s, h)
            col = np.where(m[:, None], c, col)
            glow = np.where(m, 1.0, glow)

        big = R > 0.045
        kind = g["kind"]
        red = g.get("red")
        if red is not None:
            band = (rho > 0.84 * R) & (rho < 0.91 * R) & (ang >= angle(red)) & (ang <= a1 + 1.0)
            col = np.where(band[:, None], accent, col)
        if kind in ("speed", "rpm"):
            step = g["step"]
            values = np.arange(lo, hi + 1e-6, step / 2.0)
            # Fewer numbers if they'd crowd (number every k-th major tick).
            h_num = (0.15 if kind == "rpm" else 0.12) * R * (1.0 if big else 1.25)
            label_w = font.text_width(str(int(hi if kind == "speed" else hi / 1000)), h_num)
            arc = math.radians(abs(a1 - a0)) * 0.60 * R / max(1.0, (hi - lo) / step)
            every = max(1, int(math.ceil(label_w * 1.25 / max(arc, 1e-6))))
            for i, v in enumerate(values):
                major = i % 2 == 0
                c = accent if (red is not None and v >= red) else mark
                if major:
                    tick(v, 0.74 * R, 0.91 * R, max(0.035 * R, 0.0012), c)
                    k = int(round((v - lo) / step))
                    if k % every == 0:
                        at = math.radians(angle(v))
                        label = str(int(v / 1000)) if kind == "rpm" else str(int(v))
                        text(label, math.sin(at) * 0.56 * R, math.cos(at) * 0.56 * R, h_num, c)
                else:
                    tick(v, 0.83 * R, 0.91 * R, max(0.02 * R, 0.0009), c)
            if big:
                text(g["label"], 0.0, -0.36 * R, 0.10 * R, mark * 0.8)
                if kind == "rpm":
                    text("RPM", 0.0, -0.52 * R, 0.09 * R, mark * 0.8)
        else:
            for i in range(5):
                v = lo + (hi - lo) * i / 4
                tick(v, 0.70 * R, 0.90 * R, max(0.05 * R, 0.0011), mark)
            ends = {"temp": ("C", "H"), "fuel": ("E", "F"), "oil": ("0", "8"), "volt": ("8", "16"),
                    "boost": ("-", "1")}.get(kind, ("", ""))
            h = 0.20 * R
            for s, a in zip(ends, (a0, a1)):
                at = math.radians(a)
                text(s, math.sin(at) * 0.50 * R, math.cos(at) * 0.50 * R, h, mark)
            if kind == "temp":
                band = (rho > 0.72 * R) & (rho < 0.90 * R) & (ang > a1 - 18) & (ang < a1 + 2)
                col = np.where(band[:, None], accent, col)
            text(g["label"], 0.0, -0.40 * R, 0.17 * R, mark * 0.8)
        # Bezel.
        bezel = rho > 0.95 * R
        col = np.where(bezel[:, None], CHROME * 0.45, col)
        glow = np.where(bezel, 0.0, glow)
        return col, glow

    # ------------------------------------------------------------ steering wheel
    def _wheel(self, P, col, kind):
        ck, I = self.ck, self.i
        up = ck.wheel_up
        a = ck.axis
        rt = np.cross(a, up)
        rt /= np.linalg.norm(rt)
        u = P @ up
        r = P @ rt
        rim = kind == K_I_WHEEL_RIM
        # Stitching ring and a mark at the top.
        if I["wheel_mark"] is not None:
            top = rim & (u > 0.0) & (np.abs(r) < 0.016)
            col = np.where(top[:, None], _c(I["wheel_mark"]), col)
        grip = rim & ((np.floor(np.degrees(np.arctan2(r, u)) / 6.0) % 2) == 0)
        col = np.where(grip[:, None], col * 0.85, col)
        hub = kind == K_I_WHEEL_HUB
        if hub.any():
            badge = hub & (np.hypot(r, u) < 0.022)
            col = np.where(badge[:, None], CHROME * 0.9, col)
            letter = badge & font.text_mask(r, u, self.s["make"][0], 0.022)
            col = np.where(letter[:, None], _c((0.10, 0.10, 0.12)), col)
        return col
