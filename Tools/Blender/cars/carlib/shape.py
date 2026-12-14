"""Builds the low-poly geometry of a car from a spec (pure Python, no bpy).

The body is a loft: a list of cross-sections ("rows") from the nose to the tail.
Each row has 12 points on the right half of the car, from the floor centre round
the side to the roof/hood centre:

    c0 floor centre      c4 rocker crease        c8  top (side glass base line)
    c1 floor edge        c5 mid side (widest)    c9  top (inner edge of pillar)
    c2 wheel-well inner  c6 belt line            c10 top
    c3 sill / arch lip   c7 shoulder top         c11 top centre

The greenhouse (windscreen, roof, side glass, rear glass) is a second, smaller loft
sitting on the body, sunk 2 cm into it. Wheels are built separately in their own
local frame. Every face carries a "kind" used by the texture painter.
"""
import math

from .mathutil import PL, bump, clamp, interp_polyline, lerp

# ---------------------------------------------------------------- face kinds
K_SIDE = 0          # body side
K_TOP = 1           # hood, deck, shoulders
K_UNDER = 2         # floor, sill underside
K_WELL = 3          # wheel wells
K_NOSE = 4          # sloped panel between bumper and hood (headlights)
K_FASCIA_F = 5      # front bumper face
K_TAILPANEL = 6     # rear panel between bumper and deck (tail lights)
K_FASCIA_R = 7      # rear bumper face
K_SIDEGLASS = 8     # greenhouse side band (side windows + pillars)
K_PILLAR = 9        # greenhouse pillar / roof rail band
K_WINDSHIELD = 10
K_ROOF = 11
K_BACKLIGHT = 12
K_MIRROR = 13
K_MIRROR_GLASS = 14
K_WING = 15
K_EXHAUST = 16
K_BLACK = 17        # generic black trim (wing stands, scoop mouth...)
K_TREAD = 20
K_TYRE_WALL = 21
K_RIM = 22
K_RIM_INNER = 23
K_TYRE_INNER = 24

PAINTED_KINDS = (K_SIDE, K_TOP, K_NOSE, K_FASCIA_F, K_TAILPANEL, K_FASCIA_R, K_PILLAR, K_ROOF, K_MIRROR, K_WING)

N_COLS = 12
C_BELT = 6
C_GLASS = 8


class MeshData:
    def __init__(self):
        self.verts = []
        self.faces = []   # (tuple of vertex indices, kind)

    def v(self, p):
        self.verts.append((float(p[0]), float(p[1]), float(p[2])))
        return len(self.verts) - 1

    def f(self, idx, kind):
        self.faces.append((tuple(idx), kind))

    def quad_or_tri(self, a, b, c, d, kind, eps=1e-6):
        """Adds a quad, dropping a corner if two corners coincide."""
        pts = [a, b, c, d]
        out = []
        for i in pts:
            if not out or _dist(self.verts[out[-1]], self.verts[i]) > eps:
                out.append(i)
        if len(out) > 1 and _dist(self.verts[out[0]], self.verts[out[-1]]) <= eps:
            out.pop()
        if len(out) >= 3:
            self.f(out, kind)

    def append(self, other, offset=(0, 0, 0)):
        base = len(self.verts)
        ox, oy, oz = offset
        for x, y, z in other.verts:
            self.verts.append((x + ox, y + oy, z + oz))
        for idx, kind in other.faces:
            self.faces.append((tuple(i + base for i in idx), kind))


def _dist(a, b):
    return math.sqrt((a[0] - b[0]) ** 2 + (a[1] - b[1]) ** 2 + (a[2] - b[2]) ** 2)


class CarShape:
    """Derived curves and geometry for one car."""

    def __init__(self, spec):
        s = self.s = spec
        wb = s["wheelbase"]
        self.yFA = wb / 2.0
        self.yRA = -wb / 2.0
        self.yF = self.yFA + s["front_overhang"]
        self.yR = self.yF - s["length"]
        self.rear_overhang = self.yRA - self.yR
        self.r = s["wheel_r"]
        self.Ra = self.r + s["arch_gap"]
        self.zc = self.r
        self.flare_max = max(s["flare_f"], s["flare_r"])
        self.hw = s["width"] / 2.0 - self.flare_max

        self.yT1 = self.yF - s["nose_setback"]
        self.yR1 = self.yR + s["tail_setback"]
        self.y_cowl = self.yFA + s["cowl_dyf"]
        self.y_header = self.yFA + s["header_dyf"]
        self.y_rr = self.yRA + s["roof_rear_dyr"]
        self.y_deck = self.yRA + s["deck_dyr"]
        self.y_deck_corner = self.y_deck + s["deck_sweep"]
        self.y_ws_centre = self.y_cowl + s["ws_sweep"]

        # wheels
        self.wheels = []
        for name, y, track, tw in (("FL", self.yFA, s["track"][0], s["tyre_w"][0]),
                                   ("FR", self.yFA, s["track"][0], s["tyre_w"][0]),
                                   ("RL", self.yRA, s["track"][1], s["tyre_w"][1]),
                                   ("RR", self.yRA, s["track"][1], s["tyre_w"][1])):
            x = track / 2.0 if name.endswith("R") else -track / 2.0
            self.wheels.append(dict(name=name, pos=(x, y, self.r), width=tw, front=name[0] == "F"))
        tw_max = max(s["tyre_w"])
        self.x_well_in = min(s["track"]) / 2.0 - tw_max / 2.0 - 0.035

        # side-view curves
        Ra = self.Ra
        self.f_sill = PL([(self.yF, s["lip_z"]), (self.yFA + Ra + 0.02, s["sill_z"]),
                          (self.yFA - Ra, s["sill_z"] - s["side_skirt"]),
                          (self.yRA + Ra, s["sill_z"] - s["side_skirt"]),
                          (self.yRA - Ra - 0.02, s["sill_z"]), (self.yR, s["tail_lip_z"])])
        self.f_floor = PL([(self.yF, s["lip_z"]), (self.yFA + Ra * 0.3, s["floor_z"]),
                           (self.yRA - Ra * 0.3, s["floor_z"]), (self.yR, s["tail_lip_z"])])
        self.f_low = PL([(self.yF, s["bumper_mid_z"]), (self.yFA + Ra, s["low_crease_z"]),
                         (self.yRA - Ra, s["low_crease_z"]), (self.yR, s["tail_mid_z"])])
        self.f_belt = PL([(self.yT1, s["belt_front"]), (self.yFA, s["belt_fw"]),
                          (self.y_cowl, s["belt_cowl"]), (self.yRA, s["belt_rw"]),
                          (self.yR1, s["belt_tail"])])
        top_keys = [(self.yT1, s["hood_front_z"]), (self.y_ws_centre, s["cowl_z"])]
        if s["rear_style"] in ("notch", "fast"):
            top_keys += [(self.y_deck, s["deck_z"]), (self.yR1, s["tail_top_z"])]
        else:
            top_keys += [(self.yR1, s["tail_top_z"])]
        self.f_topc = PL(top_keys)
        peak_y = s["roof_peak_dyf"]
        y_peak = self.yFA + peak_y if peak_y is not None else self.y_header - 0.30
        self.f_roof = PL([(self.y_header, s["roof_z"] - s["roof_front_drop"]),
                          (y_peak, s["roof_z"]),
                          (self.y_rr, s["roof_z"] - s["roof_rear_drop"])])
        self.f_roof_hw = PL([(self.y_header, s["roof_hw"][0]), (self.y_rr, s["roof_hw"][1])])

    # ------------------------------------------------------------ plan / heights
    def W(self, y):
        """Half width of the body at its widest (c5) at station y."""
        s = self.s
        w = self.hw
        zone = s["nose_round"]
        t = (y - (self.yF - zone)) / zone
        if t > 0:
            t = min(t, 1.0)
            w *= 1.0 - (1.0 - s["nose_tip_w"]) * (1.0 - math.sqrt(max(0.0, 1.0 - t ** s["nose_round_pow"])))
        zone = s["tail_round"]
        t = ((self.yR + zone) - y) / zone
        if t > 0:
            t = min(t, 1.0)
            w *= 1.0 - (1.0 - s["tail_tip_w"]) * (1.0 - math.sqrt(max(0.0, 1.0 - t ** s["tail_round_pow"])))
        w += s["flare_f"] * bump(y - self.yFA, self.Ra * 1.9)
        w += s["flare_r"] * bump(y - self.yRA, self.Ra * 1.9)
        mid = (self.yFA + self.yRA) / 2.0
        w -= s["waist"] * bump(y - mid, s["wheelbase"] * 0.38)
        return w

    def belt(self, y):
        s = self.s
        z = self.f_belt(y)
        z += s["fender_peak_f"] * bump(y - self.yFA, self.Ra * 1.6)
        z += s["fender_peak_r"] * bump(y - self.yRA, self.Ra * 1.6)
        return z

    def interior(self, y):
        """True where the body top is hidden under the greenhouse."""
        return self.y_deck_corner + 1e-4 < y < self.y_cowl - 1e-4

    def top_xs(self, y):
        """x of columns c6 (belt) .. c11 (centre) at station y."""
        s = self.s
        W = self.W(y)
        x6 = W - s["side_tumble"]
        x7 = x6 - s["sh_round"]
        x8 = x6 - s["gb_in"]
        x9 = x8 - s["pillar_w"]
        x10 = 0.5 * x9
        return [x6, x7, x8, x9, x10, 0.0]

    def top_profile(self, y, interior=None):
        """(x, z) of columns c7..c11 at station y."""
        s = self.s
        if interior is None:
            interior = self.interior(y)
        xs = self.top_xs(y)
        zsh = self.belt(y) + s["sh_h"]
        if interior:
            return [(xs[1], zsh), (xs[2], zsh + 0.004), (xs[3], zsh - 0.05),
                    (xs[4], zsh - 0.05), (xs[5], zsh - 0.05)]
        zc = self.f_topc(y)
        bulge = 0.0
        if s["hood_bulge"] and y > self.y_cowl:
            mid = (self.yT1 + self.y_cowl) / 2.0
            bulge = s["hood_bulge"] * bump(y - mid, (self.yT1 - self.y_cowl) * 0.6)
        x7 = xs[1]
        pts = [(x7, zsh)]
        for i, x in enumerate(xs[2:]):
            t = x / x7
            g = 1.0 - t ** s["top_pow"]
            z = zsh + (zc - zsh) * g
            if i >= 2:
                z += bulge
            pts.append((x, z))
        return pts

    def top_z(self, x, y):
        """Height of the (real, not sunk) body top at (x, y)."""
        prof = self.top_profile(y, interior=False)
        return interp_polyline([(px, pz) for px, pz in prof], abs(x))

    # ------------------------------------------------------------ sections
    def section(self, y, arch=None):
        """Right-half cross-section: list of 12 (x, y, z)."""
        s = self.s
        W = self.W(y)
        zs = self.f_sill(y)
        za = zs
        lip_tuck = s["tuck"]
        if arch is not None:
            yw = self.yFA if arch == "F" else self.yRA
            dy = y - yw
            za_edge = max(self.zc, zs + 0.02)
            za = max(za_edge, self.zc + math.sqrt(max(0.0, self.Ra ** 2 - dy ** 2)))
            lip_tuck = 0.012
        zfl = min(self.f_floor(y), zs - 0.02)
        zlow = max(self.f_low(y), za + 0.035)
        zbelt = max(self.belt(y), zlow + 0.06)
        zmid = max(lerp(zlow, zbelt, s["mid_frac"]), zlow + 0.02)
        xs = self.top_xs(y)
        top = self.top_profile(y)
        pts = [
            (0.0, zfl),
            (self.x_well_in, zfl),
            (self.x_well_in, za),
            (W - lip_tuck, za),
            (W - s["rocker_in"], zlow),
            (W, zmid),
            (xs[0], zbelt),
        ]
        zmin = zbelt + 0.008
        interior = self.interior(y)
        for (x, z) in top:
            pts.append((x, z if interior else max(z, zmin)))
        return [(x, y, z) for x, z in pts]

    def tip_section(self, front=True):
        """The nose/tail tip row: outline of the bumper face."""
        s = self.s
        if front:
            y0, sgn = self.yF, -1.0
            lip, mid, btop = s["lip_z"], s["bumper_mid_z"], s["bumper_top_z"]
            chin = s["chin_back"]
            ref_y = self.yT1
        else:
            y0, sgn = self.yR, 1.0
            lip, mid, btop = s["tail_lip_z"], s["tail_mid_z"], s["tail_btop_z"]
            chin = s["tail_chin_back"]
            ref_y = self.yR1
        Wt = self.W(y0)
        k = Wt / self.W(ref_y)
        xs = self.top_xs(ref_y)
        ycb = y0 + sgn * chin
        ytop = y0 + sgn * 0.02
        zm2 = lerp(mid, btop, 0.55)
        pts = [
            (0.0, ycb, lip),
            (min(self.x_well_in, 0.62 * Wt), ycb, lip),
            (0.80 * Wt, y0 + sgn * chin * 0.6, lip + 0.006),
            (0.94 * Wt, y0 + sgn * chin * 0.25, lip + 0.03),
            (0.99 * Wt, y0 + sgn * 0.005, lerp(lip, mid, 0.6)),
            (Wt, y0, zm2),
            (xs[0] * k, ytop * 0 + y0 + sgn * 0.012, btop - 0.012),
        ]
        crown = 0.010
        x7k = xs[1] * k
        for x in xs[1:]:
            xx = x * k
            pts.append((xx, ytop, btop + crown * (1.0 - min(1.0, (xx / x7k) ** 2))))
        return pts

    # ------------------------------------------------------------ rows
    def body_rows(self):
        """List of (y, arch_flag) from front to back (excluding the tip rows)."""
        s = self.s
        Ra = self.Ra
        n = s["arch_segments"]
        rows = []

        def fill(y0, y1, max_step, keys=()):
            ks = sorted([k for k in keys if y1 + 0.04 < k < y0 - 0.04], reverse=True)
            pts = [y0] + ks + [y1]
            out = []
            for a, b in zip(pts, pts[1:]):
                steps = max(1, int(math.ceil((a - b) / max_step - 1e-6)))
                for i in range(1, steps + 1):
                    out.append(a + (b - a) * i / steps)
            return out[:-1]

        def arch_rows(yw, tag):
            out = [(yw + Ra, None), (yw + Ra, tag)]
            for i in range(1, n):
                th = math.pi * i / n
                out.append((yw + Ra * math.cos(th), tag))
            out += [(yw - Ra, tag), (yw - Ra, None)]
            return out

        keys_mid = [self.y_cowl, self.y_ws_centre, self.y_deck, self.y_deck_corner]
        rows.append((self.yT1, None))
        nose_keys = [self.yT1 - 0.10] + keys_mid
        for y in fill(self.yT1, self.yFA + Ra, s["nose_step"], nose_keys):
            rows.append((y, None))
        rows += arch_rows(self.yFA, "F")
        for y in fill(self.yFA - Ra, self.yRA + Ra, 0.36, keys_mid):
            rows.append((y, None))
        rows += arch_rows(self.yRA, "R")
        tail_keys = [self.yR1 + 0.10] + keys_mid
        for y in fill(self.yRA - Ra, self.yR1, s["tail_step"], tail_keys):
            rows.append((y, None))
        rows.append((self.yR1, None))
        return rows

    # ------------------------------------------------------------ build body
    def build_body(self):
        md = MeshData()
        rows = self.body_rows()
        sections = [self.tip_section(True)]
        sections += [self.section(y, arch) for (y, arch) in rows]
        sections.append(self.tip_section(False))
        row_tags = ["tipF"] + ["body"] * len(rows) + ["tipR"]
        grid, grid_l = [], []
        for sec in sections:
            grid.append([md.v(p) for p in sec])
            grid_l.append([md.v((-p[0], p[1], p[2])) for p in sec])

        nrows = len(grid)
        for i in range(nrows - 1):
            ya = md.verts[grid[i][C_BELT]][1]
            yb = md.verts[grid[i + 1][C_BELT]][1]
            transition = abs(ya - yb) < 1e-5
            # Under the greenhouse the body top is left open (inboard of the window sill), so
            # the cockpit can be seen from inside; the glass covers it from outside.
            open_top = self.interior(ya) or self.interior(yb)
            for j in range(N_COLS - 1):
                if open_top and j >= C_GLASS + 1:
                    continue
                kind = self._band_kind(j, row_tags[i], row_tags[i + 1], transition)
                a, b, c, d = grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]
                md.quad_or_tri(a, b, c, d, kind)
                a, b, c, d = grid_l[i][j], grid_l[i][j + 1], grid_l[i + 1][j + 1], grid_l[i + 1][j]
                md.quad_or_tri(a, d, c, b, kind)

        # bumper faces: one n-gon each (triangulated later)
        r, l = grid[0], grid_l[0]
        ring = [r[0]] + r[1:] + [l[j] for j in range(N_COLS - 2, 0, -1)]
        md.f(list(reversed(ring)), K_FASCIA_F)
        r, l = grid[-1], grid_l[-1]
        ring = [r[0]] + r[1:] + [l[j] for j in range(N_COLS - 2, 0, -1)]
        md.f(ring, K_FASCIA_R)
        self.sections = sections
        return md

    def _band_kind(self, j, tag_a, tag_b, transition):
        if transition:
            return K_WELL if j <= 5 else K_TOP
        if tag_a == "tipF":
            if j <= 2:
                return K_UNDER
            if j <= 5:
                return K_FASCIA_F
            return K_NOSE
        if tag_b == "tipR":
            if j <= 2:
                return K_UNDER
            if j <= 5:
                return K_FASCIA_R
            return K_TAILPANEL
        if j <= 2:
            return K_UNDER
        if j <= 5:
            return K_SIDE
        return K_TOP

    # ------------------------------------------------------------ greenhouse
    def cabin_rows(self):
        """Rows of the greenhouse loft: list of (tag, [5 points])."""
        s = self.s
        sink = 0.02
        rows = []

        def base_pts(curve_y, xs_at):
            pts = []
            for x in xs_at:
                y = curve_y(x)
                pts.append((x, y, self.top_z(x, y) - sink))
            return pts

        # A: windscreen base (on the hood)
        xs = self.top_xs(self.y_cowl)
        x7, x8, x9 = xs[2], xs[3], xs[4]
        ws = s["ws_sweep"]

        def ws_curve(x):
            return self.y_cowl + ws * (1.0 - (x / x7) ** 2)
        b = base_pts(ws_curve, [x7, x8, x9, 0.0])
        rows.append(("A", [b[0], b[0], b[1], b[2], b[3]]))

        # roof rows: header, extra rows, roof rear
        def roof_row(tag, yc, sweep):
            xr = self.f_roof_hw(yc)
            zr = self.f_roof(yc)
            z_rail = zr - s["rail_drop"]
            def ycurve(x):
                return yc + sweep * (x / xr) ** 2
            y_corner = ycurve(xr)
            xs_b = self.top_xs(y_corner)
            interior = self.interior(y_corner)
            zb = self.belt(y_corner) + s["sh_h"] + 0.004 - sink if interior else \
                self.top_z(xs_b[2], y_corner) - sink
            k0 = (xs_b[2], y_corner, zb)
            k1 = (xr, y_corner, z_rail)
            x2 = xr - 0.045
            k2 = (x2, ycurve(x2), z_rail + 0.022)
            x3 = 0.5 * x2
            k3 = (x3, ycurve(x3), zr - s["roof_crown"] * 0.22)
            k4 = (0.0, yc, zr)
            return (tag, [k0, k1, k2, k3, k4])

        rows.append(roof_row("B", self.y_header, -s["header_sweep"]))
        extra = list(s["extra_roof_rows"])
        if s["bpillar_dyf"] is not None:
            extra.append(s["bpillar_dyf"])
        for dyf in sorted(set(extra), reverse=True):
            y = self.yFA + dyf
            if self.y_rr + 0.05 < y < self.y_header - 0.05:
                rows.append(roof_row("M", y, 0.0))
        rows.append(roof_row("C", self.y_rr, s["rr_sweep"]))

        # D: rear glass base (on the deck / tail)
        xs = self.top_xs(self.y_deck_corner)
        x7, x8, x9 = xs[2], xs[3], xs[4]
        dsw = s["deck_sweep"]

        def deck_curve(x):
            return self.y_deck + dsw * (x / x7) ** 2
        b = base_pts(deck_curve, [x7, x8, x9, 0.0])
        rows.append(("D", [b[0], b[0], b[1], b[2], b[3]]))
        return rows

    def build_cabin(self):
        md = MeshData()
        rows = self.cabin_rows()
        grid, grid_l = [], []
        for tag, pts in rows:
            grid.append([md.v(p) for p in pts])
            grid_l.append([md.v((-p[0], p[1], p[2])) for p in pts])
        tags = [t for t, _ in rows]
        for i in range(len(rows) - 1):
            ta, tb = tags[i], tags[i + 1]
            for j in range(4):
                if j == 0:
                    kind = K_SIDEGLASS
                elif j == 1:
                    kind = K_PILLAR
                else:
                    if ta == "A":
                        kind = K_WINDSHIELD
                    elif tb == "D":
                        kind = K_BACKLIGHT
                    else:
                        kind = K_ROOF
                a, b, c, d = grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]
                md.quad_or_tri(a, b, c, d, kind)
                a, b, c, d = grid_l[i][j], grid_l[i][j + 1], grid_l[i + 1][j + 1], grid_l[i + 1][j]
                md.quad_or_tri(a, d, c, b, kind)
        self.cabin = rows
        return md
