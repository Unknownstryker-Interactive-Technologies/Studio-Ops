using System.IO;
using System.Windows;
using System.Windows.Threading;
using StudioOps.App.Infrastructure;
using StudioOps.ViewModels;

namespace StudioOps.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        WindowTheme.Apply(this);
        FitToWorkArea();

        // 다른 창에서 돌아올 때마다, 공유 폴더 등에서 파일이 바뀌었는지 확인합니다(창이 다 그려진 뒤에).
        Activated += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => ViewModel?.CheckExternalChanges());

        // 파일을 창에 끌어다 놓으면 엽니다. 입력 칸이 파일을 받지 않도록 창에서 먼저 처리합니다.
        PreviewDragOver += OnPreviewDragOver;
        PreviewDrop += OnPreviewDrop;

        // 저장하지 못한 변경이 있으면 닫기 전에 묻습니다.
        Closing += (_, e) => e.Cancel = ViewModel is { } vm && !vm.ConfirmExit();

        // 언어를 바꾸면 날짜 형식을 맞추고 화면 상태를 새 언어로 다시 만듭니다(같은 화면 유지).
        L.LanguageChanged += OnLanguageChanged;
        Closed += (_, _) => L.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            LanguageCulture.Apply(L.Current);
            if (ViewModel is { } vm)
            {
                DataContext = vm.Recreate();
            }
        });

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private static string? DroppedFile(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files
            ? files[0]
            : null;

    private void OnPreviewDragOver(object sender, DragEventArgs e)
    {
        if (DroppedFile(e) is null)
        {
            return;
        }

        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnPreviewDrop(object sender, DragEventArgs e)
    {
        if (DroppedFile(e) is not { } path)
        {
            return;
        }

        e.Handled = true;
        if (File.Exists(path))
        {
            // 끌어다 놓기가 끝난 뒤에 대화상자를 띄우도록 잠깐 미룹니다.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () => ViewModel?.OpenDroppedFile(path));
        }
    }

    /// <summary>
    /// 노트북처럼 화면(작업 영역)이 기본 창 크기보다 작으면 최대화해서 시작합니다
    /// (예: 1920×1080 화면을 150%로 확대하면 실제로 쓸 수 있는 크기는 약 1280×690).
    /// </summary>
    private void FitToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        if (area.Width >= Width + 20 && area.Height >= Height + 20)
        {
            return;
        }

        Width = Math.Max(MinWidth, Math.Min(Width, area.Width - 40));
        Height = Math.Max(MinHeight, Math.Min(Height, area.Height - 40));
        WindowState = WindowState.Maximized;
    }
}
