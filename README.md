# VramOptimizer（显存优化与实时监控插件）

**中文** | [English](README.en.md)

面向 **NoviceSuccubusLillia**（Unity `2022.3.62f2` Built-in 管线 + IL2CPP + BepInEx 6）的无损运行时显存优化与调试监控插件。

> **版本兼容性说明**：本插件已验证兼容 **NoviceSuccubusLillia 游戏版本 `v1.1` 与 `v1.3.2`**。若游戏更新至更高版本（`> v1.3.2`），因 IL2CPP 符号、场景资源或字段签名可能发生变化，请使用 **AI 工具**（如 Antigravity / Claude Code / Codex 等）基于新版 `BepInEx\interop\` 重新扫描接口并自动适配兼容后再重新编译使用。

---

## 一、背景与显存根因

经静态解析游戏序列化资源与运行时实测排查，该游戏显存占用偏高主要由以下五层原因叠加造成：

| 根因类别 | 静态体量 / 现象 | 插件能否在运行时缓解 |
|---|---|---|
| **1. 贴图未开 Mipmap Streaming** | 1,716 张内置贴图中 **99.65%** 未勾选 Streaming，导致 `QualitySettings` 的 512 MB 流式预算失效；另有 8K 天空盒、4K×6 BC6H 夜景天空盒、4K 未压缩地形 `SplatAlpha` 与 25 张 4K BC6H 光照贴图 | **已大幅缓解（主力）**：通过 `globalTextureMipmapLimit` 降级带 Mipmap 贴图（默认半分辨率）；`v1.1.x` 新增 GPU 端运行时降采样 4K Bakery 光照贴图（`512px RGBAHalf`，**-338 MB**）与 4K×6/8K 天空盒（**-84~120 MB**） |
| **2. 换装预加载 Pin 驻留** | 原版切场景时 `DressManager.BeginPresetPreload()` 会一次性打开并 Pin 住 **231 个**换装 AssetBundle | **已完全拦截**：从源头阻止后台预加载 Pin，并在切场景时自动释放残留 Pin |
| **3. UI 缩略图缓存只进不出** | 426 张近 2K 分辨率服装缩略图被打包进单个 **588.7 MB** Bundle，`AddressableSpriteCache` 无释放接口 | **部分缓解**：切场景或按 `F10` 时清理当前未被活跃 UI `Image` 引用的缩略图句柄（若单包内仍有活跃图标引用则整包需等引用归零卸载） |
| **4. NPC 包重复打包 6 份相同字体 + 地形 RT** | 因 NPC 预制体挂有 `TMP_Text`，Addressables 将 `Font_SC`/`Font_TC`/`Font_Japanese`（各 16 MB）与 `Font_English`（4 MB）隐式复制打包了 **6 份**（1 份内置 + 5 份重复 = **312 MB**）；另有 86 个 RT（含 16 块地形生成的 145 MB RT） | **已无损去重与压缩**：`v1.1.1` 全量重绑材质贴图槽位并清除最后 3 张孤儿 4K 图集（4K 字体图集 **19 张→4 张**、`orphans=0`，累计省约 **308 MB**）；通过 `TerrainData.Internal_baseMapResolution` 将 16 块地形 BaseMap RT 从 `85.3 MB` 压至 **`5.3 MB`**（**-80 MB**） |
| **5. 渲染管线与高分辨率 RT** | 默认 Ultra 画质（`2x MSAA`、`4` 级联阴影、`150` 阴影距离、`lodBias=2.0`）；2K 下存活 **86 个 `RenderTexture`（351.6 MB）**；`City park` 含 **38 个**实时反射探针 | **已优化**：强制覆盖高开销项、关闭侧边立绘相机 HDR/MSAA 并限频、禁用/降级实时反射探针、降低 `TranslucentImage` 模糊源采样率；`v1.1.x` 默认开启 `DisableMainCameraHDR = true`（2K 下全尺寸临时 RT 再省约 **65.6 MB**） |
| **6. 静态合批网格膨胀** | 重复书籍/墙体/石块/花草被静态合批展开，单场景 `level*.resS` 最高达 **1.26 GB**（2,857 万顶点） | **运行时不可消除**（属于打包期网格数据，需开发侧改用 GPU Instancing） |

---

## 二、实测显存优化效果（`Shrine_game + MainCanvasScene`，`2560×1440`）

测试环境：`RTX 4070 Laptop GPU (8 GB)`，同场景实测（源自 `BepInEx\LogOutput.log` 与 Windows GPU Process Memory 计数器）：

| 指标 | `v1.0.3` (仅拦预加载) | `v1.0.5` (原画基准) | `v1.0.8` (字体去重) | `v1.1.0` (光照+关HDR) | `v1.1.1` (地形+天空+清孤儿) | **`v1.2.1` (当前实测)** |
|---|---:|---:|---:|---:|---:|---:|
| **独占显存 (Dedicated)** | `2,938.8 MB` | `2,576.0 MB` | `2,384.1 MB` | `1,958.0 MB` | `1,714.2 MB` | **`1,623.0 MB`** |
| **共享显存 (Shared)** | — | — | `33.2 MB` | `31.6 MB` | `26.4 MB` | **`26.2 MB`** |
| **Unity `TexMem`** | — | `1,748.9 MB` | `1,542.0 MB` | `1,196.3 MB` | `1,128.0 MB` | **`1,074.5 MB`** |
| **GPU 估算贴图总计** | — | — | `~1,100 MB` | `889.2 MB` | `661.2 MB` | **`597.2 MB`** |
| **系统私有内存 (Private)** | `6,136.1 MB` | `5,675.4 MB` | `5,432.9 MB` | `5,114.8 MB` | `4,846.2 MB` | **`4,632.4 MB`** |
| **物理内存 (WorkingSet)** | `2,763.7 MB` | — | `2,743.9 MB` | `2,772.9 MB` | `2,810.0 MB` | **`573.8 MB` (-79.6%)** |
| **4K 字体图集** | 19 张 (`304 MB`) | 19 张 (`304 MB`) | 7 张 (`112 MB`) | 7 张 (`112 MB`) | 4 张 (`64 MB`) | **3 张 (`48 MB`, orphans=0)** |
| **`ErrorLog.log`** | — | `0 B` | `0 B` | `0 B` | `0 B` | **`0 B`** |

- **`v1.3.0`**
  - **帧率与流畅度性能增强模块（`[Performance]`，全项可配置）**：
    - **CPU 物理与动画**：`DynamicBone` 降频 `30Hz` + `18m` 远距休眠（后台自动覆盖新刷出 NPC）、`MagicaCloth2` 降频 `45Hz`（最大子步 `2`）、屏幕外 NPC `Animator` 设为 `CullUpdateTransforms`（不触碰主角/立绘/UI）、`skinWeights=TwoBones`。
    - **GPU 渲染与后处理**：关闭 `PostProcessVolume` 高开销 `AO`/`DoF`/`MotionBlur`/`SSR`（保留调色/泛光/暗角）、关闭侧边立绘相机 `PostProcessLayer`（保持 `512×1024` 清晰度）、`TranslucentImage` 模糊源限频 `15Hz`、关闭软粒子、限制 `pixelLightCount=2`。
    - **地形与植被**：`heightmapPixelError=16`、`detailObjectDistance=40m`（密度上限 `0.5`）、关闭地形自身投影、限制 `CritiasFoliage` 草丛距离 `45m`。
    - **流式与平滑**：`asyncUploadTimeSlice=8ms`、`asyncUploadBufferSize=64MB`；`TrimProcessWorkingSet` 默认改为 `false`（消除切图后缺页微卡顿）、`FontDedupIntervalSeconds` 默认改为 `8s`。
  - **HUD 与日志新增实时帧率监控**：显示 `FPS`、平均帧时间（`ms`）与 `1% Low FPS`。
- **`v1.2.1`** 保留原生 `2560×1440`、`512×1024` 清晰侧边立绘（`CharRederTexture` `6.0 MB`）、树木、实时阴影与 `mipLimit=1`：相对 `v1.0.3` 显存累计削减 **`-1,315.8 MB`（-44.8%）**；相对 `v1.0.4` 含缩略图缓存峰值（`3,133.6 MB`）累计削减 **`-1,510.6 MB`（-48.2%）**。
- 扣除 `Shrine_game` 打包期不可消除的静态合批网格底噪（`~750 MB`）后，**可优化部分显存已砍掉超 60%**；**物理内存驻留（WorkingSet）已压至 `573.8 MB`（Peak `1,282.1 MB`，-79.6%）**。

### 当前 `1,623.0 MB` 构成拆解
- **静态合批网格底噪（`level8.resS`）**：`~750 MB`（开发侧打包产物，运行时不可消除）
- **DX11 驱动 / 帧缓冲 / Shader / 阴影 / 蒙皮缓冲**：`~275 MB`（引擎硬开销）
- **全部 GPU 贴图与 RT（`597.2 MB`）**：
  - `3D` 场景/角色贴图：`253.8 MB`（404 张，`mipLimit=1`）
  - `RT` 渲染目标：`206.2 MB`（87 个，含原生 `512×1024` 侧边立绘 `6.0 MB`、16 块地形 `256px` BaseMap `5.4 MB`、天空盒 `256×6 ARGB32` `1.5 MB`、16 块树 Imposter `58.7 MB`、主相机 2K LDR+Depth+GrabPass `112.6 MB`）
  - `NoMip` UI/字体：`121.3 MB`（223 张，`English SDF` 4K 已清空，仅剩 3 张必需 4K 字体 `48 MB`）
  - `LM` 光照贴图：`12.5 MB`（25 张 `256px RGBAHalf`）、`Sky` 杂项：`3.4 MB`

---

## 三、安装、启用与卸载

### 前置需求：BepInEx 6 (`Unity.IL2CPP-win-x64`)

本插件依赖 **BepInEx 6 (`Unity.IL2CPP-win-x64`)**（实测版本：**`BepInEx 6.0.0-be.788`**）。  
> 注意：**BepInEx 5 不支持 Unity IL2CPP 游戏**，请务必使用 **BepInEx 6 IL2CPP** 版本。

- **BepInEx GitHub 仓库**：https://github.com/BepInEx/BepInEx
- **BepInEx 6 (IL2CPP) Bleeding Edge 构建下载**：https://builds.bepinex.dev/projects/bepinex_be
- **BepInEx 官方文档**：https://docs.bepinex.dev/

**前置安装步骤**：
1. 在上述构建页面下载最新的 **`BepInEx-Unity.IL2CPP-win-x64-*.zip`**。
2. 解压至游戏根目录（与 `NoviceSuccubusLillia.exe` 同级，确保出现 `winhttp.dll`、`doorstop_config.ini`、`BepInEx\` 与 `dotnet\`）。
3. 先启动一次游戏至标题界面后关闭，让 BepInEx 自动生成 `BepInEx\interop\`，再安装本插件。

### 插件安装与卸载

- **运行环境**：已安装 BepInEx 6 (IL2CPP) 的 **NoviceSuccubusLillia `v1.1` / `v1.3.2`** 游戏目录（与 `MosaicOff.dll` 完全兼容；更高游戏版本请使用 AI 工具重新适配并编译）。
- **安装位置**：将预编译产物 [`dist/VramOptimizer.dll`](dist/VramOptimizer.dll)（或自行构建的 `VramOptimizer.dll`）放入游戏目录下的 `BepInEx\plugins\`；如需预设配置，可将 [`config/local.novicesuccubus.vram_optimizer.cfg`](config/local.novicesuccubus.vram_optimizer.cfg) 复制到 `BepInEx\config\`。
- **插件完全无损**：不修改任何游戏原资源文件、存档或可执行程序。
- **卸载方式**：直接删除 `BepInEx\plugins\VramOptimizer.dll`（可选一并删除 `BepInEx\config\local.novicesuccubus.vram_optimizer.cfg`）。

---

## 四、游戏内蓝色调试浮窗（IMGUI）与快捷键

启动游戏后，屏幕左上角默认显示**蓝色调试显存监控浮窗**（`VRAM DEBUG MONITOR`）：

### 快捷键
| 按键 | 功能 |
|---|---|
| **`F9`** | **开关**蓝色调试显存浮窗；打开时会立即刷新并向 `BepInEx\LogOutput.log` 输出完整 **GPU 估算分类汇总 + Top 20 大贴图排行 + Top 10 `NoMip` 贴图 + `[Diag:RenderTextures]` 全部 RT 分组明细 + `[Diag:FontAtlases]` 全部 4K 字体图集清单 + `[Diag:Memory]` 全维度 CPU 内存剖析（AssetBundle / Mesh / AudioClip / AnimationClip / 可读贴图 / 对象统计）** |
| **`F10`** | **强制清理**：释放所有残留换装 Bundle Pin、清理未使用的缩略图缓存、触发 `Resources.UnloadUnusedAssets()` 与 `GC.Collect()`，并在浮窗底部弹出绿色 Toast 显示清理前后 `TexMem` 差值 |

浮窗右上角同样提供可点击的 **`Clean F10`** 与 **`Hide F9`** 按钮。

### 浮窗模块说明
- **顶部 KPI 卡**：
  - `GPU DRIVER MEM`：Unity 报告的图形驱动内存及历史峰值（`Pk`）
  - `TEXTURE MEM (NS)`：`Texture.currentTextureMemory` 及非流式贴图占用（`NS`）
  - `LIMIT / CACHE / PROBE`：`M`=`globalTextureMipmapLimit`、`A`=`MSAA`、`P`=`dressBundlePins` 数量、`S`=`AddressableSpriteCache` 数量
  - **右上角实时帧率**：`FPS:60 (16.7ms | 1%L 48)`（基于最近 120 帧无缩放帧时间，同步写入 `F9` 的 `[Stats:...]` 日志）
- **实时双曲线折线图（最近 60s）**：
  - **青色曲线**：`GPU Gfx`（驱动图形内存）
  - **蓝色曲线 + 面积填充**：`TexMem`（当前贴图显存）
  - 浮窗隐藏时仍会在后台采样，按 `F9` 打开即可看到近期走势。
- **GPU 分类汇总条**（基于格式、分辨率与 Mipmap 级别精确估算，弥补 Unity Release 版 `Profiler.GetRuntimeMemorySizeLong` 不统计不可读 GPU 压缩贴图的盲区）：
  - `RT`：RenderTarget 渲染目标与临时缓冲
  - `LM`：Bakery 烘焙光照贴图
  - `Sky`：天空盒与 Cubemap
  - `NoMip`：无 Mipmap 贴图（主要是 UI 缩略图、字体图集、背景立绘）
  - `3D`：带 Mipmap 的场景 PBR 与角色/服装贴图及 `Texture3D`
- **Top 10 大贴图排行**：按估算 GPU 显存降序显示，带等比例横条背景（`≥80 MB` 珊瑚红、`≥25 MB` 琥珀黄、常规冰蓝）。

---

## 五、配置文件说明

首次启动后自动生成：`BepInEx\config\local.novicesuccubus.vram_optimizer.cfg`（修改后重启游戏生效）。

### `[Textures]`
| 配置项 | 默认值 | 说明 |
|---|---:|---|
| `TextureMipmapLimit` | `1` | 全局贴图分辨率降级：`-1`=沿用游戏设置，`0`=全分辨率，`1`=半分辨率（约省 75%），`2`=1/4（约省 93%），`3`=1/8 |
| `EnableStreamingMipmaps` | `true` | 强制开启 Unity `QualitySettings.streamingMipmapsActive` |
| `StreamingMemoryBudgetMB` | `384` | Texture Streaming 显存预算（MB） |
| `DiscardUnusedMips` | `true` | 开启 `Texture.streamingTextureDiscardUnusedMips`，及时丢弃未用 Mip |

### `[Graphics]`
| 配置项 | 默认值 | 说明 |
|---|---:|---|
| `OverrideAntiAliasing` | `0` | 覆盖 MSAA：`-1`=沿用游戏设置，`0`=关闭（推荐），`2`=2x，`4`=4x |
| `OverrideShadowResolution` | `0` | 覆盖阴影分辨率：`-1`=沿用，`0`=Low（`v1.2.0` 推荐），`1`=Medium，`2`=High，`3`=VeryHigh |
| `OverrideShadowCascades` | `0` | 覆盖阴影级联数：`-1`=沿用，`0`（单级联，`v1.2.0` 推荐）/`2`/`4`（Ultra 默认为 4） |
| `OverrideShadowDistance` | `60` | 覆盖阴影距离：`-1`=沿用（Ultra 默认为 150） |
| `OverrideLodBias` | `1.0` | 覆盖 LOD Bias：`-1`=沿用（Ultra 默认为 2.0） |
| `DisableMainCameraHDR` | `true` | 是否关闭主相机 HDR（`v1.1.0` 极限省显存档默认 `true`，2K/4K 下可再省约 85~100 MB 全尺寸临时 RT；追求 HDR 高光可改回 `false`） |
| `TranslucentImageDownsample` | `2` | `TranslucentImage` 模糊源降采样级别：`-1`=沿用，`1`=1/2，`2`=1/4（2K 下 14.1 MB→~0.9 MB），`3`=1/8 |

### `[SceneObjects]`
| 配置项 | 默认值 | 说明 |
|---|---:|---|
| `OptimizeRealtimeReflectionProbes` | `true` | 优化场景内的 `Realtime` 反射探针（如 `City park` 的 38 个实时探针） |
| `DisableRealtimeReflectionProbes` | `true` | `true`=直接禁用实时探针；`false`=保留但降级为 64px、关闭 HDR、仅脚本刷新 |
| `OptimizeSidePortraitCamera` | `true` | 关闭侧边实时立绘相机 HDR/MSAA 并强制开启游戏内置的刷新率限制 |
| `SidePortraitMaxHeight` | `0` | 限制侧边立绘 RT 最大高度（`0`=保持原分辨率，默认，避免模糊；设为 `512` 可省约 12 MB） |
| `DownsampleLargeLightmaps` | `true` | GPU 端降采样超大 Bakery 烘焙光照贴图（4K BC6H → `RGBAHalf`）并卸载原图集与跨场景残留 `_LM`（约省 340~375 MB） |
| `LightmapMaxResolution` | `256` | 光照贴图降采样最大分辨率（`64~2048`，`v1.2.0` 默认 `256`；改为 `512`/`1024` 可提高光照细节） |
| `DownsampleLargeSkybox` | `true` | GPU 端降采样超大天空盒 Cubemap（4K×6 BC6H）或 8K 全景 2D 天空贴图（约省 94~120 MB） |
| `SkyboxMaxResolution` | `256` | 天空盒 Cubemap 单面分辨率（`128~2048`，`v1.2.0` 默认 `256`；全景 2D 上限为 `max(1024, 此值*4)`） |
| `SkyboxUseLdrWhenHdrDisabled` | `true` | `DisableMainCameraHDR=true` 时天空盒烘焙副本改用 LDR `ARGB32`（体积再减半） |
| `TerrainBaseMapResolution` | `256` | 地形 BaseMap RT 分辨率（`16~1024`，可将 16 块地形 BaseMap RT 从 85 MB 压至 ~5 MB；`<=0` 禁用） |

### `[MemoryAndBundles]`
| 配置项 | 默认值 | 说明 |
|---|---:|---|
| `MaxPinnedDressBundles` | `0` | 换装预设后台预加载 Pin 上限：`0`=完全拦截（推荐），`-1`=原版不限，正整数=最多保留数量 |
| `ReleaseDressPinsOnSceneChange` | `true` | 切场景时自动释放 `DressManager.dressBundlePins` |
| `PruneUnusedSpriteCacheOnSceneChange` | `true` | 切场景时清理未使用的 `AddressableSpriteCache` 与 `DressManager.spriteHandleCache` 句柄 |
| `UnloadIdleAudioClips` | `true` | 切场景与 `F10` 时对未在播放的 `AudioClip` 执行 `UnloadAudioData()`（播放时自动重载） |
| `UnloadUnusedAssetsOnSceneChange` | `true` | 切场景时自动执行 `Resources.UnloadUnusedAssets()` 与双引擎 GC（.NET 6 LOH 压缩 + IL2CPP） |
| `TrimProcessWorkingSet` | `false` | 清理后调用 Win32 `EmptyWorkingSet` 整理冷内存页（`v1.3.0` 默认 `false` 以免 16 GB+ 机器切场景缺页微卡顿；低内存电脑可设为 `true`） |
| `CleanupCooldownSeconds` | `5.0` | 两次自动清理之间的最小冷却时间（秒）；快速切场景可调至 `1.0` |

### `[Fonts]`
| 配置项 | 默认值 | 说明 |
|---|---:|---|
| `DeduplicateStaticFontAtlases` | `true` | 自动将 NPC 包重复带入的同名静态字体（`Font_SC`/`Font_TC`/`Font_Japanese`）重定向至内置主图集并卸载重复 4K 图集（**约省 240 MB**） |
| `DeduplicateDynamicFontAssets` | `true` | 自动将同名重复动态字体（如 `Font_English`）引用合并至主字体并清理副本图集（**约再省 20 MB**） |
| `MergeBloatedDynamicFonts` | `true` | 自动将字符极少（`<64`）却占 4K 的冗余动态字体（如 `English SDF`）合并至同源小图集字体并清空（**立省 16 MB 显存+内存**） |
| `FontDedupIntervalSeconds` | `8.0` | 后台轻量巡检新刷出 NPC 重复字体与动态骨骼的间隔（秒，`v1.3.0` 默认 `8`，`0`=仅切场景/`F10` 时执行） |
| `OptimizeDynamicFontAtlases` | `false` | 仅清理多页 `Dynamic` 动态字体（默认关闭；绝不改写 `atlasWidth`/`atlasHeight`） |
| `ClearDynamicFontsOnSceneChange` | `false` | 切场景时是否清理多页动态字体（需配合 `OptimizeDynamicFontAtlases=true`） |

### `[Performance]`（`v1.3.0` 帧率与流畅度增强）
| 配置项 | 默认值 | 说明 |
|---|---:|---|
| `OptimizeDynamicBones` | `true` | 开启 `DynamicBone` 降频与远距休眠（显著降低多 NPC 场景 CPU 主线程耗时） |
| `DynamicBoneUpdateRate` | `30` | `DynamicBone` 目标更新频率（Hz，`<=0` 不修改） |
| `DynamicBoneCullDistance` | `18` | 超过该距离自动休眠（米，`<=0` 不启用） |
| `MagicaClothSimulationFrequency` | `45` | `MagicaCloth2` 模拟频率（`30~90`，单帧子步上限 `2`，`<=0` 不修改） |
| `OverrideSkinWeights` | `2` | 骨骼蒙皮权重上限（`-1/0`=保留，`1`/`2`/`4`，推荐 `2`） |
| `CullOffscreenNpcAnimators` | `true` | 将屏幕外 NPC 的 `Animator` 设为 `CullUpdateTransforms`（不触碰主角/立绘/UI） |
| `TranslucentImageMaxUpdateRate` | `15` | 限制 `TranslucentImage` 模糊源最大刷新率（Hz，`<=0` 不限制） |
| `DisableExpensivePostEffects` | `true` | 关闭 `PostProcessVolume` 中的 `AO`/`DoF`/`MotionBlur`/`SSR`（保留调色/泛光/暗角） |
| `DisableSidePortraitPostProcess` | `true` | 关闭侧边立绘相机 `PostProcessLayer`（保留 `512×1024` 清晰度） |
| `TerrainHeightmapPixelError` | `16` | 提高地形 LOD 容差以减少远山顶点数（`<=0` 不修改） |
| `TerrainDetailDistance` | `40` | 限制地形草丛距离（米，密度上限 `0.5`，`<=0` 不修改） |
| `DisableTerrainShadows` | `true` | 关闭地形自身投射阴影 |
| `FoliageMaxGrassDistance` | `45` | 限制 `CritiasFoliage` 草丛最大渲染距离（米，`<=0` 不修改） |
| `AsyncUploadTimeSliceMs` / `BufferSizeMB` | `8` / `64` | 异步贴图/网格上传时间片与缓冲池，平滑切图与换装卡顿 |
| `DisableSoftParticles` | `true` | 关闭软粒子深度混合开销 |
| `OverridePixelLightCount` | `2` | 前向渲染逐像素灯光数上限（`<0` 不修改） |

### `[HotkeysAndDebug]`
| 配置项 | 默认值 | 说明 |
|---|---:|---|
| `LogStatsHotkeyVk` | `120` (`0x78`) | 开关浮窗并输出 Top 20 日志的虚拟键码（默认 `F9`，`0`=禁用） |
| `ForceCleanupHotkeyVk` | `121` (`0x79`) | 强制清理显存的虚拟键码（默认 `F10`，`0`=禁用） |
| `ShowOverlayOnStartup` | `true` | 启动时是否默认显示蓝色调试浮窗 |
| `OverlaySampleIntervalSeconds` | `0.5` | 折线图采样间隔（秒） |
| `TopTexturesRefreshSeconds` | `2.0` | Top 10 贴图刷新间隔（秒，仅在浮窗显示时扫描） |
| `VerboseLog` | `true` | 是否打印详细诊断日志到 `BepInEx\LogOutput.log` |

### 推荐档位参考
- **画质优先（8 GB+ 显存）**：`TextureMipmapLimit = 0`、`DisableMainCameraHDR = false`、`DownsampleLargeLightmaps = false`、`DownsampleLargeSkybox = false`、`TerrainBaseMapResolution = -1`、`MaxPinnedDressBundles = 0`
- **均衡推荐（6~8 GB 显存）**：`TextureMipmapLimit = 1`、`DisableMainCameraHDR = false`、`LightmapMaxResolution = 1024`、`SkyboxMaxResolution = 1024`、`TerrainBaseMapResolution = 512`
- **极限省显存档（4~6 GB 显存，`v1.1.0` 默认）**：`TextureMipmapLimit = 1`、`DisableMainCameraHDR = true`、`DownsampleLargeLightmaps = true`（`512`）、`DownsampleLargeSkybox = true`（`512`）、`TerrainBaseMapResolution = 256`（`Shrine_game` 预计压至 **~1.6~1.7 GB**）

---

## 六、源码构建（无需安装 .NET SDK）

本机只需 **PowerShell 7**（自带 Roslyn 编译器），直接引用游戏根目录的 `dotnet\`、`BepInEx\core\` 与 `BepInEx\interop\` 编译：

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File "Build.ps1" -GameDir "<游戏根目录>"
```

构建成功后会输出到 `dist\VramOptimizer.dll`，并默认覆盖部署到 `<游戏根目录>\BepInEx\plugins\VramOptimizer.dll`（加 `-NoDeploy` 可仅编译不部署；部署前请先关闭游戏进程以免文件被占用）。

---

## 七、版本更新日志

- **`v1.3.0`**
  - **帧率与流畅度性能增强模块（`[Performance]`，全项可配置）**：
    - **CPU 物理与动画**：`DynamicBone` 降频 `30Hz` + `18m` 远距休眠（后台自动覆盖新刷出 NPC）、`MagicaCloth2` 降频 `45Hz`（最大子步 `2`）、屏幕外 NPC `Animator` 设为 `CullUpdateTransforms`（不触碰主角/立绘/UI）、`skinWeights=TwoBones`。
    - **GPU 渲染与后处理**：关闭 `PostProcessVolume` 高开销 `AO`/`DoF`/`MotionBlur`/`SSR`（保留调色/泛光/暗角）、关闭侧边立绘相机 `PostProcessLayer`（保持 `512×1024` 清晰度）、`TranslucentImage` 模糊源限频 `15Hz`、关闭软粒子、限制 `pixelLightCount=2`。
    - **地形与植被**：`heightmapPixelError=16`、`detailObjectDistance=40m`（密度上限 `0.5`）、关闭地形自身投影、限制 `CritiasFoliage` 草丛距离 `45m`。
    - **流式与平滑**：`asyncUploadTimeSlice=8ms`、`asyncUploadBufferSize=64MB`；`TrimProcessWorkingSet` 默认改为 `false`（消除切图后缺页微卡顿）、`FontDedupIntervalSeconds` 默认改为 `8s`。
  - **HUD 与日志新增实时帧率监控**：显示 `FPS`、平均帧时间（`ms`）与 `1% Low FPS`。
- **`v1.2.1`**
  - 将 `SidePortraitMaxHeight` 默认值恢复为 `0`，保留侧边实时立绘 `512×1024` 原画清晰度（`CharRederTexture` `6.0 MB`，按需仍可在 `.cfg` 中设为 `512`）。
  - **实测验证（`Shrine_game`，PID `11744`）**：独占显存 **`1,623.0 MB`**（共享 `26.2 MB`）、`WorkingSet 573.8 MB`（Peak `1,282.1 MB`）、`PrivateMem 4,632.4 MB`、`TexMem 1,074.5 MB`、`GPU Est 597.2 MB`、`4K_FontTexCount=3 (48 MB, orphans=0)`、`ErrorLog.log = 0 B`。
  - 记录 `v1.2.0` 中间数据：`WorkingSet 2,810.0 → 514.9 MB (-81.7%)`、`GPU Est 661.2 → 583.5 MB`（`LM 12.5 MB`、`RT 192.5 MB`、`NoMip 121.3 MB`、`Skybox 256×6 ARGB32 = 1.5 MB` 且无警告）。
- **`v1.2.0`**
  - **显存安全再压榨（不降 2K 分辨率、不删树、保留 `mipLimit=1` 与阴影，预计再省 ~105~125 MB）**：
    - `LightmapMaxResolution` 默认 `512 → 256`、`SkyboxMaxResolution` 默认 `512 → 256`（配合 `SkyboxUseLdrWhenHdrDisabled = true` 改用 `ARGB32`）并修复卸载 `origCube` 后打印日志触发的无害 `NullReferenceException`。
    - `OverrideShadowResolution` 默认 `1 → 0`（Low）、`OverrideShadowCascades` 默认 `2 → 0`（单级联）。
    - 新增 **`SidePortraitMaxHeight = 512`**：将侧边立绘 `CharRederTexture` 链从 `512×1024` 降至 `256×512 ARGB32`（约省 12 MB）。
    - 新增 **`MergeBloatedDynamicFonts = true`**：将仅 2 个字符却占 4K 的 `English SDF` 合并至同源 `Font_English` 并清空（立省 16 MB 显存+内存，不改 `atlasWidth`）。
  - **全维度 CPU 内存剖析 `[Diag:Memory]`（按 `F9` 输出）**：Win32 WorkingSet/Private、Unity Alloc/Reserved/IL2CPP/Temp/GfxDrv、.NET 6 GC、已加载 AssetBundle Top 20、Mesh（含 `isReadable`）、AudioClip、AnimationClip、可读 `Texture2D` 及其他对象统计。
  - **首批安全内存回收**：新增 `UnloadIdleAudioClips = true`、双引擎 GC（IL2CPP `GetTotalMemory(true)` + .NET 6 LOH 压缩回收）与 `TrimProcessWorkingSet = true`（`EmptyWorkingSet`）。
- **`v1.1.1`**
  - 修复 `v1.1.0` 中 `TerrainData.baseMapResolution` 在 IL2CPP 下被裁剪（`Method unstripping failed`）的问题，改用原生 icall 属性 `TerrainData.Internal_baseMapResolution`（16 块地形 BaseMap RT `85.3 MB → 5.3 MB`）。
  - 修复 `v1.1.0` 天空盒烘焙中泛型 `AddComponent<Skybox>()`/`AddComponent<Camera>()` 引发的 IL2CPP 异常，改为非泛型 `AddComponent(Il2CppType.Of<Camera>())`（仅靠 `RenderSettings.skybox` 渲染），并在失败时在 `finally` 中释放临时 `cubeRT` 防止 `12 MB` 泄漏（4K×6 `HDR_Just_NightSky (10)` 96 MB 已卸载，`Sky` `99.4 MB → 3.4 MB`）。
  - 增强 `FontDedup`：全页遍历 `m_AtlasTextures`、扫描无主孤儿 4K 同名静态字体图集并缓存指针防止重复触发卸载，同时通过 `Material.GetTexturePropertyNameIDs()` 遍历重绑材质的全部贴图槽位。
  - **实测验证（`Shrine_game`）**：独占显存 `1,958.0 MB → 1,714.2 MB`（**-243.8 MB**），`RT` `298.0 MB → 216.7 MB`，`Sky` `99.4 MB → 3.4 MB`，`4K_FontTexCount=4 (64.0 MB, orphans=0)`，`ErrorLog.log = 0 B`。
- **`v1.1.0`**
  - **极限省显存档（目标 `Shrine_game` 压至 ~1.6~1.7 GB）**：
    - `DisableMainCameraHDR` 默认改为 `true`（2K/4K 下再省 ~85~100 MB 全尺寸临时 RT）。
    - 新增 **`TerrainBaseMapResolution = 256`**：自动降低所有 `TerrainData.baseMapResolution` 并 `Flush()`（16 块地形 RT 85 MB → ~5 MB）。
    - 新增 **`DownsampleLargeLightmaps = true` / `LightmapMaxResolution = 512`**：GPU 端 `Blit + CopyTexture` 将 25 张 4K Bakery 光照贴图降采样为 `512px RGBAHalf` 并同步重定向 `LightmapSettings.lightmaps` 与 `ftLightmapsStorage`/`ftStorageAsset.maps` 后卸载原图集；同时清理跨场景残留未绑定 `_LM`（约省 340~370 MB）。
    - 新增 **`DownsampleLargeSkybox = true` / `SkyboxMaxResolution = 512`**：GPU 端将 4K×6 HDR Cubemap（通过中性克隆材质渲染避免重复叠加 Tint/Exposure）与 8K 全景 2D 天空贴图降采样并卸载原贴图（约省 84~120 MB）。
    - 新增 **`FontDedup` 延迟孤儿清理**：去重释放重复字体 1.5 秒后自动触发一次 `Resources.UnloadUnusedAssets()`，扫除残留的 `<ORPHAN:NO_TMP_OWNER>` 4K 字体贴图（再省 ~48 MB）。
    - 所有运行时新建副本均标记 `HideFlags.DontSave`，在切场景与 `OnDestroy()` 时自动销毁防泄漏。
- **`v1.0.8`**
  - 新增**同名重复 TMP 字体安全去重**（`DeduplicateFontAtlases`）：自动将 Addressables NPC 包重复带入的 5 套 `Font_SC`/`Font_TC`/`Font_Japanese`（15 张 4K = 240 MB）与 `Font_English`（5 张 2K = 20 MB）重定向到 `sharedassets1.assets` 内置唯一主字体/主图集后安全卸载，**可无损节省约 260 MB 显存**；每 3 秒轻量巡检并在浮窗弹出释放 Toast。
- **`v1.0.7`**
  - 修复 `v1.0.6` 中在 `TMP_FontAsset.SetupNewAtlasTexture` 内改写 `atlasWidth`/`atlasHeight` 引发的 `UnityPlayer.dll` 原生越界闪退（`0xc0000005`），移除该补丁并将 `[Fonts]` 改为安全默认值 `false`（绝不修改图集尺寸）。
  - 增强 `F9` 的 `[Diag:FontAtlases]` 诊断：新增逐张 4K 字体图集的 `InstanceID`、`isReadable`、`hideFlags` 与 `TMP_FontAsset` 归属关系（精准识别重复克隆或无主孤儿 `<ORPHAN:NO_TMP_OWNER>`）。
- **`v1.0.6`**
  - 新增 `TMP_FontAsset.SetupNewAtlasTexture` 拦截补丁与 `[Fonts]` 配置：仅针对 `Dynamic` 且带源字体文件的字体将单页图集上限压至 `1024×1024`（1 MB/页，降 16 倍），并在切场景与 `F10` 时清理超大/多余动态字体页且调用 `TMP_Text.ForceMeshUpdate` 实时重绘。
  - 在 `F9` 诊断日志新增 `[Diag:RenderTextures]`（全部 RT 分组明细、格式、深度、MSAA 与合计 MB）与 `[Diag:FontAtlases]`（4K 字体图集精确总数及所有 `TMP_FontAsset` 详情）。
- **`v1.0.5`**
  - 修复 Unity Release 构建下 `Profiler.GetRuntimeMemorySizeLong` 无法统计不可读 GPU 压缩贴图的盲区，改为按格式、分辨率、Mipmap 链与 `activeMipmapLimit`/`loadedMipmapLevel` 精确估算真实 GPU 显存。
  - 新增 5 类显存分类统计栏（`RT` / `LM` / `Sky` / `NoMip` / `3D`），并在 `F9` 日志输出 **Top 20 总榜 + Top 10 `NoMip` UI/缩略图榜**。
  - 新增 `TranslucentImageSource.Downsample` 自动降采样（默认 `2`）与可选 `DisableMainCameraHDR`（默认 `false`）。
  - 编写完整 `README.md`。
- **`v1.0.4`**
  - 新增蓝色调试风格 IMGUI 浮窗、60s 双曲线实时折线图、Top 10 大贴图排行、可点击 `Clean F10` / `Hide F9` 按钮与清理结果 Toast 反馈。
- **`v1.0.3`**
  - 修复 `SidePortraitQuality.RenderInterval`（IL2CPP `const` 只读常量）写入导致的 `AccessViolationException` 崩溃，改用安全的实例字段 `limitRefreshRate` 与相机 HDR/MSAA 关闭。
- **`v1.0.2`**
  - 修复 HarmonyX `CreateClassProcessor` 静默跳过无类级 `[HarmonyPatch]` 标记类的 Bug，重构为 8 个独立单目标补丁类并打印实际挂载方法计数，成功源头拦截 231 个换装包预加载。
- **`v1.0.1`**
  - 增加 `DressManager.BeginPresetPreload` / `PreloadBundlesAsync` 拦截与 `SidePortraitQuality.Bind` 补丁。
- **`v1.0.0`**
  - 初始版本：贴图降级、流式预算、Ultra 画质参数覆盖、实时反射探针禁用、切场景释放换装 Pin 与未用缩略图缓存、`F9`/`F10` 日志热键。

---

## 八、常见问题

1. **按 `F9` 没有反应或没看到浮窗？**
   - 检查 `BepInEx\LogOutput.log` 是否出现 `VramOptimizer v1.3.0 loaded.` 及 8 条 `[Patch] Applied ... (1 method(s))`。
   - 确认 `ShowOverlayOnStartup` 或 `LogStatsHotkeyVk` 未被改为 `0`。
2. **为什么 Top 10 里的贴图总和与 `TexMem` 仍略有差异？**
   - `EstimateTextureGpuBytes` 为按格式与 Mipmap 链的理论 GPU 估算值（含 `RGB24→RGBA32` DX11 扩展）；`Texture.currentTextureMemory` 为 Unity 引擎内部统计，两者接近即可准确定位大头资产。
3. **打开 `BepInEx\config\local.novicesuccubus.vram_optimizer.cfg` 看到旧版残留项（如 `SidePortraitRenderInterval`）？**
   - 旧版本生成的未用配置项不会报错，可手动删除或删掉整个 `.cfg` 文件让插件重新生成干净配置。
4. **切图或启动出现异常报错？**
   - 先查看 `BepInEx\ErrorLog.log` 和 `BepInEx\LogOutput.log`；可临时在配置中把对应功能项设为 `-1` 或 `false` 快速定位冲突。
