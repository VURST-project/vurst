# VURST

<img src="brand/icon.png" width="96" alt="VURST logo">
A Windows-first VRM avatar studio for webcam-driven streaming and OBS.
## Foundation
Unity 6000.3.6f1, URP, UI Toolkit, UniVRM 0.131.5 and KlakSpout 2.0.6. Open the project using Unity Hub, open Assets/VURST/Scenes/Studio.unity, then enter Play Mode. Choose a local VRM file (VRM 1.0 or migration from 0.x), adjust the camera and background, and optionally enable microphone LipSync and Spout.
The preview and Spout use the same RGBA render texture, without including the control UI. Spout is disabled by default. Optional MediaPipe sensing is available via the independent service package. No tracking data, voice or avatar is uploaded. Desktop quit requests stop capture, tracking, microphone and output before normal Unity termination. No personal VRM or model weights are included.
The Studio tabs separate scene, avatar, tracking, calibration, audio and output; the Inspector can collapse and the header directly controls camera, tracking, microphone and Spout. Active devices/output have a red status indicator. Both viewports support Unity-style Alt-left orbit, middle-button pan, Alt-right drag zoom and wheel zoom; W/E select move/rotate, and F resets the calibration authoring viewpoint. Ctrl+Z undoes camera/crop edits; Ctrl+Y or Ctrl+Shift+Z redoes them. A drag counts as one edit, and capture controls are excluded. Per-control help buttons show contextual tips without cluttering the inspector. A local-only 3D calibration view lets you move and rotate the physical webcam proxy relative to the avatar without altering Spout. On the calibration tab, the full upright camera input and the avatar rendered from the configured physical position, rotation and FOV appear side by side. Capture remains opt-in; the comparison is local only and bypasses the inference crop. With face tracking and a VRM loaded, Estimate placement fits the avatar eye anchors to tracked eye locations using the current rotation and FOV, including crop remapping. It is an approximate framing aid rather than a measurement of physical camera distance. The camera preview supports a normalized crop applied before inference.
Preferences are saved locally to a versioned studio-settings.json under the user application data directory and restored on launch, including the last successfully loaded local VRM. Camera, microphone, tracking and Spout always require explicit opt-in again. The neutral sensing reference is session-local; raw capture data is never saved.
## Next
This version maps jaw, blinks, measured 3D head rotation, relative eye gaze and conservative finger flexion through the normalized UniVRM control rig. Wrist orientation and arm IK remain next. Live tracking accuracy remains to be verified. Full-body tracking, NDI, animation are out of scope.
Reference: https://github.com/homuler/MediaPipeUnityPlugin/releases/tag/v0.16.3

## Verification
Windows executable: Build/VURST.exe (generated, not committed). The native file picker and path field accept local VRM files.
Build using Unity batch mode and the Vurst.Editor.StudioBootstrap.BuildWindows method. To run the GPU smoke test, launch the executable with -batchmode -force-d3d11 -vurst-smoke; optionally append -vurst-test-vrm followed by a local permitted VRM path. The test checks pixels for transparent and solid background, validates capture defaults and the tracking contract, and optionally checks actual VRM import, expression setter, rendered visible pixels and preservation on invalid import. No camera or microphone is used in smoke mode. Spout receiver and live tracking remain hardware verification tasks.

## Architecture
See [target plugin architecture](docs/architecture.md) for the proposed SDK, service and driver boundaries.

## License
VURST-owned source and documentation are MIT licensed. See [LICENSE.md](LICENSE.md) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Camera input is provided by the official service-camera package. On Windows, a Media Foundation source reader is preferred, with Unity WebCamTexture as a fallback after native shutdown. Select and explicitly enable a local webcam; frames remain in memory for the optional sensing adapter. If the active format provides camera intrinsics, horizontal and vertical FOV are calculated automatically. Otherwise enter the camera specifications manually; no values are inferred from resolution alone. No raw camera image is sent to OBS. Hardware verification is opt-in.

## Optional local sensing
Close Unity and run `./scripts/enable-sensing.ps1` in PowerShell. This validates pinned upstream assets and adds the native UPM tarball and Sensing service to the local manifest. It does not activate devices. Reopen Unity, refresh/select/enable the webcam, then explicitly enable face/hand tracking. Models live locally under StreamingAssets/Models and are not committed. The default checked-in manifest remains buildable without MediaPipe. Local manifest/lock changes are intentionally not committed. Run the script with -Disable to remove the optional provider.

A separate worker receives the latest frame at the selected tracking rate; no frame backlog or raw image output. Input resolution/FPS, maximum inference resolution/FPS, and avatar output resolution/render FPS are independently selectable. Requested camera and tracking FPS are limits, not a guarantee. The diagnostic panel displays measured rendering, capture and inference timing; its orientation and scaling use a GPU shader when available. Failed, absent and stale detections clear the pose. Microphone owns jaw while microphone LipSync is active. Finger flexion uses geometric joint angles and returns to neutral on lost tracking. Physical webcam placement supports mount-angle and neutral pose correction; height and distance can suggest pitch. FOV sets the calibration comparison projection; it does not correct lens distortion. Live calibration accuracy, wrist orientation and arm IK remain unverified or unimplemented.

For local OBS verification, launch the player with `-batchmode -force-d3d11 -vurst-spout-validation` to send synthetic geometry only as VURST-Validation for 90 seconds. This mode does not load an avatar or activate capture devices.

In OBS, install a compatible [Spout2 Capture plugin](https://github.com/Off-World-Live/obs-spout2-plugin/releases), choose the VURST sender, and set the composite mode to Premultiplied Alpha. Use the same GPU for both applications.
