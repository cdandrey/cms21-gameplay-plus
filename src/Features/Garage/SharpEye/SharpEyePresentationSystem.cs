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
                    ShowUnavailableSkill();
                    return;
                }

                if (IsValidUnityObject(hover.System)) {
                    SetMouseOverDescription(GetLocalizedSystemName(
                        hover.System));
                    SetInspectionIndicator(hover.System,
                        targetState.Examined, targetState.Available);
                    return;
                }

                if (hover.IsBody && IsValidUnityObject(hover.Loader)) {
                    SetMouseOverDescription(hover.BodySlot != null &&
                        !string.IsNullOrEmpty(hover.BodySlot.Id) ?
                            GetPartDisplayName(hover.BodySlot.Id) :
                            GetBodyDisplayName());
                    SetInspectionIndicator(IsValidUnityObject(hover.Body) ?
                            (UnityEngine.Object)hover.Body : hover.Loader,
                        targetState.Examined, targetState.Available);
                    return;
                }

                ClearSystemIndicator();
                ClearMouseOverDescription();
            }

            internal static void UpdateFreeView(InspectionHoverState hover,
                InspectionTargetState targetState, int skillLevel)
            {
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
                    SetInspectionIndicator(hover.System,
                        targetState.Examined,
                        System.Math.Max(0, targetState.Available -
                            targetState.Examined));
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
                ClearSystemIndicator(true);
                ClearMouseOverDescription(null, true);
            }
        }
    }
}
