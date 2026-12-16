using System.IO;
using System.Linq;
using SkyForge.Building;
using SkyForge.Core;
using SkyForge.Missions;
using SkyForge.Networking;
using SkyForge.Parts;
using SkyForge.UI;
using SkyForge.VehiclePhysics;
using SkyForge.Vehicles;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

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
        private const string WaterMaterialPath = "Assets/_Game/Materials/M_Water.mat";
        private const string PoolMaterialPath = "Assets/_Game/Materials/M_PoolWall.mat";
        private const string GroundMeshPath = "Assets/_Game/Materials/Ground.asset";
        private const string CourseRoadMaterialPath = "Assets/_Game/Materials/M_CourseRoad.mat";
        private const string SpikeMaterialPath = "Assets/_Game/Materials/M_Spike.mat";
        private const string FinishMaterialPath = "Assets/_Game/Materials/M_Finish.mat";

        // The lake: a 100 x 100 m hole in the ground north of the build zone, 8 m deep,
        // with a ramp from the build-zone side down to the lake floor.
        private static readonly Rect LakeArea = new Rect(-50f, 70f, 100f, 100f); // x, z, width, depth
        private const float LakeFloor = -8f;
        private const float WaterSurface = -0.6f;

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
            // Ground UVs are in world units (see CreateGroundMesh), so one tile = one metre.
            Material groundMat = CreateOrUpdateMaterial(GroundMaterialPath, grid,
                new Color(0.78f, 0.80f, 0.76f), 1f);
            Material zoneMat = CreateOrUpdateMaterial(BuildZoneMaterialPath, grid,
                new Color(0.55f, 0.75f, 0.95f), BuildZoneSize);

            PartAssetsBuilder.EnsureAll();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Load the catalog only now: opening a new scene can unload assets that were just created,
            // which would leave an earlier reference pointing at nothing.
            var catalog = AssetDatabase.LoadAssetAtPath<PartCatalog>(PartAssetsBuilder.CatalogPath);

            SetupLighting();
            CreateGround(groundMat);
            CreateLake();
            BuildZone zone = CreateBuildZone(zoneMat);
            Camera camera = CreateCamera();
            CreateBuildSystem(catalog, zone, camera);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);

            // A NetworkObject placed in a scene gets its network id from the scene file, which didn't exist
            // until the save above. Opening the saved scene lets Netcode work the id out; then save again.
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"SkyForge: created {ScenePath}. Press Play to start building.");
        }

        /// <summary>
        /// Build mode objects: the parts container (BuildView), the controller + ghost, the vehicle spawner,
        /// the Build/Drive mode switch, and the HUD.
        /// All references are wired up here so nothing needs dragging in the Inspector.
        /// </summary>
        private static void CreateBuildSystem(PartCatalog catalog, BuildZone zone, Camera camera)
        {
            var controls = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
            var touch = camera.GetComponent<TouchGestures>();

            var viewObject = new GameObject("Build");
            var view = viewObject.AddComponent<BuildView>();
            SetReferences(view, ("catalog", catalog));
            var balance = viewObject.AddComponent<BalanceMarkers>();
            SetReferences(balance,
                ("massMaterial", AssetDatabase.LoadAssetAtPath<Material>(PartAssetsBuilder.MassMarkerMaterialPath)),
                ("liftMaterial", AssetDatabase.LoadAssetAtPath<Material>(PartAssetsBuilder.LiftMarkerMaterialPath)));

            var builderObject = new GameObject("BuildController");
            var ghost = builderObject.AddComponent<GhostPreview>();
            SetReferences(ghost, ("ghostMaterial", AssetDatabase.LoadAssetAtPath<Material>(PartAssetsBuilder.GhostMaterialPath)));
            var controller = builderObject.AddComponent<BuildController>();
            SetReferences(controller,
                ("controls", controls), ("catalog", catalog), ("zone", zone),
                ("view", view), ("ghost", ghost), ("viewCamera", camera), ("touch", touch));

            // Drive mode: turns the build into vehicles and switches between the two modes.
            var spawnerObject = new GameObject("Vehicles");
            var spawner = spawnerObject.AddComponent<VehicleSpawner>();
            SetReferences(spawner, ("controls", controls));

            var modesObject = new GameObject("GameMode");
            var modes = modesObject.AddComponent<GameModeController>();
            SetReferences(modes,
                ("controls", controls), ("buildController", controller), ("buildView", view),
                ("spawner", spawner), ("orbitCamera", camera.GetComponent<OrbitCamera>()));

            // Co-op: the network itself (Netcode + Unity Transport), starting / joining games,
            // and the build sync. The sync is a NetworkObject placed in the scene, so it exists on every player.
            var networkObject = new GameObject("Network");
            var networkManager = networkObject.AddComponent<NetworkManager>();
            var transport = networkObject.AddComponent<UnityTransport>();
            networkManager.NetworkConfig ??= new NetworkConfig();
            networkManager.NetworkConfig.NetworkTransport = transport;
            var session = networkObject.AddComponent<MultiplayerSession>();
            SetReferences(session, ("networkManager", networkManager));

            var syncObject = new GameObject("BuildSync");
            syncObject.AddComponent<NetworkObject>();
            var sync = syncObject.AddComponent<NetworkBuildSync>();
            SetReferences(sync, ("controller", controller));
            var driveSync = syncObject.AddComponent<NetworkDriveSync>();
            SetReferences(driveSync, ("modes", modes));

            // Missions: builds a mission's course when it starts and watches for the finish / spikes / falls.
            var missionsObject = new GameObject("Missions");
            var missions = missionsObject.AddComponent<MissionRunner>();
            SetReferences(missions,
                ("modes", modes),
                ("roadMaterial", CreateOrUpdatePlainMaterial(CourseRoadMaterialPath, new Color(0.46f, 0.47f, 0.5f))),
                ("wallMaterial", AssetDatabase.LoadAssetAtPath<Material>(PoolMaterialPath)),
                ("spikeMaterial", CreateOrUpdatePlainMaterial(SpikeMaterialPath, new Color(0.78f, 0.14f, 0.1f))),
                ("finishMaterial", CreateOrUpdatePlainMaterial(FinishMaterialPath, new Color(1f, 0.78f, 0.18f))));

            var hudObject = new GameObject("BuildHUD");
            var document = hudObject.AddComponent<UIDocument>();
            document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PartAssetsBuilder.PanelSettingsPath);
            var hud = hudObject.AddComponent<BuildHud>();
            SetReferences(hud,
                ("controller", controller),
                ("modes", modes),
                ("balance", balance),
                ("session", session),
                ("sync", sync),
                ("touch", touch),
                ("orbitCamera", camera.GetComponent<OrbitCamera>()),
                ("missions", missions),
                ("styleSheet", AssetDatabase.LoadAssetAtPath<StyleSheet>(PartAssetsBuilder.HudStylePath)));
        }

        /// <summary>Sets private [SerializeField] object references through Unity's serialization API.</summary>
        private static void SetReferences(Object target, params (string field, Object value)[] references)
        {
            var serialized = new SerializedObject(target);
            foreach (var (field, value) in references)
            {
                SerializedProperty property = serialized.FindProperty(field);
                if (property == null)
                {
                    Debug.LogError($"SkyForge: {target.GetType().Name} has no field '{field}'.");
                    continue;
                }
                if (value == null) Debug.LogError($"SkyForge: missing asset for {target.GetType().Name}.{field}.");
                property.objectReferenceValue = value;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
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

        /// <summary>
        /// The ground is one flat mesh, 1000 x 1000 m, with a rectangular hole where the lake is.
        /// It is built from four rectangles around the hole, and its UVs are the world X/Z position,
        /// so the grid texture shows exactly one tile per metre (one build cell) everywhere.
        /// </summary>
        private static void CreateGround(Material material)
        {
            var ground = new GameObject("Ground");
            Mesh mesh = CreateGroundMesh();
            ground.AddComponent<MeshFilter>().sharedMesh = mesh;
            ground.AddComponent<MeshRenderer>().sharedMaterial = material;
            ground.AddComponent<MeshCollider>().sharedMesh = mesh;
            ground.isStatic = true;
        }

        private static Mesh CreateGroundMesh()
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(GroundMeshPath);
            if (mesh == null)
            {
                mesh = new Mesh { name = "Ground" };
                AssetDatabase.CreateAsset(mesh, GroundMeshPath);
            }
            mesh.Clear();

            float h = GroundSize / 2f;
            Rect lake = LakeArea;
            // (minX, minZ, maxX, maxZ) of the four pieces around the hole.
            var pieces = new[]
            {
                new Vector4(-h, -h, h, lake.yMin),            // south of the lake (the build zone is here)
                new Vector4(-h, lake.yMax, h, h),             // north
                new Vector4(-h, lake.yMin, lake.xMin, lake.yMax), // west
                new Vector4(lake.xMax, lake.yMin, h, lake.yMax),  // east
            };

            var vertices = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var triangles = new System.Collections.Generic.List<int>();
            // Physics prefers small triangles, so each piece is cut into tiles of at most 100 m.
            const float maxTile = 100f;
            foreach (Vector4 p in pieces)
            {
                int tilesX = Mathf.CeilToInt((p.z - p.x) / maxTile);
                int tilesZ = Mathf.CeilToInt((p.w - p.y) / maxTile);
                for (int tx = 0; tx < tilesX; tx++)
                for (int tz = 0; tz < tilesZ; tz++)
                {
                    float x0 = Mathf.Lerp(p.x, p.z, (float)tx / tilesX), x1 = Mathf.Lerp(p.x, p.z, (float)(tx + 1) / tilesX);
                    float z0 = Mathf.Lerp(p.y, p.w, (float)tz / tilesZ), z1 = Mathf.Lerp(p.y, p.w, (float)(tz + 1) / tilesZ);
                    int i = vertices.Count;
                    vertices.Add(new Vector3(x0, 0f, z0));
                    vertices.Add(new Vector3(x0, 0f, z1));
                    vertices.Add(new Vector3(x1, 0f, z1));
                    vertices.Add(new Vector3(x1, 0f, z0));
                    foreach (Vector3 v in vertices.GetRange(i, 4)) uvs.Add(new Vector2(v.x, v.z));
                    triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 }); // clockwise from above = facing up
                }
            }

            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>Lake floor, walls, a ramp in from the south, and the water itself.</summary>
        private static void CreateLake()
        {
            Rect lake = LakeArea;
            float depth = -LakeFloor;
            Material wallMaterial = CreateOrUpdatePlainMaterial(PoolMaterialPath, new Color(0.72f, 0.66f, 0.52f));
            var root = new GameObject("Lake");

            Vector3 centre = new Vector3(lake.center.x, 0f, lake.center.y);
            AddBox(root, "Floor", wallMaterial, centre + Vector3.up * (LakeFloor - 0.5f), new Vector3(lake.width, 1f, lake.height));
            AddBox(root, "WallSouth", wallMaterial, new Vector3(centre.x, LakeFloor / 2f, lake.yMin - 0.5f), new Vector3(lake.width + 2f, depth, 1f));
            AddBox(root, "WallNorth", wallMaterial, new Vector3(centre.x, LakeFloor / 2f, lake.yMax + 0.5f), new Vector3(lake.width + 2f, depth, 1f));
            AddBox(root, "WallWest", wallMaterial, new Vector3(lake.xMin - 0.5f, LakeFloor / 2f, centre.z), new Vector3(1f, depth, lake.height));
            AddBox(root, "WallEast", wallMaterial, new Vector3(lake.xMax + 0.5f, LakeFloor / 2f, centre.z), new Vector3(1f, depth, lake.height));

            // Ramp: from the lake's south edge (ground level) down to the floor, 20 m further north.
            const float rampRun = 20f, rampWidth = 12f;
            float angle = Mathf.Atan2(depth, rampRun) * Mathf.Rad2Deg;
            float length = Mathf.Sqrt(rampRun * rampRun + depth * depth);
            Quaternion tilt = Quaternion.Euler(angle, 0f, 0f); // positive X rotation tips the far (+Z) end down
            Vector3 middleOfTop = new Vector3(centre.x, LakeFloor / 2f, lake.yMin + rampRun / 2f);
            GameObject ramp = AddBox(root, "Ramp", wallMaterial, middleOfTop - tilt * Vector3.up * 0.5f, new Vector3(rampWidth, 1f, length));
            ramp.transform.rotation = tilt;

            // Water: a see-through surface plus the WaterVolume that makes things float.
            GameObject water = GameObject.CreatePrimitive(PrimitiveType.Quad);
            water.name = "Water";
            Object.DestroyImmediate(water.GetComponent<Collider>()); // you sink in; buoyancy pushes you up
            water.transform.SetParent(root.transform, false);
            water.transform.SetPositionAndRotation(new Vector3(centre.x, WaterSurface, centre.z), Quaternion.Euler(90f, 0f, 0f));
            water.transform.localScale = new Vector3(lake.width, lake.height, 1f);
            var renderer = water.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = CreateOrUpdateWaterMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            water.AddComponent<WaterVolume>().Configure(new Vector2(lake.width, lake.height), depth + WaterSurface + 0.5f);
        }

        private static GameObject AddBox(GameObject parent, string name, Material material, Vector3 position, Vector3 size)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent.transform, false);
            box.transform.position = position;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            box.isStatic = true;
            return box;
        }

        private static Material CreateOrUpdatePlainMaterial(string path, Color color)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.1f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material CreateOrUpdateWaterMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(WaterMaterialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, WaterMaterialPath);
            }
            PartAssetsBuilder.MakeTransparent(material);
            material.SetColor("_BaseColor", new Color(0.18f, 0.45f, 0.62f, 0.72f));
            material.SetFloat("_Smoothness", 0.92f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static BuildZone CreateBuildZone(Material material)
        {
            // The BuildZone object defines the buildable cells; its child is the tinted floor you see.
            var zoneObject = new GameObject("BuildZone");
            var zone = zoneObject.AddComponent<BuildZone>();

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            floor.name = "ZoneFloor";
            Object.DestroyImmediate(floor.GetComponent<Collider>()); // the ground handles clicks
            floor.transform.SetParent(zoneObject.transform, false);
            floor.transform.SetLocalPositionAndRotation(new Vector3(0f, 0.02f, 0f), Quaternion.Euler(90f, 0f, 0f));
            floor.transform.localScale = new Vector3(BuildZoneSize, BuildZoneSize, 1f);
            var renderer = floor.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            floor.isStatic = true;
            return zone;
        }

        private static Camera CreateCamera()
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
            // Finger gestures (phones and tablets), read by the camera, the build tools and the HUD.
            var touch = cameraObject.AddComponent<TouchGestures>();
            var controls = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
            if (controls == null)
            {
                Debug.LogError($"SkyForge: couldn't find {ControlsPath}. Assign it on the camera by hand.");
                return camera;
            }

            SetReferences(orbit, ("controls", controls), ("touch", touch));
            return camera;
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
