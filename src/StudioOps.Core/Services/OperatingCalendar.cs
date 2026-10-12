using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

/// <summary>
/// 가동일(스튜디오가 일하는 날)과 영업일(신고 기한 계산용) 판정.
/// 회사 휴무일은 가동일에서만 빠지고, 신고 기한은 법정 공휴일·토·일요일만 피해서 계산합니다.
/// </summary>
public sealed class OperatingCalendar
{
    private readonly HashSet<DayOfWeek> _operatingDays;
    private readonly HashSet<DateOnly> _closedDates;
    private readonly HashSet<DateOnly> _statutoryHolidays;

    /// <param name="closedDates">스튜디오가 쉬는 날(법정 공휴일 + 회사 휴무일).</param>
    /// <param name="statutoryHolidays">법정 공휴일. 신고·납부 기한을 다음 날로 미룹니다.</param>
    public OperatingCalendar(IEnumerable<DayOfWeek> operatingDays, IEnumerable<DateOnly> closedDates, IEnumerable<DateOnly> statutoryHolidays)
    {
        _operatingDays = new HashSet<DayOfWeek>(operatingDays);
        _statutoryHolidays = new HashSet<DateOnly>(statutoryHolidays);
        _closedDates = new HashSet<DateOnly>(closedDates);
        _closedDates.UnionWith(_statutoryHolidays);
    }

    /// <summary>주어진 날짜를 모두 법정 공휴일로 봅니다.</summary>
    public OperatingCalendar(IEnumerable<DayOfWeek> operatingDays, IEnumerable<DateOnly> holidays)
        : this(operatingDays, Array.Empty<DateOnly>(), holidays)
    {
    }

    public static OperatingCalendar From(StudioSettings settings) =>
        new(
            settings.OperatingDays,
            settings.Holidays.Select(h => h.Date),
            settings.Holidays.Where(h => h.IsStatutory).Select(h => h.Date));

    /// <summary>스튜디오 가동일인지(영업 요일이면서 공휴일·휴무일이 아님).</summary>
    public bool IsOperatingDay(DateOnly date) =>
        _operatingDays.Contains(date.DayOfWeek) && !_closedDates.Contains(date);

    /// <summary>
    /// 신고·납부 기한 계산용 영업일인지. 토·일요일과 법정 공휴일은 제외합니다
    /// (기한이 이런 날이면 다음 날로 미뤄짐). 회사 휴무일은 기한을 미루지 않습니다.
    /// </summary>
    public bool IsBusinessDay(DateOnly date) =>
        date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !_statutoryHolidays.Contains(date);

    /// <summary>해당 날짜가 영업일이면 그대로, 아니면 다음 영업일.</summary>
    public DateOnly OnOrNextBusinessDay(DateOnly date)
    {
        var d = date;
        for (var guard = 0; guard < 60 && !IsBusinessDay(d); guard++)
        {
            d = d.AddDays(1);
        }

        return d;
    }
}
