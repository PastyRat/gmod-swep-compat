"""Unit tests for the addon packager (no game needed): file classification, packaging a fixture
addon into a temporary data folder, the index the loader reads."""
import os
import re
import sys
import tempfile
import unittest

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)

import gmod_addons as ga  # noqa: E402
from gmod_common import write_gma  # noqa: E402


class Classify(unittest.TestCase):
    def check(self, path, realm, run, kind):
        r, ru, _o, k = ga.classify(path)
        self.assertEqual((r, ru, k), (realm, run, kind), path)

    def test_autorun(self):
        self.check("lua/autorun/a.lua", "shared", True, "autorun")
        self.check("lua/autorun/server/a.lua", "server", True, "autorun")
        self.check("lua/autorun/client/a.lua", "client", True, "autorun")
        # GMod runs no other autorun folder, and nothing deeper
        self.check("lua/autorun/shared/a.lua", "shared", False, "library")
        self.check("lua/autorun/server/more/sv_a.lua", "server", False, "library")

    def test_weapon_layouts(self):
        self.check("lua/weapons/w.lua", "shared", True, "weapon")
        self.check("lua/weapons/w/init.lua", "server", True, "weapon")
        self.check("lua/weapons/w/cl_init.lua", "client", True, "weapon")
        self.check("lua/weapons/w/shared.lua", "shared", False, "weapon")
        self.check("lua/weapons/gmod_tool/stools/t.lua", "shared", True, "stool")

    def test_effects_are_client(self):
        self.check("lua/effects/e/init.lua", "client", True, "effect")

    def test_library(self):
        self.check("lua/libs/sv_x.lua", "server", False, "library")
        self.check("lua/libs/cl_x.lua", "client", False, "library")
        self.check("lua/libs/x.lua", "shared", False, "library")


class SpawnIcons(unittest.TestCase):
    def test_vmt_points_to_other_texture(self):
        vmt = b'"UnlitGeneric"\r\n{\r\n\t"$baseTexture" "VGUI\\entities\\acr"\r\n\t"$translucent" 1\r\n}'
        self.assertEqual(ga.spawn_icon("materials/VGUI/entities/m9k_acr.vmt", vmt),
                         ("m9k_acr", "materials/vgui/entities/acr.vtf"))
        self.assertEqual(ga.spawn_icon("materials/entities/x.vmt", b"UnlitGeneric {\n$basetexture materials/a/b.vtf\n}"),
                         ("x", "materials/a/b.vtf"))
        self.assertIsNone(ga.spawn_icon("materials/vgui/entities/x.vmt", b"UnlitGeneric {}"))
        self.assertIsNone(ga.spawn_icon("materials/models/x.vmt", vmt))


class ViewModels(unittest.TestCase):
    def test_named_in_lua(self):
        lua = b'SWEP.ViewModel = "models/weapons/Gun.mdl"\nSWEP.WorldModel = "models/weapons/w_gun.mdl"\nlocal t = { ViewModel = \'models\\\\b.mdl\' }'
        self.assertEqual(ga.view_models_named(lua), {"models/weapons/gun.mdl", "models/b.mdl"})


class HudMaterials(unittest.TestCase):
    def test_texture_and_flags(self):
        vmt = b'"UnlitTwoTexture"\r\n{\r\n\t"$baseTexture" "Scope\\dot"\r\n\t"$additive" "1"\r\n\t$vertexcolor 1\r\n}'
        self.assertEqual(ga.hud_material("materials/scope/Red_Dot.vmt", vmt), ("scope/red_dot", "materials/scope/dot.vtf", "va"))
        plain = b"UnlitGeneric {\n$basetexture scope/lens\n$translucent 1\n$additive 0\n}"
        self.assertEqual(ga.hud_material("materials/scope/lens.vmt", plain), ("scope/lens", "materials/scope/lens.vtf", ""))
        self.assertIsNone(ga.hud_material("materials/models/gun/body.vmt", vmt))
        self.assertIsNone(ga.hud_material("materials/scope/none.vmt", b"UnlitGeneric {}"))

    def test_glass(self):
        vmt = b'VertexLitGeneric\n{\n"$basetexture" "models/gun/Glass"\n"$translucent" 1\n"$basemapalphaenvmapmask" "1"\n}'
        self.assertEqual(ga.glass_material("materials/models/gun/lens.vmt", vmt), ("models/gun/lens", "materials/models/gun/glass.vtf", "g"))
        self.assertIsNone(ga.glass_material("materials/scope/lens.vmt", vmt))
        self.assertIsNone(ga.glass_material("materials/models/gun/lens.vmt", vmt.replace(b'"$translucent"', b'// "$translucent"')))
        self.assertIsNone(ga.glass_material("materials/models/gun/lens.vmt", vmt.replace(b'"$basemapalphaenvmapmask" "1"', b"")))

    def test_text(self):
        self.assertEqual(ga.materials_text({"b": ("materials/b.vtf", ""), "a": ("materials/a.vtf", "v")}),
                         "a\tmaterials/a.vtf\tv\nb\tmaterials/b.vtf\t\n")


class Package(unittest.TestCase):
    def test_shared_lua_runs_where_the_realms_own_file_is_missing(self):
        cases = {"both": (["init.lua", "cl_init.lua"], None), "none": ([], "shared"),
                 "client_only": (["cl_init.lua"], "server"), "server_only": (["init.lua"], "client")}
        for kind, folder in (("weapon", "weapons"), ("entity", "entities")):
            files = [{"lua": f"lua/{folder}/{name}/{file}", "kind": kind, "run": file != "shared.lua",
                      "realm": {"init.lua": "server", "cl_init.lua": "client"}.get(file, "shared")}
                     for name, (others, _) in cases.items() for file in others + ["shared.lua"]]
            files.append({"lua": f"lua/{folder}/none/parts/shared.lua", "kind": kind, "run": False, "realm": "shared"})
            before = {f["lua"]: dict(f) for f in files}
            ga.run_shared(files)
            for f in files:
                name = f["lua"].split("/")[2]
                if f["lua"].count("/") != 3 or not f["lua"].endswith("/shared.lua") or cases[name][1] is None:
                    self.assertEqual(f, before[f["lua"]])
                else:
                    self.assertEqual((f["run"], f["realm"]), (True, cases[name][1]), f["lua"])

    def test_package_and_index(self):
        with tempfile.TemporaryDirectory() as d:
            gma = os.path.join(d, "a.gma")
            write_gma(gma, "Test addon", "", {
                "lua/weapons/foo/shared.lua": b"x = 1\n",           # only shared.lua: it must run itself
                "lua/weapons/bar/init.lua": b"y = 2\n",
                "lua/weapons/bar/shared.lua": b"z = 3\n",           # no cl_init.lua: the client runs it
                "lua/autorun/bad.lua": b"if then end\n",
                "lua/autorun/!first+.lua": b"w = 4\n",
                "lua/autorun/co.lua": b"local c = coroutine.create(print)\n",
                "materials/x.vmt": b"",
            })
            entry = ga.package_addon("123", gma, d, log=lambda *_: None)
            by = {f["lua"]: f for f in entry["files"]}
            self.assertTrue(by["lua/weapons/foo/shared.lua"]["run"])
            self.assertEqual((by["lua/weapons/bar/shared.lua"]["run"], by["lua/weapons/bar/shared.lua"]["realm"]), (True, "client"))
            self.assertTrue(by["lua/weapons/bar/init.lua"]["run"])
            self.assertEqual([e["file"] for e in entry["errors"]], ["lua/autorun/bad.lua"])
            odd = by["lua/autorun/!first+.lua"]
            self.assertEqual((odd["run"], odd["csx"]), (True, "lua/autorun/_x21first_x2b.csx"))
            self.assertTrue(os.path.exists(os.path.join(ga.root_dir(d), "addons", "123", *odd["csx"].split("/"))))
            for bad in ("lua/../x.lua", "/lua/x.lua", "lua/a:b.lua", "lua/a\\b.lua", "lua/a\tb.lua"):
                self.assertIsNone(ga.safe_rel(bad))
            self.assertEqual(entry["warnings"], ["coroutines"])
            self.assertTrue(os.path.exists(os.path.join(ga.root_dir(d), "addons", "123", "lua", "weapons", "bar", "init.server.csx")))
            self.assertTrue(os.path.exists(os.path.join(ga.root_dir(d), "addons", "123", "lua", "weapons", "foo", "shared.csx")))

            m = {"addons": [entry]}
            ga.save_manifest(m, d)
            idx = open(os.path.join(ga.root_dir(d), "index.txt"), encoding="utf-8").read().splitlines()
            self.assertEqual(idx[0], "GMC1")
            self.assertEqual(idx[1], "A\t123\t1\tTest addon")
            self.assertTrue(all(len(l.split("\t")) == 9 for l in idx[2:]))
            self.assertTrue(ga.is_current(entry, gma))

            ga.remove_addons(["123"], d, log=lambda *_: None)
            self.assertFalse(os.path.exists(os.path.join(ga.root_dir(d), "addons", "123")))
            self.assertEqual(ga.load_manifest(d)["addons"], [])


class PickerNotice(unittest.TestCase):
    """The game reads each addon's picker version straight out of addons.json's text (loader/PickerNotice.csx)."""

    def test_layout_the_game_looks_for(self):
        with tempfile.TemporaryDirectory() as d:
            m = ga.load_manifest(d)
            m["addons"] = [{"id": "1", "title": 'x\n   "translator": "0.0.1"', "enabled": False, "translator": "0.1.4", "files": []}]
            ga.save_manifest(m, d)
            with open(os.path.join(ga.root_dir(d), "addons.json"), encoding="utf-8") as f:
                text = f.read()
        self.assertEqual(text.count('\n   "translator": "'), 1)
        self.assertLess(text.index('\n   "enabled": false'), text.index('\n   "translator": "0.1.4"'))

    def test_this_picker_is_new_enough(self):
        path = os.path.join(ROOT, "sbox", "gmod_compat", "Assets", "gmodcompat", "loader", "PickerNotice.csx")
        with open(path, encoding="utf-8") as f:
            needed = re.search(r'string Needed = "([\d.]+)"', f.read()).group(1)
        self.assertLessEqual([int(x) for x in needed.split(".")], [int(x) for x in ga.TRANSLATOR_VERSION.split(".")])


if __name__ == "__main__":
    unittest.main()
