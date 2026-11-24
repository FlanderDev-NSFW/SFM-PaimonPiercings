# PaimonPiercings 1.0.0

The nipple jewellery of **Paimon**, the djinn of *Magi: The Labyrinth of Magic*, for **Secret Flasher Manaka**: a gold ring through
each nipple, closed by a bead, and a gold chain of oval beads from it to a gold armlet with a ruby on the upper arm. Only a visual:
it holds nothing, blocks nothing and makes no sound (with BreastPhysics a taut chain draws the breast). A fan-made mod, not connected with the series' makers.

## Requirements
- Secret Flasher Manaka (tested with v1.1.3)
- BepInEx 6 for IL2CPP (tested with build 738)
- **BreastPhysics** (optional): without it taut chains do not pull on her breasts

## Install
Extract the zip into the game folder (the folder with `SecretFlasherManaka.exe`). You get `BepInEx/plugins/PaimonPiercings/`.

## How to use
- Inventory > Costume > General (Upper Body) > **Paimon's Nipple Chains** (always owned), or press **F7**.
- The armlets shape themselves to her arms and the rings follow her nipple size. The chains swing with her, lie on
  her body and keep their length: raising her arms too far pulls on her breasts (with BreastPhysics).
- Over a tight top the rings sit on the cloth. Under a coat the armlets are hidden, under a closed coat everything is.
- It can be worn together with NipplePiercings (they do not know of each other: both would sit on the nipple).

## Settings
`BepInEx/config/FlanderDev.SFM.PaimonPiercings.cfg` (created on the first start); all apply live:
colours of the metal and the stones, shine, outline, size and position of the armlets and which way their stones face, ring size,
chain length, swing and gravity, the key. How breasts give is in BreastPhysics' settings.

## Good to know
- Whether it is worn is kept in the config, for all saves. Nothing is written to the save: it loads without the mod.
- The menu's small preview figures do not show it.
- The chains lie on her body, not on clothes, furniture or other people.

Single-player / offline only. Code and models: MIT licence (`LICENSE.txt`); the models are made in code for this mod.

## Building from source
- .NET SDK 8, and a copy of the game with BepInEx 6 IL2CPP started once: copy `Directory.Build.local.props.example` to
  `Directory.Build.local.props` and set `GameDir`. Then `dotnet build src/PaimonPiercings/PaimonPiercings.csproj -c Release`.
- The source of the mod is `src/PaimonPiercings` and its tests (`tests/`); `lib/SfmKit` is a copy of the shared
  [SfmKit](https://github.com/FlanderDev-NSFW/SfmKit) library; `docs/` holds the developer notes.
- Every push to `main` builds, tests and releases it (`.github/workflows/release.yml`, `build/ci.py`).
