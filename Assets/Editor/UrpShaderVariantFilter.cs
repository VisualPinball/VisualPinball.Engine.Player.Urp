// Visual Pinball Engine - URP Player
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VisualPinball.Engine.Player.Editor;

namespace VisualPinball.Engine.Player.Urp.Editor
{
	/// <summary>
	/// The variants the URP player draws with. The VR level is the only one that draws both eyes at once and rooms. Its
	/// renderer sorts the lights into clusters and has no G-buffer and no screen space reflections.
	/// </summary>
	public sealed class UrpShaderVariantFilter : ShaderVariantFilter
	{
		private const string VrQualityLevel = "VR";
		private const string LitShader = "Universal Render Pipeline/Lit";
		private const string GBufferPass = "GBuffer";

		private static readonly ShaderKeyword LightsInClusters = new("_CLUSTER_LIGHT_LOOP");
		private static readonly ShaderKeyword LightsPerObject = new("_ADDITIONAL_LIGHTS");
		private static readonly ShaderKeyword ScreenSpaceReflection = new("_SCREEN_SPACE_REFLECTION");

		private readonly bool _applies;
		private readonly bool _desktopHasClusters;

		public UrpShaderVariantFilter()
		{
			var level = Array.IndexOf(QualitySettings.names, VrQualityLevel);
			if (level < 0 || QualitySettings.GetRenderPipelineAssetAt(level) is not UniversalRenderPipelineAsset asset) {
				return;
			}
			// another renderer needs other variants: then all stay
			var renderers = asset.rendererDataList.ToArray();
			_applies = renderers.Length > 0 && renderers.All(r => r is UniversalRendererData { renderingMode: RenderingMode.ForwardPlus }
				&& !r.rendererFeatures.Any(f => f is ScreenSpaceReflectionRendererFeature));
			_desktopHasClusters = Enumerable.Range(0, QualitySettings.names.Length).Where(i => i != level)
				.Select(QualitySettings.GetRenderPipelineAssetAt).Append(GraphicsSettings.defaultRenderPipeline).OfType<UniversalRenderPipelineAsset>()
				.Any(a => a.rendererDataList.ToArray().Any(r => r is UniversalRendererData { renderingMode: RenderingMode.ForwardPlus or RenderingMode.DeferredPlus }));
		}

		protected override bool Applies => _applies;

		// Other materials can be in a room, too: unlit ones take no baked light anyway, and what a translucent or projected
		// one needs isn't in the build with lightmaps, as in the HDRP player.
		protected override bool IsRoomMaterial(Shader shader, Func<ShaderKeyword, bool> isOn) => shader.name == LitShader;

		protected override bool IsVrOnly(Func<ShaderKeyword, bool> isOn) => !_desktopHasClusters && isOn(LightsInClusters);

		protected override bool CanDraw(string pass, Func<ShaderKeyword, bool> isOn, bool vrOnly)
			=> !vrOnly || pass != GBufferPass && !isOn(LightsPerObject) && !isOn(ScreenSpaceReflection);
	}
}
