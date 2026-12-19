# Wapens: overzicht van branch `wapens-pack`

Voor Ninno en Wouter. Hier staat wat er op `wapens-pack` zit, hoe je het gebruikt en wat nog getest moet worden.

## Besturing

| Toets | Wat |
|---|---|
| LMB / RMB | Schieten / richten |
| R | Herladen. 2x snel R = oude magazijn laten vallen (sneller). Bij een klemmend wapen: R = losmaken |
| T | Wapen inspecteren (instelbaar als "Inspect weapon") |
| Shift | Sprinten: het wapen gaat schuin omlaag |
| Tab | Inventory. Sleep een onderdeel of wapenonderhoud op een wapen |

## Wat er in zit

- **3 wapens op FPS-armen (M4-pack)**: AK-47, M9 (pistool, beide handen, vast in de hand) en M24. Elk wapen heeft draw/fire/reload/lege reload.
- **Magazijnen als items**: kogels sleep je op een magazijn. Er zijn ook munitiedoosjes en een groot AK-magazijn.
- **Onderdelen** (sleep op het wapen, eraf via de knop "ONDERDEEL ERAF"):
  - demper: op alle wapens, zachter schot en geen flits;
  - red dot en 4x scope: alleen op de AK;
  - 4 camo's.

  Andere spelers zien de onderdelen ook (`WeaponState.Mods`).
- **Raakzones**: hoofd, lijf, buik, arm en been, elk met een eigen multiplier. Je ziet een hitmarker en schade-cijfers.
- **Balans in een spreadsheet**: `Assets/_Project/Weapons/WapenBalans.csv` (scheiding `;`, komma als decimaal mag). Pas het bestand aan en draai daarna *Sweep > Build Play-Test Map*.
- **Sprint/loop/sway**: dat zit in `ViewmodelAnimator` van Ninno. De sprint-draaiing draait nu rond een punt bij het wapen, anders verdween het wapen uit beeld.
- **Inspecteren (T)**: het wapen kantelt in de hand, eerst de linkerkant en dan de rechterkant. Het stopt bij richten, schieten, herladen of sprinten.
- **Slijtage**:
  - Staat = `ItemStack.Fresh` (0..1000). Wapens bederven niet, dus dat veld was vrij.
  - Elk schot kost `WearPerShot` (de M24 slijt 3x zo snel).
  - Onder 50% kan het wapen klemmen (server beslist). Losmaken doe je met R.
  - Op 0% is het wapen kapot.
  - **Wapenonderhoud**-item: sleep het op een wapen voor +50% staat.
  - Gevonden wapens hebben 25-90% staat.
- **Craften**: er is een categorie *Wapens* met munitie, magazijnen, M9, AK, M24, demper, red dot, scope en wapenonderhoud. Daar is metaal(fragmenten) voor nodig, en hoogwaardig metaal voor de AK, M24 en optics.

## Dev-console (F1)

- `give <key> [n]`, `heal`, `kill`
- `vm hip|rot|aimoff|rl|rr|lh|lr|arms|aimarms x y z`: houding afstellen. Met `vm dump` schrijf je de houding naar `Logs/vm_dump.txt`.
- `vm sprint 1|off` en `vm spos|srot|spiv x y z`: sprint-houding afstellen.
- `vm staat 0-100`: staat van het wapen in je hand zetten (alleen als host).

## Belangrijke bestanden

- `Scripts/Combat/PlayerWeapons.cs`: input, server-validatie (schieten, reload, slijtage/klemmen, onderdelen, reparatie).
- `Scripts/Combat/ViewmodelWeapon.cs`: wapen in beeld (FPS-armen, richten, terugslag, reload-houding, inspecteren).
- `Scripts/Combat/FpsArms.cs`: armen-rig met IK en de pistool-modus.
- `Scripts/Player/ViewmodelAnimator.cs`: sprint, bob en sway (met een nieuw sprint-draaipunt).
- `Scripts/Combat/WeaponMods.cs` en `WeaponVisual.cs`: onderdelen (bits in `Mods`) en hoe ze eruitzien.
- `Editor/WeaponBuilder.cs`, `ItemBuilder.cs`, `WeaponBalance.cs`: hier worden alle assets, loot en recepten gemaakt.

**Let op:** nieuwe items komen altijd **achteraan** in `ItemBuilder.CreateSpecs`. De item-id's volgen die volgorde en staan in de saves.

## Getest (in de editor, 1 speler)

- Houding van de AK en M9 op de heup en bij richten. Lege reload van de AK.
- Onderdelen erop en eraf. De red dot staat in het midden.
- Sprint-houding (AK en M9). Inspecteren (AK, M9, M24).
- Slijtage: klemmen bij 10%, R om los te maken, en reparatie van 9% naar 59%.
- Craften: 9mm munitie gemaakt.

## Nog niet getest

- **Met 2 spelers**: raakzones, hitmarkers, dat anderen je onderdelen en reload zien, en klemmen als client (niet-host).
- Inzoomen met de scope bij echt richten, en het geluid van de demper.
- Staat van loot-wapens in kisten (alleen gecompileerd).
- De test-build in `Builds/Windows/Sweep.exe` is van vóór deze wijzigingen, dus die moet opnieuw gebouwd worden.

### 2-speler test

1. Bouw een client: *Sweep > Build Windows Test Client*.
2. Start de editor als host (PLAY, dan CONNECT).
3. Start `Sweep.exe` en join met de servercode. Die staat op je klembord na het starten van de server.
4. Loop deze lijst na:
   - elkaar raken in hoofd, lijf en benen (verschil in schade);
   - de demper/scope van de ander zien;
   - een reload van de ander zien;
   - klemmen als client. `vm staat` werkt alleen op de host zelf, dus laat de client een versleten wapen uit een militaire kist pakken, of schiet een wapen leeg tot onder 50%.
