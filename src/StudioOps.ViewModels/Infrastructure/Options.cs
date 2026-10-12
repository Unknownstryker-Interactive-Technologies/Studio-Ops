using StudioOps.Core.Models;

namespace StudioOps.ViewModels.Infrastructure;

/// <summary>콤보박스 항목. 같은 인스턴스를 재사용하므로 SelectedItem 바인딩이 그대로 맞습니다.</summary>
public sealed class Option<T>
{
    public Option(T value, string label)
    {
        Value = value;
        Label = label;
    }

    public T Value { get; }

    public string Label { get; }

    public override string ToString() => Label;
}

public static class Options
{
    public static IReadOnlyList<Option<EmploymentType>> EmploymentTypes { get; } =
        Enum.GetValues<EmploymentType>().Select(v => new Option<EmploymentType>(v, DisplayNames.Of(v))).ToList();

    public static IReadOnlyList<Option<ContractorCategory>> ContractorCategories { get; } =
        Enum.GetValues<ContractorCategory>().Select(v => new Option<ContractorCategory>(v, DisplayNames.Of(v))).ToList();

    public static IReadOnlyList<Option<ContractorKind>> ContractorKinds { get; } =
        Enum.GetValues<ContractorKind>().Select(v => new Option<ContractorKind>(v, DisplayNames.Of(v))).ToList();

    public static IReadOnlyList<Option<OrderStatus>> OrderStatuses { get; } =
        Enum.GetValues<OrderStatus>().Select(v => new Option<OrderStatus>(v, DisplayNames.Of(v))).ToList();

    public static IReadOnlyList<Option<ExpenseCategory>> ExpenseCategories { get; } =
        Enum.GetValues<ExpenseCategory>().Select(v => new Option<ExpenseCategory>(v, DisplayNames.Of(v))).ToList();

    /// <summary>채용 판단의 '관련 외주 분야'. 첫 항목은 선택 안 함(null).</summary>
    public static IReadOnlyList<Option<ContractorCategory?>> OptionalCategories { get; } =
        new[] { new Option<ContractorCategory?>(null, "선택 안 함") }
            .Concat(Enum.GetValues<ContractorCategory>().Select(v => new Option<ContractorCategory?>(v, DisplayNames.Of(v))))
            .ToList();

    public static Option<T> Find<T>(IReadOnlyList<Option<T>> options, T value) =>
        options.FirstOrDefault(o => EqualityComparer<T>.Default.Equals(o.Value, value)) ?? options[0];
}
