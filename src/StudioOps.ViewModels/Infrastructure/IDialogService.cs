namespace StudioOps.ViewModels.Infrastructure;

/// <summary>대화상자·파일 선택·탐색기 열기. WPF 구현은 App 프로젝트에 있습니다.</summary>
public interface IDialogService
{
    /// <param name="defaultNo">true면 Enter를 눌렀을 때 [아니요]가 선택됩니다(되돌릴 수 없는 일을 물을 때).</param>
    bool Confirm(string message, string title, bool defaultNo = false);

    void ShowInfo(string message, string title);

    void ShowError(string message, string title);

    /// <param name="filter">형식: "CSV 파일 (*.csv)|*.csv"</param>
    /// <param name="initialDirectory">처음 보여 줄 폴더(없으면 운영체제 기본).</param>
    string? PickSaveFile(string title, string defaultFileName, string filter, string? initialDirectory = null);

    string? PickOpenFile(string title, string filter, string? initialDirectory = null);

    /// <summary>폴더나 파일을 운영체제 기본 프로그램으로 엽니다.</summary>
    void OpenPath(string path);

    /// <summary>클립보드에 글자를 복사합니다. 실패하면 false.</summary>
    bool CopyToClipboard(string text);
}
