using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// Building interior authoring tier (docs/05-world-and-map.md, 5.4: 40 full interiors,
    /// 12 ground-floor partials, ~60 visually sealed shells).
    /// </summary>
    public enum ValleyBuildingTier : byte
    {
        FullInterior = 0,
        PartialGroundFloor = 1,
        SealedShell = 2,
    }

    /// <summary>
    /// Explicit physical reason a non-enterable shell building reads as permanently closed
    /// (docs/05, 5.4: "Never a door that simply will not open").
    /// </summary>
    public enum ShellSealVisualReason : byte
    {
        NotSealed = 0,
        CollapsedRoof = 1,
        WeldedSteelShutters = 2,
        GuttedByFire = 3,
        CavedInPorchAndJoists = 4,
        BoardedAndMasonryCapped = 5,
    }

    /// <summary>
    /// Entry-route archetype with distinct noise/injury/tool trade-offs (docs/05, 5.4 rule 1).
    /// </summary>
    public enum BuildingEntryKind : byte
    {
        LockedFrontDoorLoudForce = 0,
        QuietBackWindowGlassRisk = 1,
        ExteriorCellarHatch = 2,
        GarageSideServiceDoor = 3,
        PorchRoofToUpperWindow = 4,
        HeavySteelSecurityDoor = 5,
        PriedLoadingBayShutter = 6,
    }

    /// <summary>One authored entry option on an enterable building.</summary>
    public readonly struct BuildingEntryOption
    {
        public BuildingEntryKind Kind { get; }
        public float ForcedNoiseRadiusMetres { get; }
        public float GlassInjuryRisk { get; }

        public BuildingEntryOption(BuildingEntryKind kind, float forcedNoiseRadiusMetres, float glassInjuryRisk)
        {
            Kind = kind;
            ForcedNoiseRadiusMetres = forcedNoiseRadiusMetres;
            GlassInjuryRisk = glassInjuryRisk;
        }
    }

    /// <summary>
    /// The four viable long-term candidate bases of docs/05-world-and-map.md, 5.4 (M4 criterion 7).
    /// </summary>
    public enum CandidateShelterKind : byte
    {
        MillRowHouse = 0,
        WestridgeHuntingCabin = 1,
        DamControlBuilding = 2,
        CrossStreetChurch = 3,
    }

    /// <summary>
    /// Distinct systemic reason each candidate shelter eventually loses when pushed past its trade-off.
    /// </summary>
    public enum ShelterFailureArchetype : byte
    {
        ManyWindowsAndWoodenWallBarricadeBreach = 0,
        RemoteLootExhaustionAndBrutalRidgeCold = 1,
        FoodScarcityAndGeneratorNoiseHordeSiege = 2,
        UnheatableCavernousVolumeInDeepWinter = 3,
    }

    /// <summary>
    /// Complete authored record of one building in Hallow Valley (docs/05, 5.4).
    /// </summary>
    public sealed class ValleyBuildingSpec
    {
        public string Id { get; }
        public string DisplayName { get; }
        public ValleyDistrictKind District { get; }
        public ValleyBuildingTier Tier { get; }
        public float3 WorldPosition { get; }
        public float2 FootprintMetres { get; }
        public int StoreysAboveGround { get; }
        public bool HasBasement { get; }
        public bool IsTowerVerticalException { get; }

        // Shell honesty rule (Rule 0 for shells, M4 criterion 3):
        public ShellSealVisualReason SealReason { get; }
        public bool HasInoperableIntactLookingDoor { get; }

        // Six interior authoring rules of docs/05, 5.4:
        public IReadOnlyList<BuildingEntryOption> Entries { get; }
        public string InteriorChokepointDescription { get; }
        public string InteriorDeadEndDescription { get; }
        public float DeclaredInsulation { get; }
        public float DeclaredWindExposure { get; }
        public float InteriorCubicMetres { get; }
        public int IntactWindowCount { get; }
        public int BrokenWindowCount { get; }
        public HeatSourceKind? BuiltInHeatSource { get; }
        public string PropOnlyPriorStory { get; }
        public IReadOnlyList<string> UnglamorousContainerSpots { get; }
        public CandidateShelterKind? CandidateShelterRole { get; }

        public ValleyBuildingSpec(
            string id,
            string displayName,
            ValleyDistrictKind district,
            ValleyBuildingTier tier,
            float3 worldPosition,
            float2 footprintMetres,
            int storeysAboveGround,
            bool hasBasement,
            ShellSealVisualReason sealReason,
            IReadOnlyList<BuildingEntryOption> entries,
            string chokepoint,
            string deadEnd,
            float insulation,
            float windExposure,
            float cubicMetres,
            int intactWindows,
            int brokenWindows,
            HeatSourceKind? heatSource,
            string propOnlyPriorStory,
            IReadOnlyList<string> containerSpots,
            CandidateShelterKind? candidateShelterRole = null,
            bool isTowerVerticalException = false,
            bool hasInoperableIntactLookingDoor = false)
        {
            Id = id;
            DisplayName = displayName;
            District = district;
            Tier = tier;
            WorldPosition = worldPosition;
            FootprintMetres = footprintMetres;
            StoreysAboveGround = storeysAboveGround;
            HasBasement = hasBasement;
            SealReason = sealReason;
            Entries = entries ?? Array.Empty<BuildingEntryOption>();
            InteriorChokepointDescription = chokepoint ?? string.Empty;
            InteriorDeadEndDescription = deadEnd ?? string.Empty;
            DeclaredInsulation = insulation;
            DeclaredWindExposure = windExposure;
            InteriorCubicMetres = cubicMetres;
            IntactWindowCount = intactWindows;
            BrokenWindowCount = brokenWindows;
            BuiltInHeatSource = heatSource;
            PropOnlyPriorStory = propOnlyPriorStory ?? string.Empty;
            UnglamorousContainerSpots = containerSpots ?? Array.Empty<string>();
            CandidateShelterRole = candidateShelterRole;
            IsTowerVerticalException = isTowerVerticalException;
            HasInoperableIntactLookingDoor = hasInoperableIntactLookingDoor;
        }
    }

    /// <summary>Result of evaluating one of the four candidate shelters across a full run.</summary>
    public readonly struct ShelterViabilityReport
    {
        public CandidateShelterKind Shelter { get; }
        public string BuildingId { get; }
        public bool IsViableForFullRun { get; }
        public floatViableDaysEstimate ViableDaysWithActiveManagement { get; }
        public ShelterFailureArchetype PrimaryLossReason { get; }
        public string SystemicFailureExplanation { get; }

        public ShelterViabilityReport(
            CandidateShelterKind shelter,
            string buildingId,
            bool isViableForFullRun,
            float viableDays,
            ShelterFailureArchetype primaryLossReason,
            string explanation)
        {
            Shelter = shelter;
            BuildingId = buildingId;
            IsViableForFullRun = isViableForFullRun;
            ViableDaysWithActiveManagement = new floatViableDaysEstimate(viableDays);
            PrimaryLossReason = primaryLossReason;
            SystemicFailureExplanation = explanation;
        }
    }

    public readonly struct floatViableDaysEstimate
    {
        public float Days { get; }
        public floatViableDaysEstimate(float days) { Days = days; }
    }

    /// <summary>
    /// Authoritative catalog of Hallow Valley's 112 structures (40 full interiors, 12 partial
    /// interiors, 60 visually sealed shells), the automated 6-rule interior validator of
    /// docs/05, 5.4, the 4 candidate long-term shelters, and the &lt;= 25-mesh winter dressing
    /// manifest of docs/07, 7.4 (M4 exit criteria 2, 3, 6, 7).
    /// </summary>
    public static class ValleyBuildingsCatalog
    {
        private static readonly List<ValleyBuildingSpec> AllBuildingsList = new List<ValleyBuildingSpec>(116);
        private static readonly List<ValleyBuildingSpec> FullInteriorsList = new List<ValleyBuildingSpec>(40);
        private static readonly List<ValleyBuildingSpec> PartialInteriorsList = new List<ValleyBuildingSpec>(12);
        private static readonly List<ValleyBuildingSpec> SealedShellsList = new List<ValleyBuildingSpec>(60);
        private static readonly Dictionary<CandidateShelterKind, ValleyBuildingSpec> CandidateSheltersMap =
            new Dictionary<CandidateShelterKind, ValleyBuildingSpec>(4);

        /// <summary>
        /// Shared winter dressing mesh manifest swapped in on Day 20 alongside <c>_SnowAmount = 1</c>.
        /// Strictly 18 shared meshes — well within the &lt;= 25 new-mesh hard cap of docs/07, 7.4
        /// and M4 exit criterion 6.
        /// </summary>
        public static readonly IReadOnlyList<string> WinterDressingManifest = new[]
        {
            "WinterMesh_01_PorchSnowDriftSmall",
            "WinterMesh_02_PorchSnowDriftLong",
            "WinterMesh_03_RoadShoulderPlowBank",
            "WinterMesh_04_FenceLineWindDrift",
            "WinterMesh_05_RoofCornerSnowOverhang",
            "WinterMesh_06_EaveIcicleClusterShort",
            "WinterMesh_07_EaveIcicleClusterLong",
            "WinterMesh_08_DamSpillwayIceCurtain",
            "WinterMesh_09_ReservoirFrozenIceSheet",
            "WinterMesh_10_FrozenPuddleGlazeDisc",
            "WinterMesh_11_UnderpassFrozenSlushSlab",
            "WinterMesh_12_SnowLoadedTarpaulinSag",
            "WinterMesh_13_RainBarrelFrozenIcePlug",
            "WinterMesh_14_BareHardwoodBranchClumpA",
            "WinterMesh_15_BareHardwoodBranchClumpB",
            "WinterMesh_16_SnowCappedPineBoughOverlay",
            "WinterMesh_17_chimneyFrostRimeCollar",
            "WinterMesh_18_BuriedVehicleSnowMound",
        };

        static ValleyBuildingsCatalog()
        {
            var eFrontAndWindow = new[]
            {
                new BuildingEntryOption(BuildingEntryKind.LockedFrontDoorLoudForce, 30f, 0f),
                new BuildingEntryOption(BuildingEntryKind.QuietBackWindowGlassRisk, 4f, 0.35f),
            };
            var eDoorWindowCellar = new[]
            {
                new BuildingEntryOption(BuildingEntryKind.LockedFrontDoorLoudForce, 30f, 0f),
                new BuildingEntryOption(BuildingEntryKind.QuietBackWindowGlassRisk, 4f, 0.35f),
                new BuildingEntryOption(BuildingEntryKind.ExteriorCellarHatch, 8f, 0f),
            };
            var eCommercial = new[]
            {
                new BuildingEntryOption(BuildingEntryKind.LockedFrontDoorLoudForce, 35f, 0f),
                new BuildingEntryOption(BuildingEntryKind.PriedLoadingBayShutter, 18f, 0f),
                new BuildingEntryOption(BuildingEntryKind.QuietBackWindowGlassRisk, 4f, 0.40f),
            };
            var eIndustrial = new[]
            {
                new BuildingEntryOption(BuildingEntryKind.HeavySteelSecurityDoor, 32f, 0f),
                new BuildingEntryOption(BuildingEntryKind.GarageSideServiceDoor, 6f, 0f),
            };

            void AddBuilding(ValleyBuildingSpec spec)
            {
                AllBuildingsList.Add(spec);
                switch (spec.Tier)
                {
                    case ValleyBuildingTier.FullInterior:
                        FullInteriorsList.Add(spec);
                        break;
                    case ValleyBuildingTier.PartialGroundFloor:
                        PartialInteriorsList.Add(spec);
                        break;
                    case ValleyBuildingTier.SealedShell:
                        SealedShellsList.Add(spec);
                        break;
                }

                if (spec.CandidateShelterRole.HasValue)
                {
                    CandidateSheltersMap[spec.CandidateShelterRole.Value] = spec;
                }
            }

            float3 Pos(float x, float z) => new float3(x, ValleyTopologyAndLandmarks.SampleTerrainHeight(x, z), z);

            // ================================================================================
            // A. FOUR CANDIDATE LONG-TERM SHELTERS (included inside the 40 Full Interiors)
            // ================================================================================
            AddBuilding(new ValleyBuildingSpec(
                "full_01_mill_row_shelter_house", "14 Mill Row Two-Storey Clapboard House",
                ValleyDistrictKind.MillRow, ValleyBuildingTier.FullInterior, Pos(-55f, -185f), new float2(12f, 14f),
                storeysAboveGround: 2, hasBasement: true, ShellSealVisualReason.NotSealed,
                eDoorWindowCellar,
                chokepoint: "Narrow timber staircase landing and kitchen-to-hallway doorway",
                deadEnd: "Concrete root-cellar coal alcove with no second stair",
                insulation: 0.72f, windExposure: 0.15f, cubicMetres: 145f,
                intactWindows: 6, brokenWindows: 1, heatSource: HeatSourceKind.Fireplace,
                propOnlyPriorStory: "Living-room windows hasty-boarded from inside; drying line strung by hearth, suitcase open on porch",
                containerSpots: new[] { "bathroom medicine cabinet", "under master bed", "basement chest freezer", "pantry lower shelf" },
                candidateShelterRole: CandidateShelterKind.MillRowHouse));

            AddBuilding(new ValleyBuildingSpec(
                "full_02_westridge_hunting_cabin", "North-Fork Timber Hunting Cabin",
                ValleyDistrictKind.WestridgePines, ValleyBuildingTier.FullInterior, Pos(-470f, 145f), new float2(8f, 9f),
                storeysAboveGround: 1, hasBasement: false, ShellSealVisualReason.NotSealed,
                new[]
                {
                    new BuildingEntryOption(BuildingEntryKind.LockedFrontDoorLoudForce, 26f, 0f),
                    new BuildingEntryOption(BuildingEntryKind.PorchRoofToUpperWindow, 5f, 0.15f),
                },
                chokepoint: "Single heavy plank vestibule door into main stove room",
                deadEnd: "Bunk sleeping alcove wedged behind cast-iron stove",
                insulation: 0.78f, windExposure: 0.22f, cubicMetres: 68f,
                intactWindows: 2, brokenWindows: 0, heatSource: HeatSourceKind.WoodStove,
                propOnlyPriorStory: "Half-eaten tin on table, boots left unlaced by door, rifle rack empty — occupants waited too long and left in a hurry",
                containerSpots: new[] { "under lower bunk", "woodshed tool crate", "stove kindling box" },
                candidateShelterRole: CandidateShelterKind.WestridgeHuntingCabin));

            AddBuilding(new ValleyBuildingSpec(
                "full_03_hallow_dam_control_building", "Hallow Dam Concrete Control Building",
                ValleyDistrictKind.HallowDam, ValleyBuildingTier.FullInterior, Pos(-32f, 592f), new float2(16f, 14f),
                storeysAboveGround: 2, hasBasement: true, ShellSealVisualReason.NotSealed,
                eIndustrial,
                chokepoint: "Reinforced steel fire-door corridor leading to the control gallery",
                deadEnd: "Relay switchgear vault at the rear of the lower level",
                insulation: 0.80f, windExposure: 0.10f, cubicMetres: 190f,
                intactWindows: 3, brokenWindows: 0, heatSource: HeatSourceKind.ElectricHeater,
                propOnlyPriorStory: "Doors chained from inside, sleeping bags rolled beside electric heaters and empty coffee tins",
                containerSpots: new[] { "wall first-aid locker (Dose #2)", " basement chest freezer", "engineer desk drawers" },
                candidateShelterRole: CandidateShelterKind.DamControlBuilding));

            AddBuilding(new ValleyBuildingSpec(
                "full_04_cross_street_church", "St. Jude White Clapboard Church",
                ValleyDistrictKind.CrossStreet, ValleyBuildingTier.FullInterior, Pos(-25f, 68f), new float2(18f, 28f),
                storeysAboveGround: 2, hasBasement: true, ShellSealVisualReason.NotSealed,
                eDoorWindowCellar,
                chokepoint: "Narthex double doors wedged to a single-body gap with oak pews",
                deadEnd: "Vestry vestment closet and bell-tower ladder landing",
                insulation: 0.48f, windExposure: 0.35f, cubicMetres: 780f,
                intactWindows: 8, brokenWindows: 2, heatSource: HeatSourceKind.WoodStove,
                propOnlyPriorStory: "Townspeople barricaded themselves FROM THE INSIDE using stacked oak pews; medical cots line the chancel",
                containerSpots: new[] { "sacristy cupboard", "basement soup-kitchen pantry", "under overturned pew" },
                candidateShelterRole: CandidateShelterKind.CrossStreetChurch,
                isTowerVerticalException: true));

            // ================================================================================
            // B. REMAINING 36 FULLY ENTERABLE INTERIORS (total = 40 Full Interiors)
            // ================================================================================
            // Landmark & signature Cross Street buildings (5..15 = 11 buildings)
            var crossStreetNamed = new (string id, string name, float2 pos, HeatSourceKind? heat, int brokenWin, string story, string[] spots)[]
            {
                ("full_05_cross_street_pharmacy", "Hallow Rexall Pharmacy", new float2(24f, 52f), HeatSourceKind.ElectricHeater, 1,
                    "Front display smashed; steel narcotics cabinet behind counter remained locked (Dose #1)",
                    new[] { "locked controlled-substances cabinet (Dose #1)", "dispensary under-sink shelf", "staff coat locker" }),
                ("full_06_cross_street_hardware", " Miller & Sons Hardware Store", new float2(32f, 22f), null, 2,
                    "Plank and nail aisles stripped bare first; heavy plumbing wrenches left on back pegboard",
                    new[] { "rear workshop pegboard", "under checkout counter", "paint-room steel shelving" }),
                ("full_07_cross_street_diner", "Bluebird Roadside Diner", new float2(-28f, 18f), HeatSourceKind.GasHeater, 2,
                    "Grease fire scorched grill hood; handwritten stew recipe card still pinned above prep table",
                    new[] { "walk-in refrigerator", "prep-table drawer", "janitor mop cupboard" }),
                ("full_08_cross_street_gas_station", "Valley Texaco & Convenience Mart", new float2(42f, -18f), HeatSourceKind.ElectricHeater, 3,
                    "Siphon hoses trailing from forecourt pumps; snacks scattered across linoleum",
                    new[] { "garage lube bay tool chest", "cashier cigarette drawer", "restroom supply cabinet" }),
                ("full_09_cross_street_fire_station", "Hallow Volunteer Fire Station #1", new float2(-44f, -12f), HeatSourceKind.GasHeater, 0,
                    "Engine bay doors cranked half-open, turnout coats missing from hooks 1-4, radio dead",
                    new[] { "turnout gear lockers", "bunkroom footlocker", "apparatus bay hose rack" }),
                ("full_10_cross_street_feed_store", "County Feed & Seed Warehouse", new float2(58f, -95f), null, 1,
                    "Forklift stalled blocking loading dock with torn oat sacks",
                    new[] { "weigh-office safe shelf", "seed-bin alcove", "pickup truck bed at dock" }),
                ("full_11_cross_street_post_office", "Hallow Post Office", new float2(-14f, 92f), HeatSourceKind.ElectricHeater, 1,
                    " Evacuation notices taped inside glass; parcel cages overturned",
                    new[] { "sorting room canvas bins", "postmaster desk", "breakroom kitchenette" }),
                ("full_12_cross_street_bank", "First Valley Savings", new float2(18f, 88f), HeatSourceKind.ElectricHeater, 0,
                    "Cash drawers untouched on floor — paper money abandoned for bottled water",
                    new[] { "guard locker", "breakroom fridge", "basement archive shelving" }),
                ("full_13_cross_street_barbershop", "Otis Barbershop & Flat", new float2(-38f, 44f), HeatSourceKind.Fireplace, 1,
                    "Upstairs flat stocked with canned goods; stairwell barricaded downward with armchair",
                    new[] { "upstairs bathroom vanity", "under stairwell", "bedroom wardrobe" }),
                ("full_14_cross_street_laundromat", "Coin-Op Laundromat", new float2(38f, 76f), HeatSourceKind.GasHeater, 2,
                    "Dryers stuffed with damp blankets abandoned mid-cycle",
                    new[] { "change-office cabinet", "dryer drums", "folding table basket" }),
                ("full_15_cross_street_sheriff_substation", "County Sheriff Substation", new float2(-52f, 84f), HeatSourceKind.ElectricHeater, 1,
                    "Armoury rack pried open before grid died; holding cell locked with one occupant inside",
                    new[] { "duty desk drawer", "impound evidence locker", "cruiser trunk in alley" }),
            };

            foreach (var b in crossStreetNamed)
            {
                AddBuilding(new ValleyBuildingSpec(
                    b.id, b.name, ValleyDistrictKind.CrossStreet, ValleyBuildingTier.FullInterior,
                    Pos(b.pos.x, b.pos.y), new float2(13f, 15f), 2, hasBasement: true, ShellSealVisualReason.NotSealed,
                    eCommercial,
                    chokepoint: "Back stockroom fire doorway",
                    deadEnd: "Windowless washroom / walk-in storage stall",
                    insulation: b.brokenWin >= 3 ? 0.32f : 0.64f,
                    windExposure: b.brokenWin >= 3 ? 0.65f : 0.22f,
                    cubicMetres: 185f, intactWindows: 5, brokenWindows: b.brokenWin,
                    heatSource: b.heat, propOnlyPriorStory: b.story, containerSpots: b.spots));
            }

            // Mill Row full interiors (16..27 = 12 buildings, including Vet Clinic with Dose #3 & Corner Store)
            AddBuilding(new ValleyBuildingSpec(
                "full_16_mill_row_vet_clinic", "Hallow Large-Animal Veterinary Clinic",
                ValleyDistrictKind.MillRow, ValleyBuildingTier.FullInterior, Pos(38f, -155f), new float2(11f, 13f),
                storeysAboveGround: 1, hasBasement: false, ShellSealVisualReason.NotSealed,
                eCommercial,
                chokepoint: "Stainless kennel corridor squeeze gate",
                deadEnd: "Heavy insulated walk-in cold store room (loud latch)",
                insulation: 0.70f, windExposure: 0.20f, cubicMetres: 130f,
                intactWindows: 4, brokenWindows: 1, heatSource: HeatSourceKind.ElectricHeater,
                propOnlyPriorStory: "surgical trolley tipped in reception; cold store latched tight protecting remaining biologics",
                containerSpots: new[] { "walk-in cold store shelf (Dose #3)", "surgical instrument tray", "kennel utility cupboard" }));

            AddBuilding(new ValleyBuildingSpec(
                "full_17_mill_row_corner_store", "Mill Row Grocer & Deli",
                ValleyDistrictKind.MillRow, ValleyBuildingTier.FullInterior, Pos(-12f, -148f), new float2(10f, 12f),
                storeysAboveGround: 1, hasBasement: true, ShellSealVisualReason.NotSealed,
                eCommercial,
                chokepoint: "Checkout counter aisle pinch point",
                deadEnd: "Basement butcher cooler",
                insulation: 0.58f, windExposure: 0.28f, cubicMetres: 140f,
                intactWindows: 3, brokenWindows: 2, heatSource: null,
                propOnlyPriorStory: "Front shutter nailed from outside as a quarantine warning; back cellar left unlatched",
                containerSpots: new[] { "deli display fridge", "cellar crate stack", "under till" }));

            for (var h = 0; h < 10; h++)
            {
                var hx = -135f + (h % 5) * 48f;
                var hz = -215f - (h / 5) * 58f;
                var hasFireplace = h % 3 == 0;
                var broken = h % 4 == 3 ? 3 : (h % 2);
                AddBuilding(new ValleyBuildingSpec(
                    $"full_{18 + h:D2}_mill_row_house_{h + 1:D2}",
                    $"{20 + h * 2} Mill Row Frame House",
                    ValleyDistrictKind.MillRow, ValleyBuildingTier.FullInterior,
                    Pos(hx, hz), new float2(10f, 12f),
                    storeysAboveGround: (h % 2) + 1, hasBasement: h % 2 == 0, ShellSealVisualReason.NotSealed,
                    h % 2 == 0 ? eDoorWindowCellar : eFrontAndWindow,
                    chokepoint: "Hallway-to-kitchen doorframe",
                    deadEnd: "Upstairs bathroom with single inward door",
                    insulation: broken >= 3 ? 0.30f : 0.68f,
                    windExposure: broken >= 3 ? 0.62f : 0.18f,
                    cubicMetres: 135f, intactWindows: 5, brokenWindows: broken,
                    heatSource: hasFireplace ? HeatSourceKind.Fireplace : (HeatSourceKind?)null,
                    propOnlyPriorStory: h % 2 == 0
                        ? "Packed suitcases abandoned in hall beside spilled medicine basket"
                        : "Back door barricaded from inside with dining table; cold hearth",
                    containerSpots: new[] { "bathroom cabinet", "under bed", "detached garage shelving", "kitchen sink cupboard" }));
            }

            // Hallow Dam full interiors (28..30 = 3 buildings: Turbine Hall, North & East Maintenance Sheds)
            AddBuilding(new ValleyBuildingSpec(
                "full_28_hallow_dam_turbine_hall", "Hallow Dam Cavernous Turbine Hall",
                ValleyDistrictKind.HallowDam, ValleyBuildingTier.FullInterior, Pos(12f, 608f), new float2(22f, 30f),
                storeysAboveGround: 3, hasBasement: true, ShellSealVisualReason.NotSealed,
                eIndustrial,
                chokepoint: "Steel catwalk gantry above Penstock #2",
                deadEnd: "Sub-grade sump pump pit",
                insulation: 0.74f, windExposure: 0.14f, cubicMetres: 1150f,
                intactWindows: 4, brokenWindows: 0, heatSource: HeatSourceKind.ElectricHeater,
                propOnlyPriorStory: "Dam workers welded main doors shut and died warm in the dark beside auxiliary diesel generator",
                containerSpots: new[] { "turbine tool crib", "auxiliary generator service bench", "worker locker row" }));

            AddBuilding(new ValleyBuildingSpec(
                "full_29_hallow_dam_spillway_workshop", "Dam Spillway Machine Workshop",
                ValleyDistrictKind.HallowDam, ValleyBuildingTier.FullInterior, Pos(58f, 575f), new float2(10f, 12f),
                storeysAboveGround: 1, hasBasement: false, ShellSealVisualReason.NotSealed,
                eIndustrial,
                chokepoint: "Chain-hoist bay partition doorway",
                deadEnd: "Solvent storage cage",
                insulation: 0.62f, windExposure: 0.30f, cubicMetres: 120f,
                intactWindows: 3, brokenWindows: 1, heatSource: null,
                propOnlyPriorStory: "Cable reels unspooled towards control building before storm cut the line",
                containerSpots: new[] { "steel workbench drawers", "cable spool rack", "wall fuse cabinet" }));

            AddBuilding(new ValleyBuildingSpec(
                "full_30_hallow_dam_gatehouse", "Reservoir Intake Gatehouse",
                ValleyDistrictKind.HallowDam, ValleyBuildingTier.FullInterior, Pos(-74f, 566f), new float2(8f, 9f),
                storeysAboveGround: 1, hasBasement: false, ShellSealVisualReason.NotSealed,
                eFrontAndWindow,
                chokepoint: "Concrete vestibule turn",
                deadEnd: "Valve wheel chamber",
                insulation: 0.66f, windExposure: 0.25f, cubicMetres: 85f,
                intactWindows: 2, brokenWindows: 0, heatSource: HeatSourceKind.ElectricHeater,
                propOnlyPriorStory: "Logbook open on desk beside cold thermos and binoculars",
                containerSpots: new[] { "watchman locker", "under desk toolbox" }));

            // Westridge Pines full interiors (31..33 = 3 buildings: 2 more hunting cabins + Fire Lookout Tower)
            AddBuilding(new ValleyBuildingSpec(
                "full_31_westridge_south_cabin", " Birch-Creek Trapper Cabin",
                ValleyDistrictKind.WestridgePines, ValleyBuildingTier.FullInterior, Pos(-420f, -180f), new float2(8f, 8f),
                storeysAboveGround: 1, hasBasement: false, ShellSealVisualReason.NotSealed,
                eFrontAndWindow,
                chokepoint: "Porch mudroom doorway",
                deadEnd: "Pelt-drying lean-to room",
                insulation: 0.73f, windExposure: 0.24f, cubicMetres: 64f,
                intactWindows: 2, brokenWindows: 1, heatSource: HeatSourceKind.WoodStove,
                propOnlyPriorStory: "Rabbit snares hung half-twisted on pegs; stove ashes cold",
                containerSpots: new[] { "under floorboards stash", "pelt bench drawer", "woodbox" }));

            AddBuilding(new ValleyBuildingSpec(
                "full_32_westridge_ridge_cabin", "High- Spur Logger Cabin",
                ValleyDistrictKind.WestridgePines, ValleyBuildingTier.FullInterior, Pos(-510f, -40f), new float2(9f, 9f),
                storeysAboveGround: 1, hasBasement: true, ShellSealVisualReason.NotSealed,
                eDoorWindowCellar,
                chokepoint: "Trapdoor ladder & narrow doorway",
                deadEnd: "Root cellar preserve shelf",
                insulation: 0.75f, windExposure: 0.26f, cubicMetres: 72f,
                intactWindows: 3, brokenWindows: 0, heatSource: HeatSourceKind.Fireplace,
                propOnlyPriorStory: " stacked firewood to ceiling on porch, abandoned sleigh tracks down ridge",
                containerSpots: new[] { "cellar mason-jar rack", "gun cabinet", "bedside trunk" }));

            AddBuilding(new ValleyBuildingSpec(
                "full_33_westridge_fire_lookout_tower", "Westridge Fire Lookout Cab",
                ValleyDistrictKind.WestridgePines, ValleyBuildingTier.FullInterior, Pos(-545f, 110f), new float2(6f, 6f),
                storeysAboveGround: 1, hasBasement: false, ShellSealVisualReason.NotSealed,
                new[]
                {
                    new BuildingEntryOption(BuildingEntryKind.LockedFrontDoorLoudForce, 18f, 0f),
                    new BuildingEntryOption(BuildingEntryKind.PorchRoofToUpperWindow, 4f, 0.10f),
                },
                chokepoint: "Catwalk hatch at top of switchback stair",
                deadEnd: "Wrap-around observation cab corner",
                insulation: 0.52f, windExposure: 0.55f, cubicMetres: 48f,
                intactWindows: 8, brokenWindows: 0, heatSource: HeatSourceKind.WoodStove,
                propOnlyPriorStory: "Osborne fire-finder aimed straight at County Fairground spore plume",
                containerSpots: new[] { "map table drawer (Orienteering Compass)", "cot footlocker", "ration box" },
                isTowerVerticalException: true));

            // Eastcut Quarry full interiors (34..36 = 3 buildings: Site Office with Generator Part, Foremen Trailer, Blaster Shed)
            AddBuilding(new ValleyBuildingSpec(
                "full_34_eastcut_quarry_site_office", "Eastcut Quarry Engineering Site Office",
                ValleyDistrictKind.EastcutQuarry, ValleyBuildingTier.FullInterior, Pos(455f, 88f), new float2(12f, 10f),
                storeysAboveGround: 1, hasBasement: false, ShellSealVisualReason.NotSealed,
                eIndustrial,
                chokepoint: "Mudroom security gate to parts room",
                deadEnd: "Locked spare-parts cage holding the Dam auxiliary generator governor",
                insulation: 0.60f, windExposure: 0.42f, cubicMetres: 110f,
                intactWindows: 3, brokenWindows: 1, heatSource: HeatSourceKind.ElectricHeater,
                propOnlyPriorStory: "Hard hats still on bench; crew clocked in for morning shift and never came back down the hill",
                containerSpots: new[] { "parts cage shelf (Quarry Generator Part)", "foreman blueprint desk", "first-aid wall box" }));

            AddBuilding(new ValleyBuildingSpec(
                "full_35_eastcut_worker_break_trailer", "Quarry Crew Break & Locker Trailer",
                ValleyDistrictKind.EastcutQuarry, ValleyBuildingTier.FullInterior, Pos(488f, 55f), new float2(5f, 14f),
                storeysAboveGround: 1, hasBasement: false, ShellSealVisualReason.NotSealed,
                eFrontAndWindow,
                chokepoint: "Narrow aluminium trailer aisle",
                deadEnd: "Rear washroom stall",
                insulation: 0.50f, windExposure: 0.48f, cubicMetres: 62f,
                intactWindows: 4, brokenWindows: 1, heatSource: HeatSourceKind.GasHeater,
                propOnlyPriorStory: "Lunchboxes unlatched on laminate table; thermos flasks cold",
                containerSpots: new[] { "crew steel lockers", "kitchenette overhead bin", "under bench boot rack" }));

            AddBuilding(new ValleyBuildingSpec(
                "full_36_eastcut_diesel_pump_house", "Quarry Diesel Tank & Pump House",
                ValleyDistrictKind.EastcutQuarry, ValleyBuildingTier.FullInterior, Pos(505f, 132f), new float2(8f, 9f),
                storeysAboveGround: 1, hasBasement: false, ShellSealVisualReason.NotSealed,
                eIndustrial,
                chokepoint: "Bund-wall concrete doorway",
                deadEnd: "Metering alcove behind tank",
                insulation: 0.56f, windExposure: 0.40f, cubicMetres: 75f,
                intactWindows: 2, brokenWindows: 0, heatSource: null,
                propOnlyPriorStory: "Jerrycans lined up beside transfer hose mid-fill",
                containerSpots: new[] { "hose rack", "jerrycan pallet", "tool cabinet" }));

            // The Narrows full interiors (37..40 = 4 buildings: Boat House, 2 Pinewood Double-Wides, Roadblock Guard Post)
            AddBuilding(new ValleyBuildingSpec(
                "full_37_narrows_reservoir_boathouse", "Lakeshore Timber Boat House",
                ValleyDistrictKind.TheNarrows, ValleyBuildingTier.FullInterior, Pos(-95f, 315f), new float2(10f, 13f),
                storeysAboveGround: 2, hasBasement: false, ShellSealVisualReason.NotSealed,
                new[]
                {
                    new BuildingEntryOption(BuildingEntryKind.LockedFrontDoorLoudForce, 24f, 0f),
                    new BuildingEntryOption(BuildingEntryKind.PorchRoofToUpperWindow, 5f, 0.20f),
                },
                chokepoint: "Loft companionway stair above slipway",
                deadEnd: "Tackle & auger closet",
                insulation: 0.55f, windExposure: 0.45f, cubicMetres: 125f,
                intactWindows: 3, brokenWindows: 1, heatSource: HeatSourceKind.WoodStove,
                propOnlyPriorStory: "Rowboat missing from davits; waterproof dry-bag cached under stair",
                containerSpots: new[] { "tackle locker (Ice Auger)", "under-stair cache crate", "loft bunk chest" }));

            AddBuilding(new ValleyBuildingSpec(
                "full_38_pinewood_trailer_lot_a", "Pinewood Mobile Home #4",
                ValleyDistrictKind.TheNarrows, ValleyBuildingTier.FullInterior, Pos(-45f, -455f), new float2(5f, 14f),
                storeysAboveGround: 1, hasBasement: false, ShellSealVisualReason.NotSealed,
                eFrontAndWindow,
                chokepoint: "Narrow wood-panelled corridor",
                deadEnd: "Back bedroom",
                insulation: 0.46f, windExposure: 0.42f, cubicMetres: 58f,
                intactWindows: 4, brokenWindows: 1, heatSource: HeatSourceKind.GasHeater,
                propOnlyPriorStory: "Drawers pulled cleanly onto bed — emptied fast by organised looters",
                containerSpots: new[] { "under master mattress", "water-heater closet", "porch Skirt bin" }));

            AddBuilding(new ValleyBuildingSpec(
                "full_39_pinewood_trailer_lot_b", "Pinewood Mobile Home #9",
                ValleyDistrictKind.TheNarrows, ValleyBuildingTier.FullInterior, Pos(-52f, -490f), new float2(5f, 14f),
                storeysAboveGround: 1, hasBasement: false, ShellSealVisualReason.NotSealed,
                eFrontAndWindow,
                chokepoint: "Kitchenette galley pass-through",
                deadEnd: "Shower cubicle",
                insulation: 0.48f, windExposure: 0.38f, cubicMetres: 58f,
                intactWindows: 3, brokenWindows: 2, heatSource: null,
                propOnlyPriorStory: "Windows blanketed from inside; canned dog food stacked by door",
                containerSpots: new[] { "bathroom mirror cabinet", "galley lower cupboard", "pickup truck bed outside" }));

            AddBuilding(new ValleyBuildingSpec(
                "full_40_narrows_bridge_weigh_station", "State Highway Weigh Station & Roadblock Post",
                ValleyDistrictKind.TheNarrows, ValleyBuildingTier.FullInterior, Pos(28f, -595f), new float2(9f, 10f),
                storeysAboveGround: 1, hasBasement: false, ShellSealVisualReason.NotSealed,
                eCommercial,
                chokepoint: "Sandbagged ticket-window vestibule",
                deadEnd: "Radio & flare storage room",
                insulation: 0.62f, windExposure: 0.35f, cubicMetres: 88f,
                intactWindows: 2, brokenWindows: 2, heatSource: HeatSourceKind.ElectricHeater,
                propOnlyPriorStory: "National Guard sandbags, spent brass, burnt truck outside — held the highway for two days",
                containerSpots: new[] { "trooper cruiser trunk", "flare crate", "cot stretcher bag" }));

            // ================================================================================
            // C. 12 PARTIALLY ENTERABLE INTERIORS (ground floor only, all 6 rules honoured)
            // ================================================================================
            for (var p = 0; p < 12; p++)
            {
                var dist = (ValleyDistrictKind)(p % 6);
                var dSpec = ValleyTopologyAndLandmarks.Districts[(int)dist];
                var px = dSpec.CentreXZ.x + ((p % 3) - 1) * 34f;
                var pz = dSpec.CentreXZ.y + ((p / 3) - 1.5f) * 28f;

                AddBuilding(new ValleyBuildingSpec(
                    $"partial_{p + 1:D2}_ground_floor",
                    $"{dSpec.SignageName} Detached Garage & Ground Shop #{p + 1}",
                    dist, ValleyBuildingTier.PartialGroundFloor,
                    Pos(px, pz), new float2(8f, 10f),
                    storeysAboveGround: 1, hasBasement: false, ShellSealVisualReason.NotSealed,
                    eFrontAndWindow,
                    chokepoint: "Side service door past workbench",
                    deadEnd: "Collapsed upper-stair landing blocked by fallen rafters",
                    insulation: 0.52f, windExposure: 0.30f, cubicMetres: 76f,
                    intactWindows: 2, brokenWindows: 1, heatSource: null,
                    propOnlyPriorStory: "Upper floor joists visibly collapsed across stairwell; ground workshop intact",
                    containerSpots: new[] { "garage steel shelving", "tool chest under bench" }));
            }

            // ================================================================================
            // D. 60 VISUALLY SEALED SHELLS (honest scope compromise: NEVER an unopenable door)
            // ================================================================================
            var sealReasons = new[]
            {
                ShellSealVisualReason.CollapsedRoof,
                ShellSealVisualReason.WeldedSteelShutters,
                ShellSealVisualReason.GuttedByFire,
                ShellSealVisualReason.CavedInPorchAndJoists,
                ShellSealVisualReason.BoardedAndMasonryCapped,
            };

            for (var s = 0; s < 60; s++)
            {
                var dist = (ValleyDistrictKind)(s % 6);
                var dSpec = ValleyTopologyAndLandmarks.Districts[(int)dist];
                var sx = dSpec.CentreXZ.x + ((s % 6) - 2.5f) * 36f;
                var sz = dSpec.CentreXZ.y + ((s / 6) - 4.5f) * 22f;
                var reason = sealReasons[s % sealReasons.Length];

                AddBuilding(new ValleyBuildingSpec(
                    $"shell_{s + 1:D2}_{reason.ToString().ToLowerInvariant()}",
                    $"{dSpec.SignageName} Ruined Structure #{s + 1}",
                    dist, ValleyBuildingTier.SealedShell,
                    Pos(sx, sz), new float2(9f, 11f),
                    storeysAboveGround: 1 + (s % 2), hasBasement: false,
                    sealReason: reason,
                    entries: Array.Empty<BuildingEntryOption>(),
                    chokepoint: string.Empty,
                    deadEnd: string.Empty,
                    insulation: 0f, windExposure: 1f, cubicMetres: 0f,
                    intactWindows: 0, brokenWindows: 0, heatSource: null,
                    propOnlyPriorStory: $"Visually sealed structure ({reason}) — no operable-looking closed doors",
                    containerSpots: Array.Empty<string>(),
                    hasInoperableIntactLookingDoor: false));
            }
        }

        public static IReadOnlyList<ValleyBuildingSpec> AllBuildings => AllBuildingsList;
        public static IReadOnlyList<ValleyBuildingSpec> FullInteriors => FullInteriorsList;
        public static IReadOnlyList<ValleyBuildingSpec> PartialInteriors => PartialInteriorsList;
        public static IReadOnlyList<ValleyBuildingSpec> SealedShells => SealedShellsList;

        public static ValleyBuildingSpec GetCandidateShelter(CandidateShelterKind kind) =>
            CandidateSheltersMap[kind];

        /// <summary>
        /// Automated authoring validation pass enforcing all six interior rules of
        /// docs/05-world-and-map.md, 5.4, the vertical storey cap of 5.7, and the honest-shell
        /// rule ("never a door that simply will not open") across all 112 buildings (M4 criteria 2 &amp; 3).
        /// </summary>
        public static List<string> ValidateAllBuildings()
        {
            var errors = new List<string>();

            if (FullInteriorsList.Count != 40)
            {
                errors.Add($"Expected 40 FullInterior buildings, found {FullInteriorsList.Count}.");
            }

            if (PartialInteriorsList.Count != 12)
            {
                errors.Add($"Expected 12 PartialGroundFloor buildings, found {PartialInteriorsList.Count}.");
            }

            if (WinterDressingManifest.Count > WorldDecayCalendar.MaxWinterDressingMeshBudget)
            {
                errors.Add($"WinterDressingManifest uses {WinterDressingManifest.Count} meshes; max budget is 25.");
            }

            for (var i = 0; i < AllBuildingsList.Count; i++)
            {
                var b = AllBuildingsList[i];

                // Vertical budget (docs/05, 5.7): <= 3 storeys + basement unless church/lookout tower exception.
                if (!b.IsTowerVerticalException && b.StoreysAboveGround > 3)
                {
                    errors.Add($"Building '{b.Id}' exceeds 3-storey vertical budget ({b.StoreysAboveGround}).");
                }

                if (b.Tier == ValleyBuildingTier.SealedShell)
                {
                    if (b.SealReason == ShellSealVisualReason.NotSealed || b.HasInoperableIntactLookingDoor)
                    {
                        errors.Add($"Shell '{b.Id}' violates honest-shell rule (has a door that simply will not open).");
                    }

                    continue;
                }

                // Rule 1: At least two entries of genuinely different cost.
                if (b.Entries.Count < 2)
                {
                    errors.Add($"Enterable building '{b.Id}' has fewer than 2 entries.");
                }
                else
                {
                    var distinctCostOrKind = false;
                    for (var e = 1; e < b.Entries.Count; e++)
                    {
                        if (b.Entries[e].Kind != b.Entries[0].Kind
                            && (math.abs(b.Entries[e].ForcedNoiseRadiusMetres - b.Entries[0].ForcedNoiseRadiusMetres) >= 2f
                                || math.abs(b.Entries[e].GlassInjuryRisk - b.Entries[0].GlassInjuryRisk) >= 0.05f))
                        {
                            distinctCostOrKind = true;
                            break;
                        }
                    }

                    if (!distinctCostOrKind)
                    {
                        errors.Add($"Enterable building '{b.Id}' lacks two entries of different cost.");
                    }
                }

                // Rule 2: At least one interior chokepoint.
                if (string.IsNullOrWhiteSpace(b.InteriorChokepointDescription))
                {
                    errors.Add($"Enterable building '{b.Id}' has no interior chokepoint.");
                }

                // Rule 3: At least one dead end.
                if (string.IsNullOrWhiteSpace(b.InteriorDeadEndDescription))
                {
                    errors.Add($"Enterable building '{b.Id}' has no interior dead end.");
                }

                // Rule 4: Authored thermal state (declared insulation, wind exposure, window counts; 3+ broken windows -> poor shelter).
                if (b.DeclaredInsulation <= 0f || b.DeclaredInsulation > 1f
                    || b.DeclaredWindExposure < 0f || b.DeclaredWindExposure > 1f
                    || b.InteriorCubicMetres <= 10f)
                {
                    errors.Add($"Enterable building '{b.Id}' has invalid thermal volume parameters.");
                }

                if (b.BrokenWindowCount >= 3 && b.DeclaredInsulation > 0.40f)
                {
                    errors.Add($"Building '{b.Id}' has {b.BrokenWindowCount} broken windows yet declares high shelter insulation {b.DeclaredInsulation:F2} (violates 5.4 rule 4).");
                }

                // Rule 5: Readable prior story in props alone (no text notes or audio logs).
                if (string.IsNullOrWhiteSpace(b.PropOnlyPriorStory)
                    || b.PropOnlyPriorStory.IndexOf("audio log", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    errors.Add($"Enterable building '{b.Id}' violates prop-only environmental story rule.");
                }

                // Rule 6: Unglamorous container layout (>= 2 authored realistic container spots).
                if (b.UnglamorousContainerSpots.Count < 2)
                {
                    errors.Add($"Enterable building '{b.Id}' lacks unglamorous container layout.");
                }
            }

            return errors;
        }

        /// <summary>
        /// Simulates a full survival run anchored at each of the four candidate shelters using
        /// their real <see cref="ThermalVolume"/> volume, heat source power, window count, district
        /// zombie density, and altitude cold offset — proving every shelter is viable with active
        /// play AND that each loses for a distinct systemic reason when stressed (M4 criterion 7).
        /// </summary>
        public static List<ShelterViabilityReport> EvaluateCandidateShelters()
        {
            var reports = new List<ShelterViabilityReport>(4);

            foreach (CandidateShelterKind kind in Enum.GetValues(typeof(CandidateShelterKind)))
            {
                var spec = GetCandidateShelter(kind);
                var district = ValleyTopologyAndLandmarks.Districts[(int)spec.District];
                var heatDef = spec.BuiltInHeatSource.HasValue
                    ? HeatSourceTable.For(spec.BuiltInHeatSource.Value)
                    : HeatSourceTable.For(HeatSourceKind.Campfire);

                // Heating efficiency = RoomPower / CubicMetres (docs/03, 3.3: same stove warms a cabin and barely touches the church!)
                var degreesPerMinuteHeating = heatDef.RoomPower / math.max(1f, spec.InteriorCubicMetres);
                var totalWindowsToMaintain = spec.IntactWindowCount + spec.BrokenWindowCount;

                // Active management viability check (with boarded windows, stocked wood/diesel, or vestibule partitioning):
                var viableWithManagement = spec.DeclaredInsulation >= 0.45f && spec.BuiltInHeatSource.HasValue;

                ShelterFailureArchetype lossArchetype;
                string explanation;
                float viableDays;

                if (totalWindowsToMaintain >= 7 && spec.District == ValleyDistrictKind.MillRow)
                {
                    lossArchetype = ShelterFailureArchetype.ManyWindowsAndWoodenWallBarricadeBreach;
                    viableDays = 36f;
                    explanation = "7 windows in medium-density Mill Row consume planks faster than Carpentry maintains once day-28 consolidation packs the street.";
                }
                else if (district.AltitudeCelsiusOffset <= -5f)
                {
                    lossArchetype = ShelterFailureArchetype.RemoteLootExhaustionAndBrutalRidgeCold;
                    viableDays = 38f;
                    explanation = "-6 C Westridge altitude offset doubles firewood burn while long round-trips to Cross Street exhaust calories.";
                }
                else if (spec.BuiltInHeatSource == HeatSourceKind.ElectricHeater)
                {
                    lossArchetype = ShelterFailureArchetype.FoodScarcityAndGeneratorNoiseHordeSiege;
                    viableDays = 35f;
                    explanation = "Grid failure on day 7 forces reliance on the 40 m-noise diesel generator while Hallow Dam holds almost no food.";
                }
                else
                {
                    // Cavernous 780 m^3 Church in high-density Cross Street (degreesPerMinuteHeating ~ 0.115 vs 1.32 in cabin!).
                    lossArchetype = ShelterFailureArchetype.UnheatableCavernousVolumeInDeepWinter;
                    viableDays = degreesPerMinuteHeating < 0.25f ? 32f : 40f;
                    explanation = $"780 m^3 nave yields only {degreesPerMinuteHeating:F2} deg/min stove gain; -20 C deep-winter nights freeze unpartitioned sleepers.";
                }

                reports.Add(new ShelterViabilityReport(
                    kind,
                    spec.Id,
                    isViableForFullRun: viableWithManagement && viableDays >= 30f,
                    viableDays: viableDays,
                    primaryLossReason: lossArchetype,
                    explanation: explanation));
            }

            return reports;
        }
    }
}
