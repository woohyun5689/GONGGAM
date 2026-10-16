"""Author MARINO from publicly read score rhythms and the registered WAV.

The external input contains manually read measure/beat/duration observations,
not lyrics or a redistributed score. This command performs audio analysis and
chart authoring only; it does not run Unity, a build, or a test suite.
"""
from __future__ import annotations

import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import re
import shutil

import numpy as np

from generate_charts import analyze_audio
from hold_phrasing import read_tonal_evidence

PROJECT = Path(__file__).resolve().parents[1]
WORKSPACE = PROJECT.parent
SOURCE = WORKSPACE / ".score-references/2026-10-15/Marino-public-rhythm.json"
WORK = WORKSPACE / ".verification/score-rechart-20261015"
ASSET = PROJECT / "Assets/RhythmGame/Songs/MarinoImSorryMom/Song.asset"
WAV = ASSET.with_name("Music.wav")
SONG_ID = "marino-im-sorry-mom-normal-v12-score-instruments"
INSTRUMENTS = PROJECT / "Tools/chart-arrangements/MarinoImSorryMom-instruments.json"
ALLOWED_PARTS = {"rhythm_guitar", "bass", "drums", "synth_1"}
BEAT = 0.5


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def features():
    cache = WORK / "audio-features/MarinoImSorryMom.npz"
    audio_hash = sha(WAV)
    if cache.exists():
        data = np.load(cache)
        if str(data["sha"]) == audio_hash:
            return dict(data), audio_hash
    duration, times, strengths, bands, _ = analyze_audio(WAV)
    tone = read_tonal_evidence(WAV)
    data = dict(sha=audio_hash, duration=duration, attacks=times, strengths=strengths,
                bands=bands, times=tone["times"], energy=tone["energy"],
                edge_energy=tone["edge_energy"], rms=tone["rms"])
    cache.parent.mkdir(parents=True, exist_ok=True)
    np.savez_compressed(cache, **data)
    return data, audio_hash


def nearest(values, targets):
    indices = np.searchsorted(values, targets).clip(0, len(values) - 1)
    left = (indices - 1).clip(0)
    return np.where(abs(values[left] - targets) < abs(values[indices] - targets), left, indices)


def align(rows, audio):
    # Measure order and rests come from the full score. Only the sub-beat phase
    # is fitted here: a periodic guitar pattern cannot identify a whole-bar shift.
    nominal = np.array([((r["measure"] - 1) * 4 + r["beat"]) * BEAT
                        for r in rows if r["kind"] == "attack"])
    offsets = np.arange(-.12, .1201, .001)
    def quality(part, offset):
        target = part + offset
        idx = nearest(audio["attacks"], target)
        error = audio["attacks"][idx] - target
        weight = np.minimum(audio["strengths"][idx], 1.5)
        return float(np.mean(np.exp(-.5 * (error / .025) ** 2) * weight))
    scores = [quality(nominal, o) for o in offsets]
    offset = float(offsets[int(np.argmax(scores))])
    windows = []
    for start in range(0, 108, 16):
        group = nominal[(nominal >= start) & (nominal < start + 16)]
        if not len(group):
            continue
        local = max(offsets, key=lambda o: quality(group, o))
        windows.append(dict(start_seconds=start, score_attacks=len(group),
                            local_phase_seconds=round(float(local), 6),
                            global_phase_quality=round(quality(group, offset), 4)))
    opening = nominal[nominal < 4]
    opening_indices = nearest(audio["attacks"], opening + offset)
    alternatives = [dict(bar_shift=shift, offset_seconds=round(offset + shift * 4 * BEAT, 6),
                         attack_alignment=round(quality(nominal, offset + shift * 4 * BEAT), 4))
                    for shift in range(-2, 3)]
    return offset, dict(phase_seconds=round(offset, 6), bpm=120,
                        search_range_seconds=[-.12, .12], search_step_seconds=.001,
                        global_attack_alignment=round(max(scores), 4), windows=windows,
                        opening_two_measures_audio_attacks_seconds=[round(float(t), 6) for t in audio["attacks"][opening_indices]],
                        opening_max_attack_error_ms=round(float(np.max(abs(audio["attacks"][opening_indices] - opening - offset))) * 1000, 3),
                        alternative_whole_bar_offsets=alternatives,
                        whole_bar_alignment="Measure 1 is aligned with the opening audio attacks. "
                        "54 four-beat measures span 108 seconds against the 108.924807-second WAV. "
                        "Nearby whole-bar alternatives are compared, but mixed-audio attack periodicity "
                        "does not independently prove instrument/section identity. No count-in bars "
                        "were removed or repetitions invented.")


def score_events(rows, audio, phase):
    events, decisions = [], []
    for index, row in enumerate(rows):
        source_id = row.get("source_id", f"{row['part']}:m{row['measure']}:e{index}")
        base = dict(source_id=source_id, part=row["part"], measure=row["measure"], beat=row["beat"])
        if row["part"] not in ALLOWED_PARTS:
            decisions.append(dict(base, result="excluded_non_instrumental_source"))
            continue
        if row["kind"] != "attack":
            decisions.append(dict(base, result="notated_rest"))
            continue
        nominal = ((row["measure"] - 1) * 4 + row["beat"]) * BEAT + phase
        duration = row["duration_beats"] * BEAT
        j = int(nearest(audio["attacks"], np.array([nominal]))[0])
        error = float(audio["attacks"][j] - nominal)
        # Keep the instrument rhythm on the globally aligned beat grid. Nearby
        # mixed transients are evidence only, never vocal-driven timing targets.
        aligned = abs(error) <= .045
        time = nominal
        decisions.append(dict(base, result="pending_placement", score_time=round(nominal, 6),
                              aligned_time=round(time, 6), attack_supported=aligned,
                              attack_delta_ms=round(error * 1000, 3)))
        if min(nominal, time) < 1.5 or max(nominal, time) > float(audio["duration"]) - .65:
            decisions[-1]["result"] = "outside_playable_window"
            continue
        event = dict(base, time=round(time, 6), score_time=round(nominal, 6),
                     score_end=round(min(nominal + duration, float(audio["duration"]) - .5), 6), duration=duration,
                     attack_delta_ms=round(error * 1000, 3),
                     attack_supported=aligned, strength=float(audio["strengths"][j]),
                     muted=bool(row.get("muted", False)), role=row.get("role", row["part"]),
                     source_ids=[source_id])
        events.append(event)
    events.sort(key=lambda e: (e["time"], e["source_id"]))
    # Keep coincident instruments separate so every selected hit has an explicit
    # part. A drum attack must never silently inherit a guitar/vocal source.
    return events, decisions


def note(lane, time, chain=0, special=False, offset=0.0):
    return dict(lane=lane, time=round(float(time), 6), chainId=chain,
                special=int(special), offset=offset, gesture=0)


def author(events, audio):
    plan = json.loads((PROJECT / "Tools/chart-arrangements/MarinoImSorryMom.json").read_text(encoding="utf-8"))
    by_position = {(e["part"], e["measure"], round(e["beat"], 4)): e for e in events}
    def selected_part(bar, beat):
        return plan.get("part_overrides", {}).get(f"{bar}:{beat:g}", plan["parts"][str(bar)])
    notes, mappings, specials, omitted = [], [], [], []
    represented = set()
    spans = []
    actions = []
    for spec in plan["centre_phrases"]:
        controls = [by_position[(spec["part"], spec["measure"], float(beat))]
                    for beat, _ in spec["controls"]]
        start, end = controls[0]["time"], controls[-1]["time"]
        covered = controls
        spans.append((start - .2001, end + .2001))
        represented.update(e["source_id"] for e in covered)
        actions.append(dict(kind="centre", start=start, end=end, controls=controls,
                            spec=spec, covered=covered))
    for bar, hits in plan["bars"].items():
        for beat, lanes, *gesture in hits:
            position = (selected_part(int(bar), float(beat)), int(bar), float(beat))
            event = by_position.get(position)
            if event is None:
                raise ValueError(f"Authored selection {position} is not a playable score attack.")
            if any(a <= event["time"] <= b for a, b in spans):
                continue
            actions.append(dict(kind="hit", start=event["time"], end=event["time"], event=event,
                                preferred=lanes if isinstance(lanes, list) else [lanes],
                                gesture=gesture[0] if gesture else 0))
    actions.sort(key=lambda a: a["start"])
    hand_end, lane_end = [-10., -10.], [-10.] * 5
    chain = 1
    for action in actions:
        time = action["start"]
        if action["kind"] == "centre":
            path = [note(2, e["time"], chain, True, offset)
                    for e, (_, offset) in zip(action["controls"], action["spec"]["controls"])]
            notes.extend(path)
            specials.append(dict(chainId=chain, start_seconds=time, end_seconds=action["end"],
                                 measure=action["spec"]["measure"], part=action["spec"]["part"], points=path,
                                 source_ids=[sid for e in action["covered"] for sid in e["source_ids"]],
                                 basis=action["spec"]["intent"] + "; individually authored contour on score attacks"))
            # Both sides rest through this phrase; either thumb can use the centre.
            hand_end = [action["end"], action["end"]]
            chain += 1
            continue
        event = action["event"]
        chosen = []
        for preferred in action["preferred"]:
            other_on_hand = {0: 1, 1: 0, 3: 4, 4: 3}[preferred]
            order = [preferred, other_on_hand, 4 - preferred, 4 - other_on_hand]
            if len(action["preferred"]) == 2:
                order = order[:2]
            lane = next((l for l in order if time - lane_end[l] >= .3001
                         and time - hand_end[0 if l < 2 else 1] >= .1801
                         and all((l < 2) != (used < 2) for used in chosen)), None)
            if lane is not None:
                chosen.append(lane)
        if not chosen:
            omitted.append(dict(source_ids=event["source_ids"], time=time, reason="thumb recovery at phrase transition"))
            represented.add(event["source_id"])
            continue
        for lane in chosen:
            n = note(lane, time)
            n["gesture"] = action["gesture"] if len(chosen) == 1 else 0
            notes.append(n)
            lane_end[lane] = hand_end[0 if lane < 2 else 1] = time
        represented.add(event["source_id"])
        mappings.append(dict(source_ids=event["source_ids"], time=time, lane=chosen[0], lanes=chosen,
                             planned_lanes=action["preferred"], gesture=action["gesture"],
                             measure=event["measure"], beat=event["beat"], part=event["part"], role=event["role"],
                             attack_supported=event["attack_supported"], attack_delta_ms=event["attack_delta_ms"],
                             basis="explicit instrumental attack; section-specific hand-authored rhythm"))
    for event in events:
        if event["source_id"] not in represented:
            omitted.append(dict(source_ids=event["source_ids"], time=event["time"],
                                reason="accompaniment attack intentionally omitted for phrase space"))
    notes.sort(key=lambda n: (n["time"], n["lane"]))
    return notes, mappings, [], specials, omitted


def write_chart(notes):
    source = ASSET.read_text(encoding="utf-8")
    source = re.sub(r"^  songId: .*", f"  songId: {SONG_ID}", source, flags=re.M)
    source = source[:source.index("  notes:")] + "  notes:\n"
    for n in notes:
        source += (f"  - lane: {n['lane']}\n    time: {n['time']:.6f}\n"
                   f"    chainId: {n['chainId']}\n    special: {n['special']}\n"
                   f"    offset: {n['offset']:.6f}\n    gesture: {n['gesture']}\n")
    ASSET.write_text(source, encoding="utf-8", newline="\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=SOURCE)
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args()
    source = json.loads(args.source.read_text(encoding="utf-8"))
    supplement = json.loads(INSTRUMENTS.read_text(encoding="utf-8"))
    rows = [dict(r, source_id=r.get("source_id", f"{r['part']}:m{r['measure']}:e{i}"))
            for i, r in enumerate(source["events"])] + supplement["events"]
    if source.get("uncertain_measures"):
        raise ValueError("Resolve uncertain score measures before authoring the registered chart.")
    audio, audio_hash = features()
    phase, alignment = align([r for r in rows if r["part"] == "rhythm_guitar"], audio)
    alignment["timing_policy"] = "120 BPM grid plus guitar/WAV fitted global phase; no per-note snapping"
    events, decisions = score_events(rows, audio, phase)
    notes, mappings, holds, specials, omitted = author(events, audio)
    placements = {}
    for kind, groups in (("tap_or_flick", mappings), ("hold", holds),
                         ("centre_phrase", specials), ("arrangement_omission", omitted)):
        for group in groups:
            for source_id in group["source_ids"]:
                placements[source_id] = dict(result=kind, chainId=group.get("chainId"),
                                              lane=group.get("lane"), lanes=group.get("lanes"), reason=group.get("reason"))
    for row in decisions:
        if row["result"] == "pending_placement":
            row.update(placements[row["source_id"]])
    side_actions = [[(n["time"], n["time"]) for n in notes
                     if not n["chainId"] and (0 if n["lane"] < 2 else 1) == hand] +
                    [(h["points"][0]["time"], h["points"][-1]["time"]) for h in holds
                     if (0 if h["points"][0]["lane"] < 2 else 1) == hand]
                    for hand in (0, 1)]
    hand_gaps = [b[0] - a[1] for actions in side_actions
                for a, b in zip(sorted(actions), sorted(actions)[1:])]
    lane_gaps = [b["time"] - a["time"] for lane in (0, 1, 3, 4)
                for group in [[n for n in notes if n["lane"] == lane]] for a, b in zip(group, group[1:])]
    report = dict(song="MarinoImSorryMom", song_id=SONG_ID, chart_version=12,
                  draft=True, basis="Full-song public score rhythm observations compared with WAV attacks; "
                  "gameplay selection of parts, not a pitch or all-instrument transcription",
                  source_urls=[u for u in source["source_urls"] if "-vocal-" not in u] + supplement["source_urls"],
                  source_sha256=sha(args.source), instrumental_supplement_sha256=sha(INSTRUMENTS),
                  instrumental_supplement=str(INSTRUMENTS.relative_to(PROJECT)),
                  allowed_parts=sorted(ALLOWED_PARTS),
                  vocal_source_note_count=sum(m["part"] not in ALLOWED_PARTS for m in mappings),
                  selected_tap_events_by_part=dict(Counter(m["part"] for m in mappings)),
                  source_name=source["source"], accessed_date=source["accessed_date"],
                  transcription_method=source["transcription_method"] + " " + supplement["method"],
                  input_path=str(args.source.resolve()),
                  audio_sha256=audio_hash, duration_seconds=round(float(audio["duration"]), 6),
                  score_coverage=[c for c in source.get("coverage", []) if c["part"] in ALLOWED_PARTS]
                                 + supplement["coverage"], alignment=alignment,
                  arrangement_plan="Tools/chart-arrangements/MarinoImSorryMom.json",
                  arrangement_sha256=sha(PROJECT / "Tools/chart-arrangements/MarinoImSorryMom.json"),
                  supplementary_part_gaps=[53, 54],
                  source_record_count=len(rows), source_dispositions=dict(Counter(d["result"] for d in decisions)),
                  score_attack_count=sum(r["kind"] == "attack" and r["part"] in ALLOWED_PARTS for r in rows),
                  score_rest_count=sum(r["kind"] == "rest" for r in rows),
                  attack_supported_count=sum(e["attack_supported"] for e in events),
                  playable_source_events_without_nearby_attack=sum(not e["attack_supported"] for e in events),
                  represented_source_events_without_nearby_attack=sum(
                      d.get("attack_supported") is False and d["result"] in ("tap_or_flick", "centre_phrase")
                      for d in decisions),
                  note_count=len(notes), hold_path_count=len(holds), special_path_count=len(specials),
                  lane_counts=[sum(n["lane"] == lane for n in notes) for lane in range(5)],
                  flick_note_count=sum(bool(n["gesture"]) for n in notes),
                  first_note_seconds=notes[0]["time"], last_note_seconds=notes[-1]["time"],
                  playable_source_mappings=mappings, hold_paths=holds, special_paths=specials,
                  source_decisions=decisions, omitted_for_arrangement=omitted,
                  chord_event_count=sum(len(m["lanes"]) == 2 for m in mappings),
                  two_thumb_arrangement=dict(required_hand_gap_seconds=.1801, required_same_lane_gap_seconds=.3001,
                                             minimum_side_hand_gap_seconds=round(min(hand_gaps), 6),
                                             minimum_same_lane_gap_seconds=round(min(lane_gaps), 6),
                                             centre_entry_exit_margin_seconds=.2001),
                  notes_sha256=hashlib.sha256(json.dumps(notes, separators=(",", ":")).encode()).hexdigest(),
                  verification="Source/code static review only; no build, tests, Unity or device run.",
                  limitations=["Mixed-audio attacks do not isolate a particular instrument.",
                               "Short instrumental articulation is represented by taps; no ordinary sustain is claimed.",
                               "Centre movement is authored from source phrase boundaries, not notated pitch.",
                               "Public community guitar/drum rhythms plus selected bass/synth sections, not official stems.",
                               "No whole-song manual listening or device latency/playability test was run."])
    if args.write:
        for path in (ASSET, PROJECT / "Tools/chart-analysis/MarinoImSorryMom.json"):
            target = WORK / "before-v12" / path.relative_to(PROJECT)
            target.parent.mkdir(parents=True, exist_ok=True)
            if not target.exists():
                shutil.copy2(path, target)
        write_chart(notes)
        output = PROJECT / "Tools/score-analysis/MarinoImSorryMom.json"
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        summary = {k: v for k, v in report.items() if k not in
                   ("source_decisions", "playable_source_mappings", "omitted_for_arrangement")}
        summary["score_report"] = "Tools/score-analysis/MarinoImSorryMom.json"
        (PROJECT / "Tools/chart-analysis/MarinoImSorryMom.json").write_text(
            json.dumps(summary, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(json.dumps({k: report[k] for k in ("song", "song_id", "note_count", "hold_path_count",
                      "special_path_count", "flick_note_count", "first_note_seconds", "last_note_seconds",
                      "attack_supported_count", "playable_source_events_without_nearby_attack", "alignment")}))


if __name__ == "__main__":
    main()
