using System;
using System.Collections.Generic;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using LeTai.Asset.TranslucentImage;
using MagicaCloth2;
using TMPro;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Events;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[assembly: TargetFramework(".NETCoreApp,Version=v6.0", FrameworkDisplayName = ".NET 6.0")]

namespace VramOptimizer
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class VramOptimizerPlugin : BasePlugin
    {
        public const string PluginGuid = "local.novicesuccubus.vram_optimizer";
        public const string PluginName = "VramOptimizer";
        public const string PluginVersion = "1.3.0";

        internal static ManualLogSource LogSource;

        // [Textures]
        internal static ConfigEntry<int> TextureMipmapLimit;
        internal static ConfigEntry<bool> EnableStreamingMipmaps;
        internal static ConfigEntry<float> StreamingMemoryBudgetMB;
        internal static ConfigEntry<bool> DiscardUnusedMips;

        // [Graphics]
        internal static ConfigEntry<int> OverrideAntiAliasing;
        internal static ConfigEntry<int> OverrideShadowResolution;
        internal static ConfigEntry<int> OverrideShadowCascades;
        internal static ConfigEntry<float> OverrideShadowDistance;
        internal static ConfigEntry<float> OverrideLodBias;
        internal static ConfigEntry<bool> DisableMainCameraHDR;
        internal static ConfigEntry<int> TranslucentImageDownsample;

        // [SceneObjects]
        internal static ConfigEntry<bool> OptimizeRealtimeReflectionProbes;
        internal static ConfigEntry<bool> DisableRealtimeReflectionProbes;
        internal static ConfigEntry<bool> OptimizeSidePortraitCamera;
        internal static ConfigEntry<int> SidePortraitMaxHeight;
        internal static ConfigEntry<bool> DownsampleLargeLightmaps;
        internal static ConfigEntry<int> LightmapMaxResolution;
        internal static ConfigEntry<bool> DownsampleLargeSkybox;
        internal static ConfigEntry<int> SkyboxMaxResolution;
        internal static ConfigEntry<bool> SkyboxUseLdrWhenHdrDisabled;
        internal static ConfigEntry<int> TerrainBaseMapResolution;

        // [MemoryAndBundles]
        internal static ConfigEntry<int> MaxPinnedDressBundles;
        internal static ConfigEntry<bool> ReleaseDressPinsOnSceneChange;
        internal static ConfigEntry<bool> PruneUnusedSpriteCacheOnSceneChange;
        internal static ConfigEntry<bool> UnloadIdleAudioClips;
        internal static ConfigEntry<bool> UnloadUnusedAssetsOnSceneChange;
        internal static ConfigEntry<bool> TrimProcessWorkingSet;
        internal static ConfigEntry<float> CleanupCooldownSeconds;

        // [Fonts]
        internal static ConfigEntry<bool> DeduplicateStaticFontAtlases;
        internal static ConfigEntry<bool> DeduplicateDynamicFontAssets;
        internal static ConfigEntry<bool> MergeBloatedDynamicFonts;
        internal static ConfigEntry<float> FontDedupIntervalSeconds;
        internal static ConfigEntry<bool> OptimizeDynamicFontAtlases;
        internal static ConfigEntry<int> MaxDynamicFontAtlasSize;
        internal static ConfigEntry<bool> ClearDynamicFontsOnSceneChange;

        // [HotkeysAndDebug]
        internal static ConfigEntry<int> LogStatsHotkeyVk;
        internal static ConfigEntry<int> ForceCleanupHotkeyVk;
        internal static ConfigEntry<bool> ShowOverlayOnStartup;
        internal static ConfigEntry<float> OverlaySampleIntervalSeconds;
        internal static ConfigEntry<float> TopTexturesRefreshSeconds;
        internal static ConfigEntry<bool> VerboseLog;

        // [Performance]
        internal static ConfigEntry<bool> OptimizeDynamicBones;
        internal static ConfigEntry<float> DynamicBoneUpdateRate;
        internal static ConfigEntry<float> DynamicBoneCullDistance;
        internal static ConfigEntry<int> MagicaClothSimulationFrequency;
        internal static ConfigEntry<int> OverrideSkinWeights;
        internal static ConfigEntry<bool> CullOffscreenNpcAnimators;
        internal static ConfigEntry<float> TranslucentImageMaxUpdateRate;
        internal static ConfigEntry<bool> DisableExpensivePostEffects;
        internal static ConfigEntry<bool> DisableSidePortraitPostProcess;
        internal static ConfigEntry<float> TerrainHeightmapPixelError;
        internal static ConfigEntry<float> TerrainDetailDistance;
        internal static ConfigEntry<bool> DisableTerrainShadows;
        internal static ConfigEntry<float> FoliageMaxGrassDistance;
        internal static ConfigEntry<int> AsyncUploadTimeSliceMs;
        internal static ConfigEntry<int> AsyncUploadBufferSizeMB;
        internal static ConfigEntry<bool> DisableSoftParticles;
        internal static ConfigEntry<int> OverridePixelLightCount;

        private Harmony _harmony;

        public override void Load()
        {
            LogSource = Log;

            // [Textures]
            TextureMipmapLimit = Config.Bind(
                "Textures",
                "TextureMipmapLimit",
                1,
                "全局贴图分辨率降级：-1=沿用游戏设置，0=全分辨率，1=半分辨率(省约75%贴图显存，推荐)，2=1/4分辨率(省约93%)，3=1/8分辨率。"
            );
            EnableStreamingMipmaps = Config.Bind(
                "Textures",
                "EnableStreamingMipmaps",
                true,
                "确保启用 Unity Texture Streaming，并丢弃未使用的 Mipmap。"
            );
            StreamingMemoryBudgetMB = Config.Bind(
                "Textures",
                "StreamingMemoryBudgetMB",
                384f,
                "Texture Streaming 显存预算（MB）。"
            );
            DiscardUnusedMips = Config.Bind(
                "Textures",
                "DiscardUnusedMips",
                true,
                "开启 Texture.streamingTextureDiscardUnusedMips，及时丢弃未用 Mip。"
            );

            // [Graphics]
            OverrideAntiAliasing = Config.Bind(
                "Graphics",
                "OverrideAntiAliasing",
                0,
                "覆盖 MSAA 抗锯齿：-1=沿用游戏设置，0=关闭(推荐，显著降低 HDR 缓冲显存)，2=2x，4=4x。"
            );
            OverrideShadowResolution = Config.Bind(
                "Graphics",
                "OverrideShadowResolution",
                0,
                "覆盖阴影分辨率：-1=沿用游戏设置，0=Low(v1.2.0 推荐)，1=Medium，2=High，3=VeryHigh。"
            );
            OverrideShadowCascades = Config.Bind(
                "Graphics",
                "OverrideShadowCascades",
                0,
                "覆盖阴影级联数：-1=沿用游戏设置，0(单级联，v1.2.0 推荐)/2/4（Ultra 默认为 4）。"
            );
            OverrideShadowDistance = Config.Bind(
                "Graphics",
                "OverrideShadowDistance",
                60f,
                "覆盖阴影渲染距离：-1=沿用游戏设置（Ultra 默认为 150）。"
            );
            OverrideLodBias = Config.Bind(
                "Graphics",
                "OverrideLodBias",
                1.0f,
                "覆盖 LOD Bias：-1=沿用游戏设置（Ultra 默认为 2.0）。"
            );
            DisableMainCameraHDR = Config.Bind(
                "Graphics",
                "DisableMainCameraHDR",
                true,
                "关闭主场景相机 HDR（v1.1.0 极限省显存档默认 true；在 2K/4K 分辨率下可将全尺寸临时 RT 显存再减约 85~100 MB，追求原画 HDR 高光可改回 false）。"
            );
            TranslucentImageDownsample = Config.Bind(
                "Graphics",
                "TranslucentImageDownsample",
                2,
                "TranslucentImage 模糊源降采样级别：-1=沿用游戏设置，1=1/2，2=1/4（推荐，可将 2K 下 14.1 MB 压至 ~0.9 MB），3=1/8。"
            );

            // [SceneObjects]
            OptimizeRealtimeReflectionProbes = Config.Bind(
                "SceneObjects",
                "OptimizeRealtimeReflectionProbes",
                true,
                "优化场景中的实时反射探针（如 City park 的 38 个实时探针）。"
            );
            DisableRealtimeReflectionProbes = Config.Bind(
                "SceneObjects",
                "DisableRealtimeReflectionProbes",
                true,
                "true=直接禁用 Realtime 反射探针（最省显存）；false=保留但降级为 64px、关闭 HDR、仅脚本刷新。"
            );
            OptimizeSidePortraitCamera = Config.Bind(
                "SceneObjects",
                "OptimizeSidePortraitCamera",
                true,
                "优化角色侧边实时立绘相机（关闭 HDR/MSAA 并强制开启游戏内置的刷新率限制）。"
            );
            SidePortraitMaxHeight = Config.Bind(
                "SceneObjects",
                "SidePortraitMaxHeight",
                0,
                "限制侧边立绘 RenderTexture 最大高度（0=保持原分辨率，默认，避免侧边立绘模糊；设为正整数（如 512）可强制缩放以省约 12 MB 显存）。"
            );
            DownsampleLargeLightmaps = Config.Bind(
                "SceneObjects",
                "DownsampleLargeLightmaps",
                true,
                "GPU 端将超大的 Bakery 烘焙光照贴图（如 25 张 4K BC6H）降采样为 RGBAHalf 副本并卸载原图集与跨场景残留 _LM（约省 340~375 MB）。"
            );
            LightmapMaxResolution = Config.Bind(
                "SceneObjects",
                "LightmapMaxResolution",
                256,
                "光照贴图降采样目标最大分辨率（64~2048，v1.2.0 默认 256；设为 512/1024 可提升光照细节）。"
            );
            DownsampleLargeSkybox = Config.Bind(
                "SceneObjects",
                "DownsampleLargeSkybox",
                true,
                "GPU 端将超大天空盒 Cubemap（4K×6 BC6H）或全景 2D 天空贴图（8K）降采样并卸载原贴图（约省 94~120 MB）。"
            );
            SkyboxMaxResolution = Config.Bind(
                "SceneObjects",
                "SkyboxMaxResolution",
                256,
                "天空盒 Cubemap 目标单面分辨率（128~2048，v1.2.0 默认 256；全景 2D 天空盒上限取 max(1024, 此值*4)）。"
            );
            SkyboxUseLdrWhenHdrDisabled = Config.Bind(
                "SceneObjects",
                "SkyboxUseLdrWhenHdrDisabled",
                true,
                "当 DisableMainCameraHDR=true 时，天空盒烘焙副本改用 LDR ARGB32（体积再减半）。"
            );
            TerrainBaseMapResolution = Config.Bind(
                "SceneObjects",
                "TerrainBaseMapResolution",
                256,
                "地形 BaseMap 渲染目标分辨率（16~1024，默认 256，可将 16 块地形 1024px BaseMap RT 从 85 MB 压至 ~5 MB；0 或负数禁用）。"
            );

            // [MemoryAndBundles]
            MaxPinnedDressBundles = Config.Bind(
                "MemoryAndBundles",
                "MaxPinnedDressBundles",
                0,
                "限制 DressManager 换装预设后台预加载并 Pin 驻留的 AssetBundle 数量：0=禁用后台预加载 Pin（最省显存，推荐），-1=不限制（原版行为），正整数=最多保留数量。"
            );
            ReleaseDressPinsOnSceneChange = Config.Bind(
                "MemoryAndBundles",
                "ReleaseDressPinsOnSceneChange",
                true,
                "切场景时自动释放 DressManager.dressBundlePins 中驻留的换装 Bundle 引用。"
            );
            PruneUnusedSpriteCacheOnSceneChange = Config.Bind(
                "MemoryAndBundles",
                "PruneUnusedSpriteCacheOnSceneChange",
                true,
                "切场景时安全清理 AddressableSpriteCache 中当前未被任何活跃 UI Image 使用的缩略图缓存并释放 Addressables 引用。"
            );
            UnloadIdleAudioClips = Config.Bind(
                "MemoryAndBundles",
                "UnloadIdleAudioClips",
                true,
                "切场景与 F10 时卸载当前未在播放的 AudioClip PCM 数据（播放时 Unity 会自动重载）。"
            );
            UnloadUnusedAssetsOnSceneChange = Config.Bind(
                "MemoryAndBundles",
                "UnloadUnusedAssetsOnSceneChange",
                true,
                "切场景完成后自动调用 Resources.UnloadUnusedAssets() 与双引擎 GC 回收。"
            );
            TrimProcessWorkingSet = Config.Bind(
                "MemoryAndBundles",
                "TrimProcessWorkingSet",
                false,
                "切场景与 F10 清理后调用 Win32 EmptyWorkingSet 整理冷内存页（v1.3.0 默认 false 以免 16GB+ 机器切场景缺页微卡顿；低内存电脑可改为 true）。"
            );
            CleanupCooldownSeconds = Config.Bind(
                "MemoryAndBundles",
                "CleanupCooldownSeconds",
                5.0f,
                "两次自动 UnloadUnusedAssets 清理之间的最小冷却时间（秒）。"
            );

            // [Fonts]
            DeduplicateStaticFontAtlases = Config.Bind(
                "Fonts",
                "DeduplicateStaticFontAtlases",
                true,
                "自动将 NPC 包重复加载的同名静态字体（Font_SC / Font_TC / Font_Japanese，与内置字体完全相同）重定向至内置主图集并卸载重复 4K 图集，可安全节省约 240 MB 显存。"
            );
            DeduplicateDynamicFontAssets = Config.Bind(
                "Fonts",
                "DeduplicateDynamicFontAssets",
                true,
                "自动将同名重复动态字体（如 Font_English）的文本/回退引用合并至主字体并清理多余副本图集（约再省 20 MB）。"
            );
            MergeBloatedDynamicFonts = Config.Bind(
                "Fonts",
                "MergeBloatedDynamicFonts",
                true,
                "自动将字符极少（<64）却占 4K 的冗余动态字体（如 English SDF）合并至同源小图集字体并清空（立省 16 MB 显存+内存）。"
            );
            FontDedupIntervalSeconds = Config.Bind(
                "Fonts",
                "FontDedupIntervalSeconds",
                8.0f,
                "后台轻量巡检新刷出 NPC 重复字体与动态骨骼的间隔（秒，v1.3.0 默认 8，0=仅切场景/F10时执行）。"
            );
            OptimizeDynamicFontAtlases = Config.Bind(
                "Fonts",
                "OptimizeDynamicFontAtlases",
                false,
                "仅清理拥有多页(pages>1)且带源字体文件的 Dynamic 动态字体（默认 false，不修改 atlasWidth/Height 以免越界崩溃）。"
            );
            MaxDynamicFontAtlasSize = Config.Bind(
                "Fonts",
                "MaxDynamicFontAtlasSize",
                1024,
                "已弃用保留项（v1.0.7 为避免 UnityPlayer 越界崩溃已不再改写 TMP atlasWidth/Height）。"
            );
            ClearDynamicFontsOnSceneChange = Config.Bind(
                "Fonts",
                "ClearDynamicFontsOnSceneChange",
                false,
                "切场景时是否清理多余动态字体页（需配合 OptimizeDynamicFontAtlases=true）。"
            );

            // [HotkeysAndDebug]
            LogStatsHotkeyVk = Config.Bind(
                "HotkeysAndDebug",
                "LogStatsHotkeyVk",
                0x78,
                "开关蓝色调试显存浮窗并记录诊断日志（默认 0x78 = F9，0=禁用）。"
            );
            ForceCleanupHotkeyVk = Config.Bind(
                "HotkeysAndDebug",
                "ForceCleanupHotkeyVk",
                0x79,
                "立即手动触发显存清理的虚拟键码（默认 0x79 = F10，0=禁用）。"
            );
            ShowOverlayOnStartup = Config.Bind(
                "HotkeysAndDebug",
                "ShowOverlayOnStartup",
                true,
                "启动游戏时默认显示蓝色调试显存浮窗（按 F9 随时开关）。"
            );
            OverlaySampleIntervalSeconds = Config.Bind(
                "HotkeysAndDebug",
                "OverlaySampleIntervalSeconds",
                0.5f,
                "折线图采样间隔（秒，保留最近 120 个采样点）。"
            );
            TopTexturesRefreshSeconds = Config.Bind(
                "HotkeysAndDebug",
                "TopTexturesRefreshSeconds",
                2.0f,
                "Top 10 大贴图排行刷新间隔（秒，仅在浮窗显示时扫描）。"
            );
            VerboseLog = Config.Bind(
                "HotkeysAndDebug",
                "VerboseLog",
                true,
                "输出每次场景优化、释放数量与显存占用统计日志。"
            );

            // [Performance]
            OptimizeDynamicBones = Config.Bind(
                "Performance",
                "OptimizeDynamicBones",
                true,
                "优化场景与 NPC 的 DynamicBone 更新频率与远距自动休眠（显著降低多 NPC 场景 CPU 占用）。"
            );
            DynamicBoneUpdateRate = Config.Bind(
                "Performance",
                "DynamicBoneUpdateRate",
                30f,
                "DynamicBone 目标更新频率（Hz，默认 30；<=0 不修改）。"
            );
            DynamicBoneCullDistance = Config.Bind(
                "Performance",
                "DynamicBoneCullDistance",
                18f,
                "DynamicBone 超过此距离自动休眠（米，默认 18；<=0 不开启远距休眠）。"
            );
            MagicaClothSimulationFrequency = Config.Bind(
                "Performance",
                "MagicaClothSimulationFrequency",
                45,
                "MagicaCloth2 布料物理模拟频率（30~90，默认 45，并将单帧最大子步限制为 2；<=0 不修改）。"
            );
            OverrideSkinWeights = Config.Bind(
                "Performance",
                "OverrideSkinWeights",
                2,
                "覆盖骨骼蒙皮权重上限：-1/0=沿用游戏设置，1=OneBone，2=TwoBones(推荐，省 CPU/GPU 蒙皮开销)，4=FourBones。"
            );
            CullOffscreenNpcAnimators = Config.Bind(
                "Performance",
                "CullOffscreenNpcAnimators",
                true,
                "将屏幕外 NPC 的 Animator 设为 CullUpdateTransforms（不触碰主角、立绘与 UI 动画）。"
            );
            TranslucentImageMaxUpdateRate = Config.Bind(
                "Performance",
                "TranslucentImageMaxUpdateRate",
                15f,
                "限制 TranslucentImage 全屏模糊源最大刷新率（Hz，默认 15，大幅降低每帧 2K RT 拷贝开销；<=0 不限制）。"
            );
            DisableExpensivePostEffects = Config.Bind(
                "Performance",
                "DisableExpensivePostEffects",
                true,
                "关闭 PostProcessVolume 中高开销的 AmbientOcclusion / DepthOfField / MotionBlur / ScreenSpaceReflections（保留调色/泛光/暗角）。"
            );
            DisableSidePortraitPostProcess = Config.Bind(
                "Performance",
                "DisableSidePortraitPostProcess",
                true,
                "关闭侧边立绘相机 MainCharCam 的 PostProcessLayer（保留原生 512×1024 清晰度，减少双相机冗余后处理）。"
            );
            TerrainHeightmapPixelError = Config.Bind(
                "Performance",
                "TerrainHeightmapPixelError",
                16f,
                "提高地形 LOD 容差 heightmapPixelError（默认 16，显著降低 16 块地形顶点开销；<=0 不修改）。"
            );
            TerrainDetailDistance = Config.Bind(
                "Performance",
                "TerrainDetailDistance",
                40f,
                "限制地形细节草渲染距离 detailObjectDistance（米，默认 40，并将密度上限压至 0.5；<=0 不修改）。"
            );
            DisableTerrainShadows = Config.Bind(
                "Performance",
                "DisableTerrainShadows",
                true,
                "关闭地形自身投射阴影（shadowCastingMode=Off，户外场景几乎无感且大幅省阴影 Pass）。"
            );
            FoliageMaxGrassDistance = Config.Bind(
                "Performance",
                "FoliageMaxGrassDistance",
                45f,
                "限制 CritiasFoliage 草丛最大渲染距离（米，默认 45；<=0 不修改）。"
            );
            AsyncUploadTimeSliceMs = Config.Bind(
                "Performance",
                "AsyncUploadTimeSliceMs",
                8,
                "Unity 异步贴图/网格上传每帧时间片（ms，默认 8；<=0 不修改）。"
            );
            AsyncUploadBufferSizeMB = Config.Bind(
                "Performance",
                "AsyncUploadBufferSizeMB",
                64,
                "Unity 异步上传环形缓冲区大小（MB，默认 64，平滑切图与换装卡顿；<=0 不修改）。"
            );
            DisableSoftParticles = Config.Bind(
                "Performance",
                "DisableSoftParticles",
                true,
                "关闭软粒子深度混合开销（QualitySettings.softParticles=false）。"
            );
            OverridePixelLightCount = Config.Bind(
                "Performance",
                "OverridePixelLightCount",
                2,
                "限制前向渲染逐像素灯光数（默认 2；<0 不修改）。"
            );

            _harmony = new Harmony(PluginGuid);
            ApplyPatchGroup(typeof(Patch_DressManager_BeginPresetPreload), "DressManager.BeginPresetPreload");
            ApplyPatchGroup(typeof(Patch_DressManager_CollectPresetBundleLocations), "DressManager.CollectPresetBundleLocations");
            ApplyPatchGroup(typeof(Patch_DressManager_PreloadBundlesAsync), "DressManager.PreloadBundlesAsync");
            ApplyPatchGroup(typeof(Patch_SidePortraitQuality_OnEnable), "SidePortraitQuality.OnEnable");
            ApplyPatchGroup(typeof(Patch_SidePortraitQuality_OnGraphicsSettingsChanged), "SidePortraitQuality.OnGraphicsSettingsChanged");
            ApplyPatchGroup(typeof(Patch_SidePortraitQuality_Bind), "SidePortraitQuality.Bind");
            ApplyPatchGroup(typeof(Patch_GraphicSettingsUI_ApplyChangesImmediate), "GraphicSettingsUI.ApplyChangesImmediate");
            ApplyPatchGroup(typeof(Patch_GraphicSettingsUI_ApplyAndSaveSettings), "GraphicSettingsUI.ApplyAndSaveSettings");

            AddComponent<VramOptimizerWatcher>();

            LogSource.LogInfo($"{PluginName} v{PluginVersion} loaded.");
        }

        private void ApplyPatchGroup(Type patchType, string label)
        {
            try
            {
                var patched = _harmony.CreateClassProcessor(patchType).Patch();
                int count = patched != null ? patched.Count : 0;
                if (count == 0)
                {
                    LogSource.LogWarning($"[Patch] {label} installed 0 method(s)!");
                }
                else
                {
                    LogSource.LogInfo($"[Patch] Applied {label} ({count} method(s))");
                }
            }
            catch (Exception ex)
            {
                LogSource.LogWarning($"[Patch] Failed to apply {label}: {ex.Message}");
            }
        }
    }

    internal static class VramOptimizerCore
    {
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_MEMORY_COUNTERS_EX
        {
            public uint cb;
            public uint PageFaultCount;
            public UIntPtr PeakWorkingSetSize;
            public UIntPtr WorkingSetSize;
            public UIntPtr QuotaPeakPagedPoolUsage;
            public UIntPtr QuotaPagedPoolUsage;
            public UIntPtr QuotaPeakNonPagedPoolUsage;
            public UIntPtr QuotaNonPagedPoolUsage;
            public UIntPtr PagefileUsage;
            public UIntPtr PeakPagefileUsage;
            public UIntPtr PrivateUsage;
        }

        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool GetProcessMemoryInfo(IntPtr hProcess, out PROCESS_MEMORY_COUNTERS_EX ppsmemCounters, uint cb);

        private static float _lastUnloadTime = -999f;
        private static bool _isApplyingSettings;
        private static readonly List<Texture2D> _createdLightmapCopies = new List<Texture2D>();
        private static readonly List<Texture> _createdSkyboxTextures = new List<Texture>();
        private static readonly List<RenderTexture> _createdPortraitRTs = new List<RenderTexture>();
        private static readonly HashSet<IntPtr> _unloadedOrphanFontPtrs = new HashSet<IntPtr>();
        private static int _lastMagicaFreq = -1;
        private static readonly HashSet<IntPtr> _disabledPortraitPP = new HashSet<IntPtr>();

        internal static float LastFps;
        internal static float LastFrameMs;
        internal static float LastLow1Fps;

        internal static int SnapPowerOfTwo(int value, int min, int max)
        {
            if (value <= min) return min;
            if (value >= max) return max;
            int p = min;
            while (p < value && p < max)
            {
                p <<= 1;
            }
            return p > max ? max : p;
        }

        internal static void CleanupCreatedCopies()
        {
            for (int i = 0; i < _createdLightmapCopies.Count; i++)
            {
                var tex = _createdLightmapCopies[i];
                if (tex != null)
                {
                    try { UnityEngine.Object.Destroy(tex); } catch { }
                }
            }
            _createdLightmapCopies.Clear();

            for (int i = 0; i < _createdSkyboxTextures.Count; i++)
            {
                var tex = _createdSkyboxTextures[i];
                if (tex != null)
                {
                    try
                    {
                        var rt = tex.TryCast<RenderTexture>();
                        if (rt != null) rt.Release();
                        UnityEngine.Object.Destroy(tex);
                    }
                    catch { }
                }
            }
            _createdSkyboxTextures.Clear();
            for (int i = 0; i < _createdPortraitRTs.Count; i++)
            {
                var rt = _createdPortraitRTs[i];
                if (rt != null)
                {
                    try
                    {
                        rt.Release();
                        UnityEngine.Object.Destroy(rt);
                    }
                    catch { }
                }
            }
            _createdPortraitRTs.Clear();
            _unloadedOrphanFontPtrs.Clear();
        }

        internal static int OptimizeTerrains(string reason)
        {
            int requested = VramOptimizerPlugin.TerrainBaseMapResolution.Value;
            if (requested <= 0) return 0;
            int targetRes = SnapPowerOfTwo(requested, 16, 1024);

            int updatedData = 0;
            int flushedTerrains = 0;
            try
            {
                var seenData = new HashSet<IntPtr>();
                var terrains = new List<Terrain>();
                var seenTerrains = new HashSet<IntPtr>();

                var active = Terrain.activeTerrains;
                if (active != null)
                {
                    for (int i = 0; i < active.Length; i++)
                    {
                        var t = active[i];
                        if (t != null && t.Pointer != IntPtr.Zero && seenTerrains.Add(t.Pointer))
                        {
                            terrains.Add(t);
                        }
                    }
                }

                var rawFound = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<Terrain>(), true);
                if (rawFound != null)
                {
                    for (int i = 0; i < rawFound.Length; i++)
                    {
                        var t = rawFound[i]?.TryCast<Terrain>();
                        if (t != null && t.Pointer != IntPtr.Zero && seenTerrains.Add(t.Pointer))
                        {
                            terrains.Add(t);
                        }
                    }
                }

                for (int i = 0; i < terrains.Count; i++)
                {
                    var t = terrains[i];
                    var td = t.terrainData;
                    if (td == null || td.Pointer == IntPtr.Zero) continue;

                    bool dirty = false;
                    if (seenData.Add(td.Pointer))
                    {
                        if (td.Internal_baseMapResolution > targetRes)
                        {
                            td.Internal_baseMapResolution = targetRes;
                            td.SetBaseMapDirty();
                            updatedData++;
                            dirty = true;
                        }
                    }
                    else
                    {
                        dirty = td.Internal_baseMapResolution <= targetRes;
                    }

                    if (dirty)
                    {
                        try
                        {
                            t.Flush();
                            flushedTerrains++;
                        }
                        catch { }
                    }
                }

                // Performance tuning for all terrains (LOD error, detail grass distance/density, terrain shadows)
                float targetErr = VramOptimizerPlugin.TerrainHeightmapPixelError.Value;
                float targetDetailDist = VramOptimizerPlugin.TerrainDetailDistance.Value;
                bool disableShd = VramOptimizerPlugin.DisableTerrainShadows.Value;
                int perfTouched = 0;

                for (int i = 0; i < terrains.Count; i++)
                {
                    var t = terrains[i];
                    bool changed = false;
                    if (targetErr > 0f && t.heightmapPixelError < targetErr)
                    {
                        t.heightmapPixelError = targetErr;
                        changed = true;
                    }
                    if (targetDetailDist > 0f)
                    {
                        if (t.detailObjectDistance > targetDetailDist)
                        {
                            t.detailObjectDistance = targetDetailDist;
                            changed = true;
                        }
                        if (t.detailObjectDensity > 0.5f)
                        {
                            t.detailObjectDensity = 0.5f;
                            changed = true;
                        }
                    }
                    if (disableShd && t.shadowCastingMode != ShadowCastingMode.Off)
                    {
                        t.shadowCastingMode = ShadowCastingMode.Off;
                        changed = true;
                    }
                    if (changed) perfTouched++;
                }

                if ((updatedData > 0 || perfTouched > 0) && VramOptimizerPlugin.VerboseLog.Value)
                {
                    VramOptimizerPlugin.LogSource.LogInfo(
                        $"[Terrain] ({reason}) baseMapRes->{targetRes} ({updatedData} data, {flushedTerrains} flushed) | perfTuned={perfTouched} terrain(s)."
                    );
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Terrain] Error ({reason}): {ex.Message}");
            }
            return updatedData;
        }

        private static Texture2D GpuDownsampleTexture2D(Texture2D src, int dstW, int dstH, bool useHdr, string copyName)
        {
            RenderTexture prevActive = RenderTexture.active;
            RenderTextureFormat rtFmt = useHdr ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
            RenderTextureReadWrite rtRw = useHdr ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB;
            TextureFormat texFmt = useHdr ? TextureFormat.RGBAHalf : TextureFormat.RGBA32;

            RenderTexture tmp = null;
            Texture2D dst = null;
            try
            {
                tmp = RenderTexture.GetTemporary(dstW, dstH, 0, rtFmt, rtRw);
                tmp.filterMode = FilterMode.Bilinear;
                Graphics.Blit(src, tmp);

                dst = new Texture2D(dstW, dstH, texFmt, false, useHdr);
                dst.name = copyName;
                dst.hideFlags = HideFlags.DontSave;
                dst.wrapMode = src.wrapMode;
                dst.filterMode = FilterMode.Bilinear;

                Graphics.CopyTexture(tmp, 0, 0, dst, 0, 0);
                return dst;
            }
            catch (Exception ex)
            {
                if (dst != null)
                {
                    try { UnityEngine.Object.Destroy(dst); } catch { }
                }
                VramOptimizerPlugin.LogSource.LogWarning($"[GpuDownsample] Failed for '{src.name}': {ex.Message}");
                return null;
            }
            finally
            {
                RenderTexture.active = prevActive;
                if (tmp != null)
                {
                    RenderTexture.ReleaseTemporary(tmp);
                }
            }
        }

        private static int ReplaceBakeryStorageMaps(Dictionary<IntPtr, Texture2D> remap)
        {
            if (remap == null || remap.Count == 0) return 0;
            int replaced = 0;

            try
            {
                var storages = Resources.FindObjectsOfTypeAll(Il2CppType.Of<ftLightmapsStorage>());
                if (storages != null)
                {
                    for (int i = 0; i < storages.Length; i++)
                    {
                        var st = storages[i]?.TryCast<ftLightmapsStorage>();
                        var maps = st?.maps;
                        if (maps == null) continue;
                        for (int j = 0; j < maps.Count; j++)
                        {
                            var m = maps[j];
                            if (m != null && m.Pointer != IntPtr.Zero && remap.TryGetValue(m.Pointer, out var rep))
                            {
                                maps[j] = rep;
                                replaced++;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Lightmap] ftLightmapsStorage remap error: {ex.Message}");
            }

            try
            {
                var assets = Resources.FindObjectsOfTypeAll(Il2CppType.Of<ftStorageAsset>());
                if (assets != null)
                {
                    for (int i = 0; i < assets.Length; i++)
                    {
                        var st = assets[i]?.TryCast<ftStorageAsset>();
                        var maps = st?.maps;
                        if (maps == null) continue;
                        for (int j = 0; j < maps.Count; j++)
                        {
                            var m = maps[j];
                            if (m != null && m.Pointer != IntPtr.Zero && remap.TryGetValue(m.Pointer, out var rep))
                            {
                                maps[j] = rep;
                                replaced++;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Lightmap] ftStorageAsset remap error: {ex.Message}");
            }

            return replaced;
        }

        internal static (int downsampled, int unloadedStray, float estSavedMB) DownsampleSceneLightmaps(string reason)
        {
            if (!VramOptimizerPlugin.DownsampleLargeLightmaps.Value) return (0, 0, 0f);

            int targetSize = SnapPowerOfTwo(VramOptimizerPlugin.LightmapMaxResolution.Value, 64, 2048);
            int downsampled = 0;
            int unloadedStray = 0;
            long savedBytes = 0L;

            try
            {
                var lms = LightmapSettings.lightmaps;
                var activePtrs = new HashSet<IntPtr>();
                if (lms != null)
                {
                    for (int i = 0; i < lms.Length; i++)
                    {
                        var ld = lms[i];
                        if (ld == null) continue;
                        if (ld.lightmapColor != null && ld.lightmapColor.Pointer != IntPtr.Zero) activePtrs.Add(ld.lightmapColor.Pointer);
                        if (ld.lightmapDir != null && ld.lightmapDir.Pointer != IntPtr.Zero) activePtrs.Add(ld.lightmapDir.Pointer);
                        if (ld.shadowMask != null && ld.shadowMask.Pointer != IntPtr.Zero) activePtrs.Add(ld.shadowMask.Pointer);
                    }
                }

                // Clean up stale copies from previously unloaded scenes
                for (int i = _createdLightmapCopies.Count - 1; i >= 0; i--)
                {
                    var oldCopy = _createdLightmapCopies[i];
                    if (oldCopy == null)
                    {
                        _createdLightmapCopies.RemoveAt(i);
                        continue;
                    }
                    if (!activePtrs.Contains(oldCopy.Pointer))
                    {
                        try { UnityEngine.Object.Destroy(oldCopy); } catch { }
                        _createdLightmapCopies.RemoveAt(i);
                    }
                }

                var remap = new Dictionary<IntPtr, Texture2D>();
                var toUnload = new List<Texture2D>();
                bool modifiedArray = false;

                if (lms != null && lms.Length > 0)
                {
                    for (int i = 0; i < lms.Length; i++)
                    {
                        var ld = lms[i];
                        if (ld == null) continue;
                        var orig = ld.lightmapColor;
                        if (orig == null || orig.Pointer == IntPtr.Zero) continue;
                        string oname = orig.name ?? "";
                        if (oname.EndsWith("_vopt", StringComparison.Ordinal)) continue;
                        if (orig.width <= targetSize && orig.height <= targetSize) continue;

                        if (!remap.TryGetValue(orig.Pointer, out var replacement))
                        {
                            float scale = Math.Min((float)targetSize / orig.width, (float)targetSize / orig.height);
                            int dstW = Math.Max(16, Mathf.RoundToInt(orig.width * scale));
                            int dstH = Math.Max(16, Mathf.RoundToInt(orig.height * scale));
                            replacement = GpuDownsampleTexture2D(orig, dstW, dstH, true, $"{oname}_vopt");
                            if (replacement == null) continue;

                            _createdLightmapCopies.Add(replacement);
                            remap[orig.Pointer] = replacement;
                            toUnload.Add(orig);
                            long origBytes = EstimateTextureRoughBytes(orig);
                            long newBytes = (long)dstW * dstH * 8L;
                            if (origBytes > newBytes) savedBytes += (origBytes - newBytes);
                            downsampled++;
                        }

                        ld.lightmapColor = replacement;
                        lms[i] = ld;
                        activePtrs.Add(replacement.Pointer);
                        modifiedArray = true;
                    }

                    if (modifiedArray)
                    {
                        LightmapSettings.lightmaps = lms;
                    }
                }

                int bakeryReplaced = 0;
                if (remap.Count > 0)
                {
                    bakeryReplaced = ReplaceBakeryStorageMaps(remap);
                    for (int i = 0; i < toUnload.Count; i++)
                    {
                        var orig = toUnload[i];
                        if (orig == null) continue;
                        activePtrs.Remove(orig.Pointer);
                        try
                        {
                            Resources.UnloadAsset(orig);
                        }
                        catch (Exception ex)
                        {
                            VramOptimizerPlugin.LogSource.LogWarning($"[Lightmap] UnloadAsset failed for '{orig.name}': {ex.Message}");
                        }
                    }
                }

                // Unload stray cross-scene _LM lightmaps >= 2048 that are not bound in active LightmapSettings
                var rawTex = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Texture2D>());
                if (rawTex != null)
                {
                    for (int i = 0; i < rawTex.Length; i++)
                    {
                        var t = rawTex[i]?.TryCast<Texture2D>();
                        if (t == null || t.Pointer == IntPtr.Zero) continue;
                        if (activePtrs.Contains(t.Pointer)) continue;
                        string n = t.name ?? "";
                        if (n.EndsWith("_vopt", StringComparison.Ordinal)) continue;
                        if (t.width < 2048 && t.height < 2048) continue;
                        bool isLm = n.IndexOf("_LM", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    n.IndexOf("Lightmap-", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!isLm) continue;

                        long bytes = EstimateTextureRoughBytes(t);
                        try
                        {
                            Resources.UnloadAsset(t);
                            unloadedStray++;
                            savedBytes += bytes;
                        }
                        catch (Exception ex)
                        {
                            VramOptimizerPlugin.LogSource.LogWarning($"[Lightmap] Unload stray '{n}' failed: {ex.Message}");
                        }
                    }
                }

                float savedMB = savedBytes / (1024f * 1024f);
                if (downsampled > 0 || unloadedStray > 0)
                {
                    VramOptimizerPlugin.LogSource.LogInfo(
                        $"[Lightmap] ({reason}) Downsampled {downsampled} active lightmap(s) -> <={targetSize}px RGBAHalf " +
                        $"(bakeryRemap={bakeryReplaced}), unloaded {unloadedStray} stray _LM, est. saved ~{savedMB:F1} MB!"
                    );
                }
                return (downsampled, unloadedStray, savedMB);
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Lightmap] Error ({reason}): {ex.Message}");
                return (downsampled, unloadedStray, savedBytes / (1024f * 1024f));
            }
        }

        private static long EstimateTextureRoughBytes(Texture2D t)
        {
            if (t == null || t.width <= 0 || t.height <= 0) return 0L;
            long pixels = (long)t.width * t.height;
            switch (t.format)
            {
                case TextureFormat.DXT1:
                case TextureFormat.DXT1Crunched:
                case TextureFormat.BC4:
                    return pixels / 2;
                case TextureFormat.DXT5:
                case TextureFormat.DXT5Crunched:
                case TextureFormat.BC5:
                case TextureFormat.BC6H:
                case TextureFormat.BC7:
                    return pixels;
                case TextureFormat.RGBAHalf:
                    return pixels * 8L;
                case TextureFormat.RGBAFloat:
                    return pixels * 16L;
                default:
                    return pixels * 4L;
            }
        }

        internal static (int downsampled, float estSavedMB) DownsampleSceneSkybox(string reason)
        {
            if (!VramOptimizerPlugin.DownsampleLargeSkybox.Value) return (0, 0f);

            int targetCube = SnapPowerOfTwo(VramOptimizerPlugin.SkyboxMaxResolution.Value, 128, 2048);
            int maxPanoramicW = Math.Max(1024, targetCube * 4);
            int downsampled = 0;
            long savedBytes = 0L;

            try
            {
                var skyMat = RenderSettings.skybox;
                var boundPtrs = new HashSet<IntPtr>();
                if (skyMat != null)
                {
                    if (skyMat.HasProperty("_Tex"))
                    {
                        var tx = skyMat.GetTexture("_Tex");
                        if (tx != null && tx.Pointer != IntPtr.Zero) boundPtrs.Add(tx.Pointer);
                    }
                    if (skyMat.HasProperty("_MainTex"))
                    {
                        var mx = skyMat.GetTexture("_MainTex");
                        if (mx != null && mx.Pointer != IntPtr.Zero) boundPtrs.Add(mx.Pointer);
                    }
                }

                // Clean up stale skybox copies no longer bound to active RenderSettings.skybox
                for (int i = _createdSkyboxTextures.Count - 1; i >= 0; i--)
                {
                    var oldSky = _createdSkyboxTextures[i];
                    if (oldSky == null)
                    {
                        _createdSkyboxTextures.RemoveAt(i);
                        continue;
                    }
                    if (!boundPtrs.Contains(oldSky.Pointer))
                    {
                        try
                        {
                            var rt = oldSky.TryCast<RenderTexture>();
                            if (rt != null) rt.Release();
                            UnityEngine.Object.Destroy(oldSky);
                        }
                        catch { }
                        _createdSkyboxTextures.RemoveAt(i);
                    }
                }

                if (skyMat == null) return (0, 0f);

                // Branch A: Cubemap skybox (_Tex)
                if (skyMat.HasProperty("_Tex"))
                {
                    var origTex = skyMat.GetTexture("_Tex");
                    var origCube = origTex?.TryCast<Cubemap>();
                    if (origCube != null && origCube.width > targetCube)
                    {
                        string oname = origCube.name ?? "SkyboxCube";
                        if (!oname.EndsWith("_vopt", StringComparison.Ordinal))
                        {
                            int origW = origCube.width;
                            int origH = origCube.height;
                            TextureFormat origFmt = origCube.format;
                            bool useLdr = VramOptimizerPlugin.SkyboxUseLdrWhenHdrDisabled.Value && VramOptimizerPlugin.DisableMainCameraHDR.Value;
                            RenderTextureFormat skyRtFmt = useLdr ? RenderTextureFormat.ARGB32 : RenderTextureFormat.ARGBHalf;
                            RenderTextureReadWrite skyRtRw = useLdr ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear;
                            string skyFmtLabel = useLdr ? "ARGB32" : "ARGBHalf";

                            RenderTexture cubeRT = null;
                            GameObject tempGo = null;
                            Material neutralMat = null;
                            Material prevSky = RenderSettings.skybox;
                            bool ok = false;

                            try
                            {
                                cubeRT = new RenderTexture(targetCube, targetCube, 0, skyRtFmt, skyRtRw);
                                cubeRT.dimension = TextureDimension.Cube;
                                cubeRT.useMipMap = false;
                                cubeRT.autoGenerateMips = false;
                                cubeRT.filterMode = FilterMode.Bilinear;
                                cubeRT.name = $"{oname}_vopt";
                                cubeRT.hideFlags = HideFlags.DontSave;
                                cubeRT.Create();

                                // Render through a neutral clone so skyMat's _Tint / _Exposure / _Rotation aren't double-applied
                                neutralMat = new Material(skyMat);
                                neutralMat.hideFlags = HideFlags.HideAndDontSave;
                                if (neutralMat.HasProperty("_Tint")) neutralMat.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 0.5f));
                                if (neutralMat.HasProperty("_Exposure")) neutralMat.SetFloat("_Exposure", 1f);
                                if (neutralMat.HasProperty("_Rotation")) neutralMat.SetFloat("_Rotation", 0f);

                                tempGo = new GameObject("__VramOpt_SkyBakeCam");
                                tempGo.hideFlags = HideFlags.HideAndDontSave;
                                var cam = tempGo.AddComponent(Il2CppType.Of<Camera>())?.TryCast<Camera>();
                                if (cam != null)
                                {
                                    cam.enabled = false;
                                    cam.clearFlags = CameraClearFlags.Skybox;
                                    cam.cullingMask = 0;
                                    cam.allowHDR = !useLdr;
                                    cam.allowMSAA = false;

                                    RenderSettings.skybox = neutralMat;
                                    ok = cam.RenderToCubemap(cubeRT);
                                }
                            }
                            finally
                            {
                                RenderSettings.skybox = prevSky;
                                if (tempGo != null)
                                {
                                    try { UnityEngine.Object.Destroy(tempGo); } catch { }
                                }
                                if (neutralMat != null)
                                {
                                    try { UnityEngine.Object.Destroy(neutralMat); } catch { }
                                }
                                if (!ok && cubeRT != null)
                                {
                                    try
                                    {
                                        cubeRT.Release();
                                        UnityEngine.Object.Destroy(cubeRT);
                                    }
                                    catch { }
                                    cubeRT = null;
                                }
                            }

                            if (ok && cubeRT != null && cubeRT.IsCreated())
                            {
                                IntPtr origPtr = origCube.Pointer;
                                skyMat.SetTexture("_Tex", cubeRT);
                                var rawMats = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Material>());
                                if (rawMats != null)
                                {
                                    for (int i = 0; i < rawMats.Length; i++)
                                    {
                                        var m = rawMats[i]?.TryCast<Material>();
                                        if (m == null || !m.HasProperty("_Tex")) continue;
                                        var mt = m.GetTexture("_Tex");
                                        if (mt != null && mt.Pointer == origPtr)
                                        {
                                            m.SetTexture("_Tex", cubeRT);
                                        }
                                    }
                                }

                                _createdSkyboxTextures.Add(cubeRT);
                                long origBytes = 6L * (long)origW * origH *
                                    (origFmt == TextureFormat.BC6H || origFmt == TextureFormat.DXT5 ? 1L : 4L);
                                long newBytes = 6L * (long)targetCube * targetCube * (useLdr ? 4L : 8L);
                                if (origBytes > newBytes) savedBytes += (origBytes - newBytes);
                                downsampled++;

                                try { Resources.UnloadAsset(origCube); } catch { }
                                if (VramOptimizerPlugin.VerboseLog.Value)
                                {
                                    VramOptimizerPlugin.LogSource.LogInfo(
                                        $"[Skybox] ({reason}) Downsampled cubemap '{oname}' {origW}x{origH}x6 -> {targetCube}x{targetCube}x6 {skyFmtLabel}, est. saved ~{savedBytes / (1024f * 1024f):F1} MB!"
                                    );
                                }
                            }
                            else if (cubeRT != null)
                            {
                                try
                                {
                                    cubeRT.Release();
                                    UnityEngine.Object.Destroy(cubeRT);
                                }
                                catch { }
                            }
                        }
                    }
                }

                // Branch B: Panoramic 2D skybox (_MainTex)
                if (skyMat.HasProperty("_MainTex"))
                {
                    var origTex = skyMat.GetTexture("_MainTex");
                    var orig2D = origTex?.TryCast<Texture2D>();
                    if (orig2D != null && orig2D.width > maxPanoramicW)
                    {
                        string oname = orig2D.name ?? "Skybox2D";
                        if (!oname.EndsWith("_vopt", StringComparison.Ordinal))
                        {
                            int dstW = maxPanoramicW;
                            int dstH = Math.Max(256, Mathf.RoundToInt(orig2D.height * ((float)dstW / orig2D.width)));
                            bool isHdr = orig2D.format == TextureFormat.BC6H ||
                                         orig2D.format == TextureFormat.RGBAHalf ||
                                         orig2D.format == TextureFormat.RGBAFloat ||
                                         orig2D.format == TextureFormat.RGB9e5Float;
                            var copy2D = GpuDownsampleTexture2D(orig2D, dstW, dstH, isHdr, $"{oname}_vopt");
                            if (copy2D != null)
                            {
                                IntPtr origPtr = orig2D.Pointer;
                                skyMat.SetTexture("_MainTex", copy2D);
                                var rawMats = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Material>());
                                if (rawMats != null)
                                {
                                    for (int i = 0; i < rawMats.Length; i++)
                                    {
                                        var m = rawMats[i]?.TryCast<Material>();
                                        if (m == null || !m.HasProperty("_MainTex")) continue;
                                        var mt = m.GetTexture("_MainTex");
                                        if (mt != null && mt.Pointer == origPtr)
                                        {
                                            m.SetTexture("_MainTex", copy2D);
                                        }
                                    }
                                }

                                _createdSkyboxTextures.Add(copy2D);
                                long origBytes = EstimateTextureRoughBytes(orig2D);
                                long newBytes = (long)dstW * dstH * (isHdr ? 8L : 4L);
                                if (origBytes > newBytes) savedBytes += (origBytes - newBytes);
                                downsampled++;

                                try { Resources.UnloadAsset(orig2D); } catch { }
                                if (VramOptimizerPlugin.VerboseLog.Value)
                                {
                                    VramOptimizerPlugin.LogSource.LogInfo(
                                        $"[Skybox] ({reason}) Downsampled panoramic '{oname}' {orig2D.width}x{orig2D.height} -> {dstW}x{dstH} ({(isHdr ? "RGBAHalf" : "RGBA32")}), est. saved ~{(origBytes - newBytes) / (1024f * 1024f):F1} MB!"
                                    );
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Skybox] Error ({reason}): {ex.Message}");
            }

            return (downsampled, savedBytes / (1024f * 1024f));
        }

        internal static void ApplyGraphicsAndTextureSettings(string reason)
        {
            if (_isApplyingSettings) return;
            _isApplyingSettings = true;
            try
            {
                int mipLimit = VramOptimizerPlugin.TextureMipmapLimit.Value;
                if (mipLimit >= 0)
                {
                    QualitySettings.globalTextureMipmapLimit = mipLimit;
                }

                if (VramOptimizerPlugin.EnableStreamingMipmaps.Value)
                {
                    QualitySettings.streamingMipmapsActive = true;
                    float budget = VramOptimizerPlugin.StreamingMemoryBudgetMB.Value;
                    if (budget > 0f)
                    {
                        QualitySettings.streamingMipmapsMemoryBudget = budget;
                    }
                    Texture.streamingTextureDiscardUnusedMips = VramOptimizerPlugin.DiscardUnusedMips.Value;
                }

                int aa = VramOptimizerPlugin.OverrideAntiAliasing.Value;
                if (aa >= 0)
                {
                    QualitySettings.antiAliasing = aa;
                }

                int shdRes = VramOptimizerPlugin.OverrideShadowResolution.Value;
                if (shdRes >= 0 && shdRes <= 3)
                {
                    QualitySettings.shadowResolution = (ShadowResolution)shdRes;
                }

                int cascades = VramOptimizerPlugin.OverrideShadowCascades.Value;
                if (cascades >= 0)
                {
                    QualitySettings.shadowCascades = cascades;
                }

                float shdDist = VramOptimizerPlugin.OverrideShadowDistance.Value;
                if (shdDist >= 0f)
                {
                    QualitySettings.shadowDistance = shdDist;
                }

                float lodBias = VramOptimizerPlugin.OverrideLodBias.Value;
                if (lodBias > 0f)
                {
                    QualitySettings.lodBias = lodBias;
                }

                int skinW = VramOptimizerPlugin.OverrideSkinWeights.Value;
                if (skinW == 1) QualitySettings.skinWeights = SkinWeights.OneBone;
                else if (skinW == 2) QualitySettings.skinWeights = SkinWeights.TwoBones;
                else if (skinW == 4) QualitySettings.skinWeights = SkinWeights.FourBones;

                int uploadSlice = VramOptimizerPlugin.AsyncUploadTimeSliceMs.Value;
                if (uploadSlice > 0) QualitySettings.asyncUploadTimeSlice = uploadSlice;

                int uploadBuf = VramOptimizerPlugin.AsyncUploadBufferSizeMB.Value;
                if (uploadBuf > 0) QualitySettings.asyncUploadBufferSize = uploadBuf;

                if (VramOptimizerPlugin.DisableSoftParticles.Value)
                {
                    QualitySettings.softParticles = false;
                }

                int pxLights = VramOptimizerPlugin.OverridePixelLightCount.Value;
                if (pxLights >= 0) QualitySettings.pixelLightCount = pxLights;

                if (VramOptimizerPlugin.VerboseLog.Value)
                {
                    VramOptimizerPlugin.LogSource.LogInfo(
                        $"[Settings] Applied ({reason}): mipLimit={QualitySettings.globalTextureMipmapLimit}, " +
                        $"streaming={QualitySettings.streamingMipmapsActive}({QualitySettings.streamingMipmapsMemoryBudget:F0}MB), " +
                        $"AA={QualitySettings.antiAliasing}, shadowRes={QualitySettings.shadowResolution}, " +
                        $"cascades={QualitySettings.shadowCascades}, shadowDist={QualitySettings.shadowDistance:F0}, lodBias={QualitySettings.lodBias:F2}, " +
                        $"skinW={QualitySettings.skinWeights}, pxLights={QualitySettings.pixelLightCount}, softPart={QualitySettings.softParticles}"
                    );
                }

                OptimizeMainCameraAndTranslucent(reason);
                OptimizeMagicaCloth(reason);
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Settings] Error applying settings ({reason}): {ex.Message}");
            }
            finally
            {
                _isApplyingSettings = false;
            }
        }

        internal static void OptimizeMainCameraAndTranslucent(string reason)
        {
            try
            {
                int targetDs = VramOptimizerPlugin.TranslucentImageDownsample.Value;
                float maxRate = VramOptimizerPlugin.TranslucentImageMaxUpdateRate.Value;
                if (targetDs >= 0 || maxRate > 0f)
                {
                    int dsChanged = 0;
                    int rateChanged = 0;
                    var rawSources = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<TranslucentImageSource>(), true);
                    if (rawSources != null)
                    {
                        for (int i = 0; i < rawSources.Length; i++)
                        {
                            var src = rawSources[i]?.TryCast<TranslucentImageSource>();
                            if (src == null) continue;
                            if (targetDs >= 0 && src.Downsample < targetDs)
                            {
                                src.Downsample = targetDs;
                                dsChanged++;
                            }
                            if (maxRate > 0f && (src.MaxUpdateRate <= 0f || src.MaxUpdateRate > maxRate))
                            {
                                src.MaxUpdateRate = maxRate;
                                rateChanged++;
                            }
                        }
                    }
                    if ((dsChanged > 0 || rateChanged > 0) && VramOptimizerPlugin.VerboseLog.Value)
                    {
                        VramOptimizerPlugin.LogSource.LogInfo($"[Translucent] ({reason}) Downsample={targetDs}({dsChanged}), MaxUpdateRate={maxRate:F0}Hz({rateChanged}).");
                    }
                }

                if (VramOptimizerPlugin.DisableMainCameraHDR.Value)
                {
                    int hdrChanged = 0;
                    var rawCams = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<Camera>(), true);
                    if (rawCams != null)
                    {
                        for (int i = 0; i < rawCams.Length; i++)
                        {
                            var cam = rawCams[i]?.TryCast<Camera>();
                            if (cam == null) continue;
                            if (cam.allowHDR)
                            {
                                cam.allowHDR = false;
                                hdrChanged++;
                            }
                        }
                    }
                    if (hdrChanged > 0 && VramOptimizerPlugin.VerboseLog.Value)
                    {
                        VramOptimizerPlugin.LogSource.LogInfo($"[Camera] ({reason}) Disabled HDR on {hdrChanged} camera(s).");
                    }
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Camera/Translucent] Error ({reason}): {ex.Message}");
            }
        }

        private static readonly HashSet<IntPtr> _optimizedPortraitInstances = new HashSet<IntPtr>();

        internal static void OptimizeSidePortraitInstance(ProjectTarkovH.SidePortraitQuality instance)
        {
            if (instance == null || !VramOptimizerPlugin.OptimizeSidePortraitCamera.Value) return;
            try
            {
                instance.limitRefreshRate = true;

                Camera cam = instance.targetCamera;
                if (cam != null)
                {
                    cam.allowHDR = false;
                    cam.allowMSAA = false;

                    if (VramOptimizerPlugin.DisableSidePortraitPostProcess.Value)
                    {
                        var ppl = cam.GetComponent(Il2CppType.Of<PostProcessLayer>())?.TryCast<PostProcessLayer>();
                        if (ppl != null && ppl.enabled)
                        {
                            ppl.enabled = false;
                            if (VramOptimizerPlugin.VerboseLog.Value && _disabledPortraitPP.Add(ppl.Pointer))
                            {
                                VramOptimizerPlugin.LogSource.LogInfo($"[SidePortrait] Disabled PostProcessLayer on camera='{cam.name}'.");
                            }
                        }
                    }

                    int maxH = VramOptimizerPlugin.SidePortraitMaxHeight.Value;
                    if (maxH > 0)
                    {
                        var origRt = cam.targetTexture;
                        if (origRt != null && origRt.height > maxH && !(origRt.name ?? "").EndsWith("_vopt", StringComparison.Ordinal))
                        {
                            string origName = origRt.name ?? "PortraitRT";
                            int origW = origRt.width;
                            int origH = origRt.height;
                            IntPtr origPtr = origRt.Pointer;

                            int dstH = maxH;
                            int dstW = Math.Max(64, Mathf.RoundToInt(origW * ((float)dstH / origH)));

                            var smallRt = new RenderTexture(dstW, dstH, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                            smallRt.antiAliasing = 1;
                            smallRt.useMipMap = false;
                            smallRt.autoGenerateMips = false;
                            smallRt.name = $"{origName}_vopt";
                            smallRt.hideFlags = HideFlags.DontSave;
                            smallRt.Create();

                            cam.targetTexture = smallRt;
                            if (instance.portrait != null && (instance.portrait.texture == null || instance.portrait.texture.Pointer == origPtr))
                            {
                                instance.portrait.texture = smallRt;
                            }

                            var rawImages = Resources.FindObjectsOfTypeAll(Il2CppType.Of<RawImage>());
                            if (rawImages != null)
                            {
                                for (int i = 0; i < rawImages.Length; i++)
                                {
                                    var ri = rawImages[i]?.TryCast<RawImage>();
                                    if (ri == null) continue;
                                    var rtex = ri.texture;
                                    if (rtex != null && rtex.Pointer == origPtr)
                                    {
                                        ri.texture = smallRt;
                                    }
                                }
                            }

                            _createdPortraitRTs.Add(smallRt);
                            try { origRt.Release(); } catch { }

                            if (VramOptimizerPlugin.VerboseLog.Value)
                            {
                                VramOptimizerPlugin.LogSource.LogInfo(
                                    $"[SidePortrait] Shrunk '{origName}' {origW}x{origH} -> {dstW}x{dstH} ARGB32"
                                );
                            }
                        }
                    }
                }

                if (VramOptimizerPlugin.VerboseLog.Value && _optimizedPortraitInstances.Add(instance.Pointer))
                {
                    VramOptimizerPlugin.LogSource.LogInfo(
                        $"[SidePortrait] Optimized camera={(cam != null ? cam.name : "null")}, limitRefreshRate=True, HDR=False, MSAA=False"
                    );
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[SidePortrait] Error: {ex.Message}");
            }
        }

        internal static int OptimizeReflectionProbesInScene(Scene scene)
        {
            if (!VramOptimizerPlugin.OptimizeRealtimeReflectionProbes.Value) return 0;

            int affected = 0;
            try
            {
                var rawObjs = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<ReflectionProbe>(), true);
                if (rawObjs == null) return 0;

                bool disable = VramOptimizerPlugin.DisableRealtimeReflectionProbes.Value;
                for (int i = 0; i < rawObjs.Length; i++)
                {
                    var probe = rawObjs[i]?.TryCast<ReflectionProbe>();
                    if (probe == null) continue;
                    if (probe.mode != ReflectionProbeMode.Realtime) continue;
                    if (scene.IsValid() && probe.gameObject != null && probe.gameObject.scene != scene) continue;

                    if (disable)
                    {
                        if (probe.enabled)
                        {
                            probe.enabled = false;
                            affected++;
                        }
                    }
                    else
                    {
                        probe.hdr = false;
                        probe.resolution = 64;
                        probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
                        affected++;
                    }
                }

                if (affected > 0 && VramOptimizerPlugin.VerboseLog.Value)
                {
                    string action = disable ? "disabled" : "downgraded(64px/LDR/ViaScripting)";
                    VramOptimizerPlugin.LogSource.LogInfo(
                        $"[ReflectionProbe] Scene '{scene.name}': {action} {affected} realtime probe(s)."
                    );
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[ReflectionProbe] Error: {ex.Message}");
            }
            return affected;
        }

        internal static int ReleaseDressPinsFor(DressManager dm)
        {
            int released = 0;
            if (dm == null) return 0;
            try
            {
                var pins = dm.dressBundlePins;
                if (pins == null || pins.Count == 0) return 0;

                var toRelease = new List<AsyncOperationHandle>(pins.Count);
                var enumerator = pins.GetEnumerator();
                while (enumerator.MoveNext())
                {
                    toRelease.Add(enumerator.Current.Value);
                }
                pins.Clear();

                for (int j = 0; j < toRelease.Count; j++)
                {
                    try
                    {
                        var h = toRelease[j];
                        if (h.IsValid())
                        {
                            DressManager.ReleaseBundlePin(h);
                            released++;
                        }
                    }
                    catch (Exception ex)
                    {
                        VramOptimizerPlugin.LogSource.LogWarning($"[DressPins] ReleaseBundlePin error: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[DressPins] Error releasing for DressManager: {ex.Message}");
            }
            return released;
        }

        internal static int ReleaseDressPins()
        {
            int released = 0;
            try
            {
                var rawDms = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<DressManager>(), true);
                if (rawDms == null) return 0;

                for (int i = 0; i < rawDms.Length; i++)
                {
                    var dm = rawDms[i]?.TryCast<DressManager>();
                    if (dm == null) continue;
                    released += ReleaseDressPinsFor(dm);
                }

                if (released > 0 && VramOptimizerPlugin.VerboseLog.Value)
                {
                    VramOptimizerPlugin.LogSource.LogInfo($"[DressPins] Released {released} pinned bundle handle(s).");
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[DressPins] Error: {ex.Message}");
            }
            return released;
        }

        internal static int PruneUnusedSpriteCache()
        {
            int released = 0;
            try
            {
                var activeSpritePtrs = new HashSet<IntPtr>();
                var rawImages = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<Image>(), false);
                if (rawImages != null)
                {
                    for (int i = 0; i < rawImages.Length; i++)
                    {
                        var img = rawImages[i]?.TryCast<Image>();
                        if (img == null) continue;
                        var sp = img.sprite;
                        if (sp != null && sp.Pointer != IntPtr.Zero)
                        {
                            activeSpritePtrs.Add(sp.Pointer);
                        }
                    }
                }

                // 1) AddressableSpriteCache.cache
                var globalCache = AddressableSpriteCache.cache;
                if (globalCache != null && globalCache.Count > 0)
                {
                    var removeKeys = new List<string>();
                    var removeSprites = new List<Sprite>();
                    var enumerator = globalCache.GetEnumerator();
                    while (enumerator.MoveNext())
                    {
                        var kv = enumerator.Current;
                        var sp = kv.Value;
                        if (sp == null || sp.Pointer == IntPtr.Zero || !activeSpritePtrs.Contains(sp.Pointer))
                        {
                            removeKeys.Add(kv.Key);
                            removeSprites.Add(sp);
                        }
                    }

                    for (int i = 0; i < removeKeys.Count; i++)
                    {
                        globalCache.Remove(removeKeys[i]);
                        var sp = removeSprites[i];
                        if (sp != null)
                        {
                            try
                            {
                                Addressables.Release<Sprite>(sp);
                                released++;
                            }
                            catch (Exception ex)
                            {
                                if (VramOptimizerPlugin.VerboseLog.Value)
                                {
                                    VramOptimizerPlugin.LogSource.LogWarning($"[SpriteCache] Release sprite '{removeKeys[i]}' error: {ex.Message}");
                                }
                            }
                        }
                    }
                }

                // 2) DressManager.spriteHandleCache
                var rawDms = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<DressManager>(), true);
                if (rawDms != null)
                {
                    for (int i = 0; i < rawDms.Length; i++)
                    {
                        var dm = rawDms[i]?.TryCast<DressManager>();
                        if (dm == null) continue;
                        var shCache = dm.spriteHandleCache;
                        if (shCache == null || shCache.Count == 0) continue;

                        var removeKeys = new List<string>();
                        var removeHandles = new List<AsyncOperationHandle<Sprite>>();
                        var enumerator = shCache.GetEnumerator();
                        while (enumerator.MoveNext())
                        {
                            var kv = enumerator.Current;
                            var h = kv.Value;
                            Sprite res = null;
                            if (h.IsValid() && h.Status == AsyncOperationStatus.Succeeded)
                            {
                                res = h.Result;
                            }
                            if (res == null || res.Pointer == IntPtr.Zero || !activeSpritePtrs.Contains(res.Pointer))
                            {
                                removeKeys.Add(kv.Key);
                                removeHandles.Add(h);
                            }
                        }

                        for (int j = 0; j < removeKeys.Count; j++)
                        {
                            shCache.Remove(removeKeys[j]);
                            var h = removeHandles[j];
                            if (h.IsValid())
                            {
                                try
                                {
                                    Addressables.Release<Sprite>(h);
                                    released++;
                                }
                                catch (Exception ex)
                                {
                                    if (VramOptimizerPlugin.VerboseLog.Value)
                                    {
                                        VramOptimizerPlugin.LogSource.LogWarning($"[SpriteHandleCache] Release '{removeKeys[j]}' error: {ex.Message}");
                                    }
                                }
                            }
                        }
                    }
                }

                if (released > 0 && VramOptimizerPlugin.VerboseLog.Value)
                {
                    VramOptimizerPlugin.LogSource.LogInfo($"[SpriteCache] Pruned & released {released} unused sprite/handle entry(s) (active UI sprites={activeSpritePtrs.Count}).");
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[SpriteCache] Error: {ex.Message}");
            }
            return released;
        }

        internal static int UnloadIdleAudioClips(string reason)
        {
            if (!VramOptimizerPlugin.UnloadIdleAudioClips.Value) return 0;

            int unloaded = 0;
            long freedBytes = 0L;
            try
            {
                var playingPtrs = new HashSet<IntPtr>();
                var rawSources = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<AudioSource>(), true);
                if (rawSources != null)
                {
                    for (int i = 0; i < rawSources.Length; i++)
                    {
                        var src = rawSources[i]?.TryCast<AudioSource>();
                        if (src == null || !src.isPlaying) continue;
                        var clip = src.clip;
                        if (clip != null && clip.Pointer != IntPtr.Zero)
                        {
                            playingPtrs.Add(clip.Pointer);
                        }
                    }
                }

                var rawClips = Resources.FindObjectsOfTypeAll(Il2CppType.Of<AudioClip>());
                if (rawClips != null)
                {
                    for (int i = 0; i < rawClips.Length; i++)
                    {
                        var clip = rawClips[i]?.TryCast<AudioClip>();
                        if (clip == null || clip.Pointer == IntPtr.Zero) continue;
                        if (playingPtrs.Contains(clip.Pointer)) continue;
                        if (clip.loadState != AudioDataLoadState.Loaded) continue;

                        long b = Profiler.GetRuntimeMemorySizeLong(clip);
                        if (b <= 0 && clip.samples > 0 && clip.channels > 0)
                        {
                            b = (long)clip.samples * clip.channels * 2L;
                        }
                        if (clip.UnloadAudioData())
                        {
                            unloaded++;
                            freedBytes += b;
                        }
                    }
                }

                if (unloaded > 0 && VramOptimizerPlugin.VerboseLog.Value)
                {
                    VramOptimizerPlugin.LogSource.LogInfo(
                        $"[Audio] ({reason}) Unloaded {unloaded} idle AudioClip(s) (est. ~{freedBytes / (1024f * 1024f):F1} MB)."
                    );
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Audio] Error ({reason}): {ex.Message}");
            }
            return unloaded;
        }

        internal static void TriggerUnloadUnusedAssets(bool force)
        {
            float now = Time.realtimeSinceStartup;
            float cooldown = Mathf.Max(0f, VramOptimizerPlugin.CleanupCooldownSeconds.Value);
            if (!force && (now - _lastUnloadTime) < cooldown)
            {
                return;
            }
            _lastUnloadTime = now;

            try
            {
                Resources.UnloadUnusedAssets();
                try { Il2CppSystem.GC.GetTotalMemory(true); } catch { }
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
                bool trimmed = false;
                if (VramOptimizerPlugin.TrimProcessWorkingSet.Value)
                {
                    try { trimmed = EmptyWorkingSet(GetCurrentProcess()); } catch { }
                }
                if (VramOptimizerPlugin.VerboseLog.Value)
                {
                    VramOptimizerPlugin.LogSource.LogInfo($"[Cleanup] UnloadUnusedAssets + DualGC triggered (force={force}, trimWS={trimmed}).");
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Cleanup] Error: {ex.Message}");
            }
        }

        internal static void LogMemoryBreakdown()
        {
            try
            {
                const float invMB = 1f / (1024f * 1024f);
                var sb = new System.Text.StringBuilder(4096);

                float wsMB = 0f, privMB = 0f;
                try
                {
                    var pmc = new PROCESS_MEMORY_COUNTERS_EX();
                    pmc.cb = (uint)Marshal.SizeOf<PROCESS_MEMORY_COUNTERS_EX>();
                    if (GetProcessMemoryInfo(GetCurrentProcess(), out pmc, pmc.cb))
                    {
                        wsMB = pmc.WorkingSetSize.ToUInt64() * invMB;
                        privMB = pmc.PrivateUsage.ToUInt64() * invMB;
                    }
                }
                catch { }

                float uAlloc = Profiler.GetTotalAllocatedMemoryLong() * invMB;
                float uRes = Profiler.GetTotalReservedMemoryLong() * invMB;
                float uUnused = Profiler.GetTotalUnusedReservedMemoryLong() * invMB;
                float uMonoUsed = Profiler.GetMonoUsedSizeLong() * invMB;
                float uMonoHeap = Profiler.GetMonoHeapSizeLong() * invMB;
                float uTemp = Profiler.GetTempAllocatorSize() * invMB;
                float uGfx = Profiler.GetAllocatedMemoryForGraphicsDriver() * invMB;
                float netGc = GC.GetTotalMemory(false) * invMB;

                sb.Append($"[Diag:Memory] Win32 WS={wsMB:F1}MB Priv={privMB:F1}MB | ");
                sb.Append($"Unity Alloc={uAlloc:F1}MB Res={uRes:F1}MB Unused={uUnused:F1}MB ");
                sb.Append($"IL2CPP={uMonoUsed:F1}/{uMonoHeap:F1}MB Temp={uTemp:F1}MB GfxDrv={uGfx:F1}MB | ");
                sb.Append($"Net6GC={netGc:F1}MB");

                // 1) Loaded AssetBundles
                try
                {
                    var bundles = AssetBundle.GetAllLoadedAssetBundles_Native();
                    int bCnt = bundles != null ? bundles.Length : 0;
                    long bTot = 0L;
                    var bList = new List<(string name, long bytes)>(bCnt);
                    if (bundles != null)
                    {
                        for (int i = 0; i < bundles.Length; i++)
                        {
                            var ab = bundles[i];
                            if (ab == null) continue;
                            long b = Profiler.GetRuntimeMemorySizeLong(ab);
                            bTot += b;
                            bList.Add((string.IsNullOrEmpty(ab.name) ? "<unnamed>" : ab.name, b));
                        }
                    }
                    bList.Sort((a, b) => b.bytes.CompareTo(a.bytes));
                    sb.Append($"\n  -- AssetBundles: count={bCnt} ({bTot * invMB:F1} MB) --");
                    int bTake = Math.Min(20, bList.Count);
                    for (int i = 0; i < bTake; i++)
                    {
                        sb.Append($"\n    AB#{i + 1,2} {bList[i].bytes * invMB,6:F2} MB | {bList[i].name}");
                    }
                }
                catch (Exception ex)
                {
                    sb.Append($"\n  -- AssetBundles error: {ex.Message} --");
                }

                // 2) Meshes
                try
                {
                    var rawMeshes = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Mesh>());
                    int mCnt = rawMeshes != null ? rawMeshes.Length : 0;
                    int rwCnt = 0;
                    long mTot = 0L, rwTot = 0L;
                    var mList = new List<(string name, long bytes, int verts, bool rw)>(256);
                    if (rawMeshes != null)
                    {
                        for (int i = 0; i < rawMeshes.Length; i++)
                        {
                            var mesh = rawMeshes[i]?.TryCast<Mesh>();
                            if (mesh == null) continue;
                            long b = Profiler.GetRuntimeMemorySizeLong(mesh);
                            bool rw = mesh.isReadable;
                            mTot += b;
                            if (rw) { rwCnt++; rwTot += b; }
                            if (b >= 256 * 1024)
                            {
                                mList.Add((string.IsNullOrEmpty(mesh.name) ? "<unnamed>" : mesh.name, b, mesh.vertexCount, rw));
                            }
                        }
                    }
                    mList.Sort((a, b) => b.bytes.CompareTo(a.bytes));
                    sb.Append($"\n  -- Meshes: count={mCnt} ({mTot * invMB:F1} MB), readable={rwCnt} ({rwTot * invMB:F1} MB) --");
                    int mTake = Math.Min(15, mList.Count);
                    for (int i = 0; i < mTake; i++)
                    {
                        var e = mList[i];
                        sb.Append($"\n    M#{i + 1,2} {e.bytes * invMB,6:F2} MB | v={e.verts,-7} | rw={e.rw,-5} | {e.name}");
                    }
                }
                catch (Exception ex)
                {
                    sb.Append($"\n  -- Meshes error: {ex.Message} --");
                }

                // 3) AudioClips
                try
                {
                    var rawClips = Resources.FindObjectsOfTypeAll(Il2CppType.Of<AudioClip>());
                    int aCnt = rawClips != null ? rawClips.Length : 0;
                    int aLoaded = 0;
                    long aTot = 0L;
                    var aList = new List<(string name, long bytes, string state, int ch, int hz, int samples)>(128);
                    if (rawClips != null)
                    {
                        for (int i = 0; i < rawClips.Length; i++)
                        {
                            var c = rawClips[i]?.TryCast<AudioClip>();
                            if (c == null) continue;
                            var st = c.loadState;
                            if (st == AudioDataLoadState.Loaded) aLoaded++;
                            long b = Profiler.GetRuntimeMemorySizeLong(c);
                            aTot += b;
                            if (b >= 128 * 1024)
                            {
                                aList.Add((string.IsNullOrEmpty(c.name) ? "<unnamed>" : c.name, b, st.ToString(), c.channels, c.frequency, c.samples));
                            }
                        }
                    }
                    aList.Sort((a, b) => b.bytes.CompareTo(a.bytes));
                    sb.Append($"\n  -- AudioClips: count={aCnt} (Loaded={aLoaded}, {aTot * invMB:F1} MB) --");
                    int aTake = Math.Min(15, aList.Count);
                    for (int i = 0; i < aTake; i++)
                    {
                        var e = aList[i];
                        sb.Append($"\n    A#{i + 1,2} {e.bytes * invMB,6:F2} MB | {e.state,-8} | {e.ch}ch {e.hz}Hz {e.samples}s | {e.name}");
                    }
                }
                catch (Exception ex)
                {
                    sb.Append($"\n  -- AudioClips error: {ex.Message} --");
                }

                // 4) AnimationClips
                try
                {
                    var rawAnims = Resources.FindObjectsOfTypeAll(Il2CppType.Of<AnimationClip>());
                    int anCnt = rawAnims != null ? rawAnims.Length : 0;
                    long anTot = 0L;
                    var anList = new List<(string name, long bytes, float len)>(128);
                    if (rawAnims != null)
                    {
                        for (int i = 0; i < rawAnims.Length; i++)
                        {
                            var ac = rawAnims[i]?.TryCast<AnimationClip>();
                            if (ac == null) continue;
                            long b = Profiler.GetRuntimeMemorySizeLong(ac);
                            anTot += b;
                            if (b >= 64 * 1024)
                            {
                                anList.Add((string.IsNullOrEmpty(ac.name) ? "<unnamed>" : ac.name, b, ac.length));
                            }
                        }
                    }
                    anList.Sort((a, b) => b.bytes.CompareTo(a.bytes));
                    sb.Append($"\n  -- AnimationClips: count={anCnt} ({anTot * invMB:F1} MB) --");
                    int anTake = Math.Min(10, anList.Count);
                    for (int i = 0; i < anTake; i++)
                    {
                        var e = anList[i];
                        sb.Append($"\n    AN#{i + 1,2} {e.bytes * invMB,6:F2} MB | {e.len,5:F1}s | {e.name}");
                    }
                }
                catch (Exception ex)
                {
                    sb.Append($"\n  -- AnimationClips error: {ex.Message} --");
                }

                // 5) Readable Texture2D CPU copies
                try
                {
                    var rawTex = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Texture2D>());
                    int rCnt = 0;
                    long rTot = 0L;
                    var rList = new List<(string name, int w, int h, string fmt, long bytes)>(64);
                    if (rawTex != null)
                    {
                        for (int i = 0; i < rawTex.Length; i++)
                        {
                            var t = rawTex[i]?.TryCast<Texture2D>();
                            if (t == null || !t.isReadable) continue;
                            long b = Profiler.GetRuntimeMemorySizeLong(t);
                            rCnt++;
                            rTot += b;
                            if (b >= 256 * 1024)
                            {
                                rList.Add((string.IsNullOrEmpty(t.name) ? "<unnamed>" : t.name, t.width, t.height, t.format.ToString(), b));
                            }
                        }
                    }
                    rList.Sort((a, b) => b.bytes.CompareTo(a.bytes));
                    sb.Append($"\n  -- Readable Texture2D: count={rCnt} ({rTot * invMB:F1} MB) --");
                    int rTake = Math.Min(15, rList.Count);
                    for (int i = 0; i < rTake; i++)
                    {
                        var e = rList[i];
                        sb.Append($"\n    RTex#{i + 1,2} {e.bytes * invMB,6:F2} MB | {e.w}x{e.h} {e.fmt} | {e.name}");
                    }
                }
                catch (Exception ex)
                {
                    sb.Append($"\n  -- Readable Texture2D error: {ex.Message} --");
                }

                // 6) Other object totals
                try
                {
                    int mcCnt = Resources.FindObjectsOfTypeAll(Il2CppType.Of<MeshCollider>())?.Length ?? 0;
                    var tds = Resources.FindObjectsOfTypeAll(Il2CppType.Of<TerrainData>());
                    long tdBytes = 0L;
                    if (tds != null)
                    {
                        for (int i = 0; i < tds.Length; i++) tdBytes += Profiler.GetRuntimeMemorySizeLong(tds[i]);
                    }
                    var fonts = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Font>());
                    long fontBytes = 0L;
                    if (fonts != null)
                    {
                        for (int i = 0; i < fonts.Length; i++) fontBytes += Profiler.GetRuntimeMemorySizeLong(fonts[i]);
                    }
                    var tas = Resources.FindObjectsOfTypeAll(Il2CppType.Of<TextAsset>());
                    long taBytes = 0L;
                    if (tas != null)
                    {
                        for (int i = 0; i < tas.Length; i++) taBytes += Profiler.GetRuntimeMemorySizeLong(tas[i]);
                    }
                    int goCnt = Resources.FindObjectsOfTypeAll(Il2CppType.Of<GameObject>())?.Length ?? 0;
                    int matCnt = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Material>())?.Length ?? 0;
                    int shdCnt = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Shader>())?.Length ?? 0;

                    sb.Append($"\n  -- Others: MeshCollider={mcCnt} | TerrainData={tds?.Length ?? 0}({tdBytes * invMB:F1}MB) | ");
                    sb.Append($"TTF_Font={fonts?.Length ?? 0}({fontBytes * invMB:F1}MB) | TextAsset={tas?.Length ?? 0}({taBytes * invMB:F1}MB) | ");
                    sb.Append($"GO={goCnt} | Mat={matCnt} | Shader={shdCnt}");
                }
                catch (Exception ex)
                {
                    sb.Append($"\n  -- Others error: {ex.Message} --");
                }

                VramOptimizerPlugin.LogSource.LogInfo(sb.ToString());
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Diag:Memory] Error: {ex.Message}");
            }
        }

        internal static int OptimizeAndPruneDynamicFontAtlases(string reason, bool forceClearExtraPages)
        {
            if (!VramOptimizerPlugin.OptimizeDynamicFontAtlases.Value || !forceClearExtraPages) return 0;

            int clearedFonts = 0;
            float freedMB = 0f;
            int refreshedTexts = 0;

            try
            {
                var rawFonts = Resources.FindObjectsOfTypeAll(Il2CppType.Of<TMP_FontAsset>());
                if (rawFonts == null) return 0;

                for (int i = 0; i < rawFonts.Length; i++)
                {
                    var font = rawFonts[i]?.TryCast<TMP_FontAsset>();
                    if (font == null) continue;

                    // Safety gate: ONLY clear multi-page Dynamic fonts backed by a valid sourceFontFile.
                    // Never mutate atlasWidth/atlasHeight (prevents native FontEngine out-of-bounds crash).
                    if (font.atlasPopulationMode != AtlasPopulationMode.Dynamic || font.sourceFontFile == null)
                    {
                        continue;
                    }

                    int pageCount = font.atlasTextureCount;
                    if (pageCount <= 1) continue;

                    long prevBytes = 0L;
                    var pages = font.atlasTextures;
                    if (pages != null)
                    {
                        for (int p = 0; p < pages.Length; p++)
                        {
                            var tex = pages[p];
                            if (tex != null && tex.width > 0 && tex.height > 0)
                            {
                                prevBytes += (long)tex.width * tex.height;
                            }
                        }
                    }

                    try
                    {
                        font.ClearFontAssetData(true);
                        clearedFonts++;
                        freedMB += prevBytes / (1024f * 1024f);
                        if (VramOptimizerPlugin.VerboseLog.Value)
                        {
                            VramOptimizerPlugin.LogSource.LogInfo(
                                $"[Fonts] Cleared multi-page dynamic font '{font.name}' (pages={pageCount}, prev~{prevBytes / (1024f * 1024f):F1}MB)"
                            );
                        }
                    }
                    catch (Exception ex)
                    {
                        VramOptimizerPlugin.LogSource.LogWarning($"[Fonts] ClearFontAssetData failed for '{font.name}': {ex.Message}");
                    }
                }

                if (clearedFonts > 0)
                {
                    var rawTexts = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<TMP_Text>(), false);
                    if (rawTexts != null)
                    {
                        for (int i = 0; i < rawTexts.Length; i++)
                        {
                            var txt = rawTexts[i]?.TryCast<TMP_Text>();
                            if (txt == null || !txt.isActiveAndEnabled) continue;
                            try
                            {
                                txt.ForceMeshUpdate(false, true);
                                refreshedTexts++;
                            }
                            catch
                            {
                                // Skip transient destroyed text objects
                            }
                        }
                    }

                    if (VramOptimizerPlugin.VerboseLog.Value)
                    {
                        VramOptimizerPlugin.LogSource.LogInfo(
                            $"[Fonts] ({reason}) Cleared {clearedFonts} multi-page dynamic TMP_FontAsset(s) (prev ~{freedMB:F1} MB, refreshed {refreshedTexts} active TMP_Text)."
                        );
                    }
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Fonts] Error ({reason}): {ex.Message}");
            }

            return clearedFonts;
        }

        internal static void LogRenderTextureBreakdown()
        {
            try
            {
                var rawRts = Resources.FindObjectsOfTypeAll(Il2CppType.Of<RenderTexture>());
                if (rawRts == null) return;

                var groups = new Dictionary<string, (int count, long totalBytes)>();
                int totalCount = 0;
                long totalBytes = 0L;

                for (int i = 0; i < rawRts.Length; i++)
                {
                    var rt = rawRts[i]?.TryCast<RenderTexture>();
                    if (rt == null) continue;
                    totalCount++;

                    long bytes = Profiler.GetRuntimeMemorySizeLong(rt);
                    if (bytes <= 0) bytes = (long)rt.width * rt.height * 4L;
                    totalBytes += bytes;

                    string rname = string.IsNullOrEmpty(rt.name) ? "<unnamed>" : rt.name;
                    string key = $"{rname} | {rt.width}x{rt.height} | {rt.graphicsFormat} | d={rt.depthStencilFormat} | AA={rt.antiAliasing} | mip={rt.useMipMap} | cr={rt.IsCreated()}";
                    if (groups.TryGetValue(key, out var existing))
                    {
                        groups[key] = (existing.count + 1, existing.totalBytes + bytes);
                    }
                    else
                    {
                        groups[key] = (1, bytes);
                    }
                }

                var sorted = new List<(string key, int count, long totalBytes)>(groups.Count);
                foreach (var kv in groups)
                {
                    sorted.Add((kv.Key, kv.Value.count, kv.Value.totalBytes));
                }
                sorted.Sort((a, b) => b.totalBytes.CompareTo(a.totalBytes));

                var sb = new System.Text.StringBuilder(1024);
                sb.Append($"[Diag:RenderTextures] total={totalCount} ({totalBytes / (1024f * 1024f):F1} MB), uniqueGroups={sorted.Count}:");
                int take = Math.Min(40, sorted.Count);
                for (int i = 0; i < take; i++)
                {
                    var g = sorted[i];
                    sb.Append($"\n  RT#{i + 1,2} {g.totalBytes / (1024f * 1024f),6:F1} MB (x{g.count,-2}) | {g.key}");
                }
                VramOptimizerPlugin.LogSource.LogInfo(sb.ToString());
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Diag:RenderTextures] Error: {ex.Message}");
            }
        }

        internal static void LogFontAtlasBreakdown()
        {
            try
            {
                // Build TMP_FontAsset -> Atlas Texture ownership map first
                var rawFonts = Resources.FindObjectsOfTypeAll(Il2CppType.Of<TMP_FontAsset>());
                var ownerMap = new Dictionary<IntPtr, string>();
                var fontLines = new System.Text.StringBuilder(1024);

                if (rawFonts != null)
                {
                    fontLines.Append($"\n  -- TMP_FontAsset instances ({rawFonts.Length}) --");
                    for (int i = 0; i < rawFonts.Length; i++)
                    {
                        var f = rawFonts[i]?.TryCast<TMP_FontAsset>();
                        if (f == null) continue;
                        int fid = f.GetInstanceID();
                        string srcName = f.sourceFontFile != null ? f.sourceFontFile.name : "NULL";
                        int pCnt = f.atlasTextureCount;
                        long pBytes = 0L;
                        var pSizes = new System.Text.StringBuilder();
                        var pages = f.atlasTextures;
                        if (pages != null)
                        {
                            for (int p = 0; p < pages.Length; p++)
                            {
                                var tex = pages[p];
                                if (tex == null) continue;
                                if (tex.Pointer != IntPtr.Zero && !ownerMap.ContainsKey(tex.Pointer))
                                {
                                    ownerMap[tex.Pointer] = $"{f.name}#{fid}[p{p}]";
                                }
                                if (pSizes.Length > 0) pSizes.Append(",");
                                pSizes.Append($"{tex.width}x{tex.height}");
                                if (tex.width > 0 && tex.height > 0) pBytes += (long)tex.width * tex.height;
                            }
                        }
                        var mainTex = f.atlasTexture;
                        if (mainTex != null && mainTex.Pointer != IntPtr.Zero && !ownerMap.ContainsKey(mainTex.Pointer))
                        {
                            ownerMap[mainTex.Pointer] = $"{f.name}#{fid}[main]";
                        }
                        int chars = f.characterTable != null ? f.characterTable.Count : 0;
                        int fbs = f.fallbackFontAssetTable != null ? f.fallbackFontAssetTable.Count : 0;
                        fontLines.Append($"\n  Font '{f.name}'#{fid} mode={f.atlasPopulationMode} src='{srcName}' multi={f.isMultiAtlasTexturesEnabled} cfg={f.atlasWidth}x{f.atlasHeight} pages={pCnt}[{pSizes}] ~{pBytes / (1024f * 1024f):F1}MB chars={chars} fb={fbs}");
                    }
                }

                // Part A: All Texture2D font/atlas/SDF >= 256 KB + individual 4K ownership dump
                var rawTex = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Texture2D>());
                var texGroups = new Dictionary<string, (int count, long totalBytes)>();
                var detail4k = new System.Text.StringBuilder(1024);
                int count4k = 0;
                int orphan4k = 0;
                long bytes4k = 0L;

                if (rawTex != null)
                {
                    for (int i = 0; i < rawTex.Length; i++)
                    {
                        var t = rawTex[i]?.TryCast<Texture2D>();
                        if (t == null) continue;
                        string n = t.name ?? "";
                        if (n.IndexOf("Font", StringComparison.OrdinalIgnoreCase) < 0 &&
                            n.IndexOf("Atlas", StringComparison.OrdinalIgnoreCase) < 0 &&
                            n.IndexOf("SDF", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            continue;
                        }
                        if (t.width <= 0 || t.height <= 0) continue;
                        long b = (long)t.width * t.height * (t.format == TextureFormat.Alpha8 || t.format == TextureFormat.R8 ? 1L : 4L);
                        if (b < 256 * 1024) continue;

                        if (t.width >= 4096 || t.height >= 4096)
                        {
                            count4k++;
                            bytes4k += b;
                            string owner = (t.Pointer != IntPtr.Zero && ownerMap.TryGetValue(t.Pointer, out var o))
                                ? o
                                : "<ORPHAN:NO_TMP_OWNER>";
                            if (owner == "<ORPHAN:NO_TMP_OWNER>") orphan4k++;
                            detail4k.Append($"\n  4K#{count4k,2} id={t.GetInstanceID()} rw={t.isReadable} hf={t.hideFlags} | {t.width}x{t.height} {t.format} | '{n}' -> owner={owner}");
                        }

                        string key = $"{n} ({t.width}x{t.height} {t.format})";
                        if (texGroups.TryGetValue(key, out var ex))
                            texGroups[key] = (ex.count + 1, ex.totalBytes + b);
                        else
                            texGroups[key] = (1, b);
                    }
                }

                var sb = new System.Text.StringBuilder(2048);
                sb.Append($"[Diag:FontAtlases] 4K_FontTexCount={count4k} ({bytes4k / (1024f * 1024f):F1} MB, orphans={orphan4k}), groups={texGroups.Count}:");
                var sortedTex = new List<(string key, int count, long totalBytes)>(texGroups.Count);
                foreach (var kv in texGroups) sortedTex.Add((kv.Key, kv.Value.count, kv.Value.totalBytes));
                sortedTex.Sort((a, b) => b.totalBytes.CompareTo(a.totalBytes));
                for (int i = 0; i < sortedTex.Count; i++)
                {
                    var g = sortedTex[i];
                    sb.Append($"\n  Tex x{g.count,-2} {g.totalBytes / (1024f * 1024f),6:F1} MB | {g.key}");
                }

                if (detail4k.Length > 0)
                {
                    sb.Append("\n  -- 4K Font Atlas Ownership Detail --");
                    sb.Append(detail4k);
                }

                sb.Append(fontLines);

                VramOptimizerPlugin.LogSource.LogInfo(sb.ToString());
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Diag:FontAtlases] Error: {ex.Message}");
            }
        }

        internal static (int unloadedStaticTex, int clearedDynFonts, float estimatedSavedMB) DeduplicateFontAtlases(string reason)
        {
            bool doStatic = VramOptimizerPlugin.DeduplicateStaticFontAtlases.Value;
            bool doDynamic = VramOptimizerPlugin.DeduplicateDynamicFontAssets.Value;
            if (!doStatic && !doDynamic) return (0, 0, 0f);

            int unloadedStatic = 0;
            int reboundMats = 0;
            int clearedDyn = 0;
            int reboundTexts = 0;
            long savedBytes = 0L;

            try
            {
                var rawFonts = Resources.FindObjectsOfTypeAll(Il2CppType.Of<TMP_FontAsset>());
                if (rawFonts == null || rawFonts.Length < 2) return (0, 0, 0f);

                var allFonts = new List<TMP_FontAsset>(rawFonts.Length);
                for (int i = 0; i < rawFonts.Length; i++)
                {
                    var f = rawFonts[i]?.TryCast<TMP_FontAsset>();
                    if (f != null) allFonts.Add(f);
                }
                if (allFonts.Count < 2) return (0, 0, 0f);

                // Sort ascending by InstanceID magnitude so built-in sharedassets1 fonts are ALWAYS the canonical master.
                allFonts.Sort((a, b) => Math.Abs(a.GetInstanceID()).CompareTo(Math.Abs(b.GetInstanceID())));

                // ---- Part A: Static duplicate font atlases (Font_SC / Font_TC / Font_Japanese) ----
                if (doStatic)
                {
                    var staticGroups = new Dictionary<string, List<TMP_FontAsset>>();
                    for (int i = 0; i < allFonts.Count; i++)
                    {
                        var f = allFonts[i];
                        if (f.atlasPopulationMode != AtlasPopulationMode.Static) continue;
                        var mainTex = f.atlasTexture;
                        if (mainTex == null || mainTex.width < 1024 || mainTex.height < 1024) continue;

                        int charCnt = f.characterTable != null ? f.characterTable.Count : -1;
                        string key = $"{f.name}|{f.atlasWidth}x{f.atlasHeight}|{charCnt}";
                        if (!staticGroups.TryGetValue(key, out var list))
                        {
                            list = new List<TMP_FontAsset>(4);
                            staticGroups[key] = list;
                        }
                        list.Add(f);
                    }

                    var dupTexToCanon = new Dictionary<IntPtr, Texture2D>();
                    var dupTexList = new List<Texture2D>();
                    var seenDupPtrs = new HashSet<IntPtr>();
                    var canonByTexName = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

                    foreach (var kv in staticGroups)
                    {
                        var grp = kv.Value;
                        if (grp.Count == 0) continue;

                        var canon = grp[0];
                        var canonTex = canon.atlasTexture;
                        if (canonTex == null || canonTex.Pointer == IntPtr.Zero) continue;
                        if (!string.IsNullOrEmpty(canonTex.name) && canonTex.width >= 1024 && !canonByTexName.ContainsKey(canonTex.name))
                        {
                            canonByTexName[canonTex.name] = canonTex;
                        }
                        if (grp.Count < 2) continue;

                        for (int i = 1; i < grp.Count; i++)
                        {
                            var dup = grp[i];
                            var dupTex = dup.atlasTexture;
                            if (dupTex == null || dupTex.Pointer == IntPtr.Zero || dupTex.Pointer == canonTex.Pointer)
                            {
                                continue;
                            }

                            // Re-point duplicate font asset fields directly to the canonical master atlas
                            dup.m_AtlasTexture = canonTex;
                            dup.atlas = canonTex;
                            var pages = dup.m_AtlasTextures;
                            if (pages != null)
                            {
                                for (int p = 0; p < pages.Length; p++)
                                {
                                    var pt = pages[p];
                                    if (pt != null && pt.Pointer != IntPtr.Zero && pt.Pointer != canonTex.Pointer)
                                    {
                                        pages[p] = canonTex;
                                        if (seenDupPtrs.Add(pt.Pointer))
                                        {
                                            dupTexToCanon[pt.Pointer] = canonTex;
                                            dupTexList.Add(pt);
                                        }
                                    }
                                }
                            }
                            var dmat = dup.material;
                            if (dmat != null)
                            {
                                var mt = dmat.mainTexture;
                                if (mt != null && mt.Pointer == dupTex.Pointer)
                                {
                                    dmat.mainTexture = canonTex;
                                    reboundMats++;
                                }
                            }

                            if (seenDupPtrs.Add(dupTex.Pointer))
                            {
                                dupTexToCanon[dupTex.Pointer] = canonTex;
                                dupTexList.Add(dupTex);
                            }
                        }
                    }

                    // Catch orphan 4K static font atlases with no TMP_FontAsset owner
                    if (canonByTexName.Count > 0)
                    {
                        var rawAllTex = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Texture2D>());
                        if (rawAllTex != null)
                        {
                            for (int i = 0; i < rawAllTex.Length; i++)
                            {
                                var t = rawAllTex[i]?.TryCast<Texture2D>();
                                if (t == null || t.Pointer == IntPtr.Zero) continue;
                                if (t.width < 2048 && t.height < 2048) continue;
                                string tname = t.name;
                                if (string.IsNullOrEmpty(tname) || !canonByTexName.TryGetValue(tname, out var canonTex)) continue;
                                if (t.Pointer == canonTex.Pointer) continue;
                                if (!_unloadedOrphanFontPtrs.Add(t.Pointer)) continue;
                                if (seenDupPtrs.Add(t.Pointer))
                                {
                                    dupTexToCanon[t.Pointer] = canonTex;
                                    dupTexList.Add(t);
                                }
                            }
                        }
                    }

                    if (dupTexToCanon.Count > 0)
                    {
                        // Re-point every texture property on every loaded Material referencing any duplicate/orphan atlas
                        var rawMats = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Material>());
                        if (rawMats != null)
                        {
                            for (int i = 0; i < rawMats.Length; i++)
                            {
                                var mat = rawMats[i]?.TryCast<Material>();
                                if (mat == null) continue;
                                var propIds = mat.GetTexturePropertyNameIDs();
                                if (propIds != null)
                                {
                                    for (int p = 0; p < propIds.Length; p++)
                                    {
                                        int pid = propIds[p];
                                        var tex = mat.GetTexture(pid);
                                        if (tex != null && tex.Pointer != IntPtr.Zero && dupTexToCanon.TryGetValue(tex.Pointer, out var targetCanon))
                                        {
                                            mat.SetTexture(pid, targetCanon);
                                            reboundMats++;
                                        }
                                    }
                                }
                                else
                                {
                                    var mt = mat.mainTexture;
                                    if (mt != null && mt.Pointer != IntPtr.Zero && dupTexToCanon.TryGetValue(mt.Pointer, out var targetCanon))
                                    {
                                        mat.mainTexture = targetCanon;
                                        reboundMats++;
                                    }
                                }
                            }
                        }

                        // Now safely unload the duplicate 4K atlas textures
                        for (int i = 0; i < dupTexList.Count; i++)
                        {
                            var dt = dupTexList[i];
                            if (dt == null) continue;
                            long bytes = (long)dt.width * dt.height * (dt.format == TextureFormat.Alpha8 || dt.format == TextureFormat.R8 ? 1L : 4L);
                            try
                            {
                                Resources.UnloadAsset(dt);
                                unloadedStatic++;
                                savedBytes += bytes;
                            }
                            catch (Exception ex)
                            {
                                VramOptimizerPlugin.LogSource.LogWarning($"[FontDedup] UnloadAsset failed for '{dt.name}': {ex.Message}");
                            }
                        }
                    }
                }

                // ---- Part B: Dynamic duplicate fonts (e.g., 5x duplicate Font_English 2048x2048) ----
                if (doDynamic)
                {
                    var dynGroups = new Dictionary<string, List<TMP_FontAsset>>();
                    for (int i = 0; i < allFonts.Count; i++)
                    {
                        var f = allFonts[i];
                        if (f.atlasPopulationMode != AtlasPopulationMode.Dynamic || f.sourceFontFile == null) continue;
                        var mainTex = f.atlasTexture;
                        if (mainTex == null || mainTex.width < 1024 || mainTex.height < 1024) continue;

                        string key = $"{f.name}|{f.sourceFontFile.name}|{f.atlasWidth}x{f.atlasHeight}";
                        if (!dynGroups.TryGetValue(key, out var list))
                        {
                            list = new List<TMP_FontAsset>(4);
                            dynGroups[key] = list;
                        }
                        list.Add(f);
                    }

                    var dupFontToCanon = new Dictionary<IntPtr, TMP_FontAsset>();
                    var dupFontsToClear = new List<TMP_FontAsset>();

                    foreach (var kv in dynGroups)
                    {
                        var grp = kv.Value;
                        if (grp.Count < 2) continue;

                        var canon = grp[0];
                        for (int i = 1; i < grp.Count; i++)
                        {
                            var dup = grp[i];
                            if (dup.Pointer == canon.Pointer) continue;
                            dupFontToCanon[dup.Pointer] = canon;
                            dupFontsToClear.Add(dup);
                        }
                    }

                    if (dupFontToCanon.Count > 0)
                    {
                        // Re-point TMP_Text references to canonical font
                        var rawTexts = Resources.FindObjectsOfTypeAll(Il2CppType.Of<TMP_Text>());
                        if (rawTexts != null)
                        {
                            for (int i = 0; i < rawTexts.Length; i++)
                            {
                                var txt = rawTexts[i]?.TryCast<TMP_Text>();
                                if (txt == null) continue;
                                var tf = txt.font;
                                if (tf != null && tf.Pointer != IntPtr.Zero && dupFontToCanon.TryGetValue(tf.Pointer, out var targetFont))
                                {
                                    txt.font = targetFont;
                                    reboundTexts++;
                                    if (txt.isActiveAndEnabled)
                                    {
                                        try { txt.ForceMeshUpdate(false, true); } catch { }
                                    }
                                }
                            }
                        }

                        // Re-point fallbackFontAssetTable references to canonical font
                        for (int i = 0; i < allFonts.Count; i++)
                        {
                            var fbList = allFonts[i].fallbackFontAssetTable;
                            if (fbList == null || fbList.Count == 0) continue;
                            for (int j = 0; j < fbList.Count; j++)
                            {
                                var fb = fbList[j];
                                if (fb != null && fb.Pointer != IntPtr.Zero && dupFontToCanon.TryGetValue(fb.Pointer, out var targetFont))
                                {
                                    fbList[j] = targetFont;
                                }
                            }
                        }

                        // Clear duplicate dynamic font atlases (WITHOUT mutating atlasWidth/atlasHeight!)
                        for (int i = 0; i < dupFontsToClear.Count; i++)
                        {
                            var df = dupFontsToClear[i];
                            long bytes = 0L;
                            var pages = df.atlasTextures;
                            if (pages != null)
                            {
                                for (int p = 0; p < pages.Length; p++)
                                {
                                    var tex = pages[p];
                                    if (tex != null && tex.width > 0 && tex.height > 0)
                                    {
                                        bytes += (long)tex.width * tex.height;
                                    }
                                }
                            }
                            try
                            {
                                df.ClearFontAssetData(true);
                                clearedDyn++;
                                savedBytes += bytes;
                            }
                            catch (Exception ex)
                            {
                                VramOptimizerPlugin.LogSource.LogWarning($"[FontDedup] ClearFontAssetData failed for '{df.name}': {ex.Message}");
                            }
                        }
                    }
                }

                // ---- Part C: Bloated 4K dynamic fonts with tiny glyph count (e.g., English SDF 2 chars / 16 MB) ----
                if (VramOptimizerPlugin.MergeBloatedDynamicFonts.Value)
                {
                    var smallDynBySrc = new Dictionary<string, TMP_FontAsset>(StringComparer.Ordinal);
                    for (int i = 0; i < allFonts.Count; i++)
                    {
                        var f = allFonts[i];
                        if (f.atlasPopulationMode != AtlasPopulationMode.Dynamic || f.sourceFontFile == null) continue;
                        if (f.atlasWidth > 2048 || f.atlasHeight > 2048) continue;
                        string sName = f.sourceFontFile.name;
                        if (!string.IsNullOrEmpty(sName) && !smallDynBySrc.ContainsKey(sName))
                        {
                            smallDynBySrc[sName] = f;
                        }
                    }

                    var bloatedToCanon = new Dictionary<IntPtr, TMP_FontAsset>();
                    var bloatedList = new List<TMP_FontAsset>();
                    for (int i = 0; i < allFonts.Count; i++)
                    {
                        var f = allFonts[i];
                        if (f.atlasPopulationMode != AtlasPopulationMode.Dynamic || f.sourceFontFile == null) continue;
                        var mainTex = f.atlasTexture;
                        if (mainTex == null || (mainTex.width < 4096 && mainTex.height < 4096)) continue;
                        int cCnt = f.characterTable != null ? f.characterTable.Count : 0;
                        if (cCnt >= 64) continue;
                        if (!smallDynBySrc.TryGetValue(f.sourceFontFile.name, out var targetCanon) || targetCanon.Pointer == f.Pointer) continue;
                        bloatedToCanon[f.Pointer] = targetCanon;
                        bloatedList.Add(f);
                    }

                    if (bloatedToCanon.Count > 0)
                    {
                        var rawTexts = Resources.FindObjectsOfTypeAll(Il2CppType.Of<TMP_Text>());
                        if (rawTexts != null)
                        {
                            for (int i = 0; i < rawTexts.Length; i++)
                            {
                                var txt = rawTexts[i]?.TryCast<TMP_Text>();
                                if (txt == null) continue;
                                var tf = txt.font;
                                if (tf != null && tf.Pointer != IntPtr.Zero && bloatedToCanon.TryGetValue(tf.Pointer, out var targetFont))
                                {
                                    txt.font = targetFont;
                                    reboundTexts++;
                                    if (txt.isActiveAndEnabled)
                                    {
                                        try { txt.ForceMeshUpdate(false, true); } catch { }
                                    }
                                }
                            }
                        }

                        for (int i = 0; i < allFonts.Count; i++)
                        {
                            var fbList = allFonts[i].fallbackFontAssetTable;
                            if (fbList == null || fbList.Count == 0) continue;
                            for (int j = 0; j < fbList.Count; j++)
                            {
                                var fb = fbList[j];
                                if (fb != null && fb.Pointer != IntPtr.Zero && bloatedToCanon.TryGetValue(fb.Pointer, out var targetFont))
                                {
                                    fbList[j] = targetFont;
                                }
                            }
                        }

                        for (int i = 0; i < bloatedList.Count; i++)
                        {
                            var bf = bloatedList[i];
                            long bytes = 0L;
                            var pages = bf.atlasTextures;
                            if (pages != null)
                            {
                                for (int p = 0; p < pages.Length; p++)
                                {
                                    var tex = pages[p];
                                    if (tex != null && tex.width > 0 && tex.height > 0)
                                    {
                                        bytes += (long)tex.width * tex.height;
                                    }
                                }
                            }
                            try
                            {
                                bf.ClearFontAssetData(true);
                                clearedDyn++;
                                savedBytes += bytes;
                            }
                            catch (Exception ex)
                            {
                                VramOptimizerPlugin.LogSource.LogWarning($"[FontDedup] Clear bloated '{bf.name}' failed: {ex.Message}");
                            }
                        }
                    }
                }

                float savedMB = savedBytes / (1024f * 1024f);
                if (unloadedStatic > 0 || clearedDyn > 0)
                {
                    VramOptimizerPlugin.LogSource.LogInfo(
                        $"[FontDedup] ({reason}) Unloaded {unloadedStatic} static dup atlas(es) (rebound {reboundMats} mat(s)), " +
                        $"cleared {clearedDyn} dynamic dup font(s) (rebound {reboundTexts} text(s)), est. saved ~{savedMB:F1} MB!"
                    );
                }
                return (unloadedStatic, clearedDyn, savedMB);
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[FontDedup] Error ({reason}): {ex.Message}");
                return (unloadedStatic, clearedDyn, savedBytes / (1024f * 1024f));
            }
        }

        internal static void OptimizeMagicaCloth(string reason)
        {
            int targetFreq = VramOptimizerPlugin.MagicaClothSimulationFrequency.Value;
            if (targetFreq <= 0) return;
            targetFreq = Math.Clamp(targetFreq, 30, 90);
            try
            {
                var tm = MagicaManager.Time;
                if (tm == null || !tm.isValid) return;

                bool changed = false;
                if (_lastMagicaFreq != targetFreq || tm.simulationFrequency > targetFreq)
                {
                    MagicaManager.SetSimulationFrequency(targetFreq);
                    _lastMagicaFreq = targetFreq;
                    changed = true;
                }
                if (tm.maxSimulationCountPerFrame > 2)
                {
                    tm.maxSimulationCountPerFrame = 2;
                    changed = true;
                }
                if (changed && VramOptimizerPlugin.VerboseLog.Value)
                {
                    VramOptimizerPlugin.LogSource.LogInfo(
                        $"[Perf:MagicaCloth] ({reason}) Set simulationFrequency={targetFreq}Hz, maxSteps={tm.maxSimulationCountPerFrame}."
                    );
                }
            }
            catch
            {
                // MagicaManager may not be initialized yet during early boot
            }
        }

        internal static void OptimizeDynamicBonesAndNpcAnimators(string reason)
        {
            int changedBones = 0;
            int changedAnims = 0;

            if (VramOptimizerPlugin.OptimizeDynamicBones.Value)
            {
                try
                {
                    float rate = VramOptimizerPlugin.DynamicBoneUpdateRate.Value;
                    float cullDist = VramOptimizerPlugin.DynamicBoneCullDistance.Value;
                    Transform refTrans = null;
                    try { refTrans = Camera.main?.transform; } catch { }

                    var rawBones = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<DynamicBone>(), true);
                    if (rawBones != null)
                    {
                        for (int i = 0; i < rawBones.Length; i++)
                        {
                            var db = rawBones[i]?.TryCast<DynamicBone>();
                            if (db == null) continue;
                            bool touched = false;
                            if (rate > 0f && (db.m_UpdateRate <= 0f || db.m_UpdateRate > rate))
                            {
                                db.m_UpdateRate = rate;
                                touched = true;
                            }
                            if (cullDist > 0f)
                            {
                                if (!db.m_DistantDisable)
                                {
                                    db.m_DistantDisable = true;
                                    touched = true;
                                }
                                if (db.m_DistanceToObject <= 0f || db.m_DistanceToObject > cullDist)
                                {
                                    db.m_DistanceToObject = cullDist;
                                    touched = true;
                                }
                                if (db.m_ReferenceObject == null && refTrans != null)
                                {
                                    db.m_ReferenceObject = refTrans;
                                    touched = true;
                                }
                            }
                            if (touched) changedBones++;
                        }
                    }
                }
                catch (Exception ex)
                {
                    VramOptimizerPlugin.LogSource.LogWarning($"[Perf:DynBone] Error ({reason}): {ex.Message}");
                }
            }

            if (VramOptimizerPlugin.CullOffscreenNpcAnimators.Value)
            {
                try
                {
                    var npcStateType = Il2CppType.Of<ProjectTarkovH.NPCStateControl>();
                    var npcMoveType = Il2CppType.Of<NPCMovementController>();
                    var rawAnims = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<Animator>(), true);
                    if (rawAnims != null)
                    {
                        for (int i = 0; i < rawAnims.Length; i++)
                        {
                            var anim = rawAnims[i]?.TryCast<Animator>();
                            if (anim == null || anim.cullingMode != AnimatorCullingMode.AlwaysAnimate) continue;
                            bool isNpc = anim.GetComponentInParent(npcStateType) != null ||
                                         anim.GetComponentInParent(npcMoveType) != null;
                            if (!isNpc) continue;
                            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                            changedAnims++;
                        }
                    }
                }
                catch (Exception ex)
                {
                    VramOptimizerPlugin.LogSource.LogWarning($"[Perf:NpcAnim] Error ({reason}): {ex.Message}");
                }
            }

            if ((changedBones > 0 || changedAnims > 0) && VramOptimizerPlugin.VerboseLog.Value)
            {
                VramOptimizerPlugin.LogSource.LogInfo(
                    $"[Perf:DynBone/NPC] ({reason}) Tuned {changedBones} DynamicBone(s) (rate={VramOptimizerPlugin.DynamicBoneUpdateRate.Value:F0}Hz, cull={VramOptimizerPlugin.DynamicBoneCullDistance.Value:F0}m), culled {changedAnims} NPC Animator(s)."
                );
            }
        }

        internal static void OptimizePostProcessingAndFoliage(string reason)
        {
            int disabledEffects = 0;
            var fxNames = new HashSet<string>(StringComparer.Ordinal);
            int tunedFoliage = 0;

            if (VramOptimizerPlugin.DisableExpensivePostEffects.Value)
            {
                try
                {
                    var rawVols = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<PostProcessVolume>(), true);
                    if (rawVols != null)
                    {
                        for (int i = 0; i < rawVols.Length; i++)
                        {
                            var vol = rawVols[i]?.TryCast<PostProcessVolume>();
                            if (vol == null) continue;
                            var profile = vol.sharedProfile != null ? vol.sharedProfile : vol.profile;
                            var settings = profile?.settings;
                            if (settings == null) continue;

                            for (int j = 0; j < settings.Count; j++)
                            {
                                var s = settings[j];
                                if (s == null || !s.active) continue;
                                string matched = null;
                                if (s.TryCast<AmbientOcclusion>() != null) matched = "AO";
                                else if (s.TryCast<DepthOfField>() != null) matched = "DoF";
                                else if (s.TryCast<MotionBlur>() != null) matched = "MotionBlur";
                                else if (s.TryCast<ScreenSpaceReflections>() != null) matched = "SSR";

                                if (matched != null)
                                {
                                    s.active = false;
                                    disabledEffects++;
                                    fxNames.Add(matched);
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    VramOptimizerPlugin.LogSource.LogWarning($"[Perf:PostFX] Error ({reason}): {ex.Message}");
                }
            }

            float maxGrass = VramOptimizerPlugin.FoliageMaxGrassDistance.Value;
            if (maxGrass > 0f)
            {
                try
                {
                    var rawFol = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<CritiasFoliage.FoliageRenderer>(), true);
                    if (rawFol != null)
                    {
                        for (int i = 0; i < rawFol.Length; i++)
                        {
                            var fr = rawFol[i]?.TryCast<CritiasFoliage.FoliageRenderer>();
                            if (fr == null) continue;
                            if (fr.m_MaxDistanceGrass > maxGrass)
                            {
                                fr.m_MaxDistanceGrass = maxGrass;
                                fr.m_MaxDistanceGrassSqr = maxGrass * maxGrass;
                                tunedFoliage++;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    VramOptimizerPlugin.LogSource.LogWarning($"[Perf:Foliage] Error ({reason}): {ex.Message}");
                }
            }

            if ((disabledEffects > 0 || tunedFoliage > 0) && VramOptimizerPlugin.VerboseLog.Value)
            {
                string fxList = fxNames.Count > 0 ? string.Join(",", fxNames) : "none";
                VramOptimizerPlugin.LogSource.LogInfo(
                    $"[Perf:PostFX/Foliage] ({reason}) Disabled {disabledEffects} PostFX setting(s) [{fxList}], tuned {tunedFoliage} FoliageRenderer(s) (grassDist<={maxGrass:F0}m)."
                );
            }
        }

        internal static (int releasedPins, int releasedSprites) PerformFullCleanup(string reason, bool force)
        {
            int pins = ReleaseDressPins();
            int sprites = PruneUnusedSpriteCache();
            OptimizeTerrains(reason);
            OptimizePostProcessingAndFoliage(reason);
            OptimizeDynamicBonesAndNpcAnimators(reason);
            OptimizeMagicaCloth(reason);
            DownsampleSceneLightmaps(reason);
            DownsampleSceneSkybox(reason);
            DeduplicateFontAtlases(reason);
            if (VramOptimizerPlugin.OptimizeDynamicFontAtlases.Value)
            {
                OptimizeAndPruneDynamicFontAtlases(reason, true);
            }
            UnloadIdleAudioClips(reason);
            TriggerUnloadUnusedAssets(force);
            LogDiagnostics($"{reason} (releasedPins={pins}, releasedSprites={sprites})");
            return (pins, sprites);
        }

        internal static void LogDiagnostics(string tag)
        {
            try
            {
                double curTexMB = Texture.currentTextureMemory / (1024.0 * 1024.0);
                double nonStrMB = Texture.nonStreamingTextureMemory / (1024.0 * 1024.0);
                double desTexMB = Texture.desiredTextureMemory / (1024.0 * 1024.0);

                int pinCount = 0;
                int dmSpriteCount = 0;
                var rawDms = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<DressManager>(), true);
                if (rawDms != null)
                {
                    for (int i = 0; i < rawDms.Length; i++)
                    {
                        var dm = rawDms[i]?.TryCast<DressManager>();
                        if (dm == null) continue;
                        if (dm.dressBundlePins != null) pinCount += dm.dressBundlePins.Count;
                        if (dm.spriteHandleCache != null) dmSpriteCount += dm.spriteHandleCache.Count;
                    }
                }

                int globalSpriteCount = AddressableSpriteCache.cache != null ? AddressableSpriteCache.cache.Count : 0;

                int totalRtProbes = 0;
                int enabledRtProbes = 0;
                var rawProbes = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<ReflectionProbe>(), true);
                if (rawProbes != null)
                {
                    for (int i = 0; i < rawProbes.Length; i++)
                    {
                        var probe = rawProbes[i]?.TryCast<ReflectionProbe>();
                        if (probe == null || probe.mode != ReflectionProbeMode.Realtime) continue;
                        totalRtProbes++;
                        if (probe.enabled) enabledRtProbes++;
                    }
                }

                VramOptimizerPlugin.LogSource.LogInfo(
                    $"[Stats:{tag}] FPS={LastFps:F1}(1%L={LastLow1Fps:F1}) | " +
                    $"GPU='{SystemInfo.graphicsDeviceName}' ({SystemInfo.graphicsMemorySize} MB) | " +
                    $"TexMem={curTexMB:F1} MB (nonStream={nonStrMB:F1} MB, desired={desTexMB:F1} MB) | " +
                    $"mipLim={QualitySettings.globalTextureMipmapLimit}, AA={QualitySettings.antiAliasing}, casc={QualitySettings.shadowCascades} | " +
                    $"pins={pinCount}, spriteCache={globalSpriteCount}, dmSpriteHandles={dmSpriteCount} | " +
                    $"rtProbes={enabledRtProbes}/{totalRtProbes}"
                );
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[Stats] Error: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(DressManager), nameof(DressManager.BeginPresetPreload))]
    internal static class Patch_DressManager_BeginPresetPreload
    {
        [HarmonyPrefix]
        public static bool Prefix(DressManager __instance)
        {
            if (__instance == null) return true;
            if (VramOptimizerPlugin.MaxPinnedDressBundles.Value != 0) return true;

            try
            {
                __instance.presetPreloadVersion = __instance.presetPreloadVersion + 1;
                __instance._IsPresetPreloading_k__BackingField = false;
                __instance._PresetPreloadProgress_k__BackingField = 1f;
                int released = VramOptimizerCore.ReleaseDressPinsFor(__instance);
                if (VramOptimizerPlugin.VerboseLog.Value)
                {
                    VramOptimizerPlugin.LogSource.LogInfo(
                        $"[DressPreload] Blocked BeginPresetPreload() (MaxPinnedDressBundles=0, releasedExistingPins={released})."
                    );
                }
            }
            catch (Exception ex)
            {
                VramOptimizerPlugin.LogSource.LogWarning($"[DressPreload] BeginPresetPreload Prefix error: {ex.Message}");
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(DressManager), nameof(DressManager.CollectPresetBundleLocations))]
    internal static class Patch_DressManager_CollectPresetBundleLocations
    {
        [HarmonyPostfix]
        public static void Postfix(Il2CppSystem.Collections.Generic.List<IResourceLocation> __result)
        {
            if (__result == null) return;
            int maxPins = VramOptimizerPlugin.MaxPinnedDressBundles.Value;
            if (maxPins < 0) return;

            int originalCount = __result.Count;
            if (originalCount == 0) return;

            if (maxPins == 0)
            {
                __result.Clear();
                if (VramOptimizerPlugin.VerboseLog.Value)
                {
                    VramOptimizerPlugin.LogSource.LogInfo($"[DressPreload] Suppressed {originalCount} preset bundle pin(s) (MaxPinnedDressBundles=0).");
                }
            }
            else if (originalCount > maxPins)
            {
                int trimCount = originalCount - maxPins;
                __result.RemoveRange(maxPins, trimCount);
                if (VramOptimizerPlugin.VerboseLog.Value)
                {
                    VramOptimizerPlugin.LogSource.LogInfo($"[DressPreload] Trimmed {trimCount} preset bundle pin(s) ({originalCount} -> {__result.Count}).");
                }
            }
        }
    }

    [HarmonyPatch(typeof(DressManager), "PreloadBundlesAsync")]
    internal static class Patch_DressManager_PreloadBundlesAsync
    {
        [HarmonyPrefix]
        public static void Prefix(Il2CppSystem.Collections.Generic.List<IResourceLocation> bundles)
        {
            if (bundles == null) return;
            int maxPins = VramOptimizerPlugin.MaxPinnedDressBundles.Value;
            if (maxPins < 0) return;

            int originalCount = bundles.Count;
            if (originalCount == 0) return;

            if (maxPins == 0)
            {
                bundles.Clear();
                if (VramOptimizerPlugin.VerboseLog.Value)
                {
                    VramOptimizerPlugin.LogSource.LogInfo($"[DressPreload] Cleared {originalCount} bundle(s) in PreloadBundlesAsync.");
                }
            }
            else if (originalCount > maxPins)
            {
                int trimCount = originalCount - maxPins;
                bundles.RemoveRange(maxPins, trimCount);
                if (VramOptimizerPlugin.VerboseLog.Value)
                {
                    VramOptimizerPlugin.LogSource.LogInfo($"[DressPreload] Trimmed {trimCount} bundle(s) in PreloadBundlesAsync ({originalCount} -> {bundles.Count}).");
                }
            }
        }
    }

    [HarmonyPatch(typeof(ProjectTarkovH.SidePortraitQuality), nameof(ProjectTarkovH.SidePortraitQuality.OnEnable))]
    internal static class Patch_SidePortraitQuality_OnEnable
    {
        [HarmonyPostfix]
        public static void Postfix(ProjectTarkovH.SidePortraitQuality __instance)
        {
            VramOptimizerCore.OptimizeSidePortraitInstance(__instance);
        }
    }

    [HarmonyPatch(typeof(ProjectTarkovH.SidePortraitQuality), nameof(ProjectTarkovH.SidePortraitQuality.OnGraphicsSettingsChanged))]
    internal static class Patch_SidePortraitQuality_OnGraphicsSettingsChanged
    {
        [HarmonyPostfix]
        public static void Postfix(ProjectTarkovH.SidePortraitQuality __instance)
        {
            VramOptimizerCore.OptimizeSidePortraitInstance(__instance);
        }
    }

    [HarmonyPatch(typeof(ProjectTarkovH.SidePortraitQuality), nameof(ProjectTarkovH.SidePortraitQuality.Bind))]
    internal static class Patch_SidePortraitQuality_Bind
    {
        [HarmonyPostfix]
        public static void Postfix(ProjectTarkovH.SidePortraitQuality __instance)
        {
            VramOptimizerCore.OptimizeSidePortraitInstance(__instance);
        }
    }

    [HarmonyPatch(typeof(GraphicSettingsUI), nameof(GraphicSettingsUI.ApplyChangesImmediate))]
    internal static class Patch_GraphicSettingsUI_ApplyChangesImmediate
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            VramOptimizerCore.ApplyGraphicsAndTextureSettings("GraphicSettingsUI.ApplyChangesImmediate");
        }
    }

    [HarmonyPatch(typeof(GraphicSettingsUI), nameof(GraphicSettingsUI.ApplyAndSaveSettings))]
    internal static class Patch_GraphicSettingsUI_ApplyAndSaveSettings
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            VramOptimizerCore.ApplyGraphicsAndTextureSettings("GraphicSettingsUI.ApplyAndSaveSettings");
        }
    }

    internal sealed class VramDebugOverlay
    {
        private const int HistoryCapacity = 120;
        private const int ChartWidth = 360;
        private const int ChartHeight = 104;
        private const int MaxTopTextures = 10;

        private struct TextureEntry
        {
            public string Name;
            public float SizeMB;
            public string Dims;
            public string Format;
            public int Mips;
            public string Category;
        }

        // Theme palette: Cyber-Blue Debug Monitor
        private static readonly Color ColPanelBg = new Color(0.03f, 0.07f, 0.14f, 0.90f);
        private static readonly Color ColHeaderBg = new Color(0.05f, 0.17f, 0.34f, 0.96f);
        private static readonly Color ColCardBg = new Color(0.04f, 0.10f, 0.20f, 0.92f);
        private static readonly Color ColBorderCyan = new Color(0.22f, 0.74f, 0.97f, 0.78f);
        private static readonly Color ColBorderSubtle = new Color(0.23f, 0.51f, 0.96f, 0.40f);
        private static readonly Color ColTitleText = new Color(0.49f, 0.83f, 0.99f, 1f);
        private static readonly Color ColPrimaryText = new Color(0.89f, 0.95f, 1.00f, 1f);
        private static readonly Color ColMutedText = new Color(0.48f, 0.66f, 0.84f, 1f);
        private static readonly Color ColCyanText = new Color(0.22f, 0.74f, 0.97f, 1f);
        private static readonly Color ColBlueText = new Color(0.38f, 0.65f, 0.98f, 1f);
        private static readonly Color ColWarnAmber = new Color(0.98f, 0.75f, 0.14f, 1f);
        private static readonly Color ColAlertCoral = new Color(0.97f, 0.44f, 0.44f, 1f);
        private static readonly Color ColOkMint = new Color(0.29f, 0.87f, 0.50f, 1f);
        private static readonly Color ColBarFill = new Color(0.15f, 0.39f, 0.92f, 0.32f);
        private static readonly Color ColBarFillHigh = new Color(0.94f, 0.27f, 0.27f, 0.26f);
        private static readonly Color ColBarFillWarn = new Color(0.96f, 0.62f, 0.04f, 0.26f);
        private static readonly Color ColBtnBg = new Color(0.08f, 0.24f, 0.46f, 0.95f);
        private static readonly Color ColRowAlt = new Color(0.06f, 0.13f, 0.26f, 0.45f);
        private static readonly Color ColToastBg = new Color(0.06f, 0.22f, 0.40f, 0.96f);

        private static readonly Color32 ChartBg = new Color32(9, 20, 42, 235);
        private static readonly Color32 ChartGrid = new Color32(42, 96, 168, 70);
        private static readonly Color32 ChartFillBlue = new Color32(37, 99, 235, 65);
        private static readonly Color32 ChartLineBlue = new Color32(96, 165, 250, 255);
        private static readonly Color32 ChartLineCyan = new Color32(56, 189, 248, 255);

        public bool Visible;
        public Action OnCleanRequested;

        private readonly float[] _gfxHistory = new float[HistoryCapacity];
        private readonly float[] _texHistory = new float[HistoryCapacity];
        private readonly List<TextureEntry> _topTextures = new List<TextureEntry>(MaxTopTextures);

        private int _sampleCount;
        private int _writeIndex;
        private float _peakGfxMB;
        private float _peakTexMB;
        private float _lastSampleTime = -999f;
        private float _lastTexScanTime = -999f;
        private float _chartYMax = 1500f;
        private bool _hasDriverGfx;

        private float _curGfxMB;
        private float _curTexMB;
        private float _curNonStreamMB;
        private int _curPins;
        private int _curSpriteCache;
        private int _curDmSprites;
        private int _curRtEnabled;
        private int _curRtTotal;
        private int _totalScannedTex;
        private float _totalScannedMB;
        private float _catRtMB, _catLmMB, _catSkyMB, _catNoMipMB, _cat3dMB;
        private int _catRtCnt, _catLmCnt, _catSkyCnt, _catNoMipCnt, _cat3dCnt;
        private string _activeSceneName = "";
        private string _gpuName = "";
        private int _gpuVramMB;

        private readonly float[] _frameDt = new float[HistoryCapacity];
        private int _frameDtIdx;
        private int _frameDtCount;
        private float _curFps;
        private float _curFrameMs;
        private float _low1Fps;

        public void RecordFrame(float unscaledDt)
        {
            if (unscaledDt <= 0.0001f || unscaledDt > 1f) return;
            _frameDt[_frameDtIdx] = unscaledDt;
            _frameDtIdx = (_frameDtIdx + 1) % HistoryCapacity;
            if (_frameDtCount < HistoryCapacity) _frameDtCount++;
        }

        private void ComputeFpsStats()
        {
            if (_frameDtCount < 4) return;
            float sum = 0f;
            float max1 = 0f, max2 = 0f;
            for (int i = 0; i < _frameDtCount; i++)
            {
                float d = _frameDt[i];
                sum += d;
                if (d >= max1) { max2 = max1; max1 = d; }
                else if (d > max2) { max2 = d; }
            }
            float avgDt = sum / _frameDtCount;
            _curFrameMs = avgDt * 1000f;
            _curFps = avgDt > 0.0001f ? (1f / avgDt) : 0f;
            float worstDt = max2 > 0.0001f ? (max1 + max2) * 0.5f : max1;
            _low1Fps = worstDt > 0.0001f ? (1f / worstDt) : 0f;

            VramOptimizerCore.LastFps = _curFps;
            VramOptimizerCore.LastFrameMs = _curFrameMs;
            VramOptimizerCore.LastLow1Fps = _low1Fps;
        }

        private string _toastText;
        private float _toastExpireTime;

        private Texture2D _whiteTex;
        private Texture2D _chartTex;
        private Il2CppStructArray<Color32> _chartPixels;

        private bool _stylesReady;
        private GUIStyle _titleStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _smallStyle;
        private GUIStyle _kpiValueStyle;
        private GUIStyle _kpiLabelStyle;
        private GUIStyle _rowStyle;
        private GUIStyle _rowRightStyle;
        private GUIStyle _btnStyle;
        private GUIStyle _footerStyle;

        public VramDebugOverlay()
        {
            try
            {
                _gpuName = SystemInfo.graphicsDeviceName ?? "Unknown GPU";
                _gpuVramMB = SystemInfo.graphicsMemorySize;
            }
            catch
            {
                _gpuName = "GPU";
            }
        }

        public void EnsureTextures()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _whiteTex.name = "__VramOpt_White";
                _whiteTex.hideFlags = HideFlags.HideAndDontSave;
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply(false, false);
            }
            if (_chartTex == null)
            {
                _chartTex = new Texture2D(ChartWidth, ChartHeight, TextureFormat.RGBA32, false);
                _chartTex.name = "__VramOpt_Chart";
                _chartTex.filterMode = FilterMode.Bilinear;
                _chartTex.wrapMode = TextureWrapMode.Clamp;
                _chartTex.hideFlags = HideFlags.HideAndDontSave;
                _chartPixels = new Il2CppStructArray<Color32>(ChartWidth * ChartHeight);
                RedrawChart();
            }
        }

        public void Dispose()
        {
            if (_whiteTex != null)
            {
                UnityEngine.Object.Destroy(_whiteTex);
                _whiteTex = null;
            }
            if (_chartTex != null)
            {
                UnityEngine.Object.Destroy(_chartTex);
                _chartTex = null;
            }
            _chartPixels = null;
        }

        public void ShowToast(string text, float durationSeconds = 5.0f)
        {
            _toastText = text;
            _toastExpireTime = Time.realtimeSinceStartup + durationSeconds;
        }

        public void Tick(float now)
        {
            float sampleInterval = Mathf.Max(0.2f, VramOptimizerPlugin.OverlaySampleIntervalSeconds.Value);
            if ((now - _lastSampleTime) >= sampleInterval)
            {
                _lastSampleTime = now;
                ComputeFpsStats();
                SampleNow();
                if (Visible)
                {
                    EnsureTextures();
                    RedrawChart();
                }
            }

            if (Visible)
            {
                float scanInterval = Mathf.Max(0.5f, VramOptimizerPlugin.TopTexturesRefreshSeconds.Value);
                if ((now - _lastTexScanTime) >= scanInterval)
                {
                    _lastTexScanTime = now;
                    RefreshTopTextures(false);
                }
            }
        }

        public void ForceRefreshAndLog(string tag)
        {
            _lastSampleTime = Time.realtimeSinceStartup;
            _lastTexScanTime = Time.realtimeSinceStartup;
            SampleNow();
            RefreshTopTextures(true);
            EnsureTextures();
            RedrawChart();
            VramOptimizerCore.LogDiagnostics(tag);
            VramOptimizerCore.LogRenderTextureBreakdown();
            VramOptimizerCore.LogFontAtlasBreakdown();
            VramOptimizerCore.LogMemoryBreakdown();
        }

        public void SampleNow()
        {
            try
            {
                _curTexMB = (float)(Texture.currentTextureMemory / (1024.0 * 1024.0));
                _curNonStreamMB = (float)(Texture.nonStreamingTextureMemory / (1024.0 * 1024.0));

                float driverMB = 0f;
                try
                {
                    long drvBytes = Profiler.GetAllocatedMemoryForGraphicsDriver();
                    if (drvBytes > 0)
                    {
                        driverMB = (float)(drvBytes / (1024.0 * 1024.0));
                        _hasDriverGfx = true;
                    }
                }
                catch
                {
                    driverMB = 0f;
                }
                _curGfxMB = driverMB > 0f ? driverMB : _curTexMB;

                if (_curGfxMB > _peakGfxMB) _peakGfxMB = _curGfxMB;
                if (_curTexMB > _peakTexMB) _peakTexMB = _curTexMB;

                _gfxHistory[_writeIndex] = _curGfxMB;
                _texHistory[_writeIndex] = _curTexMB;
                _writeIndex = (_writeIndex + 1) % HistoryCapacity;
                if (_sampleCount < HistoryCapacity) _sampleCount++;

                var scene = SceneManager.GetActiveScene();
                _activeSceneName = scene.IsValid() ? scene.name : "-";

                // Lightweight counters (avoid scanning every object at high freq; reuse when visible)
                int pins = 0;
                int dmSp = 0;
                var rawDms = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<DressManager>(), true);
                if (rawDms != null)
                {
                    for (int i = 0; i < rawDms.Length; i++)
                    {
                        var dm = rawDms[i]?.TryCast<DressManager>();
                        if (dm == null) continue;
                        if (dm.dressBundlePins != null) pins += dm.dressBundlePins.Count;
                        if (dm.spriteHandleCache != null) dmSp += dm.spriteHandleCache.Count;
                    }
                }
                _curPins = pins;
                _curDmSprites = dmSp;
                _curSpriteCache = AddressableSpriteCache.cache != null ? AddressableSpriteCache.cache.Count : 0;

                int rtTotal = 0;
                int rtEn = 0;
                var rawProbes = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<ReflectionProbe>(), true);
                if (rawProbes != null)
                {
                    for (int i = 0; i < rawProbes.Length; i++)
                    {
                        var probe = rawProbes[i]?.TryCast<ReflectionProbe>();
                        if (probe == null || probe.mode != ReflectionProbeMode.Realtime) continue;
                        rtTotal++;
                        if (probe.enabled) rtEn++;
                    }
                }
                _curRtTotal = rtTotal;
                _curRtEnabled = rtEn;
            }
            catch
            {
                // Keep overlay resilient
            }
        }

        private static int GetUncompressedBpp(TextureFormat fmt)
        {
            switch (fmt)
            {
                case TextureFormat.Alpha8:
                case TextureFormat.R8:
                    return 1;
                case TextureFormat.RGB565:
                case TextureFormat.RGBA4444:
                case TextureFormat.ARGB4444:
                case TextureFormat.RHalf:
                case TextureFormat.RG16:
                case TextureFormat.R16:
                    return 2;
                case TextureFormat.RGB24: // expands to RGBA32 on DX11
                case TextureFormat.RGBA32:
                case TextureFormat.ARGB32:
                case TextureFormat.BGRA32:
                case TextureFormat.RFloat:
                case TextureFormat.RGHalf:
                case TextureFormat.RGB9e5Float:
                    return 4;
                case TextureFormat.RGBAHalf:
                case TextureFormat.RGFloat:
                    return 8;
                case TextureFormat.RGBAFloat:
                    return 16;
                default:
                    return 4;
            }
        }

        private static long EstimateMipChainBytes(int w, int h, TextureFormat format, int mipCount, int startMip)
        {
            if (w <= 0 || h <= 0) return 0L;
            if (mipCount < 1) mipCount = 1;
            if (startMip < 0) startMip = 0;
            if (startMip >= mipCount) startMip = mipCount - 1;

            int blockBytes = 0;
            switch (format)
            {
                case TextureFormat.DXT1:
                case TextureFormat.DXT1Crunched:
                case TextureFormat.BC4:
                case TextureFormat.ETC_RGB4:
                case TextureFormat.ETC_RGB4Crunched:
                case TextureFormat.ETC2_RGB:
                    blockBytes = 8;
                    break;
                case TextureFormat.DXT5:
                case TextureFormat.DXT5Crunched:
                case TextureFormat.BC5:
                case TextureFormat.BC6H:
                case TextureFormat.BC7:
                case TextureFormat.ETC2_RGBA8:
                case TextureFormat.ETC2_RGBA8Crunched:
                    blockBytes = 16;
                    break;
            }

            long total = 0L;
            if (blockBytes > 0)
            {
                for (int m = startMip; m < mipCount; m++)
                {
                    int mw = Math.Max(1, w >> m);
                    int mh = Math.Max(1, h >> m);
                    long bx = (mw + 3) / 4;
                    long by = (mh + 3) / 4;
                    total += bx * by * blockBytes;
                }
            }
            else
            {
                int bpp = GetUncompressedBpp(format);
                for (int m = startMip; m < mipCount; m++)
                {
                    int mw = Math.Max(1, w >> m);
                    int mh = Math.Max(1, h >> m);
                    total += (long)mw * mh * bpp;
                }
            }
            return total;
        }

        private static long EstimateTextureGpuBytes(Texture tex, string name, out string dims, out string fmt, out int mips, out string category)
        {
            dims = $"{tex.width}x{tex.height}";
            fmt = "Tex";
            mips = 1;
            category = "3D";

            var rt = tex.TryCast<RenderTexture>();
            if (rt != null)
            {
                long b = Profiler.GetRuntimeMemorySizeLong(rt);
                if (b <= 0) b = (long)rt.width * rt.height * 4L;
                fmt = "RT";
                dims = $"{rt.width}x{rt.height}";
                mips = 1;
                category = "RT";
                return b;
            }

            var t2d = tex.TryCast<Texture2D>();
            if (t2d != null)
            {
                int m = Math.Max(1, t2d.mipmapCount);
                int startMip = 0;
                if (m > 1)
                {
                    if (t2d.streamingMipmaps && t2d.loadedMipmapLevel > 0)
                    {
                        startMip = t2d.loadedMipmapLevel;
                    }
                    else if (!t2d.ignoreMipmapLimit)
                    {
                        startMip = t2d.activeMipmapLimit;
                    }
                }
                long b = EstimateMipChainBytes(t2d.width, t2d.height, t2d.format, m, startMip);
                fmt = ShortFormat(t2d.format.ToString());
                dims = $"{t2d.width}x{t2d.height}";
                mips = m;

                if (!string.IsNullOrEmpty(name) && (name.IndexOf("_LM", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Lightmap-", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    category = "LM";
                }
                else if (!string.IsNullOrEmpty(name) && (name.IndexOf("SKY", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("NightSky", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    category = "Sky";
                }
                else if (m <= 1)
                {
                    category = "NoMip";
                }
                else
                {
                    category = "3D";
                }
                return b;
            }

            var cube = tex.TryCast<Cubemap>();
            if (cube != null)
            {
                int m = Math.Max(1, cube.mipmapCount);
                long b = 6L * EstimateMipChainBytes(cube.width, cube.height, cube.format, m, 0);
                fmt = ShortFormat(cube.format.ToString()) + "C";
                dims = $"{cube.width}x{cube.height}x6";
                mips = m;
                category = "Sky";
                return b;
            }

            var t3d = tex.TryCast<Texture3D>();
            if (t3d != null)
            {
                int d = Math.Max(1, t3d.depth);
                long est = (long)t3d.width * t3d.height * d * GetUncompressedBpp(t3d.format);
                long prof = Profiler.GetRuntimeMemorySizeLong(t3d);
                fmt = "Tex3D";
                dims = $"{t3d.width}x{t3d.height}x{d}";
                mips = Math.Max(1, t3d.mipmapCount);
                category = "3D";
                return prof > est ? prof : est;
            }

            return Profiler.GetRuntimeMemorySizeLong(tex);
        }

        public void RefreshTopTextures(bool logToFile)
        {
            try
            {
                var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Texture>());
                if (all == null) return;

                var candidates = new List<(long bytes, TextureEntry entry)>(256);
                long sumBytes = 0;
                int count = 0;

                long rtB = 0, lmB = 0, skyB = 0, noMipB = 0, d3B = 0;
                int rtC = 0, lmC = 0, skyC = 0, noMipC = 0, d3C = 0;

                for (int i = 0; i < all.Length; i++)
                {
                    var tex = all[i]?.TryCast<Texture>();
                    if (tex == null) continue;
                    string name = tex.name;
                    if (!string.IsNullOrEmpty(name) && name.StartsWith("__VramOpt_")) continue;

                    long bytes = EstimateTextureGpuBytes(tex, name, out string dims, out string fmt, out int mips, out string category);
                    if (bytes <= 0) continue;
                    sumBytes += bytes;
                    count++;

                    switch (category)
                    {
                        case "RT": rtB += bytes; rtC++; break;
                        case "LM": lmB += bytes; lmC++; break;
                        case "Sky": skyB += bytes; skyC++; break;
                        case "NoMip": noMipB += bytes; noMipC++; break;
                        default: d3B += bytes; d3C++; break;
                    }

                    if (bytes < 64 * 1024) continue;

                    candidates.Add((bytes, new TextureEntry
                    {
                        Name = string.IsNullOrEmpty(name) ? "<unnamed>" : name,
                        SizeMB = (float)(bytes / (1024.0 * 1024.0)),
                        Dims = dims,
                        Format = fmt,
                        Mips = mips,
                        Category = category
                    }));
                }

                candidates.Sort((a, b) => b.bytes.CompareTo(a.bytes));

                _topTextures.Clear();
                int takeHud = Math.Min(MaxTopTextures, candidates.Count);
                for (int i = 0; i < takeHud; i++)
                {
                    _topTextures.Add(candidates[i].entry);
                }

                const float invMB = 1f / (1024f * 1024f);
                _totalScannedTex = count;
                _totalScannedMB = sumBytes * invMB;
                _catRtMB = rtB * invMB; _catRtCnt = rtC;
                _catLmMB = lmB * invMB; _catLmCnt = lmC;
                _catSkyMB = skyB * invMB; _catSkyCnt = skyC;
                _catNoMipMB = noMipB * invMB; _catNoMipCnt = noMipC;
                _cat3dMB = d3B * invMB; _cat3dCnt = d3C;

                if (logToFile && VramOptimizerPlugin.VerboseLog.Value)
                {
                    int takeLog = Math.Min(20, candidates.Count);
                    var sb = new System.Text.StringBuilder(1024);
                    sb.Append($"[TopTextures:GPU] total={count} ({_totalScannedMB:F1} MB) | ");
                    sb.Append($"RT={_catRtMB:F1}MB({rtC}) LM={_catLmMB:F1}MB({lmC}) Sky={_catSkyMB:F1}MB({skyC}) NoMip={_catNoMipMB:F1}MB({noMipC}) 3D={_cat3dMB:F1}MB({d3C})");
                    sb.Append($"\n  -- Top {takeLog} Overall --");
                    for (int i = 0; i < takeLog; i++)
                    {
                        var e = candidates[i].entry;
                        sb.Append($"\n  #{i + 1,2} {e.SizeMB,6:F1} MB | {e.Category,-5} | {e.Dims,11} | {e.Format,-7} | m={e.Mips,-2} | {e.Name}");
                    }

                    if (_catNoMipMB > 50f)
                    {
                        sb.Append("\n  -- Top 10 NoMip (UI / Thumbnails / Fonts) --");
                        int nmShown = 0;
                        for (int i = 0; i < candidates.Count && nmShown < 10; i++)
                        {
                            var e = candidates[i].entry;
                            if (e.Category != "NoMip") continue;
                            nmShown++;
                            sb.Append($"\n  NM#{nmShown,2} {e.SizeMB,5:F1} MB | {e.Dims,11} | {e.Format,-7} | {e.Name}");
                        }
                    }

                    VramOptimizerPlugin.LogSource.LogInfo(sb.ToString());
                }
            }
            catch (Exception ex)
            {
                if (VramOptimizerPlugin.VerboseLog.Value)
                {
                    VramOptimizerPlugin.LogSource.LogWarning($"[TopTextures] Scan error: {ex.Message}");
                }
            }
        }

        private static string ShortFormat(string fmt)
        {
            if (string.IsNullOrEmpty(fmt)) return "?";
            if (fmt == "BC6H") return "BC6H";
            if (fmt == "DXT1Crunched") return "DXT1C";
            if (fmt == "DXT5Crunched") return "DXT5C";
            if (fmt.Length > 7) return fmt.Substring(0, 7);
            return fmt;
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= maxLen ? s : s.Substring(0, maxLen - 2) + "..";
        }

        private void RedrawChart()
        {
            if (_chartTex == null || _chartPixels == null) return;

            int totalPixels = ChartWidth * ChartHeight;
            for (int i = 0; i < totalPixels; i++)
            {
                _chartPixels[i] = ChartBg;
            }

            // Horizontal gridlines (25%, 50%, 75%, top)
            for (int g = 1; g <= 3; g++)
            {
                int gy = (g * (ChartHeight - 1)) / 4;
                int row = gy * ChartWidth;
                for (int x = 0; x < ChartWidth; x++)
                {
                    _chartPixels[row + x] = ChartGrid;
                }
            }

            // Vertical gridlines (6 divisions)
            for (int g = 1; g < 6; g++)
            {
                int gx = (g * (ChartWidth - 1)) / 6;
                for (int y = 0; y < ChartHeight; y++)
                {
                    _chartPixels[y * ChartWidth + gx] = ChartGrid;
                }
            }

            if (_sampleCount >= 2)
            {
                float maxVal = 1000f;
                for (int i = 0; i < _sampleCount; i++)
                {
                    int idx = (_writeIndex - _sampleCount + i + HistoryCapacity) % HistoryCapacity;
                    if (_gfxHistory[idx] > maxVal) maxVal = _gfxHistory[idx];
                    if (_texHistory[idx] > maxVal) maxVal = _texHistory[idx];
                }
                _chartYMax = Mathf.Ceil((maxVal * 1.15f) / 500f) * 500f;
                if (_chartYMax < 1000f) _chartYMax = 1000f;

                float denom = HistoryCapacity - 1;
                int startOffset = HistoryCapacity - _sampleCount;

                // Area fill under TexMem curve
                for (int i = 0; i < _sampleCount; i++)
                {
                    int idx = (_writeIndex - _sampleCount + i + HistoryCapacity) % HistoryCapacity;
                    int px = Mathf.Clamp(Mathf.RoundToInt(((startOffset + i) / denom) * (ChartWidth - 1)), 0, ChartWidth - 1);
                    int py = Mathf.Clamp(Mathf.RoundToInt((_texHistory[idx] / _chartYMax) * (ChartHeight - 4)) + 1, 1, ChartHeight - 2);
                    int nextPx = (i + 1 < _sampleCount)
                        ? Mathf.Clamp(Mathf.RoundToInt(((startOffset + i + 1) / denom) * (ChartWidth - 1)), 0, ChartWidth - 1)
                        : px;
                    for (int fx = px; fx <= nextPx; fx++)
                    {
                        for (int fy = 1; fy < py; fy++)
                        {
                            _chartPixels[fy * ChartWidth + fx] = BlendColor(_chartPixels[fy * ChartWidth + fx], ChartFillBlue);
                        }
                    }
                }

                // Polyline: TexMem (vivid blue)
                int prevX = -1, prevY = -1;
                for (int i = 0; i < _sampleCount; i++)
                {
                    int idx = (_writeIndex - _sampleCount + i + HistoryCapacity) % HistoryCapacity;
                    int px = Mathf.Clamp(Mathf.RoundToInt(((startOffset + i) / denom) * (ChartWidth - 1)), 0, ChartWidth - 1);
                    int py = Mathf.Clamp(Mathf.RoundToInt((_texHistory[idx] / _chartYMax) * (ChartHeight - 4)) + 1, 1, ChartHeight - 2);
                    if (prevX >= 0) DrawLine(prevX, prevY, px, py, ChartLineBlue);
                    prevX = px;
                    prevY = py;
                }

                // Polyline: GPU Driver Mem (glowing cyan, drawn on top)
                if (_hasDriverGfx)
                {
                    prevX = -1;
                    prevY = -1;
                    for (int i = 0; i < _sampleCount; i++)
                    {
                        int idx = (_writeIndex - _sampleCount + i + HistoryCapacity) % HistoryCapacity;
                        int px = Mathf.Clamp(Mathf.RoundToInt(((startOffset + i) / denom) * (ChartWidth - 1)), 0, ChartWidth - 1);
                        int py = Mathf.Clamp(Mathf.RoundToInt((_gfxHistory[idx] / _chartYMax) * (ChartHeight - 4)) + 1, 1, ChartHeight - 2);
                        if (prevX >= 0) DrawLine(prevX, prevY, px, py, ChartLineCyan);
                        prevX = px;
                        prevY = py;
                    }
                }
            }

            _chartTex.SetPixels32(_chartPixels);
            _chartTex.Apply(false, false);
        }

        private static Color32 BlendColor(Color32 dst, Color32 src)
        {
            int a = src.a;
            int inv = 255 - a;
            byte r = (byte)((src.r * a + dst.r * inv) / 255);
            byte g = (byte)((src.g * a + dst.g * inv) / 255);
            byte b = (byte)((src.b * a + dst.b * inv) / 255);
            return new Color32(r, g, b, 255);
        }

        private void DrawLine(int x0, int y0, int x1, int y1, Color32 col)
        {
            int dx = Math.Abs(x1 - x0);
            int sx = x0 < x1 ? 1 : -1;
            int dy = -Math.Abs(y1 - y0);
            int sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;

            while (true)
            {
                PlotThick(x0, y0, col);
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }

        private void PlotThick(int x, int y, Color32 col)
        {
            if (x >= 0 && x < ChartWidth && y >= 0 && y < ChartHeight)
            {
                _chartPixels[y * ChartWidth + x] = col;
            }
            if (x >= 0 && x < ChartWidth && y + 1 >= 0 && y + 1 < ChartHeight)
            {
                _chartPixels[(y + 1) * ChartWidth + x] = col;
            }
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false
            };
            _titleStyle.normal.textColor = ColTitleText;

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false
            };
            _labelStyle.normal.textColor = ColPrimaryText;

            _smallStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false
            };
            _smallStyle.normal.textColor = ColMutedText;

            _kpiLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 9,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperLeft,
                wordWrap = false
            };
            _kpiLabelStyle.normal.textColor = ColMutedText;

            _kpiValueStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.LowerLeft,
                wordWrap = false
            };
            _kpiValueStyle.normal.textColor = ColPrimaryText;

            _rowStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false
            };
            _rowStyle.normal.textColor = ColPrimaryText;

            _rowRightStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight,
                wordWrap = false
            };
            _rowRightStyle.normal.textColor = ColTitleText;

            _btnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false
            };
            _btnStyle.normal.textColor = ColTitleText;
            _btnStyle.normal.background = _whiteTex;

            _footerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 9,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false
            };
            _footerStyle.normal.textColor = ColMutedText;
        }

        private void DrawRect(Rect rect, Color col)
        {
            Color prev = GUI.color;
            GUI.color = col;
            GUI.DrawTexture(rect, _whiteTex);
            GUI.color = prev;
        }

        private void DrawBorder(Rect rect, Color col, float t = 1f)
        {
            DrawRect(new Rect(rect.x, rect.y, rect.width, t), col);
            DrawRect(new Rect(rect.x, rect.yMax - t, rect.width, t), col);
            DrawRect(new Rect(rect.x, rect.y, t, rect.height), col);
            DrawRect(new Rect(rect.xMax - t, rect.y, t, rect.height), col);
        }

        public void Draw()
        {
            if (!Visible) return;

            EnsureTextures();
            EnsureStyles();

            float panelW = Mathf.Min(488f, Mathf.Max(360f, Screen.width - 28f));
            float panelH = 496f;
            float x = 14f;
            float y = 14f;
            Rect panel = new Rect(x, y, panelW, panelH);

            // Outer panel + cyan tech border
            DrawRect(panel, ColPanelBg);
            DrawBorder(panel, ColBorderCyan, 1f);

            // Header bar
            Rect header = new Rect(x + 1f, y + 1f, panelW - 2f, 28f);
            DrawRect(header, ColHeaderBg);
            DrawRect(new Rect(x + 1f, header.yMax, panelW - 2f, 1f), ColBorderCyan);
            GUI.Label(new Rect(x + 10f, y + 1f, 280f, 28f), $"VRAM DEBUG MONITOR  v{VramOptimizerPlugin.PluginVersion}", _titleStyle);

            // Header buttons
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = ColBtnBg;
            if (GUI.Button(new Rect(panel.xMax - 144f, y + 5f, 70f, 20f), "Clean F10", _btnStyle))
            {
                OnCleanRequested?.Invoke();
            }
            if (GUI.Button(new Rect(panel.xMax - 68f, y + 5f, 60f, 20f), "Hide F9", _btnStyle))
            {
                Visible = false;
            }
            GUI.backgroundColor = prevBg;

            float cy = y + 36f;

            // GPU & Scene & FPS line
            string shortGpu = Truncate(_gpuName, 24);
            string shortScene = Truncate(_activeSceneName, 14);
            GUI.Label(new Rect(x + 10f, cy, panelW - 155f, 16f),
                $"GPU: {shortGpu}  |  {shortScene}", _smallStyle);
            _smallStyle.normal.textColor = _curFps >= 55f ? ColOkMint : (_curFps >= 30f ? ColWarnAmber : ColAlertCoral);
            GUI.Label(new Rect(panel.xMax - 150f, cy, 140f, 16f),
                $"FPS:{_curFps:F0} ({_curFrameMs:F1}ms | 1%L {_low1Fps:F0})", _smallStyle);
            _smallStyle.normal.textColor = ColMutedText;
            cy += 19f;

            // 3 KPI metric cards
            float cardGap = 6f;
            float cardW = (panelW - 20f - cardGap * 2f) / 3f;
            float cardH = 38f;

            DrawKpiCard(new Rect(x + 10f, cy, cardW, cardH),
                _hasDriverGfx ? "GPU DRIVER MEM" : "CURRENT TEX MEM",
                $"{_curGfxMB:F0} MB  (Pk {_peakGfxMB:F0})",
                _gpuVramMB > 0 && (_curGfxMB / _gpuVramMB) > 0.78f ? ColAlertCoral : ColCyanText);

            DrawKpiCard(new Rect(x + 10f + cardW + cardGap, cy, cardW, cardH),
                "TEXTURE MEM (NS)",
                $"{_curTexMB:F0} MB  (NS {_curNonStreamMB:F0})",
                ColBlueText);

            DrawKpiCard(new Rect(x + 10f + (cardW + cardGap) * 2f, cy, cardW, cardH),
                "LIMIT / CACHE / PROBE",
                $"M:{QualitySettings.globalTextureMipmapLimit} A:{QualitySettings.antiAliasing} P:{_curPins} S:{_curSpriteCache}",
                ColPrimaryText);

            cy += cardH + 10f;

            // Line Chart section
            GUI.Label(new Rect(x + 10f, cy, 180f, 15f), "REALTIME TREND (60s)", _kpiLabelStyle);
            _smallStyle.normal.textColor = ColCyanText;
            GUI.Label(new Rect(x + 150f, cy, 90f, 15f), _hasDriverGfx ? "- GPU Gfx" : "- Current", _smallStyle);
            _smallStyle.normal.textColor = ColBlueText;
            GUI.Label(new Rect(x + 230f, cy, 90f, 15f), "- TexMem", _smallStyle);
            _smallStyle.normal.textColor = ColMutedText;
            GUI.Label(new Rect(panel.xMax - 120f, cy, 110f, 15f), $"Max: {_chartYMax:F0} MB", _smallStyle);
            cy += 16f;

            float yAxisW = 38f;
            float chartDisplayW = panelW - 20f - yAxisW;
            float chartDisplayH = 104f;
            Rect chartRect = new Rect(x + 10f + yAxisW, cy, chartDisplayW, chartDisplayH);
            GUI.DrawTexture(chartRect, _chartTex, ScaleMode.StretchToFill);
            DrawBorder(chartRect, ColBorderSubtle, 1f);

            // Y-axis labels
            GUI.Label(new Rect(x + 10f, cy - 2f, yAxisW - 3f, 14f), $"{_chartYMax:F0}", _smallStyle);
            GUI.Label(new Rect(x + 10f, cy + chartDisplayH * 0.5f - 7f, yAxisW - 3f, 14f), $"{_chartYMax * 0.5f:F0}", _smallStyle);
            GUI.Label(new Rect(x + 10f, cy + chartDisplayH - 12f, yAxisW - 3f, 14f), "0", _smallStyle);

            cy += chartDisplayH + 10f;

            // Top 10 Textures section + GPU Category Breakdown Bar
            GUI.Label(new Rect(x + 10f, cy, panelW - 20f, 15f),
                $"TOP 10 TEXTURES (EST. GPU)  ({_totalScannedTex} tex / {_totalScannedMB:F0} MB)", _kpiLabelStyle);
            cy += 15f;

            Rect catRect = new Rect(x + 10f, cy, panelW - 20f, 16f);
            DrawRect(catRect, ColCardBg);
            DrawBorder(catRect, ColBorderSubtle, 1f);
            _smallStyle.normal.textColor = ColCyanText;
            GUI.Label(new Rect(x + 14f, cy, 80f, 16f), $"RT:{_catRtMB:F0}", _smallStyle);
            _smallStyle.normal.textColor = ColWarnAmber;
            GUI.Label(new Rect(x + 86f, cy, 84f, 16f), $"LM:{_catLmMB:F0}", _smallStyle);
            _smallStyle.normal.textColor = ColTitleText;
            GUI.Label(new Rect(x + 166f, cy, 86f, 16f), $"Sky:{_catSkyMB:F0}", _smallStyle);
            _smallStyle.normal.textColor = _catNoMipMB > 200f ? ColAlertCoral : ColPrimaryText;
            GUI.Label(new Rect(x + 250f, cy, 114f, 16f), $"NoMip:{_catNoMipMB:F0}({_catNoMipCnt})", _smallStyle);
            _smallStyle.normal.textColor = ColBlueText;
            GUI.Label(new Rect(x + 368f, cy, 108f, 16f), $"3D:{_cat3dMB:F0}({_cat3dCnt})", _smallStyle);
            _smallStyle.normal.textColor = ColMutedText;
            cy += 19f;

            // Table header
            Rect thRect = new Rect(x + 10f, cy, panelW - 20f, 17f);
            DrawRect(thRect, ColHeaderBg);
            DrawRect(new Rect(thRect.x, thRect.yMax, thRect.width, 1f), ColBorderSubtle);
            _smallStyle.normal.textColor = ColTitleText;
            GUI.Label(new Rect(x + 14f, cy, 24f, 17f), "#", _smallStyle);
            GUI.Label(new Rect(x + 36f, cy, 62f, 17f), "SIZE", _smallStyle);
            GUI.Label(new Rect(x + 104f, cy, 74f, 17f), "RES", _smallStyle);
            GUI.Label(new Rect(x + 180f, cy, 56f, 17f), "FMT", _smallStyle);
            GUI.Label(new Rect(x + 238f, cy, panelW - 252f, 17f), "NAME", _smallStyle);
            _smallStyle.normal.textColor = ColMutedText;
            cy += 18f;

            float topSize = _topTextures.Count > 0 ? Mathf.Max(1f, _topTextures[0].SizeMB) : 1f;
            float rowH = 19f;
            for (int i = 0; i < MaxTopTextures; i++)
            {
                Rect rowRect = new Rect(x + 10f, cy, panelW - 20f, rowH);
                if (i % 2 == 1)
                {
                    DrawRect(rowRect, ColRowAlt);
                }

                if (i < _topTextures.Count)
                {
                    var e = _topTextures[i];
                    float ratio = Mathf.Clamp01(e.SizeMB / topSize);
                    Color barCol = e.SizeMB >= 80f ? ColBarFillHigh : (e.SizeMB >= 25f ? ColBarFillWarn : ColBarFill);
                    DrawRect(new Rect(rowRect.x, rowRect.y + 1f, rowRect.width * ratio, rowH - 2f), barCol);

                    _rowRightStyle.normal.textColor = e.SizeMB >= 80f ? ColAlertCoral : (e.SizeMB >= 25f ? ColWarnAmber : ColTitleText);
                    GUI.Label(new Rect(x + 14f, cy, 22f, rowH), $"{i + 1}", _smallStyle);
                    GUI.Label(new Rect(x + 34f, cy, 64f, rowH), $"{e.SizeMB:F1} MB", _rowRightStyle);
                    GUI.Label(new Rect(x + 104f, cy, 74f, rowH), e.Dims, _rowStyle);
                    GUI.Label(new Rect(x + 180f, cy, 56f, rowH), e.Format, _smallStyle);
                    GUI.Label(new Rect(x + 238f, cy, panelW - 252f, rowH), Truncate(e.Name, 31), _rowStyle);
                }
                else
                {
                    GUI.Label(new Rect(x + 14f, cy, 22f, rowH), $"{i + 1}", _smallStyle);
                    GUI.Label(new Rect(x + 238f, cy, 120f, rowH), "-", _smallStyle);
                }
                cy += rowH;
            }

            // Toast or Footer bar
            Rect footerRect = new Rect(x + 10f, panel.yMax - 24f, panelW - 20f, 19f);
            bool showToast = !string.IsNullOrEmpty(_toastText) && Time.realtimeSinceStartup < _toastExpireTime;
            if (showToast)
            {
                DrawRect(footerRect, ColToastBg);
                DrawBorder(footerRect, ColOkMint, 1f);
                _footerStyle.normal.textColor = ColOkMint;
                GUI.Label(footerRect, _toastText, _footerStyle);
                _footerStyle.normal.textColor = ColMutedText;
            }
            else
            {
                DrawRect(new Rect(x + 10f, footerRect.y - 2f, panelW - 20f, 1f), ColBorderSubtle);
                GUI.Label(footerRect, $"[F9] Toggle HUD + Log Top10   |   [F10] Force Cleanup   |   rtProbes:{_curRtEnabled}/{_curRtTotal}  dmSp:{_curDmSprites}", _footerStyle);
            }
        }

        private void DrawKpiCard(Rect rect, string label, string value, Color valueColor)
        {
            DrawRect(rect, ColCardBg);
            DrawBorder(rect, ColBorderSubtle, 1f);
            GUI.Label(new Rect(rect.x + 6f, rect.y + 3f, rect.width - 12f, 13f), label, _kpiLabelStyle);
            _kpiValueStyle.normal.textColor = valueColor;
            GUI.Label(new Rect(rect.x + 6f, rect.y + 16f, rect.width - 12f, 18f), value, _kpiValueStyle);
        }
    }

    public sealed class VramOptimizerWatcher : MonoBehaviour
    {
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private bool _prevStatsKey;
        private bool _prevCleanKey;
        private bool _initialized;
        private float _lastFontDedupTime = -999f;
        private float _pendingSweepTime = -1f;
        private VramDebugOverlay _overlay;

        public VramOptimizerWatcher(IntPtr ptr) : base(ptr)
        {
        }

        public void Start()
        {
            if (_initialized) return;
            _initialized = true;

            _overlay = new VramDebugOverlay
            {
                Visible = VramOptimizerPlugin.ShowOverlayOnStartup.Value,
                OnCleanRequested = HandleManualCleanup
            };
            _overlay.SampleNow();
            if (_overlay.Visible)
            {
                _overlay.RefreshTopTextures(false);
            }

            SceneManager.add_sceneLoaded((UnityAction<Scene, LoadSceneMode>)OnSceneLoaded);
            VramOptimizerCore.ApplyGraphicsAndTextureSettings("Startup");
            VramOptimizerCore.LogDiagnostics("Startup");
        }

        public void OnDestroy()
        {
            if (!_initialized) return;
            _initialized = false;
            try
            {
                SceneManager.remove_sceneLoaded((UnityAction<Scene, LoadSceneMode>)OnSceneLoaded);
            }
            catch
            {
                // Ignore during shutdown
            }
            _overlay?.Dispose();
            _overlay = null;
            VramOptimizerCore.CleanupCreatedCopies();
        }

        public void OnGUI()
        {
            try
            {
                _overlay?.Draw();
            }
            catch
            {
                // Never break frame rendering due to debug overlay
            }
        }

        private void HandleManualCleanup()
        {
            float beforeTex = (float)(Texture.currentTextureMemory / (1024.0 * 1024.0));
            var (pins, sprites) = VramOptimizerCore.PerformFullCleanup("ManualHotkey", true);
            float afterTex = (float)(Texture.currentTextureMemory / (1024.0 * 1024.0));
            float delta = afterTex - beforeTex;

            if (_overlay != null)
            {
                _overlay.SampleNow();
                _overlay.RefreshTopTextures(true);
                _overlay.EnsureTextures();
                _overlay.ShowToast($"[F10] Cleanup done | Tex {beforeTex:F0}->{afterTex:F0} MB ({delta:+0;-0;0}) | Pin:{pins} Sp:{sprites}");
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            string sceneName = scene.IsValid() ? scene.name : "<invalid>";
            if (VramOptimizerPlugin.VerboseLog.Value)
            {
                VramOptimizerPlugin.LogSource.LogInfo($"[SceneLoaded] '{sceneName}' (mode={mode})");
            }

            VramOptimizerCore.ApplyGraphicsAndTextureSettings($"SceneLoaded:{sceneName}");
            VramOptimizerCore.OptimizeReflectionProbesInScene(scene);

            if (VramOptimizerPlugin.OptimizeSidePortraitCamera.Value)
            {
                try
                {
                    var rawPortraits = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<ProjectTarkovH.SidePortraitQuality>(), true);
                    if (rawPortraits != null)
                    {
                        for (int i = 0; i < rawPortraits.Length; i++)
                        {
                            var spq = rawPortraits[i]?.TryCast<ProjectTarkovH.SidePortraitQuality>();
                            if (spq != null)
                            {
                                VramOptimizerCore.OptimizeSidePortraitInstance(spq);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    VramOptimizerPlugin.LogSource.LogWarning($"[SidePortrait] Scene scan error: {ex.Message}");
                }
            }

            if (sceneName == "MainLoadingScene" || sceneName == "LogoScene")
            {
                return;
            }

            if (VramOptimizerPlugin.ReleaseDressPinsOnSceneChange.Value)
            {
                VramOptimizerCore.ReleaseDressPins();
            }

            if (VramOptimizerPlugin.PruneUnusedSpriteCacheOnSceneChange.Value)
            {
                VramOptimizerCore.PruneUnusedSpriteCache();
            }

            VramOptimizerCore.OptimizeTerrains($"SceneLoaded:{sceneName}");
            VramOptimizerCore.OptimizePostProcessingAndFoliage($"SceneLoaded:{sceneName}");
            VramOptimizerCore.OptimizeDynamicBonesAndNpcAnimators($"SceneLoaded:{sceneName}");
            VramOptimizerCore.OptimizeMagicaCloth($"SceneLoaded:{sceneName}");
            VramOptimizerCore.DownsampleSceneLightmaps($"SceneLoaded:{sceneName}");
            VramOptimizerCore.DownsampleSceneSkybox($"SceneLoaded:{sceneName}");

            var (uStaticLoaded, cDynLoaded, _) = VramOptimizerCore.DeduplicateFontAtlases($"SceneLoaded:{sceneName}");
            if (uStaticLoaded > 0 || cDynLoaded > 0)
            {
                _pendingSweepTime = Time.realtimeSinceStartup + 1.5f;
            }

            if (VramOptimizerPlugin.OptimizeDynamicFontAtlases.Value && VramOptimizerPlugin.ClearDynamicFontsOnSceneChange.Value)
            {
                VramOptimizerCore.OptimizeAndPruneDynamicFontAtlases($"SceneLoaded:{sceneName}", true);
            }

            VramOptimizerCore.UnloadIdleAudioClips($"SceneLoaded:{sceneName}");

            if (VramOptimizerPlugin.UnloadUnusedAssetsOnSceneChange.Value)
            {
                VramOptimizerCore.TriggerUnloadUnusedAssets(false);
            }

            if (VramOptimizerPlugin.VerboseLog.Value)
            {
                VramOptimizerCore.LogDiagnostics($"AfterLoad:{sceneName}");
            }
        }

        public void Update()
        {
            float now = Time.realtimeSinceStartup;
            _overlay?.RecordFrame(Time.unscaledDeltaTime);
            _overlay?.Tick(now);

            float dedupInterval = VramOptimizerPlugin.FontDedupIntervalSeconds.Value;
            if (dedupInterval > 0f && (now - _lastFontDedupTime) >= dedupInterval)
            {
                _lastFontDedupTime = now;
                VramOptimizerCore.OptimizeDynamicBonesAndNpcAnimators("AutoTick");
                var (uStatic, cDyn, savedMB) = VramOptimizerCore.DeduplicateFontAtlases("AutoTick");
                if (uStatic > 0 || cDyn > 0)
                {
                    _pendingSweepTime = now + 1.5f;
                    if (_overlay != null)
                    {
                        _overlay.SampleNow();
                        if (_overlay.Visible) _overlay.RefreshTopTextures(false);
                        _overlay.ShowToast($"[FontDedup] Freed ~{savedMB:F0} MB ({uStatic} static, {cDyn} dyn dup)");
                    }
                }
            }

            if (_pendingSweepTime > 0f && now >= _pendingSweepTime)
            {
                _pendingSweepTime = -1f;
                VramOptimizerCore.TriggerUnloadUnusedAssets(true);
                if (_overlay != null)
                {
                    _overlay.SampleNow();
                    if (_overlay.Visible) _overlay.RefreshTopTextures(false);
                }
            }

            int statsVk = VramOptimizerPlugin.LogStatsHotkeyVk.Value;
            if (statsVk > 0)
            {
                bool down = (GetAsyncKeyState(statsVk) & 0x8000) != 0;
                if (down && !_prevStatsKey)
                {
                    if (_overlay != null)
                    {
                        _overlay.Visible = !_overlay.Visible;
                        if (_overlay.Visible)
                        {
                            _overlay.ForceRefreshAndLog("ManualHotkey");
                        }
                        else
                        {
                            VramOptimizerCore.LogDiagnostics("ManualHotkey:HideHUD");
                        }
                    }
                    else
                    {
                        VramOptimizerCore.LogDiagnostics("ManualHotkey");
                    }
                }
                _prevStatsKey = down;
            }

            int cleanVk = VramOptimizerPlugin.ForceCleanupHotkeyVk.Value;
            if (cleanVk > 0)
            {
                bool down = (GetAsyncKeyState(cleanVk) & 0x8000) != 0;
                if (down && !_prevCleanKey)
                {
                    HandleManualCleanup();
                }
                _prevCleanKey = down;
            }
        }
    }
}
