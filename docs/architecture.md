# VURST plugin architecture (target)

Status: proposal based on the project architecture sketch; not a claim of implemented plugin loading.

## Layers

- **VURST (Unity host)** owns the application lifecycle, avatar scene, UI Toolkit panels, settings, render scheduling, and composition. It uses UnityEngine and the VURST Plugin API.
- **Plugin SDK** provides the versioned public contracts, lifecycle, capability metadata, service interfaces, and shared immutable data types. The host and plugins depend on the SDK, never on one another's implementation. Native libraries are not SDK dependencies.
- **Plugin API** is the entry point for discovering/registering providers and invoking services. The host determines which providers are enabled, their settings and permissions.
- **Services** provide stable capabilities; each uses only the required driver or library through an adapter. Third-party plugins can implement a documented capability or add a compatible extension.
- **Drivers/libraries** wrap device APIs, inference and video transport without depending on UI or host internals.

```mermaid
flowchart LR
    U[User] <--> H[VURST Unity Host]
    H --> API[Plugin API / SDK contracts]
    H --> UE[UnityEngine]
    API --> C[Camera Service]
    API --> V[Video Service]
    API --> A[Audio Service]
    API --> P[Post Effect Service]
    API --> S[Sensing Service]
    API --> N[NDI Service]
    API --> T[Third-party Plugin]
    C <--> CD[Camera Driver]
    V <--> VD[Video Driver]
    A <--> AD[Audio Driver]
    S <--> SL[Sensing Library]
    N <--> NL[NDI Library]
    NL --> R[NDI Receiver]
    T <--> TL[Third-party Library]
    V -. candidate provider .-> SP[Spout]
```

The first iteration uses Spout instead of NDI; NDI remains a separate future capability.
The SDK is a dependency boundary, not a process boundary. Start with trusted, explicitly enabled, in-process Unity packages and avoid assuming arbitrary DLL loading constitutes isolation.

## Responsibilities and current migration

| Capability | Target boundary | Current foundation |
| --- | --- | --- |
| Camera | Physical camera device enumeration, configuration and capture; virtual camera controls remain part of host composition | StudioCamera renders an avatar into a transparent texture; independent service-camera supports explicit local capture, hardware verification pending |
| Video | Frame/output lifecycle and transport adapters | KlakSpout sender wired to RGBA render texture; real receiver verification pending |
| Audio | Device selection and local sample/level stream | MicrophoneLipSync implemented; live input unverified |
| Post Effect | Explicit frame-in/frame-out render effects, preserve alpha when required | No provider yet |
| Sensing | Face and hand landmark/pose contract; calibrate and retarget in host | TrackingFrame / ITrackingProvider placeholder; MediaPipe adapter pending |
| NDI | Optional network video output | Deferred |
| Third-party plugins | Capability registration and SDK-compatibility contract | Deferred |

## Contract guardrails

- Lifecycle: initialize/configure, explicit start, stop, dispose; no access to webcam/microphone until user enables capture.
- Frame streams carry timestamp, coordinate conventions, dimensions/format, and documented ownership and lifetime. Do not expose mutable provider-owned buffers after a frame is released.
- Unity object/GPU work happens on the Unity main thread; inference may run on a worker with bounded latest-frame delivery, not unbounded queues.
- A plugin declares ID, version, SDK compatibility, capabilities, dependencies and required permissions. Reject incompatible plugins and unavailable dependencies before activating.
- Configuration schemas and diagnostics must be usable by both GUI and developer tooling. Errors remain distinguishable from an empty/absent frame.
- Provider failures are contained where possible. Native/in-process plugins are trusted code and cannot be sandboxed merely by exposing an interface.

## Repository strategy (proposal)

1. Start with the verified Unity project in the public VURST repository.
2. Extract a versioned UPM Package for the SDK (e.g. com.vurst.plugin-sdk) once the first two real providers define a minimal reusable contract. Split SDK into a separate repository if independent distribution is desired.
3. Move built-in Camera, Video/Spout, Audio and Sensing providers behind SDK contracts incrementally; official providers can become separate UPM repositories when independently releasable.
4. NDI, post effects and third-party plugins follow once the host and SDK lifecycle is validated. Keep personal avatars, camera recordings, keys and generated models out of every repository.

Do not rewrite the verified app or introduce empty repositories just to match the target diagram. Confirm any public visibility and licenses separately.

## Pipeline contract
Each service owns independently scheduled typed stages. The default implementation executes PreHook, Action, PostHook, then the next enabled stage; users/plugins may insert, omit, disable or reorder stages when constructing a configuration. This is not a single shared clock across video, audio and sensing. Failure stops the service invocation and reports the stage and phase; device effects are not automatically rolled back. The SDK is extracted into the plugin-sdk UPM repository, and service-audio is the first official provider; the Unity host owns gain and VRM expression mapping. Both are pinned by commit in Packages/manifest.json.
