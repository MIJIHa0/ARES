#nullable disable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace EpochOfWar.Core
{
    public enum WorldMapNodeType
    {
        Start = 0,
        Battle = 1,
        Blacksmith = 2,
        Merchant = 3,
        Event = 4,
        Boss = 5
    }

    [Serializable]
    public sealed class WorldMapNodeState
    {
        public int tileIndex;
        public WorldMapNodeType nodeType;
        public string locationId;
        public string stageId;
        public string eventId;
        public float mapX;
        public float mapY;
        public bool visited;
    }

    [Serializable]
    public sealed class WeaponUpgradeEntry
    {
        public string weaponId;
        public int level;
    }

    [Serializable]
    public sealed class ActiveItemSlotState
    {
        public string itemId;
        public int charges;
        public int maxCharges;
        public int checkpointSnapshotCharges;
    }

    [Serializable]
    public sealed class RunStateData
    {
        public int schemaVersion = 1;
        public int eraOrder = 1;
        public int seed = 216;
        public bool preferenceChosen;
        public WorldMapNodeType preferredNodeType = WorldMapNodeType.Blacksmith;
        public int currentTileIndex;
        public int warSmoke;
        public int gold = 90;
        public int rollsTaken;
        public int visitedBattleCount;
        public int visitedBlacksmithCount;
        public int commonBattlesCleared;
        public int lastRolledDie = 1;
        public string lastPityTag = string.Empty;
        public WorldMapNodeState[] nodes = Array.Empty<WorldMapNodeState>();

        public string[] ownedWeaponIds = { "wep_e1_pilum", "wep_e1_gladius", "wep_e1_recurve_bow" };
        public WeaponUpgradeEntry[] weaponUpgrades = Array.Empty<WeaponUpgradeEntry>();
        public string equippedMeleeWeaponId = "wep_e1_pilum";
        public string equippedRangedWeaponId = "wep_e1_recurve_bow";

        public ActiveItemSlotState[] activeItems =
        {
            new ActiveItemSlotState(),
            new ActiveItemSlotState()
        };
        public string[] ownedRelicIds = Array.Empty<string>();

        public string pendingBattleStageId = string.Empty;
        public int pendingBattleNodeIndex = -1;
        public int pendingBattleBonusGold;
        public bool pendingBattleIsBoss;
        public bool pendingBattleSuspended;

        public string[] claimedSpawns = Array.Empty<string>();
        public string fieldScene;
        public int fieldWave, fieldBatch, fieldFlags, fieldEscrow, fieldPaid;
        public string campaignKey, fieldInstance, settledInstance;
        public bool fieldWaiting, supplyOpen, campaignFinished;
        public bool fieldEliteDown, fieldSpan;
        public int medallionHealed;
        public bool finalPending, supplyUsed;
        public int clearedMask;
        public bool awaitingPostBossChoice;
        public bool postBossChoiceCompleted;
        public bool era1Completed;
        public string savedAtUtc = string.Empty;
    }

    public readonly struct DiceRollOutcome
    {
        public readonly int FaceValue;
        public readonly int FromTile;
        public readonly int ToTile;
        public readonly string PityTag;

        public DiceRollOutcome(int faceValue, int fromTile, int toTile, string pityTag)
        {
            FaceValue = faceValue;
            FromTile = fromTile;
            ToTile = toTile;
            PityTag = pityTag ?? string.Empty;
        }
    }

    public static class WorldMapTrackGenerator
    {
        private static readonly string[] Era1EventIds =
        {
            "evt_e1_arab_caravan",
            "evt_e1_ruined_shrine",
            "evt_e1_gaul_deserter"
        };

        private static readonly string[] Era2EventIds =
        {
            "evt_e2_venetian_galley",
            "evt_e2_templar_chapel",
            "evt_e2_calais_bowyer"
        };

        /// <summary>
        /// Generates a geographically accurate 13-node (Tile 0 Start .. Tile 11 Path .. Tile 12 Boss)
        /// track for the era satisfying:
        /// 1. Node thresholds from eras.json (Battle 4..6, Blacksmith 1..3, Merchant 1..3, Event 2..3)
        /// 2. 3-segment preference pity (1..4, 5..8, 9..11 each >= 1 preferred node)
        /// 3. Authentic geographic battle anchors (Alesia on Tile 1 Gaul, Thermopylae on Tile 4 Greece, Cannae on Tile 12 Apulia)
        /// 4. Tile 5 anchored as Blacksmith (reachable in 1 legal die roll from Tiles 1, 2, 3, and 4)
        ///    so every Era 1 run can deterministically guarantee >= 1 Battle AND >= 1 Blacksmith.
        /// </summary>
        public static WorldMapNodeState[] GenerateEraTrack(
            EraData era,
            CampaignRules rules,
            WorldMapNodeType preference,
            int seed)
        {
            if (era == null)
                throw new ArgumentNullException(nameof(era));
            if (rules == null)
                throw new ArgumentNullException(nameof(rules));

            int trackSpaces = Math.Max(12, rules.trackSpacesPerEra);
            int totalNodes = trackSpaces + 1; // 0..12
            var rng = new System.Random(seed);

            var types = new WorldMapNodeType[totalNodes];
            types[0] = WorldMapNodeType.Start;
            types[trackSpaces] = WorldMapNodeType.Boss;

            // Anchor authentic geographic battle sites & guaranteed reachable Blacksmith on Era 1:
            // Tile 1 = Alesia (Gaul, Battle), Tile 4 = Thermopylae (Greece, Battle), Tile 5 = Blacksmith
            var locked = new bool[totalNodes];
            locked[0] = true;
            locked[trackSpaces] = true;

            if ((era.order == 1 || era.order == 2) && totalNodes >= 13)
            {
                types[1] = WorldMapNodeType.Battle;     // Era 1: Alesia (Gaul) | Era 2: Orleans (France)
                locked[1] = true;
                types[4] = WorldMapNodeType.Battle;     // Era 1: Thermopylae (Greece) | Era 2: Acre (Levant)
                locked[4] = true;
                types[5] = WorldMapNodeType.Blacksmith; // Reachable in 1..4 steps from Tiles 1..4
                locked[5] = true;
            }

            // Normalize preference to one of the 3 valid player preferences
            if (preference != WorldMapNodeType.Blacksmith &&
                preference != WorldMapNodeType.Merchant &&
                preference != WorldMapNodeType.Event)
            {
                preference = WorldMapNodeType.Blacksmith;
            }

            // 1. Place preference pity in each segment (1..4, 5..8, 9..11)
            if (rules.preferencePitySegments != null)
            {
                foreach (PreferencePitySegment seg in rules.preferencePitySegments)
                {
                    if (seg == null || seg.guaranteedCount <= 0)
                        continue;

                    int start = Math.Max(1, seg.startTile);
                    int end = Math.Min(trackSpaces - 1, seg.endTile);
                    int existing = 0;
                    var freeSlots = new List<int>();
                    for (int i = start; i <= end; i++)
                    {
                        if (locked[i])
                        {
                            if (types[i] == preference)
                                existing++;
                        }
                        else
                        {
                            freeSlots.Add(i);
                        }
                    }

                    int needed = Math.Max(0, seg.guaranteedCount - existing);
                    for (int k = 0; k < needed && freeSlots.Count > 0; k++)
                    {
                        int pickIdx = rng.Next(freeSlots.Count);
                        int tile = freeSlots[pickIdx];
                        freeSlots.RemoveAt(pickIdx);
                        types[tile] = preference;
                        locked[tile] = true;
                    }
                }
            }

            // 2. Count what's placed so far and satisfy remaining min/max thresholds
            int battleCount = CountType(types, locked, 1, trackSpaces - 1, WorldMapNodeType.Battle);
            int smithCount = CountType(types, locked, 1, trackSpaces - 1, WorldMapNodeType.Blacksmith);
            int merchCount = CountType(types, locked, 1, trackSpaces - 1, WorldMapNodeType.Merchant);
            int eventCount = CountType(types, locked, 1, trackSpaces - 1, WorldMapNodeType.Event);

            var openTiles = new List<int>();
            for (int i = 1; i < trackSpaces; i++)
            {
                if (!locked[i])
                    openTiles.Add(i);
            }
            Shuffle(openTiles, rng);

            var th = rules.nodeThresholdsPerEra;
            int minBattle = th?.Battle?.min ?? 4;
            int maxBattle = th?.Battle?.max ?? 6;
            int minSmith = th?.Blacksmith?.min ?? 1;
            int maxSmith = th?.Blacksmith?.max ?? 3;
            int minMerch = th?.Merchant?.min ?? 1;
            int maxMerch = th?.Merchant?.max ?? 3;
            int minEvent = th?.Event?.min ?? 2;
            int maxEvent = th?.Event?.max ?? 3;

            var toAssign = new List<WorldMapNodeType>();
            while (battleCount < minBattle) { toAssign.Add(WorldMapNodeType.Battle); battleCount++; }
            while (smithCount < minSmith) { toAssign.Add(WorldMapNodeType.Blacksmith); smithCount++; }
            while (merchCount < minMerch) { toAssign.Add(WorldMapNodeType.Merchant); merchCount++; }
            while (eventCount < minEvent) { toAssign.Add(WorldMapNodeType.Event); eventCount++; }

            while (toAssign.Count < openTiles.Count)
            {
                var candidates = new List<WorldMapNodeType>();
                if (battleCount < maxBattle) candidates.Add(WorldMapNodeType.Battle);
                if (smithCount < maxSmith) candidates.Add(WorldMapNodeType.Blacksmith);
                if (merchCount < maxMerch) candidates.Add(WorldMapNodeType.Merchant);
                if (eventCount < maxEvent) candidates.Add(WorldMapNodeType.Event);

                if (candidates.Count == 0)
                    candidates.Add(WorldMapNodeType.Battle);

                WorldMapNodeType chosen = candidates[rng.Next(candidates.Count)];
                toAssign.Add(chosen);
                switch (chosen)
                {
                    case WorldMapNodeType.Battle: battleCount++; break;
                    case WorldMapNodeType.Blacksmith: smithCount++; break;
                    case WorldMapNodeType.Merchant: merchCount++; break;
                    case WorldMapNodeType.Event: eventCount++; break;
                }
            }

            Shuffle(toAssign, rng);
            for (int i = 0; i < openTiles.Count && i < toAssign.Count; i++)
            {
                types[openTiles[i]] = toAssign[i];
                locked[openTiles[i]] = true;
            }

            // 3. Build node states paired with geographically accurate Era locations
            var nodes = new WorldMapNodeState[totalNodes];
            string[] eventPool = era.order == 2 ? Era2EventIds : Era1EventIds;
            int eventCursor = Math.Abs(seed) % eventPool.Length;
            for (int i = 0; i < totalNodes; i++)
            {
                MapLocationData loc = ResolveLocation(era, i, totalNodes);
                string stageId = ResolveStageForTile(era, i, types[i]);
                string eventId = string.Empty;
                if (types[i] == WorldMapNodeType.Event)
                {
                    eventId = eventPool[eventCursor % eventPool.Length];
                    eventCursor++;
                }

                nodes[i] = new WorldMapNodeState
                {
                    tileIndex = i,
                    nodeType = types[i],
                    locationId = loc != null ? loc.id : $"loc_tile_{i}",
                    stageId = stageId,
                    eventId = eventId,
                    mapX = loc != null ? loc.mapX : Mathf.Lerp(0.45f, 0.58f, i / (float)trackSpaces),
                    mapY = loc != null ? loc.mapY : 0.44f,
                    visited = i == 0
                };
            }

            return nodes;
        }

        private static string ResolveStageForTile(EraData era, int tileIndex, WorldMapNodeType type)
        {
            if (type == WorldMapNodeType.Boss)
                return !string.IsNullOrEmpty(era.bossStageId) ? era.bossStageId : "Era1_Boss_Cannae";
            if (type != WorldMapNodeType.Battle)
                return string.Empty;

            if (era.order == 1)
            {
                // Geographically accurate stage pairing:
                // Western Mediterranean / Gaul / Italy (1, 2, 10, 11) -> Alesia Ramparts
                // Eastern Mediterranean / Greece / Anatolia / Levant / Egypt (3..9) -> Thermopylae Pass
                if (tileIndex == 1 || tileIndex == 2 || tileIndex == 10 || tileIndex == 11)
                    return "Era1_Alesia";
                return "Era1_Thermopylae";
            }

            if (era.order == 2)
            {
                // Western / Central Europe (1, 2, 8, 9, 10, 11) -> Orléans Rain Siege Bridge
                // Crusades / Levant / Balkans (3..7) -> Burning Keep of Acre
                if (tileIndex == 1 || tileIndex == 2 || tileIndex >= 8)
                    return "Era2_RainSiegeBridge";
                return "Era2_BurningKeep";
            }

            if (era.commonStageIds != null && era.commonStageIds.Length > 0)
                return era.commonStageIds[tileIndex % era.commonStageIds.Length];
            return "Era1_Thermopylae";
        }

        private static MapLocationData ResolveLocation(EraData era, int tileIndex, int totalNodes)
        {
            if (era.mapLocations == null || era.mapLocations.Length == 0)
                return null;
            if (tileIndex < era.mapLocations.Length)
                return era.mapLocations[tileIndex];
            if (tileIndex == totalNodes - 1)
                return era.mapLocations[era.mapLocations.Length - 1];
            return era.mapLocations[tileIndex % era.mapLocations.Length];
        }

        private static int CountType(WorldMapNodeType[] types, bool[] locked, int start, int end, WorldMapNodeType target)
        {
            int count = 0;
            for (int i = start; i <= end; i++)
            {
                if (locked[i] && types[i] == target)
                    count++;
            }
            return count;
        }

        private static void Shuffle<T>(List<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }

    public static class WorldMapDiceRoller
    {
        private static readonly int[] DefaultFaces = { 1, 2, 2, 3, 3, 4 };

        /// <summary>
        /// Rolls from the weighted German tabletop die [1, 2, 2, 3, 3, 4] with Director-mandated
        /// smart pity guarantees so every Era 1 run visits at least 1 Historical Battle AND
        /// at least 1 Blacksmith Forge before the Era Boss, while strictly using legal die faces.
        /// </summary>
        public static DiceRollOutcome RollNextStep(RunStateData state, CampaignRules rules, System.Random rng)
        {
            if (state == null || state.nodes == null || state.nodes.Length == 0)
                throw new ArgumentException("RunStateData with generated nodes is required.", nameof(state));

            int maxTile = state.nodes.Length - 1;
            int from = Mathf.Clamp(state.currentTileIndex, 0, maxTile);
            if (from >= maxTile)
                return new DiceRollOutcome(1, from, maxTile, string.Empty);

            int[] faces = rules?.weightedDieFaces is { Length: > 0 } ? rules.weightedDieFaces : DefaultFaces;
            int rawFace = faces[rng.Next(faces.Length)];
            int candidateTo = Math.Min(maxTile, from + rawFace);

            // Unique sorted legal step values from the die faces (normally {1, 2, 3, 4})
            var legalSteps = new List<int>();
            foreach (int f in faces)
            {
                if (f > 0 && !legalSteps.Contains(f))
                    legalSteps.Add(f);
            }
            legalSteps.Sort();

            int chosenFace = rawFace;
            string pityTag = string.Empty;

            // Priority 1: Guarantee at least 1 Historical Battle before reaching mid/late track or filling War Smoke
            if (state.visitedBattleCount == 0)
            {
                bool candidateIsBattle = candidateTo < maxTile && state.nodes[candidateTo].nodeType == WorldMapNodeType.Battle;
                if (!candidateIsBattle)
                {
                    int battleStep = FindReachableStep(state, legalSteps, from, maxTile, WorldMapNodeType.Battle);
                    int smokeMax = rules?.warSmokeMax > 0 ? rules.warSmokeMax : 6;
                    bool mustGuaranteeNow = state.rollsTaken >= 1 || candidateTo >= 4 ||
                        state.warSmoke + EstimateSmokeDelta(state.nodes[candidateTo].nodeType, rules) >= smokeMax;
                    if (battleStep > 0 && mustGuaranteeNow)
                    {
                        chosenFace = battleStep;
                        pityTag = "battle";
                    }
                }
            }
            // Priority 2: Once a battle has been visited (or if a blacksmith is directly in range and unvisited),
            // guarantee at least 1 Blacksmith Forge visit!
            if (string.IsNullOrEmpty(pityTag) && state.visitedBlacksmithCount == 0)
            {
                int targetCheck = Math.Min(maxTile, from + chosenFace);
                bool candidateIsSmith = targetCheck < maxTile && state.nodes[targetCheck].nodeType == WorldMapNodeType.Blacksmith;
                if (!candidateIsSmith)
                {
                    int smithStep = FindReachableStep(state, legalSteps, from, maxTile, WorldMapNodeType.Blacksmith);
                    bool shouldGuaranteeSmith = state.visitedBattleCount > 0 || state.rollsTaken >= 1;
                    if (smithStep > 0 && shouldGuaranteeSmith)
                    {
                        chosenFace = smithStep;
                        pityTag = "blacksmith";
                    }
                }
            }

            int finalTo = Math.Min(maxTile, from + chosenFace);
            return new DiceRollOutcome(chosenFace, from, finalTo, pityTag);
        }

        private static int FindReachableStep(RunStateData state, List<int> legalSteps, int from, int maxTile, WorldMapNodeType targetType)
        {
            foreach (int step in legalSteps)
            {
                int idx = from + step;
                if (idx > from && idx < maxTile && !state.nodes[idx].visited && state.nodes[idx].nodeType == targetType)
                    return step;
            }
            return -1;
        }

        private static int EstimateSmokeDelta(WorldMapNodeType nodeType, CampaignRules rules)
        {
            if (rules?.warSmokeDeltaByNode == null)
                return nodeType == WorldMapNodeType.Battle ? 2 : 1;
            return nodeType switch
            {
                WorldMapNodeType.Battle => rules.warSmokeDeltaByNode.Battle,
                WorldMapNodeType.Blacksmith => rules.warSmokeDeltaByNode.Blacksmith,
                WorldMapNodeType.Merchant => rules.warSmokeDeltaByNode.Merchant,
                _ => rules.warSmokeDeltaByNode.EventDefault
            };
        }
    }

    public sealed class RunStateService
    {
        private static readonly object FileLock = new object();
        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        private static RunStateService activeInstance;
        private readonly string filePath;
        private readonly bool customSave;
        private readonly string checkpointPath;
        internal string CheckpointPath => FieldActive && Guid.TryParseExact(State.fieldInstance, "N", out _)
            ? Path.Combine(Path.GetDirectoryName(filePath), "field_" + State.fieldInstance + ".json")
            : checkpointPath;
        private readonly GameDataLoader data;

        public RunStateData State { get; private set; }
        public GameDataLoader Data => data;

        public static bool HasActiveRun => activeInstance?.State != null;
        public static RunStateService Active => activeInstance;

        public RunStateService(GameDataLoader dataLoader = null, string savePath = null)
        {
            data = dataLoader ?? GameDataLoader.LoadAll();
            filePath = Path.GetFullPath(savePath ??
                Path.Combine(Application.persistentDataPath, GameDataLoader.UsesPreviewSave ? "epoch_of_war_preview_run.json" : "epoch_of_war_run.json"));
            // Training and isolated test runs must never clear the player's checkpoints.
            customSave = savePath != null;
            checkpointPath = customSave ? filePath + ".checkpoint.json" :
                CheckpointSaveService.DefaultPath(GameDataLoader.UsesPreviewSave);
        }

        public static RunStateService EnsureActive(GameDataLoader dataLoader = null, string savePath = null)
        {
            if (activeInstance != null && (savePath == null || string.Equals(activeInstance.filePath, Path.GetFullPath(savePath), StringComparison.OrdinalIgnoreCase)))
                return activeInstance;

            activeInstance = new RunStateService(dataLoader, savePath);
            if (!activeInstance.TryLoad())
                activeInstance.StartNewCampaign();
            return activeInstance;
        }

        public static RunStateService SwapForTraining(RunStateService next)
        {
            var previous = activeInstance;
            activeInstance = next;
            return previous;
        }

        public static void SetActiveForTests(RunStateService service) => activeInstance = service;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic() => activeInstance = null;

        public RunStateData StartNewCampaign(int? seedOverride = null)
        {
            string previous = CheckpointPath;
            int seed = seedOverride ?? Environment.TickCount;
            State = new RunStateData
            {
                schemaVersion = 1,
                eraOrder = 1,
                seed = seed,
                preferenceChosen = false,
                preferredNodeType = WorldMapNodeType.Blacksmith,
                currentTileIndex = 0,
                warSmoke = 0,
                gold = 90,
                rollsTaken = 0,
                visitedBattleCount = 0,
                visitedBlacksmithCount = 0,
                commonBattlesCleared = 0,
                lastRolledDie = 1,
                ownedWeaponIds = new[] { "wep_e1_pilum", "wep_e1_gladius", "wep_e1_recurve_bow" },
                weaponUpgrades = Array.Empty<WeaponUpgradeEntry>(),
                equippedMeleeWeaponId = "wep_e1_pilum",
                equippedRangedWeaponId = "wep_e1_recurve_bow",
                activeItems = new[] { new ActiveItemSlotState(), new ActiveItemSlotState() },
                ownedRelicIds = Array.Empty<string>()
            };

            EraData era = GetCurrentEra();
            if (era != null && data?.Eras?.campaignRules != null)
                State.nodes = WorldMapTrackGenerator.GenerateEraTrack(era, data.Eras.campaignRules, State.preferredNodeType, seed);

            Save();
            CheckpointSaveService.Clear(previous);
            if (previous != checkpointPath)
                CheckpointSaveService.Clear(checkpointPath);
            if (!customSave)
                CheckpointSaveService.Clear(CheckpointSaveService.DefaultPath(!GameDataLoader.UsesPreviewSave));
            return State;
        }

        public void SelectEraPreference(WorldMapNodeType preference)
        {
            if (State == null)
                StartNewCampaign();

            State.preferredNodeType = preference;
            State.preferenceChosen = true;
            EraData era = GetCurrentEra();
            if (era != null && data?.Eras?.campaignRules != null)
                State.nodes = WorldMapTrackGenerator.GenerateEraTrack(era, data.Eras.campaignRules, preference, State.seed);
            State.currentTileIndex = 0;
            Save();
        }

        public EraData GetCurrentEra()
        {
            if (data?.Eras?.eras == null || State == null)
                return null;
            foreach (EraData era in data.Eras.eras)
            {
                if (era != null && era.order == State.eraOrder)
                    return era;
            }
            return data.Eras.eras.Length > 0 ? data.Eras.eras[0] : null;
        }

        public bool ClaimSpawn(string key)
        {
            var keys = State.claimedSpawns ?? Array.Empty<string>();
            if (Array.IndexOf(keys, key) >= 0) return false;
            Array.Resize(ref keys, keys.Length + 1);
            keys[keys.Length - 1] = key;
            State.claimedSpawns = keys;
            return true;
        }

        public int ClaimMedallionHeal(int missing)
        {
            int cap = data.Trial.healCaps[Mathf.Clamp(State.eraOrder - 1, 0, 3)];
            int gain = Mathf.Clamp(Mathf.Min(missing, Mathf.RoundToInt(data.Trial.medallion)), 0,
                Mathf.Max(0, cap - State.medallionHealed));
            State.medallionHealed += gain;
            return gain;
        }

        public bool LateTrial => data.Trial != null && State != null && State.eraOrder >= 3;
        public string NextTrialStage()
        {
            if (!LateTrial || State.clearedMask == 3) return null;
            int index = State.clearedMask == 0 ? new System.Random(State.seed).Next(2) : (State.clearedMask == 1 ? 1 : 0);
            return GetCurrentEra().commonStageIds[index];
        }

        public int TrialStageReward(string stage, bool boss)
        {
            if (boss) return data.Trial.lateBossGold[State.eraOrder - 3];
            int index = Array.IndexOf(GetCurrentEra().commonStageIds, stage);
            return index < 0 || (State.clearedMask & (1 << index)) != 0 ? 0 :
                data.Trial.lateRewards[2 * (State.eraOrder - 3) + index];
        }

        public int WarSmokeMax => data?.Trial != null && State != null && State.eraOrder >= 3 ? data.Trial.lateSmoke : data?.Eras?.campaignRules?.warSmokeMax > 0 ? data.Eras.campaignRules.warSmokeMax : 6;
        public bool IsWarSmokeFull => State != null && State.warSmoke >= WarSmokeMax;

        public DiceRollOutcome ExecuteDiceRoll(System.Random rng = null)
        {
            if (State == null)
                StartNewCampaign();
            // Never expose a zero-face result while the final encounter is pending.
            // A stale UI query keeps the pawn in place with the last legal die face.
            if (LateTrial && State.finalPending)
            {
                int face = State.lastRolledDie > 0 ? State.lastRolledDie : 1;
                return new DiceRollOutcome(face, State.currentTileIndex, State.currentTileIndex, string.Empty);
            }
            rng ??= new System.Random(unchecked(State.seed + State.rollsTaken * 7919 + Environment.TickCount));

            DiceRollOutcome outcome = WorldMapDiceRoller.RollNextStep(State, data?.Eras?.campaignRules, rng);
            State.rollsTaken++;
            State.lastRolledDie = outcome.FaceValue;
            State.lastPityTag = outcome.PityTag;
            State.currentTileIndex = outcome.ToTile;
            if (LateTrial && outcome.ToTile == State.nodes.Length - 1) State.finalPending = true;

            if (State.nodes != null && outcome.ToTile >= 0 && outcome.ToTile < State.nodes.Length)
            {
                WorldMapNodeState landed = State.nodes[outcome.ToTile];
                landed.visited = true;
                if (landed.nodeType == WorldMapNodeType.Battle)
                    State.visitedBattleCount++;
                else if (landed.nodeType == WorldMapNodeType.Blacksmith)
                    State.visitedBlacksmithCount++;
            }

            Save();
            return outcome;
        }

        public int AdjustWarSmoke(int delta)
        {
            if (State == null)
                return 0;
            State.warSmoke = Mathf.Clamp(State.warSmoke + delta, 0, WarSmokeMax);
            if (LateTrial && IsWarSmokeFull) State.finalPending = true;
            Save();
            return State.warSmoke;
        }

        public int ApplyNodeWarSmoke(WorldMapNodeType nodeType)
        {
            var deltas = data?.Eras?.campaignRules?.warSmokeDeltaByNode;
            int delta = nodeType switch
            {
                WorldMapNodeType.Battle => deltas?.Battle ?? 2,
                WorldMapNodeType.Blacksmith => deltas?.Blacksmith ?? 1,
                WorldMapNodeType.Merchant => deltas?.Merchant ?? 1,
                _ => deltas?.EventDefault ?? 0
            };
            return AdjustWarSmoke(delta);
        }

        public bool HasPlayableCombatScene(string stageId)
        {
            if (stageId == "Era3_Boss_StRomanus" || stageId == "Era4_Boss_Waterloo" ||
                stageId == "Era4_LaHayeSainte" || stageId == "Era4_IronBridgeTrench")
            {
#if UNITY_EDITOR
                return UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>($"Assets/Scenes/{stageId}.unity") != null;
#else
                return Application.CanStreamedLevelBeLoaded(stageId);
#endif
            }
            return stageId == "Era1_Thermopylae" || stageId == "Era1_Alesia" ||
                stageId == "Era1_Boss_Cannae" || stageId == "Era2_RainSiegeBridge" ||
                stageId == "Era2_BurningKeep" || stageId == "Era2_Boss_Agincourt" ||
                stageId == "Era3_TheodosianWalls" || stageId == "Era3_GoldenHorn";
        }

        public string ResolveSceneNameForStageId(string stageId)
        {
            return stageId switch
            {
                "Era1_Alesia" => "Era1_Alesia",
                "Era1_Boss_Cannae" => "Era1_Boss_Cannae",
                "Era2_RainSiegeBridge" => "Era2_RainSiegeBridge",
                "Era2_BurningKeep" => "Era2_BurningKeep",
                "Era2_Boss_Agincourt" => "Era2_Boss_Agincourt",
                "Era3_TheodosianWalls" => "Era3_TheodosianWalls",
                "Era3_GoldenHorn" => "Era3_GoldenHorn",
                "Era3_Boss_StRomanus" => stageId,
                "Era4_Boss_Waterloo" => stageId,
                "Era4_IronBridgeTrench" => "Era4_IronBridgeTrench",
                "Era4_LaHayeSainte" => "Era4_LaHayeSainte",
                _ => "Gate2_Thermopylae_Sandbox"
            };
        }

        public bool AdvanceToNextEra()
        {
            int totalEras = data?.Eras?.campaignRules?.totalEras ?? 4;
            if (State == null || State.eraOrder >= totalEras)
                return false;

            State.eraOrder++;
            State.medallionHealed = State.clearedMask = 0;
            State.finalPending = State.supplyUsed = State.supplyOpen = false;
            State.seed = unchecked(State.seed + 1415 * State.eraOrder);
            State.preferenceChosen = false;
            State.currentTileIndex = 0;
            State.warSmoke = 0;
            State.rollsTaken = 0;
            State.visitedBattleCount = 0;
            State.visitedBlacksmithCount = 0;
            State.commonBattlesCleared = 0;
            State.lastRolledDie = 1;
            State.lastPityTag = string.Empty;
            State.awaitingPostBossChoice = false;
            State.postBossChoiceCompleted = false;
            State.era1Completed = false;
            State.pendingBattleStageId = string.Empty;
            State.pendingBattleNodeIndex = -1;
            State.pendingBattleBonusGold = 0;
            State.pendingBattleIsBoss = false;
            State.pendingBattleSuspended = false;

            EvolveOwnedWeapons();
            EraData nextEra = GetCurrentEra();
            if (nextEra != null && data?.Eras?.campaignRules != null)
                State.nodes = WorldMapTrackGenerator.GenerateEraTrack(nextEra, data.Eras.campaignRules, State.preferredNodeType, State.seed);

            RefillAllActiveItemsToMax();
            Save();
            return true;
        }

        public void PrepareBattleEntry(string stageId, int nodeIndex, bool isBoss, int bonusGold = 0)
        {
            if (State == null)
                StartNewCampaign();
            stageId ??= "Era1_Thermopylae";
            string previous = CheckpointPath;
            bool resume = State.pendingBattleSuspended && State.pendingBattleStageId == stageId &&
                State.pendingBattleNodeIndex == nodeIndex && State.fieldScene == stageId &&
                !string.IsNullOrEmpty(State.fieldInstance) && State.settledInstance != State.fieldInstance;
            State.pendingBattleStageId = stageId;
            if (!resume)
                InitializeField(State);
            State.pendingBattleNodeIndex = nodeIndex;
            State.pendingBattleIsBoss = isBoss;
            State.pendingBattleSuspended = false;
            State.pendingBattleBonusGold = Mathf.Max(0, bonusGold);
            SnapshotActiveItemCharges();
            Save();
            if (!resume)
            {
                CheckpointSaveService.Clear(previous);
                if (previous != CheckpointPath)
                    CheckpointSaveService.Clear(CheckpointPath);
            }
        }

        public void SetPendingBattleSuspended(bool suspended)
        {
            if (string.IsNullOrEmpty(State?.pendingBattleStageId) || State.pendingBattleSuspended == suspended)
                return;

            State.pendingBattleSuspended = suspended;
            try
            {
                Save();
            }
            catch
            {
                State.pendingBattleSuspended = !suspended;
                throw;
            }
        }

        private static void InitializeField(RunStateData state)
        {
            state.fieldScene = state.pendingBattleStageId;
            state.fieldWave = state.fieldBatch = state.fieldFlags = state.fieldEscrow = 0;
            state.fieldWaiting = false;
            if (string.IsNullOrEmpty(state.campaignKey))
                state.campaignKey = Guid.NewGuid().ToString("N");
            state.fieldInstance = Guid.NewGuid().ToString("N");
            state.fieldEliteDown = state.fieldSpan = false;
        }

        public bool FieldActive => LateTrial && !string.IsNullOrEmpty(State.pendingBattleStageId) &&
            State.pendingBattleStageId == State.fieldScene && !string.IsNullOrEmpty(State.fieldInstance);
        public bool MarkField(int flag)
        {
            if (!FieldActive || (State.fieldFlags & flag)!=0) return false;
            State.fieldFlags |= flag;
            Save();
            return true;
        }
        public bool FieldHas(int flag) => FieldActive && (State.fieldFlags & flag)!=0;
        public int RecordBattleVictory(int spoilsGold, bool isBoss)
        {
            if (!LateTrial) return CommitVictory(spoilsGold,isBoss);
            if (!FieldActive || State.settledInstance==State.fieldInstance) return 0;
            if(!isBoss && Array.IndexOf(GetCurrentEra().commonStageIds,State.fieldScene) is int slot &&
                slot>=0 && (State.clearedMask & (1<<slot))!=0)return 0;
            string before=JsonUtility.ToJson(State);
            try
            {
                State.settledInstance=State.fieldInstance;
                if(!isBoss && State.fieldEscrow>0) spoilsGold=State.fieldEscrow;
                State.fieldPaid=spoilsGold+State.pendingBattleBonusGold;
                State.fieldEscrow=0;
                return CommitVictory(spoilsGold,isBoss);
            }
            catch { JsonUtility.FromJsonOverwrite(before,State); throw; }
        }

        private int CommitVictory(int spoilsGold, bool isBoss)
        {
            if (State == null)
                return 0;

            if (LateTrial)
            {
                if (string.IsNullOrEmpty(State.pendingBattleStageId)) return 0;
                int index = Array.IndexOf(GetCurrentEra().commonStageIds, State.pendingBattleStageId);
                if (index >= 0) State.clearedMask |= 1 << index;
                if (isBoss || State.pendingBattleIsBoss) State.finalPending = false;
            }
            string completedCheckpoint = CheckpointPath;
            int total = Mathf.Max(0, spoilsGold) + Mathf.Max(0, State.pendingBattleBonusGold);
            State.gold += total;
            State.pendingBattleBonusGold = 0;

            if (isBoss || State.pendingBattleIsBoss)
            {
                State.campaignFinished = State.eraOrder >= (data.Eras?.campaignRules?.totalEras ?? 4);
                State.awaitingPostBossChoice = !State.campaignFinished;
                State.postBossChoiceCompleted = false;
                if (State.nodes != null && State.nodes.Length > 0)
                {
                    State.currentTileIndex = State.nodes.Length - 1;
                    State.nodes[State.nodes.Length - 1].visited = true;
                }
            }
            else
            {
                State.commonBattlesCleared++;
                ApplyNodeWarSmoke(WorldMapNodeType.Battle);
            }

            State.pendingBattleStageId = string.Empty;
            State.pendingBattleNodeIndex = -1;
            State.pendingBattleIsBoss = false;
            State.pendingBattleSuspended = false;
            RefillAllActiveItemsToMax();
            Save();
            CheckpointSaveService.Clear(completedCheckpoint);
            return total;
        }

        public void CompletePostBossShopVisit()
        {
            if (State == null)
                return;
            State.awaitingPostBossChoice = false;
            State.postBossChoiceCompleted = true;
            State.era1Completed = true;
            Save();
        }

        // ---------------- WEAPONS & BLACKSMITH ----------------
        public bool OwnsWeapon(string weaponId)
        {
            if (State?.ownedWeaponIds == null || string.IsNullOrEmpty(weaponId))
                return false;
            return Array.IndexOf(State.ownedWeaponIds, weaponId) >= 0;
        }

        public int GetWeaponUpgradeLevel(string weaponId)
        {
            if (State?.weaponUpgrades == null || string.IsNullOrEmpty(weaponId))
                return 0;
            foreach (WeaponUpgradeEntry entry in State.weaponUpgrades)
            {
                if (entry != null && string.Equals(entry.weaponId, weaponId, StringComparison.Ordinal))
                    return Mathf.Max(0, entry.level);
            }
            return 0;
        }

        public static string GetUpgradeFamilyKey(WeaponData weapon)
        {
            if (weapon == null) return string.Empty;
            // Bonus guns share the Firearm animation but have independent unlocks and upgrades.
            if (weapon.id == "wep_e3_handcannon" || weapon.id == "wep_e4_blunderbuss")
                return weapon.id;
            if (weapon.slot == "Ranged") return "Ranged";
            return weapon.slot == "Melee" && !string.IsNullOrEmpty(weapon.motionFamily)
                ? weapon.motionFamily : weapon.id;
        }

        // Resolve directly to the latest available form, including saves that skipped an
        // evolution. Heavy stays on the zweihander because no later form exists.
        private void EvolveOwnedWeapons()
        {
            if (State.eraOrder <= 1 || State.ownedWeaponIds == null || data?.Weapons?.weapons == null)
                return;

            var owned = new List<string>(State.ownedWeaponIds);
            foreach (string id in State.ownedWeaponIds)
            {
                WeaponData source = data.GetWeapon(id);
                if (source == null || source.eraOrder >= State.eraOrder) continue;
                string family = GetUpgradeFamilyKey(source);
                WeaponData latest = source;
                foreach (WeaponData candidate in data.Weapons.weapons)
                {
                    if (candidate != null && candidate.eraOrder > latest.eraOrder &&
                        candidate.eraOrder <= State.eraOrder && candidate.slot == source.slot &&
                        GetUpgradeFamilyKey(candidate) == family)
                        latest = candidate;
                }
                if (latest == source) continue;

                if (!owned.Contains(latest.id)) owned.Add(latest.id);
                int level = GetInheritedFamilyUpgradeLevel(latest.id);
                if (level > GetWeaponUpgradeLevel(latest.id))
                    SetWeaponUpgradeLevel(latest.id, level);
                if (State.equippedMeleeWeaponId == id) State.equippedMeleeWeaponId = latest.id;
                if (State.equippedRangedWeaponId == id) State.equippedRangedWeaponId = latest.id;
            }
            State.ownedWeaponIds = owned.ToArray();
        }

        public int GetInheritedFamilyUpgradeLevel(string weaponId)
        {
            WeaponData target = data?.GetWeapon(weaponId);
            if (State == null || target == null || State.ownedWeaponIds == null)
                return 0;

            string family = GetUpgradeFamilyKey(target);
            int maxLvl = GetWeaponUpgradeLevel(weaponId);
            foreach (string ownedId in State.ownedWeaponIds)
            {
                WeaponData ownedWep = data.GetWeapon(ownedId);
                if (ownedWep != null && string.Equals(GetUpgradeFamilyKey(ownedWep), family, StringComparison.Ordinal))
                    maxLvl = Math.Max(maxLvl, GetWeaponUpgradeLevel(ownedId));
            }
            return maxLvl;
        }

        public bool TryBuyWeapon(string weaponId)
        {
            WeaponData weapon = data?.GetWeapon(weaponId);
            if (State == null || weapon == null || OwnsWeapon(weaponId) || State.gold < weapon.priceGold)
                return false;

            int inherited = GetInheritedFamilyUpgradeLevel(weaponId);
            State.gold -= weapon.priceGold;
            var list = new List<string>(State.ownedWeaponIds ?? Array.Empty<string>()) { weaponId };
            State.ownedWeaponIds = list.ToArray();
            if (inherited > 0)
                SetWeaponUpgradeLevel(weaponId, inherited);
            EquipWeapon(weaponId);
            Save();
            return true;
        }

        public bool EquipWeapon(string weaponId)
        {
            WeaponData weapon = data?.GetWeapon(weaponId);
            if (State == null || weapon == null || !OwnsWeapon(weaponId))
                return false;

            if (string.Equals(weapon.slot, "Ranged", StringComparison.OrdinalIgnoreCase))
                State.equippedRangedWeaponId = weaponId;
            else
                State.equippedMeleeWeaponId = weaponId;
            Save();
            return true;
        }

        public bool TryUpgradeWeapon(string weaponId, bool freeUpgrade = false)
        {
            WeaponData weapon = data?.GetWeapon(weaponId);
            BlacksmithRules rules = data?.Weapons?.blacksmithRules;
            if (State == null || weapon == null || rules == null || !OwnsWeapon(weaponId))
                return false;

            int currentLevel = GetWeaponUpgradeLevel(weaponId);
            int cost = WeaponUpgradeCalculator.GetNextUpgradeCost(currentLevel, rules);
            if (cost < 0)
                return false;
            if (!freeUpgrade && State.gold < cost)
                return false;

            if (!freeUpgrade)
                State.gold -= cost;

            SetWeaponUpgradeLevel(weaponId, currentLevel + 1);
            Save();
            return true;
        }

        private void SetWeaponUpgradeLevel(string weaponId, int level)
        {
            var list = new List<WeaponUpgradeEntry>(State.weaponUpgrades ?? Array.Empty<WeaponUpgradeEntry>());
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && string.Equals(list[i].weaponId, weaponId, StringComparison.Ordinal))
                {
                    list[i].level = level;
                    State.weaponUpgrades = list.ToArray();
                    return;
                }
            }
            list.Add(new WeaponUpgradeEntry { weaponId = weaponId, level = level });
            State.weaponUpgrades = list.ToArray();
        }

        // ---------------- ITEMS & RELICS ----------------
        public ActiveItemData GetActiveItemData(string itemId)
        {
            var items = data?.ItemsAndRelics?.activeItems;
            if (items == null || string.IsNullOrEmpty(itemId))
                return null;
            foreach (ActiveItemData item in items)
            {
                if (item != null && string.Equals(item.id, itemId, StringComparison.Ordinal))
                    return item;
            }
            return null;
        }

        public PassiveRelicData GetRelicData(string relicId)
        {
            var relics = data?.ItemsAndRelics?.passiveRelics;
            if (relics == null || string.IsNullOrEmpty(relicId))
                return null;
            foreach (PassiveRelicData relic in relics)
            {
                if (relic != null && string.Equals(relic.id, relicId, StringComparison.Ordinal))
                    return relic;
            }
            return null;
        }

        public bool HasRelic(string relicId)
        {
            return State?.ownedRelicIds != null && !string.IsNullOrEmpty(relicId) &&
                Array.IndexOf(State.ownedRelicIds, relicId) >= 0;
        }

        public bool TryBuyActiveItem(string itemId, bool freeGrant = false)
        {
            ActiveItemData item = GetActiveItemData(itemId);
            if (State == null || item == null)
                return false;
            if (!freeGrant && State.gold < item.priceGold)
                return false;

            EnsureActiveItemSlots();

            // 1. If already equipped in a slot, refill it (if missing charges) or refuse if full & paid
            for (int i = 0; i < State.activeItems.Length; i++)
            {
                if (string.Equals(State.activeItems[i].itemId, itemId, StringComparison.Ordinal))
                {
                    if (!freeGrant && State.activeItems[i].charges >= item.maxCharges)
                        return false;
                    if (!freeGrant)
                        State.gold -= item.priceGold;
                    State.activeItems[i].charges = item.maxCharges;
                    State.activeItems[i].maxCharges = item.maxCharges;
                    State.activeItems[i].checkpointSnapshotCharges = item.maxCharges;
                    Save();
                    return true;
                }
            }

            // 2. Equip into first empty slot (or overwrite slot 1 if free grant and both full)
            int targetSlot = -1;
            for (int i = 0; i < State.activeItems.Length; i++)
            {
                if (string.IsNullOrEmpty(State.activeItems[i].itemId))
                {
                    targetSlot = i;
                    break;
                }
            }
            if (targetSlot < 0)
            {
                if (!freeGrant)
                    return false;
                targetSlot = State.activeItems.Length - 1;
            }

            if (!freeGrant)
                State.gold -= item.priceGold;
            State.activeItems[targetSlot] = new ActiveItemSlotState
            {
                itemId = item.id,
                charges = item.maxCharges,
                maxCharges = item.maxCharges,
                checkpointSnapshotCharges = item.maxCharges
            };
            Save();
            return true;
        }

        public bool TryBuyRelic(string relicId, bool freeGrant = false)
        {
            PassiveRelicData relic = GetRelicData(relicId);
            int maxRelics = data?.ItemsAndRelics?.passiveRelicMaxSlots > 0 ? data.ItemsAndRelics.passiveRelicMaxSlots : 6;
            if (State == null || relic == null || HasRelic(relicId))
                return false;

            var list = new List<string>(State.ownedRelicIds ?? Array.Empty<string>());
            if (list.Count >= maxRelics)
                return false;
            if (!freeGrant && State.gold < relic.priceGold)
                return false;

            if (!freeGrant)
                State.gold -= relic.priceGold;
            list.Add(relicId);
            State.ownedRelicIds = list.ToArray();
            Save();
            return true;
        }

        public bool TryGrantNextUnownedRelic()
        {
            var relics = data?.ItemsAndRelics?.passiveRelics;
            if (relics == null)
                return false;
            foreach (PassiveRelicData relic in relics)
            {
                if (relic != null && !HasRelic(relic.id))
                    return TryBuyRelic(relic.id, freeGrant: true);
            }
            return false;
        }

        public void SnapshotActiveItemCharges()
        {
            if (State == null)
                return;
            EnsureActiveItemSlots();
            foreach (ActiveItemSlotState slot in State.activeItems)
                slot.checkpointSnapshotCharges = slot.charges;
        }

        public void RestoreActiveItemChargesFromSnapshot()
        {
            if (State == null)
                return;
            EnsureActiveItemSlots();
            foreach (ActiveItemSlotState slot in State.activeItems)
                slot.charges = Mathf.Clamp(slot.checkpointSnapshotCharges, 0, Mathf.Max(1, slot.maxCharges));
        }

        public void RefillAllActiveItemsToMax()
        {
            if (State == null)
                return;
            EnsureActiveItemSlots();
            foreach (ActiveItemSlotState slot in State.activeItems)
            {
                if (string.IsNullOrEmpty(slot.itemId))
                    continue;
                slot.charges = slot.maxCharges;
                slot.checkpointSnapshotCharges = slot.maxCharges;
            }
        }

        public float ComputeRelicMeleeDamageMultiplier()
        {
            float mult = 1f;
            if (HasRelic("relic_blood_whetstone"))
                mult += GetRelicData("relic_blood_whetstone")?.statValue ?? 0.15f;
            return mult;
        }

        public float ComputeRelicFervorGainMultiplier()
        {
            float mult = 1f;
            if (HasRelic("relic_wolf_brooch"))
                mult += GetRelicData("relic_wolf_brooch")?.statValue ?? 0.20f;
            return mult;
        }

        public float ComputeRelicRangedDamageMultiplier()
        {
            float mult = 1f;
            if (HasRelic("relic_powder_horn"))
                mult += GetRelicData("relic_powder_horn")?.statValue ?? 0.22f;
            return mult;
        }

        // ---------------- EVENTS ----------------
        public EventData GetEventData(string eventId)
        {
            var events = data?.Events?.events;
            if (events == null || string.IsNullOrEmpty(eventId))
                return null;
            foreach (EventData evt in events)
            {
                if (evt != null && string.Equals(evt.id, eventId, StringComparison.Ordinal))
                    return evt;
            }
            return events.Length > 0 ? events[0] : null;
        }

        public bool TryApplyEventChoice(EventChoiceData choice, out string ambushStageId)
        {
            ambushStageId = string.Empty;
            if (State == null || choice == null)
                return false;

            if (choice.goldDelta < 0 && State.gold < -choice.goldDelta)
                return false;

            State.gold = Mathf.Max(0, State.gold + choice.goldDelta);
            if (choice.warSmokeDelta != 0)
                AdjustWarSmoke(choice.warSmokeDelta);

            if (!string.IsNullOrEmpty(choice.grantItemId))
                TryBuyActiveItem(choice.grantItemId, freeGrant: true);

            if (string.Equals(choice.id, "trade_gold", StringComparison.Ordinal))
                TryGrantNextUnownedRelic();

            if (choice.freeUpgradeMelee)
            {
                if (data.Trial != null && GetWeaponUpgradeLevel(State.equippedMeleeWeaponId) >= data.Trial.forgeLimit)
                    State.gold += data.Trial.forgeGold[State.eraOrder >= 2 ? 1 : 0];
                else if (!TryUpgradeWeapon(State.equippedMeleeWeaponId, freeUpgrade: true))
                    State.gold += 90;
            }

            if (!string.IsNullOrEmpty(choice.triggerAmbushStageId))
            {
                string resolvedAmbush = choice.triggerAmbushStageId;
                if (State.eraOrder >= 2 && resolvedAmbush.StartsWith("Era1_", StringComparison.Ordinal))
                {
                    EraData currentEra = GetCurrentEra();
                    string trialStage = LateTrial ? NextTrialStage() : null;
                    if (!string.IsNullOrEmpty(trialStage))
                        resolvedAmbush = trialStage;
                    else if (currentEra?.commonStageIds is { Length: > 0 })
                        resolvedAmbush = currentEra.commonStageIds[0];
                }
                ambushStageId = resolvedAmbush;
                PrepareBattleEntry(ambushStageId, State.currentTileIndex, isBoss: false, bonusGold: choice.goldRewardBonus);
            }

            Save();
            return true;
        }

        // ---------------- PERSISTENCE ----------------
        public void Save()
        {
            if (State == null)
                return;
            EnsureActiveItemSlots();
            lock (FileLock)
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                string temp = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    State.savedAtUtc = DateTime.UtcNow.ToString("O");
                    File.WriteAllText(temp, JsonUtility.ToJson(State, true), Utf8);
                    if (File.Exists(filePath))
                        File.Replace(temp, filePath, null);
                    else
                        File.Move(temp, filePath);
                }
                finally
                {
                    if (File.Exists(temp))
                        File.Delete(temp);
                }
            }
        }

        public bool TryLoad()
        {
            lock (FileLock)
            {
                try
                {
                    if (!File.Exists(filePath))
                        return false;
                    var loaded = new RunStateData { schemaVersion = 0 };
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(filePath, Utf8), loaded);
                    if (loaded.schemaVersion != 1 || loaded.nodes == null || loaded.nodes.Length < 13)
                        return false;
                    bool legacyField = data.Trial != null && loaded.eraOrder >= 3 &&
                        !string.IsNullOrEmpty(loaded.pendingBattleStageId) &&
                        (string.IsNullOrEmpty(loaded.fieldInstance) || loaded.fieldScene != loaded.pendingBattleStageId);
                    if (legacyField)
                        InitializeField(loaded);
                    State = loaded;
                    EvolveOwnedWeapons();
                    EnsureActiveItemSlots();
                    if (RefreshPersistedMapLocations())
                        Save();
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        private bool RefreshPersistedMapLocations()
        {
            EraData era = GetCurrentEra();
            if (era?.mapLocations == null || era.mapLocations.Length == 0 || State?.nodes == null)
                return false;

            bool changed = false;
            for (int i = 0; i < State.nodes.Length; i++)
            {
                MapLocationData location = i < era.mapLocations.Length
                    ? era.mapLocations[i]
                    : (i == State.nodes.Length - 1
                        ? era.mapLocations[era.mapLocations.Length - 1]
                        : era.mapLocations[i % era.mapLocations.Length]);
                if (location == null)
                    continue;

                WorldMapNodeState node = State.nodes[i];
                if (node == null)
                    continue;

                if (node.locationId != location.id ||
                    Math.Abs(node.mapX - location.mapX) > 0.000001f ||
                    Math.Abs(node.mapY - location.mapY) > 0.000001f)
                {
                    node.locationId = location.id;
                    node.mapX = location.mapX;
                    node.mapY = location.mapY;
                    changed = true;
                }
            }

            return changed;
        }

        public void DeleteSave()
        {
            lock (FileLock)
            {
                if (File.Exists(filePath))
                    File.Delete(filePath);
            }
        }

        private void EnsureActiveItemSlots()
        {
            if (State.activeItems == null || State.activeItems.Length != 2)
            {
                var next = new[] { new ActiveItemSlotState(), new ActiveItemSlotState() };
                if (State.activeItems != null)
                {
                    for (int i = 0; i < Math.Min(2, State.activeItems.Length); i++)
                        next[i] = State.activeItems[i] ?? new ActiveItemSlotState();
                }
                State.activeItems = next;
            }
            for (int i = 0; i < State.activeItems.Length; i++)
                State.activeItems[i] ??= new ActiveItemSlotState();
        }
    }
}
