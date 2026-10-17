"""Apply the reviewed local timing edit list to saved assets, never run the game.

Requires only Python's standard library. Without --write this describes the
proposed asset edits. Original WAV analysis/plots are preserved separately.
Source-ID and hash guards prevent applying this revision over a newer chart.
"""
from pathlib import Path
import argparse
import hashlib
import json
import re
import shutil

PROJECT = Path(__file__).resolve().parents[1]
ROOT = PROJECT.parent
PLAN = PROJECT / 'Tools/chart-arrangements/audio-sync-20261016.json'
BACKUP = ROOT / '.verification/sync-review-20261016/before'
OUTPUT = ROOT / 'output/audio-sync-review-20261016'


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read_notes(text):
    return [{k: float(v) if k in ('time', 'offset') else int(v)
             for k, v in re.findall(r'(lane|time|chainId|special|offset|gesture|endHasAttack): ([-\d.]+)', 'lane: ' + block)}
            for block in text.split('  - lane: ')[1:]]


def backup(path):
    destination = BACKUP / path.relative_to(ROOT)
    destination.parent.mkdir(parents=True, exist_ok=True)
    if not destination.exists():
        shutil.copy2(path, destination)
    return destination


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--write', action='store_true')
    args = parser.parse_args()
    plan = json.loads(PLAN.read_text(encoding='utf-8'))
    prepared = []
    for spec in plan['songs']:
        asset = PROJECT / 'Assets/RhythmGame/Songs' / spec['song'] / 'Song.asset'
        text = asset.read_text(encoding='utf-8')
        current_id = re.search(r'^  songId: (.+)$', text, re.M)[1]
        if current_id != spec['before_id']:
            raise ValueError(f"{spec['song']}: expected {spec['before_id']}, got {current_id}; do not overwrite another revision")
        if sha(asset.with_name('Music.wav')) != spec['audio_sha256']:
            raise ValueError('Original audio differs from the reviewed PCM')
        before = read_notes(text)
        notes = [dict(n) for n in before]
        for edit in spec['edits']:
            matches = [n for n in notes if n['lane'] == edit['lane'] and abs(n['time'] - edit['before']) < .000001]
            if len(matches) != 1 or matches[0]['chainId'] != 0 or matches[0]['gesture'] != 0:
                raise ValueError(f'Expected one standalone tap: {edit}')
            if edit['after'] is None:
                notes.remove(matches[0])
            else:
                matches[0]['time'] = edit['after']
        notes.sort(key=lambda n: (n['time'], n['lane']))
        end_attacks = json.loads((PROJECT / 'Tools/chart-arrangements/centre-end-attacks.json').read_text(encoding='utf-8'))
        for mark in end_attacks[spec['song']]:
            for n in notes:
                if n['special'] and n['chainId'] == mark['chainId'] and abs(n['time'] - mark['time']) < .000001:
                    n['endHasAttack'] = 1
        header = re.sub(r'^  songId: .*$', '  songId: ' + spec['after_id'], text.split('  notes:')[0], flags=re.M)
        rendered = header + '  notes:\n' + ''.join(
            f"  - lane: {n['lane']}\n    time: {n['time']:.6f}\n    chainId: {n['chainId']}\n"
            f"    special: {n['special']}\n" + ("    endHasAttack: 1\n" if n.get('endHasAttack') else '') +
            f"    offset: {n['offset']:.6f}\n    gesture: {n['gesture']}\n" for n in notes)
        detail = dict(song=spec['song'], song_id=spec['after_id'], chart_version=spec['chart_version'],
                      draft=True, audio_sha256=spec['audio_sha256'], before_asset_sha256=sha(asset),
                      before_song_id=current_id, before_node_count=len(before), note_count=len(notes),
                      retimed_node_count=sum(e['after'] is not None for e in spec['edits']),
                      removed_node_count=sum(e['after'] is None for e in spec['edits']),
                      method=plan['method'], limitations=plan['limitations'], edits=spec['edits'], retained=spec['retained'],
                      evidence_directory=plan['evidence_directory'], authoring_tool='Tools/apply_audio_sync_revision.py',
                      arrangement_plan=str(PLAN.relative_to(PROJECT)), arrangement_sha256=sha(PLAN),
                      after_asset_sha256=hashlib.sha256(rendered.encode('utf-8')).hexdigest(),
                      notes_sha256=hashlib.sha256(json.dumps(notes,sort_keys=True).encode()).hexdigest(),
                      release_audio_policy='Hold and centre note-off tails stay silent. Explicit centre endHasAttack nodes and independent taps still sound.')
        prepared.append((asset, rendered, notes, detail))

    if args.write:
        OUTPUT.mkdir(parents=True, exist_ok=True)
        for asset, rendered, notes, detail in prepared:
            detail['previous_asset'] = str(backup(asset))
            paths = [PROJECT / f'Tools/{folder}/{detail["song"]}.json' for folder in ('chart-analysis', 'score-analysis')]
            previous = json.loads(paths[0].read_text(encoding='utf-8'))
            # Inherit unchanged chart statistics; historical conversion counts are
            # left in the backup instead of being relabelled as this revision.
            for key in ('bpm','duration_seconds','hold_path_count','special_path_count','flick_note_count','chord_event_count'):
                detail[key] = previous[key]
            for path in paths:
                prior = backup(path)
                if 'score-analysis' in str(path):
                    detail['previous_report'] = str(prior)
            asset.write_text(rendered, encoding='utf-8', newline='\n')
            for path in paths:
                path.write_text(json.dumps(detail,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
            (OUTPUT/(detail['song']+'.json')).write_text(json.dumps(dict(detail,notes=notes),indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
            if detail['song'] == 'TakPppp':
                export = ROOT / 'output/pppp-piano-chart/PPPP_piano_chart.json'
                if export.exists():
                    backup(export)
                    export.write_text(json.dumps(dict(detail,notes=notes),indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
        references = PROJECT / 'Tools/chart_references.json'
        backup(references)
        data = json.loads(references.read_text(encoding='utf-8'))
        data['current_revision'] = 16
        data['scope'] = 'Local PCM timing revision: MARINO v15 and PPPP v16. Preserve unaffected rhythm, paths and layout; omit two quiet PPPP articulations and merge two close lead-ins during onset correction.'
        data['audio_sync_revision_2026_10_16'] = [detail for _,_,_,detail in prepared]
        references.write_text(json.dumps(data,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
        (OUTPUT/'report.json').write_text(json.dumps([detail for _,_,_,detail in prepared],indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
    print(json.dumps([{k:d[k] for k in ('song','song_id','before_node_count','note_count','retimed_node_count','removed_node_count')} for _,_,_,d in prepared],indent=2))


if __name__ == '__main__':
    main()
