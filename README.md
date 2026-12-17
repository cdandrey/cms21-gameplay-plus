# CMS21 Gameplay+

**CMS21 Gameplay+** is a Car Mechanic Simulator 2021 mod focused on gameplay rules,
repairability, warehouse-backed assembly and small gameplay improvements.

- Display name: **CMS21 Gameplay+**
- Short name: **CMS21 Gameplay+**
- Technical name and assembly: `CMS21GameplayPlus`
- DLL: `CMS21GameplayPlus.dll`
- Runtime directory: `Mods\CMS21GameplayPlus\`
- Main configuration: `Mods\CMS21GameplayPlus\CMS21GameplayPlus.cfg`
- Repository name: `cms21-gameplay-plus`
- Questions: `cdandrey@gmail.com` — include `CMS21Gameplay+` in the subject line

## Relationship to QoLmod

CMS21 Gameplay+ is a substantially refactored and reduced derivative of **QoLmod** by
**Meitzi**, originally published at <https://www.nexusmods.com/carmechanicsimulator2021/mods/105>
and licensed under GNU GPL v3. Selected QoLmod feature ideas are retained; the retained and
removed feature lists are summarized in [QoLmod origin](#qolmod-origin).

## Features and settings

All switches below are stored under `[CMS21GameplayPlus.Settings]` in
`CMS21GameplayPlus.cfg`. Displayed names and apply modes are taken from the in-game settings
manifest. The seven minigame bypass switches, `allowPartsTravelWhenVehicleStorageIsFull` and
`brakeLatheProcessingDuration` use `immediate`; the remaining listed switches use `restartGame`.

### Inventory

| In-game setting | Config flag | Default | Detailed behavior |
|---|---|---:|---|
| **Warehouse parts during normal assembly** | `includeWarehousePartsInMountSelection` | `true` | Makes compatible loose parts and complete assemblies from every unlocked warehouse available during normal vehicle and engine assembly, including interior parts, tuned alternatives, engine groups and supported native mount paths. The tire changer, wheel balancer and spring clamp are excluded and controlled by their own switches. |
| **Warehouse parts on wheel machines** | `includeWarehousePartsInWheelStations` | `true` | Makes warehouse rims and compatible tires available while assembling a wheel, complete wheels available while disassembling on the tire changer, and unbalanced complete wheels available on the wheel balancer. The selected warehouse object is removed from its original warehouse only after the machine accepts it. |
| **Warehouse parts on spring clamp** | `includeWarehousePartsInSpringClamp` | `true` | Makes warehouse shock absorbers, springs and caps available while assembling on the spring clamp, and complete supported shock-absorber groups available while disassembling. Multi-stage selections remain tied to the spring-clamp context so this switch can be disabled independently from normal assembly. |

#### Warehouse-backed selection lifecycle

The three warehouse assembly switches share one cache of references to the original objects in
all unlocked warehouses. The cache is built after the garage finishes loading, discarded when
the warehouse window opens and rebuilt after that window closes. When all three switches are
`false`, the cache is not built, scanned or updated.

Normal vehicle and engine lookups use temporary combined result lists. Machine-specific paths
expose only the required references for the duration of the native station operation. Cancelling
a selection leaves warehouse contents unchanged; a successful operation redirects the game's
normal `Inventory.Delete` or `DeleteGroup` call to the exact source warehouse and removes the
same object from the cache.

CMS21 Gameplay+ has no required dependency on CMS21 UI+. When UI+ is present, an optional
integration notification keeps UI+'s owned-part cache synchronized after a warehouse object is
consumed; absence of UI+ is a no-op.

#### Repairability configuration

`modifyRepairGroups` controls only the repair-group overrides from `Repairability.cfg`. It defaults
to `true` and requires a game restart when changed. When disabled, CMS21 Gameplay+ leaves the
game's repair-group values unchanged; repair-station routing still follows an enabled
`Repairability.cfg`.

When the repairability file itself is enabled, `Repairability.cfg` can assign parts to an
implemented repair station through its `RepairStation...` groups. When `modifyRepairGroups` is
also enabled, it can additionally:

- assign exact reserved repair groups;
- mark listed parts as non-repairable;
- apply one repair-group modifier to every non-priority part in a functional group;
- leave a functional group on its vanilla repair groups by setting its modifier to `-1`.

For functional groups, `repairGroup = -1` disables that group's modifier and keeps each part's
default game value, `0` forces the whole group to non-repairable, and `1..7` forces the whole
group to the selected repair group. `NonRepairable` and exact `Repairability1..Repairability6`
entries have higher priority and are therefore not changed by a functional-group modifier.

The file is applied after game part data becomes available. Because it updates the effective game
repair groups, other systems that read those groups can observe the resulting repairability
without requiring a direct dependency on CMS21 Gameplay+.

`RepairStationLathe` routes listed parts to the brake lathe. Exhaust system parts and fuel tanks
are repaired at the chassis repair workbench. The welder retains its native position and functions.
Parts not listed in an implemented repair-station group use the normal repair table by default.
Station assignment does not make a non-repairable part repairable; repairability and required
skills are still evaluated separately. Station routing and decor require both
`specializedRepairSkills` and `specializedRepairStations`. Disabling either switch restores
the native repair-station layout and brake-lathe part selection after restarting the game.
Repair-group modifiers and brake-lathe processing duration remain independent settings.

#### Repair skills

When `specializedRepairSkills` is enabled, CMS21 Gameplay+ replaces the six slots of the native
walking-speed skill with Welder, Turner, Electrician, Composite Specialist, Glazier and Tailor.
The skill column is shown top-to-bottom as Tailor, Glazier, Composite Specialist, Electrician,
Turner and Welder. All six specializations are independent, cost 8 skill points each by default
and can be learned in any order. The Skills settings group allows changing each specialization cost
individually, as well as the six Sharp Eye level costs (default 1–6 points). All skill
costs are limited to 1–255 points. With CMS21 Settings+, the three skill sections
expand independently and each Jeweler level displays its cost and reduction in one row.

`modifiedJewelerSkill` replaces the native part-removal skill with six Jeweler levels when
repair specializations and specialized repair stations are enabled. Each level has a configurable
skill point cost (default 1–6) and an additional minimum repair-condition reduction (default
1 percentage point). Levels 1–4 allow 1–2 percentage points of reduction, and levels 5–6
allow 1–3. Reductions from unlocked levels are cumulative, up to 14 percentage points
(1% remaining with the native 15% threshold). Condition indicators using the native
condition-color mapping show newly repairable condition values in orange, including
inventory and junkyard item cards. All specialized repair stations, including the brake lathe,
use the same eligibility rules for configured repairability, station routing, displayed condition
(the lower of condition and dent values), skills and equipment. These rules also gate starting
repair. Disabling Jeweler restores the native
part-removal skill. Settings are applied
when the next gameplay location is loaded.

`Repairability.cfg` is evaluated per part when game data is initialized. `NonRepairable` has
absolute priority; overlapping `Repairability1..Repairability6` entries use the highest level. A
functional group is evaluated only when the part is absent from `NonRepairable` and every explicit
`Repairability1..Repairability6` group; `repairGroup = -1` then keeps the vanilla `RepairGroup`.
Repair specialization groups are evaluated independently and their requirements accumulate when the
same part ID is listed in more than one specialization.
Parts that do not meet the resulting Restorer level or every required specialization remain visible
in the native repair list as locked entries, with only the missing requirements listed below the
native upgrade warning and on the corresponding repair card. Parts requiring Welder or Turner also
require the corresponding purchased equipment. A purchased repair station can be opened regardless
of skills; its decor appears when at least one of its configured parts meets all skill and auxiliary
equipment requirements.

The removed walking-speed progression is replaced by `walkingSpeedLevel` only while specialized
repair skills are enabled. The default is `Level6`; `Level0` keeps the saved native walking-speed
progression. Settings changed from the Mods menu are reloaded when the next gameplay location is
entered, so restarting the game is not required. CMS21 Gameplay+ owns the native repair-window
lock state and missing-requirement text. It exposes the part's required specialization indicator
paths and current restoration availability for optional CMS21 UI+ presentation. Missing-requirement
lock text remains owned by Gameplay+.

#### Part tuning at the scrap workbench

The scrap workbench has a third **Part tuning** tab alongside the native scrapping and scrap-upgrade
pages. The tab is available when `specializedRepairSkills` is enabled, all six repair
specializations have been unlocked, and Restorer has reached level 6. Until then, the tab shows
which requirements are missing.

Part tuning accepts eligible 100%-condition untuned inventory parts for which a tuned variant is
available. The part remains in the inventory until the minigame is completed; successful tuning
replaces it with the chosen tuned variant. The standalone minigame has 20 segments with randomly
placed quality (green) and perfect (blue) bonus zones. Stopping on an ordinary segment gives the
base tuned-part bonus; stopping on a quality or perfect segment multiplies that bonus according to
`partTuningBonusLevel`. With multiple tuned variants, the arrows select which variant to create.

The credit cost is based on the positive price difference between the tuned and original parts.
`partTuningCreditCost` sets the factor to 0.5 / 1 / 2. Material cost is calculated as a percentage
of that credit cost, controlled by `partTuningMaterialCost` (1% / 5% / 10%). Both costs are rounded
up to whole units and have a minimum of 1. The preview and actual payment use the same rules.

The base bonus is unchanged for an ordinary result (x1). Quality and perfect results use the
multipliers configured by `partTuningBonusLevel`. These multipliers apply to the tuned-part bonus,
not to the price or material cost. The new settings are loaded when configuration is reloaded after
returning from the Mods menu to gameplay (or after restarting the game).

#### Repairability classification policy

The custom table is intended to make repairability follow the physical role of a part rather than
to make the game uniformly easier. The classification uses these rules:

- **Consumables and normal replacement items stay non-repairable.** Parts whose real service
  procedure is replacement rather than restoration are treated as consumables. This includes
  friction and sealing elements, filters, belts, gaskets and seals, bearings, glass, lamps, small
  rubber parts, clips and clamps, fuses and relays, and other comparable wear or one-time-use
  items. A part does not become repairable merely because it is made of metal.
- **Sealed or non-serviceable assemblies are non-repairable when replacement is the plausible
  workshop action.** Selected electronic, electrical, hydraulic and accessory assemblies are
  explicitly forced to group `0` when the configured rules treat the complete unit as something
  that should be replaced rather than rebuilt at the game's repair bench.
- **Substantial rigid components may be made repairable when restoration is plausible.** Cast,
  forged, machined or fabricated parts such as engine structural components, suspension arms and
  hubs, serviceable covers and brackets, manifolds and exhaust components can be assigned to the
  repair group that best matches the game's repair mechanics. Metal water-pump and fan pulleys
  are treated as serviceable rigid components and are explicitly assigned to repair group `4`.
- **Material and function matter more than the wording of the part name.** Two parts both called
  a cover, housing or bracket do not have to share the same result when one is a serviceable metal
  component and the other is a disposable, plastic, decorative or protective piece. The same
  distinction is used for hoses, reservoirs, tensioners and similar mixed categories.
- **Equivalent parts are kept consistent across engine and vehicle variants.** When several IDs
  represent the same physical type of component, they should normally receive the same treatment.
  Exceptions are deliberate and should reflect a real difference in construction or function,
  not the vehicle on which the part happens to appear.
- **Vanilla repairability is preserved when a functional modifier is disabled.** A functional
  group with `repairGroup = -1` leaves every non-priority part on its default game value. Values
  `0..7` are deliberate whole-group overrides, so already repairable parts are reassigned as well.
  Exact `Repairability1..Repairability6` entries and `NonRepairable` remain higher-priority
  per-part overrides. The leaf-spring pad and U-bolt are kept in `Repairability1`, preserving their
  vanilla repair group `1` even though `SuspensionArmsAndHubs` uses modifier `3`.
- **Repair-group numbers are Restorer requirements, not specialization identifiers.** `0` means
  non-repairable. A non-zero value is the Restorer level required by the normal repair flow; repair
  specialization is determined separately from the specialized group that contains the part.

The practical default for an uncertain functional group is therefore `repairGroup = -1`: keep
the game's original behavior until the parts can be classified confidently by construction,
service role and consistency with equivalent parts.

### Sharp Eye examination

Selecting Examine Mode activates the Gameplay+ **Sharp Eye** implementation immediately in the
garage, junkyard and barns. The original per-part examination raycast, mouse-over handling and
examination action are suppressed; the
game mode is retained only as the camera/lifecycle shell for the replacement. At skill level 0 all
inspection systems are hidden, the vehicle frame remains visible, the unavailable-skill message is
shown in the central system-name area, and the `Tab` system table is disabled.

From level 1, the visual layer shows only parts whose systems are available at the current Sharp Eye
skill level. Installed available parts are white until examined and then use their condition color.
Physically missing available parts are shown as 70% transparent white previews and become light blue
after examination. Service-only visuals do not count as examination steps: reservoir/servo/radiator
caps follow their owning assembly, the oil drain plug follows the oil pan, and `bagnet_1` /
`korekOleju_1` follow the engine block on every engine that uses those service parts.

Hover selection is resolved directly from the mouse ray against visible Sharp Eye parts and does not
depend on the character's distance from the system. When several systems overlap the body has the
lowest priority and is selected only when no inspection system is under the pointer. The hovered
system supplies the displayed name, progress counter and outline target. Hold the left mouse button
to examine it, hold `Left Alt` to reset that target, hold `Space` to reset the vehicle inspection, and
press `Tab` to show or hide the systems table. The table lists each system in inspection order, shows
its **Available / total** part count and completion percentage, and keeps the compact number/count
columns visually unobtrusive. At skill levels 1-6 a top panel beside the Examine Mode badge shows
the vehicle name and total inspection percentage across all inspectable parts; its background follows
the actual text width instead of reserving a fixed-width block. Examination hold time is
0.95/0.85/0.75/0.60/0.45/0.25 seconds at Sharp Eye levels 1-6. Examine Mode also exits
when the active vehicle
leaves the camera view or the player moves beyond the reduced proximity limit. Exhaust and downpipe
systems become available at level 3.
Loaded-vehicle object caches are invalidated when the loaded vehicle root is destroyed or replaced.
Temporarily inactive vehicle roots are not treated as removed. Inspection reads the native examined
flags directly for mechanical parts. Body parts use a nine-character bit mask in the live CarPart's
AdditionalString: bit 0 belongs to UI+ job marking, bit 1 records examination, and bits 2-8 record
condition in whole percent, least significant bit first. Invalid examination data or a changed
installed body-part condition requires examination again. A body part successfully mounted from
the inventory is immediately marked as examined with its installed condition. The body-part hover card
also covers seats, rear benches and steering wheels, including the interior assembly/disassembly modes.
The same body-part hover card is available in Sharp Eye body and interior views and when hovering
examined exterior or interior parts from outside the car in the garage, junkyard and barns.
Free-view mechanical inspection and the Expert examination requirement are preserved.
Body examination data is stored per profile in the mod's `user data` JSON file, keyed by factory
license plate, model, configuration and physical part slot. Examination is restored after vehicle
reconstruction or a restart; the UI+ marking bit is preserved. No game save format or load/save
method is changed. The hold timer belongs to the active
inspection action, not the vehicle.

The shopping list uses examined parts available at the current Sharp Eye level. Add problematic
parts selects parts below the average condition of examined installed parts (body, interior and
mechanical), minus 20% of that average (margin rounded up to whole percent), regardless of job
requirements. Expert mode also displays Sharp Eye inspection and shopping list feedback without
restoring the general game hints. Both shopping list actions include discovered missing configured
parts in all inspection views, independently of their condition. Compatible 100% parts already available in
the player inventory or unlocked warehouses are deducted before anything is added. Rims and tires
keep their exact wheel dimensions, and entries already present in the current shopping list are not
duplicated.

### Jobs and controls

| In-game setting | Config flag | Default | Detailed behavior |
|---|---|---:|---|
| **Bypass part repair minigame** | `bypassPartRepairMinigame` | `false` | Automatically completes the part-repair minigame after it starts. |
| **Bypass wheel balancing minigame** | `bypassWheelBalanceMinigame` | `false` | Marks the wheel as balanced and closes the balancing minigame. |
| **Bypass wheel alignment minigame** | `bypassWheelAlignmentMinigame` | `false` | Sets all four wheel-alignment values to the successful position and closes the minigame. |
| **Bypass headlamp alignment minigame** | `bypassHeadlampAlignmentMinigame` | `false` | Sets both headlamp-alignment values to the successful position and closes the minigame. |
| **Bypass auction minigame** | `bypassAuctionMinigame` | `false` | Automatically performs bidding until the auction finishes. |
| **Bypass carburetor tuning minigame** | `bypassCarburetorTuningMinigame` | `false` | Completes carburetor tuning after the first tuning adjustment. |
| **Bypass ECU tuning minigame** | `bypassEcuTuningMinigame` | `false` | Completes ECU tuning after the first tuning adjustment. |
| **Enable part repairability modifiers** | `modifyRepairGroups` | `true` | Applies the repair-group overrides from `Repairability.cfg`. Disabling it leaves the game repair groups unchanged; repair-station routing is controlled separately. |
| **Modified Sharp Eye skill** | `modifiedSharpEyeSkill` | `true` | Enables the Gameplay+ Sharp Eye replacement, custom inspection progression and part specifications. Disabling it keeps the native Sharp Eye behavior. |
| **Repair specializations** | `specializedRepairSkills` | `true` | Replaces the native walking-speed skill slots with six independent repair specializations and applies their part requirements from `Repairability.cfg`. |
| **Part tuning credit cost** | `partTuningCreditCost` | `Cheap` | Cheap (50%), Standard (100%), Expensive (200%) of the tuned-minus-original price difference. |
| **Part tuning material cost** | `partTuningMaterialCost` | `Medium` | Low (1%), Medium (5%), High (10%) of the calculated credit cost, rounded up to whole scrap units. |
| **Part tuning bonuses** | `partTuningBonusLevel` | `Small` | Quality / perfect multipliers: Small (x1.25 / x1.5), Medium (x1.5 / x2), Large (x2 / x3). An ordinary result remains x1. |
| **Walking speed level** | `walkingSpeedLevel` | `Level6` | Used only while `specializedRepairSkills` is enabled. `Level0` keeps the saved native walking-speed progression; `Level1..Level6` use the selected fixed level. Changes apply on the next gameplay-location load without restarting the game. |
| **Brake lathe processing duration** | `brakeLatheProcessingDuration` | `Medium` | Selects the processing duration: Off (immediate repair), Fast (4×1 s), Medium (4×2 s), Slow (4×3 s), or Default (native 4×5 s). |

For animated brake-lathe modes, the loop sound starts fading during the final second. Extra gear, pulley and flywheel models are aligned to the spindle axis and scaled for brake-lathe display, with cutter travel and the processing ring matched to their diameter. The processing ring is hidden when the repair cycle finishes. `Off` completes the repair immediately without running the processing animation or loop sound.

When specialized repair stations are active, the brake-lathe part list is driven by `RepairStationLathe` in `Repairability.cfg`. Native and additional lathe parts use the same eligibility rules as the other repair stations. Parts with missing skill or equipment requirements remain visible as locked entries. Otherwise the native part list is unchanged. The hard-coded category switches previously used for drums, gears, flywheels and pulleys are no longer used.

### Interface and state

| In-game setting | Config flag | Default | Detailed behavior |
|---|---|---:|---|
| **Remember garage doors** | `rememberGarageDoorState` | `true` | Stores and restores the open/closed state of the seven vanilla garage, paint-shop and office doors for the active profile. It intentionally does not restore the removed `Gate_fun` teleport or `busDoorHelper` behavior. |

### Locations and garage

| In-game setting | Config flag | Default | Detailed behavior |
|---|---|---:|---|
| **Maximum junkyard cars** | `junkyardVehicleMaximumCars` | `false` | Forces the junkyard generator's vehicle percentage to 100% when a junkyard visit is generated, producing the game's maximum intended car count for that location. |
| **Expanded auction pools** | `expandedAuctionCarPool` | `false` | Expands the normal and salvage auction generation ranges to 300–450 vehicles. This can materially increase loading time and memory use, so the setting is disabled by default. |
| **Allow parts travel with full vehicle storage** | `allowPartsTravelWhenVehicleStorageIsFull` | `true` | Allows travel to the Junkyard and Barn when the only blocking map problem is the lack of a free vehicle-storage slot. For those two destinations the storage-capacity warning is suppressed and the normal drive action remains available. Other destination restrictions and other map problems are left unchanged. |
| **Relocate engine hoist** | `relocateEngineHoistNearStand` | `false` | In the normal garage, moves the vanilla engine hoist beside the engine stand after the relevant scene object becomes available. Other locations and custom hoists are not changed. |

## In-game mod settings

The mod provides `configs/CMS21GameplayPlus.ui-settings.json` for the shared in-game mod
settings interface supplied by CMS21 Settings+. Integration is declarative: CMS21 Gameplay+ does not
reference `CMS21SettingsPlus.dll`, implement an interface or expose a provider class. CMS21 Settings+ reads
the manifest and the declared TOML configuration file without calling into the Gameplay+ DLL.

The manifest contains its own English and Russian setting names and descriptions. If CMS21 Settings+
is not installed, CMS21 Gameplay+ continues to use `CMS21GameplayPlus.cfg` normally.

`applyMode` is descriptive: CMS21 Settings+ writes the configuration but does not notify, reload or
invoke CMS21 Gameplay+.

## Configuration and runtime files

Current templates and UI manifest:

- `configs/CMS21GameplayPlus.cfg` — primary feature switches;
- `configs/CMS21GameplayPlus.ui-settings.json` — in-game settings groups, labels and metadata;
- `configs/Repairability.cfg` — custom repairability groups and overrides;
- `configs/SharpEyeInspection.cfg` — Sharp Eye inspection levels and per-level speed bonuses.
- `resources/SkillIndicators/*.png` — icons for the six repair specializations and six Jeweler levels.

At runtime they are installed under:

```text
<Game>\Mods\CMS21GameplayPlus\
```

`ProfileMemory.dat` is generated in that directory and stores only profile-specific garage-door
state. `CMS21GameplayPlus.cfg.bak` can exist temporarily when the configuration is saved through
the CMS21 Settings+ Mods menu and contains the previous configuration. It is deleted when the Mods
menu closes, but can remain after an abnormal termination. Do not commit or package either
generated file.

## QoLmod origin

CMS21 Gameplay+ retains the following feature concepts from QoLmod by **Meitzi**:

- minigame bypasses: `bypassPartRepairMinigame`, `bypassWheelBalanceMinigame`,
  `bypassWheelAlignmentMinigame`, `bypassHeadlampAlignmentMinigame`,
  `bypassAuctionMinigame`, `bypassCarburetorTuningMinigame`,
  `bypassEcuTuningMinigame`;
- brake-drum repair on the brake lathe;
- maximum junkyard vehicle generation and expanded auction pools:
  `junkyardVehicleMaximumCars`, `expandedAuctionCarPool`;
- garage-door state persistence: `rememberGarageDoorState`;
- engine-hoist relocation: `relocateEngineHoistNearStand`.

Warehouse-backed assembly, `Repairability.cfg` rules and travel to parts locations with full
vehicle storage are CMS21 Gameplay+ features rather than retained QoLmod features.

## Repository layout

```text
cms21-gameplay-plus/
├─ configs/
│  ├─ CMS21GameplayPlus.cfg
│  ├─ CMS21GameplayPlus.ui-settings.json
│  ├─ Repairability.cfg
│  └─ SharpEyeInspection.cfg
├─ resources/
│  └─ SkillIndicators/
├─ libs/                    # local reference DLLs, not tracked by Git
├─ scripts/
│  ├─ build.ps1
│  ├─ build-install.ps1
│  └─ restore-libs.ps1
├─ src/
│  ├─ Features/
│  ├─ Infrastructure/
│  ├─ Config.cs
│  └─ Main.cs
├─ CMS21GameplayPlus.csproj
├─ LICENSE.md
├─ README-install.md
└─ README.md
```

## Build

Requirements:

- Windows;
- .NET Framework 4.7.2 Developer Pack;
- Visual Studio Build Tools/MSBuild;
- game, Unity, MelonLoader, Tomlet and Harmony assemblies in `libs`.

### Restoring reference libraries

The DLL files under `libs` are local development dependencies and are not tracked by Git.
Restore them from the installed game and MelonLoader directories:

```powershell
.\scripts\restore-libs.ps1 `
    -GamePath "D:\SteamLibrary\steamapps\common\Car Mechanic Simulator 2021"
```

The script reads the required `libs\*.dll` entries from `CMS21GameplayPlus.csproj`, creates the
`libs` directory when necessary and preserves existing DLLs unless `-Force` is used. It also
validates the game layout and reports the selected source path and assembly version for each
restored DLL.

### Compiling and installing

From the repository root:

```powershell
.\scripts\build.ps1 -Target Rebuild -Configuration Release
```

Build, create the explicit install payload and install it:

```powershell
.\scripts\build-install.ps1
```

A destination can be supplied directly:

```powershell
.\scripts\build-install.ps1 `
    -Destination "D:\SteamLibrary\steamapps\common\Car Mechanic Simulator 2021"
```

See `README-install.md` for accepted destination paths and installation behavior.

## Licence

GNU General Public License v3.0. See `LICENSE.md`.
