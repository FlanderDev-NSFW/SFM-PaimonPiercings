# PaimonPiercings - developer notes

Goal (user, 2026-11-24): "Nipple piercings with chains. Exactly the same like the character Paimon from the series Magi. Do research how
they look & create only a visual." Then: "Think how to make this mod really good and high quality. Then implement it."
Status 1.0.0: L3 (verified in game by the agent, 2026-11-24). First release 2026-11-27 (github.com/FlanderDev-NSFW/SFM-PaimonPiercings),
with the later fixes: loads without Cosplay Loader (the item appended at the title), the Online Shop no longer takes it off for good.

## Reference
Looked at on the Magi wiki (https://magi.fandom.com/wiki/Paimon: manga page, anime still, anime promotional art; nothing copied, the
models are made in code):
- **Nipple:** a ring through the nipple whose sides come out left and right of it and meet below in a bead, drawn with two concentric
  circles (manga; the anime is censored there). The chain hangs from that bead.
- **Chain:** gold, oval (almond) beads end to end, about 25 - 30 seen, hanging in a deep U to the lower end of the armlet's crest, on
  the same side. With raised arms (promotional art) it still hangs to the navel.
- **Armlet:** gold, above the elbow: plain round lower rim, bead row, panel with scrolls and circles, bead row, crown of round arches
  towards the shoulder; on its outside a crest with an oval pink-red stone, scrolls and a point above the crown, beads at its foot.
Her collar, ear, navel and leg jewellery is not part of this mod.

## Design
| Part | Where |
|---|---|
| Models | `Logic/Jewels.cs` (shapes), `JewelMesh.cs` (tubes, balls, sheets). The armlet is laid out flat (x around the arm) and bent around hers. ~32 500 vertices |
| Drawn lines | `Logic/Relief.cs`: the flat armlet as a height map + engraving -> texture dark in grooves; matcaps for gold and ruby; made on a worker thread (`Models`) |
| Arm shape | `Logic/ArmFit.cs`: second order radius curve at two heights that clears every skin point; mesh bent to it |
| Chain | `Logic/BeadChain.cs`: Verlet; all lengths solved at once (tridiagonal), link by link when that has not converged; friction; fixed length; how much it needs (`Tighten`) |
| Breasts | `BreastLink.cs`: BreastPhysics' API by reflection (optional) |
| Ring | `Logic/RingHang.cs`: swings about the piercing only; limits from a cut through her breast |
| Body | `Skin.cs` (bake, sort into parts by moving bones apart), `BodyMeter.cs` (tips, sleeves, clothes, shapes), `Logic/BodyShapes.cs`, `Collider.cs` |
| Drawing | `JewelRig.cs`: pieces, one mesh per chain written in place every frame, toon materials |
| Wearing | `CostumeItem.cs` (costume menu record), `Plugin.Worn`, F7 |

Placed in `Camera.onPreCull`. A skinned mesh for the chain would lag a frame (skinned before onPreCull), so its vertices are written.

Measuring: every 2 s, every 0.5 s for 4 s after a change of her body, every 0.2 s for 2 s after `GetExposedBodyPartsByClothesAndCostume`
changes (polled 10 x a second). Shapes for the collisions only every 10 s.

Diagnostics: `game get PaimonPiercings.JewelController::Status` / `Timing` / `PerFrame`. `Debug.Disable`: 1 = no collisions, 2 = round
armlets, 4 = no chains, 8 = ignore clothes. Look at the models without the game: `dotnet run --project tests/... -- --obj <dir>`.

## Verified (L3, 2026-11-24)
- First save (tall, nipples 100) and Amateur save (small): armlets 3.64 / 2.35 cm radius, flush on the skin (close-ups); rings through
  the nipples; chains 39 / 32 beads. Not reshaped while standing, walking, running, cuffed.
- Walking, running, crawling: beads at most 0.5 cm inside a collision shape for a moment, 0 at rest; after hard running both chains in
  front of her arms. Arms up (Armpit Squat): 50 of 56 beads out, none drawn apart (before the reserve: stretched 1.25 x).
  Cuffed behind her: hang round her sides.
- Bandeau: rings on the cloth (0.17 cm). Coat slipped off / open: armlets and the beads in the sleeve hidden, the rest shown; closed:
  everything hidden, back when opened.
- Costume menu beside NipplePiercings: listed (id 45), equip / take off, on the "Equipped" page; closet opened and closed with Escape
  while worn; "3 entries of the item kept out of the save".
- Off (F7): nothing drawn (negative control). No errors in the log. 0.7 - 1.0 ms per frame, 4 - 7 ms per measurement.

### Chains shorter and out of her arms (2026-11-24, user: "roughly 15% shorter & ... not be able to clip through her arms"; 82 tests)
- Length 0.72 -> 0.61 of the way over the shoulder: 37.5 -> 31.0 cm over the same gap (first save).
- Why they clipped: gaps at shoulder, elbow, wrist and no hands; shapes jumped once per frame; lengths were solved after the push-out. Now:
  arms without gaps (measured cuts, shoulder and elbow balls, palm, thumb, three fingers; ~60 shapes), shapes interpolated over sub-steps,
  swept test per bead and limb ("came through": back to the side it came from), links between beads too for thin limbs, limbs last.
- An end that is in a shape itself (forearm folded over the eyelet): beads come out one by one (`BeadChain.Allowed`). To make that rare the
  crest faces outwards (0 degrees, was 30) and the armlet sits a little higher (0.61, was 0.66).
- A chain that the bent arm came over hangs behind it: with the arm down 0.4 s it is laid in front anew (`StaysBehind`). Laid first along a way
  in front of everything (`LayWay`), so it starts on the right side.
- Measured in game against her **drawn skin**, not the shapes (`ClipTest`: generalised winding number of the baked arm; the two beads next to
  each end left out): first save - walking 0 of 294 frames, arms up 0 of 313, spread-leg walk 0 of 352, nipple play 0 of 414, cuffed behind 0 of
  304, crawling 1 bead in 3 of 240 (5 mm), running 1 bead in 2 of 669 (6 mm); before: running 385 of 906 by a cruder measure. Amateur save
  (hands at her chest): up to 3 beads in 11 of 264 frames, at most 2 mm, at a finger.
- Cost 1.3 ms per frame standing, ~2 arms up, ~3 running (`ClipTest` itself slows the game: more sub-steps per slow frame).
- My slip: the first results for four poses were all the arms-up pose (a pose key does not toggle back); look at a screenshot per pose.

### Fixed length, breasts pulled (2026-11-24, user: "dynamic length, I'd like it to be static ... moving the arms too much can pull on the breasts
(similar to NippleTether)"; 84 tests) - replaces the beads in reserve above
- Length: 0.59 x (nipple - collar bone - shoulder - clasp), parts of her that keep their lengths; made once, anew for another body or setting
  (the bones settle for 3 s after a load). First save 31.04 cm as before, in every pose; Amateur save 18.1 cm (before 16.2, then measured in her pose).
- `Breasts.MaxStretchCm` 15 (x height; the user's NippleTether setting), `MaxAngle` 80, `Elongation` 1.5, `MaxElongation` 0.5. Beyond that the
  beads are drawn apart.
- Pull = the length the chain needs, its own way pulled tight round her limbs (`Tighten`: geometry), minus what it has. Not the solver's
  momentary stretch (the first try): walking pulled 13 - 15 cm with a slack chain, and it trembled.
- Dead band and "no further back than the slack": still at 16 - 18 cm, constant to 0.01 cm. A pulled breast's own ball is not in its chain's way
  (it fed back: 14 - 16 cm trembling).
- Lengthened only as far as the pull goes outwards (`BreastPull.Elongation`). NippleTether lengthens by the size of the pull: cuffed behind her
  that moved the nipple away from its chain (gap 30 -> 36 cm, at the limit).
- A chain wound far round a bent arm is laid in front (`Wound`), as one that stays behind it.
- The root bones are put back when they are as written, in Update or before the next write, so a second mod that writes them (NippleTether) can put
  its own back first. Not tested with NippleTether worn.
- L3: standing 0 cm pulled; arms up (Armpit Squat) 16 - 18 cm, 49 - 55 degrees, chain needs 29.4 - 30.8 of 31.0 cm, 0 beads in her arms; control
  `Debug.Disable 16`: 20 cm missing, beads drawn apart. Cuffed behind her: just reaches (30.6 cm), not pulled. Walking / running: moments of it when she
  swings her bent arms, 0 at rest; 1 bead in an arm in 1 of 572 running frames. F7 while pulled: bone back to exactly 0 degrees, scale 1.
  Cost 1.8 ms standing, 2.9 arms up.

### Pull through BreastPhysics (2026-11-24, user: breasts jumpy, never at rest in the Armpit Squat) - replaces the pull above
- The pull above fed back with the game's breast physics: 4 - 8 mm a frame, 4 - 7 cm range, on both sides. "Still" above was one side every 15th frame.
- Now only a limit is handed over every frame: the first place the tightened chain bends (`HeldBy`) and the chain up to there (`HeldLength`); see
  mods/BreastPhysics. Squat 0.09 mm a frame. A chain wound far round her arm does not pull by that and is laid in front after 0.15 s.
- Without BreastPhysics: log line, no pull, beads drawn apart (checked: 16 cm missing in the squat).
- The nipple's tip is searched on the breast's own skin: a finger at the nipple counted as its tip, the ring hung off it in Nipple Play.
- Nipple size from the bone above the breast's (a drawn out breast scales the piercing point).

### Loads without Cosplay Loader (2026-11-26, found by the FMF session)
- With the item worn and Cosplay Loader not installed, a loaded save put her **outside the map** at (-10.44, -3.39, -23.44) and the game
  logged 170 NullReferenceExceptions in 120 frames (`PlayerFacade.GetExposedBodyPartsByClothesAndCostume`, Custom Missions every frame).
  The game makes the enhancement entries of a record (`CosplayPartsReinforceEffectDict`, `CosplayReinforceLockState`) on a load (or a new
  game) only for the records it has then, and the save never holds the item's (`SavePrefix`). The game's costume list (`MCosplay.dict`) is
  lazy: without Cosplay Loader it is made only during the first load, so the item was appended after it and had no entries;
  `RCosplayParts.EffectIds` threw KeyNotFoundException and the stage start stopped before she was placed. Cosplay Loader hid it: its
  injection at the title initialises the list there (it writes no entries itself; found by the FMF session).
- Fix, as in NipplePiercings 1.0.3: `CostumeItem.InitializeAtTitle` calls `MCosplay.CheckInitialize()` once at the title when the list is
  still null and Cosplay Loader is not installed (with it, initialising first put our records before its outfits, whose ids are saved),
  so the item is appended before any load and the game makes its entries; `CostumeItem.EnsureEntries` stays as a safety net (adds the two
  entries, the game's default 3 ints and 4 bools, when the item is appended, after `SaveManager.Load`, before `SetupCostumeFromGameState`
  and whenever `Sync` writes the equipped table).
- L3 (slot 0; NipplePiercings, FMF and Cosplay Loader not in `plugins/`): before (the 2026-11-24 build) outside the map, 170 exceptions in
  120 frames, 10033 worn but in neither enhancement table; with the fix: at the closet (0.22, 0.01, -1.83), "2 enhancement entries of the
  item added", 0 exceptions, both tables 207 -> 208. Saved by closing the closet ("3 entries of the item kept out", closet closed); that save
  without the mod: at the closet, 0 exceptions, tables 207 / 207 / 190, no id past the game's. With Cosplay Loader: 0 exceptions, at the
  closet. With NipplePiercings (crystal) as well, no Cosplay Loader: ids 33..44 and 45, 0 exceptions. (These runs: safety net only.)
- With the title initialisation: alone, no Cosplay Loader: "costume list initialised at the title (21 series)", item 33 appended before
  the load, slot 0 at the closet, 0 exceptions, the safety net added nothing. With NipplePiercings: a new game placed her at home, 0
  exceptions, both with and without Cosplay Loader (with it, its outfits were injected before our records, as before).

## Tried and dropped
- Copying the handcuff material as NipplePiercings does: its shading steps are 0 and it adds a realistic matcap at 1.5 - gold glowed flat
  yellow.
- Chain length for every pose: 52 cm over a 22 cm gap, down to her hips. Shorter and stretched beads looked drawn out; hence the reserve.
- Sleeve judged by the mean of a cut: a slipped coat counted as a tight sleeve and the armlet grew to 6 cm. Now by direction, coats
  (`ClothesParent`) are never tight.
- Hiding every bead near the arm under a sleeve: with the coat held open the forearm is in front of her breast, only 4 beads were left.

## Known limits
- The chain does not collide with clothes, so it can pass through an open coat's front on its way to the sleeve.
- Body measurements in extreme poses can differ by a few mm; changes under 1.5 mm are ignored.
- Not checked: other outfits with tight sleeves (tests only), third-party body swaps, outdoors, long play.
