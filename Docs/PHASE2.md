# Sweep – Fase 2: First-person multiplayer prototype

First-person speler, karakter met animaties, play-test map en multiplayer met Netcode for GameObjects.

## Starten

1. Open het project in Unity en wacht tot alles gecompileerd is (Console: 0 errors).
2. Menu **Sweep → Build Play-Test Map**. Dit maakt:
   - `Assets/_Project/Scenes/PlayTest/PlayTest.unity` (wordt ook aan Build Settings toegevoegd)
   - `Assets/_Project/Prefabs/Player/Player.prefab`
   - `Assets/_Project/ScriptableObjects/Player/PlayerMovementSettings.asset` en `FootstepLibrary.asset`
   - materialen in `Assets/_Project/World/PlayTest/Materials`
   - de layer `Viewmodel`
3. Druk op Play → **Play** → kies **Sweep Play-test · Host** → **Connect**. Je bent dan zelf de server en speler.

## Besturing

| Toets | Actie |
|---|---|
| W A S D | Lopen (achteruit en zijwaarts iets langzamer) |
| Left Shift | Sprinten (alleen vooruit, niet gehurkt) |
| C | Hurken (toggle, je staat niet op onder een plafond) |
| Space | Springen (vanuit hurken: eerst opstaan) |
| Muis | Rondkijken |
| Esc | Pauzemenu (Verder / Server verlaten) |

Toetsen komen uit **Settings → Controls**, dus aangepaste toetsen werken meteen.
Muisgevoeligheid, invert, FOV en effectvolume komen ook uit Settings.

## Camera

Altijd locked first person, geen third person, geen toggle, geen peek.
De camera zit op ooghoogte (1,62 m staand, 1,0 m gehurkt) en heeft geen head bob,
alleen een kleine dip bij landen. Bewegen voel je via het wapen in beeld (viewmodel).
Het viewmodel wordt met een aparte overlay-camera getekend, zodat het wapen niet door muren steekt.

## Scripts (`Assets/_Project/Scripts/Player`)

| Script | Taak |
|---|---|
| `PlayerController` | Regelt de volgorde per frame: input → kijken → bewegen → animaties → voetstappen |
| `LocalPlayerInput` | Leest toetsenbord en muis en maakt er een `PlayerInputState` van |
| `PlayerInputState` | Struct met alle input van één frame |
| `PlayerMotor` | Beweging met CharacterController: lopen, sprinten, hurken, springen, zwaartekracht |
| `PlayerMovementSettings` | Alle snelheden en hoogtes als asset, aan te passen zonder code |
| `FirstPersonLook` | Muis-look, FOV uit Settings, kleine FOV-boost bij sprinten, landingsdip |
| `ViewmodelAnimator` | Wapen-sway, bob, sprint-pose, hurk-offset, spring/land-kick |
| `CharacterBodyAnimator` | Placeholder-lichaam: benen/armen zwaaien, hurken, hoofd volgt kijkrichting |
| `FootstepAudio` + `FootstepLibrary` + `SurfaceMaterial` | Voetstappen per ondergrond |
| `PlayerSpawner` | Spawnt de speler op een willekeurig SpawnPoint |
| `KeyNames` | Zet de opgeslagen toetsnamen om naar Input System toetsen |

## Waarom zo (keuzes)

- **Input als struct.** De motor krijgt alleen een `PlayerInputState`. Straks stuurt de client die struct naar de server,
  en de server draait dezelfde `PlayerMotor.Tick`. Zo wordt de server de baas over beweging (anti-cheat) zonder de motor te herschrijven.
- **CharacterController** in plaats van Rigidbody: voorspelbaar, makkelijk opnieuw af te spelen voor client-side prediction.
- **Lichaam zichtbaar als schaduw.** Je eigen lichaam tekent alleen een schaduw, andere spelers zien straks het hele model.
- **Placeholder-modellen** zijn blokken. Die vervangen we later door echte modellen en animaties (bijv. Mixamo),
  `CharacterBodyAnimator` kan dan door een Animator worden vervangen.
- **Servers.** De nep-serverlijst is vervangen door één server: Sweep Play-test. Join laadt de PlayTest scène.

## Play-test map

200 × 200 m gras met grid (1 m vakken), een grindweg, betonnen plein, springblokken (0,5 / 1 / 1,5 m),
hellingen (15° / 30° / 45°), trap (0,18 m per tree) naar een metalen platform, kruiptunnel (1,3 m hoog),
dekkingsmuren, een container, een klein gebouw met deur, bomen en onzichtbare randmuren.
Elke ondergrond heeft een eigen voetstapgeluid.

## Multiplayer

- **Netcode for GameObjects 3.2.1** met Unity Transport, poort **7777** (UDP).
- Serverlijst:
  - **Sweep Play-test · Host**: start een server op jouw pc en je speelt zelf mee.
  - **Sweep Play-test · Join 127.0.0.1**: verbindt met een host. Ander adres: start de game met `-connect <ip>`.
- Max 16 spelers, 8 spawnpunten.
- Host stopt → iedereen gaat terug naar het hoofdmenu. Verbinding mislukt → ook terug naar het menu.

### Hoe de beweging werkt (server authority)

1. De client leest zijn input en stuurt die elk frame naar de server (`SubmitInputRpc`): bewegen, kijkrichting, sprint/hurk/spring en de frametijd.
2. De client voert dezelfde input meteen zelf uit (prediction), zodat bewegen direct aanvoelt.
3. De server voert de input uit met dezelfde `PlayerMotor` en stuurt de echte positie terug (`PlayerNetState`).
4. De client zet zich op de serverpositie en speelt de inputs die nog onderweg zijn opnieuw af (reconciliation).
5. Andere spelers zie je 100 ms vertraagd en vloeiend geïnterpoleerd.

### Anti-cheat in deze fase

- Alleen de eigenaar van een speler mag input voor die speler sturen.
- De server bepaalt de positie; een client kan zichzelf niet verplaatsen.
- Speedhack: de server telt hoeveel echte tijd er verstreken is (tijdbudget) en accepteert niet meer beweegtijd dan dat.
- Input wordt gecontroleerd: geen NaN/oneindig, bewegingsrichting maximaal 1, kijkhoek maximaal 89°.

### Testen met twee spelers op één pc

1. **Sweep → Build Windows Test Client** (eenmalig, of na wijzigingen). De build komt in `Builds/Windows/`.
2. **Sweep → Run Windows Test Client** start die build in een venster (Alt+Enter wisselt fullscreen/venster).
3. In Unity: Play → **Host**. In de build: Play → **Join 127.0.0.1**.

### Met teamgenoten

- Op hetzelfde netwerk: de host geeft zijn lokale IP (bijv. `192.168.x.x`); de ander start met `-connect 192.168.x.x`.
- Via internet: poort 7777 UDP doorzetten op de router van de host, of later Unity Relay toevoegen (geen port forwarding nodig).

## Volgende stap

- Unity Relay + Lobby zodat je zonder port forwarding samen kunt spelen.
- IP-adres invullen in de serverbrowser in plaats van via `-connect`.
- Echte animaties (Mixamo) voor springen en vallen, en een echt wapenmodel.

## Steam, spelers en serverbeheer

- **Steam (Steamworks.NET, test-App-ID 480):** Steam moet open staan. Je naam en avatar komen van Steam.
- **Verificatie:** de client stuurt een Steam-sessieticket mee; de host controleert dat bij Steam (`BeginAuthSession`) voordat je spawnt. In editor/development builds mag hetzelfde Steam-account twee keer joinen (handig om lokaal te testen); in release builds wordt de oude sessie gekickt.
- **Serverbestanden:** `%USERPROFILE%\AppData\LocalLow\Reusla Entertainment\Sweep\server\`
  - `serverconfig.json`: `whitelistEnabled`, `whitelist` en `admins` (SteamID's)
  - `bans.json`: banlijst
- **Spelerslijst:** houd **Tab** ingedrukt (naam, avatar, ping, admin).
- **Steam-uitnodigen:** `invite` in de console, of vrienden klikken in Steam op "Deelnemen aan spel". Met App-ID 480 werkt dat alleen als Sweep al open staat; met een eigen App-ID werkt het volledig.

### Console-commando's (admin)

| Commando | Wat |
|---|---|
| `players` | spelers met SteamID en ping |
| `kick <speler> [reden]` | speler kicken |
| `ban <speler/steamid> [reden]` / `unban <steamid>` / `bans` | bannen |
| `tp <speler>` · `tp <speler> <naar>` · `tp <x> <y> <z>` | teleporteren |
| `noclip [speler]` | vliegen aan/uit (Shift = sneller) |
| `whitelist on/off/add/remove/list` | whitelist |
| `admin add/remove/list` | admins (alleen host) |

Spelers kies je met een deel van de naam, de SteamID of `#nummer` (zie `players`). De host is altijd admin.
