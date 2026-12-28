using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    // Check the actual geometry, independently of antialiasing and the machine's DPI.
    private static void ChartGaps(Action<bool, string, string> check)
    {
        static IEnumerable<GeometryDrawing> Shapes(Drawing drawing)
        {
            if (drawing is GeometryDrawing geometry) yield return geometry;
            if (drawing is DrawingGroup group)
                foreach (var child in group.Children)
                    foreach (var shape in Shapes(child)) yield return shape;
        }

        static GeometryDrawing[] Draw(Control chart, int width = 224, int height = 120)
        {
            chart.Measure(new Size(width, height));
            chart.Arrange(new Rect(0, 0, width, height));
            var group = new DrawingGroup();
            using (var context = group.Open()) chart.Render(context);
            return Shapes(group).ToArray();
        }

        static TelemetryFrame Sample(int second, double? rpm) =>
            new(DateTimeOffset.UnixEpoch.AddSeconds(second), ObdMode01.Pids.Select(pid =>
                pid.Key == "rpm" && rpm.HasValue
                    ? new Measurement(pid.Key, pid.Label, pid.Unit, rpm, "external-unverified")
                    : new Measurement(pid.Key, pid.Label, pid.Unit, null, "external-missing")).ToArray());

        static MeasurementPlot Plot(TelemetryFrame[] frames, double? reference = null)
        {
            var recording = new TelemetryRecording("autodiag.telemetry.v1", ExternalMeasurements.Source, "fixture", frames);
            var review = MeasurementWorkbench.Review(recording, new(0, frames.Length - 1, 0, frames.Length - 1,
                ["rpm"], reference));
            return new MeasurementPlot { Data = new(frames, review, review.Tracks.Single()) };
        }

        var gap = new[] { Sample(0, 800), Sample(1, null), Sample(2, 800) };
        var plot = Plot(gap);
        var drawing = Draw(plot);
        var diagonals = drawing.Where(d => d.Pen != null && d.Geometry!.Bounds.Width > 0 && d.Geometry.Bounds.Height > 0).ToArray();
        check(drawing.Count(d => d.Brush != null) == 2 && diagonals.Length == 2 &&
            diagonals.All(d => d.Geometry!.Bounds.Center.X == 112) &&
            diagonals.Count(d => d.Geometry!.StrokeContains(d.Pen!, new Point(111, 105))) == 1 &&
            diagonals.Count(d => d.Geometry!.StrokeContains(d.Pen!, new Point(111, 107))) == 1,
            "plot-missing-value-cross-between-samples", "");
        var tied = Draw(Plot([Sample(0, 800), Sample(0, 800), Sample(0, 800)]));
        check(tied.Where(d => d.Brush != null).Select(e => e.Geometry!.Bounds.Center.X).SequenceEqual([12d, 112d, 212d]),
            "plot-equal-times-keep-frame-order", "");
        var empty = Draw(Plot([Sample(0, null)]));
        var referenceOnly = Draw(Plot([Sample(0, null)], 800));
        check(!empty.Any(d => d.Brush != null) && !referenceOnly.Any(d => d.Brush != null) &&
            referenceOnly.Count(d => d.Pen != null) == empty.Count(d => d.Pen != null) + 1,
            "plot-reference-never-invents-a-sample", "");
        check(Draw(new MeasurementPlot()).Length == 0 && Draw(plot, 39).Length == 0 && Draw(plot, height: 39).Length == 0,
            "plot-unbound-and-too-small", "");

        var chart = new TelemetryChart { Metric = "rpm" };
        var grid = Draw(chart).Length;
        chart.Frames = [];
        var noRows = Draw(chart);
        chart.Frames = [Sample(0, null)];
        check(grid > 0 && noRows.Length == grid && Draw(chart).Length == grid, "chart-no-data-only-grid", "");
        foreach (var (name, middle) in new[] {
            ("missing", gap[1]), ("absent", new TelemetryFrame(gap[1].CapturedAt, [])),
            ("nonfinite", Sample(1, double.NaN)) })
        {
            chart.Frames = [gap[0], middle, gap[2]];
            var split = Draw(chart);
            check(split.Length == grid + 2 && split.Count(d => d.Brush != null) == 2,
                "chart-breaks-at-" + name, "");
        }
        chart.Frames = [gap[0], Sample(1, 800), gap[2]];
        var plateau = Draw(chart);
        check(plateau.Count(d => d.Brush != null) == 1 &&
            plateau.Count(d => d.Pen != null) == grid + 2, "chart-flat-series-keeps-adjacent-segments", "");
        // Increasing RPM must go up on screen. An intermediate reading after one second
        // belongs one third of the way along this three-second trace.
        chart.Frames = [gap[0], Sample(1, 900), Sample(3, 1000)];
        var slopes = Draw(chart).Where(d => d.Pen != null && d.Geometry!.Bounds.Height > 0).ToArray();
        check(slopes.Length == 2 &&
            slopes[0].Geometry!.StrokeContains(slopes[0].Pen!, new Point(12 + 100d / 3, 84)) &&
            slopes[1].Geometry!.StrokeContains(slopes[1].Pen!, new Point(12 + 400d / 3, 36)),
            "chart-rises-with-rpm-and-preserves-time-spacing", "");
        check(Draw(chart, 24).Length == 0 && Draw(chart, height: 24).Length == 0, "chart-too-small", "");
    }
}
