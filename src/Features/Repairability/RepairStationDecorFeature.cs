using System;
using System.Collections;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;

#if NET6_0_OR_GREATER
using Il2Cpp;
using Il2CppCMS;
using Il2CppInterop.Runtime;
#else
using CMS;
using UnhollowerRuntimeLib;
#endif

namespace Cms21GameplayPlus
{
    internal static class RepairStationDecorFeature
    {
        private const float StationCheckInterval = 1f;
        private static int garageGeneration;

        internal static void OnSceneInitialized(string sceneName)
        {
            if (sceneName != "garage")
                return;

            ++garageGeneration;
            if (RepairabilityManager.RepairStationRoutingActive)
                MelonCoroutines.Start(PlaceDecorWhenReady(garageGeneration));
        }

        private static IEnumerator PlaceDecorWhenReady(int generation)
        {
            yield return new WaitForSecondsRealtime(3f);
            var placed = new Dictionary<RepairStation, GameObject>();
            while (generation == garageGeneration && GlobalState.IsGarageSceneActive &&
                RepairabilityManager.RepairStationRoutingActive) {
                if (RepairSkillsFeature.TryGetCurrentRepairCapability(out int level, out int skills)) {
                    int equipment = RepairabilityManager.GetAvailableEquipmentMask();
                    TryPlaceStation(RepairStation.Powertrain, "!Garage/EngineRoom/Engine_Room_Workbench_2",
                        PlacePowertrainWorkbenchDecor, level, skills, equipment, placed);
                    TryPlaceStation(RepairStation.Default, "Engine_Room_Big_Table",
                        PlaceBodyWorkbenchDecor, level, skills, equipment, placed);
                    TryPlaceStation(RepairStation.Chassis, "!Garage/EngineRoom/Engine_Room_Workbench_3",
                        PlaceSuspensionWorkbenchDecor, level, skills, equipment, placed);
                    TryPlaceStation(RepairStation.Engine, "!Garage/EngineRoom/Engine_Room_Workbench_4",
                        PlaceEngineWorkbenchDecor, level, skills, equipment, placed);
                    TryPlaceStation(RepairStation.Electrical, "!Garage/EngineRoom/Engine_Room_Workbench_1",
                        PlaceElectricalWorkbenchDecor, level, skills, equipment, placed);
                    TryPlaceStation(RepairStation.Lathe, "!Garage Dynamic/Brake_Lathe",
                        PlaceBrakeLatheDecor, level, skills, equipment, placed);
                    TryPlaceStation(RepairStation.Interior, "English_wheel",
                        PlaceInteriorWorkbenchDecor, level, skills, equipment, placed);
                }
                yield return new WaitForSecondsRealtime(StationCheckInterval);
            }
        }

        private static void TryPlaceStation(RepairStation station, string path,
            Action<GameObject> place, int level, int skills, int equipment,
            Dictionary<RepairStation, GameObject> placed)
        {
            if (placed.TryGetValue(station, out GameObject previous) && previous != null &&
                previous.activeInHierarchy)
                return;

            if (!RepairabilityManager.AreStationRequirementsSatisfied(station, level, skills, equipment))
                return;

            GameObject target = GameObject.Find(path);
            if (target == null || !target.activeInHierarchy)
                return;

            placed[station] = target;
            try {
                place(target);
            } catch (Exception exception) {
                ModLogger.Log("[RepairStationDecor] " + station + " placement failed." +
                    Environment.NewLine + exception, Types.LoggingLevels.Error);
            }
        }

        private static void PlacePowertrainWorkbenchDecor(GameObject station)
        {
            Transform table = station.transform;
            HideWorkbenchProps(table);

            const float cylinderBlockY = 0.8605f;
            const float cylinderHeadY = 0.9005f;
            const float gearboxY = 0.8355f;
            PlacePart(table, "v12_xjs_blok",
                new Vector3(-24.2550f, cylinderBlockY + 0.0100f,
                    0.3250f), -45f, "", 10f);
            PlacePart(table, "v8_hemi_glowica_1",
                new Vector3(-23.9400f, cylinderHeadY, -1.2350f),
                180f);
            PlacePart(table, "v8_289_glowica",
                new Vector3(-24.2650f, cylinderHeadY, -0.6850f),
                40f, "_2");
            PlacePart(table, "v10_gearbox",
                new Vector3(-24.1655f, gearboxY, -1.7914f), -60f);
            const float additionalPartsY = 0.9005f;
            PlacePart(table, "v10_2_gearbox",
                new Vector3(-24.3201f, additionalPartsY, -1.1772f), 30f);
            PlacePart(table, "b62_glowica_1",
                new Vector3(-24.3656f, cylinderHeadY, -0.4281f), 30f);
            PlacePart(table, "b62_blok_2",
                new Vector3(-23.9507f, additionalPartsY, -0.3207f),
                -50f);
            PlacePart(table, "rot_new_blok_srodek_1",
                new Vector3(-24.0452f, additionalPartsY, -0.8548f),
                25f);
        }

        private static void PlaceBrakeLatheDecor(GameObject lathe)
        {
            Transform table = lathe.transform;
            PlaceBrakeLathePart(table, "v8_kolo_zamachowe",
                new Vector3(-24.0620f, 0.2103f, -2.9464f));
            PlaceBrakeLathePart(table, "tarczaHamulcowa_1",
                new Vector3(-24.1620f, 0.2101f, -2.4415f));
            PlaceBrakeLathePart(table, "docisk_sprzegla",
                new Vector3(-24.0620f, 0.8481f, -2.3755f));
            PlaceBrakeLathePart(table, "r6_rolkaLancucha",
                new Vector3(-23.9820f, 0.8544f, -2.5594f), 1.5f);
            PlaceBrakeLathePart(table, "v8_kolo_pasowe_walu",
                new Vector3(-24.2420f, 0.8481f, -2.3955f));
        }

        private static void PlaceBrakeLathePart(Transform table, string partID, Vector3 point,
            float scale = 1f)
        {
            const string suffix = "_lathe";
            string name = "GP_RepairDecor_" + partID + suffix;
            if (table.Find(name) != null)
                return;

            PlacePart(table, partID, point, 0f, suffix,
                useInventoryModel: partID == "tarczaHamulcowa_1");
            Transform part = table.Find(name);
            if (!TryGetEngineDecorBounds(part, out Bounds bounds))
                return;

            Vector3 size = bounds.size;
            if (size.x < size.y && size.x <= size.z)
                part.rotation = Quaternion.AngleAxis(90f, Vector3.forward) * part.rotation;
            else if (size.z < size.y && size.z < size.x)
                part.rotation = Quaternion.AngleAxis(90f, Vector3.right) * part.rotation;

            part.localScale = part.localScale * scale;
            if (TryGetEngineDecorBounds(part, out bounds))
                part.position += point - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        }

        private static void PlaceInteriorWorkbenchDecor(GameObject station)
        {
            Transform table = station.transform;
            var seatPoint = new Vector3(-19.1892f, 0f, -10.5295f);
            PlacePart(table, "seat_challenger_srt_hellcat", seatPoint, -90f, "_interior_1",
                useInventoryModel: true);
            CenterPlacedPartAtPoint(table, "GP_RepairDecor_seat_challenger_srt_hellcat_interior_1",
                seatPoint);
            PlacePart(table, "seat_zonda",
                new Vector3(-20.7191f, 0f, -10.3210f), -60f, "_interior_2",
                useInventoryModel: true);
            PlacePart(table, "seat_carreragt",
                new Vector3(-20.0449f, 0f, -10.5482f), 255f, "_interior_3",
                useInventoryModel: true);
            PlacePart(table, "bench_hellcat_leather2",
                new Vector3(-18.2271f, 0f, -10.3916f), -30f, "_interior_4",
                useInventoryModel: true);
            PlacePart(table, "steering_wheel_db5",
                new Vector3(-19.1973f, 0.26f, -10.4222f), 90f, "_interior_5", pitch: -90f);
            PlacePart(table, "steering_wheel_cuda",
                new Vector3(-18.4721f, 0.16f, -10.4593f), 90f, "_interior_6", pitch: -90f, roll: -20f,
                worldTilt: Quaternion.AngleAxis(20f, new Vector3(1f, 0f, 1f).normalized));
        }

        private static void PlaceElectricalLightDecor(GameObject station, string partID,
            Vector3 point, float yaw, string suffix, List<UnityEngine.Object> ownedAssets,
            float roll = 0f, Quaternion? worldTilt = null)
        {
            var originalShaderNames = new Dictionary<Material, string>();
            try {
                var loadedShaders = CaptureLoadedShaders();
                PlacePart(station.transform, partID, point, yaw, suffix, roll: roll,
                    ownedAssets: ownedAssets, originalShaderNames: originalShaderNames,
                    useInventoryModel: true, worldTilt: worldTilt);
                RestoreBodyDecorShaders(originalShaderNames, loadedShaders);
                Transform headlight = station.transform.Find("GP_RepairDecor_" + partID + suffix);
                if (headlight != null) {
                    var manager = GlobalState.GameManager;
                    var bundleLoader = manager != null ? manager.CarBundleLoader : null;
                    if (bundleLoader != null) {
                        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public |
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
                        var method = bundleLoader.GetType().GetMethod("SwapMaterials", flags, null,
                            new[] { typeof(GameObject) }, null);
                        if (method != null) {
                            method.Invoke(method.IsStatic ? null : bundleLoader,
                                new object[] { headlight.gameObject });
                        }
                    }
                    SetCleanDecorCondition(headlight.gameObject);
                }
            } catch (Exception exception) {
                ModLogger.Log("[RepairStationDecor] Failed to place headlight decor." +
                    Environment.NewLine + exception, Types.LoggingLevels.Error);
            }
        }

        private static void CenterPlacedPartAtPoint(Transform table, string objectName, Vector3 point)
        {
            Transform part = table.Find(objectName);
            Bounds bounds;
            if (part != null && TryGetEngineDecorBounds(part, out bounds))
                part.position += point - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        }

        private static void PlaceElectricalWorkbenchDecor(GameObject electricalTable)
        {
            const float surfaceY = 0.8705f;
            Transform table = electricalTable.transform;
            var ownedAssets = new List<UnityEngine.Object>();
            MelonCoroutines.Start(ReleaseBodyDecorAssets(electricalTable, ownedAssets));
            PlacePart(table, "alternator",
                new Vector3(-24.0021f, surfaceY, -9.3112f), 20f, "_electrical_1");
            PlacePart(table, "r4_rozrusznik_1",
                new Vector3(-23.9543f, surfaceY, -9.1534f), 0f, "_electrical_2");
            PlacePart(table, "v8_rozrusznik_1",
                new Vector3(-23.9593f, surfaceY, -9.0312f), 0f, "_electrical_3");
            PlacePart(table, "i6_old_alternator",
                new Vector3(-23.9280f, surfaceY, -8.7653f), 0f, "_electrical_4", pitch: -90f);
            PlacePart(table, "alternator",
                new Vector3(-24.0622f, surfaceY, -8.6914f), -30f, "_electrical_5");
            PlacePart(table, "cewkaZaplonowa_1",
                new Vector3(-23.9469f, surfaceY, -8.5532f), 0f, "_electrical_6");
            PlacePart(table, "rot_new_cewki",
                new Vector3(-24.0259f, surfaceY, -8.4722f), 20f, "_electrical_7");
            PlacePart(table, "wentylatorChlodnicy_2_fan_2",
                new Vector3(-24.1782f, surfaceY - 0.01f, -8.4515f), 0f, "_electrical_8", pitch: 90f);
            PlacePart(table, "r4_kable_sohc_1",
                new Vector3(-24.1326f, surfaceY, -9.0292f), 90f, "_electrical_9");
            PlacePart(table, "rot_new_kable",
                new Vector3(-24.3302f, surfaceY, -8.9056f), -80f, "_electrical_10", roll: 90f);
            var fanPoint = new Vector3(-24.0385f, 0.8805f, -6.9583f);
            PlacePart(table, "r6_240z_wentylator", fanPoint, 0f, "_electrical_12", pitch: 90f);
            Transform fan = table.Find("GP_RepairDecor_r6_240z_wentylator_electrical_12");
            Bounds fanBounds;
            if (TryGetEngineDecorBounds(fan, out fanBounds)) {
                Quaternion initialRotation = fan.rotation;
                Quaternion bestRotation = initialRotation;
                float minHeight = fanBounds.size.y;
                foreach (Vector3 axis in new[] { Vector3.right, Vector3.forward }) {
                    fan.rotation = Quaternion.AngleAxis(90f, axis) * initialRotation;
                    if (TryGetEngineDecorBounds(fan, out fanBounds) && fanBounds.size.y < minHeight) {
                        minHeight = fanBounds.size.y;
                        bestRotation = fan.rotation;
                    }
                }
                fan.rotation = bestRotation;
                if (TryGetEngineDecorBounds(fan, out fanBounds))
                    fan.position += fanPoint - new Vector3(fanBounds.center.x, fanBounds.min.y, fanBounds.center.z);
            }
            PlacePart(table, "el_r240_charging_input_filter",
                new Vector3(-24.2731f, surfaceY, -7.2678f), -35f, "_electrical_15");
            PlacePart(table, "absModul_1",
                new Vector3(-24.2905f, surfaceY, -8.3560f), 20f, "_electrical_16");
            PlacePart(table, "r6_kopulkaRozdzielacza",
                new Vector3(-24.1728f, surfaceY, -8.3467f), 0f, "_electrical_17");
            PlacePart(table, "absPompa_1",
                new Vector3(-24.2997f, surfaceY, -8.5676f), 0f, "_electrical_18");
            PlacePart(table, "el_vw0_ac_compressor",
                new Vector3(-24.3445f, surfaceY, -9.1665f), 190f, "_electrical_19");
            PlacePart(table, "el_vw0_stator",
                new Vector3(-24.4369f, surfaceY, -8.2079f), 0f, "_electrical_20", pitch: 90f);
            PlacePart(table, "steering_wheel_991",
                new Vector3(-24.2006f, surfaceY, -7.6088f), 90f, "_electrical_11", pitch: -90f, ownedAssets: ownedAssets);
            PlacePart(table, "steering_wheel_vantage",
                new Vector3(-24.1378f, surfaceY, -5.6822f), 90f, "_electrical_13", pitch: -90f, ownedAssets: ownedAssets);
            PlacePart(table, "steering_wheel_dbx",
                new Vector3(-24.0140f, surfaceY, -5.2331f), 90f, "_electrical_14", pitch: -90f, ownedAssets: ownedAssets);
            PlaceElectricalLightDecor(electricalTable, "car_fordmustangmach1-taillight_right",
                new Vector3(-24.4349f, 0.8705f, -6.9938f), 80f, "_electrical_21", ownedAssets);
            PlaceElectricalLightDecor(electricalTable, "car_salemspectrefastback-headlight_left",
                new Vector3(-24.1645f, 0.8305f, -6.6222f), -100f, "_electrical_22", ownedAssets,
                roll: 90f, worldTilt: Quaternion.AngleAxis(-45f, Vector3.forward));
        }

        private static void PlaceEngineWorkbenchDecor(GameObject engineTable)
        {
            try {
                const float surfaceY = 0.9005f;
                Transform table = engineTable.transform;
                PlacePart(table, "v8_miska_olejowa",
                    new Vector3(-11.6255f, surfaceY, -10.4222f), 0f, "_engine_1");
                PlacePart(table, "v8_m119_pompaWspomagania",
                    new Vector3(-13.3018f, surfaceY, -10.1144f), 0f, "_engine_2", pitch: 90f);

                string localizationPath = System.IO.Path.Combine(Application.dataPath,
                    "StreamingAssets", "Localizations", "English.txt");
                var names = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (string line in System.IO.File.ReadLines(localizationPath)) {
                    int separator = line.IndexOf('=');
                    if (separator > 0)
                        names[line.Substring(0, separator).Trim()] =
                            line.Substring(separator + 1).Trim();
                }

                string crankshaftID = null;
                string waterPumpID = null;
                string camshaftID = null;
                string m119CrankshaftID = null;
                string turboID = null;
                string aj133WaterPumpID = null;
                string radiatorID = null;
                foreach (var entry in names) {
                    string name = entry.Value;
                    if (name.StartsWith("^", StringComparison.Ordinal)) {
                        int separator = name.IndexOf(' ');
                        string reference = separator < 0 ? name.Substring(1) :
                            name.Substring(1, separator - 1);
                        string baseName;
                        if (names.TryGetValue(reference, out baseName))
                            name = baseName + (separator < 0 ? "" : name.Substring(separator));
                    }
                    if (crankshaftID == null && string.Equals(name, "Crankshaft (V8 AJ133)",
                            StringComparison.OrdinalIgnoreCase))
                        crankshaftID = entry.Key.TrimStart('!');
                    if (waterPumpID == null && string.Equals(name, "Water Pump (I6 M130)",
                            StringComparison.OrdinalIgnoreCase))
                        waterPumpID = entry.Key.TrimStart('!');
                    if (camshaftID == null && string.Equals(name, "Camshaft B (V6 TWR JV6)",
                            StringComparison.OrdinalIgnoreCase))
                        camshaftID = entry.Key.TrimStart('!');
                    if (m119CrankshaftID == null && string.Equals(name, "Crankshaft (V8 M119)",
                            StringComparison.OrdinalIgnoreCase))
                        m119CrankshaftID = entry.Key.TrimStart('!');
                    if (turboID == null && (string.Equals(name, "Turbo A (V6 VR38DETT)",
                            StringComparison.OrdinalIgnoreCase) || string.Equals(name, "Turbo (V6 VR38DETT)",
                            StringComparison.OrdinalIgnoreCase)))
                        turboID = entry.Key.TrimStart('!');
                    if (aj133WaterPumpID == null && string.Equals(name, "Water Pump (V8 AJ133)",
                            StringComparison.OrdinalIgnoreCase))
                        aj133WaterPumpID = entry.Key.TrimStart('!');
                    if (radiatorID == null && string.Equals(name, "Radiator C",
                            StringComparison.OrdinalIgnoreCase))
                        radiatorID = entry.Key.TrimStart('!');
                    if (crankshaftID != null && waterPumpID != null && camshaftID != null &&
                        m119CrankshaftID != null && turboID != null && aj133WaterPumpID != null &&
                        radiatorID != null)
                        break;
                }

                var occupied = new List<Bounds>();
                Bounds bounds;
                if (TryGetEngineDecorBounds(table.Find("GP_RepairDecor_v8_miska_olejowa_engine_1"), out bounds))
                    occupied.Add(bounds);
                if (TryGetEngineDecorBounds(table.Find("GP_RepairDecor_v8_m119_pompaWspomagania_engine_2"), out bounds))
                    occupied.Add(bounds);

                PlaceEngineTablePart(table, crankshaftID, "Crankshaft (V8 AJ133)", "_engine_3", 0f, occupied);
                PlaceEngineTablePart(table, camshaftID, "Camshaft B (V6 TWR JV6)", "_engine_4", 0f, occupied);
                PlaceEngineTablePart(table, waterPumpID, "Water Pump (I6 M130)", "_engine_5", 90f, occupied);
                PlaceEngineTablePart(table, "v8_hemi_tlok", "HEMI piston", "_engine_6", 90f, occupied);
                PlaceEngineTablePart(table, "tlok_1", "Piston", "_engine_7", 90f, occupied);
                PlaceEngineTablePart(table, "rot_new_tlok", "Rotor", "_engine_8", 90f, occupied);
                PlaceEngineTablePart(table, "v8_hemi_tlok", "HEMI piston", "_engine_9", 90f, occupied);
                PlaceEngineTablePart(table, "tlok_1", "Piston", "_engine_10", 90f, occupied);
                PlaceEngineTablePart(table, "rot_new_tlok", "Rotor", "_engine_11", 90f, occupied);
                PlaceEngineTablePart(table, "tlok_1", "Piston", "_engine_12", 90f, occupied);

                Transform originalCrankshaft = table.Find("GP_RepairDecor_" + crankshaftID + "_engine_3");
                if (originalCrankshaft != null)
                    originalCrankshaft.position += new Vector3(0f, 0f, -0.05f);
                Transform camshaft = table.Find("GP_RepairDecor_" + camshaftID + "_engine_4");
                if (camshaft != null)
                    camshaft.position += new Vector3(0f, 0f, -0.03f);

                if (m119CrankshaftID != null) {
                    var center = new Vector3(-12.02325f, surfaceY, -10.4563f);
                    PlacePart(table, m119CrankshaftID, center, 0f, "_engine_13");
                    Transform crankshaft = table.Find("GP_RepairDecor_" + m119CrankshaftID + "_engine_13");
                    if (TryGetEngineDecorBounds(crankshaft, out bounds)) {
                        if (bounds.size.y > bounds.size.x && bounds.size.y > bounds.size.z) {
                            crankshaft.rotation = Quaternion.AngleAxis(90f, Vector3.forward) * crankshaft.rotation;
                            TryGetEngineDecorBounds(crankshaft, out bounds);
                        }
                        float yaw = bounds.size.x >= bounds.size.z ? -35.39f : 54.61f;
                        crankshaft.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * crankshaft.rotation;
                        TryGetEngineDecorBounds(crankshaft, out bounds);
                        crankshaft.position += center - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                    }
                } else {
                    ModLogger.Log("[RepairStationDecor] Crankshaft (V8 M119) was not found in English localization.",
                        Types.LoggingLevels.Warning);
                }

                if (turboID != null) {
                    PlacePart(table, turboID,
                        new Vector3(-13.2473f, surfaceY, -10.3249f), 0f, "_engine_14");
                } else {
                    ModLogger.Log("[RepairStationDecor] Turbo (V6 VR38DETT) was not found in English localization.",
                        Types.LoggingLevels.Warning);
                }

                if (aj133WaterPumpID != null) {
                    PlacePart(table, aj133WaterPumpID,
                        new Vector3(-13.1035f, surfaceY, -10.0624f), -30f, "_engine_15");
                } else {
                    ModLogger.Log("[RepairStationDecor] Water Pump (V8 AJ133) was not found in English localization.",
                        Types.LoggingLevels.Warning);
                }

                if (radiatorID != null) {
                    var point = new Vector3(-12.9294f, surfaceY, -10.7845f);
                    PlacePart(table, radiatorID, point, 0f, "_engine_16");
                    Transform radiator = table.Find("GP_RepairDecor_" + radiatorID + "_engine_16");
                    if (TryGetEngineDecorBounds(radiator, out bounds)) {
                        if (bounds.size.y < bounds.size.x && bounds.size.y < bounds.size.z)
                            radiator.rotation = Quaternion.AngleAxis(90f, Vector3.right) * radiator.rotation;
                        else if (bounds.size.x < bounds.size.y && bounds.size.x < bounds.size.z)
                            radiator.rotation = Quaternion.AngleAxis(90f, Vector3.up) * radiator.rotation;

                        radiator.rotation = Quaternion.AngleAxis(-10f, Vector3.right) * radiator.rotation;
                        TryGetEngineDecorBounds(radiator, out bounds);
                        radiator.position += point - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                    }
                } else {
                    ModLogger.Log("[RepairStationDecor] Radiator C was not found in English localization.",
                        Types.LoggingLevels.Warning);
                }

                PlacePart(table, "v8_62hemi_pokrywa_glowicy_2",
                    new Vector3(-12.6608f, surfaceY - 0.02f, -10.2152f), 45f, "_engine_17", roll: 20f);
                PlacePart(table, "v6_37n_pokrywa_silnika_2",
                    new Vector3(-12.8856f, surfaceY, -10.1810f), -30f, "_engine_18");
            } catch (Exception exception) {
                ModLogger.Log("[RepairStationDecor] Failed to place engine workbench decor." +
                    Environment.NewLine + exception, Types.LoggingLevels.Error);
            }
        }

        private static bool TryGetEngineDecorBounds(Transform part, out Bounds bounds)
        {
            bounds = new Bounds();
            if (part == null)
                return false;

            bool hasBounds = false;
            foreach (MeshRenderer renderer in part.GetComponentsInChildren<MeshRenderer>(false)) {
                if (!renderer.enabled)
                    continue;
                if (hasBounds)
                    bounds.Encapsulate(renderer.bounds);
                else {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
            }
            return hasBounds;
        }

        private static void PlaceEngineTablePart(Transform table, string partID, string displayName,
            string suffix, float pitch, List<Bounds> occupied)
        {
            if (partID == null) {
                ModLogger.Log("[RepairStationDecor] " + displayName + " was not found in English localization.",
                    Types.LoggingLevels.Warning);
                return;
            }

            const float minX = -12.3763f;
            const float maxX = -11.3383f;
            const float minZ = -10.2568f;
            const float maxZ = -10.0144f;
            const float surfaceY = 0.9005f;
            const float gap = 0.005f;
            const float step = 0.005f;
            PlacePart(table, partID, new Vector3(minX, surfaceY, minZ), 0f, suffix, pitch: pitch);
            Transform part = table.Find("GP_RepairDecor_" + partID + suffix);
            Bounds bounds;
            if (!TryGetEngineDecorBounds(part, out bounds))
                return;

            if (bounds.size.y > bounds.size.x && bounds.size.y > bounds.size.z)
                part.rotation = Quaternion.AngleAxis(90f, Vector3.forward) * part.rotation;

            Quaternion initialRotation = part.rotation;
            float[] angles = { 0f, 90f, 180f, 270f, 10f, -10f, 80f, 100f, 45f, 135f };
            foreach (float angle in angles) {
                part.rotation = Quaternion.AngleAxis(angle, Vector3.up) * initialRotation;
                TryGetEngineDecorBounds(part, out bounds);
                float width = bounds.size.x;
                float depth = bounds.size.z;
                for (float x = minX + gap; x + width <= maxX - gap; x += step) {
                    for (float z = minZ + gap; z + depth <= maxZ - gap; z += step) {
                        bool overlaps = false;
                        foreach (Bounds other in occupied) {
                            if (x < other.max.x + gap && x + width > other.min.x - gap &&
                                z < other.max.z + gap && z + depth > other.min.z - gap) {
                                overlaps = true;
                                break;
                            }
                        }
                        if (overlaps)
                            continue;

                        part.position += new Vector3(x - bounds.min.x,
                            surfaceY - bounds.min.y, z - bounds.min.z);
                        TryGetEngineDecorBounds(part, out bounds);
                        occupied.Add(bounds);
                        return;
                    }
                }
            }

            part.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(part.gameObject);
        }

        private static void PlaceSuspensionWorkbenchDecor(GameObject suspensionTable)
        {
            try {
                GameObject garage = GameObject.Find("!Garage");
                if (garage == null)
                    return;

                Transform washbasin = garage.transform.Find("EngineRoom/Engine_Room_Stuff_10");
                if (washbasin != null) {
                    MeshRenderer renderer = washbasin.GetComponent<MeshRenderer>();
                    if (renderer != null)
                        renderer.enabled = false;
                }

                var point = new Vector3(-10.5391f, 0f, -6.3057f);
                MeshRenderer workbench = null;
                Vector3 towardTable = Vector3.zero;
                float nearestDistance = float.MaxValue;
                foreach (MeshRenderer renderer in garage.GetComponentsInChildren<MeshRenderer>(false)) {
                    string name = renderer.gameObject.name;
                    if ((!name.Contains("Workbench") && !name.Contains("Table")) ||
                        name.Contains("Stuff") || name.Contains("Decal") || !renderer.enabled)
                        continue;

                    Bounds bounds = renderer.bounds;
                    Vector3 projectedPoint = new Vector3(point.x, bounds.center.y, point.z);
                    Vector3 direction = bounds.ClosestPoint(projectedPoint) - projectedPoint;
                    float distance = direction.sqrMagnitude;
                    if (distance >= nearestDistance)
                        continue;

                    nearestDistance = distance;
                    workbench = renderer;
                    towardTable = distance > 0.000001f ? direction : bounds.center - projectedPoint;
                }

                if (workbench == null || towardTable.sqrMagnitude < 0.000001f) {
                    ModLogger.Log("[RepairStationDecor] Suspension workbench was not found.",
                        Types.LoggingLevels.Warning);
                    return;
                }

                float yaw = Mathf.Atan2(towardTable.x, towardTable.z) * (180f / (float)Math.PI);
                PlacePart(workbench.transform, "sankiPrzod_5",
                    point + new Vector3(0f, 0f, 0.18f), yaw,
                    "_suspension_1", pitch: -70f, anchorRearEdge: true);

                if (suspensionTable != null) {
                    PlacePart(suspensionTable.transform, "w_r4_204pt_srodkowy_landroverevoque",
                        new Vector3(-10.9311f, 0.0272f, -7.4088f), -10f,
                        "_suspension_15");
                    PlacePart(suspensionTable.transform, "v12_xjs_kolektor_wydechowy_1",
                        new Vector3(-10.4839f, 0.8405f, -7.9826f), 160f,
                        "_suspension_16", roll: -55f);
                    PlacePart(suspensionTable.transform, "pioraTyl_1",
                        new Vector3(-10.4001f, 0.8905f, -8.9286f), 0f,
                        "_suspension_2", roll: 90f);

                    string localizationPath = System.IO.Path.Combine(Application.dataPath,
                        "StreamingAssets", "Localizations", "English.txt");
                    var names = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (string line in System.IO.File.ReadLines(localizationPath)) {
                        int separator = line.IndexOf('=');
                        if (separator > 0)
                            names[line.Substring(0, separator).Trim()] =
                                line.Substring(separator + 1).Trim();
                    }

                    string axleID = null;
                    string hubID = null;
                    string rearShockID = null;
                    string caliperCylinderID = null;
                    string knuckleID = null;
                    string rearAxleID = null;
                    string wheelHub3ID = null;
                    string frontCrossmemberBID = null;
                    string frontAxleIID = null;
                    foreach (var entry in names) {
                        string name = entry.Value;
                        if (name.StartsWith("^", StringComparison.Ordinal)) {
                            int separator = name.IndexOf(' ');
                            string reference = separator < 0 ? name.Substring(1) :
                                name.Substring(1, separator - 1);
                            string baseName;
                            if (names.TryGetValue(reference, out baseName))
                                name = baseName + (separator < 0 ? "" : name.Substring(separator));
                        }
                        if (axleID == null && string.Equals(name, "Front Drive Axle O",
                                StringComparison.OrdinalIgnoreCase))
                            axleID = entry.Key.TrimStart('!');
                        if (hubID == null && string.Equals(name, "Rear Wheel Hub B",
                                StringComparison.OrdinalIgnoreCase))
                            hubID = entry.Key.TrimStart('!');
                        if (rearShockID == null &&
                            name.IndexOf("Rear Shock Absorber", StringComparison.OrdinalIgnoreCase) >= 0)
                            rearShockID = entry.Key.TrimStart('!');
                        if (caliperCylinderID == null &&
                            name.IndexOf("Brake Caliper Cylinder", StringComparison.OrdinalIgnoreCase) >= 0)
                            caliperCylinderID = entry.Key.TrimStart('!');
                        if (knuckleID == null && string.Equals(name, "Front Steering Knuckle D",
                                StringComparison.OrdinalIgnoreCase))
                            knuckleID = entry.Key.TrimStart('!');
                        if (rearAxleID == null && string.Equals(name, "Leaf-Spring Rear Drive Axle",
                                StringComparison.OrdinalIgnoreCase))
                            rearAxleID = entry.Key.TrimStart('!');
                        if (wheelHub3ID == null && string.Equals(name, "Wheel Hub 3",
                                StringComparison.OrdinalIgnoreCase))
                            wheelHub3ID = entry.Key.TrimStart('!');
                        if (frontCrossmemberBID == null && string.Equals(name, "Front Suspension Crossmember B",
                                StringComparison.OrdinalIgnoreCase))
                            frontCrossmemberBID = entry.Key.TrimStart('!');
                        if (frontAxleIID == null && string.Equals(name, "Front Drive Axle I",
                                StringComparison.OrdinalIgnoreCase))
                            frontAxleIID = entry.Key.TrimStart('!');
                        if (axleID != null && hubID != null && rearShockID != null &&
                            caliperCylinderID != null && knuckleID != null && rearAxleID != null &&
                            wheelHub3ID != null && frontCrossmemberBID != null && frontAxleIID != null)
                            break;
                    }
                    if (frontCrossmemberBID != null) {
                        PlacePart(suspensionTable.transform, frontCrossmemberBID,
                            new Vector3(-10.0737f, 0f, -5.6507f), -90.37f,
                            "_suspension_13", pitch: 70f, anchorRearEdge: true);
                    } else {
                        ModLogger.Log("[RepairStationDecor] Front Suspension Crossmember B was not found in English localization.",
                            Types.LoggingLevels.Warning);
                    }

                    if (frontAxleIID != null) {
                        PlacePart(suspensionTable.transform, frontAxleIID,
                            new Vector3(-10.5427f, 0f, -4.6220f), 90f,
                            "_suspension_14", roll: 90f, pitch: 30f);
                    } else {
                        ModLogger.Log("[RepairStationDecor] Front Drive Axle I was not found in English localization.",
                            Types.LoggingLevels.Warning);
                    }

                    if (axleID != null) {
                        PlacePart(suspensionTable.transform, axleID,
                            new Vector3(-10.6311f, 0.8857f, -7.2388f), 90f,
                            "_suspension_3");
                    } else {
                        ModLogger.Log("[RepairStationDecor] Front Drive Axle O was not found in English localization.",
                            Types.LoggingLevels.Warning);
                    }

                    foreach (var entry in names) {
                        if (!string.Equals(entry.Value, "Upper Suspension Arm",
                                StringComparison.OrdinalIgnoreCase))
                            continue;

                        PlacePart(suspensionTable.transform, entry.Key.TrimStart('!'),
                            new Vector3(-11.0311f, 0.88675f, -9.13245f), 0f,
                            "_suspension_4", pitch: 180f, anchorLeftEnd: true);
                        break;
                    }

                    if (rearShockID != null) {
                        PlacePart(suspensionTable.transform, rearShockID,
                            new Vector3(-10.7529f, 0.86675f, -8.8237f), 165f,
                            "_suspension_6", roll: 90f);
                    } else {
                        ModLogger.Log("[RepairStationDecor] Rear Shock Absorber was not found in English localization.",
                            Types.LoggingLevels.Warning);
                    }

                    if (caliperCylinderID != null) {
                        PlacePart(suspensionTable.transform, caliperCylinderID,
                            new Vector3(-10.8579f, 0.9005f, -8.0232f), 0f,
                            "_suspension_7", roll: 90f);
                        PlacePart(suspensionTable.transform, caliperCylinderID,
                            new Vector3(-10.9311f, 0.8873f, -8.1670f), 0f,
                            "_suspension_8", roll: 90f);
                    } else {
                        ModLogger.Log("[RepairStationDecor] Brake Caliper Cylinder was not found in English localization.",
                            Types.LoggingLevels.Warning);
                    }

                    if (rearAxleID != null) {
                        PlacePart(suspensionTable.transform, rearAxleID,
                            new Vector3(-10.4723f, 0f, -9.6626f), 0f,
                            "_suspension_10", roll: 60f);
                    } else {
                        ModLogger.Log("[RepairStationDecor] Leaf-Spring Rear Drive Axle was not found in English localization.",
                            Types.LoggingLevels.Warning);
                    }

                    if (wheelHub3ID != null) {
                        PlacePart(suspensionTable.transform, wheelHub3ID,
                            new Vector3(-10.8437f, 0.9005f, -6.9039f), 0f,
                            "_suspension_11", roll: 90f);
                    } else {
                        ModLogger.Log("[RepairStationDecor] Wheel Hub 3 was not found in English localization.",
                            Types.LoggingLevels.Warning);
                    }

                    if (hubID != null) {
                        PlacePart(suspensionTable.transform, hubID,
                            new Vector3(-10.7322f, 0.8916f, -7.7383f), 0f,
                            "_suspension_12", roll: 90f);
                    }

                    if (knuckleID != null) {
                        PlacePart(suspensionTable.transform, knuckleID,
                            new Vector3(-10.8811f, 0.8891f, -7.4580f), 0f,
                            "_suspension_9", roll: 270f);
                    } else {
                        ModLogger.Log("[RepairStationDecor] Front Steering Knuckle D was not found in English localization.",
                            Types.LoggingLevels.Warning);
                    }

                    if (hubID != null) {
                        PlacePart(suspensionTable.transform, hubID,
                            new Vector3(-10.8811f, 0.8916f, -7.1386f), 0f,
                            "_suspension_5", roll: 90f);
                    } else {
                        ModLogger.Log("[RepairStationDecor] Rear Wheel Hub B was not found in English localization.",
                            Types.LoggingLevels.Warning);
                    }
                }
            } catch (Exception exception) {
                ModLogger.Log("[RepairStationDecor] Failed to place suspension workbench decor." +
                    Environment.NewLine + exception, Types.LoggingLevels.Error);
            }
        }

        private static void PlaceBodyWorkbenchDecor(GameObject table)
        {
            var ownedAssets = new List<UnityEngine.Object>();
            var originalShaderNames = new Dictionary<Material, string>();
            try {
                var loadedShaders = CaptureLoadedShaders();
                const float tableY = 0.8756f;
                PlacePart(table.transform, "car_dodgechallengerhellcatwidebody-hood",
                    new Vector3(-17.7223f, 0.0000f, -4.5770f), 180f, "_body_2",
                    0f, -67f, ownedAssets: ownedAssets,
                    originalShaderNames: originalShaderNames,
                    paintColor: new Color(0.48f, 0.065f, 0.045f, 1f));
                PlacePart(table.transform, "car_fordmustang2017-bumper_front",
                    new Vector3(-17.4348f, tableY, -5.8611f), 222.31f, "_body_3",
                    ownedAssets: ownedAssets,
                    originalShaderNames: originalShaderNames,
                    paintColor: new Color(0.055f, 0.19f, 0.46f, 1f));

                PlacePart(table.transform, "car_porsche964rs-door_front_right",
                    new Vector3(-17.8417f, tableY - 0.03f, -6.5213f), 90f, "_body_4",
                    roll: 270f, ownedAssets: ownedAssets,
                    originalShaderNames: originalShaderNames,
                    paintColor: new Color(0.90f, 0.90f, 0.90f, 1f));
                PlacePart(table.transform, "car_jaguaretype-bumper_front",
                    new Vector3(-19.2260f, 0f, -6.4631f), 0f, "_body_5",
                    roll: 75f, ownedAssets: ownedAssets,
                    originalShaderNames: originalShaderNames, anchorLeftEnd: true);
                PlacePart(table.transform, "car_delraywinchester-bumper_front",
                    new Vector3(-16.3510f, tableY, -5.6530f), -103.50f, "_body_6",
                    ownedAssets: ownedAssets, originalShaderNames: originalShaderNames,
                    chromePaint: true);

                PlacePart(table.transform, "car_porschecarreragt-mirror_right",
                    new Vector3(-16.2207f, tableY, -4.7871f), 55f, "_body_11",
                    pitch: -90f, ownedAssets: ownedAssets,
                    originalShaderNames: originalShaderNames,
                    paintColor: new Color(0.90f, 0.90f, 0.90f, 1f));
                PlacePart(table.transform, "car_mercedes500e-mirror_right",
                    new Vector3(-18.4852f, tableY, -6.6415f), -40f, "_body_10",
                    pitch: 180f, ownedAssets: ownedAssets,
                    originalShaderNames: originalShaderNames,
                    paintColor: new Color(0.075f, 0.25f, 0.16f, 1f));
                PlacePart(table.transform, "car_dodgechallengerhellcatwidebody-mirror_left",
                    new Vector3(-18.4327f, tableY, -5.6789f), -15f, "_body_8",
                    pitch: -90f, ownedAssets: ownedAssets,
                    originalShaderNames: originalShaderNames,
                    paintColor: new Color(0.48f, 0.065f, 0.045f, 1f));
                PlacePart(table.transform, "car_paganihuayra-mirror_left",
                    new Vector3(-18.5267f, tableY, -5.1568f), 35f, "_body_9",
                    pitch: -90f, ownedAssets: ownedAssets,
                    originalShaderNames: originalShaderNames);
                RestoreBodyDecorShaders(originalShaderNames, loadedShaders);
            } catch (Exception exception) {
                ModLogger.Log("[RepairStationDecor] Failed to place body workbench decor." +
                    Environment.NewLine + exception, Types.LoggingLevels.Error);
            } finally {
                if (ownedAssets.Count > 0)
                    MelonCoroutines.Start(ReleaseBodyDecorAssets(table, ownedAssets));
            }
        }

        private static Dictionary<string, Shader> CaptureLoadedShaders()
        {
            var shaders = new Dictionary<string, Shader>(StringComparer.Ordinal);
            GameObject garage = GameObject.Find("!Garage");
            if (garage != null) {
                foreach (MeshRenderer renderer in garage.GetComponentsInChildren<MeshRenderer>(true)) {
                    foreach (Material material in renderer.sharedMaterials) {
                        Shader shader = material != null ? material.shader : null;
                        if (IsUsableDecorShader(shader))
                            shaders[shader.name] = shader;
                    }
                }
            }

            foreach (UnityEngine.Object item in Resources.FindObjectsOfTypeAll(
                Il2CppType.Of<Shader>())) {
                Shader shader = item != null ? item.TryCast<Shader>() : null;
                if (IsUsableDecorShader(shader) && !shaders.ContainsKey(shader.name))
                    shaders.Add(shader.name, shader);
            }
            return shaders;
        }

        private static bool IsUsableDecorShader(Shader shader)
        {
            return shader != null && shader.isSupported &&
                shader.name != "Hidden/InternalErrorShader";
        }

        private static void RestoreBodyDecorShaders(
            Dictionary<Material, string> originalShaderNames,
            Dictionary<string, Shader> loadedShaders)
        {
            Shader fallback;
            loadedShaders.TryGetValue("HDRP/Lit", out fallback);
            if (!IsUsableDecorShader(fallback))
                fallback = Shader.Find("HDRP/Lit");

            foreach (var entry in originalShaderNames) {
                Material material = entry.Key;
                string originalName = entry.Value;
                Shader current = material.shader;
                Shader replacement;
                if (!loadedShaders.TryGetValue(originalName, out replacement) ||
                    !IsUsableDecorShader(replacement)) {
                    replacement = IsUsableDecorShader(current) && current.name == originalName ?
                        current : (!string.IsNullOrEmpty(originalName) ?
                            Shader.Find(originalName) : null);
                }
                bool usesFallback = !IsUsableDecorShader(replacement);
                if (usesFallback)
                    replacement = fallback;

                if (IsUsableDecorShader(replacement) && current != replacement) {
                    int renderQueue = material.renderQueue;
                    var keywords = material.shaderKeywords;
                    material.shader = replacement;
                    if (!usesFallback) {
                        material.shaderKeywords = keywords;
                        material.renderQueue = renderQueue;
                    }
                }

                ApplyBodySurfaceFinish(material);

            }
        }

        private static void ApplyBodySurfaceFinish(Material material)
        {
            string name = material.name;
            bool isMirror = (name == "body_mirror");
            bool isChrome = (name == "body_chrome" || name == "int_chrome");
            bool isRubber = (name == "body_gum");
            bool isBlackHole = (name == "black_hole");
            bool isPlastic = (name == "body_plastic" ||
                name.StartsWith("int_plastic", StringComparison.Ordinal));
            bool isCarbon = (name == "body_carbon");
            if (!isMirror && !isChrome && !isRubber && !isBlackHole &&
                !isPlastic && !isCarbon)
                return;

            bool isMetal = (isMirror || isChrome);
            float smoothness = isMirror ? 1f : isChrome ? 0.96f :
                name == "int_plastic_piano" ? 0.85f :
                isCarbon ? 0.7f : isPlastic ? 0.35f : 0.15f;
            Color color = isMirror ? new Color(0.91f, 0.93f, 0.95f, 1f) :
                isChrome ? new Color(0.76f, 0.78f, 0.80f, 1f) :
                isBlackHole ? Color.black :
                isRubber ? new Color(0.035f, 0.035f, 0.035f, 1f) :
                new Color(0.10f, 0.10f, 0.10f, 1f);

            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", isMetal ? 1f : 0f);
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", smoothness);

            if (isMetal) {
                if (material.HasProperty("_BaseColorMap"))
                    material.SetTexture("_BaseColorMap", null);
                if (material.HasProperty("_MaskMap"))
                    material.SetTexture("_MaskMap", null);
                material.DisableKeyword("_MASKMAP");
            }
        }

        private static IEnumerator ReleaseBodyDecorAssets(GameObject table,
            List<UnityEngine.Object> ownedAssets)
        {
            yield return new WaitForSecondsRealtime(1f);
            while (table != null)
                yield return new WaitForSecondsRealtime(1f);

            foreach (UnityEngine.Object asset in ownedAssets) {
                if (asset != null)
                    UnityEngine.Object.Destroy(asset);
            }
            ownedAssets.Clear();
        }


        private static void HideWorkbenchProps(Transform table)
        {
            try {
                Transform props = table.parent.Find("Engine_Room_Workbench_2_Stuff_A");
                if (props == null) {
                    ModLogger.Log("[RepairStationDecor] Workbench props not found.",
                        Types.LoggingLevels.Warning);
                    return;
                }

                foreach (MeshRenderer renderer in props.gameObject
                    .GetComponentsInChildren<MeshRenderer>(true)) {
                    renderer.enabled = false;
                }
                props.gameObject.SetActive(false);
            } catch (Exception exception) {
                ModLogger.Log("[RepairStationDecor] Failed to hide workbench props." +
                    Environment.NewLine + exception, Types.LoggingLevels.Error);
            }
        }


        private static void SetCleanDecorCondition(GameObject decor)
        {
            foreach (MeshRenderer renderer in decor.GetComponentsInChildren<MeshRenderer>(true)) {
                var materials = renderer.sharedMaterials;
                for (int index = 0; index < materials.Length; ++index) {
                    Material material = materials[index];
                    if (material == null || material.shader == null)
                        continue;

                    if (!material.HasProperty("_RustWeight"))
                        continue;

                    var block = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(block, index);
                    if (block.isEmpty)
                        renderer.GetPropertyBlock(block);

                    block.SetFloat("_RustWeight", 0f);
                    if (material.HasProperty("_RustAlbedoOpacity"))
                        block.SetFloat("_RustAlbedoOpacity", 0f);
                    renderer.SetPropertyBlock(block, index);
                }
            }
        }

        private static GameObject LoadInventoryDecorModel(string partID)
        {
            var inventory = GameInventory.Instance;
            if (inventory == null)
                return null;

            GameObject selected = null;
            int selectedTextures = -1;
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
            foreach (string methodName in new[] { "GetGO", "GetGO2" }) {
                GameObject model = null;
                try {
                    var method = typeof(GameInventory).GetMethod(methodName, flags, null,
                        new[] { typeof(string) }, null);
                    if (method == null)
                        continue;

                    model = method.Invoke(method.IsStatic ? null : inventory,
                        new object[] { partID }) as GameObject;
                    int meshes = model != null ? model.GetComponentsInChildren<MeshRenderer>(true).Length : 0;
                    if (meshes == 0)
                        continue;

                    int textures = 0;
                    try {
                        textures = CountTexturedMaterials(model);
                    } catch (Exception exception) {
                        ModLogger.Log("[RepairStationDecor] Material inspection failed for " + partID +
                            Environment.NewLine + exception, Types.LoggingLevels.Error);
                    }
                    if (selected == null || textures > selectedTextures) {
                        if (selected != model)
                            DestroyInventoryDecorClone(selected);
                        selected = model;
                        selectedTextures = textures;
                    }
                } catch (Exception exception) {
                    ModLogger.Log("[RepairStationDecor] GameInventory." + methodName + " failed for " +
                        partID + Environment.NewLine + exception, Types.LoggingLevels.Error);
                } finally {
                    if (model != selected)
                        DestroyInventoryDecorClone(model);
                }
            }
            return selected;
        }

        private static void DestroyInventoryDecorClone(GameObject model)
        {
            if (model != null && model.scene.IsValid() &&
                model.name.EndsWith("(Clone)", StringComparison.Ordinal))
                UnityEngine.Object.Destroy(model);
        }

        private static int CountTexturedMaterials(GameObject model)
        {
            int texturedMaterials = 0;
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true)) {
                var materials = renderer.sharedMaterials;
                for (int index = 0; index < materials.Length; ++index) {
                    Material material = materials[index];
                    if (material == null)
                        continue;

                    bool hasColorTexture = false;
                    foreach (string property in material.GetTexturePropertyNames()) {
                        Texture texture = material.GetTexture(property);
                        if (texture == null)
                            continue;
                        if ((property == "_BaseColorMap" || property == "_MainTex") &&
                            texture.width > 4 && texture.height > 4)
                            hasColorTexture = true;
                    }
                    if (hasColorTexture)
                        ++texturedMaterials;
                }
            }
            return texturedMaterials;
        }

        private static void PlacePart(Transform table, string partID,
            Vector3 point, float yaw, string suffix = "", float roll = 0f,
            float pitch = 0f,
            List<UnityEngine.Object> ownedAssets = null,
            Dictionary<Material, string> originalShaderNames = null,
            Color? paintColor = null, bool anchorLeftEnd = false,
            bool chromePaint = false, bool anchorRearEdge = false,
            bool useInventoryModel = false, Quaternion? worldTilt = null)
        {
            string name = "GP_RepairDecor_" + partID + suffix;
            if (table.Find(name) != null)
                return;

            GameObject decor = null;
            useInventoryModel |= partID.StartsWith("steering_wheel_", StringComparison.Ordinal);
            GameObject inventorySource = null;
            try {
                int separator = partID.IndexOf('-');
                bool isBodyPart = separator > 0 &&
                    partID.StartsWith("car_", StringComparison.Ordinal);
                UnityEngine.Object resource;
                if (isBodyPart && useInventoryModel)
                    inventorySource = LoadInventoryDecorModel(partID);

                if (inventorySource != null) {
                    resource = inventorySource;
                } else if (isBodyPart) {
                    var manager = GlobalState.GameManager;
                    var bundleLoader = manager != null ? manager.CarBundleLoader : null;
                    if (bundleLoader == null) {
                        ModLogger.Log("[RepairStationDecor] CarBundleLoader is unavailable: " +
                            partID, Types.LoggingLevels.Warning);
                        return;
                    }

                    string carID = partID.Substring(0, separator);
                    string bodyPartID = partID.Substring(separator + 1);
                    resource = bundleLoader.BodyPart(carID, bodyPartID);
                } else if (useInventoryModel) {
                    inventorySource = LoadInventoryDecorModel(partID);
                    resource = inventorySource;
                    if (resource == null && partID == "tarczaHamulcowa_1")
                        resource = Resources.Load("CarParts/" + partID,
                            Il2CppType.Of<GameObject>());
                } else {
                    resource = Resources.Load("CarParts/" + partID,
                        Il2CppType.Of<GameObject>());
                }
                GameObject source = resource != null ?
                    resource.TryCast<GameObject>() : null;
                if (source == null) {
                    ModLogger.Log("[RepairStationDecor] Model not found: " +
                        partID, Types.LoggingLevels.Warning);
                    return;
                }

                decor = new GameObject(name);
                decor.transform.position = point;
                decor.transform.rotation = (worldTilt ?? Quaternion.identity) *
                    Quaternion.AngleAxis(yaw, Vector3.up) *
                    Quaternion.AngleAxis(pitch, Vector3.right) *
                    Quaternion.AngleAxis(roll, Vector3.forward) *
                    source.transform.localRotation;
                decor.transform.localScale = source.transform.localScale;
                bool copyMaterials = ownedAssets != null && originalShaderNames != null &&
                    !(isBodyPart && inventorySource != null);
                CopyVisualHierarchy(source.transform, decor.transform, ownedAssets,
                    copyMaterials ? new Dictionary<int, Texture>() : null,
                    originalShaderNames, useInventoryModel && !isBodyPart);
                if (partID == "tarczaHamulcowa_1" && suffix == "_lathe")
                    SetCleanDecorCondition(decor);

                Bounds bounds = new Bounds();
                bool hasBounds = false;
                foreach (MeshRenderer renderer in
                    decor.GetComponentsInChildren<MeshRenderer>(true)) {
                    if (isBodyPart && (paintColor.HasValue || chromePaint)) {
                        foreach (Material material in renderer.sharedMaterials) {
                            if (material == null)
                                continue;

                            string materialName = material.name;
                            bool isPaintMaterial = (materialName == "body_paint" ||
                                materialName == "body_paint_plastic" ||
                                materialName == "body_paint_plastic_invert");
                            if (isPaintMaterial && chromePaint)
                                material.name = "body_chrome";
                            else if (isPaintMaterial && paintColor.HasValue &&
                                material.HasProperty("_BaseColor"))
                                material.SetColor("_BaseColor", paintColor.Value);
                        }
                    }
                    if (!hasBounds) {
                        bounds = renderer.bounds;
                        hasBounds = true;
                    } else {
                        bounds.Encapsulate(renderer.bounds);
                    }
                }
                if (!hasBounds) {
                    UnityEngine.Object.Destroy(decor);
                    ModLogger.Log("[RepairStationDecor] No visible meshes: " +
                        partID, Types.LoggingLevels.Warning);
                    return;
                }

                Vector3 anchor = new Vector3(
                    anchorLeftEnd ? bounds.min.x : bounds.center.x,
                    bounds.min.y, bounds.center.z);
                if (anchorRearEdge) {
                    Vector3 forward = Quaternion.AngleAxis(yaw, Vector3.up) * Vector3.forward;
                    float extent = Mathf.Abs(forward.x) * bounds.extents.x +
                        Mathf.Abs(forward.z) * bounds.extents.z;
                    anchor -= forward * extent;
                }
                decor.transform.position += point - anchor;
                decor.transform.SetParent(table, true);
            } catch (Exception exception) {
                if (decor != null)
                    UnityEngine.Object.Destroy(decor);
                ModLogger.Log("[RepairStationDecor] Failed to place " +
                    partID + Environment.NewLine + exception,
                    Types.LoggingLevels.Error);
            } finally {
                DestroyInventoryDecorClone(inventorySource);
            }
        }


        private static void CopyVisualHierarchy(Transform source,
            Transform target, List<UnityEngine.Object> ownedAssets,
            Dictionary<int, Texture> textureCopies,
            Dictionary<Material, string> originalShaderNames, bool copyPropertyBlocks)
        {
            MeshFilter filter = source.GetComponent<MeshFilter>();
            MeshRenderer renderer = source.GetComponent<MeshRenderer>();
            if (filter != null && filter.sharedMesh != null &&
                renderer != null && renderer.enabled) {
                Mesh mesh = filter.sharedMesh;
                var materials = renderer.sharedMaterials;
                if (ownedAssets != null) {
                    mesh = UnityEngine.Object.Instantiate(mesh);
                    ownedAssets.Add(mesh);
                }
                if (textureCopies != null) {
                    for (int index = 0; index < materials.Length; ++index) {
                        if (materials[index] == null)
                            continue;

                        Material material = new Material(materials[index]);
                        ownedAssets.Add(material);
                        Shader shader = materials[index].shader;
                        if (originalShaderNames != null)
                            originalShaderNames.Add(material,
                                shader != null ? shader.name : string.Empty);
                        foreach (string property in material.GetTexturePropertyNames()) {
                            Texture texture = material.GetTexture(property);
                            if (texture == null)
                                continue;

                            int textureId = texture.GetInstanceID();
                            Texture copy;
                            if (!textureCopies.TryGetValue(textureId, out copy)) {
                                copy = UnityEngine.Object.Instantiate(texture);
                                textureCopies.Add(textureId, copy);
                                ownedAssets.Add(copy);
                            }
                            material.SetTexture(property, copy);
                        }
                        materials[index] = material;
                    }
                }

                target.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer visual =
                    target.gameObject.AddComponent<MeshRenderer>();
                visual.sharedMaterials = materials;
                if (copyPropertyBlocks) {
                    var block = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(block);
                    if (!block.isEmpty)
                        visual.SetPropertyBlock(block);
                    for (int index = 0; index < materials.Length; ++index) {
                        renderer.GetPropertyBlock(block, index);
                        if (!block.isEmpty)
                            visual.SetPropertyBlock(block, index);
                    }
                }
                visual.shadowCastingMode = renderer.shadowCastingMode;
                visual.receiveShadows = renderer.receiveShadows;
            }

            for (int index = 0; index < source.childCount; ++index) {
                Transform child = source.GetChild(index);
                if (!child.gameObject.activeSelf)
                    continue;

                GameObject visual = new GameObject(child.name);
                visual.transform.SetParent(target, false);
                visual.transform.localPosition = child.localPosition;
                visual.transform.localRotation = child.localRotation;
                visual.transform.localScale = child.localScale;
                CopyVisualHierarchy(child, visual.transform, ownedAssets, textureCopies,
                    originalShaderNames, copyPropertyBlocks);
            }
        }
    }
}
