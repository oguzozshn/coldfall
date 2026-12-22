using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// Flat, forensic, unscored run summary appended to <see cref="PlayerMetaBlock"/> upon
    /// permadeath (docs/02-core-loop.md, 2.7 and docs/06, 6.7).
    /// </summary>
    public sealed class RunSummaryRecord
    {
        public string RunGuid { get; set; } = string.Empty;
        public int DaysSurvived { get; set; } = 1;
        public float DistanceTravelledMetres { get; set; }
        public int ZombiesKilled { get; set; }
        public float LowestCoreCelsius { get; set; } = 37.0f;
        public float HoursSpentWet { get; set; }
        public string CauseOfDeath { get; set; } = "exposure";
        public List<string> LastThreeFoodsEaten { get; } = new List<string>(3);

        /// <summary>
        /// Formats the flat forensic summary screen (docs/02, 2.7): facts only, no score, no rank.
        /// </summary>
        public string FormatForensicSummary()
        {
            var inv = CultureInfo.InvariantCulture;
            var foods = LastThreeFoodsEaten.Count == 0
                ? "nothing"
                : string.Join(", ", LastThreeFoodsEaten);

            var sb = new StringBuilder(256);
            sb.Append("Days survived: ").AppendLine(DaysSurvived.ToString(inv));
            sb.Append("Distance travelled: ").Append((DistanceTravelledMetres / 1000f).ToString("F2", inv)).AppendLine(" km");
            sb.Append("Zombies killed: ").AppendLine(ZombiesKilled.ToString(inv));
            sb.Append("Lowest core temperature: ").Append(LowestCoreCelsius.ToString("F1", inv)).AppendLine(" C");
            sb.Append("Hours spent wet: ").Append(HoursSpentWet.ToString("F1", inv)).AppendLine(" h");
            sb.Append("Cause of death: ").AppendLine(CauseOfDeath);
            sb.Append("Last eaten: ").AppendLine(foods);
            return sb.ToString();
        }
    }

    /// <summary>Compact portal/barricade delta persisted in <see cref="WorldStateBlock"/>.</summary>
    public struct SavedPortalRecord
    {
        public int PortalIndex;
        public PortalState State;
        public byte PlankCount;
        public float BarricadeHealth;
    }

    /// <summary>Pencil marker persisted inside <see cref="CharacterStateBlock"/>.</summary>
    public struct SavedMapMarkerRecord
    {
        public byte GlyphKind;
        public float2 WorldXZ;
        public bool PlacedFromLookoutTower;
    }

    /// <summary>
    /// Block 1 of docs/09-technical-architecture.md, 9.7: <c>WorldState</c>.
    /// Separated from <see cref="CharacterStateBlock"/> so a second character in a persisted
    /// world remains architecturally possible without any save format migration.
    /// </summary>
    public sealed class WorldStateBlock
    {
        public uint RegionSeed { get; set; } = 0xC01DFA11u;
        public double ElapsedGameSeconds { get; set; }
        public int GridFailureDay { get; set; } = WorldDecayCalendar.DefaultGridFailureDay;
        public WeatherState CurrentWeather { get; set; } = WeatherState.Drizzle;
        public DistrictNode[] DistrictNodes { get; set; } = Array.Empty<DistrictNode>();
        public DistrictEdge[] DistrictEdges { get; set; } = Array.Empty<DistrictEdge>();
        public List<SavedPortalRecord> Portals { get; } = new List<SavedPortalRecord>();

        /// <summary>Bitmask (bits 0..3) of which of the four fixed antifungal vials have been picked up.</summary>
        public byte TakenAntifungalDosesMask { get; set; }

        public bool DamGeneratorRestored { get; set; }
        public bool DamGeneratorRunning { get; set; }
        public float DamGeneratorDieselLitres { get; set; }
        public float DamGeneratorTotalBurnedLitres { get; set; }

        /// <summary>
        /// All world containers (or delta-only containers). Only containers with
        /// <see cref="WorldContainer.HasChangedFromBaseline"/> are written to disk!
        /// </summary>
        public List<WorldContainer> Containers { get; } = new List<WorldContainer>();
    }

    /// <summary>
    /// Block 2 of docs/09-technical-architecture.md, 9.7: <c>CharacterState</c>.
    /// </summary>
    public sealed class CharacterStateBlock
    {
        public string RunGuid { get; set; } = Guid.NewGuid().ToString("N");
        public bool IsDead { get; set; }
        public StartingTrait Trait { get; set; } = StartingTrait.NothingInParticular;
        public float3 Position { get; set; }
        public float YawDegrees { get; set; }

        public SurvivalNeeds Needs { get; set; } = new SurvivalNeeds();
        public CoreTemperature CoreTemp { get; set; } = new CoreTemperature();
        public CombatStamina Stamina { get; set; } = new CombatStamina();
        public Body Body { get; set; } = new Body();
        public Illnesses Illnesses { get; set; } = new Illnesses();
        public BiteInfection Bite { get; set; } = new BiteInfection();
        public WeightInventory Inventory { get; set; } = new WeightInventory();
        public ProficiencySystem Proficiencies { get; set; } = new ProficiencySystem();
        public CraftingSystem Crafting { get; set; } = new CraftingSystem();
        public List<SavedMapMarkerRecord> MapMarkers { get; } = new List<SavedMapMarkerRecord>();

        public float DistanceTravelledMetres { get; set; }
        public int ZombiesKilled { get; set; }
        public float LowestCoreCelsius { get; set; } = 37.0f;
        public float HoursSpentWet { get; set; }
        public List<string> LastThreeFoodsEaten { get; } = new List<string>(3);
    }

    /// <summary>
    /// Block 3 of docs/09-technical-architecture.md, 9.7: <c>PlayerMeta</c> (installation-lifetime).
    /// Survives permadeath, holds settings/accessibility flags, tombstoned run GUIDs, and run history.
    /// </summary>
    public sealed class PlayerMetaBlock
    {
        public ushort AccessibilityBitmask { get; set; }
        public int AccessibilityTextScalePercent { get; set; } = 100;
        public float MasterVolume { get; set; } = 1f;
        public HashSet<string> DeadRunGuids { get; } = new HashSet<string>(StringComparer.Ordinal);
        public List<RunSummaryRecord> RunHistory { get; } = new List<RunSummaryRecord>();
    }

    /// <summary>
    /// Binary, versioned, delta-encoded three-block save service with rolling autosave and
    /// crash-safe permadeath tombstones (docs/09-technical-architecture.md, 9.7 and M3 criteria 5 &amp; 6).
    /// <para>
    /// Performance guarantees:
    /// <list type="bullet">
    /// <item>Compact item encoding: 6 bytes (<c>ushort numericId, byte condition, byte wetness, byte flags, byte count</c>) for standard items, plus a small optional trailer only when ceilings/uses/nested bags differ from authored defaults.</item>
    /// <item>Delta container writes: only containers whose <see cref="WorldContainer.HasChangedFromBaseline"/> flag is set are written, keeping a 40,000-item world with a fully searched town well below 8 MB and 400 ms.</item>
    /// <item>Length-prefixed blocks (<c>WorldState</c>, <c>CharacterState</c>, <c>PlayerMeta</c>) so added fields at the end of any block are tolerated cleanly across schema versions.</item>
    /// <item>Permadeath deletes both <c>save.dat</c> and <c>autosave.tmp</c>, writes the deceased <c>RunGuid</c> to <c>permadeath.tomb</c> and <c>meta.dat</c>, and rejects any leftover crash-recovery file belonging to a dead character.</item>
    /// </list>
    /// </para>
    /// </summary>
    public sealed class ColdfallSaveSystem
    {
        public const uint FileMagic = 0x4C464443u; // "CDFL"
        public const ushort CurrentSchemaVersion = 1;

        public const long MaxSaveBudgetBytes = 8L * 1024L * 1024L; // 8 MB (docs/09, 9.7)
        public const double MaxWriteBudgetMilliseconds = 400.0;    // 400 ms (docs/09, 9.7)
        public const double AutosaveIntervalGameMinutes = 10.0;    // Every 10 game minutes

        private const uint BlockTagWorld = 0x444C5257u; // "WRLD"
        private const uint BlockTagChar  = 0x52414843u; // "CHAR"
        private const uint BlockTagMeta  = 0x4154454Du; // "META"

        // Compact 6-byte item flags:
        private const byte ItemFlagFrozen      = 1 << 0;
        private const byte ItemFlagRuined      = 1 << 1;
        private const byte ItemFlagHasExtended = 1 << 2;
        private const byte ItemFlagHasNested   = 1 << 3;

        private readonly string _saveDirectory;
        private double _lastAutosaveGameMinutes;

        public string SaveFilePath => Path.Combine(_saveDirectory, "save.dat");
        public string AutosaveTempFilePath => Path.Combine(_saveDirectory, "autosave.tmp");
        public string MetaFilePath => Path.Combine(_saveDirectory, "meta.dat");
        public string TombstoneFilePath => Path.Combine(_saveDirectory, "permadeath.tomb");

        public long LastWriteSizeBytes { get; private set; }
        public double LastWriteDurationMs { get; private set; }

        public ColdfallSaveSystem(string saveDirectory)
        {
            if (string.IsNullOrWhiteSpace(saveDirectory))
            {
                throw new ArgumentException("Save directory must not be empty.", nameof(saveDirectory));
            }

            _saveDirectory = saveDirectory;
            Directory.CreateDirectory(_saveDirectory);
        }

        /// <summary>True if an active live run save or valid non-tombstoned recovery file exists.</summary>
        public bool HasActiveRunSave()
        {
            var meta = LoadPlayerMeta();
            if (File.Exists(SaveFilePath) && IsSaveFileAlive(SaveFilePath, meta))
            {
                return true;
            }

            return File.Exists(AutosaveTempFilePath) && IsSaveFileAlive(AutosaveTempFilePath, meta);
        }

        /// <summary>
        /// Writes a rolling autosave to <c>autosave.tmp</c> (called on building enter/exit, on
        /// sleeping, and every 10 game-minutes per docs/09, 9.7).
        /// </summary>
        public void WriteRollingAutosave(
            WorldStateBlock world,
            CharacterStateBlock character,
            PlayerMetaBlock meta)
        {
            if (character == null || character.IsDead || IsRunTombstoned(character.RunGuid, meta))
            {
                return;
            }

            WriteThreeBlockFile(AutosaveTempFilePath, world, character, meta);
            _lastAutosaveGameMinutes = world != null ? world.ElapsedGameSeconds / 60.0 : 0.0;
        }

        /// <summary>
        /// Checks if 10 game-minutes have elapsed since the last autosave and triggers a rolling autosave if so.
        /// </summary>
        public bool StepPeriodicAutosave(
            WorldStateBlock world,
            CharacterStateBlock character,
            PlayerMetaBlock meta)
        {
            if (world == null || character == null || character.IsDead)
            {
                return false;
            }

            var nowMinutes = world.ElapsedGameSeconds / 60.0;
            if (nowMinutes - _lastAutosaveGameMinutes < AutosaveIntervalGameMinutes)
            {
                return false;
            }

            WriteRollingAutosave(world, character, meta);
            return true;
        }

        /// <summary>
        /// Saves on clean quit: writes/promotes the single-slot <c>save.dat</c> and persists <c>meta.dat</c>.
        /// </summary>
        public void SaveOnQuit(
            WorldStateBlock world,
            CharacterStateBlock character,
            PlayerMetaBlock meta)
        {
            if (character == null)
            {
                throw new ArgumentNullException(nameof(character));
            }

            if (character.IsDead || IsRunTombstoned(character.RunGuid, meta))
            {
                TriggerPermadeath(character, world, meta, "succumbed before quit");
                return;
            }

            WriteThreeBlockFile(AutosaveTempFilePath, world, character, meta);
            if (File.Exists(SaveFilePath))
            {
                File.Delete(SaveFilePath);
            }

            File.Move(AutosaveTempFilePath, SaveFilePath);
            SavePlayerMeta(meta);
        }

        /// <summary>
        /// Executes permadeath consequences (docs/02, 2.7; docs/06, 6.7; docs/09, 9.7; M3 criterion 6):
        /// deletes <c>WorldState</c> and <c>CharacterState</c> (<c>save.dat</c> and <c>autosave.tmp</c>),
        /// writes the anti-resurrection tombstone, and appends one forensic unscored line to <c>PlayerMeta</c>.
        /// </summary>
        public RunSummaryRecord TriggerPermadeath(
            CharacterStateBlock character,
            WorldStateBlock world,
            PlayerMetaBlock meta,
            string causeOfDeath)
        {
            meta ??= LoadPlayerMeta();
            var runGuid = character != null && !string.IsNullOrEmpty(character.RunGuid)
                ? character.RunGuid
                : Guid.NewGuid().ToString("N");

            if (character != null)
            {
                character.IsDead = true;
            }

            // 1. Write tombstone FIRST so even a power loss mid-delete can never resurrect this RunGuid.
            AppendTombstoneGuid(runGuid);
            meta.DeadRunGuids.Add(runGuid);

            // 2. Delete both the primary slot and any rolling crash-recovery file.
            if (File.Exists(SaveFilePath))
            {
                File.Delete(SaveFilePath);
            }

            if (File.Exists(AutosaveTempFilePath))
            {
                File.Delete(AutosaveTempFilePath);
            }

            // 3. Build and append the forensic, unscored run summary.
            var clock = new SimClock();
            if (world != null && world.ElapsedGameSeconds > 0d)
            {
                clock.RestoreElapsedGameSeconds(world.ElapsedGameSeconds);
            }

            var summary = new RunSummaryRecord
            {
                RunGuid = runGuid,
                DaysSurvived = clock.Day,
                DistanceTravelledMetres = character != null ? character.DistanceTravelledMetres : 0f,
                ZombiesKilled = character != null ? character.ZombiesKilled : 0,
                LowestCoreCelsius = character != null ? character.LowestCoreCelsius : 37.0f,
                HoursSpentWet = character != null ? character.HoursSpentWet : 0f,
                CauseOfDeath = string.IsNullOrWhiteSpace(causeOfDeath) ? "exposure" : causeOfDeath,
            };

            if (character != null)
            {
                summary.LastThreeFoodsEaten.AddRange(character.LastThreeFoodsEaten);
            }

            meta.RunHistory.Add(summary);
            SavePlayerMeta(meta);
            return summary;
        }

        /// <summary>
        /// Loads the single-slot save (or recovers from <c>autosave.tmp</c> after an unclean crash),
        /// applying delta containers onto <paramref name="baselineContainers"/>.
        /// <para>
        /// <b>Anti-resurrection invariant (M3 criterion 6):</b> Any file whose <c>RunGuid</c>
        /// appears in <c>permadeath.tomb</c> or <see cref="PlayerMetaBlock.DeadRunGuids"/>, or whose
        /// character died, is immediately purged and rejected.
        /// </para>
        /// </summary>
        public bool TryLoadOrRecover(
            IReadOnlyList<WorldContainer> baselineContainers,
            out WorldStateBlock world,
            out CharacterStateBlock character,
            out PlayerMetaBlock meta)
        {
            meta = LoadPlayerMeta();
            world = null;
            character = null;

            // Prefer newer valid file between save.dat and autosave.tmp, checking tombstones first.
            string candidatePath = null;
            var hasSave = File.Exists(SaveFilePath);
            var hasAuto = File.Exists(AutosaveTempFilePath);

            if (hasAuto && hasSave)
            {
                candidatePath = File.GetLastWriteTimeUtc(AutosaveTempFilePath) > File.GetLastWriteTimeUtc(SaveFilePath)
                    ? AutosaveTempFilePath
                    : SaveFilePath;
            }
            else if (hasSave)
            {
                candidatePath = SaveFilePath;
            }
            else if (hasAuto)
            {
                candidatePath = AutosaveTempFilePath;
            }

            if (candidatePath == null)
            {
                return false;
            }

            if (!TryReadThreeBlockFile(candidatePath, baselineContainers, meta, out world, out character))
            {
                // If autosave.tmp was rejected or corrupt, try falling back to save.dat (still subject to tombstone!).
                if (candidatePath == AutosaveTempFilePath && hasSave)
                {
                    return TryReadThreeBlockFile(SaveFilePath, baselineContainers, meta, out world, out character);
                }

                return false;
            }

            return true;
        }

        /// <summary>Loads <see cref="PlayerMetaBlock"/> independently of any active run.</summary>
        public PlayerMetaBlock LoadPlayerMeta()
        {
            var meta = new PlayerMetaBlock();
            LoadTombstonesInto(meta.DeadRunGuids);

            if (!File.Exists(MetaFilePath))
            {
                return meta;
            }

            using (var fs = new FileStream(MetaFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var br = new BinaryReader(fs, Encoding.UTF8))
            {
                var magic = br.ReadUInt32();
                if (magic != FileMagic)
                {
                    return meta;
                }

                var version = br.ReadUInt16();
                var tag = br.ReadUInt32();
                var len = br.ReadInt32();
                if (tag == BlockTagMeta && len >= 0)
                {
                    var endPos = fs.Position + len;
                    ReadMetaPayload(br, version, endPos, meta);
                }
            }

            LoadTombstonesInto(meta.DeadRunGuids);
            return meta;
        }

        /// <summary>Saves <see cref="PlayerMetaBlock"/> to <c>meta.dat</c>.</summary>
        public void SavePlayerMeta(PlayerMetaBlock meta)
        {
            if (meta == null)
            {
                return;
            }

            LoadTombstonesInto(meta.DeadRunGuids);
            using (var ms = new MemoryStream(1024))
            using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                bw.Write(FileMagic);
                bw.Write(CurrentSchemaVersion);
                WriteLengthPrefixedBlock(bw, BlockTagMeta, w => WriteMetaPayload(w, meta));
                bw.Flush();
                File.WriteAllBytes(MetaFilePath, ms.ToArray());
            }
        }

        private void WriteThreeBlockFile(
            string path,
            WorldStateBlock world,
            CharacterStateBlock character,
            PlayerMetaBlock meta)
        {
            world ??= new WorldStateBlock();
            character ??= new CharacterStateBlock();
            meta ??= new PlayerMetaBlock();

            var sw = Stopwatch.StartNew();
            byte[] bytes;
            using (var ms = new MemoryStream(64 * 1024))
            using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                bw.Write(FileMagic);
                bw.Write(CurrentSchemaVersion);
                bw.Write((byte)3); // 3 blocks: WorldState, CharacterState, PlayerMeta

                WriteLengthPrefixedBlock(bw, BlockTagWorld, w => WriteWorldPayload(w, world));
                WriteLengthPrefixedBlock(bw, BlockTagChar, w => WriteCharacterPayload(w, character));
                WriteLengthPrefixedBlock(bw, BlockTagMeta, w => WriteMetaPayload(w, meta));

                bw.Flush();
                bytes = ms.ToArray();
            }

            File.WriteAllBytes(path, bytes);
            sw.Stop();

            LastWriteSizeBytes = bytes.Length;
            LastWriteDurationMs = sw.Elapsed.TotalMilliseconds;
        }

        private bool TryReadThreeBlockFile(
            string path,
            IReadOnlyList<WorldContainer> baselineContainers,
            PlayerMetaBlock authoritativeMeta,
            out WorldStateBlock world,
            out CharacterStateBlock character)
        {
            world = null;
            character = null;

            if (!File.Exists(path))
            {
                return false;
            }

            var bytes = File.ReadAllBytes(path);
            using (var ms = new MemoryStream(bytes, writable: false))
            using (var br = new BinaryReader(ms, Encoding.UTF8))
            {
                if (ms.Length < 16 || br.ReadUInt32() != FileMagic)
                {
                    return false;
                }

                var version = br.ReadUInt16();
                var blockCount = br.ReadByte();

                for (var b = 0; b < blockCount && ms.Position + 8 <= ms.Length; b++)
                {
                    var tag = br.ReadUInt32();
                    var len = br.ReadInt32();
                    if (len < 0 || ms.Position + len > ms.Length)
                    {
                        return false;
                    }

                    var blockEnd = ms.Position + len;
                    if (tag == BlockTagWorld)
                    {
                        world = ReadWorldPayload(br, version, blockEnd, baselineContainers);
                    }
                    else if (tag == BlockTagChar)
                    {
                        character = ReadCharacterPayload(br, version, blockEnd);
                    }
                    else if (tag == BlockTagMeta)
                    {
                        ReadMetaPayload(br, version, blockEnd, authoritativeMeta);
                    }

                    // Schema tolerance: skip any newer trailing fields cleanly!
                    ms.Position = blockEnd;
                }
            }

            if (world == null || character == null)
            {
                return false;
            }

            // Anti-resurrection check against permadeath tombstones and character death state!
            if (character.IsDead || IsRunTombstoned(character.RunGuid, authoritativeMeta))
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                world = null;
                character = null;
                return false;
            }

            _lastAutosaveGameMinutes = world.ElapsedGameSeconds / 60.0;
            return true;
        }

        private bool IsSaveFileAlive(string path, PlayerMetaBlock meta)
        {
            return TryReadThreeBlockFile(path, null, meta, out _, out _);
        }

        private bool IsRunTombstoned(string runGuid, PlayerMetaBlock meta)
        {
            if (string.IsNullOrEmpty(runGuid))
            {
                return false;
            }

            if (meta != null && meta.DeadRunGuids.Contains(runGuid))
            {
                return true;
            }

            var set = new HashSet<string>(StringComparer.Ordinal);
            LoadTombstonesInto(set);
            return set.Contains(runGuid);
        }

        private void AppendTombstoneGuid(string runGuid)
        {
            if (string.IsNullOrEmpty(runGuid))
            {
                return;
            }

            File.AppendAllText(TombstoneFilePath, runGuid + Environment.NewLine, Encoding.UTF8);
        }

        private void LoadTombstonesInto(HashSet<string> destination)
        {
            if (!File.Exists(TombstoneFilePath))
            {
                return;
            }

            var lines = File.ReadAllLines(TombstoneFilePath, Encoding.UTF8);
            for (var i = 0; i < lines.Length; i++)
            {
                var trimmed = lines[i].Trim();
                if (trimmed.Length > 0)
                {
                    destination.Add(trimmed);
                }
            }
        }

        private static void WriteLengthPrefixedBlock(BinaryWriter outer, uint blockTag, Action<BinaryWriter> writeBody)
        {
            outer.Write(blockTag);
            using (var blockStream = new MemoryStream(4096))
            using (var blockWriter = new BinaryWriter(blockStream, Encoding.UTF8, leaveOpen: true))
            {
                writeBody(blockWriter);
                blockWriter.Flush();
                outer.Write((int)blockStream.Length);
                blockStream.Position = 0;
                blockStream.CopyTo(outer.BaseStream);
            }
        }

        // ================================================================================
        // BLOCK 1: WORLD STATE SERIALIZATION (DELTA CONTAINERS + COMPACT 6-BYTE ITEMS)
        // ================================================================================
        private static void WriteWorldPayload(BinaryWriter w, WorldStateBlock world)
        {
            w.Write(world.RegionSeed);
            w.Write(world.ElapsedGameSeconds);
            w.Write(world.GridFailureDay);
            w.Write((byte)world.CurrentWeather);
            w.Write(world.TakenAntifungalDosesMask);
            w.Write(world.DamGeneratorRestored);
            w.Write(world.DamGeneratorRunning);
            w.Write(world.DamGeneratorDieselLitres);
            w.Write(world.DamGeneratorTotalBurnedLitres);

            var nodes = world.DistrictNodes ?? Array.Empty<DistrictNode>();
            w.Write(nodes.Length);
            for (var i = 0; i < nodes.Length; i++)
            {
                var n = nodes[i];
                WriteFloat3(w, n.Centre);
                w.Write(n.RadiusMetres);
                w.Write(n.Population);
                w.Write((byte)n.Aggregation);
                w.Write(n.AltitudeOffsetCelsius);
                w.Write(n.Attraction);
                w.Write(n.IsStiffened);
                w.Write(n.IsConsolidationSink);
                w.Write(n.PreservedAlertMinutes);
                w.Write(n.CorpseCount);
            }

            var edges = world.DistrictEdges ?? Array.Empty<DistrictEdge>();
            w.Write(edges.Length);
            for (var i = 0; i < edges.Length; i++)
            {
                w.Write(edges[i].NodeA);
                w.Write(edges[i].NodeB);
                w.Write(edges[i].LengthMetres);
                w.Write(edges[i].PendingFlow);
            }

            w.Write(world.Portals.Count);
            for (var i = 0; i < world.Portals.Count; i++)
            {
                var p = world.Portals[i];
                w.Write(p.PortalIndex);
                w.Write((byte)p.State);
                w.Write(p.PlankCount);
                w.Write(p.BarricadeHealth);
            }

            // Delta-only container serialization (docs/09, 9.7): only write changed/searched containers!
            var changedCount = 0;
            for (var i = 0; i < world.Containers.Count; i++)
            {
                if (world.Containers[i].HasChangedFromBaseline)
                {
                    changedCount++;
                }
            }

            w.Write(changedCount);
            for (var i = 0; i < world.Containers.Count; i++)
            {
                var c = world.Containers[i];
                if (!c.HasChangedFromBaseline)
                {
                    continue;
                }

                w.Write(c.Id);
                w.Write(c.IsSearched);
                w.Write(c.IsPlayerDroppedCache);
                if (c.IsPlayerDroppedCache)
                {
                    w.Write(c.DisplayName);
                    w.Write(c.DistrictId);
                    WriteFloat3(w, c.WorldPosition);
                }

                w.Write((ushort)c.Items.Count);
                for (var j = 0; j < c.Items.Count; j++)
                {
                    WriteCompactItem(w, c.Items[j]);
                }
            }
        }

        private static WorldStateBlock ReadWorldPayload(
            BinaryReader r,
            ushort version,
            long blockEnd,
            IReadOnlyList<WorldContainer> baselineContainers)
        {
            var world = new WorldStateBlock
            {
                RegionSeed = r.ReadUInt32(),
                ElapsedGameSeconds = r.ReadDouble(),
                GridFailureDay = r.ReadInt32(),
                CurrentWeather = (WeatherState)r.ReadByte(),
                TakenAntifungalDosesMask = r.ReadByte(),
                DamGeneratorRestored = r.ReadBoolean(),
                DamGeneratorRunning = r.ReadBoolean(),
                DamGeneratorDieselLitres = r.ReadSingle(),
                DamGeneratorTotalBurnedLitres = r.ReadSingle(),
            };

            var nodeCount = r.ReadInt32();
            world.DistrictNodes = new DistrictNode[nodeCount];
            for (var i = 0; i < nodeCount; i++)
            {
                world.DistrictNodes[i] = new DistrictNode
                {
                    Centre = ReadFloat3(r),
                    RadiusMetres = r.ReadSingle(),
                    Population = r.ReadInt32(),
                    Aggregation = (AggregationLevel)r.ReadByte(),
                    AltitudeOffsetCelsius = r.ReadSingle(),
                    Attraction = r.ReadSingle(),
                    IsStiffened = r.ReadByte(),
                    IsConsolidationSink = r.ReadByte(),
                    PreservedAlertMinutes = r.ReadSingle(),
                    CorpseCount = r.ReadInt32(),
                };
            }

            var edgeCount = r.ReadInt32();
            world.DistrictEdges = new DistrictEdge[edgeCount];
            for (var i = 0; i < edgeCount; i++)
            {
                world.DistrictEdges[i] = new DistrictEdge
                {
                    NodeA = r.ReadInt32(),
                    NodeB = r.ReadInt32(),
                    LengthMetres = r.ReadSingle(),
                    PendingFlow = r.ReadSingle(),
                };
            }

            var portalCount = r.ReadInt32();
            for (var i = 0; i < portalCount; i++)
            {
                world.Portals.Add(new SavedPortalRecord
                {
                    PortalIndex = r.ReadInt32(),
                    State = (PortalState)r.ReadByte(),
                    PlankCount = r.ReadByte(),
                    BarricadeHealth = r.ReadSingle(),
                });
            }

            var byId = new Dictionary<string, WorldContainer>(StringComparer.Ordinal);
            if (baselineContainers != null)
            {
                for (var i = 0; i < baselineContainers.Count; i++)
                {
                    var clonedContainer = CloneBaselineContainer(baselineContainers[i]);
                    world.Containers.Add(clonedContainer);
                    byId[clonedContainer.Id] = clonedContainer;
                }
            }

            var deltaCount = r.ReadInt32();
            for (var i = 0; i < deltaCount; i++)
            {
                var id = r.ReadString();
                var isSearched = r.ReadBoolean();
                var isDropped = r.ReadBoolean();
                string droppedName = "Dropped Cache";
                string droppedDistrict = "ground";
                float3 droppedPos = default;

                if (isDropped)
                {
                    droppedName = r.ReadString();
                    droppedDistrict = r.ReadString();
                    droppedPos = ReadFloat3(r);
                }

                var itemCount = r.ReadUInt16();
                var items = new List<ItemInstance>(itemCount);
                for (var j = 0; j < itemCount; j++)
                {
                    items.Add(ReadCompactItem(r));
                }

                if (byId.TryGetValue(id, out var target))
                {
                    target.RestoreSavedState(isSearched, items);
                }
                else
                {
                    var created = new WorldContainer(
                        id,
                        droppedName,
                        droppedDistrict,
                        searchSeconds: 2.0f,
                        capacityKg: 80f,
                        isPlayerDroppedCache: isDropped,
                        worldPosition: droppedPos);
                    created.RestoreSavedState(isSearched, items);
                    world.Containers.Add(created);
                    byId[id] = created;
                }
            }

            return world;
        }

        private static WorldContainer CloneBaselineContainer(WorldContainer src)
        {
            var copy = new WorldContainer(
                src.Id,
                src.DisplayName,
                src.DistrictId,
                src.SearchDurationSeconds,
                src.CapacityKg,
                src.IsIndoors,
                src.IsRefrigerator,
                src.IsChestFreezer,
                src.IsPlayerDroppedCache,
                src.WorldPosition);

            var clonedItems = new List<ItemInstance>(src.Items.Count);
            for (var i = 0; i < src.Items.Count; i++)
            {
                clonedItems.Add(src.Items[i].Clone());
            }

            copy.GenerateBaselineOnce(clonedItems);
            return copy;
        }

        // ================================================================================
        // BLOCK 2: CHARACTER STATE SERIALIZATION
        // ================================================================================
        private static void WriteCharacterPayload(BinaryWriter w, CharacterStateBlock c)
        {
            w.Write(c.RunGuid ?? string.Empty);
            w.Write(c.IsDead);
            w.Write((byte)c.Trait);
            WriteFloat3(w, c.Position);
            w.Write(c.YawDegrees);

            w.Write(c.Needs.Calories);
            w.Write(c.Needs.HydrationPercent);
            w.Write(c.Needs.FatiguePercent);
            w.Write(c.CoreTemp.Celsius);
            w.Write(c.Stamina.Current);

            // Body & Wounds
            w.Write(c.Body.Blood);
            w.Write(c.Body.BacterialInfection);
            w.Write(c.Body.OnAntibiotics);
            w.Write(c.Body.OnPainkillers);
            w.Write((ushort)c.Body.Wounds.Count);
            for (var i = 0; i < c.Body.Wounds.Count; i++)
            {
                var wound = c.Body.Wounds[i];
                w.Write((byte)wound.Type);
                w.Write((byte)wound.Part);
                w.Write(wound.IsBandaged);
                w.Write(wound.IsCleaned);
                w.Write(wound.IsSutured);
                w.Write(wound.IsSplinted);
                w.Write(wound.HasEmbeddedGlass);
                w.Write(wound.Healing);
                w.Write(wound.AgeHours);
            }

            // Illnesses
            w.Write(c.Illnesses.OnAntibiotics);
            w.Write((byte)c.Illnesses.Active.Count);
            for (var i = 0; i < c.Illnesses.Active.Count; i++)
            {
                w.Write((byte)c.Illnesses.Active[i].Kind);
                w.Write(c.Illnesses.Active[i].ElapsedHours);
            }

            // BiteInfection
            w.Write(c.Bite.IsInfected);
            w.Write(c.Bite.WasCuredOnce);
            w.Write(c.Bite.TotalBitesThisRun);
            w.Write(c.Bite.ElapsedSinceBiteHours);
            w.Write(c.Bite.CourseElapsedHours);
            w.Write(c.Bite.DosesAdministered);
            w.Write((byte)c.Bite.CourseState);
            w.Write((byte)c.Bite.FailureReason);
            c.Bite.GetInternalTimers(out var sinceDose, out var sleepDay, out var completedDays, out var boundBldg);
            w.Write(sinceDose);
            w.Write(sleepDay);
            w.Write(completedDays);
            w.Write(boundBldg);
            w.Write(c.Bite.HasUnacknowledgedBiteNotification);

            // Inventory (loose items, 9 worn slots, carried bag)
            w.Write((ushort)c.Inventory.Items.Count);
            for (var i = 0; i < c.Inventory.Items.Count; i++)
            {
                WriteCompactItem(w, c.Inventory.Items[i]);
            }

            w.Write((byte)c.Inventory.WornSlots.Count);
            foreach (var kv in c.Inventory.WornSlots)
            {
                w.Write((byte)kv.Key);
                WriteCompactItem(w, kv.Value);
            }

            w.Write(c.Inventory.CarriedBag != null);
            if (c.Inventory.CarriedBag != null)
            {
                WriteCompactItem(w, c.Inventory.CarriedBag);
            }

            // Proficiencies
            for (var i = 0; i < ProficiencySystem.AllKinds.Length; i++)
            {
                var kind = ProficiencySystem.AllKinds[i];
                w.Write(c.Proficiencies.GetPracticePoints(kind));
                w.Write(c.Proficiencies.GetManualBoostActionsRemaining(kind));
            }

            // Known recipes
            w.Write((ushort)c.Crafting.KnownRecipeIds.Count);
            foreach (var id in c.Crafting.KnownRecipeIds)
            {
                w.Write(id);
            }

            // Paper map pencil markers
            w.Write((ushort)c.MapMarkers.Count);
            for (var i = 0; i < c.MapMarkers.Count; i++)
            {
                w.Write(c.MapMarkers[i].GlyphKind);
                w.Write(c.MapMarkers[i].WorldXZ.x);
                w.Write(c.MapMarkers[i].WorldXZ.y);
                w.Write(c.MapMarkers[i].PlacedFromLookoutTower);
            }

            // Forensic telemetry
            w.Write(c.DistanceTravelledMetres);
            w.Write(c.ZombiesKilled);
            w.Write(c.LowestCoreCelsius);
            w.Write(c.HoursSpentWet);
            w.Write((byte)c.LastThreeFoodsEaten.Count);
            for (var i = 0; i < c.LastThreeFoodsEaten.Count; i++)
            {
                w.Write(c.LastThreeFoodsEaten[i] ?? string.Empty);
            }
        }

        private static CharacterStateBlock ReadCharacterPayload(BinaryReader r, ushort version, long blockEnd)
        {
            var c = new CharacterStateBlock
            {
                RunGuid = r.ReadString(),
                IsDead = r.ReadBoolean(),
                Trait = (StartingTrait)r.ReadByte(),
                Position = ReadFloat3(r),
                YawDegrees = r.ReadSingle(),
            };

            var cal = r.ReadSingle();
            var hyd = r.ReadSingle();
            var fat = r.ReadSingle();
            c.Needs.Set(cal, hyd, fat);
            c.CoreTemp.SetCelsius(r.ReadSingle());
            c.Stamina.Set(r.ReadSingle());

            // Body & Wounds
            var blood = r.ReadSingle();
            var bacterial = r.ReadSingle();
            var bodyAbx = r.ReadBoolean();
            var painkillers = r.ReadBoolean();
            var woundCount = r.ReadUInt16();
            var wounds = new List<Wound>(woundCount);
            for (var i = 0; i < woundCount; i++)
            {
                var wType = (WoundType)r.ReadByte();
                var wPart = (BodyPart)r.ReadByte();
                var wound = new Wound(wType, wPart)
                {
                    IsBandaged = r.ReadBoolean(),
                    IsCleaned = r.ReadBoolean(),
                    IsSutured = r.ReadBoolean(),
                    IsSplinted = r.ReadBoolean(),
                    HasEmbeddedGlass = r.ReadBoolean(),
                };
                var heal = r.ReadSingle();
                var age = r.ReadSingle();
                wound.RestoreProgress(heal, age);
                wounds.Add(wound);
            }

            c.Body.RestoreSavedState(blood, bacterial, bodyAbx, painkillers, wounds);

            // Illnesses
            var illAbx = r.ReadBoolean();
            var illCount = r.ReadByte();
            var illEntries = new List<(IllnessKind, float)>(illCount);
            for (var i = 0; i < illCount; i++)
            {
                var kind = (IllnessKind)r.ReadByte();
                var elapsed = r.ReadSingle();
                illEntries.Add((kind, elapsed));
            }

            c.Illnesses.RestoreSavedState(illAbx, illEntries);

            // BiteInfection
            c.Bite.RestoreSavedState(
                isInfected: r.ReadBoolean(),
                wasCuredOnce: r.ReadBoolean(),
                totalBitesThisRun: r.ReadInt32(),
                elapsedSinceBiteHours: r.ReadSingle(),
                courseElapsedHours: r.ReadSingle(),
                dosesAdministered: r.ReadInt32(),
                courseState: (AntifungalCourseState)r.ReadByte(),
                failureReason: (AntifungalFailureReason)r.ReadByte(),
                hoursSinceLastDose: r.ReadSingle(),
                sleepHoursInCurrentDay: r.ReadSingle(),
                completedTreatmentDays: r.ReadInt32(),
                boundBuildingId: r.ReadInt32(),
                hasUnacknowledgedNotification: r.ReadBoolean());

            // Inventory
            c.Inventory.ClearAll();
            var looseCount = r.ReadUInt16();
            var looseTemp = new List<ItemInstance>(looseCount);
            for (var i = 0; i < looseCount; i++)
            {
                looseTemp.Add(ReadCompactItem(r));
            }

            var wornCount = r.ReadByte();
            for (var i = 0; i < wornCount; i++)
            {
                var slot = (GarmentSlot)r.ReadByte();
                var wornItem = ReadCompactItem(r);
                if (slot == GarmentSlot.Back && wornItem.Spec.IsContainer)
                {
                    c.Inventory.EquipPackOrBag(wornItem);
                }
                else
                {
                    c.Inventory.EquipClothing(wornItem);
                }
            }

            if (r.ReadBoolean())
            {
                var bag = ReadCompactItem(r);
                c.Inventory.EquipPackOrBag(bag);
            }

            for (var i = 0; i < looseTemp.Count; i++)
            {
                c.Inventory.TryAdd(looseTemp[i], allowOverload: true, allowAbove130: true);
            }

            // Proficiencies
            c.Proficiencies.ApplyStartingTrait(c.Trait);
            for (var i = 0; i < ProficiencySystem.AllKinds.Length; i++)
            {
                var kind = ProficiencySystem.AllKinds[i];
                var pts = r.ReadSingle();
                var boost = r.ReadInt32();
                c.Proficiencies.SetRawState(kind, pts, boost);
            }

            // Known recipes
            var recipeCount = r.ReadUInt16();
            var recipes = new List<string>(recipeCount);
            for (var i = 0; i < recipeCount; i++)
            {
                recipes.Add(r.ReadString());
            }

            c.Crafting.RestoreKnownRecipes(recipes);

            // Paper map markers
            var markerCount = r.ReadUInt16();
            for (var i = 0; i < markerCount; i++)
            {
                c.MapMarkers.Add(new SavedMapMarkerRecord
                {
                    GlyphKind = r.ReadByte(),
                    WorldXZ = new float2(r.ReadSingle(), r.ReadSingle()),
                    PlacedFromLookoutTower = r.ReadBoolean(),
                });
            }

            // Forensic telemetry
            c.DistanceTravelledMetres = r.ReadSingle();
            c.ZombiesKilled = r.ReadInt32();
            c.LowestCoreCelsius = r.ReadSingle();
            c.HoursSpentWet = r.ReadSingle();
            var foodsCount = r.ReadByte();
            for (var i = 0; i < foodsCount; i++)
            {
                c.LastThreeFoodsEaten.Add(r.ReadString());
            }

            return c;
        }

        // ================================================================================
        // BLOCK 3: PLAYER META SERIALIZATION
        // ================================================================================
        private static void WriteMetaPayload(BinaryWriter w, PlayerMetaBlock meta)
        {
            w.Write(meta.AccessibilityBitmask);
            w.Write(meta.AccessibilityTextScalePercent);
            w.Write(meta.MasterVolume);

            w.Write(meta.DeadRunGuids.Count);
            foreach (var guid in meta.DeadRunGuids)
            {
                w.Write(guid);
            }

            w.Write(meta.RunHistory.Count);
            for (var i = 0; i < meta.RunHistory.Count; i++)
            {
                var h = meta.RunHistory[i];
                w.Write(h.RunGuid ?? string.Empty);
                w.Write(h.DaysSurvived);
                w.Write(h.DistanceTravelledMetres);
                w.Write(h.ZombiesKilled);
                w.Write(h.LowestCoreCelsius);
                w.Write(h.HoursSpentWet);
                w.Write(h.CauseOfDeath ?? string.Empty);
                w.Write((byte)h.LastThreeFoodsEaten.Count);
                for (var f = 0; f < h.LastThreeFoodsEaten.Count; f++)
                {
                    w.Write(h.LastThreeFoodsEaten[f] ?? string.Empty);
                }
            }
        }

        private static void ReadMetaPayload(BinaryReader r, ushort version, long blockEnd, PlayerMetaBlock meta)
        {
            meta.AccessibilityBitmask = r.ReadUInt16();
            meta.AccessibilityTextScalePercent = r.ReadInt32();
            meta.MasterVolume = r.ReadSingle();

            var deadCount = r.ReadInt32();
            for (var i = 0; i < deadCount; i++)
            {
                meta.DeadRunGuids.Add(r.ReadString());
            }

            meta.RunHistory.Clear();
            var histCount = r.ReadInt32();
            for (var i = 0; i < histCount; i++)
            {
                var rec = new RunSummaryRecord
                {
                    RunGuid = r.ReadString(),
                    DaysSurvived = r.ReadInt32(),
                    DistanceTravelledMetres = r.ReadSingle(),
                    ZombiesKilled = r.ReadInt32(),
                    LowestCoreCelsius = r.ReadSingle(),
                    HoursSpentWet = r.ReadSingle(),
                    CauseOfDeath = r.ReadString(),
                };
                var foodCount = r.ReadByte();
                for (var f = 0; f < foodCount; f++)
                {
                    rec.LastThreeFoodsEaten.Add(r.ReadString());
                }

                meta.RunHistory.Add(rec);
            }
        }

        // ================================================================================
        // COMPACT 6-BYTE ITEM INSTANCE RECORD (docs/09, 9.7)
        // (definitionId: ushort, condition: byte, wetness: byte, flags: byte, count: byte)
        // ================================================================================
        private static void WriteCompactItem(BinaryWriter w, ItemInstance item)
        {
            var spec = item.Spec;
            var defaultCondCeiling = spec.HasCondition ? 1f : 0f;
            var hasExtended =
                math.abs(item.ConditionCeiling - defaultCondCeiling) > 0.004f
                || math.abs(item.InsulationCeilingMultiplier - 1f) > 0.004f
                || item.RemainingUses != spec.MaxUses
                || item.SpoilProgress > 0.004f
                || item.FoodState != FoodState.Fresh
                || item.WaterQuality != spec.DefaultWaterQuality
                || item.AmmoLoaded != 0;

            var hasNested = item.Contents.Count > 0;

            byte flags = 0;
            if (item.IsFrozen)
            {
                flags |= ItemFlagFrozen;
            }

            if (item.IsRuined)
            {
                flags |= ItemFlagRuined;
            }

            if (hasExtended)
            {
                flags |= ItemFlagHasExtended;
            }

            if (hasNested)
            {
                flags |= ItemFlagHasNested;
            }

            // Core 6-byte tuple verbatim from docs/09, 9.7:
            w.Write(item.NumericId);
            w.Write(QuantizeByte(item.Condition));
            w.Write(QuantizeByte(item.Wetness));
            w.Write(flags);
            w.Write((byte)math.clamp(item.StackCount, 1, 255));

            if (hasExtended)
            {
                w.Write(QuantizeByte(item.ConditionCeiling));
                w.Write(QuantizeByte(item.InsulationCeilingMultiplier));
                w.Write((byte)math.clamp(item.RemainingUses, 0, 255));
                w.Write(QuantizeByte(item.SpoilProgress));
                w.Write((byte)item.FoodState);
                w.Write((byte)item.WaterQuality);
                w.Write((byte)math.clamp(item.AmmoLoaded, 0, 255));
            }

            if (hasNested)
            {
                w.Write((ushort)item.Contents.Count);
                for (var i = 0; i < item.Contents.Count; i++)
                {
                    WriteCompactItem(w, item.Contents[i]);
                }
            }
        }

        private static ItemInstance ReadCompactItem(BinaryReader r)
        {
            var numericId = r.ReadUInt16();
            var condByte = r.ReadByte();
            var wetByte = r.ReadByte();
            var flags = r.ReadByte();
            var count = r.ReadByte();

            var spec = ItemCatalog.GetByNumericId(numericId);
            var item = new ItemInstance(spec, count)
            {
                Condition = spec.HasCondition ? DequantizeByte(condByte) : 0f,
                Wetness = DequantizeByte(wetByte),
                IsFrozen = (flags & ItemFlagFrozen) != 0,
                IsRuined = (flags & ItemFlagRuined) != 0,
            };

            if ((flags & ItemFlagHasExtended) != 0)
            {
                item.ConditionCeiling = DequantizeByte(r.ReadByte());
                item.InsulationCeilingMultiplier = DequantizeByte(r.ReadByte());
                item.RemainingUses = r.ReadByte();
                item.SpoilProgress = DequantizeByte(r.ReadByte());
                item.FoodState = (FoodState)r.ReadByte();
                item.WaterQuality = (WaterQuality)r.ReadByte();
                item.AmmoLoaded = r.ReadByte();
            }

            if ((flags & ItemFlagHasNested) != 0)
            {
                var nestedCount = r.ReadUInt16();
                for (var i = 0; i < nestedCount; i++)
                {
                    var child = ReadCompactItem(r);
                    item.TryStoreInside(child, allowOverCapacity: true);
                }
            }

            return item;
        }

        private static byte QuantizeByte(float v) => (byte)math.clamp((int)math.round(v * 255f), 0, 255);
        private static float DequantizeByte(byte b) => b / 255f;

        private static void WriteFloat3(BinaryWriter w, float3 v)
        {
            w.Write(v.x);
            w.Write(v.y);
            w.Write(v.z);
        }

        private static float3 ReadFloat3(BinaryReader r) =>
            new float3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    }
}
