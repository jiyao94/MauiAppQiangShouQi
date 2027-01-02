"""程序化合成《城市大亨》的背景音乐与音效（纯原创，无第三方采样）。

用法：
    python3 tools/gen_audio.py [输出目录]

依赖：numpy、ffmpeg（libvorbis 编码器）。
默认输出到 ../MauiAppQiangShouQi/Resources/Raw。
"""
import math
import os
import subprocess
import sys
import wave

import numpy as np

SR = 44100
HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_OUT = os.path.normpath(os.path.join(HERE, "..", "MauiAppQiangShouQi", "Resources", "Raw"))
OUT_DIR = sys.argv[1] if len(sys.argv) > 1 else DEFAULT_OUT
WAV_DIR = os.path.join(OUT_DIR, "_wav_tmp")
os.makedirs(WAV_DIR, exist_ok=True)
os.makedirs(OUT_DIR, exist_ok=True)


def midi(n):
    return 440.0 * 2 ** ((n - 69) / 12)


def adsr(n, attack=0.01, decay=0.1, sustain=0.6, release=0.2):
    a = max(1, int(attack * SR))
    d = max(1, int(decay * SR))
    r = max(1, int(release * SR))
    s = max(0, n - a - d - r)
    env = np.concatenate([
        np.linspace(0, 1, a, endpoint=False),
        np.linspace(1, sustain, d, endpoint=False),
        np.full(s, sustain),
        np.linspace(sustain, 0, r),
    ])
    if len(env) < n:
        env = np.pad(env, (0, n - len(env)))
    return env[:n]


def exp_env(t, tau, attack=0.004):
    env = np.exp(-t / tau)
    if attack > 0:
        a = int(attack * SR)
        if a > 0:
            env[:a] *= np.linspace(0, 1, min(a, len(env)))
    return env


def write_wav(name, x):
    x = np.asarray(x, dtype=np.float64)
    peak = np.max(np.abs(x)) if len(x) else 1.0
    if peak > 0:
        x = x / peak
    pcm = np.clip(x * 0.85, -1, 1)
    data = (pcm * 32767).astype(np.int16)
    path = os.path.join(WAV_DIR, name + ".wav")
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data.tobytes())
    return path


def add(buf, start, sig):
    """Add sig into circular buffer buf starting at sample index start (wrap around)."""
    n = len(buf)
    L = len(sig)
    pos = start % n
    idx = 0
    while idx < L:
        take = min(L - idx, n - pos)
        buf[pos:pos + take] += sig[idx:idx + take]
        idx += take
        pos = (pos + take) % n


def make_noise(dur, seed=1):
    rng = np.random.default_rng(seed)
    return rng.standard_normal(int(dur * SR))


def low_pass(x, kernel_size):
    kernel = np.ones(kernel_size) / kernel_size
    return np.convolve(x, kernel, mode="same")


# ---------------- BGM: mellow 32s loop ----------------
def make_bgm():
    N = 32 * SR
    bgm = np.zeros(N)
    chords = [
        ("C", [60, 64, 67, 71], 36),
        ("Am", [57, 60, 64, 67], 45),
        ("F", [53, 57, 60, 64], 41),
        ("G", [55, 59, 62, 64], 43),
        ("C", [60, 64, 67, 71], 36),
        ("Em", [52, 55, 59, 62], 40),
        ("F", [53, 57, 60, 64], 41),
        ("G", [55, 59, 62, 64], 43),
    ]
    for bar, (_, notes, bass_note) in enumerate(chords):
        start = bar * 4.0
        for i, note in enumerate(notes):
            f = midi(note)
            dur = 5.6
            t = np.arange(int(dur * SR)) / SR
            detune = 1.0 + (0.0012 if i % 2 == 0 else -0.0012)
            pad = (
                np.sin(2 * np.pi * f * detune * t)
                + 0.35 * np.sin(2 * np.pi * f * 2 * t + 0.4)
                + 0.12 * np.sin(2 * np.pi * f * 3 * t + 1.1)
            )
            pad *= 1.0 + 0.08 * np.sin(2 * np.pi * 0.5 * t + i)
            env = adsr(len(t), attack=1.4, decay=0.8, sustain=0.75, release=2.0)
            add(bgm, int((start - 0.8) * SR), pad * env * 0.055)
        f = midi(bass_note)
        t = np.arange(int(4.4 * SR)) / SR
        bass = (np.sin(2 * np.pi * f * t) + 0.2 * np.sin(2 * np.pi * f * 2 * t))
        env = adsr(len(t), attack=0.25, decay=0.6, sustain=0.7, release=1.0)
        add(bgm, int(start * SR), bass * env * 0.085)
        pattern = [0, 1, 2, 3, 2, 1, 3, 2]
        for beat in range(8):
            note = notes[pattern[beat]]
            f = midi(note + 12)
            dur = 1.2
            t = np.arange(int(dur * SR)) / SR
            pluck = (
                np.sin(2 * np.pi * f * t)
                + 0.25 * np.sin(2 * np.pi * f * 2 * t)
                + 0.08 * np.sin(2 * np.pi * f * 3 * t)
            )
            env = exp_env(t, 0.34, attack=0.008)
            add(bgm, int((start + beat * 0.5) * SR), pluck * env * 0.042)
    peak = np.max(np.abs(bgm))
    bgm = bgm / peak * 0.55
    write_wav("bgm", bgm)


def make_sfx():
    # footstep: soft thump + short noise
    dur = 0.16
    t = np.arange(int(dur * SR)) / SR
    step = np.sin(2 * np.pi * (95 + 30 * np.exp(-t / 0.03)) * t) * np.exp(-t / 0.045)
    noise = make_noise(dur, 3) * np.exp(-t / 0.018) * 0.22
    step = (step * 0.7 + noise)
    kernel = np.ones(8) / 8
    step[: len(step) - 8] = np.convolve(step, kernel, mode="same")[: len(step) - 8]
    step *= adsr(len(step), 0.002, 0.01, 0.5, 0.03)
    write_wav("sfx_step", step * 0.8)

    # buy: two bright chime notes
    dur = 0.55
    y = np.zeros(int(dur * SR))
    for idx, note in enumerate([84, 88]):
        f = midi(note)
        t0 = 0.08 * idx
        t = np.arange(int(0.42 * SR)) / SR
        bell = np.sin(2 * np.pi * f * t) + 0.3 * np.sin(2 * np.pi * f * 2.01 * t) + 0.1 * np.sin(2 * np.pi * f * 3 * t)
        env = exp_env(t, 0.13, attack=0.003)
        start = int(t0 * SR)
        e = min(len(y), start + len(t))
        y[start:e] += (bell * env)[: e - start] * (0.9 if idx == 0 else 0.75)
    t = np.arange(int(0.08 * SR)) / SR
    y[: len(t)] += make_noise(0.08, 5) * np.exp(-t / 0.006) * 0.25
    write_wav("sfx_buy", y)

    # build: two wood knocks + soft rising chime
    dur = 0.62
    y = np.zeros(int(dur * SR))
    for t0 in (0.0, 0.13):
        t = np.arange(int(0.12 * SR)) / SR
        knock = np.sin(2 * np.pi * 180 * t) * np.exp(-t / 0.025) + make_noise(0.12, 7) * np.exp(-t / 0.012) * 0.5
        start = int(t0 * SR)
        y[start:start + len(knock)] += knock * 0.8
    for idx, note in enumerate([79, 84]):
        f = midi(note)
        t = np.arange(int(0.3 * SR)) / SR
        bell = np.sin(2 * np.pi * f * t) + 0.25 * np.sin(2 * np.pi * f * 2 * t)
        env = exp_env(t, 0.1, attack=0.002)
        start = int((0.27 + 0.06 * idx) * SR)
        e = min(len(y), start + len(t))
        y[start:e] += (bell * env * 0.5)[: e - start]
    write_wav("sfx_build", y)

    # card: smooth whoosh
    dur = 0.4
    t = np.arange(int(dur * SR)) / SR
    noise = make_noise(dur, 11)
    f1 = np.convolve(noise, np.ones(6) / 6, mode="same")
    f2 = np.convolve(noise, np.ones(24) / 24, mode="same")
    mix = (np.linspace(0, 1, len(t)) * f2 + (1 - np.linspace(0, 1, len(t))) * f1)
    env = np.sin(np.pi * t / dur) ** 1.6
    sweep = np.sin(2 * np.pi * (420 + 900 * (t / dur) ** 2) * t)
    y = mix * env * 0.55 + sweep * env * 0.22
    write_wav("sfx_card", y)

    # station: departure chime — airy whoosh + two-tone railway bell + soft horn
    dur = 0.95
    n = int(dur * SR)
    t = np.arange(n) / SR
    y = np.zeros(n)

    # airy whoosh swell (train doors / platform breeze)
    whoosh = low_pass(make_noise(dur, 37), 14)
    y += whoosh * np.sin(np.pi * t / dur) ** 1.4 * 0.30

    # two-tone station bell (D5 -> A4), bright with metallic overtone
    for idx, note in enumerate([74, 69]):
        f = midi(note)
        tl = np.arange(int(0.55 * SR)) / SR
        bell = (
            np.sin(2 * np.pi * f * tl)
            + 0.45 * np.sin(2 * np.pi * f * 2.0 * tl)
            + 0.22 * np.sin(2 * np.pi * f * 3.01 * tl)
        ) * exp_env(tl, 0.18, attack=0.004)
        start = int((0.05 + 0.22 * idx) * SR)
        e = min(n, start + len(bell))
        y[start:e] += (bell * (0.55 - 0.06 * idx))[: e - start]

    # distant soft horn chord to signal departure
    horn_env = np.clip((t - 0.30) / 0.10, 0, 1) * np.clip((dur - t) / 0.22, 0, 1)
    horn = (
        np.sin(2 * np.pi * midi(57) * t)
        + 0.6 * np.sin(2 * np.pi * midi(64) * t)
        + 0.25 * np.sin(2 * np.pi * midi(69) * t)
    ) * horn_env * 0.16
    y += low_pass(horn, 10)

    y *= adsr(n, 0.004, 0.05, 0.9, 0.2)
    write_wav("sfx_station", y)

    # tax: descending tones + coin clink
    dur = 0.62
    y = np.zeros(int(dur * SR))
    for idx, note in enumerate([67, 64, 60]):
        f = midi(note)
        t = np.arange(int(0.3 * SR)) / SR
        tone_ = np.sin(2 * np.pi * f * t) + 0.22 * np.sin(2 * np.pi * f * 3 * t)
        env = exp_env(t, 0.09, attack=0.004)
        start = int((0.0 + 0.11 * idx) * SR)
        e = min(len(y), start + len(t))
        y[start:e] += (tone_ * env * 0.6)[: e - start]
    t = np.arange(int(0.1 * SR)) / SR
    clink = (np.sin(2 * np.pi * 2093 * t) + np.sin(2 * np.pi * 2637 * t)) * np.exp(-t / 0.02)
    start = int(0.38 * SR)
    e = min(len(y), start + len(clink))
    y[start:e] += (clink * 0.35)[: e - start]
    write_wav("sfx_tax", y)

    # jail: low gong thud
    dur = 1.0
    t = np.arange(int(dur * SR)) / SR
    gong = (
        np.sin(2 * np.pi * 82 * t)
        + 0.6 * np.sin(2 * np.pi * 123 * t + 0.4)
        + 0.25 * np.sin(2 * np.pi * 196 * t)
    ) * np.exp(-t / 0.35)
    thud = make_noise(dur, 17) * np.exp(-t / 0.025) * 0.4
    low = low_pass(thud, 12)
    y = gong * 0.7 + low
    y *= adsr(len(y), 0.003, 0.05, 0.7, 0.3)
    write_wav("sfx_jail", y)

    # rest: calm bell
    dur = 1.0
    t = np.arange(int(dur * SR)) / SR
    f = midi(81)
    y = (
        np.sin(2 * np.pi * f * t)
        + 0.3 * np.sin(2 * np.pi * f * 2 * t)
        + 0.08 * np.sin(2 * np.pi * f * 3 * t)
    ) * np.exp(-t / 0.32)
    y += np.sin(2 * np.pi * midi(76) * t) * np.exp(-t / 0.4) * 0.35
    y *= adsr(len(y), 0.01, 0.05, 0.8, 0.2)
    write_wav("sfx_rest", y)

    # spy_enter: tense stealth stinger — heartbeat + dissonant rising cluster + alert ticks
    dur = 1.05
    n = int(dur * SR)
    t = np.arange(n) / SR
    y = np.zeros(n)

    # low heartbeat double thump
    for t0 in (0.0, 0.27):
        tl = np.arange(int(0.22 * SR)) / SR
        freq = 92 * np.exp(-tl / 0.06) + 46
        phase = 2 * np.pi * np.cumsum(freq) / SR
        thump = np.sin(phase) * np.exp(-tl / 0.055)
        start = int(t0 * SR)
        e = min(n, start + len(thump))
        y[start:e] += (thump * 0.9)[: e - start]

    # dissonant low cluster (minor 2nd + tritone) with tremolo swell
    for f, amp in ((110.0, 0.45), (116.54, 0.35), (155.56, 0.30), (311.13, 0.16)):
        swell = np.clip(t / 0.45, 0, 1) ** 0.7
        trem = 0.65 + 0.35 * np.sin(2 * np.pi * 11.0 * t + f * 0.01)
        vib = 0.004 * np.sin(2 * np.pi * 5.5 * t)
        phase = 2 * np.pi * f * (t + vib)
        y += np.sin(phase) * amp * swell * trem * 0.55

    # rising alert glide with fast tremolo near the end
    tg = np.maximum(0, t - 0.42)
    glide_mask = (t >= 0.42).astype(float)
    freq = 620 + 760 * (tg / 0.55) ** 1.4
    phase = 2 * np.pi * np.cumsum(freq * glide_mask) / SR
    glide = np.sin(phase) + 0.25 * np.sin(2 * phase)
    glide_env = np.clip(tg / 0.08, 0, 1) * np.clip((dur - t) / 0.18, 0, 1)
    glide *= (0.7 + 0.3 * np.sin(2 * np.pi * 16 * t)) * glide_env * 0.35
    y += glide

    # sneaky ticking (filtered noise bursts)
    for t0 in np.arange(0.08, 0.98, 0.11):
        tl = np.arange(int(0.035 * SR)) / SR
        tick = make_noise(0.035, int(t0 * 100) + 3) * np.exp(-tl / 0.008) * 0.18
        tick = np.convolve(tick, np.ones(4) / 4, mode="same")
        start = int(t0 * SR)
        e = min(n, start + len(tick))
        if e > start:
            y[start:e] += tick[: e - start]

    y *= adsr(n, 0.004, 0.05, 0.95, 0.12)
    write_wav("sfx_spy_enter", y)

    # spy_exit: mask off / identity released — airy whoosh + neutral descending fifth chime
    dur = 0.62
    n = int(dur * SR)
    t = np.arange(n) / SR
    y = np.zeros(n)

    whoosh = make_noise(dur, 23)
    # blend low-passed to create a downward sweep feel
    w_low = low_pass(whoosh, 26)
    w_mid = low_pass(whoosh, 9)
    mixw = np.linspace(0, 1, n) * w_mid + (1 - np.linspace(0, 1, n)) * w_low
    y += mixw * np.sin(np.pi * t / dur) ** 1.3 * 0.45

    for idx, note in enumerate([76, 72]):  # E5 -> C5, clean perfect fourth, not sad
        f = midi(note)
        tl = np.arange(int(0.34 * SR)) / SR
        bell = np.sin(2 * np.pi * f * tl) + 0.22 * np.sin(2 * np.pi * f * 2 * tl)
        env = exp_env(tl, 0.11, attack=0.003)
        start = int((0.04 + 0.11 * idx) * SR)
        e = min(n, start + len(bell))
        y[start:e] += (bell * env * (0.65 - 0.08 * idx))[: e - start]

    # soft release click
    tl = np.arange(int(0.06 * SR)) / SR
    click = (np.sin(2 * np.pi * 1200 * tl) + np.sin(2 * np.pi * 1800 * tl)) * np.exp(-tl / 0.01)
    y[: len(click)] += click * 0.22
    write_wav("sfx_spy_exit", y)

    # bankrupt: dramatic descending slide + low impact
    dur = 1.25
    n = int(dur * SR)
    t = np.arange(n) / SR
    y = np.zeros(n)

    # descending brass-like glide
    slide_t = np.clip(t / 0.95, 0, 1)
    freq = 330 * (62 / 330) ** slide_t
    phase = 2 * np.pi * np.cumsum(freq) / SR
    brass = (
        np.sin(phase)
        + 0.45 * np.sin(2 * phase)
        + 0.28 * np.sin(3 * phase)
        + 0.12 * np.sin(4 * phase)
    )
    brass = low_pass(brass, 5)
    env = np.clip(t / 0.03, 0, 1) * np.clip((dur - t) / 0.35, 0, 1)
    env *= 1.0 - 0.25 * np.exp(-t / 0.12)
    y += brass * env * 0.75

    # impact thump around 0.9s
    ti = np.arange(int(0.36 * SR)) / SR
    freq_i = 110 * np.exp(-ti / 0.09) + 38
    phase_i = 2 * np.pi * np.cumsum(freq_i) / SR
    thump = np.sin(phase_i) * np.exp(-ti / 0.10)
    crash = make_noise(0.36, 31) * np.exp(-ti / 0.035) * 0.5
    impact = low_pass(thump + crash, 8)
    start = int(0.86 * SR)
    e = min(n, start + len(impact))
    if e > start:
        y[start:e] += (impact * 0.95)[: e - start]

    y *= adsr(n, 0.005, 0.06, 0.85, 0.25)
    write_wav("sfx_bankrupt", y)

    # rent: coins exchanged — two muted clinks + short low note
    dur = 0.42
    n = int(dur * SR)
    t = np.arange(n) / SR
    y = np.zeros(n)
    for idx, (f1, f2) in enumerate(((1318, 988), (1108, 831), (988, 740))):
        tl = np.arange(int(0.16 * SR)) / SR
        clink = (np.sin(2 * np.pi * f1 * tl) + 0.7 * np.sin(2 * np.pi * f2 * tl)) * np.exp(-tl / 0.035)
        start = int((0.0 + 0.075 * idx) * SR)
        e = min(n, start + len(clink))
        y[start:e] += (clink * (0.55 - 0.08 * idx))[: e - start]
    low = np.sin(2 * np.pi * 130 * t) * np.exp(-t / 0.12) * 0.35
    y += low
    write_wav("sfx_rent", y)

    # coin: bright clink twice
    dur = 0.34
    y = np.zeros(int(dur * SR))
    for i, t0 in enumerate((0.0, 0.09)):
        t = np.arange(int(0.2 * SR)) / SR
        clink = (
            np.sin(2 * np.pi * 1568 * t)
            + 0.8 * np.sin(2 * np.pi * 2093 * t)
            + 0.4 * np.sin(2 * np.pi * 3136 * t)
        ) * np.exp(-t / 0.035)
        start = int(t0 * SR)
        e = min(len(y), start + len(clink))
        y[start:e] += (clink * (0.7 - 0.15 * i))[: e - start]
    write_wav("sfx_coin", y)

    # win: gentle fanfare arpeggio
    dur = 1.4
    y = np.zeros(int(dur * SR))
    for idx, note in enumerate([72, 76, 79, 84, 88]):
        f = midi(note)
        t0 = 0.12 * idx
        t = np.arange(int(0.8 * SR)) / SR
        bell = np.sin(2 * np.pi * f * t) + 0.3 * np.sin(2 * np.pi * f * 2 * t) + 0.1 * np.sin(2 * np.pi * f * 3 * t)
        env = exp_env(t, 0.25, attack=0.003)
        start = int(t0 * SR)
        e = min(len(y), start + len(t))
        y[start:e] += (bell * env * 0.6)[: e - start]
    write_wav("sfx_win", y)


def convert_to_ogg():
    for name in sorted(os.listdir(WAV_DIR)):
        if not name.endswith(".wav"):
            continue
        base = name[:-4]
        q = "2" if base == "bgm" else "3"
        out = os.path.join(OUT_DIR, base + ".ogg")
        subprocess.run([
            "ffmpeg", "-y", "-loglevel", "error", "-i", os.path.join(WAV_DIR, name),
            "-c:a", "libvorbis", "-q:a", q, "-ac", "1", out,
        ], check=True)
        print(f"{base}.ogg {os.path.getsize(out)} bytes")


if __name__ == "__main__":
    make_bgm()
    make_sfx()
    convert_to_ogg()
