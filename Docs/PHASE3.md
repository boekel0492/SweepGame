# Fase 3 — PvP combat prototype

## Wat er in zit

- **Wapens:** AK-47 (automatisch), Pistool (semi-automatisch), Sniper (bolt-action, scope). Modellen uit het Quaternius Ultimate Gun Pack (CC0).
- **Slots:** 1 = primair (AK/sniper), 2 = secundair (pistool). Nogmaals dezelfde toets = wapen wegdoen.
- **Server-authoritative ballistiek:** kogels zijn projectielen met zwaartekracht (bullet drop) en luchtweerstand. De server rekent elke kogel na, met lag compensation (spelersposities tot 350 ms terug).
- **Anti-cheat checks op de server:** vuursnelheid, munitie, herladen, startpunt van het schot (bij je ogen) en schietrichting (binnen 25° van waar je kijkt), afstand bij oppakken.
- **Hitzones:** hoofd (AK ×2,5 / sniper ×3), lichaam ×1, benen ×0,65.
- **Health:** 100. Dood → lichaam blijft liggen met al je wapens en munitie → iedereen kan het doorzoeken (E). Doodscherm met killer, wapen en afstand. Respawn na 3 seconden op een spawnpunt, zonder spullen.
- **Loot op de map:** wapens en munitie liggen rond de spawn, in het gebouw en op het platform. Opgepakte loot komt na 60–90 s terug. Gevallen wapens (G) verdwijnen na 5 minuten.
- **HUD:** health, munitie, wapennaam, oppak-prompt, hitmarker (rood bij een kill), rode flits bij schade, sniper-scope.
- **Killfeed** in de console.

## Besturing

| Toets | Actie |
|---|---|
| LMB | Schieten |
| RMB (vasthouden) | Richten / scope |
| R | Herladen |
| 1 / 2 | Wapen wisselen |
| E | Oppakken / lichaam doorzoeken |
| G | Wapen laten vallen |

## Admin-commando's (console)

| Commando | Wat |
|---|---|
| `give <ak47/pistol/sniper> [speler]` | Wapen + 3 magazijnen munitie |
| `heal [speler]` | Volledig genezen |
| `kill [speler]` | Speler doden |

## Waarden aanpassen

Alle wapenwaarden staan in `Assets/_Project/Weapons/Data/` (AK47, Pistol, Sniper). Klik erop en pas in de Inspector schade, vuursnelheid, terugslag, kogelsnelheid enz. aan. **Build Play-Test Map** overschrijft die waarden niet.

## Placeholders

- Andere spelers houden het wapen vast via IK. De echte schiet-, herlaad- en doodsanimaties komen later van Mixamo.
- Het lichaam ligt stijf op de grond (geen ragdoll).
- Geluiden zijn gegenereerd en kunnen later vervangen worden door echte opnames.
