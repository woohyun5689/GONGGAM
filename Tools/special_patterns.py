"""Arrange four ordinary lanes around one continuous centre trace lane.

Gold paths are deliberate gameplay gestures on the detected beat grid, not
claims about a sustained instrument. Side audio-bounded holds stay intact.
"""
from collections import Counter
import math
import struct
from gesture_patterns import add_side_gestures, validate_side_gestures

def unity_time(value):
    return struct.unpack("f", struct.pack("f", value))[0]


def arrange_special(notes, bpm, duration):
    beat = 60 / bpm
    center = [n for n in notes if n['lane'] == 2]
    sides = [dict(n) for n in notes if n['lane'] != 2]
    chains = {}
    for n in sides:
        if n.get('chainId'):
            chains.setdefault(n['chainId'], []).append(n)
    holds = [(p[0]['time'], p[-1]['time']) for p in chains.values()]
    next_id = max(chains, default=0) + 1
    paths, special = [], []
    next_start = 1.5
    for seed in center:
        start = seed['time']
        end = start + 3 * beat
        if start < next_start or end > duration - 0.65:
            continue
        if any(start - 0.3 <= b and end + 0.3 >= a for a, b in holds):
            continue
        # Every path begins centrally. Alternate sweep/return and zigzag gestures.
        sign = 1 if len(paths) % 2 == 0 else -1
        shape = [(0, 0), (1, .30 * sign), (2, -.30 * sign), (3, 0)]
        if len(paths) % 3 == 1:
            shape = [(0, 0), (.8, -.30 * sign), (1.4, -.30 * sign), (2.4, .30 * sign), (3, 0)]
        points = [dict(lane=2, time=round(start + at * beat, 6), chainId=next_id,
                       special=True, offset=offset) for at, offset in shape]
        special.extend(points)
        paths.append(dict(chainId=next_id, start_seconds=points[0]['time'],
                          end_seconds=points[-1]['time'], offsets=[p['offset'] for p in points]))
        next_id += 1
        next_start = end + 4 * beat

    def in_path(time):
        return any(p['start_seconds'] - .15 <= time <= p['end_seconds'] + .15 for p in paths)

    # One other hand is available while tracing. Keep at most one side attack.
    kept = []
    for n in sides:
        if in_path(n['time']) and any(abs(n['time'] - k['time']) < .088 for k in kept):
            continue
        kept.append(n)
    # Re-home unused centre attacks, with existing side notes taking priority.
    for n in center:
        time = n['time']
        if in_path(time) or n.get('chainId'):
            continue
        if any(a - .3 <= time <= b + .3 for a, b in holds):
            continue
        if sum(abs(k['time'] - time) < .088 for k in kept) >= 2:
            continue
        order = [1, 3, 0, 4] if len(kept) % 2 == 0 else [3, 1, 4, 0]
        for lane in order:
            if all(k['lane'] != lane or abs(k['time'] - time) >= .3 for k in kept):
                kept.append(dict(lane=lane, time=time, chainId=0))
                break
    return add_side_gestures(sorted(kept + special, key=lambda n: (unity_time(n['time']), n['lane'])), bpm), paths


def validate_arrangement(notes, duration):
    assert notes == sorted(notes, key=lambda n: (unity_time(n['time']), n['lane']))
    chains = {}
    by_time = Counter()
    last = [-10.] * 5
    for n in notes:
        lane, time = n['lane'], n['time']
        assert 0 <= lane < 5 and math.isfinite(time) and 1.5 <= time <= duration - .5
        assert lane != 2 or n.get('special'), 'Centre lane is reserved for special paths'
        assert time - last[lane] >= (.18 if n.get('special') else .2999)
        last[lane] = time
        by_time[time] += 1
        if n.get('chainId'):
            chains.setdefault(n['chainId'], []).append(n)
    specials = []
    for points in chains.values():
        assert len(points) >= 2
        if points[0].get('special'):
            specials.append(points)
            assert points[0]['offset'] == 0
            for a, b in zip(points, points[1:]):
                assert b.get('special') and b['lane'] == 2 and abs(b['offset']) <= .34
                assert abs(b['offset'] - a['offset']) / (b['time'] - a['time']) <= 1.6
    for points in specials:
        start, end = points[0]['time'], points[-1]['time']
        for other in chains.values():
            if other is points:
                continue
            assert other[-1]['time'] < start - .15 or other[0]['time'] > end + .15
        side_times = [n['time'] for n in notes if n['lane'] != 2 and start - .15 <= n['time'] <= end + .15]
        assert all(b - a >= .0879 for a, b in zip(side_times, side_times[1:]))
    assert max(by_time.values()) <= 2
    assert len(specials) >= 3 and notes[-1]['time'] > duration * .9
    return dict(**validate_side_gestures(notes), note_count=len(notes), special_path_count=len(specials), hold_path_count=len(chains),
                lane_counts=[sum(n['lane'] == lane for n in notes) for lane in range(5)],
                first_note_seconds=notes[0]['time'], last_note_seconds=notes[-1]['time'])
