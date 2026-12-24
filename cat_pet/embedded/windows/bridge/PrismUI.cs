using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PetLink
{
    internal sealed partial class MainForm
    {
        const int DisplaySpace = 116;
        Label displayTitle, dimensions, addressLabel;
        ActionButton standard, prism, calibrate, addressButton, copyIp;
        Task<string> discovery;
        string lastDevice, foundAddress, shownAddress, rememberedAddress;
        long nextDiscovery, fastDiscoveryUntil, copyUntil;
        bool copied;

        void BuildDisplayCard()
        {
            var card = Card(247, DisplaySpace - 12);
            displayTitle = Section(card, Glyph.Prism);
            displayTitle.Width = D(182);
            addressLabel = TextAt(card, 204, 11, 114, 32, Style.Small, Style.Muted);
            addressLabel.TextAlign = ContentAlignment.MiddleRight;
            addressButton = ButtonAt(card, 318, 11, 145, 32, Glyph.None, Look.Plain, UseAddress);
            addressButton.Font = Style.Body;
            copyIp = ButtonAt(card, 464, 11, 32, 32, Glyph.Copy, Look.Plain, CopyAddress);

            var modes = Add(card, new Surface(11, Style.Track, false), 20, 49, 230, 40);
            standard = ButtonAt(modes, 2, 2, 113, 36, Glyph.None, Look.Segment, delegate { SelectMode(false); });
            prism = ButtonAt(modes, 115, 2, 113, 36, Glyph.None, Look.Segment, delegate { SelectMode(true); });
            dimensions = TextAt(card, 251, 49, 128, 40, Style.Small, Style.Muted);
            dimensions.TextAlign = ContentAlignment.MiddleCenter;
            calibrate = ButtonAt(card, 382, 49, 114, 40, Glyph.Adjust, Look.Soft, Calibrate);
        }

        void LocalizeDisplay()
        {
            displayTitle.Text = T("显示模式", "Display mode");
            standard.Text = T("普通模式", "Standard");
            prism.Text = T("棱镜模式", "Prism");
            calibrate.Text = T("校准", "Calibrate");
            tips.SetToolTip(standard, T("全屏显示，保留状态栏。", "Full screen with status bar."));
            tips.SetToolTip(prism, T("纯黑背景，仅显示猫和键鼠。模式保存在屏幕上，离线时也生效。",
                "Pet and controls on black. Saved on the display, including for offline use."));
            tips.SetToolTip(calibrate, T("临时显示校准图，调整棱镜画面。", "Preview a test pattern and align the prism image."));
            copyIp.AccessibleName = T("复制屏幕 IP", "Copy display IP");
            tips.SetToolTip(copyIp, copyIp.AccessibleName);
        }

        void ResetDiscovery()
        {
            // Discard the result of any outstanding lookup when changing connections.
            discovery = null;
            nextDiscovery = copyUntil = 0;
            foundAddress = rememberedAddress = null;
        }

        void DiscoverAddress(long now)
        {
            if (discovery != null && discovery.IsCompleted) {
                foundAddress = discovery.Result;
                discovery = null;
                nextDiscovery = now + (now < fastDiscoveryUntil && String.IsNullOrEmpty(foundAddress) ? 1000 : 8000);
            }
            if (discovery == null && now >= nextDiscovery) {
                var id = lastDevice;
                discovery = Task.Run(() => Discovery.Find(id, 1100));
            }
        }

        void UpdateDisplay(bool online, bool busy)
        {
            var saved = online ? link.Display : null;
            standard.Enabled = prism.Enabled = calibrate.Enabled = saved != null && !busy;
            standard.SetFace(saved != null && !saved.Prism ? Look.Selected : Look.Segment, Glyph.None);
            prism.SetFace(saved != null && saved.Prism ? Look.Selected : Look.Segment, Glyph.None);
            dimensions.Text = saved == null ? T("40 mm 棱镜", "40 mm prism") :
                saved.Prism ? "40 mm  ·  " + saved.Size + " px" : "480 × 640 px";

            long now = clock.ElapsedMilliseconds;
            bool discover = wireless && link == null;
            if (discover) DiscoverAddress(now);
            string address = online ? link.ScreenIp : discover ? foundAddress : null;
            bool available = !String.IsNullOrEmpty(address);
            if (online) {
                if (!String.IsNullOrEmpty(link.DeviceId)) lastDevice = link.DeviceId;
                // Discovery is a suggestion. Only an authenticated Wi-Fi link can update history.
                if (!link.Usb && available && rememberedAddress != address) {
                    rememberedAddress = address;
                    ip.Box.Text = address;
                    string[] history = prefs.History;
                    if (history.Length == 0 || history[0] != address) savedPrefs = prefs.Remember(address);
                }
            }
            if (shownAddress != address) copyUntil = 0;
            shownAddress = address;
            addressLabel.Text = now < copyUntil ? (copied ? T("已复制", "Copied") : T("复制失败", "Copy failed")) :
                discover && available ? T("点击填入", "Click to fill") : T("屏幕 IP", "Display IP");
            addressLabel.ForeColor = now < copyUntil ? (copied ? Style.Green : Style.Warning) : Style.Muted;
            copyIp.Enabled = addressButton.Enabled = available;
            addressButton.Text = available ? address :
                discover ? (discovery != null ? T("正在查找…", "Searching…") : T("未发现", "Not found")) :
                online ? T("暂无地址", "Unavailable") : "—";
            addressButton.AccessibleName = !available ? addressButton.Text :
                (discover ? T("填入地址 ", "Use address ") : T("复制屏幕 IP ", "Copy display IP ")) + address;
        }

        void UseAddress(object sender, EventArgs e)
        {
            if (String.IsNullOrEmpty(shownAddress)) return;
            if (link != null) { CopyAddress(sender, e); return; }
            if (!wireless) return;
            ip.Box.Text = shownAddress;
            ip.Box.Focus();
            ip.Box.SelectAll();
        }

        void CopyAddress(object sender, EventArgs e)
        {
            if (String.IsNullOrEmpty(shownAddress)) return;
            try { Clipboard.SetText(shownAddress); copied = true; }
            catch (ExternalException) { copied = false; }
            copyUntil = clock.ElapsedMilliseconds + 1500;
            UpdateStatus();
        }

        void SelectMode(bool enable)
        {
            var saved = link != null && link.Connected ? link.Display : null;
            if (saved == null || saved.Prism == enable || link.DisplayBusy || link.Saving) return;
            var next = saved.Copy();
            next.Prism = enable;
            next.Test = false;
            link.SaveDisplay(next);
            UpdateStatus();
        }

        void Calibrate(object sender, EventArgs e)
        {
            var saved = link != null && link.Connected ? link.Display : null;
            if (saved == null || link.DisplayBusy || link.Saving) return;
            using (var dialog = new Calibration(this, link, saved.Copy())) dialog.ShowDialog(this);
            if (!IsDisposed && !Disposing) UpdateStatus();
        }

        sealed class Calibration : Form
        {
            readonly MainForm host;
            readonly Link session;
            readonly Timer timer = new Timer { Interval = 75 };
            readonly Panel controls;
            readonly PanelView panel;
            readonly Label status;
            readonly TrackBar size, dx, dy;
            readonly Label sizeText, dxText, dyText;
            readonly ActionButton[] angles = new ActionButton[4];
            readonly CheckBox test, flipX, flipY;
            readonly ActionButton restore, apply, cancel;
            DisplayMode draft;
            bool updating, dirty, waiting, committing, closing;

            public Calibration(MainForm owner, Link connection, DisplayMode initial)
            {
                host = owner;
                session = connection;
                Text = host.T("棱镜校准", "Prism calibration");
                Font = Style.Body;
                BackColor = Style.Canvas;
                ForeColor = Style.Ink;
                StartPosition = FormStartPosition.CenterParent;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                ShowIcon = MaximizeBox = MinimizeBox = ShowInTaskbar = false;
                AutoScaleMode = AutoScaleMode.None;
                AutoScroll = DoubleBuffered = true;
                SuspendLayout();
                ClientSize = new Size(host.D(W), host.D(522));
                var title = host.TextAt(this, 24, 14, 510, 34, Style.Title, Style.Ink);
                title.Text = host.T("校准 40 mm 棱镜", "Calibrate the 40 mm prism");
                host.TextAt(this, 25, 47, 510, 28, Style.Body, Style.Muted).Text =
                    host.T("从屏幕下短边看向棱镜。调整画面，直到箭头向上、L 在左侧。",
                           "View from the bottom edge. Aim the arrow up with L on the left.");

                controls = host.Add(this, new Surface(18, Color.White, false), 22, 84, CardWidth, 344);
                panel = host.Add(controls, new PanelView(), 21, 21, 186, 248);
                panel.AccessibleName = host.T("棱镜位置与朝向示意图", "Prism position and orientation");
                var caption = host.TextAt(controls, 16, 271, 196, 25, Style.Small, Style.Muted);
                caption.Text = host.T("屏幕俯视示意图", "Panel diagram from above");
                caption.TextAlign = ContentAlignment.MiddleCenter;
                test = Toggle(29, 300, 180, host.T("屏幕显示校准图", "Show test pattern"));

                size = Slider(14, host.T("画面边长", "Image size"), 40, 60, out sizeText);
                dx = Slider(77, host.T("水平偏移", "Horizontal offset"), -80, 80, out dxText);
                dy = Slider(140, host.T("垂直偏移", "Vertical offset"), -120, 120, out dyText);
                host.TextAt(controls, 232, 205, 264, 25, Style.Body, Style.Ink).Text =
                    host.T("顺时针旋转", "Rotate clockwise");
                var row = host.Add(controls, new Surface(10, Style.Track, false), 232, 237, 264, 38);
                for (int i = 0; i < angles.Length; ++i) {
                    int angle = i;
                    angles[i] = host.ButtonAt(row, 2 + i * 65, 2, 65, 34, Glyph.None, Look.Segment,
                        delegate { draft.Rotation = angle; Changed(); });
                    angles[i].Text = (i * 90) + "°";
                    angles[i].Font = Style.Body;
                }
                flipX = Toggle(232, 300, 138, host.T("水平镜像", "Flip horizontal"));
                flipY = Toggle(371, 300, 130, host.T("垂直镜像", "Flip vertical"));

                status = host.TextAt(this, 23, 429, 514, 34, Style.Small, Style.Muted);
                restore = host.ButtonAt(this, 22, 462, 132, 40, Glyph.None, Look.Plain, delegate {
                    SetDraft(new DisplayMode(), test.Checked);
                });
                restore.Text = host.T("恢复默认", "Reset defaults");
                cancel = host.ButtonAt(this, 249, 462, 110, 40, Glyph.None, Look.Soft, delegate { Finish(false); });
                cancel.Text = host.T("取消", "Cancel");
                apply = host.ButtonAt(this, 369, 462, 169, 40, Glyph.None, Look.Primary, delegate { Finish(true); });
                apply.Text = host.T("保存并启用", "Save and apply");
                timer.Tick += delegate { Poll(); };
                Shown += delegate { Poll(); if (!closing) timer.Start(); };
                SetDraft(initial, true);
                int maxHeight = Screen.FromControl(host).WorkingArea.Height - (Height - ClientSize.Height) - host.D(6);
                if (ClientSize.Height > maxHeight)
                    ClientSize = new Size(host.D(W) + SystemInformation.VerticalScrollBarWidth, maxHeight);
                ResumeLayout(true);
            }

            TrackBar Slider(int y, string name, int min, int max, out Label value)
            {
                host.TextAt(controls, 232, y, 174, 26, Style.Body, Style.Ink).Text = name;
                value = host.TextAt(controls, 407, y, 87, 26, Style.Strong, Style.Blue);
                value.TextAlign = ContentAlignment.MiddleRight;
                var bar = host.Add(controls, new TrackBar {
                    AutoSize = false, Minimum = min, Maximum = max, SmallChange = 1, LargeChange = max > 60 ? 8 : 2,
                    TickStyle = TickStyle.None, BackColor = Color.White, AccessibleName = name
                }, 224, y + 26, 278, 30);
                bar.ValueChanged += delegate { Changed(); };
                return bar;
            }

            CheckBox Toggle(int x, int y, int width, string text)
            {
                var check = host.Add(controls, new CheckBox { AutoSize = false, Text = text,
                    BackColor = Color.White, UseVisualStyleBackColor = true }, x, y, width, 27);
                check.CheckedChanged += delegate { Changed(); };
                return check;
            }

            void SetDraft(DisplayMode settings, bool pattern)
            {
                updating = true;
                draft = settings;
                draft.Prism = true;
                size.Value = draft.Size / 8;
                SetLimits();
                dx.Value = draft.Dx;
                dy.Value = draft.Dy;
                flipX.Checked = draft.MirrorX;
                flipY.Checked = draft.MirrorY;
                test.Checked = pattern;
                updating = false;
                Changed();
            }

            // TrackBar clamps the current value when its range shrinks.
            void SetLimits()
            {
                dx.Maximum = (480 - draft.Size) / 2;
                dx.Minimum = -dx.Maximum;
                dx.Enabled = dx.Maximum > 0;
                dy.Maximum = Math.Min(120, (640 - draft.Size) / 2);
                dy.Minimum = -dy.Maximum;
            }

            void Changed()
            {
                if (updating || waiting) return;
                updating = true;
                draft.Size = size.Value * 8;
                SetLimits();
                draft.Dx = dx.Value;
                draft.Dy = dy.Value;
                draft.MirrorX = flipX.Checked;
                draft.MirrorY = flipY.Checked;
                draft.Test = test.Checked;
                sizeText.Text = draft.Size + " px";
                dxText.Text = draft.Dx.ToString("+0;-0;0") + " px";
                dyText.Text = draft.Dy.ToString("+0;-0;0") + " px";
                size.AccessibleDescription = sizeText.Text;
                dx.AccessibleDescription = dxText.Text;
                dy.AccessibleDescription = dyText.Text;
                for (int i = 0; i < angles.Length; ++i)
                    angles[i].SetFace(i == draft.Rotation ? Look.Selected : Look.Segment, Glyph.None);
                panel.SetImage(draft);
                dirty = true;
                updating = false;
            }

            void Poll()
            {
                if (closing) return;
                if (session != host.link || !session.Connected || host.frames.Closed) {
                    Dismiss();
                    return;
                }
                if (waiting) {
                    if (session.DisplayBusy) return;
                    if (!committing || session.DisplayError == null) { Dismiss(); return; }
                    waiting = false;
                    controls.Enabled = restore.Enabled = cancel.Enabled = apply.Enabled = true;
                }
                // Coalesce slider moves without suppressing a final position.
                if (dirty) dirty = !session.PreviewDisplay(draft.Copy());
                var error = session.DisplayError;
                status.ForeColor = error != null ? Style.Warning : Style.Muted;
                status.Text = error != null ? error.Text(host.prefs.English) :
                    host.frames.Paused && !draft.Test ?
                    host.T("投屏已暂停。勾选「屏幕显示校准图」可继续校准。", "Stream paused. Select Show test pattern to continue aligning.") :
                    host.T("实时预览中。保存后，USB、Wi-Fi 和离线桌宠均使用此设置。",
                           "Live preview. Save for USB, Wi-Fi and offline use.");
            }

            void Finish(bool save)
            {
                if (waiting || closing) return;
                var next = draft.Copy();
                next.Test = false;
                if (!(save ? session.SaveDisplay(next) : session.CancelPreview())) return;
                waiting = true;
                dirty = false;
                committing = save;
                controls.Enabled = restore.Enabled = cancel.Enabled = apply.Enabled = false;
                status.ForeColor = Style.Muted;
                status.Text = committing ? host.T("正在保存至屏幕…", "Saving to the display…") :
                    host.T("正在还原屏幕设置…", "Restoring display settings…");
            }

            void Dismiss()
            {
                closing = true;
                timer.Stop();
                Close();
            }

            protected override bool ProcessDialogKey(Keys key)
            {
                if (key != Keys.Escape) return base.ProcessDialogKey(key);
                Finish(false);
                return true;
            }

            protected override void OnFormClosing(FormClosingEventArgs e)
            {
                base.OnFormClosing(e);
                if (!closing && e.CloseReason == CloseReason.UserClosing) {
                    e.Cancel = true;
                    Finish(false);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) timer.Dispose();
                base.Dispose(disposing);
            }
        }

        // A top-down diagram of the physical LCD. Rotate in image space before
        // applying the two panel-axis reflections and the pixel offsets.
        sealed class PanelView : Control
        {
            DisplayMode image;

            public PanelView()
            {
                DoubleBuffered = true;
                BackColor = Color.Black;
            }

            public void SetImage(DisplayMode value)
            {
                image = value.Copy();
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (image == null) return;
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(Width / 480f, Height / 640f);
                g.TranslateTransform(240 + image.Dx, 320 + image.Dy);
                g.ScaleTransform(image.MirrorX ? -1 : 1, image.MirrorY ? -1 : 1);
                g.RotateTransform(90 * image.Rotation);
                int half = image.Size / 2, radius = image.Size / 5;
                int top = 12 - half;
                using (var white = new Pen(Color.White, 3))
                using (var aqua = new SolidBrush(Color.FromArgb(66, 251, 255)))
                using (var circle = new Pen(aqua, 3)) {
                    g.DrawRectangle(white, 2 - half, 2 - half, image.Size - 4, image.Size - 4);
                    g.DrawLine(white, -32, 0, 32, 0);
                    g.DrawLine(white, 0, -32, 0, 32);
                    g.DrawEllipse(circle, -radius, -radius, radius * 2, radius * 2);
                    g.FillPolygon(aqua, new[] { new Point(0, top), new Point(20, top + 20), new Point(-20, top + 20) });
                    g.FillRectangle(aqua, -3, top + 18, 6, 16);
                    Marker(g, "UP", 0, 65 - half, Brushes.White);
                    Marker(g, "L", -3 * half / 4, 0, aqua);
                    Marker(g, "R", 3 * half / 4, 0, Brushes.Orange);
                    Marker(g, image.Size + " PX", 0, half - 42, Brushes.White);
                }
            }

            static void Marker(Graphics g, string text, int x, int y, Brush brush)
            {
                using (var path = new GraphicsPath()) {
                    path.AddString(text, Style.Strong.FontFamily, (int)FontStyle.Bold, 36, Point.Empty, StringFormat.GenericTypographic);
                    RectangleF bounds = path.GetBounds();
                    var state = g.Save();
                    g.TranslateTransform(x - bounds.Left - bounds.Width / 2, y - bounds.Top - bounds.Height / 2);
                    g.FillPath(brush, path);
                    g.Restore(state);
                }
            }
        }
    }
}
