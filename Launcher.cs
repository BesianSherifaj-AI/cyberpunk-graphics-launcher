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
    private static RadioButton max, combat;
    private static CheckBox everyFrame;
    private static Button launch, benchmark;
    private static TextBlock status;
    private static bool? wasRunning;
    private static DateTime pendingUntil;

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
                everyFrame = (CheckBox)window.FindName("EveryFrame");
                launch = (Button)window.FindName("Launch");
                benchmark = (Button)window.FindName("Benchmark");
                status = (TextBlock)window.FindName("Status");
                if (!File.Exists(Ini))
                    throw new FileNotFoundException("Install OptiScaler DLSS5 v1.3.0 and configure its neural runtime first. Expected " + Ini);
                string body = GetSection(File.ReadAllText(Ini)).Value;
                combat.IsChecked = String.Equals(Value(body, "Enabled"), "false", StringComparison.OrdinalIgnoreCase);
                max.IsChecked = combat.IsChecked != true;
                everyFrame.IsChecked = Value(body, "WorkingScale") == ModelScale &&
                    String.Equals(Value(body, "CacheEnabled"), "false", StringComparison.OrdinalIgnoreCase);
                launch.Click += delegate { Start(false); };
                benchmark.Click += delegate { Start(true); };
                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                timer.Tick += delegate { Refresh(); };
                timer.Start();
                Refresh();
                new Application().Run(window);
                timer.Stop();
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

    private static void Apply(bool useMax, bool fullRate)
    {
        foreach (string name in new[] {"Cyberpunk2077.exe", "dxgi.dll", "nvngx_dlssnr.dll", "nvngx.dll_dlssnr.dll"})
            if (!File.Exists(Path.Combine(Bin, name)))
                throw new FileNotFoundException("The tested DXGI installation requires " + name + " in " + Bin);
        byte[] original = File.ReadAllBytes(Ini);
        var encoding = new UTF8Encoding(false, true);
        string text = encoding.GetString(original);
        Group section = GetSection(text);
        string body = section.Value;
        // Keep the HQ parameters ready even when starting in Combat so F8 can restore HQ live.
        string[,] values = { {"Enabled", useMax ? "true" : "false"}, {"ToggleKey", "119"},
            {"WorkingScale", ModelScale}, {"Passes", "2"}, {"Style", "1"}, {"PassStyles", "1"},
            {"CacheEnabled", fullRate ? "false" : "true"}, {"CacheInterval", "2"}, {"CacheAdaptive", "auto"},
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
        foreach (Process game in games)
        {
            using (game)
            {
                try { if (handle == IntPtr.Zero) handle = game.MainWindowHandle; }
                catch (InvalidOperationException) { }
            }
        }
        return games.Length != 0;
    }

    private static void Refresh()
    {
        IntPtr handle;
        bool running = FindGame(out handle);
        bool pending = !running && DateTime.UtcNow < pendingUntil;
        max.IsEnabled = combat.IsEnabled = everyFrame.IsEnabled = benchmark.IsEnabled = !running && !pending;
        launch.IsEnabled = !pending && (!running || handle != IntPtr.Zero);
        launch.Content = running ? "Return to game" : pending ? "Starting game…" : "Launch game";
        if (running) pendingUntil = DateTime.MinValue;
        if (wasRunning != running && !pending)
            status.Text = running ? "Press F8 in Cyberpunk to change modes." : "Your selected profile applies when you launch.";
        wasRunning = running;
    }

    private static void Start(bool runBenchmark)
    {
        try
        {
            IntPtr handle;
            if (FindGame(out handle)) { Focus(handle); return; }
            if (DateTime.UtcNow < pendingUntil) return;
            bool useMax = max.IsChecked == true;
            Apply(useMax, everyFrame.IsChecked == true);
            using (var process = Process.Start(new ProcessStartInfo(Game, runBenchmark ? "-benchmark" : "")
                { WorkingDirectory = Bin, UseShellExecute = false })) { }
            pendingUntil = DateTime.UtcNow.AddSeconds(8);
            status.Text = "Starting Cyberpunk with " + (useMax ? "Max realism." : "Combat mode.");
            Refresh();
        }
        catch (Exception error) { status.Text = error.Message; }
    }
}
