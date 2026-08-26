using System;
using System.Collections.Generic;
using System.IO;
using Tomlet;

namespace Cms21GameplayPlus
{
    public sealed class SharpEyeInspectionFileConfig
    {
        public float inspectionTimeBonusLevel1 = 0.05f;
        public float inspectionTimeBonusLevel2 = 0.10f;
        public float inspectionTimeBonusLevel3 = 0.10f;
        public float inspectionTimeBonusLevel4 = 0.15f;
        public float inspectionTimeBonusLevel5 = 0.15f;
        public float inspectionTimeBonusLevel6 = 0.20f;
        public bool enabled = true;
        public SharpEyeInspectionFileGroup[] Group;
    }

    public sealed class SharpEyeInspectionFileGroup
    {
        public string name;
        public int inspectionLevel;
        public string[] partIDs;
    }

    internal static class SharpEyeInspectionRules
    {
        private static readonly Dictionary<string, int> PartLevels =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly float[] TimeBonuses = new float[] {
            0f, 0.05f, 0.10f, 0.10f, 0.15f, 0.15f, 0.20f
        };
        private static bool loadAttempted;

        internal static void Load()
        {
            if (loadAttempted)
                return;
            loadAttempted = true;
            PartLevels.Clear();

            if (!File.Exists(GlobalConfig.cfgSharpEyeInspection)) {
                return;
            }

            try {
                SharpEyeInspectionFileConfig config =
                    TomletMain.To<SharpEyeInspectionFileConfig>(
                        TomlParser.ParseFile(GlobalConfig.cfgSharpEyeInspection));
                if (config == null)
                    return;

                TimeBonuses[1] = NormalizeTimeBonus(
                    config.inspectionTimeBonusLevel1, 0.05f);
                TimeBonuses[2] = NormalizeTimeBonus(
                    config.inspectionTimeBonusLevel2, 0.10f);
                TimeBonuses[3] = NormalizeTimeBonus(
                    config.inspectionTimeBonusLevel3, 0.10f);
                TimeBonuses[4] = NormalizeTimeBonus(
                    config.inspectionTimeBonusLevel4, 0.15f);
                TimeBonuses[5] = NormalizeTimeBonus(
                    config.inspectionTimeBonusLevel5, 0.15f);
                TimeBonuses[6] = NormalizeTimeBonus(
                    config.inspectionTimeBonusLevel6, 0.20f);

                if (!config.enabled) {
                    return;
                }

                SharpEyeInspectionFileGroup[] groups = config.Group ??
                    new SharpEyeInspectionFileGroup[0];
                for (int groupIndex = 0; groupIndex < groups.Length;
                    groupIndex++) {
                    SharpEyeInspectionFileGroup group = groups[groupIndex];
                    if (group == null || group.inspectionLevel < 1 ||
                        group.inspectionLevel > 6) {
                        continue;
                    }
                    string[] ids = group.partIDs ?? new string[0];
                    for (int idIndex = 0; idIndex < ids.Length; idIndex++) {
                        string id = ids[idIndex];
                        if (string.IsNullOrWhiteSpace(id))
                            continue;
                        id = id.Trim();
                        if (PartLevels.ContainsKey(id)) {
                            continue;
                        }
                        PartLevels.Add(id, group.inspectionLevel);
                    }
                }
            } catch {
                PartLevels.Clear();
            }
        }

        internal static float GetTimeBonus(int level)
        {
            if (!loadAttempted)
                Load();
            if (level < 1 || level >= TimeBonuses.Length)
                return 0f;
            return TimeBonuses[level];
        }

        internal static bool TryGetLevel(string partId, out int level)
        {
            if (!loadAttempted)
                Load();
            if (string.IsNullOrWhiteSpace(partId)) {
                level = 0;
                return false;
            }
            return PartLevels.TryGetValue(partId.Trim(), out level);
        }

        private static float NormalizeTimeBonus(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return fallback;
            return Math.Max(0f, value);
        }
    }
}
