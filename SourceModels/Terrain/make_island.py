"""Procedural island for the canyon missions: 48 x 48 km height field + baked colour map. Original, generated.
World frame: x -24..24 km, z -10..38 km. Airfield plain at height 0 round the runway (x 0, z -100..2900), sea at -12 m.
Outputs (Assets/AeroSimVR/Art/World): island_height.bytes (1025^2 uint16 LE, row = z), island.json, Island_Colour.png"""
import json, numpy as np
from PIL import Image
OUT = r"C:\Users\Mustafa\VRFS\Assets\AeroSimVR\Art\World"
N, SIZE, X0, Z0, SEA, LOW, HIGH = 1025, 48000., -24000., -10000., -12., -80., 2720.
rng = np.random.default_rng(63)
def up(a, n):
    """bicubic resize to n x n"""
    return np.asarray(Image.fromarray(np.ascontiguousarray(a, np.float32), "F").resize((n, n), Image.BICUBIC))
def band(cells, n=N):
    """isotropic noise with features about 1/cells of the map wide (Gaussian band in frequency), unit variance"""
    m = n if cells > 60 or n <= N else N; m2 = m + (m & 1)
    f = np.hypot(np.fft.fftfreq(m2, 1 / m2)[:, None], np.fft.rfftfreq(m2, 1 / m2)[None])
    a = np.fft.irfft2(np.fft.rfft2(rng.standard_normal((m2, m2)).astype(np.float32)) * np.exp(-((f - cells * .5) / (cells * .28)) ** 2), s=(m2, m2)).real[:m, :m]
    a = a / a.std(); return a if m == n else up(a, n)
def noise(cells, n=N): return band(cells, n) * .55
def fbm(cells, octaves, gain=.5, n=N): return sum(noise(cells * 2 ** o, n) * gain ** o for o in range(octaves))
def warp(a, amount, cells):
    """push the field sideways by low-frequency noise (breaks up regular shapes)"""
    j, i = np.meshgrid(np.arange(N), np.arange(N)); u, v = (np.clip(g0 + amount * (noise(cells) + .5 * noise(cells * 3)), 0, N - 1.01) for g0 in (i, j))
    a0, b0 = u.astype(int), v.astype(int); fu, fv = u - a0, v - b0
    return (a[a0, b0] * (1 - fu) + a[a0 + 1, b0] * fu) * (1 - fv) + (a[a0, b0 + 1] * (1 - fu) + a[a0 + 1, b0 + 1] * fu) * fv
def ridged(cells, octaves, gain=.48):
    """ridge noise; steep ground gets less fine detail (looks eroded: sharp crests, smooth valleys)"""
    out, gx, gy = 0, 0, 0
    for o in range(octaves):
        r = 1 - np.sqrt(np.tanh(band(cells * 2 ** o) * .75) ** 2 + .004); r = r * gain ** o
        dy, dx = np.gradient(r * 900, SIZE / (N - 1)); gx, gy = gx + dx, gy + dy
        out = out + r / (1 + .55 * (gx * gx + gy * gy))
    return out
def blur(a, r):
    """box blur x3 through cumulative sums"""
    for _ in range(3):
        for ax in (0, 1):
            p = np.pad(a, [(r + 1, r) if i == ax else (0, 0) for i in (0, 1)], mode="edge"); c = np.cumsum(p, ax, dtype=np.float64)
            k = 2 * r + 1; a = (np.take(c, range(k, c.shape[ax]), ax) - np.take(c, range(0, c.shape[ax] - k), ax)) / k
    return a
smooth = lambda e0, e1, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - e0) / (e1 - e0), 0, 1))
g = np.linspace(0, SIZE, N); X, Z = np.meshgrid(g + X0, g + Z0)
def spline(P, step=60.):
    P = np.array(P, float); Q = np.vstack([2 * P[0] - P[1], P, 2 * P[-1] - P[-2]]); out = []
    for i in range(1, len(Q) - 2):
        n = max(int(np.linalg.norm(Q[i + 1] - Q[i]) / step), 2); t = np.linspace(0, 1, n, endpoint=False)[:, None]
        a, b, c, d = Q[i - 1], Q[i], Q[i + 1], Q[i + 2]
        out.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3))
    return np.vstack(out + [P[-1:]])
# canyon: entrance -> lake; the river also runs from the entrance down to the sea
CANYON = [(2600, 8800), (3600, 10600), (2300, 12600), (-300, 13600), (-1600, 15400), (-200, 17300), (2600, 18200), (3900, 20000),
          (2700, 22000), (-300, 22900), (-2700, 24300), (-3300, 26300), (-3000, 28400)]
LAKE, LAKE_R, BASE = np.array([-3000., 30300.]), 1500., np.array([-600., 32300.])
RIVER = [(12500, -8600), (10200, -4500), (8200, -500), (7200, 3200), (4700, 6300)] + CANYON
can, riv = spline(CANYON), spline(RIVER)
def field(path):
    """distance to a path and the parameter (0..1) of the nearest point, on a coarse grid then upsampled"""
    M = 513; h = np.linspace(0, SIZE, M); x, z = np.meshgrid(h + X0, h + Z0); d = np.full(x.shape, 1e9); t = np.zeros(x.shape)
    for i, (px, pz) in enumerate(path[::2]):
        q = np.hypot(x - px, z - pz); m = q < d; d[m] = q[m]; t[m] = i / (len(path[::2]) - 1)
    return up(d, N), up(blur(t, 2), N)
dc, tc = field(can); dr, tr = field(riv)
# island outline
ang = np.hypot((X) / 1.04, (Z - 14000) / 1.02); coast = 19500 + 2300 * fbm(5, 5)
land = smooth(0, 3600, coast - ang)
# mountains grow to the north; coastal plain in the south
north = smooth(4500, 13000, Z + 2200 * noise(5)) * smooth(0, 7500, coast - ang)
rg = warp(ridged(7, 7), 14, 7); mount = (np.clip(rg - .45, 0, 9) * 1500 + 330 * fbm(5, 3) + 120) * north
hills = (70 + 85 * fbm(10, 5)) * smooth(2500, 9000, np.hypot(X, Z - 1400))
h = np.maximum(hills, 0) * land + np.maximum(mount, 0)
h = h * land - 60 * (1 - land)
# high ground either side of the canyon so the walls always stand
wall = 720 + 260 * fbm(12, 4); rise = smooth(0, .12, tc) * 1.
kw = rise * smooth(3400, 1500, dc); h = np.where(kw > .001, np.maximum(h, wall * kw), h)
h += 26 * fbm(60, 3) * north
# airfield plain
air = np.hypot(np.maximum(np.abs(X) - 900, 0), np.maximum(np.abs(Z - 1400) - 3000, 0))
h = np.where(h > 0, h * smooth(300, 3600, air), h) ; h = np.where(air < 200, -0.06, np.where((air < 1500) & (h > -6), np.maximum(h, -0.06), h))
# canyon carve: flat floor, steep stepped walls; width breathes along the way
floor_r = SEA + 1 + (tr ** 1.0) * 230
width = 300 + 70 * np.sin(tc * 38) + 45 * noise(26) + 70 * np.abs(noise(70)) + 34 * noise(150)
steep = 330 + 70 * noise(30) + 120 * np.abs(noise(95))
def carve(h, d, floor, half, run, power=1.35):
    k = np.clip((d - half) / run, 0, 6); lim = floor + 620 * np.where(k < 1, k ** power, 1 + (k - 1) * 1.4)
    return np.minimum(h, lim)
shelves = 26 * np.sin(h / 55.) + 40 * noise(130)
incan = smooth(0, .03, tc) * (dc < 4000)
h = np.where(incan > .02, carve(h + shelves * smooth(4000, 400, dc) * rise, dc, floor_r + 9 + 6 * noise(70), width, steep), h)
# river bed everywhere along the river (valley in the plain)
valley = carve(h, dr, floor_r + 5, 170, 900, 1.8); h = np.where(dc < 1500, h, np.where(tr < .52, np.minimum(h, valley), h))
bed = smooth(130, 60, dr); h = h * (1 - bed) + (floor_r - 7) * bed
h = np.where(coast - ang < 0, np.minimum(h, -30), h)
# lake basin and the base's flat ground
lake_level = SEA + 1 + 230 + 0.
dl = np.hypot(X - LAKE[0], Z - LAKE[1]) * (1 + .16 * noise(8))
h = np.minimum(h, lake_level + 6 + 700 * np.clip((dl - LAKE_R - 900) / 1500, 0, 6) ** 1.3)
h = np.where(dl < LAKE_R + 100, h * smooth(LAKE_R - 250, LAKE_R + 100, dl) + (lake_level - 25) * (1 - smooth(LAKE_R - 250, LAKE_R + 100, dl)), h)
db = np.hypot(X - BASE[0], Z - BASE[1]); fb = smooth(1500, 700, db); h = h * (1 - fb) + (lake_level + 14) * fb
# soften needle slopes a little (thermal erosion, few passes), not in the floor
for _ in range(10):
    s = blur(h, 1); steepness = np.hypot(*np.gradient(h, SIZE / (N - 1))); h = np.where(steepness > 1.5, .6 * h + .4 * s, h)
h = np.where(air < 200, -0.06, h)
edge = smooth(0, 1500, np.minimum(np.minimum(X - X0, X0 + SIZE - X), np.minimum(Z - Z0, Z0 + SIZE - Z))); h = h * edge - 60 * (1 - edge)
h = np.clip(h, LOW + 1, HIGH - 1)
# chunks far from the action only get half resolution, so their collision matches their visible mesh
C = 64; fine = np.zeros((16, 16), bool)
for j in range(16):
    for i in range(16):
        s = (slice(j * C, j * C + C + 1), slice(i * C, i * C + C + 1)); fine[j, i] = dc[s].min() < 1500 or dl[s].min() < 2300 or air[s].min() < 500
for j in range(16):
    for i in range(16):
        if fine[j, i]: continue
        s = (slice(j * C, j * C + C + 1), slice(i * C, i * C + C + 1)); b = h[s].copy()
        b[1::2, ::2] = (b[:-1:2, ::2] + b[2::2, ::2]) / 2; b[:, 1::2] = (b[:, :-1:2] + b[:, 2::2]) / 2
        # keep shared borders with fine neighbours untouched
        if j and fine[j - 1, i]: b[0] = h[s][0]
        if j < 15 and fine[j + 1, i]: b[-1] = h[s][-1]
        if i and fine[j, i - 1]: b[:, 0] = h[s][:, 0]
        if i < 15 and fine[j, i + 1]: b[:, -1] = h[s][:, -1]
        h[s] = b
q = np.round((h - LOW) / (HIGH - LOW) * 65535).astype("<u2"); open(OUT + r"\island_height.bytes", "wb").write(q.tobytes())
# ---------- colour map ----------
M = 4096; H = up(h, M); cell = SIZE / M
gz, gx = np.gradient(H, cell); slope = np.hypot(gx, gz); n1, n2, n3 = fbm(90, 4, .6, M), fbm(400, 3, .6, M), fbm(14, 4, .5, M)
def mix(a, b, k): return a * (1 - k[..., None]) + b * k[..., None]
c = np.zeros((M, M, 3)); c[:] = (.235, .29, .13)
c = mix(c, np.array((.34, .33, .17)), smooth(-.4, .9, n3 + .5 * n1))                      # dry grass
c = mix(c, np.array((.115, .17, .085)), smooth(.15, .55, n1 * .5 + n3 * .6 + .15) * smooth(.75, .45, slope) * smooth(1000, 650, H + 120 * n1))  # forest
rock = np.array((.43, .385, .335)) * (1 + .13 * np.sin(H / 13. + 2.2 * n1) + .11 * n2)[..., None]
c = mix(c, rock, smooth(.5, .85, slope + .12 * n2)); c = mix(c, rock * .95, smooth(700, 1000, H + 150 * n1) * .8)
c = mix(c, np.array((.87, .90, .95)) * (1 + .03 * n2)[..., None], smooth(520, 820, H + 170 * n1 + 60 * n2 + up(np.asarray(Z), M) * .008 - 180) * smooth(1.25, .8, slope + .15 * n2))
c = mix(c, np.array((.55, .49, .37)), smooth(3, -4, H) * smooth(.4, .2, slope) * smooth(900, 500, up(np.maximum(coast - ang, 0), M)))       # beaches
DR, DL = up(dr, M), up(dl, M); c = mix(c, np.array((.37, .35, .31)), smooth(190, 95, DR) * .85 * smooth(SEA - 2, SEA + 2, H))            # gravel banks
c = mix(c, np.array((.33, .32, .30)), smooth(620, 480, up(db, M)))
ao = np.clip(1 + sum(w * np.minimum((H - blur(H, r)) / (r * cell), .12) for r, w in ((3, .9), (10, 1.1), (34, 1.4))), .62, 1.15)
c = c * (ao * (1 + .07 * n2))[..., None]
im = Image.fromarray((np.clip(c, 0, 1) ** (1 / 1.0) * 255).astype(np.uint8)); im = im.transpose(Image.FLIP_TOP_BOTTOM); im.save(OUT + r"\Island_Colour.png")
samp = lambda p: float(h[int(round((p[1] - Z0) / SIZE * (N - 1))), int(round((p[0] - X0) / SIZE * (N - 1)))])
lev = lambda i, n: float(SEA + 1 + 230 * i / (n - 1))
off = len(riv) - len(can)
json.dump(dict(n=N, size=SIZE, x0=X0, z0=Z0, sea=SEA, low=LOW, high=HIGH, lakeLevel=lake_level, lake=LAKE.tolist(), lakeR=LAKE_R, base=[*BASE.tolist(), samp(BASE)],
     fine=[int(v) for v in fine.ravel()],
     river=[v for i, (x, z) in enumerate(riv) for v in (float(x), lev(i, len(riv)), float(z))],
     canyon=[v for i, (x, z) in enumerate(can) for v in (float(x), lev(i + off, len(riv)), float(z))]), open(OUT + r"\island.json", "w"))
# preview: colour x hillshade
L = np.clip((1 * np.ones_like(H) + .55 * (-gx) * -1 + .6 * gz * -1) / np.sqrt(1 + slope ** 2), .15, 1.5) * .8
pv = np.clip(c * L[..., None] * 1.35, 0, 1) ** .8; pv[H < SEA] = (.08, .2, .3); pv[(DL < LAKE_R + 60) & (H < lake_level)] = (.1, .25, .35)
Image.fromarray((pv * 255).astype(np.uint8)).transpose(Image.FLIP_TOP_BOTTOM).resize((1100, 1100), Image.LANCZOS).save(r"D:\AeroSimVR\02_Models\Terrain\preview.png")
prof = [round(samp(p)) for p in can[::25]]; side = [round(max(samp(p + np.array(o)) for o in ((900, 0), (-900, 0), (0, 900), (0, -900)))) for p in can[::25]]
print("max", h.max(), "floor", prof, "rim", side, "fine", int(fine.sum()), "runway", h[int(10000 / SIZE * 1024):int(13000 / SIZE * 1024), 512].min(), h[int(10000 / SIZE * 1024):int(13000 / SIZE * 1024), 512].max())
