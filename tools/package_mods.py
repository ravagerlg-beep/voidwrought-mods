#!/usr/bin/env python3
"""Build Thunderstore packages for the VoidWrought mods.

Each package is a zip containing:
  manifest.json, icon.png, README.md, BepInEx/plugins/<Mod>.dll

Output: thunderstore/<author>-<name>-<version>.zip
"""
import io
import json
import os
import zipfile

from PIL import Image, ImageDraw, ImageFont

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PLUGINS = os.path.join(REPO, "plugins")
OUT = os.path.join(REPO, "thunderstore")
AUTHOR = "ravagerlg"  # adjust to your Thunderstore username
GAME = "Voidwrought"
WEBSITE = "https://github.com/ravagerlg-beep/voidwrought-mods"

MODS = [
    {
        "pkg": "ModMenu",
        "dll": "VoidWroughtModMenu",
        "ver": "1.0.0",
        "desc": "In-game mod menu (F1): god mode, noclip/free camera, heal to full, and a currency editor.",
        "color": (90, 140, 220),
        "letter": "M",
        "readme": """# VoidWrought Mod Menu

An in-game mod menu for VoidWrought.

## Controls

- **F1** — toggle the mod menu

## Features

- **God Mode** — toggle player invulnerability
- **Free Camera (noclip)** — toggle fly camera / noclip
- **Heal to Full** — restore all health
- **Currency editor** — add +1000 to Ichor, Trace Metal, Salt, Charge, Damage Upgrade, Excavation Crew and Mini Charge; shows current balances
- **Refill Charge** — fill the charge meter

The panel is draggable and only appears while in a run.

## Requirements

- BepInEx 5 (Mono, win-x64)
""",
    },
    {
        "pkg": "QualityOfLife",
        "dll": "VoidWroughtQoL",
        "ver": "1.0.0",
        "desc": "Quality-of-life panel (F2): FPS counter, VSync toggle, custom FOV slider, time scale, teleport to shrine/checkpoint.",
        "color": (80, 170, 230),
        "letter": "Q",
        "readme": """# VoidWrought QoL

Quality-of-life tools for VoidWrought.

## Controls

- **F2** — toggle the QoL panel

## Features

- **FPS counter** — overlay in the top-right corner
- **VSync OFF** — disable vertical sync
- **Custom FOV** — slider from 30° to 140°
- **Time scale** — slow motion / fast forward from 0.1x to 3x
- **Teleport to Shrine** — travel to the save room shrine
- **Teleport to Checkpoint** — travel to the current checkpoint

Teleports reload the scene with a fade, like the native save-room teleport.

## Requirements

- BepInEx 5 (Mono, win-x64)
""",
    },
    {
        "pkg": "RPGScaling",
        "dll": "VoidWroughtRPG",
        "ver": "1.4.2",
        "desc": "RPG-style progression: XP per kill, levels that grant damage, boss XP bonus, and a native XP bar in the HUD.",
        "color": (230, 190, 60),
        "letter": "R",
        "readme": """# VoidWrought RPG Scaling

Adds RPG-style leveling to VoidWrought.

## How it works

- Every enemy kill grants **XP** (default 10)
- Boss kills grant bonus XP when the boss banner event fires
- Leveling up costs `XpBase * level` XP (default base 200) and grants **+DamagePerLevel** flat damage
- `XpMultiplier` scales all XP gained
- Progress (XP + level) is stored in the save file's global parameters — it persists between sessions and is per-playthrough

## HUD

- `LV X` + a green XP bar in the bottom-right corner (uses the game's own health-bar sprites)
- Toasts for level ups and boss kills use the game's native event banner

## Controls

- **F3** — toggle the status window (level, XP, damage bonus, reset button)

## Configuration

`BepInEx/config/dev.local.voidwrought.rpgscaling.cfg`

All values can also be edited live from the **Mod Settings** panel (F4) if installed.

## Requirements

- BepInEx 5 (Mono, win-x64)
""",
    },
    {
        "pkg": "ImpactFrames",
        "dll": "VoidWroughtImpactFrames",
        "ver": "1.0.0",
        "desc": "Hit-stop / impact frames: brief time-scale freeze on every hit for a punchy game feel.",
        "color": (230, 120, 40),
        "letter": "I",
        "readme": """# VoidWrought Impact Frames

Adds hit-stop (impact frames) to VoidWrought — a tiny freeze on every hit, fighting-game style.

## How it works

When your attack, projectile or relic damages an enemy, `Time.timeScale` briefly drops, then restores.

## Configuration

`BepInEx/config/dev.local.voidwrought.impactframes.cfg`

- `HitstopDuration` — freeze length in seconds (default 0.08)
- `HitstopScale` — time scale during the freeze (default 0.08)
- `MinInterval` — minimum time between hit-stops (default 0.15)
- `BossHitsOnly` — only trigger on boss-layer hits

All values can also be edited live from the **Mod Settings** panel (F4) if installed.

## Requirements

- BepInEx 5 (Mono, win-x64)
""",
    },
    {
        "pkg": "ModSettings",
        "dll": "VoidWroughtModSettings",
        "ver": "1.1.0",
        "desc": "Central settings panel (F4) for VoidWrought mods: QoL, Impact Frames and RPG options in one place.",
        "color": (150, 110, 220),
        "letter": "S",
        "readme": """# VoidWrought Mod Settings

A central settings panel for VoidWrought mods.

## Controls

- **F4** — toggle the mods panel (mouse-driven)

## Sections

- **Quality of Life** — FPS counter, VSync, FOV and time-scale controls
- **Impact Frames** — hit-stop duration, slowdown scale, min interval, boss-only toggle
- **RPG Scaling** — damage per level, XP per kill, boss XP bonus, XP base, XP multiplier, and a reset-progress button

Changes apply live to the other mods — no restart needed.

Missing mods show "(not installed)" in their section; the panel works standalone.

## Requirements

- BepInEx 5 (Mono, win-x64)
""",
    },
    {
        "pkg": "BossBar",
        "dll": "VoidWroughtBossBar",
        "ver": "1.3.0",
        "desc": "Boss health bar at the bottom-center of the screen for all main bosses, using the game's native bar sprites.",
        "color": (200, 50, 50),
        "letter": "B",
        "readme": """# VoidWrought Boss Bar

Shows a boss health bar at the bottom-center of the screen.

## Features

- Tracks all 17 main bosses via a built-in name table — real boss names (The Council, The Astronomer, The First, etc.) shown through the game's native banner
- Multi-part bosses are aggregated into a single bar with a cumulative max-health pool
- Bar appears on first damage and hides shortly after the boss dies
- Uses the game's own health-bar sprites with a fill + trail animation

## Configuration

`BepInEx/config/dev.local.voidwrought.bossbar.cfg`

- `ExtraBossKeywords` — optional comma-separated keywords for minibosses (empty by default = main bosses only)
- `BossColor` — red, darkred, purple, blue or green
- `BarWidth` — bar width in pixels (default 620)
- `ShowDelay` — seconds the bar stays after combat ends (default 1.5)

## Requirements

- BepInEx 5 (Mono, win-x64)
""",
    },
]


def make_icon(color, letter):
    img = Image.new("RGB", (256, 256), (18, 18, 26))
    d = ImageDraw.Draw(img)
    # accent bar at bottom
    d.rectangle([0, 216, 256, 256], fill=color)
    try:
        font = ImageFont.truetype("arialbd.ttf", 150)
    except OSError:
        font = ImageFont.load_default()
    # draw letter centered
    bbox = d.textbbox((0, 0), letter, font=font)
    w, h = bbox[2] - bbox[0], bbox[3] - bbox[1]
    d.text(((256 - w) / 2 - bbox[0], (216 - h) / 2 - bbox[1]), letter, font=font, fill=color)
    buf = io.BytesIO()
    img.save(buf, "PNG")
    return buf.getvalue()


def build(mod):
    dll_path = os.path.join(PLUGINS, mod["dll"], "bin", "Release", mod["dll"] + ".dll")
    if not os.path.exists(dll_path):
        print(f"!! missing {dll_path}")
        return None

    manifest = {
        "name": mod["pkg"],
        "version_number": mod["ver"],
        "description": mod["desc"],
        "website_url": WEBSITE,
        "dependencies": [],
        "icon": "icon.png",
        "readme": "README.md",
        "has_update": True,
    }

    fname = f"{AUTHOR}-{mod['pkg']}-{mod['ver']}.zip"
    out_path = os.path.join(OUT, fname)
    os.makedirs(OUT, exist_ok=True)
    with zipfile.ZipFile(out_path, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("manifest.json", json.dumps(manifest, indent=4))
        z.writestr("icon.png", make_icon(mod["color"], mod["letter"]))
        z.writestr("README.md", mod["readme"])
        z.write(dll_path, f"BepInEx/plugins/{mod['dll']}.dll")
    print(f"OK {fname} ({os.path.getsize(out_path)} bytes)")
    return out_path


if __name__ == "__main__":
    for m in MODS:
        build(m)
    print(f"\nPackages written to {OUT}")
