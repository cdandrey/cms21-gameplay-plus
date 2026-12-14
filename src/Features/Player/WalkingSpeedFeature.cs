using HarmonyLib;

#if NET6_0_OR_GREATER
using Il2CppCMS.UI.Logic;
using Il2CppCMS.UI.Logic.Upgrades;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#else
using CMS.UI.Logic;
using CMS.UI.Logic.Upgrades;
using UnhollowerBaseLib;
#endif

namespace Cms21GameplayPlus
{
    internal static class WalkingSpeedFeature
    {
        private const string NativeUpgradeId = "fast_movement";
        private const int NativeLevelCount = 6;

        internal static bool TryGetUnlocked(string upgradeId, int level,
            UpgradeType upgradeType, out bool unlocked)
        {
            unlocked = false;
            if (!IsTargetUpgrade(upgradeId, upgradeType))
                return false;

            int configuredLevel = GetConfiguredLevel();
            unlocked = level >= 0 && level < configuredLevel;
            return true;
        }

        internal static bool TryGetUnlockedLevels(string upgradeId,
            UpgradeType upgradeType, out Il2CppStructArray<bool> unlocked)
        {
            unlocked = null;
            if (!IsTargetUpgrade(upgradeId, upgradeType))
                return false;

            int configuredLevel = GetConfiguredLevel();
            unlocked = new Il2CppStructArray<bool>(NativeLevelCount);
            for (int index = 0; index < NativeLevelCount; index++)
                unlocked[index] = index < configuredLevel;
            return true;
        }

        private static bool IsTargetUpgrade(string upgradeId,
            UpgradeType upgradeType)
        {
            return RepairSkillsFeature.IsEnabled &&
                Main.SettingsEntry.Value.walkingSpeedLevel !=
                    WalkingSpeedLevel.Level0 &&
                upgradeType == UpgradeType.Points &&
                string.Equals(upgradeId, NativeUpgradeId,
                    System.StringComparison.Ordinal);
        }

        private static int GetConfiguredLevel()
        {
            WalkingSpeedLevel level = Main.SettingsEntry != null
                ? Main.SettingsEntry.Value.walkingSpeedLevel
                : WalkingSpeedLevel.Level0;
            int value = (int)level;
            if (value < 0)
                return 0;
            return value > NativeLevelCount ? NativeLevelCount : value;
        }
    }

    [HarmonyPatch]
    internal static class WalkingSpeedIsUnlockedPatch
    {
        private static System.Reflection.MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UpgradeSystem), "IsUnlocked",
                new[] { typeof(string), typeof(int), typeof(UpgradeType) });
        }

        [HarmonyPrefix]
        private static bool Prefix(UpgradeSystem __instance, string __0,
            int __1, UpgradeType __2, ref bool __result)
        {
            if (RepairSkillsFeature.UseMountSpeedForPartRemoval(__0, __2)) {
                __result = __instance.IsUnlocked(RepairSkillsFeature.MountUpgradeId,
                    __1, __2);
                return false;
            }
            bool unlocked;
            if (!WalkingSpeedFeature.TryGetUnlocked(__0, __1, __2,
                    out unlocked))
                return true;

            __result = unlocked;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class WalkingSpeedGetUnlockedPatch
    {
        private static System.Reflection.MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UpgradeSystem), "GetUnlocked",
                new[] { typeof(string), typeof(UpgradeType) });
        }

        [HarmonyPrefix]
        private static bool Prefix(UpgradeSystem __instance, string __0,
            UpgradeType __1, ref Il2CppStructArray<bool> __result)
        {
            if (RepairSkillsFeature.UseMountSpeedForPartRemoval(__0, __1)) {
                __result = __instance.GetUnlocked(RepairSkillsFeature.MountUpgradeId,
                    __1);
                return false;
            }
            Il2CppStructArray<bool> unlocked;
            if (!WalkingSpeedFeature.TryGetUnlockedLevels(__0, __1,
                    out unlocked))
                return true;

            __result = unlocked;
            return false;
        }
    }
}
