"""Prepare short lane hits from the user's 99 Drum Samples II folder.

Uses only Python's standard library. Originals are never changed; existing
Unity GUIDs are preserved. SOURCES.txt records the sample pack's license.
"""
import argparse
import hashlib
import json
import math
from pathlib import Path
import uuid
import wave


PROJECT = Path(__file__).resolve().parents[1]
ASSETS = PROJECT / "Assets/RhythmGame/Audio/Resources/Rhythm"
# Display lane, source filename, resource name, seconds, playback gain.
LANES = (
    (1, "Kick - Tight.wav", "Lane1Kick", 0.160, 0.83),
    (2, "Snare - Tight.wav", "Lane2Snare", 0.160, 0.83),
    (4, "Hats - Sweet.wav", "Lane4HiHat", 0.090, 0.57),
    (5, "clap.1.wav", "NormalHitClap", 0.120, 0.75),
)


def prepare(source, target, seconds):
    with wave.open(str(source), "rb") as audio:
        params = audio.getparams()
        assert params.sampwidth == 3 and params.framerate == 44100
        frames = round(params.framerate * seconds)
        assert params.nframes >= frames
        data = bytearray(audio.readframes(frames))
    fade = round(params.framerate * 0.015)
    for frame in range(frames - fade, frames):
        gain = 0.5 * (1 + math.cos(math.pi * (frame - frames + fade) / (fade - 1)))
        for channel in range(params.nchannels):
            offset = (frame * params.nchannels + channel) * 3
            value = int.from_bytes(data[offset:offset + 3], "little", signed=True)
            data[offset:offset + 3] = round(value * gain).to_bytes(3, "little", signed=True)
    with wave.open(str(target), "wb") as audio:
        audio.setparams(params)
        audio.writeframes(data)
    assert data[-params.nchannels * 3:] == bytes(params.nchannels * 3)
    meta = Path(str(target) + ".meta")
    if not meta.exists():
        template = (ASSETS / "NormalHitClap.wav.meta").read_text(encoding="utf-8")
        old_guid = next(line for line in template.splitlines() if line.startswith("guid:"))
        meta.write_text(template.replace(old_guid, "guid: " + uuid.uuid4().hex), encoding="utf-8")
    return params.nchannels, data


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="99 Drum Samples II folder")
    parser.add_argument("--preview-dir", type=Path, default=PROJECT.parent / "output/hit-sounds")
    args = parser.parse_args()
    ASSETS.mkdir(parents=True, exist_ok=True)
    args.preview_dir.mkdir(parents=True, exist_ok=True)
    preview = [0] * (round(44100 * 0.6) * 4 * 2)
    records = []
    for index, (lane, filename, resource, seconds, gain) in enumerate(LANES):
        source = args.source / filename
        original_hash = hashlib.sha256(source.read_bytes()).hexdigest()
        target = ASSETS / (resource + ".wav")
        channels, data = prepare(source, target, seconds)
        assert hashlib.sha256(source.read_bytes()).hexdigest() == original_hash
        with wave.open(str(target), "rb") as audio:
            assert audio.getnframes() == round(seconds * 44100)
            assert audio.readframes(audio.getnframes()) == data
        offset = round(index * 0.6 * 44100) * 2
        for frame in range(len(data) // (3 * channels)):
            for channel in range(2):
                byte = (frame * channels + min(channel, channels - 1)) * 3
                sample = int.from_bytes(data[byte:byte + 3], "little", signed=True)
                preview[offset + frame * 2 + channel] = round(sample / 256 * gain * 0.65)
        records.append({"lane": lane, "source": filename, "source_sha256": original_hash,
                        "resource": resource, "seconds": seconds, "fade_out_ms": 15,
                        "channels": channels, "bits": 24, "rate": 44100, "runtime_gain": gain,
                        "output_sha256": hashlib.sha256(target.read_bytes()).hexdigest()})
    preview_path = args.preview_dir / "lane-drums-preview.wav"
    with wave.open(str(preview_path), "wb") as audio:
        audio.setparams((2, 2, 44100, 0, "NONE", "not compressed"))
        audio.writeframes(b"".join(x.to_bytes(2, "little", signed=True) for x in preview))
    (args.preview_dir / "lane-samples.json").write_text(
        json.dumps(records, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(json.dumps({"lanes": records, "preview": str(preview_path)}, ensure_ascii=False))


if __name__ == "__main__":
    main()
