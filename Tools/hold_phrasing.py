"""Audio-bounded sustain evidence from mixed audio, never a stem transcription.

Pitch templates measure whether a tonal component actually persists between attacks.
They cannot identify its instrument or recover a sung melody from a full mix.
"""
from __future__ import annotations

import wave
import numpy as np

RATE = 11025
HOP = 128
WINDOW = 4096
EDGE_WINDOW = 1024
PITCHES = np.arange(36, 89)
MAX_HOLD_SECONDS = 3.2


def minimum_hold_seconds(bpm):
    # Approximately one beat, allowing for a short release before the next attack.
    return max(0.35, 0.9 * 60 / bpm)


def read_tonal_evidence(path):
    with wave.open(str(path)) as source:
        if source.getsampwidth() != 2 or source.getframerate() != 44100:
            raise ValueError("Expected 44.1 kHz PCM16 audio.")
        pcm = np.frombuffer(source.readframes(source.getnframes()), dtype="<i2")
        audio = pcm.reshape(-1, source.getnchannels()).mean(axis=1) / 32768.0
    taps = np.arange(-32, 33)
    kernel = np.sinc(taps * 0.22) * np.hamming(len(taps))
    audio = np.convolve(audio, kernel / kernel.sum(), mode="same")[::4]
    return tonal_evidence(audio)


def tonal_evidence(audio):
    frames = np.lib.stride_tricks.sliding_window_view(
        np.pad(audio, (WINDOW // 2, WINDOW // 2)), WINDOW)[::HOP]
    energies = []
    edge_energies = []
    rms = []
    frequencies = 440 * 2 ** ((PITCHES - 69) / 12)
    window = np.hanning(WINDOW)
    for start in range(0, len(frames), 256):
        block = frames[start:start + 256]
        spectrum = np.abs(np.fft.rfft(block * window, axis=1)).astype(np.float32)
        # Suppress broadband drum/noise energy without assuming an isolated vocal track.
        neighbourhood = np.lib.stride_tricks.sliding_window_view(
            np.pad(spectrum, ((0, 0), (8, 8)), mode="edge"), 17, axis=1)
        tonal = np.maximum(0, spectrum - np.median(neighbourhood, axis=2))
        score = np.zeros((len(block), len(PITCHES)))
        for harmonic in range(1, 5):
            bins = np.round(frequencies * harmonic * WINDOW / RATE).astype(int)
            bins = np.clip(bins, 1, spectrum.shape[1] - 2)
            score += np.maximum.reduce([tonal[:, bins - 1], tonal[:, bins], tonal[:, bins + 1]]) / harmonic
        energies.append(score)
        # The 372 ms pitch window above blurs releases and repeated attacks.
        # Use a separate 93 ms window for note boundaries, on the same time axis.
        centre = WINDOW // 2
        short = block[:, centre - EDGE_WINDOW // 2:centre + EDGE_WINDOW // 2]
        edge_spectrum = np.abs(np.fft.rfft(short * np.hanning(EDGE_WINDOW), n=WINDOW, axis=1))
        edge_neighbours = np.lib.stride_tricks.sliding_window_view(
            np.pad(edge_spectrum, ((0, 0), (16, 16)), mode="edge"), 33, axis=1)
        edge_tonal = np.maximum(0, edge_spectrum - np.median(edge_neighbours, axis=2))
        edge_score = np.zeros_like(score)
        for harmonic in range(1, 4):
            bins = np.round(frequencies * harmonic * WINDOW / RATE).astype(int)
            bins = np.clip(bins, 1, edge_spectrum.shape[1] - 2)
            edge_score += edge_tonal[:, bins] / harmonic
        edge_energies.append(edge_score)
        # A shorter RMS envelope exposes breaths that the pitch-analysis window smears.
        rms.extend(np.sqrt(np.mean(block[:, centre - 256:centre + 256] ** 2, axis=1)))
    return {"times": np.arange(len(frames)) * HOP / RATE,
            "energy": np.concatenate(energies), "edge_energy": np.concatenate(edge_energies),
            "rms": np.asarray(rms)}


def sustain_metrics(evidence, start, end, role="melody", component=None):
    times, energy, rms = evidence["times"], evidence["energy"], evidence["rms"]
    region = (times >= start + 0.055) & (times <= end - 0.035)
    head = (times >= start + 0.055) & (times <= start + 0.20)
    if region.sum() < 8 or not head.any():
        return None
    pitches = np.where((PITCHES >= (36 if role == "bass" else 55)) &
                       (PITCHES <= (60 if role == "bass" else 88)))[0]
    strength = np.median(energy[head], axis=0)
    ranked = pitches[np.argsort(strength[pitches])[-4:]] if component is None else [component]
    if np.max(strength[ranked]) < 1e-6:
        return None
    best = None
    for pitch in ranked:
        prominence = strength[pitch] / max(np.max(strength[pitches]), 1e-9)
        if prominence < 0.30:
            continue
        values = energy[region, pitch]
        peak = np.percentile(values, 90)
        continuity = np.percentile(values, 10) / max(peak, 1e-9)
        active = values >= max(peak * 0.28, strength[pitch] * 0.25)
        gaps = np.flatnonzero(np.diff(np.r_[True, active, True]))
        longest_gap = max((b - a for a, b in zip(gaps[::2], gaps[1::2])), default=0) * HOP / RATE
        level = rms[region]
        rms_ratio = np.percentile(level, 10) / max(np.percentile(level, 90), 1e-9)
        audible = level >= max(np.percentile(level, 90) * 0.10, np.percentile(rms, 75) * 0.06)
        breaks = np.flatnonzero(np.diff(np.r_[True, audible, True]))
        silent_gap = max((b - a for a, b in zip(breaks[::2], breaks[1::2])), default=0) * HOP / RATE
        # Also reject a long, very quiet residual/reverb tail.
        audibility = np.percentile(level, 10) / max(np.percentile(rms, 75), 1e-9)
        quality = continuity * 0.6 + active.mean() * 0.2 + min(1, audibility) * 0.2
        result = {"midi_component": int(PITCHES[pitch]), "continuity": round(float(continuity), 4),
                  "active_fraction": round(float(active.mean()), 4), "longest_gap_seconds": round(float(longest_gap), 4),
                  "rms_ratio": round(float(rms_ratio), 4), "audibility": round(float(audibility), 4),
                  "silent_gap_seconds": round(float(silent_gap), 4),
                  "prominence": round(float(prominence), 4), "quality": round(float(quality), 4)}
        if best is None or result["quality"] > best["quality"]:
            best = result
    return best


def supported(metrics):
    return (metrics is not None and metrics["continuity"] >= 0.40
            and metrics["active_fraction"] >= 0.95 and metrics["longest_gap_seconds"] <= 0.060
            and metrics["silent_gap_seconds"] <= 0.060
            and metrics["rms_ratio"] >= 0.25 and metrics["audibility"] >= 0.18)


def component_boundary(evidence, start, pitch, limit):
    """Follow the attacked component until its release or its next articulation.

    A constant backing tone under a drum hit has no component onset, so it cannot
    start a hold. The short window prevents the full mix or a long FFT window
    from filling a rest between repeated notes.
    """
    times, energy = evidence["times"], evidence["edge_energy"]
    values = energy[:, pitch]
    head = (times >= start + 0.035) & (times <= start + 0.14)
    before = (times >= start - 0.12) & (times <= start - 0.035)
    if not head.any() or not before.any():
        return None
    level = float(np.median(values[head]))
    prior = float(np.median(values[before]))
    if level < 1e-6 or prior > level * 0.72:
        return None
    # Demand a locally audible part, not just an overtone of a quiet backing bed.
    prominence = level / max(float(np.median(energy[head].max(axis=1))), 1e-9)
    if prominence < 0.25:
        return None
    rms = evidence["rms"]
    rms_floor = max(np.percentile(rms, 75) * 0.07, np.median(rms[head]) * 0.12)
    first = int(np.searchsorted(times, start + 0.18))
    stop = min(len(times) - 4, int(np.searchsorted(times, limit)))
    gap_start = None
    for i in range(first, stop):
        if values[i] < level * 0.32 or rms[i] < rms_floor:
            gap_start = i if gap_start is None else gap_start
            if times[i] - times[gap_start] >= 0.045:
                return float(times[gap_start]), "component_release", level, prior, prominence
        else:
            gap_start = None
        # A dip followed by a renewed attack ends the old note even when a
        # different instrument keeps the overall mix loud throughout the dip.
        pre = float(np.median(values[i - 6:i - 2]))
        post = float(np.median(values[i:i + 4]))
        peak = float(np.percentile(values[max(first - 1, i - 18):i], 90))
        if (post > max(pre * 1.8, level * 0.45) and pre < peak * 0.65
                and times[i] > start + 0.25):
            return float(times[i - 2]), "component_reattack", level, prior, prominence
    # Do not invent a musical release at a fixed beat count or at the time cap.
    return None


def hold_candidates(notes, events, evidence, profile, phase):
    beat = 60 / profile["bpm"]
    if not notes:
        return []
    minimum = minimum_hold_seconds(profile["bpm"])
    last_time = notes[-1]["time"]
    candidates = []
    for event in events:
        start = event["time"]
        if start < 1.5 or start > last_time - minimum or event["subdivision"] == "sixteenth":
            continue
        intro = start < phase + profile["percussion_intro_beats"] * beat
        if not intro and event["role_hints"] == ["percussive_attack"]:
            continue
        head = (evidence["times"] >= start + 0.035) & (evidence["times"] <= start + 0.14)
        if not head.any():
            continue
        strength = np.median(evidence["edge_energy"][head], axis=0)
        for pitch in np.argsort(strength)[-16:]:
            role = "bass" if PITCHES[pitch] < 55 else "melody"
            boundary = component_boundary(evidence, start, pitch, min(last_time, start + MAX_HOLD_SECONDS))
            if boundary is None:
                continue
            end, basis, level, prior, prominence = boundary
            if end - start < minimum:
                continue
            metrics = sustain_metrics(evidence, start, end, role, pitch)
            if not supported(metrics):
                continue
            region = (evidence["times"] >= start + 0.05) & (evidence["times"] <= end - 0.04)
            active_fraction = float(np.mean(evidence["edge_energy"][region, pitch] >= level * 0.32))
            if active_fraction < 0.95:
                continue
            metrics.update({"onset_gain": round(level / max(prior, 1e-9), 4),
                            "edge_active_fraction": round(active_fraction, 4),
                            "onset_prominence": round(prominence, 4)})
            candidates.append({"start": start, "end": round(end, 6),
                               "beats": round((end - start) / beat, 4),
                               "phrase": int(event["beat_position"] // 16), "role": role,
                               "evidence": metrics, "end_basis": basis,
                               "beat_position": event["beat_position"],
                               "rank": round(metrics["quality"] + min(2, end - start) * 0.12
                                             + min(1, prominence) * 0.2, 4)})
    return candidates


def _valid_spacing(notes):
    last_lane = [-10.0] * 5
    times = []
    for note in notes:
        time, lane = note["time"], note["lane"]
        if time - last_lane[lane] < 0.2999:
            return False
        if not times or time != times[-1]:
            if times and time - times[-1] < 0.0879:
                return False
            times.append(time)
        last_lane[lane] = time
    return True


def arrange_holds(notes, events, evidence, profile, phase):
    """Place audio-bounded holds with breathing space for the other hand.

    Sustained components stay in one lane. A changing mix's spectral centre is
    not melody motion and must never invent a sideways slide. Strong separated
    quarter accents remain playable while small interior attacks are replaced.
    """
    beat = 60 / profile["bpm"]
    candidates = hold_candidates(notes, events, evidence, profile, phase)
    event_by_time = {event["time"]: event for event in events}
    notes = [{"lane": note["lane"], "time": note["time"]} for note in notes]
    chosen = []
    for candidate in sorted(candidates, key=lambda value: (-value["rank"], value["start"], -value["beats"])):
        start, end = candidate["start"], candidate["end"]
        if any(start < item["end"] + beat * 2 and end > item["start"] - beat * 2 for item in chosen):
            continue
        heads = [note for note in notes if note["time"] == start and not note.get("chainId")]
        if not heads:
            continue
        accepted = None
        for head in sorted(heads, key=lambda note: abs(note["lane"] - 2)):
            lane = head["lane"]
            points = [{"lane": lane, "time": start, "chainId": -1},
                      {"lane": lane, "time": round(end, 6), "chainId": -1}]
            outside = [note for note in notes if not start <= note["time"] <= end]
            kept = []
            last_accent = -10.0
            for note in notes:
                time = note["time"]
                if not start <= time <= end:
                    continue
                event = event_by_time.get(time)
                if event is None:
                    continue
                is_accent = event["subdivision"] == "quarter" and event["band_strengths"]["percussive_attack"] >= 1.0
                # Leave the held bass gesture clear of overlapping accents.
                if candidate["role"] == "bass":
                    is_accent = False
                if (is_accent and abs(note["lane"] - lane) >= 1.65
                        and time - last_accent >= beat * 0.95):
                    kept.append(dict(note))
                    last_accent = time
            proposed = sorted(outside + points + kept, key=lambda note: (note["time"], note["lane"]))
            if _valid_spacing(proposed):
                accepted = proposed, points, kept
                break
        if accepted is None:
            continue
        notes, points, kept = accepted
        # Use a provisional unique ID while later phrases are selected by quality.
        for point in points:
            point["chainId"] = len(chosen) + 1
        original_count = sum(start <= event["time"] <= end for event in events)
        chosen.append({**candidate, "end": round(end, 6), "points": points,
                       "shape": "straight",
                       "duration_seconds": round(end - start, 6),
                       "retained_accents": len(kept), "replaced_attack_events": original_count})
    # IDs are chronological, independent of the quality-order selection pass.
    chosen.sort(key=lambda item: item["start"])
    for chain_id, item in enumerate(chosen, 1):
        item["chain_id"] = chain_id
        for point in item["points"]:
            point["chainId"] = chain_id
        item.pop("rank", None)
    return notes, chosen
