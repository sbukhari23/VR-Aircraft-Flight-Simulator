"""Starscream fan livery for the F-22A (2026-12-25): markings drawn here in metres, after the look of the 2009 film's jet.

plan(x, d) and fin(h, c) return how black the paint is (0..1). x = pilot's left +, d = metres aft of the nose tip.
Run alone to write the plan view to livery/starscream_plan.png.
"""
import os
import numpy as np
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
PPM, X0, W, L = 120, 7.0, 14.0, 19.0                       # pixels per metre, half width, width, length
T42, T17 = np.tan(np.radians(42)), np.tan(np.radians(17))
BLACK, BARE = 255, 0


def bands(t, s, table, seed, keep=1.0, size=1.0):
    """Tribal bands: t runs across, s along. Each row (t0, t1, s0, s1, slant) is cut into pieces with slanted gaps; pieces may step
    down to half width, be hollow, or taper to a point."""
    rng = np.random.default_rng(seed); out = np.zeros(t.shape, bool)
    for t0, t1, s0, s1, slant in table:
        w = t1 - t0; q = s + slant * (t - t0); at = s0
        while at < s1:
            n = min(rng.uniform(.45, 1.35) * size, s1 - at); a, b = at, at + n; at = b + rng.uniform(.06, .13)
            kind = rng.choice(["full", "step", "hollow", "point", "hook"], p=[.32, .28, .08, .14, .18])
            if rng.random() > keep or n < .16: continue
            on = (t > t0) & (t < t1) & (q > a) & (q < b)
            if w > .16:
                m = a + n * rng.uniform(.35, .65); f = np.clip((q - a) / n, 0, 1)
                if kind == "step": on &= (q < m) | (t < t0 + w * .48 + np.clip(m + w * .5 - q, 0, w * .5)) ; on |= (t > t0 + w * .68) & (t < t0 + w * .82) & (q > m + w * .55) & (q < b)
                elif kind == "hollow": on &= ~((t > t0 + w * .24) & (t < t1 - w * .24) & (q > a + w * .3) & (q < b - w * .3))
                elif kind == "point": on &= (t < t0 + w * (1 - f ** 1.6))
                elif kind == "hook": on &= ~((t > t0 + w * .38) & (t < t0 + w * .60) & (q > a + w * .35))
            out |= on
    return out


def grid():
    v, u = np.mgrid[0:int(L * PPM), 0:int(W * PPM)].astype(np.float32)
    return X0 - (u + .5) / PPM, (v + .5) / PPM


def emblem(img, cx, cy, r, which):
    """Left disc: an angular mask of our own. Right disc: an invented alien character."""
    dr = ImageDraw.Draw(img); P = lambda pts, c=BLACK: dr.polygon([((X0 - cx - a * r) * PPM, (cy + b * r) * PPM) for a, b in pts], fill=c)
    for m in (1, -1):
        M = lambda pts, c=BLACK: P([(a * m, b) for a, b in pts], c)
        if which == "mask":
            M([(.05, -.42), (.20, -.30), (.62, -.70), (.55, .02), (.30, .42), (.05, .66)])
            M([(.13, -.06), (.44, -.24), (.40, -.04), (.17, .10)], BARE)
            M([(.12, .22), (.27, .16), (.20, .36), (.12, .46)], BARE)
            M([(.0, -.72), (.09, -.60), (.0, -.48)])
        else:
            M([(.06, -.66), (.16, -.66), (.16, -.30), (.52, -.44), (.56, -.32), (.16, -.14), (.06, -.14)])
            M([(.22, .00), (.60, -.14), (.64, .30), (.52, .46), (.46, .08), (.22, .14)])
            M([(.06, .04), (.14, .04), (.14, .44), (.38, .66), (.24, .70), (.06, .52)])


def build_plan(under=False):
    """Top view, or the underside: the same marks with other cuts, and the emblems on the other wings so they sit back to back."""
    X, D = grid(); mid = X.shape[1] // 2; black = np.zeros(X.shape, bool); cx, cy, R = 3.62, 12.20, .60
    for sg, seed in ((1, 11), (-1, 29)) if not under else ((1, 67), (-1, 83)):
        cut = np.s_[:, :mid] if sg > 0 else np.s_[:, mid:]
        ax, d = np.abs(X[cut]), D[cut]; wle, wte = 8.49 + (ax - 2.15) * T42, 15.70 - (ax - 2.15) * T17
        c = (d - wle) * np.cos(np.radians(42)); along = (ax - 2.15) / np.cos(np.radians(42))
        on_wing = (ax > 2.22) & (c > .08) & (d < wte - .10) & (ax < 6.66)
        r = np.hypot(ax - cx, d - cy); ang = np.arctan2(d - cy, ax - cx)      # 0 = outboard, -90 = forward, +90 = aft
        # broken ring around the disc: heavy in front, open behind; its ends run out like claws
        spin = r + .10 * np.clip(ang + 1.2, 0, 3) * (.5 + .5 * sg) - .08 * np.clip(-ang - 1.2, 0, 2)
        ring = bands(spin, ang * 1.1, [(R + .09, R + .42, -3.5, 1.15, .7), (R + .52, R + .57, -2.6, .7, .7)], seed, 1, 1.5)
        ring |= bands(spin, ang * 1.1, [(R + .12, R + .24, 1.5, 3.5, -.8)], seed + 9, 1, 1.4)
        # arcs of growing radius fan out from it over the outer wing, cut into long claws
        fanr = r - .22 * np.clip(d - cy, 0, None)
        fan = bands(fanr, ang * 1.9, [(1.30, 1.78, -3.4, 1.7, .9), (1.88, 1.94, -3.0, 1.2, .9), (2.05, 2.48, -3.0, 1.9, .9), (2.58, 2.63, -3.0, 1.4, .9), (2.72, 3.02, -3.0, 1.2, .9)], seed + 2, .97, 1.6)
        # leading edge: heavy slanted blocks that hook aft
        lead = bands(c, along + .9 * c, [(.10, .56, .1, 5.6, .0), (.66, .71, .5, 4.6, .0)], seed + 1, .95, 1.25)
        root = bands(ax - .25 * np.clip(d - 12.6, 0, None), d, [(2.30, 2.52, 10.2, 15, 1.0), (2.60, 2.65, 10.2, 14.2, 1.0)], seed + 3, .85, 1.1)
        aft = bands(wte - d, ax, [(1.02, 1.20, 2.5, 4.4, -.8), (1.28, 1.33, 2.5, 5.2, -.8)], seed + 4, .9, 1.3)
        inner = r < R + .62
        out = np.where(inner & (c > .60), ring, np.where(c < .74, lead, np.where((ax > cx - .2) & (d < wte - 1.0), fan, np.where(d > wte - 1.4, aft, root | (fan & (ax > 2.75))))))
        k = on_wing & out & ~((d > wte - .92) & (ax > 2.3))                  # flaps and ailerons stay bare
        # ---- shoulders: swept chevrons that break into hooks; back: a few long blocks with 45 degree jogs. Bare nose
        jog = lambda v, per, amp: np.clip(np.abs(((v / per) % 1) - .5) * 4 - .5, 0, 1) * amp
        t1 = d - 1.15 * ax + jog(ax + .35 + .1 * sg, 1.7, .30); rows = []
        for i, q in enumerate(np.arange(2.7, 9.3, .80)): rows += [(q, q + (.47 if i % 2 else .36), .15, 3.2, (.7, -.7)[i % 2]), (q + .57, q + .62, .3, 3.2, .7)]
        chev = bands(t1, ax * 1.35, rows, seed + 5, .95, 1.1)
        # each column of the back jogs at its own place, so the blocks lock together instead of waving
        deck = np.zeros(ax.shape, bool)
        for i, (q0, q1, s0, s1, sl) in enumerate([(.05, .30, 9, 15, 1.1), (.37, .42, 9.6, 14, 1.1), (.56, 1.00, 9, 14.7, -1.1), (1.08, 1.13, 9, 13, -1.1), (1.28, 1.70, 9, 15, 1.1), (1.79, 1.84, 9.4, 14, 1.1)]):
            shift = .13 * (np.clip((d - (10.4 + (i * 1.37 + .8 * sg) % 3.1)) / .13, 0, 1) - np.clip((d - (12.6 + (i * .91 + .5 * sg) % 1.9)) / .13, 0, 1))
            deck |= bands(ax - shift, d, [(q0, q1, s0, s1, sl)], seed + 6 + i, .88, 1.25)
        seam = 9.5 - .75 * ax
        k |= (ax < 2.10) & (d > 5.0) & (d < 14.75) & np.where(d < seam, chev, deck & (d > seam + .10))
        black[cut] = k & ~(r < R)
    img = Image.fromarray((black * 255).astype(np.uint8))
    m = -1 if under else 1; emblem(img, m * cx, cy, R * .98, "mask"); emblem(img, -m * cx, cy, R * .98, "glyph")
    return np.asarray(img.resize((img.width // 2, img.height // 2), Image.LANCZOS), np.float32) / 255


def sample(a, u, v):
    u = np.clip(u, 0, a.shape[1] - 1.01); v = np.clip(v, 0, a.shape[0] - 1.01); i, j = u.astype(np.int32), v.astype(np.int32); f, g = u - i, v - j
    return (a[j, i] * (1 - f) + a[j, i + 1] * f) * (1 - g) + (a[j + 1, i] * (1 - f) + a[j + 1, i + 1] * f) * g


def plan(x, d): return sample(PLAN, (X0 - x) * PPM / 2 - .5, d * PPM / 2 - .5)


def belly(x, d): return sample(BELLY, (X0 - x) * PPM / 2 - .5, d * PPM / 2 - .5)


def side(z, d, left):
    """Flanks of the body: slanted blocks that link the back to the belly. z = metres above the reference line."""
    a = bands(z + .16 * np.clip(d - 9.0, -3, 3) * .25, d, [(-.62, -.36, 4.4, 14.4, .8), (-.28, -.23, 5.2, 13.8, .8), (-.12, .16, 4.8, 14.2, -.8), (.24, .29, 6.0, 13.5, -.8), (.38, .62, 6.4, 13.8, .8)], 97 if left else 101, .9, 1.2)
    return a.astype(np.float32)


def fin(h, c, chord):
    """h = 0..1 up the fin, c = metres aft of its leading edge. Thin hooked lines, as sparse as on the film's jet."""
    q = c - .10 * np.abs(((h * 3) % 1) - .5)
    a = bands(q, h * 2.6, [(.42, .62, .30, 2.35, .8), (.70, .75, .30, 2.45, .8)], 41)
    b = bands(h * 2.6 - .35 * c, c, [(-.02, .20, .9, 2.9, .8), (.28, .33, .9, 2.7, .8)], 43)
    return ((a | b) & (c < chord - 1.05)).astype(np.float32)


PLAN, BELLY = build_plan(), build_plan(True)
if __name__ == "__main__":
    x, d = grid(); x, d = x[::3, ::3], d[::3, ::3]; ax = np.abs(x); k = plan(x, d)
    w = (ax > 2.15) & (ax < 6.78) & (d > 8.49 + (ax - 2.15) * T42) & (d < 15.70 - (ax - 2.15) * T17); b = (ax < np.clip(.33 * d, 0, 2.15)) & (d < 16)
    im = np.where((w | b)[..., None], np.array((172, 164, 148.)) * (1 - k[..., None]) + 34 * k[..., None], 255); Image.fromarray(im.astype(np.uint8)).save(os.path.join(HERE, "livery", "starscream_plan.png"))
