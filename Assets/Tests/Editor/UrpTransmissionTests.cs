using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using VisualPinball.Unity;
using VisualPinball.Unity.Urp;
using Object = UnityEngine.Object;

public class UrpTransmissionTests
{
	[TestCase(VpeSurfaceTypes.AlphaTest, true, 1f)]
	[TestCase(VpeSurfaceTypes.Opaque, true, 1f)]
	[TestCase(VpeSurfaceTypes.Opaque, true, 0f)]
	[TestCase(VpeSurfaceTypes.Opaque, false, 1f)]
	[TestCase(VpeSurfaceTypes.AlphaTest, true, 1f, "Low")]
	[TestCase(VpeSurfaceTypes.AlphaTest, true, 1f, "Mobile")]
	public void LampBehindPanelLightsOnlyTransmissiveMaterials(string surface, bool transmission, float mask, string tier = "PC")
	{
		if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) {
			Assert.Ignore("Requires a graphics device.");
		}

		var profile = new VpeMaterialProfile {
			Name = "Panel", Type = VpeMaterialTypes.Lit,
			Lit = new VpeLitProfile {
				SurfaceType = surface, HasTransmission = transmission,
				Hdrp = new VpeHdrpLitHints { MaterialId = transmission ? 5 : 1, TransmissionMask = mask },
			},
		};
		var previous = RenderTexture.active;
		var previousPipeline = QualitySettings.renderPipeline;
		Material material = null;
		RenderTexture target = null;
		Texture2D pixel = null;
		var scene = EditorSceneManager.NewPreviewScene();
		try {
			var pipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>($"Assets/Settings/{tier}_RPAsset.asset");
			Assert.That(pipeline, Is.Not.Null);
			QualitySettings.renderPipeline = pipeline;

			// Isolate geometry and lights while keeping the game camera's normal rendering path.
			var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
			SceneManager.MoveGameObjectToScene(panel, scene);
			var camera = new GameObject("Panel camera").AddComponent<Camera>();
			SceneManager.MoveGameObjectToScene(camera.gameObject, scene);
			camera.scene = scene;
			var lamp = new GameObject("Lamp").AddComponent<Light>();
			SceneManager.MoveGameObjectToScene(lamp.gameObject, scene);
			material = new UrpMaterialResolver().CreateMaterial(profile, null, null);
			target = new RenderTexture(32, 32, 24, RenderTextureFormat.ARGBHalf);
			pixel = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
			panel.GetComponent<Renderer>().sharedMaterial = material;
			camera.transform.position = Vector3.back;
			camera.targetTexture = target;
			camera.clearFlags = CameraClearFlags.SolidColor;
			camera.backgroundColor = Color.black;
			lamp.type = LightType.Point;
			lamp.range = 1f;
			lamp.intensity = 0.25f;
			lamp.transform.position = Vector3.forward * 0.25f;

			float Brightness()
			{
				camera.Render();
				RenderTexture.active = target;
				pixel.ReadPixels(new Rect(16, 16, 1, 1), 0, 0);
				return pixel.GetPixel(0, 0).grayscale;
			}

			lamp.enabled = false;
			var dark = Brightness();
			lamp.enabled = true;
			var backlit = Brightness();
			lamp.transform.position = Vector3.back * 0.25f;
			var front = Brightness();
			Assert.That(front - dark, Is.GreaterThan(0.1f), "Front lighting");
			if (transmission && mask > 0f) {
				Assert.That(backlit - dark, Is.GreaterThan(0.1f), "Back lighting");

				if (tier == "Mobile") {
					// Keep the lamp visible on a second layer while excluding the sampled panel.
					var other = Object.Instantiate(panel, panel.transform, false);
					other.transform.localPosition = Vector3.right * 0.6f;
					other.layer = 1;
					lamp.transform.position = Vector3.forward * 0.25f;
					lamp.cullingMask = 1 << other.layer;
					Assert.That(Brightness(), Is.EqualTo(dark).Within(0.01f), "Excluded Forward layer");
					lamp.cullingMask = 1 << panel.layer;
					Assert.That(Brightness(), Is.EqualTo(backlit).Within(0.01f), "Included Forward layer");
					lamp.cullingMask = ~0;
				} else {
					// An unbaked mask with a white metallic channel must leave plastic dielectric.
					material.SetTexture("_MetallicGlossMap", Texture2D.whiteTexture);
					material.EnableKeyword("_METALLICSPECGLOSSMAP");
					Assert.That(Brightness(), Is.EqualTo(front).Within(0.02f), "Unbaked mask");
					material.DisableKeyword("_METALLICSPECGLOSSMAP");
				}

				// Nine dim lamps should transmit the same light as one at full power, even
				// when the forward renderer's per-object list drops some of them.
				lamp.transform.position = Vector3.forward * 0.25f;
				lamp.intensity /= 9f;
				for (var i = 1; i < 9; i++) {
					Object.Instantiate(lamp, panel.transform, true);
				}
				Assert.That(Brightness(), Is.EqualTo(backlit).Within(0.01f), "All overlapping lamps");

				// Mobile uses forward rendering and intentionally limits direct lights.
				if (tier == "Mobile") {
					var allowed = 1 << panel.layer;
					lamp.cullingMask = allowed;
					foreach (var light in panel.GetComponentsInChildren<Light>()) {
						light.cullingMask = allowed;
					}
					Assert.That(Brightness(), Is.EqualTo(backlit).Within(0.01f), "All nine layer-matched lamps");
				} else {
					foreach (var light in panel.GetComponentsInChildren<Light>()) {
						light.transform.position = Vector3.back * 0.25f;
					}
					lamp.transform.position = Vector3.back * 0.25f;
					Assert.That(Brightness(), Is.EqualTo(front).Within(0.02f), "Deferred front lighting");
				}
			} else {
				Assert.That(backlit, Is.EqualTo(dark).Within(0.01f));
			}
		} finally {
			RenderTexture.active = previous;
			EditorSceneManager.ClosePreviewScene(scene);
			Object.DestroyImmediate(pixel);
			Object.DestroyImmediate(target);
			Object.DestroyImmediate(material);
			QualitySettings.renderPipeline = previousPipeline;
		}
	}

	/// <summary>
	/// The shader only looks at the lamps listed for a point. Each lamp's light has to arrive in full, wherever it is
	/// and however many others there are.
	/// </summary>
	[TestCase("PC")]
	[TestCase("Mobile")]
	public void EveryOneOfManyLampsReachesItsWholePartOfThePanel(string tier)
	{
		if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) {
			Assert.Ignore("Requires a graphics device.");
		}

		const int width = 48;
		const int height = 96;
		// some platforms allow fewer
		var lampCount = Mathf.Min(150, UnityEngine.Rendering.Universal.UniversalRenderPipeline.maxVisibleAdditionalLights);
		var profile = new VpeMaterialProfile {
			Name = "Panel", Type = VpeMaterialTypes.Lit,
			Lit = new VpeLitProfile {
				SurfaceType = VpeSurfaceTypes.Opaque, HasTransmission = true,
				Hdrp = new VpeHdrpLitHints { MaterialId = 5, TransmissionMask = 1f },
			},
		};
		var previous = RenderTexture.active;
		var previousPipeline = QualitySettings.renderPipeline;
		Material material = null;
		RenderTexture target = null;
		Texture2D picture = null;
		var scene = EditorSceneManager.NewPreviewScene();
		try {
			var pipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>($"Assets/Settings/{tier}_RPAsset.asset");
			Assert.That(pipeline, Is.Not.Null);
			QualitySettings.renderPipeline = pipeline;
			material = new UrpMaterialResolver().CreateMaterial(profile, null, null);
			target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBFloat);
			picture = new Texture2D(width, height, TextureFormat.RGBAFloat, false, true);

			// a panel the size of a playfield, seen from above and lit from below
			var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
			SceneManager.MoveGameObjectToScene(panel, scene);
			panel.transform.SetPositionAndRotation(new Vector3(0.3f, 0f, -0.2f), Quaternion.Euler(90f, 0f, 0f));
			panel.transform.localScale = new Vector3(0.5f, 1f, 1f);
			panel.GetComponent<Renderer>().sharedMaterial = material;
			var camera = new GameObject("Panel camera").AddComponent<Camera>();
			SceneManager.MoveGameObjectToScene(camera.gameObject, scene);
			camera.scene = scene;
			camera.transform.SetPositionAndRotation(panel.transform.position + Vector3.up, panel.transform.rotation);
			camera.orthographic = true;
			camera.orthographicSize = 0.5f;
			camera.targetTexture = target;
			camera.clearFlags = CameraClearFlags.SolidColor;
			camera.backgroundColor = Color.black;

			var random = new System.Random(7);
			float Between(float from, float to) => Mathf.Lerp(from, to, (float)random.NextDouble());
			var lamps = new Light[lampCount];
			for (var i = 0; i < lampCount; i++) {
				var lamp = lamps[i] = new GameObject("Lamp " + i).AddComponent<Light>();
				SceneManager.MoveGameObjectToScene(lamp.gameObject, scene);
				lamp.type = i % 3 == 0 ? LightType.Spot : LightType.Point;
				lamp.spotAngle = Between(40f, 120f);
				lamp.range = i % 50 == 1 ? 5f : i % 50 == 2 ? 0.005f : Between(0.05f, 0.3f); // some reach all over, as a room's do, or hardly at all
				lamp.intensity = 0.02f;
				lamp.transform.SetPositionAndRotation(
					panel.transform.position + new Vector3(Between(-0.35f, 0.35f), Between(-0.1f, -0.01f), Between(-0.6f, 0.6f)),
					Quaternion.Euler(Between(-120f, -60f), Between(0f, 360f), 0f));
			}

			Color[] Picture()
			{
				camera.Render();
				RenderTexture.active = target;
				picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
				return picture.GetPixels();
			}
			void Enable(System.Predicate<int> which)
			{
				for (var i = 0; i < lampCount; i++) {
					lamps[i].enabled = which(i);
				}
			}

			Enable(_ => false);
			var dark = Picture();
			Enable(_ => true);
			var all = Picture();
			var sum = new float[dark.Length];
			for (var i = 0; i < lampCount; i++) {
				var only = i;
				Enable(lamp => lamp == only);
				var alone = Picture();
				for (var p = 0; p < sum.Length; p++) {
					sum[p] += alone[p].g - dark[p].g;
				}
			}
			var lit = 0;
			for (var p = 0; p < sum.Length; p++) {
				lit += sum[p] > 0.01f ? 1 : 0;
				Assert.That(all[p].g - dark[p].g, Is.EqualTo(sum[p]).Within(0.002f + 0.01f * sum[p]), $"Pixel {p % width}, {p / width}");
			}
			Assert.That(lit, Is.GreaterThan(sum.Length / 2), "Lit pixels");
		} finally {
			RenderTexture.active = previous;
			EditorSceneManager.ClosePreviewScene(scene);
			Object.DestroyImmediate(picture);
			Object.DestroyImmediate(target);
			Object.DestroyImmediate(material);
			QualitySettings.renderPipeline = previousPipeline;
		}
	}
}
