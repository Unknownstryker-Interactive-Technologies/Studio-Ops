namespace StudioOps.Core.Models;

/// <summary>연-월 값. 월별 집계와 신고 기한 계산에 씁니다.</summary>
public readonly record struct YearMonth(int Year, int Month) : IComparable<YearMonth>
{
    public static YearMonth From(DateOnly date) => new(date.Year, date.Month);

    public DateOnly FirstDay => new(Year, Month, 1);

    public DateOnly LastDay => new(Year, Month, DateTime.DaysInMonth(Year, Month));

    public int DaysInMonth => DateTime.DaysInMonth(Year, Month);

    public YearMonth AddMonths(int months)
    {
        var date = FirstDay.AddMonths(months);
        return new YearMonth(date.Year, date.Month);
    }

    /// <summary>해당 월의 특정 일. 그 달에 없는 날짜(예: 2월 30일)는 말일로 맞춥니다.</summary>
    public DateOnly DayClamped(int day) => new(Year, Month, Math.Clamp(day, 1, DaysInMonth));

    public bool Contains(DateOnly date) => date.Year == Year && date.Month == Month;

    public int CompareTo(YearMonth other) => (Year * 12 + Month).CompareTo(other.Year * 12 + other.Month);

    public static bool operator <(YearMonth a, YearMonth b) => a.CompareTo(b) < 0;
    public static bool operator >(YearMonth a, YearMonth b) => a.CompareTo(b) > 0;
    public static bool operator <=(YearMonth a, YearMonth b) => a.CompareTo(b) <= 0;
    public static bool operator >=(YearMonth a, YearMonth b) => a.CompareTo(b) >= 0;

    /// <summary>from부터 to까지(양 끝 포함) 월 목록. from이 to보다 뒤면 빈 목록.</summary>
    public static IEnumerable<YearMonth> Range(YearMonth from, YearMonth to)
    {
        for (var m = from; m <= to; m = m.AddMonths(1))
        {
            yield return m;
        }
    }

    public static bool TryParse(string? text, out YearMonth value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Trim().Replace('.', '-').Replace('/', '-').Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2
            || !int.TryParse(parts[0], out var year)
            || !int.TryParse(parts[1], out var month)
            || year < 2000 || year > 2100 || month < 1 || month > 12)
        {
            return false;
        }

        value = new YearMonth(year, month);
        return true;
    }

    public override string ToString() => $"{Year:0000}-{Month:00}";

    /// <summary>화면 표시: 2026년 10월 / Oct 2026.</summary>
    public string ToDisplay() => L.IsEnglish
        ? new DateTime(Year, Month, 1).ToString("MMM yyyy", System.Globalization.CultureInfo.InvariantCulture)
        : $"{Year}년 {Month}월"; // loc:skip (한국어 표시)

    /// <summary>짧은 표시(같은 해 안의 월): 9월 / Sep.</summary>
    public string ToShortDisplay() => L.IsEnglish
        ? new DateTime(Year, Month, 1).ToString("MMM", System.Globalization.CultureInfo.InvariantCulture)
        : $"{Month}월"; // loc:skip (한국어 표시)
}
