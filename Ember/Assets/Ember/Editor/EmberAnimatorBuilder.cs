using System;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Ember.Player;
using Ember.World;

namespace Ember.Editor
{
    /// <summary>
    /// Generates native Unity AnimatorController (.controller) state machines and keyframed
    /// AnimationClip (.anim) assets with smooth ClampedAuto curves for every character, enemy,
    /// and the Zone 4 Final Boss, so all animations run through Unity's built-in Animator system
    /// and can be inspected/edited directly inside Unity's Animator & Animation windows.
    /// </summary>
    public static class EmberAnimatorBuilder
    {
        public const string AnimRoot = "Assets/Ember/Animations";

        public class AnimatorBundle
        {
            public RuntimeAnimatorController flamePrincess;
            public RuntimeAnimatorController warden;
            public RuntimeAnimatorController knight;
            public RuntimeAnimatorController wolf;
            public RuntimeAnimatorController handTrap;
            public RuntimeAnimatorController monsterPlant;
            public RuntimeAnimatorController vampireFly;
            public RuntimeAnimatorController boss;
        }

        [MenuItem("Ember/Generate Unity Animator Controllers & Clips")]
        public static void BuildAnimatorsMenu()
        {
            var bundle = BuildAllControllers();
            AttachControllersToExistingPrefabs(bundle);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Ember] Generated all 8 Unity AnimatorControllers & keyframed .anim clips in " + AnimRoot);
            EditorUtility.DisplayDialog("Unity Animators Ready",
                "Generated 8 AnimatorController (.controller) state machines and all keyframed .anim clips under:\nAssets/Ember/Animations/\n\nAssigned to Spirit, ObsidianWarden, AbyssKnight, GreatGreyWolf, GroundHandTrap, MonsterPlant, VampireFly, and HollowSovereignBoss!",
                "OK");
        }

        public static AnimatorBundle BuildAllControllers()
        {
            EnsureDir(AnimRoot);
            var b = new AnimatorBundle
            {
                flamePrincess = BuildFlamePrincessController(),
                warden = BuildWardenController(),
                knight = BuildKnightController(),
                wolf = BuildWolfController(),
                handTrap = BuildHandTrapController(),
                monsterPlant = BuildMonsterPlantController(),
                vampireFly = BuildVampireFlyController(),
                boss = BuildBossController(),
            };
            AssetDatabase.SaveAssets();
            return b;
        }

        public static void AttachControllersToExistingPrefabs(AnimatorBundle b)
        {
            const string pdir = "Assets/Ember/Prefabs";
            AttachToPrefab(pdir + "/Spirit.prefab", root =>
            {
                var fp = root.GetComponentInChildren<FlamePrincessAnimator>(true);
                if (fp != null) BindAnimator(fp.gameObject, b.flamePrincess, a => fp.unityAnimator = a);
            });
            AttachToPrefab(pdir + "/ObsidianWarden.prefab", root =>
            {
                var w = root.GetComponent<WardenAI>();
                if (w != null && w.visualRoot != null) BindAnimator(w.visualRoot.gameObject, b.warden, a => w.unityAnimator = a);
            });
            AttachToPrefab(pdir + "/AbyssKnight.prefab", root =>
            {
                var h = root.GetComponent<HollowEnemyAI>();
                if (h != null && h.yawRoot != null) BindAnimator(h.yawRoot.gameObject, b.knight, a => h.unityAnimator = a);
            });
            AttachToPrefab(pdir + "/GreatGreyWolf.prefab", root =>
            {
                var h = root.GetComponent<HollowEnemyAI>();
                if (h != null && h.yawRoot != null) BindAnimator(h.yawRoot.gameObject, b.wolf, a => h.unityAnimator = a);
            });
            AttachToPrefab(pdir + "/GroundHandTrap.prefab", root =>
            {
                var z = root.GetComponent<Zone3EnemyAI>();
                if (z != null && z.visualRoot != null) BindAnimator(z.visualRoot.gameObject, b.handTrap, a => z.unityAnimator = a);
            });
            AttachToPrefab(pdir + "/MonsterPlant.prefab", root =>
            {
                var z = root.GetComponent<Zone3EnemyAI>();
                if (z != null && z.visualRoot != null) BindAnimator(z.visualRoot.gameObject, b.monsterPlant, a => z.unityAnimator = a);
            });
            AttachToPrefab(pdir + "/VampireFly.prefab", root =>
            {
                var z = root.GetComponent<Zone3EnemyAI>();
                if (z != null && z.visualRoot != null) BindAnimator(z.visualRoot.gameObject, b.vampireFly, a => z.unityAnimator = a);
            });
            AttachToPrefab(pdir + "/HollowSovereignBoss.prefab", root =>
            {
                var boss = root.GetComponent<HeartTreeBossAI>();
                if (boss != null && boss.yawRoot != null) BindAnimator(boss.yawRoot.gameObject, b.boss, a => boss.unityAnimator = a);
            });
        }

        public static Animator BindAnimator(GameObject target, RuntimeAnimatorController ctrl, Action<Animator> assign = null)
        {
            if (target == null || ctrl == null) return null;
            var anim = target.GetComponent<Animator>();
            if (anim == null) anim = target.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            anim.updateMode = AnimatorUpdateMode.Normal;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.applyRootMotion = false;
            assign?.Invoke(anim);
            return anim;
        }

        static void AttachToPrefab(string path, Action<GameObject> edit)
        {
            if (!File.Exists(path)) return;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                edit(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // =====================================================================
        // 1. FLAME PRINCESS (11-bone 3D skinned rig — 12 AnimationClips!)
        // =====================================================================
        static RuntimeAnimatorController BuildFlamePrincessController()
        {
            string dir = AnimRoot + "/FlamePrincess";
            EnsureDir(dir);

            const string pHips  = "Bone_Hips";
            const string pTorso = "Bone_Hips/Bone_Torso";
            const string pHead  = "Bone_Hips/Bone_Torso/Bone_Head";
            const string pHair  = "Bone_Hips/Bone_Torso/Bone_Head/Bone_HairMain";
            const string pBangL = "Bone_Hips/Bone_Torso/Bone_Head/Bone_BangL";
            const string pBangR = "Bone_Hips/Bone_Torso/Bone_Head/Bone_BangR";
            const string pArmL  = "Bone_Hips/Bone_Torso/Bone_ArmL";
            const string pArmR  = "Bone_Hips/Bone_Torso/Bone_ArmR";
            const string pSkirt = "Bone_Hips/Bone_Skirt";
            const string pLegF  = "Bone_Hips/Bone_LegFront";
            const string pLegB  = "Bone_Hips/Bone_LegBack";
            Vector3 hipsRest = new Vector3(0.012f, 0.405f, 0.005f);

            // Idle (2.0 s loop)
            var cIdle = SampleClip(dir + "/FP_Idle.anim", 2.0f, 16, true, (c, t, u) =>
            {
                float w = u * Mathf.PI * 2f;
                float br = Mathf.Sin(w);
                float fl = Mathf.Sin(w * 2f) * 5f + Mathf.Sin(w * 4f) * 2.2f;
                AddPos(c, pHips, t, hipsRest + new Vector3(0f, br * 0.012f, 0f));
                AddRot(c, pHips, t, new Vector3(br * 1.5f, 0f, 0f));
                AddRot(c, pTorso, t, new Vector3(br * 1.8f, Mathf.Sin(w) * 3f, 0f));
                AddRot(c, pHead, t, new Vector3(-br * 2.2f, Mathf.Sin(w) * 4.5f, Mathf.Cos(w) * 2.2f));
                AddRot(c, pHair, t, new Vector3(4f + fl, Mathf.Cos(w * 2f) * 3.5f, Mathf.Sin(w * 2f) * 3.5f));
                AddScale(c, pHair, t, new Vector3(1f, 1f + Mathf.Sin(w * 3f) * 0.035f, 1f));
                AddRot(c, pBangL, t, new Vector3(-4f + Mathf.Sin(w * 2f) * 4f, 0f, 3f + Mathf.Cos(w * 2f) * 2.5f));
                AddRot(c, pBangR, t, new Vector3(-4f + Mathf.Cos(w * 2f) * 4f, 0f, -3f - Mathf.Sin(w * 2f) * 2.5f));
                AddRot(c, pArmL, t, new Vector3(0f, 8f + br * 4f, -34f + br * 4.5f));
                AddRot(c, pArmR, t, new Vector3(0f, -8f - br * 4f, 34f - br * 4.5f));
                AddRot(c, pSkirt, t, new Vector3(-6f + Mathf.Sin(w * 2f) * 4f, 0f, Mathf.Sin(w) * 2f));
                AddScale(c, pSkirt, t, Vector3.one);
                AddRot(c, pLegF, t, new Vector3(-18f, 0f, 0f));
                AddRot(c, pLegB, t, new Vector3(16f, 0f, 0f));
            });

            // Run (0.52 s energetic symmetric stride loop)
            var cRun = SampleClip(dir + "/FP_Run.anim", 0.52f, 16, true, (c, t, u) =>
            {
                float ph = u * Mathf.PI * 2f;
                float s = Mathf.Sin(ph);
                float cs = Mathf.Cos(ph);
                float bounce = Mathf.Abs(s) * 0.045f;
                AddPos(c, pHips, t, hipsRest + new Vector3(0f, -0.025f + bounce, 0f));
                AddRot(c, pHips, t, new Vector3(-15f + cs * 2.5f, -s * 8f, s * 2.5f));
                AddRot(c, pTorso, t, new Vector3(-4f, s * 15f, 0f));
                AddRot(c, pHead, t, new Vector3(12f - cs * 2f, -s * 10f, 0f));
                AddRot(c, pHair, t, new Vector3(28f + cs * 7f, -s * 8f, 0f));
                AddScale(c, pHair, t, new Vector3(0.96f, 1.06f + Mathf.Abs(cs) * 0.04f, 0.96f));
                AddRot(c, pBangL, t, new Vector3(-26f + cs * 6f, 0f, 7f));
                AddRot(c, pBangR, t, new Vector3(-26f - cs * 6f, 0f, -7f));
                AddRot(c, pArmL, t, new Vector3(0f, s * 52f, -24f + Mathf.Max(0f, s) * 12f));
                AddRot(c, pArmR, t, new Vector3(0f, s * 52f, 24f - Mathf.Max(0f, -s) * 12f));
                AddRot(c, pSkirt, t, new Vector3(-28f + Mathf.Sin(ph * 2f) * 6f, 0f, s * 4f));
                AddScale(c, pSkirt, t, Vector3.one);
                AddRot(c, pLegF, t, new Vector3(-14f + s * 40f, 0f, 0f));
                AddRot(c, pLegB, t, new Vector3(14f - s * 40f, 0f, 0f));
            });

            // Crouch Idle (1.6 s loop)
            var cCrouch = SampleClip(dir + "/FP_Crouch.anim", 1.6f, 12, true, (c, t, u) =>
            {
                float br = Mathf.Sin(u * Mathf.PI * 2f);
                AddPos(c, pHips, t, hipsRest + new Vector3(0f, -0.115f + br * 0.008f, 0f));
                AddRot(c, pHips, t, new Vector3(-28f + br * 1.6f, 0f, 0f));
                AddRot(c, pTorso, t, new Vector3(-16f + br * 1.4f, 0f, 0f));
                AddRot(c, pHead, t, new Vector3(34f - br * 1.8f, 0f, 0f));
                AddRot(c, pHair, t, new Vector3(34f + Mathf.Sin(u * Mathf.PI * 4f) * 5f, 0f, 0f));
                AddScale(c, pHair, t, new Vector3(1.04f, 0.88f, 1.04f));
                AddRot(c, pBangL, t, new Vector3(-30f, 0f, 10f));
                AddRot(c, pBangR, t, new Vector3(-30f, 0f, -10f));
                AddRot(c, pArmL, t, new Vector3(0f, 18f, -46f));
                AddRot(c, pArmR, t, new Vector3(0f, -18f, 46f));
                AddRot(c, pSkirt, t, new Vector3(-24f, 0f, 0f));
                AddScale(c, pSkirt, t, new Vector3(1.22f, 0.80f, 1.22f));
                AddRot(c, pLegF, t, new Vector3(30f, 0f, 0f));
                AddRot(c, pLegB, t, new Vector3(-34f, 0f, 0f));
            });

            // Crouch Walk (0.68 s stealth loop)
            var cCrouchWalk = SampleClip(dir + "/FP_CrouchWalk.anim", 0.68f, 14, true, (c, t, u) =>
            {
                float ph = u * Mathf.PI * 2f;
                float s = Mathf.Sin(ph);
                float cs = Mathf.Cos(ph);
                AddPos(c, pHips, t, hipsRest + new Vector3(0f, -0.115f + Mathf.Abs(s) * 0.02f, 0f));
                AddRot(c, pHips, t, new Vector3(-28f, -s * 6f, s * 2f));
                AddRot(c, pTorso, t, new Vector3(-16f, s * 10f, 0f));
                AddRot(c, pHead, t, new Vector3(34f, -s * 6f, 0f));
                AddRot(c, pHair, t, new Vector3(44f + cs * 5f, 0f, 0f));
                AddScale(c, pHair, t, new Vector3(1.04f, 0.88f, 1.04f));
                AddRot(c, pBangL, t, new Vector3(-30f, 0f, 10f));
                AddRot(c, pBangR, t, new Vector3(-30f, 0f, -10f));
                AddRot(c, pArmL, t, new Vector3(0f, 18f + s * 26f, -46f + Mathf.Max(0f, s) * 10f));
                AddRot(c, pArmR, t, new Vector3(0f, -18f + s * 26f, 46f - Mathf.Max(0f, -s) * 10f));
                AddRot(c, pSkirt, t, new Vector3(-24f - cs * 4f, 0f, s * 3f));
                AddScale(c, pSkirt, t, new Vector3(1.22f, 0.80f, 1.22f));
                AddRot(c, pLegF, t, new Vector3(30f + s * 22f, 0f, 0f));
                AddRot(c, pLegB, t, new Vector3(-34f - s * 22f, 0f, 0f));
            });

            // Jump Rise (0.45 s loop)
            var cJump = SampleClip(dir + "/FP_JumpRise.anim", 0.45f, 10, true, (c, t, u) =>
            {
                float fl = Mathf.Sin(u * Mathf.PI * 2f) * 5f;
                AddPos(c, pHips, t, hipsRest + new Vector3(0f, 0.025f, 0f));
                AddRot(c, pHips, t, new Vector3(-10f, 0f, 0f));
                AddRot(c, pTorso, t, new Vector3(4f, 0f, 0f));
                AddRot(c, pHead, t, new Vector3(8f, 0f, 0f));
                AddRot(c, pHair, t, new Vector3(32f + fl, 0f, 0f));
                AddScale(c, pHair, t, new Vector3(0.94f, 1.12f, 0.94f));
                AddRot(c, pBangL, t, new Vector3(-30f, 0f, 10f));
                AddRot(c, pBangR, t, new Vector3(-30f, 0f, -10f));
                AddRot(c, pArmL, t, new Vector3(0f, -12f, 52f + fl * 0.6f));
                AddRot(c, pArmR, t, new Vector3(0f, 12f, -52f - fl * 0.6f));
                AddRot(c, pSkirt, t, new Vector3(-24f + fl * 0.7f, 0f, 0f));
                AddScale(c, pSkirt, t, Vector3.one);
                AddRot(c, pLegF, t, new Vector3(26f, 0f, 0f));
                AddRot(c, pLegB, t, new Vector3(-30f, 0f, 0f));
            });

            // Fall Glide (0.55 s loop)
            var cFall = SampleClip(dir + "/FP_Fall.anim", 0.55f, 12, true, (c, t, u) =>
            {
                float fl = Mathf.Sin(u * Mathf.PI * 2f) * 6f;
                AddPos(c, pHips, t, hipsRest);
                AddRot(c, pHips, t, new Vector3(5f, 0f, 0f));
                AddRot(c, pTorso, t, new Vector3(4f, 0f, 0f));
                AddRot(c, pHead, t, new Vector3(-10f, 0f, 0f));
                AddRot(c, pHair, t, new Vector3(12f + fl, Mathf.Cos(u * Mathf.PI * 2f) * 4f, 0f));
                AddScale(c, pHair, t, new Vector3(1.04f, 1.20f, 1.04f));
                AddRot(c, pBangL, t, new Vector3(-14f + fl, 0f, 22f));
                AddRot(c, pBangR, t, new Vector3(-14f - fl, 0f, -22f));
                AddRot(c, pArmL, t, new Vector3(0f, 6f, 38f + fl * 0.8f));
                AddRot(c, pArmR, t, new Vector3(0f, -6f, -38f - fl * 0.8f));
                AddRot(c, pSkirt, t, new Vector3(-24f + fl, 0f, 0f));
                AddScale(c, pSkirt, t, new Vector3(1.16f, 0.96f, 1.14f));
                AddRot(c, pLegF, t, new Vector3(6f + fl, 0f, 0f));
                AddRot(c, pLegB, t, new Vector3(-14f - fl, 0f, 0f));
            });

            // Land cushion (0.18 s one-shot)
            var cLand = SampleClip(dir + "/FP_Land.anim", 0.18f, 8, false, (c, t, u) =>
            {
                float lu = Mathf.Sin(u * Mathf.PI);
                AddPos(c, pHips, t, hipsRest + new Vector3(0f, -0.072f * lu, 0f));
                AddRot(c, pHips, t, new Vector3(-16f * lu, 0f, 0f));
                AddRot(c, pTorso, t, new Vector3(-6f * lu, 0f, 0f));
                AddRot(c, pHead, t, new Vector3(-8f * lu, 0f, 0f));
                AddRot(c, pHair, t, new Vector3(4f - 18f * lu, 0f, 0f));
                AddScale(c, pHair, t, Vector3.one);
                AddRot(c, pBangL, t, new Vector3(-4f + 16f * lu, 0f, 4f));
                AddRot(c, pBangR, t, new Vector3(-4f + 16f * lu, 0f, -4f));
                AddRot(c, pArmL, t, new Vector3(0f, 8f, -34f + 24f * lu));
                AddRot(c, pArmR, t, new Vector3(0f, -8f, 34f - 24f * lu));
                AddRot(c, pSkirt, t, new Vector3(-6f, 0f, 0f));
                AddScale(c, pSkirt, t, new Vector3(1f + 0.18f * lu, 1f - 0.05f * lu, 1f + 0.16f * lu));
                AddRot(c, pLegF, t, new Vector3(-18f + 16f * lu, 0f, 0f));
                AddRot(c, pLegB, t, new Vector3(16f - 16f * lu, 0f, 0f));
            });

            // Dash comet dive (0.24 s loop)
            var cDash = SampleClip(dir + "/FP_Dash.anim", 0.24f, 8, true, (c, t, u) =>
            {
                float fl = Mathf.Sin(u * Mathf.PI * 2f) * 6f;
                AddPos(c, pHips, t, hipsRest + new Vector3(0f, 0.03f, 0f));
                AddRot(c, pHips, t, new Vector3(-30f, 0f, 0f));
                AddRot(c, pTorso, t, new Vector3(-8f, 0f, 0f));
                AddRot(c, pHead, t, new Vector3(26f, 0f, 0f));
                AddRot(c, pHair, t, new Vector3(46f + fl, 0f, 0f));
                AddScale(c, pHair, t, new Vector3(0.92f, 1.18f, 0.92f));
                AddRot(c, pBangL, t, new Vector3(-44f + fl * 0.6f, 0f, 8f));
                AddRot(c, pBangR, t, new Vector3(-44f - fl * 0.6f, 0f, -8f));
                AddRot(c, pArmL, t, new Vector3(0f, -68f, -14f));
                AddRot(c, pArmR, t, new Vector3(0f, 68f, 14f));
                AddRot(c, pSkirt, t, new Vector3(-42f + fl, 0f, 0f));
                AddScale(c, pSkirt, t, Vector3.one);
                AddRot(c, pLegF, t, new Vector3(-48f, 0f, 0f));
                AddRot(c, pLegB, t, new Vector3(-24f, 0f, 0f));
            });

            // Fireball two-handed thrust (0.36 s one-shot)
            var cFireball = SampleClip(dir + "/FP_Fireball.anim", 0.36f, 14, false, (c, t, u) =>
            {
                Vector3 hOff = Vector3.zero, tor = Vector3.zero, hd = Vector3.zero;
                Vector3 aL = new Vector3(0f, 8f, -34f), aR = new Vector3(0f, -8f, 34f);
                Vector3 hair = new Vector3(4f, 0f, 0f), bL = new Vector3(-4f, 0f, 3f), bR = new Vector3(-4f, 0f, -3f);
                Vector3 sk = new Vector3(-6f, 0f, 0f), lF = new Vector3(-18f, 0f, 0f), lB = new Vector3(16f, 0f, 0f);
                Vector3 hSc = Vector3.one;
                if (u < 0.18f)
                {
                    float a = u / 0.18f;
                    tor = new Vector3(8f * a, 22f * a, 0f);
                    hd = new Vector3(-4f * a, -18f * a, 0f);
                    aL = Vector3.Lerp(aL, new Vector3(0f, -24f, 12f), a);
                    aR = Vector3.Lerp(aR, new Vector3(0f, 24f, -12f), a);
                }
                else
                {
                    float su = (u - 0.18f) / 0.82f;
                    float th = Mathf.Sin(Mathf.Clamp01(1f - su * 0.92f) * Mathf.PI * 0.5f);
                    hOff = new Vector3(0f, -0.03f * th, 0f);
                    tor = new Vector3(-14f * th, -20f * th, 0f);
                    hd = new Vector3(14f * th, 22f * th, 0f);
                    aL = Vector3.Lerp(aL, new Vector3(0f, 78f, 12f), th);
                    aR = Vector3.Lerp(aR, new Vector3(0f, -82f, -12f), th);
                    hair.x += 34f * th;
                    bL.x -= 28f * th; bR.x -= 28f * th;
                    sk.x -= 22f * th;
                    hSc = Vector3.Lerp(Vector3.one, new Vector3(0.95f, 1.22f, 0.95f), th);
                    lF = Vector3.Lerp(lF, new Vector3(14f, 0f, 0f), th);
                    lB = Vector3.Lerp(lB, new Vector3(-20f, 0f, 0f), th);
                }
                AddPos(c, pHips, t, hipsRest + hOff);
                AddRot(c, pHips, t, Vector3.zero);
                AddRot(c, pTorso, t, tor);
                AddRot(c, pHead, t, hd);
                AddRot(c, pHair, t, hair);
                AddScale(c, pHair, t, hSc);
                AddRot(c, pBangL, t, bL);
                AddRot(c, pBangR, t, bR);
                AddRot(c, pArmL, t, aL);
                AddRot(c, pArmR, t, aR);
                AddRot(c, pSkirt, t, sk);
                AddScale(c, pSkirt, t, Vector3.one);
                AddRot(c, pLegF, t, lF);
                AddRot(c, pLegB, t, lB);
            });

            // Light Burst radial flare (0.42 s one-shot)
            var cBurst = SampleClip(dir + "/FP_LightBurst.anim", 0.42f, 12, false, (c, t, u) =>
            {
                float bu = Mathf.Sin(u * Mathf.PI);
                AddPos(c, pHips, t, hipsRest + new Vector3(0f, 0.075f * bu, 0f));
                AddRot(c, pHips, t, Vector3.zero);
                AddRot(c, pTorso, t, new Vector3(16f * bu, 0f, 0f));
                AddRot(c, pHead, t, new Vector3(18f * bu, 0f, 0f));
                AddRot(c, pHair, t, new Vector3(10f * bu, 0f, 0f));
                AddScale(c, pHair, t, new Vector3(1f + 0.1f * bu, 1f + 0.30f * bu, 1f + 0.1f * bu));
                AddRot(c, pBangL, t, new Vector3(-16f * bu, 0f, 14f * bu));
                AddRot(c, pBangR, t, new Vector3(-16f * bu, 0f, -14f * bu));
                AddRot(c, pArmL, t, new Vector3(0f, -26f * bu, Mathf.Lerp(-34f, 56f, bu)));
                AddRot(c, pArmR, t, new Vector3(0f, 26f * bu, Mathf.Lerp(34f, -56f, bu)));
                AddRot(c, pSkirt, t, new Vector3(-12f * bu, 0f, 0f));
                AddScale(c, pSkirt, t, new Vector3(1f + 0.25f * bu, 1f, 1f + 0.25f * bu));
                AddRot(c, pLegF, t, new Vector3(-18f, 0f, 0f));
                AddRot(c, pLegB, t, new Vector3(16f, 0f, 0f));
            });

            // Spark Channeling (0.8 s loop)
            var cSpark = SampleClip(dir + "/FP_Spark.anim", 0.8f, 12, true, (c, t, u) =>
            {
                float p = Mathf.Sin(u * Mathf.PI * 2f) * 4f;
                AddPos(c, pHips, t, hipsRest + new Vector3(0f, -0.015f, 0f));
                AddRot(c, pHips, t, new Vector3(-4f, 0f, 0f));
                AddRot(c, pTorso, t, new Vector3(-10f, 0f, 0f));
                AddRot(c, pHead, t, new Vector3(-14f, 0f, 0f));
                AddRot(c, pHair, t, new Vector3(6f + p, 0f, 0f));
                AddScale(c, pHair, t, new Vector3(1f, 1.14f + p * 0.01f, 1f));
                AddRot(c, pBangL, t, new Vector3(-6f, 0f, 4f));
                AddRot(c, pBangR, t, new Vector3(-6f, 0f, -4f));
                AddRot(c, pArmL, t, new Vector3(0f, 64f + p, 4f));
                AddRot(c, pArmR, t, new Vector3(0f, -64f - p, -4f));
                AddRot(c, pSkirt, t, new Vector3(-8f, 0f, 0f));
                AddScale(c, pSkirt, t, Vector3.one);
                AddRot(c, pLegF, t, new Vector3(-18f, 0f, 0f));
                AddRot(c, pLegB, t, new Vector3(16f, 0f, 0f));
            });

            // Hurt recoil (0.34 s one-shot)
            var cHurt = SampleClip(dir + "/FP_Hurt.anim", 0.34f, 10, false, (c, t, u) =>
            {
                float hu = 1f - u;
                AddPos(c, pHips, t, hipsRest);
                AddRot(c, pHips, t, new Vector3(8f * hu, 0f, 0f));
                AddRot(c, pTorso, t, new Vector3(24f * hu, 0f, 0f));
                AddRot(c, pHead, t, new Vector3(26f * hu, 0f, 0f));
                AddRot(c, pHair, t, new Vector3(-16f * hu, 0f, 0f));
                AddScale(c, pHair, t, Vector3.one);
                AddRot(c, pArmL, t, new Vector3(0f, -35f * hu, 32f * hu));
                AddRot(c, pArmR, t, new Vector3(0f, 35f * hu, -32f * hu));
                AddRot(c, pLegF, t, new Vector3(-18f, 0f, 0f));
                AddRot(c, pLegB, t, new Vector3(16f, 0f, 0f));
            });

            // Extinguish kneel (0.60 s non-loop hold)
            var cExt = SampleClip(dir + "/FP_Extinguish.anim", 0.60f, 12, false, (c, t, u) =>
            {
                float eu = Mathf.SmoothStep(0f, 1f, u);
                AddPos(c, pHips, t, hipsRest + new Vector3(0f, -0.14f * eu, 0f));
                AddRot(c, pHips, t, new Vector3(-24f * eu, 0f, 0f));
                AddRot(c, pTorso, t, new Vector3(-18f * eu, 0f, 0f));
                AddRot(c, pHead, t, new Vector3(-26f * eu, 0f, 0f));
                AddScale(c, pHair, t, new Vector3(1f, Mathf.Lerp(1f, 0.55f, eu), 1f));
                AddRot(c, pArmL, t, new Vector3(0f, 45f * eu, -46f));
                AddRot(c, pArmR, t, new Vector3(0f, -45f * eu, 46f));
                AddRot(c, pLegF, t, new Vector3(Mathf.Lerp(-18f, 12f, eu), 0f, 0f));
                AddRot(c, pLegB, t, new Vector3(Mathf.Lerp(16f, -12f, eu), 0f, 0f));
            });

            var ctrl = ResetController(dir + "/FlamePrincess.controller");
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("VelY", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsDashing", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsCrouching", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsChanneling", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsExtinguished", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Fireball", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("LightBurst", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Hurt", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Land", AnimatorControllerParameterType.Trigger);

            var sm = ctrl.layers[0].stateMachine;
            var sIdle = AddState(sm, "Idle", cIdle, new Vector3(260, 120));
            var sRun = AddState(sm, "Run", cRun, new Vector3(540, 120));
            var sCrouch = AddState(sm, "Crouch", cCrouch, new Vector3(260, 250));
            var sCWalk = AddState(sm, "CrouchWalk", cCrouchWalk, new Vector3(540, 250));
            var sJump = AddState(sm, "JumpRise", cJump, new Vector3(260, -10));
            var sFall = AddState(sm, "Fall", cFall, new Vector3(540, -10));
            var sLand = AddState(sm, "Land", cLand, new Vector3(760, 50));
            var sDash = AddState(sm, "Dash", cDash, new Vector3(20, -90));
            var sFire = AddState(sm, "Fireball", cFireball, new Vector3(20, 40));
            var sBurst = AddState(sm, "LightBurst", cBurst, new Vector3(20, 130));
            var sSpark = AddState(sm, "SparkChannel", cSpark, new Vector3(260, 360));
            var sHurt = AddState(sm, "Hurt", cHurt, new Vector3(20, 220));
            var sExt = AddState(sm, "Extinguish", cExt, new Vector3(20, 310));
            sm.defaultState = sIdle;

            // Ground locomotion
            Trans(sIdle, sRun, 0.08f, ("Speed", AnimatorConditionMode.Greater, 0.45f));
            Trans(sRun, sIdle, 0.10f, ("Speed", AnimatorConditionMode.Less, 0.35f));

            Trans(sIdle, sCrouch, 0.08f, ("IsCrouching", AnimatorConditionMode.If, 0));
            Trans(sRun, sCWalk, 0.08f, ("IsCrouching", AnimatorConditionMode.If, 0));
            Trans(sCrouch, sIdle, 0.08f, ("IsCrouching", AnimatorConditionMode.IfNot, 0));
            Trans(sCWalk, sRun, 0.08f, ("IsCrouching", AnimatorConditionMode.IfNot, 0));
            Trans(sCrouch, sCWalk, 0.08f, ("Speed", AnimatorConditionMode.Greater, 0.25f));
            Trans(sCWalk, sCrouch, 0.10f, ("Speed", AnimatorConditionMode.Less, 0.20f));

            // Spark channeling
            Trans(sIdle, sSpark, 0.10f, ("IsChanneling", AnimatorConditionMode.If, 0));
            Trans(sRun, sSpark, 0.10f, ("IsChanneling", AnimatorConditionMode.If, 0));
            Trans(sSpark, sIdle, 0.10f, ("IsChanneling", AnimatorConditionMode.IfNot, 0));

            // Airborne
            foreach (var g in new[] { sIdle, sRun, sCrouch, sCWalk, sLand })
            {
                Trans(g, sJump, 0.06f, ("IsGrounded", AnimatorConditionMode.IfNot, 0), ("VelY", AnimatorConditionMode.Greater, 0.35f));
                Trans(g, sFall, 0.08f, ("IsGrounded", AnimatorConditionMode.IfNot, 0), ("VelY", AnimatorConditionMode.Less, 0.35f));
            }
            Trans(sJump, sFall, 0.10f, ("VelY", AnimatorConditionMode.Less, 0.25f));
            Trans(sFall, sJump, 0.06f, ("VelY", AnimatorConditionMode.Greater, 0.5f));
            Trans(sFall, sLand, 0.05f, ("IsGrounded", AnimatorConditionMode.If, 0), ("Speed", AnimatorConditionMode.Less, 0.6f));
            Trans(sFall, sRun, 0.06f, ("IsGrounded", AnimatorConditionMode.If, 0), ("Speed", AnimatorConditionMode.Greater, 0.6f));
            Trans(sJump, sIdle, 0.06f, ("IsGrounded", AnimatorConditionMode.If, 0));
            ExitTrans(sLand, sIdle, 0.85f, 0.08f);
            Trans(sLand, sRun, 0.06f, ("Speed", AnimatorConditionMode.Greater, 0.5f));

            // High-priority AnyState overrides
            AnyTrans(sm, sExt, 0.08f, false, ("IsExtinguished", AnimatorConditionMode.If, 0));
            Trans(sExt, sIdle, 0.10f, ("IsExtinguished", AnimatorConditionMode.IfNot, 0));

            AnyTrans(sm, sDash, 0.04f, false, ("IsDashing", AnimatorConditionMode.If, 0), ("IsExtinguished", AnimatorConditionMode.IfNot, 0));
            Trans(sDash, sRun, 0.06f, ("IsDashing", AnimatorConditionMode.IfNot, 0), ("IsGrounded", AnimatorConditionMode.If, 0), ("Speed", AnimatorConditionMode.Greater, 0.45f));
            Trans(sDash, sIdle, 0.08f, ("IsDashing", AnimatorConditionMode.IfNot, 0), ("IsGrounded", AnimatorConditionMode.If, 0));
            Trans(sDash, sFall, 0.08f, ("IsDashing", AnimatorConditionMode.IfNot, 0), ("IsGrounded", AnimatorConditionMode.IfNot, 0));

            AnyTrans(sm, sFire, 0.04f, true, ("Fireball", AnimatorConditionMode.If, 0), ("IsExtinguished", AnimatorConditionMode.IfNot, 0));
            ExitTrans(sFire, sIdle, 0.90f, 0.08f);

            AnyTrans(sm, sBurst, 0.04f, false, ("LightBurst", AnimatorConditionMode.If, 0), ("IsExtinguished", AnimatorConditionMode.IfNot, 0));
            ExitTrans(sBurst, sIdle, 0.90f, 0.08f);

            AnyTrans(sm, sHurt, 0.04f, true, ("Hurt", AnimatorConditionMode.If, 0), ("IsExtinguished", AnimatorConditionMode.IfNot, 0));
            ExitTrans(sHurt, sIdle, 0.90f, 0.08f);

            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        // =====================================================================
        // 2. OBSIDIAN WARDEN (7-part articulated 2D sprite rig — 6 clips!)
        // =====================================================================
        static RuntimeAnimatorController BuildWardenController()
        {
            string dir = AnimRoot + "/Warden";
            EnsureDir(dir);

            var cWalk = SampleClip(dir + "/Warden_Walk.anim", 0.95f, 14, true, (c, t, u) =>
            {
                float p = u * Mathf.PI * 2f;
                float s = Mathf.Sin(p);
                AddRot(c, "LegFront", t, new Vector3(0, 0, s * 24f));
                AddRot(c, "LegBack", t, new Vector3(0, 0, -s * 24f));
                AddRot(c, "Torso", t, new Vector3(0, 0, 5.5f + Mathf.Sin(p * 2f) * 1.4f));
                AddRot(c, "Head", t, new Vector3(0, 0, -2.5f + Mathf.Cos(p) * 3.5f));
                AddRot(c, "Arm", t, new Vector3(0, 0, -s * 15f));
                AddRot(c, "Sword", t, new Vector3(0, 0, 8f + Mathf.Sin(p - 0.5f) * 9f));
                AddRot(c, "Cloak", t, new Vector3(0, 0, 7f + s * 6f));
            });

            var cTele = SampleClip(dir + "/Warden_Telegraph.anim", 0.30f, 8, false, (c, t, u) =>
            {
                float e = Mathf.SmoothStep(0f, 1f, u);
                AddRot(c, "Torso", t, new Vector3(0, 0, -14f * e));
                AddRot(c, "Head", t, new Vector3(0, 0, 10f * e));
                AddRot(c, "Sword", t, new Vector3(0, 0, Mathf.Lerp(8f, -146f, e)));
                AddRot(c, "Arm", t, new Vector3(0, 0, -32f * e));
                AddRot(c, "Cloak", t, new Vector3(0, 0, 26f * e));
                AddRot(c, "LegFront", t, new Vector3(0, 0, 22f * e));
                AddRot(c, "LegBack", t, new Vector3(0, 0, -24f * e));
            });

            var cSprint = SampleClip(dir + "/Warden_Sprint.anim", 0.42f, 14, true, (c, t, u) =>
            {
                float p = u * Mathf.PI * 2f;
                float s = Mathf.Sin(p);
                AddRot(c, "LegFront", t, new Vector3(0, 0, s * 46f));
                AddRot(c, "LegBack", t, new Vector3(0, 0, -s * 46f));
                AddRot(c, "Torso", t, new Vector3(0, 0, 18f + Mathf.Cos(p * 2f) * 3f));
                AddRot(c, "Head", t, new Vector3(0, 0, -12f));
                AddRot(c, "Arm", t, new Vector3(0, 0, -s * 34f));
                AddRot(c, "Sword", t, new Vector3(0, 0, -118f + s * 16f));
                AddRot(c, "Cloak", t, new Vector3(0, 0, 38f + Mathf.Cos(p) * 10f));
            });

            var cSlash = SampleClip(dir + "/Warden_Slash.anim", 0.26f, 10, false, (c, t, u) =>
            {
                float e = u * u * (3f - 2f * u);
                AddRot(c, "Sword", t, new Vector3(0, 0, Mathf.Lerp(-152f, 36f, e)));
                AddRot(c, "Torso", t, new Vector3(0, 0, Mathf.Lerp(-10f, 24f, e)));
                AddRot(c, "Head", t, new Vector3(0, 0, Mathf.Lerp(8f, -16f, e)));
                AddRot(c, "Arm", t, new Vector3(0, 0, Mathf.Lerp(-36f, 28f, e)));
                AddRot(c, "Cloak", t, new Vector3(0, 0, 44f));
                AddRot(c, "LegFront", t, new Vector3(0, 0, 36f));
                AddRot(c, "LegBack", t, new Vector3(0, 0, -34f));
            });

            var cBack = SampleClip(dir + "/Warden_BackAway.anim", 0.65f, 10, true, (c, t, u) =>
            {
                float s = Mathf.Sin(u * Mathf.PI * 2f);
                AddRot(c, "Torso", t, new Vector3(0, 0, -10f));
                AddRot(c, "Head", t, new Vector3(0, 0, 8f));
                AddRot(c, "Sword", t, new Vector3(0, 0, -48f + s * 6f));
                AddRot(c, "Arm", t, new Vector3(0, 0, -28f));
                AddRot(c, "LegFront", t, new Vector3(0, 0, -s * 20f));
                AddRot(c, "LegBack", t, new Vector3(0, 0, s * 20f));
                AddRot(c, "Cloak", t, new Vector3(0, 0, -8f));
            });

            var cStag = SampleClip(dir + "/Warden_Stagger.anim", 0.30f, 10, true, (c, t, u) =>
            {
                float sh = Mathf.Sin(u * Mathf.PI * 4f) * 5f;
                AddRot(c, "Torso", t, new Vector3(0, 0, 22f + sh));
                AddRot(c, "Head", t, new Vector3(0, 0, 18f - sh));
                AddRot(c, "Sword", t, new Vector3(0, 0, 32f + sh));
                AddRot(c, "Arm", t, new Vector3(0, 0, 16f));
                AddRot(c, "LegFront", t, new Vector3(0, 0, 14f));
                AddRot(c, "LegBack", t, new Vector3(0, 0, -16f));
                AddRot(c, "Cloak", t, new Vector3(0, 0, 14f));
            });

            var cKneel = SampleClip(dir + "/Warden_Kneel.anim", 2.4f, 10, true, (c, t, u) =>
            {
                float br = Mathf.Sin(u * Mathf.PI * 2f);
                AddRot(c, "Torso", t, new Vector3(0, 0, 26f + br * 1.4f));
                AddRot(c, "Head", t, new Vector3(0, 0, 22f + br * 1.0f));
                AddRot(c, "Sword", t, new Vector3(0, 0, 48f));
                AddRot(c, "Arm", t, new Vector3(0, 0, 26f));
                AddRot(c, "LegFront", t, new Vector3(0, 0, -34f));
                AddRot(c, "LegBack", t, new Vector3(0, 0, 42f));
                AddRot(c, "Cloak", t, new Vector3(0, 0, 12f + br * 4.5f));
            });

            var ctrl = ResetController(dir + "/ObsidianWarden.controller");
            ctrl.AddParameter("State", AnimatorControllerParameterType.Int);
            ctrl.AddParameter("Telegraph", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsAttacking", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsKneeling", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Slash", AnimatorControllerParameterType.Trigger);

            var sm = ctrl.layers[0].stateMachine;
            var sWalk = AddState(sm, "PatrolWalk", cWalk, new Vector3(260, 120));
            var sTele = AddState(sm, "ChargeTelegraph", cTele, new Vector3(520, 40));
            var sSpr = AddState(sm, "ChargeSprint", cSprint, new Vector3(760, 40));
            var sSl = AddState(sm, "SwordSlash", cSlash, new Vector3(760, 180));
            var sBack = AddState(sm, "BackAway", cBack, new Vector3(260, 240));
            var sStag = AddState(sm, "Stagger", cStag, new Vector3(520, 240));
            var sKneel = AddState(sm, "KneelSilent", cKneel, new Vector3(20, 120));
            sm.defaultState = sWalk;

            AnyTrans(sm, sKneel, 0.12f, false, ("IsKneeling", AnimatorConditionMode.If, 0));
            AnyTrans(sm, sWalk, 0.10f, false, ("IsKneeling", AnimatorConditionMode.IfNot, 0), ("State", AnimatorConditionMode.Equals, 0));
            AnyTrans(sm, sTele, 0.05f, false, ("IsKneeling", AnimatorConditionMode.IfNot, 0), ("State", AnimatorConditionMode.Equals, 1), ("Telegraph", AnimatorConditionMode.If, 0));
            AnyTrans(sm, sSpr, 0.06f, false, ("IsKneeling", AnimatorConditionMode.IfNot, 0), ("State", AnimatorConditionMode.Equals, 1), ("Telegraph", AnimatorConditionMode.IfNot, 0), ("IsAttacking", AnimatorConditionMode.IfNot, 0));
            Trans(sTele, sSpr, 0.06f, ("Telegraph", AnimatorConditionMode.IfNot, 0));
            AnyTrans(sm, sSl, 0.03f, true, ("IsKneeling", AnimatorConditionMode.IfNot, 0), ("Slash", AnimatorConditionMode.If, 0));
            ExitTrans(sSl, sSpr, 0.90f, 0.06f);
            AnyTrans(sm, sBack, 0.08f, false, ("IsKneeling", AnimatorConditionMode.IfNot, 0), ("State", AnimatorConditionMode.Equals, 2));
            AnyTrans(sm, sStag, 0.06f, false, ("IsKneeling", AnimatorConditionMode.IfNot, 0), ("State", AnimatorConditionMode.Greater, 2));
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        // =====================================================================
        // 3. ABYSS KNIGHT (17-bone Artorias 3D skinned rig — 7 clips!)
        // =====================================================================
        static RuntimeAnimatorController BuildKnightController() => BuildArtoriasStyleController(AnimRoot + "/Knight", "AbyssKnight", isBoss: false);
        static RuntimeAnimatorController BuildBossController() => BuildArtoriasStyleController(AnimRoot + "/Boss", "HollowSovereign", isBoss: true);

        static RuntimeAnimatorController BuildArtoriasStyleController(string dir, string prefix, bool isBoss)
        {
            EnsureDir(dir);
            const string pelv = "Bone_Pelvis";
            const string sp = pelv + "/Bone_Spine";
            const string ch = sp + "/Bone_Chest";
            const string hd = ch + "/Bone_Neck/Bone_Head";
            const string pl = hd + "/Bone_Plume";
            const string clk = ch + "/Bone_Cloak";
            const string aLU = ch + "/Bone_ArmL_Upper";
            const string aLF = aLU + "/Bone_ArmL_Fore";
            const string aRU = ch + "/Bone_ArmR_Upper";
            const string aRF = aRU + "/Bone_ArmR_Fore";
            const string sw = aRF + "/Bone_Sword";
            const string lLU = pelv + "/Bone_LegL_Upper";
            const string lLL = lLU + "/Bone_LegL_Lower";
            const string lRU = pelv + "/Bone_LegR_Upper";
            const string lRL = lRU + "/Bone_LegR_Lower";
            const string tas = pelv + "/Bone_Tasset";
            Vector3 pRest = new Vector3(0f, 0.499f, 0f);

            var cIdle = SampleClip($"{dir}/{prefix}_Idle.anim", 2.0f, 12, true, (c, t, u) =>
            {
                float br = Mathf.Sin(u * Mathf.PI * 2f);
                AddPos(c, pelv, t, pRest);
                AddRot(c, sp, t, new Vector3(-8f + br * 1.5f, 0, 0));
                AddRot(c, ch, t, new Vector3(-6f, 12f, 0));
                AddRot(c, hd, t, new Vector3(8f, -10f + Mathf.Cos(u * Mathf.PI * 2f) * 5f, 0));
                AddRot(c, pl, t, new Vector3(-14f + Mathf.Sin(u * Mathf.PI * 4f) * 8f, 0, 0));
                AddRot(c, clk, t, new Vector3(-12f + Mathf.Cos(u * Mathf.PI * 4f) * 6f, 0, 0));
                AddRot(c, aLU, t, new Vector3(0, 14f, -64f + br * 2f));
                AddRot(c, aLF, t, new Vector3(0, 28f, -12f));
                AddRot(c, aRU, t, new Vector3(0, -14f, 58f - br * 2f));
                AddRot(c, aRF, t, new Vector3(0, -24f, 12f));
                AddRot(c, sw, t, new Vector3(22f, 0, 0));
                AddRot(c, lLU, t, new Vector3(8f, 0, -3f)); AddRot(c, lLL, t, new Vector3(-10f, 0, 0));
                AddRot(c, lRU, t, new Vector3(-8f, 0, 3f)); AddRot(c, lRL, t, new Vector3(-10f, 0, 0));
                AddRot(c, tas, t, new Vector3(-6f, 0, 0));
            });

            var cWalk = SampleClip($"{dir}/{prefix}_Walk.anim", 0.96f, 14, true, (c, t, u) =>
            {
                float p = u * Mathf.PI * 2f;
                float s = Mathf.Sin(p), cs = Mathf.Cos(p);
                AddPos(c, pelv, t, pRest + new Vector3(0, Mathf.Abs(cs) * 0.018f, 0));
                AddRot(c, sp, t, new Vector3(-14f, -s * 6f, 0));
                AddRot(c, ch, t, new Vector3(-10f, s * 10f + 10f, 0));
                AddRot(c, hd, t, new Vector3(12f, -10f - s * 5f, 0));
                AddRot(c, pl, t, new Vector3(-30f + cs * 8f, 0, 0));
                AddRot(c, clk, t, new Vector3(-26f + s * 6f, 0, 0));
                AddRot(c, aLU, t, new Vector3(0, 14f - s * 20f, -62f));
                AddRot(c, aLF, t, new Vector3(0, 30f, -10f));
                AddRot(c, aRU, t, new Vector3(0, -10f + s * 18f, 58f));
                AddRot(c, aRF, t, new Vector3(0, -22f, 10f));
                AddRot(c, sw, t, new Vector3(24f + s * 8f, 0, 0));
                AddRot(c, lLU, t, new Vector3(s * 26f, 0, -2f));
                AddRot(c, lLL, t, new Vector3(-Mathf.Max(0, -s) * 26f - 6f, 0, 0));
                AddRot(c, lRU, t, new Vector3(-s * 26f, 0, 2f));
                AddRot(c, lRL, t, new Vector3(-Mathf.Max(0, s) * 26f - 6f, 0, 0));
                AddRot(c, tas, t, new Vector3(-12f, 0, 0));
            });

            var cRun = SampleClip($"{dir}/{prefix}_Run.anim", 0.50f, 14, true, (c, t, u) =>
            {
                float p = u * Mathf.PI * 2f;
                float s = Mathf.Sin(p), cs = Mathf.Cos(p);
                AddPos(c, pelv, t, pRest + new Vector3(0, Mathf.Abs(cs) * 0.032f - 0.025f, 0));
                AddRot(c, sp, t, new Vector3(-18f, -s * 10f, 0));
                AddRot(c, ch, t, new Vector3(-14f, s * 14f + 8f, 0));
                AddRot(c, hd, t, new Vector3(20f, -8f, 0));
                AddRot(c, pl, t, new Vector3(-44f + cs * 8f, 0, 0));
                AddRot(c, clk, t, new Vector3(-38f + cs * 10f, 0, 0));
                AddRot(c, aLU, t, new Vector3(0, -s * 38f + 16f, -54f));
                AddRot(c, aLF, t, new Vector3(0, 44f, 0));
                AddRot(c, aRU, t, new Vector3(0, 28f + s * 14f, 46f));
                AddRot(c, aRF, t, new Vector3(0, -18f, 8f));
                AddRot(c, sw, t, new Vector3(30f, 0, 0));
                AddRot(c, lLU, t, new Vector3(s * 42f, 0, 0));
                AddRot(c, lLL, t, new Vector3(-Mathf.Max(0, -s) * 44f - 10f, 0, 0));
                AddRot(c, lRU, t, new Vector3(-s * 42f, 0, 0));
                AddRot(c, lRL, t, new Vector3(-Mathf.Max(0, s) * 44f - 10f, 0, 0));
                AddRot(c, tas, t, new Vector3(-22f, 0, 0));
            });

            var cOrbCharge = SampleClip($"{dir}/{prefix}_OrbCharge.anim", 0.58f, 12, false, (c, t, u) =>
            {
                float e = Mathf.SmoothStep(0f, 1f, u);
                float tr = Mathf.Sin(u * Mathf.PI * 10f) * 3.5f * e;
                AddPos(c, pelv, t, pRest + new Vector3(0, -0.025f * e, 0));
                AddRot(c, sp, t, new Vector3(10f * e, -22f * e, 0));
                AddRot(c, ch, t, new Vector3(8f * e, -24f * e, 0));
                AddRot(c, hd, t, new Vector3(-10f * e, 36f * e, 0));
                AddRot(c, aLU, t, new Vector3(tr, -28f * e + 10f, Mathf.Lerp(-55f, 18f, e)));
                AddRot(c, aLF, t, new Vector3(0, 44f * e, 20f * e));
                AddRot(c, aRU, t, new Vector3(0, 28f * e, 60f));
                AddRot(c, aRF, t, new Vector3(0, -18f, 10f));
                AddRot(c, sw, t, new Vector3(32f, 0, 0));
                AddRot(c, lLU, t, new Vector3(-18f * e, 0, -5f)); AddRot(c, lLL, t, new Vector3(-22f * e, 0, 0));
                AddRot(c, lRU, t, new Vector3(22f * e, 0, 5f)); AddRot(c, lRL, t, new Vector3(-22f * e, 0, 0));
                AddRot(c, pl, t, new Vector3(-26f - 16f * e, 0, 0));
                AddRot(c, clk, t, new Vector3(-22f - 18f * e, 0, 0));
            });

            var cOrbThrow = SampleClip($"{dir}/{prefix}_OrbThrow.anim", 0.34f, 10, false, (c, t, u) =>
            {
                float e = 1f - Mathf.Pow(1f - u, 3f);
                AddPos(c, pelv, t, pRest + new Vector3(0, -0.032f, 0));
                AddRot(c, sp, t, new Vector3(Mathf.Lerp(10f, -22f, e), Mathf.Lerp(-22f, 18f, e), 0));
                AddRot(c, ch, t, new Vector3(Mathf.Lerp(8f, -16f, e), Mathf.Lerp(-24f, 28f, e), 0));
                AddRot(c, hd, t, new Vector3(Mathf.Lerp(-10f, 26f, e), Mathf.Lerp(36f, -38f, e), 0));
                AddRot(c, aLU, t, new Vector3(0, Mathf.Lerp(-18f, 84f, e), Mathf.Lerp(18f, -6f, e)));
                AddRot(c, aLF, t, new Vector3(0, Mathf.Lerp(44f, 8f, e), 0));
                AddRot(c, aRU, t, new Vector3(0, 38f, 56f));
                AddRot(c, sw, t, new Vector3(28f, 0, 0));
                AddRot(c, lLU, t, new Vector3(-26f, 0, 0)); AddRot(c, lLL, t, new Vector3(-18f, 0, 0));
                AddRot(c, lRU, t, new Vector3(34f, 0, 0)); AddRot(c, lRL, t, new Vector3(-28f, 0, 0));
                AddRot(c, pl, t, new Vector3(-48f, 0, 0));
                AddRot(c, clk, t, new Vector3(-42f, 0, 0));
            });

            var cSlash = SampleClip($"{dir}/{prefix}_Slash.anim", 0.32f, 12, false, (c, t, u) =>
            {
                float e = u * u * (3f - 2f * u);
                AddPos(c, pelv, t, pRest + new Vector3(0, -0.038f, 0));
                AddRot(c, sp, t, new Vector3(Mathf.Lerp(12f, -24f, e), Mathf.Lerp(24f, -26f, e), 0));
                AddRot(c, ch, t, new Vector3(Mathf.Lerp(10f, -18f, e), Mathf.Lerp(28f, -32f, e), 0));
                AddRot(c, hd, t, new Vector3(Mathf.Lerp(-14f, 26f, e), Mathf.Lerp(-32f, 36f, e), 0));
                AddRot(c, aRU, t, new Vector3(0, Mathf.Lerp(-30f, -86f, e), Mathf.Lerp(-55f, 48f, e)));
                AddRot(c, aRF, t, new Vector3(0, -22f, 0));
                AddRot(c, sw, t, new Vector3(Mathf.Lerp(-28f, 24f, e), 0, 0));
                AddRot(c, aLU, t, new Vector3(0, -36f, -44f));
                AddRot(c, lLU, t, new Vector3(34f, 0, 0)); AddRot(c, lLL, t, new Vector3(-24f, 0, 0));
                AddRot(c, lRU, t, new Vector3(-30f, 0, 0)); AddRot(c, lRL, t, new Vector3(-22f, 0, 0));
                AddRot(c, pl, t, new Vector3(-52f, 0, 0));
                AddRot(c, clk, t, new Vector3(-46f, 0, 0));
            });

            var cStag = SampleClip($"{dir}/{prefix}_Stagger.anim", 0.36f, 10, true, (c, t, u) =>
            {
                float sh = Mathf.Sin(u * Mathf.PI * 4f) * 4f;
                AddPos(c, pelv, t, pRest + new Vector3(0, -0.09f, 0));
                AddRot(c, sp, t, new Vector3(-28f, sh, 0));
                AddRot(c, ch, t, new Vector3(-20f, -sh, 0));
                AddRot(c, hd, t, new Vector3(-18f, sh * 1.4f, 8f));
                AddRot(c, aLU, t, new Vector3(0, 24f, -76f));
                AddRot(c, aRU, t, new Vector3(0, -16f, 74f));
                AddRot(c, sw, t, new Vector3(38f, 0, 0));
                AddRot(c, lLU, t, new Vector3(28f, 0, -6f)); AddRot(c, lLL, t, new Vector3(-42f, 0, 0));
                AddRot(c, lRU, t, new Vector3(-14f, 0, 6f)); AddRot(c, lRL, t, new Vector3(-34f, 0, 0));
            });

            var cBack = SampleClip($"{dir}/{prefix}_BackAway.anim", 0.60f, 10, true, (c, t, u) =>
            {
                float s = Mathf.Sin(u * Mathf.PI * 2f);
                AddPos(c, pelv, t, pRest);
                AddRot(c, sp, t, new Vector3(8f, 0, 0));
                AddRot(c, ch, t, new Vector3(6f, 18f, 0));
                AddRot(c, aRU, t, new Vector3(0, -58f, 18f));
                AddRot(c, aRF, t, new Vector3(0, -48f, -14f));
                AddRot(c, aLU, t, new Vector3(0, 52f, -22f));
                AddRot(c, lLU, t, new Vector3(-s * 20f, 0, 0));
                AddRot(c, lRU, t, new Vector3(s * 20f, 0, 0));
            });

            var ctrl = ResetController($"{dir}/{prefix}.controller");
            ctrl.AddParameter("State", AnimatorControllerParameterType.Int);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Telegraph", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("OrbFired", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsAttacking", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);

            var sm = ctrl.layers[0].stateMachine;
            var sIdle = AddState(sm, "Idle", cIdle, new Vector3(240, 120));
            var sWalk = AddState(sm, "Walk", cWalk, new Vector3(480, 120));
            var sRun = AddState(sm, "Run", cRun, new Vector3(480, 10));
            var sSl = AddState(sm, "SwordSlash", cSlash, new Vector3(720, 10));
            var sOC = AddState(sm, "OrbCharge", cOrbCharge, new Vector3(480, 230));
            var sOT = AddState(sm, "OrbThrow", cOrbThrow, new Vector3(720, 230));
            var sBk = AddState(sm, "BackAway", cBack, new Vector3(240, 240));
            var sSt = AddState(sm, "Stagger", cStag, new Vector3(240, 340));
            sm.defaultState = sIdle;

            if (!isBoss)
            {
                Trans(sIdle, sWalk, 0.10f, ("Speed", AnimatorConditionMode.Greater, 0.3f));
                Trans(sWalk, sIdle, 0.12f, ("Speed", AnimatorConditionMode.Less, 0.25f));
                AnyTrans(sm, sIdle, 0.12f, false, ("State", AnimatorConditionMode.Equals, 0), ("Speed", AnimatorConditionMode.Less, 0.25f));
                AnyTrans(sm, sWalk, 0.10f, false, ("State", AnimatorConditionMode.Equals, 0), ("Speed", AnimatorConditionMode.Greater, 0.3f));
                AnyTrans(sm, sOC, 0.06f, false, ("State", AnimatorConditionMode.Equals, 1), ("OrbFired", AnimatorConditionMode.IfNot, 0));
                Trans(sOC, sOT, 0.04f, ("OrbFired", AnimatorConditionMode.If, 0));
                ExitTrans(sOT, sIdle, 0.90f, 0.08f);
                AnyTrans(sm, sRun, 0.06f, false, ("State", AnimatorConditionMode.Equals, 2), ("IsAttacking", AnimatorConditionMode.IfNot, 0));
                AnyTrans(sm, sSl, 0.03f, true, ("Attack", AnimatorConditionMode.If, 0));
                ExitTrans(sSl, sRun, 0.90f, 0.06f);
                AnyTrans(sm, sBk, 0.08f, false, ("State", AnimatorConditionMode.Equals, 3));
                AnyTrans(sm, sSt, 0.06f, false, ("State", AnimatorConditionMode.Greater, 3));
            }
            else
            {
                // Extra dramatic Final Boss clips: PhaseRoar, LeapSlam, DefeatKneel!
                var cRoar = SampleClip($"{dir}/{prefix}_PhaseRoar.anim", 0.95f, 14, false, (c, t, u) =>
                {
                    float r = Mathf.Sin(u * Mathf.PI);
                    AddPos(c, pelv, t, pRest + new Vector3(0, -0.05f * (1f - r) + 0.02f * r, 0));
                    AddRot(c, sp, t, new Vector3(24f * r, 0, 0));
                    AddRot(c, ch, t, new Vector3(18f * r, 0, 0));
                    AddRot(c, hd, t, new Vector3(28f * r, 0, 0));
                    AddRot(c, aLU, t, new Vector3(0, -34f * r, Mathf.Lerp(-55f, 38f, r)));
                    AddRot(c, aRU, t, new Vector3(0, 34f * r, Mathf.Lerp(55f, -42f, r)));
                    AddRot(c, sw, t, new Vector3(-36f * r, 0, 0));
                    AddRot(c, pl, t, new Vector3(-56f * r - 12f, 0, 0));
                    AddRot(c, clk, t, new Vector3(-50f * r - 10f, 0, 0));
                    AddRot(c, lLU, t, new Vector3(18f, 0, -10f)); AddRot(c, lLL, t, new Vector3(-24f, 0, 0));
                    AddRot(c, lRU, t, new Vector3(-18f, 0, 10f)); AddRot(c, lRL, t, new Vector3(-24f, 0, 0));
                });

                var cSlam = SampleClip($"{dir}/{prefix}_LeapSlam.anim", 0.78f, 14, false, (c, t, u) =>
                {
                    float e = u < 0.6f ? 0f : (u - 0.6f) / 0.4f;
                    AddPos(c, pelv, t, pRest + new Vector3(0, u < 0.6f ? 0.04f : -0.10f * e, 0));
                    AddRot(c, sp, t, new Vector3(Mathf.Lerp(26f, -34f, e), 0, 0));
                    AddRot(c, ch, t, new Vector3(Mathf.Lerp(18f, -24f, e), 0, 0));
                    AddRot(c, hd, t, new Vector3(Mathf.Lerp(-16f, 22f, e), 0, 0));
                    AddRot(c, aRU, t, new Vector3(-20f, Mathf.Lerp(-20f, -88f, e), Mathf.Lerp(-76f, 44f, e)));
                    AddRot(c, aLU, t, new Vector3(-16f, Mathf.Lerp(20f, 76f, e), Mathf.Lerp(62f, -40f, e)));
                    AddRot(c, sw, t, new Vector3(Mathf.Lerp(-44f, 34f, e), 0, 0));
                    AddRot(c, pl, t, new Vector3(-58f, 0, 0));
                    AddRot(c, clk, t, new Vector3(-54f, 0, 0));
                    AddRot(c, lLU, t, new Vector3(Mathf.Lerp(-24f, 38f, e), 0, 0));
                    AddRot(c, lLL, t, new Vector3(Mathf.Lerp(-36f, -44f, e), 0, 0));
                    AddRot(c, lRU, t, new Vector3(Mathf.Lerp(20f, -28f, e), 0, 0));
                    AddRot(c, lRL, t, new Vector3(-34f, 0, 0));
                });

                var cKneel = SampleClip($"{dir}/{prefix}_Kneel.anim", 1.8f, 10, true, (c, t, u) =>
                {
                    float br = Mathf.Sin(u * Mathf.PI * 2f);
                    AddPos(c, pelv, t, pRest + new Vector3(0, -0.17f + br * 0.008f, 0));
                    AddRot(c, sp, t, new Vector3(-26f + br * 1.5f, 0, 0));
                    AddRot(c, ch, t, new Vector3(-18f, 0, 0));
                    AddRot(c, hd, t, new Vector3(-30f, 0, 0));
                    AddRot(c, aLU, t, new Vector3(0, 32f, -66f));
                    AddRot(c, aRU, t, new Vector3(0, -42f, 52f));
                    AddRot(c, sw, t, new Vector3(68f, 0, 0)); // greatsword planted vertically into the Heart Tree!
                    AddRot(c, lLU, t, new Vector3(58f, 0, -4f)); AddRot(c, lLL, t, new Vector3(-84f, 0, 0));
                    AddRot(c, lRU, t, new Vector3(-24f, 0, 4f)); AddRot(c, lRL, t, new Vector3(-68f, 0, 0));
                    AddRot(c, pl, t, new Vector3(-16f + br * 4f, 0, 0));
                    AddRot(c, clk, t, new Vector3(-14f, 0, 0));
                });

                var sRoar = AddState(sm, "PhaseRoar", cRoar, new Vector3(240, -90));
                var sSlam = AddState(sm, "LeapSlam", cSlam, new Vector3(480, -90));
                var sKneel = AddState(sm, "Kneel", cKneel, new Vector3(0, 120));
                sm.defaultState = sKneel;

                // Boss State ints: 0=DormantKneel, 1=Idle/Stalk, 2=PhaseRoar, 3=Charge/Slash, 4=OrbCharge/Throw, 5=LeapSlam, 6=Stagger, 7=DefeatedKneel
                AnyTrans(sm, sKneel, 0.14f, false, ("State", AnimatorConditionMode.Equals, 0));
                AnyTrans(sm, sKneel, 0.20f, false, ("State", AnimatorConditionMode.Equals, 7));
                AnyTrans(sm, sIdle, 0.12f, false, ("State", AnimatorConditionMode.Equals, 1), ("Speed", AnimatorConditionMode.Less, 0.4f));
                AnyTrans(sm, sWalk, 0.10f, false, ("State", AnimatorConditionMode.Equals, 1), ("Speed", AnimatorConditionMode.Greater, 0.4f));
                AnyTrans(sm, sRoar, 0.08f, false, ("State", AnimatorConditionMode.Equals, 2));
                AnyTrans(sm, sRun, 0.06f, false, ("State", AnimatorConditionMode.Equals, 3), ("IsAttacking", AnimatorConditionMode.IfNot, 0));
                AnyTrans(sm, sSl, 0.03f, true, ("Attack", AnimatorConditionMode.If, 0));
                ExitTrans(sSl, sIdle, 0.90f, 0.08f);
                AnyTrans(sm, sOC, 0.06f, false, ("State", AnimatorConditionMode.Equals, 4), ("OrbFired", AnimatorConditionMode.IfNot, 0));
                Trans(sOC, sOT, 0.04f, ("OrbFired", AnimatorConditionMode.If, 0));
                ExitTrans(sOT, sIdle, 0.90f, 0.08f);
                AnyTrans(sm, sSlam, 0.06f, false, ("State", AnimatorConditionMode.Equals, 5));
                AnyTrans(sm, sSt, 0.06f, false, ("State", AnimatorConditionMode.Equals, 6));
            }

            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        // =====================================================================
        // 4. GREAT GREY WOLF (16-bone Sif quadruped skinned rig — 7 clips!)
        // =====================================================================
        static RuntimeAnimatorController BuildWolfController()
        {
            string dir = AnimRoot + "/Wolf";
            EnsureDir(dir);
            const string pelv = "Bone_Pelvis";
            const string sp = pelv + "/Bone_Spine";
            const string ch = sp + "/Bone_Chest";
            const string nk = ch + "/Bone_Neck";
            const string hd = nk + "/Bone_Head";
            const string jw = hd + "/Bone_Jaw";
            const string tB = pelv + "/Bone_TailBase";
            const string tT = tB + "/Bone_TailTip";
            const string fLU = ch + "/Bone_FrontL_Upper";
            const string fLL = fLU + "/Bone_FrontL_Lower";
            const string fRU = ch + "/Bone_FrontR_Upper";
            const string fRL = fRU + "/Bone_FrontR_Lower";
            const string bLU = pelv + "/Bone_BackL_Upper";
            const string bLL = bLU + "/Bone_BackL_Lower";
            const string bRU = pelv + "/Bone_BackR_Upper";
            const string bRL = bRU + "/Bone_BackR_Lower";
            Vector3 pRest = new Vector3(0f, 0.710f, 0.158f);

            var cIdle = SampleClip(dir + "/Wolf_Idle.anim", 1.8f, 12, true, (c, t, u) =>
            {
                float br = Mathf.Sin(u * Mathf.PI * 2f);
                float pt = Mathf.Max(0f, Mathf.Sin(u * Mathf.PI * 6f));
                AddPos(c, pelv, t, pRest + new Vector3(0, -0.01f + br * 0.006f, 0));
                AddRot(c, pelv, t, new Vector3(2f + br * 0.8f, 0, 0));
                AddRot(c, sp, t, new Vector3(-2f + br * 1.4f, 0, 0));
                AddRot(c, nk, t, new Vector3(4f + br * 1.5f, Mathf.Sin(u * Mathf.PI * 2f) * 6f, 0));
                AddRot(c, hd, t, new Vector3(-3f, 0, Mathf.Cos(u * Mathf.PI * 2f) * 2f));
                AddRot(c, jw, t, new Vector3(-4f - pt * 4.5f, 0, 0));
                AddRot(c, tB, t, new Vector3(22f + br * 4f, Mathf.Sin(u * Mathf.PI * 2f) * 9f, 0));
                AddRot(c, tT, t, new Vector3(-12f, Mathf.Cos(u * Mathf.PI * 2f) * 11f, 0));
                AddRot(c, fLU, t, new Vector3(3f, 0, 0)); AddRot(c, fLL, t, new Vector3(-4f, 0, 0));
                AddRot(c, fRU, t, new Vector3(-3f, 0, 0)); AddRot(c, fRL, t, new Vector3(-3f, 0, 0));
                AddRot(c, bLU, t, new Vector3(7f, 0, 0)); AddRot(c, bLL, t, new Vector3(-11f, 0, 0));
                AddRot(c, bRU, t, new Vector3(4f, 0, 0)); AddRot(c, bRL, t, new Vector3(-9f, 0, 0));
            });

            var cTrot = SampleClip(dir + "/Wolf_Trot.anim", 0.56f, 14, true, (c, t, u) =>
            {
                float p = u * Mathf.PI * 2f;
                float s = Mathf.Sin(p), cs = Mathf.Cos(p);
                float bR = Mathf.Sin(p - 0.22f), bL = -bR;
                AddPos(c, pelv, t, pRest + new Vector3(0, Mathf.Abs(cs) * 0.022f - 0.015f, 0));
                AddRot(c, pelv, t, new Vector3(cs * 2.5f, -s * 3.5f, s * 2.5f));
                AddRot(c, sp, t, new Vector3(-cs * 3.2f, s * 5f, 0));
                AddRot(c, ch, t, new Vector3(cs * 2.2f, -s * 4f, -s * 2f));
                AddRot(c, nk, t, new Vector3(-6f - cs * 3.5f, 0, 0));
                AddRot(c, hd, t, new Vector3(7f + cs * 2.8f, 0, 0));
                AddRot(c, jw, t, new Vector3(-7f, 0, 0));
                AddRot(c, tB, t, new Vector3(14f + cs * 4f, -s * 9f, 0));
                AddRot(c, tT, t, new Vector3(-10f - cs * 6f, -s * 12f, 0));
                AddRot(c, fLU, t, new Vector3(s * 26f + 2f, 0, 0));
                AddRot(c, fLL, t, new Vector3(-Mathf.Pow(Mathf.Clamp01(cs), 1.4f) * 34f - 4f, 0, 0));
                AddRot(c, fRU, t, new Vector3(-s * 26f + 2f, 0, 0));
                AddRot(c, fRL, t, new Vector3(-Mathf.Pow(Mathf.Clamp01(-cs), 1.4f) * 34f - 4f, 0, 0));
                AddRot(c, bLU, t, new Vector3(bL * 24f + 6f, 0, 0));
                AddRot(c, bLL, t, new Vector3(-Mathf.Pow(Mathf.Clamp01(-Mathf.Cos(p - 0.22f)), 1.3f) * 28f - 10f, 0, 0));
                AddRot(c, bRU, t, new Vector3(bR * 24f + 6f, 0, 0));
                AddRot(c, bRL, t, new Vector3(-Mathf.Pow(Mathf.Clamp01(Mathf.Cos(p - 0.22f)), 1.3f) * 28f - 10f, 0, 0));
            });

            var cCrouch = SampleClip(dir + "/Wolf_PounceCrouch.anim", 0.28f, 8, true, (c, t, u) =>
            {
                float sn = Mathf.Sin(u * Mathf.PI * 6f) * 2.5f;
                AddPos(c, pelv, t, pRest + new Vector3(0, -0.105f, 0));
                AddRot(c, pelv, t, new Vector3(-12f, 0, 0));
                AddRot(c, sp, t, new Vector3(8f, 0, 0));
                AddRot(c, ch, t, new Vector3(10f, 0, 0));
                AddRot(c, nk, t, new Vector3(-22f, 0, 0));
                AddRot(c, hd, t, new Vector3(24f, 0, sn * 0.5f));
                AddRot(c, jw, t, new Vector3(-32f - Mathf.Abs(sn), 0, 0));
                AddRot(c, tB, t, new Vector3(-8f, sn * 2f, 0));
                AddRot(c, fLU, t, new Vector3(32f, 0, 0)); AddRot(c, fLL, t, new Vector3(-42f, 0, 0));
                AddRot(c, fRU, t, new Vector3(24f, 0, 0)); AddRot(c, fRL, t, new Vector3(-38f, 0, 0));
                AddRot(c, bLU, t, new Vector3(36f, 0, 0)); AddRot(c, bLL, t, new Vector3(-48f, 0, 0));
                AddRot(c, bRU, t, new Vector3(32f, 0, 0)); AddRot(c, bRL, t, new Vector3(-44f, 0, 0));
            });

            var cGallop = SampleClip(dir + "/Wolf_Gallop.anim", 0.36f, 14, true, (c, t, u) =>
            {
                float p = u * Mathf.PI * 2f;
                float sFL = Mathf.Sin(p), sFR = Mathf.Sin(p - 0.48f);
                float sBR = Mathf.Sin(p + Mathf.PI + 0.12f), sBL = Mathf.Sin(p + Mathf.PI - 0.36f);
                float ext = Mathf.Sin(p - 0.22f);
                AddPos(c, pelv, t, pRest + new Vector3(0, Mathf.Max(0, ext) * 0.08f - 0.025f, 0));
                AddRot(c, pelv, t, new Vector3(-ext * 12f, 0, 0));
                AddRot(c, sp, t, new Vector3(ext * 15f, 0, 0));
                AddRot(c, ch, t, new Vector3(ext * 10f, 0, 0));
                AddRot(c, nk, t, new Vector3(-ext * 12f - 8f, 0, 0));
                AddRot(c, hd, t, new Vector3(ext * 8f + 10f, 0, 0));
                AddRot(c, jw, t, new Vector3(-20f - Mathf.Max(0, ext) * 10f, 0, 0));
                AddRot(c, tB, t, new Vector3(-8f - ext * 12f, 0, 0));
                AddRot(c, tT, t, new Vector3(-6f - Mathf.Sin(p - 0.65f) * 16f, 0, 0));
                AddRot(c, fLU, t, new Vector3(sFL * 44f + 4f, 0, 0));
                AddRot(c, fLL, t, new Vector3(-Mathf.Lerp(10f, 44f, Mathf.Clamp01((-sFL + 0.4f) * 0.8f)), 0, 0));
                AddRot(c, fRU, t, new Vector3(sFR * 42f + 4f, 0, 0));
                AddRot(c, fRL, t, new Vector3(-Mathf.Lerp(10f, 44f, Mathf.Clamp01((-sFR + 0.4f) * 0.8f)), 0, 0));
                AddRot(c, bLU, t, new Vector3(sBL * 44f, 0, 0));
                AddRot(c, bLL, t, new Vector3(sBL < -0.15f ? 16f * (-sBL) : -34f * Mathf.Clamp01(sBL + 0.2f) - 6f, 0, 0));
                AddRot(c, bRU, t, new Vector3(sBR * 42f, 0, 0));
                AddRot(c, bRL, t, new Vector3(sBR < -0.15f ? 14f * (-sBR) : -32f * Mathf.Clamp01(sBR + 0.2f) - 6f, 0, 0));
            });

            var cBite = SampleClip(dir + "/Wolf_LungeBite.anim", 0.30f, 12, false, (c, t, u) =>
            {
                float arc = Mathf.Sin(u * Mathf.PI);
                AddPos(c, pelv, t, pRest + new Vector3(0, 0.14f * arc, 0));
                AddRot(c, pelv, t, new Vector3(Mathf.Lerp(-16f, 12f, u), 0, 0));
                AddRot(c, sp, t, new Vector3(Mathf.Lerp(14f, -6f, u), 0, 0));
                AddRot(c, nk, t, new Vector3(-10f, 0, 0));
                AddRot(c, hd, t, new Vector3(12f, 0, 0));
                AddRot(c, jw, t, new Vector3(u < 0.55f ? -42f : Mathf.Lerp(-42f, -2f, (u - 0.55f) / 0.45f), 0, 0));
                AddRot(c, fLU, t, new Vector3(52f, 0, 0)); AddRot(c, fLL, t, new Vector3(-12f, 0, 0));
                AddRot(c, fRU, t, new Vector3(44f, 0, 0)); AddRot(c, fRL, t, new Vector3(-16f, 0, 0));
                AddRot(c, bLU, t, new Vector3(-48f, 0, 0)); AddRot(c, bLL, t, new Vector3(18f, 0, 0));
                AddRot(c, bRU, t, new Vector3(-42f, 0, 0)); AddRot(c, bRL, t, new Vector3(14f, 0, 0));
                AddRot(c, tB, t, new Vector3(-18f + u * 14f, 0, 0));
            });

            var cBack = SampleClip(dir + "/Wolf_BackAway.anim", 0.52f, 10, true, (c, t, u) =>
            {
                float s = Mathf.Sin(u * Mathf.PI * 2f);
                AddPos(c, pelv, t, pRest + new Vector3(0, -0.04f, 0));
                AddRot(c, nk, t, new Vector3(-14f, 0, 0));
                AddRot(c, hd, t, new Vector3(14f, 0, 0));
                AddRot(c, jw, t, new Vector3(-22f, 0, 0));
                AddRot(c, tB, t, new Vector3(34f, 0, 0));
                AddRot(c, fLU, t, new Vector3(-s * 20f, 0, 0)); AddRot(c, fRU, t, new Vector3(s * 20f, 0, 0));
                AddRot(c, bLU, t, new Vector3(s * 18f + 6f, 0, 0)); AddRot(c, bRU, t, new Vector3(-s * 18f + 6f, 0, 0));
            });

            var cStag = SampleClip(dir + "/Wolf_Stagger.anim", 0.34f, 10, true, (c, t, u) =>
            {
                float sh = Mathf.Sin(u * Mathf.PI * 4f) * 4.5f;
                AddPos(c, pelv, t, pRest + new Vector3(0, -0.085f, 0));
                AddRot(c, sp, t, new Vector3(-10f, sh, 0));
                AddRot(c, nk, t, new Vector3(-26f, -sh, 0));
                AddRot(c, hd, t, new Vector3(-12f, sh, 10f));
                AddRot(c, jw, t, new Vector3(-22f, 0, 0));
                AddRot(c, tB, t, new Vector3(40f, 0, 0));
                AddRot(c, fLU, t, new Vector3(18f, 0, 0)); AddRot(c, fLL, t, new Vector3(-38f, 0, 0));
                AddRot(c, fRU, t, new Vector3(-8f, 0, 0)); AddRot(c, fRL, t, new Vector3(-32f, 0, 0));
            });

            var ctrl = ResetController(dir + "/GreatGreyWolf.controller");
            ctrl.AddParameter("State", AnimatorControllerParameterType.Int);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Telegraph", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("OrbFired", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsAttacking", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);

            var sm = ctrl.layers[0].stateMachine;
            var sIdle = AddState(sm, "Idle", cIdle, new Vector3(240, 120));
            var sTrot = AddState(sm, "Trot", cTrot, new Vector3(480, 120));
            var sCrouch = AddState(sm, "PounceCrouch", cCrouch, new Vector3(480, 10));
            var sGal = AddState(sm, "Gallop", cGallop, new Vector3(720, 10));
            var sBite = AddState(sm, "LungeBite", cBite, new Vector3(720, 120));
            var sBack = AddState(sm, "BackAway", cBack, new Vector3(240, 230));
            var sStag = AddState(sm, "Stagger", cStag, new Vector3(480, 230));
            sm.defaultState = sIdle;

            Trans(sIdle, sTrot, 0.10f, ("Speed", AnimatorConditionMode.Greater, 0.25f));
            Trans(sTrot, sIdle, 0.12f, ("Speed", AnimatorConditionMode.Less, 0.20f));
            AnyTrans(sm, sIdle, 0.10f, false, ("State", AnimatorConditionMode.Equals, 0), ("Speed", AnimatorConditionMode.Less, 0.20f));
            AnyTrans(sm, sTrot, 0.10f, false, ("State", AnimatorConditionMode.Equals, 0), ("Speed", AnimatorConditionMode.Greater, 0.25f));
            AnyTrans(sm, sCrouch, 0.05f, false, ("State", AnimatorConditionMode.Equals, 2), ("Telegraph", AnimatorConditionMode.If, 0));
            AnyTrans(sm, sGal, 0.05f, false, ("State", AnimatorConditionMode.Equals, 2), ("Telegraph", AnimatorConditionMode.IfNot, 0), ("IsAttacking", AnimatorConditionMode.IfNot, 0));
            Trans(sCrouch, sGal, 0.05f, ("Telegraph", AnimatorConditionMode.IfNot, 0));
            AnyTrans(sm, sBite, 0.03f, true, ("Attack", AnimatorConditionMode.If, 0));
            ExitTrans(sBite, sGal, 0.90f, 0.06f);
            AnyTrans(sm, sBack, 0.08f, false, ("State", AnimatorConditionMode.Equals, 3));
            AnyTrans(sm, sStag, 0.06f, false, ("State", AnimatorConditionMode.Greater, 3));
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        // =====================================================================
        // 5-7. ZONE 3 ENEMIES (GroundHandTrap, MonsterPlant, VampireFly)
        // =====================================================================
        static RuntimeAnimatorController BuildHandTrapController()
        {
            string dir = AnimRoot + "/Zone3";
            EnsureDir(dir);

            AnimationClip MakeHandClip(string name, float dur, bool loop, float curlDeg, float writheDeg, float freqMul)
            {
                return SampleClip($"{dir}/{name}.anim", dur, 12, loop, (c, t, u) =>
                {
                    float w = u * Mathf.PI * 2f * freqMul;
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * (Mathf.PI * 2f / 12f);
                        float wr = Mathf.Sin(w + i * 1.15f) * writheDeg;
                        float tw = Mathf.Cos(w + i * 0.85f) * 14f;
                        float tilt = curlDeg + wr;
                        AddRot(c, $"Bone_Base/Bone_Arm_{i}", t, new Vector3(Mathf.Sin(a) * tilt, tw, -Mathf.Cos(a) * tilt));
                    }
                });
            }

            var cLurk = MakeHandClip("HandTrap_Lurk", 1.8f, true, 6f, 7f, 1f);
            var cTele = MakeHandClip("HandTrap_Telegraph", 0.32f, true, -14f, 14f, 2f);
            var cErupt = MakeHandClip("HandTrap_Erupt", 0.50f, true, 24f, 16f, 2f);
            var cStag = MakeHandClip("HandTrap_Stagger", 0.36f, true, -20f, 10f, 2f);

            var ctrl = ResetController(dir + "/GroundHandTrap.controller");
            ctrl.AddParameter("State", AnimatorControllerParameterType.Int);
            ctrl.AddParameter("IsRanged", AnimatorControllerParameterType.Bool);
            var sm = ctrl.layers[0].stateMachine;
            var sL = AddState(sm, "Lurk", cLurk, new Vector3(220, 120));
            var sT = AddState(sm, "Telegraph", cTele, new Vector3(460, 40));
            var sE = AddState(sm, "EruptSnatch", cErupt, new Vector3(700, 40));
            var sS = AddState(sm, "Stagger", cStag, new Vector3(460, 210));
            sm.defaultState = sL;

            AnyTrans(sm, sL, 0.14f, false, ("State", AnimatorConditionMode.Equals, 0));
            AnyTrans(sm, sL, 0.16f, false, ("State", AnimatorConditionMode.Equals, 3));
            AnyTrans(sm, sL, 0.12f, false, ("State", AnimatorConditionMode.Equals, 4));
            AnyTrans(sm, sT, 0.05f, false, ("State", AnimatorConditionMode.Equals, 1));
            AnyTrans(sm, sE, 0.04f, false, ("State", AnimatorConditionMode.Equals, 2));
            AnyTrans(sm, sS, 0.06f, false, ("State", AnimatorConditionMode.Greater, 4));
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        static RuntimeAnimatorController BuildMonsterPlantController()
        {
            string dir = AnimRoot + "/Zone3";
            EnsureDir(dir);
            const string sL = "Bone_Base/Bone_StemLow";
            const string sM = sL + "/Bone_StemMid";
            const string nk = sM + "/Bone_Neck";
            const string hd = nk + "/Bone_Head";
            const string jw = hd + "/Bone_Jaw";

            var cIdle = SampleClip(dir + "/Plant_Idle.anim", 2.2f, 14, true, (c, t, u) =>
            {
                float p = u * Mathf.PI * 2f;
                float s = Mathf.Sin(p), cs = Mathf.Cos(p);
                AddRot(c, sL, t, new Vector3(s * 5f, 0, cs * 4f));
                AddRot(c, sM, t, new Vector3(s * 8f - 4f, s * 6f, -s * 5f));
                AddRot(c, nk, t, new Vector3(-cs * 9f - 4f, 0, cs * 6f));
                AddRot(c, hd, t, new Vector3(cs * 7f, 0, 0));
                AddRot(c, jw, t, new Vector3(-6f - (0.5f + 0.5f * Mathf.Sin(p * 2f)) * 12f, 0, 0));
            });
            var cTele = SampleClip(dir + "/Plant_Telegraph.anim", 0.36f, 8, false, (c, t, u) =>
            {
                float e = Mathf.SmoothStep(0, 1, u);
                AddRot(c, sL, t, new Vector3(14f * e, 0, 0));
                AddRot(c, sM, t, new Vector3(20f * e, 0, 0));
                AddRot(c, nk, t, new Vector3(16f * e, 0, 0));
                AddRot(c, hd, t, new Vector3(-12f * e, 0, 0));
                AddRot(c, jw, t, new Vector3(-34f * e, 0, 0));
            });
            var cChomp = SampleClip(dir + "/Plant_Chomp.anim", 0.38f, 10, false, (c, t, u) =>
            {
                float e = u * u * (3f - 2f * u);
                AddRot(c, sL, t, new Vector3(Mathf.Lerp(14f, -18f, e), 0, 0));
                AddRot(c, sM, t, new Vector3(Mathf.Lerp(20f, -26f, e), 0, 0));
                AddRot(c, nk, t, new Vector3(Mathf.Lerp(16f, -22f, e), 0, 0));
                AddRot(c, hd, t, new Vector3(Mathf.Lerp(-12f, 14f, e), 0, 0));
                AddRot(c, jw, t, new Vector3(Mathf.Lerp(-34f, 12f, e), 0, 0));
            });
            var cSpit = SampleClip(dir + "/Plant_Spit.anim", 0.34f, 10, false, (c, t, u) =>
            {
                float e = Mathf.Sin(u * Mathf.PI);
                AddRot(c, sL, t, new Vector3(-16f * e, 0, 0));
                AddRot(c, sM, t, new Vector3(-24f * e, 0, 0));
                AddRot(c, nk, t, new Vector3(-18f * e, 0, 0));
                AddRot(c, hd, t, new Vector3(12f * e, 0, 0));
                AddRot(c, jw, t, new Vector3(-30f * e, 0, 0));
            });
            var cStag = SampleClip(dir + "/Plant_Stagger.anim", 0.34f, 10, true, (c, t, u) =>
            {
                float sh = Mathf.Sin(u * Mathf.PI * 4f) * 8f;
                AddRot(c, sL, t, new Vector3(-14f, 0, 0));
                AddRot(c, sM, t, new Vector3(-18f, sh, 0));
                AddRot(c, nk, t, new Vector3(-12f, -sh, 0));
                AddRot(c, hd, t, new Vector3(sh, 0, 0));
                AddRot(c, jw, t, new Vector3(-26f, 0, 0));
            });

            var ctrl = ResetController(dir + "/MonsterPlant.controller");
            ctrl.AddParameter("State", AnimatorControllerParameterType.Int);
            ctrl.AddParameter("IsRanged", AnimatorControllerParameterType.Bool);
            var sm = ctrl.layers[0].stateMachine;
            var stI = AddState(sm, "IdleSway", cIdle, new Vector3(220, 120));
            var stT = AddState(sm, "CoilWindup", cTele, new Vector3(460, 40));
            var stC = AddState(sm, "Chomp", cChomp, new Vector3(700, 10));
            var stP = AddState(sm, "SpitVenom", cSpit, new Vector3(700, 110));
            var stS = AddState(sm, "Stagger", cStag, new Vector3(460, 210));
            sm.defaultState = stI;

            AnyTrans(sm, stI, 0.14f, false, ("State", AnimatorConditionMode.Equals, 0));
            AnyTrans(sm, stT, 0.06f, false, ("State", AnimatorConditionMode.Equals, 1));
            AnyTrans(sm, stC, 0.04f, false, ("State", AnimatorConditionMode.Equals, 2), ("IsRanged", AnimatorConditionMode.IfNot, 0));
            AnyTrans(sm, stP, 0.04f, false, ("State", AnimatorConditionMode.Equals, 2), ("IsRanged", AnimatorConditionMode.If, 0));
            AnyTrans(sm, stS, 0.08f, false, ("State", AnimatorConditionMode.Greater, 3));
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        static RuntimeAnimatorController BuildVampireFlyController()
        {
            string dir = AnimRoot + "/Zone3";
            EnsureDir(dir);
            const string bd = "Bone_Body";
            const string ch = bd + "/Bone_Chest";
            const string hd = ch + "/Bone_Head";
            const string wLI = ch + "/Bone_WingL_In";
            const string wLO = wLI + "/Bone_WingL_Out";
            const string wRI = ch + "/Bone_WingR_In";
            const string wRO = wRI + "/Bone_WingR_Out";
            const string aL = ch + "/Bone_ArmL";
            const string aR = ch + "/Bone_ArmR";
            const string lg = bd + "/Bone_Legs";
            const string tl = bd + "/Bone_Tail";

            AnimationClip MakeFlyClip(string name, float dur, float amp, float pitch, float armPitch)
            {
                return SampleClip($"{dir}/{name}.anim", dur, 12, true, (c, t, u) =>
                {
                    float p = u * Mathf.PI * 2f;
                    float f1 = Mathf.Sin(p), f2 = Mathf.Sin(p - 0.72f);
                    AddRot(c, bd, t, new Vector3(pitch + f1 * 4f, 0, 0));
                    AddRot(c, ch, t, new Vector3(-f1 * 5f, 0, 0));
                    AddRot(c, hd, t, new Vector3(-pitch * 0.55f, 0, 0));
                    AddRot(c, wLI, t, new Vector3(0, f1 * 18f, f1 * amp));
                    AddRot(c, wLO, t, new Vector3(0, f2 * 12f, f2 * amp * 0.78f));
                    AddRot(c, wRI, t, new Vector3(0, -f1 * 18f, -f1 * amp));
                    AddRot(c, wRO, t, new Vector3(0, -f2 * 12f, -f2 * amp * 0.78f));
                    AddRot(c, aL, t, new Vector3(armPitch + f1 * 8f, 0, 0));
                    AddRot(c, aR, t, new Vector3(armPitch - f1 * 8f, 0, 0));
                    AddRot(c, lg, t, new Vector3(-16f + f2 * 12f, 0, 0));
                    AddRot(c, tl, t, new Vector3(-10f + f2 * 18f, Mathf.Sin(p) * 10f, 0));
                });
            }

            var cHov = MakeFlyClip("Fly_Hover", 0.48f, 34f, -8f, 0f);
            var cTel = MakeFlyClip("Fly_Telegraph", 0.28f, 44f, 16f, 10f);
            var cSwp = MakeFlyClip("Fly_Swoop", 0.34f, 26f, -32f, -28f);
            var cStg = MakeFlyClip("Fly_Stagger", 0.42f, 14f, 24f, 14f);

            var ctrl = ResetController(dir + "/VampireFly.controller");
            ctrl.AddParameter("State", AnimatorControllerParameterType.Int);
            ctrl.AddParameter("IsRanged", AnimatorControllerParameterType.Bool);
            var sm = ctrl.layers[0].stateMachine;
            var sH = AddState(sm, "Hover", cHov, new Vector3(220, 120));
            var sT = AddState(sm, "Telegraph", cTel, new Vector3(460, 40));
            var sS = AddState(sm, "SwoopDive", cSwp, new Vector3(700, 40));
            var sG = AddState(sm, "Stagger", cStg, new Vector3(460, 210));
            sm.defaultState = sH;

            AnyTrans(sm, sH, 0.10f, false, ("State", AnimatorConditionMode.Equals, 0));
            AnyTrans(sm, sH, 0.12f, false, ("State", AnimatorConditionMode.Equals, 3));
            AnyTrans(sm, sT, 0.06f, false, ("State", AnimatorConditionMode.Equals, 1));
            AnyTrans(sm, sS, 0.06f, false, ("State", AnimatorConditionMode.Equals, 2));
            AnyTrans(sm, sG, 0.08f, false, ("State", AnimatorConditionMode.Greater, 3));
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        // =====================================================================
        // CURVE & STATE-MACHINE HELPERS
        // =====================================================================
        class ClipBuilder
        {
            public readonly System.Collections.Generic.Dictionary<(string path, string prop), AnimationCurve> curves = new();
            public void Key(string path, string prop, float time, float val)
            {
                var k = (path, prop);
                if (!curves.TryGetValue(k, out var cv))
                {
                    cv = new AnimationCurve();
                    curves[k] = cv;
                }
                cv.AddKey(new Keyframe(time, val));
            }
        }

        static void AddRot(ClipBuilder c, string path, float t, Vector3 euler)
        {
            c.Key(path, "localEulerAnglesRaw.x", t, euler.x);
            c.Key(path, "localEulerAnglesRaw.y", t, euler.y);
            c.Key(path, "localEulerAnglesRaw.z", t, euler.z);
        }

        static void AddPos(ClipBuilder c, string path, float t, Vector3 pos)
        {
            c.Key(path, "m_LocalPosition.x", t, pos.x);
            c.Key(path, "m_LocalPosition.y", t, pos.y);
            c.Key(path, "m_LocalPosition.z", t, pos.z);
        }

        static void AddScale(ClipBuilder c, string path, float t, Vector3 sc)
        {
            c.Key(path, "m_LocalScale.x", t, sc.x);
            c.Key(path, "m_LocalScale.y", t, sc.y);
            c.Key(path, "m_LocalScale.z", t, sc.z);
        }

        static AnimationClip SampleClip(string assetPath, float duration, int steps, bool loop, Action<ClipBuilder, float, float> sample)
        {
            var cb = new ClipBuilder();
            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps;
                sample(cb, u * duration, u);
            }

            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
            if (clip == null)
            {
                clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, assetPath);
            }
            else
            {
                clip.ClearCurves();
            }

            clip.name = Path.GetFileNameWithoutExtension(assetPath);
            clip.frameRate = 30f;

            foreach (var kv in cb.curves)
            {
                var cv = kv.Value;
                for (int i = 0; i < cv.length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(cv, i, AnimationUtility.TangentMode.ClampedAuto);
                    AnimationUtility.SetKeyRightTangentMode(cv, i, AnimationUtility.TangentMode.ClampedAuto);
                }
                clip.SetCurve(kv.Key.path, typeof(Transform), kv.Key.prop, cv);
            }

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            settings.stopTime = duration;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        static AnimatorController ResetController(string path)
        {
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(path) != null)
                AssetDatabase.DeleteAsset(path);
            return AnimatorController.CreateAnimatorControllerAtPath(path);
        }

        static AnimatorState AddState(AnimatorStateMachine sm, string name, AnimationClip clip, Vector3 pos)
        {
            var s = sm.AddState(name, pos);
            s.motion = clip;
            s.writeDefaultValues = false;
            return s;
        }

        static void Trans(AnimatorState from, AnimatorState to, float dur, params (string p, AnimatorConditionMode m, float v)[] conds)
        {
            var tr = from.AddTransition(to);
            tr.hasExitTime = false;
            tr.duration = dur;
            tr.canTransitionToSelf = false;
            foreach (var (p, m, v) in conds) tr.AddCondition(m, v, p);
        }

        static void ExitTrans(AnimatorState from, AnimatorState to, float exitTime, float dur)
        {
            var tr = from.AddTransition(to);
            tr.hasExitTime = true;
            tr.exitTime = exitTime;
            tr.duration = dur;
        }

        static void AnyTrans(AnimatorStateMachine sm, AnimatorState to, float dur, bool canSelf, params (string p, AnimatorConditionMode m, float v)[] conds)
        {
            var tr = sm.AddAnyStateTransition(to);
            tr.hasExitTime = false;
            tr.duration = dur;
            tr.canTransitionToSelf = canSelf;
            foreach (var (p, m, v) in conds) tr.AddCondition(m, v, p);
        }

        static void EnsureDir(string assetDir)
        {
            if (AssetDatabase.IsValidFolder(assetDir)) return;
            string parent = Path.GetDirectoryName(assetDir)?.Replace('\\', '/');
            string leaf = Path.GetFileName(assetDir);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureDir(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
