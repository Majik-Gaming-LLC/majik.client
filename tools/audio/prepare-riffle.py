"""Prepare the CC0 shuffle recording. Uses only the Python standard library."""

import argparse
import cmath
from functools import lru_cache
import io
import math
from pathlib import Path
import struct
import wave


HERE = Path(__file__).resolve().parent
SOURCE = HERE / "shuffle-source.wav"
ASSET = HERE.parents[1] / "game/assets/audio/riffle.wav"
RATE = 48_000
GAIN_DB = 0.09


@lru_cache(maxsize=None)
def roots(size, inverse):
    angle = (1 if inverse else -1) * math.tau / size
    return [cmath.exp(1j * angle * k) for k in range(size)]


def transform(samples, inverse=False):
    """Unscaled mixed-radix Fourier transform, including prime-length blocks."""
    size = len(samples)
    if size == 1:
        return samples
    radix = next((r for r in range(2, math.isqrt(size) + 1) if size % r == 0), size)
    parts = [transform(samples[i::radix], inverse) for i in range(radix)]
    width = size // radix
    twiddle = roots(size, inverse)
    return [
        sum(part[k % width] * twiddle[i * k % size] for i, part in enumerate(parts))
        for k in range(size)
    ]


def resample(samples, source_rate):
    # Reproduce the selected edit's real-FFT zero padding, including the source Nyquist bin.
    size = len(samples)
    output_size = round(size * RATE / source_rate)
    positive = transform(samples)[:size // 2 + 1]
    negative = [value.conjugate() for value in positive[:0:-1]]
    spectrum = positive + [0j] * (output_size - len(positive) - len(negative)) + negative
    return [value.real / size for value in transform(spectrum, inverse=True)]


def render():
    with wave.open(str(SOURCE), "rb") as wav:
        if (wav.getnchannels(), wav.getsampwidth(), wav.getframerate()) != (1, 2, 44_100):
            raise ValueError("Expected the original mono 16-bit 44.1 kHz recording")
        frames = wav.getnframes()
        source = struct.unpack(f"<{frames}h", wav.readframes(frames))

    # The first hit is at 41 ms. Retain its 2 ms lead-in and end at 600 ms.
    clip = resample(source, 44_100)[39 * 48:600 * 48]
    for i in range(48):
        clip[i] *= i / 47
    for i in range(1200):
        clip[-1 - i] *= (i / 1199) ** 2

    # The selected edit peaks at 70% of full scale. Apply only the final mastering gain.
    gain = (0.70 * 32768 / max(map(abs, clip))) * 10 ** (GAIN_DB / 20)
    pcm = [math.floor(sample * gain) for sample in clip]
    output = io.BytesIO()
    with wave.open(output, "wb") as wav:
        wav.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        wav.writeframes(struct.pack(f"<{len(pcm)}h", *pcm))
    return output.getvalue()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="compare the render with the committed WAV")
    args = parser.parse_args()
    rendered = render()
    if args.check:
        if rendered != ASSET.read_bytes():
            raise SystemExit("riffle.wav differs from the edit of shuffle-source.wav")
    else:
        ASSET.write_bytes(rendered)


if __name__ == "__main__":
    main()
