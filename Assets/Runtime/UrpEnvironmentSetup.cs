using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using VisualPinball.Engine.Player;
using VisualPinball.Unity.Urp;

// Drives the scene's environment from an HDRI cubemap at runtime, and lets you A/B test several.
//
// Why this exists: URP does NOT build the skybox ambient probe in play mode / builds when "Auto
// Generate" lighting is off and nothing is baked (it falls back to the flat cool ambient color), and
// the skybox-derived SPECULAR reflection doesn't reach metals either. So here we (1) point the skybox
// material's cubemap at the chosen HDRI, (2) set it as the custom reflection so metals reflect it,
// and (3) call DynamicGI.UpdateEnvironment() for the diffuse ambient. All runtime, no baking, so it
// works with tables loaded at runtime.
//
// A/B testing: drop several HDRI cubemaps into 'Hdris', then change 'Index' in the Inspector or press
// the player's Next Environment Map key (bindable, default E) in play mode to switch. Note: switching
// writes to the shared skybox material asset, so whichever HDRI you leave it on persists after you exit play.
//
// The maps are VR's environment rooms too (EnvironmentMaps.RegisterMaps), with the skybox material's exposure and
// rotation, so a room shows a map as bright as the desktop does.
[DisallowMultipleComponent]
[DefaultExecutionOrder(-1000)]
public sealed class UrpEnvironmentSetup : MonoBehaviour
{
	[Tooltip("HDRI cubemaps to A/B test (must be imported with Texture Shape = Cube). Leave empty to use the skybox material's current cubemap.")]
	[SerializeField] private Cubemap[] hdris;

	[Tooltip("Active HDRI: index into the Hdris list above.")]
	[SerializeField] private int index;

	[Tooltip("Skybox material to drive. Defaults to the scene's skybox material (RenderSettings.skybox).")]
	[SerializeField] private Material skyboxMaterial;

	private static readonly int TexId = Shader.PropertyToID("_Tex");
	private static readonly int ExposureId = Shader.PropertyToID("_Exposure");
	private static readonly int RotationId = Shader.PropertyToID("_Rotation");
	private int _lastApplied = -1;
	// the scene's skybox: a room swaps its own in while it's shown
	private Material _sceneSky;

	private void Awake()
	{
		_sceneSky = skyboxMaterial != null ? skyboxMaterial : RenderSettings.skybox;
		Apply();
	}

	private void OnEnable()
	{
		if (hdris != null && hdris.Length > 1) {
			EnvironmentMaps.Register(Next);
		}
		if (hdris != null && hdris.Length > 0) {
			EnvironmentMaps.RegisterMaps(Maps, CurrentMap);
		}
	}

	private void OnDisable()
	{
		EnvironmentMaps.Unregister(Next);
		EnvironmentMaps.UnregisterMaps(Maps);
	}

	// The maps as the scene's skybox shows them. Its exposure is a gamma value of the linear factor a room's sky gets
	// from its stops through URP's reference exposure (UrpRoomEnvironmentApplier), and its rotation turns the other way
	// round than a room's sky. The desktop's environment intensity scales a copy of the material and isn't read here.
	private IReadOnlyList<EnvironmentMap> Maps()
	{
		var exposure = _sceneSky != null && _sceneSky.HasProperty(ExposureId) ? _sceneSky.GetFloat(ExposureId) : 1f;
		var exposureEv = Mathf.Log(Mathf.Max(Mathf.GammaToLinearSpace(exposure), 1e-6f) / UrpPhysicalUnits.ExposureScale, 2f);
		var rotation = _sceneSky != null && _sceneSky.HasProperty(RotationId) ? Mathf.Repeat(-_sceneSky.GetFloat(RotationId), 360f) : 0f;
		var maps = new List<EnvironmentMap>(hdris.Length);
		foreach (var hdri in hdris) {
			if (hdri != null) {
				maps.Add(new EnvironmentMap(hdri.name, hdri, exposureEv, rotation));
			}
		}
		return maps;
	}

	// where the shown map is among those Maps lists, -1 when it's none
	private int CurrentMap()
	{
		if (hdris == null || index < 0 || index >= hdris.Length || hdris[index] == null) {
			return -1;
		}
		var position = 0;
		for (var i = 0; i < index; i++) {
			if (hdris[i] != null) {
				position++;
			}
		}
		return position;
	}

	private void Update()
	{
		// Index changed from the Inspector during play.
		if (index != _lastApplied) {
			Apply();
		}
	}

	private string Next()
	{
		index = (index + 1) % hdris.Length;
		Apply();
		return hdris[index] != null ? hdris[index].name : null;
	}

	private void Apply()
	{
		var sky = skyboxMaterial != null ? skyboxMaterial : RenderSettings.skybox;

		// Swap the skybox cubemap to the selected HDRI (if a list is provided).
		if (hdris != null && hdris.Length > 0) {
			index = Mathf.Clamp(index, 0, hdris.Length - 1);
			var chosen = hdris[index];
			if (chosen != null && sky != null && sky.HasProperty(TexId)) {
				sky.SetTexture(TexId, chosen);
			}
		}

		// Diffuse ambient from the skybox.
		RenderSettings.ambientMode = AmbientMode.Skybox;

		// Specular reflection (what metals reflect) straight from the HDRI cubemap — the
		// skybox-derived reflection doesn't reach metals at runtime, so point it directly.
		var cube = sky != null && sky.HasProperty(TexId) ? sky.GetTexture(TexId) as Cubemap : null;
		if (cube != null) {
			RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
			RenderSettings.customReflectionTexture = cube;
			// the raw cubemap: reflect it as bright as the skybox shows it
			RenderSettings.reflectionIntensity = sky.HasProperty(ExposureId) ? sky.GetFloat(ExposureId) : 1f;
		} else {
			RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
		}

		DynamicGI.UpdateEnvironment();

		_lastApplied = index;
		if (cube != null) {
			Debug.Log($"UrpEnvironmentSetup: HDRI [{index}] = {cube.name}");
		}
	}
}
