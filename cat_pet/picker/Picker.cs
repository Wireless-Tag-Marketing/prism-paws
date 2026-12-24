using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal sealed class Cat
{
    public string Id { get; private set; }
    public string Number { get; private set; }
    public string Name { get; set; }
    public string Breed { get; private set; }
    public string Tint { get; private set; }
    public bool IsCurrent { get; set; }
    public BitmapSource Portrait { get; set; }
    public string Title { get { return Name + " · " + Breed + (IsCurrent ? "，当前" : ""); } }

    public Cat(string id, string number, string name, string breed, string tint)
    {
        Id = id;
        Number = number;
        Name = name;
        Breed = breed;
        Tint = tint;
    }
}

internal static class Picker
{
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Desktop = Path.Combine(Root, "runtime", "KuroCat.exe");
    static readonly string Settings = Path.Combine(Root, ".local", "kuro-cat-pet", "settings.json");
    static readonly string Defaults = Path.Combine(Root, "runtime", "defaults.json");
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    static readonly Cat[] Cats = {
        new Cat("nannan", "1", "囡囡", "索马里猫", "#F8E7DF"),
        new Cat("orange-tabby", "2", "Echo", "橘白虎斑", "#FBEDD3"),
        new Cat("ruyi", "3", "如意", "蓝白长毛猫", "#E1EFF2"),
        new Cat("jinbao", "4", "进宝", "英国短毛猫", "#EAE7F3"),
        new Cat("black", "5", "BiuBiu", "黑猫", "#EAF0DC"),
        new Cat("paopao", "6", "泡泡", "美短银虎斑加白", "#E4EBF5")
    };

    static Dictionary<string, object> Parse(string source)
    {
        var settings = Json.Deserialize<Dictionary<string, object>>(source);
        if (settings == null || !settings.ContainsKey("catBreed") || !(settings["catBreed"] is string))
            throw new InvalidDataException("未找到有效的 KuroCat 配置。");
        return settings;
    }

    static void SaveBreed(string path, string id)
    {
        // Read at click time, since the desk pet can also update these settings.
        bool exists = File.Exists(path);
        string source = File.ReadAllText(exists ? path : Defaults, Utf8);
        var settings = Parse(source);
        if (exists && (string)settings["catBreed"] == id) return;
        settings["catBreed"] = id;
        // Keep upstream formatting and arbitrary numeric precision on normal files.
        var matches = Regex.Matches(source, "\"catBreed\"\\s*:\\s*\"([a-zA-Z0-9_-]+)\"");
        string next;
        if (matches.Count == 1) {
            var value = matches[0].Groups[1];
            next = source.Remove(value.Index, value.Length).Insert(value.Index, id);
            if ((string)Parse(next)["catBreed"] != id) throw new InvalidDataException("无法确认品种字段。");
        } else {
            next = Json.Serialize(settings);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            File.WriteAllText(tmp, next, Utf8);
            if (exists) {
                if (File.ReadAllText(path, Utf8) != source)
                    throw new IOException("桌宠刚更新了配置，请重新选择。");
                File.Replace(tmp, path, null);
            } else {
                File.Move(tmp, path);
            }
        } finally {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    static bool MatchesDesktop(int session, int candidateSession, string executable)
    {
        if (candidateSession != session) return false;
        if (String.IsNullOrEmpty(executable))
            throw new IOException("无法确认正在运行的 KuroCat 所在目录。请先从系统托盘退出桌宠，再重新选猫。");
        if (!String.Equals(executable, Desktop, StringComparison.OrdinalIgnoreCase))
            throw new IOException("正在运行的是另一套 KuroCat。请使用那一套的选猫器，或先从系统托盘退出桌宠，再在这里选猫。");
        return true;
    }

    static bool DesktopRunning()
    {
        int session;
        using (var self = Process.GetCurrentProcess()) session = self.SessionId;
        var candidates = Process.GetProcessesByName("KuroCat");
        try {
            bool running = false;
            foreach (var process in candidates) {
                try {
                    int otherSession = process.SessionId;
                    var module = otherSession == session ? process.MainModule : null;
                    // Inspect every candidate, even if a matching desktop was found.
                    running |= MatchesDesktop(session, otherSession, module == null ? null : module.FileName);
                } catch (InvalidOperationException) {
                    // Process exited between enumeration and inspection.
                } catch (Win32Exception) {
                    try { if (process.HasExited) continue; }
                    catch (InvalidOperationException) { continue; }
                    catch (Win32Exception) { }
                    throw new IOException("无法读取 KuroCat 的进程信息。请确认选猫器与桌宠的运行权限一致，或先从系统托盘退出桌宠。");
                }
            }
            return running;
        } finally {
            foreach (var process in candidates) process.Dispose();
        }
    }

    static void Choose(Window window, Cat cat)
    {
        try {
            bool running = DesktopRunning();
            if (!running && (!File.Exists(Path.Combine(Root, "Start-KuroCat.cmd")) ||
                             !File.Exists(Desktop)))
                throw new FileNotFoundException("找不到 KuroCat，请将选猫程序放回项目根目录。");
            SaveBreed(Settings, cat.Id);
            if (!running) {
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                                                "/d /c Start-KuroCat.cmd") {
                    WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                start.EnvironmentVariables["KUROCAT_PICKER_START"] = "1";
                using (Process.Start(start)) { }
            }
            window.Close();
        } catch (Exception e) {
            MessageBox.Show(window, e.Message, "切换未完成", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    static FrameworkElement BuildCards()
    {
        var settings = Parse(File.ReadAllText(File.Exists(Settings) ? Settings : Defaults, Utf8));
        object tags;
        settings.TryGetValue("catNameTags", out tags);
        var names = tags as Dictionary<string, object>;
        foreach (Cat cat in Cats) {
            cat.IsCurrent = (string)settings["catBreed"] == cat.Id;
            object tag;
            if (names != null && names.TryGetValue(cat.Id, out tag)) {
                var entry = tag as Dictionary<string, object>;
                object name;
                if (entry != null && entry.TryGetValue("name", out name) && !String.IsNullOrWhiteSpace(name as string))
                    cat.Name = (string)name;
            }
            string path = Path.Combine(Root, "runtime", "portraits", cat.Id + ".png");
            if (File.Exists(path)) {
                using (var stream = File.OpenRead(path)) {
                    cat.Portrait = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    cat.Portrait.Freeze();
                }
            }
        }
        using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Picker.xaml")) {
            var panel = (FrameworkElement)XamlReader.Load(xaml);
            panel.DataContext = Cats;
            return panel;
        }
    }

    static void SavePreview(FrameworkElement cards)
    {
        cards.Measure(new Size(cards.Width, cards.Height));
        cards.Arrange(new Rect(0, 0, cards.Width, cards.Height));
        cards.Dispatcher.Invoke(new Action(cards.UpdateLayout), DispatcherPriority.Loaded);
        var bitmap = new RenderTargetBitmap((int)cards.Width, (int)cards.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(cards);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        var folder = Directory.CreateDirectory(Path.Combine(Root, "picker"));
        using (var stream = File.Create(Path.Combine(folder.FullName, "preview.png"))) png.Save(stream);
    }

    static int ShortcutIndex(Key key)
    {
        if (key >= Key.D1 && key <= Key.D9) return key - Key.D1;
        if (key >= Key.NumPad1 && key <= Key.NumPad9) return key - Key.NumPad1;
        return -1;
    }

    static void SelfTest()
    {
        if (!MatchesDesktop(1, 1, Desktop.ToUpperInvariant()) || MatchesDesktop(1, 2, null))
            throw new InvalidDataException("Desktop session or path comparison failed.");
        foreach (var other in new[] { Path.Combine(Root, "other", "runtime", "KuroCat.exe"), null }) {
            try { MatchesDesktop(1, 1, other); }
            catch (IOException) { continue; }
            throw new InvalidDataException("A different or inaccessible desktop was accepted.");
        }
        string file = Path.GetTempFileName();
        const string sample = "{\n  \"catBreed\": \"black\", \"catNameTags\":{\"black\":{\"name\":\"囡囡\"}},"
                            + " \"scale\":0.85000000001, \"showKeyBubbles\":true, \"extra\":[null, 4]\n}";
        try {
            File.WriteAllText(file, sample, Utf8);
            for (int i = 0; i < Cats.Length; ++i) {
                var cat = Cats[i];
                if (cat.Number != (i + 1).ToString() ||
                    ShortcutIndex(Key.D1 + i) != i || ShortcutIndex(Key.NumPad1 + i) != i)
                    throw new InvalidDataException("Shortcut regression: " + cat.Id);
                SaveBreed(file, cat.Id);
                var expected = sample.Replace(": \"black\"", ": \"" + cat.Id + "\"");
                if (File.ReadAllText(file, Utf8) != expected || File.ReadAllBytes(file)[0] != (byte)'{')
                    throw new InvalidDataException("Settings regression: " + cat.Id);
            }
            File.WriteAllText(file, "{", Utf8);
            bool rejected = false;
            try { SaveBreed(file, "ruyi"); } catch (Exception) { rejected = true; }
            if (!rejected || File.ReadAllText(file, Utf8) != "{")
                throw new InvalidDataException("Invalid input was overwritten.");
        } finally {
            if (File.Exists(file)) File.Delete(file);
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        try {
            if (args.Length == 1 && args[0] == "--test") { SelfTest(); return 0; }
            var app = new Application();
            var cards = BuildCards();
            if (args.Length == 1 && args[0] == "--preview") { SavePreview(cards); return 0; }
            if (args.Length != 0) return 2;
            var area = SystemParameters.WorkArea;
            double scale = Math.Min(1, Math.Min((area.Width - 48) / cards.Width,
                                                (area.Height - 80) / cards.Height));
            var window = new Window {
                Title = "KuroCat · 选猫",
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                SizeToContent = SizeToContent.WidthAndHeight,
                ResizeMode = ResizeMode.NoResize,
                Content = new Viewbox { Width = cards.Width * Math.Max(0.01, scale), Child = cards }
            };
            window.AddHandler(Button.ClickEvent, new RoutedEventHandler((sender, e) => {
                var button = e.OriginalSource as Button;
                if (button != null && button.DataContext is Cat) Choose(window, (Cat)button.DataContext);
            }));
            window.PreviewKeyDown += (sender, e) => {
                if (e.Key == Key.Escape) { window.Close(); return; }
                if (Keyboard.Modifiers != ModifierKeys.None || e.IsRepeat) return;
                int index = ShortcutIndex(e.Key);
                if (index >= 0 && index < Cats.Length) { e.Handled = true; Choose(window, Cats[index]); }
            };
            return app.Run(window);
        } catch (Exception ex) {
            if (args.Length == 0) MessageBox.Show(ex.Message, "无法打开选猫窗口", MessageBoxButton.OK, MessageBoxImage.Error);
            else Console.Error.WriteLine(ex.ToString());
            return 1;
        }
    }
}
