"""Create deterministic five-lane tap and drag-hold drafts from the bundled WAV files.

Requires Python 3.10+ and NumPy. No network requests or Unity runtime dependency.
Run without --write to inspect timing; --write updates only BPM, ID and notes.
Score references guide rhythm roles; audio bands are heuristic cues, not stems.
"""
from __future__ import annotations

import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import re
import wave

import numpy as np

from special_patterns import arrange_special, validate_arrangement
from gesture_patterns import add_side_gestures, validate_side_gestures
from two_thumb_patterns import arrange_two_thumbs, validate_two_thumbs

from hold_phrasing import (arrange_holds, read_tonal_evidence, minimum_hold_seconds,
                          MAX_HOLD_SECONDS, EDGE_WINDOW)

PROJECT = Path(__file__).resolve().parents[1]
SONGS = PROJECT / "Assets/RhythmGame/Songs"
RATE = 11025
HOP = 64
WINDOW = 512
PROFILES = {
    "MarinoImSorryMom": {
        "bpm": 120.0, "song_id": "marino-im-sorry-mom-normal-v9-two-thumbs",
        "offbeat_percentile": 60, "chord_percentile": 84,
        "role_weights": [1.0, 1.1, 0.75], "sixteenths_per_four_bars": 2,
        "percussion_intro_beats": 0,
        "sources": [
            "https://www.sheetmusicplus.com/en/product/i-m-sorry-mom-23806299.html",
            "https://paidtabs.com/RulsAcoustic/q6e78pYIKRg",
            "https://www.songsterr.com/a/wsa/marino-im-sorry-mom-bass-tab-s5603244",
            "https://www.cifraclub.com.br/marino/im-sorry-mom/",
        ],
    },
    "TakPppp": {
        "bpm": 152.0, "song_id": "tak-pppp-normal-v9-two-thumbs",
        "offbeat_percentile": 50, "chord_percentile": 80,
        "role_weights": [1.0, 1.0, 1.05], "sixteenths_per_four_bars": 4,
        "percussion_intro_beats": 16,
        "sources": [
            "https://www.mymusic5.com/ko/keyboardcreators/512237",
            "https://www.mymusic5.com/ko/u3danchou/322758",
            "https://drumtab.co.kr/shop/display/score_detail.php?num=127715",
        ],
    },
}


def analyze_audio(path):
    with wave.open(str(path)) as wav:
        if (wav.getsampwidth(), wav.getframerate()) != (2, 44100):
            raise ValueError("Expected the registered 44.1 kHz PCM16 WAV.")
        channels = wav.getnchannels()
        pcm = np.frombuffer(wav.readframes(wav.getnframes()), dtype="<i2")
        mono = pcm.reshape(-1, channels).mean(axis=1) / 32768.0
    duration = len(mono) / 44100
    # Low-pass before decimation; symmetric filtering keeps audio time zero.
    taps = np.arange(-32, 33)
    kernel = np.sinc(taps * 0.22) * np.hamming(len(taps))
    kernel /= kernel.sum()
    audio = np.convolve(mono, kernel, mode="same")[::4]
    frames = np.lib.stride_tricks.sliding_window_view(
        np.pad(audio, (WINDOW // 2, WINDOW // 2)), WINDOW
    )[::HOP]
    spectrum = np.abs(np.fft.rfft(frames * np.hanning(WINDOW), axis=1))
    frequencies = np.fft.rfftfreq(WINDOW, 1 / RATE)
    flux = np.maximum(0, np.diff(np.log1p(spectrum * 20), axis=0, prepend=0))
    bands = np.stack([
        flux[:, (frequencies >= lo) & (frequencies < hi)].mean(axis=1)
        for lo, hi in [(35, 220), (220, 1800), (1800, 5200)]
    ], axis=1)
    bands /= np.maximum(np.percentile(bands, 95, axis=0), 1e-8)
    strength = bands @ np.array([0.45, 0.35, 0.20])
    strength = np.convolve(strength, [0.2, 0.6, 0.2], mode="same")
    rms = np.sqrt(np.mean(frames ** 2, axis=1))
    peaks = detect_attacks(strength, bands, rms)
    # Keep the strongest transient in a 65 ms neighbourhood.
    accepted = []
    blocked = np.zeros(len(strength), dtype=bool)
    radius = round(0.065 * RATE / HOP)
    for frame in peaks[np.argsort(-strength[peaks], kind="stable")]:
        if not blocked[frame]:
            accepted.append(int(frame))
            blocked[max(0, frame - radius):frame + radius + 1] = True
    peaks = np.array(sorted(accepted))
    # Centre-window spectral flux reaches its maximum just after attack onset.
    times = np.maximum(0, peaks * HOP / RATE - 0.008)
    return duration, times, strength[peaks], bands[peaks], rms[peaks]


def detect_attacks(strength, bands, rms):
    """Union band attacks so quieter accompaniment can survive a louder lead."""
    candidates = set()
    floor = max(0.004, np.percentile(rms, 90) * 0.035)
    for envelope in [strength, *bands.T]:
        local = np.convolve(envelope, np.ones(85) / 85, mode="same")
        peaks = np.where((envelope[1:-1] > envelope[:-2])
                         & (envelope[1:-1] >= envelope[2:]))[0] + 1
        peaks = peaks[(envelope[peaks] > local[peaks] * 1.15 + 0.035)
                      & (rms[peaks] > floor)]
        candidates.update(int(frame) for frame in peaks)
    return np.array(sorted(candidates), dtype=int)


def tempo_candidates(times, strengths):
    candidates = []
    weights = np.minimum(strengths, np.percentile(strengths, 85))
    for bpm in np.arange(75.0, 181.0, 0.05):
        phase = times * (bpm / 60) * 2 * np.pi
        # Quarter and eighth pulses; offbeats must not cancel the beat estimate.
        score = abs(np.sum(weights * np.exp(1j * phase)))
        score += 0.5 * abs(np.sum(weights * np.exp(2j * phase)))
        candidates.append((score / weights.sum(), bpm))
    best = []
    for score, bpm in sorted(candidates, reverse=True):
        if all(abs(bpm - other[0]) > 1.5 for other in best):
            best.append((round(float(bpm), 3), round(float(score), 4)))
        if len(best) == 6:
            break
    return best


def fit_grid(times, strengths, bpm):
    period = 60 / bpm
    phases = np.arange(0, period, 0.001)
    delta = np.abs((times[:, None] - phases + period / 2) % period - period / 2)
    score = (np.exp(-0.5 * (delta / 0.024) ** 2)
             * np.minimum(strengths, np.percentile(strengths, 85))[:, None]).sum(axis=0)
    return float(phases[np.argmax(score)])


def create_notes(duration, times, strengths, bands, profile):
    bpm = profile["bpm"]
    beat = 60 / bpm
    phase = fit_grid(times, strengths, bpm)
    # These labels describe a design role inferred from mixed audio. A low band
    # cannot distinguish a kick, bass guitar and low guitar string reliably.
    role_names = ("low_pulse", "melodic_attack", "percussive_attack")
    role_scores = bands * np.array(profile["role_weights"])
    intro_end = phase + profile["percussion_intro_beats"] * beat
    role_scores[times < intro_end, 2] = 0
    selected = []
    # Every candidate must have a detected attack within 50 ms; never fill rests.
    # A full beat is easier to read than the more selective eighth-note accents.
    for step in range(int((duration - phase) / (beat / 2)) + 1):
        target = phase + step * beat / 2
        if target < 1.5 or target > duration - 0.65:
            continue
        near = np.where((np.abs(times - target) <= 0.050)
                        & (times >= 1.5) & (times <= duration - 0.65))[0]
        if not len(near):
            continue
        local_mask = np.abs(times - target) <= 4 * beat
        local = strengths[local_mask]
        threshold = np.percentile(local, 15 if step % 2 == 0
                                  else profile["offbeat_percentile"])
        # Keep audible low-string / treble / percussion responses even when the
        # weighted full-mix envelope alone would discard them on an offbeat.
        index = int(near[np.argmax(strengths[near] + 0.25 * role_scores[near].max(axis=1))])
        role_thresholds = np.maximum(1.05, np.percentile(role_scores[local_mask], 90, axis=0))
        supported = role_scores[index] >= role_thresholds
        if strengths[index] < threshold and not supported.any():
            continue
        selected.append((step / 2, index, "quarter" if step % 2 == 0 else "eighth"))

    # A few clearly audible subdivisions, suggested by bass/guitar syncopation.
    # Bound density in four-bar phrases; never create a continuous 16th stream.
    selected_times = [times[index] for _, index, _ in selected]
    fine_candidates = []
    for index, time in enumerate(times):
        if time < 1.5 or time > duration - 0.65:
            continue
        tick = round((time - phase) / beat * 4)
        if tick % 2 == 0 or abs(time - phase - tick * beat / 4) > 0.028:
            continue
        if min((abs(time - other) for other in selected_times), default=10) < 0.088:
            continue
        window = np.abs(times - time) < beat * 4
        fine_threshold = np.maximum(0.9, np.percentile(role_scores[window], 88, axis=0))
        if not np.any(role_scores[index] >= fine_threshold):
            continue
        # Require nearby eighth/quarter notes: isolated noise is not a fill.
        if sum(abs(time - other) < beat for other in selected_times) < 2:
            continue
        fine_candidates.append((float(role_scores[index].max()), tick, index))
    phrase_counts = Counter()
    for _, tick, index in sorted(fine_candidates, reverse=True):
        phrase = tick // 64
        if phrase_counts[phrase] >= profile["sixteenths_per_four_bars"]:
            continue
        selected.append((tick / 4, index, "sixteenth"))
        phrase_counts[phrase] += 1
    selected.sort(key=lambda item: times[item[1]])

    # Alternate hands in short, repeatable phrases; spectral bass accents prefer
    # the outer lanes. Lane choices are game design, not inferred piano pitches.
    patterns = [(0, 3, 1, 4, 2, 0, 3, 1), (4, 1, 3, 0, 2, 4, 1, 3),
                (1, 3, 0, 2, 4, 1, 3, 2), (3, 1, 4, 2, 0, 3, 1, 2)]
    notes = []
    events = []
    last_lane = np.full(5, -10.0)
    lane_counts = np.zeros(5, dtype=int)
    previous_lane = -1
    chord_threshold = np.percentile(strengths, profile["chord_percentile"])
    last_chord = -10.0
    pair_thresholds = np.maximum(0.7, np.percentile(role_scores, 70, axis=0))
    for ordinal, (beat_position, index, subdivision) in enumerate(selected):
        time = round(float(times[index]), 6)
        recent_count = sum(time - note["time"] < 1 for note in notes)
        if recent_count >= 9:
            continue
        pattern = patterns[int(beat_position // 16) % len(patterns)]
        preferred = pattern[ordinal % len(pattern)]
        role = int(np.argmax(role_scores[index]))
        if role == 0:
            preferred = 0 if previous_lane >= 2 else 4
        elif role == 1:
            preferred = (1, 2, 3, 2)[ordinal % 4]
        elif int(beat_position) % 2 == 1:
            preferred = 2
        available = [lane for lane in range(5) if time - last_lane[lane] >= 0.30]
        if not available:
            continue
        lane = min(available, key=lambda value: (
            3 * (value == previous_lane) + abs(value - preferred)
            + 0.035 * lane_counts[value], value))
        lanes = [lane]
        # At most one two-note accent per bar, with no same-lane rapid jacks.
        # Pair low accompaniment with an upper attack only when both have audio
        # evidence. A loud single-band event alone no longer creates a chord.
        layered = role_scores[index, 0] >= pair_thresholds[0] and np.any(
            role_scores[index, 1:] >= pair_thresholds[1:])
        upper_role = 1 + int(np.argmax(role_scores[index, 1:]))
        if (subdivision == "quarter" and layered and strengths[index] >= chord_threshold
                and time - last_chord >= beat * 4 - 0.06 and recent_count <= 7):
            opposite = [other for other in available if abs(other - lane) >= 2]
            if opposite:
                lanes.append(min(opposite, key=lambda value: (lane_counts[value], abs(value - (4 - lane)), value)))
                last_chord = time
        for value in sorted(lanes):
            notes.append({"lane": value, "time": time})
            last_lane[value] = time
            lane_counts[value] += 1
        previous_lane = lane
        events.append({"time": time, "lanes": sorted(lanes), "beat_position": beat_position,
                       "subdivision": subdivision,
                       "role_hints": [role_names[0], role_names[upper_role]] if len(lanes) > 1 else [role_names[role]],
                       "band_strengths": dict(zip(role_names, np.round(bands[index], 4).tolist())),
                       "strength": round(float(strengths[index]), 4),
                       "grid_error_ms": round((time - phase - beat_position * beat) * 1000, 2)})
    return notes, events, phase


def validate_notes(notes, duration, bpm=120):
    if len(notes) < 100:
        raise ValueError("Not enough notes for a full-song draft.")
    last_lane = [-10.0] * 5
    by_time = Counter()
    gaps = []
    for note in notes:
        lane, time = note["lane"], note["time"]
        if not 0 <= lane < 5 or not np.isfinite(time) or not 1.5 <= time < duration:
            raise ValueError(f"Invalid note: {note}")
        gaps.append(time - last_lane[lane])
        if gaps[-1] < 0.2999:
            raise ValueError(f"Repeated lane is too close: {note}")
        last_lane[lane] = time
        by_time[time] += 1
    if notes != sorted(notes, key=lambda note: (note["time"], note["lane"])):
        raise ValueError("Notes must be sorted.")
    if max(by_time.values()) > 2 or set(note["lane"] for note in notes) != set(range(5)):
        raise ValueError("Expected five lanes and at most two simultaneous notes.")
    if notes[-1]["time"] < duration * 0.9:
        raise ValueError("Chart does not cover the end of the song.")
    event_times = sorted(by_time)
    minimum_event_gap = min(np.diff(event_times))
    if minimum_event_gap < 0.0879:
        raise ValueError("Distinct attacks are too close for this normal draft.")
    peak_density = max(sum(t <= note["time"] < t + 1 for note in notes) for t in by_time)
    if peak_density > 9:
        raise ValueError("Normal draft exceeds nine notes in a one-second window.")
    chains = {}
    for note in notes:
        if note.get("chainId", 0):
            chains.setdefault(note["chainId"], []).append(note)
    for points in chains.values():
        if len(points) < 2:
            raise ValueError("A hold needs at least two checkpoints.")
        if points[-1]["time"] - points[0]["time"] < minimum_hold_seconds(bpm) - 1e-6:
            raise ValueError("Musical holds must last approximately one beat or more.")
        occupied = [note for note in notes if points[0]["time"] <= note["time"] <= points[-1]["time"]]
        for note in occupied:
            if note in points:
                continue
            fraction = (note["time"] - points[0]["time"]) / (points[-1]["time"] - points[0]["time"])
            target = points[0]["lane"] + fraction * (points[-1]["lane"] - points[0]["lane"])
            if note.get("chainId", 0) or abs(note["lane"] - target) < 1.65:
                raise ValueError("A tap or second hold conflicts with the held finger.")
        for a, b in zip(points, points[1:]):
            if not minimum_hold_seconds(bpm) - 1e-6 <= b["time"] - a["time"] <= MAX_HOLD_SECONDS or abs(b["lane"] - a["lane"]) > 1:
                raise ValueError("Hold path moves too quickly.")
    return {
        "hold_path_count": len(chains), "hold_checkpoint_count": sum(map(len, chains.values())),
        "note_count": len(notes), "chord_count": sum(value == 2 for value in by_time.values()),
        "lane_counts": [sum(note["lane"] == lane for note in notes) for lane in range(5)],
        "first_note_seconds": notes[0]["time"], "last_note_seconds": notes[-1]["time"],
        "minimum_same_lane_gap_seconds": round(min(gaps), 6),
        "minimum_event_gap_seconds": round(float(minimum_event_gap), 6),
        "average_notes_per_second": round(len(notes) / duration, 3),
        "max_notes_in_one_second": peak_density,
    }


def write_asset(path, profile, notes):
    validate_side_gestures(notes)
    validate_two_thumbs(notes)
    source = path.read_text(encoding="utf-8")
    # Only this known SongChart schema is supported; fail rather than drop fields.
    if not re.search(r"^  notes:(?: \[\])?\n(?:  - lane: \d+\n    time: [\d.]+\n(?:    chainId: \d+\n)?(?:    special: [01]\n    offset: [-\d.]+\n)?(?:    gesture: [0-3]\n)?)*\s*\Z", source, re.M):
        raise ValueError(f"Unexpected notes serialization: {path}")
    source = re.sub(r"^  bpm: .*", f"  bpm: {profile['bpm']:g}", source, flags=re.M)
    source = re.sub(r"^  songId: .*", f"  songId: {profile['song_id']}", source, flags=re.M)
    source = source[:source.index("  notes:")] + "  notes:\n"
    source += "".join(f"  - lane: {note['lane']}\n    time: {note['time']:.6f}\n    chainId: {note.get('chainId', 0)}\n    special: {int(note.get('special', False))}\n    offset: {note.get('offset', 0):.6f}\n    gesture: {note.get('gesture', 0)}\n" for note in notes)
    path.write_text(source, encoding="utf-8", newline="\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true")
    parser.add_argument("--report-dir", type=Path, help="Optional analysis JSON output directory")
    args = parser.parse_args()
    # These profiles create the historical mixed-audio draft. A score-authored
    # chart must not silently revert to that draft when this old command is used.
    if args.write:
        protected = [folder for folder in PROFILES
                     if "-score-" in (SONGS / folder / "Song.asset").read_text(encoding="utf-8")]
        if protected:
            parser.error("Score-authored charts are registered: " + ", ".join(protected)
                         + ". Use their Tools/score_rechart_*.py authoring commands; "
                         "this mixed-audio draft writer cannot replace them.")
    for folder, profile in PROFILES.items():
        path = SONGS / folder / "Music.wav"
        duration, times, strengths, bands, rms = analyze_audio(path)
        candidates = tempo_candidates(times, strengths)
        if abs(candidates[0][0] - profile["bpm"]) > 0.15:
            raise ValueError(f"{folder}: audio tempo no longer matches the profile.")
        notes, events, phase = create_notes(duration, times, strengths, bands, profile)
        notes, paths = arrange_holds(notes, events, read_tonal_evidence(path), profile, phase)
        validate_notes(notes, duration, profile['bpm'])
        notes, special_paths = arrange_special(notes, profile['bpm'], duration)
        notes = add_side_gestures(notes, profile['bpm'])
        notes, thumb_report = arrange_two_thumbs(notes)
        active_ids = {n.get('chainId') for n in notes if not n.get('special')}
        paths = [p for p in paths if p['points'][0].get('chainId') in active_ids]
        by_chain = {n['chainId']: [p for p in notes if p.get('chainId') == n['chainId']]
                    for n in notes if n.get('chainId') and not n.get('special')}
        paths = [dict(p, points=by_chain[p['points'][0]['chainId']]) for p in paths]
        summary = {"song": folder, "draft": True, "chart_version": 9,
                   "two_thumb_arrangement": thumb_report,
                   "song_id": profile["song_id"],
                   **validate_side_gestures(notes),
                   "side_gesture_basis": "Flicks replace isolated side attacks outside hold/centre intervals. Side holds remain ordinary holds. All note times and centre traces are preserved.",
                   "special_paths": special_paths,
                   "special_basis": "Authored beat-grid gestures inside the centre lane; not sustained-note transcription.", "bpm": profile["bpm"],
                   "hold_paths": paths,
                   "hold_basis": "Component onset, short-window release/reattack boundaries and long-window continuity; fixed-lane holds, not instrument or melody transcription.",
                   "hold_boundary_window_seconds": round(EDGE_WINDOW / RATE, 6),
                   "minimum_hold_seconds": minimum_hold_seconds(profile["bpm"]),
                   "tap_draft_event_count": len(events),
                   "role_basis": "Mixed-audio frequency bands plus score-inspired design; not instrument isolation or full-score transcription.",
                   "reference_observations": "Tools/chart_references.json",
                   "percussion_role_starts_seconds": round(phase + profile["percussion_intro_beats"] * 60 / profile["bpm"], 6),
                   "role_event_counts": dict(Counter(role for event in events for role in event["role_hints"])),
                   "subdivision_counts": dict(Counter(event["subdivision"] for event in events)),
                   "duration_seconds": round(duration, 6),
                   "audio_sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
                   "analysis_sample_rate": RATE, "hop_samples": HOP,
                   "beat_phase_seconds": round(phase, 6), "detected_onsets": len(times),
                   "tempo_candidates": candidates, "references": profile["sources"],
                   **validate_arrangement(notes, duration),
                   "median_grid_error_ms": round(float(np.median([abs(e["grid_error_ms"]) for e in events])), 2),
                   "notes_sha256": hashlib.sha256(json.dumps(notes, separators=(",", ":")).encode()).hexdigest()}
        print(json.dumps(summary, indent=2))
        if args.report_dir:
            args.report_dir.mkdir(parents=True, exist_ok=True)
            (args.report_dir / f"{folder}.json").write_text(
                json.dumps({**summary, "events": events}, indent=2) + "\n", encoding="utf-8")
        if args.write:
            write_asset(SONGS / folder / "Song.asset", profile, notes)


if __name__ == "__main__":
    main()
