# ArMeasure

Android AR app for measuring real-world distance, area, and height with your phone camera.

## Features

- **Distance** — tap points on detected surfaces to measure a segment or a chain of segments, with a live preview line and distance from the last point to the reticle
- **Snapping** — the reticle snaps to nearby existing points (screen-space radius) with a visual cue
- **Area** — outline a polygon on a plane, close it at the first point, and see a semi-transparent fill, edge lengths, and area in m² or ft²
- **Height** — tap a base on the floor, then a top point; a vertical guide follows your aim and a height label is shown
- **Units** — toggle metres and feet (centimetres under 1 m, inches under 1 ft)
- **Capture / Share** — hides the toolbar, reticle, plane overlay, scan hint, and tracking status, then captures the camera feed with measurements drawn, saves a JPEG to `Pictures/ArMeasure`, and opens the Android share sheet
- Undo last point, Clear all measurements, and New to finish the current chain/shape and start another
- Subtle dotted plane overlay without boundary outlines, constant on-screen reticle and markers, billboard distance labels, light haptic feedback, and a safe-area-aware bottom bar
- Label collision avoidance gently separates overlapping edge-length and area pills in screen space
- Tracking status pill near the top reports initializing, low light, fast motion, and low-texture surfaces, and hides once tracking is normal

- **Drag-to-adjust & magnifier loupe** — touch and drag any placed point in Distance, Area, or Height mode to fine-tune its position with a live circular zoomed-in loupe above your finger, haptic feedback, and Undo support
- **Raycast smoothing & outlier filtering** — multi-frame sliding-window smoothing with single-frame depth-spike rejection keeps the reticle steady while bypassing smoothing lag when snapping to existing points

- **ARCore Anchors** — placed points attach to ARCore plane or world anchors (`ARAnchorManager`) and sync as ARCore refines its map so measurements stay locked with minimal drift, with clean anchor lifecycle on drag, Undo, and Clear
- **Optional ARCore Depth API fallback** — uses `AROcclusionManager` (`NoOcclusion`) and `TrackableType.Depth` raycasting when no detected plane is under the reticle on Depth-capable devices, with automatic fallback to plane-only raycasting on other devices

- **Segment angles & 90°/180° snapping** — displays compact interior vertex angle badges in Distance and Area modes (with label collision avoidance) and snaps aim within ±4° of 90° or 180° with haptic feedback
- **Volume / 3D Box mode** — 4-step workflow (Length → Width → Height) with crisp 12-edge wireframe, translucent box fill, L/W/H labels, and volume readout in m³ / L / cm³ or ft³ / in³
- **Measurement History & CSV export** — top-right Save and History pills (plus auto-save on Share) persist measurements with thumbnails and editable notes, viewable in a History drawer with RFC-4180 CSV export via Android Share

Version **0.8.0** (Android versionCode 9).

## Requirements

- An **ARCore-supported** Android phone running **Android 7.1 (API 25)** or later
- **Unity 6000.3.29f1** LTS (Editor + Android Build Support, including the matching Android SDK, NDK, and OpenJDK)
- Project packages: **AR Foundation 6.7.1**, **ARCore XR Plugin 6.7.1**, URP 17.3.0

Package identifier: `com.shreyas.armeasure`. Application name: **ArMeasure**.

## Project structure

```
Assets/
  ArMeasure/
    Editor/                 Editor setup and reorganize menus (do not re-run older ones destructively)
    Materials/              Plane grid, lines, reticle, points, area fill, height guide
    Prefabs/                AR default plane
    Scenes/                 MeasureScene.unity (the build scene)
    Scripts/
      AR/                   Feathered AR plane overlay
      Core/                 Android haptics and native share helper
      Measure/              MeasureApp and Distance / Area / Height / Capture partials
      UI/                   Safe-area fitter
    Shaders/                Plane grid, reticle, lines, point dots, area fill
    Textures/
      Icons/                App icon (adaptive + legacy)
      UI/                   Bottom-bar and label sprites
  Plugins/Android/          VIBRATE permission and share FileProvider / MediaStore library
  Settings/                 URP and quality assets
  XR/                       ARCore / XR settings
ProjectSettings/            Player, build, and XR project settings
```

Unity-generated folders (`Library/`, `Temp/`, `Logs/`, `UserSettings/`) and built APKs are not committed.

## Open the project

1. Install **Unity 6000.3.29f1** with **Android Build Support**.
2. In Unity Hub, add the project folder and open it with that Editor version.
3. Open `Assets/ArMeasure/Scenes/MeasureScene.unity` if it is not already loaded.

Headless / CLI (Unity CLI 1.0.x), from a shell that has `unity` on `PATH`:

```bash
unity open /path/to/ArMeasure --batchmode --until-ready --timeout 300 --format json \
  --args "-nographics -logFile /tmp/unity-logs/editor.log"
```

Do not pass `--log-file` to `unity open`; use `-logFile` inside `--args`. Sign in with `unity auth login` if the Editor needs a licensed account.

## Build an Android APK

This project uses the **Android** build profile under `Assets/Settings/Build Profiles/`. The build scene is `Assets/ArMeasure/Scenes/MeasureScene.unity`.

**In the Editor:** File → Build Profiles → Android → Build, and choose an output path (for example `ArMeasure.apk`).

**CLI** (the command used for the 0.4.0 build; change the paths as needed):

```bash
unity build /path/to/ArMeasure \
  --profile Android \
  --output /path/to/ArMeasure.apk \
  --android-export-type apk \
  --android-symbol-type none \
  --allow-dirty-build \
  --log-file /tmp/unity-logs/android-build.log \
  --timeout 3600 \
  --format json
```

`unity build` needs the Android build profile. `--nographics` is reserved on `unity build` (it is fine on `unity open` via `--args`).

The APK is **debug-signed** for sideload testing. Keep using the same debug keystore if you want later builds to upgrade in place. Do not ship `BurstDebugInformation_DoNotShip` or build provenance files.

## Install and run

1. Copy `ArMeasure.apk` to an ARCore-capable Android phone (7.1+).
2. Allow installs from the source you use, then install the APK.
3. Grant the camera permission when prompted. On Android 9 and earlier, the first Share may also ask for storage permission.
4. Launch **ArMeasure**, point the camera at a well-lit, textured surface, and wait for planes to appear.

## How to use

Move the phone slowly until a surface is found. The scan hint hides after the first plane. The reticle sits on the hit surface; it dims when there is no hit.

**Distance** (default)

1. Tap to place the first point, then tap further points to add segments. Each segment shows its length; a running total stays on screen.
2. A live preview line and distance follow the reticle from the last point.
3. Aim near an existing point to snap to it.
4. **New** finishes the current chain and starts a new one. You can also double-tap the last point to end the chain.
5. **Undo** removes the last point. **Clear** removes every measurement in all modes.
6. **m / ft** switches units.

**Area**

1. Switch to **Area** in the bottom bar.
2. Tap points on the same plane to outline a polygon.
3. Close the shape by tapping or snapping back to the first point (you need at least three points).
4. The polygon fills, edge lengths appear, and the area is shown at the centroid in m² or ft², following the units toggle.
5. **New** starts another polygon. **Undo** removes the last vertex of the current outline (or the last finished shape if none is in progress).

**Height**

1. Switch to **Height**.
2. Tap a base point on a detected floor / horizontal plane.
3. A vertical guide follows your aim (a hit on a vertical plane, or the closest point between the camera ray and a vertical line from the base).
4. Tap to set the top. The height label stays on the measurement.
5. **New** starts another height. **Undo** clears the in-progress or last height.

**Capture / Share**

1. Frame the measurements you want to keep.
2. Tap the **Share** button. The bottom bar and chrome hide for one frame, the screen is captured, then the UI returns.
3. The JPEG is saved under `Pictures/ArMeasure` (MediaStore on Android 10+; a file plus `FileProvider` on older versions) and the system share sheet opens.

## Known limitations

- Builds produced here are **debug-signed** and meant for sideload testing, not Play Store distribution.
- Plane detection needs reasonable lighting and surface texture. Bare, dark, or featureless floors and walls may fail or drift.
- Area assumes the outline lies on (or is projected onto) a single plane. Self-intersecting polygons can produce a poor fill or area.
- Height is a vertical measure from a floor base; it is not a general 3D point-to-point tool.
- Share is implemented for Android only.

## Roadmap

Possible later work (not scheduled): a release-signed Play build, measurement history / export, and refinements from device testing. Please report issues after trying a new build on your phone.

## License

All rights reserved. Copyright © 2026 Shreyas S.
