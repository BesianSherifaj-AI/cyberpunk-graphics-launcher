using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

internal static class Launcher
{
    private const string Title = "Cyberpunk Graphics Launcher";
    private const string ModelScale = "2.0";
    private static string Bin;
    private static string Ini { get { return Path.Combine(Bin, "OptiScaler.ini"); } }
    private static string Game { get { return Path.Combine(Bin, "Cyberpunk2077.exe"); } }
    private static readonly Regex Section = new Regex(@"(?ms)^\[DlssNr\][ \t]*\r?\n(?<body>.*?)(?=^\[|\z)");
    private static Window window;
    private enum Profile { Combat, HQ, Showcase }
    private static RadioButton max, combat, showcase;
    private static CheckBox everyFrame;
    private static Button launch, benchmark;
    private static TextBlock status;
    private static Process session;
    private static Profile active, queued;
    private static bool hasQueue, queuedFullRate, dropped, registered;
    private static IntPtr launcherHandle;
    private const int CombatHotkey = 1;
    private const string CombatCommand = "# Cyberpunk Graphics Launcher - Combat only\r\nCompare=2\r\n";
    private static string ControlFile { get { return Path.Combine(Bin, "dlssnr-set.txt"); } }

    private static string LocateGame()
    {
        string prefs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                    "CyberpunkGraphicsLauncher", "game-folder.txt");
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programFiles86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string[] roots = {
            Environment.GetEnvironmentVariable("CYBERPUNK2077_DIR"),
            File.Exists(prefs) ? File.ReadAllText(prefs).Trim() : null,
            AppDomain.CurrentDomain.BaseDirectory,
            Path.Combine(programFiles, @"Epic Games\Cyberpunk2077"),
            Path.Combine(programFiles86, @"Steam\steamapps\common\Cyberpunk 2077"),
            Path.Combine(programFiles86, @"GOG Galaxy\Games\Cyberpunk 2077")
        };
        foreach (string root in roots.Where(path => !String.IsNullOrWhiteSpace(path)))
            foreach (string dir in new[] {root, Path.Combine(root, @"bin\x64")})
                if (File.Exists(Path.Combine(dir, "Cyberpunk2077.exe"))) return Path.GetFullPath(dir);
        var picker = new OpenFileDialog { Title = "Locate Cyberpunk2077.exe in the game's bin\\x64 folder",
            Filter = "Cyberpunk 2077|Cyberpunk2077.exe", CheckFileExists = true };
        if (picker.ShowDialog() != true) return null;
        if (!String.Equals(Path.GetFileName(picker.FileName), "Cyberpunk2077.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select Cyberpunk2077.exe in the game's bin\\x64 folder.");
        string selected = Path.GetDirectoryName(picker.FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(prefs));
        File.WriteAllText(prefs, selected);
        return selected;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string title);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    private static void Focus(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        if (IsIconic(hwnd)) ShowWindow(hwnd, 9);
        SetForegroundWindow(hwnd);
    }

    [STAThread]
    private static void Main()
    {
        bool created;
        using (var mutex = new Mutex(true, @"Local\Cyberpunk2077RealismGraphicsLauncher", out created))
        {
            if (!created) { Focus(FindWindow(null, Title)); return; }
            try
            {
                string folder = AppDomain.CurrentDomain.BaseDirectory;
                Bin = LocateGame();
                if (Bin == null) return;
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Launcher.xaml"))
                    window = (Window)XamlReader.Load(stream);
                string banner = Path.Combine(folder, "Afterlife.jpg");
                if (File.Exists(banner))
                    ((Image)window.FindName("Hero")).Source = new BitmapImage(new Uri(banner));
                max = (RadioButton)window.FindName("Max");
                combat = (RadioButton)window.FindName("Combat");
                showcase = (RadioButton)window.FindName("Showcase");
                everyFrame = (CheckBox)window.FindName("EveryFrame");
                launch = (Button)window.FindName("Launch");
                benchmark = (Button)window.FindName("Benchmark");
                status = (TextBlock)window.FindName("Status");
                if (!File.Exists(Ini))
                    throw new FileNotFoundException("Install OptiScaler DLSS5 v1.3.0 and configure its neural runtime first. Expected " + Ini);
                string body = GetSection(File.ReadAllText(Ini)).Value;
                combat.IsChecked = String.Equals(Value(body, "Enabled"), "false", StringComparison.OrdinalIgnoreCase);
                showcase.IsChecked = combat.IsChecked != true && Value(body, "Passes") == "4";
                max.IsChecked = !Selected(Profile.Combat) && !Selected(Profile.Showcase);
                everyFrame.IsChecked = Selected(Profile.HQ) && Value(body, "WorkingScale") == ModelScale &&
                    String.Equals(Value(body, "CacheEnabled"), "false", StringComparison.OrdinalIgnoreCase);
                ((Button)window.FindName("Drop")).Click += delegate { DropToCombat(); };
                launch.Click += delegate { Action(false); };
                benchmark.Click += delegate { Action(true); };
                window.SourceInitialized += delegate {
                    launcherHandle = new WindowInteropHelper(window).Handle;
                    HwndSource.FromHwnd(launcherHandle).AddHook(OnWindowMessage);
                };
                status.Text = "Choose a profile to launch.";
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                timer.Tick += delegate { Refresh(); };
                window.Loaded += delegate { Refresh(); timer.Start(); };
                new Application().Run(window);
                timer.Stop();
                SetHotkey(false);
                if (session != null) session.Dispose();
            }
            catch (Exception error) { MessageBox.Show(error.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
        }
    }

    private static Group GetSection(string ini)
    {
        var matches = Section.Matches(ini);
        if (matches.Count != 1) throw new InvalidDataException("Expected one [DlssNr] section in " + Ini);
        return matches[0].Groups["body"];
    }

    private static Regex Option(string key)
    {
        return new Regex(@"(?m)^(?<prefix>[ \t]*" + Regex.Escape(key) + @"[ \t]*=[ \t]*)(?<value>[^;\s]+)(?=[ \t]*(?:;[^\r\n]*)?\r?$)");
    }

    private static string Value(string body, string key)
    {
        var values = Option(key).Matches(body);
        if (values.Count != 1) throw new InvalidDataException("Expected a single " + key + " setting in [DlssNr].");
        return values[0].Groups["value"].Value;
    }

    private static void Apply(Profile profile, bool fullRate)
    {
        foreach (string name in new[] {"Cyberpunk2077.exe", "dxgi.dll", "nvngx_dlssnr.dll", "nvngx.dll_dlssnr.dll"})
            if (!File.Exists(Path.Combine(Bin, name)))
                throw new FileNotFoundException("The tested DXGI installation requires " + name + " in " + Bin);
        byte[] original = File.ReadAllBytes(Ini);
        var encoding = new UTF8Encoding(false, true);
        string text = encoding.GetString(original);
        Group section = GetSection(text);
        string body = section.Value;
        bool four = profile == Profile.Showcase;
        string[,] values = { {"Enabled", profile == Profile.Combat ? "false" : "true"}, {"ToggleKey", "-1"}, {"CompareKey", "-1"},
            {"WorkingScale", ModelScale}, {"Passes", four ? "4" : "2"}, {"Style", "1"}, {"PassStyles", four ? "1,1,1" : "1"},
            {"CacheEnabled", four || (profile == Profile.HQ && fullRate) ? "false" : "true"}, {"CacheInterval", "2"}, {"CacheAdaptive", "auto"},
            {"MotionFade", "0.35"}, {"PreSr", "false"}, {"ScalingDownscaler", "auto"} };
        for (int index = 0; index < values.GetLength(0); index++)
        {
            string key = values[index, 0], value = values[index, 1];
            Value(body, key);
            body = Option(key).Replace(body, m => m.Groups["prefix"].Value + value);
        }
        if (body == section.Value) return;
        string updated = text.Substring(0, section.Index) + body + text.Substring(section.Index + section.Length);
        string temp = Ini + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, encoding.GetBytes(updated));
            if (!File.ReadAllBytes(Ini).SequenceEqual(original))
                throw new IOException("OptiScaler.ini changed while applying the profile. Try launching again.");
            string backup = Ini + ".before-graphics-launcher.bak";
            File.Replace(temp, Ini, File.Exists(backup) ? null : backup);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static bool FindGame(out IntPtr handle)
    {
        handle = IntPtr.Zero;
        Process[] games = Process.GetProcessesByName("Cyberpunk2077");
        bool running = false;
        foreach (Process game in games)
        {
            using (game)
            {
                try
                {
                    if (game.HasExited) continue;
                    running = true;
                    if (handle == IntPtr.Zero) handle = game.MainWindowHandle;
                }
                catch (InvalidOperationException) { }
            }
        }
        return running;
    }

    private static bool Selected(Profile profile)
    {
        var button = profile == Profile.Showcase ? showcase : profile == Profile.HQ ? max : combat;
        return button.IsChecked == true;
    }

    private static Profile Selection()
    {
        return Selected(Profile.Showcase) ? Profile.Showcase : Selected(Profile.HQ) ? Profile.HQ : Profile.Combat;
    }

    private static bool InForeground()
    {
        uint pid;
        GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        return session != null && !session.HasExited && pid == session.Id;
    }

    private static void SetHotkey(bool enable)
    {
        if (enable == registered || launcherHandle == IntPtr.Zero) return;
        if (!enable)
        {
            UnregisterHotKey(launcherHandle, CombatHotkey);
            registered = false;
        }
        else if (RegisterHotKey(launcherHandle, CombatHotkey, 0x4000 /* MOD_NOREPEAT */, 0x77 /* F8 */))
            registered = true;
    }

    private static IntPtr OnWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x0312 && wParam.ToInt32() == CombatHotkey && InForeground())
        {
            DropToCombat();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private static bool awaitingCombat;
    private static void DropToCombat()
    {
        if (session == null || session.HasExited || active == Profile.Combat || dropped) return;
        // The render thread reads this complete command between frames. Never ask it to create a model.
        string temp = ControlFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, CombatCommand, new UTF8Encoding(false));
            File.Move(temp, ControlFile);
            dropped = true;
            awaitingCombat = true;
            SetHotkey(false);
            status.Text = "Combat requested. The mod will apply it when rendering resumes.";
        }
        catch (IOException error) { status.Text = "Combat request could not be sent. " + error.Message; }
        catch (UnauthorizedAccessException error) { status.Text = error.Message; }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static void ClearPreviousCommand()
    {
        if (!File.Exists(ControlFile)) return;
        if (File.ReadAllText(ControlFile) != CombatCommand)
            throw new IOException("Another OptiScaler live command is pending. Review dlssnr-set.txt before launching.");
        File.Delete(ControlFile);
    }

    private static IntPtr externalHandle;
    private static bool external;
    private static DateTime nextScan;
    private static DateTime launchAfter;
    private static readonly string GameSettings = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        @"CD Projekt Red\Cyberpunk 2077\UserSettings.json");
    private static byte[] beforeBenchmark;
    private static readonly Regex Difficulty = new Regex(
        @"(?<first>""name""\s*:\s*""GameDifficulty""\s*,[^{}]*?""value""\s*:\s*"")[^""]+(?<middle>""\s*,\s*""index""\s*:\s*)\d+(?=\s*[,}])");

    // The built-in benchmark can change only difficulty to Hard/2. Restore the snapshot
    // only when the entire file matches that exact transition, including its encoding.
    private static void RestoreBenchmarkDifficulty(string path, byte[] original)
    {
        if (original == null || !File.Exists(path)) return;
        var utf8 = new UTF8Encoding(false, true);
        string previous = utf8.GetString(original);
        if (Difficulty.Matches(previous).Count != 1) return;
        byte[] expected = utf8.GetBytes(Difficulty.Replace(previous, "${first}Hard${middle}2"));
        if (expected.SequenceEqual(original)) return;
        using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        using (var data = new MemoryStream())
        {
            input.CopyTo(data);
            if (!data.ToArray().SequenceEqual(expected)) return;
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllBytes(temp, original); File.Replace(temp, path, null); }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }

    private static void Refresh()
    {
        if (session != null && session.HasExited)
        {
            int code = session.ExitCode;
            session.Dispose();
            session = null;
            SetHotkey(false);
            hasQueue = hasQueue && code == 0;
            awaitingCombat = false;
            nextScan = DateTime.MinValue;
            status.Text = code == 0 ? "Game closed. Choose a profile to launch." :
                "Cyberpunk exited with code " + code + ". Choose a profile to launch again.";
            if (beforeBenchmark != null)
            {
                try { RestoreBenchmarkDifficulty(GameSettings, beforeBenchmark); }
                catch (Exception error) { hasQueue = false; status.Text = "Check game difficulty after the benchmark. " + error.Message; }
                finally { beforeBenchmark = null; }
            }
            if (hasQueue)
            {
                launchAfter = DateTime.UtcNow.AddSeconds(2);
                status.Text = "Waiting for Cyberpunk to finish closing before launching " + queued + ".";
            }
        }
        if (session == null && DateTime.UtcNow >= nextScan)
        {
            external = FindGame(out externalHandle);
            nextScan = DateTime.UtcNow.AddSeconds(1);
            if (hasQueue && DateTime.UtcNow >= launchAfter)
            {
                hasQueue = false;
                if (external) status.Text = "Another Cyberpunk session is open. Queued launch cancelled.";
                else Start(queued, queuedFullRate, false);
            }
        }
        if (awaitingCombat && !File.Exists(ControlFile))
        {
            awaitingCombat = false;
            status.Text = "Combat active. Choose a quality profile for your next launch.";
        }
        SetHotkey(session != null && active != Profile.Combat && !dropped && InForeground());
        bool owned = session != null;
        bool busy = owned || external;
        bool editable = !hasQueue && (owned || !external);
        max.IsEnabled = combat.IsEnabled = showcase.IsEnabled = editable;
        everyFrame.IsEnabled = editable && Selected(Profile.HQ);
        launch.IsEnabled = !external || owned || externalHandle != IntPtr.Zero;
        launch.Content = hasQueue ? "Cancel queued launch" : owned ? "Launch selected after exit" :
            external ? "Return to game" : "Launch game";
        benchmark.IsEnabled = owned || (!busy && !hasQueue);
        benchmark.Content = busy ? "Return to game" : "Run benchmark";
        ((Button)window.FindName("Drop")).IsEnabled = owned && active != Profile.Combat && !dropped;
    }

    private static void Action(bool secondary)
    {
        if (session == null && hasQueue)
        {
            hasQueue = false;
            status.Text = "Queued launch cancelled.";
            Refresh();
            return;
        }
        if (session != null)
        {
            if (session.HasExited) { Refresh(); return; }
            if (secondary) { Focus(session.MainWindowHandle); return; }
            hasQueue = !hasQueue;
            if (hasQueue)
            {
                queued = Selection();
                queuedFullRate = everyFrame.IsChecked == true;
                status.Text = queued + " queued. Save and quit normally to launch it.";
            }
            else status.Text = "Queued launch cancelled.";
        }
        else Start(Selection(), everyFrame.IsChecked == true, secondary);
        Refresh();
    }

    private static void Start(Profile profile, bool fullRate, bool runBenchmark)
    {
        try
        {
            IntPtr handle;
            if (FindGame(out handle)) { Focus(handle); return; }
            ClearPreviousCommand();
            Apply(profile, fullRate);
            beforeBenchmark = runBenchmark && File.Exists(GameSettings) ? File.ReadAllBytes(GameSettings) : null;
            session = Process.Start(new ProcessStartInfo(Game, runBenchmark ? "-benchmark" : "")
                { WorkingDirectory = Bin, UseShellExecute = false });
            active = profile;
            dropped = false;
            awaitingCombat = false;
            external = false;
            status.Text = profile == Profile.Combat ? "Combat started. Quality profiles apply on the next launch." :
                profile + " started. Keep the launcher open for F8.";
        }
        catch (Exception error) { status.Text = error.Message; }
    }
}
