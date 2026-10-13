using System.Security.Cryptography;
using System.Text;

namespace StudioOps.Core.Persistence;

/// <summary>데이터 파일(.studioops) 이름·경로 규칙.</summary>
public static class StudioFile
{
    public const string Extension = ".studioops";

    /// <summary>새 파일의 기본 이름(화면 언어로: 내 스튜디오.studioops / My Studio.studioops).</summary>
    public static string DefaultFileName => L.T("내 스튜디오") + Extension;

    /// <summary>열기 창의 파일 형식(이전 버전의 studio.json과 백업 .json도 열 수 있음).</summary>
    public static string OpenFilter =>
        L.T("StudioOps 파일 (*.studioops)|*.studioops|이전 버전·백업 파일 (*.json)|*.json|모든 파일 (*.*)|*.*");

    public static string SaveFilter => L.T("StudioOps 파일 (*.studioops)|*.studioops");

    public static string BackupFilter => L.T("StudioOps 파일 (*.studioops;*.json)|*.studioops;*.json|모든 파일 (*.*)|*.*");

    /// <summary>열 수 있는 가장 큰 파일. 실수로 동영상 같은 큰 파일을 골랐을 때 멈추지 않게 합니다.</summary>
    public const long MaxFileBytes = 50L * 1024 * 1024;

    private static readonly char[] InvalidNameChars = "\\/:*?\"<>|".ToCharArray();

    /// <summary>같은 파일인지(Windows처럼 대소문자 구분 없이 비교).</summary>
    public static bool SamePath(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
        {
            return false;
        }

        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>같은 이름의 파일이 이미 있으면 " (2)", " (3)"…을 붙인 경로를 돌려줍니다.</summary>
    public static string UniquePath(string path, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        if (!exists(path))
        {
            return path;
        }

        var dir = Path.GetDirectoryName(path) ?? "";
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var n = 2; ; n++)
        {
            var candidate = Path.Combine(dir, $"{stem} ({n}){ext}");
            if (!exists(candidate))
            {
                return candidate;
            }
        }
    }

    /// <summary>파일 이름에 쓸 수 없는 글자를 '_'로 바꿉니다(Windows 기준).</summary>
    public static string SafeName(string name)
    {
        var chars = name.Trim().Select(c => char.IsControl(c) || InvalidNameChars.Contains(c) ? '_' : c).ToArray();
        var safe = new string(chars).Trim(' ', '.');
        return safe.Length == 0 ? "studio" : safe;
    }

    private static readonly System.Text.RegularExpressions.Regex BackupNamePattern =
        new(@"^\d{8}-\d{6}-\d{3}[ -]", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>이 앱이 만든 백업 파일 이름인지(예: "20261012-213745-331 내 스튜디오.studioops").</summary>
    public static bool IsBackupName(string fileName) => BackupNamePattern.IsMatch(fileName);

    /// <summary><paramref name="path"/>가 <paramref name="folder"/> 안(하위 폴더 포함)에 있는지.</summary>
    public static bool IsUnder(string path, string folder)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>바이트 내용의 SHA-256(16진수). 파일이 다른 곳에서 바뀌었는지 비교할 때 씁니다.</summary>
    public static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>경로를 짧은 고정 길이 이름으로(백업 폴더 이름용).</summary>
    public static string PathKey(string fullPath) =>
        Hash(Encoding.UTF8.GetBytes(fullPath.ToUpperInvariant()))[..8].ToLowerInvariant();
}
