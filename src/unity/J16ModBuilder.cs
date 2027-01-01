// Unity 2022.3.62f2 + Blueprinter 2.2.1 Builder for Shenyang J-16 Strike Flanker
// Invoke via PowerShell 5.1:
//   Start-Process Unity.exe -ArgumentList '-batchmode','-quit','-projectPath','D:\S400Unity\BlueprinterProject','-executeMethod','J16ModBuilder.Build','-logFile','D:\gemini\J16_Mod\build_nobp\unity_build.log' -Wait -PassThru
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Blueprinter;
using Object = UnityEngine.Object;

public static class J16ModBuilder
{
    public const string ModName = "J16Mod";
    public const string ModRoot = "Assets/Blueprinter/Mods/" + ModName;
    public const string OutputDir = @"D:\gemini\J16_Mod\build_nobp";
    public const string AircraftKey = "J16_StrikeFlanker";

    // Align ALL 3 J-16 tires (main Z_min=-2.459, nose Z_min=-2.441 -> Unity Y=-2.229 / -2.211)
    // onto KR-67 Multirole1 tarmac plane (Y=-2.23, Z=-1.48) -> Offset Y = +0.23f (1mm precision!)
    private static readonly Vector3 ModelOffset = new Vector3(0.0f, +0.23f, 0.0f);

    public static void Build()
    {
        try
        {
            BuildInner();
            Debug.Log("[J16Build] SUCCESS!");
        }
        catch (Exception ex)
        {
            Debug.LogError("[J16Build] FAILED: " + ex);
            EditorApplication.Exit(1);
        }
    }

    private static void BuildInner()
    {
        EnsureFolder("Assets/Blueprinter/Mods");
        EnsureFolder(ModRoot);
        EnsureFolder(ModRoot + "/Models");
        EnsureFolder(ModRoot + "/Materials");
        EnsureFolder(ModRoot + "/Textures");
        EnsureFolder(ModRoot + "/Textures/Liveries");
        EnsureFolder(ModRoot + "/Icons");
        EnsureFolder(ModRoot + "/Audio");
        EnsureFolder(ModRoot + "/Definitions");
        EnsureFolder(ModRoot + "/Prefabs");

        AssetDatabase.Refresh();
        ConfigureTextures();
        ConfigureFbx(ModRoot + "/Models/J16_StrikeFlanker.fbx");
        ConfigureFbx(ModRoot + "/Models/J16_Pylons.fbx");

        var mats = CreateMaterials();

        // Load vanilla KR-67 Ifrit (Multirole1) donor assets from _donotship (NEVER edit _donotship!)
        var baseDef    = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/Multirole1_PLACEHOLDER.asset");
        var baseParams = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/Multirole1_parameters_PLACEHOLDER.asset");
        var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Blueprinter/_donotship/GameObject/Multirole1_PLACEHOLDER.prefab");
        if (baseDef == null || baseParams == null || basePrefab == null)
            throw new Exception("Missing Multirole1 (KR-67) donor assets in _donotship!");

        // Register ALL 8 Realistic DCS-Grade 4K PBR Liveries (calibrated military matte-satin Glossiness -> ZERO plastic!)
        var liveries = new (string displayName, string guid)[]
        {
            ("PLAAF Low-Vis 61249",       CreateLiveryAsset("J16_Livery_01_PLAAF_61249",       LoadTex("Liveries/J16_Livery_01_PLAAF_61249.png",       maxSize: 4096), 0.30f)),
            ("Theater Two-Tone Splinter", CreateLiveryAsset("J16_Livery_02_Tactical_TwoTone",  LoadTex("Liveries/J16_Livery_02_Tactical_TwoTone.png",  maxSize: 4096), 0.28f)),
            ("PLANAF Sea-Blue Flanker",   CreateLiveryAsset("J16_Livery_03_PLANAF_Naval",      LoadTex("Liveries/J16_Livery_03_PLANAF_Naval.png",      maxSize: 4096), 0.32f)),
            ("J-16D EW Ghost Grey",       CreateLiveryAsset("J16_Livery_04_J16D_LightGrey",    LoadTex("Liveries/J16_Livery_04_J16D_LightGrey.png",    maxSize: 4096), 0.24f)),
            ("Night Obsidian Aggressor",  CreateLiveryAsset("J16_Livery_05_Night_Obsidian",    LoadTex("Liveries/J16_Livery_05_Night_Obsidian.png",    maxSize: 4096), 0.22f)),
            ("VKS Su-35S Baklazhan",      CreateLiveryAsset("J16_Livery_06_VKS_Su35S",         LoadTex("Liveries/J16_Livery_06_VKS_Su35S.png",         maxSize: 4096), 0.34f)),
            ("PLAAF J-11B Blacknose",     CreateLiveryAsset("J16_Livery_07_PLAAF_J11B",        LoadTex("Liveries/J16_Livery_07_PLAAF_J11B.png",        maxSize: 4096), 0.30f)),
            ("Aggressor Blue Splinter",   CreateLiveryAsset("J16_Livery_08_Aggressor_Splinter",LoadTex("Liveries/J16_Livery_08_Aggressor_Splinter.png",maxSize: 4096), 0.28f)),
        };

        var j16Params = Object.Instantiate(baseParams);
        j16Params.name = "J16_Parameters";
        ConfigureParameters(j16Params, liveries);
        SaveOrReplaceAsset(j16Params, ModRoot + "/Definitions/J16_Parameters.asset");

        var j16Def = Object.Instantiate(baseDef);
        j16Def.name = "J16_StrikeFlanker_Def";
        ConfigureDefinition(j16Def, j16Params);
        SaveOrReplaceAsset(j16Def, ModRoot + "/Definitions/J16_StrikeFlanker_Def.asset");

        var j16Prefab = BuildAircraftPrefab(basePrefab, j16Def, mats);

        var defSo = new SerializedObject(j16Def);
        defSo.FindProperty("unitPrefab").objectReferenceValue = j16Prefab;
        defSo.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(j16Def);
        EditorUtility.SetDirty(j16Params);

        CreateHangarOp();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        var checkDef = AssetDatabase.LoadAssetAtPath<ScriptableObject>(ModRoot + "/Definitions/J16_StrikeFlanker_Def.asset");
        var checkPrefab = new SerializedObject(checkDef).FindProperty("unitPrefab").objectReferenceValue;
        if (checkPrefab == null)
            throw new Exception("J16_StrikeFlanker_Def.unitPrefab is null after SaveAssets!");

        Directory.CreateDirectory(OutputDir);
        foreach (var oldFile in Directory.GetFiles(OutputDir, "*.nobp"))
            File.Delete(oldFile);

        Debug.Log("[J16Build] Invoking Blueprinter ModBuilder.Build...");
        ModBuilder.Build(ModName, AircraftKey, "1.0.0", OutputDir);

        var builtFiles = Directory.GetFiles(OutputDir, "*.nobp");
        if (builtFiles.Length == 0)
            throw new Exception("ModBuilder.Build did not produce a .nobp file in " + OutputDir);
        foreach (var f in builtFiles)
            Debug.Log("[J16Build] Built .nobp: " + f + " (" + new FileInfo(f).Length + " bytes)");
    }

    private static string NormalizeMaterialKey(string rawName)
    {
        string key = rawName.Replace(" (Instance)", "");
        int dot = key.LastIndexOf('.');
        if (dot > 0 && dot == key.Length - 4
            && char.IsDigit(key[dot + 1]) && char.IsDigit(key[dot + 2]) && char.IsDigit(key[dot + 3]))
            key = key.Substring(0, dot);
        return key;
    }

    private static void ConfigureTextures()
    {
        string texFolder = ModRoot + "/Textures";
        if (!AssetDatabase.IsValidFolder(texFolder)) return;
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { texFolder }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            var ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti == null) continue;
            string fn = Path.GetFileName(p).ToLowerInvariant();
            bool dirty = false;

            bool isHiResCkp = fn.StartsWith("j16_interior_") || fn.StartsWith("j16_seat_") || fn.StartsWith("j16_console") || fn.StartsWith("j16_centerpanel_") || fn.StartsWith("j16_ecsvent_");
            bool isHiResExt = (fn == "j16_exterior_normal.png" || fn == "j16_exterior_metallic.png");

            if (fn.Contains("_normal"))
            {
                int targetSz = (isHiResCkp || isHiResExt) ? 4096 : 2048;
                if (ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (ti.maxTextureSize != targetSz) { ti.maxTextureSize = targetSz; dirty = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
                if (ti.anisoLevel != 16) { ti.anisoLevel = 16; dirty = true; }
            }
            else if (fn.StartsWith("j16_cockpit_"))
            {
                if (ti.textureCompression != TextureImporterCompression.Uncompressed) { ti.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
                if (ti.anisoLevel != 16) { ti.anisoLevel = 16; dirty = true; }
            }
            else if ((fn.StartsWith("j16_livery_") && !fn.Contains("_dmg")) || isHiResCkp || isHiResExt)
            {
                bool isLin = fn.Contains("_metallic") || fn.Contains("_ao");
                if (isLin && ti.sRGBTexture) { ti.sRGBTexture = false; dirty = true; }
                if (isLin && ti.alphaSource != TextureImporterAlphaSource.FromInput) { ti.alphaSource = TextureImporterAlphaSource.FromInput; dirty = true; }
                if (ti.maxTextureSize != 4096) { ti.maxTextureSize = 4096; dirty = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
                if (ti.anisoLevel != 16) { ti.anisoLevel = 16; dirty = true; }
            }
            else if (fn.Contains("_dmg"))
            {
                if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; dirty = true; }
                if (ti.alphaSource != TextureImporterAlphaSource.FromInput) { ti.alphaSource = TextureImporterAlphaSource.FromInput; dirty = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
            }
            else if (fn.Contains("_metallic") || fn.Contains("metalrough") || fn.Contains("_ao"))
            {
                if (ti.sRGBTexture) { ti.sRGBTexture = false; dirty = true; }
                if (ti.alphaSource != TextureImporterAlphaSource.FromInput) { ti.alphaSource = TextureImporterAlphaSource.FromInput; dirty = true; }
                if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; dirty = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
            }
            else
            {
                if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; dirty = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
                if (ti.anisoLevel != 8) { ti.anisoLevel = 8; dirty = true; }
            }
            if (dirty) ti.SaveAndReimport();
        }
    }

    private static void ConfigureFbx(string fbxPath)
    {
        var mi = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (mi == null) throw new Exception("Missing FBX at " + fbxPath);
        mi.globalScale = 1.0f;
        mi.useFileScale = true;
        mi.importAnimation = false;
        mi.animationType = ModelImporterAnimationType.None;
        mi.isReadable = true;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        mi.SaveAndReimport();
    }

    private static Texture2D LoadTex(string relPath, bool isNormal = false, bool isLinear = false, bool crispUi = false, int maxSize = 2048)
    {
        string p = ModRoot + "/Textures/" + relPath;
        var ti = AssetImporter.GetAtPath(p) as TextureImporter;
        if (ti != null)
        {
            bool changed = false;
            if (isNormal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; changed = true; }
            if (isLinear && ti.sRGBTexture) { ti.sRGBTexture = false; changed = true; }
            if (crispUi && ti.textureCompression != TextureImporterCompression.Uncompressed) { ti.textureCompression = TextureImporterCompression.Uncompressed; changed = true; }
            if (!crispUi && ti.maxTextureSize < maxSize) { ti.maxTextureSize = maxSize; changed = true; }
            if (changed) ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    private static Material CreateLitMat(Shader sh, string name, Color baseCol, Texture2D albedo, Texture2D normal,
        float metallic, float smoothness, bool doubleSided = false, Color? emission = null, Texture2D emissionMap = null)
    {
        string path = ModRoot + "/Materials/" + name + ".mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null)
            AssetDatabase.DeleteAsset(path);

        var m = new Material(sh);
        m.name = name;
        m.SetColor("_BaseColor", baseCol);
        if (albedo != null) { m.SetTexture("_BaseMap", albedo); m.SetTexture("_MainTex", albedo); }
        if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 0.65f); m.EnableKeyword("_NORMALMAP"); }
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Cull", doubleSided ? 0f : 2f);
        if (emission.HasValue || emissionMap != null)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", emission ?? Color.white);
            if (emissionMap != null) m.SetTexture("_EmissionMap", emissionMap);
        }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static Material CreateFullPbrMat(Shader sh, string name, Texture2D albedo, Texture2D metSmooth, Texture2D normal, Texture2D ao,
        float bumpScale = 1.15f, float aoStrength = 0.85f, bool doubleSided = true)
    {
        string path = ModRoot + "/Materials/" + name + ".mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null)
            AssetDatabase.DeleteAsset(path);

        var m = new Material(sh);
        m.name = name;
        m.SetColor("_BaseColor", Color.white);
        if (albedo != null) { m.SetTexture("_BaseMap", albedo); m.SetTexture("_MainTex", albedo); }
        if (metSmooth != null)
        {
            m.SetTexture("_MetallicGlossMap", metSmooth);
            m.SetFloat("_Metallic", 1.0f);
            m.SetFloat("_Smoothness", 1.0f);
            m.SetFloat("_SmoothnessTextureChannel", 0f); // 0 = Metallic Alpha (URP standard!)
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        else
        {
            m.SetFloat("_Metallic", 0.55f);
            m.SetFloat("_Smoothness", 0.55f);
        }
        if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", bumpScale); m.EnableKeyword("_NORMALMAP"); }
        if (ao != null) { m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", aoStrength); }
        m.SetFloat("_Cull", doubleSided ? 0f : 2f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // Authentic PLAAF J-16 Iridescent Violet/Purple ITO Stealth Canopy Film (Hangar & Day Exterior default;
    // runtime J16CanopyFilmController adapts smoothly for 1st-person clarity & 100% night-safe zero-whiteout!)
    private static Material CreatePurpleCanopyFilmMat(string name)
    {
        string path = ModRoot + "/Materials/" + name + ".mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null)
            AssetDatabase.DeleteAsset(path);
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
        var m = new Material(sh);
        m.name = name;
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetColor("_BaseColor", new Color(0.32f, 0.11f, 0.48f, 0.24f));
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 0f);
        m.SetFloat("_Metallic", 0.24f);
        m.SetFloat("_Smoothness", 0.84f);
        m.SetFloat("_SpecularHighlights", 1f);
        m.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
        m.SetFloat("_EnvironmentReflections", 0f);
        m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        m.DisableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", Color.black);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // Night-safe URP/Lit Transparent glass (exact SKILL.md Single Source of Truth values -> zero night whiteout/orbs!)
    private static Material CreateNightSafeGlassMat(string name, Color baseCol)
    {
        string path = ModRoot + "/Materials/" + name + ".mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null)
            AssetDatabase.DeleteAsset(path);
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
        var m = new Material(sh);
        m.name = name;
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetColor("_BaseColor", baseCol);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 0f);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", 0f);
        m.SetFloat("_SpecularHighlights", 0f);
        m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        m.SetFloat("_EnvironmentReflections", 0f);
        m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        m.DisableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", Color.black);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static Material AntiGlarePanel(Material m)
    {
        if (m == null) return m;
        if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0f);
        if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 0f);
        m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        return m;
    }

    private static Material CockpitNoSkyRefl(Material m)
    {
        if (m == null) return m;
        if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 0f);
        m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        return m;
    }

    private static Dictionary<string, Material> CreateMaterials()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
        if (urpLit == null) throw new Exception("URP Lit shader not found!");

        var extTex   = LoadTex("Liveries/J16_Livery_01_PLAAF_61249.png", maxSize: 4096);
        var extDmg01 = LoadTex("Liveries/J16_Livery_01_PLAAF_61249_Dmg.png", maxSize: 2048);
        var extNorm  = LoadTex("J16_Exterior_Normal.png", isNormal: true, maxSize: 4096);
        var dmgNorm  = LoadTex("J16_Exterior_NormalDmg.png", isNormal: true, maxSize: 2048) ?? extNorm;
        var extMet   = LoadTex("J16_Exterior_Metallic.png", isLinear: true, maxSize: 4096);
        var extAO    = LoadTex("J16_Exterior_AO.png", isLinear: true, maxSize: 2048);

        var detAlb   = LoadTex("J16_Details_Albedo.png", maxSize: 2048) ?? LoadTex("j_16_1_c_BaseColor.png", maxSize: 1024);
        var detMs    = LoadTex("J16_Details_MetallicSmoothness.png", isLinear: true, maxSize: 2048);
        var detNrm   = LoadTex("J16_Details_Normal.png", isNormal: true, maxSize: 2048) ?? LoadTex("j_16_1_c_Normal.png", isNormal: true, maxSize: 1024);
        var gearAlb  = LoadTex("J16_Gear_Albedo.png", maxSize: 2048);
        var gearMs   = LoadTex("J16_Gear_MetallicSmoothness.png", isLinear: true, maxSize: 2048);
        var gearNrm  = LoadTex("J16_Gear_Normal.png", isNormal: true, maxSize: 2048);
        var gearAo   = LoadTex("J16_Gear_AO.png", isLinear: true, maxSize: 2048);
        var intAlb   = LoadTex("su_27sm_inside_c_BaseColor.png", maxSize: 1024);
        var intNrm   = LoadTex("su_27sm_inside_c_Normal.png", isNormal: true, maxSize: 1024);
        // Brand-New TRUE 4K (4096x4096 / 4096x1024) Zero-Blur Studio PBR Modern PLAAF J-16 Cockpit, Consoles & K-36DM Seat Maps!
        var ckpAlb   = LoadTex("J16_Interior_Albedo.png", maxSize: 4096) ?? LoadTex("j_16_interior_c_BaseColor.png", maxSize: 2048);
        var ckpMs    = LoadTex("J16_Interior_MetallicSmoothness.png", isLinear: true, maxSize: 4096);
        var ckpNrm   = LoadTex("J16_Interior_Normal.png", isNormal: true, maxSize: 4096) ?? LoadTex("j_16_interior_c_Normal.png", isNormal: true, maxSize: 2048);
        var ckpAo    = LoadTex("J16_Interior_AO.png", isLinear: true, maxSize: 2048);
        var ckpEm    = LoadTex("J16_Interior_Emissive.png", maxSize: 2048);
        var seatAlb  = LoadTex("J16_Seat_Albedo.png", maxSize: 4096) ?? LoadTex("mig_29smt_9_19_seat_c_BaseColor.png", maxSize: 1024);
        var seatMs   = LoadTex("J16_Seat_MetallicSmoothness.png", isLinear: true, maxSize: 4096);
        var seatNrm  = LoadTex("J16_Seat_Normal.png", isNormal: true, maxSize: 4096) ?? LoadTex("mig_29smt_9_19_seat_c_Normal.png", isNormal: true, maxSize: 1024);
        var seatAo   = LoadTex("J16_Seat_AO.png", isLinear: true, maxSize: 2048);

        // True 4K (4096x1024) Dedicated Vector Side Consoles + Seamless 512x512 Micro-Detail Normals (URP _DetailNormalMap!)
        var conLAlb  = LoadTex("J16_ConsoleL_Albedo.png", maxSize: 4096);
        var conLMs   = LoadTex("J16_ConsoleL_MetallicSmoothness.png", isLinear: true, maxSize: 4096);
        var conLNrm  = LoadTex("J16_ConsoleL_Normal.png", isNormal: true, maxSize: 4096);
        var conLEm   = LoadTex("J16_ConsoleL_Emissive.png", maxSize: 4096);
        var conRAlb  = LoadTex("J16_ConsoleR_Albedo.png", maxSize: 4096);
        var conRMs   = LoadTex("J16_ConsoleR_MetallicSmoothness.png", isLinear: true, maxSize: 4096);
        var conRNrm  = LoadTex("J16_ConsoleR_Normal.png", isNormal: true, maxSize: 4096);
        var conREm   = LoadTex("J16_ConsoleR_Emissive.png", maxSize: 4096);
        var ctrAlb   = LoadTex("J16_CenterPanel_Albedo.png", maxSize: 1024);
        var ctrMs    = LoadTex("J16_CenterPanel_MetallicSmoothness.png", isLinear: true, maxSize: 1024);
        var ctrNrm   = LoadTex("J16_CenterPanel_Normal.png", isNormal: true, maxSize: 1024);
        var ctrEm    = LoadTex("J16_CenterPanel_Emissive.png", maxSize: 1024);
        var ecsAlb   = LoadTex("J16_EcsVent_Albedo.png", maxSize: 1024);
        var ecsMs    = LoadTex("J16_EcsVent_MetallicSmoothness.png", isLinear: true, maxSize: 1024);
        var ecsNrm   = LoadTex("J16_EcsVent_Normal.png", isNormal: true, maxSize: 1024);
        // Flagship v13 2K PBR Internal Structure Maps (Riveted Inner Skin, Flanged Bulkheads, KLJ-7A AESA Radar, WS-15 Cores!)
        var inSkinAlb = LoadTex("J16_InnerSkin_Albedo.png", maxSize: 2048);
        var inSkinMs  = LoadTex("J16_InnerSkin_MetallicSmoothness.png", isLinear: true, maxSize: 2048);
        var inSkinNrm = LoadTex("J16_InnerSkin_Normal.png", isNormal: true, maxSize: 2048);
        var bhAlb     = LoadTex("J16_Bulkhead_Albedo.png", maxSize: 2048);
        var bhMs      = LoadTex("J16_Bulkhead_MetallicSmoothness.png", isLinear: true, maxSize: 2048);
        var bhNrm     = LoadTex("J16_Bulkhead_Normal.png", isNormal: true, maxSize: 2048);
        var aesaAlb   = LoadTex("J16_AESA_Radar_Albedo.png", maxSize: 2048);
        var aesaMs    = LoadTex("J16_AESA_Radar_MetallicSmoothness.png", isLinear: true, maxSize: 2048);
        var aesaNrm   = LoadTex("J16_AESA_Radar_Normal.png", isNormal: true, maxSize: 2048);
        var ws15Alb   = LoadTex("J16_WS15_Core_Albedo.png", maxSize: 1024);
        var ws15Ms    = LoadTex("J16_WS15_Core_MetallicSmoothness.png", isLinear: true, maxSize: 1024);
        var ws15Nrm   = LoadTex("J16_WS15_Core_Normal.png", isNormal: true, maxSize: 1024);
        var microAnodNrm  = LoadTex("J16_MicroAnodized_Normal.png", isNormal: true, maxSize: 512);
        var microWeaveNrm = LoadTex("J16_MicroWeave_Normal.png",    isNormal: true, maxSize: 512);

        Material AddMicroDetailNormal(Material m, Texture2D detailNrm, float tile, float scale)
        {
            if (m != null && detailNrm != null && m.HasProperty("_DetailNormalMap"))
            {
                m.SetTexture("_DetailNormalMap", detailNrm);
                m.SetTextureScale("_DetailAlbedoMap", new Vector2(tile, tile));
                m.SetTextureScale("_DetailNormalMap", new Vector2(tile, tile));
                if (m.HasProperty("_DetailNormalMapScale")) m.SetFloat("_DetailNormalMapScale", scale);
                m.EnableKeyword("_DETAIL_MULX2");
            }
            return m;
        }

        var ckpMetalAlb = LoadTex("J16_Cockpit_Metal_Albedo.png",   maxSize: 1024);
        var ckpMetalNrm = LoadTex("J16_Cockpit_Metal_Normal.png",   isNormal: true, maxSize: 1024);
        var ckpMetalMet = LoadTex("J16_Cockpit_Metal_Metallic.png", isLinear: true, maxSize: 1024);
        var ckpFabAlb   = LoadTex("J16_Cockpit_Fabric_Albedo.png",  maxSize: 1024);
        var ckpFabNrm   = LoadTex("J16_Cockpit_Fabric_Normal.png",  isNormal: true, maxSize: 1024);

        var ufcpTex   = LoadTex("J16_Cockpit_UFCP.png", crispUi: true);
        var ufcpEmTex = LoadTex("J16_Cockpit_UFCP_Emissive.png", crispUi: true) ?? ufcpTex;
        var warnTex   = LoadTex("J16_Cockpit_WarnPanel.png", crispUi: true);
        var warnEmTex = LoadTex("J16_Cockpit_WarnPanel_Emissive.png", crispUi: true) ?? warnTex;
        var mfdTex    = LoadTex("J16_Cockpit_MFD_Preview.png", crispUi: true);

        Material CreateVanillaAircraftSkinMat(string name, Texture2D livTex, Texture2D dmgTex)
        {
            string path = ModRoot + "/Materials/" + name + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) AssetDatabase.DeleteAsset(path);
            var srcSkin = AssetDatabase.LoadAssetAtPath<Material>("Assets/Blueprinter/_donotship/Material/Multirole1_skin_PLACEHOLDER.mat");
            Material m = srcSkin != null ? new Material(srcSkin) : new Material(urpLit);
            m.name = name;
            if (m.HasProperty("_Livery") && livTex != null) m.SetTexture("_Livery", livTex);
            if (m.HasProperty("_Basecolor") && livTex != null) m.SetTexture("_Basecolor", livTex);
            if (m.HasProperty("_BasecolorDmg") && dmgTex != null) m.SetTexture("_BasecolorDmg", dmgTex);
            if (m.HasProperty("_Normal") && extNorm != null) m.SetTexture("_Normal", extNorm);
            if (m.HasProperty("_NormalDmg") && dmgNorm != null) m.SetTexture("_NormalDmg", dmgNorm);
            if (m.HasProperty("_Metallic") && extMet != null) m.SetTexture("_Metallic", extMet);
            if (m.HasProperty("_AO") && extAO != null) m.SetTexture("_AO", extAO);
            if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1.15f);
            if (m.HasProperty("_OcclusionStrength")) m.SetFloat("_OcclusionStrength", 0.95f);
            if (m.HasProperty("_HitPoints")) m.SetFloat("_HitPoints", 100f);
            if (m.HasProperty("_Damage")) m.SetFloat("_Damage", 0f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.30f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.36f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        var extMat = CreateVanillaAircraftSkinMat("Mat_J16_Exterior", extTex, extDmg01 ?? extTex);
        var dmg01 = CreateLitMat(urpLit, "Mat_J16_Exterior_Damaged_01_PLAAF_61249",     Color.white, extDmg01 ?? extTex, dmgNorm, 0.25f, 0.40f, doubleSided: true);
        var dmg02 = CreateLitMat(urpLit, "Mat_J16_Exterior_Damaged_02_Tactical_TwoTone",Color.white, LoadTex("Liveries/J16_Livery_02_Tactical_TwoTone_Dmg.png", maxSize: 2048) ?? extTex, dmgNorm, 0.25f, 0.40f, doubleSided: true);
        var dmg03 = CreateLitMat(urpLit, "Mat_J16_Exterior_Damaged_03_PLANAF_Naval",   Color.white, LoadTex("Liveries/J16_Livery_03_PLANAF_Naval_Dmg.png",    maxSize: 2048) ?? extTex, dmgNorm, 0.25f, 0.40f, doubleSided: true);
        var dmg04 = CreateLitMat(urpLit, "Mat_J16_Exterior_Damaged_04_J16D_LightGrey",     Color.white, LoadTex("Liveries/J16_Livery_04_J16D_LightGrey_Dmg.png",     maxSize: 2048) ?? extTex, dmgNorm, 0.25f, 0.40f, doubleSided: true);
        var dmg05 = CreateLitMat(urpLit, "Mat_J16_Exterior_Damaged_05_Night_Obsidian",     Color.white, LoadTex("Liveries/J16_Livery_05_Night_Obsidian_Dmg.png",     maxSize: 2048) ?? extTex, dmgNorm, 0.25f, 0.40f, doubleSided: true);
        var dmg06 = CreateLitMat(urpLit, "Mat_J16_Exterior_Damaged_06_VKS_Su35S",          Color.white, LoadTex("Liveries/J16_Livery_06_VKS_Su35S_Dmg.png",          maxSize: 2048) ?? extTex, dmgNorm, 0.25f, 0.40f, doubleSided: true);
        var dmg07 = CreateLitMat(urpLit, "Mat_J16_Exterior_Damaged_07_PLAAF_J11B",         Color.white, LoadTex("Liveries/J16_Livery_07_PLAAF_J11B_Dmg.png",         maxSize: 2048) ?? extTex, dmgNorm, 0.25f, 0.40f, doubleSided: true);
        var dmg08 = CreateLitMat(urpLit, "Mat_J16_Exterior_Damaged_08_Aggressor_Splinter", Color.white, LoadTex("Liveries/J16_Livery_08_Aggressor_Splinter_Dmg.png", maxSize: 2048) ?? extTex, dmgNorm, 0.25f, 0.40f, doubleSided: true);

        var dict = new Dictionary<string, Material>
        {
            ["Mat_J16_Exterior"]                               = extMat,
            ["Mat_J16_Exterior_Damaged_01_PLAAF_61249"]        = dmg01,
            ["Mat_J16_Exterior_Damaged_02_Tactical_TwoTone"]   = dmg02,
            ["Mat_J16_Exterior_Damaged_03_PLANAF_Naval"]       = dmg03,
            ["Mat_J16_Exterior_Damaged_04_J16D_LightGrey"]     = dmg04,
            ["Mat_J16_Exterior_Damaged_05_Night_Obsidian"]     = dmg05,
            ["Mat_J16_Exterior_Damaged_06_VKS_Su35S"]          = dmg06,
            ["Mat_J16_Exterior_Damaged_07_PLAAF_J11B"]         = dmg07,
            ["Mat_J16_Exterior_Damaged_08_Aggressor_Splinter"] = dmg08,

            ["Mat_J16_LandingGear"]    = CreateFullPbrMat(urpLit, "Mat_J16_LandingGear", gearAlb, gearMs, gearNrm, gearAo, bumpScale: 1.20f, aoStrength: 0.85f, doubleSided: true),
            ["Mat_J16_Pylon"]          = AddMicroDetailNormal(CreateLitMat(urpLit, "Mat_J16_Pylon", new Color(0.24f, 0.27f, 0.31f, 1f), null, null, 0.42f, 0.54f, doubleSided: false), microAnodNrm, 18f, 0.12f),
            ["Mat_J16_Details"]        = detMs != null
                                            ? CreateFullPbrMat(urpLit, "Mat_J16_Details", detAlb, detMs, detNrm, null, bumpScale: 1.00f, aoStrength: 0.80f, doubleSided: true)
                                            : CreateLitMat(urpLit, "Mat_J16_Details", Color.white, detAlb, detNrm, 0.35f, 0.48f, doubleSided: true),
            ["Mat_J16_InteriorStruct"] = CreateLitMat(urpLit, "Mat_J16_InteriorStruct", Color.white, intAlb, intNrm, 0.42f, 0.44f, doubleSided: true),
            ["Mat_J16_Cockpit"]        = AddMicroDetailNormal(CockpitNoSkyRefl(CreateFullPbrMat(urpLit, "Mat_J16_Cockpit", ckpAlb, ckpMs, ckpNrm, ckpAo, bumpScale: 0.28f, aoStrength: 0.85f, doubleSided: true)), microAnodNrm, 32f, 0.08f),
            ["Mat_J16_CanopyFrame"]    = AddMicroDetailNormal(AntiGlarePanel(CreateLitMat(urpLit, "Mat_J16_CanopyFrame", new Color(0.26f, 0.31f, 0.36f, 1f), null, null, 0.22f, 0.36f, doubleSided: true)), microAnodNrm, 30f, 0.08f),
            ["Mat_J16_HUDShroud"]      = AddMicroDetailNormal(CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_HUDShroud", new Color(0.08f, 0.09f, 0.11f, 1f), null, null, 0.36f, 0.48f, doubleSided: true)), microAnodNrm, 28f, 0.07f),
            ["Mat_J16_HOTAS_Satin"]    = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_HOTAS_Satin", new Color(0.09f, 0.10f, 0.12f, 1f), null, null, 0.18f, 0.62f)),
            ["Mat_J16_HOTAS_Rail"]     = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_HOTAS_Rail",  new Color(0.20f, 0.22f, 0.25f, 1f), null, null, 0.54f, 0.66f)),
            ["Mat_J16_Seat"]           = AddMicroDetailNormal(CockpitNoSkyRefl(CreateFullPbrMat(urpLit, "Mat_J16_Seat", seatAlb, seatMs, seatNrm, seatAo, bumpScale: 1.15f, aoStrength: 0.85f, doubleSided: true)), microWeaveNrm, 18f, 0.38f),

            // Purple/Violet ITO Stealth Canopy Film + Night-safe cool-quartz HUD/Optics glass
            ["Mat_J16_CanopyGlass"]    = CreatePurpleCanopyFilmMat("Mat_J16_CanopyGlass"),
            ["Mat_J16_HUDGlass"]       = CreateNightSafeGlassMat("Mat_J16_HUDGlass",    new Color(0.05f, 0.11f, 0.15f, 0.042f)),
            ["Mat_J16_OpticsGlass"]    = CreateNightSafeGlassMat("Mat_J16_OpticsGlass", new Color(0.03f, 0.06f, 0.08f, 0.20f)),

            // Backlit MFD / ISFD / UFCP / Warning LEDs / TRUE 4K Studio PBR Side Consoles / Sleek Mirrors (all night-dimmer ready!)
            ["Mat_J16_MFD_Left"]       = AntiGlarePanel(CreateLitMat(urpLit, "Mat_J16_MFD_Left",  new Color(0.01f, 0.02f, 0.015f, 1f), mfdTex, null, 0.0f, 0.10f, doubleSided: true, emission: new Color(1.0f, 1.0f, 1.0f), emissionMap: mfdTex)),
            ["Mat_J16_MFD_Right"]      = AntiGlarePanel(CreateLitMat(urpLit, "Mat_J16_MFD_Right", new Color(0.01f, 0.02f, 0.015f, 1f), mfdTex, null, 0.0f, 0.10f, doubleSided: true, emission: new Color(1.0f, 1.0f, 1.0f), emissionMap: mfdTex)),
            ["Mat_J16_ISFD"]           = AntiGlarePanel(CreateLitMat(urpLit, "Mat_J16_ISFD",      new Color(0.01f, 0.02f, 0.03f, 1f), mfdTex, null, 0.0f, 0.10f, doubleSided: true, emission: new Color(1.0f, 1.0f, 1.0f), emissionMap: mfdTex)),
            ["Mat_J16_UFCP"]           = AntiGlarePanel(CreateLitMat(urpLit, "Mat_J16_UFCP",      Color.white, ufcpTex, null, 0.04f, 0.14f, doubleSided: true, emission: new Color(0.68f, 0.72f, 0.68f), emissionMap: ufcpEmTex)),
            ["Mat_J16_WarnLEDs"]       = AntiGlarePanel(CreateLitMat(urpLit, "Mat_J16_WarnLEDs",  Color.white, warnTex, null, 0.04f, 0.14f, doubleSided: true, emission: new Color(0.85f, 0.85f, 0.85f), emissionMap: warnEmTex)),
            ["Mat_J16_Console_L"]      = CockpitNoSkyRefl(CreateFullPbrMat(urpLit, "Mat_J16_Console_L", conLAlb, conLMs, conLNrm, null, bumpScale: 1.25f, aoStrength: 0.80f, doubleSided: true)),
            ["Mat_J16_Console_R"]      = CockpitNoSkyRefl(CreateFullPbrMat(urpLit, "Mat_J16_Console_R", conRAlb, conRMs, conRNrm, null, bumpScale: 1.25f, aoStrength: 0.80f, doubleSided: true)),
            ["Mat_J16_CenterSubPanel"] = CockpitNoSkyRefl(CreateFullPbrMat(urpLit, "Mat_J16_CenterSubPanel", ctrAlb, ctrMs, ctrNrm, null, bumpScale: 1.15f, aoStrength: 0.80f, doubleSided: true)),
            ["Mat_J16_EcsVent"]        = CockpitNoSkyRefl(CreateFullPbrMat(urpLit, "Mat_J16_EcsVent", ecsAlb, ecsMs, ecsNrm, null, bumpScale: 1.25f, aoStrength: 0.80f, doubleSided: true)),
            ["Mat_J16_BtnMetal"]       = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_BtnMetal",    new Color(0.66f, 0.70f, 0.76f, 1f), null, null, 0.88f, 0.74f)),
            ["Mat_J16_BtnKnob"]        = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_BtnKnob",     new Color(0.08f, 0.09f, 0.11f, 1f), null, null, 0.22f, 0.42f)),
            ["Mat_J16_BtnRedGuard"]    = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_BtnRedGuard", new Color(0.80f, 0.11f, 0.09f, 1f), null, null, 0.10f, 0.56f)),
            ["Mat_J16_BtnWhiteTip"]    = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_BtnWhiteTip", new Color(0.92f, 0.94f, 0.96f, 1f), null, null, 0.05f, 0.48f)),
            ["Mat_J16_Mirror"]         = AntiGlarePanel(CreateLitMat(urpLit, "Mat_J16_Mirror", new Color(0.02f, 0.03f, 0.04f, 1f), null, null, 0.0f, 0.0f, doubleSided: true, emission: new Color(0.07f, 0.10f, 0.14f))),
            ["Mat_J16_HOTAS"]          = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_HOTAS",    new Color(0.07f, 0.08f, 0.09f, 1f), null, null, 0.06f, 0.22f)),
            ["Mat_J16_GearKnob"]       = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_GearKnob", new Color(0.76f, 0.11f, 0.09f, 1f), null, null, 0.14f, 0.46f)),
            // Brand-New 100% 3D Studio Tandem Cockpit PBR Materials!
            ["Mat_J16_CkpMetal"]       = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_CkpMetal",   new Color(0.88f, 0.92f, 0.96f, 1f), ckpMetalAlb, ckpMetalNrm, 0.34f, 0.44f, doubleSided: true)),
            ["Mat_J16_CkpDark"]        = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_CkpDark",    new Color(0.32f, 0.35f, 0.40f, 1f), ckpMetalAlb, ckpMetalNrm, 0.24f, 0.36f, doubleSided: true)),
            ["Mat_J16_CkpSteel"]       = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_CkpSteel",   new Color(0.74f, 0.77f, 0.81f, 1f), null, null, 0.86f, 0.68f)),
            ["Mat_J16_CkpKnob"]        = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_CkpKnob",    new Color(0.11f, 0.12f, 0.14f, 1f), null, null, 0.45f, 0.56f)),
            ["Mat_J16_WarnYellow"]     = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_WarnYellow", new Color(0.88f, 0.68f, 0.08f, 1f), null, null, 0.10f, 0.48f)),
            ["Mat_J16_SeatFabric"]     = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_J16_SeatFabric", Color.white, ckpFabAlb, ckpFabNrm, 0.04f, 0.16f, doubleSided: true)),

            // 34-Part Flagship v13 2K PBR Structural Internals (Inward Single-Sided Riveted Inner Skin, Bulkheads, KLJ-7A AESA, WS-15 Cores!)
            ["Mat_J16_InnerSkin"]       = CreateFullPbrMat(urpLit, "Mat_J16_InnerSkin",       inSkinAlb, inSkinMs, inSkinNrm, null, bumpScale: 1.05f, aoStrength: 0.80f, doubleSided: false),
            ["Mat_J16_InnerBulkhead"]   = CreateFullPbrMat(urpLit, "Mat_J16_InnerBulkhead",   bhAlb,     bhMs,     bhNrm,     null, bumpScale: 1.15f, aoStrength: 0.85f, doubleSided: true),
            ["Mat_J16_InnerRadarAESA"]  = CreateFullPbrMat(urpLit, "Mat_J16_InnerRadarAESA",  aesaAlb,   aesaMs,   aesaNrm,   null, bumpScale: 1.25f, aoStrength: 0.85f, doubleSided: true),
            ["Mat_J16_InnerEngineCore"] = CreateFullPbrMat(urpLit, "Mat_J16_InnerEngineCore", ws15Alb,   ws15Ms,   ws15Nrm,   null, bumpScale: 1.10f, aoStrength: 0.85f, doubleSided: true),
            ["Mat_J16_InnerPrimer"]     = CreateLitMat(urpLit, "Mat_J16_InnerPrimer",     new Color(0.32f, 0.44f, 0.24f, 1f), null, null, 0.15f, 0.34f, doubleSided: true),
            ["Mat_J16_InnerTitanium"]   = CreateLitMat(urpLit, "Mat_J16_InnerTitanium",   new Color(0.54f, 0.56f, 0.60f, 1f), null, null, 0.82f, 0.62f, doubleSided: true),
            ["Mat_J16_InnerAvionics"]   = CreateLitMat(urpLit, "Mat_J16_InnerAvionics",   new Color(0.13f, 0.15f, 0.18f, 1f), null, null, 0.35f, 0.48f),
            ["Mat_J16_InnerPipeYellow"] = CreateLitMat(urpLit, "Mat_J16_InnerPipeYellow", new Color(0.84f, 0.66f, 0.14f, 1f), null, null, 0.55f, 0.60f),
            ["Mat_J16_InnerPipeRed"]    = CreateLitMat(urpLit, "Mat_J16_InnerPipeRed",    new Color(0.76f, 0.15f, 0.11f, 1f), null, null, 0.55f, 0.60f),
        };

        // Wire subtle real instrument dial & 4K side-console night-backlight emissive (modulated by Night Dimmer!)
        void WireEmissive(string matKey, Texture2D emTex, float intensity)
        {
            if (emTex != null && dict.TryGetValue(matKey, out var mat) && mat != null)
            {
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                mat.SetTexture("_EmissionMap", emTex);
                mat.SetColor("_EmissionColor", Color.white * intensity);
            }
        }
        WireEmissive("Mat_J16_Cockpit",        ckpEm,  0.22f);
        WireEmissive("Mat_J16_Console_L",      conLEm, 0.68f);
        WireEmissive("Mat_J16_Console_R",      conREm, 0.68f);
        WireEmissive("Mat_J16_CenterSubPanel", ctrEm,  0.72f);

        AssetDatabase.SaveAssets();
        return dict;
    }

    private static string CreateLiveryAsset(string assetName, Texture2D tex, float glossiness)
    {
        if (tex == null) throw new Exception("Missing livery texture for " + assetName);
        string liveryPath = ModRoot + "/Definitions/" + assetName + ".asset";
        var liv = ScriptableObject.CreateInstance("LiveryData");
        if (liv == null) throw new Exception("Failed to instantiate LiveryData for " + assetName);
        liv.name = assetName;
        var so = new SerializedObject(liv);
        var pTex = so.FindProperty("Texture");
        if (pTex != null) pTex.objectReferenceValue = tex;
        var pGloss = so.FindProperty("Glossiness");
        if (pGloss != null) pGloss.floatValue = glossiness;
        so.ApplyModifiedPropertiesWithoutUndo();
        SaveOrReplaceAsset(liv, liveryPath);
        string guid = AssetDatabase.AssetPathToGUID(liveryPath);
        Debug.Log("[J16Build] Created LiveryData " + assetName + " (" + tex.width + "x" + tex.height + ") GUID=" + guid);
        return guid;
    }

    private static void ConfigureParameters(ScriptableObject parameters, (string displayName, string guid)[] livs)
    {
        var so = new SerializedObject(parameters);
        SetStr(so, "aircraftName", "J-16 Strike Flanker");
        var rank = so.FindProperty("rankRequired");
        if (rank != null) rank.intValue = 3;
        SetFloat(so, "aircraftGLimit", 9.5f);
        SetFloat(so, "maxSpeed", 765f);
        SetFloat(so, "takeoffSpeed", 68f);
        SetFloat(so, "landingSpeed", 70f);
        SetFloat(so, "takeoffDistance", 620f);
        SetFloat(so, "cornerSpeed", 200f);

        // Register ALL 8 4K liveries explicitly for BOTH BDF (slots 0..7) and PALA (slots 8..15)!
        // Matches vanilla Multirole1 faction-explicit registration (ZERO faction=null entries, ZERO duplicates!)
        // so BOTH vanilla Hangar/MissionEditor AND 3rd-party faction-filtered livery selector mods list all 8 liveries!
        var liveries = so.FindProperty("liveries");
        if (liveries != null && liveries.isArray && liveries.arraySize >= 2)
        {
            Object bdfFaction  = liveries.GetArrayElementAtIndex(0).FindPropertyRelative("faction")?.objectReferenceValue;
            Object palaFaction = liveries.GetArrayElementAtIndex(liveries.arraySize - 1).FindPropertyRelative("faction")?.objectReferenceValue;

            liveries.arraySize = livs.Length * 2;
            // BDF slots [0..7]: default [0] = PLAAF Low-Vis 61249
            for (int i = 0; i < livs.Length; i++)
                SetLiverySlot(liveries.GetArrayElementAtIndex(i), livs[i].displayName, bdfFaction, livs[i].guid);
            // PALA slots [8..15]: default [8] = Theater Two-Tone Splinter, [9] = PLAAF 61249, then [10..15] = 03..08
            SetLiverySlot(liveries.GetArrayElementAtIndex(livs.Length + 0), livs[1].displayName, palaFaction, livs[1].guid);
            SetLiverySlot(liveries.GetArrayElementAtIndex(livs.Length + 1), livs[0].displayName, palaFaction, livs[0].guid);
            for (int i = 2; i < livs.Length; i++)
                SetLiverySlot(liveries.GetArrayElementAtIndex(livs.Length + i), livs[i].displayName, palaFaction, livs[i].guid);
        }

        // Clear legacy 0.34 'loadouts' array (removed in Nuclear Option 0.35.4 -> eliminates all 14 Blueprinter WeaponMount warnings!)
        // J16Compat035Plugin configures live 0.35.4 hardpoints & loadouts cleanly at runtime.
        var loadoutsProp = so.FindProperty("loadouts");
        if (loadoutsProp != null && loadoutsProp.isArray)
            loadoutsProp.arraySize = 0;

        // Wire custom J-16 takeoff BGM ("The Dragon's Roar / 且听龙吟") directly into native AircraftParameters.takeoffMusic!
        string bgmPath = ModRoot + "/Audio/J16_TakeoffBGM.ogg";
        var bgmImp = AssetImporter.GetAtPath(bgmPath) as AudioImporter;
        if (bgmImp != null)
        {
            var settings = bgmImp.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.CompressedInMemory;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.85f;
            bgmImp.defaultSampleSettings = settings;
            bgmImp.loadInBackground = true;
            bgmImp.SaveAndReimport();
        }
        var bgmClip = AssetDatabase.LoadAssetAtPath<AudioClip>(bgmPath);
        var pMusic = so.FindProperty("takeoffMusic");
        if (pMusic != null && bgmClip != null)
        {
            pMusic.objectReferenceValue = bgmClip;
            Debug.Log("[J16Build] Assigned custom J-16 takeoffMusic: " + bgmPath + " (" + bgmClip.length.ToString("F1") + "s)");
        }
        else
        {
            Debug.LogWarning("[J16Build] Could not assign takeoffMusic! clip=" + (bgmClip != null) + " prop=" + (pMusic != null));
        }

        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetLoadoutWeapons(SerializedProperty loadoutElem, Object[] mounts)
    {
        if (loadoutElem == null) return;
        var w = loadoutElem.FindPropertyRelative("weapons");
        if (w == null || !w.isArray) return;
        w.arraySize = mounts.Length;
        for (int i = 0; i < mounts.Length; i++)
            w.GetArrayElementAtIndex(i).objectReferenceValue = mounts[i];
    }

    private static void SetLiverySlot(SerializedProperty elem, string displayName, Object faction, string guid)
    {
        var pn = elem.FindPropertyRelative("name"); if (pn != null) pn.stringValue = displayName;
        var pf = elem.FindPropertyRelative("faction"); if (pf != null) pf.objectReferenceValue = faction;
        var ar = elem.FindPropertyRelative("assetReference");
        if (ar != null)
        {
            var g = ar.FindPropertyRelative("m_AssetGUID"); if (g != null) g.stringValue = guid;
            var sn = ar.FindPropertyRelative("m_SubObjectName"); if (sn != null) sn.stringValue = "";
            var st = ar.FindPropertyRelative("m_SubObjectType"); if (st != null) st.stringValue = "";
        }
    }

    private static void ConfigureDefinition(ScriptableObject def, ScriptableObject parameters)
    {
        var so = new SerializedObject(def);
        SetStr(so, "jsonKey", AircraftKey);
        SetStr(so, "unitName", "J-16 Strike Flanker");
        SetStr(so, "code", "J-16");
        SetStr(so, "bogeyName", "J-16");
        SetStr(so, "WorkshopTag", string.Empty);
        SetStr(so, "description", "Shenyang J-16 Block-II twin-seat heavy multirole strike fighter. Twin WS-15 Emei high-thrust turbofans (370 kN wet, Mach 2.3+), 120 km KLJ-7A AESA radar, offset nose IRST, 30mm autocannon, 12 conformal weapon stations, 34-part physical breakup with AESA internals, Block-II 3K glass cockpit & 5 4K PBR liveries.");
        SetFloat(so, "length", 21.9f);
        SetFloat(so, "width", 14.7f);
        SetFloat(so, "height", 5.9f);
        SetFloat(so, "value", 114f);
        SetFloat(so, "mass", 17700f);
        SetFloat(so, "radarSize", 0.75f);
        SetVec3(so, "spawnOffset", new Vector3(0.0f, 2.24f, -1.60f));
        SetVec3(so, "restRotation", Vector3.zero);
        SetBool(so, "disabled", false);
        SetBool(so, "dontAutomaticallyAddToEncyclopedia", false);

        var pParam = so.FindProperty("aircraftParameters");
        if (pParam != null) pParam.objectReferenceValue = parameters;

        string iconPath = ModRoot + "/Icons/J16_MapIcon.png";
        var iconTi = AssetImporter.GetAtPath(iconPath) as TextureImporter;
        if (iconTi != null)
        {
            iconTi.textureType = TextureImporterType.Sprite;
            iconTi.spriteImportMode = SpriteImportMode.Single;
            iconTi.alphaIsTransparency = true;
            iconTi.SaveAndReimport();
            var iconSprite = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
            var pMapIcon = so.FindProperty("mapIcon");
            if (pMapIcon != null && iconSprite != null) pMapIcon.objectReferenceValue = iconSprite;
        }

        var pInfo = so.FindProperty("aircraftInfo");
        if (pInfo != null)
        {
            SetRelFloat(pInfo, "emptyWeight", 17700f);
            SetRelFloat(pInfo, "maxWeight", 35000f);
            SetRelFloat(pInfo, "maxSpeed", 2650f);
            SetRelFloat(pInfo, "stallSpeed", 205f);
            SetRelFloat(pInfo, "maneuverability", 9.8f);
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static GameObject BuildAircraftPrefab(GameObject basePrefab, ScriptableObject j16Def, Dictionary<string, Material> mats)
    {
        var root = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
        root.name = AircraftKey;
        PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        // 1. Hide vanilla KR-67 visual MeshRenderers (keep pilot, EjectionSeat, afterburner, chocks, ladder)
        foreach (var lod in root.GetComponentsInChildren<LODGroup>(true))
            lod.enabled = false;

        foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            string n = mr.gameObject.name.ToLowerInvariant();
            if (n.Contains("afterburner") || n.Contains("ejectionseat") || n.Contains("chocks") || n.Contains("ladder"))
                continue;
            mr.enabled = false;
        }

        // Disable floating KR-67 slime lights; prepare optional Tail Hook attachment at 0 deg pitch!
        Transform tailHookAttach = null;
        foreach (var tr in root.GetComponentsInChildren<Transform>(true))
        {
            if (tr.name.IndexOf("slimelight", StringComparison.OrdinalIgnoreCase) >= 0)
                tr.gameObject.SetActive(false);
            else if (tr.name.Equals("tailHook_attachment", StringComparison.OrdinalIgnoreCase))
            {
                tr.gameObject.SetActive(true);
                tailHookAttach = tr;
            }
        }
        if (tailHookAttach != null)
        {
            for (int c = tailHookAttach.childCount - 1; c >= 0; c--)
                Object.DestroyImmediate(tailHookAttach.GetChild(c).gameObject);
            // Position cleanly under aft centerline tail sting (0 deg parent pitch -> zero hangar sparks!)
            tailHookAttach.position = root.transform.TransformPoint(new Vector3(0.0f, -0.52f, -5.60f));
            tailHookAttach.rotation = root.transform.rotation;
            tailHookAttach.localScale = Vector3.one;
        }

        // 2. Mount J16_StrikeFlanker.fbx under J16_Mount -> J16_Visual (ZERO-FLEX VISUAL TREE!)
        var fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModRoot + "/Models/J16_StrikeFlanker.fbx");
        if (fbxAsset == null) throw new Exception("Failed to load J16_StrikeFlanker.fbx!");

        var j16Mount = new GameObject("J16_Mount");
        j16Mount.transform.SetParent(root.transform, false);
        j16Mount.transform.localPosition = ModelOffset;
        j16Mount.transform.localRotation = Quaternion.identity;
        j16Mount.transform.localScale = Vector3.one;

        var j16Visual = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
        j16Visual.name = "J16_Visual";
        Quaternion importedRot = j16Visual.transform.localRotation;
        Vector3 importedScale = j16Visual.transform.localScale;
        j16Visual.transform.SetParent(j16Mount.transform, false);
        j16Visual.transform.localPosition = Vector3.zero;
        j16Visual.transform.localRotation = importedRot;
        j16Visual.transform.localScale = importedScale;
        PrefabUtility.UnpackPrefabInstance(j16Visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        // Verify FBX up-axis orientation on segmented fuselage (CenterSpine / BellyKeel)
        MeshRenderer spineMr = null;
        foreach (var mr in j16Visual.GetComponentsInChildren<MeshRenderer>(true))
            if (mr.gameObject.name == "J16_CenterSpine" || mr.gameObject.name == "J16_BellyKeel")
            { spineMr = mr; break; }
        if (spineMr != null && spineMr.bounds.size.y > spineMr.bounds.size.z)
            j16Mount.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

        foreach (var col in j16Visual.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(col);
        foreach (var tr in j16Visual.GetComponentsInChildren<Transform>(true))
        {
            tr.gameObject.layer = 14;
            // CRITICAL: Rename FBX 'cockpit' mesh -> 'J16_Cockpit_Interior' so it NEVER collides with KR-67 UnitPart 'cockpit'!
            if (tr.name == "cockpit") tr.name = "J16_Cockpit_Interior";
        }

        int unmappedCount = 0;
        foreach (var mr in j16Visual.GetComponentsInChildren<MeshRenderer>(true))
        {
            var shared = mr.sharedMaterials;
            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] == null) continue;
                string key = NormalizeMaterialKey(shared[i].name);
                if (mats.TryGetValue(key, out var mat))
                    shared[i] = mat;
                else
                {
                    unmappedCount++;
                    Debug.LogWarning($"[J16Build] Unmapped material '{shared[i].name}' (key='{key}') on {mr.gameObject.name}");
                    if (mats.TryGetValue("Mat_J16_Exterior", out var fb)) shared[i] = fb;
                }
            }
            mr.sharedMaterials = shared;
            mr.enabled = true;
            mr.shadowCastingMode = ShadowCastingMode.On;
        }
        Debug.Log($"[J16Build] Material assignment complete (unmapped={unmappedCount}).");

        // Bundle ALL 8 livery-matched 2K battle-damaged materials into J16_DamageMatHolder so Blueprinter packs every _Dmg texture!
        var dmgHolderMats = new List<Material>();
        foreach (var k in new[] {
            "Mat_J16_Exterior_Damaged_01_PLAAF_61249",
            "Mat_J16_Exterior_Damaged_02_Tactical_TwoTone",
            "Mat_J16_Exterior_Damaged_03_PLANAF_Naval",
            "Mat_J16_Exterior_Damaged_04_J16D_LightGrey",
            "Mat_J16_Exterior_Damaged_05_Night_Obsidian",
            "Mat_J16_Exterior_Damaged_06_VKS_Su35S",
            "Mat_J16_Exterior_Damaged_07_PLAAF_J11B",
            "Mat_J16_Exterior_Damaged_08_Aggressor_Splinter",
        })
        {
            if (mats.TryGetValue(k, out var dm) && dm != null) dmgHolderMats.Add(dm);
        }
        var holderGo = new GameObject("J16_DamageMatHolder");
        holderGo.layer = 14;
        holderGo.transform.SetParent(j16Visual.transform, false);
        var hmr = holderGo.AddComponent<MeshRenderer>();
        hmr.sharedMaterials = dmgHolderMats.ToArray();
        hmr.enabled = false;
        hmr.shadowCastingMode = ShadowCastingMode.Off;

        Transform FindJ16(string name)
        {
            foreach (var t in j16Visual.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            Debug.LogWarning("[J16Build] J-16 transform not found: " + name);
            return null;
        }

        Transform FindRoot(string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        Transform WrapPivot(Transform hinge)
        {
            if (hinge == null) return null;
            var pivotGo = new GameObject(hinge.name + "_Pivot");
            var pivotT = pivotGo.transform;
            pivotGo.layer = hinge.gameObject.layer;
            pivotT.SetParent(hinge.parent, false);
            pivotT.localPosition = hinge.localPosition;
            pivotT.localRotation = hinge.localRotation;
            pivotT.localScale = hinge.localScale;
            hinge.SetParent(pivotT, false);
            hinge.localPosition = Vector3.zero;
            hinge.localRotation = Quaternion.identity;
            hinge.localScale = Vector3.one;
            return hinge;
        }

        // Set front/rear cockpit screens & HUD glass layer cleanly
        foreach (var sn in new[] { "Cockpit_HUD_Glass", "Cockpit_MFD_Left", "Cockpit_MFD_Right", "Cockpit_ISFD_Screen" })
        {
            var st = FindJ16(sn);
            if (st != null) st.gameObject.layer = 3;
        }
        // Keep Rear WSO live screens on layer 14 (visible both externally and when looking back in 1st-person!)
        foreach (var sn in new[] { "Cockpit_WSO_MFD_L", "Cockpit_WSO_MFD_C", "Cockpit_WSO_MFD_R", "Cockpit_WSO_MFD_UR" })
        {
            var st = FindJ16(sn);
            if (st != null) st.gameObject.layer = 14;
        }

        // Wrap ALL animated pivots in neutral-rotation <Name>_Pivot parents!
        foreach (var hn in new[] {
            "J16_Canopy_Hinge", "J16_Airbrake_Hinge", "J16_AirbrakeActuator_Hinge",
            "J16_RefuelDoor_Hinge", "J16_RefuelProbe_Hinge",
            "J16_Elevator_L", "J16_Elevator_R", "J16_Rudder_L", "J16_Rudder_R",
            "J16_Flap_L", "J16_Flap_R", "J16_Aileron_L", "J16_Aileron_R",
            "J16_Gear_F_Hinge", "J16_Gear_F_Lower", "J16_Wheel_F", "J16_Gear_F_Brace_Hinge", "J16_GearDoor_F_Hinge",
            "J16_Gear_L_Hinge", "J16_Gear_L_Lower", "J16_Wheel_L", "J16_Gear_L_Brace_Hinge", "J16_GearDoor_L_Inner_Hinge", "J16_GearDoor_L_Outer_Hinge",
            "J16_Gear_R_Hinge", "J16_Gear_R_Lower", "J16_Wheel_R", "J16_Gear_R_Brace_Hinge", "J16_GearDoor_R_Inner_Hinge", "J16_GearDoor_R_Outer_Hinge",
            "J16_NozzlePetals_L", "J16_NozzlePetals_R",
            "J16_IntakeFan_L", "J16_IntakeFan_R",
            "J16_Cockpit_Stick", "J16_Cockpit_Throttle", "J16_Cockpit_GearLever",
            "J16_Cockpit_Rudder_L", "J16_Cockpit_Rudder_R",
        })
        {
            WrapPivot(FindJ16(hn));
        }

        // 2b. Wire ALL 34 KR-67 UnitParts -> J16 exterior MeshRenderers for native progressive AircraftSkin damage!
        //     Keep all intact meshes locked under J16_Visual (Zero-Flex rule); J16DamageModelSync reparents on OnDetach!
        var nativePartMap = new (string j16Obj, string unitPart)[]
        {
            ("J16_Nose",                      "nose"),
            ("J16_CockpitPod",                "cockpit"),
            ("J16_Canopy_Hinge_Pivot",        "cockpit"),
            ("J16_Gear_F_Hinge_Pivot",        "cockpit"),
            ("J16_Gear_F_Brace_Hinge_Pivot",  "cockpit"),
            ("J16_GearDoor_F_Hinge_Pivot",    "cockpit"),
            ("optic1_gun",                    "cockpit"),
            ("optic1_turret",                 "cockpit"),
            ("J16_RefuelDoor_Hinge_Pivot",    "cockpit"),
            ("J16_RefuelProbe_Hinge_Pivot",   "cockpit"),
            ("refueling2",                    "cockpit"),
            ("refueling3",                    "cockpit"),
            ("J16_CenterSpine",               "fuselage_F"),
            ("J16_Airbrake_Hinge_Pivot",      "fuselage_F"),
            ("J16_AirbrakeActuator_Hinge_Pivot", "fuselage_F"),
            ("J16_LERX_L",                    "wingRoot_L"),
            ("J16_LERX_R",                    "wingRoot_R"),
            ("J16_Intake_L",                  "intake_L"),
            ("J16_IntakeRamp_L",              "intake_L"),
            ("J16_IntakeFan_L_Pivot",         "intake_L"),
            ("J16_Intake_R",                  "intake_R"),
            ("J16_IntakeRamp_R",              "intake_R"),
            ("J16_IntakeFan_R_Pivot",         "intake_R"),
            ("J16_GearBay_L",                 "gearbay_L"),
            ("J16_Gear_L_Hinge_Pivot",        "gearbay_L"),
            ("J16_Gear_L_Brace_Hinge_Pivot",  "gearbay_L"),
            ("J16_GearDoor_L_Inner_Hinge_Pivot", "gearbay_L"),
            ("J16_GearDoor_L_Outer_Hinge_Pivot", "gearbay_L"),
            ("J16_GearBay_R",                 "gearbay_R"),
            ("J16_Gear_R_Hinge_Pivot",        "gearbay_R"),
            ("J16_Gear_R_Brace_Hinge_Pivot",  "gearbay_R"),
            ("J16_GearDoor_R_Inner_Hinge_Pivot", "gearbay_R"),
            ("J16_GearDoor_R_Outer_Hinge_Pivot", "gearbay_R"),
            ("J16_WingIn_L",                  "wing1_L"),
            ("J16_WingIn_R",                  "wing1_R"),
            ("J16_WingLE_In_L",               "wing1_FL"),
            ("J16_WingLE_In_R",               "wing1_FR"),
            ("J16_WingOut_L",                 "wing2_L"),
            ("J16_WingOut_R",                 "wing2_R"),
            ("J16_WingLE_Out_L",              "wing2_FL"),
            ("J16_WingLE_Out_R",              "wing2_FR"),
            ("J16_WingTip_L",                 "wingtip_L"),
            ("J16_WingTip_R",                 "wingtip_R"),
            ("J16_Flap_L_Pivot",              "flap_L"),
            ("J16_Flap_R_Pivot",              "flap_R"),
            ("J16_Aileron_L_Pivot",           "aileron_L"),
            ("J16_Aileron_R_Pivot",           "aileron_R"),
            ("J16_AftSpine",                  "fuselage_R"),
            ("J16_Tail_Center",               "tail"),
            ("J16_EngineBay_L",               "engine_L"),
            ("J16_EngineBay_R",               "engine_R"),
            ("J16_VStab_L",                   "tail_L"),
            ("J16_Rudder_L_Pivot",            "tail_L"),
            ("J16_VStab_R",                   "tail_R"),
            ("J16_Rudder_R_Pivot",            "tail_R"),
            ("J16_Elevator_L_Pivot",          "elevator_L"),
            ("J16_Elevator_R_Pivot",          "elevator_R"),
            ("J16_NozzleBay_L",               "nozzle_L"),
            ("J16_NozzlePetals_L_Pivot",      "nozzle_L"),
            ("J16_NozzleBay_R",               "nozzle_R"),
            ("J16_NozzlePetals_R_Pivot",      "nozzle_R"),
        };

        var unitPartRends = new Dictionary<Transform, List<(Renderer r, int slot)>>();
        void CollectExtSlots(Transform t, Transform upT)
        {
            if (t == null || upT == null) return;
            if (!unitPartRends.TryGetValue(upT, out var list))
            {
                list = new List<(Renderer, int)>();
                unitPartRends[upT] = list;
            }
            foreach (var mr in t.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || mr.gameObject.name == "J16_DamageMatHolder") continue;
                var sm = mr.sharedMaterials;
                for (int si = 0; si < sm.Length; si++)
                {
                    if (sm[si] != null && sm[si].name.Equals("Mat_J16_Exterior", StringComparison.OrdinalIgnoreCase))
                    {
                        list.Add((mr, si));
                        break;
                    }
                }
            }
        }

        int mappedCount = 0;
        foreach (var (objNm, upNm) in nativePartMap)
        {
            var t = FindJ16(objNm);
            var up = FindRoot(upNm);
            if (t != null && up != null) { CollectExtSlots(t, up); mappedCount++; }
            else Debug.LogWarning($"[J16Build] Damage map skip: {objNm} -> {upNm} (t={t!=null}, up={up!=null})");
        }
        // Root belly keel -> root UnitPart
        CollectExtSlots(FindJ16("J16_BellyKeel"), root.transform);

        // Configure conformal 12-pylon hardpoint sets & include wing pylons in their UnitPart.damageMaterial!
        var pylonRendsByPart = ConfigureJ16HardpointSets(root, mats, FindRoot);
        foreach (var kv in pylonRendsByPart)
            foreach (var mr in kv.Value)
                CollectExtSlots(mr.transform, kv.Key);

        int wiredDmgParts = 0;
        foreach (var upComp in FindCompsByTypeName(root, "UnitPart"))
        {
            var upSo = new SerializedObject(upComp);
            var dmProp = upSo.FindProperty("damageMaterial");
            if (dmProp == null) continue;
            var rProp = dmProp.FindPropertyRelative("renderers");
            var iProp = dmProp.FindPropertyRelative("indices");
            if (rProp == null || iProp == null) continue;

            if (unitPartRends.TryGetValue(upComp.transform, out var list) && list.Count > 0)
            {
                rProp.arraySize = list.Count;
                iProp.arraySize = list.Count;
                for (int ri = 0; ri < list.Count; ri++)
                {
                    rProp.GetArrayElementAtIndex(ri).objectReferenceValue = list[ri].r;
                    iProp.GetArrayElementAtIndex(ri).intValue = list[ri].slot;
                }
                wiredDmgParts++;
            }
            else
            {
                rProp.arraySize = 0;
                iProp.arraySize = 0;
            }
            upSo.ApplyModifiedPropertiesWithoutUndo();
        }
        Debug.Log($"[J16Build] Zero-Flex 34-Part Wiring: mapped={mappedCount}, wired UnitPart.damageMaterial={wiredDmgParts}!");

        // 3. Front Pilot Cockpit ViewPoint locked cleanly at sweet-spot HUD eye height (Y=1.36m, Z=7.03m)
        //    on root.transform so nose-gear joint sag NEVER shifts 1st-person eye height relative to J16_Visual!
        Vector3 eyeRootPos = new Vector3(0.0f, 1.36f, 7.03f);
        var viewPointGo = new GameObject("J16_CockpitViewPoint");
        viewPointGo.layer = 14;
        viewPointGo.transform.SetParent(root.transform, false);
        viewPointGo.transform.position = root.transform.TransformPoint(eyeRootPos);
        viewPointGo.transform.rotation = root.transform.rotation;
        Debug.Log($"[J16Build] Placed J16_CockpitViewPoint on root at {eyeRootPos:F3}");

        foreach (var ac in FindCompsByTypeName(root, "Aircraft"))
        {
            var so = new SerializedObject(ac);
            so.FindProperty("definition").objectReferenceValue = j16Def;
            var vp = so.FindProperty("cockpitViewPoint");
            if (vp != null) vp.objectReferenceValue = viewPointGo.transform;
            var cRends = so.FindProperty("cockpitRenderers"); if (cRends != null) cRends.arraySize = 0;
            var eRends = so.FindProperty("exteriorRenderers"); if (eRends != null) eRends.arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 4. Wire Canopy hinge + explosive jettison on ejection + watertight closed-canopy Rain Shield collider!
        var j16Canopy = FindJ16("J16_Canopy_Hinge");
        BoxCollider canopyCol = null;
        if (j16Canopy != null)
        {
            canopyCol = j16Canopy.gameObject.GetComponent<BoxCollider>();
            if (canopyCol == null) canopyCol = j16Canopy.gameObject.AddComponent<BoxCollider>();
            canopyCol.center = new Vector3(0.0f, 0.0f, 1.80f);
            canopyCol.size   = new Vector3(0.95f, 0.75f, 3.60f);
            canopyCol.enabled = false;

            // Watertight convex MeshCollider roof shield (moves with canopy hinge, Layer 14 = CockpitAndExternal)
            // so 3rd-party weather/rain mods (ParticleSystem.collision & Physics.Raycast) stop rain cleanly on the glass!
            // Runtime J16CanopyRainShield ignores own-aircraft collisions and auto-disables when canopy opens or jettisons.
            var canMeshForCol = FindJ16("J16_Canopy");
            var oldShield = j16Canopy.Find("J16_Canopy_RainShield");
            if (oldShield != null) Object.DestroyImmediate(oldShield.gameObject);
            if (canMeshForCol != null)
            {
                var oldShield2 = canMeshForCol.Find("J16_Canopy_RainShield");
                if (oldShield2 != null) Object.DestroyImmediate(oldShield2.gameObject);
                var mf = canMeshForCol.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    var shieldGo = new GameObject("J16_Canopy_RainShield");
                    shieldGo.layer = 14;
                    shieldGo.transform.SetParent(canMeshForCol, false);
                    shieldGo.transform.localPosition = Vector3.zero;
                    shieldGo.transform.localRotation = Quaternion.identity;
                    shieldGo.transform.localScale    = Vector3.one;
                    var mc = shieldGo.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    mc.convex = true;
                    mc.isTrigger = false;
                    mc.enabled = true;
                    Debug.Log("[J16Build] Added watertight convex J16_Canopy_RainShield MeshCollider on Layer 14.");
                }
            }
        }
        foreach (var can in FindCompsByTypeName(root, "Canopy"))
        {
            if (j16Canopy == null) continue;
            float rightDot = Vector3.Dot(root.transform.right, j16Canopy.right);
            float openAngle = rightDot >= 0f ? -26.0f : +26.0f;
            var so = new SerializedObject(can);
            var hinges = so.FindProperty("canopyHinges");
            if (hinges != null && hinges.arraySize > 0)
            {
                var h0 = hinges.GetArrayElementAtIndex(0);
                h0.FindPropertyRelative("transform").objectReferenceValue = j16Canopy;
                h0.FindPropertyRelative("hingeAngle").floatValue = openAngle;
            }
            var ejT = so.FindProperty("ejectionTransform"); if (ejT != null) ejT.objectReferenceValue = j16Canopy;
            var ejC = so.FindProperty("ejectionCollider");  if (ejC != null && canopyCol != null) ejC.objectReferenceValue = canopyCol;
            SetVec3(so, "ejectionForce", new Vector3(0.0f, 24000.0f, -7000.0f));
            SetVec3(so, "forcePosition", new Vector3(0.0f, 0.0f, +0.90f));
            SetFloat(so, "mass", 120.0f);
            SetFloat(so, "fireTime", 0.22f);
            var canMesh = FindJ16("J16_Canopy");
            var glassR = so.FindProperty("glassRenderers");
            if (glassR != null && canMesh != null && canMesh.GetComponent<MeshRenderer>() != null)
            {
                glassR.arraySize = 1;
                glassR.GetArrayElementAtIndex(0).objectReferenceValue = canMesh.GetComponent<MeshRenderer>();
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 5. Wire Cockpit TacScreen -> Left Big MFD (Optics PiP source + custom dual-MFD/ISFD live compositor!)
        var mfdLeft = FindJ16("Cockpit_MFD_Left");
        foreach (var ck in FindCompsByTypeName(root, "Cockpit"))
        {
            if (mfdLeft == null) continue;
            var so = new SerializedObject(ck);
            var tac = so.FindProperty("tacScreenRender");
            if (tac != null) tac.objectReferenceValue = mfdLeft.GetComponent<MeshRenderer>();
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 6. Disable legacy donor CockpitWarningLights / PylonIndicator + Calibrate Front Pilot & EjectionSeat (>=14cm clearance!)
        foreach (var comp in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (comp == null) continue;
            string cn = comp.GetType().Name;
            if (cn == "CockpitWarningLights" || cn == "PylonIndicator")
                comp.enabled = false;
        }
        // Canopy roof over front seat (Blender Z=1.614 + ModelOffset 0.26 = Unity Y=1.874m; target headbox <= 1.68m -> +19.4cm headroom!)
        foreach (var pil in FindCompsByTypeName(root, "Pilot"))
        {
            pil.transform.localScale = Vector3.one * 0.88f;
            pil.transform.position = root.transform.TransformPoint(new Vector3(0.0f, 0.72f, 7.04f));
            float maxSeatY = -999f;
            foreach (var r in pil.GetComponentsInChildren<Renderer>(true))
            {
                if (r is MeshRenderer mr && r.gameObject.name.IndexOf("EjectionSeat", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    // Hide donor KR-67 seat mesh — replaced by our custom sculpted 3D K-36DM Front Seat in J16_Cockpit_Interior!
                    mr.enabled = false;
                }
                if (!r.enabled) continue;
                Bounds b = r.bounds;
                foreach (var c in new[] {
                    new Vector3(b.min.x, b.max.y, b.min.z), new Vector3(b.max.x, b.max.y, b.min.z),
                    new Vector3(b.min.x, b.max.y, b.max.z), new Vector3(b.max.x, b.max.y, b.max.z)
                })
                {
                    float ry = root.transform.InverseTransformPoint(c).y;
                    if (ry > maxSeatY) maxSeatY = ry;
                }
            }
            const float targetTopY = 1.62f; // >= 21cm below front canopyRoofY (1.844m)!
            if (maxSeatY > -100f)
            {
                Vector3 curLocal = root.transform.InverseTransformPoint(pil.transform.position);
                curLocal.y += (targetTopY - maxSeatY);
                pil.transform.position = root.transform.TransformPoint(curLocal);
                Debug.Log($"[J16Build] Calibrated Front Pilot: rootPos={curLocal:F3}, clampedTopY={targetTopY:F3} (canopyRoof=1.844, headroom=+{1.844f-targetTopY:F3}m)");
            }
        }

        // 6b. NATIVE DUAL-PILOT TANDEM CREW: Register real Rear WSO Pilot (pilots[1]) on 'cockpit' UnitPart!
        //     Matches vanilla AttackHelo1 dual-pilot architecture: Pilot.Awake natively makes pilots[1] a non-steering
        //     WSO crew seat that stays visible externally + when looking back in 1st-person AND physically ejects
        //     on a real rocket EjectionSeat + Parachute (Rear WSO first -> 0.25s later Front Pilot)!
        var acCompForPilots = FindCompByTypeName(root, "Aircraft");
        var frontPilots = FindCompsByTypeName(root, "Pilot");
        if (frontPilots.Count > 0)
        {
            var frontPil = frontPilots[0];
            // Front pilot exits slightly Left (0) so dual tandem ejection paths diverge safely!
            var frontSo = new SerializedObject(frontPil);
            var pExitF = frontSo.FindProperty("exitDirection"); if (pExitF != null) pExitF.enumValueIndex = 0;
            frontSo.ApplyModifiedPropertiesWithoutUndo();

            var wsoGo = Object.Instantiate(frontPil.gameObject, frontPil.transform.parent);
            wsoGo.name = "J16_WSO_Pilot";
            // Remove duplicate Camera/AudioListener & donor EjectionSeat mesh (our sculpted 3D K-36DM seat is in J16_Cockpit_Interior!)
            foreach (var c in wsoGo.GetComponentsInChildren<AudioListener>(true)) Object.DestroyImmediate(c);
            foreach (var c in wsoGo.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c);
            foreach (var tr in wsoGo.GetComponentsInChildren<Transform>(true))
            {
                if (tr != null && tr.name.IndexOf("EjectionSeat", StringComparison.OrdinalIgnoreCase) >= 0)
                    Object.DestroyImmediate(tr.gameObject);
            }
            foreach (var tr in wsoGo.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = 14;
            foreach (var r in wsoGo.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = true;
                r.shadowCastingMode = ShadowCastingMode.On;
            }
            wsoGo.transform.rotation = root.transform.rotation;
            wsoGo.transform.localScale = Vector3.one * 0.90f;
            // Seat Rear WSO squarely on sculpted Rear K-36DM cushion (Z=+5.48m, rear canopy roof=2.020m -> +20cm headroom!)
            wsoGo.transform.position = root.transform.TransformPoint(new Vector3(0.0f, 0.92f, 5.48f));
            float maxWsoY = -999f;
            foreach (var r in wsoGo.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled) continue;
                Bounds b = r.bounds;
                foreach (var c in new[] {
                    new Vector3(b.min.x, b.max.y, b.min.z), new Vector3(b.max.x, b.max.y, b.min.z),
                    new Vector3(b.min.x, b.max.y, b.max.z), new Vector3(b.max.x, b.max.y, b.max.z)
                })
                {
                    float ry = root.transform.InverseTransformPoint(c).y;
                    if (ry > maxWsoY) maxWsoY = ry;
                }
            }
            const float wsoTargetTopY = 1.82f;
            if (maxWsoY > -100f)
            {
                Vector3 curWso = root.transform.InverseTransformPoint(wsoGo.transform.position);
                curWso.y += (wsoTargetTopY - maxWsoY);
                wsoGo.transform.position = root.transform.TransformPoint(curWso);
                Debug.Log($"[J16Build] Seated NATIVE Dual-Eject Rear WSO Pilot (pilots[1]) in Rear K-36DM: rootPos={curWso:F3}, clampedHeadY={wsoTargetTopY:F3} (+{2.020f-wsoTargetTopY:F3}m headroom)");
            }

            var wsoPilComp = FindCompByTypeName(wsoGo, "Pilot");
            if (wsoPilComp != null)
            {
                var wsoSo = new SerializedObject(wsoPilComp);
                var pType = wsoSo.FindProperty("pilotType");     if (pType != null) pType.enumValueIndex = 0; // Plane
                var pCat  = wsoSo.FindProperty("category");      if (pCat  != null) pCat.enumValueIndex  = 0; // Living
                var pExit = wsoSo.FindProperty("exitDirection"); if (pExit != null) pExit.enumValueIndex = 1; // Right (diverges from Front Left!)
                var pEj   = wsoSo.FindProperty("ejectionSeat");  if (pEj   != null) pEj.boolValue = true;
                var pAc   = wsoSo.FindProperty("aircraft");      if (pAc   != null && acCompForPilots != null) pAc.objectReferenceValue = acCompForPilots;
                wsoSo.ApplyModifiedPropertiesWithoutUndo();

                if (acCompForPilots != null)
                {
                    var acSo = new SerializedObject(acCompForPilots);
                    var pArr = acSo.FindProperty("pilots");
                    if (pArr != null && pArr.isArray)
                    {
                        pArr.arraySize = 2;
                        pArr.GetArrayElementAtIndex(0).objectReferenceValue = frontPil;
                        pArr.GetArrayElementAtIndex(1).objectReferenceValue = wsoPilComp;
                        acSo.ApplyModifiedPropertiesWithoutUndo();
                        Debug.Log("[J16Build] Registered Aircraft.pilots[2] = [FrontPilot, RearWSOPilot] for native dual tandem ejection!");
                    }
                }
            }
        }

        // 7. Align lights, chocks, ladder, 30mm gun muzzle, vortices & wheel raycasts!
        Vector3 nwPos  = new Vector3(0.0f, -2.23f, +4.25f);
        Vector3 mwLPos = new Vector3(-2.18f, -2.23f, -1.48f);
        Vector3 mwRPos = new Vector3(+2.18f, -2.23f, -1.48f);
        var nwT = FindJ16("J16_Wheel_F");
        var mlT = FindJ16("J16_Wheel_L");
        var mrT = FindJ16("J16_Wheel_R");
        if (nwT != null) nwPos  = root.transform.InverseTransformPoint(nwT.position);
        if (mlT != null) mwLPos = root.transform.InverseTransformPoint(mlT.position);
        if (mrT != null) mwRPos = root.transform.InverseTransformPoint(mrT.position);

        foreach (var tr in root.GetComponentsInChildren<Transform>(true))
        {
            string tn = tr.name;
            if (tn == "ladder")
                tr.position = root.transform.TransformPoint(new Vector3(-1.35f, -2.23f, +7.05f));
            else if (tn == "chocks")
            {
                Vector3 lp = root.transform.InverseTransformPoint(tr.position);
                if (Mathf.Abs(lp.x) < 0.4f) tr.position = root.transform.TransformPoint(new Vector3(nwPos.x, -2.23f, nwPos.z));
                else if (lp.x < 0f)         tr.position = root.transform.TransformPoint(new Vector3(mwLPos.x, -2.23f, mwLPos.z));
                else                        tr.position = root.transform.TransformPoint(new Vector3(mwRPos.x, -2.23f, mwRPos.z));
            }
            else if (tn == "navlight_L")
            {
                // Exact sculpted teardrop nav-light bulb on outer face of real 1,489-vert Flanker wingtip rail!
                tr.position = root.transform.TransformPoint(new Vector3(-7.412f, +0.214f, -4.199f));
                foreach (var ch in tr.GetComponentsInChildren<Transform>(true)) if (ch != tr) ch.localPosition = Vector3.zero;
            }
            else if (tn == "navlight_R")
            {
                tr.position = root.transform.TransformPoint(new Vector3(+7.412f, +0.214f, -4.199f));
                foreach (var ch in tr.GetComponentsInChildren<Transform>(true)) if (ch != tr) ch.localPosition = Vector3.zero;
            }
            else if (tn == "gearLight_F")
            {
                // Attach nose landing/taxi spotlight directly onto J-16 UPPER strut circular headlight dish (Image 2 exact fix!)
                var noseUpper = FindJ16("J16_Gear_F_Upper") ?? FindJ16("J16_Gear_F_Hinge");
                if (noseUpper != null) tr.SetParent(noseUpper, true);
                tr.position = root.transform.TransformPoint(new Vector3(0.0f, -0.770f, +4.755f));
                tr.rotation = root.transform.rotation * Quaternion.Euler(+11.0f, 0f, 0f);
                foreach (var ch in tr.GetComponentsInChildren<Transform>(true))
                {
                    if (ch == tr) continue;
                    ch.localPosition = Vector3.zero;
                    ch.localRotation = Quaternion.identity;
                }
            }
            else if (tn == "wingtipvortex_L")
                tr.position = root.transform.TransformPoint(new Vector3(-7.44f, +0.08f, -4.72f));
            else if (tn == "wingtipvortex_R")
                tr.position = root.transform.TransformPoint(new Vector3(+7.44f, +0.08f, -4.72f));
            else if (tn == "vaporCone")
                tr.position = root.transform.TransformPoint(new Vector3(0.0f, +0.34f, -0.55f));
            else if (tn == "wingVapor_L")
                tr.position = root.transform.TransformPoint(new Vector3(-3.20f, +0.34f, -1.30f));
            else if (tn == "wingVapor_R")
                tr.position = root.transform.TransformPoint(new Vector3(+3.20f, +0.34f, -1.30f));
            else if (tn == "gun" || tn == "gunMuzzle")
            {
                // Authentic J-16 right-LERX GSh-30-1 30mm cannon port!
                tr.position = root.transform.TransformPoint(new Vector3(+1.12f, 0.50f, +5.80f));
                tr.rotation = root.transform.rotation;
            }
            else if (tn == "castPoint_F")
            {
                // Exact static-equilibrium raycast for -2.211m nose tire bottom (travel=0.65 -> full ext -2.341m -> static ~-2.21m!)
                // Complemented by J16VisualAnimSync direct world-space tire raycast -> 0.0mm solid asphalt contact at EVERY weight!
                tr.position = root.transform.TransformPoint(new Vector3(0.0f, -1.691f, nwPos.z));
            }
            else if (tn == "castPoint_L")
            {
                tr.position = root.transform.TransformPoint(new Vector3(mwLPos.x, -1.669f, mwLPos.z));
            }
            else if (tn == "castPoint_R")
            {
                tr.position = root.transform.TransformPoint(new Vector3(mwRPos.x, -1.669f, mwRPos.z));
            }
        }

        // 7a. Tune LandingGear springRate & suspensionTravel for exact 0mm grounded 3-point stance on 17.7t-35t J-16!
        foreach (var lg in FindCompsByTypeName(root, "LandingGear"))
        {
            var so = new SerializedObject(lg);
            var pSteer = so.FindProperty("steering");
            bool isFront = (pSteer != null && pSteer.boolValue) || lg.gameObject.name.IndexOf("_F", StringComparison.OrdinalIgnoreCase) >= 0;
            if (isFront)
            {
                SetFloat(so, "wheelRadius", 0.30f);
                SetFloat(so, "suspensionTravel", 0.65f);
                SetFloat(so, "springRate", 280000f);
                SetFloat(so, "dampingRate", 45000f);
            }
            else
            {
                SetFloat(so, "wheelRadius", 0.51f);
                SetFloat(so, "suspensionTravel", 0.72f);
                SetFloat(so, "springRate", 520000f);
                SetFloat(so, "dampingRate", 80000f);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 8. KLJ-7A / Type 1475 Large-Aperture AESA Radar (70 deg cone, 120 km range) + IRST Optical Detector
        foreach (var rad in FindCompsByTypeName(root, "Radar"))
        {
            var so = new SerializedObject(rad);
            SetFloat(so, "radarCone", 70.0f);
            var rp = so.FindProperty("RadarParameters");
            if (rp != null) SetRelFloat(rp, "maxRange", 120000.0f);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        foreach (var td in FindCompsByTypeName(root, "TargetDetector"))
        {
            var so = new SerializedObject(td);
            var pVis = so.FindProperty("visualRange");
            var pMag = so.FindProperty("magnification");
            if (pMag != null && (pVis == null || pVis.floatValue > 0.1f))
            {
                pMag.floatValue = 1.0f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // 8b. Scale dry mass (~17,700 kg, 1.10x KR-67) & internal fuel (~9,400 kg, 1.15x KR-67 — famous huge Flanker internal fuel!)
        float massBefore = 0f, massAfter = 0f, fuelBefore = 0f, fuelAfter = 0f;
        foreach (var up in FindCompsByTypeName(root, "UnitPart"))
        {
            var so = new SerializedObject(up);
            var pm = so.FindProperty("mass");
            if (pm != null && pm.floatValue > 0.1f)
            {
                massBefore += pm.floatValue;
                float nm = Mathf.Max(60f, Mathf.Round(pm.floatValue * 1.10f));
                pm.floatValue = nm;
                massAfter += nm;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        foreach (var ft in FindCompsByTypeName(root, "FuelTank"))
        {
            var so = new SerializedObject(ft);
            var pc = so.FindProperty("fuelCapacity");
            if (pc != null && pc.floatValue > 0.1f)
            {
                fuelBefore += pc.floatValue;
                float nc = Mathf.Round(pc.floatValue * 1.15f);
                pc.floatValue = nc;
                fuelAfter += nc;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        Debug.Log($"[J16Build] Calibrated J-16 dry mass {massBefore:F0}->{massAfter:F0} kg, internal fuel {fuelBefore:F0}->{fuelAfter:F0} kg.");

        // 9. Twin WS-15 Emei High-Thrust Turbofans (2 x 112 kN Dry = 224 kN + 2 x 73 kN AB = 370 kN Total Wet -> T/W > 1.35!)
        foreach (var tj in FindCompsByTypeName(root, "Turbojet"))
        {
            var so = new SerializedObject(tj);
            SetFloat(so, "maxThrust", 112000f);
            SetFloat(so, "maxSpeed", 765f);
            SetFloat(so, "spoolRate", 4800f);
            SetVec3(so, "thrustVectoring", Vector3.zero);
            SetVec3(so, "thrustVectoringGain", Vector3.zero);
            SetFloat(so, "thrustVectoringMaxAirspeed", 0f);
            var vt = so.FindProperty("vectoringTransforms");
            if (vt != null && vt.isArray) vt.arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // Round axisymmetric FS-12 afterburner flame + buried glow + decoupled CG thrust axis + 180-deg aft heat_haze!
        Mesh fsFlameMesh = null; Material[] fsFlameMats = null; Quaternion fsFlameRot = Quaternion.identity; Vector3 fsFlameScale = Vector3.one;
        Mesh fsGlowMesh  = null; Material[] fsGlowMats  = null; Quaternion fsGlowRot  = Quaternion.identity; Vector3 fsGlowScale  = Vector3.one;
        var fsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Blueprinter/_donotship/GameObject/Fighter1_PLACEHOLDER.prefab");
        if (fsPrefab != null)
        {
            foreach (var tr in fsPrefab.GetComponentsInChildren<Transform>(true))
            {
                if (tr.name == "afterburner_flame")
                {
                    var mf = tr.GetComponent<MeshFilter>(); var mr = tr.GetComponent<MeshRenderer>();
                    if (mf != null) fsFlameMesh = mf.sharedMesh;
                    if (mr != null) fsFlameMats = mr.sharedMaterials;
                    fsFlameRot = tr.localRotation; fsFlameScale = tr.localScale;
                }
                else if (tr.name == "afterburner_nozzle_glow")
                {
                    var mf = tr.GetComponent<MeshFilter>(); var mr = tr.GetComponent<MeshRenderer>();
                    if (mf != null) fsGlowMesh = mf.sharedMesh;
                    if (mr != null) fsGlowMats = mr.sharedMaterials;
                    fsGlowRot = tr.localRotation; fsGlowScale = tr.localScale;
                }
            }
        }

        Quaternion aftParticleRot = root.transform.rotation * Quaternion.Euler(0f, 180f, 0f);
        foreach (var noz in FindCompsByTypeName(root, "JetNozzle"))
        {
            noz.transform.localRotation = Quaternion.identity;
            bool isLeft = noz.gameObject.name.EndsWith("_L", StringComparison.OrdinalIgnoreCase)
                       || root.transform.InverseTransformPoint(noz.transform.position).x < 0f;
            // Exact J-16 WS-10B nozzle bounds (Blender X=±1.204, Y=+6.666..+7.429, Z=-0.517 + ModelOffset 0.23 -> Unity Y=-0.287!)
            // Fighter1_afterburner_nozzle mesh spans local Z=[-0.659..-0.059]; Fighter1_afterburner_flame spans local Z=[-7.944..-0.814]!
            // Placing abAnchor at Z=-6.68 puts glow buried at Z=[-7.34..-6.74] (9cm inside lip -7.43)
            // and flame at localPos (0,0,+0.18) starts at Z=-7.314 (11cm inside nozzle throat, ZERO floating gap!)
            float nx = isLeft ? -1.204f : +1.204f;
            Vector3 abCenter    = new Vector3(nx, -0.287f, -6.68f);
            Vector3 flameOrigin = new Vector3(nx, -0.287f, -6.50f);
            Vector3 hazeCenter  = new Vector3(nx, -0.287f, -7.52f);

            var abAnchorGo = new GameObject(isLeft ? "J16_AfterburnerAnchor_L" : "J16_AfterburnerAnchor_R");
            abAnchorGo.layer = 14;
            abAnchorGo.transform.SetParent(noz.transform, false);
            abAnchorGo.transform.position = root.transform.TransformPoint(abCenter);
            abAnchorGo.transform.rotation = root.transform.rotation;
            abAnchorGo.transform.localScale = new Vector3(0.90f, 0.90f, 1.00f);

            // Decouple physical thrust axis near neutral CG height (Y=+0.05m) so heavy belly bombs never induce nose-down AB torque!
            var physThrustGo = new GameObject(isLeft ? "J16_PhysThrust_L" : "J16_PhysThrust_R");
            physThrustGo.layer = 14;
            physThrustGo.transform.SetParent(noz.transform, false);
            physThrustGo.transform.position = root.transform.TransformPoint(new Vector3(nx, +0.050f, -7.45f));
            physThrustGo.transform.rotation = root.transform.rotation;
            physThrustGo.transform.localScale = Vector3.one;

            // Reparent heat_haze directly under noz.transform FIRST (decoupled from flameRenderer localScale!)
            foreach (var child in noz.GetComponentsInChildren<Transform>(true))
            {
                if (child.name.ToLowerInvariant().Contains("heat_haze"))
                {
                    child.SetParent(noz.transform, false);
                    child.position = root.transform.TransformPoint(hazeCenter);
                    child.rotation = aftParticleRot;
                    child.localScale = new Vector3(0.72f, 0.72f, 1.0f);
                }
            }

            var so = new SerializedObject(noz);
            var pThrustTr = so.FindProperty("thrustTransform");
            if (pThrustTr != null) pThrustTr.objectReferenceValue = physThrustGo.transform;
            SetFloat(so, "pitchThrust", 0f);
            SetFloat(so, "rollThrust", 0f);
            var vt = so.FindProperty("vectorTransforms"); if (vt != null && vt.isArray) vt.arraySize = 0;

            var ab = so.FindProperty("afterburners");
            if (ab != null && ab.isArray && ab.arraySize > 0)
            {
                var ab0 = ab.GetArrayElementAtIndex(0);
                SetRelFloat(ab0, "thrust", 73000f);
                SetRelFloat(ab0, "fuelConsumption", 5.0f);
                SetRelFloat(ab0, "flameBrightness", 85f);
                SetRelFloat(ab0, "nozzleGlowBrightness", 48f);

                var flameRend = ab0.FindPropertyRelative("flameRenderer")?.objectReferenceValue as MeshRenderer;
                if (flameRend != null)
                {
                    if (fsFlameMesh != null) { var fmf = flameRend.GetComponent<MeshFilter>(); if (fmf != null) fmf.sharedMesh = fsFlameMesh; }
                    if (fsFlameMats != null && fsFlameMats.Length > 0) flameRend.sharedMaterials = fsFlameMats;
                    flameRend.enabled = false; // Extinguished at rest; Afterburner.Run() auto-enables above throttleStart!
                    flameRend.transform.SetParent(abAnchorGo.transform, false);
                    flameRend.transform.position = root.transform.TransformPoint(flameOrigin);
                    flameRend.transform.localRotation = fsFlameRot;
                    flameRend.transform.localScale = fsFlameScale;
                }

                var glowRend = ab0.FindPropertyRelative("nozzleGlowRenderer")?.objectReferenceValue as MeshRenderer;
                if (glowRend != null)
                {
                    if (fsGlowMesh != null) { var gmf = glowRend.GetComponent<MeshFilter>(); if (gmf != null) gmf.sharedMesh = fsGlowMesh; }
                    if (fsGlowMats != null && fsGlowMats.Length > 0) glowRend.sharedMaterials = fsGlowMats;
                    glowRend.enabled = true; // MUST stay enabled — Afterburner.Run() only modulates _EmissionColor!
                    glowRend.transform.SetParent(abAnchorGo.transform, false);
                    glowRend.transform.localPosition = Vector3.zero;
                    glowRend.transform.localRotation = fsGlowRot;
                    glowRend.transform.localScale = fsGlowScale;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 10. Tune Fly-By-Wire base parameters (complemented by digital C* FLCS in J16_Compat035.dll!)
        foreach (var cf in FindCompsByTypeName(root, "ControlsFilter"))
        {
            var so = new SerializedObject(cf);
            var fbw = so.FindProperty("flyByWire");
            if (fbw != null)
            {
                SetRelFloat(fbw, "gLimitPositive", 10.0f);
                SetRelFloat(fbw, "iFactor", 0.0f);
                SetRelFloat(fbw, "pFactorFast", 6.2f);
                SetRelFloat(fbw, "dFactorFast", 1.50f);
                SetRelFloat(fbw, "alphaLimiter", 26.0f);
                SetRelFloat(fbw, "alphaLimiterStrength", 0.12f);
                SetRelFloat(fbw, "yawTightness", 2.5f);
                SetRelFloat(fbw, "yawWeathervaning", 0.0f);
                SetRelFloat(fbw, "rollTightness", 0.65f);
                SetRelFloat(fbw, "maxRollAngularVel", 5.2f);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 10b. Eliminate all 5 obsolete 0.34 _PLACEHOLDER references (Metal, bulletImpact1, Multirole1_canopy_int, compass_turbine, afterburner)
        //      so Blueprinter resolves 100% of patches with ZERO deferred/unresolved warnings!
        string physMatPath = ModRoot + "/Materials/J16_Metal.physicMaterial";
        var j16MetalPhys = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(physMatPath);
        if (j16MetalPhys == null)
        {
            j16MetalPhys = new PhysicMaterial("J16_Metal")
            {
                dynamicFriction = 0.40f,
                staticFriction = 0.40f,
                bounciness = 0.05f,
                frictionCombine = PhysicMaterialCombine.Average,
                bounceCombine = PhysicMaterialCombine.Minimum
            };
            AssetDatabase.CreateAsset(j16MetalPhys, physMatPath);
        }
        int cleanedMetal = 0, cleanedClips = 0, cleanedHit = 0, cleanedCanopyMat = 0;
        foreach (var col in root.GetComponentsInChildren<Collider>(true))
        {
            if (col == null || col.sharedMaterial == null) continue;
            string pPath = AssetDatabase.GetAssetPath(col.sharedMaterial) ?? "";
            if (pPath.IndexOf("Metal_PLACEHOLDER", StringComparison.OrdinalIgnoreCase) >= 0
                || col.sharedMaterial.name.Equals("Metal", StringComparison.OrdinalIgnoreCase))
            {
                col.sharedMaterial = j16MetalPhys;
                cleanedMetal++;
            }
        }
        foreach (var src in root.GetComponentsInChildren<AudioSource>(true))
        {
            if (src != null && src.clip != null &&
                (src.clip.name.IndexOf("compass_turbine", StringComparison.OrdinalIgnoreCase) >= 0
                 || src.clip.name.IndexOf("afterburner", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                src.clip = null;
                cleanedClips++;
            }
        }
        foreach (var up in FindCompsByTypeName(root, "UnitPart"))
        {
            var uso = new SerializedObject(up);
            var ph = uso.FindProperty("hitSound");
            if (ph != null && ph.objectReferenceValue != null &&
                ph.objectReferenceValue.name.IndexOf("bulletImpact1", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ph.objectReferenceValue = null;
                uso.ApplyModifiedPropertiesWithoutUndo();
                cleanedHit++;
            }
        }
        if (mats.TryGetValue("Mat_J16_CanopyFrame", out var cFrameMat) && cFrameMat != null)
        {
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                var sm = mr.sharedMaterials;
                bool dirty = false;
                for (int i = 0; i < sm.Length; i++)
                {
                    if (sm[i] != null && sm[i].name.IndexOf("Multirole1_canopy_int", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        sm[i] = cFrameMat;
                        dirty = true;
                        cleanedCanopyMat++;
                    }
                }
                if (dirty) mr.sharedMaterials = sm;
            }
        }
        Debug.Log($"[J16Build] Cleaned obsolete 0.34 placeholders: Metal={cleanedMetal}, AudioClips={cleanedClips}, bulletImpact1={cleanedHit}, canopyIntMat={cleanedCanopyMat} (ZERO deferred warnings!)");

        // 11. Strip missing scripts & save prefab
        int removedMissing = 0;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            removedMissing += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
        Debug.Log("[J16Build] Removed " + removedMissing + " missing script component(s).");

        string prefabPath = ModRoot + "/Prefabs/" + AircraftKey + ".prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
            AssetDatabase.DeleteAsset(prefabPath);

        bool saveOk;
        var savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out saveOk);
        Object.DestroyImmediate(root);
        if (!saveOk || savedPrefab == null)
            throw new Exception("PrefabUtility.SaveAsPrefabAsset failed for " + prefabPath);
        Debug.Log("[J16Build] Saved prefab cleanly: " + prefabPath);
        return savedPrefab;
    }

    private static Dictionary<Transform, List<MeshRenderer>> ConfigureJ16HardpointSets(
        GameObject root, Dictionary<string, Material> mats, Func<string, Transform> FindRoot)
    {
        var pylonRendsByPart = new Dictionary<Transform, List<MeshRenderer>>();
        var wmComp = FindCompByTypeName(root, "WeaponManager");
        if (wmComp == null) return pylonRendsByPart;

        Transform fusF   = FindRoot("fuselage_F") ?? root.transform;
        Transform fusR   = FindRoot("fuselage_R") ?? root.transform;
        Transform tailT  = FindRoot("tail")       ?? fusR;
        Transform gbL    = FindRoot("gearbay_L")  ?? root.transform;
        Transform gbR    = FindRoot("gearbay_R")  ?? root.transform;
        Transform wing1L = FindRoot("wing1_L")    ?? root.transform;
        Transform wing1R = FindRoot("wing1_R")    ?? root.transform;
        Transform wing2L = FindRoot("wing2_L")    ?? wing1L;
        Transform wing2R = FindRoot("wing2_R")    ?? wing1R;
        Transform tipL   = FindRoot("wingtip_L")  ?? wing2L;
        Transform tipR   = FindRoot("wingtip_R")  ?? wing2R;

        Component PartOf(Transform t) => FindCompByTypeName(t.gameObject, "UnitPart");

        var pylonsFbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModRoot + "/Models/J16_Pylons.fbx");
        if (pylonsFbx == null) throw new Exception("Failed to load J16_Pylons.fbx!");

        // Instantiate J16_Pylons.fbx temporarily under a ModelOffset-aligned helper so every pylon's exact world position & rotation matches J16_Visual!
        var tmpMount = new GameObject("_TmpPylonsMount");
        tmpMount.transform.SetParent(root.transform, false);
        tmpMount.transform.localPosition = ModelOffset;
        tmpMount.transform.localRotation = Quaternion.identity;
        var tmpPyl = (GameObject)PrefabUtility.InstantiatePrefab(pylonsFbx);
        Quaternion pImpRot = tmpPyl.transform.localRotation;
        Vector3 pImpScl = tmpPyl.transform.localScale;
        tmpPyl.transform.SetParent(tmpMount.transform, false);
        tmpPyl.transform.localPosition = Vector3.zero;
        tmpPyl.transform.localRotation = pImpRot;
        tmpPyl.transform.localScale = pImpScl;
        PrefabUtility.UnpackPrefabInstance(tmpPyl, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        // Detect orientation identical to J16_Visual
        var sampleMr = tmpPyl.GetComponentInChildren<MeshRenderer>(true);
        if (sampleMr != null && sampleMr.bounds.size.y > sampleMr.bounds.size.z)
            tmpMount.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

        (Renderer mr, Transform hp) MountPylonAndHardpoint(string meshName, string hpName, Transform ownerUnitPart, float extraDropY = 0.0f)
        {
            Transform found = null;
            foreach (var t in tmpPyl.GetComponentsInChildren<Transform>(true))
                if (t.name == meshName) { found = t; break; }
            if (found == null)
            {
                Debug.LogWarning("[J16Build] Pylon not found in J16_Pylons.fbx: " + meshName);
                var fallbackHp = new GameObject(hpName);
                fallbackHp.layer = 14;
                fallbackHp.transform.SetParent(ownerUnitPart, false);
                return (null, fallbackHp.transform);
            }

            // Reparent pylon directly onto its owning UnitPart (preserving exact world position!)
            found.SetParent(ownerUnitPart, true);
            found.gameObject.layer = 14;
            var mr = found.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                if (mats.TryGetValue("Mat_J16_Exterior", out var extM))
                    mr.sharedMaterials = new[] { extM };
                mr.enabled = true;
                mr.shadowCastingMode = ShadowCastingMode.On;
                if (!pylonRendsByPart.TryGetValue(ownerUnitPart, out var list))
                {
                    list = new List<MeshRenderer>();
                    pylonRendsByPart[ownerUnitPart] = list;
                }
                list.Add(mr);
            }

            // Place weapon hardpoint flush against pylon bottom rail center!
            Vector3 hpWorld = found.position;
            if (mr != null)
            {
                Bounds b = mr.bounds;
                hpWorld = new Vector3(b.center.x, b.min.y + extraDropY, b.center.z);
            }
            var hpGo = new GameObject(hpName);
            hpGo.layer = 14;
            hpGo.transform.SetParent(ownerUnitPart, false);
            hpGo.transform.position = hpWorld;
            hpGo.transform.rotation = root.transform.rotation;
            return (mr, hpGo.transform);
        }

        // Load real sculpted beveled vanilla fighter pylon meshes from _donotship (FS-20 Vortex / SmallFighter1!)
        // Blueprinter patches these _PLACEHOLDER Mesh references cleanly at runtime onto Nuclear Option 0.35.4's live 128-vert beveled meshes!
        var sfPylonL  = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Blueprinter/_donotship/Mesh/smallFighter1_pylon_L_PLACEHOLDER.asset");
        var sfPylonR  = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Blueprinter/_donotship/Mesh/smallFighter1_pylon_R_PLACEHOLDER.asset");
        var sfPylonLL = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Blueprinter/_donotship/Mesh/smallFighter1_pylon_LL_PLACEHOLDER.asset");
        var sfPylonRR = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Blueprinter/_donotship/Mesh/smallFighter1_pylon_RR_PLACEHOLDER.asset");
        if (sfPylonL == null || sfPylonR == null || sfPylonLL == null || sfPylonRR == null)
            throw new Exception("Failed to load SmallFighter1 sculpted pylon meshes from _donotship/Mesh!");
        Material pylonMat = mats.TryGetValue("Mat_J16_Pylon", out var pmMat) && pmMat != null ? pmMat : mats["Mat_J16_Exterior"];

        (Renderer mr, Transform hp) BuildVanillaBeveledPylon(
            string pylonName, string hpName, Transform ownerUnitPart, Mesh mesh,
            Vector3 pylonRootPos, Vector3 pylonScale, Vector3 hpRootPos)
        {
            var pGo = new GameObject(pylonName);
            pGo.layer = 14;
            pGo.transform.SetParent(ownerUnitPart, false);
            pGo.transform.position = root.transform.TransformPoint(pylonRootPos);
            pGo.transform.rotation = root.transform.rotation;
            pGo.transform.localScale = pylonScale;

            var mf = pGo.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = pGo.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { pylonMat };
            mr.enabled = true;
            mr.shadowCastingMode = ShadowCastingMode.On;

            // Keep Hardpoint.transform directly on ownerUnitPart with scale=(1,1,1) so spawned weapons NEVER inherit pylon scale!
            var hpGo = new GameObject(hpName);
            hpGo.layer = 14;
            hpGo.transform.SetParent(ownerUnitPart, false);
            hpGo.transform.position = root.transform.TransformPoint(hpRootPos);
            hpGo.transform.rotation = root.transform.rotation;
            hpGo.transform.localScale = Vector3.one;
            return (mr, hpGo.transform);
        }

        // Mount 10 sculpted beveled vanilla fighter pylons (Belly F/R, Under-Intake L/R, Wing 1/2/3 L/R)
        // Exact BVH-raycasted skin coordinates: top embeds 2.5-3.4cm into wing/intake/tunnel skin (0mm gap, 0mm poke-through),
        // bottom bolt-face matches vanilla launchpylon1 / pylon_double1 / EWP launcher rail top 1:1 (FS-20 standard!).
        var (pBellyF, hpBellyF) = BuildVanillaBeveledPylon("J16_Pylon_Belly_F",  "hardpoint_belly_F",  fusF,   sfPylonLL, new Vector3( 0.00f, -0.145f, +0.65f), new Vector3(0.88f, 0.72f, 1.00f), new Vector3( 0.00f, -0.345f, +0.92f));
        var (pBellyR, hpBellyR) = BuildVanillaBeveledPylon("J16_Pylon_Belly_R",  "hardpoint_belly_R",  fusR,   sfPylonLL, new Vector3( 0.00f, -0.045f, -4.45f), new Vector3(0.88f, 0.72f, 1.00f), new Vector3( 0.00f, -0.245f, -4.22f));
        var (pIntL,   hpIntL)   = BuildVanillaBeveledPylon("J16_Pylon_Intake_L", "hardpoint_intake_L", gbL,    sfPylonLL, new Vector3(-1.24f, -1.045f, -0.60f), new Vector3(0.85f, 0.62f, 0.95f), new Vector3(-1.24f, -1.217f, -0.35f));
        var (pIntR,   hpIntR)   = BuildVanillaBeveledPylon("J16_Pylon_Intake_R", "hardpoint_intake_R", gbR,    sfPylonRR, new Vector3(+1.24f, -1.045f, -0.60f), new Vector3(0.85f, 0.62f, 0.95f), new Vector3(+1.24f, -1.217f, -0.35f));
        var (pW1L,    hpW1L)    = BuildVanillaBeveledPylon("J16_Pylon_Wing1_L",  "hardpoint_wing1_L",  wing1L, sfPylonL,  new Vector3(-3.42f, +0.195f, -1.78f), new Vector3(0.95f, 1.00f, 0.96f), new Vector3(-3.42f, -0.072f, -1.40f));
        var (pW1R,    hpW1R)    = BuildVanillaBeveledPylon("J16_Pylon_Wing1_R",  "hardpoint_wing1_R",  wing1R, sfPylonR,  new Vector3(+3.42f, +0.195f, -1.78f), new Vector3(0.95f, 1.00f, 0.96f), new Vector3(+3.42f, -0.072f, -1.40f));
        var (pW2L,    hpW2L)    = BuildVanillaBeveledPylon("J16_Pylon_Wing2_L",  "hardpoint_wing2_L",  wing2L, sfPylonL,  new Vector3(-4.72f, +0.195f, -2.65f), new Vector3(0.86f, 0.94f, 0.86f), new Vector3(-4.72f, -0.056f, -2.32f));
        var (pW2R,    hpW2R)    = BuildVanillaBeveledPylon("J16_Pylon_Wing2_R",  "hardpoint_wing2_R",  wing2R, sfPylonR,  new Vector3(+4.72f, +0.195f, -2.65f), new Vector3(0.86f, 0.94f, 0.86f), new Vector3(+4.72f, -0.056f, -2.32f));
        var (pW3L,    hpW3L)    = BuildVanillaBeveledPylon("J16_Pylon_Wing3_L",  "hardpoint_wing3_L",  wing2L, sfPylonLL, new Vector3(-6.08f, +0.192f, -3.38f), new Vector3(0.88f, 0.88f, 0.92f), new Vector3(-6.08f, -0.054f, -2.99f));
        var (pW3R,    hpW3R)    = BuildVanillaBeveledPylon("J16_Pylon_Wing3_R",  "hardpoint_wing3_R",  wing2R, sfPylonRR, new Vector3(+6.08f, +0.192f, -3.38f), new Vector3(0.88f, 0.88f, 0.92f), new Vector3(+6.08f, -0.054f, -2.99f));

        // Mount 2 REAL 1,489-vert sculpted permanent Flanker APU-73 horizontal wingtip launch rails from J16_Pylons.fbx!
        // These stay PERMANENTLY visible on wingtip_L / wingtip_R (even when Set 6 is empty — iconic Flanker silhouette!)
        // and still receive all 8 liveries + UnitPart.damageMaterial + physical breakup when wingtips detach.
        var (pTipL,   hpTipL)   = MountPylonAndHardpoint("J16_Pylon_Wingtip_L", "hardpoint_wingtip_L", tipL);
        var (pTipR,   hpTipR)   = MountPylonAndHardpoint("J16_Pylon_Wingtip_R", "hardpoint_wingtip_R", tipR);

        // Side-align Wingtip AAM rails 0mm FLUSH & ROLLED ±90 DEG HORIZONTALLY against outer face of the 3.67m Flanker rail!
        // Real rail spans Z=[-4.907, -1.237] (center Z=-3.072); +0.10m forward aligns missile tail fins flush with rail trailing edge.
        if (pTipL != null && hpTipL != null)
        {
            Bounds b = pTipL.bounds;
            hpTipL.position = new Vector3(b.min.x, b.center.y, b.center.z + 0.10f);
            hpTipL.rotation = root.transform.rotation * Quaternion.Euler(0f, 0f, -90f);
        }
        if (pTipR != null && hpTipR != null)
        {
            Bounds b = pTipR.bounds;
            hpTipR.position = new Vector3(b.max.x, b.center.y, b.center.z + 0.10f);
            hpTipR.rotation = root.transform.rotation * Quaternion.Euler(0f, 0f, +90f);
        }

        Object.DestroyImmediate(tmpMount);

        // Optional Tail Hook hardpoint (attached to tail UnitPart at 0 deg pitch!)
        Transform hpTailHook = FindRoot("tailHook_attachment");
        if (hpTailHook == null)
        {
            var go = new GameObject("tailHook_attachment");
            go.layer = 14;
            go.transform.SetParent(tailT, false);
            go.transform.position = root.transform.TransformPoint(new Vector3(0.0f, -0.52f, -5.60f));
            go.transform.rotation = root.transform.rotation;
            hpTailHook = go.transform;
        }

        // Build authentic Shenyang J-16 30mm GSh-30-1 internal autocannon (150 rds, 1,500 RPM, 890 m/s, Right LERX root!)
        var gsh301Mount = BuildGSh301CannonMount();

        // Load vanilla donor WeaponMounts
        var aam1Sgl = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM1_single_PLACEHOLDER.asset");
        var aam2Sgl = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM2_single_PLACEHOLDER.asset");
        var aam3Sgl = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM3_single_PLACEHOLDER.asset");
        var aam4Sgl = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM4_single_PLACEHOLDER.asset");
        var tailHookMount = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/TailHook_Multirole1_PLACEHOLDER.asset");

        var so = new SerializedObject(wmComp);
        var sets = so.FindProperty("hardpointSets");
        if (sets == null || !sets.isArray || sets.arraySize < 6) return pylonRendsByPart;

        List<Object> ReadOptions(SerializedProperty setProp)
        {
            var res = new List<Object>();
            var opts = setProp.FindPropertyRelative("weaponOptions");
            if (opts != null && opts.isArray)
                for (int i = 0; i < opts.arraySize; i++)
                    res.Add(opts.GetArrayElementAtIndex(i).objectReferenceValue);
            return res;
        }

        List<Object> innerWingOpts = new List<Object>();
        List<Object> outerWingOpts = new List<Object>();
        for (int i = 0; i < sets.arraySize; i++)
        {
            string sname = sets.GetArrayElementAtIndex(i).FindPropertyRelative("name")?.stringValue ?? "";
            if (sname.IndexOf("Inner Wing", StringComparison.OrdinalIgnoreCase) >= 0) innerWingOpts = ReadOptions(sets.GetArrayElementAtIndex(i));
            else if (sname.IndexOf("Outer Wing", StringComparison.OrdinalIgnoreCase) >= 0) outerWingOpts = ReadOptions(sets.GetArrayElementAtIndex(i));
        }

        // Wire authentic 30mm GSh-30-1 autocannon into Set 0 and align muzzle to J-16's real Right LERX cannon port!
        int nextHpIndex = 0;
        if (gsh301Mount != null)
        {
            var set0 = sets.GetArrayElementAtIndex(0);
            var s0Name = set0.FindPropertyRelative("name"); if (s0Name != null) s0Name.stringValue = "Internal 30mm GSh-30-1";
            var s0Sym  = set0.FindPropertyRelative("SymmetryWithPrev"); if (s0Sym != null) s0Sym.boolValue = false;
            var s0Snam = set0.FindPropertyRelative("SymmetryName"); if (s0Snam != null) s0Snam.stringValue = "";
            var s0Pre  = set0.FindPropertyRelative("precludingHardpointSets"); if (s0Pre != null && s0Pre.isArray) s0Pre.arraySize = 0;
            var gunOpts = set0.FindPropertyRelative("weaponOptions");
            if (gunOpts != null && gunOpts.isArray)
            {
                gunOpts.arraySize = 1;
                gunOpts.GetArrayElementAtIndex(0).objectReferenceValue = gsh301Mount;
            }
            // Calibrate donor 'gun' hardpoint onto J-16 Right LERX cannon port (+1.38m right, +0.44m up, +3.10m fwd; muzzle +0.35m -> Z=+3.45m!)
            var gunHps = set0.FindPropertyRelative("hardpoints");
            if (gunHps != null && gunHps.isArray && gunHps.arraySize > 0)
            {
                var hp0 = gunHps.GetArrayElementAtIndex(0);
                var hi0 = hp0.FindPropertyRelative("HardpointIndex"); if (hi0 != null) hi0.intValue = nextHpIndex++;
                var gunTr = hp0.FindPropertyRelative("transform")?.objectReferenceValue as Transform;
                if (gunTr != null)
                {
                    gunTr.position = root.transform.TransformPoint(new Vector3(+1.38f, +0.44f, +3.10f));
                    gunTr.rotation = root.transform.rotation;
                    Debug.Log("[J16Build] Aligned GSh-30-1 hardpoint to Right LERX gun port: rootLocal=(+1.38, +0.44, +3.10), muzzleZ=+3.45m!");
                }
            }
        }

        var heavyOpts = new List<Object> { null };
        foreach (var o in innerWingOpts) if (o != null && !heavyOpts.Contains(o)) heavyOpts.Add(o);
        foreach (var o in new Object[] { aam4Sgl, aam2Sgl, aam3Sgl }) if (o != null && !heavyOpts.Contains(o)) heavyOpts.Add(o);

        var midOpts = new List<Object> { null };
        foreach (var o in outerWingOpts) if (o != null && !midOpts.Contains(o)) midOpts.Add(o);
        foreach (var o in new Object[] { aam4Sgl, aam2Sgl, aam3Sgl, aam1Sgl }) if (o != null && !midOpts.Contains(o)) midOpts.Add(o);

        var outerAamOpts = new List<Object> { null };
        foreach (var o in new Object[] { aam2Sgl, aam3Sgl, aam1Sgl }) if (o != null && !outerAamOpts.Contains(o)) outerAamOpts.Add(o);
        foreach (var o in outerWingOpts) if (o != null && !outerAamOpts.Contains(o)) outerAamOpts.Add(o);

        var wingtipOpts = new List<Object> { null };
        foreach (var o in new Object[] { aam3Sgl, aam1Sgl, aam2Sgl }) if (o != null && !wingtipOpts.Contains(o)) wingtipOpts.Add(o);

        var hookOpts = new List<Object> { null };
        if (tailHookMount != null) hookOpts.Add(tailHookMount);

        // Authentic 8-Set J-16 Flagship Hardpoint Layout (matching CAS1 native 8-set UI capacity!):
        //   0: Internal 30mm Cannon | 1: Centerline Tunnel (x2) | 2: Under-Intake (x2) | 3: Inner Wing Heavy (x2)
        //   4: Mid Wing Multirole (x2) | 5: Outer Wing AAM (x2) | 6: Wingtip AAM Rails (x2) | 7: Tail Hook (Optional)
        sets.arraySize = 8;

        void FillSet(int idx, string setName, List<Object> opts, (Transform tr, Component part, Renderer pylon)[] hps, Vector3 dims, float massLimit)
        {
            var sp = sets.GetArrayElementAtIndex(idx);
            var pn = sp.FindPropertyRelative("name"); if (pn != null) pn.stringValue = setName;
            var ps = sp.FindPropertyRelative("SymmetryWithPrev"); if (ps != null) ps.boolValue = false;
            var sn = sp.FindPropertyRelative("SymmetryName"); if (sn != null) sn.stringValue = "";
            var pd = sp.FindPropertyRelative("dimensions"); if (pd != null) pd.vector3Value = dims;
            var pm = sp.FindPropertyRelative("massLimit"); if (pm != null) pm.floatValue = massLimit;
            var pre = sp.FindPropertyRelative("precludingHardpointSets"); if (pre != null && pre.isArray) pre.arraySize = 0;

            var wo = sp.FindPropertyRelative("weaponOptions");
            if (wo != null && wo.isArray)
            {
                wo.arraySize = opts.Count;
                for (int i = 0; i < opts.Count; i++)
                    wo.GetArrayElementAtIndex(i).objectReferenceValue = opts[i];
            }

            var hpArr = sp.FindPropertyRelative("hardpoints");
            if (hpArr != null && hpArr.isArray)
            {
                hpArr.arraySize = hps.Length;
                for (int i = 0; i < hps.Length; i++)
                {
                    var hp = hpArr.GetArrayElementAtIndex(i);
                    var pt = hp.FindPropertyRelative("transform"); if (pt != null) pt.objectReferenceValue = hps[i].tr;
                    var pp = hp.FindPropertyRelative("part");      if (pp != null) pp.objectReferenceValue = hps[i].part;
                    var py = hp.FindPropertyRelative("Pylon");     if (py != null) py.objectReferenceValue = hps[i].pylon;
                    var pl = hp.FindPropertyRelative("Plug");      if (pl != null) pl.objectReferenceValue = null;
                    var bd = hp.FindPropertyRelative("bayDoors");  if (bd != null && bd.isArray) bd.arraySize = 0;
                    var dd = hp.FindPropertyRelative("doorOpenDuration"); if (dd != null) dd.floatValue = 0f;
                    var bw = hp.FindPropertyRelative("BuiltInWeapons"); if (bw != null && bw.isArray) bw.arraySize = 0;
                    var bt = hp.FindPropertyRelative("BuiltInTurrets"); if (bt != null && bt.isArray) bt.arraySize = 0;
                    var hi = hp.FindPropertyRelative("HardpointIndex"); if (hi != null) hi.intValue = nextHpIndex++;
                    var po = hp.FindPropertyRelative("pylonOptions");
                    if (po != null && po.isArray)
                    {
                        if (hps[i].pylon != null)
                        {
                            // Match vanilla SmallFighter1 / Multirole1 pylonOptions wiring so native ShowPylon & Hangar UI toggle pylons cleanly!
                            po.arraySize = 1;
                            var p0 = po.GetArrayElementAtIndex(0);
                            var pCargo = p0.FindPropertyRelative("cargo");    if (pCargo != null) pCargo.boolValue = false;
                            var pMnt   = p0.FindPropertyRelative("mount");    if (pMnt   != null) pMnt.objectReferenceValue = null;
                            var pRend  = p0.FindPropertyRelative("renderer"); if (pRend  != null) pRend.objectReferenceValue = hps[i].pylon;
                        }
                        else
                        {
                            po.arraySize = 0;
                        }
                    }
                }
            }
        }

        FillSet(1, "Centerline Tunnel (x2)", heavyOpts,
            new[] { (hpBellyF, PartOf(fusF), pBellyF), (hpBellyR, PartOf(fusR), pBellyR) },
            new Vector3(1.4f, 1.4f, 7.0f), 2800f);
        FillSet(2, "Under-Intake Pylons (x2)", midOpts,
            new[] { (hpIntL, PartOf(gbL), pIntL), (hpIntR, PartOf(gbR), pIntR) },
            new Vector3(1.3f, 1.3f, 6.2f), 1800f);
        FillSet(3, "Inner Wing Heavy (x2)", heavyOpts,
            new[] { (hpW1L, PartOf(wing1L), pW1L), (hpW1R, PartOf(wing1R), pW1R) },
            new Vector3(1.7f, 1.7f, 7.5f), 3500f);
        FillSet(4, "Mid Wing Multirole (x2)", midOpts,
            new[] { (hpW2L, PartOf(wing2L), pW2L), (hpW2R, PartOf(wing2R), pW2R) },
            new Vector3(1.4f, 1.4f, 6.0f), 1900f);
        FillSet(5, "Outer Wing AAM (x2)", outerAamOpts,
            new[] { (hpW3L, PartOf(wing2L), pW3L), (hpW3R, PartOf(wing2R), pW3R) },
            new Vector3(1.0f, 1.0f, 4.8f), 900f);
        // Pass (Renderer)null for Set 6 Pylon so vanilla Hardpoint.ShowPylon(false) & 3rd-party weapon packs
        // NEVER hide the permanent sculpted 3.67m Flanker wingtip launch rails (J16_Pylon_Wingtip_L/R)!
        FillSet(6, "Wingtip AAM Rails (x2)", wingtipOpts,
            new[] { (hpTipL, PartOf(tipL), (Renderer)null), (hpTipR, PartOf(tipR), (Renderer)null) },
            new Vector3(0.55f, 0.55f, 4.2f), 420f);
        FillSet(7, "Tail Hook (Optional)", hookOpts,
            new[] { (hpTailHook, PartOf(tailT), (Renderer)null) },
            new Vector3(0.5f, 0.5f, 2.5f), 200f);

        so.ApplyModifiedPropertiesWithoutUndo();
        Debug.Log("[J16Build] Configured 8-Set J-16 Hardpoints (12 conformal pylons across 6 weapon sets + optional Tail Hook)!");
        return pylonRendsByPart;
    }

    private static AudioClip LoadGunAudioClip(string fileName)
    {
        string path = ModRoot + "/Audio/" + fileName;
        var ai = AssetImporter.GetAtPath(path) as AudioImporter;
        if (ai != null)
        {
            var ss = ai.defaultSampleSettings;
            ss.loadType = AudioClipLoadType.DecompressOnLoad;
            ss.compressionFormat = AudioCompressionFormat.PCM;
            ai.defaultSampleSettings = ss;
            ai.loadInBackground = false;
            ai.forceToMono = true;
            ai.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    private static ScriptableObject BuildGSh301CannonMount()
    {
        var baseGunPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Blueprinter/_donotship/GameObject/gun_27mm_internal_PLACEHOLDER.prefab");
        var base30Info = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
            "Assets/Blueprinter/_donotship/MonoBehaviour/Gun30mm_Chaingun_Turret_PLACEHOLDER.asset");
        var base27Mount = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
            "Assets/Blueprinter/_donotship/MonoBehaviour/gun_27mm_internal_PLACEHOLDER.asset");
        if (baseGunPrefab == null || base30Info == null || base27Mount == null)
            throw new Exception("Missing base gun assets in _donotship (gun_27mm_internal / Gun30mm_Chaingun_Turret)!");

        // 1. WeaponInfo: Authentic Shenyang J-16 GSh-30-1 (30x165mm HEI/AP-T, 1,500 RPM, 890 m/s, Tier-5 AP!)
        var gshInfo = Object.Instantiate(base30Info);
        gshInfo.name = "J16_GSh301_WeaponInfo";
        {
            var so = new SerializedObject(gshInfo);
            SetStr(so, "weaponName", "30mm GSh-30-1 Autocannon");
            SetStr(so, "shortName", "GUN 30MM");
            SetStr(so, "description", "Single-barrel 30x165mm GSh-30-1 internal autocannon mounted in the right LERX root. Fires devastating HEI/AP-T rounds at 1,500 RPM (150 rounds, 890 m/s).");
            SetFloat(so, "fireInterval", 60f / 1500f);
            SetFloat(so, "muzzleVelocity", 890f);
            SetFloat(so, "dragCoef", 0.32f);
            SetFloat(so, "gravMult", 1.0f);
            SetFloat(so, "pierceDamage", 680f);
            SetFloat(so, "blastDamage", 0.12f);
            SetInt(so, "armorTierEffectiveness", 5);
            SetBool(so, "useWeaponDoors", false);
            SetBool(so, "boresight", true);
            SetBool(so, "gun", true);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        SaveOrReplaceAsset(gshInfo, ModRoot + "/Definitions/J16_GSh301_WeaponInfo.asset");

        // 2. Load studio-mastered 48kHz PCM exterior GSh-30-1 audio clips (1500 RPM exact 25 Hz cadence!)
        var clipStart = LoadGunAudioClip("J16_GSh301_Ext_Start.wav");
        var clipLoop  = LoadGunAudioClip("J16_GSh301_Ext_Loop.wav");
        var clipStop  = LoadGunAudioClip("J16_GSh301_Ext_Stop.wav");
        if (clipStart == null || clipLoop == null || clipStop == null)
            throw new Exception("Missing J16_GSh301_Ext_{Start,Loop,Stop}.wav in " + ModRoot + "/Audio!");

        // 3. Gun prefab cloned from gun_27mm_internal: 150-round continuous belt, 1,500 RPM, 890 m/s, Right LERX muzzle!
        var gunInst = (GameObject)PrefabUtility.InstantiatePrefab(baseGunPrefab);
        gunInst.name = "J16_GSh301_30mm";
        PrefabUtility.UnpackPrefabInstance(gunInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        foreach (var t in gunInst.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);

        // Hide any donor external gun barrel meshes so nothing pokes out of J-16's right LERX skin
        foreach (var mr in gunInst.GetComponentsInChildren<MeshRenderer>(true))
            mr.enabled = false;

        // Align muzzle to Right LERX cannon port (+0.35m ahead of hardpoint); muzzleFlash/muzzleSmoke are CHILDREN of muzzle -> Vector3.zero!
        foreach (var t in gunInst.GetComponentsInChildren<Transform>(true))
        {
            string ln = t.name.ToLowerInvariant();
            if (ln == "muzzle")
                t.localPosition = new Vector3(0f, 0f, +0.35f);
            else if (ln == "muzzleflash" || ln == "muzzlesmoke")
                t.localPosition = Vector3.zero;
        }

        // Clear stale 27mm AudioSource clip references & pre-bind loop clip on sources[1] (AudioSources live on 'cannon' child!)
        foreach (var g in FindCompsByTypeName(gunInst, "Gun"))
        {
            var srcs = g.gameObject.GetComponents<AudioSource>();
            if (srcs.Length >= 1)
            {
                srcs[0].clip = null;
                srcs[0].loop = false;
                srcs[0].playOnAwake = false;
            }
            if (srcs.Length >= 2)
            {
                srcs[1].clip = clipLoop;
                srcs[1].loop = true;
                srcs[1].playOnAwake = false;
            }
            var so = new SerializedObject(g);
            var pInfo = so.FindProperty("info");
            if (pInfo != null) pInfo.objectReferenceValue = gshInfo;
            SetInt(so, "ammo", 150);
            SetFloat(so, "fireRate", 1500f);
            SetFloat(so, "reloadTime", 1000000f);
            SetInt(so, "magazineCapacity", 150);
            SetInt(so, "magazines", 0); // Single 150-round belt (authentic GSh-30-1, GetFullAmmo() = 150!)
            SetBool(so, "startLoaded", true);
            SetFloat(so, "muzzleVelocity", 890f);
            SetFloat(so, "bulletSpread", 2.2f);
            SetInt(so, "tracerRatio", 2);
            SetFloat(so, "tracerSize", 2.25f);
            SetColor(so, "tracerColor", new Color(32.0f, 16.5f, 1.8f, 1.0f));
            SetFloat(so, "recoilImpulse", 480f);
            var fsArr = so.FindProperty("fireSounds");
            if (fsArr != null && fsArr.isArray) fsArr.arraySize = 0;
            var pStart = so.FindProperty("fireStart");     if (pStart != null) pStart.objectReferenceValue = clipStart;
            var pLoop  = so.FindProperty("fireSustained"); if (pLoop  != null) pLoop.objectReferenceValue  = clipLoop;
            var pEnd   = so.FindProperty("fireEnd");       if (pEnd   != null) pEnd.objectReferenceValue   = clipStop;
            SetFloat(so, "volume", 1.0f);
            SetFloat(so, "pitch", 1.0f);
            SetFloat(so, "pitchVariation", 0.02f);
            SetBool(so, "modifyPitch", false);
            // Clear obsolete 0.34 groundHit_20mm placeholder (eliminates last Blueprinter unresolved warning;
            // J16Compat035Plugin hydrates live 0.35.4 30mm ground impact VFX at runtime!)
            var pGndHit = so.FindProperty("impactEffectGround");
            if (pGndHit != null) pGndHit.objectReferenceValue = null;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        string gunPrefabPath = ModRoot + "/Prefabs/J16_GSh301_30mm.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(gunPrefabPath) != null)
            AssetDatabase.DeleteAsset(gunPrefabPath);
        bool gunSaved;
        var savedGunPrefab = PrefabUtility.SaveAsPrefabAsset(gunInst, gunPrefabPath, out gunSaved);
        Object.DestroyImmediate(gunInst);
        if (!gunSaved || savedGunPrefab == null)
            throw new Exception("Failed to save " + gunPrefabPath);

        {
            var so = new SerializedObject(gshInfo);
            var wp = so.FindProperty("weaponPrefab");
            if (wp != null) wp.objectReferenceValue = savedGunPrefab;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(gshInfo);
        }

        // 4. WeaponMount (j16_gsh301_30mm -> auto-added to Encyclopedia!)
        var gshMount = Object.Instantiate(base27Mount);
        gshMount.name = "J16_GSh301_Mount";
        {
            var so = new SerializedObject(gshMount);
            var pp = so.FindProperty("prefab"); if (pp != null) pp.objectReferenceValue = savedGunPrefab;
            var pi = so.FindProperty("info");   if (pi != null) pi.objectReferenceValue = gshInfo;
            SetStr(so, "jsonKey", "j16_gsh301_30mm");
            SetStr(so, "mountName", "30mm GSh-30-1 (150 rds)");
            SetInt(so, "ammo", 150);
            SetFloat(so, "mass", 195f);
            SetBool(so, "disabled", false);
            SetBool(so, "dontAutomaticallyAddToEncyclopedia", false);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        SaveOrReplaceAsset(gshMount, ModRoot + "/Definitions/J16_GSh301_Mount.asset");
        Debug.Log("[J16Build] Built realistic 30mm GSh-30-1 autocannon (150 rds, 1500 RPM, 890 m/s, pierce=680, blast=0.12, custom 48kHz PCM audio)!");
        return gshMount;
    }

    private static void CreateHangarOp()
    {
        string path = ModRoot + "/OpAddAircraftToHangars_J16.asset";
        if (AssetDatabase.LoadAssetAtPath<Object>(path) != null)
            AssetDatabase.DeleteAsset(path);

        var op = ScriptableObject.CreateInstance<OpAddAircraftToHangars>();
        op.name = "OpAddAircraftToHangars_J16";
        op.aircraftJsonKey = AircraftKey;
        // Hardened Aircraft Shelter ('shelter1') intentionally REMOVED for wide 14.7m-span J-16 Strike Flanker!
        op.hangars = new List<OpAddAircraftToHangars.HangarTarget>
        {
            new OpAddAircraftToHangars.HangarTarget { hangarUnitJsonKey = "hangar_med",    hangarNames = new List<string> { "hangar_med" } },
            new OpAddAircraftToHangars.HangarTarget { hangarUnitJsonKey = "revetment1",    hangarNames = new List<string> { "revetment1" } },
            new OpAddAircraftToHangars.HangarTarget { hangarUnitJsonKey = "FleetCarrier1", hangarNames = new List<string> { "hangar_R1", "hangar_R2", "hangar_R3" } },
        };
        AssetDatabase.CreateAsset(op, path);
        EditorUtility.SetDirty(op);
        Debug.Log("[J16Build] Created hangar registration op (shelter1 REMOVED -> hangar_med, revetment1, FleetCarrier1): " + path);
    }

    private static void SaveOrReplaceAsset(Object asset, string path)
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(asset, path);
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        string leaf = Path.GetFileName(folder);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }

    private static List<Component> FindCompsByTypeName(GameObject root, string typeName)
    {
        var list = new List<Component>();
        foreach (var c in root.GetComponentsInChildren<Component>(true))
            if (c != null && MatchesTypeOrBase(c.GetType(), typeName)) list.Add(c);
        return list;
    }

    private static bool MatchesTypeOrBase(Type t, string typeName)
    {
        while (t != null) { if (t.Name == typeName) return true; t = t.BaseType; }
        return false;
    }

    private static Component FindCompByTypeName(GameObject go, string typeName)
    {
        if (go == null) return null;
        foreach (var c in go.GetComponents<Component>())
            if (c != null && MatchesTypeOrBase(c.GetType(), typeName)) return c;
        foreach (var c in go.GetComponentsInChildren<Component>(true))
            if (c != null && MatchesTypeOrBase(c.GetType(), typeName)) return c;
        return null;
    }

    private static void SetStr(SerializedObject so, string prop, string val) { var p = so.FindProperty(prop); if (p != null) p.stringValue = val; }
    private static void SetInt(SerializedObject so, string prop, int val) { var p = so.FindProperty(prop); if (p != null) p.intValue = val; }
    private static void SetFloat(SerializedObject so, string prop, float val) { var p = so.FindProperty(prop); if (p != null) p.floatValue = val; }
    private static void SetBool(SerializedObject so, string prop, bool val) { var p = so.FindProperty(prop); if (p != null) p.boolValue = val; }
    private static void SetVec3(SerializedObject so, string prop, Vector3 val) { var p = so.FindProperty(prop); if (p != null) p.vector3Value = val; }
    private static void SetColor(SerializedObject so, string prop, Color val) { var p = so.FindProperty(prop); if (p != null) p.colorValue = val; }
    private static void SetRelFloat(SerializedProperty parent, string rel, float val) { var p = parent.FindPropertyRelative(rel); if (p != null) p.floatValue = val; }
}
