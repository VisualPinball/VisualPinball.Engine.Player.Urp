using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VisualPinball.Engine.Player;
using VisualPinball.Unity;
using VisualPinball.Unity.Urp;

public class UrpGraphicsTests
{
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void RendererEffectsFollowIndependentToggles(bool reflections, bool occlusion)
    {
        var source = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
        var pipeline = Object.Instantiate(source);
        var renderer = Object.Instantiate(source.rendererDataList[0]);
        var features = new List<ScriptableRendererFeature>();
        foreach (var feature in renderer.rendererFeatures) features.Add(Object.Instantiate(feature));
        renderer.rendererFeatures.Clear();
        foreach (var feature in features) { feature.name = "User renamed feature"; renderer.rendererFeatures.Add(feature); }
        renderer.rendererFeatures.Add(null);
        var serialized = new SerializedObject(pipeline);
        serialized.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue = renderer;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        var previous = QualitySettings.renderPipeline;
        try {
            QualitySettings.renderPipeline = pipeline;
            var apply = typeof(UrpGraphicsApplier).GetMethod("ApplyRendererFeatures", BindingFlags.Static | BindingFlags.NonPublic);
            apply.Invoke(null, new object[] { new VpeGraphicsSettings { ScreenSpaceReflections = reflections, AmbientOcclusion = occlusion } });
            foreach (var feature in features) {
                bool expected = feature.GetType().Name == "ScreenSpaceReflection" ? reflections : occlusion;
                Assert.That(feature.isActive, Is.EqualTo(expected), feature.GetType().FullName);
            }
            // Re-enable both after any disabled state, without reloading the pipeline.
            apply.Invoke(null, new object[] { new VpeGraphicsSettings { ScreenSpaceReflections = true, AmbientOcclusion = true } });
            foreach (var feature in features) Assert.That(feature.isActive, Is.True);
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
        var lowRenderer = pipeline.rendererDataList[0];
        Assert.That(lowRenderer, Is.Not.Null);
        foreach (var feature in lowRenderer.rendererFeatures) Assert.That(feature.isActive, Is.False);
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
        var source = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
        var feature = Object.Instantiate(source.rendererDataList[0].rendererFeatures[0]);
        var states = (Dictionary<ScriptableRendererFeature, bool>)typeof(UrpGraphicsApplier).GetField("OriginalFeatureStates", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        try {
            states.Add(feature, true);
            feature.SetActive(false);
            typeof(UrpGraphicsApplier).GetMethod("OnEditorPlayModeChanged", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { PlayModeStateChange.ExitingPlayMode });
            Assert.That(feature.isActive, Is.True);
            Assert.That(states.ContainsKey(feature), Is.False);
        } finally { states.Remove(feature); Object.DestroyImmediate(feature); }
    }

    [TestCase(VpeUpscaler.Fsr1, UpscalingFilterSelection.FSR)]
    [TestCase(VpeUpscaler.Stp, UpscalingFilterSelection.STP)]
    public void UpscalersSetScaleAndOffRestoresPreset(VpeUpscaler mode, UpscalingFilterSelection filter)
    {
        var supported = typeof(UrpGraphicsApplier).GetMethod("IsUpscalerSupported", BindingFlags.Static | BindingFlags.NonPublic);
        if (!(bool)supported.Invoke(null, new object[] { mode })) Assert.Ignore("Device does not support this upscaler");
        var source = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Low_RPAsset.asset");
        var pipeline = Object.Instantiate(source);
        pipeline.msaaSampleCount = 4;
        var previous = QualitySettings.renderPipeline;
        var go = new GameObject("Upscaler camera");
        var camera = go.AddComponent<Camera>();
        var data = go.AddComponent<UniversalAdditionalCameraData>();
        camera.allowDynamicResolution = true;
        data.renderPostProcessing = false;
        var type = typeof(UrpGraphicsApplier);
        var apply = type.GetMethod("ApplyCameraAntialiasing", BindingFlags.Static | BindingFlags.NonPublic);
        var modeField = type.GetField("_upscaler", BindingFlags.Static | BindingFlags.NonPublic);
        var qualityField = type.GetField("_upscalerQuality", BindingFlags.Static | BindingFlags.NonPublic);
        var aaField = type.GetField("_antiAliasing", BindingFlags.Static | BindingFlags.NonPublic);
        var oldMode = modeField.GetValue(null); var oldQuality = qualityField.GetValue(null); var oldAa = aaField.GetValue(null);
        try {
            QualitySettings.renderPipeline = pipeline;
            modeField.SetValue(null, mode); aaField.SetValue(null, 1);
            for (int quality=0;quality<4;quality++) {
                qualityField.SetValue(null,quality); apply.Invoke(null,new object[]{camera});
                var scales = new[] { 1f/1.5f, 1f/1.7f, 0.5f, 1f/3f };
                Assert.That(pipeline.renderScale, Is.EqualTo(scales[quality]).Within(0.001));
                Assert.That(pipeline.upscalingFilter, Is.EqualTo(filter));
                Assert.That(data.renderPostProcessing, Is.True);
                Assert.That(camera.allowDynamicResolution, Is.False);
                Assert.That(data.antialiasing, Is.EqualTo(mode == VpeUpscaler.Stp ? AntialiasingMode.TemporalAntiAliasing : AntialiasingMode.FastApproximateAntialiasing));
                if (mode == VpeUpscaler.Stp) Assert.That(pipeline.msaaSampleCount, Is.EqualTo(1));
                var taaSettings = typeof(UniversalAdditionalCameraData).GetField("m_TaaSettings", BindingFlags.Instance | BindingFlags.NonPublic);
                var historyCount = taaSettings.FieldType.GetField("resetHistoryFrames", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var pending = historyCount.GetValue(taaSettings.GetValue(data));
                apply.Invoke(null,new object[]{camera});
                Assert.That(historyCount.GetValue(taaSettings.GetValue(data)), Is.EqualTo(pending), "Reapplying unchanged settings must not enqueue another history reset");
            }
            modeField.SetValue(null, VpeUpscaler.Off); apply.Invoke(null,new object[]{camera});
            Assert.That(pipeline.renderScale, Is.EqualTo(0.7f).Within(0.001));
            Assert.That(pipeline.upscalingFilter, Is.EqualTo(source.upscalingFilter));
            Assert.That(pipeline.msaaSampleCount, Is.EqualTo(4));
            Assert.That(camera.allowDynamicResolution, Is.True);
            Assert.That(data.renderPostProcessing, Is.False);
            Assert.That(data.antialiasing, Is.EqualTo(AntialiasingMode.FastApproximateAntialiasing));
        } finally {
            type.GetMethod("RestoreUpscalerState", BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
            modeField.SetValue(null,oldMode);qualityField.SetValue(null,oldQuality);aaField.SetValue(null,oldAa);
            QualitySettings.renderPipeline=previous;Object.DestroyImmediate(go);Object.DestroyImmediate(pipeline);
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
        var snapshot = GraphicsSnapshot.Of(copy); copy.upscaler = 0; snapshot.ApplyTo(copy);
        Assert.That(copy.upscaler, Is.EqualTo((int)mode));
        Assert.That(GraphicsSnapshot.UpscalerName(copy.upscaler), Is.EqualTo(mode == VpeUpscaler.Fsr1 ? "FSR 1" : "STP"));
    }

    [Test]
    public void BuildRetainsStpResourcesWithoutChangingProjectAssets()
    {
        var assets = UnityEditor.Rendering.CoreBuildData.instance.renderPipelineAssets;
        var count = assets.Count;
        var source = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
        var originalFilter = source.upscalingFilter;
        var guard = new UrpUpscalerBuildResources();
        try {
            guard.OnPreprocessBuild(null);
            Assert.That(assets.Exists(a => a is UniversalRenderPipelineAsset p && p.isStpUsed), Is.True);
            Assert.That(source.upscalingFilter, Is.EqualTo(originalFilter));
            guard.OnPostprocessBuild(null);
            Assert.That(assets.Count, Is.EqualTo(count));
            // The idle cleanup also handles failed/cancelled builds without postprocess callbacks.
            guard.OnPreprocessBuild(null);
            typeof(UrpUpscalerBuildResources).GetMethod("CleanupAfterBuild", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Assert.That(assets.Count, Is.EqualTo(count));
        } finally { guard.OnPostprocessBuild(null); UnityEditor.Rendering.CoreBuildData.instance.Dispose(); }
    }

}
