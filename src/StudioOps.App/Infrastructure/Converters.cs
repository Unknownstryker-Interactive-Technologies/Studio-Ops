using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace StudioOps.App.Infrastructure;

/// <summary>true → Visible, false → Collapsed. ConverterParameter=Invert면 반대로.</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var flag = value is true;
        if (string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase))
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>문자열이 비어 있지 않으면 Visible(오류·경고 문구용).</summary>
public sealed class TextToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.IsNullOrWhiteSpace(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>0~1 비율 × ConverterParameter(최대 높이) → 막대 높이. 0보다 크면 최소 2px.</summary>
public sealed class RatioToHeightConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var ratio = value is double d ? d : 0d;
        var max = double.TryParse(parameter as string, NumberStyles.Float, CultureInfo.InvariantCulture, out var m) ? m : 100d;
        if (ratio <= 0 || double.IsNaN(ratio))
        {
            return 0d;
        }

        return Math.Max(2d, Math.Min(1d, ratio) * max);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>프로젝트 색 번호(0~4) → 붓. Theme.xaml의 Brush.Shade0~4를 씁니다(회사 공통 색은 화면에서 따로 덮어씀).</summary>
public sealed class ShadeToBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var index = value is int i ? ((i % 5) + 5) % 5 : 0;
        return Application.Current?.TryFindResource($"Brush.Shade{index}") ?? DependencyProperty.UnsetValue;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
