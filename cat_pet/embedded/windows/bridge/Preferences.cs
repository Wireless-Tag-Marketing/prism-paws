using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PetLink
{
    internal sealed class Preferences
    {
        const int Limit = 8;
        readonly List<string> history = new List<string>(Limit);
        readonly string file;

        public bool English { get; private set; }
        public string[] History { get { return history.ToArray(); } }

        public Preferences() : this(LocalDirectory()) { }

        static string LocalDirectory()
        {
            try {
                string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return String.IsNullOrEmpty(root) ? null : Path.Combine(root, "PetLink");
            } catch (Exception) {
                return null;
            }
        }

        // The first line is the language. All other lines must be plain IPv4 addresses.
        internal Preferences(string directory)
        {
            if (directory == null) return;
            try {
                file = Path.Combine(directory, "preferences.txt");
                if (!File.Exists(file) || new FileInfo(file).Length > 4096) return;
                using (var input = File.OpenText(file)) {
                    English = input.ReadLine() == "en";
                    string line;
                    while (history.Count < Limit && (line = input.ReadLine()) != null) {
                        IPAddress address;
                        if (!TryAddress(line, out address)) continue;
                        string value = address.ToString();
                        if (!history.Contains(value)) history.Add(value);
                    }
                }
            } catch (Exception) {
                // A missing or unreadable preferences file must not prevent a connection.
            }
        }

        public static bool TryAddress(string text, out IPAddress ip)
        {
            ip = null;
            if (String.IsNullOrWhiteSpace(text)) return false;
            text = text.Trim();
            IPAddress address;
            // IPAddress.TryParse also accepts shortened, hexadecimal and octal forms.
            if (text.Length < 7 || text.Length > 15 || !IPAddress.TryParse(text, out address) ||
                address.AddressFamily != AddressFamily.InterNetwork || address.Equals(IPAddress.Any) ||
                address.ToString() != text) return false;
            ip = address;
            return true;
        }

        public bool SetEnglish(bool english)
        {
            English = english;
            return Save();
        }

        public bool Remember(string ip)
        {
            IPAddress address;
            if (!TryAddress(ip, out address)) return false;
            string value = address.ToString();
            history.Remove(value);
            history.Insert(0, value);
            if (history.Count > Limit) history.RemoveAt(Limit);
            return Save();
        }

        public bool ClearHistory()
        {
            history.Clear();
            return Save();
        }

        // Retain session changes on I/O failure. Never truncate the previous file in place.
        bool Save()
        {
            if (file == null) return false;
            string temp = null;
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string path = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    temp = path;
                    using (var writer = new StreamWriter(stream, Encoding.ASCII)) {
                        writer.WriteLine(English ? "en" : "zh");
                        foreach (string value in history) writer.WriteLine(value);
                        writer.Flush();
                        stream.Flush(true);
                    }
                }
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
                temp = null;
                return true;
            } catch (Exception) {
                return false;
            } finally {
                if (temp != null) {
                    try { File.Delete(temp); } catch (Exception) { }
                }
            }
        }

        static void Check(bool success)
        {
            if (!success) throw new InvalidOperationException("PetLink preferences self-test failed.");
        }

        public static void SelfTest()
        {
            string folder = Path.Combine(Path.GetTempPath(), "PetLink-test-" + Guid.NewGuid().ToString("N"));
            var prefs = new Preferences(folder);
            try {
                Check(!prefs.English && prefs.History.Length == 0);
                foreach (string bad in new[] { null, "", "0.0.0.0", "127.1", "012.0.0.1",
                                               "256.0.0.1", "::1", "10.0.0.1:80", "example.com" })
                    Check(!prefs.Remember(bad));
                Check(prefs.History.Length == 0 && prefs.SetEnglish(true));
                for (int i = 1; i <= 9; ++i) Check(prefs.Remember("192.168.1." + i));
                Check(prefs.Remember(" 192.168.1.3 "));
                var saved = new Preferences(folder);
                string[] ips = saved.History;
                Check(saved.English && ips.Length == Limit && ips[0] == "192.168.1.3" &&
                      ips[1] == "192.168.1.9" && ips[7] == "192.168.1.2");
                ips[0] = "";
                Check(saved.History[0] == "192.168.1.3" && saved.ClearHistory());
                saved = new Preferences(folder);
                Check(saved.English && saved.History.Length == 0);
                File.WriteAllText(prefs.file, "bad\n10.0.0.2\ninvalid\n10.0.0.2\n0.0.0.0\n");
                saved = new Preferences(folder);
                Check(!saved.English && saved.History.Length == 1 && saved.History[0] == "10.0.0.2");
                var session = new Preferences(null);
                Check(!session.SetEnglish(true) && session.English);
            } finally {
                if (File.Exists(prefs.file)) File.Delete(prefs.file);
                if (Directory.Exists(folder)) Directory.Delete(folder);
            }
        }
    }
}
