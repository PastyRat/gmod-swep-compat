"""The engine only compiles a switch whose labels are literals, so the runtime writes "case 204 /*EntIsValid*/:".
These tests keep each number and the constant it is named after together."""

import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent / "sbox" / "gmod_compat" / "Assets" / "gmodcompat"
LABEL = re.compile(r"\b(\d+) /\*([A-Za-z_]\w*)\*/")
CONST = re.compile(r"\bconst int ([^;]+);")
PAIR = re.compile(r"\b([A-Za-z_]\w*)\s*=\s*(\d+)")


class LiteralIds(unittest.TestCase):
    def test_literals_match_their_constants(self):
        checked = 0
        for path in sorted(ROOT.rglob("*.csx")):
            text = path.read_text(encoding="utf-8")
            consts = {name: int(value) for block in CONST.findall(text) for name, value in PAIR.findall(block)}
            for number, name in LABEL.findall(text):
                if name not in consts:
                    continue
                checked += 1
                self.assertEqual(int(number), consts[name], f"{path.name}: {number} /*{name}*/")
        self.assertGreater(checked, 300)

    def test_every_named_literal_has_a_constant(self):
        for path in sorted(ROOT.rglob("*.csx")):
            text = path.read_text(encoding="utf-8")
            names = {name for block in CONST.findall(text) for name, _ in PAIR.findall(block)}
            unknown = {n for _, n in LABEL.findall(text)} - names
            self.assertEqual(unknown, set(), path.name)


if __name__ == "__main__":
    unittest.main()
