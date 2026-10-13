using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

/// <summary>숫자 카드의 색 성격.</summary>
public enum Tone
{
    Neutral,
    Good,
    Warning,
    Critical,
}

public sealed class KpiTile
{
    public KpiTile(string label, string value, string caption, Tone tone = Tone.Neutral)
    {
        Label = label;
        Value = value;
        Caption = caption;
        Tone = tone;
    }

    public string Label { get; }
    public string Value { get; }
    public string Caption { get; }
    public Tone Tone { get; }
}

public sealed class AlertRow
{
    public AlertRow(Alert alert)
    {
        Severity = alert.Severity;
        Title = alert.Title;
        Detail = alert.Detail;
    }

    public Severity Severity { get; }
    public string SeverityLabel => DisplayNames.Of(Severity);
    public string Title { get; }
    public string Detail { get; }
}

public sealed class DueRow
{
    public DueRow(DueItem item, DateOnly today)
    {
        Item = item;
        DateText = Fmt.DateWithDay(item.Date);
        DDayText = Fmt.DDay(item.Date, today);
    }

    public DueItem Item { get; }
    public string DateText { get; }
    public string DDayText { get; }
    public string Title => Item.Title;
    public string Detail => Item.Detail;
    public Severity Severity => Item.Severity;
    public string CategoryLabel => DisplayNames.Of(Item.Category);
    public bool IsReminder => Item.ReminderId is not null;
}

/// <summary>막대그래프 한 칸. Ratio는 0~1(가장 큰 값 대비 높이).</summary>
public sealed class BarItem
{
    public BarItem(string label, decimal amount, double ratio, bool highlight, string tooltip)
    {
        Label = label;
        Amount = amount;
        Ratio = ratio;
        Highlight = highlight;
        Tooltip = tooltip;
    }

    public string Label { get; }
    public decimal Amount { get; }
    public string AmountText => Fmt.Money(Amount);
    public double Ratio { get; }
    public bool Highlight { get; }
    public string Tooltip { get; }

    public static List<BarItem> Build(IEnumerable<MonthAmount> series, Func<MonthAmount, bool> highlight, Func<MonthAmount, string> tooltip)
    {
        var list = series.ToList();
        var max = list.Count == 0 ? 0m : list.Max(x => x.Amount);
        return list.Select(x => new BarItem(
                x.Month.ToShortDisplay(),
                x.Amount,
                max <= 0 ? 0 : (double)(x.Amount / max),
                highlight(x),
                tooltip(x)))
            .ToList();
    }
}
