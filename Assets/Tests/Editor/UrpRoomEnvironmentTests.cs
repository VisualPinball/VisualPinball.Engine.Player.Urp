using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VisualPinball.Unity;
using VisualPinball.Unity.Urp;
using Object = UnityEngine.Object;

public class UrpRoomEnvironmentTests
{
	private readonly List<Object> _created = new();
	private Material _skybox;
	private AmbientMode _ambient;
	private DefaultReflectionMode _reflectionMode;
	private Texture _reflection;
	private float _intensity;
	private bool _fog;

	[SetUp]
	public void SetUp()
	{
		_skybox = RenderSettings.skybox;
		_ambient = RenderSettings.ambientMode;
		_reflectionMode = RenderSettings.defaultReflectionMode;
		_reflection = RenderSettings.customReflectionTexture;
		_intensity = RenderSettings.reflectionIntensity;
		_fog = RenderSettings.fog;
	}

	[TearDown]
	public void TearDown()
	{
		RenderSettings.skybox = _skybox;
		RenderSettings.ambientMode = _ambient;
		RenderSettings.defaultReflectionMode = _reflectionMode;
		RenderSettings.customReflectionTexture = _reflection;
		RenderSettings.reflectionIntensity = _intensity;
		RenderSettings.fog = _fog;
		foreach (var obj in _created) Object.DestroyImmediate(obj);
		_created.Clear();
	}

	private T Own<T>(T obj) where T : Object { _created.Add(obj); return obj; }

	[Test]
	public void ARoomWithFogOnlyLeavesTheScenesSky()
	{
		var scene = Own(new Material(Shader.Find("Skybox/Cubemap")));
		var reflection = Own(new Cubemap(4, TextureFormat.RGBA32, false));
		var room = Own(new Cubemap(4, TextureFormat.RGBA32, false));
		RenderSettings.skybox = scene;
		RenderSettings.ambientMode = AmbientMode.Flat;
		RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
		RenderSettings.customReflectionTexture = reflection;
		RenderSettings.reflectionIntensity = 0.7f;
		RenderSettings.fog = false;
		var fog = new VpeRoomFog { Enabled = true, Color = Color.red, Start = 1f, End = 9f };

		void AssertScenes()
		{
			Assert.That(RenderSettings.skybox, Is.SameAs(scene));
			Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Flat));
			Assert.That(RenderSettings.customReflectionTexture, Is.SameAs(reflection));
			Assert.That(RenderSettings.reflectionIntensity, Is.EqualTo(0.7f).Within(1e-5f));
		}

		// whether the room decides the sky, which then doesn't follow the environment's intensity
		var active = typeof(UrpRoomEnvironmentApplier).GetProperty("IsActive", BindingFlags.Static | BindingFlags.NonPublic);

		var registered = typeof(UrpRoomEnvironmentApplier).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);
		var before = registered.GetValue(null);

		var applier = new UrpRoomEnvironmentApplier();
		try {
			registered.SetValue(null, applier);
			applier.Apply(new VpeRoomEnvironmentFrame { Fog = fog });
			AssertScenes();
			Assert.That(active.GetValue(null), Is.False);
			Assert.That(RenderSettings.fog, Is.True);
			Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(9f));

			// a room with a sky and back
			applier.Apply(new VpeRoomEnvironmentFrame { Sky = new VpeRoomSky { Cubemap = room }, Fog = fog });
			Assert.That(RenderSettings.skybox, Is.Not.SameAs(scene));
			Assert.That(RenderSettings.customReflectionTexture, Is.SameAs(room));
			Assert.That(active.GetValue(null), Is.True);
			applier.Apply(new VpeRoomEnvironmentFrame { Fog = fog });
			AssertScenes();
			Assert.That(RenderSettings.fog, Is.True);
			Assert.That(active.GetValue(null), Is.False);
		} finally {
			applier.Restore();
			registered.SetValue(null, before);
		}
		AssertScenes();
		Assert.That(RenderSettings.fog, Is.False);
	}

	[Test]
	public void AFadingSkysLightIsItsCubemaps()
	{
		var cubemap = Own(new Cubemap(4, TextureFormat.RGBAHalf, false));
		for (var face = 0; face < 6; face++) {
			cubemap.SetPixels(System.Linq.Enumerable.Repeat(new Color(1f, 0.5f, 0.25f), 16).ToArray(), (CubemapFace)face);
		}
		cubemap.Apply();
		if (!new VpeCubemapAmbient().TryCompute(cubemap, 0f, 1f, out var full)) {
			Assert.Ignore("needs a GPU that renders and reads back half-float cubemaps");
		}
		RenderSettings.skybox = Own(new Material(Shader.Find("Skybox/Cubemap")));
		var frame = new VpeRoomEnvironmentFrame { Sky = new VpeRoomSky { Cubemap = cubemap } };
		var applier = new UrpRoomEnvironmentApplier();
		try {
			applier.Apply(frame);
			// the room before's, as long as what Unity computes for this one isn't there
			var before = new SphericalHarmonicsL2();
			before.AddAmbientLight(Color.blue);
			RenderSettings.ambientProbe = before;
			frame.Fading = true;
			for (var i = 1; i <= 4; i++) {
				frame.Sky.ExposureEv = -0.5f * i;
				applier.Apply(frame);
			}
			Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Skybox));
			var scale = UrpRoomEnvironmentScale(-2f) * Mathf.GammaToLinearSpace(RenderSettings.ambientIntensity);
			for (var channel = 0; channel < 3; channel++) {
				Assert.That(RenderSettings.ambientProbe[channel, 0], Is.EqualTo(full[channel, 0] * scale).Within(1e-5f));
			}
			Assert.That(RenderSettings.reflectionIntensity, Is.EqualTo(UrpRoomEnvironmentScale(-2f)).Within(1e-5f));
		} finally {
			applier.Restore();
		}
	}

	private static float UrpRoomEnvironmentScale(float ev) => (float)typeof(UrpRoomEnvironmentApplier)
		.GetMethod("SkyScale", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { ev });

	[Test]
	public void ARoomsSkyHasNothingOfTheScenesTint()
	{
		var template = Resources.Load<Material>("Materials/VpeUrpRoomSkyTemplate");
		Assert.That(template, Is.Not.Null, "it brings the shader into builds");
		Assert.That(template.shader.name, Is.EqualTo("Skybox/Cubemap"));
		var scene = Own(new Material(Shader.Find("Skybox/Cubemap")));
		scene.SetColor("_Tint", Color.red);
		RenderSettings.skybox = scene;
		var applier = new UrpRoomEnvironmentApplier();
		try {
			applier.Apply(new VpeRoomEnvironmentFrame { Sky = new VpeRoomSky { Cubemap = Own(new Cubemap(4, TextureFormat.RGBA32, false)) } });
			Assert.That(RenderSettings.skybox.GetColor("_Tint"), Is.EqualTo(new Color(0.5f, 0.5f, 0.5f, 0.5f)));
		} finally {
			applier.Restore();
		}
	}

	[Test]
	public void ALightmapsMipsAreScaledAsTheyAre()
	{
		if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !SystemInfo.supportsAsyncGPUReadback) {
			Assert.Ignore("Needs a graphics device that can be read back.");
		}
		// mips no filter would make of each other
		var lightmap = Own(new Texture2D(8, 4, TextureFormat.RGBAHalf, true, true));
		var values = new[] { 100f, 700f, 50f, 300f };
		for (var mip = 0; mip < lightmap.mipmapCount; mip++) {
			lightmap.SetPixels(Enumerable.Repeat(new Color(values[mip], values[mip] / 2f, 0f, 1f), lightmap.GetPixels(mip).Length).ToArray(), mip);
		}
		lightmap.Apply(false, false);
		var scale = (float)typeof(UrpRoomEnvironmentApplier).Assembly.GetType("VisualPinball.Unity.Urp.UrpPhysicalUnits", true)
			.GetMember("ExposureScale", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
			.Select(m => m is PropertyInfo p ? p.GetValue(null) : ((FieldInfo)m).GetValue(null)).Single();

		var scaled = Own(new UrpRoomEnvironmentApplier().AdaptLightmap(lightmap, long.MaxValue));

		Assert.That(scaled.mipmapCount, Is.EqualTo(lightmap.mipmapCount));
		for (var mip = 0; mip < scaled.mipmapCount; mip++) {
			var request = AsyncGPUReadback.Request(scaled, mip, TextureFormat.RGBAFloat);
			request.WaitForCompletion();
			Assert.That(request.hasError, Is.False);
			foreach (var texel in request.GetData<Color>()) {
				Assert.That(texel.r, Is.EqualTo(values[mip] * scale).Within(2).Percent, "mip " + mip);
				Assert.That(texel.g, Is.EqualTo(values[mip] * scale / 2f).Within(2).Percent, "mip " + mip);
			}
		}
	}

	[Test]
	public void TheHeadsetsSettingsAreNotTakenForThePipelines()
	{
		var pipeline = Own(Object.Instantiate(AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset")));
		pipeline.msaaSampleCount = 1;
		pipeline.renderScale = 0.8f;
		var previous = QualitySettings.renderPipeline;
		const BindingFlags hidden = BindingFlags.Static | BindingFlags.NonPublic;
		var states = (IDictionary)typeof(UrpGraphicsApplier).GetField("PipelineStates", hidden).GetValue(null);
		var vrAssets = (IDictionary)typeof(UrpGraphicsApplier).GetField("VrAssets", hidden).GetValue(null);
		try {
			QualitySettings.renderPipeline = pipeline;
			// what the session starts with is written before the first apply
			typeof(UrpGraphicsApplier).GetMethod("SeedVrAsset", hidden).Invoke(null, null);
			pipeline.msaaSampleCount = 4;
			pipeline.renderScale = 1.3f;
			var state = typeof(UrpGraphicsApplier).GetMethod("OriginalState", hidden).Invoke(null, new object[] { pipeline });
			Assert.That(state.GetType().GetField("Msaa").GetValue(state), Is.EqualTo(1));
			Assert.That(state.GetType().GetField("Scale").GetValue(state), Is.EqualTo(0.8f).Within(1e-5f));
		} finally {
			states.Remove(pipeline);
			vrAssets.Remove(pipeline);
			QualitySettings.renderPipeline = previous;
		}
	}

	[Test]
	public void TransparentUnlitMaterialsHaveTheirVariantInBuilds()
	{
		var collection = Resources.Load<ShaderVariantCollection>("Shaders/VpeUrpResolverVariants");
		Assert.That(collection.Contains(new ShaderVariantCollection.ShaderVariant(Shader.Find("Universal Render Pipeline/Unlit"), PassType.Normal,
			"_SURFACE_TYPE_TRANSPARENT", "_TRANSPARENT_RECEIVE_FOG")), Is.True);
	}
}
