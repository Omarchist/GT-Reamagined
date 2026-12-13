"""Tiny 5x7 bitmap font for plates, badges and race numbers (no external fonts needed)."""
import numpy as np

_GLYPHS = {
    "A": [" ### ", "#   #", "#   #", "#####", "#   #", "#   #", "#   #"],
    "B": ["#### ", "#   #", "#   #", "#### ", "#   #", "#   #", "#### "],
    "C": [" ### ", "#   #", "#    ", "#    ", "#    ", "#   #", " ### "],
    "D": ["#### ", "#   #", "#   #", "#   #", "#   #", "#   #", "#### "],
    "E": ["#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#####"],
    "F": ["#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#    "],
    "G": [" ### ", "#   #", "#    ", "# ###", "#   #", "#   #", " ####"],
    "H": ["#   #", "#   #", "#   #", "#####", "#   #", "#   #", "#   #"],
    "I": [" ### ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", " ### "],
    "J": ["  ###", "   # ", "   # ", "   # ", "   # ", "#  # ", " ##  "],
    "K": ["#   #", "#  # ", "# #  ", "##   ", "# #  ", "#  # ", "#   #"],
    "L": ["#    ", "#    ", "#    ", "#    ", "#    ", "#    ", "#####"],
    "M": ["#   #", "## ##", "# # #", "# # #", "#   #", "#   #", "#   #"],
    "N": ["#   #", "#   #", "##  #", "# # #", "#  ##", "#   #", "#   #"],
    "O": [" ### ", "#   #", "#   #", "#   #", "#   #", "#   #", " ### "],
    "P": ["#### ", "#   #", "#   #", "#### ", "#    ", "#    ", "#    "],
    "Q": [" ### ", "#   #", "#   #", "#   #", "# # #", "#  # ", " ## #"],
    "R": ["#### ", "#   #", "#   #", "#### ", "# #  ", "#  # ", "#   #"],
    "S": [" ####", "#    ", "#    ", " ### ", "    #", "    #", "#### "],
    "T": ["#####", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  "],
    "U": ["#   #", "#   #", "#   #", "#   #", "#   #", "#   #", " ### "],
    "V": ["#   #", "#   #", "#   #", "#   #", "#   #", " # # ", "  #  "],
    "W": ["#   #", "#   #", "#   #", "# # #", "# # #", "# # #", " # # "],
    "X": ["#   #", "#   #", " # # ", "  #  ", " # # ", "#   #", "#   #"],
    "Y": ["#   #", "#   #", " # # ", "  #  ", "  #  ", "  #  ", "  #  "],
    "Z": ["#####", "    #", "   # ", "  #  ", " #   ", "#    ", "#####"],
    "0": [" ### ", "#   #", "#  ##", "# # #", "##  #", "#   #", " ### "],
    "1": ["  #  ", " ##  ", "  #  ", "  #  ", "  #  ", "  #  ", " ### "],
    "2": [" ### ", "#   #", "    #", "   # ", "  #  ", " #   ", "#####"],
    "3": ["#####", "   # ", "  #  ", "   # ", "    #", "#   #", " ### "],
    "4": ["   # ", "  ## ", " # # ", "#  # ", "#####", "   # ", "   # "],
    "5": ["#####", "#    ", "#### ", "    #", "    #", "#   #", " ### "],
    "6": ["  ## ", " #   ", "#    ", "#### ", "#   #", "#   #", " ### "],
    "7": ["#####", "    #", "   # ", "  #  ", " #   ", " #   ", " #   "],
    "8": [" ### ", "#   #", "#   #", " ### ", "#   #", "#   #", " ### "],
    "9": [" ### ", "#   #", "#   #", " ####", "    #", "   # ", " ##  "],
    "-": ["     ", "     ", "     ", "#####", "     ", "     ", "     "],
    ".": ["     ", "     ", "     ", "     ", "     ", " ##  ", " ##  "],
    "/": ["    #", "    #", "   # ", "  #  ", " #   ", "#    ", "#    "],
    "&": [" ##  ", "#  # ", "# #  ", " #   ", "# # #", "#  # ", " ## #"],
    "'": ["  #  ", "  #  ", "     ", "     ", "     ", "     ", "     "],
    " ": ["     "] * 7,
}

GLYPH_W, GLYPH_H = 5, 7


def _glyph_array():
    keys = sorted(_GLYPHS)
    arr = np.zeros((len(keys), GLYPH_H, GLYPH_W), dtype=bool)
    for i, k in enumerate(keys):
        for r, row in enumerate(_GLYPHS[k]):
            for c, ch in enumerate(row):
                arr[i, r, c] = ch == "#"
    return keys, arr


_KEYS, _ARR = _glyph_array()
_INDEX = {k: i for i, k in enumerate(_KEYS)}


def text_mask(u, v, text, height, spacing=1.0, bold=False):
    """Boolean mask for text centred at (0,0) in a local 2D frame.

    u: horizontal coordinate (to the right), v: vertical (up), both arrays (metres).
    height: cap height in metres. Returns mask array like u.
    """
    text = text.upper()
    n = len(text)
    cell_h = height / GLYPH_H
    cell_w = cell_h
    adv = (GLYPH_W + spacing) * cell_w
    total_w = n * adv - spacing * cell_w
    x = u + total_w / 2.0
    y = height / 2.0 - v  # rows go down
    ci = np.floor(x / adv).astype(int)
    fx = x - ci * adv
    col = np.floor(fx / cell_w).astype(int)
    row = np.floor(y / cell_h).astype(int)
    ok = (ci >= 0) & (ci < n) & (col >= 0) & (col < GLYPH_W) & (row >= 0) & (row < GLYPH_H)
    mask = np.zeros(u.shape, dtype=bool)
    if not ok.any():
        return mask
    gidx = np.array([_INDEX.get(ch, _INDEX[" "]) for ch in text])
    sel = np.where(ok)[0] if u.ndim == 1 else np.nonzero(ok)
    g = gidx[ci[sel]]
    vals = _ARR[g, row[sel], col[sel]]
    if bold:
        col2 = np.clip(col[sel] - 1, 0, GLYPH_W - 1)
        vals = vals | (_ARR[g, row[sel], col2] & (col[sel] > 0))
    mask[sel] = vals
    return mask


def text_width(text, height, spacing=1.0):
    cell = height / GLYPH_H
    n = len(text)
    return n * (GLYPH_W + spacing) * cell - spacing * cell
