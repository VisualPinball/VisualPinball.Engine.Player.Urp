using UnityEngine;
using UnityEngine.Rendering;

// Generates the skybox-based ambient + reflection at runtime. Unity does NOT auto-build the
// skybox ambient probe in play mode / builds when "Auto Generate" lighting is off and nothing
// is baked — it falls back to the flat ambient color (a cool gray), so the HDRI never lights the
// meshes. Calling DynamicGI.UpdateEnvironment() here drives ambient + reflections from the HDRI,
// matching the HDRP player. Runs before scene objects so the environment is ready immediately.
[DefaultExecutionOrder(-1000)]
public sealed class UrpEnvironmentSetup : MonoBehaviour
{
	private void Awake()
	{
		RenderSettings.ambientMode = AmbientMode.Skybox;

		// Drive the environment SPECULAR reflection (what metals reflect) straight from the HDRI
		// cubemap. DynamicGI.UpdateEnvironment regenerates the diffuse ambient probe at runtime, but
		// the skybox-derived specular reflection wasn't reaching metals (they stayed cool/gray);
		// pointing customReflectionTexture at the skybox cubemap guarantees metals reflect the warm
		// HDRI. Runtime-only (no baking) so it works with tables loaded at runtime.
		var sky = RenderSettings.skybox;
		var cube = sky != null && sky.HasProperty("_Tex") ? sky.GetTexture("_Tex") as Cubemap : null;
		if (cube != null) {
			RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
			RenderSettings.customReflectionTexture = cube;
		} else {
			RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
		}

		DynamicGI.UpdateEnvironment();
	}
}
