"""Builds FYP_Report_edit_guide.docx: where each change goes in the Google Doc, section by section.

Baseline = the Google Doc as downloaded on 2026-12-02 (scratchpad dl/a.docx, path in BASE).
New text = humanizer/returned/final_blocks.json via build_final.py.
Run: py -3 build_edit_guide.py [baseline.docx]
"""
import difflib
import os
import re
import sys

import docx
from docx import Document
from docx.shared import Pt, RGBColor, Inches
from docx.enum.text import WD_ALIGN_PARAGRAPH

import build_final as bf

BASE = sys.argv[1] if len(sys.argv) > 1 else (
    r"C:\Users\mofej\AppData\Local\Temp\claude\49cfb40e77858761\a8fdcbe4-7107-4778-b2e3-7bd8d59e8d7e\scratchpad\dl\a.docx")
OUT = os.path.join(bf.DISS, "FYP_Report_edit_guide.docx")

# ---------------------------------------------------------------- baseline
base = Document(BASE)
NUMRE = re.compile(r"^(\d+(?:\.\d+){1,2})\s+\S")
rows = []  # dict(idx, kind, section, ord, text)
section, ordinal = "front matter", 0
for i, p in enumerate(base.paragraphs):
    t = p.text.strip()
    has_img = bool(p._p.xpath(".//w:drawing"))
    if not t and not has_img:
        continue
    sname = p.style.name
    if t and (sname.startswith("Heading") or (NUMRE.match(t) and len(t) < 90 and not t.endswith("."))) and not t.startswith("Figure"):
        m = NUMRE.match(t)
        section = m.group(1) if m else t
        if sname.startswith("Heading") and not m:
            section = t  # unnumbered heading in the old document
        ordinal = 0
        code = m.group(1) if m else ("2.10" if t.lower().startswith("levels of automation") else t)
        rows.append(dict(idx=i, kind="heading", section=section, code=code, ord=0, text=t))
        continue
    if re.match(r"^(Figure|Table) \d+\.\d+", t):
        rows.append(dict(idx=i, kind="caption", section=section, ord=0, text=t))
        continue
    if re.search(r"\(\d\.\d+\)\s*$", t) and len(t) < 220:
        rows.append(dict(idx=i, kind="eq", section=section, ord=0, text=t))
        continue
    if has_img and not t:
        rows.append(dict(idx=i, kind="image", section=section, ord=0, text="[figure image]"))
        continue
    ordinal += 1
    code = next((r["code"] for r in reversed(rows) if r["kind"] == "heading"), "front")
    rows.append(dict(idx=i, kind="body", section=section, code=code, ord=ordinal, text=t))
body_rows = [r for r in rows if r["kind"] == "body"]


def toks(t):
    return re.findall(r"[a-z0-9]+", t.lower())


BT = [toks(r["text"]) for r in body_rows]


def ratio(a, b):
    if not a or not b:
        return 0.0
    sm = difflib.SequenceMatcher(None, a, b, autojunk=False)
    # share of the new text's words that sit in matching runs
    same = sum(m.size for m in sm.get_matching_blocks())
    return same / max(1, len(b))


NOTES = bf.notes
ANNOT = {}
for m in re.finditer(r"^\[([^\]]+)\](.*)$", NOTES, re.M):
    a = re.search(r"moved from the old ([^;)]*)", m.group(2))
    if a:
        ANNOT[m.group(1)] = re.findall(r"\d+(?:\.\d+)+", a.group(1))


def candidates(tag):
    """Old paragraphs this new paragraph can come from."""
    code = tag.split("-")[0]
    if tag in ANNOT:
        codes = set(ANNOT[tag])
        # a moved paragraph may also be reworked from its old parent heading
        codes |= {c for c in ANNOT[tag]}
    elif code.startswith("3."):
        codes = set()
    else:
        top = ".".join(code.split(".")[:2])
        codes = {r["code"] for r in body_rows if r["code"] == top or r["code"].startswith(top + ".")}
    if tag.startswith("2.15"):
        codes |= {"2.15", "2.15.2"}
    return [r for r in body_rows if r["code"] in codes]


def best_matches(new_text, cands, k=2):
    nt = toks(new_text)
    sc = []
    for r in cands:
        bt = toks(r["text"])
        sc.append((ratio(bt, nt), r))
    sc.sort(key=lambda x: -x[0])
    return sc[:k]


def where(r):
    s = r["section"]
    label = f"old section {s}" if re.match(r"^\d", s) else f"old heading \u201c{s}\u201d"
    return f"{label}, paragraph {r['ord']}, starting \u201c{' '.join(r['text'].split()[:9])}\u2026\u201d"


used = {}  # baseline idx -> list of new tags


def classify(tag, new_text):
    ms = best_matches(new_text, candidates(tag))
    out = []
    for sc, r in ms:
        if sc >= 0.2:
            used.setdefault(r["idx"], []).append(tag)
            out.append((sc, r))
    return out


# ---------------------------------------------------------------- output document
doc = Document()
st = doc.styles["Normal"]
st.font.name = "Calibri"
st.font.size = Pt(11)
for s in doc.sections:
    s.left_margin = s.right_margin = Inches(0.9)
    s.top_margin = s.bottom_margin = Inches(0.8)


def H(text, lvl=1):
    h = doc.add_heading(text, level=lvl)
    for r in h.runs:
        r.font.name = "Calibri"
        r.font.color.rgb = RGBColor(0x1F, 0x2D, 0x4D)
    return h


def P(text="", bold=False, italic=False, size=None, left=0.0, color=None, after=4):
    p = doc.add_paragraph()
    p.paragraph_format.space_after = Pt(after)
    p.paragraph_format.left_indent = Inches(left)
    r = p.add_run(text)
    r.bold, r.italic = bold, italic
    if size:
        r.font.size = Pt(size)
    if color:
        r.font.color.rgb = RGBColor(*color)
    return p


def LABEL(action, where_text, color):
    p = doc.add_paragraph()
    p.paragraph_format.space_before = Pt(8)
    p.paragraph_format.space_after = Pt(2)
    p.paragraph_format.keep_with_next = True
    r = p.add_run(action + "  ")
    r.bold = True
    r.font.color.rgb = RGBColor(*color)
    p.add_run(where_text)


GREEN, AMBER, RED, BLUE, GREY = (0x1B, 0x7A, 0x3E), (0xB3, 0x5C, 0x00), (0xB0, 0x1E, 0x1E), (0x1F, 0x4E, 0x9A), (0x66, 0x66, 0x66)


def NEWTEXT(text):
    p = doc.add_paragraph()
    p.paragraph_format.left_indent = Inches(0.3)
    p.paragraph_format.space_after = Pt(6)
    for t, kind in bf.pieces(text, True):
        r = p.add_run(t)
        r.font.size = Pt(10.5)
        if kind == "sub":
            r.font.subscript = True
    pPr = p._p.get_or_add_pPr()
    shd = docx.oxml.OxmlElement("w:shd")
    shd.set(docx.oxml.ns.qn("w:val"), "clear")
    shd.set(docx.oxml.ns.qn("w:fill"), "F3F5F9")
    pPr.append(shd)


def item(tag, new_text, section_label, n_in_section, keep=False, note=None):
    ms = classify(tag, new_text)
    where_new = f"{section_label}, paragraph {n_in_section}"
    if keep:
        _, r = ms[0] if ms else (0, None)
        LABEL("KEEP", where_new + " \u2014 no change. It is " + (where(r) if r else "the same text") + ".", GREEN)
        return
    if not ms:
        LABEL("NEW", where_new + " \u2014 write this paragraph" + (f" ({note})" if note else "") + ":", BLUE)
    else:
        sc, r = ms[0]
        extra = ""
        if len(ms) > 1 and ms[1][0] >= 0.2:
            extra = f"; also draws on {where(ms[1][1])}"
        verb = "EDIT" if sc >= 0.5 else "REWRITE"
        same_place = re.match(r"^\d", r["section"]) and section_label.split()[0] == r["section"]
        moved = "" if same_place else " (moved)"
        LABEL(verb + moved, f"{where_new} \u2014 replace {where(r)}{extra} with:", AMBER if verb == "EDIT" else RED)
    if note and ms:
        P(note, italic=True, size=9.5, left=0.3, color=GREY)
    NEWTEXT(new_text)


# ---------------------------------------------------------------- front
doc.add_heading("Google Doc edit guide", 0)
P("Written for: you, applying each change by hand in the Google Doc while Prof Oni is still reviewing it.", italic=True)
P("Every change is listed in the order of the new report. Each entry says where the paragraph goes in the new structure, "
  "what to do and which old paragraph in the Google Doc it replaces (old section number, paragraph number counted from the "
  "first body paragraph under that heading, and its first words). The text in the shaded box is final and ready to paste.")
P("Labels:", bold=True)
P("KEEP: leave the paragraph as it is.", left=0.2, color=GREEN)
P("EDIT: the old paragraph is reused with changes. Replace it with the shaded text.", left=0.2, color=AMBER)
P("REWRITE: the old paragraph is replaced by new wording. Replace it with the shaded text.", left=0.2, color=RED)
P("NEW: there is no matching old paragraph. Insert it.", left=0.2, color=BLUE)
P("(moved): the paragraph also changes chapter or section. Cut the old one from where it is.", left=0.2)
P("Old section numbers are the numbers in the Google Doc as it was on 2 December. New section numbers are used for where things go.")
P("Do these four things first, because they touch the whole document:", bold=True)
for t in ("Cut the whole old Chapter 2 body except the six paragraphs marked KEEP, then paste the new Chapter 2 and Chapter 3 text below, section by section. "
          "It is faster to build the new sections from the text here than to edit the old paragraphs in place.",
          "Delete every figure in Chapter 2 (old Figures 2.1, 2.2, 2.5, 2.6, 2.7, 2.8, 2.16, 2.18) and move the other ten to Chapter 3 under the new numbers in Part 5.",
          "Replace the equations with the numbering in Part 4. Each is a centred equation with its number at the right margin.",
          "Change \u201cSarker et al., 2019b\u201d to \u201cSarker et al., 2019\u201d everywhere, and the reference entry to \u201c(2019)\u201d. There is only one Sarker 2019 entry, so the \u201cb\u201d has nothing to pair with."):
    P(t, left=0.2)

# ---------------------------------------------------------------- chapter 1
H("1. Chapter 1: five edits", 1)
P("The rest of Chapter 1 is unchanged.", italic=True)
c1 = bf.SP
LABEL("EDIT", "1.1 Background, paragraph 6 (the paragraph beginning \u201cGenerally, automation tools await user configuration\u201d) \u2014 fix the FingerTip sentence. "
      "Replace \u201cthe best performing model achieved automation success in only 12.8% of instances, compared to 30.3% for humans\u201d with:", AMBER)
NEWTEXT("the best performing model identified the task a user intended in only 12.8% of cases, compared to 30.3% for human annotators")
P("Why: the paper reports success at predicting the user\u2019s intended task, not automation success. Chapter 2 (2.9) and the slides now say the same.", italic=True, size=9.5, left=0.3, color=GREY)
LABEL("EDIT", "1.2 Statement of the Problem, paragraph 2, last sentence. Replace \u201cThese have been designed using Unified Modelling Language (UML) diagrams and detailed algorithm descriptions incorporating static criteria.\u201d with:", AMBER)
NEWTEXT(bf.blocks["A-1.2-uml"])
P("Also delete the two paragraphs that sat between this paragraph and Table 1.1 (\u201cThe project has implemented this design\u2026\u201d and \u201cFor offline evaluation, simulated students\u2026\u201d). Their content is in 1.4.", left=0.3)
LABEL("EDIT", "1.3 Aim and Objectives \u2014 delete the requirements objective and number the objectives 1 to 5 as follows:", AMBER)
for t in ("To collect phone behaviour data from 15+ students for 6 weeks, with a consent toggle for each data type.",
          "To design the behaviour pattern analyser, behaviour analyser, automation policy, day scheduler and automation rules.",
          "To implement the design as a Kotlin Android application with a Supabase server.",
          "To perform offline evaluation of the behaviour analysers and automation policy.",
          "To evaluate the system with students through precision and recall, day scheduler error, automation acceptance, reversal and false automation, usability, executive function and missed appointments."):
    NEWTEXT(t)
LABEL("REWRITE", "1.4 Methodology \u2014 replace the whole paragraph with the text below, and move Table 1.1 (with its caption) from 1.2 to the end of 1.4. "
      "In Table 1.1 delete the row \u201cTo establish requirements\u201d and number the rows 1 to 5 (To gather data; To design the system; To implement the system; To conduct offline evaluation; To evaluate with students).", RED)
NEWTEXT(bf.blocks["A-1.4-methodology"])
LABEL("REWRITE", "1.7 Report Structure \u2014 replace the whole paragraph with:", RED)
NEWTEXT(bf.blocks["A-1.7-structure"])

# ---------------------------------------------------------------- chapters 2 and 3
def walk(plan, chapter_label):
    sec_label, count = "", 0
    for kind, v in plan:
        if kind == "chapter":
            H(f"{chapter_label}: {v[0].title()} \u2014 {v[1].title()}", 1)
            P("Chapter heading: two centred lines, \u201c%s\u201d then \u201c%s\u201d, on a new page." % (v[0], v[1]), left=0.2)
        elif kind in ("h1", "h2"):
            sec_label, count = v, 0
            H(v, 2 if kind == "h1" else 3)
            m = NUMRE.match(v)
            old = [r for r in rows if r["kind"] == "heading" and m and r["section"] == m.group(1)]
            if old and old[0]["text"].strip() != v:
                P(f"Heading changes. It reads \u201c{old[0]['text']}\u201d in the Google Doc now.", italic=True, size=9.5, left=0.2, color=AMBER)
        elif kind in ("b", "k"):
            count += 1
            text = bf.KEEP[v] if kind == "k" else bf.blocks[v]
            item(v, text, sec_label.split(" ")[0] if sec_label else "", count, keep=(kind == "k"))
        elif kind == "eq":
            P(f"Equation ({v}) goes here: {bf.EQ[v].replace('_{', '_').replace('}', '').replace('^{', '^')}", size=10, left=0.2, color=GREY)
        elif kind == "fig":
            P(f"Figure {v} goes here (file {bf.FIG[v][0]}). Caption: \u201cFigure {v}: {bf.FIG[v][1]}\u201d. Source line under it: \u201cSource: Author\u2019s own design.\u201d", size=10, left=0.2, color=GREY)
        elif kind == "tbl":
            s = next(x for x in bf.SYSTEMS if x[0] == v)
            LABEL("NEW TABLE", f"Table 2.{s[1]}: {s[2]} ({s[3]}) \u2014 two columns, six rows. Source line under it: \u201cSource: {s[4]}.\u201d", BLUE)
            for a, b in bf.system_rows(v):
                p = doc.add_paragraph()
                p.paragraph_format.left_indent = Inches(0.3)
                p.paragraph_format.space_after = Pt(3)
                r = p.add_run(a + ": ")
                r.bold = True
                r.font.size = Pt(10.5)
                p.add_run(b).font.size = Pt(10.5)
        elif kind == "cmp":
            LABEL("EDIT TABLE", "Table 2.10: Comparison of current and proposed systems (the old Table 2.2). Keep four columns. Keep only these nine rows, in this order. Source line: \u201cSource: Compiled by the author from the sources in the table.\u201d", AMBER)
            for row in bf.CMP_ROWS[1:]:
                P(" | ".join(row), size=10, left=0.3, after=2)


H("2. Chapter 2: Literature Review", 1)
P("Chapter 2 now reviews literature, systems and methods only. It has no figures. All text about the proposed system is in Chapter 3.", italic=True)
walk(bf.CH2, "Chapter 2")
H("3. Chapter 3: Research Methodology (new chapter)", 1)
P("Chapter 3 is new. Almost all of it is old Chapter 2 text, rewritten and joined up. Insert it after Chapter 2 and before the references.", italic=True)
walk(bf.CH3, "Chapter 3")

# ---------------------------------------------------------------- equations
H("4. Equations: old number to new number", 1)
P("Rebuild each as a centred equation with the number at the right margin. Cross-references in the new text already use the new numbers.", italic=True)


def norm_eq(t):
    t = re.sub(r"\(\d\.\d+\)\s*$", "", t)
    return re.sub(r"[^a-z0-9\u03b5\u03c6\u03bb\u0394]+", "", t.lower().replace("_{", "").replace("}", ""))


old_eqs = [(r["text"], norm_eq(r["text"]), re.search(r"\((\d\.\d+)\)\s*$", r["text"]).group(1)) for r in rows if r["kind"] == "eq"]
tbl = doc.add_table(rows=1, cols=3)
tbl.style = "Light Grid Accent 1"
for c, h in zip(tbl.rows[0].cells, ("New number", "Formula", "Old number in the Google Doc")):
    c.text = h
for num, f in bf.EQ.items():
    nf = norm_eq(f)
    best = max(old_eqs, key=lambda o: difflib.SequenceMatcher(None, o[1], nf).ratio(), default=None)
    sc = difflib.SequenceMatcher(None, best[1], nf).ratio() if best else 0
    cells = tbl.add_row().cells
    cells[0].text = f"({num})"
    cells[1].text = f.replace("_{", "_").replace("^{", "^").replace("}", "")
    cells[2].text = best[2] if best and sc > 0.6 else "new"

# ---------------------------------------------------------------- figures
H("5. Figures", 1)
P("Delete from Chapter 2: " + "; ".join(r["text"] for r in rows if r["kind"] == "caption" and r["text"].startswith("Figure") and
  any(r["text"].startswith(f"Figure {n}:") for n in ("2.1", "2.2", "2.5", "2.6", "2.7", "2.8", "2.16", "2.18"))) + ".")
P("Replace the other ten with the redrawn images in docs/dissertation/figures/ and the new numbers. Each caption sits under the image and is followed by the line \u201cSource: Author\u2019s own design.\u201d")
t2 = doc.add_table(rows=1, cols=3)
t2.style = "Light Grid Accent 1"
for c, h in zip(t2.rows[0].cells, ("New figure", "File", "Caption")):
    c.text = h
for n, (fn, cap) in bf.FIG.items():
    c = t2.add_row().cells
    c[0].text, c[1].text, c[2].text = f"Figure {n}", fn, cap

# ---------------------------------------------------------------- deletions
H("6. Old text that no longer appears anywhere", 1)
P("These old paragraphs have no counterpart in the new text. Delete them if they are still in the Google Doc after you have pasted the new sections.", italic=True)
unused = [r for r in body_rows if r["idx"] not in used and re.match(r"^2\.|^Levels", r["section"])]
for r in unused:
    P(f"{where(r)}", size=10, left=0.2, after=2)
P("Also delete the run-in labels \u201cDefinition.\u201d, \u201cHow it works and components.\u201d, \u201cApplication to this study.\u201d and \u201cEquations.\u201d, the empty sub-heading under 2.3, "
  "and all of old 2.3.1, 2.4.1, 2.5.1 to 2.5.2 \u201cOverview of\u2026\u201d wording (the sub-headings are now \u201c2.5.1 DBSCAN Clustering\u201d and so on, as listed above).", left=0.2)

# ---------------------------------------------------------------- references
H("7. Reference list", 1)
for t in ("Delete: G\u00f3is Mateus, B., & Martinez, M. (2019). An empirical study on quality of Android applications written in Kotlin. It is not cited anywhere in the report.",
          "Change: Sarker, I. H., Colman, A., & Han, J. (2019b) becomes (2019), as above.",
          "Keep: Li, T. J.-J., Azaria, A., & Myers, B. A. (2017) (SUGILITE). Chapter 1 still cites it in 1.1 and 1.2, so it must stay. It is no longer reviewed in 2.16 because the paper could not be opened. "
          "If you want it out of the report altogether, delete the two Chapter 1 sentences that cite it instead.",
          "Check: Alhasani & Orji is listed as 2025, volume 41, issue 1. Semantic Scholar says 2024. Please check the published volume.",
          "Check: Zhu et al. (2026). Chapter 1 and Chapter 2 now both say \u201c20 university students with ADHD\u201d. The old Chapter 2 said \u201cNigerian\u201d. Check the paper."):
    P(t, left=0.2)

# ---------------------------------------------------------------- points to check
H("8. Other changes and points to check", 1)
for t in ("Acronyms (department rule: spell out at first use). Already done in the shaded text above: 2.16 “Track Your Daily Routine (TYDR)”, Table 2.6 “hypertext markup language (HTML)”, Table 2.8 “graphical user interface (GUI)”. GPT-4 and UI-TARS are model names and stay as they are.",
          "2.8 Daily Planning: the sentence about Jeromela and Conlan (2023) is removed here because the same sentence is already in 2.10 (the paragraph marked KEEP). It would otherwise appear twice.",
          "2.2.4, 2.3, 2.8, 2.9, 2.16: sentences that described the proposed system were removed or made general. They are in Chapter 3.",
          "FingerTip 20K (2.9, 2.16 Table 2.8, Table 2.10, Chapter 1): the figures 12.8% and 30.3% are success at predicting the user\u2019s intended task, by the best generalist model and by 20 human annotators.",
          "Terms: Chapter 1 uses \u201cbehaviour pattern analyser\u201d and \u201cbehaviour analyser\u201d. Chapter 3 says once, in 3.3, that these are the routine learner (3.3.2) and the task learner (3.3.3). That pairing is my reading, so confirm it.",
          "Symbols: the simulator noise level is \u03b7. \u03b5 is used only for the DBSCAN radius.",
          "Chapter 1, 1.6, last sentence: \u201cEthics approval was sought in the first month (Hoda et al., 2018)\u201d cites a paper on agile development for an ethics statement. I have not changed it. You may want to move or remove the citation.",
          "Chapter 1, 1.3: the aim reads \u201cAndroid behaviour pattern aware automation system for students\u201d, while the title says \u201cRoutine-Aware Task Automation System for University Students\u201d. The department rules say the aim is the title turned into an aim. I have not changed it.",
          "StudentLife (2.12, 3.2.3, Table 2.3): the claim that the dataset has no Do Not Disturb settings rests on the paper not mentioning them. Check the downloaded dataset.",
          "Calendar entries (3.2.1): described as read only when calendar access is granted. They are not one of the four consent-toggle data types. Check against the app."):
    P(t, left=0.2)

doc.save(OUT)
print("saved", OUT)
print("unused old paragraphs:", len(unused))
