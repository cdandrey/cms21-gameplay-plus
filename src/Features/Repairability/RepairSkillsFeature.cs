using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

#if NET6_0_OR_GREATER
using Il2Cpp;
using Il2CppCMS.Containers;
using Il2CppCMS.UI;
using Il2CppCMS.UI.Helpers;
using Il2CppCMS.UI.Logic;
using Il2CppCMS.UI.Logic.Upgrades;
using Il2CppCMS.UI.Windows;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#else
using CMS;
using CMS.Containers;
using CMS.UI;
using CMS.UI.Helpers;
using CMS.UI.Logic;
using CMS.UI.Logic.Upgrades;
using CMS.UI.Windows;
using UnhollowerBaseLib;
#endif

namespace Cms21GameplayPlus
{
    public static class RepairSkillRules
    {
        public static bool IsEnabled {
            get { return RepairSkillsFeature.IsEnabled; }
        }

        public static int GetRepairRequirementsMask(string partId)
        {
            return RepairSkillsFeature.IsEnabled
                ? GetRepairRequirementsMask(partId,
                    Singleton<GameInventory>.Instance)
                : 0;
        }

        public static bool TryGetRepairDisplayData(string partId,
            out string[] indicatorPaths, out bool restorationAvailable)
        {
            indicatorPaths = RepairSkillsFeature.EmptyIndicatorPaths;
            restorationAvailable = false;
            if (!RepairSkillsFeature.IsEnabled || string.IsNullOrEmpty(partId))
                return false;

            int requirementsMask = GetRepairRequirementsMask(partId);
            return RepairSkillsFeature.TryGetRepairDisplayData(
                requirementsMask, out indicatorPaths,
                out restorationAvailable);
        }

        internal static int GetRepairRequirementsMask(string partId,
            GameInventory inventory)
        {
            if (inventory == null || string.IsNullOrEmpty(partId))
                return 0;
            return RepairabilityManager.GetRepairRequirementsMask(
                partId, inventory);
        }

        public static string GetRepairAvailabilityIndicatorPath(bool available)
        {
            return RepairSkillsFeature.IsEnabled
                ? RepairSkillsFeature.GetRepairAvailabilityIndicatorPath(
                    available)
                : null;
        }
    }

    internal static class RepairSkillsFeature
    {
        internal const int SkillCount = 6;
        internal const int RepairSkillCost = 8;
        private const string SkillIdPrefix = "cms21gp_repair_skill_";
        private static readonly string[] SkillIds = {
            SkillIdPrefix + "1",
            SkillIdPrefix + "2",
            SkillIdPrefix + "3",
            SkillIdPrefix + "4",
            SkillIdPrefix + "5",
            SkillIdPrefix + "6"
        };

        private static readonly string[] SkillIndicatorFiles = {
            "SI_SkillWelder.png",
            "SI_SkillTurner.png",
            "SI_SkillElectric.png",
            "SI_SkillCompose.png",
            "SI_SkillGlazier.png",
            "SI_SkillTailor.png"
        };
        private const string RepairAvailableIndicatorFile =
            "SI_AvailabilityRepairs.png";
        private const string RepairUnavailableIndicatorFile =
            "SI_AvailabilityRepairsRed.png";

        private static readonly string[] SkillIndicatorPaths =
            CreateSkillIndicatorPaths();
        private static readonly string RepairAvailableIndicatorPath =
            CreateSkillIndicatorPath(RepairAvailableIndicatorFile);
        private static readonly string RepairUnavailableIndicatorPath =
            CreateSkillIndicatorPath(RepairUnavailableIndicatorFile);
        internal static readonly string[] EmptyIndicatorPaths = new string[0];
        private static readonly string[][] SkillIndicatorPathsByMask =
            new string[1 << SkillCount][];
        private static readonly Sprite[] SkillSprites = new Sprite[SkillCount];

        private static string repairUpgradeId;
        private static bool missingRepairUpgradeLogged;
        private static bool skillSetupFailureLogged;
        private static bool skillIconFailureLogged;
        private static bool repairCapabilityCached;
        private static int cachedRepairLevel;
        private static int cachedUnlockedSkillMask;
        private static SkillsTab activeSkillsTab;
        private static RectTransform adjustedDescriptionRect;

        internal static bool IsEnabled
        {
            get {
                return Main.SettingsEntry != null &&
                    Main.SettingsEntry.Value.specializedRepairSkills;
            }
        }

        internal static void EnsureUpgrades(UpgradeSystem upgradeSystem)
        {
            if (!IsEnabled || upgradeSystem == null)
                return;

            Il2CppSystem.Collections.Generic.List<Upgrade> upgrades =
                upgradeSystem.UpgradesForPoints;
            if (upgrades == null)
                return;

            for (int skill = 1; skill <= SkillCount; skill++) {
                string id = GetSkillId(skill);
                if (FindUpgrade(upgrades, id) != null)
                    continue;
                upgrades.Add(CreateUpgrade(id));
            }
        }

        internal static bool IsCustomSkillId(string id)
        {
            return GetSkillNumber(id) != 0;
        }

        internal static bool CanUnlock(string id, int level,
            UpgradeSystem upgradeSystem)
        {
            if (!IsEnabled || upgradeSystem == null ||
                string.IsNullOrEmpty(id) || level < 0)
                return false;
            if (IsCustomSkillId(id)) {
                EnsureUpgrades(upgradeSystem);
                return level == 0 && !upgradeSystem.IsUnlocked(id, 0,
                    UpgradeType.Points);
            }
            if (upgradeSystem.IsUnlocked(id, level, UpgradeType.Points))
                return false;
            if (TryGetNativePrerequisite(id, level, out string prerequisiteId,
                    out int prerequisiteLevel)) {
                return upgradeSystem.IsUnlocked(prerequisiteId,
                    prerequisiteLevel, UpgradeType.Points);
            }
            for (int previousLevel = 0; previousLevel < level;
                previousLevel++) {
                if (!upgradeSystem.IsUnlocked(id, previousLevel,
                        UpgradeType.Points))
                    return false;
            }
            return true;
        }

        private static bool TryGetNativePrerequisite(string id, int level,
            out string prerequisiteId, out int prerequisiteLevel)
        {
            prerequisiteId = null;
            prerequisiteLevel = 0;

            if (level == 0 && string.Equals(id, "cheaper_parking",
                    StringComparison.Ordinal)) {
                prerequisiteId = "shop_discount";
                prerequisiteLevel = 0;
            } else if (level == 1 && string.Equals(id, "shop_discount",
                    StringComparison.Ordinal)) {
                prerequisiteId = "cheaper_parking";
            } else if (level == 0 && string.Equals(id, "expected_price",
                    StringComparison.Ordinal)) {
                prerequisiteId = "shop_discount";
                prerequisiteLevel = 1;
            } else if (level == 2 && string.Equals(id, "shop_discount",
                    StringComparison.Ordinal)) {
                prerequisiteId = "expected_price";
            } else if (level == 0 && string.Equals(id, "luck",
                    StringComparison.Ordinal)) {
                prerequisiteId = "shop_discount";
                prerequisiteLevel = 2;
            }

            return prerequisiteId != null;
        }

        internal static UpgradeState GetState(UpgradeItem item,
            UpgradeSystem upgradeSystem)
        {
            if (item == null || upgradeSystem == null)
                return UpgradeState.Locked;
            if (upgradeSystem.IsUnlocked(item.UpgradeID, item.UpgradeLevel,
                    UpgradeType.Points))
                return UpgradeState.Unlocked;
            return CanUnlock(item.UpgradeID, item.UpgradeLevel, upgradeSystem)
                ? UpgradeState.Available : UpgradeState.Locked;
        }

        internal static void PrepareSkillsTab(SkillsTab tab)
        {
            if (!IsEnabled || tab == null)
                return;
            UpgradeSystem upgradeSystem = tab.upgradeSystem ?? GetUpgradeSystem();
            if (upgradeSystem == null)
                return;
            EnsureUpgrades(upgradeSystem);
        }

        internal static void FinalizeSkillsTab(SkillsTab tab)
        {
            if (!IsEnabled || tab == null || tab.upgradeItems == null)
                return;

            UpgradeSystem upgradeSystem = tab.upgradeSystem ?? GetUpgradeSystem();
            if (upgradeSystem == null)
                return;

            UpgradeItem[] skillItems = FindSpecializationUpgradeItems(
                tab.upgradeItems) ?? FindMovementUpgradeItems(tab.upgradeItems);
            Sprite[] sprites = GetSkillSprites();
            if (skillItems == null || sprites == null) {
                LogSkillSetupFailure(
                    "native walking-speed skill items or indicators were not found");
                return;
            }

            activeSkillsTab = tab;
            for (int skill = 1; skill <= SkillCount; skill++) {
                UpgradeItem item = skillItems[skill - 1];
                ConfigureSkillItem(item, skill, sprites[skill - 1]);
            }
            ApplySkillStates(tab.upgradeItems, upgradeSystem);
            EnsureDescriptionArea(tab);
            ApplyDescription(tab);
        }

        private static void EnsureDescriptionArea(SkillsTab tab)
        {
            if (tab == null || tab.upgradeDesc == null ||
                    tab.upgradeDesc.rectTransform == null)
                return;

            RectTransform rect = tab.upgradeDesc.rectTransform;
            if (rect != adjustedDescriptionRect) {
                Vector2 offsetMin = rect.offsetMin;
                offsetMin.y -= 120f;
                rect.offsetMin = offsetMin;
                adjustedDescriptionRect = rect;
            }
            tab.upgradeDesc.verticalOverflow = VerticalWrapMode.Overflow;
        }

        internal static bool ApplyDescription(SkillsTab tab)
        {
            if (!IsEnabled || tab == null || tab.currentUpgradeItem == null)
                return false;
            int skill = GetSkillNumber(tab.currentUpgradeItem.UpgradeID);
            if (skill == 0)
                return false;

            if (tab.upgradeTitle != null)
                tab.upgradeTitle.text = ModLocalization.Get(
                    "LOC_RepairSkill" + skill + "Name");
            if (tab.upgradeDesc != null) {
                tab.upgradeDesc.text = GetSkillDescription(skill);
            }
            return true;
        }

        private static string GetSkillDescription(int skill)
        {
            return ModLocalization.Get(
                "LOC_RepairSkill" + skill + "Description");
        }

        internal static bool TryGetNativeUpgradeLocalization(string key,
            out string value)
        {
            value = null;
            if (!IsEnabled || string.IsNullOrEmpty(key))
                return false;

            const string prefix = "GUI_upgrade_";
            if (!key.StartsWith(prefix, StringComparison.Ordinal))
                return false;

            for (int skill = 1; skill <= SkillCount; skill++) {
                string id = GetSkillId(skill);
                string skillPrefix = prefix + id;
                if (!key.StartsWith(skillPrefix, StringComparison.Ordinal))
                    continue;

                string suffix = key.Substring(skillPrefix.Length);
                bool description = string.Equals(suffix, "_desc",
                        StringComparison.Ordinal) ||
                    string.Equals(suffix, "0_desc", StringComparison.Ordinal);
                bool name = suffix.Length == 0 ||
                    string.Equals(suffix, "0", StringComparison.Ordinal);
                if (!description && !name)
                    return false;

                string localizationKey = "LOC_RepairSkill" + skill +
                    (description ? "Description" : "Name");
                value = ModLocalization.Get(localizationKey);
                return true;
            }
            return false;
        }

        internal static void MarkLockedRepairItems(
            Il2CppSystem.Collections.Generic.List<ChoosePartDownItem> items)
        {
            if (!IsEnabled || items == null || items.Count == 0)
                return;

            GameInventory inventory = Singleton<GameInventory>.Instance;
            int repairLevel;
            int unlockedMask;
            if (inventory == null || !TryGetCurrentRepairCapability(
                    out repairLevel, out unlockedMask))
                return;

            int equipment = RepairabilityManager.GetAvailableEquipmentMask();
            for (int index = 0; index < items.Count; index++) {
                ChoosePartDownItem entry = items[index];
                BaseItem baseItem = entry != null ? entry.BaseItem : null;
                Item item = baseItem != null ? baseItem.TryCast<Item>() : null;
                if (item == null)
                    continue;

                int requirementsMask = RepairSkillRules
                    .GetRepairRequirementsMask(item.ID, inventory);
                entry.IsLocked =
                    !RepairabilityManager.AreRepairRequirementsSatisfied(
                        requirementsMask, repairLevel, unlockedMask, equipment);
            }
        }

        internal static void ApplyRepairLockDescription(
            RepairPartWindow window, ChoosePartDownItem entry)
        {
            if (!IsEnabled || window == null || entry == null ||
                window.lockedText == null)
                return;

            string details = GetMissingRepairRequirementsText(entry);
            if (!string.IsNullOrEmpty(details))
                window.lockedText.text = MergeRepairLockText(
                    window.lockedText.text, details);
        }

        internal static void ApplyRepairLockDescription(
            InventoryItem row, ChoosePartDownItem entry)
        {
            if (!IsEnabled || row == null || entry == null ||
                row.LockedText == null || !entry.IsLocked ||
                (!IsRepairPartRow(row) && !BrakeLatheExtensionsFeature.IsLatheSelectionEntry(entry)))
                return;

            string details = GetMissingRepairRequirementsText(entry);
            if (!string.IsNullOrEmpty(details))
                row.LockedText.text = MergeRepairLockText(
                    row.LockedText.text, details);
        }

        private static string GetMissingRepairRequirementsText(
            ChoosePartDownItem entry)
        {
            BaseItem baseItem = entry != null ? entry.BaseItem : null;
            Item item = baseItem != null ? baseItem.TryCast<Item>() : null;
            GameInventory inventory = Singleton<GameInventory>.Instance;
            int repairLevel;
            int unlockedSkillMask;
            if (item == null || inventory == null ||
                !TryGetCurrentRepairCapability(out repairLevel,
                    out unlockedSkillMask))
                return string.Empty;

            int requirementsMask = RepairSkillRules
                .GetRepairRequirementsMask(item.ID, inventory);
            return GetMissingRepairRequirementsText(requirementsMask,
                repairLevel, unlockedSkillMask);
        }

        private static string MergeRepairLockText(string nativeText,
            string details)
        {
            if (string.IsNullOrEmpty(nativeText))
                return details;

            int lineBreak = nativeText.IndexOf('\n');
            string header = lineBreak >= 0
                ? nativeText.Substring(0, lineBreak).TrimEnd('\r')
                : nativeText;
            int requirementIndex = FindRequirementStart(header);
            if (requirementIndex >= 0)
                header = header.Substring(0, requirementIndex).TrimEnd();
            return string.IsNullOrEmpty(header)
                ? details : header + "\n" + details;
        }

        private static int FindRequirementStart(string text)
        {
            if (string.IsNullOrEmpty(text))
                return -1;

            int result = -1;
            string restorerTemplate = ModLocalization.Get(
                "LOC_RepairSkillRestorerRequirement");
            int placeholder = !string.IsNullOrEmpty(restorerTemplate)
                ? restorerTemplate.IndexOf("{0}", StringComparison.Ordinal)
                : -1;
            if (placeholder > 0)
                result = FindEarlier(text,
                    restorerTemplate.Substring(0, placeholder).Trim(), result);

            for (int skill = 1; skill <= SkillCount; skill++)
                result = FindEarlier(text, GetSkillDisplayName(skill), result);
            result = FindEarlier(text, ModLocalization.Get(
                "LOC_RepairWelderEquipmentRequirement"), result);
            return FindEarlier(text, ModLocalization.Get(
                "LOC_RepairLatheEquipmentRequirement"), result);
        }

        private static int FindEarlier(string text, string value, int current)
        {
            if (string.IsNullOrEmpty(value))
                return current;
            int found = text.IndexOf(value, StringComparison.OrdinalIgnoreCase);
            return found >= 0 && (current < 0 || found < current)
                ? found : current;
        }

        private static bool IsRepairPartRow(InventoryItem row)
        {
            if (row.GetComponentInParent<RepairPartWindow>() != null)
                return true;
            WindowManager manager = WindowManager.Instance;
            return manager != null && manager.IsWindowActive(WindowID.RepairPart);
        }

        internal static bool TryGetRepairDisplayData(int requirementsMask,
            out string[] indicatorPaths, out bool available)
        {
            indicatorPaths = EmptyIndicatorPaths;
            available = false;
            int repairLevel;
            int unlockedSkillMask;
            if (!TryGetCurrentRepairCapability(out repairLevel,
                    out unlockedSkillMask))
                return false;

            indicatorPaths = GetRequiredSkillIndicatorPaths(
                requirementsMask);
            available = RepairabilityManager.AreRepairRequirementsSatisfied(
                requirementsMask, repairLevel, unlockedSkillMask,
                RepairabilityManager.GetAvailableEquipmentMask());
            return true;
        }

        private static string GetMissingRepairRequirementsText(
            int requirementsMask, int repairLevel, int unlockedSkillMask)
        {
            List<string> requirements = new List<string>(SkillCount + 1);
            if (!RepairabilityManager.IsRepairLevelSatisfied(
                    requirementsMask, repairLevel)) {
                requirements.Add(string.Format(ModLocalization.Get(
                    "LOC_RepairSkillRestorerRequirement"),
                    RepairabilityManager.GetRequiredRepairLevel(
                        requirementsMask)));
            }

            int missingSkills = RepairabilityManager.GetSpecializationMask(
                requirementsMask) & ~unlockedSkillMask;
            for (int skill = SkillCount; skill >= 1; skill--) {
                if ((missingSkills & GetSkillMask(skill)) != 0)
                    requirements.Add(GetSkillDisplayName(skill));
            }
            int missingEquipment = RepairabilityManager.GetMissingEquipmentMask(
                requirementsMask, RepairabilityManager.GetAvailableEquipmentMask());
            if ((missingEquipment & RepairabilityManager.WelderMask) != 0)
                requirements.Add(ModLocalization.Get("LOC_RepairWelderEquipmentRequirement"));
            if ((missingEquipment & RepairabilityManager.TurnerMask) != 0)
                requirements.Add(ModLocalization.Get("LOC_RepairLatheEquipmentRequirement"));
            return requirements.Count > 0
                ? string.Join("\n", requirements.ToArray())
                : string.Empty;
        }

        internal static void InvalidateRepairCapabilityCache()
        {
            repairCapabilityCached = false;
        }

        internal static bool TryGetCurrentRepairCapability(out int repairLevel,
            out int unlockedSkillMask)
        {
            repairLevel = 0;
            unlockedSkillMask = 0;
            UpgradeSystem upgradeSystem = GetUpgradeSystem();
            if (!IsEnabled || upgradeSystem == null)
                return false;

            if (!repairCapabilityCached) {
                EnsureUpgrades(upgradeSystem);
                cachedRepairLevel = GetBaseRepairLevel(upgradeSystem);
                cachedUnlockedSkillMask = GetUnlockedSkillMask(upgradeSystem);
                repairCapabilityCached = true;
            }
            repairLevel = cachedRepairLevel;
            unlockedSkillMask = cachedUnlockedSkillMask;
            return true;
        }

        private static int GetUnlockedSkillMask(UpgradeSystem upgradeSystem)
        {
            int mask = 0;
            for (int skill = 1; skill <= SkillCount; skill++) {
                if (IsSkillUnlocked(upgradeSystem, skill))
                    mask |= GetSkillMask(skill);
            }
            return mask;
        }

        private static int GetSkillMask(int skill)
        {
            return RepairabilityManager.GetSpecializationSkillMask(skill);
        }

        private static string GetSkillDisplayName(int skill)
        {
            return ModLocalization.Get(
                "LOC_RepairSkill" + skill + "Name");
        }

        internal static Sprite GetTuningRequirementIcon(string name)
        {
            for (int skill = 1; skill <= SkillCount; skill++) {
                if (string.Equals(name, GetSkillDisplayName(skill),
                        StringComparison.Ordinal))
                    return LoadSkillSprite(SkillIndicatorPaths[skill - 1]);
            }
            UpgradeSystem upgradeSystem = GetUpgradeSystem();
            string repairId = upgradeSystem != null
                ? ResolveBaseRepairUpgradeId(upgradeSystem) : null;
            if (string.IsNullOrEmpty(repairId))
                return null;
            Upgrade upgrade = FindUpgrade(
                upgradeSystem.GetUpgrades(UpgradeType.Points), repairId);
            int lastLevel = upgrade != null && upgrade.Cost != null
                ? upgrade.Cost.Length - 1 : -1;
            if (lastLevel < 0)
                return null;
            var allItems = Resources.FindObjectsOfTypeAll(
                UnhollowerRuntimeLib.Il2CppType.Of<UpgradeItem>());
            foreach (UnityEngine.Object obj in allItems) {
                UpgradeItem item = obj != null ? obj.TryCast<UpgradeItem>() : null;
                if (item == null || item.UpgradeID != repairId ||
                    item.UpgradeLevel != lastLevel || item.icon == null)
                    continue;
                return item.icon.overrideSprite != null
                    ? item.icon.overrideSprite : item.icon.sprite;
            }
            return null;
        }

        internal static string GetMissingTuningRequirements()
        {
            UpgradeSystem upgradeSystem = GetUpgradeSystem();
            if (upgradeSystem == null)
                return ModLocalization.Get("LOC_PartTuningSkillsUnavailable");

            EnsureUpgrades(upgradeSystem);
            List<string> requirements = new List<string>();
            string repairId = ResolveBaseRepairUpgradeId(upgradeSystem);
            Upgrade repairUpgrade = FindUpgrade(
                upgradeSystem.GetUpgrades(UpgradeType.Points), repairId);
            int lastLevel = repairUpgrade != null &&
                repairUpgrade.Cost != null ? repairUpgrade.Cost.Length : 0;
            if (lastLevel == 0)
                requirements.Add(ModLocalization.Get(
                    "LOC_PartTuningRestorerMax"));
            else if (GetBaseRepairLevel(upgradeSystem) < lastLevel)
                requirements.Add(string.Format(ModLocalization.Get(
                    "LOC_RepairSkillRestorerRequirement"), lastLevel));

            for (int skill = 1; skill <= SkillCount; skill++) {
                if (!IsSkillUnlocked(upgradeSystem, skill))
                    requirements.Add(GetSkillDisplayName(skill));
            }
            if (!IsEnabled)
                requirements.Insert(0,
                    ModLocalization.Get("LOC_PartTuningEnableSkills"));
            return string.Join("\n", requirements.ToArray());
        }

        private static UpgradeSystem GetUpgradeSystem()
        {
            GameManager manager = GlobalState.GameManager;
            if (manager == null)
                manager = Singleton<GameManager>.Instance;
            return manager != null ? manager.UpgradeSystem : null;
        }

        private static string GetSkillId(int skill)
        {
            return skill >= 1 && skill <= SkillIds.Length
                ? SkillIds[skill - 1] : null;
        }

        private static int GetSkillNumber(string id)
        {
            if (string.IsNullOrEmpty(id))
                return 0;
            for (int index = 0; index < SkillIds.Length; index++) {
                if (string.Equals(id, SkillIds[index],
                        StringComparison.Ordinal))
                    return index + 1;
            }
            return 0;
        }

        private static Upgrade CreateUpgrade(string id)
        {
            Upgrade upgrade = new Upgrade();
            upgrade.ID = id;
            Il2CppStructArray<int> costs = new Il2CppStructArray<int>(1);
            costs[0] = RepairSkillCost;
            upgrade.Cost = costs;
            Il2CppStructArray<bool> unlocked = new Il2CppStructArray<bool>(1);
            unlocked[0] = false;
            upgrade.Unlocked = unlocked;
            return upgrade;
        }

        private static Upgrade FindUpgrade(
            Il2CppSystem.Collections.Generic.List<Upgrade> upgrades,
            string id)
        {
            if (upgrades == null || string.IsNullOrEmpty(id))
                return null;
            for (int index = 0; index < upgrades.Count; index++) {
                Upgrade upgrade = upgrades[index];
                if (upgrade != null && string.Equals(upgrade.ID, id,
                        StringComparison.Ordinal))
                    return upgrade;
            }
            return null;
        }

        private static bool IsSkillUnlocked(UpgradeSystem upgradeSystem,
            int skill)
        {
            string id = GetSkillId(skill);
            if (upgradeSystem == null || id == null)
                return false;
            return upgradeSystem.IsUnlocked(id, 0, UpgradeType.Points);
        }

        internal static int GetBaseRepairLevel(UpgradeSystem upgradeSystem)
        {
            string id = ResolveBaseRepairUpgradeId(upgradeSystem);
            if (string.IsNullOrEmpty(id)) {
                if (!missingRepairUpgradeLogged) {
                    missingRepairUpgradeLogged = true;
                    ModLogger.Log(
                        "[RepairSkills] Native Repair skill was not found.",
                        Types.LoggingLevels.Warning);
                }
                return 0;
            }

            Il2CppStructArray<bool> unlocked = upgradeSystem.GetUnlocked(
                id, UpgradeType.Points);
            if (unlocked == null)
                return 0;
            int level = 0;
            for (int index = 0; index < unlocked.Length; index++) {
                if (unlocked[index])
                    level++;
            }
            return level;
        }

        private static string ResolveBaseRepairUpgradeId(
            UpgradeSystem upgradeSystem)
        {
            if (!string.IsNullOrEmpty(repairUpgradeId))
                return repairUpgradeId;
            if (upgradeSystem == null)
                return null;

            Il2CppSystem.Collections.Generic.List<Upgrade> upgrades =
                upgradeSystem.GetUpgrades(UpgradeType.Points);
            if (upgrades == null)
                return null;

            int bestScore = 0;
            for (int index = 0; index < upgrades.Count; index++) {
                Upgrade upgrade = upgrades[index];
                string id = upgrade != null ? upgrade.ID : null;
                if (IsCustomSkillId(id))
                    continue;
                int score = GetRepairUpgradeIdScore(id);
                if (score <= bestScore)
                    continue;
                bestScore = score;
                repairUpgradeId = id;
            }
            return repairUpgradeId;
        }

        private static int GetRepairUpgradeIdScore(string id)
        {
            if (string.IsNullOrEmpty(id))
                return 0;
            string normalized = id.Replace("_", string.Empty)
                .Replace("-", string.Empty).Replace(" ", string.Empty);
            if (normalized.IndexOf("chancetofix",
                    StringComparison.OrdinalIgnoreCase) >= 0)
                return 130;
            if (normalized.IndexOf("repair",
                    StringComparison.OrdinalIgnoreCase) >= 0)
                return 110;
            if (normalized.IndexOf("fix",
                    StringComparison.OrdinalIgnoreCase) >= 0)
                return 100;
            return 0;
        }

        private static UpgradeItem[] FindSpecializationUpgradeItems(
            Il2CppReferenceArray<UpgradeItem> items)
        {
            if (items == null)
                return null;

            UpgradeItem[] result = new UpgradeItem[SkillCount];
            for (int index = 0; index < items.Length; index++) {
                UpgradeItem item = items[index];
                int skill = item != null ? GetSkillNumber(item.UpgradeID) : 0;
                if (skill <= 0 || result[skill - 1] != null)
                    continue;
                result[skill - 1] = item;
            }

            for (int index = 0; index < result.Length; index++) {
                if (result[index] == null)
                    return null;
            }
            return result;
        }

        private static UpgradeItem[] FindMovementUpgradeItems(
            Il2CppReferenceArray<UpgradeItem> items)
        {
            if (items == null)
                return null;

            UpgradeItem[] result = new UpgradeItem[SkillCount];
            for (int index = 0; index < items.Length; index++) {
                UpgradeItem item = items[index];
                if (item == null || !string.Equals(item.UpgradeID,
                        "fast_movement", StringComparison.Ordinal))
                    continue;
                if (item.UpgradeLevel < 0 || item.UpgradeLevel >= SkillCount ||
                    result[item.UpgradeLevel] != null)
                    return null;
                result[item.UpgradeLevel] = item;
            }

            for (int index = 0; index < result.Length; index++) {
                if (result[index] == null)
                    return null;
            }
            return result;
        }

        internal static void RefreshSkillStatesAfterUnlock()
        {
            SkillsTab tab = activeSkillsTab;
            UpgradeSystem upgradeSystem = tab != null
                ? tab.upgradeSystem ?? GetUpgradeSystem()
                : null;
            if (!IsEnabled || tab == null || tab.upgradeItems == null ||
                upgradeSystem == null)
                return;

            ApplySkillStates(tab.upgradeItems, upgradeSystem);
            ApplyDescription(tab);
        }

        private static void ApplySkillStates(
            Il2CppReferenceArray<UpgradeItem> items,
            UpgradeSystem upgradeSystem)
        {
            if (items == null || upgradeSystem == null)
                return;
            for (int index = 0; index < items.Length; index++) {
                UpgradeItem item = items[index];
                if (item == null)
                    continue;
                item.UpgradeState = GetState(item, upgradeSystem);
                item.RefreshFrameColor();
                item.RefreshBackground();
            }
        }

        private static void ConfigureSkillItem(UpgradeItem item, int skill,
            Sprite sprite)
        {
            item.upgradeID = GetSkillId(skill);
            item.upgradeLevel = 0;
            item.lockedBy = null;
            item.relatedUpgrade =
                new Il2CppSystem.Collections.Generic.List<UpgradeItem>();

            if (item.icon != null) {
                item.icon.sprite = sprite;
                item.icon.overrideSprite = sprite;
            }
        }

        internal static string[] GetRequiredSkillIndicatorPaths(
            int requirementsMask)
        {
            int index = RepairabilityManager.GetSpecializationMask(
                requirementsMask) >> RepairabilityManager.SpecializationShift;
            if (index <= 0)
                return EmptyIndicatorPaths;

            string[] cached = SkillIndicatorPathsByMask[index];
            if (cached != null)
                return cached;

            List<string> paths = new List<string>(SkillCount);
            for (int skill = SkillCount; skill >= 1; skill--) {
                if ((requirementsMask & GetSkillMask(skill)) == 0)
                    continue;
                string path = GetSkillIndicatorPath(skill);
                if (!string.IsNullOrEmpty(path))
                    paths.Add(path);
            }
            cached = paths.ToArray();
            SkillIndicatorPathsByMask[index] = cached;
            return cached;
        }

        internal static string GetSkillIndicatorPath(int skill)
        {
            return skill >= 1 && skill <= SkillIndicatorPaths.Length
                ? SkillIndicatorPaths[skill - 1] : null;
        }

        internal static string GetRepairAvailabilityIndicatorPath(
            bool available)
        {
            return available
                ? RepairAvailableIndicatorPath
                : RepairUnavailableIndicatorPath;
        }

        private static string[] CreateSkillIndicatorPaths()
        {
            string[] paths = new string[SkillIndicatorFiles.Length];
            for (int index = 0; index < paths.Length; index++)
                paths[index] = CreateSkillIndicatorPath(
                    SkillIndicatorFiles[index]);
            return paths;
        }

        private static string CreateSkillIndicatorPath(string fileName)
        {
            return Path.Combine("Mods", "CMS21GameplayPlus",
                "SkillIndicators", fileName);
        }

        private static Sprite[] GetSkillSprites()
        {
            for (int index = 0; index < SkillSprites.Length; index++) {
                if (SkillSprites[index] != null)
                    continue;
                SkillSprites[index] = LoadSkillSprite(
                    SkillIndicatorPaths[index]);
                if (SkillSprites[index] == null)
                    return null;
            }
            return SkillSprites;
        }

        internal static Sprite LoadSkillSprite(string path)
        {
            try {
                if (!File.Exists(path))
                    return null;

                byte[] data = File.ReadAllBytes(path);
                if (data.Length == 0)
                    return null;

                Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32,
                    false);
                if (!ImageConversion.LoadImage(texture, data)) {
                    UnityEngine.Object.Destroy(texture);
                    return null;
                }

                texture.name = Path.GetFileNameWithoutExtension(path);
                texture.wrapMode = TextureWrapMode.Clamp;
                Sprite sprite = Sprite.Create(texture,
                    new Rect(0f, 0f, texture.width, texture.height),
                    new Vector2(0.5f, 0.5f), 100f);
                if (sprite != null)
                    sprite.name = texture.name;
                return sprite;
            } catch (Exception exception) {
                if (!skillIconFailureLogged) {
                    skillIconFailureLogged = true;
                    ModLogger.Log("[RepairSkills] Skill indicator loading failed." +
                        Environment.NewLine + exception,
                        Types.LoggingLevels.Warning);
                }
                return null;
            }
        }

        private static void LogSkillSetupFailure(string reason)
        {
            if (skillSetupFailureLogged)
                return;
            skillSetupFailureLogged = true;
            ModLogger.Log("[RepairSkills] Repair skills were not prepared: " +
                reason + ".", Types.LoggingLevels.Warning);
        }
    }

    [HarmonyPatch(typeof(UpgradeSystem), nameof(UpgradeSystem.Load))]
    internal static class RepairSkillsUpgradeLoadPatch
    {
        [HarmonyPrefix]
        private static void Prefix(UpgradeSystem __instance)
        {
            RepairSkillsFeature.EnsureUpgrades(__instance);
        }

        [HarmonyPostfix]
        private static void Postfix()
        {
            RepairSkillsFeature.InvalidateRepairCapabilityCache();
        }
    }

    [HarmonyPatch(typeof(UpgradeSystem), nameof(UpgradeSystem.LoadSave))]
    internal static class RepairSkillsUpgradeLoadSavePatch
    {
        [HarmonyPrefix]
        private static void Prefix(UpgradeSystem __instance)
        {
            RepairSkillsFeature.EnsureUpgrades(__instance);
        }

        [HarmonyPostfix]
        private static void Postfix()
        {
            RepairSkillsFeature.InvalidateRepairCapabilityCache();
        }
    }

    [HarmonyPatch]
    internal static class RepairSkillsTabPreparePatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(SkillsTab), "PrepareItems");
        }

        [HarmonyPrefix]
        private static void Prefix(SkillsTab __instance)
        {
            RepairSkillsFeature.PrepareSkillsTab(__instance);
        }

        [HarmonyPostfix]
        private static void Postfix(SkillsTab __instance)
        {
            RepairSkillsFeature.FinalizeSkillsTab(__instance);
        }
    }

    [HarmonyPatch(typeof(UpgradeItem), nameof(UpgradeItem.UpdateStateForSkills))]
    internal static class RepairSkillItemStatePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeItem __instance, UpgradeSystem __0)
        {
            if (__instance == null || !RepairSkillsFeature.IsEnabled)
                return true;

            __instance.UpgradeState =
                RepairSkillsFeature.GetState(__instance, __0);
            __instance.RefreshFrameColor();
            __instance.RefreshBackground();
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeSystem), nameof(UpgradeSystem.UnlockUpgrade))]
    internal static class RepairSkillUnlockPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeSystem __instance, string __0,
            int __1, UpgradeType __2)
        {
            if (!RepairSkillsFeature.IsEnabled || __2 != UpgradeType.Points)
                return true;
            return RepairSkillsFeature.CanUnlock(__0, __1, __instance);
        }

        [HarmonyPostfix]
        private static void Postfix(UpgradeType __2)
        {
            if (__2 != UpgradeType.Points)
                return;

            RepairSkillsFeature.InvalidateRepairCapabilityCache();
            RepairSkillsFeature.RefreshSkillStatesAfterUnlock();
            PartTuningFeature.OnRepairSkillsChanged();
        }
    }

    [HarmonyPatch]
    internal static class RepairSkillLocalizationPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(Localization),
                "GetLocalizedValue", new[] { typeof(string) });
        }

        [HarmonyPrefix]
        private static bool Prefix(string __0, ref string __result)
        {
            string value;
            if (!RepairSkillsFeature.TryGetNativeUpgradeLocalization(__0,
                    out value))
                return true;
            __result = value;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class RepairSkillDescriptionPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(SkillsTab),
                "UpdateDescriptionForSkill");
        }

        [HarmonyPostfix]
        private static void Postfix(SkillsTab __instance)
        {
            RepairSkillsFeature.ApplyDescription(__instance);
        }
    }

    [HarmonyPatch]
    internal static class RepairSkillSelectionDescriptionPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(SkillsTab), "OnSkillSelect");
        }

        [HarmonyPostfix]
        private static void Postfix(SkillsTab __instance)
        {
            RepairSkillsFeature.ApplyDescription(__instance);
        }
    }

    [HarmonyPatch]
    internal static class RepairSkillRepairListPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(RepairPartWindow),
                "GetItemsToRepair");
        }

        [HarmonyPostfix]
        private static void Postfix(ref Il2CppSystem.Collections.Generic.List<
            ChoosePartDownItem> __result)
        {
            RepairabilityManager.FilterDefaultRepairStationItems(__result);
            RepairSkillsFeature.MarkLockedRepairItems(__result);
        }
    }
    [HarmonyPatch(typeof(ItemHelper), nameof(ItemHelper.FillChoosePartDownItem))]
    internal static class RepairSkillRepairCardPatch
    {
        [HarmonyPostfix]
        private static void Postfix(ChoosePartDownItem __0, InventoryItem __1)
        {
            RepairSkillsFeature.ApplyRepairLockDescription(__1, __0);
        }
    }

    [HarmonyPatch]
    internal static class RepairSkillRepairSelectionPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(RepairPartWindow),
                "OnDownWindowItemChange");
        }

        [HarmonyPostfix]
        private static void Postfix(RepairPartWindow __instance,
            ChoosePartDownItem __0)
        {
            RepairSkillsFeature.ApplyRepairLockDescription(__instance, __0);
        }
    }

}
