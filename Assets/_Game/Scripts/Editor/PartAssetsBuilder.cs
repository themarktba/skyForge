using System.IO;
using SkyForge.Building;
using SkyForge.Parts;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace SkyForge.EditorTools
{
    /// <summary>
    /// Menu: SkyForge > Create Part Assets.
    /// Generates (or updates) the starter part assets: materials, the wedge mesh, part prefabs,
    /// PartDefinitions, the PartCatalog and the UI PanelSettings. Safe to run again: existing assets
    /// are updated in place, so references to them keep working.
    /// </summary>
    public static class PartAssetsBuilder
    {
        public const string PartMaterialPath = "Assets/_Game/Materials/M_Part.mat";
        public const string GhostMaterialPath = "Assets/_Game/Materials/M_Ghost.mat";
        public const string TreadMaterialPath = "Assets/_Game/Materials/M_TyreTread.mat";
        public const string RubberMaterialPath = "Assets/_Game/Materials/M_Rubber.mat";
        public const string MetalMaterialPath = "Assets/_Game/Materials/M_Metal.mat";
        public const string FlameMaterialPath = "Assets/_Game/Materials/M_Flame.mat";
        public const string MassMarkerMaterialPath = "Assets/_Game/Materials/M_MarkerMass.mat";
        public const string LiftMarkerMaterialPath = "Assets/_Game/Materials/M_MarkerLift.mat";
        private const string MarkerShaderPath = "Assets/_Game/Shaders/Marker.shader";
        private const string TreadTexturePath = "Assets/_Game/Textures/T_TyreTread.png";
        public const string CatalogPath = "Assets/_Game/Parts/PartCatalog.asset";
        public const string PanelSettingsPath = "Assets/_Game/UI/HudPanelSettings.asset";
        public const string ThemePath = "Assets/_Game/UI/SkyForgeTheme.tss";
        public const string HudStylePath = "Assets/_Game/UI/BuildHud.uss";

        private const string MeshFolder = "Assets/_Game/Parts/Meshes";
        private const string PrefabFolder = "Assets/_Game/Parts/Prefabs";
        private const string DefinitionFolder = "Assets/_Game/Parts";

        [MenuItem("SkyForge/Create Part Assets")]
        public static void CreateFromMenu()
        {
            EnsureAll();
            Debug.Log("SkyForge: part assets are up to date.");
        }

        /// <summary>Creates anything missing and returns the catalog.</summary>
        public static PartCatalog EnsureAll()
        {
            EnsureFolder(MeshFolder);
            EnsureFolder(PrefabFolder);
            EnsureFolder("Assets/_Game/UI");

            Material partMaterial = EnsurePartMaterial();
            EnsureGhostMaterial();
            EnsureMarkerMaterials();
            EnsurePanelSettings();

            GameObject blockPrefab = CreateBlockPrefab(partMaterial);
            GameObject wedgePrefab = CreateWedgePrefab(partMaterial, EnsureWedgeMesh());
            GameObject seatPrefab = CreateSeatPrefab(partMaterial);
            GameObject wheelPrefab = CreateWheelPrefab(partMaterial, EnsureTyreMaterials(), EnsureTyreMesh());

            PartDefinition block = EnsureDefinition("P_Block", "block", "Block", PartCategory.Structure, blockPrefab, 10f);
            PartDefinition wedge = EnsureDefinition("P_Wedge", "wedge", "Wedge", PartCategory.Structure, wedgePrefab, 5f);
            PartDefinition seat = EnsureDefinition("P_Seat", "seat", "Seat", PartCategory.Control, seatPrefab, 15f,
                function: PartFunction.Seat);
            PartDefinition wheel = EnsureDefinition("P_Wheel", "wheel", "Wheel", PartCategory.Movement, wheelPrefab, 10f,
                powered: true, function: PartFunction.Wheel);
            wheel.SetControls(
                new[]
                {
                    PartSettingDefinition.Toggle("steer", "Steering", true),
                    PartSettingDefinition.Toggle("invert", "Reverse steering", false),
                    PartSettingDefinition.Toggle("drive", "Motor", true),
                },
                new PartKeyDefinition[0]);
            EditorUtility.SetDirty(wheel);

            Material metal = EnsureMetalMaterial();
            GameObject thrusterPrefab = CreateThrusterPrefab(partMaterial, metal, EnsureFlameMaterial());
            GameObject hingePrefab = CreateHingePrefab(partMaterial, metal);
            GameObject motorPrefab = CreateMotorPrefab(partMaterial, metal);

            PartDefinition thruster = EnsureDefinition("P_Thruster", "thruster", "Thruster", PartCategory.Movement, thrusterPrefab, 8f,
                powered: true, function: PartFunction.Thruster);
            thruster.SetControls(
                new[] { new PartSettingDefinition("power", "Power", 1200f, 100f, 6000f, 100f, " N") },
                new[] { new PartKeyDefinition("thrust", "Thrust", "<Keyboard>/leftShift") });

            PartDefinition hinge = EnsureDefinition("P_Hinge", "hinge", "Hinge", PartCategory.Movement, hingePrefab, 8f,
                powered: true, function: PartFunction.Hinge);
            hinge.SetControls(
                new[]
                {
                    new PartSettingDefinition("speed", "Speed", 90f, 15f, 360f, 15f, "°/s"),
                    new PartSettingDefinition("limit", "Max angle", 90f, 15f, 180f, 15f, "°"),
                    new PartSettingDefinition("strength", "Strength", 1f, 0.25f, 4f, 0.25f, "x"),
                    PartSettingDefinition.Toggle("centre", "Return to centre", true),
                    PartSettingDefinition.Toggle("steer", "Follow steering (A/D)", false),
                },
                new[]
                {
                    new PartKeyDefinition("plus", "Turn +", "<Keyboard>/e"),
                    new PartKeyDefinition("minus", "Turn -", "<Keyboard>/q"),
                });

            PartDefinition motor = EnsureDefinition("P_Motor", "motor", "Motor", PartCategory.Movement, motorPrefab, 12f,
                powered: true, function: PartFunction.Motor);
            motor.SetControls(
                new[]
                {
                    new PartSettingDefinition("speed", "Speed", 360f, 30f, 1440f, 30f, "°/s"),
                    new PartSettingDefinition("strength", "Strength", 800f, 50f, 8000f, 50f, " Nm"),
                    new PartSettingDefinition("maxangle", "Max angle", 0f, 0f, 180f, 15f, "°") { zeroText = "No limit" },
                    PartSettingDefinition.Toggle("zero", "Return to 0° when let go", false),
                },
                new[]
                {
                    new PartKeyDefinition("forward", "Spin +", "<Keyboard>/v"),
                    new PartKeyDefinition("reverse", "Spin -", "<Keyboard>/c"),
                });

            foreach (PartDefinition d in new[] { thruster, hinge, motor }) EditorUtility.SetDirty(d);

            // ---- Milestone 6: air and water ----
            GameObject wingPrefab = CreateWingPrefab(partMaterial);
            GameObject flapPrefab = CreateFlapPrefab(partMaterial);
            GameObject propellerPrefab = CreatePropellerPrefab(partMaterial, metal);
            GameObject floatPrefab = CreateFloatPrefab(partMaterial, metal);

            PartDefinition wing = EnsureDefinition("P_Wing", "wing", "Wing", PartCategory.Aero, wingPrefab, 3f,
                function: PartFunction.Wing);
            wing.SetControls(new[] { new PartSettingDefinition("lift", "Lift", 1f, 0.25f, 3f, 0.25f, "x") }, new PartKeyDefinition[0]);

            PartDefinition flap = EnsureDefinition("P_Flap", "flap", "Flap", PartCategory.Aero, flapPrefab, 3f,
                powered: true, function: PartFunction.Flap);
            flap.SetControls(
                new[]
                {
                    new PartSettingDefinition("angle", "Max tilt", 20f, 5f, 40f, 5f, "°"),
                    new PartSettingDefinition("lift", "Lift", 1f, 0.25f, 3f, 0.25f, "x"),
                    PartSettingDefinition.Toggle("pitch", "Use its keys", true), // ("pitch": the saved name)
                    PartSettingDefinition.Toggle("turn", "Turn with A / D", true),
                    PartSettingDefinition.Toggle("invert", "Reverse", false),
                },
                new[]
                {
                    // Flat on a tail: nose up / down. Upright (a fin): nose right / left. Elsewhere: tilt.
                    new PartKeyDefinition("up", "Nose up / right", "<Keyboard>/i"),
                    new PartKeyDefinition("down", "Nose down / left", "<Keyboard>/k"),
                });

            PartDefinition propeller = EnsureDefinition("P_Propeller", "propeller", "Propeller", PartCategory.Aero, propellerPrefab, 6f,
                powered: true, function: PartFunction.Propeller);
            propeller.SetControls(
                new[] { new PartSettingDefinition("power", "Power", 1500f, 100f, 8000f, 100f, " N") },
                new[]
                {
                    // Same keys as driving, so planes and boats "just work" with W / S.
                    new PartKeyDefinition("forward", "Forward", "<Keyboard>/w"),
                    new PartKeyDefinition("reverse", "Reverse", "<Keyboard>/s"),
                });

            PartDefinition floatBlock = EnsureDefinition("P_Float", "float", "Float", PartCategory.Water, floatPrefab, 4f);

            // Water propeller: only pushes under water, much harder than the air one; A / D steer it.
            PartDefinition waterPropeller = EnsureDefinition("P_WaterPropeller", "waterprop", "Water Propeller", PartCategory.Water,
                CreateWaterPropellerPrefab(partMaterial, metal), 8f, powered: true, function: PartFunction.WaterPropeller);
            waterPropeller.SetControls(
                new[]
                {
                    new PartSettingDefinition("power", "Power", 3000f, 500f, 10000f, 250f, " N"),
                    new PartSettingDefinition("steer", "Steer with A / D", 30f, 0f, 60f, 5f, "°") { zeroText = "Off" },
                },
                new[]
                {
                    new PartKeyDefinition("forward", "Forward", "<Keyboard>/w"),
                    new PartKeyDefinition("reverse", "Reverse", "<Keyboard>/s"),
                });

            // Buoyancy = kg each part holds up when fully under water (more than its mass = it floats).
            block.SetBuoyancy(8f);
            wedge.SetBuoyancy(4f);
            seat.SetBuoyancy(12f);
            wheel.SetBuoyancy(12f);
            thruster.SetBuoyancy(5f);
            hinge.SetBuoyancy(6f);
            motor.SetBuoyancy(8f);
            wing.SetBuoyancy(4f);
            flap.SetBuoyancy(4f);
            propeller.SetBuoyancy(4f);
            floatBlock.SetBuoyancy(60f);
            waterPropeller.SetBuoyancy(4f);
            // ---- New blocks: heavy, helium, gyroscope ----
            PartDefinition heavy = EnsureDefinition("P_Heavy", "heavy", "Heavy Block", PartCategory.Structure,
                CreateHeavyPrefab(partMaterial, metal), 50f, function: PartFunction.Heavy);
            heavy.SetControls(
                new[] { new PartSettingDefinition("weight", "Weight", 50f, 10f, 500f, 10f, " kg") },
                new PartKeyDefinition[0]);

            PartDefinition helium = EnsureDefinition("P_Helium", "helium", "Helium", PartCategory.Aero,
                CreateHeliumPrefab(partMaterial, metal), 1f, function: PartFunction.Helium);
            helium.SetControls(
                new[]
                {
                    new PartSettingDefinition("lift", "Lift", 20f, 5f, 300f, 5f, " kg"),
                    new PartSettingDefinition("height", "Float height", 30f, 5f, 200f, 5f, " m"),
                },
                new PartKeyDefinition[0]);

            PartDefinition gyro = EnsureDefinition("P_Gyro", "gyro", "Gyroscope", PartCategory.Control,
                CreateGyroPrefab(partMaterial, metal), 6f, powered: true, function: PartFunction.Gyro);
            gyro.SetControls(
                new[]
                {
                    new PartSettingDefinition("pitch", "Nose up / down", 0f, -60f, 60f, 5f, "°"),
                    new PartSettingDefinition("roll", "Roll right / left", 0f, -60f, 60f, 5f, "°"),
                    new PartSettingDefinition("strength", "Strength", 1f, 0.25f, 4f, 0.25f, "x"),
                    PartSettingDefinition.Toggle("on", "On at start", true),
                },
                new[] { new PartKeyDefinition("toggle", "On / off", "<Keyboard>/g") });

            // ---- Rope: tie two parts together (two clicks). Fills no cells; see RopeData. ----
            PartDefinition rope = EnsureDefinition("P_Rope", RopeData.RopePartId, "Rope", PartCategory.Structure,
                CreateRopePrefab(partMaterial), 1f, function: PartFunction.Rope);
            rope.SetControls(
                new[] { new PartSettingDefinition("length", "Length", 5f, RopeData.MinLength, RopeData.MaxLength, RopeData.LengthStep, " m") },
                new PartKeyDefinition[0]);
            rope.SetBuoyancy(0f);

            // ---- Disconnector, piston, spring: joint parts whose top face lets go / slides ----
            PartDefinition disconnector = EnsureDefinition("P_Disconnector", "disconnector", "Disconnector", PartCategory.Movement,
                CreateDisconnectorPrefab(partMaterial, metal), 4f, powered: true, function: PartFunction.Disconnector);
            disconnector.SetControls(
                new PartSettingDefinition[0],
                new[] { new PartKeyDefinition("release", "Let go", "<Keyboard>/x") });

            PartDefinition piston = EnsureDefinition("P_Piston", "piston", "Piston", PartCategory.Movement,
                CreatePistonPrefab(partMaterial, metal), 10f, powered: true, function: PartFunction.Piston);
            piston.SetControls(
                new[]
                {
                    new PartSettingDefinition("length", "Length", 2f, 0.5f, 5f, 0.5f, " m"),
                    new PartSettingDefinition("speed", "Speed", 1f, 0.25f, 5f, 0.25f, " m/s"),
                    new PartSettingDefinition("strength", "Strength", 1f, 0.25f, 4f, 0.25f, "x"),
                    PartSettingDefinition.Toggle("hold", "Hold the key to keep it out", false),
                },
                new[] { new PartKeyDefinition("extend", "Out / in", "<Keyboard>/f") });

            PartDefinition spring = EnsureDefinition("P_Spring", "spring", "Spring", PartCategory.Movement,
                CreateSpringPrefab(partMaterial, metal), 4f, function: PartFunction.Spring);
            spring.SetControls(
                new[]
                {
                    new PartSettingDefinition("stiffness", "Stiffness", 1f, 0.25f, 4f, 0.25f, "x"),
                    new PartSettingDefinition("damping", "Damping", 1f, 0f, 3f, 0.25f, "x"),
                    new PartSettingDefinition("travel", "Travel", 0.3f, 0.1f, 1f, 0.05f, " m"),
                },
                new PartKeyDefinition[0]);

            disconnector.SetBuoyancy(6f);
            piston.SetBuoyancy(6f);
            spring.SetBuoyancy(6f);
            heavy.SetBuoyancy(8f);   // as much as a block: it sinks
            helium.SetBuoyancy(10f);
            gyro.SetBuoyancy(6f);

            foreach (PartDefinition d in new[] { block, wedge, seat, wheel, thruster, hinge, motor, wing, flap, propeller, floatBlock,
                         waterPropeller, heavy, helium, gyro, rope, disconnector, piston, spring })
                EditorUtility.SetDirty(d);

            PartCatalog catalog = LoadOrCreate<PartCatalog>(CatalogPath);
            catalog.SetParts(new[] { block, wedge, seat, wheel, thruster, hinge, motor, wing, flap, propeller, floatBlock,
                waterPropeller, heavy, helium, gyro, rope, disconnector, piston, spring });
            EditorUtility.SetDirty(catalog);

            AssetDatabase.SaveAssets();
            return catalog;
        }

        // ---------- Materials ----------

        private static Material EnsurePartMaterial()
        {
            Material material = LoadOrCreateMaterial(PartMaterialPath);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", 0.25f);
            material.enableInstancing = true; // spec: GPU instancing + shared materials
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// Transparent URP Lit material. URP has no simple "make transparent" API from code,
        /// so we set the same properties/keywords its material inspector would.
        /// </summary>
        /// <summary>Centre of mass (yellow) and centre of lift (blue) markers: drawn through parts.</summary>
        private static void EnsureMarkerMaterials()
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(MarkerShaderPath);
            foreach (var (path, color) in new[]
                     {
                         (MassMarkerMaterialPath, new Color32(255, 200, 40, 255)),
                         (LiftMarkerMaterialPath, new Color32(60, 160, 255, 255)),
                     })
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(shader);
                    AssetDatabase.CreateAsset(material, path);
                }
                material.shader = shader;
                material.SetColor("_Color", color);
                material.SetFloat("_HiddenAlpha", 0.65f); // how strongly they show through parts
                EditorUtility.SetDirty(material);
            }
        }

        private static void EnsureGhostMaterial()
        {
            Material material = LoadOrCreateMaterial(GhostMaterialPath);
            material.SetFloat("_Surface", 1f); // 0 = opaque, 1 = transparent
            material.SetFloat("_Blend", 0f);   // alpha blending
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Smoothness", 0.6f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetShaderPassEnabled("DepthOnly", false);
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.45f));
            EditorUtility.SetDirty(material);
        }

        private static Material LoadOrCreateMaterial(string path)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        // ---------- UI ----------

        private static void EnsurePanelSettings()
        {
            // A theme file that just pulls in Unity's default runtime look (fonts, base control styles).
            if (!File.Exists(ThemePath))
            {
                File.WriteAllText(ThemePath, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(ThemePath);
            }

            PanelSettings settings = LoadOrCreate<PanelSettings>(PanelSettingsPath);
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            // Scale the UI with the screen so it looks the same on a monitor and a phone.
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1920, 1080);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            EditorUtility.SetDirty(settings);
        }

        // ---------- Meshes & prefabs ----------

        private static GameObject CreateBlockPrefab(Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube); // 1x1x1 cube + BoxCollider
            go.name = "Block";
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return SavePrefab(go, $"{PrefabFolder}/Block.prefab");
        }

        private static GameObject CreateWedgePrefab(Material material, Mesh mesh)
        {
            var go = new GameObject("Wedge");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = true; // needed later for Rigidbody physics
            return SavePrefab(go, $"{PrefabFolder}/Wedge.prefab");
        }

        /// <summary>
        /// Seat: a low cushion with a backrest at the back (-Z), so you sit facing +Z.
        /// The vehicle drives in the direction the seat faces.
        /// One full-cell box collider on the root keeps building and physics simple.
        /// </summary>
        private static GameObject CreateSeatPrefab(Material material)
        {
            var root = new GameObject("Seat");
            root.AddComponent<BoxCollider>().size = Vector3.one;
            AddVisualCube(root.transform, "Cushion", material, new Vector3(0f, -0.25f, 0f), new Vector3(1f, 0.5f, 1f));
            AddVisualCube(root.transform, "Backrest", material, new Vector3(0f, 0.25f, -0.4f), new Vector3(1f, 0.5f, 0.2f));
            AddVisualCube(root.transform, "ArmLeft", material, new Vector3(-0.45f, 0.08f, 0.05f), new Vector3(0.1f, 0.16f, 0.7f));
            AddVisualCube(root.transform, "ArmRight", material, new Vector3(0.45f, 0.08f, 0.05f), new Vector3(0.1f, 0.16f, 0.7f));
            return SavePrefab(root, $"{PrefabFolder}/Seat.prefab");
        }

        /// <summary>
        /// Wheel: a rubber tyre (custom mesh, tread texture) with a hub and lug bolts on each side.
        /// The axle runs along X. Only the hub and bolts take the player's paint; the tyre stays rubber.
        /// Everything visible sits under "Visual"; in Drive mode the wheel code moves and spins that child.
        /// The box collider is only used while building (the driving wheel uses a raycast instead).
        /// </summary>
        private static GameObject CreateWheelPrefab(Material partMaterial, Material[] tyreMaterials, Mesh tyreMesh)
        {
            var root = new GameObject("Wheel");
            root.AddComponent<BoxCollider>().size = Vector3.one;

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);

            var tyre = new GameObject("Tyre");
            tyre.transform.SetParent(visual, false);
            tyre.AddComponent<MeshFilter>().sharedMesh = tyreMesh;
            tyre.AddComponent<MeshRenderer>().sharedMaterials = tyreMaterials; // [0] tread, [1] sidewalls
            tyre.AddComponent<UnpaintedRenderer>();

            // Hub: a flat cylinder (Unity's is 1 wide, 2 tall along Y) turned onto the X axis.
            // It is a little wider than the tyre (0.84 vs 0.8), so it shows on both sides.
            GameObject hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hub.name = "Hub";
            Object.DestroyImmediate(hub.GetComponent<Collider>());
            hub.transform.SetParent(visual, false);
            hub.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, 0f, 90f));
            hub.transform.localScale = new Vector3(0.6f, 0.42f, 0.6f);
            hub.GetComponent<MeshRenderer>().sharedMaterial = partMaterial;

            // Five lug bolts on each side make the spinning easy to see.
            foreach (float side in new[] { -1f, 1f })
            {
                for (int i = 0; i < 5; i++)
                {
                    float angle = i * Mathf.PI * 2f / 5f;
                    var position = new Vector3(side * 0.43f, Mathf.Cos(angle) * 0.17f, Mathf.Sin(angle) * 0.17f);
                    AddVisualCube(visual, $"Bolt{(side < 0 ? "L" : "R")}{i}", partMaterial, position, new Vector3(0.04f, 0.07f, 0.07f));
                }
            }
            return SavePrefab(root, $"{PrefabFolder}/Wheel.prefab");
        }

        /// <summary>
        /// Tyre mesh: radius 0.5, 0.8 wide, axle along X.
        /// Sub-mesh 0 is the tread (the round outside), sub-mesh 1 the two flat sidewalls.
        /// The tread UVs wrap around 10 times, so the texture's 2 tread blocks repeat 20 times.
        /// </summary>
        private static Mesh EnsureTyreMesh()
        {
            const int segments = 40;
            const float radius = 0.5f, halfWidth = 0.4f, treadRepeats = 10f;

            string path = $"{MeshFolder}/Tyre.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = "Tyre" };
                AssetDatabase.CreateAsset(mesh, path);
            }
            mesh.Clear();

            var vertices = new System.Collections.Generic.List<Vector3>();
            var normals = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var tread = new System.Collections.Generic.List<int>();
            var sides = new System.Collections.Generic.List<int>();

            // Tread: a ring of quads. One extra column of vertices so the texture wraps without a seam.
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float angle = t * Mathf.PI * 2f;
                var direction = new Vector3(0f, Mathf.Cos(angle), Mathf.Sin(angle));
                vertices.Add(new Vector3(-halfWidth, 0f, 0f) + direction * radius);
                vertices.Add(new Vector3(halfWidth, 0f, 0f) + direction * radius);
                normals.Add(direction);
                normals.Add(direction);
                uvs.Add(new Vector2(t * treadRepeats, 0f));
                uvs.Add(new Vector2(t * treadRepeats, 1f));
            }
            for (int i = 0; i < segments; i++)
            {
                int a = i * 2, b = a + 1, c = a + 2, d = a + 3; // a,b this column; c,d next column
                tread.AddRange(new[] { a, c, b, b, c, d });
            }

            // Sidewalls: a flat disc on each side (centre vertex + ring).
            foreach (float side in new[] { -1f, 1f })
            {
                int centre = vertices.Count;
                var normal = new Vector3(side, 0f, 0f);
                vertices.Add(new Vector3(side * halfWidth, 0f, 0f));
                normals.Add(normal);
                uvs.Add(new Vector2(0.5f, 0.5f));
                for (int i = 0; i <= segments; i++)
                {
                    float angle = (float)i / segments * Mathf.PI * 2f;
                    vertices.Add(new Vector3(side * halfWidth, Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius));
                    normals.Add(normal);
                    uvs.Add(new Vector2(0.5f + Mathf.Cos(angle) * 0.5f, 0.5f + Mathf.Sin(angle) * 0.5f));
                }
                for (int i = 0; i < segments; i++)
                {
                    int r0 = centre + 1 + i, r1 = r0 + 1;
                    // Wind the triangles so they face outwards on each side.
                    if (side > 0) sides.AddRange(new[] { centre, r0, r1 });
                    else sides.AddRange(new[] { centre, r1, r0 });
                }
            }

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(tread, 0);
            mesh.SetTriangles(sides, 1);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>Two materials for the tyre: [0] tread with the generated texture, [1] plain rubber sidewall.</summary>
        private static Material[] EnsureTyreMaterials()
        {
            Material tread = LoadOrCreateMaterial(TreadMaterialPath);
            tread.SetTexture("_BaseMap", EnsureTreadTexture());
            tread.SetColor("_BaseColor", Color.white);
            tread.SetFloat("_Smoothness", 0.12f);
            tread.enableInstancing = true;
            EditorUtility.SetDirty(tread);

            Material rubber = LoadOrCreateMaterial(RubberMaterialPath);
            rubber.SetColor("_BaseColor", new Color32(40, 41, 44, 255));
            rubber.SetFloat("_Smoothness", 0.2f);
            rubber.enableInstancing = true;
            EditorUtility.SetDirty(rubber);
            return new[] { tread, rubber };
        }

        /// <summary>
        /// Draws an original block tread pattern into a 128x128 texture (2 tread blocks long).
        /// Across the width (v): two rows of blocks split by a zig-zag centre groove; along the tyre (u):
        /// cross grooves, offset by half a block between the rows. A lighter edge after each groove fakes a bevel.
        /// </summary>
        private static Texture2D EnsureTreadTexture()
        {
            const int size = 128;
            const int blockLength = 64;
            var groove = new Color32(18, 18, 20, 255);
            var rubber = new Color32(54, 55, 58, 255);
            var edge = new Color32(78, 79, 83, 255);

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            var random = new System.Random(7); // fixed seed: same texture every time
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Zig-zag centre line: a triangle wave along u.
                int phase = x % 32;
                float zig = (phase < 16 ? phase : 32 - phase) - 8f; // -8..8
                float centreLine = size / 2f + zig * 0.75f;
                bool centreGroove = Mathf.Abs(y - centreLine) < 3.5f;

                bool leftRow = y < centreLine;
                int along = (x + (leftRow ? 0 : blockLength / 2)) % blockLength;
                bool crossGroove = along < 7;
                bool bevel = along >= 7 && along < 10;
                bool shoulder = y < 4 || y >= size - 4;

                Color32 c = centreGroove || crossGroove ? groove : (bevel || shoulder ? edge : rubber);
                int noise = random.Next(-5, 6);
                pixels[y * size + x] = new Color32(
                    (byte)Mathf.Clamp(c.r + noise, 0, 255), (byte)Mathf.Clamp(c.g + noise, 0, 255),
                    (byte)Mathf.Clamp(c.b + noise, 0, 255), 255);
            }
            texture.SetPixels32(pixels);
            texture.Apply();

            EnsureFolder(Path.GetDirectoryName(TreadTexturePath).Replace('\\', '/'));
            File.WriteAllBytes(TreadTexturePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(TreadTexturePath);

            var importer = (TextureImporter)AssetImporter.GetAtPath(TreadTexturePath);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(TreadTexturePath);
        }

        private static Material EnsureMetalMaterial()
        {
            Material metal = LoadOrCreateMaterial(MetalMaterialPath);
            metal.SetColor("_BaseColor", new Color32(70, 74, 80, 255));
            metal.SetFloat("_Metallic", 0.7f);
            metal.SetFloat("_Smoothness", 0.55f);
            metal.enableInstancing = true;
            EditorUtility.SetDirty(metal);
            return metal;
        }

        /// <summary>Unlit (glows the same in shadow), so the thruster flame always reads as fire.</summary>
        private static Material EnsureFlameMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(FlameMaterialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(material, FlameMaterialPath);
            }
            material.SetColor("_BaseColor", new Color32(255, 150, 40, 255));
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// Thruster: a painted body with a metal nozzle at the back (-Z). It pushes towards +Z,
        /// so placed without rotation it pushes the same way a seat faces.
        /// The "Flame" child (hidden until the thruster fires) is stretched by the thruster code.
        /// </summary>
        private static GameObject CreateThrusterPrefab(Material partMaterial, Material metal, Material flame)
        {
            var root = new GameObject("Thruster");
            root.AddComponent<BoxCollider>().size = Vector3.one;

            // Cylinders point along Y; turning them 90° around X makes them point along Z.
            AddVisualCylinder(root.transform, "Body", partMaterial, new Vector3(0f, 0f, 0.1f), Quaternion.Euler(90f, 0f, 0f),
                new Vector3(0.8f, 0.4f, 0.8f), unpainted: false);
            AddVisualCylinder(root.transform, "Nozzle", metal, new Vector3(0f, 0f, -0.4f), Quaternion.Euler(90f, 0f, 0f),
                new Vector3(0.6f, 0.1f, 0.6f), unpainted: true);
            AddVisualCylinder(root.transform, "Intake", metal, new Vector3(0f, 0f, 0.5f), Quaternion.Euler(90f, 0f, 0f),
                new Vector3(0.66f, 0.02f, 0.66f), unpainted: true);

            // The flame's pivot sits at the nozzle, so scaling its Z stretches it backwards only.
            var flameRoot = new GameObject("Flame").transform;
            flameRoot.SetParent(root.transform, false);
            flameRoot.localPosition = new Vector3(0f, 0f, -0.5f);
            GameObject flameMesh = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flameMesh.name = "FlameMesh";
            Object.DestroyImmediate(flameMesh.GetComponent<Collider>());
            flameMesh.transform.SetParent(flameRoot, false);
            flameMesh.transform.localPosition = new Vector3(0f, 0f, -0.5f);
            flameMesh.transform.localScale = new Vector3(0.45f, 0.45f, 1f);
            var flameRenderer = flameMesh.GetComponent<MeshRenderer>();
            flameRenderer.sharedMaterial = flame;
            flameRenderer.shadowCastingMode = ShadowCastingMode.Off;
            flameMesh.AddComponent<UnpaintedRenderer>();
            flameRoot.gameObject.SetActive(false);

            return SavePrefab(root, $"{PrefabFolder}/Thruster.prefab");
        }

        /// <summary>
        /// Hinge: a painted base with a metal barrel (the axle, along X) and a top plate.
        /// The plate is the "Moving" child: in Drive mode it moves over to whatever is built on top,
        /// so you can see it swing.
        /// </summary>
        private static GameObject CreateHingePrefab(Material partMaterial, Material metal)
        {
            var root = new GameObject("Hinge");
            root.AddComponent<BoxCollider>().size = Vector3.one;
            AddVisualCube(root.transform, "Base", partMaterial, new Vector3(0f, -0.2f, 0f), new Vector3(1f, 0.6f, 1f));
            AddVisualCylinder(root.transform, "Barrel", metal, new Vector3(0f, 0.25f, 0f), Quaternion.Euler(0f, 0f, 90f),
                new Vector3(0.3f, 0.5f, 0.3f), unpainted: true);

            var moving = new GameObject("Moving").transform;
            moving.SetParent(root.transform, false);
            AddVisualCube(moving, "Plate", partMaterial, new Vector3(0f, 0.44f, 0f), new Vector3(0.96f, 0.12f, 0.96f));
            return SavePrefab(root, $"{PrefabFolder}/Hinge.prefab");
        }

        /// <summary>
        /// Motor: a painted housing with a spinning disc on top (the "Moving" child, which turns with
        /// whatever is built on top). A metal stripe on the disc shows the rotation.
        /// </summary>
        private static GameObject CreateMotorPrefab(Material partMaterial, Material metal)
        {
            var root = new GameObject("Motor");
            root.AddComponent<BoxCollider>().size = Vector3.one;
            AddVisualCube(root.transform, "Housing", partMaterial, new Vector3(0f, -0.15f, 0f), new Vector3(1f, 0.7f, 1f));
            AddVisualCylinder(root.transform, "Shaft", metal, new Vector3(0f, 0.27f, 0f), Quaternion.identity,
                new Vector3(0.3f, 0.07f, 0.3f), unpainted: true);

            var moving = new GameObject("Moving").transform;
            moving.SetParent(root.transform, false);
            AddVisualCylinder(moving, "Disc", partMaterial, new Vector3(0f, 0.42f, 0f), Quaternion.identity,
                new Vector3(0.92f, 0.08f, 0.92f), unpainted: false);
            AddVisualCube(moving, "Stripe", metal, new Vector3(0f, 0.505f, 0.2f), new Vector3(0.14f, 0.02f, 0.46f))
                .AddComponent<UnpaintedRenderer>();
            return SavePrefab(root, $"{PrefabFolder}/Motor.prefab");
        }

        /// <summary>
        /// Wing: a thin painted plate (0.2 thick) filling the cell's width and depth. The front edge (+Z)
        /// is rounded and the back edge is thinner, like a real wing, so you can see which way it faces.
        /// Its flat side (local Y) gives the lift.
        /// </summary>
        private static GameObject CreateWingPrefab(Material partMaterial)
        {
            var root = new GameObject("Wing");
            var collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(1f, 0.2f, 1f);
            AddVisualCube(root.transform, "Plate", partMaterial, new Vector3(0f, 0f, 0.07f), new Vector3(1f, 0.16f, 0.7f));
            AddVisualCylinder(root.transform, "LeadingEdge", partMaterial, new Vector3(0f, 0f, 0.42f), Quaternion.Euler(0f, 0f, 90f),
                new Vector3(0.16f, 0.5f, 0.16f), unpainted: false);
            AddVisualCube(root.transform, "TrailingEdge", partMaterial, new Vector3(0f, 0f, -0.39f), new Vector3(1f, 0.08f, 0.22f));
            return SavePrefab(root, $"{PrefabFolder}/Wing.prefab");
        }

        /// <summary>
        /// Flap: the front half is a wing (rounded front edge at +Z); the back half is the "Surface" child,
        /// which tilts up and down around the hinge line across the middle while you steer.
        /// </summary>
        private static GameObject CreateFlapPrefab(Material partMaterial)
        {
            var root = new GameObject("Flap");
            var collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(1f, 0.2f, 1f);
            AddVisualCube(root.transform, "Front", partMaterial, new Vector3(0f, 0f, 0.21f), new Vector3(1f, 0.16f, 0.42f));
            AddVisualCylinder(root.transform, "LeadingEdge", partMaterial, new Vector3(0f, 0f, 0.42f), Quaternion.Euler(0f, 0f, 90f),
                new Vector3(0.16f, 0.5f, 0.16f), unpainted: false);
            AddVisualCylinder(root.transform, "HingeLine", partMaterial, new Vector3(0f, 0f, -0.02f), Quaternion.Euler(0f, 0f, 90f),
                new Vector3(0.12f, 0.49f, 0.12f), unpainted: false);

            // Pivot on the hinge line, so turning the Surface swings its back edge up and down.
            var surface = new GameObject("Surface").transform;
            surface.SetParent(root.transform, false);
            surface.localPosition = new Vector3(0f, 0f, -0.02f);
            AddVisualCube(surface, "Plate", partMaterial, new Vector3(0f, 0f, -0.24f), new Vector3(0.98f, 0.1f, 0.46f));
            return SavePrefab(root, $"{PrefabFolder}/Flap.prefab");
        }

        /// <summary>
        /// Water propeller: a painted motor pod with a metal ring (duct) at the back end, three short
        /// blades inside it, and a little fin underneath. The "Blades" child spins around Z while it pushes.
        /// </summary>
        private static GameObject CreateWaterPropellerPrefab(Material partMaterial, Material metal)
        {
            var root = new GameObject("WaterPropeller");
            root.AddComponent<BoxCollider>().size = Vector3.one;
            AddVisualCylinder(root.transform, "Pod", partMaterial, new Vector3(0f, 0f, 0.05f), Quaternion.Euler(90f, 0f, 0f),
                new Vector3(0.45f, 0.4f, 0.45f), unpainted: false);
            AddVisualCube(root.transform, "Fin", partMaterial, new Vector3(0f, -0.32f, 0.05f), new Vector3(0.06f, 0.3f, 0.6f));

            // The duct: four metal sides around the blades at the back (-Z, the push comes out there).
            const float ductZ = -0.32f;
            AddVisualCube(root.transform, "DuctTop", metal, new Vector3(0f, 0.42f, ductZ), new Vector3(0.9f, 0.06f, 0.3f));
            AddVisualCube(root.transform, "DuctBottom", metal, new Vector3(0f, -0.42f, ductZ), new Vector3(0.9f, 0.06f, 0.3f));
            AddVisualCube(root.transform, "DuctLeft", metal, new Vector3(-0.42f, 0f, ductZ), new Vector3(0.06f, 0.9f, 0.3f));
            AddVisualCube(root.transform, "DuctRight", metal, new Vector3(0.42f, 0f, ductZ), new Vector3(0.06f, 0.9f, 0.3f));

            var blades = new GameObject("Blades").transform;
            blades.SetParent(root.transform, false);
            blades.localPosition = new Vector3(0f, 0f, ductZ);
            for (int i = 0; i < 3; i++)
            {
                AddVisualCube(blades, "Blade", metal, Vector3.zero, new Vector3(0.7f, 0.16f, 0.04f))
                    .transform.localRotation = Quaternion.Euler(0f, 0f, i * 60f) * Quaternion.Euler(15f, 0f, 0f);
            }
            foreach (Renderer r in blades.GetComponentsInChildren<Renderer>())
                if (r.GetComponent<UnpaintedRenderer>() == null) r.gameObject.AddComponent<UnpaintedRenderer>();
            foreach (Transform t in root.transform)
                if (t.name.StartsWith("Duct") && t.GetComponent<UnpaintedRenderer>() == null) t.gameObject.AddComponent<UnpaintedRenderer>();
            return SavePrefab(root, $"{PrefabFolder}/WaterPropeller.prefab");
        }

        /// <summary>
        /// Propeller: a painted motor body with a metal nose and two blades at the front (+Z).
        /// The "Blades" child spins around Z while it pushes.
        /// </summary>
        private static GameObject CreatePropellerPrefab(Material partMaterial, Material metal)
        {
            var root = new GameObject("Propeller");
            root.AddComponent<BoxCollider>().size = Vector3.one;
            AddVisualCylinder(root.transform, "Body", partMaterial, new Vector3(0f, 0f, -0.15f), Quaternion.Euler(90f, 0f, 0f),
                new Vector3(0.55f, 0.35f, 0.55f), unpainted: false);

            var blades = new GameObject("Blades").transform;
            blades.SetParent(root.transform, false);
            blades.localPosition = new Vector3(0f, 0f, 0.32f);
            AddVisualCylinder(blades, "Nose", metal, new Vector3(0f, 0f, 0.06f), Quaternion.Euler(90f, 0f, 0f),
                new Vector3(0.24f, 0.08f, 0.24f), unpainted: true);
            // Two blades, each slightly twisted like a real propeller.
            AddVisualCube(blades, "BladeA", metal, Vector3.zero, new Vector3(0.96f, 0.14f, 0.04f))
                .transform.localRotation = Quaternion.Euler(0f, 12f, 0f);
            AddVisualCube(blades, "BladeB", metal, Vector3.zero, new Vector3(0.14f, 0.96f, 0.04f))
                .transform.localRotation = Quaternion.Euler(12f, 0f, 0f);
            foreach (Renderer r in blades.GetComponentsInChildren<Renderer>())
                if (r.GetComponent<UnpaintedRenderer>() == null) r.gameObject.AddComponent<UnpaintedRenderer>();
            return SavePrefab(root, $"{PrefabFolder}/Propeller.prefab");
        }

        /// <summary>Float: a painted buoy block with two metal straps. Light, and lifts a lot in water.</summary>
        private static GameObject CreateFloatPrefab(Material partMaterial, Material metal)
        {
            var root = new GameObject("Float");
            root.AddComponent<BoxCollider>().size = Vector3.one;
            AddVisualCube(root.transform, "Body", partMaterial, Vector3.zero, new Vector3(0.96f, 0.96f, 0.96f));
            AddVisualCube(root.transform, "StrapA", metal, new Vector3(0f, 0f, 0.25f), new Vector3(1f, 1f, 0.08f))
                .AddComponent<UnpaintedRenderer>();
            AddVisualCube(root.transform, "StrapB", metal, new Vector3(0f, 0f, -0.25f), new Vector3(1f, 1f, 0.08f))
                .AddComponent<UnpaintedRenderer>();
            return SavePrefab(root, $"{PrefabFolder}/Float.prefab");
        }

        /// <summary>
        /// Rope: a RopeVisual root with a thin painted cylinder ("Straight") for Build mode, whose capsule
        /// collider is a bit fatter than the cord so it is easy to click. In Drive mode the cylinder is
        /// removed and the LineRenderer (off until then) draws the sagging rope.
        /// </summary>
        private static GameObject CreateRopePrefab(Material partMaterial)
        {
            var root = new GameObject("Rope");
            root.AddComponent<RopeVisual>();
            var line = root.AddComponent<LineRenderer>();
            line.sharedMaterial = partMaterial;
            line.enabled = false;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.On;

            GameObject straight = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            straight.name = "Straight";
            straight.transform.SetParent(root.transform, false);
            straight.GetComponent<MeshRenderer>().sharedMaterial = partMaterial;
            Object.DestroyImmediate(straight.GetComponent<Collider>());
            var capsule = straight.AddComponent<CapsuleCollider>();
            capsule.direction = 1;  // along Y, like the cylinder
            capsule.height = 2f;
            capsule.radius = 1.5f;  // x the 0.12 thickness = about 0.18 m: easy to click
            return SavePrefab(root, $"{PrefabFolder}/Rope.prefab");
        }

        /// <summary>
        /// Disconnector: a painted base with four metal clamps, holding a top plate (the "Moving" child,
        /// which goes with the part on top and stays with it when it lets go).
        /// </summary>
        private static GameObject CreateDisconnectorPrefab(Material partMaterial, Material metal)
        {
            var root = new GameObject("Disconnector");
            root.AddComponent<BoxCollider>().size = Vector3.one;
            AddVisualCube(root.transform, "Base", partMaterial, new Vector3(0f, -0.2f, 0f), new Vector3(1f, 0.6f, 1f));
            foreach (float x in new[] { -0.38f, 0.38f })
            {
                foreach (float z in new[] { -0.38f, 0.38f })
                {
                    AddVisualCube(root.transform, "Clamp", metal, new Vector3(x, 0.22f, z), new Vector3(0.2f, 0.24f, 0.2f))
                        .AddComponent<UnpaintedRenderer>();
                }
            }
            var moving = new GameObject("Moving").transform;
            moving.SetParent(root.transform, false);
            moving.localPosition = new Vector3(0f, 0.44f, 0f); // its origin is the plate, so it shows how far it moved
            AddVisualCube(moving, "Plate", partMaterial, Vector3.zero, new Vector3(0.96f, 0.12f, 0.96f));
            return SavePrefab(root, $"{PrefabFolder}/Disconnector.prefab");
        }

        /// <summary>
        /// Piston: a painted housing, a metal rod ("Rod": its bottom at its origin, stretched by Piston as it
        /// slides) and a top plate ("Moving", which goes with the part on top).
        /// </summary>
        private static GameObject CreatePistonPrefab(Material partMaterial, Material metal)
        {
            var root = new GameObject("Piston");
            root.AddComponent<BoxCollider>().size = Vector3.one;
            AddVisualCube(root.transform, "Housing", partMaterial, new Vector3(0f, -0.25f, 0f), new Vector3(1f, 0.5f, 1f));
            var rod = new GameObject("Rod").transform;
            rod.SetParent(root.transform, false);
            rod.localPosition = new Vector3(0f, 0.05f, 0f);
            AddVisualCylinder(rod, "Shaft", metal, new Vector3(0f, 0.195f, 0f), Quaternion.identity,
                new Vector3(0.3f, 0.195f, 0.3f), unpainted: true);
            var moving = new GameObject("Moving").transform;
            moving.SetParent(root.transform, false);
            moving.localPosition = new Vector3(0f, 0.44f, 0f); // its origin is the plate, so it shows how far it moved
            AddVisualCube(moving, "Plate", partMaterial, Vector3.zero, new Vector3(0.96f, 0.12f, 0.96f));
            return SavePrefab(root, $"{PrefabFolder}/Piston.prefab");
        }

        /// <summary>
        /// Spring: a painted base, a metal coil ("Coil": its bottom at its origin, squashed / stretched by
        /// SuspensionSpring) and a top plate ("Moving", which goes with the part on top).
        /// </summary>
        private static GameObject CreateSpringPrefab(Material partMaterial, Material metal)
        {
            var root = new GameObject("Spring");
            root.AddComponent<BoxCollider>().size = Vector3.one;
            AddVisualCube(root.transform, "Base", partMaterial, new Vector3(0f, -0.3f, 0f), new Vector3(1f, 0.4f, 1f));
            var coil = new GameObject("Coil").transform;
            coil.SetParent(root.transform, false);
            coil.localPosition = new Vector3(0f, -0.1f, 0f);
            AddVisualCylinder(coil, "Core", metal, new Vector3(0f, 0.27f, 0f), Quaternion.identity,
                new Vector3(0.14f, 0.27f, 0.14f), unpainted: true);
            for (int i = 0; i < 6; i++)
            {
                AddVisualCylinder(coil, "Ring", metal, new Vector3(0f, 0.05f + i * 0.08f, 0f), Quaternion.identity,
                    new Vector3(0.7f, 0.022f, 0.7f), unpainted: true);
            }
            var moving = new GameObject("Moving").transform;
            moving.SetParent(root.transform, false);
            moving.localPosition = new Vector3(0f, 0.44f, 0f); // its origin is the plate, so it shows how far it moved
            AddVisualCube(moving, "Plate", partMaterial, Vector3.zero, new Vector3(0.96f, 0.12f, 0.96f));
            return SavePrefab(root, $"{PrefabFolder}/Spring.prefab");
        }

        /// <summary>Heavy block: a painted block wrapped in thick metal bands, so it looks solid and heavy.</summary>
        private static GameObject CreateHeavyPrefab(Material partMaterial, Material metal)
        {
            var root = new GameObject("Heavy");
            root.AddComponent<BoxCollider>().size = Vector3.one;
            AddVisualCube(root.transform, "Body", partMaterial, Vector3.zero, new Vector3(0.94f, 0.94f, 0.94f));
            foreach (float x in new[] { -0.3f, 0f, 0.3f })
            {
                AddVisualCube(root.transform, "Band", metal, new Vector3(x, 0f, 0f), new Vector3(0.12f, 1f, 1f))
                    .AddComponent<UnpaintedRenderer>();
            }
            return SavePrefab(root, $"{PrefabFolder}/Heavy.prefab");
        }

        /// <summary>
        /// Helium: a full-size painted gas cell held by four metal corner posts, with a small valve on top.
        /// A cube, so cells stack into an airship hull and ropes can tie to any face.
        /// </summary>
        private static GameObject CreateHeliumPrefab(Material partMaterial, Material metal)
        {
            var root = new GameObject("Helium");
            root.AddComponent<BoxCollider>().size = Vector3.one;
            AddVisualCube(root.transform, "Cell", partMaterial, Vector3.zero, new Vector3(0.94f, 0.94f, 0.94f));
            foreach (float x in new[] { -0.45f, 0.45f })
            {
                foreach (float z in new[] { -0.45f, 0.45f })
                {
                    AddVisualCube(root.transform, "Post", metal, new Vector3(x, 0f, z), new Vector3(0.1f, 1f, 0.1f))
                        .AddComponent<UnpaintedRenderer>();
                }
            }
            AddVisualCube(root.transform, "Valve", metal, new Vector3(0f, 0.48f, 0f), new Vector3(0.24f, 0.06f, 0.24f))
                .AddComponent<UnpaintedRenderer>();
            return SavePrefab(root, $"{PrefabFolder}/Helium.prefab");
        }

        /// <summary>
        /// Gyroscope: a painted base with a metal ring that spins while it's on (the "Spinner" child)
        /// and an arrow on top pointing at +Z, its "nose".
        /// </summary>
        private static GameObject CreateGyroPrefab(Material partMaterial, Material metal)
        {
            var root = new GameObject("Gyroscope");
            root.AddComponent<BoxCollider>().size = Vector3.one;
            AddVisualCube(root.transform, "Base", partMaterial, new Vector3(0f, -0.3f, 0f), new Vector3(1f, 0.4f, 1f));

            var spinner = new GameObject("Spinner").transform;
            spinner.SetParent(root.transform, false);
            spinner.localPosition = new Vector3(0f, 0.12f, 0f);
            AddVisualCylinder(spinner, "Ring", metal, Vector3.zero, Quaternion.identity, new Vector3(0.8f, 0.08f, 0.8f), unpainted: true);
            AddVisualCube(spinner, "Mark", partMaterial, new Vector3(0f, 0.09f, 0.3f), new Vector3(0.12f, 0.04f, 0.16f));

            // The arrow: a shaft and a head pointing forward (+Z).
            AddVisualCube(root.transform, "ArrowShaft", partMaterial, new Vector3(0f, 0.25f, -0.05f), new Vector3(0.14f, 0.08f, 0.55f));
            AddVisualCube(root.transform, "ArrowHead", partMaterial, new Vector3(0f, 0.25f, 0.27f), new Vector3(0.26f, 0.08f, 0.26f))
                .transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            return SavePrefab(root, $"{PrefabFolder}/Gyroscope.prefab");
        }

        /// <summary>Sets up a URP Lit material as see-through (alpha blended), like its inspector would.</summary>
        public static void MakeTransparent(Material material)
        {
            material.SetFloat("_Surface", 1f); // 0 = opaque, 1 = transparent
            material.SetFloat("_Blend", 0f);   // alpha blending
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetShaderPassEnabled("DepthOnly", false);
            material.SetShaderPassEnabled("ShadowCaster", false);
        }

        private static GameObject AddVisualCylinder(Transform parent, string name, Material material, Vector3 position,
            Quaternion rotation, Vector3 scale, bool unpainted)
        {
            GameObject cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = name;
            Object.DestroyImmediate(cylinder.GetComponent<Collider>());
            cylinder.transform.SetParent(parent, false);
            cylinder.transform.SetLocalPositionAndRotation(position, rotation);
            cylinder.transform.localScale = scale;
            cylinder.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (unpainted) cylinder.AddComponent<UnpaintedRenderer>();
            return cylinder;
        }

        /// <summary>A cube used only for looks (its collider is removed).</summary>
        private static GameObject AddVisualCube(Transform parent, string name, Material material, Vector3 position, Vector3 scale)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            Object.DestroyImmediate(cube.GetComponent<Collider>());
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = position;
            cube.transform.localScale = scale;
            cube.GetComponent<MeshRenderer>().sharedMaterial = material;
            return cube;
        }

        private static GameObject SavePrefab(GameObject instance, string path)
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, path);
            Object.DestroyImmediate(instance);
            return prefab;
        }

        /// <summary>
        /// A 1x1x1 wedge centred on the origin: full bottom, full back (+Z) face,
        /// and a slope from the top-back edge down to the bottom-front edge.
        /// Each face has its own vertices so the edges look sharp (flat shading).
        /// </summary>
        private static Mesh EnsureWedgeMesh()
        {
            string path = $"{MeshFolder}/Wedge.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = "Wedge" };
                AssetDatabase.CreateAsset(mesh, path);
            }
            mesh.Clear();

            // Corner names: (bottom/top)(front/back), front = -Z, back = +Z.
            var a = new Vector3(-0.5f, -0.5f, -0.5f); // bottom front left
            var b = new Vector3(0.5f, -0.5f, -0.5f);  // bottom front right
            var c = new Vector3(-0.5f, -0.5f, 0.5f);  // bottom back left
            var d = new Vector3(0.5f, -0.5f, 0.5f);   // bottom back right
            var e = new Vector3(-0.5f, 0.5f, 0.5f);   // top back left
            var f = new Vector3(0.5f, 0.5f, 0.5f);    // top back right

            // Unity draws the side of a triangle whose corners go clockwise as seen by the viewer.
            Vector3[] vertices =
            {
                a, b, d, c, // bottom
                c, d, f, e, // back
                a, e, f, b, // slope
                a, c, e,    // left side
                b, f, d,    // right side
            };
            int[] triangles =
            {
                0, 1, 2, 0, 2, 3,
                4, 6, 7, 4, 5, 6,
                8, 9, 10, 8, 10, 11,
                12, 13, 14,
                15, 16, 17,
            };
            Vector2[] uvs =
            {
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1),
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1),
                new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0),
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1),
                new Vector2(1, 0), new Vector2(0, 1), new Vector2(0, 0),
            };

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.uv = uvs;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        // ---------- Definitions ----------

        private static PartDefinition EnsureDefinition(string assetName, string id, string displayName,
            PartCategory category, GameObject prefab, float mass,
            bool powered = false, PartFunction function = PartFunction.None)
        {
            var definition = LoadOrCreate<PartDefinition>($"{DefinitionFolder}/{assetName}.asset");
            definition.Configure(id, displayName, category, prefab, mass, Vector3Int.one, powered, function);
            EditorUtility.SetDirty(definition);
            return definition;
        }

        // ---------- Helpers ----------

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
