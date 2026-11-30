# Voidwrought Modding Setup

## Game facts

- **Engine:** Unity 2021.3.39f1, Mono backend (no `GameAssembly.dll`, `MonoBleedingEdge/` present)
- **Steam AppID:** 2014550
- **Notable assemblies** in `Voidwrought_Data/Managed/`:
  - `Assembly-CSharp.dll` — all game code
  - `PlayMaker.dll`, `DOTween.dll`, `Rewired_*.dll` — third-party Unity plugins the game uses
  - `Facepunch.Steamworks.Win64.dll` — Steam integration

## Installing BepInEx

1. Download `BepInEx-Unity.Mono-win-x64-6.0.0-pre.2.zip` (or newer pre-release) from the
   [BepInEx bleeding-edge builds](https://builds.bepinex.dev/projects/bepinex_be).
2. Extract **contents** into the game root:
   `C:\Program Files (x86)\Steam\steamapps\common\Voidwrought\`
3. Launch the game once via Steam — BepInEx generates `BepInEx/config` and `BepInEx/LogOutput.log`.

## Building plugins

Each plugin is a standard .NET class library (`netstandard2.1`).

```bash
cd plugins/VoidWroughtSmokeTest
dotnet build -c Release
```

If your game is installed elsewhere:

```bash
dotnet build -c Release -p:VoidwroughtDir="D:\Path\To\Voidwrought"
```

Copy the resulting DLL (and `.pdb` for readable logs) into:

```
<Voidwrought>/BepInEx/plugins/
```

## Logs

`<Voidwrought>/BepInEx/LogOutput.log` — plugin load order, `Logger` output, exceptions.

## Notes

- Plugin base class lives in namespace `BepInEx.Unity.Mono` (`BaseUnityPlugin`), not plain `BepInEx`.
- The game prints unrelated errors/warnings to the Unity console on first launch; check `LogOutput.log` for mod-related issues instead.
