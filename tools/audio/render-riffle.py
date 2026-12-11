"""Render the original CC0 riffle as mono 48 kHz, signed 16-bit PCM."""
import argparse
from pathlib import Path
import struct
import wave


RATE = 48_000
LENGTH_MS = 494
SEED = 0x52494646
GAIN_NUMERATOR = 1905
GAIN_DENOMINATOR = 1000
DEFAULT_OUTPUT = Path(__file__).resolve().parents[2] / "game/assets/audio/riffle.wav"


def render():
    samples = [0] * (RATE * LENGTH_MS // 1000)
    state = SEED

    def noise():
        nonlocal state
        state = (1664525 * state + 1013904223) & 0xFFFFFFFF
        return (state >> 16) - 32768

    def paper(start, duration, strength, low_weight):
        # Band-limit the flutter and square-off separately. Taper each short transient.
        low = 0
        mid = 0
        for i in range(duration):
            raw = noise()
            low += (raw - low) // 12
            mid += (raw - mid) // 3
            band = (mid - low) + low * low_weight // 8
            remaining = duration - i
            envelope = min(i, 48) * remaining * remaining
            samples[start + i] += band * strength * envelope // (48 * duration * duration * 256)

    # Two uneven runs of thin paper edges, followed by a short lower, heavier square.
    for first_ms, count in ((0, 19), (170, 22)):
        start = first_ms * 48
        for note in range(count):
            power = 37 + (noise() + 32768) // 1150
            paper(start, 240 + (noise() + 32768) // 180, power, 1)
            start += (165 + note * 7 + (noise() + 32768) // 620) * 130 // 100
    paper(364 * 48, 36 * 48, 83, 6)
    paper(383 * 48, 111 * 48, 33, 10)

    # Taper the PCM edges and use a fixed gain measured on the repeated texture sequence.
    edge = 48
    return [
        sample * min(i, len(samples) - 1 - i, edge) * GAIN_NUMERATOR // (edge * GAIN_DENOMINATOR)
        for i, sample in enumerate(samples)
    ]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", nargs="?", type=Path, default=DEFAULT_OUTPUT)
    output = parser.parse_args().output
    pcm = render()
    with wave.open(str(output), "wb") as wav:
        wav.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        wav.writeframes(struct.pack(f"<{len(pcm)}h", *pcm))


if __name__ == "__main__":
    main()
