# Cyberpunk Graphics Launcher

Choose **Showcase 4×**, **Max HQ** or **Combat**, then click **Launch game** or **Run benchmark**. Keep the launcher open during play. Press **F8** to drop into Combat. To raise quality again, select the profile in the launcher, click **Launch selected after exit**, then save and quit Cyberpunk normally. The launcher starts the selected profile in a new game process. You can cancel the queue before you exit.

## Requirements

- 64-bit Windows with .NET Framework 4.8 and a working installation of Cyberpunk 2077.
- A working DXGI installation of the community OptiScaler DLSS5 fork v1.3.0. The launcher expects `dxgi.dll`, `OptiScaler.ini`, `nvngx_dlssnr.dll` and `nvngx.dll_dlssnr.dll` beside `Cyberpunk2077.exe`. Follow the upstream instructions to set up the compatible mod and runtime. [OptiScaler DLSS5 release](https://github.com/Skynizz/optiscaler-dlss5/releases/tag/v1.3.0)

## Run

Download the ZIP from [Releases](https://github.com/BesianSherifaj-AI/cyberpunk-graphics-launcher/releases/latest), extract it and open **Cyberpunk Graphics Launcher.exe**. The launcher looks for common Epic, Steam and GOG installation locations. For a custom location it prompts for `Cyberpunk2077.exe` and remembers the folder. You can also set `CYBERPUNK2077_DIR` to the game root or its `bin\x64` folder.

## Profiles

- **Showcase 4×** runs four Natural neural detail passes on every rendered frame. The model operates at twice the display width and height. At 1920×1080 output that is 3840×2160, filtered back to 1080p. It is the most GPU-intensive profile.
- **Max HQ** runs two Natural passes at the same working resolution. Its adaptive cache refreshes every second rendered frame or earlier where surfaces are newly visible. Select **Refresh Max HQ detail every rendered frame** for the previous full-rate HQ option.
- **Combat** turns off the neural detail pass. All three profiles use your existing in-game resolution, DLAA, ray tracing and frame generation.

The **4×** label counts neural passes. The RTX 4090 setup below uses NVIDIA 2× frame generation, which inserts one generated frame for each rendered frame. NVIDIA's native 4× Multi Frame Generation requires different hardware. [NVIDIA frame generation support](https://www.nvidia.com/en-us/geforce/news/gfecnt/20251/dlss4-multi-frame-generation-ai-innovations/)

## Switching during play

A GPU hang on the test system coincided with the first neural model allocation partway through a Combat session. This release disables the mod's native toggle and comparison shortcuts. F8 in the foreground game, or **Use Combat now** in the launcher, sends a single off command for the render thread to consume. Repeated presses leave Combat active until the game exits. Quality increases and changes between Max HQ and Showcase take effect at startup.

Start Cyberpunk through this launcher to use F8 and the launch queue. In menus the command can wait until game rendering resumes. Closing the launcher cancels any queued launch. The launcher never initiates a game exit.

## Configuration and recovery

The launcher updates the neural settings in the existing `[DlssNr]` section of `OptiScaler.ini` before launching. On the first change it saves the previous configuration as `OptiScaler.ini.before-graphics-launcher.bak` in the same folder. To restore it, close Cyberpunk and copy that backup over `OptiScaler.ini`. During play the launcher uses OptiScaler's one-shot `dlssnr-set.txt` control for Combat. If another tool already has a pending command, the launcher leaves it alone.

Cyberpunk v2.5 can reset difficulty to Hard during its built-in benchmark. If the launcher stays open, it restores the prior settings file when the difficulty reset is the only change. Any other settings edit prevents that restore.

## RTX 4090 benchmark

Cyberpunk 2077 v2.5 at 1920×1080 with a Core i7-13700K, native DLAA, ray reconstruction, path tracing and NVIDIA 2× frame generation. These uncaptured built-in benchmark averages include generated frames. The two-pass figures are from earlier runs of the same rendering configurations.

- Showcase 4× — 47.8 FPS average, 46.2 minimum. The mod reported four Natural passes at a 3840×2160 working resolution.
- Max HQ, adaptive — 92.4 FPS average, 82.1 minimum.
- Max HQ, every rendered frame — 71.1 FPS average, 67.9 minimum.
- Combat — 140.0 FPS average, 127.3 minimum.

[Watch the 20-second Max HQ and Showcase comparison](https://github.com/BesianSherifaj-AI/cyberpunk-graphics-launcher/releases/download/v1.1.0/Max-HQ-vs-Showcase-preview.mp4).

Separate live-switch benchmarks exercised both quality profiles dropping to Combat. Long campaign sessions can behave differently from the benchmark.

## Build from source

Run `./build.ps1` in PowerShell on 64-bit Windows. The script uses the Windows .NET Framework C# compiler and the WPF assemblies to produce `build/Cyberpunk Graphics Launcher.exe`. The interface is embedded in the executable. An optional personal banner named `Afterlife.jpg` beside the executable appears in the header.

Run `powershell.exe -NoProfile -File .\test-profile.ps1` to exercise the release build against an isolated settings fixture. The test covers all three profiles, full-rate HQ, backup integrity, repeated application, malformed configuration, occupied commands and the one-way Combat control.
