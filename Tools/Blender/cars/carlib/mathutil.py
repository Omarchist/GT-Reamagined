"""Small math helpers shared by the generator (pure Python, no bpy)."""
import math

try:
    import numpy as np
except ImportError:  # pragma: no cover
    np = None


def _is_array(x):
    return np is not None and isinstance(x, np.ndarray)


def lerp(a, b, t):
    return a + (b - a) * t


def clamp(x, lo, hi):
    return lo if x < lo else hi if x > hi else x


def smooth(t):
    t = clamp(t, 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def bump(d, radius):
    """Smooth bump: 1 at d=0, 0 at |d|>=radius."""
    if radius <= 0:
        return 0.0
    if _is_array(d):
        t = np.abs(d) / radius
        return np.where(t >= 1.0, 0.0, 0.5 + 0.5 * np.cos(np.pi * np.minimum(t, 1.0)))
    t = abs(d) / radius
    if t >= 1.0:
        return 0.0
    return 0.5 + 0.5 * math.cos(math.pi * t)


class PL:
    """Piecewise-linear function from (x, value) keys, clamped at the ends."""

    def __init__(self, keys):
        self.keys = sorted(keys, key=lambda k: k[0])

    def __call__(self, x):
        k = self.keys
        if _is_array(x):
            return np.interp(x, [a for a, _ in k], [b for _, b in k])
        if x <= k[0][0]:
            return k[0][1]
        if x >= k[-1][0]:
            return k[-1][1]
        for (x0, v0), (x1, v1) in zip(k, k[1:]):
            if x0 <= x <= x1:
                if x1 - x0 < 1e-9:
                    return v1
                return lerp(v0, v1, (x - x0) / (x1 - x0))
        return k[-1][1]


def interp_polyline(points, x):
    """points: list of (x, z) sorted by any order of x; returns z at x by linear interpolation."""
    pts = sorted(points)
    if x <= pts[0][0]:
        return pts[0][1]
    if x >= pts[-1][0]:
        return pts[-1][1]
    for (x0, z0), (x1, z1) in zip(pts, pts[1:]):
        if x0 <= x <= x1:
            if x1 - x0 < 1e-9:
                return max(z0, z1)
            return lerp(z0, z1, (x - x0) / (x1 - x0))
    return pts[-1][1]
