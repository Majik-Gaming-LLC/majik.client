# Audio asset manifest

| Asset | Origin and dedication | Reproduction and edits |
| --- | --- | --- |
| [riffle.wav](riffle.wav) | Original procedural paper riffle and squared finish. [CC0 1.0](CC0.md). | Run `python tools/audio/render-riffle.py` from the repository root (CPython 3.14.7, standard library only). Fixed seed `0x52494646`. The generator band-limits two runs of paper transients, adds the square-off tail, tapers the edges and applies a fixed gain. |

The mono 48 kHz, 16-bit PCM asset is 380 ms. FFmpeg 9.0.2 measured a −9.3 dBFS
sample peak and −9.0 dBTP true peak. Ten copies starting at one-second intervals
measured −28.0 LUFS integrated with FFmpeg's EBU R128 filter. SHA-256
`80c7151124d160fd1cd9e8c713e4f00b36d132bce06ddb83102236800192bc76`.
