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
            Add("Gedood door {0} met {1} ({2} m, headshot)", "Killed by {0} with {1} ({2} m, headshot)");
            Add("Gedood door {0} met {1} ({2} m)", "Killed by {0} with {1} ({2} m)");
            Add("{0} heeft {1} gedood met {2} ({3} m, headshot)", "{0} killed {1} with {2} ({3} m, headshot)");
            Add("{0} heeft {1} gedood met {2} ({3} m)", "{0} killed {1} with {2} ({3} m)");
            Add("{0} is doodgegaan.", "{0} died.");
            Add("{0} is doodgebloed.", "{0} bled out.");
            Add("{0} is uitgedroogd.", "{0} died of thirst.");
            Add("{0} is verhongerd.", "{0} starved to death.");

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

            AddItems();
            AddConsole();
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
            Add("Stevige wandelschoenen.", "Sturdy hiking boots.");
            Add("Rugzak", "Backpack");
            Add("Kleine rugzak. Geeft 6 extra vakken.", "Small backpack. Adds 6 slots.");
            Add("Voedseltas", "Food bag");
            Add("Tas met veel ruimte. Geeft 9 extra vakken.", "Roomy bag. Adds 9 slots.");
            Add("Grote rugzak", "Large backpack");
            Add("Militaire rugzak. Geeft 12 extra vakken.", "Military backpack. Adds 12 slots.");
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
