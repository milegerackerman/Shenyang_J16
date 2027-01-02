# Changelog — Shenyang J-16 Strike Flanker

## [1.6.1] — 2027-01-02
### AI Stability, Takeoff & Tactical Altitude Overhaul (Plugin v15.20 → v15.23)
- **Complete AI Taxi & Takeoff Overhaul (Zero Runway Spins / Overweight Bricks / Climbout Overshoot)**:
  - Restored KR-67-calibrated `ControlsFilter.FlyByWire` baseline for AI (`yawTightness = 0.95`, `rollTightness = 0.22`, `maxRollAngularVel = 8.5`, `gLimitPositive = 8.5G`, `alphaLimiter = 23°`), eliminating runway fishtailing and roll-over ejections.
  - Populated 5 balanced PLAAF `StandardLoadouts` (`21–25.5 t` CAP / Multirole / SEAD / Anti-Ship / Precision Strike), preventing AI from spawning as overweight 32+ t bricks.
  - Calibrated `AircraftParameters` (`takeoffSpeed = 82`, `takeoffDistance = 1200`, `landingSpeed = 76`, `approachSpeed = 66`, `groundTurningRadius = 18`, `spawnOffset.y = 2.32`).
  - Added WS-15 AI taxi thrust tamer (`OnAiTaxiFixedUpdatePostfix`) and a unified single-layer AI takeoff controller (`0–85 m AGL` inside `OnFlyByWireFilter` with speed-scheduled dynamic-pressure damping `qFade` targeting `+9.5° ~ +12.5°` climbout with zero fixed nose-up bias or double-FBW conflict).
- **Realistic Tactical BVR Altitude Envelope (Eliminated Unexplained 8–10 km Stratosphere Climbs)**:
  - Replaced the blind `7,800–10,200 m` stratosphere loft and `7,200 m` F-Pole Crank floor with target-relative tactical energy advantage (`target alt + 500–1,100 m`, capped at `1,200–3,800 m` and gated on `speed > 165 m/s` & `radarAlt > 220 m`), plus a `1,400–2,600 m` Crank floor and stale-`targetHeight` cap across mode switches.
- **Removed Unstable AI High-G / Super-Maneuver Physics Overrides (Pure Real Aerodynamics)**:
  - Completely removed AI Cobra Reversal (`TryTriggerAndRunCobraReversal`), 3D TVC rigidbody hijacking (`ApplyBossTvcSuperManeuver` / `19.5G` force overrides), elevated AI FBW G/AoA overrides, and violent terminal oblique pull spikes (`EnableCobraReversal`, `EnableTvcSuperManeuver`, and `TvcMaxG` config keys removed).
  - Softened radar/IR evasion `aimEffort` (`0.78–0.80`) and Zero-CFIT pull-up (`-0.68`) so AI J-16s fly 100% smoothly on authentic aerodynamics while keeping all reliable Ace/WSO capabilities (multi-target LOAL fire control, Flight Zero-Overkill + Drag & Bag six-saver, WSO SEAD/Anti-Ship/Precision Strike, MCM anti-missile interception + 30 mm CIWS, DRFM jammer + smooth 90° horizontal Doppler notch + IR AB-chop/flares, and configurable Boss toggles).
  - Human player C* FLCS & Assist-OFF Pugachev's Cobra remain 100% untouched.

## [1.6.0] — 2027-01-02
### Major Feature & Optimization Release (Plugin v15.4 → v15.19)
- **Fully Automatic PLAAF PTK-10-2 Twin Cruciform Drag Chute (`J16DragChute.cs`)**:
  - 100% automatic, zero-hotkey landing braking parachute for both player and AI J-16s with a real-fighter **WoW Flight-Cycle Landing-Arming Interlock**: spawns & repacks disarmed (so braking during ground takeoff roll or taxi NEVER false-deploys!), arms automatically only after genuine liftoff (`!WeightOnWheels` & `radarAlt ≥ 12 m` for `1.5 s`, or airspawn `≥ 35 m`), auto-disarms after slowing to taxi speed (`< 18 m/s` for `2.0 s`) if unused, auto-deploys cleanly upon landing touchdown (`WeightOnWheel`, `radarAlt < 4.5 m`, `30–130 m/s`, idle throttle / braking), applies realistic quadratic braking (`CdA = 24.5 m²`, cutting landing roll by ~55%), auto-jettisons on go-around (`> 72%` throttle) or slow taxi collapse (`< 11.5 m/s`), overspeed-shears safely above `145 m/s`, and auto-repacks on `Unit.OnRearmUnit` or full stop after clear.
  - **Real Runtime Mesh-Sliced Conformal Tail-Sting Bay Doors**: Dynamically splits the aft `0.78 m` tip of `J16_Tail_Center` into Left and Right curved painted half-cones synced live to all 8 4K PBR liveries (with dark inner backing and a recessed cylindrical chute bay cavity), opening `±64°` on deployment and closing seamlessly flush to `0°` when stowed.
  - Twin 4-arm sculpted cruciform domes (smooth analytical normals, 512×512 PLAAF cream + International Orange ripstop nylon PBR + weave bump map), single-drawcall 24-segment braided tow cable + Y-bridle + 16 taut shroud lines, `Datum.origin` floating-origin immunity, procedural 44.1 kHz pneumatic mortar-pop & latch-release 3D audio, and right-MFD `CHUTE` status annunciator.
- **Better Weather (`CanopyRain` 1.0.x) Zero-Dependency Soft Compatibility (`J16BetterWeatherCompat.cs`)**:
  - Automatically detects `CanopyRain.RainController` via reflection with zero hard dependency; maps exact `J16_Canopy` bubble + `J16_CockpitPod` fixed forward windshield for authentic rain, wind streaks, snow slide, mist, frost, and cloud icing while keeping all cockpit interiors/MFDs bone-dry, allowing exterior wet-skin airframe sheen, and cleanly dropping the bubble on ejection.
- **Vanilla-First FS-20 Style Airflow & Supersonic Vapor Overhaul**:
  - Clones live 0.35.4 `SmallFighter1` (FS-20 Vortex) clean wingtip trails (`1` emitter/side — zero zigzag artifacts), untouched `CloudAware/Particles/Lit` translucent over-wing condensation mist across swept stations (extended into supersonic Mach 1.2–2.2 high-G pulls), widened transonic/supersonic `vaporCone`, twin high-altitude contrails, and silky 3-vane conformal curved LERX strake vortex ribbons (`_SoftParticleFadeParams` fixed).
- **Native 0.35.4 HMD `Weapons and countermeasures` Compat & Radar-Lock Black Line Fix**:
  - Added PhysicalHUD HMD adapters (`PhysicalWeaponIndicator` / `PhysicalCounterMeasureIndicator`), removed look-down HMD dimming, switched Studio RTs to `depthBuffer=0`, and expanded `J16OpticsZeroOcclusionGuard` across the full airframe to eliminate radar-lock screen artifacts.
- **Deterministic `MirrorVanillaFighters` Hardpoint Engine, Multi-Rack Preservation & 0 mm Flush Wingtip Rails**:
  - New default `[WeaponPacks] HardpointCompatMode = MirrorVanillaFighters` live-mirrors legal non-bay external weapons from vanilla `Multirole1` / `Fighter1` / `SmallFighter1` for 0% utility-pod pollution, 100% auto-compatibility with ErogeWeaponPack / AryxWeaponsPack / future packs, and deterministic multiplayer `VetLoadout` compliance.
  - Preserved all triple/double/quad/pod multi-mount racks (`bomb_glide1_triple`, `bomb_250_triple`, `AGM1_triple`, `AAM2_triple`, `IRMS1_triple`, etc.) in `J16MountAutoFitter`.
  - Auto-hides native `J16_Pylon_Wingtip_L/R` bar whenever a weapon is mounted on the wingtip (reappears when clean) and snaps the missile's own wingtip launcher rail `0.000 mm` flush into the wingtip edge (`ConfigVersion = 7`, zero gap).
- **Land-Based PLAAF Spec (Tail Hook Removed + 120 Countermeasures) & Idle Nozzle Convergence Fix**:
  - Removed optional carrier Tail Hook Set 7 (clean 7-slot stations across `WeaponManager`, `DefaultPlayerLoadout`, and `StandardLoadouts`), replaced MFD `HOOK --` with live `CM 120` counter, and upgraded `FlareEjector` / `ChaffEjector` & `CountermeasureStation` capacity from 72 → **120 rounds** (`[Countermeasures] FlareAmmoCount = 120`, synced on spawn & rearm).
  - Fixed WS-15 16-sector `NozzleIrisRig` idle schedule so nozzles converge tightly at Idle (`-13.5°`, including hangar/spawn) → MIL Dry (`-9.5°`) → hydraulically flare open (`+6.5°`) in Afterburner.
- **Comprehensive CPU/GPU/GC Performance Optimization (4K PBR Liveries Preserved)**:
  - Added `[Performance] PerformancePreset` (`Balanced` / `High` / `Performance`) and `EnableRealRearviewMirror`: strict 1-camera-per-frame staggered MFD/mirror renderer, `512×192` `14 Hz` occlusion-culled gaze-culled rearview mirror, cached hardpoint arrays + dirty-checked TMP text, eliminated 2 s full-scene rain `FindObjectsByType` hitch, full distant/AI LOD culling across visuals/airflow/nozzles/canopy film, and shared 0.08 s active-missile cache + zero-GC sorting in `J16AceAiController`.

## [1.5.3] — 2027-01-01
### Fixed & Added — Centurion/UIPlus Compatibility, 0.35.4 3D Physical HUD, 18G Airframe Strength, Armored Cockpit, Avionics BSOD & Shattered Glass
- **Eliminated `MRB-100 Centurion` Hardpoint Blocking & `UIPlus 0.4.1` Hover `NullReferenceException`**:
  - Hardened `EnsureThirdPartyWeaponPackMounts` (Sets 1–6) to strictly reject `mount.prefab == null`, `mount.info == null`, empty `mount.info.weaponName`, `isEventContent`, `dontAutomaticallyAddToEncyclopedia`, and foreign aircraft utility pods (`baanish_centurion_wing_pods` / `Centurion_WingPod`, `UH60L_DOORMEN1~3`, `UH60L_ROPES`, `UH60L_DIRCM`, `CFA44_ExtraBattery`) while preserving Set 7 `TailHook_Multirole1`.
  - Added configurable `[WeaponPacks] ExternalWeaponMode` (`AllValidExternal` / `KnownWeaponPacksOnly` / `Off`) and `[WeaponPacks] ExcludeMountKeys`, an automatic empty-loadout `BlockedByOtherHardpoint` binary-search culprit quarantine pass, and a `Priority.Last` Harmony Postfix on `HardpointSet.BlockedByOtherHardpoint` scoped strictly to J-16 hardpoint sets.
- **Native Nuclear Option 0.35.4 3D Physical HUD**:
  - Assigned `Multirole1_PhysicalHUDExtras` to `J16_StrikeFlanker`'s `AircraftParameters.physicalHUDExtras` at runtime (`[HUD] EnablePhysicalHUD = true`), and hid vanilla `PhysicalLoadingScreen` (`[VeryLongAndVeryCoolAppName` placeholder bar) on J-16 since J-16 runs its own AVIC MFD startup animation.
- **Reinforced 18G-Proof Titanium Airframe Strength**:
  - Scaled `PartJoint.breakForce` / `breakTorque` inside `AeroPart.CreateJoints` Prefix (`2.8×` default, configurable via `[Airframe] AirframeStrengthMultiplier`) with high-G tier floors (`4.8 MN` core/fuselage/wingroot/engines, `3.4 MN` inner wings/tails/intakes/nose, `2.4 MN` outer wings/wingtips/control surfaces) so 15G–18G maneuvers never snap wings mid-air while missile hits & ground crashes still shatter and break up cleanly.
- **Full 34-Part Breakup Fix & Indestructible Armored Cockpit Survival Cell**:
  - Fixed `J16DamageModelSync`, `J16CanopyFilmController`, `J16CanopyRainShield`, `J16VisualAnimSync`, and `J16V14Systems` to collect all 34+ `UnitPart`s via `Awake()` pre-indexing + `Aircraft.partLookup` + `Aircraft.cockpit` (preventing parts from being missed after `AeroPart.CreateRB()` unparents them to `Datum.origin`).
  - Stopped `OnPartDisintegrated` from hiding detached wreckage on `AeroPart.Break() -> SpawnFragments()`, keeping broken wings/fuselage chunks physically tumbling & visible at exact `0.000 mm` cached offsets.
  - Protected the armored `cockpit` survival cell (`[Airframe] IndestructibleCockpit = true`) across `UnitPart.SpawnFragments`, `AeroPart.SpawnFragments`, and `UnitPart.ApplyDamage` (`hitPoints ≥ 42`, skin `_HitPoints ≥ 52`), and locked all 30 cockpit visuals **including `J16_CockpitViewPoint` (1st-person camera) and `J16_CockpitBounceLight`** onto `_cockpitPart.transform` upon destruction/separation — eliminating both floating pilots and vanishing 1st-person cockpits.
- **Military Avionics Fault BSOD (All 7 Front & Rear WSO Screens)**:
  - Decoupled J-16's avionics studio onto an independent `J16_AvionicsCanvas` immune to `TacScreen_OnAircraftDisabled`, adding hit-impact blue glitch tears and a full cobalt-blue **AVIC J-16 AVIONICS OS // CRITICAL KERNEL FAULT** BSOD (`STOP: 0x0000AESA` / `0x0000WS15` / `0x0000ISFD`, live destroyed-module readout, pulsing `EJECT EJECT` alert bar, and animated scanline glitch) rendered immediately across all 7 front & rear displays for both 1st-person and exterior views.
- **3-Tier Procedural Shattered Glass VFX (Bubble Canopy, Forward Windscreen & HUD Combiner)**:
  - Added night-safe 1024×1024 procedural spiderweb glass fracture maps + tangent-space normal maps in `J16CanopyFilmController`, calibrated to exact UV scales (`J16_Canopy` `2.6×`, `J16_CockpitPod` windscreen `1.45×`, `Cockpit_HUD_Glass` `1.0×`) progressing cleanly from intact violet ITO film (Tier 0) through single-impact cracks (Tier 1), dual intersecting spiderwebs + HUD edge cracks (Tier 2), to catastrophic 4-impact laminated shatter (Tier 3).

## [1.5.2] — 2027-01-01
### Fixed — Iconic Permanent Flanker Wingtip Rails & Zero Hardpoint Conflicts
- **Restored Real 1,489-Vertex Sculpted Flanker `APU-73` Wingtip Launch Rails**: Replaced the legacy 24-vertex placeholder strip in `J16_Pylons.fbx` with the full 3.67 m sculpted Flanker wingtip rail geometry from `J16_Production.blend` (complete with pointed nose cone & teardrop nav-light bulb), mounted permanently on `wingtip_L` / `wingtip_R` (`pylonOptions = []` on Set 6 so empty loadouts & 3rd-party weapon packs NEVER hide the wingtip rails!) while retaining full 8-livery support and physical wingtip breakup. Aligned `navlight_L/R` directly onto the sculpted rail bulbs (`±7.412, +0.214, -4.199`) and aligned `hardpoint_wingtip_L/R` flush sideways on the outer launch rail.
- **Eliminated All Cross-Station Hardpoint Conflicts (Outer Wing vs. Mid Wing `-` Lock / Loadout Wipe)**:
  - Baked unique sequential `HardpointIndex = 0..13` across all 8 sets (`0..7`) in `J16ModBuilder.cs` with `precludingHardpointSets = []` and `SymmetryWithPrev = false`, and populated 0.35.4's 8-slot `AircraftParameters.DefaultPlayerLoadout`.
  - Added a J-16-scoped 4-layer **Hardpoint Freedom Guard** (`SanitizeJ16HardpointSets` + Harmony patches on `HardpointSet.BlockedByOtherHardpoint`, `LoadoutSelector.ShowHardpoints`, `WeaponSelector.SetInteractable`, and `WeaponManager.SpawnWeapons`) so even 3rd-party overhaul/weapon-pack mods can never inject preclusion rules or lock Mid Wing as `"-"` / wipe Sets 1–4 when equipping Outer Wing stations.

## [1.5.1] — 2027-01-01
### Fixed & Upgraded (6-Point Polish & Bilingual Cockpit Voice)
- **Eliminated Left Horizontal Stabilizer Square Patch (All 8 Liveries)**: Removed the leftover UV pylon-swatch overwrite at `(0.1016, 0.4141)` in `stage4_realistic_pbr_all8.py` and regenerated all 8 realistic 4K PBR liveries (`maxDiff ≤ 3.1/255` across every horizontal stabilator).
- **Watertight Rainproof Canopy Shield (`J16CanopyRainShield`)**: Added a fitted convex Layer-14 (`CockpitAndExternal`) canopy `MeshCollider` on `J16_Canopy` paired with a zero-GC runtime foreign weather-mod rain-particle cockpit sweeper — blocks raindrops from 3rd-party rain mods on closed glass while automatically opening when the canopy lifts or jettisons.
- **Complete Cinematic Flanker Airflow & LERX Vortex Overhaul**: Rebuilt `J16AirflowVortexController` with dual-shell volumetric curved LERX strake vortex tubes (`Core` + `Mantle`, dynamically bending upward with live AoA & laterally with sideslip, counter-rotating helical UV flow with seamless 256×256 wispy turbulent streaks), airfoil-hugging 42° swept over-wing condensation blankets, stretched world-space wake tendrils, sun/sunset/night adaptive vapor lighting, and properly calibrated native `VaporEffect` (preserving the 5-key transonic Mach cone).
- **3rd-Party Livery Selector Mod Compatibility**: Upgraded `J16_Parameters` livery registration from `null`-faction entries to 16 explicit faction slots — all 8 liveries registered cleanly for both **BDF (0–7)** and **PALA (8–15)** with zero duplicates, matching vanilla `Multirole1` standards so every 3rd-party hangar/livery selector displays all 8 liveries.
- **Exact Swept Flap / Aileron / Rudder Hinges & Smooth Hydraulic Flaperons**: Replaced straight `0°` control-surface rotation axes in `J16VisualAnimSync` with Blender-measured `20.2°` swept flap hinges, `24.2°` swept aileron hinges, and `11.2°` aft-swept rudder hinges (eliminating outboard hinge detachment) + added smooth `26°/s` hydraulic takeoff/landing flaps (`-24°`) and automatic high-AoA Flanker maneuvering flaperons (`-10.5°`).
- **Switchable English Tactical Cockpit Voice Warning Pack (Non-Mandarin)**: Embedded 14 crisp NATO/USAF-style English radio-EQ cockpit voice alerts (`en-US-AriaNeural` + Master Caution chimes) alongside the 14 Chinese Gemini Catgirl alerts; press **`F10`** live mid-flight (or set `[CockpitVoice] VoiceLanguage = English` in `com.j16.compat035.cfg`) to switch instantaneously with HUD & voice confirmation.

## [1.5.0] — 2026-12-31
### Realistic DCS-Grade 4K PBR Livery Overhaul (Zero Plastic!)
- **True Physically-Based 4K `J16_Exterior_Metallic.png`**: Rebuilt painted military skin as true dielectric matte-satin coating (`Metallic p50 = 0.042`, `Smoothness p50 = 0.367`, calibrated `LiveryData.Glossiness = 0.22–0.34`) contrasting sharply against bare heat-blued brushed titanium WS-15 engine nacelles (`Metallic 0.92–0.97`, `Smoothness 0.74–0.88`), bare stainless 30 mm gun blast shield (`0.88`), leading-edge anti-erosion metal strips (`0.64`), and dead-matte composite dielectric radomes/fin tips (`0.00 / 0.17`).
- **True 4K (`4096×4096`) Sculpted Aerospace Normal Map & Real J-16 Surface Life**: Extracted crisp real-world J-16 panel seams, rivet rows, access hatches, louvers, and per-panel roughness/tonal modulation with zero old-decal ghosting; recessed seams cut naturally through weathered aviation stencils and roundels.
- **Calibrated Realistic Reflectance & Deeper 2K Crevice AO**: Re-tuned all 8 4K liveries (`PLAAF 61249`, `Two-Tone Splinter`, `PLANAF Naval`, `J-16D EW`, `Night Obsidian`, `VKS Su-35S Baklazhan`, `PLAAF J-11B Blacknose`, `Aggressor Blue Splinter`) for Nuclear Option's ACES sunlit exposure, plus subtle aerodynamic hydraulic/hinge streaks and 30 mm gun-gas blast plume.
- **Runtime `J16LiveryApplier` Fix (`J16_Compat035.dll` v15.0)**: Extended per-livery `_Dmg` texture matching to cover all 8 liveries (`01`–`08`) and aligned runtime smoothness clamping with the matte-satin military coating range.

## [1.4.4] — 2026-12-31
### Fixed & Improved
- **Zero-Occlusion `TargetCam` / EOTS Optics Guard**: Repositioned donor `camMountForward`, `camMountRear`, and `camMountLanding` out of the J-16 nose radome and tail sting, and added a URP `RenderPipelineManager` own-airframe hide/restore pass exclusively around `TargetCam.cam` — completely eliminating internal bulkhead/nose occlusion across 360° tracking.
- **Nose Gear Headlight Cockpit-Bleed Fix**: Added a real fighter nose-gear down-lock microswitch cutting `gearLight_F` power & lens glow while gear is stowed or in transit (`retract > 0.03`), plus calibrated a strict `-14.0°` downward `22°` spotlight cone (`-3.0°` top edge) and Layer 3/14 exclusion so zero light ever bleeds into the cockpit.
- **Smart RWR Voice Discipline (`J16CatgirlVoiceWarningController`)**:
  - Edge-triggered radar lock warnings (silent during continuous tracking; only speaks on new lock acquisition after 15 s clear sky or new emitter, `25.0 s` default cooldown, `0.70×` softer mix, auto-suppressed during active missile warnings).
  - Per-missile ID deduplication (`4.5 s` prompt alert for brand-new missiles; `14.0 s` repeat interval for the same missile).
  - Hysteresis-latched Over-G (`< 6.5G` reset) and High-AoA (`< 18°` reset) alerts.
  - Added `[CockpitVoice]` config entries: `EnableRadarLockVoice`, `RadarLockCooldownSec`, `MissileAlertCooldownSec`, and `CatgirlVoiceMuteKey`.

## [1.4.3] — 2026-12-31
### Added
- **Multi-Ship Flight Zero-Overkill & Wingman Six-Saver (`J16FlightCoordinator`)**: Per-`FactionHQ` target & MCM claim deduplication across friendly J-16 flights plus Drag & Bag priority boost when bandits chase friendly tails.
- **Rear-WSO Standoff SEAD / Anti-Ship / Precision Ground AI**: Automatically prioritizes enemy SAM radars → warships → ground armor/structures from 14–52 km standoff ranges with post-launch break-off away from SAM/CIWS threats.
- **WVR Pugachev's Cobra Reversal**: Automated 2-phase 82° pitch-up airbraking Cobra + full-AB nose-drop 30 mm/AAM snap-shot counter-kill when a bandit closes on J-16's 6 o'clock (`< 1.38 km`).
- **16 Granular AI Switches & Sliders**: Split all AI capabilities and cheat options into `[AI]`, `[AI_Features]`, and `[AI_Tuning]` in `com.j16.compat035.cfg` for instant Hardcore vs. Boss customization.

## [1.4.2] — 2026-12-31
### Added
- **Active MCM (Missile-Counter-Missile) Interception & 30 mm CIWS**: AI J-16s intercept incoming enemy missiles mid-air (`36 m` proximity fireball detonation) with AAMs and close-in 30 mm bursts.
- Broadened AAM station classifier (`WeaponInfo.missile` + `RoleIdentity.antiAir / antiMissile`) for full compatibility with Eroge `PL-12A` and third-party AAMs.
- Added configurable Boss missile KLJ-7A ECCM anti-flare re-lock and tactical reload system.

## [1.4.1] — 2026-12-31
### Added
- Introduced `GodBoss` AI tier (3D TVC super-maneuverability, WSO multi-target off-boresight salvos, DRFM terminal seeker spoofing, reinforced airframe) alongside fair `ApexAce` tier.

## [1.4.0] — 2026-12-31
### Added
- **3 New 4K PBR Liveries + 2K `_Dmg` Maps** (8 total): `06_VKS_Su35S` (Baklazhan), `07_PLAAF_J11B` (Blacknose), and `08_Aggressor_Splinter`.
- **2-Stage Retractable Aerial Refueling Probe (`RefuelPortV1`)**: Full C-31F 1.10.0 & ERS 1.6.0 standard compliance (Player, AI, and Multiplayer), 0 mm flush stowed trough, night inspection spotlight, and manual `F8` toggle.
- **13 Embedded Gemini Catgirl PLAAF Cockpit Voice Alerts**: Synthesized 16 kHz radio-EQ Chinese neural voice warnings with priority queue.
- **Apex Ace AI Controller**: Exclusive AI enhancement for AI-flown J-16s (0.22 s reflexes, 90° Doppler Notch, BVR loft & F-Pole crank, IR AB-chop).
- Cleared final `groundHit_20mm` Blueprinter warning (zero warnings on load) and added Under-Intake multi-rack clearance guard.

## [1.3.0 – 1.3.3] — 2026-12-31
### Added & Changed
- Replaced flat wing pylons with sculpted beveled fighter pylons (`smallFighter1_pylon`) + forward-shifted horizontal wingtip rails (`+0.58 m`), keeping native launcher rails visible in `J16_ErogeMountConfig.json` v3.
- Added studio *The Dragon's Roar (且听龙吟)* takeoff BGM (`takeoffMusic`).
- Built full double-sided 3D aviation internals (`BVHTree`-verified clearance) including KLJ-7A AESA radar bay, green primer ribs/spars, and twin WS-15 engine bays; refined realistic damage-alpha erosion and full 34-part physical structural breakup.
- Converted internal cannon to authentic **30 mm GSh-30-1** with custom cockpit audio; removed hardened shelter spawn (`hangar_H`); added animated nose-wheel steering and dual-zone Flanker C* FLCS compromise tuning.
- Added `ErogeWeaponPack 0.3.6+` soft-dependency auto-adapter and preset mount configs.

## [1.0.0 – 1.2.1] — 2026-12-29 – 2026-12-30
### Initial Flagship Build
- Initial J-16 airframe conversion, 5× 4K PBR liveries, modern sculpted 3D tandem cockpit with K-36DM seats, native dual-pilot tandem ejection (`pilots[2]`), real framed rear-view mirrors, 4.2 s AVIC boot animation, dual 2K live MFDs + ISFD, purple anti-glare canopy film, twin WS-15 propulsion with 16-sector articulated nozzle iris petals, 2-stage hydraulic dorsal airbrake, landing gear PBR & ground-contact oleo sync, and $114M requisition pricing.
