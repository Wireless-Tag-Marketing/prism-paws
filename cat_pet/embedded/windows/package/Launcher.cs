using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("PrismPaws Studio")]
[assembly: AssemblyProduct("PrismPaws Studio")]
[assembly: AssemblyVersion("1.0.0.0")]

internal static class Launcher
{
#if PAIRED
    const string Edition = "Paired";
#else
    const string Edition = "Standard";
#endif
    const string Title = "PrismPaws Studio";
    const string Desktop = @"runtime\KuroCat.exe";
    const string Picker = "选猫.exe";
    const string Setup = @"runtime\MicrosoftEdgeWebview2Setup.exe";

    static string Hash(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }

    // A second launch may come from a newer EXE, including a different
    // pairing bundle. Verify the entire running payload before opening its picker.
    static bool CheckPayload(string root, bool repair)
    {
        string prefix = Path.GetFullPath(root).TrimEnd('\\') + "\\";
        var assembly = Assembly.GetExecutingAssembly();
        using (var reader = new StreamReader(assembly.GetManifestResourceStream("PayloadIndex"), Encoding.UTF8)) {
            string line;
            int index = 0;
            while ((line = reader.ReadLine()) != null) {
                string expected = line.Substring(0, 64);
                string relative = line.Substring(66);
                string target = Path.GetFullPath(Path.Combine(root, relative));
                if (!target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("无效的程序路径。");
                string id = "Payload" + index++;
                if (File.Exists(target) && Hash(target) == expected) continue;
                if (!repair) return false;
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try {
                    using (var input = assembly.GetManifestResourceStream(id))
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        input.CopyTo(output);
                    if (Hash(temp) != expected) throw new InvalidDataException("文件损坏，请重新复制 EXE。");
                    if (File.Exists(target)) File.Replace(temp, target, null);
                    else File.Move(temp, target);
                } finally {
                    if (File.Exists(temp)) File.Delete(temp);
                }
            }
        }
        return true;
    }

    static void Prepare(string root)
    {
        CheckPayload(root, true);
        string data = Directory.CreateDirectory(Path.Combine(root, @".local\kuro-cat-pet")).FullName;
        string config = Path.Combine(data, "settings.json");
        string cats = Path.Combine(data, "cats.json");
        if (!File.Exists(config)) File.Copy(Path.Combine(root, @"runtime\defaults.json"), config);
        if (!File.Exists(cats)) File.Copy(Path.Combine(root, @"runtime\cats.json"), cats);
    }

    static bool HasWebView()
    {
        const string key = @"\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
        foreach (var prefix in new[] { @"HKEY_CURRENT_USER\Software", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node" }) {
            string value = Registry.GetValue(prefix + key, "pv", null) as string;
            Version version;
            if (value != null && Version.TryParse(value.TrimEnd('\0'), out version) && version.Major > 0) return true;
        }
        return false;
    }

    static bool EnsureWebView(string root)
    {
        if (HasWebView()) return true;
        if (MessageBox.Show("桌宠需要 Microsoft Edge WebView2 运行时。是否使用微软安装程序联网安装？",
            Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
        using (var installer = Process.Start(new ProcessStartInfo(Path.Combine(root, Setup), "/install") {
            WorkingDirectory = Path.Combine(root, "runtime"), UseShellExecute = false
        })) installer.WaitForExit();
        if (HasWebView()) return true;
        MessageBox.Show("安装完 WebView2 后请重新打开 PrismPaws Studio。离线电脑可从微软官网下载 Evergreen 独立安装程序。", Title);
        return false;
    }

    static Process Run(string root, string program, string args)
    {
        var info = new ProcessStartInfo(Path.Combine(root, program), args) {
            WorkingDirectory = root, UseShellExecute = false
        };
        info.EnvironmentVariables["APPDATA"] = Path.Combine(root, ".local");
        info.EnvironmentVariables["WEBVIEW2_USER_DATA_FOLDER"] = Path.Combine(root, @".local\WebView2");
        return Process.Start(info);
    }

    static void CheckChild(string root, string file, string arg)
    {
        using (var child = Run(root, file, arg)) {
            if (!child.WaitForExit(30000) || child.ExitCode != 0) throw new InvalidDataException(file);
        }
    }

    static void SelfTest()
    {
        string temp = Path.GetFullPath(Path.GetTempPath());
        string root = Path.Combine(temp, "PetLink 测试 " + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(root)) throw new IOException();
        Directory.CreateDirectory(root);
        try {
            Prepare(root);
            if (!File.Exists(Path.Combine(root, Desktop)) ||
                File.Exists(Path.Combine(root, @"runtime\pairing.txt")) != (Edition == "Paired"))
                throw new InvalidDataException("edition");
            string settings = Path.Combine(root, @".local\kuro-cat-pet\settings.json");
            File.AppendAllText(settings, "  ");
            string before = Hash(settings);
            string license = Path.Combine(root, @"runtime\LICENSE");
            if (!CheckPayload(root, false)) throw new InvalidDataException("matching payload");
            File.WriteAllText(license, "repair");
            if (CheckPayload(root, false) || File.ReadAllText(license) != "repair" || Hash(settings) != before)
                throw new InvalidDataException("read-only payload check");
            Prepare(root);
            if (Hash(settings) != before || File.ReadAllText(license) == "repair")
                throw new InvalidDataException("update");
            CheckChild(root, @"runtime\PetLink.exe", "--self-test");
            CheckChild(root, Picker, "--test");
            CheckChild(root, Picker, "--preview");
        } finally {
            if (Path.GetDirectoryName(Path.GetFullPath(root)) == temp.TrimEnd('\\') &&
                (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0) Directory.Delete(root, true);
        }
    }

    static int Launch()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (String.IsNullOrEmpty(local)) throw new IOException("找不到当前用户的应用数据目录。");
        string root = Path.Combine(local, "KuroCat-PetLink", Edition);
        using (var gate = new Mutex(false, @"Local\KuroCat.PetLink.Launch")) {
            try { if (!gate.WaitOne(0)) return 0; } catch (AbandonedMutexException) { }
            try {
                bool active = false;
                int session;
                using (var self = Process.GetCurrentProcess()) session = self.SessionId;
                var candidates = Process.GetProcessesByName("KuroCat");
                try {
                    foreach (var p in candidates) {
                        try {
                            if (p.SessionId != session) continue;
                            if (!String.Equals(p.MainModule.FileName, Path.Combine(root, Desktop),
                                               StringComparison.OrdinalIgnoreCase)) {
                                MessageBox.Show("已有另一套 KuroCat 正在运行。请先从系统托盘退出它，再打开 PrismPaws Studio。", Title);
                                return 0;
                            }
                            active = true;
                        } catch (InvalidOperationException) { }
                    }
                } finally {
                    foreach (var p in candidates) p.Dispose();
                }
                if (active) {
                    if (!CheckPayload(root, false)) {
                        MessageBox.Show("当前运行的程序与此安装包不一致。请先从系统托盘退出桌宠并关闭选猫窗口，再双击此 EXE 更新。", Title);
                        return 0;
                    }
                    using (Run(root, Picker, "")) { }
                    return 0;
                }
                Prepare(root);
                if (!EnsureWebView(root)) return 1;
                using (var app = Run(root, Desktop, "--p4")) {
                    if (app.WaitForExit(1200))
                        throw new IOException("桌宠启动后已退出。请检查 WebView2 和系统托盘中的桌宠实例。");
                }
            } finally { gate.ReleaseMutex(); }
        }
        return 0;
    }

    [STAThread]
    static int Main(string[] args)
    {
        bool test = args.Length == 1 && args[0] == "--self-test";
        try {
            if (test) { SelfTest(); return 0; }
            if (args.Length != 0) return 2;
            Application.EnableVisualStyles();
            return Launch();
        } catch (Exception ex) {
            if (test) Console.Error.WriteLine(ex);
            else MessageBox.Show("无法启动 PrismPaws Studio。\n\n" + ex.Message +
                "\n\n如正在更新，请先从系统托盘退出桌宠，关闭选猫窗口再试。", Title,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
