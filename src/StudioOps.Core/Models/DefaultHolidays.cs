namespace StudioOps.Core.Models;

/// <summary>
/// 기본 공휴일(2026–2027, 대체공휴일 포함). 임시공휴일이 새로 지정되면 설정에서 추가하세요.
/// 파일에는 늘 한국어 이름으로 저장하고, 화면에는 <see cref="DisplayName"/>으로 화면 언어에 맞춰 보여 줍니다.
/// </summary>
public static class DefaultHolidays
{
    private static readonly (string Date, string Name)[] Korea =
    {
        ("2026-01-01", "신정"),
        ("2026-02-16", "설날 연휴"),
        ("2026-02-17", "설날"),
        ("2026-02-18", "설날 연휴"),
        ("2026-03-01", "삼일절"),
        ("2026-03-02", "대체공휴일(삼일절)"),
        ("2026-05-01", "근로자의 날(노동절)"),
        ("2026-05-05", "어린이날"),
        ("2026-05-24", "부처님오신날"),
        ("2026-05-25", "대체공휴일(부처님오신날)"),
        ("2026-06-03", "전국동시지방선거"),
        ("2026-06-06", "현충일"),
        ("2026-07-17", "제헌절"),
        ("2026-08-15", "광복절"),
        ("2026-08-17", "대체공휴일(광복절)"),
        ("2026-09-24", "추석 연휴"),
        ("2026-09-25", "추석"),
        ("2026-09-26", "추석 연휴"),
        ("2026-10-03", "개천절"),
        ("2026-10-05", "대체공휴일(개천절)"),
        ("2026-10-09", "한글날"),
        ("2026-12-25", "성탄절"),
        ("2027-01-01", "신정"),
        ("2027-02-06", "설날 연휴"),
        ("2027-02-07", "설날"),
        ("2027-02-08", "설날 연휴"),
        ("2027-02-09", "대체공휴일(설날)"),
        ("2027-03-01", "삼일절"),
        ("2027-05-01", "근로자의 날(노동절)"),
        ("2027-05-03", "대체공휴일(노동절)"),
        ("2027-05-05", "어린이날"),
        ("2027-05-13", "부처님오신날"),
        ("2027-06-06", "현충일"),
        ("2027-07-17", "제헌절"),
        ("2027-07-19", "대체공휴일(제헌절)"),
        ("2027-08-15", "광복절"),
        ("2027-08-16", "대체공휴일(광복절)"),
        ("2027-09-14", "추석 연휴"),
        ("2027-09-15", "추석"),
        ("2027-09-16", "추석 연휴"),
        ("2027-10-03", "개천절"),
        ("2027-10-04", "대체공휴일(개천절)"),
        ("2027-10-09", "한글날"),
        ("2027-10-11", "대체공휴일(한글날)"),
        ("2027-12-25", "성탄절"),
        ("2027-12-27", "대체공휴일(성탄절)"),
    };

    public static List<Holiday> Korea2026To2027() =>
        Korea.Select(h => new Holiday
            {
                Date = DateOnly.ParseExact(h.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                Name = h.Name,
                IsStatutory = true,
            })
            .ToList();

    /// <summary>기본 목록에 있는 날짜인지(오래된 파일을 읽을 때 법정 공휴일 표시를 되살리는 데 씁니다).</summary>
    public static bool IsBuiltIn(DateOnly date) => BuiltInDates.Contains(date);

    /// <summary>기본 목록의 공휴일 이름(번역표 점검용).</summary>
    public static IReadOnlyList<string> BuiltInNames { get; } = Korea.Select(h => h.Name).Distinct().ToList();

    /// <summary>화면에 보일 이름: 기본 목록과 날짜·이름이 같은 공휴일은 화면 언어로, 직접 넣은 휴일은 넣은 그대로.</summary>
    public static string DisplayName(Holiday holiday) =>
        BuiltIn.Contains((holiday.Date, holiday.Name)) ? L.T(holiday.Name) : holiday.Name;

    private static readonly HashSet<DateOnly> BuiltInDates =
        Korea.Select(h => DateOnly.ParseExact(h.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)).ToHashSet();

    private static readonly HashSet<(DateOnly, string)> BuiltIn =
        Korea.Select(h => (DateOnly.ParseExact(h.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), h.Name)).ToHashSet();
}
