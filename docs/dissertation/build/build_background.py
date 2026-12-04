"""Builds Chapters 1 and 2 as a Word file from the owner's humanized text (Background.txt).

    py -3 build_background.py <Background.txt> <out.docx>

What it does to the text: nothing is reworded except the repairs listed in REPAIRS. What it adds:
title page, table of contents with page numbers, headings at the approved wording, Table 1.1 at the end
of 1.4 (the requirements row removed and the rows renumbered), equations with sub- and superscripts, the
system tables in the supervisor's format (authors, problem, aim, methods, results, limitations), the
Chapter 2 figures with sources, the reference list limited to what is cited, and paragraphs cut at
sentence boundaries so that each prints at 8 to 9 lines.
"""
import json
import os
import re
import subprocess
import sys

from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.shared import Inches, Twips
from PIL import Image, ImageFont

import build_final as bf
from build_final import (add_rich, add_run, cell_text, fmt, prep_cell, row_props, style_table, TOTAL_W)

BG = os.path.abspath(sys.argv[1])
OUT = os.path.abspath(sys.argv[2])
FIGS = bf.FIGS
L = open(BG, encoding="utf-8").read().replace("\r", "").split("\n")


def line(n):
    return L[n - 1].strip()


# ------------------------------------------------------------------ repairs and clean-up
def clean(t):
    t = bf.fix(t)
    t = t.replace("trigger-Action Rules", "trigger-action rules").replace("Trigger-Action Rules", "Trigger-action rules")
    t = t.replace("Cognitive Off-loading", "Cognitive Offloading").replace("off-loading", "offloading")
    t = t.replace("6,371km", "6,371 km")
    t = t.replace("tarrival", "t_{arrival}").replace("tdetect", "t_{detect}")
    t = t.replace("with wi representing", "with w_{i} representing").replace("xi represents", "x_{i} represents")
    t = t.replace("2.3 Routines", "2.3 Routines")
    return t


REPAIRS = {
    # the humanizer left a bare citation note where the sentence's citation belonged
    47: ("Time organisation further explained 10.8% of variance.",
         "Time organisation further explained 10.8% of variance (Grinblat & Rosenblum, 2025)."),
    48: ("[Note: Grinblat & Rosenblum, 2025] ", ""),
    # section numbers in the preamble were one out: agile is 2.15, existing systems 2.16, the gap 2.17
    42: ("Sections 2.12 to 2.15 analyse evaluation data, privacy, permissions, acceptance models and questionnaires. "
         "Agile development is also examined (Section 2.16). Section 2.17 identifies areas for further development.",
         "Sections 2.12 to 2.14 analyse evaluation data, privacy, permissions, acceptance models and questionnaires. "
         "Agile development is also examined (Section 2.15). Section 2.16 reviews existing systems and Section 2.17 "
         "identifies areas for further development."),
    145: ("Track Your Daily Routine,", "Track Your Daily Routine (TYDR),"),
}

def para(n):
    t = line(n)
    if n in REPAIRS:
        a, b = REPAIRS[n]
        assert a in t, (n, a)
        t = t.replace(a, b)
    t = clean(t)
    return t


# ------------------------------------------------------------------ tables
LABEL = {"Authors/year": "Authors and year", "Authors (Year)": "Authors and year", "Issue": "Problem", "Objective": "Aim",
         "Procedure": "Methods", "Method": "Methods", "Outcome": "Results", "Findings": "Results",
         "Limitation": "Limitations", "Constraints": "Limitations"}
GLUED = re.compile(r"^(Authors/year|Issue|Objective|Procedure|Outcome|Limitation)(?=[A-Z])(.+)$")


def parse_systems():
    tables, cur = [], None
    for n in range(146, 230):
        s = line(n)
        if not s:
            continue
        if s.startswith("Table 2."):
            cur = {"caption": s, "rows": [], "note": None, "pending": None}
            tables.append(cur)
        elif s.startswith("[Note"):
            cur["note"] = s
        elif cur["pending"]:
            cur["rows"].append((LABEL[cur["pending"]], clean(s)))
            cur["pending"] = None
        else:
            m = GLUED.match(s)
            if m:
                cur["rows"].append((LABEL[m.group(1)], clean(m.group(2))))
            elif s in LABEL:
                cur["pending"] = s
            else:
                raise SystemExit(f"line {n} not understood: {s[:60]}")
    assert len(tables) == 9 and all(len(t["rows"]) == 6 for t in tables), [len(t["rows"]) for t in tables]
    return tables


def parse_compare():
    rows = []
    for n in range(232, 242):
        f = [clean(x.strip()) for x in line(n).split("\t")]
        if len(f) == 5:                       # the humanizer split one cell in two
            f = [f[0], f[1] + " " + f[2], f[3], f[4]]
        assert len(f) == 4, (n, f)
        rows.append(f)
    return rows


SYS = parse_systems()
CMP = parse_compare()
OBJ_HEAD = [x.strip() for x in line(15).split("\t")]
OBJ_ROWS = [[x.strip() for x in line(n).split("\t")] for n in range(17, 22)]   # row 16, requirements, is dropped
for i, r in enumerate(OBJ_ROWS, 1):
    assert len(r) == 3
    r[0] = str(i)

# ------------------------------------------------------------------ plan
P = lambda *ns: [("p", n) for n in ns]
H1 = lambda t: [("h1", t)]
H2 = lambda t: [("h2", t)]
EQ = lambda *ns: [("eq", n) for n in ns]
FG = lambda k: [("fig", k)]
PLAN = (
    [("chapter", ["CHAPTER ONE", "INTRODUCTION"])] + H1("1.1 Background to the Study") + P(2, 3, 4, 5, 6, 7, 8, 9)
    + H1("1.2 Statement of the Problem") + P(11, 12)
    + H1("1.3 Aim and Objectives") + P(23, 24) + [("obj", n) for n in range(25, 30)]
    + H1("1.4 Methodology") + P(31) + [("tbl11", None)]
    + H1("1.5 Significance of the Study") + P(33, 34)
    + H1("1.6 Scope of the Study") + P(36, 37)
    + H1("1.7 Report Structure") + P(39)
    + [("chapter", ["CHAPTER TWO", "LITERATURE REVIEW"])]
    + H1("2.1 Preamble") + P(42)
    + H1("2.2 Students\u2019 Executive Function") + P(44)
    + H2("2.2.1 Executive Function and Prospective Memory") + P(46, 47, 48)
    + H2("2.2.2 Factors that Weaken Executive Function") + P(50)
    + H2("2.2.3 Existing Support for Students with Executive Function Difficulties") + P(52)
    + H2("2.2.4 Cognitive Offloading") + P(54)
    + H1("2.3 Routines and Habits") + P(56, 57, 58)
    + H1("2.4 Collecting Activity Data on Android") + P(60, 61, 62)
    + H1("2.5 Location and Places") + P(64)
    + H2("2.5.1 DBSCAN Clustering") + P(66) + P(67) + EQ("2.1", "2.2", "2.3")
    + H2("2.5.2 Arrival Detection") + P(72) + EQ("2.4", "2.5")
    + H1("2.6 Learning Routines from Data") + P(76)
    + H2("2.6.1 Association Rules") + P(78, 79) + EQ("2.6", "2.7")
    + H2("2.6.2 Periodic Pattern Mining") + P(83, 84) + EQ("2.8")
    + H2("2.6.3 Recency Weighting") + P(87, 88) + EQ("2.9", "2.10")
    + H1("2.7 Trigger-Action Rules") + P(92, 93)
    + H2("2.7.1 Condition-Action Rules") + P(95) + EQ("2.11")
    + H1("2.8 Daily Planning") + P(98)
    + H1("2.9 Task Automation") + P(100)
    + H1("2.10 Levels of Automation") + P(102, 103)
    + H2("2.10.1 Estimating Acceptance") + P(105, 106) + EQ("2.12")
    + H1("2.11 Alerts") + P(109, 110)
    + H1("2.12 Evaluation Data") + P(112, 113)
    + H2("2.12.1 Simulated Students and Evaluation Measures") + P(115, 116, 117) + EQ("2.13", "2.14", "2.15")
    + H1("2.13 Privacy, Consent and Data Security") + P(123, 124)
    + H2("2.13.1 Privacy by Design and Row-Level Security") + P(126, 127) + EQ("2.16")
    + H1("2.14 Evaluation and Acceptance") + P(130, 131)
    + H2("2.14.1 TAM and UTAUT") + P(133, 134)
    + H2("2.14.2 System Usability Scale") + P(136, 137) + EQ("2.17")
    + H2("2.14.3 Adult Executive Functioning Inventory") + P(140) + EQ("2.18")
    + H1("2.15 Agile Development") + P(143)
    + H1("2.16 Review of Existing Systems") + P(145) + [("sys", i) for i in range(9)] + P(230) + [("cmp", None)]
    + H1("2.17 Gap Analysis") + P(244)
)

# ------------------------------------------------------------------ sentence cutting to 8-9 printed lines
FONT_REG = ImageFont.truetype("C:/Windows/Fonts/times.ttf", 120)
LIMIT = 4513   # text width 451.3 pt, at ten times the size


def n_lines(text):
    text = "".join(t for t, _ in bf.pieces(text, True))
    words, cur, n = text.split(), "", 1
    for w in words:
        t = (cur + " " + w).strip()
        if FONT_REG.getlength(t) <= LIMIT:
            cur = t
        else:
            n += 1
            cur = w
    return n


def sentences(text):
    s = re.sub(r"\b(et al|e\.g|i\.e|Fig|Eq|No)\.", r"\1<dot>", text)
    s = re.sub(r"\b([A-Z])\.", r"\1<dot>", s)
    s = re.sub(r"(\d)\.(\d)", r"\1<dot>\2", s)
    parts = re.split(r"(?<=[.!?])\s+(?=[A-Z\u201c\"(\[])", s)
    return [p.replace("<dot>", ".") for p in parts]


def cut(paras):
    """paras: list of texts in one run. Returns a list of texts, cut at sentence ends to land on 8-9 lines."""
    sents, starts = [], set()
    for t in paras:
        starts.add(len(sents))
        sents += sentences(t)
    m = len(sents)
    memo = {}

    def lines(b, e):
        if (b, e) not in memo:
            memo[(b, e)] = n_lines(" ".join(sents[b:e]))
        return memo[(b, e)]

    def cost(b, e):
        n = lines(b, e)
        c = 0 if 8 <= n <= 9 else (8 - n) * 1.0 if n < 8 else (n - 9) * 1.5
        return c + (0.0 if b in starts else 0.7) + 0.01

    best = [(0, None)] + [None] * m
    for e in range(1, m + 1):
        for b in range(e):
            c = best[b][0] + cost(b, e)
            if best[e] is None or c < best[e][0]:
                best[e] = (c, b)
    out, e = [], m
    while e > 0:
        b = best[e][1]
        out.append(" ".join(sents[b:e]))
        e = b
    return out[::-1]


# ------------------------------------------------------------------ report
class Rep(bf.Report):
    def sys_table(self, i):
        t = SYS[i]
        cap = t["caption"]
        self.caption(cap)
        tb = self.doc.add_table(rows=6, cols=2)
        style_table(tb, [1700, TOTAL_W - 1700])
        for r, (a, b) in zip(tb.rows, t["rows"]):
            row_props(r)
            prep_cell(r.cells[0], "D9D9D9")
            prep_cell(r.cells[1])
            cell_text(r.cells[0], a, bold=True)
            cell_text(r.cells[1], b)
        srcline = bf.SYSTEMS[i][4]
        adapted = t["note"] and "Adapted" in t["note"]
        self.source("Source: " + ("Adapted from " if adapted else "") + srcline + ".")

    def cmp_table(self):
        self.caption("Table 2.10: Comparison of current and proposed systems")
        tb = self.doc.add_table(rows=len(CMP), cols=4)
        style_table(tb, [1500, 2500, 3226, 1800])
        for ri, (r, vals) in enumerate(zip(tb.rows, CMP)):
            row_props(r, header=(ri == 0))
            for c, v in zip(r.cells, vals):
                prep_cell(c, "D9D9D9" if ri == 0 else None)
                cell_text(c, v, bold=(ri == 0))
        self.source("Source: Compiled by the author from the sources in the table.")

    def obj_table(self):
        self.caption("Table 1.1: Objective, methodology and output")
        rows = [OBJ_HEAD] + OBJ_ROWS
        tb = self.doc.add_table(rows=len(rows), cols=3)
        style_table(tb, [1250, 4700, 3076])
        for ri, (r, vals) in enumerate(zip(tb.rows, rows)):
            row_props(r, header=(ri == 0))
            for c, v in zip(r.cells, vals):
                prep_cell(c, "D9D9D9" if ri == 0 else None)
                cell_text(c, clean(v), bold=(ri == 0))
        self.source("Source: Compiled by the author.")

    def refs(self, text_all):
        d = self.doc
        p = d.add_paragraph()
        p.paragraph_format.page_break_before = True
        fmt(p, align=WD_ALIGN_PARAGRAPH.CENTER, line=276, after=240, keep_next=True)
        add_run(p, "REFERENCES", size=14, bold=True)
        self.toc.append((0, ["REFERENCES"], "ch:REFERENCES"))
        kept, dropped = 0, []
        for i in range(285, 353):
            sp = bf.SP[i]
            t = sp.text
            m = re.match(r"^([^,]+),", t)
            y = re.search(r"\((\d{4})[a-z]?\)", t)
            sur, yr = m.group(1), y.group(1)
            if not re.search(re.escape(sur.split()[-1]) + r".{0,60}?" + yr, text_all):
                dropped.append(t[:60])
                continue
            kept += 1
            q = d.add_paragraph()
            fmt(q, align=WD_ALIGN_PARAGRAPH.LEFT, line=360, after=120, left=720, hanging=720)
            for r in sp.runs:
                if r.text:
                    add_run(q, bf.fix(r.text), italic=bool(r.font.italic))
        self.ref_report = (kept, dropped)

    def sequence(self, items, merged):
        for kind, v in items:
            if kind == "chapter":
                self.chapter(v)
            elif kind == "h1":
                self.heading(1, v)
            elif kind == "h2":
                self.heading(2, v)
            elif kind == "pgroup":
                for j, t in enumerate(v):
                    self.body(t, f"p{self._k}")
                    self._k += 1
            elif kind == "eq":
                self.equation(v)
            elif kind == "sys":
                self.sys_table(v)
            elif kind == "cmp":
                self.cmp_table()
            elif kind == "tbl11":
                self.obj_table()
            elif kind == "obj":
                p = self.doc.add_paragraph()
                fmt(p, line=360, after=80, left=720, hanging=360)
                add_rich(p, f"{v - 24}. " + clean(line(v)))


def grouped(plan):
    """Collapse each run of ('p', n) into one ('pgroup', [texts]) cut to 8-9 lines."""
    out, run = [], []

    def flush():
        nonlocal run
        if run:
            out.append(("pgroup", cut([para(n) for n in run])))
            run = []

    for kind, v in plan:
        if kind == "p":
            run.append(v)
        else:
            flush()
            out.append((kind, v))
    flush()
    return out


def make(pages, items):
    probe = Rep(pages)
    probe._k = 0
    probe.sequence(items, None)
    entries = bf.toc_entries(probe)
    rep = Rep(pages)
    rep._k = 0
    rep.title_page()
    rep.toc_page(entries)
    rep.toc = []
    rep.sequence(items, None)
    alltext = " ".join(" ".join(g) for k, g in items if k == "pgroup")
    alltext += " ".join(" ".join(r[1] for r in t["rows"]) for t in SYS) + " ".join(" ".join(r) for r in CMP)
    alltext += " ".join(" ".join(r) for r in OBJ_ROWS)
    rep.refs(alltext)
    return rep, entries


def citations_without_reference(items):
    refs = [bf.SP[i].text for i in range(285, 353)]
    text = " ".join(" ".join(g) for k, g in items if k == "pgroup")
    missing = set()
    for grp in re.findall(r"\(([^()]*\d{4}[^()]*)\)", text):
        for part in grp.split(";"):
            m = re.match(r"\s*((?:[A-Z]\. )*[A-Z][^\s,&]+)(?: et al\.|,| &| and)?.*?(\d{4})", part)
            if not m:
                continue
            sur, yr = m.group(1).split()[-1], m.group(2)
            if not any(r.startswith(sur) and "(" + yr in r for r in refs) and not any(sur in r and "(" + yr in r for r in refs):
                missing.add(part.strip())
    return sorted(missing)


if __name__ == "__main__":
    import tempfile
    items = grouped(PLAN)
    tmp = tempfile.mkdtemp(prefix="bg_build_")
    work = os.path.join(tmp, "pass.docx")
    rep, entries = make({}, items)
    rep.doc.save(work)
    pdf = bf.render(work)
    pages, flat, start, npages = bf.pdf_info(pdf, entries)
    rep, entries = make(pages, items)
    rep.doc.save(OUT)
    pdf = bf.render(OUT)
    pages2, flat, start, npages = bf.pdf_info(pdf, entries)
    if pages2 != pages:
        rep, entries = make(pages2, items)
        rep.doc.save(OUT)
        pdf = bf.render(OUT)
        pages3, flat, start, npages = bf.pdf_info(pdf, entries)
        print("TOC stable after refill:", pages3 == pages2)
    counts = bf.line_counts(rep, flat)
    outside = [(k, c) for k, c in counts.items() if c is not None and not (8 <= c <= 9)]
    print("wrote", OUT, "| pages", npages)
    print(f"{len(counts)} body paragraphs; outside 8-9 lines: {len(outside)}")
    for k, c in outside:
        print("  ", c, k, rep.paras[[x[0] for x in rep.paras].index(k)][1][:70])
    print("not located:", [k for k, c in counts.items() if c is None])
    over = bf.sentences_over(rep)
    print(f"sentences over 25 words: {len(over)}")
    kept, dropped = rep.ref_report
    print("references kept", kept, "| dropped as uncited:", len(dropped))
    for d_ in dropped:
        print("   -", d_)
    print("citations without a reference entry:", citations_without_reference(items))
    json.dump({"over": over}, open(os.path.join(tmp, "over.json"), "w", encoding="utf-8"), ensure_ascii=False)
    print("pdf:", pdf)
