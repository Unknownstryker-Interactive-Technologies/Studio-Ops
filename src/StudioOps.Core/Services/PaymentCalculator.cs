using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

/// <summary>
/// 외주 지급액 계산.
/// <list type="bullet">
/// <item>개인(인적용역 사업소득): 소득세 3%, 지방소득세는 소득세의 10%. 각각 10원 미만 절사.</item>
/// <item>사업자: 공급가액에 부가세(10%, 원 미만 절사)를 더해 지급.</item>
/// <item>해외: 조세조약에 따라 다르므로 자동 계산하지 않습니다.</item>
/// </list>
/// 소액부징수 같은 예외는 반영하지 않습니다.
/// </summary>
public static class PaymentCalculator
{
    /// <summary>10원 미만 절사(원천징수 세액 끝수 처리).</summary>
    public static decimal TruncateTo10Won(decimal amount) =>
        amount <= 0 ? 0 : Math.Floor(amount / 10m) * 10m;

    public static PaymentBreakdown Calculate(decimal gross, ContractorKind kind, bool vatApplicable, StudioSettings settings)
    {
        if (gross < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(gross), L.T("금액은 0 이상이어야 합니다."));
        }

        switch (kind)
        {
            case ContractorKind.Individual:
            {
                var incomeTax = TruncateTo10Won(gross * settings.BusinessIncomeTaxRate);
                var localTax = TruncateTo10Won(incomeTax * settings.LocalIncomeTaxRatio);
                return new PaymentBreakdown
                {
                    Kind = kind,
                    Gross = gross,
                    IncomeTax = incomeTax,
                    LocalIncomeTax = localTax,
                    NetPayable = gross - incomeTax - localTax,
                };
            }

            case ContractorKind.Business:
            {
                var vat = vatApplicable ? Math.Floor(gross * settings.VatRate) : 0m;
                return new PaymentBreakdown
                {
                    Kind = kind,
                    Gross = gross,
                    Vat = vat,
                    NetPayable = gross + vat,
                };
            }

            default:
                return new PaymentBreakdown { Kind = kind, Gross = gross, NetPayable = gross };
        }
    }

    public static PaymentBreakdown Calculate(WorkOrder order, Contractor contractor, StudioSettings settings) =>
        Calculate(order.Amount, contractor.Kind, contractor.VatApplicable, settings);

    /// <summary>
    /// 지급 내역: 지급할 때 기록해 둔 값이 있으면 그것을(유형이 비어 있으면 외주처에서 채움),
    /// 없으면 지금 외주처 정보로 계산합니다. 외주처도 기록도 없으면 null.
    /// </summary>
    public static PaymentBreakdown? Resolve(WorkOrder order, StudioData data)
    {
        var contractor = data.FindContractor(order.ContractorId);
        if (order.Payment is { } recorded)
        {
            if (recorded.Kind is null && contractor is not null)
            {
                return new PaymentBreakdown
                {
                    Kind = contractor.Kind,
                    Gross = recorded.Gross,
                    IncomeTax = recorded.IncomeTax,
                    LocalIncomeTax = recorded.LocalIncomeTax,
                    Vat = recorded.Vat,
                    NetPayable = recorded.NetPayable,
                };
            }

            return recorded;
        }

        return contractor is null ? null : Calculate(order, contractor, data.Settings);
    }
}
