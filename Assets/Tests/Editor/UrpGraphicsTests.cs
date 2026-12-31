using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UrpPipeline = UnityEngine.Rendering.Universal.UniversalRenderPipeline;
using VisualPinball.Engine.Player;
using VisualPinball.Unity;
using VisualPinball.Unity.Urp;
using Object = UnityEngine.Object;

public class UrpGraphicsTests
{
	[TestCase(false, false, false)]
	[TestCase(true, false, false)]
	[TestCase(false, true, false)]
	[TestCase(false, false, true)]
	[TestCase(true, true, true)]
	public void RendererEffectsFollowIndependentToggles(bool reflections, bool occlusion, bool globalIllumination)
	{
		var source = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
		var pipeline = Object.Instantiate(source);
		var renderer = Object.Instantiate(source.rendererDataList[0]);
		var ssr = ScriptableObject.CreateInstance<ScreenSpaceReflectionRendererFeature>();
		ssr.name = "User renamed SSR";
		var ao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
		ao.name = "User renamed AO";
		var features = new List<ScriptableRendererFeature> { ssr, ao };
#if SURFACE_CACHE_SUPPORTED || UNITY_EDITOR
		var gi = ScriptableObject.CreateInstance<SurfaceCacheGIRendererFeature>();
		gi.name = "User renamed GI";
		features.Add(gi);
#endif
		renderer.rendererFeatures.Clear();
		foreach (var feature in features) renderer.rendererFeatures.Add(feature);
		renderer.rendererFeatures.Add(null);
		var serialized = new SerializedObject(pipeline);
		serialized.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue = renderer;
		serialized.ApplyModifiedPropertiesWithoutUndo();
		var previous = QualitySettings.renderPipeline;
		var hasRt = (bool)typeof(UrpGraphicsApplier).GetMethod("HasSurfaceCacheRayTracingSupport", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
		try {
			QualitySettings.renderPipeline = pipeline;
			var apply = typeof(UrpGraphicsApplier).GetMethod("ApplyRendererFeatures", BindingFlags.Static | BindingFlags.NonPublic);
			apply.Invoke(null, new object[] { new VpeGraphicsSettings {
				ScreenSpaceReflections = reflections,
				AmbientOcclusion = occlusion,
				ScreenSpaceGlobalIllumination = globalIllumination,
			} });
			Assert.That(ssr.isActive, Is.EqualTo(reflections), nameof(ScreenSpaceReflectionRendererFeature));
			Assert.That(ao.isActive, Is.EqualTo(occlusion), nameof(ScreenSpaceAmbientOcclusion));
#if SURFACE_CACHE_SUPPORTED || UNITY_EDITOR
			Assert.That(gi.isActive, Is.EqualTo(globalIllumination && hasRt), nameof(SurfaceCacheGIRendererFeature));
#endif
			// Re-enable all after any disabled state, without reloading the pipeline.
			apply.Invoke(null, new object[] { new VpeGraphicsSettings {
				ScreenSpaceReflections = true,
				AmbientOcclusion = true,
				ScreenSpaceGlobalIllumination = true,
			} });
			Assert.That(ssr.isActive, Is.True);
			Assert.That(ao.isActive, Is.True);
#if SURFACE_CACHE_SUPPORTED || UNITY_EDITOR
			Assert.That(gi.isActive, Is.EqualTo(hasRt));
#endif
		} finally {
			QualitySettings.renderPipeline = previous;
			Object.DestroyImmediate(pipeline);
			Object.DestroyImmediate(renderer);
			foreach (var feature in features) Object.DestroyImmediate(feature);
		}
	}

	[Test]
	public void LowPresetSelectsReducedPipelineAndDisablesExpensiveEffects()
	{
		var config = new PlayerUserConfig();
		config.ApplyGraphicsPreset(PlayerUserConfig.PresetLow);
		Assert.That(config.qualityLevel, Is.GreaterThanOrEqualTo(0));
		Assert.That(QualitySettings.names[config.qualityLevel], Is.EqualTo("URP Low"));
		Assert.That(config.ssr || config.ssao || config.ssgi || config.bloom, Is.False);
		Assert.That(config.antiAliasing, Is.EqualTo((int)VpeAntiAliasing.Fxaa));
		Assert.That(config.textureSize, Is.EqualTo(PlayerUserConfig.TextureSizeAuto));
		var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Low_RPAsset.asset");
		Assert.That(QualitySettings.GetRenderPipelineAssetAt(config.qualityLevel), Is.EqualTo(pipeline));
		Assert.That(pipeline.renderScale, Is.EqualTo(0.7f).Within(0.001));
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(pipeline.mainLightShadowmapResolution, Is.EqualTo(1024));
		Assert.That(pipeline.supportsAdditionalLightShadows, Is.False);
		Assert.That(pipeline.supportsSoftShadows, Is.False);
		Assert.That(pipeline.supportsCameraOpaqueTexture, Is.False);
		var lowRenderer = pipeline.rendererDataList[0];
		Assert.That(lowRenderer, Is.Not.Null);
		foreach (var feature in lowRenderer.rendererFeatures) {
			if (feature != null) Assert.That(feature.isActive, Is.False);
		}
		var pc = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
		Assert.That(lowRenderer, Is.Not.SameAs(pc.rendererDataList[0]));
	}

	[Test]
	public void MediumReducesRenderScaleAndKeepsShadowsAndOcclusion()
	{
		var config = PlayerUserConfig.CreateDefault();
		Assert.That(config.graphicsPreset, Is.EqualTo(PlayerUserConfig.PresetMedium));
		Assert.That(config.qualityLevelName, Is.EqualTo("Balanced"));
		var pipeline = (UniversalRenderPipelineAsset)QualitySettings.GetRenderPipelineAssetAt(config.qualityLevel);
		var pc = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
		Assert.That(pipeline.renderScale, Is.EqualTo(0.8f).Within(0.001));
		Assert.That(pipeline.rendererDataList[0], Is.SameAs(pc.rendererDataList[0]));
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(pc.shadowCascadeCount));
		Assert.That(pipeline.mainLightShadowmapResolution, Is.EqualTo(pc.mainLightShadowmapResolution));
		Assert.That(pipeline.supportsAdditionalLightShadows, Is.True);
		Assert.That(pipeline.supportsCameraOpaqueTexture, Is.True);
		Assert.That(pipeline.opaqueDownsampling, Is.EqualTo(Downsampling._2xBilinear));
		Assert.That(config.shadows, Is.EqualTo((int)VpeShadows.High));
		Assert.That(config.ssao, Is.True);
		Assert.That(config.ssr, Is.False);
	}

	[TestCase(PlayerUserConfig.PresetHigh)]
	[TestCase(PlayerUserConfig.PresetUltra)]
	public void HigherPresetsSelectTheFullResolutionPipeline(string preset)
	{
		var config = new PlayerUserConfig();
		config.ApplyGraphicsPreset(PlayerUserConfig.PresetLow);
		config.ApplyGraphicsPreset(preset);
		Assert.That(config.qualityLevel, Is.GreaterThanOrEqualTo(0));
		Assert.That(QualitySettings.names[config.qualityLevel], Is.EqualTo("PC"));
		var pipeline = (UniversalRenderPipelineAsset)QualitySettings.GetRenderPipelineAssetAt(config.qualityLevel);
		Assert.That(pipeline.renderScale, Is.EqualTo(1f));
		Assert.That(pipeline.supportsCameraOpaqueTexture, Is.True);
		Assert.That(pipeline.opaqueDownsampling, Is.EqualTo(Downsampling.None));
	}

	[Test]
	public void OpaqueTextureSettingsMatchTierBudgets()
	{
		var low = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Low_RPAsset.asset");
		var balanced = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Balanced_RPAsset.asset");
		var pc = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
		var mobile = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");

		Assert.That(low, Is.Not.Null);
		Assert.That(balanced, Is.Not.Null);
		Assert.That(pc, Is.Not.Null);
		Assert.That(mobile, Is.Not.Null);

		// Low and Mobile skip CopyColor so InsertCover.hlsl uses its scene-color fallback.
		Assert.That(low.supportsCameraOpaqueTexture, Is.False);
		Assert.That(mobile.supportsCameraOpaqueTexture, Is.False);
		// Balanced keeps refraction enabled at half-res (2x bilinear) to cut CopyColor bandwidth.
		Assert.That(balanced.supportsCameraOpaqueTexture, Is.True);
		Assert.That(balanced.opaqueDownsampling, Is.EqualTo(Downsampling._2xBilinear));
		// PC keeps full-res opaque copy for crisp High/Ultra insert refraction.
		Assert.That(pc.supportsCameraOpaqueTexture, Is.True);
		Assert.That(pc.opaqueDownsampling, Is.EqualTo(Downsampling.None));
	}

	[TestCase("URP Low", 0)]
	[TestCase("Balanced", 999)]
	[TestCase("PC", 999)]
	public void SavedQualityNameOverridesForeignIndex(string qualityName, int foreignIndex)
	{
		var config = new PlayerUserConfig { qualityLevelName = qualityName, qualityLevel = foreignIndex, graphicsPreset = PlayerUserConfig.PresetCustom };
		config.ResolveSavedQualityLevel();
		Assert.That(QualitySettings.names[config.qualityLevel], Is.EqualTo(qualityName));
		var snapshot = GraphicsSnapshot.Of(config);
		snapshot.qualityLevel = 999;
		snapshot.ApplyTo(config);
		Assert.That(QualitySettings.names[config.qualityLevel], Is.EqualTo(qualityName));
	}

	[Test]
	public void LegacyLowMigratesEffectsAndPipeline()
	{
		var config = new PlayerUserConfig { graphicsPreset = PlayerUserConfig.PresetLow, qualityLevel = -1, ssao = true, bloom = true };
		config.ResolveSavedQualityLevel();
		Assert.That(config.qualityLevelName, Is.EqualTo("URP Low"));
		Assert.That(config.ssao || config.bloom || config.ssr, Is.False);
	}

	[Test]
	public void LegacyCustomKeepsItsEffectsAndUsesPc()
	{
		var config = new PlayerUserConfig { graphicsPreset = PlayerUserConfig.PresetCustom, qualityLevel = 0, ssr = false, ssao = true };
		config.ResolveSavedQualityLevel();
		Assert.That(config.qualityLevelName, Is.EqualTo("PC"));
		Assert.That(config.ssao, Is.True);
		Assert.That(config.ssr, Is.False);
	}

	[Test]
	public void EditorExitRestoresOriginalFeatureState()
	{
		var feature = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
		var states = (Dictionary<ScriptableRendererFeature, bool>)typeof(UrpGraphicsApplier).GetField("OriginalFeatureStates", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
		try {
			states.Add(feature, true);
			feature.SetActive(false);
			typeof(UrpGraphicsApplier).GetMethod("OnEditorPlayModeChanged", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { PlayModeStateChange.ExitingPlayMode });
			Assert.That(feature.isActive, Is.True);
			Assert.That(states.ContainsKey(feature), Is.False);
		} finally {
			states.Remove(feature);
			Object.DestroyImmediate(feature);
		}
	}

	[TestCase(VpeUpscaler.Fsr1, "FidelityFX Super Resolution 1.0")]
	[TestCase(VpeUpscaler.Stp, "Spatial-Temporal Post-Processing")]
	public void UpscalersSetScaleAndOffRestoresPreset(VpeUpscaler mode, string expectedUpscalerName)
	{
		var supported = typeof(UrpGraphicsApplier).GetMethod("IsUpscalerSupported", BindingFlags.Static | BindingFlags.NonPublic);
		if (!(bool)supported.Invoke(null, new object[] { mode })) Assert.Ignore("Device does not support this upscaler");
		var source = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Low_RPAsset.asset");
		var pipeline = Object.Instantiate(source);
		pipeline.msaaSampleCount = 4;
		var previous = QualitySettings.renderPipeline;
		var previousAntiAliasing = QualitySettings.antiAliasing;
		var go = new GameObject("Upscaler camera");
		var camera = go.AddComponent<Camera>();
		var data = go.AddComponent<UniversalAdditionalCameraData>();
		var target = new RenderTexture(64, 64, 16);
		camera.targetTexture = target;
		camera.allowDynamicResolution = true;
		data.renderPostProcessing = false;
		var type = typeof(UrpGraphicsApplier);
		var apply = type.GetMethod("ApplyCameraAntialiasing", BindingFlags.Static | BindingFlags.NonPublic);
		var modeField = type.GetField("_upscaler", BindingFlags.Static | BindingFlags.NonPublic);
		var qualityField = type.GetField("_upscalerQuality", BindingFlags.Static | BindingFlags.NonPublic);
		var aaField = type.GetField("_antiAliasing", BindingFlags.Static | BindingFlags.NonPublic);
		var oldMode = modeField.GetValue(null);
		var oldQuality = qualityField.GetValue(null);
		var oldAa = aaField.GetValue(null);
		try {
			QualitySettings.renderPipeline = pipeline;
			camera.Render();
			var urp = RenderPipelineManager.currentPipeline as UrpPipeline;
			Assert.That(urp, Is.Not.Null);
			var originalUpscalerName = urp.activeUpscalerName;
			modeField.SetValue(null, mode);
			aaField.SetValue(null, 1);
			for (int quality = 0; quality < 4; quality++) {
				qualityField.SetValue(null, quality);
				apply.Invoke(null, new object[] { camera });
				var scales = new[] { 1f / 1.5f, 1f / 1.7f, 0.5f, 1f / 3f };
				Assert.That(pipeline.renderScale, Is.EqualTo(scales[quality]).Within(0.001));
				Assert.That(urp.activeUpscalerName, Is.EqualTo(expectedUpscalerName));
				Assert.That(data.renderPostProcessing, Is.True);
				Assert.That(camera.allowDynamicResolution, Is.False);
				Assert.That(data.antialiasing, Is.EqualTo(mode == VpeUpscaler.Stp ? AntialiasingMode.TemporalAntiAliasing : AntialiasingMode.FastApproximateAntialiasing));
				if (mode == VpeUpscaler.Stp) Assert.That(pipeline.msaaSampleCount, Is.EqualTo(1));
				var taaSettings = typeof(UniversalAdditionalCameraData).GetField("m_TaaSettings", BindingFlags.Instance | BindingFlags.NonPublic);
				var historyCount = taaSettings.FieldType.GetField("resetHistoryFrames", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				var pending = historyCount.GetValue(taaSettings.GetValue(data));
				apply.Invoke(null, new object[] { camera });
				Assert.That(historyCount.GetValue(taaSettings.GetValue(data)), Is.EqualTo(pending), "Reapplying unchanged settings must not enqueue another history reset");
			}
			modeField.SetValue(null, VpeUpscaler.Off);
			apply.Invoke(null, new object[] { camera });
			Assert.That(urp.activeUpscalerName, Is.EqualTo(originalUpscalerName));
			Assert.That(pipeline.renderScale, Is.EqualTo(0.7f).Within(0.001));
			Assert.That(pipeline.msaaSampleCount, Is.EqualTo(4));
			Assert.That(camera.allowDynamicResolution, Is.True);
			Assert.That(data.renderPostProcessing, Is.False);
			Assert.That(data.antialiasing, Is.EqualTo(AntialiasingMode.FastApproximateAntialiasing));
		} finally {
			type.GetMethod("RestoreUpscalerState", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
			modeField.SetValue(null, oldMode);
			qualityField.SetValue(null, oldQuality);
			aaField.SetValue(null, oldAa);
			camera.targetTexture = null;
			target.Release();
			Object.DestroyImmediate(target);
			QualitySettings.renderPipeline = previous;
			QualitySettings.antiAliasing = previousAntiAliasing;
			Object.DestroyImmediate(go);
			Object.DestroyImmediate(pipeline);
		}
	}

	[TestCase(VpeUpscaler.Fsr1)]
	[TestCase(VpeUpscaler.Stp)]
	public void NewUpscalerValuesSurviveConfigAndSnapshot(VpeUpscaler mode)
	{
		var config = new PlayerUserConfig { upscaler = (int)mode, upscalerQuality = 2 };
		config.Normalize();
		var copy = JsonUtility.FromJson<PlayerUserConfig>(JsonUtility.ToJson(config));
		Assert.That(copy.upscaler, Is.EqualTo((int)mode));
		var snapshot = GraphicsSnapshot.Of(copy);
		copy.upscaler = 0;
		snapshot.ApplyTo(copy);
		Assert.That(copy.upscaler, Is.EqualTo((int)mode));
		Assert.That(GraphicsSnapshot.UpscalerName(copy.upscaler), Is.EqualTo(mode == VpeUpscaler.Fsr1 ? "FSR 1" : "STP"));
	}

	[Test]
	public void BuildRetainsStpResourcesWithoutChangingProjectAssets()
	{
		var assets = UnityEditor.Rendering.CoreBuildData.instance.renderPipelineAssets;
		var count = assets.Count;
		var source = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
		var originalStpUsed = source.isStpUsed;
		var guard = new UrpUpscalerBuildResources();
		try {
			guard.OnPreprocessBuild(null);
			Assert.That(assets.Exists(a => a is UniversalRenderPipelineAsset p && p.isStpUsed), Is.True);
			Assert.That(source.isStpUsed, Is.EqualTo(originalStpUsed));
			guard.OnPostprocessBuild(null);
			Assert.That(assets.Count, Is.EqualTo(count));
			// The idle cleanup also handles failed/cancelled builds without postprocess callbacks.
			guard.OnPreprocessBuild(null);
			typeof(UrpUpscalerBuildResources).GetMethod("CleanupAfterBuild", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
			Assert.That(assets.Count, Is.EqualTo(count));
		} finally {
			guard.OnPostprocessBuild(null);
			UnityEditor.Rendering.CoreBuildData.instance.Dispose();
		}
	}

	[Test]
	public void ReflectionQualityMapsToNativeScreenSpaceReflectionVolume()
	{
		var profile = ScriptableObject.CreateInstance<VolumeProfile>();
		var apply = typeof(UrpGraphicsApplier).GetMethod("ApplyReflectionQuality", BindingFlags.Static | BindingFlags.NonPublic);
		var restore = typeof(UrpGraphicsApplier).GetMethod("RestoreVolumeOriginals", BindingFlags.Static | BindingFlags.NonPublic);
		try {
			apply.Invoke(null, new object[] { profile, true, VpeReflectionQuality.Low });
			Assert.That(profile.TryGet<ScreenSpaceReflectionVolumeSettings>(out var ssr), Is.True);
			Assert.That(ssr.mode.value, Is.EqualTo(ScreenSpaceReflectionVolumeSettings.ReflectionMode.OpaquesOnly));
			Assert.That(ssr.maxRaySteps.value, Is.EqualTo(16));
			Assert.That(ssr.resolution.value, Is.EqualTo(ScreenSpaceReflectionVolumeSettings.Resolution.Half));
			Assert.That(ssr.marchingMethod.value, Is.EqualTo(ScreenSpaceReflectionVolumeSettings.MarchingMethod.Linear));

			apply.Invoke(null, new object[] { profile, true, VpeReflectionQuality.Medium });
			Assert.That(ssr.mode.value, Is.EqualTo(ScreenSpaceReflectionVolumeSettings.ReflectionMode.OpaquesOnly));
			Assert.That(ssr.maxRaySteps.value, Is.EqualTo(32));
			Assert.That(ssr.resolution.value, Is.EqualTo(ScreenSpaceReflectionVolumeSettings.Resolution.Half));

			apply.Invoke(null, new object[] { profile, true, VpeReflectionQuality.High });
			Assert.That(ssr.mode.value, Is.EqualTo(ScreenSpaceReflectionVolumeSettings.ReflectionMode.OpaquesAndTransparents));
			Assert.That(ssr.maxRaySteps.value, Is.EqualTo(64));
			Assert.That(ssr.resolution.value, Is.EqualTo(ScreenSpaceReflectionVolumeSettings.Resolution.Full));
			Assert.That(ssr.roughnessFilter.value, Is.EqualTo(ScreenSpaceReflectionVolumeSettings.RoughReflectionsQuality.GaussianBlur));

			apply.Invoke(null, new object[] { profile, false, VpeReflectionQuality.High });
			Assert.That(ssr.mode.value, Is.EqualTo(ScreenSpaceReflectionVolumeSettings.ReflectionMode.Disabled));
		} finally {
			restore.Invoke(null, null);
			Object.DestroyImmediate(profile);
		}
	}

	[Test]
	public void SurfaceCacheGiVolumeTogglesAndRestoresOriginalState()
	{
		var profile = ScriptableObject.CreateInstance<VolumeProfile>();
		var gi = profile.Add<SurfaceCacheGIVolumeOverride>();
		gi.enabled.value = false;
		gi.enabled.overrideState = false;
		var apply = typeof(UrpGraphicsApplier).GetMethod("ApplySurfaceCacheGi", BindingFlags.Static | BindingFlags.NonPublic);
		var restore = typeof(UrpGraphicsApplier).GetMethod("RestoreVolumeOriginals", BindingFlags.Static | BindingFlags.NonPublic);
		try {
			apply.Invoke(null, new object[] { profile, true });
			Assert.That(gi.enabled.value, Is.True);
			Assert.That(gi.enabled.overrideState, Is.True);

			apply.Invoke(null, new object[] { profile, false });
			Assert.That(gi.enabled.value, Is.False);
			Assert.That(gi.enabled.overrideState, Is.True);

			restore.Invoke(null, null);
			Assert.That(gi.enabled.value, Is.False);
			Assert.That(gi.enabled.overrideState, Is.False);
		} finally {
			restore.Invoke(null, null);
			Object.DestroyImmediate(profile);
		}
	}

	[Test]
	public void DescribeFeatureReportsNativeSsrGtaoAndSurfaceCacheGi()
	{
		var describe = typeof(UrpGraphicsApplier).GetMethod("DescribeFeature", BindingFlags.Static | BindingFlags.NonPublic);
		var ssrFeature = ScriptableObject.CreateInstance<ScreenSpaceReflectionRendererFeature>();
		var aoFeature = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
#if SURFACE_CACHE_SUPPORTED || UNITY_EDITOR
		var giFeature = ScriptableObject.CreateInstance<SurfaceCacheGIRendererFeature>();
#endif
		var initializedHere = !VolumeManager.instance.isInitialized;
		if (initializedHere) {
			VolumeManager.instance.Initialize();
		}
		var stack = VolumeManager.instance.CreateStack();
		try {
			var ssr = stack.GetComponent<ScreenSpaceReflectionVolumeSettings>();
			ssr.mode.Override(ScreenSpaceReflectionVolumeSettings.ReflectionMode.OpaquesAndTransparents);
			ssr.maxRaySteps.Override(64);
			var ssrDesc = (string)describe.Invoke(null, new object[] { ssrFeature, stack });
			Assert.That(ssrDesc, Does.Contain("OpaquesAndTransparents"));
			Assert.That(ssrDesc, Does.Contain("64 steps"));

			var ao = stack.GetComponent<ScreenSpaceAmbientOcclusionVolumeOverride>();
			ao.mode = ScreenSpaceAmbientOcclusionMode.GTAO;
			ao.intensity = 0.4f;
			ao.radius = 0.3f;
			ao.falloffDistance = 100f;
			var aoDesc = (string)describe.Invoke(null, new object[] { aoFeature, stack });
			Assert.That(aoDesc, Does.Contain("GTAO"));

#if SURFACE_CACHE_SUPPORTED || UNITY_EDITOR
			var gi = stack.GetComponent<SurfaceCacheGIVolumeOverride>();
			gi.enabled.Override(true);
			var giDesc = (string)describe.Invoke(null, new object[] { giFeature, stack });
			Assert.That(giDesc, Is.Not.Empty);
#endif
		} finally {
			VolumeManager.instance.DestroyStack(stack);
			Object.DestroyImmediate(ssrFeature);
			Object.DestroyImmediate(aoFeature);
#if SURFACE_CACHE_SUPPORTED || UNITY_EDITOR
			Object.DestroyImmediate(giFeature);
#endif
			if (initializedHere) {
				VolumeManager.instance.Deinitialize();
			}
		}
	}

	[Test]
	public void EffectSupportReflectsRendererFeatures()
	{
		var source = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
		var pipeline = Object.Instantiate(source);
		var renderer = Object.Instantiate(source.rendererDataList[0]);
		var ssr = ScriptableObject.CreateInstance<ScreenSpaceReflectionRendererFeature>();
		var ao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
#if SURFACE_CACHE_SUPPORTED || UNITY_EDITOR
		var gi = ScriptableObject.CreateInstance<SurfaceCacheGIRendererFeature>();
#endif
		var isSupported = typeof(UrpGraphicsApplier).GetMethod("IsEffectSupported", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(RenderPipelineAsset), typeof(VpeEffect) }, null);
		var hasRt = (bool)typeof(UrpGraphicsApplier).GetMethod("HasSurfaceCacheRayTracingSupport", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
		try {
			renderer.rendererFeatures.Clear();
			var serialized = new SerializedObject(pipeline);
			serialized.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue = renderer;
			serialized.ApplyModifiedPropertiesWithoutUndo();

			Assert.That((bool)isSupported.Invoke(null, new object[] { pipeline, VpeEffect.ScreenSpaceReflections }), Is.False);
			Assert.That((bool)isSupported.Invoke(null, new object[] { pipeline, VpeEffect.AmbientOcclusion }), Is.False);
			Assert.That((bool)isSupported.Invoke(null, new object[] { pipeline, VpeEffect.ScreenSpaceGlobalIllumination }), Is.False);

			renderer.rendererFeatures.Add(ssr);
			renderer.rendererFeatures.Add(ao);
#if SURFACE_CACHE_SUPPORTED || UNITY_EDITOR
			renderer.rendererFeatures.Add(gi);
#endif
			Assert.That((bool)isSupported.Invoke(null, new object[] { pipeline, VpeEffect.ScreenSpaceReflections }), Is.True);
			Assert.That((bool)isSupported.Invoke(null, new object[] { pipeline, VpeEffect.AmbientOcclusion }), Is.True);
#if SURFACE_CACHE_SUPPORTED || UNITY_EDITOR
			Assert.That((bool)isSupported.Invoke(null, new object[] { pipeline, VpeEffect.ScreenSpaceGlobalIllumination }), Is.EqualTo(hasRt));
#endif
		} finally {
			Object.DestroyImmediate(pipeline);
			Object.DestroyImmediate(renderer);
			Object.DestroyImmediate(ssr);
			Object.DestroyImmediate(ao);
#if SURFACE_CACHE_SUPPORTED || UNITY_EDITOR
			Object.DestroyImmediate(gi);
#endif
		}
	}

	[Test]
	public void DeferredPipelinesDisableLightLayersForBeforeOpaqueSsr()
	{
		// Unity 6.7's RenderGraph NativePassCompiler allows kMaxMRTCount + 1 (9) attachments when
		// merging Deferred GBuffer + RenderingLayers + before-opaque SSR, which trips C++
		// BeginRenderPass's numAttachments <= kMaxSupportedRenderTargets (8) assert and crashes
		// GfxDeviceWorker in the Editor. VPE does not use Light Layers.
		string[] assetPaths = {
			"Assets/Settings/PC_RPAsset.asset",
			"Assets/Settings/Balanced_RPAsset.asset",
			"Assets/Settings/Low_RPAsset.asset",
			"Assets/Settings/Mobile_RPAsset.asset",
		};
		foreach (var path in assetPaths) {
			var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
			Assert.That(asset, Is.Not.Null, path);
			Assert.That(asset.useRenderingLayers, Is.False, $"{path} must keep Light Layers disabled");
		}
	}

	[Test]
	public void PipelineAssetsUseSingleCascadeAndTierSoftShadowQuality()
	{
		var pc = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
		var balanced = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Balanced_RPAsset.asset");
		var low = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Low_RPAsset.asset");
		Assert.That(pc, Is.Not.Null);
		Assert.That(balanced, Is.Not.Null);
		Assert.That(low, Is.Not.Null);

		Assert.That(pc.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(pc.shadowDistance, Is.EqualTo(8f).Within(0.001f));
		Assert.That(pc.supportsSoftShadows, Is.True);
		Assert.That(new SerializedObject(pc).FindProperty("m_SoftShadowQuality").intValue, Is.EqualTo((int)SoftShadowQuality.High));
		Assert.That(new SerializedObject(pc).FindProperty("m_PrefilteringModeMainLightShadows").intValue, Is.EqualTo(3));

		Assert.That(balanced.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(balanced.shadowDistance, Is.EqualTo(8f).Within(0.001f));
		Assert.That(balanced.supportsSoftShadows, Is.True);
		Assert.That(new SerializedObject(balanced).FindProperty("m_SoftShadowQuality").intValue, Is.EqualTo((int)SoftShadowQuality.Medium));
		Assert.That(new SerializedObject(balanced).FindProperty("m_PrefilteringModeMainLightShadows").intValue, Is.EqualTo(3));

		Assert.That(low.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(low.shadowDistance, Is.EqualTo(8f).Within(0.001f));
		Assert.That(low.supportsSoftShadows, Is.False);

		// Verify PlayerScene's active room directional light honors pipeline soft shadow quality (not URP's Low fallback).
		const string playerScenePath = "Assets/Scenes/PlayerScene.unity";
		var existingScene = SceneManager.GetSceneByPath(playerScenePath);
		var openedHere = !existingScene.isLoaded;
		var scene = openedHere ? EditorSceneManager.OpenScene(playerScenePath, OpenSceneMode.Additive) : existingScene;
		try {
			Light roomDirectional = null;
			foreach (var root in scene.GetRootGameObjects()) {
				if (root.name != "EnvironmentLights (VPE)") {
					continue;
				}
				foreach (var light in root.GetComponentsInChildren<Light>(true)) {
					if (light.type == LightType.Directional && light.gameObject.activeInHierarchy && light.enabled && light.shadows == LightShadows.Soft) {
						roomDirectional = light;
						break;
					}
				}
			}
			Assert.That(roomDirectional, Is.Not.Null, "Active room Directional Light must exist in PlayerScene");
			Assert.That(roomDirectional.TryGetComponent<UniversalAdditionalLightData>(out var lightData), Is.True,
				"Room Directional Light needs UniversalAdditionalLightData so URP uses the pipeline asset's SoftShadowQuality");
			Assert.That(lightData.softShadowQuality, Is.EqualTo(SoftShadowQuality.UsePipelineSettings));
		} finally {
			if (openedHere && scene.IsValid()) {
				EditorSceneManager.CloseScene(scene, true);
			}
		}
	}

	[TestCase("Assets/Settings/PC_RPAsset.asset", 2048)]
	[TestCase("Assets/Settings/Balanced_RPAsset.asset", 2048)]
	[TestCase("Assets/Settings/Low_RPAsset.asset", 1024)]
	public void ShadowTransitionsFitPlayfieldAcrossTiersAndRestoreState(string assetPath, int expectedHighResolution)
	{
		using var scope = new ShadowTestScope();
		var (pipeline, renderer) = scope.InstantiatePipeline(assetPath);
		// Start from a 4-cascade 50 m configuration to verify runtime fitting overrides legacy assets and restores cleanly.
		pipeline.shadowCascadeCount = 4;
		pipeline.shadowDistance = 50f;
		pipeline.mainLightShadowmapResolution = expectedHighResolution;

		var camera = scope.CreateMainCamera(new Vector3(0.25f, 1.2f, -2.0f));
		var light = scope.CreateDirectionalLight(LightShadows.Soft);
		var (_, playfield, backboxRenderer) = scope.CreateTableWithBackbox();

		QualitySettings.renderPipeline = pipeline;
		var applier = new UrpGraphicsApplier();
		var restoreShadows = typeof(UrpGraphicsApplier).GetMethod("RestoreShadowState", BindingFlags.Static | BindingFlags.NonPublic);
		var borderFactor = 1f - Mathf.Clamp01(pipeline.cascadeBorder);
		var expectedFarthest = ShadowTestScope.FarthestDistance(camera.transform.position, playfield, backboxRenderer);

		// Low -> 1 cascade, <= 1024 map, hard shadows, tightly fitted distance covering playfield + backbox.
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.Low });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(pipeline.mainLightShadowmapResolution, Is.EqualTo(Mathf.Min(1024, expectedHighResolution)));
		Assert.That(light.shadows, Is.EqualTo(LightShadows.Hard));
		Assert.That(pipeline.shadowDistance, Is.LessThan(10f));
		Assert.That(pipeline.shadowDistance * borderFactor, Is.GreaterThanOrEqualTo(expectedFarthest + 0.24f));

		// High -> still 1 tightly fitted cascade on desktop, restores tier map resolution and soft shadows.
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.High });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(pipeline.mainLightShadowmapResolution, Is.EqualTo(expectedHighResolution));
		Assert.That(light.shadows, Is.EqualTo(LightShadows.Soft));
		Assert.That(pipeline.shadowDistance, Is.LessThan(10f));
		Assert.That(pipeline.shadowDistance * borderFactor, Is.GreaterThanOrEqualTo(expectedFarthest + 0.24f));

		// Low again (Low -> High -> Low) -> returns cleanly to 1 cascade, <= 1024, hard shadows.
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.Low });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(pipeline.mainLightShadowmapResolution, Is.EqualTo(Mathf.Min(1024, expectedHighResolution)));
		Assert.That(light.shadows, Is.EqualTo(LightShadows.Hard));

		// High + desktop camera zoom-out (within stock 20 m orbit limit) -> distance follows camera while staying 1 cascade.
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.High });
		var closerDistance = pipeline.shadowDistance;
		camera.transform.position = new Vector3(0.25f, 3.0f, -15.0f);
		camera.Render();
		var zoomedExpected = ShadowTestScope.FarthestDistance(camera.transform.position, playfield, backboxRenderer);
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(1), "Desktop zoom-out on a standalone table must stay 1 cascade");
		Assert.That(pipeline.shadowDistance, Is.GreaterThan(closerDistance + 10f));
		Assert.That(pipeline.shadowDistance * borderFactor, Is.GreaterThanOrEqualTo(zoomedExpected + 0.24f));

		// Off -> disables light shadows and restores original pipeline asset values.
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.Off });
		Assert.That(light.shadows, Is.EqualTo(LightShadows.None));
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(4));
		Assert.That(pipeline.mainLightShadowmapResolution, Is.EqualTo(expectedHighResolution));
		Assert.That(pipeline.shadowDistance, Is.EqualTo(50f).Within(0.001f));

		// High after Off -> re-fits back to 1 cascade and restores soft shadows.
		camera.transform.position = new Vector3(0.25f, 1.2f, -2.0f);
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.High });
		Assert.That(light.shadows, Is.EqualTo(LightShadows.Soft));
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(pipeline.shadowDistance, Is.LessThan(10f));

		// RestoreShadowState -> restores exact original asset values cleanly (as on Editor PlayMode exit).
		restoreShadows.Invoke(null, null);
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(4));
		Assert.That(pipeline.mainLightShadowmapResolution, Is.EqualTo(expectedHighResolution));
		Assert.That(pipeline.shadowDistance, Is.EqualTo(50f).Within(0.001f));
		Assert.That(light.shadows, Is.EqualTo(LightShadows.Soft));
		Assert.That(renderer, Is.Not.Null);
	}

	[Test]
	public void ShadowFittingCoversCascadeBorderMultiCameraRoomsAndXr()
	{
		var type = typeof(UrpGraphicsApplier);
		var computeFit = type.GetMethod("ComputeShadowFit", BindingFlags.Static | BindingFlags.NonPublic);
		var resolveCascades = type.GetMethod("ResolveShadowCascadeCount", BindingFlags.Static | BindingFlags.NonPublic);
		var fitCallback = type.GetMethod("FitShadowsForCamera", BindingFlags.Static | BindingFlags.NonPublic);

		(float Distance, float Border) InvokeFit(Vector3 camPos, float farClip, Vector3 lMin, Vector3 lMax, bool hasLocal,
			Vector3 wMin, Vector3 wMax, bool hasWorld, float border, float origDist, bool stereo)
		{
			var args = new object[] {
				camPos, farClip, Matrix4x4.identity,
				lMin, lMax, hasLocal,
				wMin, wMax, hasWorld,
				border, origDist, stereo,
				0f, 0f
			};
			computeFit.Invoke(null, args);
			return ((float)args[12], (float)args[13]);
		}

		var localMin = new Vector3(0f, 0f, -1.2f);
		var localMax = new Vector3(0.55f, 0.25f, 0f);
		var cameraPos = new Vector3(0.275f, 1.0f, -2.0f);

		// Legal cascadeBorder = 0.75 on a 25 m room corner must tighten effectiveBorder so URP doesn't fade at 12.5 m.
		var roomMin = new Vector3(-25f, -1f, -25f);
		var roomMax = new Vector3(25f, 4f, 25f);
		var roomFarthest = Vector3.Distance(cameraPos, new Vector3(-25f, 4f, 25f));
		var fit75Room = InvokeFit(cameraPos, 100f, localMin, localMax, true, roomMin, roomMax, true, 0.75f, 8f, false);
		var roomFadeStart = Mathf.Min(fit75Room.Distance, 100f) * (1f - fit75Room.Border);
		Assert.That(roomFadeStart, Is.GreaterThanOrEqualTo(Mathf.Min(roomFarthest + 0.24f, 50f) - 0.01f));

		// Legal cascadeBorder = 1.0 must drop effectiveBorder to 0 so fade never starts at the camera.
		var farthestCorner = Vector3.Distance(cameraPos, new Vector3(0f, 0f, 0f));
		var fit100 = InvokeFit(cameraPos, 100f, localMin, localMax, true, Vector3.zero, Vector3.zero, false, 1f, 8f, false);
		Assert.That(fit100.Border, Is.EqualTo(0f).Within(0.0001f));
		Assert.That(fit100.Distance, Is.GreaterThanOrEqualTo(farthestCorner + 0.24f).And.LessThan(5f));

		// Tight camera far clip plane (e.g. 9 m): effectiveBorder tightens so URP's min(shadowDistance, farClip) doesn't fade early.
		var fitFarClip = InvokeFit(new Vector3(0.275f, 1.0f, -7.0f), 9f, localMin, localMax, true, Vector3.zero, Vector3.zero, false, 0.25f, 8f, false);
		var farClipFarthest = Vector3.Distance(new Vector3(0.275f, 1.0f, -7.0f), new Vector3(0f, 0f, 0f));
		var farClipFadeStart = Mathf.Min(fitFarClip.Distance, 9f) * (1f - fitFarClip.Border);
		Assert.That(farClipFadeStart, Is.GreaterThanOrEqualTo(farClipFarthest + 0.24f));

		// Close camera with sub-1 m far clip plane (0.95 m): effectiveBorder still tightens so fade doesn't start at 0.475 m.
		var closeMin = new Vector3(0f, 0f, -0.65f);
		var closeMax = new Vector3(0.01f, 0.01f, 0f);
		var fitSubMeterFar = InvokeFit(Vector3.zero, 0.95f, closeMin, closeMax, true, Vector3.zero, Vector3.zero, false, 0.5f, 8f, false);
		Assert.That(Mathf.Min(fitSubMeterFar.Distance, 0.95f) * (1f - fitSubMeterFar.Border), Is.GreaterThanOrEqualTo(0.89f));

		// Authored XR distance above 50 m is preserved WITH its authored fade border intact (not turned into a hard cutoff).
		var fitXr80 = InvokeFit(cameraPos, 200f, localMin, localMax, true, Vector3.zero, Vector3.zero, false, 0.1f, 80f, true);
		Assert.That(fitXr80.Distance, Is.EqualTo(80f).Within(0.001f));
		Assert.That(fitXr80.Border, Is.EqualTo(0.1f).Within(0.001f));

		// Cascade count rules: desktop zoom-out stays 1; extended room / XR room or VR asset uses 2 on High, 1 on Low.
		Assert.That((int)resolveCascades.Invoke(null, new object[] { VpeShadows.High, 8f, true, false, 1, 8f }), Is.EqualTo(1));
		Assert.That((int)resolveCascades.Invoke(null, new object[] { VpeShadows.High, 25f, true, true, 1, 8f }), Is.EqualTo(2));
		Assert.That((int)resolveCascades.Invoke(null, new object[] { VpeShadows.Low, 25f, true, true, 1, 8f }), Is.EqualTo(1));
		Assert.That((int)resolveCascades.Invoke(null, new object[] { VpeShadows.High, 80f, true, false, 2, 80f }), Is.EqualTo(2));
		Assert.That((int)resolveCascades.Invoke(null, new object[] { VpeShadows.High, 20f, false, false, 4, 50f }), Is.EqualTo(1));
		Assert.That((int)resolveCascades.Invoke(null, new object[] { VpeShadows.High, 20f, false, true, 1, 8f }), Is.EqualTo(2));
		Assert.That((int)resolveCascades.Invoke(null, new object[] { VpeShadows.Low, 20f, false, true, 1, 8f }), Is.EqualTo(1));

		using var scope = new ShadowTestScope();
		var (pipeline, _) = scope.InstantiatePipeline("Assets/Settings/PC_RPAsset.asset");
		var authoredBorder = pipeline.cascadeBorder;
		QualitySettings.renderPipeline = pipeline;
		var applier = new UrpGraphicsApplier();

		var mainCamera = scope.CreateMainCamera(new Vector3(0.25f, 1.2f, -2.0f));
		var spectatorCamera = scope.CreateCamera("Spectator Camera", new Vector3(0.25f, 2.0f, -7.0f));
		spectatorCamera.farClipPlane = 8.5f;
		var noShadowsAuxCamera = scope.CreateCamera("No-Shadows Aux Camera", new Vector3(0.25f, 5.0f, -40.0f));
		noShadowsAuxCamera.GetComponent<UniversalAdditionalCameraData>().renderShadows = false;
		var sceneViewCamera = scope.CreateCamera("Scene View Camera", new Vector3(0.25f, 10.0f, -15.0f));
		sceneViewCamera.cameraType = CameraType.SceneView;

		// Late-loaded playfield under a shared root alongside a sibling room branch.
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.High });
		Assert.That(pipeline.shadowDistance, Is.EqualTo(8f).Within(0.001f));
		var sharedRoot = scope.CreateEmptyObject("Shadow Test Shared Root");
		var (tableGo, playfield, backboxRenderer) = scope.CreateTableWithBackbox();
		tableGo.transform.SetParent(sharedRoot.transform, true);
		var siblingRoomBranch = scope.CreateEmptyObject("Sibling Room Branch");
		siblingRoomBranch.transform.SetParent(sharedRoot.transform, true);
		var emptyRoomNode = scope.CreateEmptyObject("Dynamic Component Room Node");
		emptyRoomNode.transform.SetParent(siblingRoomBranch.transform, true);
		emptyRoomNode.transform.position = new Vector3(0f, -1f, 0f);
		emptyRoomNode.transform.localScale = new Vector3(16f, 0.2f, 16f);

		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		var singleCamDistance = pipeline.shadowDistance;
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(singleCamDistance, Is.LessThan(6f), "Late-loaded playfield must be discovered and tightly fitted");

		// Excluded cameras (Scene view or renderShadows=false) restore the tier's baseline rather than leaking
		// the Game camera's tight fit, and the next eligible Game camera re-applies cleanly.
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), sceneViewCamera });
		Assert.That(pipeline.shadowDistance, Is.EqualTo(8f).Within(0.001f));
		Assert.That(pipeline.cascadeBorder, Is.EqualTo(authoredBorder).Within(0.0001f));
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowDistance, Is.EqualTo(singleCamDistance).Within(0.001f));

		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), noShadowsAuxCamera });
		Assert.That(pipeline.shadowDistance, Is.EqualTo(8f).Within(0.001f));
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowDistance, Is.EqualTo(singleCamDistance).Within(0.001f));

		// Per-camera fit: short-far-clip spectator tightens border for itself, and DescribeEffective reports
		// each camera's camera-clamped effective distance without leaking across cameras.
		var describeEffective = type.GetMethod("DescribeEffective", BindingFlags.Static | BindingFlags.NonPublic);
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), spectatorCamera });
		var spectatorFarthest = ShadowTestScope.FarthestDistance(spectatorCamera.transform.position, playfield, backboxRenderer);
		Assert.That(pipeline.shadowDistance, Is.GreaterThan(singleCamDistance + 4f));
		Assert.That(Mathf.Min(pipeline.shadowDistance, spectatorCamera.farClipPlane) * (1f - pipeline.cascadeBorder),
			Is.GreaterThanOrEqualTo(spectatorFarthest + 0.24f));
		var mainDescWhileSpectatorLast = (string)describeEffective.Invoke(null, new object[] { mainCamera });
		Assert.That(mainDescWhileSpectatorLast, Does.Contain($"1 cascade(s) to {singleCamDistance.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} m"));

		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowDistance, Is.EqualTo(singleCamDistance).Within(0.001f));
		Assert.That(pipeline.cascadeBorder, Is.EqualTo(authoredBorder).Within(0.0001f));

		// Adding a child room mesh under an existing sibling branch (Scene.rootCount unchanged) is discovered via O(roots) hierarchyCount.
		var siblingRoomMesh = scope.CreateRoomMesh(new Vector3(0f, -1f, 0f), new Vector3(16f, 0.2f, 16f));
		siblingRoomMesh.transform.SetParent(siblingRoomBranch.transform, true);
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(2));
		Assert.That(pipeline.shadowDistance, Is.GreaterThan(12f).And.LessThan(30f));
		var initialRoomDist = pipeline.shadowDistance;

		// Short-far-clip spectator inside an extended room uses camera-clamped effective range (8.5 m <= 12 m -> 1 cascade)
		// and reports the clamped 8.5 m distance in DescribeEffective.
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), spectatorCamera });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(1), "Short far-clip spectator should stay 1 cascade when clamped <= 12 m");
		var spectatorRoomDesc = (string)describeEffective.Invoke(null, new object[] { spectatorCamera });
		Assert.That(spectatorRoomDesc, Does.Contain("1 cascade(s) to 8.5 m"));
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(2));

		// Moving or toggling the tracked room renderer updates bounds in place immediately.
		siblingRoomMesh.transform.position = new Vector3(0f, -1f, 10f);
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowDistance, Is.GreaterThan(initialRoomDist + 5f));

		var siblingRenderer = siblingRoomMesh.GetComponent<Renderer>();
		siblingRenderer.enabled = false;
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(1));
		siblingRenderer.enabled = true;
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(2));

		// Destroying the child room returns to 1-cascade fit.
		Object.DestroyImmediate(siblingRoomMesh);
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(pipeline.shadowDistance, Is.EqualTo(singleCamDistance).Within(0.01f));

		// Adding a MeshRenderer in place on an existing node is picked up when room/studio lighting configures
		// an existing light via UrpEnvironmentApplier.ConfigureLight -> UrpGraphicsApplier.LightConfigured
		// (without adding any new scene root or GameObject).
		var existingRoomLight = scope.CreateDirectionalLight(LightShadows.Soft);
		var cubeMesh = backboxRenderer.GetComponent<MeshFilter>().sharedMesh;
		var addedFilter = emptyRoomNode.AddComponent<MeshFilter>();
		addedFilter.sharedMesh = cubeMesh;
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.High });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(1));

		var addedRenderer = emptyRoomNode.AddComponent<MeshRenderer>();
		new UrpEnvironmentApplier().ConfigureLight(existingRoomLight, new VpeEnvironmentLight {
			Directional = true,
			Color = Color.white,
			Intensity = 100f,
			Shadows = true,
		});
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(2));
		Object.DestroyImmediate(addedRenderer);
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(1));

		// Adding a brand-new room root immediately updates bounds without polling.
		var newRoomRoot = scope.CreateRoomMesh(new Vector3(0f, 2f, 18f), new Vector3(16f, 4f, 0.5f));
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(2));
		Assert.That(pipeline.shadowDistance, Is.GreaterThan(18f));
		Object.DestroyImmediate(newRoomRoot);
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowCascadeCount, Is.EqualTo(1));

		// Fallback world-space table bounds (singular playfield scale) survive tracked room prop movement
		// AND update when the table root itself moves.
		var originalScale = playfield.transform.localScale;
		var originalTablePos = tableGo.transform.position;
		playfield.transform.localScale = Vector3.zero;
		var movingProp = scope.CreateRoomMesh(new Vector3(0.25f, 0.2f, -1.5f), new Vector3(0.5f, 0.5f, 0.5f));
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.High });
		Assert.That(pipeline.shadowDistance * (1f - pipeline.cascadeBorder),
			Is.GreaterThanOrEqualTo(Vector3.Distance(mainCamera.transform.position, backboxRenderer.bounds.max) + 0.2f));
		movingProp.transform.position = new Vector3(0.25f, 0.2f, -1.7f);
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowDistance * (1f - pipeline.cascadeBorder),
			Is.GreaterThanOrEqualTo(Vector3.Distance(mainCamera.transform.position, backboxRenderer.bounds.max) + 0.2f),
			"Moving a room prop must not overwrite fallback table bounds");
		tableGo.transform.position = originalTablePos + new Vector3(0f, 0f, 3f);
		fitCallback.Invoke(null, new object[] { default(ScriptableRenderContext), mainCamera });
		Assert.That(pipeline.shadowDistance * (1f - pipeline.cascadeBorder),
			Is.GreaterThanOrEqualTo(Vector3.Distance(mainCamera.transform.position, backboxRenderer.bounds.max) + 0.2f),
			"Moving the table root must update fallback world-space table bounds");
		tableGo.transform.position = originalTablePos;
		playfield.transform.localScale = originalScale;
		Object.DestroyImmediate(movingProp);

		// Large cascadeBorder tightened at runtime is cleanly restored by RestoreShadowState.
		var restoreShadows = type.GetMethod("RestoreShadowState", BindingFlags.Static | BindingFlags.NonPublic);
		restoreShadows.Invoke(null, null);
		pipeline.cascadeBorder = 0.75f;
		var largeRoom = scope.CreateRoomMesh(new Vector3(0f, -1f, 0f), new Vector3(40f, 0.2f, 40f));
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.High });
		Assert.That(pipeline.cascadeBorder, Is.LessThan(0.75f));
		restoreShadows.Invoke(null, null);
		Assert.That(pipeline.cascadeBorder, Is.EqualTo(0.75f).Within(0.001f));
		Assert.That(largeRoom, Is.Not.Null);
	}

	[Test]
	public void AHeadsetsShadowsReachAsFarAsTheyFall()
	{
		const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
		var type = typeof(UrpGraphicsApplier);
		var identity = Matrix4x4.identity;
		Bounds World(bool stereo)
		{
			var args = new object[] { stereo, identity, null, null };
			Assert.That(type.GetMethod("TryGetCombinedWorldBounds", flags).Invoke(null, args), Is.True);
			var bounds = new Bounds();
			bounds.SetMinMax((Vector3)args[2], (Vector3)args[3]);
			return bounds;
		}
		bool Extended(bool stereo) => (bool)type.GetMethod("ComputeHasExtendedRoom", flags).Invoke(null, new object[] { stereo, identity });

		using var scope = new ShadowTestScope();
		var (pipeline, _) = scope.InstantiatePipeline("Assets/Settings/VR_RPAsset.asset");
		QualitySettings.renderPipeline = pipeline;
		scope.CreateMainCamera(new Vector3(0.25f, 1.2f, -2.0f));
		var (_, _, backbox) = scope.CreateTableWithBackbox();
		// a room's floor, which nothing is under
		var floor = scope.CreateRoomMesh(new Vector3(0f, -1f, 0f), new Vector3(18f, 0.02f, 18f)).GetComponent<Renderer>();
		floor.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		var applier = new UrpGraphicsApplier();
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.High });

		Assert.That(World(false).size.x, Is.EqualTo(18f).Within(0.01f), "on the monitor all of the floor, as before");
		Assert.That(Extended(false), Is.True);
		var headset = World(true);
		Assert.That(headset.size.x, Is.LessThan(6f));
		Assert.That(headset.min.x, Is.LessThan(backbox.bounds.min.x - 1.9f), "the floor next to the table has its shadow");
		Assert.That(headset.max.z, Is.GreaterThan(backbox.bounds.max.z + 1.9f));
		Assert.That(headset.min.y, Is.EqualTo(floor.bounds.min.y).Within(0.01f));
		Assert.That(Extended(true), Is.False, "one cascade");

		// a low light throws them far, to where it shines
		var sun = scope.CreateDirectionalLight(LightShadows.Soft);
		sun.transform.rotation = Quaternion.LookRotation(new Vector3(2f, -0.9f, 0f));
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.High });
		var low = World(true);
		var tip = backbox.bounds.max.x + (backbox.bounds.max.y - floor.bounds.max.y) * 2f / 0.9f;
		Assert.That(tip, Is.GreaterThan(headset.max.x + 1f));
		Assert.That(low.max.x, Is.GreaterThanOrEqualTo(tip).And.LessThan(tip + 0.5f));
		Assert.That(low.min, Is.EqualTo(headset.min));
		Assert.That(Extended(true), Is.False, "still one cascade");
		sun.transform.rotation = Quaternion.LookRotation(new Vector3(1f, -0.001f, 1f));
		Assert.That(World(true).max.x, Is.EqualTo(backbox.bounds.max.x + 6f / Mathf.Sqrt(2f)).Within(0.1f), "a level one doesn't reach for the horizon");
		var brighter = scope.CreateDirectionalLight(LightShadows.Soft);
		brighter.transform.rotation = Quaternion.LookRotation(Vector3.down);
		brighter.intensity = sun.intensity * 2f;
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.High });
		Assert.That(World(true), Is.EqualTo(headset), "only the main light throws shadows");
		brighter.enabled = false;
		sun.enabled = false;
		Assert.That(World(true), Is.EqualTo(headset));

		// furniture throws shadows where it stands
		scope.CreateRoomMesh(new Vector3(7f, 0f, 0f), Vector3.one);
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.High });
		Assert.That(World(true).max.x, Is.EqualTo(9f).Within(0.01f), "up to the floor's end");
		Assert.That(Extended(true), Is.True);

		// a head that is never still doesn't have them fitted anew
		var fitted = type.GetField("_fittedHeadPosition", flags);
		var before = fitted.GetValue(null);
		Vector3 Fitted(Vector3 head) => (Vector3)type.GetMethod("FittedHeadPosition", flags).Invoke(null, new object[] { head });
		try {
			fitted.SetValue(null, Vector3.positiveInfinity);
			Assert.That(Fitted(Vector3.one), Is.EqualTo(Vector3.one));
			fitted.SetValue(null, Vector3.one);
			Assert.That(Fitted(Vector3.one + Vector3.up * 0.2f), Is.EqualTo(Vector3.one));
			Assert.That(Fitted(Vector3.one + Vector3.up * 0.3f), Is.EqualTo(Vector3.one + Vector3.up * 0.3f));
		} finally {
			fitted.SetValue(null, before);
		}
	}

	[Test]
	public void TheHeadsetsVolumeGoesWithThePlaySession()
	{
		const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
		var type = typeof(UrpGraphicsApplier);
		var vr = type.GetField("_vr", flags);
		var before = vr.GetValue(null);
		Volume[] Volumes() => Resources.FindObjectsOfTypeAll<Volume>().Where(v => v.name == "VPE VR Volume").ToArray();
		var left = Volumes();
		using var scope = new ShadowTestScope();
		try {
			vr.SetValue(null, true);
			type.GetMethod("ApplyVrVolume", flags).Invoke(null, new object[] { scope.CreateMainCamera(Vector3.zero) });
			var volume = Volumes().Except(left).Single();
			var profile = volume.sharedProfile;
			var components = profile.components.ToArray();
			type.GetMethod("RestoreAssets", flags).Invoke(null, null);
			Assert.That(volume == null && profile == null && components.Length > 0 && components.All(c => c == null), Is.True);
		} finally {
			vr.SetValue(null, before);
			type.GetMethod("DestroyVrVolume", flags).Invoke(null, new object[] { true });
		}
	}

	[Test]
	public void ANewRoomsLightsGetTheSettingsShadows()
	{
		using var scope = new ShadowTestScope();
		var (pipeline, _) = scope.InstantiatePipeline("Assets/Settings/PC_RPAsset.asset");
		QualitySettings.renderPipeline = pipeline;
		var applier = new UrpGraphicsApplier();
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.Low });
		var room = scope.CreateEmptyObject("Room");
		var lamp = scope.CreateDirectionalLight(LightShadows.Soft);
		lamp.type = LightType.Spot;
		lamp.transform.SetParent(room.transform, false);
		var placed = typeof(UrpGraphicsApplier).GetMethod("RoomPlaced", BindingFlags.Static | BindingFlags.NonPublic);

		placed.Invoke(null, new object[] { room.transform });
		Assert.That(lamp.shadows, Is.EqualTo(LightShadows.Hard));
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.High });
		Assert.That(lamp.shadows, Is.EqualTo(LightShadows.Soft), "as the room has it");
	}

	[Test]
	public void ShadowTierSwitchRestoresPreviousPipelineAsset()
	{
		using var scope = new ShadowTestScope();
		var (balanced, _) = scope.InstantiatePipeline("Assets/Settings/Balanced_RPAsset.asset");
		var (pc, _) = scope.InstantiatePipeline("Assets/Settings/PC_RPAsset.asset");
		var (low, _) = scope.InstantiatePipeline("Assets/Settings/Low_RPAsset.asset");
		balanced.shadowCascadeCount = 4;
		balanced.shadowDistance = 50f;
		balanced.mainLightShadowmapResolution = 2048;
		low.shadowDistance = 25f;

		scope.CreateMainCamera(new Vector3(0.25f, 1.2f, -2.0f));
		scope.CreateTableWithBackbox();
		var applier = new UrpGraphicsApplier();

		QualitySettings.renderPipeline = balanced;
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.Low });
		Assert.That(balanced.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(balanced.mainLightShadowmapResolution, Is.EqualTo(1024));

		// Switching to PC restores Balanced cleanly and fits PC.
		QualitySettings.renderPipeline = pc;
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.High });
		Assert.That(balanced.shadowCascadeCount, Is.EqualTo(4));
		Assert.That(balanced.mainLightShadowmapResolution, Is.EqualTo(2048));
		Assert.That(balanced.shadowDistance, Is.EqualTo(50f).Within(0.001f));
		Assert.That(pc.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(pc.mainLightShadowmapResolution, Is.EqualTo(2048));
		Assert.That(pc.shadowDistance, Is.LessThan(10f));

		// Switching to Low restores PC cleanly and fits Low.
		QualitySettings.renderPipeline = low;
		applier.Apply(new VpeGraphicsSettings { Shadows = (int)VpeShadows.Low });
		Assert.That(pc.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(pc.shadowDistance, Is.EqualTo(8f).Within(0.001f));
		Assert.That(low.shadowCascadeCount, Is.EqualTo(1));
		Assert.That(low.mainLightShadowmapResolution, Is.EqualTo(1024));
		Assert.That(low.shadowDistance, Is.LessThan(10f));
	}

	private sealed class ShadowTestScope : IDisposable
	{
		private readonly RenderPipelineAsset _previousPipeline;
		private readonly List<Camera> _disabledCameras = new();
		private readonly List<Light> _disabledLights = new();
		private readonly List<Renderer> _disabledRenderers = new();
		private readonly List<Volume> _disabledVolumes = new();
		private readonly List<GameObject> _disabledPlayfields = new();
		private readonly List<Object> _createdObjects = new();
		private readonly List<RenderTexture> _renderTextures = new();
		private readonly object _oldAa;
		private readonly object _oldUpscaler;
		private readonly object _oldUpscalerQuality;

		public ShadowTestScope()
		{
			_previousPipeline = QualitySettings.renderPipeline;
			var type = typeof(UrpGraphicsApplier);
			_oldAa = type.GetField("_antiAliasing", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
			_oldUpscaler = type.GetField("_upscaler", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
			_oldUpscalerQuality = type.GetField("_upscalerQuality", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
			type.GetMethod("RestoreShadowState", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);

			foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude)) {
				if (cam.enabled) {
					cam.enabled = false;
					_disabledCameras.Add(cam);
				}
			}
			foreach (var light in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude)) {
				if (light.enabled) {
					light.enabled = false;
					_disabledLights.Add(light);
				}
			}
			foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude)) {
				if (renderer.enabled) {
					renderer.enabled = false;
					_disabledRenderers.Add(renderer);
				}
			}
			foreach (var volume in Object.FindObjectsByType<Volume>(FindObjectsInactive.Exclude)) {
				if (volume.enabled) {
					volume.enabled = false;
					_disabledVolumes.Add(volume);
				}
			}
			foreach (var playfield in Object.FindObjectsByType<PlayfieldComponent>(FindObjectsInactive.Exclude)) {
				if (playfield.gameObject.activeSelf) {
					playfield.gameObject.SetActive(false);
					_disabledPlayfields.Add(playfield.gameObject);
				}
			}
		}

		public (UniversalRenderPipelineAsset Pipeline, ScriptableRendererData Renderer) InstantiatePipeline(string assetPath)
		{
			var source = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
			var pipeline = Object.Instantiate(source);
			var renderer = Object.Instantiate(source.rendererDataList[0]);
			// Clear renderer features on the test clone so public Apply() never mutates project assets.
			renderer.rendererFeatures.Clear();
			var serialized = new SerializedObject(pipeline);
			serialized.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue = renderer;
			serialized.ApplyModifiedPropertiesWithoutUndo();
			_createdObjects.Add(pipeline);
			_createdObjects.Add(renderer);
			return (pipeline, renderer);
		}

		public Camera CreateMainCamera(Vector3 position)
		{
			var cam = CreateCamera("Shadow Test Main Camera", position);
			cam.tag = "MainCamera";
			return cam;
		}

		public Camera CreateCamera(string name, Vector3 position)
		{
			var go = new GameObject(name);
			var cam = go.AddComponent<Camera>();
			go.AddComponent<UniversalAdditionalCameraData>();
			var rt = new RenderTexture(64, 64, 16);
			cam.targetTexture = rt;
			cam.transform.position = position;
			_createdObjects.Add(go);
			_renderTextures.Add(rt);
			return cam;
		}

		public Light CreateDirectionalLight(LightShadows shadows)
		{
			var go = new GameObject("Shadow Test Directional Light");
			var light = go.AddComponent<Light>();
			var urpLight = go.AddComponent<UniversalAdditionalLightData>();
			urpLight.softShadowQuality = SoftShadowQuality.UsePipelineSettings;
			light.type = LightType.Directional;
			light.shadows = shadows;
			_createdObjects.Add(go);
			return light;
		}

		public (GameObject Table, PlayfieldComponent Playfield, Renderer Backbox) CreateTableWithBackbox()
		{
			var tableGo = new GameObject("Shadow Test Table");
			tableGo.SetActive(false);
			tableGo.AddComponent<TableComponent>();
			var playfieldGo = new GameObject("Playfield");
			playfieldGo.transform.SetParent(tableGo.transform, false);
			var playfield = playfieldGo.AddComponent<PlayfieldComponent>();
			playfield.Left = 0f;
			playfield.Right = 952f;
			playfield.Top = 0f;
			playfield.Bottom = 2162f;
			playfield.GlassHeight = 210f;

			var backboxGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
			backboxGo.name = "Backbox";
			backboxGo.transform.SetParent(tableGo.transform, false);
			backboxGo.transform.position = new Vector3(0.25f, 0.5f, 0.25f);
			backboxGo.transform.localScale = new Vector3(0.6f, 0.8f, 0.3f);
			var backboxRenderer = backboxGo.GetComponent<Renderer>();
			tableGo.SetActive(true);
			_createdObjects.Add(tableGo);
			return (tableGo, playfield, backboxRenderer);
		}

		public GameObject CreateEmptyObject(string name)
		{
			var go = new GameObject(name);
			_createdObjects.Add(go);
			return go;
		}

		public GameObject CreateRoomMesh(Vector3 position, Vector3 scale)
		{
			var roomGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
			roomGo.name = "Shadow Test Room Floor";
			roomGo.transform.position = position;
			roomGo.transform.localScale = scale;
			_createdObjects.Add(roomGo);
			return roomGo;
		}

		public static float FarthestDistance(Vector3 camPos, PlayfieldComponent playfield, Renderer backboxRenderer)
		{
			var maxDist = 0f;
			var pfP0 = new Vector3(playfield.Left, playfield.Top, 0f).TranslateToWorld();
			var pfP1 = new Vector3(playfield.Right, playfield.Bottom, playfield.GlassHeight).TranslateToWorld();
			var pfMin = Vector3.Min(pfP0, pfP1);
			var pfMax = Vector3.Max(pfP0, pfP1);
			for (var i = 0; i < 8; i++) {
				var corner = playfield.transform.localToWorldMatrix.MultiplyPoint3x4(new Vector3(
					(i & 1) == 0 ? pfMin.x : pfMax.x,
					(i & 2) == 0 ? pfMin.y : pfMax.y,
					(i & 4) == 0 ? pfMin.z : pfMax.z));
				maxDist = Mathf.Max(maxDist, Vector3.Distance(camPos, corner));
			}
			var bb = backboxRenderer.bounds;
			for (var i = 0; i < 8; i++) {
				var corner = new Vector3(
					(i & 1) == 0 ? bb.min.x : bb.max.x,
					(i & 2) == 0 ? bb.min.y : bb.max.y,
					(i & 4) == 0 ? bb.min.z : bb.max.z);
				maxDist = Mathf.Max(maxDist, Vector3.Distance(camPos, corner));
			}
			return maxDist;
		}

		public void Dispose()
		{
			var type = typeof(UrpGraphicsApplier);
			type.GetMethod("RestoreShadowState", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
			type.GetMethod("RestoreUpscalerState", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
			type.GetMethod("RestoreVolumeOriginals", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
			type.GetField("_antiAliasing", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, _oldAa);
			type.GetField("_upscaler", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, _oldUpscaler);
			type.GetField("_upscalerQuality", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, _oldUpscalerQuality);
			QualitySettings.renderPipeline = _previousPipeline;
			foreach (var obj in _createdObjects) {
				if (obj == null) {
					continue;
				}
				if (obj is GameObject go && go.TryGetComponent<Camera>(out var cam)) {
					cam.targetTexture = null;
				}
				Object.DestroyImmediate(obj);
			}
			foreach (var rt in _renderTextures) {
				if (rt != null) {
					rt.Release();
					Object.DestroyImmediate(rt);
				}
			}
			foreach (var cam in _disabledCameras) {
				if (cam != null) cam.enabled = true;
			}
			foreach (var light in _disabledLights) {
				if (light != null) light.enabled = true;
			}
			foreach (var renderer in _disabledRenderers) {
				if (renderer != null) renderer.enabled = true;
			}
			foreach (var volume in _disabledVolumes) {
				if (volume != null) volume.enabled = true;
			}
			foreach (var playfield in _disabledPlayfields) {
				if (playfield != null) playfield.SetActive(true);
			}
		}
	}
}
