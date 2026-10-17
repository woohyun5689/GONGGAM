"""Convert selected saved instrument taps to centre phrases; artifact authoring only."""
from collections import Counter
from pathlib import Path
import hashlib
import json
import re

from render_chart_phrase_preview import read_notes, render, PROJECT, WORKSPACE

BASE=WORKSPACE/'.verification/special-phrases-20261016/before'
PLAN=PROJECT/'Tools/chart-arrangements/added-special-phrases.json'
OUTPUT=WORKSPACE/'output/added-special-phrases'


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def prepare_song(song,spec):
    relative=Path('Assets/RhythmGame/Songs')/song/'Song.asset'
    baseline=read_notes(BASE/relative)
    notes=[dict(n) for n in baseline]
    old=json.loads((BASE/f'Tools/chart-analysis/{song}.json').read_text(encoding='utf-8'))
    detail=json.loads((BASE/f'Tools/score-analysis/{song}.json').read_text(encoding='utf-8'))
    sources=list(detail.get('added_placements',[]))
    # MARINO's unchanged original guitar taps retain their source mappings in
    # the earlier baseline report, while its gap additions are mapped above.
    if song=='MarinoImSorryMom':
        original=json.loads(Path(detail['baseline_report']).read_text(encoding='utf-8'))
        sources+=original['playable_source_mappings']
    chain=max(n['chainId'] for n in notes)+1
    converted=[];paths=[]
    for phrase in spec['phrases']:
        points=[];references=[]
        for beat,offset in phrase['controls']:
            t=round(((phrase['measure']-1)*4+beat)*60/spec['bpm']+spec['phase'],6)
            candidates=[n for n in notes if abs(n['time']-t)<.00001]
            if len(candidates)!=1 or candidates[0]['chainId'] or candidates[0]['gesture']:
                raise ValueError(f'Cannot convert non-single plain tap: {song} {phrase["measure"]}:{beat}')
            n=candidates[0]
            evidence=[p for p in sources if abs(p['time']-t)<.00001 and
                      (p.get('part')==phrase['part'] or (phrase['part']=='piano_staff_1' and p.get('staff')==1))]
            if not evidence:
                raise ValueError(f'Missing instrument mapping: {song} {t}')
            converted.append(dict(original=dict(n),measure=phrase['measure'],beat=beat,source_ids=evidence[0]['source_ids']))
            references.extend(evidence[0]['source_ids'])
            n.update(lane=2,chainId=chain,special=1,offset=offset,gesture=0)
            points.append(dict(n))
        start,end=points[0]['time'],points[-1]['time']
        others=[n for n in notes if n['chainId']!=chain]
        # These selected phrases contain only converted attacks. No side input
        # is hidden, discarded or moved to accommodate the centre gesture.
        if any(start<=n['time']<=end for n in others):
            raise ValueError(f'Unconverted input inside centre phrase: {song} {start}')
        previous=max((n['time'] for n in others if n['time']<start),default=0)
        following=min((n['time'] for n in others if n['time']>end),default=old['duration_seconds'])
        if min(start-previous,following-end)<.1801:
            raise ValueError(f'Insufficient centre transition space: {song} {start}')
        paths.append(dict(chainId=chain,measure=phrase['measure'],part=phrase['part'],
            intent=phrase['intent'],source_ids=references,points=points,
            entry_gap_seconds=round(start-previous,6),exit_gap_seconds=round(following-end,6),
            minimum_point_gap_seconds=round(min(b['time']-a['time'] for a,b in zip(points,points[1:])),6),
            maximum_offset_speed=round(max(abs(b['offset']-a['offset'])/(b['time']-a['time']) for a,b in zip(points,points[1:])),6)))
        chain+=1
    notes.sort(key=lambda n:(n['time'],n['lane']))
    end_attacks=json.loads((PROJECT/'Tools/chart-arrangements/centre-end-attacks.json').read_text(encoding='utf-8'))[song]
    for mark in end_attacks:
        for n in notes:
            if n['special'] and n['chainId']==mark['chainId'] and abs(n['time']-mark['time'])<.000001:
                n['endHasAttack']=1
    report=dict(song=song,song_id=spec['song_id'],chart_version=spec['chart_version'],draft=True,
        bpm=spec['bpm'],duration_seconds=old['duration_seconds'],audio_sha256=old['audio_sha256'],
        basis=json.loads(PLAN.read_text(encoding='utf-8'))['basis'],
        previous_asset=str(BASE/relative),previous_asset_sha256=digest(BASE/relative),
        previous_report=str(BASE/f'Tools/score-analysis/{song}.json'),
        note_count=len(notes),converted_node_count=len(converted),unchanged_node_count=len(baseline)-len(converted),
        preserved_timestamp_count=sum((Counter(n['time'] for n in baseline)&Counter(n['time'] for n in notes)).values()),
        hold_path_count=old['hold_path_count'],flick_note_count=old['flick_note_count'],chord_event_count=old['chord_event_count'],
        special_path_count=old['special_path_count']+len(paths),added_special_path_count=len(paths),
        arrangement_plan=str(PLAN.relative_to(PROJECT)),arrangement_sha256=digest(PLAN),
        authoring_tool='Tools/author_added_special_phrases.py',added_special_paths=paths,
        limitations=['Central motion expresses an instrument phrase, not continuous acoustic sustain.',
            'Source evidence and timing limitations from the previous report still apply.',
            'No build, tests, Unity, whole-song manual audition or device play.'],
        execution_scope='Saved chart/source inspection and artifact authoring only.')
    return relative,notes,report,dict(report,converted_nodes=converted)


def main():
    plan=json.loads(PLAN.read_text(encoding='utf-8'))
    prepared={song:prepare_song(song,plan[song]) for song in ('MarinoImSorryMom','TakPppp')}
    OUTPUT.mkdir(parents=True,exist_ok=True)
    for song,(relative,notes,report,detail) in prepared.items():
        asset=PROJECT/relative
        header=asset.read_text(encoding='utf-8').split('  notes:')[0]
        text=re.sub(r'^  songId: .*',f"  songId: {report['song_id']}",header,flags=re.M)+'  notes:\n'
        for n in notes:
            text+=f"  - lane: {n['lane']}\n    time: {n['time']:.6f}\n    chainId: {n['chainId']}\n    special: {n['special']}\n"
            if n.get('endHasAttack'):text+='    endHasAttack: 1\n'
            text+=f"    offset: {n['offset']:.6f}\n    gesture: {n['gesture']}\n"
        asset.write_text(text,encoding='utf-8',newline='\n')
        for folder,data in [('chart-analysis',report),('score-analysis',detail)]:
            (PROJECT/f'Tools/{folder}/{song}.json').write_text(json.dumps(data,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
        (OUTPUT/f'{song}_chart.json').write_text(json.dumps(dict(song_id=report['song_id'],bpm=report['bpm'],notes=notes),indent=2)+'\n',encoding='utf-8')
        bars=[p['measure'] for p in plan[song]['phrases']]
        excerpts=[(bars[0],'추가 특수 구절'),(bars[1],'추가 특수 구절')]
        render(song,('I’m Sorry Mom' if song=='MarinoImSorryMom' else 'PPPP')+' — 특수 패턴 두 구절 추가',
               report['bpm'],plan[song]['phase'],excerpts,before_dir=BASE,output_dir=OUTPUT,
               comparison_label='왼쪽: 변경 전   오른쪽: 같은 박자의 중앙 드래그',canvas_width=1100)
        print(json.dumps({k:report[k] for k in ('song','note_count','converted_node_count','preserved_timestamp_count','special_path_count','added_special_paths')}))


if __name__=='__main__':
    main()
