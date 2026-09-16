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
            private static int proximityLoaderId = -1;
            private static bool proximityReady;
            private static Bounds proximityLocalBounds;
            private static float proximityExitDistance;
            private static Transform proximityRoot;
            private const float ProximityEntryExitDelta = 0.25f;
            private const int ViewportSampleX = 5;
            private const int ViewportSampleY = 4;
            private const int ViewportSampleZ = 5;
            private const int MinimumVisibleViewportSamples = 10;
            private static bool blockBodyDisassemblyUntilMouseOverClear;
            private static bool sharpEyeEntryPending;
            private static bool proximityEntryRangeInitialized;
            private static bool proximityEntryRangeGraceActive;
            private static float proximityEntryExitDistance;

            internal static void PrepareSharpEyeEntry(GameMode mode,
                gameMode requestedMode)
            {
                if (mode == null || !IsInspectionMode(requestedMode) ||
                    !IsInspectionSceneActive())
                    return;

                gameMode currentMode;
                gameMode previousMode;
                try {
                    currentMode = mode.GetCurrentMode();
                    previousMode = mode.GetPreviousMode();
                } catch {
                    return;
                }

                sharpEyeEntryPending = true;
                bool fromBodyDisassembly =
                    currentMode == gameMode.GarageDisassemble ||
                    (IsTransientUiMode(currentMode) &&
                        previousMode == gameMode.GarageDisassemble);

                GameScript game = GameScript.Get();
                if (game != null)
                    InvokeNoArgs(game, "SetIOMouseOverNull");
                if (!fromBodyDisassembly)
                    return;
                if (mode.GetCurrentMode() != gameMode.Garage)
                    mode.SetCurrentMode(gameMode.Garage);
            }

            internal static void OnGameModeChanged(gameMode currentMode)
            {
                if (!IsInspectionSceneActive()) {
                    failSafeExitPending = false;
                    blockBodyDisassemblyUntilMouseOverClear = false;
                    sharpEyeEntryPending = false;
                    return;
                }

                bool wasActive = examineModeSessionActive;
                bool active = IsInspectionMode(currentMode);
                if (active)
                    sharpEyeEntryPending = false;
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
                    CarLoader loader = ResolveInspectionLoader(raycast);
                    if (IsOutsideInspectionRange(loader)) {
                        ExitInspectionMode();
                        return;
                    }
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
                ExitInspectionMode();
            }

            private static void ExitInspectionMode()
            {
                GameMode mode = GameMode.Get();
                if (mode == null) {
                    examineModeSessionActive = false;
                    capturedExamineSystem = null;
                    return;
                }

                GameScript game = GameScript.Get();
                if (game != null)
                    InvokeNoArgs(game, "SetIOMouseOverNull");
                blockBodyDisassemblyUntilMouseOverClear = true;
                if (mode.GetCurrentMode() != gameMode.Garage)
                    mode.SetCurrentMode(gameMode.Garage);
            }

            internal static bool ShouldBlockBodyDisassembly()
            {
                return sharpEyeEntryPending ||
                    blockBodyDisassemblyUntilMouseOverClear;
            }

            internal static bool ShouldAllowNativeMouseOver()
            {
                return !IsInspectionSceneActive() ||
                    (!sharpEyeEntryPending &&
                        !blockBodyDisassemblyUntilMouseOverClear &&
                    (!examineModeSessionActive ||
                            !IsExamineGarageModeActive()));
            }

            internal static void OnNativeMouseOverCleared()
            {
                blockBodyDisassemblyUntilMouseOverClear = false;
            }

            private static bool IsOutsideInspectionRange(CarLoader loader)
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
                if (!proximityEntryRangeInitialized) {
                    proximityEntryRangeInitialized = true;
                    if (distance > proximityExitDistance) {
                        proximityEntryRangeGraceActive = true;
                        proximityEntryExitDistance = distance +
                            ProximityEntryExitDelta;
                    }
                }
                if (proximityEntryRangeGraceActive &&
                    distance <= proximityExitDistance)
                    proximityEntryRangeGraceActive = false;
                float exitDistance = proximityEntryRangeGraceActive ?
                    proximityEntryExitDistance : proximityExitDistance;
                return distance > exitDistance ||
                    IsOutsideInspectionViewport(camera);
            }

            private static bool IsOutsideInspectionViewport(Camera camera)
            {
                Vector3 min = proximityLocalBounds.min;
                Vector3 max = proximityLocalBounds.max;
                int visibleCount = 0;

                for (int x = 0; x < ViewportSampleX; x++) {
                    float tx = (x + 0.5f) / ViewportSampleX;
                    for (int y = 0; y < ViewportSampleY; y++) {
                        float ty = (y + 0.5f) / ViewportSampleY;
                        for (int z = 0; z < ViewportSampleZ; z++) {
                            float tz = (z + 0.5f) / ViewportSampleZ;
                            Vector3 local = new Vector3(
                                Mathf.Lerp(min.x, max.x, tx),
                                Mathf.Lerp(min.y, max.y, ty),
                                Mathf.Lerp(min.z, max.z, tz));
                            Vector3 viewport = camera.WorldToViewportPoint(
                                proximityRoot.TransformPoint(local));
                            if (viewport.z > 0f && viewport.x >= 0f &&
                                viewport.x <= 1f && viewport.y >= 0f &&
                                viewport.y <= 1f &&
                                ++visibleCount >
                                    MinimumVisibleViewportSamples)
                                return false;
                        }
                    }
                }

                return true;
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
                proximityExitDistance = width;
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
                proximityEntryRangeInitialized = false;
                proximityEntryRangeGraceActive = false;
                proximityEntryExitDistance = 0f;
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
