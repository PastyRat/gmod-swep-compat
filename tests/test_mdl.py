"""View-model sound events (gmod_mdl) and the streamed reading of old LZMA Workshop downloads."""

import lzma
import os
import struct
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

import gmod_common  # noqa: E402
from gmod_mdl import events_text, has_all_sequences, sequence_acts, sequence_sounds  # noqa: E402


def make_mdl(seq_label, events, fps=30.0, frames=91, version=49, act=""):
    """A minimal studiohdr with one animation and one sequence carrying the given (cycle, event, options)."""
    hdr = bytearray(408)
    hdr[0:4] = b"IDST"
    struct.pack_into("<i", hdr, 4, version)
    anim_at = len(hdr)
    anim = bytearray(100)
    struct.pack_into("<fii", anim, 8, fps, 0, frames)
    seq_at = anim_at + len(anim)
    seq = bytearray(212)
    events_at = 212
    ev_bytes = bytearray()
    for cycle, event, options in events:
        e = bytearray(80)
        struct.pack_into("<fii", e, 0, cycle, event, 0)
        e[12:12 + len(options)] = options.encode("latin-1")
        ev_bytes += e
    animlist_at = events_at + len(ev_bytes)
    label_at = animlist_at + 2
    struct.pack_into("<i", seq, 4, label_at)
    struct.pack_into("<ii", seq, 24, len(events), events_at)
    struct.pack_into("<i", seq, 60, animlist_at)
    act_at = label_at + len(seq_label) + 1
    struct.pack_into("<i", seq, 8, act_at)
    body = seq + ev_bytes + struct.pack("<h", 0) + seq_label.encode("latin-1") + b"\0" + act.encode("latin-1") + b"\0"
    struct.pack_into("<iiii", hdr, 180, 1, anim_at, 1, seq_at)
    return bytes(hdr + anim + body)


class MdlSoundsTest(unittest.TestCase):
    def test_reads_sound_events_and_duration(self):
        data = make_mdl("reload", [(0.1, 5004, "Weapon_X.Clipout"), (0.5, 32, "ignored"), (0.7, 5004, "Weapon_X.Clipin")])
        seqs = sequence_sounds(data)
        self.assertEqual(len(seqs), 1)
        label, duration, sounds = seqs[0]
        self.assertEqual(label, "reload")
        self.assertAlmostEqual(duration, 3.0, places=3)
        self.assertEqual([s for _, s in sounds], ["Weapon_X.Clipout", "Weapon_X.Clipin"])

    def test_sequence_acts(self):
        data = make_mdl("lookat01", [], act="ACT_VM_IDLE_LOWERED", frames=187)
        self.assertEqual([(l, a) for l, a, _ in sequence_acts(data)], [("lookat01", "ACT_VM_IDLE_LOWERED")])
        self.assertAlmostEqual(sequence_acts(data)[0][2], 6.2, places=3)
        self.assertEqual(sequence_acts(make_mdl("x", [])), [])
        text = events_text({}, {"models/v.mdl": [("LookAt01", "ACT_VM_IDLE_LOWERED", 6.2)]})
        self.assertEqual(text, "M\tmodels/v.mdl\nQ\tlookat01\tACT_VM_IDLE_LOWERED\t6.200\n")

    def test_complete_sequence_table(self):
        data = make_mdl("spin", [])
        self.assertEqual([(l, a) for l, a, _ in sequence_acts(data, every=True)], [("spin", "-")])
        self.assertTrue(has_all_sequences(data))
        more = bytearray(data)
        struct.pack_into("<i", more, 336, 1)               # an included model brings sequences we don't see
        self.assertFalse(has_all_sequences(bytes(more)))
        self.assertFalse(has_all_sequences(b"IDST"))
        text = events_text({}, {"models/v.mdl": [("Spin", "-", 1.0)]}, {"models/v.mdl"})
        self.assertEqual(text, "M\tmodels/v.mdl\nC\nQ\tspin\t-\t1.000\n")

    def test_bad_data_gives_nothing(self):
        self.assertEqual(sequence_sounds(b"nope"), [])
        self.assertEqual(sequence_sounds(b"IDST" + b"\xff" * 500), [])

    def test_events_text(self):
        text = events_text({"models/weapons/v_x.mdl": [("Reload", 3.0, [(0.1, "A.B"), (0.5, "bad;name")])], "models/empty.mdl": []})
        self.assertEqual(text, "M\tmodels/weapons/v_x.mdl\nS\treload\t3.000\t0.100=A.B\n")


class StreamedLegacyBinTest(unittest.TestCase):
    def test_wanted_file_beyond_first_chunk(self):
        # The first chunk ends long before the wanted file starts: offsets must stay absolute.
        filler = os.urandom(6 << 20)
        files = {"lua/a.lua": b"print(1)", "materials/big.vtf": filler, "models/weapons/v_x.mdl": b"IDST-model"}
        with tempfile.TemporaryDirectory() as d:
            gma = os.path.join(d, "a.gma")
            gmod_common.write_gma(gma, "t", "d", files)
            with open(gma, "rb") as f:
                raw = f.read()
            comp = lzma.LZMACompressor(format=lzma.FORMAT_ALONE)
            legacy = os.path.join(d, "a_legacy.bin")
            with open(legacy, "wb") as f:
                f.write(comp.compress(raw) + comp.flush())
            got = dict(gmod_common.iter_gma_files(legacy, lambda n: n.endswith((".lua", ".mdl"))))
        self.assertEqual(got["lua/a.lua"], b"print(1)")
        self.assertEqual(got["models/weapons/v_x.mdl"], b"IDST-model")


if __name__ == "__main__":
    unittest.main()
