using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

#if NET6_0_OR_GREATER
using Il2Cpp;
using Il2CppCMS.Containers;
using Il2CppCMS.UI;
using Il2CppCMS.UI.Helpers;
using Il2CppCMS.UI.Windows;
#else
using CMS;
using CMS.Containers;
using CMS.UI;
using CMS.UI.Helpers;
using CMS.UI.Windows;
#endif

namespace Cms21GameplayPlus
{
    internal static class PartTuningBrakeDiscMountFeature
    {
        private static readonly string[] TunedBrakeDiscIds = {
            "tarczaWentylowana_1B",
            "tarczaWentylowana_2",
            "tarczaWentylowana_2B",
            "tarczaWentylowana_3",
            "tarczaWentylowana_3B",
            "tarczaWentylowana_4",
            "tarczaWentylowana_4B",
            "tarczaWentylowana_5"
        };

        internal static void ExpandMatches(Inventory inventory, string query,
            ref Il2CppSystem.Collections.Generic.List<BaseItem> result)
        {
            bool isBrakeDiscSlot = string.Equals(query, "tarczaHamulcowa_1",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(query, "tarczaWentylowana_1",
                    StringComparison.OrdinalIgnoreCase);
            if (!GlobalState.IsGarageSceneActive || !isBrakeDiscSlot ||
                inventory == null)
                return;

            if (result == null)
                result = new Il2CppSystem.Collections.Generic.List<BaseItem>();
            HashSet<long> included = new HashSet<long>();
            foreach (BaseItem entry in result) {
                Item item = entry != null ? entry.TryCast<Item>() : null;
                if (item != null)
                    included.Add(item.UID);
            }

            foreach (Item item in inventory.GetItems()) {
                if (item == null || !included.Add(item.UID))
                    continue;
                bool isTunedBrakeDisc = false;
                foreach (string id in TunedBrakeDiscIds) {
                    if (string.Equals(item.ID, id,
                            StringComparison.OrdinalIgnoreCase)) {
                        isTunedBrakeDisc = true;
                        break;
                    }
                }
                if (isTunedBrakeDisc)
                    result.Add(item);
            }
        }
    }

    [HarmonyPatch(typeof(Inventory), nameof(Inventory.GetItems),
        new Type[] { typeof(string) })]
    internal static class PartTuningBrakeDiscMountPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Inventory __instance, string __0,
            ref Il2CppSystem.Collections.Generic.List<BaseItem> __result)
        {
            PartTuningBrakeDiscMountFeature.ExpandMatches(__instance, __0,
                ref __result);
        }
    }
}
