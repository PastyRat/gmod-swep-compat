"""The packager hard-links plain .gma Workshop items into GMod's cache/workshop (the only place the s&box mount reads)."""

import os
import sys
import tempfile
import unittest
from unittest import mock

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

import gmod_addons  # noqa: E402
from gmod_common import write_gma  # noqa: E402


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

    def test_update_replaces_our_old_link(self):
        """Steam puts a new file in the old one's place: the link still holds the old one."""
        with tempfile.TemporaryDirectory() as d, mock.patch.object(gmod_addons, "ensure_base"):
            gmod, ws, data = (os.path.join(d, n) for n in ("GarrysMod", "ws", "data"))
            cache = os.path.join(gmod, "garrysmod", "cache", "workshop")
            src, link = os.path.join(ws, "123", "x.gma"), os.path.join(cache, "123.gma")
            os.makedirs(cache)
            os.makedirs(os.path.dirname(src))

            def download(text, when):
                write_gma(src + ".new", "T", "", {"lua/autorun/a.lua": text})
                os.utime(src + ".new", (when, when))
                os.replace(src + ".new", src)

            def add():
                m = gmod_addons.add_addons(["123"], [ws], data, log=lambda *_: None, gmod_dir=gmod)
                return next(a for a in m["addons"] if a["id"] == "123")
            download(b"x = 1", 1000)
            entry = add()
            del entry["mount_stamp"]                   # as older pickers wrote it
            m = gmod_addons.load_manifest(data)
            m["addons"] = [entry if a["id"] == "123" else a for a in m["addons"]]
            gmod_addons.save_manifest(m, data)

            download(b"x = 22", 2000)
            self.assertFalse(os.path.samefile(link, src))
            with mock.patch.object(gmod_addons.os, "link", side_effect=OSError("no")):
                entry = add()                          # the link can't be made: the old one stays, and is known as ours
            self.assertTrue(os.path.exists(link))
            self.assertTrue(gmod_addons.stale_link(entry))
            entry = add()                              # nothing to translate, only the link to put right
            self.assertTrue(os.path.samefile(link, src))
            self.assertFalse(gmod_addons.stale_link(entry))
            self.assertEqual(os.listdir(cache), ["123.gma"])

            download(b"x = 333", 3000)                 # updated, but removed before that was applied
            gmod_addons.remove_addons(["123"], data, log=lambda *_: None)
            self.assertFalse(os.path.exists(link))
            self.assertTrue(os.path.exists(src))

    def test_file_gmod_put_in_place_of_our_link_is_kept(self):
        with tempfile.TemporaryDirectory() as d:
            src, link = os.path.join(d, "x.gma"), os.path.join(d, "garrysmod", "cache", "workshop", "123.gma")
            os.makedirs(os.path.dirname(link))
            for p, text in ((src, b"GMAD new"), (link, b"GMAD something else")):
                with open(p, "wb") as f:
                    f.write(text)
            entry = {"id": "123", "source": src, "mount_link": link, "mount_stamp": [4, 1000]}
            self.assertFalse(gmod_addons.stale_link(entry))
            gmod_addons.mount_link(entry, d, log=lambda *_: None)
            gmod_addons.unlink_mount(entry)
            with open(link, "rb") as f:
                self.assertEqual(f.read(), b"GMAD something else")

    def test_legacy_bin_is_left_alone(self):
        entry = {"id": "123", "source": "C:/x/123_legacy.bin"}
        gmod_addons.mount_link(entry, "C:/nowhere", log=lambda *_: None)
        self.assertNotIn("mount_link", entry)


if __name__ == "__main__":
    unittest.main()
