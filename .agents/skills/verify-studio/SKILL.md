---
name: verify-studio
description: Verify VURST Unity Studio changes without using personal camera, microphone or avatar data.
---
Use the pinned Unity editor. Open the Studio scene, inspect compile errors, and build Windows with Vurst.Editor.StudioBootstrap.BuildWindows. Use synthetic test inputs unless the user explicitly wants actual device testing. Validate alpha texture and Spout on a Windows receiver separately; distinguish the build from live output verification. Do not commit user files.
