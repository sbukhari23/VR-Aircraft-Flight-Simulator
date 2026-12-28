"""F-22A airframe: paints base colour and normal map in 3D from f22_maps.npz (2026-12-25, airframe v3).

    python f22_paint.py [starscream|void|grey]
starscream: fan livery, warm grey with black markings from f22_starscream.py (default since 2026-12-25, private use).
void: "Void Shard", our own scheme: violet-black crystal facets, growing smaller towards nose, wing tips and fins, with thin
cyan fracture lines. grey: two-tone grey of the type. No insignia, serials or unit markings on either.
Blender coordinates: nose -Y (tip -8.45), up +Z, pilot's left +X.
"""
import sys
import os
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
TEX = r"C:\Users\Mustafa\VRFS\Assets\AeroSimVR\Art\Aircraft\F22Inspired\Textures"
os.makedirs(TEX, exist_ok=True)
m = np.load(os.path.join(HERE, "f22_maps.npz"))
p, n, reg, ao = m["pos"], m["nrm"], m["reg"], np.clip(m["ao"], 0, 1)
n = n / np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-6)
x, y, z = p[..., 0], p[..., 1], p[..., 2]; ax = np.abs(x); d = y + 8.45      # d = metres aft of the nose tip
T42, T17 = np.tan(np.radians(42)), np.tan(np.radians(17))


def lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def srgb(c): return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(np.clip(c, 0, None), 1 / 2.4) - 0.055)
def smooth(a, b, v): t = np.clip((v - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


def noise(scale, seed):
    q = p * scale; i0 = np.floor(q).astype(np.int64); f = q - i0; f = f * f * (3 - 2 * f); out = 0.0
    for k in range(8):
        dx, dy, dz = k & 1, k >> 1 & 1, k >> 2 & 1
        v = ((i0[..., 0] + dx) * 73856093) ^ ((i0[..., 1] + dy) * 19349663) ^ ((i0[..., 2] + dz) * 83492791) ^ (seed * 2654435761)
        v = (v ^ (v >> 13)) * 1274126177
        h = ((v ^ (v >> 16)) & 0xFFFF) / 32767.5 - 1.0
        out = out + (f[..., 0] if dx else 1 - f[..., 0]) * (f[..., 1] if dy else 1 - f[..., 1]) * (f[..., 2] if dz else 1 - f[..., 2]) * h
    return out.astype(np.float32)


SCHEME = sys.argv[1] if len(sys.argv) > 1 else "starscream"
C28, S28 = np.cos(np.radians(28)), np.sin(np.radians(28))
fin = (np.abs((ax - 1.50) * C28 - (z - .36) * S28) < .13) & (z > .47) & (d > 12.8)
tail = (d > 15.6) & (ax > 1.955) & ~fin & (z > -.25)
wing = (ax > 2.151) & (d > 8.4) & (z > -.5) & ~fin & ~tail
body = ~(fin | tail | wing)
wle, wte = 8.49 + (ax - 2.15) * T42, 15.70 - (ax - 2.15) * T17
h = (z - .36) / (2.89 * C28); fle, fte = 12.98 + h * 1.35, 17.07 - h * 1.30
sle = 17.19 - (4.42 - ax) * .92

# ---- grooves: distance (m) to the nearest panel joint; saw-tooth joints run along the 42 degree edges
tri = lambda v, per, amp: (np.abs(((v / per) % 1) - .5) * 2) * amp
lines = []
girth = np.where(np.abs(n[..., 2]) > .6, ax, z)
for d0, per, amp in ((1.10, .30, .10), (2.04, .36, .02), (6.20, .40, .14), (7.6, .48, .17), (9.1, .55, .20), (10.6, .55, .20), (12.0, .55, .16), (13.6, .48, .17), (14.6, .40, .10)):
    lines.append((body & ((d < 4.6) | (d > 6.0)), np.abs(d - d0 - tri(girth, per, amp)) * .8))
lines.append((body & (n[..., 2] > .3) & (d > 7.6) & (d < 14.8), np.abs(ax - 1.12)))
lines.append((body & (n[..., 2] > .3) & (d > 7.6) & (d < 14.8), np.abs(ax - .42)))
top_door = body & (n[..., 2] > .5)
lines.append((top_door & (np.abs(d - 7.0) < .30) & (np.abs(ax - .72) < .24), np.minimum(np.abs(np.abs(d - 7.0) - .28), np.abs(np.abs(ax - .72) - .22))))   # bleed doors behind the inlets
lines.append((body & (n[..., 2] > .3) & (x < 0) & (np.abs(d - 8.9) < .62) & (np.abs(ax - 1.55) < .13), np.minimum(np.abs(np.abs(d - 8.9) - .60), np.abs(np.abs(ax - 1.55) - .11))))   # gun door, right shoulder
for a in (7.25, 11.15): lines.append((body & (n[..., 2] < -.5) & (ax < .84), np.abs(d - a - tri(ax, .21, .08)) * .8))
for k in (.42, 2.35): lines.append((wing, np.abs(d - wle - k) * np.cos(np.radians(42))))
lines.append((wing, np.abs(d - wte + .95 + tri(ax, .5, .10)) * .8))
for a in (3.4, 5.2): lines.append((wing & (d > wle + .42) & (d < wte - .95), np.abs(ax - a - tri(d, .6, .07)) * .9))
lines.append((fin, np.abs(d - fle - .33) * .87)); lines.append((fin & (d > fle + .33) & (d < fte - 1.0), np.abs(z - 1.75 - tri(d, .5, .09)) * .85))
lines.append((tail, np.abs(d - sle - .36) * np.cos(np.radians(42))))
dist = np.full(d.shape, 9.0, np.float32)
for mask, v in lines: dist = np.where(mask, np.minimum(dist, v), dist)
paintmask = reg < .25
groove = np.clip(1 - dist / .011, 0, 1) * paintmask

# ---- colour
base, dark, light, edge = (np.array(c, np.float32) for c in ((.515, .54, .56), (.315, .34, .365), (.59, .61, .63), (.635, .65, .66)))
patch = noise(.42, 11) + .45 * noise(.95, 12)
w = smooth(.02, .30, patch) * smooth(-.35, .05, n[..., 2])               # dark patches on top and sides, plain below
col = base * (1 - w[..., None]) + dark * w[..., None]
u = smooth(-.2, -.6, n[..., 2])[..., None] * .75; col = col * (1 - u) + light * u
e = np.zeros_like(d)
e = np.where(wing & ((d < wle + .42) | (d > wte - .22)), 1, e); e = np.where(fin & ((d < fle + .33) | (d > fte - .16)), 1, e)
e = np.where(tail & (d < sle + .36), 1, e); e = np.where(body & (d < 1.55 + tri(girth, .30, .10)), .8, e)
col = col * (1 - .8 * e[..., None]) + edge * .8 * e[..., None]
if SCHEME == "void":
    # crystal facets: Voronoi cells of a jittered grid in plan (or side) view, the same on both sides of the aircraft
    def facets(u, v, cell, seed):
        iu, iv = np.floor(u / cell).astype(np.int64), np.floor(v / cell).astype(np.int64)
        d1 = np.full(u.shape, 9.0, np.float32); d2 = d1.copy(); cid = np.zeros(u.shape, np.float32)
        for a in (-1, 0, 1):
            for b in (-1, 0, 1):
                cu, cv = iu + a, iv + b
                k = (cu * 73856093) ^ (cv * 19349663) ^ (seed * 83492791); k = (k ^ (k >> 13)) * 1274126177; k = k ^ (k >> 16)
                r1, r2, r3 = (k & 1023) / 1023.0, (k >> 10 & 1023) / 1023.0, (k >> 20 & 255) / 255.0
                q = np.hypot((cu + .5 + .84 * (r1 - .5)) * cell - u, (cv + .5 + .84 * (r2 - .5)) * cell - v).astype(np.float32)
                near = q < d1; d2 = np.where(near, d1, np.minimum(d2, q)); cid = np.where(near, r3, cid); d1 = np.where(near, q, d1)
        return cid, (d2 - d1) * .5
    side = np.abs(n[..., 2]) < .45
    # shards point along the 42 degree edges: shear the plan so the cells stretch aft and outboard
    U = np.where(fin, h * 3.2, np.where(side & body, z * 1.5 + 9, ax * 1.25)); V = np.where(fin, (d - fle) * .8 + 40, (d - ax * .9) * .52)
    big, eb = facets(U, V, 1.15, 5); small, es = facets(U + 3.3, V, .46, 23)
    reach = np.where(wing, smooth(3.4, 6.2, ax), np.where(fin, smooth(.35, .95, h), np.where(tail, smooth(2.6, 4.2, ax), smooth(3.3, .4, d))))
    broken = reach + .35 * (big - .5) > .45                               # where the big facets have shattered into small ones
    cid, seam = np.where(broken, small, big), np.where(broken, es, eb)
    pal = np.array([(.060, .055, .085), (.095, .085, .140), (.135, .120, .205), (.085, .105, .150), (.205, .190, .300), (.330, .345, .430)], np.float32) * 1.35
    idx = np.digitize(np.clip(cid * (.80 + .20 * reach) + .16 * reach, 0, .999), [.24, .46, .64, .80, .93])
    col = pal[idx] * (1 + .10 * smooth(.0, .25, seam))[..., None]
    under = smooth(-.25, -.6, n[..., 2])[..., None]; col = col * (1 - .7 * under) + np.array((.115, .115, .150), np.float32) * .7 * under
    hot = (1 - smooth(.007, .014, seam)) * (.18 + .82 * smooth(.25, .75, reach)) * (1 - under[..., 0])                 # fracture lines
    col = col * (1 - hot[..., None]) + np.array((.16, .80, .88), np.float32) * hot[..., None]
    edge_l = (wing & (np.abs(d - wle - .10) < .035)) | (fin & (np.abs(d - fle - .07) < .028)) | (tail & (np.abs(d - sle - .08) < .03) & (ax > 2.9))
    col = np.where(edge_l[..., None], np.array((.16, .80, .88), np.float32), col)
    nose = body & (d < .95 + tri(girth, .30, .10)); col = np.where(nose[..., None], np.array((.075, .075, .095), np.float32), col)
if SCHEME == "starscream":
    import f22_starscream as S
    bare = np.array((.500, .482, .440), np.float32); ink = np.array((.048, .048, .055), np.float32)
    tone = noise(.55, 11) + .5 * noise(1.7, 12)
    col = bare * (1 + .055 * tone)[..., None]
    under = smooth(-.2, -.6, n[..., 2])[..., None]; col = col * (1 - .10 * under)
    trim = np.where(wing & (d > wte - .22), 1, 0) + np.where(fin & (d > fte - .16), 1, 0); col = col * (1 - .10 * np.clip(trim, 0, 1))[..., None]
    # 2026-12-27: the whole jet carries the marks, not only what is seen from above
    up_, down = smooth(.12, .34, n[..., 2]), smooth(.12, .34, -n[..., 2])
    k = np.where((wing | body) & (d > 4.2), S.plan(x, d) * up_ + S.belly(x, d) * down, 0)
    flank = body & (d > 4.2) & (d < 14.75); k = np.where(flank, np.maximum(k, np.where(x > 0, S.side(z, d, True), S.side(z, d, False)) * (1 - up_) * (1 - down)), k)
    k = np.where(fin & (np.abs(n[..., 0]) > .2), S.fin(np.clip(h, 0, 1), d - fle, fte - fle), k)
    k = np.where(tail & (np.abs(n[..., 2]) > .3) & (np.abs(d - sle - .55) < .05) & (ax > 2.6) & (ax < 3.9), 1, k)
    # worn paint: chips and scratches along the airflow let the metal through
    chips = smooth(.62, .74, noise(9.0, 31) * .6 + noise(23.0, 32) * .5 + .35 * noise(1.3, 33)); k = k * (1 - .8 * chips)
    col = col * (1 - k[..., None]) + ink * k[..., None]
col = col * (1 + .030 * noise(.8, 3) + .016 * noise(5.0, 5))[..., None]
soot = body & (d > 14.6); col = np.where(soot[..., None], col * (1 - .22 * smooth(14.6, 16.9, d))[..., None], col)
metal = np.array((.30, .275, .255), np.float32) * (1 + .10 * noise(7.0, 9) + .12 * np.sin(d * 42))[..., None]
col = np.where((reg >= .25)[..., None], metal, col); col = np.where((reg >= .75)[..., None], np.array((.045, .045, .05), np.float32), col)
for ya, za, ra in ((-2.45, -1.868, .302), (3.57, -1.760, .41)):            # tyres, by distance from the axles
    rr = np.hypot(y - ya, z - za); near = (z < -1.30) & (rr < ra * 1.06)
    col[near & (rr > ra * .62)] = (.055, .055, .06); col[near & (rr <= ra * .62)] = (.55, .56, .57)
out = srgb(lin(np.clip(col, 0, 1)) * ((1 - .55 * (1 - ao)) * (1 - .55 * groove))[..., None])
Image.fromarray((np.clip(out, 0, 1)[::-1] * 255 + .5).astype(np.uint8)).save(os.path.join(TEX, "F22Inspired_BaseColor.png"))

# ---- normal map: gradient of the groove depth in UV space
hgt = -groove * 1.6; gx = (np.roll(hgt, -1, 1) - np.roll(hgt, 1, 1)) * .5; gy = (np.roll(hgt, -1, 0) - np.roll(hgt, 1, 0)) * .5
nn = np.stack([-gx, -gy, np.ones_like(gx)], -1); nn /= np.linalg.norm(nn, axis=-1, keepdims=True)
Image.fromarray(((nn[::-1] * .5 + .5) * 255 + .5).astype(np.uint8)).save(os.path.join(TEX, "F22Inspired_Normal.png"))
print("F22_PAINT ok", TEX)
