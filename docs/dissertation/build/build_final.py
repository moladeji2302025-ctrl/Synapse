"""Builds the final project report (Chapters 1 to 3, references) as a Word document.

Run with a Python that has python-docx, lxml, PyMuPDF and Pillow:
    py -3 build_final.py [out.docx]

Sources
  - ../FYP_Report_Ch1_supervisor_edits.docx  title page, Chapter 1, the unchanged Chapter 2
    paragraphs, Table 1.1 and the reference list
  - ../humanizer/returned/final_blocks.json   every humanized paragraph, by tag
  - ../FYP_Report_changes_for_humanizing.txt  per-system table rows and Table 2.10
  - ../figures/*.png                          the ten Chapter 3 figures

Two passes: the first render gives the page of every heading, the second fills the table of
contents. Consecutive paragraphs inside one section are joined so that each prints at 8 to 9 lines,
as the department requires (README.md). Nothing is reworded by the joining.
"""
import copy
import json
import math
import os
import re
import subprocess
import sys

import docx
import fitz
from docx import Document
from docx.enum.section import WD_SECTION
from docx.enum.text import WD_ALIGN_PARAGRAPH, WD_TAB_ALIGNMENT, WD_TAB_LEADER
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.shared import Inches, Pt, Twips

HERE = os.path.dirname(os.path.abspath(__file__))
DISS = os.path.abspath(os.path.join(HERE, ".."))
SRC = os.path.join(DISS, "FYP_Report_Ch1_supervisor_edits.docx")
BLOCKS = os.path.join(DISS, "humanizer", "returned", "final_blocks.json")
NOTES = os.path.join(DISS, "FYP_Report_changes_for_humanizing.txt")
FIGS = os.path.join(DISS, "figures")
OUT = os.path.abspath(sys.argv[1]) if len(sys.argv) > 1 else os.path.join(DISS, "FYP_Report_Chapters_1-3.docx")
SOFFICE = "C:/Program Files/LibreOffice/program/soffice.exe"
FONT = "Times New Roman"
TOTAL_W = 9026  # text width in twips (A4, 2.54 cm margins)

src = Document(SRC)
SP = src.paragraphs
blocks = json.load(open(BLOCKS, encoding="utf8"))
notes = open(NOTES, encoding="utf8").read()

# ---------------------------------------------------------------- text fixes
def fix(t):
    t = t.replace("2019b", "2019")  # only one Sarker et al. 2019 entry exists, so no suffix
    return t.replace("\u2019", "\u2019")


for k in blocks:
    blocks[k] = fix(blocks[k])
# 2.8: the Jeromela and Conlan sentence is already in 2.10 (kept paragraph), so it is not repeated
blocks["2.8-a"] = re.sub(r" An expert discussion explored how suggestions.*$", "", blocks["2.8-a"])

# acronyms spelled out at first use (law of first mention)
for _k, _a, _b in (("2.16-intro", "such as TYDR,", "such as Track Your Daily Routine (TYDR),"),
                   ("D-AD-methods", "simplified HTML form", "simplified hypertext markup language (HTML) form"),
                   ("D-FT-methods", "agents built for GUI control", "agents built for graphical user interface (GUI) control")):
    assert _a in blocks[_k], _k
    blocks[_k] = blocks[_k].replace(_a, _b)

KEEP = {k: fix(SP[i].text.strip()) for k, i in
        {"2.2.1-a": 99, "2.2.1-b": 100, "2.2.2-a": 105, "2.2.2-b": 106, "2.2.3-a": 108, "2.10-a": 204}.items()}

# ---------------------------------------------------------------- notes: tables
def d_field(tag):
    m = re.search(r"^\[%s\]\s*(?:TEXT:\s*)?(.+)$" % re.escape(tag), notes, re.M)
    return m.group(1).strip()


SYSTEMS = [  # key, table number, name, citation in caption, source line
    ("TYDR", 1, "TYDR", "Beierle et al., 2018", "Beierle et al. (2018)"),
    ("RM", 2, "RecencyMiner", "Sarker et al., 2019", "Sarker et al. (2019)"),
    ("SL", 3, "StudentLife", "Wang et al., 2014", "Wang et al. (2014)"),
    ("RMK", 4, "RoutineMaker", "Antila et al., 2012", "Antila et al. (2012)"),
    ("LAT", 5, "laTAPE", "Deng et al., 2024", "Deng et al. (2024)"),
    ("AD", 6, "AutoDroid", "Wen et al., 2024", "Wen et al. (2024)"),
    ("AA", 7, "AppAgent", "C. Zhang et al., 2025", "C. Zhang et al. (2025)"),
    ("FT", 8, "FingerTip 20K", "Yang et al., 2026", "Yang et al. (2026)"),
    ("SO", 9, "SortOut", "Alhasani & Orji, 2025", "Alhasani and Orji (2025)"),
]


def system_rows(key):
    rows = [("Authors and year", fix(d_field(f"D-{key}-authors")))]
    for label, f in (("Problem", "problem"), ("Aim", "aim"), ("Methods", "methods"),
                     ("Results", "results"), ("Limitations", "limitations")):
        rows.append((label, fix(blocks[f"D-{key}-{f}"])))
    return rows


CMP_ROWS = [["System", "Function", "Aspect(s) which the proposed system adds", "Reference"]]
for m in re.finditer(r"^\[D-T-[A-Z]+\]\s*(.+)$", notes, re.M):
    CMP_ROWS.append([fix(c.strip()) for c in m.group(1).split("|")])

# ---------------------------------------------------------------- equations
EQ = {
    "2.1": "N_{ε}(p) = { q ∈ D : d(p, q) ≤ ε }",
    "2.2": "p is a core point if and only if |N_{ε}(p)| ≥ minPts",
    "2.3": "d = 2R · arcsin √( sin^{2}(Δφ ÷ 2) + cos φ_{1} · cos φ_{2} · sin^{2}(Δλ ÷ 2) )",
    "2.4": "inside(x_{t}) if and only if d(x_{t}, c) ≤ r",
    "2.5": "Δt = t_{detect} − t_{arrival}",
    "2.6": "support(A → B) = count(A and B) ÷ N",
    "2.7": "confidence(A → B) = count(A and B) ÷ count(A)",
    "2.8": "consistency(slot, activity) = weeks with the activity in the slot ÷ weeks the slot was observed",
    "2.9": "w(a) = 0.5^{a ÷ h}, where a is the age of the record in weeks and h is the half-life in weeks",
    "2.10": "support_{w}(A → B) = Σ w_{i} over records containing A and B ÷ Σ w_{i} over all records",
    "2.11": "fire(r, t) = c_{1}(t) AND c_{2}(t) AND … AND c_{k}(t)",
    "2.12": "p = (k + 1) ÷ (k + m + 2) = (k + 1) ÷ (n + 2)",
    "2.13": "precision = TP ÷ (TP + FP)",
    "2.14": "recall = TP ÷ (TP + FN)",
    "2.15": "F1 = 2 · precision · recall ÷ (precision + recall)",
    "2.16": "visible(row, u) if and only if row.user_id = u",
    "2.17": "SUS = 2.5 × [ Σ_{odd i} (x_{i} − 1) + Σ_{even i} (5 − x_{i}) ]",
    "2.18": "ADEXI total = x_{1} + x_{2} + … + x_{14}",
    "3.1": "duration = t_{close} − t_{open}",
    "3.2": "Δt = t_{action} − t_{arrival}",
    "3.3": "r = (s, a),    s = (weekday, hour, place)",
    "3.4": "task: (place, weekday, time bucket, calendar state) → action",
    "3.5": "error = (1 ÷ n) × ( |p_{1} − a_{1}| + |p_{2} − a_{2}| + … + |p_{n} − a_{n}| )",
    "3.6": "coverage = actual day time covered by the plan ÷ total actual day time",
    "3.7": "ask first → always if and only if p ≥ 0.85 and n ≥ 6",
    "3.8": "latency = t_{action} − t_{condition}",
    "3.9": "false trigger rate = false triggers ÷ all triggers",
    "3.10": "cancellation rate = cancelled actions ÷ announced actions",
    "3.11": "change = total_{end} − total_{start}",
}

FIG = {
    "3.1": ("fig_collection.png", "Collection of activity data on the phone, with consent and filtering before upload"),
    "3.2": ("fig_privacy_flow.png", "Data flow with consent, on-device filtering and row-level security"),
    "3.3": ("fig_six_week_study.png", "Observation and intervention across the six-week study"),
    "3.4": ("fig_task_discovery.png", "Discovering tasks from manual changes and calendar entries"),
    "3.5": ("fig_daily_plan.png", "Building the daily plan from calendar entries and learned routines"),
    "3.6": ("fig_levels.png", "Levels of automation and the rules for moving between them"),
    "3.7": ("fig_rule_engine.png", "Architecture of the condition-action rule engine"),
    "3.8": ("fig_alert_sequence.png", "Sequence from a met condition to a logged action"),
    "3.9": ("fig_architecture.png", "Architecture of the proposed system"),
    "3.10": ("fig_offline_evaluation.png", "Offline evaluation with simulated students and a public dataset"),
}

# ---------------------------------------------------------------- document plan
B = lambda t: ("b", t)           # humanized block
K = lambda t: ("k", t)           # unchanged paragraph from the Google Doc version
E = lambda n: ("eq", n)
F = lambda n: ("fig", n)
H1 = lambda t: ("h1", t)
H2 = lambda t: ("h2", t)
CH = lambda a, b: ("chapter", [a, b])

CH2 = [
    CH("CHAPTER TWO", "LITERATURE REVIEW"),
    H1("2.1 Preamble"), B("2.1-a"),
    H1("2.2 Students\u2019 Executive Function"), B("2.2-intro"),
    H2("2.2.1 Executive Function and Prospective Memory"), K("2.2.1-a"), K("2.2.1-b"), B("2.2.1-c"),
    H2("2.2.2 Factors that Weaken Executive Function"), K("2.2.2-a"), K("2.2.2-b"),
    H2("2.2.3 Existing Support for Students with Executive Function Difficulties"), K("2.2.3-a"),
    H2("2.2.4 Cognitive Offloading"), B("2.2.4-a"), B("2.2.4-b"), B("2.2.4-c"),
    H1("2.3 Routines and Habits"), B("2.3-a"), B("2.3-b"), B("2.3-c"),
    H1("2.4 Collecting Activity Data on Android"), B("2.4-a"), B("2.4-b"), B("2.4-c"),
    H1("2.5 Location and Places"), B("2.5-a"),
    H2("2.5.1 DBSCAN Clustering"), B("2.5.1-a"), B("2.5.1-b"), E("2.1"), E("2.2"), E("2.3"),
    H2("2.5.2 Arrival Detection"), B("2.5.2-a"), B("2.5.2-b"), E("2.4"), E("2.5"),
    H1("2.6 Learning Routines from Data"), B("2.6-a"),
    H2("2.6.1 Association Rules"), B("2.6.1-a"), B("2.6.1-b"), E("2.6"), E("2.7"),
    H2("2.6.2 Periodic Pattern Mining"), B("2.6.2-a"), B("2.6.2-b"), E("2.8"),
    H2("2.6.3 Recency Weighting"), B("2.6.3-a"), B("2.6.3-b"), E("2.9"), E("2.10"),
    H1("2.7 Trigger-Action Rules"), B("2.7-a"), B("2.7-b"),
    H2("2.7.1 Condition-Action Rules"), B("2.7.1-a"), E("2.11"),
    H1("2.8 Daily Planning"), B("2.8-a"),
    H1("2.9 Task Automation"), B("2.9-a"),
    H1("2.10 Levels of Automation"), K("2.10-a"), B("2.10-b"),
    H2("2.10.1 Estimating Acceptance"), B("2.10.1-a"), B("2.10.1-b"), E("2.12"),
    H1("2.11 Alerts"), B("2.11-a"), B("2.11-b"),
    H1("2.12 Evaluation Data"), B("2.12-a"), B("2.12-b"),
    H2("2.12.1 Simulated Students and Evaluation Measures"), B("2.12.1-a"), B("2.12.1-b"), B("2.12.1-c"),
    E("2.13"), E("2.14"), E("2.15"),
    H1("2.13 Privacy, Consent and Data Security"), B("2.13-a"), B("2.13-b"),
    H2("2.13.1 Privacy by Design and Row-Level Security"), B("2.13.1-a"), B("2.13.1-b"), E("2.16"),
    H1("2.14 Evaluation and Acceptance"), B("2.14-a"), B("2.14-b"),
    H2("2.14.1 TAM and UTAUT"), B("2.14.1-a"), B("2.14.1-b"),
    H2("2.14.2 System Usability Scale"), B("2.14.2-a"), B("2.14.2-b"), E("2.17"),
    H2("2.14.3 Adult Executive Functioning Inventory"), B("2.14.3-a"), E("2.18"),
    H1("2.15 Agile Development"), B("2.15-a"),
    H1("2.16 Review of Existing Systems"), B("2.16-intro"),
] + [("tbl", s[0]) for s in SYSTEMS] + [
    B("2.16-comparison-intro"), ("cmp", None),
    H1("2.17 Gap Analysis"), B("2.17-a"),
]

CH3 = [
    CH("CHAPTER THREE", "RESEARCH METHODOLOGY"),
    H1("3.1 Introduction"), B("3.1-a"),
    H1("3.2 Objective 1: Collecting Phone Behaviour Data"), B("3.2-intro"),
    H2("3.2.1 Android Activity Data Collection"), B("3.2.1-a"), B("3.2.1-b"), B("3.2.1-c"), B("3.2.1-d"),
    F("3.1"), E("3.1"), B("3.2.1-e"), B("3.2.1-f"),
    H2("3.2.2 Consent, Privacy and Ethics"), B("3.2.2-a"), B("3.2.2-b"), F("3.2"), B("3.2.2-c"),
    H2("3.2.3 Public Dataset"), B("3.2.3-a"),
    H1("3.3 Objective 2: System Design"), B("3.3-intro"),
    H2("3.3.1 Places and Arrival"), B("3.3.1-a"), B("3.3.1-b"), B("3.3.1-c"), B("3.3.1-d"), E("3.2"),
    H2("3.3.2 Routine Learner"), B("3.3.2-a"), E("3.3"), B("3.3.2-b"), B("3.3.2-c"), B("3.3.2-d"), F("3.3"),
    H2("3.3.3 Task Learner"), B("3.3.3-a"), E("3.4"), B("3.3.3-b"), F("3.4"), B("3.3.3-c"),
    H2("3.3.4 Day Scheduler"), B("3.3.4-a"), F("3.5"), B("3.3.4-b"), B("3.3.4-c"), E("3.5"), E("3.6"),
    H2("3.3.5 Automation Policy"), B("3.3.5-a"), F("3.6"), B("3.3.5-b"), E("3.7"), B("3.3.5-c"), B("3.3.5-d"),
    H2("3.3.6 Rule Engine and Alerts"), B("3.3.6-a"), F("3.7"), B("3.3.6-b"), B("3.3.6-c"), F("3.8"),
    E("3.8"), E("3.9"), E("3.10"),
    H2("3.3.7 System Architecture"), B("3.3.7-a"), F("3.9"), B("3.3.7-b"),
    H1("3.4 Objective 3: Implementation"), B("3.4-a"),
    H1("3.5 Objective 4: Offline Evaluation"), B("3.5-a"), F("3.10"), B("3.5-b"),
    H1("3.6 Objective 5: Evaluation with Students"), B("3.6-a"), B("3.6-b"), E("3.11"),
]

# ---------------------------------------------------------------- rich text
SUBSUP = re.compile(r"([_^])\{([^}]*)\}")
BARE_SUB = re.compile(r"(?<=[A-Za-z])_([A-Za-z0-9]+)")


def pieces(text, bare=False):
    """Yield (text, 'sub'|'sup'|None). Markup _{..} and ^{..}; bare X_word subscripts in prose."""
    if bare:
        text = text.replace("c1 to ck", "c_{1} to c_{k}")
        text = BARE_SUB.sub(lambda m: "_{%s}" % m.group(1), text)
    pos = 0
    for m in SUBSUP.finditer(text):
        if m.start() > pos:
            yield text[pos:m.start()], None
        yield m.group(2), "sub" if m.group(1) == "_" else "sup"
        pos = m.end()
    if pos < len(text):
        yield text[pos:], None


def set_fonts(run):
    rpr = run._r.get_or_add_rPr()
    rf = rpr.find(qn("w:rFonts"))
    if rf is None:
        rf = OxmlElement("w:rFonts")
        rpr.insert(0, rf)
    for a in ("w:ascii", "w:hAnsi", "w:cs", "w:eastAsia"):
        rf.set(qn(a), FONT)


def add_run(p, text, size=None, bold=None, italic=None, kind=None):
    r = p.add_run(text)
    set_fonts(r)
    if size:
        r.font.size = Pt(size)
    if bold is not None:
        r.font.bold = bold
    if italic is not None:
        r.font.italic = italic
    if kind == "sub":
        r.font.subscript = True
    elif kind == "sup":
        r.font.superscript = True
    return r


def add_rich(p, text, size=None, bold=None, bare=False):
    for t, kind in pieces(text, bare):
        add_run(p, t, size, bold, False, kind)


def fmt(p, align=None, line=None, before=0, after=0, keep_next=False, left=None, hanging=None, first=None, keep_lines=False):
    pf = p.paragraph_format
    if align is not None:
        p.alignment = align
    pf.space_before, pf.space_after = Twips(before), Twips(after)
    if line:
        pf.line_spacing = line / 240
    pf.keep_with_next = keep_next
    pf.keep_together = keep_lines
    if left is not None:
        pf.left_indent = Twips(left)
    if hanging:
        pf.first_line_indent = Twips(-hanging)
    if first:
        pf.first_line_indent = Twips(first)
    return p


# ---------------------------------------------------------------- docx helpers
def style_table(tbl, widths, border=True):
    """Rebuild tblPr in schema order, set widths and the grid."""
    tblPr = tbl._tbl.tblPr
    keep = [e for e in tblPr if e.tag == qn("w:tblStyle")]
    for e in list(tblPr):
        tblPr.remove(e)
    for e in keep:
        tblPr.append(e)
    w = OxmlElement("w:tblW")
    w.set(qn("w:w"), str(sum(widths)))
    w.set(qn("w:type"), "dxa")
    tblPr.append(w)
    b = OxmlElement("w:tblBorders")
    for side in ("top", "left", "bottom", "right", "insideH", "insideV"):
        e = OxmlElement(f"w:{side}")
        e.set(qn("w:val"), "single" if border else "nil")
        e.set(qn("w:sz"), "4")
        e.set(qn("w:space"), "0")
        e.set(qn("w:color"), "000000")
        b.append(e)
    tblPr.append(b)
    lay = OxmlElement("w:tblLayout")
    lay.set(qn("w:type"), "fixed")
    tblPr.append(lay)
    look = OxmlElement("w:tblLook")
    look.set(qn("w:val"), "0000")
    tblPr.append(look)
    for gc, wd in zip(tbl._tbl.tblGrid.findall(qn("w:gridCol")), widths):
        gc.set(qn("w:w"), str(wd))
    for row in tbl.rows:
        for c, wd in zip(row.cells, widths):
            c.width = Twips(wd)


def prep_cell(cell, fill=None, top=40, bottom=40, left=80, right=80):
    tcPr = cell._tc.get_or_add_tcPr()
    if fill:
        sh = OxmlElement("w:shd")
        sh.set(qn("w:val"), "clear")
        sh.set(qn("w:color"), "auto")
        sh.set(qn("w:fill"), fill)
        tcPr.append(sh)
    m = OxmlElement("w:tcMar")
    for side, v in (("top", top), ("left", left), ("bottom", bottom), ("right", right)):
        e = OxmlElement(f"w:{side}")
        e.set(qn("w:w"), str(v))
        e.set(qn("w:type"), "dxa")
        m.append(e)
    tcPr.append(m)


def row_props(row, header=False):
    trPr = row._tr.get_or_add_trPr()
    cs = OxmlElement("w:cantSplit")
    trPr.append(cs)
    if header:
        th = OxmlElement("w:tblHeader")
        trPr.append(th)


def cell_text(cell, text, size=10.5, bold=False, align=None):
    p = cell.paragraphs[0]
    fmt(p, align=align, line=240)
    add_rich(p, text, size=size, bold=bold)


# ---------------------------------------------------------------- build
class Report:
    def __init__(self, pages=None, merges=None):
        self.pages = pages or {}
        self.merges = merges or {}
        self.doc = Document()
        self.toc = []          # (level, text)
        self.paras = []        # (key, text) for body paragraphs, in order
        self.cur_para = {}
        self._setup()

    # -- setup
    def _setup(self):
        d = self.doc
        st = d.styles["Normal"]
        st.font.name = FONT
        st.font.size = Pt(12)
        rpr = st.element.get_or_add_rPr()
        rf = rpr.find(qn("w:rFonts"))
        for a in ("w:ascii", "w:hAnsi", "w:cs", "w:eastAsia"):
            rf.set(qn(a), FONT)
        for name, size in (("Heading 1", 14), ("Heading 2", 12)):
            s = d.styles[name]
            s.font.name = FONT
            s.font.size = Pt(size)
            s.font.bold = True
            s.font.italic = False
            s.font.color.rgb = docx.shared.RGBColor(0, 0, 0)
            r = s.element.get_or_add_rPr()
            f = r.find(qn("w:rFonts"))
            if f is None:
                f = OxmlElement("w:rFonts")
                r.insert(0, f)
            for a in ("w:ascii", "w:hAnsi", "w:cs", "w:eastAsia"):
                f.set(qn(a), FONT)
            for a in ("w:asciiTheme", "w:hAnsiTheme", "w:cstheme", "w:eastAsiaTheme"):
                if f.get(qn(a)) is not None:
                    del f.attrib[qn(a)]
        sec = d.sections[0]
        self._page(sec)
        core = d.core_properties
        core.author = "Mofeoluwa Oluwaseyi Oladeji"
        core.title = "Design and Implementation of an Android Routine-Aware Task Automation System for University Students"

    @staticmethod
    def _page(sec):
        sec.page_width, sec.page_height = Twips(11906), Twips(16838)
        sec.left_margin = sec.right_margin = sec.top_margin = sec.bottom_margin = Twips(1440)
        sec.header_distance = sec.footer_distance = Twips(708)

    def _pgnum(self, sec, fmt_="decimal", start=1):
        sectPr = sec._sectPr
        for e in sectPr.findall(qn("w:pgNumType")):
            sectPr.remove(e)
        e = OxmlElement("w:pgNumType")
        e.set(qn("w:fmt"), fmt_)
        e.set(qn("w:start"), str(start))
        sectPr.append(e)

    def _footer(self, sec):
        sec.footer.is_linked_to_previous = False
        p = sec.footer.paragraphs[0]
        fmt(p, align=WD_ALIGN_PARAGRAPH.CENTER)
        for kind, txt in (("begin", None), (None, " PAGE "), ("end", None)):
            r = p.add_run()
            set_fonts(r)
            if kind:
                e = OxmlElement("w:fldChar")
                e.set(qn("w:fldCharType"), kind)
            else:
                e = OxmlElement("w:instrText")
                e.set(qn("xml:space"), "preserve")
                e.text = txt
            r._r.append(e)

    # -- front matter
    def title_page(self):
        d = self.doc
        for i in range(8):
            sp = SP[i]
            ppr = sp._p.pPr
            sp_el = ppr.find(qn("w:spacing")) if ppr is not None else None
            before = int(sp_el.get(qn("w:before"), 0)) if sp_el is not None else 0
            after = int(sp_el.get(qn("w:after"), 0)) if sp_el is not None else 0
            p = d.add_paragraph()
            fmt(p, align=WD_ALIGN_PARAGRAPH.CENTER, line=276, before=before, after=after)
            for r in sp.runs:
                if not r.text:
                    continue
                add_run(p, r.text, size=r.font.size.pt if r.font.size else 12, bold=bool(r.font.bold))
        d.add_section(WD_SECTION.NEW_PAGE)
        self._page(d.sections[-1])
        self._footer(d.sections[-1])
        self._pgnum(d.sections[-1], "lowerRoman", 1)

    def toc_page(self, entries):
        d = self.doc
        p = d.add_paragraph()
        fmt(p, align=WD_ALIGN_PARAGRAPH.CENTER, line=276, after=240)
        add_run(p, "TABLE OF CONTENTS", size=14, bold=True)
        for level, text, key in entries:
            p = d.add_paragraph()
            left = {0: 0, 1: 400, 2: 800}[level]
            fmt(p, line=300, before=120 if level == 0 else 0, after=40, left=left, keep_next=(level == 0 and key is None))
            if key is not None:
                p.paragraph_format.tab_stops.add_tab_stop(Twips(TOTAL_W), WD_TAB_ALIGNMENT.RIGHT, WD_TAB_LEADER.DOTS)
            add_run(p, text, size=12, bold=(level == 0))
            if key is not None:
                add_run(p, "\t" + str(self.pages.get(key, 0)), size=12, bold=(level == 0))
        d.add_section(WD_SECTION.NEW_PAGE)
        self._page(d.sections[-1])
        self._pgnum(d.sections[-1], "decimal", 1)

    # -- body pieces
    def chapter(self, lines):
        d = self.doc
        for i, l in enumerate(lines):
            p = d.add_paragraph()
            fmt(p, align=WD_ALIGN_PARAGRAPH.CENTER, line=276, after=240 if i == len(lines) - 1 else 0, keep_next=True)
            add_run(p, l, size=14, bold=True)
        self.toc.append((0, lines, "ch:" + lines[0]))

    def heading(self, level, text):
        p = self.doc.add_paragraph(style="Heading 1" if level == 1 else "Heading 2")
        fmt(p, line=360, before=240 if level == 1 else 180, after=120 if level == 1 else 80, keep_next=True)
        add_run(p, text, size=14 if level == 1 else 12, bold=True)
        self.toc.append((level, text, "h:" + text))

    def body(self, text, key):
        p = self.doc.add_paragraph()
        fmt(p, align=WD_ALIGN_PARAGRAPH.JUSTIFY, line=360, after=160)
        add_rich(p, text, bare=True)
        self.paras.append((key, text))

    def equation(self, num):
        d = self.doc
        t = d.add_table(rows=1, cols=3)
        style_table(t, [800, TOTAL_W - 1600, 800], border=False)
        row_props(t.rows[0])
        c = t.rows[0].cells
        p = c[1].paragraphs[0]
        fmt(p, align=WD_ALIGN_PARAGRAPH.CENTER, line=276, before=60, after=60)
        add_rich(p, EQ[num], size=12)
        p = c[2].paragraphs[0]
        fmt(p, align=WD_ALIGN_PARAGRAPH.RIGHT, line=276, before=60, after=60)
        add_run(p, f"({num})", size=12)
        c[0].paragraphs[0].paragraph_format.space_after = Pt(0)
        sp = d.add_paragraph()
        fmt(sp, line=120, after=0)

    def figure(self, num):
        fn, cap = FIG[num]
        d = self.doc
        path = os.path.join(FIGS, fn)
        from PIL import Image
        w, h = Image.open(path).size
        width = 6.1
        height = width * h / w
        if height > 5.3:
            width, height = 5.3 * w / h, 5.3
        p = d.add_paragraph()
        fmt(p, align=WD_ALIGN_PARAGRAPH.CENTER, line=240, before=120, after=60, keep_next=True)
        p.add_run().add_picture(path, width=Inches(width))
        p = d.add_paragraph()
        fmt(p, align=WD_ALIGN_PARAGRAPH.CENTER, line=276, after=0, keep_next=True)
        add_run(p, f"Figure {num}: {cap}", size=11, bold=True)
        p = d.add_paragraph()
        fmt(p, align=WD_ALIGN_PARAGRAPH.CENTER, line=276, after=200)
        add_run(p, "Source: Author\u2019s own design.", size=10)

    def caption(self, text):
        p = self.doc.add_paragraph()
        fmt(p, line=276, before=120, after=80, keep_next=True)
        add_run(p, text, size=12, bold=True)

    def source(self, text):
        p = self.doc.add_paragraph()
        fmt(p, line=276, before=60, after=200)
        add_run(p, text, size=10)

    def system_table(self, key):
        s = next(x for x in SYSTEMS if x[0] == key)
        _, n, name, cite, srcline = s
        rows = system_rows(key)
        self.caption(f"Table 2.{n}: {name} ({cite})")
        t = self.doc.add_table(rows=len(rows), cols=2)
        style_table(t, [1700, TOTAL_W - 1700])
        for r, (a, b) in zip(t.rows, rows):
            row_props(r)
            prep_cell(r.cells[0], "D9D9D9")
            prep_cell(r.cells[1])
            cell_text(r.cells[0], a, bold=True)
            cell_text(r.cells[1], b)
        self.source(f"Source: {srcline}.")

    def comparison_table(self):
        self.caption("Table 2.10: Comparison of current and proposed systems")
        rows = CMP_ROWS
        t = self.doc.add_table(rows=len(rows), cols=4)
        style_table(t, [1500, 2500, 3226, 1800])
        for ri, (r, vals) in enumerate(zip(t.rows, rows)):
            row_props(r, header=(ri == 0))
            for c, v in zip(r.cells, vals):
                prep_cell(c, "D9D9D9" if ri == 0 else None)
                cell_text(c, v, bold=(ri == 0))
        self.source("Source: Compiled by the author from the sources in the table.")

    def objectives_table(self):
        t0 = src.tables[0]
        rows = [[c.text.strip() for c in r.cells] for r in t0.rows]
        self.caption("Table 1.1: Objective, methodology and output")
        t = self.doc.add_table(rows=len(rows), cols=3)
        style_table(t, [2600, 3713, 2713])
        for ri, (r, vals) in enumerate(zip(t.rows, rows)):
            row_props(r, header=(ri == 0))
            for c, v in zip(r.cells, vals):
                prep_cell(c, "D9D9D9" if ri == 0 else None)
                cell_text(c, fix(v), bold=(ri == 0))
        sp = self.doc.add_paragraph()
        fmt(sp, line=240, after=120)

    # -- chapter 1
    def chapter1(self):
        self.chapter(["CHAPTER ONE", "INTRODUCTION"])
        sections = {61: "1.1 Background to the Study", 70: "1.2 Statement of the Problem", 73: "1.3 Aim and Objectives",
                    81: "1.4 Methodology", 85: "1.5 Significance of the Study", 88: "1.6 Scope of the Study",
                    91: "1.7 Report Structure"}
        i = 61
        while i <= 92:
            text = SP[i].text.strip()
            if i in sections:
                self.heading(1, text)
            elif i == 72:
                new = fix(text)
                a = new.index("These have been designed")
                self.body(new[:a] + blocks["A-1.2-uml"], f"ch1:{i}")
            elif i == 82:
                self.body(blocks["A-1.4-methodology"], f"ch1:{i}")
            elif i == 83:
                self.objectives_table()
            elif i == 84:
                pass
            elif i == 92:
                self.body(blocks["A-1.7-structure"], f"ch1:{i}")
            elif re.match(r"^\d\. ", text):
                p = self.doc.add_paragraph()
                fmt(p, line=360, after=80, left=720, hanging=360)
                add_rich(p, text)
            elif text == "The objectives are:":
                self.body(text, f"ch1:{i}")
            else:
                t = fix(text)
                if i == 67:  # FingerTip 20K reports intent prediction, not automation success
                    old = "the best performing model achieved automation success in only 12.8% of instances, compared to 30.3% for humans"
                    assert old in t
                    t = t.replace(old, "the best performing model identified the task a user intended in only 12.8% of cases, compared to 30.3% for human annotators")
                self.body(t, f"ch1:{i}")
            i += 1

    # -- chapters 2 and 3
    def plan(self, items):
        pending = []  # consecutive body paragraphs, to be merged
        def flush():
            if not pending:
                return
            groups = self.merges.get(pending[0][0])
            if groups is None:
                groups = [[k] for k, _ in pending]
            text = dict(pending)
            for g in groups:
                self.body(" ".join(text[k] for k in g), "|".join(g))
            pending.clear()

        for it in items:
            kind, v = it
            if kind in ("b", "k"):
                pending.append((v, KEEP[v] if kind == "k" else blocks[v]))
                continue
            flush()
            if kind == "chapter":
                self.chapter(v)
            elif kind == "h1":
                self.heading(1, v)
            elif kind == "h2":
                self.heading(2, v)
            elif kind == "eq":
                self.equation(v)
            elif kind == "fig":
                self.figure(v)
            elif kind == "tbl":
                self.system_table(v)
            elif kind == "cmp":
                self.comparison_table()
        flush()

    def references(self):
        d = self.doc
        p = d.add_paragraph()
        p.paragraph_format.page_break_before = True
        fmt(p, align=WD_ALIGN_PARAGRAPH.CENTER, line=276, after=240, keep_next=True)
        add_run(p, "REFERENCES", size=14, bold=True)
        self.toc.append((0, ["REFERENCES"], "ch:REFERENCES"))
        for i in range(285, 353):
            sp = SP[i]
            t = sp.text
            if t.startswith("Góis Mateus"):  # uncited; Li, Azaria & Myers (2017) stays because Chapter 1 cites it
                continue
            p = d.add_paragraph()
            fmt(p, align=WD_ALIGN_PARAGRAPH.LEFT, line=360, after=120, left=720, hanging=720)
            for r in sp.runs:
                if r.text:
                    add_run(p, fix(r.text), italic=bool(r.font.italic))

    def build(self):
        self.title_page()
        toc_slot = len(self.doc.element.body)  # TOC is inserted here later
        # body first, to know the headings; the TOC is built into its own document pass
        self._toc_marker = toc_slot
        return self


def toc_entries(rep):
    out = []
    for level, text, key in rep.toc:
        if level == 0:
            if len(text) == 2:
                out.append((0, text[0], None))
                out.append((0, text[1], key))
            else:
                out.append((0, text[0], key))
        else:
            out.append((level, text, key))
    return out


def make(pages, merges):
    # pass A collects the headings; pass B builds the real document with the table of contents
    probe = Report(pages, merges)
    probe.chapter1()
    probe.plan(CH2)
    probe.plan(CH3)
    probe.references()
    entries = toc_entries(probe)

    rep = Report(pages, merges)
    rep.title_page()
    rep.toc_page(entries)
    rep.toc = []
    rep.chapter1()
    rep.plan(CH2)
    rep.plan(CH3)
    rep.references()
    return rep, entries


# ---------------------------------------------------------------- measuring
def render(docx_path):
    outdir = os.path.dirname(docx_path)
    subprocess.run([SOFFICE, "--headless", "--convert-to", "pdf", "--outdir", outdir, docx_path],
                   check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    return docx_path[:-5] + ".pdf"


def norm(s):
    return re.sub(r"[^\w]+", " ", s, flags=re.U).strip().lower()


def pdf_info(pdf_path, entries):
    doc = fitz.open(pdf_path)
    texts = [doc[i].get_text() for i in range(len(doc))]
    start = next(i for i, t in enumerate(texts)
                 if "TABLE OF CONTENTS" not in t and "1.1 Background to the Study" in t)
    pages, cursor = {}, start
    for level, text, key in entries:
        if key is None:
            continue
        target = norm(text)
        for i in range(cursor, len(doc)):
            hit = (text in [l.strip() for l in texts[i].splitlines()]) if text.isupper() else (target in norm(texts[i]))
            if hit:
                pages[key] = i - start + 1
                cursor = i
                break
    # every printed line of the body, in reading order, footers left out
    flat = []
    for i in range(start, len(doc)):
        for b in doc[i].get_text("dict")["blocks"]:
            if b.get("type") != 0:
                continue
            for l in b["lines"]:
                if l["bbox"][1] > 770:
                    continue
                flat.append((norm("".join(sp["text"] for sp in l["spans"])), l["bbox"][0], l["bbox"][2]))
    return pages, flat, start, len(doc)


def display(text):
    return "".join(t for t, _ in pieces(text, True))


FRAC = {}


def line_counts(rep, flat):
    res, cursor = {}, 0
    for key, text in rep.paras:
        n = norm(display(text))
        found = None
        for idx in range(cursor, len(flat)):
            ln = flat[idx][0]
            if not ln or not n.startswith(ln) or len(ln.split()) < 2:
                continue
            acc, k = ln, idx + 1
            while len(acc) < len(n) and k < len(flat):
                nxt = flat[k][0]
                if not nxt:
                    k += 1
                    continue
                if n.startswith(acc + " " + nxt):
                    acc += " " + nxt
                    k += 1
                else:
                    break
            if len(acc) >= len(n) - 1:
                found = (idx, k)
                break
        if found:
            n_lines = found[1] - found[0]
            last = flat[found[1] - 1]
            frac = min(1.0, max(0.05, (last[2] - last[1]) / 451.0)) if n_lines > 1 else min(1.0, (last[2] - last[1]) / 451.0)
            res[key] = n_lines
            FRAC[key] = (n_lines - 1) + frac
            cursor = found[1]
        else:
            res[key] = None
    return res


def plan_merges(rep_counts, items):
    """Join consecutive paragraphs (same run, no equation, figure or heading between) so that
    as many groups as possible print at 8 to 9 lines. Dynamic programme over the run."""
    merges, run = {}, []

    def lines_of(key):
        if key in FRAC:
            return FRAC[key]
        txt = KEEP[key] if key in KEEP else blocks[key]
        return max(1.0, len(txt.split()) / 14)

    def total(keys):
        return math.ceil(sum(lines_of(k) for k in keys) - 0.02)

    def cost(keys):
        t = total(keys)
        return 0 if 8 <= t <= 9 else (8 - t if t < 8 else (t - 9) * 1.5)

    def close():
        if not run:
            return
        n = len(run)
        best = [(0, [])] + [None] * n
        for e in range(1, n + 1):
            for b in range(e):
                c = best[b][0] + cost(run[b:e]) + 0.01
                if best[e] is None or c < best[e][0]:
                    best[e] = (c, best[b][1] + [run[b:e]])
        merges[run[0]] = best[n][1]
        run.clear()

    for kind, v in items:
        if kind in ("b", "k"):
            run.append(v)
        else:
            close()
    close()
    return merges


def sentences_over(rep, limit=25):
    bad = []
    for key, text in rep.paras:
        s = re.sub(r"\b(et al|e\.g|i\.e|Fig|Eq|No)\.", r"\1<dot>", text)
        s = re.sub(r"\b([A-Z])\.", r"\1<dot>", s)
        s = re.sub(r"(\d)\.(\d)", r"\1<dot>\2", s)
        for sent in re.split(r"(?<=[.!?])\s+(?=[A-Z\u201c\"(])", s):
            n = len([w for w in sent.split() if re.search(r"\w", w)])
            if n > limit:
                bad.append((key, n, sent[:100]))
    return bad


if __name__ == "__main__":
    import tempfile
    tmp = tempfile.mkdtemp(prefix="fyp_build_")
    work = os.path.join(tmp, "pass.docx")
    # pass 1: every block its own paragraph, to measure printed lines
    rep, entries = make({}, None)
    rep.doc.save(work)
    pdf = render(work)
    pages, blocks_, start, npages = pdf_info(pdf, entries)
    counts = line_counts(rep, blocks_)
    merges = plan_merges(counts, CH2 + CH3)
    # pass 2: merged paragraphs, then fill the table of contents
    rep, entries = make({}, merges)
    rep.doc.save(work)
    pdf = render(work)
    pages, blocks_, start, npages = pdf_info(pdf, entries)
    rep, entries = make(pages, merges)
    rep.doc.save(OUT)
    pdf = render(OUT)
    pages2, blocks_, start, npages = pdf_info(pdf, entries)
    counts = line_counts(rep, blocks_)
    changed = {k: (pages.get(k), v) for k, v in pages2.items() if pages.get(k) != v}
    print("wrote", OUT, "| pages", npages, "| body starts at pdf page", start + 1)
    if changed:
        print("TOC page numbers moved after the fill-in:", changed)
        rep, entries = make(pages2, merges)
        rep.doc.save(OUT)
        pdf = render(OUT)
        pages3, blocks_, start, npages = pdf_info(pdf, entries)
        counts = line_counts(rep, blocks_)
        print("second fill-in stable:", pages3 == pages2)
    out = [(k, c) for k, c in counts.items() if c is not None and not (8 <= c <= 9)]
    print(f"{len(counts)} body paragraphs; outside 8-9 lines: {len(out)}")
    for k, c in out:
        print("  ", c, k)
    unmatched = [k for k, c in counts.items() if c is None]
    if unmatched:
        print("not located in PDF:", unmatched)
    json.dump({"merges": merges}, open(os.path.join(tmp, "merges.json"), "w"))
    over = sentences_over(rep)
    print(f"sentences over 25 words: {len(over)}")
    for k, n, s in over:
        print("  ", n, k, "|", s)
    print("pdf:", pdf)
