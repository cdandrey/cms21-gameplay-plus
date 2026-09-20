using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

#if NET6_0_OR_GREATER
using Il2Cpp;
using Il2CppCMS.UI;
using Il2CppCMS.UI.Windows;
#else
using CMS;
using CMS.UI;
using CMS.UI.Windows;
#endif

namespace Cms21GameplayPlus
{
    internal static class WelderRepairStationFeature
    {
        private const string RepairTableAction = "#repairTableParts";
        private const string BodyRepairTableAction = "#repairTableBody";
        private const float WelderTargetX = -13.65994f;
        private const float WelderTargetZ = -3.422955f;
        private const float WelderTargetYaw = 64.54105f;

        private static bool welderPlacementApplied;
        private static bool welderRepairWindowActive;
        private static int welderRepairAttempt;
        private static string activeWelderSfx;

        internal static void RememberMouseOver(string action)
        {
            EnsureWelderPlacement();
            if (!string.Equals(action, RepairTableAction,
                    StringComparison.Ordinal) &&
                !string.Equals(action, BodyRepairTableAction,
                    StringComparison.Ordinal))
                return;

            DeactivateWelderRepairWindow();
            RepairabilityManager.SetActiveRepairStation(RepairStation.Default);
        }

        internal static bool IsWelderOnDefaultPosition(
            ToolsMoveManager manager)
        {
            return RepairabilityManager.RepairStationRoutingActive &&
                manager != null && manager.IsOnDefaultPosition(
                    IOSpecialType.Welder);
        }

        internal static void EnableWelderRepairUse(ToolsMoveManager manager,
            IOSpecialType tool, ref bool available)
        {
            if (!available && tool == IOSpecialType.Welder &&
                IsWelderOnDefaultPosition(manager))
                available = true;
        }

        internal static bool HandleWelderRepairOption(PieMenuController menu)
        {
            if (!IsWelderOnDefaultPosition(menu) || !IsWelderRootMenu(menu))
                return false;

            menu.Hide(false);
            DeactivateWelderRepairWindow();
            welderRepairWindowActive = true;
            RepairabilityManager.SetActiveRepairStation(RepairStation.Welder);
            WindowManager.Instance.ShowAfterFrame(WindowID.RepairPart);
            return true;
        }

        internal static void UpdateWelderUseTitle(PieMenuController menu,
            ref string title)
        {
            if (IsWelderOnDefaultPosition(menu) && IsWelderRootMenu(menu) &&
                menu.CurrOption == 1)
                title = ModLocalization.Get("LOC_WelderRepairUse");
        }

        internal static void StartWelderRepairSound()
        {
            if (!welderRepairWindowActive)
                return;

            ++welderRepairAttempt;
            ToolsMoveManager manager = ToolsMoveManager.Get();
            WelderLogic welder = manager != null ? manager.WelderLogic : null;
            SoundManager soundManager = SoundManager.Get();
            if (welder == null || soundManager == null ||
                string.IsNullOrEmpty(welder.sfx))
                return;

            activeWelderSfx = welder.sfx;
            soundManager.StopSFX(activeWelderSfx);
            soundManager.PlaySFX(activeWelderSfx);
        }

        internal static void FinishWelderRepairSound()
        {
            if (!welderRepairWindowActive ||
                string.IsNullOrEmpty(activeWelderSfx))
                return;

            int attempt = welderRepairAttempt;
            MelonLoader.MelonCoroutines.Start(
                StopWelderRepairSoundAfterDelay(attempt));
        }

        internal static bool AllowRepairSound(object[] args)
        {
            if (!welderRepairWindowActive)
                return true;

            for (int index = 0; index < args.Length; ++index) {
                string sfx = args[index] as string;
                if (sfx != null && string.Equals(sfx, activeWelderSfx,
                        StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        internal static void RepairWindowHidden(bool hidden)
        {
            if (hidden)
                DeactivateWelderRepairWindow();
        }

        private static IEnumerator StopWelderRepairSoundAfterDelay(
            int attempt)
        {
            yield return new UnityEngine.WaitForSecondsRealtime(1f);
            if (attempt == welderRepairAttempt)
                StopWelderRepairSound();
        }

        private static void DeactivateWelderRepairWindow()
        {
            welderRepairWindowActive = false;
            ++welderRepairAttempt;
            StopWelderRepairSound();
        }

        private static void StopWelderRepairSound()
        {
            if (string.IsNullOrEmpty(activeWelderSfx))
                return;

            SoundManager soundManager = SoundManager.Get();
            if (soundManager != null)
                soundManager.StopSFX(activeWelderSfx);
            activeWelderSfx = null;
        }

        private static void EnsureWelderPlacement()
        {
            if (welderPlacementApplied ||
                !RepairabilityManager.RepairStationRoutingActive ||
                !GlobalState.IsGarageSceneActive)
                return;

            ToolsMoveManager manager = ToolsMoveManager.Get();
            if (manager == null || manager.Welder == null)
                return;

            Vector3 position = new Vector3(WelderTargetX,
                manager.welderDefaultPosition.y, WelderTargetZ);
            manager.welderDefaultPosition = position;
            manager.Welder.position = position;

            Vector3 eulerAngles = manager.Welder.eulerAngles;
            eulerAngles.y = WelderTargetYaw;
            manager.Welder.eulerAngles = eulerAngles;
            welderPlacementApplied = true;
        }

        private static bool IsWelderMenu(PieMenuController menu)
        {
            return menu != null && menu.GameScript != null &&
                menu.GameScript.MachineOnMouseOverType == IOSpecialType.Welder;
        }

        private static bool IsWelderRootMenu(PieMenuController menu)
        {
            return IsWelderMenu(menu) && menu.AmountOfIcons == 2;
        }

        private static bool IsWelderOnDefaultPosition(
            PieMenuController menu)
        {
            return IsWelderMenu(menu) &&
                IsWelderOnDefaultPosition(ToolsMoveManager.Get());
        }
    }

    [HarmonyPatch(typeof(GameScript), "SetIOMouseOver")]
    internal static class WelderRepairStationMouseOverPatch
    {
        [HarmonyPrefix]
        private static void Prefix(UnityEngine.GameObject __0, ref string __1)
        {
            WelderRepairStationFeature.RememberMouseOver(__1);
            RepairStationTablesFeature.HandleMouseOver(__0, ref __1);
            MinigameBypassFeature.RememberRepairAction(__1);
        }
    }

    [HarmonyPatch(typeof(ToolsMoveManager),
        nameof(ToolsMoveManager.CanUseEquipment))]
    internal static class WelderRepairStationAvailabilityPatch
    {
        [HarmonyPostfix]
        private static void Postfix(ToolsMoveManager __instance,
            IOSpecialType __0, ref bool __result)
        {
            WelderRepairStationFeature.EnableWelderRepairUse(__instance, __0,
                ref __result);
        }
    }

    [HarmonyPatch]
    internal static class WelderRepairStationUsePatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(PieMenuController),
                "_GetOnClick_b__72_74", Type.EmptyTypes);
        }

        [HarmonyPrefix]
        private static bool Prefix(PieMenuController __instance,
            ref bool __result)
        {
            if (!WelderRepairStationFeature.HandleWelderRepairOption(
                    __instance))
                return true;

            __result = true;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class WelderRepairStationTitlePatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(PieMenuController),
                "SetTextAnchor", new Type[] { typeof(string), typeof(string) });
        }

        [HarmonyPrefix]
        private static void Prefix(PieMenuController __instance,
            ref string __0)
        {
            WelderRepairStationFeature.UpdateWelderUseTitle(__instance,
                ref __0);
        }
    }

    [HarmonyPatch(typeof(RepairPartWindow), "StartMiniGame")]
    internal static class WelderRepairStationRepairSoundPatch
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            RepairStationSoundFeature.StartRepairSound();
            WelderRepairStationFeature.StartWelderRepairSound();
        }
    }

    [HarmonyPatch(typeof(RepairPartWindow), "ProcessGameResult")]
    internal static class WelderRepairStationRepairSoundStopPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            RepairStationSoundFeature.FinishRepairSound();
            WelderRepairStationFeature.FinishWelderRepairSound();
        }
    }

    [HarmonyPatch(typeof(RepairPartWindow), "CancelMiniGameAction")]
    internal static class WelderRepairStationRepairSoundCancelPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            RepairStationSoundFeature.CancelRepairSound();
            WelderRepairStationFeature.FinishWelderRepairSound();
        }
    }

    [HarmonyPatch]
    internal static class WelderRepairStationDefaultSoundPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(SoundManager), "PlaySFX",
                new Type[] { typeof(string) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlaySFXOnGamepad", new Type[] { typeof(string) });
            yield return AccessTools.Method(typeof(SoundManager), "PlaySFX",
                new Type[] { typeof(string), typeof(UnityEngine.Vector3) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlaySFXCopyProperties", new Type[] { typeof(string),
                    typeof(UnityEngine.Vector3) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlaySFXOneShot", new Type[] { typeof(string) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlaySFXOneShot", new Type[] { typeof(string),
                    typeof(float) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlayOneShotRandom", new Type[] { typeof(int) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlayRandom", new Type[] { typeof(int) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlayRandom", new Type[] { typeof(int),
                    typeof(UnityEngine.Vector3) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlayRandomOnGamepad", new Type[] { typeof(int) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlayLoopSFX", new Type[] { typeof(UnityEngine.GameObject),
                    typeof(string), typeof(float), typeof(float) });
        }

        [HarmonyPrefix]
        private static bool Prefix(object[] __args)
        {
            return WelderRepairStationFeature.AllowRepairSound(__args) &&
                RepairStationSoundFeature.AllowDefaultRepairSound(__args);
        }
    }

    [HarmonyPatch(typeof(RepairPartWindow), "Hide")]
    internal static class WelderRepairStationRepairWindowHidePatch
    {
        [HarmonyPostfix]
        private static void Postfix(bool __result)
        {
            RepairStationSoundFeature.RepairWindowHidden(__result);
            WelderRepairStationFeature.RepairWindowHidden(__result);
        }
    }
}
