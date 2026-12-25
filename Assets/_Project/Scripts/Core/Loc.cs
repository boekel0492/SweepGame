using System.Collections.Generic;
using System.Text.RegularExpressions;
using Sweep.Settings;
using UnityEngine.UIElements;

namespace Sweep.Core
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class Loc
    {
        public const string Dutch = "Nederlands";

        private sealed class Pattern
        {
            public Regex Regex;
            public string English;
        }

        private static string language;
        private static GameRoot subscribedRoot;
        private static Dictionary<string, string> exact;
        private static List<Pattern> patterns;

        public static string Language
        {
            get
            {
                Ensure();
                return language;
            }
        }

        public static bool IsDutch => Language == Dutch;

        private static void Ensure()
        {
            GameRoot root = GameRoot.Instance;
            if (root != null && root.Settings != null && root != subscribedRoot)
            {
                subscribedRoot = root;
                language = root.Settings.Current.Language;
                root.Settings.Applied += OnApplied;
            }

            if (string.IsNullOrEmpty(language))
            {
                language = "English";
            }
        }

        private static void OnApplied(GameSettings settings)
        {
            language = settings.Language;
        }

        public static string T(string text)
        {
            if (string.IsNullOrEmpty(text) || IsDutch)
            {
                return text;
            }

            if (text.IndexOf('\n') >= 0)
            {
                string[] lines = text.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    lines[i] = Translate(lines[i], 0);
                }

                return string.Join("\n", lines);
            }

            return Translate(text, 0);
        }

        public static string F(string text, params object[] args)
        {
            return string.Format(T(text), args);
        }

        public static void TranslateTree(VisualElement root)
        {
            if (root == null || IsDutch)
            {
                return;
            }

            root.Query<TextElement>().ForEach(element =>
            {
                if (!string.IsNullOrEmpty(element.text))
                {
                    element.text = T(element.text);
                }
            });
        }

        private static string Translate(string text, int depth)
        {
            Build();
            if (exact.TryGetValue(text, out string english))
            {
                return english;
            }

            string trimmed = text.Trim();
            if (trimmed.Length != text.Length && trimmed.Length > 0 && exact.TryGetValue(trimmed, out english))
            {
                return text.Replace(trimmed, english);
            }

            if (depth > 3)
            {
                return text;
            }

            foreach (Pattern pattern in patterns)
            {
                Match match = pattern.Regex.Match(text);
                if (!match.Success)
                {
                    continue;
                }

                string result = pattern.English;
                for (int i = 1; i < match.Groups.Count; i++)
                {
                    result = result.Replace("{" + (i - 1) + "}", Translate(match.Groups[i].Value, depth + 1));
                }

                return result;
            }

            return text;
        }

        private static void Add(string dutch, string english)
        {
            if (dutch.Contains("{0}"))
            {
                string expression = "^" + Regex.Escape(dutch).Replace("\\{", "{") + "$";
                expression = Regex.Replace(expression, "\\{(\\d)}", "(.+?)");
                patterns.Add(new Pattern { Regex = new Regex(expression, RegexOptions.Singleline), English = english });
            }
            else
            {
                exact[dutch] = english;
            }
        }

        private static void Build()
        {
            if (exact != null)
            {
                return;
            }

            exact = new Dictionary<string, string>();
            patterns = new List<Pattern>();

            Add("Lopen", "Move");
            Add("Sprinten", "Sprint");
            Add("Hurken", "Crouch");
            Add("Springen", "Jump");
            Add("Schieten / richten", "Shoot / aim");
            Add("Herladen", "Reload");
            Add("Hotbar", "Hotbar");
            Add("Oppakken / laten vallen", "Pick up / drop");
            Add("Inventory / crafting", "Inventory / crafting");
            Add("Spelers", "Players");
            Add("Kaart", "Map");
            Add("KAART", "MAP");
            Add("Raster {0}", "Grid {0}");
            Add("Eiland in kaart brengen...", "Mapping the island...");
            Add("Scrollen: zoomen  ·  Slepen: verschuiven  ·  {0} / Esc: sluiten", "Scroll: zoom  ·  Drag: move  ·  {0} / Esc: close");
            Add("SPELERS", "PLAYERS");
            Add("Menu", "Menu");
            Add("PAUZE", "PAUSED");
            Add("VERDER", "RESUME");
            Add("SERVER VERLATEN", "LEAVE SERVER");
            Add("VERDER SPELEN", "RESUME");
            Add("INSTELLINGEN", "SETTINGS");
            Add("SPEL AFSLUITEN", "QUIT GAME");
            Add("Terug naar het spel", "Back to game");
            Add("HOOFD", "HEAD");
            Add("BOVENLIJF", "TORSO");
            Add("HANDEN", "HANDS");
            Add("BENEN", "LEGS");
            Add("VOETEN", "FEET");
            Add("RUG", "BACK");
            Add("Overlever", "Survivor");
            Add("RESISTENTIES", "RESISTANCES");
            Add("Kou", "Cold");
            Add("Kogels", "Bullet");
            Add("Steek", "Melee");
            Add("Straling", "Radiation");
            Add("JE BENT DOOD", "YOU ARE DEAD");
            Add("Je bent nog steeds in de wereld. Klik op Verder om door te spelen.", "You are still in the world. Click Resume to keep playing.");
            Add("HERLADEN", "RELOADING");
            Add("SERVERCODE: {0}", "SERVER CODE: {0}");
            Add("RESPAWN ({0})", "RESPAWN ({0})");

            Add("Je bent doodgegaan.", "You died.");
            Add("Je bent doodgebloed.", "You bled out.");
            Add("Je bent uitgedroogd.", "You died of thirst.");
            Add("Je bent verhongerd.", "You starved to death.");
            Add("Je bent neergeschoten door een bewaker.", "You were shot by a guard.");
            Add("Gedood door {0} met {1} ({2} m, headshot)", "Killed by {0} with {1} ({2} m, headshot)");
            Add("Gedood door {0} met {1} ({2} m)", "Killed by {0} with {1} ({2} m)");
            Add("{0} heeft {1} gedood met {2} ({3} m, headshot)", "{0} killed {1} with {2} ({3} m, headshot)");
            Add("{0} heeft {1} gedood met {2} ({3} m)", "{0} killed {1} with {2} ({3} m)");
            Add("{0} is doodgegaan.", "{0} died.");
            Add("{0} is doodgebloed.", "{0} bled out.");
            Add("{0} is uitgedroogd.", "{0} died of thirst.");
            Add("{0} is verhongerd.", "{0} starved to death.");
            Add("{0} is neergeschoten door een bewaker.", "{0} was shot by a guard.");

            Add("Speler", "Player");
            Add("speler", "player");
            Add("Lichaam van {0}", "Body of {0}");
            Add("Kist", "Crate");
            Add("Houten kist", "Wooden crate");
            Add("Militaire kist", "Military crate");
            Add("Medische kist", "Medical crate");
            Add("[E] {0} doorzoeken", "[E] Search {0}");
            Add("[E] {0} (leeg)", "[E] {0} (empty)");
            Add("[E] {0} oppakken", "[E] Pick up {0}");
            Add("{0} x{1}", "{0} x{1}");
            Add("Je inventory is vol.", "Your inventory is full.");
            Add("Niet genoeg materiaal.", "Not enough materials.");
            Add("Maak je rugzak eerst leeg.", "Empty your backpack first.");
            Add("Je bloedt niet.", "You are not bleeding.");
            Add("Je voelt je misselijk.", "You feel sick.");

            Add("7.62 munitie", "7.62 ammo");
            Add("9mm munitie", "9mm ammo");
            Add(".308 munitie", ".308 ammo");
            Add("munitie", "ammo");
            Add("Pistool", "Pistol");

            Add("INVENTORY", "INVENTORY");
            Add("CRAFTING", "CRAFTING");
            Add("Inventory", "Inventory");
            Add("Crafting", "Crafting");
            Add("Sluiten", "Close");
            Add("KARAKTER", "CHARACTER");
            Add("DRAGEN", "WEARING");
            Add("STATUS", "STATUS");
            Add("RUGZAK", "BACKPACK");
            Add("HOTBAR", "HOTBAR");
            Add("GESELECTEERD ITEM", "SELECTED ITEM");
            Add("LOOT", "LOOT");
            Add("LOOT · {0}", "LOOT · {0}");
            Add("{0} vakken", "{0} slots");
            Add("Draaggewicht", "Carry weight");
            Add("Health", "Health");
            Add("Energie", "Energy");
            Add("Water", "Water");
            Add("ENERGIE", "ENERGY");
            Add("HEALTH", "HEALTH");
            Add("WATER", "WATER");
            Add("Hoofd", "Head");
            Add("Bovenlijf", "Torso");
            Add("Handen", "Hands");
            Add("Benen", "Legs");
            Add("Voeten", "Feet");
            Add("Rug", "Back");
            Add("Selecteer een item om de details te zien", "Select an item to see its details");
            Add("Sleep om te draaien", "Drag to rotate");
            Add("GEBRUIKEN", "USE");
            Add("SPLITSEN", "SPLIT");
            Add("LATEN VALLEN", "DROP");
            Add("DRAGEN ", "WEAR");
            Add("AANTREKKEN", "WEAR");
            Add("UITDOEN", "TAKE OFF");
            Add("VERPLAATSEN", "MOVE");
            Add("PAKKEN", "TAKE");
            Add("Gewicht", "Weight");
            Add("Conditie", "Condition");
            Add("Magazijn", "Magazine");
            Add("Munitie", "Ammo");
            Add("Herstel", "Heals");
            Add("Bloeding", "Bleeding");
            Add("Over", "Left");
            Add("Versheid", "Freshness");
            Add("Bedorven", "Spoiled");
            Add("Extra ruimte", "Extra space");
            Add("+{0} per hap", "+{0} per bite");
            Add("+{0} per slok", "+{0} per sip");
            Add("+{0} health", "+{0} health");
            Add("+{0} vakken", "+{0} slots");
            Add("Stopt alle bloedingen", "Stops all bleeding");
            Add("Stopt {0} bloeding", "Stops {0} bleed");
            Add("Geen bloeding", "Not bleeding");
            Add("Bloedt ({0})", "Bleeding ({0})");
            Add("BLOEDT", "BLEEDING");
            Add("BLOEDT x{0}", "BLEEDING x{0}");
            Add("MISSELIJK", "SICK");
            Add("HONGER", "HUNGRY");
            Add("DORST", "THIRSTY");
            Add("misselijk", "sick");
            Add("goed gevoed", "well fed");
            Add("Eten:", "Eating:");
            Add("Drinken:", "Drinking:");
            Add("Verbinden:", "Bandaging:");
            Add("Gebruiken:", "Using:");
            Add("Bezig", "Busy");
            Add("Zoek recepten", "Search recipes");
            Add("CATEGORIEËN", "CATEGORIES");
            Add("RECEPTEN", "RECIPES");
            Add("BLAUWDRUK", "BLUEPRINT");
            Add("VEREIST", "REQUIRED");
            Add("CRAFTEN", "CRAFT");
            Add("GEREEDSCHAP NODIG", "TOOL REQUIRED");
            Add("NIET GENOEG MATERIAAL", "NOT ENOUGH MATERIALS");
            Add("WACHTRIJ", "CRAFTING QUEUE");
            Add("Rechtermuisknop om te annuleren", "Right-click to cancel");
            Add("Maakt {0}", "Makes {0}");
            Add("Vereist {0}", "Requires {0}");
            Add("heb {0}", "have {0}");
            Add("Tijd", "Time");
            Add("Snel verplaatsen", "Quick move");
            Add("Alles", "All");
            Add("Loslaten om te laten vallen", "Release to drop");

            Add("Wapen", "Weapon");
            Add("Eten", "Food");
            Add("Drinken", "Drink");
            Add("Medisch", "Medical");
            Add("Grondstof", "Resource");
            Add("Grondstoffen", "Resources");
            Add("Kleding", "Clothing");
            Add("Gereedschap", "Tool");
            Add("Wapens", "Weapons");
            Add("Kapot", "Broken");
            Add("Deur openen", "Open door");
            Add("Deur sluiten", "Close door");

            // Blackwater
            Add("Van binnenuit vergrendeld", "Locked from the inside");
            Add("Sleutelkaart gebruiken", "Use keycard");
            Add("Kaartlezer heeft geen stroom", "Card reader has no power");
            Add("Deze deur is van binnenuit vergrendeld.", "This door is locked from the inside.");
            Add("De kaartlezer heeft geen stroom. Start de generator in de bunker.", "The card reader has no power. Start the generator in the bunker.");
            Add("Je hebt een sleutelkaart nodig.", "You need a keycard.");
            Add("Toegang verleend. De kaart is verbruikt.", "Access granted. The card is used up.");
            Add("Generator slaat aan...", "Generator is starting...");
            Add("Generator draait nog {0}", "Generator running: {0} left");
            Add("Generator moet afkoelen: {0}", "Generator cooling down: {0}");
            Add("Generator starten", "Start generator");
            Add("De generator is oververhit. Even wachten.", "The generator is overheated. Wait a bit.");
            Add("Blackwater heeft weer stroom. Dat heeft iedereen gehoord.", "Blackwater has power again. Everyone heard that.");
            Add("Geen stroom", "No power");
            Add("Geen stroom. Start de generator in de bunker.", "No power. Start the generator in the bunker.");
            Add("Lift is onderweg", "Elevator is moving");
            Add("De lift is onderweg.", "The elevator is moving.");
            Add("Lift is hier", "Elevator is here");
            Add("Lift roepen", "Call elevator");
            Add("Je bent hier: {0}", "You are here: {0}");
            Add("Naar {0}", "To {0}");
            Add("kelder", "basement");
            Add("begane grond", "ground floor");
            Add("verdieping 1", "floor 1");
            Add("verdieping 2", "floor 2");
            Add("controlecentrum", "control centre");
            Add("bovenste verdieping", "top floor");
            Add("Militaire kluiskist", "Military vault crate");
            Add("Sleutelkaart", "Keycard");
            Add("Pas van Blackwater. Opent één beveiligde deur, als er stroom is. Daarna is hij op.", "Blackwater pass. Opens one secured door while there is power. Then it is used up.");
            Add(" (klemt soms)", " (may jam)");
            Add("Je wapen klemt! Druk op R.", "Your weapon jammed! Press R.");
            Add("Dit wapen is al in topstaat", "This weapon is already in top condition");
            Add("Wapenonderhoud", "Weapon repair kit");
            Add("Olie, borstels en reserveveertjes. Sleep het op een wapen: +50% staat. Een versleten wapen klemt vaker.", "Oil, brushes and spare springs. Drag it onto a weapon: +50% condition. A worn weapon jams more often.");

            AddItems();
            AddConsole();
            AddBuilding();
        }

        private static void AddItems()
        {
            Add("Magazijn van {0} kogels. Gebruikt {1}.", "Holds {0} rounds. Uses {1}.");
            Add("Kogels voor het pistool.", "Rounds for the pistol.");
            Add("Kogels voor de AK-47.", "Rounds for the AK-47.");
            Add("Zware kogels voor het sniper geweer.", "Heavy rounds for the sniper rifle.");
            Add("7.62mm munitie", "7.62mm ammo");
            Add("Appel", "Apple");
            Add("Een rode appel. Vult een beetje en lest een beetje dorst.", "A red apple. A little food and a little water.");
            Add("Groene appel", "Green apple");
            Add("Zuur maar sappig.", "Sour but juicy.");
            Add("Blik voedsel", "Canned food");
            Add("Bonen in tomatensaus. Bederft niet. Twee happen.", "Beans in tomato sauce. Does not spoil. Two bites.");
            Add("Rauw vlees", "Raw meat");
            Add("Rauw eten maakt je misselijk. Beter eerst bakken.", "Eating it raw makes you sick. Better cook it first.");
            Add("Vis", "Fish");
            Add("Een hele vis. Fileer hem met een mes.", "A whole fish. Fillet it with a knife.");
            Add("Visfilet", "Fish fillet");
            Add("Rauwe visfilet. Bak hem voordat je hem eet.", "Raw fish fillet. Cook it before eating.");
            Add("Gebakken visfilet", "Cooked fish fillet");
            Add("Goed doorbakken. Vult flink.", "Well cooked. Very filling.");
            Add("Paddenstoel", "Mushroom");
            Add("Een eetbare bospaddenstoel.", "An edible forest mushroom.");
            Add("Rode paddenstoel", "Red mushroom");
            Add("Ziet er lekker uit...", "Looks tasty...");
            Add("Fles water", "Water bottle");
            Add("Schoon water. Drie slokken.", "Clean water. Three sips.");
            Add("Veldfles", "Canteen");
            Add("Een volle veldfles. Vijf slokken.", "A full canteen. Five sips.");
            Add("Frisdrank", "Soda");
            Add("Zoet en koolzuurhoudend. Geeft ook wat energie.", "Sweet and fizzy. Gives some energy too.");
            Add("Lege fles", "Empty bottle");
            Add("Kan later bijgevuld worden.", "Can be refilled later.");
            Add("Verband", "Bandage");
            Add("Stopt één bloeding en geeft een klein beetje health terug.", "Stops one bleed and restores a little health.");
            Add("Verbanddoos", "First aid kit");
            Add("Stopt alle bloedingen en herstelt flink wat health.", "Stops all bleeding and restores a lot of health.");
            Add("Hout", "Wood");
            Add("Gehakt hout. Basis voor veel recepten.", "Chopped wood. Used in many recipes.");
            Add("Tak", "Branch");
            Add("Een droge tak.", "A dry branch.");
            Add("Steen", "Stone");
            Add("Een handzame steen.", "A handy stone.");
            Add("Ducttape", "Duct tape");
            Add("Plakt alles aan elkaar.", "Sticks everything together.");
            Add("Slaapzak", "Sleeping bag");
            Add("Oude slaapzak. Goede stof voor verband.", "Old sleeping bag. Good cloth for bandages.");
            Add("Karabiner", "Carabiner");
            Add("Metalen haak.", "Metal hook.");
            Add("Bijl", "Hatchet");
            Add("Een kleine bijl.", "A small hatchet.");
            Add("Een kleine bijl. Hakt bomen veel sneller dan met je handen.", "A small hatchet. Chops trees much faster than your hands.");
            Add("Houweel", "Pickaxe");
            Add("Hakt steen en metaalerts uit rotsen.", "Mines stone and metal ore from rocks.");
            Add("Metaalerts", "Metal ore");
            Add("Ruw erts uit een ertsrots. Smelt het om tot metaalfragmenten.", "Raw ore from an ore rock. Smelt it into metal fragments.");
            Add("Metaalfragmenten", "Metal fragments");
            Add("Gesmolten metaal. Nodig voor metalen bouwdelen en gereedschap.", "Smelted metal. Needed for metal building parts and tools.");
            Add("Je gereedschap is kapot.", "Your tool broke.");
            Add("Admin: naar de dichtstbijzijnde rots/boom, of alles laten teruggroeien.", "Admin: go to the nearest rock/tree, or make everything grow back.");
            Add("Alle bomen en rotsen zijn terug.", "All trees and rocks are back.");
            Add("Gebruik: harvest stone|ore|tree|regrow", "Usage: harvest stone|ore|tree|regrow");
            Add("Niets gevonden.", "Nothing found.");
            Add("Geteleporteerd naar {0} (recht voor je).", "Teleported to {0} (straight ahead).");
            Add("Staat", "Condition");
            Add("Mes", "Knife");
            Add("Nodig om vis te fileren.", "Needed to fillet fish.");
            Add("Zaklamp", "Flashlight");
            Add("Een zaklamp.", "A flashlight.");
            Add("Aansteker", "Lighter");
            Add("Nodig om eten te bakken.", "Needed to cook food.");
            Add("Fakkel", "Torch");
            Add("Een zelfgemaakte fakkel.", "A homemade torch.");
            Add("Kampvuur", "Campfire");
            Add("Een set om een kampvuur te bouwen.", "A kit to build a campfire.");
            Add("Laarzen", "Boots");
            Add("Bewakersuniform", "Guard uniform");
            Add("Van een bewaker van Blackwater. Bewakers herkennen je pas van dichtbij, tot je schiet.", "Taken from a Blackwater guard. Guards only recognise you up close, until you shoot.");
            Add("Lichaam van bewaker", "Guard's body");
            Add("Stevige wandelschoenen.", "Sturdy hiking boots.");
            Add("Rugzak", "Backpack");
            Add("Kleine rugzak. Geeft 6 extra vakken.", "Small backpack. Adds 6 slots.");
            Add("Voedseltas", "Food bag");
            Add("Tas met veel ruimte. Geeft 9 extra vakken.", "Roomy bag. Adds 9 slots.");
            Add("Grote rugzak", "Large backpack");
            Add("Militaire rugzak. Geeft 12 extra vakken.", "Military backpack. Adds 12 slots.");
        }

        private static void AddBuilding()
        {
            Add("Bouwplan", "Building plan");
            Add("Houd vast en druk op de rechtermuisknop om te kiezen wat je bouwt. Linkermuisknop plaatst het.", "Hold it and press the right mouse button to choose what to build. Left mouse button places it.");
            Add("Hamer", "Hammer");
            Add("Slaan repareert een bouwdeel. Rechtermuisknop op een bouwdeel: upgraden, repareren of weghalen.", "Hitting repairs a building piece. Right mouse button on a piece: upgrade, repair or remove.");
            Add("Hoogwaardig metaal", "High quality metal");
            Add("Zuiver, hard staal. Nodig voor gepantserde bouwdelen.", "Pure, hard steel. Needed for armored building pieces.");
            Add("Twijgen", "Twig");
            Add("Hout", "Wood");
            Add("Steen", "Stone");
            Add("Metaal", "Metal");
            Add("Gepantserd", "Armored");
            Add("Een wankel frame van takken. Snel neer te zetten, valt bij de eerste klap om.", "A shaky frame of sticks. Quick to put up, falls over at the first blow.");
            Add("Planken op balken. Houdt handen en kleine wapens tegen.", "Planks on battens. Stops fists and small arms.");
            Add("Gemetselde muur. Sterk tegen bijna alles behalve explosieven.", "Masonry. Strong against almost everything except explosives.");
            Add("Plaatstaal in een stalen frame.", "Sheet metal in a steel frame.");
            Add("Dikke stalen platen op een kern van staal. Het sterkste dat je kunt bouwen.", "Thick steel plates on a steel core. The strongest thing you can build.");
            Add("Fundering", "Foundation");
            Add("Vierkante basis van 3 bij 3 meter. Elk gebouw begint hier; zet hem op vlakke grond.", "Square 3 by 3 metre base. Every building starts here; put it on level ground.");
            Add("Driehoekige fundering", "Triangle foundation");
            Add("Driehoekige basis voor schuine hoeken en ronde vormen.", "Triangular base for angled corners and round shapes.");
            Add("Funderingstrap", "Foundation steps");
            Add("Drie treden tegen de buitenkant van een fundering, zodat je er makkelijk op stapt.", "Three steps against the outside of a foundation so you can step onto it easily.");
            Add("Vloer", "Floor");
            Add("Vloer op de bovenkant van muren: de basis voor een volgende verdieping.", "Floor on top of walls: the base for the next storey.");
            Add("Driehoekige vloer", "Triangle floor");
            Add("Driehoekige vloer voor schuine hoeken.", "Triangular floor for angled corners.");
            Add("Vloerframe", "Floor frame");
            Add("Alleen de rand van een vloer. Laat ruimte voor een trap of een luik.", "Just the edge of a floor. Leaves room for stairs or a hatch.");
            Add("Vloer met trapgat", "Floor with stair opening");
            Add("Vloer met een opening die precies boven de bovenste trap uitkomt.", "Floor with an opening that lines up with the top of the stairs.");
            Add("Muur", "Wall");
            Add("Volle muur van 3 meter hoog. Vloeren en daken rusten op de bovenkant.", "Full 3 metre wall. Floors and roofs rest on top of it.");
            Add("Halve muur", "Half wall");
            Add("Muur van anderhalve meter: dekking om achter te staan.", "1.5 metre wall: cover to stand behind.");
            Add("Lage muur", "Low wall");
            Add("Muur tot heuphoogte. Goed als borstwering op een dak.", "Hip-high wall. Good as a parapet on a roof.");
            Add("Deuropening", "Doorway");
            Add("Muur met een opening voor een enkele deur.", "Wall with an opening for a single door.");
            Add("Muurframe", "Wall frame");
            Add("Brede opening voor een dubbele deur of een garagedeur.", "Wide opening for a double door or a garage door.");
            Add("Raamopening", "Window");
            Add("Muur met een raam op ooghoogte. Er passen tralies in.", "Wall with a window at eye height. Bars fit in it.");
            Add("Plat dak", "Flat roof");
            Add("Plat dak met een lage rand. Je kunt erop lopen.", "Flat roof with a low rim. You can walk on it.");
            Add("Schuin dak", "Sloped roof");
            Add("Dak dat anderhalve meter oploopt vanaf de muur waar het op rust.", "Roof that rises 1.5 metres from the wall it rests on.");
            Add("Driehoekig dak", "Triangle roof");
            Add("Driehoekig schuin dak, past op een driehoekige vloer.", "Triangular sloped roof, fits a triangle floor.");
            Add("Hoekdak", "Corner roof");
            Add("Hoekstuk dat aan twee kanten oploopt, voor de buitenhoek van een schuin dak.", "Corner piece that rises on two sides, for the outer corner of a sloped roof.");
            Add("Trap", "Stairs");
            Add("U-vormige trap naar de volgende verdieping. Laat de vloer erboven open of gebruik een vloer met trapgat.", "U-shaped stairs to the next storey. Leave the floor above open or use a floor with a stair opening.");
            Add("Helling", "Ramp");
            Add("Loopt anderhalve meter af vanaf de rand van een fundering of vloer.", "Slopes down 1.5 metres from the edge of a foundation or floor.");
            Add("Pilaar", "Pillar");
            Add("Staander op de hoek van een fundering of vloer.", "Post on the corner of a foundation or floor.");
            Add("Houten deur", "Wooden door");
            Add("Eenvoudige deur van planken. Open en dicht met de interactietoets.", "Simple plank door. Open and close it with the interact key.");
            Add("Versterkte deur", "Reinforced door");
            Add("Houten deur met stalen banden. Veel sterker dan een gewone houten deur.", "Wooden door with steel straps. Much stronger than a plain wooden door.");
            Add("Metalen deur", "Metal door");
            Add("Deur van plaatstaal in een stalen frame.", "Sheet metal door in a steel frame.");
            Add("Dubbele deur", "Double door");
            Add("Twee houten deuren met stalen banden voor een muurframe.", "Two strapped wooden doors for a wall frame.");
            Add("Garagedeur", "Garage door");
            Add("Brede stalen roldeur voor een muurframe.", "Wide steel roller door for a wall frame.");
            Add("Houten tralies", "Wooden bars");
            Add("Houten spijlen voor een raamopening.", "Wooden bars for a window.");
            Add("Metalen tralies", "Metal bars");
            Add("Stalen spijlen voor een raamopening. Je kunt er nog door schieten.", "Steel bars for a window. You can still shoot through them.");
            Add("Funderingen", "Foundations");
            Add("Vloeren", "Floors");
            Add("Muren", "Walls");
            Add("Deuropeningen", "Doorways");
            Add("Ramen", "Windows");
            Add("Daken", "Roofs");
            Add("Trappen", "Stairs");
            Add("Hellingen", "Ramps");
            Add("Steunen", "Supports");
            Add("Deuren", "Doors");
            Add("Opslag", "Storage");
            Add("Werkplaats", "Utility");
            Add("Verdediging", "Defensive");
            Add("Meubels", "Furniture");
            Add("BOUWPLANNEN", "BLUEPRINTS");
            Add("Q / E: categorie  ·  pijltjes: kiezen  ·  Enter of klik: selecteren  ·  Rechtermuisknop / Esc: sluiten", "Q / E: category  ·  arrows: browse  ·  Enter or click: select  ·  Right mouse / Esc: close");
            Add("Nog niets in deze categorie. Dit komt in een volgende bouwfase.", "Nothing in this category yet. It comes in a later building phase.");
            Add("B {0} m  ·  H {1} m  ·  D {2} m", "W {0} m  ·  H {1} m  ·  D {2} m");
            Add("Start als {0} ({1} HP). Met de hamer te upgraden tot {2} ({3} HP).", "Starts as {0} ({1} HP). Upgrade with the hammer up to {2} ({3} HP).");
            Add("Vaste uitvoering: {0} ({1} HP).", "Fixed build: {0} ({1} HP).");
            Add("NODIG", "NEEDED");
            Add("HEB", "HAVE");
            Add("{0} te weinig", "{0} short");
            Add("Ontgrendeld  ·  Kan gebouwd worden", "Unlocked  ·  Can be built");
            Add("Ontgrendeld  ·  Ontbreekt: {0}", "Unlocked  ·  Missing: {0}");
            Add("SELECTEREN", "SELECT");
            Add("Upgraden naar {0}", "Upgrade to {0}");
            Add("Volledig repareren", "Repair fully");
            Add("Net beschadigd: wacht even met repareren.", "Recently damaged: wait a moment before repairing.");
            Add("Geeft {0}% van de grondstoffen terug.", "Returns {0}% of the resources.");
            Add("Alleen je eigen bouwdelen, tot {0} minuten na het plaatsen.", "Only your own pieces, up to {0} minutes after placing.");
            Add("Weghalen", "Remove");
            Add("Rechtermuisknop / Esc: sluiten", "Right mouse / Esc: close");
            Add("Rechtermuisknop: kies wat je wilt bouwen", "Right mouse button: choose what to build");
            Add("Linkermuisknop: plaatsen  ·  [{0}] draaien  ·  Rechtermuisknop: bouwplannen", "Left mouse: place  ·  [{0}] rotate  ·  Right mouse: blueprints");
            Add("Richt op de grond of naast een fundering", "Aim at the ground or next to a foundation");
            Add("Richt op een plek waar dit aan een ander bouwdeel past", "Aim at a spot where this fits onto another piece");
            Add("Linkermuisknop: repareren  ·  Rechtermuisknop: upgraden, repareren of weghalen", "Left mouse: repair  ·  Right mouse: upgrade, repair or remove");
            Add("Richt op een bouwdeel", "Aim at a building piece");
            Add("[E] Deur openen", "[E] Open door");
            Add("[E] Deur sluiten", "[E] Close door");
            Add("Onbekend bouwdeel.", "Unknown building piece.");
            Add("Moet vastzitten aan een ander bouwdeel.", "Must be attached to another piece.");
            Add("Hier staat al iets.", "Something is already here.");
            Add("Er staat iemand in de weg.", "Someone is in the way.");
            Add("De wereld is nog niet klaar.", "The world is not ready yet.");
            Add("Kan niet in het water bouwen.", "Can't build in water.");
            Add("Te diep in de grond.", "Too deep in the ground.");
            Add("Te steil of te hoog boven de grond.", "Too steep or too high above the ground.");
            Add("Er staat een boom in de weg.", "A tree is in the way.");
            Add("Er ligt iets in de weg.", "Something is in the way.");
            Add("Dit gebied is van iemand anders.", "This area belongs to someone else.");
            Add("Te ver weg.", "Too far away.");
            Add("Niet genoeg grondstoffen.", "Not enough resources.");
            Add("Niet genoeg grondstoffen om te repareren.", "Not enough resources to repair.");
            Add("Je kunt alleen je eigen bouwdelen kort na het plaatsen weghalen.", "You can only remove your own pieces shortly after placing them.");
            Add("Gebouwen geladen: {0} bouwdelen.", "Buildings loaded: {0} pieces.");

            // Territory, upkeep, deployables.
            Add("Territory Core", "Territory Core");
            Add("TERRITORY CORE", "TERRITORY CORE");
            Add("Kast die het land eromheen claimt: binnen de straal bouwen alleen geautoriseerde spelers. Leg grondstoffen erin om het onderhoud te betalen, anders vervalt je gebouw.",
                "Cabinet that claims the land around it: inside its radius only authorized players can build. Put resources in it to pay the upkeep, or your building decays.");
            Add("Kleine houten kist", "Small wooden box");
            Add("Kist van planken met stalen hoeken. Twaalf vakken opslag.", "Plank box with steel corners. Twelve slots of storage.");
            Add("Grote houten kist", "Large wooden box");
            Add("Grote kist met stalen banden. Dertig vakken opslag.", "Large box with steel bands. Thirty slots of storage.");
            Add("[E] Kist openen", "[E] Open box");
            Add("[E] Territory Core openen", "[E] Open Territory Core");
            Add("[E] Autoriseren op de Territory Core", "[E] Authorize on the Territory Core");
            Add("Je bent geautoriseerd: je mag hier bouwen.", "You are authorized: you can build here.");
            Add("Deze Territory Core heeft geen plek meer.", "This Territory Core has no room left.");
            Add("Iedereen is van de Territory Core gehaald.", "Everyone was removed from the Territory Core.");
            Add("Je bent niet meer geautoriseerd.", "You are no longer authorized.");
            Add("Zet dit op een fundering of vloer.", "Place this on a foundation or floor.");
            Add("Te dicht bij een ander territorium.", "Too close to another territory.");
            Add("Richt op een fundering of vloer", "Aim at a foundation or floor");
            Add("Richt op een fundering, vloer of de grond", "Aim at a foundation, floor or the ground");
            Add("Geautoriseerd: {0} speler(s)", "Authorized: {0} player(s)");
            Add("jij ook", "including you");
            Add("Bouwrecht binnen {0} m", "Building rights within {0} m");
            Add("Onderhoud: niets nodig", "Upkeep: nothing needed");
            Add("Onderhoud per dag: {0}", "Upkeep per day: {0}");
            Add("Niet betaald: het gebouw vervalt! Leg grondstoffen in de core.", "Not paid: the building is decaying! Put resources in the core.");
            Add("Beschermd tegen verval: {0} u {1} min", "Protected from decay: {0} h {1} min");
            Add("Autorisatie intrekken", "Remove my authorization");
            Add("Beschermingstijd wordt berekend...", "Calculating protection time...");
            Add("Je mag hier daarna niet meer bouwen.", "You can no longer build here afterwards.");
            Add("Iedereen verwijderen", "Clear authorization list");
            Add("Haalt alle spelers van de lijst, jezelf ook.", "Removes every player from the list, including you.");
            Add("Opslag: {0} vakken. Open met de interactietoets.", "Storage: {0} slots. Open it with the interact key.");
            Add("Leg hout, steen of metaal in de core om het onderhoud te betalen.", "Put wood, stone or metal in the core to pay the upkeep.");
            Add("[E] Op slot", "[E] Locked");
            Add("Op slot.", "Locked.");
            Add("[E] Oven openen", "[E] Open furnace");
            Add("Geen brandstof: leg hout in de oven.", "No fuel: put wood in the furnace.");
            Add("Je hebt een werkbank in de buurt nodig.", "You need a workbench nearby.");
            Add("Dit slot is niet van jou.", "This lock is not yours.");
            Add("Slot geplaatst: alleen wie hier geautoriseerd is kan erin.", "Lock placed: only players authorized here can open it.");
            Add("Slot verwijderd.", "Lock removed.");
            Add("RESPAWN BIJ SLAAPZAK", "RESPAWN AT SLEEPING BAG");
            Add("OVEN", "FURNACE");
            Add("Hout is brandstof. Metaalerts wordt metaalfragmenten; als er geen erts meer is, worden 10 fragmenten 1 hoogwaardig metaal.", "Wood is fuel. Metal ore becomes metal fragments; once the ore is gone, 10 fragments become 1 high quality metal.");
            Add("De oven brandt.", "The furnace is burning.");
            Add("De oven is uit.", "The furnace is off.");
            Add("UITZETTEN", "TURN OFF");
            Add("AANZETTEN", "TURN ON");
            Add("Slot plaatsen", "Add a lock");
            Add("Alleen wie hier geautoriseerd is kan het dan openen.", "Only players authorized here can open it then.");
            Add("Slot verwijderen", "Remove the lock");
            Add("Je krijgt het metaal terug.", "You get the metal back.");
            Add("Werkbank nodig binnen {0} m.", "Needs a workbench within {0} m.");
            Add("Werkbank", "Workbench");
            Add("Oven", "Furnace");
            Add("Lantaarnpaal", "Lantern post");
            Add("Zware werkbank met bankschroef en gereedschap. Binnen 30 m ervan kun je metalen en gepantserde bouwdelen maken.", "Heavy workbench with a vise and tools. Within 30 m of it you can build metal and armored parts.");
            Add("Stenen smeltoven. Leg hout als brandstof en metaalerts erin en zet hem aan: erts wordt metaalfragmenten, daarna worden fragmenten hoogwaardig metaal.", "Stone smelting furnace. Put in wood as fuel and metal ore, then turn it on: ore becomes metal fragments, then fragments become high quality metal.");
            Add("Houten paal met een lantaarn. Gaat vanzelf aan als het donker wordt.", "Wooden post with a lantern. Turns on by itself when it gets dark.");
            Add("Leg je slaapzak neer: na je dood kun je hier opnieuw beginnen (met een wachttijd tussen twee keer).", "Lay down your sleeping bag: after dying you can respawn here (with a cooldown between uses).");
        }

        private static void AddConsole()
        {
            Add("SWEEP CONSOLE  ·  typ 'help' voor commando's  ·  ` of F1 om te sluiten", "SWEEP CONSOLE  ·  type 'help' for commands  ·  ` or F1 to close");
            Add("Onbekend commando: {0}. Typ 'help'.", "Unknown command: {0}. Type 'help'.");
            Add("Fout: {0}", "Error: {0}");
            Add("Commando's:", "Commands:");
            Add("Laat alle commando's zien.", "Shows all commands.");
            Add("Maakt de console leeg.", "Clears the console.");
            Add("Start een server. Zonder 'lan' krijg je een servercode (je IP blijft verborgen).", "Starts a server. Without 'lan' you get a server code (your IP stays hidden).");
            Add("Verbind met een server via servercode.", "Connects to a server with a server code.");
            Add("Verbind direct met een LAN-server via IP (poort {0}).", "Connects directly to a LAN server by IP (port {0}).");
            Add("Verlaat de server en ga terug naar het menu.", "Leaves the server and returns to the menu.");
            Add("Laat de servercode van jouw server zien en kopieert hem.", "Shows and copies your server code.");
            Add("Laat de verbinding en spelers zien.", "Shows the connection and players.");
            Add("Laat de huidige fps zien.", "Shows the current fps.");
            Add("Gebruik: {0}", "Usage: {0}");
            Add("  {0}  -  {1}", "  {0}  -  {1}");
            Add("Geen servercode. Start eerst een server met 'host'.", "No server code. Start a server with 'host' first.");
            Add("Servercode: {0} (gekopieerd)", "Server code: {0} (copied)");
            Add("Niet verbonden.", "Not connected.");
            Add("Rol: {0}", "Role: {0}");
            Add("Spelers: {0}", "Players: {0}");
            Add("{0}  (jij)", "{0}  (you)");
            Add("Game is nog niet klaar.", "Game is not ready yet.");
            Add("Servercode {0}", "Server code {0}");
            Add("SERVERCODE {0}", "SERVER CODE {0}");
            Add("Opent de Steam-overlay om vrienden uit te nodigen voor jouw server.", "Opens the Steam overlay to invite friends to your server.");
            Add("Je zit niet in een server met servercode.", "You are not in a server with a server code.");
            Add("Steam-uitnodiging geopend. Werkt de overlay niet? Vrienden kunnen ook via je Steam-profiel op 'Deelnemen aan spel' klikken.", "Steam invite opened. Overlay not working? Friends can also click 'Join game' on your Steam profile.");
            Add("Laat je Steam-naam en SteamID zien.", "Shows your Steam name and SteamID.");
            Add("Steam is niet actief.", "Steam is not running.");
            Add("Admin: lijst met spelers, SteamID's en ping.", "Admin: list players, SteamIDs and ping.");
            Add("Admin: speler van de server gooien.", "Admin: kick a player.");
            Add("Admin: speler permanent verbannen.", "Admin: permanently ban a player.");
            Add("Admin: ban opheffen.", "Admin: lift a ban.");
            Add("Admin: banlijst bekijken.", "Admin: show the ban list.");
            Add("Admin: teleporteren.", "Admin: teleport.");
            Add("Admin: vliegen door muren aan/uit.", "Admin: toggle flying through walls.");
            Add("Admin: alleen toegestane spelers toelaten.", "Admin: only allow listed players.");
            Add("Host: admins beheren.", "Host: manage admins.");
            Add("Admin: item geven (wapens krijgen 3 magazijnen).", "Admin: give an item (weapons come with 3 magazines).");
            Add("Admin: lijst met alle items.", "Admin: list all items.");
            Add("Admin: wereld bekijken of wisselen (opslag per server).", "Admin: show or switch the world (saves per server).");
            Add("Admin: wereld-seed bekijken of instellen (na herstart).", "Admin: show or set the world seed (after restart).");
            Add("Admin: tijd van de dag bekijken of zetten (0-24).", "Admin: show or set the time of day (0-24).");
            Add("time [uur]", "time [hour]");
            Add("Tijd: {0}.", "Time: {0}.");
            Add("Tijd gezet op {0}.", "Time set to {0}.");
            Add("Gebruik: time <uur 0-24>, bijvoorbeeld time 21.5", "Usage: time <hour 0-24>, for example time 21.5");
            Add("Admin: alle spelers nu opslaan.", "Admin: save all players now.");
            Add("Admin: volledig genezen, eten en drinken vol.", "Admin: fully heal, fill food and water.");
            Add("Admin: speler doden.", "Admin: kill a player.");

            Add("Dit commando is alleen voor admins.", "This command is for admins only.");
            Add("Spelers {0}:", "Players {0}:");
            Add("Je kunt de host niet kicken.", "You cannot kick the host.");
            Add("Geen reden opgegeven.", "No reason given.");
            Add("{0} is gekickt: {1}", "{0} was kicked: {1}");
            Add("Je kunt jezelf niet bannen.", "You cannot ban yourself.");
            Add("SteamID {0} is verbannen.", "SteamID {0} is banned.");
            Add("Je kunt de host niet bannen.", "You cannot ban the host.");
            Add("Deze speler heeft geen SteamID. Gebruik kick.", "This player has no SteamID. Use kick.");
            Add("{0} is verbannen: {1}", "{0} was banned: {1}");
            Add("SteamID {0} is niet meer verbannen.", "SteamID {0} is no longer banned.");
            Add("Die SteamID staat niet op de banlijst.", "That SteamID is not on the ban list.");
            Add("Er staan geen spelers op de banlijst.", "There are no players on the ban list.");
            Add("Banlijst:", "Ban list:");
            Add("Geteleporteerd naar {0}.", "Teleported to {0}.");
            Add("Speler is nog niet gespawned.", "Player has not spawned yet.");
            Add("{0} is geteleporteerd naar {1}.", "{0} was teleported to {1}.");
            Add("Noclip voor {0}: aan", "Noclip for {0}: on");
            Add("Noclip voor {0}: uit", "Noclip for {0}: off");
            Add("Noclip aangezet door {0}.", "Noclip turned on by {0}.");
            Add("Noclip uitgezet door {0}.", "Noclip turned off by {0}.");
            Add("Whitelist staat aan. Iedereen die nu online is staat erop.", "Whitelist is on. Everyone online now is on it.");
            Add("Whitelist staat uit.", "Whitelist is off.");
            Add("SteamID {0} staat op de whitelist.", "SteamID {0} is on the whitelist.");
            Add("SteamID {0} is van de whitelist gehaald.", "SteamID {0} was removed from the whitelist.");
            Add("Whitelist (aan): {0}", "Whitelist (on): {0}");
            Add("Whitelist (uit): {0}", "Whitelist (off): {0}");
            Add("leeg", "empty");
            Add("Admins: {0}", "Admins: {0}");
            Add("alleen de host", "only the host");
            Add("Alleen de host kan admins toevoegen of verwijderen.", "Only the host can add or remove admins.");
            Add("SteamID {0} is nu admin.", "SteamID {0} is now an admin.");
            Add("SteamID {0} is geen admin meer.", "SteamID {0} is no longer an admin.");
            Add("{0} gegeven aan {1}.", "Gave {0} to {1}.");
            Add("Items: {0}", "Items: {0}");
            Add("Wereld: {0}. Spelers worden opgeslagen in {1}", "World: {0}. Players are saved in {1}");
            Add("Wereld is nu '{0}'. Geldt voor spelers die opnieuw verbinden.", "World is now '{0}'. Applies to players who reconnect.");
            Add("Wereld-seed: {0}. Na herstart: {1}.", "World seed: {0}. After restart: {1}.");
            Add("Gebruik: seed <getal> of seed random", "Usage: seed <number> or seed random");
            Add("Nieuwe seed {0} opgeslagen. De wereld verandert na een herstart van de server.", "New seed {0} saved. The world changes after a server restart.");
            Add("Wilde natuur", "Wild finds");
            Add("{0} is genezen.", "{0} was healed.");
            Add("{0} is gedood.", "{0} was killed.");
            Add("Geen speler met #{0}.", "No player with #{0}.");
            Add("Geen speler gevonden met '{0}'. Typ 'players' voor de lijst.", "No player found matching '{0}'. Type 'players' for the list.");
            Add("Meerdere spelers gevonden, gebruik #nummer:", "Several players found, use #number:");
            Add("{0} heeft geen SteamID.", "{0} has no SteamID.");
            Add("Alle spelers zijn opgeslagen.", "All players saved.");
            Add("{0} is de server binnengekomen.", "{0} joined the server.");
            Add("{0} heeft de server verlaten.", "{0} left the server.");

            Add("Steam-verificatie duurde te lang. Probeer opnieuw.", "Steam verification took too long. Try again.");
            Add("Server is vol.", "Server is full.");
            Add("Ongeldige verbinding.", "Invalid connection.");
            Add("Andere game-versie. Server: {0}, jij: {1}.", "Different game version. Server: {0}, you: {1}.");
            Add("Steam moet aanstaan om te kunnen spelen.", "Steam must be running to play.");
            Add("Whitelist staat aan: speel met Steam aan.", "Whitelist is on: play with Steam running.");
            Add("Server kan Steam niet controleren.", "Server cannot verify Steam.");
            Add("Je bent al aan het verbinden.", "You are already connecting.");
            Add("Steam-verificatie mislukt.", "Steam verification failed.");
            Add("Gekickt: {0}", "Kicked: {0}");
            Add("Je bent verbannen: {0}", "You are banned: {0}");
            Add("Je bent verbannen van deze server: {0}", "You are banned from this server: {0}");
            Add("Je staat niet op de whitelist van deze server.", "You are not on this server's whitelist.");
            Add("Je bent ergens anders ingelogd.", "You logged in somewhere else.");
            Add("Steam kon je account niet bevestigen.", "Steam could not confirm your account.");
            Add("Steam-sessie is niet meer geldig.", "Steam session is no longer valid.");
            Add("Verbinden met de server is mislukt.", "Could not connect to the server.");
            Add("Server is nog niet klaar.", "Server is not ready yet.");
            Add("Verbinding met de server verbroken.", "Lost connection to the server.");
            Add("Niet verbonden met een server.", "Not connected to a server.");
            Add("SERVER STARTEN", "STARTING SERVER");
            Add("VERBINDEN", "CONNECTING");
        }
    }
}
