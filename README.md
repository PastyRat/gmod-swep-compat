# GMod Compat for s&box Sandbox

Use your Garry's Mod Workshop weapons and entities in s&box Sandbox. You need two things: the Steam Workshop addon, and the picker, a small Windows program from this page that prepares the GMod addons you choose. **Subscribing on the Workshop alone is not enough.**

## How to install and use it

### Before you start
- Windows, with **s&box** and **Garry's Mod** installed through Steam on the same PC. Keep Garry's Mod installed: its files are read while you play.
- Python is only needed if you run the picker from the ZIP instead of the `.exe` (see step 3).

### 1. Get GMod Compat from the Steam Workshop
1. Open [GMod Compat on the Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3859265773) and click **Subscribe**.
2. Start s&box, go to **Sandbox > Addons** in the main menu and make sure GMod Compat is ticked.
3. Close s&box again.

### 2. Get the GMod addons you want
1. Subscribe to weapon addons on the **Garry's Mod** Workshop, as you would for GMod.
2. Start Garry's Mod once, wait until it has finished downloading and loading them, then close it.

### 3. Choose them in the picker
1. Open the picker in one of these two ways:
   - **The .exe (easiest, no Python needed):** download `gmod_addon_picker.exe` from the [Releases page](https://github.com/PastyRat/gmod-swep-compat/releases) and double-click it. The file isn't signed, so Windows may show a "Windows protected your PC" message: click **More info > Run anyway** if you trust it, or use the ZIP instead.
   - **The ZIP (runs the Python source):** install **Python 3.10 or newer** from [python.org](https://www.python.org/downloads/windows/) with **Add python.exe to PATH** ticked. On [this project's GitHub page](https://github.com/PastyRat/gmod-swep-compat), click **Code > Download ZIP** and extract the whole ZIP to a folder. Open that folder, click in the address bar, type `cmd` and press Enter. In the window that opens, run:
     ```
     python gmod_addon_picker.py
     ```
2. Click the box in front of each addon you want, then click **Apply changes**.
3. Wait until the log at the bottom says **Done**, then close the picker.

### 4. Play
1. Start s&box and host a **Sandbox** game.
2. Open the spawn menu, go to **Entities > GMod Compat** and spawn **GMod Compat Loader**. Do this **once in every new game**.
3. Give it a moment. Big collections can take 10-20 seconds or more, with a lower frame rate while they load.
4. Your weapons are in the spawn menu's **Weapons** tab under **GMod addons**, in one folder per addon. Entities are in the **Entities** tab.

### Adding, updating or removing addons later
Close s&box, run the picker, tick or untick addons and click **Apply changes**. If an addon says **needs updating** (after an addon update or a new picker version), **Apply changes** updates it. To get a new picker version, download the `.exe` or the ZIP again. An addon you unsubscribed from on the Workshop stays installed until you untick it.

### Playing with friends
Everyone needs GMod Compat from the Workshop. Only the host needs the picker, and only the host spawns the loader. To see the real gun models, a friend also needs Garry's Mod with the same addons; otherwise they see a similar Sandbox gun.

### If something doesn't work
| Problem | Try this |
|---|---|
| `python` is not recognized (ZIP only) | Install Python again with **Add python.exe to PATH** ticked, then open a new window. Or use the `.exe`, which doesn't need Python. |
| GMod Compat isn't in the spawn menu | Check that it is ticked under **Sandbox > Addons**, then host a new game. |
| There is no **GMod addons** section in the Weapons tab | Spawn **GMod Compat Loader** and wait for it to finish. |
| A new addon isn't there | Check that the picker shows it as **installed**, then restart s&box and spawn the loader. |
| The picker says **installed**, but nothing changes in the game | Look at the **Writing to:** line in the picker's log. It must be inside the s&box folder you play from (in Steam: right-click s&box > **Manage > Browse local files**). If it isn't, set the `FACEPUNCH_ENGINE` environment variable to the right folder and open the picker again. |
| Models are missing | Start Garry's Mod once, then restart s&box. If the picker's log said it could not link an addon, Garry's Mod and that addon are probably on different drives. |
| Purple and black textures | The addon probably uses content from another game, such as Counter-Strike: Source. |
| The picker can't find s&box | Set the `FACEPUNCH_ENGINE` environment variable to your s&box folder. |
| A weapon is broken | Look in `data\facepunch\sandbox\gmodcompat\report.txt` in your s&box folder. It lists errors and the GMod functions that aren't supported. |

## What works
Many weapon packs run, including M9K, CS:GO Knives and Black Mesa Weapons: firing, ammo, reloading, animations, sounds and tracers, plus scripted entities with physics, use and touch. Not every addon works.

## Known limits
- Up to 800 weapons and 100 entities in the spawn menu at a time.
- Not supported yet: custom HUDs and menus (`surface`, `draw`, `vgui`), tool gun tools, GMod particle effects, extra models from SWEP Construction Kit, and coroutines.
- Addons that send their own network messages may not work properly.
- Multiplayer: the addons' code runs on the host, so guests feel their ping when they shoot.
- Large collections use a lot of memory on the host's PC.

## What the picker changes on your PC
- It writes the translated addons to `data\facepunch\sandbox\gmodcompat` in your s&box folder.
- For some addons it adds a hard link (a second name for the same file, using no extra space) in `garrysmod\cache\workshop`, because s&box only reads addon models there. Unticking the addon and applying removes the link.
- It doesn't change your Workshop downloads.

## About this project
This is an unofficial fan project, not made or endorsed by Facepunch. It contains no Garry's Mod files or Workshop addons: the picker reads them from your own PC.

## For developers
- `sbox/gmod_compat` is the s&box addon: Lua runtime, GMod API, loader and spawn menu slots.
- `gmod_addon_picker.py`, `gmod_addons.py`, `gmod_common.py`, `gmod_mdl.py` and `gmodcompat_translator/` are the picker, which translates Lua to C# script.
- To build `dist\gmod_addon_picker.exe` for a release: `pip install pyinstaller`, then `python -m PyInstaller --onefile --windowed --specpath build gmod_addon_picker.py`.
- See `CLAUDE.md` for the architecture, scripting rules and test commands, `PROGRESS.md` for the current status, and `PHASE0_RESULTS.md` for measurements.
