# MVP Sample Scene Setup Guide

This MVP does not include generated `.unity` scenes yet. Use these steps to create a quick validation scene manually.

## Basic Camera Demo

1. Create a new Unity scene.
2. Add a `Plane`.
3. Add a few cubes at different positions so camera rotation is visible.
4. Ensure the scene has a Camera tagged `MainCamera`.
5. Create an empty GameObject named `BudsVR Simulator`.
6. Add `BudsHeadtrackingReceiver`, `BudsHeadtrackingApplier`, and `BudsDebugHud`.
7. Assign the Camera transform to `BudsHeadtrackingApplier.target`.
8. Enter Play Mode.
9. Run:

```powershell
python .\tools\BudsHeadtrackingBridge.py --mock --port 7777 --rate-limit 90
```

## XR Origin Demo

1. Create or open a scene with an XR Origin.
2. Select the XR camera inside the origin.
3. Add `BudsVR Simulator` as an empty GameObject.
4. Add `BudsHeadtrackingReceiver`, `BudsHeadtrackingApplier`, and `BudsDebugHud`.
5. Assign the XR camera transform to the applier target.
6. Keep `useLocalRotation` enabled.
7. Use `AddToInitialRotation` or `XRHeadPoseSimulation`.

## 360 Preview Demo

1. Create a large inside-facing sphere or use a skybox material.
2. Place the Camera at the center.
3. Add the same three BudsVR components.
4. Assign the Camera target.
5. Use mock bridge data to look around the sphere.

## Validation Checklist

- HUD state changes from `Listening` to `Tracking`.
- Sequence number increases.
- Packet rate is close to the Python `--rate-limit`, limited by Unity frame consumption when `useLatestOnly` is enabled.
- Pressing `R` makes the current orientation neutral.
- Increasing smoothing makes movement softer.
- Inverting yaw changes left/right behavior.
