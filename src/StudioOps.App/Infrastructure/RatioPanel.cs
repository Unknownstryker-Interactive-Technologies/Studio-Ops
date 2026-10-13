using System.Windows;
using System.Windows.Controls;

namespace StudioOps.App.Infrastructure;

/// <summary>
/// 자식을 가로로 늘어놓되, 너비를 각 자식의 <see cref="RatioProperty"/>(0~1, 전체 너비 대비)만큼 줍니다.
/// 비율 합이 1보다 작으면 오른쪽이 비어 보입니다(예: 투입률 합이 100%에 못 미침).
/// 비율이 0보다 크면 최소 <see cref="MinSegmentWidth"/>는 보이게 합니다.
/// </summary>
public sealed class RatioPanel : Panel
{
    public const double MinSegmentWidth = 3;

    public static readonly DependencyProperty RatioProperty = DependencyProperty.RegisterAttached(
        "Ratio",
        typeof(double),
        typeof(RatioPanel),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsParentArrange | FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static double GetRatio(DependencyObject element) => (double)element.GetValue(RatioProperty);

    public static void SetRatio(DependencyObject element, double value) => element.SetValue(RatioProperty, value);

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
        var height = 0d;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(SegmentWidth(child, width), availableSize.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var x = 0d;
        foreach (UIElement child in InternalChildren)
        {
            var w = Math.Min(SegmentWidth(child, finalSize.Width), Math.Max(0, finalSize.Width - x));
            child.Arrange(new Rect(x, 0, w, finalSize.Height));
            x += w;
        }

        return finalSize;
    }

    private static double SegmentWidth(UIElement child, double total)
    {
        var ratio = GetRatio(child);
        if (double.IsNaN(ratio) || ratio <= 0 || total <= 0)
        {
            return 0;
        }

        return Math.Max(MinSegmentWidth, Math.Min(1, ratio) * total);
    }
}
