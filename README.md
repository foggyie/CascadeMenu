# Nonsense Menu

A mod menu for **Gorilla Tag** on **BepInEx 5**. It works in VR and on PC, comes with **13 menu styles** to choose from, and holds hundreds of one-switch mods sorted into **10 simple tabs**.

Everything ships as one file: **`NonsenseMenu.dll`** (version **1.4.x**: the last number goes up by itself with every update; the About page shows the exact one).

---

## Contents

- [Quick start](#quick-start)
- [Menu styles](#menu-styles)
- [The 9 tabs](#the-9-tabs)
- [Features](#features)
- [Controls](#controls)
- [Handy settings](#handy-settings)
- [What other players can see](#what-other-players-can-see)
- [Features that use outside programs](#features-that-use-outside-programs)
- [Troubleshooting](#troubleshooting)
- [For developers](#for-developers)
- [Credits](#credits)

---

## Quick start

1. Install **BepInEx 5 (x64)** in your Gorilla Tag folder.
2. Copy `NonsenseMenu.dll` into `<Gorilla Tag>\BepInEx\plugins\` (a subfolder such as `plugins\NonsenseMenu\` also works).
3. Start the game.
4. Open the menu:

| | How to open |
| --- | --- |
| **PC** | **F1**, **Insert** or **Tab** |
| **VR** | **B / Y** (or stick click / A / X, set in Controls) |
| **Gamepad** | **Back / View** (Create on PlayStation, − on Nintendo), with Controller Play on |

On the first launch the **Setup guide** shows moving pictures of every menu. Pick one (Dear ImGui also asks for Simple mode or a skin), then on your hand or in the world, then where notifications go, and it gets everything ready. Open it again from **Settings → Appearance → Setup guide**. You can also change just the menu any time in **Settings → Appearance → Menu style**, or from the **Menu style** button / list that every style now has.

Settings save automatically to `BepInEx\config\com.nonsenseui.gorillatag.cfg`.

---

## Menu styles

Every style shows the same tabs, mods and settings. Only the look changes.

| # | Style | What it looks like |
| --- | --- | --- |
| 0 | **Nonsense Window** | A macOS-style glass window with a sidebar, traffic lights, search and toasts. It can be resized and goes 2 columns when wide. |
| 1 | **Glass Handheld** | A small menu on your wrist that you tap with your finger (VR). |
| 2 | **Dear ImGui** | The classic ImGui window with tabs. See [Dear ImGui](#dear-imgui). |
| 3 | **Wave** | A retro pixel panel with `NAME [ON]` lines. |
| 4 | **Fateful** | A dark glass window with a logo header, scrolling icon tabs, category pills and a floating window bar. |
| 5 | **Flow** | A dark panel with a sidebar showing live counts, switches, sliders and segmented controls. |
| 6 | **Sketch** | A hand-drawn white board with X / ✓ toggles and paged rows. |
| 7 | **Click GUI** | Every tab is its own column side by side, like a block-game client. Groups fold open and shut, and each column scrolls. |
| 8 | **Aura** | A dark menu with a soft gradient: an icon rail, big pill rows that fill with colour when on, and each mod's settings in a card beside it. |
| 9 | **Orbit** | Cards that curve around you in VR, with a dock of tabs and a clock underneath. |
| 10 | **Template** | The classic hand-held menu: italic title with the page number, eight long buttons, tall side page arrows, - / + value buttons, six colour themes and rainbow. |
| 11 | **Synapse** | Held like the classic templates: hold the menu button and it sits on your hand, let go and it drops away (Hold to open, Drop on close). Touch buttons with your other finger (or turn on the laser). Disconnect / Return / search on top, big rounded rows with a star to pin mods to Favorites, < > on values, big page arrows, page number in the corner, six themes. Search floats a big keyboard in front of you. |
| 12 | **Onyx** | A clean desktop-client window, dark or light: sidebar sections (Main / Core / Menu) with a profile card, a top bar with save, config and config-group dropdowns and search (suggested keywords from what you use most), and every sub-tab as a card with switches, slider tracks, dropdowns, colour pickers and a ⋯ button for a mod's settings. **Inventory**: wear any cosmetic on yourself (only you see it) with a live preview gorilla you can spin, and change your colour. **Configs**: create, save, rename, duplicate, delete, groups and share codes. **Menu**: raycast / cursor / touch pointer, float on hand / wrist / world panel, size and height with a ghost preview, render quality, auto hide, haptics and animations. |

All styles work in both places:
- **PC:** a window on your screen that you use with the mouse.
- **VR:** a panel you point at with the laser. Grip to grab it, use both grips to resize it.

Styles 5–9 remember where you left them.

<details>
<summary><b>Dear ImGui</b> options</summary>

- **Display:** a window on PC; in VR a laser panel or a panel on your left wrist.
- **Tabs:** on top, on the left (grouped), at the bottom, or wrapped onto several rows.
- **Look:** theme, accent or classic grey; Pixel, Segoe UI or Consolas font; text size; corners; opacity; spacing; borders.
- **Background:** Solid, Clear, Frosted glass, or your own image.
- **Overlays:** ImGui notifications and HUDs. When ImGui is your style, HUDs follow it automatically.

All of these are in **Settings → Dear ImGui**.
</details>

---

## The 10 tabs

| Tab | What's inside |
| --- | --- |
| **Movement** | Fly, speed, jump, gravity, walls, platforms, grapple, PC controls (WASD, gamepad, VR simulation, walk sim, hand touch) |
| **Visual** | ESP and chams, name tags, Player HUD, camera/FOV, screen filters, overlays and HUDs, frosted glass UI |
| **World** | Time of day, weather, fog, lighting, World FX, map looks, shaders, media / Now Playing |
| **Player** | Your gorilla, game modes, size, gadgets, item spawners, cosmetics and shop |
| **Room** | The player list: platform, FPS, ping, mute, report, teleport and follow |
| **Fun** | Trails, particles, props, Construction, Snake, Custom Board, music player |
| **Guns** | Every gun mod in one place (player guns, world guns), plus GunLib's look and aim settings |
| **Tools** | Utilities, performance, debug (Error Log, console, profiler), Mothership and experiments |
| **Enabled** | Every mod that is on right now |
| **Settings** | Appearance, themes, notifications, controls, background, safety and per-style options |

Big tabs are split into **sub-tabs**. Long settings pages show the first few options and a **More settings** button.

---

## Features

<details open>
<summary><b>Interface and look</b></summary>

- 13 menu styles (see above), all sharing the same pages.
- **Menu name:** rename the menu to anything; every menu, HUD, watermark and notification shows your name instead of "Nonsense".
- **Menu font** applies to every menu style, HUD, notification and pop-up, Dear ImGui included (Wave keeps its pixel font).
- Themes: dark, light and seasonal presets (Halloween, Christmas, Valentine's and more). You can make custom colours with a colour wheel, or turn on **RGB Rainbow** mode.
- **Frosted Glass UI:** menu panels and HUD backgrounds show a real blur of the world behind them (needs the shader bundle, which is built in).
- **Custom backgrounds:** use your own PNG/JPG as the menu wallpaper. Choose Frosted, Clear or Solid.
- **Colour line**, orb glow behind the window, sub-tab bar styles and big easy-grab sliders.
- **Search everything** and **Disconnect** in every style; on PC you can just start typing (or press Ctrl+F or /).
- **An on-screen keyboard in every style**, for search and for text boxes (menu name, room code and so on): type right there instead of being sent to another menu. Shift for capitals, a row of symbols, Done / Cancel. The PC keyboard works alongside it (Enter = Done, Esc = Cancel).
- **Menu style list in every style**, so switching looks is one click from anywhere.
- **Mod settings buttons:** a small gear on mods that have settings (Flow, search results) opens them right there.
- **Hold in hand / Touch to press** for Click GUI, Aura, Orbit and Template: the menu rides your off hand and you can poke buttons with a finger.
- **Steady Aim (for shaky hands)** in every style except Wave and Fateful: a steadier laser that still follows real moves, the aim holds still while you pull the trigger, buttons stay lit until you clearly move off them, clicks just outside a button still count, and a guard against double presses. One switch: Settings → Steady Aim → **Shaky hands mode**.
- **Real dropdowns:** choices like Menu style open as one big list you tap once (Click GUI, Aura, Orbit, Template, Sketch, and Flow for long lists) instead of stepping through with ‹ ›.
- **Right-click menu on PC** in almost every style (macOS, Dear ImGui, Flow, Sketch, Click GUI, Aura, Orbit). In Click GUI, right-click → Settings folds the mod's settings open under it.
- Every sprite and icon is made at runtime: crisp text, no external UI files.
- Menus shrink and come closer when your gorilla is small, so they stay in reach.
</details>

<details>
<summary><b>HUDs and overlays</b></summary>

- **HUD Editor:** move and resize any HUD. Drag it, drag its corner, scroll to resize, right-click to reset. In VR use the laser. Positions are saved.
- Info HUDs: coordinates, speed, room, FPS graph, frame time, clock, session stats, compass, speedometer, ping, Too Much Info and more.
- **Name Tags** and **Player HUD** cards above players, with Classic, VRChat, Fortnite, Minimal and Glass presets.
- **Talking Players** strip, Nearby Players with arrows, Pulse Radar, crosshair, screen tint.
- **Notifications** can pop up on screen or **on your pointer hand** in VR.
- **Wrist Menu:** a watch on your wrist that opens when you look at it: time and date, room, your starred mods (tap to switch), the scoreboard with special badges, and music controls. On PC it sits in the bottom-left corner.
- **Quest & Server Pop-ups:** a notification when you finish a quest or the game posts an announcement.
</details>

<details>
<summary><b>Visual and ESP</b></summary>

- ESP boxes, names, tracers, markers and through-wall highlight.
- **Chams looks** from the shader bundle: Reflect (chrome), Glass, Fresnel glow, Hologram and **Wireframe**, with or without seeing through walls.
- **ESP Preview:** a live picture of your gorilla with your ESP drawn on it, so you can tune it.
- FOV, vignette, letterbox, scanlines, film grain, night vision, fullbright, fog.
- Clean-up: hide VIM / Appreciation Week screens and remove gumdrops (only on your screen).
- Texture randomizer, HD mirror, custom stump boards.
</details>

<details>
<summary><b>Movement</b></summary>

- Joystick fly (head-relative), WASD fly, noclip, acrobatics, platforms, grapple, checkpoint.
- Gravity, moon jump, ice skates, long arms, tiny/giant body, slow motion, air dash, rocket jump and more.
- **PC play:** WASD that moves where you look, gamepad play with auto-detected Xbox / PlayStation / Nintendo button names, and **VR simulation** (strafing, circling, jumps).
- Double-tap jump to fly (optional), and VR input remapping (swap or invert buttons).
- **Hand Touch:** reach out in first person and grab or press things with your hands.
</details>

<details>
<summary><b>World</b></summary>

- **World FX:** time of day, weather, lightning, colour grading, wet streets, puddles, lamp glow, a "Rainy Night" look.
- **Shaders (ReShade-style) lighting:** **diffuse lighting** (sun and sky shading on every surface, even on baked maps), **area lights** (glowing panels you place, lit with an exact rectangle-light formula, and the map's lamps as soft round lights), **subsurface scattering** (soft, warm-edged gorillas with light glowing through hands and ears, or on everything) and **global illumination** (one-bounce colour bleeding from the ray tracing). Screen-space, only you see it. Epic (RTX) turns them on.
- Skip cutscenes, Shared Blocks tools (Block Gun as host, back to lobby), item spawners, size zones and Size Lock.
- **Now Playing:** shows the song playing on your PC and lets you pause or skip it (Windows).
</details>

<details>
<summary><b>Player and room</b></summary>

- Player list with platform (Steam / PC VR / Quest), FPS, ID and zone. Rows update without rebuilding.
- Mute, report (the game's own report), teleport, follow, spectate.
- Change name, join a room code, create a room, quick chat.
- Ghost and Invisible on a controller button.
- **Room scanner:** this really joins each lobby for a moment, so other players see you come and go. "List rooms" only reads counts.
</details>

<details>
<summary><b>Fun</b></summary>

- Trails, laser sight, orbs, party lights, fireflies, snow, rain, confetti, fireworks, Buddy pet, bubbles.
- **Bundle Spawner:** put your own Unity asset bundles in `BepInEx/config/NonsenseMenu/Bundles`, then spawn their models at your right or left hand, in front of you, behind you or where you point (laser). They get real physics (gravity, bounce, weight), hit the map and each other, can be climbed, and can be grabbed with grip and thrown (PC: E to pick up, left click to throw, G to spawn). Only you see them. Bundles must be built with Unity 6000.2.
- **Construction:** a local building kit with snapping blocks, bricks, planks, beams, textures, welding and a demolition gun.
- **Snake** on the computer: auto play, auto restart, path view, stats.
- **Media Player** (YouTube links through yt-dlp), custom menu sounds and hand taps, Snowball Color.
- **Gorilla Legs:** your arms are drawn as legs (only the look; your hands and hit boxes stay put). Your hands go back to normal at the computer and wardrobe.
</details>

<details>
<summary><b>Tools and debug</b></summary>

- **Error Log:** the latest errors and warnings, with filters, "Copy for bug report", Clear, and an optional pop-up for new errors.
- Debug console, profiler (per-feature frame cost), GunLib target gun.
- Ruler, object info, beacon, clipboard helpers, screenshot, flashlight.
- **Window Unlocker** (windowed, borderless, fullscreen, sizes, always on top), performance switches, FPS caps and **Performance Preset** (Lite / Normal / Aggressive).
- Fly Brain Plays (experimental, private rooms only): a fruit fly brain model moves your gorilla. See `tools\flybrain\README.md`.
</details>

<details>
<summary><b>Safety</b></summary>

- **Crash protection** (on by default): drops oversized incoming network messages before the game reads them. There's a counter in Settings → Safety.
- **Anti voice crash**, Tag Guard and Safe Quit Box.
- Controller binds refuse buttons that open the menu and warn about buttons that are already in use.
</details>

---

## Controls

| Action | PC | VR | Gamepad |
| --- | --- | --- | --- |
| Open / close | F1, Insert, Tab | B / Y (configurable) | Back / View |
| Point | Mouse | Hand laser | D-pad moves the highlight |
| Select | Left click | Trigger | A / Cross / B (Nintendo, settable) |
| Back | Esc (or right-click → Back) | — | B / Circle |
| **Right-click menu** | Right-click a mod, value or empty space: on/off, settings, bind a key, copy name, next/previous, recenter, close | — | — |
| Scroll / turn pages | Mouse wheel | Stick up / down | Right stick |
| Move the menu | Drag the title bar | Grip and move your hand | — |
| Resize the menu | Drag the corner | Both grips, pull apart | — |
| Bind a mod to a button | Key button on the mod's row (Nonsense Window) | Controller bind in the mod's ⚙ settings: any button, trigger, grip, stick click or stick direction | — |

On the macOS window, the green light re-centres it and yellow or red closes it.

---

## Handy settings

| I want to… | Go to |
| --- | --- |
| Change the menu's look | Settings → Appearance → **Menu style**, or the **Menu style** button in any style |
| Make buttons easier to hit (shaky hands) | Settings → Steady Aim → **Shaky hands mode** |
| Rename the menu (instead of "Nonsense") | Settings → Appearance → **Menu name** |
| Change the font everywhere | Settings → Fonts → **Menu font** |
| Move or resize HUDs | Visual → Overlays → **HUD Editor** |
| Get notifications on my hand in VR | Settings → Notifications → **On hand (VR)** |
| Make the menu glass | Visual → Interface → **Frosted Glass UI** |
| Change chams to chrome / wireframe | Visual → Player Chams → ⚙ → **Look** |
| See why something broke | Tools → Debug → **Error Log** |
| Play with a gamepad | Movement → PC Controls → **Controller Play** |
| Change a skin's size, colours or gradient | Settings → the skin's own sub-tab (e.g. **Aura**, **Click GUI**, **Orbit**) |

---

## What other players can see

Almost everything runs **only on your game**: ESP, chams, name tags, HUDs, overlays, Construction, trails, particles, filters, World FX, performance switches and the Snake tools never send anything to other players. Your gorilla's normal movement (flying, teleporting) is still seen by others, as usual.

A few things do use the game's networking:

- **Report** uses Gorilla Tag's own report, exactly like the scoreboard.
- **Snowball Color:** the game sends your snowball colour with each throw. "Recolour everyone's" is only on your screen.
- **Room scanner** really joins lobbies (others see you join and leave).
- **Block Gun** and **Spawn Resource** only work as host or with game authority.
- **Tag All** tags through the game's own tag report.
- **Gorilla Legs** with "Let others see mine" on sets a small player property, so players running GorillaLegs draw your legs too. Off by default.
- **Ban risk:** players have reported bans for setting custom player properties. **Custom Property** and **Publish to room** warn you and need a second press; Gorilla Legs sharing warns you when it is on.

---

## Features that use outside programs

Everything else runs inside the game. These start a program on your PC, and the menu shows a **Uses outside program** note for each:

| Feature | Program | When |
| --- | --- | --- |
| Fly Brain Plays | **Python 3** (`tools\flybrain\flybrain.py`) in a cmd window | While it's on |
| Now Playing | **PowerShell**, hidden (Windows media controls) | While it's on |
| Text To Speech | **PowerShell**, hidden, Windows voices | Each time it speaks |
| Media Player | **yt-dlp** (+ ffmpeg), PowerShell file picker, File Explorer | When you play a link or press those buttons |
| Custom sounds / hand taps | **File Explorer** | When you press Open folder |
| Menu background upload | **PowerShell** file picker | When you press it |
| Restart game | **PowerShell**, relaunches through Steam | When you press it |

Only the Media Player goes online (yt-dlp downloads the video you asked for). The Fly Brain program only talks to the game on `127.0.0.1`.

---

## Troubleshooting

| Problem | Fix |
| --- | --- |
| The plugin isn't in the BepInEx log | Check the game is 64-bit, BepInEx 5 is in the game folder, and the DLL is under `BepInEx\plugins`. |
| The menu won't open | Check **Settings → Controls** for the open button. Try F1 on PC. |
| The menu is in a weird spot | Use **Recenter** (green light on macOS, or the skin's own setting), or **Settings → UI scale**. |
| Something stopped working | Open **Tools → Debug → Error Log** and press **Copy for bug report**. |
| Glass or chams looks don't show | The shader bundle failed to load. Check the Error Log; they fall back to plain colours. |
| Broke after a game update | Rebuild against the new game files (see [Build references](#build-references)). |
| Fly does nothing | Make sure Joystick Fly is on and your controllers are tracked. |

---

## For developers

<details>
<summary><b>Requirements</b></summary>

- **.NET SDK 8** or newer (built with .NET 10).
- Game and BepInEx DLLs (see below). Targets `netstandard2.1`, C# 9. **Warnings are errors.**
- **Optional:** **Unity 6000.2.9f1** to rebuild the shader bundle. A prebuilt bundle is embedded, so you only need Unity to change shaders.
- Dear ImGui uses **ImGui.NET 1.91.6.1**: `tools\patch-imgui.ps1` retargets it. It and the native `cimgui.dll` are embedded in the DLL.
</details>

<details>
<summary><b>Build</b></summary>

```powershell
dotnet build -c Release
```

The output is `bin\Release\NonsenseMenu.dll`.

When files under `shaders\NonsensePost\Assets` change, the build reruns `shaders\build-shaders.ps1` and Unity rebuilds the bundle (chams looks, glass blur, UI glass).

**Version numbers are automatic.** `version.txt` holds `MAJOR.MINOR` (now `1.4`). The build adds the last number: the commits since `version.txt` last changed, plus one while there are uncommitted changes. So it's `1.4.0` right after a bump, then `1.4.1`, `1.4.2` and so on with every commit. For a big release, change `version.txt` (e.g. to `1.5`). The build prints `NonsenseMenu version X.Y.Z`.
</details>

<details>
<summary><b>Build references</b></summary>

Game DLLs are not committed. Either:

1. Set `GORILLA_TAG_DIR` to the game folder:

   ```powershell
   $env:GORILLA_TAG_DIR = 'C:\Path\To\Gorilla Tag'
   dotnet build -c Release
   ```

2. Or copy the DLLs into `libs/` (ignored by git):
   - From `Gorilla Tag_Data\Managed`: `Assembly-CSharp.dll`, `Unity.TextMeshPro.dll`, `Unity.InputSystem.dll` and the `UnityEngine*.dll` files the project uses.
   - From `BepInEx\core`: `BepInEx.dll` and `0Harmony.dll`.

**After every game update, refresh `libs\Assembly-CSharp.dll`** from the game and rebuild. Don't copy game DLLs into `bin\Release`.
</details>

<details>
<summary><b>Project layout</b></summary>

```text
NonsenseMenu/
  NonsenseMenu.csproj
  libs/                 Local game + BepInEx references (ignored by git)
  shaders/              Unity project for the shader bundle + build script
  tools/                ImGui patcher, Fly Brain program
  src/
    Plugin.cs           BepInEx entry point
    PluginInfo.cs       Version and changelog
    Menu/
      Config/           BepInEx config entries and profiles
      Core/             Menu behaviour (open/close, styles, input), anchoring, events
      Input/            Keybinds, VR input, controller highlight navigation
      Pages/            Page builders, the 9 simple tabs, settings tidy-up, themes
      Skins/            One folder per menu style:
        MacOS/ Handheld/ Wave/ Fateful/ Flow/ Sketch/ Synapse/ Onyx/
        Panel/          Shared engine + Click GUI, Aura, Orbit, Template
        Shared/         Page lines, search, ESP preview
      Style/            Backgrounds, notification style
    ImGuiMenu/          Dear ImGui host, renderer, views, skins
    Mods/
      Core/             Mod base class, registry, settings, layout (sub-tab groups)
      Movement/ Visual/ Overlays/ Player/ Game/ Fun/ Tools/
      Performance/ Desktop/ Cosmetics/ Snake/ Sandbox/ Experimental/ Util/
    Patches/            Harmony patches: features, fixes, safety
    UI/                 Canvas widgets, rows, theme, sprites, icons, fonts, overlays
```
</details>

<details>
<summary><b>Adding a mod</b></summary>

Make a class that extends `Mod`, give it a category, and it shows up on its tab automatically:

```csharp
[PluginToggleable]
[ModCategory("Fun")]
public sealed class MyMod : Mod
{
    private float _speed = 1f;

    public MyMod()
    {
        Name = "My Mod";
        isToggle = true;
        AddSetting(ModSetting.Slider("speed", "Speed", "How fast", 0f, 5f,
            () => _speed, v => _speed = v, v => v.ToString("0.0")));
    }

    public override void OnEnable()  { /* start */ }
    public override void OnDisable() { /* clean up */ }
    public override void Update()    { /* every frame while on */ }
}
```

- Settings added with `AddSetting` get a ⚙ gear and are saved automatically.
- To put the mod in a sub-tab group, add it to `src/Mods/Core/ModLayout.cs`.
</details>

<details>
<summary><b>Adding a page</b></summary>

```csharp
var page = new NonsensePage("Example", "An example page", NonsenseIcon.Home);
page.Section("General", "A short description.")
    .Toggle("Enable feature", "What it does", () => on, v => on = v)
    .Slider("Amount", "How much", 0f, 10f, () => amount, v => amount = v, v => v.ToString("0.0"))
    .Button("Do something", "Runs a callback", "Run", () => { /* ... */ });
```

Row types live in `src/UI/Core/NonsenseRows.cs`. Every menu style reads the same pages.
</details>

<details>
<summary><b>Adding a menu style</b></summary>

The easiest way is to extend `PanelSkin` (`src/Menu/Skins/Panel/`). It already handles the mouse, VR laser, grabbing, resizing, saved spot, paging and controller navigation. You only draw your layout in `Draw()` with `Box`, `Text`, `Icon` and `Hit`.

Then register it in:
- `PanelSkin.CreateAll` and `StyleNames`
- `MenuStyles.Names` in `src/Menu/Style/MenuStyles.cs` (feeds every style picker)
- the `MenuStyle` range in `MenuConfig.cs`
- the style name lists in `MenuApp.cs` (×2), `ImGuiNonsenseView.Chrome.cs` and the welcome chooser in `NonsenseMenuBehaviour.cs`
</details>

<details>
<summary><b>Theming</b></summary>

`NonsenseTheme.cs` builds every colour from a 17-colour palette, and presets live in `NonsenseThemePreset.All`. A theme change repaints the menu in place without rebuilding it. Auto seasonal theme uses the real date.
</details>

---

## Credits

- **foggyie**: maintainer of Nonsense Menu (called Cascade Menu before).
- **Cascade UI** (https://github.com/cascadeui/Cascade): the original Luau interface library the macOS window recreates.
- **Claude** (Anthropic, Claude Code): co-developer. Bug fixes and features including the shared tabs, the newer menu styles (Flow, Sketch, Click GUI, Aura, Orbit, Template, Synapse, Onyx), controller support, HUD Editor, Error Log, shader bundle, room scanner, Custom Board, Window Unlocker and ESP preview.
- **OpenCode**: help with the theme system, mod lifecycle, settings panels and docs.
- **ii's Stupid Menu** (GPL-3.0): some defensive methods (such as anti-crash) were adapted from it. Credit is kept in the source files.
- **GorillaLegs** by PurpleMoonieee (GPL-3.0): the method behind Gorilla Legs. Credit is kept in the source file.
- **StupidTemplate** by ZlothY29IQ (Apache-2.0, from iiTemplate): the layout and themes the Template style is modelled on, and the holding, dropping, open/close animation, touch-to-press and floating search keyboard of the Synapse style.
- **SpUtilities** by Spanky (MIT): the idea for the Wrist Menu and the quest/announcement pop-ups.
- **FlyWire / Shiu et al. 2024**: the fruit fly connectome model used by Fly Brain Plays.
