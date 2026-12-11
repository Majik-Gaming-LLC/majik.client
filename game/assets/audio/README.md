# Audio asset manifest

| Asset | Origin and dedication | Reproduction and edits |
| --- | --- | --- |
| [riffle.wav](riffle.wav) | Original procedural paper riffle and squared finish. [CC0 1.0](CC0.md). | Run `python tools/audio/render-riffle.py` from the repository root (CPython 3.14.7, standard library only). Fixed seed `0x52494646`. The generator band-limits two runs of paper transients, adds the square-off tail, tapers the edges and applies a fixed gain. |

The mono 48 kHz, 16-bit PCM asset is 494 ms. The first paper edge sounds on the first frame
of the 180 ms deck-edge motion. FFmpeg 9.0.2 measured a −9.2 dBFS
sample peak and −8.9 dBTP true peak. Ten copies starting at one-second intervals
measured −28.2 LUFS integrated with FFmpeg's EBU R128 filter. SHA-256
`052863acc6085e0fe9b34b36ce79df68793d3dc520c0f9e6b25b040a0dc900ac`.
