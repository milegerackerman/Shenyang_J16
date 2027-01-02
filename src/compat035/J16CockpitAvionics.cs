using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace J16Compat035
{
    // =========================================================================
    // NEXT-GEN PLAAF J-16 BLOCK-II WIDESCREEN 3072x704 (1.455:1 TRUE ASPECT!) AVIONICS ENGINE (v8.0)
    //   - Matched 1:1 to real j_16_0.glb widescreen MFDs (32.5x21.8cm = 1.49:1) -> PERFECT CIRCLES, ZERO STRETCH!
    //   - Tile 0 [0..1024 x 0..704]    -> KLJ-7A AESA FCR + Polar Arcs + Sweep Fan + Track Tags + Right Flight Sidebar + Optics PiP
    //   - Tile 1 [1024..2048 x 0..704] -> Twin 270-deg WS-15 FADEC + 9400kg Fuel + 12 Live Pylon LEDs + 8-Row Zebra SMS + 6 Pills
    //   - Tile 2 [2048..3072 x 0..704] -> Widescreen 1024x704 ISFD with Numbered Pitch Ladder, Rotating Bank Pointer & IAS/ALT/HDG
    //   - Full 10 Hz Day/Night Dimmer across Front/Rear MFDs, UFCP, Real War Thunder Cockpit Backlight & Tinted Mirrors!
    // =========================================================================
    public class J16CockpitDisplayController : MonoBehaviour
    {
        private const int StudioLayer = 16;
        private const float TileW = 1024f;
        private const float TileH = 704f;
        private const float AtlasW = 3072f;
        private const float AtlasH = 704f;
        private const float HalfH = 352f;
        private const float BootDuration = 4.20f;
        private const int MaxBlips = 24;
        private const int MaxBlipTags = 8;
        private const float RadarMaxRangeM = 120000f;
        private static readonly string[] SmsLabels = { "GUN", "TNL", "INT", "INW", "MDW", "OTW", "TIP", "AUX" };

        private static readonly Color ColBg      = new Color(0.016f, 0.043f, 0.063f, 1.00f);
        private static readonly Color ColEmerald = new Color(0.19f,  0.95f,  0.56f,  1.00f);
        private static readonly Color ColCyan    = new Color(0.22f,  0.88f,  0.98f,  1.00f);
        private static readonly Color ColAmber   = new Color(0.99f,  0.72f,  0.16f,  1.00f);
        private static readonly Color ColRed     = new Color(0.97f,  0.26f,  0.24f,  1.00f);
        private static readonly Color ColWhite   = new Color(0.90f,  0.96f,  0.98f,  1.00f);
        private static readonly Color ColSlate   = new Color(0.46f,  0.60f,  0.68f,  1.00f);
        private static readonly Color ColSky     = new Color(0.09f,  0.28f,  0.48f,  1.00f);
        private static readonly Color ColGround  = new Color(0.32f,  0.20f,  0.10f,  1.00f);
        private static readonly Color ColBsodBg  = new Color(0.018f, 0.165f, 0.580f, 1.00f);
        private static readonly Color ColBsodHdr = new Color(0.88f,  0.94f,  1.00f,  1.00f);
        private static readonly Color ColBsodTxt = new Color(0.92f,  0.97f,  1.00f,  1.00f);

        private Aircraft _ac;
        private J16DamageModelSync _dmgSync;
        private FlareEjector _flareEjector;
        private J16DragChuteController _dragChute;
        private Airbrake[] _airbrakes;
        private GameObject _studioRoot;
        private Camera _camL, _camR, _camIsfd;
        private RenderTexture _rtL, _rtR, _rtIsfd;
        private GameObject _mirrorCamGo;
        private Camera _mirrorCam;
        private RenderTexture _mirrorRt;
        private int _offscreenRendererIdx = 3;
        private GameObject _targetCamGo, _landingCamGo, _scopeClipGo;
        private Sprite _backdropSprite, _isfdOverlaySprite, _avicLogoSprite, _diamondSprite, _hostileSprite, _friendlySprite, _dotSprite, _sweepGradSprite;

        private Material _mfdLMat, _mfdRMat, _isfdMat;
        private Material _origLMat, _origRMat, _origIsfdMat;
        private MeshRenderer _mrL, _mrR, _mrIsfd, _mrWsoL, _mrWsoC, _mrWsoR, _mrWsoUR;
        private Material _ufcpMat, _warnMat, _ckpIntMat, _conLMat, _conRMat, _ctrSubMat, _mirrorMat;
        private Light _bounceLight;

        // Tile 0 (KLJ-7A AESA FCR + Right Flight Sidebar)
        private RectTransform _bSweepRt;
        private TextMeshProUGUI _rdrLockTxt;
        private TextMeshProUGUI _sbMachTxt, _sbIasTxt, _sbAltTxt, _sbGTxt, _sbAoaTxt, _sbHdgTxt, _sbModeTxt;
        private readonly RectTransform[] _blipRt = new RectTransform[MaxBlips];
        private readonly Image[] _blipImg = new Image[MaxBlips];
        private readonly TextMeshProUGUI[] _blipTagTxt = new TextMeshProUGUI[MaxBlipTags];
        private readonly RectTransform[] _blipTagRt = new RectTransform[MaxBlipTags];
        private RectTransform _lockBoxRt;
        private Image _lockBoxImg;
        private float _sweepPhase;
        private float _radarScanTimer;

        // Tile 1 (Twin 270-deg WS-15 FADEC + 9400kg Fuel + 12 Live Pylon LEDs + 8-Row Zebra SMS)
        private RectTransform _needleL, _needleR, _fuelBarRt;
        private Image _needleLImg, _needleRImg, _fuelBarImg;
        private TextMeshProUGUI _engHdrTxt, _n1LTxt, _n1RTxt, _egtLTxt, _egtRTxt;
        private TextMeshProUGUI _fuelPctTxt, _fuelKgTxt, _thrModeTxt;
        private readonly Image[] _pylonDots = new Image[12];
        private readonly Image[] _smsRowHi = new Image[8];
        private readonly TextMeshProUGUI[] _smsNameTxt = new TextMeshProUGUI[8];
        private readonly TextMeshProUGUI[] _smsQtyTxt = new TextMeshProUGUI[8];
        private TextMeshProUGUI _pillGear, _pillFlap, _pillBrk, _pillAb, _pillFlcs, _pillHook;

        // Tile 2 (Widescreen 1024x704 ISFD Attitude Indicator)
        private RectTransform _isfdHorizonRt, _isfdBankPtrRt;
        private TextMeshProUGUI _isfdIasTxt, _isfdAltTxt, _isfdHdgTxt, _isfdMachTxt, _isfdGTxt;

        // Boot Overlay (4.2s AVIC Power-On Self-Test Animation across Left MFD, Right MFD & ISFD!)
        private bool _bootActive = true;
        private float _bootTime;
        private CanvasGroup _bootCgL, _bootCgR, _bootCgI;
        private RectTransform _bootLogoL, _bootLogoR, _bootLogoI;
        private Image _bootLogoImgL, _bootLogoImgR, _bootLogoImgI;
        private RectTransform _bootScanL, _bootScanR;
        private Image _bootScanImgL, _bootScanImgR;
        private Image _bootFlashL, _bootFlashR;
        private RectTransform _bootBarL, _bootBarR, _bootBarI;
        private Image _bootBarImgL, _bootBarImgR, _bootBarImgI;
        private TextMeshProUGUI _bootTxtL, _bootTxtR, _bootTxtI;
        private TextMeshProUGUI _bootPctL, _bootPctR, _bootStatusL, _bootStatusR;

        // Military Avionics BSOD Fault Overlays (Left MFD / Right MFD / ISFD + Rear WSO screens!)
        private bool _bsodActive;
        private int _bsodRenderedFrames;
        private float _bsodTimer;
        private GameObject _bsodGoL, _bsodGoR, _bsodGoI;
        private TextMeshProUGUI _bsodBodyL, _bsodBodyR, _bsodBodyI;
        private TextMeshProUGUI _bsodAlertL, _bsodAlertR, _bsodAlertI;
        private Image _bsodAlertBgL, _bsodAlertBgR, _bsodAlertBgI;
        private RectTransform _bsodGlitchL, _bsodGlitchR, _bsodGlitchI;
        private Image _preGlitchBarL, _preGlitchBarR;

        private Vector3 _prevVelW;
        private bool _hasPrevVel;
        private float _smoothG = 1.0f;

        private float _nextRenderTime;
        private float _nextCamLTime;
        private float _nextCamRTime;
        private float _nextCamITime;
        private float _nextMirrorTime;
        private float _nextTextTime;
        private float _nextDimmerTime;
        private float _lastLogicStamp;
        private float _camLInterval = 1f / 16f;
        private float _camRInterval = 1f / 10f;
        private float _camIInterval = 1f / 20f;
        private float _mirrorInterval = 1f / 14f;
        private int _mirrorRtW = 512;
        private int _mirrorRtH = 192;
        private float _mirrorFarClip = 4800f;
        private bool _mirrorEnabledByCfg = true;
        private int _rrCursor;
        private bool _initialized;

        private readonly Dictionary<GameObject, Weapon[]> _spawnedWeaponsCache = new Dictionary<GameObject, Weapon[]>(16);
        private readonly int[] _perHpAmmoBuf = new int[2];

        private static void SetTextIfChanged(TextMeshProUGUI tmp, string val)
        {
            if (tmp != null && !string.Equals(tmp.text, val, StringComparison.Ordinal))
                tmp.text = val;
        }

        private void ResolvePerformanceProfile()
        {
            string preset = J16Compat035Plugin.PerformancePreset != null
                ? (J16Compat035Plugin.PerformancePreset.Value ?? "Balanced").Trim()
                : "Balanced";
            _mirrorEnabledByCfg = J16Compat035Plugin.EnableRealRearviewMirror == null || J16Compat035Plugin.EnableRealRearviewMirror.Value;

            if (preset.Equals("High", StringComparison.OrdinalIgnoreCase))
            {
                _camLInterval   = 1f / 22f;
                _camRInterval   = 1f / 15f;
                _camIInterval   = 1f / 25f;
                _mirrorInterval = 1f / 20f;
                _mirrorRtW = 768; _mirrorRtH = 288; _mirrorFarClip = 7500f;
            }
            else if (preset.Equals("Performance", StringComparison.OrdinalIgnoreCase))
            {
                _camLInterval   = 1f / 12f;
                _camRInterval   = 1f / 8f;
                _camIInterval   = 1f / 15f;
                _mirrorInterval = 1f / 10f;
                _mirrorRtW = 384; _mirrorRtH = 144; _mirrorFarClip = 3200f;
            }
            else
            {
                // Balanced (default): 1-cam/frame staggered MFDs + 512x192 14Hz gaze-culled mirror (4x fewer mirror pixels!)
                _camLInterval   = 1f / 16f;
                _camRInterval   = 1f / 10f;
                _camIInterval   = 1f / 20f;
                _mirrorInterval = 1f / 14f;
                _mirrorRtW = 512; _mirrorRtH = 192; _mirrorFarClip = 4800f;
            }
        }

        private static Vector2 PxToUi(float px, float py) => new Vector2(px - 512f, HalfH - py);

        public void Setup(Aircraft ac, Cockpit cockpit, TacScreen tac)
        {
            if (_initialized || ac == null || tac == null) return;
            bool isLocal = (CombatHUD.i != null && CombatHUD.i.aircraft == ac) || (ac.Player != null);
            if (!isLocal && CombatHUD.i != null && CombatHUD.i.aircraft != null) return;
            _initialized = true;
            _ac = ac;

            var canvas = J16Compat035Plugin.GetField<Canvas>(tac, "canvas");
            var refCam = J16Compat035Plugin.GetField<Camera>(tac, "cam");
            _targetCamGo  = J16Compat035Plugin.GetField<GameObject>(tac, "targetCamDisplay");
            _landingCamGo = J16Compat035Plugin.GetField<GameObject>(tac, "landingCamDisplay");
            if (canvas == null || refCam == null) return;

            MeshRenderer mrL = null, mrR = null, mrIsfd = null;
            MeshRenderer mrWsoL = null, mrWsoC = null, mrWsoR = null, mrWsoUR = null;
            foreach (var mr in ac.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                string n = mr.gameObject.name;
                if (n == "Cockpit_MFD_Left")         mrL = mr;
                else if (n == "Cockpit_MFD_Right")   mrR = mr;
                else if (n == "Cockpit_ISFD_Screen") mrIsfd = mr;
                else if (n == "Cockpit_WSO_MFD_L")   mrWsoL = mr;
                else if (n == "Cockpit_WSO_MFD_C")   mrWsoC = mr;
                else if (n == "Cockpit_WSO_MFD_R")   mrWsoR = mr;
                else if (n == "Cockpit_WSO_MFD_UR")  mrWsoUR = mr;
                else if (n == "Cockpit_UFCP_Panel")  _ufcpMat = mr.material;
                else if (n == "Cockpit_WarnPanel")   _warnMat = mr.material;
                else if (n == "J16_Cockpit_Interior")
                {
                    foreach (var m in mr.materials)
                    {
                        if (m == null) continue;
                        if (m.name.StartsWith("Mat_J16_Cockpit", StringComparison.OrdinalIgnoreCase))             _ckpIntMat = m;
                        else if (m.name.StartsWith("Mat_J16_Console_L", StringComparison.OrdinalIgnoreCase))      _conLMat   = m;
                        else if (m.name.StartsWith("Mat_J16_Console_R", StringComparison.OrdinalIgnoreCase))      _conRMat   = m;
                        else if (m.name.StartsWith("Mat_J16_CenterSubPanel", StringComparison.OrdinalIgnoreCase)) _ctrSubMat = m;
                    }
                }
                else if (n == "J16_Canopy")
                {
                    foreach (var m in mr.materials)
                        if (m != null && m.name.StartsWith("Mat_J16_Mirror", StringComparison.OrdinalIgnoreCase))
                            _mirrorMat = m;
                }
            }
            if (mrL == null) return;

            TMP_FontAsset font = null;
            var sampleTmp = canvas.GetComponentInChildren<TMP_Text>(true);
            if (sampleTmp != null) font = sampleTmp.font;

            LoadBackdropAndSymbols();

            // Build an independent WorldSpace Canvas under _studioRoot so vanilla Cockpit_OnAircraftDisable /
            // TacScreen_OnAircraftDisabled destroying tac.gameObject NEVER destroys our MFD/BSOD canvas or cameras!
            _studioRoot = new GameObject("J16_AvionicsStudio");
            _studioRoot.transform.position = new Vector3(0f, -26000f, 0f);
            var ownCanvasGo = new GameObject("J16_AvionicsCanvas", typeof(RectTransform), typeof(Canvas));
            var ownCanvas = ownCanvasGo.GetComponent<Canvas>();
            ownCanvas.renderMode = RenderMode.WorldSpace;
            ownCanvas.worldCamera = null;
            var canvasRt = ownCanvasGo.GetComponent<RectTransform>();
            canvasRt.SetParent(_studioRoot.transform, false);
            canvasRt.localPosition = Vector3.zero;
            canvasRt.localRotation = Quaternion.identity;
            canvasRt.localScale = Vector3.one * 0.01f;
            canvasRt.sizeDelta = new Vector2(AtlasW, AtlasH);

            // Disable vanilla TacScreen canvas UI children (targetCam/landingCam are reparented cleanly into t0 below!)
            var origCanvasRt = canvas.GetComponent<RectTransform>();
            if (origCanvasRt != null)
            {
                for (int i = 0; i < origCanvasRt.childCount; i++)
                {
                    var ch = origCanvasRt.GetChild(i).gameObject;
                    if (ch != _targetCamGo && ch != _landingCamGo) ch.SetActive(false);
                }
            }
            var tacScanLine = J16Compat035Plugin.GetField<Image>(tac, "scanLine");
            if (tacScanLine != null) tacScanLine.enabled = false;
            var tacRadarCone = J16Compat035Plugin.GetField<Image>(tac, "radarCone");
            if (tacRadarCone != null) tacRadarCone.enabled = false;
            // Stop TacScreen.Update() from mutating scanLine/radarCone/screenMaterial; C# TargetCam.onCamToggle still fires!
            tac.enabled = false;
            canvas.enabled = false;

            var bgAtlas = CreatePanel(canvasRt, "MilBackdropAtlas", Vector2.zero, new Vector2(AtlasW, AtlasH), Color.white);
            if (_backdropSprite != null) bgAtlas.sprite = _backdropSprite;
            else bgAtlas.color = ColBg;

            var t0 = CreateEmpty(canvasRt, "Tile0_FCR",  new Vector2(-TileW, 0f), new Vector2(TileW, TileH));
            var t1 = CreateEmpty(canvasRt, "Tile1_SMS",  new Vector2(0f,     0f), new Vector2(TileW, TileH));
            var t2 = CreatePanel(canvasRt, "Tile2_ISFD", new Vector2(+TileW, 0f), new Vector2(TileW, TileH), ColBg).rectTransform;

            BuildLeftMfdBScope(t0, font);
            BuildRightMfdFadecAndSms(t1, font);
            BuildIsfdHorizon(t2, font);
            BuildBsodOverlays(t0, t1, t2, font);
            BuildBootOverlays(t0, t1, t2, font);

            SetLayerRecursive(_studioRoot, StudioLayer);
            Canvas.ForceUpdateCanvases();

            // Read exact offscreen URP Renderer index from vanilla TacScreen camera (index 3 in Nuclear Option 0.35.4)
            // so none of our offscreen cameras ever run main-camera RenderGraph features or touch global RTHandle size!
            try
            {
                var refUacd = refCam.GetUniversalAdditionalCameraData();
                if (refUacd != null)
                {
                    int ri = J16Compat035Plugin.GetField<int>(refUacd, "m_RendererIndex");
                    if (ri >= 0) _offscreenRendererIdx = ri;
                }
            }
            catch { _offscreenRendererIdx = 3; }

            // Create 3 independent 1024x704 RTs with depthBuffer=0 (pure 2D UI canvases draw in strict sibling order
            // -> ZERO 16-bit depth-buffer Z-fighting black lines between TargetCam PiP and B-Scope layers!)
            RenderTexture MakeTileRt(string rtName)
            {
                var rt = new RenderTexture((int)TileW, (int)TileH, 0, RenderTextureFormat.ARGB32)
                {
                    name = rtName,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false
                };
                rt.Create();
                return rt;
            }
            _rtL    = MakeTileRt("J16_MFD_Left_1024x704_RT");
            _rtR    = MakeTileRt("J16_MFD_Right_1024x704_RT");
            _rtIsfd = MakeTileRt("J16_ISFD_1024x704_RT");

            Camera MakeTileCam(string camName, float localX, RenderTexture targetRt, float depth)
            {
                var go = new GameObject(camName);
                go.layer = StudioLayer;
                go.transform.SetParent(canvasRt, false);
                go.transform.localPosition = new Vector3(localX, 0f, -200f);
                var c = go.AddComponent<Camera>();
                c.orthographic = true;
                c.orthographicSize = (TileH * 0.01f) * 0.506f; // Crisp 1.2% margin inside real j_16_0.glb bezels!
                c.aspect = TileW / TileH;
                c.nearClipPlane = 0.05f;
                c.farClipPlane = 10f;
                c.cullingMask = (1 << StudioLayer);
                c.clearFlags = CameraClearFlags.SolidColor;
                c.backgroundColor = ColBg;
                c.targetTexture = targetRt;
                c.depth = depth;
                c.allowHDR = false;
                c.allowMSAA = false;
                c.useOcclusionCulling = false;
                c.enabled = false;
                ConfigureOffscreenUrpCamera(c);
                return c;
            }

            _camL    = MakeTileCam("J16_AvionicsCam_L",    -TileW, _rtL,    -14f);
            _camR    = MakeTileCam("J16_AvionicsCam_R",     0f,    _rtR,    -13f);
            _camIsfd = MakeTileCam("J16_AvionicsCam_ISFD", +TileW, _rtIsfd, -12f);
            refCam.enabled = false;

            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material MakeDisplayMat(string nm, RenderTexture tex)
            {
                var m = new Material(sh) { name = nm };
                m.SetColor("_BaseColor", new Color(0.012f, 0.020f, 0.024f, 1f));
                m.SetTexture("_BaseMap", tex);
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_Smoothness", 0.06f);
                m.SetFloat("_Cull", 0f);
                if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0f);
                if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 0f);
                m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                m.EnableKeyword("_EMISSION");
                m.SetTexture("_EmissionMap", tex);
                m.SetColor("_EmissionColor", Color.white * 1.05f);
                return m;
            }

            _mfdLMat = MakeDisplayMat("Mat_J16_MFD_Left_Live",  _rtL);
            _mfdRMat = MakeDisplayMat("Mat_J16_MFD_Right_Live", _rtR);
            _isfdMat = MakeDisplayMat("Mat_J16_ISFD_Live",      _rtIsfd);

            _mrL = mrL; _mrR = mrR; _mrIsfd = mrIsfd;
            _mrWsoL = mrWsoL; _mrWsoC = mrWsoC; _mrWsoR = mrWsoR; _mrWsoUR = mrWsoUR;
            if (mrL != null)     { _origLMat    = mrL.sharedMaterial;    mrL.material = _mfdLMat; }
            if (mrR != null)     { _origRMat    = mrR.sharedMaterial;    mrR.material = _mfdRMat; }
            if (mrIsfd != null)  { _origIsfdMat = mrIsfd.sharedMaterial; mrIsfd.material = _isfdMat; }
            if (mrWsoL != null)  mrWsoL.material  = _mfdLMat;
            if (mrWsoC != null)  mrWsoC.material  = _isfdMat;
            if (mrWsoR != null)  mrWsoR.material  = _mfdRMat;
            if (mrWsoUR != null) mrWsoUR.material = _mfdLMat;

            var lgo = new GameObject("J16_CockpitBounceLight");
            lgo.transform.SetParent(ac.transform, false);
            lgo.transform.localPosition = new Vector3(0f, 0.96f, 7.18f);
            _bounceLight = lgo.AddComponent<Light>();
            _bounceLight.type = LightType.Point;
            _bounceLight.range = 1.6f;
            _bounceLight.color = new Color(0.18f, 0.64f, 0.72f);
            _bounceLight.intensity = 0.02f;
            _bounceLight.shadows = LightShadows.None;
            _bounceLight.cullingMask = PhysicsLayers.CockpitMask;
            _bounceLight.enabled = false;

            _flareEjector = ac.GetComponentInChildren<FlareEjector>(true);
            _dragChute    = ac.GetComponent<J16DragChuteController>();
            _airbrakes = ac.GetComponentsInChildren<Airbrake>(true);
            _dmgSync   = ac.GetComponent<J16DamageModelSync>();
            ResolvePerformanceProfile();
            SetupRealRearviewMirrors();
            UpdateBoot(0f);
            // Zero manual Camera.Render() calls: Unity 6 URP RenderGraph schedules enabled cameras cleanly on first cockpit frame!
        }

        private void ConfigureOffscreenUrpCamera(Camera cam)
        {
            if (cam == null) return;
            try
            {
                var uacd = cam.GetUniversalAdditionalCameraData();
                if (uacd == null) return;
                uacd.SetRenderer(_offscreenRendererIdx);
                uacd.renderShadows = false;
                uacd.renderPostProcessing = false;
                uacd.requiresColorOption = CameraOverrideOption.Off;
                uacd.requiresDepthOption = CameraOverrideOption.Off;
                uacd.antialiasing = AntialiasingMode.None;
                uacd.stopNaN = false;
                uacd.dithering = false;
            }
            catch { }
        }

        private void SetupRealRearviewMirrors()
        {
            if (_ac == null || _mirrorMat == null) return;
            if (!_mirrorEnabledByCfg)
            {
                // Mirror camera disabled by [Performance] EnableRealRearviewMirror=false -> clean dark tinted glass, zero 3D render pass!
                _mirrorMat.SetColor("_BaseColor", new Color(0.06f, 0.08f, 0.11f, 1f));
                _mirrorMat.SetFloat("_Metallic", 0.85f);
                _mirrorMat.SetFloat("_Smoothness", 0.90f);
                _mirrorMat.DisableKeyword("_EMISSION");
                _mirrorMat.SetColor("_EmissionColor", Color.black);
                return;
            }
            try
            {
                _mirrorRt = new RenderTexture(_mirrorRtW, _mirrorRtH, 16, RenderTextureFormat.ARGB32)
                {
                    name = $"J16_RealRearMirror_{_mirrorRtW}x{_mirrorRtH}_RT",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false
                };
                _mirrorRt.Create();

                _mirrorCamGo = new GameObject("J16_RearMirrorCam");
                _mirrorCamGo.transform.SetParent(_ac.transform, false);
                // Dorsal aft vantage behind rear canopy crest -> frames twin tails, swept wings, dorsal airbrake & 6-o'clock bandits cleanly!
                _mirrorCamGo.transform.localPosition = new Vector3(0.0f, 2.15f, 3.60f);
                _mirrorCamGo.transform.localRotation = Quaternion.Euler(4.5f, 180.0f, 0.0f);

                _mirrorCam = _mirrorCamGo.AddComponent<Camera>();
                _mirrorCam.fieldOfView = 50.0f;
                _mirrorCam.aspect = (float)_mirrorRtW / Mathf.Max(1, _mirrorRtH);
                _mirrorCam.nearClipPlane = 0.40f;
                _mirrorCam.farClipPlane = _mirrorFarClip;
                _mirrorCam.clearFlags = CameraClearFlags.Skybox;
                _mirrorCam.allowHDR = false; // Zero night HDR bloom whiteout!
                _mirrorCam.allowMSAA = false;
                _mirrorCam.useOcclusionCulling = true;
                _mirrorCam.depth = -11f;
                int baseMask = Camera.main != null ? Camera.main.cullingMask : ~0;
                _mirrorCam.cullingMask = baseMask & ~(1 << StudioLayer) & ~(1 << 3) & ~(1 << 5);
                _mirrorCam.targetTexture = _mirrorRt;
                _mirrorCam.enabled = false;
                ConfigureOffscreenUrpCamera(_mirrorCam);

                _mirrorMat.SetColor("_BaseColor", Color.black);
                _mirrorMat.SetTexture("_BaseMap", _mirrorRt);
                if (_mirrorMat.HasProperty("_MainTex")) _mirrorMat.SetTexture("_MainTex", _mirrorRt);
                _mirrorMat.SetTexture("_EmissionMap", _mirrorRt);
                _mirrorMat.SetFloat("_Metallic", 0f);
                _mirrorMat.SetFloat("_Smoothness", 0f);
                if (_mirrorMat.HasProperty("_SpecularHighlights")) _mirrorMat.SetFloat("_SpecularHighlights", 0f);
                if (_mirrorMat.HasProperty("_EnvironmentReflections")) _mirrorMat.SetFloat("_EnvironmentReflections", 0f);
                _mirrorMat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                _mirrorMat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                _mirrorMat.EnableKeyword("_EMISSION");
                _mirrorMat.SetColor("_EmissionColor", Color.white * 0.85f);
            }
            catch { }
        }

        private void SetAllOffscreenCamsEnabled(bool mfdEnabled, bool mirrorEnabled)
        {
            SetOffscreenCams(mfdEnabled, mfdEnabled, mfdEnabled, mirrorEnabled);
        }

        private void SetOffscreenCams(bool enL, bool enR, bool enI, bool enM)
        {
            if (_camL != null && _camL.enabled != enL) _camL.enabled = enL;
            if (_camR != null && _camR.enabled != enR) _camR.enabled = enR;
            if (_camIsfd != null && _camIsfd.enabled != enI) _camIsfd.enabled = enI;
            if (_mirrorCam != null && _mirrorCam.enabled != enM) _mirrorCam.enabled = enM;
        }

        private bool IsLookingNearMirrors()
        {
            var mc = Camera.main;
            if (mc == null || _ac == null) return true;
            Vector3 look = mc.transform.forward;
            float dotFwd = Vector3.Dot(look, _ac.transform.forward);
            float dotUp  = Vector3.Dot(look, _ac.transform.up);
            // Mirrors sit on upper forward canopy arch: skip 3D mirror render when looking down at MFDs or far behind!
            return dotFwd > 0.28f && dotUp > -0.34f;
        }

        private void OnDestroy()
        {
            SetAllOffscreenCamsEnabled(false, false);
            if (_mrL     != null && _origLMat    != null) _mrL.sharedMaterial     = _origLMat;
            if (_mrR     != null && _origRMat    != null) _mrR.sharedMaterial     = _origRMat;
            if (_mrIsfd  != null && _origIsfdMat != null) _mrIsfd.sharedMaterial  = _origIsfdMat;
            if (_mrWsoL  != null && _origLMat    != null) _mrWsoL.sharedMaterial  = _origLMat;
            if (_mrWsoC  != null && _origIsfdMat != null) _mrWsoC.sharedMaterial  = _origIsfdMat;
            if (_mrWsoR  != null && _origRMat    != null) _mrWsoR.sharedMaterial  = _origRMat;
            if (_mrWsoUR != null && _origLMat    != null) _mrWsoUR.sharedMaterial = _origLMat;

            if (_studioRoot != null) Destroy(_studioRoot);
            if (_mirrorCamGo != null) Destroy(_mirrorCamGo);
            if (_rtL != null) { _rtL.Release(); Destroy(_rtL); }
            if (_rtR != null) { _rtR.Release(); Destroy(_rtR); }
            if (_rtIsfd != null) { _rtIsfd.Release(); Destroy(_rtIsfd); }
            if (_mirrorRt != null) { _mirrorRt.Release(); Destroy(_mirrorRt); }
            if (_mfdLMat != null) Destroy(_mfdLMat);
            if (_mfdRMat != null) Destroy(_mfdRMat);
            if (_isfdMat != null) Destroy(_isfdMat);
        }

        private static Sprite LoadResSprite(string resName)
        {
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
                {
                    if (s == null) return null;
                    byte[] bytes = new byte[s.Length];
                    s.Read(bytes, 0, bytes.Length);
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                    if (tex.LoadImage(bytes))
                        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                }
            }
            catch { }
            return null;
        }

        private void LoadBackdropAndSymbols()
        {
            _backdropSprite    = LoadResSprite("J16_Mil_Atlas_Backdrop.png");
            _isfdOverlaySprite = LoadResSprite("J16_ISFD_Overlay.png");
            _avicLogoSprite    = LoadResSprite("J16_AVIC_BootLogo.png");

            var tDia = new Texture2D(48, 48, TextureFormat.RGBA32, false);
            var dpx = new Color32[48 * 48];
            for (int y = 0; y < 48; y++)
            for (int x = 0; x < 48; x++)
            {
                float md = Mathf.Abs(Mathf.Abs(x - 23.5f) + Mathf.Abs(y - 23.5f) - 18.5f);
                bool corner = (x < 10 || x > 37) && (y < 10 || y > 37) && (x < 3 || x > 44 || y < 3 || y > 44);
                byte a = corner ? (byte)255 : (byte)Mathf.Clamp(Mathf.RoundToInt((2.2f - md) * 190f), 0, 255);
                dpx[y * 48 + x] = new Color32(255, 255, 255, a);
            }
            tDia.SetPixels32(dpx); tDia.Apply(false, true);
            _diamondSprite = Sprite.Create(tDia, new Rect(0, 0, 48, 48), new Vector2(0.5f, 0.5f), 100f);

            var tHos = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            var hpx = new Color32[32 * 32];
            for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
            {
                float cx = Mathf.Abs(x - 15.5f);
                float dy = (24f - y) - cx * 1.15f;
                bool cap = y >= 10 && y <= 26 && Mathf.Abs(dy) <= 2.3f;
                bool baseBar = y >= 8 && y <= 11 && cx <= 11.5f;
                hpx[y * 32 + x] = new Color32(255, 255, 255, (byte)((cap || baseBar) ? 255 : 0));
            }
            tHos.SetPixels32(hpx); tHos.Apply(false, true);
            _hostileSprite = Sprite.Create(tHos, new Rect(0, 0, 32, 32), new Vector2(0.5f, 0.5f), 100f);

            var tFr = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            var fpx = new Color32[32 * 32];
            for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
            {
                float r = Mathf.Sqrt((x - 15.5f) * (x - 15.5f) + (y - 15.5f) * (y - 15.5f));
                float d = Mathf.Abs(r - 9.5f);
                byte a = (byte)Mathf.Clamp(Mathf.RoundToInt((2.2f - d) * 200f), 0, 255);
                fpx[y * 32 + x] = new Color32(255, 255, 255, a);
            }
            tFr.SetPixels32(fpx); tFr.Apply(false, true);
            _friendlySprite = Sprite.Create(tFr, new Rect(0, 0, 32, 32), new Vector2(0.5f, 0.5f), 100f);

            var tDot = new Texture2D(24, 24, TextureFormat.RGBA32, false);
            var gpx = new Color32[24 * 24];
            for (int y = 0; y < 24; y++)
            for (int x = 0; x < 24; x++)
            {
                float r = Mathf.Sqrt((x - 11.5f) * (x - 11.5f) + (y - 11.5f) * (y - 11.5f));
                byte a = (byte)Mathf.Clamp(Mathf.RoundToInt((10.5f - r) * 140f), 0, 255);
                gpx[y * 24 + x] = new Color32(255, 255, 255, a);
            }
            tDot.SetPixels32(gpx); tDot.Apply(false, true);
            _dotSprite = Sprite.Create(tDot, new Rect(0, 0, 24, 24), new Vector2(0.5f, 0.5f), 100f);

            var tSw = new Texture2D(32, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var spx = new Color32[32 * 4];
            for (int y = 0; y < 4; y++)
            for (int x = 0; x < 32; x++)
            {
                float t = x / 31f;
                float a = Mathf.Exp(-Mathf.Abs(t - 0.5f) * 6.5f);
                if (Mathf.Abs(x - 16) <= 1) a = 1.0f;
                spx[y * 32 + x] = new Color32(72, 245, 198, (byte)(a * 215f));
            }
            tSw.SetPixels32(spx); tSw.Apply(false, true);
            _sweepGradSprite = Sprite.Create(tSw, new Rect(0, 0, 32, 4), new Vector2(0.5f, 0.5f), 100f);
        }

        private void BuildLeftMfdBScope(RectTransform root, TMP_FontAsset font)
        {
            // Scope active box matches 1024x704 backdrop: px=[66..820] (ctr 443, W=754), py=[92..618] (ctr 355, H=526)!
            var scopeClip = new GameObject("ScopeClip", typeof(RectTransform), typeof(RectMask2D));
            _scopeClipGo = scopeClip;
            var scRt = scopeClip.GetComponent<RectTransform>();
            scRt.SetParent(root, false);
            scRt.anchorMin = scRt.anchorMax = scRt.pivot = new Vector2(0.5f, 0.5f);
            scRt.anchoredPosition = PxToUi(443f, 355f);
            scRt.sizeDelta = new Vector2(750f, 522f);

            var swGo = CreatePanel(scRt, "BScopeSweep", Vector2.zero, new Vector2(46f, 522f), new Color(0.24f, 0.96f, 0.78f, 0.55f));
            swGo.sprite = _sweepGradSprite;
            _bSweepRt = swGo.rectTransform;

            for (int i = 0; i < MaxBlips; i++)
            {
                var b = CreatePanel(scRt, "Blip" + i, Vector2.zero, new Vector2(20f, 20f), ColRed);
                b.sprite = _hostileSprite;
                b.enabled = false;
                _blipRt[i] = b.rectTransform;
                _blipImg[i] = b;
            }
            for (int i = 0; i < MaxBlipTags; i++)
            {
                var tg = CreateTxt(scRt, "BTag" + i, "", font, 15, ColWhite, Vector2.zero, new Vector2(82f, 20f), TextAlignmentOptions.Left);
                tg.enabled = false;
                _blipTagTxt[i] = tg;
                _blipTagRt[i] = tg.rectTransform;
            }

            _lockBoxImg = CreatePanel(scRt, "LockBox", Vector2.zero, new Vector2(40f, 40f), ColAmber);
            _lockBoxImg.sprite = _diamondSprite;
            _lockBoxImg.enabled = false;
            _lockBoxRt = _lockBoxImg.rectTransform;

            // Top Radar Lock Banner (px=443, py=73)
            _rdrLockTxt = CreateTxt(root, "LockTxt", "KLJ-7A TWS  •  TRK 00  •  120KM SCAN", font, 21, ColEmerald, PxToUi(443f, 73f), new Vector2(754f, 30f), TextAlignmentOptions.Center);

            // Right Flight Telemetry Sidebar (px=920, 6 cards at py=92+i*88, value ctr = py+52!)
            _sbMachTxt = CreateTxt(root, "SbMach", "0.00", font, 34, ColCyan,    PxToUi(920f, 144f), new Vector2(158f, 44f), TextAlignmentOptions.Center);
            _sbIasTxt  = CreateTxt(root, "SbIas",  "000",  font, 34, ColEmerald, PxToUi(920f, 232f), new Vector2(158f, 44f), TextAlignmentOptions.Center);
            _sbAltTxt  = CreateTxt(root, "SbAlt",  "0000", font, 32, ColWhite,   PxToUi(920f, 320f), new Vector2(158f, 44f), TextAlignmentOptions.Center);
            _sbGTxt    = CreateTxt(root, "SbG",    "1.0G", font, 32, ColEmerald, PxToUi(920f, 408f), new Vector2(158f, 44f), TextAlignmentOptions.Center);
            _sbAoaTxt  = CreateTxt(root, "SbAoa",  "0.0°", font, 32, ColWhite,   PxToUi(920f, 496f), new Vector2(158f, 44f), TextAlignmentOptions.Center);
            _sbHdgTxt  = CreateTxt(root, "SbHdg",  "000°", font, 28, ColCyan,    PxToUi(920f, 574f), new Vector2(158f, 34f), TextAlignmentOptions.Center);
            _sbModeTxt = CreateTxt(root, "SbMode", "A/A",  font, 20, ColAmber,   PxToUi(920f, 604f), new Vector2(158f, 24f), TextAlignmentOptions.Center);

            void MountNativeCam(GameObject camGo)
            {
                if (camGo == null) return;
                var rt = camGo.GetComponent<RectTransform>();
                if (rt == null) return;
                rt.SetParent(root, false);
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                Vector2 uiPos = PxToUi(443f, 355f);
                rt.anchoredPosition3D = new Vector3(uiPos.x, uiPos.y, 0f);
                rt.localRotation = Quaternion.identity;
                rt.localScale = Vector3.one;
                rt.sizeDelta = new Vector2(754f, 526f);
                rt.SetAsLastSibling();

                // Clean tiny 0.4% UV inset prevents dark 1px RenderTexture border bleed on TargetCam PiP edges
                var rawImg = camGo.GetComponent<RawImage>();
                if (rawImg != null)
                {
                    rawImg.color = Color.white;
                    rawImg.uvRect = new Rect(0.004f, 0.004f, 0.992f, 0.992f);
                }
                SetLayerRecursive(camGo, StudioLayer);
            }
            MountNativeCam(_targetCamGo);
            MountNativeCam(_landingCamGo);
        }

        private void BuildRightMfdFadecAndSms(RectTransform root, TMP_FontAsset font)
        {
            _engHdrTxt = CreateTxt(root, "EngHdr", "J-16 BLOCK-II  •  WS-15 FADEC  •  SYS NORM", font, 23, ColWhite, PxToUi(512f, 30f), new Vector2(960f, 34f), TextAlignmentOptions.Center);

            // Twin 270-deg WS-15 Needles (Left px=180,py=182 | Right px=480,py=182 | R=82!)
            RectTransform MakeNeedle(string nm, Vector2 ctr, out Image imgOut)
            {
                var go = new GameObject(nm, typeof(RectTransform));
                var rt = go.GetComponent<RectTransform>();
                rt.SetParent(root, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.0f);
                rt.anchoredPosition = ctr;
                rt.sizeDelta = new Vector2(6f, 68f);
                imgOut = go.AddComponent<Image>();
                imgOut.color = ColEmerald;
                var hub = CreatePanel(root, nm + "Hub", ctr, new Vector2(15f, 15f), ColCyan);
                hub.sprite = _dotSprite;
                return rt;
            }
            _needleL = MakeNeedle("NeedleL", PxToUi(180f, 182f), out _needleLImg);
            _needleR = MakeNeedle("NeedleR", PxToUi(480f, 182f), out _needleRImg);
            _n1LTxt  = CreateTxt(root, "N1L",  "65%", font, 26, ColWhite, PxToUi(180f, 213f), new Vector2(98f, 34f), TextAlignmentOptions.Center);
            _n1RTxt  = CreateTxt(root, "N1R",  "65%", font, 26, ColWhite, PxToUi(480f, 213f), new Vector2(98f, 34f), TextAlignmentOptions.Center);
            _egtLTxt = CreateTxt(root, "EgtL", "EGT 520°  NOZ 58%", font, 16, ColSlate, PxToUi(180f, 286f), new Vector2(226f, 24f), TextAlignmentOptions.Center);
            _egtRTxt = CreateTxt(root, "EgtR", "EGT 520°  NOZ 58%", font, 16, ColSlate, PxToUi(480f, 286f), new Vector2(226f, 24f), TextAlignmentOptions.Center);

            // Precision Vertical Fuel Bar (px=706, bottom py=291, maxH=182, W=44!)
            var fGo = new GameObject("FuelFill", typeof(RectTransform));
            _fuelBarRt = fGo.GetComponent<RectTransform>();
            _fuelBarRt.SetParent(root, false);
            _fuelBarRt.anchorMin = _fuelBarRt.anchorMax = new Vector2(0.5f, 0.5f);
            _fuelBarRt.pivot = new Vector2(0.5f, 0f);
            _fuelBarRt.anchoredPosition = PxToUi(706f, 291f);
            _fuelBarRt.sizeDelta = new Vector2(44f, 182f);
            _fuelBarImg = fGo.AddComponent<Image>();
            _fuelBarImg.color = ColCyan;

            _fuelPctTxt = CreateTxt(root, "FuelPct", "100%",    font, 26, ColCyan,    PxToUi(902f, 145f), new Vector2(168f, 32f), TextAlignmentOptions.Center);
            _fuelKgTxt  = CreateTxt(root, "FuelKg",  "9400",    font, 25, ColWhite,   PxToUi(902f, 210f), new Vector2(168f, 32f), TextAlignmentOptions.Center);
            _thrModeTxt = CreateTxt(root, "ThrMode", "MIL DRY", font, 21, ColEmerald, PxToUi(902f, 275f), new Vector2(168f, 32f), TextAlignmentOptions.Center);

            // 12 Live Illuminated Pylon Status LEDs over shaded J-16 Planform (pcx=218, pcy=472!)
            Vector2[] staOffs =
            {
                new Vector2(0f, -10f),   new Vector2(0f, 38f),
                new Vector2(-18f, 12f),  new Vector2(18f, 12f),
                new Vector2(-46f, 24f),  new Vector2(46f, 24f),
                new Vector2(-66f, 33f),  new Vector2(66f, 33f),
                new Vector2(-86f, 42f),  new Vector2(86f, 42f),
                new Vector2(-109f, 46f), new Vector2(109f, 46f),
            };
            for (int i = 0; i < 12; i++)
            {
                var dot = CreatePanel(root, "PylonDot" + i, PxToUi(218f + staOffs[i].x, 472f + staOffs[i].y), new Vector2(12f, 12f), ColSlate);
                dot.sprite = _dotSprite;
                _pylonDots[i] = dot;
            }

            // 8-Row Zebra SMS Table (backdrop rows py = 356 + i*29.5, H=27 -> ctr = 369.5 + i*29.5!)
            for (int i = 0; i < 8; i++)
            {
                float py = 369.5f + i * 29.5f;
                var hi = CreatePanel(root, "SmsHi" + i, PxToUi(718f, py), new Vector2(556f, 26f), new Color(0.10f, 0.42f, 0.56f, 0.48f));
                hi.enabled = false;
                _smsRowHi[i]   = hi;
                _smsNameTxt[i] = CreateTxt(root, "SmsN" + i, "---", font, 20, ColSlate, PxToUi(680f, py), new Vector2(468f, 26f), TextAlignmentOptions.Left);
                _smsQtyTxt[i]  = CreateTxt(root, "SmsQ" + i, "0",   font, 21, ColSlate, PxToUi(958f, py), new Vector2(68f,  26f), TextAlignmentOptions.Right);
            }

            // 6 Bottom Status Annunciator Pills (py=623, px = 97 + p*166)
            _pillGear = CreateTxt(root, "PGear", "GEAR DN", font, 19, ColEmerald, PxToUi(97f,  623f), new Vector2(150f, 30f), TextAlignmentOptions.Center);
            _pillFlap = CreateTxt(root, "PFlap", "FLP 0°",  font, 19, ColSlate,   PxToUi(263f, 623f), new Vector2(150f, 30f), TextAlignmentOptions.Center);
            _pillBrk  = CreateTxt(root, "PBrk",  "SPDBRK",  font, 19, ColSlate,   PxToUi(429f, 623f), new Vector2(150f, 30f), TextAlignmentOptions.Center);
            _pillAb   = CreateTxt(root, "PAb",   "MIL DRY", font, 19, ColEmerald, PxToUi(595f, 623f), new Vector2(150f, 30f), TextAlignmentOptions.Center);
            _pillFlcs = CreateTxt(root, "PFlcs", "FLCS ON", font, 19, ColCyan,    PxToUi(761f, 623f), new Vector2(150f, 30f), TextAlignmentOptions.Center);
            _pillHook = CreateTxt(root, "PCm",   "CM 120",  font, 19, ColEmerald, PxToUi(927f, 623f), new Vector2(150f, 30f), TextAlignmentOptions.Center);
        }

        private void BuildIsfdHorizon(RectTransform root, TMP_FontAsset font)
        {
            var clipGo = new GameObject("IsfdClip", typeof(RectTransform), typeof(RectMask2D));
            var clipRt = clipGo.GetComponent<RectTransform>();
            clipRt.SetParent(root, false);
            clipRt.sizeDelta = new Vector2(1004f, 684f);

            var horGo = new GameObject("HorizonPivot", typeof(RectTransform));
            _isfdHorizonRt = horGo.GetComponent<RectTransform>();
            _isfdHorizonRt.SetParent(clipRt, false);
            _isfdHorizonRt.sizeDelta = new Vector2(1600f, 1600f);

            CreatePanel(_isfdHorizonRt, "Sky", new Vector2(0f, +800f), new Vector2(1600f, 1600f), ColSky);
            CreatePanel(_isfdHorizonRt, "Gnd", new Vector2(0f, -800f), new Vector2(1600f, 1600f), ColGround);
            CreatePanel(_isfdHorizonRt, "HorLine", Vector2.zero, new Vector2(1600f, 4f), ColWhite);

            foreach (int deg in new[] { -30, -20, -15, -10, -5, 5, 10, 15, 20, 30 })
            {
                float y = deg * 9.5f;
                bool major = (deg % 10 == 0);
                float w = major ? 180f : 96f;
                if (deg > 0)
                    CreatePanel(_isfdHorizonRt, "PL" + deg, new Vector2(0f, y), new Vector2(w, major ? 3.2f : 2.2f), ColWhite);
                else
                {
                    CreatePanel(_isfdHorizonRt, "PLL" + deg, new Vector2(-w * 0.30f, y), new Vector2(w * 0.38f, 2.8f), ColWhite);
                    CreatePanel(_isfdHorizonRt, "PLR" + deg, new Vector2(+w * 0.30f, y), new Vector2(w * 0.38f, 2.8f), ColWhite);
                }
                if (major)
                {
                    string lbl = Mathf.Abs(deg).ToString();
                    CreateTxt(_isfdHorizonRt, "PTL" + deg, lbl, font, 19, ColWhite, new Vector2(-w * 0.5f - 24f, y), new Vector2(42f, 24f), TextAlignmentOptions.Right);
                    CreateTxt(_isfdHorizonRt, "PTR" + deg, lbl, font, 19, ColWhite, new Vector2(+w * 0.5f + 24f, y), new Vector2(42f, 24f), TextAlignmentOptions.Left);
                }
            }

            var bpPivot = CreateEmpty(root, "BankPtrPivot", Vector2.zero, new Vector2(40f, 40f));
            _isfdBankPtrRt = bpPivot;
            var bpDot = CreatePanel(bpPivot, "BankTri", new Vector2(0f, +266f), new Vector2(16f, 16f), ColAmber);
            bpDot.sprite = _hostileSprite;

            if (_isfdOverlaySprite != null)
            {
                var ov = CreatePanel(root, "IsfdOverlay", Vector2.zero, new Vector2(TileW, TileH), Color.white);
                ov.sprite = _isfdOverlaySprite;
            }

            _isfdIasTxt  = CreateTxt(root, "IasTxt",  "000",    font, 46, ColEmerald, PxToUi(126f, 366f), new Vector2(192f, 58f), TextAlignmentOptions.Center);
            _isfdAltTxt  = CreateTxt(root, "AltTxt",  "0000",   font, 42, ColCyan,    PxToUi(898f, 366f), new Vector2(192f, 58f), TextAlignmentOptions.Center);
            _isfdHdgTxt  = CreateTxt(root, "HdgTxt",  "000°",   font, 38, ColWhite,   PxToUi(512f, 646f), new Vector2(254f, 46f), TextAlignmentOptions.Center);
            _isfdMachTxt = CreateTxt(root, "MachTxt", "M 0.00", font, 27, ColCyan,    PxToUi(114f, 55f),  new Vector2(166f, 44f), TextAlignmentOptions.Center);
            _isfdGTxt    = CreateTxt(root, "GTxt",    "1.0 G",  font, 27, ColEmerald, PxToUi(910f, 55f),  new Vector2(166f, 44f), TextAlignmentOptions.Center);
        }

        private void BuildBsodOverlays(RectTransform t0, RectTransform t1, RectTransform t2, TMP_FontAsset font)
        {
            // Pre-BSOD momentary hit-glitch blue tear bars (flashes briefly on combat impact before fatal BSOD!)
            _preGlitchBarL = CreatePanel(t0, "PreGlitchL", new Vector2(0f, +40f), new Vector2(TileW, 86f), new Color(0.05f, 0.24f, 0.78f, 0.80f));
            _preGlitchBarL.enabled = false;
            _preGlitchBarR = CreatePanel(t1, "PreGlitchR", new Vector2(0f, -60f), new Vector2(TileW, 74f), new Color(0.05f, 0.24f, 0.78f, 0.80f));
            _preGlitchBarR.enabled = false;

            void MakeMfdBsod(
                RectTransform parent, string tag, string stopCode, string defaultBody,
                out GameObject rootGo, out TextMeshProUGUI bodyTxt, out Image alertBg, out TextMeshProUGUI alertTxt, out RectTransform glitchRt)
            {
                var bg = CreatePanel(parent, "BsodOverlay_" + tag, Vector2.zero, new Vector2(TileW, TileH), ColBsodBg);
                rootGo = bg.gameObject;
                var rt = bg.rectTransform;

                // Crisp inverted military BSOD header banner
                CreatePanel(rt, "HdrBar", new Vector2(0f, +298f), new Vector2(920f, 44f), ColBsodHdr);
                CreateTxt(rt, "HdrTxt", $"AVIC J-16 AVIONICS OS  //  CRITICAL KERNEL FAULT  [{tag}]", font, 22, ColBsodBg,
                    new Vector2(0f, +298f), new Vector2(904f, 38f), TextAlignmentOptions.Center);

                // Sad/Fatal system panic headline + STOP error code
                CreateTxt(rt, "SadIcon", ":(", font, 72, ColBsodTxt, new Vector2(-416f, +216f), new Vector2(110f, 84f), TextAlignmentOptions.Left);
                CreateTxt(rt, "PanicHdr", "CRITICAL AIRFRAME / AVIONICS BUS FAILURE DETECTED", font, 24, ColBsodTxt,
                    new Vector2(+56f, +234f), new Vector2(780f, 34f), TextAlignmentOptions.Left);
                CreateTxt(rt, "StopCode", stopCode, font, 27, new Color(0.56f, 0.92f, 1.00f, 1f),
                    new Vector2(+56f, +192f), new Vector2(780f, 38f), TextAlignmentOptions.Left);

                CreatePanel(rt, "Rule1", new Vector2(0f, +154f), new Vector2(920f, 2f), new Color(0.55f, 0.78f, 1.0f, 0.75f));

                // Detailed diagnostic dump body
                bodyTxt = CreateTxt(rt, "BsodBody", defaultBody, font, 21, ColBsodTxt,
                    new Vector2(0f, -24f), new Vector2(900f, 324f), TextAlignmentOptions.TopLeft);
                bodyTxt.textWrappingMode = TextWrappingModes.Normal;

                // Animated horizontal electronic glitch tear bar
                var gImg = CreatePanel(rt, "GlitchTear", new Vector2(0f, 0f), new Vector2(TileW, 24f), new Color(0.32f, 0.76f, 1.0f, 0.24f));
                glitchRt = gImg.rectTransform;

                // Bottom pulsing EJECT warning strip
                alertBg = CreatePanel(rt, "AlertBg", new Vector2(0f, -284f), new Vector2(920f, 64f), new Color(0.84f, 0.12f, 0.12f, 0.95f));
                alertTxt = CreateTxt(rt, "AlertTxt", "[ ! ]  FATAL DAMAGE — EJECT EJECT EJECT  [ ! ]", font, 27, Color.white,
                    new Vector2(0f, -284f), new Vector2(900f, 54f), TextAlignmentOptions.Center);

                rootGo.SetActive(false);
            }

            MakeMfdBsod(t0, "MFD-L", "*** STOP: 0x0000AESA  (KLJ7A_BUS_DEAD)",
                "MIL-STD-1553B DATA BUS .......... TIMEOUT [FAIL]\n" +
                "KLJ-7A AESA TRANSCEIVER ......... LINK LOST\n" +
                "FLCS QUAD-CHANNEL CORE .......... HALTED\n" +
                "OLS-35 IRST / EOTS POD .......... NO SIGNAL\n" +
                "MEM DUMP 0x7FF0C160: 0xDEAD1600 0x0000FAIL",
                out _bsodGoL, out _bsodBodyL, out _bsodAlertBgL, out _bsodAlertL, out _bsodGlitchL);

            MakeMfdBsod(t1, "MFD-R", "*** STOP: 0x0000WS15  (FADEC_HYD_LOSS)",
                "WS-15 L/R FADEC LINK ............ NO CARRIER\n" +
                "HYD SYS A / B PRESSURE .......... 0 PSI [LOSS]\n" +
                "AC GEN 1 / 2 MAIN BUS ........... TRIPPED\n" +
                "12-STATION SMS STORES ........... OFFLINE\n" +
                "AIRFRAME INTEGRITY .............. CRITICAL",
                out _bsodGoR, out _bsodBodyR, out _bsodAlertBgR, out _bsodAlertR, out _bsodGlitchR);

            // Compact high-contrast BSOD for Center ISFD / Rear WSO Center Display
            var bgI = CreatePanel(t2, "BsodOverlay_ISFD", Vector2.zero, new Vector2(TileW, TileH), ColBsodBg);
            _bsodGoI = bgI.gameObject;
            var rti = bgI.rectTransform;
            CreatePanel(rti, "IHdrBar", new Vector2(0f, +290f), new Vector2(880f, 48f), ColBsodHdr);
            CreateTxt(rti, "IHdrTxt", "ISFD  //  ATTITUDE & INS KERNEL FAULT", font, 26, ColBsodBg,
                new Vector2(0f, +290f), new Vector2(860f, 42f), TextAlignmentOptions.Center);
            CreateTxt(rti, "ISad", ":(", font, 96, ColBsodTxt, new Vector2(0f, +168f), new Vector2(220f, 110f), TextAlignmentOptions.Center);
            _bsodBodyI = CreateTxt(rti, "IBody",
                "*** STOP: 0x0000ISFD ***\n\nGYRO / INS REFERENCE LOST\nAIR DATA BUS TIMEOUT\nSTANDBY BATTERY: FAULT",
                font, 30, ColBsodTxt, new Vector2(0f, -22f), new Vector2(840f, 250f), TextAlignmentOptions.Center);
            _bsodBodyI.textWrappingMode = TextWrappingModes.Normal;
            _bsodGlitchI = CreatePanel(rti, "IGlitch", new Vector2(0f, 0f), new Vector2(TileW, 28f), new Color(0.32f, 0.76f, 1.0f, 0.24f)).rectTransform;
            _bsodAlertBgI = CreatePanel(rti, "IAlertBg", new Vector2(0f, -266f), new Vector2(860f, 74f), new Color(0.84f, 0.12f, 0.12f, 0.95f));
            _bsodAlertI = CreateTxt(rti, "IAlertTxt", "NO ATTITUDE DATA — EJECT", font, 32, Color.white,
                new Vector2(0f, -266f), new Vector2(840f, 64f), TextAlignmentOptions.Center);
            _bsodGoI.SetActive(false);
        }

        private void ActivateBsodFault()
        {
            if (_bsodActive) return;
            _bsodActive = true;
            _bsodRenderedFrames = 0;
            _bsodTimer = 0f;
            _bootActive = false;

            if (_bootCgL != null) _bootCgL.gameObject.SetActive(false);
            if (_bootCgR != null) _bootCgR.gameObject.SetActive(false);
            if (_bootCgI != null) _bootCgI.gameObject.SetActive(false);
            if (_targetCamGo  != null) _targetCamGo.SetActive(false);
            if (_landingCamGo != null) _landingCamGo.SetActive(false);
            if (_preGlitchBarL != null) _preGlitchBarL.enabled = false;
            if (_preGlitchBarR != null) _preGlitchBarR.enabled = false;

            if (_bsodGoL != null) _bsodGoL.SetActive(true);
            if (_bsodGoR != null) _bsodGoR.SetActive(true);
            if (_bsodGoI != null) _bsodGoI.SetActive(true);

            UpdateBsodDiagnostics(0f);
        }

        private void UpdateBsodDiagnostics(float dt)
        {
            _bsodTimer += dt;
            int partsLost = _dmgSync != null ? _dmgSync.DestroyedPartCount : 0;
            float minCore = _dmgSync != null ? _dmgSync.MinCoreHitPoints : 0f;
            float ckpInt  = _dmgSync != null ? _dmgSync.VirtualCockpitIntegrity : 0f;
            bool bothEng  = _dmgSync != null && _dmgSync.BothEnginesLost;
            string hitPart = (_dmgSync != null && !string.IsNullOrEmpty(_dmgSync.LastHitPartName))
                ? _dmgSync.LastHitPartName.ToUpperInvariant() : "AIRFRAME";
            float spdKt = _ac != null ? _ac.speed * 1.94384f : 0f;
            float altM  = _ac != null ? Mathf.Max(0f, _ac.GlobalPosition().y) : 0f;

            if (_bsodBodyL != null)
            {
                _bsodBodyL.text =
                    $"MIL-STD-1553B DATA BUS .......... TIMEOUT [FAIL]\n" +
                    $"KLJ-7A AESA TRANSCEIVER ......... LINK LOST\n" +
                    $"FLCS QUAD-CHANNEL CORE .......... HALTED\n" +
                    $"LAST IMPACT ZONE ................ {hitPart}\n" +
                    $"STRUCTURAL MODULES LOST ......... {partsLost:00}  (CORE {Mathf.RoundToInt(minCore):00}%)\n" +
                    $"LAST TELEM: {Mathf.RoundToInt(spdKt):000} KT  |  ALT {Mathf.RoundToInt(altM):0000}M  |  DUMP 0x7FF0C160";
            }
            if (_bsodBodyR != null)
            {
                string engStat = bothEng ? "DUAL FLAMEOUT [DEAD]" : "FADEC BUS LOST [FAIL]";
                _bsodBodyR.text =
                    $"WS-15 L/R PROPULSION ............ {engStat}\n" +
                    $"HYD SYS A / B PRESSURE .......... 0 PSI [LOSS]\n" +
                    $"AC GEN 1 / 2 MAIN BUS ........... TRIPPED\n" +
                    $"12-STATION SMS STORES ........... OFFLINE\n" +
                    $"CANOPY / COCKPIT ARMOR .......... {Mathf.RoundToInt(ckpInt):00}%  (CELL INTACT)\n" +
                    $"RECOVERY: MANUAL K-36DM EJECTION REQUIRED";
            }
            if (_bsodBodyI != null)
            {
                _bsodBodyI.text =
                    $"*** STOP: 0x0000ISFD ***\n\n" +
                    $"GYRO / INS REFERENCE LOST\n" +
                    $"STRUCTURAL MODULES LOST: {partsLost:00}\n" +
                    $"AIRCRAFT BUS: HALTED";
            }

            // Crisp pulsing red/amber EJECT banner + jittering electronic scan tear!
            bool blink = ((int)(_bsodTimer * 4.5f) & 1) == 0;
            Color abCol = blink ? new Color(0.86f, 0.12f, 0.12f, 0.96f) : new Color(0.92f, 0.56f, 0.06f, 0.96f);
            if (_bsodAlertBgL != null) _bsodAlertBgL.color = abCol;
            if (_bsodAlertBgR != null) _bsodAlertBgR.color = abCol;
            if (_bsodAlertBgI != null) _bsodAlertBgI.color = abCol;

            float gY1 = Mathf.Repeat(_bsodTimer * 290f, 640f) - 320f;
            float gY2 = Mathf.Repeat(-_bsodTimer * 210f + 180f, 640f) - 320f;
            if (_bsodGlitchL != null) _bsodGlitchL.anchoredPosition = new Vector2(0f, gY1);
            if (_bsodGlitchR != null) _bsodGlitchR.anchoredPosition = new Vector2(0f, gY2);
            if (_bsodGlitchI != null) _bsodGlitchI.anchoredPosition = new Vector2(0f, gY1 * 0.85f);
        }

        private void BuildBootOverlays(RectTransform t0, RectTransform t1, RectTransform t2, TMP_FontAsset font)
        {
            Color bootBg = new Color(0.008f, 0.022f, 0.036f, 1f);
            Color techLine = new Color(0.14f, 0.56f, 0.72f, 0.55f);

            void MakeMfdBoot(
                RectTransform parent, string topTag,
                out CanvasGroup cg, out RectTransform logoRt, out Image logoImg,
                out RectTransform scanRt, out Image scanImg, out Image flashImg,
                out RectTransform barRt, out Image barImg,
                out TextMeshProUGUI logTxt, out TextMeshProUGUI pctTxt, out TextMeshProUGUI statusTxt)
            {
                var p = CreatePanel(parent, "BootOverlay", Vector2.zero, new Vector2(TileW, TileH), bootBg);
                cg = p.gameObject.AddComponent<CanvasGroup>();

                CreatePanel(p.rectTransform, "TopRule", new Vector2(0f, +320f), new Vector2(944f, 2f), techLine);
                CreatePanel(p.rectTransform, "BotRule", new Vector2(0f, -320f), new Vector2(944f, 2f), techLine);
                CreateTxt(p.rectTransform, "TopTag", topTag, font, 17, ColSlate, new Vector2(0f, +300f), new Vector2(940f, 26f), TextAlignmentOptions.Center);

                var logo = CreatePanel(p.rectTransform, "AvicCrest", new Vector2(0f, +116f), new Vector2(680f, 340f), new Color(1f, 1f, 1f, 0f));
                if (_avicLogoSprite != null) logo.sprite = _avicLogoSprite;
                logoRt = logo.rectTransform;
                logoImg = logo;

                // Holographic cyan scanline sweeping vertically across AVIC crest during boot!
                var sc = CreatePanel(p.rectTransform, "AvicScan", new Vector2(0f, +270f), new Vector2(680f, 14f), new Color(0.28f, 0.94f, 1.00f, 0f));
                scanRt = sc.rectTransform;
                scanImg = sc;

                // Subtle 0.4s AMLCD horizontal wake-up flash
                flashImg = CreatePanel(p.rectTransform, "WakeFlash", new Vector2(0f, +10f), new Vector2(980f, 6f), new Color(0.65f, 0.96f, 1.00f, 0f));

                CreatePanel(p.rectTransform, "MidSep", new Vector2(0f, -64f), new Vector2(840f, 1.5f), new Color(0.12f, 0.40f, 0.52f, 0.50f));

                logTxt = CreateTxt(p.rectTransform, "BLog", "", font, 21, ColEmerald, new Vector2(0f, -150f), new Vector2(836f, 148f), TextAlignmentOptions.TopLeft);
                pctTxt = CreateTxt(p.rectTransform, "BPct", "POST BIT   0%", font, 18, ColCyan, new Vector2(0f, -234f), new Vector2(760f, 24f), TextAlignmentOptions.Right);

                CreatePanel(p.rectTransform, "BarBorder", new Vector2(0f, -258f), new Vector2(764f, 18f), new Color(0.12f, 0.45f, 0.58f, 0.85f));
                CreatePanel(p.rectTransform, "BarBg",     new Vector2(0f, -258f), new Vector2(756f, 12f), new Color(0.02f, 0.08f, 0.12f, 1f));
                var bGo = new GameObject("BarFill", typeof(RectTransform));
                barRt = bGo.GetComponent<RectTransform>();
                barRt.SetParent(p.rectTransform, false);
                barRt.anchorMin = barRt.anchorMax = new Vector2(0.5f, 0.5f);
                barRt.pivot = new Vector2(0f, 0.5f);
                barRt.anchoredPosition = new Vector2(-376f, -258f);
                barRt.sizeDelta = new Vector2(6f, 8f);
                barImg = bGo.AddComponent<Image>();
                barImg.color = ColCyan;

                statusTxt = CreateTxt(p.rectTransform, "BStat", "INITIALIZING AVIONICS BUS...", font, 21, ColSlate, new Vector2(0f, -292f), new Vector2(860f, 30f), TextAlignmentOptions.Center);
            }

            MakeMfdBoot(t0, "AVIC  •  SHENYANG AIRCRAFT CORP.  //  MFD-L  //  KLJ-7A AESA",
                out _bootCgL, out _bootLogoL, out _bootLogoImgL, out _bootScanL, out _bootScanImgL, out _bootFlashL,
                out _bootBarL, out _bootBarImgL, out _bootTxtL, out _bootPctL, out _bootStatusL);
            MakeMfdBoot(t1, "AVIC  •  SHENYANG AIRCRAFT CORP.  //  MFD-R  //  WS-15 FADEC & SMS",
                out _bootCgR, out _bootLogoR, out _bootLogoImgR, out _bootScanR, out _bootScanImgR, out _bootFlashR,
                out _bootBarR, out _bootBarImgR, out _bootTxtR, out _bootPctR, out _bootStatusR);

            // Synchronized ISFD Boot Overlay (compact AVIC winged crest + gyro align!)
            var pi = CreatePanel(t2, "IsfdBootOverlay", Vector2.zero, new Vector2(TileW, TileH), bootBg);
            _bootCgI = pi.gameObject.AddComponent<CanvasGroup>();
            CreatePanel(pi.rectTransform, "ITopRule", new Vector2(0f, +304f), new Vector2(880f, 2f), techLine);
            CreatePanel(pi.rectTransform, "IBotRule", new Vector2(0f, -304f), new Vector2(880f, 2f), techLine);
            var ilogo = CreatePanel(pi.rectTransform, "IAvicCrest", new Vector2(0f, +82f), new Vector2(580f, 290f), new Color(1f, 1f, 1f, 0f));
            if (_avicLogoSprite != null) ilogo.sprite = _avicLogoSprite;
            _bootLogoI = ilogo.rectTransform;
            _bootLogoImgI = ilogo;
            _bootTxtI = CreateTxt(pi.rectTransform, "IBTxt", "ISFD  •  GYRO & AIR DATA ALIGN", font, 26, ColCyan, new Vector2(0f, -120f), new Vector2(820f, 44f), TextAlignmentOptions.Center);
            CreatePanel(pi.rectTransform, "IBarBg", new Vector2(0f, -196f), new Vector2(560f, 14f), new Color(0.04f, 0.14f, 0.20f, 1f));
            var ibGo = new GameObject("IBarFill", typeof(RectTransform));
            _bootBarI = ibGo.GetComponent<RectTransform>();
            _bootBarI.SetParent(pi.rectTransform, false);
            _bootBarI.anchorMin = _bootBarI.anchorMax = new Vector2(0.5f, 0.5f);
            _bootBarI.pivot = new Vector2(0f, 0.5f);
            _bootBarI.anchoredPosition = new Vector2(-276f, -196f);
            _bootBarI.sizeDelta = new Vector2(6f, 8f);
            _bootBarImgI = ibGo.AddComponent<Image>();
            _bootBarImgI.color = ColCyan;
        }

        private void LateUpdate()
        {
            if (!_initialized || _ac == null) return;
            try
            {
                if (_dmgSync == null) _dmgSync = _ac.GetComponent<J16DamageModelSync>();
                bool ejected = (_ac.pilots != null && _ac.pilots.Length > 0 && _ac.pilots[0] != null && _ac.pilots[0].ejected);
                bool inCockpit = (CameraStateManager.cameraMode == CameraMode.cockpit)
                              && (CombatHUD.i == null || CombatHUD.i.aircraft == _ac || (_ac.disabled && CombatHUD.i.aircraft == null));

                // Trigger Military Avionics BSOD when aircraft is disabled OR suffers catastrophic structural/engine/avionics damage!
                bool fatalBsod = _ac.disabled
                              || (_dmgSync != null && (_dmgSync.DestroyedPartCount >= 2
                                                    || _dmgSync.BothEnginesLost
                                                    || _dmgSync.VirtualCockpitIntegrity <= 45f
                                                    || _dmgSync.MinCoreHitPoints <= 12f));
                if (fatalBsod && !_bsodActive)
                    ActivateBsodFault();

                if (_bsodActive)
                {
                    float sunElev = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward.y : 0.5f;
                    float nightT = Mathf.Clamp01(1f - Mathf.InverseLerp(-0.06f, 0.22f, sunElev) * Mathf.Clamp01(RenderSettings.ambientIntensity + 0.35f));
                    float bsodEm = Mathf.Lerp(1.08f, 0.34f, nightT);
                    if (_mfdLMat   != null) _mfdLMat.SetColor("_EmissionColor", Color.white * bsodEm);
                    if (_mfdRMat   != null) _mfdRMat.SetColor("_EmissionColor", Color.white * bsodEm);
                    if (_isfdMat   != null) _isfdMat.SetColor("_EmissionColor", Color.white * bsodEm);
                    if (_mirrorMat != null) _mirrorMat.SetColor("_EmissionColor", Color.black);
                    if (_warnMat   != null)
                    {
                        float wPulse = ((int)(Time.time * 6f) & 1) == 0 ? Mathf.Lerp(0.95f, 0.28f, nightT) : 0.08f;
                        _warnMat.SetColor("_EmissionColor", Color.white * wPulse);
                    }
                    if (_bounceLight != null)
                    {
                        bool showLight = inCockpit && !ejected;
                        if (_bounceLight.enabled != showLight) _bounceLight.enabled = showLight;
                        if (showLight)
                        {
                            _bounceLight.color = new Color(0.12f, 0.38f, 1.00f);
                            float flick = 0.75f + 0.25f * Mathf.Sin(Time.time * 28f);
                            _bounceLight.intensity = Mathf.Lerp(0.05f, 0.16f, nightT) * flick;
                        }
                    }

                    // Always render at least 3 frames immediately so all 7 screens (front + rear WSO) display BSOD even in 3rd-person!
                    if (_bsodRenderedFrames < 3)
                    {
                        _bsodRenderedFrames++;
                        UpdateBsodDiagnostics(Time.deltaTime);
                        SetAllOffscreenCamsEnabled(true, false);
                        return;
                    }

                    // After initial bake: animate blinking EJECT & scan tear at ~8 Hz while inside cockpit, zero cost outside!
                    if (inCockpit && !ejected)
                    {
                        bool tick = Time.time >= _nextRenderTime;
                        if (tick)
                        {
                            _nextRenderTime = Time.time + 0.125f;
                            UpdateBsodDiagnostics(0.125f);
                        }
                        SetAllOffscreenCamsEnabled(tick, false);
                    }
                    else
                    {
                        SetAllOffscreenCamsEnabled(false, false);
                    }
                    return;
                }

                if (ejected)
                {
                    SetAllOffscreenCamsEnabled(false, false);
                    if (_bounceLight != null && _bounceLight.enabled) _bounceLight.enabled = false;
                    if (_mfdLMat   != null) _mfdLMat.SetColor("_EmissionColor", Color.black);
                    if (_mfdRMat   != null) _mfdRMat.SetColor("_EmissionColor", Color.black);
                    if (_isfdMat   != null) _isfdMat.SetColor("_EmissionColor", Color.black);
                    if (_mirrorMat != null) _mirrorMat.SetColor("_EmissionColor", Color.black);
                    return;
                }

                if (_bounceLight != null && _bounceLight.enabled != inCockpit)
                    _bounceLight.enabled = inCockpit;

                if (!inCockpit)
                {
                    SetAllOffscreenCamsEnabled(false, false);
                    return;
                }

                // Pre-BSOD momentary hit-glitch blue tear band when taking flak/cannon hits!
                bool showHitGlitch = _dmgSync != null && (
                    (Time.time - _dmgSync.LastHitTime) < 0.38f
                    || (_dmgSync.MinCoreHitPoints < 65f && Mathf.Repeat(Time.time * 1.9f, 1.0f) < 0.08f));
                if (_preGlitchBarL != null)
                {
                    _preGlitchBarL.enabled = showHitGlitch;
                    if (showHitGlitch) _preGlitchBarL.rectTransform.anchoredPosition = new Vector2(0f, UnityEngine.Random.Range(-240f, 240f));
                }
                if (_preGlitchBarR != null)
                {
                    _preGlitchBarR.enabled = showHitGlitch;
                    if (showHitGlitch) _preGlitchBarR.rectTransform.anchoredPosition = new Vector2(0f, UnityEngine.Random.Range(-240f, 240f));
                }

                if (Time.time >= _nextDimmerTime)
                {
                    _nextDimmerTime = Time.time + 0.10f;
                    float sunElev = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward.y : 0.5f;
                    float nightT = Mathf.Clamp01(1f - Mathf.InverseLerp(-0.06f, 0.22f, sunElev) * Mathf.Clamp01(RenderSettings.ambientIntensity + 0.35f));

                    float ufcpMul   = Mathf.Lerp(0.68f, 0.22f, nightT);
                    float conEmMul  = Mathf.Lerp(0.68f, 0.24f, nightT);
                    float ckpEmMul  = Mathf.Lerp(0.18f, 0.36f, nightT); // Subtle real instrument dial backlighting at night!
                    float mirrorBri = Mathf.Lerp(0.88f, 0.28f, nightT); // Crisp real day mirror -> calm zero-bloom night mirror!
                    float ladMul    = Mathf.Lerp(1.15f, 0.36f, nightT);
                    float isfdMul   = Mathf.Lerp(1.12f, 0.34f, nightT);

                    if (_ufcpMat   != null) _ufcpMat.SetColor("_EmissionColor", new Color(ufcpMul, ufcpMul * 1.04f, ufcpMul));
                    if (_warnMat   != null) _warnMat.SetColor("_EmissionColor", Color.white * Mathf.Lerp(0.85f, 0.20f, nightT));
                    if (_conLMat   != null) _conLMat.SetColor("_EmissionColor", Color.white * conEmMul);
                    if (_conRMat   != null) _conRMat.SetColor("_EmissionColor", Color.white * conEmMul);
                    if (_ctrSubMat != null) _ctrSubMat.SetColor("_EmissionColor", Color.white * Mathf.Lerp(0.72f, 0.22f, nightT));
                    if (_ckpIntMat != null) _ckpIntMat.SetColor("_EmissionColor", Color.white * ckpEmMul);
                    if (_mirrorMat != null) _mirrorMat.SetColor("_EmissionColor", Color.white * mirrorBri);
                    if (_mfdLMat   != null) _mfdLMat.SetColor("_EmissionColor", Color.white * ladMul);
                    if (_mfdRMat   != null) _mfdRMat.SetColor("_EmissionColor", Color.white * ladMul);
                    if (_isfdMat   != null) _isfdMat.SetColor("_EmissionColor", Color.white * isfdMul);
                    if (_bounceLight != null) _bounceLight.intensity = Mathf.Lerp(0.02f, 0.14f, nightT);

                    if (FlightHud.i != null)
                    {
                        // Never dim HMDCenter on look-down (keeps Legacy 2D HMD & Weapons/CM fully readable!)
                        var hmd = J16Compat035Plugin.GetField<Transform>(FlightHud.i, "HMDCenter");
                        if (hmd != null)
                        {
                            var cg = hmd.GetComponent<CanvasGroup>();
                            if (cg != null && cg.alpha < 0.99f) cg.alpha = 1.0f;
                        }
                    }
                }

                // Hide B-Scope underlay whenever TargetCam or LandingCam PiP is active -> zero sweep/blip/line bleed-through!
                if (_scopeClipGo != null)
                {
                    bool camActive = (_targetCamGo != null && _targetCamGo.activeSelf)
                                  || (_landingCamGo != null && _landingCamGo.activeSelf);
                    if (_scopeClipGo.activeSelf == camActive)
                        _scopeClipGo.SetActive(!camActive);
                }

                // Native Unity 6 URP RenderGraph STRICT 1-CAMERA-PER-FRAME STAGGERED SCHEDULER (v15.13):
                // Eliminates 4-camera frame spikes completely & skips rearview mirror when looking away from canopy arch!
                float now = Time.time;
                float intL = _bootActive ? 0.042f : _camLInterval;
                float intR = _bootActive ? 0.042f : _camRInterval;
                float intI = _bootActive ? 0.042f : _camIInterval;

                bool dueL = (_camL != null) && (now >= _nextCamLTime);
                bool dueR = (_camR != null) && (now >= _nextCamRTime);
                bool dueI = (_camIsfd != null) && (now >= _nextCamITime);
                bool dueM = (_mirrorCam != null) && (now >= _nextMirrorTime) && IsLookingNearMirrors();

                bool runL = false, runR = false, runI = false, runM = false;
                // Round-robin pick at most ONE camera per frame so frame times stay butter-flat!
                for (int tries = 0; tries < 4; tries++)
                {
                    int slot = (_rrCursor + tries) & 3;
                    if (slot == 0 && dueI) { runI = true; _nextCamITime   = now + intI;            _rrCursor = (slot + 1) & 3; break; }
                    if (slot == 1 && dueL) { runL = true; _nextCamLTime   = now + intL;            _rrCursor = (slot + 1) & 3; break; }
                    if (slot == 2 && dueM) { runM = true; _nextMirrorTime = now + _mirrorInterval; _rrCursor = (slot + 1) & 3; break; }
                    if (slot == 3 && dueR) { runR = true; _nextCamRTime   = now + intR;            _rrCursor = (slot + 1) & 3; break; }
                }

                if (runM && Camera.main != null)
                    _mirrorCam.cullingMask = Camera.main.cullingMask & ~(1 << StudioLayer) & ~(1 << 3) & ~(1 << 5);

                if (runL || runR || runI)
                {
                    float dt = _lastLogicStamp > 0f ? Mathf.Clamp(now - _lastLogicStamp, 0.008f, 0.25f) : 0.04f;
                    _lastLogicStamp = now;

                    if (_ac.rb != null)
                    {
                        Vector3 v = _ac.rb.linearVelocity;
                        if (_hasPrevVel && dt > 0.005f)
                        {
                            Vector3 aFelt = (v - _prevVelW) / dt - Physics.gravity;
                            float instG = Vector3.Dot(aFelt, _ac.transform.up) / 9.81f;
                            if (!float.IsNaN(instG) && !float.IsInfinity(instG))
                                _smoothG = Mathf.Lerp(_smoothG, Mathf.Clamp(instG, -4.5f, 12.5f), 0.25f);
                        }
                        _prevVelW = v; _hasPrevVel = true;
                    }

                    UpdateBoot(dt);
                    if (runI || runL) UpdateIsfdAndSweep(dt);

                    if ((runR || runL) && now >= _nextTextTime)
                    {
                        _nextTextTime = now + 0.14f;
                        UpdateTelemetryAndSms();
                    }
                    if (runL && now >= _radarScanTimer)
                    {
                        _radarScanTimer = now + 0.25f;
                        UpdateBScopeBlips();
                    }
                }

                SetOffscreenCams(runL, runR, runI, runM);
            }
            catch { }
        }

        private void UpdateBoot(float dt)
        {
            if (!_bootActive) return;
            _bootTime += dt;
            float t = _bootTime;

            // Phase 1 (0.00-0.42s): Crisp AMLCD horizontal wake-up scan flash
            float flashA = t < 0.14f ? Mathf.InverseLerp(0f, 0.14f, t) * 0.85f
                                     : Mathf.Clamp01(1f - Mathf.InverseLerp(0.14f, 0.42f, t)) * 0.85f;
            float flashH = Mathf.Lerp(4f, 260f, Mathf.InverseLerp(0.04f, 0.42f, t));
            if (_bootFlashL != null) { _bootFlashL.color = new Color(0.55f, 0.94f, 1.0f, flashA * 0.55f); _bootFlashL.rectTransform.sizeDelta = new Vector2(980f, flashH); }
            if (_bootFlashR != null) { _bootFlashR.color = new Color(0.55f, 0.94f, 1.0f, flashA * 0.55f); _bootFlashR.rectTransform.sizeDelta = new Vector2(980f, flashH); }

            // Phase 2 (0.30-1.45s): Smooth AVIC Winged Crest ease-out reveal + sweeping holographic scanline!
            float logoT = Mathf.Clamp01((t - 0.30f) / 1.05f);
            float easeOut = 1f - (1f - logoT) * (1f - logoT) * (1f - logoT);
            float logoScale = Mathf.Lerp(0.90f, 1.00f, easeOut);
            Color logoCol = new Color(1f, 1f, 1f, easeOut);
            if (_bootLogoImgL != null) { _bootLogoImgL.color = logoCol; _bootLogoL.localScale = Vector3.one * logoScale; }
            if (_bootLogoImgR != null) { _bootLogoImgR.color = logoCol; _bootLogoR.localScale = Vector3.one * logoScale; }
            if (_bootLogoImgI != null) { _bootLogoImgI.color = logoCol; _bootLogoI.localScale = Vector3.one * logoScale; }

            float scanT = Mathf.Clamp01((t - 0.42f) / 1.15f);
            float scanA = (t > 0.42f && t < 1.62f) ? Mathf.Sin(scanT * Mathf.PI) * 0.72f : 0f;
            float scanY = Mathf.Lerp(+276f, -52f, scanT);
            if (_bootScanL != null) { _bootScanL.anchoredPosition = new Vector2(0f, scanY); _bootScanImgL.color = new Color(0.28f, 0.95f, 1f, scanA); }
            if (_bootScanR != null) { _bootScanR.anchoredPosition = new Vector2(0f, scanY); _bootScanImgR.color = new Color(0.28f, 0.95f, 1f, scanA); }

            // Phase 3 (0.85-3.45s): Cascading subsystem BIT checks + live progress bar
            float prog = Mathf.Clamp01((t - 0.55f) / 2.95f);
            int pct = Mathf.RoundToInt(prog * 100f);
            bool ready = t >= 3.48f;
            Color barCol = ready ? ColEmerald : ColCyan;
            if (_bootBarL != null) { _bootBarL.sizeDelta = new Vector2(Mathf.Lerp(6f, 752f, prog), 8f); _bootBarImgL.color = barCol; }
            if (_bootBarR != null) { _bootBarR.sizeDelta = new Vector2(Mathf.Lerp(6f, 752f, prog), 8f); _bootBarImgR.color = barCol; }
            if (_bootBarI != null) { _bootBarI.sizeDelta = new Vector2(Mathf.Lerp(6f, 552f, prog), 8f); _bootBarImgI.color = barCol; }

            string pctStr = ready ? "POST BIT  100%  [ PASS ]" : $"POST BIT  {pct:00}%";
            if (_bootPctL != null) { _bootPctL.text = pctStr; _bootPctL.color = barCol; }
            if (_bootPctR != null) { _bootPctR.text = pctStr; _bootPctR.color = barCol; }

            if (_bootTxtL != null)
            {
                string l1 = t > 1.35f ? "KLJ-7A AESA MFR BUS ........... [ OK ]\n" : (t > 0.85f ? "KLJ-7A AESA MFR BUS ........... [BIT ]\n" : "");
                string l2 = t > 1.95f ? "OLS-35 IRST / EOTS OPTICS ..... [ OK ]\n" : (t > 1.45f ? "OLS-35 IRST / EOTS OPTICS ..... [BIT ]\n" : "");
                string l3 = t > 2.55f ? "DIGITAL C* FLCS QUAD-CH ....... [ OK ]\n" : (t > 2.05f ? "DIGITAL C* FLCS QUAD-CH ....... [BIT ]\n" : "");
                string l4 = t > 3.15f ? "DATALINK / IFF CRYPTO ......... [ OK ]"   : (t > 2.65f ? "DATALINK / IFF CRYPTO ......... [SYNC]"   : "");
                _bootTxtL.text = l1 + l2 + l3 + l4;
            }
            if (_bootTxtR != null)
            {
                string r1 = t > 1.40f ? "WS-15 L/R FADEC DUAL-CH ....... [ OK ]\n" : (t > 0.90f ? "WS-15 L/R FADEC DUAL-CH ....... [BIT ]\n" : "");
                string r2 = t > 2.00f ? "370 kN THRUST / NOZ ACT ....... [ OK ]\n" : (t > 1.50f ? "370 kN THRUST / NOZ ACT ....... [BIT ]\n" : "");
                string r3 = t > 2.60f ? "12-STATION SMS STORES ......... [ OK ]\n" : (t > 2.10f ? "12-STATION SMS STORES ......... [SCAN]\n" : "");
                string r4 = t > 3.20f ? "J-16 STRIKE FLANKER OS ........ [ RDY ]"  : (t > 2.70f ? "J-16 STRIKE FLANKER OS ........ [LOAD]"   : "");
                _bootTxtR.text = r1 + r2 + r3 + r4;
            }
            if (_bootTxtI != null)
            {
                _bootTxtI.text = ready ? "ISFD ATTITUDE  •  SYSTEM READY"
                                       : (t > 2.0f ? "ISFD  •  HORIZON & BARO SYNC..." : "ISFD  •  GYRO & AIR DATA ALIGN...");
                _bootTxtI.color = ready ? ColEmerald : ColCyan;
            }

            // Phase 4 (3.48-4.20s): Emerald SYSTEMS ONLINE confirmation
            if (ready)
            {
                float pulse = 0.78f + 0.22f * Mathf.Sin((t - 3.48f) * 14f);
                Color okCol = new Color(ColEmerald.r, ColEmerald.g, ColEmerald.b, pulse);
                if (_bootStatusL != null) { _bootStatusL.text = "●  SYSTEMS ONLINE  •  J-16 READY  ●"; _bootStatusL.color = okCol; }
                if (_bootStatusR != null) { _bootStatusR.text = "●  SYSTEMS ONLINE  •  J-16 READY  ●"; _bootStatusR.color = okCol; }
            }
            else if (t > 0.85f)
            {
                if (_bootStatusL != null) { _bootStatusL.text = "RUNNING BUILT-IN TEST (BIT)..."; _bootStatusL.color = ColCyan; }
                if (_bootStatusR != null) { _bootStatusR.text = "RUNNING BUILT-IN TEST (BIT)..."; _bootStatusR.color = ColCyan; }
            }

            // Phase 5 (4.20-4.65s): Silky 0.45s fade-out into live operational displays!
            if (t >= BootDuration)
            {
                float fade = Mathf.Clamp01(1f - (t - BootDuration) / 0.45f);
                if (_bootCgL != null) _bootCgL.alpha = fade;
                if (_bootCgR != null) _bootCgR.alpha = fade;
                if (_bootCgI != null) _bootCgI.alpha = fade;
                if (fade <= 0.01f)
                {
                    _bootActive = false;
                    if (_bootCgL != null) _bootCgL.gameObject.SetActive(false);
                    if (_bootCgR != null) _bootCgR.gameObject.SetActive(false);
                    if (_bootCgI != null) _bootCgI.gameObject.SetActive(false);
                }
            }
        }

        private void UpdateIsfdAndSweep(float dt)
        {
            _sweepPhase = (_sweepPhase + dt * 0.90f) % 2.0f;
            float tri = _sweepPhase < 1.0f ? _sweepPhase : (2.0f - _sweepPhase);
            if (_bSweepRt != null) _bSweepRt.anchoredPosition = new Vector2(Mathf.Lerp(-366f, +366f, tri), 0f);

            if (_isfdHorizonRt != null)
            {
                Vector3 fwd = _ac.transform.forward;
                float pitchDeg = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
                float rollDeg  = Mathf.Atan2(-_ac.transform.right.y, _ac.transform.up.y) * Mathf.Rad2Deg;
                _isfdHorizonRt.localRotation = Quaternion.Euler(0f, 0f, -rollDeg);
                _isfdHorizonRt.anchoredPosition = new Vector2(0f, -pitchDeg * 9.5f);
                if (_isfdBankPtrRt != null)
                    _isfdBankPtrRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Clamp(-rollDeg, -60f, 60f));
            }
        }

        private void UpdateTelemetryAndSms()
        {
            float spdKt = _ac.speed * 1.94384f;
            float altM  = Mathf.Max(0f, _ac.GlobalPosition().y);
            float hdg   = Mathf.Repeat(_ac.transform.eulerAngles.y, 360f);
            float mach  = _ac.speed / Mathf.Max(290f, 340f - 0.005f * altM);
            var inp = _ac.GetInputs();
            float thr = inp != null ? Mathf.Clamp01(inp.throttle) : 0f;
            float fuel = _ac.GetFuelLevel();

            float aoaDeg = 0f;
            if (_ac.rb != null && _ac.speed > 5f)
            {
                Vector3 locV = Quaternion.Inverse(_ac.transform.rotation) * _ac.rb.linearVelocity;
                aoaDeg = Mathf.Atan2(-locV.y, Mathf.Max(locV.z, 5f)) * Mathf.Rad2Deg;
            }

            Color gCol = _smoothG > 8.5f ? ColRed : (_smoothG > 6.0f ? ColAmber : ColEmerald);
            if (_sbMachTxt != null) _sbMachTxt.text = $"{mach:F2}";
            if (_sbIasTxt  != null) _sbIasTxt.text  = $"{Mathf.RoundToInt(spdKt):000}";
            if (_sbAltTxt  != null) _sbAltTxt.text  = $"{Mathf.RoundToInt(altM):0000}";
            if (_sbGTxt    != null) { _sbGTxt.text = $"{_smoothG:F1}G"; _sbGTxt.color = gCol; }
            if (_sbAoaTxt  != null) { _sbAoaTxt.text = $"{aoaDeg:F1}°"; _sbAoaTxt.color = Mathf.Abs(aoaDeg) > 24f ? ColAmber : ColWhite; }
            if (_sbHdgTxt  != null) _sbHdgTxt.text  = $"{Mathf.RoundToInt(hdg):000}°";

            if (_isfdIasTxt  != null) _isfdIasTxt.text  = $"{Mathf.RoundToInt(spdKt):000}";
            if (_isfdAltTxt  != null) _isfdAltTxt.text  = $"{Mathf.RoundToInt(altM):0000}";
            if (_isfdHdgTxt  != null) _isfdHdgTxt.text  = $"{Mathf.RoundToInt(hdg):000}°";
            if (_isfdMachTxt != null) _isfdMachTxt.text = $"M {mach:F2}";
            if (_isfdGTxt    != null) { _isfdGTxt.text = $"{_smoothG:F1} G"; _isfdGTxt.color = gCol; }

            bool ab = thr > 0.89f;
            bool mil = thr > 0.72f && !ab;
            if (_engHdrTxt != null) _engHdrTxt.text = $"WS-15 FADEC  •  {Mathf.RoundToInt(spdKt):000} KT  •  M {mach:F2}  •  {Mathf.RoundToInt(altM):0000}M";

            float n1 = 0.28f + 0.72f * thr;
            float needleZ = Mathf.Lerp(+135f, -135f, n1);
            Color nCol = ab ? ColRed : (mil ? ColAmber : ColEmerald);
            if (_needleL != null) { _needleL.localRotation = Quaternion.Euler(0f, 0f, needleZ); _needleLImg.color = nCol; }
            if (_needleR != null) { _needleR.localRotation = Quaternion.Euler(0f, 0f, needleZ); _needleRImg.color = nCol; }

            string n1Str = ab ? "AB" : $"{Mathf.RoundToInt(n1 * 100f)}%";
            int egtC = Mathf.RoundToInt(Mathf.Lerp(430f, ab ? 1140f : 890f, thr));
            int nozPct = ab ? Mathf.RoundToInt(Mathf.Lerp(28f, 100f, Mathf.InverseLerp(0.88f, 1.0f, thr)))
                            : Mathf.RoundToInt(Mathf.Lerp(72f, 22f,  Mathf.InverseLerp(0.08f, 0.88f, thr)));
            string egtStr = $"EGT {egtC}°  NOZ {nozPct}%";
            if (_n1LTxt  != null) { _n1LTxt.text = n1Str; _n1LTxt.color = nCol; }
            if (_n1RTxt  != null) { _n1RTxt.text = n1Str; _n1RTxt.color = nCol; }
            if (_egtLTxt != null) { _egtLTxt.text = egtStr; _egtLTxt.color = ab ? ColAmber : ColSlate; }
            if (_egtRTxt != null) { _egtRTxt.text = egtStr; _egtRTxt.color = ab ? ColAmber : ColSlate; }

            Color fCol = fuel < 0.18f ? ColRed : (fuel < 0.30f ? ColAmber : ColCyan);
            if (_fuelBarRt != null)
            {
                _fuelBarRt.sizeDelta = new Vector2(44f, Mathf.Clamp(182f * fuel, 4f, 182f));
                _fuelBarImg.color = fCol;
            }
            if (_fuelPctTxt != null) { _fuelPctTxt.text = $"{Mathf.RoundToInt(fuel * 100f)}%"; _fuelPctTxt.color = fCol; }
            if (_fuelKgTxt  != null) { _fuelKgTxt.text  = $"{Mathf.RoundToInt(fuel * 9400f)}";  _fuelKgTxt.color  = ColWhite; }
            if (_thrModeTxt != null)
            {
                _thrModeTxt.text  = ab ? "WS-15 AB" : (mil ? "MIL DRY" : (thr <= 0.005f ? "AIRBRK" : "CRUISE"));
                _thrModeTxt.color = ab ? ColRed : (thr <= 0.005f ? ColAmber : (mil ? ColAmber : ColEmerald));
            }

            bool gearDn = _ac.gearState != LandingGear.GearState.LockedRetracted && _ac.gearState != LandingGear.GearState.Retracting;
            bool brkOn = (thr <= 0.005f) || (inp != null && inp.brake > 0.15f);
            if (!brkOn && _airbrakes != null)
                for (int i = 0; i < _airbrakes.Length; i++)
                    if (_airbrakes[i] != null && J16Compat035Plugin.GetField<float>(_airbrakes[i], "openAmount") > 0.10f) brkOn = true;
            bool assistOn = _ac.flightAssist;

            if (_pillGear != null) { _pillGear.text = gearDn ? "GEAR DN" : "GEAR UP"; _pillGear.color = gearDn ? ColEmerald : ColSlate; }
            if (_pillFlap != null) { bool flp = gearDn && _ac.speed >= 8f && _ac.speed < 130f; _pillFlap.text = flp ? "FLP 20°" : "FLP 0°"; _pillFlap.color = flp ? ColCyan : ColSlate; }
            if (_pillBrk != null)
            {
                if (_dragChute == null) _dragChute = _ac.GetComponent<J16DragChuteController>();
                if (_dragChute != null && _dragChute.IsDeployed)
                {
                    bool col = _dragChute.State == J16DragChuteController.ChuteState.Collapsing;
                    SetTextIfChanged(_pillBrk, col ? "CHUTE--" : "CHUTE");
                    _pillBrk.color = col ? ColAmber : ColEmerald;
                }
                else
                {
                    SetTextIfChanged(_pillBrk, brkOn ? "BRK OUT" : "SPDBRK");
                    _pillBrk.color = brkOn ? ColAmber : ColSlate;
                }
            }
            if (_pillAb   != null) { _pillAb.text   = ab ? "AB MAX" : "MIL DRY";      _pillAb.color   = ab ? ColRed : ColEmerald; }
            if (_pillFlcs != null) { _pillFlcs.text = assistOn ? "FLCS ON" : "COBRA"; _pillFlcs.color = assistOn ? ColCyan : ColAmber; }
            if (_pillHook != null)
            {
                if (_flareEjector == null) _flareEjector = _ac.GetComponentInChildren<FlareEjector>(true);
                if (_flareEjector == null) { _pillHook.text = "CM --"; _pillHook.color = ColSlate; }
                else
                {
                    int cmAmmo = _flareEjector.GetAmmo();
                    _pillHook.text  = $"CM {cmAmmo}";
                    _pillHook.color = cmAmmo > 30 ? ColEmerald : (cmAmmo > 0 ? ColAmber : ColRed);
                }
            }

            if (_ac.weaponManager != null && _ac.weaponManager.hardpointSets != null)
            {
                var curStation = _ac.weaponManager.currentWeaponStation;
                var sets = _ac.weaponManager.hardpointSets;
                string activeMode = "NAV";
                if (_spawnedWeaponsCache.Count > 24) _spawnedWeaponsCache.Clear();
                for (int i = 0; i < 8; i++)
                {
                    if (_smsNameTxt[i] == null) continue;
                    if (i >= sets.Length || sets[i] == null)
                    {
                        SetTextIfChanged(_smsNameTxt[i], ""); SetTextIfChanged(_smsQtyTxt[i], "");
                        if (_smsRowHi[i] != null) _smsRowHi[i].enabled = false;
                        continue;
                    }
                    var hs = sets[i];
                    string wName = (hs.mount.WeaponMount != null && !string.IsNullOrEmpty(hs.mount.WeaponMount.mountName))
                        ? hs.mount.WeaponMount.mountName : "---";
                    if (wName.Length > 18) wName = wName.Substring(0, 18);
                    int ammo = 0;
                    _perHpAmmoBuf[0] = 0; _perHpAmmoBuf[1] = 0;
                    if (hs.hardpoints != null)
                    {
                        for (int h = 0; h < hs.hardpoints.Count; h++)
                        {
                            var hp = hs.hardpoints[h];
                            if (hp == null) continue;
                            int hAmmo = 0;
                            if (hp.BuiltInWeapons != null)
                                foreach (var bw in hp.BuiltInWeapons) if (bw != null) hAmmo += bw.GetAmmoTotal();
                            var sp = J16Compat035Plugin.GetField<GameObject>(hp, "spawnedPrefab");
                            if (sp != null)
                            {
                                if (!_spawnedWeaponsCache.TryGetValue(sp, out var cachedWs) || cachedWs == null)
                                {
                                    cachedWs = sp.GetComponentsInChildren<Weapon>(true);
                                    _spawnedWeaponsCache[sp] = cachedWs;
                                }
                                for (int wi = 0; wi < cachedWs.Length; wi++)
                                    if (cachedWs[wi] != null) hAmmo += cachedWs[wi].GetAmmoTotal();
                            }
                            ammo += hAmmo;
                            if (h < 2) _perHpAmmoBuf[h] = hAmmo;
                        }
                    }
                    bool active = curStation != null && curStation.WeaponInfo != null
                               && hs.mount.WeaponMount != null
                               && curStation.WeaponInfo == hs.mount.WeaponMount.info;
                    if (active)
                        activeMode = (i == 0) ? "GUN" : (wName.IndexOf("AAM", StringComparison.OrdinalIgnoreCase) >= 0 ? "A/A" : "A/G");

                    Color rowCol = active ? ColCyan : (ammo > 0 ? ColEmerald : ColSlate);
                    SetTextIfChanged(_smsNameTxt[i], $"{SmsLabels[i]}  {wName}");
                    _smsNameTxt[i].color = rowCol;
                    SetTextIfChanged(_smsQtyTxt[i], ammo.ToString());
                    _smsQtyTxt[i].color  = active ? ColWhite : rowCol;
                    if (_smsRowHi[i] != null) _smsRowHi[i].enabled = active;

                    if (i >= 1 && i <= 6)
                    {
                        int d0 = (i - 1) * 2;
                        for (int side = 0; side < 2; side++)
                        {
                            if (_pylonDots[d0 + side] == null) continue;
                            bool hasOrd = _perHpAmmoBuf[side] > 0;
                            _pylonDots[d0 + side].color = active ? (hasOrd ? ColCyan : ColAmber)
                                                                 : (hasOrd ? ColEmerald : new Color(0.16f, 0.25f, 0.30f, 0.65f));
                        }
                    }
                }
                if (_sbModeTxt != null) { SetTextIfChanged(_sbModeTxt, activeMode); _sbModeTxt.color = activeMode == "A/A" ? ColCyan : (activeMode == "A/G" ? ColAmber : ColEmerald); }
            }
        }

        private void UpdateBScopeBlips()
        {
            for (int i = 0; i < MaxBlips; i++) if (_blipImg[i] != null) _blipImg[i].enabled = false;
            for (int i = 0; i < MaxBlipTags; i++) if (_blipTagTxt[i] != null) _blipTagTxt[i].enabled = false;
            if (_lockBoxImg != null) _lockBoxImg.enabled = false;

            Unit locked = null;
            try
            {
                if (CombatHUD.i != null && CombatHUD.i.TargetList != null && CombatHUD.i.TargetList.Count > 0)
                    locked = CombatHUD.i.TargetList[0];
            }
            catch { }

            Vector3 myPos = _ac.transform.position;
            Quaternion invRot = Quaternion.Inverse(_ac.transform.rotation);
            int idx = 0;
            int tagIdx = 0;

            var allUnits = UnitRegistry.allUnits;
            if (allUnits != null)
            {
                for (int i = 0; i < allUnits.Count && idx < MaxBlips; i++)
                {
                    var u = allUnits[i];
                    if (u == null || u == _ac || u.disabled) continue;
                    Vector3 relW = u.transform.position - myPos;
                    float dist = relW.magnitude;
                    if (dist > RadarMaxRangeM || dist < 150f) continue;
                    Vector3 relL = invRot * relW;
                    if (relL.z <= 0f) continue;
                    float azDeg = Mathf.Atan2(relL.x, relL.z) * Mathf.Rad2Deg;
                    if (Mathf.Abs(azDeg) > 70f) continue;

                    // Inside ScopeClip (750x522): X=[-352..+352], Y=[-242..+242]
                    float bx = (azDeg / 70f) * 352f;
                    float by = Mathf.Lerp(-242f, +242f, dist / RadarMaxRangeM);

                    bool hostile = (_ac.NetworkHQ != null && u.NetworkHQ != null && u.NetworkHQ != _ac.NetworkHQ);
                    bool isMsl = u is Missile;
                    _blipRt[idx].anchoredPosition = new Vector2(bx, by);
                    _blipImg[idx].sprite = (hostile || isMsl) ? _hostileSprite : _friendlySprite;
                    _blipImg[idx].color  = isMsl ? ColAmber : (hostile ? ColRed : ColCyan);
                    _blipImg[idx].enabled = true;

                    if (tagIdx < MaxBlipTags && (hostile || u == locked))
                    {
                        float tAltKm = Mathf.Max(0f, u.GlobalPosition().y) * 0.001f;
                        _blipTagRt[tagIdx].anchoredPosition = new Vector2(bx + 50f, by);
                        _blipTagTxt[tagIdx].text  = $"{tAltKm:F1}";
                        _blipTagTxt[tagIdx].color = u == locked ? ColAmber : (isMsl ? ColAmber : ColRed);
                        _blipTagTxt[tagIdx].enabled = true;
                        tagIdx++;
                    }

                    if (u == locked && _lockBoxRt != null)
                    {
                        _lockBoxRt.anchoredPosition = new Vector2(bx, by);
                        _lockBoxImg.enabled = true;
                    }
                    idx++;
                }
            }

            if (_rdrLockTxt != null)
            {
                if (locked != null && !locked.disabled)
                {
                    float dKm = Vector3.Distance(myPos, locked.transform.position) * 0.001f;
                    float tAltM = Mathf.Max(0f, locked.GlobalPosition().y);
                    string un = locked.unitName ?? "TGT";
                    if (un.Length > 15) un = un.Substring(0, 15);
                    _rdrLockTxt.text = $"STT LOCK  •  {un}  •  {dKm:F1}KM  •  {Mathf.RoundToInt(tAltM)}M";
                    _rdrLockTxt.color = ColAmber;
                }
                else
                {
                    _rdrLockTxt.text = $"KLJ-7A TWS  •  TRK {idx:00}  •  120KM SCAN";
                    _rdrLockTxt.color = ColEmerald;
                }
            }
        }

        private static RectTransform CreateEmpty(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        private static Image CreatePanel(Transform parent, string name, Vector2 pos, Vector2 size, Color col)
        {
            var rt = CreateEmpty(parent, name, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = col;
            img.raycastTarget = false;
            return img;
        }

        private static TextMeshProUGUI CreateTxt(Transform parent, string name, string text, TMP_FontAsset font, float size, Color col, Vector2 pos, Vector2 box, TextAlignmentOptions align)
        {
            var rt = CreateEmpty(parent, name, pos, box);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = col;
            tmp.alignment = align;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Truncate;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform ch in go.transform) SetLayerRecursive(ch.gameObject, layer);
        }
    }
}
