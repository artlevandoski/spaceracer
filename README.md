<img width="1280" height="720" alt="Space-Racer-Shelf-Card-Official-Logo-1280x720" src="https://github.com/user-attachments/assets/1d46e719-b7ae-486d-b921-416c731b9d82" />

# Space Racer

A tabletop racing game for the [Board](https://board.fun) console. Place a racer wedge in the glowing starting area, slide it between lanes to dodge oncoming ships, and see how many you can pass.

This repository is a Unity port of the original BoardFlight (PixiJS) web build, v0.0.13. Gameplay, artwork, audio and tuning match the web version.

## Requirements

- **Unity 6000.6.4f1** with **Android Build Support**, including OpenJDK and the Android SDK and NDK tools (all installed through Unity Hub)
- A Board console and the arcade piece set (the four racer wedges) to play on hardware
- `board-connect-windows-amd64.exe`, Board's developer tool, to install builds over Wi-Fi. It isn't in the repository; put it in the project root.

## Getting started

1. Open the project folder in Unity Hub with 6000.6.4f1.
2. Run **Space Racer → Set Up Project** once. It applies the Board SDK settings (app ID, piece model), the Android player settings Board needs, and creates the game scene.
3. Open `Assets/SpaceRacer/Scenes/SpaceRacer.unity` and press **Play**.

In the editor, the mouse stands in for the wedge, as in the web version's desktop preview. To use the Board SDK's contact simulator instead, tick **Simulate Device In Editor** on the `Space Racer` object.

## Building

Everything is under the **Space Racer** menu:

| Menu item | Output | Use it for |
|---|---|---|
| Build Board APK | `Builds/Board/SpaceRacer.apk` | Installing on your own Board for testing (signed with Unity's debug key) |
| Build Board APK (Unsigned, for store upload) | `Builds/Board/SpaceRacer-unsigned.apk` | Uploading to the Board store |
| Build Windows Preview | `Builds/Windows/Space Racer.exe` | Quick desktop testing |

Before submitting a new version, raise `kVersionName` and `kVersionCode` in `Assets/SpaceRacer/Editor/SpaceRacerProjectSetup.cs` and run **Set Up Project** again.

### Command-line builds

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe" -batchmode -nographics -quit -projectPath . -buildTarget Android -executeMethod SpaceRacer.Editor.SpaceRacerProjectSetup.BatchBuildBoardUnsignedApk -logFile build.log
```

Other entry points: `BatchBuildBoardApk`, `BatchBuildWindowsPreview` and `BatchSetUp`.

## Installing on a Board

```powershell
.\board-connect-windows-amd64.exe pair                 # once; tap Approve on the Board
.\board-connect-windows-amd64.exe install "Builds\Board\SpaceRacer.apk" --launch
.\board-connect-windows-amd64.exe logs com.d24.spaceracer
```

Android won't install an unsigned APK, so use the signed test build here.

## Board store requirements

The unsigned store build is set up to pass Board's checks automatically:

| Requirement | How it's met |
|---|---|
| Unsigned release APK | The unsigned build exports the Gradle project, removes release signing and runs Gradle itself |
| `targetSdkVersion` 33 exactly | `BoardTargetSdkPatch` rewrites the target in the generated Gradle project. Unity still compiles against API 34, because its bundled SDK has no API 33 platform. |
| arm64-v8a only | Player Settings: IL2CPP, ARM64 |
| No permissions | `BoardTargetSdkPatch` strips Unity's `INTERNET` permission with `tools:node="remove"` |
| Runs offline | No networking code. `StripVideoShaders` removes Unity's video shaders, whose source contains a web link, and the project bundles no font files. |

The only web addresses left in the APK are the license credits of Unity's built-in font, inside Unity's own `unity default resources` file, which every Unity game ships. They're text, not network calls.

## Project layout

```
Assets/SpaceRacer/
  Scripts/
    SpaceRacerApp.cs      Bootstrap: canvas, Board input, 60 Hz loop, music, Board pause menu, wedge mapping
    SpaceRacerGame.cs     The game: screens, race phases, traffic, scoring, rendering
    Shape.cs              Vector graphic for uGUI (rects, rounded rects, circles, polygons)
    UiKit.cs              Pixi-style layout helpers, fonts and text outlines
    PlayerProfiles.cs     Board player picker and "Playing as" profile
    SpaceRacerAutoTest.cs Scripted smoke test (see below)
  Editor/
    SpaceRacerProjectSetup.cs  Menu items, project settings, builds
    BoardTargetSdkPatch.cs     Gradle tweaks for the Board store (target SDK 33, no permissions)
    StripVideoShaders.cs       Removes Unity's unused video shaders from builds
  Resources/SpaceRacer/   Backgrounds, ships, UI art and audio from the original game
Assets/StreamingAssets/arcade.tflite   Board piece model shipped with the original game
Packages/fun.board/                    Board Unity SDK 3.3.0 (embedded and patched, see below)
```

## Notes

- **Board SDK patch.** SDK 3.3.0 doesn't compile on Unity 6000.6 because `GetInstanceID` and `InstanceIDToObject` are now errors. The SDK is embedded in `Packages/fun.board` with two small fixes, in `Runtime/Input/BoardInput.cs` and `Runtime/Input/Simulation/BoardContactSimulationIcon.cs`. Reapply them if you update the SDK.
- **Wedge glyph IDs.** The Unity SDK numbers glyphs from 0, so the racer wedges are pink 4, yellow 5, purple 6 and orange 7. The web SDK numbered them from 1 (5–8).
- **Engine trails.** Enemy ships use per-ship trail placement (`kTrailPlacement` in `SpaceRacerGame.cs`). The player's trail is offset per wedge (`PieceMap.TrailOffset` in `SpaceRacerApp.cs`), tuned by eye on a real Board.
- **Fonts.** The game uses the system's Roboto font on Board and Segoe UI on Windows, as the web version did. Unity's built-in font is the last resort.
- **Not ported.** The web build's "Update available" button and BoardFlight analytics, which have no equivalent in a native Board app.

## Automated smoke test

Launch a desktop build with `-autotest <folder>`. It plays through every screen with scripted input (title, player switch, countdown, racing, off-track pause, crash, end screen), saves a screenshot of each, then quits:

```powershell
& ".\Builds\Windows\Space Racer.exe" -autotest "$env:TEMP\space-racer-shots"
```
