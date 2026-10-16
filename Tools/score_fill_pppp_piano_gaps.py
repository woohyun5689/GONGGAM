"""Keep the pre-piano PPPP chart intact and author piano inputs in its gaps.

Asset/artifact authoring only. Does not run Unity, builds, tests or gameplay.
"""
from collections import Counter, defaultdict
from pathlib import Path
import json
import re

from render_chart_phrase_preview import read_notes
from score_rechart_pppp_piano import (
    PROJECT, WORKSPACE, WORK, ASSET, SOURCE, PDF, BEAT, digest, read_score,
    audio_features, fit_alignment, prepare, audio_hold_end, make_note,
)

BASE = WORK/'before'
SONG_ID = 'tak-pppp-normal-v14-vocal-piano-gaps'
MINIMUM_GAP = .9
CLEARANCE = .2001


def occupied_intervals(notes):
    chains=defaultdict(list)
    intervals=[]
    for n in notes:
        if n['chainId']:chains[n['chainId']].append(n)
        else:intervals.append((n['time'],n['time']))
    for points in chains.values():
        intervals.append((min(n['time'] for n in points),max(n['time'] for n in points)))
    return sorted(intervals)


def author():
    relative=ASSET.relative_to(PROJECT)
    baseline_path=BASE/relative
    baseline=read_notes(baseline_path)
    rows,rests=read_score(SOURCE)
    audio,audio_hash=audio_features()
    alignment,profile=fit_alignment([r for r in rows if not r['grace']],audio)
    events=prepare(rows,audio,profile,alignment)
    gaps=[]
    previous=1.5-CLEARANCE
    for start,end in occupied_intervals(baseline)+[(float(audio['duration'])-.65+CLEARANCE,0)]:
        if start-previous>=MINIMUM_GAP:
            gaps.append(dict(start=previous,end=start,selection_start=previous+CLEARANCE,
                             selection_end=start-CLEARANCE))
        previous=max(previous,end)

    added=[]; placements=[]; omitted=[]
    chain=max(n['chainId'] for n in baseline)+1
    for index,gap in enumerate(gaps,1):
        candidates=[e for e in events if gap['selection_start']<=e['time']<=gap['selection_end']]
        hand_end=[gap['start']]*2
        lane_end=[max((n['time'] for n in baseline if n['lane']==lane and n['time']<=gap['start']),default=-10.)
                  for lane in range(5)]
        last_pitch=last_rank=None
        last_attack=gap['start']
        gap['id']=index
        gap['added_inputs']=0
        gap['source_measures']=sorted({e['measure'] for e in candidates})
        for event in candidates:
            t=event['time']
            upper=[r for r in event['notes'] if r['staff']==1]
            lower=[r for r in event['notes'] if r['staff']==2]
            # The written upper melody is primary; use a real bass onset only
            # where the upper staff has no onset. Never create a filler beat.
            source=max(upper,key=lambda r:r['pitch']) if upper else min(lower,key=lambda r:r['pitch'])
            pool=[]
            for e in candidates:
                if abs(e['measure']-event['measure'])<=1:
                    pitches=[r['pitch'] for r in e['notes'] if r['staff']==source['staff']]
                    if pitches:pool.append(max(pitches) if upper else min(pitches))
            pitches=sorted(set(pool))
            preferred=round(pitches.index(source['pitch'])/max(1,len(pitches)-1)*3)
            choices=[]
            for rank,lane in enumerate((0,1,3,4)):
                hand=0 if lane<2 else 1
                if t-hand_end[hand]<.1801 or t-lane_end[lane]<.3001 or t-last_attack<.088:
                    continue
                if any(n['lane']==lane and t<n['time']<t+.3001 for n in baseline):
                    continue
                cost=abs(rank-preferred)
                if last_pitch is not None and (source['pitch']-last_pitch)*(rank-last_rank)<0:
                    cost+=.6
                choices.append((cost,lane_end[lane],lane,rank))
            if not choices:
                omitted.append(dict(gap_id=index,source_ids=source['source_ids'],time=t,
                                    reason='two_thumb_spacing_within_added_phrase'))
                continue
            _,_,lane,rank=min(choices)
            hand=0 if lane<2 else 1
            end=t; hold=None
            if source['duration_beats']>=1.25:
                aligned=dict(source,start=t,end=source['end']+alignment['selected_offset_seconds'])
                hold=audio_hold_end(aligned,audio,profile,alignment)
                if hold and hold[0]>gap['selection_end']:hold=None
                if hold and any(n['lane']==lane and hold[0]<n['time']<hold[0]+.3001 for n in baseline):hold=None
            if hold:
                end=hold[0]
                points=[make_note(lane,t,chain),make_note(lane,end,chain)]
                kind='hold';chain+=1
            else:
                points=[make_note(lane,t)];kind='tap'
            added.extend(points)
            placements.append(dict(gap_id=index,kind=kind,time=t,end=end,
                measure=source['measure'],beat=source['beat']%4,staff=source['staff'],
                pitch=source['pitch'],lanes=[lane],points=points,source_ids=source['source_ids'],
                audio=source['audio'],basis=hold[1] if hold else 'Measured piano onset in a pre-existing chart gap'))
            gap['added_inputs']+=1
            hand_end[hand]=end;lane_end[lane]=end
            last_pitch=source['pitch'];last_rank=rank;last_attack=t
        gap['unfilled_reason']=None if gap['added_inputs'] else 'No measured piano onset fits inside the gap with transition clearance; sustained audio is not repeated as new taps.'

    notes=sorted(baseline+added,key=lambda n:(n['time'],n['lane']))
    # Header is taken from the current registered asset to retain metadata edits.
    header=ASSET.read_text(encoding='utf-8').split('  notes:')[0]
    header=re.sub(r'^  songId: .*',f'  songId: {SONG_ID}',header,flags=re.M)
    output=header+'  notes:\n'
    for n in notes:
        output+=f"  - lane: {n['lane']}\n    time: {n['time']:.6f}\n    chainId: {n['chainId']}\n    special: {n['special']}\n    offset: {n['offset']:.6f}\n    gesture: {n['gesture']}\n"
    ASSET.write_text(output,encoding='utf-8',newline='\n')

    chains=defaultdict(list)
    for n in notes:
        if n['chainId']:chains[n['chainId']].append(n)
    heads=[n for n in notes if not n['chainId']]+[min(p,key=lambda n:n['time']) for p in chains.values()]
    report=dict(song='TakPppp',song_id=SONG_ID,chart_version=14,draft=True,bpm=152,
        scope='Preserve every pre-piano v11 node and add instrument inputs only in unoccupied gaps of at least 0.9 seconds.',
        baseline_asset=str(baseline_path),baseline_asset_sha256=digest(baseline_path),
        baseline_report=str(BASE/'Tools/score-analysis/TakPppp.json'),
        baseline_node_count=len(baseline),baseline_nodes_preserved=len(baseline),
        source_pdf=str(PDF),source_pdf_sha256=digest(PDF),
        source_musicxml=str(SOURCE),source_musicxml_sha256=digest(SOURCE),
        source_credit='Existing vocal chart: TAK / Narzum UST; added piano: user-provided THIS IS PIANO corrected score',
        audio_sha256=audio_hash,duration_seconds=float(audio['duration']),
        addition_alignment=alignment,baseline_timing='Original node times unchanged',
        authoring_tool='Tools/score_fill_pppp_piano_gaps.py',
        note_count=len(notes),added_node_count=len(added),added_input_count=len(placements),
        hold_path_count=sum(not any(n['special'] for n in p) for p in chains.values()),
        special_path_count=sum(any(n['special'] for n in p) for p in chains.values()),
        flick_note_count=sum(n['gesture']!=0 for n in notes),
        chord_event_count=sum(c>1 for c in Counter(n['time'] for n in heads).values()),
        gaps=gaps,first_note_seconds=notes[0]['time'],last_note_seconds=notes[-1]['time'],
        limitations=['Piano cover differs from original instrumentation; mixed audio is supporting evidence only.',
                    'Short vocal articulation gaps and ongoing holds/centre paths are not treated as empty interludes.',
                    'No whole-song manual audition, build, test, Unity or device play.'],
        execution_scope='Score/audio analysis, chart/artifact authoring and static file inspection only')
    (PROJECT/'Tools/chart-analysis/TakPppp.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
    detail=dict(report,added_placements=placements,addition_omissions=omitted)
    (PROJECT/'Tools/score-analysis/TakPppp.json').write_text(json.dumps(detail,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
    export=WORKSPACE/'output/pppp-piano-chart'
    export.mkdir(parents=True,exist_ok=True)
    (export/'PPPP_piano_chart.json').write_text(json.dumps(dict(song_id=SONG_ID,bpm=152,
        baseline_asset_sha256=digest(baseline_path),notes=notes),indent=2)+'\n',encoding='utf-8')
    print(json.dumps({k:report[k] for k in ('baseline_nodes_preserved','added_node_count','added_input_count','note_count','gaps')},ensure_ascii=False))


if __name__=='__main__':
    author()
