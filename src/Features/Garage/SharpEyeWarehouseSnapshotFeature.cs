using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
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
    internal static class SharpEyeWarehouseSnapshotFeature
    {
        private const float PerfectConditionThreshold = 0.9999f;
        private const int MaximumWarehouseWaitFrames = 3600;
        private sealed class SnapshotItem
        {
            public string ExactId;
            public string NormalId;
            public float Condition;
            public int Size;
            public int Width;
            public int Profile;
            public int ET;
        }

        private static readonly List<SnapshotItem> WarehouseItems =
            new List<SnapshotItem>();
        private static readonly List<SnapshotItem> InventoryItems =
            new List<SnapshotItem>();
        private static int snapshotProfileId = int.MinValue;
        private static int refreshGeneration;

        internal static void BeginRefresh(int profileId)
        {
            if (!SharpEyeShoppingListFeature.IsModifiedSharpEyeEnabled ||
                !GlobalState.IsGarageSceneActive)
                return;

            if (snapshotProfileId != profileId) {
                WarehouseItems.Clear();
                InventoryItems.Clear();
                snapshotProfileId = profileId;
            }


            int generation = ++refreshGeneration;
            MelonCoroutines.Start(RefreshAfterGarageLoad(generation, profileId));
        }

        internal static void Refresh()
        {
            if (!SharpEyeShoppingListFeature.IsModifiedSharpEyeEnabled ||
                !GlobalState.IsGarageSceneActive)
                return;

            Warehouse warehouse = GetWarehouse();
            Inventory inventory = GetInventory();
            if (warehouse != null || inventory != null)
                Refresh(warehouse, inventory, GlobalState.LoadedProfileId);
        }

        internal static void SubtractWarehouse(object remainingObject)
        {
            if (!SharpEyeShoppingListFeature.IsModifiedSharpEyeEnabled)
                return;
            SubtractSnapshot(remainingObject, WarehouseItems,
                GetWarehouse() != null);
        }

        internal static void SubtractInventory(object remainingObject)
        {
            if (!SharpEyeShoppingListFeature.IsModifiedSharpEyeEnabled)
                return;
            SubtractSnapshot(remainingObject, InventoryItems,
                GlobalState.IsGarageSceneActive && GetInventory() != null);
        }

        private static void SubtractSnapshot(object remainingObject,
            List<SnapshotItem> snapshot, bool liveSourcePresent)
        {
            IDictionary remaining = remainingObject as IDictionary;
            if (remaining == null || remaining.Count == 0 ||
                liveSourcePresent ||
                snapshotProfileId != GlobalState.LoadedProfileId)
                return;

            for (int index = 0; index < snapshot.Count; index++)
                Consume(snapshot[index], remaining);
        }

        private static IEnumerator RefreshAfterGarageLoad(int generation,
            int profileId)
        {
            for (int frame = 0; frame < MaximumWarehouseWaitFrames; frame++) {
                if (generation != refreshGeneration ||
                    !GlobalState.IsGarageSceneActive ||
                    GlobalState.LoadedProfileId != profileId)
                    yield break;

                Warehouse warehouse = GetWarehouse();
                Inventory inventory = GetInventory();
                if (warehouse != null || inventory != null) {
                    Refresh(warehouse, inventory, profileId);
                    yield break;
                }

                yield return new WaitForFixedUpdate();
            }
        }

        private static void Refresh(Warehouse warehouse, Inventory inventory,
            int profileId)
        {
            try {
                List<SnapshotItem> warehouseSnapshot =
                    new List<SnapshotItem>();
                List<SnapshotItem> inventorySnapshot =
                    new List<SnapshotItem>();
                int unlocked = Math.Max(0,
                    Warehouse.amountOfUnlockedWarehouses);

                if (warehouse != null && warehouse.warehouseList != null) {
                    int itemWarehouses = Math.Min(unlocked,
                        warehouse.warehouseList.Count);
                    for (int warehouseIndex = 0;
                        warehouseIndex < itemWarehouses; warehouseIndex++) {
                        Il2CppSystem.Collections.Generic.List<Item> items =
                            warehouse.warehouseList[warehouseIndex];
                        if (items == null)
                            continue;
                        for (int index = 0; index < items.Count; index++)
                            AppendItem(items[index], warehouseSnapshot);
                    }
                }

                if (warehouse != null && warehouse.warehouseGroupList != null) {
                    int groupWarehouses = Math.Min(unlocked,
                        warehouse.warehouseGroupList.Count);
                    for (int warehouseIndex = 0;
                        warehouseIndex < groupWarehouses; warehouseIndex++) {
                        Il2CppSystem.Collections.Generic.List<GroupItem> groups =
                            warehouse.warehouseGroupList[warehouseIndex];
                        if (groups == null)
                            continue;
                        for (int index = 0; index < groups.Count; index++)
                            AppendGroup(groups[index], warehouseSnapshot);
                    }
                }

                AppendInventory(inventory, inventorySnapshot);

                WarehouseItems.Clear();
                WarehouseItems.AddRange(warehouseSnapshot);
                InventoryItems.Clear();
                InventoryItems.AddRange(inventorySnapshot);
                snapshotProfileId = profileId;
            } catch (Exception exception) {
                ModLogger.Log(
                    "[SharpEye] Failed to refresh warehouse snapshot." +
                    Environment.NewLine + exception,
                    Types.LoggingLevels.Error);
            }
        }

        private static void AppendInventory(Inventory inventory,
            List<SnapshotItem> snapshot)
        {
            if (inventory == null || snapshot == null)
                return;

            if (inventory.items != null) {
                for (int index = 0; index < inventory.items.Count; index++)
                    AppendItem(inventory.items[index], snapshot);
            }
            if (inventory.groups != null) {
                for (int index = 0; index < inventory.groups.Count; index++)
                    AppendGroup(inventory.groups[index], snapshot);
            }
        }


        private static void AppendGroup(GroupItem group,
            List<SnapshotItem> snapshot)
        {
            if (group == null)
                return;

            object values = ReadMember(group, "ItemList");
            VisitCollection(values, delegate(object value) {
                Item item = value as Item;
                if (item != null)
                    AppendItem(item, snapshot);
            });
        }

        private static void AppendItem(Item item,
            List<SnapshotItem> snapshot)
        {
            if (item == null || snapshot == null)
                return;

            string exactId = item.ID;
            string normalId = null;
            try {
                normalId = item.GetNormalID();
            } catch {
                normalId = item.NormalID;
            }
            if (string.IsNullOrEmpty(normalId))
                normalId = item.NormalID;
            if (string.IsNullOrEmpty(exactId) && string.IsNullOrEmpty(normalId))
                return;

            object wheelData = ReadMember(item, "WheelData") ?? item;
            snapshot.Add(new SnapshotItem {
                ExactId = exactId,
                NormalId = normalId,
                Condition = item.Condition,
                Size = ReadInt(wheelData, "Size"),
                Width = ReadInt(wheelData, "Width"),
                Profile = ReadInt(wheelData, "Profile"),
                ET = ReadInt(wheelData, "ET")
            });
        }

        private static void Consume(SnapshotItem item, IDictionary remaining)
        {
            if (item == null || item.Condition < PerfectConditionThreshold)
                return;

            object key = FindMatchingKey(item, item.ExactId, remaining);
            if (key == null && !string.IsNullOrEmpty(item.NormalId) &&
                !string.Equals(item.NormalId, item.ExactId,
                    StringComparison.OrdinalIgnoreCase)) {
                key = FindMatchingKey(item, item.NormalId, remaining);
            }
            if (key == null)
                return;

            int value = Convert.ToInt32(remaining[key],
                CultureInfo.InvariantCulture);
            if (value > 0)
                remaining[key] = value - 1;
        }

        private static object FindMatchingKey(SnapshotItem item, string id,
            IDictionary remaining)
        {
            if (string.IsNullOrEmpty(id))
                return null;

            foreach (object key in remaining.Keys) {
                if (key == null)
                    continue;
                int value = Convert.ToInt32(remaining[key],
                    CultureInfo.InvariantCulture);
                if (value <= 0 || !string.Equals(ReadString(key, "Id"), id,
                    StringComparison.OrdinalIgnoreCase))
                    continue;
                if (Matches(item, key))
                    return key;
            }
            return null;
        }

        private static bool Matches(SnapshotItem item, object key)
        {
            string kind = Convert.ToString(ReadMember(key, "Kind"),
                CultureInfo.InvariantCulture);
            if (string.Equals(kind, "Part", StringComparison.Ordinal))
                return true;
            if (item.Size != ReadInt(key, "Size"))
                return false;
            if (string.Equals(kind, "Rim", StringComparison.Ordinal))
                return item.ET == ReadInt(key, "ET");
            return item.Width == ReadInt(key, "Width") &&
                item.Profile == ReadInt(key, "Profile");
        }

        private static Warehouse GetWarehouse()
        {
            GameManager manager = Singleton<GameManager>.Instance;
            return manager != null ? manager.Warehouse : null;
        }

        private static Inventory GetInventory()
        {
            GameManager manager = Singleton<GameManager>.Instance;
            return manager != null ? manager.Inventory : null;
        }

        private static void VisitCollection(object collection,
            Action<object> visitor)
        {
            if (collection == null || visitor == null)
                return;

            IEnumerable enumerable = collection as IEnumerable;
            if (enumerable != null) {
                foreach (object value in enumerable)
                    visitor(value);
                return;
            }

            int count = GetCollectionCount(collection);
            for (int index = 0; index < count; index++)
                visitor(GetCollectionItem(collection, index));
        }

        private static int GetCollectionCount(object collection)
        {
            object value = ReadMember(collection, "Count");
            if (value == null)
                return 0;
            try {
                return Convert.ToInt32(value, CultureInfo.InvariantCulture);
            } catch {
                return 0;
            }
        }

        private static object GetCollectionItem(object collection, int index)
        {
            if (collection == null)
                return null;
            try {
                PropertyInfo property = collection.GetType().GetProperty(
                    "Item", BindingFlags.Instance | BindingFlags.Public |
                    BindingFlags.NonPublic);
                if (property != null)
                    return property.GetValue(collection, new object[] { index });
            } catch {
            }
            return null;
        }

        private static object ReadMember(object value, string name)
        {
            if (value == null || string.IsNullOrEmpty(name))
                return null;
            try {
                Type type = value.GetType();
                PropertyInfo property = type.GetProperty(name,
                    BindingFlags.Instance | BindingFlags.Public |
                    BindingFlags.NonPublic);
                if (property != null)
                    return property.GetValue(value, null);
                FieldInfo field = type.GetField(name, BindingFlags.Instance |
                    BindingFlags.Public | BindingFlags.NonPublic);
                return field != null ? field.GetValue(value) : null;
            } catch {
                return null;
            }
        }


        private static string ReadString(object value, string name)
        {
            object result = ReadMember(value, name);
            return result != null ? result.ToString() : null;
        }

        private static int ReadInt(object value, string name)
        {
            object result = ReadMember(value, name);
            if (result == null)
                return 0;
            try {
                return Convert.ToInt32(Math.Round(Convert.ToDouble(result,
                    CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
            } catch {
                return 0;
            }
        }

    }

    [HarmonyPatch]
    internal static class SharpEyeWarehouseSnapshotGarageInitPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(SharpEyeShoppingListFeature),
                "OnGarageSceneInitialized");
        }

        private static void Postfix(object[] __args)
        {
            if (__args == null || __args.Length == 0)
                return;
            try {
                SharpEyeWarehouseSnapshotFeature.BeginRefresh(
                    Convert.ToInt32(__args[0], CultureInfo.InvariantCulture));
            } catch {
            }
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeWarehouseSnapshotRebuildPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(WarehouseMountSourceFeature),
                "RebuildCache");
        }

        private static void Postfix()
        {
            SharpEyeWarehouseSnapshotFeature.Refresh();
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeWarehouseSnapshotWindowClosePatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(WarehouseMountSourceFeature),
                "WarehouseWindowHidePostfix");
        }

        private static void Postfix()
        {
            SharpEyeWarehouseSnapshotFeature.Refresh();
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeWarehouseSnapshotItemRemovalPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(WarehouseMountSourceFeature),
                "RemoveWarehouseItem");
        }

        private static void Postfix()
        {
            SharpEyeWarehouseSnapshotFeature.Refresh();
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeWarehouseSnapshotGroupRemovalPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(WarehouseMountSourceFeature),
                "RemoveWarehouseGroup");
        }

        private static void Postfix()
        {
            SharpEyeWarehouseSnapshotFeature.Refresh();
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeWarehouseSnapshotSubtractPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(SharpEyeShoppingListFeature),
                "SubtractPerfectWarehouseParts");
        }

        private static void Postfix(object[] __args)
        {
            if (__args != null && __args.Length > 0)
                SharpEyeWarehouseSnapshotFeature.SubtractWarehouse(__args[0]);
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeInventorySnapshotSubtractPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(SharpEyeShoppingListFeature),
                "SubtractPerfectInventoryParts");
        }

        private static void Postfix(object[] __args)
        {
            if (__args != null && __args.Length > 0)
                SharpEyeWarehouseSnapshotFeature.SubtractInventory(__args[0]);
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeInventorySnapshotItemAddedPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(WarehouseMountSourceFeature),
                "ObserveInventoryItemAdded");
        }

        private static void Postfix()
        {
            SharpEyeWarehouseSnapshotFeature.Refresh();
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeInventorySnapshotItemDeletedPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(WarehouseMountSourceFeature),
                "ObserveInventoryItemDeleted");
        }

        private static void Postfix()
        {
            SharpEyeWarehouseSnapshotFeature.Refresh();
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeInspectionModeBadgeFallbackPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(SharpEyeShoppingListFeature),
                "FindInspectionModeBadgeRect");
        }

        private static bool Prefix(ref RectTransform __result)
        {
            if (!SharpEyeShoppingListFeature.IsModifiedSharpEyeEnabled)
                return true;
            if (!GlobalState.IsJunkyardSceneActive &&
                !GlobalState.IsBarnSceneActive)
                return true;
            __result = null;
            return false;
        }
    }
}
