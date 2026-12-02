import calendar
Y, M = 2026, 12
notes = {}
for d in range(1, calendar.monthrange(Y, M)[1] + 1):
    wd = calendar.weekday(Y, M, d)  # Mon=0
    notes[d] = []
    if wd == 0: notes[d].append(("안방 화장실 청소", "mon"))
    if wd == 1: notes[d].append(("거실 화장실 청소", "tue"))
    if wd == 2: notes[d].append(("강인이 반찬 만들기", "wed"))
    if wd == 3: notes[d].append(("강인이 국 만들기", "thu"))
cal = calendar.Calendar(firstweekday=6)
weeks = cal.monthdayscalendar(Y, M)
cells = ""
daily = ["거실 청소", "설거지", "빨래 돌리기", "택배 까기"]
trail = len(weeks[-1]) - len([d for d in weeks[-1] if d]) if weeks[-1][-1] == 0 else 0
for wi, w in enumerate(weeks):
    for i, d in enumerate(w):
        if wi == len(weeks) - 1 and trail and i == 7 - trail:
            items = "".join(f"<li>{t}</li>" for t in daily)
            cells += f'<div class="c daily" style="grid-column:span {trail}"><div class="dt">매일 할 일</div><ul>{items}</ul></div>'
            break
        cls = "sun" if i == 0 else "sat" if i == 6 else ""
        if d == 0:
            cells += '<div class="c empty"></div>'; continue
        n = notes.get(d)
        tag = "".join(f'<div class="tag {c}">{t}</div>' for t, c in n)
        cells += f'<div class="c"><div class="d {cls}">{d}</div>{tag}</div>'
heads = "".join(f'<div class="h {c}">{t}</div>' for t, c in zip("일월화수목금토", ["sun","","","","","","sat"]))
html = f"""<html><head><meta charset="utf-8"><style>
*{{box-sizing:border-box;margin:0}}
body{{font-family:'WenQuanYi Zen Hei',sans-serif;background:#fff;color:#1d2330;width:1400px;padding:56px 60px}}
.top{{margin-bottom:24px}}
h1{{font-size:56px;letter-spacing:-1px;line-height:1}}
h1 span{{color:#8a93a3;font-size:30px;margin-right:14px;letter-spacing:0}}
.legend{{display:flex;gap:22px;margin-top:18px;font-size:18px;color:#4a5262}}
.legend i{{display:inline-block;width:16px;height:16px;border-radius:4px;margin-right:8px;vertical-align:-2px}}
.grid{{display:grid;grid-template-columns:repeat(7,minmax(0,1fr));border-top:3px solid #1d2330}}
.h{{text-align:center;font-size:22px;font-weight:bold;padding:14px 0;border-bottom:1px solid #d5d9e0}}
.c{{min-height:150px;border-right:1px solid #e3e6eb;border-bottom:1px solid #e3e6eb;padding:12px 12px}}
.c:nth-child(7n+1){{border-left:1px solid #e3e6eb}}
.empty{{background:#f6f7f9}}
.d{{font-size:26px;font-weight:bold;margin-bottom:12px}}
.sun{{color:#d6453d}}.sat{{color:#2f6fd6}}
.tag{{margin-bottom:6px;font-size:16.5px;word-break:keep-all;padding:7px 8px;overflow:hidden;border-radius:7px;line-height:1.25}}
.mon{{background:#e6f1fb;color:#1c5a96;border-left:5px solid #3b8be0}}
.din{{background:#fdecf1;color:#9b2350;border-left:5px solid #e0507f}}
.wed{{background:#fdf0e3;color:#8f4a0c;border-left:5px solid #e8892b}}
.thu{{background:#f1ecfb;color:#5b3a9c;border-left:5px solid #8a63d2}}
.tue{{background:#e7f6ee;color:#1d6b45;border-left:5px solid #34a86a}}
.daily{{background:#fff7e0;padding:14px 18px}}
.dt{{font-size:20px;font-weight:bold;color:#8a5a00;margin-bottom:8px}}
.daily ul{{list-style:none;padding:0;display:grid;grid-template-columns:1fr 1fr;gap:6px 14px}}
.daily li{{font-size:19px;color:#3d2f10;white-space:nowrap}}
.daily li:before{{content:"";display:inline-block;width:15px;height:15px;border:2px solid #c48a12;border-radius:4px;margin-right:9px;vertical-align:-2px}}
.foot{{margin-top:22px;font-size:20px;color:#6b7383}}
</style></head><body>
<div class="top"><h1><span>{Y}</span>{M}월 집안일 달력</h1>
<div class="legend"><div><i style="background:#3b8be0"></i>매주 월 · 안방 화장실</div><div><i style="background:#34a86a"></i>매주 화 · 거실 화장실</div><div><i style="background:#e8892b"></i>매주 수 · 강인이 반찬</div><div><i style="background:#8a63d2"></i>매주 목 · 강인이 국</div></div></div>
<div class="grid">{heads}{cells}</div>
<div class="foot">빈 칸에 할 일을 적어 쓰세요.</div>
</body></html>"""
open("calendar.html","w").write(html)
