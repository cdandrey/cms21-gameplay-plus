using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnhollowerBaseLib;

#if NET6_0_OR_GREATER
using Il2Cpp;
using Il2CppCMS.UI;
using Il2CppCMS.UI.Windows;
#else
using CMS;
using CMS.UI;
using CMS.UI.Windows;
#endif

namespace Cms21GameplayPlus
{
    internal static class RepairStationTablesFeature
    {
        private const string PartRepairAction = "#repairTableParts";

        private static string hoverAction;
        private static string hoverTitleKey;

        internal static GameObject ActiveStationObject { get; private set; }

        internal static bool HandleMouseOver(GameObject target,
            ref string action)
        {
            hoverAction = null;
            hoverTitleKey = null;
            if (string.Equals(action, PartRepairAction, StringComparison.Ordinal) ||
                string.Equals(action, "#repairTableBody", StringComparison.Ordinal))
                RepairabilityManager.SetActiveRepairStation(RepairStation.Default);
            if (!RepairabilityManager.RepairStationRoutingActive ||
                !GlobalState.IsGarageSceneActive || target == null)
                return true;

            switch (target.name) {
                case "Engine_Room_Workbench_3":
                    return ActivateStation(target, RepairStation.Chassis,
                        "LOC_RepairStationChassis", false, ref action);
                case "Engine_Room_Workbench_4":
                    return ActivateStation(target, RepairStation.Engine,
                        "LOC_RepairStationEngine", false, ref action);
                case "Sheet_Metal_Bender":
                    if (!ActivateStation(target, RepairStation.Glass,
                            "LOC_RepairStationGlass", false, ref action))
                        return false;
                    RepairStationSoundFeature.PreloadGlassSound();
                    break;
                case "English_wheel":
                    if (!ActivateStation(target, RepairStation.Interior,
                            "LOC_RepairStationInterior", true, ref action))
                        return false;
                    RepairStationSoundFeature.PreloadInteriorSound();
                    break;
                case "Engine_Room_Workbench_1":
                    return ActivateStation(target, RepairStation.Electrical,
                        "LOC_RepairStationElectrical", false, ref action);
                case "Brake_Lathe":
                    ActiveStationObject = target;
                    SetHoverTitle("LOC_RepairStationLathe", action);
                    break;
                case "Engine_Room_Workbench_2":
                    return ActivateStation(target, RepairStation.Powertrain,
                        "LOC_RepairStationPowertrain", false, ref action);
                case "Engine_Room_Big_Table":
                    return ActivateStation(target, RepairStation.Default,
                        "LOC_RepairStationBody", false, ref action);
            }
            return true;
        }

        internal static void ClearMouseOver()
        {
            hoverAction = null;
            hoverTitleKey = null;
        }

        internal static void ApplyHoverTitle(string key, ref string value)
        {
            if (hoverTitleKey != null &&
                string.Equals(key, hoverAction, StringComparison.Ordinal))
                value = ModLocalization.Get(hoverTitleKey);
        }

        private static bool ActivateStation(GameObject target,
            RepairStation station, string titleKey, bool usePartRepair,
            ref string action)
        {
            if (usePartRepair)
                action = PartRepairAction;
            ActiveStationObject = target;
            RepairabilityManager.SetActiveRepairStation(station);
            SetHoverTitle(titleKey, action);
            return true;
        }

        private static void SetHoverTitle(string titleKey, string action)
        {
            hoverAction = action;
            hoverTitleKey = titleKey;
        }
    }

    internal static class RepairStationSoundFeature
    {
        private const string InteriorSoundPath =
            @"Mods\CMS21GameplayPlus\RepairSounds\RS_SewingMachineRepair.wav";
        private const string GlassSoundPath =
            @"Mods\CMS21GameplayPlus\RepairSounds\RS_GlassRepair.wav";
        private const string RepairAmbientSfx = "RepairAmbient";

        private static AudioClip interiorClip;
        private static AudioClip glassClip;
        private static int soundAttempt;
        private static GameObject primaryLoopSource;
        private static GameObject secondaryLoopSource;
        private static GameObject finishSource;
        private static RepairStation activeSoundStation = RepairStation.Default;
        private static bool backgroundSoundActive;

        internal static void PreloadInteriorSound()
        {
            if (interiorClip != null || !File.Exists(InteriorSoundPath))
                return;

            interiorClip = LoadPcm16Wav(InteriorSoundPath,
                "RS_SewingMachineRepair");
        }

        internal static void PreloadGlassSound()
        {
            if (glassClip != null || !File.Exists(GlassSoundPath))
                return;

            glassClip = LoadPcm16Wav(GlassSoundPath, "RS_GlassRepair");
        }

        internal static void StartRepairSound()
        {
            RepairStation station = RepairabilityManager.ActiveRepairStation;
            if (!HasCustomSound(station))
                return;

            if (IsBackgroundStation(station)) {
                EnsureBackgroundSound(station);
                return;
            }

            ++soundAttempt;
            StopSoundSources();
            activeSoundStation = station;

            SoundManager soundManager = SoundManager.Get();
            GameObject stationObject =
                RepairStationTablesFeature.ActiveStationObject;
            if (station == RepairStation.Powertrain && soundManager != null &&
                stationObject != null) {
                primaryLoopSource = CreateSoundSource(stationObject,
                    "RS_PowertrainRotor");
                soundManager.PlayLoopSFX(primaryLoopSource,
                    "RotorTuningTool", 1f, 8f);
            }
        }

        internal static void FinishRepairSound()
        {
            if (activeSoundStation == RepairStation.Powertrain)
                FinishPowertrainSound();
        }

        internal static void CancelRepairSound()
        {
            if (activeSoundStation != RepairStation.Powertrain)
                return;

            ++soundAttempt;
            StopSoundSources();
            activeSoundStation = RepairStation.Default;
        }

        internal static bool AllowDefaultRepairSound(object[] args)
        {
            RepairStation station = RepairabilityManager.ActiveRepairStation;
            if (!HasCustomSound(station))
                return true;

            for (int index = 0; index < args.Length; ++index) {
                string sfx = args[index] as string;
                if (!string.Equals(sfx, RepairAmbientSfx,
                        StringComparison.Ordinal))
                    continue;

                if (IsBackgroundStation(station))
                    EnsureBackgroundSound(station);
                return false;
            }
            return true;
        }

        internal static void RepairWindowHidden(bool hidden)
        {
            if (!hidden)
                return;

            ++soundAttempt;
            StopSoundSources();
            activeSoundStation = RepairStation.Default;
        }

        private static bool HasCustomSound(RepairStation station)
        {
            return station == RepairStation.Engine ||
                station == RepairStation.Glass ||
                station == RepairStation.Interior ||
                station == RepairStation.Electrical ||
                station == RepairStation.Powertrain;
        }

        private static bool IsBackgroundStation(RepairStation station)
        {
            return station == RepairStation.Engine ||
                station == RepairStation.Glass ||
                station == RepairStation.Interior ||
                station == RepairStation.Electrical;
        }

        private static void EnsureBackgroundSound(RepairStation station)
        {
            if (backgroundSoundActive && activeSoundStation == station)
                return;

            ++soundAttempt;
            StopSoundSources();
            activeSoundStation = station;

            GameObject stationObject =
                RepairStationTablesFeature.ActiveStationObject;
            SoundManager soundManager = SoundManager.Get();
            if (stationObject == null || soundManager == null)
                return;

            backgroundSoundActive = true;
            int attempt = soundAttempt;
            switch (station) {
                case RepairStation.Engine:
                    MelonLoader.MelonCoroutines.Start(
                        PlayEngineBackground(attempt, stationObject));
                    break;
                case RepairStation.Glass:
                    PreloadGlassSound();
                    if (glassClip == null) {
                        backgroundSoundActive = false;
                        return;
                    }
                    primaryLoopSource = CreateSoundSource(stationObject,
                        "RS_GlassBackground");
                    AudioSource glassSource =
                        primaryLoopSource.GetComponent<AudioSource>();
                    glassSource.clip = glassClip;
                    glassSource.loop = true;
                    glassSource.spatialBlend = 1f;
                    glassSource.minDistance = 1f;
                    glassSource.maxDistance = 8f;
                    glassSource.Play();
                    break;
                case RepairStation.Interior:
                    PreloadInteriorSound();
                    if (interiorClip == null) {
                        backgroundSoundActive = false;
                        return;
                    }
                    primaryLoopSource = CreateSoundSource(stationObject,
                        "RS_InteriorBackground");
                    AudioSource interiorSource =
                        primaryLoopSource.GetComponent<AudioSource>();
                    interiorSource.clip = interiorClip;
                    interiorSource.spatialBlend = 1f;
                    interiorSource.minDistance = 1f;
                    interiorSource.maxDistance = 8f;
                    MelonLoader.MelonCoroutines.Start(
                        PlayInteriorBackground(attempt, interiorSource));
                    break;
                case RepairStation.Electrical:
                    primaryLoopSource = CreateSoundSource(stationObject,
                        "RS_ElectricalMultimeter");
                    secondaryLoopSource = CreateSoundSource(stationObject,
                        "RS_ElectricalObd");
                    soundManager.PlayLoopSFX(primaryLoopSource,
                        "ToolMultimeter", 2f, 5.5f);
                    soundManager.PlayLoopSFX(secondaryLoopSource,
                        "ToolObd", 1f, 2f);
                    break;
            }
        }

        private static IEnumerator PlayEngineBackground(int attempt,
            GameObject station)
        {
            while (attempt == soundAttempt && backgroundSoundActive) {
                SoundManager soundManager = SoundManager.Get();
                if (soundManager == null || station == null)
                    yield break;

                primaryLoopSource = CreateSoundSource(station,
                    "RS_EngineRatchet");
                soundManager.PlayLoopSFX(primaryLoopSource, "Ratchet",
                    0.4f, 2.763f);
                yield return new WaitForSecondsRealtime(2.2f);
                if (attempt != soundAttempt)
                    yield break;
                StopLoopSource(ref primaryLoopSource);

                secondaryLoopSource = CreateSoundSource(station,
                    "RS_EngineRotor");
                soundManager.PlayLoopSFX(secondaryLoopSource,
                    "RotorTuningTool", 1f, 8f);
                yield return new WaitForSecondsRealtime(2.55f);
                if (attempt != soundAttempt)
                    yield break;
                StopLoopSource(ref secondaryLoopSource);
                yield return new WaitForSecondsRealtime(1f);
            }
        }

        private static IEnumerator PlayInteriorBackground(int attempt,
            AudioSource source)
        {
            while (attempt == soundAttempt && backgroundSoundActive &&
                source != null) {
                source.Play();
                yield return new WaitForSecondsRealtime(interiorClip.length);
                if (attempt != soundAttempt)
                    yield break;
                source.Stop();
                yield return new WaitForSecondsRealtime(2f);
            }
        }

        private static void FinishPowertrainSound()
        {
            GameObject station = RepairStationTablesFeature.ActiveStationObject;
            StopLoopSources();
            SoundManager soundManager = SoundManager.Get();
            if (station == null || soundManager == null)
                return;

            finishSource = CreateSoundSource(station, "RS_PowertrainFinish");
            soundManager.PlayLoopSFX(finishSource, "SpringClamp", 1f, 8f);
            int attempt = soundAttempt;
            MelonLoader.MelonCoroutines.Start(
                StopPowertrainFinishAfterDelay(attempt));
        }

        private static IEnumerator StopPowertrainFinishAfterDelay(int attempt)
        {
            yield return new WaitForSecondsRealtime(5f);
            if (attempt == soundAttempt)
                StopFinishSource();
        }

        private static GameObject CreateSoundSource(GameObject station,
            string name)
        {
            GameObject source = new GameObject(name);
            source.transform.SetParent(station.transform, false);
            source.AddComponent<AudioSource>();
            return source;
        }

        private static void StopSoundSources()
        {
            backgroundSoundActive = false;
            StopLoopSources();
            StopFinishSource();
        }

        private static void StopLoopSources()
        {
            StopLoopSource(ref primaryLoopSource);
            StopLoopSource(ref secondaryLoopSource);
        }

        private static void StopLoopSource(ref GameObject source)
        {
            if (source == null)
                return;

            SoundManager soundManager = SoundManager.Get();
            if (soundManager != null && soundManager.IsLooping(source))
                soundManager.StopLoopSFX(source, false);
            DestroySoundSource(ref source);
        }

        private static void StopFinishSource()
        {
            StopLoopSource(ref finishSource);
        }

        private static void DestroySoundSource(ref GameObject source)
        {
            if (source == null)
                return;
            UnityEngine.Object.Destroy(source);
            source = null;
        }

        private static AudioClip LoadPcm16Wav(string path, string clipName)
        {
            using (FileStream stream = File.OpenRead(path))
            using (BinaryReader reader = new BinaryReader(stream)) {
                if (ReadFourCc(reader) != "RIFF")
                    return null;
                reader.ReadInt32();
                if (ReadFourCc(reader) != "WAVE")
                    return null;

                int channels = 0;
                int sampleRate = 0;
                int bitsPerSample = 0;
                byte[] data = null;
                while (stream.Position + 8 <= stream.Length) {
                    string chunk = ReadFourCc(reader);
                    int size = reader.ReadInt32();
                    long next = stream.Position + size + (size & 1);
                    if (chunk == "fmt ") {
                        int format = reader.ReadInt16();
                        channels = reader.ReadInt16();
                        sampleRate = reader.ReadInt32();
                        reader.ReadInt32();
                        reader.ReadInt16();
                        bitsPerSample = reader.ReadInt16();
                        if (format != 1)
                            return null;
                    } else if (chunk == "data") {
                        data = reader.ReadBytes(size);
                    }
                    stream.Position = Math.Min(next, stream.Length);
                }

                if (data == null || channels <= 0 || sampleRate <= 0 ||
                    bitsPerSample != 16)
                    return null;

                int sampleCount = data.Length / 2;
                var samples = new Il2CppStructArray<float>(sampleCount);
                for (int index = 0; index < sampleCount; ++index)
                    samples[index] = BitConverter.ToInt16(data,
                        index * 2) / 32768f;

                AudioClip clip = AudioClip.Create(clipName,
                    sampleCount / channels, channels, sampleRate, false);
                clip.SetData(samples, 0);
                return clip;
            }
        }

        private static string ReadFourCc(BinaryReader reader)
        {
            return new string(reader.ReadChars(4));
        }
    }

    [HarmonyPatch(typeof(GameScript), "SetIOMouseOverNull")]
    internal static class RepairStationTablesMouseOverNullPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            RepairStationTablesFeature.ClearMouseOver();
        }
    }

    [HarmonyPatch]
    internal static class RepairStationTablesLocalizationPatch
    {
        private static MethodBase TargetMethod()
        {
#if NET6_0_OR_GREATER
            return AccessTools.Method(
                typeof(Il2CppCMS.Extensions.StringExtension), "Localize",
                new Type[] { typeof(string) });
#else
            return AccessTools.Method(
                typeof(CMS.Extensions.StringExtension), "Localize",
                new Type[] { typeof(string) });
#endif
        }

        [HarmonyPostfix]
        private static void Postfix(string __0, ref string __result)
        {
            RepairStationTablesFeature.ApplyHoverTitle(__0, ref __result);
        }
    }

    [HarmonyPatch(typeof(GameScript), "SetIOMouseOver")]
    internal static class RepairStationTablesMouseOverPatch
    {
        private static readonly MethodInfo ClearMouseOverMethod = AccessTools.Method(
            typeof(GameScript), "SetIOMouseOverNull", Type.EmptyTypes);

        [HarmonyPrefix]
        private static bool Prefix(GameScript __instance, UnityEngine.GameObject __0, ref string __1)
        {
            if (!RepairStationTablesFeature.HandleMouseOver(__0, ref __1)) {
                ClearMouseOverMethod.Invoke(__instance, null);
                MinigameBypassFeature.RememberRepairAction(null);
                return false;
            }
            MinigameBypassFeature.RememberRepairAction(__1);
            return true;
        }
    }

    [HarmonyPatch(typeof(RepairPartWindow), "StartMiniGame")]
    internal static class RepairStationTablesRepairStartPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(RepairPartWindow __instance, out bool __state)
        {
            __state = true;
            if (RepairabilityManager.RepairStationRoutingActive) {
                var entry = __instance.choosePartDownWindow.GetCurrentItem(out int index);
                Item item = entry != null && entry.BaseItem != null
                    ? entry.BaseItem.TryCast<Item>() : null;
                __state = RepairabilityManager.CanRepairAtStation(item,
                    RepairabilityManager.ActiveRepairStation);
            }
            if (__state)
                RepairStationSoundFeature.StartRepairSound();
            return __state;
        }

        [HarmonyPostfix]
        private static void Postfix(RepairPartWindow __instance, bool __state)
        {
            if (__state)
                PartRepairMinigameBypass.StartMiniGamePostfix(__instance);
        }
    }

    [HarmonyPatch(typeof(RepairPartWindow), "ProcessGameResult")]
    internal static class RepairStationTablesRepairSoundStopPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            RepairStationSoundFeature.FinishRepairSound();
        }
    }

    [HarmonyPatch(typeof(RepairPartWindow), "CancelMiniGameAction")]
    internal static class RepairStationTablesRepairSoundCancelPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            RepairStationSoundFeature.CancelRepairSound();
        }
    }

    [HarmonyPatch]
    internal static class RepairStationTablesDefaultSoundPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(SoundManager), "PlaySFX",
                new Type[] { typeof(string) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlaySFXOnGamepad", new Type[] { typeof(string) });
            yield return AccessTools.Method(typeof(SoundManager), "PlaySFX",
                new Type[] { typeof(string), typeof(UnityEngine.Vector3) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlaySFXCopyProperties", new Type[] { typeof(string),
                    typeof(UnityEngine.Vector3) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlaySFXOneShot", new Type[] { typeof(string) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlaySFXOneShot", new Type[] { typeof(string),
                    typeof(float) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlayOneShotRandom", new Type[] { typeof(int) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlayRandom", new Type[] { typeof(int) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlayRandom", new Type[] { typeof(int),
                    typeof(UnityEngine.Vector3) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlayRandomOnGamepad", new Type[] { typeof(int) });
            yield return AccessTools.Method(typeof(SoundManager),
                "PlayLoopSFX", new Type[] { typeof(UnityEngine.GameObject),
                    typeof(string), typeof(float), typeof(float) });
        }

        [HarmonyPrefix]
        private static bool Prefix(object[] __args)
        {
            return RepairStationSoundFeature.AllowDefaultRepairSound(__args);
        }
    }

    [HarmonyPatch(typeof(RepairPartWindow), "Hide")]
    internal static class RepairStationTablesRepairWindowHidePatch
    {
        [HarmonyPostfix]
        private static void Postfix(bool __result)
        {
            RepairStationSoundFeature.RepairWindowHidden(__result);
        }
    }
}
