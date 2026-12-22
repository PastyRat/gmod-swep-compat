"""The packager hard-links plain .gma Workshop items into GMod's cache/workshop (the only place the s&box mount reads)."""

import os
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

import gmod_addons  # noqa: E402


class MountLinkTest(unittest.TestCase):
    def test_link_and_unlink(self):
        with tempfile.TemporaryDirectory() as d:
            gmod = os.path.join(d, "GarrysMod")
            cache = os.path.join(gmod, "garrysmod", "cache", "workshop")
            os.makedirs(cache)
            src = os.path.join(d, "x.gma")
            with open(src, "wb") as f:
                f.write(b"GMAD")
            entry = {"id": "123", "source": src}
            gmod_addons.mount_link(entry, gmod, log=lambda *_: None)
            link = os.path.join(cache, "123.gma")
            self.assertTrue(os.path.samefile(link, src))
            self.assertEqual(entry["mount_link"], link)
            gmod_addons.unlink_mount(entry)
            self.assertFalse(os.path.exists(link))
            self.assertTrue(os.path.exists(src))

    def test_never_touches_gmods_own_file(self):
        with tempfile.TemporaryDirectory() as d:
            gmod = os.path.join(d, "GarrysMod")
            cache = os.path.join(gmod, "garrysmod", "cache", "workshop")
            os.makedirs(cache)
            src = os.path.join(d, "x.gma")
            own = os.path.join(cache, "123.gma")
            for p in (src, own):
                with open(p, "wb") as f:
                    f.write(b"GMAD")
            entry = {"id": "123", "source": src}
            gmod_addons.mount_link(entry, gmod, log=lambda *_: None)
            self.assertNotIn("mount_link", entry)
            entry["mount_link"] = own
            gmod_addons.unlink_mount(entry)
            self.assertTrue(os.path.exists(own))

    def test_legacy_bin_is_left_alone(self):
        entry = {"id": "123", "source": "C:/x/123_legacy.bin"}
        gmod_addons.mount_link(entry, "C:/nowhere", log=lambda *_: None)
        self.assertNotIn("mount_link", entry)


if __name__ == "__main__":
    unittest.main()
