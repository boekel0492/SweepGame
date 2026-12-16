# Fase 4 - Inventory en survival

Branch: `test-R`. Afspraak met Ninno: PlayerWeapons, Corpse en WorldLoot mogen hier herbouwd worden. Niet naar `main` pushen zonder overleg.

## Stap 1+2 (klaar): inventory, hotbar en items

### Data
- `Scripts/Items/ItemDefinition.cs` - ScriptableObject per item (categorie, stack, icon, wereldmodel, wapen/ammo-koppeling, kleding-slot, rugzak-slots, voedsel- en medische velden voor stap 3).
- `Scripts/Items/ItemDatabase.cs` - staat in `Resources/Sweep/ItemDatabase`. Zoeken op id, wapen, ammo-type of naam.
- `Scripts/Items/ItemStack.cs` - netwerk-struct: Id, Amount, Data (magazijn), Condition, Fresh.
- Menu **Sweep > Build Item Database** maakt/ververst alle items in `Assets/_Project/Items/Data`, importeert de icons uit `Items/Icons` en zet test-loot in de PlayTest-scene.

| Id | Item | Id | Item |
|---|---|---|---|
| 1 | AK-47 | 24 | Mes |
| 2 | Pistool | 25 | Bijl |
| 3 | Sniper | 26 | Zaklamp |
| 10 | 7.62 ammo | 27 | Batterij |
| 11 | 9mm ammo | 30 | Hout |
| 12 | .308 ammo | 31 | Steen |
| 20 | Verband | 32 | Schroot |
| 21 | Bonen in blik | 40 | Rugzak (+6 slots) |
| 22 | Fles water | | |
| 23 | Lucifers | | |

### Inventory (`Scripts/Items/PlayerInventory.cs`)
- 42 slots: hotbar 0-5, zakken 6-29, rugzak 30-35 (alleen met rugzak in het Rug-slot), kleding 36-41.
- Server-authoritative: de client vraagt (RPC), de server checkt afzender, dood/levend en regels.
- `NetworkList` alleen leesbaar voor de eigenaar: andere spelers zien je inventory niet.
- Ammo zit in de inventory; herladen haalt kogels uit je zakken. Het magazijn blijft in het wapen bewaard (ook na wisselen of laten vallen).

### Bediening
| Toets | Actie |
|---|---|
| 1-6 | Hotbar-slot kiezen (nogmaals = wegstoppen) |
| TAB | Inventory openen/sluiten |
| G | Actief item laten vallen |
| E | Oppakken / lichaam doorzoeken |
| Slepen | Verplaatsen; buiten het paneel loslaten = laten vallen |
| Shift+klik | Snel verplaatsen (hotbar <-> zakken) |
| Rechtsklik | Stapel halveren |
| P (vasthouden) | Spelerslijst |

### Console
`give <item> [aantal] [speler]` - bv. `give ak47` (vol magazijn + 3 magazijnen ammo), `give wood 300`.

### Getest in Play mode (host)
- give, hotbar, TAB-scherm, slepen naar kleding/rugzak, halveren, shift-klik, laten vallen.
- Schieten, herladen uit inventory, magazijn bewaard bij wisselen.
- Dood: alles in het lichaam, E op lichaam haalt alles terug. Wapen laten vallen (G) en weer oppakken (E) met behoud van magazijn.
- Nog niet getest: bericht "inventory vol", multiplayer met twee clients.

## Nog te doen in fase 4
3. Honger, dorst, vertering, versheid, vies water, well-fed bonus.
4. Schade per lichaamsdeel + bloeden, verband/medische items (hitboxes per ledemaat).
5. Karakter met zones in het inventory-scherm.
6. Loot-scherm voor lichamen en containers (nu nog alles-in-een-keer pakken).
7. Crafting.
8. Opslaan per server: `server/<world-id>/players/<steamid>.json`, wissen bij dood.

## Assets
Icons zijn renders van de packs (weapons-pack-lowpoly-pro, ammo-boxes PSX, survival PSX) plus eigen renders voor hout, steen en schroot. De in-game wapenmodellen zijn nog de oude (WeaponBuilder, Ninno).
