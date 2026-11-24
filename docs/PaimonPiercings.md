# PaimonPiercings - developer notes

Goal (user, 2026-11-24): "Nipple piercings with chains. Exactly the same like the character Paimon from the series Magi. Do research how
they look & create only a visual." Then: "Think how to make this mod really good and high quality. Then implement it."
Status 1.0.0: L3 (verified in game by the agent, 2026-11-24). Not released, not on GitHub.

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
| Chain | `Logic/BeadChain.cs`: Verlet; all lengths solved at once (tridiagonal), link by link when that has not converged; friction; beads in reserve come out at the armlet |
| Ring | `Logic/RingHang.cs`: swings about the piercing only; limits from a cut through her breast |
| Body | `Skin.cs` (bake, sort into parts by moving bones apart), `BodyMeter.cs` (tips, sleeves, clothes, shapes), `Logic/BodyShapes.cs`, `Collider.cs` |
| Drawing | `JewelRig.cs`: pieces, one mesh per chain written in place every frame, toon materials |
| Wearing | `CostumeItem.cs` (costume menu record), `Plugin.Worn`, F7 |

Placed in `Camera.onPreCull`. A skinned mesh for the chain would lag a frame (skinned before onPreCull), so its vertices are written.

Measuring: every 2 s, every 0.5 s for 4 s after a change of her body, every 0.2 s for 2 s after `GetExposedBodyPartsByClothesAndCostume`
changes (polled 10 x a second). Shapes for the collisions only every 10 s.

Diagnostics: `game get PaimonPiercings.JewelController::Status` / `Timing` / `PerFrame`. `Debug.Disable`: 1 = no collisions, 2 = round
armlets, 4 = no chains, 8 = ignore clothes. Look at the models without the game: `dotnet run --project tests/... -- --obj <dir>`.

## Verified (L3, 2026-11-24; 61 tests)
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
