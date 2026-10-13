using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StudioOps.Core.Localization;

/// <summary>화면 언어. 파일(.studioops)이 아니라 이 PC의 설정(app.json)에 저장합니다.</summary>
public enum AppLanguage
{
    Korean,
    English,
}

/// <summary>
/// 화면 글자 번역. 코드와 XAML에는 한국어 원문을 그대로 쓰고(그 원문이 키), 영어는 앱에 포함된 번역표(Localization/en/*.json)에서 찾습니다.
/// 번역표에 없으면 한국어 원문을 그대로 보여 줍니다.
/// <list type="bullet">
/// <item><see cref="T"/>: 글자 하나. 같은 한국어가 뜻에 따라 다르게 번역돼야 하면 "맥락§원문"처럼 앞에 맥락을 붙입니다(한국어로는 § 뒤만 보임).</item>
/// <item><see cref="F"/>: 자리 표시({0}, {1:#,0})가 있는 문장. 영어 번역에는 단수·복수를 고르는 {0|day|days}를 쓸 수 있습니다.</item>
/// </list>
/// </summary>
public static class L
{
    /// <summary>맥락과 원문을 나누는 글자.</summary>
    public const char ContextSeparator = '§';

    private const string ResourcePrefix = "StudioOps.Loc.en.";

    private static readonly Regex PluralToken = new(@"\{(\d+)\|([^{}|]*)\|([^{}|]*)\}", RegexOptions.CultureInvariant);

    private static readonly Lazy<Catalog> English = new(LoadEnglish);

    /// <summary>지금 화면 언어(기본: 한국어).</summary>
    public static AppLanguage Current { get; private set; } = AppLanguage.Korean;

    public static bool IsEnglish => Current == AppLanguage.English;

    /// <summary>언어를 바꾼 뒤(화면은 이 이벤트를 받아 글자를 다시 만듭니다).</summary>
    public static event EventHandler? LanguageChanged;

    public static IReadOnlyList<AppLanguage> All { get; } = new[] { AppLanguage.Korean, AppLanguage.English };

    /// <summary>영어 번역표(키: 한국어 원문).</summary>
    public static IReadOnlyDictionary<string, string> EnglishCatalog => English.Value.Entries;

    /// <summary>번역표 파일 사이에서 같은 키를 다르게 번역한 곳(점검용).</summary>
    public static IReadOnlyList<string> CatalogConflicts => English.Value.Conflicts;

    public static void Set(AppLanguage language)
    {
        if (Current == language)
        {
            return;
        }

        Current = language;
        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>한국어 원문을 지금 언어로.</summary>
    public static string T(string korean)
    {
        if (Current == AppLanguage.English && English.Value.Entries.TryGetValue(korean, out var english))
        {
            return english;
        }

        return StripContext(korean);
    }

    /// <summary>자리 표시가 있는 한국어 원문을 지금 언어로 옮긴 뒤 값을 채웁니다(지금 문화권의 숫자 형식).</summary>
    public static string F(string korean, params object?[] args)
    {
        var template = T(korean);
        if (Current == AppLanguage.English && template.Contains('|', StringComparison.Ordinal))
        {
            template = ApplyPlurals(template, args);
        }

        try
        {
            return string.Format(CultureInfo.CurrentCulture, template, args);
        }
        catch (FormatException)
        {
            // 번역이 잘못돼도 화면이 멈추지 않게 원문으로 보여 줍니다(번역표는 테스트로 점검).
            return string.Format(CultureInfo.CurrentCulture, StripContext(korean), args);
        }
    }

    /// <summary>언어 이름(그 언어로 씀): 한국어, English.</summary>
    public static string NativeName(AppLanguage language) => language == AppLanguage.English ? "English" : "한국어";

    /// <summary>app.json에 쓰는 코드: ko, en.</summary>
    public static string Code(AppLanguage language) => language == AppLanguage.English ? "en" : "ko";

    public static AppLanguage? FromCode(string? code) => code?.Trim().ToLowerInvariant() switch
    {
        "ko" or "ko-kr" or "korean" => AppLanguage.Korean,
        "en" or "en-us" or "english" => AppLanguage.English,
        _ => null,
    };

    /// <summary>처음 실행할 때의 언어: Windows 표시 언어가 한국어면 한국어, 아니면 영어.</summary>
    public static AppLanguage FromCulture(CultureInfo uiCulture) =>
        uiCulture.TwoLetterISOLanguageName == "ko" ? AppLanguage.Korean : AppLanguage.English;

    /// <summary>"맥락§원문"에서 원문만.</summary>
    public static string StripContext(string key)
    {
        var at = key.IndexOf(ContextSeparator, StringComparison.Ordinal);
        return at < 0 ? key : key[(at + 1)..];
    }

    /// <summary>{0|day|days}: 값이 1(또는 -1)이면 앞의 말, 아니면 뒤의 말.</summary>
    public static string ApplyPlurals(string template, object?[] args) =>
        PluralToken.Replace(template, m =>
        {
            var index = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var one = index < args.Length && IsOne(args[index]);
            return one ? m.Groups[2].Value : m.Groups[3].Value;
        });

    private static bool IsOne(object? value)
    {
        try
        {
            return value is not null and not string && Math.Abs(Convert.ToDecimal(value, CultureInfo.InvariantCulture)) == 1m;
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            return false;
        }
    }

    private static Catalog LoadEnglish()
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        var conflicts = new List<string>();
        var assembly = typeof(L).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            var part = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? new Dictionary<string, string>();
            foreach (var (key, value) in part)
            {
                if (entries.TryGetValue(key, out var existing))
                {
                    if (!string.Equals(existing, value, StringComparison.Ordinal))
                    {
                        conflicts.Add($"{name}: '{key}' = '{value}' / 앞에서 '{existing}'");
                    }

                    continue;
                }

                entries[key] = value;
            }
        }

        return new Catalog(entries, conflicts);
    }

    private sealed record Catalog(Dictionary<string, string> Entries, List<string> Conflicts);
}

/// <summary>언어마다 한 번만 만드는 값(콤보박스 항목·안내 목록처럼 글자가 든 정적 목록).</summary>
public sealed class PerLanguage<T>
    where T : class
{
    private readonly Func<T> _create;
    private T? _korean;
    private T? _english;

    public PerLanguage(Func<T> create) => _create = create;

    public T Value => L.IsEnglish ? _english ??= _create() : _korean ??= _create();
}
