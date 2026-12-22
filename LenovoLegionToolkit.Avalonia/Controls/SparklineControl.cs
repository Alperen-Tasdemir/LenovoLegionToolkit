using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace LenovoLegionToolkit.Avalonia.Controls;

public sealed class SparklineControl : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> ValuesProperty =
        AvaloniaProperty.Register<SparklineControl, IReadOnlyList<double>?>(nameof(Values));

    public static readonly StyledProperty<IBrush?> StrokeBrushProperty =
        AvaloniaProperty.Register<SparklineControl, IBrush?>(
            nameof(StrokeBrush),
            new SolidColorBrush(Color.Parse("#3B82F6")));

    public static readonly StyledProperty<IBrush?> FillBrushProperty =
        AvaloniaProperty.Register<SparklineControl, IBrush?>(
            nameof(FillBrush),
            new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Color.Parse("#553B82F6"), 0),
                    new GradientStop(Color.Parse("#003B82F6"), 1)
                ]
            });

    public static readonly StyledProperty<double> MinValueProperty =
        AvaloniaProperty.Register<SparklineControl, double>(nameof(MinValue), 25);

    public static readonly StyledProperty<double> MaxValueProperty =
        AvaloniaProperty.Register<SparklineControl, double>(nameof(MaxValue), 100);

    static SparklineControl()
    {
        AffectsRender<SparklineControl>(
            ValuesProperty,
            StrokeBrushProperty,
            FillBrushProperty,
            MinValueProperty,
            MaxValueProperty);
    }

    public IReadOnlyList<double>? Values
    {
        get => GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public IBrush? StrokeBrush
    {
        get => GetValue(StrokeBrushProperty);
        set => SetValue(StrokeBrushProperty, value);
    }

    public IBrush? FillBrush
    {
        get => GetValue(FillBrushProperty);
        set => SetValue(FillBrushProperty, value);
    }

    public double MinValue
    {
        get => GetValue(MinValueProperty);
        set => SetValue(MinValueProperty, value);
    }

    public double MaxValue
    {
        get => GetValue(MaxValueProperty);
        set => SetValue(MaxValueProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 2 || height <= 2)
            return;

        var values = Values;
        if (values is null || values.Count == 0)
        {
            var baselinePen = new Pen(new SolidColorBrush(Color.Parse("#2A303E")), 1);
            context.DrawLine(baselinePen, new Point(0, height - 2), new Point(width, height - 2));
            return;
        }

        var min = MinValue;
        var max = Math.Max(min + 1, MaxValue);
        var paddingTop = 4.0;
        var paddingBottom = 2.0;
        var usableHeight = Math.Max(4.0, height - paddingTop - paddingBottom);

        var points = new List<Point>(values.Count);
        if (values.Count == 1)
        {
            var norm = Math.Clamp((values[0] - min) / (max - min), 0, 1);
            var y = paddingTop + usableHeight * (1 - norm);
            points.Add(new Point(0, y));
            points.Add(new Point(width, y));
        }
        else
        {
            var step = width / (values.Count - 1);
            for (var i = 0; i < values.Count; i++)
            {
                var norm = Math.Clamp((values[i] - min) / (max - min), 0, 1);
                var x = i * step;
                var y = paddingTop + usableHeight * (1 - norm);
                points.Add(new Point(x, y));
            }
        }

        if (FillBrush is not null)
        {
            var areaGeometry = new StreamGeometry();
            using (var ctx = areaGeometry.Open())
            {
                ctx.BeginFigure(new Point(points[0].X, height), true);
                ctx.LineTo(points[0]);
                for (var i = 1; i < points.Count; i++)
                    ctx.LineTo(points[i]);
                ctx.LineTo(new Point(points[^1].X, height));
                ctx.EndFigure(true);
            }

            context.DrawGeometry(FillBrush, null, areaGeometry);
        }

        if (StrokeBrush is not null)
        {
            var lineGeometry = new StreamGeometry();
            using (var ctx = lineGeometry.Open())
            {
                ctx.BeginFigure(points[0], false);
                for (var i = 1; i < points.Count; i++)
                    ctx.LineTo(points[i]);
                ctx.EndFigure(false);
            }

            var pen = new Pen(StrokeBrush, 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            context.DrawGeometry(null, pen, lineGeometry);

            context.DrawEllipse(StrokeBrush, null, points[^1], 2.8, 2.8);
        }
    }
}
