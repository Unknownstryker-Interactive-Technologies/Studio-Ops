using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.App.Infrastructure;

public sealed class WpfDialogService : IDialogService
{
    private static Window? Owner => Application.Current?.MainWindow is { IsVisible: true } w ? w : null;

    public bool Confirm(string message, string title, bool defaultNo = false) =>
        Show(message, title, MessageBoxButton.YesNo, defaultNo ? MessageBoxImage.Warning : MessageBoxImage.Question,
            defaultNo ? MessageBoxResult.No : MessageBoxResult.Yes) == MessageBoxResult.Yes;

    public void ShowInfo(string message, string title) =>
        Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public void ShowError(string message, string title) =>
        Show(message, title, MessageBoxButton.OK, MessageBoxImage.Warning);

    public string? PickSaveFile(string title, string defaultFileName, string filter, string? initialDirectory = null)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = defaultFileName,
            Filter = filter,
            AddExtension = true,
            OverwritePrompt = true,
        };
        SetInitialDirectory(dialog, initialDirectory);
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public string? PickOpenFile(string title, string filter, string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            CheckFileExists = true,
            Multiselect = false,
        };
        SetInitialDirectory(dialog, initialDirectory);
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    private static void SetInitialDirectory(FileDialog dialog, string? folder)
    {
        if (!string.IsNullOrWhiteSpace(folder) && System.IO.Directory.Exists(folder))
        {
            dialog.InitialDirectory = folder;
        }
    }

    public void OpenPath(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError($"열 수 없습니다.\n{path}\n{ex.Message}", "열기");
        }
    }

    public bool CopyToClipboard(string text)
    {
        // 다른 프로그램이 클립보드를 잡고 있으면 잠깐 실패할 수 있어 몇 번 다시 시도합니다.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                Thread.Sleep(60);
            }
        }

        ShowError("클립보드에 복사하지 못했습니다. 잠시 후 다시 시도하세요.", "복사");
        return false;
    }

    private static MessageBoxResult Show(
        string message,
        string title,
        MessageBoxButton buttons,
        MessageBoxImage image,
        MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        var owner = Owner;
        return owner is null
            ? MessageBox.Show(message, title, buttons, image, defaultResult)
            : MessageBox.Show(owner, message, title, buttons, image, defaultResult);
    }
}
