# Sweep – kaart: kwaliteitscontrole

Bijgewerkt: 20 december 2026 (avond) (branch `wapens-pack`). Dit lijstje hoort bij de opdracht "Major map quality fix & functionality overhaul".
Alleen wat echt in Play mode getest is, staat op ✅.

## Testgereedschap (dev-console, F1, admin)

| Commando | Wat het doet |
|---|---|
| `deur` | Telt alle wereld-deuren per soort |
| `deur <n>` | Teleporteert naar deur n; de reply zegt met `look 5 <yaw>` waar je moet kijken |
| `deur open` / `deur dicht` | Alle deuren binnen 40 m |
| `deur test <n> [open\|dicht]` | Zet de speler in de draaibaan van het blad en meet hoe ver/snel hij verschoven wordt |
| `deur test alle` | Doet dat voor élke deur, open én dicht, en geeft een lijst van fouten (deuren die je niet staand kunt bereiken, zoals de bovenste container, worden overgeslagen) |
| `deur zoek <tekst>` | Nummers van deuren van een soort, dichtstbijzijnde eerst (bijv. `deur zoek atelier`) |

## Checklist

| # | Punt | Status | Hoe getest / opmerking |
|---|---|---|---|
| 1 | Aangeleverde gebouwen goed geïmporteerd | ✅ | Schoolhuis, tankstation, bakstenen garage, 5 garageboxen, Nissenhut, atelier, fabriek. De fabriek zweefde 2,2 m (vloer boven de oorsprong): nu op de grond. |
| 2 | Gebouwen die betreedbaar horen te zijn, zijn betreedbaar | ✅ | In game ingelopen: garagebox, container, atelier (trap naar het plateau, dubbele glazen deur), fabriek. Het platte "soviet"-blok is vervangen door echte garageboxen. |
| 3 | Interieurs compleet | ✅ | Muren, vloer, plafond, kozijnen, vensterbanken, meubels en gordijnen in schoolhuis/tankstation/garage; atelier beide verdiepingen ingericht (winkel + atelier). |
| 4 | Geen muren doorzichtig van binnen | ✅ | Binnenwanden zijn echte vlakken met eigen normalen (renders + in game). |
| 5 | Ramen kloppen van beide kanten | 🟡 | Kozijnen, glas, vensterbanken; gordijnen in woon-/kantoorruimtes. |
| 6 | Containers hebben een echte binnenkant | ✅ | Nieuwe 20ft-container: gegolfde wanden binnen en buiten, vloer, plafond, 2 deuren met sluitstangen. |
| 7 | Alle deuren werken | ✅ | 159 wereld-deuren; `deur test alle`. |
| 8 | Geen deur lanceert spelers | ✅ | Oorzaak gevonden en opgelost (zie onder); `deur test alle`: niemand meer verschoven. |
| 9 | Loot zweeft nooit | 🟡 | Raycast naar het oppervlak + geen ruimte → opzij; geen oppervlak → later opnieuw. Nog in game nalopen. |
| 10 | Collision klopt | 🟡 | MeshColliders op gebouwen; deurbladen BoxCollider. |
| 11 | Genoeg visueel detail | 🟡 | Meubels, gordijnen, lampen, containerkleuren; dorp: achtertuin met hek, tuinschuurtje, moestuinbakken, vuilniszakken, puin, pallets, banden. Wegen/terrein-overgangen niet aangepakt. |
| 12 | Dorp speelbaar van begin tot eind | 🟡 | Rondgelopen: atelier in en uit, tuin, werkplaatserf. Nog geen volledige ronde met 2 spelers. |

## Deuren lanceerden spelers: oorzaak en oplossing

1. **Oorzaak.** Een deurblad draait in `Update` met de transform. Kwam het blad in de CharacterController van de speler, dan duwde `CharacterController.Move` de speler er in één frame uit (tientallen cm). `PlayerMotor` nam daarna `controller.velocity` over als loopsnelheid. Die sprong telde dus als snelheid van 15–20 m/s, en de speler vloog weg.
2. **Fix in `DoorLeaf`.** Het blad kijkt vóór elke stap of het in de volgende standen een speler zou raken (`Physics.ComputePenetration` tegen elke CharacterController, met de skin width als marge). Zo ja, dan blijft het blad staan en gaat het verder zodra de weg vrij is. De deur duwt dus nooit.
3. **Fix in `PlayerMotor`.** De overgenomen snelheid is nooit groter dan wat de speler zelf wilde. Wordt de speler toch ergens uit gedrukt (bewegend object), dan blijft er geen lanceersnelheid hangen.

## Loot

- `WorldLoot.TrySurface`: eerst omhoog naar het plafond kijken, zodat de straal in de kamer begint en niet op het dak of onder de vloer. Dan omlaag naar vloer, plank of terrein. Is er geen ruimte (muur, kast), dan een stukje opzij. Zonder oppervlak wordt het later opnieuw geprobeerd.
- Nieuwe loottabel **Werkplaats** voor garages en schuren: gereedschap, metaal, ducttape.
- **Huis** heeft geen takken, stenen en rauw vlees meer.

## Deuren die naar binnen/buiten moeten

Nieuwe deurpunten kunnen in plaats van een getal met teken (`95`, `m95`) ook `in90` of `out95` hebben: `WorldDoor` bepaalt
dan zelf de draairichting (naar het midden van het gebouw toe of ervan af). Een spotnaam die eindigt op `__pair` hoort bij
een dubbele deur: beide helften gaan samen open en dicht.

## Stukken met eigen oorsprong

`keepPivot: true` in het kit-manifest: `PoiKitBuilder` centreert het stuk dan niet opnieuw. Nodig voor stukken waarvan
palen of treden de grond in steken (hekken, schuur, atelier-trap): anders tilt het hercentreren het hele stuk op.
