"""
Water Balloon War — procedural audio (own work, no third-party samples).
Writes 16-bit mono WAVs into Assets/Audio/SFX and Assets/Audio/Music.

  python3 Audio/generate_audio.py

Everything is synthesised with numpy from oscillators, noise and envelopes, seeded so it is reproducible.
Style: sunny cartoon waterpark — pops, splashes, gurgles and whistles; a 132 BPM calypso battle loop with steel drums, a relaxed menu loop.
"""
import os, wave
import numpy as np

SR = 44100
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Audio")
rng = np.random.default_rng(42)


# ------------------------------------------------------------------ helpers
def t_axis(dur): return np.arange(int(SR * dur)) / SR

def sweep(f0, f1, dur, curve=1.0):
    """phase-accurate frequency sweep; returns phase array"""
    t = t_axis(dur); x = (t / dur) ** curve
    f = f0 + (f1 - f0) * x
    return 2 * np.pi * np.cumsum(f) / SR

def env(n, a=0.005, d=0.1, shape=4.0):
    """attack then exponential-ish decay over n samples"""
    t = np.arange(n) / SR
    att = np.clip(t / max(a, 1e-4), 0, 1)
    dec = np.exp(-np.maximum(t - a, 0) * shape / max(d, 1e-4))
    return att * dec

def adsr(n, a=0.01, d=0.08, s=0.6, r=0.1):
    e = np.full(n, s, dtype=float)
    na, nd, nr = int(a * SR), int(d * SR), int(r * SR)
    na = min(na, n); e[:na] = np.linspace(0, 1, na, endpoint=False)
    nd = min(nd, n - na); e[na:na + nd] = np.linspace(1, s, nd, endpoint=False)
    nr = min(nr, n); e[n - nr:] *= np.linspace(1, 0, nr)
    return e

def lowpass(x, cutoff):
    """one-pole low-pass (cutoff may be an array)"""
    cutoff = np.broadcast_to(np.asarray(cutoff, dtype=float), x.shape)
    a = 1 - np.exp(-2 * np.pi * cutoff / SR)
    y = np.empty_like(x); acc = 0.0
    for i in range(len(x)):
        acc += a[i] * (x[i] - acc); y[i] = acc
    return y

def highpass(x, cutoff): return x - lowpass(x, cutoff)

def noise(dur): return rng.uniform(-1, 1, int(SR * dur))

def square(phase, duty=0.5): return np.where((phase / (2 * np.pi)) % 1 < duty, 1.0, -1.0)

def tri(phase): return 2 * np.abs(2 * ((phase / (2 * np.pi)) % 1) - 1) - 1

def soft_clip(x, drive=1.5): return np.tanh(x * drive) / np.tanh(drive)

def norm(x, peak=0.9):
    m = np.max(np.abs(x)); return x * (peak / m) if m > 0 else x

def fade(x, ms_in=2, ms_out=8):
    x = x.copy(); a, b = int(SR * ms_in / 1000), int(SR * ms_out / 1000)
    if a: x[:a] *= np.linspace(0, 1, a)
    if b: x[-b:] *= np.linspace(1, 0, b)
    return x

def mix(*parts):
    n = max(len(p) for p in parts); out = np.zeros(n)
    for p in parts: out[:len(p)] += p
    return out

def place(buf, x, at):
    i = int(at * SR); j = min(len(buf), i + len(x)); buf[i:j] += x[:j - i]

def write(path, x, peak=0.9):
    x = norm(x, peak)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    data = (np.clip(x, -1, 1) * 32767).astype(np.int16)
    with wave.open(path, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(data.tobytes())
    print(f"  {os.path.relpath(path, ROOT):34s} {len(x) / SR:5.2f} s")

def note_hz(n): return 440.0 * 2 ** ((n - 69) / 12)   # MIDI note -> Hz


# ------------------------------------------------------------------ SFX
def splash(d, bright=1.0, drops=10, seed=0):
    """noise burst shaped like water hitting water, plus a few droplet plinks"""
    r = np.random.default_rng(seed)
    n = noise(d)
    body = lowpass(highpass(n, 250), np.linspace(5000 * bright, 900, len(n))) * env(len(n), 0.004, d * 0.55, 3)
    buf = body.copy()
    for k in range(drops):
        dd = 0.06; tt = t_axis(dd)
        f0 = r.uniform(900, 2200) * bright
        place(buf, np.sin(sweep(f0, f0 * 1.8, dd, 0.5)) * env(len(tt), 0.001, 0.04, 5) * r.uniform(0.1, 0.25), r.uniform(0.03, d * 0.8))
    return buf

def voice(f0, f1, d, vib=6.0, formant=1400):
    t = t_axis(d)
    ph = sweep(f0, f1, d, 0.7) + 0.08 * np.sin(2 * np.pi * vib * t) * 2 * np.pi
    x = sum(np.sin(k * ph) / k for k in range(1, 8))
    return lowpass(x, formant) * adsr(len(t), 0.02, 0.05, 0.85, d * 0.3)

def sfx():
    out = os.path.join(ROOT, "SFX")

    # throw: quick rising whoosh with a rubbery wobble
    d = 0.22; t = t_axis(d); n = noise(d)
    x = lowpass(highpass(n, 600), np.linspace(1500, 6000, len(n))) * env(len(n), 0.03, 0.15, 3)
    x += 0.25 * np.sin(sweep(300, 520, d) + 2 * np.sin(2 * np.pi * 30 * t)) * env(len(n), 0.01, 0.12, 3)
    write(f"{out}/WB_Throw.wav", fade(x), 0.5)

    # balloon pop: sharp latex snap + small splash
    snap = highpass(noise(0.03), 2500) * env(int(SR * 0.03), 0.0003, 0.012, 6)
    buf = np.zeros(int(SR * 0.5)); place(buf, snap * 1.2, 0); place(buf, splash(0.42, 1.0, 8, 1) * 0.8, 0.008)
    write(f"{out}/WB_Pop.wav", fade(buf, 0, 40), 0.8)

    # splash (balloon into the pool)
    write(f"{out}/WB_Splash.wav", fade(splash(0.6, 0.8, 12, 2), 0, 60), 0.75)

    # super bucket: big whoosh of water
    d = 1.2; buf = np.zeros(int(SR * d))
    place(buf, splash(1.1, 0.6, 26, 3), 0)
    place(buf, lowpass(noise(1.0), 300) * env(int(SR * 1.0), 0.01, 0.7, 2.5) * 0.9, 0)
    write(f"{out}/WB_BigSplash.wav", fade(soft_clip(buf, 1.3), 0, 120), 0.85)

    # hit: little cartoon "oof"
    write(f"{out}/WB_Hit.wav", fade(voice(330, 230, 0.22, formant=1100)), 0.55)

    # soaked: "aaah!" sliding down + a sploosh
    buf = np.zeros(int(SR * 1.0))
    place(buf, voice(620, 300, 0.6, vib=7, formant=1800) * 0.8, 0)
    place(buf, splash(0.7, 0.7, 14, 4) * 0.9, 0.12)
    write(f"{out}/WB_Soaked.wav", fade(buf, 0, 100), 0.8)

    # dodge: airy swish
    d = 0.3; n = noise(d)
    x = lowpass(highpass(n, 400), np.concatenate([np.linspace(1200, 4500, len(n) // 2), np.linspace(4500, 1500, len(n) - len(n) // 2)])) * env(len(n), 0.05, 0.2, 3)
    write(f"{out}/WB_Dodge.wav", fade(x), 0.5)

    # refill: bubbly gurgle (rising blips)
    buf = np.zeros(int(SR * 0.5)); r = np.random.default_rng(5)
    for k in range(9):
        dd = 0.07; tt = t_axis(dd); f0 = 300 + k * 60 + r.uniform(-40, 40)
        place(buf, np.sin(sweep(f0, f0 * 2.2, dd, 0.4)) * env(len(tt), 0.002, 0.05, 4) * 0.5, k * 0.045)
    write(f"{out}/WB_Refill.wav", fade(buf, 0, 40), 0.55)

    # slide: "wheee" + rushing water
    d = 1.3; t = t_axis(d); buf = np.zeros(int(SR * d))
    place(buf, voice(420, 900, 0.9, vib=5, formant=2200) * 0.6, 0)
    place(buf, lowpass(highpass(noise(d), 300), 2500) * adsr(len(t), 0.1, 0.1, 0.7, 0.4) * 0.5, 0)
    write(f"{out}/WB_Slide.wav", fade(buf, 5, 150), 0.65)

    # bucket pickup: bright ascending fanfare
    buf = np.zeros(int(SR * 0.9))
    for i, m in enumerate([72, 76, 79, 84]):
        place(buf, steel(note_hz(m), 0.45, 0.6), i * 0.08)
    write(f"{out}/WB_Bucket.wav", fade(buf, 0, 80), 0.75)

    # fountain jet: hiss and spray
    d = 1.3; t = t_axis(d); n = noise(d)
    x = highpass(n, 1500) * adsr(len(t), 0.05, 0.1, 0.7, 0.4) * 0.6 + lowpass(n, 600) * adsr(len(t), 0.05, 0.1, 0.5, 0.4) * 0.4
    write(f"{out}/WB_Jet.wav", fade(x, 5, 120), 0.4)

    # lifeguard whistle: two trilled blasts (round start)
    d = 0.7; t = t_axis(d)
    trill = 1 + 0.03 * np.sign(np.sin(2 * np.pi * 28 * t))
    x = np.sin(2 * np.pi * np.cumsum(2900 * trill) / SR) + 0.3 * highpass(noise(d), 4000)
    x *= adsr(len(t), 0.01, 0.05, 0.9, 0.08)
    write(f"{out}/WB_Go.wav", fade(lowpass(x, 7000), 2, 40), 0.55)

    # seaside ambience: 8 s loop of soft waves and distant chatter
    d = 8.3; t = t_axis(d)
    waves = lowpass(noise(d), 500) * (0.35 + 0.65 * np.sin(np.pi * t / d * 4) ** 2)
    chatter = lowpass(highpass(noise(d), 300), 1200) * 0.12
    x = waves * 0.7 + chatter
    xf = int(SR * 0.3); x[:xf] = x[:xf] * np.linspace(0, 1, xf) + x[-xf:] * np.linspace(1, 0, xf); x = x[:-xf]
    write(f"{out}/WB_Ambience.wav", x, 0.5)

    # seagull call
    d = 0.6; t = t_axis(d); buf = np.zeros(int(SR * 0.9))
    for k in range(2):
        g = voice(1400, 900, 0.28, vib=18, formant=3500)
        place(buf, g * 0.6, k * 0.3)
    write(f"{out}/WB_Gull.wav", fade(buf, 0, 80), 0.4)

    # shared UI/round sounds
    d = 0.16; t = t_axis(d)
    write(f"{out}/WB_Count.wav", fade(lowpass(steel(note_hz(76), d, 1.0), 6000)), 0.55)
    buf = np.zeros(int(SR * 2.0))
    for i, m in enumerate([67, 72, 76, 79]): place(buf, steel(note_hz(m), 0.4, 0.9), i * 0.11)
    for m in [72, 76, 79, 84]: place(buf, pad(note_hz(m), 1.4, 0.3), 0.48)
    place(buf, steel(note_hz(84), 1.2, 0.8), 0.48)
    write(f"{out}/WB_Victory.wav", fade(buf, 0, 200), 0.8)
    buf = np.zeros(int(SR * 1.6))
    for i, m in enumerate([72, 68, 65]): place(buf, steel(note_hz(m), 0.5 if i < 2 else 1.0, 0.8), i * 0.28)
    place(buf, splash(0.5, 0.6, 6, 9) * 0.4, 0.9)
    write(f"{out}/WB_Defeat.wav", fade(buf, 0, 150), 0.7)
    d = 0.05; t = t_axis(d)
    x = np.sin(2 * np.pi * 1800 * t) * env(len(t), 0.0005, 0.03, 6)
    write(f"{out}/WB_Click.wav", fade(x, 0, 5), 0.45)


# ------------------------------------------------------------------ instruments
def pluck(hz, dur, vel=1.0, bright=1.0):
    t = t_axis(dur); ph = 2 * np.pi * hz * t
    x = np.sin(ph) + 0.5 * bright * np.sin(2 * ph) * np.exp(-t * 10) + 0.25 * bright * tri(3 * ph) * np.exp(-t * 18)
    return x * env(len(t), 0.003, dur * 0.7, 3) * vel

def pad(hz, dur, vel=1.0):
    t = t_axis(dur)
    x = sum(np.sin(2 * np.pi * hz * k * t + 0.3 * np.sin(2 * np.pi * 5 * t)) / k for k in (1, 2, 3))
    return x * adsr(len(t), min(0.08, dur * 0.3), 0.1, 0.7, min(0.25, dur * 0.4)) * vel

def bass(hz, dur, vel=1.0):
    t = t_axis(dur); ph = 2 * np.pi * hz * t
    x = np.sin(ph) + 0.35 * square(ph, 0.5) * np.exp(-t * 8)
    return lowpass(x, 900) * adsr(len(t), 0.004, 0.05, 0.75, 0.04) * vel

def kick():
    d = 0.22; return np.sin(sweep(140, 45, d, 0.4)) * env(int(SR * d), 0.001, 0.16, 3.5)

def snare():
    d = 0.18; n = highpass(noise(d), 1200) * env(int(SR * d), 0.001, 0.12, 4)
    body = np.sin(2 * np.pi * 190 * t_axis(d)) * env(int(SR * d), 0.001, 0.05, 4) * 0.5
    return n * 0.8 + body

def steel(hz, dur, vel=1.0):
    """steel drum: slightly inharmonic partials with a quick bright decay"""
    t = t_axis(dur); ph = 2 * np.pi * hz * t
    x = np.sin(ph) + 0.55 * np.sin(2.0 * ph) * np.exp(-t * 6) + 0.3 * np.sin(3.01 * ph) * np.exp(-t * 10) + 0.18 * np.sin(4.2 * ph) * np.exp(-t * 16)
    return x * env(len(t), 0.002, dur * 0.8, 3) * vel

def shaker():
    d = 0.06; return highpass(noise(d), 5000) * adsr(int(SR * d), 0.01, 0.02, 0.5, 0.02) * 0.3

def clave():
    d = 0.08; t = t_axis(d); return np.sin(2 * np.pi * 2500 * t) * env(len(t), 0.0005, 0.04, 5) * 0.35

def hat(open_=False):
    d = 0.12 if open_ else 0.04
    return highpass(noise(d), 7000) * env(int(SR * d), 0.0005, d * 0.6, 4) * 0.35


# ------------------------------------------------------------------ music
def battle_loop():
    """Sunny calypso battle loop: 132 BPM, 16 bars in C major — bouncing bass, steel-drum tune, shaker, clave and kick."""
    bpm = 132; beat = 60 / bpm; bars = 16
    buf = np.zeros(int(SR * beat * 4 * bars))
    prog = [(48, [60, 64, 67]), (53, [60, 65, 69]), (55, [59, 62, 67]), (48, [60, 64, 67])]  # C F G C
    tune = [76, 74, 72, 74, 76, 79, 76, 72, 74, 72, 69, 72, 74, 76, 74, 71]
    clave_pat = [0, 0.75, 1.5, 2.5, 3]                          # son clave (3-2), in beats
    for bar in range(bars):
        root, chord = prog[bar % 4]; t0 = bar * 4 * beat
        for b in range(4):
            place(buf, kick() * (1 if b in (0, 2) else 0.6), t0 + b * beat)
            for h in range(2): place(buf, shaker() * (1 if h else 0.6), t0 + b * beat + h * beat / 2)
        if bar % 2 == 0:
            for c in clave_pat: place(buf, clave(), t0 + c * beat)
        else:
            place(buf, snare() * 0.3, t0 + 1 * beat); place(buf, snare() * 0.3, t0 + 3 * beat)
        for i, b in enumerate([0, 1.5, 2, 3, 3.5]):             # bouncing calypso bass
            m = root - 12 + [0, 7, 12, 7, 4][i]
            place(buf, bass(note_hz(m), beat * 0.45, 0.6), t0 + b * beat)
        for b in (0.5, 1.5, 2.5, 3.5):                          # off-beat chord stabs
            for m in chord: place(buf, pluck(note_hz(m), beat * 0.25, 0.13, bright=1.2), t0 + b * beat)
        if bar >= 4:
            half = (bar % 2) * 8
            for e in range(8):
                if (bar % 4 == 3 and e >= 5): continue
                m = tune[half + e] + (12 if bar >= 12 else 0)
                place(buf, steel(note_hz(m), beat * 0.7, 0.32), t0 + e * beat / 2)
    return buf

def menu_loop():
    """Relaxed beach loop: 100 BPM, ukulele-ish plucks, soft steel drum, waves-like pad."""
    bpm = 100; beat = 60 / bpm; bars = 8
    total = int(SR * beat * 4 * bars)
    buf = np.zeros(total + SR * 2)
    prog = [(48, [60, 64, 67, 72]), (45, [57, 60, 64, 69]), (53, [57, 60, 65, 69]), (55, [55, 59, 62, 67])]  # C Am F G
    for bar in range(bars):
        root, chord = prog[bar % 4]; t0 = bar * 4 * beat
        for m in chord[:3]: place(buf, pad(note_hz(m), beat * 4, 0.06), t0)
        place(buf, bass(note_hz(root - 12), beat * 1.8, 0.3), t0); place(buf, bass(note_hz(root - 5), beat * 1.8, 0.25), t0 + 2 * beat)
        strum = [0, 1, 1.5, 2.5, 3]
        for b in strum:
            for k, m in enumerate(chord): place(buf, pluck(note_hz(m + 12), beat * 0.5, 0.06, bright=1.3), t0 + b * beat + k * 0.012)
        if bar % 2 == 1:
            for e, m in enumerate([chord[-1] + 12, chord[1] + 12, chord[2] + 12]): place(buf, steel(note_hz(m), beat * 1.2, 0.16), t0 + e * beat)
        place(buf, shaker() * 0.5, t0 + 1 * beat); place(buf, shaker() * 0.5, t0 + 3 * beat)
    tail = buf[total:]; buf = buf[:total]; buf[:len(tail)] += tail
    return buf


def main():
    print("SFX:"); sfx()
    print("Music:")
    out = os.path.join(ROOT, "Music")
    b = battle_loop(); write(f"{out}/WB_Battle.wav", b, 0.8)
    m = menu_loop(); write(f"{out}/WB_Menu.wav", m, 0.7)


if __name__ == "__main__":
    main()
