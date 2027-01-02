using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace J16Compat035
{
    // =========================================================================
    // 1. SHENYANG J-16 RETRACTABLE TELESCOPING REFUELING PROBE + C-31F RefuelPortV1
    //    Strictly complies with Nuclear Option C-31F 1.10.0 & ERS 1.6.0 RefuelPortV1 spec:
    //      * Attached directly on Aircraft root GameObject (Player, AI, AND Multiplayer peers!)
    //      * Public exact signatures:
    //          TryGetRefuelPortV1(out Vector3 localContact, out bool hose, out bool ready)
    //          RequestRefuelPortV1(bool open)
    //      * hose = true (Probe-and-Drogue). Closed/moving STILL returns true with predicted
    //        fully-deployed localContact & ready = false so C-31F AI & ERS discover the port!
    //      * Mechanical 2-stage animation (runs headless/offscreen too):
    //          0.00..0.38 -> J16_RefuelDoor_Hinge opens -62 deg along longitudinal seam
    //          0.18..0.78 -> J16_RefuelProbe_Hinge swings +30 deg outboard-left & +18 deg up
    //          0.45..1.00 -> J16_RefuelProbe_Telescope slides +0.30 m forward along coaxial boom
    //      * Automatic subtle warm-white night inspection spotlight on MA-3 nozzle when deployed!
    // =========================================================================
    [DisallowMultipleComponent]
    public sealed class J16RefuelPortV1 : MonoBehaviour
    {
        private Aircraft _ac;
        private UnitPart _cockpitPart;
        private Transform _doorHinge;
        private Transform _armHinge;
        private Transform _telescope;
        private Transform _contactTip;
        private Light _probeLight;

        private Vector3 _telBaseLocalPos;
        private Vector3 _slideDirLocal;
        private Vector3 _axDoorFwd;
        private Vector3 _axArmRight;
        private Vector3 _axArmUp;

        // Verified Blender->Unity deployed tip fallback if probeTip not yet resolved
        private Vector3 _deployedLocal = new Vector3(-0.972f, +0.947f, +9.286f);

        private float _deployT;
        private bool _manualOpen;
        private bool _wasLockedOut;
        private bool _wasStowed = true;
        private bool _rigReady;
        private bool _deployedLocalMeasured;

        // Held automatic open request from C-31F / ERS (per RefuelPortV1 spec)
        public bool AutomaticOpen { get; private set; }
        public bool IsLockedOut => _rigReady && _deployT >= 0.985f && IsProbeIntact();

        private void Awake()
        {
            _ac = GetComponent<Aircraft>();
        }

        private void Start()
        {
            BindRig();
        }

        private void OnDisable()
        {
            AutomaticOpen = false;
            _manualOpen = false;
        }

        private static Vector3 RootDirToLocal(Transform acRoot, Transform target, Vector3 rootDir)
        {
            if (acRoot == null || target == null || target.parent == null) return rootDir.normalized;
            Vector3 w = acRoot.TransformDirection(rootDir.normalized);
            return target.parent.InverseTransformDirection(w).normalized;
        }

        public void BindRig()
        {
            if (_ac == null) _ac = GetComponent<Aircraft>();
            if (_ac == null) return;

            foreach (var up in J16Compat035Plugin.CollectAllUnitParts(_ac))
            {
                if (up != null && up.gameObject.name.Equals("cockpit", StringComparison.OrdinalIgnoreCase))
                { _cockpitPart = up; break; }
            }

            foreach (var tr in GetComponentsInChildren<Transform>(true))
            {
                if (tr == null) continue;
                switch (tr.name)
                {
                    case "J16_RefuelDoor_Hinge":      _doorHinge  = tr; break;
                    case "J16_RefuelProbe_Hinge":     _armHinge   = tr; break;
                    case "J16_RefuelProbe_Telescope": _telescope  = tr; break;
                    case "J16_RefuelContact":         _contactTip = tr; break;
                }
            }

            if (_armHinge == null || _telescope == null)
            {
                _rigReady = false;
                return;
            }

            // Ensure contact tip transform exists even if FBX stripped empty
            if (_contactTip == null)
            {
                var cGo = new GameObject("J16_RefuelContact");
                cGo.transform.SetParent(_telescope, false);
                cGo.transform.position = transform.TransformPoint(new Vector3(-0.438f, +0.603f, +9.077f));
                _contactTip = cGo.transform;
            }

            _telBaseLocalPos = _telescope.localPosition;
            // Exact coaxial forward direction verified in Blender v3 (Unity root space: (+0.1221, -0.0404, +0.9917))
            Vector3 rootSlideW = transform.TransformDirection(new Vector3(+0.1221f, -0.0404f, +0.9917f).normalized);
            _slideDirLocal = _telescope.parent != null
                ? _telescope.parent.InverseTransformDirection(rootSlideW).normalized
                : Vector3.forward;

            _axDoorFwd  = RootDirToLocal(transform, _doorHinge, Vector3.forward);
            _axArmRight = RootDirToLocal(transform, _armHinge,  Vector3.right);
            _axArmUp    = RootDirToLocal(transform, _armHinge,  Vector3.up);

            // Subtle warm-white night aerial refueling inspection light mounted ahead of windscreen on left fairing
            if (_probeLight == null)
            {
                var lGo = new GameObject("J16_RefuelProbeNightLight");
                lGo.transform.SetParent(_armHinge, false);
                lGo.transform.position = transform.TransformPoint(new Vector3(-0.56f, +0.68f, +8.32f));
                _probeLight = lGo.AddComponent<Light>();
                _probeLight.type = LightType.Spot;
                _probeLight.color = new Color(1.0f, 0.94f, 0.84f);
                _probeLight.range = 2.8f;
                _probeLight.spotAngle = 44f;
                _probeLight.intensity = 0f;
                _probeLight.shadows = LightShadows.None;
                _probeLight.enabled = false;
            }

            _rigReady = true;

            // Precisely measure deployedLocal ONCE at exact t = 1.0, then reset back to t = 0.0!
            if (!_deployedLocalMeasured)
            {
                ApplyMechanismPose(1.0f);
                Vector3 measured = transform.InverseTransformPoint(_contactTip.position);
                if (IsValidLocalContact(measured))
                    _deployedLocal = measured;
                ApplyMechanismPose(0.0f);
                _deployedLocalMeasured = true;
                J16Compat035Plugin.Log?.LogInfo($"[J16RefuelV1] Bound retractable probe! deployedLocal=({_deployedLocal.x:F3},{_deployedLocal.y:F3},{_deployedLocal.z:F3})");
            }
        }

        private static bool IsValidLocalContact(Vector3 v)
        {
            if (float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z)
                || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z))
                return false;
            float mag = v.magnitude;
            return mag >= 0.01f && mag <= 100f;
        }

        private bool IsProbeIntact()
        {
            if (_ac == null || _ac.disabled || !_rigReady || _contactTip == null) return false;
            if (_cockpitPart != null)
            {
                if (_cockpitPart.parentUnit != _ac || _cockpitPart.IsDetached()) return false;
                if (_cockpitPart.hitPoints <= 0f) return false;
            }
            return true;
        }

        // Exact RefuelPortV1 Specification Method #1 (called by C-31F 1.10.0 & ERS 1.6.0)
        public bool TryGetRefuelPortV1(out Vector3 localContact, out bool hose, out bool ready)
        {
            hose = true; // Probe-and-drogue (HOSE)
            ready = false;
            localContact = Vector3.zero;

            if (!IsProbeIntact())
                return false;

            // Closed or moving STILL returns true with predicted deployedLocal & ready = false!
            ready = _deployT >= 0.985f;
            localContact = ready
                ? transform.InverseTransformPoint(_contactTip.position)
                : _deployedLocal;

            if (!IsValidLocalContact(localContact))
            {
                ready = false;
                localContact = _deployedLocal;
            }
            return true;
        }

        // Exact RefuelPortV1 Specification Method #2 (held request from C-31F / ERS)
        public void RequestRefuelPortV1(bool open)
        {
            AutomaticOpen = open;
        }

        internal static bool ShouldYieldFlcsForRefuel(Aircraft ac)
        {
            if (ac == null) return false;
            var port = ac.GetComponent<J16RefuelPortV1>();
            // When C-31F/ERS requests automatic probe open AND player is hands-off (ERS autopilot steering),
            // let ERS micro-adjust smoothly without fighting trim windup!
            return port != null && port.AutomaticOpen;
        }

        private void ApplyMechanismPose(float t)
        {
            if (!_rigReady) return;
            float doorT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.00f, 0.38f, t));
            float armT  = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.78f, t));
            float telT  = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1.00f, t));

            // Unity LH sign mapping from verified Blender v3 renders:
            //   Door opens +62 deg around Unity +Forward (lifts outboard-up cleanly parallel to airflow!)
            //   Arm swings -30 deg around Unity +Up (outboard-left -X) & -18 deg around Unity +Right (pitches tip UP +Y!)
            //   Telescope slides +0.30 m forward along coaxial boom!
            if (_doorHinge != null)
                _doorHinge.localRotation = Quaternion.AngleAxis(+62.0f * doorT, _axDoorFwd);

            if (_armHinge != null)
                _armHinge.localRotation = Quaternion.AngleAxis(-30.0f * armT, _axArmUp)
                                        * Quaternion.AngleAxis(-18.0f * armT, _axArmRight);

            if (_telescope != null)
                _telescope.localPosition = _telBaseLocalPos + _slideDirLocal * (0.30f * telT);

            if (_probeLight != null)
            {
                bool showLight = t > 0.35f && _ac != null && !_ac.disabled;
                if (showLight)
                {
                    float sunElev = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward.y : 0.5f;
                    float nightT = Mathf.Clamp01(1f - Mathf.InverseLerp(-0.04f, 0.22f, sunElev));
                    _probeLight.enabled = nightT > 0.12f;
                    _probeLight.intensity = 2.6f * nightT * Mathf.InverseLerp(0.35f, 0.90f, t);
                    if (_contactTip != null)
                        _probeLight.transform.LookAt(_contactTip.position);
                }
                else
                {
                    _probeLight.enabled = false;
                }
            }
        }

        private void Update()
        {
            if (_ac == null) return;
            if (!_rigReady) { BindRig(); if (!_rigReady) return; }

            // Manual toggle hotkey for local player aircraft only (default F8, configurable in BepInEx/config!)
            bool isLocalPlayer = (_ac.Player != null && CombatHUD.i != null && CombatHUD.i.aircraft == _ac);
            if (isLocalPlayer && Time.timeScale > 0.05f)
            {
                KeyCode key = J16Compat035Plugin.RefuelProbeToggleKey != null
                    ? J16Compat035Plugin.RefuelProbeToggleKey.Value
                    : KeyCode.F8;
                if (key != KeyCode.None && Input.GetKeyDown(key))
                    _manualOpen = !_manualOpen;
            }

            bool safe = IsProbeIntact();
            bool wantOpen = safe && (_manualOpen || AutomaticOpen);
            float target = wantOpen ? 1f : 0f;

            // Advance smoothly even when offscreen/headless (RefuelPortV1 multiplayer & AI requirement!)
            float dt = Mathf.Min(Time.deltaTime, 0.08f);
            float prevT = _deployT;
            _deployT = Mathf.MoveTowards(_deployT, target, dt / 1.75f);

            if (Mathf.Abs(_deployT - prevT) > 1e-5f || _deployT == 0f || _deployT == 1f)
                ApplyMechanismPose(_deployT);

            // Trigger Gemini Catgirl voice alerts on probe lock & stow transitions (player aircraft only!)
            if (isLocalPlayer)
            {
                bool lockedNow = _deployT >= 0.985f && safe;
                bool stowedNow = _deployT <= 0.015f;
                if (lockedNow && !_wasLockedOut)
                {
                    _wasLockedOut = true;
                    _wasStowed = false;
                    var v = GetComponent<J16CatgirlVoiceWarningController>();
                    if (v != null) v.TriggerAlert("probe_open", 3, 2.5f);
                }
                else if (stowedNow && !_wasStowed)
                {
                    _wasStowed = true;
                    _wasLockedOut = false;
                    var v = GetComponent<J16CatgirlVoiceWarningController>();
                    if (v != null) v.TriggerAlert("probe_closed", 3, 2.5f);
                }
                else if (!lockedNow)
                {
                    _wasLockedOut = false;
                }
            }
        }
    }

    // =========================================================================
    // 1b. J-16 TARGETCAM / EOTS ZERO-OCCLUSION OPTICS GUARD (v14.4)
    //     * Repositions donor KR-67 TargetCam mounts out of J-16 nose radome & tail sting:
    //         - camMountForward -> external chin EOTS (0.00, -0.58, +10.80)
    //         - camMountRear    -> aft tail sting tip (0.00, +0.18, -9.85)
    //         - camMountLanding -> clean forward belly (0.00, -0.82, +6.40), pitch -11 deg
    //     * Wraps ONLY our own TargetCam.cam URP render pass via RenderPipelineManager:
    //         - Temporarily sets Renderer.forceRenderingOff = true on ONLY our own J-16 airframe/internals
    //           during TargetCam.cam rendering and restores exact state immediately in endCameraRendering.
    //         - Guarantees 0.000% internal bulkhead / nose / wing occlusion at EVERY 360° angle while
    //           keeping all other aircraft (e.g. C-31F tanker), ground targets, and runways 100% sharp!
    // =========================================================================
    [DisallowMultipleComponent]
    public sealed class J16OpticsZeroOcclusionGuard : MonoBehaviour
    {
        private Aircraft _ac;
        private TargetCam _tc;
        private Camera _tcCam;
        private Renderer[] _ownRenderers;
        private bool[] _savedForceOff;
        private bool _hiddenThisPass;
        private bool _mountsCalibrated;
        private float _nextScanTime;
        private float _nextRendererRefreshTime;

        private void Awake() => _ac = GetComponent<Aircraft>();

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCamRender;
            RenderPipelineManager.endCameraRendering   += OnEndCamRender;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamRender;
            RenderPipelineManager.endCameraRendering   -= OnEndCamRender;
            RestoreOwnRenderers();
        }

        private void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamRender;
            RenderPipelineManager.endCameraRendering   -= OnEndCamRender;
            RestoreOwnRenderers();
        }

        public void BindTargetCam(TargetCam tc)
        {
            if (tc == null) return;
            _tc = tc;
            _tcCam = J16Compat035Plugin.GetField<Camera>(tc, "cam");

            if (!_mountsCalibrated)
            {
                _mountsCalibrated = true;
                try
                {
                    var fwd = J16Compat035Plugin.GetField<Transform>(tc, "camMountForward");
                    var rear = J16Compat035Plugin.GetField<Transform>(tc, "camMountRear");
                    var land = J16Compat035Plugin.GetField<Transform>(tc, "camMountLanding");
                    if (fwd != null)
                    {
                        // Ahead of J-16 nose radome chin EOTS so nearClipPlane never intersects radome!
                        fwd.position = transform.TransformPoint(new Vector3(0.0f, -0.68f, +11.35f));
                        fwd.localEulerAngles = Vector3.zero;
                    }
                    if (rear != null)
                    {
                        rear.position = transform.TransformPoint(new Vector3(0.0f, +0.20f, -10.20f));
                        rear.localEulerAngles = new Vector3(0f, 180f, 0f);
                    }
                    if (land != null)
                    {
                        land.position = transform.TransformPoint(new Vector3(0.0f, -0.88f, +6.60f));
                        land.localEulerAngles = new Vector3(11.0f, 0f, 0f);
                        J16Compat035Plugin.SetField(tc, "landingCamVector", new Vector3(11.0f, 0f, 0f));
                    }
                    J16Compat035Plugin.Log?.LogInfo("[J16Optics] Calibrated TargetCam mounts cleanly outside nose/tail & enabled full-airframe zero-occlusion guard.");
                }
                catch { }
            }
            RefreshOwnRenderers();
        }

        private void RefreshOwnRenderers()
        {
            _nextRendererRefreshTime = Time.unscaledTime + 1.25f;
            var unique = new HashSet<Renderer>();
            void CollectFrom(Transform root)
            {
                if (root == null) return;
                var rs = root.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rs.Length; i++)
                    if (rs[i] != null) unique.Add(rs[i]);
            }

            // 1. Root Aircraft hierarchy
            CollectFrom(transform);

            if (_ac != null)
            {
                // 2. ALL 33 unparented AeroParts / UnitParts in partLookup (nose radome, wings, LERX, canopy, tails!)
                if (_ac.partLookup != null)
                {
                    for (int i = 0; i < _ac.partLookup.Count; i++)
                    {
                        var up = _ac.partLookup[i];
                        if (up != null) CollectFrom(up.transform);
                    }
                }
                if (_ac.cockpit != null) CollectFrom(_ac.cockpit.transform);

                // 3. ALL Hardpoints, pylons, wingtip rails & mounted external missiles/bombs/pods!
                if (_ac.weaponManager != null && _ac.weaponManager.hardpointSets != null)
                {
                    for (int si = 0; si < _ac.weaponManager.hardpointSets.Length; si++)
                    {
                        var hs = _ac.weaponManager.hardpointSets[si];
                        if (hs == null || hs.hardpoints == null) continue;
                        for (int hi = 0; hi < hs.hardpoints.Count; hi++)
                        {
                            var hp = hs.hardpoints[hi];
                            if (hp == null) continue;
                            CollectFrom(hp.transform);
                            var sp = J16Compat035Plugin.GetField<GameObject>(hp, "spawnedPrefab");
                            if (sp != null) CollectFrom(sp.transform);
                        }
                    }
                }
            }

            _ownRenderers = new Renderer[unique.Count];
            unique.CopyTo(_ownRenderers);
            _savedForceOff = new bool[_ownRenderers.Length];
        }

        private void Update()
        {
            if (_tcCam != null && _mountsCalibrated) return;
            if (Time.unscaledTime < _nextScanTime) return;
            _nextScanTime = Time.unscaledTime + 0.45f;
            if (_ac == null) _ac = GetComponent<Aircraft>();
            if (_ac == null) return;
            var tc = _ac.targetCam ?? GetComponentInChildren<TargetCam>(true);
            if (tc != null) BindTargetCam(tc);
        }

        private void OnBeginCamRender(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam == null) return;
            if (_tcCam == null && _tc != null)
                _tcCam = J16Compat035Plugin.GetField<Camera>(_tc, "cam");
            if (_tcCam == null || cam != _tcCam) return;

            if (_ownRenderers == null || Time.unscaledTime >= _nextRendererRefreshTime)
                RefreshOwnRenderers();

            if (_ownRenderers == null) return;
            for (int i = 0; i < _ownRenderers.Length; i++)
            {
                var r = _ownRenderers[i];
                if (r == null) continue;
                _savedForceOff[i] = r.forceRenderingOff;
                r.forceRenderingOff = true;
            }
            _hiddenThisPass = true;
        }

        private void OnEndCamRender(ScriptableRenderContext ctx, Camera cam)
        {
            if (!_hiddenThisPass || cam != _tcCam) return;
            RestoreOwnRenderers();
        }

        private void RestoreOwnRenderers()
        {
            if (!_hiddenThisPass) return;
            _hiddenThisPass = false;
            if (_ownRenderers == null || _savedForceOff == null) return;
            int n = Mathf.Min(_ownRenderers.Length, _savedForceOff.Length);
            for (int i = 0; i < n; i++)
            {
                var r = _ownRenderers[i];
                if (r != null) r.forceRenderingOff = _savedForceOff[i];
            }
        }
    }

    // =========================================================================
    // 2. PLAAF-STYLE COCKPIT VOICE WARNING SYSTEM — GEMINI CATGIRL EDITION ("Gemini猫娘")
    //    * 13 embedded 16kHz studio radio-EQ PCM clips (zh-CN-XiaoyiNeural catgirl timbre + PLAAF caution chimes)
    //    * v14.4 Smart RWR Voice Discipline:
    //        - Edge-triggered radar lock (only speaks on NEW lock acquisition or NEW emitter; silent during continuous lock!)
    //        - Per-missile ID deduplication (new missile warns promptly; same missile waits MissileAlertCooldownSec=14s!)
    //        - Hysteresis-latched Over-G & High-AoA (no dogfight spam!) + softer 0.70x mix on non-critical alerts
    //        - Optional EnableRadarLockVoice toggle & CatgirlVoiceMuteKey hot-mute in com.j16.compat035.cfg!
    // =========================================================================
    public sealed class J16CatgirlVoiceWarningController : MonoBehaviour
    {
        private static readonly Dictionary<string, AudioClip> _clipsCn = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, AudioClip> _clipsEn = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private static bool _clipsLoaded;

        private Aircraft _ac;
        private AudioSource _voiceSrc;
        private readonly Dictionary<string, float> _cooldownUntil = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, float> _activeRadarEmitters = new Dictionary<int, float>();
        private readonly Dictionary<int, float> _announcedMissiles = new Dictionary<int, float>();
        private int _playingPriority = 99;
        private float _playingUntil;
        private float _lastRadarPingTime = -999f;
        private bool _userMuted;

        private float _spawnTime;
        private bool _bootPlayed;
        private bool _bingoPlayed;
        private bool _critFuelPlayed;
        private bool _ammoEmptyPlayed;
        private bool _hadGunAmmo;
        private bool _ejectPlayed;
        private bool _overGLatched;
        private bool _aoaLatched;
        private Vector3 _prevVelW;
        private bool _velInit;
        private float _smoothG = 1f;
        private float _nextScanTime;

        private static readonly string[] ClipIds =
        {
            "boot_ready", "pull_up", "over_g", "aoa_limit", "stall",
            "missile_alert", "radar_lock", "bingo_fuel", "fuel_critical",
            "probe_open", "probe_closed", "ammo_empty", "eject_warning", "lang_switch"
        };

        private static bool IsEnglishMode()
        {
            string v = J16Compat035Plugin.VoiceLanguage != null ? J16Compat035Plugin.VoiceLanguage.Value : "Chinese";
            if (string.IsNullOrEmpty(v)) return false;
            return v.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        }

        private static void EnsureClipsLoaded()
        {
            if (_clipsLoaded) return;
            _clipsLoaded = true;
            for (int i = 0; i < ClipIds.Length; i++)
            {
                string id = ClipIds[i];
                var cn = J16Compat035Plugin.LoadEmbeddedWavClip("j16_cat_" + id + ".wav", "J16_Catgirl_" + id);
                if (cn != null) _clipsCn[id] = cn;
                var en = J16Compat035Plugin.LoadEmbeddedWavClip("j16_en_" + id + ".wav", "J16_English_" + id);
                if (en != null) _clipsEn[id] = en;
            }
            J16Compat035Plugin.Log?.LogInfo($"[J16CockpitVoice] Loaded CN={_clipsCn.Count}/{ClipIds.Length} (Gemini Catgirl) + EN={_clipsEn.Count}/{ClipIds.Length} (Tactical English) cockpit voice alerts. Active={(IsEnglishMode() ? "English" : "Chinese")}.");
        }

        private void Awake()
        {
            _ac = GetComponent<Aircraft>();
            _spawnTime = Time.time;
        }

        private void Start()
        {
            EnsureClipsLoaded();
            var go = new GameObject("J16_Catgirl_VoiceAlertAudio");
            go.transform.SetParent(transform, false);
            _voiceSrc = go.AddComponent<AudioSource>();
            _voiceSrc.playOnAwake = false;
            _voiceSrc.loop = false;
            _voiceSrc.spatialBlend = 0f; // Crisp 2D helmet headset channel!
            _voiceSrc.dopplerLevel = 0f;
            _voiceSrc.priority = 32;
        }

        private bool IsActiveLocalPlayerJ16()
        {
            if (_ac == null || _ac.disabled) return false;
            if (J16Compat035Plugin.EnableCatgirlVoiceAlerts != null && !J16Compat035Plugin.EnableCatgirlVoiceAlerts.Value)
                return false;
            return CombatHUD.i != null && CombatHUD.i.aircraft == _ac;
        }

        public void TriggerAlert(string clipId, int priority, float cooldownSec, float relVolume = 1.0f)
        {
            if (_userMuted || !IsActiveLocalPlayerJ16() || _voiceSrc == null || Time.timeScale < 0.05f) return;
            float now = Time.time;
            if (_cooldownUntil.TryGetValue(clipId, out float until) && now < until) return;
            var bank = IsEnglishMode() ? _clipsEn : _clipsCn;
            if (!bank.TryGetValue(clipId, out var clip) || clip == null)
            {
                var fb = IsEnglishMode() ? _clipsCn : _clipsEn;
                if (!fb.TryGetValue(clipId, out clip) || clip == null) return;
            }

            bool busy = _voiceSrc.isPlaying && now < _playingUntil;
            if (busy && priority >= _playingPriority) return;

            float baseVol = J16Compat035Plugin.CatgirlVoiceVolume != null
                ? Mathf.Clamp01(J16Compat035Plugin.CatgirlVoiceVolume.Value)
                : 0.78f;
            _voiceSrc.Stop();
            _voiceSrc.clip = clip;
            _voiceSrc.volume = Mathf.Clamp01(baseVol * relVolume);
            _voiceSrc.Play();
            _playingPriority = priority;
            _playingUntil = now + clip.length + 0.14f;
            _cooldownUntil[clipId] = now + Mathf.Max(cooldownSec, clip.length + 0.8f);
        }

        // Per-missile ID deduplication: brand-new incoming missile warns promptly (4.5s floor),
        // while the SAME missile already being evaded waits MissileAlertCooldownSec (default 14.0s)!
        public void NotifyMissileWarning(Missile missile = null)
        {
            if (_userMuted || !IsActiveLocalPlayerJ16()) return;
            float now = Time.time;
            float repeatCd = J16Compat035Plugin.MissileAlertCooldownSec != null
                ? Mathf.Clamp(J16Compat035Plugin.MissileAlertCooldownSec.Value, 4.5f, 60f)
                : 14.0f;

            bool isNewMissile = false;
            if (missile != null)
            {
                int mid = missile.GetInstanceID();
                if (!_announcedMissiles.TryGetValue(mid, out float lastAnn) || (now - lastAnn) > 35f)
                {
                    isNewMissile = true;
                    _announcedMissiles[mid] = now;
                    if (_announcedMissiles.Count > 64) _announcedMissiles.Clear();
                }
            }

            if (isNewMissile)
            {
                // Override stale long cooldown ONLY if at least 4.5s have elapsed since last missile voice!
                if (_cooldownUntil.TryGetValue("missile_alert", out float until) && until - now > repeatCd - 4.5f)
                    return;
                _cooldownUntil["missile_alert"] = now - 0.01f;
            }
            TriggerAlert("missile_alert", 0, repeatCd, 0.95f);
        }

        // True edge-triggered radar lock: ONLY speaks when transitioning from clear sky (>15s no pings)
        // OR when a brand-new radar emitter acquires lock, with long RadarLockCooldownSec (default 25s)
        // and softer 0.70x volume! Completely silent while continuously painted by the same radar!
        public void NotifyRadarLock(Unit emitter = null)
        {
            if (_userMuted || !IsActiveLocalPlayerJ16()) return;
            if (J16Compat035Plugin.EnableRadarLockVoice != null && !J16Compat035Plugin.EnableRadarLockVoice.Value)
                return;

            float now = Time.time;
            // Suppress low-priority radar-lock chatter whenever a live missile warning is active!
            var mws = _ac.GetMissileWarningSystem();
            if (mws != null && mws.IsWarning()) { _lastRadarPingTime = now; return; }

            bool wasClearSky = (now - _lastRadarPingTime) > 15.0f;
            _lastRadarPingTime = now;

            bool isNewEmitter = false;
            if (emitter != null)
            {
                int eid = emitter.GetInstanceID();
                if (!_activeRadarEmitters.TryGetValue(eid, out float lastSeen) || (now - lastSeen) > 20.0f)
                    isNewEmitter = true;
                _activeRadarEmitters[eid] = now;
                if (_activeRadarEmitters.Count > 64) _activeRadarEmitters.Clear();
            }

            if (!wasClearSky && !isNewEmitter) return; // Continuous lock from same threat -> stay quiet!

            float lockCd = J16Compat035Plugin.RadarLockCooldownSec != null
                ? Mathf.Clamp(J16Compat035Plugin.RadarLockCooldownSec.Value, 5.0f, 120f)
                : 25.0f;
            TriggerAlert("radar_lock", 2, lockCd, 0.70f);
        }

        private void FixedUpdate()
        {
            if (!IsActiveLocalPlayerJ16() || _ac.rb == null) return;
            float dt = Mathf.Max(Time.fixedDeltaTime, 0.005f);
            Vector3 velW = _ac.rb.linearVelocity;
            if (!_velInit) { _prevVelW = velW; _velInit = true; return; }
            Vector3 aFelt = (velW - _prevVelW) / dt - Physics.gravity;
            _prevVelW = velW;
            float gInst = Vector3.Dot(aFelt, _ac.transform.up) / 9.81f;
            if (!float.IsNaN(gInst) && !float.IsInfinity(gInst))
                _smoothG = Mathf.Lerp(_smoothG, Mathf.Clamp(gInst, -8f, 16f), 0.25f);
        }

        private void Update()
        {
            if (!IsActiveLocalPlayerJ16()) return;

            // Optional in-flight hot-mute toggle key (configured via [CockpitVoice] CatgirlVoiceMuteKey)
            if (Time.timeScale > 0.05f && J16Compat035Plugin.CatgirlVoiceMuteKey != null)
            {
                KeyCode mk = J16Compat035Plugin.CatgirlVoiceMuteKey.Value;
                if (mk != KeyCode.None && Input.GetKeyDown(mk))
                {
                    _userMuted = !_userMuted;
                    if (_userMuted && _voiceSrc != null && _voiceSrc.isPlaying) _voiceSrc.Stop();
                    string msg = IsEnglishMode()
                        ? (_userMuted ? "J-16 Cockpit Voice: MUTED" : "J-16 Cockpit Voice: ACTIVE (English)")
                        : (_userMuted ? "J-16 语音告警: 已静音" : "J-16 语音告警: 已开启 (中文)");
                    try { SceneSingleton<AircraftActionsReport>.i?.ReportText(msg, 2.5f); } catch { }
                }
            }

            // Live mid-flight Chinese <-> English voice pack switch key (default F10, saved to config!)
            if (Time.timeScale > 0.05f && J16Compat035Plugin.VoiceLanguageSwitchKey != null)
            {
                KeyCode sk = J16Compat035Plugin.VoiceLanguageSwitchKey.Value;
                if (sk != KeyCode.None && Input.GetKeyDown(sk))
                {
                    bool nowEn = !IsEnglishMode();
                    if (J16Compat035Plugin.VoiceLanguage != null)
                        J16Compat035Plugin.VoiceLanguage.Value = nowEn ? "English" : "Chinese";
                    _userMuted = false;
                    _cooldownUntil.Remove("lang_switch");
                    _playingPriority = 99;
                    _playingUntil = 0f;
                    TriggerAlert("lang_switch", 1, 0.5f, 0.90f);
                    string msg = nowEn
                        ? $"J-16 Voice: English Tactical ({sk} to switch)"
                        : $"J-16 语音告警: 中文 Gemini 猫娘 ({sk} 切换)";
                    try { SceneSingleton<AircraftActionsReport>.i?.ReportText(msg, 3.0f); } catch { }
                }
            }

            float now = Time.time;
            if (now < _nextScanTime) return;
            _nextScanTime = now + 0.14f;

            // 1. AVIC Boot-Complete Greeting (synced to 4.20s AVIC boot animation!)
            if (!_bootPlayed && (now - _spawnTime) >= 4.25f)
            {
                _bootPlayed = true;
                TriggerAlert("boot_ready", 3, 9999f, 0.88f);
                return;
            }

            bool airborne = _ac.radarAlt > 4.5f && _ac.speed > 45f;
            bool gearStowed = _ac.gearState == LandingGear.GearState.LockedRetracted;

            // 2. Fallback Missile Warning check (passes exact Missile instance for ID dedup!)
            var mws = _ac.GetMissileWarningSystem();
            if (mws != null && mws.IsWarning())
            {
                mws.TryGetNearestIncoming(out Missile incM);
                NotifyMissileWarning(incM);
            }

            // 3. Severe Structural Damage / Eject Warning (P0)
            if (airborne && !_ejectPlayed)
            {
                int brokenParts = 0;
                foreach (var up in J16Compat035Plugin.CollectAllUnitParts(_ac))
                    if (up != null && !up.gameObject.name.Equals("cockpit", StringComparison.OrdinalIgnoreCase) && (up.IsDetached() || up.hitPoints <= 0f))
                        brokenParts++;
                if (brokenParts >= 3)
                {
                    _ejectPlayed = true;
                    TriggerAlert("eject_warning", 0, 15f, 1.0f);
                }
            }

            // 4. Terrain Pull-Up Warning (P0: airborne & rapidly descending toward ground!)
            if (airborne && _ac.rb != null)
            {
                float sinkRate = -_ac.rb.linearVelocity.y;
                float tImpact = sinkRate > 6f ? (_ac.radarAlt / sinkRate) : 99f;
                float twUrg = 0f;
                try
                {
                    var tws = _ac.autopilot != null ? _ac.autopilot.GetTerrainWarningSystem() : null;
                    if (tws != null) twUrg = J16Compat035Plugin.GetField<float>(tws, "Urgency");
                }
                catch { }
                if ((_ac.radarAlt < 240f && tImpact < 2.6f && gearStowed)
                    || (_ac.radarAlt < 90f && sinkRate > 18f && gearStowed)
                    || (twUrg > 0.78f && gearStowed && _ac.radarAlt < 160f))
                {
                    TriggerAlert("pull_up", 0, 5.5f, 1.0f);
                }
            }

            // 5. Hysteresis-Latched Over-G / Stall / High-AoA Warnings (zero dogfight spam!)
            if (airborne && _ac.rb != null)
            {
                Vector3 locV = Quaternion.Inverse(_ac.transform.rotation) * _ac.rb.linearVelocity;
                float aoaDeg = Mathf.Atan2(-locV.y, Mathf.Max(locV.z, 5f)) * Mathf.Rad2Deg;

                if (_smoothG < 6.5f && _smoothG > -2.0f) _overGLatched = false;
                if (aoaDeg < 18.0f) _aoaLatched = false;

                if (gearStowed && _ac.speed < 62f && aoaDeg > 19f)
                    TriggerAlert("stall", 1, 7.5f, 0.90f);
                else if (!_overGLatched && (_smoothG > 9.0f || _smoothG < -3.6f))
                {
                    _overGLatched = true;
                    TriggerAlert("over_g", 1, 10.5f, 0.82f);
                }
                else if (!_aoaLatched && _ac.speed > 85f && aoaDeg > 25.0f)
                {
                    _aoaLatched = true;
                    TriggerAlert("aoa_limit", 2, 12.0f, 0.78f);
                }
            }

            // 6. Bingo Fuel (<22%) & Critical Fuel (<10%) — resets automatically after aerial refueling!
            float fuel = _ac.GetFuelLevel();
            if (fuel > 0.30f) { _bingoPlayed = false; _critFuelPlayed = false; }
            if (airborne && fuel > 0.001f)
            {
                if (fuel < 0.10f && !_critFuelPlayed)
                {
                    _critFuelPlayed = true;
                    TriggerAlert("fuel_critical", 1, 25f, 0.95f);
                }
                else if (fuel < 0.22f && !_bingoPlayed)
                {
                    _bingoPlayed = true;
                    TriggerAlert("bingo_fuel", 2, 50f, 0.85f);
                }
            }

            // 7. 30mm GSh-30-1 Gun Ammo Empty alert
            if (_ac.weaponManager != null && _ac.weaponManager.hardpointSets != null && _ac.weaponManager.hardpointSets.Length > 0)
            {
                var gun = GetComponentInChildren<Gun>(true);
                if (gun != null)
                {
                    int curAmmo = gun.GetCurrentAmmo();
                    if (curAmmo > 5) { _hadGunAmmo = true; _ammoEmptyPlayed = false; }
                    else if (_hadGunAmmo && curAmmo <= 0 && !_ammoEmptyPlayed)
                    {
                        _ammoEmptyPlayed = true;
                        TriggerAlert("ammo_empty", 2, 35f, 0.85f);
                    }
                }
            }
        }
    }

    // =========================================================================
    // 3a. MULTI-SHIP J-16 FLIGHT TACTICAL COORDINATOR (ZERO OVERKILL + DRAG & BAG!)
    //     Shared across all AI J-16s on the same FactionHQ:
    //       * Tracks active missile assignments per enemy target -> eliminates 4-ship overkill waste!
    //       * Deduplicates MCM missile interceptions across the flight -> 1 interceptor per incoming threat!
    //       * Flags any enemy fighter chasing a friendly J-16's (or player's!) 6 o'clock for immediate wingman rescue!
    // =========================================================================
    internal static class J16FlightCoordinator
    {
        private struct ShotRecord
        {
            public float ExpireTime;
            public int ShooterId;
        }

        private static readonly Dictionary<long, List<ShotRecord>> _targetShots = new Dictionary<long, List<ShotRecord>>();
        private static readonly Dictionary<long, float> _mcmLocks = new Dictionary<long, float>();
        private static float _nextPruneTime;

        private static long MakeKey(FactionHQ hq, int unitId)
        {
            int hqId = hq != null ? hq.GetInstanceID() : 0;
            return ((long)hqId << 32) ^ (uint)unitId;
        }

        private static void PruneIfNeeded(float now)
        {
            if (now < _nextPruneTime) return;
            _nextPruneTime = now + 4.0f;
            var deadKeys = new List<long>();
            foreach (var kv in _targetShots)
            {
                kv.Value.RemoveAll(r => r.ExpireTime <= now);
                if (kv.Value.Count == 0) deadKeys.Add(kv.Key);
            }
            for (int i = 0; i < deadKeys.Count; i++) _targetShots.Remove(deadKeys[i]);

            var deadMcm = new List<long>();
            foreach (var kv in _mcmLocks)
                if (kv.Value <= now) deadMcm.Add(kv.Key);
            for (int i = 0; i < deadMcm.Count; i++) _mcmLocks.Remove(deadMcm[i]);
        }

        public static int GetActiveAssignedCount(FactionHQ hq, int targetUnitId, float now)
        {
            PruneIfNeeded(now);
            long k = MakeKey(hq, targetUnitId);
            if (!_targetShots.TryGetValue(k, out var list) || list == null) return 0;
            int cnt = 0;
            for (int i = 0; i < list.Count; i++)
                if (list[i].ExpireTime > now) cnt++;
            return cnt;
        }

        public static void RegisterShot(FactionHQ hq, int targetUnitId, int shooterId, float ttlSec)
        {
            float now = Time.time;
            long k = MakeKey(hq, targetUnitId);
            if (!_targetShots.TryGetValue(k, out var list))
            {
                list = new List<ShotRecord>(4);
                _targetShots[k] = list;
            }
            list.Add(new ShotRecord { ExpireTime = now + ttlSec, ShooterId = shooterId });
        }

        public static bool TryClaimMcmIntercept(FactionHQ hq, int enemyMissileId, float lockSec)
        {
            float now = Time.time;
            PruneIfNeeded(now);
            long k = MakeKey(hq, enemyMissileId);
            if (_mcmLocks.TryGetValue(k, out float until) && until > now)
                return false;
            _mcmLocks[k] = now + lockSec;
            return true;
        }
    }

    // =========================================================================
    // 3b. J-16 GOD-BOSS / APEX PLAAF ACE AI CONTROLLER + HARMONY COMBAT HOOKS
    //     Scoped 100% EXCLUSIVELY to AI-flown J16_StrikeFlanker (aircraft.Player == null)!
    //     100% compatible with C-31F native AI aerial refueling!
    //     All advanced/cheat systems are independently configurable in com.j16.compat035.cfg!
    // =========================================================================
    public sealed class J16ApexAceAiController : MonoBehaviour
    {
        private Aircraft _ac;
        internal float LastSalvoBoostTime = -99f;
        internal float IrChopUntil = -99f;
        internal float LastCmBurstTime = -99f;
        internal float LastJamPulseTime = -99f;
        internal int CrankSign = 1;
        internal float NextCrankFlipTime;
        internal bool ActiveCombatManeuver;

        // Multi-ship Zero-Overkill, WSO Air/SEAD/Anti-Ship, MCM, Cobra Reversal & DRFM state
        private float _nextWsoScanTime;
        private float _nextStrikeScanTime;
        private float _nextFlareRefillTime;
        private float _nextRearmCheckTime;
        private float _lastWsoLaunchTime = -99f;
        private float _lastStrikeLaunchTime = -99f;
        private float _lastMcmLaunchTime = -99f;
        private float _lastBossGunBurstTime = -99f;

        // Pugachev's Cobra Reversal (6 o'clock overshoot counter-kill!) state
        private bool _cobraActive;
        private float _cobraStartTime = -99f;
        private float _cobraCooldownUntil = -99f;
        private Aircraft _cobraTarget;
        private Vector3 _cobraInitFwd;
        private Vector3 _cobraPitchAxis;

        // Standoff SEAD / Anti-Ship break-off vector
        private bool _hasStandoffBreakoff;
        private Vector3 _standoffThreatPos;
        private float _standoffBreakoffUntil = -99f;

        private readonly Dictionary<int, float> _banditLaunchCooldown = new Dictionary<int, float>();
        private readonly Dictionary<int, float> _surfaceLaunchCooldown = new Dictionary<int, float>();
        private readonly Dictionary<int, float> _mcmThreatCooldown = new Dictionary<int, float>();
        private readonly Dictionary<int, float> _stationEmptySince = new Dictionary<int, float>();
        private readonly HashSet<int> _drfmRolledMissiles = new HashSet<int>();
        private readonly HashSet<int> _seenMissileIds = new HashSet<int>();
        private readonly List<Aircraft> _hostileCache = new List<Aircraft>(16);
        private readonly List<Aircraft> _friendlyCache = new List<Aircraft>(16);
        private readonly List<Missile> _incomingMissilesCache = new List<Missile>(24);
        private readonly List<float> _incomingDistSqBuf = new List<float>(24);
        private readonly List<(Unit unit, int priority, float dist)> _surfaceTargetsCache = new List<(Unit, int, float)>(32);

        // Shared battlefield active-missile snapshot refreshed ONCE per 0.08s across ALL AI J-16s (v15.13 Perf!)
        private static readonly List<Missile> _globalActiveMissiles = new List<Missile>(64);
        private static float _globalMissilesUpdatedAt = -99f;
        private static List<Missile> GetGlobalActiveMissiles()
        {
            float now = Time.time;
            if (now - _globalMissilesUpdatedAt >= 0.08f || now < _globalMissilesUpdatedAt)
            {
                _globalMissilesUpdatedAt = now;
                _globalActiveMissiles.Clear();
                var allUnits = UnitRegistry.allUnits;
                if (allUnits != null)
                {
                    for (int i = 0; i < allUnits.Count; i++)
                        if (allUnits[i] is Missile ms && ms != null && !ms.disabled)
                            _globalActiveMissiles.Add(ms);
                }
            }
            return _globalActiveMissiles;
        }

        private float _nextTacticalBrainTime;
        private Missile _cachedThreat;
        private float _cachedThreatDist = 99999f;
        private float _cachedThreatTti  = 99f;

        private void Awake()
        {
            _ac = GetComponent<Aircraft>();
            CrankSign = (GetInstanceID() & 1) == 0 ? 1 : -1;
        }

        internal static int GetAiTierLevel()
        {
            string val = J16Compat035Plugin.AceAiTier != null ? (J16Compat035Plugin.AceAiTier.Value ?? "GodBoss") : "GodBoss";
            if (val.Equals("Off", StringComparison.OrdinalIgnoreCase)) return 0;
            if (val.Equals("Veteran", StringComparison.OrdinalIgnoreCase)) return 1;
            if (val.Equals("ApexAce", StringComparison.OrdinalIgnoreCase)) return 2;
            return 3; // GodBoss (customizable via [AI_Features] & [AI_Tuning]!)
        }

        internal static bool FeatureOn(BepInEx.Configuration.ConfigEntry<bool> entry, bool defaultVal = true)
            => entry != null ? entry.Value : defaultVal;

        internal static bool IsBossCheatActive(BepInEx.Configuration.ConfigEntry<bool> entry)
            => GetAiTierLevel() >= 3 && FeatureOn(entry, true);

        internal static bool IsEligibleAiJ16(Aircraft ac)
        {
            if (ac == null || ac.disabled) return false;
            if (ac.definition == null || ac.definition.jsonKey != J16Compat035Plugin.AircraftKey) return false;
            if (ac.Player != null) return false; // NEVER interfere with human player!
            if (CombatHUD.i != null && CombatHUD.i.aircraft == ac) return false;
            if (GetAiTierLevel() <= 0) return false;

            // Optional faction scope filter: All / FriendlyOnly / EnemyOnly
            string scope = J16Compat035Plugin.AiScope != null ? (J16Compat035Plugin.AiScope.Value ?? "All") : "All";
            if (!scope.Equals("All", StringComparison.OrdinalIgnoreCase) && CombatHUD.i != null && CombatHUD.i.aircraft != null)
            {
                var playerHq = CombatHUD.i.aircraft.NetworkHQ;
                if (playerHq != null && ac.NetworkHQ != null)
                {
                    bool isFriendly = (ac.NetworkHQ == playerHq);
                    if (scope.Equals("FriendlyOnly", StringComparison.OrdinalIgnoreCase) && !isFriendly) return false;
                    if (scope.Equals("EnemyOnly", StringComparison.OrdinalIgnoreCase) && isFriendly) return false;
                }
            }
            return true;
        }

        internal bool ShouldYieldForRefuelOrLanding()
        {
            if (_ac == null) return true;
            if (_ac.gearState != LandingGear.GearState.LockedRetracted) return true;
            var port = _ac.GetComponent<J16RefuelPortV1>();
            var mws = _ac.GetMissileWarningSystem();
            bool incoming = mws != null && mws.IsWarning();
            bool needsFuel = J16Compat035Plugin.GetField<bool>(_ac, "needsFuel");
            if (!incoming && ((port != null && port.AutomaticOpen) || needsFuel || _ac.GetFuelLevel() < 0.20f))
                return true;
            return false;
        }

        private void Start()
        {
            if (!IsEligibleAiJ16(_ac)) return;
            int tier = GetAiTierLevel();
            _ac.skill   = tier >= 2 ? 1.0f : Mathf.Max(_ac.skill, 0.88f);
            _ac.bravery = tier >= 2 ? 1.0f : Mathf.Max(_ac.bravery, 0.85f);
        }

        private void RefreshAircraftSituationalPicture()
        {
            _hostileCache.Clear();
            _friendlyCache.Clear();
            if (_ac == null || _ac.NetworkHQ == null) return;
            var allAc = UnitRegistry.allAircraft;
            if (allAc == null) return;
            for (int i = 0; i < allAc.Count; i++)
            {
                var cand = allAc[i];
                if (cand == null || cand == _ac || cand.disabled || cand.NetworkHQ == null) continue;
                if (cand.radarAlt < 1.5f && cand.speed < 15f) continue;
                if (cand.NetworkHQ == _ac.NetworkHQ) _friendlyCache.Add(cand);
                else _hostileCache.Add(cand);
            }
        }

        // Drag & Bag Six-Saver: returns true if this hostile bandit is actively chasing ANY friendly aircraft's 6 o'clock!
        private bool IsBanditChasingFriendlySix(Aircraft bandit)
        {
            if (bandit == null || bandit.disabled || _friendlyCache.Count == 0) return false;
            Vector3 bPos = bandit.GlobalPosition().AsVector3();
            Vector3 bFwd = bandit.transform.forward;
            for (int i = 0; i < _friendlyCache.Count; i++)
            {
                var fr = _friendlyCache[i];
                if (fr == null || fr.disabled) continue;
                Vector3 frPos = fr.GlobalPosition().AsVector3();
                Vector3 frToB = bPos - frPos;
                float dSq = frToB.sqrMagnitude;
                if (dSq > 3600f * 3600f || dSq < 80f * 80f) continue;
                float d = Mathf.Sqrt(dSq);
                // Bandit is behind friendly tail & pointing at friendly!
                if (Vector3.Dot(-fr.transform.forward, frToB / d) > 0.62f
                    && Vector3.Dot(bFwd, -frToB / d) > 0.78f)
                    return true;
            }
            return false;
        }

        private Missile FindMostUrgentIncomingMissile(out float dist, out float tti)
        {
            float bestDist = 99999f;
            tti = 99f;
            _incomingMissilesCache.Clear();
            var mws = _ac.GetMissileWarningSystem();

            Missile best = null;
            _seenMissileIds.Clear();

            void ConsiderMissile(Missile m)
            {
                if (m == null || m.disabled) return;
                if (!_seenMissileIds.Add(m.GetInstanceID())) return;
                if (m.owner == _ac) return;
                if (m.NetworkHQ != null && _ac.NetworkHQ != null && m.NetworkHQ == _ac.NetworkHQ) return;

                var tgt = J16Compat035Plugin.GetField<Unit>(m, "target");
                Vector3 toMe = _ac.GlobalPosition() - m.GlobalPosition();
                float d = toMe.magnitude;
                if (d > 14000f) return;

                bool aimedAtMe = (tgt == _ac);
                if (!aimedAtMe && tgt == null && m.rb != null && d < 5500f)
                {
                    Vector3 mVel = m.rb.linearVelocity;
                    if (mVel.sqrMagnitude > 10000f && Vector3.Dot(mVel.normalized, toMe / Mathf.Max(d, 1f)) > 0.92f)
                        aimedAtMe = true;
                }
                if (!aimedAtMe) return;

                _incomingMissilesCache.Add(m);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = m;
                }
            }

            if (mws != null)
            {
                if (mws.TryGetNearestIncoming(out Missile m0)) ConsiderMissile(m0);
                var km = J16Compat035Plugin.GetField<List<Missile>>(mws, "knownMissiles");
                if (km != null) for (int i = 0; i < km.Count; i++) ConsiderMissile(km[i]);
                var um = J16Compat035Plugin.GetField<List<Missile>>(mws, "unknownMissiles");
                if (um != null) for (int i = 0; i < um.Count; i++) ConsiderMissile(um[i]);
            }

            var activeMissiles = GetGlobalActiveMissiles();
            for (int i = 0; i < activeMissiles.Count; i++)
                ConsiderMissile(activeMissiles[i]);

            dist = bestDist;
            if (best != null)
            {
                float closing = Mathf.Max(best.speed + _ac.speed * 0.35f, 340f);
                tti = bestDist / closing;
            }
            return best;
        }

        private void RunBossMcmInterception()
        {
            if (!FeatureOn(J16Compat035Plugin.AiEnableMcmInterception, true)) return;
            float now = Time.time;
            if (_incomingMissilesCache.Count == 0 || _ac.weaponStations == null || _ac.weaponStations.Count == 0)
                return;

            Vector3 myPos = _ac.GlobalPosition().AsVector3();
            Vector3 myFwd = _ac.transform.forward;
            bool useFlightDedup = FeatureOn(J16Compat035Plugin.AiEnableFlightZeroOverkill, true);

            // Zero-GC in-place insertion sort by squared distance (replaces closure lambda Sort!)
            _incomingDistSqBuf.Clear();
            int mCnt = _incomingMissilesCache.Count;
            for (int i = 0; i < mCnt; i++)
            {
                var mi = _incomingMissilesCache[i];
                _incomingDistSqBuf.Add(mi != null ? (mi.GlobalPosition().AsVector3() - myPos).sqrMagnitude : float.MaxValue);
            }
            for (int i = 1; i < mCnt; i++)
            {
                var km = _incomingMissilesCache[i];
                float kd = _incomingDistSqBuf[i];
                int j = i - 1;
                while (j >= 0 && _incomingDistSqBuf[j] > kd)
                {
                    _incomingMissilesCache[j + 1] = _incomingMissilesCache[j];
                    _incomingDistSqBuf[j + 1] = _incomingDistSqBuf[j];
                    j--;
                }
                _incomingMissilesCache[j + 1] = km;
                _incomingDistSqBuf[j + 1] = kd;
            }

            // 1. REAL MISSILE-COUNTER-MISSILE (MCM 对弹拦截) with Flight-Wide Deduplication!
            if (now - _lastMcmLaunchTime >= 0.32f)
            {
                for (int i = 0; i < _incomingMissilesCache.Count && i < 6; i++)
                {
                    var threat = _incomingMissilesCache[i];
                    if (threat == null || threat.disabled) continue;
                    int mid = threat.GetInstanceID();
                    if (_mcmThreatCooldown.TryGetValue(mid, out float cdUntil) && now < cdUntil) continue;

                    Vector3 toM = threat.GlobalPosition() - _ac.GlobalPosition();
                    float dist = toM.magnitude;
                    if (dist < 620f || dist > 11500f) continue;
                    if (Vector3.Angle(myFwd, toM / dist) > 112f) continue;

                    if (useFlightDedup && !J16FlightCoordinator.TryClaimMcmIntercept(_ac.NetworkHQ, mid, 4.5f))
                        continue;

                    WeaponStation mcmSt = PickBestAirToAirStation(dist, forMcm: true);
                    if (mcmSt == null) break;

                    try
                    {
                        mcmSt.LaunchMount(_ac, threat, threat.GlobalPosition());
                        _lastMcmLaunchTime = now;
                        _mcmThreatCooldown[mid] = now + 4.5f;
                        if (_mcmThreatCooldown.Count > 128) _mcmThreatCooldown.Clear();
                        break;
                    }
                    catch { }
                }
            }

            // 2. CLOSE-IN 30mm GSh-30-1 CIWS POINT-DEFENSE MCM (shoots down incoming missiles inside 1.55 km!)
            if (now - _lastBossGunBurstTime >= 0.10f)
            {
                var closestM = _incomingMissilesCache[0];
                if (closestM != null && !closestM.disabled && closestM.rb != null)
                {
                    Vector3 rel = closestM.GlobalPosition() - _ac.GlobalPosition();
                    float dist = rel.magnitude;
                    if (dist > 180f && dist < 1550f)
                    {
                        float tof = dist / 890f;
                        Vector3 relVel = closestM.rb.linearVelocity - (_ac.rb != null ? _ac.rb.linearVelocity : Vector3.zero);
                        Vector3 lead = rel + relVel * tof;
                        if (Vector3.Angle(myFwd, lead.normalized) < 16f)
                        {
                            Fire30mmAt(closestM, now);
                        }
                    }
                }
            }
        }

        private void Fire30mmAt(Unit target, float now)
        {
            if (target == null || _ac.weaponStations == null) return;
            for (int s = 0; s < _ac.weaponStations.Count; s++)
            {
                var ws = _ac.weaponStations[s];
                if (ws == null || ws.WeaponInfo == null || !ws.WeaponInfo.gun || ws.Ammo <= 0) continue;
                try { ws.Fire(_ac, target); _lastBossGunBurstTime = now; } catch { }
                break;
            }
        }

        private void RunBossInFlightTacticalRearm()
        {
            if (!IsBossCheatActive(J16Compat035Plugin.AiEnableInFlightAmmoReload)) return;
            float now = Time.time;
            if (now < _nextRearmCheckTime || _ac.weaponStations == null) return;
            _nextRearmCheckTime = now + 1.0f;

            float reloadDelay = J16Compat035Plugin.AiInFlightReloadCooldownSec != null
                ? Mathf.Clamp(J16Compat035Plugin.AiInFlightReloadCooldownSec.Value, 2.0f, 60f)
                : 7.5f;

            for (int i = 0; i < _ac.weaponStations.Count; i++)
            {
                var ws = _ac.weaponStations[i];
                if (ws == null || ws.WeaponInfo == null) continue;
                bool eligible = ws.WeaponInfo.gun || IsAirToAirMissileStation(ws) || ClassifyStrikeStation(ws) != StrikeClass.None;
                if (!eligible) continue;

                if (ws.Ammo <= 0)
                {
                    if (!_stationEmptySince.TryGetValue(i, out float emptyAt))
                        _stationEmptySince[i] = now;
                    else if (now - emptyAt >= reloadDelay)
                    {
                        _stationEmptySince.Remove(i);
                        try { ws.Rearm(Mathf.Max(ws.FullAmmo, 2)); } catch { }
                    }
                }
                else
                {
                    _stationEmptySince.Remove(i);
                }
            }
        }

        private void RunBossDrfmDefense(Missile threat, float dist, float tti)
        {
            if (threat == null || _ac == null) return;
            float now = Time.time;

            if (IsBossCheatActive(J16Compat035Plugin.AiEnableInfiniteFlares)
                && _ac.countermeasureManager != null && now >= _nextFlareRefillTime)
            {
                _nextFlareRefillTime = now + 3.0f;
                try
                {
                    if (_ac.countermeasureManager.GetFlareAmmoProportion() < 0.50f)
                        _ac.countermeasureManager.SetFlareAmmoProportion(_ac, 1.0f);
                }
                catch { }
            }

            if (_ac.countermeasureManager != null && dist < 2200f)
            {
                if (now - LastJamPulseTime >= 0.35f
                    && _ac.countermeasureManager.TryGetRadarJammer(out RadarJammer jam) && jam != null)
                {
                    LastJamPulseTime = now;
                    try { jam.Fire(); } catch { }
                }
                if (now - LastCmBurstTime >= 0.32f)
                {
                    LastCmBurstTime = now;
                    try
                    {
                        _ac.countermeasureManager.PopFlares();
                        _ac.countermeasureManager.DeployCountermeasure(_ac);
                    }
                    catch { }
                }
            }

            // Configurable KLJ-7A / KG800 DRFM Terminal Seeker Spoof (set DrfmSpoofChance = 0.0 for pure hardcore!)
            float spoofChance = GetAiTierLevel() >= 3 && J16Compat035Plugin.AiDrfmSpoofChance != null
                ? Mathf.Clamp(J16Compat035Plugin.AiDrfmSpoofChance.Value, 0f, 0.98f)
                : 0f;

            if (spoofChance > 0.005f && dist < 780f && dist > 130f && _ac.speed > 85f)
            {
                int mid = threat.GetInstanceID();
                if (_drfmRolledMissiles.Add(mid))
                {
                    if (_drfmRolledMissiles.Count > 192) _drfmRolledMissiles.Clear();
                    if (UnityEngine.Random.value < spoofChance)
                    {
                        try
                        {
                            Vector3 toMe = (_ac.GlobalPosition() - threat.GlobalPosition()).normalized;
                            Vector3 side = Vector3.Cross(toMe, Vector3.up);
                            if (side.sqrMagnitude < 0.05f) side = _ac.transform.right;
                            side.Normalize();
                            if (UnityEngine.Random.value < 0.5f) side = -side;
                            GlobalPosition decoyPt = _ac.GlobalPosition() + (side * 185f + Vector3.up * 85f);
                            threat.SetTarget(null);
                            threat.SetAimpoint(decoyPt, Vector3.zero);
                            var skr = J16Compat035Plugin.GetField<MissileSeeker>(threat, "seeker");
                            if (skr != null)
                                J16Compat035Plugin.SetField(skr, "targetUnit", (Unit)null);
                        }
                        catch { }
                    }
                }
            }
        }

        // =====================================================================
        // WSO AIR-TO-AIR FIRE CONTROL WITH MULTI-SHIP ZERO-OVERKILL & SIX-SAVER!
        // =====================================================================
        private void RunBossWsoMultiTargetFireControl()
        {
            float now = Time.time;
            if (now < _nextWsoScanTime || _ac.weaponStations == null || _ac.weaponStations.Count == 0) return;
            _nextWsoScanTime = now + 0.30f;

            RefreshAircraftSituationalPicture();
            if (_hostileCache.Count == 0) return;

            bool useZeroOverkill = FeatureOn(J16Compat035Plugin.AiEnableFlightZeroOverkill, true);
            int maxFlightCap = J16Compat035Plugin.AiMaxMissilesPerTargetFlight != null
                ? Mathf.Clamp(J16Compat035Plugin.AiMaxMissilesPerTargetFlight.Value, 1, 6)
                : 2;

            Vector3 myPos = _ac.GlobalPosition().AsVector3();
            Vector3 myFwd = _ac.transform.forward;

            // Priority sort: (1) Drag & Bag six-saver rescuing a friendly under attack, (2) Unassigned targets (Zero Overkill!), (3) Closest threat!
            _hostileCache.Sort((a, b) =>
            {
                float sa = (a.GlobalPosition().AsVector3() - myPos).magnitude;
                float sb = (b.GlobalPosition().AsVector3() - myPos).magnitude;
                if (useZeroOverkill)
                {
                    if (IsBanditChasingFriendlySix(a)) sa -= 9500f;
                    if (IsBanditChasingFriendlySix(b)) sb -= 9500f;
                    sa += J16FlightCoordinator.GetActiveAssignedCount(_ac.NetworkHQ, a.GetInstanceID(), now) * 7500f;
                    sb += J16FlightCoordinator.GetActiveAssignedCount(_ac.NetworkHQ, b.GetInstanceID(), now) * 7500f;
                }
                return sa.CompareTo(sb);
            });

            // 1. Multi-Target Full-Hemisphere LOAL Off-Boresight AAM Salvo (with Flight Zero-Overkill!)
            if (now - _lastWsoLaunchTime >= 0.48f)
            {
                // Pass 0: strictly prefer bandits below Zero-Overkill cap; Pass 1 fallback only if close emergency < 4.5 km!
                for (int pass = 0; pass < 2; pass++)
                {
                    bool launched = false;
                    for (int i = 0; i < _hostileCache.Count && i < 8; i++)
                    {
                        var bandit = _hostileCache[i];
                        if (bandit == null || bandit.disabled) continue;
                        int bid = bandit.GetInstanceID();
                        if (_banditLaunchCooldown.TryGetValue(bid, out float cdUntil) && now < cdUntil) continue;

                        Vector3 toB = bandit.GlobalPosition() - _ac.GlobalPosition();
                        float dist = toB.magnitude;
                        if (dist < 460f || dist > 42000f) continue;

                        if (useZeroOverkill)
                        {
                            int flightAssigned = J16FlightCoordinator.GetActiveAssignedCount(_ac.NetworkHQ, bid, now);
                            if (pass == 0 && flightAssigned >= maxFlightCap) continue;
                            if (pass == 1 && (dist > 4500f || flightAssigned >= maxFlightCap + 1)) continue;
                        }
                        else if (pass == 1) break;

                        float offBoreDeg = Vector3.Angle(myFwd, toB / dist);
                        float maxCone = dist < 14000f ? 105f : 68f;
                        if (offBoreDeg > maxCone) continue;

                        WeaponStation bestSt = PickBestAirToAirStation(dist, forMcm: false);
                        if (bestSt == null) break;

                        try
                        {
                            bestSt.LaunchMount(_ac, bandit, bandit.GlobalPosition());
                            _lastWsoLaunchTime = now;
                            _banditLaunchCooldown[bid] = now + (dist < 7000f ? 3.2f : 4.6f);
                            if (_banditLaunchCooldown.Count > 128) _banditLaunchCooldown.Clear();
                            if (useZeroOverkill)
                                J16FlightCoordinator.RegisterShot(_ac.NetworkHQ, bid, GetInstanceID(), dist < 8000f ? 5.5f : 8.5f);
                            launched = true;
                            break;
                        }
                        catch { }
                    }
                    if (launched) break;
                }
            }

            // 2. Boss 30mm GSh-30-1 Auto-Sniper Gunner (accurate 890 m/s lead bursts inside 1.9 km & 8 deg!)
            if (now - _lastBossGunBurstTime >= 0.11f)
            {
                // Prefer Cobra Reversal target if in Phase 2 snap-shot, otherwise closest bandit!
                Aircraft gunTarget = (_cobraActive && _cobraTarget != null && !_cobraTarget.disabled) ? _cobraTarget : _hostileCache[0];
                if (gunTarget != null && !gunTarget.disabled && gunTarget.rb != null)
                {
                    Vector3 relPos = gunTarget.GlobalPosition() - _ac.GlobalPosition();
                    float dist = relPos.magnitude;
                    if (dist > 120f && dist < 1900f)
                    {
                        float tof = dist / 890f;
                        Vector3 relVel = gunTarget.rb.linearVelocity - (_ac.rb != null ? _ac.rb.linearVelocity : Vector3.zero);
                        Vector3 leadVec = relPos + relVel * tof + 0.5f * Vector3.up * (9.81f * tof * tof);
                        if (Vector3.Angle(myFwd, leadVec.normalized) < 8.5f)
                            Fire30mmAt(gunTarget, now);
                    }
                }
            }
        }

        // =====================================================================
        // REAR-WSO INTELLIGENT STANDOFF SEAD / ANTI-SHIP / PRECISION GROUND AI!
        //   * Prioritizes Enemy SAM Radar Sites (SEAD) -> Warships (Anti-Ship) -> Ground Armor/Structures
        //   * Fires multi-target salvos from SAFE outside-SAM range (14-48 km) w/ Flight Zero-Overkill!
        //   * Automatically initiates standoff break-off away from enemy SAMs/CIWS after launch!
        // =====================================================================
        private enum StrikeClass { None, SeadArm, AntiShip, StandoffPrecision }

        private static StrikeClass ClassifyStrikeStation(WeaponStation ws)
        {
            if (ws == null || ws.WeaponInfo == null) return StrikeClass.None;
            var wi = ws.WeaponInfo;
            if (wi.gun || wi.cargo || wi.troops || wi.jammer) return StrikeClass.None;
            if (!wi.missile && !wi.glideBomb && !wi.bomb) return StrikeClass.None;
            if (IsAirToAirMissileStation(ws)) return StrikeClass.None;

            string wn = ((wi.weaponName ?? "") + " " + (wi.shortName ?? "")).ToLowerInvariant();
            if (wi.effectiveness.antiRadar >= 0.25f || wn.Contains("arm1") || wn.Contains("yj-91") || wn.Contains("yj91")
                || wn.Contains("kh-31") || wn.Contains("harm") || wn.Contains("anti-rad"))
                return StrikeClass.SeadArm;

            if (wn.Contains("ashm") || wn.Contains("yj-12") || wn.Contains("yj12") || wn.Contains("yj-15") || wn.Contains("yj15")
                || wn.Contains("yj-18") || wn.Contains("yj18") || wn.Contains("yj-20") || wn.Contains("yj20")
                || wn.Contains("cm-401") || wn.Contains("cm401") || wn.Contains("anti-ship"))
                return StrikeClass.AntiShip;

            if (wi.glideBomb || wi.missile || wi.effectiveness.antiSurface >= 0.15f
                || wn.Contains("kd-88") || wn.Contains("kd88") || wn.Contains("kh-38") || wn.Contains("kh38")
                || wn.Contains("ls-6") || wn.Contains("gb250") || wn.Contains("gb500") || wn.Contains("gb6")
                || wn.Contains("agm") || wn.Contains("cruise") || wn.Contains("pab"))
                return StrikeClass.StandoffPrecision;

            return StrikeClass.None;
        }

        private static bool IsRadarOrSamUnit(Unit u)
        {
            if (u == null) return false;
            string un = (u.unitName ?? u.name ?? "").ToLowerInvariant();
            if (un.Contains("sam") || un.Contains("radar") || un.Contains("spaag") || un.Contains("strato")
                || un.Contains("boltstrike") || un.Contains("sentry") || un.Contains("s400") || un.Contains("hq9")
                || un.Contains("ciws") || un.Contains("aa"))
                return true;
            return u.GetComponentInChildren<Radar>(false) != null;
        }

        private void RunBossWsoStrikeAndSead()
        {
            if (!FeatureOn(J16Compat035Plugin.AiEnableWsoStrikeAndSead, true)) return;
            float now = Time.time;
            if (now < _nextStrikeScanTime || _ac.weaponStations == null || _ac.weaponStations.Count == 0) return;
            _nextStrikeScanTime = now + 0.85f;
            if (now - _lastStrikeLaunchTime < 1.15f) return;

            // Quick check: do we even have any loaded standoff strike/SEAD/Anti-Ship station ready?
            bool hasSead = false, hasAshm = false, hasPrecision = false;
            for (int i = 0; i < _ac.weaponStations.Count; i++)
            {
                var ws = _ac.weaponStations[i];
                if (ws == null || ws.Ammo <= 0 || !ws.Ready()) continue;
                var sc = ClassifyStrikeStation(ws);
                if (sc == StrikeClass.SeadArm) hasSead = true;
                else if (sc == StrikeClass.AntiShip) hasAshm = true;
                else if (sc == StrikeClass.StandoffPrecision) hasPrecision = true;
            }
            if (!hasSead && !hasAshm && !hasPrecision) return;

            // Don't distract WSO with ground strike while in a close-in < 6 km air dogfight!
            if (_hostileCache.Count > 0 && _hostileCache[0] != null
                && (_hostileCache[0].GlobalPosition() - _ac.GlobalPosition()).sqrMagnitude < 6000f * 6000f)
                return;

            var allUnits = UnitRegistry.allUnits;
            if (allUnits == null || _ac.NetworkHQ == null) return;

            _surfaceTargetsCache.Clear();
            Vector3 myPos = _ac.GlobalPosition().AsVector3();
            Vector3 myFwd = _ac.transform.forward;

            for (int i = 0; i < allUnits.Count; i++)
            {
                var u = allUnits[i];
                if (u == null || u.disabled || u.NetworkHQ == null || u.NetworkHQ == _ac.NetworkHQ) continue;
                if (u is Aircraft || u is Missile) continue;
                if (!(u is Ship) && !(u is GroundVehicle) && !(u is Building)) continue;

                Vector3 rel = u.GlobalPosition().AsVector3() - myPos;
                float dist = rel.magnitude;
                if (dist < 4500f || dist > 52000f) continue; // Keep safe standoff envelope!
                if (Vector3.Angle(myFwd, rel / dist) > 64f) continue;

                bool isShip = u is Ship;
                bool isSam  = IsRadarOrSamUnit(u);
                int prio = 0;
                if (isSam && (hasSead || hasPrecision)) prio = 300;        // Tier 1: SEAD SAM / Radar elimination!
                else if (isShip && (hasAshm || hasPrecision || hasSead)) prio = 260; // Tier 2: Enemy Warships!
                else if ((u is GroundVehicle) && hasPrecision) prio = 140; // Tier 3: Armored convoys
                else if ((u is Building) && hasPrecision && dist < 32000f) prio = 90;
                else continue;

                _surfaceTargetsCache.Add((u, prio, dist));
            }
            if (_surfaceTargetsCache.Count == 0) return;

            bool useZeroOverkill = FeatureOn(J16Compat035Plugin.AiEnableFlightZeroOverkill, true);
            int baseCap = J16Compat035Plugin.AiMaxMissilesPerTargetFlight != null
                ? Mathf.Clamp(J16Compat035Plugin.AiMaxMissilesPerTargetFlight.Value, 1, 6)
                : 2;

            _surfaceTargetsCache.Sort((a, b) =>
            {
                float scoreA = a.priority * 100f - a.dist * 0.1f;
                float scoreB = b.priority * 100f - b.dist * 0.1f;
                return scoreB.CompareTo(scoreA);
            });

            for (int i = 0; i < _surfaceTargetsCache.Count && i < 10; i++)
            {
                var (tgt, prio, dist) = _surfaceTargetsCache[i];
                int tid = tgt.GetInstanceID();
                if (_surfaceLaunchCooldown.TryGetValue(tid, out float cdUntil) && now < cdUntil) continue;

                bool isShip = tgt is Ship;
                bool isSam  = prio >= 300;
                int cap = isShip ? Mathf.Max(baseCap * 2, 4) : baseCap;
                if (useZeroOverkill && J16FlightCoordinator.GetActiveAssignedCount(_ac.NetworkHQ, tid, now) >= cap)
                    continue;

                // Pick ideal matching standoff weapon station (ARM for SAM, YJ-12/AShM for Ship, KD-88/LS-6/KH-38 for Ground!)
                WeaponStation bestWs = null;
                int bestScore = -999;
                for (int s = 0; s < _ac.weaponStations.Count; s++)
                {
                    var ws = _ac.weaponStations[s];
                    if (ws == null || ws.Ammo <= 0 || !ws.Ready()) continue;
                    var sc = ClassifyStrikeStation(ws);
                    if (sc == StrikeClass.None) continue;

                    float maxR = ws.WeaponInfo != null && ws.WeaponInfo.targetRequirements.maxRange > 2000f
                        ? Mathf.Min(ws.WeaponInfo.targetRequirements.maxRange * 1.15f, 52000f)
                        : (sc == StrikeClass.AntiShip || sc == StrikeClass.SeadArm ? 46000f : 32000f);
                    if (dist > maxR) continue;
                    if (ws.WeaponInfo != null && ws.WeaponInfo.glideBomb && _ac.radarAlt < 900f && dist > 16000f) continue;

                    int score = 0;
                    if (isSam)       score = sc == StrikeClass.SeadArm ? 150 : (sc == StrikeClass.StandoffPrecision ? 95 : 40);
                    else if (isShip) score = sc == StrikeClass.AntiShip ? 150 : (sc == StrikeClass.StandoffPrecision ? 105 : 70);
                    else             score = sc == StrikeClass.StandoffPrecision ? 140 : (sc == StrikeClass.AntiShip ? 60 : 30);
                    if (score > bestScore) { bestScore = score; bestWs = ws; }
                }
                if (bestWs == null) continue;

                try
                {
                    bestWs.LaunchMount(_ac, tgt, tgt.GlobalPosition());
                    _lastStrikeLaunchTime = now;
                    _surfaceLaunchCooldown[tid] = now + (isShip ? 6.0f : 12.0f);
                    if (_surfaceLaunchCooldown.Count > 128) _surfaceLaunchCooldown.Clear();
                    if (useZeroOverkill)
                        J16FlightCoordinator.RegisterShot(_ac.NetworkHQ, tid, GetInstanceID(), 18.0f);

                    // After firing standoff SEAD / Anti-Ship salvo within 22 km, initiate smart standoff break-off away from SAMs/CIWS!
                    if ((isSam || isShip) && dist < 24000f)
                    {
                        _hasStandoffBreakoff = true;
                        _standoffThreatPos = tgt.GlobalPosition().AsVector3();
                        _standoffBreakoffUntil = now + 9.5f;
                    }
                    break;
                }
                catch { }
            }
        }

        // =====================================================================
        // TRUE WVR PUGACHEV'S COBRA REVERSAL (82-DEG OVER-SHOOT COUNTER-KILL!)
        //   Triggers when an enemy fighter closes fast on our 6 o'clock (< 1.38 km):
        //     * Phase 1 (0.00..1.05s): Pop airbrake + chop throttle + pitch nose up 82° AoA -> sudden airbraking!
        //     * Phase 2 (1.05..2.65s): Full AB + snap nose down onto overshot bandit -> instant PL-10 + 30mm kill!
        // =====================================================================
        private bool TryTriggerAndRunCobraReversal(float dt, Missile urgentThreat, float threatDist)
        {
            if (!FeatureOn(J16Compat035Plugin.AiEnableCobraReversal, true)) { _cobraActive = false; return false; }
            var rb = _ac.rb;
            if (rb == null || _ac.gearState != LandingGear.GearState.LockedRetracted) { _cobraActive = false; return false; }

            float now = Time.time;

            // Abort Cobra cleanly if an enemy missile is about to hit us or altitude drops too low!
            if (_cobraActive && (_ac.radarAlt < 210f || (urgentThreat != null && threatDist < 1100f) || now - _cobraStartTime > 2.70f))
            {
                _cobraActive = false;
                _cobraCooldownUntil = now + 11.0f;
                return false;
            }

            if (!_cobraActive)
            {
                if (now < _cobraCooldownUntil || _ac.radarAlt < 280f || _ac.speed < 145f || _ac.speed > 350f)
                    return false;
                if (urgentThreat != null && threatDist < 1500f) return false;

                // Search for an aggressive bandit chasing our 6 o'clock cone!
                Aircraft chaser = null;
                float bestDist = 1380f;
                Vector3 myPos = _ac.GlobalPosition().AsVector3();
                Vector3 myTail = -_ac.transform.forward;
                for (int i = 0; i < _hostileCache.Count; i++)
                {
                    var b = _hostileCache[i];
                    if (b == null || b.disabled) continue;
                    Vector3 rel = b.GlobalPosition().AsVector3() - myPos;
                    float d = rel.magnitude;
                    if (d < 240f || d > bestDist) continue;
                    Vector3 dir = rel / d;
                    // Bandit is behind our 6 (< 44° from tail), pointing at us (< 32°), and closing/matching speed!
                    if (Vector3.Dot(myTail, dir) > 0.72f
                        && Vector3.Dot(b.transform.forward, -dir) > 0.84f
                        && b.speed >= _ac.speed - 22f)
                    {
                        bestDist = d;
                        chaser = b;
                    }
                }
                if (chaser == null) return false;

                _cobraActive = true;
                _cobraStartTime = now;
                _cobraTarget = chaser;
                _cobraInitFwd = _ac.transform.forward;
                Vector3 upRef = Vector3.Dot(_ac.transform.up, Vector3.up) >= 0f ? _ac.transform.up : Vector3.up;
                _cobraPitchAxis = Vector3.Cross(upRef, _cobraInitFwd).normalized;
                if (_cobraPitchAxis.sqrMagnitude < 0.01f) _cobraPitchAxis = _ac.transform.right;
            }

            ActiveCombatManeuver = true;
            float elapsed = now - _cobraStartTime;
            var inp = _ac.GetInputs();
            Vector3 vel = rb.linearVelocity;
            float spd = vel.magnitude;

            if (elapsed < 1.05f)
            {
                // PHASE 1: PUGACHEV 82-DEGREE PITCH-UP + DORSAL AIRBRAKE + HIGH-AOA DRAG DECEL (FORCES OVERSHOOT!)
                if (inp != null) { inp.throttle = 0.06f; inp.brake = 1.0f; inp.pitch = -1.0f; inp.roll = 0f; }

                // Target nose attitude pitched +82 deg UP from initial flight vector around aircraft right axis!
                Vector3 targetNose = Quaternion.AngleAxis(-82f, _cobraPitchAxis) * _cobraInitFwd;
                Vector3 curFwd = _ac.transform.forward;
                Vector3 ax = Vector3.Cross(curFwd, targetNose);
                if (ax.sqrMagnitude > 1e-5f)
                {
                    float errRad = Vector3.Angle(curFwd, targetNose) * Mathf.Deg2Rad;
                    Vector3 desW = ax.normalized * Mathf.Min(errRad * 5.2f, 3.1f);
                    rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, desW, Mathf.Clamp01(dt * 11f));
                }

                // Authentic flat-plate Cobra airbraking drag (decelerates sharply while holding altitude safe!)
                if (spd > 92f)
                    rb.AddForce((-vel / spd) * 68f, ForceMode.Acceleration);
                // Keep mild upward lift floor so aircraft never pancakes into the ground during Cobra!
                rb.AddForce(Vector3.up * 8.2f, ForceMode.Acceleration);
            }
            else
            {
                // PHASE 2: NOSE-DROP SNAP-SHOT COUNTER-KILL! Full AB onto the overshot bandit's exposed tailpipes!
                if (inp != null) { inp.throttle = 1.0f; inp.brake = 0f; }

                Vector3 aimDir = _cobraInitFwd;
                if (_cobraTarget != null && !_cobraTarget.disabled)
                {
                    Vector3 rel = _cobraTarget.GlobalPosition() - _ac.GlobalPosition();
                    float d = rel.magnitude;
                    if (d > 50f)
                    {
                        Vector3 lead = rel;
                        if (_cobraTarget.rb != null)
                            lead += (_cobraTarget.rb.linearVelocity - vel) * Mathf.Clamp(d / 890f, 0.05f, 1.5f);
                        aimDir = lead.normalized;

                        // Instant snap-shot 30mm GSh-30-1 + close-range PL-10/R-73 finish!
                        float ang = Vector3.Angle(_ac.transform.forward, aimDir);
                        if (d < 1600f && ang < 10.5f && now - _lastBossGunBurstTime >= 0.08f)
                            Fire30mmAt(_cobraTarget, now);
                        if (d > 380f && d < 5000f && ang < 65f && now - _lastWsoLaunchTime >= 0.45f)
                        {
                            var st = PickBestAirToAirStation(d, forMcm: false);
                            if (st != null)
                            {
                                try { st.LaunchMount(_ac, _cobraTarget, _cobraTarget.GlobalPosition()); _lastWsoLaunchTime = now; } catch { }
                            }
                        }
                    }
                }

                Vector3 curFwd = _ac.transform.forward;
                Vector3 ax = Vector3.Cross(curFwd, aimDir);
                if (ax.sqrMagnitude > 1e-5f)
                {
                    float errRad = Vector3.Angle(curFwd, aimDir) * Mathf.Deg2Rad;
                    rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, ax.normalized * Mathf.Min(errRad * 5.0f, 3.4f), Mathf.Clamp01(dt * 10f));
                }
                // Rapid WS-15 post-Cobra energy recovery surge!
                if (spd < 240f) rb.AddForce(_ac.transform.forward * 48f, ForceMode.Acceleration);
            }
            return true;
        }

        private static bool IsAirToAirMissileStation(WeaponStation ws)
        {
            if (ws == null || ws.WeaponInfo == null) return false;
            var wi = ws.WeaponInfo;
            if (wi.gun || wi.bomb || wi.glideBomb || wi.nuclear || wi.strategic || wi.cargo || wi.troops || wi.jammer)
                return false;
            if (!wi.missile) return false;
            string wn = ((wi.weaponName ?? "") + " " + (wi.shortName ?? "")).ToLowerInvariant();
            if (wn.Contains("agm") || wn.Contains("ashm") || wn.Contains("arm1") || wn.Contains("yj-") || wn.Contains("yj91")
                || wn.Contains("yj12") || wn.Contains("yj15") || wn.Contains("yj18") || wn.Contains("yj20")
                || wn.Contains("kd-88") || wn.Contains("kd88") || wn.Contains("kh-38") || wn.Contains("kh38")
                || wn.Contains("cm-401") || wn.Contains("cm401") || wn.Contains("ls-6") || wn.Contains("gb250")
                || wn.Contains("gb500") || wn.Contains("gb6") || wn.Contains("cruise") || wn.Contains("pab"))
                return false;
            return wi.effectiveness.antiAir > 0.05f || wi.effectiveness.antiMissile > 0.05f
                || wn.Contains("aam") || wn.Contains("irm") || wn.Contains("mmr") || wn.Contains("scythe")
                || wn.Contains("pl-") || wn.Contains("pl1") || wn.Contains("r-7") || wn.Contains("r-2")
                || wn.Contains("aim") || wn.Contains("meteor") || wn.Contains("mica") || wn.Contains("iris");
        }

        private WeaponStation PickBestAirToAirStation(float targetDist, bool forMcm)
        {
            WeaponStation best = null;
            int bestScore = -999;
            for (int i = 0; i < _ac.weaponStations.Count; i++)
            {
                var ws = _ac.weaponStations[i];
                if (ws == null || ws.Ammo <= 0 || !ws.Ready() || !IsAirToAirMissileStation(ws))
                    continue;
                var wi = ws.WeaponInfo;
                string wn = ((wi.weaponName ?? "") + " " + (wi.shortName ?? "")).ToLowerInvariant();
                bool isShortAgile = wn.Contains("irm") || wn.Contains("aam1") || wn.Contains("aam3")
                    || wn.Contains("r-73") || wn.Contains("r73") || wn.Contains("r-74")
                    || wn.Contains("pl-10") || wn.Contains("pl10") || wn.Contains("pl-8")
                    || wn.Contains("aim-9") || wn.Contains("iris") || wn.Contains("python")
                    || wi.effectiveness.antiMissile >= 0.4f;

                if (!forMcm && isShortAgile && targetDist > 14000f) continue;

                int score;
                if (forMcm)
                    score = (isShortAgile ? 140 : 85) + Mathf.RoundToInt(wi.effectiveness.antiMissile * 50f);
                else if (targetDist < 9000f)
                    score = isShortAgile ? 120 : 95;
                else
                    score = isShortAgile ? 45 : 130;

                score += Mathf.Min(ws.Ammo, 10);
                if (score > bestScore) { bestScore = score; best = ws; }
            }
            return best;
        }

        private void ApplyBossTvcSuperManeuver(float dt, Missile urgentThreat, float threatDist)
        {
            if (!IsBossCheatActive(J16Compat035Plugin.AiEnableTvcSuperManeuver)) return;
            var rb = _ac.rb;
            if (rb == null || _ac.gearState != LandingGear.GearState.LockedRetracted) return;
            Vector3 vel = rb.linearVelocity;
            float spd = vel.magnitude;
            if (spd < 55f) return;

            Vector3 desiredDir = Vector3.zero;
            bool highUrgency = false;

            if (_ac.radarAlt < 340f && vel.y < -8f)
            {
                Vector3 horiz = new Vector3(_ac.transform.forward.x, 0f, _ac.transform.forward.z);
                if (horiz.sqrMagnitude < 0.01f) horiz = Vector3.forward;
                desiredDir = (horiz.normalized + Vector3.up * 0.58f).normalized;
                highUrgency = true;
            }
            else if (urgentThreat != null && threatDist < 2600f)
            {
                Vector3 toM = (urgentThreat.GlobalPosition() - _ac.GlobalPosition()).normalized;
                Vector3 beam = Vector3.Cross(Vector3.up, new Vector3(toM.x, 0f, toM.z));
                if (beam.sqrMagnitude < 0.05f) beam = _ac.transform.right;
                beam.Normalize();
                if (Vector3.Dot(beam, _ac.transform.forward) < 0f) beam = -beam;
                float vert = _ac.radarAlt < 700f ? +0.46f : (threatDist < 1000f ? -0.38f : -0.18f);
                desiredDir = (beam + Vector3.up * vert).normalized;
                highUrgency = true;
            }
            else if (_hasStandoffBreakoff && Time.time < _standoffBreakoffUntil)
            {
                // Smart SEAD/Anti-Ship standoff break-off away from enemy SAM/CIWS envelope!
                Vector3 away = _ac.GlobalPosition().AsVector3() - _standoffThreatPos;
                away.y = 0f;
                if (away.sqrMagnitude > 1f)
                {
                    desiredDir = (away.normalized + Vector3.up * (_ac.radarAlt < 4500f ? 0.25f : 0.05f)).normalized;
                    highUrgency = false;
                }
            }
            else if (_hostileCache.Count > 0 && _hostileCache[0] != null && !_hostileCache[0].disabled)
            {
                var bandit = _hostileCache[0];
                Vector3 rel = bandit.GlobalPosition() - _ac.GlobalPosition();
                float dist = rel.magnitude;
                if (dist < 28000f)
                {
                    Vector3 lead = rel;
                    if (bandit.rb != null && dist < 6000f)
                        lead += (bandit.rb.linearVelocity - vel) * Mathf.Clamp(dist / 780f, 0.2f, 2.2f);
                    desiredDir = lead.normalized;
                    highUrgency = dist < 7500f;
                }
            }

            if (desiredDir.sqrMagnitude < 0.1f) return;
            ActiveCombatManeuver = true;

            if (_ac.radarAlt < 580f && desiredDir.y < -0.12f)
                desiredDir = new Vector3(desiredDir.x, -0.08f, desiredDir.z).normalized;

            float cfgMaxG = J16Compat035Plugin.AiTvcMaxG != null
                ? Mathf.Clamp(J16Compat035Plugin.AiTvcMaxG.Value, 9.0f, 24.0f)
                : 19.5f;

            Vector3 curFwd = _ac.transform.forward;
            float angleErrDeg = Vector3.Angle(curFwd, desiredDir);
            if (angleErrDeg > 1.8f)
            {
                Vector3 turnAxis = Vector3.Cross(curFwd, desiredDir);
                if (turnAxis.sqrMagnitude > 1e-5f)
                {
                    turnAxis.Normalize();
                    float maxRate = highUrgency ? Mathf.Lerp(2.0f, 3.3f, Mathf.InverseLerp(10f, 20f, cfgMaxG)) : 2.10f;
                    float targetRate = Mathf.Min(angleErrDeg * Mathf.Deg2Rad * 4.5f, maxRate);
                    Vector3 desiredAngVel = turnAxis * targetRate;
                    Vector3 targetUp = Vector3.Cross(turnAxis, curFwd).normalized;
                    if (Vector3.Dot(targetUp, Vector3.up) < -0.2f && !highUrgency) targetUp = Vector3.up;
                    float bankErr = Vector3.SignedAngle(_ac.transform.up, targetUp, curFwd) * Mathf.Deg2Rad;
                    desiredAngVel += curFwd * Mathf.Clamp(bankErr * 4.8f, -5.8f, 5.8f);

                    float blend = Mathf.Clamp01(dt * (highUrgency ? 9.5f : 5.2f));
                    rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, desiredAngVel, blend);
                }

                Vector3 velDir = vel / spd;
                Vector3 vCross = Vector3.Cross(velDir, desiredDir);
                if (vCross.sqrMagnitude > 1e-5f)
                {
                    Vector3 latDir = Vector3.Cross(vCross.normalized, velDir).normalized;
                    float maxG = highUrgency ? cfgMaxG : Mathf.Min(cfgMaxG * 0.72f, 13.5f);
                    float gForce = Mathf.Clamp(angleErrDeg / 18f, 0.18f, 1.0f) * maxG * 9.81f;
                    rb.AddForce(latDir * gForce, ForceMode.Acceleration);
                }
            }

            float minCombatSpd = highUrgency ? 275f : 310f;
            float maxBossSpd   = 470f;
            if (spd < minCombatSpd)
            {
                float boostAccel = Mathf.Clamp((minCombatSpd - spd) * 0.58f, 12f, 56f);
                rb.AddForce(curFwd * boostAccel, ForceMode.Acceleration);
            }
            else if (spd < maxBossSpd && angleErrDeg > 20f)
            {
                rb.AddForce(curFwd * 24f, ForceMode.Acceleration);
            }
        }

        private void FixedUpdate()
        {
            ActiveCombatManeuver = false;
            if (!IsEligibleAiJ16(_ac) || _ac.rb == null) return;
            int tier = GetAiTierLevel();
            if (tier >= 2) { _ac.skill = 1.0f; _ac.bravery = 1.0f; }

            // Zero-CFIT Terrain Anti-Crash Guard (all tiers!)
            if (_ac.gearState == LandingGear.GearState.LockedRetracted && _ac.speed > 75f && _ac.radarAlt < 260f)
            {
                float sinkRate = -_ac.rb.linearVelocity.y;
                float tImpact = sinkRate > 8f ? (_ac.radarAlt / sinkRate) : 99f;
                if (tImpact < 2.3f || (_ac.radarAlt < 75f && sinkRate > 12f))
                {
                    var inp = _ac.GetInputs();
                    if (inp != null)
                    {
                        float bankRight = -_ac.transform.right.y;
                        inp.roll = Mathf.Clamp(-bankRight * 2.2f, -1f, 1f);
                        inp.pitch = -0.92f;
                        inp.throttle = 1.0f;
                        inp.brake = 0f;
                    }
                }
            }

            // Tier 2 (ApexAce) & Tier 3 (GodBoss) Tactical Brain (Cobra, WSO SEAD/Strike, Zero-Overkill, MCM!)
            if (tier >= 2 && !ShouldYieldForRefuelOrLanding())
            {
                float dt = Mathf.Max(Time.fixedDeltaTime, 0.005f);
                float now = Time.time;
                // v15.13 Perf: throttle heavy tactical scanning/WSO loops to 10 Hz (0.10s) while keeping 50 Hz physics smooth!
                if (now >= _nextTacticalBrainTime)
                {
                    _nextTacticalBrainTime = now + 0.10f;
                    _cachedThreat = FindMostUrgentIncomingMissile(out _cachedThreatDist, out _cachedThreatTti);
                    RunBossMcmInterception();
                    RunBossWsoMultiTargetFireControl();
                    RunBossWsoStrikeAndSead();
                    RunBossInFlightTacticalRearm();
                }
                else if (_cachedThreat != null && _cachedThreat.disabled)
                {
                    _cachedThreat = null;
                    _cachedThreatDist = 99999f;
                    _cachedThreatTti = 99f;
                }

                if (_cachedThreat != null)
                {
                    _cachedThreatDist = Vector3.Distance(_ac.GlobalPosition().AsVector3(), _cachedThreat.GlobalPosition().AsVector3());
                    RunBossDrfmDefense(_cachedThreat, _cachedThreatDist, _cachedThreatTti);
                }

                // True WVR Pugachev's Cobra Reversal takes priority when a bandit chases our 6 o'clock!
                if (!TryTriggerAndRunCobraReversal(dt, _cachedThreat, _cachedThreatDist))
                    ApplyBossTvcSuperManeuver(dt, _cachedThreat, _cachedThreatDist);
            }
        }
    }

    // =========================================================================
    // 4. ACTIVE MCM INTERCEPTOR & BOSS ECCM MISSILE GUIDANCE TRACKER
    //    Attached automatically to missiles fired by AI GodBoss J-16s:
    //      * If targeting an enemy Missile (MCM 对弹拦截): drives high-G proportional navigation
    //        straight into the incoming missile & triggers a dramatic 34m mid-air proximity kill fireball!
    //      * If targeting an enemy Aircraft (Anti-Fighter Boss Missile): resists enemy flares/chaff
    //        via KLJ-7A datalink re-lock (78% ECCM retention!) + high-G terminal guidance assist!
    // =========================================================================
    public sealed class J16BossMissileGuidance : MonoBehaviour
    {
        private Missile _m;
        private Unit _origTarget;
        private bool _isMcm;
        private float _launchTime;
        private float _nextEccmTime;
        private bool _detonated;

        public void Initialize(Missile m, Unit target)
        {
            _m = m;
            _origTarget = target;
            _isMcm = target is Missile;
            _launchTime = Time.time;
        }

        private void FixedUpdate()
        {
            if (_detonated || _m == null || _m.disabled) { Destroy(this); return; }
            if (_origTarget == null || _origTarget.disabled) { Destroy(this); return; }

            float age = Time.time - _launchTime;
            if (age < 0.16f) return; // Clear launcher rail cleanly first!

            Vector3 relPos = _origTarget.GlobalPosition() - _m.GlobalPosition();
            float dist = relPos.magnitude;

            if (_isMcm)
            {
                // MCM 对弹拦截: high-G proportional-navigation intercept + 34m mid-air proximity fireball kill!
                if (dist < 36f && _origTarget is Missile enemyM && !enemyM.disabled)
                {
                    _detonated = true;
                    try
                    {
                        Vector3 nrm = relPos.sqrMagnitude > 0.01f ? relPos.normalized : Vector3.up;
                        enemyM.Detonate(-nrm, true, false);
                        _m.Detonate(nrm, true, false);
                    }
                    catch { }
                    return;
                }

                // Active PN steering boost so our MCM missile catches Mach-4 enemy missiles cleanly!
                var rb = _m.rb;
                if (rb != null && _origTarget.rb != null)
                {
                    Vector3 myVel = rb.linearVelocity;
                    float spd = Mathf.Max(myVel.magnitude, 260f);
                    float closing = Mathf.Max((myVel - _origTarget.rb.linearVelocity).magnitude, 450f);
                    float tgo = Mathf.Clamp(dist / closing, 0.02f, 2.2f);
                    Vector3 interceptDir = (relPos + _origTarget.rb.linearVelocity * tgo).normalized;
                    Vector3 desiredVel = interceptDir * Mathf.Clamp(spd + 28f * Time.fixedDeltaTime, 480f, 1180f);
                    rb.linearVelocity = Vector3.Lerp(myVel, desiredVel, Mathf.Clamp01(Time.fixedDeltaTime * 9.5f));
                    if (rb.linearVelocity.sqrMagnitude > 100f)
                        _m.transform.rotation = Quaternion.LookRotation(rb.linearVelocity.normalized);
                }
            }
            else
            {
                // Anti-Fighter Boss Missile ECCM: configurable KLJ-7A datalink re-lock chance!
                float relockChance = J16Compat035Plugin.AiMissileEccmRelockChance != null
                    ? Mathf.Clamp(J16Compat035Plugin.AiMissileEccmRelockChance.Value, 0f, 0.95f)
                    : 0.78f;
                if (relockChance > 0.005f && Time.time >= _nextEccmTime && age < 22f && dist < 35000f)
                {
                    _nextEccmTime = Time.time + 0.35f;
                    var curTgt = J16Compat035Plugin.GetField<Unit>(_m, "target");
                    if (curTgt != _origTarget && UnityEngine.Random.value < relockChance)
                    {
                        try
                        {
                            _m.SetTarget(_origTarget);
                            var skr = J16Compat035Plugin.GetField<MissileSeeker>(_m, "seeker");
                            if (skr != null) J16Compat035Plugin.SetField(skr, "targetUnit", _origTarget);
                        }
                        catch { }
                    }
                }
            }
        }
    }

    internal static class J16V14Hooks
    {
        // Hook 0: Calibrate J-16 TargetCam mounts & attach Zero-Occlusion URP render guard immediately on Initialize!
        [HarmonyPatch(typeof(TargetCam), "Initialize")]
        [HarmonyPostfix]
        private static void OnTargetCamInitializePostfix(TargetCam __instance)
        {
            try
            {
                if (__instance == null) return;
                var ac = J16Compat035Plugin.GetField<Aircraft>(__instance, "aircraft");
                if (ac == null || ac.definition == null || ac.definition.jsonKey != J16Compat035Plugin.AircraftKey) return;
                var guard = ac.GetComponent<J16OpticsZeroOcclusionGuard>() ?? ac.gameObject.AddComponent<J16OpticsZeroOcclusionGuard>();
                guard.BindTargetCam(__instance);
            }
            catch { }
        }

        // Hook 1: Gemini Catgirl RWR — live Missile Lock (ID-dedup) & Edge-Triggered Radar Warning (Player J-16 only!)
        [HarmonyPatch(typeof(MissileWarning), nameof(MissileWarning.LockedByMissile))]
        [HarmonyPostfix]
        private static void OnLockedByMissilePostfix(Aircraft aircraft, Missile missile)
        {
            try
            {
                if (aircraft == null || aircraft.definition == null || aircraft.definition.jsonKey != J16Compat035Plugin.AircraftKey) return;
                var cat = aircraft.GetComponent<J16CatgirlVoiceWarningController>();
                if (cat != null) cat.NotifyMissileWarning(missile);
            }
            catch { }
        }

        [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.RpcGetRadarWarning))]
        [HarmonyPostfix]
        private static void OnRpcGetRadarWarningPostfix(Aircraft __instance, Unit emitter)
        {
            try
            {
                if (__instance == null || __instance.definition == null || __instance.definition.jsonKey != J16Compat035Plugin.AircraftKey) return;
                var cat = __instance.GetComponent<J16CatgirlVoiceWarningController>();
                if (cat != null) cat.NotifyRadarLock(emitter);
            }
            catch { }
        }

        // Hook 2: J-16 Apex Ace AI — Instant 0.22s Missile Reflexes + Smart IR/Radar Countermeasures
        [HarmonyPatch(typeof(AIPilotCombatModes), "ChooseEvadeMode")]
        [HarmonyPostfix]
        private static void OnAiChooseEvadeModePostfix(AIPilotCombatModes __instance)
        {
            try
            {
                if (__instance == null) return;
                var ac = J16Compat035Plugin.GetField<Aircraft>(__instance, "aircraft");
                if (!J16ApexAceAiController.IsEligibleAiJ16(ac)) return;
                int tier = J16ApexAceAiController.GetAiTierLevel();

                // Crush vanilla 1.5-3.0s reaction lag down to 0.22s Ace reflexes!
                float react = J16Compat035Plugin.GetField<float>(__instance, "missileReactTime");
                float maxReact = tier >= 2 ? 0.22f : 0.55f;
                if (react > maxReact) J16Compat035Plugin.SetField(__instance, "missileReactTime", maxReact);

                float notchCd = J16Compat035Plugin.GetField<float>(__instance, "notchingCooldown");
                float maxCd = tier >= 2 ? 0.35f : 0.85f;
                if (notchCd > maxCd) J16Compat035Plugin.SetField(__instance, "notchingCooldown", maxCd);
            }
            catch { }
        }

        // Hook 3: J-16 Apex Ace AI — True 90° Doppler Notch + Dive-to-Clutter + <3.2s Terminal Kinematic Defeat + RadarJammer!
        [HarmonyPatch(typeof(AIPilotCombatModes), "EvadeModeRadar")]
        [HarmonyPostfix]
        private static void OnAiEvadeModeRadarPostfix(AIPilotCombatModes __instance, ref GlobalPosition evadeDestination)
        {
            try
            {
                if (__instance == null) return;
                var ac = J16Compat035Plugin.GetField<Aircraft>(__instance, "aircraft");
                if (!J16ApexAceAiController.IsEligibleAiJ16(ac)) return;
                var ctrl = ac.GetComponent<J16ApexAceAiController>();
                if (ctrl == null) return;
                int tier = J16ApexAceAiController.GetAiTierLevel();
                ctrl.ActiveCombatManeuver = true;

                // Ensure full afterburner during radar beam/notch for maximum lateral G & crossing velocity!
                var inp = J16Compat035Plugin.GetField<ControlInputs>(__instance, "controlInputs");
                if (inp != null) { inp.throttle = 1.0f; inp.brake = 0f; }
                J16Compat035Plugin.SetField(__instance, "aimEffort", 1.0f);

                var mws = ac.GetMissileWarningSystem();
                Missile m = null;
                if (mws != null && mws.TryGetNearestIncoming(out m) && m != null)
                {
                    Vector3 toMissile = m.GlobalPosition() - ac.GlobalPosition();
                    float dist = toMissile.magnitude;
                    float closingSpd = Mathf.Max(m.speed + ac.speed * 0.35f, 350f);
                    float tti = dist / closingSpd;

                    // Compute exact 3D 90-deg perpendicular Doppler Notch vector!
                    Vector3 flatDir = new Vector3(toMissile.x, 0f, toMissile.z);
                    if (flatDir.sqrMagnitude < 1f) flatDir = ac.transform.forward;
                    flatDir.Normalize();
                    Vector3 beamR = Vector3.Cross(Vector3.up, flatDir).normalized;
                    Vector3 beam = Vector3.Dot(beamR, ac.transform.forward) >= 0f ? beamR : -beamR;

                    // Dive cleanly into ground clutter when above 650m (zero Doppler return!), stay level-safe below 380m!
                    float diveBias = ac.radarAlt > 900f ? -0.34f : (ac.radarAlt > 480f ? -0.16f : +0.10f);
                    Vector3 notchDir = (beam + Vector3.up * diveBias).normalized;

                    // Terminal kinematic defeat (< 3.2s to impact): violent orthogonal high-G oblique break pull!
                    if (tier >= 2 && tti < 3.2f)
                    {
                        float pullUp = ac.radarAlt < 900f ? +0.62f : -0.45f;
                        notchDir = (beam * 0.78f + Vector3.up * pullUp - flatDir * 0.25f).normalized;
                    }

                    evadeDestination = ac.GlobalPosition() + notchDir * 3200f;
                    J16Compat035Plugin.SetField(__instance, "missileEvadeVector", notchDir);

                    // Smart RadarJammer + timed Chaff/CM deployment strictly inside terminal threat window (< 6.2s)!
                    if (ac.countermeasureManager != null && tti < 6.2f)
                    {
                        if (Time.time - ctrl.LastJamPulseTime >= 0.45f
                            && ac.countermeasureManager.TryGetRadarJammer(out RadarJammer jam) && jam != null)
                        {
                            ctrl.LastJamPulseTime = Time.time;
                            try { jam.Fire(); } catch { }
                        }
                        if (Time.time - ctrl.LastCmBurstTime >= (tti < 3.0f ? 0.55f : 1.15f))
                        {
                            ctrl.LastCmBurstTime = Time.time;
                            try { ac.countermeasureManager.DeployCountermeasure(ac); } catch { }
                        }
                    }
                }
            }
            catch { }
        }

        // Hook 4: J-16 Apex Ace AI — IR Missile Killer (Instant WS-15 AB Chop + Flare Burst + Hard Break!)
        [HarmonyPatch(typeof(AIPilotCombatModes), "EvadeModeIR")]
        [HarmonyPostfix]
        private static void OnAiEvadeModeIRPostfix(AIPilotCombatModes __instance)
        {
            try
            {
                if (__instance == null) return;
                var ac = J16Compat035Plugin.GetField<Aircraft>(__instance, "aircraft");
                if (!J16ApexAceAiController.IsEligibleAiJ16(ac)) return;
                var ctrl = ac.GetComponent<J16ApexAceAiController>();
                if (ctrl == null) return;
                ctrl.ActiveCombatManeuver = true;

                var inp = J16Compat035Plugin.GetField<ControlInputs>(__instance, "controlInputs");
                J16Compat035Plugin.SetField(__instance, "aimEffort", 1.0f);

                // Chop WS-15 afterburner to idle (0.10) for 1.8s when energy allows (>130 m/s) while popping flares!
                if (ac.speed > 125f && ac.radarAlt > 140f)
                {
                    if (Time.time > ctrl.IrChopUntil + 1.2f)
                        ctrl.IrChopUntil = Time.time + 1.75f;
                    if (inp != null && Time.time <= ctrl.IrChopUntil)
                        inp.throttle = 0.10f;
                }

                if (ac.countermeasureManager != null && Time.time - ctrl.LastCmBurstTime >= 0.42f)
                {
                    ctrl.LastCmBurstTime = Time.time;
                    try { ac.countermeasureManager.PopFlares(); } catch { }
                }
            }
            catch { }
        }

        // Hook 5: J-16 Apex Ace AI — High-Mach BVR Energy Loft + ±46° F-Pole Crank + Double-Tap Salvo + WVR Corner-Speed & Anti-Overshoot!
        [HarmonyPatch(typeof(AIPilotCombatModes), "FixedUpdateState")]
        [HarmonyPrefix]
        private static void OnAiFixedUpdatePrefix(AIPilotCombatModes __instance)
        {
            try
            {
                if (__instance == null) return;
                var ac = J16Compat035Plugin.GetField<Aircraft>(__instance, "aircraft");
                if (!J16ApexAceAiController.IsEligibleAiJ16(ac)) return;
                var ctrl = ac.GetComponent<J16ApexAceAiController>();
                if (ctrl == null || ctrl.ShouldYieldForRefuelOrLanding()) return;

                int tier = J16ApexAceAiController.GetAiTierLevel();

                // L1: Eliminate 94% of vanilla random aim error noise!
                Vector3 err = J16Compat035Plugin.GetField<Vector3>(__instance, "randomErrorVector");
                float errKeep = tier >= 2 ? 0.06f : 0.25f;
                if (err.sqrMagnitude > 0.001f)
                    J16Compat035Plugin.SetField(__instance, "randomErrorVector", err * errKeep);

                // Read current combat state
                int attackMode = Convert.ToInt32(J16Compat035Plugin.GetField<object>(__instance, "attackMode"));
                int evadeMode  = Convert.ToInt32(J16Compat035Plugin.GetField<object>(__instance, "evadeMode"));
                Unit target    = J16Compat035Plugin.GetField<Unit>(__instance, "currentTarget");
                float dist     = J16Compat035Plugin.GetField<float>(__instance, "targetDist");
                var inp        = J16Compat035Plugin.GetField<ControlInputs>(__instance, "controlInputs");

                if (evadeMode != 0 || target == null) return;

                ctrl.ActiveCombatManeuver = true;
                bool targetIsAircraft = target is Aircraft;

                // L2a: High-Mach BVR Energy Supremacy (7,800 - 10,200 m loft when closing > 14 km on air targets!)
                if (targetIsAircraft && (attackMode == 0 || attackMode == 9) && dist > 14000f)
                {
                    float loftAlt = tier >= 2 ? Mathf.Clamp(7800f + (dist - 14000f) * 0.08f, 7800f, 10200f) : 6800f;
                    float curTH = J16Compat035Plugin.GetField<float>(__instance, "targetHeight");
                    if (curTH < loftAlt) J16Compat035Plugin.SetField(__instance, "targetHeight", loftAlt);
                    if (inp != null) { inp.throttle = 1.0f; inp.brake = 0f; }
                }

                // L2b: Post-Launch F-Pole Crank (46 deg lateral offset for 9s after BVR missile launch!)
                float lastFired = J16Compat035Plugin.GetField<float>(__instance, "lastFiredTime");
                float sinceFire = Time.time - lastFired;
                if (tier >= 2 && targetIsAircraft && attackMode == 9 && dist > 11000f && sinceFire > 1.2f && sinceFire < 9.0f)
                {
                    if (Time.time >= ctrl.NextCrankFlipTime)
                    {
                        ctrl.CrankSign = -ctrl.CrankSign;
                        ctrl.NextCrankFlipTime = Time.time + 14f;
                    }
                    Vector3 toTgt = target.GlobalPosition() - ac.GlobalPosition();
                    toTgt.y = 0f;
                    if (toTgt.sqrMagnitude > 100f)
                    {
                        Vector3 crankDir = Quaternion.Euler(0f, 46f * ctrl.CrankSign, 0f) * toTgt.normalized;
                        // Keep altitude high & speed Mach 1.5+ during crank!
                        GlobalPosition crankDest = ac.GlobalPosition() + crankDir * Mathf.Min(dist * 0.85f, 18000f);
                        crankDest.y = Mathf.Max(crankDest.y, 7200f);
                        J16Compat035Plugin.SetField(__instance, "destination", crankDest);
                        if (inp != null) inp.throttle = 1.0f;
                    }
                }

                // L2c: Staggered Double-Tap Salvo against hostile fighters inside 28 km (2.6s spacing!)
                if (tier >= 2 && targetIsAircraft && attackMode == 9 && dist > 6500f && dist < 28000f
                    && sinceFire >= 2.6f && sinceFire < 5.5f && (Time.time - ctrl.LastSalvoBoostTime) > 12f)
                {
                    ctrl.LastSalvoBoostTime = Time.time;
                    J16Compat035Plugin.SetField(__instance, "lastFiredTime", Time.time - 11.5f);
                }

                // L5: WVR Dogfight Corner-Speed Energy Manager + Anti-Overshoot Dorsal Airbrake + Max Turn Effort!
                if (targetIsAircraft && dist < 4800f)
                {
                    J16Compat035Plugin.SetField(__instance, "aimEffort", 1.0f);
                    if (inp != null)
                    {
                        float spd = ac.speed;
                        float tgtSpd = target.speed;
                        if (dist < 1450f && spd > tgtSpd + 68f && spd > 215f)
                        {
                            // Prevent overshooting out in front of a slower bandit's guns!
                            inp.throttle = 0.25f;
                            inp.brake = 0.65f;
                        }
                        else if (spd < 235f)
                        {
                            // Slam WS-15 full afterburner to sustain Flanker corner rate!
                            inp.throttle = 1.0f;
                            inp.brake = 0f;
                        }
                    }
                }
            }
            catch { }
        }

        // Hook 6: Tight 890 m/s 30mm GSh-30-1 Gunner Aim Effort!
        [HarmonyPatch(typeof(AIPilotCombatModes), "UseFixedGuns")]
        [HarmonyPostfix]
        private static void OnAiUseFixedGunsPostfix(AIPilotCombatModes __instance)
        {
            try
            {
                if (__instance == null) return;
                var ac = J16Compat035Plugin.GetField<Aircraft>(__instance, "aircraft");
                if (!J16ApexAceAiController.IsEligibleAiJ16(ac)) return;
                J16Compat035Plugin.SetField(__instance, "aimEffort", 1.0f);
            }
            catch { }
        }

        // Hook 7: Active MCM Interceptor Guidance (Tier 2+) & Configurable Boss Missile ECCM/Kinematic Boost (Tier 3!)
        [HarmonyPatch(typeof(Missile), "StartMissile")]
        [HarmonyPostfix]
        private static void OnMissileStartBossBoost(Missile __instance)
        {
            try
            {
                if (__instance == null) return;
                var ownerAc = __instance.owner as Aircraft;
                if (!J16ApexAceAiController.IsEligibleAiJ16(ownerAc)) return;

                var tgt = J16Compat035Plugin.GetField<Unit>(__instance, "target");
                bool isMcm = tgt is Missile;
                bool boostActive = J16ApexAceAiController.IsBossCheatActive(J16Compat035Plugin.AiEnableMissileEccmBoost);

                if (isMcm && J16ApexAceAiController.FeatureOn(J16Compat035Plugin.AiEnableMcmInterception, true))
                {
                    float mtr = J16Compat035Plugin.GetField<float>(__instance, "maxTurnRate");
                    if (mtr > 0.1f) J16Compat035Plugin.SetField(__instance, "maxTurnRate", mtr * 2.40f);
                    float mps = J16Compat035Plugin.GetField<float>(__instance, "maxPitchSpeed");
                    if (mps > 0.1f) J16Compat035Plugin.SetField(__instance, "maxPitchSpeed", mps * 2.20f);
                    float thr = J16Compat035Plugin.GetField<float>(__instance, "engineCurrentThrust");
                    if (thr > 1f) J16Compat035Plugin.SetField(__instance, "engineCurrentThrust", thr * 1.45f);
                    var guid = __instance.GetComponent<J16BossMissileGuidance>() ?? __instance.gameObject.AddComponent<J16BossMissileGuidance>();
                    guid.Initialize(__instance, tgt);
                }
                else if (boostActive)
                {
                    float mtr = J16Compat035Plugin.GetField<float>(__instance, "maxTurnRate");
                    if (mtr > 0.1f) J16Compat035Plugin.SetField(__instance, "maxTurnRate", mtr * 1.85f);
                    float mps = J16Compat035Plugin.GetField<float>(__instance, "maxPitchSpeed");
                    if (mps > 0.1f) J16Compat035Plugin.SetField(__instance, "maxPitchSpeed", mps * 1.75f);
                    float thr = J16Compat035Plugin.GetField<float>(__instance, "engineCurrentThrust");
                    if (thr > 1f) J16Compat035Plugin.SetField(__instance, "engineCurrentThrust", thr * 1.40f);
                    if (tgt != null)
                    {
                        var guid = __instance.GetComponent<J16BossMissileGuidance>() ?? __instance.gameObject.AddComponent<J16BossMissileGuidance>();
                        guid.Initialize(__instance, tgt);
                    }
                }
            }
            catch { }
        }

        // Hook 8: Configurable Boss Reinforced Titanium Airframe (BossDamageMultiplier = 0.22 default; 1.0 = stock durability!)
        [HarmonyPatch(typeof(UnitPart), nameof(UnitPart.TakeDamage))]
        [HarmonyPrefix]
        private static void OnUnitPartTakeDamageBossArmor(
            UnitPart __instance,
            ref float pierceDamage,
            ref float blastDamage,
            ref float fireDamage)
        {
            try
            {
                if (__instance == null || J16ApexAceAiController.GetAiTierLevel() < 3) return;
                var ac = __instance.parentUnit as Aircraft;
                if (!J16ApexAceAiController.IsEligibleAiJ16(ac)) return;
                float mult = J16Compat035Plugin.AiBossDamageMultiplier != null
                    ? Mathf.Clamp(J16Compat035Plugin.AiBossDamageMultiplier.Value, 0.10f, 1.00f)
                    : 0.22f;
                if (mult >= 0.999f) return;
                pierceDamage *= mult;
                blastDamage  *= mult;
                fireDamage   *= mult;
            }
            catch { }
        }
    }
}
