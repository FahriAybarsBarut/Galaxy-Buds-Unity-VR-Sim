# BudsVR Simulator Troubleshooting

## Python Bridge

### Unity Receives No Packets

- Confirm Unity is in Play Mode.
- Confirm `BudsHeadtrackingReceiver.port` matches the Python `--port`.
- Use `127.0.0.1` for both sides first.
- Check whether another process is using UDP port `7777`.
- Try a different port, for example `7788`, on both Python and Unity.

### Python Starts But Unity Shows Lost

- Keep the Python bridge running while Unity is in Play Mode.
- Increase `connectionTimeout` temporarily if the machine is under heavy load.
- Run with `--verbose` to confirm packets are being sent.

### Binary or WebSocket Mode Does Not Work

The MVP supports UDP JSON only. `--binary`, `--websocket`, and `--tcp` are reserved for later phases.

## Unity

### Target Transform Missing

Assign a camera or XR camera transform to `BudsHeadtrackingApplier.target`. If the field is empty, the applier tries to use `Camera.main`, which requires the camera to have the `MainCamera` tag.

### Rotation Looks Backwards

Use `invertYaw`, `invertPitch`, or `invertRoll` on `BudsHeadtrackingApplier`. Real Buds hardware will likely need a dedicated coordinate preset in phase 2.

### Rotation Is Too Jittery

- Increase `BudsSmoothingFilter.smoothing`.
- Try `Exponential` or `LowPass`.
- Increase `deadzoneDegrees` slightly.
- Keep `rejectSpikes` enabled.

### Rotation Feels Too Slow

- Lower `smoothing`.
- Set `maxAngularSpeedDegrees` higher.
- Confirm the Python bridge is running at `--rate-limit 90` or higher.

### Recenter Does Nothing

Recenter requires at least one valid packet. Start the Python bridge, wait for HUD sequence values to update, then press `R`.

### Socket Does Not Close On Play Mode Exit

`BudsHeadtrackingReceiver` calls `StopReceiver()` from `OnDisable`, `OnDestroy`, and `OnApplicationQuit`. If Unity still reports a port conflict, wait a second after leaving Play Mode or switch to a new UDP port.

## Known MVP Limitations

- Mock data only; real Galaxy Buds Pro Bluetooth input is phase 2.
- No positional tracking.
- No Editor tooling window yet.
- No XR Interaction Toolkit-specific helpers yet.
