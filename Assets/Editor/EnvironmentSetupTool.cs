using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VisualPinball.Unity;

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

		// Derived from the HDRP player's own numbers, so both render the same:
		// - SkyExposure: the HDRP sky volume brightens the HDRI by 2^HdrpSkyExposureEv, and HDRP's camera
		//   exposure (see UrpPhysicalUnits.ExposureScale) maps that to the screen. URP's skybox exposure
		//   is the product of the two.
		// - AmbientIntensity: URP computes the ambient probe from that same exposed skybox, as HDRP does
		//   from its sky, so 1 is physically the same fill.
		// The reflections use the raw cubemap (see UrpEnvironmentSetup), which applies the sky exposure
		// to them at runtime.
		// A negative SkyExposure normalizes by the HDRI's measured average luminance instead (see
		// TargetRoomLuminance), for HDRIs the HDRP player has no exposure for.
		private const float HdrpSkyExposureEv = 6.04f;
		// (with UrpPhysicalUnits.CalibrationEv, this lands where a sweep of the sky alone matched HDRP: 0.74)
		private static readonly float SkyExposure = Mathf.Pow(2f, HdrpSkyExposureEv) * VisualPinball.Unity.Urp.UrpPhysicalUnits.ExposureScale;
		private const float SkyRotation = 92f;
		private const float AmbientIntensity = 1f;
		private const float ReflectionIntensity = 1f;

		// URP stand-in for HDRP's auto-exposure (pre-tonemap EV lift via ColorAdjustments).
		// Zero after calibration — lamp/emissive levels are matched at the source via
		// UrpPhysicalUnits (ReferenceEv100 / EmissiveExtraEv); this stays as the global trim.
		private const float PostExposureEv = 0f;

		// The HDRP player's bloom settings.
		private const float HdrpBloomThreshold = 1.15f;
		private const float HdrpBloomIntensity = 0.907f;
		private const float HdrpBloomScatter = 0.431f;

		// HDRP's auto-exposure lands any HDRI at a similar perceived room brightness; URP has no
		// exposure, so the equivalent is normalizing the skybox exposure by the cubemap's average
		// luminance: exposure = TargetRoomLuminance / avgLuminance. Calibrated so the warehouse
		// HDRI reproduces its A/B-matched exposure. A negative skyExposure (constant or json)
		// selects this auto mode.
		// Calibrated from the warehouse A/B match: avgLum(Abandoned_12k)=0.2509 × exposure 0.6.
		private const float TargetRoomLuminance = 0.15f;

		private static float ResolveSkyExposure(float requested, Cubemap cubemap, float targetLuminance)
		{
			if (requested >= 0f) {
				return requested;
			}
			var avg = MeasureAverageLuminance(cubemap);
			if (avg <= 0f || targetLuminance <= 0f) {
				Debug.LogWarning($"EnvironmentSetupTool: cannot auto-expose '{cubemap.name}' (avgLum={avg}); using 1.");
				return 1f;
			}
			var exposure = targetLuminance / avg;
			Debug.Log($"EnvironmentSetupTool: auto sky exposure for '{cubemap.name}': avgLum={avg:F4} -> exposure={exposure:F3}");
			return exposure;
		}

		// Mean linear luminance of the cubemap, sampled from a small mip of each face. Temporarily
		// reimports the asset readable+uncompressed and restores the importer afterwards; the
		// result is cached per asset GUID in EditorPrefs (delete the key to re-measure).
		private static float MeasureAverageLuminance(Cubemap cubemap)
		{
			var path = AssetDatabase.GetAssetPath(cubemap);
			if (string.IsNullOrEmpty(path)) {
				return -1f;
			}
			var cacheKey = "VpeEnvAvgLum:" + AssetDatabase.AssetPathToGUID(path);
			if (EditorPrefs.HasKey(cacheKey)) {
				return EditorPrefs.GetFloat(cacheKey);
			}
			if (AssetImporter.GetAtPath(path) is not TextureImporter importer) {
				return -1f;
			}
			var wasReadable = importer.isReadable;
			var wasCompression = importer.textureCompression;
			try {
				importer.isReadable = true;
				importer.textureCompression = TextureImporterCompression.Uncompressed;
				importer.SaveAndReimport();
				var readable = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
				if (!readable) {
					return -1f;
				}
				var mip = Mathf.Clamp(readable.mipmapCount - 4, 0, readable.mipmapCount - 1);
				double sum = 0;
				long count = 0;
				foreach (CubemapFace face in new[] {
					CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY,
					CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ }) {
					foreach (var c in readable.GetPixels(face, mip)) {
						sum += 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
						count++;
					}
				}
				var average = count > 0 ? (float)(sum / count) : -1f;
				if (average > 0f) {
					EditorPrefs.SetFloat(cacheKey, average);
				}
				return average;
			} catch (System.Exception e) {
				Debug.LogWarning($"EnvironmentSetupTool: luminance measurement failed for '{path}': {e.Message}");
				return -1f;
			} finally {
				importer.isReadable = wasReadable;
				importer.textureCompression = wasCompression;
				importer.SaveAndReimport();
			}
		}

		[MenuItem("VPE/Setup/Measure HDRI Luminances")]
		public static void MeasureHdriLuminance()
		{
			foreach (var name in new[] { "Abandoned_12k", "wooden_studio_17_1k" }) {
				var cubemap = FindCubemap(name);
				if (!cubemap) {
					Debug.LogWarning($"MeasureHdriLuminance: '{name}' not found.");
					continue;
				}
				var avg = MeasureAverageLuminance(cubemap);
				Debug.Log($"MeasureHdriLuminance: {name} avgLum={avg:F5}");
			}
		}
		private const string ProfilePath = "Assets/Settings/PlayerSceneProfile.asset";

		// ---------------------------------------------------------------------------------------
		// Environment lights, ported 1:1 from the HDRP player scene
		// (EditorScene/EditorLighting/* and Tripod_Work_Light_ON). Positions/rotations/cone
		// angles/ranges are the HDRP world values; intensities are the HDRP physical values
		// (candela for spots, lux for the directional) converted through
		// UrpPhysicalUnits.LightScale; HDRP color temperatures are baked into the color.
		//
		// Only the directional light casts shadows. HDRP renders the tripods' with 128 px maps over a 135°
		// cone (some 11 cm a texel at the table), which leave nothing of the table in them, and Spot
		// Light_002's near plane (1.15 m) lies beyond the table. Shadows of theirs in URP would be ones the
		// HDRP player doesn't show: the low tripods put the plunger lane in the cabinet wall's shadow.

		private const string EnvironmentLightsRootName = "EnvironmentLights (VPE)";

		private static void CreateEnvironmentLights()
		{
			var existing = GameObject.Find(EnvironmentLightsRootName);
			if (existing) {
				Object.DestroyImmediate(existing);
			}
			var root = new GameObject(EnvironmentLightsRootName);

			// name, type, position, euler, HDRP physical intensity (cd / lux), filter color, kelvin (0 = none), range, outer spot, inner spot
			AddEnvLight(root, "Directional Light", LightType.Directional,
				new Vector3(-0.172f, -2.074f, 0.322f), new Vector3(34.667f, 328.884f, 140.473f),
				300f, Color.white, 4900f, 0f, 0f, 0f);
			AddEnvLight(root, "Spot Light_001", LightType.Spot,
				new Vector3(-0.583f, 0.773f, 0.611f), new Vector3(34.908f, 97.764f, 179.361f),
				475.14f, new Color(0.8544f, 0.4187f, 0.9151f), 6570f, 3.51f, 98.05f, 21.8f,
				enabled: false); // off in the HDRP player
			AddEnvLight(root, "Spot Light_002", LightType.Spot,
				new Vector3(0.5532f, 0.3169f, -0.542f), new Vector3(62.031f, 277.904f, 282.503f),
				28.094f, Color.white, 17798f, 3.12f, 79f, 21.8f, shadows: false);
			// Note: the tripod's Light objects carry their own rotation — (0, 339.1, 90), firing
			// horizontally across the table from the front-right — not the bulb meshes' (270, 69, 0).
			var tripod = new GameObject("Tripod_Work_Light_ON");
			tripod.transform.SetParent(root.transform, false);
			// ×1.5 on the authored 1031 cd: at equal candela URP's spot cone/range attenuation
			// reads ~0.6× of HDRP's reflector model on the playfield (solo A/B 2026-07-02).
			AddEnvLight(tripod, "Tripod Work Light 1", LightType.Spot,
				new Vector3(1.722f, 0.711f, -2.654f), new Vector3(0f, 339.125f, 90f),
				1547f, Color.white, 0f, 10f, 135f, 1f, shadows: false);
			AddEnvLight(tripod, "Tripod Work Light 2", LightType.Spot,
				new Vector3(1.273f, 0.711f, -2.825f), new Vector3(0f, 339.125f, 90f),
				1547f, Color.white, 0f, 10f, 135f, 1f, shadows: false);
		}

		private static void AddEnvLight(GameObject root, string name, LightType type, Vector3 position,
			Vector3 euler, float physicalIntensity, Color filter, float kelvin, float range,
			float spotAngle, float innerSpotAngle, bool enabled = true, bool shadows = true)
		{
			var go = new GameObject(name);
			go.transform.SetParent(root.transform, false);
			go.transform.SetPositionAndRotation(position, Quaternion.Euler(euler));
			var light = go.AddComponent<Light>();
			var urpLight = go.AddComponent<UniversalAdditionalLightData>();
			urpLight.softShadowQuality = SoftShadowQuality.UsePipelineSettings;
			light.type = type;
			var color = filter.linear;
			if (kelvin > 0f) {
				color *= Mathf.CorrelatedColorTemperatureToRGB(kelvin);
			}
			light.color = color.gamma;
			light.intensity = physicalIntensity * VisualPinball.Unity.Urp.UrpPhysicalUnits.LightScale;
			if (type != LightType.Directional) {
				light.range = range;
				light.spotAngle = spotAngle;
				light.innerSpotAngle = innerSpotAngle;
			}
			light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
			light.enabled = enabled;
		}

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
			var skyExposure = ResolveSkyExposure(SkyExposure, hdri, TargetRoomLuminance);
			material.SetFloat("_Exposure", skyExposure);
			material.SetFloat("_Rotation", SkyRotation);
			EditorUtility.SetDirty(material);

			RenderSettings.skybox = material;
			RenderSettings.ambientMode = AmbientMode.Skybox;
			RenderSettings.ambientIntensity = AmbientIntensity;
			RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
			RenderSettings.reflectionIntensity = ReflectionIntensity;

			ApplyPostProcessing();
			CreateEnvironmentLights();

			DynamicGI.UpdateEnvironment();
			EditorSceneManager.MarkSceneDirty(scene);
			EditorSceneManager.SaveScene(scene);
			AssetDatabase.SaveAssets();
			Debug.Log($"EnvironmentSetupTool: warehouse environment applied (skyExposure={skyExposure:F3}{(SkyExposure < 0 ? " [auto]" : "")}, ambient={AmbientIntensity}, postExposure={PostExposureEv} EV).");
		}

		// ---------------------------------------------------------------------------------------
		// Runtime A/B test environment. Reads <project root>/env-test.json and applies it to the
		// LIVE session (nothing is persisted): skybox+ambient from any cubemap in the project or
		// packages, post exposure on the runtime volume, and optionally disables every light that
		// is not part of the loaded table — so both players can be compared with identical,
		// table-only lighting. Edit the json and re-run the menu; no recompile needed.

		[System.Serializable]
		private class TestEnvConfig
		{
			public string hdri = "wooden_studio_17_1k";
			public float skyExposure = 1f;
			public float rotation = 0f;
			public float ambientIntensity = 1f;
			public float postExposureEv = 0f;
			public bool disableNonTableLights = true;
			// Also disable the table's own lamps (GI/inserts) — during attract they dominate the
			// frame and drown out individual environment lights in solo comparisons.
			public bool disableTableLights = false;
			// When set (and disableNonTableLights is on), re-enables only the named environment
			// light after the sweep — for one-by-one light isolation against the HDRP player.
			public string soloEnvLight = "";
			// Optional identical camera pose for A/B captures (the player's own camera flow
			// repositions the camera, so scene-saved poses don't survive a launch).
			public float[] cameraPosition;
			public float[] cameraEuler;
		}

		private static int EnableSoloEnvLight(string name)
		{
			var enabled = 0;
			foreach (var light in Object.FindObjectsByType<Light>(FindObjectsInactive.Include)) {
				// Match by GameObject name or ancestor name (so a group like Tripod_Work_Light_ON
				// solos both of its bulbs) — same semantics as the HDRP-side tool.
				var t = light.transform;
				var matches = false;
				while (t) {
					if (t.name == name) { matches = true; break; }
					t = t.parent;
				}
				if (matches) {
					light.gameObject.SetActive(true);
					light.enabled = true;
					enabled++;
				}
			}
			return enabled;
		}

		private static void ApplyCameraPose(TestEnvConfig config)
		{
			if (config.cameraPosition == null || config.cameraPosition.Length != 3
				|| config.cameraEuler == null || config.cameraEuler.Length != 3) {
				return;
			}
			var cam = Camera.main;
			if (!cam) {
				return;
			}
			// Orbit/animation scripts on the camera would fight the pose; disable them.
			foreach (var behaviour in cam.GetComponents<MonoBehaviour>()) {
				var typeName = behaviour.GetType().Name;
				if (typeName.Contains("Orbit") || typeName.Contains("Translate")) {
					behaviour.enabled = false;
				}
			}
			cam.transform.SetPositionAndRotation(
				new Vector3(config.cameraPosition[0], config.cameraPosition[1], config.cameraPosition[2]),
				Quaternion.Euler(config.cameraEuler[0], config.cameraEuler[1], config.cameraEuler[2]));
		}

		[MenuItem("VPE/Setup/Apply Test Environment (runtime)")]
		public static void ApplyTestEnvironment()
		{
			if (!Application.isPlaying) {
				// In edit mode volume.profile returns the shared ASSET and RenderSettings edits
				// would dirty the scene. Play mode only.
				Debug.LogError("TestEnv: only usable in play mode.");
				return;
			}
			var configPath = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "env-test.json");
			if (!File.Exists(configPath)) {
				Debug.LogError($"TestEnv: no config at {configPath}.");
				return;
			}
			var config = JsonUtility.FromJson<TestEnvConfig>(File.ReadAllText(configPath));

			if (string.Equals(config.hdri, "none", System.StringComparison.OrdinalIgnoreCase)) {
				RenderSettings.skybox = null;
				RenderSettings.ambientMode = AmbientMode.Flat;
				RenderSettings.ambientLight = Color.black;
			} else {
				var cubemap = FindCubemap(config.hdri);
				if (!cubemap) {
					Debug.LogError($"TestEnv: no cubemap named '{config.hdri}' found.");
					return;
				}
				var skybox = new Material(Shader.Find("Skybox/Cubemap")) { name = $"TestSkybox ({cubemap.name})" };
				skybox.SetTexture("_Tex", cubemap);
				skybox.SetFloat("_Exposure", ResolveSkyExposure(config.skyExposure, cubemap, TargetRoomLuminance));
				skybox.SetFloat("_Rotation", config.rotation);
				RenderSettings.skybox = skybox;
				RenderSettings.ambientMode = AmbientMode.Skybox;
				RenderSettings.ambientIntensity = config.ambientIntensity;
				RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
			}
			DynamicGI.UpdateEnvironment();

			foreach (var volume in Object.FindObjectsByType<Volume>()) {
				if (!volume.isGlobal || !volume.profile) {
					continue;
				}
				// volume.profile returns the runtime-instantiated copy in play mode.
				if (!volume.profile.TryGet<ColorAdjustments>(out var colorAdjustments)) {
					colorAdjustments = volume.profile.Add<ColorAdjustments>();
				}
				colorAdjustments.active = true;
				colorAdjustments.postExposure.overrideState = true;
				colorAdjustments.postExposure.value = config.postExposureEv;
			}

			var disabled = 0;
			var soloed = 0;
			var tableDisabled = 0;
			if (config.disableNonTableLights) {
				disabled = DisableNonTableLights();
				if (!string.IsNullOrEmpty(config.soloEnvLight)) {
					soloed = EnableSoloEnvLight(config.soloEnvLight);
				}
			}
			if (config.disableTableLights) {
				foreach (var light in Object.FindObjectsByType<Light>()) {
					if (light.enabled && light.GetComponentInParent<TableComponent>()) {
						light.enabled = false;
						tableDisabled++;
					}
				}
			}

			ApplyCameraPose(config);

			Debug.Log($"TestEnv(URP): hdri={config.hdri} skyExposure={config.skyExposure} ambient={config.ambientIntensity} " +
				$"postExposure={config.postExposureEv}EV rotation={config.rotation} nonTableLightsDisabled={disabled} " +
				$"tableLightsDisabled={tableDisabled} solo='{config.soloEnvLight}'({soloed})");
		}

		private static Cubemap FindCubemap(string assetName)
		{
			return AssetDatabase.FindAssets($"{assetName} t:Cubemap")
				.Select(AssetDatabase.GUIDToAssetPath)
				.Select(AssetDatabase.LoadAssetAtPath<Cubemap>)
				.FirstOrDefault(c => c);
		}

		private static int DisableNonTableLights()
		{
			var disabled = 0;
			foreach (var light in Object.FindObjectsByType<Light>()) {
				if (light.enabled && !light.GetComponentInParent<TableComponent>()) {
					light.enabled = false;
					disabled++;
				}
			}
			return disabled;
		}

		private static void ApplyPostProcessing()
		{
			var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
			if (!profile) {
				Debug.LogWarning($"EnvironmentSetupTool: no volume profile at {ProfilePath}; post processing not applied.");
				return;
			}
			if (!profile.TryGet<ColorAdjustments>(out var colorAdjustments)) {
				colorAdjustments = profile.Add<ColorAdjustments>();
				AssetDatabase.AddObjectToAsset(colorAdjustments, profile);
			}
			colorAdjustments.active = true;
			colorAdjustments.postExposure.overrideState = true;
			colorAdjustments.postExposure.value = PostExposureEv;
			// the HDRP player grades without contrast
			colorAdjustments.contrast.Override(0f);
			EditorUtility.SetDirty(colorAdjustments);

			// The HDRP player's bloom (VPEPostProcess): threshold and scatter map the same in both pipelines.
			// HDRP's intensity is exponential (2^i - 1), URP's linear. HDRP's bloom also conserves energy
			// (what spreads out is taken away from the bright source), URP's only adds, which leaves highlights
			// a bit hotter in URP.
			if (!profile.TryGet<Bloom>(out var bloom)) {
				bloom = profile.Add<Bloom>();
				AssetDatabase.AddObjectToAsset(bloom, profile);
			}
			bloom.active = true;
			bloom.threshold.Override(HdrpBloomThreshold);
			bloom.intensity.Override(Mathf.Pow(2f, HdrpBloomIntensity) - 1f);
			bloom.scatter.Override(HdrpBloomScatter);
			EditorUtility.SetDirty(bloom);

			// the HDRP player has no vignette
			if (profile.TryGet<Vignette>(out var vignette)) {
				vignette.active = false;
				EditorUtility.SetDirty(vignette);
			}
			EditorUtility.SetDirty(profile);
		}
	}
}
