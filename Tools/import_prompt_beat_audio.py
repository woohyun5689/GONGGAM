"""Import user-provided PCM hits and record all 16 source files (no Unity execution)."""
import argparse
import array
import hashlib
import json
import math
from pathlib import Path
import uuid
import wave


def sha(data):
    return hashlib.sha256(data).hexdigest()


def meta(path, body):
    target = Path(str(path) + ".meta")
    if not target.exists():
        target.write_text("fileFormatVersion: 2\nguid: " + uuid.uuid4().hex + "\n" + body, encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, required=True)
    args = parser.parse_args()
    project = Path(__file__).resolve().parents[1]
    audio = project / "Assets/RhythmGame/Audio"
    destination = audio / "Resources/Rhythm/PromptBeat"
    destination.mkdir(parents=True, exist_ok=True)
    meta(destination, "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n")
    audio_meta = """AudioImporter:
  externalObjects: {}
  serializedVersion: 7
  defaultSettings:
    serializedVersion: 2
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 48000
    compressionFormat: 0
    quality: 1
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {}
  forceToMono: 0
  normalize: 0
  loadInBackground: 0
  ambisonic: 0
  3D: 0
  userData:
  assetBundleName:
  assetBundleVariant:
"""
    names = ["note-hit-original", "note-hit-blue", "note-hit-red", "long-note-original"]
    names += [f"long-note-{color}-step-{step}" for color in ("blue", "red") for step in range(1, 5)]
    names += ["note-hit-preview", "long-note-preview", "long-note-blue-preview", "long-note-red-preview"]
    records = []
    for name in names:
        source = args.source / (name + ".wav")
        source_bytes = source.read_bytes()
        with wave.open(str(source), "rb") as wav:
            rate, channels, width, frames = wav.getframerate(), wav.getnchannels(), wav.getsampwidth(), wav.getnframes()
            if width != 2 or channels != 1 or rate != 48000:
                raise ValueError(f"Unexpected source PCM format: {source}")
            samples = array.array("h", wav.readframes(frames))
        peak = max(abs(x) for x in samples) / 32768
        rms = math.sqrt(sum(x * x for x in samples) / len(samples)) / 32768
        active = [i for i, value in enumerate(samples) if abs(value) > 32]
        preview = "preview" in name
        record = dict(file=source.name, source=str(source.resolve()), sourceSha256=sha(source_bytes),
                      seconds=frames / rate, frames=frames, sampleRate=rate, channels=channels, bits=width * 8,
                      peakDbFS=20 * math.log10(max(peak, 1e-9)), rmsDbFS=20 * math.log10(max(rms, 1e-9)),
                      onsetAboveMinus60DbMs=active[0] / rate * 1000,
                      lastSample=samples[-1] / 32768,
                      role="comparison montage; not imported" if preview else "gameplay one-shot")
        if not preview:
            # Preserve the original attack, pitch and baked-in step gains. Only
            # soften the truncated tail; no normalization or source-file writes.
            fade = min(len(samples), round(rate * .004))
            for i in range(fade):
                gain = .5 * (1 + math.cos(math.pi * i / (fade - 1)))
                samples[len(samples) - fade + i] = round(samples[len(samples) - fade + i] * gain)
            output = destination / source.name
            with wave.open(str(output), "wb") as wav:
                wav.setnchannels(channels)
                wav.setsampwidth(width)
                wav.setframerate(rate)
                wav.writeframes(samples.tobytes())
            meta(output, audio_meta)
            record.update(resource="Rhythm/PromptBeat/" + name, outputSha256=sha(output.read_bytes()), tailFadeMs=4)
        records.append(record)
    report = audio / "PromptBeat-provenance.json"
    export = args.source / "Export-NoteHitSounds.ps1"
    report.write_text(json.dumps(dict(
        source="User-provided sounds from their previous game; reuse requested in this project.",
        license="User-supplied assets. No new public license is assigned; these are not UI SFX/CC0 assets.",
        preparation="Original 48 kHz mono PCM16; final 4 ms cosine fade only. Original source files untouched.",
        sourceExporter=str(export.resolve()), sourceExporterSha256=sha(export.read_bytes()),
        method="WAV/sample analysis and source-code inspection only; no listening, Unity import, build or tests.",
        palette="Blue: left lanes (0,1). Red: right lanes (3,4). Original: centre start. Scratch: flick overlay.",
        steps="Successful interior checkpoints spread over steps 1-3; successful tail uses step 4. Centre follows offset side, retaining the previous side when returning to zero.",
        support="Existing CC0 Minimal processing/streaming loops remain at reduced playback gain (0.035/0.045).",
        files=records), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    meta(report, "TextScriptImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n")
    print(f"Inspected {len(records)} WAV files; imported {sum('resource' in r for r in records)} one-shots. Report: {report}")


if __name__ == "__main__":
    main()
