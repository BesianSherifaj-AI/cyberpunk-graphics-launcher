# Cyberpunk Graphics Launcher

A small Windows launcher for switching between two neural rendering profiles in Cyberpunk 2077. Pick **Max HQ** or **Combat**, then choose **Launch game** or **Run benchmark**. During play, press **F8** to switch profiles. The mod displays **Neural Rendering On** for HQ and **Off** for Combat. Your choice in the launcher sets the starting profile for the next launch.

## Requirements

- 64-bit Windows with .NET Framework 4.8 and a working installation of Cyberpunk 2077.
- A working DXGI installation of the community OptiScaler DLSS5 fork v1.3.0. The launcher expects `dxgi.dll`, `OptiScaler.ini`, `nvngx_dlssnr.dll` and `nvngx.dll_dlssnr.dll` beside `Cyberpunk2077.exe`. Follow the upstream instructions to set up the compatible mod and runtime. [OptiScaler DLSS5 release](https://github.com/Skynizz/optiscaler-dlss5/releases/tag/v1.3.0)

## Run

Download the ZIP from [Releases](https://github.com/BesianSherifaj-AI/cyberpunk-graphics-launcher/releases/latest), extract it and open **Cyberpunk Graphics Launcher.exe**. The launcher looks for common Epic, Steam and GOG installation locations. For a custom location it prompts for `Cyberpunk2077.exe` and remembers the folder. You can also set `CYBERPUNK2077_DIR` to the game root or its `bin\x64` folder.

**2× frame generation** inserts one generated frame per rendered frame. **Two neural passes** run the Natural detail model twice. **Neural supersampling** increases the model's internal resolution before downsampling for display. The launcher configures the neural effect. You control frame generation, DLAA and ray tracing in Cyberpunk.

## Configuration and recovery

**Max HQ** runs two Natural neural passes at twice the output width and height. At 1920×1080, the model processes 3840×2160 and the result is filtered back to 1080p with Lanczos3. The game still renders at its own selected resolution. By default an adaptive two-frame cache carries the detail using game motion vectors and refreshes early when new surfaces appear. Fast-moving pixels can blend up to 35% toward the original game image to reduce dragging on thin edges.

For full-rate detail, select **Refresh HQ detail every rendered frame (slower)**. Both modes use the same spatial resolution. **Combat** switches off the neural effect. It keeps your existing DLAA, ray reconstruction, path tracing and frame-generation selections. If you launch in Combat, F8 still brings back the chosen HQ cadence.

Profile selection takes effect when you launch the game or its benchmark. The launcher updates the neural settings in the existing `[DlssNr]` section of `OptiScaler.ini` and preserves the other sections. On its first file change, it saves the previous configuration beside the original as `OptiScaler.ini.before-graphics-launcher.bak`. To restore that snapshot, close Cyberpunk, then copy the backup over `OptiScaler.ini`. The executable starts the game directly. While Cyberpunk is open, the launch button brings the game back to the foreground.

## RTX 4090 benchmark

Cyberpunk 2077 v2.5, 1920×1080, RTX 4090, Core i7-13700K, native DLAA, ray reconstruction, path tracing and NVIDIA 2× frame generation. The FPS figures include generated frames. These are results from individual built-in benchmark runs with capture off.

- Max HQ with adaptive refresh (default) — 92.4 FPS average, 82.1 minimum.
- Max HQ refreshing every rendered frame — 71.1 FPS average, 67.9 minimum.
- Combat — 139.7 FPS average, 127.2 minimum.

The neural runtime reported both Natural passes at 3840×2160. An adaptive result depends on motion and newly revealed surfaces. Campaign gameplay and other output resolutions can produce different results.

## Build from source

Run `./build.ps1` in PowerShell on 64-bit Windows. The script uses the Windows .NET Framework C# compiler and the WPF assemblies to produce `build/Cyberpunk Graphics Launcher.exe`. The interface is embedded in the executable. An optional personal banner named `Afterlife.jpg` beside the executable appears in the header.

Run `powershell.exe -NoProfile -File .\test-profile.ps1` to exercise the release build against an isolated settings fixture. The test covers mode switching, full-rate processing, backup integrity, repeated launches and invalid configuration.
