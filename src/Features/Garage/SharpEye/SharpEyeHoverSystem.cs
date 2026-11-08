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
        private struct InspectionHoverState
        {
            internal CarLoader Loader;
            internal InteractiveObject System;
            internal InteractiveObject Body;
            internal BodyPartSlot BodySlot;
            internal PartScript Part;

            internal UnityEngine.Object Current
            {
                get {
                    if (IsValidUnityObject(System))
                        return System;
                    if (IsValidUnityObject(Body))
                        return Body;
                    return BodySlot != null && IsValidUnityObject(Loader) ?
                        Loader : null;
                }
            }

            internal bool IsBody
            {
                get { return BodySlot != null || Body != null; }
            }
        }

        private static class InspectionHoverSystem
        {
            internal static InspectionHoverState Resolve(Raycast raycast,
                int skillLevel)
            {
                InspectionHoverState state = new InspectionHoverState();
                state.Loader = InspectionVisualSystem.Loader;
                if (!inspectionSystemsOverlayActive || skillLevel <= 0 ||
                    !IsValidUnityObject(state.Loader)) {
                    state.Loader = null;
                    return state;
                }

                Vector3 mousePosition = Input.mousePosition;
                if (InspectionInputSystem.IsBodyViewActive) {
                    InteractiveObject body;
                    BodyPartSlot bodySlot;
                    if (TryGetBodySelectionHit(raycast, state.Loader,
                            mousePosition, out body, out bodySlot)) {
                        state.Body = body;
                        state.BodySlot = bodySlot;
                    }
                    return state;
                }

                Transform hitTransform =
                    GetInspectionOverlayPointerHitTransform(mousePosition);
                InteractiveObject system =
                    ResolveInspectionSystemsOverlayPartSystem(hitTransform);
                if (IsValidUnityObject(system)) {
                    int examined;
                    int available;
                    int full;
                    GetInspectionGroupAvailableProgress(system, skillLevel,
                        out examined, out available, out full);
                    if (available > 0 && UsesSharpEyeInspection(system)) {
                        state.System = system;
                        if (IsValidUnityObject(hitTransform)) {
                            try {
                                state.Part = hitTransform.
                                    GetComponentInParent<PartScript>();
                            } catch {
                            }
                        }
                        return state;
                    }
                }

                return state;
            }

            internal static InspectionHoverState ResolveFreeView(
                CarLoader loader, PartScript part)
            {
                InspectionHoverState state = new InspectionHoverState();
                state.Loader = loader;
                if (!IsValidUnityObject(loader) || !IsValidUnityObject(part))
                    return state;

                state.System = FindInspectionSystemForPart(loader, part);
                state.Part = part;
                return state;
            }
        }
    }
}
