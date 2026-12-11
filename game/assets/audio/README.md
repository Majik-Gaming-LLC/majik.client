# Audio asset manifest

| Asset | Origin and license | Source and edit |
| --- | --- | --- |
| [Shuffle riffle](riffle.wav) | Brian MacIntosh (BMacZero), *Playing Card Sounds*, CC0 1.0. [Source listing](https://opengameart.org/node/118338) · [License record](CC0.md) | [Untouched shuffle.wav](../../../tools/audio/shuffle-source.wav) · [Editing script](../../../tools/audio/prepare-riffle.py) |
| [My turn](turn.wav) | rubberduck, *100 CC0 metal and wood SFX*, CC0 1.0. [Source listing](https://opengameart.org/content/100-cc0-metal-and-wood-sfx) · [License record](CC0.md) | [Untouched wood_hit_07.ogg](../../../tools/audio/wood_hit_07.ogg) · [Editing script](../../../tools/audio/prepare-cues.py) |
| [Prompt](prompt.wav) | rubberduck, *100 CC0 metal and wood SFX*, CC0 1.0. [Source listing](https://opengameart.org/content/100-cc0-metal-and-wood-sfx) · [License record](CC0.md) | [Untouched wood_hit_05.ogg](../../../tools/audio/wood_hit_05.ogg) · [Editing script](../../../tools/audio/prepare-cues.py) |
| [Match result](result.wav) | rubberduck, *100 CC0 metal and wood SFX*, CC0 1.0. [Source listing](https://opengameart.org/content/100-cc0-metal-and-wood-sfx) · [License record](CC0.md) | [Untouched wood_hit_05.ogg](../../../tools/audio/wood_hit_05.ogg) · [Editing script](../../../tools/audio/prepare-cues.py) |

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

## Turn, prompt and result

The owner chose these three, with their lengths (client#291). Each starts 1 ms before its
source first passes 4% of its peak.

| Asset | What it is | Edit | Length | Peak | SHA-256 |
| --- | --- | --- | --- | --- | --- |
| `turn.wav` | One warm knock | `wood_hit_07`, low pass at 2.5 kHz, pitch 0.84 | 280 ms | −4.9 dBFS | `e581fccd736e361b0406fe1335041305826cd3a1924de8eb518e8ed9a26567d1` |
| `prompt.wav` | Two taps 125 ms apart, the second higher | `wood_hit_05`, low pass at 2.5 kHz, second tap pitched 1.12 | 255 ms | −3.1 dBFS | `3e89affac464af8bee2cff4d6265a0e4fe2baea4fe5418eecbab80aca8bf4e41` |
| `result.wav` | Two knocks, then a lower ringing note | `wood_hit_05`, knocks at 0 and 150 ms; at 320 ms a note pitched 0.60 (low pass 1.8 kHz) under one pitched 0.90 | 742 ms | −3.1 dBFS | `5770c55da521f21f7436921e35d43585717223a8c07985086d236a203556bd54` |

All are mono 16-bit PCM at 48 kHz. Their integrated loudness has not been measured.

From the repository root, run `python tools/audio/prepare-cues.py` to render or
`python tools/audio/prepare-cues.py --check` to verify the committed WAVs byte for byte.
The script needs numpy and soundfile and was verified with CPython 3.14.7, numpy 2.5.5,
soundfile 0.14.0 and libsndfile 1.2.2. That holds on Windows, where the
approved files were made. With the same versions on Linux, one sample each in `prompt.wav` and
`result.wav` rounds one 16-bit step differently, so CI (Linux) does not run this check.
