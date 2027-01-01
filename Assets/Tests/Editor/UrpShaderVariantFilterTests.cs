// Visual Pinball Engine - URP Player
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>A build has the shader variants that some quality level draws with, and no others.</summary>
public sealed class UrpShaderVariantFilterTests
{
	// the filter is in the project's predefined editor assembly, which a test assembly can't reference
	private static readonly Type Filter = Type.GetType("VisualPinball.Engine.Player.Urp.Editor.UrpShaderVariantFilter, Assembly-CSharp-Editor", true);

	[Test]
	public void AppliesToThisProject()
	{
		var applies = Filter.GetProperty("Applies", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
		Assert.That(applies.GetValue(Activator.CreateInstance(Filter)), Is.True, "the VR level's renderer no longer matches the filter's rules");
	}

	[TestCase("ForwardLit", "", ExpectedResult = true)]
	[TestCase("ForwardLit", "_ADDITIONAL_LIGHTS _SCREEN_SPACE_REFLECTION", ExpectedResult = true, TestName = "a transparent part on a monitor")]
	[TestCase("GBuffer", "_NORMALMAP", ExpectedResult = true, TestName = "a solid part on a monitor")]
	[TestCase("ForwardLit", "_CLUSTER_LIGHT_LOOP STEREO_INSTANCING_ON", ExpectedResult = true, TestName = "a part in VR")]
	[TestCase("ForwardLit", "_CLUSTER_LIGHT_LOOP STEREO_INSTANCING_ON LIGHTMAP_ON DIRLIGHTMAP_COMBINED", ExpectedResult = true, TestName = "a room in VR")]
	[TestCase("ForwardLit", "_CLUSTER_LIGHT_LOOP LIGHTMAP_ON", ExpectedResult = true, TestName = "a room on a monitor, for the room check")]
	[TestCase("ForwardLit", "_ADDITIONAL_LIGHTS LIGHTMAP_ON", ExpectedResult = false, TestName = "a room with the monitor's lights")]
	[TestCase("ForwardLit", "_ADDITIONAL_LIGHTS STEREO_INSTANCING_ON", ExpectedResult = false, TestName = "the monitor's lights in VR")]
	[TestCase("ForwardLit", "_SCREEN_SPACE_REFLECTION STEREO_INSTANCING_ON", ExpectedResult = false, TestName = "screen space reflections in VR")]
	[TestCase("GBuffer", "STEREO_INSTANCING_ON", ExpectedResult = false, TestName = "a G-buffer in VR")]
	[TestCase("ForwardLit", "LOD_FADE_CROSSFADE", ExpectedResult = false)]
	public bool KeepsWhatAQualityLevelDraws(string pass, string keywords) => Keeps("Universal Render Pipeline/Lit", pass, keywords);

	[TestCase("_ADDITIONAL_LIGHTS", ExpectedResult = true)]
	[TestCase("_CLUSTER_LIGHT_LOOP", ExpectedResult = false)]
	[TestCase("STEREO_INSTANCING_ON", ExpectedResult = false)]
	[TestCase("LIGHTMAP_ON", ExpectedResult = false)]
	public bool KeepsWhatAMonitorDrawsWhereVrDoesNotRun(string keywords) => Keeps("Universal Render Pipeline/Lit", "ForwardLit", keywords, false);

	[Test]
	public void OtherShadersHaveNoLightmaps()
	{
		Assert.That(Keeps("Universal Render Pipeline/Simple Lit", "ForwardLit", "_CLUSTER_LIGHT_LOOP LIGHTMAP_ON"), Is.False);
		Assert.That(Keeps("Universal Render Pipeline/Simple Lit", "ForwardLit", "_CLUSTER_LIGHT_LOOP STEREO_INSTANCING_ON"), Is.True);
	}

	private static bool Keeps(string shader, string pass, string keywords, bool runsVr = true)
	{
		var names = keywords.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		var filter = Activator.CreateInstance(Filter);
		return (bool)Filter.GetMethod("Keeps").Invoke(filter, new object[] { Shader.Find(shader), pass, (Func<ShaderKeyword, bool>)(k => names.Contains(k.name)), runsVr });
	}
}
