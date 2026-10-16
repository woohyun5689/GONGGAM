"""Draw saved piano-chart excerpts; does not execute gameplay or tests."""
from render_chart_phrase_preview import render, WORKSPACE

if __name__ == '__main__':
    render('TakPppp', 'PPPP — 기존 노트 보존 + 빈 구간 악기 추가', 152, .060,
           [(39,'간주 채우기'),(69,'피아노 지속음'),(75,'악기 응답'),(94,'종결부 선율')],
           before_dir=WORKSPACE/'.verification/pppp-piano-chart-20261016/before',
           output_dir=WORKSPACE/'output/pppp-piano-chart-v14',
           comparison_label='왼쪽: 피아노 반영 전 v11   오른쪽: 빈 구간 보완 v14')
