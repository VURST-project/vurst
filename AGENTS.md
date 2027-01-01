# VURST development
- Unity 6000.3.6f1; URP, UI Toolkit; keep package versions and lockfile reproducible.
- Separate avatar import, camera, tracking provider, lip sync, UI and streaming output. No network activity for camera/microphone/model data. Default capture off; user opt-in only.
- Never commit personal avatars, recordings, local paths, credentials or model weights.
- Keep English README canonical with a matching Japanese translation.
- Verify the actual Studio scene and Windows build before claiming functionality; distinguish simulated, build-tested and hardware-verified behavior.
- Open an issue before substantive implementation or verification changes, and link the pull request to it. Record transient verification outcomes in the issue or PR; keep source documentation limited to durable architecture, setup and usage. Do not include personal environment details.
- Keep the Studio interface compact and focused on controls and current state. Use LINE Seed JP and the licensed FreeGameUI assets. Put explanations in per-control help popovers instead of global Tips or persistent paragraphs; check contrast and layout in the actual player.
