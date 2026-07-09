# Character Avatar Editor Button

A mod for [The Scroll of Taiwu](https://store.steampowered.com/app/838350/) (太吾绘卷) that adds an **Edit Appearance** button to the character page, letting you reopen the game's own avatar editor for an existing character — not just at creation time.

![status](https://img.shields.io/badge/status-working-brightgreen)

## What it does

- Adds a small **Edit** button to the character info page, anchored to the character's portrait.
- Clicking it opens the game's real, polished avatar-editing screen (the same one used by the "swap soul" feature), pre-loaded with that character's current appearance — full visual thumbnail grids for hair, face, body, skin, etc., not a stripped-down substitute.
- Adds a **gender toggle** and a live **Charm rating** to that editor screen, matching what the character-creation flow shows but which the reused screen doesn't normally expose.
- Saving persists the change back onto the actual character record (via the same backend call the in-game barbershop feature uses), and refreshes both the character page and the character-list sidebar immediately.
- The editor's **Random** button works too, picking valid random options from the character's own asset group.

## Installation

**Easiest**: subscribe via the in-game mod browser — open the game, go to the **Mods** menu, and find "Character Avatar Editor" in the Workshop list (or subscribe directly on the [Steam Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3760912285)). It'll download and enable automatically.

**Manual**:

1. Download the latest release (or build from source — see below).
2. Copy the `CharacterAvatarEditorButton` folder into your game's `Mod` folder:
   `<Steam library>\steamapps\common\The Scroll Of Taiwu\Mod\CharacterAvatarEditorButton\`
3. Launch the game normally. The mod should appear in the in-game mod list, enabled by default.

## Building from source

This mod ships as **two separate DLLs**, because *The Scroll of Taiwu* splits its own code across two processes:

| | Process | Runtime | Project |
|---|---|---|---|
| Frontend | `The Scroll of Taiwu.exe` (UI) | Mono | `src/` |
| Backend | `Backend\GameData.exe` (game logic/data) | .NET 8 | `src-backend/` |

You need both:

- **.NET 6 SDK** — for the frontend project (`src/CharacterAvatarEditorButton.csproj`). It targets `netstandard2.1`, not `net6.0` — the Mono runtime used by the frontend process chokes on newer target-framework facade references (`TypeLoadException` resolving basic BCL types), and Roslyn's modern string-interpolation codegen (`DefaultInterpolatedStringHandler`) doesn't exist in Mono's BCL either. If you touch `src/Plugin.cs`, **do not use string interpolation** (`$"..."`) — use string concatenation instead. See the comment at the top of that file.
- **.NET 8 SDK** — for the backend project (`src-backend/CharacterAvatarEditorButtonBackend.csproj`), matching `Backend\GameData.runtimeconfig.json`'s `tfm: net8.0`. This process has no Mono restrictions.

Both project files reference the game's own DLLs via `<HintPath>`, pointing at a default Steam install path:

```xml
<GamePath>C:\Program Files (x86)\Steam\steamapps\common\The Scroll Of Taiwu\The Scroll of Taiwu_Data\Managed</GamePath>
<BackendPath>C:\Program Files (x86)\Steam\steamapps\common\The Scroll Of Taiwu\Backend</BackendPath>
```

Edit these if your game is installed elsewhere.

```powershell
cd src
dotnet build -c Release
cd ../src-backend
dotnet build -c Release
```

Both projects output straight into `Plugins\` at the repo root (matching where the loader expects them, per `Config.lua`). For active development, junction (or symlink) the repo root into the game's `Mod\` folder so builds land directly where the game loads them:

```powershell
New-Item -ItemType Junction -Path "<game install>\Mod\CharacterAvatarEditorButton" -Target "<this repo>"
```

## How it works (and why it needs a backend patch too)

The obvious approach — Harmony-patching a button onto the character page and reusing the game's avatar editor UI — turned out to be the easy part. Two non-obvious problems needed a real backend-side fix:

1. **The frontend runs on Mono.** A naively `net6.0`-targeted mod DLL throws `TypeLoadException` the moment its main type is touched, because the game's Mono runtime can't resolve some of the newer .NET reference-assembly facades that `net6.0` codegen pulls in — including the type used for compiled string interpolation. Retargeting to `netstandard2.1` and avoiding `$"..."` fixed this.
2. **Saves appeared to succeed but silently reverted or partially applied, seemingly at random.** Tracing this down to the decompiled backend (`GameData.dll`'s `CharacterDomain.CharacterShaveAvatar`) revealed the real cause: the game's `ShaveAvatar` call implements an actual **skill-based success roll** for the "barber" character performing the haircut (`40 + cutterSkill/5` percent chance), mirroring the in-universe barbershop mechanic — a bad roll silently discards the appearance change and only applies alertness/relationship penalties instead. Since this mod supplies an arbitrary stand-in "cutter" character with no relevant skill, most saves were failing that roll. Bypassing it requires patching `CharacterDomain.CharacterShaveAvatar` directly in the **backend process**, which is what `src-backend/Plugin.cs` does.

See the comments in both `Plugin.cs` files for the full detail on each fix.

## Known limitations

- The reused avatar-editing screen doesn't have a live 3D/2D preview refresh wired into the injected gender toggle beyond what `RefreshAvatar()`/`RefreshHairTabsIfNeeded()` provide — most changes preview correctly, but this hasn't been exhaustively tested against every possible edit order.
- Gender/Charm overlay positioning is anchored via percentage-based coordinates tuned against one screen resolution/UI scale; it should hold up across resolutions since it's fraction-of-panel based rather than fixed pixels, but hasn't been verified on unusual aspect ratios.
- Only tested against the game version noted in `Config.lua`'s target support; game updates that rename/relocate the patched methods will require re-verifying the Harmony patch targets.

## License

MIT — see [LICENSE](LICENSE).
