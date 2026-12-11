"""Prepare the turn, prompt and result cues from two CC0 recordings. Needs numpy and soundfile."""

import argparse
import io
from pathlib import Path

import numpy as np
import soundfile as sf


HERE = Path(__file__).resolve().parent
ASSETS = HERE.parents[1] / "game/assets/audio"
RATE = 48_000


def load(name):
    """The source in mono, at full scale, from 1 ms before it first passes 4% of its peak."""
    x, rate = sf.read(HERE / f"{name}.ogg")
    if rate != RATE:
        raise ValueError(f"Expected {name}.ogg at {RATE} Hz")
    x = x.mean(1) if x.ndim > 1 else x
    start = np.argmax(abs(x) > 0.04 * abs(x).max())
    return x[max(0, start - 48):] / abs(x).max()


def pitch(x, k):
    """k below 1 is lower and longer."""
    return np.interp(np.arange(0, len(x) - 1, k), np.arange(len(x)), x)


def soft(x, cutoff):
    """A second-order low pass."""
    f = np.fft.rfftfreq(2 * len(x), 1 / RATE)
    return np.fft.irfft(np.fft.rfft(x, 2 * len(x)) / np.sqrt(1 + (f / cutoff) ** 4), 2 * len(x))[:len(x)]


def cut(x, ms, tail=0.6):
    """The first `ms`, fading out over the last `tail` of it, with a 0.5 ms fade in."""
    n = min(len(x), int(ms * 48))
    y = x[:n].copy()
    t = int(n * tail)
    y[-t:] *= np.cos(np.linspace(0, np.pi / 2, t)) ** 2
    y[:24] *= np.linspace(0, 1, 24)
    return y


def lay(*parts):
    """Mix (start ms, samples, gain) parts."""
    y = np.zeros(max(int(t * 48) + len(x) for t, x, _ in parts))
    for t, x, gain in parts:
        i = int(t * 48)
        y[i:i + len(x)] += x * gain
    return y


def master(y, energy_db):
    """Set the energy, then hold the peak to 70% of full scale."""
    y = y - y.mean()
    y *= 10 ** ((energy_db - 10 * np.log10((y * y).sum() / RATE)) / 20)
    peak = abs(y).max()
    if peak > 0.70:
        y *= 0.70 / peak
    output = io.BytesIO()
    sf.write(output, y, RATE, format="WAV", subtype="PCM_16")
    return output.getvalue()


def render():
    knock = load("wood_hit_07")
    tap = load("wood_hit_05")
    warm = soft(tap, 2500)
    low = cut(soft(pitch(tap, 0.60), 1800), 480, 0.8)
    return {
        "turn.wav": master(cut(pitch(soft(knock, 2500), 0.84), 280), -27),
        "prompt.wav": master(lay((0, cut(warm, 110), 0.8), (125, cut(pitch(warm, 1.12), 130), 1)), -27),
        "result.wav": master(lay((0, cut(warm, 130), 0.6), (150, cut(warm, 130), 0.7),
                                 (320, low, 1.15), (320, cut(pitch(warm, 0.90), 420, 0.8), 0.45)), -25),
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="compare the renders with the committed WAVs")
    args = parser.parse_args()
    for name, rendered in render().items():
        if not args.check:
            (ASSETS / name).write_bytes(rendered)
        elif rendered != (ASSETS / name).read_bytes():
            raise SystemExit(f"{name} differs from the edit of its source")


if __name__ == "__main__":
    main()
