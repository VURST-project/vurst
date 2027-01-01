# OBS Spout validation

Windows, OBS Studio 32.0.4, the official [Spout2 release 1.10.0](https://github.com/Off-World-Live/obs-spout2-plugin/releases/tag/1.10.0) (the release ZIP is named 1.9.0), and a separate portable OBS instance. Release 1.13.0 was rejected by OBS 32.0.4 because its binary was built against libobs 32.1; do not install that binary into OBS 32.0.4.

The VURST render texture is RGBA with transparent clear, and Spout keeps alpha. In OBS add Spout2 Capture, choose VURST (VURST-Validation for the synthetic test), and select the Premultiplied Alpha composite mode. Both programs must render on the same GPU. No normal OBS profile or scene collection changes are required for the validation workflow.

Test source: launch the built VURST player with `-batchmode -force-d3d11 -vurst-spout-validation`. A red moving object and a half-transparent blue object are rendered into the actual Spout output buffer; source name VURST-Validation, 1920 x 1080, auto-stop after 90 s. No personal avatar is loaded. No recording or streaming is required.

Validation evidence:
- In a two-color OBS scene, corner RGB (64,96,64) and (192,128,32) exactly matched the background sources.
- Fully opaque red rendered (255,0,0). Half-transparent blue rendered over the green background with (32,48,219), preserving the expected half-strength red and green background contribution.
- Two successive screenshots showed changed pixels within the moving red object; restarting the sender reconnected without modifying the OBS source.
- OBS streaming and recording remained stopped. The portable test process was closed after verification.

This verifies the real Spout receiver and premultiplied alpha path for synthetic imagery, not personal-avatar live capture or every OBS/plugin combination.
