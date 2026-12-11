using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UrpPipeline = UnityEngine.Rendering.Universal.UniversalRenderPipeline;
using VisualPinball.Engine.Player;
using VisualPinball.Unity;
using VisualPinball.Unity.Urp;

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
}
