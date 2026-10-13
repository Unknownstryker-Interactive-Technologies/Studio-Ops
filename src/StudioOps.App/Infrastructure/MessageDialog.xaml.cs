using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;

namespace StudioOps.App.Infrastructure;

/// <summary>
/// 검정 테마에 맞춘 확인·안내 창. Windows 기본 메시지 상자(항상 흰색)를 대신합니다.
/// 쓰는 법과 결과는 <see cref="MessageBox.Show(string, string, MessageBoxButton, MessageBoxImage, MessageBoxResult)"/>와 같습니다.
/// </summary>
public partial class MessageDialog : Window
{
    private readonly string _message;
    private readonly MessageBoxImage _image;
    private readonly MessageBoxResult _closeResult;
    private Button? _defaultButton;
    private MessageBoxResult _result;

    private MessageDialog(string message, string title, MessageBoxButton buttons, MessageBoxImage image, MessageBoxResult defaultResult)
    {
        InitializeComponent();
        WindowTheme.Apply(this);

        _message = message;
        _image = image;
        Title = string.IsNullOrWhiteSpace(title) ? "StudioOps" : title;
        MessageText.Text = message;
        ShowKind(image);

        var choices = Choices(buttons);

        // 닫기(X)·Esc는 가장 안전한 답: 취소가 있으면 취소, 없으면 아니요, 그것도 없으면 확인.
        _closeResult = choices.Any(c => c.Result == MessageBoxResult.Cancel) ? MessageBoxResult.Cancel
            : choices.Any(c => c.Result == MessageBoxResult.No) ? MessageBoxResult.No
            : choices[0].Result;
        _result = _closeResult;

        var defaultChoice = choices.Any(c => c.Result == defaultResult) ? defaultResult : choices[0].Result;
        foreach (var (result, label) in choices)
        {
            var button = new Button { Content = label, MinWidth = 88, Margin = new Thickness(0, 0, 8, 0) };
            if (result == defaultChoice)
            {
                button.IsDefault = true; // Enter
                button.Style = (Style)FindResource("Button.Primary");
                _defaultButton = button;
            }

            button.Click += (_, _) =>
            {
                _result = result;
                Close();
            };
            ButtonPanel.Children.Add(button);
        }

        Loaded += (_, _) => _defaultButton?.Focus();
        // 알림음은 창이 다 그려진 다음에(소리 장치가 늦게 응답해도 빈 창이 보이지 않게).
        ContentRendered += (_, _) => PlaySound();
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>창을 띄우고 고른 답을 돌려줍니다. 창을 만들 수 없으면 Windows 기본 메시지 상자로 대신 묻습니다.</summary>
    public static MessageBoxResult Show(
        Window? owner,
        string message,
        string title,
        MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None,
        MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        // WPF는 처음 만든 창을 '주 창'으로 정합니다. 시작 중(앱 창이 아직 없을 때) 이 창이 주 창이 되면
        // 닫는 순간 앱이 끝나므로, 만든 직후 원래대로 되돌립니다(만들다 실패한 경우도 마찬가지).
        var app = Application.Current;
        var mainBefore = app?.MainWindow;
        MessageDialog dialog;
        try
        {
            dialog = new MessageDialog(message, title, buttons, image, defaultResult);
        }
        catch (Exception ex) when (ex is XamlParseException or ResourceReferenceKeyNotFoundException or InvalidOperationException)
        {
            RestoreMainWindow(app, mainBefore);
            return owner is null
                ? MessageBox.Show(message, title, buttons, image, defaultResult)
                : MessageBox.Show(owner, message, title, buttons, image, defaultResult);
        }

        RestoreMainWindow(app, mainBefore);

        if (owner is { IsVisible: true })
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            // 앱 창이 뜨기 전(시작할 때)에는 작업 표시줄에서도 찾을 수 있게 합니다.
            dialog.ShowInTaskbar = true;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.ShowDialog();
        return dialog._result;
    }

    private static void RestoreMainWindow(Application? app, Window? mainBefore)
    {
        if (app?.MainWindow is MessageDialog)
        {
            app.MainWindow = mainBefore;
        }
    }

    private static (MessageBoxResult Result, string Label)[] Choices(MessageBoxButton buttons) => buttons switch
    {
        MessageBoxButton.OKCancel => [(MessageBoxResult.OK, L.T("확인")), (MessageBoxResult.Cancel, L.T("취소"))],
        MessageBoxButton.YesNo => [(MessageBoxResult.Yes, L.T("예")), (MessageBoxResult.No, L.T("아니요"))],
        MessageBoxButton.YesNoCancel => [(MessageBoxResult.Yes, L.T("예")), (MessageBoxResult.No, L.T("아니요")), (MessageBoxResult.Cancel, L.T("취소"))],
        _ => [(MessageBoxResult.OK, L.T("확인"))],
    };

    private void ShowKind(MessageBoxImage image)
    {
        var (mark, brushKey) = image switch
        {
            MessageBoxImage.Error => ("×", "Brush.Bad"),
            MessageBoxImage.Warning => ("!", "Brush.Warn"),
            MessageBoxImage.Information => ("i", "Brush.Info"),
            _ => ("?", "Brush.Accent"),
        };
        IconMark.Text = mark;
        IconDisc.Fill = (System.Windows.Media.Brush)FindResource(brushKey);
    }

    [DllImport("user32.dll")]
    private static extern bool MessageBeep(uint type);

    /// <summary>Windows 메시지 상자와 같은 알림음(소리 설정을 따름).</summary>
    private void PlaySound()
    {
        if (_image is MessageBoxImage.Error or MessageBoxImage.Warning or MessageBoxImage.Information or MessageBoxImage.Question)
        {
            try
            {
                MessageBeep((uint)_image); // 0x10 오류, 0x20 질문, 0x30 주의, 0x40 안내
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                // 소리를 못 내도 창은 그대로 씁니다.
            }
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            _result = _closeResult;
            Close();
            return;
        }

        // Windows 메시지 상자처럼 Ctrl+C로 내용을 복사할 수 있게 합니다(오류 문의할 때 붙여 넣기 좋게).
        if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            try
            {
                Clipboard.SetText($"{Title}\n\n{_message}");
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // 다른 프로그램이 클립보드를 잡고 있으면 복사하지 않습니다.
            }
        }
    }
}
