# Генератор двух демо-композиций для ритм-игры.
# Синтезирует chiptune-мелодии (WAV) и записывает точные битмапы (beatmap.json),
# привязанные к событиям синтеза: бочка -> дорожка 0, рабочий -> 1, хэт -> 2, соло -> 3.
import json
import math
import os
import wave

import numpy as np

SR = 44100


def envelope(length, attack=0.005, decay=0.1):
    env = np.exp(-np.linspace(0, 1, length) / max(decay, 1e-6) * 3.0)
    atk = np.minimum(np.linspace(0, 1, length) / max(attack, 1e-6), 1.0)
    return env * atk


def kick(t, dur=0.16):
    n = int(dur * SR)
    tt = np.arange(n) / SR
    freq = 150 * np.exp(-tt * 25) + 45
    phase = np.cumsum(2 * np.pi * freq / SR)
    return t, np.sin(phase) * envelope(n, 0.002, dur * 0.5) * 0.9


def snare(t, dur=0.13):
    n = int(dur * SR)
    noise = np.random.default_rng(7).standard_normal(n)
    tone = np.sin(2 * np.pi * 190 * np.arange(n) / SR)
    return t, (noise * 0.5 + tone * 0.5) * envelope(n, 0.001, dur * 0.4) * 0.55


def hat(t, dur=0.05):
    n = int(dur * SR)
    noise = np.random.default_rng(3).standard_normal(n)
    noise[1:] = noise[1:] - 0.9 * noise[:-1]  # грубый высокочастотный фильтр
    return t, noise * envelope(n, 0.001, dur * 0.35) * 0.35


def square(freq, dur):
    n = int(dur * SR)
    tt = np.arange(n) / SR
    wave_ = np.sign(np.sin(2 * np.pi * freq * tt))
    return wave_ * envelope(n, 0.01, dur * 0.7) * 0.30


def bass(freq, dur):
    n = int(dur * SR)
    tt = np.arange(n) / SR
    return np.sin(2 * np.pi * freq * tt) * envelope(n, 0.005, dur * 0.6) * 0.5


def midi_to_hz(m):
    return 440.0 * 2 ** ((m - 69) / 12)


def build_song(title, bpm, bars, lead_prog, with_holds, seed):
    """Собирает микс и список нот. Начало композиции — такт тишины (2 с)."""
    beat = 60.0 / bpm
    bar = beat * 4
    intro = 2.0  # секунд до первой ноты — игрок успевает приготовиться
    total = intro + bars * bar + 1.0
    mix = np.zeros(int(total * SR), dtype=np.float64)
    notes = []

    def add(t, sig):
        i0 = int(t * SR)
        i1 = min(len(mix), i0 + len(sig))
        mix[i0:i1] += sig[: i1 - i0]

    def note(t, lane, dur_ms=0):
        notes.append({"TimeMs": int(round(t * 1000)), "Lane": lane, "DurationMs": dur_ms})

    rng = np.random.default_rng(seed)

    for b in range(bars):
        t0 = intro + b * bar
        # бочка на каждую долю
        for q in range(4):
            t, s = kick(t0 + q * beat)
            add(t, s)
            note(t, 0)
        # рабочий на 2 и 4
        for q in (1, 3):
            t, s = snare(t0 + q * beat)
            add(t, s)
            note(t, 1)
        # хэты на восьмых
        for e in range(8):
            t, s = hat(t0 + e * beat / 2)
            add(t, s)
            if e % 2 == 1:  # только слабые восьмые, чтобы плотность была играбельной
                note(t, 2)
        # бас
        root = lead_prog[b % len(lead_prog)][0] - 24
        t = t0
        add(t, bass(midi_to_hz(root), bar * 0.9))

        # соло: 2 ноты на такт из пентатоники
        pent = [0, 3, 5, 7, 10]
        phrase = lead_prog[b % len(lead_prog)]
        for k, off in enumerate((0.0, beat * 1.5)):
            t = t0 + off
            m = phrase[0] + pent[int(rng.integers(0, len(pent)))] + 12
            hold_ms = 0
            if with_holds and rng.random() < 0.25:
                hold_ms = int((beat * 1.4) * 1000)
            add(t, square(midi_to_hz(m), beat * (1.4 if hold_ms else 0.45)))
            note(t, 3, hold_ms)

    # убираем конфликты: удержание не должно пересекаться с другой нотой той же дорожки
    notes.sort(key=lambda n: n["TimeMs"])
    for i, n in enumerate(notes):
        if n["DurationMs"] > 0:
            for j in range(i + 1, len(notes)):
                if notes[j]["Lane"] == n["Lane"] and notes[j]["TimeMs"] < n["TimeMs"] + n["DurationMs"]:
                    n["DurationMs"] = 0
                    break

    # лёгкая нормализация и запись
    mix /= max(1.0, np.max(np.abs(mix)) / 0.85)
    return (mix * 0.85), notes


def write_song(folder, title, difficulty, mix, notes):
    os.makedirs(folder, exist_ok=True)
    pcm = (np.clip(mix, -1, 1) * 32767).astype(np.int16)
    with wave.open(os.path.join(folder, "audio.wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    beatmap = {"Title": title, "Difficulty": difficulty, "AudioFile": "audio.wav", "Notes": notes}
    with open(os.path.join(folder, "beatmap.json"), "w", encoding="utf-8") as f:
        json.dump(beatmap, f, ensure_ascii=False, indent=2)
    print(f"{title}: {len(notes)} notes, {len(mix) / SR:.1f}s")


base = os.path.join(os.path.dirname(__file__), "..", "src", "RhythmGame", "Songs")

# Демо 1: спокойная, нормальная сложность, без удержаний
mix1, notes1 = build_song("Неоновый драйв", bpm=112, bars=18, lead_prog=[[57], [55], [53], [55]],
                          with_holds=False, seed=11)
write_song(os.path.join(base, "demo1"), "Неоновый драйв", "Нормальная", mix1, notes1)

# Демо 2: быстрая, сложная, с удержаниями
mix2, notes2 = build_song("Пульс", bpm=138, bars=20, lead_prog=[[57], [60], [55], [53]],
                          with_holds=True, seed=42)
write_song(os.path.join(base, "demo2"), "Пульс", "Сложная", mix2, notes2)
