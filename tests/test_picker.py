"""Unit tests for what the picker does around the packager (no game needed): which folders it uses, addons that are
in two Steam libraries or fail, and its window. Everything happens in temporary folders."""
import os
import sys
import tempfile
import time
import tkinter
import unittest
from unittest import mock

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)

import gmod_addon_picker as picker  # noqa: E402
import gmod_addons as ga  # noqa: E402
import gmod_common as gc  # noqa: E402


def quiet(*_):
    pass


class TempCase(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.d = tmp.name

    def path(self, *parts):
        return os.path.join(self.d, *parts)

    def folder(self, *parts):
        os.makedirs(self.path(*parts), exist_ok=True)
        return self.path(*parts)

    def addon(self, workshop, wid, title="Addon", modified=1000):
        file = os.path.join(self.folder(workshop, wid), "a.gma")
        gc.write_gma(file, title, "", {"lua/autorun/a.lua": b"x = 1\n"})
        os.utime(file, (modified, modified))
        return file

    def patch(self, target, name, value):
        p = mock.patch.object(target, name, value)
        p.start()
        self.addCleanup(p.stop)


class SameAddonTwice(TempCase):
    def files(self):
        return list(ga.workshop_files([self.path("a"), self.path("b")]))

    def test_newest_wins(self):
        self.addon("a", "1", modified=1000)
        new = self.addon("b", "1", modified=2000)
        self.assertEqual(self.files(), [("1", new)])

    def test_first_folder_wins_a_tie(self):
        first = self.addon("a", "1")
        self.addon("b", "1")
        self.assertEqual(self.files(), [("1", first)])

    def test_unreadable_folder_is_skipped(self):
        self.addon("a", "1")
        good = self.addon("a", "2")
        real = os.listdir

        def listdir(p):
            if os.path.basename(p) == "1":
                raise PermissionError("no")
            return real(p)
        with mock.patch.object(ga.os, "listdir", listdir):
            self.assertEqual(self.files(), [("2", good)])


class SteamFolders(TempCase):
    def setUp(self):
        super().setUp()
        self.patch(gc, "STEAM_PATH_OVERRIDE", self.folder("one"))
        self.folder("one", "steamapps")
        with open(self.path("one", "steamapps", "libraryfolders.vdf"), "w", encoding="utf-8") as f:
            for lib in ("one", "two"):
                f.write('"path"\t\t"' + self.path(lib).replace("\\", "\\\\") + '"\n')
        env = mock.patch.dict(os.environ)
        env.start()
        self.addCleanup(env.stop)
        os.environ.pop("FACEPUNCH_ENGINE", None)

    def game(self, lib, name, app_id=None):
        """A game folder; with an app id, Steam has it installed there."""
        folder = self.folder(lib, "steamapps", "common", name)
        if app_id:
            with open(self.path(lib, "steamapps", f"appmanifest_{app_id}.acf"), "w", encoding="utf-8") as f:
                f.write(f'"AppState"\n{{\n\t"installdir"\t\t"{name}"\n}}\n')
        return folder

    def test_leftover_folder_in_the_first_library(self):
        self.game("one", "sbox")
        real = self.game("two", "sbox", "590830")
        self.assertEqual(gc.find_sbox_dir(), real)

    def test_leftover_environment_variable(self):
        os.environ["FACEPUNCH_ENGINE"] = self.game("one", "sbox")
        real = self.game("two", "sbox", "590830")
        self.assertEqual(gc.find_sbox_dir(), real)

    def test_environment_variable_wins_when_valid(self):
        self.game("two", "sbox", "590830")
        os.environ["FACEPUNCH_ENGINE"] = self.folder("built", "game")          # not in a Steam library
        self.assertEqual(gc.find_sbox_dir(), self.path("built", "game"))
        os.environ["FACEPUNCH_ENGINE"] = self.game("one", "sbox", "590830")
        self.assertEqual(gc.find_sbox_dir(), self.path("one", "steamapps", "common", "sbox"))

    def test_no_manifest_anywhere(self):
        self.assertIsNone(gc.find_sbox_dir())
        two = self.game("two", "sbox")
        self.assertEqual(gc.find_sbox_dir(), two)
        one = self.game("one", "sbox")
        self.assertEqual(gc.find_sbox_dir(), one)
        os.environ["FACEPUNCH_ENGINE"] = two
        self.assertEqual(gc.find_sbox_dir(), two)

    def test_gmods_own_workshop_folder_comes_first(self):
        gmod = self.game("two", "GarrysMod", "4000")
        dirs = [self.folder(lib, "steamapps", "workshop", "content", "4000") for lib in ("two", "one")]
        self.assertEqual(gc.find_paths({"gmod_dir": "", "workshop_dirs": []}), (gmod, dirs))

    def test_only_the_map_picker_is_told_about_its_button(self):
        for chosen in ("", self.path("nowhere")):
            settings = {"gmod_dir": chosen, "workshop_dirs": []}
            with self.assertRaisesRegex(RuntimeError, "Folders"):
                gc.find_paths(settings)
            with self.assertRaises(RuntimeError) as e:
                gc.find_paths(settings, folders_button=False)
            self.assertNotIn("Folders", str(e.exception))


class OneFails(TempCase):
    def setUp(self):
        super().setUp()
        for wid in "123":
            self.addon("w", wid)
        self.data = self.path("data")
        real = ga.package_addon

        def package(wid, *a, **k):
            if wid == "2":
                raise PermissionError("locked")
            return real(wid, *a, **k)
        self.patch(ga, "package_addon", package)

    def ids(self):
        return [a["id"] for a in ga.load_manifest(self.data)["addons"]]

    def test_the_others_go_on(self):
        failed, log = [], []
        ga.add_addons(["1", "2", "3", "4"], [self.path("w")], self.data, log=log.append, failed=failed)
        self.assertEqual((self.ids(), failed), (["1", "3"], ["2", "4"]))
        self.assertTrue(any("locked" in line for line in log))

    def test_raises_without_a_list(self):
        with self.assertRaises(PermissionError):
            ga.add_addons(["1", "2", "3"], [self.path("w")], self.data, log=quiet)

    def test_cancel_always_stops(self):
        with mock.patch.object(ga, "package_addon", side_effect=InterruptedError):
            with self.assertRaises(InterruptedError):
                ga.add_addons(["1"], [self.path("w")], self.data, log=quiet, failed=[])


class FailedUpdate(TempCase):
    """An update that can't be put in place leaves the installed version whole."""

    def setUp(self):
        super().setUp()
        self.out, self.new = self.folder("addons", "1"), self.folder("addons", "1.new")
        for folder, text in ((self.out, "old"), (self.new, "new")):
            for name in ("a.csx", "b.csx"):
                with open(os.path.join(folder, name), "w") as f:
                    f.write(text)

    def read(self):
        texts = []
        for name in sorted(os.listdir(self.out)):
            with open(os.path.join(self.out, name)) as f:
                texts.append(f.read())
        return texts

    def test_replaces(self):
        ga.put_in_place(self.new, self.out)
        self.assertEqual(self.read(), ["new", "new"])
        self.assertEqual(os.listdir(self.path("addons")), ["1"])

    @unittest.skipUnless(os.name == "nt", "an open file only blocks this on Windows")
    def test_open_file(self):
        with open(os.path.join(self.out, "b.csx")):
            with self.assertRaises(OSError):
                ga.put_in_place(self.new, self.out)
        self.assertEqual(self.read(), ["old", "old"])
        ga.put_in_place(self.new, self.out)
        self.assertEqual(self.read(), ["new", "new"])

    def test_new_folder_cannot_be_moved(self):
        real = os.replace

        def replace(a, b):
            if a == self.new:
                raise PermissionError("no")
            real(a, b)
        with mock.patch.object(ga.os, "replace", replace):
            with self.assertRaises(PermissionError):
                ga.put_in_place(self.new, self.out)
        self.assertEqual(self.read(), ["old", "old"])

    def test_after_a_run_that_was_stopped_half_way(self):
        os.replace(self.out, self.out + ".old")
        ga.put_in_place(self.new, self.out)
        self.assertEqual(self.read(), ["new", "new"])
        self.assertEqual(os.listdir(self.path("addons")), ["1"])


class Window(TempCase):
    def open(self):
        self.patch(picker, "find_paths", lambda **_: (None, [self.path("a"), self.path("b")]))
        self.patch(picker, "sandbox_data_dir", lambda *_: self.path("data"))
        return self.window()

    def window(self):
        try:
            app = picker.App()
        except tkinter.TclError as e:
            self.skipTest(f"no window: {e}")
        app.withdraw()
        self.addCleanup(app.destroy)
        self.wait(app)
        return app

    def wait(self, app):
        end = time.time() + 15
        while time.time() < end:
            app.update()
            if not app.busy and app.q.empty():
                return
            time.sleep(0.01)
        self.fail("the window stopped updating")

    def text(self, app):
        return app.log.get("1.0", "end")

    def test_same_addon_in_two_libraries_then_refresh(self):
        self.addon("a", "1")
        self.addon("b", "1")
        app = self.open()
        self.assertEqual(app.tree.get_children(), ("1",))
        self.assertIn(ga.root_dir(self.path("data")), self.text(app))
        self.assertIn(self.path("b"), self.text(app))
        self.addon("a", "2")
        app.refresh()
        self.wait(app)
        self.assertEqual(set(app.tree.get_children()), {"1", "2"})

    def test_installed_addon_without_a_download_stays_until_unticked(self):
        file = self.addon("a", "1")
        self.addon("a", "2")
        data = self.path("data")
        ga.add_addons(["1"], [self.path("a")], data, log=quiet)
        os.remove(file)                                # Steam is replacing it
        app = self.open()
        self.assertEqual(set(app.tree.get_children()), {"1", "2"})
        self.assertEqual(app.tree.set("1", "status"), "installed")
        self.assertIn("stay installed", self.text(app))
        app.toggle("2")
        app.apply()
        self.wait(app)
        self.assertEqual([a["id"] for a in ga.load_manifest(data)["addons"]], ["1", "2"])
        self.assertTrue(os.path.isdir(os.path.join(ga.root_dir(data), "addons", "1")))
        self.assertNotIn("addon(s) failed", self.text(app))
        app.toggle("1")
        app.apply()
        self.wait(app)
        self.assertEqual([a["id"] for a in ga.load_manifest(data)["addons"]], ["2"])
        self.assertEqual(app.tree.get_children(), ("2",))

    def test_says_when_the_environment_variable_is_not_used(self):
        self.patch(picker, "sandbox_data_dir", lambda sbox=None: os.path.join(sbox or self.path("real"), "data"))
        self.patch(picker, "find_paths", lambda **_: (None, []))
        with mock.patch.dict(os.environ, {"FACEPUNCH_ENGINE": self.path("left")}):
            app = self.window()
            self.assertIn("isn't used", self.text(app))
        with mock.patch.dict(os.environ, {"FACEPUNCH_ENGINE": self.path("real")}):
            self.assertNotIn("isn't used", self.text(self.window()))

    def test_title_shows_the_version(self):
        self.assertIn(ga.TRANSLATOR_VERSION, self.open().title())

    def test_an_error_does_not_stop_the_window(self):
        self.addon("a", "1")
        app = self.open()
        with mock.patch.object(app, "fill", side_effect=ValueError("broken row")):
            app.refresh()
            self.wait(app)
        self.assertIn("broken row", self.text(app))
        self.addon("a", "2")
        app.refresh()
        self.wait(app)
        self.assertEqual(set(app.tree.get_children()), {"1", "2"})

    def test_apply_removes_and_adds_around_a_failure(self):
        for wid in "123":
            self.addon("a", wid)
        ga.add_addons(["1"], [self.path("a")], self.path("data"), log=quiet)
        app = self.open()
        real = ga.package_addon

        def package(wid, *a, **k):
            if wid == "2":
                raise PermissionError("locked")
            return real(wid, *a, **k)
        self.patch(ga, "package_addon", package)
        for wid in "123":
            app.toggle(wid)
        app.apply()
        self.wait(app)
        self.assertEqual([a["id"] for a in ga.load_manifest(self.path("data"))["addons"]], ["3"])
        self.assertIn("Done, but 1 addon(s) failed: 2.", self.text(app))


if __name__ == "__main__":
    unittest.main()
