using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace StudioOps.App.Infrastructure;

/// <summary>
/// 창 테두리(제목 표시줄)까지 검정으로 맞춥니다.
/// - 제목 표시줄을 어두운 모드로(Windows 10 2004 이상), 색은 검정으로(Windows 11).
/// - 창 크기를 바꿀 때 새로 드러나는 부분이 흰색으로 번쩍이지 않게 바탕을 검정으로 둡니다.
/// 지원하지 않는 Windows에서는 아무 일도 하지 않습니다.
/// </summary>
internal static class WindowTheme
{
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmCaptionColor = 35;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void Apply(Window window) => window.SourceInitialized += OnSourceInitialized;

    private static void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (sender is not Window window || PresentationSource.FromVisual(window) is not HwndSource source)
        {
            return;
        }

        if (source.CompositionTarget is { } target)
        {
            target.BackgroundColor = Colors.Black;
        }

        try
        {
            var on = 1;
            if (DwmSetWindowAttribute(source.Handle, DwmUseImmersiveDarkMode, ref on, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(source.Handle, DwmUseImmersiveDarkModeBefore20H1, ref on, sizeof(int));
            }

            var black = 0; // COLORREF 0x00BBGGRR
            DwmSetWindowAttribute(source.Handle, DwmCaptionColor, ref black, sizeof(int));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // 데스크톱 창 관리자가 없는 환경: 기본 제목 표시줄을 그대로 씁니다.
        }
    }
}
