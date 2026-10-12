namespace StudioOps.Core.Persistence;

public enum StartupAction
{
    /// <summary>있는 파일을 엽니다.</summary>
    Open,

    /// <summary>빈 새 파일을 만듭니다(처음 실행).</summary>
    Create,

    /// <summary>1.0 버전 데이터(studio.json)를 이어서 쓸지 묻습니다. 답에 따라 옮기거나 새로 만듭니다.</summary>
    AskLegacy,
}

/// <param name="Path">열거나 만들 파일.</param>
/// <param name="Remember">최근 파일 목록에 남길지(개발용 STUDIOOPS_DATA는 남기지 않음).</param>
/// <param name="MissingFile">지난번에 쓰던 파일인데 지금은 찾을 수 없어 다른 파일로 시작하는 경우 그 경로.</param>
/// <param name="LegacyPath">1.0 버전 데이터 파일(AskLegacy일 때).</param>
/// <param name="IgnoredBackup">백업 폴더의 파일을 열라고 받았지만 작업 파일로 열지 않은 경우 그 경로.</param>
public sealed record StartupPlan(
    StartupAction Action,
    string Path,
    bool Remember = true,
    string? MissingFile = null,
    string? LegacyPath = null,
    string? IgnoredBackup = null);

/// <summary>앱을 켤 때 어떤 파일로 시작할지 정합니다(대화상자 없이 판단만).</summary>
public static class StartupPlanner
{
    /// <param name="dataOverride">환경 변수 STUDIOOPS_DATA(개발·점검용).</param>
    /// <param name="fileArgument">명령줄로 받은 파일(탐색기에서 파일을 StudioOps로 열 때).</param>
    public static StartupPlan Decide(
        AppPaths paths,
        AppState state,
        string? dataOverride,
        string? fileArgument,
        Func<string, bool> exists)
    {
        if (!string.IsNullOrWhiteSpace(dataOverride))
        {
            var full = System.IO.Path.GetFullPath(dataOverride);
            return new StartupPlan(exists(full) ? StartupAction.Open : StartupAction.Create, full, Remember: false);
        }

        string? missing = null;
        string? ignoredBackup = null;
        if (!string.IsNullOrWhiteSpace(fileArgument))
        {
            var full = System.IO.Path.GetFullPath(fileArgument);
            if (paths.IsBackup(full))
            {
                ignoredBackup = full; // 백업은 [파일 > 백업에서 되살리기]로만
            }
            else if (exists(full))
            {
                return new StartupPlan(StartupAction.Open, full);
            }
            else
            {
                missing = full;
            }
        }

        // 예시 파일과 백업 파일은 '마지막 파일'로 이어 열지 않습니다(내 파일로 시작).
        var candidates = new[] { state.LastFile }
            .Concat(state.RecentFiles)
            .Where(p => !string.IsNullOrWhiteSpace(p) && !paths.IsExample(p!) && !paths.IsBackup(p!))
            .Select(p => p!)
            .ToList();

        foreach (var candidate in candidates)
        {
            if (exists(candidate))
            {
                return new StartupPlan(
                    StartupAction.Open, candidate, MissingFile: missing ?? MissingLast(state, candidate, paths), IgnoredBackup: ignoredBackup);
            }
        }

        missing ??= candidates.FirstOrDefault();
        var defaultPath = paths.DefaultNewFilePath;
        if (exists(defaultPath))
        {
            return new StartupPlan(StartupAction.Open, defaultPath, MissingFile: missing, IgnoredBackup: ignoredBackup);
        }

        if (exists(paths.LegacyDataPath))
        {
            return new StartupPlan(
                StartupAction.AskLegacy, defaultPath, MissingFile: missing, LegacyPath: paths.LegacyDataPath, IgnoredBackup: ignoredBackup);
        }

        return new StartupPlan(StartupAction.Create, defaultPath, MissingFile: missing, IgnoredBackup: ignoredBackup);
    }

    /// <summary>마지막 파일이 없어서 목록의 다른 파일을 여는 경우, 없어진 마지막 파일.</summary>
    private static string? MissingLast(AppState state, string opened, AppPaths paths) =>
        state.LastFile is { } last && !paths.IsExample(last) && !paths.IsBackup(last) && !StudioFile.SamePath(last, opened) ? last : null;
}
