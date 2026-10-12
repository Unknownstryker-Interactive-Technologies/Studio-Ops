using StudioOps.Core.Models;
using StudioOps.Core.Persistence;

namespace StudioOps.Core.Services;

/// <summary>
/// 사용법 화면의 '예시 파일 열어 보기'에서 쓰는 예시. 내용은 samples/example-studio.studioops 파일(앱에 포함)이고,
/// 내 데이터에는 절대 섞이지 않고 따로 만든 예시 파일로만 열립니다.
/// 파일은 <see cref="BaseDate"/>를 '오늘'로 보고 만들었으므로, 열 때 날짜를 오늘 기준으로 옮깁니다.
/// </summary>
public static class ExampleData
{
    public static readonly DateOnly BaseDate = new(2026, 10, 10);

    private const string ResourceName = "StudioOps.Core.Example.studioops";

    /// <summary>예시 파일 원본(JSON).</summary>
    public static string LoadTemplateJson()
    {
        using var stream = typeof(ExampleData).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("예시 파일이 앱에 들어 있지 않습니다.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>예시 데이터를 읽어 <paramref name="today"/> 기준으로 날짜를 옮겨 돌려줍니다.</summary>
    public static StudioData Create(DateOnly today)
    {
        var data = JsonDataStore.Deserialize(LoadTemplateJson());
        ShiftDays(data, today.DayNumber - BaseDate.DayNumber);
        return data;
    }

    /// <summary>
    /// 모든 날짜를 같은 날수만큼 옮깁니다(오늘과의 거리 유지: '마감 10일 남음' 등).
    /// 월 단위 매출은 기준일이 옮겨 간 달만큼 옮깁니다. 공휴일은 실제 날짜이므로 그대로 둡니다.
    /// </summary>
    public static void ShiftDays(StudioData data, int days)
    {
        if (days == 0)
        {
            return;
        }

        DateOnly Move(DateOnly d) => d.AddDays(days);
        DateOnly? MoveOpt(DateOnly? d) => d?.AddDays(days);

        data.Settings.FoundedDate = MoveOpt(data.Settings.FoundedDate);

        foreach (var e in data.Employees)
        {
            e.StartDate = Move(e.StartDate);
            e.EndDate = MoveOpt(e.EndDate);
            e.ProbationEndDate = MoveOpt(e.ProbationEndDate);
            e.ContractEndDate = MoveOpt(e.ContractEndDate);
        }

        foreach (var c in data.Contractors)
        {
            c.ContractSignedDate = MoveOpt(c.ContractSignedDate);
        }

        foreach (var o in data.Orders)
        {
            o.OrderDate = Move(o.OrderDate);
            o.DueDate = MoveOpt(o.DueDate);
            o.AcceptedDate = MoveOpt(o.AcceptedDate);
            o.PaidDate = MoveOpt(o.PaidDate);
        }

        foreach (var c in data.CashSnapshots)
        {
            c.Date = Move(c.Date);
        }

        foreach (var r in data.Reminders)
        {
            r.Date = Move(r.Date);
        }

        var from = YearMonth.From(BaseDate);
        var to = YearMonth.From(BaseDate.AddDays(days));
        var months = (to.Year - from.Year) * 12 + (to.Month - from.Month);
        foreach (var r in data.Revenues)
        {
            var moved = new YearMonth(r.Year, r.Month).AddMonths(months);
            r.Year = moved.Year;
            r.Month = moved.Month;
        }
    }
}
