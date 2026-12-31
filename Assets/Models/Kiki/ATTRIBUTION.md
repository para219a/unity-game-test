# Kiki The Rabbit — asset source & license

- **Pack**: Plumberry Plains Vol. 2 — Even more free animal friends for your village! (ChibiPup)
- **URL**: https://chibipup.itch.io/plumberry-plains-vol-2-even-more-free-animal-friends-for-your-village
- **Files used**: `kiki-the-rabbit.fbx`, `kiki-the-rabbit@run.fbx` (0.933 s loop), `kiki-the-rabbit@idle.fbx` (3.2 s loop),
  `kiki-the-rabbit@pain.fbx` (used for the collision hit reaction).
- **License** (TERMS.md in the pack):
  - ✅ Unlimited personal & commercial use, modify/adapt freely, embed and ship in compiled builds on any platform.
  - 🚫 No reselling/redistributing the raw files (alone or in another asset pack/template/tool), no NFTs, no AI training.

## Why the FBX files are not committed here

This repository is **public**. The license permits embedding the assets in the compiled game (the APK)
but does **not** permit redistributing the raw asset files. Therefore `Tools/fetch_kiki.py` downloads the
official free pack from itch.io during the CI build (and can be run locally) and places the four FBX files
in this folder right before Unity imports them. The raw FBX files are listed in `.gitignore` and are never
pushed to GitHub. Only the compiled APK embeds them.

Local build:

```bash
python3 Tools/fetch_kiki.py --zip /path/to/plumberry-plains-vol-2.zip
```
