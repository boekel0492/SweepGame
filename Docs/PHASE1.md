# Sweep · Phase 1: fundament en UI

Dit document legt uit hoe het Phase 1-fundament in elkaar zit en welke keuzes we hebben gemaakt.
Lees het één keer door voordat je in het project gaat werken.

## Eerste keer openen

1. Open het project in **Unity 6 LTS** (template Universal 3D / URP).
2. Wacht tot alle scripts gecompileerd zijn. De Console mag geen rode fouten tonen.
3. Kies in het menu **Sweep → Setup Phase 1 (create missing)**. Dit doet het volgende:
   - het stelt de import-instellingen van de UI-afbeeldingen in;
   - het maakt `Resources/Sweep/SweepPanelSettings.asset` aan (UI-schaal op basis van 1920×1080, *Expand*);
   - het maakt `ScriptableObjects/CreditsData.asset` aan;
   - het maakt de scenes `Startup`, `MainMenu`, `Loading` en `GameplayPlaceholder` aan;
   - het zet die scenes in de Build Settings, met Startup als eerste.
4. Druk op **Play**. Het spel start altijd in de Startup-scene, ook als je een andere scene open hebt.
   Dat kan je per persoon uitzetten via **Sweep → Play From Startup Scene**.

Je hoeft het setup-menu maar één keer uit te voeren. Wil je de scenes opnieuw laten genereren, kies dan
**Sweep → Rebuild Phase 1 Scenes**. Let op: dat overschrijft de scenes.

## Structuur

```
Assets/_Project/
  Art/UI/                 logo's, overlays, iconen
  Art/Environment/        achtergrond van het menu, mist
  Fonts/                  Montserrat Medium / Bold / ExtraBold
  Resources/Sweep/        PanelSettings, theme, overlay-stijl (via Resources geladen door GameRoot)
  Scenes/                 Startup / MainMenu / Loading / Gameplay
  ScriptableObjects/      CreditsData (namen invullen in de Inspector)
  Scripts/
    Core/                 GameRoot (blijft altijd bestaan), GameInfo, FpsCounter
    Settings/             GameSettings (data), SettingsService (laden/opslaan/toepassen)
    SceneManagement/      SceneLoader, LoadingRequest, SceneNames
    Networking/           interfaces + placeholders (nog geen echte netwerkverbindingen)
    UI/Core/              SceneUIController, UIScreen, ScreenStack, ScreenFader, UIUtil
    UI/Components/        SweepDropdown, SweepSlider, SweepSwitch, Spinner, Toast
    UI/<Scherm>/          één map per scherm
  UI/Styles/              SweepTheme.uss (design system), Screens.uss (layouts)
  UI/Layouts/             .uxml per scene
  Editor/                 setup-menu (Sweep/…)
```

## Belangrijke keuzes

| Onderwerp | Keuze | Waarom |
|---|---|---|
| UI-systeem | **UI Toolkit** (UXML + USS) | De bestanden zijn tekst, dus makkelijk te mergen met 3 mensen. USS ondersteunt ronde hoeken en transitions, en sluit aan op de HTML-mockups. Tekst gebruikt TextCore, dezelfde tekst-engine als TextMeshPro. |
| Fonts | Montserrat-TTF's direct in USS | Aparte bestanden per gewicht. Geen font-assets nodig. |
| Schaal | PanelSettings *Scale With Screen Size* 1920×1080, **Expand** | 1080p, 1440p en 4K schalen 1-op-1 mee. Op 16:10 en 21:9 krijg je extra ruimte, zodat elementen niet overlappen. |
| Schermen | Server browser, settings en credits zijn **panels binnen MainMenu** | Wisselen gaat direct, zonder dat er een scene geladen hoeft te worden. Back en Esc werken via `ScreenStack`. |
| Scenewissel | Alleen via `GameRoot.Instance.Scenes` | Fades en het loadingscherm werken dan overal hetzelfde. Roep `SceneManager` nooit direct aan. |
| Loadingscherm | Eigen scene, echte `LoadSceneAsync`-voortgang | De balk loopt soepel mee, maar nooit vóór de echte voortgang uit. Je kunt het hergebruiken met een `LoadingRequest`. |
| Settings | JSON in `Application.persistentDataPath/settings.json` | Beter leesbaar en uit te breiden dan PlayerPrefs, en makkelijk te versioneren. |
| URP-instellingen | Runtime-**kopie** van de URP-asset | Grafische opties veranderen nooit de gedeelde project-asset. Dat voorkomt merge-conflicten. |
| Multiplayer | `IServerListProvider` en `IConnectionService` | Het menu kent alleen deze interfaces. De netwerklaag vervangt later alleen de placeholder-implementatie. |
| Assembly definitions | `Sweep.Runtime` en `Sweep.Editor` | Compileert sneller en zorgt dat editor-code gescheiden blijft van runtime-code. |

## Een setting toevoegen

1. Voeg een veld toe in `GameSettings` met een default-waarde. Voeg er indien nodig een clamp voor toe in `Sanitize()`.
2. Pas het toe in `SettingsService.ApplyRuntime()`. Voor gameplay-instellingen hoeft dat niet: gameplay leest die zelf via `Settings.Current` of het event `Settings.Applied`.
3. Voeg één regel toe in de juiste `Build…Tab()` in `SettingsScreen`, bijvoorbeeld `AddSlider(...)`, `AddSwitch(...)`, `AddEnum(...)` of `AddDropdown(...)`.

## Audio

`Master volume` werkt nu al via `AudioListener.volume`. Zodra er een AudioMixer is,
zet je die neer als `Resources/Sweep/SweepAudioMixer.mixer` met deze *exposed parameters*:
`MusicVolume`, `EffectsVolume`, `EnvironmentVolume`, `VoiceVolume`. De SettingsService pakt die dan automatisch op.

## Samenwerken met Git (3 personen)

- **Git LFS:** voer eenmalig `git lfs install` uit. `.gitattributes` zet afbeeldingen, audio, 3D-modellen en fonts al in LFS.
- **Smart merge voor scenes en prefabs.** Zet dit in je eigen `.git/config` of in de globale config:
  ```
  [merge]
      tool = unityyamlmerge
  [mergetool "unityyamlmerge"]
      trustExitCode = false
      cmd = '<pad naar Unity>/Editor/Data/Tools/UnityYAMLMerge.exe' merge -p "$BASE" "$REMOTE" "$LOCAL" "$MERGED"
  ```
- **Afspraken:**
  - Werk niet met twee mensen tegelijk in dezelfde scene. Spreek af wie de scene "heeft", of werk in prefabs.
  - Commit altijd de `.meta`-bestanden mee.
  - Verander Project Settings alleen na overleg. Het setup-script past alleen de bedrijfsnaam, productnaam en versie aan.
  - Gebruik één branch per feature (`feature/inventory`) en merge via een pull request.
- Tekst-assets (C#, UXML, USS) mergen gewoon. Daarom zit de UI grotendeels in tekst en niet in scenes.

## Testen (checklist)

- [ ] Play: het startscherm toont het logo en gaat na ongeveer 1,8 s naar het menu (klik of toets om over te slaan).
- [ ] Main menu: Play, Settings en Credits openen het juiste scherm. Back en Esc gaan terug. Exit vraagt om bevestiging.
- [ ] Server browser: zoeken, sorteren via de kolomkoppen, refresh, een rij selecteren, Connect, en dubbelklik om te verbinden.
- [ ] Connect gaat naar het loadingscherm (met echte voortgang), daarna naar de placeholder-gameplay. Esc gaat terug naar het menu.
- [ ] Settings: wijzig iets. "Unsaved changes" verschijnt. Apply slaat op en toont een melding. Cancel draait de wijziging terug. Reset laadt de defaults.
- [ ] Settings blijven bewaard: stop Play, druk opnieuw op Play en controleer de waardes. Het bestand staat in `%USERPROFILE%/AppData/LocalLow/Reusila Entertainment/Sweep/settings.json`.
- [ ] Show FPS zet de teller rechtsboven aan.
- [ ] Interface scale maakt het menu groter en kleiner.
- [ ] Resoluties: stel in de Game view 1920×1080, 2560×1440, 3840×2160, 1920×1200 en 3440×1440 in. Er mag niets overlappen.
- [ ] Een build start in Startup. Display mode en resolutie werken alleen in een build, niet in de Editor.

## Placeholders die nog ingevuld moeten worden

- Namen in de credits: `ScriptableObjects/CreditsData`.
- Achtergrond van het menu: nu een getekende bosscène (`Art/Environment/Menu_Background_Forest.png`). Vervang die door echte art of een 3D-scène.
- Achtergrond van het loadingscherm bij het joinen van een server: `Art/Environment/Loading_Background_Server.jpg` (key-art met logo). Een hogere resolutie (minimaal 2560×1440) is beter voor 1440p en 4K.
- Serverlijst en Connect: de placeholder-provider en placeholder-connectie.
- Map-preview in de server browser.
- Talen: de keuze wordt opgeslagen, maar er is nog geen lokalisatie.
- Key bindings worden opgeslagen, maar zijn nog niet gekoppeld aan het Input System (dat gebeurt in Phase 2).
- De AudioMixer (zie Audio).

## Volgende fase (voorstel)

**Phase 2: speler en netwerk-basis.** Kies de netwerklaag (Netcode for GameObjects, Fish-Net of Mirror).
Bouw daarna een speelbare speler in een test-map: lopen, sprinten, hurken, camera met FOV en gevoeligheid uit de settings,
en Input System-acties gekoppeld aan de key bindings. Dat wordt één werkend vertical slice met 2 spelers op een
lokale host, waarbij de server autoritatief is. Inventory en crafting (ontworpen in de mockups) volgen daarna in Phase 3.
