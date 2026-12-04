"""Compare a returned (humanized) chunk with the original chunk, paragraph by paragraph.

Usage: python check_humanized.py <n>
  original: docs/dissertation/humanizer/FYP_prose_<n>_of_*.txt
  returned: docs/dissertation/humanizer/returned/FYP_prose_<n>_of_*_final.txt

Reports, for each paragraph, anything in the original that is missing from the
returned text (citations, numbers, Section/Equation/Figure/Table references,
capitalised terms) and anything new that appears in the returned text.
"""
import glob
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
D = os.path.join(HERE, "..", "humanizer")


def paras(path):
    t = open(path, encoding="utf8").read().strip()
    return [p.strip() for p in re.split(r"\n\s*\n", t) if p.strip()]


def facts(p):
    cites = set(re.findall(r"[A-Z][A-Za-zÀ-ÿ\.\-' &]+?(?: et al\.)?,? \(?\d{4}[a-z]?\)?", p))
    cites = {re.sub(r"[()]", "", c).strip() for c in cites if re.search(r"\d{4}", c)}
    nums = set(re.findall(r"\d[\d,\.]*%?", p))
    nums = {n.rstrip(".,") for n in nums}
    refs = set(re.findall(r"(?:Section|Sections|Equation|Equations|Figure|Table)s? \d+(?:\.\d+)*(?: (?:to|and) \d+(?:\.\d+)*)?", p))
    caps = set(re.findall(r"\b[A-Z]{2,}[a-z]*\b|\bminPts\b", p))
    return cites, nums, refs, caps


def main():
    n = sys.argv[1]
    orig = glob.glob(os.path.join(D, f"FYP_prose_{n}_of_*.txt"))[0]
    ret = glob.glob(os.path.join(D, "returned", f"FYP_prose_{n}_of_*_final.txt"))[0]
    a, b = paras(orig), paras(ret)
    print(f"original {len(a)} paragraphs, returned {len(b)} paragraphs")
    if len(a) != len(b):
        print("PARAGRAPH COUNT DIFFERS: matching by position is not safe")
        return
    bad = 0
    for i, (x, y) in enumerate(zip(a, b), 1):
        fx, fy = facts(x), facts(y)
        names = ["citations", "numbers", "references", "capital terms"]
        for nm, sx, sy in zip(names, fx, fy):
            lost, new = sx - sy, sy - sx
            # ignore number formatting noise
            if nm == "numbers":
                lost = {v for v in lost if v.rstrip("0.") not in {w.rstrip("0.") for w in sy}}
                new = {v for v in new if v.rstrip("0.") not in {w.rstrip("0.") for w in sx}}
            if lost or new:
                bad += 1
                print(f"[{i}] {nm}: missing {sorted(lost)}  new {sorted(new)}")
    print("paragraphs with differences:", bad)


if __name__ == "__main__":
    main()
