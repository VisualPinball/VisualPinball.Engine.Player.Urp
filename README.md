# Visual Pinball Engine Player — URP

The Universal Render Pipeline (URP) player for Visual Pinball Engine. This Unity project loads packaged `.vpe` tables using the URP material and lighting integration, with screen space reflections and ambient occlusion configured in the desktop renderer.

The table browser, UI Toolkit screens, settings, input bindings, and table lifecycle live in the shared `VisualPinball.Engine.Player` package. This repository supplies the URP scene, renderer assets, and environment setup.

## Requirements

- Unity **6000.5.0f1**, as recorded in [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt).
- URP **17.5.0**, resolved through [Packages/manifest.json](Packages/manifest.json).
- Git on `PATH` for Unity's Git package dependencies.
- Windows for the current native keyboard and cabinet input path.
- Packaged `.vpe` tables and the game logic dependencies required by those tables.

## Local dependencies

Keep this project and its dependencies as siblings under one parent directory. The manifest uses local `file:../../...` package references; cloning this project alone does not provide those packages.

| Sibling repository / package directory | Purpose |
| --- | --- |
| `VisualPinball.Engine.Player` | Shared player UI, settings, input, and table loading |
| `VisualPinball.Engine` | Core engine and Unity integration |
| `VisualPinball.Unity.Urp` | URP material, light, and render pipeline integration |
| `VisualPinball.Engine.PinMAME/VisualPinball.Engine.PinMAME.Unity` | PinMAME game logic |
| `VisualPinball.Engine.Mpf` | Mission Pinball Framework game logic |
| `VisualPinball.Engine.DMD/VisualPinball.Engine.DMD.Unity` | DMD integration |
| `VisualPinball.Engine.DOF/VisualPinball.Engine.DOF.Unity` | DirectOutput Framework (cabinet toys); clone the repository with `--recurse-submodules` |
| `VisualPinball.Unity.VisualScripting` | Visual Scripting game logic |
| `VisualPinball.Unity.WebShow` | Web display integration |

The screen space reflection renderer feature is embedded in [Packages/com.unity.universal-screenspacereflection](Packages/com.unity.universal-screenspacereflection). Unity resolves the remaining registry and Git dependencies from the manifest. If a local package cannot be found, check the sibling directory layout and the package path first. Follow the engine and game logic packages' build instructions when their managed assemblies or native plugins need to be rebuilt.

## Run a table

1. Add this repository's root directory to Unity Hub and open it with the pinned editor version.
2. Let Unity resolve packages and finish importing, then open [Assets/Scenes/PlayerScene.unity](Assets/Scenes/PlayerScene.unity).
3. Enter Play mode. Choose your table directory in the player's settings; the default is `Documents/VPE Tables`.
4. Place `.vpe` files directly in that directory. The browser scans the directory's top level.
5. Configure ROM folders for tables that use PinMAME, then select and launch a table from the browser.

The shared package also provides **VPE → Load Test → Launch** for editor testing. Player preferences are saved to `%LOCALAPPDATA%\VisualPinball.Engine.Player.Urp\player-config.json` on Windows. The TrueTrace project currently uses the same product name and therefore shares this settings file.

## Rendering and environment

The desktop **PC** quality level uses [PC_RPAsset.asset](Assets/Settings/PC_RPAsset.asset) and [PC_Renderer.asset](Assets/Settings/PC_Renderer.asset). The project also contains a **Mobile** quality level with separate renderer assets.

The skybox material and the scene's environment component reference cubemaps from the shared player package's `Assets/Environment/` folder. The scene starts with `Blur2.hdr`. To try a local HDRI, import it as a cubemap in this project's ignored `Assets/Environment/` folder and add it to the component's HDRI list.

[UrpEnvironmentSetup.cs](Assets/Runtime/UrpEnvironmentSetup.cs) supplies runtime skybox ambient lighting and custom cubemap reflections for tables loaded after startup. Import HDRIs used by this component with **Texture Shape = Cube**. When multiple HDRIs are assigned, **H** cycles through them by default; switching also changes the shared skybox material.

The editor tools in [EnvironmentSetupTool.cs](Assets/Editor/EnvironmentSetupTool.cs) provide:

- **VPE → Setup → Apply Warehouse Environment**: applies the warehouse HDRI, lights, and post exposure, then saves the scene and assets. It expects `Assets/Environment/Abandoned_12k.hdr` as a cubemap.
- **VPE → Setup → Apply Test Environment (runtime)**: reads `env-test.json` from the project root and applies a temporary environment in Play mode for comparisons with HDRP.
- **VPE → Setup → Dump Environment State**: logs the live skybox, ambient probe, reflections, and camera post processing state.
- **VPE → Setup → Measure HDRI Luminances**: measures the HDRIs used by the calibration helper.

## Build

Open Unity's **Build Profiles**, select the target platform, and include `Assets/Scenes/PlayerScene.unity`. It is the enabled scene in [EditorBuildSettings.asset](ProjectSettings/EditorBuildSettings.asset). For desktop rendering, select the **PC** quality level and check its reflection and ambient occlusion renderer features.

The current shared player package registers `VpeShaderVariantBuildGuard` for all standalone builds, including this URP project. This project does not yet contain its required `Assets/Settings/VpeResolverVariants.shadervariants` collection.

Before building, choose **VPE → Shaders → Open Shader Tracking Settings**, clear the tracked variants, and load representative tables in Play mode. Draw their materials from several camera angles, save the collection at the required path, and run **VPE → Shaders → Wire Variant Collection Into Preloaded Shaders**. The build guard requires a nonempty, preloaded collection.

Verify tables in the standalone player after building, particularly metal reflections, transparent plastics, insert lighting, and loading a second table after unloading the first.

## Where changes belong

Keep shared player behavior in `VisualPinball.Engine.Player`, core and general Unity behavior in `VisualPinball.Engine`, and URP integration in `VisualPinball.Unity.Urp`. Use this project for its scene, renderer configuration, and environment setup.

The other player projects are `VisualPinball.Engine.Player.Hdrp` for HDRP rendering and `VisualPinball.Engine.Player.TrueTrace` for the experimental TrueTrace integration.

## License

This project is licensed under the [GNU General Public License, version 3 or any later version](LICENSE) (`GPL-3.0-or-later`).