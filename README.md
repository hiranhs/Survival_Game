# Cursed Island

A single-player First-Person 3D Survival Horror Adventure built in **Unity 6 (`6000.3.8f1`)** with the **High Definition Render Pipeline (HDRP)** by **Team ORZIO**.

## Game Overview

After surviving a plane crash on a remote, mist-covered island, you must explore the shoreline, find shelter in a wooden forest cabin, gather firewood, hunt for food, and survive the night. Ambushed while asleep and locked inside an ancient valley temple by the **Cursed Priest**, you must pick your prison cell lock, evade the patrolling Priest, recover four radio components, and repair the summit Radio Tower to call for helicopter rescue.

## Controls

| Input | Action |
| :--- | :--- |
| `W / A / S / D` | Move |
| `Mouse` | Look around |
| `Left Shift` | Sprint (uses stamina) |
| `Space` | Jump |
| `C` | Crouch (toggle) |
| `E` | Interact (doors, pickups, campfire, bed, lockpick, radio tower) |
| `1 / 2 / Scroll` | Switch between Hands and Fire Axe |
| `Left Click` | Swing Fire Axe (chop trees / hunt rabbits) |
| `F` | Toggle Flashlight / Torch |
| `ESC` | Pause Menu / Cancel Lockpick |

## Project Structure

All 44 custom C# gameplay scripts live under `Assets/LastSignal/Scripts/`:

- `Assets/LastSignal/Scripts/Player/` - First-person movement & slope physics, procedural arm IK, Fire Axe controller, torch, HUD, and opening crash cutscene.
- `Assets/LastSignal/Scripts/Objectives/` - Story objective manager, 3D-to-2D waypoint HUD, trigger zones, and survival trackers.
- `Assets/LastSignal/Scripts/World/` - `IInteractable` world props, Cursed Priest 4-state AI, runtime terrain tree chopping, multi-stage campfire, rabbit AI, prison lockpick minigame, Radio Tower repair puzzle chain, time-of-day lighting, and narrative cutscenes.
- `Assets/LastSignal/Scripts/UI/` - Main Menu HD video controller, button effects, and global `[ESC]` Pause Menu.
- `Assets/Scenes/` - `MainMenu.unity` and `Game.unity`.

> **Note on Large Third-Party Assets:** Heavy third-party 3D asset packs (environment packs, models, and cutscene videos) are excluded from this Git repository via `.gitignore` to stay within GitHub storage limits. The complete runnable Unity project with all assets and the offline Windows build are included in the Game Jam submission package.

## Engine & Setup

- **Unity Version:** `6000.3.8f1` (Unity 6)
- **Render Pipeline:** HDRP `17.3.0`
- **Input:** Unity New Input System (`UnityEngine.InputSystem`)
- **Platform:** Windows 64-bit

## Team ORZIO

- **Tharindu Hiran Samaranayake** (Team Leader) - Lead Game Developer
- **G G Mahima Paseda Kusumsiri** - 3D Assets & Level Planning
- **M Sanchana Dimalsha Perera** - Audio Sourcing & QA Testing
- **K G Abhilash Thilakshana** - Media, Video & Documentation
