# Plumberry Plains Vol. 2 — character asset source & license

- **Pack**: Plumberry Plains Vol. 2 — Even more free animal friends for your village! (ChibiPup)
- **URL**: https://chibipup.itch.io/plumberry-plains-vol-2-even-more-free-animal-friends-for-your-village
- **Characters (10, v1.1.3)**: `kiki-the-rabbit`, `bruno-the-bear`, `ernie-the-duck`, `freya-the-hamster`, `homer-the-wolf`,
  `ollie-the-songbird`, `orson-the-penguin`, `pip-the-bird`, `poppy-the-mouse`, `zinnia-the-fox`
- **Files used per character** (under `Assets/Models/Characters/<id>/`):
  - `<id>.fbx` — base mesh + rig (imported with an Avatar, Generic rig)
  - `<id>@run.fbx` (0.92 s loop), `<id>@idle.fbx` (3.2 s loop), `<id>@pain.fbx` (collision hit reaction)
  - `portrait.png` — the pack's official `previews/<id>.concept.png` concept art (character select board)
- **License** (TERMS.md in the pack):
  - ✅ Unlimited personal & commercial use, modify/adapt freely, embed and ship in compiled builds on any platform.
  - 🚫 No reselling/redistributing the raw files (alone or in another asset pack/template/tool), no NFTs, no AI training.

## Why the FBX/PNG files are not committed here

This repository is **public**. The license permits embedding the assets in the compiled game (the APK)
but does **not** permit redistributing the raw asset files. Therefore `Tools/fetch_kiki.py` downloads the
official free pack from itch.io during the CI build (and can be run locally) and places the four FBX files
plus `portrait.png` for each of the 10 characters right before Unity imports them. The raw files are listed
in `.gitignore` and are never pushed to GitHub. Only the compiled APK embeds them.

Local build:

```bash
python3 Tools/fetch_kiki.py Assets/Models/Characters --zip /path/to/plumberry-plains-vol-2.zip
```
