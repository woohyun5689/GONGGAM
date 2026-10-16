"""Author instrument additions to the user's chosen 274-node MARINO baseline.

Reads score observations/audio and writes chart artifacts. No gameplay runner,
build, Unity or test invocation.
"""
from collections import Counter, defaultdict
from pathlib import Path
import json
import re

from render_chart_phrase_preview import read_notes, render
from score_rechart_marino import PROJECT, WORKSPACE, SOURCE, INSTRUMENTS, ASSET, features, align, score_events, note, sha

BASE=WORKSPACE/'.verification/marino-gap-fill-20261016/before'
PLAN=PROJECT/'Tools/chart-arrangements/MarinoImSorryMom-gap-fill.json'
SONG_ID='marino-im-sorry-mom-normal-v13-instrument-gaps'


def main():
    baseline_path=BASE/ASSET.relative_to(PROJECT)
    baseline=read_notes(baseline_path)
    old=json.loads((BASE/'Tools/chart-analysis/MarinoImSorryMom.json').read_text(encoding='utf-8'))
    plan=json.loads(PLAN.read_text(encoding='utf-8'))
    source=json.loads(SOURCE.read_text(encoding='utf-8'))
    supplement=json.loads(INSTRUMENTS.read_text(encoding='utf-8'))
    rows=[dict(r,source_id=r.get('source_id',f"{r['part']}:m{r['measure']}:e{i}"))
          for i,r in enumerate(source['events'])]+supplement['events']
    audio,audio_hash=features()
    phase,alignment=align([r for r in rows if r['part']=='rhythm_guitar'],audio)
    events,_=score_events(rows,audio,phase)
    lookup={(e['measure'],e['beat'],e['part']):e for e in events}
    intervals=[];chains=defaultdict(list)
    for n in baseline:
        if n['chainId']:chains[n['chainId']].append(n)
        else:intervals.append((n['time'],n['time']))
    intervals += [(min(n['time'] for n in p),max(n['time'] for n in p)) for p in chains.values()]
    margin=plan['transition_margin_seconds'];previous=1.5-margin;gaps=[]
    for start,end in sorted(intervals)+[(float(audio['duration'])-.65+margin,0)]:
        if start-previous>=plan['minimum_empty_gap_seconds']:
            gaps.append(dict(id=len(gaps)+1,start=previous,end=start,
                selection_start=previous+margin,selection_end=start-margin,added_inputs=0))
        previous=max(previous,end)
    added=[];placements=[];omissions=[]
    for measure,beat,part,lane in plan['hits']:
        event=lookup[(measure,beat,part)]
        t=event['time']
        gap=next((g for g in gaps if g['selection_start']<=t<=g['selection_end']),None)
        if gap is None:
            omissions.append(dict(source_ids=event['source_ids'],reason='outside_baseline_gap'));continue
        # Placement constraints apply to both existing neighbours and additions.
        # A conflicting addition is omitted; no original note is moved or removed.
        existing=baseline+added
        if any(n['lane']==lane and abs(n['time']-t)<.3001 for n in existing) or any(
            n['lane']!=2 and (n['lane']<2)==(lane<2) and abs(n['time']-t)<.1801 for n in existing):
            omissions.append(dict(source_ids=event['source_ids'],reason='original_input_recovery'));continue
        added.append(note(lane,t))
        placements.append(dict(event,gap_id=gap['id'],lanes=[lane],kind='tap',
                               basis=plan['intent'].get(str(measure),plan['intent'].get('37-38'))))
        gap['added_inputs']+=1
    for gap in gaps:
        gap['available_instrument_attacks']=sum(gap['selection_start']<=e['time']<=gap['selection_end'] for e in events)
        gap['unfilled_reason']=('No measured instrumental onset in the available score observations; preserve the gap.'
                               if not gap['available_instrument_attacks'] else None)
    notes=sorted(baseline+added,key=lambda n:(n['time'],n['lane']))
    header=ASSET.read_text(encoding='utf-8').split('  notes:')[0]
    text=re.sub(r'^  songId: .*',f'  songId: {SONG_ID}',header,flags=re.M)+'  notes:\n'
    for n in notes:
        text+=f"  - lane: {n['lane']}\n    time: {n['time']:.6f}\n    chainId: {n['chainId']}\n    special: {n['special']}\n    offset: {n['offset']:.6f}\n    gesture: {n['gesture']}\n"
    ASSET.write_text(text,encoding='utf-8',newline='\n')
    report=dict(song='MarinoImSorryMom',song_id=SONG_ID,chart_version=13,draft=True,bpm=120,
        basis=plan['basis'],baseline_asset=str(baseline_path),baseline_asset_sha256=sha(baseline_path),
        baseline_report=str(BASE/'Tools/score-analysis/MarinoImSorryMom.json'),
        baseline_node_count=len(baseline),baseline_nodes_preserved=len(baseline),
        note_count=len(notes),added_node_count=len(added),added_input_count=len(added),
        added_inputs_by_part=dict(Counter(p['part'] for p in placements)),
        hold_path_count=old['hold_path_count'],special_path_count=old['special_path_count'],
        flick_note_count=old['flick_note_count'],chord_event_count=old['chord_event_count'],
        arrangement_plan=str(PLAN.relative_to(PROJECT)),arrangement_sha256=sha(PLAN),
        authoring_tool='Tools/score_fill_marino_gaps.py',source_urls=old['source_urls'],
        source_path=str(SOURCE),source_sha256=sha(SOURCE),instrumental_supplement=str(INSTRUMENTS),
        instrumental_supplement_sha256=sha(INSTRUMENTS),audio_sha256=audio_hash,
        duration_seconds=float(audio['duration']),addition_alignment=alignment,
        timing_policy='Keep every original node time; additions follow the 120 BPM guitar/audio fitted grid, without per-note snapping.',
        additions_without_nearby_mixed_attack=sum(not p['attack_supported'] for p in placements),
        gaps=gaps,limitations=['Community score rhythm observations, not official master scores or isolated stems.',
            'Mixed-audio transients corroborate timing but do not prove instrument identity.',
            'No whole-song manual audition or device play.'],
        execution_scope='Score/audio analysis, chart authoring and static file inspection; no builds, tests or Unity.')
    (PROJECT/'Tools/chart-analysis/MarinoImSorryMom.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
    detail=dict(report,added_placements=placements,addition_omissions=omissions)
    (PROJECT/'Tools/score-analysis/MarinoImSorryMom.json').write_text(json.dumps(detail,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
    output=WORKSPACE/'output/marino-gap-fill'
    output.mkdir(parents=True,exist_ok=True)
    (output/'MarinoImSorryMom_chart.json').write_text(json.dumps(dict(song_id=SONG_ID,bpm=120,
        baseline_asset_sha256=sha(baseline_path),notes=notes),indent=2)+'\n',encoding='utf-8')
    render('MarinoImSorryMom',"I'm Sorry Mom — 기존 274개 유지 + 악기 입력 추가",120,phase,
           [(6,'하이햇 응답'),(31,'기타 응답'),(37,'베이스·킥·하이햇'),(40,'킥·하이햇')],
           before_dir=BASE,output_dir=output,comparison_label='왼쪽: 기존 274개   오른쪽: 빈 구간 보완')
    print(json.dumps({k:report[k] for k in ('baseline_nodes_preserved','note_count','added_input_count','added_inputs_by_part','additions_without_nearby_mixed_attack','gaps')}))


if __name__=='__main__':
    main()
