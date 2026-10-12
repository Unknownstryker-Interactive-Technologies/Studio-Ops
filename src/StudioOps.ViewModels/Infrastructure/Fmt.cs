using System.Globalization;

namespace StudioOps.ViewModels.Infrastructure;

/// <summary>화면 표시용 서식.</summary>
public static class Fmt
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Money(decimal value) => value.ToString("#,0", Inv) + "원";

    public static string Money(decimal? value) => value is { } v ? Money(v) : "—";

    /// <summary>표의 좁은 금액 칸용(단위는 머리글에 '(원)'으로 표시).</summary>
    public static string Number(decimal value) => value.ToString("#,0", Inv);

    /// <summary>입력칸에 다시 넣을 때 쓰는 숫자(쉼표 포함, '원' 없음).</summary>
    public static string MoneyInput(decimal value) => value.ToString("#,0", Inv);

    /// <summary>런웨이 개월. null은 소진액이 없거나 매출이 더 커서 제한이 없다는 뜻입니다.</summary>
    public static string Months(decimal? value) => value is { } v ? v.ToString("0.#", Inv) + "개월" : "제한 없음";

    public static string Date(DateOnly? value) => value is { } v ? v.ToString("yyyy-MM-dd", Inv) : "—";

    public static string DateWithDay(DateOnly value) =>
        value.ToString("yyyy-MM-dd", Inv) + " (" + Core.Models.DisplayNames.Of(value.DayOfWeek) + ")";

    public static string Percent(decimal fraction) => (fraction * 100m).ToString("0.##", Inv) + "%";

    public static string PercentInput(decimal fraction) => (fraction * 100m).ToString("0.##", Inv);

    /// <summary>D-day 표기: 오늘 = "오늘", 미래 = "D-3", 과거 = "3일 지남".</summary>
    public static string DDay(DateOnly date, DateOnly today)
    {
        var diff = date.DayNumber - today.DayNumber;
        return diff switch
        {
            0 => "오늘",
            > 0 => "D-" + diff,
            _ => (-diff) + "일 지남",
        };
    }
}
