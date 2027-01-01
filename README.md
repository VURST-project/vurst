# VURST

<img src="brand/icon.png" width="96" alt="VURST logo">
A Windows-first VRM avatar studio for webcam-driven streaming and OBS.
## Foundation
Unity 6000.3.6f1, URP, UI Toolkit, UniVRM 0.131.5 and KlakSpout 2.0.6. Open the project using Unity Hub, open Assets/VURST/Scenes/Studio.unity, then enter Play Mode. Choose a local VRM file (VRM 1.0 or migration from 0.x), adjust the camera and background, and optionally enable microphone LipSync and Spout.
The preview and Spout use the same RGBA render texture, without including the control UI. Spout is disabled by default. Webcam face/hand tracking is not implemented yet; TrackingFrame/ITrackingProvider define an integration boundary. No tracking data, voice or avatar is uploaded. No personal VRM or model weights are included.
## Next
Install the pinned prebuilt MediaPipe Unity Plugin (v0.16.3), and wire Face Landmarker and Hand Landmarker via the provider interface. Verify CPU inference on Windows, mirrored coordinates, 52 blendshapes, head pose, 21 landmarks per hand and humanoid IK. Full-body tracking, NDI, animation are out of scope.
Reference: https://github.com/homuler/MediaPipeUnityPlugin/releases/tag/v0.16.3

## Verification
Windows executable: Build/VURST.exe (generated, not committed). The native file picker and path field accept local VRM files.
Build using Unity batch mode and the Vurst.Editor.StudioBootstrap.BuildWindows method. To run the GPU smoke test, launch the executable with -batchmode -force-d3d11 -vurst-smoke; optionally append -vurst-test-vrm followed by a local permitted VRM path. The test checks pixels for transparent and solid background, validates capture defaults and the tracking contract, and optionally checks actual VRM import, expression setter, rendered visible pixels and preservation on invalid import. No camera or microphone is used in smoke mode. Spout receiver and live tracking remain hardware verification tasks.

## Architecture
See [target plugin architecture](docs/architecture.md) for the proposed SDK, service and driver boundaries.

## License
VURST-owned source and documentation are MIT licensed. See [LICENSE.md](LICENSE.md) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Camera input is provided by the official service-camera package. Refresh, select and explicitly enable a local webcam; frames remain in memory for the upcoming sensing adapter. No raw camera image is sent to OBS. Hardware verification is opt-in.
