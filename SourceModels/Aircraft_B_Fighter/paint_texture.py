"""AeroSim VR airframe paint (2026-11-25): original two-tone grey scheme with panel lines, access panels, walkway
areas and light weathering, painted procedurally to match the planar UV layout in build_airframe_v2.py (QUAD,
PAINT_S = 1/40 UV per metre). No insignia, markings or anything copied from a real aircraft or game.

Writes the Unity textures in place (same file names and GUIDs):
  Art/Aircraft/FA18Inspired/Textures/FA18Inspired_BaseColor.png  (2048 sRGB)
  Art/Aircraft/FA18Inspired/Textures/FA18Inspired_Normal.png     (2048 tangent-space, panel-line grooves)
Run inside Blender (live session via the MCP add-on): exec this file; it sets `result`."""
import bpy, numpy as np

OUT = r"C:\Users\Mustafa\VRFS\Assets\AeroSimVR\Art\Aircraft\FA18Inspired\Textures"
N = 2048
S = 40.0                      # metres per UV unit (PAINT_S = 1/40)
D0 = -9.40                    # nose tip y (Blender)
PX = N / S                    # pixels per metre (51.2)
LINE = 0.7 / PX               # panel-line half width in metres (~2 px lines)

u = (np.arange(N) + 0.5) / N
U, V = np.meshgrid(u, u)      # rows = v (Blender images start bottom-left)
col = np.zeros((N, N, 3), np.float32)
height = np.ones((N, N), np.float32)
rng = np.random.default_rng(20261125)


def quad_mask(cu, cv):
    return (np.abs(U - cu) < 0.25) & (np.abs(V - cv) < 0.25)


def world(cu, cv):
    return (U - cu) * S, (V - cv) * S          # (a, b): top/bottom (y, x); side (y, z); front (x, z)


def Y(d): return D0 + d


def groove(mask):
    height[mask] = np.minimum(height[mask], 0.0)


def hline(a, b, at, a0, a1, region):
    groove(region & (np.abs(b - at) < LINE) & (a > a0) & (a < a1))


def vline(a, b, at, b0, b1, region):
    groove(region & (np.abs(a - at) < LINE) & (b > b0) & (b < b1))


def saw(a, b, at, b0, b1, region, amp=0.13, period=0.42):
    """Sawtooth joint across the airframe (2026-12-25)."""
    z = amp * np.abs((b / period) % 2.0 - 1.0)
    groove(region & (np.abs(a - at - z) < LINE * 1.7) & (b > b0) & (b < b1))


def rect(a, b, a0, a1, b0, b1, region):
    for at in (b0, b1): hline(a, b, at, a0, a1, region)
    for at in (a0, a1): vline(a, b, at, b0, b1, region)


STATIONS = [1.75, 3.3, 8.5, 9.7, 11.1, 12.5, 13.9, 15.2, 16.3]    # fuselage frame lines (d from the nose)

# ---------------- top (faces facing up) ----------------
tm = quad_mask(0.25, 0.75); a, b = world(0.25, 0.75)          # a = y, b = x
col[tm] = (0.47, 0.49, 0.52)
for d in STATIONS:
    saw(a, b, Y(d), -1.38, 1.38, tm & ((a < Y(3.4)) | (a > Y(8.4))))
hline(a, b, 0.0, Y(8.4), Y(16.6), tm)                          # spine centre line
for s_ in (1, -1):
    hline(a, b, s_ * 0.55, Y(8.0), Y(15.0), tm)                # engine bay doors
    for x in (2.9, 4.65, 5.5):                                 # wing panel / fold lines (chordwise)
        vline(b, a, s_ * x, Y(9.2 + (x - 1.98) * 0.554), Y(13.3), tm)
    hline(a, b, s_ * 3.4, Y(9.6), Y(12.6), tm)                 # spar line (spanwise)
    rect(a, b, Y(10.2), Y(12.2), s_ * 1.45 - 0.25, s_ * 1.45 + 0.25, tm)   # walkway
    walk = tm & (a > Y(10.2)) & (a < Y(12.2)) & (np.abs(b - s_ * 1.45) < 0.25)
    col[walk] *= 0.86
    rect(a, b, Y(5.9), Y(6.6), s_ * 0.72 - 0.08, s_ * 0.72 + 0.08, tm)     # small access panels beside the canopy
    hline(a, b, s_ * 2.45, Y(15.2), Y(17.8), tm)                # stabilator panel line
# ---------------- underside ----------------
bm_ = quad_mask(0.75, 0.75); a, b = world(0.75, 0.75)
col[bm_] = (0.60, 0.61, 0.63)
for d in STATIONS:
    saw(a, b, Y(d), -1.3, 1.3, bm_)
hline(a, b, 0.0, Y(1.0), Y(16.8), bm_)
for s_ in (1, -1):
    rect(a, b, Y(10.9), Y(12.6), s_ * 0.45, s_ * 1.20, bm_)    # gear bay doors
    rect(a, b, Y(3.7), Y(5.5), -0.24, 0.24, bm_)               # nose gear door
    for x in (2.9, 4.65):
        vline(b, a, s_ * x, Y(9.2 + (x - 1.98) * 0.554), Y(13.3), bm_)
# ---------------- sides (faces facing left/right) ----------------
sm = quad_mask(0.25, 0.25); a, b = world(0.25, 0.25)          # a = y, b = z
top_c, bot_c = np.array((0.48, 0.50, 0.53)), np.array((0.60, 0.61, 0.63))
t = np.clip((b + 0.35) / 0.9, 0, 1)[..., None]                 # countershading: lighter low, darker high
col[sm] = (bot_c * (1 - t) + top_c * t)[sm]
for d in STATIONS:
    below = 0.45 if 3.4 < d < 7.8 else 1.0
    saw(a, b, Y(d), -0.98, below, sm)
vline(a, b, Y(1.75), -0.75, 0.55, sm)                            # radome joint ring
hline(a, b, -0.10, Y(2.4), Y(8.0), sm)                         # chine line
hline(a, b, -0.45, Y(3.0), Y(16.0), sm)                        # lower body line
for (d0, d1, z0, z1) in ((2.6, 3.2, -0.30, 0.0), (8.6, 9.4, -0.62, -0.25), (12.6, 13.6, 0.20, 0.55),
                         (14.4, 15.6, -0.40, 0.0), (4.0, 4.9, -0.40, -0.10), (16.4, 17.0, -0.30, 0.2)):
    rect(a, b, Y(d0), Y(d1), z0, z1, sm)
for z in (1.05, 1.70, 2.35):                                   # fin skin lines
    hline(a, b, z, Y(13.0 + (z - 0.5) * 0.8), Y(15.9 + (z - 0.5) * 0.2), sm)
# ---------------- front / back faces ----------------
fm = quad_mask(0.75, 0.25)
col[fm] = (0.54, 0.55, 0.58)
# ---------------- dark and brown patches (intake ducts, nozzles) ----------------
col[(U > 0.95) & (V < 0.05)] = (0.06, 0.06, 0.07)
col[(U > 0.95) & (V > 0.05) & (V < 0.10)] = (0.30, 0.25, 0.22)

# ---------------- weathering ----------------
def smooth_noise(scale, amp):
    g = rng.standard_normal((scale, scale)).astype(np.float32)
    idx = np.linspace(0, scale - 1, N)
    i0 = np.floor(idx).astype(int); i1 = np.minimum(i0 + 1, scale - 1); f = (idx - i0)[None, :]
    rows = g[:, i0] * (1 - f) + g[:, i1] * f
    fr = (idx - i0)[:, None]
    return (rows[i0, :] * (1 - fr) + rows[i1, :] * fr) * amp

noise = 1.0 + smooth_noise(64, 0.018) + smooth_noise(256, 0.010) + rng.standard_normal((N, N)).astype(np.float32) * 0.006
col *= noise[..., None]
lines = height < 0.5
col[lines] *= 0.62                                             # panel lines read darker
col = np.clip(col, 0, 1)

# ---------------- normal map from grooves ----------------
h = height.copy()
for _ in range(2):                                             # soften the groove edges
    h = (h + np.roll(h, 1, 0) + np.roll(h, -1, 0) + np.roll(h, 1, 1) + np.roll(h, -1, 1)) / 5.0
strength = 0.7
dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength
dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * strength
nz = np.ones_like(h)
ln = np.sqrt(dx * dx + dy * dy + nz * nz)
nrm = np.stack([-dx / ln, -dy / ln, nz / ln], -1) * 0.5 + 0.5


def save(name, rgb, colorspace):
    img = bpy.data.images.get(name) or bpy.data.images.new(name, N, N, alpha=False)
    if img.size[0] != N: img.scale(N, N)
    img.colorspace_settings.name = colorspace
    px = np.ones((N, N, 4), np.float32); px[..., :3] = rgb
    img.pixels.foreach_set(px.ravel())
    img.filepath_raw = OUT + "\\" + name; img.file_format = "PNG"; img.save()
    return img


save("FA18Inspired_BaseColor.png", col, "sRGB")
save("FA18Inspired_Normal.png", nrm, "Non-Color")
result = {"size": N, "line_pixels": int(lines.sum()), "out": OUT}
