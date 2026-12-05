using System.IO;
using System.Linq;
using SkyForge.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SkyForge.EditorTools
{
    /// <summary>
    /// Menu: SkyForge > Create Test Scene.
    /// Builds Assets/_Game/Scenes/TestScene.unity from code (ground, build zone, sun, sky, camera)
    /// so the scene can be recreated at any time with one click.
    /// </summary>
    public static class TestSceneBuilder
    {
        private const string ScenePath = "Assets/_Game/Scenes/TestScene.unity";
        private const string GridTexturePath = "Assets/_Game/Textures/T_Grid.png";
        private const string GroundMaterialPath = "Assets/_Game/Materials/M_Ground.mat";
        private const string BuildZoneMaterialPath = "Assets/_Game/Materials/M_BuildZone.mat";
        private const string ControlsPath = "Assets/_Game/Input/SkyForgeControls.inputactions";

        private const string SkyMaterialPath = "Assets/_Game/Materials/M_Sky.mat";

        // Sky haze colour, shared by the fog and the lower half of the skybox so the
        // distant ground fades seamlessly into the horizon.
        private static readonly Color HorizonColor = new Color(0.74f, 0.80f, 0.86f);

        private const float GroundSize = 1000f;  // world units (1 unit = 1 build cell); big enough that fog hides the edge
        private const float BuildZoneSize = 32f; // the square area players will build in

        [MenuItem("SkyForge/Create Test Scene")]
        public static void CreateTestScene()
        {
            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Create Test Scene",
                    "TestScene already exists. Replace it with a freshly generated one?", "Replace", "Cancel"))
            {
                return;
            }

            // Give the user a chance to save whatever scene is currently open.
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Texture2D grid = CreateOrLoadGridTexture();
            Material groundMat = CreateOrUpdateMaterial(GroundMaterialPath, grid,
                new Color(0.78f, 0.80f, 0.76f), GroundSize);
            Material zoneMat = CreateOrUpdateMaterial(BuildZoneMaterialPath, grid,
                new Color(0.55f, 0.75f, 0.95f), BuildZoneSize);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            SetupLighting();
            CreateGround(groundMat);
            CreateBuildZone(zoneMat);
            CreateCamera();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);
            Debug.Log($"SkyForge: created {ScenePath}. Press Play to try the orbit camera.");
        }

        // ---------- Scene objects ----------

        private static void SetupLighting()
        {
            var sunObject = new GameObject("Sun");
            var sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.Soft;
            sunObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            RenderSettings.sun = sun;
            RenderSettings.skybox = CreateOrUpdateSkyMaterial();

            // "Trilight" ambient = three fixed colours (sky / horizon / ground).
            // It needs no light baking, which keeps iteration fast and works the same on mobile.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.70f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.50f, 0.53f, 0.56f);
            RenderSettings.ambientGroundColor = new Color(0.28f, 0.27f, 0.25f);

            // Light distance fog hides the edge of the ground plane.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = HorizonColor;
            RenderSettings.fogStartDistance = 150f;
            RenderSettings.fogEndDistance = 450f;
        }

        private static void CreateGround(Material material)
        {
            // Unity's plane is 10x10 units, so scale it up to GroundSize.
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(GroundSize / 10f, 1f, GroundSize / 10f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = material;
            ground.isStatic = true;
        }

        private static void CreateBuildZone(Material material)
        {
            // A flat tinted square marking where building is allowed.
            // Visual only for now; Milestone 2 adds the real BuildZone logic.
            GameObject zone = GameObject.CreatePrimitive(PrimitiveType.Quad);
            zone.name = "BuildZone";
            Object.DestroyImmediate(zone.GetComponent<Collider>()); // the ground handles clicks
            zone.transform.SetPositionAndRotation(new Vector3(0f, 0.02f, 0f), Quaternion.Euler(90f, 0f, 0f));
            zone.transform.localScale = new Vector3(BuildZoneSize, BuildZoneSize, 1f);
            var renderer = zone.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            zone.isStatic = true;
        }

        private static void CreateCamera()
        {
            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraObject.AddComponent<Camera>();
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 600f;
            cameraObject.AddComponent<AudioListener>();

            // Place it roughly where OrbitCamera will put it, so the Game view looks right before Play.
            Quaternion rotation = Quaternion.Euler(35f, 45f, 0f);
            cameraObject.transform.SetPositionAndRotation(rotation * Vector3.back * 40f, rotation);

            var orbit = cameraObject.AddComponent<OrbitCamera>();
            var controls = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
            if (controls == null)
            {
                Debug.LogError($"SkyForge: couldn't find {ControlsPath}. Assign it on the camera by hand.");
                return;
            }

            // 'controls' is a private [SerializeField], so set it through Unity's serialization API.
            var serialized = new SerializedObject(orbit);
            serialized.FindProperty("controls").objectReferenceValue = controls;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------- Assets ----------

        /// <summary>Generates a 1-cell grid tile: light square with a thin darker border.</summary>
        private static Texture2D CreateOrLoadGridTexture()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(GridTexturePath);
            if (existing != null) return existing;

            const int size = 128;
            const int lineWidth = 2; // pixels on each edge; neighbouring tiles make it 4 px wide
            var fill = new Color32(235, 235, 235, 255);
            var line = new Color32(150, 150, 150, 255);

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool onEdge = x < lineWidth || y < lineWidth || x >= size - lineWidth || y >= size - lineWidth;
                pixels[y * size + x] = onEdge ? line : fill;
            }
            texture.SetPixels32(pixels);
            texture.Apply();

            File.WriteAllBytes(GridTexturePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(GridTexturePath);

            // Repeat + mipmaps + anisotropic filtering keep the grid clean at grazing angles.
            var importer = (TextureImporter)AssetImporter.GetAtPath(GridTexturePath);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
            importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Texture2D>(GridTexturePath);
        }

        private static Material CreateOrUpdateMaterial(string path, Texture2D texture, Color tint, float tiling)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                material = new Material(lit);
                AssetDatabase.CreateAsset(material, path);
            }

            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", new Vector2(tiling, tiling)); // one tile per world unit
            material.SetColor("_BaseColor", tint);
            material.SetFloat("_Smoothness", 0.15f);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
            return material;
        }

        /// <summary>Procedural sky whose below-horizon colour matches the fog.</summary>
        private static Material CreateOrUpdateSkyMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(SkyMaterialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Skybox/Procedural"));
                AssetDatabase.CreateAsset(material, SkyMaterialPath);
            }

            material.SetColor("_SkyTint", new Color(0.45f, 0.62f, 0.85f));
            material.SetColor("_GroundColor", HorizonColor);
            material.SetFloat("_AtmosphereThickness", 0.9f);
            material.SetFloat("_Exposure", 1.25f);
            material.SetFloat("_SunSize", 0.035f);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
            return material;
        }

        private static void AddSceneToBuildSettings(string path)
        {
            // Put the test scene first so it's the one that loads in a build.
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != path).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
