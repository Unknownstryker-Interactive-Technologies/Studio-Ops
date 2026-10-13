using StudioOps.Core.Models;
using StudioOps.Core.Services;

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
    private static readonly PerLanguage<IReadOnlyList<Option<EmploymentType>>> EmploymentTypesByLanguage = new(() =>
        Enum.GetValues<EmploymentType>().Select(v => new Option<EmploymentType>(v, DisplayNames.Of(v))).ToList());

    public static IReadOnlyList<Option<EmploymentType>> EmploymentTypes => EmploymentTypesByLanguage.Value;

    private static readonly PerLanguage<IReadOnlyList<Option<ContractorCategory>>> ContractorCategoriesByLanguage = new(() =>
        Enum.GetValues<ContractorCategory>().Select(v => new Option<ContractorCategory>(v, DisplayNames.Of(v))).ToList());

    public static IReadOnlyList<Option<ContractorCategory>> ContractorCategories => ContractorCategoriesByLanguage.Value;

    private static readonly PerLanguage<IReadOnlyList<Option<ContractorKind>>> ContractorKindsByLanguage = new(() =>
        Enum.GetValues<ContractorKind>().Select(v => new Option<ContractorKind>(v, DisplayNames.Of(v))).ToList());

    public static IReadOnlyList<Option<ContractorKind>> ContractorKinds => ContractorKindsByLanguage.Value;

    private static readonly PerLanguage<IReadOnlyList<Option<OrderStatus>>> OrderStatusesByLanguage = new(() =>
        Enum.GetValues<OrderStatus>().Select(v => new Option<OrderStatus>(v, DisplayNames.Of(v))).ToList());

    public static IReadOnlyList<Option<OrderStatus>> OrderStatuses => OrderStatusesByLanguage.Value;

    private static readonly PerLanguage<IReadOnlyList<Option<ExpenseCategory>>> ExpenseCategoriesByLanguage = new(() =>
        new[]
        {
            ExpenseCategory.Assets, ExpenseCategory.Engine, ExpenseCategory.Software, ExpenseCategory.AiAndCloud, ExpenseCategory.Hardware,
            ExpenseCategory.Platform, ExpenseCategory.Marketing, ExpenseCategory.Legal,
            ExpenseCategory.Server, ExpenseCategory.LiveOps, ExpenseCategory.StoreFees,
            ExpenseCategory.Rent, ExpenseCategory.Tax, ExpenseCategory.Other,
        }
        .Select(v => new Option<ExpenseCategory>(v, DisplayNames.Of(v)))
        .ToList());

    /// <summary>비용 종류. 개발 도구 → 출시·홍보 → 출시 후 운영 → 회사 공통 순서.</summary>
    public static IReadOnlyList<Option<ExpenseCategory>> ExpenseCategories => ExpenseCategoriesByLanguage.Value;

    private static readonly PerLanguage<IReadOnlyList<Option<ProjectStage>>> ProjectStagesByLanguage = new(() =>
        Enum.GetValues<ProjectStage>().Select(v => new Option<ProjectStage>(v, DisplayNames.Of(v))).ToList());

    public static IReadOnlyList<Option<ProjectStage>> ProjectStages => ProjectStagesByLanguage.Value;

    private static readonly PerLanguage<IReadOnlyList<Option<GameEngine>>> EnginesByLanguage = new(() =>
        Enum.GetValues<GameEngine>().Select(v => new Option<GameEngine>(v, DisplayNames.Of(v))).ToList());

    public static IReadOnlyList<Option<GameEngine>> Engines => EnginesByLanguage.Value;

    private static readonly PerLanguage<IReadOnlyList<Option<FundingKind>>> FundingKindsByLanguage = new(() =>
        Enum.GetValues<FundingKind>().Select(v => new Option<FundingKind>(v, DisplayNames.Of(v))).ToList());

    public static IReadOnlyList<Option<FundingKind>> FundingKinds => FundingKindsByLanguage.Value;

    private static readonly PerLanguage<IReadOnlyList<Option<GearKind>>> GearKindsByLanguage = new(() =>
        Enum.GetValues<GearKind>().Select(v => new Option<GearKind>(v, DisplayNames.Of(v))).ToList());

    public static IReadOnlyList<Option<GearKind>> GearKinds => GearKindsByLanguage.Value;

    private static readonly PerLanguage<IReadOnlyList<Option<WorkStatus>>> WorkStatusesByLanguage = new(() =>
        Enum.GetValues<WorkStatus>().Select(v => new Option<WorkStatus>(v, DisplayNames.Of(v))).ToList());

    public static IReadOnlyList<Option<WorkStatus>> WorkStatuses => WorkStatusesByLanguage.Value;

    private static readonly PerLanguage<IReadOnlyList<Option<SalesChannel>>> SalesChannelsByLanguage = new(() =>
        new[]
    {
        new Option<SalesChannel>(SalesChannel.Steam, "Steam"),
        new Option<SalesChannel>(SalesChannel.EpicGamesStore, L.T("에픽게임즈 스토어")),
        new Option<SalesChannel>(SalesChannel.GooglePlay, L.T("구글 플레이")),
        new Option<SalesChannel>(SalesChannel.AppStore, L.T("앱스토어")),
        new Option<SalesChannel>(SalesChannel.AppStoreSmallBusiness, L.T("앱스토어 (소규모 사업자 15%)")),
        new Option<SalesChannel>(SalesChannel.Custom, L.T("직접 입력 (수수료율)")),
    });

    public static IReadOnlyList<Option<SalesChannel>> SalesChannels => SalesChannelsByLanguage.Value;

    private static readonly PerLanguage<IReadOnlyList<Option<ContractorCategory?>>> OptionalCategoriesByLanguage = new(() =>
        new[] { new Option<ContractorCategory?>(null, L.T("선택 안 함")) }
            .Concat(Enum.GetValues<ContractorCategory>().Select(v => new Option<ContractorCategory?>(v, DisplayNames.Of(v))))
            .ToList());

    /// <summary>채용 판단의 '관련 외주 분야'. 첫 항목은 선택 안 함(null).</summary>
    public static IReadOnlyList<Option<ContractorCategory?>> OptionalCategories => OptionalCategoriesByLanguage.Value;

    public static Option<T> Find<T>(IReadOnlyList<Option<T>> options, T value) =>
        options.FirstOrDefault(o => EqualityComparer<T>.Default.Equals(o.Value, value)) ?? options[0];
}
