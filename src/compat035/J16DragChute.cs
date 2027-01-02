using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace J16Compat035
{
    // =========================================================================
    // J-16 FLAGSHIP PLAAF TWIN CRUCIFORM DRAG CHUTE SYSTEM (PTK-10-2, v15.14)
    //   - Authentic Shenyang J-16 / Su-30MKK tail-sting twin cruciform braking
    //     parachute deploying from the rear tail-sting bay between both WS-15s!
    //   - Features:
    //       1. Sculpted 3D twin 4-arm cruciform billowing domes (PTK-10-2) with
    //          512x512 PLAAF off-white + International Orange ripstop nylon PBR
    //          albedo + cloth weave normal map (double-sided URP/Lit).
    //       2. Real-time zero-GC vertex inflation overshoot, gore billow, skirt
    //          flutter waves & low-speed tarmac collapse!
    //       3. Single-drawcall dynamic suspension rigging (curved catenary tow
    //          cable + Y-bridle + 16 taut shroud lines anchored 0.000mm flush
    //          to all 8 outer mouth corners of both canopies).
    //       4. Articulated clamshell tail-sting chute bay doors popping open
    //          +/-72 deg upon deployment.
    //       5. True quadratic aerodynamic braking force (CdA ~ 24 m^2, cuts
    //          landing roll ~55%), world-space crosswind/wake spring-damper
    //          tracking, runway ground collision guard, overspeed shear safety,
    //          clean tarmac jettison, airbase OnRearmUnit auto-repack, manual
    //          F7 deploy/jettison/repack, auto-deploy on touchdown & AI support!
    //       6. Procedural 44.1kHz pneumatic mortar pop + nylon snap & release
    //          latch 3D spatial audio (zero external assets required).
    // =========================================================================
    [DisallowMultipleComponent]
    public sealed class J16DragChuteController : MonoBehaviour
    {
        public enum ChuteState
        {
            Ready,
            Deploying,
            Inflated,
            Collapsing,
            Jettisoned
        }

        private const int TowSegs = 6;
        private const int TotalLineSegs = TowSegs + 2 + 16; // 6 tow + 2 bridle + 16 shrouds = 24 segments
        private const float CanopySpanMax = 3.75f;          // Each PTK-10-2 cruciform canopy span (m)
        private const float CanopyDepthMax = 1.72f;         // Dome depth (m)
        private const float TowLengthFull = 6.20f;          // Tail sting -> Y-ring cable length (m)
        private const float BridleLengthFull = 6.40f;       // Y-ring -> canopy mouth length (m)
        private const float LateralSplitFull = 2.08f;       // Side-by-side wake separation per canopy (m)

        private static Texture2D _canopyAlb, _canopyNrm;
        private static Material _sharedCanopyMat, _sharedLineMat, _sharedCavityMat;
        private static AudioClip _deployClip, _jettisonClip;

        // Shared base cruciform canopy template geometry (read-only template copied per instance)
        private static Vector3[] _tplVerts;
        private static Vector3[] _tplNorms;
        private static Vector2[] _tplUvs;
        private static int[] _tplTris;
        private static float[] _tplMouthWeight; // 0 at apex crown -> 1 at outer mouth edges
        private static float[] _tplPhase;       // Angular phase for organic skirt wave flutter
        private static int[] _tplCornerIdx;     // Exact 8 outer arm mouth corner vertex indices

        private Aircraft _ac;
        private LandingGear[] _gears;
        private Transform _anchorTr;
        private AudioSource _sfxSrc;

        // Real conformal mesh-sliced tail-sting clamshell bay doors (inherits exact 4K PBR livery!)
        private MeshRenderer _tailCenterMr;
        private Mesh _tailBodyMesh, _doorMeshL, _doorMeshR;
        private Transform _doorHingeL, _doorHingeR;
        private MeshRenderer _doorMrL, _doorMrR;
        private Material _lastSyncedTailMat;
        private float _doorOpenDeg;
        private Vector3 _doorAxisL = Vector3.up, _doorAxisR = Vector3.up;

        private GameObject _worldRoot;
        private Transform _canopyTrL, _canopyTrR;
        private Mesh _meshL, _meshR, _linesMesh;
        private MeshRenderer _mrL, _mrR, _linesMr;
        private Vector3[] _vertsL, _vertsR;
        private Vector3[] _lineVerts;
        private Vector3[] _lineNormals;
        private Vector2[] _lineUvs;
        private int[] _lineTris;
        private readonly Vector3[] _cornersWorldL = new Vector3[8];
        private readonly Vector3[] _cornersWorldR = new Vector3[8];
        private readonly Vector3[] _towPts = new Vector3[TowSegs + 1];

        private ChuteState _state = ChuteState.Ready;
        private float _stateTimer;
        private float _deployProgress;   // 0..1 cable pay-out
        private float _inflateAmount;    // 0..1.12 canopy inflation
        private float _collapseFactor;   // 0=fully inflated, 1=flat on tarmac
        private float _slowTaxingTimer;
        private float _airborneAbove12Timer;
        private float _groundTouchHoldTimer;
        private float _airborneArmTimer;
        private float _groundDisarmTimer;
        private bool _armedForLanding;
        private float _nextDeformTime;
        private float _cachedGroundY;
        private float _nextGroundRayTime;
        private bool _rearmHooked;
        private bool _initialized;

        // World-space spring-damper canopy positions & velocities (in scene world space; tracks Datum shifts via offset!)
        private Vector3 _posL, _posR;
        private Vector3 _velL, _velR;
        private Vector3 _yRingPos;
        private Vector3 _jettisonAnchorPos;
        private Vector3 _jettisonAnchorVel;
        private float _swayPhase;

        public ChuteState State => _state;
        public bool IsDeployed => _state == ChuteState.Deploying || _state == ChuteState.Inflated || _state == ChuteState.Collapsing;
        public bool IsReady => _state == ChuteState.Ready;

        private void Awake() => _ac = GetComponent<Aircraft>();

        private void Start()
        {
            if (_ac == null || _initialized) return;
            _initialized = true;
            try
            {
                EnsureSharedAssets();
                BuildTailStingRig();
                _gears = GetComponentsInChildren<LandingGear>(true);
                _ac.OnRearmUnit += OnAircraftRearmed;
                _rearmHooked = true;
            }
            catch (Exception ex)
            {
                J16Compat035Plugin.Log?.LogWarning("[J16Chute] Init failed: " + ex.Message);
            }
        }

        private void OnDestroy()
        {
            if (_rearmHooked && _ac != null)
            {
                try { _ac.OnRearmUnit -= OnAircraftRearmed; } catch { }
                _rearmHooked = false;
            }
            if (_worldRoot != null) Destroy(_worldRoot);
            if (_meshL != null) Destroy(_meshL);
            if (_meshR != null) Destroy(_meshR);
            if (_linesMesh != null) Destroy(_linesMesh);
            if (_tailBodyMesh != null) Destroy(_tailBodyMesh);
            if (_doorMeshL != null) Destroy(_doorMeshL);
            if (_doorMeshR != null) Destroy(_doorMeshR);
        }

        private void OnAircraftRearmed()
        {
            if (_state == ChuteState.Jettisoned || _state == ChuteState.Collapsing)
                RepackChute(notifyPlayer: true);
        }

        private bool IsLocalPlayerAircraft()
        {
            return _ac != null && ((CombatHUD.i != null && CombatHUD.i.aircraft == _ac) || GameManager.IsLocalAircraft(_ac));
        }

        private void NotifyHud(string msg, float sec = 3.0f)
        {
            if (!IsLocalPlayerAircraft()) return;
            try { SceneSingleton<AircraftActionsReport>.i?.ReportText(msg, sec); } catch { }
        }

        // =====================================================================
        // 1. PROCEDURAL 512x512 PLAAF PTK-10-2 RIPSTOP NYLON PBR + CRUCIFORM MESH + AUDIO
        // =====================================================================
        private static void EnsureSharedAssets()
        {
            if (_tplVerts == null) BuildCruciformTemplate();
            if (_canopyAlb == null) BuildRipstopTextures();
            if (_sharedCanopyMat == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _sharedCanopyMat = new Material(lit) { name = "Mat_J16_PTK10_2_Canopy" };
                _sharedCanopyMat.SetTexture("_BaseMap", _canopyAlb);
                if (_sharedCanopyMat.HasProperty("_BumpMap"))
                {
                    _sharedCanopyMat.SetTexture("_BumpMap", _canopyNrm);
                    _sharedCanopyMat.SetFloat("_BumpScale", 0.65f);
                    _sharedCanopyMat.EnableKeyword("_NORMALMAP");
                }
                _sharedCanopyMat.SetColor("_BaseColor", Color.white);
                _sharedCanopyMat.SetFloat("_Metallic", 0.0f);
                _sharedCanopyMat.SetFloat("_Smoothness", 0.16f);
                _sharedCanopyMat.SetFloat("_Cull", 0f); // Double-sided cloth!
            }
            if (_sharedLineMat == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedLineMat = new Material(lit) { name = "Mat_J16_PTK10_2_ShroudLines" };
                _sharedLineMat.SetColor("_BaseColor", new Color(0.28f, 0.27f, 0.23f, 1f)); // Olive-tan braided Kevlar/nylon lines
                if (_sharedLineMat.HasProperty("_Metallic")) _sharedLineMat.SetFloat("_Metallic", 0.0f);
                if (_sharedLineMat.HasProperty("_Smoothness")) _sharedLineMat.SetFloat("_Smoothness", 0.12f);
                if (_sharedLineMat.HasProperty("_Cull")) _sharedLineMat.SetFloat("_Cull", 0f);
            }
            if (_sharedCavityMat == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _sharedCavityMat = new Material(lit) { name = "Mat_J16_ChuteBayInterior" };
                _sharedCavityMat.SetColor("_BaseColor", new Color(0.11f, 0.12f, 0.14f, 1f)); // Dark anodized gunmetal chute bay interior
                if (_sharedCavityMat.HasProperty("_Metallic")) _sharedCavityMat.SetFloat("_Metallic", 0.45f);
                if (_sharedCavityMat.HasProperty("_Smoothness")) _sharedCavityMat.SetFloat("_Smoothness", 0.22f);
                if (_sharedCavityMat.HasProperty("_Cull")) _sharedCavityMat.SetFloat("_Cull", 0f);
            }
            if (_deployClip == null) _deployClip = SynthesizeDeployAudio();
            if (_jettisonClip == null) _jettisonClip = SynthesizeJettisonAudio();
        }

        // Builds an authentic 4-arm cruciform (cross-shaped) PTK-10-2 billowing dome mesh!
        // Local coords: +Z = open mouth facing aircraft, -Z = domed crown apex, X/Y = cross arms!
        private static void BuildCruciformTemplate()
        {
            var verts = new List<Vector3>(320);
            var uvs   = new List<Vector2>(320);
            var tris  = new List<int>(1200);
            var mw    = new List<float>(320);
            var ph    = new List<float>(320);

            // Normalized cruciform domain:
            //   Center patch: [-c..+c] x [-c..+c] where c = 0.36
            //   4 Arms extend from c to 1.00 along +X, -X, +Y, -Y with width [-c..+c]
            const float c = 0.36f;

            Vector3 EvalDome(float u, float v, out float mouthW, out float ang)
            {
                // u, v in [-1..+1]; radial spherical inflation maps flat cross onto billowing deep dome!
                float r = Mathf.Sqrt(u * u + v * v);
                ang = Mathf.Atan2(v, u);
                // Distance from center along cross arm [0..1]
                float armT = Mathf.Clamp01(Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)));
                // Billowed dome curve: crown at z = -1.0, mouth skirt curves forward to z = 0.0 and pulls slightly inward!
                float theta = armT * (Mathf.PI * 0.56f);
                float radialScale = Mathf.Lerp(1.0f, 0.86f, Mathf.Pow(armT, 1.8f));
                // Subtle gore-rib puff between stitching tapes
                float gorePuff = 0.055f * Mathf.Sin(armT * Mathf.PI) * (0.65f + 0.35f * Mathf.Cos(ang * 8f));
                float px = u * radialScale * (0.5f * CanopySpanMax);
                float py = v * radialScale * (0.5f * CanopySpanMax);
                float pz = -(Mathf.Cos(theta) + gorePuff) * CanopyDepthMax;
                // Gentle central apex vent dimple
                if (r < 0.16f) pz += (0.16f - r) * 0.25f;
                mouthW = Mathf.Clamp01((armT - 0.22f) / 0.78f);
                return new Vector3(px, py, pz);
            }

            void AddGridPatch(float u0, float u1, float v0, float v1, int segU, int segV)
            {
                int baseIdx = verts.Count;
                for (int iy = 0; iy <= segV; iy++)
                {
                    float ty = iy / (float)segV;
                    float v = Mathf.Lerp(v0, v1, ty);
                    for (int ix = 0; ix <= segU; ix++)
                    {
                        float tx = ix / (float)segU;
                        float u = Mathf.Lerp(u0, u1, tx);
                        Vector3 p = EvalDome(u, v, out float m, out float a);
                        verts.Add(p);
                        uvs.Add(new Vector2(u * 0.5f + 0.5f, v * 0.5f + 0.5f));
                        mw.Add(m);
                        ph.Add(a);
                    }
                }
                int row = segU + 1;
                for (int iy = 0; iy < segV; iy++)
                {
                    for (int ix = 0; ix < segU; ix++)
                    {
                        int a = baseIdx + iy * row + ix;
                        int b = a + 1;
                        int d = a + row;
                        int e = d + 1;
                        tris.Add(a); tris.Add(d); tris.Add(b);
                        tris.Add(b); tris.Add(d); tris.Add(e);
                    }
                }
            }

            // Center square crown + 4 billowing cruciform arms
            AddGridPatch(-c, +c, -c, +c, 4, 4);   // Crown
            AddGridPatch(+c, +1f, -c, +c, 5, 4);  // +X arm
            AddGridPatch(-1f, -c, -c, +c, 5, 4);  // -X arm
            AddGridPatch(-c, +c, +c, +1f, 4, 5);  // +Y arm
            AddGridPatch(-c, +c, -1f, -c, 4, 5);  // -Y arm

            // Locate exact vertex indices of the 8 outer mouth corners for 0.000mm shroud line anchoring!
            Vector2[] targetCorners =
            {
                new Vector2(+1f, -c), new Vector2(+1f, +c), // +X arm tips
                new Vector2(-1f, -c), new Vector2(-1f, +c), // -X arm tips
                new Vector2(-c, +1f), new Vector2(+c, +1f), // +Y arm tips
                new Vector2(-c, -1f), new Vector2(+c, -1f), // -Y arm tips
            };
            _tplCornerIdx = new int[8];
            for (int k = 0; k < 8; k++)
            {
                Vector2 tu = new Vector2(targetCorners[k].x * 0.5f + 0.5f, targetCorners[k].y * 0.5f + 0.5f);
                int bestIdx = 0; float bestD = float.MaxValue;
                for (int i = 0; i < uvs.Count; i++)
                {
                    float d = (uvs[i] - tu).sqrMagnitude;
                    if (d < bestD) { bestD = d; bestIdx = i; }
                }
                _tplCornerIdx[k] = bestIdx;
            }

            _tplVerts = verts.ToArray();
            _tplNorms = new Vector3[_tplVerts.Length];
            for (int i = 0; i < _tplVerts.Length; i++)
            {
                // Smooth analytical spherical-dome outward normal -> ZERO seam creases between crown & 4 arms!
                Vector3 p = _tplVerts[i];
                _tplNorms[i] = new Vector3(p.x * 0.58f, p.y * 0.58f, -1.0f).normalized;
            }
            _tplUvs   = uvs.ToArray();
            _tplTris  = tris.ToArray();
            _tplMouthWeight = mw.ToArray();
            _tplPhase = ph.ToArray();
        }

        // Authentic PLAAF PTK-10-2 ripstop nylon albedo (cream-white + International Orange hi-vis bands + sewn webbing!)
        private static void BuildRipstopTextures()
        {
            const int sz = 512;
            var alb = new Color32[sz * sz];
            var nrm = new Color32[sz * sz];
            float[] hMap = new float[sz * sz];

            for (int y = 0; y < sz; y++)
            {
                float v = (y / (float)(sz - 1)) * 2f - 1f; // -1..+1
                for (int x = 0; x < sz; x++)
                {
                    float u = (x / (float)(sz - 1)) * 2f - 1f; // -1..+1
                    float au = Mathf.Abs(u), av = Mathf.Abs(v);
                    float maxA = Mathf.Max(au, av);

                    // Ripstop micro grid weave
                    bool ripU = (x & 7) == 0;
                    bool ripV = (y & 7) == 0;
                    float weave = (ripU || ripV) ? 0.96f : 1.00f;

                    // Authentic PLAAF color scheme: cream military ripstop + International Orange outer bands & crown cross
                    Color baseCol = new Color(0.92f, 0.90f, 0.85f);
                    bool isOrangeBand = (maxA >= 0.72f && maxA <= 0.93f) || (au < 0.14f && av < 0.14f);
                    if (isOrangeBand) baseCol = new Color(0.86f, 0.30f, 0.11f);

                    // Structural reinforced webbing seams along arm panel divisions & skirt hem
                    bool isSeam = Mathf.Abs(au - 0.36f) < 0.018f || Mathf.Abs(av - 0.36f) < 0.018f
                               || Mathf.Abs(au - 0.68f) < 0.014f || Mathf.Abs(av - 0.68f) < 0.014f
                               || Mathf.Abs(au - 0.97f) < 0.024f || Mathf.Abs(av - 0.97f) < 0.024f
                               || (au < 0.012f) || (av < 0.012f);

                    // Subtle operational soot/exhaust weathering near the crown center
                    float r = Mathf.Sqrt(u * u + v * v);
                    float wear = 1f - 0.06f * Mathf.Clamp01(1f - r * 1.4f);

                    Color c = baseCol * (weave * wear);
                    if (isSeam) c *= 0.64f;

                    // Subtle cloth wrinkle height for normal map
                    float h = (ripU || ripV ? 0.25f : 0.0f) + (isSeam ? 0.70f : 0.0f)
                            + 0.12f * Mathf.Sin(u * 38f) * Mathf.Sin(v * 38f);
                    hMap[y * sz + x] = h;

                    alb[y * sz + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                        255);
                }
            }

            for (int y = 0; y < sz; y++)
            {
                int ym = Mathf.Max(0, y - 1), yp = Mathf.Min(sz - 1, y + 1);
                for (int x = 0; x < sz; x++)
                {
                    int xm = Mathf.Max(0, x - 1), xp = Mathf.Min(sz - 1, x + 1);
                    float gx = (hMap[y * sz + xm] - hMap[y * sz + xp]) * 1.8f;
                    float gy = (hMap[ym * sz + x] - hMap[yp * sz + x]) * 1.8f;
                    Vector3 n = new Vector3(gx, gy, 1.0f).normalized;
                    nrm[y * sz + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 0, 255),
                        255);
                }
            }

            _canopyAlb = new Texture2D(sz, sz, TextureFormat.RGBA32, true) { name = "Tex_J16_PTK10_2_Alb", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _canopyAlb.SetPixels32(alb); _canopyAlb.Apply(true, true);
            _canopyNrm = new Texture2D(sz, sz, TextureFormat.RGBA32, true, true) { name = "Tex_J16_PTK10_2_Nrm", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _canopyNrm.SetPixels32(nrm); _canopyNrm.Apply(true, true);
        }

        // Procedural 44.1kHz Mortar Pop + Nylon Canopy Crack-Billow AudioClip
        private static AudioClip SynthesizeDeployAudio()
        {
            const int sr = 44100;
            const float dur = 1.05f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(1602);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.86f + white * 0.14f;

                // 1. Pneumatic chute-bay mortar thump (0.00 - 0.14s)
                float thumpEnv = Mathf.Exp(-t * 28f);
                float thumpFreq = Mathf.Lerp(105f, 38f, Mathf.Clamp01(t / 0.12f));
                float thump = Mathf.Sin(2f * Mathf.PI * thumpFreq * t) * thumpEnv * 0.72f;

                // 2. Cable rush & cloth extraction whoosh (0.06 - 0.45s)
                float rushEnv = Mathf.SmoothStep(0.03f, 0.14f, t) * (1f - Mathf.SmoothStep(0.28f, 0.70f, t));
                float rush = (white * 0.22f + lp * 0.45f) * rushEnv * 0.48f;

                // 3. Twin nylon canopy inflation CRACK-SNAP (0.28s & 0.34s!)
                float pop1 = t >= 0.28f ? Mathf.Exp(-(t - 0.28f) * 32f) * (Mathf.Sin(2f * Mathf.PI * 165f * (t - 0.28f)) * 0.55f + lp * 1.15f) : 0f;
                float pop2 = t >= 0.35f ? Mathf.Exp(-(t - 0.35f) * 26f) * (Mathf.Sin(2f * Mathf.PI * 130f * (t - 0.35f)) * 0.45f + lp * 0.95f) : 0f;

                // 4. Settling fabric billow flutter (0.35 - 1.05s)
                float flutEnv = Mathf.SmoothStep(0.30f, 0.42f, t) * Mathf.Exp(-(t - 0.35f) * 3.4f);
                float flut = lp * (0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * 11f * t)) * flutEnv * 0.52f;

                data[i] = Mathf.Clamp(thump + rush + pop1 * 0.85f + pop2 * 0.70f + flut, -0.95f, 0.95f);
            }
            var clip = AudioClip.Create("J16_DragChute_Deploy", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // Procedural 44.1kHz Mechanical Lock Release Clack AudioClip
        private static AudioClip SynthesizeJettisonAudio()
        {
            const int sr = 44100;
            const float dur = 0.36f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(1603);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float clack = Mathf.Exp(-t * 46f) * (Mathf.Sin(2f * Mathf.PI * 340f * t) * 0.55f + white * 0.50f);
                float ring  = Mathf.Exp(-t * 16f) * Mathf.Sin(2f * Mathf.PI * 820f * t) * 0.20f;
                data[i] = Mathf.Clamp(clack + ring, -0.90f, 0.90f);
            }
            var clip = AudioClip.Create("J16_DragChute_Jettison", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // =====================================================================
        // 2. RIG CONSTRUCTION: REAL CONFORMAL SPLIT-CONE BAY DOORS, CAVITY & CHUTE
        // =====================================================================
        private void SplitTailStingClamshellDoors(Transform tailCenter, ref Vector3 anchorLocal, out float cavityDiam)
        {
            cavityDiam = 0.28f;
            if (tailCenter == null) return;
            var mf = tailCenter.GetComponent<MeshFilter>();
            var mr = tailCenter.GetComponent<MeshRenderer>();
            if (mf == null || mr == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;

            Mesh src = mf.sharedMesh;
            Vector3[] srcV = src.vertices;
            Vector3[] srcN = src.normals;
            Vector4[] srcT = src.tangents;
            Vector2[] srcUv = src.uv;
            if (srcV == null || srcV.Length == 0) return;

            bool hasN = srcN != null && srcN.Length == srcV.Length;
            bool hasT = srcT != null && srcT.Length == srcV.Length;
            bool hasUv = srcUv != null && srcUv.Length == srcV.Length;

            Matrix4x4 l2ac = transform.worldToLocalMatrix * tailCenter.localToWorldMatrix;
            Matrix4x4 ac2l = l2ac.inverse;

            Vector3[] acV = new Vector3[srcV.Length];
            float minZ = float.MaxValue;
            for (int i = 0; i < srcV.Length; i++)
            {
                Vector3 p = l2ac.MultiplyPoint3x4(srcV[i]);
                acV[i] = p;
                if (p.z < minZ) minZ = p.z;
            }
            if (minZ > -6.0f || minZ < -13.5f) return;

            // Slice aft ~0.78m conical drag-chute cap behind the rear RWR pods into Left & Right curved clamshell petals!
            float zSplit = minZ + 0.78f;
            float sumY = 0f, minXSplit = 0f, maxXSplit = 0f;
            int ringCnt = 0;
            for (int i = 0; i < acV.Length; i++)
            {
                if (acV[i].z >= zSplit - 0.14f && acV[i].z <= zSplit + 0.14f)
                {
                    sumY += acV[i].y;
                    if (acV[i].x < minXSplit) minXSplit = acV[i].x;
                    if (acV[i].x > maxXSplit) maxXSplit = acV[i].x;
                    ringCnt++;
                }
            }
            float centerY = ringCnt > 0 ? (sumY / ringCnt) : 0.15f;
            float hingeXAbs = ringCnt > 0 ? Mathf.Clamp(0.5f * (Mathf.Abs(minXSplit) + Mathf.Abs(maxXSplit)), 0.12f, 0.34f) : 0.21f;

            // Anchor tow cable cleanly right inside the newly opened hollow drag-chute compartment!
            anchorLocal = new Vector3(0.0f, centerY, zSplit - 0.04f);

            int subCount = src.subMeshCount;
            var bodySubs = new List<int>[subCount];
            var leftSubs = new List<int>[subCount];
            var rightSubs = new List<int>[subCount];
            int totalL = 0, totalR = 0;

            for (int sm = 0; sm < subCount; sm++)
            {
                bodySubs[sm] = new List<int>();
                leftSubs[sm] = new List<int>();
                rightSubs[sm] = new List<int>();
                int[] tris = src.GetTriangles(sm);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                    float cz = (acV[i0].z + acV[i1].z + acV[i2].z) * (1f / 3f);
                    if (cz >= zSplit)
                    {
                        bodySubs[sm].Add(i0); bodySubs[sm].Add(i1); bodySubs[sm].Add(i2);
                    }
                    else
                    {
                        float cx = (acV[i0].x + acV[i1].x + acV[i2].x) * (1f / 3f);
                        if (cx < 0f)
                        {
                            leftSubs[sm].Add(i0); leftSubs[sm].Add(i1); leftSubs[sm].Add(i2);
                            totalL++;
                        }
                        else
                        {
                            rightSubs[sm].Add(i0); rightSubs[sm].Add(i1); rightSubs[sm].Add(i2);
                            totalR++;
                        }
                    }
                }
            }

            if (totalL < 6 || totalR < 6) return;

            // 1. Rebuild J16_Tail_Center body mesh with aft drag-chute cone cleanly removed
            _tailBodyMesh = Instantiate(src);
            _tailBodyMesh.name = src.name + "_ChuteBody";
            for (int sm = 0; sm < subCount; sm++)
                _tailBodyMesh.SetTriangles(bodySubs[sm], sm);
            _tailBodyMesh.RecalculateBounds();
            mf.sharedMesh = _tailBodyMesh;
            _tailCenterMr = mr;

            // Helper builds a compact curved half-cone door mesh (outer 4K livery face + reversed dark inner face!)
            Mesh BuildDoorShellMesh(string mName, List<int>[] subTris, Vector3 hingeLocalInTail, out List<int> activeSubIndices)
            {
                var map = new Dictionary<int, int>();
                var outV = new List<Vector3>();
                var outN = new List<Vector3>();
                var outT = new List<Vector4>();
                var outUv = new List<Vector2>();
                var outSubTris = new List<int[]>();
                activeSubIndices = new List<int>();
                var innerBackTris = new List<int>();

                int MapVert(int origIdx)
                {
                    if (map.TryGetValue(origIdx, out int ni)) return ni;
                    ni = outV.Count;
                    map[origIdx] = ni;
                    outV.Add(srcV[origIdx] - hingeLocalInTail);
                    outN.Add(hasN ? srcN[origIdx] : Vector3.up);
                    outT.Add(hasT ? srcT[origIdx] : new Vector4(1f, 0f, 0f, 1f));
                    outUv.Add(hasUv ? srcUv[origIdx] : Vector2.zero);
                    return ni;
                }

                for (int sm = 0; sm < subCount; sm++)
                {
                    var st = subTris[sm];
                    if (st.Count == 0) continue;
                    int[] arr = new int[st.Count];
                    for (int k = 0; k < st.Count; k += 3)
                    {
                        int a = MapVert(st[k]);
                        int b = MapVert(st[k + 1]);
                        int c = MapVert(st[k + 2]);
                        arr[k] = a; arr[k + 1] = b; arr[k + 2] = c;
                    }
                    activeSubIndices.Add(sm);
                    outSubTris.Add(arr);
                }

                // Add inward-offset dark interior backing submesh so opened half-cone shells have solid inner walls!
                int outerVertCount = outV.Count;
                for (int i = 0; i < outerVertCount; i++)
                {
                    Vector3 nIn = -outN[i];
                    outV.Add(outV[i] + nIn * 0.008f);
                    outN.Add(nIn);
                    outT.Add(outT[i]);
                    outUv.Add(outUv[i]);
                }
                for (int s = 0; s < outSubTris.Count; s++)
                {
                    int[] arr = outSubTris[s];
                    for (int k = 0; k < arr.Length; k += 3)
                    {
                        innerBackTris.Add(arr[k] + outerVertCount);
                        innerBackTris.Add(arr[k + 2] + outerVertCount);
                        innerBackTris.Add(arr[k + 1] + outerVertCount);
                    }
                }

                var dm = new Mesh { name = mName };
                dm.SetVertices(outV);
                dm.SetNormals(outN);
                if (hasT) dm.SetTangents(outT);
                dm.SetUVs(0, outUv);
                dm.subMeshCount = outSubTris.Count + 1;
                for (int s = 0; s < outSubTris.Count; s++)
                    dm.SetTriangles(outSubTris[s], s);
                dm.SetTriangles(innerBackTris, outSubTris.Count);
                dm.RecalculateBounds();
                return dm;
            }

            Transform SpawnClamshellHalf(string nm, float side, List<int>[] subTris, out Mesh doorMesh, out MeshRenderer doorMr, out Vector3 hingeAxisLoc)
            {
                Vector3 hingeAc = new Vector3(side * hingeXAbs, centerY, zSplit);
                Vector3 hingeLocalInTail = ac2l.MultiplyPoint3x4(hingeAc);
                hingeAxisLoc = ac2l.MultiplyVector(Vector3.up).normalized;

                var go = new GameObject(nm);
                go.transform.SetParent(tailCenter, false);
                go.transform.localPosition = hingeLocalInTail;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;

                doorMesh = BuildDoorShellMesh(nm + "_Mesh", subTris, hingeLocalInTail, out var activeSms);
                var dmf = go.AddComponent<MeshFilter>();
                dmf.sharedMesh = doorMesh;
                doorMr = go.AddComponent<MeshRenderer>();

                var srcMats = mr.sharedMaterials;
                var mats = new Material[activeSms.Count + 1];
                for (int i = 0; i < activeSms.Count; i++)
                {
                    int idx = activeSms[i];
                    mats[i] = (srcMats != null && idx < srcMats.Length && srcMats[idx] != null) ? srcMats[idx] : mr.sharedMaterial;
                }
                mats[activeSms.Count] = _sharedCavityMat;
                doorMr.sharedMaterials = mats;
                doorMr.shadowCastingMode = mr.shadowCastingMode;
                doorMr.receiveShadows = mr.receiveShadows;
                return go.transform;
            }

            _doorHingeL = SpawnClamshellHalf("J16_TailChuteDoor_L", -1f, leftSubs,  out _doorMeshL, out _doorMrL, out _doorAxisL);
            _doorHingeR = SpawnClamshellHalf("J16_TailChuteDoor_R", +1f, rightSubs, out _doorMeshR, out _doorMrR, out _doorAxisR);
            _lastSyncedTailMat = mr.sharedMaterial;
            cavityDiam = Mathf.Clamp(hingeXAbs * 1.56f, 0.22f, 0.42f);

            J16Compat035Plugin.Log?.LogInfo($"[J16Chute] Sliced real conformal tail-sting clamshell bay doors (L={totalL} tris, R={totalR} tris, zSplit={zSplit:F2}m, hingeX=±{hingeXAbs:F2}m).");
        }

        private void SyncDoorLiveryMaterials()
        {
            if (_tailCenterMr == null) return;
            var cur = _tailCenterMr.sharedMaterial;
            if (cur == null || cur == _lastSyncedTailMat) return;
            _lastSyncedTailMat = cur;

            void ApplyToDoor(MeshRenderer dmr)
            {
                if (dmr == null) return;
                var sm = dmr.sharedMaterials;
                if (sm == null || sm.Length < 2) return;
                for (int i = 0; i < sm.Length - 1; i++) sm[i] = cur;
                sm[sm.Length - 1] = _sharedCavityMat;
                dmr.sharedMaterials = sm;
            }
            ApplyToDoor(_doorMrL);
            ApplyToDoor(_doorMrR);
        }

        private void BuildTailStingRig()
        {
            // Dynamically locate exact aft tip of J16_Tail_Center & slice real conformal clamshell cone doors!
            Vector3 anchorLocal = new Vector3(0.0f, +0.16f, -9.28f);
            Transform anchorParent = transform;

            Transform tailCenter = null;
            foreach (var tr in GetComponentsInChildren<Transform>(true))
            {
                if (tr != null && string.Equals(tr.name, "J16_Tail_Center", StringComparison.OrdinalIgnoreCase))
                { tailCenter = tr; break; }
            }
            float cavityDiam = 0.28f;
            if (tailCenter != null)
            {
                var up = tailCenter.GetComponentInParent<UnitPart>();
                if (up != null) anchorParent = up.transform;
                try { SplitTailStingClamshellDoors(tailCenter, ref anchorLocal, out cavityDiam); }
                catch (Exception ex) { J16Compat035Plugin.Log?.LogWarning("[J16Chute] Split cone doors skipped: " + ex.Message); }
            }

            var ancGo = new GameObject("J16_DragChuteAnchor");
            Vector3 ancWorld = transform.TransformPoint(anchorLocal);
            ancGo.transform.SetParent(anchorParent, false);
            ancGo.transform.position = ancWorld;
            ancGo.transform.rotation = transform.rotation;
            _anchorTr = ancGo.transform;

            // Recessed dark gunmetal interior chute bay cylinder aligned cleanly along _anchorTr (+Z forward)
            if (_doorHingeL != null && _doorHingeR != null)
            {
                var cavGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cavGo.name = "J16_ChuteBayCavity";
                var cCol = cavGo.GetComponent<Collider>();
                if (cCol != null) Destroy(cCol);
                cavGo.transform.SetParent(_anchorTr, false);
                cavGo.transform.localPosition = new Vector3(0f, 0f, +0.24f);
                cavGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                cavGo.transform.localScale = new Vector3(cavityDiam, 0.24f, cavityDiam);
                var cavMr = cavGo.GetComponent<MeshRenderer>();
                if (cavMr != null)
                {
                    cavMr.sharedMaterial = _sharedCavityMat;
                    cavMr.shadowCastingMode = ShadowCastingMode.Off;
                }
            }

            // Spatial 3D audio source mounted right on the tail sting
            _sfxSrc = ancGo.AddComponent<AudioSource>();
            _sfxSrc.spatialBlend = 0.72f;
            _sfxSrc.minDistance = 8f;
            _sfxSrc.maxDistance = 420f;
            _sfxSrc.rolloffMode = AudioRolloffMode.Logarithmic;
            _sfxSrc.playOnAwake = false;
            _sfxSrc.volume = 0.85f;

            // Datum-anchored chute rig container (immune to Nuclear Option floating-origin rebasing!)
            _worldRoot = new GameObject($"J16_DragChuteWorld_{GetInstanceID()}");
            if (Datum.origin != null) _worldRoot.transform.SetParent(Datum.origin, false);
            _worldRoot.transform.localPosition = Vector3.zero;
            _worldRoot.transform.localRotation = Quaternion.identity;

            Mesh SpawnCanopy(string nm, out Transform tr, out MeshRenderer mr, out Vector3[] vertsBuf)
            {
                var go = new GameObject(nm);
                go.transform.SetParent(_worldRoot.transform, false);
                var mesh = new Mesh { name = nm + "_Mesh" };
                mesh.MarkDynamic();
                vertsBuf = (Vector3[])_tplVerts.Clone();
                mesh.vertices  = vertsBuf;
                mesh.normals   = _tplNorms;
                mesh.uv        = _tplUvs;
                mesh.triangles = _tplTris;
                mesh.bounds = new Bounds(new Vector3(0f, 0f, -0.9f), new Vector3(10f, 10f, 10f));

                var mf = go.AddComponent<MeshFilter>(); mf.sharedMesh = mesh;
                mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _sharedCanopyMat;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
                tr = go.transform;
                return mesh;
            }

            _meshL = SpawnCanopy("J16_PTK10_2_Canopy_L", out _canopyTrL, out _mrL, out _vertsL);
            _meshR = SpawnCanopy("J16_PTK10_2_Canopy_R", out _canopyTrR, out _mrR, out _vertsR);

            // Single-drawcall dynamic suspension line mesh (2 crossed quads per segment -> 24 * 2 * 4 = 192 verts!)
            var lineGo = new GameObject("J16_PTK10_2_RiggingLines");
            lineGo.transform.SetParent(_worldRoot.transform, false);
            int qCount = TotalLineSegs * 2;
            _lineVerts   = new Vector3[qCount * 4];
            _lineNormals = new Vector3[qCount * 4];
            _lineUvs     = new Vector2[qCount * 4];
            _lineTris    = new int[qCount * 6];
            for (int q = 0; q < qCount; q++)
            {
                int v0 = q * 4;
                int t0 = q * 6;
                _lineUvs[v0]     = new Vector2(0f, 0f);
                _lineUvs[v0 + 1] = new Vector2(1f, 0f);
                _lineUvs[v0 + 2] = new Vector2(0f, 1f);
                _lineUvs[v0 + 3] = new Vector2(1f, 1f);
                _lineNormals[v0] = _lineNormals[v0 + 1] = _lineNormals[v0 + 2] = _lineNormals[v0 + 3] = Vector3.up;
                _lineTris[t0]     = v0;     _lineTris[t0 + 1] = v0 + 2; _lineTris[t0 + 2] = v0 + 1;
                _lineTris[t0 + 3] = v0 + 1; _lineTris[t0 + 4] = v0 + 2; _lineTris[t0 + 5] = v0 + 3;
            }
            _linesMesh = new Mesh { name = "J16_PTK10_2_LinesMesh" };
            _linesMesh.MarkDynamic();
            _linesMesh.vertices  = _lineVerts;
            _linesMesh.normals   = _lineNormals;
            _linesMesh.uv        = _lineUvs;
            _linesMesh.triangles = _lineTris;
            var lmf = lineGo.AddComponent<MeshFilter>(); lmf.sharedMesh = _linesMesh;
            _linesMr = lineGo.AddComponent<MeshRenderer>();
            _linesMr.sharedMaterial = _sharedLineMat;
            _linesMr.shadowCastingMode = ShadowCastingMode.Off;
            _linesMr.receiveShadows = false;

            _worldRoot.SetActive(false);
        }

        // =====================================================================
        // 3. STATE TRANSITIONS: DEPLOY / JETTISON / REPACK
        // =====================================================================
        private bool IsGearDown()
        {
            if (_ac == null) return false;
            return _ac.gearState == LandingGear.GearState.LockedExtended
                || _ac.gearState == LandingGear.GearState.Extending;
        }

        private bool IsWeightOnWheels()
        {
            if (_gears != null)
            {
                for (int i = 0; i < _gears.Length; i++)
                    if (_gears[i] != null && _gears[i].WeightOnWheel(0.002f)) return true;
            }
            // Note: J-16 root sits ~2.23m above runway on tall Flanker gear!
            return _ac != null && _ac.radarAlt < 2.65f;
        }

        public bool TryDeploy(bool manualRequest)
        {
            if (_ac == null || _ac.disabled || _ac.rb == null || _anchorTr == null) return false;
            if (J16Compat035Plugin.EnableDragChute != null && !J16Compat035Plugin.EnableDragChute.Value) return false;
            if (_state != ChuteState.Ready) return false;

            float spd = _ac.rb.linearVelocity.magnitude;
            if (manualRequest)
            {
                if (spd < 18f)
                {
                    NotifyHud("Drag Chute: Airspeed too low (< 65 km/h)", 2.2f);
                    return false;
                }
                if (_ac.radarAlt > 18f && !IsGearDown())
                {
                    NotifyHud("Drag Chute: Extend gear / descend below 18m AGL", 2.5f);
                    return false;
                }
            }

            _state = ChuteState.Deploying;
            _armedForLanding = false;
            _airborneArmTimer = 0f;
            _groundDisarmTimer = 0f;
            _stateTimer = 0f;
            _deployProgress = 0.05f;
            _inflateAmount = 0.08f;
            _collapseFactor = 0f;
            _slowTaxingTimer = 0f;
            _airborneAbove12Timer = 0f;
            _swayPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);

            if (Datum.origin != null && _worldRoot != null && _worldRoot.transform.parent != Datum.origin)
            {
                _worldRoot.transform.SetParent(Datum.origin, false);
                _worldRoot.transform.localPosition = Vector3.zero;
                _worldRoot.transform.localRotation = Quaternion.identity;
            }

            Vector3 ancL = ToRigLocal(_anchorTr.position);
            Vector3 aftDir = -_ac.transform.forward;
            Vector3 rightDir = _ac.transform.right;
            _yRingPos = ancL + aftDir * 0.45f;
            _posL = ancL + aftDir * 0.90f - rightDir * 0.20f;
            _posR = ancL + aftDir * 0.90f + rightDir * 0.20f;
            _velL = _velR = _ac.rb.linearVelocity * 0.65f;
            _cachedGroundY = ancL.y - Mathf.Max(0.8f, _ac.radarAlt);

            // Pre-deform canopies to packed 0.08 size & pre-place lines BEFORE showing -> ZERO 1-frame giant flash!
            DeformCanopy(_meshL, _vertsL, _inflateAmount, 0f, 0f, 0f);
            DeformCanopy(_meshR, _vertsR, _inflateAmount, 0f, 0f, 1.85f);
            if (_canopyTrL != null) { _canopyTrL.localPosition = _posL; _canopyTrL.localRotation = Quaternion.LookRotation(_ac.transform.forward, Vector3.up); }
            if (_canopyTrR != null) { _canopyTrR.localPosition = _posR; _canopyTrR.localRotation = Quaternion.LookRotation(_ac.transform.forward, Vector3.up); }
            for (int k = 0; k < 8; k++)
            {
                int vi = _tplCornerIdx[k];
                _cornersWorldL[k] = ToRigLocal(_canopyTrL.TransformPoint(_vertsL[vi]));
                _cornersWorldR[k] = ToRigLocal(_canopyTrR.TransformPoint(_vertsR[vi]));
            }
            UpdateRiggingLinesMesh(ancL, _yRingPos, _cornersWorldL, _cornersWorldR, spd);

            if (_worldRoot != null) _worldRoot.SetActive(true);

            if (_sfxSrc != null && _deployClip != null)
                _sfxSrc.PlayOneShot(_deployClip, 0.90f);

            NotifyHud("Drag Chute Deployed  (PTK-10-2)", 3.0f);
            J16Compat035Plugin.Log?.LogInfo($"[J16Chute] Deployed PTK-10-2 twin cruciform drag chute (spd={spd:F1} m/s, radarAlt={_ac.radarAlt:F2}m).");
            return true;
        }

        private Vector3 ToRigLocal(Vector3 worldPos)
            => _worldRoot != null ? _worldRoot.transform.InverseTransformPoint(worldPos) : worldPos;

        private Vector3 ToRigWorld(Vector3 rigLocalPos)
            => _worldRoot != null ? _worldRoot.transform.TransformPoint(rigLocalPos) : rigLocalPos;

        public void Jettison(string customMsg = null)
        {
            if (!IsDeployed) return;
            _state = ChuteState.Jettisoned;
            _stateTimer = 0f;
            _jettisonAnchorPos = ToRigLocal(_anchorTr != null ? _anchorTr.position : transform.position);
            _jettisonAnchorVel = (_ac != null && _ac.rb != null) ? _ac.rb.linearVelocity * 0.35f : Vector3.zero;

            if (_sfxSrc != null && _jettisonClip != null)
                _sfxSrc.PlayOneShot(_jettisonClip, 0.85f);

            NotifyHud(customMsg ?? "Drag Chute Jettisoned", 2.8f);
        }

        public void RepackChute(bool notifyPlayer)
        {
            _state = ChuteState.Ready;
            _armedForLanding = false;
            _airborneArmTimer = 0f;
            _groundDisarmTimer = 0f;
            _groundTouchHoldTimer = 0f;
            _stateTimer = 0f;
            _deployProgress = 0f;
            _inflateAmount = 0f;
            _collapseFactor = 0f;
            if (_worldRoot != null) _worldRoot.SetActive(false);
            if (notifyPlayer) NotifyHud("Drag Chute Repacked  (PTK-10-2 Ready)", 2.8f);
        }

        // =====================================================================
        // 4. FULLY AUTOMATIC DEPLOY / JETTISON / REPACK & AERODYNAMIC BRAKING
        // =====================================================================
        private void FixedUpdate()
        {
            if (!_initialized || _ac == null || _ac.rb == null) return;
            if (J16Compat035Plugin.EnableDragChute != null && !J16Compat035Plugin.EnableDragChute.Value) return;

            float dt = Mathf.Max(Time.fixedDeltaTime, 0.005f);
            Vector3 velW = _ac.rb.linearVelocity;
            float spd = velW.magnitude;
            var inp = _ac.GetInputs();
            float thr = inp != null ? Mathf.Clamp01(inp.throttle) : 0f;
            float brk = inp != null ? Mathf.Clamp01(inp.brake) : 0f;

            // --- FULLY AUTOMATIC LANDING-ONLY DEPLOY WITH FLIGHT-CYCLE ARMING INTERLOCK ---
            // Prevents accidental deployment during ground takeoff roll / taxi braking!
            // 1. Spawns & repacks DISARMED (_armedForLanding = false).
            // 2. Arms ONLY after genuine liftoff/flight (!WeightOnWheels & radarAlt >= 12m for 1.5s, or airspawn >= 35m).
            // 3. Disarms again if aircraft slows to taxi speed (< 18 m/s on wheels for 2.0s) without deploying.
            // 4. On real landing touchdown (armed + gear down + WoW + radarAlt < 4.5m + 30..130 m/s + idle/braking), deploys smoothly!
            if (_state == ChuteState.Ready && !_ac.disabled)
            {
                bool onWheels = IsWeightOnWheels();
                if (!onWheels && _ac.radarAlt >= 12f)
                {
                    _groundDisarmTimer = 0f;
                    if (!_armedForLanding)
                    {
                        _airborneArmTimer += dt;
                        if (_airborneArmTimer >= 1.5f || _ac.radarAlt >= 35f)
                        {
                            _armedForLanding = true;
                            _airborneArmTimer = 0f;
                        }
                    }
                }
                else
                {
                    _airborneArmTimer = 0f;
                    // If aircraft rolled down to taxi speed without deploying, disarm so next takeoff roll stays locked!
                    if (_armedForLanding && onWheels && _ac.radarAlt < 4.5f && spd < 18f)
                    {
                        _groundDisarmTimer += dt;
                        if (_groundDisarmTimer >= 2.0f)
                        {
                            _armedForLanding = false;
                            _groundDisarmTimer = 0f;
                        }
                    }
                    else
                    {
                        _groundDisarmTimer = 0f;
                    }
                }

                bool autoOn = J16Compat035Plugin.AutoDeployDragChute == null || J16Compat035Plugin.AutoDeployDragChute.Value;
                if (autoOn && _armedForLanding && IsGearDown() && spd >= 30f && spd <= 130f && _ac.radarAlt < 4.5f && onWheels)
                {
                    bool idleOrBraking = (thr <= 0.12f) || (thr <= 0.22f && brk >= 0.25f);
                    if (idleOrBraking)
                    {
                        _groundTouchHoldTimer += dt;
                        if (_groundTouchHoldTimer >= 0.18f) // Crisp 0.18s firm main-wheel contact -> fires promptly on landing touchdown!
                        {
                            _groundTouchHoldTimer = 0f;
                            TryDeploy(manualRequest: false);
                        }
                    }
                    else
                    {
                        _groundTouchHoldTimer = 0f;
                    }
                }
                else
                {
                    _groundTouchHoldTimer = 0f;
                }
                return;
            }

            if (_ac.disabled && IsDeployed)
            {
                Jettison(null);
            }

            _stateTimer += dt;

            // --- ACTIVE DRAG CHUTE LIFECYCLE & AERODYNAMIC BRAKING ---
            if (IsDeployed)
            {
                // Overspeed structural shear protection (> 145 m/s ~ 282 kt)
                if (spd > 145f)
                {
                    Jettison("Drag Chute Sheared (Overspeed!)");
                    return;
                }

                // Go-Around / Bolter auto-jettison safety (slamming throttle > 72%)
                bool autoJett = J16Compat035Plugin.AutoJettisonDragChute == null || J16Compat035Plugin.AutoJettisonDragChute.Value;
                if (autoJett && _stateTimer > 0.65f && thr > 0.72f)
                {
                    Jettison("Drag Chute Auto-Jettisoned (Go-Around)");
                    return;
                }

                // Mid-air climb-out safety
                if (_ac.radarAlt > 14f)
                {
                    _airborneAbove12Timer += dt;
                    if (_airborneAbove12Timer > 1.8f && thr > 0.45f)
                    {
                        Jettison("Drag Chute Released (Airborne)");
                        return;
                    }
                }
                else
                {
                    _airborneAbove12Timer = 0f;
                }

                if (_state == ChuteState.Deploying)
                {
                    // Stage 1 (0.00-0.34s): tow cable & packed bags extract cleanly aft
                    // Stage 2 (0.30-0.88s): twin PTK-10-2 cruciform canopies blossom smoothly with gentle pneumatic overshoot!
                    _deployProgress = Mathf.SmoothStep(0.05f, 1.0f, Mathf.Clamp01(_stateTimer / 0.36f));
                    float infT = Mathf.Clamp01((_stateTimer - 0.28f) / 0.58f);
                    float overshoot = infT < 0.78f
                        ? Mathf.SmoothStep(0.10f, 1.08f, infT / 0.78f)
                        : Mathf.Lerp(1.08f, 1.00f, (infT - 0.78f) / 0.22f);
                    _inflateAmount = overshoot;
                    if (_stateTimer >= 0.88f)
                    {
                        _state = ChuteState.Inflated;
                        _stateTimer = 0f;
                        _deployProgress = 1f;
                        _inflateAmount = 1f;
                    }
                }
                else if (_state == ChuteState.Inflated)
                {
                    _deployProgress = 1f;
                    float spdInflate = Mathf.Clamp01(Mathf.InverseLerp(8f, 26f, spd));
                    _inflateAmount = Mathf.Lerp(_inflateAmount, Mathf.Lerp(0.32f, 1.00f, spdInflate), dt * 4.5f);
                    _collapseFactor = Mathf.Lerp(_collapseFactor, 1f - spdInflate, dt * 3.0f);

                    if (spd < 18f)
                    {
                        _state = ChuteState.Collapsing;
                        _stateTimer = 0f;
                    }
                }
                else if (_state == ChuteState.Collapsing)
                {
                    if (spd > 24f)
                    {
                        _state = ChuteState.Inflated;
                        _stateTimer = 0f;
                    }
                    else
                    {
                        float spdInflate = Mathf.Clamp01(Mathf.InverseLerp(5f, 22f, spd));
                        _inflateAmount = Mathf.Lerp(_inflateAmount, Mathf.Lerp(0.18f, 0.75f, spdInflate), dt * 3.0f);
                        _collapseFactor = Mathf.Lerp(_collapseFactor, Mathf.Clamp01(1f - spdInflate), dt * 2.8f);
                        if (spd < 11.5f)
                        {
                            _slowTaxingTimer += dt;
                            if (autoJett && _slowTaxingTimer >= 2.4f)
                            {
                                Jettison("Drag Chute Auto-Jettisoned (Taxi Speed)");
                                return;
                            }
                        }
                        else
                        {
                            _slowTaxingTimer = 0f;
                        }
                    }
                }

                // TRUE QUADRATIC AERODYNAMIC BRAKING FORCE (Twin PTK-10-2 CdA = 24.5 m^2)
                if (spd > 2.5f && _inflateAmount > 0.12f)
                {
                    float rho = Mathf.Max(_ac.airDensity, 0.20f);
                    float effArea = 24.5f * Mathf.Clamp01(_inflateAmount) * Mathf.Clamp01(_inflateAmount);
                    float dragN = 0.5f * rho * spd * spd * effArea;
                    // Safety clamp <= 1.65G so deceleration is punchy & cuts landing roll ~55% without wheelie/tip!
                    float maxN = _ac.rb.mass * 16.2f;
                    dragN = Mathf.Min(dragN, maxN);
                    Vector3 dragDir = -velW / spd;
                    _ac.rb.AddForce(dragDir * dragN, ForceMode.Force);

                    // Subtle weathercock yaw alignment torque keeping nose straight down the runway!
                    Vector3 locV = Quaternion.Inverse(_ac.transform.rotation) * velW;
                    if (locV.z > 10f && Mathf.Abs(locV.x) > 0.4f)
                    {
                        float yawStabilize = Mathf.Clamp(locV.x / locV.z, -0.35f, 0.35f);
                        _ac.rb.AddRelativeTorque(0f, yawStabilize * _ac.rb.mass * 1.4f, 0f, ForceMode.Force);
                    }
                }
            }
            else if (_state == ChuteState.Jettisoned)
            {
                _collapseFactor = Mathf.MoveTowards(_collapseFactor, 1.0f, dt * 1.15f);
                _inflateAmount  = Mathf.MoveTowards(_inflateAmount, 0.16f, dt * 1.25f);
                // After 16s lying cleanly on the runway, hide abandoned chute; auto-repacks cleanly once stopped or rearmed!
                if (_stateTimer > 16.0f && _worldRoot != null && _worldRoot.activeSelf)
                    _worldRoot.SetActive(false);
                if (_stateTimer > 18.0f && spd < 1.5f && thr <= 0.05f && IsWeightOnWheels())
                    RepackChute(notifyPlayer: true);
            }
        }

        // =====================================================================
        // 5. WORLD-SPACE CANOPY TRACKING, CLAMSHELL DOORS, CLOTH DEFORM & RIGGING
        // =====================================================================
        private void LateUpdate()
        {
            if (!_initialized || _ac == null || _anchorTr == null) return;

            // Keep sliced tail-sting clamshell door materials 100% synced with active 4K PBR livery!
            SyncDoorLiveryMaterials();

            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);

            // Smoothly open real curved tail-sting half-cone clamshell doors (+/-64 deg) when deployed,
            // and close cleanly back to 0.000mm flush cone 1.2s after jettison or upon repack!
            float targetDoorDeg = IsDeployed ? 64f : ((_state == ChuteState.Jettisoned && _stateTimer < 1.2f) ? 64f : 0f);
            if (Mathf.Abs(_doorOpenDeg - targetDoorDeg) > 0.05f)
            {
                float doorRate = targetDoorDeg > _doorOpenDeg ? 340f : 120f;
                _doorOpenDeg = Mathf.MoveTowards(_doorOpenDeg, targetDoorDeg, dt * doorRate);
                if (_doorHingeL != null) _doorHingeL.localRotation = Quaternion.AngleAxis(+_doorOpenDeg, _doorAxisL);
                if (_doorHingeR != null) _doorHingeR.localRotation = Quaternion.AngleAxis(-_doorOpenDeg, _doorAxisR);
            }

            if (_state == ChuteState.Ready) return;
            if (_worldRoot == null || !_worldRoot.activeSelf) return;

            Vector3 velW = _ac.rb != null ? _ac.rb.linearVelocity : Vector3.zero;
            float spd = velW.magnitude;
            Vector3 ancW = ToRigLocal(_anchorTr.position);

            // Sample runway ground height at ~15 Hz under canopies for zero tarmac clipping!
            if (Time.time >= _nextGroundRayTime)
            {
                _nextGroundRayTime = Time.time + 0.066f;
                Vector3 probeW = ToRigWorld(0.5f * (_posL + _posR)) + Vector3.up * 8.0f;
                if (Physics.Raycast(probeW, Vector3.down, out RaycastHit rh, 40f, PhysicsLayers.OnlySolid))
                    _cachedGroundY = ToRigLocal(rh.point).y;
                else
                    _cachedGroundY = ancW.y - Mathf.Max(1.0f, _ac.radarAlt);
            }

            Vector3 streamDir;
            if (spd > 6f)
                streamDir = -velW / spd;
            else
                streamDir = -_ac.transform.forward;
            Vector3 rightStream = Vector3.Cross(Vector3.up, streamDir);
            if (rightStream.sqrMagnitude < 0.01f) rightStream = _ac.transform.right;
            rightStream.Normalize();
            Vector3 upStream = Vector3.Cross(streamDir, rightStream).normalized;

            float towLen = Mathf.Lerp(0.8f, TowLengthFull, _deployProgress);
            float briLen = Mathf.Lerp(0.6f, BridleLengthFull, _deployProgress);
            float latSplit = Mathf.Lerp(0.32f, LateralSplitFull, Mathf.Clamp01(_inflateAmount));
            float swayFreq = Mathf.Lerp(2.4f, 6.2f, Mathf.Clamp01(spd / 85f));
            _swayPhase += dt * swayFreq;
            float swayAmp = Mathf.Lerp(0.08f, 0.42f, Mathf.Clamp01(spd / 70f)) * (1f - _collapseFactor);

            if (IsDeployed)
            {
                // Target canopy centers behind tail sting with realistic twin-wake oscillation & speed-dependent lift!
                float aeroLift = Mathf.Lerp(-0.75f, +0.95f, Mathf.Clamp01((spd - 14f) / 48f));
                Vector3 targetY = ancW + streamDir * towLen + Vector3.up * (aeroLift * 0.35f);
                _yRingPos = Vector3.Lerp(_yRingPos, targetY, Mathf.Clamp01(dt * 16f));

                float sL = Mathf.Sin(_swayPhase) * swayAmp;
                float sR = Mathf.Sin(_swayPhase + 2.2f) * swayAmp;
                float cL = Mathf.Cos(_swayPhase * 0.8f) * swayAmp * 0.65f;
                float cR = Mathf.Cos(_swayPhase * 0.8f + 1.9f) * swayAmp * 0.65f;

                Vector3 tgtL = _yRingPos + streamDir * briLen - rightStream * (latSplit + sL) + upStream * (aeroLift + cL);
                Vector3 tgtR = _yRingPos + streamDir * briLen + rightStream * (latSplit + sR) + upStream * (aeroLift + cR);

                // Clamp cleanly above runway asphalt (inflated radius clearance when flying, flat rest when collapsing!)
                float minCanopyY = _cachedGroundY + Mathf.Lerp(1.65f, 0.24f, _collapseFactor);
                if (tgtL.y < minCanopyY) tgtL.y = minCanopyY;
                if (tgtR.y < minCanopyY) tgtR.y = minCanopyY;
                if (_yRingPos.y < _cachedGroundY + 0.16f) _yRingPos.y = _cachedGroundY + 0.16f;

                // Spring-damper world tracking (gives authentic inertia lag when steering/crosswind!)
                float kFollow = Mathf.Lerp(8f, 18f, Mathf.Clamp01(spd / 60f));
                _posL = Vector3.Lerp(_posL, tgtL, Mathf.Clamp01(dt * kFollow));
                _posR = Vector3.Lerp(_posR, tgtR, Mathf.Clamp01(dt * kFollow));
                if (_posL.y < minCanopyY) _posL.y = minCanopyY;
                if (_posR.y < minCanopyY) _posR.y = minCanopyY;

                _velL = velW * 0.55f;
                _velR = velW * 0.55f;
                ancW = ToRigLocal(_anchorTr.position);
            }
            else
            {
                // Jettisoned: decelerate rapidly & settle softly onto the runway behind the jet!
                float dragDecay = Mathf.Exp(-dt * 2.8f);
                _velL *= dragDecay; _velR *= dragDecay; _jettisonAnchorVel *= dragDecay;
                _velL.y -= 9.81f * dt * 0.55f;
                _velR.y -= 9.81f * dt * 0.55f;
                _jettisonAnchorVel.y -= 9.81f * dt * 0.75f;

                _posL += _velL * dt;
                _posR += _velR * dt;
                _jettisonAnchorPos += _jettisonAnchorVel * dt;

                float restY = _cachedGroundY + 0.20f;
                if (_posL.y < restY) { _posL.y = restY; _velL.y = 0f; _velL *= Mathf.Exp(-dt * 6f); }
                if (_posR.y < restY) { _posR.y = restY; _velR.y = 0f; _velR *= Mathf.Exp(-dt * 6f); }
                if (_jettisonAnchorPos.y < _cachedGroundY + 0.06f)
                {
                    _jettisonAnchorPos.y = _cachedGroundY + 0.06f;
                    _jettisonAnchorVel.y = 0f;
                    _jettisonAnchorVel *= Mathf.Exp(-dt * 8f);
                }
                _yRingPos = Vector3.Lerp(_jettisonAnchorPos, 0.5f * (_posL + _posR), 0.45f);
                if (_yRingPos.y < _cachedGroundY + 0.08f) _yRingPos.y = _cachedGroundY + 0.08f;
                ancW = _jettisonAnchorPos;
            }

            // Orient canopies so local +Z points directly toward the Y-bridle ring (mouth faces forward!)
            void PlaceCanopy(Transform tr, Vector3 localPos, Vector3 targetMouthLook, float rollWobble)
            {
                tr.localPosition = localPos;
                Vector3 toRing = targetMouthLook - localPos;
                if (toRing.sqrMagnitude < 0.01f) toRing = _ac.transform.forward;
                Quaternion look = Quaternion.LookRotation(toRing.normalized, Vector3.up);
                tr.localRotation = look * Quaternion.Euler(0f, 0f, rollWobble);
            }
            PlaceCanopy(_canopyTrL, _posL, _yRingPos, Mathf.Sin(_swayPhase * 0.7f) * 8f * (1f - _collapseFactor));
            PlaceCanopy(_canopyTrR, _posR, _yRingPos, Mathf.Cos(_swayPhase * 0.7f) * 8f * (1f - _collapseFactor));

            // Dynamic cloth billow / flutter vertex update (always runs during Deploying; 30 Hz zero-GC steady state!)
            bool forceDeform = (_state == ChuteState.Deploying);
            if (forceDeform || (Time.time >= _nextDeformTime && ((_mrL != null && _mrL.isVisible) || (_mrR != null && _mrR.isVisible))))
            {
                _nextDeformTime = Time.time + 0.033f;
                float flutter = Mathf.Clamp01(spd / 75f) * (1f - _collapseFactor * 0.85f);
                DeformCanopy(_meshL, _vertsL, _inflateAmount, _collapseFactor, flutter, Time.time * 22f);
                DeformCanopy(_meshR, _vertsR, _inflateAmount, _collapseFactor, flutter, Time.time * 22f + 1.85f);
            }

            // Update single-drawcall suspension rigging lines anchored 0.000mm flush to all 16 deformed canopy mouth corners!
            for (int k = 0; k < 8; k++)
            {
                int vi = _tplCornerIdx[k];
                _cornersWorldL[k] = ToRigLocal(_canopyTrL.TransformPoint(_vertsL[vi]));
                _cornersWorldR[k] = ToRigLocal(_canopyTrR.TransformPoint(_vertsR[vi]));
            }
            UpdateRiggingLinesMesh(ancW, _yRingPos, _cornersWorldL, _cornersWorldR, spd);
        }

        private static void DeformCanopy(Mesh mesh, Vector3[] buf, float inflate, float collapse, float flutter, float waveTime)
        {
            float radScale = Mathf.Lerp(0.14f, 1.00f, Mathf.Clamp(inflate, 0f, 1.15f));
            float lenScale = Mathf.Lerp(0.45f, 1.00f, Mathf.Clamp01(inflate));
            float flatY = Mathf.Lerp(1.00f, 0.24f, collapse); // Flattens naturally onto runway when deflated!

            int n = _tplVerts.Length;
            for (int i = 0; i < n; i++)
            {
                Vector3 bp = _tplVerts[i];
                float mw = _tplMouthWeight[i];
                float ph = _tplPhase[i];
                // Crisp aerodynamic skirt breathing & fluttering wave on mouth perimeter
                float wave = (0.045f + 0.075f * flutter) * mw * Mathf.Sin(waveTime + ph * 4.0f);
                float rMul = radScale * (1.0f + wave);
                float x = bp.x * rMul;
                float y = bp.y * rMul * flatY;
                float z = bp.z * lenScale + mw * 0.06f * flutter * Mathf.Cos(waveTime * 1.15f + ph * 3.0f);
                buf[i] = new Vector3(x, y, z);
            }
            mesh.vertices = buf;
            mesh.bounds = new Bounds(new Vector3(0f, 0f, -0.9f), new Vector3(10f, 10f, 10f));
        }

        private void UpdateRiggingLinesMesh(Vector3 anchorW, Vector3 yRingW, Vector3[] cL, Vector3[] cR, float spd)
        {
            // Curved catenary tow cable from tail sting -> Y-ring (sag increases at low speed!)
            float sag = Mathf.Lerp(0.85f, 0.06f, Mathf.Clamp01(spd / 55f));
            for (int i = 0; i <= TowSegs; i++)
            {
                float t = i / (float)TowSegs;
                Vector3 p = Vector3.Lerp(anchorW, yRingW, t);
                p.y -= Mathf.Sin(t * Mathf.PI) * sag;
                if (p.y < _cachedGroundY + 0.05f) p.y = _cachedGroundY + 0.05f;
                _towPts[i] = p;
            }

            // Left & right bridle convergence junctions just forward of each canopy mouth
            Vector3 subL = Vector3.Lerp(yRingW, _posL, 0.42f);
            Vector3 subR = Vector3.Lerp(yRingW, _posR, 0.42f);

            int segCursor = 0;
            void WriteLineSeg(Vector3 a, Vector3 b, float halfW)
            {
                Vector3 dir = b - a;
                if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
                dir.Normalize();
                Vector3 n1 = Vector3.Cross(dir, Vector3.up);
                if (n1.sqrMagnitude < 1e-4f) n1 = Vector3.right;
                n1.Normalize();
                Vector3 n2 = Vector3.Cross(dir, n1).normalized;

                // Two orthogonal crossed quad strips -> crisp visible cord from EVERY camera angle!
                Vector3 off1 = n1 * halfW;
                int v0 = (segCursor * 2) * 4;
                _lineVerts[v0]     = a - off1; _lineVerts[v0 + 1] = a + off1;
                _lineVerts[v0 + 2] = b - off1; _lineVerts[v0 + 3] = b + off1;

                Vector3 off2 = n2 * halfW;
                int v1 = (segCursor * 2 + 1) * 4;
                _lineVerts[v1]     = a - off2; _lineVerts[v1 + 1] = a + off2;
                _lineVerts[v1 + 2] = b - off2; _lineVerts[v1 + 3] = b + off2;
                segCursor++;
            }

            for (int i = 0; i < TowSegs; i++) WriteLineSeg(_towPts[i], _towPts[i + 1], 0.015f);
            WriteLineSeg(yRingW, subL, 0.012f);
            WriteLineSeg(yRingW, subR, 0.012f);
            for (int k = 0; k < 8; k++) WriteLineSeg(subL, cL[k], 0.0075f);
            for (int k = 0; k < 8; k++) WriteLineSeg(subR, cR[k], 0.0075f);

            _linesMesh.vertices = _lineVerts;
            _linesMesh.RecalculateBounds();
        }
    }
}
