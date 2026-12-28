"""Band-limited, compressed, slightly noisy radio sound for the spoken lines; writes Audio/Radio/*.wav and radio_lines.json for Unity.
Pieces of a composed call have no key click where the next piece follows."""
import os, json, wave, numpy as np
D = os.path.dirname(os.path.abspath(__file__)) + "/"; O = os.environ.get("AEROSIM_ASSETS", "C:/Users/Mustafa/VRFS/Assets") + "/AeroSimVR/Audio/Radio/"; os.makedirs(O, exist_ok=True)
g = np.random.default_rng(3); R = 16000; tot = 0; PITCH = dict(W=.93, A=1.07, B=.92)
lines = json.load(open(D + "radio_lines.json"))["lines"]
for l in lines:
    w = wave.open(D + "raw/" + l["id"] + ".wav"); r = w.getframerate(); x = np.frombuffer(w.readframes(w.getnframes()), "<i2").astype(float) / 32768
    if w.getnchannels() == 2: x = x[::2]
    x = np.interp(np.arange(0, len(x), r * PITCH.get(l["voice"], 1.) / R), np.arange(len(x)), x)
    a = np.nonzero(np.abs(x) > .01)[0]; start, end = l["click"] in ("both", "start"), l["click"] in ("both", "end")
    x = x[max(a[0] - (400 if start else 80), 0):a[-1] + (800 if end else 160)]; x = np.r_[np.zeros(1100 if start else 0), x, np.zeros(1500 if end else 640)]
    fr = np.fft.rfftfreq(len(x), 1 / R); x = np.fft.irfft(np.fft.rfft(x) / (1 + (380 / np.maximum(fr, 1)) ** 6) / (1 + (fr / 2900) ** 8), len(x))
    loud = np.abs(x) > .02 * np.abs(x).max(); x /= np.sqrt((x[loud] ** 2).mean()) * 5          # the same loudness for every voice
    x = np.tanh(3.2 * x) * .75 + .018 * g.standard_normal(len(x)); k = np.exp(-np.arange(900) / 220) * g.standard_normal(900) * .22
    if start: x[:900] += k
    if end: x[-900:] += k * np.linspace(1, 0, 900)
    x = np.clip(x * .80, -.95, .95); o = wave.open(O + l["id"] + ".wav", "wb"); o.setnchannels(1); o.setsampwidth(2); o.setframerate(R); o.writeframes((x * 32767).astype("<i2").tobytes()); o.close(); tot += len(x) / R
json.dump(dict(lines=[{k: l[k] for k in ("id", "speaker", "text")} for l in lines]), open(O + "radio_lines.json", "w"), indent=1)
have = {l["id"] + ".wav" for l in lines}; old = [f for f in os.listdir(O) if f.endswith(".wav") and f not in have]; print(len(lines), "lines", round(tot), "s; no longer used:", old)
