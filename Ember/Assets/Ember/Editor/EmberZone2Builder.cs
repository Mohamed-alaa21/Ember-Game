using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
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
    /// Companion partial builder for Zone 2: The Hollow (SRS 4.1, 4.3, 4.6, 5.3).
    ///   - 3D Environment: forest_lighting_wip.glb (dual-UV baked fiery forest lighting + ColorRestore)
    ///   - 3D Enemies: knight_artorias_and_great_grey_wolf_sif.glb
    ///       * Abyss Knight (Artorias, 17-bone skinned rig) — throws heavy-draining Black Ball (DarkOrb)
    ///       * Great Grey Wolf (Sif, 16-bone skinned rig) — fast pack hunter paired with each Knight
    ///   - Mechanics: Light Burst [Q] unlocked at entrance, Hidden Platforms, Ember Lanterns,
    ///     3 Dead Spirits, 6 Embers (SRS budget: 8 of 9 — PASS), Flame heal on enemy kill.
    /// </summary>
    public static partial class EmberProjectBuilder
    {
        const string Zone2ScenePath = SceneDir + "/Zone2_Hollow.unity";
        const string ModelsForestZ2 = Root + "/Models/ForestZone2";
        const string ModelsForestZ2Tex = ModelsForestZ2 + "/Textures";
        const string ModelsHollow = Root + "/Models/HollowEnemies";
        const string ModelsHollowTex = ModelsHollow + "/Textures";

        class TexturedRigData
        {
            public Mesh mesh;
            public int[] submeshMatIds;
            public string[] boneNames;
            public int[] boneParents;
            public Vector3[] boneRestPos;
        }

        [MenuItem("Ember/Build Zone 2 Only (The Hollow)")]
        public static void BuildZone2OnlyMenu()
        {
            EnsureFolders();
            ConfigureLayersAndPhysics();
            AssetDatabase.Refresh();
            string report = BuildZone2Core(openWhenDone: true);
            EnsureAllScenesInBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(report);
            EditorUtility.DisplayDialog("Ember Zone 2 Built",
                report + "\n\nZone2_Hollow.unity is open and ready — press Play!",
                "OK");
        }

        [MenuItem("Ember/Open Zone 2 (The Hollow)")]
        public static void OpenZone2Menu()
        {
            if (!File.Exists(Zone2ScenePath))
            {
                BuildZone2OnlyMenu();
                return;
            }
            EditorSceneManager.OpenScene(Zone2ScenePath, OpenSceneMode.Single);
        }

        [MenuItem("Ember/Validate Zone 2 SRS Budget & Setup")]
        public static void ValidateZone2Menu()
        {
            string report = ValidateZone2();
            Debug.Log(report);
            EditorUtility.DisplayDialog("Ember Zone 2 Validation", report, "OK");
        }

        static void EnsureAllScenesInBuildSettings()
        {
            var list = new List<EditorBuildSettingsScene>();
            if (File.Exists(BootScenePath)) list.Add(new EditorBuildSettingsScene(BootScenePath, true));
            if (File.Exists(Zone1ScenePath)) list.Add(new EditorBuildSettingsScene(Zone1ScenePath, true));
            if (File.Exists(Zone2ScenePath)) list.Add(new EditorBuildSettingsScene(Zone2ScenePath, true));
            if (File.Exists(Zone3ScenePath)) list.Add(new EditorBuildSettingsScene(Zone3ScenePath, true));
            if (File.Exists(Zone4ScenePath)) list.Add(new EditorBuildSettingsScene(Zone4ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        static string BuildZone2Core(bool openWhenDone)
        {
            // Verify required shared prefabs exist (built by Zone 1 / Complete Project rebuild)
            var spiritPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Spirit.prefab");
            var emberPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/EmberPickup.prefab");
            var deadSpiritPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/DeadSpirit.prefab");
            var lanternPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/EmberLantern.prefab");
            var portalPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/ExitPortal.prefab");
            if (spiritPrefab == null || emberPrefab == null || deadSpiritPrefab == null || lanternPrefab == null || portalPrefab == null)
                throw new Exception("Shared prefabs missing — run 'Ember > Rebuild Complete Project (Boot + Zone 1 + Zone 2)' first.");

            // 1) Import Zone 2 3D forest_lighting_wip.glb mesh (EMBE, dual UV0+UV1) & textures
            var z2BaseAlpha = ConfigureTexture(ModelsForestZ2Tex + "/z2_base_alpha.png", isAlphaMask: true, maxSize: 1024);
            var z2BakedColor = ConfigureTexture(ModelsForestZ2Tex + "/z2_baked_color.png", isAlphaMask: false, maxSize: 1024);
            var z2VfxAlpha = ConfigureTexture(ModelsForestZ2Tex + "/z2_vfx_alpha.png", isAlphaMask: true, maxSize: 512);
            Mesh z2ForestMesh = LoadOrBuildForestZone2Mesh();

            var forestZ2Shader = Shader.Find("Ember/URP2D/ForestZone2-Lit")
                ?? throw new Exception("Missing shader Ember/URP2D/ForestZone2-Lit");
            var matForestBase = LoadOrCreateMat(MatDir + "/Mat_ForestZone2_Base.mat", forestZ2Shader, m =>
            {
                m.SetTexture("_AlphaTex", z2BaseAlpha);
                m.SetTexture("_BakedTex", z2BakedColor);
                m.SetColor("_BaseColor", Color.white);
                m.SetFloat("_Cutoff", 0.58f);
                m.SetFloat("_IsVFX", 0f);
                m.SetFloat("_BrightnessBoost", 1.62f);
                m.SetColor("_GrayTint", new Color(0.56f, 0.62f, 0.76f, 1f));
                m.SetFloat("_SaturationBoost", 1.32f);
                m.SetColor("_FogColor", new Color(0.042f, 0.040f, 0.068f, 1f));
                m.SetColor("_FogRestoredColor", new Color(0.16f, 0.068f, 0.042f, 1f));
                m.SetFloat("_FogStartZ", 12f);
                m.SetFloat("_FogEndZ", 56f);
                m.SetFloat("_FogMax", 0.62f);
                m.SetFloat("_WindSway", 0.06f);
                m.SetFloat("_DepthRestoreMix", 0.28f);
                m.SetFloat("_MinLightFloor", 0.38f);
            });
            var matForestVfx = LoadOrCreateMat(MatDir + "/Mat_ForestZone2_VFX.mat", forestZ2Shader, m =>
            {
                m.SetTexture("_AlphaTex", z2VfxAlpha);
                m.SetTexture("_BakedTex", z2BakedColor);
                m.SetColor("_BaseColor", new Color(1f, 0.86f, 0.56f, 1f));
                m.SetFloat("_Cutoff", 0.42f);
                m.SetFloat("_IsVFX", 1f);
                m.SetFloat("_BrightnessBoost", 2.0f);
                m.SetColor("_GrayTint", new Color(0.75f, 0.80f, 0.92f, 1f));
                m.SetFloat("_WindSway", 0.14f);
                m.SetFloat("_MinLightFloor", 0.85f);
            });

            // 2) Import Knight (Artorias) & Wolf (Sif) textures, 12 GLB materials, and EMBR skinned meshes
            var hollowTex = new Texture2D[11];
            for (int i = 0; i < 11; i++)
            {
                bool hasAlpha = (i == 3 || i == 4 || i == 10);
                hollowTex[i] = ConfigureTexture($"{ModelsHollowTex}/hollow_tex_{i}.png", isAlphaMask: hasAlpha, maxSize: 1024);
            }

            var enemyShader = Shader.Find("Ember/URP2D/HollowEnemy-Lit")
                ?? throw new Exception("Missing shader Ember/URP2D/HollowEnemy-Lit");
            var wolfFurShader = Shader.Find("Ember/URP2D/WolfFur-Soft") ?? enemyShader;

            // Exact GLB material index -> (name, textureIndex or -1, cutoff, baseColor, rimColor, chargeColor)
            var matSpecs = new (string name, int texIdx, float cutoff, Color col, Color rim, Color chg)[]
            {
                ("Knight_ArmsA",  0,  0.00f, Color.white, new Color(0.50f, 0.68f, 1.00f, 1f), new Color(0.58f, 0.24f, 0.98f, 1f)),
                ("Knight_BodyB",  1,  0.00f, Color.white, new Color(0.50f, 0.68f, 1.00f, 1f), new Color(0.58f, 0.24f, 0.98f, 1f)),
                ("Knight_BodyC",  2,  0.00f, Color.white, new Color(0.45f, 0.66f, 1.00f, 1f), new Color(0.58f, 0.24f, 0.98f, 1f)),
                ("Knight_BodyA",  3,  0.42f, Color.white, new Color(0.46f, 0.68f, 1.00f, 1f), new Color(0.58f, 0.24f, 0.98f, 1f)),
                ("Knight_LegsA",  4,  0.42f, Color.white, new Color(0.50f, 0.68f, 1.00f, 1f), new Color(0.58f, 0.24f, 0.98f, 1f)),
                ("Knight_Head",   6,  0.00f, Color.white, new Color(0.52f, 0.72f, 1.00f, 1f), new Color(0.62f, 0.26f, 1.00f, 1f)),
                ("Knight_HeadB",  6,  0.00f, Color.white, new Color(0.52f, 0.72f, 1.00f, 1f), new Color(0.62f, 0.26f, 1.00f, 1f)),
                ("Knight_HelmT", -1,  0.00f, new Color(0.32f, 0.42f, 0.41f, 1f), new Color(0.50f, 0.68f, 1.00f, 1f), new Color(0.58f, 0.24f, 0.98f, 1f)),
                ("Knight_LegsB",  7,  0.00f, Color.white, new Color(0.50f, 0.68f, 1.00f, 1f), new Color(0.58f, 0.24f, 0.98f, 1f)),
                ("Knight_Sword",  8,  0.00f, new Color(1.08f, 1.08f, 1.12f, 1f), new Color(0.72f, 0.82f, 1.00f, 1f), new Color(0.65f, 0.30f, 1.00f, 1f)),
                ("Wolf_Body",     9,  0.00f, new Color(0.94f, 0.92f, 0.89f, 1f), new Color(0.62f, 0.67f, 0.74f, 1f), new Color(0.88f, 0.34f, 0.18f, 1f)),
                ("Wolf_Fur",     10,  0.00f, new Color(0.86f, 0.84f, 0.81f, 1f), new Color(0.66f, 0.70f, 0.76f, 1f), new Color(0.88f, 0.34f, 0.18f, 1f)),
            };
            var hollowMats = new Material[matSpecs.Length];
            for (int i = 0; i < matSpecs.Length; i++)
            {
                var sp = matSpecs[i];
                bool isWolfFur = (i == 11 && wolfFurShader != enemyShader);
                hollowMats[i] = LoadOrCreateMat($"{MatDir}/Mat_{sp.name}.mat", isWolfFur ? wolfFurShader : enemyShader, m =>
                {
                    m.SetTexture("_MainTex", sp.texIdx >= 0 ? hollowTex[sp.texIdx] : Texture2D.whiteTexture);
                    m.SetColor("_BaseColor", sp.col);
                    m.SetColor("_RimColor", sp.rim);
                    m.SetColor("_ChargeColor", sp.chg);
                    m.SetColor("_StaggerColor", new Color(1f, 0.64f, 0.18f, 1f));
                    if (isWolfFur)
                    {
                        m.SetFloat("_AlphaMin", 0.34f);
                        m.SetFloat("_AlphaMax", 0.96f);
                        m.SetFloat("_FurOpacity", 0.44f);
                        m.SetFloat("_RimStrength", 0.36f);
                        m.SetFloat("_AmbientFloor", 0.26f);
                        m.SetFloat("_WindFlutter", 0.004f);
                    }
                    else
                    {
                        m.SetFloat("_Cutoff", sp.cutoff);
                        m.SetFloat("_RimStrength", i == 10 ? 0.28f : 0.88f);
                        m.SetFloat("_SpecStrength", i == 10 ? 0.03f : 0.26f);
                        m.SetFloat("_AmbientFloor", i == 10 ? 0.30f : 0.38f);
                    }
                });
            }

            var knightRig = LoadOrBuildTexturedSkinnedRig(
                ModelsHollow + "/knight_artorias_rig.bytes",
                ModelsHollow + "/Knight_Artorias_Rig.asset",
                "Knight_Artorias_Rig");
            var wolfRig = LoadOrBuildTexturedSkinnedRig(
                ModelsHollow + "/wolf_sif_rig.bytes",
                ModelsHollow + "/Wolf_Sif_Rig.asset",
                "Wolf_Sif_Rig");

            // 3) Import Zone 2 seamless tiles, hidden platform sprite, and Dark Orb sprite
            var mid = new Vector2(0.5f, 0.5f);
            Sprite sprTop = ImportSprite(ArtTiles + "/z2_tile_top.png", 1.0f, mid, true);
            Sprite sprFill = ImportSprite(ArtTiles + "/z2_tile_fill.png", 1.0f, mid, true);
            Sprite sprPlat = ImportSprite(ArtTiles + "/z2_tile_plat.png", 1.0f, mid, true);
            Sprite sprHidden = ImportSprite(ArtTiles + "/z2_hidden_platform.png", 0.68f, mid, false);
            Sprite sprDarkOrb = ImportSprite(ArtFX + "/fx_dark_orb.png", 0.92f, mid, false);

            Sprite sprSoftGlow = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFX + "/fx_soft_glow.png");
            Sprite sprSpark = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFX + "/fx_spark.png");
            Sprite sprSlash = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFX + "/fx_sword_slash.png");
            Sprite sprFreed = AssetDatabase.LoadAssetAtPath<Sprite>(ArtChars + "/freed_spirit.png");
            Sprite sprSky = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFX + "/sky_gradient.png");

            SaveTileAsset(TileAssetDir + "/Z2_Tile_Top.asset", sprTop);
            SaveTileAsset(TileAssetDir + "/Z2_Tile_Fill.asset", sprFill);
            SaveTileAsset(TileAssetDir + "/Z2_Tile_Plat.asset", sprPlat);

            // Load existing shared materials
            var worldRestoreMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_WorldColorRestore.mat");
            var unlitMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_UnlitEmissive.mat");
            var partGlowMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_ParticleGlow.mat");
            var partSparkMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_ParticleSpark.mat");
            var partShardMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_ParticleGlassShard.mat");

            // 4) Create Zone 2 ScriptableObjects (SRS 4.1, 4.3, 4.6)
            var knightCfg = LoadOrCreate<HollowEnemyConfig>(ConfigDir + "/HollowConfig_Knight.asset", x =>
            {
                x.kind = HollowEnemyKind.AbyssKnight;
                x.detectionRadius = 4.0f;
                x.verticalDetectTolerance = 2.8f;
                x.patrolSpeed = 1.9f;
                x.chargeSpeedMultiplier = 2.35f;
                x.chargeTelegraphDuration = 0.30f;
                x.chargeOvershoot = 1.25f;
                x.maxChargeDuration = 1.3f;
                x.chargeCooldown = 1.55f;
                x.canThrowDarkOrb = true;
                x.orbThrowRange = 10.8f;
                x.orbMinRange = 2.5f;
                x.orbChargeDuration = 0.62f;
                x.orbCooldown = 2.85f;
                x.orbSpeed = 8.4f;
                x.orbMaxRange = 13.5f;
                x.orbHitRadius = 0.34f;
                x.orbFlameDamage = 3;
                x.leaveOneFlameIfHealthy = true;
                x.backAwaySpeed = 3.1f;
                x.backAwayDuration = 3.0f;
                x.staggerDuration = 2.2f;
                x.hitsToDispel = 2;
                x.dispelDissolveDuration = 0.85f;
                x.contactFlameCost = 1;
                x.contactFreezeDuration = 0.4f;
                x.knockbackVelocity = new Vector2(7.0f, 5.2f);
                x.dispelFlameReward = 3;
            });

            var wolfCfg = LoadOrCreate<HollowEnemyConfig>(ConfigDir + "/HollowConfig_Wolf.asset", x =>
            {
                x.kind = HollowEnemyKind.GreyWolf;
                x.detectionRadius = 4.8f;
                x.verticalDetectTolerance = 2.6f;
                x.patrolSpeed = 2.55f;
                x.chargeSpeedMultiplier = 2.45f;
                x.chargeTelegraphDuration = 0.24f;
                x.chargeOvershoot = 1.45f;
                x.maxChargeDuration = 1.25f;
                x.chargeCooldown = 1.25f;
                x.canThrowDarkOrb = false;
                x.backAwaySpeed = 3.6f;
                x.backAwayDuration = 3.0f;
                x.staggerDuration = 2.2f;
                x.hitsToDispel = 2;
                x.dispelDissolveDuration = 0.75f;
                x.contactFlameCost = 1;
                x.contactFreezeDuration = 0.4f;
                x.knockbackVelocity = new Vector2(6.6f, 5.0f);
                x.dispelFlameReward = 3;
            });

            var z2Open = LoadOrCreate<StoryLine>(StoryDir + "/Zone2_Opening.asset", x =>
            {
                x.speaker = "Heart Tree";
                x.text = "\"They gave me their fire, one by one. I could not stop them.\"";
                x.voiceClip = LoadClip("voice_heart_tree_zone1_open");
                x.duration = 6.8f;
            });
            var z2Exit = LoadOrCreate<StoryLine>(StoryDir + "/Zone2_Exit.asset", x =>
            {
                x.speaker = "Heart Tree";
                x.text = "\"Up into the canopy, little spark. The broken bridges await.\"";
                x.voiceClip = LoadClip("voice_heart_tree_zone1_exit");
                x.duration = 6.0f;
            });
            var z2Mem1 = LoadOrCreate<StoryLine>(StoryDir + "/Zone2_Memory1.asset", x =>
            {
                x.speaker = "Awakened Spirit I";
                x.text = "\"I gave my flame. I would give it again.\"";
                x.voiceClip = LoadClip("voice_dead_spirit_1");
                x.duration = 5.2f;
            });
            var z2Mem2 = LoadOrCreate<StoryLine>(StoryDir + "/Zone2_Memory2.asset", x =>
            {
                x.speaker = "Awakened Spirit II";
                x.text = "\"The dark is quiet. Too quiet.\"";
                x.voiceClip = LoadClip("voice_dead_spirit_2");
                x.duration = 4.8f;
            });
            var z2Mem3 = LoadOrCreate<StoryLine>(StoryDir + "/Zone2_Memory3.asset", x =>
            {
                x.speaker = "Awakened Spirit III";
                x.text = "\"Some of us did not go out. We went hard and cold.\"";
                x.voiceClip = LoadClip("voice_dead_spirit_3");
                x.duration = 5.4f;
            });

            var z2Cfg = LoadOrCreate<ZoneConfig>(ConfigDir + "/Zone2_Hollow_Config.asset", x =>
            {
                x.zoneNumber = 2;
                x.zoneTitle = "Zone II: The Hollow";
                x.zoneSubtitle = "The Sunken Roots";
                x.sceneName = "Zone2_Hollow";
                x.nextSceneName = "Zone3_Bridges";
                x.isFinalZone = false;
                x.requiredDeadSpirits = 3;
                x.emberBudget = 6;
                x.activeWardenCount = 6; // 3 Abyss Knights + 3 Great Grey Wolves = 6 (SRS 4.1)
                x.requiredAbilitySpends = 2; // 2 Light Bursts for the 2 hidden bridge chasms -> 8 of 9 PASS!
                x.dashUnlockedAtStart = true;
                x.fireballUnlockedAtStart = true;
                x.lightBurstUnlockedAtStart = true; // Unlocked at Zone 2 entrance (SRS 4.3)!
                x.skyFogColor = new Color(0.032f, 0.028f, 0.052f, 1f);
                x.ambientLightColor = new Color(0.56f, 0.54f, 0.72f, 1f);
                x.ambientLightIntensity = 0.28f; // Moody Hollow darkness (SRS 4.3) while keeping Flame & rims bright!
                x.spiritRestoreRadius = 25f;
                x.musicCrossfadeSeconds = 2f;
                x.openingNarration = z2Open;
                x.exitNarration = z2Exit;
                x.deadSpiritMemories = new[] { z2Mem1, z2Mem2, z2Mem3 };
                x.randomizeEmberSpawns = false;
                x.randomizeWardenSpawns = false;
            });

            AssetDatabase.SaveAssets();

            // 5) Build Zone 2 Prefabs: DarkOrb, AbyssKnight (3D 17-bone), GreyWolf (3D 16-bone), Z2 HiddenPlatform
            var darkOrbPrefab = BuildDarkOrbPrefab(sprDarkOrb, sprSoftGlow, sprSpark, unlitMat, partGlowMat);
            var knightPrefab = BuildHollowKnightPrefab(knightRig, hollowMats, knightCfg, darkOrbPrefab.GetComponent<DarkOrb>(),
                sprDarkOrb, sprSlash, sprFreed, unlitMat, partShardMat, partGlowMat, partSparkMat);
            var wolfPrefab = BuildHollowWolfPrefab(wolfRig, hollowMats, wolfCfg,
                sprFreed, sprSoftGlow, unlitMat, partShardMat, partGlowMat, partSparkMat);
            var hiddenPlatPrefab = BuildZ2HiddenPlatformPrefab(sprHidden, unlitMat);
            var knightCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(EmberAnimatorBuilder.AnimRoot + "/Knight/AbyssKnight.controller");
            var wolfCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(EmberAnimatorBuilder.AnimRoot + "/Wolf/GreatGreyWolf.controller");
            if (knightCtrl != null && wolfCtrl != null)
            {
                EmberAnimatorBuilder.AttachControllersToExistingPrefabs(new EmberAnimatorBuilder.AnimatorBundle
                {
                    knight = knightCtrl,
                    wolf = wolfCtrl
                });
            }
            AssetDatabase.SaveAssets();

            // 6) Build Zone2_Hollow.unity scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Re-load tile assets AFTER NewScene so Unity never leaves null references in Tilemap!
            var tileTop = AssetDatabase.LoadAssetAtPath<Tile>(TileAssetDir + "/Z2_Tile_Top.asset");
            var tileFill = AssetDatabase.LoadAssetAtPath<Tile>(TileAssetDir + "/Z2_Tile_Fill.asset");
            var tilePlat = AssetDatabase.LoadAssetAtPath<Tile>(TileAssetDir + "/Z2_Tile_Plat.asset");
            if (tileTop == null || tileFill == null || tilePlat == null)
                throw new Exception("Failed to reload Zone 2 Tile assets after NewScene.");

            // ---- Tilemap & Guaranteed Merged Static BoxCollider2D Ground ----
            var gridGo = new GameObject("Grid");
            gridGo.AddComponent<Grid>();
            var tmGo = new GameObject("GroundTilemap");
            tmGo.transform.SetParent(gridGo.transform, false);
            tmGo.layer = EmberLayers.SafeLayer(EmberLayers.Ground);
            var tilemap = tmGo.AddComponent<Tilemap>();
            var tmRend = tmGo.AddComponent<TilemapRenderer>();
            tmRend.sortingLayerName = EmberLayers.SortGround;
            tmRend.sortingOrder = 0;
            if (worldRestoreMat != null) tmRend.sharedMaterial = worldRestoreMat;

            var colRoot = new GameObject("GroundColliders");
            colRoot.transform.SetParent(gridGo.transform, false);
            colRoot.layer = EmberLayers.SafeLayer(EmberLayers.Ground);
            int boxCount = 0;
            int paintedCount = 0;

            void PaintSolidGround(int xMin, int xMaxInclusive, int topSurfaceY)
            {
                // Solid tiles from y = -4 up to y = topSurfaceY - 1 (surface top sits at exact integer topSurfaceY!)
                for (int x = xMin; x <= xMaxInclusive; x++)
                {
                    tilemap.SetTile(new Vector3Int(x, topSurfaceY - 1, 0), tileTop);
                    paintedCount++;
                    for (int y = topSurfaceY - 2; y >= -4; y--)
                    {
                        tilemap.SetTile(new Vector3Int(x, y, 0), tileFill);
                        paintedCount++;
                    }
                }
                int width = xMaxInclusive - xMin + 1;
                float height = topSurfaceY + 4f;
                var box = colRoot.AddComponent<BoxCollider2D>();
                box.size = new Vector2(width, height);
                box.offset = new Vector2(xMin + width * 0.5f, -4f + height * 0.5f);
                boxCount++;
            }

            void PaintPlatform(int xMin, int xMaxInclusive, int topSurfaceY)
            {
                for (int x = xMin; x <= xMaxInclusive; x++)
                {
                    tilemap.SetTile(new Vector3Int(x, topSurfaceY - 1, 0), tilePlat);
                    paintedCount++;
                }
                int width = xMaxInclusive - xMin + 1;
                var box = colRoot.AddComponent<BoxCollider2D>();
                box.size = new Vector2(width, 0.65f);
                box.offset = new Vector2(xMin + width * 0.5f, topSurfaceY - 0.325f);
                boxCount++;
            }

            // World boundaries (invisible solid walls at x=0 and x=147)
            void AddWall(float xCenter)
            {
                var wb = colRoot.AddComponent<BoxCollider2D>();
                wb.size = new Vector2(1f, 24f);
                wb.offset = new Vector2(xCenter, 10f);
                boxCount++;
            }
            AddWall(-0.5f);
            AddWall(148.5f);

            // Solid ground spans (148 u long with two 5 u Light-Burst hidden-bridge chasms at x=17..21 and x=86..90!)
            PaintSolidGround(0, 16, 3);     // Entrance clearing (player spawns at x=4.5, y=3.58)
            PaintSolidGround(22, 49, 3);    // Arena 1: Knight #1 + Wolf #1 -> Dead Spirit #1 (@44.5)
            PaintSolidGround(50, 56, 4);    // Stepped root corridor (+1 u)
            PaintSolidGround(57, 85, 3);    // Arena 2: Knight #2 + Wolf #2 -> Dead Spirit #2 (@82.0)
            PaintSolidGround(91, 134, 3);   // Island + Arena 3: Elite Knight #3 + Wolf #3 -> Dead Spirit #3 (@127.0)
            PaintSolidGround(135, 147, 4);  // Exit sanctuary grove (+1 u, Exit Portal @141.5)

            // Elevated dodge & Ember platforms (all strictly +2.0 u above ground — easily reachable with 2.5 u jump!)
            PaintPlatform(29, 33, 5);   // Arena 1 dodge ledge (Ember #2)
            PaintPlatform(52, 56, 6);   // Corridor high ledge (+2 u above y=4, Ember #3)
            PaintPlatform(64, 68, 5);   // Arena 2 west dodge ledge (Ember #4)
            PaintPlatform(74, 77, 5);   // Arena 2 east dodge ledge
            PaintPlatform(104, 108, 5); // Arena 3 dodge ledge (Ember #6)
            PaintPlatform(115, 118, 5); // Arena 3 east dodge ledge

            tilemap.RefreshAllTiles();
            tilemap.CompressBounds();
            EditorUtility.SetDirty(tilemap);

            // ---- Managers ----
            var mgrRoot = new GameObject("Zone Managers");
            var zoneMgr = mgrRoot.AddComponent<ZoneManager>();
            var respawnMgr = mgrRoot.AddComponent<RespawnManager>();
            mgrRoot.AddComponent<ColorRestore>();

            var fallbackAudio = new GameObject("AudioManager (Zone Fallback)").AddComponent<AudioManager>();
            WireZone1Audio(fallbackAudio);

            zoneMgr.config = z2Cfg;
            zoneMgr.groundTilemap = tilemap;
            zoneMgr.emberPrefab = emberPrefab;
            zoneMgr.playIntroDrop = true;
            zoneMgr.introDropHeight = 5.5f;
            zoneMgr.introDropDuration = 1.1f;

            // ---- Player (Flame Princess 11-bone 3D skinned rig!) ----
            Vector3 playerStart = new Vector3(4.5f, 3.58f, 0f);
            var playerGo = (GameObject)PrefabUtility.InstantiatePrefab(spiritPrefab);
            playerGo.name = "Spirit (Player)";
            playerGo.transform.position = playerStart;
            var pc = playerGo.GetComponent<PlayerController2D>();
            pc.killY = -2.5f;
            respawnMgr.playerController = pc;
            respawnMgr.playerFlame = playerGo.GetComponent<Flame>();
            respawnMgr.playerVisuals = playerGo.GetComponent<FlameVisuals>();

            // ---- Camera & Global Lighting ----
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5.8f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 160f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = z2Cfg.skyFogColor;
            camGo.AddComponent<UniversalAdditionalCameraData>();
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(playerStart.x + 5.5f, 6.4f, CameraZ);

            var follow = camGo.AddComponent<CameraFollow2D>();
            follow.target = playerGo.transform;
            follow.cameraZ = CameraZ;
            follow.offset = new Vector2(0f, 2.4f);
            follow.bounds = new Rect(0f, 0.8f, 148f, 18.5f);

            var globalLight = new GameObject("Global Light 2D").AddComponent<Light2D>();
            globalLight.lightType = Light2D.LightType.Global;
            globalLight.color = z2Cfg.ambientLightColor;
            globalLight.intensity = z2Cfg.ambientLightIntensity;
            ConfigureLightSortingLayers(globalLight);
            zoneMgr.globalLight = globalLight;

            // ---- Entities ----
            var entities = new GameObject("Zone Entities").transform;

            // 6 Embers (exact SRS 4.1 Zone 2 budget: 3 start + 6 Embers = 9 vs 8 required -> PASS!)
            Vector2[] emberCoords =
            {
                new Vector2(11.5f, 3.65f),
                new Vector2(31.5f, 5.65f),
                new Vector2(54.5f, 6.65f),
                new Vector2(66.5f, 5.65f),
                new Vector2(93.5f, 3.65f),
                new Vector2(106.5f, 5.65f),
            };
            for (int i = 0; i < emberCoords.Length; i++)
            {
                var eg = (GameObject)PrefabUtility.InstantiatePrefab(emberPrefab, entities);
                eg.name = $"Ember_{i + 1}";
                eg.transform.position = new Vector3(emberCoords[i].x, emberCoords[i].y, -0.15f);
            }

            // 3 Dead Spirits (exact SRS 4.1/4.6 memories!)
            var spiritDefs = new (float x, float y, StoryLine mem)[]
            {
                (44.5f, 3f, z2Mem1),
                (82.0f, 3f, z2Mem2),
                (127.0f, 3f, z2Mem3),
            };
            for (int i = 0; i < spiritDefs.Length; i++)
            {
                var sd = spiritDefs[i];
                var sg = (GameObject)PrefabUtility.InstantiatePrefab(deadSpiritPrefab, entities);
                sg.name = $"DeadSpirit_{i + 1}";
                sg.transform.position = new Vector3(sd.x, sd.y, 0f);
                var ds = sg.GetComponent<DeadSpirit>();
                ds.memoryLine = sd.mem;
                ds.unlocksFireball = false;
            }

            // 2 Light-Burst Hidden Rune Bridges spanning the two 5 u chasms (both within 3.2 u of edge!)
            Vector2[] hiddenCoords =
            {
                new Vector2(19.5f, 2.76f), // Chasm 1 (x=17..21)
                new Vector2(88.5f, 2.76f), // Chasm 2 (x=86..90)
            };
            for (int i = 0; i < hiddenCoords.Length; i++)
            {
                var hg = (GameObject)PrefabUtility.InstantiatePrefab(hiddenPlatPrefab, entities);
                hg.name = $"HiddenBridge_{i + 1}";
                hg.transform.position = new Vector3(hiddenCoords[i].x, hiddenCoords[i].y, -0.05f);
            }

            // 9 Abandoned Ember Lanterns (SRS 4.3: shoot with Fireball for permanent 3 u warm light!)
            Vector2[] lanternCoords =
            {
                new Vector2(8.5f, 3f),
                new Vector2(15.5f, 3f),
                new Vector2(24.5f, 3f),
                new Vector2(51.5f, 4f),
                new Vector2(59.5f, 3f),
                new Vector2(71.5f, 3f),
                new Vector2(92.0f, 3f),
                new Vector2(98.5f, 3f),
                new Vector2(113.0f, 3f),
                new Vector2(136.5f, 4f),
            };
            for (int i = 0; i < lanternCoords.Length; i++)
            {
                var lg = (GameObject)PrefabUtility.InstantiatePrefab(lanternPrefab, entities);
                lg.name = $"EmberLantern_{i + 1}";
                lg.transform.position = new Vector3(lanternCoords[i].x, lanternCoords[i].y, 0.05f);
            }

            // 3 Paired Encounters = 3 Abyss Knights (Artorias) + 3 Great Grey Wolves (Sif) = 6 Enemies!
            var pairs = new (float kx, float kMin, float kMax, bool elite, float wx, float wMin, float wMax)[]
            {
                (38.5f, 33.5f, 41.8f, false, 32.0f, 27.0f, 36.2f),
                (75.5f, 69.5f, 79.0f, false, 65.5f, 60.5f, 71.0f),
                (118.5f, 111.0f, 122.5f, true, 107.0f, 101.0f, 113.5f),
            };
            for (int i = 0; i < pairs.Length; i++)
            {
                var pr = pairs[i];
                var kGo = (GameObject)PrefabUtility.InstantiatePrefab(knightPrefab, entities);
                kGo.name = pr.elite ? $"AbyssKnight_{i + 1}_Elite" : $"AbyssKnight_{i + 1}";
                kGo.transform.position = new Vector3(pr.kx, 3f, -0.35f);
                var kAi = kGo.GetComponent<HollowEnemyAI>();
                kAi.minX = pr.kMin;
                kAi.maxX = pr.kMax;
                kAi.isEliteGuardian = pr.elite;
                if (pr.elite)
                    kGo.transform.localScale = Vector3.one * 1.12f;

                var wGo = (GameObject)PrefabUtility.InstantiatePrefab(wolfPrefab, entities);
                wGo.name = $"GreatGreyWolf_{i + 1}";
                wGo.transform.position = new Vector3(pr.wx, 3f, -0.15f);
                var wAi = wGo.GetComponent<HollowEnemyAI>();
                wAi.minX = pr.wMin;
                wAi.maxX = pr.wMax;
                wAi.pairedLeader = kAi;
            }

            // Exit Portal at x = 141.5, y = 4.0
            var exitGo = (GameObject)PrefabUtility.InstantiatePrefab(portalPrefab, entities);
            exitGo.name = "ExitPortal_Zone2";
            exitGo.transform.position = new Vector3(141.5f, 4f, 0.05f);
            zoneMgr.exitPortal = exitGo.GetComponent<ExitPortal>();

            // ---- Zone 2 Guidance Hints ----
            var hints = new (float x, string text)[]
            {
                (6.5f,  "Zone II: The Hollow  ·  Light Burst [Q] unlocked (-1 Flame). Pulse [Q] near dark gaps to reveal hidden bridges!"),
                (15.2f, "Press [Q] (Light Burst) at the edge to reveal the invisible rune bridge for 3 seconds."),
                (25.0f, "Abyss Knights hurl Black Balls that drain heavy Flame! Jump, Dash [Shift], or shatter them with Light Burst [Q]."),
                (52.0f, "Shoot abandoned lanterns with [F] Fireball to leave permanent warm pools of light."),
                (84.2f, "Another hidden chasm ahead — pulse Light Burst [Q] to materialize the bridge."),
                (100.0f,"The final Elite Knight and Great Grey Wolf guard the last Spirit. Slay them to gain Flame health!"),
            };
            var hintsRoot = new GameObject("Zone2 Hints").transform;
            foreach (var h in hints)
            {
                var hgo = new GameObject($"Hint_@{h.x:0}");
                hgo.transform.SetParent(hintsRoot, false);
                hgo.transform.position = new Vector3(h.x, 8f, 0f);
                hgo.layer = EmberLayers.SafeLayer(EmberLayers.Interactable);
                var col = hgo.AddComponent<BoxCollider2D>();
                col.isTrigger = true;
                col.size = new Vector2(1.8f, 18f);
                var st = hgo.AddComponent<StoryTrigger>();
                st.fallbackHintText = h.text;
                st.fallbackDuration = 6.8f;
            }

            // ---- 3D forest_lighting_wip.glb World Backdrop ----
            BuildZone2ForestWorld(z2ForestMesh, matForestBase, matForestVfx, sprSky, unlitMat, camGo.transform);

            // Subtle warm ember/ash dust motes floating through The Hollow
            var dustGo = new GameObject("HollowEmberMotes");
            dustGo.transform.SetParent(camGo.transform, false);
            dustGo.transform.localPosition = new Vector3(0f, 0f, 21f);
            var dust = AddSimpleParticles(dustGo, "Motes", partGlowMat, new Color(1.0f, 0.68f, 0.34f, 0.42f),
                18f, 3.8f, 7.5f, 0.04f, 0.13f, 0.08f, 0.38f, EmberLayers.SortFX, 2, worldSpace: true, grav: -0.04f);
            var dsh = dust.shape;
            dsh.shapeType = ParticleSystemShapeType.Box;
            dsh.scale = new Vector3(28f, 14f, 1f);

            EditorSceneManager.SaveScene(scene, Zone2ScenePath);
            Debug.Log($"[Ember] Built Zone2_Hollow.unity: tiles={paintedCount}, groundBoxes={boxCount}, Knights=3, Wolves=3, Embers=6, Spirits=3.");

            string report = ValidateZone2();
            if (!openWhenDone && File.Exists(Zone1ScenePath))
                EditorSceneManager.OpenScene(Zone1ScenePath, OpenSceneMode.Single);
            return report;
        }

        static void BuildZone2ForestWorld(
            Mesh forestMesh, Material matBase, Material matVfx,
            Sprite skySpr, Material unlitMat, Transform camTransform)
        {
            var worldRoot = new GameObject("ForestWorld_Zone2_3D (forest_lighting_wip.glb)").transform;

            if (skySpr != null && unlitMat != null)
            {
                MakeProp(camTransform, "HollowSkyGradient", skySpr, unlitMat,
                    new Vector3(0f, 0f, 108f), EmberLayers.SortBgFar, -100,
                    new Color(0.28f, 0.22f, 0.38f, 1f), new Vector3(20f, 1.15f, 1f));
            }

            Material[] sharedMats = { matBase, matVfx };

            // Raw forest_lighting_wip.glb bbox is ~26.1 u wide x 14.08 u tall x 26.26 u deep.
            // Scaled (1.68, 1.18, 1.25) -> ~43.8 u wide x 16.6 u tall x 32.8 u deep (half-Z <= 16.4 u).
            // Placed at Z = 26.5 -> closest geometry is Z >= +10.1, completely behind player (Z=-1) & enemies!
            float[] centersX = { 12f, 52f, 94f, 134f };
            float[] yaws = { 90f, 270f, 0f, 180f }; // 90 & 270 showcase the glowing lantern-lit campfire clearing!
            for (int i = 0; i < centersX.Length; i++)
            {
                var go = new GameObject($"HollowForestChunk_{i}");
                go.transform.SetParent(worldRoot, false);
                go.transform.position = new Vector3(centersX[i], 1.55f, 26.5f);
                go.transform.rotation = Quaternion.Euler(0f, yaws[i], 0f);
                go.transform.localScale = new Vector3(1.68f, 1.18f, 1.25f);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = forestMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = sharedMats;
                mr.sortingLayerName = EmberLayers.SortBgMid;
                mr.sortingOrder = -20;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            // Secondary deeper backdrop ridge for rich parallax canopy silhouette
            for (int i = 0; i < 3; i++)
            {
                var far = new GameObject($"HollowForestFar_{i}");
                far.transform.SetParent(worldRoot, false);
                far.transform.position = new Vector3(26f + i * 50f, 2.2f, 44f);
                far.transform.rotation = Quaternion.Euler(0f, 45f + i * 90f, 0f);
                far.transform.localScale = new Vector3(2.2f, 1.48f, 1.4f);
                far.AddComponent<MeshFilter>().sharedMesh = forestMesh;
                var mr = far.AddComponent<MeshRenderer>();
                mr.sharedMaterials = sharedMats;
                mr.sortingLayerName = EmberLayers.SortBgFar;
                mr.sortingOrder = -40;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }

        // ---------------- Zone 2 Prefab Builders ----------------

        static GameObject BuildDarkOrbPrefab(
            Sprite orbSprite, Sprite softGlow, Sprite sparkSprite,
            Material unlitMat, Material partGlowMat)
        {
            var go = new GameObject("DarkOrb");
            go.layer = EmberLayers.SafeLayer(EmberLayers.Hazard);

            // Outer eerie dark-violet pulsing halo
            var auraGo = new GameObject("OuterAura");
            auraGo.transform.SetParent(go.transform, false);
            auraGo.transform.localScale = Vector3.one * 1.18f;
            var auraSr = auraGo.AddComponent<SpriteRenderer>();
            auraSr.sprite = softGlow != null ? softGlow : orbSprite;
            if (unlitMat != null) auraSr.sharedMaterial = unlitMat;
            auraSr.color = new Color(0.28f, 0.14f, 0.52f, 0.58f);
            auraSr.sortingLayerName = EmberLayers.SortFX;
            auraSr.sortingOrder = 16;

            // Core pitch-black swirling abyss sphere
            var coreGo = new GameObject("BlackCore");
            coreGo.transform.SetParent(go.transform, false);
            var coreSr = coreGo.AddComponent<SpriteRenderer>();
            coreSr.sprite = orbSprite;
            if (unlitMat != null) coreSr.sharedMaterial = unlitMat;
            coreSr.color = Color.white;
            coreSr.sortingLayerName = EmberLayers.SortFX;
            coreSr.sortingOrder = 18;

            var l2d = go.AddComponent<Light2D>();
            l2d.lightType = Light2D.LightType.Point;
            l2d.color = new Color(0.42f, 0.24f, 0.78f, 1f);
            l2d.intensity = 1.15f;
            l2d.pointLightInnerRadius = 0.25f;
            l2d.pointLightOuterRadius = 2.0f;
            ConfigureLightSortingLayers(l2d);

            var trail = AddSimpleParticles(go, "AbyssTrail", partGlowMat, new Color(0.10f, 0.05f, 0.18f, 0.90f),
                32f, 0.22f, 0.48f, 0.14f, 0.34f, 0.2f, 0.9f, EmberLayers.SortFX, 15, worldSpace: true, grav: -0.05f);

            var orb = go.AddComponent<DarkOrb>();
            orb.orbRenderer = coreSr;
            orb.outerAuraRenderer = auraSr;
            orb.darkLight = l2d;
            orb.trailParticles = trail;
            orb.sparkSprite = sparkSprite;
            orb.hitRadius = 0.34f;

            return SavePrefab(go, "DarkOrb");
        }

        static GameObject BuildHollowKnightPrefab(
            TexturedRigData rig, Material[] allMats, HollowEnemyConfig cfg, DarkOrb orbPrefab,
            Sprite orbSprite, Sprite slashSprite, Sprite freedSprite,
            Material unlitMat, Material shardMat, Material glowMat, Material sparkMat)
        {
            var go = new GameObject("AbyssKnight");
            go.layer = EmberLayers.SafeLayer(EmberLayers.Enemy);

            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(1.05f, 2.55f);
            col.offset = new Vector2(0f, 1.28f);

            var yaw = new GameObject("YawRoot");
            yaw.transform.SetParent(go.transform, false);
            yaw.transform.localScale = Vector3.one * 2.95f; // Towering imposing Abyss Knight vs Flame Princess (~2.42f)!

            var bones = InstantiateRigHierarchy(yaw.transform, rig, allMats, out var smr, sortingOrder: 9);

            var ai = go.AddComponent<HollowEnemyAI>();
            ai.config = cfg;
            ai.yawRoot = yaw.transform;
            ai.skinnedMesh = smr;
            ai.facingRightYaw = -64f;
            ai.facingLeftYaw = 64f;
            ai.turnSpeed = 10f;
            ai.darkOrbPrefab = orbPrefab;

            // Bind exact 17 Artorias hero bones
            ai.pelvis     = bones[0];
            ai.spine      = bones[1];
            ai.chest      = bones[2];
            ai.neck       = bones[3];
            ai.head       = bones[4];
            ai.plume      = bones[5];
            ai.cloak      = bones[6];
            ai.armLUpper  = bones[7];
            ai.armLFore   = bones[8];
            ai.armRUpper  = bones[9];
            ai.armRFore   = bones[10];
            ai.sword      = bones[11];
            ai.legLUpper  = bones[12];
            ai.legLLower  = bones[13];
            ai.legRUpper  = bones[14];
            ai.legRLower  = bones[15];
            ai.tasset     = bones[16];

            // Visible growing Black Ball charge flare attached directly to Artorias's left throwing hand!
            var handOrbGo = new GameObject("HandDarkOrbCharge");
            handOrbGo.transform.SetParent(ai.armLFore, false);
            handOrbGo.transform.localPosition = new Vector3(0.18f, 0.0f, -0.04f);
            var hSr = handOrbGo.AddComponent<SpriteRenderer>();
            hSr.sprite = orbSprite;
            if (unlitMat != null) hSr.sharedMaterial = unlitMat;
            hSr.sortingLayerName = EmberLayers.SortFX;
            hSr.sortingOrder = 19;
            hSr.enabled = false;
            ai.orbSpawnPoint = handOrbGo.transform;
            ai.handOrbChargeRenderer = hSr;

            var hLight = handOrbGo.AddComponent<Light2D>();
            hLight.lightType = Light2D.LightType.Point;
            hLight.color = new Color(0.46f, 0.22f, 0.88f, 1f);
            hLight.intensity = 0f;
            hLight.pointLightOuterRadius = 1.8f;
            hLight.enabled = false;
            ConfigureLightSortingLayers(hLight);
            ai.handOrbLight = hLight;

            // Abyssal sword cleave slash arc
            if (slashSprite != null)
            {
                var slGo = new GameObject("SlashArc");
                slGo.transform.SetParent(go.transform, false);
                slGo.transform.localPosition = new Vector3(0f, 1.35f, -0.45f);
                var slSr = slGo.AddComponent<SpriteRenderer>();
                slSr.sprite = slashSprite;
                if (unlitMat != null) slSr.sharedMaterial = unlitMat;
                slSr.color = new Color(0.55f, 0.36f, 0.98f, 0f);
                slSr.sortingLayerName = EmberLayers.SortFX;
                slSr.sortingOrder = 16;
                ai.slashArcRenderer = slSr;
            }

            AttachCommonEnemyFX(go, ai, freedSprite, unlitMat, shardMat, glowMat, sparkMat, new Color(0.46f, 0.24f, 0.88f, 0.95f));
            return SavePrefab(go, "AbyssKnight");
        }

        static GameObject BuildHollowWolfPrefab(
            TexturedRigData rig, Material[] allMats, HollowEnemyConfig cfg,
            Sprite freedSprite, Sprite softGlow, Material unlitMat, Material shardMat, Material glowMat, Material sparkMat)
        {
            var go = new GameObject("GreatGreyWolf");
            go.layer = EmberLayers.SafeLayer(EmberLayers.Enemy);

            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(1.32f, 0.92f);
            col.offset = new Vector2(0f, 0.46f);

            var yaw = new GameObject("YawRoot");
            yaw.transform.SetParent(go.transform, false);
            yaw.transform.localScale = Vector3.one * 1.24f; // Realistic sleek timber-wolf scale beside the Knight & Flame Princess!

            var bones = InstantiateRigHierarchy(yaw.transform, rig, allMats, out var smr, sortingOrder: 8);

            // Soft grounded ambient-occlusion shadow directly beneath the wolf's paws
            if (softGlow != null)
            {
                var shGo = new GameObject("ContactShadow");
                shGo.transform.SetParent(go.transform, false);
                shGo.transform.localPosition = new Vector3(0f, 0.03f, 0.05f);
                shGo.transform.localScale = new Vector3(1.55f, 0.26f, 1f);
                var shSr = shGo.AddComponent<SpriteRenderer>();
                shSr.sprite = softGlow;
                if (unlitMat != null) shSr.sharedMaterial = unlitMat;
                shSr.color = new Color(0.02f, 0.02f, 0.04f, 0.56f);
                shSr.sortingLayerName = EmberLayers.SortGround;
                shSr.sortingOrder = 4;
            }

            var ai = go.AddComponent<HollowEnemyAI>();
            ai.config = cfg;
            ai.yawRoot = yaw.transform;
            ai.skinnedMesh = smr;
            ai.facingRightYaw = -76f;
            ai.facingLeftYaw = 76f;
            ai.turnSpeed = 12f;

            // Bind exact 16 Sif hero bones
            ai.pelvis       = bones[0];
            ai.spine        = bones[1];
            ai.chest        = bones[2];
            ai.neck         = bones[3];
            ai.head         = bones[4];
            ai.jaw          = bones[5];
            ai.tailBase     = bones[6];
            ai.tailTip      = bones[7];
            ai.frontLUpper  = bones[8];
            ai.frontLLower  = bones[9];
            ai.frontRUpper  = bones[10];
            ai.frontRLower  = bones[11];
            ai.backLUpper   = bones[12];
            ai.backLLower   = bones[13];
            ai.backRUpper   = bones[14];
            ai.backRLower   = bones[15];

            AttachCommonEnemyFX(go, ai, freedSprite, unlitMat, shardMat, glowMat, sparkMat, new Color(0.75f, 0.85f, 1f, 0.9f));
            if (ai.shatterParticles != null) ai.shatterParticles.transform.localPosition = new Vector3(0f, 0.65f, -0.2f);
            if (ai.abyssSparks != null) ai.abyssSparks.transform.localPosition = new Vector3(0f, 0.65f, -0.25f);
            return SavePrefab(go, "GreatGreyWolf");
        }

        static void AttachCommonEnemyFX(
            GameObject go, HollowEnemyAI ai, Sprite freedSprite,
            Material unlitMat, Material shardMat, Material glowMat, Material sparkMat, Color sparkTint)
        {
            if (freedSprite != null)
            {
                var fsGo = new GameObject("FreedSpiritWisp");
                fsGo.transform.SetParent(go.transform, false);
                fsGo.transform.localPosition = new Vector3(0f, 1.25f, -0.35f);
                var fsSr = fsGo.AddComponent<SpriteRenderer>();
                fsSr.sprite = freedSprite;
                if (unlitMat != null) fsSr.sharedMaterial = unlitMat;
                fsSr.sortingLayerName = EmberLayers.SortFX;
                fsSr.sortingOrder = 18;
                fsGo.SetActive(false);
                ai.freedSpiritRenderer = fsSr;
            }

            var shatter = AddSimpleParticles(go, "ShatterShards", shardMat, new Color(0.55f, 0.65f, 0.85f, 0.95f),
                0f, 0.45f, 0.95f, 0.08f, 0.22f, 2.2f, 5.8f, EmberLayers.SortFX, 14, worldSpace: true, grav: 0.75f);
            shatter.transform.localPosition = new Vector3(0f, 1.2f, -0.2f);
            ai.shatterParticles = shatter;

            var dust = AddSimpleParticles(go, "FootstepDust", glowMat, new Color(0.45f, 0.36f, 0.34f, 0.55f),
                0f, 0.25f, 0.52f, 0.14f, 0.32f, 0.4f, 1.5f, EmberLayers.SortFX, 5, worldSpace: true, grav: -0.05f);
            dust.transform.localPosition = new Vector3(0f, 0.08f, -0.1f);
            ai.dustParticles = dust;

            var sparks = AddSimpleParticles(go, "AbyssSparks", sparkMat, sparkTint,
                0f, 0.22f, 0.52f, 0.06f, 0.16f, 1.5f, 4.6f, EmberLayers.SortFX, 17, worldSpace: true, grav: 0.1f);
            sparks.transform.localPosition = new Vector3(0f, 1.25f, -0.3f);
            ai.abyssSparks = sparks;

            var hum = go.AddComponent<AudioSource>();
            hum.playOnAwake = false;
            hum.loop = true;
            hum.spatialBlend = 1f;
            hum.minDistance = 2.5f;
            hum.maxDistance = 12f;
            hum.rolloffMode = AudioRolloffMode.Linear;
            ai.humSource = hum;
        }

        static Transform[] InstantiateRigHierarchy(
            Transform parent, TexturedRigData rig, Material[] allMats,
            out SkinnedMeshRenderer smr, int sortingOrder)
        {
            int bCount = rig.boneNames.Length;
            var boneTfs = new Transform[bCount];
            for (int i = 0; i < bCount; i++)
            {
                var bGo = new GameObject("Bone_" + rig.boneNames[i]);
                int p = rig.boneParents[i];
                if (p < 0)
                {
                    bGo.transform.SetParent(parent, false);
                    bGo.transform.localPosition = rig.boneRestPos[i];
                }
                else
                {
                    bGo.transform.SetParent(boneTfs[p], false);
                    bGo.transform.localPosition = rig.boneRestPos[i] - rig.boneRestPos[p];
                }
                bGo.transform.localRotation = Quaternion.identity;
                bGo.transform.localScale = Vector3.one;
                boneTfs[i] = bGo.transform;
            }

            var meshGo = new GameObject("SkinnedMesh");
            meshGo.transform.SetParent(parent, false);
            smr = meshGo.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = rig.mesh;
            smr.bones = boneTfs;
            smr.rootBone = boneTfs[0];

            var matList = new Material[rig.submeshMatIds.Length];
            for (int s = 0; s < rig.submeshMatIds.Length; s++)
            {
                int mid = rig.submeshMatIds[s];
                matList[s] = (mid >= 0 && mid < allMats.Length) ? allMats[mid] : allMats[0];
            }
            smr.sharedMaterials = matList;
            smr.localBounds = new Bounds(new Vector3(0f, 0.55f, 0f), new Vector3(2.2f, 1.6f, 2.4f));
            smr.updateWhenOffscreen = true;
            smr.sortingLayerName = EmberLayers.SortCharacters;
            smr.sortingOrder = sortingOrder;
            smr.shadowCastingMode = ShadowCastingMode.Off;
            smr.receiveShadows = false;
            return boneTfs;
        }

        static GameObject BuildZ2HiddenPlatformPrefab(Sprite spr, Material unlitMat)
        {
            var go = new GameObject("HiddenPlatform_Z2");
            go.layer = EmberLayers.SafeLayer(EmberLayers.Ground);
            var col = go.AddComponent<BoxCollider2D>();
            col.size = new Vector2(3.35f, 0.52f);

            var vis = new GameObject("Visual");
            vis.transform.SetParent(go.transform, false);
            vis.transform.localScale = new Vector3(1.24f, 0.85f, 1f);
            var sr = vis.AddComponent<SpriteRenderer>();
            sr.sprite = spr;
            if (unlitMat != null) sr.sharedMaterial = unlitMat;
            sr.color = new Color(0.55f, 0.98f, 0.92f, 1f);
            sr.sortingLayerName = EmberLayers.SortGround;
            sr.sortingOrder = 2;

            var hp = go.AddComponent<HiddenPlatform>();
            hp.spriteRenderer = sr;
            hp.hintAlphaWhenHidden = 0.14f; // Faint ghostly rune shimmer so players know where to press [Q]!
            return SavePrefab(go, "HiddenPlatform_Z2");
        }

        // ---------------- Binary Mesh Loaders (EMBE & EMBR) ----------------

        static Mesh LoadOrBuildForestZone2Mesh()
        {
            string binPath = ModelsForestZ2 + "/forest_zone2.bytes";
            string meshPath = ModelsForestZ2 + "/ForestZone2_Mesh.asset";
            if (!File.Exists(binPath))
                throw new FileNotFoundException("Missing Zone 2 forest binary: " + binPath);

            Vector3[] verts, norms;
            Vector2[] uv0, uv1;
            int[][] subTris;

            using (var fs = File.OpenRead(binPath))
            using (var br = new BinaryReader(fs))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length < 4 || magic[0] != 'E' || magic[1] != 'M' || magic[2] != 'B' || magic[3] != 'E')
                    throw new Exception("Invalid EMBE magic header in " + binPath);

                int vCount = (int)br.ReadUInt32();
                int subCount = (int)br.ReadUInt32();
                int[] iCounts = new int[subCount];
                for (int s = 0; s < subCount; s++) iCounts[s] = (int)br.ReadUInt32();

                verts = new Vector3[vCount];
                norms = new Vector3[vCount];
                uv0 = new Vector2[vCount];
                uv1 = new Vector2[vCount];
                for (int i = 0; i < vCount; i++) verts[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < vCount; i++) norms[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < vCount; i++) uv0[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < vCount; i++) uv1[i] = new Vector2(br.ReadSingle(), br.ReadSingle());

                subTris = new int[subCount][];
                for (int s = 0; s < subCount; s++)
                {
                    subTris[s] = new int[iCounts[s]];
                    for (int k = 0; k < iCounts[s]; k++)
                        subTris[s][k] = (int)br.ReadUInt32();
                }
            }

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
            {
                mesh = new Mesh { name = "ForestZone2_Mesh" };
                AssetDatabase.CreateAsset(mesh, meshPath);
            }
            else
            {
                mesh.Clear();
            }

            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.subMeshCount = subTris.Length;
            for (int s = 0; s < subTris.Length; s++)
                mesh.SetTriangles(subTris[s], s);
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Ember] Built dual-UV ForestZone2 mesh: {verts.Length} verts, {subTris.Length} submeshes.");
            return AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        }

        static TexturedRigData LoadOrBuildTexturedSkinnedRig(string binPath, string meshPath, string assetName)
        {
            if (!File.Exists(binPath))
                throw new FileNotFoundException("Missing skinned EMBR rig: " + binPath);

            var data = new TexturedRigData();
            Vector3[] verts, norms;
            Vector2[] uvs;
            BoneWeight[] weights;
            Matrix4x4[] bindposes;
            int[][] subTris;

            using (var fs = File.OpenRead(binPath))
            using (var br = new BinaryReader(fs))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length < 4 || magic[0] != 'E' || magic[1] != 'M' || magic[2] != 'B' || magic[3] != 'R')
                    throw new Exception("Invalid EMBR magic header in " + binPath);

                int vCount = (int)br.ReadUInt32();
                int bCount = (int)br.ReadUInt32();
                int subCount = (int)br.ReadUInt32();

                data.submeshMatIds = new int[subCount];
                int[] iCounts = new int[subCount];
                for (int s = 0; s < subCount; s++)
                {
                    data.submeshMatIds[s] = (int)br.ReadUInt32();
                    iCounts[s] = (int)br.ReadUInt32();
                }

                data.boneNames = new string[bCount];
                data.boneParents = new int[bCount];
                data.boneRestPos = new Vector3[bCount];
                bindposes = new Matrix4x4[bCount];
                for (int b = 0; b < bCount; b++)
                {
                    int nLen = br.ReadByte();
                    data.boneNames[b] = Encoding.UTF8.GetString(br.ReadBytes(nLen));
                    data.boneParents[b] = br.ReadInt32();
                    var rp = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    data.boneRestPos[b] = rp;
                    bindposes[b] = Matrix4x4.Translate(-rp);
                }

                verts = new Vector3[vCount];
                norms = new Vector3[vCount];
                uvs = new Vector2[vCount];
                weights = new BoneWeight[vCount];
                for (int i = 0; i < vCount; i++) verts[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < vCount; i++) norms[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < vCount; i++) uvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());

                byte[] biRaw = br.ReadBytes(vCount * 4);
                for (int i = 0; i < vCount; i++)
                {
                    float w0 = br.ReadSingle();
                    float w1 = br.ReadSingle();
                    float w2 = br.ReadSingle();
                    float w3 = br.ReadSingle();
                    weights[i] = new BoneWeight
                    {
                        boneIndex0 = biRaw[i * 4 + 0],
                        boneIndex1 = biRaw[i * 4 + 1],
                        boneIndex2 = biRaw[i * 4 + 2],
                        boneIndex3 = biRaw[i * 4 + 3],
                        weight0 = w0,
                        weight1 = w1,
                        weight2 = w2,
                        weight3 = w3,
                    };
                }

                subTris = new int[subCount][];
                for (int s = 0; s < subCount; s++)
                {
                    subTris[s] = new int[iCounts[s]];
                    for (int k = 0; k < iCounts[s]; k++)
                        subTris[s][k] = (int)br.ReadUInt32();
                }
            }

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
            {
                mesh = new Mesh { name = assetName };
                AssetDatabase.CreateAsset(mesh, meshPath);
            }
            else
            {
                mesh.Clear();
            }

            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.boneWeights = weights;
            mesh.bindposes = bindposes;
            mesh.subMeshCount = subTris.Length;
            int totalTris = 0;
            for (int s = 0; s < subTris.Length; s++)
            {
                mesh.SetTriangles(subTris[s], s);
                totalTris += subTris[s].Length / 3;
            }
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();
            data.mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            Debug.Log($"[Ember] Built native skinned rig {assetName}: {verts.Length} verts, {totalTris} tris, {data.boneNames.Length} bones, {subTris.Length} submeshes.");
            return data;
        }

        static Texture2D ConfigureTexture(string path, bool isAlphaMask, int maxSize)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp != null)
            {
                imp.textureType = TextureImporterType.Default;
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.filterMode = FilterMode.Bilinear;
                imp.mipmapEnabled = true;
                imp.alphaIsTransparency = isAlphaMask;
                imp.maxTextureSize = maxSize;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material LoadOrCreateMat(string path, Shader shader, Action<Material> setup)
        {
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

        static void SaveTileAsset(string path, Sprite sprite)
        {
            var tile = AssetDatabase.LoadAssetAtPath<Tile>(path);
            if (tile == null)
            {
                tile = ScriptableObject.CreateInstance<Tile>();
                AssetDatabase.CreateAsset(tile, path);
            }
            tile.sprite = sprite;
            tile.color = Color.white;
            tile.colliderType = Tile.ColliderType.None;
            EditorUtility.SetDirty(tile);
        }

        // ---------------- Zone 2 Validation ----------------

        public static string ValidateZone2()
        {
            if (!File.Exists(Zone2ScenePath))
                return "[Ember] Zone2_Hollow.unity not found — run 'Ember > Build Zone 2 Only (The Hollow)'.";

            EditorSceneManager.OpenScene(Zone2ScenePath, OpenSceneMode.Single);

            var embers = UnityEngine.Object.FindObjectsByType<EmberPickup>(FindObjectsSortMode.None);
            var spirits = UnityEngine.Object.FindObjectsByType<DeadSpirit>(FindObjectsSortMode.None);
            var enemies = UnityEngine.Object.FindObjectsByType<HollowEnemyAI>(FindObjectsSortMode.None);
            var hidden = UnityEngine.Object.FindObjectsByType<HiddenPlatform>(FindObjectsSortMode.None);
            var lanterns = UnityEngine.Object.FindObjectsByType<EmberLantern>(FindObjectsSortMode.None);
            var portals = UnityEngine.Object.FindObjectsByType<ExitPortal>(FindObjectsSortMode.None);
            var zm = UnityEngine.Object.FindFirstObjectByType<ZoneManager>();
            var player = UnityEngine.Object.FindFirstObjectByType<PlayerController2D>();
            var tm = zm != null ? zm.groundTilemap : UnityEngine.Object.FindFirstObjectByType<Tilemap>();
            var colGo = GameObject.Find("GroundColliders");
            var boxes = colGo != null ? colGo.GetComponents<BoxCollider2D>() : Array.Empty<BoxCollider2D>();

            int knights = 0, wolves = 0, knightsWithOrb = 0;
            foreach (var e in enemies)
            {
                if (e.Kind == HollowEnemyKind.AbyssKnight)
                {
                    knights++;
                    if (e.darkOrbPrefab != null && e.skinnedMesh != null && e.skinnedMesh.bones.Length == 17)
                        knightsWithOrb++;
                }
                else if (e.Kind == HollowEnemyKind.GreyWolf)
                {
                    if (e.skinnedMesh != null && e.skinnedMesh.bones.Length == 16)
                        wolves++;
                }
            }

            var issues = new List<string>();
            if (tm == null || tm.GetTile(new Vector3Int(4, 2, 0)) == null)
                issues.Add("Missing ground tile under Player start (4, 2).");
            if (boxes.Length < 10)
                issues.Add($"Expected >= 10 ground BoxCollider2Ds, found {boxes.Length}.");
            if (embers.Length != 6)
                issues.Add($"Expected 6 Embers (SRS 4.1), found {embers.Length}.");
            if (spirits.Length != 3)
                issues.Add($"Expected 3 Dead Spirits (SRS 4.1), found {spirits.Length}.");
            if (knights != 3 || knightsWithOrb != 3)
                issues.Add($"Expected 3 rigged 17-bone Abyss Knights with DarkOrb ({knightsWithOrb}/{knights}).");
            if (wolves != 3)
                issues.Add($"Expected 3 rigged 16-bone Great Grey Wolves ({wolves}/3).");
            if (hidden.Length < 2)
                issues.Add($"Expected >= 2 HiddenPlatforms (SRS 4.3), found {hidden.Length}.");
            if (portals.Length != 1)
                issues.Add($"Expected 1 ExitPortal, found {portals.Length}.");
            if (player == null)
                issues.Add("Missing Player.");

            string budgetMsg = "ZoneConfig missing";
            if (zm != null && zm.config != null)
            {
                if (!zm.config.ValidateBudget(3, out budgetMsg))
                    issues.Add("Budget failed: " + budgetMsg);
            }

            var sb = new StringBuilder();
            sb.AppendLine("=== ZONE 2 (THE HOLLOW) SRS VALIDATION ===");
            sb.AppendLine($"Embers: {embers.Length} | Dead Spirits: {spirits.Length} | Hidden Bridges: {hidden.Length} | Lanterns: {lanterns.Length}");
            sb.AppendLine($"Enemies: {knights} Abyss Knights (17-bone + Black Ball) + {wolves} Great Grey Wolves (16-bone) = {knights + wolves}");
            sb.AppendLine($"Ground BoxCollider2Ds: {boxes.Length} | Exit Portal: {portals.Length}");
            sb.AppendLine($"Budget: {budgetMsg}");
            if (issues.Count == 0)
                sb.AppendLine("ZONE 2 SRS VALIDATION: ALL CHECKS PASSED!");
            else
            {
                sb.AppendLine($"ISSUES ({issues.Count}):");
                foreach (var iss in issues) sb.AppendLine("  - " + iss);
            }
            return sb.ToString();
        }
    }
}
