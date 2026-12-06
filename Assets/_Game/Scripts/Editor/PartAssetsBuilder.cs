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

            PartCatalog catalog = LoadOrCreate<PartCatalog>(CatalogPath);
            catalog.SetParts(new[] { block, wedge, seat, wheel });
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

        /// <summary>A cube used only for looks (its collider is removed).</summary>
        private static void AddVisualCube(Transform parent, string name, Material material, Vector3 position, Vector3 scale)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            Object.DestroyImmediate(cube.GetComponent<Collider>());
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = position;
            cube.transform.localScale = scale;
            cube.GetComponent<MeshRenderer>().sharedMaterial = material;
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
