# Audio asset manifest

| Asset | Origin and license | Source and edit |
| --- | --- | --- |
| [Shuffle riffle](riffle.wav) | Brian MacIntosh (BMacZero), *Playing Card Sounds*, CC0 1.0. [Source listing](https://opengameart.org/node/118338) · [License record](CC0.md) | [Untouched shuffle.wav](../../../tools/audio/shuffle-source.wav) · [Editing script](../../../tools/audio/prepare-riffle.py) |

The selected take runs from 39 ms (2 ms before the first hit) to 600 ms. The script
resamples the original mono 44.1 kHz recording to 48 kHz by Fourier interpolation,
cuts the take, then applies a 1 ms linear fade-in and a 25 ms squared fade-out.
The approved edit peaks at 70% of full scale. Mastering adds 0.09 dB of gain.

The delivered mono 16-bit PCM WAV is 26,928 frames (561 ms). The owner selected this
duration for the recording. Its first frame shares the onset of the 180 ms deck-edge gesture.

Ten starts one second apart measured −29.2 LUFS integrated with FFmpeg 9.0.2's EBU R128
filter. The individual true peak is −3.01 dBTP. Reaching the −28 LUFS target with
gain alone would exceed the −3 dBTP ceiling.

From the repository root, run `python tools/audio/prepare-riffle.py` to render or
`python tools/audio/prepare-riffle.py --check` to verify the committed WAV byte for byte.
The script uses the Python standard library and was verified with CPython 3.14.7.
The rendered SHA-256 is `dc2ecb44e7fc4e66f830e8595f681e69fa76d12e09cf9e259268ee5838641642`.
