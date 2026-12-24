using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PetLink
{
    internal enum Glyph { None, Usb, Wifi, Refresh, Down, Pause, Play, Wave, Dot, Prism, Adjust, Copy }
    internal enum Look { Plain, Primary, Soft, Segment, Selected, Port }

    internal static class Style
    {
        public static readonly Color Ink = Color.FromArgb(27, 29, 34);
        public static readonly Color Muted = Color.FromArgb(93, 100, 113);
        public static readonly Color Blue = Color.FromArgb(0, 102, 218);
        public static readonly Color Canvas = Color.FromArgb(244, 245, 248);
        public static readonly Color Track = Color.FromArgb(231, 233, 239);
        public static readonly Color Field = Color.FromArgb(243, 244, 247);
        public static readonly Color Edge = Color.FromArgb(226, 229, 235);
        public static readonly Color Green = Color.FromArgb(12, 125, 74);
        public static readonly Color Warning = Color.FromArgb(178, 70, 18);
        public static readonly Font Body = new Font("Microsoft YaHei UI", 10f);
        public static readonly Font Strong = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
        public static readonly Font Small = new Font("Microsoft YaHei UI", 9f);
        public static readonly Font Header = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Bold);
        public static readonly Font Title = new Font("Microsoft YaHei UI", 14.5f, FontStyle.Bold);
        public static readonly Font Metric = new Font("Segoe UI Semibold", 25f);
        public static readonly Font Unit = new Font("Segoe UI Semibold", 10.5f);
        public static readonly Font Axis = new Font("Segoe UI", 9f);
        public const TextFormatFlags Line = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;

        public static Bitmap Logo()
        {
            using (var stream = typeof(Style).Assembly.GetManifestResourceStream("PetLink.WirelessTag.png")) {
                if (stream == null) return null;
                using (var image = Image.FromStream(stream)) return new Bitmap(image);
            }
        }

        public static void Round(Graphics g, RectangleF r, float radius, Color fill, Color edge, float width)
        {
            float d = Math.Min(2 * radius, Math.Min(r.Width, r.Height));
            using (var path = new GraphicsPath()) {
                path.AddArc(r.Left, r.Top, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (width > 0) using (var p = new Pen(edge, width)) g.DrawPath(p, path);
            }
        }

        // All symbols share an 18 x 18 coordinate system.
        public static void Symbol(Graphics g, Glyph glyph, float x, float y, float scale, Color color)
        {
            if (glyph == Glyph.None) return;
            var old = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(x, y);
            g.ScaleTransform(scale, scale);
            using (var p = new Pen(color, 1.65f))
            using (var b = new SolidBrush(color)) {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                switch (glyph) {
                    case Glyph.Usb:
                        g.DrawLine(p, 9, 3, 9, 15);
                        g.FillPolygon(b, new[] { new Point(6,5), new Point(9,0), new Point(12,5) });
                        g.DrawLines(p, new[] { new Point(9,13), new Point(4,10), new Point(4,8) });
                        g.DrawLines(p, new[] { new Point(9,11), new Point(14,8), new Point(14,6) });
                        g.FillRectangle(b, 12.25f, 4.5f, 3.5f, 3.5f);
                        g.FillEllipse(b, 2, 5, 4, 4);
                        g.FillEllipse(b, 6.5f, 12.5f, 5, 5);
                        break;
                    case Glyph.Wifi:
                        for (int r = 5; r <= 13; r += 4) g.DrawArc(p, 9-r, 16-r, r*2, r*2, 229, 82);
                        g.FillEllipse(b, 7.3f, 13, 3.4f, 3.4f);
                        break;
                    case Glyph.Refresh:
                        g.DrawArc(p, 2.5f, 2.5f, 13, 13, 0, 322);
                        g.DrawLines(p, new[] { new Point(11, 6), new Point(15, 6), new Point(15, 2) });
                        break;
                    case Glyph.Down:
                        g.DrawLines(p, new[] { new Point(4,7), new Point(9,12), new Point(14,7) });
                        break;
                    case Glyph.Pause:
                        Round(g, new RectangleF(4,3,3.5f,12), 1.1f, color, color, 0);
                        Round(g, new RectangleF(10.5f,3,3.5f,12), 1.1f, color, color, 0);
                        break;
                    case Glyph.Play:
                        g.FillPolygon(b, new[] { new Point(5,2), new Point(16,9), new Point(5,16) });
                        break;
                    case Glyph.Wave:
                        int[] heights = { 2, 5, 8, 4, 1 };
                        for (int i = 0; i < 5; ++i) {
                            int h = heights[i];
                            g.DrawLine(p, 1+i*4, 9-h, 1+i*4, 9+h);
                        }
                        break;
                    case Glyph.Dot:
                        g.FillEllipse(b, 5, 5, 8, 8);
                        break;
                    case Glyph.Prism:
                        g.DrawPolygon(p, new[] { new Point(9,1), new Point(16,5), new Point(16,13),
                            new Point(9,17), new Point(2,13), new Point(2,5) });
                        g.DrawLines(p, new[] { new Point(2,5), new Point(9,9), new Point(16,5) });
                        g.DrawLine(p, 9, 9, 9, 17);
                        break;
                    case Glyph.Adjust:
                        for (int i = 0; i < 2; ++i) {
                            int row = 5 + 8*i, knob = 6 + 6*i;
                            g.DrawLine(p, 2, row, knob-2.5f, row);
                            g.DrawLine(p, knob+2.5f, row, 16, row);
                            g.DrawEllipse(p, knob-2.5f, row-2.5f, 5, 5);
                        }
                        break;
                    case Glyph.Copy:
                        g.DrawLines(p, new[] { new Point(3,12), new Point(2,12), new Point(2,2), new Point(11,2),
                            new Point(11,3) });
                        g.DrawRectangle(p, 6, 6, 9, 10);
                        break;
                }
            }
            g.Restore(old);
        }
    }

    internal class Surface : Panel
    {
        readonly int radius;
        readonly bool field;
        public Surface(int corner, Color fill, bool input)
        {
            radius = corner;
            BackColor = fill;
            field = input;
            DoubleBuffered = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float s = g.DpiX / 96f;
            g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool focus = field && ContainsFocus;
            var bounds = new RectangleF(s, s, Width-2*s-1, Height-2*s-1);
            Style.Round(g, bounds, radius*s, BackColor, focus ? Style.Blue : Style.Edge,
                        focus ? 1.8f*s : BackColor == Style.Track ? 0 : s);
        }
    }

    internal sealed class ActionButton : Button
    {
        Look look;
        Glyph icon;
        bool hover, down;

        public ActionButton(Glyph glyph, Look face)
        {
            icon = glyph;
            look = face;
            DoubleBuffered = true;
            UseMnemonic = false;
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Font = Style.Strong;
        }

        public void SetFace(Look face, Glyph glyph)
        {
            if (look == face && icon == glyph) return;
            look = face;
            icon = glyph;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = down = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; base.OnMouseDown(e); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            // The outer corners of a segmented switch and a focused entry
            // extend behind their child buttons. Preserve that background.
            if (look == Look.Segment || look == Look.Selected || look == Look.Plain) {
                var previous = g.Save();
                g.TranslateTransform(-Left, -Top);
                using (var background = new PaintEventArgs(g, Bounds)) InvokePaintBackground(Parent, background);
                g.Restore(previous);
            } else g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = g.DpiX / 96f;
            bool segment = look == Look.Segment || look == Look.Selected;
            bool focus = Focused && ShowFocusCues;
            Color fill = Parent.BackColor, ink = Style.Blue;
            switch (look) {
                case Look.Primary: fill = Style.Blue; ink = Color.White; break;
                case Look.Soft: fill = Color.FromArgb(232, 242, 255); break;
                case Look.Selected: fill = Color.White; ink = Style.Ink; break;
                case Look.Segment: ink = Style.Muted; break;
                case Look.Port: fill = Style.Field; ink = Style.Ink; break;
            }
            if (!Enabled && !segment && look != Look.Port) {
                fill = look == Look.Plain ? Parent.BackColor : Style.Field;
                ink = Color.FromArgb(140, 146, 156);
            } else if (hover && Enabled) {
                fill = ControlPaint.Dark(fill, down ? .17f : .07f);
            }
            float border = focus ? 1.7f * s : look == Look.Port ? s : 0;
            var bounds = new RectangleF(s, s, Width-2*s-1, Height-2*s-1);
            if (look == Look.Selected)
                Style.Round(g, new RectangleF(s, s*2, bounds.Width, bounds.Height),
                    s*8, Color.FromArgb(45, 50, 55, 75), Color.Empty, 0);
            if ((!segment && look != Look.Plain) || fill != Parent.BackColor || focus)
                Style.Round(g, bounds, (segment ? 8 : 10)*s, fill, focus ? Style.Blue : Style.Edge, border);
            int w = Text.Length == 0 ? 0 : TextRenderer.MeasureText(g, Text, Font,
                new Size(Width, Height), Style.Line).Width;
            int iconWidth = icon == Glyph.None ? 0 : (int)Math.Round((w == 0 ? 18 : 24)*s);
            int x = (Width - w - iconWidth)/2;
            if (look == Look.Port) {
                x = (int)(14*s);
                w = Width - (int)(52*s);
                Style.Symbol(g, Glyph.Down, Width - 29*s, Height/2f - 9*s, s, Style.Muted);
            } else {
                Style.Symbol(g, icon, x, Height/2f - 9*s, s, ink);
                x += iconWidth;
            }
            if (w != 0) TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, w+2, Height), ink, Style.Line);
        }
    }

    internal sealed class Entry : Surface
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr param, string value);
        public readonly TextBox Box;
        public readonly ActionButton Drop;

        public Entry(float zoom, EventHandler expand) : base(10, Style.Field, true)
        {
            Box = new TextBox { BorderStyle = BorderStyle.None, BackColor = BackColor,
                                ForeColor = Style.Ink, Font = Style.Body, AutoSize = true };
            Controls.Add(Box);
            Box.GotFocus += delegate { Invalidate(); };
            Box.LostFocus += delegate { Invalidate(); };
            Click += delegate { Box.Focus(); };
            if (expand != null) {
                Drop = new ActionButton(Glyph.Down, Look.Plain);
                Drop.Click += expand;
                Controls.Add(Drop);
                Box.KeyDown += delegate(object sender, KeyEventArgs e) {
                    if (e.KeyCode == Keys.Down || e.KeyCode == Keys.F4) {
                        e.SuppressKeyPress = true;
                        Drop.PerformClick();
                    }
                };
            }
            SizeChanged += delegate {
                int space = (int)Math.Round(13 * zoom);
                if (Drop != null) Drop.SetBounds(Width-Height, 3, Height-3, Height-6);
                Box.SetBounds(space, (Height-Box.PreferredHeight)/2,
                              Width-space-(Drop == null ? space : Height), Box.PreferredHeight);
            };
        }

        public void Caption(string label, string placeholder, string menu)
        {
            Box.AccessibleName = label;
            if (Drop != null) Drop.AccessibleName = menu;
            if (placeholder != null) SendMessage(Box.Handle, 0x1501 /* EM_SETCUEBANNER */, new IntPtr(1), placeholder);
        }
    }
}
