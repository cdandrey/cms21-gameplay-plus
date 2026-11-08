#if NET6_0_OR_GREATER
using Il2Cpp;
#else
using CMS;
#endif

namespace Cms21GameplayPlus
{
    internal static partial class SharpEyeShoppingListFeature
    {
        private struct InspectionTargetState
        {
            internal int Examined;
            internal int Available;
            internal int Full;
            internal bool Completed;

            internal bool CanExamine
            {
                get { return Available > 0 && !Completed; }
            }

            internal bool HasProgress
            {
                get { return Examined > 0; }
            }
        }

        private static class InspectionProcessSystem
        {
            internal static InspectionTargetState GetTargetState(
                InspectionHoverState hover, int skillLevel)
            {
                InspectionTargetState result = new InspectionTargetState();
                if (skillLevel <= 0 ||
                    !IsValidUnityObject(hover.Current))
                    return result;

                if (IsValidUnityObject(hover.System)) {
                    GetInspectionGroupAvailableProgress(hover.System,
                        skillLevel, out result.Examined, out result.Available,
                        out result.Full);
                    result.Completed = result.Available > 0 &&
                        result.Examined >= result.Available;
                    return result;
                }

                if (!hover.IsBody || !IsValidUnityObject(hover.Loader))
                    return result;
                BodyPassState bodyState = GetBodyPassState(hover.Loader);
                if (bodyState == null || bodyState.Total <= 0)
                    return result;
                if (InspectionInputSystem.IsBodyViewActive) {
                    GetBodyGroupProgress(hover.Loader,
                        InspectionInputSystem.IsInteriorViewActive,
                        out result.Examined, out result.Available);
                    result.Full = result.Available;
                } else {
                    result.Available = bodyState.Total;
                    result.Full = bodyState.Total;
                    result.Examined = System.Math.Min(result.Available,
                        bodyState.ExaminedSlots.Count);
                }
                result.Completed = result.Available > 0 &&
                    result.Examined >= result.Available;
                return result;
            }

            internal static InspectionTargetState GetFreeViewTargetState(
                InspectionHoverState hover, int skillLevel)
            {
                InspectionTargetState result = new InspectionTargetState();
                if (skillLevel <= 0 ||
                    !IsValidUnityObject(hover.Current))
                    return result;

                if (IsValidUnityObject(hover.System)) {
                    GetInspectionGroupPresentProgress(hover.System,
                        skillLevel, out result.Examined, out result.Available,
                        out result.Full);
                    result.Completed = result.Available > 0 &&
                        result.Examined >= result.Available;
                    return result;
                }

                return result;
            }

            internal static bool UpdateExamineHold(InspectionHoverState hover,
                bool includeMissingParts, bool isFirstStep)
            {
                if (hover.IsBody && IsValidUnityObject(hover.Loader))
                    return includeMissingParts && UpdateBodyHold(hover.Loader,
                        isFirstStep ? hover.BodySlot : null, true);
                if (!IsValidUnityObject(hover.System))
                    return false;
                SystemPassState state = GetSystemPassState(hover.System);
                return state != null && UpdateManualCustomHold(
                    hover.System, state,
                    isFirstStep ? hover.Part : null, includeMissingParts);
            }

            internal static void CancelExamineHold(InspectionHoverState hover)
            {
                if (hover.IsBody && IsValidUnityObject(hover.Loader)) {
                    ResetBodyHold(GetBodyPassState(hover.Loader));
                    return;
                }
                if (IsValidUnityObject(hover.System))
                    ResetManualCustomHold(GetSystemPassState(hover.System));
            }

            internal static bool HasVehicleProgress(CarLoader loader)
            {
                return IsValidUnityObject(loader) &&
                    HasVehicleInspectionProgress(loader);
            }

        }
    }
}
