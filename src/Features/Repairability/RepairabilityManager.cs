using System;
using System.Collections.Generic;
using System.IO;
using Tomlet;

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
    }

    public sealed class RepairabilityFileGroup
    {
        public string name = "";
        public int repairGroup = 0;
        public string[] partIDs;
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
        private const string RepairStationWelderGroupName = "RepairStationWelder";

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
        private static readonly Dictionary<string, int> RepairRequirements =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private static Dictionary<string, int> defaultBrakeLatheRepairGroups;

        public static bool CustomRepairabilityActive { get; private set; }
        public static bool BrakeDrumLatheAvailable { get; private set; } = true;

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

        internal static bool AreRepairRequirementsSatisfied(
            int requirementsMask, int restorerLevel,
            int unlockedSpecializations)
        {
            return IsRepairLevelSatisfied(requirementsMask, restorerLevel) &&
                AreSpecializationsSatisfied(requirementsMask,
                    unlockedSpecializations);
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
            if (inventory == null)
                return;

            int duplicateFunctionalAssignments;
            int invalidGroups;
            Dictionary<string, PartRequirementDefinition> definitions =
                BuildRequirementDefinitions(config,
                    out duplicateFunctionalAssignments, out invalidGroups);
            List<string> missingExamples = new List<string>();
            int modified = 0;
            int unchanged = 0;
            int missing = 0;

            foreach (KeyValuePair<string, PartRequirementDefinition> item in
                definitions) {
                PartProperty property;
                if (!TryGetPartProperty(inventory, item.Key, missingExamples,
                        out property)) {
                    missing++;
                    continue;
                }

                int defaultLevel = NormalizeRepairLevel(property.RepairGroup);
                int repairLevel = applyConfiguredRepairLevels
                    ? ResolveRepairLevel(item.Value, defaultLevel)
                    : defaultLevel;
                if (applyConfiguredRepairLevels &&
                    property.RepairGroup != repairLevel) {
                    property.RepairGroup = repairLevel;
                    modified++;
                } else {
                    unchanged++;
                }

                int requirements = GetRepairLevelRequirementMask(repairLevel) |
                    (item.Value.Specializations & SpecializationMask);
                RepairRequirements[item.Key] = requirements;
            }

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
            ModLogger.Log("[Repairability] Requirements cached: parts=" +
                RepairRequirements.Count + ", modified=" + modified +
                ", unchanged=" + unchanged + ", missing=" + missing + ".");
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

        private static bool IsRepairStationGroup(string groupName)
        {
            return string.Equals(groupName, RepairStationLatheGroupName,
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(groupName, RepairStationWelderGroupName,
                    StringComparison.OrdinalIgnoreCase);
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

            EnsureDefaultBrakeLatheRepairGroups(inventory);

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
                SynchronizeBrakeLatheAvailability(inventory);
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
        private static void SynchronizeBrakeLatheAvailability(
            GameInventory inventory)
        {
            BrakeLatheRepairabilityStatus drumStatus;
            BrakeLatheRepairabilityStatus gearsStatus;
            BrakeLatheRepairabilityStatus clutchDiscsStatus;
            BrakeLatheRepairabilityStatus pulleysStatus;
            bool settingsChanged = BrakeLatheExtensionsFeature
                .SynchronizeRepairabilitySettings(inventory,
                    out drumStatus, out gearsStatus,
                    out clutchDiscsStatus, out pulleysStatus);

            BrakeLatheRepairabilityStatus defaultDrumStatus;
            BrakeLatheRepairabilityStatus defaultGearsStatus;
            BrakeLatheRepairabilityStatus defaultClutchDiscsStatus;
            BrakeLatheRepairabilityStatus defaultPulleysStatus;
            BrakeLatheExtensionsFeature.GetRepairabilityStatuses(inventory,
                defaultBrakeLatheRepairGroups, true,
                out defaultDrumStatus, out defaultGearsStatus,
                out defaultClutchDiscsStatus, out defaultPulleysStatus);

            BrakeLatheRepairabilityStatus modifiedDrumStatus = drumStatus;
            BrakeLatheRepairabilityStatus modifiedGearsStatus = gearsStatus;
            BrakeLatheRepairabilityStatus modifiedClutchDiscsStatus =
                clutchDiscsStatus;
            BrakeLatheRepairabilityStatus modifiedPulleysStatus =
                pulleysStatus;
            if (Main.SettingsEntry != null &&
                !Main.SettingsEntry.Value.modifyRepairGroups) {
                Dictionary<string, int> configuredRepairGroups =
                    GetConfiguredBrakeLatheRepairGroups();
                BrakeLatheExtensionsFeature.GetRepairabilityStatuses(
                    inventory, configuredRepairGroups, false,
                    out modifiedDrumStatus, out modifiedGearsStatus,
                    out modifiedClutchDiscsStatus,
                    out modifiedPulleysStatus);
            }

            PublishBrakeLatheAvailability(drumStatus, gearsStatus,
                clutchDiscsStatus, pulleysStatus, modifiedDrumStatus,
                modifiedGearsStatus, modifiedClutchDiscsStatus,
                modifiedPulleysStatus, defaultDrumStatus,
                defaultGearsStatus, defaultClutchDiscsStatus,
                defaultPulleysStatus);
            if (settingsChanged)
                Main.SaveSettings();
        }

        private static void EnsureDefaultBrakeLatheRepairGroups(
            GameInventory inventory)
        {
            if (defaultBrakeLatheRepairGroups != null)
                return;

            defaultBrakeLatheRepairGroups =
                new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string partId in BrakeLatheExtensionsFeature
                .GetSupportedRepairabilityPartIds()) {
                if (!inventory.ExistsInPartProperty(partId))
                    continue;
                PartProperty property = inventory.GetItemProperty(partId);
                if (property != null)
                    defaultBrakeLatheRepairGroups[partId] =
                        property.RepairGroup;
            }
        }

        private static Dictionary<string, int>
            GetConfiguredBrakeLatheRepairGroups()
        {
            Dictionary<string, int> result = defaultBrakeLatheRepairGroups !=
                null
                    ? new Dictionary<string, int>(
                        defaultBrakeLatheRepairGroups, StringComparer.Ordinal)
                    : new Dictionary<string, int>(StringComparer.Ordinal);
            if (!File.Exists(GlobalConfig.cfgRepairability))
                return result;

            try {
                RepairabilityFileConfig config =
                    TomletMain.To<RepairabilityFileConfig>(
                        TomlParser.ParseFile(GlobalConfig.cfgRepairability));
                if (config == null || !config.enabled)
                    return result;

                int duplicateFunctionalAssignments;
                int invalidGroups;
                Dictionary<string, PartRequirementDefinition> definitions =
                    BuildRequirementDefinitions(config,
                        out duplicateFunctionalAssignments, out invalidGroups);
                string[] partIDs = new string[result.Count];
                result.Keys.CopyTo(partIDs, 0);
                for (int index = 0; index < partIDs.Length; index++) {
                    string partID = partIDs[index];
                    PartRequirementDefinition definition;
                    if (!definitions.TryGetValue(partID, out definition))
                        continue;
                    result[partID] = ResolveRepairLevel(definition,
                        result[partID]);
                }
            } catch (Exception exception) {
                ModLogger.Log("[Repairability] Failed to evaluate configured " +
                    "brake-lathe dependencies." + Environment.NewLine +
                    exception, Types.LoggingLevels.Warning);
            }
            return result;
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

        private static void PublishBrakeLatheAvailability(
            BrakeLatheRepairabilityStatus drum,
            BrakeLatheRepairabilityStatus gears,
            BrakeLatheRepairabilityStatus clutchDiscs,
            BrakeLatheRepairabilityStatus pulleys,
            BrakeLatheRepairabilityStatus modifiedDrum,
            BrakeLatheRepairabilityStatus modifiedGears,
            BrakeLatheRepairabilityStatus modifiedClutchDiscs,
            BrakeLatheRepairabilityStatus modifiedPulleys,
            BrakeLatheRepairabilityStatus defaultDrum,
            BrakeLatheRepairabilityStatus defaultGears,
            BrakeLatheRepairabilityStatus defaultClutchDiscs,
            BrakeLatheRepairabilityStatus defaultPulleys)
        {
            BrakeDrumLatheAvailable =
                BrakeLatheExtensionsFeature.IsAvailable(drum);
            UiIntegrationBridge.SyncBrakeLatheRepairabilityDependencies(
                modifiedDrum, modifiedGears, modifiedClutchDiscs,
                modifiedPulleys, defaultDrum, defaultGears,
                defaultClutchDiscs, defaultPulleys);
            if (Main.SettingsEntry != null)
                UiIntegrationBridge.SyncBrakeDrumRepairability(
                    Main.SettingsEntry.Value.allowBrakeLatheFixDrumBrake &&
                    BrakeLatheExtensionsFeature.IsAvailable(drum));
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
                    return true;
                case "pokrywaBeben_1":
                    return Main.SettingsEntry != null &&
                        Main.SettingsEntry.Value.allowBrakeLatheFixDrumBrake;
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
