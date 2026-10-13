using System.Text.Json;

namespace StudioOps.Core.Persistence;

/// <summary>이 PC에서 마지막으로 연 파일과 최근 파일 목록, 화면 언어.</summary>
public sealed class AppState
{
    public string? LastFile { get; set; }

    public List<string> RecentFiles { get; set; } = new();

    /// <summary>화면 언어 코드(ko, en). 없으면 Windows 표시 언어를 따릅니다.</summary>
    public string? Language { get; set; }
}

/// <summary>
/// 최근 파일 목록 저장소(app.json). 데이터 파일과 달리 잃어도 큰일이 없으므로
/// 읽거나 쓰지 못하면 조용히 빈 목록으로 계속합니다.
/// </summary>
public sealed class AppStateStore
{
    public const int MaxRecent = 8;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
    };

    public AppStateStore(string path)
    {
        FilePath = Path.GetFullPath(path);
        State = Read(FilePath);
    }

    public string FilePath { get; }

    public AppState State { get; }

    public string? LastFile => State.LastFile;

    public IReadOnlyList<string> RecentFiles => State.RecentFiles;

    /// <summary>저장한 화면 언어(없거나 모르는 값이면 null).</summary>
    public AppLanguage? Language => L.FromCode(State.Language);

    public void RememberLanguage(AppLanguage language)
    {
        State.Language = L.Code(language);
        Save();
    }

    /// <summary>파일을 열었거나 만들었을 때. 최근 목록 맨 위로 올리고 '마지막 파일'로 기억합니다.</summary>
    public void RememberOpened(string filePath)
    {
        var full = Path.GetFullPath(filePath);
        State.RecentFiles.RemoveAll(p => StudioFile.SamePath(p, full));
        State.RecentFiles.Insert(0, full);
        if (State.RecentFiles.Count > MaxRecent)
        {
            State.RecentFiles.RemoveRange(MaxRecent, State.RecentFiles.Count - MaxRecent);
        }

        State.LastFile = full;
        Save();
    }

    /// <summary>최근 목록에서 뺍니다(파일은 그대로).</summary>
    public void Forget(string filePath)
    {
        State.RecentFiles.RemoveAll(p => StudioFile.SamePath(p, filePath));
        if (StudioFile.SamePath(State.LastFile, filePath))
        {
            State.LastFile = State.RecentFiles.FirstOrDefault();
        }

        Save();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(State, Options), new System.Text.UTF8Encoding(false));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 최근 목록을 못 남겨도 데이터에는 문제가 없습니다.
        }
    }

    private static AppState Read(string path)
    {
        AppState? state = null;
        try
        {
            if (File.Exists(path))
            {
                state = JsonSerializer.Deserialize<AppState>(File.ReadAllText(path), Options);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            state = null;
        }

        state ??= new AppState();
        state.RecentFiles = (state.RecentFiles ?? new List<string>())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxRecent)
            .ToList();
        if (string.IsNullOrWhiteSpace(state.LastFile))
        {
            state.LastFile = null;
        }

        return state;
    }
}
