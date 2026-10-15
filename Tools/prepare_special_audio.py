"""Prepare the CC0 special-pattern percussion assets and a start/hold/finish preview.

Requires ffmpeg. Sources and licenses are recorded in Assets/RhythmGame/Audio/SOURCES.txt.
Original downloads stay outside Assets; the game ships only the three edited WAVs.
"""
import argparse
import array
import hashlib
import json
import math
from pathlib import Path
import random
import subprocess
import uuid
import wave

RATE = 44100
PROJECT = Path(__file__).resolve().parents[1]


def decode(ffmpeg, path, highpass):
    data = subprocess.check_output([
        str(ffmpeg), "-v", "error", "-i", str(path), "-af", f"highpass=f={highpass}",
        "-ar", str(RATE), "-ac", "1", "-f", "f32le", "-",
    ])
    samples = array.array("f")
    samples.frombytes(data)
    return list(samples)


def trim_attack(samples, duration):
    threshold = max(map(abs, samples)) * 0.06
    onset = next(i for i, sample in enumerate(samples) if abs(sample) >= threshold)
    onset = max(0, onset - int(RATE * 0.001))
    length = int(RATE * duration)
    result = samples[onset:onset + length]
    result += [0.0] * (length - len(result))
    for i in range(length):
        result[i] *= min(1, i / (RATE * 0.0005)) * min(1, (length - 1 - i) / (RATE * 0.035))
    return result


def normalize(samples, level):
    scale = level / max(0.0001, max(map(abs, samples)))
    return [s * scale for s in samples]


def mix(target, samples, offset=0, gain=1):
    for i, sample in enumerate(samples[:len(target) - offset]):
        target[offset + i] += sample * gain


def save(path, samples):
    assert all(math.isfinite(s) and abs(s) < 1 for s in samples), path
    pcm = array.array("h", (round(s * 32767) for s in samples))
    with wave.open(str(path), "wb") as file:
        file.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        file.writeframes(pcm.tobytes())
    return {"seconds": len(samples) / RATE, "peak": max(map(abs, samples)),
            "rms": math.sqrt(sum(s * s for s in samples) / len(samples)),
            "sha256": hashlib.sha256(path.read_bytes()).hexdigest()}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--ffmpeg", type=Path, required=True)
    parser.add_argument("--source-dir", type=Path, required=True)
    args = parser.parse_args()
    shaker_path = args.source_dir / "shekere-607221-preview.mp3"
    cymbal_path = args.source_dir / "cymbal-2317-original.wav"
    shaker = normalize(trim_attack(decode(args.ffmpeg, shaker_path, 1800), 0.14), 0.65)
    cymbal = decode(args.ffmpeg, cymbal_path, 700)
    finish = normalize(trim_attack(cymbal, 0.55), 0.72)
    # A two-bar 120 BPM eighth-note shaker, with alternating hand accents.
    loop = [0.0] * (4 * RATE)
    for beat in range(16):
        mix(loop, shaker, round(beat * 0.25 * RATE), 1 if beat % 2 == 0 else 0.65)

    # A deep kick, snare-like transient and real cymbal give the start more weight.
    start = normalize(trim_attack(cymbal, 0.42), 0.4)
    noise = random.Random(20261015)
    for i in range(len(start)):
        t = i / RATE
        attack = min(1, t / 0.0005)
        phase = 2 * math.pi * (62 * t + 140 / 65 * (1 - math.exp(-65 * t)))
        body = (math.sin(phase) + 0.28 * math.sin(2 * phase)) * math.exp(-22 * t)
        snap = (noise.random() * 2 - 1) * math.exp(-65 * t) * 0.30
        start[i] += (body * 0.9 + snap) * attack * min(1, (len(start) - 1 - i) / (RATE * 0.02))
    start = normalize([math.tanh(s * 1.3) for s in start], 0.92)
    assets = PROJECT / "Assets/RhythmGame/Audio/Resources/Rhythm"
    importer = (assets / "NormalHitClap.wav.meta").read_text(encoding="utf-8")
    stats = {}
    for name, samples in [("SpecialStart", start), ("SpecialShakerLoop", loop), ("SpecialComplete", finish)]:
        path = assets / (name + ".wav")
        stats[name] = save(path, samples)
        meta = path.with_suffix(".wav.meta")
        if not meta.exists():
            lines = importer.splitlines()
            lines[1] = "guid: " + uuid.uuid4().hex
            meta.write_text("\n".join(lines) + "\n", encoding="utf-8")
    preview = [0.0] * int(5.5 * RATE)
    mix(preview, start, int(0.35 * RATE), 0.65)
    mix(preview, loop, int(0.35 * RATE), 0.65 * 0.22)
    mix(preview, finish, int(4.35 * RATE), 0.65 * 0.78)
    stats["preview"] = save(args.source_dir / "special-pattern-preview.wav", preview)
    stats["sources"] = {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in [shaker_path, cymbal_path]}
    (args.source_dir / "audio-validation.json").write_text(json.dumps(stats, indent=2), encoding="utf-8")
    print(json.dumps(stats, indent=2))


if __name__ == "__main__":
    main()
