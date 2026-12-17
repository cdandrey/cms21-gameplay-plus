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
                GetBodyProgress(hover.Loader,
                    InspectionInputSystem.IsBodyViewActive ?
                        (bool?)InspectionInputSystem.IsInteriorViewActive : null,
                    out result.Examined, out result.Available);
                result.Full = result.Available;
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
                return UpdateManualCustomHold(hover.System,
                    isFirstStep ? hover.Part : null, includeMissingParts);
            }

            internal static void CancelExamineHold()
            {
                ResetExaminationHold();
            }

            internal static bool HasVehicleProgress(CarLoader loader)
            {
                return IsValidUnityObject(loader) &&
                    HasVehicleInspectionProgress(loader);
            }

        }
    }
}
