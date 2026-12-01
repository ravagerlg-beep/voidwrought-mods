# Voidwrought Mods

Personal BepInEx modding project for [Voidwrought](https://store.steampowered.com/app/2014550/Voidwrought/) (Unity 2021.3.39f1, **Mono** backend — not IL2CPP).

## Status

Modding environment verified working. See `docs/SETUP.md` for install instructions.

## Mods

| Mod | Description | Key |
|-----|-------------|-----|
| VoidWroughtSmokeTest | Smoke test plugin — proves BepInEx loads, draws an IMGUI overlay | `F1` toggles overlay |
| VoidWroughtModMenu | In-game mod menu: god mode, noclip/free camera, heal, currency editor (+1000 per currency) | `F1` toggles menu |
| VoidWroughtQoL | Quality-of-life panel: FPS counter, VSync off, custom FOV, time scale, teleport to Shrine/Checkpoint | `F2` toggles panel |
| VoidWroughtRPG | RPG scaling: XP per enemy kill, level-ups grant +damage. Boss banner grants bonus XP. Integrated HUD | `F3` toggles status |
| VoidWroughtImpactFrames | Hit-stop "impact frames": brief slow-down every time you damage an enemy | config only |

## Requirements

- Windows
- [BepInEx 6](https://builds.bepinex.dev/projects/bepinex_be) `Unity.Mono-win-x64` build
- .NET SDK 6+ to build plugins

## License

MIT — see [LICENSE](LICENSE).
