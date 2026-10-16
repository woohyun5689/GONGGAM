"""Author side notes for one thumb per half, preserving musical timestamps.

Run with --write-existing to rearrange the registered assets without reanalyzing
audio. The generator uses the same arrangement and validation functions.
"""
from collections import defaultdict
import struct

HAND_GAP = .180
LANE_GAP = .300
EPSILON = .0001  # Serialized Unity float times, including long songs.


def unity_time(value):
    return struct.unpack('f', struct.pack('f', value))[0]


def hand(lane):
    if lane not in (0, 1, 3, 4):
        raise ValueError('Ordinary notes must use one of the four side lanes.')
    return 0 if lane < 2 else 1


def side_actions(notes):
    chains = defaultdict(list)
    actions = []
    for note in notes:
        if note.get('special'):
            continue
        hand(note['lane'])
        if note.get('chainId'):
            chains[note['chainId']].append(note)
        else:
            actions.append([note])
    for points in chains.values():
        points.sort(key=lambda n: unity_time(n['time']))
        if len(points) < 2 or len({hand(n['lane']) for n in points}) != 1:
            raise ValueError('A side hold must remain complete and within one thumb half.')
        actions.append(points)
    return sorted(actions, key=lambda p: (unity_time(p[0]['time']), p[0]['lane']))


def compatible(a, b):
    if hand(a[0]['lane']) != hand(b[0]['lane']):
        return True
    gap = max(unity_time(a[0]['time']) - unity_time(b[-1]['time']),
              unity_time(b[0]['time']) - unity_time(a[-1]['time']))
    if gap < HAND_GAP - EPSILON:
        return False
    return all(x['lane'] != y['lane'] or abs(unity_time(x['time']) - unity_time(y['time'])) >= LANE_GAP - EPSILON
               for x in a for y in b)


def thumb_conflicts(notes):
    actions = side_actions(notes)
    return [(a, b) for i, a in enumerate(actions) for b in actions[i + 1:] if not compatible(a, b)]


def centre_windows(notes):
    chains = defaultdict(list)
    for n in notes:
        if n.get('special'):
            chains[n['chainId']].append(unity_time(n['time']))
    return [(min(times), max(times)) for times in chains.values()]


def visible_action(points, windows):
    # Same head-to-tail exclusion as SpecialPatternExclusivity in the player.
    return not any(unity_time(points[-1]['time']) >= start and unity_time(points[0]['time']) <= end
                   for start, end in windows)


def near_centre(points, window):
    start, end = window
    return max(start - unity_time(points[-1]['time']), unity_time(points[0]['time']) - end) < HAND_GAP - EPSILON


def validate_two_thumbs(notes):
    conflicts = thumb_conflicts(notes)
    if conflicts:
        a, b = conflicts[0]
        raise ValueError(f'One thumb is required twice: {a} / {b}')
    windows = centre_windows(notes)
    visible = [p for p in side_actions(notes) if visible_action(p, windows)]
    for window in windows:
        occupied = {hand(p[0]['lane']) for p in visible if near_centre(p, window)}
        if len(occupied) == 2:
            raise ValueError(f'Neither thumb can enter and leave the centre path at {window}.')
    ends = [None, None]
    gaps = []
    for points in side_actions(notes):
        thumb = hand(points[0]['lane'])
        if ends[thumb] is not None:
            gaps.append(unity_time(points[0]['time']) - ends[thumb])
        ends[thumb] = unity_time(points[-1]['time'])
    return dict(same_hand_conflicts=0, minimum_hand_gap_seconds=round(min(gaps), 6) if gaps else None,
                required_hand_gap_seconds=HAND_GAP, required_same_lane_gap_seconds=LANE_GAP)


def arrange_two_thumbs(notes):
    # Reserve whole holds and isolated flicks first. Fill remaining space with taps.
    # A blocked tap moves to the free thumb at the same musical time, or is omitted
    # when neither thumb has enough time. Never split or shorten a hold.
    actions = side_actions(notes)
    windows = centre_windows(notes)
    visible = [p for p in actions if visible_action(p, windows)]
    # Use one consistent thumb throughout each centre path, including time to
    # reach it and return to its own side. Choose the least disruptive hand.
    centre_hands = [min((0, 1), key=lambda h: sum(hand(p[0]['lane']) == h and near_centre(p, w) for p in visible))
                    for w in windows]
    actions.sort(key=lambda p: (0 if p[0].get('chainId') else 1 if p[0].get('gesture') else 2,
                                unity_time(p[0]['time']), p[0]['lane']))
    kept = []
    changes = []
    dropped = []
    for points in actions:
        accepted = None
        for transform in (lambda lane: lane, lambda lane: 4 - lane,
                          lambda lane: 1 - lane if lane < 2 else 7 - lane,
                          lambda lane: 3 + lane if lane < 2 else lane - 3):
            candidate = [dict(n, lane=transform(n['lane'])) for n in points]
            if visible_action(candidate, windows) and any(hand(candidate[0]['lane']) == h and near_centre(candidate, w)
                                                          for w, h in zip(windows, centre_hands)):
                continue
            if all(compatible(candidate, prior) for prior in kept):
                accepted = candidate
                break
        if accepted is None:
            dropped.extend(dict(n) for n in points)
            continue
        kept.append(accepted)
        for old, new in zip(points, accepted):
            if old['lane'] != new['lane']:
                changes.append(dict(time=old['time'], from_lane=old['lane'], to_lane=new['lane'],
                                    chainId=old.get('chainId', 0), gesture=old.get('gesture', 0)))
    result = [dict(n) for n in notes if n.get('special')] + [n for points in kept for n in points]
    result.sort(key=lambda n: (unity_time(n['time']), n['lane']))
    report = dict(**validate_two_thumbs(result), moved_note_count=len(changes), removed_note_count=len(dropped),
                  lane_changes=changes, removed_notes=dropped)
    return result, report


def read_asset_notes(path):
    import re
    result = []
    for block in path.read_text(encoding='utf-8').split('  - lane: ')[1:]:
        fields = re.findall(r'(lane|time|chainId|special|offset|gesture): ([-\d.]+)', 'lane: ' + block)
        result.append({k: float(v) if k in ('time', 'offset') else int(v) for k, v in fields})
    if not result:
        raise ValueError(f'No serialized notes in {path}')
    return result


def main():
    import argparse
    import hashlib
    import json
    from generate_charts import PROFILES, SONGS, PROJECT, write_asset
    from special_patterns import validate_arrangement
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--write-existing', action='store_true')
    from pathlib import Path
    parser.add_argument('--source-dir', type=Path, default=SONGS, help='Optional original Song.asset folders to rearrange.')
    args = parser.parse_args()
    if args.write_existing:
        protected = [folder for folder in PROFILES
                     if '-score-' in (SONGS / folder / 'Song.asset').read_text(encoding='utf-8')]
        if protected:
            parser.error('Score-authored charts are registered: ' + ', '.join(protected) +
                         '. Use their Tools/score_rechart_*.py authoring commands; '
                         'the legacy rearranger cannot replace source mappings or chart IDs.')
    for folder, profile in PROFILES.items():
        asset = SONGS / folder / 'Song.asset'
        original = read_asset_notes(args.source_dir / folder / 'Song.asset')
        arranged, report = arrange_two_thumbs(original)
        report['previous_same_hand_conflicts'] = len(thumb_conflicts(original))
        report_path = PROJECT / 'Tools/chart-analysis' / (folder + '.json')
        summary = json.loads(report_path.read_text(encoding='utf-8'))
        summary.update(validate_arrangement(arranged, summary['duration_seconds']))
        summary.update(chart_version=9, song_id=profile['song_id'], two_thumb_arrangement=report,
                       notes_sha256=hashlib.sha256(json.dumps(arranged, separators=(',', ':')).encode()).hexdigest())
        by_chain = defaultdict(list)
        for n in arranged:
            if n.get('chainId') and not n.get('special'):
                by_chain[n['chainId']].append(n)
        summary['hold_paths'] = [dict(p, points=by_chain[p['points'][0]['chainId']])
                                 for p in summary['hold_paths'] if p['points'][0]['chainId'] in by_chain]
        print(json.dumps(dict(song=folder, before=len(original), after=len(arranged), **report), indent=2))
        if args.write_existing:
            write_asset(asset, profile, arranged)
            report_path.write_text(json.dumps(summary, indent=2) + '\n', encoding='utf-8')


if __name__ == '__main__':
    main()
