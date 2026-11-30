"""Monta la grabación de Unity y reconstruye el audio de sus eventos registrados."""
from pathlib import Path
import math
import re
import subprocess
import sys
import wave

import imageio_ffmpeg
import numpy as np

frames, logfile, movie = map(Path, sys.argv[-3:])
rate, fps = 22050, 25
total = len(list(frames.glob("*.jpg")))
if not total or not (frames / f"{total - 1:05d}.jpg").exists():
    raise SystemExit("Faltan fotogramas consecutivos.")
movie.parent.mkdir(parents=True, exist_ok=True)
mix = np.zeros(int(total * rate / fps), dtype=np.float32)
time = np.arange(len(mix)) / rate
mix += (.018 * np.sin(2 * np.pi * 43.5 * time) + .009 * np.sin(2 * np.pi * 65.2 * time)) * (.66 + .34 * np.cos(time * .5))
presets = {"shot": (.22, 260, 90, .39), "mark": (.25, 460, 880, .04),
           "step": (.57, 94, 52, .28), "load": (.23, 170, 360, .11)}
for index, cue in re.findall(r"RASTRO_AUDIO frame=(\d+) cue=(\w+)", logfile.read_text(encoding="utf-8", errors="replace")):
    start = int(int(index) * rate / fps)
    length, f0, f1, grain = presets[cue]
    count = min(int(length * rate), len(mix) - start)
    if count <= 0:
        continue
    t = np.arange(count) / (length * rate)
    phase = np.cumsum(2 * np.pi * np.linspace(f0, f1, count) / rate)
    noise = np.random.default_rng(7721).uniform(-1, 1, count)
    smooth = np.convolve(noise, np.array([.15, .22, .26, .22, .15]), mode="same")[:count]
    attack = np.minimum(t * 47, 1)
    signal = attack * np.exp(-t * 5) * (1 - t) * (.39 * np.sin(phase) + .15 * np.sin(1.52 * phase) + grain * smooth)
    mix[start:start + count] += signal * .72
fade = min(len(mix) // 2, int(.28 * rate))
mix[:fade] *= np.linspace(0, 1, fade)
mix[-fade:] *= np.linspace(1, 0, fade)
driver = frames / "demo.wav"
with wave.open(str(driver), "wb") as handle:
    handle.setparams((1, 2, rate, len(mix), "NONE", "not compressed"))
    handle.writeframes((np.clip(mix, -1, 1) * 32767).astype("<i2").tobytes())
subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-v", "error", "-y", "-framerate", str(fps),
                "-i", str(frames / "%05d.jpg"), "-i", str(driver), "-c:v", "libx264",
                "-crf", "18", "-preset", "fast", "-pix_fmt", "yuv420p", "-c:a", "aac",
                "-b:a", "128k", "-shortest", "-movflags", "+faststart", str(movie)], check=True)
print(f"{total} frames · {total / fps:.2f} s")
