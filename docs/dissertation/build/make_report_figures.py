"""Draws the report figures (Chapter 3 only) as PNG files.

Chapter 2 has no author-made figures: it reviews existing literature.

Every figure is 1800 px wide and is printed 15.5 cm wide, so 1 px is about 0.0086 cm.
Text is never below 44 px, which prints at about 10.7 pt, so it stays legible.
Run:  python make_report_figures.py   (needs Pillow)
"""
import math, os, random
from PIL import Image, ImageDraw, ImageFont

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "figures")
os.makedirs(OUT, exist_ok=True)
W = 1800
F = "C:/Windows/Fonts/"
INK = (30, 30, 30)
LINE = (58, 58, 58)
FILL = (234, 240, 248)
FILL2 = (216, 225, 238)
GREY = (244, 244, 244)
AMBER = (255, 236, 205)
AMBER_LINE = (176, 96, 20)
GREEN = (226, 240, 226)
BG = (255, 255, 255)
SZ = 44
SZB = 46


def font(sz, bold=False):
    return ImageFont.truetype(F + ("timesbd.ttf" if bold else "times.ttf"), sz)


def new(h):
    im = Image.new("RGB", (W, h), BG)
    return im, ImageDraw.Draw(im)


def wrap(d, text, f, maxw):
    out = []
    for para in text.split("\n"):
        words, cur = para.split(" "), ""
        for w in words:
            t = (cur + " " + w).strip()
            if d.textlength(t, font=f) <= maxw:
                cur = t
            else:
                out.append(cur)
                cur = w
        out.append(cur)
    return out


def text_block(d, cx, cy, text, size=SZ, bold=False, maxw=None, color=INK, anchor="c"):
    """Draws centred text with a bold first line if text starts with '*'."""
    lines = []
    for i, para in enumerate(text.split("\n")):
        b = bold
        if para.startswith("*"):
            b, para = True, para[1:]
        f = font(size if not b else size + 2, b)
        for ln in wrap(d, para, f, maxw or 10 ** 6):
            lines.append((ln, f))
    lh = int(size * 1.22)
    total = lh * len(lines)
    y = cy - total / 2
    for ln, f in lines:
        w = d.textlength(ln, font=f)
        x = cx - w / 2 if anchor == "c" else cx
        d.text((x, y), ln, font=f, fill=color)
        y += lh
    return total


def box(d, x, y, w, h, text, fill=FILL, dashed=False, size=SZ, line=LINE, bold=False):
    d.rounded_rectangle([x, y, x + w, y + h], radius=22, fill=fill, outline=line, width=4)
    f = font(size)
    # check fit
    lines = 0
    for para in text.split("\n"):
        b = para.startswith("*")
        lines += len(wrap(d, para.lstrip("*"), font(size + 2, True) if b else f, w - 36))
    need = int(size * 1.22) * lines
    assert need <= h - 12, f"text overflows box: {text!r} needs {need} has {h}"
    text_block(d, x + w / 2, y + h / 2, text, size=size, bold=bold, maxw=w - 36)


def group(d, x, y, w, h, title):
    step, on = 26, True
    for xx in range(x, x + w, step):
        if on:
            d.line([(xx, y), (min(xx + 14, x + w), y)], fill=LINE, width=3)
            d.line([(xx, y + h), (min(xx + 14, x + w), y + h)], fill=LINE, width=3)
        on = not on
    on = True
    for yy in range(y, y + h, step):
        if on:
            d.line([(x, yy), (x, min(yy + 14, y + h))], fill=LINE, width=3)
            d.line([(x + w, yy), (x + w, min(yy + 14, y + h))], fill=LINE, width=3)
        on = not on
    d.text((x + 24, y + 14), title, font=font(SZB, True), fill=INK)


def arrow(d, pts, dashed=False, color=LINE, width=4, head=20):
    pts = [tuple(p) for p in pts]
    for a, b in zip(pts[:-1], pts[1:]):
        if dashed:
            L = math.dist(a, b)
            n = int(L // 22)
            for i in range(0, n, 2):
                p0 = (a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n)
                p1 = (a[0] + (b[0] - a[0]) * min(i + 1, n) / n, a[1] + (b[1] - a[1]) * min(i + 1, n) / n)
                d.line([p0, p1], fill=color, width=width)
        else:
            d.line([a, b], fill=color, width=width)
    a, b = pts[-2], pts[-1]
    ang = math.atan2(b[1] - a[1], b[0] - a[0])
    p1 = (b[0] - head * math.cos(ang - 0.45), b[1] - head * math.sin(ang - 0.45))
    p2 = (b[0] - head * math.cos(ang + 0.45), b[1] - head * math.sin(ang + 0.45))
    d.polygon([b, p1, p2], fill=color)


def label(d, cx, cy, text, size=SZ, color=INK, bold=False, maxw=None):
    text_block(d, cx, cy, text, size=size, bold=bold, color=color, maxw=maxw)


def save(im, name):
    im.save(os.path.join(OUT, name), dpi=(295, 295))
    print("saved", name, im.size)


# ---------------------------------------------------------------- Chapter 3
def fig_study():
    im, d = new(800)
    for i in range(6):
        x = 40 + i * 285
        box(d, x, 190, 265, 110, f"*Week {i + 1}", fill=FILL if i < 3 else GREEN)
    d.rounded_rectangle([40, 70, 40 + 3 * 285 - 20, 150], radius=18, fill=FILL2, outline=LINE, width=4)
    label(d, 40 + (3 * 285 - 20) / 2, 110, "Observe and learn", bold=True)
    d.rounded_rectangle([40 + 3 * 285, 70, 40 + 6 * 285 - 20, 150], radius=18, fill=GREEN, outline=LINE, width=4)
    label(d, 40 + 3 * 285 + (3 * 285 - 20) / 2, 110, "Plan and automate", bold=True)
    box(d, 40, 340, 835, 160, "Routines and tasks are learned.\nNo automation yet.", fill=GREY)
    box(d, 895, 340, 835, 160, "Day plan and automation switched\non and off on random days", fill=GREY)
    box(d, 40, 560, 835, 170, "*Start of week 1\nADEXI completed", fill=AMBER, line=AMBER_LINE)
    box(d, 895, 560, 835, 170, "*End of week 6\nADEXI, SUS and acceptance questions", fill=AMBER, line=AMBER_LINE)
    save(im, "fig_six_week_study.png")


def fig_collect():
    im, d = new(930)
    names = ["App usage", "Charging events", "Location", "Do Not Disturb changes"]
    for i, n in enumerate(names):
        y = 30 + i * 150
        box(d, 20, y, 440, 130, n)
        box(d, 560, y, 320, 130, "Consent toggle", fill=AMBER, line=AMBER_LINE)
        arrow(d, [(460, y + 65), (560, y + 65)])
        arrow(d, [(880, y + 65), (980, 280)])
    box(d, 20, 700, 440, 130, "Calendar entries", fill=GREY)
    arrow(d, [(460, 765), (1030, 765), (1030, 560)])
    box(d, 980, 130, 330, 430, "*Phone store\nPermitted records only")
    box(d, 1420, 130, 360, 430, "*Upload\nSessions and named places")
    arrow(d, [(1310, 345), (1420, 345)])
    box(d, 1130, 650, 650, 150, "Raw location trails stay on the phone", fill=GREY)
    save(im, "fig_collection.png")


def fig_privacy():
    im, d = new(600)
    items = ["*Consent toggles\nDecide what is captured", "*Phone filter\nRaw location trails stay on the phone",
             "*Upload\nSessions and named places only", "*Database\nRow-level security: each student sees own rows"]
    for i, t in enumerate(items):
        x = 20 + i * 445
        box(d, x, 100, 395, 400, t, fill=GREEN if i == 3 else FILL)
        if i < 3:
            arrow(d, [(x + 395, 300), (x + 445, 300)])
    save(im, "fig_privacy_flow.png")


def fig_tasks():
    im, d = new(920)
    box(d, 20, 60, 540, 150, "*Manual change to\nDo Not Disturb")
    box(d, 20, 280, 540, 240, "*Context attached\nPlace, weekday, time bucket, calendar state")
    arrow(d, [(290, 210), (290, 280)])
    box(d, 640, 230, 520, 330, "*Association rules\nSupport ≥ 0.67\nConfidence ≥ 0.6\nAt least 3 observations", fill=FILL2)
    arrow(d, [(560, 400), (640, 400)])
    box(d, 1240, 230, 540, 330, "*Candidate task\nStarts at the suggest level")
    arrow(d, [(1160, 395), (1240, 395)])
    box(d, 20, 680, 540, 160, "*Lecture entry in the calendar", fill=GREY)
    box(d, 640, 680, 520, 160, "*Seeded candidate\non the first day", fill=GREY)
    arrow(d, [(560, 760), (640, 760)])
    arrow(d, [(1160, 760), (1510, 760), (1510, 560)])
    save(im, "fig_task_discovery.png")


def fig_plan():
    im, d = new(780)
    box(d, 20, 90, 600, 220, "*Calendar entries\nDefinite, so placed first", fill=GREY)
    box(d, 20, 420, 600, 220, "*Learned routines\nLikely, ranked by confidence")
    box(d, 740, 250, 400, 220, "*Day scheduler\nRule-based", fill=FILL2)
    arrow(d, [(620, 200), (740, 320)])
    arrow(d, [(620, 530), (740, 400)])
    box(d, 1250, 250, 530, 220, "*Timed plan for the day\nRebuilt each day", fill=GREEN)
    arrow(d, [(1140, 360), (1250, 360)])
    box(d, 1250, 540, 530, 170, "Every time comes from the student's own records", fill=GREY)
    save(im, "fig_daily_plan.png")


def fig_levels():
    im, d = new(840)
    xs = [30, 720, 1410]
    texts = ["*Suggest\nShows the rule", "*Ask first\nWaits for an answer", "*Always\nActs, with alert and cancel"]
    for x, t in zip(xs, texts):
        box(d, x, 200, 360, 240, t, fill=FILL2 if "Always" in t else FILL)
    arrow(d, [(390, 320), (720, 320)])
    arrow(d, [(1080, 320), (1410, 320)])
    label(d, 555, 130, "3 observed\nevents")
    label(d, 1245, 130, "Estimate ≥ 0.85\n6+ answers")
    arrow(d, [(1590, 440), (1590, 560), (900, 560), (900, 440)], color=AMBER_LINE)
    label(d, 1245, 640, "Cancel or undo: drops one level\nNo climb for one week", color=AMBER_LINE)
    save(im, "fig_levels.png")


def fig_engine():
    im, d = new(980)
    xs = [20, 480, 940, 1400]
    bw, bh = 380, 200
    box(d, xs[0], 60, bw, bh, "*Context events\nArrival, time, calendar")
    box(d, xs[1], 60, bw, bh, "*Condition evaluator", fill=FILL2)
    box(d, xs[2], 60, bw, bh, "*Level gate\nSuggest, ask first, always", fill=FILL2)
    box(d, xs[3], 60, bw, bh, "*Announcer\nVoice and notification")
    for a, b in zip(xs[:-1], xs[1:]):
        arrow(d, [(a + bw, 160), (b, 160)])
    box(d, xs[3], 440, bw, bh, "*Student\nMay cancel", fill=GREY)
    arrow(d, [(xs[3] + bw / 2, 260), (xs[3] + bw / 2, 440)])
    box(d, xs[2], 440, bw, bh, "*Action executor\nOfficial Android interface")
    arrow(d, [(xs[3], 540), (xs[2] + bw, 540)])
    box(d, xs[1], 440, bw, bh, "*Rule store\nTasks and levels")
    arrow(d, [(xs[2], 540), (xs[1] + bw, 540)], dashed=True)
    arrow(d, [(xs[1] + bw / 2, 440), (xs[1] + bw / 2, 260)], dashed=True)
    label(d, xs[1] + bw / 2 + 150, 350, "Rule lookup", maxw=240)
    label(d, (xs[1] + bw + xs[2]) / 2, 700, "Cancel: level drops", maxw=420)
    box(d, xs[2], 760, bw, 140, "*Log of every action", fill=GREY)
    arrow(d, [(xs[2] + bw / 2, 640), (xs[2] + bw / 2, 760)])
    label(d, 440, 830, "Solid arrows: path of one action\nDashed arrows: rule lookups\nand level changes", maxw=800)
    save(im, "fig_rule_engine.png")


def fig_sequence():
    im, d = new(780)
    texts = ["*Condition met", "*Announced by voice and notification", "*Student may cancel",
             "*Action runs, if the level allows", "*Action logged"]
    for i, t in enumerate(texts):
        x = 20 + i * 360
        box(d, x, 80, 320, 290, t)
        if i < 4:
            arrow(d, [(x + 320, 225), (x + 360, 225)])
    label(d, 900, 450, "Three measures judge the sequence", bold=True)
    box(d, 20, 500, 560, 220, "*Latency\nTime from condition met to action", fill=FILL2)
    box(d, 620, 500, 560, 220, "*False trigger rate\nFalse triggers ÷ all triggers", fill=FILL2)
    box(d, 1220, 500, 560, 220, "*Cancellation rate\nCancelled ÷ announced actions", fill=FILL2)
    save(im, "fig_alert_sequence.png")


def fig_arch():
    im, d = new(1330)
    group(d, 20, 20, 1210, 880, "Android app (on the phone)")
    group(d, 1270, 20, 510, 880, "Backend (Supabase)")
    group(d, 20, 960, 1760, 340, "Offline evaluation")
    box(d, 50, 120, 340, 130, "*Collector\nWith consent")
    box(d, 450, 120, 340, 130, "*Routine learner", fill=FILL2)
    box(d, 450, 320, 340, 130, "*Task learner", fill=FILL2)
    box(d, 850, 320, 340, 130, "*Automation policy", fill=FILL2)
    box(d, 50, 520, 340, 130, "*Calendar", fill=GREY)
    box(d, 450, 520, 340, 130, "*Day scheduler", fill=FILL2)
    box(d, 850, 520, 340, 130, "*Rule engine", fill=FILL2)
    box(d, 850, 720, 340, 150, "*Announcer\nVoice and alert")
    arrow(d, [(390, 160), (450, 160)])
    arrow(d, [(390, 215), (450, 360)])
    arrow(d, [(620, 250), (620, 320)])
    arrow(d, [(790, 385), (850, 385)])
    arrow(d, [(620, 450), (620, 520)])
    arrow(d, [(390, 585), (450, 585)])
    arrow(d, [(790, 585), (850, 585)])
    arrow(d, [(1020, 450), (1020, 520)])
    arrow(d, [(1020, 650), (1020, 720)])
    box(d, 1310, 120, 430, 130, "*PostgreSQL database")
    box(d, 1310, 320, 430, 130, "*Sign-in")
    box(d, 1310, 520, 430, 130, "*Row-level security")
    arrow(d, [(1230, 185), (1310, 185)], dashed=True)
    label(d, 1525, 760, "Receives sessions\nand named places", maxw=440)
    box(d, 50, 1050, 520, 200, "*Simulated students\nKnown rules, noise")
    box(d, 620, 1050, 520, 200, "*Public dataset\nStudentLife")
    box(d, 1190, 1050, 560, 200, "*Scorer\nPrecision, recall, F1", fill=FILL2)
    arrow(d, [(480, 1050), (480, 900)], dashed=True)
    arrow(d, [(880, 1050), (880, 900)], dashed=True)
    label(d, 1390, 930, "Same learners run on this data", maxw=700)
    save(im, "fig_architecture.png")


def fig_offline():
    im, d = new(820)
    box(d, 20, 130, 500, 200, "*Simulated students\nKnown rules plus noise η")
    box(d, 20, 440, 500, 200, "*Public dataset\nReal student routines")
    box(d, 650, 285, 460, 230, "*Learner\nRecovers rules from the events", fill=FILL2)
    arrow(d, [(520, 230), (650, 360)])
    arrow(d, [(520, 540), (650, 440)])
    box(d, 1240, 285, 540, 230, "*Scorer\nCompares recovered rules with true rules", fill=FILL2)
    arrow(d, [(1110, 400), (1240, 400)])
    label(d, 1175, 340, "Rules", maxw=120)
    arrow(d, [(520, 170), (1510, 170), (1510, 285)])
    label(d, 1000, 110, "True rules", bold=True)
    box(d, 1240, 620, 540, 150, "*Precision, recall and F1", fill=GREEN)
    arrow(d, [(1510, 515), (1510, 620)])
    save(im, "fig_offline_evaluation.png")


if __name__ == "__main__":
    for fn in (fig_study, fig_collect, fig_privacy, fig_tasks, fig_plan, fig_levels, fig_engine, fig_sequence,
               fig_arch, fig_offline):
        fn()
