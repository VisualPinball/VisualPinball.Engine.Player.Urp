using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace VisualPinball.Engine.Player.Urp.Editor
{
	/// <summary>
	/// One-shot scene setup: gives the URP player the same warehouse environment the HDRP player
	/// gets from its HDRI sky volume (VPESky.asset: Abandoned_12k at EV 6.04, rotation 92°).
	/// URP has no exposure system, so the sky brightness is baked into the skybox material's
	/// exposure and the ambient/reflection settings. Idempotent — run it again after tweaking
	/// the constants below.
	/// </summary>
	public static class EnvironmentSetupTool
	{
		private const string HdriPath = "Assets/Environment/Abandoned_12k.hdr";
		private const string SkyboxMaterialPath = "Assets/Environment/WarehouseSkybox.mat";
		private const string ScenePath = "Assets/Scenes/PlayerScene.unity";

		// Base line from UrpPhysicalUnits: HDRP boosts the HDRI by 2^6.04 (VPESky.asset) and URP
		// conversions divide physical values by 1.2·2^ReferenceEv100 (EV 3.5 → 13.57), giving
		// 2^6.04 / 13.57 ≈ 4.85. In practice HDRP's histogram metering exposes for the bright
		// table and pushes the room darker, so the matched value sits about one stop below the
		// physical baseline. Raise/lower to brighten the room and the ambient fill together.
		private const float SkyExposure = 1.5f;
		private const float SkyRotation = 92f;
		private const float AmbientIntensity = 1f;
		private const float ReflectionIntensity = 1f;

		[MenuItem("VPE/Setup/Apply Warehouse Environment")]
		public static void Apply()
		{
			var scene = EditorSceneManager.GetActiveScene();
			if (scene.path != ScenePath) {
				scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
			}

			var hdri = AssetDatabase.LoadAssetAtPath<Cubemap>(HdriPath);
			if (!hdri) {
				Debug.LogError($"EnvironmentSetupTool: no cubemap at {HdriPath} (check import settings: shape=Cube).");
				return;
			}

			var material = AssetDatabase.LoadAssetAtPath<Material>(SkyboxMaterialPath);
			if (!material) {
				material = new Material(Shader.Find("Skybox/Cubemap"));
				AssetDatabase.CreateAsset(material, SkyboxMaterialPath);
			}
			material.SetTexture("_Tex", hdri);
			material.SetFloat("_Exposure", SkyExposure);
			material.SetFloat("_Rotation", SkyRotation);
			EditorUtility.SetDirty(material);

			RenderSettings.skybox = material;
			RenderSettings.ambientMode = AmbientMode.Skybox;
			RenderSettings.ambientIntensity = AmbientIntensity;
			RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
			RenderSettings.reflectionIntensity = ReflectionIntensity;

			DynamicGI.UpdateEnvironment();
			EditorSceneManager.MarkSceneDirty(scene);
			EditorSceneManager.SaveScene(scene);
			AssetDatabase.SaveAssets();
			Debug.Log($"EnvironmentSetupTool: warehouse environment applied (skyExposure={SkyExposure}, ambient={AmbientIntensity}).");
		}
	}
}
