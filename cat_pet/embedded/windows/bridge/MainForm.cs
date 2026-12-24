using System;
using System.Diagnostics;
using System.Drawing;
using System.IO.Ports;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PetLink
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--self-test") {
                try {
                    Wire.SelfTest();
                    Preferences.SelfTest();
                    Rates.SelfTest();
                    using (var logo = Style.Logo()) return logo == null || logo.Width > 0 ? 0 : 1;
                } catch { return 1; }
            }
            if (args.Length != 0) return 2;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var source = new Frames();
            new Thread(source.Drain) { IsBackground = true, Name = "PetLink input" }.Start();
            using (var form = new MainForm(source, new Preferences())) {
                Application.Run(form);
                form.CloseLink();
            }
            return 0;
        }
    }

    internal sealed partial class MainForm : Form
    {
        const int W = 560, CardWidth = W - 44;
        readonly Frames frames;
        readonly Preferences prefs;
        readonly float zoom;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly ToolTip tips = new ToolTip();
        readonly Bitmap logo = Style.Logo();
        readonly ActionButton zh, en, usb, wifi, refresh, connect, pause, save, ports;
        readonly Label product, state, hint, heading, rate, unit, detail, foot;
        readonly Label setup, networkLabel, passwordLabel, instructions;
        readonly Entry ip, ssid, password;
        readonly Panel settings;
        readonly RateChart chart;
        string[] portNames = new string[0];
        string selectedPort;
        bool selectedSecureNetwork;
        Link link;
        Notice feedback, validation;
        bool warning, wireless, disconnecting, savedPrefs = true;
        long lastUpdate;

        int D(int logical) { return (int)Math.Round(logical * zoom); }
        string T(string chinese, string english) { return prefs.English ? english : chinese; }

        TControl Add<TControl>(Control parent, TControl item, int x, int y, int width, int height)
            where TControl : Control
        {
            item.SetBounds(D(x), D(y), D(width), D(height));
            parent.Controls.Add(item);
            return item;
        }

        Label TextAt(Control parent, int x, int y, int width, int height, Font type, Color color)
        {
            return Add(parent, new Label {
                AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false,
                Font = type, ForeColor = color, BackColor = parent.BackColor
            }, x, y, width, height);
        }

        Label Section(Control parent, Glyph glyph)
        {
            var label = TextAt(parent, 20, 13, 280, 28, Style.Header, Style.Ink);
            label.Padding = new Padding(D(26), 0, 0, 0);
            label.Paint += delegate(object sender, PaintEventArgs e) {
                Style.Symbol(e.Graphics, glyph, zoom, D(5), zoom, Style.Blue);
            };
            return label;
        }

        ActionButton ButtonAt(Control parent, int x, int y, int w, int h, Glyph glyph, Look face, EventHandler click)
        {
            var b = Add(parent, new ActionButton(glyph, face), x, y, w, h);
            b.Click += click;
            return b;
        }

        Panel Card(int top, int height)
        {
            return Add(this, new Surface(18, Color.White, false), 22, top, CardWidth, height);
        }

        public MainForm(Frames source, Preferences preferences)
        {
            frames = source;
            prefs = preferences;
            BackColor = Style.Canvas;
            ForeColor = Style.Ink;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ShowIcon = false;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            AutoScroll = true;
            Font = Style.Body;
            using (var g = CreateGraphics()) zoom = g.DpiX / 96f;
            SuspendLayout();
            ClientSize = new Size(D(W), D(681 + DisplaySpace));
            if (logo == null) {
                var name = TextAt(this, 24, 21, 129, 40, Style.Title, Style.Blue);
                name.TextAlign = ContentAlignment.MiddleCenter;
                name.Text = "PetLink";
            } else {
                Add(this, new PictureBox { Image = logo, SizeMode = PictureBoxSizeMode.Zoom,
                    AccessibleName = "Wireless-Tag", TabStop = false }, 24, 21, 129, 40);
            }
            Add(this, new Panel { BackColor = Color.FromArgb(211, 215, 223) }, 169, 23, 1, 36);
            product = TextAt(this, 185, 13, 210, 31, Style.Title, Style.Ink);
            TextAt(this, 186, 44, 236, 22, Style.Small, Style.Muted).Text = "WT9932P4C61-TINY  ·  480 × 640";
            var language = Add(this, new Surface(10, Style.Track, false), 428, 23, 110, 36);
            zh = ButtonAt(language, 2, 2, 53, 32, Glyph.None, Look.Selected, delegate { Language(false); });
            en = ButtonAt(language, 55, 2, 53, 32, Glyph.None, Look.Segment, delegate { Language(true); });
            zh.Text = "中文";
            en.Text = "EN";
            zh.AccessibleName = "简体中文";
            en.AccessibleName = "English";
            zh.Font = en.Font = Style.Small;

            var card = Card(82, 153);
            var mode = Add(card, new Surface(11, Style.Track, false), 20, 17, 240, 40);
            usb = ButtonAt(mode, 2, 2, 118, 36, Glyph.Usb, Look.Selected, delegate { Mode(false); });
            wifi = ButtonAt(mode, 120, 2, 118, 36, Glyph.Wifi, Look.Segment, delegate { Mode(true); });
            usb.Text = "USB";
            wifi.Text = "Wi-Fi";
            state = TextAt(card, 280, 17, 216, 40, Style.Body, Style.Muted);
            state.TextAlign = ContentAlignment.MiddleRight;
            state.Paint += delegate(object sender, PaintEventArgs e) {
                int w = TextRenderer.MeasureText(e.Graphics, state.Text, state.Font).Width;
                Style.Symbol(e.Graphics, Glyph.Dot, state.Width - w - D(19), D(11), zoom, state.ForeColor);
            };
            ports = ButtonAt(card, 20, 67, 277, 42, Glyph.None, Look.Port, ShowPorts);
            ports.Font = Style.Body;
            refresh = ButtonAt(card, 304, 67, 42, 42, Glyph.Refresh, Look.Soft, delegate { RefreshPorts(); });
            ip = Add(card, new Entry(zoom, ShowHistory), 20, 67, 326, 42);
            if (prefs.History.Length > 0) ip.Box.Text = prefs.History[0];
            ip.Box.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Enter && link == null) {
                    e.SuppressKeyPress = true;
                    connect.PerformClick();
                }
            };
            ip.Box.TextChanged += delegate { if (wireless && link == null) feedback = null; };
            connect = ButtonAt(card, 356, 67, 140, 42, Glyph.None, Look.Primary, ToggleConnection);
            hint = TextAt(card, 21, 110, 474, 34, Style.Small, Style.Muted);

            BuildDisplayCard();
            var live = Card(247 + DisplaySpace, 210);
            heading = Section(live, Glyph.Wave);
            pause = ButtonAt(live, 382, 12, 114, 34, Glyph.Pause, Look.Soft, delegate {
                frames.Paused = !frames.Paused;
                UpdateStatus();
            });
            pause.Font = Style.Body;
            rate = TextAt(live, 17, 40, 100, 48, Style.Metric, Style.Ink);
            unit = TextAt(live, 122, 54, 46, 28, Style.Unit, Style.Muted);
            unit.Text = "FPS";
            detail = TextAt(live, 166, 52, 330, 32, Style.Small, Style.Muted);
            detail.TextAlign = ContentAlignment.MiddleRight;
            chart = Add(live, new RateChart(), 20, 89, 476, 106);

            settings = Card(469 + DisplaySpace, 174);
            setup = Section(settings, Glyph.Wifi);
            var band = TextAt(settings, 365, 12, 131, 30, Style.Small, Style.Muted);
            band.TextAlign = ContentAlignment.MiddleRight;
            band.Text = "2.4 GHz";
            networkLabel = TextAt(settings, 21, 45, 227, 24, Style.Small, Style.Muted);
            passwordLabel = TextAt(settings, 265, 45, 231, 24, Style.Small, Style.Muted);
            ssid = Add(settings, new Entry(zoom, ShowNetworks), 20, 70, 232, 40);
            password = Add(settings, new Entry(zoom, null), 264, 70, 232, 40);
            password.Box.UseSystemPasswordChar = true;
            password.Box.TextChanged += delegate { validation = null; };
            ssid.Box.TextChanged += delegate {
                // A manually edited SSID has no known security setting.
                selectedSecureNetwork = false;
                password.Box.Clear();
                validation = null;
            };
            instructions = TextAt(settings, 21, 115, 319, 46, Style.Small, Style.Muted);
            save = ButtonAt(settings, 345, 119, 151, 40, Glyph.None, Look.Soft, SaveNetwork);
            foot = TextAt(this, 22, 645 + DisplaySpace, CardWidth, 32, Style.Small, Style.Muted);
            foot.TextAlign = ContentAlignment.MiddleCenter;
            ResumeLayout(false);
            Localize();
            Mode(false);

            timer.Interval = 100;
            timer.Tick += delegate {
                if (frames.Closed) { Close(); return; }
                long now = clock.ElapsedMilliseconds;
                if (now - lastUpdate >= 95) UpdateStatus();
                else UpdateRate();
            };
            timer.Start();
            FormClosed += delegate {
                timer.Stop();
                if (link != null) link.Stop();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed) {
                timer.Dispose();
                tips.Dispose();
                menu.Dispose();
                if (logo != null) logo.Dispose();
            }
            base.Dispose(disposing);
        }

        public void CloseLink() { if (link != null) link.WaitForClose(); }

        void Language(bool english)
        {
            if (english == prefs.English) return;
            savedPrefs = prefs.SetEnglish(english);
            Localize();
            UpdateStatus();
        }

        void Localize()
        {
            Text = T("PrismPaws Studio · 棱镜猫伴", "PrismPaws Studio · Display Connection");
            product.Text = "PrismPaws Studio";
            zh.SetFace(prefs.English ? Look.Segment : Look.Selected, Glyph.None);
            en.SetFace(prefs.English ? Look.Selected : Look.Segment, Glyph.None);
            ports.AccessibleName = T("HUSB 串口", "HUSB serial port");
            refresh.AccessibleName = T("刷新串口列表", "Refresh serial ports");
            ip.Caption(T("屏幕 IPv4 地址", "Display IPv4 address"),
                       T("输入屏幕 IP 或选择历史地址", "Enter or select a display IP"),
                       T("历史 IP 地址", "Recent IP addresses"));
            LocalizeDisplay();
            heading.Text = T("发送帧率", "Outgoing frame rate");
            chart.AccessibleName = T("最近 15 秒的发送帧率", "Frames sent per second over the last 15 seconds");
            setup.Text = T("通过 USB 配网", "Wi-Fi setup via USB");
            networkLabel.Text = T("网络名称", "Network name");
            passwordLabel.Text = T("密码（开放网络留空）", "Password (blank for open Wi-Fi)");
            ssid.Caption(networkLabel.Text, T("选择附近热点或输入名称", "Select or type a network"),
                         T("扫描附近的 2.4 GHz 热点", "Scan nearby 2.4 GHz networks"));
            password.Caption(T("网络密码", "Network password"), null, null);
            foreach (Control button in new Control[] { refresh, ip.Drop, ssid.Drop })
                tips.SetToolTip(button, button.AccessibleName);
            tips.SetToolTip(chart, T("电脑每秒发送的 JPEG 帧数，包含静态画面重发。",
                "JPEG frames sent per second, including repeated frames."));
        }

        void Mode(bool useWireless)
        {
            if (link != null) return;
            wireless = useWireless;
            ResetDiscovery();
            feedback = validation = null;
            SuspendLayout();
            AutoScrollPosition = Point.Empty;
            usb.SetFace(wireless ? Look.Segment : Look.Selected, Glyph.Usb);
            wifi.SetFace(wireless ? Look.Selected : Look.Segment, Glyph.Wifi);
            ports.Visible = refresh.Visible = settings.Visible = !wireless;
            ip.Visible = wireless;
            password.Box.Clear();
            foot.Top = D((wireless ? 459 : 645) + DisplaySpace);
            int height = D((wireless ? 495 : 681) + DisplaySpace);
            int maxHeight = Screen.FromControl(this).WorkingArea.Height - (Height - ClientSize.Height) - D(6);
            ClientSize = new Size(D(W) + (height > maxHeight ? SystemInformation.VerticalScrollBarWidth : 0),
                                  Math.Min(height, maxHeight));
            ResumeLayout(true);
            if (wireless) {
                ip.Box.Focus();
                ip.Box.SelectAll();
                UpdateStatus();
            } else RefreshPorts();
        }

        // A hint only: never open a port during enumeration. Fall back to the
        // picker if Windows has more than one matching USB CDC device.
        static string FindHusb(string[] names)
        {
            string match = null;
            try {
                using (var devices = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Enum\USB\VID_303A&PID_4001&MI_00")) {
                    if (devices == null) return null;
                    foreach (string instance in devices.GetSubKeyNames()) {
                        using (var key = devices.OpenSubKey(instance + @"\Device Parameters")) {
                            string name = key == null ? null : key.GetValue("PortName") as string;
                            if (Array.IndexOf(names, name) < 0) continue;
                            if (match != null && name != match) return null;
                            match = name;
                        }
                    }
                }
            } catch (Exception) { return null; }
            return match;
        }

        void RefreshPorts()
        {
            feedback = null;
            try {
                portNames = SerialPort.GetPortNames();
                Array.Sort(portNames, StringComparer.OrdinalIgnoreCase);
                if (Array.IndexOf(portNames, selectedPort) < 0) selectedPort = FindHusb(portNames);
            } catch (Exception) {
                portNames = new string[0];
                selectedPort = null;
                feedback = new Notice("无法读取串口列表，请确认驱动已安装。", "Cannot read ports. Check the USB driver.");
                warning = true;
            }
            UpdateStatus();
        }

        void ToggleConnection(object sender, EventArgs args)
        {
            if (link != null) {
                disconnecting = true;
                link.Stop();
            } else {
                IPAddress address = null;
                feedback = validation = null;
                if (wireless && !Preferences.TryAddress(ip.Box.Text, out address)) {
                    feedback = new Notice("请输入完整的 IPv4 地址，例如 192.168.1.23。",
                                          "Enter a full IPv4 address, for example 192.168.1.23.");
                    warning = true;
                    ip.Box.Focus();
                } else if (!wireless && selectedPort == null) {
                    feedback = new Notice("请先选择开发板的 HUSB 串口。", "Select the board’s HUSB port first.");
                    warning = true;
                    ports.Focus();
                } else {
                    ResetDiscovery();
                    link = new Link(frames, selectedPort, address);
                }
            }
            UpdateStatus();
        }

        void SaveNetwork(object sender, EventArgs args)
        {
            if (link == null || !link.Usb || !link.Connected || link.Saving) return;
            try {
                byte[] packet = Wire.Profile(ssid.Box.Text, password.Box.Text, selectedSecureNetwork);
                if (link.Configure(packet)) password.Box.Clear();
                else Array.Clear(packet, 0, packet.Length);
            } catch (ProfileError ex) {
                validation = ex.Detail;
                if (selectedSecureNetwork && password.Box.TextLength == 0) password.Box.Focus();
            } catch (ArgumentException) {
                validation = new Notice("请检查网络名称和密码中的字符。", "Check the characters in the network name and password.");
            }
            UpdateStatus();
        }

        void UpdateStatus()
        {
            lastUpdate = clock.ElapsedMilliseconds;
            if (link != null && link.Finished) {
                var previous = link;
                link = null;
                ResetDiscovery();
                validation = null;
                warning = !disconnecting && !previous.Saved;
                disconnecting = false;
                password.Box.Clear();
                if (previous.Saved) {
                    if (!String.IsNullOrEmpty(previous.DeviceId)) lastDevice = previous.DeviceId;
                    fastDiscoveryUntil = clock.ElapsedMilliseconds + 30000;
                    ip.Box.Clear();
                    Mode(true);
                }
                feedback = previous.Result;
            }
            bool busy = link != null;
            bool online = busy && link.Connected;
            bool saving = busy && link.Saving;
            bool retrying = busy && !online && link.RetryAttempt > 0 && !disconnecting;
            bool updatingDisplay = online && link.DisplayBusy;
            var displayError = online ? link.DisplayError : null;
            UpdateDisplay(online, saving || disconnecting || updatingDisplay);

            hint.ForeColor = retrying || (feedback != null && warning) || displayError != null ?
                Style.Warning : Style.Muted;
            if (saving) hint.Text = T("正在写入网络配置，请勿拔线。", "Saving settings. Keep the USB cable connected.");
            else if (disconnecting) hint.Text = T("正在停止发送…", "Stopping the stream…");
            else if (retrying) hint.Text = String.Format(T("网络中断，正在重新验证屏幕（{0}/{1}）…",
                "Connection lost. Verifying the display again ({0}/{1})…"), link.RetryAttempt, link.RetryLimit);
            else if (updatingDisplay) hint.Text = T("正在更新屏幕设置…", "Updating display settings…");
            else if (displayError != null) hint.Text = displayError.Text(prefs.English);
            else if (online && link.Display == null) hint.Text = T("屏幕已连接。请更新 P4 固件以使用棱镜模式。",
                "Connected. Update the P4 firmware to use prism mode.");
            else if (online) hint.Text = wireless ?
                T("已通过配对验证，正在使用 TLS 加密连接。", "Paired display connected over TLS.") :
                T("已通过 HUSB 连接，可在下方为屏幕设置 Wi-Fi。", "HUSB connected. Set up Wi-Fi below if needed.");
            else if (busy) hint.Text = T("正在验证屏幕连接…", "Verifying the display…");
            else if (feedback != null) hint.Text = feedback.Text(prefs.English);
            else if (wireless) hint.Text = T("电脑和屏幕需在同一局域网。点击箭头可查看历史 IP。",
                "Use the same local network. Open the list for recent IPs.");
            else hint.Text = portNames.Length == 0 ?
                T("未发现串口。请连接屏幕的 HUSB 口，再刷新列表。", "No ports found. Connect the HUSB cable and refresh.") :
                T("用数据线连接屏幕的 HUSB 口，选择对应的串口。", "Connect the HUSB cable and select its serial port.");

            usb.Enabled = wifi.Enabled = ports.Enabled = refresh.Enabled = ip.Enabled = !busy;
            ports.Text = selectedPort ?? T("选择 HUSB 串口", "Select HUSB port");
            connect.Enabled = !saving && !disconnecting && !updatingDisplay;
            connect.Text = disconnecting ? T("断开中…", "Stopping…") : online ? T("断开连接", "Disconnect") :
                busy ? T("取消连接", "Cancel") : T("连接屏幕", "Connect");
            connect.SetFace(busy ? Look.Soft : Look.Primary, Glyph.None);
            pause.Enabled = (online || retrying) && !saving && !disconnecting;
            pause.Text = frames.Paused ? T("继续发送", "Resume") : T("暂停发送", "Pause");
            pause.SetFace(Look.Soft, frames.Paused ? Glyph.Play : Glyph.Pause);
            save.Enabled = online && !wireless && !saving && !disconnecting && !updatingDisplay;
            save.Text = saving ? T("保存中…", "Saving…") : T("保存并重启", "Save & restart");
            ssid.Enabled = password.Enabled = !saving && !disconnecting;
            instructions.ForeColor = validation == null ? Style.Muted : Style.Warning;
            instructions.Text = validation != null ? validation.Text(prefs.English) :
                online && !saving ? T("保存后屏幕会重启，电脑将查找新 IP。", "After restart, PetLink looks for the new IP.") :
                saving ? T("正在等待屏幕确认…", "Waiting for confirmation…") :
                T("先通过 USB 连接屏幕，即可保存。", "Connect via USB to save these settings.");
            state.Text = saving ? T("正在保存", "Saving") : disconnecting ? T("断开中", "Disconnecting") :
                online ? T("已连接", "Connected") : retrying ? T("重连中", "Reconnecting") :
                busy ? T("连接中", "Connecting") : T("未连接", "Disconnected");
            state.ForeColor = online && !disconnecting ? Style.Green : retrying ? Style.Warning : Style.Muted;
            foot.ForeColor = savedPrefs ? Style.Muted : Style.Warning;
            foot.Text = savedPrefs ? T("仅发送桌宠画面，关闭窗口即停止投屏。", "Only the pet is shared. Close this window to stop streaming.") :
                T("无法写入本地偏好设置，本次变更可能无法保留。", "Couldn’t save preferences. Changes may be lost on exit.");
            UpdateRate();
        }

        void UpdateRate()
        {
            byte[] latest = frames.Latest;
            bool online = link != null && link.Connected && !disconnecting;
            bool active = online && !link.Saving && !link.TestPattern && !frames.Paused && latest != null &&
                          latest != Wire.Blank && link.LastJpegBytes > 0;
            string message = !online ? T("连接后显示实时曲线", "Connect to see live data") :
                link.Saving ? T("正在保存网络", "Saving Wi-Fi settings") :
                link.TestPattern ? T("屏幕正在显示校准图", "Displaying calibration pattern") :
                frames.Paused ? T("已暂停发送", "Stream paused") :
                latest == Wire.Blank ? T("隐私保护中", "Privacy mode") :
                T("等待桌宠画面…", "Waiting for frames…");
            chart.UpdateReading(clock.ElapsedMilliseconds, active ? link.Count : 0, active, message, prefs.English);
            string value = chart.Value;
            if (rate.Text != value) {
                rate.Text = value;
                unit.Left = rate.Left + TextRenderer.MeasureText(value, rate.Font).Width;
            }
            string info = !online && frames.Paused ? T("连接后保持暂停", "Paused on connect") :
                active ? String.Format(T("正在投屏   ·   {0:F1} KB / 帧", "Streaming   ·   {0:F1} KB / frame"),
                                       link.LastJpegBytes/1024.0) :
                T("最近 15 秒", "Last 15 seconds");
            if (detail.Text != info) detail.Text = info;
            int delay = active && WindowState != FormWindowState.Minimized && SystemInformation.IsMenuAnimationEnabled ? 33 : 100;
            if (timer.Interval != delay) timer.Interval = delay;
        }
    }
}
