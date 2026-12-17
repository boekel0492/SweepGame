# Wapens - plan (nog niet gebouwd)

Status: preview goedgekeurd op het designcanvas (boards "Wapens 01-04"). Code in Unity volgt.

## Besloten
- Eerst AK-47, M9 en M24 volledig, daarna de rest van het Weapons Pack.
- Eerst de wapens, daarna fase 4 stap 3 (honger, dorst, vertering, vies water).
- Sounds: eerst plaatsvervangers, later echte packs (Free Firearm Sound Library CC0 / Snake's Authentic Gun Sounds).
- Attachments: red dot, holo, 4x, 8x, demper, mondingsrem, verticale grip, hoekgrip, bipod, laser, wapenlamp, groot magazijn, dubbel magazijn.
- Camo: woodland, desert, urban digitaal, Sweep (zeer zeldzaam). Gevonden als loot, op het wapen slepen.

## Reload-tijden (tactisch / leeg)
| Wapen | Mag | Tactisch | Leeg |
|---|---|---|---|
| M9 | 15 | 1,6 s | 2,1 s |
| AK-47 | 30 | 2,4 s | 3,1 s |
| M24 | 5 | 3,4 s | 4,2 s |

Reload cancel: R nogmaals, wisselen (1-6) of sprinten. Kogels pas aan het eind in het magazijn.

## Te bouwen
1. Pack-modellen in FP en TP, magazijn en grendel los (Blender split by loose parts).
2. IK-handen (grip + handguard), procedurele reload met keyframes per wapen (ScriptableObject).
3. Reload-tijden en cancel, server-gecontroleerd.
4. Attachment-slots op ItemStack + inventory UI (zie board 03), stats aanpassen.
5. Camo-shader (object-space patroon, behoudt geschilderd detail).
6. Crafting-scherm in Rust-stijl (board 04).

WeaponBuilder is van Ninno: overleggen voor het ombouwen.

## Bestanden
WeaponsPreview/ bevat de renders en het Blender-script (render_weapon_preview.py) waarmee ze gemaakt zijn.
