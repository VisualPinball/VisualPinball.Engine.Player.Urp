using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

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
		// Sky and ambient are deliberately decoupled: HDRP's histogram metering exposes for the
		// bright table and leaves the room moody, so the visible skybox sits darker than the
		// ambient fill it feeds. SkyExposure × AmbientIntensity ≈ 1.5 keeps the playfield fill
		// constant while SkyExposure alone sets how bright the room reads.
		private const float SkyExposure = 0.5f;
		private const float SkyRotation = 92f;
		private const float AmbientIntensity = 2.1f;
		private const float ReflectionIntensity = 1f;

		// URP stand-in for HDRP's auto-exposure: a fixed pre-tonemap exposure lift (EV) via
		// ColorAdjustments on the player volume profile. Without it the whole frame sits low on
		// the ACES curve and the real player camera renders far darker than the sources suggest.
		private const float PostExposureEv = 0.5f;
		private const string ProfilePath = "Assets/Settings/PlayerSceneProfile.asset";

		// Logs the live environment state — usable in play mode to verify what the runtime
		// actually sees (RenderSettings, ambient probe, camera post state).
		[MenuItem("VPE/Setup/Dump Environment State")]
		public static void DumpState()
		{
			var sky = RenderSettings.skybox;
			var probe = RenderSettings.ambientProbe;
			// Sample the probe's DC-ish response for a quick magnitude read.
			var dirs = new[] { Vector3.up, Vector3.forward, Vector3.right };
			var results = new Color[dirs.Length];
			probe.Evaluate(dirs, results);
			var cam = Camera.main;
			var camData = cam ? cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() : null;
			Debug.Log(
				$"EnvState: skybox={(sky ? sky.name : "<null>")} exposure={(sky && sky.HasProperty("_Exposure") ? sky.GetFloat("_Exposure").ToString("F2") : "n/a")} " +
				$"ambientMode={RenderSettings.ambientMode} ambientIntensity={RenderSettings.ambientIntensity:F2} " +
				$"probeUp={results[0]} probeFwd={results[1]} " +
				$"reflMode={RenderSettings.defaultReflectionMode} reflIntensity={RenderSettings.reflectionIntensity:F2} customRefl={(RenderSettings.customReflectionTexture ? RenderSettings.customReflectionTexture.name : "<null>")} | " +
				$"cam={(cam ? cam.name : "<none>")} clearFlags={(cam ? cam.clearFlags.ToString() : "-")} " +
				$"post={(camData ? camData.renderPostProcessing.ToString() : "-")} volumeMask={(camData ? camData.volumeLayerMask.value.ToString() : "-")}");
		}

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

			ApplyPostExposure();

			DynamicGI.UpdateEnvironment();
			EditorSceneManager.MarkSceneDirty(scene);
			EditorSceneManager.SaveScene(scene);
			AssetDatabase.SaveAssets();
			Debug.Log($"EnvironmentSetupTool: warehouse environment applied (skyExposure={SkyExposure}, ambient={AmbientIntensity}, postExposure={PostExposureEv} EV).");
		}

		private static void ApplyPostExposure()
		{
			var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
			if (!profile) {
				Debug.LogWarning($"EnvironmentSetupTool: no volume profile at {ProfilePath}; post exposure not applied.");
				return;
			}
			if (!profile.TryGet<ColorAdjustments>(out var colorAdjustments)) {
				colorAdjustments = profile.Add<ColorAdjustments>();
				AssetDatabase.AddObjectToAsset(colorAdjustments, profile);
			}
			colorAdjustments.active = true;
			colorAdjustments.postExposure.overrideState = true;
			colorAdjustments.postExposure.value = PostExposureEv;
			EditorUtility.SetDirty(colorAdjustments);
			EditorUtility.SetDirty(profile);
		}
	}
}
