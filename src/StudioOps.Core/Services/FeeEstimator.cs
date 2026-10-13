using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

/// <summary>판매처(스토어).</summary>
public enum SalesChannel
{
    Steam,
    EpicGamesStore,
    GooglePlay,
    AppStore,
    AppStoreSmallBusiness,
    Custom,
}

/// <summary>판매액에서 스토어·엔진이 가져가는 몫(참고치).</summary>
public sealed record FeeEstimate(decimal Gross, decimal StoreFee, decimal EngineRoyalty, IReadOnlyList<string> Notes)
{
    /// <summary>스토어 수수료와 엔진 로열티를 뺀 금액(세금·환불 전).</summary>
    public decimal Net => Gross - StoreFee - EngineRoyalty;
}

/// <summary>
/// 스토어 수수료와 엔진 로열티 계산기. 기준은 <see cref="CostGuide.AsOf"/>에 확인한 공개 조건입니다.
/// 판매액은 '수수료 떼기 전, 소비자가 낸 금액(부가세·환불 제외)'을 원화로 넣습니다.
/// </summary>
public static class FeeEstimator
{
    /// <summary>스팀: 게임별 누적 매출 1,000만 달러까지 30%, 5,000만 달러까지 25%, 넘는 부분 20%.</summary>
    public const decimal SteamFirstTierUsd = 10_000_000m;
    public const decimal SteamSecondTierUsd = 50_000_000m;

    /// <summary>에픽게임즈 스토어: 제품별로 해마다 첫 100만 달러는 수수료 0%, 넘는 부분 12%.</summary>
    public const decimal EpicFreeUsd = 1_000_000m;

    /// <summary>구글 플레이(한국): 해마다 첫 100만 달러 15%, 넘는 부분 30%.</summary>
    public const decimal GooglePlayReducedUsd = 1_000_000m;

    /// <summary>언리얼: 제품별 누적 총매출 100만 달러를 넘는 부분에 5%.</summary>
    public const decimal UnrealRoyaltyFreeUsd = 1_000_000m;

    public const decimal UnrealRoyaltyRate = 0.05m;

    /// <summary>Unity Personal을 쓸 수 있는 연 매출·투자 합계 상한.</summary>
    public const decimal UnityPersonalLimitUsd = 200_000m;

    public static FeeEstimate Estimate(decimal grossKrw, SalesChannel channel, GameEngine engine, decimal krwPerUsd, decimal customRate = 0m)
    {
        var gross = Math.Max(0m, grossKrw);
        var rate = krwPerUsd > 0 ? krwPerUsd : CostGuide.ReferenceKrwPerUsd;
        decimal Krw(decimal usd) => usd * rate;

        var notes = new List<string>();
        decimal storeFee;
        switch (channel)
        {
            case SalesChannel.Steam:
                storeFee = Tiered(gross, (Krw(SteamFirstTierUsd), 0.30m), (Krw(SteamSecondTierUsd), 0.25m), (decimal.MaxValue, 0.20m));
                notes.Add(L.T("스팀: 게임별 누적 매출 1,000만 달러까지 30%, 5,000만 달러까지 25%, 넘는 부분 20%. 판매액을 지금까지의 누적으로 넣으세요."));
                break;
            case SalesChannel.EpicGamesStore:
                storeFee = Math.Max(0m, gross - Krw(EpicFreeUsd)) * 0.12m;
                notes.Add(L.T("에픽게임즈 스토어: 제품별로 해마다 첫 100만 달러는 0%, 넘는 부분 12%(2025년 6월부터). 판매액을 한 해 기준으로 넣으세요."));
                break;
            case SalesChannel.GooglePlay:
                storeFee = Tiered(gross, (Krw(GooglePlayReducedUsd), 0.15m), (decimal.MaxValue, 0.30m));
                notes.Add(L.T("구글 플레이(한국): 해마다 첫 100만 달러 15%, 넘는 부분 30%. 정기 구독은 15%, 제3자 결제는 4%p 낮습니다. 2026년부터 나라별 새 요율이 차례로 적용되니 Play Console 공지를 확인하세요."));
                break;
            case SalesChannel.AppStore:
                storeFee = gross * 0.30m;
                notes.Add(L.T("앱스토어: 30%. 전년도 수익이 100만 달러 이하면 소규모 사업자 프로그램(15%)을 신청할 수 있습니다."));
                break;
            case SalesChannel.AppStoreSmallBusiness:
                storeFee = gross * 0.15m;
                notes.Add(L.T("앱스토어 소규모 사업자 프로그램: 15%(전년도 수익 100만 달러 이하일 때)."));
                break;
            default:
                storeFee = gross * Math.Clamp(customRate, 0m, 1m);
                notes.Add(L.T("직접 넣은 수수료율로 계산했습니다."));
                break;
        }

        var royalty = 0m;
        switch (engine)
        {
            case GameEngine.Unreal:
                if (channel == SalesChannel.EpicGamesStore)
                {
                    notes.Add(L.T("언리얼: 에픽게임즈 스토어 매출에는 로열티가 없습니다."));
                }
                else
                {
                    royalty = Math.Max(0m, gross - Krw(UnrealRoyaltyFreeUsd)) * UnrealRoyaltyRate;
                    notes.Add(L.T("언리얼: 제품별 누적 총매출 100만 달러를 넘는 부분에 5%(스토어 수수료 떼기 전 금액 기준, 분기마다 신고)."));
                }

                break;
            case GameEngine.Unity:
                notes.Add(gross > Krw(UnityPersonalLimitUsd)
                    ? L.T("Unity: 로열티는 없지만 연 매출·투자 합계가 20만 달러를 넘으면 Unity Pro가 필요합니다(좌석당 연 2,310달러, 2026년 가격).")
                    : L.T("Unity: 로열티 없음(2024년 9월 런타임 요금 폐지). 연 매출·투자 합계 20만 달러 이하면 Personal 무료."));
                break;
            case GameEngine.Godot:
                notes.Add(L.T("Godot: 무료(MIT 라이선스), 로열티 없음."));
                break;
            default:
                notes.Add(L.T("엔진·미들웨어 라이선스의 로열티 조건은 따로 확인하세요."));
                break;
        }

        notes.Add(L.F("환율 1달러 = {0:#,0.##}원으로 계산. 환불·세금(부가세, 해외 원천세)·환율 변동은 빼고 계산한 참고치입니다.", rate));
        return new FeeEstimate(gross, Math.Round(storeFee, 0), Math.Round(royalty, 0), notes);
    }

    /// <summary>구간별(누진) 수수료. 각 구간은 (상한, 요율)이고 상한까지의 금액에 그 요율을 적용합니다.</summary>
    private static decimal Tiered(decimal amount, params (decimal UpTo, decimal Rate)[] tiers)
    {
        var fee = 0m;
        var lower = 0m;
        foreach (var (upTo, rate) in tiers)
        {
            if (amount <= lower)
            {
                break;
            }

            var portion = Math.Min(amount, upTo) - lower;
            fee += portion * rate;
            lower = upTo;
        }

        return fee;
    }
}
