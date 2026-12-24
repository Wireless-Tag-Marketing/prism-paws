using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PetLink
{
    // Use timestamps rather than assuming a particular WinForms timer cadence.
    // The transport counter advances only after a JPEG has been written.
    internal sealed class Rates
    {
        public const int Window = 15000;
        internal struct Sample
        {
            public long Time;
            public int Count;
            public float Fps;
        }

        public readonly List<Sample> Points = new List<Sample>();
        public float Current { get { return Points[Points.Count-1].Fps; } }
        public bool Ready { get { return Points.Count > 1; } }

        public bool Observe(long now, int count)
        {
            if (Points.Count > 0) {
                Sample last = Points[Points.Count - 1];
                if (now - last.Time > 2500 || count < last.Count) Points.Clear();
                else if (now - last.Time < 180) return false;
            }
            while (Points.Count > 1 && Points[1].Time < now - Window) Points.RemoveAt(0);
            float fps = 0;
            if (Points.Count > 0) {
                int i = Points.Count - 1;
                while (i > 0 && now - Points[i].Time < 1000) i--;
                Sample from = Points[i];
                fps = (count - from.Count) * 1000f / (now - from.Time);
            }
            Points.Add(new Sample { Time = now, Count = count, Fps = fps });
            return true;
        }

        public static void SelfTest()
        {
            var data = new Rates();
            for (int i = 0; i <= 100; ++i) data.Observe(200*i, 8*i);
            if (data.Current != 40 || data.Points.Count > 77) throw new InvalidOperationException();
            for (int i = 1; i <= 5; ++i) data.Observe(20000+200*i, 800);
            if (data.Current != 0) throw new InvalidOperationException();
            data.Observe(25000, 805);
            if (data.Ready) throw new InvalidOperationException();
        }
    }

    internal sealed class RateChart : Control
    {
        readonly Rates data = new Rates();
        readonly bool animate = SystemInformation.IsMenuAnimationEnabled;
        long time;
        string caption;
        bool english;
        public string Value { get { return data.Ready ? data.Current.ToString("F1") : "—"; } }

        public RateChart()
        {
            DoubleBuffered = true;
            BackColor = Color.White;
            AccessibleRole = AccessibleRole.Chart;
        }

        public void UpdateReading(long now, int count, bool active, string empty, bool en)
        {
            bool redraw = english != en || caption != empty;
            english = en;
            caption = empty;
            if (active) {
                if (data.Observe(now, count) || animate) {
                    time = now;
                    redraw = true;
                }
            } else if (data.Points.Count != 0) {
                data.Points.Clear();
                redraw = true;
            }
            if (redraw) Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            float s = g.DpiX / 96f;
            int left = (int)(28*s), right = Width - (int)(9*s);
            int top = (int)(10*s), bottom = Height - (int)(23*s);
            if (right <= left || top >= bottom) return;
            int max = 40;
            foreach (var sample in data.Points)
                if (sample.Fps > max) max = (int)Math.Ceiling(sample.Fps/20) * 20;

            using (var grid = new Pen(Style.Edge, s)) {
                for (int i = 0; i <= 2; ++i) {
                    int y = bottom - (bottom-top)*i/2;
                    grid.DashStyle = i == 0 ? DashStyle.Solid : DashStyle.Dash;
                    g.DrawLine(grid, left, y, right, y);
                    TextRenderer.DrawText(g, (max*i/2).ToString(), Style.Axis,
                        new Rectangle(0, y-top, left-(int)(8*s), top*2), Style.Muted, Style.Line | TextFormatFlags.Right);
                }
            }
            for (int i = 0; i <= 3; ++i) {
                int x = left + (right-left)*i/3;
                string label = i == 3 ? (english ? "Now" : "现在") : "−" + (15-i*5) + (english ? "s" : " 秒");
                int w = (int)(55*s);
                var alignment = i == 0 ? TextFormatFlags.Left : i == 3 ? TextFormatFlags.Right : TextFormatFlags.HorizontalCenter;
                int start = i == 0 ? x : i == 3 ? Width-w : x-w/2;
                TextRenderer.DrawText(g, label, Style.Small, new Rectangle(start, bottom+2, w, Height-bottom-2),
                                      Style.Muted, Style.Line | alignment);
            }
            if (!data.Ready) {
                string message = caption ?? "";
                int w = TextRenderer.MeasureText(g, message, Style.Small, Size, Style.Line).Width + (int)(24*s);
                var r = new Rectangle((left+right-w)/2, (top+bottom)/2-(int)(12*s), w, (int)(24*s));
                g.FillRectangle(Brushes.White, r);
                TextRenderer.DrawText(g, message, Style.Small, r, Style.Muted, Style.Line | TextFormatFlags.HorizontalCenter);
                return;
            }

            // The first point establishes a counter baseline and has no rate.
            var points = new PointF[data.Points.Count];
            for (int i = 1; i < data.Points.Count; ++i) {
                var point = data.Points[i];
                float x = right - (time-point.Time)*(right-left)/(float)Rates.Window;
                float y = bottom - (bottom-top)*point.Fps/max;
                points[i-1] = new PointF(x, y);
            }
            var tip = points[points.Length-1] = new PointF(right, points[points.Length-2].Y);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.SetClip(new Rectangle(left, 0, Width-left, Height));
            Color blue = Color.FromArgb(0, 122, 244);
            using (var area = new GraphicsPath())
            using (var fill = new LinearGradientBrush(new Point(0,top-1), new Point(0,bottom+1),
                Color.FromArgb(85, blue), Color.FromArgb(8, blue)))
            using (var stroke = new Pen(blue, 2.2f*s) { LineJoin = LineJoin.Round })
            using (var dot = new SolidBrush(blue))
            using (var halo = new SolidBrush(Color.FromArgb(38, blue))) {
                area.AddLines(points);
                area.AddLine(right, bottom, points[0].X, bottom);
                area.CloseFigure();
                g.FillPath(fill, area);
                g.DrawLines(stroke, points);
                g.FillEllipse(halo, tip.X-8*s, tip.Y-8*s, 16*s, 16*s);
                g.FillEllipse(Brushes.White, tip.X-5*s, tip.Y-5*s, 10*s, 10*s);
                g.FillEllipse(dot, tip.X-3.5f*s, tip.Y-3.5f*s, 7*s, 7*s);
            }
        }
    }
}
