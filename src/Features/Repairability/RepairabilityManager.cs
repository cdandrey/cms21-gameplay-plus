using System;
using System.Collections.Generic;
using System.IO;
using Tomlet;
using UnityEngine;

#if NET6_0_OR_GREATER
using Il2Cpp;
using Il2CppCMS.Containers;
#else
using CMS;
using CMS.Containers;
#endif

namespace Cms21GameplayPlus
{
    public sealed class RepairabilityFileConfig
    {
        public bool enabled = true;
        public RepairabilityFileGroup[] Group;
        public TuningVariantFileGroup[] TuningVariant;
    }

    public sealed class TuningVariantFileGroup
    {
        public string baseID = "";
        public string[] partIDs;
    }

    public sealed class RepairabilityFileGroup
    {
        public string name = "";
        public int repairGroup = 0;
        public string[] partIDs;
    }

    internal enum RepairStation
    {
        Default,
        Chassis,
        Engine,
        Glass,
        Interior,
        Electrical,
        Powertrain,
        Lathe,
    }

    public static class RepairabilityManager
    {
        internal const int RepairLevelMask = 0xFF;
        internal const int SpecializationShift = 8;
        internal const int SpecializationMask = 0x3F << SpecializationShift;
        internal const int WelderMask = 1 << 8;
        internal const int TurnerMask = 1 << 9;
        internal const int ElectricianMask = 1 << 10;
        internal const int CompositeMask = 1 << 11;
        internal const int GlazierMask = 1 << 12;
        internal const int TailorMask = 1 << 13;

        private const int MaximumSupportedRepairGroup = 7;
        private const string NonRepairableGroupName = "NonRepairable";
        private const string ForcedRepairabilityGroupPrefix = "Repairability";
        private const string RepairStationLatheGroupName = "RepairStationLathe";
        private const string RepairStationChassisGroupName = "RepairStationChassis";
        private const string RepairStationEngineGroupName = "RepairStationEngine";
        private const string RepairStationGlassGroupName = "RepairStationGlass";
        private const string RepairStationInteriorGroupName = "RepairStationInterior";
        private const string RepairStationElectricalGroupName = "RepairStationElectrical";
        private const string RepairStationPowertrainGroupName = "RepairStationPowertrain";

        private sealed class PartRequirementDefinition
        {
            public bool NonRepairable;
            public int ForcedRepairLevel;
            public bool HasFunctionalGroup;
            public int FunctionalRepairGroup = -1;
            public int Specializations;
        }

        private static bool applied;
        private static bool repairRequirementsLoaded;
        private static int availableEquipmentMask;
        private static readonly Dictionary<string, int> RepairRequirements =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, RepairStation> RepairStations =
            new Dictionary<string, RepairStation>(StringComparer.Ordinal);
        private static readonly Dictionary<RepairStation, int[]> StationRequirements =
            new Dictionary<RepairStation, int[]>();
        private static readonly Dictionary<string, string[]> TuningVariants =
            new Dictionary<string, string[]>(StringComparer.Ordinal);

        internal static string[] GetTuningVariants(string baseID)
        {
            return !string.IsNullOrEmpty(baseID) &&
                TuningVariants.TryGetValue(baseID, out string[] variants)
                    ? variants : null;
        }

        internal static bool IsConfiguredTuningVariant(string baseID, string id)
        {
            string[] variants = GetTuningVariants(baseID);
            if (variants == null)
                return false;
            foreach (string candidate in variants) {
                if (string.Equals(candidate, id, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static void BuildTuningVariants(RepairabilityFileConfig config)
        {
            TuningVariants.Clear();
            if (config == null || config.TuningVariant == null)
                return;
            foreach (TuningVariantFileGroup group in config.TuningVariant) {
                if (group == null || string.IsNullOrEmpty(group.baseID) ||
                    group.partIDs == null || group.partIDs.Length == 0)
                    continue;
                TuningVariants[group.baseID] = group.partIDs;
            }
        }

        public static bool CustomRepairabilityActive { get; private set; }
        internal static bool RepairStationRoutingActive { get; private set; }
        internal static RepairStation ActiveRepairStation {
            get { return activeRepairStation; }
        }
        private static RepairStation activeRepairStation = RepairStation.Default;

        public static float GetMinimumRepairCondition()
        {
            float nativeMinimum = GlobalData.JunkCondition;
            if (!RepairStationRoutingActive)
                return nativeMinimum;

            int reduction = RepairSkillsFeature.GetJewelerReduction();
            if (reduction == 0)
                return nativeMinimum;

            const float PercentScale = 100f;
            int nativePercent = (int)Math.Round(nativeMinimum * PercentScale);
            return Math.Max(0, nativePercent - reduction) / PercentScale;
        }

        internal static readonly Color NewlyRepairableConditionColor =
            new Color(1f, 0.451f, 0f, 1f);

        internal static bool IsNewlyRepairableCondition(float condition)
        {
            return condition < GlobalData.JunkCondition &&
                condition >= GetMinimumRepairCondition();
        }

        internal static int GetRepairRequirementsMask(string partID,
            GameInventory inventory)
        {
            if (string.IsNullOrEmpty(partID) || !repairRequirementsLoaded)
                return 0;

            int requirements;
            if (RepairRequirements.TryGetValue(partID, out requirements))
                return requirements;
            if (inventory == null || !inventory.ExistsInPartProperty(partID))
                return 0;

            PartProperty property = inventory.GetItemProperty(partID);
            return property != null
                ? GetRepairLevelRequirementMask(property.RepairGroup) : 0;
        }

        internal static int GetRequiredRepairLevel(int requirementsMask)
        {
            int levelMask = requirementsMask & RepairLevelMask;
            if ((levelMask & 1) != 0)
                return 0;
            for (int level = 1; level <= MaximumSupportedRepairGroup; level++) {
                if ((levelMask & (1 << level)) != 0)
                    return level;
            }
            return 0;
        }

        internal static bool IsRepairLevelSatisfied(int requirementsMask,
            int restorerLevel)
        {
            int required = requirementsMask & RepairLevelMask;
            if (required == 0)
                return true;
            return (required & GetRestorerCapabilityMask(restorerLevel)) != 0;
        }

        internal static bool AreSpecializationsSatisfied(int requirementsMask,
            int unlockedSpecializations)
        {
            int required = requirementsMask & SpecializationMask;
            return (unlockedSpecializations & required) == required;
        }

        internal static void ResetRepairEquipment()
        {
            availableEquipmentMask = 0;
        }

        internal static int GetAvailableEquipmentMask()
        {
            if (!GlobalState.IsGarageSceneActive)
                return availableEquipmentMask;

            int mask = 0;
            ToolsMoveManager moveManager = ToolsMoveManager.Get();
            if (moveManager != null && moveManager.Welder != null &&
                moveManager.Welder.gameObject.activeInHierarchy)
                mask |= WelderMask;

            ToolsManager tools = ToolsManager.Get();
            BrakeLatheLogic lathe = tools != null ? tools.BrakeLatheLogic : null;
            if (lathe != null && lathe.gameObject.activeInHierarchy)
                mask |= TurnerMask;

            availableEquipmentMask = mask;
            return mask;
        }

        internal static int GetMissingEquipmentMask(int requirementsMask,
            int equipmentMask)
        {
            return requirementsMask & (WelderMask | TurnerMask) & ~equipmentMask;
        }

        internal static bool AreRepairRequirementsSatisfied(
            int requirementsMask, int restorerLevel,
            int unlockedSpecializations, int equipmentMask)
        {
            return IsRepairLevelSatisfied(requirementsMask, restorerLevel) &&
                AreSpecializationsSatisfied(requirementsMask,
                    unlockedSpecializations) &&
                GetMissingEquipmentMask(requirementsMask, equipmentMask) == 0;
        }

        internal static int GetSpecializationMask(int requirementsMask)
        {
            return requirementsMask & SpecializationMask;
        }

        internal static int GetSpecializationSkillMask(int skill)
        {
            return skill >= 1 && skill <= 6
                ? 1 << (SpecializationShift + skill - 1) : 0;
        }

        private static int GetRestorerCapabilityMask(int level)
        {
            if (level <= 0)
                return 0;
            if (level > MaximumSupportedRepairGroup)
                level = MaximumSupportedRepairGroup;
            return ((1 << (level + 1)) - 1) & ~1;
        }

        private static int GetRepairLevelRequirementMask(int level)
        {
            if (level <= 0)
                return 1;
            if (level > MaximumSupportedRepairGroup)
                level = MaximumSupportedRepairGroup;
            int current = GetRestorerCapabilityMask(level);
            int previous = GetRestorerCapabilityMask(level - 1);
            return current & ~previous;
        }

        private static Dictionary<string, PartRequirementDefinition>
            BuildRequirementDefinitions(RepairabilityFileConfig config,
            out int duplicateFunctionalAssignments, out int invalidGroups)
        {
            Dictionary<string, PartRequirementDefinition> definitions =
                new Dictionary<string, PartRequirementDefinition>(
                    StringComparer.Ordinal);
            duplicateFunctionalAssignments = 0;
            invalidGroups = 0;
            if (config == null || !config.enabled)
                return definitions;

            RepairabilityFileGroup[] groups = config.Group ??
                new RepairabilityFileGroup[0];
            for (int groupIndex = 0; groupIndex < groups.Length; groupIndex++) {
                RepairabilityFileGroup group = groups[groupIndex];
                if (group == null)
                    continue;

                int forcedRepairGroup;
                bool forcedGroup = TryGetForcedRepairGroup(group.name,
                    out forcedRepairGroup);
                int specializationBit;
                bool specializationGroup = TryGetSpecializationBit(
                    group.name, out specializationBit);
                bool repairStationGroup = IsRepairStationGroup(group.name);
                bool functionalGroup = !forcedGroup && !specializationGroup &&
                    !repairStationGroup;
                if (functionalGroup && (group.repairGroup < -1 ||
                    group.repairGroup > MaximumSupportedRepairGroup)) {
                    invalidGroups++;
                    continue;
                }
                if (repairStationGroup)
                    continue;

                string[] partIDs = group.partIDs ?? new string[0];
                for (int partIndex = 0; partIndex < partIDs.Length;
                    partIndex++) {
                    string partID = partIDs[partIndex] != null
                        ? partIDs[partIndex].Trim() : null;
                    if (string.IsNullOrEmpty(partID))
                        continue;

                    PartRequirementDefinition definition =
                        GetOrCreateDefinition(definitions, partID);
                    if (forcedGroup) {
                        if (forcedRepairGroup == 0) {
                            definition.NonRepairable = true;
                        } else if (forcedRepairGroup >
                            definition.ForcedRepairLevel) {
                            definition.ForcedRepairLevel = forcedRepairGroup;
                        }
                        continue;
                    }

                    if (specializationGroup) {
                        definition.Specializations |= specializationBit;
                        continue;
                    }
                    if (definition.NonRepairable ||
                        definition.ForcedRepairLevel > 0)
                        continue;

                    if (definition.HasFunctionalGroup) {
                        duplicateFunctionalAssignments++;
                        continue;
                    }
                    definition.HasFunctionalGroup = true;
                    definition.FunctionalRepairGroup = group.repairGroup;
                }
            }
            foreach (var entry in RepairStations)
                GetOrCreateDefinition(definitions, entry.Key);
            return definitions;
        }

        private static PartRequirementDefinition GetOrCreateDefinition(
            Dictionary<string, PartRequirementDefinition> definitions,
            string partID)
        {
            PartRequirementDefinition definition;
            if (definitions.TryGetValue(partID, out definition))
                return definition;
            definition = new PartRequirementDefinition();
            definitions.Add(partID, definition);
            return definition;
        }

        private static int ResolveRepairLevel(PartRequirementDefinition definition,
            int defaultRepairLevel)
        {
            if (definition == null)
                return NormalizeRepairLevel(defaultRepairLevel);
            if (definition.NonRepairable)
                return 0;
            if (definition.ForcedRepairLevel > 0)
                return definition.ForcedRepairLevel;

            if (definition.HasFunctionalGroup &&
                definition.FunctionalRepairGroup >= 0)
                return definition.FunctionalRepairGroup;
            return NormalizeRepairLevel(defaultRepairLevel);
        }

        private static int NormalizeRepairLevel(int repairLevel)
        {
            if (repairLevel <= 0)
                return 0;
            return repairLevel > MaximumSupportedRepairGroup
                ? MaximumSupportedRepairGroup : repairLevel;
        }

        private static void BuildRepairRequirements(
            RepairabilityFileConfig config, GameInventory inventory,
            bool applyConfiguredRepairLevels)
        {
            repairRequirementsLoaded = false;
            RepairRequirements.Clear();
            StationRequirements.Clear();
            if (inventory == null)
                return;

            int duplicateFunctionalAssignments;
            int invalidGroups;
            Dictionary<string, PartRequirementDefinition> definitions =
                BuildRequirementDefinitions(config,
                    out duplicateFunctionalAssignments, out invalidGroups);
            List<string> missingExamples = new List<string>();

            foreach (KeyValuePair<string, PartRequirementDefinition> item in
                definitions) {
                PartProperty property;
                if (!TryGetPartProperty(inventory, item.Key, missingExamples,
                        out property))
                    continue;

                int defaultLevel = NormalizeRepairLevel(property.RepairGroup);
                int repairLevel = applyConfiguredRepairLevels
                    ? ResolveRepairLevel(item.Value, defaultLevel)
                    : defaultLevel;
                if (applyConfiguredRepairLevels &&
                    property.RepairGroup != repairLevel)
                    property.RepairGroup = repairLevel;

                int requirements = GetRepairLevelRequirementMask(repairLevel) |
                    (item.Value.Specializations & SpecializationMask);
                RepairRequirements[item.Key] = requirements;
            }

            if (RepairStationRoutingActive)
                BuildStationRequirements();
            repairRequirementsLoaded = true;
            if (duplicateFunctionalAssignments > 0) {
                ModLogger.Log("[Repairability] " +
                    duplicateFunctionalAssignments +
                    " parts are listed in more than one functional group; " +
                    "the first group in Repairability.cfg is used.",
                    Types.LoggingLevels.Warning);
            }
            if (invalidGroups > 0) {
                ModLogger.Log("[Repairability] " + invalidGroups +
                    " functional groups have invalid repairGroup values.",
                    Types.LoggingLevels.Warning);
            }
            if (missingExamples.Count > 0) {
                ModLogger.Log("[Repairability] First missing IDs: " +
                    string.Join(", ", missingExamples.ToArray()),
                    Types.LoggingLevels.Warning);
            }
        }

        private static bool TryGetSpecializationBit(string groupName,
            out int specializationBit)
        {
            specializationBit = 0;
            if (string.IsNullOrWhiteSpace(groupName))
                return false;

            string name = groupName.Trim();
            string token = name;
            string[] prefixes = {
                "RepairSpecialization", "RepairSkill", "Specialization"
            };
            for (int index = 0; index < prefixes.Length; index++) {
                string prefix = prefixes[index];
                if (!token.StartsWith(prefix,
                        StringComparison.OrdinalIgnoreCase))
                    continue;
                token = token.Substring(prefix.Length).Trim(' ', '_', '-');
                break;
            }

            if (EqualsAny(token, "Welder", "Welding", "Сварщик")) {
                specializationBit = WelderMask;
                return true;
            }
            if (EqualsAny(token, "Turner", "Lathe", "Токарь")) {
                specializationBit = TurnerMask;
                return true;
            }
            if (EqualsAny(token, "Electrician", "Электрик")) {
                specializationBit = ElectricianMask;
                return true;
            }
            if (EqualsAny(token, "Composite", "CompositeSpecialist",
                    "Композитчик")) {
                specializationBit = CompositeMask;
                return true;
            }
            if (EqualsAny(token, "Glazier", "Стекольщик")) {
                specializationBit = GlazierMask;
                return true;
            }
            if (EqualsAny(token, "Tailor", "Портной")) {
                specializationBit = TailorMask;
                return true;
            }
            if (EqualsAny(token, "Tuner")) {
                specializationBit = 0;
                return true;
            }
            return false;
        }

        private static void BuildRepairStations(
            RepairabilityFileConfig config)
        {
            RepairStations.Clear();
            RepairStationRoutingActive = config != null && config.enabled &&
                RepairSkillsFeature.IsEnabled &&
                Main.SettingsEntry.Value.specializedRepairStations;
            if (!RepairStationRoutingActive)
                return;

            RepairabilityFileGroup[] groups = config.Group ??
                new RepairabilityFileGroup[0];
            for (int groupIndex = 0; groupIndex < groups.Length; groupIndex++) {
                RepairabilityFileGroup group = groups[groupIndex];
                if (group == null)
                    continue;

                RepairStation station;
                if (!TryGetRepairStation(group.name, out station))
                    continue;

                string[] partIDs = group.partIDs ?? new string[0];
                for (int partIndex = 0; partIndex < partIDs.Length;
                    partIndex++) {
                    string partID = partIDs[partIndex] != null
                        ? partIDs[partIndex].Trim() : null;
                    if (!string.IsNullOrEmpty(partID))
                        RepairStations[partID] = station;
                }
            }
        }

        internal static RepairStation GetRepairStation(string partID)
        {
            if (!RepairStationRoutingActive || string.IsNullOrEmpty(partID))
                return RepairStation.Default;

            RepairStation station;
            return RepairStations.TryGetValue(partID, out station)
                ? station : RepairStation.Default;
        }

        private static void BuildStationRequirements()
        {
            var candidatesByStation = new Dictionary<RepairStation, HashSet<int>>();
            foreach (RepairStation station in Enum.GetValues(typeof(RepairStation)))
                candidatesByStation.Add(station, new HashSet<int>());

            foreach (var entry in RepairRequirements) {
                if (GetRequiredRepairLevel(entry.Value) > 0)
                    candidatesByStation[GetRepairStation(entry.Key)].Add(entry.Value);
            }

            foreach (var entry in candidatesByStation) {
                var minimums = new List<int>();
                foreach (int candidate in entry.Value) {
                    bool dominated = false;
                    int level = GetRequiredRepairLevel(candidate);
                    int skills = GetSpecializationMask(candidate);
                    foreach (int other in entry.Value) {
                        if (other != candidate && GetRequiredRepairLevel(other) <= level &&
                            (GetSpecializationMask(other) & skills) == GetSpecializationMask(other)) {
                            dominated = true;
                            break;
                        }
                    }
                    if (!dominated)
                        minimums.Add(candidate);
                }
                minimums.Sort();
                StationRequirements.Add(entry.Key, minimums.ToArray());
            }
        }

        private static int[] GetStationRequirements(RepairStation station)
        {
            return repairRequirementsLoaded && StationRequirements.TryGetValue(station, out int[] requirements)
                ? requirements : null;
        }

        internal static bool AreStationRequirementsSatisfied(RepairStation station,
            int restorerLevel, int unlockedSpecializations, int equipmentMask)
        {
            int[] requirements = GetStationRequirements(station);
            if (requirements == null)
                return false;
            foreach (int mask in requirements) {
                if (AreRepairRequirementsSatisfied(mask, restorerLevel,
                        unlockedSpecializations, equipmentMask))
                    return true;
            }
            return false;
        }

        internal static void SetActiveRepairStation(RepairStation station)
        {
            activeRepairStation = station;
        }

        internal static bool IsRepairCandidate(Item item, RepairStation station,
            GameInventory catalog, float threshold)
        {
            if (item == null || GetRepairStation(item.ID) != station)
                return false;

            if (!HasRepairGroup(catalog, item.ID) &&
                (CustomRepairabilityActive || station != RepairStation.Lathe ||
                    !IsRepairable(item)))
                return false;

            float condition = item.ConditionToShow;
            return condition >= threshold && condition < 1f;
        }

        internal static bool CanRepairAtStation(Item item, RepairStation station,
            GameInventory catalog, float threshold, int repairLevel,
            int unlockedSpecializations, int equipmentMask)
        {
            return item != null &&
                (!RepairStationRoutingActive ||
                    IsRepairCandidate(item, station, catalog, threshold)) &&
                AreRepairRequirementsSatisfied(GetRepairRequirementsMask(item.ID, catalog),
                    repairLevel, unlockedSpecializations, equipmentMask);
        }

        internal static bool CanRepairAtStation(Item item, RepairStation station)
        {
            GameInventory catalog = Singleton<GameInventory>.Instance;
            return catalog != null &&
                RepairSkillsFeature.TryGetCurrentRepairCapability(out int level, out int skills) &&
                CanRepairAtStation(item, station, catalog, GetMinimumRepairCondition(),
                    level, skills, GetAvailableEquipmentMask());
        }

        internal static void FilterRepairStationItems(
            Il2CppSystem.Collections.Generic.List<ChoosePartDownItem> items,
            RepairStation station)
        {
            if (!RepairStationRoutingActive || items == null)
                return;

            GameInventory catalog = Singleton<GameInventory>.Instance;
            float threshold = GetMinimumRepairCondition();
            for (int index = items.Count - 1; index >= 0; index--) {
                ChoosePartDownItem entry = items[index];
                BaseItem baseItem = entry != null ? entry.BaseItem : null;
                Item item = baseItem != null ? baseItem.TryCast<Item>() : null;
                if (!IsRepairCandidate(item, station, catalog, threshold))
                    items.RemoveAt(index);
            }

            AppendMissingRepairItems(items, station, catalog, threshold);
        }

        private static void AppendMissingRepairItems(
            Il2CppSystem.Collections.Generic.List<ChoosePartDownItem> items,
            RepairStation station, GameInventory catalog, float threshold)
        {
            GameManager manager = GlobalState.GameManager;
            if (manager == null)
                manager = Singleton<GameManager>.Instance;
            Inventory inventory = manager != null ? manager.Inventory : null;
            if (inventory == null || catalog == null)
                return;

            var existing = new HashSet<long>();
            for (int index = 0; index < items.Count; ++index) {
                ChoosePartDownItem entry = items[index];
                BaseItem baseItem = entry != null ? entry.BaseItem : null;
                Item item = baseItem != null ? baseItem.TryCast<Item>() : null;
                if (item != null)
                    existing.Add(item.UID);
            }

            foreach (Item item in inventory.items) {
                if (!IsRepairCandidate(item, station, catalog, threshold) ||
                    !existing.Add(item.UID))
                    continue;

                var entry = new ChoosePartDownItem(item);
                entry.IsLocked = true;
                items.Add(entry);
            }
        }

        private static bool IsRepairStationGroup(string groupName)
        {
            RepairStation station;
            return TryGetRepairStation(groupName, out station);
        }

        private static bool TryGetRepairStation(string groupName,
            out RepairStation station)
        {
            station = RepairStation.Default;
            if (string.Equals(groupName, RepairStationLatheGroupName,
                    StringComparison.OrdinalIgnoreCase))
                station = RepairStation.Lathe;
            else if (string.Equals(groupName, RepairStationChassisGroupName,
                    StringComparison.OrdinalIgnoreCase))
                station = RepairStation.Chassis;
            else if (string.Equals(groupName, RepairStationEngineGroupName,
                    StringComparison.OrdinalIgnoreCase))
                station = RepairStation.Engine;
            else if (string.Equals(groupName, RepairStationGlassGroupName,
                    StringComparison.OrdinalIgnoreCase))
                station = RepairStation.Glass;
            else if (string.Equals(groupName, RepairStationInteriorGroupName,
                    StringComparison.OrdinalIgnoreCase))
                station = RepairStation.Interior;
            else if (string.Equals(groupName, RepairStationElectricalGroupName,
                    StringComparison.OrdinalIgnoreCase))
                station = RepairStation.Electrical;
            else if (string.Equals(groupName, RepairStationPowertrainGroupName,
                    StringComparison.OrdinalIgnoreCase))
                station = RepairStation.Powertrain;
            else
                return false;
            return true;
        }

        private static bool EqualsAny(string value, params string[] variants)
        {
            for (int index = 0; index < variants.Length; index++) {
                if (string.Equals(value, variants[index],
                        StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static bool ApplyConfiguredRepairGroups()
        {
            if (applied)
                return true;
            if (Main.SettingsEntry == null)
                return false;

            GameInventory inventory = Singleton<GameInventory>.Instance;
            if (inventory == null || inventory.partPropertyList == null) {
                ModLogger.Log("[Repairability] GameInventory is not ready. " +
                    "Repair groups will be retried.",
                    Types.LoggingLevels.Warning);
                return false;
            }

            RepairabilityFileConfig config = null;
            if (File.Exists(GlobalConfig.cfgRepairability)) {
                try {
                    config = TomletMain.To<RepairabilityFileConfig>(
                        TomlParser.ParseFile(GlobalConfig.cfgRepairability));
                } catch (Exception exception) {
                    ModLogger.Log("[Repairability] Failed to load " +
                        GlobalConfig.cfgRepairability + Environment.NewLine +
                        exception, Types.LoggingLevels.Error);
                    return false;
                }
            }

            BuildRepairStations(config);
            BuildTuningVariants(config);

            bool applyConfiguredRepairLevels =
                Main.SettingsEntry.Value.modifyRepairGroups &&
                config != null && config.enabled;
            CustomRepairabilityActive = applyConfiguredRepairLevels;

            if (config == null && Main.SettingsEntry.Value.modifyRepairGroups) {
                ModLogger.Log("[Repairability] Config file not found: " +
                    GlobalConfig.cfgRepairability,
                    Types.LoggingLevels.Warning);
            } else if (config != null && !config.enabled &&
                Main.SettingsEntry.Value.modifyRepairGroups) {
                ModLogger.Log("[Repairability] Custom repairability is disabled.");
            }

            try {
                BuildRepairRequirements(config, inventory,
                    applyConfiguredRepairLevels);
                UiIntegrationBridge.SyncBrakeDrumRepairability(
                    GetRepairStation("pokrywaBeben_1") == RepairStation.Lathe &&
                    HasRepairGroup(inventory, "pokrywaBeben_1"));
                applied = true;
                return true;
            } catch (Exception exception) {
                CustomRepairabilityActive = false;
                ModLogger.Log("[Repairability] Failed to initialize " +
                    GlobalConfig.cfgRepairability + Environment.NewLine +
                    exception, Types.LoggingLevels.Error);
                return false;
            }
        }
        public static bool HasRepairGroup(GameInventory inventory,
            string partID)
        {
            if (inventory == null || string.IsNullOrEmpty(partID) ||
                !inventory.ExistsInPartProperty(partID))
                return false;
            PartProperty property = inventory.GetItemProperty(partID);
            return property != null && property.RepairGroup != 0;
        }

        public static bool IsRepairable(Item item) {
            if (item == null)
                return false;

            GameInventory inventory = Singleton<GameInventory>.Instance;
            if (inventory == null || !inventory.ExistsInPartProperty(item.ID))
                return false;

            PartProperty property = inventory.GetItemProperty(item.ID);
            if (property != null && property.RepairGroup != 0)
                return true;

            switch (item.ID) {
                case "tarczaHamulcowa_1":
                case "tarczaWentylowana_1":
                case "tarczaWentylowana_1B":
                case "tarczaWentylowana_2":
                case "tarczaWentylowana_2B":
                case "tarczaWentylowana_3":
                    return !RepairStationRoutingActive ||
                        GetRepairStation(item.ID) == RepairStation.Lathe;
                default:
                    return false;
            }
        }

        private static bool TryGetForcedRepairGroup(string groupName, out int repairGroup) {
            repairGroup = -1;
            if (string.Equals(groupName, NonRepairableGroupName, StringComparison.OrdinalIgnoreCase)) {
                repairGroup = 0;
                return true;
            }
            if (string.IsNullOrWhiteSpace(groupName) || !groupName.StartsWith(ForcedRepairabilityGroupPrefix, StringComparison.OrdinalIgnoreCase))
                return false;

            string suffix = groupName.Substring(ForcedRepairabilityGroupPrefix.Length);
            int parsedGroup;
            if (!int.TryParse(suffix, out parsedGroup) || parsedGroup < 1 || parsedGroup > MaximumSupportedRepairGroup)
                return false;

            repairGroup = parsedGroup;
            return true;
        }

        private static bool TryGetPartProperty(GameInventory inventory, string partID, List<string> missingExamples, out PartProperty part) {
            part = null;
            if (!inventory.ExistsInPartProperty(partID)) {
                if (missingExamples.Count < 10)
                    missingExamples.Add(partID);
                return false;
            }

            part = inventory.GetItemProperty(partID);
            if (part != null)
                return true;

            if (missingExamples.Count < 10)
                missingExamples.Add(partID);
            return false;
        }
    }
}
