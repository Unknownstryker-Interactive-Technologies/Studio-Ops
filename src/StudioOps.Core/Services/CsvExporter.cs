using System.Globalization;
using System.Text;
using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

/// <summary>
/// 세무대리인에게 넘길 CSV를 만듭니다. 주민등록번호는 앱에 저장하지 않으므로
/// 세무대리인에게 따로 안전한 방법으로 전달하세요.
/// </summary>
public static class CsvExporter
{
    /// <summary>엑셀에서 한글이 깨지지 않도록 BOM이 붙은 UTF-8.</summary>
    public static readonly Encoding FileEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    public static string PaymentsForMonth(StudioData data, YearMonth month)
    {
        var sb = new StringBuilder();
        AppendRow(sb, L.T("지급일"), L.T("외주처"), L.T("유형"), L.T("분야"), L.T("작업"), L.T("지급액(세전·공급가액)"), L.T("소득세"), L.T("지방소득세"), L.T("부가세"), L.T("실지급액"));

        foreach (var row in PaidOrders(data, month))
        {
            AppendRow(
                sb,
                row.Order.PaidDate!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Text(row.Contractor?.Name ?? L.T("(삭제된 외주처)")),
                row.Payment.Kind is { } kind ? DisplayNames.Short(kind) : "",
                row.Contractor is null ? "" : DisplayNames.Of(row.Contractor.Category),
                Text(row.Order.Title),
                Number(row.Payment.Gross),
                Number(row.Payment.IncomeTax),
                Number(row.Payment.LocalIncomeTax),
                Number(row.Payment.Vat),
                Number(row.Payment.NetPayable));
        }

        return sb.ToString();
    }

    public sealed record PaidOrderRow(WorkOrder Order, Contractor? Contractor, PaymentBreakdown Payment);

    /// <summary>해당 월에 지급 완료한 발주(지급일 순).</summary>
    public static IReadOnlyList<PaidOrderRow> PaidOrders(StudioData data, YearMonth month)
    {
        return data.Orders
            .Where(o => o.Status == OrderStatus.Paid && o.PaidDate is { } d && month.Contains(d))
            .OrderBy(o => o.PaidDate)
            .Select(o => new PaidOrderRow(
                o,
                data.FindContractor(o.ContractorId),
                PaymentCalculator.Resolve(o, data) ?? new PaymentBreakdown { Gross = o.Amount, NetPayable = o.Amount }))
            .ToList();
    }

    /// <summary>
    /// 사람이 입력한 글자. 엑셀이 수식으로 해석할 수 있는 첫 글자(=, +, -, @)는 앞에 '를 붙여 막습니다.
    /// </summary>
    public static string Text(string? value)
    {
        var v = value ?? "";
        if (v.Length > 0 && v[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            v = "'" + v;
        }

        return v;
    }

    public static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Escape(string field)
    {
        if (field.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0)
        {
            return field;
        }

        return "\"" + field.Replace("\"", "\"\"") + "\"";
    }

    private static void AppendRow(StringBuilder sb, params string[] fields)
    {
        sb.Append(string.Join(",", fields.Select(Escape)));
        sb.Append("\r\n");
    }
}
