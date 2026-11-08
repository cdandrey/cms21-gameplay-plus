#if NET6_0_OR_GREATER
using Il2Cpp;
#else
using CMS;
#endif

namespace Cms21GameplayPlus
{
    internal static partial class SharpEyeShoppingListFeature
    {
        private static class InspectionUiSystem
        {
            internal static void Tick(InspectionHoverState hover,
                InspectionTargetState targetState, int skillLevel)
            {
                if (!inspectionSystemsOverlayActive || skillLevel <= 0) {
                    RestoreInspectionFooterAfterHold();
                    HideInspectionActionHints();
                    HideInspectionShowSystemsHint();
                    HideInspectionFreeViewHint();
                    HideInspectionBodyViewHint();
                    if (inspectionSystemListVisible ||
                        inspectionSystemListPanel != null)
                        DestroyInspectionSystemList();
                    DestroyInspectionVehicleTitle();
                    return;
                }

                bool examining = InspectionInputSystem.IsExamineHeld &&
                    IsValidUnityObject(hover.Current) &&
                    targetState.CanExamine;
                if (examining)
                    SuppressInspectionFooterForHold();
                else
                    RestoreInspectionFooterAfterHold();

                CarLoader loader = IsValidUnityObject(hover.Loader) ?
                    hover.Loader : InspectionVisualSystem.Loader;
                if (!IsValidUnityObject(loader))
                    loader = null;
                UpdateInspectionVehicleTitleUi(loader, skillLevel);
                UpdateInspectionSystemListUi(loader);
                UpdateInspectionResetHints(loader,
                    IsValidUnityObject(hover.Current) &&
                        targetState.CanExamine,
                    examining, false);
            }

            internal static void TickFreeView(CarLoader loader,
                int skillLevel, bool canExamine)
            {
                bool examining = InspectionInputSystem.IsExamineHeld &&
                    canExamine;
                if (examining)
                    SuppressInspectionFooterForHold();
                else
                    RestoreInspectionFooterAfterHold();
                HideInspectionBodyViewHint();
                if (skillLevel > 0)
                    UpdateInspectionSystemListUi(loader);
                else
                    DestroyInspectionSystemList();
                UpdateInspectionVehicleTitleUi(
                    IsValidUnityObject(loader) ? loader : null,
                    skillLevel);
                UpdateInspectionResetHints(
                    IsValidUnityObject(loader) ? loader : null,
                    canExamine, examining, true);
            }

            internal static void ToggleSystemTable()
            {
                if (GetInspectionSkillLevel() <= 0)
                    return;
                if (inspectionSystemListVisible)
                    DestroyInspectionSystemList();
                else {
                    inspectionSystemListVisible = true;
                    inspectionSystemListDirty = true;
                }
                ShowInspectionSystemsHint();
            }

            internal static void OnEnter()
            {
                RestoreInspectionFooterAfterHold();
                CaptureInspectionResetHintSource();
                EnsureInspectionResetHintSource();
            }

            internal static void OnExit()
            {
                RestoreInspectionFooterAfterHold();
                HideInspectionFooterForModeExit();
                HideInspectionResetHints();
                DestroyInspectionSystemList();
                DestroyInspectionVehicleTitle();
            }
        }
    }
}
