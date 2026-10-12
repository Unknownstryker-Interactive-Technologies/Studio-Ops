using System.Collections.ObjectModel;
using StudioOps.Core.Models;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

/// <summary>시작하기 체크리스트의 한 단계. 데이터를 보고 끝났는지 자동으로 표시합니다.</summary>
public sealed class TutorialStep
{
    public TutorialStep(int number, string title, string description, string status, bool isDone, bool isOptional, string target, string buttonText)
    {
        Number = number;
        Title = title;
        Description = description;
        Status = status;
        IsDone = isDone;
        IsOptional = isOptional;
        Target = target;
        ButtonText = buttonText;
    }

    public int Number { get; }
    public string Title { get; }
    public string Description { get; }
    public string Status { get; }
    public bool IsDone { get; }
    public bool IsOptional { get; }

    /// <summary>이동할 화면 키(MainViewModel.Navigate에 넘김).</summary>
    public string Target { get; }

    public string ButtonText { get; }

    public string BadgeText => IsOptional ? "선택" : "필수";
}

/// <summary>매달 할 일 한 줄.</summary>
public sealed class RoutineItem
{
    public RoutineItem(string when, string title, string detail, string target, string buttonText)
    {
        When = when;
        Title = title;
        Detail = detail;
        Target = target;
        ButtonText = buttonText;
    }

    public string When { get; }
    public string Title { get; }
    public string Detail { get; }
    public string Target { get; }
    public string ButtonText { get; }
}

/// <summary>화면 하나의 안내.</summary>
public sealed class ScreenGuide
{
    public ScreenGuide(string title, string glyph, string summary, string target, IReadOnlyList<string> points, IReadOnlyList<string>? flow = null)
    {
        Title = title;
        Glyph = glyph;
        Summary = summary;
        Target = target;
        Points = points;
        Flow = flow ?? Array.Empty<string>();
    }

    public string Title { get; }
    public string Glyph { get; }
    public string Summary { get; }
    public string Target { get; }
    public IReadOnlyList<string> Points { get; }

    /// <summary>순서가 있는 흐름(예: 발주 → 제출 → 검수 → 지급). 없으면 빈 목록.</summary>
    public IReadOnlyList<string> Flow { get; }

    public bool HasFlow => Flow.Count > 0;
}

/// <summary>제목과 설명 한 쌍(파일·공유 안내, 용어).</summary>
public sealed class GuideNote
{
    public GuideNote(string title, string body)
    {
        Title = title;
        Body = body;
    }

    public string Title { get; }
    public string Body { get; }
}

/// <summary>사용법 화면: 처음 설정 체크리스트, 매달 할 일, 화면별 안내, 파일·공유, 용어.</summary>
public sealed class TutorialViewModel : PageViewModel
{
    public const int TabStart = 0;
    public const int TabMonthly = 1;
    public const int TabScreens = 2;
    public const int TabFile = 3;
    public const int TabTerms = 4;

    private int _selectedTab;

    public TutorialViewModel(StudioSession session) : base(session)
    {
        OpenExampleCommand = new RelayCommand(() => Session.OpenExample());
    }

    public override string Title => "사용법";

    public override string Subtitle => "처음 쓰는 순서와 매달 할 일, 화면별 사용법";

    public int SelectedTab
    {
        get => _selectedTab;
        set
        {
            // 화면을 떠날 때 WPF가 -1을 보내도 마지막 탭을 기억합니다.
            if (value >= 0)
            {
                SetProperty(ref _selectedTab, value);
            }
        }
    }

    public RelayCommand OpenExampleCommand { get; }

    // ── 처음 설정 ──────────────────────────────────────────────────

    public ObservableCollection<TutorialStep> Steps { get; } = new();

    public int RequiredTotal => Steps.Count(s => !s.IsOptional);

    public int RequiredDone => Steps.Count(s => !s.IsOptional && s.IsDone);

    public bool AllRequiredDone => RequiredTotal > 0 && RequiredDone == RequiredTotal;

    /// <summary>진행 막대(0~1).</summary>
    public double Progress => RequiredTotal == 0 ? 0 : (double)RequiredDone / RequiredTotal;

    public string ProgressText => AllRequiredDone
        ? $"필수 {RequiredTotal}단계를 모두 마쳤습니다. 이제 평소에는 대시보드를 보면 됩니다."
        : $"필수 {RequiredTotal}단계 중 {RequiredDone}단계 완료";

    public TutorialStep? NextStep => Steps.FirstOrDefault(s => !s.IsOptional && !s.IsDone);

    public bool HasNextStep => NextStep is not null;

    public string NextStepText => NextStep is { } next ? $"다음 할 일: {next.Title}" : "";

    public string WelcomeText
    {
        get
        {
            if (IsExample)
            {
                return "지금은 예시 파일을 보고 있습니다. 화면을 둘러본 뒤 [내 파일로 돌아가기]를 누르세요. 예시에서 바꾼 내용은 예시 파일에만 저장됩니다.";
            }

            return Session.Data.IsEmpty && string.IsNullOrWhiteSpace(Session.Settings.CompanyName)
                ? $"이 파일({FileName})은 아직 비어 있습니다. 아래 순서대로 넣으면 대시보드, 채용 판단, 신고 일정이 자동으로 계산됩니다. 입력한 내용은 바로 이 파일에 저장됩니다."
                : $"입력한 내용은 {FileName} 파일에 바로 저장됩니다. 끝난 단계에는 자동으로 체크 표시가 붙습니다.";
        }
    }

    public string FileName => Session.FileName;

    public string FilePath => Session.DataFilePath;

    public bool IsExample => Session.IsExampleFile;

    // ── 매달 할 일 ─────────────────────────────────────────────────

    public ObservableCollection<RoutineItem> Routine { get; } = new();

    // ── 화면별 안내·파일·용어(고정 내용) ──────────────────────────────

    public IReadOnlyList<ScreenGuide> Screens { get; } = BuildScreens();

    public IReadOnlyList<GuideNote> FileNotes { get; } = BuildFileNotes();

    public IReadOnlyList<GuideNote> Terms { get; } = BuildTerms();

    /// <summary>카드를 두 열로 나눈 것(길이가 다른 카드가 빈칸 없이 쌓이도록 열마다 따로 쌓음).</summary>
    public IReadOnlyList<IReadOnlyList<ScreenGuide>> ScreenColumns => TwoColumns(Screens);

    public IReadOnlyList<IReadOnlyList<GuideNote>> FileNoteColumns => TwoColumns(FileNotes);

    public IReadOnlyList<IReadOnlyList<GuideNote>> TermColumns => TwoColumns(Terms);

    public override void ShowSection(string section)
    {
        SelectedTab = section switch
        {
            "monthly" => TabMonthly,
            "screens" => TabScreens,
            "file" => TabFile,
            "terms" => TabTerms,
            _ => TabStart,
        };
    }

    public override void Refresh()
    {
        BuildSteps();
        BuildRoutine();
        OnPropertiesChanged(
            nameof(RequiredTotal), nameof(RequiredDone), nameof(AllRequiredDone), nameof(Progress), nameof(ProgressText),
            nameof(NextStep), nameof(HasNextStep), nameof(NextStepText), nameof(WelcomeText),
            nameof(FileName), nameof(FilePath), nameof(IsExample));
    }

    private static IReadOnlyList<IReadOnlyList<T>> TwoColumns<T>(IReadOnlyList<T> items) => new[]
    {
        items.Where((_, i) => i % 2 == 0).ToList(),
        (IReadOnlyList<T>)items.Where((_, i) => i % 2 == 1).ToList(),
    };

    private void BuildSteps()
    {
        var d = Session.Data;
        var s = d.Settings;
        var today = Session.Today;
        Steps.Clear();

        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(s.CompanyName))
        {
            missing.Add("회사 이름");
        }

        if (s.FoundedDate is null)
        {
            missing.Add("사업 개시일");
        }

        Steps.Add(new TutorialStep(
            1,
            "회사 정보 넣기",
            "[설정]에서 회사 이름, 사업 개시일, 급여일, 영업 요일을 넣고 [설정 저장]을 누르세요. " +
            "사업 개시일은 상시근로자 수(5인 기준) 계산에, 급여일은 급여·4대보험 일정에 쓰입니다.",
            missing.Count == 0
                ? $"{s.CompanyName} · 사업 개시일 {Fmt.Date(s.FoundedDate)} · 급여일 매월 {s.PayDay}일"
                : "아직 비어 있음: " + string.Join(", ", missing),
            missing.Count == 0,
            false,
            "settings",
            "설정 열기"));

        var latestCash = d.CashSnapshots.Count == 0 ? null : d.LatestCash(today) ?? d.CashSnapshots.MaxBy(c => c.Date);
        Steps.Add(new TutorialStep(
            2,
            "현금 잔고 기록",
            "[자금]에서 통장 잔고 합계를 날짜와 함께 기록하세요. 런웨이(매출 없이 몇 개월 버틸 수 있는지)의 출발점입니다. " +
            "한 달에 한 번 새로 기록하면 됩니다.",
            latestCash is null ? "아직 기록이 없습니다" : $"마지막 기록 {Fmt.Date(latestCash.Date)} · {Fmt.Money(latestCash.Balance)}",
            latestCash is not null,
            false,
            "finance",
            "자금 열기"));

        var activeExpenses = d.Expenses.Where(e => e.Active).ToList();
        Steps.Add(new TutorialStep(
            3,
            "매달 나가는 고정비 등록",
            "사무실 임대료, 구독료, 세무 기장료처럼 매달 나가는 돈을 [자금 > 매월 나가는 고정비]에 넣으세요. " +
            "인건비와 외주비는 따로 넣지 않아도 자동으로 더해집니다.",
            d.Expenses.Count == 0 ? "아직 없습니다" : $"{d.Expenses.Count}개 · 사용 중인 항목 월 {Fmt.Money(activeExpenses.Sum(e => e.MonthlyAmount))}",
            d.Expenses.Count > 0,
            false,
            "finance",
            "자금 열기"));

        var employed = d.Employees.Count(e => e.IsEmployedOn(today));
        Steps.Add(new TutorialStep(
            4,
            "직원 등록",
            "근로계약을 맺은 직원만 [인력]에서 [+ 새 직원]으로 넣습니다. 대표(사업주)는 넣지 않습니다. " +
            "퇴사하면 지우지 말고 퇴사일을 넣으세요. 직원이 없으면 건너뛰세요.",
            d.Employees.Count == 0 ? "직원이 없으면 건너뛰세요" : $"재직 {employed}명 (등록 {d.Employees.Count}명)",
            d.Employees.Count > 0,
            true,
            "staff",
            "인력 열기"));

        Steps.Add(new TutorialStep(
            5,
            "외주처 등록과 계약서 점검",
            "외주를 쓰면 [외주 > 외주처]에 개인(3.3%)·사업자·해외로 나눠 넣고, 계약서와 2차적저작물작성권, 근로자성 체크리스트를 점검하세요. " +
            "일을 맡기면 [발주·지급] 탭에 발주를 기록합니다.",
            d.Contractors.Count == 0 ? "외주를 쓰지 않으면 건너뛰세요" : $"외주처 {d.Contractors.Count}곳 · 발주 {d.Orders.Count}건",
            d.Contractors.Count > 0,
            true,
            "contractors",
            "외주 열기"));

        var lastRevenue = d.Revenues.Count == 0 ? (YearMonth?)null : d.Revenues.Max(r => r.Period);
        Steps.Add(new TutorialStep(
            6,
            "월 매출 기록",
            "매출이 생기면 달마다 실제 입금액(플랫폼 수수료를 뺀 금액)을 [자금 > 월 매출 기록]에 넣으세요. " +
            "'보수적 매출' 런웨이 계산에 쓰입니다. 출시 전이면 건너뛰세요.",
            lastRevenue is { } m ? $"{d.Revenues.Select(r => r.Period).Distinct().Count()}개월 기록 · 최근 {m}" : "출시 전이면 건너뛰세요",
            lastRevenue is not null,
            true,
            "finance",
            "자금 열기"));
    }

    private void BuildRoutine()
    {
        var payDay = Session.Settings.PayDay;
        Routine.Clear();

        var dated = new List<(int Day, RoutineItem Item)>
        {
            (1, new RoutineItem(
                "월초",
                "현금 잔고와 지난달 매출 기록",
                "통장 잔고를 [자금]에 기록하고 지난달 입금된 매출을 넣습니다. 대시보드의 런웨이가 이 숫자로 계산됩니다.",
                "finance",
                "자금")),
            (10, new RoutineItem(
                "10일",
                "원천세 신고·납부, 4대보험료 납부",
                "지난달 외주(3.3%)와 급여에서 뗀 세금을 신고·납부합니다(반기별 납부 승인을 받았으면 7월·1월). " +
                "날짜는 [일정·신고]에 자동으로 나오고, 주말·공휴일이면 다음 영업일로 계산합니다.",
                "compliance",
                "일정·신고")),
            (payDay, new RoutineItem(
                $"{payDay}일",
                "급여 지급과 임금명세서",
                "급여 계산과 4대보험 신고는 세무대행이나 급여 프로그램에서 합니다. 이 앱은 날짜와 대상 인원을 알려 줍니다. 급여일은 [설정]에서 바꿉니다.",
                "compliance",
                "일정·신고")),
            (31, new RoutineItem(
                "말일",
                "사업소득 간이지급명세서 제출",
                "지난달 3.3% 외주 지급분을 냅니다. [외주 > 월별 지급 내역]에서 CSV로 저장해 세무대리인에게 보내세요.",
                "contractors:payments",
                "월별 지급 내역")),
        };

        foreach (var (_, item) in dated.OrderBy(x => x.Day))
        {
            Routine.Add(item);
        }

        Routine.Add(new RoutineItem(
            "수시",
            "외주 결과물을 받으면 검수·지급 처리",
            "[외주 > 발주·지급]에서 발주를 고르고 [검수 완료 (오늘)], [지급 완료 (오늘)]을 차례로 누르면 원천징수와 실제 이체할 금액을 계산해 기록합니다.",
            "contractors:orders",
            "발주·지급"));
        Routine.Add(new RoutineItem(
            "수시",
            "대시보드 점검과 AI 상담",
            "점검 알림(5인 기준, 근로자성, 계약서, 런웨이, 미지급)을 확인하세요. [AI 상담용 요약 복사]는 사람 이름 없이 숫자만 복사하므로 LLM에 붙여 넣고 계획을 상담할 수 있습니다.",
            "dashboard",
            "대시보드"));
        Routine.Add(new RoutineItem(
            "채용 전",
            "채용 판단 세 가지 조건 점검",
            "정규직을 늘리기 전에 [채용 판단]에서 런웨이, 병목의 반복, 외주비 조건을 실제 데이터로 확인하세요.",
            "hiring",
            "채용 판단"));
    }

    private static IReadOnlyList<ScreenGuide> BuildScreens() => new[]
    {
        new ScreenGuide(
            "대시보드", "", "오늘 챙길 숫자와 일", "dashboard",
            new[]
            {
                "현금, 월 소진액, 런웨이(매출 0 가정·보수적 매출), 상시근로자 수, 이번 달 외주 지급을 카드로 보여 줍니다.",
                "점검 알림: 5인 이상 판정, 근로자성 '높음' 외주, 계약서 미비, 짧은 런웨이, 마감 지난 외주, 검수 후 미지급.",
                "앞으로 2주 안의 신고·납부 기한과 할 일을 보여 줍니다.",
                "[AI 상담용 요약 복사]는 사람 이름 없이 숫자와 건수만 복사합니다.",
            }),
        new ScreenGuide(
            "인력", "", "직원과 5인 기준", "staff",
            new[]
            {
                "직원마다 회사 부담 총비용(급여 + 사업주 4대보험 + 퇴직금 적립)을 계산합니다.",
                "상시근로자 수를 근로기준법 시행령 제7조의2대로 계산하고, 가동일마다 인원을 칸으로 보여 줍니다.",
                "근로자처럼 일하는 외주까지 넣으면 몇 명이 되는지 바로 볼 수 있습니다.",
                "주 40시간 기준 최저임금보다 낮은 월 급여는 경고합니다.",
            }),
        new ScreenGuide(
            "외주", "", "외주처 · 발주 · 지급", "contractors",
            new[]
            {
                "외주처 탭: 개인(사업소득 3.3%)·사업자(세금계산서)·해외로 나누고, 계약서·권리·근로자성을 점검합니다.",
                "발주·지급 탭: 결과물 단위로 발주를 기록하고 상태를 바꿉니다. 지급 완료로 바꿀 때 세금을 계산해 기록합니다.",
                "월별 지급 내역 탭: 달마다 지급액과 원천징수 합계, 신고 기한을 보고 CSV로 저장합니다.",
                "지급 기록이 있는 외주처는 지우지 말고 '보관'하세요.",
            },
            new[] { "발주", "제출", "검수 완료", "지급 완료" }),
        new ScreenGuide(
            "채용 판단", "", "정규직을 늘려도 되는지", "hiring",
            new[]
            {
                "직무, 월 급여, 관련 외주 분야, 병목이 이어진 개월 수를 넣고 [점검하기]를 누르세요.",
                "① 채용 후에도 매출 0 가정으로 기준 개월 수를 버틸 현금 ② 같은 병목의 반복 ③ 그 직무 외주비가 정규직 총비용의 기준 비율 이상인 달의 연속 — 세 가지를 판정합니다.",
                "기준값은 [설정 > 채용 판단·알림 기준]에서 바꿉니다.",
            }),
        new ScreenGuide(
            "자금", "", "현금 · 매출 · 고정비", "finance",
            new[]
            {
                "현금 잔고는 날짜별로 쌓이고, 가장 최근 기록으로 계산합니다.",
                "월 소진액 = 인건비 총비용 + 사용 중인 고정비 + 최근 6개월 외주비 평균.",
                "보수적 런웨이는 최근 12개월 중 가장 낮은 달의 매출을 반영합니다.",
                "고정비를 잠시 멈췄다면 지우지 말고 '사용 중'을 끄세요.",
            }),
        new ScreenGuide(
            "일정·신고", "", "신고·납부 기한과 할 일", "compliance",
            new[]
            {
                "원천세, 간이지급명세서, 4대보험료, 급여일, 수습·계약 종료, 근속 1년, 외주 마감을 데이터에서 자동으로 만듭니다.",
                "기한이 토·일요일이나 법정 공휴일이면 다음 영업일로 계산합니다. 회사 휴무일은 기한을 미루지 않습니다.",
                "직접 챙길 일은 오른쪽 '내 할 일'에 추가하세요.",
            }),
        new ScreenGuide(
            "파일", "", "열기 · 저장 · 공유 · 백업", "file",
            new[]
            {
                "새 파일, 열기, 다른 이름으로 저장, 사본 저장(공유용), 최근 파일 목록이 있습니다.",
                "실수로 지웠다면 [백업에서 되살리기]로 이전 내용을 되돌립니다.",
                "단축키: Ctrl+N 새 파일, Ctrl+O 열기, Ctrl+Shift+S 다른 이름으로 저장. 파일을 창에 끌어다 놓아도 열립니다.",
            }),
        new ScreenGuide(
            "설정", "", "회사 정보 · 요율 · 기준", "settings",
            new[]
            {
                "회사 이름, 사업 개시일, 급여일, 영업 요일을 넣습니다.",
                "요율(사업주 4대보험, 퇴직금 적립, 원천징수, 부가세, 최저임금)의 기본값은 2026년 기준 참고치입니다.",
                "공휴일과 회사 휴무일을 나눠 관리합니다. 기본 공휴일은 2026–2027년이니 그 뒤는 직접 추가하세요.",
            }),
    };

    private static IReadOnlyList<GuideNote> BuildFileNotes() => new[]
    {
        new GuideNote(
            "파일 하나에 전부 들어 있습니다",
            "직원, 외주처, 발주, 현금·매출·고정비, 설정까지 모두 .studioops 파일 하나에 들어 있습니다. 바꾼 내용은 바로 그 파일에 자동 저장되므로 따로 저장할 필요가 없습니다."),
        new GuideNote(
            "다른 사람에게 보내기",
            "[파일 > 사본 저장]으로 공유용 파일을 만들어 메일·메신저·USB로 보내세요. 받는 사람은 [파일 > 열기]로 엽니다. 지금 쓰는 파일은 그대로입니다."),
        new GuideNote(
            "다른 PC에서 이어서 쓰기",
            "파일을 그 PC로 복사한 뒤 StudioOps에서 [열기]로 여세요. 다음부터는 앱을 켜면 마지막으로 쓴 파일이 자동으로 열립니다."),
        new GuideNote(
            "공유 폴더(OneDrive·Google Drive 등)에 두고 함께 쓰기",
            "함께 쓸 수 있지만 두 사람이 동시에 고치지는 마세요. 다른 곳에서 파일이 바뀌면 알려 드리고, 어느 쪽을 남길지 묻습니다. 남기지 않은 쪽도 백업 폴더에 보관합니다."),
        new GuideNote(
            "백업",
            "파일을 연 뒤 처음 저장할 때 이전 내용을 이 PC의 백업 폴더에 남깁니다(파일마다 최근 20개). 공유 폴더는 어지럽히지 않습니다. [파일 > 백업에서 되살리기]로 되돌릴 수 있습니다."),
        new GuideNote(
            "보낼 때 주의",
            "급여, 외주 금액, 연락처가 들어 있으니 필요한 사람에게만 보내세요. 주민등록번호는 저장하지 않습니다. 숫자만 나누려면 대시보드의 [AI 상담용 요약 복사]를 쓰세요."),
    };

    private static IReadOnlyList<GuideNote> BuildTerms() => new[]
    {
        new GuideNote(
            "상시근로자 수 (5인 기준)",
            "기준일 전 1개월 동안 가동일마다 일한 근로자 수를 더해 가동일 수로 나눈 값입니다. 다만 5명 미만인 날이 가동일의 절반 이상이면 5인 미만, " +
            "절반 미만이면 5인 이상 사업장으로 봅니다(근로기준법 시행령 제7조의2). 5인 이상이면 연차휴가, 연장·야간·휴일 가산수당, 해고 제한 등이 적용됩니다."),
        new GuideNote(
            "원천징수 3.3%",
            "개인 외주(사업소득)에 지급할 때 소득세 3%와 지방소득세 0.3%(소득세의 10%)를 떼고 보냅니다. 뗀 세금은 다음 달 10일까지 신고·납부하고, " +
            "간이지급명세서는 다음 달 말일까지 냅니다."),
        new GuideNote(
            "월 소진액과 런웨이",
            "월 소진액은 매달 나가는 돈(인건비 총비용 + 고정비 + 최근 6개월 외주비 평균)입니다. 런웨이는 현금 ÷ 월 소진액, 즉 매출 없이 몇 개월 버틸 수 있는지입니다."),
        new GuideNote(
            "보수적 매출",
            "게임 매출은 출시 직후가 정점이라 평균 대신 최근 12개월 중 가장 낮은 달의 매출로 계산합니다."),
        new GuideNote(
            "회사 부담 총비용",
            "직원 1명에게 실제로 드는 돈 = 월 급여 × (1 + 사업주 4대보험 부담률 + 퇴직금 적립률). 기본값으로는 급여의 약 1.19배입니다."),
        new GuideNote(
            "근로자성",
            "계약서에 프리랜서라고 써도 출퇴근 시간이 정해져 있거나, 업무 지시·감독을 받거나, 회사 장비로 일하면 근로자로 볼 수 있습니다. 외주처 화면의 10개 항목으로 점검합니다."),
        new GuideNote(
            "2차적저작물작성권",
            "저작재산권을 전부 넘겨받아도 계약서에 따로 적지 않으면 2차적저작물작성권(고치고 변형해 새 작품을 만들 권리)은 넘어오지 않은 것으로 추정됩니다" +
            "(저작권법 제45조 제2항). 게임 리소스를 고쳐 쓰려면 계약서에 명시하세요."),
        new GuideNote(
            "간이지급명세서",
            "사업소득(3.3% 외주)은 지급한 달의 다음 달 말일까지 매달 냅니다. 근로소득은 2026년 지급분까지 반기별로, 2027년 지급분부터 매달 냅니다."),
        new GuideNote(
            "입력 요령",
            "금액은 3,200,000 · 320만 · 1억 2천만처럼 쓸 수 있습니다. 월은 2026-09처럼 씁니다. 날짜 칸은 달력에서 고르거나 2026-10-12처럼 입력합니다."),
    };
}
