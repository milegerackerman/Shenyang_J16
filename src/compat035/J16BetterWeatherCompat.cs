using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace J16Compat035
{
    // =========================================================================
    // J-16 × Better Weather (local.betterweather / CanopyRain 1.0.x) Soft Compat (v15.4)
    //   Zero hard dependency on BetterWeather.dll: activates automatically via
    //   reflection ONLY when CanopyRain.RainController is loaded at runtime!
    //
    //   Fixes every Better Weather × J-16 integration point cleanly:
    //     1. GlassShader(Material): maps Mat_J16_CanopyGlass -> true (canopy bubble [2]
    //        & forward windshield [3] ONLY) and blocks HUD/Optics/Mirror/Frame/MFD!
    //     2. FindGlass(): registers BOTH J16_Canopy (bubble) AND J16_CockpitPod (fixed
    //        forward windshield) in 1st-person view, updates Fit() & CanopyAxis() so
    //        raindrops, streaks, snow slide, mist, frost, cloud icing, Downpour, and
    //        world-rain cockpit exclusion match the full tandem canopy to the millimeter!
    //     3. RainPass.On(Glass): instantly drops J16_Canopy upon explosive ejection
    //        while keeping J16_CockpitPod windshield alive on the armored cockpit cell!
    //     4. ScreenGlass.Named / Barred: fast-paths J16_Canopy & J16_CockpitPod in
    //        3rd-person OutsideGlass() (skipping GPU ReadPixels heuristic) and bars
    //        Cockpit_HUD_Glass / OLS-30 optics / MFDs from ever receiving canopy rain!
    //     5. RainController.Indoors(Aircraft) + WetSkin.IsGlass(Material): keeps every
    //        J-16 interior panel, MFD, UFCP, mirror, HOTAS, seat & pilot bone-dry while
    //        allowing full Better Weather wet-skin sheen & BodyRunoff drips on the
    //        exterior airframe, LERX, wings, pylons & canopy frame!
    // =========================================================================
    internal static class J16BetterWeatherCompat
    {
        private const BindingFlags AnyBF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static bool _installed;
        internal static bool IsInstalled => _installed;
        private static FieldInfo _fRcAircraft;
        private static FieldInfo _fRcPass;
        private static FieldInfo _fPassPanes;
        private static FieldInfo _fPassDome;
        private static FieldInfo _fGlassRenderer;
        private static FieldInfo _fGlassSubmeshes;
        private static MethodInfo _mRcAddSingle;
        private static MethodInfo _mRcCanopyAxis0;
        private static MethodInfo _mPassFit;

        private static readonly HashSet<int> _loggedAircraftIds = new HashSet<int>();

        internal static void TryInstall(Harmony harmony)
        {
            if (_installed || harmony == null) return;
            if (J16Compat035Plugin.EnableBetterWeatherCompat != null && !J16Compat035Plugin.EnableBetterWeatherCompat.Value)
            {
                J16Compat035Plugin.Log?.LogInfo("[J16BetterWeather] Disabled by config [Compatibility] EnableBetterWeatherCompat=false.");
                return;
            }

            try
            {
                Type tRc = AccessTools.TypeByName("CanopyRain.RainController");
                if (tRc == null) return; // Better Weather not installed -> zero overhead!

                Type tWetSkin     = AccessTools.TypeByName("CanopyRain.WetSkin");
                Type tRainPass    = AccessTools.TypeByName("CanopyRain.RainPass");
                Type tGlass       = AccessTools.TypeByName("CanopyRain.RainPass+Glass");
                Type tScreenGlass = AccessTools.TypeByName("CanopyRain.ScreenGlass");

                _fRcAircraft    = tRc.GetField("aircraft", AnyBF);
                _fRcPass        = tRc.GetField("pass", AnyBF);
                _mRcAddSingle   = tRc.GetMethod("Add", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                                                null, new[] { typeof(Renderer), typeof(float) }, null);
                _mRcCanopyAxis0 = tRc.GetMethod("CanopyAxis", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                                                null, Type.EmptyTypes, null);

                if (tRainPass != null)
                {
                    _fPassPanes = tRainPass.GetField("Panes", AnyBF);
                    _fPassDome  = tRainPass.GetField("Dome", AnyBF);
                    _mPassFit   = tRainPass.GetMethod("Fit", AnyBF);
                }
                if (tGlass != null)
                {
                    _fGlassRenderer  = tGlass.GetField("Renderer", AnyBF);
                    _fGlassSubmeshes = tGlass.GetField("Submeshes", AnyBF);
                }

                int patchCount = 0;

                // 1. RainController.GlassShader(Material m) -> exact canopy/windshield glass selection
                var mGlassShader = tRc.GetMethod("GlassShader", AnyBF, null, new[] { typeof(Material) }, null);
                if (mGlassShader != null)
                {
                    harmony.Patch(mGlassShader, postfix: new HarmonyMethod(typeof(J16BetterWeatherCompat), nameof(PostfixGlassShader)));
                    patchCount++;
                }

                // 2. WetSkin.IsGlass(Material m) -> shield J-16 cockpit interior, mirrors, screens & glass from wet-metal sheen
                if (tWetSkin != null)
                {
                    var mWetIsGlass = tWetSkin.GetMethod("IsGlass", AnyBF, null, new[] { typeof(Material) }, null);
                    if (mWetIsGlass != null)
                    {
                        harmony.Patch(mWetIsGlass, postfix: new HarmonyMethod(typeof(J16BetterWeatherCompat), nameof(PostfixWetSkinIsGlass)));
                        patchCount++;
                    }
                }

                // 3. RainController.FindGlass() -> register both J16_Canopy (bubble) + J16_CockpitPod (fixed forward windshield)
                var mFindGlass = tRc.GetMethod("FindGlass", AnyBF, null, Type.EmptyTypes, null);
                if (mFindGlass != null && _fRcAircraft != null && _fRcPass != null && _mRcAddSingle != null)
                {
                    harmony.Patch(mFindGlass, postfix: new HarmonyMethod(typeof(J16BetterWeatherCompat), nameof(PostfixFindGlass)));
                    patchCount++;
                }

                // 4. RainController.Indoors(Aircraft a) -> populate J-16 cockpit interior & pilot renderers (since cockpitRenderers=[])
                var mIndoors = tRc.GetMethod("Indoors", AnyBF, null, new[] { typeof(Aircraft) }, null);
                if (mIndoors != null)
                {
                    harmony.Patch(mIndoors, postfix: new HarmonyMethod(typeof(J16BetterWeatherCompat), nameof(PostfixIndoors)));
                    patchCount++;
                }

                // 5. RainPass.On(RainPass.Glass g) -> drop jettisoned J16_Canopy, preserve J16_CockpitPod survival cell
                if (tRainPass != null && tGlass != null && _fGlassRenderer != null)
                {
                    var mPassOn = tRainPass.GetMethod("On", AnyBF, null, new[] { tGlass }, null);
                    if (mPassOn != null)
                    {
                        harmony.Patch(mPassOn, postfix: new HarmonyMethod(typeof(J16BetterWeatherCompat), nameof(PostfixRainPassOn)));
                        patchCount++;
                    }
                }

                // 6. ScreenGlass.Named / Barred -> fast-path outer canopy panes in 3rd-person & bar HUD/Optics/MFDs
                if (tScreenGlass != null)
                {
                    var mNamed = tScreenGlass.GetMethod("Named", AnyBF, null, new[] { typeof(Renderer) }, null);
                    if (mNamed != null)
                    {
                        harmony.Patch(mNamed, postfix: new HarmonyMethod(typeof(J16BetterWeatherCompat), nameof(PostfixScreenGlassNamed)));
                        patchCount++;
                    }
                    var mBarred = tScreenGlass.GetMethod("Barred", AnyBF, null, new[] { typeof(Renderer) }, null);
                    if (mBarred != null)
                    {
                        harmony.Patch(mBarred, postfix: new HarmonyMethod(typeof(J16BetterWeatherCompat), nameof(PostfixScreenGlassBarred)));
                        patchCount++;
                    }
                }

                _installed = true;
                J16Compat035Plugin.Log?.LogInfo(
                    $"[J16BetterWeather] Better Weather ({tRc.Assembly.GetName().Version}) detected -> installed {patchCount}/7 soft-compat hooks (windshield+bubble rain/snow/frost/icing, dry cockpit interior, wet airframe, ejection sync).");
            }
            catch (Exception ex)
            {
                J16Compat035Plugin.Log?.LogWarning("[J16BetterWeather] Soft-compat install skipped due to unexpected BetterWeather version: " + ex.Message);
            }
        }

        // ---------------------------------------------------------------------
        // Material Classification Helpers (Matches both shared & "(Instance)")
        // ---------------------------------------------------------------------
        private static bool IsJ16CanopyGlassMaterial(Material m)
        {
            if (m == null) return false;
            string n = m.name;
            return !string.IsNullOrEmpty(n)
                && n.StartsWith("Mat_J16_CanopyGlass", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsJ16DryOrGlassMaterial(Material m)
        {
            if (m == null) return false;
            string n = m.name;
            if (string.IsNullOrEmpty(n) || !n.StartsWith("Mat_J16_", StringComparison.OrdinalIgnoreCase))
                return false;

            // Exterior airframe / canopy bow / gear / pylons / exposed wreckage internals SHOULD get WetSkin sheen!
            if (n.StartsWith("Mat_J16_Exterior", StringComparison.OrdinalIgnoreCase)
             || n.StartsWith("Mat_J16_CanopyFrame", StringComparison.OrdinalIgnoreCase)
             || n.StartsWith("Mat_J16_LandingGear", StringComparison.OrdinalIgnoreCase)
             || n.StartsWith("Mat_J16_Pylon", StringComparison.OrdinalIgnoreCase)
             || n.StartsWith("Mat_J16_Details", StringComparison.OrdinalIgnoreCase)
             || n.StartsWith("Mat_J16_InteriorStruct", StringComparison.OrdinalIgnoreCase)
             || n.StartsWith("Mat_J16_Inner", StringComparison.OrdinalIgnoreCase))
                return false;

            // Everything else under Mat_J16_* is glass, optics, mirrors, displays, HOTAS, seats, consoles, or interior trim -> keep dry!
            return true;
        }

        private static bool IsJ16OuterCanopyRenderer(Renderer r)
        {
            if (r == null) return false;
            string n = r.gameObject.name;
            return string.Equals(n, "J16_Canopy", StringComparison.OrdinalIgnoreCase)
                || string.Equals(n, "J16_CockpitPod", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsOnJ16Hierarchy(Transform t)
        {
            if (t == null) return false;
            var ac = t.GetComponentInParent<Aircraft>();
            if (ac != null) return J16Compat035Plugin.IsJ16(ac);
            var up = t.GetComponentInParent<UnitPart>();
            if (up != null && up.parentUnit is Aircraft pac) return J16Compat035Plugin.IsJ16(pac);
            return false;
        }

        private static bool IsJ16PureInteriorRenderer(Renderer r)
        {
            if (r == null) return false;
            string n = r.gameObject.name;
            if (string.IsNullOrEmpty(n)) return false;

            // Mixed exterior+interior meshes stay OUT of Indoors (their interior submeshes are shielded by PostfixWetSkinIsGlass!)
            if (string.Equals(n, "J16_Canopy", StringComparison.OrdinalIgnoreCase)
             || string.Equals(n, "J16_CockpitPod", StringComparison.OrdinalIgnoreCase))
                return false;

            if (string.Equals(n, "J16_Cockpit_Interior", StringComparison.OrdinalIgnoreCase)
             || n.StartsWith("J16_Cockpit_", StringComparison.OrdinalIgnoreCase)
             || n.StartsWith("Cockpit_", StringComparison.OrdinalIgnoreCase)
             || string.Equals(n, "seat_01", StringComparison.OrdinalIgnoreCase)
             || string.Equals(n, "seat_02", StringComparison.OrdinalIgnoreCase))
                return true;

            // Child meshes under cockpit stick/throttle/rudder/gear-lever pivots or interior tub
            Transform p = r.transform.parent;
            int hops = 0;
            while (p != null && hops < 4)
            {
                string pn = p.name;
                if (string.Equals(pn, "J16_Cockpit_Interior", StringComparison.OrdinalIgnoreCase)
                 || pn.StartsWith("J16_Cockpit_", StringComparison.OrdinalIgnoreCase)
                 || pn.StartsWith("J16_AvionicsCanvas", StringComparison.OrdinalIgnoreCase))
                    return true;
                p = p.parent;
                hops++;
            }
            return false;
        }

        private static bool IsJ16BarredNonCanopyRenderer(Renderer r)
        {
            if (r == null) return false;
            string n = r.gameObject.name;
            if (string.IsNullOrEmpty(n)) return false;
            if (IsJ16OuterCanopyRenderer(r)) return false;

            if (n.StartsWith("J16_Cockpit", StringComparison.OrdinalIgnoreCase)
             || n.StartsWith("J16_Avionics", StringComparison.OrdinalIgnoreCase))
                return true;

            if (n.StartsWith("Cockpit_", StringComparison.OrdinalIgnoreCase)
             || string.Equals(n, "seat_01", StringComparison.OrdinalIgnoreCase)
             || string.Equals(n, "seat_02", StringComparison.OrdinalIgnoreCase)
             || string.Equals(n, "optic1_gun", StringComparison.OrdinalIgnoreCase)
             || string.Equals(n, "optic1_turret", StringComparison.OrdinalIgnoreCase))
                return IsOnJ16Hierarchy(r.transform);

            return false;
        }

        private static bool IsJ16CanopyJettisoned(Renderer canopyRenderer)
        {
            if (canopyRenderer == null) return true;
            // Intact or breakup-attached: J16_Canopy -> J16_Canopy_Hinge (no RB) -> J16_Canopy_Hinge_Pivot
            // Ejected by Canopy.EjectionSequence(): J16_Canopy_Hinge gets a free-flying Rigidbody & is unparented to Datum.origin!
            Transform hinge = canopyRenderer.transform.parent;
            if (hinge == null) return true;
            if (hinge.GetComponent<Rigidbody>() != null) return true;
            return false;
        }

        private static MeshRenderer FindRendererByName(Aircraft ac, string targetName)
        {
            if (ac == null) return null;
            MeshRenderer found = FindRendererUnder(ac.transform, targetName);
            if (found != null) return found;
            if (ac.cockpit != null && !ac.cockpit.transform.IsChildOf(ac.transform))
                found = FindRendererUnder(ac.cockpit.transform, targetName);
            return found;
        }

        private static MeshRenderer FindRendererUnder(Transform root, string targetName)
        {
            if (root == null) return null;
            var mrs = root.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < mrs.Length; i++)
            {
                var mr = mrs[i];
                if (mr != null && string.Equals(mr.gameObject.name, targetName, StringComparison.OrdinalIgnoreCase))
                    return mr;
            }
            return null;
        }

        private static bool PanesContains(IList panes, Renderer target)
        {
            if (panes == null || target == null || _fGlassRenderer == null) return false;
            for (int i = 0; i < panes.Count; i++)
            {
                var r = _fGlassRenderer.GetValue(panes[i]) as Renderer;
                if (r == target) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------------
        // Harmony Postfix Hooks
        // ---------------------------------------------------------------------
        private static void PostfixGlassShader(Material m, ref bool __result)
        {
            if (m == null) return;
            string n = m.name;
            if (string.IsNullOrEmpty(n)) return;
            if (n.StartsWith("Mat_J16_CanopyGlass", StringComparison.OrdinalIgnoreCase))
                __result = true;
            else if (n.StartsWith("Mat_J16_", StringComparison.OrdinalIgnoreCase))
                __result = false;
        }

        private static void PostfixWetSkinIsGlass(Material m, ref bool __result)
        {
            if (__result || m == null) return;
            if (IsJ16DryOrGlassMaterial(m))
                __result = true;
        }

        private static void PostfixFindGlass(object __instance)
        {
            try
            {
                if (__instance == null) return;
                var ac = _fRcAircraft.GetValue(__instance) as Aircraft;
                if (!J16Compat035Plugin.IsJ16(ac)) return;

                object pass = _fRcPass.GetValue(__instance);
                if (pass == null) return;
                var panes = _fPassPanes != null ? _fPassPanes.GetValue(pass) as IList : null;

                bool addedAny = false;

                // Ensure hinged bubble canopy (submesh [2]) is registered if still attached (not jettisoned)
                var canopyMr = FindRendererByName(ac, "J16_Canopy");
                if (canopyMr != null && !IsJ16CanopyJettisoned(canopyMr) && !PanesContains(panes, canopyMr))
                {
                    _mRcAddSingle.Invoke(__instance, new object[] { canopyMr, 0f });
                    addedAny = true;
                }

                // Ensure fixed forward windshield on J16_CockpitPod (submesh [3]) is ALWAYS registered!
                var podMr = FindRendererByName(ac, "J16_CockpitPod");
                if (podMr != null && !PanesContains(panes, podMr))
                {
                    _mRcAddSingle.Invoke(__instance, new object[] { podMr, 0f });
                    addedAny = true;
                }

                if (addedAny)
                {
                    // Discard any fallback synthetic dome now that real conforming 3D panes are bound
                    if (_fPassDome != null && panes != null && panes.Count > 0)
                    {
                        var dome = _fPassDome.GetValue(pass) as Mesh;
                        if (dome != null)
                        {
                            UnityEngine.Object.Destroy(dome);
                            _fPassDome.SetValue(pass, null);
                        }
                    }

                    _mPassFit?.Invoke(pass, null);
                    _mRcCanopyAxis0?.Invoke(__instance, null);

                    int id = ac.GetInstanceID();
                    if (_loggedAircraftIds.Add(id))
                    {
                        if (_loggedAircraftIds.Count > 64) _loggedAircraftIds.Clear();
                        string summary = FormatPaneList(panes);
                        J16Compat035Plugin.Log?.LogInfo($"[J16BetterWeather] Bound J-16 1st-person glass panes ({panes?.Count ?? 0}): {summary}");
                    }
                }
            }
            catch (Exception ex)
            {
                J16Compat035Plugin.Log?.LogWarning("[J16BetterWeather] PostfixFindGlass warning: " + ex.Message);
            }
        }

        private static string FormatPaneList(IList panes)
        {
            if (panes == null || panes.Count == 0 || _fGlassRenderer == null) return "none";
            var parts = new List<string>(panes.Count);
            for (int i = 0; i < panes.Count; i++)
            {
                var r = _fGlassRenderer.GetValue(panes[i]) as Renderer;
                var subs = _fGlassSubmeshes != null ? _fGlassSubmeshes.GetValue(panes[i]) as int[] : null;
                string subStr = subs != null ? string.Join("+", subs) : "?";
                parts.Add($"{(r != null ? r.gameObject.name : "null")} [sub {subStr}]");
            }
            return string.Join(", ", parts);
        }

        private static void PostfixIndoors(Aircraft a, ref HashSet<Renderer> __result)
        {
            try
            {
                if (a == null || __result == null || !J16Compat035Plugin.IsJ16(a)) return;

                CollectJ16Indoors(a.transform, __result);
                if (a.cockpit != null && !a.cockpit.transform.IsChildOf(a.transform))
                    CollectJ16Indoors(a.cockpit.transform, __result);

                // Keep front pilot & rear WSO flight suits/helmets dry inside the closed canopy
                if (a.pilots != null)
                {
                    for (int i = 0; i < a.pilots.Length; i++)
                    {
                        var p = a.pilots[i];
                        if (p == null || p.ejected) continue;
                        var prs = p.GetComponentsInChildren<Renderer>(true);
                        for (int k = 0; k < prs.Length; k++)
                        {
                            if (prs[k] != null) __result.Add(prs[k]);
                        }
                    }
                }
            }
            catch { }
        }

        private static void CollectJ16Indoors(Transform root, HashSet<Renderer> into)
        {
            if (root == null) return;
            var rs = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                if (r != null && IsJ16PureInteriorRenderer(r))
                    into.Add(r);
            }
        }

        private static void PostfixRainPassOn(object __0, ref bool __result)
        {
            try
            {
                if (__0 == null || _fGlassRenderer == null) return;
                var r = _fGlassRenderer.GetValue(__0) as Renderer;
                if (r == null) return;

                string n = r.gameObject.name;
                if (__result && string.Equals(n, "J16_Canopy", StringComparison.OrdinalIgnoreCase))
                {
                    // Drop the hinged bubble canopy immediately once explosive ejection detaches it!
                    if (IsJ16CanopyJettisoned(r))
                        __result = false;
                }
                else if (!__result && r.gameObject.activeInHierarchy && string.Equals(n, "J16_CockpitPod", StringComparison.OrdinalIgnoreCase))
                {
                    // Keep fixed forward windshield rain alive inside the detached armored cockpit survival cell!
                    Transform parent = r.transform.parent;
                    if (parent != null && string.Equals(parent.name, "cockpit", StringComparison.OrdinalIgnoreCase))
                    {
                        var up = parent.GetComponent<UnitPart>();
                        if (up != null && up.parentUnit is Aircraft pac && J16Compat035Plugin.IsJ16(pac))
                            __result = true;
                    }
                }
            }
            catch { }
        }

        private static void PostfixScreenGlassNamed(Renderer r, ref bool __result)
        {
            if (__result || r == null) return;
            if (IsJ16OuterCanopyRenderer(r))
                __result = true;
        }

        private static void PostfixScreenGlassBarred(Renderer r, ref bool __result)
        {
            if (__result || r == null) return;
            if (IsJ16BarredNonCanopyRenderer(r))
                __result = true;
        }
    }
}
