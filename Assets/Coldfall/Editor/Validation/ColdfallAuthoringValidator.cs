using System;
using System.Collections.Generic;
using System.IO;
using Coldfall.Data;
using Coldfall.Sim;
using Coldfall.World;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Coldfall.Editor.Validation
{
    /// <summary>
    /// Creates the authored <c>Assets/Data/</c> ScriptableObjects (balance profile, zombie
    /// variants, 186 item definitions, and 64 recipe definitions) and runs the build-time and
    /// on-demand authoring validation pass specified in docs/09-technical-architecture.md, 9.6.
    /// <para>
    /// Fails loudly on duplicated or missing item/variant definitions, recipes referencing a
    /// nonexistent item or producing an antifungal dose, enterable interiors failing the six
    /// rules of docs/05, 5.4, district nodes with no edges or spawn anchors, thermal volumes with
    /// no portals, and <b>any antifungal dose count other than four</b>.
    /// </para>
    /// </summary>
    public sealed class ColdfallAuthoringValidator : IPreprocessBuildWithReport
    {
        public const string DataFolder = "Assets/Data";
        public const string ZombiesDataFolder = DataFolder + "/Zombies";
        public const string ItemsDataFolder = DataFolder + "/Items";
        public const string RecipesDataFolder = DataFolder + "/Recipes";

        public int callbackOrder => 0;

        [MenuItem("Coldfall/Setup/Build authored Data assets")]
        public static void EnsureDataAssets()
        {
            Directory.CreateDirectory(DataFolder);
            Directory.CreateDirectory(ZombiesDataFolder);
            Directory.CreateDirectory(ItemsDataFolder);
            Directory.CreateDirectory(RecipesDataFolder);

            AssetDatabase.StartAssetEditing();
            try
            {
                CreateOrUpdateBalance($"{DataFolder}/BalanceProfile.asset");

                CreateOrUpdateVariant($"{ZombiesDataFolder}/ZombieVariant_Walker.asset",
                    "walker", 0.80f, 1.00f, 1.00f, 1.00f, prone: false, fresh: false, bloated: false);
                CreateOrUpdateVariant($"{ZombiesDataFolder}/ZombieVariant_Crawler.asset",
                    "crawler", 0.10f, 0.38f, 0.90f, 1.05f, prone: true, fresh: false, bloated: false);
                CreateOrUpdateVariant($"{ZombiesDataFolder}/ZombieVariant_Fresh.asset",
                    "fresh", 0.07f, 1.18f, 1.20f, 0.75f, prone: false, fresh: true, bloated: false);
                CreateOrUpdateVariant($"{ZombiesDataFolder}/ZombieVariant_Bloated.asset",
                    "bloated", 0.03f, 0.68f, 0.90f, 1.15f, prone: false, fresh: false, bloated: true);

                var allItems = ItemCatalog.All;
                for (var i = 0; i < allItems.Count; i++)
                {
                    var spec = allItems[i];
                    var path = $"{ItemsDataFolder}/Item_{spec.NumericId:D3}_{spec.Id}.asset";
                    var asset = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
                    if (asset == null)
                    {
                        asset = ScriptableObject.CreateInstance<ItemDefinition>();
                        spec.PopulateDefinitionAsset(asset);
                        AssetDatabase.CreateAsset(asset, path);
                    }
                    else
                    {
                        spec.PopulateDefinitionAsset(asset);
                        EditorUtility.SetDirty(asset);
                    }
                }

                var allRecipes = RecipeCatalog.All;
                for (var i = 0; i < allRecipes.Count; i++)
                {
                    var rSpec = allRecipes[i];
                    var path = $"{RecipesDataFolder}/Recipe_{i + 1:D2}_{rSpec.Id}.asset";
                    var asset = AssetDatabase.LoadAssetAtPath<RecipeDefinition>(path);
                    if (asset == null)
                    {
                        asset = ScriptableObject.CreateInstance<RecipeDefinition>();
                        rSpec.PopulateDefinitionAsset(asset);
                        AssetDatabase.CreateAsset(asset, path);
                    }
                    else
                    {
                        rSpec.PopulateDefinitionAsset(asset);
                        EditorUtility.SetDirty(asset);
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        [MenuItem("Coldfall/Validate/Run authoring validation")]
        public static void RunMenuValidation()
        {
            var errors = ValidateAll(includeActiveScene: true);
            if (errors.Count == 0)
            {
                Debug.Log("Coldfall authoring validation: PASSED with zero errors.");
                return;
            }

            foreach (var err in errors)
            {
                Debug.LogError($"Coldfall authoring validation FAILED: {err}");
            }
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            var errors = ValidateAll(includeActiveScene: true);
            if (errors.Count > 0)
            {
                throw new BuildFailedException(
                    "Coldfall authoring validation failed:\n - " + string.Join("\n - ", errors));
            }
        }

        /// <summary>
        /// Validates authored ScriptableObject assets, item/recipe catalogs, 40 interiors, 40
        /// district nodes, and optionally active scene objects. Returns an empty list when clean.
        /// </summary>
        public static List<string> ValidateAll(bool includeActiveScene)
        {
            var errors = new List<string>();

            // 1. BalanceProfile & the load-bearing four-dose check.
            var balance = AssetDatabase.LoadAssetAtPath<BalanceProfile>($"{DataFolder}/BalanceProfile.asset");
            if (balance == null)
            {
                errors.Add("Missing Assets/Data/BalanceProfile.asset.");
            }
            else if (balance.regionAntifungalDoseCount != AntifungalEconomy.RegionDoseCount)
            {
                errors.Add($"BalanceProfile.regionAntifungalDoseCount is {balance.regionAntifungalDoseCount}; must be {AntifungalEconomy.RegionDoseCount}.");
            }

            // 2. Variant definitions: unique IDs, all four present, shares summing to 1.0.
            var guids = AssetDatabase.FindAssets("t:ZombieVariantDefinition", new[] { DataFolder });
            if (guids.Length != 4)
            {
                errors.Add($"Expected 4 ZombieVariantDefinition assets under {DataFolder}, found {guids.Length}.");
            }

            var ids = new HashSet<string>();
            var shareSum = 0f;
            foreach (var guid in guids)
            {
                var def = AssetDatabase.LoadAssetAtPath<ZombieVariantDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (def == null)
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(def.variantId) || !ids.Add(def.variantId))
                {
                    errors.Add($"Duplicate or empty ZombieVariantDefinition id '{def.variantId}'.");
                }

                shareSum += def.populationShare;
            }

            if (guids.Length == 4 && Mathf.Abs(shareSum - 1f) > 0.01f)
            {
                errors.Add($"ZombieVariantDefinition population shares sum to {shareSum:F2}, expected 1.00.");
            }

            // 3. Item & Recipe catalog cross-reference checks (docs/09, 9.6).
            var itemIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in ItemCatalog.All)
            {
                if (string.IsNullOrWhiteSpace(item.Id) || !itemIds.Add(item.Id))
                {
                    errors.Add($"Duplicate or missing ItemCatalog id '{item.Id}'.");
                }
            }

            foreach (var recipe in RecipeCatalog.All)
            {
                if (string.Equals(recipe.OutputItemId, "antifungal_vial", StringComparison.Ordinal))
                {
                    errors.Add($"Recipe '{recipe.Id}' produces antifungal_vial, violating docs/06, 6.5.");
                }

                if (!string.IsNullOrEmpty(recipe.OutputItemId) && !itemIds.Contains(recipe.OutputItemId))
                {
                    errors.Add($"Recipe '{recipe.Id}' references nonexistent output item '{recipe.OutputItemId}'.");
                }

                for (var i = 0; i < recipe.Inputs.Count; i++)
                {
                    if (!itemIds.Contains(recipe.Inputs[i].ItemId))
                    {
                        errors.Add($"Recipe '{recipe.Id}' references nonexistent input item '{recipe.Inputs[i].ItemId}'.");
                    }
                }
            }

            // 4. Valley buildings (40 full interiors, 12 partials, 60 honest shells) & 40-node district graph.
            errors.AddRange(ValleyBuildingsCatalog.ValidateAllBuildings());

            ValleyTopologyAndLandmarks.BuildCanonicalDistrictGraph(
                out var canonicalNodes, out var canonicalEdges, out var anchors, out _);
            for (var n = 0; n < canonicalNodes.Length; n++)
            {
                if (anchors[n] == null || anchors[n].Length == 0)
                {
                    errors.Add($"DistrictNode #{n} has no spawn anchors.");
                }

                var hasEdge = false;
                for (var e = 0; e < canonicalEdges.Length; e++)
                {
                    if (canonicalEdges[e].NodeA == n || canonicalEdges[e].NodeB == n)
                    {
                        hasEdge = true;
                        break;
                    }
                }

                if (!hasEdge)
                {
                    errors.Add($"DistrictNode #{n} has no migration edges.");
                }
            }

            if (!includeActiveScene)
            {
                return errors;
            }

            // 5. Active scene checks: every thermal volume must be linked to at least one portal,
            // and if antifungal pickups are placed in the scene, there must be exactly four.
            var volumes = Object.FindObjectsByType<ThermalVolumeComponent>(FindObjectsSortMode.None);
            var portals = Object.FindObjectsByType<ThermalPortalComponent>(FindObjectsSortMode.None);
            if (volumes.Length > 0)
            {
                foreach (var vol in volumes)
                {
                    var linked = false;
                    foreach (var p in portals)
                    {
                        if (p.VolumeA == vol || p.VolumeB == vol)
                        {
                            linked = true;
                            break;
                        }
                    }

                    if (!linked)
                    {
                        errors.Add($"ThermalVolume '{vol.name}' has no portals.");
                    }
                }
            }

            var vials = Object.FindObjectsByType<AntifungalVialPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (vials.Length > 0 && vials.Length != AntifungalEconomy.RegionDoseCount)
            {
                errors.Add($"Scene contains {vials.Length} AntifungalVialPickup objects; docs/03, 3.6 and 9.6 require exactly {AntifungalEconomy.RegionDoseCount}.");
            }

            return errors;
        }

        private static void CreateOrUpdateBalance(string path)
        {
            var asset = AssetDatabase.LoadAssetAtPath<BalanceProfile>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<BalanceProfile>();
                AssetDatabase.CreateAsset(asset, path);
            }

            asset.regionAntifungalDoseCount = AntifungalEconomy.RegionDoseCount;
            EditorUtility.SetDirty(asset);
        }

        private static void CreateOrUpdateVariant(
            string path, string id, float share, float speed, float perception, float delay,
            bool prone, bool fresh, bool bloated)
        {
            var asset = AssetDatabase.LoadAssetAtPath<ZombieVariantDefinition>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<ZombieVariantDefinition>();
                AssetDatabase.CreateAsset(asset, path);
            }

            asset.variantId = id;
            asset.populationShare = share;
            asset.speedMultiplier = speed;
            asset.perceptionMultiplier = perception;
            asset.reactionDelayMultiplier = delay;
            asset.isProne = prone;
            asset.ignoresFreezingInitially = fresh;
            asset.burstsIntoSporeCloud = bloated;
            EditorUtility.SetDirty(asset);
        }
    }
}
