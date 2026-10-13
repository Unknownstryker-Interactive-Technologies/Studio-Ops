using System.Globalization;
using System.Text.RegularExpressions;

namespace StudioOps.ViewModels.Infrastructure;

/// <summary>
/// 입력칸 문자열 해석. 금액은 "1,200,000", "350만", "1.5억", "1억 2천만", "천만", "2천5백만"과
/// 영어식 "500k", "1.5M", "2B", "₩3,000,000"을 모두 받습니다(어느 언어로 보든 같음).
/// </summary>
public static class InputParser
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>만 미만 묶음: [수]천 [수]백 [수]십 [수]. 단위 앞 숫자를 생략하면 1로 봅니다("천" = 1,000).</summary>
    private static readonly Regex SmallGroup = new(
        @"^(?:(?<q>\d+(?:\.\d+)?)?(?<qu>천))?(?:(?<h>\d+(?:\.\d+)?)?(?<hu>백))?(?:(?<t>\d+(?:\.\d+)?)?(?<tu>십))?(?<n>\d+(?:\.\d+)?)?$",
        RegexOptions.CultureInvariant);

    /// <summary>영어식 단위: 500k = 50만, 1.5M = 150만, 2B = 20억.</summary>
    private static readonly Regex EnglishUnit = new(
        @"^(?<n>\d+(?:\.\d+)?)(?<u>[kKmMbB])$",
        RegexOptions.CultureInvariant);

    /// <summary>금액. 앞에 -를 붙이면 음수(배정 회수 등). 예: 500만, -1,000만.</summary>
    public static bool TryParseSignedMoney(string? text, out decimal value)
    {
        var s = (text ?? "").Trim();
        var negative = s.StartsWith('-') || s.StartsWith('−');
        if (!TryParseMoney(negative ? s[1..] : s, out value))
        {
            return false;
        }

        value = negative ? -value : value;
        return true;
    }

    public static bool TryParseMoney(string? text, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var s = text.Trim()
            .Replace(",", "", StringComparison.Ordinal)
            .Replace(" ", "", StringComparison.Ordinal)
            .Replace("원", "", StringComparison.Ordinal)
            .Replace("₩", "", StringComparison.Ordinal)
            .Replace("KRW", "", StringComparison.OrdinalIgnoreCase)
            .Replace("won", "", StringComparison.OrdinalIgnoreCase);
        if (s.Length is 0 or > 40)
        {
            return false;
        }

        if (EnglishUnit.Match(s) is { Success: true } english)
        {
            var multiplier = char.ToLowerInvariant(english.Groups["u"].Value[0]) switch
            {
                'k' => 1_000m,
                'm' => 1_000_000m,
                _ => 1_000_000_000m,
            };
            value = Math.Round(decimal.Parse(english.Groups["n"].Value, NumberStyles.Number, Inv) * multiplier, 0, MidpointRounding.AwayFromZero);
            return true;
        }

        try
        {
            decimal total = 0;
            var eok = s.IndexOf('억');
            if (eok >= 0)
            {
                if (!TryGroup(s[..eok], unitFollows: true, out var part))
                {
                    return false;
                }

                total += part * 100_000_000m;
                s = s[(eok + 1)..];
            }

            var man = s.IndexOf('만');
            if (man >= 0)
            {
                if (!TryGroup(s[..man], unitFollows: true, out var part))
                {
                    return false;
                }

                total += part * 10_000m;
                s = s[(man + 1)..];
            }

            if (s.Length > 0)
            {
                if (!TryGroup(s, unitFollows: false, out var rest))
                {
                    return false;
                }

                total += rest;
            }

            value = Math.Round(total, 0, MidpointRounding.AwayFromZero);
            return true;
        }
        catch (OverflowException)
        {
            value = 0;
            return false;
        }
    }

    /// <summary>만 미만 묶음 하나. 바로 뒤에 억·만이 오면 빈 문자열을 1로 봅니다("만원" = 10,000).</summary>
    private static bool TryGroup(string s, bool unitFollows, out decimal value)
    {
        value = 0;
        if (s.Length == 0)
        {
            value = 1;
            return unitFollows;
        }

        var m = SmallGroup.Match(s);
        if (!m.Success)
        {
            return false;
        }

        decimal Part(string number, string unit, decimal multiplier)
        {
            if (!m.Groups[unit].Success)
            {
                return 0;
            }

            var g = m.Groups[number];
            return (g.Success ? decimal.Parse(g.Value, NumberStyles.Number, Inv) : 1m) * multiplier;
        }

        value = Part("q", "qu", 1000m) + Part("h", "hu", 100m) + Part("t", "tu", 10m);
        if (m.Groups["n"].Success)
        {
            value += decimal.Parse(m.Groups["n"].Value, NumberStyles.Number, Inv);
        }

        return true;
    }

    /// <summary>"10.9" 또는 "10.9%"를 0.109로.</summary>
    public static bool TryParsePercent(string? text, out decimal fraction)
    {
        fraction = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var s = text.Trim().TrimEnd('%').Trim();
        if (!decimal.TryParse(s, NumberStyles.Number, Inv, out var percent) || percent < 0 || percent > 100)
        {
            return false;
        }

        fraction = percent / 100m;
        return true;
    }

    public static bool TryParseInt(string? text, int min, int max, out int value)
    {
        value = 0;
        return !string.IsNullOrWhiteSpace(text)
               && int.TryParse(text.Trim(), NumberStyles.Integer, Inv, out value)
               && value >= min && value <= max;
    }

    public static DateOnly? ToDateOnly(DateTime? value) => value is { } v ? DateOnly.FromDateTime(v) : null;

    public static DateTime? ToDateTime(DateOnly? value) => value is { } v ? v.ToDateTime(TimeOnly.MinValue) : null;

    private static bool TryNumber(string s, out decimal value) =>
        decimal.TryParse(s, NumberStyles.Number, Inv, out value);
}
