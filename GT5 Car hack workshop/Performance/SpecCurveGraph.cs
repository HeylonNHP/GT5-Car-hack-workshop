using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using GT5_Car_hack_workshop.Performance;

namespace GT5_Car_hack_workshop.Performance
{
    /// <summary>
    /// The small two-curve plot under the sheet's numbers: torque in orange read on the
    /// left scale (kgfm), BHP in green on the right, an rpm axis underneath. Drawn with
    /// this control's own Render override once per data change - about two dozen points
    /// per curve, so a charting package would be heavier than the data.
    /// </summary>
    public sealed class SpecCurveGraph : Control
    {
        private TorqueCurve? _curve;

        /// <summary>The curve to draw, or null for an empty plot.</summary>
        public TorqueCurve? Curve
        {
            get => _curve;
            set
            {
                _curve = value;
                InvalidateVisual();
            }
        }

        private static readonly IPen TorquePen = new Pen(new SolidColorBrush(Color.Parse("#F5A742")), 2);
        private static readonly IPen BhpPen = new Pen(new SolidColorBrush(Color.Parse("#4CD66A")), 2);
        private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.Parse("#2E343B")), 1, dashStyle: DashStyle.Dash);

        private static readonly IBrush PlotBrush = new SolidColorBrush(Color.Parse("#14171A"));
        private static readonly IBrush ValueBrush = new SolidColorBrush(Color.Parse("#FFDD55"));
        private static readonly IBrush AxisBrush = new SolidColorBrush(Color.Parse("#9AA3AC"));

        private static readonly Typeface Typeface = new(Typeface.Default.FontFamily, FontStyle.Normal);

        public override void Render(DrawingContext context)
        {
            var size = Bounds.Size;
            var plot = new Rect(36, 14, Math.Max(1, size.Width - 36 - 34), Math.Max(1, size.Height - 14 - 18));

            context.FillRectangle(PlotBrush, plot);

            var curve = _curve;
            if (curve is null || curve.Points.Count == 0) return;

            double rpmMax = curve.Points[^1].Rpm;
            double tqMax = Math.Max(0.01, curve.PeakTorqueKgm);
            double bhpMax = Math.Max(0.01, curve.MaxPowerPs * PerformanceConstants.BhpPerPs);

            var tq = new List<Point>(curve.Points.Count);
            var bhp = new List<Point>(curve.Points.Count);
            foreach (var p in curve.Points)
            {
                var x = plot.X + plot.Width * (p.Rpm / rpmMax);
                tq.Add(new Point(x, plot.Bottom - plot.Height * (p.TorqueKgm / tqMax)));
                bhp.Add(new Point(x, plot.Bottom - plot.Height * (p.PowerPs * PerformanceConstants.BhpPerPs / bhpMax)));
            }

            context.DrawLine(GridPen, new Point(plot.X, plot.Bottom), new Point(plot.Right, plot.Bottom));

            for (var i = 1; i < tq.Count; i++)
                context.DrawLine(TorquePen, tq[i - 1], tq[i]);
            for (var i = 1; i < bhp.Count; i++)
                context.DrawLine(BhpPen, bhp[i - 1], bhp[i]);

            // peak markers, the way the game sheets its graph: each curve's own figure at the top
            Label(context, Number(tqMax), new Point(plot.X + 2, plot.Y - 13), ValueBrush);
            Label(context, Number(bhpMax), new Point(plot.Right - 4, plot.Y - 13), ValueBrush, alignment: TextAlignment.Right);

            // rpm axis underneath
            Label(context, "0", new Point(plot.X + 1, plot.Bottom + 3), AxisBrush, 9);
            Label(context, Number(rpmMax), new Point(plot.Right - 2, plot.Bottom + 3), AxisBrush, 9, TextAlignment.Right);
            Label(context, "kgfm", new Point(2, plot.Y + plot.Height / 2), AxisBrush, 9);
            Label(context, "BHP", new Point(size.Width - 26, plot.Y + plot.Height / 2), AxisBrush, 9);
        }

        private static string Number(double value) => value >= 100
            ? Math.Round(value).ToString(CultureInfo.InvariantCulture)
            : value.ToString("0.0", CultureInfo.InvariantCulture);

        private static void Label(DrawingContext context, string text, Point where, IBrush brush,
            double size = 10, TextAlignment alignment = TextAlignment.Left)
        {
            var text1 = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface, size, brush);
            var pos = alignment == TextAlignment.Right ? new Point(where.X - text1.Width, where.Y) : where;
            context.DrawText(text1, pos);
        }
    }
}