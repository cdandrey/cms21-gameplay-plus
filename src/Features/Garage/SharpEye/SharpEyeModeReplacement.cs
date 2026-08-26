using System;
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
        private static class NativeInspectionModeReplacement
        {
            private static int lastTickFrame = -1;
            private static bool failSafeExitPending;
            private static bool hasReturnMode;
            private static gameMode returnMode;
            private static int proximityLoaderId = -1;
            private static bool proximityReady;
            private static Bounds proximityLocalBounds;
            private static float proximityExitDistance;
            private static Transform proximityRoot;

            internal static void OnGameModeChanged(gameMode currentMode)
            {
                if (!IsInspectionSceneActive()) {
                    failSafeExitPending = false;
                    return;
                }

                bool wasActive = examineModeSessionActive;
                bool active = IsInspectionMode(currentMode);
                if (!active && !IsTransientUiMode(currentMode)) {
                    returnMode = currentMode;
                    hasReturnMode = true;
                }
                examineModeSessionActive = active;
                indicatorDirty = true;

                try {
                    if (!wasActive && examineModeSessionActive) {
                        BeginSession();
                        return;
                    }
                    if (wasActive && !examineModeSessionActive)
                        EndSession();
                } catch {
                    failSafeExitPending = examineModeSessionActive;
                    if (!failSafeExitPending)
                        examineModeSessionActive = false;
                    capturedExamineSystem = null;
                }
            }

            internal static bool ShouldRunNativeRaycast(Raycast raycast)
            {
                capturedExamineSystem = null;
                if (!IsInspectionSceneActive() || !examineModeSessionActive ||
                    !IsExamineGarageModeActive() || raycast == null)
                    return true;

                return false;
            }

            internal static void Tick(Raycast raycast)
            {
                try {
                    if (failSafeExitPending) {
                        CompleteFailSafeExit();
                        return;
                    }
                    if (!IsInspectionSceneActive() ||
                        !examineModeSessionActive ||
                        !IsExamineGarageModeActive()) {
                        lastTickFrame = -1;
                        return;
                    }
                    if (lastTickFrame == Time.frameCount)
                        return;
                    lastTickFrame = Time.frameCount;

                    int skillLevel = GetInspectionSkillLevel();
                    InspectionVisualSystem.EnsureInitialized(raycast,
                        skillLevel);
                    if (!InspectionVisualSystem.IsActive) {
                        capturedExamineSystem = null;
                        InspectionInputSystem.Reset();
                        InspectionVisualSystem.ClearHover();
                        InspectionUiSystem.Tick(new InspectionHoverState(),
                            new InspectionTargetState(), skillLevel);
                        InspectionPresentationSystem.Clear();
                        return;
                    }
                    if (TryExitForViewOrDistance(
                            InspectionVisualSystem.Loader))
                        return;

                    InspectionHoverState hover = InspectionHoverSystem.Resolve(
                        raycast, skillLevel);
                    capturedExamineSystem = hover.System;
                    InspectionTargetState targetState =
                        InspectionProcessSystem.GetTargetState(hover,
                            skillLevel);
                    if (InspectionInputSystem.Tick(raycast, hover, targetState,
                            skillLevel)) {
                        targetState = InspectionProcessSystem.GetTargetState(
                            hover, skillLevel);
                        InspectionVisualSystem.SyncInspectionState();
                        InspectionVisualSystem.ClearHover();
                    }
                    InspectionVisualSystem.ApplyHover(hover, targetState,
                        skillLevel);
                    InspectionPresentationSystem.Update(hover, targetState,
                        skillLevel);
                    InspectionUiSystem.Tick(hover, targetState, skillLevel);
                } catch {
                    if (failSafeExitPending) {
                        failSafeExitPending = false;
                        examineModeSessionActive = false;
                        capturedExamineSystem = null;
                        return;
                    }
                    RequestFailSafeExit();
                }
            }

            private static void RequestFailSafeExit()
            {
                failSafeExitPending = true;
                capturedExamineSystem = null;
                lastTickFrame = -1;
            }

            private static void CompleteFailSafeExit()
            {
                failSafeExitPending = false;
                GameMode mode = GameMode.Get();
                gameMode target;
                if (!TryGetExitTarget(mode, out target)) {
                    examineModeSessionActive = false;
                    capturedExamineSystem = null;
                    return;
                }
                mode.SetCurrentMode(target);
            }

            internal static bool ShouldAllowNativeMouseOver()
            {
                return !IsInspectionSceneActive() ||
                    !examineModeSessionActive || !IsExamineGarageModeActive();
            }

            private static bool TryExitForViewOrDistance(CarLoader loader)
            {
                if (!IsValidUnityObject(loader) || !EnsureProximity(loader) ||
                    !IsValidUnityObject(proximityRoot))
                    return false;

                Camera camera = IsValidUnityObject(bodySelectionCamera) ?
                    bodySelectionCamera : Camera.main;
                if (!IsValidUnityObject(camera) ||
                    !IsValidUnityObject(camera.transform))
                    return false;
                bodySelectionCamera = camera;

                Vector3 position = proximityRoot.InverseTransformPoint(
                    camera.transform.position);
                Vector3 nearest = proximityLocalBounds.ClosestPoint(position);
                float dx = position.x - nearest.x;
                float dz = position.z - nearest.z;
                float distance = Mathf.Sqrt(dx * dx + dz * dz);
                bool visible = IsProximityBoundsVisible(camera, position);
                if (visible && distance <= proximityExitDistance)
                    return false;

                GameMode mode = GameMode.Get();
                gameMode target;
                if (!TryGetExitTarget(mode, out target))
                    return false;

                mode.SetCurrentMode(target);
                return true;
            }

            private static bool IsProximityBoundsVisible(Camera camera,
                Vector3 cameraLocalPosition)
            {
                if (!IsValidUnityObject(camera) ||
                    !IsValidUnityObject(proximityRoot))
                    return true;
                if (proximityLocalBounds.Contains(cameraLocalPosition))
                    return true;

                Vector3 min = proximityLocalBounds.min;
                Vector3 max = proximityLocalBounds.max;
                Vector3 center = proximityLocalBounds.center;
                const float margin = 0.03f;
                for (int x = 0; x < 3; x++) {
                    float localX = x == 0 ? min.x :
                        (x == 1 ? center.x : max.x);
                    for (int y = 0; y < 3; y++) {
                        float localY = y == 0 ? min.y :
                            (y == 1 ? center.y : max.y);
                        for (int z = 0; z < 3; z++) {
                            float localZ = z == 0 ? min.z :
                                (z == 1 ? center.z : max.z);
                            Vector3 world = proximityRoot.TransformPoint(
                                new Vector3(localX, localY, localZ));
                            Vector3 viewport = camera.WorldToViewportPoint(world);
                            if (viewport.z <= camera.nearClipPlane)
                                continue;
                            if (viewport.x >= -margin &&
                                viewport.x <= 1f + margin &&
                                viewport.y >= -margin &&
                                viewport.y <= 1f + margin)
                                return true;
                        }
                    }
                }
                return false;
            }

            private static bool TryGetExitTarget(GameMode mode,
                out gameMode target)
            {
                target = default(gameMode);
                if (mode == null)
                    return false;
                if (hasReturnMode) {
                    target = returnMode;
                    return true;
                }
                target = mode.GetPreviousMode();
                return !IsInspectionMode(target) &&
                    !IsTransientUiMode(target);
            }

            private static bool EnsureProximity(CarLoader loader)
            {
                int loaderId;
                if (!TryGetInstanceId(loader, out loaderId))
                    return false;
                if (proximityReady && proximityLoaderId == loaderId)
                    return true;

                ResetProximity();
                Transform root;
                try {
                    root = loader.GetRootTransform();
                } catch {
                    root = loader.transform;
                }
                if (!IsValidUnityObject(root))
                    return false;

                Bounds localBounds = new Bounds();
                bool hasBounds = false;
                var surfaces = GetBodySelectionSurfaces(loader);
                for (int index = 0; index < surfaces.Count; index++) {
                    BodySelectionSurface surface = surfaces[index];
                    if (surface == null ||
                        !IsValidUnityObject(surface.Collider))
                        continue;
                    EncapsulateLocalBounds(root, surface.Collider.bounds,
                        ref localBounds, ref hasBounds);
                }
                if (!hasBounds) {
                    Renderer[] renderers =
                        root.GetComponentsInChildren<Renderer>(true);
                    for (int index = 0; index < renderers.Length; index++) {
                        Renderer renderer = renderers[index];
                        if (IsValidUnityObject(renderer))
                            EncapsulateLocalBounds(root, renderer.bounds,
                                ref localBounds, ref hasBounds);
                    }
                }
                if (!hasBounds)
                    return false;

                float width = Mathf.Min(Mathf.Abs(localBounds.size.x),
                    Mathf.Abs(localBounds.size.z));
                if (width <= 0.01f)
                    return false;

                proximityLoaderId = loaderId;
                proximityRoot = root;
                proximityLocalBounds = localBounds;
                proximityExitDistance = width * 0.75f;
                proximityReady = true;
                return true;
            }

            private static void EncapsulateLocalBounds(Transform root,
                Bounds worldBounds, ref Bounds localBounds, ref bool hasBounds)
            {
                Vector3 min = worldBounds.min;
                Vector3 max = worldBounds.max;
                for (int x = 0; x < 2; x++) {
                    for (int y = 0; y < 2; y++) {
                        for (int z = 0; z < 2; z++) {
                            Vector3 world = new Vector3(x == 0 ? min.x : max.x,
                                y == 0 ? min.y : max.y,
                                z == 0 ? min.z : max.z);
                            Vector3 local = root.InverseTransformPoint(world);
                            if (!hasBounds) {
                                localBounds = new Bounds(local, Vector3.zero);
                                hasBounds = true;
                            } else {
                                localBounds.Encapsulate(local);
                            }
                        }
                    }
                }
            }

            private static bool IsTransientUiMode(gameMode mode)
            {
                return string.Equals(mode.ToString(), "UI",
                    System.StringComparison.OrdinalIgnoreCase);
            }

            private static void ResetProximity()
            {
                proximityLoaderId = -1;
                proximityReady = false;
                proximityLocalBounds = new Bounds();
                proximityExitDistance = 0f;
                proximityRoot = null;
            }

            private static void BeginSession()
            {
                failSafeExitPending = false;
                lastTickFrame = -1;
                ResetProximity();
                InspectionInputSystem.Reset();
                InspectionVisualSystem.Exit();
                BodyPartsCache.Clear();
                BodyHighlightTargetsCache.Clear();
                BodySelectionSurfacesCache.Clear();
                InspectionSystemsCache.Clear();
                SystemPartsCache.Clear();
                SystemWheelPartsCache.Clear();
                bodySelectionCamera = null;
                if (inspectionResetHintSource == null)
                    inspectionResetHintSourceSearchAttempted = false;
                cachedInspectionSkillLevel = -1;
                cachedInspectionSkillId = null;
                inspectionSystemListDirty = true;
                ResetInspectionVehicleProgressCache();
                HideNativeExamineHint();
                InspectionUiSystem.OnEnter();
                InspectionPresentationSystem.Clear();
                int skillLevel = GetInspectionSkillLevel();
                InspectionVisualSystem.ClearHover();
            }

            private static void EndSession()
            {
                lastTickFrame = -1;
                ResetProximity();
                InspectionInputSystem.Reset();
                InspectionVisualSystem.Exit();
                InspectionUiSystem.OnExit();
                DestroySharpEyeCursorTimer();
                InspectionPresentationSystem.Clear();
            }
        }
    }
}
