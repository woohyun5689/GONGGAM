"""Add side-lane flicks without changing any note time, hold or centre trace."""


def add_side_gestures(notes, bpm):
    result = [dict(n) for n in notes]
    chains = {}
    for n in result:
        if n.get('chainId'):
            chains.setdefault(n['chainId'], []).append(n)
    intervals = [(p[0]['time'], p[-1]['time']) for p in chains.values()]
    next_flick = 5.0
    for n in result:
        if n['lane'] == 2 or n.get('chainId') or n['time'] < next_flick:
            continue
        if any(a - .3 <= n['time'] <= b + .3 for a, b in intervals):
            continue
        if any(other is not n and abs(other['time'] - n['time']) < .18 for other in result):
            continue
        n['gesture'] = 3 if n['lane'] in (0, 3) else 2
        next_flick = n['time'] + 8 * 60 / bpm
    return result


def validate_side_gestures(notes):
    flicks = 0
    for n in notes:
        gesture = n.get('gesture', 0)
        assert gesture in (0, 2, 3)
        if not gesture:
            continue
        assert n['lane'] in (0, 1, 3, 4) and not n.get('special')
        assert not n.get('chainId')
        flicks += 1
    return dict(flick_note_count=flicks)
