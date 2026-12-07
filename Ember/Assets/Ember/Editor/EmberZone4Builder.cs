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
    /// Companion partial builder for Zone 4: The Heart Tree — Final Vertical Ascent,
    /// 3-Phase Boss Fight (The Hollow Sovereign), and True Ending (SRS §4.1, §4.5, §4.6, §5.3, FR-OBJ-05).
    ///   - 40 u wide x 46 u tall vertical zig-zag ascent up the ancient colossal Heart Tree (y = 3 -> 32)
    ///   - 1 Base Dead Spirit (-2 Flame), 0 static world Embers (SRS budget: 2 of 3 — PASS!)
    ///   - 4 silent breathing kneeling Obsidian Wardens around the trunk roots (ObsidianWarden.controller)
    ///   - Dynamic Heart Tree Ember assist drops during Boss phases / low Flame (prevents soft-lock!)
    ///   - Towering 4.35x 17-bone Hollow Sovereign boss (HollowSovereign.controller, 11 .anim clips, 10 HP, 3 phases)
    ///   - Heart Tree Altar & single glowing golden-emerald leaf unlocking full-map color restoration ending!
    /// </summary>
    public static partial class EmberProjectBuilder
    {
        const string Zone4ScenePath = SceneDir + "/Zone4_HeartTree.unity";
        const string ArtZone4 = Root + "/Art/Zone4";

        [MenuItem("Ember/Build Zone 4 Only (Heart Tree + Boss)")]
        public static void BuildZone4OnlyMenu()
        {
            EnsureFolders();
            ConfigureLayersAndPhysics();
            AssetDatabase.Refresh();
            var anims = EmberAnimatorBuilder.BuildAllControllers();
            string report = BuildZone4Core(anims, openWhenDone: true);
            EmberAnimatorBuilder.AttachControllersToExistingPrefabs(anims);
            EnsureAllScenesInBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(report);
            EditorUtility.DisplayDialog("Ember Zone 4 Built",
                report + "\n\nZone4_HeartTree.unity is open and ready — press Play!",
                "OK");
        }

        [MenuItem("Ember/Open Zone 4 (Heart Tree)")]
        public static void OpenZone4Menu()
        {
            if (!File.Exists(Zone4ScenePath))
            {
                BuildZone4OnlyMenu();
                return;
            }
            EditorSceneManager.OpenScene(Zone4ScenePath, OpenSceneMode.Single);
        }

        [MenuItem("Ember/Validate Zone 4 SRS Budget & Setup")]
        public static void ValidateZone4Menu()
        {
            string report = ValidateZone4();
            Debug.Log(report);
            EditorUtility.DisplayDialog("Ember Zone 4 Validation", report, "OK");
        }

        static string BuildZone4Core(EmberAnimatorBuilder.AnimatorBundle anims, bool openWhenDone)
        {
            var spiritPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Spirit.prefab");
            var emberPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/EmberPickup.prefab");
            var deadSpiritPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/DeadSpirit.prefab");
            var lanternPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/EmberLantern.prefab");
            var wardenPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/ObsidianWarden.prefab");
            var wolfPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/GreatGreyWolf.prefab");
            var darkOrbPrefabGo = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/DarkOrb.prefab");
            var hiddenPlatPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/HiddenPlatform_Z2.prefab");
            var handTrapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/GroundHandTrap.prefab");
            var plantPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/MonsterPlant.prefab");
            var flyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/VampireFly.prefab");
            var collapsePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/CollapsingBridge_Z3.prefab");

            if (spiritPrefab == null || emberPrefab == null || deadSpiritPrefab == null || lanternPrefab == null ||
                wardenPrefab == null || wolfPrefab == null || darkOrbPrefabGo == null || handTrapPrefab == null ||
                plantPrefab == null || flyPrefab == null || collapsePrefab == null)
            {
                throw new Exception("Shared/Zone 2/Zone 3 prefabs missing — run 'Ember > Rebuild Complete Project (Boot + Zones 1-4)' first.");
            }

            if (anims == null)
                anims = EmberAnimatorBuilder.BuildAllControllers();

            // 1) Import Zone 4 ancient bark tiles, Heart Tree Altar, Single Golden Leaf & Boss Shockwave sprites
            var mid = new Vector2(0.5f, 0.5f);
            var bottomMid = new Vector2(0.5f, 0.0f);
            Sprite sprTop = ImportSprite(ArtTiles + "/z4_tile_top.png", 1.0f, mid, true);
            Sprite sprFill = ImportSprite(ArtTiles + "/z4_tile_fill.png", 1.0f, mid, true);
            Sprite sprBranch = ImportSprite(ArtTiles + "/z4_tile_branch.png", 1.0f, mid, true);
            Sprite sprAltar = ImportSprite(ArtZone4 + "/heart_tree_altar.png", 4.4f, bottomMid, false);
            Sprite sprLeaf = ImportSprite(ArtZone4 + "/golden_leaf.png", 1.25f, mid, false);
            Sprite sprShock = ImportSprite(ArtFX + "/fx_boss_shockwave.png", 1.15f, mid, false);

            Sprite sprDarkOrb = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFX + "/fx_dark_orb.png");
            Sprite sprSoftGlow = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFX + "/fx_soft_glow.png");
            Sprite sprSpark = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFX + "/fx_spark.png");
            Sprite sprSlash = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFX + "/fx_sword_slash.png");
            Sprite sprFreed = AssetDatabase.LoadAssetAtPath<Sprite>(ArtChars + "/freed_spirit.png");
            Sprite sprFog = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFX + "/fog_band.png");
            Sprite sprSkyPano = AssetDatabase.LoadAssetAtPath<Sprite>(ModelsForestZ3Tex + "/z3_sky_panorama.png");
            Sprite sprSkyGrad = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFX + "/sky_gradient.png");

            SaveTileAsset(TileAssetDir + "/Z4_Tile_Top.asset", sprTop);
            SaveTileAsset(TileAssetDir + "/Z4_Tile_Fill.asset", sprFill);
            SaveTileAsset(TileAssetDir + "/Z4_Tile_Branch.asset", sprBranch);

            var worldRestoreMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_WorldColorRestore.mat");
            var unlitMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_UnlitEmissive.mat");
            var partGlowMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_ParticleGlow.mat");
            var partSparkMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_ParticleSpark.mat");
            var partShardMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_ParticleGlassShard.mat");

            // 2) Build custom royal obsidian + molten-gold Boss materials reusing the 17-bone Artorias skinned rig!
            var enemyShader = Shader.Find("Ember/URP2D/HollowEnemy-Lit")
                ?? throw new Exception("Missing shader Ember/URP2D/HollowEnemy-Lit");
            var bossMats = new Material[12];
            var baseMatNames = new[]
            {
                "Knight_ArmsA", "Knight_BodyB", "Knight_BodyC", "Knight_BodyA", "Knight_LegsA",
                "Knight_Head", "Knight_HeadB", "Knight_HelmT", "Knight_LegsB", "Knight_Sword",
                "Wolf_Body", "Wolf_Fur"
            };
            for (int i = 0; i < 12; i++)
            {
                var src = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/Mat_{baseMatNames[i]}.mat");
                Texture mainTex = src != null && src.HasProperty("_MainTex") ? src.GetTexture("_MainTex") : Texture2D.whiteTexture;
                float cutoff = (i == 3 || i == 4) ? 0.42f : 0f;
                bool isSword = (i == 9);
                bossMats[i] = LoadOrCreateMat($"{MatDir}/Mat_Boss_{baseMatNames[i]}.mat", enemyShader, m =>
                {
                    m.SetTexture("_MainTex", mainTex != null ? mainTex : Texture2D.whiteTexture);
                    m.SetColor("_BaseColor", isSword ? new Color(1.22f, 1.05f, 0.92f, 1f) : new Color(0.68f, 0.62f, 0.78f, 1f));
                    m.SetColor("_RimColor", isSword ? new Color(1.00f, 0.78f, 0.34f, 1f) : new Color(0.96f, 0.34f, 0.56f, 1f));
                    m.SetColor("_ChargeColor", new Color(0.95f, 0.24f, 0.54f, 1f));
                    m.SetColor("_StaggerColor", new Color(1.00f, 0.72f, 0.18f, 1f));
                    m.SetFloat("_Cutoff", cutoff);
                    m.SetFloat("_RimStrength", isSword ? 1.25f : 1.12f);
                    m.SetFloat("_SpecStrength", isSword ? 0.42f : 0.34f);
                    m.SetFloat("_AmbientFloor", 0.36f);
                    m.SetFloat("_ClipWorldY", -9999f);
                });
            }

            var bossRig = LoadOrBuildTexturedSkinnedRig(
                ModelsHollow + "/knight_artorias_rig.bytes",
                ModelsHollow + "/Knight_Artorias_Rig.asset",
                "Knight_Artorias_Rig");

            // 3) Create Zone 4 ScriptableObjects & exact SRS §4.6 StoryLines
            var bossCfg = LoadOrCreate<HeartTreeBossConfig>(ConfigDir + "/HeartTreeBossConfig.asset", x =>
            {
                x.bossTitle = "THE HOLLOW SOVEREIGN";
                x.bossSubtitle = "Last Warden of the Heart Tree";
                x.maxHits = 10;
                x.phase2Threshold = 6;
                x.phase3Threshold = 3;
                x.hitsPerStagger = 3;
                x.staggerDuration = 2.6f;
                x.staggerFlameBonus = 2;
                x.walkSpeed = 2.6f;
                x.chargeSpeed = 7.4f;
                x.chargeTelegraphDuration = 0.44f;
                x.leapHeight = 6.2f;
                x.leapDuration = 0.78f;
                x.orbChargeDuration = 0.62f;
                x.orbSpeed = 8.8f;
                x.shockwaveSpeed = 9.2f;
                x.orbFlameDamage = 2;
                x.shockwaveFlameDamage = 2;
                x.contactFlameCost = 1;
                x.contactFreezeDuration = 0.42f;
                x.knockbackVelocity = new Vector2(7.6f, 5.8f);
                x.minRetryFlame = 5;
                x.lowFlameAssistThreshold = 2;
                x.assistCooldown = 5.5f;
                x.maxAliveAssistEmbers = 2;
            });

            var z4Open = LoadOrCreate<StoryLine>(StoryDir + "/Zone4_Opening.asset", x =>
            {
                x.speaker = "Heart Tree";
                x.text = "\"They guard me because they cannot let go. Bring me your light, and they can rest.\"";
                x.voiceClip = LoadClip("voice_heart_tree_zone1_open");
                x.duration = 7.2f;
            });
            var z4Mem1 = LoadOrCreate<StoryLine>(StoryDir + "/Zone4_Memory1.asset", x =>
            {
                x.speaker = "Awakened Spirit";
                x.text = "\"Whatever you have left, it is enough.\"";
                x.voiceClip = LoadClip("voice_dead_spirit_1");
                x.duration = 5.4f;
            });
            var z4Ending = LoadOrCreate<StoryLine>(StoryDir + "/Zone4_Ending.asset", x =>
            {
                x.speaker = "Heart Tree";
                x.text = "\"Thank you, little spark. Now we burn together.\"";
                x.voiceClip = LoadClip("voice_heart_tree_zone1_exit");
                x.duration = 6.4f;
            });
            var bossIntro = LoadOrCreate<StoryLine>(StoryDir + "/Zone4_BossIntro.asset", x =>
            {
                x.speaker = "The Hollow Sovereign";
                x.text = "\"No more embers for the ash... I will guard what remains in cold silence.\"";
                x.voiceClip = LoadClip("voice_dead_spirit_3");
                x.duration = 5.6f;
            });
            var bossP2 = LoadOrCreate<StoryLine>(StoryDir + "/Zone4_BossPhase2.asset", x =>
            {
                x.speaker = "Heart Tree";
                x.text = "\"His grief splits the crown! Leap the shockwaves and shatter orbs with Light Burst [Q].\"";
                x.voiceClip = LoadClip("voice_heart_tree_zone1_open");
                x.duration = 5.4f;
            });
            var bossP3 = LoadOrCreate<StoryLine>(StoryDir + "/Zone4_BossPhase3.asset", x =>
            {
                x.speaker = "The Hollow Sovereign";
                x.text = "\"My glass is cracking... Come, old hound — one last vigil!\"";
                x.voiceClip = LoadClip("voice_dead_spirit_2");
                x.duration = 5.0f;
            });
            var bossDefeat = LoadOrCreate<StoryLine>(StoryDir + "/Zone4_BossDefeat.asset", x =>
            {
                x.speaker = "The Hollow Sovereign";
                x.text = "\"Warm... after so long. Step to the single leaf, little spark.\"";
                x.voiceClip = LoadClip("voice_dead_spirit_1");
                x.duration = 5.8f;
            });

            var z4Cfg = LoadOrCreate<ZoneConfig>(ConfigDir + "/Zone4_HeartTree_Config.asset", x =>
            {
                x.zoneNumber = 4;
                x.zoneTitle = "Zone IV: The Heart Tree";
                x.zoneSubtitle = "The Final Ascent";
                x.sceneName = "Zone4_HeartTree";
                x.nextSceneName = "";
                x.isFinalZone = true;
                x.requiredDeadSpirits = 1;
                x.emberBudget = 0; // Exact SRS §4.1: 0 static world Embers -> 2 of 3 PASS!
                x.activeWardenCount = 6; // Optional climb guardians + final boss vigil
                x.requiredAbilitySpends = 0;
                x.dashUnlockedAtStart = true;
                x.fireballUnlockedAtStart = true;
                x.lightBurstUnlockedAtStart = true;
                x.skyFogColor = new Color(0.055f, 0.048f, 0.095f, 1f);
                x.ambientLightColor = new Color(0.84f, 0.78f, 0.90f, 1f);
                x.ambientLightIntensity = 0.48f;
                x.spiritRestoreRadius = 26f;
                x.musicCrossfadeSeconds = 1.8f;
                x.openingNarration = z4Open;
                x.exitNarration = null; // Ending quote plays at the Heart Tree Altar!
                x.deadSpiritMemories = new[] { z4Mem1 };
                x.randomizeEmberSpawns = false;
                x.randomizeWardenSpawns = false;
            });
            AssetDatabase.SaveAssets();

            // 4) Build Zone 4 Prefabs: ShockwaveOrb, HollowSovereignBoss, HeartTreeAltar
            var shockPrefab = BuildBossShockwaveOrbPrefab(sprShock, sprSoftGlow, sprSpark, unlitMat, partGlowMat);
            var bossPrefab = BuildHollowSovereignBossPrefab(
                bossRig, bossMats, bossCfg, anims.boss,
                darkOrbPrefabGo.GetComponent<DarkOrb>(), shockPrefab.GetComponent<DarkOrb>(),
                emberPrefab, sprDarkOrb, sprSlash, sprFreed, sprSoftGlow,
                unlitMat, partShardMat, partGlowMat, partSparkMat,
                bossIntro, bossP2, bossP3, bossDefeat);
            var altarPrefab = BuildHeartTreeAltarPrefab(sprAltar, sprLeaf, z4Ending, worldRestoreMat, unlitMat, partSparkMat, partGlowMat);
            AssetDatabase.SaveAssets();

            // 5) Build Zone4_HeartTree.unity (52 u wide x 46 u tall spacious vertical climb!)
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Re-load tile assets AFTER NewScene!
            var tileTop = AssetDatabase.LoadAssetAtPath<Tile>(TileAssetDir + "/Z4_Tile_Top.asset");
            var tileFill = AssetDatabase.LoadAssetAtPath<Tile>(TileAssetDir + "/Z4_Tile_Fill.asset");
            var tileBranch = AssetDatabase.LoadAssetAtPath<Tile>(TileAssetDir + "/Z4_Tile_Branch.asset");
            if (tileTop == null || tileFill == null || tileBranch == null)
                throw new Exception("Failed to reload Zone 4 Tile assets after NewScene.");

            var gridGo = new GameObject("Grid", typeof(Grid));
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

            // Separate one-way pass-through collider host so players can freely jump UP through
            // every bark branch without ever bonking their head or snagging a ledge corner!
            var oneWayRoot = new GameObject("OneWayLedgeColliders");
            oneWayRoot.transform.SetParent(gridGo.transform, false);
            oneWayRoot.layer = EmberLayers.SafeLayer(EmberLayers.Ground);
            var oneWayEffector = oneWayRoot.AddComponent<PlatformEffector2D>();
            oneWayEffector.useOneWay = true;
            oneWayEffector.useOneWayGrouping = true;
            oneWayEffector.surfaceArc = 160f;
            oneWayEffector.useSideFriction = false;
            oneWayEffector.useSideBounce = false;
            oneWayEffector.useColliderMask = false;

            int painted = 0;
            int boxes = 0;

            void PaintSolidBase(int xMin, int xMaxInc, int topY)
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

            void PaintBarkLedge(int xMin, int xMaxInc, int topY, float thickness = 0.28f, bool useTopTile = false, bool oneWay = true)
            {
                Tile t = useTopTile ? tileTop : tileBranch;
                for (int x = xMin; x <= xMaxInc; x++)
                {
                    tilemap.SetTile(new Vector3Int(x, topY - 1, 0), t);
                    painted++;
                }
                int w = xMaxInc - xMin + 1;
                var host = oneWay ? oneWayRoot : colRoot;
                var b = host.AddComponent<BoxCollider2D>();
                b.size = new Vector2(w, thickness);
                b.offset = new Vector2(xMin + w * 0.5f, topY - thickness * 0.5f);
                if (oneWay) b.usedByEffector = true;
                boxes++;
            }

            // Outer trunk boundary walls (x = -0.5 and x = 52.5 — spacious 52 u width!)
            foreach (float wx in new[] { -0.5f, 52.5f })
            {
                var wb = colRoot.AddComponent<BoxCollider2D>();
                wb.size = new Vector2(1f, 56f);
                wb.offset = new Vector2(wx, 24f);
                boxes++;
            }

            // Base Clearing (y = 3, x = 0..51)
            PaintSolidBase(0, 51, 3);

            // Sweep 1 (Right -> Left, y = 3 -> 9) — wide 13..16 u one-way branches, 2.0 u open horizontal gaps!
            PaintBarkLedge(32, 35, 4);   // L0: easy +1.0 u starter root step onto L1!
            PaintBarkLedge(36, 48, 5);   // L1 (13 u wide): dy=+1 from L0 / +2 from base
            PaintBarkLedge(21, 33, 7);   // L2 (13 u wide): dy=+2, gap=2.0 u
            PaintBarkLedge(3, 18, 9);    // L3 (16 u wide): dy=+2, gap=2.0 u (Obsidian Warden #1)

            // Sweep 2 (Left -> Right, y = 9 -> 13)
            PaintBarkLedge(21, 33, 11);  // L4 (13 u wide): dy=+2, gap=2.0 u (4 u above L2)
            PaintBarkLedge(36, 49, 13);  // L5 (14 u wide): dy=+2, gap=2.0 u (8 u above L1, Ground Hand Trap)

            // Sweep 3 (Right -> Left, y = 13 -> 17)
            PaintBarkLedge(20, 33, 15);  // L6 (14 u wide): dy=+2, gap=2.0 u (4 u above L4)
            PaintBarkLedge(3, 17, 17);   // L7 (15 u wide): dy=+2, gap=2.0 u (8 u above L3, Monster Plant)

            // Sweep 4 (Left -> Right across wide collapsing branch, y = 17 -> 21)
            PaintBarkLedge(20, 30, 19);  // L8 (11 u wide): dy=+2, gap=2.0 u -> CollapsingBranch_1 @ x=34.5, y=21
            PaintBarkLedge(38, 49, 21);  // L9 (12 u wide): dy=0 from bridge (Vampire Fly #1 sweeps above)

            // Sweep 5 (Right -> Left, y = 21 -> 25)
            PaintBarkLedge(19, 35, 23);  // L10 (17 u wide): dy=+2, gap=2.0 u (Heavy Obsidian Warden #2)
            PaintBarkLedge(3, 16, 25);   // L11 (14 u wide): dy=+2, gap=2.0 u -> CollapsingBranch_2 @ x=20.5, y=27

            // Sweep 6 (Left -> Grand Summit Entrance Balcony -> Boss Arena y = 32!)
            PaintBarkLedge(24, 37, 27);  // L12 (14 u wide): dy=0 from bridge (Vampire Fly #2 sweeps above)
            PaintBarkLedge(11, 21, 29);  // L13 (11 u wide): dy=+2, gap=2.0 u
            PaintBarkLedge(1, 9, 30);    // L14 (9 u WIDE open terrace!): dy=+1, gap=1.0 u, open sky overhead!
            PaintBarkLedge(7, 10, 31);   // L15 (4 u smooth one-way summit step): dy=+1 -> +1 onto Arena!

            // Grand Summit Crown Arena (x = 11..50 => [11, 51], 40 u wide epic boss stage!)
            // Left suspended bridge (x = 11..22) is one-way pass-through so L13..L15 have ZERO low solid ceiling overhead!
            PaintBarkLedge(11, 22, 32, thickness: 0.30f, useTopTile: true, oneWay: true);
            PaintBarkLedge(23, 50, 32, thickness: 0.85f, useTopTile: true, oneWay: false);
            for (int x = 23; x <= 50; x++)
            {
                tilemap.SetTile(new Vector3Int(x, 30, 0), tileFill);
                painted++;
            }
            // Two wide elevated one-way aerial dodge ledges inside Boss Arena (dy = +2.0 u above y = 32!)
            PaintBarkLedge(17, 22, 34);  // Left shockwave dodge perch (6 u wide!)
            PaintBarkLedge(35, 40, 34);  // Right shockwave dodge perch (6 u wide!)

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

            zoneMgr.config = z4Cfg;
            zoneMgr.groundTilemap = tilemap;
            zoneMgr.emberPrefab = emberPrefab;
            zoneMgr.wardenPrefab = wardenPrefab;
            zoneMgr.playIntroDrop = true;
            zoneMgr.introDropHeight = 5.0f;
            zoneMgr.introDropDuration = 1.0f;

            // ---- Player (Flame Princess 11-bone 3D rig with Unity Animator!) ----
            Vector3 playerStart = new Vector3(6.0f, 3.58f, 0f);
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
            cam.orthographicSize = 6.6f; // Wide airy sightlines showing upcoming climb branches clearly!
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 190f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = z4Cfg.skyFogColor;
            camGo.AddComponent<UniversalAdditionalCameraData>();
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(15.5f, 7.2f, CameraZ);

            var follow = camGo.AddComponent<CameraFollow2D>();
            follow.target = playerGo.transform;
            follow.cameraZ = CameraZ;
            follow.offset = new Vector2(0f, 2.5f);
            follow.bounds = new Rect(0f, 0.8f, 52f, 44.5f);

            var globalLight = new GameObject("Global Light 2D").AddComponent<Light2D>();
            globalLight.lightType = Light2D.LightType.Global;
            globalLight.color = z4Cfg.ambientLightColor;
            globalLight.intensity = z4Cfg.ambientLightIntensity;
            ConfigureLightSortingLayers(globalLight);
            zoneMgr.globalLight = globalLight;

            // ---- Monumental 3D Heart Tree Backdrop ----
            BuildZone4Backdrop(sprSkyPano, sprSkyGrad, sprFog, unlitMat, partSparkMat, partGlowMat);

            // ---- Entities ----
            var entities = new GameObject("Zone Entities").transform;

            // 4 Silent Kneeling Wardens around the trunk roots (SRS §4.6 — animated gently via ObsidianWarden.controller!)
            var kneelDefs = new (float x, float scaleX, float z)[]
            {
                (13.5f, -0.96f, 0.35f),
                (17.5f, -1.04f, 0.28f),
                (27.5f,  1.04f, 0.28f),
                (31.5f,  0.96f, 0.35f),
            };
            for (int i = 0; i < kneelDefs.Length; i++)
            {
                var kd = kneelDefs[i];
                var kw = UnityEngine.Object.Instantiate(wardenPrefab, entities);
                kw.name = $"KneelingWarden_Vigil_{i + 1}";
                kw.transform.position = new Vector3(kd.x, 3.0f, kd.z);
                // Strip active combat components so kneeling vigil Wardens are peaceful environmental statues
                var wAi = kw.GetComponent<WardenAI>();
                Transform visTf = wAi != null ? wAi.visualRoot : kw.transform.Find("Visual");
                if (wAi != null) UnityEngine.Object.DestroyImmediate(wAi);
                var wCol = kw.GetComponent<Collider2D>();
                if (wCol != null) UnityEngine.Object.DestroyImmediate(wCol);
                var wRb = kw.GetComponent<Rigidbody2D>();
                if (wRb != null) UnityEngine.Object.DestroyImmediate(wRb);
                var wAud = kw.GetComponent<AudioSource>();
                if (wAud != null) UnityEngine.Object.DestroyImmediate(wAud);
                if (visTf != null)
                {
                    visTf.localScale = new Vector3(kd.scaleX, 0.94f, 1f);
                    visTf.localPosition = new Vector3(0f, -0.28f, 0f);
                    var anim = EmberAnimatorBuilder.BindAnimator(visTf.gameObject, anims.warden);
                    var statue = kw.AddComponent<KneelingWardenStatue>();
                    statue.unityAnimator = anim;
                }
            }

            // 1 Base Dead Spirit (exact SRS §4.1 count = 1, 0 static Embers -> budget 2 of 3 PASS!)
            var dsGo = (GameObject)PrefabUtility.InstantiatePrefab(deadSpiritPrefab, entities);
            dsGo.name = "DeadSpirit_BaseHeart";
            dsGo.transform.position = new Vector3(22.5f, 3.0f, 0f);
            var dsComp = dsGo.GetComponent<DeadSpirit>();
            dsComp.memoryLine = z4Mem1;
            dsComp.unlocksFireball = false;

            // 6 Ceremonial Ember Lanterns guiding the eye all the way up to the summit crown
            Vector2[] lanternCoords =
            {
                new Vector2(9.5f, 3.0f),
                new Vector2(27.0f, 7.0f),
                new Vector2(26.5f, 15.0f),
                new Vector2(8.5f, 25.0f),
                new Vector2(13.2f, 32.0f),  // Summit arena entrance beacon!
                new Vector2(42.2f, 32.0f),  // Heart Tree altar beacon!
            };
            for (int i = 0; i < lanternCoords.Length; i++)
            {
                var lg = (GameObject)PrefabUtility.InstantiatePrefab(lanternPrefab, entities);
                lg.name = $"EmberLantern_{i + 1}";
                lg.transform.position = new Vector3(lanternCoords[i].x, lanternCoords[i].y, 0.05f);
            }

            void MakeInstanceOneWay(GameObject platGo)
            {
                var eff = platGo.GetComponent<PlatformEffector2D>();
                if (eff == null) eff = platGo.AddComponent<PlatformEffector2D>();
                eff.useOneWay = true;
                eff.surfaceArc = 160f;
                eff.useSideFriction = false;
                eff.useSideBounce = false;
                eff.useColliderMask = false;
                foreach (var c2 in platGo.GetComponents<Collider2D>())
                    if (!c2.isTrigger) c2.usedByEffector = true;
            }

            // 2 Wide One-Way Collapsing Ancient Branch Bridges on the ascent (~4.6 u wide!)
            Vector2[] collapseCoords =
            {
                new Vector2(34.5f, 20.80f), // Links L8 [20..31] (y=19) -> L9 [38..50] (y=21)
                new Vector2(20.5f, 26.80f), // Links L11 [3..17] (y=25) -> L12 [24..38] (y=27)
            };
            for (int i = 0; i < collapseCoords.Length; i++)
            {
                var cg = (GameObject)PrefabUtility.InstantiatePrefab(collapsePrefab, entities);
                cg.name = $"CollapsingBranch_{i + 1}";
                cg.transform.position = new Vector3(collapseCoords[i].x, collapseCoords[i].y, -0.05f);
                cg.transform.localScale = new Vector3(1.45f, 1.0f, 1f);
                MakeInstanceOneWay(cg);
            }

            // 2 Wide Optional Light-Burst [Q] Shortcut Rune Ledges (one-way pass-through!)
            if (hiddenPlatPrefab != null)
            {
                Vector2[] hiddenCoords =
                {
                    new Vector2(42.0f, 22.80f), // Shortcut perch beside Heavy Warden on L10
                    new Vector2(12.5f, 26.80f), // Shortcut bypassing CollapsingBranch_2 straight to L13!
                };
                for (int i = 0; i < hiddenCoords.Length; i++)
                {
                    var hg = (GameObject)PrefabUtility.InstantiatePrefab(hiddenPlatPrefab, entities);
                    hg.name = $"LightBurstShortcut_{i + 1}";
                    hg.transform.position = new Vector3(hiddenCoords[i].x, hiddenCoords[i].y, -0.05f);
                    hg.transform.localScale = new Vector3(1.35f, 1.0f, 1f);
                    MakeInstanceOneWay(hg);
                }
            }

            // ---- Optional Climb Guardians (killing any grants +3 / +4 Flame!) ----
            var w1 = (GameObject)PrefabUtility.InstantiatePrefab(wardenPrefab, entities);
            w1.name = "ObsidianWarden_Climb1";
            w1.transform.position = new Vector3(11.0f, 9.0f, -0.25f);
            var w1Ai = w1.GetComponent<WardenAI>();
            w1Ai.minX = 5.5f; w1Ai.maxX = 16.0f; w1Ai.isHeavyVariant = false;

            var w2 = (GameObject)PrefabUtility.InstantiatePrefab(wardenPrefab, entities);
            w2.name = "ObsidianWarden_HeavyClimb2";
            w2.transform.position = new Vector3(27.5f, 23.0f, -0.25f);
            var w2Ai = w2.GetComponent<WardenAI>();
            w2Ai.minX = 21.5f; w2Ai.maxX = 33.2f; w2Ai.isHeavyVariant = true; // 3-hit SRS FR-EN-06 heavy variant!

            var htClimb = (GameObject)PrefabUtility.InstantiatePrefab(handTrapPrefab, entities);
            htClimb.name = "GroundHandTrap_Climb";
            htClimb.transform.position = new Vector3(42.5f, 13.0f, -0.35f);

            var plClimb = (GameObject)PrefabUtility.InstantiatePrefab(plantPrefab, entities);
            plClimb.name = "MonsterPlant_Climb";
            plClimb.transform.position = new Vector3(9.5f, 17.0f, -0.35f);

            var f1 = (GameObject)PrefabUtility.InstantiatePrefab(flyPrefab, entities);
            f1.name = "VampireFly_Climb1";
            f1.transform.position = new Vector3(31.0f, 23.4f, -0.40f);
            var f1Ai = f1.GetComponent<Zone3EnemyAI>();
            f1Ai.minX = 20.0f; f1Ai.maxX = 44.0f;

            var f2 = (GameObject)PrefabUtility.InstantiatePrefab(flyPrefab, entities);
            f2.name = "VampireFly_Climb2";
            f2.transform.position = new Vector3(26.0f, 29.8f, -0.40f);
            var f2Ai = f2.GetComponent<Zone3EnemyAI>();
            f2Ai.minX = 14.0f; f2Ai.maxX = 38.0f;

            // ---- Summit Crown Boss Arena Entities (40 u wide: x = 11..51!) ----
            // Left & Right spectral boss barriers (inactive until Boss Fight begins!)
            var barriers = new GameObject[2];
            float[] barrierXs = { 10.8f, 50.85f };
            for (int i = 0; i < 2; i++)
            {
                var bg = new GameObject($"BossSpectralBarrier_{(i == 0 ? "Left" : "Right")}");
                bg.transform.SetParent(entities, false);
                bg.layer = EmberLayers.SafeLayer(EmberLayers.Ground);
                bg.transform.position = new Vector3(barrierXs[i], 37.0f, -0.2f);
                var bc = bg.AddComponent<BoxCollider2D>();
                bc.size = new Vector2(0.55f, 11.0f);
                var bsr = bg.AddComponent<SpriteRenderer>();
                bsr.sprite = sprSoftGlow;
                if (unlitMat != null) bsr.sharedMaterial = unlitMat;
                bsr.color = new Color(0.86f, 0.34f, 0.62f, 0.42f);
                bsr.transform.localScale = new Vector3(0.45f, 9.5f, 1f);
                bsr.sortingLayerName = EmberLayers.SortFX;
                bsr.sortingOrder = 14;
                bg.SetActive(false);
                barriers[i] = bg;
            }

            // Phase II Arena Hand Traps (dormant until Hollow Sovereign hits Phase II!)
            var arenaTraps = new Zone3EnemyAI[2];
            float[] trapXs = { 22.5f, 38.5f };
            for (int i = 0; i < 2; i++)
            {
                var tg = (GameObject)PrefabUtility.InstantiatePrefab(handTrapPrefab, entities);
                tg.name = $"BossArena_HandTrap_{i + 1}";
                tg.transform.position = new Vector3(trapXs[i], 32.0f, -0.35f);
                arenaTraps[i] = tg.GetComponent<Zone3EnemyAI>();
                tg.SetActive(false);
            }

            // Phase III Summoned Great Grey Wolf (dormant until Hollow Sovereign hits Phase III!)
            var wolfGo = (GameObject)PrefabUtility.InstantiatePrefab(wolfPrefab, entities);
            wolfGo.name = "BossArena_SpectralWolf";
            wolfGo.transform.position = new Vector3(27.0f, 32.0f, -0.35f);
            var wolfAi = wolfGo.GetComponent<HollowEnemyAI>();
            wolfAi.minX = 13.5f;
            wolfAi.maxX = 47.5f;
            wolfGo.SetActive(false);

            // Heart Tree Altar & Single Colored Leaf (unlocked after Boss defeat!)
            var altarGo = (GameObject)PrefabUtility.InstantiatePrefab(altarPrefab, entities);
            altarGo.name = "HeartTreeAltar_Summit";
            altarGo.transform.position = new Vector3(45.8f, 32.0f, 0.08f);
            var altarComp = altarGo.GetComponent<HeartTreeAltar>();

            // Final Boss: The Hollow Sovereign (kneeling quietly at center-right of crown until player arrives!)
            var bossGo = (GameObject)PrefabUtility.InstantiatePrefab(bossPrefab, entities);
            bossGo.name = "HollowSovereignBoss";
            bossGo.transform.position = new Vector3(32.5f, 32.0f, -0.42f);
            var bossAi = bossGo.GetComponent<HeartTreeBossAI>();
            bossAi.arenaFloorY = 32f;
            bossAi.arenaMinX = 13.0f;
            bossAi.arenaMaxX = 47.8f;
            bossAi.triggerMinX = 15.5f;
            bossAi.triggerMinY = 31.2f;
            bossAi.summitCheckpointPos = new Vector3(13.8f, 32.58f, 0f);
            bossAi.arenaBarriers = barriers;
            bossAi.heartTreeAltar = altarComp;
            bossAi.arenaHandTraps = arenaTraps;
            bossAi.summonedWolf = wolfAi;
            bossAi.emberDropPositions = new[]
            {
                new Vector3(20.0f, 34.72f, -0.15f),
                new Vector3(38.0f, 34.72f, -0.15f),
                new Vector3(15.6f, 32.85f, -0.15f),
            };

            // ---- Subtle Story / Mechanical Whisper Hints ----
            var hintsRoot = new GameObject("Zone4 Hints").transform;
            var hintDefs = new (float x, float y, string text)[]
            {
                (7.5f,  4.2f, "Zone IV: The Heart Tree  ·  No embers lie along this trunk. Dispelling guardians restores +3 Flame."),
                (22.5f, 4.4f, "The final dormant Spirit waits between the kneeling Wardens. Hold [E] to give a Spark (-2 Flame)."),
                (38.0f, 6.2f, "Hold [Space] to leap smoothly up through the ancient bark branches toward the single colored leaf."),
                (26.0f, 20.2f,"Cracked branch ahead — keep moving across! Light Burst [Q] reveals hidden shortcut runes nearby."),
                (5.5f,  31.2f,"Summit Crown ahead — step right to face The Hollow Sovereign. Checkpoint saves automatically!"),
            };
            for (int i = 0; i < hintDefs.Length; i++)
            {
                var hd = hintDefs[i];
                var hgo = new GameObject($"Hint_Z4_{i + 1}");
                hgo.transform.SetParent(hintsRoot, false);
                hgo.transform.position = new Vector3(hd.x, hd.y, 0f);
                hgo.layer = EmberLayers.SafeLayer(EmberLayers.Interactable);
                var hc = hgo.AddComponent<BoxCollider2D>();
                hc.isTrigger = true;
                hc.size = new Vector2(4.2f, 2.6f);
                var st = hgo.AddComponent<StoryTrigger>();
                st.fallbackHintText = hd.text;
                st.fallbackDuration = 6.5f;
            }

            EditorSceneManager.SaveScene(scene, Zone4ScenePath);
            string report = ValidateZone4();
            if (!openWhenDone)
                EditorSceneManager.OpenScene(Zone1ScenePath, OpenSceneMode.Single);
            return report;
        }

        static void BuildZone4Backdrop(
            Sprite skyPano, Sprite skyGrad, Sprite fogSprite,
            Material unlitMat, Material partSparkMat, Material partGlowMat)
        {
            var bgRoot = new GameObject("HeartTree_3D_Backdrop").transform;

            // Towering twilight aurora sky spanning the full 46 u vertical ascent
            Sprite skySpr = skyPano != null ? skyPano : skyGrad;
            if (skySpr != null)
            {
                var skyGo = new GameObject("SkyPanorama_Z4");
                skyGo.transform.SetParent(bgRoot, false);
                skyGo.transform.position = new Vector3(26f, 24f, 82f);
                skyGo.transform.localScale = new Vector3(7.6f, 5.4f, 1f);
                var ssr = skyGo.AddComponent<SpriteRenderer>();
                ssr.sprite = skySpr;
                if (unlitMat != null) ssr.sharedMaterial = unlitMat;
                ssr.color = new Color(0.76f, 0.72f, 0.90f, 1f);
                ssr.sortingLayerName = EmberLayers.SortBgFar;
                ssr.sortingOrder = -120;
            }

            // Far distant snow-capped valley peaks below the trunk (from landscape_forest__mountains.glb!)
            var z3Mesh = AssetDatabase.LoadAssetAtPath<Mesh>(ModelsForestZ3 + "/ForestZone3_Landscape.asset");
            if (z3Mesh != null)
            {
                var envMats = new Material[9];
                for (int i = 0; i < 9; i++)
                    envMats[i] = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/Mat_ForestZone3_{i}.mat");
                var valley = new GameObject("DistantValleyPeaks_3D");
                valley.transform.SetParent(bgRoot, false);
                valley.transform.position = new Vector3(26f, -2.5f, 44f);
                valley.transform.rotation = Quaternion.Euler(0f, 12f, 0f);
                valley.transform.localScale = new Vector3(1.38f, 1.08f, 1.0f);
                valley.AddComponent<MeshFilter>().sharedMesh = z3Mesh;
                var mr = valley.AddComponent<MeshRenderer>();
                mr.sharedMaterials = envMats;
                mr.sortingLayerName = EmberLayers.SortBgFar;
                mr.sortingOrder = -75;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            // Fiery lit ancient Heart Tree trunk & soaring canopy arches (reusing forest_lighting_wip.glb!)
            var z2Mesh = AssetDatabase.LoadAssetAtPath<Mesh>(ModelsForestZ2 + "/ForestZone2_Mesh.asset");
            var z2Base = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_ForestZone2_Base.mat");
            var z2Vfx = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_ForestZone2_VFX.mat");
            if (z2Mesh != null && z2Base != null)
            {
                var shared = z2Mesh.subMeshCount >= 2 && z2Vfx != null
                    ? new[] { z2Base, z2Vfx }
                    : new[] { z2Base };

                // Stack 3 monumental vertical trunk segments rising cleanly to the Summit Crown (y = 0 -> 40)
                float[] tierYs = { 2.5f, 15.5f, 29.0f };
                for (int i = 0; i < tierYs.Length; i++)
                {
                    var tier = new GameObject($"HeartTreeCanopyTier_{i + 1}");
                    tier.transform.SetParent(bgRoot, false);
                    tier.transform.position = new Vector3(26f + (i % 2 == 0 ? -2.0f : 2.0f), tierYs[i], 22f + i * 2f);
                    tier.transform.rotation = Quaternion.Euler(0f, i * 38f, 0f);
                    tier.transform.localScale = new Vector3(2.85f + i * 0.20f, 1.65f, 1.6f);
                    tier.AddComponent<MeshFilter>().sharedMesh = z2Mesh;
                    var mr = tier.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = shared;
                    mr.sortingLayerName = EmberLayers.SortBgMid;
                    mr.sortingOrder = -35 + i * 3;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                }
            }

            // Central colossal dark-bark spine silhouettes framing the climb so it reads unmistakably as one gigantic tree!
            var treeObj = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsForest + "/forest_trees.obj");
            var barkMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Forest/Mat_Forest_Wood_tree_001.mat");
            var pineMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Forest/Mat_Forest_Green_Elka.mat");
            if (treeObj != null && barkMat != null)
            {
                var mfSrc = treeObj.GetComponentInChildren<MeshFilter>();
                if (mfSrc != null && mfSrc.sharedMesh != null)
                {
                    int smCount = Mathf.Max(1, mfSrc.sharedMesh.subMeshCount);
                    var subMats = new Material[smCount];
                    for (int s = 0; s < smCount; s++)
                        subMats[s] = (s == 0 || pineMat == null) ? barkMat : pineMat;

                    for (int i = 0; i < 4; i++)
                    {
                        var col = new GameObject($"HeartTrunkPillar_{i + 1}");
                        col.transform.SetParent(bgRoot, false);
                        col.transform.position = new Vector3(13f + i * 8.5f, 1.5f, 13.5f + (i % 2) * 3.5f);
                        col.transform.localScale = new Vector3(2.6f, 5.2f, 1.8f);
                        col.AddComponent<MeshFilter>().sharedMesh = mfSrc.sharedMesh;
                        var mr = col.AddComponent<MeshRenderer>();
                        mr.sharedMaterials = subMats;
                        mr.sortingLayerName = EmberLayers.SortBgNear;
                        mr.sortingOrder = -15;
                        mr.shadowCastingMode = ShadowCastingMode.Off;
                        mr.receiveShadows = false;
                    }
                }
            }

            // Drifting twilight mist ribbons along the ascent tiers
            if (fogSprite != null)
            {
                float[] fogYs = { 4.2f, 14.5f, 24.5f, 33.0f };
                for (int i = 0; i < fogYs.Length; i++)
                {
                    var fg = new GameObject($"HeartMist_{i + 1}");
                    fg.transform.SetParent(bgRoot, false);
                    fg.transform.position = new Vector3(26f, fogYs[i], -2.2f);
                    fg.transform.localScale = new Vector3(4.0f, 0.72f, 1f);
                    var sr = fg.AddComponent<SpriteRenderer>();
                    sr.sprite = fogSprite;
                    if (unlitMat != null) sr.sharedMaterial = unlitMat;
                    sr.color = i == 3
                        ? new Color(1.0f, 0.86f, 0.62f, 0.16f)
                        : new Color(0.68f, 0.66f, 0.88f, 0.17f);
                    sr.sortingLayerName = EmberLayers.SortForeground;
                    sr.sortingOrder = 2;
                    var drift = fg.AddComponent<AmbientFogDrift>();
                    drift.driftSpeed = (i % 2 == 0 ? 0.38f : -0.32f);
                    drift.wrapMinX = -6f;
                    drift.wrapMaxX = 58f;
                }
            }

            // Rising golden ash / memory spores ascending the entire trunk height
            if (partSparkMat != null)
            {
                var spores = AddSimpleParticles(bgRoot.gameObject, "HeartTreeGoldenSpores", partSparkMat,
                    new Color(1.0f, 0.84f, 0.42f, 0.72f), 22f, 3.5f, 7.0f, 0.06f, 0.16f, 0.25f, 0.85f,
                    EmberLayers.SortFX, 3, worldSpace: true, grav: -0.14f);
                spores.transform.position = new Vector3(26f, 18f, -1.2f);
                var sh = spores.shape;
                sh.shapeType = ParticleSystemShapeType.Box;
                sh.scale = new Vector3(50f, 36f, 2f);
            }

            // Soft golden-emerald crown glow bathing the Summit Arena sky
            var crownLightGo = new GameObject("SummitCrownGlow");
            crownLightGo.transform.SetParent(bgRoot, false);
            crownLightGo.transform.position = new Vector3(45.8f, 36.2f, 0f);
            var cl = crownLightGo.AddComponent<Light2D>();
            cl.lightType = Light2D.LightType.Point;
            cl.color = new Color(1.0f, 0.90f, 0.52f, 1f);
            cl.intensity = 1.65f;
            cl.pointLightInnerRadius = 2.0f;
            cl.pointLightOuterRadius = 15.0f;
            ConfigureLightSortingLayers(cl);
        }

        // ---------------- Zone 4 Prefab Builders ----------------

        static GameObject BuildBossShockwaveOrbPrefab(
            Sprite shockSprite, Sprite softGlow, Sprite sparkSprite,
            Material unlitMat, Material partGlowMat)
        {
            var go = new GameObject("ShockwaveOrb");
            go.layer = EmberLayers.SafeLayer(EmberLayers.Hazard);

            var auraGo = new GameObject("OuterGlow");
            auraGo.transform.SetParent(go.transform, false);
            auraGo.transform.localScale = new Vector3(1.55f, 0.92f, 1f);
            var auraSr = auraGo.AddComponent<SpriteRenderer>();
            auraSr.sprite = softGlow != null ? softGlow : shockSprite;
            if (unlitMat != null) auraSr.sharedMaterial = unlitMat;
            auraSr.color = new Color(1.0f, 0.42f, 0.16f, 0.65f);
            auraSr.sortingLayerName = EmberLayers.SortFX;
            auraSr.sortingOrder = 16;

            var coreGo = new GameObject("ShockCore");
            coreGo.transform.SetParent(go.transform, false);
            coreGo.transform.localScale = new Vector3(1.30f, 0.85f, 1f);
            var coreSr = coreGo.AddComponent<SpriteRenderer>();
            coreSr.sprite = shockSprite;
            if (unlitMat != null) coreSr.sharedMaterial = unlitMat;
            coreSr.sortingLayerName = EmberLayers.SortFX;
            coreSr.sortingOrder = 18;

            var l2d = go.AddComponent<Light2D>();
            l2d.lightType = Light2D.LightType.Point;
            l2d.color = new Color(1.0f, 0.50f, 0.22f, 1f);
            l2d.intensity = 1.9f;
            l2d.pointLightInnerRadius = 0.25f;
            l2d.pointLightOuterRadius = 2.6f;
            ConfigureLightSortingLayers(l2d);

            var trail = AddSimpleParticles(go, "ShockTrail", partGlowMat, new Color(1.0f, 0.45f, 0.18f, 0.85f),
                36f, 0.18f, 0.42f, 0.14f, 0.36f, 0.3f, 1.2f, EmberLayers.SortFX, 15, worldSpace: true, grav: -0.08f);

            var orb = go.AddComponent<DarkOrb>();
            orb.orbRenderer = coreSr;
            orb.outerAuraRenderer = auraSr;
            orb.darkLight = l2d;
            orb.trailParticles = trail;
            orb.sparkSprite = sparkSprite;
            orb.hitRadius = 0.40f;
            return SavePrefab(go, "ShockwaveOrb");
        }

        static GameObject BuildHollowSovereignBossPrefab(
            TexturedRigData rig, Material[] bossMats, HeartTreeBossConfig cfg, RuntimeAnimatorController bossCtrl,
            DarkOrb darkOrbPrefab, DarkOrb shockwavePrefab, GameObject emberPrefab,
            Sprite orbSprite, Sprite slashSprite, Sprite freedSprite, Sprite softGlow,
            Material unlitMat, Material shardMat, Material glowMat, Material sparkMat,
            StoryLine intro, StoryLine p2, StoryLine p3, StoryLine defeat)
        {
            var go = new GameObject("HollowSovereignBoss");
            go.layer = EmberLayers.SafeLayer(EmberLayers.Enemy);

            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(1.55f, 3.65f);
            col.offset = new Vector2(0f, 1.82f);

            var yaw = new GameObject("YawRoot");
            yaw.transform.SetParent(go.transform, false);
            yaw.transform.localScale = Vector3.one * 4.35f; // Monumental Final Boss towering over Flame Princess!

            var bones = InstantiateRigHierarchy(yaw.transform, rig, bossMats, out var smr, sortingOrder: 10);
            var anim = EmberAnimatorBuilder.BindAnimator(yaw, bossCtrl);

            // Grounded contact shadow beneath the Sovereign's boots
            if (softGlow != null)
            {
                var shGo = new GameObject("BossShadow");
                shGo.transform.SetParent(go.transform, false);
                shGo.transform.localPosition = new Vector3(0f, 0.05f, 0.05f);
                shGo.transform.localScale = new Vector3(2.85f, 0.42f, 1f);
                var shSr = shGo.AddComponent<SpriteRenderer>();
                shSr.sprite = softGlow;
                if (unlitMat != null) shSr.sharedMaterial = unlitMat;
                shSr.color = new Color(0.02f, 0.015f, 0.04f, 0.68f);
                shSr.sortingLayerName = EmberLayers.SortGround;
                shSr.sortingOrder = 5;
            }

            var ai = go.AddComponent<HeartTreeBossAI>();
            ai.config = cfg;
            ai.bossIntroLine = intro;
            ai.bossPhase2Line = p2;
            ai.bossPhase3Line = p3;
            ai.bossDefeatLine = defeat;
            ai.unityAnimator = anim;
            ai.yawRoot = yaw.transform;
            ai.skinnedMesh = smr;
            ai.darkOrbPrefab = darkOrbPrefab;
            ai.shockwaveOrbPrefab = shockwavePrefab;
            ai.emberPickupPrefab = emberPrefab;

            // Left forearm DarkOrb charging vortex
            Transform armLFore = bones.Length > 8 ? bones[8] : yaw.transform;
            var handOrbGo = new GameObject("HandDarkOrbCharge");
            handOrbGo.transform.SetParent(armLFore, false);
            handOrbGo.transform.localPosition = new Vector3(0.20f, 0f, -0.05f);
            var hSr = handOrbGo.AddComponent<SpriteRenderer>();
            hSr.sprite = orbSprite;
            if (unlitMat != null) hSr.sharedMaterial = unlitMat;
            hSr.sortingLayerName = EmberLayers.SortFX;
            hSr.sortingOrder = 20;
            hSr.enabled = false;
            ai.orbSpawnPoint = handOrbGo.transform;
            ai.handOrbChargeRenderer = hSr;

            var hLight = handOrbGo.AddComponent<Light2D>();
            hLight.lightType = Light2D.LightType.Point;
            hLight.color = new Color(0.88f, 0.24f, 0.68f, 1f);
            hLight.intensity = 0f;
            hLight.pointLightOuterRadius = 2.8f;
            hLight.enabled = false;
            ConfigureLightSortingLayers(hLight);
            ai.handOrbLight = hLight;

            // Boss aura light (shifts violet -> crimson -> volcanic amber across Phases I/II/III!)
            var auraLightGo = new GameObject("BossAuraLight");
            auraLightGo.transform.SetParent(go.transform, false);
            auraLightGo.transform.localPosition = new Vector3(0f, 2.2f, -0.2f);
            var auraLight = auraLightGo.AddComponent<Light2D>();
            auraLight.lightType = Light2D.LightType.Point;
            auraLight.color = new Color(0.55f, 0.36f, 0.92f, 1f);
            auraLight.intensity = 0.8f;
            auraLight.pointLightInnerRadius = 0.8f;
            auraLight.pointLightOuterRadius = 6.8f;
            ConfigureLightSortingLayers(auraLight);
            ai.bossAuraLight = auraLight;

            if (slashSprite != null)
            {
                var slGo = new GameObject("SlashArc");
                slGo.transform.SetParent(go.transform, false);
                slGo.transform.localPosition = new Vector3(0f, 1.85f, -0.5f);
                var slSr = slGo.AddComponent<SpriteRenderer>();
                slSr.sprite = slashSprite;
                if (unlitMat != null) slSr.sharedMaterial = unlitMat;
                slSr.sortingLayerName = EmberLayers.SortFX;
                slSr.sortingOrder = 18;
                slSr.enabled = false;
                ai.slashArcRenderer = slSr;
            }

            if (freedSprite != null)
            {
                var fsGo = new GameObject("FreedSpiritWisp");
                fsGo.transform.SetParent(go.transform, false);
                fsGo.transform.localPosition = new Vector3(0f, 2.2f, -0.45f);
                fsGo.transform.localScale = Vector3.one * 2.15f;
                var fsSr = fsGo.AddComponent<SpriteRenderer>();
                fsSr.sprite = freedSprite;
                if (unlitMat != null) fsSr.sharedMaterial = unlitMat;
                fsSr.sortingLayerName = EmberLayers.SortFX;
                fsSr.sortingOrder = 21;
                fsGo.SetActive(false);
                ai.freedSpiritRenderer = fsSr;
            }

            var shatter = AddSimpleParticles(go, "ShatterShards", shardMat, new Color(1.0f, 0.78f, 0.42f, 0.96f),
                0f, 0.6f, 1.35f, 0.12f, 0.30f, 2.8f, 7.6f, EmberLayers.SortFX, 16, worldSpace: true, grav: 0.7f);
            shatter.transform.localPosition = new Vector3(0f, 2.0f, -0.2f);
            ai.shatterParticles = shatter;

            var dust = AddSimpleParticles(go, "SlamDust", glowMat, new Color(0.55f, 0.46f, 0.52f, 0.65f),
                0f, 0.35f, 0.75f, 0.22f, 0.56f, 0.8f, 3.6f, EmberLayers.SortFX, 7, worldSpace: true, grav: -0.05f);
            dust.transform.localPosition = new Vector3(0f, 0.14f, -0.1f);
            ai.dustParticles = dust;

            var sparks = AddSimpleParticles(go, "AbyssSparks", sparkMat, new Color(1.0f, 0.42f, 0.66f, 0.96f),
                0f, 0.3f, 0.72f, 0.08f, 0.22f, 2.2f, 6.2f, EmberLayers.SortFX, 19, worldSpace: true, grav: 0.08f);
            sparks.transform.localPosition = new Vector3(0f, 2.0f, -0.3f);
            ai.abyssSparks = sparks;

            var hum = go.AddComponent<AudioSource>();
            hum.playOnAwake = false;
            hum.maxDistance = 24f;
            hum.rolloffMode = AudioRolloffMode.Linear;
            ai.humSource = hum;

            return SavePrefab(go, "HollowSovereignBoss");
        }

        static GameObject BuildHeartTreeAltarPrefab(
            Sprite altarSprite, Sprite leafSprite, StoryLine endingLine,
            Material worldRestoreMat, Material unlitMat, Material sparkMat, Material glowMat)
        {
            var go = new GameObject("HeartTreeAltar");
            go.layer = EmberLayers.SafeLayer(EmberLayers.Interactable);

            var col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 1.6f;
            col.offset = new Vector2(0f, 1.2f);

            var body = new GameObject("AltarArch");
            body.transform.SetParent(go.transform, false);
            var sr = body.AddComponent<SpriteRenderer>();
            sr.sprite = altarSprite;
            sr.sharedMaterial = worldRestoreMat != null ? worldRestoreMat : unlitMat;
            sr.sortingLayerName = EmberLayers.SortInteractables;
            sr.sortingOrder = 2;

            // SRS §4.6: The SINGLE colored golden-emerald leaf at the top of the Heart Tree (always vibrant unlit!)
            var leafGo = new GameObject("SingleGoldenLeaf");
            leafGo.transform.SetParent(go.transform, false);
            leafGo.transform.localPosition = new Vector3(0f, 4.15f, -0.25f);
            var lsr = leafGo.AddComponent<SpriteRenderer>();
            lsr.sprite = leafSprite;
            if (unlitMat != null) lsr.sharedMaterial = unlitMat;
            lsr.sortingLayerName = EmberLayers.SortFX;
            lsr.sortingOrder = 14;

            var leafLight = leafGo.AddComponent<Light2D>();
            leafLight.lightType = Light2D.LightType.Point;
            leafLight.color = new Color(0.96f, 0.96f, 0.46f, 1f);
            leafLight.intensity = 1.1f;
            leafLight.pointLightInnerRadius = 0.35f;
            leafLight.pointLightOuterRadius = 4.2f;
            ConfigureLightSortingLayers(leafLight);

            var altarLightGo = new GameObject("AltarLight2D");
            altarLightGo.transform.SetParent(go.transform, false);
            altarLightGo.transform.localPosition = new Vector3(0f, 1.85f, -0.2f);
            var aLight = altarLightGo.AddComponent<Light2D>();
            aLight.lightType = Light2D.LightType.Point;
            aLight.color = new Color(0.55f, 0.62f, 0.78f, 1f);
            aLight.intensity = 0.45f;
            aLight.pointLightInnerRadius = 0.6f;
            aLight.pointLightOuterRadius = 3.5f;
            ConfigureLightSortingLayers(aLight);

            var burst = AddSimpleParticles(go, "GoldenEndingBurst", sparkMat, new Color(1.0f, 0.92f, 0.44f, 1f),
                0f, 0.9f, 2.4f, 0.10f, 0.28f, 1.8f, 7.2f, EmberLayers.SortFX, 20, worldSpace: true, grav: -0.32f);
            burst.transform.localPosition = new Vector3(0f, 2.6f, -0.3f);

            var ambient = AddSimpleParticles(go, "AltarAmbientSpores", glowMat, new Color(0.75f, 0.98f, 0.62f, 0.65f),
                6f, 1.6f, 3.2f, 0.06f, 0.16f, 0.2f, 0.75f, EmberLayers.SortFX, 12, worldSpace: true, grav: -0.18f);
            ambient.transform.localPosition = new Vector3(0f, 2.2f, -0.2f);

            var ringGo = new GameObject("PromptRing");
            ringGo.transform.SetParent(go.transform, false);
            ringGo.transform.localPosition = new Vector3(0f, 3.25f, -0.55f);
            var ring = ringGo.AddComponent<DiegeticProgressRing>();

            var altar = go.AddComponent<HeartTreeAltar>();
            altar.endingNarration = endingLine;
            altar.altarRenderer = sr;
            altar.goldenLeafRenderer = lsr;
            altar.altarLight = aLight;
            altar.leafLight = leafLight;
            altar.goldenBurstParticles = burst;
            altar.ambientSpores = ambient;
            altar.progressRing = ring;

            return SavePrefab(go, "HeartTreeAltar");
        }

        static string ValidateZone4()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== EMBER ZONE 4 (THE HEART TREE + BOSS) VALIDATION ===");
            bool ok = true;
            void Check(string label, bool pass, string detail = "")
            {
                if (!pass) ok = false;
                sb.AppendLine($"  [{(pass ? "PASS" : "FAIL")}] {label}{(string.IsNullOrEmpty(detail) ? "" : " — " + detail)}");
            }

            if (File.Exists(Zone4ScenePath))
                EditorSceneManager.OpenScene(Zone4ScenePath, OpenSceneMode.Single);

            var zm = UnityEngine.Object.FindFirstObjectByType<ZoneManager>();
            Check("ZoneManager & final zone flag", zm != null && zm.config != null && zm.config.isFinalZone,
                zm != null && zm.config != null ? $"isFinalZone={zm.config.isFinalZone}" : "missing");

            var tm = zm != null ? zm.groundTilemap : null;
            Check("Base ground tile at (6,2)", tm != null && tm.GetTile(new Vector3Int(6, 2, 0)) != null);
            Check("Summit arena tile at (30,31)", tm != null && tm.GetTile(new Vector3Int(30, 31, 0)) != null);

            var effectors = UnityEngine.Object.FindObjectsByType<PlatformEffector2D>(FindObjectsSortMode.None);
            Check("One-way PlatformEffector2D ledges present", effectors.Length >= 3, $"found {effectors.Length} effectors");

            var embers = UnityEngine.Object.FindObjectsByType<EmberPickup>(FindObjectsSortMode.None);
            Check("Static world Embers == 0 (SRS §4.1)", embers.Length == 0, $"found {embers.Length}");

            var spirits = UnityEngine.Object.FindObjectsByType<DeadSpirit>(FindObjectsSortMode.None);
            Check("Dead Spirits == 1 (SRS §4.1)", spirits.Length == 1, $"found {spirits.Length}");

            if (zm != null && zm.config != null)
            {
                bool bud = zm.config.ValidateBudget(3, out string rep);
                Check("SRS Flame Budget (2 of 3)", bud, rep);
            }

            var kneelers = UnityEngine.Object.FindObjectsByType<KneelingWardenStatue>(FindObjectsSortMode.None);
            Check("Silent kneeling Wardens == 4 (SRS §4.6)", kneelers.Length == 4, $"found {kneelers.Length}");

            var boss = UnityEngine.Object.FindFirstObjectByType<HeartTreeBossAI>();
            Check("HollowSovereignBoss present & rigged",
                boss != null && boss.skinnedMesh != null && boss.unityAnimator != null && boss.unityAnimator.runtimeAnimatorController != null,
                boss != null && boss.unityAnimator != null && boss.unityAnimator.runtimeAnimatorController != null
                    ? $"controller={boss.unityAnimator.runtimeAnimatorController.name}, maxHP={boss.MaxHits}" : "missing Animator");

            var altar = UnityEngine.Object.FindFirstObjectByType<HeartTreeAltar>();
            Check("HeartTreeAltar & golden leaf present",
                altar != null && altar.goldenLeafRenderer != null && altar.endingNarration != null);

            // Verify all 8 Unity AnimatorControllers exist on disk!
            string[] expectedCtrls =
            {
                "Assets/Ember/Animations/FlamePrincess/FlamePrincess.controller",
                "Assets/Ember/Animations/Warden/ObsidianWarden.controller",
                "Assets/Ember/Animations/Knight/AbyssKnight.controller",
                "Assets/Ember/Animations/Wolf/GreatGreyWolf.controller",
                "Assets/Ember/Animations/Zone3/GroundHandTrap.controller",
                "Assets/Ember/Animations/Zone3/MonsterPlant.controller",
                "Assets/Ember/Animations/Zone3/VampireFly.controller",
                "Assets/Ember/Animations/Boss/HollowSovereign.controller",
            };
            int foundCtrls = 0;
            foreach (var p in expectedCtrls)
                if (AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(p) != null) foundCtrls++;
            Check("All 8 Unity AnimatorControllers built", foundCtrls == expectedCtrls.Length, $"{foundCtrls}/{expectedCtrls.Length}");

            // Live curve-path binding audit: ensure every AnimationClip curve resolves to a real Transform on its prefab!
            string[] animPrefabs =
            {
                "Spirit", "ObsidianWarden", "AbyssKnight", "GreatGreyWolf",
                "GroundHandTrap", "MonsterPlant", "VampireFly", "HollowSovereignBoss"
            };
            int checkedClips = 0;
            int brokenCurves = 0;
            var brokenList = new List<string>();
            foreach (var pn in animPrefabs)
            {
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{pn}.prefab");
                if (pf == null) continue;
                var an = pf.GetComponentInChildren<Animator>(true);
                if (an == null || an.runtimeAnimatorController == null) { brokenCurves++; brokenList.Add(pn + ":no-animator"); continue; }
                foreach (var cl in an.runtimeAnimatorController.animationClips)
                {
                    if (cl == null) continue;
                    checkedClips++;
                    foreach (var binding in AnimationUtility.GetCurveBindings(cl))
                    {
                        if (!string.IsNullOrEmpty(binding.path) && an.transform.Find(binding.path) == null)
                        {
                            brokenCurves++;
                            if (brokenList.Count < 8) brokenList.Add($"{pn}/{cl.name}:{binding.path}");
                        }
                    }
                }
            }
            Check("Animator clip bone paths valid", brokenCurves == 0,
                brokenCurves == 0 ? $"{checkedClips} clips audited, 0 broken curves" : $"{brokenCurves} broken: {string.Join(", ", brokenList)}");

            sb.AppendLine(ok ? ">>> ZONE 4: ALL CHECKS PASSED <<<" : ">>> ZONE 4: ISSUES DETECTED <<<");
            return sb.ToString();
        }
    }
}
