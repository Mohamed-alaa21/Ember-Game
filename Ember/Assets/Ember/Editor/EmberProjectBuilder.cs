using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;
using Ember.Core;
using Ember.Data;
using Ember.Player;
using Ember.UI;
using Ember.World;

namespace Ember.Editor
{
    /// <summary>
    /// One-click & batchmode project builder for Ember (Unity 6 Universal 2D + 3D GLB meshes).
    /// World & ground: forest.glb (Assets/Ember/Models/Forest + tiles textured from forest.glb).
    /// Playable character: flame_princess.glb (Assets/Ember/Models/FlamePrincess).
    /// Enemy: obsidian_warden_shadow_hunter.glb render + tangent normal map + rim/fracture shader.
    /// </summary>
    public static partial class EmberProjectBuilder
    {
        const string Root = "Assets/Ember";
        const string ArtZone1 = Root + "/Art/Zone1";
        const string ArtWardenParts = ArtZone1 + "/WardenParts";
        const string ArtChars = Root + "/Art/Characters";
        const string ArtTiles = Root + "/Art/Tiles";
        const string ArtProps = Root + "/Art/Props";
        const string ArtFX = Root + "/Art/FX";
        const string ModelsForest = Root + "/Models/Forest";
        const string ModelsForestTex = ModelsForest + "/Textures";
        const string ModelsFlame = Root + "/Models/FlamePrincess";
        const string AudioZone1 = Root + "/Audio/Zone1";
        const string MatDir = Root + "/Materials";
        const string TileAssetDir = Root + "/Tiles";
        const string ConfigDir = Root + "/Configs";
        const string StoryDir = Root + "/Configs/Story";
        const string PrefabDir = Root + "/Prefabs";
        const string SceneDir = Root + "/Scenes";
        const string BootScenePath = SceneDir + "/Boot.unity";
        const string Zone1ScenePath = SceneDir + "/Zone1_GrayEdge.unity";

        const float CameraZ = -24f;

        // 136 columns x 20 rows (~126 u playable from P=4 to X=130).
        // Legend: '#' solid ground (textured from forest.glb Floor), '-' floating bark/pine platform,
        // 'P' start, 'E' Ember (10), 'S' Dead Spirit (3), 'T' Thorn Barrier, 'L' Ember Lantern, 'X' Exit Portal.
        static readonly string[] Zone1Map =
        {
            "#......................................................................................................................................#",
            "#......................................................................................................................................#",
            "#......................................................................................................................................#",
            "#......................................................................................................................................#",
            "#......................................................................................................................................#",
            "#......................................................................................................................................#",
            "#......................................................................................................................................#",
            "#......................................................................................................................................#",
            "#......................................................................................................................................#",
            "#......................................................................................................................................#",
            "#......................................................................................................................................#",
            "#......................................................................................................................................#",
            "#.............................................................E........................................................................#",
            "#...........................................................----...E....................E...................E..........................#",
            "#................................................................#####.....S..........-----...............-----........................#",
            "#.........................................................E..#########...########..................E...................................#",
            "#...P...E...E........###....L.............E....S.....T...#############...#########.#..............####.#..L.............S....E....X....#",
            "################...###########.......#################################...######################...######################################",
            "################...###########.......#################################...######################...######################################",
            "################...###########.......#################################...######################...######################################",
        };

        // Explicit Warden patrol definitions (both placed AFTER Dead Spirit 2 on wide flat ground — SRS 4.2)
        static readonly (int x, int y, float minX, float maxX)[] WardenDefs =
        {
            (89, 3, 84.5f, 93.2f),
            (110, 3, 104.8f, 114.5f),
        };

        static readonly (int x, string text)[] TutorialHints =
        {
            (6,   "Move with A / D or Arrow keys. Jump with Space (hold for higher)."),
            (10,  "Embers restore +1 Flame. Your Flame is your light, health, and ability power."),
            (15,  "Jump the gap. Falling below the forest costs 1 Flame."),
            (27,  "Too wide to jump. Jump, then press Left Shift (or RB) to Dash across (-1 Flame)."),
            (43,  "A dormant Dead Spirit. Hold E (or Y/Triangle) within 1 u to Give a Spark (-2 Flame)."),
            (50,  "Obsidian thorns block the way. Press F or J (or X/Square) to cast Fireball (-1 Flame, needs 2+)."),
            (81,  "An Obsidian Warden. Dash past it, leap over via the root ledge, or hit it twice with Fireball to free it."),
            (118, "Awaken the final Dead Spirit to open the portal down into the roots."),
        };

        [MenuItem("Ember/Rebuild Complete Project (Boot + Zones 1-4)")]
        public static void BuildAllMenu()
        {
            BuildAllCore(captureDir: null);
            EditorUtility.DisplayDialog("Ember Build Complete",
                "Built Boot, Zone1_GrayEdge, Zone2_Hollow, Zone3_Bridges, and Zone4_HeartTree (with Hollow Sovereign boss fight) plus all 8 native Unity AnimatorControllers & keyframed .anim clips!\n\nOpen Boot.unity or any Zone scene and press Play!",
                "OK");
        }

        [MenuItem("Ember/Validate Zone 1 SRS Budget & Setup")]
        public static void ValidateMenu()
        {
            string report = ValidateZone1();
            Debug.Log(report);
            EditorUtility.DisplayDialog("Ember Zone 1 Validation", report, "OK");
        }

        /// <summary>Invoked via CLI: -executeMethod Ember.Editor.EmberProjectBuilder.BuildAllFromBatch</summary>
        public static void BuildAllFromBatch()
        {
            try
            {
                string captureDir = null;
                string[] args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length - 1; i++)
                {
                    if (args[i] == "-emberCaptureDir")
                        captureDir = args[i + 1];
                }

                BuildAllCore(captureDir);
                Debug.Log("[Ember] BATCH BUILD SUCCEEDED.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[Ember] BATCH BUILD FAILED: " + ex);
                EditorApplication.Exit(1);
            }
        }

        static void BuildAllCore(string captureDir)
        {
            EnsureFolders();
            ConfigureProjectSettings();
            ConfigureLayersAndPhysics();
            AssetDatabase.Refresh();

            var assets = ImportAllArtAndModels();
            var mats = CreateMaterials(assets);
            var tiles = CreateTileAssets(assets);
            var configs = CreateScriptableObjects();
            AssetDatabase.SaveAssets();
            var prefabs = CreatePrefabs(assets, mats, configs);
            AssetDatabase.SaveAssets();

            var anims = EmberAnimatorBuilder.BuildAllControllers();
            EmberAnimatorBuilder.AttachControllersToExistingPrefabs(anims);
            AssetDatabase.SaveAssets();

            BuildBootScene(assets, mats, anims);
            BuildZone1Scene(assets, mats, tiles, configs, prefabs);
            string z2Validation = BuildZone2Core(openWhenDone: false);
            string z3Validation = BuildZone3Core(openWhenDone: false);
            string z4Validation = BuildZone4Core(anims, openWhenDone: false);

            // Bind generated Unity AnimatorControllers onto all Zone 1-4 prefabs (including newly rebuilt Zone 2/3/4 prefabs!)
            EmberAnimatorBuilder.AttachControllersToExistingPrefabs(anims);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(BootScenePath, true),
                new EditorBuildSettingsScene(Zone1ScenePath, true),
                new EditorBuildSettingsScene(Zone2ScenePath, true),
                new EditorBuildSettingsScene(Zone3ScenePath, true),
                new EditorBuildSettingsScene(Zone4ScenePath, true),
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string validation = ValidateZone1();
            Debug.Log(validation);
            Debug.Log(z2Validation);
            Debug.Log(z3Validation);
            Debug.Log(z4Validation);

            if (!string.IsNullOrEmpty(captureDir))
                CaptureVerificationScreenshots(captureDir);

            EditorSceneManager.OpenScene(Zone1ScenePath, OpenSceneMode.Single);
        }

        static void EnsureFolders()
        {
            string[] dirs = { Root, MatDir, MatDir + "/Forest", MatDir + "/FlamePrincess", TileAssetDir, ConfigDir, StoryDir, PrefabDir, SceneDir };
            foreach (var d in dirs)
            {
                if (!AssetDatabase.IsValidFolder(d))
                {
                    string parent = Path.GetDirectoryName(d).Replace('\\', '/');
                    string leaf = Path.GetFileName(d);
                    AssetDatabase.CreateFolder(parent, leaf);
                }
            }
        }

        static void ConfigureProjectSettings()
        {
            PlayerSettings.companyName = "Ember Team";
            PlayerSettings.productName = "Ember";
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.runInBackground = true;
            QualitySettings.vSyncCount = 1;

            var urp = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Settings/UniversalRP.asset");
            if (urp != null && GraphicsSettings.defaultRenderPipeline == null)
            {
                GraphicsSettings.defaultRenderPipeline = urp;
                QualitySettings.renderPipeline = urp;
            }
        }

        static void ConfigureLayersAndPhysics()
        {
            var tagAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (tagAssets == null || tagAssets.Length == 0) return;
            var so = new SerializedObject(tagAssets[0]);

            var layersProp = so.FindProperty("layers");
            for (int i = 0; i < EmberLayers.AllPhysicsLayers.Length; i++)
            {
                int slot = 8 + i;
                if (slot < layersProp.arraySize)
                    layersProp.GetArrayElementAtIndex(slot).stringValue = EmberLayers.AllPhysicsLayers[i];
            }

            var sortProp = so.FindProperty("m_SortingLayers");
            var existingIds = new Dictionary<string, int>();
            for (int i = 0; i < sortProp.arraySize; i++)
            {
                var el = sortProp.GetArrayElementAtIndex(i);
                existingIds[el.FindPropertyRelative("name").stringValue] = el.FindPropertyRelative("uniqueID").intValue;
            }

            var desired = new List<string> { "Default" };
            desired.AddRange(EmberLayers.AllSortingLayers);
            sortProp.arraySize = desired.Count;
            for (int i = 0; i < desired.Count; i++)
            {
                string nm = desired[i];
                var el = sortProp.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("name").stringValue = nm;
                int uid = nm == "Default" ? 0 : (existingIds.TryGetValue(nm, out int old) && old != 0 ? old : (1000 + i * 37));
                el.FindPropertyRelative("uniqueID").intValue = uid;
                el.FindPropertyRelative("locked").boolValue = false;
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            int lPlayer = LayerMask.NameToLayer(EmberLayers.Player);
            int lGround = LayerMask.NameToLayer(EmberLayers.Ground);
            int lEnemy = LayerMask.NameToLayer(EmberLayers.Enemy);
            int lProj = LayerMask.NameToLayer(EmberLayers.Projectile);
            int lInter = LayerMask.NameToLayer(EmberLayers.Interactable);
            int lHaz = LayerMask.NameToLayer(EmberLayers.Hazard);

            if (lProj >= 0)
            {
                for (int layer = 0; layer < 32; layer++)
                {
                    bool shouldCollide = (layer == lEnemy || layer == lGround || layer == lInter);
                    Physics2D.IgnoreLayerCollision(lProj, layer, !shouldCollide);
                }
            }
            if (lPlayer >= 0 && lGround >= 0) Physics2D.IgnoreLayerCollision(lPlayer, lGround, false);
            if (lPlayer >= 0 && lEnemy >= 0) Physics2D.IgnoreLayerCollision(lPlayer, lEnemy, false);
            if (lPlayer >= 0 && lInter >= 0) Physics2D.IgnoreLayerCollision(lPlayer, lInter, false);
            if (lPlayer >= 0 && lHaz >= 0) Physics2D.IgnoreLayerCollision(lPlayer, lHaz, false);
        }

        // ---------------- Art & 3D Model Imports ----------------

        class RigData
        {
            public Mesh mesh;
            public string[] boneNames;
            public int[] boneParents;
            public Vector3[] boneRestPos;
        }

        class ArtBundle
        {
            public GameObject forestFloorModel, forestTreesModel, forestUndergrowthModel;
            public RigData flamePrincessRig;
            public Texture2D[] forestTextures = new Texture2D[7];

            public Sprite rocks, thorns, portal, warden;
            public Sprite wardenCloak, wardenLegBack, wardenLegFront, wardenTorso, wardenHead, wardenArm, wardenSword;
            public Sprite swordSlash;
            public Sprite[] spiritFrames;
            public Sprite deadDormant, deadAwake, freedSpirit;
            public Sprite emberOrb, fireball, softGlow, spark, glassShard, ring, fogBand, skyGrad;
            public Sprite flowerA, flowerB, lanternPost, shrine, footprints, grassTuft, rootArch, mushA, mushB;
            public Sprite forestFern, forestBush, forestSpruce;
            public Sprite tileTopMid, tileTopLeft, tileTopRight, tileTopSingle;
            public Sprite tileFillA, tileFillB, tileSideLeft, tileSideRight;
            public Sprite tilePlatLeft, tilePlatMid, tilePlatRight;
            public PhysicsMaterial2D noFriction;
        }

        static ArtBundle ImportAllArtAndModels()
        {
            var b = new ArtBundle();
            var bot = new Vector2(0.5f, 0f);
            var mid = new Vector2(0.5f, 0.5f);

            // Configure & load 3D forest.glb OBJs + lossless ZBrush vertex-colored flame_princess_highpole.glb mesh!
            b.forestFloorModel = ImportModelObj(ModelsForest + "/forest_floor.obj", calcNormals: false);
            b.forestTreesModel = ImportModelObj(ModelsForest + "/forest_trees.obj", calcNormals: false);
            b.forestUndergrowthModel = ImportModelObj(ModelsForest + "/forest_undergrowth.obj", calcNormals: false);
            b.flamePrincessRig = LoadOrBuildSkinnedFlameRig();

            // Configure embedded textures extracted from forest.glb
            for (int i = 0; i < 7; i++)
            {
                string tp = $"{ModelsForestTex}/forest_tex_{i}.png";
                var imp = AssetImporter.GetAtPath(tp) as TextureImporter;
                if (imp != null)
                {
                    imp.textureType = TextureImporterType.Default;
                    imp.wrapMode = TextureWrapMode.Repeat;
                    imp.filterMode = FilterMode.Bilinear;
                    imp.mipmapEnabled = true;
                    imp.alphaIsTransparency = (i >= 1 && i <= 4);
                    imp.maxTextureSize = 1024;
                    imp.SaveAndReimport();
                }
                b.forestTextures[i] = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
            }

            // Sprites from obsidian_warden (7 articulated body parts + normal maps!) & forest renders
            b.rocks = ImportSprite(ArtZone1 + "/rocks.png", 2.2f, bot, true);
            b.thorns = ImportSprite(ArtZone1 + "/thorn_barrier.png", 3.3f, bot, true);
            b.portal = ImportSprite(ArtZone1 + "/exit_portal.png", 3.8f, bot, true);
            b.warden = ImportSprite(ArtZone1 + "/warden.png", 2.35f, bot, true);

            const float wardenPpu = 476f / 2.35f; // exact shared PPU so all 7 parts align seamlessly
            b.wardenCloak    = ImportSpritePpu(ArtWardenParts + "/warden_cloak.png",     wardenPpu, new Vector2(0.1639f, 0.8958f), true);
            b.wardenLegBack  = ImportSpritePpu(ArtWardenParts + "/warden_leg_back.png",  wardenPpu, new Vector2(0.6173f, 0.8138f), true);
            b.wardenLegFront = ImportSpritePpu(ArtWardenParts + "/warden_leg_front.png", wardenPpu, new Vector2(0.4944f, 0.8138f), true);
            b.wardenTorso    = ImportSpritePpu(ArtWardenParts + "/warden_torso.png",     wardenPpu, new Vector2(0.4173f, 0.5220f), true);
            b.wardenHead     = ImportSpritePpu(ArtWardenParts + "/warden_head.png",      wardenPpu, new Vector2(0.4252f, 0.2741f), true);
            b.wardenArm      = ImportSpritePpu(ArtWardenParts + "/warden_arm.png",       wardenPpu, new Vector2(0.5484f, 0.8095f), true);
            b.wardenSword    = ImportSpritePpu(ArtWardenParts + "/warden_sword.png",     wardenPpu, new Vector2(0.8391f, 0.8702f), true);
            b.swordSlash     = ImportSprite(ArtFX + "/fx_sword_slash.png", 2.15f, new Vector2(0.66f, 0.5f), false);

            // Keep original Spirit sprite sheet imported for optional NFR-09 swap
            b.spiritFrames = ImportSpriteSheet(ArtChars + "/spirit_sheet.png", 8, 128, 160, 128f, new Vector2(0.5f, 0.12f));
            b.deadDormant = ImportSprite(ArtChars + "/dead_spirit_dormant.png", 1.85f, bot, true);
            b.deadAwake = ImportSprite(ArtChars + "/dead_spirit_awake.png", 1.95f, bot, true);
            b.freedSpirit = ImportSprite(ArtChars + "/freed_spirit.png", 1.15f, mid, false);

            // FX
            b.emberOrb = ImportSprite(ArtFX + "/ember_orb.png", 0.78f, mid, false);
            b.fireball = ImportSprite(ArtFX + "/fireball.png", 0.76f, new Vector2(0.68f, 0.5f), false);
            b.softGlow = ImportSprite(ArtFX + "/fx_soft_glow.png", 1.0f, mid, false);
            b.spark = ImportSprite(ArtFX + "/fx_spark.png", 0.5f, mid, false);
            b.glassShard = ImportSprite(ArtFX + "/fx_glass_shard.png", 0.5f, mid, false);
            b.ring = ImportSprite(ArtFX + "/fx_ring.png", 2.0f, mid, false);
            b.fogBand = ImportSprite(ArtFX + "/fx_fog_band.png", 4.5f, mid, false);
            b.skyGrad = ImportSprite(ArtFX + "/sky_gradient.png", 22.0f, mid, false);

            // Props (including ferns, bushes & spruce branches straight from forest.glb!)
            b.forestFern = ImportSprite(ArtProps + "/forest_fern.png", 0.92f, bot, true);
            b.forestBush = ImportSprite(ArtProps + "/forest_bush.png", 1.15f, bot, true);
            b.forestSpruce = ImportSprite(ArtProps + "/forest_spruce_branch.png", 1.10f, mid, true);
            b.flowerA = ImportSprite(ArtProps + "/prop_flower_a.png", 0.75f, bot, true);
            b.flowerB = ImportSprite(ArtProps + "/prop_flower_b.png", 0.72f, bot, true);
            b.lanternPost = ImportSprite(ArtProps + "/prop_lantern_post.png", 2.65f, new Vector2(0.42f, 0f), true);
            b.shrine = ImportSprite(ArtProps + "/prop_shrine.png", 3.2f, bot, true);
            b.footprints = ImportSprite(ArtProps + "/prop_footprints.png", 0.36f, mid, false);
            b.grassTuft = ImportSprite(ArtProps + "/prop_grass_tuft.png", 0.58f, bot, true);
            b.rootArch = ImportSprite(ArtProps + "/prop_root_arch.png", 1.45f, bot, true);
            b.mushA = ImportSprite(ArtProps + "/prop_mushrooms_a.png", 0.62f, bot, true);
            b.mushB = ImportSprite(ArtProps + "/prop_mushrooms_b.png", 0.56f, bot, true);

            // Seamless 64x64 tiles textured directly from forest.glb Floor + bark!
            b.tileTopMid = ImportTileSprite(ArtTiles + "/tile_top_mid.png");
            b.tileTopLeft = ImportTileSprite(ArtTiles + "/tile_top_left.png");
            b.tileTopRight = ImportTileSprite(ArtTiles + "/tile_top_right.png");
            b.tileTopSingle = ImportTileSprite(ArtTiles + "/tile_top_single.png");
            b.tileFillA = ImportTileSprite(ArtTiles + "/tile_fill_a.png");
            b.tileFillB = ImportTileSprite(ArtTiles + "/tile_fill_b.png");
            b.tileSideLeft = ImportTileSprite(ArtTiles + "/tile_side_left.png");
            b.tileSideRight = ImportTileSprite(ArtTiles + "/tile_side_right.png");
            b.tilePlatLeft = ImportTileSprite(ArtTiles + "/tile_plat_left.png");
            b.tilePlatMid = ImportTileSprite(ArtTiles + "/tile_plat_mid.png");
            b.tilePlatRight = ImportTileSprite(ArtTiles + "/tile_plat_right.png");

            string pmPath = MatDir + "/NoFriction.physicsMaterial2D";
            b.noFriction = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(pmPath);
            if (b.noFriction == null)
            {
                b.noFriction = new PhysicsMaterial2D("NoFriction") { friction = 0f, bounciness = 0f };
                AssetDatabase.CreateAsset(b.noFriction, pmPath);
            }
            return b;
        }

        static GameObject ImportModelObj(string path, bool calcNormals)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("Missing converted 3D model: " + path);
            var mi = AssetImporter.GetAtPath(path) as ModelImporter;
            if (mi != null)
            {
                mi.globalScale = 1f;
                mi.useFileScale = false;
                mi.importNormals = calcNormals ? ModelImporterNormals.Calculate : ModelImporterNormals.Import;
                mi.importAnimation = false;
                mi.importCameras = false;
                mi.importLights = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.indexFormat = ModelImporterIndexFormat.UInt32;
                mi.meshCompression = ModelImporterMeshCompression.Low;
                mi.SaveAndReimport();
            }
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) throw new Exception("Failed to load 3D model asset: " + path);
            return go;
        }

        static Texture2D ImportNormalTexture(string path)
        {
            if (!File.Exists(path)) return null;
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return null;
            imp.textureType = TextureImporterType.NormalMap;
            imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Bilinear;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.maxTextureSize = 2048;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Sprite ImportSprite(string path, float heightUnits, Vector2 pivot, bool attachNormal)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("Missing art sprite: " + path);
            Texture2D normalTex = attachNormal ? ImportNormalTexture(Path.ChangeExtension(path, null) + "_normal.png") : null;

            int pxH = ReadPngHeight(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            var s = new TextureImporterSettings();
            imp.ReadTextureSettings(s);
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            s.spritePivot = pivot;
            s.spritePixelsPerUnit = pxH / Mathf.Max(0.05f, heightUnits);
            s.spriteMeshType = SpriteMeshType.FullRect;
            imp.SetTextureSettings(s);
            imp.filterMode = FilterMode.Bilinear;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.maxTextureSize = 2048;
            if (normalTex != null)
            {
                imp.secondarySpriteTextures = new[]
                {
                    new SecondarySpriteTexture { name = "_NormalMap", texture = normalTex }
                };
            }
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static Sprite ImportTileSprite(string path)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("Missing tile sprite: " + path);
            Texture2D normalTex = ImportNormalTexture(Path.ChangeExtension(path, null) + "_normal.png");
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            var s = new TextureImporterSettings();
            imp.ReadTextureSettings(s);
            s.spriteAlignment = (int)SpriteAlignment.Center;
            s.spritePivot = new Vector2(0.5f, 0.5f);
            s.spritePixelsPerUnit = 64f;
            s.spriteMeshType = SpriteMeshType.FullRect;
            imp.SetTextureSettings(s);
            imp.filterMode = FilterMode.Bilinear;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            if (normalTex != null)
            {
                imp.secondarySpriteTextures = new[]
                {
                    new SecondarySpriteTexture { name = "_NormalMap", texture = normalTex }
                };
            }
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static Sprite[] ImportSpriteSheet(string path, int count, int frameW, int frameH, float ppu, Vector2 pivot)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Multiple;
            imp.spritePixelsPerUnit = ppu;
            imp.filterMode = FilterMode.Bilinear;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.SaveAndReimport();

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
            dp.InitSpriteEditorDataProvider();

            var rects = new SpriteRect[count];
            for (int i = 0; i < count; i++)
            {
                rects[i] = new SpriteRect
                {
                    name = $"spirit_{i}",
                    spriteID = GUID.Generate(),
                    rect = new Rect(i * frameW, 0, frameW, frameH),
                    alignment = SpriteAlignment.Custom,
                    pivot = pivot,
                };
            }
            dp.SetSpriteRects(rects);
            dp.Apply();
            imp.SaveAndReimport();

            var loaded = AssetDatabase.LoadAllAssetsAtPath(path);
            var list = new List<Sprite>();
            foreach (var obj in loaded)
                if (obj is Sprite sp) list.Add(sp);
            list.Sort((a, c) => string.CompareOrdinal(a.name, c.name));
            return list.ToArray();
        }

        static int ReadPngHeight(string path)
        {
            using (var fs = File.OpenRead(path))
            {
                byte[] buf = new byte[24];
                if (fs.Read(buf, 0, 24) < 24) return 256;
                return (buf[20] << 24) | (buf[21] << 16) | (buf[22] << 8) | buf[23];
            }
        }

        static Sprite ImportSpritePpu(string path, float ppu, Vector2 pivot, bool attachNormal)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("Missing articulated sprite part: " + path);
            Texture2D normalTex = attachNormal ? ImportNormalTexture(Path.ChangeExtension(path, null) + "_normal.png") : null;
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            var s = new TextureImporterSettings();
            imp.ReadTextureSettings(s);
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            s.spritePivot = pivot;
            s.spritePixelsPerUnit = ppu;
            s.spriteMeshType = SpriteMeshType.FullRect;
            imp.SetTextureSettings(s);
            imp.filterMode = FilterMode.Bilinear;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.maxTextureSize = 2048;
            if (normalTex != null)
            {
                imp.secondarySpriteTextures = new[]
                {
                    new SecondarySpriteTexture { name = "_NormalMap", texture = normalTex }
                };
            }
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Builds a native smooth-skinned 11-bone Unity Mesh asset from
        /// flame_princess_highpoly_rig.bytes preserving 100% of ZBrush positions, normals,
        /// per-vertex COLOR_0 polypaint colors, and linear blend BoneWeights.</summary>
        static RigData LoadOrBuildSkinnedFlameRig()
        {
            string binPath = ModelsFlame + "/flame_princess_highpoly_rig.bytes";
            string meshPath = ModelsFlame + "/FlamePrincess_HighPoly_Rig.asset";
            if (!File.Exists(binPath))
                throw new FileNotFoundException("Missing skinned binary rig: " + binPath);

            var data = new RigData();
            Vector3[] verts, norms;
            Color32[] cols;
            BoneWeight[] weights;
            Matrix4x4[] bindposes;
            int[] tris;

            using (var fs = File.OpenRead(binPath))
            using (var br = new BinaryReader(fs))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length < 4 || magic[0] != 'E' || magic[1] != 'M' || magic[2] != 'B' || magic[3] != 'S')
                    throw new Exception("Invalid magic header in " + binPath);

                int vCount = (int)br.ReadUInt32();
                int iCount = (int)br.ReadUInt32();
                int bCount = (int)br.ReadUInt32();

                data.boneNames = new string[bCount];
                data.boneParents = new int[bCount];
                data.boneRestPos = new Vector3[bCount];
                bindposes = new Matrix4x4[bCount];

                for (int b = 0; b < bCount; b++)
                {
                    int nameLen = br.ReadByte();
                    data.boneNames[b] = Encoding.UTF8.GetString(br.ReadBytes(nameLen));
                    data.boneParents[b] = br.ReadInt32();
                    var rp = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    data.boneRestPos[b] = rp;
                    bindposes[b] = Matrix4x4.Translate(-rp);
                }

                verts = new Vector3[vCount];
                norms = new Vector3[vCount];
                cols = new Color32[vCount];
                weights = new BoneWeight[vCount];
                tris = new int[iCount];

                for (int i = 0; i < vCount; i++)
                    verts[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < vCount; i++)
                    norms[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < vCount; i++)
                    cols[i] = new Color32(br.ReadByte(), br.ReadByte(), br.ReadByte(), br.ReadByte());

                byte[] b0 = br.ReadBytes(vCount);
                byte[] b1 = br.ReadBytes(vCount);
                float[] w0 = new float[vCount];
                float[] w1 = new float[vCount];
                for (int i = 0; i < vCount; i++) w0[i] = br.ReadSingle();
                for (int i = 0; i < vCount; i++) w1[i] = br.ReadSingle();
                for (int i = 0; i < vCount; i++)
                {
                    weights[i] = new BoneWeight
                    {
                        boneIndex0 = b0[i],
                        boneIndex1 = b1[i],
                        weight0 = w0[i],
                        weight1 = w1[i],
                    };
                }

                for (int i = 0; i < iCount; i++)
                    tris[i] = (int)br.ReadUInt32();
            }

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
            {
                mesh = new Mesh { name = "FlamePrincess_HighPoly_Rig" };
                AssetDatabase.CreateAsset(mesh, meshPath);
            }
            else
            {
                mesh.Clear();
            }
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetColors(cols);
            mesh.boneWeights = weights;
            mesh.bindposes = bindposes;
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();
            data.mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            Debug.Log($"[Ember] Built native 11-bone skinned mesh {meshPath}: {verts.Length} verts, {tris.Length / 3} tris, {data.boneNames.Length} bones.");
            return data;
        }

        static GameObject BuildRiggedFlamePrincess(
            Transform parent, string name, RigData rig, ArtBundle art, MaterialBundle mats,
            bool titleIdleOnly, out SkinnedMeshRenderer smr, out FlamePrincessAnimator anim)
        {
            var root = new GameObject(name);
            if (parent != null) root.transform.SetParent(parent, false);

            int bCount = rig.boneNames.Length;
            var boneTfs = new Transform[bCount];
            for (int i = 0; i < bCount; i++)
            {
                var bGo = new GameObject("Bone_" + rig.boneNames[i]);
                int pIdx = rig.boneParents[i];
                if (pIdx < 0)
                {
                    bGo.transform.SetParent(root.transform, false);
                    bGo.transform.localPosition = rig.boneRestPos[i];
                }
                else
                {
                    bGo.transform.SetParent(boneTfs[pIdx], false);
                    bGo.transform.localPosition = rig.boneRestPos[i] - rig.boneRestPos[pIdx];
                }
                bGo.transform.localRotation = Quaternion.identity;
                bGo.transform.localScale = Vector3.one;
                boneTfs[i] = bGo.transform;
            }

            var meshGo = new GameObject("Mesh");
            meshGo.transform.SetParent(root.transform, false);
            smr = meshGo.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = rig.mesh;
            smr.bones = boneTfs;
            smr.rootBone = boneTfs[0];
            smr.sharedMaterial = mats.flameHighPolyMat;
            smr.localBounds = new Bounds(new Vector3(0f, 0.52f, 0f), new Vector3(1.25f, 1.45f, 1.25f));
            smr.updateWhenOffscreen = true;
            smr.sortingLayerName = EmberLayers.SortCharacters;
            smr.sortingOrder = 10;
            smr.shadowCastingMode = ShadowCastingMode.Off;
            smr.receiveShadows = false;

            anim = root.AddComponent<FlamePrincessAnimator>();
            anim.titleIdleOnly = titleIdleOnly;
            anim.hips     = boneTfs[0];
            anim.torso    = boneTfs[1];
            anim.head     = boneTfs[2];
            anim.hairMain = boneTfs[3];
            anim.bangL    = boneTfs[4];
            anim.bangR    = boneTfs[5];
            anim.armL     = boneTfs[6];
            anim.armR     = boneTfs[7];
            anim.skirt    = boneTfs[8];
            anim.legFront = boneTfs[9];
            anim.legBack  = boneTfs[10];

            if (!titleIdleOnly)
            {
                // Blazing palm cast flare & shockwave ring positioned directly in front of her extended hands!
                var flareGo = new GameObject("CastHandFlare");
                flareGo.transform.SetParent(anim.torso, false);
                flareGo.transform.localPosition = new Vector3(0f, 0.06f, -0.34f);
                var flareSr = flareGo.AddComponent<SpriteRenderer>();
                flareSr.sprite = art.softGlow;
                flareSr.sharedMaterial = mats.unlitSprite;
                flareSr.color = new Color(1f, 0.88f, 0.48f, 0f);
                flareSr.sortingLayerName = EmberLayers.SortFX;
                flareSr.sortingOrder = 15;
                anim.castFlareRenderer = flareSr;

                var ringGo = new GameObject("CastBlastRing");
                ringGo.transform.SetParent(anim.torso, false);
                ringGo.transform.localPosition = new Vector3(0f, 0.06f, -0.38f);
                var ringSr = ringGo.AddComponent<SpriteRenderer>();
                ringSr.sprite = art.ring;
                ringSr.sharedMaterial = mats.unlitSprite;
                ringSr.color = new Color(1f, 0.56f, 0.16f, 0f);
                ringSr.sortingLayerName = EmberLayers.SortFX;
                ringSr.sortingOrder = 14;
                anim.castRingRenderer = ringSr;

                // Subtle golden ember sparks kicked up from her boots on run strides, jumps & landings!
                var footPs = AddSimpleParticles(root, "FootstepSparks", mats.particleSpark, new Color(1f, 0.78f, 0.30f, 0.9f),
                    0f, 0.22f, 0.46f, 0.04f, 0.11f, 0.4f, 1.5f, EmberLayers.SortFX, 6, worldSpace: true, grav: -0.2f);
                footPs.transform.localPosition = new Vector3(0f, 0.03f, 0f);
                anim.footstepSparks = footPs;
            }

            return root;
        }

        // ---------------- Materials ----------------

        class MaterialBundle
        {
            public Dictionary<string, Material> forestMats = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            public Material flameHighPolyMat;
            public Material worldRestore;
            public Material foliageRestore;
            public Material wardenLit;
            public Material unlitSprite;
            public Material particleGlow;
            public Material particleSpark;
            public Material particleShard;
        }

        static MaterialBundle CreateMaterials(ArtBundle art)
        {
            Shader shMeshRestore = Shader.Find("Ember/URP2D/Mesh-Lit-ColorRestore");
            if (shMeshRestore == null) throw new Exception("Shader not found: Ember/URP2D/Mesh-Lit-ColorRestore");
            Shader shFlameChar = Shader.Find("Ember/URP2D/FlamePrincess-Lit");
            if (shFlameChar == null) throw new Exception("Shader not found: Ember/URP2D/FlamePrincess-Lit");
            Shader shRestore = Shader.Find("Ember/URP2D/Sprite-Lit-ColorRestore");
            if (shRestore == null) throw new Exception("Shader not found: Ember/URP2D/Sprite-Lit-ColorRestore");
            Shader shWarden = Shader.Find("Ember/URP2D/Warden-Lit");
            if (shWarden == null) throw new Exception("Shader not found: Ember/URP2D/Warden-Lit");
            Shader shUnlit = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");

            var m = new MaterialBundle();

            // 8 real forest.glb materials using Mesh-Lit-ColorRestore (grayscale -> lush green/brown circles!)
            var forestSpecs = new (string key, int texIdx, Color baseCol, float cutoff, float sway, float minFloor)[]
            {
                ("Floor",           0, new Color(0.96f, 0.98f, 0.90f, 1f), 0.00f, 0.00f, 0.28f),
                ("Green_Elka",      1, new Color(0.92f, 1.00f, 0.88f, 1f), 0.34f, 0.08f, 0.25f),
                ("Green_sosna_001", 1, new Color(0.60f, 0.72f, 0.58f, 1f), 0.34f, 0.07f, 0.24f),
                ("Kust_1",          2, new Color(0.90f, 0.96f, 0.86f, 1f), 0.24f, 0.05f, 0.26f),
                ("Kust_2",          3, new Color(0.94f, 1.00f, 0.90f, 1f), 0.30f, 0.05f, 0.26f),
                ("Paporotnik",      4, new Color(0.95f, 1.02f, 0.88f, 1f), 0.30f, 0.06f, 0.27f),
                ("Wood_tree_001",   5, new Color(0.56f, 0.48f, 0.40f, 1f), 0.00f, 0.00f, 0.22f),
                ("Wood_tree_002",   6, new Color(0.76f, 0.68f, 0.58f, 1f), 0.00f, 0.00f, 0.24f),
            };
            foreach (var sp in forestSpecs)
            {
                var mat = SaveMat("Forest/Mat_Forest_" + sp.key, shMeshRestore, x =>
                {
                    x.SetTexture("_MainTex", art.forestTextures[sp.texIdx]);
                    x.SetColor("_BaseColor", sp.baseCol);
                    x.SetFloat("_Cutoff", sp.cutoff);
                    x.SetColor("_GrayTint", new Color(0.70f, 0.76f, 0.86f, 1f));
                    x.SetFloat("_SaturationBoost", 1.48f);
                    x.SetFloat("_EdgeWidth", 2.5f);
                    x.SetColor("_EdgeGlowColor", new Color(0.42f, 0.98f, 0.88f, 1f));
                    x.SetColor("_FogColor", new Color(0.082f, 0.110f, 0.165f, 1f));
                    x.SetFloat("_FogStartZ", 6.5f);
                    x.SetFloat("_FogEndZ", 42.0f);
                    x.SetFloat("_FogMax", 0.72f);
                    x.SetFloat("_WindSway", sp.sway);
                    x.SetFloat("_DepthRestoreMix", 0.26f);
                    x.SetFloat("_MinLightFloor", sp.minFloor);
                });
                m.forestMats[sp.key] = mat;
            }

            // High-poly ZBrush vertex-colored Flame Princess material (flame_princess_highpole.glb)
            m.flameHighPolyMat = SaveMat("FlamePrincess/Mat_FP_HighPoly", shFlameChar, x =>
            {
                x.SetColor("_BaseColor", Color.white);
                x.SetFloat("_UseVertexColor", 1.0f);
                x.SetFloat("_EmissiveStrength", 0.44f);
                x.SetColor("_RimColor", new Color(1.0f, 0.90f, 0.48f, 1f));
                x.SetFloat("_RimStrength", 0.78f);
                x.SetFloat("_RimPower", 2.35f);
                x.SetFloat("_FlameLevel", 0.58f);
                x.SetFloat("_HitFlash", 0f);
            });

            // 2D URP materials
            m.worldRestore = SaveMat("Mat_WorldColorRestore", shRestore, mat =>
            {
                mat.SetColor("_GrayTint", new Color(0.76f, 0.80f, 0.88f, 1f));
                mat.SetFloat("_SaturationBoost", 1.38f);
                mat.SetFloat("_EdgeWidth", 2.2f);
                mat.SetColor("_EdgeGlowColor", new Color(0.42f, 0.98f, 0.88f, 1f));
                mat.SetFloat("_WindSway", 0f);
                mat.SetFloat("_ParallaxRestoreScale", 0f);
            });

            m.foliageRestore = SaveMat("Mat_FoliageColorRestore", shRestore, mat =>
            {
                mat.SetColor("_GrayTint", new Color(0.72f, 0.78f, 0.86f, 1f));
                mat.SetFloat("_SaturationBoost", 1.48f);
                mat.SetFloat("_EdgeWidth", 2.2f);
                mat.SetColor("_EdgeGlowColor", new Color(0.50f, 1.0f, 0.86f, 1f));
                mat.SetFloat("_WindSway", 0.07f);
                mat.SetFloat("_WindSpeed", 2.0f);
                mat.SetFloat("_ParallaxRestoreScale", 0f);
            });

            m.wardenLit = SaveMat("Mat_WardenObsidian", shWarden, mat =>
            {
                mat.SetColor("_RimColor", new Color(0.68f, 0.82f, 1.0f, 1f));
                mat.SetColor("_WarmRimColor", new Color(1.0f, 0.70f, 0.36f, 1f));
                mat.SetFloat("_RimThickness", 2.8f);
                mat.SetFloat("_BaseRim", 0.38f);
                mat.SetFloat("_FlameRim", 1.25f);
            });

            m.unlitSprite = SaveMat("Mat_UnlitEmissive", shUnlit, mat => mat.SetColor("_Color", Color.white));
            m.particleGlow = SaveMat("Mat_ParticleGlow", shUnlit, mat => { mat.mainTexture = art.softGlow.texture; mat.SetColor("_Color", Color.white); });
            m.particleSpark = SaveMat("Mat_ParticleSpark", shUnlit, mat => { mat.mainTexture = art.spark.texture; mat.SetColor("_Color", Color.white); });
            m.particleShard = SaveMat("Mat_ParticleGlassShard", shUnlit, mat => { mat.mainTexture = art.glassShard.texture; mat.SetColor("_Color", Color.white); });

            return m;
        }

        static Material SaveMat(string relName, Shader shader, Action<Material> setup)
        {
            string path = $"{MatDir}/{relName}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            setup(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Instantiates a converted multi-group OBJ, maps every MeshRenderer to its exact shader material,
        /// and sets its URP 2D sorting layer & order.</summary>
        static GameObject InstantiateAssigned3D(GameObject modelAsset, Transform parent, string name,
            Dictionary<string, Material> matMap, string fallbackKey, string sortingLayer, int sortingOrder)
        {
            var inst = (GameObject)UnityEngine.Object.Instantiate(modelAsset, parent, false);
            inst.name = name;
            var fallback = matMap.TryGetValue(fallbackKey, out var fb) ? fb : null;
            var renderers = inst.GetComponentsInChildren<MeshRenderer>(true);
            foreach (var mr in renderers)
            {
                Material chosen = ResolveMatByName(mr.gameObject.name, matMap) ?? fallback;
                int count = Mathf.Max(1, mr.sharedMaterials.Length);
                var arr = new Material[count];
                for (int i = 0; i < count; i++)
                {
                    string existing = mr.sharedMaterials[i] != null ? mr.sharedMaterials[i].name : "";
                    arr[i] = ResolveMatByName(existing, matMap) ?? chosen;
                }
                mr.sharedMaterials = arr;
                mr.sortingLayerName = sortingLayer;
                mr.sortingOrder = sortingOrder;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            return inst;
        }

        static Material ResolveMatByName(string raw, Dictionary<string, Material> map)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string clean = raw.Replace(" ", "_").Replace(".", "_");
            if (map.TryGetValue(clean, out var exact)) return exact;
            // Match longest key prefix/substring (so Hard_Shiny_Plastic_Black_1 beats Hard_Shiny_Plastic_Black)
            Material best = null;
            int bestLen = 0;
            foreach (var kv in map)
            {
                if (clean.IndexOf(kv.Key, StringComparison.OrdinalIgnoreCase) >= 0 && kv.Key.Length > bestLen)
                {
                    best = kv.Value;
                    bestLen = kv.Key.Length;
                }
            }
            return best;
        }

        // ---------------- Tile Assets ----------------

        class TileBundle
        {
            public Tile topMid, topLeft, topRight, topSingle;
            public Tile fillA, fillB, sideLeft, sideRight;
            public Tile platLeft, platMid, platRight;
        }

        static TileBundle CreateTileAssets(ArtBundle a)
        {
            MakeTile("Tile_TopMid", a.tileTopMid);
            MakeTile("Tile_TopLeft", a.tileTopLeft);
            MakeTile("Tile_TopRight", a.tileTopRight);
            MakeTile("Tile_TopSingle", a.tileTopSingle);
            MakeTile("Tile_FillA", a.tileFillA);
            MakeTile("Tile_FillB", a.tileFillB);
            MakeTile("Tile_SideLeft", a.tileSideLeft);
            MakeTile("Tile_SideRight", a.tileSideRight);
            MakeTile("Tile_PlatLeft", a.tilePlatLeft);
            MakeTile("Tile_PlatMid", a.tilePlatMid);
            MakeTile("Tile_PlatRight", a.tilePlatRight);
            // Save to disk first so NewScene never unloads unsaved in-memory Tile instances in Unity 6!
            AssetDatabase.SaveAssets();
            return LoadTileBundle();
        }

        static TileBundle LoadTileBundle() => new TileBundle
        {
            topMid = LoadSavedTile("Tile_TopMid"),
            topLeft = LoadSavedTile("Tile_TopLeft"),
            topRight = LoadSavedTile("Tile_TopRight"),
            topSingle = LoadSavedTile("Tile_TopSingle"),
            fillA = LoadSavedTile("Tile_FillA"),
            fillB = LoadSavedTile("Tile_FillB"),
            sideLeft = LoadSavedTile("Tile_SideLeft"),
            sideRight = LoadSavedTile("Tile_SideRight"),
            platLeft = LoadSavedTile("Tile_PlatLeft"),
            platMid = LoadSavedTile("Tile_PlatMid"),
            platRight = LoadSavedTile("Tile_PlatRight"),
        };

        static Tile LoadSavedTile(string name)
        {
            string path = $"{TileAssetDir}/{name}.asset";
            var t = AssetDatabase.LoadAssetAtPath<Tile>(path);
            if (t == null || t.sprite == null)
                throw new Exception($"Tile asset failed to load or has null sprite: {path}");
            return t;
        }

        static Tile MakeTile(string name, Sprite sprite)
        {
            string path = $"{TileAssetDir}/{name}.asset";
            var tile = AssetDatabase.LoadAssetAtPath<Tile>(path);
            if (tile == null)
            {
                tile = ScriptableObject.CreateInstance<Tile>();
                AssetDatabase.CreateAsset(tile, path);
            }
            tile.sprite = sprite;
            tile.colliderType = Tile.ColliderType.Grid;
            tile.color = Color.white;
            EditorUtility.SetDirty(tile);
            return tile;
        }

        // ---------------- ScriptableObject Configs (SRS 5.2) ----------------

        class ConfigBundle
        {
            public FlameConfig flame;
            public MovementConfig movement;
            public AbilityConfig ability;
            public WardenConfig wardenStd;
            public WardenConfig wardenHeavy;
            public ZoneConfig zone1;
            public StoryLine opening, exit, mem1, mem2, mem3;
        }

        static ConfigBundle CreateScriptableObjects()
        {
            var c = new ConfigBundle();
            c.flame = LoadOrCreate<FlameConfig>(ConfigDir + "/FlameConfig.asset", x =>
            {
                x.maxFlame = 10; x.startFlame = 3; x.respawnFlame = 3;
                x.radiusPerFlame = 0.5f; x.easeDuration = 0.3f;
                x.baseMinimumRadius = 0.85f;
                x.minSpriteScale = 0.72f; x.maxSpriteScale = 1.42f;
                x.minLightIntensity = 1.0f; x.maxLightIntensity = 2.35f;
                x.spiritColorGlimpse = 0.30f;
            });

            c.movement = LoadOrCreate<MovementConfig>(ConfigDir + "/MovementConfig.asset", x =>
            {
                x.moveSpeed = 7f; x.jumpHeight = 2.5f; x.gravityScale = 3f;
                x.coyoteTime = 0.1f; x.jumpBufferTime = 0.12f;
                x.fallGravityMultiplier = 1.6f; x.jumpCutMultiplier = 0.5f;
                x.contactFreezeDuration = 0.4f; x.gapFallFlameCost = 1;
            });

            c.ability = LoadOrCreate<AbilityConfig>(ConfigDir + "/AbilityConfig.asset", x =>
            {
                x.dashCost = 1; x.minFlameForDash = 1; x.dashDistance = 4f; x.dashDuration = 0.2f; x.dashCooldown = 0.35f;
                x.burstCost = 1; x.minFlameForBurst = 1; x.burstRadius = 4f; x.burstEffectDuration = 3f; x.burstCooldown = 0.85f;
                x.fireballCost = 1; x.minFlameForFireball = 2; x.fireballSpeed = 12f; x.fireballRange = 8f;
                x.fireballCooldown = 0.6f; x.fireballLightRadius = 1.5f; x.fireballStaggerDuration = 2f;
                x.allowOnlyOneInFlight = true; x.allowDirectionalAim = true;
                x.sparkCost = 2; x.minFlameForSpark = 2; x.sparkHoldDuration = 1f; x.sparkInteractRadius = 1f;
            });

            c.wardenStd = LoadOrCreate<WardenConfig>(ConfigDir + "/WardenConfig_Standard.asset", x =>
            {
                x.detectionRadius = 3f; x.patrolSpeed = 2.1f; x.chargeSpeedMultiplier = 2.5f;
                x.backAwayDuration = 3f; x.staggerDuration = 2f; x.hitsToDispel = 2;
                x.contactFlameCost = 1; x.contactFreezeDuration = 0.4f;
                x.dispelFlameReward = 3;
            });

            c.wardenHeavy = LoadOrCreate<WardenConfig>(ConfigDir + "/WardenConfig_Heavy.asset", x =>
            {
                x.detectionRadius = 3.2f; x.patrolSpeed = 1.75f; x.chargeSpeedMultiplier = 2.5f;
                x.backAwayDuration = 3f; x.staggerDuration = 2f; x.hitsToDispel = 3;
                x.contactFlameCost = 1; x.contactFreezeDuration = 0.4f;
                x.dispelFlameReward = 4;
            });

            c.opening = LoadOrCreate<StoryLine>(StoryDir + "/Zone1_Opening.asset", x =>
            {
                x.speaker = "Heart Tree";
                x.text = "\"Little spark. You are all the light I have left. Climb to me.\"";
                x.voiceClip = LoadClip("voice_heart_tree_zone1_open");
                x.duration = 6.5f;
            });
            c.exit = LoadOrCreate<StoryLine>(StoryDir + "/Zone1_Exit.asset", x =>
            {
                x.speaker = "Heart Tree";
                x.text = "\"Down into the roots, little spark. The Hollow is waiting.\"";
                x.voiceClip = LoadClip("voice_heart_tree_zone1_exit");
                x.duration = 6.0f;
            });
            c.mem1 = LoadOrCreate<StoryLine>(StoryDir + "/Zone1_Memory1.asset", x =>
            {
                x.speaker = "Awakened Spirit I";
                x.text = "\"We sang the morning in, every day.\"";
                x.voiceClip = LoadClip("voice_dead_spirit_1");
                x.duration = 5.0f;
            });
            c.mem2 = LoadOrCreate<StoryLine>(StoryDir + "/Zone1_Memory2.asset", x =>
            {
                x.speaker = "Awakened Spirit II";
                x.text = "\"The color left slowly, then all at once.\"";
                x.voiceClip = LoadClip("voice_dead_spirit_2");
                x.duration = 5.2f;
            });
            c.mem3 = LoadOrCreate<StoryLine>(StoryDir + "/Zone1_Memory3.asset", x =>
            {
                x.speaker = "Awakened Spirit III";
                x.text = "\"Go up. The tree is still listening.\"";
                x.voiceClip = LoadClip("voice_dead_spirit_3");
                x.duration = 5.0f;
            });

            c.zone1 = LoadOrCreate<ZoneConfig>(ConfigDir + "/Zone1_GrayEdge_Config.asset", x =>
            {
                x.zoneNumber = 1;
                x.zoneTitle = "Zone I: The Gray Edge";
                x.zoneSubtitle = "The Outer Dark Forest";
                x.sceneName = "Zone1_GrayEdge";
                x.nextSceneName = "Zone2_Hollow";
                x.requiredDeadSpirits = 3;
                x.emberBudget = 10;
                x.activeWardenCount = 2;
                x.requiredAbilitySpends = 2; // 1 Dash + 1 Fireball -> 8 of 13 (SRS 4.1)
                x.dashUnlockedAtStart = true;
                x.fireballUnlockedAtStart = false;
                x.lightBurstUnlockedAtStart = false;
                x.skyFogColor = new Color32(0x14, 0x1A, 0x26, 0xFF);
                x.ambientLightColor = new Color(0.72f, 0.80f, 0.96f, 1f);
                x.ambientLightIntensity = 0.56f;
                x.spiritRestoreRadius = 24f;
                x.musicCrossfadeSeconds = 2f;
                x.openingNarration = c.opening;
                x.exitNarration = c.exit;
                x.deadSpiritMemories = new[] { c.mem1, c.mem2, c.mem3 };
                x.randomizeEmberSpawns = false;
                x.emberSpawnPool = new[]
                {
                    new Vector2(8.5f, 3.65f), new Vector2(12.5f, 3.65f), new Vector2(22.5f, 4.65f),
                    new Vector2(42.5f, 3.65f), new Vector2(58.5f, 4.65f), new Vector2(62.5f, 7.65f),
                    new Vector2(67.5f, 6.65f), new Vector2(88.5f, 6.65f), new Vector2(99.5f, 4.65f),
                    new Vector2(108.5f, 6.65f), new Vector2(125.5f, 3.65f),
                };
                x.randomizeWardenSpawns = false;
                x.wardenSpawnPool = new[]
                {
                    new WardenSpawnPoint { position = new Vector2(89.5f, 3f), minX = 84.5f, maxX = 93.2f },
                    new WardenSpawnPoint { position = new Vector2(110.5f, 3f), minX = 104.8f, maxX = 114.5f },
                };
            });

            return c;
        }

        static T LoadOrCreate<T>(string path, Action<T> setup) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }
            setup(asset);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        // ---------------- Prefabs ----------------

        class PrefabBundle
        {
            public GameObject spirit, fireball, ember, deadSpirit, warden, thorns, lantern, exitPortal;
            public GameObject hiddenPlatform, collapsingPlatform;
        }

        static PrefabBundle CreatePrefabs(ArtBundle art, MaterialBundle mats, ConfigBundle cfg)
        {
            var p = new PrefabBundle();

            // 1. Fireball prefab
            {
                var go = new GameObject("Fireball");
                go.layer = EmberLayers.SafeLayer(EmberLayers.Projectile);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = art.fireball;
                sr.sharedMaterial = mats.unlitSprite;
                sr.sortingLayerName = EmberLayers.SortFX;
                sr.sortingOrder = 14;

                var light2D = go.AddComponent<Light2D>();
                light2D.lightType = Light2D.LightType.Point;
                light2D.color = new Color(1f, 0.56f, 0.16f, 1f);
                light2D.intensity = 1.8f;
                light2D.pointLightInnerRadius = 0.42f;
                light2D.pointLightOuterRadius = 1.5f;
                ConfigureLightSortingLayers(light2D);

                var ps = AddSimpleParticles(go, "Trail", mats.particleGlow, new Color(1f, 0.55f, 0.14f, 0.9f),
                    24f, 0.18f, 0.34f, 0.10f, 0.22f, 0.35f, 0.9f, EmberLayers.SortFX, 13, worldSpace: true);

                var fb = go.AddComponent<Fireball>();
                fb.spriteRenderer = sr;
                fb.scoutLight = light2D;
                fb.trailParticles = ps;
                fb.sparkSprite = art.spark;
                p.fireball = SavePrefab(go, "Fireball");
            }

            // 2. Player prefab — 3D flame_princess.glb character!
            {
                var go = new GameObject("Spirit (Player)");
                go.tag = "Player";
                go.layer = EmberLayers.SafeLayer(EmberLayers.Player);

                var rb = go.AddComponent<Rigidbody2D>();
                rb.gravityScale = 3f;
                rb.constraints = RigidbodyConstraints2D.FreezeRotation;
                rb.interpolation = RigidbodyInterpolation2D.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                rb.sharedMaterial = art.noFriction;

                var box = go.AddComponent<BoxCollider2D>();
                box.size = new Vector2(0.70f, 1.12f);
                box.offset = Vector2.zero;
                box.sharedMaterial = art.noFriction;

                // Visual root anchored at the bottom of the collider (flame_princess_highpole.glb!)
                var vis = new GameObject("Visual");
                vis.transform.SetParent(go.transform, false);
                vis.transform.localPosition = new Vector3(0f, -0.56f, -1.0f);
                vis.transform.localScale = Vector3.one * 2.42f;

                var yawRoot = new GameObject("ModelYawRoot");
                yawRoot.transform.SetParent(vis.transform, false);
                yawRoot.transform.localRotation = Quaternion.Euler(0f, -54f, 0f);

                BuildRiggedFlamePrincess(
                    yawRoot.transform, "FlamePrincess_Rig_3D", art.flamePrincessRig, art, mats,
                    titleIdleOnly: false, out var fpSmr, out var fpAnim);

                // Soft warm emissive halo right behind Flame Princess
                var glowGo = new GameObject("InnerHalo");
                glowGo.transform.SetParent(go.transform, false);
                glowGo.transform.localPosition = new Vector3(0f, 0.25f, -0.45f);
                var gsr = glowGo.AddComponent<SpriteRenderer>();
                gsr.sprite = art.softGlow;
                gsr.sharedMaterial = mats.unlitSprite;
                gsr.color = new Color(1f, 0.65f, 0.20f, 0.34f);
                gsr.sortingLayerName = EmberLayers.SortCharacters;
                gsr.sortingOrder = 8;

                // Main Flame Light2D: Flame x 0.5 u eased over 0.3 s (SRS FR-FLM-02)
                var flGo = new GameObject("FlameLight2D");
                flGo.transform.SetParent(go.transform, false);
                flGo.transform.localPosition = new Vector3(0f, 0.35f, 0f);
                var fl = flGo.AddComponent<Light2D>();
                fl.lightType = Light2D.LightType.Point;
                fl.color = new Color(1f, 0.72f, 0.34f, 1f);
                fl.intensity = 1.6f;
                fl.pointLightInnerRadius = 0.5f;
                fl.pointLightOuterRadius = 1.5f;
                ConfigureLightSortingLayers(fl);

                // Tight core glow light (SRS NFR-04)
                var clGo = new GameObject("CoreGlowLight2D");
                clGo.transform.SetParent(go.transform, false);
                clGo.transform.localPosition = new Vector3(0f, 0.35f, 0f);
                var cl = clGo.AddComponent<Light2D>();
                cl.lightType = Light2D.LightType.Point;
                cl.color = new Color(1f, 0.90f, 0.62f, 1f);
                cl.intensity = 1.05f;
                cl.pointLightInnerRadius = 0.28f;
                cl.pointLightOuterRadius = 1.25f;
                ConfigureLightSortingLayers(cl);

                var trail = AddSimpleParticles(go, "EmberTrail", mats.particleSpark, new Color(1f, 0.74f, 0.26f, 0.92f),
                    11f, 0.35f, 0.85f, 0.05f, 0.13f, 0.25f, 0.95f, EmberLayers.SortFX, 5, worldSpace: true, grav: -0.35f);
                trail.transform.localPosition = new Vector3(0f, 0.2f, -0.8f);
                var burst = AddSimpleParticles(go, "EmberBurst", mats.particleSpark, new Color(1f, 0.84f, 0.42f, 1f),
                    0f, 0.22f, 0.55f, 0.08f, 0.18f, 1.2f, 3.2f, EmberLayers.SortFX, 12, worldSpace: true, grav: -0.15f);
                burst.transform.localPosition = new Vector3(0f, 0.2f, -0.8f);

                var flame = go.AddComponent<Flame>();
                flame.config = cfg.flame;

                var pc = go.AddComponent<PlayerController2D>();
                pc.config = cfg.movement;
                pc.groundMask = LayerMask.GetMask(EmberLayers.Ground, EmberLayers.Interactable);

                var fv = go.AddComponent<FlameVisuals>();
                fv.flame = flame;
                fv.controller = pc;
                fv.visualRoot = vis.transform;
                fv.visualBaseY = -0.56f;
                fv.modelYawRoot = yawRoot.transform;
                fv.characterMeshes = new Renderer[] { fpSmr };
                fv.rigAnimator = fpAnim;
                fv.baseModelScale = 2.42f;
                fv.facingRightYaw = -54f;
                fv.facingLeftYaw = 54f;
                fv.innerGlowRenderer = gsr;
                fv.flameLight = fl;
                fv.coreSelfLight = cl;
                fv.trailParticles = trail;
                fv.burstParticles = burst;

                var ab = go.AddComponent<PlayerAbilities>();
                ab.config = cfg.ability;
                ab.fireballPrefab = p.fireball.GetComponent<Fireball>();
                ab.burstRingSprite = art.ring;

                p.spirit = SavePrefab(go, "Spirit");
            }

            // 3. Ember Pickup prefab
            {
                var go = new GameObject("EmberPickup");
                go.layer = EmberLayers.SafeLayer(EmberLayers.Interactable);
                var col = go.AddComponent<CircleCollider2D>();
                col.isTrigger = true;
                col.radius = 0.45f;

                var vis = new GameObject("Visual");
                vis.transform.SetParent(go.transform, false);
                var sr = vis.AddComponent<SpriteRenderer>();
                sr.sprite = art.emberOrb;
                sr.sharedMaterial = mats.unlitSprite;
                sr.sortingLayerName = EmberLayers.SortInteractables;
                sr.sortingOrder = 10;

                var light2D = go.AddComponent<Light2D>();
                light2D.lightType = Light2D.LightType.Point;
                light2D.color = new Color(1f, 0.62f, 0.22f, 1f);
                light2D.intensity = 1.1f;
                light2D.pointLightInnerRadius = 0.22f;
                light2D.pointLightOuterRadius = 1.95f;
                ConfigureLightSortingLayers(light2D);

                var burst = AddSimpleParticles(go, "PickupBurst", mats.particleSpark, new Color(1f, 0.88f, 0.42f, 1f),
                    0f, 0.25f, 0.55f, 0.06f, 0.16f, 1.0f, 3.0f, EmberLayers.SortFX, 11, worldSpace: true, grav: -0.25f);

                var ep = go.AddComponent<EmberPickup>();
                ep.visual = vis.transform;
                ep.orbLight = light2D;
                ep.collectBurst = burst;
                p.ember = SavePrefab(go, "EmberPickup");
            }

            // 4. Dead Spirit checkpoint prefab
            {
                var go = new GameObject("DeadSpirit");
                go.layer = EmberLayers.SafeLayer(EmberLayers.Interactable);
                var col = go.AddComponent<CircleCollider2D>();
                col.isTrigger = true;
                col.radius = 1.0f;
                col.offset = new Vector2(0f, 0.75f);

                var shrineGo = new GameObject("ShrineBackdrop");
                shrineGo.transform.SetParent(go.transform, false);
                shrineGo.transform.localPosition = new Vector3(0f, 0f, 0.15f);
                var ssr = shrineGo.AddComponent<SpriteRenderer>();
                ssr.sprite = art.shrine;
                ssr.sharedMaterial = mats.worldRestore;
                ssr.sortingLayerName = EmberLayers.SortInteractables;
                ssr.sortingOrder = 1;

                var vis = new GameObject("SpiritVisual");
                vis.transform.SetParent(go.transform, false);
                vis.transform.localPosition = new Vector3(0f, 0.14f, 0f);
                var sr = vis.AddComponent<SpriteRenderer>();
                sr.sprite = art.deadDormant;
                sr.sharedMaterial = mats.unlitSprite;
                sr.sortingLayerName = EmberLayers.SortInteractables;
                sr.sortingOrder = 6;

                var lightGo = new GameObject("SpiritLight2D");
                lightGo.transform.SetParent(go.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 1.1f, 0f);
                var l2d = lightGo.AddComponent<Light2D>();
                l2d.lightType = Light2D.LightType.Point;
                l2d.color = new Color(0.52f, 0.90f, 0.88f, 1f);
                l2d.intensity = 0.28f;
                l2d.pointLightInnerRadius = 0.45f;
                l2d.pointLightOuterRadius = 2.6f;
                ConfigureLightSortingLayers(l2d);

                var wake = AddSimpleParticles(go, "WakeBurst", mats.particleGlow, new Color(0.45f, 0.98f, 0.88f, 1f),
                    0f, 0.6f, 1.3f, 0.10f, 0.26f, 1.4f, 4.6f, EmberLayers.SortFX, 14, worldSpace: true, grav: -0.4f);

                var ringGo = new GameObject("PromptRing");
                ringGo.transform.SetParent(go.transform, false);
                ringGo.transform.localPosition = new Vector3(0f, 2.85f, -0.5f);
                var ring = ringGo.AddComponent<DiegeticProgressRing>();

                var ds = go.AddComponent<DeadSpirit>();
                ds.abilityConfig = cfg.ability;
                ds.spriteRenderer = sr;
                ds.dormantSprite = art.deadDormant;
                ds.awakenedSprite = art.deadAwake;
                ds.spiritLight = l2d;
                ds.wakeParticles = wake;
                ds.progressRing = ring;
                p.deadSpirit = SavePrefab(go, "DeadSpirit");
            }

            // 5. Obsidian Warden prefab — 7-part articulated animated rig + sword slash arc + dust/sparks!
            {
                var go = new GameObject("ObsidianWarden");
                go.layer = EmberLayers.SafeLayer(EmberLayers.Enemy);
                var rb = go.AddComponent<Rigidbody2D>();
                rb.bodyType = RigidbodyType2D.Kinematic;

                var col = go.AddComponent<BoxCollider2D>();
                col.isTrigger = true;
                col.size = new Vector2(0.95f, 2.0f);
                col.offset = new Vector2(0f, 1.0f);

                var vis = new GameObject("Visual");
                vis.transform.SetParent(go.transform, false);
                vis.transform.localPosition = new Vector3(0f, 0f, -0.35f);

                SpriteRenderer MakeWardenPart(string partName, Sprite sp, Vector2 localPos, int order, out Transform pivotTf)
                {
                    var pGo = new GameObject(partName);
                    pGo.transform.SetParent(vis.transform, false);
                    pGo.transform.localPosition = new Vector3(localPos.x, localPos.y, 0f);
                    var psr = pGo.AddComponent<SpriteRenderer>();
                    psr.sprite = sp;
                    psr.sharedMaterial = mats.wardenLit;
                    psr.sortingLayerName = EmberLayers.SortCharacters;
                    psr.sortingOrder = order;
                    pivotTf = pGo.transform;
                    return psr;
                }

                // Back-to-front articulated layer order (all normalized around root (182, 476), facing LEFT at scale.x=+1)
                var srCloak = MakeWardenPart("Cloak",    art.wardenCloak,    new Vector2( 0.2172f, 1.6983f), 2, out var tfCloak);
                var srLegB  = MakeWardenPart("LegBack",  art.wardenLegBack,  new Vector2(-0.0296f, 0.5826f), 3, out var tfLegB);
                var srLegF  = MakeWardenPart("LegFront", art.wardenLegFront, new Vector2( 0.1481f, 0.5826f), 4, out var tfLegF);
                var srTorso = MakeWardenPart("Torso",    art.wardenTorso,    new Vector2( 0.0000f, 1.2046f), 5, out var tfTorso);
                var srHead  = MakeWardenPart("Head",     art.wardenHead,     new Vector2( 0.0000f, 1.8662f), 6, out var tfHead);
                var srSword = MakeWardenPart("Sword",    art.wardenSword,    new Vector2(-0.1777f, 1.0121f), 8, out var tfSword);
                var srArm   = MakeWardenPart("Arm",      art.wardenArm,      new Vector2( 0.1284f, 1.5897f), 9, out var tfArm);

                // Haunting crimson-amber eye glint tucked inside the dark hood recess (tracks head nods!)
                var eyeGo = new GameObject("EyeGlint");
                eyeGo.transform.SetParent(tfHead, false);
                eyeGo.transform.localPosition = new Vector3(-0.158f, 0.207f, -0.02f);
                var eyeSr = eyeGo.AddComponent<SpriteRenderer>();
                eyeSr.sprite = art.spark;
                eyeSr.sharedMaterial = mats.unlitSprite;
                eyeSr.color = new Color(0.95f, 0.35f, 0.22f, 0.28f);
                eyeSr.sortingLayerName = EmberLayers.SortCharacters;
                eyeSr.sortingOrder = 7;

                // Incandescent crescent sword-slash trail arc flashed during charging cleaves!
                var slashGo = new GameObject("SlashArc");
                slashGo.transform.SetParent(vis.transform, false);
                slashGo.transform.localPosition = new Vector3(-0.56f, 1.18f, -0.06f);
                var slashSr = slashGo.AddComponent<SpriteRenderer>();
                slashSr.sprite = art.swordSlash;
                slashSr.sharedMaterial = mats.unlitSprite;
                slashSr.color = new Color(1f, 0.85f, 0.75f, 0f);
                slashSr.sortingLayerName = EmberLayers.SortFX;
                slashSr.sortingOrder = 13;

                var freedGo = new GameObject("FreedSpirit");
                freedGo.transform.SetParent(go.transform, false);
                var fsr = freedGo.AddComponent<SpriteRenderer>();
                fsr.sprite = art.freedSpirit;
                fsr.sharedMaterial = mats.unlitSprite;
                fsr.sortingLayerName = EmberLayers.SortFX;
                fsr.sortingOrder = 11;
                freedGo.SetActive(false);

                var shatter = AddSimpleParticles(go, "GlassShatter", mats.particleShard, new Color(0.75f, 0.85f, 1f, 0.95f),
                    0f, 0.45f, 1.0f, 0.14f, 0.30f, 1.8f, 5.2f, EmberLayers.SortFX, 12, worldSpace: true, grav: 1.4f);
                shatter.transform.localPosition = new Vector3(0f, 1.15f, -0.35f);

                // Footstep dust/ash puffs when sprinting & skidding
                var dust = AddSimpleParticles(go, "FootstepDust", mats.particleGlow, new Color(0.55f, 0.60f, 0.68f, 0.52f),
                    0f, 0.28f, 0.58f, 0.14f, 0.32f, 0.5f, 1.6f, EmberLayers.SortFX, 4, worldSpace: true, grav: -0.22f);
                dust.transform.localPosition = new Vector3(0f, 0.08f, -0.25f);

                // Fiery metallic sparks on overhead windup & sword cleave
                var sparks = AddSimpleParticles(vis, "SlashSparks", mats.particleSpark, new Color(1f, 0.56f, 0.24f, 0.95f),
                    0f, 0.18f, 0.42f, 0.07f, 0.16f, 1.8f, 4.8f, EmberLayers.SortFX, 14, worldSpace: true, grav: 0.6f);
                sparks.transform.localPosition = new Vector3(-0.62f, 1.18f, -0.1f);

                // SRS FR-AUD-05: 3D spatial positional hum calibrated for CameraZ = -24
                var hum = go.AddComponent<AudioSource>();
                hum.playOnAwake = false;
                hum.loop = true;
                hum.spatialBlend = 1f;
                hum.rolloffMode = AudioRolloffMode.Linear;
                hum.minDistance = 24.5f;
                hum.maxDistance = 38f;
                hum.volume = 0.52f;

                var ai = go.AddComponent<WardenAI>();
                ai.config = cfg.wardenStd;
                ai.spriteFacesLeft = true;
                ai.visualRoot = vis.transform;
                ai.torsoPivot = tfTorso;
                ai.headPivot = tfHead;
                ai.cloakPivot = tfCloak;
                ai.armPivot = tfArm;
                ai.swordPivot = tfSword;
                ai.legFrontPivot = tfLegF;
                ai.legBackPivot = tfLegB;
                ai.rigRenderers = new[] { srCloak, srLegB, srLegF, srTorso, srHead, srSword, srArm };
                ai.eyeGlintRenderer = eyeSr;
                ai.slashArcRenderer = slashSr;
                ai.dustParticles = dust;
                ai.slashSparks = sparks;
                ai.freedSpiritRenderer = fsr;
                ai.shatterParticles = shatter;
                ai.humSource = hum;
                p.warden = SavePrefab(go, "ObsidianWarden");
            }

            // 6. Thorn Barrier prefab
            {
                var go = new GameObject("ThornBarrier");
                go.layer = EmberLayers.SafeLayer(EmberLayers.Interactable);
                var col = go.AddComponent<BoxCollider2D>();
                col.size = new Vector2(1.1f, 3.2f);
                col.offset = new Vector2(0f, 1.6f);

                var vis = new GameObject("Visual");
                vis.transform.SetParent(go.transform, false);
                vis.transform.localScale = new Vector3(0.68f, 1.05f, 1f);
                var sr = vis.AddComponent<SpriteRenderer>();
                sr.sprite = art.thorns;
                sr.sharedMaterial = mats.worldRestore;
                sr.sortingLayerName = EmberLayers.SortInteractables;
                sr.sortingOrder = 8;

                var burn = AddSimpleParticles(go, "BurnEmbers", mats.particleSpark, new Color(1f, 0.50f, 0.10f, 1f),
                    0f, 0.35f, 0.85f, 0.10f, 0.24f, 0.8f, 2.8f, EmberLayers.SortFX, 14, worldSpace: true, grav: -0.9f);
                burn.transform.localPosition = new Vector3(0f, 1.2f, -0.3f);

                var tb = go.AddComponent<ThornBarrier>();
                tb.spriteRenderer = sr;
                tb.burnParticles = burn;
                p.thorns = SavePrefab(go, "ThornBarrier");
            }

            // 7. Ember Lantern prefab
            {
                var go = new GameObject("EmberLantern");
                go.layer = EmberLayers.SafeLayer(EmberLayers.Interactable);
                var col = go.AddComponent<CircleCollider2D>();
                col.isTrigger = true;
                col.radius = 0.65f;
                col.offset = new Vector2(0.55f, 1.48f);

                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = art.lanternPost;
                sr.sharedMaterial = mats.worldRestore;
                sr.sortingLayerName = EmberLayers.SortInteractables;
                sr.sortingOrder = 2;

                var glowGo = new GameObject("LanternFlameGlow");
                glowGo.transform.SetParent(go.transform, false);
                glowGo.transform.localPosition = new Vector3(0.52f, 1.48f, -0.1f);
                var gsr = glowGo.AddComponent<SpriteRenderer>();
                gsr.sprite = art.softGlow;
                gsr.sharedMaterial = mats.unlitSprite;
                gsr.color = new Color(1f, 0.78f, 0.32f, 0.9f);
                gsr.sortingLayerName = EmberLayers.SortInteractables;
                gsr.sortingOrder = 4;

                var l2d = glowGo.AddComponent<Light2D>();
                l2d.lightType = Light2D.LightType.Point;
                l2d.color = new Color(1f, 0.72f, 0.34f, 1f);
                l2d.pointLightOuterRadius = 3f;
                l2d.pointLightInnerRadius = 0.9f;
                l2d.intensity = 1.45f;
                ConfigureLightSortingLayers(l2d);

                var burst = AddSimpleParticles(glowGo, "IgniteSparks", mats.particleSpark, new Color(1f, 0.84f, 0.4f, 1f),
                    0f, 0.25f, 0.6f, 0.06f, 0.14f, 0.8f, 2.4f, EmberLayers.SortFX, 10, worldSpace: true, grav: -0.35f);

                var el = go.AddComponent<EmberLantern>();
                el.lanternLight = l2d;
                el.flameGlowRenderer = gsr;
                el.sparkBurst = burst;
                p.lantern = SavePrefab(go, "EmberLantern");
            }

            // 8. Exit Portal prefab
            {
                var go = new GameObject("ExitPortal");
                go.layer = EmberLayers.SafeLayer(EmberLayers.Interactable);
                var col = go.AddComponent<BoxCollider2D>();
                col.isTrigger = true;
                col.size = new Vector2(1.7f, 2.9f);
                col.offset = new Vector2(0f, 1.55f);

                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = art.portal;
                sr.sharedMaterial = mats.worldRestore;
                sr.sortingLayerName = EmberLayers.SortInteractables;
                sr.sortingOrder = 3;

                var vortexGo = new GameObject("VortexGlow");
                vortexGo.transform.SetParent(go.transform, false);
                vortexGo.transform.localPosition = new Vector3(0f, 2.0f, 0.05f);
                var vsr = vortexGo.AddComponent<SpriteRenderer>();
                vsr.sprite = art.softGlow;
                vsr.sharedMaterial = mats.unlitSprite;
                vsr.color = new Color(0.42f, 0.98f, 0.88f, 0.5f);
                vsr.sortingLayerName = EmberLayers.SortInteractables;
                vsr.sortingOrder = 2;

                var orbs = new SpriteRenderer[3];
                Vector3[] orbPos = { new Vector3(-0.78f, 3.85f, -0.1f), new Vector3(0f, 4.25f, -0.1f), new Vector3(0.78f, 3.85f, -0.1f) };
                for (int i = 0; i < 3; i++)
                {
                    var oGo = new GameObject($"RuneOrb_{i + 1}");
                    oGo.transform.SetParent(go.transform, false);
                    oGo.transform.localPosition = orbPos[i];
                    var osr = oGo.AddComponent<SpriteRenderer>();
                    osr.sprite = art.softGlow;
                    osr.sharedMaterial = mats.unlitSprite;
                    osr.sortingLayerName = EmberLayers.SortFX;
                    osr.sortingOrder = 8;
                    orbs[i] = osr;
                }

                var lGo = new GameObject("PortalLight2D");
                lGo.transform.SetParent(go.transform, false);
                lGo.transform.localPosition = new Vector3(0f, 2.0f, 0f);
                var l2d = lGo.AddComponent<Light2D>();
                l2d.lightType = Light2D.LightType.Point;
                l2d.color = new Color(0.42f, 0.98f, 0.88f, 1f);
                l2d.intensity = 0.28f;
                l2d.pointLightOuterRadius = 2.6f;
                ConfigureLightSortingLayers(l2d);

                var pfx = AddSimpleParticles(lGo, "PortalWisps", mats.particleGlow, new Color(0.45f, 0.98f, 0.90f, 0.85f),
                    0f, 0.7f, 1.6f, 0.08f, 0.22f, 0.4f, 1.4f, EmberLayers.SortFX, 10, worldSpace: true, grav: -0.45f);

                var ep = go.AddComponent<ExitPortal>();
                ep.archRenderer = sr;
                ep.innerVortexRenderer = vsr;
                ep.spiritRuneOrbs = orbs;
                ep.portalLight = l2d;
                ep.activeParticles = pfx;
                p.exitPortal = SavePrefab(go, "ExitPortal");
            }

            // 9. Ready-to-use Zone 2 / Zone 3 platform prefabs
            {
                var hp = new GameObject("HiddenPlatform");
                hp.layer = EmberLayers.SafeLayer(EmberLayers.Ground);
                var hsr = hp.AddComponent<SpriteRenderer>();
                hsr.sprite = art.tilePlatMid;
                hsr.color = new Color(0.55f, 0.95f, 0.90f, 0.9f);
                hsr.sortingLayerName = EmberLayers.SortGround;
                hp.transform.localScale = new Vector3(3f, 0.65f, 1f);
                hp.AddComponent<BoxCollider2D>();
                hp.AddComponent<HiddenPlatform>().spriteRenderer = hsr;
                p.hiddenPlatform = SavePrefab(hp, "HiddenPlatform");

                var cp = new GameObject("CollapsingPlatform");
                cp.layer = EmberLayers.SafeLayer(EmberLayers.Ground);
                var csr = cp.AddComponent<SpriteRenderer>();
                csr.sprite = art.tilePlatMid;
                csr.sharedMaterial = mats.worldRestore;
                csr.sortingLayerName = EmberLayers.SortGround;
                cp.transform.localScale = new Vector3(3f, 0.75f, 1f);
                cp.AddComponent<BoxCollider2D>();
                cp.AddComponent<CollapsingPlatform>().spriteRenderer = csr;
                p.collapsingPlatform = SavePrefab(cp, "CollapsingPlatform");
            }

            return p;
        }

        static GameObject SavePrefab(GameObject temp, string name)
        {
            string path = $"{PrefabDir}/{name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(temp, path);
            UnityEngine.Object.DestroyImmediate(temp);
            return prefab;
        }

        static ParticleSystem AddSimpleParticles(
            GameObject parent, string name, Material mat, Color color,
            float rate, float lifeMin, float lifeMax, float sizeMin, float sizeMax,
            float spdMin, float spdMax, string sortLayer, int sortOrder,
            bool worldSpace, float grav = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = rate > 0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(spdMin, spdMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = color;
            main.gravityModifier = grav;
            main.simulationSpace = worldSpace ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;

            var em = ps.emission;
            em.rateOverTime = rate;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = 0.25f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 0.65f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(color.a, 0.2f), new GradientAlphaKey(0f, 1f) }
            );
            col.color = grad;

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            rend.sortingLayerName = sortLayer;
            rend.sortingOrder = sortOrder;
            return ps;
        }

        static void ConfigureLightSortingLayers(Light2D light)
        {
            var so = new SerializedObject(light);
            var targetProp = so.FindProperty("m_ApplyToSortingLayers");
            if (targetProp != null && targetProp.isArray)
            {
                var sl = SortingLayer.layers;
                targetProp.arraySize = sl.Length;
                for (int i = 0; i < sl.Length; i++)
                    targetProp.GetArrayElementAtIndex(i).intValue = sl[i].id;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // ---------------- Boot Scene (Live 3D forest.glb + flame_princess.glb Title Diorama) ----------------

        static void BuildBootScene(ArtBundle art, MaterialBundle mats, EmberAnimatorBuilder.AnimatorBundle anims = null)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var persistent = new GameObject("GameFlow (Persistent)");
            persistent.AddComponent<GameFlow>();
            var audio = persistent.AddComponent<AudioManager>();
            WireZone1Audio(audio);
            new GameObject("ColorRestore").AddComponent<ColorRestore>();

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5.8f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 160f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(0x10, 0x16, 0x22, 0xFF);
            camGo.AddComponent<UniversalAdditionalCameraData>();
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(0f, 2.0f, CameraZ);

            // Twilight sky gradient behind the 3D forest
            MakeProp(null, "SkyBackdrop", art.skyGrad, mats.unlitSprite, new Vector3(0f, 2.0f, 65f),
                EmberLayers.SortBgFar, -100, Color.white, new Vector3(16f, 1.0f, 1f));

            // Real 3D forest.glb ground + spruce/pine/fern world behind title menu!
            var dioRoot = new GameObject("ForestDiorama_3D").transform;
            var flr = InstantiateAssigned3D(art.forestFloorModel, dioRoot, "ForestFloor", mats.forestMats, "Floor", EmberLayers.SortBgMid, -20);
            flr.transform.position = new Vector3(0f, -2.35f, 14f);
            flr.transform.localScale = new Vector3(2.4f, 2.6f, 2.0f);

            var tr = InstantiateAssigned3D(art.forestTreesModel, dioRoot, "ForestTrees", mats.forestMats, "Green_Elka", EmberLayers.SortBgMid, -10);
            tr.transform.position = new Vector3(0f, -2.35f, 20.5f);
            tr.transform.localScale = new Vector3(2.4f, 4.0f, 2.0f);

            // Ground ledge textured from forest.glb Floor
            for (int x = -14; x <= 14; x++)
            {
                MakeProp(null, $"Floor_{x}", art.tileTopMid, mats.worldRestore, new Vector3(x, -2.5f, 0f), EmberLayers.SortGround, 0, Color.white, Vector3.one);
                MakeProp(null, $"Sub_{x}", art.tileFillA, mats.worldRestore, new Vector3(x, -3.5f, 0f), EmberLayers.SortGround, 0, Color.white, Vector3.one);
                MakeProp(null, $"Sub2_{x}", art.tileFillB, mats.worldRestore, new Vector3(x, -4.5f, 0f), EmberLayers.SortGround, 0, Color.white, Vector3.one);
            }
            MakeProp(null, "Shrine", art.shrine, mats.worldRestore, new Vector3(0f, -2.0f, 0.25f), EmberLayers.SortInteractables, 1, Color.white, Vector3.one * 1.15f);
            MakeProp(null, "LanternLeft", art.lanternPost, mats.worldRestore, new Vector3(-4.2f, -2.0f, 0f), EmberLayers.SortInteractables, 2, Color.white, Vector3.one);
            MakeProp(null, "FernL", art.forestFern, mats.foliageRestore, new Vector3(-2.4f, -2.02f, -0.2f), EmberLayers.SortInteractables, 4, Color.white, Vector3.one * 1.1f);
            MakeProp(null, "BushR", art.forestBush, mats.foliageRestore, new Vector3(3.1f, -2.02f, -0.2f), EmberLayers.SortInteractables, 4, Color.white, Vector3.one * 1.1f);
            MakeProp(null, "FernR", art.forestFern, mats.foliageRestore, new Vector3(5.6f, -2.02f, -0.2f), EmberLayers.SortInteractables, 4, Color.white, new Vector3(-1.2f, 1.2f, 1f));

            // Glowing animated 11-bone high-poly Flame Princess centerpiece (Boot title diorama)!
            var hero = BuildRiggedFlamePrincess(
                null, "TitleFlamePrincess_3D", art.flamePrincessRig, art, mats,
                titleIdleOnly: true, out _, out _);
            if (anims != null && anims.flamePrincess != null)
            {
                var fpAnim = hero.GetComponent<FlamePrincessAnimator>();
                EmberAnimatorBuilder.BindAnimator(hero, anims.flamePrincess, a => { if (fpAnim != null) fpAnim.unityAnimator = a; });
            }
            hero.transform.position = new Vector3(0f, -2.0f, -1.0f);
            hero.transform.rotation = Quaternion.Euler(0f, -18f, 0f);
            hero.transform.localScale = Vector3.one * 3.05f;

            var hLight = hero.AddComponent<Light2D>();
            hLight.lightType = Light2D.LightType.Point;
            hLight.color = new Color(1f, 0.74f, 0.34f, 1f);
            hLight.intensity = 2.6f;
            hLight.pointLightInnerRadius = 1.2f;
            hLight.pointLightOuterRadius = 8.5f;
            ConfigureLightSortingLayers(hLight);

            var gLight = new GameObject("Global Light 2D").AddComponent<Light2D>();
            gLight.lightType = Light2D.LightType.Global;
            gLight.color = new Color(0.68f, 0.78f, 0.96f, 1f);
            gLight.intensity = 0.52f;
            ConfigureLightSortingLayers(gLight);

            var dust = AddSimpleParticles(hero, "TitleEmbers", mats.particleSpark, new Color(1f, 0.80f, 0.38f, 0.82f),
                14f, 2.2f, 5.0f, 0.05f, 0.14f, 0.25f, 0.9f, EmberLayers.SortFX, 5, worldSpace: true, grav: -0.18f);
            var sh = dust.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(16f, 2f, 1f);

            var fog = MakeProp(null, "TitleFog", art.fogBand, mats.unlitSprite, new Vector3(0f, -1.2f, -2.5f),
                EmberLayers.SortForeground, 2, new Color(0.76f, 0.84f, 0.95f, 0.26f), new Vector3(1.8f, 0.8f, 1f));
            var drift = fog.AddComponent<AmbientFogDrift>();
            drift.driftSpeed = 0.25f; drift.wrapMinX = -16f; drift.wrapMaxX = 16f;

            EditorSceneManager.SaveScene(scene, BootScenePath);
        }

        // ---------------- Zone 1: The Gray Edge (SRS 4.2 + 3D forest.glb + flame_princess.glb) ----------------

        static void BuildZone1Scene(ArtBundle art, MaterialBundle mats, TileBundle tiles, ConfigBundle cfg, PrefabBundle prefabs)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Reload saved persistent Tile assets AFTER NewScene so Unity 6 keeps valid asset references
            tiles = LoadTileBundle();

            // ---- Playable Ground Tilemap (textured straight from forest.glb Floor + bark!) ----
            var gridGo = new GameObject("Grid", typeof(Grid));
            var levelGo = new GameObject("GroundTilemap");
            levelGo.layer = EmberLayers.SafeLayer(EmberLayers.Ground);
            levelGo.transform.SetParent(gridGo.transform, false);

            var tilemap = levelGo.AddComponent<Tilemap>();
            var tmRenderer = levelGo.AddComponent<TilemapRenderer>();
            tmRenderer.sharedMaterial = mats.worldRestore;
            tmRenderer.sortingLayerName = EmberLayers.SortGround;
            tmRenderer.sortingOrder = 0;

            // Merged static BoxCollider2D spans per contiguous horizontal tile run:
            // guaranteed Frame-0 collision in Unity 6 with zero internal tile seam snagging!
            var colRoot = new GameObject("GroundColliders");
            colRoot.layer = EmberLayers.SafeLayer(EmberLayers.Ground);
            colRoot.transform.SetParent(gridGo.transform, false);
            var groundRb = colRoot.AddComponent<Rigidbody2D>();
            groundRb.bodyType = RigidbodyType2D.Static;
            int boxCount = 0;

            int rows = Zone1Map.Length;
            int cols = Zone1Map[0].Length;
            Vector3 playerStart = new Vector3(4.5f, 3.58f, 0f);
            var marks = new List<(char c, int x, int y)>();
            var exposedGroundTops = new List<(int x, int y)>();
            int paintedCount = 0;

            bool IsSolid(int r, int c) => r >= 0 && r < rows && c >= 0 && c < Zone1Map[r].Length && Zone1Map[r][c] == '#';
            bool IsPlat(int r, int c) => r >= 0 && r < rows && c >= 0 && c < Zone1Map[r].Length && Zone1Map[r][c] == '-';

            for (int r = 0; r < rows; r++)
            {
                int y = rows - 1 - r;
                string line = Zone1Map[r];
                int runStart = -1;
                char runKind = '\0';

                void FlushRun(int runEndExclusive)
                {
                    if (runStart < 0) return;
                    int len = runEndExclusive - runStart;
                    var bc = colRoot.AddComponent<BoxCollider2D>();
                    bc.sharedMaterial = art.noFriction;
                    if (runKind == '-')
                    {
                        // Slimmer organic floating platform collider aligned with top moss surface
                        bc.size = new Vector2(len, 0.62f);
                        bc.offset = new Vector2(runStart + len * 0.5f, y + 1f - 0.31f);
                    }
                    else
                    {
                        bc.size = new Vector2(len, 1f);
                        bc.offset = new Vector2(runStart + len * 0.5f, y + 0.5f);
                    }
                    boxCount++;
                    runStart = -1;
                    runKind = '\0';
                }

                for (int x = 0; x < line.Length; x++)
                {
                    char ch = line[x];
                    if (ch == '#' || ch == '-')
                    {
                        if (runStart < 0) { runStart = x; runKind = ch; }
                        else if (runKind != ch) { FlushRun(x); runStart = x; runKind = ch; }
                    }
                    else
                    {
                        FlushRun(x);
                    }

                    if (ch == '#')
                    {
                        bool up = IsSolid(r - 1, x);
                        bool left = IsSolid(r, x - 1);
                        bool right = IsSolid(r, x + 1);
                        Tile chosen;
                        if (!up)
                        {
                            if (!left && !right) chosen = tiles.topSingle;
                            else if (!left) chosen = tiles.topLeft;
                            else if (!right) chosen = tiles.topRight;
                            else chosen = tiles.topMid;
                            if (x > 0 && x < cols - 1)
                                exposedGroundTops.Add((x, y + 1));
                        }
                        else if (!left) chosen = tiles.sideLeft;
                        else if (!right) chosen = tiles.sideRight;
                        else chosen = ((x * 17 + y * 31) % 3 == 0) ? tiles.fillB : tiles.fillA;

                        tilemap.SetTile(new Vector3Int(x, y, 0), chosen);
                        paintedCount++;

                        // Extend solid forest earth deep underground (y = -4..-1) under non-gap floor columns
                        if (y == 0)
                        {
                            for (int dy = -1; dy >= -4; dy--)
                            {
                                Tile sub = !left ? tiles.sideLeft : (!right ? tiles.sideRight : (((x * 13 + dy * 29) & 1) == 0 ? tiles.fillA : tiles.fillB));
                                tilemap.SetTile(new Vector3Int(x, dy, 0), sub);
                                paintedCount++;
                            }
                        }
                    }
                    else if (ch == '-')
                    {
                        bool left = IsPlat(r, x - 1);
                        bool right = IsPlat(r, x + 1);
                        tilemap.SetTile(new Vector3Int(x, y, 0), !left ? tiles.platLeft : (!right ? tiles.platRight : tiles.platMid));
                        paintedCount++;
                    }
                    else if (ch == 'P')
                    {
                        playerStart = new Vector3(x + 0.5f, y + 0.58f, 0f);
                    }
                    else if (ch != '.')
                    {
                        marks.Add((ch, x, y));
                    }
                }
                FlushRun(line.Length);
            }
            tilemap.RefreshAllTiles();
            tilemap.CompressBounds();
            EditorUtility.SetDirty(tilemap);
            BoundsInt cb = tilemap.cellBounds;
            if (paintedCount == 0 || cb.size.x == 0 || boxCount == 0)
                throw new Exception($"Ground build failed: painted={paintedCount}, bounds={cb}, colliders={boxCount}.");
            Debug.Log($"[Ember] Painted {paintedCount} ground/platform tiles, bounds {cb}, merged BoxCollider2Ds={boxCount}.");

            // ---- Managers ----
            var mgrRoot = new GameObject("Zone Managers");
            var zoneMgr = mgrRoot.AddComponent<ZoneManager>();
            var respawnMgr = mgrRoot.AddComponent<RespawnManager>();
            mgrRoot.AddComponent<ColorRestore>();

            var fallbackAudio = new GameObject("AudioManager (Zone Fallback)").AddComponent<AudioManager>();
            WireZone1Audio(fallbackAudio);

            zoneMgr.config = cfg.zone1;
            zoneMgr.groundTilemap = tilemap;
            zoneMgr.emberPrefab = prefabs.ember;
            zoneMgr.wardenPrefab = prefabs.warden;

            // ---- Player (3D flame_princess.glb!) ----
            var playerGo = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.spirit);
            playerGo.name = "Spirit (Player)";
            playerGo.transform.position = playerStart;
            var pc = playerGo.GetComponent<PlayerController2D>();
            pc.killY = -2.5f; // gap fall triggers clearly below the y=3 playable surface
            respawnMgr.playerController = pc;
            respawnMgr.playerFlame = playerGo.GetComponent<Flame>();
            respawnMgr.playerVisuals = playerGo.GetComponent<FlameVisuals>();

            // ---- Camera & Global Lighting ----
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5.6f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 160f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = cfg.zone1.skyFogColor;
            camGo.AddComponent<UniversalAdditionalCameraData>();
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(playerStart.x + 5.5f, 6.4f, CameraZ);

            var follow = camGo.AddComponent<CameraFollow2D>();
            follow.target = playerGo.transform;
            follow.cameraZ = CameraZ;
            follow.offset = new Vector2(0f, 2.4f);
            // Ground top sits at y=3, so yMin=0.8 frames 2.2 u of pine-needle ground across the lower fifth!
            follow.bounds = new Rect(cb.xMin, 0.8f, cb.size.x, 18.5f);

            var globalLight = new GameObject("Global Light 2D").AddComponent<Light2D>();
            globalLight.lightType = Light2D.LightType.Global;
            globalLight.color = cfg.zone1.ambientLightColor;
            globalLight.intensity = cfg.zone1.ambientLightIntensity;
            ConfigureLightSortingLayers(globalLight);
            zoneMgr.globalLight = globalLight;

            // ---- Entities ----
            var entities = new GameObject("Zone Entities").transform;
            marks.Sort((a, b) => a.x.CompareTo(b.x));
            StoryLine[] mems = { cfg.mem1, cfg.mem2, cfg.mem3 };
            int spiritIdx = 0;

            foreach (var m in marks)
            {
                switch (m.c)
                {
                    case 'E':
                    {
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.ember, entities);
                        go.transform.position = new Vector3(m.x + 0.5f, m.y + 0.65f, -0.15f);
                        break;
                    }
                    case 'S':
                    {
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.deadSpirit, entities);
                        go.name = $"DeadSpirit_{spiritIdx + 1}";
                        go.transform.position = new Vector3(m.x + 0.5f, m.y, 0f);
                        var ds = go.GetComponent<DeadSpirit>();
                        ds.memoryLine = spiritIdx < mems.Length ? mems[spiritIdx] : null;
                        ds.unlocksFireball = (spiritIdx == 0);
                        spiritIdx++;
                        break;
                    }
                    case 'T':
                    {
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.thorns, entities);
                        go.transform.position = new Vector3(m.x + 0.5f, m.y, -0.1f);
                        break;
                    }
                    case 'L':
                    {
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.lantern, entities);
                        go.transform.position = new Vector3(m.x + 0.5f, m.y, 0.05f);
                        break;
                    }
                    case 'X':
                    {
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.exitPortal, entities);
                        go.transform.position = new Vector3(m.x + 0.5f, m.y, 0.05f);
                        zoneMgr.exitPortal = go.GetComponent<ExitPortal>();
                        break;
                    }
                }
            }

            // Two Obsidian Wardens on flat ground after Dead Spirit 2 (SRS 4.2)
            for (int i = 0; i < WardenDefs.Length; i++)
            {
                var wd = WardenDefs[i];
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.warden, entities);
                go.name = $"ObsidianWarden_{i + 1}";
                go.transform.position = new Vector3(wd.x + 0.5f, wd.y, 0f);
                var ai = go.GetComponent<WardenAI>();
                ai.minX = wd.minX;
                ai.maxX = wd.maxX;
            }

            // Extra lightable abandoned forest lanterns along the path (SRS 4.6 + FR-FIRE-08)
            foreach (var (lx, ly) in new[] { (6, 3), (39, 3), (68, 6), (81, 4), (116, 3) })
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.lantern, entities);
                go.name = $"EmberLantern_@{lx}";
                go.transform.position = new Vector3(lx + 0.5f, ly, 0.05f);
            }

            // ---- Tutorial Hints ----
            var hintsRoot = new GameObject("Tutorial Hints").transform;
            foreach (var h in TutorialHints)
            {
                var go = new GameObject($"Hint_@{h.x}");
                go.transform.SetParent(hintsRoot, false);
                go.transform.position = new Vector3(h.x + 0.5f, cb.yMin + cb.size.y * 0.5f, 0f);
                go.layer = EmberLayers.SafeLayer(EmberLayers.Interactable);
                var col = go.AddComponent<BoxCollider2D>();
                col.isTrigger = true;
                col.size = new Vector2(1.4f, cb.size.y);
                var st = go.AddComponent<StoryTrigger>();
                st.fallbackHintText = h.text;
                st.fallbackDuration = 6.2f;
            }

            // ---- 3D forest.glb World & Rolling Ground! ----
            Build3DForestWorld(art, mats, camGo.transform);

            // ---- Environmental Storytelling & forest.glb Ferns/Bushes along playable path ----
            DecorateZone1Environment(art, mats, exposedGroundTops);

            // ---- Ambient Floating Forest Dust / Ash Motes ----
            var dustGo = new GameObject("AmbientForestDust");
            dustGo.transform.SetParent(camGo.transform, false);
            dustGo.transform.localPosition = new Vector3(0f, 0f, 22f);
            var dust = AddSimpleParticles(dustGo, "Motes", mats.particleGlow, new Color(0.84f, 0.92f, 1.0f, 0.36f),
                15f, 4.0f, 8.0f, 0.04f, 0.12f, 0.08f, 0.35f, EmberLayers.SortFX, 2, worldSpace: true, grav: -0.02f);
            var dsh = dust.shape;
            dsh.shapeType = ParticleSystemShapeType.Box;
            dsh.scale = new Vector3(26f, 13f, 1f);

            EditorSceneManager.SaveScene(scene, Zone1ScenePath);
        }

        /// <summary>Builds the continuous 3D pine, spruce, fern, bush, and undulating forest-floor world
        /// directly from forest.glb tiled across the full 136 u Zone 1 path.</summary>
        static void Build3DForestWorld(ArtBundle art, MaterialBundle mats, Transform camTransform)
        {
            var worldRoot = new GameObject("ForestWorld_3D (forest.glb)").transform;

            // Camera-locked moody twilight sky gradient strictly behind all 3D geometry
            MakeProp(camTransform, "SkyGradient", art.skyGrad, mats.unlitSprite,
                new Vector3(0f, 0f, 105f), EmberLayers.SortBgFar, -100, Color.white, new Vector3(18f, 1.0f, 1f));

            // 4 large tiled 3D forest.glb chunks covering x = -12 .. +158, Z = +3.5 .. +42
            // Raw forest.glb spans ~16.2 u wide/deep and ~2.74 u tall -> scale (2.85, 4.45, 2.35) => ~46 u wide x 12.2 u tall x 38 u deep!
            float[] chunkCentersX = { 10f, 52f, 94f, 136f };
            float[] chunkYaws = { 0f, 90f, 180f, 270f }; // rotate each chunk so every clearing feels unique & organic!
            for (int i = 0; i < chunkCentersX.Length; i++)
            {
                var chunk = new GameObject($"ForestChunk_{i}").transform;
                chunk.SetParent(worldRoot, false);
                // Keep Z >= 29.5 so 90/270-degree rotated chunks (half-extent ~25.5 u) never clip in front of the player at Z=-1!
                chunk.position = new Vector3(chunkCentersX[i], 2.82f, 29.5f);
                chunk.rotation = Quaternion.Euler(0f, chunkYaws[i], 0f);

                var floor = InstantiateAssigned3D(
                    art.forestFloorModel, chunk, "ForestFloor_3D",
                    mats.forestMats, "Floor", EmberLayers.SortBgMid, -25);
                floor.transform.localScale = new Vector3(2.90f, 2.55f, 2.40f);

                var trees = InstantiateAssigned3D(
                    art.forestTreesModel, chunk, "ForestTrees_3D",
                    mats.forestMats, "Green_Elka", EmberLayers.SortBgMid, -15);
                trees.transform.localScale = new Vector3(2.90f, 4.55f, 2.40f);
            }

            // Secondary deeper ridge of forest.glb trees for lush horizon canopy density
            for (int i = 0; i < 3; i++)
            {
                var farChunk = InstantiateAssigned3D(
                    art.forestTreesModel, worldRoot, $"ForestCanopyFar_{i}",
                    mats.forestMats, "Green_sosna_001", EmberLayers.SortBgFar, -40);
                farChunk.transform.position = new Vector3(22f + i * 48f, 4.0f, 44f);
                farChunk.transform.rotation = Quaternion.Euler(0f, 45f + i * 90f, 0f);
                farChunk.transform.localScale = new Vector3(3.4f, 5.4f, 2.6f);
            }

            // Near playable-edge 3D forest_floor.obj rolling grass strips right behind solid ground (skipping below gap bottom!)
            // Placed at y = 2.75, Z = +5.2 so gaps stay dark, readable, and visually grounded in the forest terrain
            for (int i = 0; i < 6; i++)
            {
                var bank = InstantiateAssigned3D(
                    art.forestFloorModel, worldRoot, $"ForestGroundBank_{i}",
                    mats.forestMats, "Floor", EmberLayers.SortBgNear, -5);
                bank.transform.position = new Vector3(11f + i * 24f, 2.86f, 8.2f);
                bank.transform.rotation = Quaternion.Euler(6f, (i % 2 == 0) ? 0f : 180f, 0f);
                bank.transform.localScale = new Vector3(1.65f, 1.35f, 0.72f);
            }

            // Subtle drifting twilight mist bands weaving between the 3D pine trees & across the foreground
            var mistRoot = new GameObject("ForestMist").transform;
            mistRoot.SetParent(worldRoot, false);
            for (int i = 0; i < 8; i++)
            {
                var fg = MakeProp(mistRoot, $"MidFog_{i}", art.fogBand, mats.unlitSprite,
                    new Vector3(i * 20f, 4.4f + (i % 2) * 1.1f, 3.2f), EmberLayers.SortBgNear, 2,
                    new Color(0.68f, 0.76f, 0.88f, 0.22f), new Vector3(1.6f, 0.9f, 1f));
                fg.AddComponent<AmbientFogDrift>().driftSpeed = 0.28f + (i % 3) * 0.08f;
            }
            for (int i = 0; i < 9; i++)
            {
                var fg = MakeProp(mistRoot, $"ForeFog_{i}", art.fogBand, mats.unlitSprite,
                    new Vector3(i * 18f, 2.5f, -2.8f), EmberLayers.SortForeground, 10,
                    new Color(0.76f, 0.84f, 0.96f, 0.18f), new Vector3(1.4f, 0.6f, 1f));
                fg.AddComponent<AmbientFogDrift>().driftSpeed = -0.34f - (i % 2) * 0.1f;
            }
        }

        static void DecorateZone1Environment(ArtBundle art, MaterialBundle mats, List<(int x, int y)> tops)
        {
            var props = new GameObject("Environment Props").transform;

            // Standing rocks framing major landmarks
            foreach (var (rx, ry, sc) in new[] { (11, 3, 0.85f), (25, 3, 0.72f), (41, 3, 0.98f), (55, 3, 0.8f), (78, 5, 0.8f), (94, 3, 0.8f), (120, 3, 0.88f), (132, 3, 1.18f) })
            {
                MakeProp(props, $"Rock_{rx}", art.rocks, mats.worldRestore,
                    new Vector3(rx + 0.5f, ry - 0.04f, 0.45f), EmberLayers.SortBgNear, 5,
                    new Color(0.88f, 0.90f, 0.94f, 1f), new Vector3(sc, sc, 1f));
            }

            // Gnarled roots framing root jump mound & exit descent
            MakeProp(props, "RootMound_Tutorial", art.rootArch, mats.worldRestore,
                new Vector3(22.5f, 3.0f, 0.2f), EmberLayers.SortInteractables, 0, Color.white, new Vector3(1.15f, 0.92f, 1f));
            MakeProp(props, "RootArch_Exit", art.rootArch, mats.worldRestore,
                new Vector3(128.5f, 2.95f, 0.35f), EmberLayers.SortBgNear, 6, Color.white, new Vector3(1.45f, 1.35f, 1f));

            // Path of old footprints leading right toward the roots (SRS 4.6)
            foreach (var (fx, fy) in new[] { (6.5f, 3.02f), (13.8f, 3.02f), (27.2f, 3.02f), (40.5f, 3.02f), (86.5f, 3.02f), (109.5f, 3.02f), (126.5f, 3.02f) })
            {
                MakeProp(props, $"Footprints_{fx:0}", art.footprints, mats.worldRestore,
                    new Vector3(fx, fy, -0.05f), EmberLayers.SortGround, 3, new Color(0.95f, 0.92f, 0.85f, 0.72f), Vector3.one);
            }

            // Real forest.glb ferns, bushes, spruce sprigs, wildflowers & mushrooms along playable ground!
            var rng = new System.Random(2026);
            foreach (var (tx, ty) in tops)
            {
                if (tx < 2 || tx > 133) continue;
                int roll = rng.Next(100);
                float jitter = (float)(rng.NextDouble() * 0.4 - 0.2);
                float sign = rng.Next(2) == 0 ? 1f : -1f;
                if (roll < 24 && art.forestFern != null)
                {
                    float sc = 0.72f + (float)rng.NextDouble() * 0.48f;
                    MakeProp(props, $"Fern_{tx}", art.forestFern, mats.foliageRestore,
                        new Vector3(tx + 0.5f + jitter, ty - 0.06f, 0.18f), EmberLayers.SortInteractables, 2,
                        Color.white, new Vector3(sign * sc, sc, 1f));
                }
                else if (roll < 36 && art.forestBush != null)
                {
                    float sc = 0.65f + (float)rng.NextDouble() * 0.42f;
                    MakeProp(props, $"Bush_{tx}", art.forestBush, mats.foliageRestore,
                        new Vector3(tx + 0.5f + jitter, ty - 0.08f, 0.30f), EmberLayers.SortInteractables, 1,
                        Color.white, new Vector3(sign * sc, sc, 1f));
                }
                else if (roll < 50)
                {
                    Sprite fl = rng.Next(2) == 0 ? art.flowerA : art.flowerB;
                    float sc = 0.72f + (float)rng.NextDouble() * 0.36f;
                    MakeProp(props, $"Flower_{tx}", fl, mats.foliageRestore,
                        new Vector3(tx + 0.5f + jitter, ty - 0.03f, 0.12f), EmberLayers.SortInteractables, 4,
                        Color.white, new Vector3(sign * sc, sc, 1f));
                }
                else if (roll < 58 && art.mushA != null && art.mushB != null)
                {
                    Sprite mu = rng.Next(2) == 0 ? art.mushA : art.mushB;
                    float sc = 0.82f + (float)rng.NextDouble() * 0.36f;
                    MakeProp(props, $"Mushrooms_{tx}", mu, mats.worldRestore,
                        new Vector3(tx + 0.5f + jitter, ty - 0.03f, 0.10f), EmberLayers.SortInteractables, 4,
                        Color.white, new Vector3(sign * sc, sc, 1f));
                }

                // Occasional soft silhouetted foreground fern tuft framing the bottom edge!
                if (tx % 9 == 2 && art.forestFern != null)
                {
                    MakeProp(props, $"ForeFern_{tx}", art.forestFern, mats.foliageRestore,
                        new Vector3(tx + 0.5f, ty - 0.25f, -2.0f), EmberLayers.SortForeground, 4,
                        new Color(0.45f, 0.52f, 0.55f, 0.85f), new Vector3(sign * 1.1f, 0.95f, 1f));
                }
            }
        }

        static GameObject MakeProp(Transform parent, string name, Sprite sprite, Material mat,
            Vector3 pos, string sortLayer, int sortOrder, Color tint, Vector3 scale)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            if (mat != null) sr.sharedMaterial = mat;
            sr.sortingLayerName = sortLayer;
            sr.sortingOrder = sortOrder;
            sr.color = tint;
            return go;
        }

        static void WireZone1Audio(AudioManager a)
        {
            a.musicStems = new[]
            {
                LoadClip("music_layer0_drone"),
                LoadClip("music_layer1_piano"),
                LoadClip("music_layer2_strings"),
                LoadClip("music_layer3_bells"),
            };
            a.windAmbience = LoadClip("ambience_wind");
            a.birdsAmbience = LoadClip("ambience_birds");
            a.flameCrackleLoop = LoadClip("flame_crackle");
            a.jump = LoadClip("jump");
            a.land = LoadClip("land");
            a.dash = LoadClip("dash");
            a.lightBurst = LoadClip("light_burst");
            a.fireball = LoadClip("fireball");
            a.fireballHit = LoadClip("fireball_hit");
            a.hurt = LoadClip("hurt");
            a.pickup = LoadClip("pickup");
            a.spark = LoadClip("spark");
            a.extinguish = LoadClip("extinguish");
            a.wardenCharge = LoadClip("warden_charge");
            a.wardenStagger = LoadClip("warden_stagger");
            a.wardenDispel = LoadClip("warden_dispel");
            a.thornBurn = LoadClip("thorn_burn");
            a.lanternIgnite = LoadClip("lantern_ignite");
            a.portalOpen = LoadClip("portal_open");
            a.uiClick = LoadClip("ui_click");
            a.wardenHum = LoadClip("warden_hum");
        }

        static AudioClip LoadClip(string baseName)
        {
            foreach (var ext in new[] { ".wav", ".ogg", ".mp3" })
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>($"{AudioZone1}/{baseName}{ext}");
                if (c != null) return c;
            }
            return null;
        }

        // ---------------- Validation & SRS Audit ----------------

        static string ValidateZone1()
        {
            EditorSceneManager.OpenScene(Zone1ScenePath, OpenSceneMode.Single);
            var embers = UnityEngine.Object.FindObjectsByType<EmberPickup>(FindObjectsSortMode.None);
            var spirits = UnityEngine.Object.FindObjectsByType<DeadSpirit>(FindObjectsSortMode.None);
            var wardens = UnityEngine.Object.FindObjectsByType<WardenAI>(FindObjectsSortMode.None);
            var thorns = UnityEngine.Object.FindObjectsByType<ThornBarrier>(FindObjectsSortMode.None);
            var lanterns = UnityEngine.Object.FindObjectsByType<EmberLantern>(FindObjectsSortMode.None);
            var portals = UnityEngine.Object.FindObjectsByType<ExitPortal>(FindObjectsSortMode.None);
            var zm = UnityEngine.Object.FindFirstObjectByType<ZoneManager>();
            var player = UnityEngine.Object.FindFirstObjectByType<PlayerController2D>();
            var tm = zm != null ? zm.groundTilemap : UnityEngine.Object.FindFirstObjectByType<Tilemap>();
            var colRootGo = GameObject.Find("GroundColliders");
            var groundBoxes = colRootGo != null ? colRootGo.GetComponents<BoxCollider2D>() : Array.Empty<BoxCollider2D>();
            int nonNullTiles = 0;
            if (tm != null)
            {
                foreach (var pos in tm.cellBounds.allPositionsWithin)
                    if (tm.GetTile(pos) != null) nonNullTiles++;
            }

            var fpSmrCheck = player != null ? player.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
            var fpAnimCheck = player != null ? player.GetComponentInChildren<FlamePrincessAnimator>(true) : null;
            int fpVerts = (fpSmrCheck != null && fpSmrCheck.sharedMesh != null) ? fpSmrCheck.sharedMesh.vertexCount : 0;
            int fpBones = (fpSmrCheck != null && fpSmrCheck.bones != null) ? fpSmrCheck.bones.Length : 0;
            int riggedWardens = 0;
            foreach (var w in wardens)
                if (w.rigRenderers != null && w.rigRenderers.Length == 7 && w.swordPivot != null) riggedWardens++;

            var issues = new List<string>();
            if (tm == null || nonNullTiles < 400) issues.Add($"GroundTilemap missing tiles (found {nonNullTiles}, expected >= 400).");
            if (groundBoxes.Length < 8) issues.Add($"GroundColliders missing BoxCollider2Ds (found {groundBoxes.Length}).");
            if (tm != null && tm.GetTile(new Vector3Int(4, 2, 0)) == null) issues.Add("Missing ground tile right under Player start (4, 2).");
            if (embers.Length != 10) issues.Add($"Expected 10 Embers (SRS 4.1), found {embers.Length}.");
            if (spirits.Length != 3) issues.Add($"Expected 3 Dead Spirits (SRS 4.1), found {spirits.Length}.");
            if (wardens.Length != 2) issues.Add($"Expected 2 Obsidian Wardens (SRS 4.2), found {wardens.Length}.");
            if (riggedWardens != wardens.Length) issues.Add($"Expected all Wardens to use the 7-part articulated rig ({riggedWardens}/{wardens.Length}).");
            if (thorns.Length < 1) issues.Add("Expected at least 1 Thorn Barrier (SRS FR-FIRE-10).");
            if (portals.Length != 1) issues.Add($"Expected 1 Exit Portal, found {portals.Length}.");
            if (player == null) issues.Add("Missing Spirit (Player).");
            if (fpSmrCheck == null || fpVerts < 20000 || fpBones != 11 || fpAnimCheck == null)
                issues.Add($"11-bone skinned Flame Princess rig missing on Player (verts={fpVerts}, bones={fpBones}).");

            int lProj = LayerMask.NameToLayer(EmberLayers.Projectile);
            int lPlayer = LayerMask.NameToLayer(EmberLayers.Player);
            int lEnemy = LayerMask.NameToLayer(EmberLayers.Enemy);
            int lGround = LayerMask.NameToLayer(EmberLayers.Ground);
            int lInter = LayerMask.NameToLayer(EmberLayers.Interactable);
            if (lProj < 0 || !Physics2D.GetIgnoreLayerCollision(lProj, lPlayer)
                || Physics2D.GetIgnoreLayerCollision(lProj, lEnemy)
                || Physics2D.GetIgnoreLayerCollision(lProj, lGround)
                || Physics2D.GetIgnoreLayerCollision(lProj, lInter))
            {
                issues.Add("Projectile physics layer collision matrix does not match SRS 5.3.");
            }

            string budgetSummary = "No ZoneConfig.";
            if (zm != null && zm.config != null && !zm.config.ValidateBudget(3, out budgetSummary))
                issues.Add("Budget check FAILED: " + budgetSummary);

            string body = (issues.Count == 0
                ? "[Ember] ZONE 1 SRS VALIDATION: ALL CHECKS PASSED\n"
                : $"[Ember] ZONE 1 SRS VALIDATION: {issues.Count} ISSUE(S)\n")
                + $"- Ground tiles painted: {nonNullTiles} (merged BoxCollider2Ds: {groundBoxes.Length})\n"
                + $"- Player 11-bone skinned rig (flame_princess_highpole.glb): {fpVerts} verts, {fpBones} bones\n"
                + $"- Embers: {embers.Length} / 10\n"
                + $"- Dead Spirits: {spirits.Length} / 3\n"
                + $"- Obsidian Wardens (7-part articulated rigs): {riggedWardens} / {wardens.Length}\n"
                + $"- Thorn Barriers: {thorns.Length}\n"
                + $"- Lightable Ember Lanterns: {lanterns.Length}\n"
                + $"- Exit Portals: {portals.Length}\n"
                + $"- {budgetSummary}";

            if (issues.Count > 0)
            {
                body += "\nIssues:\n - " + string.Join("\n - ", issues);
                throw new Exception(body);
            }
            return body;
        }

        // ---------------- Real URP 2D+3D Camera Screenshot Capture ----------------

        static void CaptureVerificationScreenshots(string outDir)
        {
            Directory.CreateDirectory(outDir);
            const int W = 1280, H = 720;

            // 1. Boot live title diorama (forest.glb + flame_princess.glb!)
            EditorSceneManager.OpenScene(BootScenePath, OpenSceneMode.Single);
            Shader.SetGlobalFloat("_EmberGlobalRestore", 0f);
            Shader.SetGlobalFloat("_EmberZoneProgress", 0.25f);
            Shader.SetGlobalFloat("_EmberRestoreCount", 1f);
            var bootArr = new Vector4[16];
            bootArr[0] = new Vector4(0f, -1.2f, 7.5f, 0.55f);
            Shader.SetGlobalVectorArray("_EmberRestoreZones", bootArr);
            Shader.SetGlobalVector("_EmberSpiritPos", new Vector4(0f, -1.0f, 5.2f, 0.35f));
            RenderCameraToPng(Camera.main, Path.Combine(outDir, "shot_01_title_diorama.png"), W, H);

            // 2. Zone 1 start (desaturated grieving grey forest.glb + glowing Flame Princess!)
            EditorSceneManager.OpenScene(Zone1ScenePath, OpenSceneMode.Single);
            var cam = Camera.main;
            Shader.SetGlobalFloat("_EmberRestoreCount", 0f);
            Shader.SetGlobalFloat("_EmberGlobalRestore", 0f);
            Shader.SetGlobalFloat("_EmberZoneProgress", 0f);
            Shader.SetGlobalVector("_EmberSpiritPos", new Vector4(4.5f, 3.8f, 2.8f, 0.30f));
            cam.transform.position = new Vector3(11.0f, 6.2f, CameraZ);
            RenderCameraToPng(cam, Path.Combine(outDir, "shot_02_zone1_start_gray.png"), W, H);

            // 3. Closeup on Flame Princess on forest.glb ground!
            float origOrtho = cam.orthographicSize;
            cam.orthographicSize = 2.6f;
            cam.transform.position = new Vector3(5.2f, 4.3f, CameraZ);
            RenderCameraToPng(cam, Path.Combine(outDir, "shot_03_flame_princess_closeup.png"), W, H);
            cam.orthographicSize = origOrtho;

            // 4. Zone 1 Dead Spirit 1 + Thorn Barrier mid-color-restoration wave!
            var zones = new Vector4[16];
            zones[0] = new Vector4(47.5f, 4.0f, 10.5f, 0.95f);
            Shader.SetGlobalFloat("_EmberRestoreCount", 1f);
            Shader.SetGlobalVectorArray("_EmberRestoreZones", zones);
            Shader.SetGlobalFloat("_EmberZoneProgress", 0.35f);
            Shader.SetGlobalVector("_EmberSpiritPos", new Vector4(45.2f, 3.8f, 3.2f, 0.30f));
            var player = GameObject.Find("Spirit (Player)");
            if (player != null) player.transform.position = new Vector3(45.2f, 3.58f, 0f);
            var ds1 = GameObject.Find("DeadSpirit_1")?.GetComponent<DeadSpirit>();
            if (ds1 != null)
            {
                ds1.spriteRenderer.sprite = ds1.awakenedSprite;
                ds1.spiritLight.intensity = 1.75f;
                ds1.spiritLight.pointLightOuterRadius = 5.8f;
            }
            cam.transform.position = new Vector3(48.5f, 6.3f, CameraZ);
            RenderCameraToPng(cam, Path.Combine(outDir, "shot_04_zone1_color_restore.png"), W, H);

            // 5. Zone 1 Obsidian Warden 1 arena facing Flame Princess!
            Shader.SetGlobalVector("_EmberSpiritPos", new Vector4(86.0f, 3.9f, 4.4f, 0.30f));
            if (player != null) player.transform.position = new Vector3(85.8f, 3.58f, 0f);
            cam.transform.position = new Vector3(90.0f, 6.2f, CameraZ);
            RenderCameraToPng(cam, Path.Combine(outDir, "shot_05_zone1_warden.png"), W, H);

            ColorRestore.ResetGlobalsOnly();
            EditorSceneManager.OpenScene(Zone1ScenePath, OpenSceneMode.Single);
        }

        static void RenderCameraToPng(Camera cam, string filePath, int width, int height)
        {
            if (cam == null) return;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            File.WriteAllBytes(filePath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            Debug.Log("[Ember] Captured screenshot: " + filePath);
        }
    }
}
