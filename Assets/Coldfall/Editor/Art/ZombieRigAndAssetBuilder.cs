using System.Collections.Generic;
using System.IO;
using Coldfall.Agents;
using Coldfall.Presentation;
using Coldfall.Sim;
using Coldfall.World;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Coldfall.Editor.Art
{
    /// <summary>
    /// Hand-authors the zombie character assets required by docs/07-art-direction.md, 7.9 and
    /// docs/10-roadmap.md, M2:
    /// <list type="bullet">
    /// <item>One 15-bone articulated skeleton and humanoid mesh (&lt; 12,000 triangles, shrouded head, no facial rig).</item>
    /// <item>Two blendshapes: <c>BloatedSwelling</c> and <c>CorpseSlump</c>.</item>
    /// <item>Four swappable clothing set meshes on the same rig: Work, Casual, Outdoor, Uniform.</item>
    /// <item>Three locomotion animation sets (Upright, Prone, Slow) plus Alert, Grapple, Knockdown and Dead clips in <c>ZombieAnimator.controller</c>.</item>
    /// <item>VFX &amp; gore prefabs (<c>BloatedSporeCloud.prefab</c>, <c>BloodDecal.prefab</c>, <c>WarmFireVFX.prefab</c>) and <c>Zombie.prefab</c>.</item>
    /// </list>
    /// </summary>
    public static class ZombieRigAndAssetBuilder
    {
        public const string ZombieFolder = "Assets/Art/Characters/Zombie";
        public const string AnimFolder = ZombieFolder + "/Animations";
        public const string PrefabsFolder = "Assets/Art/Prefabs";
        public const string EffectsFolder = PrefabsFolder + "/Effects";

        // 15 bone indices on the shared zombie skeleton.
        private const int BoneHips = 0;
        private const int BoneSpine = 1;
        private const int BoneChest = 2;
        private const int BoneNeck = 3;
        private const int BoneHead = 4;
        private const int BoneLeftUpperArm = 5;
        private const int BoneLeftForearm = 6;
        private const int BoneLeftHand = 7;
        private const int BoneRightUpperArm = 8;
        private const int BoneRightForearm = 9;
        private const int BoneRightHand = 10;
        private const int BoneLeftThigh = 11;
        private const int BoneLeftShin = 12;
        private const int BoneRightThigh = 13;
        private const int BoneRightShin = 14;

        private static readonly string[] BonePaths =
        {
            "Rig/Hips",
            "Rig/Hips/Spine",
            "Rig/Hips/Spine/Chest",
            "Rig/Hips/Spine/Chest/Neck",
            "Rig/Hips/Spine/Chest/Neck/Head",
            "Rig/Hips/Spine/Chest/LeftUpperArm",
            "Rig/Hips/Spine/Chest/LeftUpperArm/LeftForearm",
            "Rig/Hips/Spine/Chest/LeftUpperArm/LeftForearm/LeftHand",
            "Rig/Hips/Spine/Chest/RightUpperArm",
            "Rig/Hips/Spine/Chest/RightUpperArm/RightForearm",
            "Rig/Hips/Spine/Chest/RightUpperArm/RightForearm/RightHand",
            "Rig/Hips/LeftThigh",
            "Rig/Hips/LeftThigh/LeftShin",
            "Rig/Hips/RightThigh",
            "Rig/Hips/RightThigh/RightShin",
        };

        [MenuItem("Coldfall/Setup/Build zombie rig, animations and VFX prefabs")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(ZombieFolder);
            Directory.CreateDirectory(AnimFolder);
            Directory.CreateDirectory(PrefabsFolder);
            Directory.CreateDirectory(EffectsFolder);

            ColdfallMaterialLibraryBuilder.BuildAll();

            // Build reference skeleton to capture exact bindposes.
            var tempRoot = new GameObject("TempRig");
            var bones = CreateSkeletonHierarchy(tempRoot.transform);
            var bindPoses = new Matrix4x4[bones.Length];
            for (var i = 0; i < bones.Length; i++)
            {
                bindPoses[i] = bones[i].worldToLocalMatrix * tempRoot.transform.localToWorldMatrix;
            }

            var baseMesh = BuildZombieBodyMesh(bindPoses);
            SaveOrReplaceAsset(baseMesh, $"{ZombieFolder}/ZombieBaseMesh.asset");

            var clothMeshes = new[]
            {
                BuildClothingSetMesh("ZombieCloth_Work", ZombieClothingSet.Work, bindPoses),
                BuildClothingSetMesh("ZombieCloth_Casual", ZombieClothingSet.Casual, bindPoses),
                BuildClothingSetMesh("ZombieCloth_Outdoor", ZombieClothingSet.Outdoor, bindPoses),
                BuildClothingSetMesh("ZombieCloth_Uniform", ZombieClothingSet.Uniform, bindPoses),
            };

            for (var i = 0; i < clothMeshes.Length; i++)
            {
                SaveOrReplaceAsset(clothMeshes[i], $"{ZombieFolder}/{clothMeshes[i].name}.asset");
            }

            Object.DestroyImmediate(tempRoot);

            var controller = BuildAnimationsAndController();
            var bloodPrefab = BuildBloodDecalPrefab();
            var sporePrefab = BuildBloatedSporeCloudPrefab();
            BuildWarmFireVfxPrefab();

            BuildZombiePrefab(baseMesh, clothMeshes, controller, bloodPrefab, sporePrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static Transform[] CreateSkeletonHierarchy(Transform root)
        {
            var rig = new GameObject("Rig").transform;
            rig.SetParent(root, false);

            var bones = new Transform[15];
            bones[BoneHips] = MakeBone("Hips", rig, new Vector3(0f, 0.94f, 0f));
            bones[BoneSpine] = MakeBone("Spine", bones[BoneHips], new Vector3(0f, 0.20f, 0.01f));
            bones[BoneChest] = MakeBone("Chest", bones[BoneSpine], new Vector3(0f, 0.24f, 0.02f));
            bones[BoneNeck] = MakeBone("Neck", bones[BoneChest], new Vector3(0f, 0.20f, 0.02f));
            bones[BoneHead] = MakeBone("Head", bones[BoneNeck], new Vector3(0f, 0.10f, 0.02f));

            bones[BoneLeftUpperArm] = MakeBone("LeftUpperArm", bones[BoneChest], new Vector3(-0.21f, 0.16f, 0.01f));
            bones[BoneLeftForearm] = MakeBone("LeftForearm", bones[BoneLeftUpperArm], new Vector3(-0.04f, -0.27f, 0.03f));
            bones[BoneLeftHand] = MakeBone("LeftHand", bones[BoneLeftForearm], new Vector3(-0.02f, -0.25f, 0.04f));

            bones[BoneRightUpperArm] = MakeBone("RightUpperArm", bones[BoneChest], new Vector3(0.21f, 0.16f, 0.01f));
            bones[BoneRightForearm] = MakeBone("RightForearm", bones[BoneRightUpperArm], new Vector3(0.04f, -0.27f, 0.03f));
            bones[BoneRightHand] = MakeBone("RightHand", bones[BoneRightForearm], new Vector3(0.02f, -0.25f, 0.04f));

            bones[BoneLeftThigh] = MakeBone("LeftThigh", bones[BoneHips], new Vector3(-0.11f, -0.04f, 0f));
            bones[BoneLeftShin] = MakeBone("LeftShin", bones[BoneLeftThigh], new Vector3(0f, -0.43f, -0.01f));

            bones[BoneRightThigh] = MakeBone("RightThigh", bones[BoneHips], new Vector3(0.11f, -0.04f, 0f));
            bones[BoneRightShin] = MakeBone("RightShin", bones[BoneRightThigh], new Vector3(0f, -0.43f, -0.01f));

            return bones;
        }

        private static Transform MakeBone(string name, Transform parent, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        private static Mesh BuildZombieBodyMesh(Matrix4x4[] bindPoses)
        {
            var builder = new SkinnedMeshAccumulator();

            // Pelvis, hunched spine, ribcage, neck, and shrouded faceless head (docs/07, 7.9).
            builder.AddLimbTube(
                new Vector3(0f, 0.88f, 0f), new Vector3(0f, 1.14f, 0.01f),
                new Vector2(0.16f, 0.12f), new Vector2(0.15f, 0.11f),
                BoneHips, BoneSpine, fungalHeadBias: 0.15f, bloodBias: 0.2f, swellFactor: 0.10f);

            builder.AddLimbTube(
                new Vector3(0f, 1.14f, 0.01f), new Vector3(0f, 1.54f, 0.04f),
                new Vector2(0.15f, 0.11f), new Vector2(0.20f, 0.13f),
                BoneSpine, BoneChest, fungalHeadBias: 0.45f, bloodBias: 0.65f, swellFactor: 0.14f);

            builder.AddLimbTube(
                new Vector3(0f, 1.54f, 0.04f), new Vector3(0f, 1.66f, 0.06f),
                new Vector2(0.08f, 0.08f), new Vector2(0.07f, 0.07f),
                BoneNeck, BoneHead, fungalHeadBias: 0.85f, bloodBias: 0.4f, swellFactor: 0.04f);

            // Shrouded/hooded cranium with downward forward overhang hiding the face in shadow & fungal crust.
            builder.AddEllipsoid(
                new Vector3(0f, 1.76f, 0.07f), new Vector3(0.115f, 0.135f, 0.125f),
                BoneHead, fungalHeadBias: 1.0f, bloodBias: 0.5f, swellFactor: 0.025f);

            // Left and right arm chains.
            AddArm(builder, -1f, BoneLeftUpperArm, BoneLeftForearm, BoneLeftHand);
            AddArm(builder, 1f, BoneRightUpperArm, BoneRightForearm, BoneRightHand);

            // Left and right leg chains + boots.
            AddLeg(builder, -1f, BoneLeftThigh, BoneLeftShin);
            AddLeg(builder, 1f, BoneRightThigh, BoneRightShin);

            return builder.ToMesh("ZombieBaseMesh", bindPoses, includeBlendShapes: true);
        }

        private static void AddArm(
            SkinnedMeshAccumulator builder, float side, int upperBone, int foreBone, int handBone)
        {
            var clavicle = new Vector3(0.15f * side, 1.49f, 0.03f);
            var shoulder = new Vector3(0.21f * side, 1.46f, 0.03f);
            var elbow = new Vector3(0.24f * side, 1.21f, 0.06f);
            var wrist = new Vector3(0.25f * side, 0.97f, 0.10f);
            var fingers = new Vector3(0.25f * side, 0.85f, 0.13f);

            // Sloped shoulder bridge & rounded joint spheres eliminate cylinder seam gaps.
            builder.AddLimbTube(clavicle, shoulder, new Vector2(0.072f, 0.068f), new Vector2(0.064f, 0.064f),
                BoneChest, upperBone, 0.35f, 0.35f, 0.050f);
            builder.AddEllipsoid(shoulder, new Vector3(0.066f, 0.066f, 0.066f), upperBone, 0.35f, 0.35f, 0.045f);
            builder.AddLimbTube(shoulder, elbow, new Vector2(0.062f, 0.062f), new Vector2(0.052f, 0.052f),
                upperBone, foreBone, 0.30f, 0.35f, 0.045f);
            builder.AddEllipsoid(elbow, new Vector3(0.053f, 0.053f, 0.053f), foreBone, 0.25f, 0.50f, 0.035f);
            builder.AddLimbTube(elbow, wrist, new Vector2(0.050f, 0.050f), new Vector2(0.040f, 0.040f),
                foreBone, handBone, 0.25f, 0.75f, 0.035f);
            builder.AddLimbTube(wrist, fingers, new Vector2(0.042f, 0.028f), new Vector2(0.030f, 0.018f),
                handBone, handBone, 0.35f, 0.95f, 0.015f);
        }

        private static void AddLeg(SkinnedMeshAccumulator builder, float side, int thighBone, int shinBone)
        {
            var hip = new Vector3(0.105f * side, 0.92f, 0f);
            var knee = new Vector3(0.105f * side, 0.48f, -0.01f);
            var ankle = new Vector3(0.105f * side, 0.08f, -0.02f);
            var toe = new Vector3(0.105f * side, 0.035f, 0.14f);

            builder.AddEllipsoid(hip, new Vector3(0.086f, 0.086f, 0.084f), thighBone, 0.12f, 0.20f, 0.050f);
            builder.AddLimbTube(hip, knee, new Vector2(0.082f, 0.082f), new Vector2(0.064f, 0.064f),
                thighBone, shinBone, 0.10f, 0.25f, 0.050f);
            builder.AddEllipsoid(knee, new Vector3(0.065f, 0.065f, 0.065f), shinBone, 0.08f, 0.25f, 0.035f);
            builder.AddLimbTube(knee, ankle, new Vector2(0.062f, 0.062f), new Vector2(0.048f, 0.048f),
                shinBone, shinBone, 0.08f, 0.30f, 0.035f);
            builder.AddEllipsoid(ankle, new Vector3(0.052f, 0.050f, 0.054f), shinBone, 0.06f, 0.25f, 0.015f);
            builder.AddLimbTube(ankle, toe, new Vector2(0.052f, 0.045f), new Vector2(0.046f, 0.030f),
                shinBone, shinBone, 0.05f, 0.20f, 0.010f);
        }

        private static Mesh BuildClothingSetMesh(string name, ZombieClothingSet set, Matrix4x4[] bindPoses)
        {
            var builder = new SkinnedMeshAccumulator();

            // Distinct silhouette thickness, hem length, sleeves and hood/collar per clothing set.
            var coatBulk = set switch
            {
                ZombieClothingSet.Outdoor => 0.048f,
                ZombieClothingSet.Work => 0.030f,
                ZombieClothingSet.Uniform => 0.026f,
                _ => 0.022f,
            };

            var hemY = set == ZombieClothingSet.Outdoor ? 0.72f : 0.84f;

            // Jacket / torso shell.
            builder.AddLimbTube(
                new Vector3(0f, hemY, 0f), new Vector3(0f, 1.55f, 0.04f),
                new Vector2(0.17f + coatBulk, 0.125f + coatBulk),
                new Vector2(0.215f + coatBulk, 0.145f + coatBulk),
                BoneSpine, BoneChest, fungalHeadBias: 0.45f, bloodBias: 0.65f, swellFactor: 0.145f);

            // Hood or high collar framing the shadowed head (essential to the faceless silhouette).
            if (set == ZombieClothingSet.Outdoor || set == ZombieClothingSet.Casual)
            {
                builder.AddEllipsoid(
                    new Vector3(0f, 1.77f, 0.055f),
                    new Vector3(0.132f + coatBulk * 0.4f, 0.148f, 0.142f),
                    BoneHead, fungalHeadBias: 0.95f, bloodBias: 0.35f, swellFactor: 0.03f);
            }
            else
            {
                builder.AddLimbTube(
                    new Vector3(0f, 1.52f, 0.04f), new Vector3(0f, 1.66f, 0.05f),
                    new Vector2(0.12f, 0.11f), new Vector2(0.11f, 0.10f),
                    BoneNeck, BoneHead, fungalHeadBias: 0.75f, bloodBias: 0.45f, swellFactor: 0.04f);
            }

            // Sleeves (Work has rolled forearms; Outdoor/Uniform/Casual reach the wrists).
            var sleeveWrist = set == ZombieClothingSet.Work ? 0.55f : 1f;
            AddClothSleeve(builder, -1f, coatBulk * 0.5f, sleeveWrist, BoneLeftUpperArm, BoneLeftForearm);
            AddClothSleeve(builder, 1f, coatBulk * 0.5f, sleeveWrist, BoneRightUpperArm, BoneRightForearm);

            // Trousers.
            AddClothTrouserLeg(builder, -1f, coatBulk * 0.35f, BoneLeftThigh, BoneLeftShin);
            AddClothTrouserLeg(builder, 1f, coatBulk * 0.35f, BoneRightThigh, BoneRightShin);

            return builder.ToMesh(name, bindPoses, includeBlendShapes: true);
        }

        private static void AddClothSleeve(
            SkinnedMeshAccumulator builder, float side, float pad, float forearmCoverage, int upper, int fore)
        {
            var clavicle = new Vector3(0.14f * side, 1.49f, 0.03f);
            var shoulder = new Vector3(0.21f * side, 1.46f, 0.03f);
            var elbow = new Vector3(0.24f * side, 1.21f, 0.06f);
            var cuff = Vector3.Lerp(elbow, new Vector3(0.25f * side, 0.99f, 0.10f), forearmCoverage);

            builder.AddLimbTube(clavicle, shoulder, new Vector2(0.078f + pad, 0.074f + pad),
                new Vector2(0.070f + pad, 0.070f + pad), BoneChest, upper, 0.35f, 0.4f, 0.052f);
            builder.AddEllipsoid(shoulder, Vector3.one * (0.072f + pad), upper, 0.35f, 0.4f, 0.050f);
            builder.AddLimbTube(shoulder, elbow, new Vector2(0.068f + pad, 0.068f + pad),
                new Vector2(0.058f + pad, 0.058f + pad), upper, fore, 0.3f, 0.4f, 0.048f);
            builder.AddEllipsoid(elbow, Vector3.one * (0.059f + pad), fore, 0.25f, 0.5f, 0.040f);
            builder.AddLimbTube(elbow, cuff, new Vector2(0.056f + pad, 0.056f + pad),
                new Vector2(0.048f + pad, 0.048f + pad), fore, fore, 0.25f, 0.7f, 0.038f);
        }

        private static void AddClothTrouserLeg(
            SkinnedMeshAccumulator builder, float side, float pad, int thigh, int shin)
        {
            var hip = new Vector3(0.105f * side, 0.92f, 0f);
            var knee = new Vector3(0.105f * side, 0.48f, -0.01f);
            var cuff = new Vector3(0.105f * side, 0.12f, -0.02f);

            builder.AddEllipsoid(hip, Vector3.one * (0.092f + pad), thigh, 0.1f, 0.25f, 0.054f);
            builder.AddLimbTube(hip, knee, new Vector2(0.088f + pad, 0.088f + pad),
                new Vector2(0.070f + pad, 0.070f + pad), thigh, shin, 0.1f, 0.25f, 0.052f);
            builder.AddEllipsoid(knee, Vector3.one * (0.071f + pad), shin, 0.08f, 0.3f, 0.040f);
            builder.AddLimbTube(knee, cuff, new Vector2(0.068f + pad, 0.068f + pad),
                new Vector2(0.056f + pad, 0.056f + pad), shin, shin, 0.08f, 0.35f, 0.038f);
        }

        private static AnimatorController BuildAnimationsAndController()
        {
            var uprightIdle = BuildGaitClip("Zombie_Upright_Idle", loop: true, duration: 2.6f, mode: 0);
            var uprightAlert = BuildGaitClip("Zombie_Upright_Alert", loop: false, duration: 0.8f, mode: 1);
            var uprightWalk = BuildGaitClip("Zombie_Upright_Walk", loop: true, duration: 1.5f, mode: 2);
            var uprightRun = BuildGaitClip("Zombie_Upright_Run", loop: true, duration: 0.82f, mode: 3);
            var proneIdle = BuildGaitClip("Zombie_Prone_Idle", loop: true, duration: 2.4f, mode: 4);
            var proneCrawl = BuildGaitClip("Zombie_Prone_Crawl", loop: true, duration: 1.6f, mode: 5);
            var slowShamble = BuildGaitClip("Zombie_Slow_Shamble", loop: true, duration: 2.1f, mode: 6);
            var grappleAttack = BuildGaitClip("Zombie_Attack_Grapple", loop: false, duration: 0.75f, mode: 7);
            var knockdown = BuildGaitClip("Zombie_Knockdown", loop: true, duration: 1.8f, mode: 8);
            var deadClip = BuildGaitClip("Zombie_Dead", loop: false, duration: 0.6f, mode: 9);

            var controllerPath = $"{AnimFolder}/ZombieAnimator.controller";
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) != null)
            {
                AssetDatabase.DeleteAsset(controllerPath);
            }

            var controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            controller.AddParameter("LocomotionMode", AnimatorControllerParameterType.Int);
            controller.AddParameter("MoveSpeed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsAlert", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsKnockedDown", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsDead", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);

            var sm = controller.layers[0].stateMachine;

            var sIdle = sm.AddState("Upright_Idle");
            sIdle.motion = uprightIdle;
            sm.defaultState = sIdle;

            var sAlert = sm.AddState("Upright_Alert");
            sAlert.motion = uprightAlert;

            var sWalk = sm.AddState("Upright_Walk");
            sWalk.motion = uprightWalk;

            var sRun = sm.AddState("Upright_Run");
            sRun.motion = uprightRun;

            var sProneIdle = sm.AddState("Prone_Idle");
            sProneIdle.motion = proneIdle;

            var sProneCrawl = sm.AddState("Prone_Crawl");
            sProneCrawl.motion = proneCrawl;

            var sSlow = sm.AddState("Slow_Shamble");
            sSlow.motion = slowShamble;

            var sAttack = sm.AddState("Attack_Grapple");
            sAttack.motion = grappleAttack;

            var sDown = sm.AddState("Knockdown");
            sDown.motion = knockdown;

            var sDead = sm.AddState("Dead");
            sDead.motion = deadClip;

            // Global state transitions (Dead, Knockdown, Attack).
            var toDead = sm.AddAnyStateTransition(sDead);
            toDead.hasExitTime = false;
            toDead.duration = 0.2f;
            toDead.canTransitionToSelf = false;
            toDead.AddCondition(AnimatorConditionMode.If, 0f, "IsDead");

            var toDown = sm.AddAnyStateTransition(sDown);
            toDown.hasExitTime = false;
            toDown.duration = 0.15f;
            toDown.canTransitionToSelf = false;
            toDown.AddCondition(AnimatorConditionMode.If, 0f, "IsKnockedDown");
            toDown.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

            var fromDown = sDown.AddTransition(sIdle);
            fromDown.hasExitTime = false;
            fromDown.duration = 0.35f;
            fromDown.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsKnockedDown");

            var toAttack = sm.AddAnyStateTransition(sAttack);
            toAttack.hasExitTime = false;
            toAttack.duration = 0.10f;
            toAttack.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            toAttack.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

            var fromAttack = sAttack.AddTransition(sIdle);
            fromAttack.hasExitTime = true;
            fromAttack.exitTime = 0.92f;
            fromAttack.duration = 0.15f;

            // Prone locomotion set (LocomotionMode == 1).
            var toProne = sm.AddAnyStateTransition(sProneIdle);
            toProne.hasExitTime = false;
            toProne.duration = 0.25f;
            toProne.canTransitionToSelf = false;
            toProne.AddCondition(AnimatorConditionMode.Equals, 1f, "LocomotionMode");
            toProne.AddCondition(AnimatorConditionMode.Less, 0.1f, "MoveSpeed");
            toProne.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

            var toCrawl = sm.AddAnyStateTransition(sProneCrawl);
            toCrawl.hasExitTime = false;
            toCrawl.duration = 0.20f;
            toCrawl.canTransitionToSelf = false;
            toCrawl.AddCondition(AnimatorConditionMode.Equals, 1f, "LocomotionMode");
            toCrawl.AddCondition(AnimatorConditionMode.Greater, 0.1f, "MoveSpeed");
            toCrawl.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

            // Slow locomotion set (LocomotionMode == 2).
            var toSlow = sIdle.AddTransition(sSlow);
            toSlow.hasExitTime = false;
            toSlow.duration = 0.25f;
            toSlow.AddCondition(AnimatorConditionMode.Equals, 2f, "LocomotionMode");
            toSlow.AddCondition(AnimatorConditionMode.Greater, 0.1f, "MoveSpeed");

            var fromSlow = sSlow.AddTransition(sIdle);
            fromSlow.hasExitTime = false;
            fromSlow.duration = 0.25f;
            fromSlow.AddCondition(AnimatorConditionMode.Less, 0.1f, "MoveSpeed");

            // Upright locomotion set (LocomotionMode == 0).
            var idleToAlert = sIdle.AddTransition(sAlert);
            idleToAlert.hasExitTime = false;
            idleToAlert.duration = 0.12f;
            idleToAlert.AddCondition(AnimatorConditionMode.If, 0f, "IsAlert");

            var alertToIdle = sAlert.AddTransition(sIdle);
            alertToIdle.hasExitTime = false;
            alertToIdle.duration = 0.2f;
            alertToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsAlert");

            var idleToWalk = sIdle.AddTransition(sWalk);
            idleToWalk.hasExitTime = false;
            idleToWalk.duration = 0.2f;
            idleToWalk.AddCondition(AnimatorConditionMode.Equals, 0f, "LocomotionMode");
            idleToWalk.AddCondition(AnimatorConditionMode.Greater, 0.15f, "MoveSpeed");

            var walkToRun = sWalk.AddTransition(sRun);
            walkToRun.hasExitTime = false;
            walkToRun.duration = 0.18f;
            walkToRun.AddCondition(AnimatorConditionMode.Greater, 2.1f, "MoveSpeed");

            var runToWalk = sRun.AddTransition(sWalk);
            runToWalk.hasExitTime = false;
            runToWalk.duration = 0.22f;
            runToWalk.AddCondition(AnimatorConditionMode.Less, 2.0f, "MoveSpeed");

            var walkToIdle = sWalk.AddTransition(sIdle);
            walkToIdle.hasExitTime = false;
            walkToIdle.duration = 0.25f;
            walkToIdle.AddCondition(AnimatorConditionMode.Less, 0.12f, "MoveSpeed");

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimationClip BuildGaitClip(string name, bool loop, float duration, int mode)
        {
            var clip = new AnimationClip { name = name };
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            const int samples = 9;
            for (var b = 0; b < BonePaths.Length; b++)
            {
                var rx = new Keyframe[samples];
                var ry = new Keyframe[samples];
                var rz = new Keyframe[samples];
                var rw = new Keyframe[samples];

                for (var s = 0; s < samples; s++)
                {
                    var norm = s / (float)(samples - 1);
                    var t = norm * duration;
                    var phase = norm * Mathf.PI * 2f;
                    var q = PoseForBone(b, mode, phase, norm);

                    rx[s] = new Keyframe(t, q.x);
                    ry[s] = new Keyframe(t, q.y);
                    rz[s] = new Keyframe(t, q.z);
                    rw[s] = new Keyframe(t, q.w);
                }

                clip.SetCurve(BonePaths[b], typeof(Transform), "localRotation.x", new AnimationCurve(rx));
                clip.SetCurve(BonePaths[b], typeof(Transform), "localRotation.y", new AnimationCurve(ry));
                clip.SetCurve(BonePaths[b], typeof(Transform), "localRotation.z", new AnimationCurve(rz));
                clip.SetCurve(BonePaths[b], typeof(Transform), "localRotation.w", new AnimationCurve(rw));
            }

            // Hips vertical drop for Prone, Knockdown and Dead states.
            if (mode == 4 || mode == 5 || mode == 8 || mode == 9)
            {
                var yTarget = (mode == 4 || mode == 5) ? 0.22f : 0.16f;
                clip.SetCurve(BonePaths[BoneHips], typeof(Transform), "localPosition.x", AnimationCurve.Constant(0f, duration, 0f));
                clip.SetCurve(BonePaths[BoneHips], typeof(Transform), "localPosition.y", AnimationCurve.Constant(0f, duration, yTarget));
                clip.SetCurve(BonePaths[BoneHips], typeof(Transform), "localPosition.z", AnimationCurve.Constant(0f, duration, 0f));
            }

            clip.EnsureQuaternionContinuity();
            SaveOrReplaceAsset(clip, $"{AnimFolder}/{name}.anim");
            return AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimFolder}/{name}.anim");
        }

        private static Quaternion PoseForBone(int bone, int mode, float phase, float norm)
        {
            var s = Mathf.Sin(phase);
            var c = Mathf.Cos(phase);

            switch (mode)
            {
                case 0: // Upright Idle: breathing slouch
                    if (bone == BoneSpine) return Quaternion.Euler(8f + s * 2.5f, 0f, c * 1.5f);
                    if (bone == BoneHead) return Quaternion.Euler(12f + c * 3f, s * 4f, -3f);
                    if (bone == BoneLeftUpperArm) return Quaternion.Euler(8f + s * 2f, 0f, 5f);
                    if (bone == BoneRightUpperArm) return Quaternion.Euler(10f - s * 2f, 0f, -5f);
                    return Quaternion.identity;

                case 1: // Alert: sharp head & chest snap
                    var snap = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, norm * 2.5f));
                    if (bone == BoneChest) return Quaternion.Euler(4f, 16f * snap, 0f);
                    if (bone == BoneHead) return Quaternion.Euler(-4f * snap, 24f * snap, 6f * snap);
                    return Quaternion.identity;

                case 2: // Upright Walk: asymmetric dragging step
                case 6: // Slow Shamble: wider lateral sway
                    var sway = mode == 6 ? 9f : 4f;
                    var stride = mode == 6 ? 18f : 26f;
                    if (bone == BoneSpine) return Quaternion.Euler(12f, s * 5f, c * sway);
                    if (bone == BoneHead) return Quaternion.Euler(14f, -s * 4f, -c * sway * 0.6f);
                    if (bone == BoneLeftThigh) return Quaternion.Euler(s * stride, 0f, 0f);
                    if (bone == BoneLeftShin) return Quaternion.Euler(Mathf.Max(0f, -c * 24f), 0f, 0f);
                    if (bone == BoneRightThigh) return Quaternion.Euler(-s * stride * 0.75f, 0f, 0f); // dragging right leg
                    if (bone == BoneRightShin) return Quaternion.Euler(10f + Mathf.Max(0f, c * 16f), 0f, 0f);
                    if (bone == BoneLeftUpperArm) return Quaternion.Euler(-22f - s * 14f, 0f, 6f);
                    if (bone == BoneRightUpperArm) return Quaternion.Euler(-26f + s * 14f, 0f, -6f);
                    return Quaternion.identity;

                case 3: // Upright Run / Pursue: aggressive forward lean and reaching arms
                    if (bone == BoneSpine) return Quaternion.Euler(22f, s * 8f, c * 5f);
                    if (bone == BoneLeftThigh) return Quaternion.Euler(s * 42f, 0f, 0f);
                    if (bone == BoneLeftShin) return Quaternion.Euler(Mathf.Max(0f, -c * 44f), 0f, 0f);
                    if (bone == BoneRightThigh) return Quaternion.Euler(-s * 42f, 0f, 0f);
                    if (bone == BoneRightShin) return Quaternion.Euler(Mathf.Max(0f, c * 44f), 0f, 0f);
                    if (bone == BoneLeftUpperArm) return Quaternion.Euler(-68f + s * 16f, 8f, 4f);
                    if (bone == BoneRightUpperArm) return Quaternion.Euler(-72f - s * 16f, -8f, -4f);
                    return Quaternion.identity;

                case 4: // Prone Idle (Crawler)
                case 5: // Prone Crawl
                    var pull = mode == 5 ? s * 36f : s * 4f;
                    if (bone == BoneHips) return Quaternion.Euler(84f, 0f, 0f);
                    if (bone == BoneChest) return Quaternion.Euler(-24f, s * 6f, 0f);
                    if (bone == BoneHead) return Quaternion.Euler(-42f, c * 6f, 0f);
                    if (bone == BoneLeftUpperArm) return Quaternion.Euler(-110f + pull, 0f, 14f);
                    if (bone == BoneRightUpperArm) return Quaternion.Euler(-110f - pull, 0f, -14f);
                    if (bone == BoneLeftThigh) return Quaternion.Euler(8f, 0f, -6f);
                    if (bone == BoneRightThigh) return Quaternion.Euler(14f, 0f, 8f);
                    return Quaternion.identity;

                case 7: // Grapple lunge
                    var lunge = Mathf.Sin(norm * Mathf.PI);
                    if (bone == BoneSpine) return Quaternion.Euler(26f * lunge, 0f, 0f);
                    if (bone == BoneLeftUpperArm) return Quaternion.Euler(-95f * lunge, 18f * lunge, 0f);
                    if (bone == BoneRightUpperArm) return Quaternion.Euler(-95f * lunge, -18f * lunge, 0f);
                    return Quaternion.identity;

                case 8: // Knockdown on back
                    if (bone == BoneHips) return Quaternion.Euler(-82f, 0f, 0f);
                    if (bone == BoneHead) return Quaternion.Euler(24f + s * 8f, 0f, 0f);
                    if (bone == BoneLeftUpperArm) return Quaternion.Euler(-25f, 0f, 32f);
                    if (bone == BoneRightUpperArm) return Quaternion.Euler(-20f, 0f, -35f);
                    return Quaternion.identity;

                case 9: // Dead slump
                    if (bone == BoneHips) return Quaternion.Euler(88f, 12f, 6f);
                    if (bone == BoneLeftUpperArm) return Quaternion.Euler(-45f, 0f, 40f);
                    if (bone == BoneRightUpperArm) return Quaternion.Euler(15f, 0f, -32f);
                    return Quaternion.identity;
            }

            return Quaternion.identity;
        }

        private static GameObject BuildBloodDecalPrefab()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "BloodDecal";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_BloodDecal");
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var path = $"{EffectsFolder}/BloodDecal.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject BuildBloatedSporeCloudPrefab()
        {
            var go = new GameObject("BloatedSporeCloud");
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 25f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 12f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.6f, 3.4f);
            main.startColor = new Color(
                ColdfallPalette.FungalSpore.x,
                ColdfallPalette.FungalSpore.y,
                ColdfallPalette.FungalSpore.z,
                0.48f);
            main.maxParticles = 64;

            var emission = ps.emission;
            emission.rateOverTime = 5f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1.4f;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_SporeCloud");

            var path = $"{EffectsFolder}/BloatedSporeCloud.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        public static GameObject BuildWarmFireVfxPrefab()
        {
            var go = new GameObject("WarmFireVFX");

            // Glowing #E08A2E coal bed mesh so the reserved human warmth accent is visibly readable.
            var embers = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            embers.name = "GlowingEmbers";
            Object.DestroyImmediate(embers.GetComponent<Collider>());
            embers.transform.SetParent(go.transform, false);
            embers.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            embers.transform.localScale = new Vector3(0.38f, 0.14f, 0.38f);
            embers.GetComponent<MeshRenderer>().sharedMaterial =
                ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_WarmEmbers");

            // Visual Law 2: the reserved #E08A2E warm human accent.
            var lightGo = new GameObject("WarmAccentLight");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(
                ColdfallPalette.WarmHumanAccent.x,
                ColdfallPalette.WarmHumanAccent.y,
                ColdfallPalette.WarmHumanAccent.z,
                1f);
            light.range = 12f;
            light.intensity = 4.5f;
            light.shadows = LightShadows.Soft;

            var psGo = new GameObject("Flames");
            psGo.transform.SetParent(go.transform, false);
            psGo.transform.localPosition = new Vector3(0f, 0.18f, 0f);
            var ps = psGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.46f);
            main.startColor = new Color(
                ColdfallPalette.WarmHumanAccent.x,
                ColdfallPalette.WarmHumanAccent.y,
                ColdfallPalette.WarmHumanAccent.z,
                0.85f);
            main.maxParticles = 32;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 14f;
            shape.radius = 0.18f;

            var psr = psGo.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_WarmFireFlame");

            go.AddComponent<FireLightFlicker>();

            var path = $"{EffectsFolder}/WarmFireVFX.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static void BuildZombiePrefab(
            Mesh baseMesh,
            Mesh[] clothMeshes,
            AnimatorController controller,
            GameObject bloodPrefab,
            GameObject sporePrefab)
        {
            var root = new GameObject("Zombie");
            var cc = root.AddComponent<CharacterController>();
            cc.radius = 0.32f;
            cc.height = 1.8f;
            cc.center = new Vector3(0f, 0.9f, 0f);

            var bones = CreateSkeletonHierarchy(root.transform);

            // Anatomical hit-zone colliders attached directly to the skeleton bones so headshots
            // track crouched, lunging and prone Crawler poses accurately.
            AttachBoneHitZone(bones[BoneHead], "HeadHitZone", ZombieHitZone.Head, new Vector3(0f, 0.08f, 0.02f), new Vector3(0.26f, 0.28f, 0.26f));
            AttachBoneHitZone(bones[BoneChest], "TorsoHitZone", ZombieHitZone.Torso, new Vector3(0f, 0.02f, 0f), new Vector3(0.44f, 0.56f, 0.30f));
            AttachBoneHitZone(bones[BoneLeftUpperArm], "LeftArmHitZone", ZombieHitZone.Limb, new Vector3(0f, -0.22f, 0f), new Vector3(0.16f, 0.52f, 0.16f));
            AttachBoneHitZone(bones[BoneRightUpperArm], "RightArmHitZone", ZombieHitZone.Limb, new Vector3(0f, -0.22f, 0f), new Vector3(0.16f, 0.52f, 0.16f));
            AttachBoneHitZone(bones[BoneLeftThigh], "LeftLegHitZone", ZombieHitZone.Limb, new Vector3(0f, -0.38f, 0f), new Vector3(0.20f, 0.78f, 0.20f));
            AttachBoneHitZone(bones[BoneRightThigh], "RightLegHitZone", ZombieHitZone.Limb, new Vector3(0f, -0.38f, 0f), new Vector3(0.20f, 0.78f, 0.20f));

            // Pre-authored capped limb stump on the right knee (hidden until crippled, docs/07, 7.9).
            var stump = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stump.name = "PreAuthoredLimbBreakStump";
            Object.DestroyImmediate(stump.GetComponent<Collider>());
            stump.transform.SetParent(bones[BoneRightShin], false);
            stump.transform.localPosition = new Vector3(0f, -0.04f, 0f);
            stump.transform.localScale = new Vector3(0.13f, 0.05f, 0.13f);
            stump.GetComponent<MeshRenderer>().sharedMaterial = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_BloodDecal");
            stump.SetActive(false);

            var bodyGo = new GameObject("BodyMesh");
            bodyGo.transform.SetParent(root.transform, false);
            var bodySmr = bodyGo.AddComponent<SkinnedMeshRenderer>();
            bodySmr.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{ZombieFolder}/ZombieBaseMesh.asset");
            bodySmr.bones = bones;
            bodySmr.rootBone = bones[BoneHips];
            bodySmr.sharedMaterial = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_Zombie_Flesh");
            bodySmr.updateWhenOffscreen = true;

            var clothMats = new[]
            {
                ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_Zombie_Work"),
                ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_Zombie_Casual"),
                ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_Zombie_Outdoor"),
                ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_Zombie_Uniform"),
            };

            var loadedClothMeshes = new[]
            {
                AssetDatabase.LoadAssetAtPath<Mesh>($"{ZombieFolder}/ZombieCloth_Work.asset"),
                AssetDatabase.LoadAssetAtPath<Mesh>($"{ZombieFolder}/ZombieCloth_Casual.asset"),
                AssetDatabase.LoadAssetAtPath<Mesh>($"{ZombieFolder}/ZombieCloth_Outdoor.asset"),
                AssetDatabase.LoadAssetAtPath<Mesh>($"{ZombieFolder}/ZombieCloth_Uniform.asset"),
            };

            var clothGo = new GameObject("ClothingMesh");
            clothGo.transform.SetParent(root.transform, false);
            var clothSmr = clothGo.AddComponent<SkinnedMeshRenderer>();
            clothSmr.sharedMesh = loadedClothMeshes[0];
            clothSmr.bones = bones;
            clothSmr.rootBone = bones[BoneHips];
            clothSmr.sharedMaterial = clothMats[0];
            clothSmr.updateWhenOffscreen = true;

            var anim = root.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;

            root.AddComponent<ZombieAgent>();
            var view = root.AddComponent<ZombieVisualView>();
            view.Configure(anim, bodySmr, clothSmr, loadedClothMeshes, clothMats, stump, bloodPrefab, sporePrefab);

            PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabsFolder}/Zombie.prefab");
            Object.DestroyImmediate(root);
        }

        private static void AttachBoneHitZone(
            Transform bone, string name, ZombieHitZone zone, Vector3 localCentre, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(bone, false);
            var box = go.AddComponent<BoxCollider>();
            box.center = localCentre;
            box.size = size;
            go.AddComponent<MeleeTarget>().HitZone = zone;
        }

        private static void SaveOrReplaceAsset(Object asset, string path)
        {
            var existing = AssetDatabase.LoadMainAssetAtPath(path);
            if (existing is Mesh existingMesh && asset is Mesh newMesh)
            {
                CopyMeshDataCleanly(newMesh, existingMesh);
                Object.DestroyImmediate(newMesh);
                return;
            }

            if (existing != null)
            {
                EditorUtility.CopySerialized(asset, existing);
                EditorUtility.SetDirty(existing);
            }
            else
            {
                AssetDatabase.CreateAsset(asset, path);
            }
        }

        private static void CopyMeshDataCleanly(Mesh source, Mesh target)
        {
            target.Clear();
            target.ClearBlendShapes();
            target.vertices = source.vertices;
            target.normals = source.normals;
            target.uv = source.uv;
            target.colors = source.colors;
            target.boneWeights = source.boneWeights;
            target.bindposes = source.bindposes;
            target.subMeshCount = source.subMeshCount;

            for (var s = 0; s < source.subMeshCount; s++)
            {
                target.SetTriangles(source.GetTriangles(s), s);
            }

            for (var b = 0; b < source.blendShapeCount; b++)
            {
                var dv = new Vector3[source.vertexCount];
                var dn = new Vector3[source.vertexCount];
                var dt = new Vector3[source.vertexCount];
                source.GetBlendShapeFrameVertices(b, 0, dv, dn, dt);
                target.AddBlendShapeFrame(source.GetBlendShapeName(b), source.GetBlendShapeFrameWeight(b, 0), dv, dn, dt);
            }

            target.RecalculateBounds();
            target.UploadMeshData(markNoLongerReadable: false);
            EditorUtility.SetDirty(target);
        }

        private sealed class SkinnedMeshAccumulator
        {
            private readonly List<Vector3> _verts = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<Vector2> _uvs = new List<Vector2>();
            private readonly List<Color> _colors = new List<Color>();
            private readonly List<BoneWeight> _weights = new List<BoneWeight>();
            private readonly List<int> _tris = new List<int>();
            private readonly List<Vector3> _swellDeltas = new List<Vector3>();
            private readonly List<Vector3> _slumpDeltas = new List<Vector3>();

            public void AddLimbTube(
                Vector3 start,
                Vector3 end,
                Vector2 startRadii,
                Vector2 endRadii,
                int boneA,
                int boneB,
                float fungalHeadBias,
                float bloodBias,
                float swellFactor)
            {
                const int radialSegments = 10;
                const int heightRings = 4;

                var baseIdx = _verts.Count;
                var axis = (end - start);
                var len = axis.magnitude;
                var forward = len > 1e-4f ? axis / len : Vector3.up;
                var right = Mathf.Abs(Vector3.Dot(forward, Vector3.right)) < 0.9f
                    ? Vector3.Cross(forward, Vector3.right).normalized
                    : Vector3.Cross(forward, Vector3.forward).normalized;
                var side = Vector3.Cross(forward, right).normalized;

                for (var r = 0; r <= heightRings; r++)
                {
                    var t = r / (float)heightRings;
                    var centre = Vector3.Lerp(start, end, t);
                    var radii = Vector2.Lerp(startRadii, endRadii, t);

                    for (var s = 0; s <= radialSegments; s++)
                    {
                        var u = s / (float)radialSegments;
                        var angle = u * Mathf.PI * 2f;
                        var localDir = right * (Mathf.Cos(angle) * radii.x) + side * (Mathf.Sin(angle) * radii.y);
                        var pos = centre + localDir;
                        var nrm = localDir.sqrMagnitude > 1e-6f ? localDir.normalized : Vector3.up;

                        _verts.Add(pos);
                        _normals.Add(nrm);
                        _uvs.Add(new Vector2(u, t));
                        _colors.Add(new Color(1f, fungalHeadBias, bloodBias, 1f));

                        var bw = new BoneWeight();
                        if (boneA == boneB)
                        {
                            bw.boneIndex0 = boneA;
                            bw.weight0 = 1f;
                        }
                        else
                        {
                            bw.boneIndex0 = boneA;
                            bw.weight0 = 1f - t;
                            bw.boneIndex1 = boneB;
                            bw.weight1 = t;
                        }

                        _weights.Add(bw);
                        _swellDeltas.Add(nrm * swellFactor * Mathf.Sin(Mathf.PI * Mathf.Clamp(t * 0.8f + 0.1f, 0.1f, 0.9f)));
                        _slumpDeltas.Add(new Vector3(nrm.x * 0.015f, -0.035f * pos.y, nrm.z * 0.015f));
                    }
                }

                var stride = radialSegments + 1;
                for (var r = 0; r < heightRings; r++)
                {
                    for (var s = 0; s < radialSegments; s++)
                    {
                        var i0 = baseIdx + r * stride + s;
                        var i1 = i0 + 1;
                        var i2 = i0 + stride;
                        var i3 = i2 + 1;

                        _tris.Add(i0);
                        _tris.Add(i2);
                        _tris.Add(i1);

                        _tris.Add(i1);
                        _tris.Add(i2);
                        _tris.Add(i3);
                    }
                }
            }

            public void AddEllipsoid(
                Vector3 centre, Vector3 radii, int bone, float fungalHeadBias, float bloodBias, float swellFactor)
            {
                const int latSegs = 8;
                const int lonSegs = 10;
                var baseIdx = _verts.Count;

                for (var lat = 0; lat <= latSegs; lat++)
                {
                    var v = lat / (float)latSegs;
                    var phi = v * Mathf.PI;
                    var sinPhi = Mathf.Sin(phi);
                    var cosPhi = Mathf.Cos(phi);

                    for (var lon = 0; lon <= lonSegs; lon++)
                    {
                        var u = lon / (float)lonSegs;
                        var theta = u * Mathf.PI * 2f;
                        var unit = new Vector3(sinPhi * Mathf.Cos(theta), cosPhi, sinPhi * Mathf.Sin(theta));

                        // Hood overhang at the front-top so the face stays buried in shadow.
                        if (unit.z > 0.2f && unit.y > -0.2f)
                        {
                            unit.z += 0.18f * unit.z;
                        }

                        var pos = centre + Vector3.Scale(unit, radii);
                        _verts.Add(pos);
                        _normals.Add(unit.normalized);
                        _uvs.Add(new Vector2(u, v));
                        _colors.Add(new Color(1f, fungalHeadBias, bloodBias, 1f));
                        _weights.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f });
                        _swellDeltas.Add(unit.normalized * swellFactor);
                        _slumpDeltas.Add(new Vector3(0f, -0.04f, 0.02f));
                    }
                }

                var stride = lonSegs + 1;
                for (var lat = 0; lat < latSegs; lat++)
                {
                    for (var lon = 0; lon < lonSegs; lon++)
                    {
                        var i0 = baseIdx + lat * stride + lon;
                        var i1 = i0 + 1;
                        var i2 = i0 + stride;
                        var i3 = i2 + 1;

                        _tris.Add(i0);
                        _tris.Add(i2);
                        _tris.Add(i1);

                        _tris.Add(i1);
                        _tris.Add(i2);
                        _tris.Add(i3);
                    }
                }
            }

            public Mesh ToMesh(string name, Matrix4x4[] bindPoses, bool includeBlendShapes)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_verts);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uvs);
                mesh.SetColors(_colors);
                mesh.boneWeights = _weights.ToArray();
                mesh.bindposes = bindPoses;
                mesh.SetTriangles(_tris, 0);

                if (includeBlendShapes)
                {
                    var zeroNormals = new Vector3[_verts.Count];
                    var zeroTangents = new Vector3[_verts.Count];
                    mesh.AddBlendShapeFrame("BloatedSwelling", 100f, _swellDeltas.ToArray(), zeroNormals, zeroTangents);
                    mesh.AddBlendShapeFrame("CorpseSlump", 100f, _slumpDeltas.ToArray(), zeroNormals, zeroTangents);
                }

                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
