"""Author the user's corrected piano score as a two-thumb PPPP chart.

Reads MusicXML accompanying the visually reviewed PDF as inert data. This is
score/audio analysis and asset authoring, never a build, test or Unity runner.
"""
from collections import Counter, defaultdict
from fractions import Fraction
from pathlib import Path
import argparse
import hashlib
import json
import re
import shutil
import xml.etree.ElementTree as ET

import numpy as np
from score_rechart_pppp import audio_features, fit_alignment, note_audio_evidence, audio_hold_end

PROJECT = Path(__file__).resolve().parents[1]
WORKSPACE = PROJECT.parent
SOURCE = WORKSPACE / 'output/pppp-score/revision/PPPP_piano_corrected.musicxml'
PDF = SOURCE.with_suffix('.pdf')
WORK = WORKSPACE / '.verification/pppp-piano-chart-20261016'
ASSET = PROJECT / 'Assets/RhythmGame/Songs/TakPppp/Song.asset'
PLAN = PROJECT / 'Tools/chart-arrangements/TakPppp-piano.json'
BEAT = 60 / 152
SONG_ID = 'tak-pppp-normal-v13-score-piano-phrases'

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def read_score(path):
    root = ET.parse(path).getroot()
    rows, rests, ties = [], [], {}
    for part in root.findall('part'):
        divisions = 1
        for measure in part.findall('measure'):
            bar = int(measure.attrib['number'])
            cursor = Fraction(0)
            previous = Fraction(0)
            for index, elem in enumerate(measure):
                if elem.tag == 'attributes' and elem.find('divisions') is not None:
                    divisions = int(elem.findtext('divisions'))
                elif elem.tag in ('backup', 'forward'):
                    cursor += Fraction(int(elem.findtext('duration')), divisions) * (-1 if elem.tag == 'backup' else 1)
                elif elem.tag == 'note':
                    duration = Fraction(int(elem.findtext('duration', '0')), divisions)
                    chord = elem.find('chord') is not None
                    grace = elem.find('grace') is not None
                    beat = previous if chord else cursor
                    if not chord:
                        previous = cursor
                        cursor += duration
                    source_id = f'piano:m{bar}:n{index}'
                    staff = int(elem.findtext('staff', '1'))
                    voice = elem.findtext('voice', '1')
                    absolute = (bar - 1) * 4 + beat
                    if elem.find('rest') is not None:
                        rests.append(dict(source_id=source_id, measure=bar, staff=staff,
                                          voice=voice, beat=str(absolute), duration=str(duration)))
                        continue
                    pitch = elem.find('pitch')
                    if pitch is None:
                        continue
                    midi = (int(pitch.findtext('octave')) + 1) * 12 + {'C':0,'D':2,'E':4,'F':5,'G':7,'A':9,'B':11}[pitch.findtext('step')] + int(pitch.findtext('alter', '0'))
                    tie_types = {t.attrib['type'] for t in elem.findall('tie')}
                    key = (staff, voice, midi)
                    if 'stop' in tie_types and key in ties:
                        head = ties[key]
                        head['end'] = float(absolute + duration) * BEAT
                        head['duration_beats'] = round(head['end'] / BEAT - head['beat'], 8)
                        head['source_ids'].append(source_id)
                        if 'start' not in tie_types:
                            del ties[key]
                        continue
                    row = dict(source_ids=[source_id], measure=bar, staff=staff, voice=voice,
                               beat=float(absolute), beat_fraction=str(absolute),
                               duration_beats=float(duration), start=float(absolute)*BEAT,
                               end=float(absolute+duration)*BEAT, pitch=midi, grace=grace,
                               tuplet=elem.find('time-modification') is not None,
                               glissando=elem.find('notations/glissando') is not None)
                    rows.append(row)
                    if 'start' in tie_types:
                        ties[key] = row
    return sorted(rows, key=lambda n:(n['start'],n['staff'],n['pitch'])), rests

def make_note(lane, time, chain=0, special=False, offset=0, gesture=0):
    return dict(lane=lane,time=round(time,6),chainId=chain,special=int(special),offset=round(offset,6),gesture=gesture)

def prepare(rows, audio, profile, alignment):
    groups = defaultdict(list)
    for row in rows:
        if not row['grace']:
            groups[row['beat_fraction']].append(dict(row, audio=note_audio_evidence(row,audio,profile,alignment)))
    return [dict(beat=float(Fraction(beat)), time=float(Fraction(beat))*BEAT+alignment['selected_offset_seconds'],
                 measure=notes[0]['measure'], notes=notes)
            for beat,notes in sorted(groups.items(),key=lambda kv:Fraction(kv[0]))]

def author(events, audio, profile, alignment):
    plan=json.loads(PLAN.read_text(encoding='utf-8'))
    notes,placements,omissions,traces=[],[],[],[]
    for spec in plan['centre_phrases']:
        candidates=[e for e in events if e['measure']==spec['measure'] and
                    spec['start_beat']<=e['beat']%4<=spec['end_beat'] and
                    any(n['staff']==spec['staff'] for n in e['notes'])]
        controls=[]
        initial=max(n['pitch'] for n in candidates[0]['notes'] if n['staff']==spec['staff'])
        for e in candidates:
            if controls and e['time']-controls[-1]['time']<.185:
                continue
            source=max((n for n in e['notes'] if n['staff']==spec['staff']),key=lambda n:n['pitch'])
            target=float(np.clip((source['pitch']-initial)*.027,-.30,.30))
            if controls:
                allowance=(e['time']-controls[-1]['time'])*1.3
                target=float(np.clip(target,controls[-1]['offset']-allowance,controls[-1]['offset']+allowance))
            controls.append(dict(time=e['time'],offset=target,source=source))
        if len(controls)>=3:
            traces.append(dict(start=controls[0]['time'],end=controls[-1]['time'],controls=controls,spec=spec))
    margin=plan['centre_margin_seconds']
    actions=[dict(kind='centre',time=t['start'],trace=t) for t in traces]
    for e in events:
        if not 1.5<=e['time']<=float(audio['duration'])-.65:
            omissions.append(dict(beat=e['beat'],reason='outside_playable_window',source_ids=[sid for n in e['notes'] for sid in n['source_ids']]))
        elif any(t['start']-margin<=e['time']<=t['end']+margin for t in traces):
            control_ids={sid for t in traces for c in t['controls'] for sid in c['source']['source_ids']}
            omitted=[sid for n in e['notes'] for sid in n['source_ids'] if sid not in control_ids]
            if omitted:
                omissions.append(dict(beat=e['beat'],reason='centre_gesture_accompaniment_or_transition_omitted',source_ids=omitted))
        else:
            actions.append(dict(kind='hit',time=e['time'],event=e))
    actions.sort(key=lambda a:a['time'])
    hand_end=[-10.,-10.]; lane_end=[-10.]*5
    previous_pitch=[None,None]; previous_lane=[0,3]
    melody_pitch=melody_rank=None
    chain=1; last_attack=-10.; recent=[]
    for action in actions:
        t=action['time']
        if action['kind']=='centre':
            trace=action['trace']; points=[]
            for c in trace['controls']:
                n=make_note(2,c['time'],chain,True,c['offset']);notes.append(n);points.append(n)
            placements.append(dict(kind='centre',time=t,end=trace['end'],measure=trace['spec']['measure'],
                                   lanes=[2],points=points,source_ids=[sid for c in trace['controls'] for sid in c['source']['source_ids']],
                                   basis=trace['spec']['intent'],chainId=chain))
            hand_end=[trace['end'],trace['end']];last_attack=trace['end'];chain+=1
            continue
        e=action['event']; bar=e['measure'];beat=e['beat']%4
        allids=[sid for n in e['notes'] for sid in n['source_ids']]
        def omit(reason, ids=None):
            omissions.append(dict(beat=e['beat'],reason=reason,source_ids=ids if ids is not None else allids))
        recent=[s for s in recent if t-s<.999999]
        if t-last_attack<plan['minimum_attack_gap_seconds'] or len(recent)>=plan['maximum_attacks_per_second']:
            omit('normal_difficulty_rapid_ornament_reduction');continue
        section=next(s for s in plan['sections'] if s['measures'][0]<=bar<=s['measures'][1])
        rh=sorted((n for n in e['notes'] if n['staff']==1),key=lambda n:-n['pitch'])
        lh=sorted((n for n in e['notes'] if n['staff']==2),key=lambda n:n['pitch'])
        bar_plan=plan.get('bar_overrides',{}).get(str(bar),{})
        focus=bar_plan.get('focus',section['focus'])
        # Preserve the written melody's breathing room. An accompanying eighth
        # is not automatically promoted to a hit every time the melody rests.
        if not rh and beat not in bar_plan.get('bass_fill_beats',[0,2]) and focus!='bass':
            omit('leave_melody_rest_unfilled');continue
        if 'selected_beats' in bar_plan and not any(abs(beat-b)<.001 for b in bar_plan['selected_beats']):
            omit('authored_phrase_space');continue
        # A short upper rest is not filled with an invented melody note: the
        # actual left-hand onset becomes the lead, and vice versa.
        low_lead=focus=='bass' or (focus=='dialogue' and beat in bar_plan.get('bass_lead_beats',[0]))
        candidates=([lh[0],rh[0]] if low_lead else [rh[0],lh[0]]) if rh and lh else ([rh[0]] if rh else [lh[0]])
        # Local pitch register drives lane choice, with thumb recovery as a
        # constraint. No event index, random shuffle or modulo lane cycle.
        def choose(source, excluded_hands=()):
            is_melody=source['staff']==1
            # Use phrase-local TOP/BOTTOM pitches, not all interior chord tones.
            # The piano staff names describe musical voices, not fixed thumbs.
            pool=[]
            first_bar,last_bar=bar_plan.get('pitch_window_measures',
                [max(section['measures'][0],bar-1),min(section['measures'][1],bar+1)])
            for g in events:
                if first_bar<=g['measure']<=last_bar:
                    ps=[n['pitch'] for n in g['notes'] if n['staff']==source['staff']]
                    if ps:pool.append(max(ps) if is_melody else min(ps))
            unique=sorted(set(pool))
            # Ordinal pitch rank keeps a low glissando endpoint from squeezing
            # the entire preceding melody into the same two upper lanes.
            rank=round(unique.index(source['pitch'])/max(1,len(unique)-1)*3)
            preferred=(0,1,3,4)[rank]
            if not is_melody:
                preferred=0 if source['pitch']<=float(np.median(pool)) else 1
            choices=[]
            for lane in (0,1,3,4):
                h=0 if lane<2 else 1
                if h in excluded_hands or t-hand_end[h]<plan['minimum_hand_gap_seconds'] or t-lane_end[lane]<plan['minimum_lane_gap_seconds']:
                    continue
                candidate_rank=(0,1,3,4).index(lane)
                cost=abs(candidate_rank-(0,1,3,4).index(preferred))*.75
                if not is_melody:cost+=0 if h==0 else .8
                if is_melody and melody_pitch is not None:
                    delta=source['pitch']-melody_pitch
                    movement=candidate_rank-melody_rank
                    if delta*movement<0:cost+=.65
                    if delta==0 and movement==0:cost-=.15
                elif previous_pitch[h] is not None:
                    delta=source['pitch']-previous_pitch[h]
                    movement=lane-previous_lane[h]
                    if delta*movement<0:cost+=.9
                    if delta==0 and movement==0:cost-=.3
                choices.append((cost,lane_end[lane],lane))
            return min(choices)[2] if choices else None
        chosen=[]
        first=candidates[0];lane=choose(first)
        if lane is None and len(candidates)>1:
            first=candidates[1];lane=choose(first)
        if lane is None:
            omit('thumb_recovery');continue
        chosen.append((first,lane))
        future=next((g['time'] for g in events if g['time']>t+.001),float(audio['duration']))
        # Chords require two distinct simultaneous piano tones and space after
        # the accent; do not manufacture two hits from a doubled vocal layer.
        if beat in plan['chord_accents'].get(str(bar),[]) and future-t>=.18 and len(e['notes'])>=2:
            partner=next((n for n in candidates if n is not first and n['pitch']!=first['pitch']),None)
            if partner is None:
                partner=max((n for n in e['notes'] if n['pitch']!=first['pitch']),
                            key=lambda n:abs(n['pitch']-first['pitch']),default=None)
            if partner:
                second_lane=choose(partner,(0 if lane<2 else 1,))
                if second_lane is not None:chosen.append((partner,second_lane))
        used=[]
        for source,lane in chosen:
            h=0 if lane<2 else 1; end=t; hold=None
            aligned=dict(source,start=t,end=source['end']+alignment['selected_offset_seconds'])
            if bar in plan['hold_measures'] and source['duration_beats']>=1.25:
                hold=audio_hold_end(aligned,audio,profile,alignment)
                if hold and any(t<=tr['end']+margin and hold[0]>=tr['start']-margin for tr in traces):hold=None
            if hold:
                end=hold[0];head=make_note(lane,t,chain);tail=make_note(lane,end,chain)
                notes.extend([head,tail]);kind='hold';points=[head,tail];cid=chain;chain+=1
            else:
                head=make_note(lane,t);notes.append(head);kind='chord' if len(chosen)==2 else 'tap';points=[head];cid=0
                if len(chosen)==1 and bar in plan['flick_measures'] and future-t>=.30 and t-last_attack>=.20 and source['audio']['attack_within_60_ms']:
                    head['gesture']=2 if lane in (0,1) else 3;kind='flick'
            placements.append(dict(kind=kind,time=t,end=end,measure=bar,beat=beat,staff=source['staff'],pitch=source['pitch'],
                                   lanes=[lane],points=points,chainId=cid,source_ids=source['source_ids'],
                                   section=section['name'],tuplet=source['tuplet'],audio=source['audio'],
                                   basis=hold[1] if hold else 'phrase-local pitch across four lanes; authored part selection and rests'))
            used.extend(source['source_ids']);hand_end[h]=end;lane_end[lane]=end
            previous_pitch[h]=source['pitch'];previous_lane[h]=lane
            if source['staff']==1:
                melody_pitch=source['pitch'];melody_rank=(0,1,3,4).index(lane)
        omitted=[sid for sid in allids if sid not in used]
        if omitted:omit('piano_voicing_reduced_to_selected_tones',omitted)
        last_attack=t;recent.append(t)
    notes.sort(key=lambda n:(n['time'],n['lane']))
    return notes,placements,omissions

def repetition_description(placements):
    """Describe adjacent two-lane alternation in the authored input stream."""
    grouped=defaultdict(list)
    for p in placements:grouped[p['time']].append(p)
    stream=[]; runs=[]
    def finish():
        if len(stream)>=6:
            runs.append(dict(inputs=len(stream),start_measure=stream[0]['measure'],
                             end_measure=stream[-1]['measure'],start_seconds=round(stream[0]['time'],3),
                             lanes=[stream[0]['lanes'][0],stream[1]['lanes'][0]]))
    for time,group in sorted(grouped.items()):
        if len(group)!=1 or group[0]['kind'] not in ('tap','flick'):
            finish();stream=[];continue
        p=group[0]
        if stream and (time-stream[-1]['time']>.45 or p['lanes']==stream[-1]['lanes']):
            finish();stream=[]
        elif len(stream)>=2 and p['lanes']!=stream[-2]['lanes']:
            finish();stream=stream[-1:]
        stream.append(p)
    finish()
    return dict(definition='Consecutive single taps/flicks alternating the same two lanes, gaps <= 450 ms; chords, holds and centres break runs. Only runs of six or more inputs are listed. This is a static description, not a play test.',
                longest_listed_run=max((r['inputs'] for r in runs),default=0),
                runs=sorted(runs,key=lambda r:-r['inputs']))

def save(notes,placements,omissions,rows,rests,audio,audio_hash,alignment):
    summary_path=PROJECT/'Tools/chart-analysis/TakPppp.json'
    detail_path=PROJECT/'Tools/score-analysis/TakPppp.json'
    for path in (ASSET,summary_path,detail_path):
        backup=WORK/'before-phrases'/path.relative_to(PROJECT)
        if path.exists() and not backup.exists():
            backup.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(path,backup)
    header=ASSET.read_text(encoding='utf-8').split('  notes:')[0]
    header=re.sub(r'^  songId: .*',f'  songId: {SONG_ID}',header,flags=re.M)
    text=header+'  notes:\n'
    for n in notes:
        text+=f"  - lane: {n['lane']}\n    time: {n['time']:.6f}\n    chainId: {n['chainId']}\n    special: {n['special']}\n    offset: {n['offset']:.6f}\n    gesture: {n['gesture']}\n"
    ASSET.write_text(text,encoding='utf-8',newline='\n')
    guid=re.search(r'^guid: (\w+)',ASSET.with_suffix('.asset.meta').read_text(),re.M).group(1)
    registered=guid in (PROJECT/'Assets/Scenes/SampleScene.unity').read_text(encoding='utf-8')
    hand_actions=[sorted([(p['time'],p['end']) for p in placements if p['kind']=='centre' or
                        (0 if p['lanes'][0]<2 else 1)==hand]) for hand in (0,1)]
    hand_gaps=[b[0]-a[1] for seq in hand_actions for a,b in zip(seq,seq[1:])]
    lane_gaps=[b['time']-a['time'] for lane in (0,1,3,4)
               for seq in [[n for n in notes if n['lane']==lane]] for a,b in zip(seq,seq[1:])]
    report=dict(song='TakPppp',song_id=SONG_ID,chart_version=13,draft=True,
        registration_status='registered in existing SampleScene' if registered else 'not registered; asset authored only',
        basis='User-supplied corrected piano PDF and companion MusicXML; no vocal UST used',
        source_pdf=str(PDF),source_pdf_sha256=digest(PDF),source_musicxml=str(SOURCE),source_musicxml_sha256=digest(SOURCE),
        source_credit='TAK; piano cover THIS IS PIANO; user-provided video/audio cross-checked revision 2026-10-16',
        arrangement_plan=str(PLAN.relative_to(PROJECT)),arrangement_sha256=digest(PLAN),
        source_measure_count=97,source_attack_count=len(rows),source_grace_count=sum(n['grace'] for n in rows),
        source_rest_count=len(rests),bpm=152,audio_sha256=audio_hash,duration_seconds=float(audio['duration']),alignment=alignment,
        note_count=len(notes),first_note_seconds=notes[0]['time'],last_note_seconds=notes[-1]['time'],
        hold_path_count=sum(p['kind']=='hold' for p in placements),special_path_count=sum(p['kind']=='centre' for p in placements),
        flick_note_count=sum(n['gesture']!=0 for n in notes),
        chord_event_count=sum(count==2 for count in Counter(p['time'] for p in placements if p['kind']!='centre').values()),
        selected_staff_attacks=dict(Counter(p.get('staff','centre') for p in placements)),
        selected_tuplet_attacks=sum(p.get('tuplet',False) for p in placements),
        repetition_description=repetition_description(placements),
        two_thumb_arrangement=dict(minimum_hand_recovery_seconds=round(min(hand_gaps),6),
                                  minimum_side_lane_spacing_seconds=round(min(lane_gaps),6)),
        notes_sha256=hashlib.sha256(json.dumps(notes,sort_keys=True).encode()).hexdigest(),
        source_omission_reasons=dict(Counter(o['reason'] for o in omissions)),
        limitations=['Piano-cover arrangement differs from original-song instrumentation; mixed-audio evidence is corroboration only.',
                    '45 grace-note attacks are omitted; fast voicings are reduced for two thumbs.',
                    'Score rhythm is retained without per-note snapping; local alignment differences are reported.',
                    'PDF all seven pages visually reviewed; no whole-song manual audition, device play, build or tests.'],
        execution_scope='MusicXML parsing, audio analysis, chart authoring and static file review only; no test/validation runners or Unity')
    detail=dict(report,placements=placements,omissions=omissions,
                grace_omissions=[dict(source_ids=n['source_ids'],measure=n['measure'],reason='unmeasured_grace_ornament') for n in rows if n['grace']],
                score_rests=rests)
    summary_path.write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
    detail_path.write_text(json.dumps(detail,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
    output=WORKSPACE/'output/pppp-piano-chart'
    output.mkdir(parents=True,exist_ok=True)
    (output/'PPPP_piano_chart.json').write_text(json.dumps(dict(song_id=SONG_ID,bpm=152,
        audio_sha256=audio_hash,source_pdf_sha256=digest(PDF),source_musicxml_sha256=digest(SOURCE),
        timing_offset_seconds=alignment['selected_offset_seconds'],notes=notes),indent=2)+'\n',encoding='utf-8')
    print(json.dumps({k:report[k] for k in ('song_id','note_count','hold_path_count','special_path_count','chord_event_count','flick_note_count','selected_tuplet_attacks','selected_staff_attacks')}))

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--write',action='store_true')
    args=parser.parse_args()
    rows,rests=read_score(SOURCE)
    audio,audio_hash=audio_features()
    alignment,profile=fit_alignment([n for n in rows if not n['grace']],audio)
    alignment['timing_basis']='Corrected piano MusicXML rational note positions plus alignment to the existing original-song WAV; the piano cover video origin is not reused'
    alignment['onset_comparison']['interpretation']='Mixed original-song attacks corroborate piano score positions; they do not isolate the piano cover or move individual notes.'
    events=prepare(rows,audio,profile,alignment)
    WORK.mkdir(parents=True,exist_ok=True)
    (WORK/'piano-alignment.json').write_text(json.dumps(dict(source= str(SOURCE),source_note_count=len(rows),
        grace_count=sum(n['grace'] for n in rows),rest_count=len(rests),alignment=alignment),indent=2),encoding='utf-8')
    print(json.dumps(dict(source_note_count=len(rows),grace_count=sum(n['grace'] for n in rows),
                         onset_groups=len(events),alignment=alignment),ensure_ascii=False))
    if args.write:
        notes,placements,omissions=author(events,audio,profile,alignment)
        save(notes,placements,omissions,rows,rests,audio,audio_hash,alignment)

if __name__=='__main__':
    main()
