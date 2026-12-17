# Fase 4 – Inventory, survival en crafting

## Klaar en getest
- Server-authoritative inventory: hotbar 6, rugzak 12 vakken (+6/+9/+12 met een rugzak), 6 draag-slots.
- Inventory-scherm (TAB) en crafting-scherm (Q) volgens het design: slepen, Shift/RMB snel verplaatsen, Ctrl+slepen halve stapel, buiten het scherm slepen = laten vallen, details-paneel met GEBRUIKEN / SPLITSEN / LATEN VALLEN.
- HUD: hotbar onderin, Health/Energie/Water rechtsonder, gebruik-balk, meldingen.
- Energie, Water, bloeden, misselijkheid, bederf van eten, lege fles na drinken.
- Crafting met wachtrij (max 8), annuleren met rechtermuisknop (geeft materialen terug), gereedschap-eis (mes, aansteker).
- Opslaan per server (`worldId` in de serverconfig) en per Steam ID: items, vitals, health en positie. Autosave elke 60 s.
- 38 items met echte plaatjes, automatisch gerenderd uit de Just Survive modellen (`Items/Pictures`).
- Loot: losse items en kisten (Militair, Huis, Medisch), lijk-container bij dood.
- Console: `give <item> [aantal] [speler]`, `items`, `world [naam]`, `save`, `heal`.

## Alles opnieuw genereren
`Sweep > Build Play-Test Map` bouwt items, plaatjes, recepten, loot tables, prefabs en de scène opnieuw.
Items en recepten staan in `Editor/ItemBuilder.cs` (CreateSpecs / CreateRecipes / CreateTables).

## Nog te doen
1. Multiplayer-test met 2 clients: kisten/lijken looten, items aan elkaar geven, desync controleren.
2. Bloed-, honger- en dorst-effecten uittesten en balanceren (decay-tijden, schade).
3. Kampvuur plaatsen in de wereld + koken bij het vuur (nu bakken met aansteker in crafting).
4. Grondstoffen verzamelen: bomen hakken met bijl, stenen, takken op de grond.
5. Water bijvullen (lege fles / veldfles bij water).
6. Kleding: items voor Hoofd/Bovenlijf/Handen/Benen, zichtbaar op het karakter, bescherming.
7. Zaklamp en fakkel echt laten werken (licht).
8. First-person animaties en geluiden voor eten, drinken, verbinden en craften.
9. Gewicht laten meetellen voor loopsnelheid.
10. Rugzak met inhoud kunnen laten vallen (nu geblokkeerd).
11. Windows test client opnieuw bouwen en ADS opnieuw testen.
