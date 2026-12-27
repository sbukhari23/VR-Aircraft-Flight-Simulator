# Development workflow

## Environment

Use Unity 6000.3.24f1 with Android, SDK/NDK and OpenJDK modules. (This repository uses 6000.6.1f1.) Let Package Manager resolve dependencies.

Android uses ARM64, IL2CPP, Vulkan, Linear color, OpenXR with Meta Quest Support and
Oculus Touch/Quest Touch Plus profiles, single-pass instancing, and the Mobile URP asset.
Minimum Android API is 29; target API uses Unity's highest installed compatible API.
Development builds use ASTC and debug signing. Production signing is not configured.
Desktop XR startup is disabled so the simulator supplies devices.

Mobile URP starts with 4x MSAA, without HDR, depth/opaque texture copies or post-processing.
These are development settings; measure performance on headset. Physics remains at Unity's
default timestep, independent of headset refresh.
The OpenXR ambient-occlusion recommendation can remain after disabling that feature:
the installed rule checks renderer dependencies. Its help text confirms a disabled feature
avoids the performance overhead. The original renderer asset is retained for future editing.

Unity's [Quest profile reference](https://docs.unity.com/en-us/engine/6000.3/manual/xr/configuring-project-for/meta-quest-develop/build-profile)
documents Vulkan, ARM64 and IL2CPP defaults. The validator evaluates installed OpenXR Android
rules. It temporarily selects Android because OpenXR 1.18 Meta Quest rules consult the
selected group rather than the validation target argument.

## Everyday loop

1. Open QuestDeviceProof and press Play. Focus Game view for simulator input.
2. Work under Assets/AeroSimVR. Keep imported samples separate from game code.
3. Run setup validation and the EditMode tests after changing XR, scenes or builds.
4. Switch to Android, then build the development APK from the AeroSim VR menu.
5. Deploy using QUEST_TESTING.md and record actual device results.

```powershell
unity status --format json
unity command script eval --caller plugin --skill unity-cli --code 'AeroSimVR.Editor.QuestBuild.ValidateSetup();' --format json
unity command test run --caller plugin --skill unity-cli --mode editor --filter AeroSimVR.Tests --format json
```

Fresh working copies import packages and saved scenes automatically. Setup > Apply Quest 3
Settings repairs the platform configuration. Create or Open Device Proof opens the existing
scene without rebuilding it. Aircraft config creation preserves existing numerical values.
Tools/EditorScripts/InstallXR.cs records the initial install; it is not a startup hook.

## Architecture and source control

See `ARCHITECTURE.md` and `README.md` in this folder. The module is developed in a separate workspace and copied here; work on it in this
repository follows the group rules (one branch per feature, pull request into main, .meta files together with their assets).
