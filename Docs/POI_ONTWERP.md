# POI-ontwerp (v2, ter goedkeuring)

Status: ontwerpfase. Nog niets hiervan is in de game gebouwd.
Plattegronden: `Docs/POI_ontwerpen_v2.pdf` (12 pagina's) en het Sweep design-canvas (rij "POI-ontwerpen v2").

## Uitgangspunt
- Alles wat eruitziet alsof je erin kunt, kun je ook in: kamers op een 3 m-raster, deuren die opengaan, trappen naar echte verdiepingen, klimbare ramen.
- Loot ligt binnen, in de kamer waar het hoort. Categorieën: civiel, militair, medisch, industrie, voertuig, bouw, zeldzaam.
- Elke POI heeft meerdere routes in en uit.

## POIs
1. Checkpoint: wachthuis (3 ruimtes), uitkijkpost met dak, slagboom + rolhek, betonblokken.
2. Militaire basis: kazerne (gang + 6 kamers), commandopost (2 verd.) met afgesloten wapenkamer (sleutelkaart), hangar, opslagbunkers, ziekenboeg, 3 torens. 3 ingangen.
3. Dorp: 2 huizen met verdieping, woonhuizen, winkel + magazijn, werkplaats/garage, medische post, schuur. Tuinen en steegjes.
4. Tankstation: shop + magazijn, werkplaats met 2 garagedeuren en brug, pompen (jerrycan tappen).
5. Houthakkerskamp: blokhut (2 kamers), houtzagerij (zaagbank), schuur, kampvuur.
6. Industriële loods: hal met 3 laaddocks, stellingen, kantoor met kluis, mezzanine, containerterrein met betreedbare containers.
7. Verwoeste wijk: 5 gebouwen met gaten in muren, verdiepingen, kelder, binnenplaats en steegjes.
8. Kettingbotsing: ambulance, vrachtwagen + oplegger, bestelbus, auto's; doorzoekbaar, echte dekking, 1 vrije rijbaan.
9. Ondergrondse bunker (nieuw): ingang + nooduitgang, laag -1 openbaar, laag -2 achter sleutelkaartdeuren.
10. Kleine locaties (nieuw): boerderij, politiebureau, boswachterspost, supermarkt, brugcontrole, kampeerplek, kleine garage, pomphuis.

## Map
- 6 x 6 km. De server kiest bij de eerste start een seed (serverconfig.json `worldSeed`) en houdt die tot een wipe; clients bouwen met dezelfde seed dezelfde wereld.
- POI-sjablonen liggen vast, de plek verschilt per seed. Regels: aantallen per type, militair/bunker ver uit elkaar (>= 1,5 km), geen POIs op sneeuw of steile hellingen, zachte terreinovergang, kleine locaties max ~600 m uit elkaar.
- Variatie per plek (seeded): 2-3 indelingen per type, gespiegeld/gedraaid, ander gebouw per slot, kleur/materiaal, staat (heel/beschadigd/uitgebrand/dichtgetimmerd), props, actieve lootplekken, eigen naam.

## Models uit de packs
- Schoolhuis, tankstationwinkel: van buiten goed, van binnen hol -> openingen zagen, vloer/binnenmuren erin, onze deuren erin.
- Stadsblok: heeft echte kamers -> trappen + collision.
- Quonset: open hal -> hangar met echte deur. Soviet-garages: deels open -> onze garagedeuren.
- Garage_1 (40 polys), fabriek, camo-container: alleen decor.
- Eigen modellen: zelfde low-poly-realistische stijl als de packs, echte maten (muur 20 cm, deur 1 x 2,1 m, verdieping 3 m), PBR-textures met vuil/slijtage, gedempte kleuren.

## Nieuwe systemen (bouwvolgorde)
1. Wereld-deuren/garagedeuren/poorten/slagbomen zonder eigenaar (gesynchroniseerd).
2. Vaste werkstations (werkbank, oven, kampvuur, zaagbank).
3. Doorzoekbare containers (kast, koelkast, kofferbak, kluis).
4. Loottabellen per categorie.
5. Sleutelkaart + gesloten deur.
6. Klimbare ramen.
7. Kapotte muren + puin.
8. Ondergronds (terrein-gat, donker, lampen).
9. Brandstof (jerrycan + pomp); voertuigen later.
10. Wrakken als container.

Volgende stap: proefhuis (schoolhuis betreedbaar + 2 varianten), renders + in-game screenshot ter goedkeuring; daarna systemen 1-4 en het dorp als eerste complete POI.
