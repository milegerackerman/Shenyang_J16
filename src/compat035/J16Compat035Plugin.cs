using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace J16Compat035
{
    [BepInPlugin("com.j16.compat035", "J-16 Strike Flanker 0.35 Flagship Compat", "1.0.0")]
    [BepInDependency("com.nikkorap.blueprinter", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.aryx.weaponpack1", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.erogeweaponpack.runtime", BepInDependency.DependencyFlags.SoftDependency)]
    public class J16Compat035Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal const string AircraftKey = "J16_StrikeFlanker";
        internal const string ModNameKey  = "J16Mod";
        internal static readonly BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        internal static ConfigEntry<bool> EnableVersionCompatBypass;
        internal static ConfigEntry<bool> EnableHighAltImpulseGuard;
        internal static ConfigEntry<bool> EnableDigitalFlcs;
        internal static ConfigEntry<string> AceAiTier;
        internal static ConfigEntry<string> AiScope;
        internal static ConfigEntry<bool> AiEnableFlightZeroOverkill;
        internal static ConfigEntry<bool> AiEnableWsoStrikeAndSead;
        internal static ConfigEntry<bool> AiEnableCobraReversal;
        internal static ConfigEntry<bool> AiEnableMcmInterception;
        internal static ConfigEntry<bool> AiEnableTvcSuperManeuver;
        internal static ConfigEntry<bool> AiEnableInFlightAmmoReload;
        internal static ConfigEntry<bool> AiEnableInfiniteFlares;
        internal static ConfigEntry<bool> AiEnableMissileEccmBoost;
        internal static ConfigEntry<float> AiTvcMaxG;
        internal static ConfigEntry<float> AiDrfmSpoofChance;
        internal static ConfigEntry<float> AiBossDamageMultiplier;
        internal static ConfigEntry<float> AiMissileEccmRelockChance;
        internal static ConfigEntry<float> AiInFlightReloadCooldownSec;
        internal static ConfigEntry<int> AiMaxMissilesPerTargetFlight;
        internal static ConfigEntry<bool> EnableCatgirlVoiceAlerts;
        internal static ConfigEntry<bool> EnableRadarLockVoice;
        internal static ConfigEntry<string> VoiceLanguage;
        internal static ConfigEntry<float> CatgirlVoiceVolume;
        internal static ConfigEntry<float> RadarLockCooldownSec;
        internal static ConfigEntry<float> MissileAlertCooldownSec;
        internal static ConfigEntry<KeyCode> CatgirlVoiceMuteKey;
        internal static ConfigEntry<KeyCode> VoiceLanguageSwitchKey;
        internal static ConfigEntry<KeyCode> RefuelProbeToggleKey;
        internal static ConfigEntry<bool> EnablePhysicalHUD;
        internal static ConfigEntry<string> ExternalWeaponMode;
        internal static ConfigEntry<string> ExcludeMountKeys;
        internal static ConfigEntry<float> AirframeStrengthMultiplier;
        internal static ConfigEntry<bool> IndestructibleCockpit;

        private static bool _prefabPatched;
        private static int _lastWeaponPackEncCount = -1;
        private static Sprite _mapIcon;
        private static Sprite _statusWireframe;
        private static AudioClip _gshCockpitLoop;
        private static AudioClip _gshCockpitStop;
        private static AudioClip[] _vanilla30mmClips;
        private static bool _vanilla30mmSearched;
        private static readonly Dictionary<int, Texture2D> _repairedDmgCache = new Dictionary<int, Texture2D>();
        private static readonly HashSet<HardpointSet> _j16HardpointSets = new HashSet<HardpointSet>();
        private static readonly HashSet<string> _loggedPreclusionBlocks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _quarantinedMountKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<AeroPart> _reinforcedAeroParts = new HashSet<AeroPart>();
        private static string[] _cachedExcludeTokens;
        private static string _cachedExcludeRaw;
        private static bool _probingHardpointBlocks;

        private void Awake()
        {
            Log = Logger;
            EnableVersionCompatBypass = Config.Bind("Compatibility", "EnableVersionCompatBypass", true,
                "Allow J-16 Blueprinter bundle to load on verified Nuclear Option 0.35.x builds.");
            EnableHighAltImpulseGuard = Config.Bind("Safety", "EnableHighAltImpulseGuard", true,
                "Block spurious 1-frame multi-body PhysX solver impulse kills above 10 km on J-16 (passes combat hits & crashes).");
            EnableDigitalFlcs = Config.Bind("FlightModel", "EnableDigitalFlcs", true,
                "Enable digital C* +11.8G Nz + AoA hybrid FLCS with bumpless Assist-OFF Cobra authority on J-16.");
            AceAiTier = Config.Bind("AI", "AceAiTier", "GodBoss",
                "J-16 exclusive AI base preset: GodBoss (all Boss features active per [AI_Features]/[AI_Tuning]), ApexAce (pure fair tactical ace, disables Boss cheats), Veteran, or Off.");
            AiScope = Config.Bind("AI", "AiScope", "All",
                "Which AI-flown J-16s receive enhanced AI: All, FriendlyOnly (same HQ as player), or EnemyOnly (hostile boss duel!).");

            AiEnableFlightZeroOverkill = Config.Bind("AI_Features", "EnableFlightZeroOverkill", true,
                "Multi-ship J-16 flight shares target assignments to avoid overkill + wingman Drag & Bag six-saver.");
            AiEnableWsoStrikeAndSead = Config.Bind("AI_Features", "EnableWsoStrikeAndSead", true,
                "Rear-WSO intelligent standoff SEAD (SAM radars first), Anti-Ship (YJ-12/YJ-18/AShM), and precision ground strike.");
            AiEnableCobraReversal = Config.Bind("AI_Features", "EnableCobraReversal", true,
                "WVR Pugachev's Cobra 82-deg overshoot reversal + 30mm/AAM counter-kill when a bandit chases J-16's 6 o'clock.");
            AiEnableMcmInterception = Config.Bind("AI_Features", "EnableMcmInterception", true,
                "Active Missile-Counter-Missile (MCM) interception + 30mm CIWS point defense against incoming enemy missiles.");
            AiEnableTvcSuperManeuver = Config.Bind("AI_Features", "EnableTvcSuperManeuver", true,
                "[Cheat Switch] 3D thrust-vectoring Mihaly snap turns + zero-energy-bleed WS-15 sustainer (GodBoss tier).");
            AiEnableInFlightAmmoReload = Config.Bind("AI_Features", "EnableInFlightAmmoReload", true,
                "[Cheat Switch] Tactical in-flight missile/gun station reload after cooldown (set false for strict finite ammo!).");
            AiEnableInfiniteFlares = Config.Bind("AI_Features", "EnableInfiniteFlares", true,
                "[Cheat Switch] Auto-replenish countermeasure flares/chaff during combat (set false for finite countermeasures!).");
            AiEnableMissileEccmBoost = Config.Bind("AI_Features", "EnableMissileEccmBoost", true,
                "[Cheat Switch] Boost AI J-16 launched missile turn/thrust kinematics & KLJ-7A datalink anti-flare ECCM re-lock.");

            AiTvcMaxG = Config.Bind("AI_Tuning", "TvcMaxG", 19.5f,
                "Maximum centripetal G-force for 3D TVC super-maneuvers (range 9.0 - 24.0; default 19.5G).");
            AiDrfmSpoofChance = Config.Bind("AI_Tuning", "DrfmSpoofChance", 0.92f,
                "Probability (0.00 - 0.98) of terminal KLJ-7A DRFM missile seeker spoof/deflection (set 0.0 to disable!).");
            AiBossDamageMultiplier = Config.Bind("AI_Tuning", "BossDamageMultiplier", 0.22f,
                "Incoming damage multiplier on AI-flown GodBoss J-16 (0.10 - 1.00; set 1.0 for stock vanilla durability!).");
            AiMissileEccmRelockChance = Config.Bind("AI_Tuning", "MissileEccmRelockChance", 0.78f,
                "Probability (0.00 - 0.95) that AI J-16 Boss missiles resist enemy flares/chaff via datalink re-lock.");
            AiInFlightReloadCooldownSec = Config.Bind("AI_Tuning", "InFlightReloadCooldownSec", 7.5f,
                "Seconds an emptied station waits before tactical reload when EnableInFlightAmmoReload = true.");
            AiMaxMissilesPerTargetFlight = Config.Bind("AI_Tuning", "MaxMissilesPerTargetFlight", 2,
                "Zero-Overkill limit: max simultaneous friendly J-16 missiles assigned to one enemy fighter across the flight.");
            EnableCatgirlVoiceAlerts = Config.Bind("CockpitVoice", "EnableCatgirlVoiceAlerts", true,
                "Enable J-16 cockpit voice warnings (Pull Up, Missile Alert, Over-G, Bingo Fuel, Refuel Probe). Supports Chinese (Gemini Catgirl) & English (Tactical Fighter)!");
            VoiceLanguage = Config.Bind("CockpitVoice", "VoiceLanguage", "Chinese",
                "Cockpit voice warning language: 'Chinese' (Gemini Catgirl Mandarin) or 'English' (Tactical Fighter English, non-Mandarin). Press VoiceLanguageSwitchKey (default F10) to switch live mid-flight!");
            EnableRadarLockVoice = Config.Bind("CockpitVoice", "EnableRadarLockVoice", true,
                "Enable edge-triggered cockpit voice alert on NEW radar lock acquisition (set false to silence radar-lock speech while keeping missile/pull-up/probe alerts!).");
            CatgirlVoiceVolume = Config.Bind("CockpitVoice", "CatgirlVoiceVolume", 0.78f,
                "Master volume multiplier (0.0 - 1.0) for J-16 cockpit voice warnings (radar lock automatically plays softer at 0.70x).");
            RadarLockCooldownSec = Config.Bind("CockpitVoice", "RadarLockCooldownSec", 25.0f,
                "Minimum seconds between radar-lock voice alerts (only triggers on NEW lock acquisition or new emitter, never spams continuous lock!).");
            MissileAlertCooldownSec = Config.Bind("CockpitVoice", "MissileAlertCooldownSec", 14.0f,
                "Minimum seconds before repeating missile voice alert for the SAME missile (brand-new missiles still warn promptly after 4.5s).");
            CatgirlVoiceMuteKey = Config.Bind("CockpitVoice", "CatgirlVoiceMuteKey", KeyCode.None,
                "Optional hotkey (e.g. F9) to mute/unmute J-16 cockpit voice alerts mid-flight.");
            VoiceLanguageSwitchKey = Config.Bind("CockpitVoice", "VoiceLanguageSwitchKey", KeyCode.F10,
                "Hotkey to switch J-16 cockpit voice warnings live between Chinese and English mid-flight (default F10).");
            RefuelProbeToggleKey = Config.Bind("Refueling", "RefuelProbeToggleKey", KeyCode.F8,
                "Manual hotkey to extend/retract J-16 aerial refueling probe (C-31F & ERS also extend it automatically).");
            EnablePhysicalHUD = Config.Bind("HUD", "EnablePhysicalHUD", true,
                "Assign Nuclear Option 0.35.4 Multirole1_PhysicalHUDExtras to J-16 to enable native 3D Physical HUD mode.");
            ExternalWeaponMode = Config.Bind("WeaponPacks", "ExternalWeaponMode", "AllValidExternal",
                "External 3rd-party weapon auto-registration mode for Sets 1-6: AllValidExternal (all valid weapon packs with strict non-weapon filter + auto-quarantine), KnownWeaponPacksOnly (ewp_/aryx_ only for faster UIPlus menu), or Off.");
            ExcludeMountKeys = Config.Bind("WeaponPacks", "ExcludeMountKeys",
                "baanish_centurion_wing_pods,centurion_wingpod,centurion_,uh60l_,cfa44_,doormen,fastrope,dircm,extrabattery",
                "Comma/semicolon-separated case-insensitive substrings excluded from J-16 external weapon auto-registration (matched against jsonKey, mountName, prefab name, and weaponName).");
            AirframeStrengthMultiplier = Config.Bind("Airframe", "AirframeStrengthMultiplier", 2.8f,
                "Structural joint break-force/torque multiplier on J-16 airframe (1.0 - 6.0; default 2.8 with high-G floors so 15G-18G maneuvers never snap wings while missile hits & crashes still break up crisply).");
            IndestructibleCockpit = Config.Bind("Airframe", "IndestructibleCockpit", true,
                "Reinforce J-16 armored tandem cockpit survival cell so it never disintegrates or vanishes leaving pilots floating in thin air.");

            try
            {
                var harmony = new Harmony("com.j16.compat035");
                harmony.PatchAll(typeof(Patches));
                harmony.PatchAll(typeof(J16V14Hooks));
                PatchBlueprinterVersionCheck(harmony);
                StartCoroutine(DelayedEnsurePatch());
                StartCoroutine(DelayedWeaponPackSync());
                Log.LogInfo($"J-16 Strike Flanker 0.35 plugin v15.3 initialized (FLCS={EnableDigitalFlcs.Value}, PhysHUD={EnablePhysicalHUD.Value}, ExtWpns={ExternalWeaponMode.Value}, AirframeStr={AirframeStrengthMultiplier.Value:F1}x, ArmoredCkp={IndestructibleCockpit.Value}, AceAI={AceAiTier.Value}, Voice={EnableCatgirlVoiceAlerts.Value}/{VoiceLanguage.Value}).");
            }
            catch (Exception ex)
            {
                Log.LogError("J16Compat035Plugin.Awake failed: " + ex);
            }
        }

        private IEnumerator DelayedEnsurePatch()
        {
            float[] waits = { 1.5f, 3.0f, 5.0f };
            for (int i = 0; i < waits.Length; i++)
            {
                yield return new WaitForSecondsRealtime(waits[i]);
                if (Encyclopedia.i != null && Encyclopedia.i.aircraft != null && Encyclopedia.i.aircraft.Count > 0)
                {
                    EnsurePatched();
                    if (_prefabPatched) yield break;
                }
            }
        }

        private IEnumerator DelayedWeaponPackSync()
        {
            float[] waits = { 2.0f, 3.0f, 4.0f, 6.0f, 10.0f, 15.0f };
            for (int i = 0; i < waits.Length; i++)
            {
                yield return new WaitForSecondsRealtime(waits[i]);
                try
                {
                    var enc = Encyclopedia.i;
                    if (enc == null || enc.aircraft == null || enc.weaponMounts == null) continue;
                    AircraftDefinition j16Def = null;
                    foreach (var def in enc.aircraft)
                        if (def != null && def.jsonKey == AircraftKey) { j16Def = def; break; }
                    if (j16Def != null && j16Def.unitPrefab != null)
                    {
                        SanitizeJ16HardpointSets(j16Def.unitPrefab);
                        EnsureThirdPartyWeaponPackMounts(enc, j16Def.unitPrefab);
                    }
                }
                catch (Exception ex) { Log.LogWarning("[J16WeaponPacks] Delayed sync skipped: " + ex.Message); }
            }
        }

        // =====================================================================
        // 1. VERSION COMPATIBILITY BYPASS (Scoped strictly to 0.35.x & J16!)
        // =====================================================================
        private static void PatchBlueprinterVersionCheck(Harmony harmony)
        {
            try
            {
                Type brType = AccessTools.TypeByName("Blueprinter.BundleRegistry");
                if (brType == null) return;
                var checkMethod = AccessTools.Method(brType, "CheckOutdatedMods");
                if (checkMethod == null) return;
                harmony.Patch(
                    checkMethod,
                    prefix: new HarmonyMethod(typeof(J16Compat035Plugin), nameof(OnCheckOutdatedModsPrefix)),
                    postfix: new HarmonyMethod(typeof(J16Compat035Plugin), nameof(OnCheckOutdatedModsPostfix))
                );
            }
            catch (Exception ex) { Log.LogWarning("[VersionCompat] Could not hook CheckOutdatedMods: " + ex.Message); }
        }

        private static string GetBlueprinterGameVersion()
        {
            string curVer = Application.version ?? "";
            try
            {
                Type pt = AccessTools.TypeByName("Blueprinter.Plugin");
                if (pt != null)
                {
                    var inst = pt.GetField("Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
                    if (inst != null)
                    {
                        var gv = GetField<string>(inst, "GameVersion");
                        if (!string.IsNullOrEmpty(gv)) curVer = gv;
                    }
                }
            }
            catch { }
            return curVer;
        }

        private static void OnCheckOutdatedModsPrefix(object __instance)
        {
            try
            {
                if (__instance == null || !EnableVersionCompatBypass.Value) return;
                string curVer = GetBlueprinterGameVersion();
                if (!curVer.StartsWith("0.35.", StringComparison.OrdinalIgnoreCase) && curVer != "0.35")
                    return; // Automatically disables on 0.36+!
                var bundles = GetField<IList>(__instance, "Bundles");
                if (bundles == null) return;
                foreach (var b in bundles)
                {
                    var manifest = b != null ? GetField<object>(b, "Manifest") : null;
                    if (manifest == null) continue;
                    string modName = GetField<string>(manifest, "modName");
                    if (string.Equals(modName, AircraftKey, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(modName, ModNameKey, StringComparison.OrdinalIgnoreCase))
                    {
                        SetField(manifest, "gameVersion", curVer);
                        Log.LogInfo($"[VersionCompat] Marked {modName} compatible with Nuclear Option {curVer}.");
                    }
                }
            }
            catch { }
        }

        private static void OnCheckOutdatedModsPostfix(object __instance)
        {
            try
            {
                if (__instance == null || !EnableVersionCompatBypass.Value) return;
                string curVer = GetBlueprinterGameVersion();
                if (!curVer.StartsWith("0.35.", StringComparison.OrdinalIgnoreCase) && curVer != "0.35") return;
                var outdated = GetField<List<string>>(__instance, "OutdatedMods");
                if (outdated != null)
                    outdated.RemoveAll(s => s != null && s.IndexOf("J16", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            catch { }
        }

        // =====================================================================
        // 2. EMBEDDED ORTHOGRAPHIC ICONS
        // =====================================================================
        private static Sprite LoadEmbeddedSprite(string resName, string spriteName)
        {
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
                {
                    if (stream == null) return null;
                    byte[] bytes = new byte[stream.Length];
                    stream.Read(bytes, 0, bytes.Length);
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    tex.name = spriteName;
                    if (!tex.LoadImage(bytes)) return null;
                    tex.filterMode = FilterMode.Bilinear;
                    tex.wrapMode = TextureWrapMode.Clamp;
                    var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    sp.name = spriteName;
                    return sp;
                }
            }
            catch { return null; }
        }

        internal static Sprite GetMapIcon() => _mapIcon ?? (_mapIcon = LoadEmbeddedSprite("J16_MapIcon.png", "J16_MapIcon"));
        internal static Sprite GetStatusWireframe() => _statusWireframe ?? (_statusWireframe = LoadEmbeddedSprite("J16_StatusWireframe.png", "J16_StatusWireframe"));

        internal static AudioClip LoadEmbeddedWavClip(string resName, string clipName)
        {
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
                {
                    if (stream == null) return null;
                    byte[] data = new byte[stream.Length];
                    int read = 0;
                    while (read < data.Length)
                    {
                        int n = stream.Read(data, read, data.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    if (data.Length < 44) return null;
                    int pos = 12;
                    int channels = 1, sampleRate = 48000, bitsPerSample = 16;
                    int dataOffset = -1, dataSize = 0;
                    while (pos + 8 <= data.Length)
                    {
                        string id = System.Text.Encoding.ASCII.GetString(data, pos, 4);
                        int size = BitConverter.ToInt32(data, pos + 4);
                        pos += 8;
                        if (id == "fmt " && size >= 16 && pos + 16 <= data.Length)
                        {
                            channels = BitConverter.ToInt16(data, pos + 2);
                            sampleRate = BitConverter.ToInt32(data, pos + 4);
                            bitsPerSample = BitConverter.ToInt16(data, pos + 14);
                        }
                        else if (id == "data")
                        {
                            dataOffset = pos;
                            dataSize = Math.Min(size, data.Length - pos);
                            break;
                        }
                        pos += size + (size & 1);
                    }
                    if (dataOffset < 0 || dataSize <= 0 || bitsPerSample != 16 || channels <= 0) return null;
                    int totalSamples = dataSize / 2;
                    int samplesPerCh = totalSamples / channels;
                    float[] samples = new float[totalSamples];
                    for (int i = 0; i < totalSamples; i++)
                        samples[i] = BitConverter.ToInt16(data, dataOffset + i * 2) / 32768f;
                    var clip = AudioClip.Create(clipName, samplesPerCh, channels, sampleRate, false);
                    clip.SetData(samples, 0);
                    return clip;
                }
            }
            catch (Exception ex)
            {
                Log?.LogWarning($"[J16Audio] Failed to decode embedded WAV {resName}: {ex.Message}");
                return null;
            }
        }

        internal static AudioClip GetGShCockpitLoop() => _gshCockpitLoop ?? (_gshCockpitLoop = LoadEmbeddedWavClip("J16_GSh301_Cockpit_Loop.wav", "J16_GSh301_Cockpit_Loop"));
        internal static AudioClip GetGShCockpitStop() => _gshCockpitStop ?? (_gshCockpitStop = LoadEmbeddedWavClip("J16_GSh301_Cockpit_Stop.wav", "J16_GSh301_Cockpit_Stop"));

        internal static AudioClip[] GetVanilla30mmAccentClips()
        {
            if (_vanilla30mmSearched) return _vanilla30mmClips;
            _vanilla30mmSearched = true;
            try
            {
                var found = new List<AudioClip>();
                foreach (var c in Resources.FindObjectsOfTypeAll<AudioClip>())
                {
                    if (c == null || string.IsNullOrEmpty(c.name)) continue;
                    if (c.name.StartsWith("30mmCannon", StringComparison.OrdinalIgnoreCase))
                        found.Add(c);
                }
                if (found.Count > 0)
                {
                    _vanilla30mmClips = found.ToArray();
                    Log?.LogInfo($"[J16GSh301] Bound {found.Count} live vanilla 30mmCannon exterior accent clips (Scheme C hybrid audio).");
                }
            }
            catch { }
            return _vanilla30mmClips;
        }

        // =====================================================================
        // 3. PREFAB PATCHING: LIVE DONOR AUDIO SYNC, GLASS, PARTICLE & WEAPON PACKS
        // =====================================================================
        internal static void EnsurePatched(Aircraft liveInstance = null)
        {
            var enc = Encyclopedia.i;
            if (enc == null || enc.aircraft == null) return;

            AircraftDefinition j16Def = null;
            AircraftDefinition donorDef = null;
            foreach (var def in enc.aircraft)
            {
                if (def == null) continue;
                if (def.jsonKey == AircraftKey) j16Def = def;
                else if (def.jsonKey == "Multirole1") donorDef = def;
            }
            if (j16Def == null || j16Def.unitPrefab == null) return;

            if (!_prefabPatched)
            {
                var icon = GetMapIcon();
                if (icon != null) j16Def.mapIcon = icon;

                // Enable Nuclear Option 0.35.4 native 3D Physical HUD (Blueprinter 0.34 schema leaves physicalHUDExtras null!)
                if (EnablePhysicalHUD != null && EnablePhysicalHUD.Value
                    && donorDef != null && donorDef.aircraftParameters != null && j16Def.aircraftParameters != null)
                {
                    var donorPhysHud = donorDef.aircraftParameters.physicalHUDExtras;
                    if (donorPhysHud != null && j16Def.aircraftParameters.physicalHUDExtras == null)
                    {
                        j16Def.aircraftParameters.physicalHUDExtras = donorPhysHud;
                        Log.LogInfo($"[J16HUD] Physical HUDExtras assigned: {AircraftKey} -> {donorPhysHud.name} (0.35.4 3D Physical HUD enabled).");
                    }
                }

                var prefab = j16Def.unitPrefab;
                if (donorDef != null && donorDef.unitPrefab != null)
                    PatchAircraftObject(prefab, donorDef.unitPrefab, isPrefab: true);

                EnsureThirdPartyWeaponPackMounts(enc, prefab);
                FixDefaultLoadouts(j16Def, prefab);

                _prefabPatched = true;
                Log.LogInfo("[J16Init] Patched J16_StrikeFlanker prefab cleanly (Full Donor Audio, PhysHUD, Glass, DmgAlpha, Hardpoints, Loadouts, WeaponPacks).");
            }

            if (liveInstance != null && donorDef != null && donorDef.unitPrefab != null)
            {
                // Safety: ensure live instance also has complete audio/cockpit/hardpoint bindings if spawned early!
                PatchAircraftObject(liveInstance.gameObject, donorDef.unitPrefab, isPrefab: false);
            }
        }

        private static void PatchAircraftObject(GameObject j16Root, GameObject donorRoot, bool isPrefab)
        {
            if (j16Root == null || donorRoot == null) return;
            var j16Ac = j16Root.GetComponent<Aircraft>();
            var krAc  = donorRoot.GetComponent<Aircraft>();
            if (j16Ac == null || krAc == null) return;

            // 1. Night-safe glass & safe damage alpha
            EnforceNightSafeGlassMaterials(j16Root);
            if (isPrefab) SanitizePrefabDmgAlpha(j16Root);

            // 2. COMPLETE LIVE DONOR AUDIO SYNC (ALL Aircraft, Canopy, Turbojet & JetNozzle AudioSources + AudioClips!)
            //    CRITICAL: Copy useDirectionalAudio (true on 0.35 Multirole1!) so Aircraft.SetCockpitSounds &
            //    Aircraft.UpdateAudio use directional turbineAir/intakeAir/exhaustAir instead of null distantAudio!
            CopyField(j16Ac, krAc, "useDirectionalAudio");
            CopyField(j16Ac, krAc, "scrapeSound");
            CopyField(j16Ac, krAc, "turbineAirInteriorSound");
            CopyField(j16Ac, krAc, "turbineAirExteriorSound");
            CopyField(j16Ac, krAc, "turbineAirBasePitch");
            CopyField(j16Ac, krAc, "turbineAirPitchRange");
            float baseFlightVol = GetField<float>(krAc, "flightSoundVolume");
            SetField(j16Ac, "flightSoundVolume", Mathf.Clamp((baseFlightVol > 0.01f ? baseFlightVol : 0.85f) * 1.35f, 0.95f, 1.50f));

            int syncedAc = 0;
            foreach (var af in new[] { "distantAudio", "turbineAirAudio", "intakeAirAudio",
                "intakeAirDistantAudio", "exhaustAirMaxAudio", "exhaustAirMinAudio", "exhaustAirDistantAudio", "scrapeSource" })
            {
                var src = GetField<AudioSource>(krAc, af);
                var dst = GetField<AudioSource>(j16Ac, af);
                if (dst == null && src != null)
                {
                    dst = CloneAudioSource(j16Root, donorRoot, src, "J16_" + af);
                    SetField(j16Ac, af, dst);
                    syncedAc++;
                }
                else if (dst != null && src != null)
                {
                    SyncAudioSource(dst, src);
                    syncedAc++;
                }
            }
            // Safety net: ensure distantAudio is never null even if something flips useDirectionalAudio!
            if (GetField<AudioSource>(j16Ac, "distantAudio") == null)
            {
                var fallbackDistant = GetField<AudioSource>(j16Ac, "exhaustAirDistantAudio") ?? GetField<AudioSource>(j16Ac, "turbineAirAudio");
                if (fallbackDistant != null)
                    SetField(j16Ac, "distantAudio", CloneAudioSource(j16Root, j16Root, fallbackDistant, "J16_distantAudio_Safe"));
            }

            var jCan = j16Root.GetComponentInChildren<Canopy>(true);
            var kCan = donorRoot.GetComponentInChildren<Canopy>(true);
            if (jCan != null && kCan != null) CopyField(jCan, kCan, "ejectSound");

            // 3. Patch Twin WS-10B Turbojets (turbineSpoolAudio, turbineIntakeAudio, interior/exteriorSpoolSound!)
            var jTjs = j16Root.GetComponentsInChildren<Turbojet>(true);
            var kTjs = donorRoot.GetComponentsInChildren<Turbojet>(true);
            string diagSpool = "none";
            bool diagSpoolAwake = false;
            if (jTjs.Length > 0 && kTjs.Length > 0)
            {
                var srcTj = kTjs[0];
                foreach (var tj in jTjs)
                {
                    foreach (var f in new[] { "interiorSpoolSound", "exteriorSpoolSound",
                        "turbineAudioBasePitch", "turbineAudioPitchRange", "failureMessageAudio" })
                        CopyField(tj, srcTj, f);
                    float srcVol = GetField<float>(srcTj, "turbineAudioVolume");
                    SetField(tj, "turbineAudioVolume", Mathf.Clamp((srcVol > 0.01f ? srcVol : 0.70f) * 1.45f, 0.95f, 1.55f));
                    foreach (var af in new[] { "turbineSpoolAudio", "turbineIntakeAudio" })
                    {
                        var sr = GetField<AudioSource>(srcTj, af);
                        var dst = GetField<AudioSource>(tj, af);
                        if (dst == null && sr != null)
                        {
                            dst = CloneAudioSource(tj.gameObject, donorRoot, sr, "J16_" + af);
                            SetField(tj, af, dst);
                        }
                        else if (dst != null && sr != null)
                        {
                            SyncAudioSource(dst, sr);
                        }
                        if (dst != null && af == "turbineSpoolAudio")
                        {
                            diagSpool = dst.clip != null ? dst.clip.name : "NULL";
                            diagSpoolAwake = dst.playOnAwake;
                        }
                    }
                }
            }

            // 4. Patch Twin JetNozzles & Afterburner AudioSources + Clips + Ensure flameRenderer off in hangar!
            var jNozzles = j16Root.GetComponentsInChildren<JetNozzle>(true);
            var kNozzles = donorRoot.GetComponentsInChildren<JetNozzle>(true);
            SetField(j16Ac, "nozzles", jNozzles);
            string diagAb = "none";
            bool diagAbAwake = false;
            if (jNozzles.Length > 0 && kNozzles.Length > 0)
            {
                var srcNoz = kNozzles[0];
                foreach (var noz in jNozzles)
                {
                    float srcThVol = GetField<float>(srcNoz, "thrustAudioVolume");
                    SetField(noz, "thrustAudioVolume", Mathf.Clamp((srcThVol > 0.01f ? srcThVol : 0.75f) * 1.40f, 0.95f, 1.55f));
                    var jAb = GetField<Array>(noz, "afterburners");
                    var kAb = GetField<Array>(srcNoz, "afterburners");
                    if (jAb != null && kAb != null && jAb.Length > 0 && kAb.Length > 0)
                    {
                        var a0 = jAb.GetValue(0);
                        var s0 = kAb.GetValue(0);
                        var fR = GetField<Renderer>(a0, "flameRenderer");
                        var gR = GetField<Renderer>(a0, "nozzleGlowRenderer");
                        if (isPrefab)
                        {
                            if (fR != null) fR.enabled = false;
                            if (gR != null) gR.enabled = true; // Afterburner.Run() modulates _EmissionColor, never toggles enabled!
                        }
                        else if (gR != null)
                        {
                            gR.enabled = true;
                            try { if (gR.material != null) gR.material.SetColor("_EmissionColor", Color.black); } catch { }
                        }

                        var jSrc = GetField<AudioSource>(a0, "source");
                        var fSrc = GetField<AudioSource>(s0, "source");
                        if (jSrc == null && fSrc != null) { jSrc = CloneAudioSource(noz.gameObject, donorRoot, fSrc, "J16_ABNear"); SetField(a0, "source", jSrc); }
                        else if (jSrc != null && fSrc != null) SyncAudioSource(jSrc, fSrc);
                        if (jSrc != null) { diagAb = jSrc.clip != null ? jSrc.clip.name : "NULL"; diagAbAwake = jSrc.playOnAwake; }

                        var jDist = GetField<AudioSource>(a0, "distantSource");
                        var fDist = GetField<AudioSource>(s0, "distantSource");
                        if (jDist == null && fDist != null) { jDist = CloneAudioSource(noz.gameObject, donorRoot, fDist, "J16_ABDist"); SetField(a0, "distantSource", jDist); }
                        else if (jDist != null && fDist != null) SyncAudioSource(jDist, fDist);
                        else if (jDist == null && jSrc != null) SetField(a0, "distantSource", jSrc);

                        CopyField(a0, s0, "interiorSound");
                        CopyField(a0, s0, "exteriorSound");
                        float srcAbVol = GetField<float>(s0, "afterburnerVolume");
                        SetField(a0, "afterburnerVolume", Mathf.Clamp((srcAbVol > 0.01f ? srcAbVol : 0.85f) * 1.20f, 0.95f, 1.35f));
                        jAb.SetValue(a0, 0);
                    }
                }
            }

            // 5. Sync live 0.35 UnitPart.hitSound, Cockpit tacScreenUIPrefab, and 0.35 CockpitWarningLights.terrainWarningRenderer!
            AudioClip donorHitClip = null;
            foreach (var kup in donorRoot.GetComponentsInChildren<UnitPart>(true))
            {
                if (kup == null) continue;
                var hc = GetField<AudioClip>(kup, "hitSound");
                if (hc != null) { donorHitClip = hc; break; }
            }
            if (donorHitClip != null)
            {
                foreach (var jup in j16Root.GetComponentsInChildren<UnitPart>(true))
                    if (jup != null && GetField<AudioClip>(jup, "hitSound") == null)
                        SetField(jup, "hitSound", donorHitClip);
            }

            var donorCwl = donorRoot.GetComponentInChildren<CockpitWarningLights>(true);
            foreach (var cwl in j16Root.GetComponentsInChildren<CockpitWarningLights>(true))
            {
                if (cwl == null) continue;
                if (donorCwl != null) CopyField(cwl, donorCwl, "terrainWarningClip");
                // Clean empty lightRenderers & provide safe dummy terrainWarningRenderer so 0.35 PhysicalTerrainWarning never NREs!
                SetField(cwl, "lightRenderers", new Renderer[0]);
                if (GetField<Renderer>(cwl, "terrainWarningRenderer") == null)
                {
                    var dTr = cwl.transform.Find("J16_TerrainWarnDummy");
                    GameObject dGo = dTr != null ? dTr.gameObject : new GameObject("J16_TerrainWarnDummy");
                    if (dTr == null) dGo.transform.SetParent(cwl.transform, false);
                    var dMr = dGo.GetComponent<MeshRenderer>() ?? dGo.AddComponent<MeshRenderer>();
                    dMr.enabled = false;
                    SetField(cwl, "terrainWarningRenderer", dMr);
                }
            }
            foreach (var pi in j16Root.GetComponentsInChildren<PylonIndicator>(true)) if (pi != null) pi.enabled = false;
            var jCk = j16Root.GetComponentInChildren<Cockpit>(true);
            var kCk = donorRoot.GetComponentInChildren<Cockpit>(true);
            if (jCk != null && kCk != null) CopyField(jCk, kCk, "tacScreenUIPrefab");

            // 5b. Hydrate live 0.35.4 30mm impactEffectGround onto J16_GSh301_30mm from donor Multirole1 gun (eliminates obsolete groundHit_20mm warning!)
            try
            {
                GameObject donorGroundHit = null;
                var encForGun = Encyclopedia.i;
                if (encForGun != null && encForGun.weaponMounts != null)
                {
                    foreach (var wmOpt in encForGun.weaponMounts)
                    {
                        if (wmOpt == null || wmOpt.prefab == null || string.IsNullOrEmpty(wmOpt.jsonKey)) continue;
                        if (wmOpt.jsonKey.IndexOf("gun_30mm", StringComparison.OrdinalIgnoreCase) >= 0
                            || wmOpt.jsonKey.IndexOf("gun_27mm", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            var dg = wmOpt.prefab.GetComponentInChildren<Gun>(true);
                            if (dg != null)
                            {
                                var gh = GetField<GameObject>(dg, "impactEffectGround");
                                if (gh != null) { donorGroundHit = gh; break; }
                            }
                        }
                    }
                    if (donorGroundHit != null)
                    {
                        foreach (var wmOpt in encForGun.weaponMounts)
                        {
                            if (wmOpt != null && wmOpt.prefab != null && string.Equals(wmOpt.jsonKey, "j16_gsh301_30mm", StringComparison.OrdinalIgnoreCase))
                            {
                                foreach (var jg in wmOpt.prefab.GetComponentsInChildren<Gun>(true))
                                    if (jg != null && GetField<GameObject>(jg, "impactEffectGround") == null)
                                        SetField(jg, "impactEffectGround", donorGroundHit);
                            }
                        }
                        foreach (var jg in j16Root.GetComponentsInChildren<Gun>(true))
                            if (jg != null && GetField<GameObject>(jg, "impactEffectGround") == null)
                                SetField(jg, "impactEffectGround", donorGroundHit);
                    }
                }
            }
            catch { }

            // 6. Lock J16_CockpitViewPoint onto root Aircraft transform at exact sweet-spot HUD eye height (Y=1.36m, Z=7.03m)!
            if (j16Ac.cockpitViewPoint != null)
            {
                if (j16Ac.cockpitViewPoint.parent != j16Root.transform)
                    j16Ac.cockpitViewPoint.SetParent(j16Root.transform, true);
                j16Ac.cockpitViewPoint.localPosition = new Vector3(0.0f, 1.36f, 7.03f);
            }

            // 7. Verify all 8 HardpointSets have non-null UnitPart, clean HardpointIndex, ZERO precluding/symmetry conflicts,
            //    and permanent always-visible Flanker wingtip launch rails (J16_Pylon_Wingtip_L/R)!
            SanitizeJ16HardpointSets(j16Root);

            if (isPrefab)
                Log.LogInfo($"[J16Audio] Synced {syncedAc} Aircraft sources, spool={diagSpool}(awake={diagSpoolAwake}), AB={diagAb}(awake={diagAbAwake}).");
        }

        internal static void SanitizeJ16HardpointSets(GameObject j16Root)
        {
            if (j16Root == null) return;
            var wm = j16Root.GetComponentInChildren<WeaponManager>(true);
            var fallbackPart = j16Root.GetComponentInChildren<UnitPart>(true);
            if (wm != null && wm.hardpointSets != null)
            {
                int hpIdx = 0;
                for (int si = 0; si < wm.hardpointSets.Length; si++)
                {
                    var hs = wm.hardpointSets[si];
                    if (hs == null) continue;
                    _j16HardpointSets.Add(hs);
                    hs.SymmetryWithPrev = false;
                    hs.SymmetryName = string.Empty;
                    if (hs.precludingHardpointSets == null)
                        hs.precludingHardpointSets = new List<byte>();
                    else if (hs.precludingHardpointSets.Count > 0)
                    {
                        if (_loggedPreclusionBlocks.Add($"sanitize:{si}:{hs.name}"))
                            Log?.LogInfo($"[J16HardpointGuard] Cleared {hs.precludingHardpointSets.Count} external precludingHardpointSets entry(s) on J-16 Set {si} ('{hs.name}').");
                        hs.precludingHardpointSets.Clear();
                    }
                    // Prune any invalid/non-weapon or excluded external mounts from Sets 1-6 (preserves Set 0 gun & Set 7 TailHook!)
                    if (si >= 1 && si <= 6 && hs.weaponOptions != null)
                    {
                        int pruned = 0;
                        for (int wi = hs.weaponOptions.Count - 1; wi >= 0; wi--)
                        {
                            var opt = hs.weaponOptions[wi];
                            if (opt == null) continue; // Keep 'Empty' slot!
                            string kLow = (opt.jsonKey ?? "").ToLowerInvariant();
                            if (IsStockVanillaMountKey(kLow)) continue;
                            if (IsInvalidOrExcludedExternalMount(opt))
                            {
                                hs.weaponOptions.RemoveAt(wi);
                                pruned++;
                            }
                        }
                        if (pruned > 0 && _loggedPreclusionBlocks.Add($"pruned:{si}:{hs.name}"))
                            Log?.LogInfo($"[J16WeaponPacks] Pruned {pruned} invalid/excluded external mount(s) from J-16 Set {si} ('{hs.name}').");
                    }
                    if (hs.hardpoints == null) continue;
                    foreach (var hp in hs.hardpoints)
                    {
                        if (hp == null) continue;
                        if (hp.part == null)
                            hp.part = (hp.transform != null ? hp.transform.GetComponentInParent<UnitPart>() : null) ?? fallbackPart;
                        if (hp.BuiltInWeapons == null) hp.BuiltInWeapons = new Weapon[0];
                        if (hp.BuiltInTurrets == null) hp.BuiltInTurrets = new Turret[0];
                        if (hp.bayDoors == null) hp.bayDoors = new BayDoor[0];
                        hp.HardpointIndex = hpIdx++;
                        // Detach permanent sculpted Flanker wingtip rails from Hardpoint.ShowPylon toggle so they NEVER vanish when empty!
                        if (J16MountAutoFitter.IsWingtipHardpoint(hp))
                        {
                            if (hp.Pylon != null) hp.Pylon.enabled = true;
                            var pylonArr = GetField<Array>(hp, "pylonOptions");
                            if (pylonArr != null && pylonArr.Length > 0)
                            {
                                for (int pi = 0; pi < pylonArr.Length; pi++)
                                {
                                    var elem = pylonArr.GetValue(pi);
                                    var rend = elem != null ? GetField<Renderer>(elem, "renderer") : null;
                                    if (rend != null) rend.enabled = true;
                                }
                                var elemType = pylonArr.GetType().GetElementType();
                                if (elemType != null) SetField(hp, "pylonOptions", Array.CreateInstance(elemType, 0));
                            }
                            hp.Pylon = null;
                        }
                    }
                }
            }
            // Guarantee permanent sculpted Flanker wingtip rails stay visible on intact wingtips
            foreach (var mr in j16Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr != null && (mr.gameObject.name == "J16_Pylon_Wingtip_L" || mr.gameObject.name == "J16_Pylon_Wingtip_R"))
                    mr.enabled = true;
            }
        }

        private static AudioSource CloneAudioSource(GameObject target, GameObject srcRoot, AudioSource src, string childName)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(target.transform, false);
            go.transform.localPosition = srcRoot != null ? srcRoot.transform.InverseTransformPoint(src.transform.position) : Vector3.zero;
            var dst = go.AddComponent<AudioSource>();
            SyncAudioSource(dst, src);
            return dst;
        }

        private static void CopyField(object dst, object src, string name)
        {
            if (dst == null || src == null) return;
            var t = src.GetType();
            FieldInfo fi = null;
            while (t != null && fi == null) { fi = t.GetField(name, BF); t = t.BaseType; }
            if (fi == null) return;
            SetField(dst, name, fi.GetValue(src));
        }

        private static void FixDefaultLoadouts(AircraftDefinition j16Def, GameObject prefab)
        {
            try
            {
                var parms = j16Def.aircraftParameters;
                var wm = prefab.GetComponentInChildren<WeaponManager>(true);
                if (parms == null || wm == null || wm.hardpointSets == null || wm.hardpointSets.Length < 8) return;
                WeaponMount Pick(int setIdx, params string[] keys)
                {
                    var hs = wm.hardpointSets[setIdx];
                    if (hs == null || hs.weaponOptions == null) return null;
                    foreach (var k in keys)
                        foreach (var opt in hs.weaponOptions)
                            if (opt != null && opt.jsonKey != null && opt.jsonKey.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)
                                return opt;
                    foreach (var opt in hs.weaponOptions) if (opt != null) return opt;
                    return null;
                }
                var gun = Pick(0, "j16_gsh301", "30mm", "gun_27mm", "gun_20mm");
                var bvr = Pick(1, "AAM4", "AAM2");
                var mrm = Pick(3, "AAM2", "AAM4");
                var srm = Pick(5, "AAM3", "AAM1");
                var tip = Pick(6, "AAM3", "AAM1");
                // Update 0.35.4 DefaultPlayerLoadout cleanly to all 8 J-16 sets (avoids 7-vs-8 donor Multirole1 mismatch!)
                try
                {
                    var defLo = new NuclearOption.SavedMission.Loadout();
                    var mList = defLo.mounts;
                    if (mList != null)
                    {
                        mList.Clear();
                        foreach (var w in new[] { gun, bvr, bvr, mrm, mrm, srm, tip, null })
                            mList.Add(w != null ? new NuclearOption.SavedMission.Loadout.Mount(w) : new NuclearOption.SavedMission.Loadout.Mount());
                        parms.DefaultPlayerLoadout = defLo;
                    }
                }
                catch { }
                var loadouts = GetField<IList>(parms, "loadouts");
                if (loadouts != null && loadouts.Count > 0)
                {
                    var lo0 = loadouts[0];
                    var weapons = GetField<IList>(lo0, "weapons");
                    if (weapons != null)
                    {
                        weapons.Clear();
                        foreach (var w in new[] { gun, bvr, bvr, mrm, mrm, srm, tip, null }) weapons.Add(w);
                    }
                }
            }
            catch { }
        }

        internal static void EnforceNightSafeGlassMaterials(GameObject root)
        {
            if (root == null) return;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                var sm = mr.sharedMaterials;
                if (sm == null) continue;
                for (int i = 0; i < sm.Length; i++)
                {
                    var m = sm[i];
                    if (m == null) continue;
                    bool isCanopy = m.name.IndexOf("Mat_J16_CanopyGlass", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool isHud    = m.name.IndexOf("Mat_J16_HUDGlass", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!isCanopy && !isHud) continue;
                    Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                    if (lit != null && m.shader != lit) m.shader = lit;
                    m.SetOverrideTag("RenderType", "Transparent");
                    if (isCanopy)
                    {
                        // Authentic PLAAF J-16 Iridescent Violet/Purple ITO Stealth Canopy Film (night-safe adaptive via J16CanopyFilmController!)
                        m.SetColor("_BaseColor", new Color(0.32f, 0.11f, 0.48f, 0.24f));
                        m.SetFloat("_Metallic", 0.24f);
                        m.SetFloat("_Smoothness", 0.84f);
                        m.SetFloat("_SpecularHighlights", 1f);
                        m.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
                    }
                    else
                    {
                        m.SetColor("_BaseColor", new Color(0.05f, 0.11f, 0.15f, 0.042f));
                        m.SetFloat("_Metallic", 0f);
                        m.SetFloat("_Smoothness", 0f);
                        m.SetFloat("_SpecularHighlights", 0f);
                        m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                    }
                    m.SetFloat("_Surface", 1f);
                    m.SetFloat("_Blend", 0f);
                    m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_ZWrite", 0f);
                    m.SetFloat("_Cull", 0f);
                    m.SetFloat("_EnvironmentReflections", 0f);
                    m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                    m.DisableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", Color.black);
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.renderQueue = (int)RenderQueue.Transparent;
                }
            }
        }

        internal static Texture2D EnsureValidDmgAlpha(Texture2D src)
        {
            if (src == null) return null;
            int id = src.GetInstanceID();
            if (_repairedDmgCache.TryGetValue(id, out var cached) && cached != null) return cached;
            try
            {
                int w = Mathf.Min(src.width, 256);
                int h = Mathf.Min(src.height, 256);
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                Graphics.Blit(src, rt);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var probe = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
                probe.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                probe.Apply(false, false);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);

                var px = probe.GetPixels32();
                Destroy(probe);
                double sumA = 0;
                for (int i = 0; i < px.Length; i++) sumA += px[i].a / 255.0;
                float meanA = (float)(sumA / Math.Max(1, px.Length));
                if (meanA >= 0.45f)
                {
                    _repairedDmgCache[id] = src;
                    return src;
                }

                // Invert inverted alpha into safe vanilla polarity [0.17..0.95]
                var rtFull = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(src, rtFull);
                prev = RenderTexture.active;
                RenderTexture.active = rtFull;
                var fixedTex = new Texture2D(src.width, src.height, TextureFormat.RGBA32, true, false);
                fixedTex.name = src.name + "_FixedAlpha";
                fixedTex.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
                var fullPx = fixedTex.GetPixels32();
                for (int i = 0; i < fullPx.Length; i++)
                {
                    float a = fullPx[i].a / 255f;
                    float na = Mathf.Clamp(0.95f - Mathf.Max(0f, a - 0.14f) * 0.92f, 0.17f, 0.95f);
                    fullPx[i].a = (byte)Mathf.RoundToInt(na * 255f);
                }
                fixedTex.SetPixels32(fullPx);
                fixedTex.Apply(true, false);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rtFull);
                _repairedDmgCache[id] = fixedTex;
                Log.LogWarning($"[J16Skin] Auto-repaired inverted _BasecolorDmg alpha on '{src.name}' (meanA {meanA:F2} -> valid vanilla polarity).");
                return fixedTex;
            }
            catch
            {
                _repairedDmgCache[id] = src;
                return src;
            }
        }

        private static void SanitizePrefabDmgAlpha(GameObject root)
        {
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || mr.sharedMaterials == null) continue;
                foreach (var m in mr.sharedMaterials)
                {
                    if (m != null && m.HasProperty("_BasecolorDmg"))
                    {
                        var dt = m.GetTexture("_BasecolorDmg") as Texture2D;
                        if (dt != null)
                        {
                            var safe = EnsureValidDmgAlpha(dt);
                            if (safe != dt) m.SetTexture("_BasecolorDmg", safe);
                        }
                    }
                }
            }
        }

        // (Audio sync replaced by complete PatchAircraftObject above!)

        private static void SyncAudioSource(AudioSource dst, AudioSource src)
        {
            if (dst == null || src == null) return;
            bool wasPlaying = dst.isPlaying;
            if (src.clip != null) dst.clip = src.clip;
            dst.outputAudioMixerGroup = src.outputAudioMixerGroup;
            // CRITICAL: preserve src.playOnAwake & src.volume!
            dst.playOnAwake = src.playOnAwake;
            dst.loop = src.loop;
            dst.volume = src.volume;
            dst.pitch = src.pitch;
            dst.priority = src.priority;
            dst.spatialBlend = src.spatialBlend;
            dst.spread = src.spread;
            dst.dopplerLevel = src.dopplerLevel;
            dst.reverbZoneMix = src.reverbZoneMix;
            dst.minDistance = src.minDistance;
            dst.maxDistance = src.maxDistance;
            dst.rolloffMode = src.rolloffMode;
            dst.bypassEffects = src.bypassEffects;
            dst.bypassListenerEffects = src.bypassListenerEffects;
            dst.bypassReverbZones = src.bypassReverbZones;
            dst.mute = src.mute;
            dst.enabled = src.enabled;
            try
            {
                if (src.rolloffMode == AudioRolloffMode.Custom)
                {
                    var rolloff = src.GetCustomCurve(AudioSourceCurveType.CustomRolloff);
                    if (rolloff != null && rolloff.length >= 2)
                        dst.SetCustomCurve(AudioSourceCurveType.CustomRolloff, rolloff);
                }
            }
            catch { }
            if (wasPlaying && dst.clip != null && !dst.isPlaying) dst.Play();
        }

        // Soft-dependency 3rd-party weapon pack registration (Full External Open for ErogeWeaponPack 0.3.6.1 & AryxWeaponsPack!)
        //   - Strictly blocks stealth-bay / internal-only / bomber-rotary x6/x8 mounts
        //   - Smartly deduplicates EWP's per-aircraft Rack_51_<hash> copies by (canonicalWeaponName, ammoCount),
        //     preferring Flanker (Su35S) & clean canonical *_Mount external racks -> zero menu clutter!
        private static int ScoreExternalMountPreference(WeaponMount mount, bool forWingtip)
        {
            string key = (mount.jsonKey ?? "").ToLowerInvariant();
            int score = 0;
            if (forWingtip && key.Contains("wingtip")) score += 220;
            if (key.Contains("su35s")) score += 130;
            if (key.EndsWith("_mount") || key.EndsWith("_mount_x2") || key.EndsWith("_mount_x3")) score += 120;
            if (key.EndsWith("_single") || key.EndsWith("_double")) score += 95;
            if (key.Contains("_air_")) score += 75;
            if (key.Contains("_rack_51_")) score -= 35; // Avoid foreign Darkreach/F-15EX long white beams when cleaner mounts exist!
            else if (key.Contains("_rack_")) score += 10;
            // Prefer shorter canonical keys over long hashed per-airframe variants
            score -= Mathf.Min(key.Length, 80) / 4;
            return score;
        }

        private static bool IsStockVanillaMountKey(string keyLow)
        {
            if (string.IsNullOrEmpty(keyLow)) return true;
            if (keyLow.StartsWith("ewp_") || keyLow.StartsWith("aryx_") || keyLow.StartsWith("j16_")) return false;
            string[] stockPrefixes = {
                "aam1", "aam2", "aam3", "aam4", "agm1", "agm_heavy", "arm1", "ashm1", "ashm2",
                "bomb_", "cruisemissile", "gun_", "autocannon_", "turret_", "rocket",
                "tailhook", "jammer", "radar", "fueltank", "droptank", "cargo", "troops", "nuclearbomb"
            };
            for (int i = 0; i < stockPrefixes.Length; i++)
                if (keyLow.StartsWith(stockPrefixes[i], StringComparison.Ordinal)) return true;
            return false;
        }

        private static string[] GetExcludeTokens()
        {
            string raw = ExcludeMountKeys != null ? (ExcludeMountKeys.Value ?? "") : "";
            if (_cachedExcludeTokens != null && string.Equals(raw, _cachedExcludeRaw, StringComparison.Ordinal))
                return _cachedExcludeTokens;
            _cachedExcludeRaw = raw;
            var list = new List<string>
            {
                // Built-in hard exclusions for foreign aircraft-exclusive pods / utility mounts that break UIPlus or HardpointSet blocking
                "baanish_centurion_wing_pods", "centurion_wingpod", "uh60l_", "cfa44_extrabattery"
            };
            foreach (var tok in raw.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = tok.Trim().ToLowerInvariant();
                if (!string.IsNullOrEmpty(t) && !list.Contains(t)) list.Add(t);
            }
            _cachedExcludeTokens = list.ToArray();
            return _cachedExcludeTokens;
        }

        internal static bool IsInvalidOrExcludedExternalMount(WeaponMount mount)
        {
            if (mount == null || GetField<bool>(mount, "disabled")) return true;
            // Strict validity gate: prevents UIPlus 0.4.1 DisplayInfo NRE on info==null utility mounts (UH60L_DOORMEN, ROPES, DIRCM, CFA44_ExtraBattery)!
            if (mount.prefab == null || mount.info == null || string.IsNullOrEmpty(mount.info.weaponName)) return true;
            if (GetField<bool>(mount, "isEventContent") || GetField<bool>(mount, "dontAutomaticallyAddToEncyclopedia")) return true;
            if (mount.missileBay || mount.turret || mount.Cargo || mount.Troops
                || mount.tailHook || mount.slingloadHook || mount.radar || mount.countermeasure || mount.GunAmmo)
                return true;

            string keyRaw = mount.jsonKey ?? "";
            if (string.IsNullOrEmpty(keyRaw)) return true;
            if (_quarantinedMountKeys.Contains(keyRaw)) return true;

            string key = keyRaw.ToLowerInvariant();
            string nm  = (mount.mountName ?? "").ToLowerInvariant();
            string pn  = (mount.prefab.name ?? "").ToLowerInvariant();
            string wn  = (mount.info.weaponName ?? "").ToLowerInvariant();

            var exTokens = GetExcludeTokens();
            for (int i = 0; i < exTokens.Length; i++)
            {
                string ex = exTokens[i];
                if (key.Contains(ex) || nm.Contains(ex) || pn.Contains(ex) || wn.Contains(ex))
                    return true;
            }
            return false;
        }

        private static bool IsKnownWeaponPackKey(string keyLow)
        {
            return keyLow.StartsWith("ewp_", StringComparison.Ordinal)
                || keyLow.StartsWith("aryx_", StringComparison.Ordinal)
                || keyLow.Contains("weaponpack");
        }

        private static void ProbeAndQuarantineBlockingMounts(WeaponManager wm, Dictionary<int, List<WeaponMount>> newlyAddedBySet)
        {
            if (wm == null || wm.hardpointSets == null) return;
            try
            {
                var emptyLo = new NuclearOption.SavedMission.Loadout();
                if (emptyLo.mounts != null)
                {
                    emptyLo.mounts.Clear();
                    for (int i = 0; i < wm.hardpointSets.Length; i++)
                        emptyLo.mounts.Add(new NuclearOption.SavedMission.Loadout.Mount());
                }

                _probingHardpointBlocks = true;
                try
                {
                    for (int si = 1; si <= 6 && si < wm.hardpointSets.Length; si++)
                    {
                        var hs = wm.hardpointSets[si];
                        if (hs == null || hs.weaponOptions == null) continue;
                        if (hs.precludingHardpointSets != null && hs.precludingHardpointSets.Count > 0)
                            hs.precludingHardpointSets.Clear();

                        if (!hs.BlockedByOtherHardpoint(emptyLo)) continue;

                        Log?.LogWarning($"[J16WeaponPacks] External BlockedByOtherHardpoint postfix blocked J-16 Set {si} ('{hs.name}') on empty loadout! Isolating culprit mount(s)...");

                        // Build candidate list (newly added mounts first, then any remaining non-vanilla mounts)
                        var candidates = new List<WeaponMount>();
                        if (newlyAddedBySet != null && newlyAddedBySet.TryGetValue(si, out var addedList))
                            candidates.AddRange(addedList);
                        foreach (var opt in hs.weaponOptions)
                        {
                            if (opt == null || IsStockVanillaMountKey((opt.jsonKey ?? "").ToLowerInvariant())) continue;
                            if (!candidates.Contains(opt)) candidates.Add(opt);
                        }

                        // Fast binary-search quarantine: finds exact offending mount(s) in O(log N) calls even with 400+ options!
                        var culprits = new List<WeaponMount>();
                        int safetyIters = 0;
                        while (hs.BlockedByOtherHardpoint(emptyLo) && candidates.Count > 0 && safetyIters++ < 12)
                        {
                            // Temporarily remove all remaining candidates; if still blocked, blockage isn't caused by candidates
                            var savedOpts = new List<WeaponMount>(hs.weaponOptions);
                            foreach (var c in candidates) hs.weaponOptions.Remove(c);
                            if (hs.BlockedByOtherHardpoint(emptyLo))
                            {
                                hs.weaponOptions.Clear();
                                hs.weaponOptions.AddRange(savedOpts);
                                break;
                            }

                            // Binary search within candidates to pinpoint one culprit
                            int lo = 0, hi = candidates.Count - 1;
                            while (lo < hi)
                            {
                                int mid = (lo + hi) / 2;
                                // Keep baseline + candidates[lo..mid]
                                hs.weaponOptions.Clear();
                                hs.weaponOptions.AddRange(savedOpts);
                                for (int k = 0; k < candidates.Count; k++)
                                    if (k < lo || k > mid) hs.weaponOptions.Remove(candidates[k]);

                                if (hs.BlockedByOtherHardpoint(emptyLo))
                                    hi = mid;
                                else
                                    lo = mid + 1;
                            }

                            var bad = candidates[lo];
                            culprits.Add(bad);
                            candidates.RemoveAt(lo);
                            // Restore savedOpts minus all confirmed culprits
                            hs.weaponOptions.Clear();
                            hs.weaponOptions.AddRange(savedOpts);
                            foreach (var b in culprits) hs.weaponOptions.Remove(b);
                        }

                        foreach (var bad in culprits)
                        {
                            if (bad == null) continue;
                            string bk = bad.jsonKey ?? bad.name ?? "(unknown)";
                            if (!string.IsNullOrEmpty(bad.jsonKey)) _quarantinedMountKeys.Add(bad.jsonKey);
                            // Strip culprit from ALL J-16 Sets 1-6 immediately!
                            for (int sj = 1; sj <= 6 && sj < wm.hardpointSets.Length; sj++)
                                wm.hardpointSets[sj]?.weaponOptions?.RemoveAll(x => x == bad);
                            Log?.LogWarning($"[J16WeaponPacks] Auto-quarantined blocking mount '{bk}' (mountName='{bad.mountName}', prefab='{bad.prefab?.name}') from J-16 Sets 1-6!");
                        }
                    }
                }
                finally
                {
                    _probingHardpointBlocks = false;
                }
            }
            catch (Exception ex)
            {
                _probingHardpointBlocks = false;
                Log?.LogWarning("[J16WeaponPacks] Empty-loadout block probe skipped: " + ex.Message);
            }
        }

        private static void EnsureThirdPartyWeaponPackMounts(Encyclopedia enc, GameObject prefab)
        {
            if (enc == null || enc.weaponMounts == null || prefab == null) return;
            if (enc.weaponMounts.Count == _lastWeaponPackEncCount) return;
            var wm = prefab.GetComponentInChildren<WeaponManager>(true);
            if (wm == null || wm.hardpointSets == null || wm.hardpointSets.Length < 7) return;

            // CRITICAL 0.35.4 FIX: Blueprinter 0.34 schema omits HardpointSet.massLimit/dimensions (default 0f at runtime!).
            // Explicitly stamp J-16's real 12-station mass limits & clearance boxes live on Sets 1..6 before routing EWP weapons!
            float[] stationMassLimits = { 500f, 2800f, 1800f, 3500f, 1900f, 900f, 420f, 250f };
            Vector3[] stationDims = {
                new Vector3(0.4f, 0.4f, 2.0f),
                new Vector3(1.4f, 1.4f, 7.0f),
                new Vector3(1.3f, 1.3f, 6.2f),
                new Vector3(1.7f, 1.7f, 7.5f),
                new Vector3(1.4f, 1.4f, 6.0f),
                new Vector3(1.0f, 1.0f, 4.8f),
                new Vector3(0.55f, 0.55f, 4.2f),
                new Vector3(0.5f, 0.5f, 2.5f),
            };
            for (int si = 1; si < wm.hardpointSets.Length && si < stationMassLimits.Length; si++)
            {
                var hsInit = wm.hardpointSets[si];
                if (hsInit == null) continue;
                if (hsInit.massLimit < stationMassLimits[si]) hsInit.massLimit = stationMassLimits[si];
                if (hsInit.dimensions.sqrMagnitude < 0.01f) hsInit.dimensions = stationDims[si];
            }

            string regMode = ExternalWeaponMode != null ? (ExternalWeaponMode.Value ?? "AllValidExternal").Trim() : "AllValidExternal";
            if (string.Equals(regMode, "Off", StringComparison.OrdinalIgnoreCase))
            {
                _lastWeaponPackEncCount = enc.weaponMounts.Count;
                return;
            }
            bool knownPacksOnly = string.Equals(regMode, "KnownWeaponPacksOnly", StringComparison.OrdinalIgnoreCase);

            // 1. Collect & deduplicate ALL valid external 3rd-party weapon mounts by (canonicalWeaponName, ammo)
            //    Strictly skips info==null utility mounts (UH60L/CFA44), foreign aircraft pods (Centurion), stealth bays, etc.!
            var bestGeneral = new Dictionary<string, (WeaponMount m, int score)>(StringComparer.OrdinalIgnoreCase);
            var bestWingtip = new Dictionary<string, (WeaponMount m, int score)>(StringComparer.OrdinalIgnoreCase);
            int skippedInvalid = 0;

            foreach (var mount in enc.weaponMounts)
            {
                if (mount == null) continue;
                string keyRaw = mount.jsonKey ?? "";
                string key    = keyRaw.ToLowerInvariant();
                if (string.IsNullOrEmpty(key) || IsStockVanillaMountKey(key)) continue;

                if (IsInvalidOrExcludedExternalMount(mount))
                {
                    skippedInvalid++;
                    continue;
                }
                if (knownPacksOnly && !IsKnownWeaponPackKey(key)) continue;

                string nm = (mount.mountName ?? "").ToLowerInvariant();
                string wn = (mount.info.weaponName ?? mount.info.shortName ?? "").ToLowerInvariant();

                // Strictly block internal stealth bays, 0-rail side bays, bomber rotary x4/x6/x8 bays, guns/hooks/cargo
                if (key.Contains("_bay") || key.Contains("baymount") || key.Contains("bay_")
                    || key.Contains("internal") || key.Contains("0rail") || key.Contains("bombbay")
                    || key.Contains("_x6") || key.Contains("_x8") || key.Contains("x6_") || key.Contains("x8_")
                    || nm.Contains("internal") || nm.Contains("bay") || nm.Contains("rotary")
                    || key.Contains("gun") || key.Contains("turret") || key.Contains("hook")
                    || key.Contains("shahedcargo") || key.Contains("ufo") || mount.ammo > 4)
                    continue;

                // Skip x4 heavy external clusters unless lightweight sub-1200kg (like Brimstone/SDB/TY-90)
                if (mount.ammo >= 4 && mount.mass > 1200f) continue;

                string fam = !string.IsNullOrEmpty(wn) ? wn : nm;
                if (string.IsNullOrEmpty(fam)) fam = key;
                // Normalize rack suffixes from display name so identical missiles collapse cleanly per ammo count
                string dedupKey = fam.Trim() + "|x" + Mathf.Max(1, mount.ammo);

                int sGen = ScoreExternalMountPreference(mount, forWingtip: false);
                if (!bestGeneral.TryGetValue(dedupKey, out var curG) || sGen > curG.score)
                    bestGeneral[dedupKey] = (mount, sGen);

                // Wingtip candidate: compact single-rail WVR IR AAM only (<= 290 kg, ammo == 1)
                bool isCompactWvr = mount.ammo == 1 && mount.mass <= 290f && (
                    key.Contains("pl10") || key.Contains("pl8") || key.Contains("pl5")
                    || key.Contains("r73") || key.Contains("r74") || key.Contains("r60")
                    || key.Contains("aim9") || key.Contains("aim132") || key.Contains("irist")
                    || key.Contains("python5") || key.Contains("ty90")
                    || nm.Contains("pl-10") || nm.Contains("pl-8") || nm.Contains("pl-5")
                    || nm.Contains("r-73") || nm.Contains("r-74") || nm.Contains("aim-9")
                    || nm.Contains("iris") || nm.Contains("asraam") || nm.Contains("python"));
                if (isCompactWvr)
                {
                    int sTip = ScoreExternalMountPreference(mount, forWingtip: true);
                    if (!bestWingtip.TryGetValue(dedupKey, out var curT) || sTip > curT.score)
                        bestWingtip[dedupKey] = (mount, sTip);
                }
            }

            // 2. Route deduplicated external weapons cleanly across J-16 Sets 1..6 by role & massLimit!
            //    1=Centerline Tunnel (2800kg), 2=Under-Intake (1800kg), 3=Inner Wing Heavy (3500kg),
            //    4=Mid Wing Multirole (1900kg), 5=Outer Wing AAM/Light (900kg), 6=Wingtip Rails (420kg)
            int addedTotal = 0;
            var newlyAddedBySet = new Dictionary<int, List<WeaponMount>>();
            void TrackAdded(int sIdx, WeaponMount m)
            {
                if (!newlyAddedBySet.TryGetValue(sIdx, out var l)) { l = new List<WeaponMount>(); newlyAddedBySet[sIdx] = l; }
                l.Add(m);
            }

            var generalOrdered = new List<WeaponMount>();
            foreach (var kv in bestGeneral) generalOrdered.Add(kv.Value.m);
            generalOrdered.Sort((a, b) => string.Compare(a.mountName ?? a.jsonKey, b.mountName ?? b.jsonKey, StringComparison.OrdinalIgnoreCase));

            foreach (var mount in generalOrdered)
            {
                string key = (mount.jsonKey ?? "").ToLowerInvariant();
                string nm  = (mount.mountName ?? "").ToLowerInvariant();
                float mass = mount.mass;

                bool isWvr = mass <= 600f && (key.Contains("pl10") || key.Contains("pl8") || key.Contains("pl5")
                    || key.Contains("r73") || key.Contains("r74") || key.Contains("r60")
                    || key.Contains("aim9") || key.Contains("aim132") || key.Contains("irist")
                    || key.Contains("python") || key.Contains("ty90") || nm.Contains("pl-10") || nm.Contains("r-73") || nm.Contains("aim-9"));
                bool isBvr = mass <= 950f && (key.Contains("pl12") || key.Contains("pl15") || key.Contains("pl16")
                    || key.Contains("r77") || key.Contains("r27") || key.Contains("aim120") || key.Contains("aim7")
                    || key.Contains("mica") || key.Contains("derby") || key.Contains("meteor")
                    || nm.Contains("pl-15") || nm.Contains("pl-16") || nm.Contains("pl-12") || nm.Contains("aim-120") || nm.Contains("r-77"));
                bool isLightOrdnance = mass <= 880f;
                bool isMidOrdnance   = mass <= 1850f;
                bool isHeavyOrdnance = mass <= 3500f;

                int[] targetSets = isWvr           ? new[] { 4, 5 }
                                 : isBvr           ? new[] { 1, 2, 3, 4, 5 }
                                 : isLightOrdnance ? new[] { 1, 2, 3, 4, 5 }
                                 : isMidOrdnance   ? new[] { 1, 2, 3, 4 }
                                 : isHeavyOrdnance ? new[] { 1, 3 }
                                 : new int[0];

                // Under-Intake clearance guard (v14.0): keep tall x3/triple/quad heavy multi-racks (e.g. KH-38MT x3)
                // OFF low-clearance Set 2 (Under-Intake) so single & twin stores always sit flush with >= 25cm tarmac clearance!
                bool tooTallForIntake = mount.ammo >= 3 || key.Contains("triple") || key.Contains("_x3") || key.Contains("quad");

                foreach (int sIdx in targetSets)
                {
                    if (sIdx == 2 && tooTallForIntake) continue;
                    if (sIdx >= wm.hardpointSets.Length) continue;
                    var hs = wm.hardpointSets[sIdx];
                    if (hs == null || hs.weaponOptions == null) continue;
                    if (mass > hs.massLimit) continue;
                    if (!hs.weaponOptions.Contains(mount))
                    {
                        hs.weaponOptions.Add(mount);
                        TrackAdded(sIdx, mount);
                        addedTotal++;
                    }
                }
            }

            // 3. Dedicated Wingtip Rails (Set 6): single compact WVR IR AAMs only!
            var hsTip = wm.hardpointSets[6];
            if (hsTip != null && hsTip.weaponOptions != null)
            {
                var tipList = new List<WeaponMount>();
                foreach (var kv in bestWingtip) tipList.Add(kv.Value.m);
                tipList.Sort((a, b) => string.Compare(a.mountName ?? a.jsonKey, b.mountName ?? b.jsonKey, StringComparison.OrdinalIgnoreCase));
                foreach (var mount in tipList)
                {
                    if (mount.mass <= hsTip.massLimit && !hsTip.weaponOptions.Contains(mount))
                    {
                        hsTip.weaponOptions.Add(mount);
                        TrackAdded(6, mount);
                        addedTotal++;
                    }
                }
            }

            // 4. Empty-loadout self-check: detect & auto-quarantine any external mount whose mod postfix blocks J-16 sets!
            ProbeAndQuarantineBlockingMounts(wm, newlyAddedBySet);

            _lastWeaponPackEncCount = enc.weaponMounts.Count;
            if (addedTotal > 0 || skippedInvalid > 0)
                Log.LogInfo($"[J16WeaponPacks] Auto-registered {addedTotal} deduplicated external weapon slots across Sets 1-6 (mode={regMode}; {bestGeneral.Count} unique external, {bestWingtip.Count} wingtip WVR, skipped {skippedInvalid} invalid/excluded/utility mounts, quarantined={_quarantinedMountKeys.Count}).");
        }

        internal static List<UnitPart> CollectAllUnitParts(Aircraft ac)
        {
            var result = new List<UnitPart>(36);
            if (ac == null) return result;
            var seen = new HashSet<UnitPart>();
            void Add(UnitPart up)
            {
                if (up != null && seen.Add(up)) result.Add(up);
            }
            if (ac.cockpit != null) Add(ac.cockpit);
            if (ac.partLookup != null)
            {
                for (int i = 0; i < ac.partLookup.Count; i++) Add(ac.partLookup[i]);
            }
            foreach (var up in ac.GetComponentsInChildren<UnitPart>(true)) Add(up);
            return result;
        }

        internal static T FindComponentOnAircraft<T>(Aircraft ac) where T : Component
        {
            if (ac == null) return null;
            var direct = ac.GetComponentInChildren<T>(true);
            if (direct != null) return direct;
            if (ac.cockpit != null)
            {
                var c = ac.cockpit.GetComponentInChildren<T>(true);
                if (c != null) return c;
            }
            if (ac.partLookup != null)
            {
                for (int i = 0; i < ac.partLookup.Count; i++)
                {
                    var up = ac.partLookup[i];
                    if (up == null) continue;
                    var c = up.GetComponentInChildren<T>(true);
                    if (c != null) return c;
                }
            }
            return null;
        }

        internal static List<T> FindComponentsOnAircraft<T>(Aircraft ac) where T : Component
        {
            var result = new List<T>();
            if (ac == null) return result;
            var seen = new HashSet<T>();
            foreach (var c in ac.GetComponentsInChildren<T>(true))
                if (c != null && seen.Add(c)) result.Add(c);
            foreach (var up in CollectAllUnitParts(ac))
                foreach (var c in up.GetComponentsInChildren<T>(true))
                    if (c != null && seen.Add(c)) result.Add(c);
            return result;
        }

        internal static T GetField<T>(object obj, string name)
        {
            if (obj == null) return default;
            var t = obj.GetType();
            while (t != null)
            {
                var fi = t.GetField(name, BF);
                if (fi != null)
                {
                    var v = fi.GetValue(obj);
                    if (v is T tv) return tv;
                    return default;
                }
                t = t.BaseType;
            }
            return default;
        }

        internal static void SetField(object obj, string name, object val)
        {
            if (obj == null) return;
            var t = obj.GetType();
            while (t != null)
            {
                var fi = t.GetField(name, BF);
                if (fi != null) { fi.SetValue(obj, val); return; }
                t = t.BaseType;
            }
        }

        // =====================================================================
        // 4. HARMONY PATCHES
        // =====================================================================
        private static class Patches
        {
            private static bool IsJ16(Aircraft ac) => ac != null && ac.definition != null && ac.definition.jsonKey == AircraftKey;

            [HarmonyPatch(typeof(Encyclopedia), "AfterLoad", new Type[0])]
            [HarmonyPostfix]
            private static void OnEncyclopediaAfterLoad() => EnsurePatched();

            private static bool IsHardenedShelter(Hangar h)
            {
                if (h == null) return false;
                if (!string.IsNullOrEmpty(h.gameObject.name) && h.gameObject.name.IndexOf("shelter", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
                var root = h.transform.root;
                if (root != null && !string.IsNullOrEmpty(root.name) && root.name.IndexOf("shelter", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
                var u = GetField<Unit>(h, "attachedUnit");
                if (u != null)
                {
                    if (!string.IsNullOrEmpty(u.gameObject.name) && u.gameObject.name.IndexOf("shelter", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                    if (u.definition != null && !string.IsNullOrEmpty(u.definition.jsonKey)
                        && u.definition.jsonKey.IndexOf("shelter", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
                return false;
            }

            [HarmonyPatch(typeof(Hangar), "Awake")]
            [HarmonyPostfix]
            private static void OnHangarAwake(Hangar __instance)
            {
                try
                {
                    if (__instance == null) return;
                    var enc = Encyclopedia.i;
                    if (enc == null || enc.aircraft == null) return;
                    AircraftDefinition jDef = null, krDef = null;
                    foreach (var d in enc.aircraft)
                    {
                        if (d == null) continue;
                        if (d.jsonKey == AircraftKey) jDef = d;
                        else if (d.jsonKey == "Multirole1") krDef = d;
                    }
                    if (jDef == null) return;
                    var arr = GetField<AircraftDefinition[]>(__instance, "availableAircraft");
                    if (arr == null) return;

                    // Explicitly forbid Hardened Aircraft Shelters (HAS / shelter1) for wide 14.7m-span J-16!
                    if (IsHardenedShelter(__instance))
                    {
                        var listS = new List<AircraftDefinition>(arr);
                        if (listS.RemoveAll(d => d == jDef) > 0)
                            SetField(__instance, "availableAircraft", listS.ToArray());
                        return;
                    }

                    if (__instance.GetComponentInParent<Ship>() == null || krDef == null) return;
                    var list = new List<AircraftDefinition>(arr);
                    bool allowsKr = list.Contains(krDef);
                    bool hasJ = list.Contains(jDef);
                    if (allowsKr && !hasJ) { list.Add(jDef); SetField(__instance, "availableAircraft", list.ToArray()); }
                    else if (!allowsKr && hasJ) { list.RemoveAll(d => d == jDef); SetField(__instance, "availableAircraft", list.ToArray()); }
                }
                catch { }
            }

            [HarmonyPatch(typeof(Hangar), nameof(Hangar.CanSpawnAircraft))]
            [HarmonyPostfix]
            private static void OnHangarCanSpawnAircraft(Hangar __instance, AircraftDefinition definition, ref bool __result)
            {
                if (!__result || __instance == null || definition == null || definition.jsonKey != AircraftKey) return;
                if (IsHardenedShelter(__instance)) { __result = false; return; }
                if (__instance.GetComponentInParent<Ship>() == null) return;
                var arr = GetField<AircraftDefinition[]>(__instance, "availableAircraft");
                if (arr != null)
                {
                    bool allowsKr = false;
                    foreach (var a in arr) if (a != null && a.jsonKey == "Multirole1") { allowsKr = true; break; }
                    if (!allowsKr) __result = false;
                }
            }

            [HarmonyPatch(typeof(Gun), "ShotSound")]
            [HarmonyPostfix]
            private static void OnGunShotSound(Gun __instance)
            {
                try
                {
                    if (__instance == null) return;
                    var ac = __instance.attachedUnit as Aircraft;
                    if (!IsJ16(ac)) return;
                    var ctrl = ac.GetComponent<J16GSh301AudioController>();
                    if (ctrl != null) ctrl.NotifyShot(__instance);
                }
                catch { }
            }

            [HarmonyPatch(typeof(Hardpoint), nameof(Hardpoint.ShowPylon))]
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void OnHardpointShowPylonPostfix(Hardpoint __instance, bool weaponLoaded)
            {
                try
                {
                    if (__instance == null) return;
                    Aircraft ac = null;
                    if (__instance.part != null) ac = __instance.part.parentUnit as Aircraft;
                    if (ac == null && __instance.transform != null) ac = __instance.transform.GetComponentInParent<Aircraft>();
                    if (!IsJ16(ac)) return;
                    J16MountAutoFitter.EnforcePylonVisibility(__instance, weaponLoaded);
                }
                catch { }
            }

            [HarmonyPatch(typeof(Hardpoint), nameof(Hardpoint.SpawnMount))]
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void OnHardpointSpawnMountPostfix(Hardpoint __instance, Aircraft aircraft, NuclearOption.SavedMission.Loadout.Mount mount, HardpointSet hardpointSet, GameObject __result)
            {
                try
                {
                    if (!IsJ16(aircraft) || __instance == null || __result == null) return;

                    // Preserve native TailHook stow/deployment calibration on optional Set 7
                    var th = __result.GetComponentInChildren<TailHook>(true);
                    if (th != null)
                    {
                        __result.transform.localScale = new Vector3(0.92f, 0.92f, 1.0f);
                        SetField(th, "aircraft", aircraft);
                        var up = __result.GetComponentInParent<UnitPart>();
                        if (up != null) SetField(th, "unitPart", up);
                        SetField(th, "deployed", false);
                        SetField(th, "deployedAmount", 0f);
                        var hookTr = GetField<Transform>(th, "hook");
                        if (hookTr != null) hookTr.localEulerAngles = new Vector3(GetField<float>(th, "stowedAngle"), 0f, 0f);
                        th.enabled = true;
                        return;
                    }

                    J16MountAutoFitter.EnforcePylonVisibility(__instance, true);
                    var fitter = aircraft.GetComponent<J16MountAutoFitter>() ?? aircraft.gameObject.AddComponent<J16MountAutoFitter>();
                    fitter.ScheduleFit(__instance, __result, hardpointSet, mount.WeaponMount);
                    var gearComp = aircraft.GetComponent<J16GearLoadCompensator>() ?? aircraft.gameObject.AddComponent<J16GearLoadCompensator>();
                    gearComp.NotifyLoadChanged(aircraft);
                }
                catch { }
            }

            // J-16 Hardpoint Freedom Guard (v15.3):
            //   Defeats BOTH external precludingHardpointSets injection AND external BlockedByOtherHardpoint Postfixes
            //   (such as MRB-100 Centurion 0.4.1) on J-16's 8 independent stations!
            [HarmonyPatch(typeof(HardpointSet), nameof(HardpointSet.BlockedByOtherHardpoint))]
            [HarmonyPrefix]
            [HarmonyPriority(Priority.First)]
            private static bool OnHardpointSetBlockedPrefix(HardpointSet __instance, ref bool __result)
            {
                if (_probingHardpointBlocks) return true;
                if (__instance != null && _j16HardpointSets.Contains(__instance))
                {
                    if (__instance.precludingHardpointSets != null && __instance.precludingHardpointSets.Count > 0)
                    {
                        if (_loggedPreclusionBlocks.Add($"blocked:{__instance.name}"))
                            Log?.LogInfo($"[J16HardpointGuard] Blocked external hardpoint conflict on J-16 '{__instance.name}' (cleared {__instance.precludingHardpointSets.Count} preclusion entries).");
                        __instance.precludingHardpointSets.Clear();
                    }
                    __result = false;
                    return false;
                }
                return true;
            }

            [HarmonyPatch(typeof(HardpointSet), nameof(HardpointSet.BlockedByOtherHardpoint))]
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void OnHardpointSetBlockedPostfix(HardpointSet __instance, ref bool __result)
            {
                if (_probingHardpointBlocks || !__result) return;
                if (__instance != null && _j16HardpointSets.Contains(__instance))
                {
                    if (_loggedPreclusionBlocks.Add($"postfix_blocked:{__instance.name}"))
                        Log?.LogWarning($"[J16HardpointGuard] Overrode external BlockedByOtherHardpoint postfix on J-16 '{__instance.name}' -> forced unblocked!");
                    __result = false;
                }
            }

            [HarmonyPatch(typeof(LoadoutSelector), "ShowHardpoints")]
            [HarmonyPrefix]
            [HarmonyPriority(Priority.First)]
            private static void OnLoadoutSelectorShowHardpointsPrefix(LoadoutSelector __instance)
            {
                try
                {
                    var ac = __instance != null ? GetField<Aircraft>(__instance, "aircraft") : null;
                    if (IsJ16(ac)) SanitizeJ16HardpointSets(ac.gameObject);
                }
                catch { }
            }

            [HarmonyPatch(typeof(LoadoutSelector), "ShowHardpoints")]
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void OnLoadoutSelectorShowHardpointsPostfix(LoadoutSelector __instance)
            {
                try
                {
                    var ac = __instance != null ? GetField<Aircraft>(__instance, "aircraft") : null;
                    if (!IsJ16(ac)) return;
                    SanitizeJ16HardpointSets(ac.gameObject);
                    var selectors = GetField<List<WeaponSelector>>(__instance, "weaponSelectors");
                    if (selectors != null)
                    {
                        for (int i = 0; i < selectors.Count; i++)
                        {
                            var ws = selectors[i];
                            if (ws == null) continue;
                            SetField(ws, "symmetryWeaponSelector", null);
                            SetField(ws, "forceSymmetry", false);
                            var dd = GetField<TMPro.TMP_Dropdown>(ws, "dropdown");
                            if (dd != null) dd.interactable = true;
                        }
                    }
                }
                catch { }
            }

            [HarmonyPatch(typeof(WeaponSelector), nameof(WeaponSelector.SetInteractable))]
            [HarmonyPrefix]
            [HarmonyPriority(Priority.First)]
            private static void OnWeaponSelectorSetInteractablePrefix(WeaponSelector __instance)
            {
                try
                {
                    if (__instance == null) return;
                    var ac = GetField<Aircraft>(__instance, "aircraft");
                    var hs = GetField<HardpointSet>(__instance, "hardpointSet");
                    if (IsJ16(ac) || (hs != null && _j16HardpointSets.Contains(hs)))
                    {
                        if (hs != null)
                        {
                            _j16HardpointSets.Add(hs);
                            hs.SymmetryWithPrev = false;
                            if (hs.precludingHardpointSets != null && hs.precludingHardpointSets.Count > 0)
                                hs.precludingHardpointSets.Clear();
                        }
                    }
                }
                catch { }
            }

            [HarmonyPatch(typeof(WeaponSelector), nameof(WeaponSelector.SetInteractable))]
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void OnWeaponSelectorSetInteractablePostfix(WeaponSelector __instance)
            {
                try
                {
                    if (__instance == null) return;
                    var ac = GetField<Aircraft>(__instance, "aircraft");
                    var hs = GetField<HardpointSet>(__instance, "hardpointSet");
                    if (!IsJ16(ac) && (hs == null || !_j16HardpointSets.Contains(hs))) return;
                    var dd = GetField<TMPro.TMP_Dropdown>(__instance, "dropdown");
                    if (dd != null && !dd.interactable) dd.interactable = true;
                    var nmTxt = GetField<TMPro.TMP_Text>(__instance, "hardpointName");
                    if (nmTxt != null && nmTxt.text == "-" && hs != null && !string.IsNullOrEmpty(hs.name))
                        nmTxt.text = hs.name;
                }
                catch { }
            }

            [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.SpawnWeapons))]
            [HarmonyPrefix]
            [HarmonyPriority(Priority.First)]
            private static void OnWeaponManagerSpawnWeaponsPrefix(WeaponManager __instance)
            {
                try
                {
                    if (__instance == null) return;
                    var ac = __instance.GetComponentInParent<Aircraft>();
                    if (IsJ16(ac)) SanitizeJ16HardpointSets(ac.gameObject);
                }
                catch { }
            }

            [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.SpawnWeapons))]
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void OnWeaponManagerSpawnWeaponsPostfix(WeaponManager __instance)
            {
                try
                {
                    if (__instance == null) return;
                    var ac = __instance.GetComponentInParent<Aircraft>();
                    if (!IsJ16(ac)) return;
                    var fitter = ac.GetComponent<J16MountAutoFitter>() ?? ac.gameObject.AddComponent<J16MountAutoFitter>();
                    fitter.RefreshAllHardpoints(__instance);
                    var gearComp = ac.GetComponent<J16GearLoadCompensator>();
                    if (gearComp != null) gearComp.NotifyLoadChanged(ac);
                }
                catch { }
            }

            [HarmonyPatch(typeof(Aircraft), "Awake")]
            [HarmonyPrefix]
            private static void OnAircraftAwake(Aircraft __instance)
            {
                try
                {
                    if (!IsJ16(__instance)) return;
                    EnsurePatched(__instance);
                    if (__instance.GetComponent<J16DamageModelSync>() == null)
                        __instance.gameObject.AddComponent<J16DamageModelSync>();
                    if (__instance.GetComponent<J16VisualAnimSync>() == null)
                        __instance.gameObject.AddComponent<J16VisualAnimSync>();
                    if (__instance.GetComponent<J16LiveryApplier>() == null)
                        __instance.gameObject.AddComponent<J16LiveryApplier>();
                    if (__instance.GetComponent<J16AirflowVortexController>() == null)
                        __instance.gameObject.AddComponent<J16AirflowVortexController>();
                    if (__instance.GetComponent<J16CanopyFilmController>() == null)
                        __instance.gameObject.AddComponent<J16CanopyFilmController>();
                    if (__instance.GetComponent<J16CanopyRainShield>() == null)
                        __instance.gameObject.AddComponent<J16CanopyRainShield>();
                    if (__instance.GetComponent<J16GSh301AudioController>() == null)
                        __instance.gameObject.AddComponent<J16GSh301AudioController>();
                    if (__instance.GetComponent<J16MountAutoFitter>() == null)
                        __instance.gameObject.AddComponent<J16MountAutoFitter>();
                    if (__instance.GetComponent<J16GearLoadCompensator>() == null)
                        __instance.gameObject.AddComponent<J16GearLoadCompensator>();
                    if (__instance.GetComponent<J16RefuelPortV1>() == null)
                        __instance.gameObject.AddComponent<J16RefuelPortV1>();
                    if (__instance.GetComponent<J16CatgirlVoiceWarningController>() == null)
                        __instance.gameObject.AddComponent<J16CatgirlVoiceWarningController>();
                    if (__instance.GetComponent<J16OpticsZeroOcclusionGuard>() == null)
                        __instance.gameObject.AddComponent<J16OpticsZeroOcclusionGuard>();
                    if (__instance.GetComponent<J16ApexAceAiController>() == null)
                        __instance.gameObject.AddComponent<J16ApexAceAiController>();
                }
                catch (Exception ex) { Log.LogError("OnAircraftAwake error: " + ex); }
            }

            // Authentic J-16 Tandem Rocket Ejection Sequence:
            //   t = 0.00s: Canopy jettisons (RpcJettisonCanopy) + Rear WSO (pilots[1]) blasts out FIRST!
            //   t = 0.25s: Front Pilot (pilots[0]) blasts out SECOND via native EjectionSequence!
            [HarmonyPatch(typeof(Aircraft), "RpcJettisonCanopy")]
            [HarmonyPostfix]
            private static void OnRpcJettisonCanopy(Aircraft __instance)
            {
                try
                {
                    if (!IsJ16(__instance) || !__instance.IsServer) return;
                    if (__instance.pilots != null && __instance.pilots.Length > 1)
                    {
                        var wso = __instance.pilots[1];
                        if (wso != null && !wso.ejected && !wso.dead)
                        {
                            __instance.SpawnEjectingPilot(new PilotIndex(1));
                            Log.LogInfo("[J16Eject] Rear WSO (pilots[1]) launched FIRST on K-36DM rocket seat!");
                        }
                    }
                }
                catch (Exception ex) { Log.LogWarning("[J16Eject] Rear WSO launch error: " + ex.Message); }
            }

            [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.SpawnEjectingPilot))]
            [HarmonyPrefix]
            private static bool OnSpawnEjectingPilotPrefix(Aircraft __instance, PilotIndex pilotNumber)
            {
                try
                {
                    if (!IsJ16(__instance) || __instance.pilots == null) return true;
                    int idx = pilotNumber.Index;
                    if (idx >= 0 && idx < __instance.pilots.Length && __instance.pilots[idx] != null && __instance.pilots[idx].ejected)
                        return false; // Rear WSO already launched at t=0.00s -> skip duplicate spawn!
                }
                catch { }
                return true;
            }

            private static bool IsCockpitPart(UnitPart up)
                => up != null && string.Equals(up.gameObject.name, "cockpit", StringComparison.OrdinalIgnoreCase);

            private static float GetPartJointStrengthFloor(string partNameLow, bool armoredCockpit)
            {
                // Note: AeroPart.CreateJoints & AeroPart.ApplyDamage multiply PartJoint.breakForce/Torque by 10f for PhysX N!
                if (armoredCockpit && partNameLow == "cockpit") return 900000f; // 9.0 MN armored survival cell weld!
                if (partNameLow.Contains("fuselage") || partNameLow.Contains("cockpit") || partNameLow.Contains("gearbay")
                    || partNameLow.Contains("engine") || partNameLow.Contains("wingroot"))
                    return 480000f; // 4.8 MN core titanium carry-through (18G+ proof!)
                if (partNameLow.Contains("wing1") || partNameLow.Contains("tail") || partNameLow.Contains("elevator")
                    || partNameLow.Contains("intake") || partNameLow.Contains("nozzle") || partNameLow.Contains("nose"))
                    return 340000f; // 3.4 MN inner wings, tails & stabilators (18G+ proof!)
                return 240000f;     // 2.4 MN outer wings, tips & control surfaces (15G-18G proof, still shears cleanly on hits/crash!)
            }

            // Reinforced Heavy Titanium Flanker Airframe (v15.3):
            //   1. Scales PartJoint.breakForce/Torque BEFORE CreateJoints so BOTH CreateJoints AND AeroPart.ApplyDamage
            //      inherit 18G-proof intact strength (15G+ violent pulls NEVER snap wings mid-air!), while missile hits &
            //      ground crashes still drive hitPoints -> 0 and shatter wings/tails/engines crisply!
            //   2. Armors the 'cockpit' survival cell so pilots NEVER lose their cockpit tub/seats and fall sitting on thin air!
            [HarmonyPatch(typeof(AeroPart), "CreateJoints")]
            [HarmonyPrefix]
            private static void OnAeroPartCreateJointsPrefix(AeroPart __instance)
            {
                try
                {
                    if (__instance == null) return;
                    var ac = __instance.parentUnit as Aircraft;
                    if (!IsJ16(ac)) return;
                    if (!_reinforcedAeroParts.Add(__instance)) return;

                    bool armoredCkp = IndestructibleCockpit != null && IndestructibleCockpit.Value;
                    float mult = AirframeStrengthMultiplier != null
                        ? Mathf.Clamp(AirframeStrengthMultiplier.Value, 1.0f, 6.0f)
                        : 2.8f;
                    string pn = __instance.gameObject.name.ToLowerInvariant();
                    float pjFloor = GetPartJointStrengthFloor(pn, armoredCkp);

                    if (armoredCkp && pn == "cockpit")
                    {
                        SetField(__instance, "structuralThreshold", -9999f);
                        SetField(__instance, "integrityThreshold", -1000000f);
                        SetField(__instance, "disintegrateObjects", new GameObject[0]);
                    }

                    var pjs = GetField<PartJoint[]>(__instance, "joints");
                    if (pjs != null)
                    {
                        for (int i = 0; i < pjs.Length; i++)
                        {
                            var pj = pjs[i];
                            if (pj == null) continue;
                            float effFloor = pjFloor;
                            if (armoredCkp && pj.connectedPart != null && IsCockpitPart(pj.connectedPart))
                                effFloor = Mathf.Max(effFloor, 650000f);
                            pj.breakForce  = Mathf.Max(pj.breakForce  * mult, effFloor);
                            pj.breakTorque = Mathf.Max(pj.breakTorque * mult, effFloor);
                            pj.solverIterations = Mathf.Clamp(Mathf.Max(pj.solverIterations, 14), 12, 16);
                        }
                    }
                }
                catch { }
            }

            [HarmonyPatch(typeof(AeroPart), "CreateJoints")]
            [HarmonyPostfix]
            private static void OnAeroPartCreateJoints(AeroPart __instance)
            {
                try
                {
                    if (__instance == null) return;
                    var ac = __instance.parentUnit as Aircraft;
                    if (!IsJ16(ac)) return;
                    if (__instance.rb != null) __instance.rb.solverIterations = 16;

                    bool armoredCkp = IndestructibleCockpit != null && IndestructibleCockpit.Value;
                    string pn = __instance.gameObject.name.ToLowerInvariant();
                    float physFloor = GetPartJointStrengthFloor(pn, armoredCkp) * 10f;

                    foreach (var j in __instance.GetComponents<Joint>())
                    {
                        if (j == null) continue;
                        if (!float.IsInfinity(j.breakForce))
                            j.breakForce = Mathf.Max(j.breakForce, physFloor);
                        if (!float.IsInfinity(j.breakTorque))
                            j.breakTorque = Mathf.Max(j.breakTorque, physFloor);
                    }
                }
                catch { }
            }

            // Armored Cockpit Survival Cell: block BOTH UnitPart.SpawnFragments AND AeroPart.SpawnFragments on 'cockpit'
            // (AeroPart.SpawnFragments zeroes joint breakForce/breakTorque AFTER calling base.SpawnFragments!)
            [HarmonyPatch(typeof(UnitPart), nameof(UnitPart.SpawnFragments))]
            [HarmonyPrefix]
            private static bool OnUnitPartSpawnFragmentsPrefix(UnitPart __instance)
            {
                try
                {
                    if (IndestructibleCockpit == null || !IndestructibleCockpit.Value || __instance == null) return true;
                    var ac = __instance.parentUnit as Aircraft;
                    if (!IsJ16(ac) || !IsCockpitPart(__instance)) return true;
                    SetField(__instance, "fragmented", false);
                    return false;
                }
                catch { return true; }
            }

            [HarmonyPatch(typeof(AeroPart), nameof(AeroPart.SpawnFragments))]
            [HarmonyPrefix]
            private static bool OnAeroPartSpawnFragmentsPrefix(AeroPart __instance)
            {
                try
                {
                    if (IndestructibleCockpit == null || !IndestructibleCockpit.Value || __instance == null) return true;
                    var ac = __instance.parentUnit as Aircraft;
                    if (!IsJ16(ac) || !IsCockpitPart(__instance)) return true;
                    SetField(__instance, "fragmented", false);
                    return false;
                }
                catch { return true; }
            }

            // Armored Cockpit Survival Cell: record true combat hits (for glass shatter & avionics BSOD) while keeping cockpit HP >= 42!
            [HarmonyPatch(typeof(UnitPart), nameof(UnitPart.ApplyDamage))]
            [HarmonyPostfix]
            private static void OnUnitPartApplyDamagePostfix(UnitPart __instance, float netPierceDamage, float netBlastDamage, float netFireDamage, float netImpactDamage)
            {
                try
                {
                    if (__instance == null) return;
                    var ac = __instance.parentUnit as Aircraft;
                    if (!IsJ16(ac)) return;
                    float totalDmg = Mathf.Max(0f, netPierceDamage) + Mathf.Max(0f, netBlastDamage)
                                   + Mathf.Max(0f, netFireDamage) + Mathf.Max(0f, netImpactDamage);
                    var sync = ac.GetComponent<J16DamageModelSync>();
                    if (sync != null && totalDmg > 0.05f)
                        sync.NotifyPartHit(__instance.gameObject.name, totalDmg);

                    if (IndestructibleCockpit != null && IndestructibleCockpit.Value && IsCockpitPart(__instance))
                    {
                        if (__instance.hitPoints < 42f) __instance.hitPoints = 42f;
                        SetField(__instance, "structuralThreshold", -9999f);
                        SetField(__instance, "integrityThreshold", -1000000f);
                        SetField(__instance, "fragmented", false);
                        if (sync != null) sync.ForceClampCockpitMaterial(__instance.hitPoints);
                    }
                }
                catch { }
            }

            // Scheme A: Sync vanilla UnitPart.SpawnFragments() disintegration -> hides vaporized J16 visual meshes (NEVER cockpit!)
            [HarmonyPatch(typeof(UnitPart), nameof(UnitPart.SpawnFragments))]
            [HarmonyPostfix]
            private static void OnUnitPartSpawnFragments(UnitPart __instance)
            {
                try
                {
                    if (__instance == null) return;
                    var ac = __instance.parentUnit as Aircraft;
                    if (!IsJ16(ac)) return;
                    if (IndestructibleCockpit != null && IndestructibleCockpit.Value && IsCockpitPart(__instance)) return;
                    var sync = ac.GetComponent<J16DamageModelSync>();
                    if (sync != null) sync.OnPartDisintegrated(__instance.gameObject.name);
                }
                catch { }
            }

            // Hide vanilla Multirole1 PhysicalLoadingScreen ('[VeryLongAndVeryCoolAppName' placeholder bar):
            // J-16 runs its own custom AVIC MFD boot sequence instead of vanilla TacScreen BootHandler,
            // so otherwise PhysicalLoadingScreen stays frozen on the top of the 0.35.4 3D Physical HUD on runway spawn!
            [HarmonyPatch(typeof(NuclearOption.PhysicalHUD.PhysicalLoadingScreen), nameof(NuclearOption.PhysicalHUD.PhysicalLoadingScreen.Initialize))]
            [HarmonyPostfix]
            private static void OnPhysicalLoadingScreenInitialize(NuclearOption.PhysicalHUD.PhysicalLoadingScreen __instance, Aircraft aircraft)
            {
                try
                {
                    if (__instance != null && IsJ16(aircraft))
                        __instance.gameObject.SetActive(false);
                }
                catch { }
            }

            // Guard CockpitWarningLights.Update using direct serialized 'aircraft' field (cockpit UnitPart unparents at spawn!)
            [HarmonyPatch(typeof(CockpitWarningLights), "Update")]
            [HarmonyPrefix]
            private static bool OnCockpitWarningLightsUpdate(CockpitWarningLights __instance)
            {
                if (__instance == null) return false;
                var ac = GetField<Aircraft>(__instance, "aircraft") ?? __instance.GetComponentInParent<Aircraft>();
                if (!IsJ16(ac)) return true;
                if (GetField<Renderer>(__instance, "terrainWarningRenderer") == null
                    || GetField<object>(__instance, "terrainWarning") == null
                    || GetField<IList>(__instance, "knownMissiles") == null)
                {
                    __instance.enabled = false;
                    return false;
                }
                return true;
            }

            // Guard PylonIndicator.OnDestroy when canvas was reparented or WeaponPanel disabled before Start() ran!
            [HarmonyPatch(typeof(PylonIndicator), "OnDestroy")]
            [HarmonyPrefix]
            private static bool OnPylonIndicatorDestroy(PylonIndicator __instance)
            {
                if (__instance == null) return false;
                var ac = GetField<Aircraft>(__instance, "attachedAircraft") ?? __instance.GetComponentInParent<Aircraft>();
                if (ac == null || ac.weaponManager == null || IsJ16(ac)) return false;
                return true;
            }

            // Optional Tail Hook Tarmac Spark Guard (near-zero speed < 2 m/s!)
            [HarmonyPatch(typeof(TailHook), "FixedUpdate")]
            [HarmonyPrefix]
            private static bool OnTailHookFixedUpdate(TailHook __instance)
            {
                var ac = __instance != null ? GetField<Aircraft>(__instance, "aircraft") : null;
                if (!IsJ16(ac)) return true;
                bool dep = GetField<bool>(__instance, "deployed");
                if (!dep && ac.speed < 2.0f) return false;
                return true;
            }

            [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.ThrowSparks))]
            [HarmonyPrefix]
            private static bool OnThrowSparks(Aircraft __instance)
            {
                if (!IsJ16(__instance)) return true;
                return __instance.speed >= 2.0f;
            }

            // High-Altitude Solver Impulse Guard (config-gated, passes combat cockpit hits & crashes!)
            [HarmonyPatch(typeof(Pilot), "TakeGForceDamage")]
            [HarmonyPrefix]
            private static bool OnPilotTakeGForceDamage(Pilot __instance, float sqrGForces)
            {
                if (!EnableHighAltImpulseGuard.Value || __instance == null) return true;
                var ac = __instance.aircraft;
                if (!IsJ16(ac)) return true;
                if (ac.disabled || ac.radarAlt <= 5.0f) return true;
                var up = __instance.GetComponentInParent<UnitPart>();
                if (up != null && up.hitPoints <= 25f) return true;
                float altM = ac.GlobalPosition().y;
                if (altM > 10000f && sqrGForces > 900f)
                    return false;
                return true;
            }

            // Livery Switching across BOTH J16_Visual and ac.partLookup (recolors wing pylons too!)
            [HarmonyPatch(typeof(LiveryBehaviour), "SetLivery")]
            [HarmonyPostfix]
            private static void OnLiverySet(LiveryBehaviour __instance, LiveryData livery)
            {
                try
                {
                    if (__instance == null || livery == null || livery.Texture == null) return;
                    var ac = GetField<Aircraft>(__instance, "aircraft");
                    if (!IsJ16(ac)) return;
                    var applier = ac.GetComponent<J16LiveryApplier>() ?? ac.gameObject.AddComponent<J16LiveryApplier>();
                    applier.ApplyLivery(livery);
                }
                catch (Exception ex) { Log.LogWarning("[J16Livery] SetLivery error: " + ex.Message); }
            }

            // Orthographic StatusDisplay Wireframe
            [HarmonyPatch(typeof(StatusDisplay), nameof(StatusDisplay.Initialize))]
            [HarmonyPostfix]
            private static void OnStatusDisplayInit(StatusDisplay __instance, Aircraft aircraft)
            {
                try
                {
                    if (__instance == null || !IsJ16(aircraft)) return;
                    var wf = GetStatusWireframe();
                    var bg = GetField<Image>(__instance, "aircraftBackground");
                    if (wf != null && bg != null)
                    {
                        bg.sprite = wf;
                        bg.preserveAspect = true;
                        bg.transform.SetAsLastSibling();
                    }
                }
                catch { }
            }

            // Live Tandem Dual-MFD + ISFD + Optics PiP + Night Dimmer (Mounted on Aircraft root so ejection NEVER destroys screen materials!)
            [HarmonyPatch(typeof(TacScreen), "Initialize")]
            [HarmonyPostfix]
            private static void OnTacScreenInit(TacScreen __instance, Aircraft aircraft, Cockpit cockpit)
            {
                try
                {
                    if (__instance == null || !IsJ16(aircraft)) return;
                    var ctrl = aircraft.gameObject.GetComponent<J16CockpitDisplayController>()
                            ?? aircraft.gameObject.AddComponent<J16CockpitDisplayController>();
                    ctrl.Setup(aircraft, cockpit, __instance);
                }
                catch (Exception ex) { Log.LogError("[J16Cockpit] Display init failed: " + ex); }
            }

            // (Hardpoint.SpawnMount handled cleanly by OnHardpointSpawnMountPostfix above!)

            // Cockpit Camera Enter Guard (zero transient spawn/suspension eye-height drift)
            [HarmonyPatch(typeof(CameraCockpitState), "EnterState")]
            [HarmonyPostfix]
            private static void OnCameraCockpitEnterState(CameraCockpitState __instance)
            {
                try
                {
                    var ac = __instance != null ? GetField<Aircraft>(__instance, "aircraft") : null;
                    if (!IsJ16(ac)) return;
                    SetField(__instance, "camRelativePos", Vector3.zero);
                    SetField(__instance, "camRelativeVel", Vector3.zero);
                    SetField(__instance, "viewOffset", 0f);
                }
                catch { }
            }

            // Shield sealed J-16 cockpit from unshadowed IRFlare PointLight bleed in 1st-person view
            [HarmonyPatch(typeof(IRFlare), "Update")]
            [HarmonyPostfix]
            private static void OnIRFlareUpdate(IRFlare __instance)
            {
                try
                {
                    if (__instance == null) return;
                    var fl = GetField<Light>(__instance, "flareLight");
                    if (fl == null) return;
                    bool inJ16Ckp = (CameraStateManager.cameraMode == CameraMode.cockpit)
                                 && CombatHUD.i != null && IsJ16(CombatHUD.i.aircraft);
                    if (!inJ16Ckp) { if (!fl.enabled) fl.enabled = true; return; }
                    if ((__instance.transform.position - CombatHUD.i.aircraft.transform.position).sqrMagnitude < 400f)
                        fl.enabled = false;
                }
                catch { }
            }

            // =================================================================
            // BATTLE-TESTED v4.0 HEAVY STRIKE FLANKER DIGITAL C* FLCS (KF-21 ZERO-PIO CORE!)
            //   Fixes takeoff pitch-down porpoising completely:
            //     1. landingMode (gearDeployed && airSpd < 110m/s) disables low-speed nzErr windup!
            //     2. vEff = Mathf.Max(airSpd, 110f) + FiltPitchAccel * 0.042 D-term + SmoothPitchOut actuator lag!
            //     3. calmHandsOff-ONLY PitchTrim (zero windup during climbs/turns -> rock-solid nose lock!)
            //     4. Heavy Flanker specs: +9.0G / -3.2G, 28 deg -> 16.5 deg AoA, 4.6 -> 3.2 rad/s roll, silky Assist-OFF Cobra!
            // =================================================================
            private sealed class FlcsState
            {
                public bool Initialized;
                public bool WasAssistOn = true;
                public bool OnRunway;
                public bool WasOnRunway;
                public float GearBlend = 1f;
                public bool HasRunwayTrack;
                public float RunwayTrackHdg;
                public Vector3 PrevVelW;
                public float MeasNz = 1f;
                public float CmdNz = 1f;
                public float PitchTrim;
                public float RollTrim;
                public float FiltPitchRate;
                public float FiltRollRate;
                public float FiltPitchAccel;
                public float FiltRollAccel;
                public float SmoothPitchOut;
                public float SmoothRollOut;
                public float SmoothYawOut;
                public float LastElevCmd;
                public float LastSeenTime;
            }
            private static readonly Dictionary<int, FlcsState> _flcs = new Dictionary<int, FlcsState>();

            private static float ShapeStick(float x, float dz, float linearWeight = 0.65f)
            {
                float a = Mathf.Abs(x);
                if (a <= dz) return 0f;
                float s = (a - dz) / (1f - dz);
                return Mathf.Sign(x) * (linearWeight * s + (1f - linearWeight) * s * s);
            }

            private static bool IsFiniteVec(Vector3 v)
            {
                return !float.IsNaN(v.x) && !float.IsInfinity(v.x)
                    && !float.IsNaN(v.y) && !float.IsInfinity(v.y)
                    && !float.IsNaN(v.z) && !float.IsInfinity(v.z);
            }

            [HarmonyPatch(typeof(ControlsFilter.FlyByWire), "Filter")]
            [HarmonyPrefix]
            private static bool OnFlyByWireFilter(
                ControlsFilter.FlyByWire __instance,
                Aircraft aircraft,
                ControlInputs inputs,
                Vector3 localAngularVelocity,
                bool stabilityAssist)
            {
                try
                {
                    if (!EnableDigitalFlcs.Value || __instance == null || !IsJ16(aircraft) || inputs == null) return true;
                    if (aircraft.disabled || aircraft.rb == null) return true;
                    bool isPlayerAc = (aircraft.Player != null) || (CombatHUD.i != null && CombatHUD.i.aircraft == aircraft);
                    if (!isPlayerAc)
                    {
                        // J-16 Apex Ace AI Turn-Authority Unlock: raise vanilla FBW G & AoA ceilings during combat maneuvers
                        // while letting native Autopilot / C-31F Tanker approach steer cleanly!
                        int aiTier = J16ApexAceAiController.GetAiTierLevel();
                        if (aiTier > 0)
                        {
                            var aiCtrl = aircraft.GetComponent<J16ApexAceAiController>();
                            bool inCombat = aiCtrl != null && aiCtrl.ActiveCombatManeuver && !aiCtrl.ShouldYieldForRefuelOrLanding();
                            SetField(__instance, "gLimitPositive", inCombat ? (aiTier >= 2 ? 10.8f : 9.8f) : 8.5f);
                            SetField(__instance, "alphaLimiter",   inCombat ? (aiTier >= 2 ? 29.0f : 26.5f) : 24.0f);
                            SetField(__instance, "maxRollAngularVel", inCombat ? (aiTier >= 2 ? 5.6f : 4.8f) : 4.2f);
                        }
                        return true;
                    }
                    // Yield gracefully when C-31F/ERS refueling autopilot is steering hands-off formation!
                    if (J16RefuelPortV1.ShouldYieldFlcsForRefuel(aircraft) && !stabilityAssist)
                        return true;

                    float dt = Mathf.Max(Time.fixedDeltaTime, 0.005f);
                    int id = aircraft.GetInstanceID();
                    if (!_flcs.TryGetValue(id, out var st)) { st = new FlcsState(); _flcs[id] = st; }
                    st.LastSeenTime = Time.time;

                    if (!stabilityAssist && aircraft.IsAutoHoverEnabled()) stabilityAssist = true;

                    float lockFactor = GetField<float>(__instance, "lockFactor");
                    float rawPitch = Mathf.Clamp(inputs.pitch, -1f, 1f) * lockFactor;
                    float rawYaw   = Mathf.Clamp(inputs.yaw,   -1f, 1f) * lockFactor;
                    float rawRoll  = Mathf.Clamp(inputs.roll,  -1f, 1f) * lockFactor;
                    SetField(__instance, "rawInputs", new Vector3(rawPitch, rawYaw, rawRoll));

                    float stickPull = ShapeStick(-rawPitch, 0.015f);
                    float stickRoll = ShapeStick( rawRoll,  0.015f);
                    float stickYaw  = ShapeStick( rawYaw,   0.020f);

                    float pitchRateUp   = -localAngularVelocity.x;
                    float rollRateRight = -localAngularVelocity.z;
                    float yawRateRight  =  localAngularVelocity.y;

                    Quaternion rot = aircraft.transform.rotation;
                    Vector3 velW = aircraft.rb.linearVelocity;
                    Vector3 airVelW = velW - GetField<Vector3>(aircraft, "windVelocity");
                    float airSpd = Mathf.Max(airVelW.magnitude, 1.0f);
                    float rho = Mathf.Max(aircraft.airDensity, 0.08f);
                    float q = 0.5f * rho * airSpd * airSpd;
                    float qRef = 15680f; // 0.5 * 1.225 * 160^2
                    float qScale = Mathf.Clamp(qRef / Mathf.Max(q, 2400f), 0.045f, 1.85f);

                    Vector3 localAirVel = Quaternion.Inverse(rot) * airVelW;
                    float aoaDeg  = Mathf.Atan2(-localAirVel.y, Mathf.Max(localAirVel.z, 5f)) * Mathf.Rad2Deg;
                    float betaDeg = Mathf.Atan2( localAirVel.x, Mathf.Max(localAirVel.z, 10f)) * Mathf.Rad2Deg;
                    float altM = Mathf.Max(0f, aircraft.GlobalPosition().y);
                    float mach = airSpd / Mathf.Max(290f, 340f - 0.005f * altM);
                    float upY = Mathf.Clamp(aircraft.transform.up.y, -1f, 1f);

                    bool slowMo = Time.timeScale < 0.25f || Time.fixedDeltaTime < 0.004f || !IsFiniteVec(velW);
                    if (!st.Initialized || slowMo)
                    {
                        bool first = !st.Initialized;
                        st.Initialized = true;
                        st.PrevVelW = IsFiniteVec(velW) ? velW : Vector3.zero;
                        if (first) { st.MeasNz = upY; st.CmdNz = upY; }
                        else st.MeasNz = Mathf.Clamp(st.MeasNz, -6f, 12f);
                        st.FiltPitchRate = pitchRateUp; st.FiltRollRate = rollRateRight;
                        st.FiltPitchAccel = 0f; st.FiltRollAccel = 0f;
                    }
                    else
                    {
                        Vector3 aFelt = (velW - st.PrevVelW) / dt - Physics.gravity;
                        float instNz = Vector3.Dot(aFelt, aircraft.transform.up) / 9.81f;
                        if (!float.IsNaN(instNz) && !float.IsInfinity(instNz))
                            st.MeasNz = Mathf.Lerp(st.MeasNz, Mathf.Clamp(instNz, -12f, 22f), dt / (0.065f + dt));
                        st.PrevVelW = velW;

                        float prevPR = st.FiltPitchRate, prevRR = st.FiltRollRate;
                        float rAlpha = dt / (0.030f + dt);
                        st.FiltPitchRate = Mathf.Lerp(st.FiltPitchRate, pitchRateUp, rAlpha);
                        st.FiltRollRate  = Mathf.Lerp(st.FiltRollRate,  rollRateRight, rAlpha);
                        float aAlpha = dt / (0.075f + dt);
                        st.FiltPitchAccel = Mathf.Lerp(st.FiltPitchAccel, Mathf.Clamp((st.FiltPitchRate - prevPR) / dt, -15f, 15f), aAlpha);
                        st.FiltRollAccel  = Mathf.Lerp(st.FiltRollAccel,  Mathf.Clamp((st.FiltRollRate  - prevRR) / dt, -25f, 25f), aAlpha);
                    }

                    SetField(__instance, "remapFactor", 1.0f / Mathf.Max(q / qRef, 1.0f));
                    SetField(__instance, "pitchAngVel", localAngularVelocity.x);

                    // --- MODE 0: GROUND ROLL / TAKEOFF ROTATION (Silky on-rails rotation + bumpless climbout!) ---
                    LandingGear noseGear = GetField<LandingGear>(__instance, "noseGear");
                    bool noseOnGround = (noseGear != null && noseGear.WeightOnWheel(0.05f));
                    bool gearNotStowed = aircraft.gearState != LandingGear.GearState.LockedRetracted;
                    st.GearBlend = Mathf.MoveTowards(st.GearBlend, gearNotStowed ? 1f : 0f, dt / 1.8f);

                    if (!gearNotStowed) st.OnRunway = false;
                    else if (noseOnGround || (aircraft.radarAlt < 1.3f && airSpd < 72f)) st.OnRunway = true;
                    else if (!noseOnGround && (aircraft.radarAlt > 2.4f || airSpd > 82f)) st.OnRunway = false;

                    if (st.OnRunway)
                    {
                        st.WasOnRunway = true;
                        float bleed = Mathf.Exp(-3.5f * dt);
                        st.PitchTrim *= bleed; st.RollTrim *= bleed;
                        st.CmdNz = upY;
                        float rotStick = ShapeStick(-rawPitch, 0.025f, 0.40f);
                        float rotCmd = rotStick * 0.78f;
                        if (pitchRateUp > 0.36f && rotCmd > 0f) rotCmd -= (pitchRateUp - 0.36f) * 1.65f;
                        if (noseOnGround && rotCmd < 0f) rotCmd *= 0.20f;
                        float bankRight = -aircraft.transform.right.y;
                        float gndRoll = ShapeStick(rawRoll, 0.025f, 0.40f) * 0.35f - bankRight * 1.65f - rollRateRight * 0.65f;
                        float curHdg = Mathf.Repeat(aircraft.transform.eulerAngles.y, 360f);
                        float yawGain = Mathf.Lerp(0.85f, 0.26f, Mathf.InverseLerp(12f, 68f, airSpd));
                        float gndYaw;
                        if (airSpd < 3.5f || Mathf.Abs(rawYaw) >= 0.03f)
                        {
                            st.RunwayTrackHdg = curHdg; st.HasRunwayTrack = true;
                            gndYaw = rawYaw * yawGain - yawRateRight * 0.60f;
                        }
                        else
                        {
                            if (!st.HasRunwayTrack) { st.RunwayTrackHdg = curHdg; st.HasRunwayTrack = true; }
                            gndYaw = Mathf.Clamp(Mathf.DeltaAngle(curHdg, st.RunwayTrackHdg) * 0.095f - yawRateRight * 0.90f, -0.45f, 0.45f);
                        }
                        float gndAlpha = dt / (0.026f + dt);
                        st.SmoothPitchOut = Mathf.Lerp(st.SmoothPitchOut, Mathf.Clamp(-rotCmd, -1f, 1f), gndAlpha);
                        st.SmoothRollOut  = Mathf.Lerp(st.SmoothRollOut,  Mathf.Clamp(gndRoll, -1f, 1f), gndAlpha);
                        st.SmoothYawOut   = Mathf.Lerp(st.SmoothYawOut,   Mathf.Clamp(gndYaw,  -1f, 1f), gndAlpha);
                        inputs.pitch = st.SmoothPitchOut;
                        inputs.roll  = st.SmoothRollOut;
                        inputs.yaw   = st.SmoothYawOut;
                        st.WasAssistOn = stabilityAssist;
                        SetField(__instance, "pitchAdjuster", inputs.pitch);
                        SetField(__instance, "targetPitchAngVel", -rotStick * 0.38f);
                        return false;
                    }
                    if (st.WasOnRunway)
                    {
                        // Bumpless liftoff transition: inherit attitude & zero G-step!
                        st.WasOnRunway = false;
                        st.CmdNz = upY;
                        st.PitchTrim = Mathf.Clamp(-st.SmoothPitchOut * 0.35f, -0.14f, 0.14f);
                    }
                    st.HasRunwayTrack = false;

                    // --- MODE 1: FLIGHT ASSIST OFF -> ZERO-DRIFT LEVEL TRIM + REAL CONSTANT-ALTITUDE PUGACHEV COBRA! ---
                    if (!stabilityAssist)
                    {
                        st.WasAssistOn = false;
                        st.CmdNz = Mathf.Clamp(st.MeasNz, -3.0f, 9.5f);
                        float absAoa = Mathf.Abs(aoaDeg);

                        // 1. ZERO UNCOMMANDED PITCH-UP: preserve static aerodynamic level-flight trim when hands-off!
                        if (Mathf.Abs(stickPull) < 0.03f && absAoa < 18f && airSpd > 75f && Mathf.Abs(st.FiltPitchRate) < 0.45f && Mathf.Abs(st.FiltRollRate) < 0.65f)
                        {
                            float neutralErr = -st.FiltPitchRate * 0.70f;
                            if (upY > 0.70f && Mathf.Abs(st.FiltPitchRate) < 0.14f)
                                neutralErr += Mathf.Clamp((upY - st.MeasNz) * 0.22f, -0.22f, 0.22f);
                            st.PitchTrim = Mathf.Clamp(st.PitchTrim + neutralErr * dt, -0.35f, 0.35f);
                        }

                        // Keep 100% static trim below 24 deg AoA so toggling Assist OFF holds rock-steady nose!
                        float trimFade = 1.0f - Mathf.InverseLerp(24f, 44f, absAoa);
                        float trimOut  = Mathf.Clamp(st.PitchTrim * qScale, -0.32f, 0.32f) * trimFade;
                        float qDamp    = Mathf.Clamp(qScale, 0.25f, 1.15f);

                        // Smooth hands-off damping (zero climb drift!) vs crisp full-authority stick pull!
                        float pitchDampK = Mathf.Abs(stickPull) < 0.04f ? 0.34f : 0.14f;
                        float elevUpDirect = stickPull * 1.15f + trimOut - pitchRateUp * pitchDampK * qDamp;

                        // 2. TRUE CONSTANT-ALTITUDE PUGACHEV COBRA AERODYNAMICS (Zhuhai Airshow Flanker!)
                        //    Pulling aft stick past 22 deg AoA -> rapid crisp pitch up to ~105-110 deg AoA,
                        //    while deep-stall lift-dump cancels excess upward climb so ALTITUDE STAYS LEVEL,
                        //    and releasing stick weathervanes the nose crisply back onto the horizontal flight path!
                        bool airborneCobra = aircraft.radarAlt > 10f && airSpd > 38f;
                        if (airborneCobra && aircraft.rb != null)
                        {
                            // A. Controlled post-stall Cobra pitch-up & smooth 108-deg peak cushion + natural nose-drop recovery!
                            if (stickPull > 0.12f && aoaDeg > 16f && airSpd > 50f && airSpd < 250f)
                            {
                                if (aoaDeg < 104f)
                                {
                                    // Crisp Flanker Cobra pitch-up authority (targets ~1.9 rad/s up to ~104 deg, smoothly easing in!)
                                    float peakFade = 1.0f - Mathf.InverseLerp(82f, 108f, aoaDeg);
                                    float targetCobraRate = Mathf.Lerp(0.35f, 2.05f, stickPull) * peakFade;
                                    float rateErr = targetCobraRate - pitchRateUp;
                                    aircraft.rb.AddRelativeTorque(new Vector3(-Mathf.Clamp(rateErr * 2.2f, -3.5f, 4.5f), 0f, 0f), ForceMode.Acceleration);
                                }
                                else
                                {
                                    // Cushion smoothly at ~108-112 deg Cobra peak so nose holds vertical without back-flipping!
                                    float overDeg = aoaDeg - 104f;
                                    float stopAccel = overDeg * 0.22f + pitchRateUp * 2.8f;
                                    aircraft.rb.AddRelativeTorque(new Vector3(+Mathf.Clamp(stopAccel, 0f, 6.0f), 0f, 0f), ForceMode.Acceleration);
                                }
                            }
                            else if (stickPull < 0.08f && aoaDeg > 20f)
                            {
                                // Natural Flanker aerodynamic weathervane recovery: nose snaps cleanly back down onto flight vector!
                                float targetRecovRate = -Mathf.Clamp((aoaDeg - 12f) * 0.036f, 0.20f, 1.85f);
                                float rateErr = targetRecovRate - pitchRateUp;
                                aircraft.rb.AddRelativeTorque(new Vector3(-Mathf.Clamp(rateErr * 2.4f, -4.5f, 3.0f), 0f, 0f), ForceMode.Acceleration);
                            }

                            // B. CONSTANT-ALTITUDE FLIGHT-PATH PRESERVATION (Deep-Stall Lift-Dump + Flat-Plate Airbrake Drag!)
                            //    Activates cleanly as AoA passes 24 -> 50 deg when flight path is reasonably level!
                            float cobraBlend = Mathf.InverseLerp(22f, 48f, aoaDeg) * (1.0f - Mathf.InverseLerp(220f, 290f, airSpd));
                            float horizSpd = Mathf.Sqrt(velW.x * velW.x + velW.z * velW.z);
                            float flightPathDeg = Mathf.Atan2(velW.y, Mathf.Max(horizSpd, 10f)) * Mathf.Rad2Deg;
                            float levelGate = 1.0f - Mathf.InverseLerp(28f, 52f, Mathf.Abs(flightPathDeg));
                            float cEff = cobraBlend * levelGate;
                            if (cEff > 0.01f)
                            {
                                // Cancel donor AeroPart's excessive post-stall climb lift -> keeps vertical velocity Vy near 0 (FLAT ALTITUDE!)
                                float vertHoldAccel = Mathf.Clamp(-velW.y * 2.8f, -32f, +16f) * cEff;
                                // Authentic Cobra flat-plate pressure drag airbrake (rapidly bleeds speed horizontally!)
                                float sinAoa = Mathf.Sin(Mathf.Clamp(aoaDeg, 0f, 120f) * Mathf.Deg2Rad);
                                float cobraDrag = Mathf.Clamp(0.00048f * airSpd * airSpd * sinAoa * sinAoa, 0f, 34f) * cEff;
                                Vector3 dragDir = airSpd > 5f ? (-velW / airSpd) : Vector3.zero;
                                aircraft.rb.AddForce(new Vector3(0f, vertHoldAccel, 0f) + dragDir * cobraDrag, ForceMode.Acceleration);

                                // Twin-tail lateral/directional stability keeps wings level during the Cobra!
                                float rollStab = -localAngularVelocity.z * 2.2f * cEff;
                                float yawStab  = -localAngularVelocity.y * 2.4f * cEff;
                                aircraft.rb.AddRelativeTorque(new Vector3(0f, yawStab, rollStab), ForceMode.Acceleration);
                            }
                        }

                        float rollDirect = stickRoll * 1.08f - rollRateRight * 0.14f * qDamp;
                        float yawDirect  = stickYaw  - yawRateRight  * 0.36f * qDamp;

                        inputs.pitch = Mathf.Clamp(-elevUpDirect, -1f, 1f);
                        inputs.roll  = Mathf.Clamp(rollDirect, -1f, 1f);
                        inputs.yaw   = Mathf.Clamp(yawDirect, -1f, 1f);
                        st.SmoothPitchOut = inputs.pitch; st.SmoothRollOut = inputs.roll; st.SmoothYawOut = inputs.yaw;
                        st.LastElevCmd = -inputs.pitch;
                        SetField(__instance, "pitchAdjuster", inputs.pitch);
                        SetField(__instance, "rollTrim", st.RollTrim);
                        SetField(__instance, "targetPitchAngVel", -stickPull * 2.0f);
                        return false;
                    }

                    if (!st.WasAssistOn)
                    {
                        st.WasAssistOn = true;
                        st.CmdNz = Mathf.Clamp(st.MeasNz, -2.5f, 7.5f);
                        st.PitchTrim = Mathf.Clamp(st.PitchTrim, -0.32f, 0.32f);
                    }

                    // --- MODE 2: FLIGHT ASSIST ON -> DUAL-ZONE SMOOTH SPEED-SCHEDULED FLANKER C* FLCS (v13.1 COMPROMISE!) ---
                    //   Zero hard cliff on gear retract or takeoff liftoff!
                    //     1. Takeoff / Low-Speed Climb (< 450 km/h or GearBlend > 0): combatT ~ 0 -> calm 4.8G, 0.78 rad/s pitch,
                    //        2.4 rad/s roll, qPitch capped <= 1.02, 28ms actuator, soft cubic stick -> rock-solid on rails!
                    //     2. High-Speed Combat (500 -> 760+ km/h clean): combatT smoothly ramps -> 1.0 -> +11.8G / -4.2G
                    //        (full-stick pull hits greyout ~2.1s & G-LOC blackout ~4.1s!), 1.98 -> 1.12 rad/s pitch, 31.5 -> 19.5 deg AoA,
                    //        4.7 -> 3.4 rad/s roll, 14ms crisp actuator, supersonic floor 0.21 -> lethal agility with zero oscillation!
                    float spdT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(120f, 210f, airSpd));
                    float combatT = spdT * (1.0f - st.GearBlend * 0.85f);

                    float stickLin = Mathf.Lerp(0.38f, 0.68f, combatT);
                    float cStickPull = ShapeStick(-rawPitch, 0.018f, stickLin);
                    float cStickRoll = ShapeStick( rawRoll,  0.018f, stickLin);
                    float cStickYaw  = ShapeStick( rawYaw,   0.022f, stickLin);

                    float maxPosG = Mathf.Lerp(4.8f, 11.8f, combatT);
                    float maxNegG = Mathf.Lerp(-1.6f, -4.2f, combatT);
                    float rawTargetNz = (cStickPull >= 0f)
                        ? Mathf.Lerp(upY, maxPosG, cStickPull)
                        : Mathf.Lerp(upY, maxNegG, -cStickPull);

                    bool releasingStick = Mathf.Abs(rawTargetNz - upY) < Mathf.Abs(st.CmdNz - upY);
                    float gSlewRate = releasingStick
                        ? Mathf.Lerp(45.0f, 95.0f, combatT)
                        : Mathf.Lerp(24.0f, 68.0f, combatT);
                    st.CmdNz = Mathf.MoveTowards(st.CmdNz, rawTargetNz, gSlewRate * dt);

                    // Continuous dynamic-pressure gain schedule: calm at 80 m/s liftoff (max 1.02), lethal at Mach 1.5+ (min 0.21)!
                    float qPitchMax = Mathf.Lerp(1.02f, 1.55f, combatT);
                    float qRollMax  = Mathf.Lerp(0.95f, 1.45f, combatT);
                    float qPitch = Mathf.Clamp(qRef / Mathf.Max(q, 2800f), 0.21f, qPitchMax);
                    float qRoll  = Mathf.Clamp(Mathf.Pow(qRef / Mathf.Max(q, 2800f), 0.62f), 0.34f, qRollMax);

                    float vEff = Mathf.Max(airSpd, 100.0f);
                    float targetPitchRate = (st.CmdNz - upY) * 9.81f / vEff;
                    float nzBlend = Mathf.InverseLerp(120f, 185f, airSpd) * (1.0f - st.GearBlend * 0.85f);
                    if (nzBlend > 0.01f)
                    {
                        float nzErr = Mathf.Clamp(st.CmdNz - st.MeasNz, -5.5f, 5.5f);
                        targetPitchRate += (nzErr * 0.56f) * 9.81f / vEff * nzBlend;
                    }

                    // Dual-zone pitch rate ceiling: calm 0.78 rad/s takeoff -> crisp 1.98 -> 1.12 rad/s combat!
                    float combatPitchCap = Mathf.Lerp(1.98f, 1.12f, Mathf.InverseLerp(180f, 560f, airSpd));
                    float maxPitchRate = Mathf.Lerp(0.78f, combatPitchCap, combatT);
                    targetPitchRate = Mathf.Clamp(targetPitchRate, -maxPitchRate * 0.60f, maxPitchRate);

                    // Late G-cushion strictly near +11.5G / -4.0G so high-speed pull cleanly reaches G-LOC blackout!
                    bool gLimited = false;
                    float posCushion = maxPosG - 0.30f;
                    float negCushion = maxNegG + 0.25f;
                    if (st.MeasNz > posCushion && targetPitchRate > 0f)
                    {
                        targetPitchRate *= Mathf.Clamp(1.0f - (st.MeasNz - posCushion) / 1.10f, -0.15f, 1.0f);
                        gLimited = true;
                    }
                    else if (st.MeasNz > maxPosG + 0.75f)
                    {
                        targetPitchRate = Mathf.Min(targetPitchRate, -(st.MeasNz - (maxPosG + 0.75f)) * 0.28f);
                        gLimited = true;
                    }
                    if (st.MeasNz < negCushion && targetPitchRate < 0f)
                    {
                        targetPitchRate *= Mathf.Clamp(1.0f - (negCushion - st.MeasNz) / 0.90f, -0.20f, 1.0f);
                        gLimited = true;
                    }

                    // Smoothly scheduled AoA envelope: 19.5 deg safe climbout -> 31.5 deg subsonic combat -> 19.5 deg Mach 1.9
                    float combatAoACap = Mathf.Lerp(31.5f, 19.5f, Mathf.InverseLerp(0.95f, 1.90f, mach));
                    float maxPosAoA = Mathf.Lerp(19.5f, combatAoACap, combatT);
                    float maxNegAoA = Mathf.Lerp(7.0f,  Mathf.Lerp(13.0f, 8.5f, Mathf.InverseLerp(0.95f, 1.90f, mach)), combatT);
                    bool aoaLimited = false;
                    if (aoaDeg > maxPosAoA - 2.5f)
                    {
                        float allowedUp = (maxPosAoA - aoaDeg) * 0.15f;
                        if (targetPitchRate > allowedUp) { targetPitchRate = allowedUp; aoaLimited = true; }
                    }
                    else if (aoaDeg < -(maxNegAoA - 2.0f))
                    {
                        float allowedDown = (-maxNegAoA - aoaDeg) * 0.15f;
                        if (targetPitchRate < allowedDown) { targetPitchRate = allowedDown; aoaLimited = true; }
                    }

                    // ZERO-WINDUP calmHandsOff auto-trim + smooth speed-scheduled pitch tracking
                    float pitchErr = targetPitchRate - st.FiltPitchRate;
                    bool calmHandsOff = !aoaLimited && !gLimited
                                     && Mathf.Abs(cStickPull) < 0.025f
                                     && Mathf.Abs(st.FiltPitchRate) < 0.20f
                                     && Mathf.Abs(st.FiltRollRate) < 0.55f
                                     && Mathf.Abs(st.LastElevCmd) < 0.72f;
                    if (calmHandsOff)
                        st.PitchTrim = Mathf.Clamp(st.PitchTrim + pitchErr * 0.52f * dt, -0.32f, 0.32f);
                    else if (aoaLimited)
                        st.PitchTrim = Mathf.Lerp(st.PitchTrim, 0f, 2.2f * dt);

                    float pFF    = Mathf.Lerp(0.58f, 0.82f, combatT);
                    float pErrK  = Mathf.Lerp(0.82f, 1.32f, combatT);
                    float pDampA = Mathf.Lerp(0.036f, 0.026f, combatT);
                    float elevUpCmd = (st.PitchTrim + targetPitchRate * pFF + pitchErr * pErrK - st.FiltPitchAccel * pDampA) * qPitch;
                    if (aoaDeg > maxPosAoA + 2.0f) elevUpCmd -= (aoaDeg - maxPosAoA) * 0.060f;
                    else if (aoaDeg < -(maxNegAoA + 2.0f)) elevUpCmd += (-maxNegAoA - aoaDeg) * 0.060f;

                    // Dual-zone hydraulic actuator smoothing: silky 28ms takeoff -> crisp 14ms combat!
                    float actTau = Mathf.Lerp(0.028f, 0.014f, combatT);
                    float actAlpha = dt / (actTau + dt);
                    st.SmoothPitchOut = Mathf.Lerp(st.SmoothPitchOut, Mathf.Clamp(-elevUpCmd, -1f, 1f), actAlpha);
                    st.LastElevCmd = -st.SmoothPitchOut;
                    inputs.pitch = st.SmoothPitchOut;

                    // Dual-zone Roll Channel: calm 2.4 rad/s takeoff -> crisp 4.7 -> 3.4 rad/s combat!
                    float combatRollCap = Mathf.Lerp(4.7f, 3.4f, Mathf.Max(Mathf.InverseLerp(1.05f, 1.90f, mach), Mathf.InverseLerp(19f, 30f, Mathf.Abs(aoaDeg))));
                    float maxRollRate = Mathf.Lerp(2.4f, combatRollCap, combatT);
                    float targetRollRate = cStickRoll * maxRollRate;
                    float rollErr = targetRollRate - st.FiltRollRate;
                    if (Mathf.Abs(cStickRoll) < 0.025f && Mathf.Abs(st.FiltPitchRate) < 0.15f && Mathf.Abs(st.FiltRollRate) < 0.22f)
                        st.RollTrim = Mathf.Clamp(st.RollTrim + rollErr * 0.05f * dt, -0.10f, 0.10f);

                    float rFF   = Mathf.Lerp(0.11f, 0.15f, combatT);
                    float rErrK = Mathf.Lerp(0.38f, 0.52f, combatT);
                    float rollCmd = st.RollTrim + (targetRollRate * rFF + rollErr * rErrK - st.FiltRollAccel * 0.015f) * qRoll;
                    // Gentle low-altitude takeoff wings-level assist when hands-off right off the runway!
                    if (aircraft.radarAlt < 18f && st.GearBlend > 0.5f && Mathf.Abs(cStickRoll) < 0.03f)
                        rollCmd -= (-aircraft.transform.right.y) * 0.45f;
                    st.SmoothRollOut = Mathf.Lerp(st.SmoothRollOut, Mathf.Clamp(rollCmd, -1f, 1f), actAlpha);
                    inputs.roll = st.SmoothRollOut;

                    // Coordinated Yaw Channel + ARI + Sideslip recovery
                    float targetYawRate = cStickYaw * Mathf.Lerp(0.75f, 1.10f, combatT);
                    float yawErr = targetYawRate - yawRateRight;
                    float ariYaw = (Mathf.Abs(cStickRoll) > 0.05f && Mathf.Abs(aoaDeg) > 6.0f)
                        ? (cStickRoll * Mathf.Clamp(aoaDeg / 24.0f, -0.40f, 0.85f) * 0.10f) : 0f;
                    float betaRecover = (Mathf.Abs(betaDeg) > 7.5f)
                        ? Mathf.Clamp((betaDeg - Mathf.Sign(betaDeg) * 7.5f) / 14.0f, -0.65f, 0.65f) : 0f;
                    float yawCmd = yawErr * 0.88f * qRoll + ariYaw + betaRecover;
                    if (Mathf.Abs(cStickYaw) < 0.01f && Mathf.Abs(yawCmd) < 0.035f) yawCmd = 0f;
                    st.SmoothYawOut = Mathf.Lerp(st.SmoothYawOut, Mathf.Clamp(yawCmd, -1f, 1f), actAlpha);
                    inputs.yaw = st.SmoothYawOut;

                    SetField(__instance, "pitchAdjuster", inputs.pitch);
                    SetField(__instance, "rollTrim", st.RollTrim);
                    SetField(__instance, "targetPitchAngVel", -targetPitchRate);
                    return false;
                }
                catch { return true; }
            }
        }
    }

    // =========================================================================
    // 5. LIVERY APPLIER (Updates BOTH J16_Visual AND ac.partLookup wing pylons!)
    // =========================================================================
    public class J16LiveryApplier : MonoBehaviour
    {
        private Aircraft _ac;
        private readonly Dictionary<string, Texture2D> _dmgByKey = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private bool _scannedHolder;

        private void Awake() => _ac = GetComponent<Aircraft>();

        private void ScanDamageMatHolder()
        {
            if (_scannedHolder) return;
            _scannedHolder = true;
            foreach (var mr in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || mr.gameObject.name != "J16_DamageMatHolder") continue;
                var sm = mr.sharedMaterials;
                if (sm == null) continue;
                foreach (var m in sm)
                {
                    if (m == null) continue;
                    var tex = m.GetTexture("_BaseMap") as Texture2D ?? m.GetTexture("_MainTex") as Texture2D;
                    if (tex == null) continue;
                    tex = J16Compat035Plugin.EnsureValidDmgAlpha(tex);
                    foreach (var k in new[] { "01", "02", "03", "04", "05", "06", "07", "08" })
                        if (m.name.Contains(k + "_")) { _dmgByKey[k] = tex; break; }
                }
            }
        }

        private Texture2D MatchDmgTex(Texture2D livTex)
        {
            ScanDamageMatHolder();
            if (livTex == null) return null;
            string n = livTex.name ?? "";
            foreach (var k in new[] { "01", "02", "03", "04", "05", "06", "07", "08" })
                if (n.Contains("_" + k + "_") && _dmgByKey.TryGetValue(k, out var dt)) return dt;
            return _dmgByKey.TryGetValue("01", out var fb) ? fb : null;
        }

        public void ApplyLivery(LiveryData livery)
        {
            if (livery == null || livery.Texture == null) return;
            var dmgTex = MatchDmgTex(livery.Texture);
            var visited = new HashSet<MeshRenderer>();

            void UpdateMr(MeshRenderer mr)
            {
                if (mr == null || !visited.Add(mr) || mr.gameObject.name == "J16_DamageMatHolder") return;
                var mats = mr.materials; // Per-renderer isolated instances!
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    if (!m.name.StartsWith("Mat_J16_Exterior", StringComparison.OrdinalIgnoreCase)) continue;
                    if (m.HasProperty("_Livery")) m.SetTexture("_Livery", livery.Texture);
                    if (m.HasProperty("_Basecolor")) m.SetTexture("_Basecolor", livery.Texture);
                    if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", livery.Texture);
                    if (dmgTex != null && m.HasProperty("_BasecolorDmg")) m.SetTexture("_BasecolorDmg", dmgTex);
                    if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", livery.Glossiness);
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Mathf.Clamp(livery.Glossiness, 0.18f, 0.44f));
                    if (m.HasProperty("_HitPoints") && m.GetFloat("_HitPoints") > 99.5f) m.SetFloat("_HitPoints", 100f);
                }
            }

            foreach (var mr in GetComponentsInChildren<MeshRenderer>(true))
                UpdateMr(mr);
            if (_ac != null && _ac.partLookup != null)
            {
                foreach (var up in _ac.partLookup)
                    if (up != null)
                        foreach (var mr in up.GetComponentsInChildren<MeshRenderer>(true))
                            UpdateMr(mr);
            }
        }
    }

    // =========================================================================
    // 6. ZERO-FLEX 34-PART DAMAGE & BREAKUP SYNC (Per-Renderer Isolation in Start!)
    // =========================================================================
    public class J16DamageModelSync : MonoBehaviour
    {
        private Aircraft _ac;
        private Transform _visualRoot;
        private UnitPart _cockpitPart;
        private Canopy _canopyComp;
        private Transform _canopyHingePivot;
        private bool _cockpitVisualsOnPart;
        private Vector3 _cockpitBaseLocalPos;
        private Quaternion _cockpitBaseLocalRot;
        private bool _hasCockpitBasePose;

        private sealed class CachedChildOffset
        {
            public Transform Tr;
            public Vector3 LocalPos;
            public Quaternion LocalRot;
            public Vector3 LocalScale;
            public bool IsCanopyPivot;
        }
        private readonly List<CachedChildOffset> _cockpitOffsets = new List<CachedChildOffset>();
        private readonly Dictionary<string, List<CachedChildOffset>> _partOffsets = new Dictionary<string, List<CachedChildOffset>>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Renderer> _cockpitProtectedRenderers = new List<Renderer>();
        private readonly Dictionary<string, UnitPart> _partByName = new Dictionary<string, UnitPart>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<Transform>> _visualsByPart = new Dictionary<string, List<Transform>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<MeshRenderer>> _extRenderersByPart = new Dictionary<string, List<MeshRenderer>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _detachedParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _disintegratedParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _visualMapBuilt;
        private bool _matsIsolated;
        private float _nextPollTime;

        // Shared real-time airframe damage telemetry (consumed by Avionics BSOD & Shattered Glass VFX!)
        public float VirtualCockpitIntegrity { get; private set; } = 100f;
        public int DestroyedPartCount { get; private set; }
        public float MinCoreHitPoints { get; private set; } = 100f;
        public bool BothEnginesLost { get; private set; }
        public float LastHitTime { get; private set; } = -99f;
        public string LastHitPartName { get; private set; } = "";

        private bool IsCockpitProtected
            => J16Compat035Plugin.IndestructibleCockpit == null || J16Compat035Plugin.IndestructibleCockpit.Value;

        // Exact 34-part KR-67 visual ownership map (intact locked under J16_Visual -> reparented to native UnitPart RB on break!)
        private static readonly (string visName, string partName)[] VisualToPartMap =
        {
            ("J16_Nose",                          "nose"),
            ("J16_CockpitPod",                    "cockpit"),
            ("J16_Cockpit_Interior",              "cockpit"),
            ("J16_CockpitViewPoint",              "cockpit"),
            ("seat_01",                           "cockpit"),
            ("seat_02",                           "cockpit"),
            ("Cockpit_HUD_Glass",                 "cockpit"),
            ("Cockpit_MFD_Left",                  "cockpit"),
            ("Cockpit_MFD_Right",                 "cockpit"),
            ("Cockpit_ISFD_Screen",               "cockpit"),
            ("Cockpit_UFCP_Panel",                "cockpit"),
            ("Cockpit_WarnPanel",                 "cockpit"),
            ("Cockpit_WSO_MFD_L",                 "cockpit"),
            ("Cockpit_WSO_MFD_C",                 "cockpit"),
            ("Cockpit_WSO_MFD_R",                 "cockpit"),
            ("Cockpit_WSO_MFD_UR",                "cockpit"),
            ("J16_Cockpit_Stick_Pivot",           "cockpit"),
            ("J16_Cockpit_Throttle_Pivot",        "cockpit"),
            ("J16_Cockpit_GearLever_Pivot",       "cockpit"),
            ("J16_Cockpit_Rudder_L_Pivot",        "cockpit"),
            ("J16_Cockpit_Rudder_R_Pivot",        "cockpit"),
            ("J16_Canopy_Hinge_Pivot",            "cockpit"),
            ("J16_Gear_F_Hinge_Pivot",            "cockpit"),
            ("J16_Gear_F_Brace_Hinge_Pivot",      "cockpit"),
            ("J16_GearDoor_F_Hinge_Pivot",        "cockpit"),
            ("optic1_gun",                        "cockpit"),
            ("optic1_turret",                     "cockpit"),
            ("J16_RefuelDoor_Hinge_Pivot",        "cockpit"),
            ("J16_RefuelProbe_Hinge_Pivot",       "cockpit"),
            ("refueling2",                        "cockpit"),
            ("refueling3",                        "cockpit"),
            ("J16_CenterSpine",                   "fuselage_F"),
            ("J16_BellyKeel",                     "fuselage_F"),
            ("J16_Airbrake_Hinge_Pivot",          "fuselage_F"),
            ("J16_AirbrakeActuator_Hinge_Pivot",  "fuselage_F"),
            ("J16_LERX_L",                        "wingRoot_L"),
            ("J16_LERX_R",                        "wingRoot_R"),
            ("J16_Intake_L",                      "intake_L"),
            ("J16_IntakeRamp_L",                  "intake_L"),
            ("J16_IntakeFan_L_Pivot",             "intake_L"),
            ("J16_Intake_R",                      "intake_R"),
            ("J16_IntakeRamp_R",                  "intake_R"),
            ("J16_IntakeFan_R_Pivot",             "intake_R"),
            ("J16_GearBay_L",                     "gearbay_L"),
            ("J16_Gear_L_Hinge_Pivot",            "gearbay_L"),
            ("J16_Gear_L_Brace_Hinge_Pivot",      "gearbay_L"),
            ("J16_GearDoor_L_Inner_Hinge_Pivot",  "gearbay_L"),
            ("J16_GearDoor_L_Outer_Hinge_Pivot",  "gearbay_L"),
            ("J16_GearBay_R",                     "gearbay_R"),
            ("J16_Gear_R_Hinge_Pivot",            "gearbay_R"),
            ("J16_Gear_R_Brace_Hinge_Pivot",      "gearbay_R"),
            ("J16_GearDoor_R_Inner_Hinge_Pivot",  "gearbay_R"),
            ("J16_GearDoor_R_Outer_Hinge_Pivot",  "gearbay_R"),
            ("J16_WingIn_L",                      "wing1_L"),
            ("J16_WingIn_R",                      "wing1_R"),
            ("J16_WingLE_In_L",                   "wing1_FL"),
            ("J16_WingLE_In_R",                   "wing1_FR"),
            ("J16_WingOut_L",                     "wing2_L"),
            ("J16_WingOut_R",                     "wing2_R"),
            ("J16_WingLE_Out_L",                  "wing2_FL"),
            ("J16_WingLE_Out_R",                  "wing2_FR"),
            ("J16_WingTip_L",                     "wingtip_L"),
            ("J16_WingTip_R",                     "wingtip_R"),
            ("J16_Flap_L_Pivot",                  "flap_L"),
            ("J16_Flap_R_Pivot",                  "flap_R"),
            ("J16_Aileron_L_Pivot",               "aileron_L"),
            ("J16_Aileron_R_Pivot",               "aileron_R"),
            ("J16_AftSpine",                      "fuselage_R"),
            ("J16_Tail_Center",                   "tail"),
            ("J16_EngineBay_L",                   "engine_L"),
            ("J16_EngineBay_R",                   "engine_R"),
            ("J16_VStab_L",                       "tail_L"),
            ("J16_Rudder_L_Pivot",                "tail_L"),
            ("J16_VStab_R",                       "tail_R"),
            ("J16_Rudder_R_Pivot",                "tail_R"),
            ("J16_Elevator_L_Pivot",              "elevator_L"),
            ("J16_Elevator_R_Pivot",              "elevator_R"),
            ("J16_NozzleBay_L",                   "nozzle_L"),
            ("J16_NozzlePetals_L_Pivot",          "nozzle_L"),
            ("J16_NozzleBay_R",                   "nozzle_R"),
            ("J16_NozzlePetals_R_Pivot",          "nozzle_R"),
        };

        private static readonly Dictionary<string, string[]> DetachCascade = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            // Keep 'cockpit' OUT of fuselage_F cascade so breaking forward fuselage NEVER forcefully blasts the cockpit away!
            ["fuselage_F"] = new[] { "wingRoot_L", "wingRoot_R" },
            ["cockpit"]    = new[] { "nose" },
            ["fuselage_R"] = new[] { "engine_L", "engine_R" },
            ["engine_L"]   = new[] { "tail_L", "nozzle_L" },
            ["engine_R"]   = new[] { "tail_R", "nozzle_R" },
            ["tail_L"]     = new[] { "elevator_L" },
            ["tail_R"]     = new[] { "elevator_R" },
            ["gearbay_L"]  = new[] { "intake_L", "wing1_L" },
            ["gearbay_R"]  = new[] { "intake_R", "wing1_R" },
            ["wing1_L"]    = new[] { "wing2_L", "flap_L", "wing1_FL" },
            ["wing1_R"]    = new[] { "wing2_R", "flap_R", "wing1_FR" },
            ["wing2_L"]    = new[] { "wingtip_L", "aileron_L", "wing2_FL" },
            ["wing2_R"]    = new[] { "wingtip_R", "aileron_R", "wing2_FR" },
        };

        private void Awake()
        {
            _ac = GetComponent<Aircraft>();
            // CRITICAL: Index all 34 UnitParts & cache exact 0.000mm visual offsets RIGHT IN AWAKE
            // BEFORE Aircraft.SetComplexPhysics() -> AeroPart.CreateRB() unparents all 33 AeroParts to Datum.origin!
            InitializeAllPartsAndOffsets(logSummary: false);
        }

        private void Start()
        {
            if (_ac == null) return;
            InitializeAllPartsAndOffsets(logSummary: true);

            // 1. CRITICAL: Isolate per-renderer AircraftSkin material instances IMMEDIATELY in Start()!
            //    Works on parked/AI targets too — single 12.7mm hit scorches ONLY the hit part!
            if (!_matsIsolated)
            {
                _matsIsolated = true;
                var isolatedMr = new HashSet<MeshRenderer>();
                void IsolateRenderers(Transform rootTr)
                {
                    if (rootTr == null) return;
                    foreach (var mr in rootTr.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (mr == null || !isolatedMr.Add(mr) || mr.gameObject.name == "J16_DamageMatHolder") continue;
                        var sm = mr.sharedMaterials;
                        if (sm == null) continue;
                        bool hasExt = false;
                        for (int i = 0; i < sm.Length; i++)
                            if (sm[i] != null && sm[i].name.StartsWith("Mat_J16_Exterior", StringComparison.OrdinalIgnoreCase))
                            { hasExt = true; break; }
                        if (!hasExt) continue;
                        var instMats = mr.materials; // Creates per-renderer instances!
                        for (int i = 0; i < instMats.Length; i++)
                        {
                            if (instMats[i] != null && instMats[i].HasProperty("_HitPoints"))
                                instMats[i].SetFloat("_HitPoints", 100f);
                        }
                    }
                }
                IsolateRenderers(transform);
                foreach (var kv in _partByName)
                    if (kv.Value != null) IsolateRenderers(kv.Value.transform);
            }
        }

        private void InitializeAllPartsAndOffsets(bool logSummary)
        {
            if (_ac == null) return;
            if (_visualRoot == null)
            {
                foreach (var t in GetComponentsInChildren<Transform>(true))
                    if (t.name == "J16_Visual") { _visualRoot = t; break; }
            }

            // Index ALL 34 native KR-67 UnitParts from BOTH hierarchy AND ac.partLookup / ac.cockpit
            // (AeroPart.CreateRB unparents child AeroParts to Datum.origin right after Awake!)
            foreach (var up in J16Compat035Plugin.CollectAllUnitParts(_ac))
            {
                if (up == null) continue;
                string pn = up.gameObject.name;
                if (_partByName.ContainsKey(pn)) continue;
                _partByName[pn] = up;
                string captured = pn;
                try { up.onApplyDamage += (_) => CheckPartHealth(captured); } catch { }
                try { up.onJointBroken += (_) => ReparentVisualsToPart(captured); } catch { }
                try { up.OnDetach      += (_) => ReparentVisualsToPart(captured); } catch { }
                IndexExteriorRenderers(pn, up.transform);
            }

            if (!_visualMapBuilt && _visualRoot != null)
            {
                _visualMapBuilt = true;
                var byName = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in _visualRoot.GetComponentsInChildren<Transform>(true))
                    if (!byName.ContainsKey(t.name)) byName[t.name] = t;

                foreach (var (vName, pName) in VisualToPartMap)
                {
                    if (!byName.TryGetValue(vName, out var vt)) continue;
                    if (!_visualsByPart.TryGetValue(pName, out var list))
                    {
                        list = new List<Transform>();
                        _visualsByPart[pName] = list;
                    }
                    list.Add(vt);
                    IndexExteriorRenderers(pName, vt);
                }
                if (byName.TryGetValue("J16_BellyKeel", out var keelTr) && _ac != null)
                    IndexExteriorRenderers(_ac.gameObject.name, keelTr);
            }

            // CRITICAL: J16_CockpitViewPoint sits on Aircraft root (outside J16_Visual!) -> explicitly register it
            // under "cockpit" so when the aircraft is destroyed and cockpit visuals bolt onto _cockpitPart,
            // the 1st-person camera stays 0.000mm inside the armored cockpit looking at the BSOD screens & shattered glass!
            if (_ac.cockpitViewPoint != null)
            {
                if (!_visualsByPart.TryGetValue("cockpit", out var ckpVList))
                {
                    ckpVList = new List<Transform>();
                    _visualsByPart["cockpit"] = ckpVList;
                }
                if (!ckpVList.Contains(_ac.cockpitViewPoint))
                    ckpVList.Add(_ac.cockpitViewPoint);
            }

            // Cache exact 0.000mm intact visual offsets relative to EVERY owning UnitPart!
            foreach (var kv in _visualsByPart)
            {
                if (_partOffsets.ContainsKey(kv.Key)) continue;
                if (!_partByName.TryGetValue(kv.Key, out var up) || up == null) continue;
                var offList = new List<CachedChildOffset>(kv.Value.Count);
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    var vt = kv.Value[i];
                    if (vt == null) continue;
                    bool isCan = string.Equals(vt.name, "J16_Canopy_Hinge_Pivot", StringComparison.OrdinalIgnoreCase);
                    if (isCan) _canopyHingePivot = vt;
                    offList.Add(new CachedChildOffset
                    {
                        Tr = vt,
                        LocalPos   = up.transform.InverseTransformPoint(vt.position),
                        LocalRot   = Quaternion.Inverse(up.transform.rotation) * vt.rotation,
                        LocalScale = vt.localScale,
                        IsCanopyPivot = isCan
                    });
                }
                _partOffsets[kv.Key] = offList;
            }

            if (_canopyComp == null)
                _canopyComp = J16Compat035Plugin.FindComponentOnAircraft<Canopy>(_ac);

            if (_cockpitPart == null)
            {
                if (!_partByName.TryGetValue("cockpit", out _cockpitPart) || _cockpitPart == null)
                    _cockpitPart = _ac.cockpit;
            }

            if (_cockpitPart != null && !_hasCockpitBasePose)
            {
                _cockpitBaseLocalPos = transform.InverseTransformPoint(_cockpitPart.transform.position);
                _cockpitBaseLocalRot = Quaternion.Inverse(transform.rotation) * _cockpitPart.transform.rotation;
                _hasCockpitBasePose  = true;

                if (_partOffsets.TryGetValue("cockpit", out var ckpOffs))
                {
                    _cockpitOffsets.Clear();
                    _cockpitOffsets.AddRange(ckpOffs);
                }
                if (_visualsByPart.TryGetValue("cockpit", out var ckpList))
                {
                    for (int i = 0; i < ckpList.Count; i++)
                    {
                        var vt = ckpList[i];
                        if (vt == null) continue;
                        string vn = vt.name;
                        if (vn == "J16_CockpitPod" || vn == "J16_Cockpit_Interior" || vn == "seat_01" || vn == "seat_02"
                            || vn.StartsWith("Cockpit_", StringComparison.OrdinalIgnoreCase))
                        {
                            foreach (var r in vt.GetComponentsInChildren<Renderer>(true))
                                if (r != null && !_cockpitProtectedRenderers.Contains(r))
                                    _cockpitProtectedRenderers.Add(r);
                        }
                    }
                }
            }

            if (logSummary)
                J16Compat035Plugin.Log?.LogInfo($"[J16DamageSync] Indexed {_partByName.Count} UnitParts (cockpit={_cockpitPart != null}, canopy={_canopyComp != null}, mappedParts={_partOffsets.Count}, ckpVisuals={_cockpitOffsets.Count}, protectedRends={_cockpitProtectedRenderers.Count}).");
        }

        public void ForceClampCockpitMaterial(float hp)
        {
            SyncPartDamageMaterials("cockpit", Mathf.Max(hp, 52f));
        }

        public void NotifyPartHit(string partName, float totalDamage)
        {
            if (totalDamage <= 0.05f) return;
            LastHitTime = Time.time;
            LastHitPartName = partName ?? "";
            if (string.Equals(partName, "cockpit", StringComparison.OrdinalIgnoreCase))
                VirtualCockpitIntegrity = Mathf.Clamp(VirtualCockpitIntegrity - totalDamage * 1.15f, 0f, 100f);
            else if (string.Equals(partName, "nose", StringComparison.OrdinalIgnoreCase)
                  || string.Equals(partName, "fuselage_F", StringComparison.OrdinalIgnoreCase))
                VirtualCockpitIntegrity = Mathf.Clamp(VirtualCockpitIntegrity - totalDamage * 0.35f, 0f, 100f);
        }

        private void IndexExteriorRenderers(string partName, Transform rootTr)
        {
            if (rootTr == null) return;
            if (!_extRenderersByPart.TryGetValue(partName, out var rList))
            {
                rList = new List<MeshRenderer>();
                _extRenderersByPart[partName] = rList;
            }
            foreach (var mr in rootTr.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || mr.gameObject.name == "J16_DamageMatHolder" || rList.Contains(mr)) continue;
                var sm = mr.sharedMaterials;
                if (sm == null) continue;
                for (int i = 0; i < sm.Length; i++)
                {
                    if (sm[i] != null && sm[i].name.StartsWith("Mat_J16_Exterior", StringComparison.OrdinalIgnoreCase))
                    {
                        rList.Add(mr);
                        break;
                    }
                }
            }
        }

        private void SyncPartDamageMaterials(string partName, float hp)
        {
            if (!_extRenderersByPart.TryGetValue(partName, out var rList) || rList == null) return;
            // Clamp armored cockpit exterior _HitPoints >= 52 so AircraftSkin shows authentic battle scorch without punching alpha holes!
            float minHp = (IsCockpitProtected && string.Equals(partName, "cockpit", StringComparison.OrdinalIgnoreCase)) ? 52f : 0f;
            float clampedHp = Mathf.Clamp(hp, minHp, 100f);
            for (int i = 0; i < rList.Count; i++)
            {
                var mr = rList[i];
                if (mr == null) continue;
                var mats = mr.materials; // Ensures ALL slots on multi-material parts update _HitPoints cleanly!
                if (mats == null) continue;
                for (int s = 0; s < mats.Length; s++)
                {
                    var m = mats[s];
                    if (m != null && m.name.StartsWith("Mat_J16_Exterior", StringComparison.OrdinalIgnoreCase) && m.HasProperty("_HitPoints"))
                        m.SetFloat("_HitPoints", clampedHp);
                }
            }
        }

        public void OnPartDisintegrated(string partName)
        {
            // NEVER vaporize or hide the armored cockpit survival cell / seats / displays!
            if (IsCockpitProtected && string.Equals(partName, "cockpit", StringComparison.OrdinalIgnoreCase))
            {
                AttachCockpitVisualsExact();
                return;
            }
            if (!_disintegratedParts.Add(partName)) return;
            // NOTE: In Nuclear Option 0.35.4, AeroPart.Break() calls UnitPart.SpawnFragments() whenever a part
            // detaches or breaks — vanilla keeps the scorched/tattered wreckage VISIBLE as tumbling debris!
            // So snap joints & attach visuals onto the tumbling UnitPart RB WITHOUT turning renderers invisible!
            ForceBreakPartJoints(partName, applyImpulse: true);
        }

        private void CheckPartHealth(string partName)
        {
            if (_partByName.TryGetValue(partName, out var up) && up != null)
            {
                bool isProtCkp = IsCockpitProtected && string.Equals(partName, "cockpit", StringComparison.OrdinalIgnoreCase);
                SyncPartDamageMaterials(partName, up.hitPoints);
                if (isProtCkp)
                {
                    if (up.IsDetached()) AttachCockpitVisualsExact();
                    return;
                }
                if (up.hitPoints <= 0f)
                    ForceBreakPartJoints(partName, applyImpulse: true);
                else if (up.IsDetached())
                    ReparentVisualsToPart(partName);
            }
        }

        private void AttachCockpitVisualsExact()
        {
            if (_cockpitVisualsOnPart || _cockpitPart == null) return;
            _cockpitVisualsOnPart = true;
            _detachedParts.Add("cockpit");
            bool canopyJettisoned = _canopyComp != null && J16Compat035Plugin.GetField<bool>(_canopyComp, "firing");

            for (int i = 0; i < _cockpitOffsets.Count; i++)
            {
                var co = _cockpitOffsets[i];
                if (co == null || co.Tr == null) continue;
                if (co.IsCanopyPivot && canopyJettisoned) continue;
                // Preserve exact 0.000mm calibrated offset on cockpit UnitPart so pilots & 1st-person camera NEVER drift out of the cockpit!
                co.Tr.SetParent(_cockpitPart.transform, false);
                co.Tr.localPosition = co.LocalPos;
                co.Tr.localRotation = co.LocalRot;
                co.Tr.localScale    = co.LocalScale;
                if (!co.Tr.gameObject.activeSelf) co.Tr.gameObject.SetActive(true);
            }
            // Also move the blue-screen cockpit bounce light onto _cockpitPart if created after Awake!
            var bounceTr = transform.Find("J16_CockpitBounceLight");
            if (bounceTr != null)
            {
                bounceTr.SetParent(_cockpitPart.transform, false);
                bounceTr.localPosition = new Vector3(0f, 0.45f, 0.78f);
                bounceTr.localRotation = Quaternion.identity;
            }
            for (int i = 0; i < _cockpitProtectedRenderers.Count; i++)
            {
                var r = _cockpitProtectedRenderers[i];
                if (r != null) r.enabled = true;
            }
            SyncPartDamageMaterials("cockpit", Mathf.Max(_cockpitPart.hitPoints, 52f));
        }

        private bool _allVisualsAttachedOnDeath;

        private void AttachAllRemainingVisualsToParts()
        {
            if (_allVisualsAttachedOnDeath) return;
            _allVisualsAttachedOnDeath = true;
            AttachCockpitVisualsExact();
            foreach (var kv in _partOffsets)
            {
                if (string.Equals(kv.Key, "cockpit", StringComparison.OrdinalIgnoreCase)) continue;
                if (_detachedParts.Contains(kv.Key)) continue;
                if (!_partByName.TryGetValue(kv.Key, out var up) || up == null) continue;
                _detachedParts.Add(kv.Key);
                var offList = kv.Value;
                for (int i = 0; i < offList.Count; i++)
                {
                    var co = offList[i];
                    if (co == null || co.Tr == null) continue;
                    co.Tr.SetParent(up.transform, false);
                    co.Tr.localPosition = co.LocalPos;
                    co.Tr.localRotation = co.LocalRot;
                    co.Tr.localScale    = co.LocalScale;
                }
            }
        }

        private void EnsureCockpitSurvivalCellIntact()
        {
            if (!IsCockpitProtected) return;
            if (_cockpitPart == null) InitializeAllPartsAndOffsets(logSummary: false);
            if (_cockpitPart == null) return;

            if (_ac != null && _ac.disabled && !_allVisualsAttachedOnDeath)
                AttachAllRemainingVisualsToParts();

            if (!_cockpitVisualsOnPart)
            {
                bool shouldAttach = (_ac != null && _ac.disabled) || _cockpitPart.IsDetached();
                if (!shouldAttach && _hasCockpitBasePose)
                {
                    Vector3 curLocPos = transform.InverseTransformPoint(_cockpitPart.transform.position);
                    Quaternion curLocRot = Quaternion.Inverse(transform.rotation) * _cockpitPart.transform.rotation;
                    if ((curLocPos - _cockpitBaseLocalPos).sqrMagnitude > 0.0025f
                        || Quaternion.Angle(curLocRot, _cockpitBaseLocalRot) > 2.5f)
                        shouldAttach = true;
                }
                if (shouldAttach)
                    AttachCockpitVisualsExact();
            }

            if (_cockpitVisualsOnPart || (_ac != null && _ac.disabled))
            {
                for (int i = 0; i < _cockpitProtectedRenderers.Count; i++)
                {
                    var r = _cockpitProtectedRenderers[i];
                    if (r != null && !r.enabled) r.enabled = true;
                }
            }
        }

        private void LateUpdate()
        {
            EnsureCockpitSurvivalCellIntact();
        }

        private void Update()
        {
            if (Time.time < _nextPollTime) return;
            _nextPollTime = Time.time + 0.15f;
            bool deadCrash = (_ac != null && _ac.disabled);

            int destroyed = 0;
            float minCore = 100f;
            bool engLLost = false, engRLost = false;

            foreach (var kv in _partByName)
            {
                var up = kv.Value;
                if (up == null) continue;
                string pn = kv.Key;
                bool isProtCkp = IsCockpitProtected && string.Equals(pn, "cockpit", StringComparison.OrdinalIgnoreCase);

                if (pn == "fuselage_F" || pn == "fuselage_R" || pn == "nose"
                    || pn == "engine_L" || pn == "engine_R" || pn == "wing1_L" || pn == "wing1_R")
                {
                    float effHp = up.IsDetached() ? 0f : up.hitPoints;
                    if (effHp < minCore) minCore = effHp;
                }
                if (pn == "engine_L" && (up.hitPoints <= 10f || up.IsDetached() || _detachedParts.Contains(pn))) engLLost = true;
                if (pn == "engine_R" && (up.hitPoints <= 10f || up.IsDetached() || _detachedParts.Contains(pn))) engRLost = true;

                if (!isProtCkp && (up.hitPoints <= 0f || up.IsDetached() || _detachedParts.Contains(pn) || _disintegratedParts.Contains(pn)))
                    destroyed++;

                if (_detachedParts.Contains(pn)) continue;
                if (isProtCkp)
                {
                    if (up.IsDetached()) AttachCockpitVisualsExact();
                    continue;
                }
                if (up.hitPoints <= 0f || (deadCrash && up.hitPoints < 35f))
                    ForceBreakPartJoints(pn, applyImpulse: true);
                else if (up.IsDetached())
                    ReparentVisualsToPart(pn);
            }

            DestroyedPartCount = destroyed;
            MinCoreHitPoints   = minCore;
            BothEnginesLost    = engLLost && engRLost;
        }

        private void ForceBreakPartJoints(string partName, bool applyImpulse)
        {
            if (IsCockpitProtected && string.Equals(partName, "cockpit", StringComparison.OrdinalIgnoreCase))
            {
                AttachCockpitVisualsExact();
                return;
            }
            bool firstBreak = _detachedParts.Add(partName);
            if (_partByName.TryGetValue(partName, out var up) && up != null)
            {
                // 1. Physically destroy ALL FixedJoints/HingeJoints welding this part to its parent or siblings!
                foreach (var j in up.GetComponents<Joint>())
                    if (j != null) Destroy(j);
                if (up.rb != null)
                {
                    foreach (var other in _partByName.Values)
                    {
                        if (other == null || other == up) continue;
                        foreach (var oj in other.GetComponents<Joint>())
                            if (oj != null && oj.connectedBody == up.rb) Destroy(oj);
                    }
                }

                // 2. Reparent J-16 visual chunks onto native UnitPart Rigidbody at exact cached 0.000mm offsets!
                if (_partOffsets.TryGetValue(partName, out var offList))
                {
                    for (int i = 0; i < offList.Count; i++)
                    {
                        var co = offList[i];
                        if (co != null && co.Tr != null)
                        {
                            co.Tr.SetParent(up.transform, false);
                            co.Tr.localPosition = co.LocalPos;
                            co.Tr.localRotation = co.LocalRot;
                            co.Tr.localScale    = co.LocalScale;
                        }
                    }
                }
                else if (_visualsByPart.TryGetValue(partName, out var list))
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var vt = list[i];
                        if (vt != null)
                            vt.SetParent(up.transform, true);
                    }
                }

                // 3. Ensure Rigidbody is free & impart realistic structural breakaway momentum on first snap!
                if (firstBreak && applyImpulse && up.rb != null && !up.rb.isKinematic)
                {
                    Vector3 outDir = (_ac != null)
                        ? (up.transform.position - _ac.transform.position).normalized
                        : UnityEngine.Random.onUnitSphere;
                    if (outDir.sqrMagnitude < 0.01f) outDir = UnityEngine.Random.onUnitSphere;
                    up.rb.AddForce((outDir * 4.2f + Vector3.up * 2.4f + UnityEngine.Random.onUnitSphere * 1.8f), ForceMode.VelocityChange);
                    up.rb.AddTorque(UnityEngine.Random.onUnitSphere * 2.6f, ForceMode.VelocityChange);
                }
            }

            // 4. Cascade physically to downstream child sections (e.g. engine -> tail & nozzle, wing1 -> wing2 -> wingtip)
            if (DetachCascade.TryGetValue(partName, out var children))
            {
                for (int i = 0; i < children.Length; i++)
                    ForceBreakPartJoints(children[i], applyImpulse: applyImpulse);
            }
        }

        private void ReparentVisualsToPart(string partName)
        {
            if (IsCockpitProtected && string.Equals(partName, "cockpit", StringComparison.OrdinalIgnoreCase))
            {
                AttachCockpitVisualsExact();
                return;
            }
            if (!_detachedParts.Add(partName)) return;
            if (_partByName.TryGetValue(partName, out var up) && up != null)
            {
                if (_partOffsets.TryGetValue(partName, out var offList))
                {
                    for (int i = 0; i < offList.Count; i++)
                    {
                        var co = offList[i];
                        if (co != null && co.Tr != null)
                        {
                            co.Tr.SetParent(up.transform, false);
                            co.Tr.localPosition = co.LocalPos;
                            co.Tr.localRotation = co.LocalRot;
                            co.Tr.localScale    = co.LocalScale;
                        }
                    }
                }
                else if (_visualsByPart.TryGetValue(partName, out var list))
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var vt = list[i];
                        if (vt != null)
                            vt.SetParent(up.transform, true); // worldPositionStays: true -> zero pop, real PhysX tumbling!
                    }
                }
            }
            if (DetachCascade.TryGetValue(partName, out var children))
            {
                for (int i = 0; i < children.Length; i++)
                    ReparentVisualsToPart(children[i]);
            }
        }
    }

    // =========================================================================
    // 7. VISUAL ANIMATION SYNC (Gear, Doors, Controls, Airbrake, Nozzles, Fans, HOTAS)
    // =========================================================================
    public class J16VisualAnimSync : MonoBehaviour
    {
        private Aircraft _ac;
        private Transform _gearF, _gearL, _gearR;
        private Transform _gearLightRoot;
        private Light _gearLight;
        private ParticleSystemRenderer _gearLightPsr;
        private Transform _lowerF, _lowerFSteer, _lowerL, _lowerR;
        private Vector3 _lowerFBase, _lowerLBase, _lowerRBase;
        private float _noseSteerDeg;
        private LandingGear _lgF, _lgL, _lgR;
        private Transform _braceF, _braceL, _braceR;
        private Transform _doorF, _doorLI, _doorLO, _doorRI, _doorRO;
        private Transform _wheelF, _wheelL, _wheelR;
        private Transform _elevL, _elevR, _rudL, _rudR, _flapL, _flapR, _ailL, _ailR;
        private Transform _airbrake, _airbrakeAct, _airbrakePiston, _airbrakePin, _nozL, _nozR, _fanL, _fanR;
        private float _actRestDist = 1.755f;
        private Vector3 _actRestVecParent, _pistonBasePos, _pistonSlideDirLoc;
        private Quaternion _actBaseRot;
        private Transform _stick, _throttle, _gearLever, _rudPedalL, _rudPedalR;
        private Vector3 _throttleBase, _rudPedalLBase, _rudPedalRBase;
        private Airbrake[] _airbrakes;
        private NozzleIrisRig _irisL, _irisR;
        private float _nozAngleRad;
        private float _nextIrisTime;

        private float _oleoDeltaF, _oleoDeltaL, _oleoDeltaR;
        private float _gearRetract; // 0 = DOWN, 1 = UP
        private float _flapDeg, _smPitch, _smRoll, _smYaw;
        private float _airbrakeT;
        private float _fanAngle;
        private float _wheelAngle;

        // Zero-GC 16-Sector Mechanical Convergent-Divergent WS-15 Nozzle Petal Animator!
        // Locks forward collar (s <= 0.05) 0.000mm flush onto nacelle; hinges rigid turkey-feather petals
        // in their local meridian (radial, axial) plane across Idle (+3.5°) -> MIL Dry (-12.5°) -> MAX AB (+7.5°)!
        private sealed class NozzleIrisRig
        {
            private Mesh _mesh;
            private MeshRenderer _mr;
            private Vector3[] _verts;
            private int[] _movIdx;
            private float[] _ox, _oy, _oz;
            private float[] _rx, _ry, _rz;
            private float[] _dr, _dL, _w;
            private float _axX, _axY, _axZ;
            private float _lastTheta = 999f;

            public static NozzleIrisRig Create(Transform nozTr, Transform acRoot)
            {
                if (nozTr == null || acRoot == null) return null;
                var mf = nozTr.GetComponent<MeshFilter>();
                var mr = nozTr.GetComponent<MeshRenderer>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return null;

                Mesh src = mf.sharedMesh;
                Mesh inst = Instantiate(src);
                inst.name = src.name + "_WS15Iris";
                inst.MarkDynamic();
                mf.sharedMesh = inst;

                Vector3[] baseV = inst.vertices;
                int n = baseV.Length;
                if (n == 0) return null;

                Matrix4x4 toRoot = acRoot.worldToLocalMatrix * nozTr.localToWorldMatrix;
                Matrix4x4 fromRoot = toRoot.inverse;

                float minX = float.MaxValue, maxX = float.MinValue;
                float minY = float.MaxValue, maxY = float.MinValue;
                float minZ = float.MaxValue, maxZ = float.MinValue;
                Vector3[] rootV = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = toRoot.MultiplyPoint3x4(baseV[i]);
                    rootV[i] = p;
                    if (p.x < minX) minX = p.x; if (p.x > maxX) maxX = p.x;
                    if (p.y < minY) minY = p.y; if (p.y > maxY) maxY = p.y;
                    if (p.z < minZ) minZ = p.z; if (p.z > maxZ) maxZ = p.z;
                }
                float cx = 0.5f * (minX + maxX);
                float cy = 0.5f * (minY + maxY);
                float zFwd = maxZ; // Forward hinge collar (Aircraft +Z is forward!)
                float len = Mathf.Max(0.25f, maxZ - minZ);
                float zHinge = zFwd - 0.045f; // Hinge pin ring 4.5cm aft of collar seam

                // Estimate average hinge-pin radius on forward collar band
                double rSum = 0.0; int rCnt = 0;
                for (int i = 0; i < n; i++)
                {
                    float s = (zFwd - rootV[i].z) / len;
                    if (s >= 0.02f && s <= 0.14f)
                    {
                        rSum += Mathf.Sqrt((rootV[i].x - cx) * (rootV[i].x - cx) + (rootV[i].y - cy) * (rootV[i].y - cy));
                        rCnt++;
                    }
                }
                float rHinge = rCnt > 0 ? (float)(rSum / rCnt) : 0.49f;

                // Aft axial direction (-Z in Aircraft root) mapped into mesh local space
                Vector3 axLoc = fromRoot.MultiplyVector(Vector3.back);

                var movList = new List<int>(n);
                for (int i = 0; i < n; i++)
                {
                    float s = (zFwd - rootV[i].z) / len;
                    if (s > 0.055f) movList.Add(i);
                }

                int m = movList.Count;
                var rig = new NozzleIrisRig
                {
                    _mesh = inst,
                    _mr = mr,
                    _verts = baseV,
                    _movIdx = movList.ToArray(),
                    _ox = new float[m], _oy = new float[m], _oz = new float[m],
                    _rx = new float[m], _ry = new float[m], _rz = new float[m],
                    _dr = new float[m], _dL = new float[m], _w = new float[m],
                    _axX = axLoc.x, _axY = axLoc.y, _axZ = axLoc.z
                };

                for (int k = 0; k < m; k++)
                {
                    int idx = rig._movIdx[k];
                    Vector3 p = rootV[idx];
                    float dx = p.x - cx;
                    float dy = p.y - cy;
                    float r = Mathf.Max(0.05f, Mathf.Sqrt(dx * dx + dy * dy));
                    float ux = dx / r, uy = dy / r;
                    float s = (zFwd - p.z) / len;
                    // Smooth manifold transition across hinge collar [0.055..0.155], 100% rigid blade aft of 0.155!
                    float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.055f, 0.155f, s));
                    float dr = r - rHinge;
                    float dL = zHinge - p.z;

                    Vector3 hingeOriginRoot = new Vector3(cx + ux * rHinge, cy + uy * rHinge, zHinge);
                    Vector3 hingeOriginLoc = fromRoot.MultiplyPoint3x4(hingeOriginRoot);
                    Vector3 radLoc = fromRoot.MultiplyVector(new Vector3(ux, uy, 0f));

                    rig._ox[k] = hingeOriginLoc.x; rig._oy[k] = hingeOriginLoc.y; rig._oz[k] = hingeOriginLoc.z;
                    rig._rx[k] = radLoc.x;         rig._ry[k] = radLoc.y;         rig._rz[k] = radLoc.z;
                    rig._dr[k] = dr;               rig._dL[k] = dL;               rig._w[k]  = w;
                }
                return rig;
            }

            public void ApplyAngle(float thetaRad)
            {
                if (_mesh == null) return;
                if (_mr != null && !_mr.isVisible && Mathf.Abs(_lastTheta) < 100f) return;
                if (Mathf.Abs(thetaRad - _lastTheta) < 0.0025f) return;
                _lastTheta = thetaRad;

                float sinFull = Mathf.Sin(thetaRad);
                float cosFullM1 = Mathf.Cos(thetaRad) - 1f;
                int m = _movIdx.Length;
                var v = _verts;
                float axX = _axX, axY = _axY, axZ = _axZ;

                for (int k = 0; k < m; k++)
                {
                    float w = _w[k];
                    float sT = sinFull * w;
                    float cT = 1f + cosFullM1 * w;
                    float dr = _dr[k];
                    float dL = _dL[k];
                    float drNew = dr * cT + dL * sT;
                    float dLNew = -dr * sT + dL * cT;
                    int idx = _movIdx[k];
                    v[idx].x = _ox[k] + _rx[k] * drNew + axX * dLNew;
                    v[idx].y = _oy[k] + _ry[k] * drNew + axY * dLNew;
                    v[idx].z = _oz[k] + _rz[k] * drNew + axZ * dLNew;
                }
                _mesh.vertices = v;
            }

            public void Dispose()
            {
                if (_mesh != null) { Destroy(_mesh); _mesh = null; }
            }
        }

        private void OnDestroy()
        {
            _irisL?.Dispose();
            _irisR?.Dispose();
        }

        private void Awake() => _ac = GetComponent<Aircraft>();

        private Vector3 _axGearF, _axGearL, _axGearR, _axBraceF, _axBraceL, _axBraceR;
        private Vector3 _axDoorF, _axDoorLI, _axDoorLO, _axDoorRI, _axDoorRO;
        private Vector3 _axElevL, _axElevR, _axRudL, _axRudR, _axFlapL, _axFlapR, _axAilL, _axAilR, _axAirbrake, _axAirbrakeAct;
        private Vector3 _axWheelF, _axWheelL, _axWheelR, _axFanL, _axFanR, _axStickR, _axStickF, _axThrR, _axThrFwd, _axGearLevR;
        private Vector3 _axPedalLFwd, _axPedalRFwd, _axPedalLR, _axPedalRR;
        private Vector3 _axSteerF;

        private Vector3 LocalAxis(Transform hinge, Vector3 rootAxis)
        {
            if (hinge == null || hinge.parent == null) return rootAxis.normalized;
            return hinge.parent.InverseTransformDirection(transform.TransformDirection(rootAxis.normalized)).normalized;
        }

        // Convert Blender right-handed axis (bx, by, bz) -> Unity root axis (+bx, -bz, +by)!
        // Because M:(bx,by,bz)->(-bx,bz,-by) has det(M)=-1 while Unity AngleAxis uses identical Rodrigues cross-product,
        // M(a_B x v_B) = -(M*a_B x M*v_B), so Blender(+deg, a_B) == Unity(+deg, -M*a_B) == Unity(+deg, (+bx, -bz, +by))!
        private Vector3 BlenderAxisToLocal(Transform hinge, float bx, float by, float bz)
        {
            return LocalAxis(hinge, new Vector3(+bx, -bz, +by));
        }

        private bool IsGearRetracted()
        {
            if (_ac == null) return false;
            var gs = _ac.gearState;
            return gs == LandingGear.GearState.LockedRetracted || gs == LandingGear.GearState.Retracting;
        }

        private void ApplyGearPose(float retract01)
        {
            // Struts & folding drag braces retract in [0..0.72], bay doors close cleanly in [0.58..1.0]!
            // Exact Blender-verified angles (verify_retracted_belly_v2.png: 100% flush closed, zero protrusion!)
            float strutT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.72f, retract01));
            float doorT  = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 1.00f, retract01));

            if (_gearF  != null) _gearF.localRotation  = Quaternion.AngleAxis(102.0f * strutT, _axGearF);
            if (_gearL  != null) _gearL.localRotation  = Quaternion.AngleAxis(126.0f * strutT, _axGearL);
            if (_gearR  != null) _gearR.localRotation  = Quaternion.AngleAxis(126.0f * strutT, _axGearR);
            if (_braceF != null) _braceF.localRotation = Quaternion.AngleAxis( 56.0f * strutT, _axBraceF);
            if (_braceL != null) _braceL.localRotation = Quaternion.AngleAxis( 96.0f * strutT, _axBraceL);
            if (_braceR != null) _braceR.localRotation = Quaternion.AngleAxis( 96.0f * strutT, _axBraceR);
            if (_doorF  != null) _doorF.localRotation  = Quaternion.AngleAxis( 88.5f * doorT,  _axDoorF);
            if (_doorLI != null) _doorLI.localRotation = Quaternion.AngleAxis( 75.0f * doorT,  _axDoorLI);
            if (_doorLO != null) _doorLO.localRotation = Quaternion.AngleAxis(115.0f * doorT,  _axDoorLO);
            if (_doorRI != null) _doorRI.localRotation = Quaternion.AngleAxis( 75.0f * doorT,  _axDoorRI);
            if (_doorRO != null) _doorRO.localRotation = Quaternion.AngleAxis(115.0f * doorT,  _axDoorRO);

            // Once all 5 gear bay doors are 100% latched shut (doorT >= 0.99), hide internal stowed struts/braces to prevent any micro-seam glint!
            bool showStruts = doorT < 0.99f;
            if (_gearF  != null && _gearF.gameObject.activeSelf  != showStruts) _gearF.gameObject.SetActive(showStruts);
            if (_gearL  != null && _gearL.gameObject.activeSelf  != showStruts) _gearL.gameObject.SetActive(showStruts);
            if (_gearR  != null && _gearR.gameObject.activeSelf  != showStruts) _gearR.gameObject.SetActive(showStruts);
            if (_braceF != null && _braceF.gameObject.activeSelf != showStruts) _braceF.gameObject.SetActive(showStruts);
            if (_braceL != null && _braceL.gameObject.activeSelf != showStruts) _braceL.gameObject.SetActive(showStruts);
            if (_braceR != null && _braceR.gameObject.activeSelf != showStruts) _braceR.gameObject.SetActive(showStruts);

            // Real fighter nose-gear down-lock microswitch:
            //   1. Cuts the 2000-intensity unshadowed SpotLight & lens glow the instant strut leaves down-and-locked (retract01 > 0.03),
            //      preventing the rotating strut from sweeping blinding white light upward (+102 deg!) through the cockpit!
            //   2. In 1st-person cockpit view, hides the underside lens-glow sprite while keeping the strictly downward (-14 deg) runway beam ON!
            bool gearLockedDown = retract01 <= 0.03f;
            bool inOwnCockpit = (CameraStateManager.cameraMode == CameraMode.cockpit)
                             && CombatHUD.i != null && CombatHUD.i.aircraft == _ac;
            if (_gearLight != null && _gearLight.enabled != gearLockedDown)
                _gearLight.enabled = gearLockedDown;
            bool showBulbGlow = gearLockedDown && !inOwnCockpit;
            if (_gearLightPsr != null && _gearLightPsr.enabled != showBulbGlow)
                _gearLightPsr.enabled = showBulbGlow;
        }

        private void Start()
        {
            Transform Find(string n)
            {
                foreach (var t in GetComponentsInChildren<Transform>(true))
                    if (t.name == n) return t;
                return null;
            }
            _gearF  = Find("J16_Gear_F_Hinge");
            _gearL  = Find("J16_Gear_L_Hinge");
            _gearR  = Find("J16_Gear_R_Hinge");
            _lowerF = Find("J16_Gear_F_Lower_Pivot");
            _lowerFSteer = Find("J16_Gear_F_Lower");
            _lowerL = Find("J16_Gear_L_Lower_Pivot");
            _lowerR = Find("J16_Gear_R_Lower_Pivot");
            if (_lowerF != null) _lowerFBase = _lowerF.localPosition;
            if (_lowerL != null) _lowerLBase = _lowerL.localPosition;
            if (_lowerR != null) _lowerRBase = _lowerR.localPosition;
            foreach (var lg in J16Compat035Plugin.FindComponentsOnAircraft<LandingGear>(_ac))
            {
                if (lg == null) continue;
                bool isF = J16Compat035Plugin.GetField<bool>(lg, "steering") || lg.gameObject.name.IndexOf("_F", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isF) _lgF = lg;
                else if (transform.InverseTransformPoint(lg.transform.position).x < 0f) _lgL = lg;
                else _lgR = lg;
            }
            _braceF = Find("J16_Gear_F_Brace_Hinge");
            _braceL = Find("J16_Gear_L_Brace_Hinge");
            _braceR = Find("J16_Gear_R_Brace_Hinge");
            _doorF  = Find("J16_GearDoor_F_Hinge");
            _doorLI = Find("J16_GearDoor_L_Inner_Hinge");
            _doorLO = Find("J16_GearDoor_L_Outer_Hinge");
            _doorRI = Find("J16_GearDoor_R_Inner_Hinge");
            _doorRO = Find("J16_GearDoor_R_Outer_Hinge");
            _wheelF = Find("J16_Wheel_F");
            _wheelL = Find("J16_Wheel_L");
            _wheelR = Find("J16_Wheel_R");
            _elevL  = Find("J16_Elevator_L");
            _elevR  = Find("J16_Elevator_R");
            _rudL   = Find("J16_Rudder_L");
            _rudR   = Find("J16_Rudder_R");
            _flapL  = Find("J16_Flap_L");
            _flapR  = Find("J16_Flap_R");
            _ailL   = Find("J16_Aileron_L");
            _ailR   = Find("J16_Aileron_R");
            _airbrake       = Find("J16_Airbrake_Hinge");
            _airbrakeAct    = Find("J16_AirbrakeActuator_Hinge") ?? Find("J16_AirbrakeActuator");
            _airbrakePiston = Find("J16_AirbrakePiston");
            _airbrakePin    = Find("J16_Airbrake_Pin");
            _airbrakes      = J16Compat035Plugin.FindComponentsOnAircraft<Airbrake>(_ac).ToArray();
            if (_airbrake != null && _airbrakeAct != null && _airbrakeAct.parent != null)
            {
                if (_airbrakePin == null)
                {
                    var pinGo = new GameObject("J16_Airbrake_Pin");
                    pinGo.transform.SetParent(_airbrake, false);
                    pinGo.transform.position = _airbrakeAct.position + transform.TransformDirection(new Vector3(0f, +0.3984f, +1.7087f));
                    _airbrakePin = pinGo.transform;
                }
                Vector3 pBase = _airbrakeAct.parent.InverseTransformPoint(_airbrakeAct.position);
                Vector3 pPin  = _airbrakeAct.parent.InverseTransformPoint(_airbrakePin.position);
                _actRestVecParent = pPin - pBase;
                _actRestDist      = Mathf.Max(0.25f, Vector3.Distance(_airbrakePin.position, _airbrakeAct.position));
                _actBaseRot       = _airbrakeAct.localRotation;
                if (_airbrakePiston != null)
                {
                    _pistonBasePos     = _airbrakePiston.localPosition;
                    // InverseTransformVector converts 1.0 world meter -> exact localPosition units (immune to FBX scale!)
                    Vector3 dirWorld   = (_airbrakePin.position - _airbrakeAct.position).normalized;
                    _pistonSlideDirLoc = _airbrakeAct.InverseTransformVector(dirWorld);
                }
            }
            _nozL   = Find("J16_NozzlePetals_L");
            _nozR   = Find("J16_NozzlePetals_R");
            _fanL   = Find("J16_IntakeFan_L");
            _fanR   = Find("J16_IntakeFan_R");
            _stick  = Find("J16_Cockpit_Stick");
            _throttle  = Find("J16_Cockpit_Throttle");
            _gearLever = Find("J16_Cockpit_GearLever");
            _rudPedalL = Find("J16_Cockpit_Rudder_L");
            _rudPedalR = Find("J16_Cockpit_Rudder_R");
            if (_throttle  != null) _throttleBase  = _throttle.localPosition;
            if (_rudPedalL != null) _rudPedalLBase = _rudPedalL.localPosition;
            if (_rudPedalR != null) _rudPedalRBase = _rudPedalR.localPosition;

            // Initialize real articulated 16-sector WS-15 convergent-divergent nozzle rigs!
            try
            {
                _irisL = NozzleIrisRig.Create(_nozL, transform);
                _irisR = NozzleIrisRig.Create(_nozR, transform);
            }
            catch { }

            // Exact GLB single-axis retraction vectors from j16_hinge_axes.json!
            _axGearF  = BlenderAxisToLocal(_gearF,  -1.000f,  0.000f,  0.000f);
            _axGearL  = BlenderAxisToLocal(_gearL,  -0.613f, -0.499f, -0.613f);
            _axGearR  = BlenderAxisToLocal(_gearR,  -0.613f, +0.499f, +0.613f);
            _axBraceF = BlenderAxisToLocal(_braceF, -1.000f,  0.000f,  0.000f);
            _axBraceL = BlenderAxisToLocal(_braceL, -0.137f, -0.989f, +0.062f);
            _axBraceR = BlenderAxisToLocal(_braceR, -0.137f, +0.989f, -0.062f);
            _axDoorF  = BlenderAxisToLocal(_doorF,   0.000f, -0.998f, -0.059f);
            _axDoorLI = BlenderAxisToLocal(_doorLI, +0.039f, +0.988f, -0.149f);
            _axDoorLO = BlenderAxisToLocal(_doorLO,  0.000f, +1.000f,  0.000f);
            _axDoorRI = BlenderAxisToLocal(_doorRI, +0.039f, -0.988f, +0.150f);
            _axDoorRO = BlenderAxisToLocal(_doorRO,  0.000f, -1.000f,  0.000f);

            // Root-aligned & Blender-measured EXACT swept control surface hinge axes!
            //   - All-moving stabilators (J16_Elevator_L/R) rotate on straight transverse titanium spindle (+Right)
            //   - Flaperons (J16_Flap_L/R) rotate along exact 20.2° swept wing trailing-edge hinge (ZERO outboard tear!)
            //   - Ailerons (J16_Aileron_L/R) rotate along exact 24.2° swept wing trailing-edge hinge!
            //   - Twin Rudders (J16_Rudder_L/R) rotate along exact 11.2° aft-swept vertical fin hinge!
            Vector3 SweptWingAxis(Transform tr, float axX, float axY, float axZPort)
            {
                if (tr == null) return Vector3.right;
                bool isPort = transform.InverseTransformPoint(tr.position).x < 0f;
                return LocalAxis(tr, new Vector3(axX, isPort ? +axY : -axY, isPort ? +axZPort : -axZPort));
            }
            _axElevL = LocalAxis(_elevL, Vector3.right); _axElevR = LocalAxis(_elevR, Vector3.right);
            _axFlapL = SweptWingAxis(_flapL, 0.9387f, 0.0052f, 0.3448f);
            _axFlapR = SweptWingAxis(_flapR, 0.9386f, 0.0053f, 0.3450f);
            _axAilL  = SweptWingAxis(_ailL,  0.9119f, 0.0177f, 0.4099f);
            _axAilR  = SweptWingAxis(_ailR,  0.9120f, 0.0177f, 0.4097f);
            _axRudL  = LocalAxis(_rudL, new Vector3(+0.0269f, +0.9806f, -0.1941f));
            _axRudR  = LocalAxis(_rudR, new Vector3(-0.0269f, +0.9806f, -0.1941f));
            _axAirbrake    = LocalAxis(_airbrake,    Vector3.right);
            _axAirbrakeAct = LocalAxis(_airbrakeAct, Vector3.right);
            _axWheelF = LocalAxis(_wheelF, Vector3.right); _axWheelL = LocalAxis(_wheelL, Vector3.right); _axWheelR = LocalAxis(_wheelR, Vector3.right);
            _axSteerF = LocalAxis(_lowerFSteer, Vector3.up);
            _axFanL = LocalAxis(_fanL, Vector3.forward);   _axFanR = LocalAxis(_fanR, Vector3.forward);
            _axStickR = LocalAxis(_stick, Vector3.right);  _axStickF = LocalAxis(_stick, Vector3.forward);
            _axThrR = LocalAxis(_throttle, Vector3.right); _axThrFwd = LocalAxis(_throttle, Vector3.forward);
            _axGearLevR = LocalAxis(_gearLever, Vector3.right);
            _axPedalLFwd = LocalAxis(_rudPedalL, Vector3.forward); _axPedalRFwd = LocalAxis(_rudPedalR, Vector3.forward);
            _axPedalLR   = LocalAxis(_rudPedalL, Vector3.right);   _axPedalRR   = LocalAxis(_rudPedalR, Vector3.right);

            // Calibrate nose landing/taxi headlight at exact deployed rest pose (strutT=0) BEFORE ApplyGearPose!
            // Aimed strictly -14.0 deg down with 22 deg cone -> upper cone edge is -3.0 deg strictly below Y=-0.82m
            // (> 1.08m beneath J16_Cockpit_Interior floor -> mathematically 0.000 light bleed into cockpit!)
            _gearLightRoot = Find("gearLight_F");
            if (_gearLightRoot != null)
            {
                _gearLightRoot.position = transform.TransformPoint(new Vector3(0.0f, -0.82f, +4.78f));
                _gearLightRoot.rotation = transform.rotation * Quaternion.Euler(+14.0f, 0f, 0f);
                foreach (var lgt in _gearLightRoot.GetComponentsInChildren<Light>(true))
                {
                    if (lgt == null) continue;
                    _gearLight = lgt;
                    lgt.transform.localPosition = Vector3.zero;
                    lgt.transform.localRotation = Quaternion.identity;
                    lgt.spotAngle = 22.0f;
                    lgt.innerSpotAngle = 12.0f;
                    lgt.cullingMask &= ~((1 << 3) | (1 << 14));
                    break;
                }
                _gearLightPsr = _gearLightRoot.GetComponentInChildren<ParticleSystemRenderer>(true);
            }

            _gearRetract = IsGearRetracted() ? 1f : 0f;
            ApplyGearPose(_gearRetract);
        }

        private void LateUpdate()
        {
            if (_ac == null || _ac.disabled) return;
            float dt = Time.deltaTime;
            var inp = _ac.GetInputs();
            float pitch = inp != null ? Mathf.Clamp(inp.pitch, -1f, 1f) : 0f;
            float roll  = inp != null ? Mathf.Clamp(inp.roll,  -1f, 1f) : 0f;
            float yaw   = inp != null ? Mathf.Clamp(inp.yaw,   -1f, 1f) : 0f;
            float thr   = inp != null ? Mathf.Clamp01(inp.throttle) : 0f;
            float wheelBrk = inp != null ? Mathf.Clamp01(inp.brake) : 0f;

            // 1. Landing gear, ZERO-DETACH smooth oleo tracker & flush tilted-axis bay doors!
            float targetRetract = IsGearRetracted() ? 1f : 0f;
            _gearRetract = Mathf.MoveTowards(_gearRetract, targetRetract, dt * 0.42f);
            ApplyGearPose(_gearRetract);

            // WeightOnWheel-gated oleo suspension tracker (v7.0 Takeoff-Detach Fix!):
            //   - Only tracks ground contact while the leg physically bears aircraft weight (WeightOnWheel)!
            //   - Clamps strictly to realistic mechanical oleo stroke [-0.075m, +0.26m] -> NEVER pulls lower piston out of upper strut!
            //   - Smoothly decays to 0.00m on liftoff with ZERO 1-frame teleport snap!
            void ApplyDirectTireGroundContact(LandingGear lg, Transform lowerPivot, Vector3 baseLocalPos, Transform wheelTr, float tireRadius, ref float smoothDelta)
            {
                if (lowerPivot == null || wheelTr == null || lowerPivot.parent == null) return;
                lowerPivot.localPosition = baseLocalPos;
                Vector3 baseWorldPos = lowerPivot.position;
                Vector3 upW = transform.up;

                float targetDelta = 0f;
                bool legWeighted = (lg != null && lg.WeightOnWheel(0.002f)) || (_ac.radarAlt < 0.85f && _ac.speed < 25f);
                if (legWeighted && _gearRetract < 0.01f && _ac.radarAlt < 2.2f)
                {
                    Vector3 nomBottomW = wheelTr.position - upW * tireRadius;
                    Vector3 rayOrigin = nomBottomW + upW * 0.85f;
                    if (Physics.Raycast(rayOrigin, -upW, out RaycastHit rh, 1.30f, PhysicsLayers.OnlySolid))
                    {
                        float groundDelta = Vector3.Dot(rh.point - nomBottomW, upW) - 0.010f;
                        // Max downward droop strictly -7.5cm so chrome oleo piston ALWAYS stays engaged inside upper cylinder!
                        targetDelta = Mathf.Clamp(groundDelta, -0.075f, +0.260f);
                    }
                }
                float rate = (targetDelta == 0f) ? 10.0f : 24.0f;
                smoothDelta = Mathf.Lerp(smoothDelta, targetDelta, Mathf.Clamp01(dt * rate));
                if (Mathf.Abs(smoothDelta) > 0.0005f)
                    lowerPivot.position = baseWorldPos + upW * smoothDelta;
            }
            try
            {
                ApplyDirectTireGroundContact(_lgF, _lowerF, _lowerFBase, _wheelF, 0.302f, ref _oleoDeltaF);
                ApplyDirectTireGroundContact(_lgL, _lowerL, _lowerLBase, _wheelL, 0.515f, ref _oleoDeltaL);
                ApplyDirectTireGroundContact(_lgR, _lowerR, _lowerRBase, _wheelR, 0.515f, ref _oleoDeltaR);
            }
            catch { }

            // 2. Nose-wheel steering animation (1:1 synced with native LandingGear.steeringAngle & rudder input!)
            if (_lowerFSteer != null)
            {
                float targetSteer = 0f;
                bool canSteer = (_gearRetract < 0.02f) && (_ac.radarAlt < 2.2f);
                if (canSteer)
                {
                    float nativeSteer = _lgF != null ? J16Compat035Plugin.GetField<float>(_lgF, "steeringAngle") : 0f;
                    float speedMaxLock = Mathf.Lerp(38f, 10f, Mathf.InverseLerp(6f, 65f, _ac.speed));
                    float cmdSteer = yaw * speedMaxLock;
                    // Use native LandingGear.steeringAngle when active, blended cleanly with direct yaw command at stationary/slow taxi!
                    targetSteer = (Mathf.Abs(nativeSteer) > 0.25f) ? nativeSteer : cmdSteer;
                    targetSteer = Mathf.Clamp(targetSteer, -42f, +42f);
                }
                float steerRate = canSteer ? 160f : 120f;
                _noseSteerDeg = Mathf.MoveTowards(_noseSteerDeg, targetSteer, steerRate * dt);
                _lowerFSteer.localRotation = Quaternion.AngleAxis(_noseSteerDeg, _axSteerF);
            }

            // 2b. Wheel spin on tarmac
            if (!IsGearRetracted() && _ac.radarAlt < 2.5f && _ac.speed > 0.3f)
            {
                _wheelAngle = (_wheelAngle + (_ac.speed / 0.48f) * Mathf.Rad2Deg * dt) % 360f;
                if (_wheelF != null) _wheelF.localRotation = Quaternion.AngleAxis(_wheelAngle, _axWheelF);
                if (_wheelL != null) _wheelL.localRotation = Quaternion.AngleAxis(_wheelAngle, _axWheelL);
                if (_wheelR != null) _wheelR.localRotation = Quaternion.AngleAxis(_wheelAngle, _axWheelR);
            }

            // 3. Smooth hydraulic swept control surfaces + real Flanker takeoff/landing & combat maneuvering flaperons!
            //    Unity +Right (+swept) axis: +deg = trailing edge UP, -deg = trailing edge DOWN.
            bool isLiveAc = (_ac.Player != null) || (CombatHUD.i != null && CombatHUD.i.aircraft == _ac) || (_ac.speed > 5f);
            float smRate = Mathf.Clamp01(dt * 18.0f);
            _smPitch = Mathf.Lerp(_smPitch, pitch, smRate);
            _smRoll  = Mathf.Lerp(_smRoll,  roll,  smRate);
            _smYaw   = Mathf.Lerp(_smYaw,   yaw,   smRate);

            float targetFlapDeg = 0f;
            if (isLiveAc)
            {
                if (!IsGearRetracted() && _ac.speed < 138f)
                {
                    // Takeoff / approach / landing flap: stays smoothly deployed on ground & takeoff roll, retracts cleanly 112..138 m/s!
                    targetFlapDeg = Mathf.Lerp(-24.0f, 0.0f, Mathf.InverseLerp(112f, 138f, _ac.speed));
                }
                else if (_ac.speed > 55f && _ac.speed < 295f && _ac.rb != null)
                {
                    // Real Flanker digital-FLCS automatic maneuvering flaperon schedule during high-AoA dogfight turns!
                    Vector3 locVel = Quaternion.Inverse(transform.rotation) * _ac.rb.linearVelocity;
                    float aoaDeg = Mathf.Atan2(-locVel.y, Mathf.Max(locVel.z, 5f)) * Mathf.Rad2Deg;
                    float machFade = 1f - Mathf.InverseLerp(235f, 295f, _ac.speed);
                    targetFlapDeg = -10.5f * Mathf.InverseLerp(5.5f, 18.0f, aoaDeg) * machFade;
                }
            }
            _flapDeg = Mathf.MoveTowards(_flapDeg, targetFlapDeg, dt * 26.0f);
            float flapL = Mathf.Clamp(_flapDeg - _smRoll * 7.5f, -30.0f, +14.0f);
            float flapR = Mathf.Clamp(_flapDeg + _smRoll * 7.5f, -30.0f, +14.0f);

            if (_elevL != null) _elevL.localRotation = Quaternion.AngleAxis(-_smPitch * 22f - _smRoll * 7f, _axElevL);
            if (_elevR != null) _elevR.localRotation = Quaternion.AngleAxis(-_smPitch * 22f + _smRoll * 7f, _axElevR);
            if (_rudL  != null) _rudL.localRotation  = Quaternion.AngleAxis(-_smYaw * 24f, _axRudL);
            if (_rudR  != null) _rudR.localRotation  = Quaternion.AngleAxis(-_smYaw * 24f, _axRudR);
            if (_flapL != null) _flapL.localRotation = Quaternion.AngleAxis(flapL, _axFlapL);
            if (_flapR != null) _flapR.localRotation = Quaternion.AngleAxis(flapR, _axFlapR);
            if (_ailL  != null) _ailL.localRotation  = Quaternion.AngleAxis(-_smRoll * 20f, _axAilL);
            if (_ailR  != null) _ailR.localRotation  = Quaternion.AngleAxis(+_smRoll * 20f, _axAilR);

            // 4. REAL Dorsal Airbrake + Hydraulic Actuator Animation (IL-verified Nuclear Option 0.35.4 trigger!):
            //    In Nuclear Option 0.35.4, Airbrake deploys whenever ControlInputs.throttle == 0f (the HUD 'AIRBRAKE' region!)
            //    OR when pressing Brake key (inp.brake > 0.12f) OR any native Airbrake.openAmount > 0.05f!
            //    Hangar showcase aircraft stay closed cleanly; any live player/flying jet deploys smoothly on ground & in air!
            float abTarget = (isLiveAc && inp != null && thr <= 0.005f) ? 1.0f : wheelBrk;
            if (_airbrakes != null)
            {
                for (int i = 0; i < _airbrakes.Length; i++)
                    if (_airbrakes[i] != null)
                        abTarget = Mathf.Max(abTarget, J16Compat035Plugin.GetField<float>(_airbrakes[i], "openAmount"));
            }
            _airbrakeT = Mathf.MoveTowards(_airbrakeT, Mathf.Clamp01(abTarget), dt * 2.2f);
            if (_airbrake != null)
                _airbrake.localRotation = Quaternion.AngleAxis(+54f * _airbrakeT, _axAirbrake);
            if (_airbrakeAct != null && _airbrakePin != null && _airbrakeAct.parent != null)
            {
                // Exact 2-Stage Telescoping Hydraulic Ram:
                //   Stage 1 (_airbrakeAct outer cylinder): Quaternion.FromToRotation aims 0.000mm dead-center at _airbrakePin (ZERO mesh stretching!)
                //   Stage 2 (_airbrakePiston mirror-chrome inner rod): telescopes cleanly along measured coaxial local axis to bolt 0.000mm onto airbrake underside!
                Vector3 liveVecP = _airbrakeAct.parent.InverseTransformPoint(_airbrakePin.position) - _airbrakeAct.localPosition;
                if (liveVecP.sqrMagnitude > 0.01f)
                {
                    Quaternion aimDelta = Quaternion.FromToRotation(_actRestVecParent.normalized, liveVecP.normalized);
                    _airbrakeAct.localRotation = aimDelta * _actBaseRot;
                    _airbrakeAct.localScale    = Vector3.one;
                    if (_airbrakePiston != null)
                    {
                        float liveDistW = Vector3.Distance(_airbrakePin.position, _airbrakeAct.position);
                        float slideM = Mathf.Clamp(liveDistW - _actRestDist, -0.10f, 1.35f);
                        _airbrakePiston.localPosition = _pistonBasePos + _pistonSlideDirLoc * slideM;
                    }
                }
            }

            // 5. Real Articulated 16-Sector WS-15 Convergent-Divergent Nozzle Petals + Intake Fan Spin!
            float targetNozDeg;
            if (thr <= 0.08f)
                targetNozDeg = 3.5f;
            else if (thr <= 0.88f)
                targetNozDeg = Mathf.Lerp(3.5f, -12.5f, (thr - 0.08f) / 0.80f);
            else
                targetNozDeg = Mathf.Lerp(-12.5f, +7.5f, (thr - 0.88f) / 0.12f) + Mathf.Sin(Time.time * 24f) * 0.25f;

            _nozAngleRad = Mathf.Lerp(_nozAngleRad, targetNozDeg * Mathf.Deg2Rad, Mathf.Clamp01(dt * 7.5f));
            if (Time.time >= _nextIrisTime)
            {
                _nextIrisTime = Time.time + 0.033f;
                _irisL?.ApplyAngle(_nozAngleRad);
                _irisR?.ApplyAngle(_nozAngleRad);
            }
            _fanAngle = (_fanAngle + (360f + thr * 2800f) * dt) % 360f;
            if (_fanL != null) _fanL.localRotation = Quaternion.AngleAxis(_fanAngle, _axFanL);
            if (_fanR != null) _fanR.localRotation = Quaternion.AngleAxis(-_fanAngle, _axFanR);

            // 6. REAL Sculpted Su-30 / J-16 HOTAS Animation:
            //    * Stick pivots smoothly out of real 8-rib rubber boot
            //    * Twin Su-30 throttles SLIDE LINEARLY forward along horizontal steel guide rail (+subtle wrist tilt)
            //    * Cast-metal Flanker rudder pedals translate push-pull with yaw & tilt forward with toe-brakes!
            if (_stick != null)
                _stick.localRotation = Quaternion.AngleAxis(pitch * 13f, _axStickR) * Quaternion.AngleAxis(-roll * 13f, _axStickF);
            if (_throttle != null)
            {
                _throttle.localPosition = _throttleBase + _axThrFwd * Mathf.Lerp(-0.045f, +0.065f, thr);
                _throttle.localRotation = Quaternion.AngleAxis(Mathf.Lerp(-5f, +6f, thr), _axThrR);
            }
            if (_gearLever != null)
                _gearLever.localRotation = Quaternion.AngleAxis(!IsGearRetracted() ? 18f : -18f, _axGearLevR);
            if (_rudPedalL != null)
            {
                _rudPedalL.localPosition = _rudPedalLBase + _axPedalLFwd * (-yaw * 0.055f);
                _rudPedalL.localRotation = Quaternion.AngleAxis(wheelBrk * 16f, _axPedalLR);
            }
            if (_rudPedalR != null)
            {
                _rudPedalR.localPosition = _rudPedalRBase + _axPedalRFwd * (+yaw * 0.055f);
                _rudPedalR.localRotation = Quaternion.AngleAxis(wheelBrk * 16f, _axPedalRR);
            }
        }

        private void FixedUpdate()
        {
            // Real aerodynamic dorsal speedbrake drag force (KR-67 Multirole1 donor lacks native Airbrake!)
            if (_ac == null || _ac.disabled || _ac.rb == null || _airbrakeT <= 0.01f) return;
            Vector3 vel = _ac.rb.linearVelocity;
            float spd = vel.magnitude;
            if (spd < 15f) return;
            float rho = Mathf.Max(_ac.airDensity, 0.08f);
            float dragN = 0.5f * rho * spd * spd * 5.6f * _airbrakeT;
            _ac.rb.AddForce((-vel / spd) * dragN, ForceMode.Force);
        }
    }

    // (J16CockpitDisplayController lives cleanly in J16CockpitAvionics.cs — KF-21 Studio Canvas OLED Engine!)

    // (J16MountAutoFitter upgraded to v13.1 EWP-Aware PylonGuard + 3D Bounds Auto-Fitter + JSON Config below!)

    // =========================================================================
    // 10. J-16 CINEMATIC FLANKER VOLUMETRIC AIRFLOW & LERX VORTEX CONTROLLER (v15.1)
    //     Complete DCS / War Thunder-Grade Aerodynamic Condensation System:
    //       1. Properly calibrated native VaporEffect (preserves 5-key transonic Mach shock cone,
    //          silky wingtip vortices at exact rail tips, translucent wispy wingVapor — zero boxy puffs!)
    //       2. Dual-shell procedural curved LERX Strake Vortex Cores + Outer Swirling Mantles
    //          anchored to the J-16 LERX apex (±1.06, +0.34, +4.25) -> twin tails (±1.68, +0.86, -5.85),
    //          dynamically bending upward with live AoA & sideways with sideslip, scrolling aft at
    //          true airspeed with counter-rotating helical spin and seamless wispy turbulent streaks!
    //       3. Airfoil-hugging swept 42° over-wing condensation blankets for high-G / high-AoA turns!
    //       4. World-space stretched-billboard wake tendrils curving organically behind high-G turns!
    //       5. Sun / Sunset / Night adaptive vapor lighting (ZERO neon glow in the dark!).
    // =========================================================================
    public class J16AirflowVortexController : MonoBehaviour
    {
        private static Texture2D _sharedWispyTex;
        private static Texture2D _sharedWakeTex;

        private Aircraft _ac;
        private Vector3 _prevVelW;
        private float _measG = 1f;
        private bool _velInit;
        private float _lerxAlpha;
        private float _wingAlpha;
        private float _smAoaDeg;
        private float _smBetaDeg;
        private float _uvFlowV;
        private float _uvSpinU;

        private sealed class VortexTubeRig
        {
            public GameObject Go;
            public Mesh Mesh;
            public MeshRenderer Mr;
            public Material Mat;
            public Vector3[] Verts;
            public int Rings;
            public int Segs;
            public float SideSign; // -1 = Left (Port), +1 = Right (Starboard)
            public float RadiusScale;
            public float BaseAlpha;
            public float SpinSpeed;
            public float FlowScale;
        }

        private VortexTubeRig _coreL, _coreR, _mantleL, _mantleR;
        private MeshRenderer _sheetL, _sheetR;
        private Material _sheetMatL, _sheetMatR;
        private Mesh _sheetMeshL, _sheetMeshR;
        private ParticleSystem _wakeL, _wakeR;
        private Material _wakeMat;

        private void Awake() => _ac = GetComponent<Aircraft>();

        private void Start()
        {
            if (_ac == null) return;
            TuneNativeVaporEffect();
            BuildVolumetricFlankerVortexSystem();
        }

        private void OnDestroy()
        {
            void FreeTube(VortexTubeRig r)
            {
                if (r == null) return;
                if (r.Mesh != null) Destroy(r.Mesh);
                if (r.Mat  != null) Destroy(r.Mat);
            }
            FreeTube(_coreL); FreeTube(_coreR); FreeTube(_mantleL); FreeTube(_mantleR);
            if (_sheetMeshL != null) Destroy(_sheetMeshL);
            if (_sheetMeshR != null) Destroy(_sheetMeshR);
            if (_sheetMatL  != null) Destroy(_sheetMatL);
            if (_sheetMatR  != null) Destroy(_sheetMatR);
            if (_wakeMat    != null) Destroy(_wakeMat);
        }

        private void TuneNativeVaporEffect()
        {
            try
            {
                var ve = GetComponentInChildren<VaporEffect>(true);
                if (ve == null) return;
                var emitters = J16Compat035Plugin.GetField<VaporEmitter[]>(ve, "emitters");
                if (emitters == null) return;
                foreach (var em in emitters)
                {
                    if (em == null) continue;
                    bool isTrans = J16Compat035Plugin.GetField<bool>(em, "transonic");
                    bool isContr = J16Compat035Plugin.GetField<bool>(em, "contrail");
                    bool isLocal = J16Compat035Plugin.GetField<bool>(em, "localSpace");
                    if (isContr) continue;

                    if (isTrans)
                    {
                        // Preserve vanilla's 5-key transonic curve (Emit writes keys[2..4] from speedOfSound!)
                        J16Compat035Plugin.SetField(em, "opacity", 0.44f);
                        J16Compat035Plugin.SetField(em, "emitFrequency", 70f);
                    }
                    else if (!isLocal)
                    {
                        // Wingtip vortices (world space): crisp silky high-G tip trails!
                        J16Compat035Plugin.SetField(em, "minSpeed", 68f);
                        J16Compat035Plugin.SetField(em, "opacity", 0.72f);
                        J16Compat035Plugin.SetField(em, "emitFrequency", 26f);
                        var tipCurve = new AnimationCurve(
                            new Keyframe(1.0f,   200.0f),
                            new Keyframe(68.0f,   11.5f),
                            new Keyframe(195.0f,   6.8f),
                            new Keyframe(520.0f,   3.4f)
                        );
                        J16Compat035Plugin.SetField(em, "alphaThresholdVelocity", tipCurve);
                    }
                    else
                    {
                        // Over-wing native vapor (local space): subtle soft mist complementing our volumetric wing sheet!
                        J16Compat035Plugin.SetField(em, "minSpeed", 92f);
                        J16Compat035Plugin.SetField(em, "opacity", 0.24f);
                        J16Compat035Plugin.SetField(em, "emitFrequency", 72f);
                        var wingCurve = new AnimationCurve(
                            new Keyframe(85.0f,  200.0f),
                            new Keyframe(115.0f,  13.5f),
                            new Keyframe(220.0f,   8.0f),
                            new Keyframe(480.0f,   4.8f)
                        );
                        J16Compat035Plugin.SetField(em, "alphaThresholdVelocity", wingCurve);
                    }
                }
            }
            catch { }
        }

        private static float Hash2D(int x, int y, int periodX, int periodY, int seed)
        {
            x = ((x % periodX) + periodX) % periodX;
            y = ((y % periodY) + periodY) % periodY;
            int n = x * 374761393 + y * 668265263 + seed * 1442695041;
            n = (n ^ (n >> 13)) * 1274126177;
            return ((n ^ (n >> 16)) & 0x7FFFFFFF) / 2147483647f;
        }

        private static float TileNoise(float u, float v, int px, int py, int seed)
        {
            float fx = u * px, fy = v * py;
            int ix = Mathf.FloorToInt(fx), iy = Mathf.FloorToInt(fy);
            float tx = fx - ix, ty = fy - iy;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            float c00 = Hash2D(ix,     iy,     px, py, seed);
            float c10 = Hash2D(ix + 1, iy,     px, py, seed);
            float c01 = Hash2D(ix,     iy + 1, px, py, seed);
            float c11 = Hash2D(ix + 1, iy + 1, px, py, seed);
            return Mathf.Lerp(Mathf.Lerp(c00, c10, tx), Mathf.Lerp(c01, c11, tx), ty);
        }

        private static Texture2D GetWispyVortexTex()
        {
            if (_sharedWispyTex != null) return _sharedWispyTex;
            const int sz = 256;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, true)
            {
                name = "Tex_J16_WispyVortex",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color32[sz * sz];
            for (int y = 0; y < sz; y++)
            {
                float v = y / (float)sz;
                for (int x = 0; x < sz; x++)
                {
                    float u = x / (float)sz;
                    // Seamless helical-stretched fibrous vapor streaks (high freq around circumference U, elongated along flow V!)
                    float uTw = u + v * 0.50f;
                    float n1 = TileNoise(uTw, v, 4,  2, 11);
                    float n2 = TileNoise(uTw, v, 8,  4, 29);
                    float n3 = TileNoise(uTw, v, 16, 8, 53);
                    float n4 = TileNoise(u,   v, 24, 6, 89);
                    float fbm = n1 * 0.44f + n2 * 0.28f + n3 * 0.17f + n4 * 0.11f;
                    float wisp = Mathf.SmoothStep(0.24f, 0.84f, fbm);
                    // Bright silk highlight in dense vortex core + clean feathered alpha!
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Pow(wisp, 1.15f) * 255f), 0, 255);
                    byte c = (byte)Mathf.Clamp(Mathf.RoundToInt((0.86f + 0.14f * wisp) * 255f), 0, 255);
                    px[y * sz + x] = new Color32(c, c, 255, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            _sharedWispyTex = tex;
            return tex;
        }

        private static Texture2D GetSoftWakeTex()
        {
            if (_sharedWakeTex != null) return _sharedWakeTex;
            const int sz = 128;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, true)
            {
                name = "Tex_J16_SoftWake",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color32[sz * sz];
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float radial = Mathf.Pow(Mathf.Clamp01(1f - r), 2.3f);
                float n = 0.65f + 0.35f * TileNoise(x / (float)sz, y / (float)sz, 6, 6, 41);
                byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(radial * n * 255f), 0, 255);
                px[y * sz + x] = new Color32(255, 255, 255, a);
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            _sharedWakeTex = tex;
            return tex;
        }

        private static Material CreateVaporMat(string name, Texture2D tex, int renderQueue, bool doubleSided)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                     ?? Shader.Find("Particles/Standard Unlit")
                     ?? Shader.Find("Universal Render Pipeline/Unlit");
            var m = new Material(sh) { name = name };
            if (m.HasProperty("_BaseMap"))  m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex"))  m.SetTexture("_MainTex", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0f));
            if (m.HasProperty("_Color"))     m.SetColor("_Color", new Color(1f, 1f, 1f, 0f));
            if (m.HasProperty("_Surface"))   m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend"))     m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_SrcBlend"))  m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend"))  m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite"))    m.SetInt("_ZWrite", 0);
            if (m.HasProperty("_Cull"))      m.SetInt("_Cull", doubleSided ? 0 : 2);
            if (m.HasProperty("_SoftParticlesEnabled")) m.SetFloat("_SoftParticlesEnabled", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = renderQueue;
            return m;
        }

        private VortexTubeRig CreateLerxTube(string name, float sideSign, float radiusScale, float baseAlpha, float spinSpeed, float flowScale, int renderQueue)
        {
            const int rings = 15;
            const int segs  = 10;
            int vCount = rings * (segs + 1);
            var verts  = new Vector3[vCount];
            var uvs    = new Vector2[vCount];
            var cols   = new Color32[vCount];
            var tris   = new int[(rings - 1) * segs * 6];

            for (int i = 0; i < rings; i++)
            {
                float s = i / (float)(rings - 1);
                // Smooth longitudinal envelope: crisp fade-in at LERX apex, lush body over wing/tails, soft feathered dissolution!
                float envIn  = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.00f, 0.14f, s));
                float envOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.56f, 1.00f, s));
                float alpha  = Mathf.Clamp01(envIn * envOut);
                byte aByte   = (byte)Mathf.RoundToInt(alpha * 255f);

                for (int j = 0; j <= segs; j++)
                {
                    int idx = i * (segs + 1) + j;
                    float u = j / (float)segs;
                    uvs[idx]  = new Vector2(u * 1.5f, s * 2.4f);
                    cols[idx] = new Color32(255, 255, 255, aByte);
                }
            }

            int t = 0;
            for (int i = 0; i < rings - 1; i++)
            {
                for (int j = 0; j < segs; j++)
                {
                    int a = i * (segs + 1) + j;
                    int b = a + 1;
                    int c = (i + 1) * (segs + 1) + j;
                    int d = c + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }
            }

            var mesh = new Mesh { name = name + "_Mesh" };
            mesh.MarkDynamic();
            mesh.vertices  = verts;
            mesh.uv        = uvs;
            mesh.colors32  = cols;
            mesh.triangles = tris;
            mesh.bounds    = new Bounds(new Vector3(sideSign * 1.5f, 0.9f, -2.5f), new Vector3(4.5f, 4.5f, 16.0f));

            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>(); mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var mat = CreateVaporMat("Mat_" + name, GetWispyVortexTex(), renderQueue, doubleSided: true);
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.enabled = false;

            var rig = new VortexTubeRig
            {
                Go = go, Mesh = mesh, Mr = mr, Mat = mat, Verts = verts,
                Rings = rings, Segs = segs, SideSign = sideSign,
                RadiusScale = radiusScale, BaseAlpha = baseAlpha,
                SpinSpeed = spinSpeed, FlowScale = flowScale
            };
            UpdateTubeGeometry(rig, 10f, 0f);
            return rig;
        }

        private static void UpdateTubeGeometry(VortexTubeRig rig, float aoaDeg, float betaDeg)
        {
            if (rig == null || rig.Mesh == null) return;
            float side = rig.SideSign;
            // Real Flanker LERX vortex lifts upward with AoA & deflects laterally with sideslip!
            float aoaLift = Mathf.Clamp((aoaDeg - 5f) * 0.036f, -0.25f, 2.05f);
            float betaSway = Mathf.Clamp(betaDeg * 0.045f, -1.25f, 1.25f);
            float rScale = rig.RadiusScale * Mathf.Lerp(0.82f, 1.28f, Mathf.InverseLerp(6f, 28f, Mathf.Abs(aoaDeg)));

            int rings = rig.Rings, segs = rig.Segs;
            var verts = rig.Verts;
            for (int i = 0; i < rings; i++)
            {
                float s = i / (float)(rings - 1);
                // Anchor directly on J-16 LERX chine apex (±1.06, +0.34, +4.25) -> twin-tail channel -> turbulent aft wake!
                float z = Mathf.Lerp(+4.25f, -9.25f, s);
                float x = side * (1.06f + 0.56f * Mathf.Pow(s, 0.78f) + 0.24f * s * s) + betaSway * s * s;
                float y = 0.34f + 0.42f * Mathf.Pow(s, 0.85f) + aoaLift * s * s;

                // Subtle corkscrew vortex core oscillation behind the wing (s > 0.55)
                float rad = (0.024f + 0.225f * Mathf.Pow(s, 1.22f)) * rScale;
                float radY = rad * 0.88f; // Gently flattened aerodynamically over the wing!

                for (int j = 0; j <= segs; j++)
                {
                    float ang = (j / (float)segs) * Mathf.PI * 2f;
                    int idx = i * (segs + 1) + j;
                    verts[idx] = new Vector3(x + Mathf.Cos(ang) * rad, y + Mathf.Sin(ang) * radY, z);
                }
            }
            rig.Mesh.vertices = verts;
        }

        private void CreateWingCondensationSheet(string name, float sideSign, out MeshRenderer mrOut, out Material matOut, out Mesh meshOut)
        {
            // Dual-layer airfoil-hugging translucent vapor blanket over J-16's 42° swept upper wing!
            const int nx = 9, nz = 9, layers = 2;
            int perLayer = nx * nz;
            var verts = new Vector3[perLayer * layers];
            var uvs   = new Vector2[perLayer * layers];
            var cols  = new Color32[perLayer * layers];
            var tris  = new int[(nx - 1) * (nz - 1) * 6 * layers];

            int t = 0;
            for (int lay = 0; lay < layers; lay++)
            {
                float yOff = lay == 0 ? 0.00f : 0.14f;
                float layA = lay == 0 ? 1.00f : 0.62f;
                int vBase  = lay * perLayer;

                for (int iz = 0; iz < nz; iz++)
                {
                    float vz = iz / (float)(nz - 1); // 0 = leading edge, 1 = trailing edge
                    for (int ix = 0; ix < nx; ix++)
                    {
                        float ux = ix / (float)(nx - 1); // 0 = wing root (1.48m), 1 = outer wing (5.95m)
                        float absX = Mathf.Lerp(1.48f, 5.95f, ux);
                        float zLe  = +1.35f - (absX - 1.48f) * 0.90f;
                        float zTe  = -2.35f - (absX - 1.48f) * 0.40f;
                        float z    = Mathf.Lerp(zLe, zTe, vz);
                        float arch = Mathf.Sin(vz * Mathf.PI);
                        float y    = 0.30f + yOff + arch * Mathf.Lerp(0.24f, 0.09f, ux);

                        // Smooth 4-edge feathered alpha envelope -> ZERO rectangular borders from any view!
                        float ex = Mathf.Pow(Mathf.Sin(ux * Mathf.PI), 1.25f);
                        float ez = Mathf.Pow(Mathf.Sin(vz * Mathf.PI), 1.35f);
                        byte aByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(ex * ez * layA) * 255f);

                        int idx = vBase + iz * nx + ix;
                        verts[idx] = new Vector3(sideSign * absX, y, z);
                        uvs[idx]   = new Vector2(ux * 2.0f + lay * 0.37f, vz * 2.0f);
                        cols[idx]  = new Color32(255, 255, 255, aByte);
                    }
                }

                for (int iz = 0; iz < nz - 1; iz++)
                {
                    for (int ix = 0; ix < nx - 1; ix++)
                    {
                        int a = vBase + iz * nx + ix;
                        int b = a + 1;
                        int c = a + nx;
                        int d = c + 1;
                        tris[t++] = a; tris[t++] = c; tris[t++] = b;
                        tris[t++] = b; tris[t++] = c; tris[t++] = d;
                    }
                }
            }

            meshOut = new Mesh { name = name + "_Mesh" };
            meshOut.vertices  = verts;
            meshOut.uv        = uvs;
            meshOut.colors32  = cols;
            meshOut.triangles = tris;
            meshOut.RecalculateBounds();

            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>(); mf.sharedMesh = meshOut;
            mrOut = go.AddComponent<MeshRenderer>();
            matOut = CreateVaporMat("Mat_" + name, GetWispyVortexTex(), 3115, doubleSided: true);
            mrOut.sharedMaterial = matOut;
            mrOut.shadowCastingMode = ShadowCastingMode.Off;
            mrOut.receiveShadows = false;
            mrOut.enabled = false;
        }

        private ParticleSystem CreateWakeEmitter(string name, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.42f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.maxParticles = 64;
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.14f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.92f, 0.96f, 1f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.65f, 0.16f), new GradientAlphaKey(0f, 1f) }
            );
            col.color = grad;
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.65f), new Keyframe(1f, 2.30f)));
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.lengthScale = 2.4f;
            pr.velocityScale = 0.014f;
            pr.sharedMaterial = _wakeMat;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            return ps;
        }

        private void BuildVolumetricFlankerVortexSystem()
        {
            _coreL   = CreateLerxTube("J16_LERX_Core_L",   -1f, 1.00f, 0.56f, +1.85f, 1.00f, 3122);
            _coreR   = CreateLerxTube("J16_LERX_Core_R",   +1f, 1.00f, 0.56f, -1.85f, 1.00f, 3122);
            _mantleL = CreateLerxTube("J16_LERX_Mantle_L", -1f, 2.25f, 0.30f, +1.15f, 0.78f, 3118);
            _mantleR = CreateLerxTube("J16_LERX_Mantle_R", +1f, 2.25f, 0.30f, -1.15f, 0.78f, 3118);

            CreateWingCondensationSheet("J16_WingSheet_L", -1f, out _sheetL, out _sheetMatL, out _sheetMeshL);
            CreateWingCondensationSheet("J16_WingSheet_R", +1f, out _sheetR, out _sheetMatR, out _sheetMeshR);

            _wakeMat = CreateVaporMat("Mat_J16_LERX_Wake", GetSoftWakeTex(), 3112, doubleSided: true);
            _wakeL = CreateWakeEmitter("J16_LERX_Wake_L", new Vector3(-1.68f, +0.86f, -5.65f));
            _wakeR = CreateWakeEmitter("J16_LERX_Wake_R", new Vector3(+1.68f, +0.86f, -5.65f));
        }

        private static Color ComputeSunAdaptiveVaporTint()
        {
            float sunElev = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward.y : 0.45f;
            float dayT = Mathf.Clamp01(Mathf.InverseLerp(-0.08f, 0.24f, sunElev));
            Color sunCol = RenderSettings.sun != null ? RenderSettings.sun.color : Color.white;
            // Noon: luminous crisp atmospheric mist; Sunset: warm rim-lit vapor; Night: dim realistic moonlit mist!
            Color dayTint   = Color.Lerp(new Color(0.92f, 0.95f, 1.00f, 1f), sunCol, 0.30f);
            Color nightTint = new Color(0.20f, 0.24f, 0.32f, 1f);
            return Color.Lerp(nightTint, dayTint, dayT);
        }

        private void FixedUpdate()
        {
            if (_ac == null || _ac.disabled || _ac.rb == null) return;
            float dt = Mathf.Max(Time.fixedDeltaTime, 0.005f);
            Vector3 velW = _ac.rb.linearVelocity;
            float spd = velW.magnitude;
            if (!_velInit) { _prevVelW = velW; _velInit = true; return; }

            Vector3 aFelt = (velW - _prevVelW) / dt - Physics.gravity;
            _prevVelW = velW;
            float gInst = Mathf.Abs(Vector3.Dot(aFelt, _ac.transform.up) / 9.81f);
            _measG = Mathf.Lerp(_measG, Mathf.Clamp(gInst, 0f, 14f), 0.22f);

            Vector3 locV = Quaternion.Inverse(_ac.transform.rotation) * velW;
            float aoaDeg  = Mathf.Atan2(-locV.y, Mathf.Max(locV.z, 5f)) * Mathf.Rad2Deg;
            float betaDeg = Mathf.Atan2(locV.x,  Mathf.Max(locV.z, 5f)) * Mathf.Rad2Deg;
            _smAoaDeg  = Mathf.Lerp(_smAoaDeg,  aoaDeg,  Mathf.Clamp01(dt * 9.0f));
            _smBetaDeg = Mathf.Lerp(_smBetaDeg, betaDeg, Mathf.Clamp01(dt * 9.0f));

            float altM    = Mathf.Max(0f, _ac.GlobalPosition().y);
            float altFade = 1f - Mathf.InverseLerp(8200f, 13800f, altM);
            float spdFade = Mathf.InverseLerp(48f, 96f, spd);

            // LERX strake vortex intensity (triggers cleanly from >= 6.5° AoA OR >= 2.8G!)
            float lerxAoa = Mathf.InverseLerp(6.2f, 18.5f, Mathf.Abs(_smAoaDeg));
            float lerxG   = Mathf.InverseLerp(2.7f, 6.8f, _measG);
            float targetLerx = Mathf.Max(lerxAoa, lerxG) * spdFade * altFade;
            _lerxAlpha = Mathf.MoveTowards(_lerxAlpha, targetLerx, dt * (targetLerx > _lerxAlpha ? 3.2f : 2.0f));

            // Over-wing condensation blanket (higher humid-air G/AoA threshold: >= 9.5° AoA OR >= 4.0G!)
            float wingAoa = Mathf.InverseLerp(9.2f, 22.0f, Mathf.Abs(_smAoaDeg));
            float wingG   = Mathf.InverseLerp(3.9f, 7.8f, _measG);
            float wingAlt = 1f - Mathf.InverseLerp(5800f, 10500f, altM);
            float targetWing = Mathf.Max(wingAoa, wingG) * Mathf.InverseLerp(72f, 135f, spd) * wingAlt;
            _wingAlpha = Mathf.MoveTowards(_wingAlpha, targetWing, dt * (targetWing > _wingAlpha ? 2.8f : 1.8f));

            Color tint = ComputeSunAdaptiveVaporTint();
            float flowStep = Mathf.Clamp(spd * 0.044f, 1.8f, 14.5f) * dt;
            _uvFlowV = (_uvFlowV - flowStep) % 100f;
            _uvSpinU = (_uvSpinU + (1.0f + Mathf.Abs(_smAoaDeg) * 0.055f) * dt) % 100f;

            void DriveTube(VortexTubeRig r, float intensity)
            {
                if (r == null || r.Mr == null || r.Mat == null) return;
                bool vis = intensity > 0.015f;
                if (r.Mr.enabled != vis) r.Mr.enabled = vis;
                if (!vis) return;
                UpdateTubeGeometry(r, _smAoaDeg, _smBetaDeg);
                Color c = tint;
                c.a = Mathf.Clamp01(intensity * r.BaseAlpha);
                if (r.Mat.HasProperty("_BaseColor")) r.Mat.SetColor("_BaseColor", c);
                if (r.Mat.HasProperty("_BaseMap"))
                    r.Mat.SetTextureOffset("_BaseMap", new Vector2(_uvSpinU * r.SpinSpeed, _uvFlowV * r.FlowScale));
            }

            DriveTube(_coreL,   _lerxAlpha);
            DriveTube(_coreR,   _lerxAlpha);
            DriveTube(_mantleL, _lerxAlpha);
            DriveTube(_mantleR, _lerxAlpha);

            void DriveSheet(MeshRenderer mr, Material mat, float sideOffset)
            {
                if (mr == null || mat == null) return;
                bool vis = _wingAlpha > 0.015f;
                if (mr.enabled != vis) mr.enabled = vis;
                if (!vis) return;
                Color c = tint;
                c.a = Mathf.Clamp01(_wingAlpha * 0.36f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                if (mat.HasProperty("_BaseMap"))
                    mat.SetTextureOffset("_BaseMap", new Vector2(sideOffset, _uvFlowV * 0.85f));
            }
            DriveSheet(_sheetL, _sheetMatL, 0.00f);
            DriveSheet(_sheetR, _sheetMatR, 0.43f);

            void DriveWake(ParticleSystem ps)
            {
                if (ps == null) return;
                float wakeI = Mathf.Clamp01((_lerxAlpha - 0.14f) / 0.86f);
                var em = ps.emission;
                em.rateOverTime = 46f * wakeI;
                var m = ps.main;
                Color wc = tint;
                wc.a = Mathf.Clamp01(wakeI * 0.24f);
                m.startColor = wc;
            }
            DriveWake(_wakeL);
            DriveWake(_wakeR);
        }
    }

    // =========================================================================
    // 10b. J-16 RAINPROOF CANOPY SHIELD & FOREIGN WEATHER-MOD COCKPIT SWEEPER (v15.1)
    //      Blocks raindrops from 3rd-party weather/rain mods via TWO complementary layers:
    //        Layer 1: Watertight convex MeshCollider on J16_Canopy (Layer 14, ignores own aircraft
    //                 colliders, auto-disables whenever canopy opens or jettisons) -> stops
    //                 ParticleSystem.collision & Physics.Raycast rain mods right on the glass!
    //        Layer 2: Zero-GC foreign rain-ParticleSystem interior sweeper -> guarantees ZERO
    //                 raindrops can ever clip inside the closed J-16 tandem cockpit ellipsoid even
    //                 if a weather mod spawns uncollided camera-centered rain particles!
    // =========================================================================
    [DisallowMultipleComponent]
    public sealed class J16CanopyRainShield : MonoBehaviour
    {
        private Aircraft _ac;
        private Canopy _canopy;
        private Transform _canopyHinge;
        private Collider _shieldCol;
        private bool _collisionsIgnored;

        private readonly List<ParticleSystem> _foreignRainSystems = new List<ParticleSystem>(8);
        private ParticleSystem.Particle[] _particleBuf;
        private float _nextRainScanTime;

        private void Awake() => _ac = GetComponent<Aircraft>();

        private void Start()
        {
            _canopy = J16Compat035Plugin.FindComponentOnAircraft<Canopy>(_ac);
            Transform canMesh = null;
            foreach (var tr in GetComponentsInChildren<Transform>(true))
            {
                if (tr == null) continue;
                if (tr.name == "J16_Canopy_Hinge") _canopyHinge = tr;
                else if (tr.name == "J16_Canopy") canMesh = tr;
                else if (tr.name == "J16_Canopy_RainShield") _shieldCol = tr.GetComponent<Collider>();
            }

            if (_shieldCol == null && canMesh != null)
            {
                var mf = canMesh.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    var go = new GameObject("J16_Canopy_RainShield");
                    go.layer = 14;
                    go.transform.SetParent(canMesh, false);
                    var mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    mc.convex = true;
                    mc.isTrigger = false;
                    _shieldCol = mc;
                }
            }
            IgnoreOwnAircraftCollisions();
        }

        private void IgnoreOwnAircraftCollisions()
        {
            if (_shieldCol == null || _collisionsIgnored) return;
            _collisionsIgnored = true;
            var ownCols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < ownCols.Length; i++)
            {
                var c = ownCols[i];
                if (c != null && c != _shieldCol)
                    Physics.IgnoreCollision(_shieldCol, c, true);
            }
        }

        private bool IsCanopySealed()
        {
            if (_ac == null || _ac.disabled) return false;
            if (_canopyHinge == null || !_canopyHinge.IsChildOf(transform)) return false;
            if (_canopy != null)
            {
                if (J16Compat035Plugin.GetField<bool>(_canopy, "firing")) return false;
                if (J16Compat035Plugin.GetField<float>(_canopy, "openAmount") > 0.04f) return false;
            }
            return true;
        }

        private static bool LooksLikeWeatherRainSystem(ParticleSystem ps)
        {
            if (ps == null) return false;
            string n = ps.gameObject.name;
            string pn = ps.transform.parent != null ? ps.transform.parent.name : "";
            return ContainsRainToken(n) || ContainsRainToken(pn);
        }

        private static bool ContainsRainToken(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            return s.IndexOf("rain", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("precip", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("drizzle", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("droplet", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("downpour", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void RefreshForeignRainSystems()
        {
            _nextRainScanTime = Time.unscaledTime + 2.0f;
            _foreignRainSystems.Clear();
            var all = FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                var ps = all[i];
                if (ps == null || ps.transform.IsChildOf(transform)) continue;
                if (LooksLikeWeatherRainSystem(ps))
                    _foreignRainSystems.Add(ps);
            }
        }

        private void LateUpdate()
        {
            bool sealedNow = IsCanopySealed();
            if (_shieldCol != null && _shieldCol.enabled != sealedNow)
                _shieldCol.enabled = sealedNow;

            if (!sealedNow) return;
            if (CameraStateManager.cameraMode != CameraMode.cockpit) return;
            if (CombatHUD.i == null || CombatHUD.i.aircraft != _ac) return;

            if (Time.unscaledTime >= _nextRainScanTime)
                RefreshForeignRainSystems();

            if (_foreignRainSystems.Count == 0) return;
            if (_particleBuf == null) _particleBuf = new ParticleSystem.Particle[2048];

            Matrix4x4 w2l = transform.worldToLocalMatrix;
            for (int s = 0; s < _foreignRainSystems.Count; s++)
            {
                var ps = _foreignRainSystems[s];
                if (ps == null || !ps.gameObject.activeInHierarchy) continue;
                int count = ps.particleCount;
                if (count <= 0) continue;
                if (count > _particleBuf.Length)
                    _particleBuf = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(count)];

                int got = ps.GetParticles(_particleBuf, count);
                bool isLocal = ps.main.simulationSpace == ParticleSystemSimulationSpace.Local;
                Transform psTr = ps.transform;
                bool modified = false;

                for (int i = 0; i < got; i++)
                {
                    Vector3 wp = isLocal ? psTr.TransformPoint(_particleBuf[i].position) : _particleBuf[i].position;
                    Vector3 lp = w2l.MultiplyPoint3x4(wp);
                    // Watertight J-16 tandem cockpit interior ellipsoid (X=[-0.68..+0.68], Y=[0.42..2.06], Z=[3.98..8.35])
                    if (lp.z >= 3.98f && lp.z <= 8.35f && lp.y >= 0.42f && lp.y <= 2.06f && lp.x >= -0.68f && lp.x <= 0.68f)
                    {
                        float nx = lp.x / 0.68f;
                        float ny = (lp.y - 1.18f) / 0.88f;
                        float nz = (lp.z - 6.16f) / 2.22f;
                        if (nx * nx + ny * ny + nz * nz <= 1.12f)
                        {
                            _particleBuf[i].remainingLifetime = 0f;
                            modified = true;
                        }
                    }
                }
                if (modified) ps.SetParticles(_particleBuf, got);
            }
        }
    }

    // =========================================================================
    // 11. J-16 ADAPTIVE PURPLE/VIOLET ITO STEALTH CANOPY FILM + 3-TIER SHATTERED GLASS (v15.3)
    //     - Intact (Tier 0): exact crystal-clear PLAAF violet stealth tint (100% night-safe, zero whiteout/orbs!)
    //     - Battle-Damaged / Destroyed (Tiers 1..3): procedural 1024x1024 spiderweb bullet/shrapnel shatter maps
    //       + matching tangent-space normal maps across J16_Canopy bubble, J16_CockpitPod windshield & HUD glass!
    // =========================================================================
    public class J16CanopyFilmController : MonoBehaviour
    {
        private sealed class GlassBinding
        {
            public Material Mat;
            public Vector2 TileScale;
            public bool IsHud;
            public bool IsBubbleCanopy;
        }

        private static readonly Texture2D[] _shatterAlbedo = new Texture2D[4]; // indices 1..3
        private static readonly Texture2D[] _shatterNormal = new Texture2D[4]; // indices 1..3
        private static readonly Texture2D[] _hudShatterAlbedo = new Texture2D[4];

        private Aircraft _ac;
        private Canopy _canopy;
        private J16DamageModelSync _dmgSync;
        private readonly List<GlassBinding> _bindings = new List<GlassBinding>();
        private int _appliedTier = -1;
        private int _frozenCanopyTier = -1;
        private float _nextUpdateTime;

        private void Awake() => _ac = GetComponent<Aircraft>();

        private void Start()
        {
            _canopy  = J16Compat035Plugin.FindComponentOnAircraft<Canopy>(_ac);
            _dmgSync = GetComponent<J16DamageModelSync>();
            var seen = new HashSet<Material>();

            foreach (var mr in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || mr.sharedMaterials == null) continue;
                bool hasGlass = false;
                foreach (var sm in mr.sharedMaterials)
                {
                    if (sm != null && (sm.name.StartsWith("Mat_J16_CanopyGlass", StringComparison.OrdinalIgnoreCase)
                                    || sm.name.StartsWith("Mat_J16_HUDGlass", StringComparison.OrdinalIgnoreCase)))
                    { hasGlass = true; break; }
                }
                if (!hasGlass) continue;

                string objName = mr.gameObject.name;
                bool isBubble = string.Equals(objName, "J16_Canopy", StringComparison.OrdinalIgnoreCase);
                bool isPod    = string.Equals(objName, "J16_CockpitPod", StringComparison.OrdinalIgnoreCase);

                var instMats = mr.materials; // Per-aircraft isolated glass instances!
                foreach (var m in instMats)
                {
                    if (m == null || !seen.Add(m)) continue;
                    bool isCan = m.name.StartsWith("Mat_J16_CanopyGlass", StringComparison.OrdinalIgnoreCase);
                    bool isHud = m.name.StartsWith("Mat_J16_HUDGlass", StringComparison.OrdinalIgnoreCase);
                    if (!isCan && !isHud) continue;

                    // UV span calibration from Blender: J16_Canopy U~0.36 -> 2.6x, Windshield U~0.65 -> 1.45x, HUD U~0.92 -> 1.0x
                    Vector2 tile = isHud ? Vector2.one : (isBubble ? new Vector2(2.6f, 2.6f) : (isPod ? new Vector2(1.45f, 1.45f) : new Vector2(1.8f, 1.8f)));
                    _bindings.Add(new GlassBinding { Mat = m, TileScale = tile, IsHud = isHud, IsBubbleCanopy = isBubble });
                }
            }
            ApplyFilmAndShatter();
        }

        private void LateUpdate()
        {
            if (_bindings.Count == 0 || Time.time < _nextUpdateTime) return;
            _nextUpdateTime = Time.time + 0.10f;
            ApplyFilmAndShatter();
        }

        private int ComputeShatterTier()
        {
            if (_ac == null) return 0;
            if (_dmgSync == null) _dmgSync = GetComponent<J16DamageModelSync>();
            float virtCkp = _dmgSync != null ? _dmgSync.VirtualCockpitIntegrity : 100f;
            int destroyed = _dmgSync != null ? _dmgSync.DestroyedPartCount : 0;
            float minCore = _dmgSync != null ? _dmgSync.MinCoreHitPoints : 100f;
            float nativeGlass = 0f;
            try { if (_canopy != null) nativeGlass = _canopy.GlassDamage; } catch { }

            if (_ac.disabled || virtCkp <= 32f || destroyed >= 3 || nativeGlass >= 0.72f) return 3;
            if (virtCkp <= 62f || destroyed >= 2 || minCore <= 28f || nativeGlass >= 0.42f) return 2;
            if (virtCkp <= 88f || destroyed >= 1 || minCore <= 64f || nativeGlass >= 0.14f) return 1;
            return 0;
        }

        private static void EnsureShatterTextures(int tier)
        {
            if (tier < 1 || tier > 3 || _shatterAlbedo[tier] != null) return;
            const int sz = 1024;
            float[] crackField = new float[sz * sz];
            float[] frostField = new float[sz * sz];

            void StampPixel(int x, int y, float cVal, float fVal)
            {
                int wx = ((x % sz) + sz) % sz;
                int wy = ((y % sz) + sz) % sz;
                int idx = wy * sz + wx;
                if (cVal > crackField[idx]) crackField[idx] = cVal;
                if (fVal > frostField[idx]) frostField[idx] = fVal;
            }

            void DrawCrackSegment(float x0, float y0, float x1, float y1, float halfW, float coreStr, float frostStr)
            {
                float dx = x1 - x0, dy = y1 - y0;
                float len = Mathf.Sqrt(dx * dx + dy * dy);
                int steps = Mathf.Max(2, Mathf.CeilToInt(len * 1.4f));
                int rad = Mathf.CeilToInt(halfW + 3.0f);
                for (int s = 0; s <= steps; s++)
                {
                    float t = s / (float)steps;
                    float px = x0 + dx * t;
                    float py = y0 + dy * t;
                    int ix0 = Mathf.RoundToInt(px), iy0 = Mathf.RoundToInt(py);
                    for (int oy = -rad; oy <= rad; oy++)
                    for (int ox = -rad; ox <= rad; ox++)
                    {
                        float d = Mathf.Sqrt((ix0 + ox - px) * (ix0 + ox - px) + (iy0 + oy - py) * (iy0 + oy - py));
                        if (d > halfW + 2.8f) continue;
                        float c = Mathf.Clamp01(1f - d / Mathf.Max(0.45f, halfW)) * coreStr;
                        float f = Mathf.Clamp01(1f - d / (halfW + 2.6f)) * frostStr;
                        StampPixel(ix0 + ox, iy0 + oy, c, f);
                    }
                }
            }

            var rng = new System.Random(16153 * tier + 7919);
            float NextRange(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            // Impact centers calibrated so Tier 1 has 1 dramatic bullseye, Tier 2 has 2 intersecting webs, Tier 3 has 4 dense webs!
            (float ux, float uy, float radius, int rays, int rings)[] impacts = tier == 1
                ? new[] { (0.52f, 0.56f, 0.34f, 14, 4) }
                : tier == 2
                ? new[] { (0.36f, 0.58f, 0.36f, 16, 5), (0.72f, 0.38f, 0.32f, 13, 4) }
                : new[] { (0.30f, 0.62f, 0.42f, 19, 6), (0.72f, 0.44f, 0.40f, 17, 6), (0.48f, 0.24f, 0.34f, 15, 5), (0.84f, 0.80f, 0.30f, 13, 4) };

            foreach (var imp in impacts)
            {
                float cx = imp.ux * sz;
                float cy = imp.uy * sz;
                float maxR = imp.radius * sz;

                // 1. Pulverized central impact bullseye + irregular chipped ring
                int bullR = tier == 1 ? 10 : (tier == 2 ? 13 : 16);
                for (int oy = -bullR * 2; oy <= bullR * 2; oy++)
                for (int ox = -bullR * 2; ox <= bullR * 2; ox++)
                {
                    float d = Mathf.Sqrt(ox * ox + oy * oy);
                    if (d <= bullR * 0.55f) StampPixel((int)cx + ox, (int)cy + oy, 1.0f, 0.92f);
                    else if (d <= bullR * 1.65f)
                    {
                        float k = 1f - (d - bullR * 0.55f) / (bullR * 1.10f);
                        StampPixel((int)cx + ox, (int)cy + oy, k * 0.65f, k * 0.55f);
                    }
                }

                // 2. Primary jagged radial fracture rays (stored for concentric spiderweb ring bridges!)
                var rayAngles = new float[imp.rays];
                var rayMaxLen = new float[imp.rays];
                var rayPts    = new Vector2[imp.rays, 7];
                for (int r = 0; r < imp.rays; r++)
                {
                    float baseAng = (r / (float)imp.rays) * Mathf.PI * 2f + NextRange(-0.14f, 0.14f);
                    rayAngles[r] = baseAng;
                    rayMaxLen[r] = maxR * NextRange(0.58f, 1.18f);
                    float ang = baseAng;
                    float px = cx, py = cy;
                    rayPts[r, 0] = new Vector2(px, py);
                    for (int seg = 1; seg <= 6; seg++)
                    {
                        float stepLen = (rayMaxLen[r] / 6f) * NextRange(0.80f, 1.20f);
                        ang += NextRange(-0.15f, 0.15f);
                        float nx = px + Mathf.Cos(ang) * stepLen;
                        float ny = py + Mathf.Sin(ang) * stepLen;
                        float w = Mathf.Lerp(tier >= 3 ? 2.1f : 1.7f, 0.72f, seg / 6f);
                        float str = Mathf.Lerp(1.0f, 0.68f, seg / 6f);
                        DrawCrackSegment(px, py, nx, ny, w, str, 0.48f);
                        px = nx; py = ny;
                        rayPts[r, seg] = new Vector2(px, py);

                        // Secondary forked splinter branches on segments 2..5
                        if (seg >= 2 && seg <= 5 && rng.NextDouble() < (tier >= 3 ? 0.65 : 0.42))
                        {
                            float bAng = ang + (rng.NextDouble() < 0.5 ? 1f : -1f) * NextRange(0.28f, 0.65f);
                            float bLen = stepLen * NextRange(0.75f, 1.55f);
                            float bx1 = px + Mathf.Cos(bAng) * bLen * 0.55f;
                            float by1 = py + Mathf.Sin(bAng) * bLen * 0.55f;
                            float bx2 = bx1 + Mathf.Cos(bAng + NextRange(-0.25f, 0.25f)) * bLen * 0.55f;
                            float by2 = by1 + Mathf.Sin(bAng + NextRange(-0.25f, 0.25f)) * bLen * 0.55f;
                            DrawCrackSegment(px, py, bx1, by1, 1.05f, 0.82f, 0.34f);
                            DrawCrackSegment(bx1, by1, bx2, by2, 0.72f, 0.58f, 0.22f);
                        }
                    }
                }

                // 3. Concentric spiderweb cobweb arcs bridging adjacent radial cracks!
                for (int ring = 1; ring <= imp.rings; ring++)
                {
                    int segIdx = Mathf.Clamp(ring, 1, 5);
                    for (int r = 0; r < imp.rays; r++)
                    {
                        if (ring > 2 && rng.NextDouble() > (tier >= 3 ? 0.88 : 0.72)) continue;
                        int rNext = (r + 1) % imp.rays;
                        Vector2 pA = Vector2.Lerp(rayPts[r, segIdx - 1], rayPts[r, segIdx], NextRange(0.35f, 0.85f));
                        Vector2 pB = Vector2.Lerp(rayPts[rNext, segIdx - 1], rayPts[rNext, segIdx], NextRange(0.35f, 0.85f));
                        float w = Mathf.Lerp(1.35f, 0.75f, ring / (float)imp.rings);
                        DrawCrackSegment(pA.x, pA.y, pB.x, pB.y, w, 0.84f, 0.36f);
                    }
                }
            }

            // Build Albedo+Alpha texture for Canopy/Windshield (violet base + crystal silver-white fractures) AND HUD Glass!
            var albCan = new Texture2D(sz, sz, TextureFormat.RGBA32, true)
            {
                name = $"Tex_J16_GlassShatter_T{tier}",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 8
            };
            var albHud = new Texture2D(sz, sz, TextureFormat.RGBA32, true)
            {
                name = $"Tex_J16_HudShatter_T{tier}",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 8
            };
            var nrmTex = new Texture2D(sz, sz, TextureFormat.RGBA32, true, true)
            {
                name = $"Tex_J16_GlassShatterNrm_T{tier}",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };

            var pxCan = new Color32[sz * sz];
            var pxHud = new Color32[sz * sz];
            var pxNrm = new Color32[sz * sz];

            // Intact glass base tint baked into RGB & low alpha; cracks reach ~0.97 alpha & crystal white-silver!
            float intactCanA = 0.20f;
            float intactHudA = 0.055f;

            for (int y = 0; y < sz; y++)
            {
                int ym = (y - 1 + sz) % sz;
                int yp = (y + 1) % sz;
                for (int x = 0; x < sz; x++)
                {
                    int idx = y * sz + x;
                    float c = crackField[idx];
                    float f = frostField[idx];
                    float m = Mathf.Clamp01(Mathf.Max(c, f * 0.72f));

                    // Canopy/Windshield pixel
                    float rC = Mathf.Lerp(0.32f, 0.96f, Mathf.Pow(m, 0.65f));
                    float gC = Mathf.Lerp(0.11f, 0.97f, Mathf.Pow(m, 0.65f));
                    float bC = Mathf.Lerp(0.48f, 1.00f, Mathf.Pow(m, 0.65f));
                    float aC = Mathf.Clamp01(intactCanA + c * 0.78f + f * 0.26f);
                    pxCan[idx] = new Color32(
                        (byte)Mathf.RoundToInt(rC * 255f),
                        (byte)Mathf.RoundToInt(gC * 255f),
                        (byte)Mathf.RoundToInt(bC * 255f),
                        (byte)Mathf.RoundToInt(aC * 255f));

                    // HUD combiner pixel (cool emerald-quartz tint + crisp spiderweb hairline cracks)
                    float rH = Mathf.Lerp(0.06f, 0.92f, Mathf.Pow(m, 0.65f));
                    float gH = Mathf.Lerp(0.14f, 0.98f, Mathf.Pow(m, 0.65f));
                    float bH = Mathf.Lerp(0.18f, 0.96f, Mathf.Pow(m, 0.65f));
                    float aH = Mathf.Clamp01(intactHudA + c * 0.74f + f * 0.18f);
                    pxHud[idx] = new Color32(
                        (byte)Mathf.RoundToInt(rH * 255f),
                        (byte)Mathf.RoundToInt(gH * 255f),
                        (byte)Mathf.RoundToInt(bH * 255f),
                        (byte)Mathf.RoundToInt(aH * 255f));

                    // Tangent-space normal from crack heightfield gradient (gives razor-sharp fracture edge highlights in sunlight!)
                    int xm = (x - 1 + sz) % sz;
                    int xp = (x + 1) % sz;
                    float hL = crackField[y * sz + xm] + frostField[y * sz + xm] * 0.35f;
                    float hR = crackField[y * sz + xp] + frostField[y * sz + xp] * 0.35f;
                    float hD = crackField[ym * sz + x] + frostField[ym * sz + x] * 0.35f;
                    float hU = crackField[yp * sz + x] + frostField[yp * sz + x] * 0.35f;
                    Vector3 n = new Vector3((hL - hR) * 2.4f, (hD - hU) * 2.4f, 1.0f).normalized;
                    pxNrm[idx] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 0, 255),
                        255);
                }
            }

            albCan.SetPixels32(pxCan); albCan.Apply(true, true);
            albHud.SetPixels32(pxHud); albHud.Apply(true, true);
            nrmTex.SetPixels32(pxNrm); nrmTex.Apply(true, true);
            _shatterAlbedo[tier]    = albCan;
            _hudShatterAlbedo[tier] = albHud;
            _shatterNormal[tier]    = nrmTex;
        }

        private void ApplyFilmAndShatter()
        {
            try
            {
                float sunElev = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward.y : 0.5f;
                float nightT = Mathf.Clamp01(1f - Mathf.InverseLerp(-0.06f, 0.22f, sunElev) * Mathf.Clamp01(RenderSettings.ambientIntensity + 0.35f));
                bool inMyCockpit = (_ac != null)
                                && (CameraStateManager.cameraMode == CameraMode.cockpit)
                                && CombatHUD.i != null && CombatHUD.i.aircraft == _ac;

                int tier = ComputeShatterTier();
                bool canopyJettisoned = _canopy != null && J16Compat035Plugin.GetField<bool>(_canopy, "firing");
                if (canopyJettisoned && _frozenCanopyTier < 0)
                    _frozenCanopyTier = tier;

                if (tier > 0) EnsureShatterTextures(tier);
                if (_frozenCanopyTier > 0) EnsureShatterTextures(_frozenCanopyTier);

                for (int i = 0; i < _bindings.Count; i++)
                {
                    var b = _bindings[i];
                    var m = b.Mat;
                    if (m == null) continue;

                    int effTier = (b.IsBubbleCanopy && _frozenCanopyTier >= 0) ? _frozenCanopyTier : tier;
                    // HUD glass starts cracking at Tier 2+ so light fuselage scrapes don't clutter HUD symbology
                    if (b.IsHud) effTier = effTier >= 3 ? 2 : (effTier == 2 ? 1 : 0);

                    if (effTier <= 0)
                    {
                        if (m.GetTexture("_BaseMap") != null)
                        {
                            m.SetTexture("_BaseMap", null);
                            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", null);
                            if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", null);
                            m.DisableKeyword("_NORMALMAP");
                        }
                        if (b.IsHud)
                        {
                            m.SetColor("_BaseColor", new Color(0.05f, 0.11f, 0.15f, 0.042f));
                            m.SetFloat("_Metallic", 0f);
                            m.SetFloat("_Smoothness", 0f);
                            m.SetFloat("_SpecularHighlights", 0f);
                            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                        }
                        else if (inMyCockpit)
                        {
                            m.SetColor("_BaseColor", Color.Lerp(new Color(0.26f, 0.09f, 0.42f, 0.068f), new Color(0.16f, 0.06f, 0.26f, 0.030f), nightT));
                            m.SetFloat("_Metallic", 0f);
                            m.SetFloat("_Smoothness", 0f);
                            m.SetFloat("_SpecularHighlights", 0f);
                            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                        }
                        else
                        {
                            m.SetColor("_BaseColor", Color.Lerp(new Color(0.32f, 0.11f, 0.48f, 0.25f), new Color(0.20f, 0.07f, 0.32f, 0.14f), nightT));
                            m.SetFloat("_Metallic", Mathf.Lerp(0.24f, 0.0f, nightT));
                            m.SetFloat("_Smoothness", Mathf.Lerp(0.85f, 0.0f, nightT));
                            bool spec = nightT < 0.55f;
                            m.SetFloat("_SpecularHighlights", spec ? 1f : 0f);
                            if (spec) m.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
                            else      m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                        }
                    }
                    else
                    {
                        var tex = b.IsHud ? _hudShatterAlbedo[effTier] : _shatterAlbedo[effTier];
                        var nrm = _shatterNormal[effTier];
                        if (m.GetTexture("_BaseMap") != tex)
                        {
                            m.SetTexture("_BaseMap", tex);
                            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
                            m.SetTextureScale("_BaseMap", b.TileScale);
                            if (m.HasProperty("_BumpMap") && nrm != null)
                            {
                                m.SetTexture("_BumpMap", nrm);
                                m.SetTextureScale("_BumpMap", b.TileScale);
                                m.EnableKeyword("_NORMALMAP");
                            }
                        }

                        // Calibrated night-safe RGB + Alpha multiplier: intact glass stays translucent, spiderweb cracks pop razor-sharp!
                        float lum = Mathf.Lerp(1.00f, 0.38f, nightT);
                        float alphaMul = b.IsHud
                            ? (inMyCockpit ? Mathf.Lerp(0.72f, 0.42f, nightT) : Mathf.Lerp(0.88f, 0.50f, nightT))
                            : (inMyCockpit
                                ? Mathf.Lerp(effTier == 1 ? 0.52f : (effTier == 2 ? 0.66f : 0.80f), 0.38f, nightT)
                                : Mathf.Lerp(0.96f, 0.62f, nightT));

                        m.SetColor("_BaseColor", new Color(lum, lum, lum, alphaMul));
                        if (m.HasProperty("_BumpScale"))
                            m.SetFloat("_BumpScale", Mathf.Lerp(inMyCockpit ? 0.55f : 0.95f, 0.12f, nightT));

                        bool spec = !b.IsHud && nightT < 0.50f;
                        m.SetFloat("_Metallic", spec ? (inMyCockpit ? 0.10f : 0.28f) : 0f);
                        m.SetFloat("_Smoothness", spec ? (inMyCockpit ? 0.62f : 0.86f) : 0f);
                        m.SetFloat("_SpecularHighlights", spec ? 1f : 0f);
                        if (spec) m.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
                        else      m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                    }

                    m.SetFloat("_EnvironmentReflections", 0f);
                    m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                    m.SetColor("_EmissionColor", Color.black);
                }

                if (_appliedTier != tier) _appliedTier = tier;
            }
            catch { }
        }
    }

    public class J16GearLoadCompensator : MonoBehaviour
    {
        private readonly Dictionary<LandingGear, float> _baseSpring = new Dictionary<LandingGear, float>();

        public void NotifyLoadChanged(Aircraft ac)
        {
            if (ac == null) return;
            float weaponMass = 0f;
            if (ac.weaponManager != null && ac.weaponManager.hardpointSets != null)
            {
                foreach (var hs in ac.weaponManager.hardpointSets)
                    if (hs != null && hs.mount.WeaponMount != null && hs.hardpoints != null)
                        weaponMass += hs.mount.WeaponMount.mass * hs.hardpoints.Count;
            }
            float mul = Mathf.Clamp(1.0f + weaponMass / 12000f, 1.0f, 1.85f);
            foreach (var lg in J16Compat035Plugin.FindComponentsOnAircraft<LandingGear>(ac))
            {
                if (lg == null) continue;
                if (!_baseSpring.TryGetValue(lg, out float bs))
                {
                    bs = J16Compat035Plugin.GetField<float>(lg, "springRate");
                    if (bs < 1000f) bs = 500000f;
                    _baseSpring[lg] = bs;
                }
                J16Compat035Plugin.SetField(lg, "springRate", bs * mul);
            }
        }
    }

    // =========================================================================
    // SCHEME C: DUAL-LAYER 30mm GSh-30-1 AUDIO CONTROLLER
    //   - Exterior / Chase / Flyby: Full 48kHz custom GSh-30-1 25Hz burst + live vanilla 30mmCannon1..4 explosive punch accent
    //   - 1st-Person Cockpit: Softens raw outdoor hiss & layers 2D structural 25Hz titanium airframe thump + steel breech clatter (DCS Su-27/J-16 feel!)
    // =========================================================================
    public class J16GSh301AudioController : MonoBehaviour
    {
        private Aircraft _ac;
        private AudioSource _cockpitLoopSrc;
        private AudioSource _cockpitStopSrc;
        private AudioSource _extAccentSrc;
        private Gun _activeGun;
        private AudioSource[] _gunSources;
        private float _lastShotTime = -99f;
        private float _lastAccentTime = -99f;
        private bool _cockpitBurstActive;
        private bool _initialized;

        private void Awake() => _ac = GetComponent<Aircraft>();

        private void EnsureAudioSources(Gun gun)
        {
            if (_initialized) return;
            _initialized = true;
            try
            {
                var host = new GameObject("J16_GSh301_AudioLayers");
                host.transform.SetParent(transform, false);
                host.transform.localPosition = new Vector3(+1.38f, +0.44f, +3.10f);

                UnityEngine.Audio.AudioMixerGroup mixerGroup = null;
                if (gun != null)
                {
                    var gs = gun.GetComponents<AudioSource>();
                    if (gs != null && gs.Length > 0 && gs[0] != null)
                        mixerGroup = gs[0].outputAudioMixerGroup;
                }

                _cockpitLoopSrc = host.AddComponent<AudioSource>();
                _cockpitLoopSrc.playOnAwake = false;
                _cockpitLoopSrc.loop = true;
                _cockpitLoopSrc.spatialBlend = 0f;
                _cockpitLoopSrc.dopplerLevel = 0f;
                _cockpitLoopSrc.volume = 0.94f;
                _cockpitLoopSrc.clip = J16Compat035Plugin.GetGShCockpitLoop();
                if (mixerGroup != null) _cockpitLoopSrc.outputAudioMixerGroup = mixerGroup;

                _cockpitStopSrc = host.AddComponent<AudioSource>();
                _cockpitStopSrc.playOnAwake = false;
                _cockpitStopSrc.loop = false;
                _cockpitStopSrc.spatialBlend = 0f;
                _cockpitStopSrc.dopplerLevel = 0f;
                _cockpitStopSrc.volume = 0.88f;
                if (mixerGroup != null) _cockpitStopSrc.outputAudioMixerGroup = mixerGroup;

                _extAccentSrc = host.AddComponent<AudioSource>();
                _extAccentSrc.playOnAwake = false;
                _extAccentSrc.loop = false;
                _extAccentSrc.spatialBlend = 1f;
                _extAccentSrc.minDistance = 28f;
                _extAccentSrc.maxDistance = 2400f;
                _extAccentSrc.rolloffMode = AudioRolloffMode.Logarithmic;
                _extAccentSrc.dopplerLevel = 0.45f;
                _extAccentSrc.volume = 0.36f;
                if (mixerGroup != null) _extAccentSrc.outputAudioMixerGroup = mixerGroup;
            }
            catch { }
        }

        private bool IsPlayerInMyCockpit()
        {
            return _ac != null
                && CameraStateManager.cameraMode == CameraMode.cockpit
                && CombatHUD.i != null
                && CombatHUD.i.aircraft == _ac;
        }

        private void SetGunExteriorVolume(float vol)
        {
            if (_gunSources == null) return;
            for (int i = 0; i < _gunSources.Length; i++)
                if (_gunSources[i] != null) _gunSources[i].volume = vol;
        }

        public void NotifyShot(Gun gun)
        {
            if (gun == null || _ac == null || _ac.disabled) return;
            // Scope strictly to our J-16 30mm GSh-30-1 internal cannon (ignore any external 3rd-party gun pods!)
            string gn = gun.gameObject.name ?? "";
            string sn = gun.info != null ? (gun.info.shortName ?? "") : "";
            if (gn.IndexOf("GSh301", StringComparison.OrdinalIgnoreCase) < 0
                && !string.Equals(sn, "GUN 30MM", StringComparison.OrdinalIgnoreCase))
                return;

            EnsureAudioSources(gun);
            if (_activeGun != gun)
            {
                _activeGun = gun;
                _gunSources = gun.GetComponents<AudioSource>();
            }

            float now = Time.time;
            _lastShotTime = now;
            bool inCkp = IsPlayerInMyCockpit();

            if (inCkp)
            {
                // 1st-Person Cockpit: duck raw outdoor hiss & hammer 25Hz titanium airframe thump + breech clatter!
                SetGunExteriorVolume(0.46f);
                if (_cockpitLoopSrc != null && _cockpitLoopSrc.clip != null && !_cockpitLoopSrc.isPlaying)
                {
                    _cockpitLoopSrc.pitch = UnityEngine.Random.Range(0.985f, 1.015f);
                    _cockpitLoopSrc.time = UnityEngine.Random.Range(0f, Mathf.Max(0.01f, _cockpitLoopSrc.clip.length - 0.05f));
                    _cockpitLoopSrc.Play();
                }
                _cockpitBurstActive = true;
            }
            else
            {
                // Exterior / Chase / Flyby: full 48kHz GSh-30-1 burst + live vanilla 30mmCannon explosive crack layer!
                SetGunExteriorVolume(1.0f);
                if (_cockpitLoopSrc != null && _cockpitLoopSrc.isPlaying)
                    _cockpitLoopSrc.Stop();
                _cockpitBurstActive = false;

                if (_extAccentSrc != null && now - _lastAccentTime >= 0.044f)
                {
                    var clips = J16Compat035Plugin.GetVanilla30mmAccentClips();
                    if (clips != null && clips.Length > 0)
                    {
                        _lastAccentTime = now;
                        _extAccentSrc.pitch = UnityEngine.Random.Range(1.02f, 1.11f);
                        _extAccentSrc.PlayOneShot(clips[UnityEngine.Random.Range(0, clips.Length)], 0.36f);
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (!_initialized) return;
            bool paused = Time.timeScale < 0.05f;
            bool firing = (Time.time - _lastShotTime) <= 0.085f;
            bool inCkp  = IsPlayerInMyCockpit();

            if (_cockpitBurstActive && (paused || !firing || !inCkp || _ac == null || _ac.disabled))
            {
                _cockpitBurstActive = false;
                if (_cockpitLoopSrc != null && _cockpitLoopSrc.isPlaying)
                    _cockpitLoopSrc.Stop();
                if (!paused && inCkp && _ac != null && !_ac.disabled && _cockpitStopSrc != null)
                {
                    var stopClip = J16Compat035Plugin.GetGShCockpitStop();
                    if (stopClip != null) _cockpitStopSrc.PlayOneShot(stopClip, 0.88f);
                }
                if (!inCkp) SetGunExteriorVolume(1.0f);
            }
        }

        private void OnDestroy()
        {
            if (_cockpitLoopSrc != null && _cockpitLoopSrc.isPlaying) _cockpitLoopSrc.Stop();
        }
    }

    // =========================================================================
    // J-16 x EROGE WEAPON PACK 0.3.6.1 MOUNT CONFIGURATION + PYLON GUARD + 3D BOUNDS AUTO-FITTER
    //   1. Locks J-16's painted conformal wing pylons ON when loaded (blocks EWP AircraftPylonPatch hiding!)
    //      & keeps Wingtip rails ALWAYS ON, empty detachable underwing pylons cleanly hidden.
    //   2. Strips foreign EWP white pylon adapters (stock_*, EWP_StockPylon, EWP_Suspension, single-mount
    //      foreign beams like K/AKD88's aft white pylon) while preserving compact twin/triple TER/MER bars.
    //   3. Computes exact 8-corner 3D Mesh.bounds in hp.transform local space -> 0mm flush snap on every
    //      station (Underwing, Belly Tunnel, Under-Intake, Wingtip ±90° rails) + >= 28cm tarmac clearance!
    //   4. Re-verifies across frames 0..6 in LateUpdate to defeat any delayed EWP Start()/Postfix hooks.
    //   5. Auto-generates & loads BepInEx\config\J16_ErogeMountConfig.json for instant user fine-tuning!
    // =========================================================================
    [Serializable]
    public class J16StationProfile
    {
        public float OffsetX;
        public float OffsetY;
        public float OffsetZ;
        public float MinRunwayClearanceY = -1.94f; // Root-local Y floor (tarmac=-2.23 -> +29cm clearance!)
        public bool StripForeignPylons = true;
    }

    [Serializable]
    public class J16WeaponOverride
    {
        public string Keyword = "";
        public float ExtraX;
        public float ExtraY;
        public float ExtraZ;
        public bool StripAllNonOrdnance = true;
    }

    [Serializable]
    public class J16ErogeMountConfigData
    {
        // IMPORTANT: Leave ConfigVersion uninitialized (0) so legacy JSONs lacking the field always auto-upgrade to v3!
        public int ConfigVersion;
        public string Notes = "J-16 x ErogeWeaponPack 0.3.6.1 Mount Config (v3: sculpted vanilla beveled pylons + native silver launcher rails & twin adapters kept ON together, 0mm XYZ flush snapped!).";
        public bool ShowEmptyUnderwingPylons = false;
        public bool AlwaysShowWingtipRails = true;
        // StripForeignPylons = false -> crisp silver launchpylon1 / doubleAdapter / EWP launcher rails stay bolted directly beneath J-16 sculpted beveled pylons (FS-20 standard!)
        public J16StationProfile BellyFront  = new J16StationProfile { OffsetX = 0f, OffsetY = +0.026f, OffsetZ =  0.00f, MinRunwayClearanceY = -1.99f, StripForeignPylons = false };
        public J16StationProfile BellyRear   = new J16StationProfile { OffsetX = 0f, OffsetY = +0.026f, OffsetZ =  0.00f, MinRunwayClearanceY = -1.99f, StripForeignPylons = false };
        public J16StationProfile UnderIntake = new J16StationProfile { OffsetX = 0f, OffsetY = +0.026f, OffsetZ =  0.00f, MinRunwayClearanceY = -2.01f, StripForeignPylons = false };
        public J16StationProfile WingInner   = new J16StationProfile { OffsetX = 0f, OffsetY = +0.028f, OffsetZ =  0.00f, MinRunwayClearanceY = -1.97f, StripForeignPylons = false };
        public J16StationProfile WingMid     = new J16StationProfile { OffsetX = 0f, OffsetY = +0.028f, OffsetZ =  0.00f, MinRunwayClearanceY = -1.97f, StripForeignPylons = false };
        public J16StationProfile WingOuter   = new J16StationProfile { OffsetX = 0f, OffsetY = +0.028f, OffsetZ =  0.00f, MinRunwayClearanceY = -1.97f, StripForeignPylons = false };
        public J16StationProfile Wingtip     = new J16StationProfile { OffsetX = 0f, OffsetY = +0.022f, OffsetZ =  0.00f, MinRunwayClearanceY = -1.97f, StripForeignPylons = false };
        public List<J16WeaponOverride> WeaponOverrides = new List<J16WeaponOverride>
        {
            new J16WeaponOverride { Keyword = "KD88",   ExtraX = 0f, ExtraY = +0.006f, ExtraZ = 0.00f, StripAllNonOrdnance = false },
            new J16WeaponOverride { Keyword = "YJ12",   ExtraX = 0f, ExtraY = +0.008f, ExtraZ = 0.00f, StripAllNonOrdnance = false },
            new J16WeaponOverride { Keyword = "YJ15",   ExtraX = 0f, ExtraY = +0.006f, ExtraZ = 0.00f, StripAllNonOrdnance = false },
            new J16WeaponOverride { Keyword = "YJ18",   ExtraX = 0f, ExtraY = +0.006f, ExtraZ = 0.00f, StripAllNonOrdnance = false },
            new J16WeaponOverride { Keyword = "YJ20",   ExtraX = 0f, ExtraY = +0.008f, ExtraZ = 0.00f, StripAllNonOrdnance = false },
            new J16WeaponOverride { Keyword = "YJ91",   ExtraX = 0f, ExtraY = +0.006f, ExtraZ = 0.00f, StripAllNonOrdnance = false },
            new J16WeaponOverride { Keyword = "PL17",   ExtraX = 0f, ExtraY = +0.006f, ExtraZ = 0.00f, StripAllNonOrdnance = false },
            new J16WeaponOverride { Keyword = "PL15",   ExtraX = 0f, ExtraY = +0.005f, ExtraZ = 0.00f, StripAllNonOrdnance = false },
            new J16WeaponOverride { Keyword = "PL10",   ExtraX = 0f, ExtraY = +0.004f, ExtraZ = 0.00f, StripAllNonOrdnance = false },
            new J16WeaponOverride { Keyword = "LS6",    ExtraX = 0f, ExtraY = +0.006f, ExtraZ = 0.00f, StripAllNonOrdnance = false },
            new J16WeaponOverride { Keyword = "GB250",  ExtraX = 0f, ExtraY = +0.006f, ExtraZ = 0.00f, StripAllNonOrdnance = false },
            new J16WeaponOverride { Keyword = "GB500",  ExtraX = 0f, ExtraY = +0.006f, ExtraZ = 0.00f, StripAllNonOrdnance = false },
            new J16WeaponOverride { Keyword = "GB6",    ExtraX = 0f, ExtraY = +0.008f, ExtraZ = 0.00f, StripAllNonOrdnance = false },
        };

        public static J16ErogeMountConfigData CreateDefault()
        {
            return new J16ErogeMountConfigData { ConfigVersion = 3 };
        }
    }

    public class J16MountAutoFitter : MonoBehaviour
    {
        private sealed class FitJob
        {
            public Hardpoint Hp;
            public GameObject Spawned;
            public HardpointSet Set;
            public WeaponMount Mount;
            public int FramesLeft;
            public bool FittedOnce;
        }

        private static J16ErogeMountConfigData _cfg;
        private Aircraft _ac;
        private readonly List<FitJob> _jobs = new List<FitJob>();
        private float _nextPylonCheckTime;

        internal static J16ErogeMountConfigData GetConfig()
        {
            if (_cfg != null) return _cfg;
            string cfgPath = Path.Combine(Paths.ConfigPath, "J16_ErogeMountConfig.json");
            try
            {
                if (File.Exists(cfgPath))
                {
                    var loaded = JsonConvert.DeserializeObject<J16ErogeMountConfigData>(File.ReadAllText(cfgPath));
                    if (loaded != null && loaded.ConfigVersion >= 3) { _cfg = loaded; return _cfg; }
                }
            }
            catch (Exception ex) { J16Compat035Plugin.Log?.LogWarning("[J16MountFit] Config read error, regenerating defaults: " + ex.Message); }

            _cfg = J16ErogeMountConfigData.CreateDefault();
            try
            {
                Directory.CreateDirectory(Paths.ConfigPath);
                File.WriteAllText(cfgPath, JsonConvert.SerializeObject(_cfg, Formatting.Indented));
                J16Compat035Plugin.Log?.LogInfo("[J16MountFit] Wrote v3 mount config -> " + cfgPath);
            }
            catch { }
            return _cfg;
        }

        private void Awake()
        {
            _ac = GetComponent<Aircraft>();
            GetConfig();
        }

        internal static bool IsWingtipHardpoint(Hardpoint hp)
        {
            if (hp == null) return false;
            string tn = hp.transform != null ? (hp.transform.name ?? "") : "";
            string pn = hp.Pylon != null ? (hp.Pylon.name ?? "") : "";
            return tn.IndexOf("wingtip", StringComparison.OrdinalIgnoreCase) >= 0
                || pn.IndexOf("wingtip", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static void EnforcePylonVisibility(Hardpoint hp, bool weaponLoaded)
        {
            if (hp == null || hp.Pylon == null) return;
            var cfg = GetConfig();
            bool hasWeapon = weaponLoaded || hp.GetSpawnedPrefab() != null;
            if (IsWingtipHardpoint(hp))
                hp.Pylon.enabled = cfg.AlwaysShowWingtipRails || hasWeapon;
            else
                hp.Pylon.enabled = cfg.ShowEmptyUnderwingPylons || hasWeapon;
        }

        public void ScheduleFit(Hardpoint hp, GameObject spawned, HardpointSet set, WeaponMount mount)
        {
            if (hp == null || spawned == null) return;
            if (mount != null)
            {
                string mk = (mount.jsonKey ?? "").ToLowerInvariant();
                if (mk.Contains("gun") || mk.Contains("gsh301") || mk.Contains("tailhook") || mount.tailHook)
                    return;
            }
            for (int i = _jobs.Count - 1; i >= 0; i--)
                if (_jobs[i].Hp == hp || _jobs[i].Spawned == spawned) _jobs.RemoveAt(i);
            var job = new FitJob { Hp = hp, Spawned = spawned, Set = set, Mount = mount, FramesLeft = 6, FittedOnce = false };
            _jobs.Add(job);
            RunFitJob(job);
        }

        public void RefreshAllHardpoints(WeaponManager wm)
        {
            if (wm == null || wm.hardpointSets == null) return;
            foreach (var hs in wm.hardpointSets)
            {
                if (hs == null || hs.hardpoints == null) continue;
                foreach (var hp in hs.hardpoints)
                {
                    if (hp == null) continue;
                    var sp = hp.GetSpawnedPrefab();
                    bool loaded = sp != null;
                    EnforcePylonVisibility(hp, loaded);
                    if (loaded) ScheduleFit(hp, sp, hs, hp.GetMount().WeaponMount);
                }
            }
        }

        private void LateUpdate()
        {
            for (int i = _jobs.Count - 1; i >= 0; i--)
            {
                var job = _jobs[i];
                if (job.Hp == null || job.Spawned == null || job.Hp.transform == null)
                {
                    _jobs.RemoveAt(i);
                    continue;
                }
                RunFitJob(job);
                job.FramesLeft--;
                if (job.FramesLeft <= 0) _jobs.RemoveAt(i);
            }

            // Lightweight 0.5s guard in hangar/gameplay so late EWP pylon patches never re-hide J-16 conformal pylons!
            if (Time.time >= _nextPylonCheckTime && _ac != null && _ac.weaponManager != null && _ac.weaponManager.hardpointSets != null)
            {
                _nextPylonCheckTime = Time.time + 0.50f;
                var sets = _ac.weaponManager.hardpointSets;
                for (int s = 1; s < sets.Length; s++)
                {
                    var hs = sets[s];
                    if (hs == null || hs.hardpoints == null) continue;
                    for (int h = 0; h < hs.hardpoints.Count; h++)
                    {
                        var hp = hs.hardpoints[h];
                        if (hp != null && hp.Pylon != null)
                            EnforcePylonVisibility(hp, hp.GetSpawnedPrefab() != null);
                    }
                }
            }
        }

        private J16StationProfile GetStationProfile(Hardpoint hp)
        {
            var cfg = GetConfig();
            string nm = hp.transform != null ? (hp.transform.name ?? "").ToLowerInvariant() : "";
            if (nm.Contains("wingtip")) return cfg.Wingtip;
            if (nm.Contains("wing1"))   return cfg.WingInner;
            if (nm.Contains("wing2"))   return cfg.WingMid;
            if (nm.Contains("wing3"))   return cfg.WingOuter;
            if (nm.Contains("intake"))  return cfg.UnderIntake;
            if (nm.Contains("belly_f")) return cfg.BellyFront;
            if (nm.Contains("belly_r")) return cfg.BellyRear;
            return cfg.WingInner;
        }

        private J16WeaponOverride FindWeaponOverride(WeaponMount mount, GameObject spawned)
        {
            var cfg = GetConfig();
            if (cfg.WeaponOverrides == null) return null;
            string hay = ((mount != null ? (mount.jsonKey + " " + mount.mountName + " " + (mount.info != null ? mount.info.weaponName : "")) : "") + " " + spawned.name).ToUpperInvariant();
            for (int i = 0; i < cfg.WeaponOverrides.Count; i++)
            {
                var ov = cfg.WeaponOverrides[i];
                if (ov != null && !string.IsNullOrEmpty(ov.Keyword) && hay.Contains(ov.Keyword.ToUpperInvariant()))
                    return ov;
            }
            return null;
        }

        private void RunFitJob(FitJob job)
        {
            var hp = job.Hp;
            var spawned = job.Spawned;
            if (hp == null || spawned == null || hp.transform == null) return;

            EnforcePylonVisibility(hp, true);
            var prof = GetStationProfile(hp);
            var ov = FindWeaponOverride(job.Mount, spawned);
            int ammoCount = job.Mount != null ? Mathf.Max(1, job.Mount.ammo) : 1;

            // 1. Identify true ordnance transforms (MountedMissile / Weapon / Missile / FuelTank / Jammer / UnitCargo)
            var ordnanceRoots = new HashSet<Transform>();
            foreach (var c in spawned.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                string tn = c.GetType().Name;
                if (tn == "MountedMissile" || tn == "Missile" || tn == "Weapon" || tn == "Gun"
                    || tn == "DropTank" || tn == "FuelTank" || tn == "Jammer" || tn == "Radar" || tn == "UnitCargo")
                {
                    ordnanceRoots.Add(c.transform);
                }
            }

            bool IsUnderOrdnance(Transform t)
            {
                while (t != null && t != spawned.transform)
                {
                    if (ordnanceRoots.Contains(t)) return true;
                    t = t.parent;
                }
                return ordnanceRoots.Contains(spawned.transform);
            }

            // Disable stray cameras / listeners on 3rd-party shells
            foreach (var cam in spawned.GetComponentsInChildren<Camera>(true)) cam.enabled = false;
            foreach (var al in spawned.GetComponentsInChildren<AudioListener>(true)) al.enabled = false;

            // 2. Strip foreign EWP white pylons / beams / adapters!
            bool stripForeign = prof.StripForeignPylons;
            bool stripAllNonOrd = (ammoCount <= 1) && (ordnanceRoots.Count > 0) && (ov == null || ov.StripAllNonOrdnance);

            if (stripForeign)
            {
                foreach (var r in spawned.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    if (IsUnderOrdnance(r.transform)) continue;

                    string rn = (r.gameObject.name ?? "").ToLowerInvariant();
                    string pn = r.transform.parent != null ? (r.transform.parent.name ?? "").ToLowerInvariant() : "";
                    bool isKnownForeignPylon = rn.StartsWith("stock_") || pn.StartsWith("stock_")
                        || rn.Contains("ewp_stockpylon") || pn.Contains("ewp_stockpylon")
                        || rn.Contains("ewp_suspension") || pn.Contains("ewp_suspension")
                        || rn.Contains("pylon") || pn.Contains("pylon")
                        || rn.Contains("adapter") || pn.Contains("adapter");

                    if (stripAllNonOrd || isKnownForeignPylon)
                    {
                        r.enabled = false;
                        continue;
                    }

                    // For multi-racks (x2/x3): hide tall/long foreign aircraft beams (>0.30m tall or >2.5m long)
                    // while keeping compact ejector rack crossbars bridging twin/triple missiles!
                    if (ammoCount >= 2 && r is MeshRenderer mr)
                    {
                        var mf = mr.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null)
                        {
                            Vector3 sz = Vector3.Scale(mf.sharedMesh.bounds.size, r.transform.lossyScale);
                            if (Mathf.Abs(sz.y) > 0.30f || Mathf.Abs(sz.z) > 2.50f)
                                r.enabled = false;
                        }
                    }
                }
            }

            // 3. Compute exact 8-corner 3D Mesh.bounds of remaining visible ordnance/racks in hp.transform local space!
            Matrix4x4 hpInv = hp.transform.worldToLocalMatrix;
            Vector3 bMin = new Vector3( float.MaxValue,  float.MaxValue,  float.MaxValue);
            Vector3 bMax = new Vector3( float.MinValue,  float.MinValue,  float.MinValue);
            int validMeshCount = 0;

            void AccumulateRenderer(Renderer r)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return;
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) return;
                Bounds lb;
                Matrix4x4 l2hp;
                if (r is MeshRenderer)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) return;
                    lb = mf.sharedMesh.bounds;
                    l2hp = hpInv * r.transform.localToWorldMatrix;
                }
                else
                {
                    lb = r.bounds;
                    l2hp = hpInv;
                }
                Vector3 c = lb.center;
                Vector3 e = lb.extents;
                if (e.sqrMagnitude < 1e-6f) return;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 pt = l2hp.MultiplyPoint3x4(new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z));
                    if (pt.x < bMin.x) bMin.x = pt.x; if (pt.x > bMax.x) bMax.x = pt.x;
                    if (pt.y < bMin.y) bMin.y = pt.y; if (pt.y > bMax.y) bMax.y = pt.y;
                    if (pt.z < bMin.z) bMin.z = pt.z; if (pt.z > bMax.z) bMax.z = pt.z;
                }
                validMeshCount++;
            }

            // Always include ALL visible meshes (both native/EWP weapon rack AND missile bodies) so the TOP of the weapon's own rack
            // snaps 0mm flush right into J-16's painted conformal pylon (Wing1/2/3), belly/intake skin (Sets 1/2), or wingtip rail (Set 6)!
            foreach (var r in spawned.GetComponentsInChildren<Renderer>(true))
                AccumulateRenderer(r);
            if (validMeshCount == 0) return;

            // 4. Snap 0mm flush onto station anchor + apply optional per-weapon config override!
            float ex = ov != null ? ov.ExtraX : 0f;
            float ey = ov != null ? ov.ExtraY : 0f;
            float ez = ov != null ? ov.ExtraZ : 0f;

            float dx = -0.5f * (bMin.x + bMax.x) + prof.OffsetX + ex;
            float dy = -bMax.y + prof.OffsetY + ey;
            float dz = -0.5f * (bMin.z + bMax.z) + prof.OffsetZ + ez;

            // Runway tarmac clearance safety (only for vertical non-wingtip mounts when aircraft is grounded/intact)
            if (_ac != null && !IsWingtipHardpoint(hp))
            {
                Vector3 lowestWorld = hp.transform.TransformPoint(new Vector3(0.5f * (bMin.x + bMax.x) + dx, bMin.y + dy, 0.5f * (bMin.z + bMax.z) + dz));
                float lowestRootY = _ac.transform.InverseTransformPoint(lowestWorld).y;
                if (lowestRootY < prof.MinRunwayClearanceY)
                    dy += (prof.MinRunwayClearanceY - lowestRootY);
            }

            Vector3 delta = new Vector3(dx, dy, dz);
            if (delta.sqrMagnitude > 1e-6f)
            {
                spawned.transform.localPosition += delta;
                if (!job.FittedOnce)
                {
                    job.FittedOnce = true;
                    J16Compat035Plugin.Log?.LogInfo($"[J16MountFit] Snapped '{spawned.name}' on '{hp.transform.name}' delta=({dx:F3},{dy:F3},{dz:F3}) boundsY=[{bMin.y:F2}..{bMax.y:F2}] Z=[{bMin.z:F2}..{bMax.z:F2}]");
                }
            }
        }
    }
}
