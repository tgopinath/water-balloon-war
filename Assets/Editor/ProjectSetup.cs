using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WaterBalloonWar.Characters;
using WaterBalloonWar.Gameplay;
using WaterBalloonWar.UI;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace WaterBalloonWar.EditorTools
{
    /// <summary>
    /// Rebuilds Water Balloon War's generated content, idempotently: player settings and layers, materials and tile
    /// textures, the six character prefabs (two teams), the audio bank, the Splash Lagoon scene (ground with a
    /// beach-entry pool, sea, water surfaces, the castle slide tower with swept slides, fountain jets, both team bases,
    /// beach and garden decor from our Blender props + Kenney Nature/Platformer kits) with its NavMesh, and the title scene.
    /// All shapes come from <see cref="ParkLayout"/>, so the scene and the game rules agree.
    /// Menu: Water Balloon War/Rebuild Everything.  Batch: -executeMethod WaterBalloonWar.EditorTools.ProjectSetup.ApplyBatch
    /// </summary>
    public static class ProjectSetup
    {
        public const string ArenaScene = "Assets/Scenes/GameMaps/SplashLagoon.unity";
        public const string MenuScene = "Assets/Scenes/Menu.unity";
        const string Mat = "Assets/Art/Materials";
        const string Tex = "Assets/Art/Textures";
        const string Vfx = "Assets/Art/VFX";
        const string PChar = "Assets/Prefabs/Characters";
        const string Env = "Assets/Art/Environments/Waterpark";
        const string Props = "Assets/Art/Props/Waterpark";
        const string Nature = KenneyDecor.Root + "/NatureKit";
        const string Plat = KenneyDecor.Root + "/PlatformerKit";
        public const int SlideLayer = ParkLayout.SlideLayer;

        [MenuItem("Water Balloon War/Rebuild Everything")]
        public static void Apply()
        {
            ApplyPlayerSettings();
            AssetDatabase.Refresh();
            var mats = BuildMaterials();
            BuildFighterPrefabs(mats);
            BuildAudioBank();
            BuildPark(mats);
            AssetDatabase.SaveAssets();
            Debug.Log("[WB] Setup complete.");
        }

        public static void ApplyBatch()
        {
            try { Apply(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        // ---------------------------------------------------------------- settings
        static void ApplyPlayerSettings()
        {
            SetLayers();
            PlayerSettings.companyName = "BANIANTREEE";
            PlayerSettings.productName = "Water Balloon War";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.baniantreee.waterballoonwar");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.forceInternetPermission = true; // online play (Photon Fusion)
            PlayerSettings.runInBackground = true;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.Android.bundleVersionCode = 1;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
        }

        /// <summary>User layers: Player 8, Slide 9 (kept out of the NavMesh); 10 cleared.</summary>
        static void SetLayers()
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            layers.GetArrayElementAtIndex(Fighter.PlayerLayer).stringValue = "Player";
            layers.GetArrayElementAtIndex(SlideLayer).stringValue = "Slide";
            layers.GetArrayElementAtIndex(10).stringValue = "";
            tm.ApplyModifiedProperties();
            for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(10, i, false);
            Physics.IgnoreLayerCollision(Fighter.PlayerLayer, SlideLayer, true);
        }

        // ---------------------------------------------------------------- materials
        public class Mats
        {
            public Material Palette, Deck, PoolTile, Sand, Grass, Water, Sea, JetWater, SlideA, SlideB, Zone0, Zone1, Star, Smoke, Spark, Ring;
            public Material[] Team, Balloon;
        }

        static Mats BuildMaterials()
        {
            Directory.CreateDirectory(Mat); Directory.CreateDirectory(Vfx); Directory.CreateDirectory(Tex);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Mats
            {
                Palette = LitMat("WB_Palette", lit, Color.white, AssetDatabase.LoadAssetAtPath<Texture2D>($"{Tex}/WB_Palette.png"), 0.25f),
                Deck = LitMat("WB_Deck", lit, Color.white, TileTexture("WB_DeckTiles", Hex("EFD9B4"), Hex("D9BE92"), 4, 0.04f), 0.12f),
                PoolTile = LitMat("WB_PoolTiles", lit, Color.white, TileTexture("WB_PoolTiles", Hex("6FD6EC"), Hex("3EB6DA"), 8, 0.06f), 0.4f),
                Sand = LitMat("WB_Sand", lit, Color.white, NoiseTexture("WB_SandNoise", Hex("F1D79E"), Hex("E2C27F")), 0.05f),
                Grass = LitMat("WB_Grass", lit, Color.white, NoiseTexture("WB_GrassNoise", Hex("78C850"), Hex("5FAF3E")), 0.05f),
                SlideA = LitMat("WB_SlideYellow", lit, Hex("FFC93C"), null, 0.7f),
                SlideB = LitMat("WB_SlideBlue", lit, Hex("2F8BE6"), null, 0.7f),
            };
            m.Deck.mainTextureScale = Vector2.one;
            var water = Shader.Find("WaterBalloonWar/Water");
            m.Water = ShaderMat("WB_PoolWater", water, mat => { });
            m.Sea = ShaderMat("WB_SeaWater", water, mat =>
            {
                mat.SetColor("_Shallow", new Color(0.45f, 0.85f, 0.95f, 0.8f)); mat.SetColor("_Deep", new Color(0.1f, 0.5f, 0.85f, 0.95f));
                mat.SetFloat("_Scale", 0.3f); mat.SetFloat("_WaveHeight", 0.08f);
            });
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            m.JetWater = Transparent("WB_JetWater", unlit, new Color(0.75f, 0.95f, 1f, 0.6f), false);
            m.Zone0 = Transparent("WB_RefillZone_Blue", unlit, new Color(0.2f, 0.6f, 1f, 0.28f), false);
            m.Zone1 = Transparent("WB_RefillZone_Red", unlit, new Color(1f, 0.3f, 0.25f, 0.28f), false);
            m.Team = ParkLayout.TeamColours.Select((c, i) => LitMat("WB_Team_" + (i == 0 ? "Blue" : "Red"), lit, c, null, 0.35f)).ToArray();
            m.Balloon = ParkLayout.TeamColours.Select((c, i) => LitMat("WB_Balloon_" + (i == 0 ? "Blue" : "Red"), lit, Color.Lerp(c, Color.white, 0.12f), null, 0.9f)).ToArray();

            var dot = MakeTexture("WB_SoftDot", (u, v) => Mathf.Clamp01(1 - Mathf.Sqrt(u * u + v * v)));
            var ring = MakeTexture("WB_Ring", (u, v) => { float r = Mathf.Sqrt(u * u + v * v); return Mathf.Clamp01(1 - Mathf.Abs(r - 0.8f) * 9f); });
            m.Star = ParticleMat("WB_VFX_Star", FindKenneyParticle("star_06") ?? dot, true);
            m.Smoke = ParticleMat("WB_VFX_Smoke", FindKenneyParticle("smoke_07") ?? dot, false);
            m.Spark = ParticleMat("WB_VFX_Drop", FindKenneyParticle("circle_05") ?? dot, false);
            m.Ring = ParticleMat("WB_VFX_Ring", ring, false);
            return m;
        }

        static Texture2D TileTexture(string name, Color tile, Color grout, int tiles, float line)
        {
            return SaveTexture(name, 256, (u, v) =>
            {
                float fu = u * tiles % 1f, fv = v * tiles % 1f;
                bool g = fu < line || fv < line;
                float shade = 1f - 0.04f * Mathf.PerlinNoise(u * 13f, v * 13f);
                return g ? grout : tile * shade;
            });
        }

        static Texture2D NoiseTexture(string name, Color a, Color b) =>
            SaveTexture(name, 256, (u, v) => Color.Lerp(a, b, Mathf.PerlinNoise(u * 9f + 3, v * 9f + 7) * 0.7f + Mathf.PerlinNoise(u * 31f, v * 31f) * 0.3f));

        static Texture2D SaveTexture(string name, int n, Func<float, float, Color> f)
        {
            string path = $"{Tex}/{name}.png";
            var t = new Texture2D(n, n, TextureFormat.RGB24, false);
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) t.SetPixel(x, y, f(x / (float)n, y / (float)n));
            File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t); AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path); imp.wrapMode = TextureWrapMode.Repeat; imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material Transparent(string name, Shader sh, Color c, bool additive) => ShaderMat(name, sh, mat =>
        {
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", additive ? 2 : 0);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0); mat.SetFloat("_Cull", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = (int)RenderQueue.Transparent; mat.SetOverrideTag("RenderType", "Transparent");
        });

        static Texture2D FindKenneyParticle(string prefix)
        {
            var guid = AssetDatabase.FindAssets(prefix + " t:Texture2D", new[] { "Assets/Art/VFX" }).FirstOrDefault();
            return guid == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid));
        }

        static Material ShaderMat(string name, Shader shader, Action<Material> setup)
        {
            string path = $"{Mat}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader; setup(mat); EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material LitMat(string name, Shader shader, Color c, Texture tex, float smooth) => ShaderMat(name, shader, mat =>
        { mat.SetColor("_BaseColor", c); mat.SetTexture("_BaseMap", tex); mat.SetFloat("_Smoothness", smooth); mat.enableInstancing = true; });

        static Material ParticleMat(string name, Texture tex, bool additive) => ShaderMat(name, Shader.Find("Universal Render Pipeline/Particles/Unlit"), mat =>
        {
            mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", additive ? 2 : 0);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent; mat.SetOverrideTag("RenderType", "Transparent");
        });

        static Texture2D MakeTexture(string name, Func<float, float, float> alpha)
        {
            string path = $"{Vfx}/{name}.png";
            if (!File.Exists(path))
            {
                const int n = 128;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                    { float u = (x + 0.5f) / n * 2 - 1, v = (y + 0.5f) / n * 2 - 1; t.SetPixel(x, y, new Color(1, 1, 1, alpha(u, v))); }
                File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t); AssetDatabase.ImportAsset(path);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static T Add<T>(GameObject go) where T : Component { var c = go.GetComponent<T>(); return c != null ? c : go.AddComponent<T>(); }

        static GameObject Save(GameObject go, string folder, string name)
        {
            Directory.CreateDirectory(folder);
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{folder}/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        // ---------------------------------------------------------------- characters
        /// <summary>Seat 0..5 alternate Blue / Red. Summer folk from Kenney Mini Characters; two wear sunglasses.</summary>
        static readonly (string model, bool shades)[] Seats =
        {
            ("character-male-a", false), ("character-female-d", true), ("character-female-b", false),
            ("character-male-e", false), ("character-male-c", true), ("character-female-a", false),
        };

        static void BuildFighterPrefabs(Mats m)
        {
            var ctrl = KenneyCharacters.BuildController();
            var shades = KenneyCharacters.Model("aid-sunglasses");
            var bucket = AssetDatabase.LoadAssetAtPath<GameObject>($"{Props}/WB_Bucket.fbx");
            for (int i = 0; i < Seats.Length; i++)
            {
                int team = i % 2;
                string teamName = team == 0 ? "Blue" : "Red";
                var root = new GameObject($"PF_Seat{i}_{teamName}") { layer = Fighter.PlayerLayer };
                var cc = root.AddComponent<CharacterController>();
                cc.height = 1.7f; cc.radius = 0.4f; cc.center = new Vector3(0, 0.87f, 0); cc.stepOffset = 0.35f; cc.slopeLimit = 50; cc.skinWidth = 0.05f;
                var f = root.AddComponent<Fighter>(); f.TeamColour = ParkLayout.TeamColours[team];

                var visual = new GameObject("Visual"); visual.transform.SetParent(root.transform, false);
                var model = KenneyCharacters.Attach(Seats[i].model, visual.transform, ctrl);
                if (Seats[i].shades && shades != null && model != null)
                {
                    var head = model.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "head");
                    var g = (GameObject)PrefabUtility.InstantiatePrefab(shades, model.transform);
                    g.transform.localPosition = Vector3.zero; g.transform.localRotation = Quaternion.identity; g.transform.localScale = Vector3.one;
                    if (head != null) g.transform.SetParent(head, true);
                    foreach (var a in g.GetComponentsInChildren<Animator>()) Object.DestroyImmediate(a);
                }
                // team swim ring round the waist
                var ringSrc = AssetDatabase.LoadAssetAtPath<GameObject>($"{Props}/WB_SwimRing_{teamName}.fbx");
                Transform swim = null;
                if (ringSrc != null)
                {
                    var r = (GameObject)PrefabUtility.InstantiatePrefab(ringSrc, visual.transform);
                    r.name = "SwimRing"; r.transform.localPosition = new Vector3(0, 0.62f, 0); r.transform.localScale = new Vector3(0.95f, 0.8f, 0.95f);
                    foreach (var rr in r.GetComponentsInChildren<Renderer>()) { rr.sharedMaterial = m.Palette; rr.shadowCastingMode = ShadowCastingMode.Off; }
                    swim = r.transform;
                }
                // the super bucket, held in front while carried
                GameObject held = null;
                if (bucket != null)
                {
                    held = (GameObject)PrefabUtility.InstantiatePrefab(bucket, visual.transform);
                    held.name = "HeldBucket"; held.transform.localPosition = new Vector3(0, 1.05f, 0.45f); held.transform.localScale = Vector3.one * 0.9f;
                    foreach (var rr in held.GetComponentsInChildren<Renderer>()) rr.sharedMaterial = m.Palette;
                    held.SetActive(false);
                }

                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder); ring.name = "TeamRing";
                Object.DestroyImmediate(ring.GetComponent<Collider>());
                ring.transform.SetParent(root.transform, false); ring.transform.localPosition = new Vector3(0, 0.03f, 0); ring.transform.localScale = new Vector3(1.05f, 0.012f, 1.05f);
                var ringR = ring.GetComponent<MeshRenderer>(); ringR.sharedMaterial = m.Team[team]; ringR.shadowCastingMode = ShadowCastingMode.Off;

                var drips = Drips(root.transform, m);

                var anim = root.AddComponent<FighterAnimator>(); anim.Fighter = f; anim.VisualRoot = visual.transform; anim.Drips = drips; anim.SwimRing = swim;
                root.AddComponent<Fusion.NetworkObject>();
                root.AddComponent<Fusion.NetworkCharacterController>();
                var nf = root.AddComponent<NetworkFighter>();
                nf.Visual = visual.transform; nf.TeamRing = ring; nf.HeldBucket = held;
                Save(root, PChar, root.name);
            }
        }

        static ParticleSystem Drips(Transform parent, Mats m)
        {
            var go = new GameObject("Drips"); go.transform.SetParent(parent, false); go.transform.localPosition = new Vector3(0, 1.1f, 0);
            var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f); main.startSpeed = 0.3f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.13f); main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 60;
            main.startColor = new Color(0.7f, 0.92f, 1f, 0.9f); main.gravityModifier = 1.2f; main.playOnAwake = false;
            var em = ps.emission; em.rateOverTime = 0;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.45f;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = m.Spark;
            return ps;
        }

        // ---------------------------------------------------------------- placement helpers
        static Transform _root;

        static GameObject Fit(string path, Vector3 at, float yaw, float scale, Transform parent, bool solid = true, Material mat = null, bool box = false)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (src == null) { Debug.LogWarning("[WB] missing " + path); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            go.transform.rotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = Vector3.one * scale; go.transform.position = Vector3.zero;
            if (mat != null) foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(_ => mat).ToArray();
            var b = Bounds(go);
            go.transform.position += new Vector3(at.x - b.center.x, at.y - b.min.y, at.z - b.center.z);
            if (solid)
            {
                if (box) { var bc = go.AddComponent<BoxCollider>(); var bb = Bounds(go); bc.center = go.transform.InverseTransformPoint(bb.center); bc.size = Div(bb.size, go.transform.lossyScale); }
                else foreach (var mf in go.GetComponentsInChildren<MeshFilter>()) { var mc = Add<MeshCollider>(mf.gameObject); mc.sharedMesh = mf.sharedMesh; }
            }
            foreach (var t in go.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | (solid ? StaticEditorFlags.NavigationStatic : 0));
            return go;
        }
        static Vector3 Div(Vector3 a, Vector3 b) => new(a.x / b.x, a.y / b.y, a.z / b.z);
        static GameObject Our(string name, Vector3 at, float yaw, Mats m, Transform parent, bool solid = true, bool box = true, float scale = 1f)
        {
            string path = File.Exists($"{Env}/{name}.fbx") ? $"{Env}/{name}.fbx" : $"{Props}/{name}.fbx";
            return Fit(path, at, yaw, scale, parent, solid, m.Palette, box);
        }
        static GameObject Kit(string folder, string name, Vector3 at, float yaw, float scale, Transform parent, bool solid = true, bool box = true)
            => Fit($"{folder}/{name}.fbx", at, yaw, scale, parent, solid, null, box);

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        static GameObject Box(string name, Vector3 min, Vector3 max, Material mat, Transform parent, bool visible = true, int layer = 0)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, false);
            go.transform.position = (min + max) * 0.5f; go.transform.localScale = max - min;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.enabled = visible;
            go.layer = layer;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.NavigationStatic);
            return go;
        }

        static void Ramp(string name, Vector3 from, Vector3 to, float width, Transform parent)
        {
            Vector3 d = to - from; float len = d.magnitude;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, false);
            go.transform.position = (from + to) * 0.5f - Vector3.up * 0.15f;
            go.transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            go.transform.localScale = new Vector3(width, 0.3f, len + 0.2f);
            go.GetComponent<MeshRenderer>().enabled = false;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.NavigationStatic);
        }

        static Transform Group(string name, Transform parent = null) { var t = new GameObject(name).transform; t.SetParent(parent != null ? parent : _root, false); return t; }

        // ---------------------------------------------------------------- the park
        static void BuildPark(Mats m)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ArenaScene));
            foreach (var old in new[] { "Assets/Scenes/GameMaps/Manor.unity", "Assets/Scenes/GameMaps/Manor_NavMesh.asset" }) AssetDatabase.DeleteAsset(old);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ArenaScene); // save first so Fusion can bake network objects later

            // sunny afternoon: warm sun, sky-blue ambient, procedural sky
            var sun = Object.FindAnyObjectByType<Light>();
            sun.transform.rotation = Quaternion.Euler(52, -35, 0);
            sun.color = Hex("FFF1D6"); sun.intensity = 1.1f; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.55f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("A9D8F5"); RenderSettings.ambientEquatorColor = Hex("D6ECF2"); RenderSettings.ambientGroundColor = Hex("BBA98A");
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = Hex("CDEBFA");
            RenderSettings.fogStartDistance = 70; RenderSettings.fogEndDistance = 170;
            var sky = ShaderMat("WB_Sky", Shader.Find("Skybox/Procedural"), s =>
            {
                s.SetColor("_SkyTint", Hex("4F9FEF")); s.SetFloat("_AtmosphereThickness", 0.9f); s.SetFloat("_Exposure", 1.1f);
                s.SetColor("_GroundColor", Hex("BFE3F2")); s.SetFloat("_SunSize", 0.035f);
            });
            RenderSettings.skybox = sky; RenderSettings.sun = sun;
            var cam = Camera.main;
            cam.clearFlags = CameraClearFlags.Skybox; cam.fieldOfView = 50; cam.farClipPlane = 140;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var follow = cam.gameObject.AddComponent<FollowCamera>();
            follow.Offset = new Vector3(0, 15.5f, -10.5f);
            follow.ArenaCentre = Vector3.zero; follow.SnapTo(ParkLayout.Spawn(0, 0));
            BuildPost();

            _root = new GameObject("SplashLagoon").transform;

            BuildGround(m);
            BuildWater(m);
            BuildTower(m);
            BuildSlides(m);
            BuildJets(m);
            BuildBases(m);
            BuildDecor(m);
            BuildBoundary(m);

            // ---- the super bucket waiting on the deck
            var bucketView = Our("WB_Bucket", ParkLayout.BucketSpot, 0, m, _root, false);
            bucketView.name = "SuperBucket";
            foreach (var t in bucketView.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            bucketView.transform.localScale = Vector3.one * 1.4f;
            var glow = new GameObject("Glow").AddComponent<Light>(); glow.transform.SetParent(bucketView.transform, false);
            glow.transform.localPosition = Vector3.up * 0.6f; glow.type = LightType.Point; glow.range = 4f; glow.intensity = 2f; glow.color = Hex("FFE27A"); glow.shadows = LightShadows.None;
            SparkleLoop(bucketView.transform, m);
            bucketView.SetActive(false);

            // ---- systems
            var sys = new GameObject("Systems");
            sys.AddComponent<Fusion.NetworkObject>();
            var match = sys.AddComponent<MatchManager>();
            match.SeatPrefabs = Enumerable.Range(0, Seats.Length).Select(i => AssetDatabase.LoadAssetAtPath<NetworkFighter>($"{PChar}/PF_Seat{i}_{(i % 2 == 0 ? "Blue" : "Red")}.prefab")).ToArray();
            match.ArenaCentre = Vector3.zero; match.RoundSeconds = 180; match.TargetScore = 15; match.BucketView = bucketView;
            var balloons = sys.AddComponent<BalloonSystem>();
            balloons.BalloonPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Props}/WB_Balloon.fbx");
            balloons.TeamMaterials = m.Balloon;
            sys.AddComponent<ArenaSync>();
            var vfx = sys.AddComponent<VfxLibrary>(); vfx.StarMaterial = m.Star; vfx.SmokeMaterial = m.Smoke; vfx.SparkMaterial = m.Spark; vfx.RingMaterial = m.Ring;
            sys.AddComponent<Hud>();

            BakeNavMesh();

            EditorSceneManager.SaveScene(scene, ArenaScene);
            BuildMenuScene();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MenuScene, true), new EditorBuildSettingsScene(ArenaScene, true) };
            Fusion.Editor.NetworkProjectConfigUtilities.RebuildPrefabTable();
        }

        // ---- ground: one heightfield mesh (deck, pool basin, beach, lawn, shore into the sea), three materials by area
        static float OuterHeight(float x, float z)
        {
            float h = ParkLayout.GroundHeight(x, z);
            if (z < ParkLayout.MinZ) h = Mathf.Min(h, -1.4f * Mathf.Clamp01((ParkLayout.MinZ - z) / 5f));   // beach slopes into the sea
            return h;
        }

        static void BuildGround(Mats m)
        {
            float x0 = ParkLayout.MinX - 10, x1 = ParkLayout.MaxX + 10, z0 = ParkLayout.MinZ - 12, z1 = ParkLayout.MaxZ + 10, step = 0.5f;
            int nx = Mathf.RoundToInt((x1 - x0) / step) + 1, nz = Mathf.RoundToInt((z1 - z0) / step) + 1;
            var verts = new Vector3[nx * nz]; var uvs = new Vector2[nx * nz];
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
            {
                float x = x0 + i * step, z = z0 + j * step;
                verts[j * nx + i] = new Vector3(x, OuterHeight(x, z), z);
                uvs[j * nx + i] = new Vector2(x, z) * 0.25f;
            }
            var subs = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() }; // deck, pool, sand, grass
            for (int j = 0; j < nz - 1; j++) for (int i = 0; i < nx - 1; i++)
            {
                int a = j * nx + i, b = a + 1, c = a + nx, d = c + 1;
                Vector3 mid = (verts[a] + verts[d]) * 0.5f;
                int s;
                float nxp = (mid.x - ParkLayout.PoolCentre.x) / ParkLayout.PoolA, nzp = (mid.z - ParkLayout.PoolCentre.y) / ParkLayout.PoolB;
                if (nxp * nxp + nzp * nzp < 1.0f) s = 1;
                else if (mid.z < ParkLayout.MinZ + 6.5f) s = 2;
                else if (mid.x < ParkLayout.MinX - 0.5f || mid.x > ParkLayout.MaxX + 0.5f || mid.z > ParkLayout.MaxZ + 0.5f) s = 3;
                else s = 0;
                subs[s].AddRange(new[] { a, c, b, b, c, d });
            }
            var mesh = new Mesh { name = "WB_Ground", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = verts; mesh.uv = uvs; mesh.subMeshCount = 4;
            for (int k = 0; k < 4; k++) mesh.SetTriangles(subs[k], k);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            const string path = "Assets/Art/Environments/Waterpark/WB_Ground.asset";
            AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject("Ground"); go.transform.SetParent(_root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { m.Deck, m.PoolTile, m.Sand, m.Grass };
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.NavigationStatic);   // one unique mesh: no static batching

            // white coping ring round the pool's waterline (decor; follows the deck)
            var cope = new List<Vector3>(); var ctri = new List<int>();
            int seg = 256; float[] radii = { 0.935f, 0.97f, 1.0f, 1.035f, 1.075f };
            for (int k = 0; k <= seg; k++)
            {
                float a = k / (float)seg * Mathf.PI * 2;
                foreach (float rr in radii)
                {
                    float x = ParkLayout.PoolCentre.x + Mathf.Cos(a) * ParkLayout.PoolA * rr, z = ParkLayout.PoolCentre.y + Mathf.Sin(a) * ParkLayout.PoolB * rr;
                    float h = Mathf.Max(ParkLayout.GroundHeight(x, z), OuterHeight(x + 0.25f, z), OuterHeight(x - 0.25f, z), OuterHeight(x, z + 0.25f), OuterHeight(x, z - 0.25f));
                    cope.Add(new Vector3(x, h + 0.045f, z));
                }
                if (k < seg)
                    for (int r = 0; r < radii.Length - 1; r++)
                    {
                        int i0 = k * radii.Length + r, i1 = i0 + radii.Length;
                        ctri.AddRange(new[] { i0, i1, i0 + 1, i0 + 1, i1, i1 + 1 });
                    }
            }
            var cm = new Mesh { name = "WB_Coping" }; cm.SetVertices(cope); cm.SetTriangles(ctri, 0); cm.RecalculateNormals();
            const string cpath = "Assets/Art/Environments/Waterpark/WB_Coping.asset";
            AssetDatabase.DeleteAsset(cpath); AssetDatabase.CreateAsset(cm, cpath);
            var cg = new GameObject("PoolCoping"); cg.transform.SetParent(_root, false);
            cg.AddComponent<MeshFilter>().sharedMesh = cm;
            var cr = cg.AddComponent<MeshRenderer>(); cr.sharedMaterial = LitMat("WB_Coping", Shader.Find("Universal Render Pipeline/Lit"), Hex("FFFFFF"), null, 0.3f); cr.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---- water: pool surface (vertex alpha = depth, for the foamy rim) and the sea beyond the beach
        static void BuildWater(Mats m)
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            int rings = 22, seg = 64;
            v.Add(new Vector3(ParkLayout.PoolCentre.x, ParkLayout.WaterY, ParkLayout.PoolCentre.y)); c.Add(new Color(1, 1, 1, 1));
            for (int r = 1; r <= rings; r++)
                for (int k = 0; k < seg; k++)
                {
                    float a = k / (float)seg * Mathf.PI * 2, rr = r / (float)rings * 0.97f;
                    float x = ParkLayout.PoolCentre.x + Mathf.Cos(a) * ParkLayout.PoolA * rr, z = ParkLayout.PoolCentre.y + Mathf.Sin(a) * ParkLayout.PoolB * rr;
                    float depth = ParkLayout.WaterY - ParkLayout.GroundHeight(x, z);
                    v.Add(new Vector3(x, ParkLayout.WaterY, z)); c.Add(new Color(1, 1, 1, Mathf.Clamp01(depth / 0.6f)));
                }
            for (int k = 0; k < seg; k++) t.AddRange(new[] { 0, 1 + (k + 1) % seg, 1 + k });
            for (int r = 1; r < rings; r++)
                for (int k = 0; k < seg; k++)
                {
                    int a = 1 + (r - 1) * seg + k, b = 1 + (r - 1) * seg + (k + 1) % seg, cc = a + seg, d = b + seg;
                    t.AddRange(new[] { a, b, cc, b, d, cc });
                }
            var mesh = new Mesh { name = "WB_PoolWater" }; mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            const string path = "Assets/Art/Environments/Waterpark/WB_PoolWater.asset";
            AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject("PoolWater") { layer = 2 }; go.transform.SetParent(_root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r0 = go.AddComponent<MeshRenderer>(); r0.sharedMaterial = m.Water; r0.shadowCastingMode = ShadowCastingMode.Off;

            // the sea: a big grid south of the beach (alpha 0 at the shoreline for the foam line)
            var sv = new List<Vector3>(); var sc = new List<Color>(); var st = new List<int>();
            float x0 = ParkLayout.MinX - 60, x1 = ParkLayout.MaxX + 60, z0 = ParkLayout.MinZ - 60, z1 = ParkLayout.MinZ + 1.5f;
            int nx = 40, nz = 24;
            for (int j = 0; j <= nz; j++) for (int i = 0; i <= nx; i++)
            {
                float u = i / (float)nx, w = j / (float)nz;
                float z = Mathf.Lerp(z0, z1, Mathf.Pow(w, 0.35f)), x = Mathf.Lerp(x0, x1, u);
                float depth = -0.3f - OuterHeight(x, z);
                sv.Add(new Vector3(x, -0.3f, z)); sc.Add(new Color(1, 1, 1, Mathf.Clamp01(depth / 0.8f)));
            }
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
            {
                int a = j * (nx + 1) + i, b = a + 1, cc = a + nx + 1, d = cc + 1;
                st.AddRange(new[] { a, cc, b, b, cc, d });
            }
            var sea = new Mesh { name = "WB_Sea" }; sea.SetVertices(sv); sea.SetColors(sc); sea.SetTriangles(st, 0); sea.RecalculateNormals(); sea.RecalculateBounds();
            const string spath = "Assets/Art/Environments/Waterpark/WB_Sea.asset";
            AssetDatabase.DeleteAsset(spath); AssetDatabase.CreateAsset(sea, spath);
            var sg = new GameObject("Sea") { layer = 2 }; sg.transform.SetParent(_root, false);
            sg.AddComponent<MeshFilter>().sharedMesh = sea;
            var sr = sg.AddComponent<MeshRenderer>(); sr.sharedMaterial = m.Sea; sr.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---- the castle slide tower: our Blender model + simple colliders (deck, body, turrets, stairs ramp, deck rails)
        static void BuildTower(Mats m)
        {
            var tc = ParkLayout.TowerCentre; float H = ParkLayout.DeckY, R = ParkLayout.TowerHalf;
            var g = Group("SlideTower");
            var model = Our("WB_SlideTower", tc, 0, m, g, false);
            // the stairs make the model longer on one side: make sure they point north (+z)
            model.transform.position = tc;                               // the model's origin is the body's centre at ground level
            if (Bounds(model).center.z < tc.z) model.transform.rotation = Quaternion.Euler(0, 180, 0);   // stairs must point north (+z)
            Debug.Log($"[WB] Tower bounds {Bounds(model).min} .. {Bounds(model).max}");

            Box("Body", new Vector3(tc.x - R, -0.2f, tc.z - R), new Vector3(tc.x + R, H, tc.z + R), m.Palette, g, false);
            foreach (var sx in new[] { -1, 1 }) foreach (var sz in new[] { -1, 1 })
                Box("Turret", new Vector3(tc.x + sx * R - 0.62f, 0, tc.z + sz * R - 0.62f), new Vector3(tc.x + sx * R + 0.62f, H + 2.4f, tc.z + sz * R + 0.62f), m.Palette, g, false);
            Ramp("StairRamp", new Vector3(tc.x, H, tc.z + R), new Vector3(tc.x, 0, tc.z + R + ParkLayout.StairRun), ParkLayout.StairHalfWidth * 2, g);
            // deck rails (merlons) with gaps at the slide starts and the stairs; on "Ignore Raycast" so balloons fly over them
            void Rail(float xa, float za, float xb, float zb) => Box("Rail", new Vector3(Mathf.Min(xa, xb), H, Mathf.Min(za, zb)), new Vector3(Mathf.Max(xa, xb), H + 1.1f, Mathf.Max(za, zb)), m.Palette, g, false, 2);
            float s = tc.z - R, n = tc.z + R, w = tc.x - R, e = tc.x + R, th = 0.25f;
            Rail(w, s - th, w + 0.33f, s); Rail(-0.63f, s - th, 0.63f, s); Rail(e - 0.33f, s - th, e, s);
            Rail(w, n, -ParkLayout.StairHalfWidth - 0.05f, n + th); Rail(ParkLayout.StairHalfWidth + 0.05f, n, e, n + th);
            Rail(w - th, s, w, n); Rail(e, s, e + th, n);
        }

        // ---- slides: a U-channel swept along each ParkLayout slide path, on white supports
        static void BuildSlides(Mats m)
        {
            var g = Group("Slides");
            for (int sl = 0; sl < ParkLayout.SlideCount; sl++)
            {
                var v = new List<Vector3>(); var t = new List<int>();
                int n = 90, prof = 11;
                Vector2[] profile = new Vector2[prof];
                for (int k = 0; k < prof; k++)
                {
                    float a = Mathf.PI + Mathf.PI * k / (prof - 1);
                    profile[k] = new Vector2(Mathf.Cos(a) * 0.78f, Mathf.Sin(a) * 0.5f + 0.42f);
                }
                for (int i = 0; i <= n; i++)
                {
                    float u = Mathf.Lerp(-0.012f, 1f, i / (float)n);
                    Vector3 p = ParkLayout.SlidePoint(sl, Mathf.Max(0, u)) + (u < 0 ? ParkLayout.SlideTangent(sl, 0) * u * ParkLayout.SlideLength(sl) : Vector3.zero);
                    Vector3 tan = ParkLayout.SlideTangent(sl, Mathf.Clamp01(u));
                    Vector3 right = Vector3.Cross(Vector3.up, tan).normalized, up = Vector3.Cross(tan, right).normalized;
                    for (int k = 0; k < prof; k++) v.Add(p + right * profile[k].x + up * (profile[k].y - 0.05f));                       // inner
                    for (int k = 0; k < prof; k++) v.Add(p + right * profile[k].x * 1.1f + up * (profile[k].y * 1.0f - 0.15f));     // outer
                }
                int row = prof * 2;
                for (int i = 0; i < n; i++)
                    for (int k = 0; k < prof - 1; k++)
                    {
                        int a = i * row + k, b = a + 1, c = a + row, d = c + 1;
                        t.AddRange(new[] { a, b, c, b, d, c });                                   // inner faces up
                        int oa = a + prof, ob = b + prof, oc = c + prof, od = d + prof;
                        t.AddRange(new[] { oa, oc, ob, ob, oc, od });                             // outer faces down
                    }
                for (int i = 0; i < n; i++)
                    foreach (int k in new[] { 0, prof - 1 })                                          // lips
                    {
                        int a = i * row + k, c = a + row, oa = a + prof, oc = c + prof;
                        if (k == 0) t.AddRange(new[] { a, c, oa, oa, c, oc }); else t.AddRange(new[] { a, oa, c, oa, oc, c });
                    }
                var mesh = new Mesh { name = "WB_Slide" + sl }; mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
                string path = $"Assets/Art/Environments/Waterpark/WB_Slide{sl}.asset";
                AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh, path);
                var go = new GameObject("Slide" + sl) { layer = SlideLayer }; go.transform.SetParent(g, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = sl == 0 ? m.SlideA : m.SlideB;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;

                // supports every ~2.6 m where the slide is high above the ground
                float len = ParkLayout.SlideLength(sl);
                for (float d = 1.5f; d < len - 1f; d += 2.6f)
                {
                    var p = ParkLayout.SlidePoint(sl, d / len);
                    float ground = ParkLayout.GroundHeight(p.x, p.z);
                    if (p.y - ground < 0.9f) continue;
                    var col = GameObject.CreatePrimitive(PrimitiveType.Cylinder); col.name = "Support"; col.layer = SlideLayer;
                    col.transform.SetParent(go.transform, false);
                    col.transform.position = new Vector3(p.x, (p.y - 0.25f + ground) / 2, p.z);
                    col.transform.localScale = new Vector3(0.22f, (p.y - 0.25f - ground) / 2, 0.22f);
                    col.GetComponent<MeshRenderer>().sharedMaterial = LitMat("WB_White", Shader.Find("Universal Render Pipeline/Lit"), Hex("F7F4EC"), null, 0.3f);
                    GameObjectUtility.SetStaticEditorFlags(col, StaticEditorFlags.BatchingStatic);
                }
            }
        }

        // ---- fountain jets in the deck (nozzle + timed water column)
        static void BuildJets(Mats m)
        {
            var g = Group("FountainJets");
            for (int i = 0; i < ParkLayout.Jets.Length; i++)
            {
                var at = ParkLayout.Jets[i];
                var nozzle = Our("WB_JetNozzle", at, 0, m, g, false);
                var jet = new GameObject("Jet" + i); jet.transform.SetParent(g, false); jet.transform.position = at;
                var jf = jet.AddComponent<JetFountain>(); jf.Index = i;
                var corePivot = new GameObject("Core"); corePivot.transform.SetParent(jet.transform, false);
                var cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.DestroyImmediate(cyl.GetComponent<Collider>());
                cyl.transform.SetParent(corePivot.transform, false); cyl.transform.localPosition = new Vector3(0, 0.5f, 0); cyl.transform.localScale = new Vector3(1, 0.5f, 1);
                var cr = cyl.GetComponent<MeshRenderer>(); cr.sharedMaterial = m.JetWater; cr.shadowCastingMode = ShadowCastingMode.Off;
                jf.Core = corePivot.transform;
                jf.Column = Loop("Column", jet.transform, m.Spark, 0.5f, 0.8f, 0.2f, 0.4f, new Color(0.85f, 0.97f, 1f, 0.9f), 60f, 9f, 1.4f, 0.15f, 10);
                jf.Spray = Loop("Spray", jet.transform, m.Smoke, 0.6f, 1f, 0.6f, 1.2f, new Color(1f, 1f, 1f, 0.35f), 14f, 2f, -0.05f, 0.6f, 0);
                jf.Spray.transform.localPosition = Vector3.up * 2.6f;
                corePivot.SetActive(false);
            }
        }

        static ParticleSystem Loop(string name, Transform parent, Material mat, float life0, float life1, float size0, float size1, Color c, float rate, float speed, float gravity, float radius, float angle)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life0, life1); main.startSize = new ParticleSystem.MinMaxCurve(size0, size1);
            main.startSpeed = speed; main.startColor = c; main.gravityModifier = gravity; main.maxParticles = 150;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = angle; sh.radius = radius; sh.rotation = new Vector3(-90, 0, 0);
            var col = ps.colorOverLifetime; col.enabled = true;
            var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 0.6f), new GradientAlphaKey(0, 1) });
            col.color = gr;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
            return ps;
        }

        static void SparkleLoop(Transform parent, Mats m)
        {
            var ps = Loop("Sparkles", parent, m.Star, 0.6f, 1f, 0.15f, 0.3f, new Color(1f, 0.9f, 0.4f, 1f), 10f, 0.6f, -0.1f, 0.5f, 25);
            var main = ps.main; main.playOnAwake = true; main.simulationSpace = ParticleSystemSimulationSpace.Local;
            ps.transform.localPosition = Vector3.up * 0.4f;
        }

        // ---- team bases: refill station + zone, umbrellas, loungers and planters as cover, team flags
        static void BuildBases(Mats m)
        {
            for (int team = 0; team < 2; team++)
            {
                string tn = team == 0 ? "Blue" : "Red";
                float sx = team == 0 ? -1 : 1;
                var g = Group("Base_" + tn);
                var st = ParkLayout.RefillStation(team);
                Our("WB_RefillStation_" + tn, st, team == 0 ? 90 : 270, m, g, true, true);
                var zone = GameObject.CreatePrimitive(PrimitiveType.Cylinder); zone.name = "RefillZone"; Object.DestroyImmediate(zone.GetComponent<Collider>());
                zone.transform.SetParent(g, false); zone.transform.position = st + Vector3.up * 0.02f;
                zone.transform.localScale = new Vector3(ParkLayout.RefillRadius * 2, 0.005f, ParkLayout.RefillRadius * 2);
                var zr = zone.GetComponent<MeshRenderer>(); zr.sharedMaterial = team == 0 ? m.Zone0 : m.Zone1; zr.shadowCastingMode = ShadowCastingMode.Off;
                Our("WB_TeamFlag_" + tn, new Vector3(sx * 23.6f, 0, -5f), team == 0 ? 0 : 180, m, g, false);
                Our("WB_TeamFlag_" + tn, new Vector3(sx * 23.6f, 0, 8f), team == 0 ? 0 : 180, m, g, false);
                // cover
                Our("WB_Lounger_" + tn, new Vector3(sx * 15.5f, 0, -2.5f), 90, m, g);
                Our("WB_Lounger_" + tn, new Vector3(sx * 15.5f, 0, 5f), 90, m, g);
                Our("WB_Planter", new Vector3(sx * 12.8f, 0, 1.2f), 90, m, g);
                Our("WB_Planter", new Vector3(sx * 17.5f, 0, -7.5f), 0, m, g);
                Our("WB_Planter", new Vector3(sx * 17.5f, 0, 10.5f), 0, m, g);
                foreach (var z in new[] { -5.5f, 8.5f })
                {
                    var u = Our("WB_Umbrella_" + tn, new Vector3(sx * 19f, 0, z), 0, m, g, false);
                    var pole = Box("UmbrellaPole", new Vector3(sx * 19f - 0.12f, 0, z - 0.12f), new Vector3(sx * 19f + 0.12f, 2.2f, z + 0.12f), m.Palette, g, false);
                }
                Kit(Plat, "barrel", new Vector3(sx * 22.5f, 0, 3.8f), 20, 1.4f, g, true, true);
                Kit(Plat, "crate", new Vector3(sx * 22.4f, 0, -0.6f), 10, 1.3f, g, true, true);
            }
        }

        // ---- beach (south), lawns (north), pool toys, lifeguard, snack hut, palms
        static void BuildDecor(Mats m)
        {
            var beach = Group("Beach");
            Our("WB_SnackHut", new Vector3(0, 0, -12f), 180, m, beach);
            Our("WB_LifeguardChair", new Vector3(-10.5f, 0, -6.8f), 200, m, beach, true, true);
            foreach (var (x, z, c) in new[] { (-9f, -11.5f, "Yellow"), (9f, -11.5f, "Yellow"), (-15f, -12.5f, "Red"), (15f, -12.5f, "Blue") })
            {
                Our("WB_Umbrella_" + c, new Vector3(x, 0, z), 0, m, beach, false);
                Box("UmbrellaPole", new Vector3(x - 0.12f, 0, z - 0.12f), new Vector3(x + 0.12f, 2.2f, z + 0.12f), m.Palette, beach, false);
                Our("WB_Lounger_" + c, new Vector3(x + 1.6f, 0, z - 0.3f), 100, m, beach);
            }
            Our("WB_BeachBall", new Vector3(-5f, 0, -10.5f), 0, m, beach, false);
            Our("WB_BeachBall", new Vector3(19f, 0, -12f), 40, m, beach, false);
            var rnd = new System.Random(11);
            string[] palms = { "tree_palm", "tree_palmBend", "tree_palmTall", "tree_palmDetailedShort", "tree_palmDetailedTall", "tree_palmShort" };
            foreach (var (x, z) in new[] { (-22f, -13.5f), (-12f, -14.2f), (-4.5f, -14f), (5f, -14.3f), (12.5f, -13.8f), (22f, -13.2f),
                                            (-27f, 3f), (27f, -2f), (-27f, 14f), (27f, 15f), (-17f, 19.5f), (16f, 20f), (-6f, 21.5f), (7f, 22f) })
                Kit(Nature, palms[rnd.Next(palms.Length)], new Vector3(x, OuterHeight(x, z), z), (float)rnd.NextDouble() * 360f, 3.2f, beach, false);
            foreach (var (x, z, s) in new[] { (-20f, -10.5f, 2.2f), (-7f, -13f, 1.6f), (18f, -9.8f, 1.8f), (3f, -13.6f, 1.4f) })
                Kit(Nature, s > 1.7f ? "rock_largeA" : "rock_smallB", new Vector3(x, 0, z), x * 13, s, beach, true, true);

            var lawn = Group("Lawns");
            Our("WB_Fountain", new Vector3(-17f, 0, 15.5f), 0, m, lawn, true, true);
            Our("WB_Fountain", new Vector3(17f, 0, 15.5f), 0, m, lawn, true, true);
            Our("WB_SprayArch", new Vector3(-8f, 0, 15f), 0, m, lawn, false);
            Our("WB_SprayArch", new Vector3(8f, 0, 15f), 0, m, lawn, false);
            foreach (var x in new[] { -8f, 8f })
            {
                var spray = Loop("ArchSpray", lawn, m.Spark, 0.5f, 0.9f, 0.08f, 0.16f, new Color(0.8f, 0.95f, 1f, 0.9f), 40f, 2.5f, 1.2f, 1.4f, 15);
                spray.transform.position = new Vector3(x, 1.6f, 15f); spray.transform.rotation = Quaternion.Euler(180, 0, 0);
                var mm = spray.main; mm.playOnAwake = true;
            }
            foreach (var (x, z) in new[] { (-12f, 18f), (12f, 18f), (-22f, 18.5f), (22f, 18.5f), (-24f, -8f), (24f, 9f) })
                Kit(Nature, "plant_bushLarge", new Vector3(x, 0, z), x * 7, 2.4f, lawn, true, true);
            foreach (var (x, z) in new[] { (-14f, 16.8f), (14f, 16.8f), (-3.5f, 17.5f), (3.5f, 17.5f) })
                Kit(Nature, rnd.Next(2) == 0 ? "flower_redA" : "flower_yellowA", new Vector3(x, 0, z), x * 5, 2.4f, lawn, false);

            // pool toys bobbing on the water (no colliders)
            var toys = Group("PoolToys");
            foreach (var (name, x, z) in new[] { ("WB_SwimRing_Pink", -5f, -3f), ("WB_SwimRing_Yellow", 6f, -4.5f), ("WB_SwimRing_Green", -1.5f, 1.5f), ("WB_Duck", 1.5f, -3.5f), ("WB_Duck", -7f, 0.5f), ("WB_SwimRing_Red", 7.5f, 0.2f) })
            {
                var toy = Our(name, new Vector3(x, ParkLayout.WaterY - 0.08f, z), x * 30, m, toys, false, true, name.Contains("Duck") ? 0.9f : 1.3f);
                foreach (var t in toy.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
                toy.AddComponent<Bobber>().Seed = x * 0.37f + z;
            }
        }

        // ---- white picket fence round the park (not on the beach), invisible walls on every side
        static void BuildBoundary(Mats m)
        {
            var g = Group("Fence");
            float x0 = ParkLayout.MinX, x1 = ParkLayout.MaxX, z0 = ParkLayout.MinZ + 5.5f, z1 = ParkLayout.MaxZ;
            for (float x = x0 + 1; x < x1; x += 2) Our("WB_DeckFence", new Vector3(x, 0, z1), 0, m, g, false);
            for (float z = z0 + 1; z < z1; z += 2) { Our("WB_DeckFence", new Vector3(x0, 0, z), 90, m, g, false); Our("WB_DeckFence", new Vector3(x1, 0, z), 90, m, g, false); }
            int ign = 2;
            Box("Wall_N", new Vector3(x0 - 1, -2, z1), new Vector3(x1 + 1, 4, z1 + 0.5f), m.Palette, g, false, ign);
            Box("Wall_W", new Vector3(x0 - 0.5f, -2, ParkLayout.MinZ - 2), new Vector3(x0, 4, z1), m.Palette, g, false, ign);
            Box("Wall_E", new Vector3(x1, -2, ParkLayout.MinZ - 2), new Vector3(x1 + 0.5f, 4, z1), m.Palette, g, false, ign);
            Box("Wall_S", new Vector3(x0 - 1, -2, ParkLayout.MinZ - 0.5f), new Vector3(x1 + 1, 4, ParkLayout.MinZ), m.Palette, g, false, ign);
        }

        static void BakeNavMesh()
        {
            var navGo = new GameObject("NavMesh");
            var surface = navGo.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = ~((1 << Fighter.PlayerLayer) | (1 << SlideLayer));
            surface.BuildNavMesh();
            const string path = "Assets/Scenes/GameMaps/SplashLagoon_NavMesh.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(surface.navMeshData, path);
            var tri = UnityEngine.AI.NavMesh.CalculateTriangulation();
            Debug.Log($"[WB] NavMesh baked: {tri.vertices.Length} verts");
        }

        static void BuildPost()
        {
            const string path = "Assets/Settings/WB_SunnyVolume.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, path); }
            if (!profile.TryGet<Bloom>(out var bloom)) bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f); bloom.intensity.Override(0.35f); bloom.scatter.Override(0.6f); bloom.highQualityFiltering.Override(false);
            if (!profile.TryGet<Tonemapping>(out var tm)) tm = profile.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.Neutral);
            if (!profile.TryGet<ColorAdjustments>(out var ca)) ca = profile.Add<ColorAdjustments>(true);
            ca.saturation.Override(18f); ca.contrast.Override(10f); ca.postExposure.Override(-0.15f);
            if (!profile.TryGet<Vignette>(out var vg)) vg = profile.Add<Vignette>(true);
            vg.intensity.Override(0.16f); vg.color.Override(Hex("10304A"));
            EditorUtility.SetDirty(profile);
            var vol = new GameObject("Sunny (Bloom, Colour)").AddComponent<Volume>(); vol.isGlobal = true; vol.sharedProfile = profile;
        }

        static void BuildMenuScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var cam = Camera.main; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Hex("3FA9E8");
            new GameObject("Menu").AddComponent<MenuUI>();
            EditorSceneManager.SaveScene(scene, MenuScene);
        }

        // ---------------------------------------------------------------- audio
        static void BuildAudioBank()
        {
            const string path = "Assets/Resources/WB_AudioBank.asset";
            Directory.CreateDirectory("Assets/Resources");
            var bank = AssetDatabase.LoadAssetAtPath<WaterBalloonWar.Audio.AudioBank>(path);
            if (bank == null) { bank = ScriptableObject.CreateInstance<WaterBalloonWar.Audio.AudioBank>(); AssetDatabase.CreateAsset(bank, path); }
            AudioClip A(string n) => AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/{n}.wav");
            bank.Throw = A("SFX/WB_Throw"); bank.Pop = A("SFX/WB_Pop"); bank.Splash = A("SFX/WB_Splash"); bank.BigSplash = A("SFX/WB_BigSplash");
            bank.Hit = A("SFX/WB_Hit"); bank.Soaked = A("SFX/WB_Soaked"); bank.Dodge = A("SFX/WB_Dodge"); bank.Refill = A("SFX/WB_Refill");
            bank.Slide = A("SFX/WB_Slide"); bank.Bucket = A("SFX/WB_Bucket"); bank.Jet = A("SFX/WB_Jet"); bank.Ambience = A("SFX/WB_Ambience"); bank.Gull = A("SFX/WB_Gull");
            bank.Count = A("SFX/WB_Count"); bank.Go = A("SFX/WB_Go"); bank.Victory = A("SFX/WB_Victory"); bank.Defeat = A("SFX/WB_Defeat"); bank.Click = A("SFX/WB_Click");
            bank.MenuMusic = A("Music/WB_Menu"); bank.BattleMusic = A("Music/WB_Battle");
            int missing = new Object[] { bank.Throw, bank.Pop, bank.Splash, bank.BigSplash, bank.Hit, bank.Soaked, bank.Dodge, bank.Refill, bank.Slide, bank.Bucket,
                bank.Jet, bank.Ambience, bank.Gull, bank.Count, bank.Go, bank.Victory, bank.Defeat, bank.Click, bank.MenuMusic, bank.BattleMusic }.Count(o => o == null);
            if (missing > 0) Debug.LogWarning($"[WB] Audio bank: {missing} clip(s) missing — run Audio/generate_audio.py");
            EditorUtility.SetDirty(bank);
        }

        public static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
    }
}
