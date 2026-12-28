"""
GMod Addon Picker: choose which Garry's Mod Workshop addons with Lua code (weapons, entities,
tools, scripts) the "GMod Compat" addon for s&box Sandbox should load.

Ticking an addon and clicking Apply translates its Lua to C# and puts the result in Sandbox's data
folder; unticking removes it. Then, in Sandbox, spawn "GMod Compat Loader" (spawn menu > Entities >
GMod Compat) once per game and your addons start.

Models, materials and sounds come from s&box's own Garry's Mod mount, which only reads GMod's
garrysmod/cache/workshop folder: addons that aren't there get a hard link in it (gmod_addons.mount_link),
removed again with the addon. The Workshop folders are never changed.
"""

import os
import queue
import threading
import tkinter as tk
from tkinter import messagebox, ttk

import gmod_addons
from gmod_common import find_paths, sandbox_data_dir

TICK, UNTICK = "☑", "☐"


class App(tk.Tk):
    def __init__(self):
        super().__init__()
        self.title(f"GMod Addon Picker {gmod_addons.TRANSLATOR_VERSION} (for s&box Sandbox)")
        self.geometry("1000x560")
        self.q = queue.Queue()
        self.busy = False
        self.addons = []            # scanned: dicts from gmod_addons.scan_workshop
        self.installed = {}         # id -> manifest entry
        self.want = {}              # id -> bool, what the checkboxes say
        self.data_dir = None

        top = ttk.Frame(self, padding=8)
        top.pack(fill="x")
        ttk.Button(top, text="Refresh", command=self.refresh).pack(side="left")
        self.apply_btn = ttk.Button(top, text="Apply changes", command=self.apply)
        self.apply_btn.pack(side="left", padx=8)
        self.filter = tk.StringVar()
        self.filter.trace_add("write", lambda *_: self.fill())
        ttk.Label(top, text="Search:").pack(side="left", padx=(16, 4))
        ttk.Entry(top, textvariable=self.filter, width=30).pack(side="left")

        cols = ("on", "title", "id", "lua", "status", "notes")
        self.tree = ttk.Treeview(self, columns=cols, show="headings", selectmode="browse")
        for c, text, w in (("on", "", 34), ("title", "Addon", 330), ("id", "Workshop id", 100),
                           ("lua", "Lua files", 70), ("status", "Status", 130), ("notes", "Notes", 300)):
            self.tree.heading(c, text=text)
            self.tree.column(c, width=w, stretch=c in ("title", "notes"))
        self.tree.pack(fill="both", expand=True, padx=8)
        self.tree.bind("<Button-1>", self.click)
        self.tree.bind("<space>", self.space)

        self.log = tk.Text(self, height=8, state="disabled")
        self.log.pack(fill="x", padx=8, pady=8)
        self.after(100, self.poll)
        self.refresh()

    # --- background work -------------------------------------------------------------------

    def say(self, text):
        self.q.put(("log", text))

    def poll(self):
        try:
            while True:
                kind, payload = self.q.get_nowait()
                try:
                    self.handle(kind, payload)
                except Exception as e:                # an error here must not stop the window from updating
                    if kind != "log":
                        self.busy = False
                        self.say(f"Error: {type(e).__name__}: {e}")
        except queue.Empty:
            pass
        finally:
            self.after(100, self.poll)

    def handle(self, kind, payload):
        if kind == "log":
            self.log.configure(state="normal")
            self.log.insert("end", payload + "\n")
            self.log.see("end")
            self.log.configure(state="disabled")
        elif kind == "scanned":
            self.addons, self.installed = payload
            self.want = {a["id"]: a["id"] in self.installed and self.installed[a["id"]]["enabled"]
                         for a in self.addons}
            self.busy = False
            self.fill()
        elif kind == "done":
            self.busy = False
            self.refresh()

    def run_bg(self, fn):
        if self.busy:
            return
        self.busy = True
        threading.Thread(target=fn, daemon=True).start()

    def refresh(self):
        def work():
            try:
                _gmod, ws = find_paths(folders_button=False)
                self.data_dir = sandbox_data_dir()
                chosen = os.environ.get("FACEPUNCH_ENGINE")
                if chosen and os.path.normcase(os.path.normpath(sandbox_data_dir(chosen))) != os.path.normcase(os.path.normpath(self.data_dir)):
                    self.say(f"FACEPUNCH_ENGINE is set to {chosen}, but isn't used: Steam doesn't have s&box installed there.")
                self.say(f"Writing to: {gmod_addons.root_dir(self.data_dir)}")
                self.say("Reading your Workshop addons from: " + ("; ".join(ws) or "no Workshop folder found"))
                addons = gmod_addons.scan_workshop(ws)
                installed = {a["id"]: a for a in gmod_addons.load_manifest(self.data_dir)["addons"]
                             if a["id"] != gmod_addons.BASE_ID}
                self.say(f"{len(addons)} addons with Lua found.")
                # Installed addons whose download is gone or can't be read now (Steam may be replacing it): still
                # listed, so they stay installed until they are unticked.
                found = {a["id"] for a in addons}
                missing = [{"id": i, "title": e["title"], "path": None, "lua": len(e["files"]), "size": 0}
                           for i, e in installed.items() if i not in found]
                if missing:
                    self.say(f"{len(missing)} installed addon(s) have no readable download at the moment. They stay installed "
                             "unless you untick them: " + ", ".join(a["title"] for a in missing))
                addons += missing
                self.q.put(("scanned", (addons, installed)))
            except Exception as e:
                self.say(f"Error: {e}")
                self.q.put(("scanned", ([], {})))
        self.run_bg(work)

    def apply(self):
        todo_add = [a for a in self.addons if self.want.get(a["id"]) and not self.is_current(a)]
        todo_off = [i for i, e in self.installed.items() if not self.want.get(i, True)]
        if not todo_add and not todo_off:
            messagebox.showinfo("Nothing to do", "Tick the addons you want, then Apply.")
            return

        def work():
            try:
                gmod, ws = find_paths(folders_button=False)
                failed = []
                if todo_off:
                    gmod_addons.remove_addons(todo_off, self.data_dir, log=self.say)
                gmod_addons.add_addons([a["id"] for a in todo_add], ws, self.data_dir, log=self.say, gmod_dir=gmod,
                                       failed=failed)
                done = "Done" if not failed else f"Done, but {len(failed)} addon(s) failed: {', '.join(failed)}"
                self.say(f"{done}. In Sandbox, spawn 'GMod Compat Loader' (spawn menu > Entities).")
            except Exception as e:
                self.say(f"Error: {e}")
            self.q.put(("done", None))
        self.run_bg(work)

    # --- table -----------------------------------------------------------------------------

    def is_current(self, a):
        e = self.installed.get(a["id"])
        if not e or not e["enabled"]:
            return False
        return a["path"] is None or (gmod_addons.is_current(e, a["path"]) and not gmod_addons.stale_link(e))

    def status(self, a):
        e = self.installed.get(a["id"])
        on = self.want.get(a["id"], False)
        if e and not on:
            return "will be removed"
        if on and not self.is_current(a):
            return "will be added" if not e else "needs updating"
        return "installed" if e else ""

    def fill(self):
        self.tree.delete(*self.tree.get_children())
        needle = self.filter.get().lower().strip()
        for a in sorted(self.addons, key=lambda a: a["title"].lower()):
            if needle and needle not in a["title"].lower() and needle not in a["id"]:
                continue
            e = self.installed.get(a["id"])
            notes = ""
            if e:
                bits = []
                if e["errors"]:
                    bits.append(f"{len(e['errors'])} file(s) failed to translate")
                if e["warnings"]:
                    bits.append("uses " + ", ".join(e["warnings"]))
                if a["path"] is None:
                    bits.insert(0, "download not found, untick to remove")
                notes = "⚠ " + "; ".join(bits) if bits else "✓"
            self.tree.insert("", "end", iid=a["id"], values=(TICK if self.want.get(a["id"]) else UNTICK,
                             a["title"], a["id"], a["lua"], self.status(a), notes))

    def toggle(self, iid):
        self.want[iid] = not self.want.get(iid, False)
        self.tree.set(iid, "on", TICK if self.want[iid] else UNTICK)
        a = next(a for a in self.addons if a["id"] == iid)
        self.tree.set(iid, "status", self.status(a))

    def click(self, event):
        if self.tree.identify_region(event.x, event.y) == "cell" and self.tree.identify_column(event.x) == "#1":
            iid = self.tree.identify_row(event.y)
            if iid:
                self.toggle(iid)

    def space(self, _event):
        for iid in self.tree.selection():
            self.toggle(iid)


def main():
    App().mainloop()


if __name__ == "__main__":
    main()
