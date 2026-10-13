using System.Globalization;

namespace StudioOps.ViewModels.Infrastructure;

/// <summary>화면 표시용 서식(한국어: 1,234원 · 477만 원, 영어: ₩1,234 · ₩4.77M).</summary>
public static class Fmt
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Money(decimal value) => L.IsEnglish
        ? (value < 0 ? "-₩" : "₩") + Math.Abs(value).ToString("#,0", Inv)
        : value.ToString("#,0", Inv) + "원"; // loc:skip (한국어 단위)

    public static string Money(decimal? value) => value is { } v ? Money(v) : "—";

    /// <summary>표의 좁은 금액 칸용(단위는 머리글에 '(원)'으로 표시).</summary>
    public static string Number(decimal value) => value.ToString("#,0", Inv);

    /// <summary>입력칸에 다시 넣을 때 쓰는 숫자(쉼표 포함, '원' 없음).</summary>
    public static string MoneyInput(decimal value) => value.ToString("#,0", Inv);

    /// <summary>런웨이 개월. null은 소진액이 없거나 매출이 더 커서 제한이 없다는 뜻입니다.</summary>
    public static string Months(decimal? value) => value is { } v
        ? L.F("{0:0.#}개월", v)
        : L.T("제한 없음");

    public static string Date(DateOnly? value) => value is { } v ? v.ToString("yyyy-MM-dd", Inv) : "—";

    public static string DateWithDay(DateOnly value) =>
        value.ToString("yyyy-MM-dd", Inv) + " (" + Core.Models.DisplayNames.Of(value.DayOfWeek) + ")";

    public static string Percent(decimal fraction) => (fraction * 100m).ToString("0.##", Inv) + "%";

    public static string PercentInput(decimal fraction) => (fraction * 100m).ToString("0.##", Inv);

    /// <summary>
    /// 큰 금액을 짧게. 한국어는 만·억 단위(9,000원 · 477만 원 · 1억 8,500만 원),
    /// 영어는 K·M·B와 유효숫자 세 자리(₩9,000 · ₩4.77M · ₩185M). 카드와 막대 설명처럼 좁은 자리에 씁니다.
    /// </summary>
    public static string Man(decimal value) => L.IsEnglish ? Short(value) : KoreanMan(value);

    /// <summary>투입 인원 환산: 1.5명분 / 1.5 FTE.</summary>
    public static string Fte(decimal value) => L.F("{0:0.#}명분", value);

    /// <summary>기간: 2026-03-01 ~ 계속 / 처음부터 ~ 2026-09-30.</summary>
    public static string Period(DateOnly? start, DateOnly? end) =>
        $"{(start is { } s ? Date(s) : L.T("처음부터"))} ~ {(end is { } e ? Date(e) : L.T("계속"))}";

    /// <summary>D-day 표기: 오늘 = "오늘", 미래 = "D-3", 과거 = "3일 지남" (영어: today · in 3 days · 3 days ago).</summary>
    public static string DDay(DateOnly date, DateOnly today)
    {
        var diff = date.DayNumber - today.DayNumber;
        return diff switch
        {
            0 => L.T("오늘"),
            > 0 => L.F("D-{0}", diff),
            _ => L.F("{0}일 지남", -diff),
        };
    }

    private static string KoreanMan(decimal value)
    {
        var sign = value < 0 ? "-" : "";
        var v = Math.Abs(value);
        if (v < 10_000m)
        {
            return sign + v.ToString("#,0", Inv) + "원"; // loc:skip (한국어 단위)
        }

        var totalMan = Math.Round(v / 10_000m, 0, MidpointRounding.AwayFromZero);
        var eok = Math.Floor(totalMan / 10_000m);
        var man = totalMan - eok * 10_000m;
        if (eok == 0)
        {
            return sign + man.ToString("#,0", Inv) + "만 원"; // loc:skip (한국어 단위)
        }

        return man == 0
            ? sign + eok.ToString("#,0", Inv) + "억 원" // loc:skip (한국어 단위)
            : sign + eok.ToString("#,0", Inv) + "억 " + man.ToString("#,0", Inv) + "만 원"; // loc:skip (한국어 단위)
    }

    /// <summary>영어용 짧은 금액: ₩9,000 · ₩477K · ₩4.77M · ₩185M · ₩1.2B.</summary>
    private static string Short(decimal value)
    {
        var sign = value < 0 ? "-₩" : "₩";
        var v = Math.Abs(value);
        if (v < 10_000m)
        {
            return sign + v.ToString("#,0", Inv);
        }

        (decimal Size, string Suffix)[] units = { (1_000m, "K"), (1_000_000m, "M"), (1_000_000_000m, "B") };
        for (var i = 0; i < units.Length; i++)
        {
            var scaled = ThreeDigits(v / units[i].Size);
            if (scaled < 1000m || i == units.Length - 1)
            {
                return sign + scaled.ToString(scaled < 1000m ? "0.##" : "#,0", Inv) + units[i].Suffix;
            }
        }

        return sign + v.ToString("#,0", Inv);
    }

    /// <summary>유효숫자 세 자리로 반올림(1.234 → 1.23, 12.34 → 12.3, 123.4 → 123).</summary>
    private static decimal ThreeDigits(decimal x) =>
        x >= 100m ? Math.Round(x, 0, MidpointRounding.AwayFromZero)
        : x >= 10m ? Math.Round(x, 1, MidpointRounding.AwayFromZero)
        : Math.Round(x, 2, MidpointRounding.AwayFromZero);
}
