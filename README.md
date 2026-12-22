# GMod Compat for s&box Sandbox

Runs Garry's Mod Lua addons (SWEPs and scripted entities) inside Facepunch's Sandbox. It has two parts:

1. **The s&box addon** (`sbox/gmod_compat`, published on the s&box platform). It contains the Lua runtime, the GMod API shim, the loader and the spawn-menu slots.
2. **The picker** (`gmod_addon_picker.py`, with `gmod_addons.py`, `gmod_common.py` and `gmodcompat_translator/`). It translates the Workshop addons you choose into script files the addon loads. **This part is not inside the s&box package and has to be downloaded separately.** s&box addons cannot run Python or read the Workshop folder.

## Requirements
- s&box with the Sandbox game, and Garry's Mod installed on the same PC (its content is read through s&box's GMod mount).
- Python 3.10+ with Tk (the standard Windows installer has it) to run the picker.
- GMod Workshop addons you have already subscribed to.

## Use
1. Subscribe to GMod Workshop addons as usual.
2. Run `python gmod_addon_picker.py`, tick the addons you want and apply. It writes translated files to `<s&box>\\data\\facepunch\\sandbox\\gmodcompat\\`.
3. Start a Sandbox game with GMod Compat enabled, open the spawn menu and spawn **GMod Compat > GMod Compat Loader** once. Weapons appear under *Weapon* and entities under *Entities*, under their GMod categories.
4. `data\\...\\gmodcompat\\report.txt` lists load errors and the GMod functions an addon called that are not supported.

## What works (host / single player)
Real SWEP packs (M9K, CS:GO knives, Star Wars, Gredwitch) load and run: ammo, clips, reload, fire timing, deploy/holster, `Think`, `FireBullets`, scripted entities with models. 9 test addons load with no Lua errors.

## Known limits
- Multiplayer: Lua runs on the host, for guests' weapons too, so guests feel their ping when they shoot. Everyone needs GMod Compat enabled, and needs GMod with the same addons to see the real gun models (otherwise the closest Sandbox gun stands in). Tested with one guest on the same PC, not over the internet. Guests don't load the addons' Lua, so extra packs cost them almost no memory; the host does.
- Not implemented yet: iron sights (`GetViewModelPosition`), extra models attached by SWEP Construction Kit, `surface`/`draw`/`vgui` drawing, STOOLs, entity `Use`/`Touch`.
- At most 128 weapon classes and 100 spawnable weapons / 100 spawnable entities at a time.
- Coroutines are not supported.

## Developing
See `CLAUDE.md` (architecture, Breen rules, test commands) and `PLAN.md`.

## Publishing the addon
`sbox/gmod_compat/gmod_compat.sbproj` still has `"Org": "local"`. Before publishing, set `Org`/`OrgTitle` to your s&box organization (Project Settings > Publish), add an icon and screenshots, and state clearly on the listing that the picker is a separate download.
