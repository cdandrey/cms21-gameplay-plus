using UnityEngine;

#if NET6_0_OR_GREATER
using Il2Cpp;
#else
using CMS;
#endif

namespace Cms21GameplayPlus
{
    internal static partial class SharpEyeShoppingListFeature
    {
        private static class InspectionInputSystem
        {
            private static InspectionHoverState activeExamineHover;
            private static bool isFirstExamineStep;
            private static bool examineHeld;
            private static bool freeViewActive;
            internal enum SharpEyeView
            {
                Mechanisms,
                Body,
                Interior
            }

            private static SharpEyeView activeView;
            private static float unavailableSkillNoticeUntil;

            internal static bool IsExamineHeld
            {
                get { return examineHeld; }
            }

            internal static bool IsFreeViewActive
            {
                get { return freeViewActive; }
            }

            internal static bool IsBodyViewActive
            {
                get { return activeView != SharpEyeView.Mechanisms; }
            }

            internal static bool IsInteriorViewActive
            {
                get { return activeView == SharpEyeView.Interior; }
            }

            internal static SharpEyeView ActiveView
            {
                get { return activeView; }
            }

            internal static bool IsUnavailableSkillNoticeActive
            {
                get { return Time.unscaledTime < unavailableSkillNoticeUntil; }
            }

            internal static void UpdateFreeViewToggle(int skillLevel)
            {
                if (!Input.GetKeyDown(KeyCode.V))
                    return;

                if (skillLevel <= 0) {
                    freeViewActive = true;
                    unavailableSkillNoticeUntil = Time.unscaledTime + 2f;
                    return;
                }

                unavailableSkillNoticeUntil = 0f;
                freeViewActive = !freeViewActive;
                if (!freeViewActive)
                    activeView = SharpEyeView.Mechanisms;
                examineHeld = false;
                CancelActiveExamineHold();
                ResetShoppingListHoldState();
                SetSharpEyeCursorFill(0f);
                PlaySwitchModeSound();
            }

            internal static void UpdateSharpEyeViewToggle(int skillLevel)
            {
                if (skillLevel <= 0 || !Input.GetKeyDown(KeyCode.Tab))
                    return;
                activeView = activeView == SharpEyeView.Mechanisms ?
                    SharpEyeView.Body :
                    (activeView == SharpEyeView.Body ?
                        SharpEyeView.Interior : SharpEyeView.Mechanisms);
                examineHeld = false;
                CancelActiveExamineHold();
                ResetShoppingListHoldState();
                SetSharpEyeCursorFill(0f);
                PlaySwitchModeSound();
            }

            internal static bool Tick(Raycast raycast,
                InspectionHoverState hover, InspectionTargetState targetState,
                int skillLevel)
            {
                examineHeld = Input.GetMouseButton(0);
                if (skillLevel <= 0) {
                    CancelActiveExamineHold();
                    ResetShoppingListHoldState();
                    return false;
                }

                if (Input.GetKeyDown(KeyCode.T))
                    InspectionUiSystem.ToggleSystemTable();

                CarLoader loader = IsValidUnityObject(hover.Loader) ?
                    hover.Loader : ResolveInspectionLoader(raycast);
                UpdateShoppingListInput(loader, true);
                return UpdateExamineInput(hover, targetState, true);
            }

            internal static bool TickFreeView(InspectionHoverState hover,
                InspectionTargetState targetState, int skillLevel)
            {
                examineHeld = Input.GetMouseButton(0);
                if (skillLevel > 0 && Input.GetKeyDown(KeyCode.T))
                    InspectionUiSystem.ToggleSystemTable();
                UpdateShoppingListInput(hover.Loader, false);
                if (skillLevel <= 0) {
                    CancelActiveExamineHold();
                    return false;
                }
                return UpdateExamineInput(hover, targetState, false);
            }

            internal static void Reset(bool startFreeView = false)
            {
                examineHeld = false;
                freeViewActive = startFreeView;
                activeView = SharpEyeView.Mechanisms;
                unavailableSkillNoticeUntil = 0f;
                CancelActiveExamineHold();
                ResetShoppingListHoldState();
            }

            private static bool UpdateExamineInput(InspectionHoverState hover,
                InspectionTargetState targetState, bool includeMissingParts)
            {
                if (!examineHeld) {
                    CancelActiveExamineHold();
                    return false;
                }
                if (!IsValidUnityObject(activeExamineHover.Current)) {
                    if (!IsValidUnityObject(hover.Current))
                        return false;
                    activeExamineHover = hover;
                    isFirstExamineStep = true;
                }

                InspectionTargetState heldState =
                    activeExamineHover.Current == hover.Current ? targetState :
                    (includeMissingParts ?
                        InspectionProcessSystem.GetTargetState(
                            activeExamineHover, GetInspectionSkillLevel()) :
                        InspectionProcessSystem.GetFreeViewTargetState(
                            activeExamineHover, GetInspectionSkillLevel()));
                if (!heldState.CanExamine) {
                    InspectionProcessSystem.CancelExamineHold(
                        activeExamineHover);
                    return false;
                }

                bool examined = InspectionProcessSystem.UpdateExamineHold(
                    activeExamineHover, includeMissingParts,
                    isFirstExamineStep);
                if (examined)
                    isFirstExamineStep = false;
                return examined;
            }

            private static void CancelActiveExamineHold()
            {
                if (IsValidUnityObject(activeExamineHover.Current))
                    InspectionProcessSystem.CancelExamineHold(
                        activeExamineHover);
                activeExamineHover = new InspectionHoverState();
                isFirstExamineStep = false;
            }

            private static void UpdateShoppingListInput(CarLoader loader,
                bool includeMissingParts)
            {
                if (examineHeld) {
                    ResetShoppingListHoldState();
                    return;
                }

                bool addAllHeld = Input.GetKey(KeyCode.Space);
                bool addProblematicHeld = !addAllHeld &&
                    (Input.GetKey(KeyCode.LeftAlt) ||
                        Input.GetKey(KeyCode.RightAlt));
                if (!addAllHeld) {
                    inspectionAllAddHoldProgress = 0f;
                    inspectionAllAddTriggered = false;
                }
                if (!addProblematicHeld) {
                    inspectionProblematicAddHoldProgress = 0f;
                    inspectionProblematicAddTriggered = false;
                }
                if (!addAllHeld && !addProblematicHeld)
                    return;

                if (!IsValidUnityObject(loader) ||
                    !InspectionProcessSystem.HasVehicleProgress(loader)) {
                    ResetShoppingListHoldState();
                    return;
                }

                if (addAllHeld) {
                    if (inspectionAllAddTriggered)
                        return;
                    inspectionAllAddHoldProgress += Time.deltaTime;
                    if (inspectionAllAddHoldProgress <
                        GetSharpEyeShoppingListHoldSeconds())
                        return;
                    inspectionAllAddHoldProgress = 0f;
                    inspectionAllAddTriggered = true;
                    QueueExaminedShoppingList(loader, false,
                        includeMissingParts);
                    return;
                }

                if (inspectionProblematicAddTriggered)
                    return;
                inspectionProblematicAddHoldProgress += Time.deltaTime;
                if (inspectionProblematicAddHoldProgress <
                    GetSharpEyeShoppingListHoldSeconds())
                    return;
                inspectionProblematicAddHoldProgress = 0f;
                inspectionProblematicAddTriggered = true;
                QueueExaminedShoppingList(loader, true,
                    includeMissingParts);
            }
        }
    }
}
