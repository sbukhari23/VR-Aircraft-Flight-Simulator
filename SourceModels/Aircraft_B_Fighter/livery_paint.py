"""AeroSim VR livery pipeline, step 2 (2026-12-10): paint a livery in 3D onto the existing paint atlas.

Reads livery_maps.npz (world position, world normal, ambient occlusion and coverage per atlas texel, written by
livery_bake_maps.py), keeps the panel-line grooves from the current normal map (darkened in the colour) and the dark
intake/nozzle texels from the original grey paint, and writes a new base colour. All schemes are original designs
made for this project: no insignia, national markings, unit markings or anything taken from a real aircraft or game.

    python livery_paint.py <scheme> [out.png]       schemes: ember (current), splinter, display, aggressor
Without out.png it writes the Unity texture Art/Aircraft/FA18Inspired/Textures/FA18Inspired_BaseColor.png.
Blender coordinates: nose -Y (tip at y -9.4), up +Z, pilot's left +X, metres.
"""
import os, sys
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
TEX = r"C:\Users\Mustafa\VRFS\Assets\AeroSimVR\Art\Aircraft\FA18Inspired\Textures"
ORIGINAL = os.path.join(HERE, "livery", "original_grey_BaseColor.png")   # the 2026-11-25 paint (kept for its dark texels)
AO_STRENGTH = 0.55
GROOVE_DARKEN = 0.45


def srgb_to_lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def lin_to_srgb(c): return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(np.clip(c, 0, None), 1 / 2.4) - 0.055)


def load_png(path):   # -> float (N, N, 3), rows bottom-up like Blender pixels
    return np.asarray(Image.open(path).convert("RGB"), np.float32)[::-1] / 255.0


def value_noise(p, scale, seed):
    """Smooth 3D value noise in [-1, 1] at world points p (..., 3)."""
    q = p * scale
    i0 = np.floor(q).astype(np.int64); f = q - i0
    f = f * f * (3 - 2 * f)
    def h(ix, iy, iz):
        v = (ix * 73856093) ^ (iy * 19349663) ^ (iz * 83492791) ^ (seed * 2654435761)
        v = (v ^ (v >> 13)) * 1274126177
        return ((v ^ (v >> 16)) & 0xFFFF).astype(np.float32) / 32767.5 - 1.0
    out = 0.0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[..., 0] if dx else 1 - f[..., 0]) * (f[..., 1] if dy else 1 - f[..., 1]) * (f[..., 2] if dz else 1 - f[..., 2])
                out = out + w * h(i0[..., 0] + dx, i0[..., 1] + dy, i0[..., 2] + dz)
    return out


def splinter(p, palette, weights, seed, planes=11):
    """Hard-edged polygonal camouflage: regions cut by random, mostly vertical planes through the airframe."""
    rng = np.random.default_rng(seed)
    code = np.zeros(p.shape[:-1], np.int64)
    for k in range(planes):
        th = rng.uniform(0, np.pi)
        d = np.array([np.cos(th), np.sin(th), rng.uniform(-0.35, 0.35)])
        c = rng.uniform([-5, -8, -0.5], [5, 7, 2.5])
        code |= ((p - c) @ d > 0).astype(np.int64) << k
    hv = (code * 2654435761 + seed) % 1000003 / 1000003.0
    cum = np.cumsum(weights) / np.sum(weights)
    idx = np.searchsorted(cum, hv)
    return np.asarray(palette, np.float32)[np.clip(idx, 0, len(palette) - 1)]


def smooth(e0, e1, x): t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)


def band(x, a, b, soft=0.01): return smooth(a - soft, a + soft, x) * (1 - smooth(b - soft, b + soft, x))


def mix(base, colour, w):
    return base * (1 - w[..., None]) + np.asarray(colour, np.float32) * w[..., None]


class Parts:
    """Region masks from position and normal (approximate, shared by all schemes)."""
    def __init__(self, p, n):
        x, y, z = p[..., 0], p[..., 1], p[..., 2]
        ax = np.abs(x)
        self.x, self.y, self.z, self.ax = x, y, z, ax
        self.up, self.down = n[..., 2], -n[..., 2]
        self.under = smooth(-0.15, -0.55, n[..., 2])                       # 1 on down-facing skin
        self.fin = (z > 0.75) & (ax > 0.75) & (ax < 2.4) & (y > 2.2)           # canted fins and rudders
        self.wing = (ax > 1.95) & (z < 0.45) & (y > -0.5) & (y < 4.6)          # wings, flaps, ailerons, tip rails
        self.stab = (ax > 0.9) & (y > 4.9) & (z < 0.3)
        self.radome = y < -7.65; self.store = (z < -0.20) | (ax > 6.42)
        # anti-glare panel on the deck ahead of the windscreen (up-facing, tapers toward the nose)
        self.antiglare = (y > -7.65) & (y < -6.2) & (self.up > 0.45) & (ax < 0.20 + 0.10 * (y + 7.65))
        self.y_fin_le = 3.5 + 0.992 * (z - 0.40)                               # fin leading edge at height z
        # the fins cant 20° outward, so their inner faces point slightly down: keep them in the upper scheme
        self.under = self.under * (~self.fin)


def scheme_splinter(p, n, P):
    top = splinter(p, [(0.60, 0.62, 0.64), (0.47, 0.50, 0.53), (0.35, 0.38, 0.42)], [0.38, 0.36, 0.26], seed=7)
    col = mix(top, (0.71, 0.72, 0.73), P.under)
    col = mix(col, (0.17, 0.18, 0.20), P.antiglare.astype(np.float32))
    col = mix(col, (0.29, 0.30, 0.32), P.radome.astype(np.float32))
    # fin caps: dark tip with a signal-orange pinstripe; matching pinstripe inboard of the wing tips and on the stabs
    fin_cap = P.fin & (P.z > 2.80)
    col = mix(col, (0.20, 0.21, 0.23), fin_cap.astype(np.float32))
    col = mix(col, (0.90, 0.36, 0.08), (P.fin & (band(P.z, 2.70, 2.78) > 0.5)).astype(np.float32))
    col = mix(col, (0.90, 0.36, 0.08), (P.wing & (band(P.ax, 6.05, 6.13) > 0.5)).astype(np.float32))
    col = mix(col, (0.20, 0.21, 0.23), (P.wing & (P.ax > 6.13)).astype(np.float32))
    return col


def scheme_display(p, n, P):
    navy, gold, white = (0.035, 0.045, 0.10), (0.88, 0.64, 0.20), (0.86, 0.87, 0.88)
    col = np.empty(p.shape, np.float32); col[:] = navy
    col = mix(col, white, P.under)
    top = P.up > 0.15
    # wing sweep: gold band parallel to the leading edge (0.55-0.95 m aft of it), white pinstripe behind it
    le = -0.1 + (P.ax - 1.8) * (2.579 / 4.85)
    dy = P.y - le
    wing_top = P.wing & top
    col = mix(col, gold, (wing_top & (dy > 0.55) & (dy < 0.95)).astype(np.float32))
    col = mix(col, white, (wing_top & (dy > 1.02) & (dy < 1.10)).astype(np.float32))
    col = mix(col, gold, (P.wing & (P.ax > 6.25)).astype(np.float32))                  # gold tips
    # fuselage: gold collar behind the radome with white pinstripes, gold spine line behind the canopy
    col = mix(col, white, (band(P.y, -8.30, -8.22) > 0.5).astype(np.float32) * (1 - P.under))
    col = mix(col, gold, (band(P.y, -8.20, -7.85) > 0.5).astype(np.float32) * (1 - P.under))
    col = mix(col, white, (band(P.y, -7.83, -7.75) > 0.5).astype(np.float32) * (1 - P.under))
    spine = (P.ax < 0.07) & top & (P.y > -2.4) & (P.y < 6.2) & ~P.fin
    col = mix(col, gold, spine.astype(np.float32))
    # fins: swept gold band and a white pinstripe, navy rudder
    dfin = P.y - P.y_fin_le
    col = mix(col, gold, (P.fin & (dfin > 0.30) & (dfin < 0.70)).astype(np.float32))
    col = mix(col, white, (P.fin & (dfin > 0.76) & (dfin < 0.84)).astype(np.float32))
    col = mix(col, gold, (P.stab & top & (P.ax > 2.6)).astype(np.float32))              # stab tips
    # underside: navy arrowhead pointing forward
    arrow = (P.under > 0.5) & (P.y > -3.0) & (P.y < 2.5) & (P.ax < 0.45 + 0.30 * (P.y + 3.0)) & (P.ax > 0.30 * (P.y + 3.0) - 0.25)
    col = mix(col, navy, arrow.astype(np.float32))
    col = mix(col, (0.03, 0.035, 0.05), P.radome.astype(np.float32))
    return col


def scheme_aggressor(p, n, P):
    top = splinter(p, [(0.58, 0.66, 0.74), (0.38, 0.48, 0.60), (0.21, 0.28, 0.40)], [0.36, 0.38, 0.26], seed=23)
    col = mix(top, (0.74, 0.78, 0.82), P.under)
    col = mix(col, (0.12, 0.15, 0.21), P.antiglare.astype(np.float32))
    col = mix(col, (0.17, 0.21, 0.28), P.radome.astype(np.float32))
    col = mix(col, (0.92, 0.93, 0.94), (P.fin & (band(P.z, 2.66, 2.74) > 0.5)).astype(np.float32))
    col = mix(col, (0.80, 0.12, 0.10), (P.fin & (P.z > 2.74)).astype(np.float32))
    col = mix(col, (0.80, 0.12, 0.10), (P.wing & (P.ax > 6.2)).astype(np.float32))
    return col


def scheme_ember(p, n, P):
    """"Ember Wake" (2026-12-25), our own design: graphite upper sides in long sawtooth facets, pale underside, light
    edge strips like radar-absorbing paint, and fins that burn from dark roots to ember-orange facets at the tips."""
    def tri(v, w): return np.abs((v / w) % 2.0 - 1.0)
    f = np.float32
    graphite, slate, steel, pale, edge = (0.185, 0.200, 0.222), (0.300, 0.322, 0.350), (0.425, 0.452, 0.485), (0.600, 0.625, 0.650), (0.500, 0.520, 0.540)
    ember, amber, deep = (0.930, 0.330, 0.045), (0.985, 0.590, 0.110), (0.520, 0.105, 0.030)
    col = np.empty(p.shape, np.float32); col[:] = slate
    # facets: two families of swept bands with sawtooth borders
    sweep = P.y - 0.62 * P.ax + 0.34 * tri(P.x, 0.85)
    col = mix(col, graphite, ((sweep > -6.9) & (sweep < -4.2)).astype(f)); col = mix(col, steel, ((sweep > -2.9) & (sweep < -0.9)).astype(f))
    col = mix(col, graphite, ((sweep > 1.1) & (sweep < 2.9)).astype(f)); col = mix(col, steel, ((sweep > 5.0) & (sweep < 5.8)).astype(f))
    # edge strips along the leading and trailing edges of wings and tails, and the leading edge extension
    le = -0.30 + np.maximum(P.ax - 1.98, 0) * 0.5543 - 0.13 * (P.ax > 4.65); dle = P.y - le
    col = mix(col, edge, (P.wing & ((dle < 0.20 + 0.10 * tri(P.x, 0.40)) | (P.y > 3.88 - np.maximum(P.ax - 1.98, 0) * 0.077 - 0.08 * tri(P.x, 0.40)))).astype(f))
    # ember slash across each outer wing, parallel to the leading edge, with a thin amber line behind it
    outer = P.wing & (P.ax > 4.80) & (P.up > 0.0)
    col = mix(col, ember, (outer & (dle > 0.62) & (dle < 1.02) & (P.ax < 6.16)).astype(f)); col = mix(col, amber, (outer & (dle > 1.10) & (dle < 1.16) & (P.ax < 6.16)).astype(f))
    # ember lines along the back, between the spine and the wing root
    back = (P.y > -0.6) & (P.y < 4.4) & (P.up > 0.35) & (P.z > 0.30) & ~P.fin
    col = mix(col, ember, (back & (band(P.ax, 0.86, 0.91) > 0.5)).astype(f))
    # fins: facets climbing from deep red to ember and amber
    h = np.clip((P.z - 0.45) / 2.30, 0, 1); k = h + 0.17 * tri(P.y + 0.55 * P.z, 0.62) - 0.08
    fin = P.fin
    col = mix(col, graphite, fin.astype(f)); col = mix(col, deep, (fin & (k > 0.46)).astype(f)); col = mix(col, ember, (fin & (k > 0.62)).astype(f))
    col = mix(col, amber, (fin & (k > 0.93)).astype(f)); col = mix(col, edge, (fin & (P.y - P.y_fin_le < 0.13)).astype(f))
    # underside, nose, stores
    under = P.under * (P.z > -0.86); col = mix(col, pale, under); col = mix(col, (0.120, 0.128, 0.142), P.antiglare.astype(f))
    col = mix(col, (0.255, 0.268, 0.285), P.radome.astype(f)); col = mix(col, ember, ((band(P.y, -7.66, -7.60) > 0.5) & (P.up > -0.4)).astype(f))
    tank = (P.z < -0.88) & (P.ax < 0.40) & (P.y > -2.85) & (P.y < 2.7); col = mix(col, slate, tank.astype(f)); col = mix(col, ember, (tank & (band(P.y, -1.42, -1.34) > 0.5)).astype(f))
    # missiles: light grey with an ember band behind the seeker
    store = np.zeros(P.ax.shape, bool)
    for x, z0, z1, y0, y1, r in ((6.51, -.45, .05, 0.42, 3.48, .22), (4.78, -.75, -.33, -.15, 3.30, .22), (3.50, -.65, -.23, -.75, 2.72, .22), (2.56, -.55, -.18, -.66, 1.84, .175), (2.14, -.55, -.18, -.66, 1.84, .175)):
        m = (np.abs(P.ax - x) < r) & (P.z > z0) & (P.z < z1) & (P.y > y0) & (P.y < y1) & P.store; store |= m
        col = mix(col, (0.66, 0.68, 0.70), m.astype(f)); col = mix(col, ember, (m & (band(P.y, y0 + .55, y0 + .64) > 0.5)).astype(f))
    gear = (P.z < -0.98) & ~tank; return mix(col, (0.62, 0.64, 0.66), gear.astype(f))


SCHEMES = {"ember": scheme_ember, "splinter": scheme_splinter, "display": scheme_display, "aggressor": scheme_aggressor}


def paint(name):
    m = np.load(os.path.join(HERE, "livery_maps.npz"))
    p, n, ao, cov = m["pos"], m["nrm"], m["ao"], m["cov"]
    nl = np.linalg.norm(n, axis=-1, keepdims=True); n = n / np.maximum(nl, 1e-6)
    P = Parts(p, n)
    col = SCHEMES[name](p, n, P)
    # light weathering in world space (large blotches + fine grain)
    col = col * (1.0 + 0.035 * value_noise(p, 0.7, 3) + 0.018 * value_noise(p, 4.0, 5))[..., None]
    lin = srgb_to_lin(np.clip(col, 0, 1))
    shade = 1.0 - AO_STRENGTH * (1.0 - np.clip(ao, 0, 1))
    nt = load_png(os.path.join(TEX, "FA18Inspired_Normal.png")) * 2 - 1
    groove = np.clip((0.995 - nt[..., 2]) / 0.06, 0, 1)
    lin = lin * (shade * (1 - GROOVE_DARKEN * groove))[..., None]
    out = lin_to_srgb(lin)
    if os.path.exists(ORIGINAL):              # intake ducts and nozzles keep the original dark / burnt texels
        old = load_png(ORIGINAL)
        lum = old @ np.array([0.2126, 0.7152, 0.0722], np.float32)
        burnt = (old[..., 0] - old[..., 2] > 0.05) & (lum < 0.35)
        keep = (lum < 0.10) | burnt
        out[keep] = old[keep]
    return np.clip(out, 0, 1), float(cov.mean())


if __name__ == "__main__":
    scheme = sys.argv[1] if len(sys.argv) > 1 else "splinter"
    path = sys.argv[2] if len(sys.argv) > 2 else os.path.join(TEX, "FA18Inspired_BaseColor.png")
    img, coverage = paint(scheme)
    Image.fromarray((img[::-1] * 255 + 0.5).astype(np.uint8), "RGB").save(path)
    print("LIVERY", scheme, path, "coverage", round(coverage, 3))
