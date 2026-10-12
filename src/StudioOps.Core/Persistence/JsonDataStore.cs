using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using StudioOps.Core.Models;

namespace StudioOps.Core.Persistence;

public sealed class DataLoadException : Exception
{
    public DataLoadException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}

/// <summary>마지막으로 읽거나 쓴 뒤에 파일이 어떻게 됐는지.</summary>
public enum ExternalChange
{
    /// <summary>그대로이거나 아직 디스크에 없는 새 파일.</summary>
    None,

    /// <summary>다른 곳(다른 PC, 공유 폴더 동기화, 다른 프로그램)에서 내용이 바뀜.</summary>
    Modified,

    /// <summary>파일이 없어짐(옮기거나 지움).</summary>
    Missing,
}

/// <summary>
/// 데이터 파일 하나의 저장소.
/// <list type="bullet">
/// <item>저장은 임시 파일에 쓴 뒤 바꿔 끼우므로 도중에 꺼져도 기존 파일이 깨지지 않습니다.</item>
/// <item>파일을 연 뒤 처음 저장할 때 이전 내용을 이 PC의 백업 폴더에 남깁니다(파일마다 최근 20개).
///   공유 폴더에 둔 파일이라도 백업은 공유 폴더를 어지럽히지 않습니다.</item>
/// <item>마지막으로 읽거나 쓴 내용을 기억해 두었다가, 다른 곳에서 파일이 바뀌면 알아챕니다.</item>
/// </list>
/// </summary>
public sealed class JsonDataStore
{
    public const int MaxBackups = 20;

    public static readonly JsonSerializerOptions Options = CreateOptions();

    private static readonly string[] KnownKeys =
    {
        "format", "schemaVersion", "settings", "employees", "contractors", "orders", "cashSnapshots", "revenues", "expenses", "reminders",
    };

    private readonly bool _keepBackups;
    private bool _backedUpThisSession;
    private DiskState? _known;

    public JsonDataStore(string filePath, string backupRoot, bool keepBackups = true)
    {
        FilePath = Path.GetFullPath(filePath);
        _keepBackups = keepBackups;
        var stem = StudioFile.SafeName(Path.GetFileNameWithoutExtension(FilePath));
        BackupDirectory = Path.Combine(Path.GetFullPath(backupRoot), $"{stem}-{StudioFile.PathKey(FilePath)}");
    }

    public string FilePath { get; }

    public string FileName => Path.GetFileName(FilePath);

    public string DirectoryPath => Path.GetDirectoryName(FilePath)!;

    /// <summary>이 파일의 백업이 쌓이는 폴더(이 PC 전용).</summary>
    public string BackupDirectory { get; }

    public bool Exists => File.Exists(FilePath);

    /// <summary>
    /// 파일을 읽습니다. 파일이 없으면 빈 데이터를 돌려줍니다(아직 디스크에 없는 새 파일).
    /// <paramref name="validate"/>가 문제를 돌려주면 읽은 내용을 받아들이지 않고 DataLoadException을 던집니다.
    /// 이때는 '마지막으로 읽은 내용'도 바꾸지 않으므로, 쓸 수 없는 외부 변경을 나중에 조용히 덮어쓰지 않습니다.
    /// </summary>
    public StudioData Load(Func<StudioData, string?>? validate = null)
    {
        if (!Exists)
        {
            // 확인하며 읽을 때(파일 열기·다시 불러오기)는 없는 파일을 빈 데이터로 바꾸지 않습니다.
            if (validate is not null)
            {
                throw new DataLoadException("파일을 찾을 수 없습니다. 옮기거나 지웠을 수 있습니다.");
            }

            _known = null;
            return new StudioData();
        }

        var bytes = ReadBytes(FilePath);
        var data = Deserialize(Decode(bytes));
        if (validate?.Invoke(data) is { Length: > 0 } problem)
        {
            throw new DataLoadException(problem);
        }

        Remember(bytes);
        return data;
    }

    public void Save(StudioData data)
    {
        Directory.CreateDirectory(DirectoryPath);

        if (!_backedUpThisSession && Exists)
        {
            try
            {
                if (_keepBackups)
                {
                    BackupCurrentFile(null);
                }

                _backedUpThisSession = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 자동 백업을 못 해도 저장은 합니다(다음 저장 때 다시 백업을 시도).
            }
        }

        var bytes = Encode(data);
        WriteAtomically(FilePath, bytes);
        Remember(bytes);
    }

    /// <summary>
    /// 마지막으로 읽거나 쓴 뒤에 파일이 바뀌었는지 봅니다. 시간만 바뀌고 내용이 같으면 바뀌지 않은 것으로 봅니다.
    /// <paramref name="diskHash"/>는 바뀐 경우 지금 디스크에 있는 내용의 해시입니다.
    /// </summary>
    public ExternalChange CheckExternalChange(out string? diskHash)
    {
        diskHash = null;
        if (_known is not { } known)
        {
            return ExternalChange.None;
        }

        FileInfo info;
        try
        {
            info = new FileInfo(FilePath);
            if (!info.Exists)
            {
                return ExternalChange.Missing;
            }

            if (info.LastWriteTimeUtc == known.WriteTimeUtc && info.Length == known.Length)
            {
                return ExternalChange.None;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ExternalChange.None;
        }

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(FilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 다른 프로그램이 쓰는 중이라 읽을 수 없으면 이번에는 판단하지 않습니다.
            return ExternalChange.None;
        }

        var hash = StudioFile.Hash(bytes);
        if (hash == known.Hash)
        {
            _known = known with { WriteTimeUtc = info.LastWriteTimeUtc, Length = info.Length };
            return ExternalChange.None;
        }

        diskHash = hash;
        return ExternalChange.Modified;
    }

    public ExternalChange CheckExternalChange() => CheckExternalChange(out _);

    /// <summary>지금 파일을 바로 백업 폴더에 복사합니다(전체 교체·덮어쓰기 전에 호출). 파일이 없으면 null.</summary>
    public string? BackupNow(string? label = null) => Exists ? BackupCurrentFile(label) : null;

    /// <summary>메모리에 있는 데이터를 백업 폴더에 따로 남깁니다(파일을 다시 불러오기 전에 내 변경을 보관).</summary>
    public string BackupData(StudioData data, string label)
    {
        var target = NextBackupPath(label);
        WriteAtomically(target, Encode(data));
        PruneBackups();
        return target;
    }

    public static string Serialize(StudioData data) => JsonSerializer.Serialize(data, Options);

    public static StudioData Deserialize(string json)
    {
        EnsureStudioOpsJson(json);

        StudioData? data;
        try
        {
            data = JsonSerializer.Deserialize<StudioData>(json, Options);
        }
        catch (JsonException ex)
        {
            throw new DataLoadException($"데이터 형식이 올바르지 않습니다 ({ex.Message}).", ex);
        }

        if (data is null)
        {
            throw new DataLoadException("데이터가 비어 있습니다.");
        }

        if (data.SchemaVersion > StudioData.CurrentSchemaVersion)
        {
            throw new DataLoadException(
                $"더 새로운 버전의 앱에서 만든 파일입니다 (형식 {data.SchemaVersion}). 앱을 업데이트하세요.");
        }

        try
        {
            Normalize(data);
        }
        catch (DataLoadException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new DataLoadException($"데이터를 확인하다 문제가 생겼습니다 ({ex.Message}).", ex);
        }

        return data;
    }

    /// <summary>다른 위치의 파일을 읽기만 합니다(백업에서 되살리기 등).</summary>
    public static StudioData ReadFile(string path) => Deserialize(Decode(ReadBytes(path)));

    /// <summary>데이터를 다른 위치에 씁니다(사본 저장). 이 저장소가 여는 파일은 바뀌지 않습니다.</summary>
    public static void WriteCopy(string path, StudioData data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        WriteAtomically(Path.GetFullPath(path), Encode(data));
    }

    // ── 내부 ──────────────────────────────────────────────────────

    private readonly record struct DiskState(DateTime WriteTimeUtc, long Length, string Hash);

    private void Remember(byte[] bytes)
    {
        try
        {
            var info = new FileInfo(FilePath);
            _known = new DiskState(info.LastWriteTimeUtc, info.Length, StudioFile.Hash(bytes));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _known = new DiskState(default, -1, StudioFile.Hash(bytes));
        }
    }

    private static byte[] Encode(StudioData data) => new UTF8Encoding(false).GetBytes(Serialize(data));

    private static string Decode(byte[] bytes)
    {
        // BOM이 붙은 파일(메모장 등으로 고친 경우)도 읽습니다.
        using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static byte[] ReadBytes(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                throw new DataLoadException("파일이 없습니다. 옮기거나 지웠을 수 있습니다.");
            }

            if (info.Length > StudioFile.MaxFileBytes)
            {
                throw new DataLoadException("파일이 너무 커서 StudioOps 데이터 파일이 아닌 것 같습니다.");
            }

            return File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DataLoadException($"파일을 열 수 없습니다: {ex.Message}", ex);
        }
    }

    private static void WriteAtomically(string path, byte[] bytes)
    {
        var tempPath = path + ".tmp";
        File.WriteAllBytes(tempPath, bytes);
        File.Move(tempPath, path, overwrite: true);
    }

    private string BackupCurrentFile(string? label)
    {
        var target = NextBackupPath(label);
        File.Copy(FilePath, target);
        PruneBackups();
        return target;
    }

    private string NextBackupPath(string? label)
    {
        Directory.CreateDirectory(BackupDirectory);
        var stem = StudioFile.SafeName(Path.GetFileNameWithoutExtension(FilePath));
        var suffix = string.IsNullOrWhiteSpace(label) ? "" : "-" + StudioFile.SafeName(label);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        var target = Path.Combine(BackupDirectory, $"{stamp}{suffix} {stem}{StudioFile.Extension}");
        for (var n = 2; File.Exists(target); n++)
        {
            target = Path.Combine(BackupDirectory, $"{stamp}{suffix}-{n} {stem}{StudioFile.Extension}");
        }

        return target;
    }

    /// <summary>
    /// 오래된 백업을 지웁니다. 이 앱이 만든 이름(날짜-시각으로 시작)의 파일만 다루므로,
    /// 누가 백업 폴더에 다른 파일을 넣어 두어도 지우지 않습니다. 지우지 못한 파일은 건너뜁니다.
    /// </summary>
    private void PruneBackups()
    {
        try
        {
            var old = new DirectoryInfo(BackupDirectory)
                .GetFiles("*" + StudioFile.Extension)
                .Where(f => StudioFile.IsBackupName(f.Name))
                .OrderByDescending(f => f.Name, StringComparer.Ordinal)
                .Skip(MaxBackups);
            foreach (var file in old)
            {
                try
                {
                    file.Delete();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // 다음에 다시 시도합니다.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 백업 정리를 못 해도 저장에는 영향이 없습니다.
        }
    }

    /// <summary>
    /// StudioOps 파일인지 먼저 확인합니다. 다른 프로그램의 JSON을 열었다가 그 파일에 덮어쓰는 일을 막습니다.
    /// 'format' 표시가 없는 1.0 버전 파일은 알아볼 수 있는 항목이 하나라도 있으면 받아들입니다.
    /// </summary>
    private static void EnsureStudioOpsJson(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
        }
        catch (JsonException ex)
        {
            throw new DataLoadException($"StudioOps 데이터 파일이 아니거나 깨진 파일입니다 ({ex.Message}).", ex);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new DataLoadException("StudioOps 데이터 파일이 아닙니다.");
            }

            var recognized = false;
            foreach (var property in root.EnumerateObject())
            {
                if (string.Equals(property.Name, "format", StringComparison.OrdinalIgnoreCase)
                    && !(property.Value.ValueKind == JsonValueKind.String
                         && string.Equals(property.Value.GetString(), StudioData.FormatName, StringComparison.Ordinal)))
                {
                    throw new DataLoadException("StudioOps 데이터 파일이 아닙니다 (다른 프로그램의 파일).");
                }

                recognized |= KnownKeys.Contains(property.Name, StringComparer.OrdinalIgnoreCase);
            }

            if (!recognized)
            {
                throw new DataLoadException("StudioOps 데이터 파일이 아닙니다 (알아볼 수 있는 내용이 없습니다).");
            }
        }
    }

    private static readonly DateOnly MinDate = new(1900, 1, 1);
    private static readonly DateOnly MaxDate = new(2200, 12, 31);

    /// <summary>
    /// 오래된 파일이나 손으로 고친 파일을 정리합니다. 빈 목록·빈 항목은 채우거나 빼고,
    /// 설정값은 허용 범위로 맞추고, 계산을 깨뜨리는 값(없는 날짜, 13월, 음수 금액 등)은 거부합니다.
    /// </summary>
    private static void Normalize(StudioData data)
    {
        var problems = new List<string>();

        void CheckDate(DateOnly? date, string what)
        {
            if (date is { } d && (d < MinDate || d > MaxDate))
            {
                problems.Add($"{what}: 날짜 {d:yyyy-MM-dd}");
            }
        }

        data.Format = StudioData.FormatName;
        data.Settings ??= new StudioSettings();
        var s = data.Settings;
        s.CompanyName ??= "";
        s.OperatingDays = (s.OperatingDays ?? new List<DayOfWeek>()).Where(d => Enum.IsDefined(d)).Distinct().ToList();
        s.Holidays = (s.Holidays ?? new List<Holiday>()).Where(h => h is not null).ToList();
        foreach (var h in s.Holidays)
        {
            h.Name ??= "";
            CheckDate(h.Date, $"공휴일·휴무일 '{h.Name}'");

            // 이 필드가 없던 파일: 기본 공휴일 날짜는 법정 공휴일로 되살립니다.
            if (!h.IsStatutory && DefaultHolidays.IsBuiltIn(h.Date))
            {
                h.IsStatutory = true;
            }
        }

        CheckDate(s.FoundedDate, "사업 개시일");
        s.PayDay = Math.Clamp(s.PayDay, 1, 31);
        s.EmployerInsuranceRate = Math.Clamp(s.EmployerInsuranceRate, 0m, 1m);
        s.SeveranceAccrualRate = Math.Clamp(s.SeveranceAccrualRate, 0m, 1m);
        s.BusinessIncomeTaxRate = Math.Clamp(s.BusinessIncomeTaxRate, 0m, 1m);
        s.LocalIncomeTaxRatio = Math.Clamp(s.LocalIncomeTaxRatio, 0m, 1m);
        s.VatRate = Math.Clamp(s.VatRate, 0m, 1m);
        s.OutsourcingCostRatioThreshold = Math.Clamp(s.OutsourcingCostRatioThreshold, 0m, 1m);
        s.MinimumHourlyWage = Math.Max(0m, s.MinimumHourlyWage);
        s.DurunuriMonthlyWageLimit = Math.Max(0m, s.DurunuriMonthlyWageLimit);
        s.MinRunwayMonths = Math.Clamp(s.MinRunwayMonths, 1, 60);
        s.MinBottleneckMonths = Math.Clamp(s.MinBottleneckMonths, 0, 24);
        s.OutsourcingConsecutiveMonths = Math.Clamp(s.OutsourcingConsecutiveMonths, 1, 24);
        s.AlertWindowDays = Math.Clamp(s.AlertWindowDays, 7, 365);
        s.UnpaidAlertDays = Math.Clamp(s.UnpaidAlertDays, 0, 120);

        data.Employees = (data.Employees ?? new List<Employee>()).Where(x => x is not null).ToList();
        data.Contractors = (data.Contractors ?? new List<Contractor>()).Where(x => x is not null).ToList();
        data.Orders = (data.Orders ?? new List<WorkOrder>()).Where(x => x is not null).ToList();
        data.CashSnapshots = (data.CashSnapshots ?? new List<CashSnapshot>()).Where(x => x is not null).ToList();
        data.Revenues = (data.Revenues ?? new List<RevenueRecord>()).Where(x => x is not null).ToList();
        data.Expenses = (data.Expenses ?? new List<RecurringExpense>()).Where(x => x is not null).ToList();
        data.Reminders = (data.Reminders ?? new List<Reminder>()).Where(x => x is not null).ToList();

        foreach (var e in data.Employees)
        {
            e.Name ??= "";
            e.Role ??= "";
            e.Notes ??= "";
            var who = $"직원 '{e.Name}'";
            if (e.StartDate == default)
            {
                problems.Add($"{who}: 입사일이 없습니다");
            }

            CheckDate(e.StartDate, $"{who} 입사일");
            CheckDate(e.EndDate, $"{who} 퇴사일");
            CheckDate(e.ProbationEndDate, $"{who} 수습 종료일");
            CheckDate(e.ContractEndDate, $"{who} 계약 종료일");
            if (e.MonthlySalary < 0)
            {
                problems.Add($"{who}: 월 급여가 음수입니다");
            }
        }

        foreach (var c in data.Contractors)
        {
            c.WorkerStatusFlags = (c.WorkerStatusFlags ?? new List<string>()).Where(f => !string.IsNullOrWhiteSpace(f)).ToList();
            c.Name ??= "";
            c.Contact ??= "";
            c.ContractFilePath ??= "";
            c.Notes ??= "";
            CheckDate(c.ContractSignedDate, $"외주처 '{c.Name}' 계약일");
        }

        foreach (var o in data.Orders)
        {
            o.Title ??= "";
            o.Notes ??= "";
            var what = $"발주 '{o.Title}'";
            if (o.OrderDate == default)
            {
                problems.Add($"{what}: 발주일이 없습니다");
            }

            CheckDate(o.OrderDate, $"{what} 발주일");
            CheckDate(o.DueDate, $"{what} 마감일");
            CheckDate(o.AcceptedDate, $"{what} 검수일");
            CheckDate(o.PaidDate, $"{what} 지급일");
            if (o.Amount < 0)
            {
                problems.Add($"{what}: 금액이 음수입니다");
            }

            if (o.Payment is { } p && (p.Kind is { } kind && !Enum.IsDefined(kind)))
            {
                p.Kind = null;
            }
        }

        foreach (var c in data.CashSnapshots)
        {
            c.Note ??= "";
            CheckDate(c.Date, "현금 잔고 기록");
        }

        foreach (var r in data.Revenues)
        {
            r.Source ??= "";
            r.Note ??= "";
            if (r.Year is < 2000 or > 2100 || r.Month is < 1 or > 12)
            {
                problems.Add($"매출 기록 '{r.Source}': 연·월이 올바르지 않습니다 ({r.Year}-{r.Month})");
            }
        }

        foreach (var x in data.Expenses)
        {
            x.Name ??= "";
            x.Note ??= "";
        }

        foreach (var r in data.Reminders)
        {
            r.Title ??= "";
            r.Note ??= "";
            CheckDate(r.Date, $"메모 '{r.Title}'");
        }

        if (problems.Count > 0)
        {
            var shown = string.Join(Environment.NewLine, problems.Take(8).Select(p => "· " + p));
            var more = problems.Count > 8 ? $"{Environment.NewLine}· 외 {problems.Count - 8}건" : "";
            throw new DataLoadException($"데이터에 쓸 수 없는 값이 있습니다.{Environment.NewLine}{shown}{more}");
        }

        data.SchemaVersion = StudioData.CurrentSchemaVersion;
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            // 한글을 \uXXXX로 바꾸지 않고 그대로 저장(직접 열어 봐도 읽을 수 있게).
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
