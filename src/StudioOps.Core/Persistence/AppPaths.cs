namespace StudioOps.Core.Persistence;

/// <summary>
/// 앱이 쓰는 위치. 데이터 파일은 사용자가 고른 곳(기본: 문서\StudioOps)에 두고,
/// 이 PC에서만 쓰는 것(최근 파일 목록, 백업, 오류 기록, 예시 파일)은 AppDataRoot에 둡니다.
/// </summary>
public sealed class AppPaths
{
    public AppPaths(string appDataRoot, string documentsFolder)
    {
        AppDataRoot = Path.GetFullPath(appDataRoot);
        DocumentsFolder = Path.GetFullPath(documentsFolder);
    }

    /// <summary>이 PC 전용 폴더(%LocalAppData%\StudioOps).</summary>
    public string AppDataRoot { get; }

    /// <summary>새 데이터 파일을 만드는 기본 폴더(문서\StudioOps).</summary>
    public string DocumentsFolder { get; }

    public string BackupRoot => Path.Combine(AppDataRoot, "backups");

    public string StatePath => Path.Combine(AppDataRoot, "app.json");

    public string ErrorLogPath => Path.Combine(AppDataRoot, "error.log");

    /// <summary>사용법 화면에서 여는 예시 파일(화면 언어의 예시). 열 때마다 새로 만들어 내 파일과 섞이지 않습니다.</summary>
    public string ExamplePath => ExamplePathFor(L.Current);

    /// <summary>언어마다 예시 파일이 따로 있습니다(한국어 예시 / 영어 예시).</summary>
    public string ExamplePathFor(AppLanguage language) => language == AppLanguage.English
        ? Path.Combine(AppDataRoot, "example", "Example Studio" + StudioFile.Extension)
        : Path.Combine(AppDataRoot, "예시", "예시 스튜디오" + StudioFile.Extension); // loc:skip — 언어와 관계없이 같은 경로(번역하지 않음)

    public string DefaultNewFilePath => Path.Combine(DocumentsFolder, StudioFile.DefaultFileName);

    /// <summary>1.0 버전이 쓰던 데이터 파일(%AppData%\StudioOps\studio.json).</summary>
    public string LegacyDataPath { get; init; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StudioOps", "studio.json");

    public static AppPaths Default()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(local))
        {
            local = Path.GetTempPath();
        }

        var appData = Path.Combine(local, "StudioOps");
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return new AppPaths(appData, string.IsNullOrEmpty(documents) ? appData : Path.Combine(documents, "StudioOps"));
    }

    public bool IsExample(string path) => L.All.Any(language => StudioFile.SamePath(path, ExamplePathFor(language)));

    /// <summary>백업 폴더 안의 파일인지. 백업은 작업 파일로 열지 않습니다(정리할 때 지워질 수 있음).</summary>
    public bool IsBackup(string path) => StudioFile.IsUnder(path, BackupRoot);

    /// <summary>파일 하나의 저장소. 예시 파일은 백업을 남기지 않습니다.</summary>
    public JsonDataStore CreateStore(string filePath) => new(filePath, BackupRoot, keepBackups: !IsExample(filePath));
}
