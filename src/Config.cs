using System;

#if NET6_0_OR_GREATER
using Il2Cpp;
#else
using CMS;
#endif

namespace Cms21GameplayPlus
{
    public enum BrakeLatheProcessingDuration
    {
        Off = 0,
        Fast = 1,
        Medium = 2,
        Slow = 3,
        Default = 5,
    }

    public enum WalkingSpeedLevel
    {
        Level0 = 0,
        Level1 = 1,
        Level2 = 2,
        Level3 = 3,
        Level4 = 4,
        Level5 = 5,
        Level6 = 6,
    }

    public enum PartTuningCreditCostLevel
    {
        Cheap,
        Standard,
        Expensive,
    }

    public enum PartTuningMaterialCostLevel
    {
        Low,
        Medium,
        High,
    }

    public enum PartTuningBonusLevel
    {
        Small,
        Medium,
        Large,
    }

    public sealed class Settings
    {
        [Tomlet.Attributes.TomlInlineComment("Skip the part-repair minigame")]
        public bool bypassPartRepairMinigame = false;
        [Tomlet.Attributes.TomlInlineComment("Skip the body-part-repair minigame")]
        public bool bypassBodyRepairMinigame = false;
        [Tomlet.Attributes.TomlInlineComment("Skip the wheel-balancing minigame")]
        public bool bypassWheelBalanceMinigame = false;
        [Tomlet.Attributes.TomlInlineComment("Skip the wheel-alignment minigame")]
        public bool bypassWheelAlignmentMinigame = false;
        [Tomlet.Attributes.TomlInlineComment("Skip the headlamp-alignment minigame")]
        public bool bypassHeadlampAlignmentMinigame = false;
        [Tomlet.Attributes.TomlInlineComment("Skip the auction minigame")]
        public bool bypassAuctionMinigame = false;
        [Tomlet.Attributes.TomlInlineComment("Skip the carburetor-tuning minigame")]
        public bool bypassCarburetorTuningMinigame = false;
        [Tomlet.Attributes.TomlInlineComment("Skip the ECU-tuning minigame")]
        public bool bypassEcuTuningMinigame = false;
        [Tomlet.Attributes.TomlInlineComment("Apply Repairability.cfg changes to game repair groups")]
        public bool modifyRepairGroups = true;
        [Tomlet.Attributes.TomlInlineComment("Enable the modified Sharp Eye skill and custom inspection system")]
        public bool modifiedSharpEyeSkill = true;
        [Tomlet.Attributes.TomlInlineComment("Enable repair specializations and their part requirements")]
        public bool specializedRepairSkills = true;
        [Tomlet.Attributes.TomlInlineComment("Enable the Jeweler skill (requires specialized repair skills and stations)")]
        public bool modifiedJewelerSkill = true;
        [Tomlet.Attributes.TomlInlineComment("Sharp Eye level 1 skill point cost")]
        public int sharpEyeLevel1Cost = 1;
        [Tomlet.Attributes.TomlInlineComment("Sharp Eye level 2 skill point cost")]
        public int sharpEyeLevel2Cost = 2;
        [Tomlet.Attributes.TomlInlineComment("Sharp Eye level 3 skill point cost")]
        public int sharpEyeLevel3Cost = 3;
        [Tomlet.Attributes.TomlInlineComment("Sharp Eye level 4 skill point cost")]
        public int sharpEyeLevel4Cost = 4;
        [Tomlet.Attributes.TomlInlineComment("Sharp Eye level 5 skill point cost")]
        public int sharpEyeLevel5Cost = 5;
        [Tomlet.Attributes.TomlInlineComment("Sharp Eye level 6 skill point cost")]
        public int sharpEyeLevel6Cost = 6;
        public int welderSkillCost = 8;
        public int turnerSkillCost = 8;
        public int electricianSkillCost = 8;
        public int compositeSkillCost = 8;
        public int glazierSkillCost = 8;
        public int tailorSkillCost = 8;
        [Tomlet.Attributes.TomlInlineComment("Jeweler level 1 skill point cost")]
        public int jewelerLevel1Cost = 1;
        [Tomlet.Attributes.TomlInlineComment("Jeweler level 1 additional repair threshold reduction in percentage points")]
        public int jewelerLevel1Reduction = 1;
        [Tomlet.Attributes.TomlInlineComment("Jeweler level 2 skill point cost")]
        public int jewelerLevel2Cost = 2;
        [Tomlet.Attributes.TomlInlineComment("Jeweler level 2 additional repair threshold reduction in percentage points")]
        public int jewelerLevel2Reduction = 1;
        [Tomlet.Attributes.TomlInlineComment("Jeweler level 3 skill point cost")]
        public int jewelerLevel3Cost = 3;
        [Tomlet.Attributes.TomlInlineComment("Jeweler level 3 additional repair threshold reduction in percentage points")]
        public int jewelerLevel3Reduction = 1;
        [Tomlet.Attributes.TomlInlineComment("Jeweler level 4 skill point cost")]
        public int jewelerLevel4Cost = 4;
        [Tomlet.Attributes.TomlInlineComment("Jeweler level 4 additional repair threshold reduction in percentage points")]
        public int jewelerLevel4Reduction = 1;
        [Tomlet.Attributes.TomlInlineComment("Jeweler level 5 skill point cost")]
        public int jewelerLevel5Cost = 5;
        [Tomlet.Attributes.TomlInlineComment("Jeweler level 5 additional repair threshold reduction in percentage points")]
        public int jewelerLevel5Reduction = 1;
        [Tomlet.Attributes.TomlInlineComment("Jeweler level 6 skill point cost")]
        public int jewelerLevel6Cost = 6;
        [Tomlet.Attributes.TomlInlineComment("Jeweler level 6 additional repair threshold reduction in percentage points")]
        public int jewelerLevel6Reduction = 1;
        [Tomlet.Attributes.TomlInlineComment("Credit cost for part tuning, based on the tuned and original part price difference")]
        public PartTuningCreditCostLevel partTuningCreditCost = PartTuningCreditCostLevel.Cheap;
        [Tomlet.Attributes.TomlInlineComment("Material cost for part tuning, as a percentage of its credit cost")]
        public PartTuningMaterialCostLevel partTuningMaterialCost = PartTuningMaterialCostLevel.Medium;
        [Tomlet.Attributes.TomlInlineComment("Quality and perfect part tuning bonus multipliers")]
        public PartTuningBonusLevel partTuningBonusLevel = PartTuningBonusLevel.Small;
        [Tomlet.Attributes.TomlInlineComment("Split repairable parts between specialized garage repair stations")]
        public bool specializedRepairStations = true;
        [Tomlet.Attributes.TomlInlineComment("Walking-speed level used while specialized repair skills are enabled; Level0 keeps the native saved progression")]
        public WalkingSpeedLevel walkingSpeedLevel = WalkingSpeedLevel.Level6;
        [Tomlet.Attributes.TomlInlineComment("Brake-lathe processing duration")]
        public BrakeLatheProcessingDuration brakeLatheProcessingDuration =
            BrakeLatheProcessingDuration.Medium;
        [Tomlet.Attributes.TomlInlineComment("Force the junkyard generator to use its maximum car percentage")]
        public bool junkyardVehicleMaximumCars = false;
        [Tomlet.Attributes.TomlInlineComment("Expand normal and salvage auction pools")]
        public bool expandedAuctionCarPool = false;
        [Tomlet.Attributes.TomlInlineComment("Remember the seven vanilla garage, paint-shop and office doors")]
        public bool rememberGarageDoorState = true;
        [Tomlet.Attributes.TomlInlineComment("Include warehouse parts during normal vehicle and engine assembly")]
        public bool includeWarehousePartsInMountSelection = true;
        [Tomlet.Attributes.TomlInlineComment("Include warehouse parts on the tire changer and wheel balancer")]
        public bool includeWarehousePartsInWheelStations = true;
        [Tomlet.Attributes.TomlInlineComment("Include warehouse parts on the spring clamp")]
        public bool includeWarehousePartsInSpringClamp = true;
        [Tomlet.Attributes.TomlInlineComment("Allow travel to the junkyard and barns when vehicle storage is full")]
        public bool allowPartsTravelWhenVehicleStorageIsFull = true;
        [Tomlet.Attributes.TomlInlineComment("Relocate the engine hoist next to the engine stand")]
        public bool relocateEngineHoistNearStand = false;

        internal int[] GetSharpEyeCosts()
        {
            return new[] {
                sharpEyeLevel1Cost, sharpEyeLevel2Cost,
                sharpEyeLevel3Cost, sharpEyeLevel4Cost,
                sharpEyeLevel5Cost, sharpEyeLevel6Cost
            };
        }

        internal int[] GetSpecializationCosts()
        {
            return new[] {
                welderSkillCost, turnerSkillCost,
                electricianSkillCost, compositeSkillCost,
                glazierSkillCost, tailorSkillCost
            };
        }

        internal int[] GetJewelerCosts()
        {
            return new[] {
                jewelerLevel1Cost, jewelerLevel2Cost,
                jewelerLevel3Cost, jewelerLevel4Cost,
                jewelerLevel5Cost, jewelerLevel6Cost
            };
        }

        internal int[] GetJewelerReductions()
        {
            return new[] {
                jewelerLevel1Reduction, jewelerLevel2Reduction,
                jewelerLevel3Reduction, jewelerLevel4Reduction,
                jewelerLevel5Reduction, jewelerLevel6Reduction
            };
        }
    }

    public static class GlobalConfig
    {
        public static readonly string cfgFile = @"Mods\CMS21GameplayPlus\CMS21GameplayPlus.cfg";
        public static readonly string cfgProfile = @"Mods\CMS21GameplayPlus\ProfileMemory.dat";
        public static readonly string cfgRepairability = @"Mods\CMS21GameplayPlus\Repairability.cfg";
        public static readonly string cfgSharpEyeInspection = @"Mods\CMS21GameplayPlus\SharpEyeInspection.cfg";
    }

    public static class GlobalState
    {
        public static bool IsGarageSceneActive;
        public static bool IsJunkyardSceneActive;
        public static bool IsBarnSceneActive;
        public static int LoadedProfileId;
        public static GameManager GameManager;
    }

    public static class Types
    {
        public enum LoggingLevels { Normal, NormalClean, Debug, PlayerLog, Warning, Error }

        public sealed class ProfileMemoryData
        {
            [Tomlet.Attributes.TomlInlineComment("There should be no reason to edit this file manually")]
            public string lastCMS21GameplayPlusVersion = string.Empty;
            public ProfileState[] profileStates;
        }

        public sealed class ProfileState
        {
            public bool garageDoorLeftWasOpen;
            public bool garageDoorRightWasOpen;
            public bool paintShopDoorRightWasOpen;
            public bool paintShopDoorLeftWasOpen;
            public bool paintShopDoorSmallWasOpen;
            public bool officeDoorLeftWasOpen;
            public bool officeDoorRightWasOpen;
        }
    }
}
