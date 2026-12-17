using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

#if NET6_0_OR_GREATER
using Il2Cpp;
using Il2CppCMS.Containers;
using Il2CppCMS.Extensions;
using Il2CppCMS.UI;
using Il2CppCMS.UI.Description;
using Il2CppCMS.UI.Logic;
#else
using CMS;
using CMS.Containers;
using CMS.Extensions;
using CMS.UI;
using CMS.UI.Description;
using CMS.UI.Logic;
#endif

namespace Cms21GameplayPlus
{
    internal static partial class SharpEyeShoppingListFeature
    {
        private const float PerfectConditionThreshold = 0.9999f;
        private const float CustomExamineBaseHoldSeconds = 1.00f;
        private const float CustomExamineMinimumHoldSeconds = 0.05f;
        private const float CustomShoppingListHoldSeconds = 0.55f;
        private const float CursorVisualCompletionScale = 1.05f;
        private const int MaximumInspectionSkillLevel = 6;
        private const int BodyMaskMarkerIndex = 0;
        private const int BodyMaskExaminedIndex = 1;
        private const int BodyMaskConditionIndex = 2;
        private const int BodyMaskConditionBits = 7;
        private const int BodyMaskLength = BodyMaskConditionIndex + BodyMaskConditionBits;
        private const int BodyConditionPercent = 100;

        internal static bool IsModifiedSharpEyeEnabled
        {
            get {
                return Main.SettingsEntry != null &&
                    Main.SettingsEntry.Value.modifiedSharpEyeSkill;
            }
        }

        private enum PurchaseKind
        {
            Part,
            Tire,
            Rim
        }

        private enum InspectionSystemGroup
        {
            None,
            RadiatorAndAirFilter,
            ReservoirsAndFuelTank,
            Electrical,
            Exhaust,
            FrontChassis,
            RearChassis
        }

        private sealed class PurchaseKey : IEquatable<PurchaseKey>
        {
            public readonly string Id;
            public readonly PurchaseKind Kind;
            public readonly int Size;
            public readonly int Width;
            public readonly int Profile;
            public readonly int ET;

            public PurchaseKey(string id, PurchaseKind kind, int size = 0,
                int width = 0, int profile = 0, int et = 0)
            {
                Id = string.IsNullOrEmpty(id) ? string.Empty : id.Trim();
                Kind = kind;
                Size = size;
                Width = width;
                Profile = profile;
                ET = et;
            }

            public bool Equals(PurchaseKey other)
            {
                if (ReferenceEquals(other, null))
                    return false;
                return Kind == other.Kind && Size == other.Size &&
                    Width == other.Width && Profile == other.Profile &&
                    ET == other.ET && string.Equals(Id, other.Id,
                        StringComparison.OrdinalIgnoreCase);
            }

            public override bool Equals(object obj)
            {
                return Equals(obj as PurchaseKey);
            }

            public override int GetHashCode()
            {
                unchecked {
                    int hash = Id != null ?
                        StringComparer.OrdinalIgnoreCase.GetHashCode(Id) : 0;
                    hash = (hash * 397) ^ (int)Kind;
                    hash = (hash * 397) ^ Size;
                    hash = (hash * 397) ^ Width;
                    hash = (hash * 397) ^ Profile;
                    hash = (hash * 397) ^ ET;
                    return hash;
                }
            }
        }

        private sealed class VehicleCacheIdentity
        {
            public CarLoader Loader;
            public Transform Root;
            public string Model;
        }

        [DataContract]
        private sealed class InspectionUserData
        {
            public InspectionUserData() { }

            [DataMember]
            public Dictionary<string, Dictionary<string, string>> BodyInspection =
                new Dictionary<string, Dictionary<string, string>>();
        }

        private static readonly ProfileUserData<InspectionUserData> InspectionData =
            new ProfileUserData<InspectionUserData>();

        internal static void SaveInspectionUserData()
        {
            InspectionData.Save();
        }

        private sealed class BodyPartSlot
        {
            public int Index;
            public object Part;
            public string Name;
            public string Id;
            public bool ForceUnmounted;
            public bool MissingWithoutPartExamined;
            public InteractiveObject InteriorTarget;
        }

        private sealed class BodyMountBinding
        {
            public int Id;
            public CarLoader Loader;
            public Transform Root;
            public BodyPartSlot Slot;
            public CarPart Part;
            public InteractiveObject Interactive;
            public Il2CppSystem.Action Previous;
            public Il2CppSystem.Action Callback;
        }

        private sealed class BodySelectionSurface
        {
            public Collider Collider;
            public InteractiveObject Target;
            public BodyPartSlot Slot;
        }

        private sealed class WheelSpec
        {
            public string RimId;
            public string TireId;
            public int Size;
            public int Width;
            public int Profile;
            public int ET;
        }

        private static readonly Dictionary<PurchaseKey, int> ObservedShopList =
            new Dictionary<PurchaseKey, int>();
        private static readonly Dictionary<string, bool> PurchasablePartCache =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, List<string>> SystemSpecificationPartIdsCache =
            new Dictionary<int, List<string>>();
        private static readonly Dictionary<int, List<PartScript>> SystemWheelPartsCache =
            new Dictionary<int, List<PartScript>>();
        private static readonly Dictionary<int, List<PartScript>> SystemPartsCache =
            new Dictionary<int, List<PartScript>>();
        private static readonly Dictionary<int, HashSet<int>> LoaderPartInstanceIds =
            new Dictionary<int, HashSet<int>>();
        private static readonly Dictionary<int, HashSet<int>> MissingSystemFallback =
            new Dictionary<int, HashSet<int>>();
        private static readonly Dictionary<int, VehicleCacheIdentity> VehicleCacheIdentities =
            new Dictionary<int, VehicleCacheIdentity>();
        private static readonly Dictionary<int, VehicleCacheIdentity> SystemCacheOwners =
            new Dictionary<int, VehicleCacheIdentity>();
        private static readonly Dictionary<int, BodyMountBinding> PendingBodyMounts =
            new Dictionary<int, BodyMountBinding>();
        private static readonly Dictionary<int, List<BodyPartSlot>> BodyPartsCache =
            new Dictionary<int, List<BodyPartSlot>>();
        private static readonly Dictionary<int, List<InteractiveObject>> BodyHighlightTargetsCache =
            new Dictionary<int, List<InteractiveObject>>();
        private static readonly Dictionary<int, List<BodySelectionSurface>> BodySelectionSurfacesCache =
            new Dictionary<int, List<BodySelectionSurface>>();
        private static readonly Dictionary<int, List<InteractiveObject>> InspectionSystemsCache =
            new Dictionary<int, List<InteractiveObject>>();
        private static readonly Dictionary<int, string> SystemNameCache =
            new Dictionary<int, string>();
        private static readonly Queue<PurchaseKey> PendingShoppingListAdds =
            new Queue<PurchaseKey>();
        private static readonly Dictionary<PurchaseKey, int> PendingShoppingListCounts =
            new Dictionary<PurchaseKey, int>();
        private static readonly string[] SystemPartMemberNames = new string[] {
            "partList", "parts", "Parts", "partScripts", "PartScripts",
            "partScriptList" };
        private static readonly string[] WheelHandleMemberNames =
            new string[] { "w_frontRightWheel_h", "w_frontLeftWheel_h",
                "w_rearRightWheel_h", "w_rearLeftWheel_h" };
        private static int activeProfileId = int.MinValue;
        private static int shoppingListGeneration;
        private static bool shoppingListWorkerRunning;
        private static bool processingCustomPartExamine;
        private static float examinationHoldProgress;
        private static bool examineModeSessionActive;
        private static InteractiveObject capturedExamineSystem;
        private static InteractiveObject bodyHighlightTarget;
        private static BodyPartSlot bodyHighlightSlot;
        private static int bodyHighlightLoaderId = -1;
        private static bool bodyHighlightBaseActive;
        private static CarLoader nativeBodyPreviewLoader;
        private static bool nativeBodyPreviewInterior;
        private static readonly Dictionary<BodyPartSlot, bool>
            NativeBodyUnmountedSlots = new Dictionary<BodyPartSlot, bool>();
        private static readonly List<Highlighter> NativeBodyAddedHighlighters =
            new List<Highlighter>();
        private sealed class NativeBodyPreviewTint
        {
            internal Renderer Renderer;
            internal int MaterialIndex;
            internal Material OriginalMaterial;
            internal Material TintedMaterial;
            internal MaterialPropertyBlock Original;
        }
        private static readonly Dictionary<long, NativeBodyPreviewTint>
            NativeBodyPreviewTints =
                new Dictionary<long, NativeBodyPreviewTint>();
        private static bool? expertProfile;
        private static CanvasGroup expertPartCardGroup;
        private static float expertPartCardOriginalAlpha;
        private static bool nativeBodyConditionInspectorShown;
        private static int nativeBodyConditionInspectorLoaderId = -1;
        private static GameObject nativeBodyConditionInspectorRoot;
        private static UnityEngine.UI.Image nativeBodyConditionInspectorImage;
        private static UnityEngine.UI.Text nativeBodyConditionInspectorPercent;
        private static readonly Dictionary<string, Sprite> BodyThumbnailCache =
            new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private static UnityEngine.UI.Image nativeBodyConditionInspectorBar;
        private static InteractiveObject emptySystemHighlightTarget;
        private static bool emptySystemHighlightCompleted;
        private static float inspectionProblematicAddHoldProgress;
        private static float inspectionAllAddHoldProgress;
        private static bool inspectionProblematicAddTriggered;
        private static bool inspectionAllAddTriggered;
        private static CarLoader inspectionResetLoader;
        private static object inspectionResetHintSource;
        private static bool inspectionResetHintSourceSearchAttempted;
        private static Transform inspectionHintHost;
        private static bool inspectionHintHostForcedActive;
        private static bool inspectionHintHostWasActiveSelf;
        private static bool inspectionHintSourceSuppressed;
        private static bool inspectionHintSourceWasActiveSelf;
        private static bool inspectionFooterHoldSuppressed;
        private static bool inspectionFooterHoldWasActiveSelf;
        private const int InspectionPreviewPartLayer = 16;
        private const int InspectionMountedPartLayer = 28;
        private const float InspectionMissingPartXrayAlpha = 1.1f;
        private const float InspectionPointerRayDistance = 250f;
        private const string InspectionSolidColorProperty = "_SolidColor";
        private const string InspectionSolidWeightProperty = "_SolidWeight";
        private const string InspectionXrayColorProperty = "_EmissionColor";
        private const float InspectionMissingPartTintAlpha = 0.75f;
        private static readonly Color inspectionCompletedMissingSystemColor =
            new Color(0.3f, 0.8f, 1f, 1f);
        private static readonly Color inspectionUnavailableSkillColor =
            new Color(1f, 0.45f, 0f, 1f);
        private const string RotaryEngineBlockPartId = "rot_new_blok_srodek_1";
        private const string EngineOilDipstickPartId = "bagnet_1";
        private const string EngineOilFillPlugPartId = "korekOleju_1";
        private const string WasherReservoirPartId =
            "windscreen_washer_reservoir_1_body";
        private const string WasherReservoirCapPartId =
            "windscreen_washer_cap_1";
        private static readonly List<PartScript> inspectionSystemsOverlaySolidTargets =
            new List<PartScript>();
        private static readonly Dictionary<int, List<PartScript>>
            inspectionSystemsOverlayPreviewPartsBySystem =
            new Dictionary<int, List<PartScript>>();
        private static readonly Dictionary<int, InteractiveObject>
            inspectionSystemsOverlaySystemByPartId =
            new Dictionary<int, InteractiveObject>();
        private static readonly Dictionary<int, int>
            inspectionSystemsOverlayMissingSlotByPartId =
            new Dictionary<int, int>();
        private static readonly Dictionary<long, PartScript>
            inspectionSystemsOverlayMissingPartBySlot =
            new Dictionary<long, PartScript>();
        private static readonly List<Renderer> inspectionSystemsOverlayHiddenRenderers =
            new List<Renderer>();
        private static readonly Dictionary<int, bool>
            inspectionSystemsOverlayHiddenRendererStates =
            new Dictionary<int, bool>();
        private static readonly List<Collider> inspectionSystemsOverlayHiddenColliders =
            new List<Collider>();
        private static readonly Dictionary<int, bool>
            inspectionSystemsOverlayHiddenColliderStates =
            new Dictionary<int, bool>();
        private struct InspectionOverlayPartState
        {
            internal Color Color;
            internal bool IsUnmounted;
            internal bool MountMode;
            internal bool ReplacedShader;
            internal Dictionary<int, int> Layers;
        }

        private struct InspectionPartOrderEntry<T>
        {
            internal T Value;
            internal string PartId;
            internal int Level;
            internal int Priority;
            internal int Depth;
            internal int OriginalIndex;
        }

        private static readonly Dictionary<int, InspectionOverlayPartState>
            inspectionSystemsOverlaySolidOriginalStates =
            new Dictionary<int, InspectionOverlayPartState>();
        private static readonly Dictionary<int, Color>
            inspectionSystemsOverlaySolidOriginalColors =
            new Dictionary<int, Color>();
        private static readonly Dictionary<int, Renderer>
            inspectionSystemsOverlayMissingTintRenderers =
            new Dictionary<int, Renderer>();
        private static readonly Dictionary<int, Material[]>
            inspectionSystemsOverlayMissingTintOriginalMaterials =
            new Dictionary<int, Material[]>();
        private static Material inspectionSystemsOverlayMissingTintMaterial;
        private static CarLoader inspectionSystemsOverlayLoader;
        private static bool inspectionSystemsOverlayActive;
        private static NativeUiFactory.FooterHintHandle
            inspectionExamineHint;
        private static NativeUiFactory.FooterHintHandle
            inspectionSystemResetHint;
        private static NativeUiFactory.FooterHintHandle
            inspectionVehicleResetHint;
        private static NativeUiFactory.FooterHintHandle
            inspectionShowSystemsHint;
        private static NativeUiFactory.FooterHintHandle
            inspectionFreeViewHint;
        private static NativeUiFactory.FooterHintHandle
            inspectionBodyViewHint;
        private static bool inspectionExamineHintVisible;
        private static bool inspectionSystemResetHintVisible;
        private static bool inspectionVehicleResetHintVisible;
        private static bool inspectionShowSystemsHintVisible;
        private static bool inspectionFreeViewHintVisible;
        private static bool inspectionBodyViewHintVisible;
        private static string inspectionExamineHintLabel;
        private static string inspectionSystemResetHintLabel;
        private static string inspectionVehicleResetHintLabel;
        private static string inspectionShowSystemsHintLabel;
        private static string inspectionFreeViewHintLabel;
        private static string inspectionBodyViewHintLabel;
        private static float inspectionProblematicAddHintProgress;
        private static float inspectionAllAddHintProgress;
        private static int cachedInspectionSkillLevel = -1;
        private static readonly List<Collider>
            inspectionOverlayPointerColliders = new List<Collider>();
        private static readonly HashSet<int>
            inspectionOverlayPointerColliderIds = new HashSet<int>();
        private static int inspectionOverlayPointerHitFrame = -1;
        private static Transform inspectionOverlayPointerHitTransform;
        private static NativeUiFactory.NativeProgressTableHandle
            inspectionSystemListPanel;
        private static bool inspectionSystemListVisible;
        private static bool inspectionSystemListDirty = true;
        private static int inspectionSystemListLoaderId = -1;
        private static NativeUiFactory.NativeAccentTextPanelHandle
            inspectionVehicleTitlePanel;
        private static int inspectionVehicleTitleLoaderId = -1;
        private static bool inspectionVehicleTitleDirty = true;
        private static int inspectionVehicleProgressLoaderId = -1;
        private static bool inspectionVehicleProgressDirty = true;
        private static bool inspectionVehicleHasProgress;
        private static int inspectionVehicleExaminedCount;
        private static int inspectionVehicleTotalCount;
        private static UnityEngine.Object indicatorSystem;
        private static string indicatorText;
        private static bool indicatorDirty = true;
        private static UnityEngine.UI.Text expertInspectionIndicator;
        private static bool localizeMethodResolved;
        private static MethodInfo localizeMethod;
        private static string bodyDisplayName;
        private static string mouseOverDescriptionText;
        private static bool mouseOverDescriptionWarning;
        private static bool inspectionUnavailableSkillColorResolved;
        private static Color inspectionUnavailableSkillResolvedColor;
        private static Camera bodySelectionCamera;
        private static UnityEngine.UI.Image sharpEyeCursorTimerImage;

        internal static void OnGarageSceneInitialized(int profileId)
        {
            ClearBodyMountBindings();
            DestroyExpertInspectionIndicator();
            RestoreExpertPartCard();
            expertProfile = null;
            if (!IsModifiedSharpEyeEnabled)
                return;

            shoppingListGeneration++;
            shoppingListWorkerRunning = false;
            examineModeSessionActive = false;
            DestroySharpEyeCursorTimer();
            ClearPendingShoppingListQueue();
            SystemSpecificationPartIdsCache.Clear();
            SystemWheelPartsCache.Clear();
            SystemPartsCache.Clear();
            LoaderPartInstanceIds.Clear();
            MissingSystemFallback.Clear();
            VehicleCacheIdentities.Clear();
            SystemCacheOwners.Clear();
            BodyPartsCache.Clear();
            BodyHighlightTargetsCache.Clear();
            BodySelectionSurfacesCache.Clear();
            examinationHoldProgress = 0f;
            InspectionSystemsCache.Clear();
            SystemNameCache.Clear();
            bodyDisplayName = null;
            mouseOverDescriptionText = null;
            mouseOverDescriptionWarning = false;
            inspectionUnavailableSkillColorResolved = false;
            inspectionUnavailableSkillResolvedColor =
                inspectionUnavailableSkillColor;
            bodySelectionCamera = null;
            DestroyNativeBodyConditionInspector();
            InspectionVisualSystem.Exit();
            ResetInspectionResetInput(true);
            cachedInspectionSkillLevel = -1;
            DestroyInspectionSystemList();
            DestroyInspectionVehicleTitle();
            ResetInspectionVehicleProgressCache();
            ClearBodyHighlight();
            inspectionHintHost = null;
            indicatorDirty = true;
            examineModeSessionActive = IsExamineGarageModeActive();
            if (activeProfileId == profileId)
                return;

            activeProfileId = profileId;
            ObservedShopList.Clear();
        }

        internal static void OnGarageSceneUnloaded()
        {
            ClearBodyMountBindings();
            DestroyExpertInspectionIndicator();
            RestoreExpertPartCard();
            expertProfile = null;
            shoppingListGeneration++;
            shoppingListWorkerRunning = false;
            examineModeSessionActive = false;
            DestroySharpEyeCursorTimer();
            ClearPendingShoppingListQueue();
            SystemSpecificationPartIdsCache.Clear();
            SystemWheelPartsCache.Clear();
            SystemPartsCache.Clear();
            LoaderPartInstanceIds.Clear();
            MissingSystemFallback.Clear();
            VehicleCacheIdentities.Clear();
            SystemCacheOwners.Clear();
            BodyPartsCache.Clear();
            BodyHighlightTargetsCache.Clear();
            BodySelectionSurfacesCache.Clear();
            examinationHoldProgress = 0f;
            InspectionSystemsCache.Clear();
            SystemNameCache.Clear();
            bodyDisplayName = null;
            mouseOverDescriptionText = null;
            mouseOverDescriptionWarning = false;
            inspectionUnavailableSkillColorResolved = false;
            inspectionUnavailableSkillResolvedColor =
                inspectionUnavailableSkillColor;
            bodySelectionCamera = null;
            DestroyNativeBodyConditionInspector();
            ClearBodyThumbnailCache();
            InspectionVisualSystem.Exit();
            NativeInspectionModeReplacement.RestoreWheelMaterialSnapshots();
            ResetInspectionResetInput(true);
            cachedInspectionSkillLevel = -1;
            DestroyInspectionSystemList();
            DestroyInspectionVehicleTitle();
            ResetInspectionVehicleProgressCache();
            ClearBodyHighlight();
            indicatorDirty = true;
        }

        private static bool UsesSharpEyeInspection(InteractiveObject system)
        {
            int skillLevel = GetInspectionSkillLevel();
            if (system == null || skillLevel <= 0)
                return false;
            if (IsWholeCarBodyObject(system) ||
                IsBodyAggregateObject(GetCarLoader(system), system))
                return true;
            return HasAvailableInspectionPart(system, skillLevel);
        }

        internal static void InvalidateInspectionSkillLevel()
        {
            cachedInspectionSkillLevel = -1;
            indicatorDirty = true;
            inspectionSystemListDirty = true;
        }

        private static int GetInspectionSkillLevel()
        {
            if (cachedInspectionSkillLevel >= 0)
                return cachedInspectionSkillLevel;

            GameManager manager = GlobalState.GameManager;
            if (manager == null)
                manager = Singleton<GameManager>.Instance;
            UpgradeSystem upgradeSystem = manager != null ?
                manager.UpgradeSystem : null;
            if (upgradeSystem == null)
                return 0;

            try {
                int unlocked = 0;
                for (int level = 0; level < MaximumInspectionSkillLevel; level++) {
                    if (upgradeSystem.IsUnlocked("fast_examine", level,
                            UpgradeType.Points))
                        unlocked++;
                }
                cachedInspectionSkillLevel = unlocked;
                return cachedInspectionSkillLevel;
            } catch (Exception exception) {
                ModLogger.Log("[GP-SHARPEYE] Skill lookup failed: " + exception,
                    Types.LoggingLevels.Warning);
                return 0;
            }
        }

        internal static void ApplyInspectionSkillDescription(string key,
            ref string result)
        {
            if (!IsModifiedSharpEyeEnabled)
                return;

            string additionKey;
            string sourceIncrement;
            int level;
            switch (key) {
                case "GUI_upgrade_fast_examine0_desc":
                    additionKey = "LOC_SharpEyeSkillUnlock1";
                    sourceIncrement = "0.05";
                    level = 1;
                    break;
                case "GUI_upgrade_fast_examine1_desc":
                    additionKey = "LOC_SharpEyeSkillUnlock2";
                    sourceIncrement = "0.05";
                    level = 2;
                    break;
                case "GUI_upgrade_fast_examine2_desc":
                    additionKey = "LOC_SharpEyeSkillUnlock3";
                    sourceIncrement = "0.05";
                    level = 3;
                    break;
                case "GUI_upgrade_fast_examine3_desc":
                    additionKey = "LOC_SharpEyeSkillUnlock4";
                    sourceIncrement = "0.05";
                    level = 4;
                    break;
                case "GUI_upgrade_fast_examine4_desc":
                    additionKey = "LOC_SharpEyeSkillUnlock5";
                    sourceIncrement = "0.15";
                    level = 5;
                    break;
                case "GUI_upgrade_fast_examine5_desc":
                    additionKey = "LOC_SharpEyeSkillUnlock6";
                    sourceIncrement = "0.15";
                    level = 6;
                    break;
                default:
                    return;
            }

            string targetIncrement = SharpEyeInspectionRules.GetTimeBonus(
                level).ToString("0.00", CultureInfo.InvariantCulture);
            ReplaceInspectionSkillIncrement(ref result, sourceIncrement,
                targetIncrement);
            string addition = ModLocalization.Get(additionKey);
            if (string.IsNullOrEmpty(addition) ||
                string.Equals(addition, additionKey,
                    StringComparison.Ordinal))
                return;

            result = string.IsNullOrEmpty(result) ? addition :
                result + Environment.NewLine + Environment.NewLine + addition;
        }

        private static void ReplaceInspectionSkillIncrement(ref string result,
            string source, string target)
        {
            if (string.IsNullOrEmpty(result) ||
                string.Equals(source, target, StringComparison.Ordinal))
                return;
            result = result.Replace(source, target).Replace(
                source.Replace('.', ','), target.Replace('.', ','));
        }

        private static int GetRequiredInspectionSkillLevel(
            InteractiveObject system)
        {
            if (system == null)
                return 0;
            if (IsWholeCarBodyObject(system) ||
                IsBodyAggregateObject(GetCarLoader(system), system))
                return 1;

            int level = MaximumInspectionSkillLevel + 1;
            List<string> specification = GetSystemSpecificationPartIds(system);
            for (int index = 0; index < specification.Count; index++) {
                string partId = specification[index];
                if (InspectionVisualSystem.IsDependentVisualPart(system,
                        partId))
                    continue;
                int partLevel = GetPartInspectionSkillLevel(system, partId);
                if (partLevel > 0 && partLevel < level)
                    level = partLevel;
            }
            if (level > MaximumInspectionSkillLevel)
                level = 0;
            return level;
        }

        private static int GetPartInspectionSkillLevel(
            InteractiveObject system, string partId)
        {
            int configured;
            if (SharpEyeInspectionRules.TryGetLevel(partId, out configured))
                return configured;
            return GetFallbackPartInspectionSkillLevel(system, partId);
        }

        private static int GetFallbackPartInspectionSkillLevel(
            InteractiveObject system, string partId)
        {
            string rawId = null;
            string objectName = null;
            try {
                rawId = NormalizeSystemName(system != null ?
                    system.GetID() : null);
                objectName = NormalizeSystemName(system != null ?
                    system.name : null);
            } catch {
            }
            string id = partId ?? string.Empty;

            if (rawId != null && rawId.StartsWith("engine_",
                    StringComparison.OrdinalIgnoreCase))
                return GetFallbackEngineInspectionSkillLevel(id);
            if (rawId != null && (rawId.StartsWith("FrontRight",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("FrontLeft",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("RearRight",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("RearLeft",
                        StringComparison.OrdinalIgnoreCase)))
                return LooksLikeDeepSuspensionPart(id) ? 5 : 4;
            if (rawId != null && (rawId.StartsWith("FrontCenter",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("RearCenter",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("Driveshaft",
                        StringComparison.OrdinalIgnoreCase)))
                return 3;
            if (objectName != null && (objectName.StartsWith("FCSusp",
                        StringComparison.OrdinalIgnoreCase) ||
                    objectName.StartsWith("RCSusp",
                        StringComparison.OrdinalIgnoreCase)))
                return 3;
            if (objectName != null && (objectName.StartsWith("FLSusp",
                        StringComparison.OrdinalIgnoreCase) ||
                    objectName.StartsWith("FRSusp",
                        StringComparison.OrdinalIgnoreCase) ||
                    objectName.StartsWith("RLSusp",
                        StringComparison.OrdinalIgnoreCase) ||
                    objectName.StartsWith("RRSusp",
                        StringComparison.OrdinalIgnoreCase)))
                return LooksLikeDeepSuspensionPart(id) ? 5 : 4;
            if (rawId != null && (rawId.StartsWith("Battery",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("CoolantReservoir",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("PowerSteeringReservoir",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("WasherReservoir",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("ECU",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("FuseBox",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("ABS",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("BrakePump",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("Cooling",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("Radiator",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("AirIntake",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("FuelTank",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("Exhaust",
                        StringComparison.OrdinalIgnoreCase) ||
                    rawId.StartsWith("Downpipe",
                        StringComparison.OrdinalIgnoreCase)))
                return 2;
            return 5;
        }

        private static int GetFallbackEngineInspectionSkillLevel(
            string partId)
        {
            if (string.IsNullOrEmpty(partId))
                return 5;
            string value = partId.ToLowerInvariant();
            if (ContainsAnyInspectionToken(value, "power_steering_reservoir",
                    "filtr_oleju", "oil_filter", "pasek", "belt",
                    "wentylator", "fan", "rolka", "pulley", "idler",
                    "tensioner", "termostat", "thermostat"))
                return 2;
            if (ContainsAnyInspectionToken(value, "alternator", "generator",
                    "rozrusznik", "starter", "pompa", "pump", "kable",
                    "wiring", "wire", "cewk", "coil", "swiec", "spark",
                    "distributor", "rozdzielacz", "compressor", "sprezarka"))
                return 3;
            if (ContainsAnyInspectionToken(value, "kolektor", "manifold",
                    "przepust", "throttle", "listwa_wtrysk", "fuel_rail",
                    "gaznik", "carb", "wtrysk", "inject", "pokry",
                    "cover", "oslona_rozrzadu", "timing_cover"))
                return 4;
            return LooksLikeInternalPowertrainPart(partId) ? 6 : 5;
        }

        private static bool LooksLikeDeepSuspensionPart(string partId)
        {
            if (string.IsNullOrEmpty(partId))
                return false;
            return partId.IndexOf("tuleja",
                    StringComparison.OrdinalIgnoreCase) >= 0 ||
                partId.IndexOf("lozysko",
                    StringComparison.OrdinalIgnoreCase) >= 0 ||
                partId.IndexOf("tloczek",
                    StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool LooksLikeInternalPowertrainPart(string partId)
        {
            if (string.IsNullOrEmpty(partId))
                return false;
            string value = partId.ToLowerInvariant();
            return value.Contains("tlok") || value.Contains("piston") ||
                value.Contains("korbow") || value.Contains("crank") ||
                value.Contains("walek") || value.Contains("camshaft") ||
                value.Contains("zawor") || value.Contains("valve") ||
                value.Contains("popych") || value.Contains("rocker") ||
                value.Contains("lancuch") || value.Contains("timing") ||
                value.Contains("panew") || value.Contains("bearing") ||
                value.Contains("rotor") || value.Contains("eccentric");
        }

        private static bool IsPartAvailableForInspection(
            InteractiveObject system, string partId, int skillLevel)
        {
            if (InspectionVisualSystem.IsDependentVisualPart(system, partId))
                return false;
            int required = GetPartInspectionSkillLevel(system, partId);
            return required > 0 && required <= skillLevel;
        }

        private static bool HasAvailableInspectionPart(
            InteractiveObject system, int skillLevel)
        {
            if (system == null || skillLevel <= 0)
                return false;
            List<string> specification = GetSystemSpecificationPartIds(system);
            for (int index = 0; index < specification.Count; index++) {
                if (IsPartAvailableForInspection(system, specification[index],
                        skillLevel))
                    return true;
            }
            return false;
        }

        private static float GetSharpEyeHoldSeconds()
        {
            int level = GetInspectionSkillLevel();
            if (level <= 0)
                return CustomExamineBaseHoldSeconds;

            float seconds = CustomExamineBaseHoldSeconds;
            for (int current = 1; current <= level; current++)
                seconds -= SharpEyeInspectionRules.GetTimeBonus(current);
            return Math.Max(CustomExamineMinimumHoldSeconds, seconds);
        }

        private static float GetSharpEyeShoppingListHoldSeconds()
        {
            return CustomShoppingListHoldSeconds;
        }

        internal static MethodBase FindAddToShopListMethod()
        {
            return AccessTools.Method(typeof(UIManager),
                nameof(UIManager.AddToShopList), new Type[] { typeof(string),
                    typeof(string), typeof(ShopListItemDataEx) });
        }

        private static bool ProcessOneCustomSystemStep(
            InteractiveObject source, PartScript preferredPart,
            bool includeMissingParts = true)
        {
            string missingId;
            int missingSlot;
            if (includeMissingParts &&
                IsInspectionSystemsOverlayMissingPart(preferredPart) &&
                TryExamineOneMissingPart(source, out missingId,
                    out missingSlot, preferredPart))
                return true;

            PartScript examinedPart;
            if (TryExamineOnePresentPart(source, preferredPart,
                    out examinedPart)) {
                if (!includeMissingParts)
                    RestoreFreeViewPartVisual(examinedPart);
                return true;
            }
            if (!includeMissingParts)
                return false;

            if (TryExamineOneMissingPart(source, out missingId, out missingSlot))
                return true;
            return false;
        }

        private static void RestoreFreeViewPartVisual(PartScript part)
        {
            if (!IsValidUnityObject(part))
                return;
            try {
                part.SetMouseOver(false);
                part.ReplaceShader(false);
                part.UpdateShaderParams(false);
                part.Alpha1();
            } catch {
            }
        }

        internal static bool ShouldAllowPartExamine(PartScript part,
            bool requested)
        {
            if (!IsModifiedSharpEyeEnabled)
                return true;
            if (!requested || processingCustomPartExamine)
                return true;
            if (!IsValidUnityObject(part))
                return false;
            if (!IsInspectionSceneActive() || !examineModeSessionActive ||
                !IsExamineGarageModeActive())
                return true;

            CarLoader loader = null;
            try {
                loader = part.GetComponentInParent<CarLoader>();
            } catch {
            }
            return loader == null;
        }

        internal static void ObserveShopListAdd(string id, string suffix)
        {
            if (!IsModifiedSharpEyeEnabled)
                return;
            if (!IsInspectionSceneActive() || string.IsNullOrEmpty(id))
                return;

            PurchaseKey key = CreateObservedKey(id, suffix);
            if (key == null)
                return;
            Increment(ObservedShopList, key, 1);
        }

        internal static bool PrepareGameModeChange(GameMode mode,
            gameMode requestedMode)
        {
            if (!IsModifiedSharpEyeEnabled)
                return true;

            if (mode != null && requestedMode == gameMode.GarageDisassemble &&
                IsInspectionSceneActive()) {
                try {
                    if (examineModeSessionActive ||
                        IsInspectionMode(mode.GetCurrentMode()) ||
                        NativeInspectionModeReplacement
                            .ShouldBlockBodyDisassembly())
                        return false;
                } catch {
                }
            }

            if (mode != null && mode.GetCurrentMode() != requestedMode &&
                IsInspectionSceneActive()) {
                if (GlobalState.IsGarageSceneActive && IsExpertProfile())
                    RestoreExpertPartCard();
                HideNativeBodyConditionInspector();
            }
            NativeInspectionModeReplacement.PrepareSharpEyeEntry(mode,
                requestedMode);
            return true;
        }

        internal static void HandleGameModeChanged(GameMode mode,
            gameMode requestedMode)
        {
            if (!IsModifiedSharpEyeEnabled || mode == null)
                return;

            gameMode currentMode;
            try {
                currentMode = mode.GetCurrentMode();
            } catch {
                return;
            }

            NativeInspectionModeReplacement.OnGameModeChanged(currentMode);
        }

        internal static bool CaptureExamineGarageRaycast(Raycast raycast)
        {
            if (!IsModifiedSharpEyeEnabled)
                return true;
            return NativeInspectionModeReplacement.ShouldRunNativeRaycast(
                raycast);
        }

        internal static bool CaptureExamineConditionRaycast(Raycast raycast)
        {
            if (!IsModifiedSharpEyeEnabled)
                return true;
            return NativeInspectionModeReplacement.ShouldRunNativeRaycast(
                raycast);
        }

        internal static void HandleExamineConditionRaycast(Raycast raycast)
        {
            if (!IsModifiedSharpEyeEnabled)
                return;
            NativeInspectionModeReplacement.Tick(raycast);
        }

        private static void ShowInspectionBodyOverlay(CarLoader loader)
        {
            if (loader == null)
                return;
            MarkInspectionProgressChanged();
            ClearInspectionSystemsOverlay();
            ClearBodyHighlight();
            ClearEmptySystemHighlight();
            SetSharpEyeCursorFill(0f);
            inspectionSystemsOverlayLoader = loader;
            inspectionResetLoader = loader;
            inspectionSystemsOverlayActive = true;
            NativeBodyUnmountedSlots.Clear();
            foreach (BodyPartSlot slot in GetBodyParts(loader)) {
                if (slot != null)
                    NativeBodyUnmountedSlots[slot] = IsBodyPartUnmounted(slot);
            }
            List<InteractiveObject> bodyTargets = GetBodyHighlightTargets(loader);
            for (int index = 0; index < bodyTargets.Count; index++) {
                InteractiveObject target = bodyTargets[index];
                if (!IsValidUnityObject(target))
                    continue;
                BodyPartSlot slot = GetBodySlotForTarget(loader, target);
                if (slot != null &&
                    IsInteriorBodyPartId(slot.Name) !=
                        InspectionInputSystem.IsInteriorViewActive)
                    HideInspectionSystemsOverlayUnavailableTransform(
                        target.transform);
            }
            List<InteractiveObject> systems = GetInspectionSystems(loader);
            for (int index = 0; index < systems.Count; index++) {
                InteractiveObject system = systems[index];
                if (IsValidUnityObject(system))
                    HideInspectionSystemsOverlayUnavailableSystem(system);
            }
            ShowNativeBodyAssemblyPreviews(loader);
        }

        private static void ShowInspectionSystemsOverlay(CarLoader loader,
            int skillLevel)
        {
            if (loader == null)
                return;
            MarkInspectionProgressChanged();
            ClearInspectionSystemsOverlay();
            ClearBodyHighlight();
            ClearEmptySystemHighlight();
            SetSharpEyeCursorFill(0f);

            inspectionSystemsOverlayLoader = loader;
            inspectionResetLoader = loader;
            inspectionSystemsOverlayActive = true;
            HashSet<int> solidHighlighted = new HashSet<int>();
            List<InteractiveObject> systems = GetInspectionSystems(loader);

            if (skillLevel <= 0) {
                for (int index = 0; index < systems.Count; index++) {
                    InteractiveObject system = systems[index];
                    if (system == null)
                        continue;
                    HideInspectionSystemsOverlayUnavailableSystem(system);
                }
                return;
            }

            for (int index = 0; index < systems.Count; index++) {
                InteractiveObject system = systems[index];
                if (system == null)
                    continue;
                int examined;
                int available;
                int full;
                GetSystemAvailableProgress(system, skillLevel, out examined,
                    out available, out full);
                if (available <= 0) {
                    HideInspectionSystemsOverlayUnavailableSystem(system);
                    continue;
                }
                InspectionVisualSystem.ApplyDependentPartVisibility(
                    system, skillLevel, solidHighlighted);
                AddInspectionSystemsOverlayParts(system, skillLevel,
                    solidHighlighted);
            }
            List<InteractiveObject> bodyTargets =
                GetBodyHighlightTargets(loader);
            for (int index = 0; index < bodyTargets.Count; index++) {
                InteractiveObject target = bodyTargets[index];
                if (IsValidUnityObject(target))
                    HideInspectionSystemsOverlayUnavailableTransform(
                        target.transform);
            }
        }

        private static int AddInspectionSystemsOverlayParts(
            InteractiveObject system, int skillLevel,
            HashSet<int> solidHighlighted)
        {
            if (system == null)
                return 0;

            List<string> specification = GetSystemSpecificationPartIds(system);
            var missingByPart = new Dictionary<int, int>();
            foreach (var missing in GetMissingSpecificationParts(system, specification)) {
                int partId;
                if (TryGetInstanceId(missing.Value, out partId))
                    missingByPart[partId] = missing.Key;
            }
            int visibleMissing = 0;
            List<PartScript> parts = GetSystemParts(system);
            for (int index = 0; index < parts.Count; index++) {
                PartScript part = parts[index];
                if (part == null)
                    continue;
                string id = SafePartId(part);
                if (InspectionVisualSystem.IsDependentVisualPart(system, id))
                    continue;
                if (string.IsNullOrEmpty(id) ||
                    !IsPartAvailableForInspection(system, id, skillLevel)) {
                    InspectionVisualSystem.HideUnavailablePart(part);
                    continue;
                }
                if (!IsUnmountedPart(part)) {
                    bool examined = part.IsExamined;
                    AddInspectionSystemsOverlayInstalledPart(part, examined,
                        solidHighlighted);
                    AddInspectionSystemsOverlayPreviewPart(system, part);
                    continue;
                }

                int instanceId;
                int slot;
                if (!TryGetInstanceId(part, out instanceId) ||
                    !missingByPart.TryGetValue(instanceId, out slot)) {
                    InspectionVisualSystem.HideUnavailablePart(part);
                    continue;
                }
                bool completed = IsMissingPartExamined(system, slot, part);
                AddInspectionSystemsOverlaySolidPart(part, completed,
                    solidHighlighted);
                AddInspectionSystemsOverlayPreviewPart(system, part);
                AddInspectionSystemsOverlayMissingPart(system, slot, part);
                visibleMissing++;
            }
            return visibleMissing;
        }

        private static void AddInspectionSystemsOverlayPreviewPart(
            InteractiveObject system, PartScript part)
        {
            if (system == null || part == null)
                return;
            int systemId;
            int partId;
            if (!TryGetInstanceId(system, out systemId) ||
                !TryGetInstanceId(part, out partId))
                return;
            InteractiveObject mappedSystem;
            if (inspectionSystemsOverlaySystemByPartId.TryGetValue(partId,
                    out mappedSystem) && mappedSystem != null)
                return;

            List<PartScript> parts;
            if (!inspectionSystemsOverlayPreviewPartsBySystem.TryGetValue(
                    systemId, out parts)) {
                parts = new List<PartScript>();
                inspectionSystemsOverlayPreviewPartsBySystem.Add(systemId,
                    parts);
            }
            parts.Add(part);
            inspectionSystemsOverlaySystemByPartId[partId] = system;
            AddInspectionOverlayPointerColliders(system, part);
        }

        private static void AddInspectionOverlayPointerColliders(
            InteractiveObject system, PartScript part)
        {
            if (system == null || part == null)
                return;
            Collider[] colliders;
            try {
                colliders = part.GetComponentsInChildren<Collider>(true);
            } catch {
                return;
            }
            for (int index = 0; index < colliders.Length; index++) {
                Collider collider = colliders[index];
                if (collider == null || !collider.enabled)
                    continue;
                int colliderId;
                if (!TryGetInstanceId(collider, out colliderId))
                    continue;
                if (!inspectionOverlayPointerColliderIds.Add(colliderId))
                    continue;
                inspectionOverlayPointerColliders.Add(collider);
            }
        }

        private static void AddInspectionSystemsOverlayMissingPart(
            InteractiveObject system, int slot, PartScript part)
        {
            if (system == null || part == null || slot < 0)
                return;
            int partId;
            int systemId;
            if (!TryGetInstanceId(part, out partId) ||
                !TryGetInstanceId(system, out systemId))
                return;
            inspectionSystemsOverlayMissingSlotByPartId[partId] = slot;
            inspectionSystemsOverlayMissingPartBySlot[
                GetInspectionSystemsOverlayMissingPartKey(systemId, slot)] =
                part;
        }

        private static long GetInspectionSystemsOverlayMissingPartKey(
            int systemId, int slot)
        {
            unchecked {
                return ((long)systemId << 32) | (uint)slot;
            }
        }

        private static long GetInspectionSystemsOverlayMissingPartKey(
            InteractiveObject system, int slot)
        {
            int systemId;
            return TryGetInstanceId(system, out systemId) ?
                GetInspectionSystemsOverlayMissingPartKey(systemId, slot) : 0L;
        }

        private static bool IsInspectionSystemsOverlayMissingPart(
            PartScript part)
        {
            if (part == null)
                return false;
            int partId;
            return TryGetInstanceId(part, out partId) &&
                inspectionSystemsOverlayMissingSlotByPartId.ContainsKey(partId);
        }

        private static bool IsInspectionLogicallyUnmountedPart(
            PartScript part)
        {
            return part == null ||
                IsInspectionSystemsOverlayMissingPart(part) ||
                IsUnmountedPart(part);
        }

        private static bool IsInspectionSystemsOverlayMissingPartExamined(
            InteractiveObject system, PartScript part)
        {
            if (system == null || part == null)
                return false;
            int partId;
            int slot;
            if (!TryGetInstanceId(part, out partId) ||
                !inspectionSystemsOverlayMissingSlotByPartId.TryGetValue(
                    partId, out slot))
                return false;
            return IsMissingPartExamined(system, slot, part);
        }
        private static void SetInspectionSystemsOverlayMissingPartColor(
            PartScript part, bool examined)
        {
            if (part == null)
                return;
            try {
                part.Alpha1();
                global::CarHelper.SetXrayAlpha(part.transform,
                    InspectionMissingPartXrayAlpha);
                SetInspectionSystemsOverlayMissingTint(part, examined);
            } catch {
            }
        }

        private static void SetInspectionSystemsOverlayPreviewHover(
            InteractiveObject system, bool active, bool completed = false)
        {
            if (system == null)
                return;
            int systemId;
            if (!TryGetInstanceId(system, out systemId))
                return;
            List<PartScript> parts;
            if (!inspectionSystemsOverlayPreviewPartsBySystem.TryGetValue(
                    systemId, out parts))
                return;
            for (int index = 0; index < parts.Count; index++) {
                PartScript part = parts[index];
                if (part == null)
                    continue;
                try {
                    if (IsInspectionSystemsOverlayMissingPart(part)) {
                        SetInspectionSystemsOverlayMissingPartColor(part,
                            IsInspectionSystemsOverlayMissingPartExamined(
                                system, part));
                    } else if (InspectionVisualSystem.IsDependentVisualPart(
                            system, SafePartId(part))) {
                        string partId = SafePartId(part);
                        if (InspectionVisualSystem.IsReservoirCapPartId(
                                partId)) {
                            SetInspectionSystemsOverlayDependentCapColor(part,
                                InspectionVisualSystem.
                                    IsDependentAnchorExamined(system, partId));
                        } else {
                            SetInspectionSystemsOverlayInstalledPartColor(part,
                                false);
                        }
                    } else {
                        bool partExamined = part.IsExamined;
                        SetInspectionSystemsOverlayInstalledPartColor(part,
                            partExamined);
                    }
                } catch {
                }
            }
        }

        private static void HideInspectionSystemsOverlayUnavailableTransform(
            Transform root)
        {
            if (root == null)
                return;
            foreach (Renderer renderer in
                root.GetComponentsInChildren<Renderer>(true)) {
                if (!IsValidUnityObject(renderer))
                    continue;
                int rendererId;
                if (!TryGetInstanceId(renderer, out rendererId))
                    continue;
                if (!inspectionSystemsOverlayHiddenRendererStates.
                    ContainsKey(rendererId)) {
                    inspectionSystemsOverlayHiddenRendererStates[rendererId] =
                        renderer.enabled;
                    inspectionSystemsOverlayHiddenRenderers.Add(renderer);
                }
                renderer.enabled = false;
            }
            foreach (Collider collider in
                root.GetComponentsInChildren<Collider>(true)) {
                if (!IsValidUnityObject(collider))
                    continue;
                int colliderId;
                if (!TryGetInstanceId(collider, out colliderId))
                    continue;
                if (!inspectionSystemsOverlayHiddenColliderStates.
                    ContainsKey(colliderId)) {
                    inspectionSystemsOverlayHiddenColliderStates[colliderId] =
                        collider.enabled;
                    inspectionSystemsOverlayHiddenColliders.Add(collider);
                }
                collider.enabled = false;
            }
        }

        private static void ShowInspectionSystemsOverlayDependentTransform(
            Transform root)
        {
            if (root == null)
                return;
            foreach (Renderer renderer in
                root.GetComponentsInChildren<Renderer>(true)) {
                if (renderer == null)
                    continue;
                int rendererId;
                if (!TryGetInstanceId(renderer, out rendererId))
                    continue;
                if (!inspectionSystemsOverlayHiddenRendererStates.
                    ContainsKey(rendererId)) {
                    inspectionSystemsOverlayHiddenRendererStates[rendererId] =
                        renderer.enabled;
                    inspectionSystemsOverlayHiddenRenderers.Add(renderer);
                }
                renderer.enabled = true;
            }
        }

        private static void HideInspectionSystemsOverlayUnavailableSystem(
            InteractiveObject system)
        {
            if (system == null)
                return;
            HideInspectionSystemsOverlayUnavailableTransform(system.transform);
            List<PartScript> parts = GetSystemParts(system);
            for (int index = 0; index < parts.Count; index++) {
                PartScript part = parts[index];
                if (part != null)
                    InspectionVisualSystem.HideUnavailablePart(part);
            }
        }

        private static void AddInspectionSystemsOverlayInstalledPart(
            PartScript part, bool examined, HashSet<int> highlighted)
        {
            if (part == null || highlighted == null)
                return;
            int partId;
            if (!TryGetInstanceId(part, out partId))
                return;
            if (!highlighted.Add(partId))
                return;
            CaptureInspectionSystemsOverlayPartState(part, partId);
            try {
                part.ReplaceShader(false);
                SetInspectionSystemsOverlayMountedLayers(part);
                SetInspectionSystemsOverlayInstalledPartColor(part, examined);
            } catch {
            }
        }

        private static void SetInspectionSystemsOverlayInstalledPartColor(
            PartScript part, bool examined)
        {
            if (part == null)
                return;
            try {
                part.UpdateShaderParams(true);
                if (part.IsExamined && RepairabilityManager.IsNewlyRepairableCondition(
                        part.Condition))
                    SetInspectionSystemsOverlaySolidColor(part,
                        RepairabilityManager.NewlyRepairableConditionColor);
                part.Alpha1();
            } catch {
            }
        }

        private static void SetInspectionSystemsOverlayDependentXrayPart(
            PartScript part)
        {
            if (part == null)
                return;
            try {
                part.ReplaceShader(true);
                part.Alpha1();
                global::CarHelper.SetXrayAlpha(part.transform,
                    InspectionMissingPartXrayAlpha);
            } catch {
            }
        }

        private static void SetInspectionSystemsOverlayDependentCapColor(
            PartScript part, bool examined)
        {
            SetInspectionSystemsOverlayMissingPartColor(part, examined);
        }

        private static void CaptureInspectionSystemsOverlayPartState(
            PartScript part, int partId)
        {
            if (part == null ||
                inspectionSystemsOverlaySolidOriginalStates.ContainsKey(
                    partId))
                return;
            InspectionOverlayPartState state =
                new InspectionOverlayPartState();
            state.Color = part.GetColor();
            state.IsUnmounted = part.IsUnmounted;
            state.MountMode = part.mountMode;
            state.ReplacedShader = part.replacedShader;
            state.Layers = new Dictionary<int, int>();
            foreach (Transform transform in
                part.GetComponentsInChildren<Transform>(true)) {
                if (!IsValidUnityObject(transform) ||
                    !IsValidUnityObject(transform.gameObject))
                    continue;
                int gameObjectId;
                if (TryGetInstanceId(transform.gameObject, out gameObjectId))
                    state.Layers[gameObjectId] = transform.gameObject.layer;
            }
            inspectionSystemsOverlaySolidOriginalStates[partId] = state;
            inspectionSystemsOverlaySolidTargets.Add(part);
        }

        private static void AddInspectionSystemsOverlaySolidPart(
            PartScript part, bool completed, HashSet<int> highlighted)
        {
            if (part == null || highlighted == null)
                return;
            int partId;
            if (!TryGetInstanceId(part, out partId))
                return;
            if (!highlighted.Add(partId))
                return;
            try {
                CaptureInspectionSystemsOverlayPartState(part, partId);
                SetInspectionSystemsOverlayMountedLayers(part);
                part.SwitchSolidColor(false);
                SetInspectionSystemsOverlayMissingPartColor(part,
                    completed);
            } catch {
            }
        }

        private static void SetInspectionSystemsOverlayMountedLayers(
            PartScript part)
        {
            if (part == null)
                return;
            part.SetLayerRecursively(InspectionMountedPartLayer);
            foreach (Collider collider in
                part.GetComponentsInChildren<Collider>(true)) {
                if (collider == null)
                    continue;
                int colliderId;
                if (!TryGetInstanceId(collider, out colliderId))
                    continue;
                if (!inspectionSystemsOverlayHiddenColliderStates.
                    ContainsKey(colliderId)) {
                    inspectionSystemsOverlayHiddenColliderStates[colliderId] =
                        collider.enabled;
                    inspectionSystemsOverlayHiddenColliders.Add(collider);
                }
                collider.enabled = true;
                if (collider.gameObject != null)
                    collider.gameObject.layer = InspectionMountedPartLayer;
            }
        }

        private static void SetInspectionSystemsOverlaySolidColor(
            PartScript part, Color color)
        {
            if (!IsValidUnityObject(part))
                return;
            foreach (Renderer renderer in
                part.GetComponentsInChildren<Renderer>(true)) {
                if (!IsValidUnityObject(renderer))
                    continue;
                if (renderer.GetComponentInParent<PartScript>() != part ||
                    renderer.name.StartsWith("srubaDoFelg_", StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (Material material in renderer.materials) {
                    if (material == null ||
                        !material.HasProperty(InspectionSolidColorProperty))
                        continue;
                    int materialId;
                    if (!TryGetInstanceId(material, out materialId))
                        continue;
                    if (!inspectionSystemsOverlaySolidOriginalColors.
                        ContainsKey(materialId)) {
                        inspectionSystemsOverlaySolidOriginalColors[materialId] =
                            material.GetColor(InspectionSolidColorProperty);
                    }
                    material.SetColor(InspectionSolidColorProperty, color);
                }
            }
        }

        private static void SetInspectionSystemsOverlayMissingTint(
            PartScript part, bool examined)
        {
            int partId;
            if (!TryGetInstanceId(part, out partId))
                return;
            Material tintMaterial = examined ?
                GetInspectionSystemsOverlayMissingTintMaterial() : null;
            foreach (Renderer renderer in
                part.GetComponentsInChildren<Renderer>(true)) {
                if (!IsValidUnityObject(renderer))
                    continue;
                PartScript owner = renderer.GetComponentInParent<PartScript>();
                int ownerId;
                int rendererId;
                if (!TryGetInstanceId(owner, out ownerId) || ownerId != partId ||
                    !TryGetInstanceId(renderer, out rendererId))
                    continue;
                Material[] originalMaterials;
                if (!inspectionSystemsOverlayMissingTintOriginalMaterials.
                        TryGetValue(rendererId, out originalMaterials)) {
                    originalMaterials = renderer.sharedMaterials;
                    if (!HasInspectionXrayMaterial(originalMaterials))
                        continue;
                    inspectionSystemsOverlayMissingTintOriginalMaterials[
                        rendererId] = originalMaterials;
                    inspectionSystemsOverlayMissingTintRenderers[rendererId] =
                        renderer;
                }
                if (!examined || !IsValidUnityObject(tintMaterial)) {
                    renderer.sharedMaterials = originalMaterials;
                    continue;
                }
                Material[] tintedMaterials =
                    new Material[originalMaterials.Length];
                for (int index = 0; index < originalMaterials.Length; index++) {
                    Material material = originalMaterials[index];
                    Shader materialShader = IsValidUnityObject(material) ?
                        material.shader : null;
                    tintedMaterials[index] =
                        IsValidUnityObject(materialShader) && string.Equals(
                            materialShader.name, "CMS21/Xray",
                            StringComparison.Ordinal) ? tintMaterial : material;
                }
                renderer.sharedMaterials = tintedMaterials;
            }
        }

        private static bool HasInspectionXrayMaterial(Material[] materials)
        {
            if (materials == null)
                return false;
            for (int index = 0; index < materials.Length; index++) {
                Material material = materials[index];
                Shader materialShader = IsValidUnityObject(material) ?
                    material.shader : null;
                if (IsValidUnityObject(materialShader) &&
                    string.Equals(materialShader.name, "CMS21/Xray",
                        StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static Material GetInspectionSystemsOverlayMissingTintMaterial()
        {
            if (IsValidUnityObject(
                    inspectionSystemsOverlayMissingTintMaterial))
                return inspectionSystemsOverlayMissingTintMaterial;
            inspectionSystemsOverlayMissingTintMaterial = null;
            Shader shader = Shader.Find("HDRP/Unlit");
            if (!IsValidUnityObject(shader))
                shader = Shader.Find("HDRenderPipeline/Unlit");
            if (!IsValidUnityObject(shader))
                return null;
            Material material = new Material(shader);
            material.hideFlags = HideFlags.HideAndDontSave;
            PrepareInspectionSystemsOverlayMissingTintMaterial(material);
            inspectionSystemsOverlayMissingTintMaterial = material;
            return material;
        }

        private static void PrepareInspectionSystemsOverlayMissingTintMaterial(
            Material material)
        {
            if (!IsValidUnityObject(material))
                return;

            Color tint = inspectionCompletedMissingSystemColor;
            tint.a = InspectionMissingPartTintAlpha;
            if (material.HasProperty("_UnlitColor"))
                material.SetColor("_UnlitColor", tint);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", tint);
            if (material.HasProperty("_SurfaceType"))
                material.SetFloat("_SurfaceType", 1f);
            if (material.HasProperty("_BlendMode"))
                material.SetFloat("_BlendMode", 0f);
            if (material.HasProperty("_RenderQueueType"))
                material.SetFloat("_RenderQueueType", 4f);
            if (material.HasProperty("_TransparentSortPriority"))
                material.SetFloat("_TransparentSortPriority", 1f);
            if (material.HasProperty("_AlphaCutoffEnable"))
                material.SetFloat("_AlphaCutoffEnable", 0f);
            if (material.HasProperty("_TransparentDepthPrepassEnable"))
                material.SetFloat("_TransparentDepthPrepassEnable", 1f);
            if (material.HasProperty("_TransparentDepthPostpassEnable"))
                material.SetFloat("_TransparentDepthPostpassEnable", 0f);
            if (material.HasProperty("_TransparentBackfaceEnable"))
                material.SetFloat("_TransparentBackfaceEnable", 0f);
            if (material.HasProperty("_DoubleSidedEnable"))
                material.SetFloat("_DoubleSidedEnable", 0f);
            if (material.HasProperty("_EnableFogOnTransparent"))
                material.SetFloat("_EnableFogOnTransparent", 0f);
            if (material.HasProperty("_SrcBlend"))
                material.SetFloat("_SrcBlend",
                    (float)UnityEngine.Rendering.BlendMode.One);
            if (material.HasProperty("_DstBlend"))
                material.SetFloat("_DstBlend", (float)
                    UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_AlphaSrcBlend"))
                material.SetFloat("_AlphaSrcBlend",
                    (float)UnityEngine.Rendering.BlendMode.One);
            if (material.HasProperty("_AlphaDstBlend"))
                material.SetFloat("_AlphaDstBlend", (float)
                    UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", 0f);
            if (material.HasProperty("_TransparentZWrite"))
                material.SetFloat("_TransparentZWrite", 0f);
            if (material.HasProperty("_ZTestTransparent"))
                material.SetFloat("_ZTestTransparent", (float)
                    UnityEngine.Rendering.CompareFunction.LessEqual);
            if (material.HasProperty("_CullMode"))
                material.SetFloat("_CullMode",
                    (float)UnityEngine.Rendering.CullMode.Back);
            if (material.HasProperty("_CullModeForward"))
                material.SetFloat("_CullModeForward",
                    (float)UnityEngine.Rendering.CullMode.Back);
            if (material.HasProperty("_TransparentCullMode"))
                material.SetFloat("_TransparentCullMode",
                    (float)UnityEngine.Rendering.CullMode.Back);

            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_BLENDMODE_ALPHA");
            material.DisableKeyword("_BLENDMODE_ADD");
            material.DisableKeyword("_BLENDMODE_PRE_MULTIPLY");
            material.DisableKeyword("_BLENDMODE_PRESERVE_SPECULAR_LIGHTING");
            material.DisableKeyword("_ENABLE_FOG_ON_TRANSPARENT");
            material.SetShaderPassEnabled("TransparentDepthPrepass", true);
            material.SetShaderPassEnabled("TransparentDepthPostpass", false);
            material.SetShaderPassEnabled("TransparentBackface", false);
            material.renderQueue = 3001;
        }

        private static void ClearInspectionSystemsOverlayMissingTints()
        {
            foreach (KeyValuePair<int, Renderer> pair in
                inspectionSystemsOverlayMissingTintRenderers) {
                Renderer renderer = pair.Value;
                Material[] originalMaterials;
                if (IsValidUnityObject(renderer) &&
                    inspectionSystemsOverlayMissingTintOriginalMaterials.
                        TryGetValue(pair.Key, out originalMaterials))
                    renderer.sharedMaterials = originalMaterials;
            }
            inspectionSystemsOverlayMissingTintRenderers.Clear();
            inspectionSystemsOverlayMissingTintOriginalMaterials.Clear();
            if (IsValidUnityObject(
                    inspectionSystemsOverlayMissingTintMaterial))
                UnityEngine.Object.Destroy(
                    inspectionSystemsOverlayMissingTintMaterial);
            inspectionSystemsOverlayMissingTintMaterial = null;
        }

        private static void RestoreInspectionSystemsOverlaySolidColors(
            PartScript part)
        {
            if (part == null)
                return;
            foreach (Renderer renderer in
                part.GetComponentsInChildren<Renderer>(true)) {
                if (renderer == null)
                    continue;
                foreach (Material material in renderer.materials) {
                    if (!IsValidUnityObject(material))
                        continue;
                    if (!material.HasProperty(InspectionSolidColorProperty))
                        continue;
                    int materialId;
                    if (!TryGetInstanceId(material, out materialId))
                        continue;
                    Color color;
                    if (inspectionSystemsOverlaySolidOriginalColors.TryGetValue(
                        materialId, out color)) {
                        material.SetColor(InspectionSolidColorProperty, color);
                    }
                }
            }
        }

        private static void ClearInspectionSystemsOverlay()
        {
            if (!inspectionSystemsOverlayActive &&
                inspectionSystemsOverlaySolidTargets.Count == 0 &&
                inspectionSystemsOverlayMissingTintOriginalMaterials.Count == 0 &&
                inspectionSystemsOverlayHiddenRenderers.Count == 0 &&
                inspectionSystemsOverlayHiddenColliders.Count == 0 &&
                nativeBodyPreviewLoader == null)
                return;
            ClearEmptySystemHighlight();
            ClearInspectionSystemsOverlayMissingTints();
            for (int index = 0;
                index < inspectionSystemsOverlaySolidTargets.Count;
                index++) {
                PartScript part =
                    inspectionSystemsOverlaySolidTargets[index];
                if (!IsValidUnityObject(part))
                    continue;
                try {
                    part.SetMouseOver(false);
                    int partInstanceId;
                    InspectionOverlayPartState state;
                    if (!TryGetInstanceId(part, out partInstanceId) ||
                        !inspectionSystemsOverlaySolidOriginalStates.
                            TryGetValue(partInstanceId, out state))
                        continue;
                    part.IsUnmounted = state.IsUnmounted;
                    part.mountMode = state.MountMode;
                    RestoreInspectionSystemsOverlaySolidColors(part);
                    if (state.Layers != null) {
                        foreach (Transform transform in
                            part.GetComponentsInChildren<Transform>(true)) {
                            if (!IsValidUnityObject(transform) ||
                                !IsValidUnityObject(transform.gameObject))
                                continue;
                            int gameObjectId;
                            int layer;
                            if (TryGetInstanceId(transform.gameObject,
                                    out gameObjectId) &&
                                state.Layers.TryGetValue(gameObjectId,
                                    out layer))
                                transform.gameObject.layer = layer;
                        }
                    }
                    part.ReplaceShader(state.ReplacedShader);
                    if (state.IsUnmounted) {
                        part.SetColor(state.Color);
                        part.Alpha0();
                    } else {
                        part.UpdateShaderParams(false);
                        part.Alpha1();
                    }
                } catch {
                }
            }
            for (int index = 0;
                index < inspectionSystemsOverlayHiddenRenderers.Count;
                index++) {
                Renderer renderer =
                    inspectionSystemsOverlayHiddenRenderers[index];
                if (renderer == null)
                    continue;
                int rendererId;
                bool enabled;
                if (TryGetInstanceId(renderer, out rendererId) &&
                    inspectionSystemsOverlayHiddenRendererStates.TryGetValue(
                        rendererId, out enabled))
                    renderer.enabled = enabled;
            }
            for (int index = 0;
                index < inspectionSystemsOverlayHiddenColliders.Count;
                index++) {
                Collider collider =
                    inspectionSystemsOverlayHiddenColliders[index];
                if (collider == null)
                    continue;
                int colliderId;
                bool enabled;
                if (TryGetInstanceId(collider, out colliderId) &&
                    inspectionSystemsOverlayHiddenColliderStates.TryGetValue(
                        colliderId, out enabled))
                    collider.enabled = enabled;
            }
            inspectionSystemsOverlaySolidTargets.Clear();
            inspectionSystemsOverlayPreviewPartsBySystem.Clear();
            inspectionSystemsOverlaySystemByPartId.Clear();
            inspectionOverlayPointerColliders.Clear();
            inspectionOverlayPointerColliderIds.Clear();
            inspectionSystemsOverlayMissingSlotByPartId.Clear();
            inspectionSystemsOverlayMissingPartBySlot.Clear();
            inspectionSystemsOverlaySolidOriginalStates.Clear();
            inspectionSystemsOverlaySolidOriginalColors.Clear();
            inspectionSystemsOverlayHiddenRenderers.Clear();
            inspectionSystemsOverlayHiddenRendererStates.Clear();
            inspectionSystemsOverlayHiddenColliders.Clear();
            inspectionSystemsOverlayHiddenColliderStates.Clear();
            ClearBodyHighlight();
            HideNativeBodyAssemblyPreviews();
            inspectionSystemsOverlayLoader = null;
            inspectionSystemsOverlayActive = false;
        }

        private static InteractiveObject
            ResolveInspectionSystemsOverlayPartSystem(Transform hitTransform)
        {
            if (!IsValidUnityObject(hitTransform))
                return null;
            try {
                PartScript part = hitTransform.GetComponentInParent<PartScript>();
                if (part == null)
                    return null;
                int partId;
                InteractiveObject system;
                if (!TryGetInstanceId(part, out partId) ||
                    !inspectionSystemsOverlaySystemByPartId.TryGetValue(partId,
                        out system) || !IsValidUnityObject(system))
                    return null;
                return system;
            } catch {
                return null;
            }
        }

        private static Transform GetRaycastHitTransform(Raycast raycast)
        {
            if (inspectionSystemsOverlayActive)
                return inspectionOverlayPointerHitFrame == Time.frameCount ?
                    inspectionOverlayPointerHitTransform : null;
            try {
                return raycast != null ? raycast.hit.transform : null;
            } catch {
                return null;
            }
        }

        private static Transform GetInspectionOverlayPointerHitTransform(
            Vector3 mousePosition)
        {
            if (!inspectionSystemsOverlayActive)
                return null;
            if (inspectionOverlayPointerHitFrame == Time.frameCount)
                return inspectionOverlayPointerHitTransform;
            inspectionOverlayPointerHitFrame = Time.frameCount;
            inspectionOverlayPointerHitTransform = null;

            Camera camera = bodySelectionCamera;
            if (camera == null) {
                camera = Camera.main;
                bodySelectionCamera = camera;
            }
            if (camera == null)
                return null;

            try {
                Ray ray = camera.ScreenPointToRay(mousePosition);
                float nearest = float.MaxValue;
                for (int index = 0; index <
                    inspectionOverlayPointerColliders.Count; index++) {
                    Collider collider = inspectionOverlayPointerColliders[index];
                    if (!IsInspectionOverlayPointerColliderCandidate(collider))
                        continue;
                    RaycastHit hit;
                    if (!collider.Raycast(ray, out hit,
                            InspectionPointerRayDistance) ||
                        hit.distance >= nearest)
                        continue;
                    nearest = hit.distance;
                    inspectionOverlayPointerHitTransform = collider.transform;
                }

                if (inspectionOverlayPointerHitTransform == null) {
                    nearest = float.MaxValue;
                    for (int index = 0; index <
                        inspectionOverlayPointerColliders.Count; index++) {
                        Collider collider =
                            inspectionOverlayPointerColliders[index];
                        if (!IsInspectionOverlayPointerColliderCandidate(
                                collider))
                            continue;
                        float distance;
                        Bounds bounds = collider.bounds;
                        if (!bounds.IntersectRay(ray, out distance) ||
                            distance < 0f ||
                            distance > InspectionPointerRayDistance ||
                            distance >= nearest)
                            continue;
                        nearest = distance;
                        inspectionOverlayPointerHitTransform =
                            collider.transform;
                    }
                }
            } catch {
                inspectionOverlayPointerHitTransform = null;
            }
            return inspectionOverlayPointerHitTransform;
        }

        private static bool IsInspectionOverlayPointerColliderCandidate(
            Collider collider)
        {
            return collider != null && collider.enabled &&
                collider.gameObject != null &&
                collider.gameObject.activeInHierarchy;
        }

        private static InteractiveObject GetHitInteractiveObject(
            Transform hitTransform)
        {
            if (hitTransform == null)
                return null;
            try {
                return hitTransform.GetComponentInParent<InteractiveObject>();
            } catch {
                return null;
            }
        }

        internal static void HandleExamineGarageRaycast(Raycast raycast)
        {
            if (!IsModifiedSharpEyeEnabled)
                return;
            NativeInspectionModeReplacement.Tick(raycast);
        }

        private static List<InteractiveObject> GetInspectionSystems(
            CarLoader loader)
        {
            if (loader == null)
                return new List<InteractiveObject>();
            int loaderId;
            if (!TryGetVehicleCacheId(loader, out loaderId))
                return new List<InteractiveObject>();

            List<InteractiveObject> cached;
            if (InspectionSystemsCache.TryGetValue(loaderId, out cached))
                return cached;

            cached = new List<InteractiveObject>();
            try {
                UnhollowerBaseLib.Il2CppReferenceArray<UnityEngine.Object> all =
                    Resources.FindObjectsOfTypeAll(
                        UnhollowerRuntimeLib.Il2CppType.Of<InteractiveObject>());
                if (all != null) {
                    for (int index = 0; index < all.Length; index++) {
                        UnityEngine.Object raw = all[index];
                        InteractiveObject candidate = raw != null ?
                            raw.TryCast<InteractiveObject>() : null;
                        if (candidate == null)
                            continue;
                        CarLoader candidateLoader = GetCarLoader(candidate);
                        if (candidateLoader == null)
                            continue;
                        int candidateLoaderId;
                        if (!TryGetInstanceId(candidateLoader,
                                out candidateLoaderId) ||
                            candidateLoaderId != loaderId)
                            continue;
                        if (GetRequiredInspectionSkillLevel(candidate) > 1)
                            cached.Add(candidate);
                    }
                }
            } catch {
            }
            cached.Sort(CompareInspectionSystems);
            InspectionSystemsCache[loaderId] = cached;
            return cached;
        }

        private static InteractiveObject FindInspectionSystemForPart(
            CarLoader loader, PartScript part)
        {
            if (!IsValidUnityObject(loader) || !IsValidUnityObject(part))
                return null;
            int partId;
            if (!TryGetInstanceId(part, out partId))
                return null;

            try {
                InteractiveObject owner =
                    part.GetComponentInParent<InteractiveObject>();
                CarLoader ownerLoader = GetCarLoader(owner);
                int loaderId;
                int ownerLoaderId;
                if (IsValidUnityObject(owner) &&
                    TryGetInstanceId(loader, out loaderId) &&
                    TryGetInstanceId(ownerLoader, out ownerLoaderId) &&
                    loaderId == ownerLoaderId &&
                    !IsBodyAggregateObject(loader, owner))
                    return owner;
            } catch {
            }

            List<InteractiveObject> systems = GetInspectionSystems(loader);
            for (int systemIndex = 0; systemIndex < systems.Count;
                systemIndex++) {
                InteractiveObject system = systems[systemIndex];
                List<PartScript> parts = GetSystemParts(system);
                for (int partIndex = 0; partIndex < parts.Count; partIndex++) {
                    int candidateId;
                    if (TryGetInstanceId(parts[partIndex], out candidateId) &&
                        candidateId == partId)
                        return system;
                }
            }
            return null;
        }

        private static int CompareInspectionSystems(InteractiveObject left,
            InteractiveObject right)
        {
            int leftLevel = GetRequiredInspectionSkillLevel(left);
            int rightLevel = GetRequiredInspectionSkillLevel(right);
            int comparison = leftLevel.CompareTo(rightLevel);
            if (comparison != 0)
                return comparison;
            comparison = GetInspectionSystemOrder(left).CompareTo(
                GetInspectionSystemOrder(right));
            if (comparison != 0)
                return comparison;
            comparison = string.Compare(NormalizeSystemName(left != null ?
                left.name : null), NormalizeSystemName(right != null ?
                right.name : null), StringComparison.OrdinalIgnoreCase);
            return comparison != 0 ? comparison :
                string.Compare(SafeIoId(left), SafeIoId(right),
                    StringComparison.OrdinalIgnoreCase);
        }

        private static int GetInspectionSystemOrder(InteractiveObject system)
        {
            if (system == null)
                return 999;
            InspectionSystemGroup group = GetInspectionSystemGroup(system);
            if (group == InspectionSystemGroup.ReservoirsAndFuelTank)
                return 10;
            if (group == InspectionSystemGroup.Electrical)
                return 40;
            if (group == InspectionSystemGroup.RadiatorAndAirFilter)
                return 110;
            if (group == InspectionSystemGroup.Exhaust)
                return 210;
            if (group == InspectionSystemGroup.FrontChassis)
                return 230;
            if (group == InspectionSystemGroup.RearChassis)
                return 250;

            string id = NormalizeSystemName(SafeIoId(system));
            string name = NormalizeSystemName(system.name);
            if (name.StartsWith("FLSusp", StringComparison.OrdinalIgnoreCase)) return 320;
            if (name.StartsWith("FRSusp", StringComparison.OrdinalIgnoreCase)) return 330;
            if (name.StartsWith("RLSusp", StringComparison.OrdinalIgnoreCase)) return 350;
            if (name.StartsWith("RRSusp", StringComparison.OrdinalIgnoreCase)) return 360;
            if (id.StartsWith("engine_", StringComparison.OrdinalIgnoreCase)) return 410;
            return 900;
        }

        private static InspectionSystemGroup GetInspectionSystemGroup(
            InteractiveObject system)
        {
            if (system == null)
                return InspectionSystemGroup.None;

            string id = NormalizeSystemName(SafeIoId(system));
            string name = NormalizeSystemName(system.name);
            if (id.StartsWith("Cooling", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("Radiator", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("AirIntake", StringComparison.OrdinalIgnoreCase))
                return InspectionSystemGroup.RadiatorAndAirFilter;
            if (id.StartsWith("WasherReservoir",
                    StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("CoolantReservoir",
                    StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("PowerSteeringReservoir",
                    StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("FuelTank", StringComparison.OrdinalIgnoreCase))
                return InspectionSystemGroup.ReservoirsAndFuelTank;
            if (id.StartsWith("Battery", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("FuseBox", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("ECU", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("ABS", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("BrakePump", StringComparison.OrdinalIgnoreCase))
                return InspectionSystemGroup.Electrical;
            if (id.StartsWith("Downpipe", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("Exhaust", StringComparison.OrdinalIgnoreCase))
                return InspectionSystemGroup.Exhaust;
            if (id.StartsWith("FrontCenter", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("FCSusp", StringComparison.OrdinalIgnoreCase))
                return InspectionSystemGroup.FrontChassis;
            if (id.StartsWith("Driveshaft", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("RearCenter", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("RCSusp", StringComparison.OrdinalIgnoreCase))
                return InspectionSystemGroup.RearChassis;
            return InspectionSystemGroup.None;
        }

        private static string GetInspectionSystemGroupName(
            InspectionSystemGroup group)
        {
            switch (group) {
                case InspectionSystemGroup.RadiatorAndAirFilter:
                    return ModLocalization.Get(
                        "LOC_SharpEyeGroupRadiatorAndAirFilter");
                case InspectionSystemGroup.ReservoirsAndFuelTank:
                    return ModLocalization.Get(
                        "LOC_SharpEyeGroupReservoirsAndFuelTank");
                case InspectionSystemGroup.Electrical:
                    return ModLocalization.Get(
                        "LOC_SharpEyeGroupElectrical");
                case InspectionSystemGroup.Exhaust:
                    return ModLocalization.Get(
                        "LOC_SharpEyeGroupExhaust");
                case InspectionSystemGroup.FrontChassis:
                    return ModLocalization.Get(
                        "LOC_SharpEyeSuspensionFrontCenter");
                case InspectionSystemGroup.RearChassis:
                    return ModLocalization.Get(
                        "LOC_SharpEyeSuspensionRearCenter");
                default:
                    return null;
            }
        }

        private static bool TryGetInstanceId(UnityEngine.Object value,
            out int instanceId)
        {
            instanceId = 0;
            try {
                if (value == null)
                    return false;
                instanceId = value.GetInstanceID();
                return true;
            } catch {
                instanceId = 0;
                return false;
            }
        }

        private static bool IsValidUnityObject(UnityEngine.Object value)
        {
            int ignored;
            return TryGetInstanceId(value, out ignored);
        }

        private static void UpdateEmptySystemHighlight(
            InteractiveObject system, bool completed)
        {
            if (system == null || IsWholeCarBodyObject(system)) {
                ClearEmptySystemHighlight();
                return;
            }

            int systemId;
            int currentSystemId;
            if (!TryGetInstanceId(system, out systemId)) {
                ClearEmptySystemHighlight();
                return;
            }
            bool targetChanged = !TryGetInstanceId(
                    emptySystemHighlightTarget, out currentSystemId) ||
                currentSystemId != systemId;
            bool highlightChanged = targetChanged ||
                emptySystemHighlightCompleted != completed;
            if (targetChanged)
                ClearEmptySystemHighlight();
            emptySystemHighlightTarget = system;
            emptySystemHighlightCompleted = completed;
            if (highlightChanged && inspectionSystemsOverlayActive) {
                try {
                    system.SetMouseOver(true, Color.yellow);
                } catch {
                }
                SetInspectionSystemsOverlayPreviewHover(system, true,
                    completed);
            }

        }

        private static void ClearMouseOverDescription(
            InteractiveObject system = null, bool force = false)
        {
            if (!force && string.IsNullOrEmpty(mouseOverDescriptionText))
                return;
            try {
                if (system != null) {
                    GameScript game = GameScript.Get();
                    InteractiveObject current = game != null ?
                        game.IOMouseOverIO : null;
                    int currentId;
                    int systemId;
                    if (!TryGetInstanceId(current, out currentId) ||
                        !TryGetInstanceId(system, out systemId) ||
                        currentId != systemId)
                        return;
                }
                UIManager ui = UIManager.Get();
                UnityEngine.UI.Text text = ui != null ?
                    ReadMember(ui, "TextDescription") as UnityEngine.UI.Text :
                    null;
                if (text != null) {
                    if (text.text.Length != 0)
                        text.text = string.Empty;
                    text.color = Color.white;
                    if (text.canvasRenderer != null)
                        text.canvasRenderer.SetColor(Color.white);
                }
                mouseOverDescriptionText = null;
                mouseOverDescriptionWarning = false;
            } catch {
            }
        }

        private static void SetMouseOverDescription(string displayName,
            bool warning = false)
        {
            if (string.IsNullOrEmpty(displayName))
                return;
            try {
                UIManager ui = UIManager.Get();
                UnityEngine.UI.Text text = ui != null ?
                    ReadMember(ui, "TextDescription") as UnityEngine.UI.Text :
                    null;
                if (text != null) {
                    if (!string.Equals(text.text, displayName,
                            StringComparison.Ordinal))
                        text.text = displayName;
                    Color color = warning ?
                        GetInspectionUnavailableSkillTextColor() :
                        Color.white;
                    text.color = color;
                    if (text.canvasRenderer != null)
                        text.canvasRenderer.SetColor(Color.white);
                }
                mouseOverDescriptionText = displayName;
                mouseOverDescriptionWarning = warning;
            } catch {
            }
        }

        private static void ClearEmptySystemHighlight()
        {
            if (emptySystemHighlightTarget == null)
                return;
            InteractiveObject target = emptySystemHighlightTarget;
            emptySystemHighlightTarget = null;
            emptySystemHighlightCompleted = false;
            try {
                target.SetMouseOver(false);
            } catch {
            }
            if (inspectionSystemsOverlayActive)
                SetInspectionSystemsOverlayPreviewHover(target, false);
        }

        private static void ShowNativeBodyAssemblyPreviews(CarLoader loader)
        {
            nativeBodyPreviewInterior =
                InspectionInputSystem.IsInteriorViewActive;
            nativeBodyPreviewLoader = loader;
            if (nativeBodyPreviewInterior)
                loader.ShowHideInteriorToMount(true);
            else
                loader.ShowHideItemsToMount(true);

            int loaderId;
            if (TryGetInstanceId(loader, out loaderId)) {
                BodyHighlightTargetsCache.Remove(loaderId);
                BodySelectionSurfacesCache.Remove(loaderId);
            }
            RefreshNativeBodyPreviewColors(loader);
        }

        private static void RefreshNativeBodyPreviewColors(CarLoader loader)
        {
            if (!IsValidUnityObject(loader))
                return;
            Transform root = loader.GetRootTransform();
            if (!IsValidUnityObject(root))
                return;

            Material template = GetInspectionSystemsOverlayMissingTintMaterial();
            if (!IsValidUnityObject(template))
                return;

            foreach (Renderer renderer in root.
                GetComponentsInChildren<Renderer>(true)) {
                if (!IsValidUnityObject(renderer) || !renderer.enabled ||
                    !renderer.gameObject.activeInHierarchy)
                    continue;
                BodyPartSlot slot = ResolveNativeBodyPreviewSlot(loader,
                    renderer);
                if (slot == null || IsInteriorBodyPartId(slot.Name) !=
                        nativeBodyPreviewInterior)
                    continue;

                bool isExamined = IsBodyPartExamined(slot);
                bool isMissing = IsBodyPartUnmounted(slot);
                bool useNativePreview = !isExamined && isMissing;
                float condition;
                Color tint = !isExamined ? Color.white :
                    (isMissing ? inspectionCompletedMissingSystemColor :
                        (TryGetBodyPartCondition(slot, out condition) ?
                            GetConditionPopupColor(condition) : Color.yellow));
                tint.a = 0.4f;
                Material[] materials = renderer.sharedMaterials;
                int rendererId;
                if (materials == null ||
                    !TryGetInstanceId(renderer, out rendererId))
                    continue;

                bool materialsChanged = false;
                for (int index = 0; index < materials.Length; index++) {
                    Material material = materials[index];
                    if (!IsValidUnityObject(material))
                        continue;
                    long key = ((long)rendererId << 32) | (uint)index;
                    NativeBodyPreviewTint entry;
                    bool hasTint = NativeBodyPreviewTints.TryGetValue(
                        key, out entry);
                    if (useNativePreview) {
                        if (hasTint) {
                            renderer.SetPropertyBlock(entry.Original, index);
                            materials[index] = entry.OriginalMaterial;
                            materialsChanged = true;
                            if (IsValidUnityObject(entry.TintedMaterial))
                                UnityEngine.Object.Destroy(entry.TintedMaterial);
                            NativeBodyPreviewTints.Remove(key);
                        }
                        continue;
                    }

                    Material tintedMaterial = hasTint ?
                        entry.TintedMaterial : null;
                    if (!IsValidUnityObject(tintedMaterial)) {
                        tintedMaterial = new Material(template);
                        tintedMaterial.hideFlags = HideFlags.HideAndDontSave;
                        if (!hasTint) {
                            entry = new NativeBodyPreviewTint();
                            entry.Renderer = renderer;
                            entry.MaterialIndex = index;
                            entry.OriginalMaterial = material;
                            entry.Original = new MaterialPropertyBlock();
                            renderer.GetPropertyBlock(entry.Original, index);
                            NativeBodyPreviewTints[key] = entry;
                        }
                        entry.TintedMaterial = tintedMaterial;
                        materials[index] = tintedMaterial;
                        materialsChanged = true;
                    }
                    if (tintedMaterial.HasProperty("_UnlitColor"))
                        tintedMaterial.SetColor("_UnlitColor", tint);
                    if (tintedMaterial.HasProperty("_Color"))
                        tintedMaterial.SetColor("_Color", tint);
                    renderer.SetPropertyBlock(null, index);
                }
                if (materialsChanged)
                    renderer.sharedMaterials = materials;
            }
        }

        private static BodyPartSlot ResolveNativeBodyPreviewSlot(
            CarLoader loader, Renderer renderer)
        {
            BodyPartSlot slot = ResolveBodyPartSlot(loader,
                renderer.transform);
            if (slot == null)
                slot = GetBodySlotForTarget(loader,
                    renderer.GetComponentInParent<InteractiveObject>());
            if (slot != null)
                return slot;

            BodyPartSlot candidate = null;
            Transform transform = renderer.transform;
            foreach (BodySelectionSurface surface in
                GetBodySelectionSurfaces(loader)) {
                if (surface == null || surface.Slot == null ||
                    !IsValidUnityObject(surface.Collider))
                    continue;
                Transform collider = surface.Collider.transform;
                bool sameBranch = (collider == transform ||
                    collider.IsChildOf(transform) ||
                    transform.IsChildOf(collider));
                if (!sameBranch)
                    continue;
                if (candidate != null && candidate != surface.Slot)
                    return null;
                candidate = surface.Slot;
            }
            return candidate;
        }

        private static void RestoreNativeBodyPreviewTints()
        {
            foreach (NativeBodyPreviewTint entry in
                NativeBodyPreviewTints.Values) {
                if (IsValidUnityObject(entry.Renderer)) {
                    entry.Renderer.SetPropertyBlock(entry.Original,
                        entry.MaterialIndex);
                    if (IsValidUnityObject(entry.TintedMaterial)) {
                        Material[] materials = entry.Renderer.sharedMaterials;
                        if (materials != null &&
                            entry.MaterialIndex < materials.Length) {
                            materials[entry.MaterialIndex] =
                                entry.OriginalMaterial;
                            entry.Renderer.sharedMaterials = materials;
                        }
                    }
                }
                if (IsValidUnityObject(entry.TintedMaterial))
                    UnityEngine.Object.Destroy(entry.TintedMaterial);
            }
            NativeBodyPreviewTints.Clear();
        }

        private static void HideNativeBodyAssemblyPreviews()
        {
            CarLoader loader = nativeBodyPreviewLoader;
            nativeBodyPreviewLoader = null;
            RestoreNativeBodyPreviewTints();
            NativeBodyUnmountedSlots.Clear();
            if (!IsValidUnityObject(loader))
                return;
            try {
                if (nativeBodyPreviewInterior)
                    loader.ShowHideInteriorToMount(false);
                else
                    loader.ShowHideItemsToMount(false);
            } catch {
            }
        }

        private static void SetNativeBodyPreviewOutline(BodyPartSlot slot,
            bool enabled)
        {
            if (slot == null ||
                !NativeBodyUnmountedSlots.ContainsKey(slot) ||
                !NativeBodyUnmountedSlots[slot])
                return;
            foreach (BodySelectionSurface surface in GetBodySelectionSurfaces(
                inspectionSystemsOverlayLoader)) {
                if (surface.Slot != slot ||
                    !IsValidUnityObject(surface.Collider))
                    continue;
                Highlighter highlighter = surface.Collider.
                    GetComponent<Highlighter>();
                if (!IsValidUnityObject(highlighter) && enabled) {
                    highlighter = surface.Collider.gameObject.
                        AddComponent<Highlighter>();
                    NativeBodyAddedHighlighters.Add(highlighter);
                }
                if (IsValidUnityObject(highlighter))
                    NativeInspectionModeReplacement.SetFreeViewHighlighter(
                        highlighter, enabled);
            }
        }

        private static void ShowBodyBaseHighlight(CarLoader loader)
        {
            if (!IsValidUnityObject(loader) || !inspectionSystemsOverlayActive)
                return;
            int loaderId;
            if (!TryGetInstanceId(loader, out loaderId))
                return;
            if (bodyHighlightLoaderId != loaderId) {
                ClearBodyHighlight();
                bodyHighlightLoaderId = loaderId;
            }
            RestoreBodyBaseTarget(bodyHighlightTarget);
            SetNativeBodyPreviewOutline(bodyHighlightSlot, false);
            bodyHighlightTarget = null;
            bodyHighlightSlot = null;
            bodyHighlightBaseActive = true;
        }

        private static void RestoreBodyBaseTarget(InteractiveObject target)
        {
            if (!IsValidUnityObject(target))
                return;
            try {
                target.SetMouseOver(false);
            } catch {
            }
        }

        private static void RestoreBodyBaseHighlight()
        {
            if (!inspectionSystemsOverlayActive ||
                !IsValidUnityObject(inspectionSystemsOverlayLoader)) {
                ClearBodyHighlight();
                return;
            }
            if (!bodyHighlightBaseActive || bodyHighlightSlot != null ||
                bodyHighlightTarget != null)
                ShowBodyBaseHighlight(inspectionSystemsOverlayLoader);
        }

        private static void ShowBodyHover(CarLoader loader,
            InteractiveObject bodyObject, BodyPartSlot bodySlot)
        {
            if (!IsValidUnityObject(loader) ||
                (bodyObject == null && bodySlot == null))
                return;
            int loaderId;
            if (!TryGetInstanceId(loader, out loaderId))
                return;
            if (bodyHighlightLoaderId != loaderId)
                ShowBodyBaseHighlight(loader);
            if (!IsValidUnityObject(bodyObject) && bodySlot != null)
                bodyObject = ResolveBodyInteractiveObject(loader, bodySlot);

            int bodyObjectId;
            int currentBodyId;
            bool hasTarget = TryGetInstanceId(bodyObject, out bodyObjectId);
            bool hadPrevious = TryGetInstanceId(bodyHighlightTarget,
                out currentBodyId);
            bool highlightChanged = bodyHighlightSlot != bodySlot ||
                hadPrevious != hasTarget ||
                (hasTarget && currentBodyId != bodyObjectId) ||
                bodyHighlightBaseActive;
            if (!highlightChanged)
                return;
            if (hadPrevious)
                RestoreBodyBaseTarget(bodyHighlightTarget);
            if (bodyHighlightSlot != bodySlot)
                SetNativeBodyPreviewOutline(bodyHighlightSlot, false);
            if (hasTarget) {
                try {
                    bodyObject.SetMouseOver(true, Color.yellow);
                } catch {
                }
            }
            SetNativeBodyPreviewOutline(bodySlot, true);
            bodyHighlightTarget = bodyObject;
            bodyHighlightSlot = bodySlot;
            bodyHighlightLoaderId = loaderId;
            bodyHighlightBaseActive = false;
        }

        private static void ClearBodyHighlight()
        {
            RestoreBodyBaseTarget(bodyHighlightTarget);
            SetNativeBodyPreviewOutline(bodyHighlightSlot, false);
            foreach (Highlighter highlighter in NativeBodyAddedHighlighters) {
                if (IsValidUnityObject(highlighter))
                    UnityEngine.Object.Destroy(highlighter);
            }
            NativeBodyAddedHighlighters.Clear();
            bodyHighlightLoaderId = -1;
            bodyHighlightBaseActive = false;
            bodyHighlightTarget = null;
            bodyHighlightSlot = null;
        }

        private static bool TryReadVehicleCacheIdentity(CarLoader loader,
            out Transform root, out string model)
        {
            root = null;
            model = null;
            if (!IsValidUnityObject(loader))
                return false;
            try {
                root = loader.GetRootTransform();
                model = loader.carToLoad;
                return IsValidUnityObject(root) &&
                    !string.IsNullOrEmpty(model);
            } catch {
                return false;
            }
        }

        private static bool TryGetVehicleCacheId(CarLoader loader,
            out int loaderId)
        {
            if (!TryGetInstanceId(loader, out loaderId))
                return false;

            VehicleCacheIdentity identity;
            VehicleCacheIdentities.TryGetValue(loaderId, out identity);
            Transform root;
            string model;
            if (!TryReadVehicleCacheIdentity(loader, out root, out model)) {
                if (identity != null)
                    RemoveVehicleCache(loaderId, identity);
                return false;
            }
            if (identity != null) {
                if (identity.Root == root && identity.Model == model)
                    return true;
                RemoveVehicleCache(loaderId, identity);
            }

            identity = new VehicleCacheIdentity {
                Loader = loader,
                Root = root,
                Model = model
            };
            VehicleCacheIdentities.Add(loaderId, identity);

            MelonCoroutines.Start(WatchVehicleCache(loaderId, identity));
            return true;
        }

        private static IEnumerator WatchVehicleCache(int loaderId,
            VehicleCacheIdentity identity)
        {
            const float CacheLifetimeCheckInterval = 1f;
            while (true) {
                yield return new WaitForSecondsRealtime(CacheLifetimeCheckInterval);
                VehicleCacheIdentity current;
                if (!VehicleCacheIdentities.TryGetValue(loaderId, out current) ||
                    current != identity)
                    yield break;

                Transform root;
                string model;
                if (TryReadVehicleCacheIdentity(identity.Loader, out root,
                        out model) && root == identity.Root && model == identity.Model)
                    continue;
                RemoveVehicleCache(loaderId, identity);
                yield break;
            }
        }

        private static bool TryGetSystemCacheId(InteractiveObject system,
            out int systemId)
        {
            if (!TryGetInstanceId(system, out systemId))
                return false;

            int loaderId;
            VehicleCacheIdentity identity;
            if (SystemCacheOwners.TryGetValue(systemId, out identity) &&
                TryGetVehicleCacheId(identity.Loader, out loaderId) &&
                VehicleCacheIdentities[loaderId] == identity)
                return true;

            if (!TryGetVehicleCacheId(GetCarLoader(system), out loaderId))
                return false;
            SystemCacheOwners[systemId] = VehicleCacheIdentities[loaderId];
            return true;
        }

        private static void RemoveVehicleCache(int loaderId,
            VehicleCacheIdentity identity)
        {

            List<int> systemIds = new List<int>();
            foreach (KeyValuePair<int, VehicleCacheIdentity> entry in SystemCacheOwners) {
                if (entry.Value == identity)
                    systemIds.Add(entry.Key);
            }
            foreach (int systemId in systemIds) {
                MissingSystemFallback.Remove(systemId);
                SystemPartsCache.Remove(systemId);
                SystemWheelPartsCache.Remove(systemId);
                SystemSpecificationPartIdsCache.Remove(systemId);
                SystemNameCache.Remove(systemId);
                SystemCacheOwners.Remove(systemId);
            }
            BodyPartsCache.Remove(loaderId);
            BodyHighlightTargetsCache.Remove(loaderId);
            BodySelectionSurfacesCache.Remove(loaderId);
            InspectionSystemsCache.Remove(loaderId);
            LoaderPartInstanceIds.Remove(loaderId);
            VehicleCacheIdentities.Remove(loaderId);
            if (nativeBodyConditionInspectorLoaderId == loaderId)
                HideNativeBodyConditionInspector();
            MarkInspectionProgressChanged();
        }

        private static List<BodyPartSlot> GetBodyParts(CarLoader loader)
        {
            if (loader == null)
                return new List<BodyPartSlot>();

            int loaderId;
            if (!TryGetVehicleCacheId(loader, out loaderId))
                return new List<BodyPartSlot>();
            List<BodyPartSlot> cached;
            if (BodyPartsCache.TryGetValue(loaderId, out cached))
                return cached;

            cached = new List<BodyPartSlot>();
            string carId = ToText(ReadMember(loader, "carToLoad"));
            object bodyParts = InvokeNoArgs(loader, "GetCarParts") ??
                ReadMember(loader, "carParts");
            VisitCollection(bodyParts, delegate(object value) {
                if (value == null)
                    return;
                string partName = ToText(ReadMember(value, "name"));
                if (string.IsNullOrEmpty(partName) ||
                    string.Equals(partName, "body",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(partName, "details",
                        StringComparison.OrdinalIgnoreCase) ||
                    partName.StartsWith("license_plate_",
                        StringComparison.OrdinalIgnoreCase))
                    return;

                string normalId = !string.IsNullOrEmpty(carId) ?
                    carId + "-" + partName : partName;
                string tunedId = ToText(ReadMember(value, "TunedID"));
                string directId = ToText(InvokeNoArgs(value, "GetID"));
                if (string.IsNullOrEmpty(directId))
                    directId = ToText(ReadMember(value, "ID"));
                if (string.IsNullOrEmpty(directId))
                    directId = ToText(ReadMember(value, "PartID"));
                string id = null;
                if (!string.IsNullOrEmpty(tunedId) &&
                    IsPurchasablePart(tunedId))
                    id = tunedId;
                else if (!string.IsNullOrEmpty(normalId) &&
                    IsPurchasablePart(normalId))
                    id = normalId;
                else if (!string.IsNullOrEmpty(directId) &&
                    IsPurchasablePart(directId))
                    id = directId;
                else if (IsPurchasablePart(partName))
                    id = partName;
                if (string.IsNullOrEmpty(id))
                    return;
                BodyPartSlot slot = new BodyPartSlot();
                slot.Index = cached.Count;
                slot.Part = value;
                slot.Name = partName;
                slot.Id = id;
                cached.Add(slot);
            });
            AppendInteriorBodyParts(loader, cached);
            BodyPartsCache[loaderId] = cached;
            BindInteriorBodyParts(loader, bodyParts);
            RestoreBodyInspection(loader, cached);
            return cached;
        }

        private static BodyPartSlot FindBodyPartSlot(CarLoader loader,
            PartScript part)
        {
            if (!IsValidUnityObject(loader) || !IsValidUnityObject(part))
                return null;

            int partInstanceId;
            TryGetInstanceId(part, out partInstanceId);
            string partId = SafePartId(part);
            List<BodyPartSlot> slots = GetBodyParts(loader);
            for (int index = 0; index < slots.Count; index++) {
                BodyPartSlot slot = slots[index];
                if (slot == null)
                    continue;
                UnityEngine.Object slotObject = slot.Part as UnityEngine.Object;
                int slotInstanceId;
                if (partInstanceId != 0 &&
                    TryGetInstanceId(slotObject, out slotInstanceId) &&
                    slotInstanceId == partInstanceId)
                    return slot;
                if (!string.IsNullOrEmpty(partId) &&
                    BodyPartSlotMatches(slot,
                        NormalizeSystemName(partId)))
                    return slot;
            }
            return null;
        }

        private static void AppendInteriorBodyParts(CarLoader loader,
            List<BodyPartSlot> parts)
        {
            if (loader == null || parts == null)
                return;

            int loaderId;
            if (!TryGetInstanceId(loader, out loaderId))
                return;

            HashSet<int> seenInteractiveObjects = new HashSet<int>();
            try {
                UnhollowerBaseLib.Il2CppReferenceArray<UnityEngine.Object> all =
                    Resources.FindObjectsOfTypeAll(
                        UnhollowerRuntimeLib.Il2CppType.Of<InteractiveObject>());
                if (all == null)
                    return;

                for (int index = 0; index < all.Length; index++) {
                    UnityEngine.Object raw = all[index];
                    InteractiveObject candidate = raw != null ?
                        raw.TryCast<InteractiveObject>() : null;
                    if (candidate == null)
                        continue;
                    CarLoader candidateLoader = GetCarLoader(candidate);
                    int candidateLoaderId;
                    if (!TryGetInstanceId(candidateLoader,
                            out candidateLoaderId) ||
                        candidateLoaderId != loaderId)
                        continue;

                    string ioId = NormalizeSystemName(SafeIoId(candidate));
                    if (!IsInteriorBodyPartId(ioId) ||
                        !IsPurchasablePart(ioId))
                        continue;

                    int ioInstanceId;
                    if (!TryGetInstanceId(candidate, out ioInstanceId) ||
                        !seenInteractiveObjects.Add(ioInstanceId))
                        continue;

                    BodyPartSlot slot = new BodyPartSlot();
                    slot.Index = parts.Count;
                    slot.Name = ioId;
                    slot.Id = ioId;
                    slot.ForceUnmounted = true;
                    slot.InteriorTarget = candidate;
                    parts.Add(slot);
                }
            } catch {
            }
        }

        private static void BindInteriorBodyParts(CarLoader loader,
            object carParts)
        {
            Dictionary<string, object> partsByName =
                new Dictionary<string, object>(
                    StringComparer.OrdinalIgnoreCase);
            VisitCollection(carParts, delegate(object part) {
                string name = NormalizeSystemName(
                    ToText(ReadMember(part, "name")));
                if (!string.IsNullOrEmpty(name))
                    partsByName[name] = part;
            });
            if (partsByName.Count == 0)
                return;

            Transform root = loader.GetRootTransform();
            if (!IsValidUnityObject(root))
                return;
            foreach (Renderer renderer in root.
                GetComponentsInChildren<Renderer>(true)) {
                if (!IsValidUnityObject(renderer))
                    continue;
                object carPart;
                if (!partsByName.TryGetValue(
                        NormalizeSystemName(renderer.name), out carPart))
                    continue;
                BodyPartSlot slot = ResolveNativeBodyPreviewSlot(loader,
                    renderer);
                if (slot == null || !IsInteriorBodyPartId(slot.Name))
                    continue;
                slot.Part = carPart;
                slot.ForceUnmounted = ToBool(
                    ReadMember(carPart, "Unmounted"));
            }
        }

        private static bool IsInteriorBodyPartId(string id)
        {
            if (string.IsNullOrEmpty(id))
                return false;
            return id.StartsWith("seat_", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("bench_", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("steering_wheel",
                    StringComparison.OrdinalIgnoreCase);
        }

        private static BodyPartSlot GetBodySlotForTarget(CarLoader loader,
            InteractiveObject target)
        {
            int targetId;
            if (!TryGetInstanceId(target, out targetId))
                return null;
            foreach (BodyPartSlot slot in GetBodyParts(loader)) {
                int slotTargetId;
                if (slot != null &&
                    TryGetInstanceId(slot.InteriorTarget, out slotTargetId) &&
                    slotTargetId == targetId)
                    return slot;
            }
            return ResolveBodyPartSlot(loader, SafeIoId(target));
        }

        private static List<InteractiveObject> GetBodyHighlightTargets(
            CarLoader loader)
        {
            if (loader == null)
                return new List<InteractiveObject>();

            int loaderId;
            if (!TryGetVehicleCacheId(loader, out loaderId))
                return new List<InteractiveObject>();
            List<InteractiveObject> cached;
            if (BodyHighlightTargetsCache.TryGetValue(loaderId, out cached))
                return cached;

            cached = new List<InteractiveObject>();
            List<InteractiveObject> wholeBodyTargets =
                new List<InteractiveObject>();
            HashSet<string> names = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            List<BodyPartSlot> bodyParts = GetBodyParts(loader);
            for (int index = 0; index < bodyParts.Count; index++) {
                BodyPartSlot slot = bodyParts[index];
                if (slot != null && !string.IsNullOrEmpty(slot.Name))
                    names.Add(slot.Name);
            }

            try {
                UnhollowerBaseLib.Il2CppReferenceArray<UnityEngine.Object> all =
                    Resources.FindObjectsOfTypeAll(
                        UnhollowerRuntimeLib.Il2CppType.Of<InteractiveObject>());
                if (all != null) {
                    for (int index = 0; index < all.Length; index++) {
                        UnityEngine.Object raw = all[index];
                        InteractiveObject candidate = raw != null ?
                            raw.TryCast<InteractiveObject>() : null;
                        if (candidate == null)
                            continue;
                        CarLoader candidateLoader = GetCarLoader(candidate);
                        int candidateLoaderId;
                        if (!TryGetInstanceId(candidateLoader,
                                out candidateLoaderId) ||
                            candidateLoaderId != loaderId)
                            continue;
                        bool wholeBody = IsWholeCarBodyObject(candidate);
                        string id = NormalizeSystemName(SafeIoId(candidate));
                        if (!wholeBody && !names.Contains(id))
                            continue;
                        if (wholeBody)
                            wholeBodyTargets.Add(candidate);
                        else
                            cached.Add(candidate);
                    }
                }
            } catch {
            }
            if (cached.Count == 0)
                cached.AddRange(wholeBodyTargets);
            BodyHighlightTargetsCache[loaderId] = cached;
            return cached;
        }

        private static List<BodySelectionSurface> GetBodySelectionSurfaces(
            CarLoader loader)
        {
            if (loader == null)
                return new List<BodySelectionSurface>();

            int loaderId;
            if (!TryGetVehicleCacheId(loader, out loaderId))
                return new List<BodySelectionSurface>();
            List<BodySelectionSurface> cached;
            if (BodySelectionSurfacesCache.TryGetValue(loaderId, out cached))
                return cached;

            cached = new List<BodySelectionSurface>();
            HashSet<int> colliderIds = new HashSet<int>();
            List<InteractiveObject> targets = GetBodyHighlightTargets(loader);
            for (int index = 0; index < targets.Count; index++) {
                InteractiveObject candidate = targets[index];
                if (candidate == null)
                    continue;
                try {
                    Collider[] colliders =
                        candidate.GetComponentsInChildren<Collider>(true);
                    for (int colliderIndex = 0; colliderIndex < colliders.Length;
                        colliderIndex++) {
                        Collider collider = colliders[colliderIndex];
                        int colliderId;
                        if (!IsValidUnityObject(collider) ||
                            !TryGetInstanceId(collider, out colliderId) ||
                            !colliderIds.Add(colliderId))
                            continue;
                        BodySelectionSurface surface =
                            new BodySelectionSurface();
                        surface.Collider = collider;
                        surface.Target = candidate;
                        BodyPartSlot targetSlot =
                            GetBodySlotForTarget(loader, candidate);
                        surface.Slot = targetSlot != null &&
                            IsInteriorBodyPartId(targetSlot.Name) ? targetSlot :
                            ResolveBodyPartSlot(loader, collider.transform) ??
                            targetSlot;
                        cached.Add(surface);
                    }
                } catch {
                }
            }
            Transform root = loader.GetRootTransform();
            if (IsValidUnityObject(root)) {
                foreach (Collider collider in root.
                    GetComponentsInChildren<Collider>(true)) {
                    int colliderId;
                    if (!IsValidUnityObject(collider) ||
                        !TryGetInstanceId(collider, out colliderId) ||
                        !colliderIds.Add(colliderId))
                        continue;
                    BodyPartSlot slot = ResolveBodyPartSlot(loader,
                        collider.transform);
                    if (slot == null)
                        continue;
                    InteractiveObject owner = collider.
                        GetComponentInParent<InteractiveObject>();
                    if (GetBodySlotForTarget(loader, owner) != slot)
                        owner = null;
                    BodySelectionSurface surface =
                        new BodySelectionSurface();
                    surface.Collider = collider;
                    surface.Target = owner;
                    surface.Slot = slot;
                    cached.Add(surface);
                }
            }
            BodySelectionSurfacesCache[loaderId] = cached;
            return cached;
        }

        private static bool TryGetBodySelectionHit(Raycast raycast,
            CarLoader loader, Vector3 mousePosition,
            out InteractiveObject bodyTarget, out BodyPartSlot bodySlot)
        {
            bodyTarget = null;
            bodySlot = null;
            if (raycast == null || !IsValidUnityObject(loader))
                return false;

            Camera camera = IsValidUnityObject(bodySelectionCamera) ?
                bodySelectionCamera : Camera.main;
            if (!IsValidUnityObject(camera) ||
                !IsValidUnityObject(camera.transform))
                return false;
            bodySelectionCamera = camera;

            Ray ray = camera.ScreenPointToRay(mousePosition);
            if (ray.direction.sqrMagnitude <= 0.000001f)
                return false;

            float maxDistance = InspectionPointerRayDistance;
            float nearest = float.MaxValue;
            bool isInteriorView =
                InspectionInputSystem.IsInteriorViewActive;
            List<BodySelectionSurface> surfaces =
                GetBodySelectionSurfaces(loader);
            for (int index = 0; index < surfaces.Count; index++) {
                BodySelectionSurface surface = surfaces[index];
                if (surface == null || surface.Slot == null ||
                    (IsInteriorBodyPartId(surface.Slot.Name) !=
                        isInteriorView) ||
                    !IsValidUnityObject(surface.Collider) ||
                    !surface.Collider.enabled)
                    continue;
                try {
                    RaycastHit bodyHit;
                    if (!surface.Collider.Raycast(ray, out bodyHit,
                            maxDistance))
                        continue;
                    if (bodyHit.distance >= nearest)
                        continue;
                    nearest = bodyHit.distance;
                    bodyTarget = surface.Target;
                    bodySlot = surface.Slot;
                } catch {
                }
            }
            return bodyTarget != null || bodySlot != null;
        }

        private static BodyPartSlot ResolveBodyPartSlot(CarLoader loader,
            Transform transform)
        {
            if (!IsValidUnityObject(loader) || !IsValidUnityObject(transform))
                return null;
            try {
                PartScript part = transform.GetComponentInParent<PartScript>();
                BodyPartSlot direct = FindBodyPartSlot(loader, part);
                if (direct != null)
                    return direct;
            } catch {
            }

            Transform root;
            try {
                root = loader.GetRootTransform();
            } catch {
                root = loader.transform;
            }
            List<BodyPartSlot> slots = GetBodyParts(loader);
            Transform current = transform;
            while (IsValidUnityObject(current)) {
                string name = NormalizeSystemName(current.name);
                for (int index = 0; index < slots.Count; index++) {
                    BodyPartSlot slot = slots[index];
                    if (BodyPartSlotMatches(slot, name))
                        return slot;
                }
                if (current == root)
                    break;
                current = current.parent;
            }
            return null;
        }

        private static BodyPartSlot ResolveBodyPartSlot(CarLoader loader,
            string value)
        {
            if (!IsValidUnityObject(loader) || string.IsNullOrEmpty(value))
                return null;
            string normalized = NormalizeSystemName(value);
            List<BodyPartSlot> slots = GetBodyParts(loader);
            for (int index = 0; index < slots.Count; index++) {
                if (BodyPartSlotMatches(slots[index], normalized))
                    return slots[index];
            }
            return null;
        }

        private static bool BodyPartSlotMatches(BodyPartSlot slot,
            string value)
        {
            if (slot == null || string.IsNullOrEmpty(value))
                return false;
            string name = NormalizeSystemName(slot.Name);
            string id = NormalizeSystemName(slot.Id);
            return string.Equals(name, value,
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, value, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(id) &&
                    id.EndsWith("-" + value,
                        StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(name) &&
                    value.EndsWith("-" + name,
                        StringComparison.OrdinalIgnoreCase));
        }

        private static InteractiveObject ResolveBodyInteractiveObject(
            CarLoader loader, BodyPartSlot slot)
        {
            if (!IsValidUnityObject(loader) || slot == null)
                return null;
            List<InteractiveObject> targets = GetBodyHighlightTargets(loader);
            for (int index = 0; index < targets.Count; index++) {
                InteractiveObject target = targets[index];
                if (!IsValidUnityObject(target))
                    continue;
                if (GetBodySlotForTarget(loader, target) == slot)
                    return target;
            }
            return null;
        }

        private static bool IsBodyAggregateObject(CarLoader loader,
            InteractiveObject candidate)
        {
            if (candidate == null)
                return false;
            if (IsWholeCarBodyObject(candidate))
                return true;
            if (loader == null)
                return false;

            int candidateId;
            if (!TryGetInstanceId(candidate, out candidateId))
                return false;
            List<InteractiveObject> targets = GetBodyHighlightTargets(loader);
            for (int index = 0; index < targets.Count; index++) {
                InteractiveObject target = targets[index];
                if (target == null)
                    continue;
                int targetId;
                if (TryGetInstanceId(target, out targetId) &&
                    targetId == candidateId)
                    return true;
            }
            return false;
        }

        private static void GetBodyProgress(CarLoader loader, bool? isInterior,
            out int examined, out int total)
        {
            examined = 0;
            total = 0;
            if (!IsValidUnityObject(loader))
                return;
            foreach (BodyPartSlot slot in GetBodyParts(loader)) {
                if (slot == null || (isInterior.HasValue &&
                    IsInteriorBodyPartId(slot.Name) != isInterior.Value))
                    continue;
                total++;
                if (IsBodyPartExamined(slot))
                    examined++;
            }
        }

        private static void GetBodyGroupProgress(CarLoader loader,
            bool isInterior, out int examined, out int total)
        {
            GetBodyProgress(loader, isInterior, out examined, out total);
        }

        private static bool UpdateBodyHold(CarLoader loader,
            BodyPartSlot preferredSlot, bool includeMissingParts = true)
        {
            int skillLevel = GetInspectionSkillLevel();
            if (skillLevel <= 0 || !IsValidUnityObject(loader)) {
                ResetExaminationHold();
                return false;
            }
            int examined;
            int available;
            if (includeMissingParts) {
                GetBodyProgress(loader, InspectionInputSystem.IsBodyViewActive ?
                    (bool?)InspectionInputSystem.IsInteriorViewActive : null,
                    out examined, out available);
            } else {
                int full;
                GetBodyPresentProgress(loader, skillLevel, out examined,
                    out available, out full);
            }
            if (available <= 0 || examined >= available) {
                ResetExaminationHold();
                return false;
            }
            if (!AdvanceExaminationHold())
                return false;
            if (!ProcessOneBodyStep(loader, preferredSlot, includeMissingParts))
                return false;
            MarkInspectionProgressChanged();
            PlaySwitchModeSound();
            return true;
        }

        private static void ResetShoppingListHoldState()
        {
            inspectionProblematicAddHoldProgress = 0f;
            inspectionAllAddHoldProgress = 0f;
            inspectionProblematicAddTriggered = false;
            inspectionAllAddTriggered = false;
        }

        private static void ResetInspectionResetState()
        {
            ResetShoppingListHoldState();
            inspectionResetLoader = null;
        }

        private static void ResetInspectionResetInput(bool destroyHints)
        {
            ResetInspectionResetState();
            if (destroyHints)
                DestroyInspectionResetHints();
            else
                HideInspectionResetHints();
        }

        private static void CaptureInspectionResetHintSource()
        {
            Component existingSource =
                inspectionResetHintSource as Component;
            if (IsUsableInspectionHintSource(existingSource))
                return;
            inspectionResetHintSource = null;

            try {
                UIManager ui = UIManager.Get();
                object description = ui != null ?
                    ReadMember(ui, "currentAlternativeDescription") : null;
                object control = ResolveControlDescription(description);
                Component candidateSource = control as Component;
                if (IsUsableInspectionHintSource(candidateSource)) {
                    inspectionResetHintSource = control;
                    CaptureInspectionHintAnchor(candidateSource);
                    return;
                }
            } catch {
            }

            EnsureInspectionResetHintSource();
        }

        private static object ResolveControlDescription(object description)
        {
            if (description == null)
                return null;

            object current = ReadMember(description,
                "currentControlDescription");
            if (current is Component)
                return current;

            Component component = description as Component;
            if (component == null)
                return null;

            try {
                ControlDescription direct =
                    component.GetComponent<ControlDescription>();
                if (direct != null)
                    return direct;
                ControlDescription[] children =
                    component.GetComponentsInChildren<ControlDescription>(
                        true);
                if (children != null && children.Length > 0)
                    return children[0];
            } catch {
            }
            return null;
        }

        private static void EnsureInspectionResetHintSource()
        {
            Component existingSource =
                inspectionResetHintSource as Component;
            if (IsUsableInspectionHintSource(existingSource))
                return;
            inspectionResetHintSource = null;
            if (inspectionResetHintSourceSearchAttempted)
                return;
            inspectionResetHintSourceSearchAttempted = true;
            ControlDescription source =
                FindExamineFooterControlDescription();
            inspectionResetHintSource = source;
            if (source != null)
                CaptureInspectionHintAnchor(source);
        }

        private static ControlDescription
            FindExamineFooterControlDescription()
        {
            try {
                UnhollowerBaseLib.Il2CppReferenceArray<UnityEngine.Object> all =
                    Resources.FindObjectsOfTypeAll(
                        UnhollowerRuntimeLib.Il2CppType.Of<ControlDescription>());
                if (all == null)
                    return null;

                ControlDescription fallback = null;
                for (int index = 0; index < all.Length; index++) {
                    UnityEngine.Object raw = all[index];
                    ControlDescription candidate = raw != null ?
                        raw.TryCast<ControlDescription>() : null;
                    if (!IsUsableInspectionHintSource(candidate))
                        continue;
                    if (candidate.gameObject.activeInHierarchy)
                        return candidate;
                    if (fallback == null)
                        fallback = candidate;
                }
                return fallback;
            } catch {
                return null;
            }
        }

        private static bool IsUsableInspectionHintSource(Component source)
        {
            if (!IsValidUnityObject(source))
                return false;
            RectTransform rect = source.GetComponent<RectTransform>();
            Transform parent = IsValidUnityObject(rect) ? rect.parent : null;
            Transform grandParent = IsValidUnityObject(parent) ?
                parent.parent : null;
            return IsValidUnityObject(grandParent) &&
                grandParent.gameObject.activeInHierarchy &&
                parent.name.StartsWith("_HoldExamine",
                    StringComparison.Ordinal);
        }

        private static void CaptureInspectionHintAnchor(Component source)
        {
            if (!IsValidUnityObject(source))
                return;
            try {
                RectTransform rect = source.GetComponent<RectTransform>();
                if (!IsValidUnityObject(rect))
                    return;
                Transform sourceParent = rect.parent;
                inspectionHintHost = sourceParent;
            } catch {
            }
        }

        private static void UpdateInspectionVehicleTitleUi(CarLoader loader,
            int skillLevel)
        {
            if (skillLevel <= 0 || loader == null) {
                DestroyInspectionVehicleTitle();
                return;
            }

            int loaderId;
            if (!TryGetInstanceId(loader, out loaderId)) {
                DestroyInspectionVehicleTitle();
                return;
            }

            RefreshInspectionVehicleProgressCache(loader);
            if (inspectionVehicleTotalCount <= 0) {
                DestroyInspectionVehicleTitle();
                return;
            }

            if (inspectionVehicleTitlePanel == null ||
                !IsValidUnityObject(inspectionVehicleTitlePanel.Rect) ||
                !IsValidUnityObject(inspectionVehicleTitlePanel.Text) ||
                inspectionVehicleTitleLoaderId != loaderId) {
                DestroyInspectionVehicleTitle();
                if (!BuildInspectionVehicleTitlePanel())
                    return;
                inspectionVehicleTitleLoaderId = loaderId;
                inspectionVehicleTitleDirty = true;
            }

            if (inspectionVehicleTitlePanel == null ||
                !IsValidUnityObject(inspectionVehicleTitlePanel.Text) ||
                !inspectionVehicleTitleDirty)
                return;

            int percent = Mathf.RoundToInt(Mathf.Clamp01(
                (float)inspectionVehicleExaminedCount /
                inspectionVehicleTotalCount) * 100f);
            string format = GetInspectionHintLabel(
                "LOC_SharpEyeVehicleProgressTitle");
            string vehicleName = GetInspectionVehicleDisplayName(loader);
            string value;
            try {
                value = string.Format(CultureInfo.InvariantCulture, format,
                    vehicleName.ToUpperInvariant(), percent);
            } catch {
                value = vehicleName.ToUpperInvariant() + " [" +
                    percent.ToString(CultureInfo.InvariantCulture) + "%]";
            }
            NativeUiFactory.UpdateNativeAccentTextPanel(
                inspectionVehicleTitlePanel, value);
            inspectionVehicleTitleDirty = false;
        }

        private static bool BuildInspectionVehicleTitlePanel()
        {
            try {
                GameObject statsObject = GameObject.Find(
                    "!!Logic/Canvas/StatsContainer");
                if (statsObject == null)
                    statsObject = GameObject.Find("StatsContainer");
                RectTransform statsRect = statsObject != null ?
                    statsObject.GetComponent<RectTransform>() : null;
                Transform statsParent = statsRect != null ?
                    statsRect.parent : null;
                if (statsRect == null || statsParent == null)
                    return false;

                NativeUiFactory.NativeAccentTextPanelHandle panel =
                    NativeUiFactory.CreateNativeAccentTextPanel(statsRect,
                        statsParent,
                        "CMS21GameplayPlus_SharpEye_VehicleProgress");
                if (panel == null || panel.Rect == null || panel.Text == null)
                    return false;

                RectTransform panelRect = panel.Rect;
                RectTransform modeBadgeRect =
                    FindInspectionModeBadgeRect(statsRect);
                if (modeBadgeRect != null) {
                    panelRect.SetParent(modeBadgeRect, false);
                    panelRect.anchorMin = new Vector2(1f, 0.5f);
                    panelRect.anchorMax = new Vector2(1f, 0.5f);
                    panelRect.pivot = new Vector2(0f, 0.5f);
                    panelRect.anchoredPosition = new Vector2(4f, 0f);
                } else {
                    panelRect.anchorMin = new Vector2(
                        1f - statsRect.anchorMax.x, statsRect.anchorMin.y);
                    panelRect.anchorMax = new Vector2(
                        1f - statsRect.anchorMin.x, statsRect.anchorMax.y);
                    panelRect.pivot = new Vector2(1f - statsRect.pivot.x,
                        statsRect.pivot.y);
                    panelRect.anchoredPosition = new Vector2(
                        -statsRect.anchoredPosition.x,
                        statsRect.anchoredPosition.y);
                }
                panelRect.localScale = Vector3.one;
                panelRect.SetAsLastSibling();
                inspectionVehicleTitlePanel = panel;
                return true;
            } catch {
                DestroyInspectionVehicleTitle();
                return false;
            }
        }

        private static Color GetInspectionUnavailableSkillTextColor()
        {
            if (inspectionUnavailableSkillColorResolved)
                return inspectionUnavailableSkillResolvedColor;
            GameObject statsObject = GameObject.Find(
                "!!Logic/Canvas/StatsContainer");
            if (statsObject == null)
                statsObject = GameObject.Find("StatsContainer");
            RectTransform statsRect = statsObject != null ?
                statsObject.GetComponent<RectTransform>() : null;
            RectTransform modeBadgeRect =
                FindInspectionModeBadgeRect(statsRect);
            UnityEngine.UI.Image modeBadgeImage = modeBadgeRect != null ?
                modeBadgeRect.GetComponent<UnityEngine.UI.Image>() : null;
            if (modeBadgeImage != null) {
                inspectionUnavailableSkillResolvedColor =
                    modeBadgeImage.color;
                inspectionUnavailableSkillColorResolved = true;
            }
            return inspectionUnavailableSkillColorResolved ?
                inspectionUnavailableSkillResolvedColor :
                inspectionUnavailableSkillColor;
        }

        private static RectTransform FindInspectionModeBadgeRect(
            RectTransform statsRect)
        {
            if (statsRect == null || statsRect.parent == null)
                return null;
            Transform parent = statsRect.parent;
            Vector3[] statsCorners = new Vector3[4];
            statsRect.GetWorldCorners(statsCorners);
            float statsCenterY =
                (statsCorners[0].y + statsCorners[1].y) * 0.5f;
            float statsLeft = statsCorners[0].x;
            float bestScore = float.MaxValue;
            RectTransform best = null;
            UnityEngine.UI.Image[] images =
                parent.GetComponentsInChildren<UnityEngine.UI.Image>(true);
            for (int index = 0; images != null && index < images.Length;
                index++) {
                UnityEngine.UI.Image image = images[index];
                if (image == null || !image.enabled)
                    continue;
                RectTransform candidate =
                    image.GetComponent<RectTransform>();
                if (candidate == null || candidate == statsRect ||
                    candidate.IsChildOf(statsRect) ||
                    string.Equals(candidate.gameObject.name,
                        "CMS21GameplayPlus_SharpEye_VehicleProgress",
                        StringComparison.Ordinal) ||
                    candidate.rect.width <= statsRect.rect.height * 2f ||
                    candidate.rect.height <= 0f)
                    continue;
                Transform popupElement = candidate.parent;
                Transform popupElements = popupElement != null ?
                    popupElement.parent : null;
                Transform popup = popupElements != null ?
                    popupElements.parent : null;
                if (string.Equals(candidate.gameObject.name, "Content",
                        StringComparison.Ordinal) &&
                    popupElement != null && string.Equals(
                        popupElement.gameObject.name, "PopupElementGameMode",
                        StringComparison.Ordinal) &&
                    popupElements != null && string.Equals(
                        popupElements.gameObject.name, "PopupElements",
                        StringComparison.Ordinal) &&
                    popup != null && string.Equals(
                        popup.gameObject.name, "Popup",
                        StringComparison.Ordinal))
                    return candidate;
                if (!image.gameObject.activeInHierarchy)
                    continue;
                Vector3[] corners = new Vector3[4];
                candidate.GetWorldCorners(corners);
                float right = corners[2].x;
                if (right >= statsLeft)
                    continue;
                float centerY = (corners[0].y + corners[1].y) * 0.5f;
                float verticalDistance = Mathf.Abs(centerY - statsCenterY);
                float maximumDistance = Mathf.Max(
                    statsRect.rect.height, candidate.rect.height) * 1.5f;
                if (verticalDistance > maximumDistance)
                    continue;
                Color color = image.color;
                bool orange = color.a > 0.25f && color.r > 0.7f &&
                    color.g > 0.15f && color.g < 0.75f &&
                    color.b < 0.35f && color.r > color.g;
                float score = verticalDistance + (orange ? 0f : 1000f);
                if (score < bestScore) {
                    bestScore = score;
                    best = candidate;
                }
            }
            return best;
        }

        private static string GetInspectionVehicleDisplayName(CarLoader loader)
        {
            if (loader == null || string.IsNullOrEmpty(loader.carToLoad))
                return "?";

            try {
                GameManager manager = GlobalState.GameManager;
                if (manager == null)
                    manager = Singleton<GameManager>.Instance;
                CarBundleLoader bundleLoader = manager != null ?
                    manager.CarBundleLoader : null;
                if (bundleLoader != null) {
                    string name = bundleLoader.GetCarNameWithSuffix(
                        loader.carToLoad, loader.ConfigVersion);
                    if (!string.IsNullOrEmpty(name))
                        return name;
                }
            } catch {
            }

            string id = loader.carToLoad;
            if (id.StartsWith("car_", StringComparison.OrdinalIgnoreCase))
                id = id.Substring(4);
            return id.Replace('_', ' ');
        }

        private static void DestroyInspectionVehicleTitle()
        {
            NativeUiFactory.DestroyNativeAccentTextPanel(
                inspectionVehicleTitlePanel);
            inspectionVehicleTitlePanel = null;
            inspectionVehicleTitleLoaderId = -1;
            inspectionVehicleTitleDirty = true;
        }

        private static void UpdateInspectionSystemListUi(CarLoader loader)
        {
            if (!inspectionSystemsOverlayActive &&
                !InspectionInputSystem.IsFreeViewActive) {
                if (inspectionSystemListVisible)
                    DestroyInspectionSystemList();
                return;
            }
            if (!inspectionSystemListVisible)
                return;
            if (!IsValidUnityObject(loader))
                loader = IsValidUnityObject(inspectionResetLoader) ?
                    inspectionResetLoader : null;
            if (loader == null)
                return;
            RefreshInspectionSystemList(loader);
        }

        private static void RefreshInspectionSystemList(CarLoader loader)
        {
            if (!inspectionSystemListVisible || loader == null)
                return;
            int loaderId;
            if (!TryGetVehicleCacheId(loader, out loaderId))
                return;
            if (!inspectionSystemListDirty &&
                inspectionSystemListLoaderId == loaderId &&
                inspectionSystemListPanel != null &&
                IsValidUnityObject(inspectionSystemListPanel.Rect))
                return;

            DestroyInspectionSystemListPanel();
            if (!BuildInspectionSystemListPanel(loader))
                return;
            inspectionSystemListLoaderId = loaderId;
            inspectionSystemListDirty = false;
        }

        private static bool BuildInspectionSystemListPanel(CarLoader loader)
        {
            try {
                GameObject statsObject = GameObject.Find(
                    "!!Logic/Canvas/StatsContainer");
                if (statsObject == null)
                    statsObject = GameObject.Find("StatsContainer");
                RectTransform statsRect = statsObject != null ?
                    statsObject.GetComponent<RectTransform>() : null;
                if (statsRect == null)
                    return false;

                int skillLevel = GetInspectionSkillLevel();
                if (skillLevel <= 0)
                    return false;
                List<NativeUiFactory.NativeProgressTableRow> entries =
                    GetInspectionSystemListEntries(loader);
                if (entries.Count == 0)
                    return false;

                NativeUiFactory.NativeProgressTableHandle panel =
                    NativeUiFactory.CreateNativeProgressTable(statsRect,
                        "CMS21GameplayPlus_SharpEye_SystemList",
                        GetInspectionHintLabel(
                            "LOC_SharpEyeSystemHeaderName"),
                        GetInspectionHintLabel(
                            "LOC_SharpEyeSystemHeaderAvailable"),
                        GetInspectionHintLabel(
                            "LOC_SharpEyeSystemHeaderProgress"),
                        entries);
                if (panel == null || panel.Rect == null)
                    return false;

                RectTransform panelRect = panel.Rect;
                panelRect.anchorMin = new Vector2(1f, 1f);
                panelRect.anchorMax = new Vector2(1f, 1f);
                panelRect.pivot = new Vector2(1f, 1f);
                panelRect.anchoredPosition = new Vector2(0f,
                    -statsRect.rect.height - 4f);
                panelRect.localScale = Vector3.one;
                panelRect.SetAsLastSibling();
                inspectionSystemListPanel = panel;
                return true;
            } catch {
                DestroyInspectionSystemListPanel();
                return false;
            }
        }

        private static List<NativeUiFactory.NativeProgressTableRow>
            GetInspectionSystemListEntries(CarLoader loader)
        {
            List<NativeUiFactory.NativeProgressTableRow> entries =
                new List<NativeUiFactory.NativeProgressTableRow>();
            int skillLevel = GetInspectionSkillLevel();
            for (int section = 0; section < 2; section++) {
                bool isInterior = (section == 1);
                int examined;
                int total;
                GetBodyGroupProgress(loader, isInterior,
                    out examined, out total);
                if (total <= 0)
                    continue;
                entries.Add(CreateInspectionSystemListEntry(
                    isInterior ? ModLocalization.Get("LOC_SharpEyeInterior") :
                        GetBodyDisplayName(),
                    skillLevel >= 1 ? examined : 0,
                    skillLevel >= 1 ? total : 0));
            }

            List<InteractiveObject> systems = GetInspectionSystems(loader);
            HashSet<InspectionSystemGroup> addedGroups =
                new HashSet<InspectionSystemGroup>();
            for (int index = 0; index < systems.Count; index++) {
                InteractiveObject system = systems[index];
                if (system == null)
                    continue;
                InspectionSystemGroup group = GetInspectionSystemGroup(system);
                if (group != InspectionSystemGroup.None &&
                    !addedGroups.Add(group))
                    continue;
                int examined;
                int available;
                int full;
                GetInspectionGroupAvailableProgress(system, skillLevel,
                    out examined, out available, out full);
                if (available <= 0)
                    continue;
                entries.Add(CreateInspectionSystemListEntry(
                    GetLocalizedSystemName(system), examined, available));
            }
            return entries;
        }

        private static NativeUiFactory.NativeProgressTableRow
            CreateInspectionSystemListEntry(string name, int examined,
            int available)
        {
            float progress = available > 0 ?
                Mathf.Clamp01((float)examined / available) : 0f;
            return new NativeUiFactory.NativeProgressTableRow {
                Name = name,
                ExaminedCount = Math.Max(0, examined),
                AvailableCount = Math.Max(0, available),
                ProgressPercent = Mathf.RoundToInt(progress * 100f),
                ProgressFill = progress
            };
        }

        private static void DestroyInspectionSystemListPanel()
        {
            NativeUiFactory.DestroyNativeProgressTable(
                inspectionSystemListPanel);
            inspectionSystemListPanel = null;
            inspectionSystemListLoaderId = -1;
        }

        private static void DestroyInspectionSystemList()
        {
            DestroyInspectionSystemListPanel();
            inspectionSystemListVisible = false;
            inspectionSystemListDirty = true;
        }

        private static void MarkInspectionProgressChanged()
        {
            indicatorDirty = true;
            inspectionVehicleProgressDirty = true;
            inspectionVehicleTitleDirty = true;
            inspectionSystemListDirty = true;
        }

        private static void ResetInspectionVehicleProgressCache()
        {
            inspectionVehicleProgressLoaderId = -1;
            inspectionVehicleProgressDirty = true;
            inspectionVehicleHasProgress = false;
            inspectionVehicleExaminedCount = 0;
            inspectionVehicleTotalCount = 0;
            inspectionVehicleTitleDirty = true;
            inspectionSystemListDirty = true;
        }

        private static void RefreshInspectionVehicleProgressCache(
            CarLoader loader)
        {
            if (loader == null)
                return;
            int loaderId;
            if (!TryGetVehicleCacheId(loader, out loaderId))
                return;
            if (!inspectionVehicleProgressDirty &&
                inspectionVehicleProgressLoaderId == loaderId)
                return;

            int examinedCount = 0;
            int totalCount = 0;
            GetBodyProgress(loader, null, out examinedCount, out totalCount);
            List<InteractiveObject> systems = GetInspectionSystems(loader);
            for (int index = 0; index < systems.Count; index++) {
                InteractiveObject system = systems[index];
                if (system == null)
                    continue;
                int examined;
                int total;
                GetSystemProgress(system, out examined, out total);
                if (total <= 0)
                    continue;
                totalCount += total;
                examinedCount += Math.Min(total, examined);
            }

            inspectionVehicleProgressLoaderId = loaderId;
            inspectionVehicleExaminedCount = Math.Max(0, examinedCount);
            inspectionVehicleTotalCount = Math.Max(0, totalCount);
            inspectionVehicleHasProgress = inspectionVehicleExaminedCount > 0;
            inspectionVehicleProgressDirty = false;

        }

        private static bool HasVehicleInspectionProgress(CarLoader loader)
        {
            if (loader == null)
                return false;
            RefreshInspectionVehicleProgressCache(loader);
            return inspectionVehicleHasProgress;
        }

        private static void UpdateInspectionResetHints(CarLoader loader,
            bool showExamineHint, bool examineHeld, bool freeViewActive)
        {
            if (loader == null) {
                HideInspectionActionHints();
                return;
            }
            if (examineHeld) {
                HideInspectionActionHints();
                SuppressInspectionFooterForHold();
                return;
            }

            bool examineHintWasVisible = inspectionExamineHintVisible;
            bool systemResetHintWasVisible =
                inspectionSystemResetHintVisible;
            bool vehicleResetHintWasVisible =
                inspectionVehicleResetHintVisible;
            bool hasVehicleProgress = HasVehicleInspectionProgress(loader);

            CaptureInspectionResetHintSource();
            if (inspectionResetHintSource == null) {
                HideInspectionActionHints();
                return;
            }

            if (showExamineHint) {
                string examineLabel = GetInspectionExamineHintLabel();
                if (!EnsureInspectionExamineHint(examineLabel)) {
                    inspectionExamineHintVisible = false;
                } else if (!inspectionExamineHintVisible ||
                    !string.Equals(inspectionExamineHintLabel, examineLabel,
                        StringComparison.Ordinal)) {
                    UpdateInspectionFooterHint(inspectionExamineHint,
                        examineLabel, true);
                    inspectionExamineHintLabel = examineLabel;
                    inspectionExamineHintVisible = true;
                }
            } else {
                HideInspectionExamineHint();
            }

            if (hasVehicleProgress && EnsureInspectionResetHints()) {
                string problematicLabel = GetInspectionHintLabel(
                    "LOC_SharpEyeAddProblematic");
                if (!inspectionSystemResetHintVisible ||
                    !string.Equals(inspectionSystemResetHintLabel,
                        problematicLabel, StringComparison.Ordinal)) {
                    UpdateInspectionFooterHint(inspectionSystemResetHint,
                        problematicLabel, true);
                    inspectionSystemResetHintLabel = problematicLabel;
                    inspectionSystemResetHintVisible = true;
                }
                SetInspectionShoppingListHintHoldProgress(
                    inspectionSystemResetHint,
                    ref inspectionProblematicAddHintProgress,
                    inspectionProblematicAddHoldProgress /
                        GetSharpEyeShoppingListHoldSeconds());

                string allLabel = GetInspectionHintLabel(
                    "LOC_SharpEyeAddAll");
                if (!inspectionVehicleResetHintVisible ||
                    !string.Equals(inspectionVehicleResetHintLabel, allLabel,
                        StringComparison.Ordinal)) {
                    UpdateInspectionFooterHint(inspectionVehicleResetHint,
                        allLabel, true);
                    inspectionVehicleResetHintLabel = allLabel;
                    inspectionVehicleResetHintVisible = true;
                }
                SetInspectionShoppingListHintHoldProgress(
                    inspectionVehicleResetHint,
                    ref inspectionAllAddHintProgress,
                    inspectionAllAddHoldProgress /
                        GetSharpEyeShoppingListHoldSeconds());
            } else {
                HideInspectionResetActionHints();
            }

            if (GetInspectionSkillLevel() > 0)
                ShowInspectionSystemsHint();
            else
                HideInspectionShowSystemsHint();
            ShowInspectionFreeViewHint(freeViewActive);
            if (freeViewActive)
                HideInspectionBodyViewHint();
            else
                ShowInspectionBodyViewHint();
            if (inspectionExamineHintVisible &&
                IsValidInspectionHintHandle(inspectionExamineHint) &&
                inspectionExamineHint.Rect.GetSiblingIndex() != 0)
                inspectionExamineHint.Rect.SetAsFirstSibling();
            if (examineHintWasVisible != inspectionExamineHintVisible ||
                systemResetHintWasVisible !=
                    inspectionSystemResetHintVisible ||
                vehicleResetHintWasVisible !=
                    inspectionVehicleResetHintVisible)
                UpdateInspectionHintHostVisibility();
        }

        private static void ShowInspectionSystemsHint()
        {
            if (inspectionResetHintSource == null)
                return;
            string label = GetInspectionHintLabel(
                inspectionSystemListVisible ?
                    "LOC_SharpEyeHideSystems" :
                    "LOC_SharpEyeShowSystems");
            if (!IsValidInspectionHintHandle(inspectionShowSystemsHint)) {
                inspectionShowSystemsHint = null;
                inspectionShowSystemsHint = CreateInspectionFooterHint(
                    "CMS21GameplayPlus_SharpEye_ShowSystems",
                    new string[] { "T" }, label, false, 0f);
                PrepareInspectionHintHost(inspectionShowSystemsHint);
            }
            if (!IsValidInspectionHintHandle(inspectionShowSystemsHint))
                return;
            bool wasVisible = inspectionShowSystemsHintVisible;
            if (!wasVisible || !string.Equals(inspectionShowSystemsHintLabel,
                    label, StringComparison.Ordinal)) {
                UpdateInspectionFooterHint(
                    inspectionShowSystemsHint, label, true);
                inspectionShowSystemsHintLabel = label;
                inspectionShowSystemsHintVisible = true;
                if (!wasVisible)
                    UpdateInspectionHintHostVisibility();
            }
        }
        private static void ShowInspectionBodyViewHint()
        {
            if (inspectionResetHintSource == null)
                return;
            string label = NativeUiFactory.FormatNativeHintAccentSuffix(
                GetInspectionHintLabel("LOC_SharpEyeModeName"),
                GetInspectionHintLabel(
                    InspectionInputSystem.ActiveView ==
                        InspectionInputSystem.SharpEyeView.Mechanisms ?
                        "LOC_SharpEyeBodyAndInterior" :
                    InspectionInputSystem.ActiveView ==
                        InspectionInputSystem.SharpEyeView.Body ?
                        "LOC_SharpEyeInterior" :
                        "LOC_SharpEyeMechanisms"));
            if (!IsValidInspectionHintHandle(inspectionBodyViewHint)) {
                inspectionBodyViewHint = null;
                inspectionBodyViewHint = CreateInspectionFooterHint(
                    "CMS21GameplayPlus_SharpEye_BodyView",
                    new string[] { "Tab" }, label, false, 0f);
                if (inspectionBodyViewHint != null &&
                    inspectionBodyViewHint.Label != null)
                    inspectionBodyViewHint.Label.supportRichText = true;
                PrepareInspectionHintHost(inspectionBodyViewHint);
            }
            if (!IsValidInspectionHintHandle(inspectionBodyViewHint))
                return;
            bool wasVisible = inspectionBodyViewHintVisible;
            if (!wasVisible || !string.Equals(inspectionBodyViewHintLabel,
                    label, StringComparison.Ordinal)) {
                UpdateInspectionFooterHint(inspectionBodyViewHint, label,
                    true);
                inspectionBodyViewHintLabel = label;
                inspectionBodyViewHintVisible = true;
                if (!wasVisible)
                    UpdateInspectionHintHostVisibility();
            }
        }

        private static void ShowInspectionFreeViewHint(bool freeViewActive)
        {
            if (inspectionResetHintSource == null)
                return;
            string label = GetInspectionHintLabel(
                freeViewActive ?
                    "LOC_SharpEyeInspectionView" :
                    "LOC_SharpEyeFreeView");
            if (!IsValidInspectionHintHandle(inspectionFreeViewHint)) {
                inspectionFreeViewHint = null;
                inspectionFreeViewHint = CreateInspectionFooterHint(
                    "CMS21GameplayPlus_SharpEye_FreeView",
                    new string[] { "V" }, label, false, 0f);
                PrepareInspectionHintHost(inspectionFreeViewHint);
            }
            if (!IsValidInspectionHintHandle(inspectionFreeViewHint))
                return;
            bool wasVisible = inspectionFreeViewHintVisible;
            if (!wasVisible || !string.Equals(inspectionFreeViewHintLabel,
                    label, StringComparison.Ordinal)) {
                UpdateInspectionFooterHint(inspectionFreeViewHint, label,
                    true);
                inspectionFreeViewHintLabel = label;
                inspectionFreeViewHintVisible = true;
                if (!wasVisible)
                    UpdateInspectionHintHostVisibility();
            }
        }

        private static string GetInspectionExamineHintLabel()
        {
            return GetInspectionHintLabel("LOC_SharpEyeExamine");
        }

        private static string GetInspectionHintLabel(string key)
        {
            string text = ModLocalization.Get(key);
            return !string.IsNullOrEmpty(text) ?
                text.ToUpperInvariant() : string.Empty;
        }

        private static bool IsValidInspectionHintHandle(
            NativeUiFactory.FooterHintHandle handle)
        {
            return handle != null && IsValidUnityObject(handle.Rect);
        }

        private static bool EnsureInspectionExamineHint(string label)
        {
            if (inspectionResetHintSource == null)
                return false;
            if (!IsValidInspectionHintHandle(inspectionExamineHint)) {
                inspectionExamineHint = null;
                inspectionExamineHint = CreateInspectionFooterHint(
                    "CMS21GameplayPlus_SharpEye_Examine", null, label, true,
                    GetSharpEyeHoldSeconds());
                PrepareInspectionHintHost(inspectionExamineHint);
            }
            return IsValidInspectionHintHandle(inspectionExamineHint);
        }
        private static bool EnsureInspectionResetHints()
        {
            if (inspectionResetHintSource == null)
                return false;
            if (!IsValidInspectionHintHandle(inspectionSystemResetHint)) {
                inspectionSystemResetHint = null;
                inspectionSystemResetHint = CreateInspectionFooterHint(
                    "CMS21GameplayPlus_SharpEye_AddProblematic",
                    new string[] { "LeftAlt" },
                    GetInspectionHintLabel("LOC_SharpEyeAddProblematic"),
                    true, GetSharpEyeShoppingListHoldSeconds());
                PrepareInspectionHintHost(inspectionSystemResetHint);
            }
            if (!IsValidInspectionHintHandle(inspectionVehicleResetHint)) {
                inspectionVehicleResetHint = null;
                inspectionVehicleResetHint = CreateInspectionFooterHint(
                    "CMS21GameplayPlus_SharpEye_AddAll",
                    new string[] { "Space" },
                    GetInspectionHintLabel("LOC_SharpEyeAddAll"), true,
                    GetSharpEyeShoppingListHoldSeconds());
                PrepareInspectionHintHost(inspectionVehicleResetHint);
            }
            return IsValidInspectionHintHandle(inspectionSystemResetHint) &&
                IsValidInspectionHintHandle(inspectionVehicleResetHint);
        }

        private static NativeUiFactory.FooterHintHandle
            CreateInspectionFooterHint(string name, string[] keys,
            string label, bool canHold, float timeToHold)
        {
            ControlDescription source =
                inspectionResetHintSource as ControlDescription;
            if (!IsValidUnityObject(source))
                return null;
            NativeUiFactory.ControlHintRowHandle row =
                NativeUiFactory.CreateNativeFooterHint(source, name, keys,
                    label, null, null,
                    DescriptionInputHandlingMethod.ButtonDown, canHold,
                    timeToHold, true);
            return row != null && row.Hints.Count > 0 ?
                row.Hints[0] : null;
        }

        private static void UpdateInspectionFooterHint(
            NativeUiFactory.FooterHintHandle handle, string label,
            bool active)
        {
            NativeUiFactory.UpdateFooterHint(handle, label, active);
            NativeUiFactory.SetFooterHintActive(handle, active);
            NativeUiFactory.SetFooterHintPassive(handle);
        }

        private static void PrepareInspectionHintHost(
            NativeUiFactory.FooterHintHandle handle)
        {
            if (!IsValidInspectionHintHandle(handle) ||
                !IsValidUnityObject(inspectionHintHost))
                return;
            if (handle.Rect.parent != inspectionHintHost) {
                handle.Rect.SetParent(inspectionHintHost, true);
                handle.Rect.SetAsLastSibling();
                if (handle.Row != null)
                    handle.Row.Parent = inspectionHintHost;
            }
            NativeUiFactory.SetFooterHintPassive(handle);
        }

        private static void UpdateInspectionHintHostVisibility()
        {
            Transform host = inspectionHintHost;
            Component source = inspectionResetHintSource as Component;
            if (!IsValidUnityObject(host) || !IsValidUnityObject(source)) {
                inspectionHintHost = null;
                return;
            }

            bool customVisible = inspectionExamineHintVisible ||
                inspectionSystemResetHintVisible ||
                inspectionVehicleResetHintVisible ||
                inspectionShowSystemsHintVisible ||
                inspectionFreeViewHintVisible ||
                inspectionBodyViewHintVisible;
            bool nativeActive = IsNativeExamineUiActive();
            if (!customVisible) {
                RestoreInspectionHintHost(nativeActive);
                return;
            }

            if (!host.gameObject.activeSelf) {
                if (!inspectionHintHostForcedActive) {
                    inspectionHintHostWasActiveSelf =
                        host.gameObject.activeSelf;
                    inspectionHintHostForcedActive = true;
                }
                host.gameObject.SetActive(true);
            }

            if (nativeActive) {
                RestoreInspectionHintSource();
                return;
            }

            if (source.gameObject.activeSelf) {
                if (!inspectionHintSourceSuppressed) {
                    inspectionHintSourceWasActiveSelf =
                        source.gameObject.activeSelf;
                    inspectionHintSourceSuppressed = true;
                }
                source.gameObject.SetActive(false);
                RectTransform hostRect = host as RectTransform;
                if (hostRect != null)
                    UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(
                        hostRect);
            }
        }

        private static void RestoreInspectionHintHost(bool nativeActive)
        {
            RestoreInspectionHintSource();
            if (!inspectionHintHostForcedActive || nativeActive)
                return;
            if (IsValidUnityObject(inspectionHintHost))
                inspectionHintHost.gameObject.SetActive(
                    inspectionHintHostWasActiveSelf);
            else
                inspectionHintHost = null;
            inspectionHintHostForcedActive = false;
            inspectionHintHostWasActiveSelf = false;
        }

        private static void RestoreInspectionHintSource()
        {
            if (!inspectionHintSourceSuppressed)
                return;
            Component source = inspectionResetHintSource as Component;
            if (IsValidUnityObject(source)) {
                source.gameObject.SetActive(inspectionHintSourceWasActiveSelf);
                RectTransform hostRect = inspectionHintHost as RectTransform;
                if (IsValidUnityObject(hostRect))
                    UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(
                        hostRect);
            }
            inspectionHintSourceSuppressed = false;
            inspectionHintSourceWasActiveSelf = false;
        }

        private static void SetInspectionShoppingListHintHoldProgress(
            NativeUiFactory.FooterHintHandle handle, ref float cached,
            float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(cached, value))
                return;
            NativeUiFactory.SetFooterHintHoldProgress(handle, value);
            cached = value;
        }

        private static void HideInspectionExamineHint()
        {
            if (!inspectionExamineHintVisible)
                return;
            UpdateInspectionFooterHint(
                inspectionExamineHint, inspectionExamineHintLabel ??
                    string.Empty, false);
            inspectionExamineHintVisible = false;
        }

        private static void HideInspectionSystemResetHint()
        {
            if (!inspectionSystemResetHintVisible)
                return;
            SetInspectionShoppingListHintHoldProgress(
                inspectionSystemResetHint,
                ref inspectionProblematicAddHintProgress, 0f);
            UpdateInspectionFooterHint(inspectionSystemResetHint,
                inspectionSystemResetHintLabel ?? GetInspectionHintLabel(
                    "LOC_SharpEyeAddProblematic"), false);
            inspectionSystemResetHintVisible = false;
        }

        private static void HideInspectionVehicleResetHint()
        {
            if (!inspectionVehicleResetHintVisible)
                return;
            SetInspectionShoppingListHintHoldProgress(
                inspectionVehicleResetHint,
                ref inspectionAllAddHintProgress, 0f);
            UpdateInspectionFooterHint(inspectionVehicleResetHint,
                inspectionVehicleResetHintLabel ?? GetInspectionHintLabel(
                    "LOC_SharpEyeAddAll"), false);
            inspectionVehicleResetHintVisible = false;
        }

        private static void HideInspectionResetActionHints()
        {
            HideInspectionSystemResetHint();
            HideInspectionVehicleResetHint();
        }

        private static void HideInspectionShowSystemsHint()
        {
            if (!inspectionShowSystemsHintVisible)
                return;
            UpdateInspectionFooterHint(
                inspectionShowSystemsHint,
                inspectionShowSystemsHintLabel ?? GetInspectionHintLabel(
                    inspectionSystemsOverlayActive ?
                        "LOC_SharpEyeHideSystems" :
                        "LOC_SharpEyeShowSystems"), false);
            inspectionShowSystemsHintVisible = false;
            UpdateInspectionHintHostVisibility();
        }

        private static void HideInspectionBodyViewHint()
        {
            if (!inspectionBodyViewHintVisible)
                return;
            UpdateInspectionFooterHint(inspectionBodyViewHint,
                inspectionBodyViewHintLabel ?? string.Empty, false);
            inspectionBodyViewHintVisible = false;
            UpdateInspectionHintHostVisibility();
        }

        private static void HideInspectionFreeViewHint()
        {
            if (!inspectionFreeViewHintVisible)
                return;
            UpdateInspectionFooterHint(inspectionFreeViewHint,
                inspectionFreeViewHintLabel ?? GetInspectionHintLabel(
                    "LOC_SharpEyeFreeView"), false);
            inspectionFreeViewHintVisible = false;
            UpdateInspectionHintHostVisibility();
        }

        private static void HideInspectionActionHints()
        {
            bool changed = inspectionExamineHintVisible ||
                inspectionSystemResetHintVisible ||
                inspectionVehicleResetHintVisible;
            HideInspectionExamineHint();
            HideInspectionResetActionHints();
            if (changed)
                UpdateInspectionHintHostVisibility();
        }

        private static void HideInspectionResetHints()
        {
            bool showSystemsHintWasVisible = inspectionShowSystemsHintVisible;
            bool actionHintsVisible = inspectionExamineHintVisible ||
                inspectionSystemResetHintVisible ||
                inspectionVehicleResetHintVisible;
            HideInspectionExamineHint();
            HideInspectionResetActionHints();
            HideInspectionShowSystemsHint();
            HideInspectionFreeViewHint();
            HideInspectionBodyViewHint();
            if (!showSystemsHintWasVisible && actionHintsVisible)
                UpdateInspectionHintHostVisibility();
        }

        private static void DestroyInspectionResetHints()
        {
            RestoreInspectionHintHost(IsNativeExamineUiActive());
            NativeUiFactory.DestroyFooterHint(inspectionExamineHint);
            NativeUiFactory.DestroyFooterHint(inspectionSystemResetHint);
            NativeUiFactory.DestroyFooterHint(inspectionVehicleResetHint);
            NativeUiFactory.DestroyFooterHint(inspectionShowSystemsHint);
            NativeUiFactory.DestroyFooterHint(inspectionFreeViewHint);
            NativeUiFactory.DestroyFooterHint(inspectionBodyViewHint);
            inspectionExamineHint = null;
            inspectionSystemResetHint = null;
            inspectionVehicleResetHint = null;
            inspectionShowSystemsHint = null;
            inspectionFreeViewHint = null;
            inspectionBodyViewHint = null;
            inspectionResetHintSource = null;
            inspectionResetHintSourceSearchAttempted = false;
            inspectionHintHost = null;
            inspectionHintHostForcedActive = false;
            inspectionHintHostWasActiveSelf = false;
            inspectionHintSourceSuppressed = false;
            inspectionHintSourceWasActiveSelf = false;
            inspectionFooterHoldSuppressed = false;
            inspectionFooterHoldWasActiveSelf = false;
            inspectionExamineHintVisible = false;
            inspectionSystemResetHintVisible = false;
            inspectionVehicleResetHintVisible = false;
            inspectionShowSystemsHintVisible = false;
            inspectionFreeViewHintVisible = false;
            inspectionBodyViewHintVisible = false;
            inspectionProblematicAddHintProgress = 0f;
            inspectionAllAddHintProgress = 0f;
            inspectionExamineHintLabel = null;
            inspectionSystemResetHintLabel = null;
            inspectionVehicleResetHintLabel = null;
            inspectionShowSystemsHintLabel = null;
            inspectionFreeViewHintLabel = null;
            inspectionBodyViewHintLabel = null;
        }

        private static void ResetExaminationHold()
        {
            if (examinationHoldProgress <= 0f)
                return;
            examinationHoldProgress = 0f;
            SetSharpEyeCursorFill(0f);
        }

        private static bool AdvanceExaminationHold()
        {
            examinationHoldProgress = Mathf.Clamp01(examinationHoldProgress +
                Time.deltaTime / GetSharpEyeHoldSeconds());
            SetSharpEyeCursorFill(examinationHoldProgress);
            if (examinationHoldProgress < 1f)
                return false;
            ResetExaminationHold();
            return true;
        }

        private static bool ProcessOneBodyStep(CarLoader loader,
            BodyPartSlot preferredSlot, bool includeMissingParts = true)
        {
            List<BodyPartSlot> parts = GetBodyParts(loader);
            bool isBodyView = InspectionInputSystem.IsBodyViewActive;
            bool isInteriorView = InspectionInputSystem.IsInteriorViewActive;
            if (preferredSlot != null &&
                (!isBodyView || (IsInteriorBodyPartId(preferredSlot.Name) ==
                    isInteriorView)) &&
                !IsBodyPartExamined(preferredSlot)) {
                if (IsBodyPartUnmounted(preferredSlot)) {
                    if (includeMissingParts &&
                        ExamineMissingBodyPart(loader, preferredSlot))
                        return true;
                } else if (ExaminePresentBodyPart(loader, preferredSlot)) {
                    return true;
                }
            }
            for (int index = 0; index < parts.Count; index++) {
                BodyPartSlot slot = parts[index];
                if (slot == null || IsBodyPartExamined(slot) ||
                    IsBodyPartUnmounted(slot) ||
                    (isBodyView && (IsInteriorBodyPartId(slot.Name) !=
                        isInteriorView)))
                    continue;
                if (ExaminePresentBodyPart(loader, slot))
                    return true;
            }
            if (!includeMissingParts)
                return false;
            for (int index = 0; index < parts.Count; index++) {
                BodyPartSlot slot = parts[index];
                if (slot == null || IsBodyPartExamined(slot) ||
                    !IsBodyPartUnmounted(slot) ||
                    (isBodyView && (IsInteriorBodyPartId(slot.Name) !=
                        isInteriorView)))
                    continue;
                if (ExamineMissingBodyPart(loader, slot))
                    return true;
            }
            return false;
        }

        private static bool ExaminePresentBodyPart(CarLoader loader,
            BodyPartSlot slot)
        {
            if (slot == null || slot.Part == null || IsBodyPartExamined(slot))
                return false;

            PartScript part = slot.Part as PartScript;
            if (IsValidUnityObject(part)) {
                processingCustomPartExamine = true;
                try {
                    part.Examine(true);
                } finally {
                    processingCustomPartExamine = false;
                }
            } else {
                SetBodyPartExamined(loader, slot);
            }
            bool examined = IsBodyPartExamined(slot);
            if (!examined)
                return false;
            ShowPresentBodyPartPopup(slot);
            return true;
        }

        private static bool ExamineMissingBodyPart(CarLoader loader,
            BodyPartSlot slot)
        {
            SetBodyPartExamined(loader, slot);
            if (!IsBodyPartExamined(slot))
                return false;
            ShowMissingPartPopup(slot.Id);
            return true;
        }

        private static bool IsBodyPartUnmounted(BodyPartSlot slot)
        {
            if (slot == null)
                return false;
            bool wasUnmounted;
            if (NativeBodyUnmountedSlots.TryGetValue(slot,
                    out wasUnmounted))
                return wasUnmounted;
            PartScript mountedPart = slot.Part as PartScript;
            if (IsValidUnityObject(mountedPart))
                return IsUnmountedPart(mountedPart);
            if (IsValidUnityObject(slot.InteriorTarget)) {
                object value = ReadMember(slot.Part, "Unmounted");
                return value != null ? ToBool(value) : slot.ForceUnmounted;
            }
            return slot.ForceUnmounted || slot.Part == null ||
                ToBool(ReadMember(slot.Part, "Unmounted"));
        }

        private static bool TryReadBodyInspectionMask(string mask,
            out int condition)
        {
            condition = 0;
            if (string.IsNullOrEmpty(mask) || mask.Length < BodyMaskLength ||
                mask[BodyMaskExaminedIndex] != '1')
                return false;

            for (int bit = 0; bit < BodyMaskConditionBits; bit++) {
                char value = mask[BodyMaskConditionIndex + bit];
                if (value == '1')
                    condition |= 1 << bit;
                else if (value != '0')
                    return false;
            }
            return condition <= BodyConditionPercent;
        }

        private static int GetBodyConditionPercent(float condition)
        {
            return Mathf.RoundToInt(Mathf.Clamp01(condition) * BodyConditionPercent);
        }

        private static bool IsBodyPartExamined(BodyPartSlot slot)
        {
            if (slot == null)
                return false;
            if (slot.Part == null)
                return slot.MissingWithoutPartExamined;
            PartScript part = slot.Part as PartScript;
            if (IsValidUnityObject(part))
                return part.IsExamined;
            CarPart bodyPart = slot.Part as CarPart;
            int condition;
            return bodyPart != null &&
                TryReadBodyInspectionMask(bodyPart.AdditionalString, out condition) &&
                (IsBodyPartUnmounted(slot) ||
                    condition == GetBodyConditionPercent(bodyPart.Condition));
        }

        private static string GetVehicleStorageKey(CarLoader loader)
        {
            if (loader == null || !loader.IsCarLoaded() || loader.LicensePlatesData == null)
                return null;
            string plate = loader.LicensePlatesData.FactoryLicensePlateNumber;
            if (string.IsNullOrEmpty(plate))
                return null;
            return loader.carToLoad + "|" + loader.ConfigVersion + "|" + plate;
        }

        private static string GetBodySlotStorageKey(BodyPartSlot slot)
        {
            CarPart part = slot.Part as CarPart;
            if (part != null && part.handle != null)
                return part.handle.name;
            if (slot.InteriorTarget != null)
                return slot.InteriorTarget.gameObject.name;
            return null;
        }

        private static Dictionary<string, Dictionary<string, string>> GetBodyInspectionData()
        {
            InspectionUserData data = InspectionData.Current;
            if (data.BodyInspection == null)
                data.BodyInspection = new Dictionary<string, Dictionary<string, string>>();
            return data.BodyInspection;
        }

        private static void StoreBodyInspection(CarLoader loader, BodyPartSlot slot,
            string value)
        {
            string vehicleKey = GetVehicleStorageKey(loader);
            string slotKey = GetBodySlotStorageKey(slot);
            if (string.IsNullOrEmpty(vehicleKey) || string.IsNullOrEmpty(slotKey))
                return;

            var data = GetBodyInspectionData();
            Dictionary<string, string> parts;
            if (!data.TryGetValue(vehicleKey, out parts)) {
                parts = new Dictionary<string, string>();
                data.Add(vehicleKey, parts);
            }
            string previous;
            if (parts.TryGetValue(slotKey, out previous) && previous == value)
                return;
            parts[slotKey] = value;
            InspectionData.MarkDirty();
        }

        private static void RestoreBodyInspection(CarLoader loader, List<BodyPartSlot> slots)
        {
            string vehicleKey = GetVehicleStorageKey(loader);
            Dictionary<string, string> parts;
            if (string.IsNullOrEmpty(vehicleKey) ||
                !GetBodyInspectionData().TryGetValue(vehicleKey, out parts) || parts == null)
                return;

            foreach (BodyPartSlot slot in slots) {
                string slotKey = GetBodySlotStorageKey(slot);
                string value;
                if (string.IsNullOrEmpty(slotKey) || !parts.TryGetValue(slotKey, out value))
                    continue;
                if (slot.Part == null) {
                    slot.MissingWithoutPartExamined = true;
                    continue;
                }
                CarPart part = slot.Part as CarPart;
                if (part == null || string.IsNullOrEmpty(value) ||
                    value.Length != BodyMaskLength - BodyMaskExaminedIndex)
                    continue;

                int condition;
                string mask = part.AdditionalString;
                if (TryReadBodyInspectionMask(mask, out condition))
                    continue;
                string restored = (!string.IsNullOrEmpty(mask) &&
                    mask[BodyMaskMarkerIndex] == '1' ? "1" : "0") + value;
                if (TryReadBodyInspectionMask(restored, out condition))
                    part.AdditionalString = restored;
            }
        }

        private static void SetBodyPartExamined(CarLoader loader, BodyPartSlot slot)
        {
            if (slot == null)
                return;
            if (slot.Part == null) {
                slot.MissingWithoutPartExamined = true;
                StoreBodyInspection(loader, slot, "1");
                return;
            }
            PartScript part = slot.Part as PartScript;
            if (IsValidUnityObject(part)) {
                part.IsExamined = true;
                return;
            }
            CarPart bodyPart = slot.Part as CarPart;
            if (bodyPart == null)
                return;

            string previous = bodyPart.AdditionalString;
            char[] mask = new char[BodyMaskLength];
            mask[BodyMaskMarkerIndex] = !string.IsNullOrEmpty(previous) &&
                previous[BodyMaskMarkerIndex] == '1' ? '1' : '0';
            mask[BodyMaskExaminedIndex] = '1';
            int condition = GetBodyConditionPercent(bodyPart.Condition);
            for (int bit = 0; bit < BodyMaskConditionBits; bit++)
                mask[BodyMaskConditionIndex + bit] =
                    (condition & (1 << bit)) != 0 ? '1' : '0';
            bodyPart.AdditionalString = new string(mask);
            StoreBodyInspection(loader, slot, bodyPart.AdditionalString.Substring(BodyMaskExaminedIndex));
        }

        private static BodyMountBinding BeginBodyMountInspection(GameScript game)
        {
            if (!IsModifiedSharpEyeEnabled || !GlobalState.IsGarageSceneActive ||
                game == null)
                return null;

            CarLoader loader = game.GetIOMouseOverCarLoader2();
            if (!IsValidUnityObject(loader) || !loader.IsCarLoaded() ||
                game.SelectedToMount == null)
                return null;

            string target = game.IOMouseOverType;
            if (string.IsNullOrEmpty(target) || target.Length <= 1)
                return null;
            CarPart part = loader.GetCarPart(target.Substring(1));
            if (part == null || !part.Unmounted || part.TakeOnOffInProgress ||
                part.handle == null)
                return null;
            InteractiveObject interactive = part.handle.GetComponent<InteractiveObject>();
            if (!IsValidUnityObject(interactive))
                return null;

            BodyPartSlot slot = null;
            foreach (BodyPartSlot candidate in GetBodyParts(loader)) {
                CarPart candidatePart = candidate.Part as CarPart;
                if (candidatePart != null && candidatePart.Pointer == part.Pointer) {
                    slot = candidate;
                    break;
                }
            }
            if (slot == null)
                return null;

            int id = interactive.GetInstanceID();
            BodyMountBinding previousBinding;
            if (PendingBodyMounts.TryGetValue(id, out previousBinding))
                ReleaseBodyMountBinding(previousBinding);

            BodyMountBinding binding = new BodyMountBinding {
                Id = id,
                Loader = loader,
                Root = loader.GetRootTransform(),
                Slot = slot,
                Part = part,
                Interactive = interactive,
                Previous = interactive.OnTakeOnFinished
            };
            binding.Callback = new Action(delegate {
                if (binding.Previous != null)
                    binding.Previous.Invoke();
                CompleteBodyMountInspection(binding);
            });
            interactive.OnTakeOnFinished = binding.Callback;
            PendingBodyMounts[id] = binding;
            return binding;
        }

        private static void CompleteBodyMountInspection(BodyMountBinding binding)
        {
            BodyMountBinding current;
            if (!PendingBodyMounts.TryGetValue(binding.Id, out current) ||
                current != binding)
                return;

            try {
                ReleaseBodyMountBinding(binding);
                if (!IsModifiedSharpEyeEnabled || !GlobalState.IsGarageSceneActive ||
                    !IsValidUnityObject(binding.Loader) ||
                    binding.Loader.GetRootTransform() != binding.Root ||
                    binding.Part.Unmounted)
                    return;

                SetBodyPartExamined(binding.Loader, binding.Slot);
                MarkInspectionProgressChanged();
            } catch (Exception exception) {
                ModLogger.Log("[GP-SHARPEYE] Body mount completion: " + exception,
                    Types.LoggingLevels.Warning);
            }
        }

        private static void ReleaseBodyMountBinding(BodyMountBinding binding)
        {
            PendingBodyMounts.Remove(binding.Id);
            if (!IsValidUnityObject(binding.Interactive))
                return;
            Il2CppSystem.Action callback = binding.Interactive.OnTakeOnFinished;
            if (callback != null && binding.Callback != null &&
                callback.Pointer == binding.Callback.Pointer)
                binding.Interactive.OnTakeOnFinished = binding.Previous;
        }

        private static void ClearBodyMountBindings()
        {
            foreach (BodyMountBinding binding in new List<BodyMountBinding>(
                    PendingBodyMounts.Values))
                ReleaseBodyMountBinding(binding);
        }

        [HarmonyPatch(typeof(GameScript), nameof(GameScript.BodyMount))]
        private static class SharpEyeMountedBodyPartPatch
        {
            private static void Prefix(GameScript __instance, out BodyMountBinding __state)
            {
                __state = null;
                try {
                    __state = BeginBodyMountInspection(__instance);
                } catch (Exception exception) {
                    ModLogger.Log("[GP-SHARPEYE] Body mount setup: " + exception,
                        Types.LoggingLevels.Warning);
                }
            }

            private static void Postfix(BodyMountBinding __state)
            {
                if (__state == null)
                    return;
                try {
                    BodyMountBinding current;
                    if (!PendingBodyMounts.TryGetValue(__state.Id, out current) ||
                        current != __state)
                        return;
                    if (__state.Part.TakeOnOffInProgress)
                        return;
                    if (__state.Part.Unmounted)
                        ReleaseBodyMountBinding(__state);
                    else
                        CompleteBodyMountInspection(__state);
                } catch (Exception exception) {
                    ModLogger.Log("[GP-SHARPEYE] Body mount result: " + exception,
                        Types.LoggingLevels.Warning);
                }
            }
        }

        private static bool TryGetBodyPartCondition(
            BodyPartSlot slot, out float condition)
        {
            condition = 0f;
            if (slot == null)
                return false;
            object value = ReadMember(slot.Part, "Condition");
            if (value == null && IsValidUnityObject(slot.InteriorTarget))
                value = ReadMember(slot.InteriorTarget, "Condition") ??
                    InvokeNoArgs(slot.InteriorTarget, "GetCondition");
            try {
                if (value == null)
                    return false;
                condition = Convert.ToSingle(value,
                    CultureInfo.InvariantCulture);
                return true;
            } catch {
                return false;
            }
        }

        private static float GetBodyPartCondition(BodyPartSlot slot)
        {
            float condition;
            return TryGetBodyPartCondition(slot, out condition) ?
                condition : 0f;
        }

        private static void ShowPresentBodyPartPopup(BodyPartSlot slot)
        {
            if (slot == null || string.IsNullOrEmpty(slot.Id))
                return;
            float condition;
            if (!TryGetBodyPartCondition(slot, out condition))
                return;
            try {
                int percent = GetBodyConditionPercent(condition);
                string color = ColorUtility.ToHtmlStringRGB(
                    GetConditionPopupColor(condition));
                string message = GetPartDisplayName(slot.Id) +
                    " (<color=#" + color + ">" +
                    percent.ToString(CultureInfo.InvariantCulture) +
                    "%</color>)";
                ShowSharpEyeExaminePopup(message);
            } catch {
            }
        }

        private static bool IsInspectionSceneActive()
        {
            return GlobalState.IsGarageSceneActive ||
                GlobalState.IsJunkyardSceneActive ||
                GlobalState.IsBarnSceneActive;
        }

        private static bool IsInspectionMode(gameMode mode)
        {
            if (GlobalState.IsGarageSceneActive ||
                GlobalState.IsBarnSceneActive)
                return mode == gameMode.ExamineGarage;
            return GlobalState.IsJunkyardSceneActive &&
                (mode == gameMode.ExamineGarage ||
                    mode == gameMode.ExamineCondition);
        }

        private static bool IsExamineGarageModeActive()
        {
            try {
                GameMode mode = GameMode.Get();
                return mode != null && IsInspectionMode(
                    mode.GetCurrentMode());
            } catch {
                return false;
            }
        }

        internal static bool ShouldAllowNativeMouseOver()
        {
            return !IsModifiedSharpEyeEnabled ||
                NativeInspectionModeReplacement.ShouldAllowNativeMouseOver();
        }

        private static bool IsExpertProfile()
        {
            if (!IsInspectionSceneActive())
                return false;
            if (!expertProfile.HasValue) {
                GameManager manager = GlobalState.GameManager;
                if (manager == null)
                    manager = Singleton<GameManager>.Instance;
                object data = ReadMember(manager, "GameDataManager");
                object profile = ReadMember(data, "CurrentProfileData");
                string difficulty = ToText(ReadMember(profile, "Difficulty"));
                if (!string.IsNullOrEmpty(difficulty))
                    expertProfile = string.Equals(difficulty, "Expert",
                        StringComparison.Ordinal);
            }
            return expertProfile == true;
        }

        internal static bool IsMountCardMode(gameMode mode)
        {
            return mode == gameMode.GarageDisassemble ||
                mode == gameMode.GarageAssemble ||
                mode == gameMode.InteriorDisassemble ||
                mode == gameMode.InteriorAssemble ||
                mode == gameMode.BonusDisassemble ||
                mode == gameMode.BonusAssemble ||
                mode == gameMode.PartSelect ||
                mode == gameMode.PartSelectMount;
        }

        internal static void UpdateExpertPartCard(PartScript part)
        {
            if (!IsModifiedSharpEyeEnabled || !GlobalState.IsGarageSceneActive ||
                !IsExpertProfile())
                return;
            GameMode mode = GameMode.Get();
            if (mode == null || !IsMountCardMode(mode.GetCurrentMode()))
                return;
            UIManager ui = UIManager.Get();
            Component inspector = ReadMember(ui, "PartInspector") as Component;
            if (!IsValidUnityObject(inspector))
                return;
            bool examined = IsValidUnityObject(part) && part.IsExamined;
            CanvasGroup group = inspector.GetComponent<CanvasGroup>();
            if (!IsValidUnityObject(group))
                return;
            if (expertPartCardGroup != group) {
                RestoreExpertPartCard();
                expertPartCardGroup = group;
                expertPartCardOriginalAlpha = group.alpha;
            }
            float alpha = examined ? 1f : 0f;
            if (group.alpha != alpha)
                group.alpha = alpha;
        }

        private static void RestoreExpertPartCard()
        {
            if (IsValidUnityObject(expertPartCardGroup))
                expertPartCardGroup.alpha = expertPartCardOriginalAlpha;
            expertPartCardGroup = null;
        }

        internal static void HandleNativeBodyConditionInspector(
            GameObject gameObject, string id,
            InteractiveObject interactiveObject)
        {
            if (!IsModifiedSharpEyeEnabled) {
                HideNativeBodyConditionInspector();
                return;
            }
            if (examineModeSessionActive)
                return;
            if (!IsInspectionSceneActive()) {
                HideNativeBodyConditionInspector();
                return;
            }

            try {
                GameMode mode = GameMode.Get();
                gameMode currentModeValue = mode != null ?
                    mode.GetCurrentMode() : default(gameMode);
                bool isExteriorView = currentModeValue == gameMode.Garage;
                bool isInteriorMode = currentModeValue == gameMode.InteriorAssemble ||
                    currentModeValue == gameMode.InteriorDisassemble;
                bool isBodyAssembly = currentModeValue == gameMode.GarageAssemble ||
                    currentModeValue == gameMode.InteriorAssemble;
                if (mode == null || (!isExteriorView && !isBodyAssembly &&
                    !isInteriorMode && currentModeValue != gameMode.GarageDisassemble)) {
                    HideNativeBodyConditionInspector();
                    return;
                }
                if (gameObject == null) {
                    HideNativeBodyConditionInspector();
                    return;
                }
                if (!IsValidUnityObject(interactiveObject)) {
                    HideNativeBodyConditionInspector();
                    return;
                }
                CarLoader loader = GetCarLoader(interactiveObject);
                if (!IsValidUnityObject(loader) && isExteriorView)
                    loader = gameObject.transform.GetComponentInParent<CarLoader>();
                if (!IsValidUnityObject(loader)) {
                    HideNativeBodyConditionInspector();
                    return;
                }

                BodyPartSlot slot = ResolveInteriorBodyCardSlot(loader,
                    gameObject.transform);
                bool isInteriorPart = slot != null;
                if (!isInteriorPart) {
                    if (isInteriorMode || (!isExteriorView &&
                        interactiveObject.gameObject != gameObject)) {
                        HideNativeBodyConditionInspector();
                        return;
                    }
                    slot = ResolveBodyPartSlot(loader, gameObject.transform);
                    if (slot == null && isBodyAssembly)
                        slot = ResolveBodyPartSlot(loader, id);
                    if (slot != null && IsInteriorBodyPartId(slot.Name)) {
                        HideNativeBodyConditionInspector();
                        return;
                    }
                }
                if (slot == null) {
                    HideNativeBodyConditionInspector();
                    return;
                }
                bool isUnmounted = IsBodyPartUnmounted(slot);
                if (isUnmounted != isBodyAssembly) {
                    HideNativeBodyConditionInspector();
                    return;
                }
                string objectName = NormalizeSystemName(gameObject.name);
                string slotName = NormalizeSystemName(slot.Name);
                if (!isExteriorView && !isInteriorPart &&
                    !string.Equals(objectName, slotName,
                        StringComparison.OrdinalIgnoreCase)) {
                    HideNativeBodyConditionInspector();
                    return;
                }

                ShowNativeBodyConditionInspector(loader, slot, isBodyAssembly,
                    isExteriorView);
            } catch {
                HideNativeBodyConditionInspector();
            }
        }

        private static void ShowNativeBodyConditionInspector(CarLoader loader,
            BodyPartSlot slot, bool isBodyAssembly, bool requireExamined = false)
        {
            bool expert = IsExpertProfile();
            bool examined = (!isBodyAssembly || expert) && IsBodyPartExamined(slot);
            if ((expert || requireExamined) && !examined) {
                HideNativeBodyConditionInspector();
                return;
            }
            if (!EnsureNativeBodyConditionInspector()) {
                return;
            }

            Sprite thumbnail = GetBodyThumbnail(slot);
            if (IsValidUnityObject(nativeBodyConditionInspectorImage)) {
                nativeBodyConditionInspectorImage.sprite = thumbnail;
                nativeBodyConditionInspectorImage.overrideSprite =
                    thumbnail;
                nativeBodyConditionInspectorImage.enabled =
                    (thumbnail != null);
            }
            nativeBodyConditionInspectorBar.gameObject.SetActive(
                !isBodyAssembly);
            if (!isBodyAssembly) {
                float condition = Mathf.Clamp01(
                    GetBodyPartCondition(slot));
                nativeBodyConditionInspectorPercent.text = examined ?
                    Mathf.RoundToInt(condition * 100f).ToString(
                        CultureInfo.InvariantCulture) + "%" :
                    "?";
                nativeBodyConditionInspectorBar.fillAmount = examined ?
                    condition : 0f;
                nativeBodyConditionInspectorBar.color = examined ?
                    GetConditionPopupColor(condition) :
                    Colors.UnknownCondition;
            }
            nativeBodyConditionInspectorRoot.SetActive(true);
            UiIntegrationBridge.UpdateExternalIndicators(
                nativeBodyConditionInspectorRoot.transform.Find("Inspector"),
                slot.Id);
            nativeBodyConditionInspectorShown = true;
            TryGetInstanceId(loader, out nativeBodyConditionInspectorLoaderId);
        }

        private static BodyPartSlot ResolveInteriorBodyCardSlot(
            CarLoader loader, Transform hovered)
        {
            foreach (BodyPartSlot slot in GetBodyParts(loader)) {
                if (slot == null || !IsInteriorBodyPartId(slot.Name))
                    continue;
                CarPart part = slot.Part as CarPart;
                if (part == null || part.handle == null)
                    continue;
                Transform handle = part.handle.transform;
                if (hovered == handle || hovered.IsChildOf(handle))
                    return slot;
            }
            return null;
        }

        private static bool EnsureNativeBodyConditionInspector()
        {
            if (IsValidUnityObject(nativeBodyConditionInspectorRoot) &&
                IsValidUnityObject(nativeBodyConditionInspectorPercent) &&
                IsValidUnityObject(nativeBodyConditionInspectorBar))
                return true;

            DestroyNativeBodyConditionInspector();
            UIManager ui = UIManager.Get();
            object inspector = ui != null ?
                ReadMember(ui, "PartInspector") : null;
            Component source = inspector as Component;
            Transform parent = IsValidUnityObject(source) ?
                source.transform.parent : null;
            bool useTemplate = !IsValidUnityObject(source) ||
                !IsValidUnityObject(parent) || !parent.gameObject.activeInHierarchy;
            if (useTemplate && ui != null) {
                inspector = NativeInspectionModeReplacement.GetBodyCardInspectorTemplate();
                source = inspector as Component;
                Component infoWindow = ReadMember(ui, "InfoWindow") as Component;
                parent = IsValidUnityObject(infoWindow) ? infoWindow.transform.parent : null;
            }
            if (!IsValidUnityObject(source) || source.gameObject == null ||
                !IsValidUnityObject(parent)) {
                return false;
            }

            UnityEngine.UI.Text sourcePercent = ReadMember(inspector,
                "conditionPercentage") as UnityEngine.UI.Text;
            UnityEngine.UI.Image sourceBar = ReadMember(inspector,
                "condition") as UnityEngine.UI.Image;
            if (!IsValidUnityObject(sourcePercent) ||
                !IsValidUnityObject(sourceBar)) {
                return false;
            }

            GameObject clone = null;
            try {
                clone = GameObject.Instantiate(source.gameObject);
                if (!IsValidUnityObject(clone)) {
                    return false;
                }
                clone.name = "CMS21GameplayPlus_BodyConditionInspector";
                clone.SetActive(false);
                clone.transform.SetParent(parent, false);
                if (useTemplate)
                    NativeInspectionModeReplacement.ApplyFreeViewPartInspectorLayout(clone);
                else
                    CopyBodyConditionInspectorLayout(source.gameObject, clone);
                DisableClonedInspectorBehaviour(source, clone);

                string percentPath = GetRelativeTransformPath(
                    source.transform, sourcePercent.transform);
                string barPath = GetRelativeTransformPath(
                    source.transform, sourceBar.transform);
                Transform percentTransform = clone.transform.Find(
                    percentPath);
                Transform barTransform = clone.transform.Find(barPath);
                if (!IsValidUnityObject(percentTransform) ||
                    !IsValidUnityObject(barTransform)) {
                    UnityEngine.Object.Destroy(clone);
                    return false;
                }

                UnityEngine.UI.Text percent =
                    percentTransform.GetComponent<UnityEngine.UI.Text>();
                UnityEngine.UI.Image bar =
                    barTransform.GetComponent<UnityEngine.UI.Image>();
                if (!IsValidUnityObject(percent) ||
                    !IsValidUnityObject(bar)) {
                    UnityEngine.Object.Destroy(clone);
                    return false;
                }

                percent.gameObject.SetActive(true);
                bar.gameObject.SetActive(true);
                percent.enabled = true;
                bar.enabled = true;
                Color percentColor = percent.color;
                percentColor.a = 1f;
                percent.color = percentColor;

                string[] hiddenMembers = new string[] {
                    "brand", "color", "qualityStar1",
                    "qualityStar2", "qualityStar3", "tuningIcon",
                    "tuningBG", "tuningPower", "tuningBrakes",
                    "tuningValue"
                };
                for (int index = 0; index < hiddenMembers.Length; index++)
                    HideClonedInspectorMember(inspector, source.transform,
                        clone.transform, hiddenMembers[index]);


                CanvasGroup canvasGroup = clone.GetComponent<CanvasGroup>();
                if (IsValidUnityObject(canvasGroup)) {
                    canvasGroup.alpha = 1f;
                    canvasGroup.interactable = false;
                    canvasGroup.blocksRaycasts = false;
                }
                clone.SetActive(false);
                Transform clonedImage = clone.transform.Find(
                    "Inspector/InventoryItem");
                nativeBodyConditionInspectorImage =
                    IsValidUnityObject(clonedImage) ?
                    clonedImage.GetComponent<UnityEngine.UI.Image>() : null;
                if (IsValidUnityObject(nativeBodyConditionInspectorImage)) {
                    nativeBodyConditionInspectorImage.sprite = null;
                    nativeBodyConditionInspectorImage.overrideSprite = null;
                    nativeBodyConditionInspectorImage.enabled = false;
                }
                nativeBodyConditionInspectorRoot = clone;
                nativeBodyConditionInspectorPercent = percent;
                nativeBodyConditionInspectorBar = bar;
                return true;
            } catch {
                if (IsValidUnityObject(clone))
                    UnityEngine.Object.Destroy(clone);
                return false;
            }
        }

        private static Sprite GetBodyThumbnail(BodyPartSlot slot)
        {
            if (slot == null || string.IsNullOrEmpty(slot.Id))
                return null;
            Sprite sprite;
            if (BodyThumbnailCache.TryGetValue(slot.Id, out sprite))
                return IsValidUnityObject(sprite) ? sprite : null;

            GameInventory inventory = Singleton<GameInventory>.Instance;
            if (inventory == null)
                return null;

            try {
                sprite = inventory.GetThumb(slot.Id, false);
                if (!IsValidUnityObject(sprite) ||
                    sprite.name.StartsWith("placeholder",
                        StringComparison.OrdinalIgnoreCase))
                    sprite = null;
                BodyThumbnailCache[slot.Id] = sprite;
                return sprite;
            } catch {
                return null;
            }
        }

        private static void ClearBodyThumbnailCache()
        {
            BodyThumbnailCache.Clear();
        }

        private static void CopyBodyConditionInspectorLayout(
            GameObject source, GameObject clone)
        {
            RectTransform sourceRect = source.GetComponent<RectTransform>();
            RectTransform cloneRect = clone.GetComponent<RectTransform>();
            if (!IsValidUnityObject(sourceRect) ||
                !IsValidUnityObject(cloneRect))
                return;
            cloneRect.anchorMin = sourceRect.anchorMin;
            cloneRect.anchorMax = sourceRect.anchorMax;
            cloneRect.anchoredPosition3D = sourceRect.anchoredPosition3D;
            cloneRect.sizeDelta = sourceRect.sizeDelta;
            cloneRect.pivot = sourceRect.pivot;
            cloneRect.localScale = sourceRect.localScale;
            cloneRect.localRotation = sourceRect.localRotation;
            cloneRect.SetAsLastSibling();
        }

        private static string GetRelativeTransformPath(Transform root,
            Transform target)
        {
            if (!IsValidUnityObject(root) || !IsValidUnityObject(target) ||
                target == root)
                return string.Empty;

            List<string> names = new List<string>();
            Transform current = target;
            while (IsValidUnityObject(current) && current != root) {
                names.Add(current.name);
                current = current.parent;
            }
            if (current != root)
                return string.Empty;
            names.Reverse();
            return string.Join("/", names.ToArray());
        }

        private static void DisableClonedInspectorBehaviour(
            Component source, GameObject clone)
        {
            Behaviour[] behaviours = clone.GetComponents<Behaviour>();
            for (int index = 0; index < behaviours.Length; index++) {
                Behaviour behaviour = behaviours[index];
                if (IsValidUnityObject(behaviour) &&
                    behaviour.GetType() == source.GetType()) {
                    behaviour.enabled = false;
                    return;
                }
            }
        }

        private static void HideClonedInspectorMember(object inspector,
            Transform sourceRoot, Transform cloneRoot, string memberName)
        {
            object member = ReadMember(inspector, memberName);
            Component component = member as Component;
            GameObject gameObject = member as GameObject;
            Transform sourceTransform = IsValidUnityObject(component) ?
                component.transform :
                (IsValidUnityObject(gameObject) ? gameObject.transform : null);
            if (!IsValidUnityObject(sourceTransform))
                return;

            string path = GetRelativeTransformPath(sourceRoot,
                sourceTransform);
            if (string.IsNullOrEmpty(path))
                return;
            Transform cloneTransform = cloneRoot.Find(path);
            if (IsValidUnityObject(cloneTransform))
                cloneTransform.gameObject.SetActive(false);
        }

        private static void HideNativeBodyConditionInspector()
        {
            if (!nativeBodyConditionInspectorShown)
                return;
            nativeBodyConditionInspectorShown = false;
            nativeBodyConditionInspectorLoaderId = -1;
            if (IsValidUnityObject(nativeBodyConditionInspectorRoot))
                nativeBodyConditionInspectorRoot.SetActive(false);
        }

        private static void DestroyNativeBodyConditionInspector()
        {
            nativeBodyConditionInspectorShown = false;
            nativeBodyConditionInspectorLoaderId = -1;
            if (IsValidUnityObject(nativeBodyConditionInspectorRoot))
                UnityEngine.Object.Destroy(nativeBodyConditionInspectorRoot);
            nativeBodyConditionInspectorRoot = null;
            nativeBodyConditionInspectorImage = null;
            nativeBodyConditionInspectorPercent = null;
            nativeBodyConditionInspectorBar = null;
        }

        internal static void HandleNativeMouseOverCleared()
        {
            if (IsModifiedSharpEyeEnabled)
                NativeInspectionModeReplacement.OnNativeMouseOverCleared();
            HideNativeBodyConditionInspector();
        }

        private static bool HideNativeExamineHint()
        {
            try {
                UIManager ui = UIManager.Get();
                object description = ui != null ?
                    ReadMember(ui, "currentAlternativeDescription") : null;
                string name = ToText(ReadMember(description, "name"));
                if (string.IsNullOrEmpty(name) ||
                    !name.StartsWith("_HoldExamine",
                        StringComparison.Ordinal))
                    return false;
                ControlDescription control =
                    ResolveControlDescription(description) as
                        ControlDescription;
                if (control == null || control.gameObject == null ||
                    !control.gameObject.activeInHierarchy)
                    return false;
                control.Hide();
                return true;
            } catch {
                return false;
            }
        }

        private static void SuppressInspectionFooterForHold()
        {
            if (inspectionFooterHoldSuppressed)
                return;
            HideNativeExamineHint();
            if (!IsValidUnityObject(inspectionHintHost)) {
                inspectionHintHost = null;
                return;
            }
            if (!inspectionHintHost.name.StartsWith("_HoldExamine",
                    StringComparison.Ordinal))
                return;
            inspectionFooterHoldWasActiveSelf =
                inspectionHintHost.gameObject.activeSelf;
            inspectionFooterHoldSuppressed = true;
            if (inspectionHintHost.gameObject.activeSelf)
                inspectionHintHost.gameObject.SetActive(false);
        }

        private static void RestoreInspectionFooterAfterHold()
        {
            if (!inspectionFooterHoldSuppressed)
                return;
            if (IsValidUnityObject(inspectionHintHost))
                inspectionHintHost.gameObject.SetActive(
                    inspectionFooterHoldWasActiveSelf);
            else
                inspectionHintHost = null;
            inspectionFooterHoldSuppressed = false;
            inspectionFooterHoldWasActiveSelf = false;
        }

        private static void HideInspectionFooterForModeExit()
        {
            HideInspectionResetHints();
            inspectionFooterHoldSuppressed = false;
            inspectionFooterHoldWasActiveSelf = false;
            RestoreInspectionHintSource();
            HideNativeExamineHint();
            if (IsValidUnityObject(inspectionHintHost) &&
                inspectionHintHost.name.StartsWith("_HoldExamine",
                    StringComparison.Ordinal))
                inspectionHintHost.gameObject.SetActive(false);
            else if (!IsValidUnityObject(inspectionHintHost))
                inspectionHintHost = null;
            inspectionHintHostForcedActive = false;
            inspectionHintHostWasActiveSelf = false;
        }

        internal static bool ShouldAllowNativeExamineHintShow(
            ControlDescription control)
        {
            if (!IsModifiedSharpEyeEnabled)
                return true;
            if (!IsInspectionSceneActive() ||
                !examineModeSessionActive || !IsExamineGarageModeActive() ||
                !IsValidUnityObject(control) ||
                !IsValidUnityObject(control.transform) ||
                !IsValidUnityObject(control.transform.parent) ||
                !string.Equals(control.gameObject.name, "ControlDescription",
                    StringComparison.Ordinal) ||
                !control.transform.parent.name.StartsWith("_HoldExamine",
                    StringComparison.Ordinal))
                return true;

            return false;
        }

        private static bool IsNativeExamineUiSelected()
        {
            try {
                UIManager ui = UIManager.Get();
                object description = ui != null ?
                    ReadMember(ui, "currentAlternativeDescription") : null;
                if (description == null)
                    return false;
                string name = ToText(ReadMember(description, "name"));
                return !string.IsNullOrEmpty(name) &&
                    name.StartsWith("_HoldExamine",
                        StringComparison.Ordinal);
            } catch {
                return false;
            }
        }

        private static bool IsNativeExamineUiActive()
        {
            if (!IsNativeExamineUiSelected())
                return false;
            try {
                UIManager ui = UIManager.Get();
                object description = ui != null ?
                    ReadMember(ui, "currentAlternativeDescription") : null;
                Component control =
                    ResolveControlDescription(description) as Component;
                return control != null && control.gameObject != null &&
                    control.gameObject.activeInHierarchy;
            } catch {
                return false;
            }
        }

        private static bool UpdateManualCustomHold(InteractiveObject system,
            PartScript preferredPart, bool includeMissingParts = true)
        {
            if (!IsValidUnityObject(system)) {
                ResetExaminationHold();
                return false;
            }
            InteractiveObject stepTarget =
                GetPendingInspectionGroupTarget(system, includeMissingParts);
            if (!IsValidUnityObject(stepTarget)) {
                ResetExaminationHold();
                return false;
            }
            if (!AdvanceExaminationHold())
                return false;
            PartScript candidate = stepTarget == system ?
                preferredPart : null;
            if (!ProcessOneCustomSystemStep(stepTarget, candidate,
                    includeMissingParts))
                return false;
            PlaySwitchModeSound();
            return true;
        }

        private static InteractiveObject GetPendingInspectionGroupTarget(
            InteractiveObject system, bool includeMissingParts = true)
        {
            InspectionSystemGroup group = GetInspectionSystemGroup(system);
            if (group == InspectionSystemGroup.None) {
                return HasPendingCustomStep(system, includeMissingParts) ?
                    system : null;
            }

            if (HasPendingCustomStep(system, includeMissingParts))
                return system;
            CarLoader loader = GetCarLoader(system);
            List<InteractiveObject> systems = GetInspectionSystems(loader);
            for (int index = 0; index < systems.Count; index++) {
                InteractiveObject member = systems[index];
                if (GetInspectionSystemGroup(member) != group)
                    continue;
                if (HasPendingCustomStep(member, includeMissingParts))
                    return member;
            }
            return null;
        }

        private static void SetSharpEyeCursorFill(float value)
        {
            if (value <= 0f && sharpEyeCursorTimerImage == null)
                return;
            UnityEngine.UI.Image image = EnsureSharpEyeCursorTimer();
            if (image == null)
                return;

            float fill = Mathf.Clamp01(value * CursorVisualCompletionScale);
            try {
                if (!Mathf.Approximately(image.fillAmount, fill))
                    image.fillAmount = fill;
                if (image.gameObject != null &&
                    image.gameObject.activeSelf != (fill > 0f))
                    image.gameObject.SetActive(fill > 0f);
            } catch {
            }
        }

        private static UnityEngine.UI.Image EnsureSharpEyeCursorTimer()
        {
            if (IsValidUnityObject(sharpEyeCursorTimerImage))
                return sharpEyeCursorTimerImage;
            sharpEyeCursorTimerImage = null;

            try {
                Cursor3D cursor = Cursor3D.Get();
                if (cursor == null) {
                    return null;
                }
                UnityEngine.UI.Image source = cursor.cursorTimerImage;
                if (source == null) {
                    return null;
                }
                if (source.rectTransform == null) {
                    return null;
                }

                RectTransform sourceRect = source.rectTransform;
                UnityEngine.UI.Image image =
                    NativeUiFactory.CloneNativeImage(source,
                        sourceRect.parent,
                        "CMS21GameplayPlus_SharpEyeCursorTimer", false);
                if (image == null)
                    return null;
                GameObject visual = image.gameObject;
                RectTransform rect = image.rectTransform;
                rect.anchorMin = sourceRect.anchorMin;
                rect.anchorMax = sourceRect.anchorMax;
                rect.pivot = sourceRect.pivot;
                rect.anchoredPosition = sourceRect.anchoredPosition;
                rect.sizeDelta = sourceRect.sizeDelta;
                rect.localScale = sourceRect.localScale;
                rect.localRotation = sourceRect.localRotation;
                visual.transform.SetSiblingIndex(
                    sourceRect.GetSiblingIndex() + 1);

                image.enabled = true;
                image.canvasRenderer.SetAlpha(1f);
                image.fillAmount = 0f;
                visual.SetActive(false);
                sharpEyeCursorTimerImage = image;
                return image;
            } catch {
                return null;
            }
        }

        private static void DestroySharpEyeCursorTimer()
        {
            if (sharpEyeCursorTimerImage == null)
                return;
            try {
                if (sharpEyeCursorTimerImage.gameObject != null)
                    UnityEngine.Object.Destroy(
                        sharpEyeCursorTimerImage.gameObject);
            } catch {
            }
            sharpEyeCursorTimerImage = null;
        }

        private static void PlaySwitchModeSound()
        {
            try {
                SoundManager soundManager = SoundManager.Get();
                if (soundManager != null)
                    InvokeOneArg(soundManager, "PlaySFX", "SwitchMode");
            } catch {
            }
        }

        private static bool HasPendingCustomStep(InteractiveObject system,
            bool includeMissingParts = true)
        {
            if (!IsValidUnityObject(system))
                return false;
            int skillLevel = GetInspectionSkillLevel();
            foreach (PartScript part in GetSystemParts(system)) {
                if (IsInspectionLogicallyUnmountedPart(part))
                    continue;
                string id = SafePartId(part);
                if (!string.IsNullOrEmpty(id) && IsPurchasablePart(id) &&
                    IsPartAvailableForInspection(system, id, skillLevel) &&
                    !part.IsExamined)
                    return true;
            }
            if (!includeMissingParts)
                return false;
            List<string> specification = GetSystemSpecificationPartIds(system);
            foreach (var missing in GetMissingSpecificationParts(system, specification)) {
                if (IsPartAvailableForInspection(system, specification[missing.Key],
                        skillLevel) &&
                    !IsMissingPartExamined(system, missing.Key, missing.Value))
                    return true;
            }
            return false;
        }

        private static bool TryExamineOnePresentPart(
            InteractiveObject system, PartScript preferredPart,
            out PartScript examinedPart)
        {
            examinedPart = null;
            if (!IsValidUnityObject(system))
                return false;
            List<PartScript> parts = GetSystemParts(system);
            if (IsValidUnityObject(preferredPart)) {
                int preferredId;
                if (TryGetInstanceId(preferredPart, out preferredId)) {
                    foreach (PartScript part in parts) {
                        int partId;
                        if (!TryGetInstanceId(part, out partId) ||
                            partId != preferredId ||
                            IsInspectionLogicallyUnmountedPart(part))
                            continue;
                        string id = SafePartId(part);
                        if (!string.IsNullOrEmpty(id) &&
                            IsPurchasablePart(id) &&
                            IsPartAvailableForInspection(system, id,
                                GetInspectionSkillLevel()) &&
                            ExaminePresentPart(system, part)) {
                            examinedPart = part;
                            return true;
                        }
                    }
                }
            }
            for (int index = 0; index < parts.Count; index++) {
                PartScript part = parts[index];
                if (IsInspectionLogicallyUnmountedPart(part))
                    continue;

                string id = SafePartId(part);
                if (string.IsNullOrEmpty(id) || !IsPurchasablePart(id) ||
                    !IsPartAvailableForInspection(system, id,
                        GetInspectionSkillLevel()) || part.IsExamined)
                    continue;

                if (ExaminePresentPart(system, part)) {
                    examinedPart = part;
                    return true;
                }
            }
            return false;
        }

        private static bool ExaminePresentPart(InteractiveObject system,
            PartScript part)
        {
            if (!IsValidUnityObject(system) || !IsValidUnityObject(part) ||
                IsInspectionLogicallyUnmountedPart(part) || part.IsExamined)
                return false;
            string id = SafePartId(part);
            if (string.IsNullOrEmpty(id) || !IsPurchasablePart(id))
                return false;

            processingCustomPartExamine = true;
            try {
                part.Examine(true);
            } finally {
                processingCustomPartExamine = false;
            }

            if (!part.IsExamined)
                return false;
            ShowPresentPartPopup(part);
            MarkInspectionProgressChanged();
            return true;
        }

        private static bool TryExamineOneMissingPart(
            InteractiveObject system, out string partId, out int slotIndex,
            PartScript preferredPart = null)
        {
            partId = null;
            slotIndex = -1;
            int systemId;
            if (!TryGetSystemCacheId(system, out systemId))
                return false;
            List<string> specification = GetSystemSpecificationPartIds(system);
            foreach (var missing in GetMissingSpecificationParts(system, specification)) {
                int candidate = missing.Key;
                PartScript part = missing.Value;
                if (preferredPart != null && preferredPart != part)
                    continue;
                if (!IsPartAvailableForInspection(system, specification[candidate],
                        GetInspectionSkillLevel()) ||
                    IsMissingPartExamined(system, candidate, part))
                    continue;

                if (IsValidUnityObject(part))
                    WriteMember(part, "IsExamined", true);
                bool nativeExamined = IsValidUnityObject(part) && part.IsExamined;
                if (!nativeExamined)
                    RecordMissingFallback(MissingSystemFallback, systemId, candidate);

                slotIndex = candidate;
                partId = specification[candidate];
                ShowMissingPartPopup(partId);
                MarkInspectionProgressChanged();
                return true;
            }
            return false;
        }

        private static List<KeyValuePair<int, PartScript>> GetMissingSpecificationParts(
            InteractiveObject system, List<string> specification)
        {
            var result = new List<KeyValuePair<int, PartScript>>();
            if (system == null || specification == null || specification.Count == 0)
                return result;
            var mountedCounts = new Dictionary<string, int>(
                StringComparer.OrdinalIgnoreCase);
            var unmountedParts = new Dictionary<string, Queue<PartScript>>(
                StringComparer.OrdinalIgnoreCase);
            foreach (PartScript part in GetSystemParts(system)) {
                if (!IsValidUnityObject(part))
                    continue;
                string id = SafePartId(part);
                if (string.IsNullOrEmpty(id))
                    continue;
                if (IsInspectionLogicallyUnmountedPart(part)) {
                    Queue<PartScript> queue;
                    if (!unmountedParts.TryGetValue(id, out queue)) {
                        queue = new Queue<PartScript>();
                        unmountedParts.Add(id, queue);
                    }
                    queue.Enqueue(part);
                } else {
                    int count;
                    mountedCounts.TryGetValue(id, out count);
                    mountedCounts[id] = count + 1;
                }
            }
            int systemId;
            HashSet<int> fallback = null;
            if (TryGetInstanceId(system, out systemId))
                MissingSystemFallback.TryGetValue(systemId, out fallback);
            for (int index = 0; index < specification.Count; index++) {
                string id = specification[index];
                int count;
                if (mountedCounts.TryGetValue(id, out count) && count > 0) {
                    mountedCounts[id] = count - 1;
                    if (fallback != null)
                        fallback.Remove(index);
                    continue;
                }
                Queue<PartScript> queue;
                PartScript part = unmountedParts.TryGetValue(id, out queue) &&
                    queue.Count > 0 ? queue.Dequeue() : null;
                result.Add(new KeyValuePair<int, PartScript>(index, part));
            }
            return result;
        }

        private static bool IsMissingPartExamined(InteractiveObject system,
            int slot, PartScript part)
        {
            if (IsValidUnityObject(part) && part.IsExamined)
                return true;
            int systemId;
            HashSet<int> fallback;
            return TryGetInstanceId(system, out systemId) &&
                MissingSystemFallback.TryGetValue(systemId, out fallback) &&
                fallback.Contains(slot);
        }

        private static void RecordMissingFallback(
            Dictionary<int, HashSet<int>> cache, int ownerId, int slot)
        {
            HashSet<int> slots;
            if (!cache.TryGetValue(ownerId, out slots)) {
                slots = new HashSet<int>();
                cache.Add(ownerId, slots);
            }
            slots.Add(slot);
        }

        private static PurchaseKey CreatePurchaseKey(CarLoader loader,
            string id, InteractiveObject system = null)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            if (!IsWheelId(id))
                return new PurchaseKey(id, PurchaseKind.Part);

            WheelSpec wheel;
            if (system != null && TryGetSystemWheelSpec(loader, system, out wheel)) {
                if (string.Equals(id, wheel.RimId,
                        StringComparison.OrdinalIgnoreCase))
                    return new PurchaseKey(id, PurchaseKind.Rim, wheel.Size, 0, 0,
                        wheel.ET);
                if (string.Equals(id, wheel.TireId,
                        StringComparison.OrdinalIgnoreCase))
                    return new PurchaseKey(id, PurchaseKind.Tire, wheel.Size,
                        wheel.Width, wheel.Profile);
            }

            PurchaseKey result = null;
            List<WheelSpec> wheels = GetWheelSpecs(loader);
            for (int index = 0; index < wheels.Count && result == null; index++) {
                WheelSpec current = wheels[index];
                if (string.Equals(id, current.RimId,
                        StringComparison.OrdinalIgnoreCase)) {
                    result = new PurchaseKey(id, PurchaseKind.Rim, current.Size,
                        0, 0, current.ET);
                } else if (string.Equals(id, current.TireId,
                        StringComparison.OrdinalIgnoreCase)) {
                    result = new PurchaseKey(id, PurchaseKind.Tire, current.Size,
                        current.Width, current.Profile);
                }
            }
            return result ?? new PurchaseKey(id, PurchaseKind.Part);
        }

        private static List<WheelSpec> GetWheelSpecs(CarLoader loader)
        {
            List<WheelSpec> result = new List<WheelSpec>();
            object wheels = loader != null ? InvokeNoArgs(loader, "GetWheels") :
                null;
            VisitCollection(wheels, delegate(object value) {
                if (value == null)
                    return;
                WheelSpec wheel = new WheelSpec();
                wheel.Size = ToRoundedInt(ReadMember(value, "Size"));
                wheel.Width = ToRoundedInt(ReadMember(value, "Width"));
                wheel.Profile = ToRoundedInt(ReadMember(value, "Profile"));
                wheel.ET = ToRoundedInt(ReadMember(value, "ET"));
                wheel.RimId = ToText(ReadMember(value, "Rim"));
                wheel.TireId = ToText(ReadMember(value, "Tire"));
                if (!string.IsNullOrEmpty(wheel.RimId) ||
                    !string.IsNullOrEmpty(wheel.TireId))
                    result.Add(wheel);
            });
            return result;
        }

        private static bool TryGetSystemWheelSpec(CarLoader loader,
            InteractiveObject system, out WheelSpec wheel)
        {
            wheel = null;
            bool rear;
            if (loader == null || !IsCornerSuspensionSystem(system, out rear))
                return false;
            List<WheelSpec> wheels = GetWheelSpecs(loader);
            if (wheels.Count == 0)
                return false;
            wheel = rear && wheels.Count > 1 ? wheels[wheels.Count - 1] :
                wheels[0];
            return wheel != null;
        }

        private static bool IsCornerSuspensionSystem(InteractiveObject system,
            out bool rear)
        {
            rear = false;
            if (system == null)
                return false;
            string name = NormalizeSystemName(system.name);
            if (name.StartsWith("FLSusp", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("FRSusp", StringComparison.OrdinalIgnoreCase))
                return true;
            if (name.StartsWith("RLSusp", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("RRSusp", StringComparison.OrdinalIgnoreCase)) {
                rear = true;
                return true;
            }
            return false;
        }

        private static void AppendSystemWheelSpecification(CarLoader loader,
            InteractiveObject system, List<string> result)
        {
            if (result == null)
                return;
            WheelSpec wheel;
            if (!TryGetSystemWheelSpec(loader, system, out wheel))
                return;
            if (!string.IsNullOrEmpty(wheel.RimId) &&
                !ContainsId(result, wheel.RimId))
                result.Add(wheel.RimId);
            if (!string.IsNullOrEmpty(wheel.TireId) &&
                !ContainsId(result, wheel.TireId))
                result.Add(wheel.TireId);
        }

        private static bool ContainsId(List<string> values, string id)
        {
            if (values == null || string.IsNullOrEmpty(id))
                return false;
            for (int index = 0; index < values.Count; index++) {
                if (string.Equals(values[index], id,
                        StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static void AppendSystemWheelParts(CarLoader loader,
            InteractiveObject system, List<PartScript> result, HashSet<int> seen)
        {
            if (loader == null || system == null || result == null || seen == null)
                return;

            int systemId;
            if (!TryGetSystemCacheId(system, out systemId))
                return;
            List<PartScript> wheelParts;
            if (!SystemWheelPartsCache.TryGetValue(systemId, out wheelParts)) {
                wheelParts = new List<PartScript>();
                HashSet<int> wheelSeen = new HashSet<int>();
                WheelSpec wheel;
                if (TryGetSystemWheelSpec(loader, system, out wheel)) {
                    GameObject wheelHandle = GetSystemWheelHandle(loader, system);
                    if (wheelHandle != null) {
                        AppendOwnedWheelPart(loader, wheelHandle, wheel.RimId,
                            wheelParts, wheelSeen);
                        AppendOwnedWheelPart(loader, wheelHandle, wheel.TireId,
                            wheelParts, wheelSeen);
                    }
                }
                SystemWheelPartsCache[systemId] = wheelParts;
            }

            for (int index = 0; index < wheelParts.Count; index++) {
                PartScript part = wheelParts[index];
                int partInstanceId;
                if (TryGetInstanceId(part, out partInstanceId) &&
                    seen.Add(partInstanceId))
                    result.Add(part);
            }
        }

        private static void AppendOwnedWheelPart(CarLoader loader,
            GameObject wheelHandle, string id, List<PartScript> result,
            HashSet<int> seen)
        {
            if (loader == null || wheelHandle == null || string.IsNullOrEmpty(id))
                return;

            PartScript[] children = null;
            try {
                children = wheelHandle.transform.GetComponentsInChildren<PartScript>(true);
            } catch {
            }
            if (children != null) {
                for (int index = 0; index < children.Length; index++) {
                    PartScript child = children[index];
                    if (child == null || IsUnmountedPart(child) ||
                        !string.Equals(SafePartId(child), id,
                            StringComparison.OrdinalIgnoreCase))
                        continue;
                    int childId;
                    if (TryGetInstanceId(child, out childId) &&
                        seen.Add(childId))
                        result.Add(child);
                    return;
                }
            }

            PartScript owned = null;
            float bestDistance = float.MaxValue;
            object partCache = InvokeNoArgs(loader, "GetPartScriptCache") ??
                ReadMember(loader, "partScriptCache");
            VisitCollection(partCache, delegate(object value) {
                PartScript part = value as PartScript;
                if (part == null || IsUnmountedPart(part) ||
                    !string.Equals(SafePartId(part), id,
                        StringComparison.OrdinalIgnoreCase))
                    return;
                GameObject nearestHandle = GetNearestWheelHandle(loader, part);
                int nearestHandleId;
                int wheelHandleId;
                if (!TryGetInstanceId(nearestHandle, out nearestHandleId) ||
                    !TryGetInstanceId(wheelHandle, out wheelHandleId) ||
                    nearestHandleId != wheelHandleId)
                    return;
                try {
                    float distance = (part.transform.position -
                        wheelHandle.transform.position).sqrMagnitude;
                    if (distance < bestDistance) {
                        bestDistance = distance;
                        owned = part;
                    }
                } catch {
                }
            });

            if (owned == null)
                return;
            int ownedId;
            if (TryGetInstanceId(owned, out ownedId) && seen.Add(ownedId))
                result.Add(owned);
        }

        private static GameObject GetSystemWheelHandle(CarLoader loader,
            InteractiveObject system)
        {
            if (loader == null || system == null)
                return null;
            string name = NormalizeSystemName(system.name);
            if (name.StartsWith("FRSusp", StringComparison.OrdinalIgnoreCase))
                return GetWheelHandle(loader, "w_frontRightWheel_h");
            if (name.StartsWith("FLSusp", StringComparison.OrdinalIgnoreCase))
                return GetWheelHandle(loader, "w_frontLeftWheel_h");
            if (name.StartsWith("RRSusp", StringComparison.OrdinalIgnoreCase))
                return GetWheelHandle(loader, "w_rearRightWheel_h");
            if (name.StartsWith("RLSusp", StringComparison.OrdinalIgnoreCase))
                return GetWheelHandle(loader, "w_rearLeftWheel_h");
            return null;
        }

        private static GameObject GetWheelHandle(CarLoader loader, string name)
        {
            object value = ReadMember(loader, name);
            GameObject gameObject = value as GameObject;
            if (gameObject != null)
                return gameObject;
            Transform transform = value as Transform;
            if (transform != null)
                return transform.gameObject;
            Component component = value as Component;
            return component != null ? component.gameObject : null;
        }

        private static GameObject GetNearestWheelHandle(CarLoader loader,
            PartScript part)
        {
            if (loader == null || part == null)
                return null;
            GameObject nearest = null;
            float bestDistance = float.MaxValue;
            for (int index = 0; index < WheelHandleMemberNames.Length;
                index++) {
                GameObject handle = GetWheelHandle(loader,
                    WheelHandleMemberNames[index]);
                if (handle == null)
                    continue;
                try {
                    float distance = (part.transform.position -
                        handle.transform.position).sqrMagnitude;
                    if (distance < bestDistance) {
                        bestDistance = distance;
                        nearest = handle;
                    }
                } catch {
                }
            }
            return nearest;
        }

        private static void QueueExaminedShoppingList(CarLoader loader,
            bool problematicOnly)
        {
            if (!IsInspectionSceneActive() || !IsValidUnityObject(loader))
                return;

            int skillLevel = GetInspectionSkillLevel();
            if (skillLevel <= 0)
                return;

            var examined = new List<KeyValuePair<PurchaseKey, float?>>();
            var targets = new Dictionary<PurchaseKey, int>();
            CollectExaminedBodyShoppingListParts(loader, examined, targets);

            List<InteractiveObject> systems = GetInspectionSystems(loader);
            var seenParts = new HashSet<int>();
            for (int index = 0; index < systems.Count; index++)
                CollectExaminedSystemShoppingListParts(loader, systems[index],
                    skillLevel, examined, targets, seenParts);

            float minimumCondition = problematicOnly ?
                GetProblematicConditionThreshold(examined) : 0f;
            foreach (var entry in examined) {
                if (problematicOnly && (!entry.Value.HasValue ||
                    entry.Value.Value >= minimumCondition))
                    continue;
                Increment(targets, entry.Key, 1);
            }

            if (problematicOnly) {
                SubtractPerfectInventoryParts(targets);
                SubtractPerfectWarehouseParts(targets);
            }

            QueueShoppingListTargets(targets);
        }

        private static float GetProblematicConditionThreshold(
            List<KeyValuePair<PurchaseKey, float?>> examined)
        {
            const float RelativeConditionMargin = 0.20f;
            float total = 0f;
            int count = 0;
            foreach (var entry in examined) {
                if (!entry.Value.HasValue)
                    continue;
                total += entry.Value.Value;
                count++;
            }
            if (count == 0)
                return 0f;
            float condition = total / count;
            return Mathf.Max(0f, condition - Mathf.Ceil(condition *
                (RelativeConditionMargin * 100f)) / 100f);
        }

        private static void CollectExaminedBodyShoppingListParts(
            CarLoader loader,
            List<KeyValuePair<PurchaseKey, float?>> examined,
            Dictionary<PurchaseKey, int> targets)
        {
            List<BodyPartSlot> parts = GetBodyParts(loader);
            for (int index = 0; index < parts.Count; index++) {
                BodyPartSlot slot = parts[index];
                if (slot == null || !IsBodyPartExamined(slot) ||
                    string.IsNullOrEmpty(slot.Id) ||
                    !IsPurchasablePart(slot.Id))
                    continue;
                var key = new PurchaseKey(slot.Id, PurchaseKind.Part);
                if (IsBodyPartUnmounted(slot)) {
                    Increment(targets, key, 1);
                    continue;
                }
                float condition;
                examined.Add(new KeyValuePair<PurchaseKey, float?>(key,
                    TryGetBodyPartCondition(slot, out condition) ?
                        (float?)condition : null));
            }
        }

        private static void CollectExaminedSystemShoppingListParts(
            CarLoader loader, InteractiveObject system, int skillLevel,
            List<KeyValuePair<PurchaseKey, float?>> examined,
            Dictionary<PurchaseKey, int> targets, HashSet<int> seenParts)
        {
            if (!IsValidUnityObject(system))
                return;
            List<PartScript> parts = GetSystemParts(system);
            for (int index = 0; index < parts.Count; index++) {
                PartScript part = parts[index];
                if (IsInspectionLogicallyUnmountedPart(part))
                    continue;
                string id = SafePartId(part);
                if (string.IsNullOrEmpty(id) || !IsPurchasablePart(id) ||
                    !IsPartAvailableForInspection(system, id, skillLevel))
                    continue;
                int partInstanceId;
                if (!TryGetInstanceId(part, out partInstanceId) || !part.IsExamined)
                    continue;
                PurchaseKey key = CreatePurchaseKey(loader, id, system);
                if (key != null && seenParts.Add(partInstanceId))
                    examined.Add(new KeyValuePair<PurchaseKey, float?>(key,
                        part.Condition));
            }

            List<string> specification = GetSystemSpecificationPartIds(system);
            foreach (var missing in GetMissingSpecificationParts(system, specification)) {
                if (!IsMissingPartExamined(system, missing.Key, missing.Value))
                    continue;
                string id = specification[missing.Key];
                if (string.IsNullOrEmpty(id) || !IsPurchasablePart(id) ||
                    !IsPartAvailableForInspection(system, id, skillLevel))
                    continue;
                PurchaseKey key = CreatePurchaseKey(loader, id, system);
                if (key != null)
                    Increment(targets, key, 1);
            }
        }

        private static void QueueShoppingListTargets(
            Dictionary<PurchaseKey, int> targets)
        {
            if (targets == null || targets.Count == 0)
                return;

            RefreshObservedShoppingList();
            List<PurchaseKey> additions = new List<PurchaseKey>();
            foreach (KeyValuePair<PurchaseKey, int> entry in targets) {
                PurchaseKey key = entry.Key;
                int desiredCount = Math.Max(0, entry.Value);
                if (key == null || desiredCount <= 0)
                    continue;

                int currentCount;
                ObservedShopList.TryGetValue(key, out currentCount);
                int pendingCount;
                PendingShoppingListCounts.TryGetValue(key, out pendingCount);

                int missingCount = desiredCount - currentCount - pendingCount;
                for (int index = 0; index < missingCount; index++)
                    additions.Add(key);
            }
            QueueShoppingListAdditions(additions);
        }

        private static void RefreshObservedShoppingList()
        {
            try {
                UIManager ui = UIManager.Get();
                var window = ui != null ? ui.ShopListWindow : null;
                if (window == null || window.items == null)
                    return;

                var counts = new Dictionary<PurchaseKey, int>();
                foreach (ShopListItemData item in window.items) {
                    if (item == null || string.IsNullOrEmpty(item.ID) ||
                        item.Amount <= 0)
                        continue;
                    PurchaseKey key = CreateShopListKey(item.ID, item.AdditionalData);
                    if (key != null)
                        Increment(counts, key, item.Amount);
                }
                ObservedShopList.Clear();
                foreach (KeyValuePair<PurchaseKey, int> entry in counts)
                    ObservedShopList.Add(entry.Key, entry.Value);
            } catch (Exception exception) {
                ModLogger.Log("[GP-SHOPLIST] Count failed: " + exception,
                    Types.LoggingLevels.Warning);
            }
        }

        private static void ShowPresentPartPopup(PartScript part)
        {
            if (part == null)
                return;
            string id = SafePartId(part);
            if (string.IsNullOrEmpty(id))
                return;
            try {
                float condition = part.Condition;
                int percent = Math.Max(0, Math.Min(100,
                    (int)(condition * 100f)));
                string color = ColorUtility.ToHtmlStringRGB(
                    GetConditionPopupColor(condition));
                string message = GetPartDisplayName(id) + " (<color=#" +
                    color + ">" + percent.ToString(
                        CultureInfo.InvariantCulture) + "%</color>)";
                ShowSharpEyeExaminePopup(message);
            } catch {
            }
        }

        private static Color GetConditionPopupColor(float condition)
        {
            if (condition < RepairabilityManager.GetMinimumRepairCondition())
                return new Color(1f, 0f, 0f, 1f);
            const float YellowConditionStart = 0.50f;
            const float GreenConditionStart = 0.80f;
            if (condition < YellowConditionStart)
                return RepairabilityManager.NewlyRepairableConditionColor;
            if (condition < GreenConditionStart)
                return new Color(1f, 0.851f, 0f, 1f);
            return Color.green;
        }

        private static void ShowMissingPartPopup(string id)
        {
            if (string.IsNullOrEmpty(id))
                return;
            try {
                string color = ColorUtility.ToHtmlStringRGB(
                    Colors.UnknownCondition);
                string message = GetPartDisplayName(id) + " (<color=#" +
                    color + ">---</color>)";
                ShowSharpEyeExaminePopup(message);
            } catch {
            }
        }

        private static void ShowSharpEyeExaminePopup(string message)
        {
            UIManager ui = UIManager.Get();
            if (ui == null)
                return;
            if (IsExpertProfile()) {
                if (ui.PopupManager != null)
                    ui.PopupManager.ShowPopup(ModLocalization.Get(
                        "LOC_SharpEyeSystemInspected"), message);
            } else {
                ui.ShowPopup("GUI_Desc_Examine", message, PopupType.Normal);
            }
        }

        private static string GetPartDisplayName(string id)
        {
            if (string.IsNullOrEmpty(id))
                return string.Empty;
            try {
                GameInventory inventory = Singleton<GameInventory>.Instance;
                if (inventory != null) {
                    string localized = null;
                    try {
                        localized = inventory.GetLocalizedName(id);
                    } catch {
                    }
                    if (IsLocalizedPartName(id, localized))
                        return localized;
                    try {
                        localized = inventory.GetItemLocalizeName(id);
                    } catch {
                    }
                    if (IsLocalizedPartName(id, localized))
                        return localized;
                    if (inventory.ExistsInPartProperty(id)) {
                        PartProperty property = inventory.GetItemProperty(id);
                        localized = ToText(ReadMember(property,
                            "LocalizedName"));
                        if (IsLocalizedPartName(id, localized))
                            return localized;
                    }
                }
            } catch {
            }
            return id;
        }

        private static bool IsLocalizedPartName(string id, string value)
        {
            return !string.IsNullOrEmpty(value) &&
                !string.Equals(NormalizeSystemName(value),
                    NormalizeSystemName(id),
                    StringComparison.OrdinalIgnoreCase);
        }

        private static string SafeIoId(InteractiveObject io)
        {
            if (io == null)
                return "<null>";
            try {
                return io.GetID() ?? io.name ?? "<null>";
            } catch {
                return "<error>";
            }
        }

        private static string SafePartId(PartScript part)
        {
            if (part == null)
                return null;
            try {
                return part.GetID();
            } catch {
                return null;
            }
        }

        private static bool IsWholeCarBodyObject(InteractiveObject interactiveObject)
        {
            if (interactiveObject == null)
                return false;

            string rawId = null;
            try {
                rawId = NormalizeSystemName(interactiveObject.GetID());
            } catch {
            }
            return string.Equals(rawId, "body",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(rawId, "details",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(rawId, "CarBody",
                    StringComparison.OrdinalIgnoreCase);
        }

        private static void QueueShoppingListAdditions(List<PurchaseKey> additions)
        {
            if (!IsInspectionSceneActive() || additions == null ||
                additions.Count == 0)
                return;

            for (int index = 0; index < additions.Count; index++) {
                PurchaseKey key = additions[index];
                PendingShoppingListAdds.Enqueue(key);
                Increment(PendingShoppingListCounts, key, 1);
            }
            if (shoppingListWorkerRunning)
                return;

            shoppingListWorkerRunning = true;
            int generation = shoppingListGeneration;
            MelonCoroutines.Start(DrainShoppingListQueue(generation));
        }

        private static IEnumerator DrainShoppingListQueue(int generation)
        {
            int addedCount = 0;
            bool nativeList = false;
            try {
                if (generation == shoppingListGeneration &&
                    IsInspectionSceneActive() && PendingShoppingListAdds.Count > 0) {
                    int backendCount = AddShoppingListBatchThroughUi();
                    if (backendCount >= 0) {
                        addedCount = backendCount;
                        ClearPendingShoppingListQueue();
                        yield break;
                    }
                }
                nativeList = true;
                while (generation == shoppingListGeneration &&
                    IsInspectionSceneActive() &&
                    PendingShoppingListAdds.Count > 0) {
                    PurchaseKey key = PendingShoppingListAdds.Dequeue();
                    DecrementPendingShoppingListCount(key);
                    bool added = AddToShoppingList(key);
                    if (!added) {
                        ClearPendingShoppingListQueue();
                        yield break;
                    }
                    addedCount++;
                    yield return null;
                }
            } finally {
                if (generation == shoppingListGeneration) {
                    shoppingListWorkerRunning = false;
                    if (nativeList && addedCount > 0) {
                        try {
                            UIManager ui = UIManager.Get();
                            var window = ui != null ? ui.ShopListWindow : null;
                            if (window != null) {
                                window.Save();
                            } else {
                                addedCount = 0;
                            }
                        } catch (Exception exception) {
                            ModLogger.Log("[GP-SHOPLIST] Native save failed: " +
                                exception, Types.LoggingLevels.Warning);
                            addedCount = 0;
                        }
                    }
                    ShowShoppingListBatchFeedback(addedCount);
                }
            }
        }

        private static int AddShoppingListBatchThroughUi()
        {
            Type backend = Type.GetType(
                "Cms21UiPlus.ShoppingListBackend, CMS21UIPlus", false);
            MethodInfo method = backend != null ? backend.GetMethod(
                "AddItemsSilently", BindingFlags.Public | BindingFlags.Static,
                null, new[] { typeof(ShopListItemData[]) }, null) : null;
            if (method == null)
                return -1;

            try {
                PurchaseKey[] keys = PendingShoppingListAdds.ToArray();
                var additions = new ShopListItemData[keys.Length];
                for (int index = 0; index < keys.Length; index++) {
                    PurchaseKey key = keys[index];
                    additions[index] = new ShopListItemData {
                        ID = key.Id,
                        Amount = 1,
                        AdditionalData = CreateShoppingListAdditionalData(key),
                    };
                }
                return (int)method.Invoke(null, new object[] { additions });
            } catch (Exception exception) {
                ModLogger.Log("[GP-SHOPLIST] UI+ batch failed: " + exception,
                    Types.LoggingLevels.Warning);
                return 0;
            }
        }

        private static void ShowShoppingListBatchFeedback(int addedCount)
        {
            if (addedCount <= 0)
                return;
            try {
                UIManager ui = UIManager.Get();
                if (ui != null) {
                    string title = ModLocalization.Get(
                        "LOC_SharpEyeAddedToShoppingList");
                    string message = string.Format(ModLocalization.Get(
                        "LOC_SharpEyeAddedPartsCount"), addedCount);
                    if (IsExpertProfile()) {
                        if (ui.PopupManager != null)
                            ui.PopupManager.ShowPopup(title, message);
                    } else {
                        ui.ShowPopup(title, message, PopupType.Normal);
                    }
                }
            } catch {
            }
            try {
                SoundManager soundManager = SoundManager.Get();
                if (soundManager != null)
                    InvokeOneArg(soundManager, "PlaySFX", "AddItemToList");
            } catch {
            }
        }

        private static void DecrementPendingShoppingListCount(PurchaseKey key)
        {
            int count;
            if (!PendingShoppingListCounts.TryGetValue(key, out count))
                return;
            if (count <= 1)
                PendingShoppingListCounts.Remove(key);
            else
                PendingShoppingListCounts[key] = count - 1;
        }

        private static void ClearPendingShoppingListQueue()
        {
            PendingShoppingListAdds.Clear();
            PendingShoppingListCounts.Clear();
        }

        private static CarLoader GetCarLoader(InteractiveObject interactiveObject)
        {
            if (interactiveObject == null)
                return null;
            try {
                GameScript game = GameScript.Get();
                return game != null ?
                    game.FindIOCarLoader(interactiveObject.gameObject) : null;
            } catch {
                return null;
            }
        }

        private static CarLoader GetHoveredCarLoader(Raycast raycast)
        {
            try {
                GameScript game = GameScript.Get();
                CarLoader loader = game != null ?
                    game.GetIOMouseOverCarLoader2() : null;
                if (loader != null)
                    return loader;
            } catch {
            }

            if (raycast == null)
                return null;
            try {
                Transform hitTransform = raycast.hit.transform;
                if (hitTransform != null) {
                    CarLoader hitLoader =
                        hitTransform.GetComponentInParent<CarLoader>();
                    if (hitLoader != null)
                        return hitLoader;
                }

                CarLoader loader = raycast.prevCarLoader;
                if (loader == null || hitTransform == null)
                    return null;
                Transform loaderTransform = loader.transform;
                return hitTransform == loaderTransform ||
                    hitTransform.IsChildOf(loaderTransform) ? loader : null;
            } catch {
                return null;
            }
        }

        private static void GetSystemProgress(InteractiveObject interactiveObject,
            out int examined, out int total)
        {
            int available;
            GetSystemAvailableProgress(interactiveObject, MaximumInspectionSkillLevel,
                out examined, out available, out total);
        }

        private static void GetSystemAvailableProgress(
            InteractiveObject system, int skillLevel, out int examined,
            out int available, out int full)
        {
            examined = 0;
            available = 0;
            full = 0;
            if (system == null)
                return;

            List<string> specification = GetSystemSpecificationPartIds(system);
            for (int index = 0; index < specification.Count; index++) {
                string id = specification[index];
                if (InspectionVisualSystem.IsDependentVisualPart(system, id))
                    continue;
                int required = GetPartInspectionSkillLevel(system, id);
                if (required <= 0)
                    continue;
                full++;
                if (required <= skillLevel)
                    available++;
            }
            if (available <= 0)
                return;
            foreach (PartScript part in GetSystemParts(system)) {
                if (!IsValidUnityObject(part) || !part.IsExamined)
                    continue;
                string id = SafePartId(part);
                if (!string.IsNullOrEmpty(id) && IsPurchasablePart(id) &&
                    IsPartAvailableForInspection(system, id, skillLevel))
                    examined++;
            }
            int systemId;
            HashSet<int> fallback;
            if (TryGetInstanceId(system, out systemId) &&
                MissingSystemFallback.TryGetValue(systemId, out fallback) &&
                fallback.Count > 0) {
                foreach (var missing in GetMissingSpecificationParts(system, specification)) {
                    if (fallback.Contains(missing.Key) &&
                        (!IsValidUnityObject(missing.Value) || !missing.Value.IsExamined) &&
                        IsPartAvailableForInspection(system, specification[missing.Key],
                            skillLevel))
                        examined++;
                }
            }
            examined = Math.Min(examined, available);
        }

        private static void GetSystemPresentProgress(
            InteractiveObject system, int skillLevel, out int examined,
            out int available, out int full)
        {
            examined = 0;
            available = 0;
            full = 0;
            if (!IsValidUnityObject(system))
                return;

            List<PartScript> parts = GetSystemParts(system);
            for (int index = 0; index < parts.Count; index++) {
                PartScript part = parts[index];
                if (IsInspectionLogicallyUnmountedPart(part))
                    continue;
                string id = SafePartId(part);
                if (string.IsNullOrEmpty(id) || !IsPurchasablePart(id) ||
                    InspectionVisualSystem.IsDependentVisualPart(system, id))
                    continue;
                int required = GetPartInspectionSkillLevel(system, id);
                if (required <= 0)
                    continue;
                full++;
                if (required > skillLevel)
                    continue;
                available++;
                if (part.IsExamined)
                    examined++;
            }
        }

        private static void GetInspectionGroupPresentProgress(
            InteractiveObject system, int skillLevel, out int examined,
            out int available, out int full)
        {
            InspectionSystemGroup group = GetInspectionSystemGroup(system);
            if (group == InspectionSystemGroup.None) {
                GetSystemPresentProgress(system, skillLevel, out examined,
                    out available, out full);
                return;
            }

            examined = 0;
            available = 0;
            full = 0;
            CarLoader loader = GetCarLoader(system);
            List<InteractiveObject> systems = GetInspectionSystems(loader);
            for (int index = 0; index < systems.Count; index++) {
                InteractiveObject member = systems[index];
                if (GetInspectionSystemGroup(member) != group)
                    continue;
                int memberExamined;
                int memberAvailable;
                int memberFull;
                GetSystemPresentProgress(member, skillLevel,
                    out memberExamined, out memberAvailable, out memberFull);
                examined += memberExamined;
                available += memberAvailable;
                full += memberFull;
            }
        }

        private static void GetBodyPresentProgress(CarLoader loader,
            int skillLevel, out int examined, out int available, out int full)
        {
            examined = 0;
            available = 0;
            full = 0;
            if (!IsValidUnityObject(loader) || skillLevel <= 0)
                return;

            List<BodyPartSlot> parts = GetBodyParts(loader);
            for (int index = 0; index < parts.Count; index++) {
                BodyPartSlot slot = parts[index];
                if (slot == null || IsBodyPartUnmounted(slot))
                    continue;
                full++;
                available++;
                if (IsBodyPartExamined(slot))
                    examined++;
            }
        }

        private static void GetInspectionGroupAvailableProgress(
            InteractiveObject system, int skillLevel, out int examined,
            out int available, out int full)
        {
            InspectionSystemGroup group = GetInspectionSystemGroup(system);
            if (group == InspectionSystemGroup.None) {
                GetSystemAvailableProgress(system, skillLevel, out examined,
                    out available, out full);
                return;
            }

            examined = 0;
            available = 0;
            full = 0;
            CarLoader loader = GetCarLoader(system);
            List<InteractiveObject> systems = GetInspectionSystems(loader);
            for (int index = 0; index < systems.Count; index++) {
                InteractiveObject member = systems[index];
                if (GetInspectionSystemGroup(member) != group)
                    continue;
                int memberExamined;
                int memberAvailable;
                int memberFull;
                GetSystemAvailableProgress(member, skillLevel,
                    out memberExamined, out memberAvailable, out memberFull);
                examined += memberExamined;
                available += memberAvailable;
                full += memberFull;
            }
        }

        private static bool IsUnmountedPart(PartScript part)
        {
            return IsValidUnityObject(part) && part.IsUnmounted;
        }

        private static List<string> GetSystemSpecificationPartIds(
            InteractiveObject interactiveObject)
        {
            List<string> cached;
            if (interactiveObject == null)
                return new List<string>();

            int systemId;
            if (!TryGetSystemCacheId(interactiveObject, out systemId))
                return new List<string>();
            if (SystemSpecificationPartIdsCache.TryGetValue(systemId, out cached))
                return cached;

            List<string> result = new List<string>();
            CarLoader loader = GetCarLoader(interactiveObject);
            if (loader != null) {
                object configuredParts = InvokeNoArgs(loader, "GetParts") ??
                    ReadMember(loader, "Parts");
                VisitCollection(configuredParts, delegate(object value) {
                    if (value == null)
                        return;

                    string id = ToText(ReadMember(value, "p_name"));
                    if (string.IsNullOrEmpty(id) ||
                        !IsPurchasablePart(id))
                        return;

                    GameObject handle = ReadMember(value, "p_handle") as GameObject;
                    if (handle == null)
                        return;

                    InteractiveObject owner = null;
                    try {
                        owner = handle.transform.GetComponentInParent<InteractiveObject>();
                    } catch {
                    }
                    int ownerId;
                    if (TryGetInstanceId(owner, out ownerId) &&
                        ownerId == systemId)
                        result.Add(id);
                });
                AppendSystemWheelSpecification(loader, interactiveObject, result);
            }

            Dictionary<string, int> configuredCounts =
                new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < result.Count; index++) {
                int count;
                configuredCounts.TryGetValue(result[index], out count);
                configuredCounts[result[index]] = count + 1;
            }

            Dictionary<string, int> mountedCounts =
                new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<PartScript> mountedParts = GetSystemParts(interactiveObject);
            for (int index = 0; index < mountedParts.Count; index++) {
                PartScript part = mountedParts[index];
                if (part == null)
                    continue;
                string id = null;
                try {
                    id = part.GetID();
                } catch {
                }
                if (string.IsNullOrEmpty(id) || !IsPurchasablePart(id))
                    continue;

                int mountedCount;
                mountedCounts.TryGetValue(id, out mountedCount);
                mountedCount++;
                mountedCounts[id] = mountedCount;

                int configuredCount;
                configuredCounts.TryGetValue(id, out configuredCount);
                if (mountedCount > configuredCount) {
                    result.Add(id);
                    configuredCounts[id] = configuredCount + 1;
                }
            }

            SortInspectionSpecificationPartIds(interactiveObject, result);
            SystemSpecificationPartIdsCache[systemId] = result;
            return result;
        }

        private static List<PartScript> GetSystemParts(
            InteractiveObject interactiveObject)
        {
            if (interactiveObject == null)
                return new List<PartScript>();

            int systemId;
            if (!TryGetSystemCacheId(interactiveObject, out systemId))
                return new List<PartScript>();
            List<PartScript> cached;
            if (SystemPartsCache.TryGetValue(systemId, out cached))
                return cached;

            List<PartScript> result = new List<PartScript>();
            CarLoader loader = GetCarLoader(interactiveObject);
            HashSet<int> seen = new HashSet<int>();
            for (int index = 0; index < SystemPartMemberNames.Length; index++)
                AppendSystemPartCollection(ReadMember(interactiveObject,
                    SystemPartMemberNames[index]), result, seen);
            if (result.Count > 0) {
                AppendSystemWheelParts(loader, interactiveObject, result, seen);
                SortInspectionSystemParts(interactiveObject, result);
                SystemPartsCache[systemId] = result;
                return result;
            }

            PartScript[] parts = null;
            try {
                parts = interactiveObject.GetComponentsInChildren<PartScript>(true);
            } catch {
            }
            if (parts == null || parts.Length == 0) {
                AppendSystemWheelParts(loader, interactiveObject, result, seen);
                SortInspectionSystemParts(interactiveObject, result);
                SystemPartsCache[systemId] = result;
                return result;
            }

            HashSet<int> carPartIds = GetCarPartInstanceIds(loader);
            for (int index = 0; index < parts.Length; index++) {
                PartScript part = parts[index];
                if (!IsSystemSpecificationPart(part, carPartIds))
                    continue;
                InteractiveObject owner = null;
                try {
                    owner = part.GetComponentInParent<InteractiveObject>();
                } catch {
                }
                int ownerId;
                if (IsValidUnityObject(owner) &&
                    (!TryGetInstanceId(owner, out ownerId) ||
                        ownerId != systemId))
                    continue;
                int partId;
                if (!TryGetInstanceId(part, out partId))
                    continue;
                if (seen.Add(partId))
                    result.Add(part);
            }

            if (result.Count > 0) {
                AppendSystemWheelParts(loader, interactiveObject, result, seen);
                SortInspectionSystemParts(interactiveObject, result);
                SystemPartsCache[systemId] = result;
                return result;
            }

            for (int index = 0; index < parts.Length; index++) {
                PartScript part = parts[index];
                if (!IsSystemSpecificationPart(part, carPartIds))
                    continue;
                int partId;
                if (!TryGetInstanceId(part, out partId))
                    continue;
                if (seen.Add(partId))
                    result.Add(part);
            }
            AppendSystemWheelParts(loader, interactiveObject, result, seen);
            SortInspectionSystemParts(interactiveObject, result);
            SystemPartsCache[systemId] = result;
            return result;
        }

        private static void SortInspectionSystemParts(
            InteractiveObject system, List<PartScript> parts)
        {
            if (system == null || parts == null || parts.Count < 2)
                return;

            bool engineSystem = IsEngineInspectionSystem(system);
            bool suspensionSystem = !engineSystem &&
                IsSuspensionInspectionSystem(system);
            WheelSpec wheel = suspensionSystem ?
                GetInspectionPartOrderWheel(system) : null;
            List<InspectionPartOrderEntry<PartScript>> ordered =
                new List<InspectionPartOrderEntry<PartScript>>(parts.Count);
            Transform root = system.transform;
            for (int index = 0; index < parts.Count; index++) {
                PartScript part = parts[index];
                InspectionPartOrderEntry<PartScript> entry =
                    new InspectionPartOrderEntry<PartScript>();
                entry.Value = part;
                entry.PartId = SafePartId(part);
                entry.Level = GetPartInspectionSkillLevel(system, entry.PartId);
                entry.Priority = GetInspectionPartSortPriority(entry.PartId,
                    engineSystem, suspensionSystem, wheel);
                entry.Depth = GetInspectionPartRelativeDepth(root,
                    part != null ? part.transform : null);
                entry.OriginalIndex = index;
                ordered.Add(entry);
            }

            ordered.Sort(delegate(InspectionPartOrderEntry<PartScript> left,
                InspectionPartOrderEntry<PartScript> right) {
                return CompareInspectionPartOrder(left.Level, left.Priority,
                    left.PartId, left.Depth, left.OriginalIndex, right.Level,
                    right.Priority, right.PartId, right.Depth,
                    right.OriginalIndex);
            });

            parts.Clear();
            for (int index = 0; index < ordered.Count; index++)
                parts.Add(ordered[index].Value);
        }

        private static void SortInspectionSpecificationPartIds(
            InteractiveObject system, List<string> partIds)
        {
            if (system == null || partIds == null || partIds.Count < 2)
                return;

            bool engineSystem = IsEngineInspectionSystem(system);
            bool suspensionSystem = !engineSystem &&
                IsSuspensionInspectionSystem(system);
            WheelSpec wheel = suspensionSystem ?
                GetInspectionPartOrderWheel(system) : null;
            List<InspectionPartOrderEntry<string>> ordered =
                new List<InspectionPartOrderEntry<string>>(partIds.Count);
            for (int index = 0; index < partIds.Count; index++) {
                InspectionPartOrderEntry<string> entry =
                    new InspectionPartOrderEntry<string>();
                entry.Value = partIds[index];
                entry.PartId = partIds[index];
                entry.Level = GetPartInspectionSkillLevel(system, entry.PartId);
                entry.Priority = GetInspectionPartSortPriority(entry.PartId,
                    engineSystem, suspensionSystem, wheel);
                entry.Depth = 0;
                entry.OriginalIndex = index;
                ordered.Add(entry);
            }

            ordered.Sort(delegate(InspectionPartOrderEntry<string> left,
                InspectionPartOrderEntry<string> right) {
                return CompareInspectionPartOrder(left.Level, left.Priority,
                    left.PartId, left.Depth, left.OriginalIndex, right.Level,
                    right.Priority, right.PartId, right.Depth,
                    right.OriginalIndex);
            });

            partIds.Clear();
            for (int index = 0; index < ordered.Count; index++)
                partIds.Add(ordered[index].Value);
        }

        private static int CompareInspectionPartOrder(
            int leftLevel, int leftPriority, string leftId, int leftDepth,
            int leftIndex, int rightLevel, int rightPriority, string rightId,
            int rightDepth, int rightIndex)
        {
            int comparison = leftLevel.CompareTo(rightLevel);
            if (comparison != 0)
                return comparison;
            comparison = leftPriority.CompareTo(rightPriority);
            if (comparison != 0)
                return comparison;
            comparison = leftDepth.CompareTo(rightDepth);
            if (comparison != 0)
                return comparison;
            comparison = string.Compare(leftId, rightId,
                StringComparison.OrdinalIgnoreCase);
            if (comparison != 0)
                return comparison;
            return leftIndex.CompareTo(rightIndex);
        }

        private static int GetInspectionPartRelativeDepth(Transform root,
            Transform target)
        {
            if (root == null || target == null)
                return int.MaxValue;
            int depth = 0;
            Transform current = target;
            while (current != null && current != root) {
                depth++;
                current = current.parent;
            }
            return current == root ? depth : int.MaxValue;
        }

        private static WheelSpec GetInspectionPartOrderWheel(
            InteractiveObject system)
        {
            WheelSpec wheel;
            CarLoader loader = GetCarLoader(system);
            return TryGetSystemWheelSpec(loader, system, out wheel) ?
                wheel : null;
        }

        private static int GetInspectionPartSortPriority(string partId,
            bool engineSystem, bool suspensionSystem, WheelSpec wheel)
        {
            if (string.IsNullOrEmpty(partId))
                return 100;
            if (engineSystem)
                return GetEngineInspectionPartSortPriority(partId);
            if (suspensionSystem)
                return GetSuspensionInspectionPartSortPriority(partId, wheel);
            return 100;
        }

        private static bool IsEngineInspectionSystem(InteractiveObject system)
        {
            string rawId = null;
            try {
                rawId = NormalizeSystemName(system != null ?
                    system.GetID() : null);
            } catch {
            }
            return !string.IsNullOrEmpty(rawId) && rawId.StartsWith(
                "engine_", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSuspensionInspectionSystem(
            InteractiveObject system)
        {
            string rawId = null;
            string objectName = null;
            try {
                rawId = NormalizeSystemName(system != null ?
                    system.GetID() : null);
            } catch {
            }
            try {
                objectName = NormalizeSystemName(system != null ?
                    system.name : null);
            } catch {
            }

            return !string.IsNullOrEmpty(rawId) &&
                (rawId.StartsWith("FrontRight",
                    StringComparison.OrdinalIgnoreCase) ||
                rawId.StartsWith("FrontLeft",
                    StringComparison.OrdinalIgnoreCase) ||
                rawId.StartsWith("RearRight",
                    StringComparison.OrdinalIgnoreCase) ||
                rawId.StartsWith("RearLeft",
                    StringComparison.OrdinalIgnoreCase)) ||
                !string.IsNullOrEmpty(objectName) &&
                (objectName.StartsWith("FLSusp",
                    StringComparison.OrdinalIgnoreCase) ||
                objectName.StartsWith("FRSusp",
                    StringComparison.OrdinalIgnoreCase) ||
                objectName.StartsWith("RLSusp",
                    StringComparison.OrdinalIgnoreCase) ||
                objectName.StartsWith("RRSusp",
                    StringComparison.OrdinalIgnoreCase));
        }

        private static int GetEngineInspectionPartSortPriority(string partId)
        {
            string value = partId.ToLowerInvariant();
            if (ContainsAnyInspectionToken(value, "belt", "pasek"))
                return 10;
            if (ContainsAnyInspectionToken(value, "pulley", "kolo_pas",
                    "roller", "rolka", "idler", "tensioner",
                    "napinacz"))
                return 11;
            if (ContainsAnyInspectionToken(value, "cap", "korek", "bagnet",
                    "cover", "pokry", "naklad", "filter", "filtr",
                    "hose", "pipe", "przewod", "wez", "manifold",
                    "kolektor", "alternator", "starter", "pompa",
                    "turbo", "supercharger", "cew", "coil", "swiec",
                    "spark", "inject", "wtrysk", "carb", "throttle",
                    "przepust", "air_", "airbox", "dolot", "wydech",
                    "exhaust"))
                return 20;
            if (ContainsAnyInspectionToken(value, "miska", "oil_pan"))
                return 30;
            if (ContainsAnyInspectionToken(value, "blok", "block", "glowic",
                    "head", "uszczel"))
                return 40;
            if (LooksLikeInternalPowertrainPart(partId) ||
                ContainsAnyInspectionToken(value, "cylinder", "tulej",
                    "liner", "ring", "piersc"))
                return 80;
            return 25;
        }

        private static int GetSuspensionInspectionPartSortPriority(
            string partId, WheelSpec wheel)
        {
            if (wheel != null) {
                if (!string.IsNullOrEmpty(wheel.TireId) &&
                    string.Equals(partId, wheel.TireId,
                        StringComparison.OrdinalIgnoreCase))
                    return 0;
                if (!string.IsNullOrEmpty(wheel.RimId) &&
                    string.Equals(partId, wheel.RimId,
                        StringComparison.OrdinalIgnoreCase))
                    return 1;
            }

            string value = partId.ToLowerInvariant();
            if (ContainsAnyInspectionToken(value, "tire_", "tire", "opona"))
                return 0;
            if (ContainsAnyInspectionToken(value, "rim_", "felga", "rim"))
                return 1;
            if (ContainsAnyInspectionToken(value, "klock", "pad",
                    "szczek", "shoe", "lozysk", "bearing") ||
                LooksLikeDeepSuspensionPart(partId))
                return 80;
            if (ContainsAnyInspectionToken(value, "tarcz", "disc",
                    "beben", "drum", "zacisk", "caliper", "piast",
                    "hub"))
                return 70;
            return 20;
        }

        private static bool ContainsAnyInspectionToken(string value,
            params string[] tokens)
        {
            if (string.IsNullOrEmpty(value) || tokens == null)
                return false;
            for (int index = 0; index < tokens.Length; index++) {
                string token = tokens[index];
                if (!string.IsNullOrEmpty(token) &&
                    value.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static bool IsSystemSpecificationPart(PartScript part,
            HashSet<int> carPartIds)
        {
            if (part == null)
                return false;
            try {
                int partId;
                if (!TryGetInstanceId(part, out partId))
                    return false;
                if (carPartIds != null && !carPartIds.Contains(partId))
                    return false;
                string id = part.GetID();
                return !string.IsNullOrEmpty(id) && IsPurchasablePart(id);
            } catch {
                return false;
            }
        }

        private static HashSet<int> GetCarPartInstanceIds(CarLoader loader)
        {
            if (loader == null)
                return null;

            int loaderId;
            if (!TryGetVehicleCacheId(loader, out loaderId))
                return null;
            HashSet<int> cached;
            if (LoaderPartInstanceIds.TryGetValue(loaderId, out cached))
                return cached;

            cached = new HashSet<int>();
            Transform root = VehicleCacheIdentities[loaderId].Root;
            foreach (PartScript part in root.GetComponentsInChildren<PartScript>(true)) {
                int partId;
                if (TryGetInstanceId(part, out partId))
                    cached.Add(partId);
            }
            LoaderPartInstanceIds[loaderId] = cached;
            return cached;
        }

        private static void AppendSystemPartCollection(object collection,
            List<PartScript> result, HashSet<int> seen)
        {
            if (collection == null || result == null || seen == null)
                return;
            VisitCollection(collection, delegate(object value) {
                PartScript part = value as PartScript;
                if (part == null)
                    return;
                int partId;
                if (TryGetInstanceId(part, out partId) && seen.Add(partId))
                    result.Add(part);
            });
        }

        private static string NormalizeSystemName(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            string result = value.Trim();
            if (result.StartsWith("#", StringComparison.Ordinal))
                result = result.Substring(1);
            int clone = result.IndexOf("(Clone)",
                StringComparison.OrdinalIgnoreCase);
            if (clone >= 0)
                result = result.Substring(0, clone);
            return result.Trim();
        }

        private static string GetSpecificInspectionSystemName(
            InteractiveObject system)
        {
            if (system == null)
                return null;

            string rawId = null;
            string objectName = null;
            try {
                rawId = NormalizeSystemName(system.GetID());
            } catch {
            }
            objectName = NormalizeSystemName(system.name);

            if ((!string.IsNullOrEmpty(rawId) && rawId.StartsWith(
                        "FrontLeft", StringComparison.OrdinalIgnoreCase)) ||
                objectName.StartsWith("FLSusp",
                    StringComparison.OrdinalIgnoreCase))
                return ModLocalization.Get("LOC_SharpEyeSuspensionFrontLeft");
            if ((!string.IsNullOrEmpty(rawId) && rawId.StartsWith(
                        "FrontRight", StringComparison.OrdinalIgnoreCase)) ||
                objectName.StartsWith("FRSusp",
                    StringComparison.OrdinalIgnoreCase))
                return ModLocalization.Get("LOC_SharpEyeSuspensionFrontRight");
            if ((!string.IsNullOrEmpty(rawId) && rawId.StartsWith(
                        "RearLeft", StringComparison.OrdinalIgnoreCase)) ||
                objectName.StartsWith("RLSusp",
                    StringComparison.OrdinalIgnoreCase))
                return ModLocalization.Get("LOC_SharpEyeSuspensionRearLeft");
            if ((!string.IsNullOrEmpty(rawId) && rawId.StartsWith(
                        "RearRight", StringComparison.OrdinalIgnoreCase)) ||
                objectName.StartsWith("RRSusp",
                    StringComparison.OrdinalIgnoreCase))
                return ModLocalization.Get("LOC_SharpEyeSuspensionRearRight");
            if ((!string.IsNullOrEmpty(rawId) && rawId.StartsWith(
                        "FrontCenter", StringComparison.OrdinalIgnoreCase)) ||
                objectName.StartsWith("FCSusp",
                    StringComparison.OrdinalIgnoreCase))
                return ModLocalization.Get("LOC_SharpEyeSuspensionFrontCenter");
            if ((!string.IsNullOrEmpty(rawId) && rawId.StartsWith(
                        "RearCenter", StringComparison.OrdinalIgnoreCase)) ||
                objectName.StartsWith("RCSusp",
                    StringComparison.OrdinalIgnoreCase))
                return ModLocalization.Get("LOC_SharpEyeSuspensionRearCenter");
            return null;
        }

        private static string GetLocalizedSystemName(InteractiveObject system)
        {
            int systemId;
            if (!TryGetSystemCacheId(system, out systemId))
                return string.Empty;

            string groupName = GetInspectionSystemGroupName(
                GetInspectionSystemGroup(system));
            if (IsUserFacingSystemName(groupName))
                return groupName;

            string specificName = GetSpecificInspectionSystemName(system);
            if (IsUserFacingSystemName(specificName))
                return specificName;

            string cached;
            if (SystemNameCache.TryGetValue(systemId, out cached) &&
                IsUserFacingSystemName(cached))
                return cached;

            string categoryName = GetLocalizedSystemCategoryName(system);
            if (IsUserFacingSystemName(categoryName)) {
                SystemNameCache[systemId] = categoryName;
                return categoryName;
            }

            string directName = ToText(ReadMember(system, "LocalizedName"));
            if (!IsUserFacingSystemName(directName))
                directName = ToText(ReadMember(system, "localizedName"));
            if (!IsUserFacingSystemName(directName))
                directName = ToText(InvokeNoArgs(system, "GetLocalizedName"));
            if (IsUserFacingSystemName(directName) &&
                !LooksLikeTechnicalSystemName(system, directName)) {
                SystemNameCache[systemId] = directName;
                return directName;
            }

            GameInventory inventory = Singleton<GameInventory>.Instance;
            string rawId = null;
            try {
                rawId = system.GetID();
            } catch {
            }
            if (inventory == null)
                return NormalizeSystemName(rawId);

            string ioName = null;
            string ioId = null;
            try {
                ioName = inventory.GetIOLocalizedName(system);
            } catch {
            }
            try {
                ioId = inventory.GetInteractiveObjectID(system);
            } catch {
            }
            if (IsUserFacingSystemName(ioName) &&
                !LooksLikeTechnicalSystemName(system, ioName)) {
                SystemNameCache[systemId] = ioName;
                return ioName;
            }

            string[] candidates = new string[] { ioName, ioId, rawId,
                NormalizeSystemName(ioName), NormalizeSystemName(ioId),
                NormalizeSystemName(rawId) };
            object localization = ReadMember(inventory, "localization") ??
                ReadMember(inventory, "Localization");
            for (int index = 0; index < candidates.Length; index++) {
                string candidate = candidates[index];
                if (string.IsNullOrEmpty(candidate))
                    continue;

                string localized = TryLocalizeSystemName(candidate);
                if (!IsUserFacingSystemName(localized))
                    localized = ToText(InvokeOneArg(localization,
                        "GetLocalizedValue", candidate));
                if (!IsUserFacingSystemName(localized)) {
                    try {
                        localized = inventory.GetLocalizedName(candidate);
                    } catch {
                    }
                }
                if (!IsUserFacingSystemName(localized)) {
                    try {
                        localized = inventory.GetItemLocalizeName(candidate);
                    } catch {
                    }
                }
                if (!IsUserFacingSystemName(localized) ||
                    LooksLikeTechnicalSystemName(system, localized))
                    continue;

                SystemNameCache[systemId] = localized;
                return localized;
            }

            List<string> specification = GetSystemSpecificationPartIds(system);
            string specificationName = GetSpecificationSystemName(
                rawId, specification);
            if (IsUserFacingSystemName(specificationName)) {
                SystemNameCache[systemId] = specificationName;
                return specificationName;
            }

            return NormalizeSystemName(!string.IsNullOrEmpty(ioId) ?
                ioId : rawId);
        }

        private static string GetSpecificationSystemName(string rawId,
            List<string> specification)
        {
            if (specification == null || specification.Count == 0)
                return null;

            string commonName = null;
            for (int index = 0; index < specification.Count; index++) {
                string id = specification[index];
                string partName = GetPartDisplayName(id);
                if (!IsLocalizedPartName(id, partName)) {
                    commonName = null;
                    break;
                }
                if (commonName == null) {
                    commonName = partName;
                    continue;
                }
                if (!string.Equals(commonName, partName,
                        StringComparison.OrdinalIgnoreCase)) {
                    commonName = null;
                    break;
                }
            }
            if (IsUserFacingSystemName(commonName))
                return commonName;

            string normalizedId = NormalizeSystemName(rawId);
            if (!string.IsNullOrEmpty(normalizedId) &&
                normalizedId.StartsWith("Downpipe",
                    StringComparison.OrdinalIgnoreCase)) {
                string firstId = specification[0];
                string firstName = GetPartDisplayName(firstId);
                if (IsLocalizedPartName(firstId, firstName))
                    return firstName;
            }

            if (specification.Count == 1) {
                string onlyId = specification[0];
                string onlyName = GetPartDisplayName(onlyId);
                if (IsLocalizedPartName(onlyId, onlyName))
                    return onlyName;
            }
            return null;
        }

        private static string GetLocalizedSystemCategoryName(
            InteractiveObject system)
        {
            string key = GetSystemLocalizationKey(system);
            if (string.IsNullOrEmpty(key))
                return null;

            string localized = TryLocalizeSystemName(key);
            if (!IsUserFacingSystemName(localized)) {
                try {
                    GameInventory inventory = Singleton<GameInventory>.Instance;
                    object localization = ReadMember(inventory, "localization") ??
                        ReadMember(inventory, "Localization");
                    localized = ToText(InvokeOneArg(localization,
                        "GetLocalizedValue", key));
                } catch {
                }
            }
            if (!IsUserFacingSystemName(localized) ||
                string.Equals(localized, key, StringComparison.OrdinalIgnoreCase))
                return null;
            return localized;
        }

        private static string GetSystemLocalizationKey(InteractiveObject system)
        {
            if (system == null)
                return null;

            string objectName = null;
            string rawId = null;
            try {
                objectName = system.name;
                rawId = NormalizeSystemName(system.GetID());
            } catch {
            }

            if (!string.IsNullOrEmpty(objectName) &&
                objectName.EndsWith("Susp", StringComparison.OrdinalIgnoreCase))
                return "#suspension";
            if (string.IsNullOrEmpty(rawId))
                return null;
            if (rawId.StartsWith("engine_",
                    StringComparison.OrdinalIgnoreCase))
                return "#engine";
            if (rawId.StartsWith("FrontRight",
                    StringComparison.OrdinalIgnoreCase) ||
                rawId.StartsWith("FrontCenter",
                    StringComparison.OrdinalIgnoreCase) ||
                rawId.StartsWith("RearRight",
                    StringComparison.OrdinalIgnoreCase) ||
                rawId.StartsWith("RearCenter",
                    StringComparison.OrdinalIgnoreCase))
                return "#suspension";

            int separator = rawId.IndexOf('_');
            string stem = separator > 0 ? rawId.Substring(0, separator) : rawId;
            int firstDigit = -1;
            for (int index = 0; index < stem.Length; index++) {
                if (!char.IsDigit(stem[index]))
                    continue;
                firstDigit = index;
                break;
            }
            if (firstDigit > 0)
                stem = stem.Substring(0, firstDigit);
            int end = stem.Length;
            while (end > 0 && char.IsDigit(stem[end - 1]))
                end--;
            stem = stem.Substring(0, end);
            if (string.IsNullOrEmpty(stem))
                return null;
            return "#" + stem.ToLowerInvariant();
        }

        private static string TryLocalizeSystemName(string value)
        {
            if (string.IsNullOrEmpty(value))
                return null;

            if (!localizeMethodResolved) {
                localizeMethodResolved = true;
                try {
                    Type[] types = typeof(GameScript).Assembly.GetTypes();
                    for (int typeIndex = 0; typeIndex < types.Length &&
                        localizeMethod == null; typeIndex++) {
                        Type type = types[typeIndex];
                        if (type == null || type.Name.IndexOf("Localiz",
                                StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                        MethodInfo[] methods = type.GetMethods(
                            BindingFlags.Public | BindingFlags.NonPublic |
                            BindingFlags.Static);
                        for (int methodIndex = 0; methodIndex < methods.Length;
                            methodIndex++) {
                            MethodInfo method = methods[methodIndex];
                            if (!string.Equals(method.Name, "Localize",
                                    StringComparison.Ordinal) ||
                                method.ReturnType != typeof(string))
                                continue;
                            ParameterInfo[] parameters = method.GetParameters();
                            if (parameters.Length == 1 &&
                                parameters[0].ParameterType == typeof(string)) {
                                localizeMethod = method;
                                break;
                            }
                        }
                    }
                } catch {
                    localizeMethod = null;
                }
            }

            if (localizeMethod == null)
                return null;
            try {
                return localizeMethod.Invoke(null, new object[] { value }) as string;
            } catch {
                return null;
            }
        }

        private static string GetBodyDisplayName()
        {
            if (!string.IsNullOrEmpty(bodyDisplayName))
                return bodyDisplayName;

            try {
                string localized = TryLocalizeSystemName("#body");
                if (!IsUserFacingSystemName(localized)) {
                    GameInventory inventory = Singleton<GameInventory>.Instance;
                    object localization = ReadMember(inventory, "localization") ??
                        ReadMember(inventory, "Localization");
                    localized = ToText(InvokeOneArg(localization,
                        "GetLocalizedValue", "#body"));
                }
                if (IsUserFacingSystemName(localized)) {
                    bodyDisplayName = localized;
                    return bodyDisplayName;
                }
            } catch {
            }
            bodyDisplayName = ModLocalization.Get("LOC_SharpEyeBody");
            return bodyDisplayName;
        }

        private static bool IsUserFacingSystemName(string value)
        {
            return !string.IsNullOrEmpty(value) &&
                !value.StartsWith("#", StringComparison.Ordinal) &&
                value.IndexOf("(Clone)", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static bool LooksLikeTechnicalSystemName(InteractiveObject system,
            string value)
        {
            if (system == null || string.IsNullOrEmpty(value))
                return false;
            string normalizedValue = NormalizeSystemName(value);
            string rawId = null;
            try {
                rawId = NormalizeSystemName(system.GetID());
            } catch {
            }
            return !string.IsNullOrEmpty(rawId) &&
                string.Equals(normalizedValue, rawId,
                    StringComparison.OrdinalIgnoreCase);
        }

        private static void SetInspectionIndicator(UnityEngine.Object system,
            int examined, int available)
        {
            SetInspectionIndicator(system,
                examined.ToString(CultureInfo.InvariantCulture) + " / " +
                available.ToString(CultureInfo.InvariantCulture));
        }

        private static void SetInspectionIndicator(InteractiveObject system,
            int skillLevel)
        {
            if (indicatorDirty || indicatorSystem != system ||
                string.IsNullOrEmpty(indicatorText)) {
                int examined;
                int available;
                int full;
                GetInspectionGroupAvailableProgress(system, skillLevel,
                    out examined, out available, out full);
                SetInspectionIndicator(system, examined, available);
            } else {
                SetInspectionIndicator(system, indicatorText);
            }
        }

        private static void SetInspectionIndicator(UnityEngine.Object system,
            string text)
        {
            int systemId;
            if (!TryGetInstanceId(system, out systemId))
                return;
            int indicatorSystemId;
            bool changed = indicatorDirty ||
                !TryGetInstanceId(indicatorSystem, out indicatorSystemId) ||
                indicatorSystemId != systemId ||
                !string.Equals(indicatorText, text, StringComparison.Ordinal);
            try {
                UIManager ui = UIManager.Get();
                if (IsExpertProfile()) {
                    if (!IsValidUnityObject(expertInspectionIndicator)) {
                        UnityEngine.UI.Text source = ui != null ?
                            ReadMember(ui, "TextDescription") as
                                UnityEngine.UI.Text : null;
                        expertInspectionIndicator =
                            NativeUiFactory.CreateNativeHoverCounter(source,
                                "CMS21GameplayPlus_SharpEye_HoverCounter");
                    }
                    if (IsValidUnityObject(expertInspectionIndicator)) {
                        if (expertInspectionIndicator.text != text)
                            expertInspectionIndicator.text = text;
                        if (!expertInspectionIndicator.gameObject.activeSelf)
                            expertInspectionIndicator.gameObject.SetActive(true);
                    }
                } else if (ui != null) {
                    ui.SetBonusTextDescription(text);
                }
                if (changed) {
                    indicatorSystem = system;
                    indicatorText = text;
                    indicatorDirty = false;
                }
            } catch {
            }
        }

        private static void DestroyExpertInspectionIndicator()
        {
            if (IsValidUnityObject(expertInspectionIndicator)) {
                expertInspectionIndicator.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(expertInspectionIndicator.gameObject);
            }
            expertInspectionIndicator = null;
        }

        private static void ClearSystemIndicator(bool force = false)
        {
            if (IsValidUnityObject(expertInspectionIndicator) &&
                expertInspectionIndicator.gameObject.activeSelf)
                expertInspectionIndicator.gameObject.SetActive(false);
            if (!force && indicatorSystem == null &&
                string.IsNullOrEmpty(indicatorText))
                return;
            try {
                UIManager ui = UIManager.Get();
                if (ui != null)
                    ui.ClearBonusTextDescription();
            } catch {
            }
            indicatorSystem = null;
            indicatorText = null;
            indicatorDirty = true;
        }

        private static void SubtractPerfectInventoryParts(
            Dictionary<PurchaseKey, int> remaining)
        {
            Inventory inventory = Singleton<Inventory>.Instance;
            if (inventory == null)
                return;

            if (inventory.items != null) {
                for (int index = 0; index < inventory.items.Count; index++)
                    ConsumePerfectOwnedItem(inventory.items[index], remaining);
            }

            if (inventory.groups == null)
                return;
            for (int groupIndex = 0; groupIndex < inventory.groups.Count;
                groupIndex++) {
                ConsumePerfectGroup(inventory.groups[groupIndex], remaining);
            }
        }

        private static void SubtractPerfectWarehouseParts(
            Dictionary<PurchaseKey, int> remaining)
        {
            GameManager manager = Singleton<GameManager>.Instance;
            Warehouse warehouse = manager != null ? manager.Warehouse : null;
            if (warehouse == null)
                return;

            int unlocked = Math.Max(0, Warehouse.amountOfUnlockedWarehouses);
            if (warehouse.warehouseList != null) {
                int itemWarehouses = Math.Min(unlocked,
                    warehouse.warehouseList.Count);
                for (int warehouseIndex = 0; warehouseIndex < itemWarehouses;
                    warehouseIndex++) {
                    Il2CppSystem.Collections.Generic.List<Item> items =
                        warehouse.warehouseList[warehouseIndex];
                    if (items == null)
                        continue;
                    for (int index = 0; index < items.Count; index++)
                        ConsumePerfectOwnedItem(items[index], remaining);
                }
            }

            if (warehouse.warehouseGroupList == null)
                return;
            int groupWarehouses = Math.Min(unlocked,
                warehouse.warehouseGroupList.Count);
            for (int warehouseIndex = 0; warehouseIndex < groupWarehouses;
                warehouseIndex++) {
                Il2CppSystem.Collections.Generic.List<GroupItem> groups =
                    warehouse.warehouseGroupList[warehouseIndex];
                if (groups == null)
                    continue;
                for (int groupIndex = 0; groupIndex < groups.Count;
                    groupIndex++) {
                    ConsumePerfectGroup(groups[groupIndex], remaining);
                }
            }
        }

        private static void ConsumePerfectGroup(GroupItem group,
            Dictionary<PurchaseKey, int> remaining)
        {
            if (group == null)
                return;
            object groupItems = ReadMember(group, "ItemList");
            VisitCollection(groupItems, delegate(object value) {
                Item item = value as Item;
                if (item != null)
                    ConsumePerfectOwnedItem(item, remaining);
            });
        }

        private static void ConsumePerfectOwnedItem(Item item,
            Dictionary<PurchaseKey, int> remaining)
        {
            if (item == null || item.Condition < PerfectConditionThreshold)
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

            PurchaseKey exact = FindMatchingRemainingKey(item, exactId,
                remaining);
            if (exact != null) {
                remaining[exact]--;
                return;
            }

            if (!string.IsNullOrEmpty(normalId) &&
                !string.Equals(normalId, exactId, StringComparison.OrdinalIgnoreCase)) {
                PurchaseKey normal = FindMatchingRemainingKey(item, normalId,
                    remaining);
                if (normal != null)
                    remaining[normal]--;
            }
        }

        private static PurchaseKey FindMatchingRemainingKey(Item item,
            string candidateId, Dictionary<PurchaseKey, int> remaining)
        {
            if (string.IsNullOrEmpty(candidateId))
                return null;

            foreach (KeyValuePair<PurchaseKey, int> pair in remaining) {
                PurchaseKey key = pair.Key;
                if (pair.Value <= 0 ||
                    !string.Equals(key.Id, candidateId,
                        StringComparison.OrdinalIgnoreCase))
                    continue;
                if (OwnedItemMatchesKey(item, key))
                    return key;
            }
            return null;
        }

        private static bool OwnedItemMatchesKey(Item item, PurchaseKey key)
        {
            if (key.Kind == PurchaseKind.Part)
                return true;

            object wheelData = ReadMember(item, "WheelData") ?? item;
            int size = ToRoundedInt(ReadMember(wheelData, "Size"));
            if (size != key.Size)
                return false;

            if (key.Kind == PurchaseKind.Rim) {
                int et = ToRoundedInt(ReadMember(wheelData, "ET"));
                return et == key.ET;
            }

            int width = ToRoundedInt(ReadMember(wheelData, "Width"));
            int profile = ToRoundedInt(ReadMember(wheelData, "Profile"));
            return width == key.Width && profile == key.Profile;
        }

        private static PurchaseKey CreateShopListKey(string id,
            object additionalData)
        {
            if (additionalData != null) {
                bool tire = ToBool(ReadMember(additionalData, "Tire"));
                bool rim = ToBool(ReadMember(additionalData, "Rim"));
                int size = ToRoundedInt(ReadMember(additionalData, "Size"));
                if (tire) {
                    return new PurchaseKey(id, PurchaseKind.Tire, size,
                        ToRoundedInt(ReadMember(additionalData, "Width")),
                        ToRoundedInt(ReadMember(additionalData, "Profile")));
                }
                if (rim) {
                    return new PurchaseKey(id, PurchaseKind.Rim, size, 0, 0,
                        ToRoundedInt(ReadMember(additionalData, "ET")));
                }
            }
            return new PurchaseKey(id, PurchaseKind.Part);
        }

        private static ShopListItemDataEx CopyShopListAdditionalData(
            ShopListItemDataEx source)
        {
            ShopListItemDataEx copy = new ShopListItemDataEx();
            copy.Reset();
            if (source == null)
                return copy;
            copy.LicensePlateName = source.LicensePlateName;
            copy.LicensePlate = source.LicensePlate;
            copy.Tire = source.Tire;
            copy.Rim = source.Rim;
            copy.Width = source.Width;
            copy.Size = source.Size;
            copy.Profile = source.Profile;
            copy.ET = source.ET;
            return copy;
        }

        private static bool AddShoppingListItemSilently(UIManager ui,
            PurchaseKey key, ShopListItemDataEx additionalData)
        {
            if (ui == null || key == null || additionalData == null)
                return false;

            try {
                var window = ui.ShopListWindow;
                var items = window != null ? window.items : null;
                if (items == null)
                    return false;

                ShopListItemData exact = null;
                foreach (ShopListItemData item in items) {
                    if (item == null || !string.Equals(item.ID, key.Id,
                        StringComparison.OrdinalIgnoreCase))
                        continue;
                    PurchaseKey existing = CreateShopListKey(item.ID,
                        item.AdditionalData);
                    if (key.Equals(existing)) {
                        exact = item;
                        break;
                    }
                }

                if (exact != null) {
                    exact.Amount = Math.Max(0, exact.Amount) + 1;
                } else {
                    ShopListItemData item = new ShopListItemData();
                    item.ID = key.Id;
                    item.Amount = 1;
                    item.AdditionalData =
                        CopyShopListAdditionalData(additionalData);
                    items.Add(item);
                }

                Increment(ObservedShopList, key, 1);
                return true;
            } catch (Exception exception) {
                ModLogger.Log("[GP-SHOPLIST] Native add failed: " + exception,
                    Types.LoggingLevels.Warning);
                return false;
            }
        }

        private static bool AddToShoppingList(PurchaseKey key)
        {
            UIManager ui = UIManager.Get();
            if (ui == null)
                return false;

            return AddShoppingListItemSilently(ui, key,
                CreateShoppingListAdditionalData(key));
        }

        private static ShopListItemDataEx CreateShoppingListAdditionalData(
            PurchaseKey key)
        {
            var additionalData = new ShopListItemDataEx();
            additionalData.Reset();
            additionalData.Tire = key.Kind == PurchaseKind.Tire;
            additionalData.Rim = key.Kind == PurchaseKind.Rim;
            additionalData.Size = key.Size;
            additionalData.Width = key.Width;
            additionalData.Profile = key.Profile;
            additionalData.ET = key.ET;

            return additionalData;
        }

        private static PurchaseKey CreateObservedKey(string id, string suffix)
        {
            if (id.StartsWith("tire_", StringComparison.OrdinalIgnoreCase)) {
                int width;
                int profile;
                int size;
                if (TryParseTireSuffix(suffix, out width, out profile, out size))
                    return new PurchaseKey(id, PurchaseKind.Tire, size, width,
                        profile);
            }
            if (id.StartsWith("rim_", StringComparison.OrdinalIgnoreCase)) {
                int size;
                int et;
                if (TryParseRimSuffix(suffix, out size, out et))
                    return new PurchaseKey(id, PurchaseKind.Rim, size, 0, 0, et);
            }
            return new PurchaseKey(id, PurchaseKind.Part);
        }

        private static bool TryParseTireSuffix(string suffix, out int width,
            out int profile, out int size)
        {
            width = 0;
            profile = 0;
            size = 0;
            if (string.IsNullOrEmpty(suffix))
                return false;

            int open = suffix.IndexOf('(');
            int slash = suffix.IndexOf('/', open + 1);
            int r = suffix.IndexOf('R', slash + 1);
            int close = suffix.IndexOf(')', r + 1);
            if (open < 0 || slash <= open || r <= slash)
                return false;
            if (close < 0)
                close = suffix.Length;

            return int.TryParse(suffix.Substring(open + 1,
                    slash - open - 1).Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out width) &&
                int.TryParse(suffix.Substring(slash + 1,
                    r - slash - 1).Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out profile) &&
                int.TryParse(suffix.Substring(r + 1,
                    close - r - 1).Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out size);
        }

        private static bool TryParseRimSuffix(string suffix, out int size,
            out int et)
        {
            size = 0;
            et = 0;
            if (string.IsNullOrEmpty(suffix))
                return false;

            int open = suffix.IndexOf('(');
            int quote = suffix.IndexOf('"', open + 1);
            int colon = suffix.LastIndexOf(':');
            if (open < 0 || quote <= open || colon < 0)
                return false;

            return int.TryParse(suffix.Substring(open + 1,
                    quote - open - 1).Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out size) &&
                int.TryParse(suffix.Substring(colon + 1).Trim(),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out et);
        }

        private static bool IsWheelId(string id)
        {
            return id.StartsWith("rim_", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("tire_", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPurchasablePart(string id)
        {
            if (string.IsNullOrEmpty(id))
                return false;

            bool cached;
            if (PurchasablePartCache.TryGetValue(id, out cached))
                return cached;

            bool purchasable = false;
            try {
                GameInventory inventory = Singleton<GameInventory>.Instance;
                if (inventory != null && inventory.ExistsInPartProperty(id)) {
                    PartProperty property = inventory.GetItemProperty(id);
                    object price = ReadMember(property, "Price");
                    purchasable = property != null && price != null &&
                        Convert.ToSingle(price, CultureInfo.InvariantCulture) > 0f;
                }
            } catch {
            }
            PurchasablePartCache[id] = purchasable;
            return purchasable;
        }

        private static void Increment(Dictionary<PurchaseKey, int> values,
            PurchaseKey key, int amount)
        {
            int count;
            values[key] = values.TryGetValue(key, out count) ? count + amount :
                amount;
        }

        private delegate void ObjectVisitor(object value);

        private static void VisitCollection(object collection,
            ObjectVisitor visitor)
        {
            if (collection == null || visitor == null)
                return;

            IEnumerable enumerable = collection as IEnumerable;
            if (enumerable != null) {
                foreach (object value in enumerable)
                    visitor(value);
                return;
            }

            int count = ToInt(ReadMember(collection, "Count"), -1);
            if (count < 0)
                count = ToInt(ReadMember(collection, "Length"), -1);
            if (count < 0)
                return;

            PropertyInfo indexer = collection.GetType().GetProperty("Item",
                BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.Instance, null, null, new Type[] { typeof(int) },
                null);
            if (indexer == null)
                return;

            for (int index = 0; index < count; index++) {
                try {
                    visitor(indexer.GetValue(collection, new object[] { index }));
                } catch {
                }
            }
        }

        private static object ReadMember(object instance, string name)
        {
            if (instance == null)
                return null;
            Type type = instance.GetType();
            try {
                PropertyInfo property = type.GetProperty(name,
                    BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance);
                if (property != null && property.GetIndexParameters().Length == 0)
                    return property.GetValue(instance, null);
            } catch {
            }
            try {
                FieldInfo field = type.GetField(name,
                    BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance);
                if (field != null)
                    return field.GetValue(instance);
            } catch {
            }
            return null;
        }

        private static bool WriteMember(object instance, string name,
            object value)
        {
            if (instance == null)
                return false;
            Type type = instance.GetType();
            try {
                PropertyInfo property = type.GetProperty(name,
                    BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance);
                if (property != null && property.CanWrite &&
                    property.GetIndexParameters().Length == 0) {
                    property.SetValue(instance, value, null);
                    return true;
                }
            } catch {
            }
            try {
                FieldInfo field = type.GetField(name,
                    BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance);
                if (field != null) {
                    field.SetValue(instance, value);
                    return true;
                }
            } catch {
            }
            return false;
        }

        private static object InvokeNoArgs(object instance, string name)
        {
            if (instance == null)
                return null;
            try {
                MethodInfo method = instance.GetType().GetMethod(name,
                    BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance, null, Type.EmptyTypes, null);
                return method != null ? method.Invoke(instance, null) : null;
            } catch {
                return null;
            }
        }

        private static object InvokeOneArg(object instance, string name,
            object argument)
        {
            if (instance == null)
                return null;
            try {
                MethodInfo[] methods = instance.GetType().GetMethods(
                    BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance);
                for (int index = 0; index < methods.Length; index++) {
                    MethodInfo method = methods[index];
                    if (!string.Equals(method.Name, name,
                            StringComparison.Ordinal))
                        continue;
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length != 1)
                        continue;
                    return method.Invoke(instance, new object[] { argument });
                }
            } catch {
            }
            return null;
        }

        private static int ToRoundedInt(object value)
        {
            try {
                return value == null ? 0 :
                    (int)Math.Round(Convert.ToDouble(value,
                        CultureInfo.InvariantCulture));
            } catch {
                return 0;
            }
        }

        private static int ToInt(object value, int fallback)
        {
            try {
                return value == null ? fallback : Convert.ToInt32(value,
                    CultureInfo.InvariantCulture);
            } catch {
                return fallback;
            }
        }

        private static bool ToBool(object value)
        {
            try {
                return value != null && Convert.ToBoolean(value,
                    CultureInfo.InvariantCulture);
            } catch {
                return false;
            }
        }

        private static string ToText(object value)
        {
            if (value == null)
                return null;
            try {
                return value.ToString();
            } catch {
                return null;
            }
        }

    }

    [HarmonyPatch]
    internal static class SharpEyeNativeExamineHintShowPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(ControlDescription), "Show",
                Type.EmptyTypes);
        }

        private static bool Prefix(ControlDescription __instance)
        {
            return SharpEyeShoppingListFeature
                .ShouldAllowNativeExamineHintShow(__instance);
        }
    }

    [HarmonyPatch]
    internal static class SharpEyePartExaminePatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(PartScript),
                nameof(PartScript.Examine), new Type[] { typeof(bool) });
        }

        private static bool Prefix(PartScript __instance, bool __0)
        {
            return SharpEyeShoppingListFeature.ShouldAllowPartExamine(
                __instance, __0);
        }

    }

    [HarmonyPatch]
    internal static class SharpEyeExamineGarageRaycastPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(Raycast), "ExamineGarage");
        }

        private static bool Prefix(Raycast __instance)
        {
            return SharpEyeShoppingListFeature.CaptureExamineGarageRaycast(
                __instance);
        }

        private static void Postfix(Raycast __instance)
        {
            SharpEyeShoppingListFeature.HandleExamineGarageRaycast(__instance);
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeExamineConditionRaycastPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(Raycast), "ExamineCondition");
        }

        private static bool Prefix(Raycast __instance)
        {
            return SharpEyeShoppingListFeature.CaptureExamineConditionRaycast(
                __instance);
        }

        private static void Postfix(Raycast __instance)
        {
            SharpEyeShoppingListFeature.HandleExamineConditionRaycast(
                __instance);
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeGameModePatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(GameMode), "SetCurrentMode",
                new Type[] { typeof(gameMode) });
        }

        private static bool Prefix(GameMode __instance, gameMode __0)
        {
            return SharpEyeShoppingListFeature.PrepareGameModeChange(
                __instance, __0);
        }

        private static void Postfix(GameMode __instance, gameMode __0)
        {
            SharpEyeShoppingListFeature.HandleGameModeChanged(
                __instance, __0);
        }

    }

    [HarmonyPatch]
    internal static class SharpEyeExpertMountCardPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(GameScript),
                nameof(GameScript.SetPartMouseOver),
                new Type[] { typeof(PartScript) });
            yield return AccessTools.Method(typeof(UIManager),
                nameof(UIManager.UpdatePartInspector),
                new Type[] { typeof(PartScript) });
            yield return AccessTools.Method(typeof(UIManager),
                nameof(UIManager.UpdatePartInspector),
                new Type[] { typeof(PartScript), typeof(bool) });
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(PartScript __0)
        {
            SharpEyeShoppingListFeature.UpdateExpertPartCard(__0);
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeNativeMouseOverPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(GameScript),
                nameof(GameScript.SetIOMouseOver),
                new Type[] { typeof(GameObject), typeof(string),
                    typeof(InteractiveObject) });
        }

        private static bool Prefix(GameObject __0, string __1,
            InteractiveObject __2)
        {
            return SharpEyeShoppingListFeature.
                ShouldAllowNativeMouseOver();
        }

        private static void Postfix(GameObject __0, string __1,
            InteractiveObject __2)
        {
            SharpEyeShoppingListFeature.
                HandleNativeBodyConditionInspector(__0, __1, __2);
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeNativeMouseOverNullPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(GameScript),
                "SetIOMouseOverNull", Type.EmptyTypes);
        }

        private static void Postfix()
        {
            SharpEyeShoppingListFeature.HandleNativeMouseOverCleared();
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeLocalizationPatch
    {
        private static MethodBase TargetMethod()
        {
#if NET6_0_OR_GREATER
            return AccessTools.Method(
                typeof(Il2CppCMS.Extensions.StringExtension), "Localize",
                new Type[] { typeof(string) });
#else
            return AccessTools.Method(
                typeof(CMS.Extensions.StringExtension), "Localize",
                new Type[] { typeof(string) });
#endif
        }

        private static void Postfix(string __0, ref string __result)
        {
            SharpEyeShoppingListFeature.ApplyInspectionSkillDescription(
                __0, ref __result);
        }
    }

    [HarmonyPatch]
    internal static class SharpEyeShopListObserverPatch
    {
        private static MethodBase TargetMethod()
        {
            return SharpEyeShoppingListFeature.FindAddToShopListMethod();
        }

        private static void Postfix(string __0, string __1)
        {
            SharpEyeShoppingListFeature.ObserveShopListAdd(__0, __1);
        }
    }
}
