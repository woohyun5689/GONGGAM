"""Render the saved chart data as a static before/after diagram, without Unity.

This is an illustration authoring tool, not a test or gameplay simulator.
"""
from pathlib import Path
from collections import defaultdict
import re

from PIL import Image, ImageDraw, ImageFont

PROJECT = Path(__file__).resolve().parents[1]
WORKSPACE = PROJECT.parent
BEFORE = WORKSPACE / ".verification/score-rechart-20261015/before-v12"
OUTPUT = WORKSPACE / "output/chart-v12"


def read_notes(path):
    notes = []
    for block in path.read_text(encoding="utf-8").split("  - lane: ")[1:]:
        fields = re.findall(r"(lane|time|chainId|special|offset|gesture|endHasAttack): ([-\d.]+)", "lane: " + block)
        notes.append({k: float(v) if k in ("time", "offset") else int(v) for k, v in fields})
    return notes


def font(size):
    return ImageFont.truetype("C:/Windows/Fonts/malgun.ttf", size)


def render(folder, title, bpm, phase, excerpts, before_dir=None, output_dir=None,
           comparison_label="왼쪽: 이전 v11   오른쪽: 악기 기반 v12", canvas_width=1760):
    relative = Path("Assets/RhythmGame/Songs") / folder / "Song.asset"
    before, after = read_notes((before_dir or BEFORE) / relative), read_notes(PROJECT / relative)
    image = Image.new("RGB", (canvas_width, 1000), "#101723")
    draw = ImageDraw.Draw(image)
    draw.text((30, 20), title + " | 저장된 채보 비교", font=font(32), fill="#f0f4ff")
    context = "   ·   위→아래 진행 · 저장 파일 도식(게임 실행 아님)" if canvas_width < 1200 else "   ·   위에서 아래로 음악 진행   ·   파일 도식이며 게임 실행 화면이 아닙니다"
    draw.text((30, 68), comparison_label + context, font=font(19), fill="#abbad2")
    colors = ["#63caff", "#b293ff", "#ffd278", "#ff8faf", "#7ee1bb"]
    beat_seconds = 60 / bpm
    for panel, (bar, caption) in enumerate(excerpts):
        x = 22 + panel * 435
        draw.rounded_rectangle((x, 112, x + 414, 937), 12, fill="#182232")
        draw.text((x + 15, 123), f"{bar}–{bar + 3}마디 · {caption}", font=font(17), fill="#e0e8fa")
        start, duration = (bar - 1) * 4 * beat_seconds + phase, 16 * beat_seconds
        top, height = 208, 690
        for column, (label, notes) in enumerate((("이전", before), ("수정", after))):
            lane_x = [x + 52 + column * 197 + lane * 29 for lane in range(5)]
            draw.text((lane_x[1], 158), label, font=font(18), fill="#c2cfe5")
            for lane, lx in enumerate(lane_x):
                draw.text((lx - 9, 187), ("L1", "L2", "C", "R1", "R2")[lane], font=font(12), fill=colors[lane])
                draw.line((lx, top, lx, top + height), fill="#334158", width=1)
            for beat in range(17):
                y = top + beat / 16 * height
                draw.line((lane_x[0] - 12, y, lane_x[-1] + 12, y), fill="#53627b" if beat % 4 == 0 else "#253249", width=1)
                if beat % 4 == 0 and beat < 16:
                    draw.text((lane_x[0] - 39, y - 7), str(bar + beat // 4), font=font(12), fill="#9bacc5")
            visible = [n for n in notes if start - .08 <= n["time"] < start + duration - .08]
            def point(n):
                return lane_x[n["lane"]] + n.get("offset", 0) * 52, top + (n["time"] - start) / duration * height
            chains = defaultdict(list)
            for n in visible:
                if n["chainId"]:
                    chains[n["chainId"]].append(n)
            for group in chains.values():
                if len(group) > 1:
                    draw.line([point(n) for n in group], fill=colors[group[0]["lane"]], width=4)
            for n in visible:
                nx, ny = point(n)
                color = colors[n["lane"]]
                draw.ellipse((nx - 5, ny - 5, nx + 5, ny + 5), fill=color)
                if n.get("gesture"):
                    direction = -1 if n["gesture"] == 2 else 1
                    draw.line((nx, ny - 9, nx + direction * 10, ny - 9), fill="#ffffff", width=2)
                    draw.line((nx + direction * 10, ny - 9, nx + direction * 6, ny - 13), fill="#ffffff", width=2)
            draw.text((lane_x[0] - 4, 911), f"{len(visible)}개 노드", font=font(13), fill="#9bacc5")
    draw.text((30, 955), "색 점: 탭/연결마디   ·   연결선: 홀드/중앙 경로   ·   흰 화살표: 플릭   ·   같은 높이의 두 점: 동시치기", font=font(17), fill="#aebed6")
    output = output_dir or OUTPUT
    output.mkdir(parents=True, exist_ok=True)
    path = output / (folder + "-before-after.png")
    image.save(path)
    print(path)


if __name__ == "__main__":
    # Only MARINO is in this authoring task; PPPP remains registered with its existing chart.
    render("MarinoImSorryMom", "MARINO — I'm Sorry Mom", 120, .043,
           [(11, "킥·스네어"), (28, "엇박·쉼"), (41, "베이스·킥"), (45, "신시사이저")])
