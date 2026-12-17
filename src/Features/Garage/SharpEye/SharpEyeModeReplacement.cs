using System.Collections.Generic;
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
            private sealed class WheelBoltMaterialSnapshot
            {
                internal Renderer Renderer;
                internal Material[] Materials;
                internal Color?[,] Colors;
                internal MaterialPropertyBlock Block;
                internal MaterialPropertyBlock[] MaterialBlocks;
            }

            private static readonly List<WheelBoltMaterialSnapshot>
                wheelMaterialSnapshots = new List<WheelBoltMaterialSnapshot>();
            private static readonly HashSet<int> wheelMaterialSnapshotIds =
                new HashSet<int>();
            private static readonly string[] wheelMaterialColorProperties = {
                "_Color", "_BaseColor", "_UnlitColor", "_SolidColor"
            };
            private static bool failSafeExitPending;
            private static int proximityLoaderId = -1;
            private static bool proximityReady;
            private static Bounds proximityLocalBounds;
            private static float proximityExitDistance;
            private static Transform proximityRoot;
            private const float ProximityEntryExitDelta = 0.25f;
            private static readonly Plane[] proximityFrustumPlanes =
                new Plane[6];
            private static bool blockBodyDisassemblyUntilMouseOverClear;
            private static bool sharpEyeEntryPending;
            private static bool proximityEntryRangeInitialized;
            private static bool proximityEntryRangeGraceActive;
            private static float proximityEntryExitDistance;
            private static PartScript freeViewPartInspectorPart;
            private static Highlighter freeViewPartHighlighter;
            private static readonly System.Reflection.MethodInfo
                freeViewHighlighterOnMethod =
                    ResolveFreeViewHighlighterMethod("On",
                        new[] { typeof(Color) });
            private static readonly System.Reflection.MethodInfo
                freeViewHighlighterOffMethod =
                    ResolveFreeViewHighlighterMethod("Off",
                        System.Type.EmptyTypes);
            private static readonly object[] freeViewHighlighterOnArguments =
                { Color.yellow };
            private static GameObject freeViewPartInspectorTemplate;
            private static System.Type freeViewPartInspectorType;
            private static System.IntPtr freeViewPartInspectorClass;
            private static Vector2 freeViewPartInspectorAnchorMin;
            private static Vector2 freeViewPartInspectorAnchorMax;
            private static Vector3 freeViewPartInspectorAnchoredPosition;
            private static Vector2 freeViewPartInspectorSizeDelta;
            private static Vector2 freeViewPartInspectorPivot;
            private static Vector3 freeViewPartInspectorScale;
            private static Quaternion freeViewPartInspectorRotation;
            private static int freeViewPartInspectorReadyFrame = -1;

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
                CarLoader entryLoader = GetHoveredCarLoader(null);
                if (IsValidUnityObject(entryLoader)) {
                    if (!examineModeSessionActive) {
                        inspectionResetLoader = entryLoader;
                        CaptureWheelMaterialSnapshots(entryLoader);
                    }
                    CaptureFreeViewEntryPartVisuals(entryLoader);
                }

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
                if (IsInspectionSceneActive())
                    CaptureFreeViewPartInspectorTemplate();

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
                } catch (Exception exception) {
                    ModLogger.Log("[GP-SHARPEYE] Mode transition failed: " + exception,
                        Types.LoggingLevels.Warning);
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

                    if (GlobalState.IsGarageSceneActive)
                        CaptureFreeViewPartInspectorTemplate();

                    int skillLevel = GetInspectionSkillLevel();
                    CarLoader loader = ResolveInspectionLoader(raycast);
                    if (IsOutsideInspectionRange(loader)) {
                        ExitInspectionMode();
                        return;
                    }

                    InspectionInputSystem.UpdateFreeViewToggle(skillLevel);
                    if (InspectionInputSystem.IsFreeViewActive) {
                        if (IsValidUnityObject(loader) && inspectionResetLoader != loader) {
                            NativeInspectionModeReplacement.CaptureWheelMaterialSnapshots(loader);
                            inspectionResetLoader = loader;
                        }
                        capturedExamineSystem = null;
                        InspectionVisualSystem.Exit();
                        PartScript freeViewPart = ResolveFreeViewPart(raycast,
                            loader);
                        InspectionHoverState freeViewHover =
                            InspectionHoverSystem.ResolveFreeView(loader,
                                freeViewPart);
                        InspectionTargetState freeViewTargetState =
                            InspectionProcessSystem.GetFreeViewTargetState(
                                freeViewHover, skillLevel);
                        if (InspectionInputSystem.TickFreeView(freeViewHover,
                                freeViewTargetState, skillLevel)) {
                            freeViewTargetState = InspectionProcessSystem.
                                GetFreeViewTargetState(freeViewHover, skillLevel);
                        }
                        InspectionUiSystem.TickFreeView(loader, skillLevel,
                            freeViewTargetState.CanExamine);
                        UpdateFreeViewPartInspector(freeViewPart);
                        InspectionPresentationSystem.UpdateFreeView(
                            freeViewHover, freeViewTargetState, skillLevel);
                        if (InspectionInputSystem.
                                IsUnavailableSkillNoticeActive)
                            InspectionPresentationSystem.ShowUnavailableSkill();
                        return;
                    }

                    ClearFreeViewPartInspector();
                    InspectionInputSystem.UpdateSharpEyeViewToggle(skillLevel);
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
                } catch (Exception exception) {
                    ModLogger.Log("[GP-SHARPEYE] Inspection update failed: " + exception,
                        Types.LoggingLevels.Warning);
                    if (failSafeExitPending) {
                        failSafeExitPending = false;
                        examineModeSessionActive = false;
                        capturedExamineSystem = null;
                        return;
                    }
                    RequestFailSafeExit();
                }
            }

            private static void UpdateFreeViewPartInspector(PartScript part)
            {
                if (part == freeViewPartInspectorPart) {
                    if (IsValidUnityObject(part)) {
                        GameScript game = GameScript.Get();
                        SetFreeViewPartMouseOver(part, true);
                        if (game != null)
                            SetFreeViewMouseOver(game, part);
                        ShowFreeViewPartInspector(part);
                    }
                    return;
                }

                ClearFreeViewPartInspector();
                if (!IsValidUnityObject(part))
                    return;

                freeViewPartInspectorPart = part;
                try {
                    GameScript game = GameScript.Get();
                    SetFreeViewPartMouseOver(part, true);
                    if (game != null)
                        SetFreeViewMouseOver(game, part);
                    ShowFreeViewPartInspector(part);
                } catch {
                    ClearFreeViewPartInspector();
                }
            }

            private static void ShowFreeViewPartInspector(PartScript part)
            {
                try {
                    UIManager ui = UIManager.Get();
                    if (ui == null)
                        return;
                    object inspector = EnsureFreeViewPartInspector(ui);
                    if (inspector == null ||
                        Time.frameCount < freeViewPartInspectorReadyFrame)
                        return;
                    ui.UpdatePartInspector(part);
                    InvokeNoArgs(inspector, "Show");
                } catch {
                }
            }

            private static void CaptureFreeViewPartInspectorTemplate()
            {
                if (!IsInspectionSceneActive() ||
                    IsValidUnityObject(freeViewPartInspectorTemplate))
                    return;

                try {
                    UIManager ui = UIManager.Get();
                    object inspector = ui != null ?
                        ReadMember(ui, "PartInspector") : null;
                    Component component = inspector as Component;
                    UnhollowerBaseLib.Il2CppObjectBase nativeInspector =
                        inspector as UnhollowerBaseLib.Il2CppObjectBase;
                    if (!IsValidUnityObject(component) ||
                        nativeInspector == null)
                        return;

                    GameObject source = component.gameObject;
                    RectTransform sourceRect =
                        source.GetComponent<RectTransform>();
                    if (!IsValidUnityObject(source) ||
                        !IsValidUnityObject(sourceRect))
                        return;

                    GameObject template = GameObject.Instantiate(source);
                    if (!IsValidUnityObject(template))
                        return;
                    template.name =
                        "CMS21GameplayPlus_PartInspectorTemplate";
                    template.SetActive(false);
                    template.transform.SetParent(null, false);
                    UnityEngine.Object.DontDestroyOnLoad(template);

                    freeViewPartInspectorType = inspector.GetType();
                    freeViewPartInspectorClass = UnhollowerBaseLib.IL2CPP.
                        il2cpp_object_get_class(nativeInspector.Pointer);
                    freeViewPartInspectorAnchorMin = sourceRect.anchorMin;
                    freeViewPartInspectorAnchorMax = sourceRect.anchorMax;
                    freeViewPartInspectorAnchoredPosition =
                        sourceRect.anchoredPosition3D;
                    freeViewPartInspectorSizeDelta = sourceRect.sizeDelta;
                    freeViewPartInspectorPivot = sourceRect.pivot;
                    freeViewPartInspectorScale = sourceRect.localScale;
                    freeViewPartInspectorRotation = sourceRect.localRotation;
                    freeViewPartInspectorTemplate = template;
                } catch {
                }
            }

            internal static object GetBodyCardInspectorTemplate()
            {
                CaptureFreeViewPartInspectorTemplate();
                if (!IsValidUnityObject(freeViewPartInspectorTemplate))
                    return null;
                return CreateFreeViewPartInspectorWrapper(freeViewPartInspectorTemplate);
            }

            internal static object EnsureFreeViewPartInspector(UIManager ui)
            {
                object inspector = ReadMember(ui, "PartInspector");
                UnityEngine.Object inspectorObject =
                    inspector as UnityEngine.Object;
                if (IsValidUnityObject(inspectorObject)) {
                    if (GlobalState.IsGarageSceneActive)
                        CaptureFreeViewPartInspectorTemplate();
                    return inspector;
                }

                if (!IsValidUnityObject(freeViewPartInspectorTemplate) ||
                    freeViewPartInspectorType == null ||
                    freeViewPartInspectorClass == System.IntPtr.Zero)
                    return null;

                Component infoWindow = ReadMember(ui, "InfoWindow") as Component;
                Transform parent = IsValidUnityObject(infoWindow) ?
                    infoWindow.transform.parent : null;
                if (!IsValidUnityObject(parent))
                    return null;

                GameObject clone = null;
                try {
                    clone = GameObject.Instantiate(
                        freeViewPartInspectorTemplate, parent);
                    if (!IsValidUnityObject(clone))
                        return null;
                    clone.name = "PartInspector";
                    ApplyFreeViewPartInspectorLayout(clone);

                    inspector = CreateFreeViewPartInspectorWrapper(clone);
                    if (inspector == null ||
                        !WriteMember(ui, "PartInspector", inspector)) {
                        UnityEngine.Object.Destroy(clone);
                        return null;
                    }
                    clone.SetActive(true);
                    freeViewPartInspectorReadyFrame = Time.frameCount + 1;
                    return inspector;
                } catch {
                    if (IsValidUnityObject(clone))
                        UnityEngine.Object.Destroy(clone);
                    return null;
                }
            }

            internal static void ApplyFreeViewPartInspectorLayout(
                GameObject gameObject)
            {
                RectTransform rect = gameObject.GetComponent<RectTransform>();
                if (!IsValidUnityObject(rect))
                    return;
                rect.anchorMin = freeViewPartInspectorAnchorMin;
                rect.anchorMax = freeViewPartInspectorAnchorMax;
                rect.anchoredPosition3D =
                    freeViewPartInspectorAnchoredPosition;
                rect.sizeDelta = freeViewPartInspectorSizeDelta;
                rect.pivot = freeViewPartInspectorPivot;
                rect.localScale = freeViewPartInspectorScale;
                rect.localRotation = freeViewPartInspectorRotation;
                rect.SetAsLastSibling();
            }

            private static object CreateFreeViewPartInspectorWrapper(
                GameObject root)
            {
                try {
                    UnhollowerBaseLib.Il2CppReferenceArray<UnityEngine.Object>
                        components = Resources.FindObjectsOfTypeAll(
                            UnhollowerRuntimeLib.Il2CppType.Of<Component>());
                    if (components == null)
                        return null;

                    for (int index = 0; index < components.Length; index++) {
                        UnityEngine.Object raw = components[index];
                        Component component = raw != null ?
                            raw.TryCast<Component>() : null;
                        if (!IsValidUnityObject(component) ||
                            component.gameObject != root)
                            continue;

                        UnhollowerBaseLib.Il2CppObjectBase nativeComponent =
                            component as UnhollowerBaseLib.Il2CppObjectBase;
                        if (nativeComponent == null ||
                            UnhollowerBaseLib.IL2CPP.il2cpp_object_get_class(
                                nativeComponent.Pointer) !=
                                    freeViewPartInspectorClass)
                            continue;

                        return System.Activator.CreateInstance(
                            freeViewPartInspectorType,
                            new object[] { nativeComponent.Pointer });
                    }
                } catch {
                }
                return null;
            }

            internal static void CaptureWheelMaterialSnapshots(CarLoader loader)
            {
                try {
                    foreach (string name in WheelHandleMemberNames) {
                        GameObject handle = GetWheelHandle(loader, name);
                        if (!IsValidUnityObject(handle))
                            continue;
                        foreach (Renderer renderer in
                            handle.GetComponentsInChildren<Renderer>(true)) {
                            int id;
                            if (!TryGetInstanceId(renderer, out id) ||
                                !renderer.name.StartsWith("srubaDoFelg_", StringComparison.OrdinalIgnoreCase) ||
                                wheelMaterialSnapshotIds.Contains(id))
                                continue;
                            Material[] materials = renderer.sharedMaterials;
                            var snapshot = new WheelBoltMaterialSnapshot {
                                Renderer = renderer,
                                Materials = materials,
                                Colors = new Color?[materials.Length, wheelMaterialColorProperties.Length],
                                Block = new MaterialPropertyBlock(),
                                MaterialBlocks = new MaterialPropertyBlock[materials.Length]
                            };
                            renderer.GetPropertyBlock(snapshot.Block);
                            for (int index = 0; index < materials.Length; index++) {
                                Material material = materials[index];
                                var block = new MaterialPropertyBlock();
                                renderer.GetPropertyBlock(block, index);
                                snapshot.MaterialBlocks[index] = block;
                                if (!IsValidUnityObject(material))
                                    continue;
                                for (int property = 0; property < wheelMaterialColorProperties.Length; property++) {
                                    string nameOfProperty = wheelMaterialColorProperties[property];
                                    if (material.HasProperty(nameOfProperty))
                                        snapshot.Colors[index, property] = material.GetColor(nameOfProperty);
                                }
                            }
                            wheelMaterialSnapshots.Add(snapshot);
                            wheelMaterialSnapshotIds.Add(id);
                        }
                    }
                } catch (Exception exception) {
                    ModLogger.Log("[GP-SHARPEYE] Wheel bolt capture failed: " + exception,
                        Types.LoggingLevels.Warning);
                }
            }

            internal static void RestoreWheelMaterialSnapshots()
            {
                for (int snapshotIndex = wheelMaterialSnapshots.Count - 1;
                    snapshotIndex >= 0; snapshotIndex--) {
                    WheelBoltMaterialSnapshot snapshot = wheelMaterialSnapshots[snapshotIndex];
                    if (!IsValidUnityObject(snapshot.Renderer))
                        continue;
                    try {
                        snapshot.Renderer.sharedMaterials = snapshot.Materials;
                        snapshot.Renderer.SetPropertyBlock(snapshot.Block);
                        for (int index = 0; index < snapshot.Materials.Length; index++) {
                            snapshot.Renderer.SetPropertyBlock(snapshot.MaterialBlocks[index], index);
                            Material material = snapshot.Materials[index];
                            if (!IsValidUnityObject(material))
                                continue;
                            for (int property = 0; property < wheelMaterialColorProperties.Length; property++) {
                                Color? color = snapshot.Colors[index, property];
                                string nameOfProperty = wheelMaterialColorProperties[property];
                                if (color.HasValue && material.HasProperty(nameOfProperty) &&
                                    material.GetColor(nameOfProperty) != color.Value)
                                    material.SetColor(nameOfProperty, color.Value);
                            }
                        }
                    } catch (Exception exception) {
                        ModLogger.Log("[GP-SHARPEYE] Wheel bolt restore failed: " + exception,
                            Types.LoggingLevels.Warning);
                    }
                }
                wheelMaterialSnapshots.Clear();
                wheelMaterialSnapshotIds.Clear();
            }

            private static void CaptureFreeViewEntryPartVisuals(
                CarLoader loader)
            {
                PartScript[] parts;
                try {
                    Transform root = loader.GetRootTransform();
                    if (!IsValidUnityObject(root))
                        return;
                    parts = root.GetComponentsInChildren<PartScript>(true);
                } catch {
                    return;
                }

                for (int index = 0; index < parts.Length; index++) {
                    PartScript part = parts[index];
                    if (!IsValidUnityObject(part) || IsUnmountedPart(part))
                        continue;
                    int partId;
                    if (TryGetInstanceId(part, out partId))
                        CaptureInspectionSystemsOverlayPartState(
                            part, partId);
                }
            }

            private static PartScript ResolveFreeViewPart(Raycast raycast,
                CarLoader loader)
            {
                if (raycast == null || !IsValidUnityObject(loader))
                    return null;

                Camera camera = IsValidUnityObject(bodySelectionCamera) ?
                    bodySelectionCamera : Camera.main;
                if (!IsValidUnityObject(camera))
                    return null;
                bodySelectionCamera = camera;

                Transform root;
                try {
                    root = loader.GetRootTransform();
                } catch {
                    root = loader.transform;
                }
                if (!IsValidUnityObject(root))
                    return null;

                Ray ray = camera.ScreenPointToRay(Input.mousePosition);
                RaycastHit[] hits = Physics.RaycastAll(ray,
                    InspectionPointerRayDistance, ~0);
                PartScript result = null;
                float nearestDistance = float.MaxValue;
                for (int index = 0; index < hits.Length; index++) {
                    RaycastHit hit = hits[index];
                    Transform hitTransform = hit.transform;
                    if (!IsValidUnityObject(hitTransform) ||
                        (hitTransform != root && !hitTransform.IsChildOf(root)))
                        continue;

                    PartScript direct =
                        hitTransform.GetComponent<PartScript>();
                    PartScript part = IsValidUnityObject(direct) ? direct :
                        hitTransform.GetComponentInParent<PartScript>();
                    if (!IsValidUnityObject(part))
                        continue;

                    bool unmounted = IsUnmountedPart(part);
                    if (unmounted || hit.distance >= nearestDistance)
                        continue;

                    result = part;
                    nearestDistance = hit.distance;
                }
                return result;
            }

            private static void ClearFreeViewPartInspector()
            {
                if (IsValidUnityObject(freeViewPartHighlighter))
                    SetFreeViewHighlighter(freeViewPartHighlighter, false);
                freeViewPartHighlighter = null;

                PartScript part = freeViewPartInspectorPart;
                freeViewPartInspectorPart = null;
                if (IsValidUnityObject(part)) {
                    try {
                        part.SetMouseOver(false);
                    } catch {
                    }
                }
                GameScript game = GameScript.Get();
                if (game != null)
                    game.SetPartMouseOver(null);
                UIManager ui = UIManager.Get();
                if (ui != null)
                    InvokeNoArgs(ReadMember(ui, "PartInspector"), "Hide");
            }

            private static void SetFreeViewMouseOver(GameScript game,
                PartScript part)
            {
                game.SetPartMouseOver(part);
                if (!IsValidUnityObject(freeViewPartHighlighter)) {
                    Highlighter highlighter =
                        part.GetComponent<Highlighter>();
                    freeViewPartHighlighter =
                        IsValidUnityObject(highlighter) ? highlighter : null;
                }
                if (IsValidUnityObject(freeViewPartHighlighter))
                    SetFreeViewHighlighter(freeViewPartHighlighter, true);
            }

            private static System.Reflection.MethodInfo
                ResolveFreeViewHighlighterMethod(string name,
                    System.Type[] parameterTypes)
            {
                return typeof(Highlighter).GetMethod(name,
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance,
                    null, parameterTypes, null);
            }

            internal static void SetFreeViewHighlighter(Highlighter highlighter,
                bool enabled)
            {
                try {
                    System.Reflection.MethodInfo method = enabled ?
                        freeViewHighlighterOnMethod :
                        freeViewHighlighterOffMethod;
                    if (method == null)
                        return;
                    method.Invoke(highlighter, enabled ?
                        freeViewHighlighterOnArguments : null);
                } catch {
                }
            }

            private static void SetFreeViewPartMouseOver(PartScript part,
                bool mouseOver)
            {
                part.SetMouseOver(mouseOver);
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

                blockBodyDisassemblyUntilMouseOverClear = true;
                GameScript game = GameScript.Get();
                if (game != null)
                    InvokeNoArgs(game, "SetIOMouseOverNull");
                else
                    blockBodyDisassemblyUntilMouseOverClear = false;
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
                bool outsideDistance = distance > exitDistance;
                bool outsideViewport = IsOutsideInspectionViewport(camera);
                return outsideDistance || outsideViewport;
            }

            private static bool IsOutsideInspectionViewport(Camera camera)
            {
                Vector3 toCar = proximityRoot.TransformPoint(
                    proximityLocalBounds.center) - camera.transform.position;
                toCar.y = 0f;
                Vector3 forward = camera.transform.forward;
                forward.y = 0f;
                if (toCar.sqrMagnitude > 0.01f &&
                    forward.sqrMagnitude > 0.01f &&
                    Vector3.Dot(forward.normalized, toCar.normalized) < -0.5f)
                    return true;

                Vector3 min = proximityLocalBounds.min;
                Vector3 max = proximityLocalBounds.max;
                Bounds worldBounds = new Bounds();
                bool hasBounds = false;

                for (int x = 0; x < 2; x++) {
                    for (int y = 0; y < 2; y++) {
                        for (int z = 0; z < 2; z++) {
                            Vector3 world = proximityRoot.TransformPoint(
                                new Vector3(x == 0 ? min.x : max.x,
                                    y == 0 ? min.y : max.y,
                                    z == 0 ? min.z : max.z));
                            if (!hasBounds) {
                                worldBounds = new Bounds(world, Vector3.zero);
                                hasBounds = true;
                            } else {
                                worldBounds.Encapsulate(world);
                            }
                        }
                    }
                }

                GeometryUtility.CalculateFrustumPlanes(camera,
                    proximityFrustumPlanes);
                return !GeometryUtility.TestPlanesAABB(proximityFrustumPlanes,
                    worldBounds);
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
                ClearFreeViewPartInspector();
                failSafeExitPending = false;
                lastTickFrame = -1;
                ResetProximity();
                InspectionInputSystem.Reset(true);
                InspectionVisualSystem.Exit();
                BodyPartsCache.Clear();
                BodyHighlightTargetsCache.Clear();
                BodySelectionSurfacesCache.Clear();
                InspectionSystemsCache.Clear();
                SystemPartsCache.Clear();
                SystemWheelPartsCache.Clear();
                SystemSpecificationPartIdsCache.Clear();
                LoaderPartInstanceIds.Clear();
                bodySelectionCamera = null;
                if (inspectionResetHintSource == null)
                    inspectionResetHintSourceSearchAttempted = false;
                cachedInspectionSkillLevel = -1;
                inspectionSystemListDirty = true;
                ResetInspectionVehicleProgressCache();
                HideNativeExamineHint();
                InspectionUiSystem.OnEnter();
                InspectionPresentationSystem.Clear();
                InspectionVisualSystem.ClearHover();
            }

            private static void EndSession()
            {
                SaveInspectionUserData();
                ClearFreeViewPartInspector();
                lastTickFrame = -1;
                ResetProximity();
                InspectionInputSystem.Reset();
                InspectionVisualSystem.Exit();
                RestoreWheelMaterialSnapshots();
                inspectionResetLoader = null;
                InspectionUiSystem.OnExit();
                DestroySharpEyeCursorTimer();
                InspectionPresentationSystem.Clear();
            }
        }
    }

}
