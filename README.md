# Shenyang J-16 Strike Flanker — Nuclear Option 0.35 Flagship Mod

[![Game](https://img.shields.io/badge/Nuclear%20Option-0.35.4%20(Unity%206)-0b6bcb)](#installation--安装说明)
[![Blueprinter](https://img.shields.io/badge/Blueprinter-2.2.1-2ea44f)](#installation--安装说明)
[![RefuelPortV1](https://img.shields.io/badge/Aerial%20Refueling-C--31F%20%2F%20ERS%20RefuelPortV1-6f42c1)](#5-retractable-aerial-refueling-probe--cockpit-voice-alerts--伸缩受油管与语音告警)
[![Release](https://img.shields.io/badge/Release-J16__1.5.3-orange)](https://github.com/milegerackerman/Shenyang_J16/releases)

Playable **Shenyang J-16 Block-II Strike Flanker** twin-seat heavy multirole strike fighter mod for **Nuclear Option 0.35**, featuring a 34-part physical breakup airframe with double-sided 3D aviation internals & KLJ-7A AESA radar bay, a modern sculpted tandem 3D cockpit with AVIC boot sequence, live dual MFDs, real rear-view mirrors, and zero-occlusion EOTS optics, 8× 4K PBR liveries with matching damage maps, twin WS-15 turbofans with articulated nozzle iris petals, custom Flanker C* FLCS with Pugachev's Cobra authority, authentic 30 mm GSh-30-1 autocannon, 12 sculpted conformal pylons with 3rd-party weapon pack auto-fitting, a 2-stage telescoping refueling probe (`RefuelPortV1`), Gemini Catgirl PLAAF cockpit voice warnings, and a deeply configurable multi-ship Ace / Boss AI system.

面向 **Nuclear Option 0.35** 的高完成度 **沈阳歼-16（J-16 Block-II）双座重型多用途战斗轰炸机** 旗舰 Mod：对标原版 KR-67 的 34 部件真物理解体与双面 3D 航空内构（含 KLJ-7A 有源相控阵雷达舱与 WS-15 发动机舱）、现代全立体双座 3D 座舱（AVIC 开机动画、双 MFD 军规显控、真·实景后视镜、零遮挡光电瞄准视角）、8 套 4K PBR 涂装与配套战损贴图、双发 WS-15 峨眉动力与可动收敛片、自研侧卫数字 C* 飞控与平飞普加乔夫眼镜蛇机动、30mm GSh-30-1 航炮与专属音效、12 挂架共形原版斜切挂架 + 第三方武器包自动贴合、两级伸缩空中加油探管（原生适配 C-31F / ERS）、解放军空军风“Gemini 猫娘”智能语音告警，以及支持多机去重 / WSO 反辐射反舰 / 眼镜蛇反杀 / 对弹拦截（MCM）与全项可调开关的专属 J-16 王牌 AI。

---

## Showcase / 预览图

| PLAAF 61249 Realistic 4K PBR / 写实整机涂装 | Rivets, Panel Seams & Heat-Blued Titanium / 铆钉刻线与钛合金特写 |
| :---: | :---: |
| ![Airframe](docs/preview_airframe.png) | ![Macro Panels](docs/preview_macro_panels.png) |

| Modern Sculpted 3D Cockpit & Dual MFDs / 现代立体 3D 座舱 | KLJ-7A AESA Radar & Double-Sided Internals / 机头内构与相控阵雷达 |
| :---: | :---: |
| ![Cockpit](docs/preview_cockpit.png) | ![AESA Internals](docs/preview_aesa_internals.png) |

| 2-Stage Retractable Refueling Probe (`RefuelPortV1`) / 伸缩受油探管 | VKS Su-35S Baklazhan (Realistic 4K PBR) / 俄空天军苏-35S 写实涂装 |
| :---: | :---: |
| ![Refuel Probe](docs/preview_refuel_probe.png) | ![VKS Su-35S](docs/preview_livery_vks.png) |

| Aggressor Splinter (Realistic 4K PBR) / 假想敌蓝军碎斑迷彩 |
| :---: |
| ![Aggressor Splinter](docs/preview_livery_aggressor.png) |

---

## Key Features / 核心特性

### 1. Modern Sculpted Tandem 3D Cockpit & Zero-Occlusion Optics / 现代双座 3D 座舱与零遮挡航电
- **Full Dual-Seat Tandem Crew & Native Dual Ejection**: Front pilot + rear WSO crew member (`Aircraft.pilots[2]`) seated in sculpted K-36DM seats with authentic staggered rocket ejection (Rear WSO ejects first → 0.25 s later Front Pilot, diverging left/right).
- **AVIC Boot Animation, Live Dual 2K MFDs + ISFD, Avionics BSOD & 3-Tier Shattered Glass (`v15.3`)**: Custom 4.2 s AVIC startup BIT sequence transitioning into live **KLJ-7A AESA TWS B-Scope**, **TargetCam / EOTS PiP**, **WS-15 Twin FADEC gauges**, **12-Station SMS**, and dedicated **ISFD** standby attitude display — throttled cleanly in 1st-person only with 10 Hz Day/Night dimming, purple anti-glare canopy coating, **3-tier procedural spiderweb shattered glass** across bubble canopy / windscreen / HUD combiner on combat damage, **military cobalt-blue Avionics Kernel Fault BSOD** across all 7 front & rear WSO displays on catastrophic damage, and **native Nuclear Option 0.35.4 3D Physical HUD** support (`Multirole1_PhysicalHUDExtras`).
- **Real Framed Rear-View Mirrors**: Live rendered rear-view mirrors with black anodized bezels and night dimming.
- **Zero-Occlusion `TargetCam` Guard (`v14.4`)**: External chin/tail/belly camera mounts paired with a per-pass URP `RenderPipelineManager` own-airframe occlusion guard — 0% internal bulkhead or nose cone obstruction across full 360° tracking (including aerial refueling rendezvous).
- **Watertight Rainproof Canopy Shield (`v15.1`)**: Fitted convex Layer-14 canopy MeshCollider (`J16_Canopy_RainShield`) paired with a zero-GC runtime rain-particle interior sweeper — blocks raindrops from 3rd-party weather/rain mods cleanly on the closed glass while naturally opening when the canopy lifts or jettisons.
- **Down-Lock Nose Gear Headlight Guard (`v14.4`)**: Real fighter down-lock microswitch cuts the 2000-intensity nose headlight during gear transit, with a strict `-14°` downward `22°` spotlight cone so zero light ever bleeds into the cockpit.

### 2. 34-Part Physical Breakup, Double-Sided 3D Internals & 8× 4K PBR Liveries / 34 部件解体、双面内构与 8 套 4K 涂装
- **1:1 Donor-Matched 34-Part Breakup, 18G-Proof Titanium Airframe & Armored Cockpit Survival Cell (`v15.3`)**: Zero-Flex intact visual tree decoupled from PhysX joints until structural detachment; reinforced `PartJoint` airframe (`2.8×` default with `2.4–4.8 MN` high-G floors so 15G–18G maneuvers never snap wings mid-air while missile hits & ground crashes still break up crisply); indestructible armored tandem cockpit survival cell keeping both pilots and the 1st-person camera enclosed inside the solid pod, K-36DM seats, shattered glass, and BSOD displays; double-sided aviation green primer ribs, bulkheads, wing spars, twin WS-15 engine cores, and **KLJ-7A AESA radar array**.
- **8× Realistic DCS-Grade 4K PBR Liveries (+ 4K Sculpted Normal, 4K Metallic/Roughness, 2K Crevice AO & 8 Matching 2K `_Dmg` Maps, `v15.0 / v15.1`)**:
  - True dielectric matte-satin military paint (`Metallic 0.03–0.09`, `Glossiness 0.22–0.34`), dead-matte composite radomes (`0.00 / 0.17`), and bare heat-blued brushed titanium twin WS-15 engine shrouds (`0.92–0.97 / 0.74–0.88`) — zero plastic look, spotless horizontal stabilizers across all 8 liveries!
  - Explicitly registered for both **BDF (0–7)** and **PALA (8–15)** with zero `null`-faction entries (`v15.1`) for 100% compatibility with vanilla menus and 3rd-party livery/hangar selector mods.
  - Real J-16 recessed panel lines, rivet rows, access hatches, per-panel tonal variation, subtle airflow streaks, and 30 mm GSh-30-1 gun-gas blast plume cutting authentically through markings:
  1. `PLAAF Low-Vis Grey (61249)` — 解放军空军低可视度灰
  2. `Tactical Two-Tone Grey` — 战术双灰迷彩
  3. `PLANAF Naval Strike` — 海军航空兵海灰涂装
  4. `J-16D EW Ghost Grey` — 歼-16D 电子战浅灰
  5. `Night Obsidian Stealth` — 暗夜黑曜石涂装
  6. `VKS Su-35S Baklazhan` — 俄罗斯空天军茄子紫蓝迷彩
  7. `PLAAF J-11B Blacknose` — 解放军空军黑头 J-11B 涂装
  8. `Aggressor Splinter` — 假想敌蓝灰碎斑迷彩

### 3. Twin WS-15 Propulsion, Flanker Digital C* FLCS & Authentic Audio / 双发 WS-15、侧卫数字飞控与音效
- **Twin WS-15 Propulsion, Swept Hydraulic Flaperons & Volumetric Flanker Vortices (`v15.1`)**: **370 kN total wet thrust** (`2× 112 kN dry + 2× 73 kN AB`), Mach 2.3+ dash, mechanical 16-sector articulated convergent-divergent nozzle petals, spinning intake fans, dorsal airbrake with 2-stage telescoping hydraulic ram, animated nose-wheel steering, exact 20.2°/24.2° swept-hinge smooth hydraulic flaps/ailerons + 11.2° swept rudders (including automatic high-AoA maneuvering flaperons), and **DCS-grade volumetric curved dual-shell LERX strake vortex tubes + airfoil-hugging swept over-wing condensation sheets + sun/night-adaptive lighting**.
- **Dual-Zone Flanker C* FLCS**: Crisp high-G combat authority with zero-PIO takeoff smoothing (Flight Assist ON) and zero-drift constant-altitude **Pugachev's Cobra** super-maneuverability (Flight Assist OFF).
- **30 mm GSh-30-1 Autocannon & Takeoff BGM**: Real right-LERX 30 mm cannon with custom cockpit burst/stop audio + studio *The Dragon's Roar (且听龙吟)* takeoff music.

### 4. Conformal Sculpted Pylons & 3rd-Party Weapon Packs / 12 挂架共形挂架与武器包自动适配
- **8 Hardpoint Sets / 12 Conformal Stations & 3rd-Party Mod Quarantine (`v15.2 / v15.3`)**: Sculpted beveled fighter pylons + **permanent 3.67 m 1,489-vert sculpted Flanker `APU-73` horizontal wingtip launch rails** (always visible even when clean, with nav-lights seated in the rail teardrop blisters) + optional carrier **Tail Hook** (Set 7), protected by a J-16 Hardpoint Freedom Guard (`HardpointIndex 0..13`, Prefix + `Priority.Last` Postfix defense against external blocking hooks such as `MRB-100 Centurion`), strict non-weapon/utility filtering (eliminating `UIPlus 0.4.1` hover NREs on foreign `UH60L` / `CFA44` mounts), configurable `ExcludeMountKeys` / `ExternalWeaponMode`, and automatic empty-loadout culprit quarantine.
- Soft-dependency auto-adapter (`J16MountAutoFitter` + `J16_ErogeMountConfig.json`) for **ErogeWeaponPack (0.3.6+)** and **AryxWeaponsPack (1.1.3+)** — preserves native launcher rails cleanly with automatic under-intake clearance guards.

### 5. Retractable Aerial Refueling Probe & Cockpit Voice Alerts / 伸缩受油管与语音告警
- **RefuelPortV1 Standard Compliance**: 2-stage mechanical flush-stowed telescoping refueling probe (`J16_RefuelDoor_Hinge` → `J16_RefuelProbe_Hinge` → `J16_RefuelProbe_Telescope`) with night inspection spotlight; natively supported by **C-31F (1.10.0+)** and **ERS (1.6.0+)** for both Player and AI aerial refueling, plus manual `F8` toggle.
- **Switchable Bilingual Cockpit Voice Warnings — Chinese (Gemini Catgirl) & English Tactical Voice (`v15.1`)**: 14 embedded studio radio-EQ Chinese alerts + 14 embedded NATO/USAF-style English alerts with **live mid-flight `F10` switching** (`[CockpitVoice] VoiceLanguage` / `VoiceLanguageSwitchKey`), **edge-triggered radar-lock detection** (silent during continuous lock; only announces new lock / new emitter), **per-missile ID deduplication**, hysteresis-latched Over-G / High-AoA, configurable cooldowns, separate `EnableRadarLockVoice` switch, and optional in-flight mute hotkey.

### 6. Exclusive J-16 Ace / Boss AI with Fine-Grained Switches (`v14.3`) / 专属王牌 AI 与精细可调开关
- **Multi-Ship Flight Zero-Overkill & Drag-and-Bag**: Squadron-wide `FactionHQ` target & MCM assignment deduplication + automatic wingman six-saver priority.
- **Rear-WSO Standoff SEAD / Anti-Ship / Precision Strike**: Prioritizes SAM radars (`ARM1 / YJ-91 / Kh-31`) → enemy warships (`YJ-12 / YJ-18 / AShM`) → ground armor from safe 14–52 km standoff ranges, followed by automatic standoff break-off.
- **WVR Pugachev's Cobra Reversal**: Triggers an 82° pitch-up airbraking Cobra when a bandit closes on J-16's 6 o'clock (`< 1.38 km`), forcing an overshoot before snapping nose-down for a 30 mm + PL-10/R-73 counter-kill.
- **Active MCM Interception & 16 Config Switches**: Real Missile-Counter-Missile interception + 30 mm CIWS point defense, plus 16 independent `[AI]`, `[AI_Features]`, and `[AI_Tuning]` toggles in `BepInEx\config\com.j16.compat035.cfg` so you can freely switch between **Hardcore Fair Ace (`ApexAce`)** and **Ace Combat Boss (`GodBoss`)** — or toggle individual features like `EnableInFlightAmmoReload`, `EnableInfiniteFlares`, `TvcMaxG`, `DrfmSpoofChance`, and `BossDamageMultiplier`.

---

## Installation / 安装说明

### Prerequisites / 前置依赖
1. **Nuclear Option `0.35.4+`**
2. **[BepInEx 5.4.x](https://github.com/BepInEx/BepInEx/releases)**
3. **Blueprinter `2.2.1+`**
4. *(Optional / 可选)* `ErogeWeaponPack`, `AryxWeaponsPack`, `C-31F Tanker` / `ERS` — automatically detected if installed; not required.

### Install Steps / 安装步骤
1. Download **`Shenyang_J16_1.5.3.zip`** from the [Releases](https://github.com/milegerackerman/Shenyang_J16/releases) page.
2. Extract both files into your game's `BepInEx\plugins\` folder:
   ```text
   <Nuclear Option>\BepInEx\plugins\
     ├── J16_StrikeFlanker_1.0.0.nobp
     └── J16_Compat035.dll
   ```
3. Launch Nuclear Option and select **J-16 Strike Flanker** ($114M) at any airbase hangar or carrier deck.
4. *(Optional)* Customize AI switches, cockpit voice alerts, and refueling hotkey in:
   `BepInEx\config\com.j16.compat035.cfg` (auto-generated on first launch).

---

## Configuration Quick Reference / 配置文件速查 (`com.j16.compat035.cfg`)

| Section | Key | Default | Description / 说明 |
| :--- | :--- | :---: | :--- |
| `[AI]` | `AceAiTier` | `GodBoss` | `GodBoss` (all enabled switches) / `ApexAce` (fair tactical ace, no cheats) / `Veteran` / `Off` |
| `[AI]` | `AiScope` | `All` | `All` / `FriendlyOnly` / `EnemyOnly` |
| `[AI_Features]` | `EnableFlightZeroOverkill` | `true` | Multi-ship target & MCM dedup + Drag & Bag wingman rescue |
| `[AI_Features]` | `EnableWsoStrikeAndSead` | `true` | Rear-WSO SEAD / Anti-Ship / standoff precision strike |
| `[AI_Features]` | `EnableCobraReversal` | `true` | WVR 82° Pugachev's Cobra overshoot counter-kill |
| `[AI_Features]` | `EnableMcmInterception` | `true` | Active Missile-Counter-Missile (MCM) + 30 mm CIWS |
| `[AI_Features]` | `EnableInFlightAmmoReload` | `true` | `[Cheat]` In-flight tactical ammo reload (set `false` for finite ammo) |
| `[AI_Features]` | `EnableTvcSuperManeuver` | `true` | `[Cheat]` 3D TVC snap turns (`TvcMaxG = 19.5`) |
| `[AI_Features]` | `EnableInfiniteFlares` | `true` | `[Cheat]` Auto-replenish countermeasures |
| `[AI_Features]` | `EnableMissileEccmBoost` | `true` | `[Cheat]` Missile turn/thrust & KLJ-7A ECCM re-lock boost |
| `[AI_Tuning]` | `DrfmSpoofChance` / `BossDamageMultiplier` | `0.92` / `0.22` | Set `0.0` / `1.0` for stock missile defense & vanilla durability |
| `[CockpitVoice]` | `VoiceLanguage` / `VoiceLanguageSwitchKey` | `Chinese` / `F10` | Switch live between `Chinese` (Gemini Catgirl) and `English` (Tactical Fighter Voice) |
| `[CockpitVoice]` | `EnableCatgirlVoiceAlerts` / `EnableRadarLockVoice` | `true` / `true` | Master toggle & separate radar-lock voice toggle |
| `[CockpitVoice]` | `RadarLockCooldownSec` / `MissileAlertCooldownSec` | `25.0` / `14.0` | Edge-triggered radar lock & per-missile repeat intervals |
| `[CockpitVoice]` | `CatgirlVoiceMuteKey` | `None` | Optional in-flight hot-mute key (e.g. `F9`) |
| `[HUD]` | `EnablePhysicalHUD` | `true` | Enable native Nuclear Option 0.35.4 3D Physical HUD (`Multirole1_PhysicalHUDExtras`) |
| `[WeaponPacks]` | `ExternalWeaponMode` | `AllValidExternal` | `AllValidExternal` (strict filter + auto-quarantine) / `KnownWeaponPacksOnly` (fastest UIPlus menu) / `Off` |
| `[WeaponPacks]` | `ExcludeMountKeys` | *(built-in list)* | Comma/semicolon substrings excluded from external auto-registration (`baanish_centurion_wing_pods`, `uh60l_`, `cfa44_`, etc.) |
| `[Airframe]` | `AirframeStrengthMultiplier` | `2.8` | Structural joint break-force/torque multiplier (`1.0–6.0`; prevents 15G–18G mid-air breakup while preserving combat/crash breakup) |
| `[Airframe]` | `IndestructibleCockpit` | `true` | Keep armored tandem cockpit survival cell intact & attached to both pilots + 1st-person camera on destruction |
| `[Refueling]` | `RefuelProbeToggleKey` | `F8` | Manual aerial refueling probe extend/retract hotkey |

---

## Repository Layout / 仓库结构

```text
├── README.md
├── CHANGELOG.md
├── LICENSE
├── .gitignore
├── docs/
│   ├── preview_airframe.png
│   ├── preview_macro_panels.png
│   ├── preview_cockpit.png
│   ├── preview_aesa_internals.png
│   ├── preview_refuel_probe.png
│   ├── preview_livery_vks.png
│   └── preview_livery_aggressor.png
└── src/
    ├── compat035/
    │   ├── J16Compat035Plugin.cs
    │   ├── J16CockpitAvionics.cs
    │   ├── J16V14Systems.cs
    │   ├── J16_Mil_Atlas_Backdrop.png
    │   ├── J16_ISFD_Overlay.png
    │   └── J16_AVIC_BootLogo.png
    └── unity/
        └── J16ModBuilder.cs
```

---

## License / 开源协议

Released into the public domain under **The Unlicense** — see [LICENSE](LICENSE).
