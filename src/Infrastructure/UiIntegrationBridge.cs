using System;
using System.Reflection;
using UnityEngine;

#if NET6_0_OR_GREATER
using Il2CppCMS.Containers;
#else
using CMS.Containers;
#endif

namespace Cms21GameplayPlus
{
    internal static class UiIntegrationBridge
    {
        private const string UiAssemblyName = "CMS21UIPlus";
        private static MethodInfo notifyItemRemoved;
        private static MethodInfo notifyGroupRemoved;
        private static MethodInfo setBrakeDrumRepairable;
        private static MethodInfo updateExternalIndicators;
        private static bool cacheMethodsResolved;
        private static bool repairabilityMethodResolved;
        private static bool externalIndicatorsMethodResolved;

        public static void NotifyItemRemoved(Item item)
        {
            if (item == null)
                return;
            EnsureCacheMethods();
            InvokeSafely(notifyItemRemoved, item);
        }

        public static void NotifyGroupRemoved(GroupItem group)
        {
            if (group == null)
                return;
            EnsureCacheMethods();
            InvokeSafely(notifyGroupRemoved, group);
        }

        public static void SyncBrakeDrumRepairability(bool repairable)
        {
            EnsureRepairabilityMethod();
            InvokeSafely(setBrakeDrumRepairable, repairable);
        }

        public static void UpdateExternalIndicators(Transform inspectorRoot,
            string itemId)
        {
            if (inspectorRoot == null || string.IsNullOrEmpty(itemId))
                return;
            EnsureExternalIndicatorsMethod();
            InvokeSafely(updateExternalIndicators, inspectorRoot, itemId);
        }

        private static void EnsureCacheMethods()
        {
            if (cacheMethodsResolved)
                return;

            cacheMethodsResolved = true;
            try {
                Type cacheType = Type.GetType(
                    "Cms21UiPlus.OwnedPartCache, " + UiAssemblyName, false);
                if (cacheType == null)
                    return;

                notifyItemRemoved = cacheType.GetMethod("NotifyItemRemoved",
                    BindingFlags.Public | BindingFlags.Static);
                notifyGroupRemoved = cacheType.GetMethod("NotifyGroupRemoved",
                    BindingFlags.Public | BindingFlags.Static);
            } catch (Exception exception) {
                ModLogger.Log("[UIIntegration] UI+ cache API lookup failed." +
                    Environment.NewLine + exception, Types.LoggingLevels.Warning);
            }
        }

        private static void EnsureRepairabilityMethod()
        {
            if (repairabilityMethodResolved)
                return;

            repairabilityMethodResolved = true;
            try {
                Type rulesType = Type.GetType(
                    "Cms21UiPlus.PartRepairabilityRules, " + UiAssemblyName,
                    false);
                if (rulesType == null)
                    return;

                setBrakeDrumRepairable = rulesType.GetMethod(
                    "SetBrakeDrumRepairable",
                    BindingFlags.Public | BindingFlags.Static);
            } catch (Exception exception) {
                ModLogger.Log("[UIIntegration] UI+ repairability API lookup failed." +
                    Environment.NewLine + exception, Types.LoggingLevels.Warning);
            }
        }

        private static void EnsureExternalIndicatorsMethod()
        {
            if (externalIndicatorsMethodResolved)
                return;

            externalIndicatorsMethodResolved = true;
            try {
                Type indicatorsType = Type.GetType(
                    "Cms21UiPlus.MountPartCardIndicatorsFeature, " +
                        UiAssemblyName, false);
                if (indicatorsType == null)
                    return;

                updateExternalIndicators = indicatorsType.GetMethod(
                    "UpdateExternalIndicators",
                    BindingFlags.Public | BindingFlags.Static);
            } catch (Exception exception) {
                ModLogger.Log("[UIIntegration] UI+ card API lookup failed." +
                    Environment.NewLine + exception, Types.LoggingLevels.Warning);
            }
        }

        private static void InvokeSafely(MethodInfo method,
            params object[] values)
        {
            if (method == null)
                return;
            try {
                method.Invoke(null, values);
            } catch (Exception exception) {
                ModLogger.Log("[UIIntegration] Optional UI integration call failed." +
                    Environment.NewLine + exception, Types.LoggingLevels.Warning);
            }
        }
    }
}
