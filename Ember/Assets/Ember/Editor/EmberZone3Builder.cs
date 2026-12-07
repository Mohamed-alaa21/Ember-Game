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
    /// Companion partial builder for Zone 3: The Broken Bridges (SRS 4.1, 4.4, 4.6, 5.3).
    ///   - 3D Environment: landscape_forest__mountains.glb (snow-capped alpine peaks + pine forests + sky panorama)
    ///   - 3D Enemies (8 total — SRS 4.1):
    ///       * 3 Ground Hand Traps (hand_monster.glb — 12 individual erupting arms + spinning ground vortex!)
    ///       * 3 Vampire Flies (vampire_fly.glb — 11-bone flapping & swooping aerial predators)
    ///       * 2 Monster Plants (monster_plant.glb — 6-bone glowing violet chompers & venom spitters)
    ///   - Mechanics: Collapsing rope bridges (0.6 s warn, 3 s reform), 2 Dash chasms, Thorn Barrier shortcut,
    ///     2 Dead Spirits, 3 Embers (SRS budget: 6 of 6 — PASS), Flame heal (+3) on enemy kill.
    /// </summary>
    public static partial class EmberProjectBuilder
    {
        const string Zone3ScenePath = SceneDir + "/Zone3_Bridges.unity";
        const string ModelsForestZ3 = Root + "/Models/ForestZone3";
        const string ModelsForestZ3Tex = ModelsForestZ3 + "/Textures";
        const string ModelsZ3Enemies = Root + "/Models/Zone3Enemies";
        const string ModelsZ3EnemiesTex = ModelsZ3Enemies + "/Textures";

        [MenuItem("Ember/Build Zone 3 Only (The Broken Bridges)")]
        public static void BuildZone3OnlyMenu()
        {
            EnsureFolders();
            ConfigureLayersAndPhysics();
            AssetDatabase.Refresh();
            string report = BuildZone3Core(openWhenDone: true);
            EnsureAllScenesInBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(report);
            EditorUtility.DisplayDialog("Ember Zone 3 Built",
                report + "\n\nZone3_Bridges.unity is open and ready — press Play!",
                "OK");
        }

        [MenuItem("Ember/Open Zone 3 (The Broken Bridges)")]
        public static void OpenZone3Menu()
        {
            if (!File.Exists(Zone3ScenePath))
            {
                BuildZone3OnlyMenu();
                return;
            }
            EditorSceneManager.OpenScene(Zone3ScenePath, OpenSceneMode.Single);
        }

        [MenuItem("Ember/Validate Zone 3 SRS Budget & Setup")]
        public static void ValidateZone3Menu()
        {
            string report = ValidateZone3();
            Debug.Log(report);
            EditorUtility.DisplayDialog("Ember Zone 3 Validation", report, "OK");
        }

        static string BuildZone3Core(bool openWhenDone)
        {
            var spiritPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Spirit.prefab");
            var emberPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/EmberPickup.prefab");
            var deadSpiritPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/DeadSpirit.prefab");
            var lanternPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/EmberLantern.prefab");
            var thornPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/ThornBarrier.prefab");
            var portalPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/ExitPortal.prefab");
            if (spiritPrefab == null || emberPrefab == null || deadSpiritPrefab == null || lanternPrefab == null || thornPrefab == null || portalPrefab == null)
                throw new Exception("Shared prefabs missing — run 'Ember > Rebuild Complete Project (Boot + Zone 1 + Zone 2 + Zone 3)' first.");

            // 1) Import landscape_forest__mountains.glb (EMBL, 9 submeshes) + textures & sky panorama
            var meshRestoreShader = Shader.Find("Ember/URP2D/Mesh-Lit-ColorRestore")
                ?? throw new Exception("Missing shader Ember/URP2D/Mesh-Lit-ColorRestore");
            var envMats = new Material[9];
            for (int i = 0; i < 9; i++)
            {
                bool isTreeCard = (i >= 1 && i <= 5);
                var tex = ConfigureTexture($"{ModelsForestZ3Tex}/z3_env_mat_{i}.png", isAlphaMask: isTreeCard, maxSize: 1024);
                envMats[i] = LoadOrCreateMat($"{MatDir}/Mat_ForestZone3_{i}.mat", meshRestoreShader, m =>
                {
                    m.SetTexture("_MainTex", tex);
                    m.SetColor("_BaseColor", Color.white);
                    m.SetFloat("_Cutoff", isTreeCard ? 0.45f : 0f);
                    m.SetColor("_GrayTint", new Color(0.68f, 0.74f, 0.86f, 1f));
                    m.SetFloat("_SaturationBoost", 1.38f);
                    m.SetColor("_FogColor", new Color(0.11f, 0.145f, 0.22f, 1f));
                    m.SetFloat("_FogStartZ", 22f);
                    m.SetFloat("_FogEndZ", 118f);
                    m.SetFloat("_FogMax", 0.56f);
                    m.SetFloat("_WindSway", isTreeCard ? 0.08f : 0f);
                    m.SetFloat("_DepthRestoreMix", 0.34f);
                    m.SetFloat("_MinLightFloor", i >= 6 ? 0.48f : 0.34f);
                });
            }
            Mesh landscapeMesh = LoadOrBuildStaticEmbl(
                ModelsForestZ3 + "/forest_zone3.bytes",
                ModelsForestZ3 + "/ForestZone3_Landscape.asset",
                "ForestZone3_Landscape",
                out _);
            Sprite skyPanorama = ImportSprite(ModelsForestZ3Tex + "/z3_sky_panorama.png", 16f, new Vector2(0.5f, 0.5f), false);

            // 2) Import Zone 3 Enemy Textures, Materials & Skinned Rigs
            var enemyShader = Shader.Find("Ember/URP2D/HollowEnemy-Lit")
                ?? throw new Exception("Missing shader Ember/URP2D/HollowEnemy-Lit");
            var flyTex = ConfigureTexture(ModelsZ3EnemiesTex + "/z3_fly_albedo.png", false, 512);
            var plantTex = ConfigureTexture(ModelsZ3EnemiesTex + "/z3_plant_albedo.png", false, 1024);
            var plantEm = ConfigureTexture(ModelsZ3EnemiesTex + "/z3_plant_emissive.png", false, 1024);
            var handTex = ConfigureTexture(ModelsZ3EnemiesTex + "/z3_hand_albedo.png", false, 1024);
            var vortexTex = ConfigureTexture(ModelsZ3EnemiesTex + "/z3_hand_vortex.png", true, 1024);

            var matFly = LoadOrCreateMat(MatDir + "/Mat_Z3_VampireFly.mat", enemyShader, m =>
            {
                m.SetTexture("_MainTex", flyTex);
                m.SetFloat("_EmissiveStrength", 0f);
                m.SetColor("_BaseColor", new Color(1.06f, 0.98f, 1.02f, 1f));
                m.SetFloat("_Cutoff", 0f);
                m.SetColor("_RimColor", new Color(0.95f, 0.36f, 0.52f, 1f));
                m.SetFloat("_RimStrength", 0.85f);
                m.SetColor("_ChargeColor", new Color(1f, 0.24f, 0.38f, 1f));
                m.SetFloat("_SpecStrength", 0.14f);
                m.SetFloat("_AmbientFloor", 0.42f);
                m.SetFloat("_ClipWorldY", -9999f);
            });
            var matPlant = LoadOrCreateMat(MatDir + "/Mat_Z3_MonsterPlant.mat", enemyShader, m =>
            {
                m.SetTexture("_MainTex", plantTex);
                m.SetTexture("_EmissiveTex", plantEm);
                m.SetFloat("_EmissiveStrength", 0.92f);
                m.SetColor("_BaseColor", Color.white);
                m.SetFloat("_Cutoff", 0f);
                m.SetColor("_RimColor", new Color(0.68f, 0.42f, 1.0f, 1f));
                m.SetFloat("_RimStrength", 0.72f);
                m.SetColor("_ChargeColor", new Color(0.45f, 0.98f, 0.38f, 1f));
                m.SetFloat("_SpecStrength", 0.10f);
                m.SetFloat("_AmbientFloor", 0.38f);
                m.SetFloat("_ClipWorldY", -9999f);
            });
            var matHand = LoadOrCreateMat(MatDir + "/Mat_Z3_HandTrap.mat", enemyShader, m =>
            {
                m.SetTexture("_MainTex", handTex);
                m.SetFloat("_EmissiveStrength", 0f);
                m.SetColor("_BaseColor", new Color(1.08f, 1.02f, 1.12f, 1f));
                m.SetFloat("_Cutoff", 0f);
                m.SetColor("_RimColor", new Color(0.78f, 0.46f, 0.98f, 1f));
                m.SetFloat("_RimStrength", 0.92f);
                m.SetColor("_ChargeColor", new Color(0.98f, 0.24f, 0.50f, 1f));
                m.SetFloat("_SpecStrength", 0.08f);
                m.SetFloat("_AmbientFloor", 0.46f);
                m.SetFloat("_ClipWorldY", -9999f);
            });
            var vortexShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")
                ?? Shader.Find("Sprites/Default");
            var matVortexSpiral = LoadOrCreateMat(MatDir + "/Mat_Z3_HandVortex.mat", vortexShader, m =>
            {
                m.mainTexture = vortexTex;
                m.color = new Color(0.58f, 0.28f, 0.88f, 0.94f);
            });
            var matVortexPit = LoadOrCreateMat(MatDir + "/Mat_Z3_HandPit.mat", vortexShader, m =>
            {
                m.mainTexture = Texture2D.whiteTexture;
                m.color = new Color(0.02f, 0.01f, 0.04f, 0.96f);
            });

            Material[] enemyMatPalette = { matFly, matPlant, matHand };

            var flyRig = LoadOrBuildTexturedSkinnedRig(
                ModelsZ3Enemies + "/vampire_fly_rig.bytes",
                ModelsZ3Enemies + "/VampireFly_Rig.asset",
                "VampireFly_Rig");
            var plantRig = LoadOrBuildTexturedSkinnedRig(
                ModelsZ3Enemies + "/monster_plant_rig.bytes",
                ModelsZ3Enemies + "/MonsterPlant_Rig.asset",
                "MonsterPlant_Rig");
            var handRig = LoadOrBuildTexturedSkinnedRig(
                ModelsZ3Enemies + "/hand_trap_rig.bytes",
                ModelsZ3Enemies + "/HandTrap_Rig.asset",
                "HandTrap_Rig");
            Mesh vortexMesh = LoadOrBuildStaticEmbl(
                ModelsZ3Enemies + "/hand_trap_vortex.bytes",
                ModelsZ3Enemies + "/HandTrap_Vortex.asset",
                "HandTrap_Vortex",
                out _);

            // 3) Import Zone 3 Tiles, Collapsing Bridge Sprite & Venom Orb Sprite
            var mid = new Vector2(0.5f, 0.5f);
            Sprite sprTop = ImportSprite(ArtTiles + "/z3_tile_top.png", 1.0f, mid, true);
            Sprite sprFill = ImportSprite(ArtTiles + "/z3_tile_fill.png", 1.0f, mid, true);
            Sprite sprBridge = ImportSprite(ArtTiles + "/z3_tile_bridge.png", 1.0f, mid, true);
            Sprite sprCollapse = ImportSprite(ArtTiles + "/z3_collapsing_bridge.png", 0.72f, mid, false);
            Sprite sprVenom = ImportSprite(ArtFX + "/fx_venom_orb.png", 0.76f, mid, false);

            Sprite sprSoftGlow = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFX + "/fx_soft_glow.png");
            Sprite sprSpark = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFX + "/fx_spark.png");
            Sprite sprFreed = AssetDatabase.LoadAssetAtPath<Sprite>(ArtChars + "/freed_spirit.png");
            Sprite sprFogBand = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFX + "/fx_fog_band.png");

            SaveTileAsset(TileAssetDir + "/Z3_Tile_Top.asset", sprTop);
            SaveTileAsset(TileAssetDir + "/Z3_Tile_Fill.asset", sprFill);
            SaveTileAsset(TileAssetDir + "/Z3_Tile_Bridge.asset", sprBridge);

            var worldRestoreMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_WorldColorRestore.mat");
            var unlitMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_UnlitEmissive.mat");
            var partGlowMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_ParticleGlow.mat");
            var partSparkMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_ParticleSpark.mat");
            var partShardMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_ParticleGlassShard.mat");

            // 4) ScriptableObjects (SRS 4.1, 4.4, 4.6)
            var handCfg = LoadOrCreate<Zone3EnemyConfig>(ConfigDir + "/Z3Config_HandTrap.asset", x =>
            {
                x.kind = Zone3EnemyKind.HandTrap;
                x.detectionRadius = 4.0f;
                x.triggerRadius = 1.65f;
                x.telegraphDuration = 0.40f;
                x.attackDuration = 0.85f;
                x.cooldownDuration = 1.85f;
                x.canSpitVenom = false;
                x.staggerDuration = 2.4f;
                x.suppressDuration = 3.5f;
                x.hitsToDispel = 2;
                x.dispelDissolveDuration = 0.75f;
                x.dispelFlameReward = 3;
                x.contactFlameCost = 1;
                x.contactFreezeDuration = 0.48f;
                x.knockbackVelocity = new Vector2(5.4f, 5.8f);
            });
            var plantCfg = LoadOrCreate<Zone3EnemyConfig>(ConfigDir + "/Z3Config_MonsterPlant.asset", x =>
            {
                x.kind = Zone3EnemyKind.MonsterPlant;
                x.detectionRadius = 9.5f;
                x.verticalDetectTolerance = 3.0f;
                x.triggerRadius = 2.5f;
                x.telegraphDuration = 0.36f;
                x.attackDuration = 0.42f;
                x.cooldownDuration = 1.55f;
                x.canSpitVenom = true;
                x.spitRange = 9.6f;
                x.spitMinRange = 2.7f;
                x.spitSpeed = 7.8f;
                x.spitCooldown = 3.2f;
                x.spitFlameDamage = 2;
                x.staggerDuration = 2.3f;
                x.suppressDuration = 3.0f;
                x.hitsToDispel = 2;
                x.dispelDissolveDuration = 0.8f;
                x.dispelFlameReward = 3;
                x.contactFlameCost = 1;
                x.contactFreezeDuration = 0.42f;
                x.knockbackVelocity = new Vector2(6.8f, 5.2f);
            });
            var flyCfg = LoadOrCreate<Zone3EnemyConfig>(ConfigDir + "/Z3Config_VampireFly.asset", x =>
            {
                x.kind = Zone3EnemyKind.VampireFly;
                x.detectionRadius = 6.2f;
                x.verticalDetectTolerance = 3.8f;
                x.patrolSpeed = 2.5f;
                x.telegraphDuration = 0.36f;
                x.cooldownDuration = 2.1f;
                x.swoopSpeed = 6.8f;
                x.canSpitVenom = false;
                x.staggerDuration = 2.3f;
                x.suppressDuration = 3.0f;
                x.hitsToDispel = 2;
                x.dispelDissolveDuration = 0.7f;
                x.dispelFlameReward = 3;
                x.contactFlameCost = 1;
                x.contactFreezeDuration = 0.40f;
                x.knockbackVelocity = new Vector2(6.2f, 4.6f);
            });

            var z3Open = LoadOrCreate<StoryLine>(StoryDir + "/Zone3_Opening.asset", x =>
            {
                x.speaker = "Heart Tree";
                x.text = "\"The bridges broke when we stopped reaching for each other.\"";
                x.voiceClip = LoadClip("voice_heart_tree_zone1_open");
                x.duration = 6.6f;
            });
            var z3Exit = LoadOrCreate<StoryLine>(StoryDir + "/Zone3_Exit.asset", x =>
            {
                x.speaker = "Heart Tree";
                x.text = "\"Above the mist rises the Heart Tree. Bring whatever light remains.\"";
                x.voiceClip = LoadClip("voice_heart_tree_zone1_exit");
                x.duration = 6.2f;
            });
            var z3Mem1 = LoadOrCreate<StoryLine>(StoryDir + "/Zone3_Memory1.asset", x =>
            {
                x.speaker = "Awakened Spirit I";
                x.text = "\"I waited for someone to cross. No one came.\"";
                x.voiceClip = LoadClip("voice_dead_spirit_1");
                x.duration = 5.2f;
            });
            var z3Mem2 = LoadOrCreate<StoryLine>(StoryDir + "/Zone3_Memory2.asset", x =>
            {
                x.speaker = "Awakened Spirit II";
                x.text = "\"The Wardens were my friends. Do not hate them.\"";
                x.voiceClip = LoadClip("voice_dead_spirit_2");
                x.duration = 5.4f;
            });

            var z3Cfg = LoadOrCreate<ZoneConfig>(ConfigDir + "/Zone3_Bridges_Config.asset", x =>
            {
                x.zoneNumber = 3;
                x.zoneTitle = "Zone III: The Broken Bridges";
                x.zoneSubtitle = "Mountain Canopy Chasms";
                x.sceneName = "Zone3_Bridges";
                x.nextSceneName = "Zone4_HeartTree";
                x.isFinalZone = false;
                x.requiredDeadSpirits = 2;
                x.emberBudget = 3;
                x.activeWardenCount = 8; // 3 Hand Traps + 3 Vampire Flies + 2 Monster Plants = 8 (SRS 4.1)
                x.requiredAbilitySpends = 2; // 2 Dash gaps -> 2*2 + 2 = 6 of 6 PASS!
                x.dashUnlockedAtStart = true;
                x.fireballUnlockedAtStart = true;
                x.lightBurstUnlockedAtStart = true;
                x.skyFogColor = new Color(0.085f, 0.115f, 0.185f, 1f);
                x.ambientLightColor = new Color(0.74f, 0.82f, 0.96f, 1f);
                x.ambientLightIntensity = 0.54f; // Crisp windy twilight alpine atmosphere
                x.spiritRestoreRadius = 28f;
                x.musicCrossfadeSeconds = 2f;
                x.openingNarration = z3Open;
                x.exitNarration = z3Exit;
                x.deadSpiritMemories = new[] { z3Mem1, z3Mem2 };
                x.randomizeEmberSpawns = false;
                x.randomizeWardenSpawns = false;
            });
            AssetDatabase.SaveAssets();

            // 5) Build Zone 3 Prefabs
            var venomPrefab = BuildVenomOrbPrefab(sprVenom, sprSoftGlow, sprSpark, unlitMat, partGlowMat);
            var handPrefab = BuildHandTrapPrefab(handRig, enemyMatPalette, vortexMesh, matVortexSpiral, matVortexPit,
                handCfg, sprFreed, unlitMat, partShardMat, partGlowMat, partSparkMat);
            var plantPrefab = BuildMonsterPlantPrefab(plantRig, enemyMatPalette, plantCfg, venomPrefab.GetComponent<DarkOrb>(),
                sprFreed, sprSoftGlow, unlitMat, partShardMat, partGlowMat, partSparkMat);
            var flyPrefab = BuildVampireFlyPrefab(flyRig, enemyMatPalette, flyCfg,
                sprFreed, unlitMat, partShardMat, partGlowMat, partSparkMat);
            var collapsePrefab = BuildZ3CollapsingBridgePrefab(sprCollapse, worldRestoreMat != null ? worldRestoreMat : unlitMat);
            var handCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(EmberAnimatorBuilder.AnimRoot + "/Zone3/GroundHandTrap.controller");
            var plantCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(EmberAnimatorBuilder.AnimRoot + "/Zone3/MonsterPlant.controller");
            var flyCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(EmberAnimatorBuilder.AnimRoot + "/Zone3/VampireFly.controller");
            if (handCtrl != null && plantCtrl != null && flyCtrl != null)
            {
                EmberAnimatorBuilder.AttachControllersToExistingPrefabs(new EmberAnimatorBuilder.AnimatorBundle
                {
                    handTrap = handCtrl,
                    monsterPlant = plantCtrl,
                    vampireFly = flyCtrl
                });
            }
            AssetDatabase.SaveAssets();

            // 6) Build Zone3_Bridges.unity Scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Re-load tile assets AFTER NewScene so Unity never leaves null references!
            var tileTop = AssetDatabase.LoadAssetAtPath<Tile>(TileAssetDir + "/Z3_Tile_Top.asset");
            var tileFill = AssetDatabase.LoadAssetAtPath<Tile>(TileAssetDir + "/Z3_Tile_Fill.asset");
            var tileBridge = AssetDatabase.LoadAssetAtPath<Tile>(TileAssetDir + "/Z3_Tile_Bridge.asset");
            if (tileTop == null || tileFill == null || tileBridge == null)
                throw new Exception("Failed to reload Zone 3 Tile assets after NewScene.");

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
            int painted = 0, boxes = 0;

            void PaintCliff(int xMin, int xMaxInc, int topY)
            {
                for (int x = xMin; x <= xMaxInc; x++)
                {
                    tilemap.SetTile(new Vector3Int(x, topY - 1, 0), tileTop);
                    painted++;
                    for (int y = topY - 2; y >= -4; y--)
                    {
                        tilemap.SetTile(new Vector3Int(x, y, 0), tileFill);
                        painted++;
                    }
                }
                int w = xMaxInc - xMin + 1;
                float h = topY + 4f;
                var b = colRoot.AddComponent<BoxCollider2D>();
                b.size = new Vector2(w, h);
                b.offset = new Vector2(xMin + w * 0.5f, -4f + h * 0.5f);
                boxes++;
            }

            void PaintTimberBridge(int xMin, int xMaxInc, int topY)
            {
                for (int x = xMin; x <= xMaxInc; x++)
                {
                    tilemap.SetTile(new Vector3Int(x, topY - 1, 0), tileBridge);
                    painted++;
                }
                int w = xMaxInc - xMin + 1;
                var b = colRoot.AddComponent<BoxCollider2D>();
                b.size = new Vector2(w, 0.52f);
                b.offset = new Vector2(xMin + w * 0.5f, topY - 0.26f);
                boxes++;
            }

            void AddWall(float xc)
            {
                var wb = colRoot.AddComponent<BoxCollider2D>();
                wb.size = new Vector2(1f, 26f);
                wb.offset = new Vector2(xc, 11f);
                boxes++;
            }
            AddWall(-0.5f);
            AddWall(156.5f);

            // Solid alpine cliff islands (156 u wide)
            PaintCliff(0, 17, 3);     // Start cliff + Hand Trap #1 (@12.5)
            // Chasm 1 (x=18..29, 12 u) -> 3 Collapsing Bridges + Vampire Fly #1
            PaintCliff(30, 45, 3);    // Island 2 + Monster Plant #1 (@39.5)
            // Dash Gap #1 (x=46..51, 6 u) -> Jump + Dash [Shift]!
            PaintCliff(52, 72, 4);    // Island 3 + Dead Spirit #1 (@55.5) + Hand Trap #2 (@63.5) + Thorn shortcut above
            // Chasm 2 (x=73..87, 15 u) -> 3 Collapsing Bridges + Vampire Fly #2
            PaintCliff(88, 106, 4);   // Island 4 + Monster Plant #2 (@96.5) + Hand Trap #3 (@102.0)
            // Dash Gap #2 (x=107..112, 6 u) -> Jump + Dash [Shift]!
            PaintCliff(113, 125, 4);  // Island 5 + Ember #3 (@117.5)
            // Chasm 3 (x=126..135, 10 u) -> 2 Collapsing Bridges + Vampire Fly #3
            PaintCliff(136, 145, 4);  // Summit Dead Spirit #2 (@140.5)
            PaintCliff(146, 155, 5);  // Exit Portal grove (@150.5)

            // Sturdy elevated timber dodge bridges & Thorn-Barrier upper shortcut (all strictly +2.0 u step-ups!)
            PaintTimberBridge(34, 37, 5); // Island 2 dodge ledge (+2 u above y=3, holds Ember #1)
            PaintTimberBridge(59, 88, 6); // Upper safer rope bridge shortcut gated by Thorn Barrier @64.5 (+2 u above y=4!)
            PaintTimberBridge(91, 94, 6); // Island 4 dodge ledge (+2 u above y=4)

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

            zoneMgr.config = z3Cfg;
            zoneMgr.groundTilemap = tilemap;
            zoneMgr.emberPrefab = emberPrefab;
            zoneMgr.playIntroDrop = true;
            zoneMgr.introDropHeight = 5.5f;
            zoneMgr.introDropDuration = 1.05f;

            // ---- Player (Flame Princess 11-bone 3D rig!) ----
            Vector3 playerStart = new Vector3(4.5f, 3.58f, 0f);
            var playerGo = (GameObject)PrefabUtility.InstantiatePrefab(spiritPrefab);
            playerGo.name = "Spirit (Player)";
            playerGo.transform.position = playerStart;
            var pc = playerGo.GetComponent<PlayerController2D>();
            pc.killY = -2.6f;
            respawnMgr.playerController = pc;
            respawnMgr.playerFlame = playerGo.GetComponent<Flame>();
            respawnMgr.playerVisuals = playerGo.GetComponent<FlameVisuals>();

            // ---- Camera & Global Lighting ----
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5.9f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 180f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = z3Cfg.skyFogColor;
            camGo.AddComponent<UniversalAdditionalCameraData>();
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(playerStart.x + 5.5f, 6.5f, CameraZ);

            var follow = camGo.AddComponent<CameraFollow2D>();
            follow.target = playerGo.transform;
            follow.cameraZ = CameraZ;
            follow.offset = new Vector2(0f, 2.4f);
            follow.bounds = new Rect(0f, 0.8f, 156f, 19.0f);

            var globalLight = new GameObject("Global Light 2D").AddComponent<Light2D>();
            globalLight.lightType = Light2D.LightType.Global;
            globalLight.color = z3Cfg.ambientLightColor;
            globalLight.intensity = z3Cfg.ambientLightIntensity;
            ConfigureLightSortingLayers(globalLight);
            zoneMgr.globalLight = globalLight;

            // ---- Entities ----
            var entities = new GameObject("Zone Entities").transform;

            // 8 Collapsing Rope Bridges across the 3 chasms (SRS 4.4: 0.6 s shake -> fall, 3 s reform!)
            Vector2[] collapsingCoords =
            {
                // Chasm 1 (x=18..29, y=3)
                new Vector2(20.0f, 2.80f),
                new Vector2(24.0f, 2.80f),
                new Vector2(28.0f, 2.80f),
                // Chasm 2 (x=73..87, y=4)
                new Vector2(75.3f, 3.80f),
                new Vector2(80.0f, 3.80f),
                new Vector2(84.7f, 3.80f),
                // Chasm 3 (x=126..135, y=4)
                new Vector2(128.4f, 3.80f),
                new Vector2(133.1f, 3.80f),
            };
            for (int i = 0; i < collapsingCoords.Length; i++)
            {
                var cg = (GameObject)PrefabUtility.InstantiatePrefab(collapsePrefab, entities);
                cg.name = $"CollapsingBridge_{i + 1}";
                cg.transform.position = new Vector3(collapsingCoords[i].x, collapsingCoords[i].y, -0.05f);
            }

            // Thorn Barrier gating the safer upper shortcut bridge (SRS 4.4!)
            var thGo = (GameObject)PrefabUtility.InstantiatePrefab(thornPrefab, entities);
            thGo.name = "ThornShortcut_UpperBridge";
            thGo.transform.position = new Vector3(64.5f, 6.0f, -0.1f);

            // 3 Embers (exact SRS 4.1 Zone 3 budget: 3 start + 3 Embers = 6 vs 6 required -> PASS!)
            Vector2[] emberCoords =
            {
                new Vector2(35.5f, 5.65f),
                new Vector2(80.0f, 4.75f), // Above middle collapsing plank (reachable without spending extra Fireball on shortcut!)
                new Vector2(117.5f, 4.65f),
            };
            for (int i = 0; i < emberCoords.Length; i++)
            {
                var eg = (GameObject)PrefabUtility.InstantiatePrefab(emberPrefab, entities);
                eg.name = $"Ember_{i + 1}";
                eg.transform.position = new Vector3(emberCoords[i].x, emberCoords[i].y, -0.15f);
            }

            // 2 Dead Spirits (exact SRS 4.1 / 4.6 count & memories!)
            var spiritDefs = new (float x, float y, StoryLine mem)[]
            {
                (55.5f, 4f, z3Mem1),
                (140.5f, 4f, z3Mem2),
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

            // 7 Bridgehead Ember Lanterns (shoot with Fireball for warm alpine beacons!)
            Vector2[] lanternCoords =
            {
                new Vector2(8.0f, 3f),
                new Vector2(31.5f, 3f),
                new Vector2(53.0f, 4f),
                new Vector2(70.5f, 4f),
                new Vector2(89.5f, 4f),
                new Vector2(114.5f, 4f),
                new Vector2(147.0f, 5f),
            };
            for (int i = 0; i < lanternCoords.Length; i++)
            {
                var lg = (GameObject)PrefabUtility.InstantiatePrefab(lanternPrefab, entities);
                lg.name = $"EmberLantern_{i + 1}";
                lg.transform.position = new Vector3(lanternCoords[i].x, lanternCoords[i].y, 0.05f);
            }

            // ---- 8 Zone 3 Enemies (3 Ground Hand Traps + 2 Monster Plants + 3 Vampire Flies = 8, SRS 4.1!) ----
            Vector2[] handTrapCoords =
            {
                new Vector2(12.5f, 3.0f),  // Opening cliff — teaches erupting ground Hand Trap safely!
                new Vector2(63.5f, 4.0f),  // Below upper rope-bridge shortcut
                new Vector2(102.0f, 4.0f), // Past Monster Plant #2 guarding Dash Gap #2
            };
            for (int i = 0; i < handTrapCoords.Length; i++)
            {
                var hg = (GameObject)PrefabUtility.InstantiatePrefab(handPrefab, entities);
                hg.name = $"GroundHandTrap_{i + 1}";
                hg.transform.position = new Vector3(handTrapCoords[i].x, handTrapCoords[i].y, -0.35f);
            }

            Vector2[] plantCoords =
            {
                new Vector2(39.5f, 3.0f),  // Guards Cliff Island 2
                new Vector2(96.5f, 4.0f),  // Guards Cliff Island 4
            };
            for (int i = 0; i < plantCoords.Length; i++)
            {
                var pg = (GameObject)PrefabUtility.InstantiatePrefab(plantPrefab, entities);
                pg.name = $"MonsterPlant_{i + 1}";
                pg.transform.position = new Vector3(plantCoords[i].x, plantCoords[i].y, -0.35f);
            }

            var flyDefs = new (float x, float y, float minX, float maxX)[]
            {
                (24.0f, 5.2f, 19.0f, 29.0f),   // Swoops over Collapsing Bridge #1
                (80.0f, 5.8f, 74.0f, 86.0f),   // Swoops over Collapsing Bridge #2
                (130.5f, 5.9f, 124.0f, 136.0f),// Guards final Collapsing Bridge #3
            };
            for (int i = 0; i < flyDefs.Length; i++)
            {
                var fd = flyDefs[i];
                var fg = (GameObject)PrefabUtility.InstantiatePrefab(flyPrefab, entities);
                fg.name = $"VampireFly_{i + 1}";
                fg.transform.position = new Vector3(fd.x, fd.y, -0.40f);
                var fai = fg.GetComponent<Zone3EnemyAI>();
                fai.minX = fd.minX;
                fai.maxX = fd.maxX;
            }

            // Exit Portal at summit
            var exitGo = (GameObject)PrefabUtility.InstantiatePrefab(portalPrefab, entities);
            exitGo.name = "ExitPortal_Zone3";
            exitGo.transform.position = new Vector3(150.5f, 5f, 0.05f);
            zoneMgr.exitPortal = exitGo.GetComponent<ExitPortal>();

            // ---- Guidance Hints ----
            var hints = new (float x, string text)[]
            {
                (6.2f,  "Zone III: The Broken Bridges  ·  Watch the ground for swirling Hand Traps — leap over or burn them with [F]!"),
                (16.2f, "Cracked rope bridges collapse 0.6 s after you land (reform in 3 s). Keep moving past the Vampire Fly!"),
                (32.5f, "Monster Plants spit venomous spores — dodge, Dash [Shift], or shatter spores with Light Burst [Q]."),
                (44.2f, "Wide broken chasm ahead — jump and press [Shift] to Dash across (-1 Flame)."),
                (59.8f, "Burn the upper Thorn Barrier with [F] Fireball for a safer high bridge shortcut!"),
                (105.2f,"Jump and Dash [Shift] across the mountain ravine!"),
                (124.2f,"Final collapsing bridge — cross cleanly to awaken the last Spirit and open the ascent!"),
            };
            var hintsRoot = new GameObject("Zone3 Hints").transform;
            foreach (var h in hints)
            {
                var hgo = new GameObject($"Hint_@{h.x:0}");
                hgo.transform.SetParent(hintsRoot, false);
                hgo.transform.position = new Vector3(h.x, 8f, 0f);
                hgo.layer = EmberLayers.SafeLayer(EmberLayers.Interactable);
                var c = hgo.AddComponent<BoxCollider2D>();
                c.isTrigger = true;
                c.size = new Vector2(1.8f, 18f);
                var st = hgo.AddComponent<StoryTrigger>();
                st.fallbackHintText = h.text;
                st.fallbackDuration = 6.5f;
            }

            // ---- 3D landscape_forest__mountains.glb Panorama & Mist Below Bridges ----
            BuildZone3LandscapeWorld(landscapeMesh, envMats, skyPanorama, sprFogBand, unlitMat, camGo.transform);

            // Drifting wind-swept mountain mist/snowflakes
            var windGo = new GameObject("AlpineWindMotes");
            windGo.transform.SetParent(camGo.transform, false);
            windGo.transform.localPosition = new Vector3(0f, 0f, 20f);
            var wind = AddSimpleParticles(windGo, "SnowMist", partGlowMat, new Color(0.86f, 0.93f, 1.0f, 0.40f),
                22f, 3.2f, 6.5f, 0.04f, 0.12f, 0.35f, 1.2f, EmberLayers.SortFX, 2, worldSpace: true, grav: -0.01f);
            var wsh = wind.shape;
            wsh.shapeType = ParticleSystemShapeType.Box;
            wsh.scale = new Vector3(28f, 14f, 1f);

            EditorSceneManager.SaveScene(scene, Zone3ScenePath);
            Debug.Log($"[Ember] Built Zone3_Bridges.unity: tiles={painted}, boxes={boxes}, HandTraps=3, Plants=2, Flies=3, Embers=3, Spirits=2.");

            string report = ValidateZone3();
            if (!openWhenDone && File.Exists(Zone1ScenePath))
                EditorSceneManager.OpenScene(Zone1ScenePath, OpenSceneMode.Single);
            return report;
        }

        static void BuildZone3LandscapeWorld(
            Mesh landscapeMesh, Material[] envMats, Sprite skyPanorama,
            Sprite fogBand, Material unlitMat, Transform camTransform)
        {
            var worldRoot = new GameObject("LandscapeWorld_Zone3_3D (landscape_forest__mountains.glb)").transform;

            if (skyPanorama != null && unlitMat != null)
            {
                MakeProp(camTransform, "MountainSkyPanorama", skyPanorama, unlitMat,
                    new Vector3(0f, 1.2f, 132f), EmberLayers.SortBgFar, -100,
                    new Color(0.76f, 0.82f, 0.94f, 1f), new Vector3(1.15f, 1.05f, 1f));
            }

            // Aligned landscape bbox: X in [-47.96, +47.96] (~96 u wide), Y in [0, 44.4], Z in [0, 72.7] (front edge strictly at Z=0!)
            // Placed at Z = +9.5 so mountains rise dramatically across Z = +9.5..+82 behind the bridges, NEVER clipping the player!
            float[] centersX = { 18f, 78f, 138f };
            float[] scaleX = { 0.86f, -0.86f, 0.86f }; // Alternating mirror avoids visible tile seam across 156 u!
            for (int i = 0; i < centersX.Length; i++)
            {
                var go = new GameObject($"MountainForestChunk_{i}");
                go.transform.SetParent(worldRoot, false);
                go.transform.position = new Vector3(centersX[i], 0.4f, 9.5f);
                go.transform.localScale = new Vector3(scaleX[i], 0.72f, 0.85f);
                go.AddComponent<MeshFilter>().sharedMesh = landscapeMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = envMats;
                mr.sortingLayerName = EmberLayers.SortBgMid;
                mr.sortingOrder = -22;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            // Soft low-lying fog ribbons drifting through the chasms below the broken bridges (SRS 4.4!)
            if (fogBand != null && unlitMat != null)
            {
                for (int i = 0; i < 6; i++)
                {
                    var fg = MakeProp(worldRoot, $"ChasmMist_{i}", fogBand, unlitMat,
                        new Vector3(14f + i * 28f, 0.85f, 2.2f), EmberLayers.SortBgNear, -4,
                        new Color(0.76f, 0.84f, 0.96f, 0.24f), new Vector3(4.2f, 1.4f, 1f));
                    var drift = fg.AddComponent<AmbientFogDrift>();
                    drift.driftSpeed = 0.28f + (i % 3) * 0.10f;
                    drift.wrapMaxX = 166f;
                }
            }
        }

        // ---------------- Zone 3 Prefab Builders ----------------

        static GameObject BuildVenomOrbPrefab(
            Sprite venomSpr, Sprite softGlow, Sprite sparkSpr,
            Material unlitMat, Material partGlowMat)
        {
            var go = new GameObject("VenomSporeOrb");
            go.layer = EmberLayers.SafeLayer(EmberLayers.Hazard);

            var auraGo = new GameObject("Aura");
            auraGo.transform.SetParent(go.transform, false);
            var auraSr = auraGo.AddComponent<SpriteRenderer>();
            auraSr.sprite = softGlow != null ? softGlow : venomSpr;
            if (unlitMat != null) auraSr.sharedMaterial = unlitMat;
            auraSr.color = new Color(0.32f, 0.92f, 0.36f, 0.55f);
            auraSr.sortingLayerName = EmberLayers.SortFX;
            auraSr.sortingOrder = 16;

            var coreGo = new GameObject("Core");
            coreGo.transform.SetParent(go.transform, false);
            var coreSr = coreGo.AddComponent<SpriteRenderer>();
            coreSr.sprite = venomSpr;
            if (unlitMat != null) coreSr.sharedMaterial = unlitMat;
            coreSr.sortingLayerName = EmberLayers.SortFX;
            coreSr.sortingOrder = 18;

            var l2d = go.AddComponent<Light2D>();
            l2d.lightType = Light2D.LightType.Point;
            l2d.color = new Color(0.45f, 0.98f, 0.38f, 1f);
            l2d.intensity = 1.05f;
            l2d.pointLightOuterRadius = 1.8f;
            ConfigureLightSortingLayers(l2d);

            var trail = AddSimpleParticles(go, "SporeTrail", partGlowMat, new Color(0.42f, 0.95f, 0.32f, 0.80f),
                24f, 0.18f, 0.42f, 0.10f, 0.24f, 0.2f, 0.8f, EmberLayers.SortFX, 15, worldSpace: true, grav: -0.04f);

            var orb = go.AddComponent<DarkOrb>();
            orb.orbRenderer = coreSr;
            orb.outerAuraRenderer = auraSr;
            orb.darkLight = l2d;
            orb.trailParticles = trail;
            orb.sparkSprite = sparkSpr;
            orb.hitRadius = 0.28f;
            return SavePrefab(go, "VenomSporeOrb");
        }

        static GameObject BuildHandTrapPrefab(
            TexturedRigData rig, Material[] palette, Mesh vortexMesh, Material matSpiral, Material matPit,
            Zone3EnemyConfig cfg, Sprite freedSpr, Material unlitMat, Material shardMat, Material glowMat, Material sparkMat)
        {
            var go = new GameObject("GroundHandTrap");
            go.layer = EmberLayers.SafeLayer(EmberLayers.Enemy);

            // Low ground trigger collider so Fireballs & Light Burst can hit the lurking/erupting Hand Trap cleanly!
            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(1.95f, 1.35f);
            col.offset = new Vector2(0f, 0.62f);

            // Spinning swirling dark ground vortex ring resting directly on top of the floor!
            var vortexGo = new GameObject("GroundVortex");
            vortexGo.transform.SetParent(go.transform, false);
            vortexGo.transform.localPosition = new Vector3(0f, 0.05f, -0.02f);
            vortexGo.transform.localRotation = Quaternion.Euler(24f, 0f, 0f);
            var vMeshGo = new GameObject("VortexMesh");
            vMeshGo.transform.SetParent(vortexGo.transform, false);
            vMeshGo.transform.localScale = Vector3.one * 1.18f;
            vMeshGo.AddComponent<MeshFilter>().sharedMesh = vortexMesh;
            var vMr = vMeshGo.AddComponent<MeshRenderer>();
            vMr.sharedMaterials = new[] { matSpiral, matPit };
            vMr.sortingLayerName = EmberLayers.SortGround;
            vMr.sortingOrder = 5;
            vMr.shadowCastingMode = ShadowCastingMode.Off;
            vMr.receiveShadows = false;

            // Eerie pulsing trap warning glow right on the ground
            var glowLightGo = new GameObject("TrapGlowLight");
            glowLightGo.transform.SetParent(go.transform, false);
            glowLightGo.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            var tLight = glowLightGo.AddComponent<Light2D>();
            tLight.lightType = Light2D.LightType.Point;
            tLight.color = new Color(0.55f, 0.26f, 0.85f, 1f);
            tLight.intensity = 0.6f;
            tLight.pointLightInnerRadius = 0.2f;
            tLight.pointLightOuterRadius = 1.9f;
            ConfigureLightSortingLayers(tLight);

            // 12 individual grasping skeletal arms bursting UP out of the ground (clipped cleanly below y=0!)
            var armsRoot = new GameObject("ArmsRoot");
            armsRoot.transform.SetParent(go.transform, false);
            armsRoot.transform.localScale = Vector3.one * 1.65f;
            var bones = InstantiateRigHierarchy(armsRoot.transform, rig, palette, out var smr, sortingOrder: 9);

            var ai = go.AddComponent<Zone3EnemyAI>();
            ai.config = cfg;
            ai.visualRoot = armsRoot.transform;
            ai.skinnedMesh = smr;
            ai.vortexRoot = vortexGo.transform;
            ai.vortexRenderer = vMr;
            ai.trapGlowLight = tLight;
            ai.handBuriedY = -1.22f; // Just pale black-clawed fingertips peeking menacingly out of the ground!
            ai.handEruptY = 0.04f;   // Full 1.65 u eruption grabbing straight skyward!

            var armList = new Transform[Mathf.Max(0, bones.Length - 1)];
            for (int i = 1; i < bones.Length; i++) armList[i - 1] = bones[i];
            ai.handArms = armList;

            AttachZ3EnemyFX(go, ai, freedSpr, unlitMat, shardMat, glowMat, sparkMat,
                new Color(0.75f, 0.34f, 0.96f, 0.95f), fxHeight: 0.45f);
            return SavePrefab(go, "GroundHandTrap");
        }

        static GameObject BuildMonsterPlantPrefab(
            TexturedRigData rig, Material[] palette, Zone3EnemyConfig cfg, DarkOrb venomPrefab,
            Sprite freedSpr, Sprite softGlow, Material unlitMat, Material shardMat, Material glowMat, Material sparkMat)
        {
            var go = new GameObject("MonsterPlant");
            go.layer = EmberLayers.SafeLayer(EmberLayers.Enemy);

            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(1.45f, 2.05f);
            col.offset = new Vector2(0f, 1.02f);

            if (softGlow != null)
            {
                var sh = new GameObject("ContactShadow");
                sh.transform.SetParent(go.transform, false);
                sh.transform.localPosition = new Vector3(0f, 0.03f, 0.05f);
                sh.transform.localScale = new Vector3(1.8f, 0.28f, 1f);
                var sr = sh.AddComponent<SpriteRenderer>();
                sr.sprite = softGlow;
                if (unlitMat != null) sr.sharedMaterial = unlitMat;
                sr.color = new Color(0.02f, 0.03f, 0.02f, 0.58f);
                sr.sortingLayerName = EmberLayers.SortGround;
                sr.sortingOrder = 4;
            }

            var vis = new GameObject("YawRoot");
            vis.transform.SetParent(go.transform, false);
            vis.transform.localScale = Vector3.one * 2.15f;
            var bones = InstantiateRigHierarchy(vis.transform, rig, palette, out var smr, sortingOrder: 9);

            var ai = go.AddComponent<Zone3EnemyAI>();
            ai.config = cfg;
            ai.visualRoot = vis.transform;
            ai.skinnedMesh = smr;
            ai.facingRightYaw = -68f;
            ai.facingLeftYaw = 68f;
            ai.plantBase = bones[0];
            ai.stemLow   = bones[1];
            ai.stemMid   = bones[2];
            ai.plantNeck = bones[3];
            ai.plantHead = bones[4];
            ai.plantJaw  = bones[5];
            ai.venomOrbPrefab = venomPrefab;

            var mouth = new GameObject("SpitOrigin");
            mouth.transform.SetParent(ai.plantHead, false);
            mouth.transform.localPosition = new Vector3(0f, -0.02f, -0.26f);
            ai.spitSpawnPoint = mouth.transform;

            AttachZ3EnemyFX(go, ai, freedSpr, unlitMat, shardMat, glowMat, sparkMat,
                new Color(0.45f, 0.98f, 0.38f, 0.95f), fxHeight: 1.15f);
            return SavePrefab(go, "MonsterPlant");
        }

        static GameObject BuildVampireFlyPrefab(
            TexturedRigData rig, Material[] palette, Zone3EnemyConfig cfg,
            Sprite freedSpr, Material unlitMat, Material shardMat, Material glowMat, Material sparkMat)
        {
            var go = new GameObject("VampireFly");
            go.layer = EmberLayers.SafeLayer(EmberLayers.Enemy);

            var col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.68f;

            var vis = new GameObject("YawRoot");
            vis.transform.SetParent(go.transform, false);
            vis.transform.localScale = Vector3.one * 1.48f;
            var bones = InstantiateRigHierarchy(vis.transform, rig, palette, out var smr, sortingOrder: 11);

            var ai = go.AddComponent<Zone3EnemyAI>();
            ai.config = cfg;
            ai.visualRoot = vis.transform;
            ai.skinnedMesh = smr;
            ai.facingRightYaw = -64f;
            ai.facingLeftYaw = 64f;
            ai.flyBody   = bones[0];
            ai.flyChest  = bones[1];
            ai.flyHead   = bones[2];
            ai.wingLIn   = bones[3];
            ai.wingLOut  = bones[4];
            ai.wingRIn   = bones[5];
            ai.wingROut  = bones[6];
            ai.flyArmL   = bones[7];
            ai.flyArmR   = bones[8];
            ai.flyLegs   = bones[9];
            ai.flyTail   = bones[10];

            AttachZ3EnemyFX(go, ai, freedSpr, unlitMat, shardMat, glowMat, sparkMat,
                new Color(0.96f, 0.28f, 0.45f, 0.95f), fxHeight: 0f);
            return SavePrefab(go, "VampireFly");
        }

        static void AttachZ3EnemyFX(
            GameObject go, Zone3EnemyAI ai, Sprite freedSpr,
            Material unlitMat, Material shardMat, Material glowMat, Material sparkMat,
            Color sparkTint, float fxHeight)
        {
            if (freedSpr != null)
            {
                var fs = new GameObject("FreedSpiritWisp");
                fs.transform.SetParent(go.transform, false);
                fs.transform.localPosition = new Vector3(0f, fxHeight + 0.4f, -0.35f);
                var sr = fs.AddComponent<SpriteRenderer>();
                sr.sprite = freedSpr;
                if (unlitMat != null) sr.sharedMaterial = unlitMat;
                sr.sortingLayerName = EmberLayers.SortFX;
                sr.sortingOrder = 18;
                fs.SetActive(false);
                ai.freedSpiritRenderer = sr;
            }
            var sh = AddSimpleParticles(go, "ShatterShards", shardMat, new Color(0.68f, 0.72f, 0.85f, 0.95f),
                0f, 0.42f, 0.88f, 0.08f, 0.20f, 2.0f, 5.2f, EmberLayers.SortFX, 14, worldSpace: true, grav: 0.72f);
            sh.transform.localPosition = new Vector3(0f, fxHeight, -0.2f);
            ai.shatterParticles = sh;

            var dust = AddSimpleParticles(go, "GroundDust", glowMat, new Color(0.46f, 0.42f, 0.48f, 0.65f),
                0f, 0.28f, 0.62f, 0.16f, 0.38f, 0.6f, 2.2f, EmberLayers.SortFX, 6, worldSpace: true, grav: -0.08f);
            dust.transform.localPosition = new Vector3(0f, 0.06f, -0.15f);
            ai.dustParticles = dust;

            var sp = AddSimpleParticles(go, "AccentSparks", sparkMat, sparkTint,
                0f, 0.22f, 0.50f, 0.06f, 0.16f, 1.4f, 4.4f, EmberLayers.SortFX, 17, worldSpace: true, grav: 0.12f);
            sp.transform.localPosition = new Vector3(0f, fxHeight + 0.2f, -0.3f);
            ai.accentSparks = sp;

            var hum = go.AddComponent<AudioSource>();
            hum.playOnAwake = false;
            hum.loop = true;
            hum.spatialBlend = 1f;
            hum.minDistance = 2.2f;
            hum.maxDistance = 11f;
            hum.rolloffMode = AudioRolloffMode.Linear;
            ai.humSource = hum;
        }

        static GameObject BuildZ3CollapsingBridgePrefab(Sprite spr, Material mat)
        {
            var go = new GameObject("CollapsingBridge_Z3");
            go.layer = EmberLayers.SafeLayer(EmberLayers.Ground);
            var col = go.AddComponent<BoxCollider2D>();
            col.size = new Vector2(3.15f, 0.48f);

            var vis = new GameObject("Planks");
            vis.transform.SetParent(go.transform, false);
            vis.transform.localScale = new Vector3(1.12f, 0.92f, 1f);
            var sr = vis.AddComponent<SpriteRenderer>();
            sr.sprite = spr;
            if (mat != null) sr.sharedMaterial = mat;
            sr.sortingLayerName = EmberLayers.SortGround;
            sr.sortingOrder = 2;

            var cp = go.AddComponent<CollapsingPlatform>();
            cp.spriteRenderer = sr;
            cp.warnDuration = 0.6f;  // Exact SRS 4.4 value
            cp.respawnDelay = 3.0f;  // Exact SRS 4.4 value
            return SavePrefab(go, "CollapsingBridge_Z3");
        }

        // ---------------- EMBL Static Multi-Submesh Loader ----------------

        static Mesh LoadOrBuildStaticEmbl(string binPath, string meshPath, string assetName, out int[] matIds)
        {
            if (!File.Exists(binPath))
                throw new FileNotFoundException("Missing EMBL binary mesh: " + binPath);

            Vector3[] verts, norms;
            Vector2[] uvs;
            int[][] subTris;
            int totalTris = 0;

            using (var fs = File.OpenRead(binPath))
            using (var br = new BinaryReader(fs))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length < 4 || magic[0] != 'E' || magic[1] != 'M' || magic[2] != 'B' || magic[3] != 'L')
                    throw new Exception("Invalid EMBL magic header in " + binPath);

                int vCount = (int)br.ReadUInt32();
                int subCount = (int)br.ReadUInt32();
                matIds = new int[subCount];
                int[] iCounts = new int[subCount];
                for (int s = 0; s < subCount; s++)
                {
                    matIds[s] = (int)br.ReadUInt32();
                    iCounts[s] = (int)br.ReadUInt32();
                }

                verts = new Vector3[vCount];
                norms = new Vector3[vCount];
                uvs = new Vector2[vCount];
                for (int i = 0; i < vCount; i++) verts[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < vCount; i++) norms[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < vCount; i++) uvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());

                subTris = new int[subCount][];
                for (int s = 0; s < subCount; s++)
                {
                    subTris[s] = new int[iCounts[s]];
                    for (int k = 0; k < iCounts[s]; k++)
                        subTris[s][k] = (int)br.ReadUInt32();
                    totalTris += iCounts[s] / 3;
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
            mesh.subMeshCount = subTris.Length;
            for (int s = 0; s < subTris.Length; s++)
                mesh.SetTriangles(subTris[s], s);
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Ember] Built EMBL mesh {assetName}: {verts.Length} verts, {totalTris} tris, {subTris.Length} submeshes.");
            return AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        }

        // ---------------- Zone 3 Validation ----------------

        public static string ValidateZone3()
        {
            if (!File.Exists(Zone3ScenePath))
                return "[Ember] Zone3_Bridges.unity not found — run 'Ember > Build Zone 3 Only (The Broken Bridges)'.";

            EditorSceneManager.OpenScene(Zone3ScenePath, OpenSceneMode.Single);

            var embers = UnityEngine.Object.FindObjectsByType<EmberPickup>(FindObjectsSortMode.None);
            var spirits = UnityEngine.Object.FindObjectsByType<DeadSpirit>(FindObjectsSortMode.None);
            var enemies = UnityEngine.Object.FindObjectsByType<Zone3EnemyAI>(FindObjectsSortMode.None);
            var bridges = UnityEngine.Object.FindObjectsByType<CollapsingPlatform>(FindObjectsSortMode.None);
            var thorns = UnityEngine.Object.FindObjectsByType<ThornBarrier>(FindObjectsSortMode.None);
            var portals = UnityEngine.Object.FindObjectsByType<ExitPortal>(FindObjectsSortMode.None);
            var zm = UnityEngine.Object.FindFirstObjectByType<ZoneManager>();
            var tm = zm != null ? zm.groundTilemap : UnityEngine.Object.FindFirstObjectByType<Tilemap>();
            var colGo = GameObject.Find("GroundColliders");
            var boxes = colGo != null ? colGo.GetComponents<BoxCollider2D>() : Array.Empty<BoxCollider2D>();

            int hands = 0, plants = 0, flies = 0;
            foreach (var e in enemies)
            {
                if (e.Kind == Zone3EnemyKind.HandTrap && e.handArms != null && e.handArms.Length == 12) hands++;
                else if (e.Kind == Zone3EnemyKind.MonsterPlant && e.plantHead != null) plants++;
                else if (e.Kind == Zone3EnemyKind.VampireFly && e.wingLIn != null && e.wingRIn != null) flies++;
            }

            var issues = new List<string>();
            if (tm == null || tm.GetTile(new Vector3Int(4, 2, 0)) == null) issues.Add("Missing ground tile under Player start (4, 2).");
            if (boxes.Length < 10) issues.Add($"Expected >= 10 ground BoxCollider2Ds, found {boxes.Length}.");
            if (embers.Length != 3) issues.Add($"Expected 3 Embers (SRS 4.1), found {embers.Length}.");
            if (spirits.Length != 2) issues.Add($"Expected 2 Dead Spirits (SRS 4.1), found {spirits.Length}.");
            if (hands != 3) issues.Add($"Expected 3 rigged 12-arm Ground Hand Traps, found {hands}.");
            if (plants != 2) issues.Add($"Expected 2 rigged Monster Plants, found {plants}.");
            if (flies != 3) issues.Add($"Expected 3 rigged Vampire Flies, found {flies}.");
            if (bridges.Length < 6) issues.Add($"Expected >= 6 CollapsingPlatforms, found {bridges.Length}.");
            if (thorns.Length < 1) issues.Add("Expected >= 1 ThornBarrier shortcut (SRS 4.4).");
            if (portals.Length != 1) issues.Add($"Expected 1 ExitPortal, found {portals.Length}.");

            string budgetMsg = "ZoneConfig missing";
            if (zm != null && zm.config != null && !zm.config.ValidateBudget(3, out budgetMsg))
                issues.Add("Budget failed: " + budgetMsg);

            var sb = new StringBuilder();
            sb.AppendLine("=== ZONE 3 (THE BROKEN BRIDGES) SRS VALIDATION ===");
            sb.AppendLine($"Embers: {embers.Length} | Dead Spirits: {spirits.Length} | Collapsing Bridges: {bridges.Length} | Thorn Shortcuts: {thorns.Length}");
            sb.AppendLine($"Enemies: {hands} Ground Hand Traps (12-arm) + {plants} Monster Plants + {flies} Vampire Flies = {hands + plants + flies}");
            sb.AppendLine($"Ground BoxCollider2Ds: {boxes.Length} | Exit Portal: {portals.Length}");
            sb.AppendLine($"Budget: {budgetMsg}");
            if (issues.Count == 0)
                sb.AppendLine("ZONE 3 SRS VALIDATION: ALL CHECKS PASSED!");
            else
            {
                sb.AppendLine($"ISSUES ({issues.Count}):");
                foreach (var iss in issues) sb.AppendLine("  - " + iss);
            }
            return sb.ToString();
        }
    }
}
