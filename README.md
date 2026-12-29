# VramOptimizer (VRAM, Memory & Performance Optimizer)

**English** | [中文](README.zh-CN.md)

A non-destructive runtime VRAM, RAM, performance optimization, and real-time debug monitor plugin for **NoviceSuccubusLillia** (Unity `2022.3.62f2` Built-in pipeline + IL2CPP + BepInEx 6).

> **Game Version Compatibility**: Verified with **NoviceSuccubusLillia `v1.1` and `v1.3.2`**. If the game updates to a newer version (`> v1.3.2`), IL2CPP symbols, scene assets, or method signatures may change—please use an **AI coding tool** (e.g., Antigravity / Claude Code / Codex) to inspect the new `BepInEx\interop\` assemblies, adapt the plugin automatically, and rebuild.

---

## 1. Background & VRAM Root Causes

Static parsing of serialized game assets and live profiling revealed that excessive VRAM usage is driven by the following layers:

| Root Cause | Static Footprint / Symptom | Runtime Mitigation |
|---|---|---|
| **1. Texture Mipmap Streaming Broken** | **99.65%** of 1,716 built-in textures have `m_StreamingMipmaps=0`, disabling the 512 MB streaming budget; plus an 8K panoramic skybox, a 4K×6 BC6H night skybox, 4K uncompressed terrain `SplatAlpha`, and 25× 4K BC6H lightmaps | **Major reduction**: applies `globalTextureMipmapLimit` to mipmapped textures (default half-res); `v1.1.x+` also GPU-downsamples 4K Bakery lightmaps (`256px RGBAHalf`) and 4K×6 / 8K skyboxes (`256px ARGB32` when HDR is off) |
| **2. Dress Preload Bundle Pinning** | Vanilla `DressManager.BeginPresetPreload()` opens and pins **231** outfit Addressables bundles on scene load | **Fully blocked**: suppresses background preloading at the source and releases any residual pins on scene transitions |
| **3. Append-Only UI Thumbnail Cache** | 426 near-2K outfit thumbnails are packed into a single **588.7 MB** bundle; `AddressableSpriteCache` has no release API | **Partially mitigated**: prunes cached sprites/handles not referenced by any active UI `Image` on scene change or `F10` |
| **4. 6× Duplicate TMP Fonts + Terrain RTs** | Because NPC prefabs include `TMP_Text`, Addressables implicitly bundled `Font_SC` / `Font_TC` / `Font_Japanese` (16 MB each) and `Font_English` (4 MB) **6 times** (**312 MB** total); 16 terrains also generated 145 MB of RTs | **Losslessly deduplicated & shrunk**: rebinds all material texture slots to the canonical built-in atlas, removes orphan 4K atlases, and merges bloated 4K `English SDF` (**19 → 3** 4K atlases, `orphans=0`, **~324 MB saved**); shrinks 16× Terrain BaseMap RTs via `TerrainData.Internal_baseMapResolution` (`85.3 MB → 5.3 MB`) |
| **5. High Render Settings & RTs** | Defaults to Ultra (`2x MSAA`, `4` shadow cascades, `150` shadow distance, `lodBias=2.0`); **86 `RenderTexture`s (351.6 MB)** at 2K; `City park` has **38** realtime reflection probes | **Optimized**: overrides expensive quality flags, disables side-portrait HDR/MSAA/PostProcessLayer while preserving crisp `512×1024`, disables/downgrades realtime probes, downsamples & throttles `TranslucentImage`, and disables main-camera HDR by default (`-65.6 MB` at 2K) |
| **6. Static Batching Mesh Bloat** | Repeated props/books/walls/rocks are baked into `Combined Mesh` buffers in `level*.resS` up to **1.26 GB** per scene (28.57M verts) | **Not removable at runtime** (bake-time mesh data; requires developer-side GPU Instancing) |

---

## 2. Verified Benchmarks (`Shrine_game + MainCanvasScene`, `2560×1440`)

Test environment: `RTX 4070 Laptop GPU (8 GB)`, measured from `BepInEx\LogOutput.log` and Windows GPU Process Memory counters:

| Metric | `v1.0.3` (Preload block only) | `v1.0.8` (Font dedup) | `v1.1.1` (LM/Sky/Terrain) | `v1.2.1` (Game `v1.1`) | **`v1.3.0` (Game `v1.3.2`)** |
|---|---:|---:|---:|---:|---:|
| **Dedicated VRAM** | `2,938.8 MB` | `2,384.1 MB` | `1,714.2 MB` | `1,623.0 MB` | **`1,585.1–1,612.2 MB`** |
| **Shared GPU Mem** | — | `33.2 MB` | `26.4 MB` | `26.2 MB` | **`24.1–29.7 MB`** |
| **Unity `TexMem`** | — | `1,542.0 MB` | `1,128.0 MB` | `1,074.5 MB` | **`1,074.5–1,101.0 MB`** |
| **GPU Est. Textures** | — | `~1,100 MB` | `661.2 MB` | `597.2 MB` | **`576.6–593.4 MB`** |
| **RenderTextures (`RT`)** | — | `351.6 MB` (86) | `216.7 MB` (87) | `206.2 MB` (87) | **`159.3 MB` (75)** |
| **Private Memory** | `6,136.1 MB` | `5,432.9 MB` | `4,846.2 MB` | `4,632.4 MB` | **`4,618.8–4,773.4 MB`** |
| **WorkingSet (RAM)** | `2,763.7 MB` | `2,743.9 MB` | `2,810.0 MB` | `573.8 MB` *(trim on)* | **`2,798.4 MB`** *(trim off by default in v1.3.0)* |
| **4K Font Atlases** | 19 (`304 MB`) | 7 (`112 MB`) | 4 (`64 MB`) | 3 (`48 MB`, orphans=0) | **3 (`48 MB`, orphans=0)** |
| **Live FPS (`1% Low`)** | — | — | — | — | **`104.0 FPS` (`67.7`)** |
| **`ErrorLog.log`** | — | `0 B` | `0 B` | `0 B` | **`0 B`** |

- Relative to `v1.0.3`, dedicated VRAM is cut by **`~1,327–1,354 MB` (-45%)**; relative to the `v1.0.4` peak with thumbnail cache (`3,133.6 MB`), it is cut by **`~1,521–1,548 MB` (-49%)** while keeping native `2560×1440`, crisp `512×1024` side portrait, trees, shadows, and `mipLimit=1`.
- Excluding the unremovable `~750 MB` static-batched mesh baseline (`level8.resS`), **over 60% of optimizable VRAM has been eliminated**.

### Remaining `~1.6 GB` VRAM Breakdown (`Shrine_game`)
- **Static-batched meshes (`level8.resS`)**: `~750 MB` (bake-time scene geometry, cannot be stripped at runtime)
- **DX11 driver / swapchain / shaders / shadows / skinning**: `~275 MB`
- **All GPU textures & RTs (`~593 MB`)**:
  - `3D` scene/character textures: `238.3 MB` (`mipLimit=1`)
  - `RT` render targets: `159.3 MB` (75 RTs: native `512×1024` side portrait `6.0 MB`, 16× `256px` Terrain BaseMap `5.4 MB`, skybox `256×6 ARGB32` `1.5 MB`, 16× Tree Imposter `58.7 MB`, main 2K LDR + Depth + GrabPass)
  - `NoMip` UI/fonts: `121.3–180.0 MB` (3 required 4K font atlases = `48 MB` + UI/map textures)
  - `LM` lightmaps: `12.5 MB` (25× `256px RGBAHalf`), `Sky` misc: `3.4 MB`

---

## 3. Installation, Prerequisites & Uninstallation

### Prerequisite: BepInEx 6 (`Unity.IL2CPP-win-x64`)

This plugin requires **BepInEx 6 (`Unity.IL2CPP-win-x64`)** (tested on **`BepInEx 6.0.0-be.788`**).  
> **Important**: **BepInEx 5 does NOT support Unity IL2CPP games.** You must install **BepInEx 6 IL2CPP**.

- **BepInEx GitHub Repository**: https://github.com/BepInEx/BepInEx
- **BepInEx 6 (IL2CPP) Bleeding Edge Builds**: https://builds.bepinex.dev/projects/bepinex_be
- **BepInEx Official Documentation**: https://docs.bepinex.dev/

**Prerequisite Setup**:
1. Download the latest **`BepInEx-Unity.IL2CPP-win-x64-*.zip`** from the Bleeding Edge builds page above.
2. Extract it into the game root folder alongside `NoviceSuccubusLillia.exe` (confirm `winhttp.dll`, `doorstop_config.ini`, `BepInEx\`, and `dotnet\` exist).
3. Launch the game once until the title screen appears, then close it so BepInEx generates `BepInEx\interop\`.

### Plugin Installation & Uninstallation

- **Supported environment**: **NoviceSuccubusLillia `v1.1` / `v1.3.2`** with BepInEx 6 (IL2CPP) installed (compatible with `MosaicOff.dll`; for newer game versions use an AI coding tool to re-adapt and rebuild).
- **Install**: Place the prebuilt [`dist/VramOptimizer.dll`](dist/VramOptimizer.dll) (or your self-built DLL) into `<game-root>\BepInEx\plugins\`. Optionally copy [`config/local.novicesuccubus.vram_optimizer.cfg`](config/local.novicesuccubus.vram_optimizer.cfg) into `<game-root>\BepInEx\config\`.
- **Non-destructive**: Does not modify any game data files, executables, or saves.
- **Uninstall**: Delete `BepInEx\plugins\VramOptimizer.dll` (and optionally `BepInEx\config\local.novicesuccubus.vram_optimizer.cfg`).

---

## 4. In-Game Blue Debug Overlay (IMGUI) & Hotkeys

By default, a blue **VRAM DEBUG MONITOR** overlay appears in the top-left corner at startup:

### Hotkeys
| Key | Action |
|---|---|
| **`F9`** | **Toggle** the overlay. When opened, refreshes stats immediately and writes full diagnostics to `BepInEx\LogOutput.log`: **GPU-estimated category totals, Top 20 textures, Top 10 `NoMip` textures, `[Diag:RenderTextures]`, `[Diag:FontAtlases]`, and `[Diag:Memory]` (Win32 WS/Private, Unity Alloc/Reserved/IL2CPP/Temp, .NET 6 GC, AssetBundles, Meshes, AudioClips, AnimationClips, readable `Texture2D`s, and object counts)** |
| **`F10`** | **Force Cleanup**: releases residual dress pins, prunes unused sprite caches, re-runs terrain/lightmap/skybox/font/audio/perf optimizations, triggers `Resources.UnloadUnusedAssets()` + Dual GC, and shows a green result toast with the `TexMem` delta |

Clickable **`Clean F10`** and **`Hide F9`** buttons are also available in the overlay header.

### Overlay Panels
- **Top KPI Cards**:
  - `GPU DRIVER MEM`: graphics driver memory and peak (`Pk`)
  - `TEXTURE MEM (NS)`: `Texture.currentTextureMemory` and non-streaming memory (`NS`)
  - `LIMIT / CACHE / PROBE`: `M`=`globalTextureMipmapLimit`, `A`=`MSAA`, `P`=`dressBundlePins`, `S`=`AddressableSpriteCache`
  - **Live FPS Readout**: `FPS:104 (9.6ms | 1%L 68)` from the last 120 unscaled frames (also logged in `[Stats:...]`)
- **60s Dual-Line Chart**: cyan = `GPU Gfx`, blue area = `TexMem` (still sampled when hidden).
- **GPU Category Breakdown Bar** (`RT` / `LM` / `Sky` / `NoMip` / `3D`): accurate GPU byte estimator using dimensions, format, mip chain, and `activeMipmapLimit`/`loadedMipmapLevel` (working around Unity Release builds ignoring non-readable GPU compressed textures in `Profiler.GetRuntimeMemorySizeLong`).
- **Top 10 Textures**: sorted by estimated GPU VRAM with proportional bars (coral ≥80 MB, amber ≥25 MB, blue otherwise).

---

## 5. Configuration Reference

Auto-generated on first run at `BepInEx\config\local.novicesuccubus.vram_optimizer.cfg` (restart the game after editing).

### `[Textures]`
| Key | Default | Description |
|---|---:|---|
| `TextureMipmapLimit` | `1` | Global mipmap limit: `-1`=game default, `0`=full res, `1`=half res (~75% savings), `2`=quarter res (~93%), `3`=1/8 |
| `EnableStreamingMipmaps` | `true` | Force-enable `QualitySettings.streamingMipmapsActive` |
| `StreamingMemoryBudgetMB` | `384` | Texture streaming budget (MB) |
| `DiscardUnusedMips` | `true` | Enable `Texture.streamingTextureDiscardUnusedMips` |

### `[Graphics]`
| Key | Default | Description |
|---|---:|---|
| `OverrideAntiAliasing` | `0` | MSAA override: `-1`=game default, `0`=off (recommended), `2`=2x, `4`=4x |
| `OverrideShadowResolution` | `0` | Shadow resolution: `-1`=game default, `0`=Low (`v1.2.0+`), `1`=Medium, `2`=High, `3`=VeryHigh |
| `OverrideShadowCascades` | `0` | Shadow cascades: `-1`=game default, `0` (single cascade, `v1.2.0+`) / `2` / `4` |
| `OverrideShadowDistance` | `60` | Shadow distance (`-1`=game default; Ultra is `150`) |
| `OverrideLodBias` | `1.0` | LOD bias (`-1`=game default; Ultra is `2.0`) |
| `DisableMainCameraHDR` | `true` | Disable HDR on cameras (`-65~100 MB` temp RTs at 2K/4K; set `false` for original HDR highlights) |
| `TranslucentImageDownsample` | `2` | `TranslucentImage` blur source downsample (`-1`=default, `1`=1/2, `2`=1/4, `3`=1/8) |

### `[SceneObjects]`
| Key | Default | Description |
|---|---:|---|
| `OptimizeRealtimeReflectionProbes` | `true` | Optimize `Realtime` reflection probes (e.g., 38 in `City park`) |
| `DisableRealtimeReflectionProbes` | `true` | `true`=disable realtime probes; `false`=downgrade to 64px LDR `ViaScripting` |
| `OptimizeSidePortraitCamera` | `true` | Disable HDR/MSAA and enforce refresh-rate limiting on side portrait camera |
| `SidePortraitMaxHeight` | `0` | Max height for side portrait RT (`0`=keep native `512×1024`, default; set `512` to save ~12 MB) |
| `DownsampleLargeLightmaps` | `true` | GPU-downsample 4K BC6H Bakery lightmaps to `RGBAHalf` and unload originals + stray `_LM` (~340–375 MB saved) |
| `LightmapMaxResolution` | `256` | Target max resolution for downsampled lightmaps (`64–2048`; raise to `512`/`1024` for sharper lighting) |
| `DownsampleLargeSkybox` | `true` | GPU-downsample 4K×6 BC6H cubemap / 8K panoramic skyboxes (~94–120 MB saved) |
| `SkyboxMaxResolution` | `256` | Target cubemap face resolution (`128–2048`; panoramic cap is `max(1024, value*4)`) |
| `SkyboxUseLdrWhenHdrDisabled` | `true` | Use LDR `ARGB32` for baked skybox copies when `DisableMainCameraHDR=true` |
| `TerrainBaseMapResolution` | `256` | Terrain BaseMap RT resolution (`16–1024`; shrinks 16× BaseMaps `85 MB → ~5 MB`; `<=0` disables) |

### `[MemoryAndBundles]`
| Key | Default | Description |
|---|---:|---|
| `MaxPinnedDressBundles` | `0` | Max outfit bundles pinned by background preload: `0`=block all (recommended), `-1`=unlimited |
| `ReleaseDressPinsOnSceneChange` | `true` | Release `DressManager.dressBundlePins` on scene change |
| `PruneUnusedSpriteCacheOnSceneChange` | `true` | Release unused `AddressableSpriteCache` & `DressManager.spriteHandleCache` handles |
| `UnloadIdleAudioClips` | `true` | Call `UnloadAudioData()` on non-playing `AudioClip`s (Unity reloads on play) |
| `UnloadUnusedAssetsOnSceneChange` | `true` | Run `Resources.UnloadUnusedAssets()` + Dual GC (IL2CPP + .NET 6 LOH compact) |
| `TrimProcessWorkingSet` | `false` | Call Win32 `EmptyWorkingSet` after cleanup (`false` by default in `v1.3.0` to avoid page-fault stutters on 16 GB+ PCs) |
| `CleanupCooldownSeconds` | `5.0` | Minimum cooldown (seconds) between automatic cleanups |

### `[Fonts]`
| Key | Default | Description |
|---|---:|---|
| `DeduplicateStaticFontAtlases` | `true` | Redirect duplicate static NPC fonts (`Font_SC`/`TC`/`Japanese`) to canonical built-in atlas & unload copies (~240 MB saved) |
| `DeduplicateDynamicFontAssets` | `true` | Merge duplicate dynamic fonts (e.g., `Font_English`) & clear copies (~20 MB saved) |
| `MergeBloatedDynamicFonts` | `true` | Merge bloated 4K dynamic fonts with `<64` chars (e.g., `English SDF`) into same-source smaller font (~16 MB saved) |
| `FontDedupIntervalSeconds` | `8.0` | Interval (s) for background duplicate font & `DynamicBone` checks (`0`=scene change/`F10` only) |
| `OptimizeDynamicFontAtlases` | `false` | Clear only multi-page `Dynamic` fonts with a `sourceFontFile` (never mutates `atlasWidth`/`atlasHeight`) |
| `ClearDynamicFontsOnSceneChange` | `false` | Clear multi-page dynamic fonts on scene change (requires `OptimizeDynamicFontAtlases=true`) |

### `[Performance]` (`v1.3.0` Frame-Rate & Smoothness Suite)
| Key | Default | Description |
|---|---:|---|
| `OptimizeDynamicBones` | `true` | Throttle and distance-cull `DynamicBone` physics |
| `DynamicBoneUpdateRate` | `30` | Target `DynamicBone` update rate in Hz (`<=0` disables) |
| `DynamicBoneCullDistance` | `18` | Disable `DynamicBone` beyond this distance in meters (`<=0` disables) |
| `MagicaClothSimulationFrequency` | `45` | `MagicaCloth2` frequency (`30–90`, max 2 substeps/frame; `<=0` disables) |
| `OverrideSkinWeights` | `2` | Skin weight bone cap (`-1`/`0`=keep, `1`/`2`/`4`) |
| `CullOffscreenNpcAnimators` | `true` | Set off-screen NPC `Animator`s to `CullUpdateTransforms` (never touches player/portrait/UI) |
| `TranslucentImageMaxUpdateRate` | `15` | Cap `TranslucentImage` blur refresh rate in Hz (`<=0` unlimited) |
| `DisableExpensivePostEffects` | `true` | Disable `AO`/`DoF`/`MotionBlur`/`SSR` on `PostProcessVolume` (keeps `ColorGrading`/`Bloom`/`Vignette`) |
| `DisableSidePortraitPostProcess` | `true` | Disable `PostProcessLayer` on side portrait camera (`-15 RTs`, keeps native `512×1024`) |
| `TerrainHeightmapPixelError` | `16` | Raise terrain LOD error to cut vertex load (`<=0` disables) |
| `TerrainDetailDistance` | `40` | Cap terrain grass distance (m; density cap `0.5`; `<=0` disables) |
| `DisableTerrainShadows` | `true` | Disable terrain shadow casting (`shadowCastingMode=Off`) |
| `FoliageMaxGrassDistance` | `45` | Cap `CritiasFoliage` grass draw distance (m; `<=0` disables) |
| `AsyncUploadTimeSliceMs` / `BufferSizeMB` | `8` / `64` | Tune async texture/mesh upload budget for smoother streaming |
| `DisableSoftParticles` | `true` | Disable `QualitySettings.softParticles` |
| `OverridePixelLightCount` | `2` | Cap forward pixel lights (`<0` disables) |

### `[HotkeysAndDebug]`
| Key | Default | Description |
|---|---:|---|
| `LogStatsHotkeyVk` | `120` (`0x78`) | Virtual-key code for overlay toggle + full diagnostic dump (`F9`, `0`=disable) |
| `ForceCleanupHotkeyVk` | `121` (`0x79`) | Virtual-key code for forced cleanup (`F10`, `0`=disable) |
| `ShowOverlayOnStartup` | `true` | Show overlay by default at startup |
| `OverlaySampleIntervalSeconds` | `0.5` | Chart sampling interval (s) |
| `TopTexturesRefreshSeconds` | `2.0` | Top 10 texture scan interval (s, only while visible) |
| `VerboseLog` | `true` | Write detailed logs to `BepInEx\LogOutput.log` |

### Recommended Presets
- **Quality-first (8 GB+ VRAM)**: `TextureMipmapLimit=0`, `DisableMainCameraHDR=false`, `DownsampleLargeLightmaps=false`, `DownsampleLargeSkybox=false`, `TerrainBaseMapResolution=-1`, `MaxPinnedDressBundles=0`
- **Balanced (6–8 GB VRAM)**: `TextureMipmapLimit=1`, `DisableMainCameraHDR=false`, `LightmapMaxResolution=1024`, `SkyboxMaxResolution=1024`, `TerrainBaseMapResolution=512`
- **Max Savings (4–6 GB VRAM, default)**: keep default `v1.3.0` settings (`~1.58–1.62 GB` VRAM on `Shrine_game` at 2K; set `TrimProcessWorkingSet=true` on low-RAM PCs)

---

## 6. Building from Source (No .NET SDK Required)

Requires only **PowerShell 7** (uses its bundled Roslyn compiler against the game's own `dotnet\`, `BepInEx\core\`, and `BepInEx\interop\`):

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File "Build.ps1" -GameDir "<game-root>"
```

Outputs `dist\VramOptimizer.dll` and deploys it to `<game-root>\BepInEx\plugins\VramOptimizer.dll` (pass `-NoDeploy` to compile only; close the game before overwriting the deployed DLL).

---

## 7. Changelog

- **`v1.3.0`** — Added `[Performance]` suite (`DynamicBone` 30 Hz + 18m cull, `MagicaCloth2` 45 Hz / max 2 steps, NPC `Animator` culling, `TwoBones` skinning, `PostProcessVolume` AO/DoF/MotionBlur/SSR disable, side-portrait `PostProcessLayer` disable, `TranslucentImage` 15 Hz cap, terrain/foliage LOD tuning, async upload budget, `softParticles=false`, `pixelLightCount=2`, `TrimProcessWorkingSet=false` default, `FontDedupIntervalSeconds=8`), plus live FPS / frametime / 1%-Low HUD readout. Verified on game **`v1.3.2`**: `104.0 FPS (1%L 67.7)`, `RT 159.3 MB (75)`, `Dedicated 1,612.2 MB`, `ErrorLog 0 B`.
- **`v1.2.1`** — Restored `SidePortraitMaxHeight` default to `0` (native `512×1024` side portrait). Verified on game `v1.1` (`1,623.0 MB` VRAM, `573.8 MB` WS, `4,632.4 MB` Private, `ErrorLog 0 B`) and migrated cleanly to game `v1.3.2` (`1,585.1 MB` VRAM, `754.8 MB` WS, `ErrorLog 0 B`).
- **`v1.2.0`** — Added `LightmapMaxResolution=256`, `SkyboxMaxResolution=256` (+ LDR `ARGB32` option & fixed unloaded `origCube` log warning), `ShadowResolution=Low`, `ShadowCascades=0`, `MergeBloatedDynamicFonts` (`English SDF` 4K cleared → 3× 4K fonts), `UnloadIdleAudioClips`, Dual GC, `TrimProcessWorkingSet`, and full `[Diag:Memory]` CPU profiler.
- **`v1.1.1`** — Fixed IL2CPP-stripped `TerrainData.baseMapResolution` using `Internal_baseMapResolution` (`85.3 → 5.3 MB`), fixed generic `AddComponent<Skybox/Camera>()` crash using non-generic `AddComponent(Il2CppType.Of<Camera>())` with leak-free `cubeRT` cleanup (`Sky 99.4 → 3.4 MB`), and added full material-slot rebinding + orphan 4K font atlas cleanup (`orphans=0`).
- **`v1.1.0`** — Added GPU lightmap & skybox downsampling, terrain BaseMap reduction, deferred orphan font sweep, and `DisableMainCameraHDR=true` default.
- **`v1.0.8`** — Added lossless duplicate TMP font atlas deduplication (`~260 MB` saved).
- **`v1.0.7`** — Removed `SetupNewAtlasTexture` width/height mutation that crashed `UnityPlayer.dll`; added 4K font ownership diagnostics.
- **`v1.0.6`** — Added `[Diag:RenderTextures]` and `[Diag:FontAtlases]` diagnostics.
- **`v1.0.5`** — Implemented accurate GPU VRAM estimator for Release builds, 5-category bar, Top 20 + Top 10 `NoMip` logging, and `TranslucentImage` downsampling.
- **`v1.0.4`** — Added cyber-blue IMGUI overlay, 60s dual-line chart, Top 10 textures, and cleanup toast.
- **`v1.0.3`** — Fixed `SidePortraitQuality.RenderInterval` IL2CPP `const` crash.
- **`v1.0.2`** — Refactored all 8 Harmony patches to class-level `[HarmonyPatch]`; fully blocked 231 dress bundle preloads.
- **`v1.0.1`** — Added `BeginPresetPreload` / `PreloadBundlesAsync` / `SidePortraitQuality.Bind` patches.
- **`v1.0.0`** — Initial release.

---

## 8. FAQ / Troubleshooting

1. **`F9` does nothing or overlay doesn't appear?**
   - Check `BepInEx\LogOutput.log` for `VramOptimizer v1.3.0 loaded.` and 8 `[Patch] Applied ... (1 method(s))` lines.
   - Make sure `ShowOverlayOnStartup` / `LogStatsHotkeyVk` aren't set to `0`.
2. **Why does the Top 10 sum differ slightly from `TexMem`?**
   - `EstimateTextureGpuBytes` computes theoretical GPU bytes (including DX11 `RGB24→RGBA32` expansion), while `Texture.currentTextureMemory` is Unity's internal counter.
3. **Old unused keys (like `SidePortraitRenderInterval`) in `.cfg`?**
   - Harmless—remove them manually or delete the `.cfg` to regenerate a clean one.
4. **Unexpected stutter or visual issue?**
   - Check `BepInEx\ErrorLog.log` and `LogOutput.log`; disable individual options by setting them to `false` or `-1` in the `.cfg`. Hide the HUD (`F9`) during normal play to eliminate the 2-second texture scan.
