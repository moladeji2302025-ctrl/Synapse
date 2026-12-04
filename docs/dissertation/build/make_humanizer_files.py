"""Split FYP_Report_changes_for_humanizing.txt into plain prose for a humanizer.

Writes, into docs/dissertation/humanizer/:
  FYP_prose_1_of_N.txt ...     paragraphs in order, blank line between, under LIMIT words each
  FYP_prose_order.txt          file, paragraph number, tag, words, first words (for matching back)

The objectives list (A-1.3) is left out on purpose: the supervisor asked for it to be precise.
Usage: python make_humanizer_files.py
"""
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, "..", "FYP_Report_changes_for_humanizing.txt")
OUT = os.path.join(HERE, "..", "humanizer")
SKIP = {"A-1.3-objectives"}
LIMIT = 2800  # words per file; the humanizer takes 3000


def part_of(line, current):
    m = re.match(r"PART ([A-F])\.", line)
    return m.group(1) if m else current


def main():
    lines = open(SRC, encoding="utf8").read().split("\n")
    blocks = []  # (tag, part, text)
    part, tag = None, None
    for ln in lines:
        part = part_of(ln, part)
        m = re.match(r"^\[([^\]]+)\]", ln)
        if m:
            tag = m.group(1)
        if part not in ("A", "B", "C", "D"):
            continue
        if "TEXT:" in ln:
            text = ln.split("TEXT:", 1)[1].strip()
            if text and tag and tag not in SKIP:
                blocks.append((tag, part, text))
    os.makedirs(OUT, exist_ok=True)
    for old in os.listdir(OUT):
        if old.startswith("FYP_prose"):
            os.remove(os.path.join(OUT, old))
    # chunks of under LIMIT words, cut only between paragraphs
    chunks, cur, cur_words = [], [], 0
    for blk in blocks:
        w = len(blk[2].split())
        if cur and cur_words + w > LIMIT:
            chunks.append(cur)
            cur, cur_words = [], 0
        cur.append(blk)
        cur_words += w
    if cur:
        chunks.append(cur)
    NL, TAB = chr(10), chr(9)
    with open(os.path.join(OUT, "FYP_prose_order.txt"), "w", encoding="utf8") as f:
        f.write(TAB.join(["file", "paragraph in file", "tag", "words", "first words"]) + NL)
        for ci, ch in enumerate(chunks, 1):
            name = f"FYP_prose_{ci}_of_{len(chunks)}.txt"
            body = (NL + NL).join(t for _, _, t in ch) + NL
            open(os.path.join(OUT, name), "w", encoding="utf8").write(body)
            for pi, (tag, part, t) in enumerate(ch, 1):
                row = [str(ci), str(pi), tag, str(len(t.split())), " ".join(t.split()[:8])]
                f.write(TAB.join(row) + NL)
            print(name, len(ch), "paragraphs,", sum(len(t.split()) for _, _, t in ch), "words")


if __name__ == "__main__":
    main()
