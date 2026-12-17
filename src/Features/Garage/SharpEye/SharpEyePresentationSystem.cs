#if NET6_0_OR_GREATER
using Il2Cpp;
#else
using CMS;
#endif

namespace Cms21GameplayPlus
{
    internal static partial class SharpEyeShoppingListFeature
    {
        private static class InspectionPresentationSystem
        {
            internal static void Update(InspectionHoverState hover,
                InspectionTargetState targetState, int skillLevel)
            {
                if (skillLevel <= 0) {
                    HideNativeBodyConditionInspector();
                    ShowUnavailableSkill();
                    return;
                }

                if (IsValidUnityObject(hover.System)) {
                    HideNativeBodyConditionInspector();
                    SetMouseOverDescription(GetLocalizedSystemName(
                        hover.System));
                    SetInspectionIndicator(hover.System,
                        targetState.Examined, targetState.Available);
                    return;
                }

                if (hover.IsBody && IsValidUnityObject(hover.Loader)) {
                    BodyPartSlot slot = hover.BodySlot;
                    if (slot == null && IsValidUnityObject(hover.Body))
                        slot = GetBodySlotForTarget(hover.Loader, hover.Body);
                    if (slot != null && !IsBodyPartUnmounted(slot))
                        ShowNativeBodyConditionInspector(hover.Loader, slot, false);
                    else
                        HideNativeBodyConditionInspector();
                    SetMouseOverDescription(hover.BodySlot != null &&
                        !string.IsNullOrEmpty(hover.BodySlot.Id) ?
                            GetPartDisplayName(hover.BodySlot.Id) :
                            GetBodyDisplayName());
                    SetInspectionIndicator(IsValidUnityObject(hover.Body) ?
                            (UnityEngine.Object)hover.Body : hover.Loader,
                        targetState.Examined, targetState.Available);
                    return;
                }

                HideNativeBodyConditionInspector();
                ClearSystemIndicator();
                ClearMouseOverDescription();
            }

            internal static void UpdateFreeView(InspectionHoverState hover,
                InspectionTargetState targetState, int skillLevel)
            {
                HideNativeBodyConditionInspector();
                if (!IsValidUnityObject(hover.Current)) {
                    ClearSystemIndicator();
                    ClearMouseOverDescription();
                    return;
                }
                if (skillLevel <= 0 || targetState.Available <= 0) {
                    ClearSystemIndicator();
                    if (InspectionInputSystem.IsExamineHeld)
                        ShowUnavailableSkill();
                    else
                        ClearMouseOverDescription();
                    return;
                }
                if (IsValidUnityObject(hover.System)) {
                    SetMouseOverDescription(GetLocalizedSystemName(
                        hover.System));
                    SetInspectionIndicator(hover.System, skillLevel);
                    return;
                }
                ClearSystemIndicator();
                ClearMouseOverDescription();
            }

            internal static void ShowUnavailableSkill()
            {
                ClearSystemIndicator();
                SetMouseOverDescription(GetInspectionHintLabel(
                    "LOC_SharpEyeInspectionUnavailableSkill"), true);
            }

            internal static void Clear()
            {
                HideNativeBodyConditionInspector();
                ClearSystemIndicator(true);
                ClearMouseOverDescription(null, true);
            }
        }
    }
}
