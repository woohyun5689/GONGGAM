"""Author PPPP from the externally stored Narzum UST score and the registered WAV.

UST files are read as inert CP932 data. No voicebank, lyric, executable, external
path, or pitch-bend directive is executed or copied into the game. Source note
identifiers and timing decisions provide provenance without redistributing the
score. This is an authoring command, not a build or test runner.
"""
from __future__ import annotations

import argparse
from collections import Counter, defaultdict
import hashlib
import json
from pathlib import Path
import re
import shutil

import numpy as np

from generate_charts import analyze_audio
from hold_phrasing import read_tonal_evidence, PITCHES

PROJECT = Path(__file__).resolve().parents[1]
WORKSPACE = PROJECT.parent
SOURCE_DEFAULT = WORKSPACE / ".score-references/2026-10-15/PPPP-Narzum"
WORK_DIR = WORKSPACE / ".verification/score-rechart-20261015"
ASSET = PROJECT / "Assets/RhythmGame/Songs/TakPppp/Song.asset"
WAV = ASSET.with_name("Music.wav")
BPM = 152.0
BEAT = 60 / BPM
TICK_SECONDS = BEAT / 480
MAIN_FILES = ("Miku_Main1.ust", "Teto_Main1.ust", "Miku_Main2.ust", "Teto_Main2.ust")
OTHER_FILES = ("Harm.ust", "Teto_Adlib.ust")
SONG_ID = "tak-pppp-normal-v11-score-phrases"
PLAN_PATH = PROJECT / "Tools/chart-arrangements/TakPppp.json"


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read_ust(path):
    text = path.read_text(encoding="cp932")
    sections = re.findall(r"\[#([^\]]+)\]\s*([^[]*)", text)
    settings = dict(line.split("=", 1) for name, body in sections if name == "SETTING"
                    for line in body.splitlines() if "=" in line)
    tempo = float(settings["Tempo"])
    tick = 0
    seconds = 0.0
    result = []
    tempo_changes = []
    for name, body in sections:
        if not name.isdigit():
            continue
        fields = dict(line.split("=", 1) for line in body.splitlines() if "=" in line)
        length = int(fields["Length"])
        if fields.get("Tempo"):
            tempo = float(fields["Tempo"])
            tempo_changes.append(dict(at_tick=tick, bpm=tempo))
        duration = length / 480 * 60 / tempo
        result.append(dict(source_id=f"{path.stem}:{name}", start_tick=tick, end_tick=tick + length,
                           start=seconds, end=seconds + duration, pitch=int(fields["NoteNum"]),
                           rest=fields.get("Lyric", "").strip().upper() == "R",
                           file=path.name, length_ticks=length))
        tick += length
        seconds += duration
    voiced = [n for n in result if not n["rest"]]
    info = dict(file=path.name, sha256=digest(path), encoding="CP932", ticks_per_quarter=480,
                initial_bpm=float(settings["Tempo"]), tempo_changes=tempo_changes,
                records=len(result), voiced_records=len(voiced), rest_records=len(result) - len(voiced),
                total_ticks=tick, bars_at_four_quarters=round(tick / 1920, 6),
                total_seconds=round(seconds, 6), first_voiced_seconds=round(voiced[0]["start"], 6),
                last_voiced_seconds=round(voiced[-1]["end"], 6),
                shorter_than_sixteenth=sum(n["length_ticks"] < 120 for n in voiced))
    return result, info


def audio_features():
    cache = WORK_DIR / "audio-features/TakPppp.npz"
    sha = digest(WAV)
    if cache.exists():
        data = np.load(cache)
        if str(data["sha"]) == sha:
            return dict(data), sha
    duration, attacks, strengths, bands, _ = analyze_audio(WAV)
    tonal = read_tonal_evidence(WAV)
    features = dict(duration=duration, attacks=attacks, strengths=strengths,
                    bands=bands, **tonal, sha=sha)
    cache.parent.mkdir(parents=True, exist_ok=True)
    np.savez_compressed(cache, **features)
    return features, sha


def pitch_profile(features):
    # Compare a target to neighbouring semitones, suppressing broad transient energy.
    energy = np.sqrt(np.maximum(features["edge_energy"], 0))
    contrast = energy / np.maximum(np.percentile(energy, 80, axis=1, keepdims=True), 1e-6)
    return np.minimum(contrast, 4.0)


def unique_score_notes(tracks):
    unique = {}
    for name in MAIN_FILES:
        for n in tracks[name]:
            if n["rest"]:
                continue
            key = (round(n["start"], 5), round(n["end"], 5), n["pitch"])
            if key in unique:
                unique[key]["source_ids"].append(n["source_id"])
            else:
                unique[key] = dict(n, source_ids=[n["source_id"]])
    return sorted(unique.values(), key=lambda n: (n["start"], n["pitch"]))


def fit_alignment(score, features):
    profile = pitch_profile(features)
    frame_times = features["times"]
    # Use the inner voiced portion, not UTAU consonant preutterance. Different
    # voice tracks sharing a note are already deduplicated before this fit.
    sample_notes = [n for n in score if n["end"] - n["start"] >= .08]
    sample_times = np.array([n["start"] + min(.13, (n["end"] - n["start"]) * .55) for n in sample_notes])
    weights = np.array([min(.4, n["end"] - n["start"]) for n in sample_notes])
    pitches = np.array([n["pitch"] for n in sample_notes])
    results = []
    offsets = np.arange(-2.0, 2.0001, .005)
    hop = float(np.median(np.diff(frame_times)))
    for transpose in (-12, 0, 12):
        indices = pitches + transpose - int(PITCHES[0])
        valid = (indices >= 0) & (indices < profile.shape[1])
        sample = sample_times[valid]
        idx = indices[valid]
        w = weights[valid]
        if len(idx) < len(pitches) * .8:
            continue
        values = []
        for offset in offsets:
            frame = np.clip(np.rint((sample + offset) / hop).astype(int), 0, len(frame_times) - 1)
            exact = profile[frame, idx]
            neighbours = .5 * (profile[frame, np.maximum(0, idx - 1)]
                                + profile[frame, np.minimum(profile.shape[1] - 1, idx + 1)])
            values.append(float(np.average(exact - .35 * neighbours, weights=w)))
        best = int(np.argmax(values))
        results.append(dict(transpose=transpose, offset=round(float(offsets[best]), 6),
                            pitch_contrast=round(values[best], 6),
                            broad_candidates=[dict(offset=round(float(offsets[i]), 4), score=round(values[i], 5))
                                              for i in sorted(range(len(values)), key=lambda j: -values[j])[:8]]))
    selected = max(results, key=lambda x: x["pitch_contrast"])
    local = []
    transpose = selected["transpose"]
    for start in np.arange(0, float(features["duration"]), 15):
        members = [n for n in sample_notes if start <= n["start"] < start + 15]
        if len(members) < 4:
            continue
        local_offsets = np.arange(selected["offset"] - .15, selected["offset"] + .1501, .005)
        values = []
        for offset in local_offsets:
            value, wsum = 0., 0.
            for n in members:
                p = n["pitch"] + transpose - int(PITCHES[0])
                if not 1 <= p < profile.shape[1] - 1:
                    continue
                t = n["start"] + min(.13, (n["end"] - n["start"]) * .55) + offset
                frame = max(0, min(len(frame_times) - 1, round(t / hop)))
                w = min(.4, n["end"] - n["start"])
                value += w * (profile[frame, p] - .175 * (profile[frame, p - 1] + profile[frame, p + 1]))
                wsum += w
            values.append(value / max(wsum, 1e-9))
        best = int(np.argmax(values))
        local.append(dict(score_window_start=float(start), score_window_end=float(start + 15),
                          note_count=len(members), best_offset_seconds=round(float(local_offsets[best]), 6),
                          pitch_contrast=round(values[best], 6)))
    nearest_attack_delta = []
    for note in sample_notes:
        target = note["start"] + selected["offset"]
        nearest = float(features["attacks"][np.argmin(np.abs(features["attacks"] - target))])
        nearest_attack_delta.append(nearest - target)
    close = np.array([d for d in nearest_attack_delta if abs(d) <= .08])
    onset_comparison = dict(source_notes_compared=len(sample_notes), attacks_within_80_ms=len(close),
                            fraction_within_80_ms=round(len(close) / len(sample_notes), 4),
                            median_nearby_attack_residual_ms=round(float(np.median(close) * 1000), 3),
                            absolute_nearby_attack_residual_p90_ms=round(float(np.percentile(np.abs(close), 90) * 1000), 3),
                            interpretation="Mixed-track attacks are corroborating evidence, not isolated vocal onsets; pitch alignment is retained instead of snapping syllables to drums")
    return dict(method="Full-song source-pitch versus local WAV harmonic contrast; 5 ms offset search and 15 s section comparisons",
                selected_offset_seconds=selected["offset"], pitch_transpose_for_comparison=selected["transpose"],
                candidates=results, section_comparisons=local, onset_comparison=onset_comparison,
                applies_tempo_scale=False, bpm=BPM, timing_basis="UST note positions plus measured audio alignment"), profile


def note_audio_evidence(note, features, profile, alignment):
    start = note["start"] + alignment["selected_offset_seconds"]
    end = note["end"] + alignment["selected_offset_seconds"]
    pitch = note["pitch"] + alignment["pitch_transpose_for_comparison"] - int(PITCHES[0])
    region = (features["times"] >= start + min(.035, (end - start) * .2)) & (features["times"] <= end - .015)
    values = profile[region, pitch] if 0 <= pitch < profile.shape[1] else np.array([])
    nearest = int(np.argmin(np.abs(features["attacks"] - start)))
    delta = float(features["attacks"][nearest] - start)
    return dict(pitch_contrast_median=round(float(np.median(values)), 4) if len(values) else 0.,
                pitch_supported_fraction=round(float(np.mean(values >= 1.0)), 4) if len(values) else 0.,
                nearest_audio_attack_seconds=round(float(features["attacks"][nearest]), 6),
                attack_delta_ms=round(delta * 1000, 3),
                attack_within_60_ms=abs(delta) <= .06)


def make_events(score, features, profile, alignment):
    # UST singer tracks can double the same syllable with slightly different
    # lengths. They are references to one playable attack, never automatic chords.
    groups = []
    for note in score:
        note = dict(note, audio=note_audio_evidence(note, features, profile, alignment))
        if groups and note["start"] - groups[-1][0]["start"] <= .055:
            groups[-1].append(note)
        else:
            groups.append([note])
    events = []
    offset = alignment["selected_offset_seconds"]
    for group in groups:
        representative = max(group, key=lambda n: (n["audio"]["pitch_contrast_median"]
                            + (.2 if "Main1" in n["file"] else 0), n["end"] - n["start"]))
        ids = sorted({sid for n in group for sid in n["source_ids"]})
        event = dict(representative, source_ids=ids, candidate_count=len(group),
                     start=representative["start"] + offset, end=representative["end"] + offset,
                     merge_reason="singer-layer onsets within 55 ms selected as one melody attack" if len(ids) > 1 else None)
        partners = [n for n in group if abs(n["start"] + offset - event["start"]) <= .012
                    and abs(n["pitch"] - event["pitch"]) >= 3
                    and n["audio"]["pitch_supported_fraction"] >= .65]
        event["chord_partner"] = max(partners, key=lambda n: n["audio"]["pitch_contrast_median"]) if partners else None
        # Very short same-pitch subdivisions without a new attack are phonetic
        # continuations; preserve their duration and source IDs on the prior note.
        if (events and event["pitch"] == events[-1]["pitch"]
                and event["start"] - events[-1]["end"] <= .025
                and event["end"] - event["start"] < .09
                and not event["audio"]["attack_within_60_ms"]):
            events[-1]["end"] = max(events[-1]["end"], event["end"])
            events[-1]["source_ids"].extend(event["source_ids"])
            events[-1]["merge_reason"] = "same-pitch short phonetic continuation without a separate local attack"
            continue
        events.append(event)
    for i, event in enumerate(events, 1):
        event["event_id"] = f"vocal-{i:04d}"
    return events


def choose_traces(events):
    traces = []
    plan = json.loads(PLAN_PATH.read_text(encoding="utf-8"))
    used_windows = set()
    for index, first in enumerate(events):
        window = next((i for i, spec in enumerate(plan["centre_windows"])
                       if spec["measures"][0] <= first["measure"] <= spec["measures"][1]), None)
        if window is None or window in used_windows or first["audio"]["pitch_contrast_median"] < 1.2:
            continue
        # A trace follows a contiguous, audible excerpt of the score melody.
        # Its duration and controls come from those notes, not a fixed beat grid.
        phrase = [first]
        for event in events[index + 1:]:
            if event["start"] - phrase[-1]["end"] > .075 or event["end"] - first["start"] > 2.5:
                break
            phrase.append(event)
            if len(phrase) >= 9:
                break
        if (len(phrase) < 4 or phrase[-1]["end"] - first["start"] < BEAT * 2
                or len({n["pitch"] for n in phrase}) < 2
                or np.mean([n["audio"]["pitch_supported_fraction"] for n in phrase]) < .65):
            continue
        end = phrase[-1]["end"]
        # Do not stop the gesture through a following source note. End it at
        # the last participating note-off, shortening the excerpt by whole notes.
        last_index = index + len(phrase)
        while last_index < len(events) and events[last_index]["start"] < end - .025 and len(phrase) > 4:
            phrase.pop()
            end = phrase[-1]["end"]
            last_index -= 1
        controls = [(first["start"], 0., first["event_id"])]
        for event in phrase[1:]:
            t = event["start"]
            if t - controls[-1][0] < .185 or end - t < .185:
                continue
            target = float(np.clip((event["pitch"] - first["pitch"]) * .045, -.30, .30))
            permitted = min(.30, (t - controls[-1][0]) * 1.35)
            target = float(np.clip(target, controls[-1][1] - permitted, controls[-1][1] + permitted))
            controls.append((t, target, event["event_id"]))
        if len(controls) < 3 or all(abs(p[1]) < .025 for p in controls):
            continue
        controls.append((end, controls[-1][1], phrase[-1]["event_id"]))
        traces.append(dict(start=first["start"], end=end, controls=controls,
                           source_event_ids=[n["event_id"] for n in phrase],
                           source_ids=sorted({sid for n in phrase for sid in n["source_ids"]}),
                           basis="continuous source melody excerpt; pitch contour reduced to bounded centre movement; final source note-off"))
        used_windows.add(window)
    return traces


def audio_hold_end(event, features, profile, alignment):
    minimum = max(.35, .9 * BEAT)
    if not minimum <= event["end"] - event["start"] <= 3.2:
        return None
    if event["audio"]["pitch_supported_fraction"] < .78 or event["audio"]["pitch_contrast_median"] < 1.2:
        return None
    pitch = event["pitch"] + alignment["pitch_transpose_for_comparison"] - int(PITCHES[0])
    times = features["times"]
    values = features["edge_energy"][:, pitch]
    inner = (times >= event["start"] + .05) & (times <= event["end"] - .06)
    if not inner.any():
        return None
    level = float(np.median(values[inner]))
    # Search only near the notated release. Never extend a phrase through a rest
    # to chase the mixed track's reverb or unrelated accompaniment.
    around = np.where((times >= event["end"] - .08) & (times <= event["end"] + .04))[0]
    release = None
    for frame in around:
        if frame + 3 < len(values) and np.all(values[frame:frame + 3] < level * .40):
            release = float(times[frame])
            break
    end = min(event["end"], release) if release is not None else event["end"]
    if end - event["start"] < minimum:
        return None
    return end, ("source note-off corroborated by local component release" if release is not None
                 else "source note-off; component remains supported but full-mix release is ambiguous")


def annotate_phrases(events, alignment):
    plan = json.loads(PLAN_PATH.read_text(encoding="utf-8"))
    phrases = []
    for event in events:
        score_time = event["start"] - alignment["selected_offset_seconds"]
        event["measure"] = int((score_time + .00001) / (4 * BEAT)) + 1
        section = next(s for s in plan["sections"] if s["measures"][0] <= event["measure"] <= s["measures"][1])
        event["section"] = section["name"]
        event["target_rank"] = sum(event["pitch"] >= cut for cut in section["pitch_cuts"])
        voice = event["file"].split("_")[0]
        split = not phrases
        if phrases:
            phrase = phrases[-1]
            previous = phrase[-1]
            elapsed = event["start"] - phrase[0]["start"]
            gap = event["start"] - previous["end"]
            split = (previous["section"] != event["section"] or gap >= BEAT * .5
                     or (len(phrase) >= 4 and voice != previous["file"].split("_")[0] and gap >= .035)
                     or (elapsed >= 8 * BEAT and previous["end"] - previous["start"] >= BEAT * .9)
                     or elapsed >= 16 * BEAT)
        if split:
            phrases.append([])
        phrases[-1].append(event)
    for index, phrase in enumerate(phrases, 1):
        for event in phrase:
            event["phrase_id"] = index
            event["phrase_head"] = event is phrase[0]
            event["phrase_tail"] = event is phrase[-1]
    return phrases


def author_chart(events, features, profile, alignment):
    annotate_phrases(events, alignment)
    traces = choose_traces(events)
    dispositions = {}
    actions = []
    for event in events:
        # Reserve recovery on both sides of a centre phrase as well as its
        # active span. These source events are explicitly represented by it.
        matching = [i for i, trace in enumerate(traces)
                    if trace["start"] - .2001 <= event["start"] <= trace["end"] + .2001]
        if matching:
            number = matching[0]
            dispositions[event["event_id"]] = dict(kind="centre_phrase", trace_index=number,
                                                   reason="source melody represented by centre contour and transition space")
            if event["event_id"] not in traces[number]["source_event_ids"]:
                traces[number]["source_event_ids"].append(event["event_id"])
                traces[number]["source_ids"].extend(event["source_ids"])
            continue
        hold = audio_hold_end(event, features, profile, alignment)
        if hold and any(event["start"] <= trace["end"] + .2001 and hold[0] >= trace["start"] - .2001 for trace in traces):
            hold = None
        actions.append(dict(start=event["start"], end=hold[0] if hold else event["start"],
                            kind="hold" if hold else "tap", event=event,
                            end_basis=hold[1] if hold else None))
    for i, trace in enumerate(traces):
        actions.append(dict(start=trace["start"], end=trace["end"], kind="centre_phrase", trace_index=i))
    actions.sort(key=lambda a: (a["start"], 0 if a["kind"] == "centre_phrase" else 1))
    hand_end = [-10., -10.]
    lane_end = [-10.] * 5
    previous_pitch = previous_rank = previous_phrase = None
    notes, holds, retained_traces, placements = [], [], [], []
    chain_id = 1
    last_attack = -10.
    for action in actions:
        start, end = action["start"], action["end"]
        free = [h for h in (0, 1) if start - hand_end[h] >= .1801]
        if action["kind"] == "centre_phrase":
            thumb = min(free, key=lambda h: hand_end[h])
            trace = traces[action["trace_index"]]
            points = [dict(lane=2, time=round(t, 6), chainId=chain_id, special=True,
                           offset=round(offset, 6), gesture=0) for t, offset, _ in trace["controls"]]
            notes.extend(points)
            retained_traces.append(dict(chainId=chain_id, start_seconds=round(start, 6), end_seconds=round(end, 6),
                                        offsets=[n["offset"] for n in points], source_event_ids=trace["source_event_ids"],
                                        source_ids=sorted(set(trace["source_ids"])), basis=trace["basis"]))
            placements.append(dict(kind="centre_phrase", start=start, end=end, thumb=thumb, chainId=chain_id))
            hand_end = [end, end]
            previous_pitch = previous_rank = previous_phrase = None
            last_attack = end
            chain_id += 1
            continue
        event = action["event"]
        if start - last_attack < .088:
            dispositions[event["event_id"]] = dict(kind="omitted", reason="source ornament closer than 88 ms to previous authored attack")
            continue
        candidates = []
        for rank, lane in enumerate((0, 1, 3, 4)):
            hand = 0 if lane < 2 else 1
            if hand not in free or start - lane_end[lane] < .3001:
                continue
            cost = abs(rank - event["target_rank"]) * 1.5
            if event["phrase_id"] == previous_phrase and previous_pitch is not None:
                movement = event["pitch"] - previous_pitch
                if movement > 0 and rank < previous_rank or movement < 0 and rank > previous_rank:
                    cost += 1.0
                if movement == 0 and rank == previous_rank:
                    cost -= .4
            # Musical register and direction come before balancing the hands.
            candidates.append((cost, lane_end[lane], lane, hand, rank))
        if not candidates:
            dispositions[event["event_id"]] = dict(kind="omitted", reason="neither thumb has 180 ms recovery plus 300 ms same-lane spacing")
            continue
        if sum(start - .999999 < p["start"] <= start for p in placements) >= 9:
            dispositions[event["event_id"]] = dict(kind="omitted", reason="NORMAL density capped at nine attacks per second")
            continue
        _, _, lane, thumb, rank = min(candidates)
        chord_lanes = []
        if (action["kind"] == "tap" and event["chord_partner"] is not None
                and event["audio"]["pitch_supported_fraction"] >= .65
                and (event["phrase_head"] or event["phrase_tail"]) and len(free) == 2):
            for h in (0, 1):
                options = [c for c in candidates if c[3] == h]
                if options:
                    chord_lanes.append(min(options)[2])
        if len(chord_lanes) == 2:
            for chord_lane in chord_lanes:
                n = dict(lane=chord_lane, time=round(start, 6), chainId=0, special=False, offset=0., gesture=0)
                notes.append(n)
                h = 0 if chord_lane < 2 else 1
                placements.append(dict(kind="chord", start=start, end=start, thumb=h, lane=chord_lane,
                                       event_id=event["event_id"], note=n))
                lane_end[chord_lane] = hand_end[h] = start
            dispositions[event["event_id"]] = dict(kind="chord", chart_time=round(start, 6), chart_lanes=chord_lanes,
                                                   reason="different simultaneous source pitches at phrase boundary; both thumbs free")
        else:
            n = dict(lane=lane, time=round(start, 6), chainId=chain_id if action["kind"] == "hold" else 0,
                     special=False, offset=0., gesture=0)
            notes.append(n)
            if action["kind"] == "hold":
                tail = dict(n, time=round(end, 6))
                notes.append(tail)
                holds.append(dict(chain_id=chain_id, start=round(start, 6), end=round(end, 6),
                                  duration_seconds=round(end - start, 6), points=[n, tail],
                                  source_event_id=event["event_id"], source_ids=event["source_ids"],
                                  end_basis=action["end_basis"], evidence=event["audio"]))
                chain_id += 1
            dispositions[event["event_id"]] = dict(kind=action["kind"], lane=lane, thumb=thumb,
                                                   chart_time=round(start, 6), chart_end=round(end, 6),
                                                   reason="source pitch register and phrase contour", end_basis=action["end_basis"])
            placements.append(dict(kind=action["kind"], start=start, end=end, thumb=thumb,
                                   lane=lane, event_id=event["event_id"], note=n))
            lane_end[lane] = end
            hand_end[thumb] = end
        previous_pitch, previous_rank, previous_phrase = event["pitch"], rank, event["phrase_id"]
        last_attack = start
    by_id = {e["event_id"]: e for e in events}
    for i, action in enumerate(placements):
        if action["kind"] != "tap" or not by_id[action["event_id"]]["phrase_tail"]:
            continue
        prior_end = placements[i - 1]["end"] if i else -10.
        next_head = placements[i + 1]["start"] if i + 1 < len(placements) else 1e6
        event = by_id[action["event_id"]]
        next_source = next((e["start"] for e in events if e["start"] > event["start"] + .001), float(features["duration"]))
        if (action["start"] - prior_end < .20 or next_head - action["start"] < .25
                or next_source - event["end"] < .15 or not event["audio"]["attack_within_60_ms"]):
            continue
        action["note"]["gesture"] = 3 if action["lane"] in (0, 3) else 2
        dispositions[action["event_id"]]["kind"] = "flick"
        dispositions[action["event_id"]]["reason"] = "phrase-final short attack followed by a scored gap"
    notes.sort(key=lambda n: (n["time"], n["lane"]))
    return notes, holds, retained_traces, dispositions, placements


def reports(tracks, sources, events, alignment, features, profile, sha, authored, source_dir):
    notes, holds, traces, dispositions, placements = authored
    event_by_source = {sid: e for e in events for sid in e["source_ids"]}
    source_audit = []
    offset = alignment["selected_offset_seconds"]
    for name in MAIN_FILES + OTHER_FILES:
        for note in tracks[name]:
            row = dict(source_id=note["source_id"], source_start_seconds=round(note["start"], 6),
                       source_end_seconds=round(note["end"], 6),
                       aligned_start_seconds=round(note["start"] + offset, 6),
                       aligned_end_seconds=round(note["end"] + offset, 6))
            if note["rest"]:
                row.update(disposition="rest_preserved", reason="this score voice has no sung note in this interval")
            elif name in OTHER_FILES:
                row.update(disposition="reference_only", reason="harmony/adlib is not duplicated as a primary-melody chord")
            else:
                event = event_by_source[note["source_id"]]
                row.update(event_id=event["event_id"], disposition=dispositions[event["event_id"]]["kind"])
            if not note["rest"]:
                row["audio_comparison"] = note_audio_evidence(note, features, profile, alignment)
            source_audit.append(row)
    event_audit = []
    for event in events:
        event_audit.append(dict(event_id=event["event_id"], source_ids=event["source_ids"],
                               aligned_start_seconds=round(event["start"], 6), aligned_end_seconds=round(event["end"], 6),
                               source_layer_merge=event["merge_reason"], audio_comparison=event["audio"],
                               section=event["section"], phrase_id=event["phrase_id"],
                               phrase_head=event["phrase_head"], phrase_tail=event["phrase_tail"],
                               authoring=dispositions[event["event_id"]]))
    by_hand = [[p for p in placements if p["thumb"] == h] for h in (0, 1)]
    hand_gaps = [b["start"] - a["end"] for actions in by_hand for a, b in zip(actions, actions[1:])]
    by_lane = [[n["time"] for n in notes if n["lane"] == lane] for lane in (0, 1, 3, 4)]
    lane_gaps = [b - a for times in by_lane for a, b in zip(times, times[1:])]
    notes_hash = hashlib.sha256(json.dumps(notes, separators=(",", ":")).encode()).hexdigest()
    credit = dict(original_song="PPPP — TAK", ust_transcription="Narzum",
                  source_page="https://narzumfolder.carrd.co/",
                  source_folder="https://drive.google.com/drive/folders/1CcAeBM-bP41awXzKmMIoYDixZNmyKWrE",
                  credit_basis="Distributor README requests credit to TAK for original and Narzum for UST",
                  readme_sha256=digest(source_dir / "README.txt") if (source_dir / "README.txt").exists() else None,
                  scope="Six full-song vocal UST tracks; not an original publisher instrumental score; tuning/voicebank not executed or redistributed")
    summary = dict(song="TakPppp", draft=True, chart_version=11, song_id=SONG_ID, bpm=BPM,
                   duration_seconds=round(float(features["duration"]), 6), audio_sha256=sha, notes_sha256=notes_hash,
                   note_count=len(notes), attack_count=len(placements),
                   lane_counts=[sum(n["lane"] == i for n in notes) for i in range(5)],
                   first_note_seconds=notes[0]["time"], last_note_seconds=notes[-1]["time"],
                   special_path_count=len(traces), hold_path_count=len(holds),
                   flick_note_count=sum(bool(n["gesture"]) for n in notes),
                   hold_paths=holds, special_paths=traces,
                   arrangement_plan="Tools/chart-arrangements/TakPppp.json", arrangement_sha256=digest(PLAN_PATH),
                   phrase_count=len(set(e["phrase_id"] for e in events)),
                   chord_event_count=sum(v["kind"] == "chord" for v in dispositions.values()),
                   source_credit=credit, score_report="Tools/score-analysis/TakPppp.json",
                   timing_basis="Full-song Narzum UST voice-note timings aligned against registered WAV; no invented percussion fill in vocal rests",
                   hold_basis="Source note durations with measured same-pitch continuity; ambiguous releases use the score note-off and are labeled",
                   special_basis="Source melody phrase contours; interval side events are explicitly represented by the trace instead of being hidden at runtime",
                   two_thumb_arrangement=dict(required_hand_gap_seconds=.18, required_same_lane_gap_seconds=.3,
                                              minimum_hand_gap_seconds=round(min(hand_gaps), 6),
                                              minimum_same_lane_gap_seconds=round(min(lane_gaps), 6),
                                              source_events_omitted=sum(v["kind"] == "omitted" for v in dispositions.values())),
                   execution_scope="Score parsing, audio analysis and chart authoring only; no builds, Unity execution, tests or test validators")
    detail = dict(**{k: v for k, v in summary.items() if k not in ("hold_paths", "special_paths")},
                  sources=sources, alignment=alignment, source_record_count=len(source_audit),
                  source_dispositions=dict(Counter(r["disposition"] for r in source_audit)),
                  event_dispositions=dict(Counter(v["kind"] for v in dispositions.values())),
                  whole_song_review=dict(first_source_voice_seconds=min(s["first_voiced_seconds"] for s in sources),
                                         last_source_voice_seconds=max(s["last_voiced_seconds"] for s in sources),
                                         audio_intro_without_vocal_notes=[0, notes[0]["time"]],
                                         audio_outro_after_vocals=[round(max(s["last_voiced_seconds"] for s in sources) + offset, 6),
                                                                   round(float(features["duration"]), 6)],
                                         all_six_tracks_parsed=True, all_source_note_and_rest_records_accounted=True),
                  limitations=["Community vocal transcription is not an authoritative complete instrumental score.",
                               "Mixed-audio pitch energy corroborates a score note but cannot isolate the original singer.",
                               f"A single {offset * 1000:+.0f} ms offset is retained; section variation is reported without inventing tempo changes.",
                               "No whole-song manual listening or device latency/playability test was run.",
                               "Auxiliary harmony/adlib records are accounted as references, not added as duplicated chord notes.",
                               "Input note rows contain source IDs and timing only; lyrics, original pitch sequence and voicebank/tuning data are excluded."],
                  source_record_audit=source_audit, event_audit=event_audit, trace_audit=traces)
    return summary, detail


def save_authored(notes, summary, detail):
    # Preserve pre-existing asset/analysis once, before any score-based overwrite.
    previous_report = PROJECT / "Tools/chart-analysis/TakPppp.json"
    for path in (ASSET, previous_report):
        backup = WORK_DIR / "before-v11" / path.relative_to(PROJECT)
        if not backup.exists():
            backup.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(path, backup)
    source = ASSET.read_text(encoding="utf-8")
    header, separator, _ = source.partition("  notes:\n")
    if not separator:
        raise RuntimeError("Expected SongChart notes field is missing; asset was not changed.")
    header = re.sub(r"^  songId: .*", f"  songId: {SONG_ID}", header, flags=re.M)
    header = re.sub(r"^  bpm: .*", f"  bpm: {BPM:g}", header, flags=re.M)
    data = header + separator + "".join(
        f"  - lane: {n['lane']}\n    time: {n['time']:.6f}\n    chainId: {n['chainId']}\n"
        f"    special: {int(n['special'])}\n    offset: {n['offset']:.6f}\n    gesture: {n['gesture']}\n" for n in notes)
    ASSET.write_text(data, encoding="utf-8", newline="\n")
    previous_report.write_text(json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    report = PROJECT / "Tools/score-analysis/TakPppp.json"
    report.parent.mkdir(parents=True, exist_ok=True)
    report.write_text(json.dumps(detail, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source-dir", type=Path, default=SOURCE_DEFAULT)
    parser.add_argument("--write", action="store_true", help="Author and save the chart and provenance reports")
    args = parser.parse_args()
    tracks, sources = {}, []
    for name in MAIN_FILES + OTHER_FILES:
        tracks[name], info = read_ust(args.source_dir / name)
        sources.append(info)
    score = unique_score_notes(tracks)
    features, sha = audio_features()
    alignment, profile = fit_alignment(score, features)
    events = make_events(score, features, profile, alignment)
    authored = author_chart(events, features, profile, alignment)
    summary, detail = reports(tracks, sources, events, alignment, features, profile, sha, authored, args.source_dir)
    print(json.dumps(dict(source_voice_notes=sum(s["voiced_records"] for s in sources), source_records=detail["source_record_count"],
                          unique_main_notes=len(score), merged_primary_events=len(events), alignment=alignment,
                          source_dispositions=detail["source_dispositions"], event_dispositions=detail["event_dispositions"],
                          **{k: summary[k] for k in ("note_count", "attack_count", "lane_counts", "first_note_seconds", "last_note_seconds",
                                                     "hold_path_count", "special_path_count", "flick_note_count", "two_thumb_arrangement")}), indent=2))
    if args.write:
        save_authored(authored[0], summary, detail)


if __name__ == "__main__":
    main()
