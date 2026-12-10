# Development workflow

## Environment

Use Unity 6000.3.24f1 with Android, SDK/NDK and OpenJDK modules. Keep ProjectVersion.txt and
packages-lock.json with source. Let Package Manager resolve dependencies.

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
3. Run setup validation and the four EditMode tests after changing XR, scenes or builds.
4. Switch to Android, then build the development APK from the AeroSim VR menu.
5. Deploy using QUEST_TESTING.md and record actual device results.
6. Check in source, settings, packages, LocalPackages, Tools, Documentation and matching
   .meta files using UVCS after the workspace is connected.

```powershell
unity status --format json
unity command script eval --caller plugin --skill unity-cli --code 'AeroSimVR.Editor.QuestBuild.ValidateSetup();' --format json
unity command test run --caller plugin --skill unity-cli --mode editor --filter AeroSimVR.Tests --format json
```

Fresh working copies import packages and saved scenes automatically. Setup > Apply Quest 3
Settings repairs the platform configuration. Create or Open Device Proof opens the existing
scene without rebuilding it. Aircraft config creation preserves existing numerical values.
Tools/EditorScripts/InstallXR.cs records the initial install; it is not a startup hook.

## Architecture

Runtime/Core contains proof telemetry, Runtime/XR contains seat calibration, the power
test button and ControllerFlightInput, Runtime/Config contains AircraftConfig, and
Runtime/Flight contains ControlSurfaceRig and FlightInputShaping. Other module directories
are reserved. No flight forces or aircraft motion are implemented.

ControlSurfaceRig rotates each surface about a stored local hinge axis from its rest pose,
rate-limited in LateUpdate (visual only). Signs: horizontal surfaces trailing edge up,
rudders trailing edge right, canopy open. ControllerFlightInput samples controllers in
Update and exposes Pitch/Roll/Yaw/Flaps; a future fixed-step flight model should read those
in FixedUpdate rather than sampling devices itself. Axes use a 0.12 dead zone and 0.35 expo.
The import tool (Editor/FA18InspiredImport.cs) derives hinge axes and signs from geometry. Config defaults are provisional
authoring inputs with units, not validated real-world F/A-18 performance data.

The test pilot eye anchor is at 1.2 m. Recenter moves XROrigin once, aligning position/yaw.
Adjust SeatCalibration.heightAdjustment in the Inspector for reach testing. B or editor R
recenters. Locomotion is inactive. The status panel is passive world-space uGUI/TMP; POWER
uses XRI selection and a collider. Unsupported simulated haptics do not prove device haptics.

## Source control

User preference: Unity Version Control. Preview selected existing VRFS cloud project,
organization ID 18967985753256, repository VRFS, workspace VRFS, region asiaeast1-00.
It reported no new subscription or billable change. Automatic approval review blocked
repository creation because it could publish private project files externally. The user then
explicitly chose to keep the project local. No cloud repository or local UVCS workspace was
created. Do not retry cloud setup unless the user requests it later.
Local .gitignore/.gitattributes are inert compatibility files; Git is not initialized.

ignore.conf excludes generated folders, IDE outputs, environment files and signing keys.
Use Visible Meta Files and Force Text. UVCS handles binary art directly; Git LFS is unnecessary.
