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

    public string BadgeText => IsOptional ? L.T("선택") : L.T("필수");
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

    public override string Title => L.T("사용법");

    public override string Subtitle => L.T("처음 쓰는 순서와 매달 할 일, 화면별 사용법");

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
        ? L.F("필수 {0}단계를 모두 마쳤습니다. 이제 평소에는 대시보드를 보면 됩니다.", RequiredTotal)
        : L.F("필수 {0}단계 중 {1}단계 완료", RequiredTotal, RequiredDone);

    public TutorialStep? NextStep => Steps.FirstOrDefault(s => !s.IsOptional && !s.IsDone);

    public bool HasNextStep => NextStep is not null;

    public string NextStepText => NextStep is { } next ? L.F("다음 할 일: {0}", next.Title) : "";

    public string WelcomeText
    {
        get
        {
            if (IsExample)
            {
                return L.T("지금은 예시 파일을 보고 있습니다. 화면을 둘러본 뒤 [내 파일로 돌아가기]를 누르세요. 예시에서 바꾼 내용은 예시 파일에만 저장됩니다.");
            }

            return Session.Data.IsEmpty && string.IsNullOrWhiteSpace(Session.Settings.CompanyName)
                ? L.F("이 파일({0})은 아직 비어 있습니다. 아래 순서대로 넣으면 대시보드, 채용 판단, 신고 일정이 자동으로 계산됩니다. 입력한 내용은 바로 이 파일에 저장됩니다.", FileName)
                : L.F("입력한 내용은 {0} 파일에 바로 저장됩니다. 끝난 단계에는 자동으로 체크 표시가 붙습니다.", FileName);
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
            missing.Add(L.T("회사 이름"));
        }

        if (s.FoundedDate is null)
        {
            missing.Add(L.T("사업 개시일"));
        }

        Steps.Add(new TutorialStep(
            1,
            L.T("회사 정보 넣기"),
            L.T("[설정]에서 회사 이름, 사업 개시일, 급여일, 영업 요일을 넣고 [설정 저장]을 누르세요. 사업 개시일은 상시근로자 수(5인 기준) 계산에, 급여일은 급여·4대보험 일정에 쓰입니다."),
            missing.Count == 0
                ? L.F("{0} · 사업 개시일 {1} · 급여일 매월 {2}일", s.CompanyName, Fmt.Date(s.FoundedDate), s.PayDay)
                : L.T("아직 비어 있음: ") + string.Join(", ", missing),
            missing.Count == 0,
            false,
            "settings",
            L.T("설정 열기")));

        var latestCash = d.CashSnapshots.Count == 0 ? null : d.LatestCash(today) ?? d.CashSnapshots.MaxBy(c => c.Date);
        Steps.Add(new TutorialStep(
            2,
            L.T("단계§현금 잔고 기록"),
            L.T("[자금]에서 통장 잔고 합계를 날짜와 함께 기록하세요. 런웨이(매출 없이 몇 개월 버틸 수 있는지)의 출발점입니다. 한 달에 한 번 새로 기록하면 됩니다."),
            latestCash is null ? L.T("아직 기록이 없습니다") : L.F("마지막 기록 {0} · {1}", Fmt.Date(latestCash.Date), Fmt.Money(latestCash.Balance)),
            latestCash is not null,
            false,
            "finance",
            L.T("자금 열기")));

        var activeExpenses = d.Expenses.Where(e => e.IsChargedOn(today)).ToList();
        Steps.Add(new TutorialStep(
            3,
            L.T("매달 나가는 고정비 등록"),
            L.T("사무실 임대료, 구독료, 세무 기장료처럼 매달 나가는 돈을 [자금 > 매월 나가는 고정비]에 넣으세요. 인건비와 외주비는 따로 넣지 않아도 자동으로 더해집니다. 한 게임에만 드는 돈(그 게임의 서버비 등)은 프로젝트를 고르세요."),
            d.Expenses.Count == 0 ? L.T("아직 없습니다") : L.F("{0}개 · 사용 중인 항목 월 {1}", d.Expenses.Count, Fmt.Money(activeExpenses.Sum(e => e.MonthlyAmount))),
            d.Expenses.Count > 0,
            false,
            "finance",
            L.T("자금 열기")));

        var employed = d.Employees.Count(e => e.IsEmployedOn(today));
        Steps.Add(new TutorialStep(
            4,
            L.T("직원 등록"),
            L.T("근로계약을 맺은 직원만 [인력]에서 [+ 새 직원]으로 넣습니다. 대표(사업주)는 넣지 않습니다. 퇴사하면 지우지 말고 퇴사일을 넣으세요. 직원이 없으면 건너뛰세요."),
            d.Employees.Count == 0 ? L.T("직원이 없으면 건너뛰세요") : L.F("재직 {0}명 (등록 {1}명)", employed, d.Employees.Count),
            d.Employees.Count > 0,
            true,
            "staff",
            L.T("인력 열기")));

        var assigned = d.Assignments.Select(a => a.EmployeeId).Distinct().Count();
        Steps.Add(new TutorialStep(
            5,
            L.T("프로젝트 만들고 인력·자금 배정"),
            L.T("[프로젝트]에서 만들고 있는 게임을 넣고 출시일(예정)을 정하세요. 프로젝트 화면의 '자원 배정'에서 회사 전체 풀의 직원(투입률)·자금·외주 인력·장비·툴 좌석을 바로 넣습니다. 투입률만큼 인건비가 그 게임 비용이 되고, 배정한 자금과 지금까지 쓴 돈을 비교합니다. 출시일 전에 쓴 돈은 개발비, 출시일부터는 운영비로 셉니다."),
            d.Projects.Count == 0
                ? L.T("아직 프로젝트가 없습니다")
                : L.F("프로젝트 {0}개 · 투입한 직원 {1}명 · 배정 자금 {2}", d.Projects.Count, assigned, Fmt.Man(d.CapitalAllocations.Sum(a => a.Amount))) +
                  (d.ContractorAssignments.Count + d.GearAllocations.Count > 0
                      ? L.F(" · 외주 배정 {0}건 · 장비·좌석 배정 {1}건", d.ContractorAssignments.Count, d.GearAllocations.Count)
                      : ""),
            d.Projects.Count > 0,
            false,
            "projects",
            L.T("프로젝트 열기")));

        var openTasks = d.Tasks.Count(t => t.IsOpen);
        Steps.Add(new TutorialStep(
            6,
            L.T("팀을 정하고 할 일 넣기"),
            L.T("[조직·할 일]에서 팀과 팀장·팀원을 정하고, 사람마다 할 일과 마감일을 넣으세요. 조직도에서 누가 지금 무슨 일을 하고 마감이 언제인지 한눈에 보입니다. 두세 명이면 팀 없이 할 일만 넣어도 됩니다."),
            d.Teams.Count == 0 && d.Tasks.Count == 0 ? L.T("팀과 할 일이 아직 없습니다") : L.F("팀 {0}개 · 열린 할 일 {1}건", d.Teams.Count, openTasks),
            d.Teams.Count > 0 || d.Tasks.Count > 0,
            true,
            "org",
            L.T("조직·할 일 열기")));

        Steps.Add(new TutorialStep(
            7,
            L.T("외주처 등록과 계약서 점검"),
            L.T("외주를 쓰면 [외주 > 외주처]에 개인(3.3%)·사업자·해외로 나눠 넣고, 계약서와 2차적저작물작성권, 근로자성 체크리스트를 점검하세요. 일을 맡기면 [발주·지급] 탭에 발주를 기록하고, 어느 프로젝트 일인지 고르면 그 프로젝트 비용에 더해집니다."),
            d.Contractors.Count == 0 ? L.T("외주를 쓰지 않으면 건너뛰세요") : L.F("외주처 {0}곳 · 발주 {1}건", d.Contractors.Count, d.Orders.Count),
            d.Contractors.Count > 0,
            true,
            "contractors",
            L.T("외주 열기")));

        var lastRevenue = d.Revenues.Count == 0 ? (YearMonth?)null : d.Revenues.Max(r => r.Period);
        Steps.Add(new TutorialStep(
            8,
            L.T("월 매출 기록"),
            L.T("매출이 생기면 달마다 실제 입금액(플랫폼 수수료를 뺀 금액)을 [자금 > 월 매출 기록]에 넣으세요. '보수적 매출' 런웨이 계산에 쓰이고, 프로젝트를 고르면 그 게임의 손익에 더해집니다. 출시 전이면 건너뛰세요."),
            lastRevenue is { } m ? L.F("{0}개월 기록 · 최근 {1}", d.Revenues.Select(r => r.Period).Distinct().Count(), m) : L.T("출시 전이면 건너뛰세요"),
            lastRevenue is not null,
            true,
            "finance",
            L.T("자금 열기")));
    }

    private void BuildRoutine()
    {
        var payDay = Session.Settings.PayDay;
        Routine.Clear();

        var dated = new List<(int Day, RoutineItem Item)>
        {
            (1, new RoutineItem(
                L.T("월초"),
                L.T("현금 잔고와 지난달 매출 기록"),
                L.T("통장 잔고를 [자금]에 기록하고 지난달 입금된 매출을 넣습니다. 대시보드의 런웨이가 이 숫자로 계산되고, 매출에 프로젝트를 고르면 그 게임의 손익에 더해집니다."),
                "finance",
                L.T("자금"))),
            (2, new RoutineItem(
                L.T("월초"),
                L.T("프로젝트별 비용과 예산 확인"),
                L.T("[프로젝트]에서 이번 달 돈이 어느 게임으로 가는지, 배정한 자금과 월 예산을 얼마나 썼는지, 배정하지 않은 돈이 얼마인지 봅니다. 에셋 구매·스토어 등록비처럼 한 번 낸 돈은 [비용 기록]에 넣어야 프로젝트 비용에 잡힙니다."),
                "projects",
                L.T("프로젝트"))),
            (10, new RoutineItem(
                L.T("10일"),
                L.T("원천세 신고·납부, 4대보험료 납부"),
                L.T("지난달 외주(3.3%)와 급여에서 뗀 세금을 신고·납부합니다(반기별 납부 승인을 받았으면 7월·1월). 날짜는 [일정·신고]에 자동으로 나오고, 주말·공휴일이면 다음 영업일로 계산합니다."),
                "compliance",
                L.T("일정·신고"))),
            (payDay, new RoutineItem(
                L.F("{0}일", payDay),
                L.T("급여 지급과 임금명세서"),
                L.T("급여 계산과 4대보험 신고는 세무대행이나 급여 프로그램에서 합니다. 이 앱은 날짜와 대상 인원을 알려 줍니다. 급여일은 [설정]에서 바꿉니다."),
                "compliance",
                L.T("일정·신고"))),
            (31, new RoutineItem(
                L.T("말일"),
                L.T("사업소득 간이지급명세서 제출"),
                L.T("지난달 3.3% 외주 지급분을 냅니다. [외주 > 월별 지급 내역]에서 CSV로 저장해 세무대리인에게 보내세요."),
                "contractors:payments",
                L.T("월별 지급 내역"))),
        };

        foreach (var (_, item) in dated.OrderBy(x => x.Day))
        {
            Routine.Add(item);
        }

        Routine.Add(new RoutineItem(
            L.T("매주"),
            L.T("할 일과 마감 점검"),
            L.T("[조직·할 일]의 조직도에서 사람마다 지금 하는 일과 마감을 보고, [할 일] 탭에서 마감 지난 일을 정리하세요. 끝난 일은 [완료]를 누르면 기록이 남습니다."),
            "org",
            L.T("조직·할 일")));
        Routine.Add(new RoutineItem(
            L.T("수시"),
            L.T("사람을 다른 프로젝트로 옮길 때"),
            L.T("[프로젝트 > 인력 투입]에서 투입률을 바꾸고 '오늘부터'를 고르면 어제까지의 비용은 예전 비율 그대로 남습니다. 프로젝트를 끝내면 단계를 '종료'로 바꾸세요."),
            "projects:people",
            L.T("인력 투입")));
        Routine.Add(new RoutineItem(
            L.T("수시"),
            L.T("투자금·지원금이 들어오면 배정"),
            L.T("[프로젝트 > 자금 배정]에 자금 출처(투자금·정부 지원금·퍼블리셔 선급금)로 넣고 어느 게임용인지 배정하세요. 지원금은 사용 기한을 넣으면 30일 전부터 대시보드에 알립니다. 현금 잔고는 [자금]에도 기록하세요."),
            "projects:capital",
            L.T("탭§자금 배정")));
        Routine.Add(new RoutineItem(
            L.T("수시"),
            L.T("외주 결과물을 받으면 검수·지급 처리"),
            L.T("[외주 > 발주·지급]에서 발주를 고르고 [검수 완료 (오늘)], [지급 완료 (오늘)]을 차례로 누르면 원천징수와 실제 이체할 금액을 계산해 기록합니다."),
            "contractors:orders",
            L.T("발주·지급")));
        Routine.Add(new RoutineItem(
            L.T("수시"),
            L.T("대시보드 점검과 AI 상담"),
            L.T("점검 알림(5인 기준, 근로자성, 계약서, 런웨이, 미지급)을 확인하세요. [AI 상담용 요약 복사]는 사람 이름 없이 숫자만 복사하므로 LLM에 붙여 넣고 계획을 상담할 수 있습니다."),
            "dashboard",
            L.T("대시보드")));
        Routine.Add(new RoutineItem(
            L.T("채용 전"),
            L.T("채용 판단 세 가지 조건 점검"),
            L.T("정규직을 늘리기 전에 [채용 판단]에서 런웨이, 병목의 반복, 외주비 조건을 실제 데이터로 확인하세요."),
            "hiring",
            L.T("채용 판단")));
    }

    private static IReadOnlyList<ScreenGuide> BuildScreens() => new[]
    {
        new ScreenGuide(
            L.T("대시보드"), "", L.T("오늘 챙길 숫자와 일"), "dashboard",
            new[]
            {
                L.T("현금, 월 소진액, 런웨이(매출 0 가정·보수적 매출), 상시근로자 수, 이번 달 외주 지급을 카드로 보여 줍니다."),
                L.T("점검 알림: 5인 이상 판정, 근로자성 '높음' 외주, 계약서 미비, 짧은 런웨이, 마감 지난 외주·할 일, 검수 후 미지급, 배정 자금·월 예산 초과, 현금보다 많은 배정, 지원금 사용 기한, 장비·좌석 부족과 갱신일."),
                L.T("진행 중인 프로젝트마다 이번 달 돈, 투입 인원, 열린 할 일을 띠로 보여 줍니다."),
                L.T("앞으로 2주 안의 신고·납부 기한과 할 일을 보여 줍니다."),
                L.T("[AI 상담용 요약 복사]는 사람 이름 없이 숫자와 건수만 복사합니다."),
            }),
        new ScreenGuide(
            L.T("프로젝트"), "", L.T("게임마다 들어가는 사람과 돈"), "projects",
            new[]
            {
                L.T("한눈에 보기: 회사 전체 풀(여유 인력, 배정 안 한 돈, 외주 인력, 남은 장비·좌석)과 이번 달 돈이 어느 프로젝트로 가는지 보고, 프로젝트마다 누적 비용과 배정 자금 사용률을 봅니다."),
                L.T("프로젝트 탭: 단계·출시일·엔진·월 예산을 넣고, '자원 배정'에서 직원·자금·외주 인력·장비·좌석을 바로 넣고 뺍니다. 비용 종류별 누적(개발비/운영비), 최근 12개월 비용, 매출·손익도 봅니다."),
                L.T("인력 투입 탭: 직원마다 프로젝트별 투입률(%)과 기간을 넣습니다. 합이 100%를 넘으면 빨갛게 표시합니다."),
                L.T("자금 배정 탭: 회사 현금, 배정하고 아직 안 쓴 돈, 배정 안 한 돈을 보고, 자금 출처(투자금·지원금·선급금)를 넣어 프로젝트에 나눠 줍니다. 배정을 줄일 때는 '회수'로 기록합니다."),
                L.T("장비·좌석 탭: PC·콘솔 개발 키트·테스트 기기·엔진/툴 라이선스 좌석을 넣고 프로젝트(와 쓰는 사람)에 배정합니다. 남은 수와 부족, 갱신일을 봅니다."),
                L.T("비용 기록 탭: 에셋 구매·스토어 등록비 같은 한 번 낸 돈과, 서버비·엔진 구독료 같은 매달 나가는 돈을 프로젝트에 연결합니다."),
                L.T("비용 종류·수수료 탭: 게임 개발·운영에 드는 비용 종류와 참고 금액, Steam·모바일 스토어 수수료와 엔진 로열티 계산기."),
            },
            new[] { ProjectStage.Planning, ProjectStage.Development, ProjectStage.PreLaunch, ProjectStage.Live, ProjectStage.Closed }.Select(DisplayNames.Of).ToArray()),
        new ScreenGuide(
            L.T("조직·할 일"), "", L.T("팀장 아래 팀원이 하는 일과 마감"), "org",
            new[]
            {
                L.T("조직도: 대표 → 팀 → 팀장 → 팀원 순으로, 사람마다 지금 진행 중인 일, 다음 할 일, 마감(D-day)과 프로젝트 투입률을 보여 줍니다."),
                L.T("오른쪽 칸에서 팀 이름, 팀장, 팀원을 정합니다. 팀원을 체크하면 다른 팀에서 옮겨 옵니다."),
                L.T("사람 카드를 누르면 그 사람의 할 일 목록으로 가고, 새 할 일의 담당이 그 사람으로 채워집니다."),
                L.T("할 일 탭: 사람·팀·프로젝트·상태로 걸러 보고, [시작] [완료] 버튼으로 상태를 바꿉니다. 마감이 지나거나 3일 안이면 대시보드에 알립니다."),
            },
            new[] { WorkStatus.Todo, WorkStatus.InProgress, WorkStatus.Done }.Select(DisplayNames.Of).ToArray()),
        new ScreenGuide(
            L.T("인력"), "", L.T("직원과 5인 기준"), "staff",
            new[]
            {
                L.T("직원마다 회사 부담 총비용(급여 + 사업주 4대보험 + 퇴직금 적립)을 계산합니다. 소속 팀도 여기서 정할 수 있습니다."),
                L.T("상시근로자 수를 근로기준법 시행령 제7조의2대로 계산하고, 가동일마다 인원을 칸으로 보여 줍니다."),
                L.T("근로자처럼 일하는 외주까지 넣으면 몇 명이 되는지 바로 볼 수 있습니다."),
                L.T("주 40시간 기준 최저임금보다 낮은 월 급여는 경고합니다."),
            }),
        new ScreenGuide(
            L.T("외주"), "", L.T("외주처 · 발주 · 지급"), "contractors",
            new[]
            {
                L.T("외주처 탭: 개인(사업소득 3.3%)·사업자(세금계산서)·해외로 나누고, 계약서·권리·근로자성을 점검합니다."),
                L.T("발주·지급 탭: 결과물 단위로 발주를 기록하고 상태를 바꿉니다. 지급 완료로 바꿀 때 세금을 계산해 기록합니다. 프로젝트를 고르면 그 게임의 외주비가 됩니다."),
                L.T("월별 지급 내역 탭: 달마다 지급액과 원천징수 합계, 신고 기한을 보고 CSV로 저장합니다."),
                L.T("지급 기록이 있는 외주처는 지우지 말고 '보관'하세요."),
            },
            new[] { DisplayNames.Of(OrderStatus.Ordered), L.T("제출"), DisplayNames.Of(OrderStatus.Accepted), DisplayNames.Of(OrderStatus.Paid) }),
        new ScreenGuide(
            L.T("채용 판단"), "", L.T("정규직을 늘려도 되는지"), "hiring",
            new[]
            {
                L.T("직무, 월 급여, 관련 외주 분야, 병목이 이어진 개월 수를 넣고 [점검하기]를 누르세요."),
                L.T("① 채용 후에도 매출 0 가정으로 기준 개월 수를 버틸 현금 ② 같은 병목의 반복 ③ 그 직무 외주비가 정규직 총비용의 기준 비율 이상인 달의 연속 — 세 가지를 판정합니다."),
                L.T("기준값은 [설정 > 채용 판단·알림 기준]에서 바꿉니다."),
            }),
        new ScreenGuide(
            L.T("자금"), "", L.T("현금 · 매출 · 고정비"), "finance",
            new[]
            {
                L.T("현금 잔고는 날짜별로 쌓이고, 가장 최근 기록으로 계산합니다."),
                L.T("월 소진액 = 인건비 총비용 + 사용 중인 고정비 + 최근 6개월 외주비 평균."),
                L.T("보수적 런웨이는 최근 12개월 중 가장 낮은 달의 매출을 반영합니다."),
                L.T("매출과 고정비에 프로젝트를 고르면 프로젝트 화면의 손익과 비용에 더해집니다."),
                L.T("고정비를 멈췄다면 지우지 말고 '사용 중'을 끄세요. 끈 날까지의 비용은 기록에 남습니다."),
            }),
        new ScreenGuide(
            L.T("일정·신고"), "", L.T("신고·납부 기한과 할 일"), "compliance",
            new[]
            {
                L.T("원천세, 간이지급명세서, 4대보험료, 급여일, 수습·계약 종료, 근속 1년, 외주 마감을 데이터에서 자동으로 만듭니다."),
                L.T("기한이 토·일요일이나 법정 공휴일이면 다음 영업일로 계산합니다. 회사 휴무일은 기한을 미루지 않습니다."),
                L.T("직접 챙길 일은 오른쪽 '내 할 일'에 추가하세요."),
            }),
        new ScreenGuide(
            L.T("파일"), "", L.T("열기 · 저장 · 공유 · 백업"), "file",
            new[]
            {
                L.T("새 파일, 열기, 다른 이름으로 저장, 사본 저장(공유용), 최근 파일 목록이 있습니다."),
                L.T("실수로 지웠다면 [백업에서 되살리기]로 이전 내용을 되돌립니다."),
                L.T("단축키: Ctrl+N 새 파일, Ctrl+O 열기, Ctrl+Shift+S 다른 이름으로 저장. 파일을 창에 끌어다 놓아도 열립니다."),
            }),
        new ScreenGuide(
            L.T("설정"), "", L.T("회사 정보 · 요율 · 기준"), "settings",
            new[]
            {
                L.T("회사 이름, 사업 개시일, 급여일, 영업 요일을 넣습니다."),
                L.T("요율(사업주 4대보험, 퇴직금 적립, 원천징수, 부가세, 최저임금)의 기본값은 2026년 기준 참고치입니다."),
                L.T("공휴일과 회사 휴무일을 나눠 관리합니다. 기본 공휴일은 2026–2027년이니 그 뒤는 직접 추가하세요."),
            }),
    };

    private static IReadOnlyList<GuideNote> BuildFileNotes() => new[]
    {
        new GuideNote(
            L.T("파일 하나에 전부 들어 있습니다"),
            L.T("직원, 팀, 프로젝트, 자원 배정(자금·외주·장비), 할 일, 외주처, 발주, 현금·매출·비용, 설정까지 모두 .studioops 파일 하나에 들어 있습니다. 바꾼 내용은 바로 그 파일에 자동 저장되므로 따로 저장할 필요가 없습니다.")),
        new GuideNote(
            L.T("다른 사람에게 보내기"),
            L.T("[파일 > 사본 저장]으로 공유용 파일을 만들어 메일·메신저·USB로 보내세요. 받는 사람은 [파일 > 열기]로 엽니다. 지금 쓰는 파일은 그대로입니다.")),
        new GuideNote(
            L.T("다른 PC에서 이어서 쓰기"),
            L.T("파일을 그 PC로 복사한 뒤 StudioOps에서 [열기]로 여세요. 다음부터는 앱을 켜면 마지막으로 쓴 파일이 자동으로 열립니다.")),
        new GuideNote(
            L.T("공유 폴더(OneDrive·Google Drive 등)에 두고 함께 쓰기"),
            L.T("함께 쓸 수 있지만 두 사람이 동시에 고치지는 마세요. 다른 곳에서 파일이 바뀌면 알려 드리고, 어느 쪽을 남길지 묻습니다. 남기지 않은 쪽도 백업 폴더에 보관합니다.")),
        new GuideNote(
            L.T("백업"),
            L.T("파일을 연 뒤 처음 저장할 때 이전 내용을 이 PC의 백업 폴더에 남깁니다(파일마다 최근 20개). 공유 폴더는 어지럽히지 않습니다. [파일 > 백업에서 되살리기]로 되돌릴 수 있습니다.")),
        new GuideNote(
            L.T("1.1에서 저장한 파일은 이전 앱에서 열리지 않습니다"),
            L.T("자원 배정(자금 출처·자금 배정·외주 배정·장비·좌석)이 들어가는 새 파일 형식이라, 1.1에서 한 번 저장한 파일은 그 전에 쓰던 앱이 열지 않습니다(모르는 내용을 지우지 않도록 막음). 예전 파일은 1.1에서 그대로 열리고, 프로젝트의 '총예산'은 회사 현금에서 배정한 자금으로 옮겨집니다. 파일을 함께 쓰는 사람도 1.1로 올리세요.")),
        new GuideNote(
            L.T("보낼 때 주의"),
            L.T("급여, 외주 금액, 연락처가 들어 있으니 필요한 사람에게만 보내세요. 주민등록번호는 저장하지 않습니다. 숫자만 나누려면 대시보드의 [AI 상담용 요약 복사]를 쓰세요.")),
    };

    private static IReadOnlyList<GuideNote> BuildTerms() => new[]
    {
        new GuideNote(
            L.T("상시근로자 수 (5인 기준)"),
            L.T("기준일 전 1개월 동안 가동일마다 일한 근로자 수를 더해 가동일 수로 나눈 값입니다. 다만 5명 미만인 날이 가동일의 절반 이상이면 5인 미만, 절반 미만이면 5인 이상 사업장으로 봅니다(근로기준법 시행령 제7조의2). 5인 이상이면 연차휴가, 연장·야간·휴일 가산수당, 해고 제한 등이 적용됩니다.")),
        new GuideNote(
            L.T("원천징수 3.3%"),
            L.T("개인 외주(사업소득)에 지급할 때 소득세 3%와 지방소득세 0.3%(소득세의 10%)를 떼고 보냅니다. 뗀 세금은 다음 달 10일까지 신고·납부하고, 간이지급명세서는 다음 달 말일까지 냅니다.")),
        new GuideNote(
            L.T("월 소진액과 런웨이"),
            L.T("월 소진액은 매달 나가는 돈(인건비 총비용 + 고정비 + 최근 6개월 외주비 평균)입니다. 런웨이는 현금 ÷ 월 소진액, 즉 매출 없이 몇 개월 버틸 수 있는지입니다.")),
        new GuideNote(
            L.T("보수적 매출"),
            L.T("게임 매출은 출시 직후가 정점이라 평균 대신 최근 12개월 중 가장 낮은 달의 매출로 계산합니다.")),
        new GuideNote(
            L.T("회사 부담 총비용"),
            L.T("직원 1명에게 실제로 드는 돈 = 월 급여 × (1 + 사업주 4대보험 부담률 + 퇴직금 적립률). 기본값으로는 급여의 약 1.19배입니다.")),
        new GuideNote(
            L.T("개발비와 운영비(유지비)"),
            L.T("프로젝트의 출시일 전에 쓴 돈은 개발비, 출시일부터 쓴 돈은 운영비입니다. 출시일을 넣지 않았는데 단계가 '라이브 운영'이나 '종료'면 모두 운영비로 봅니다. 외주는 발주일, 한 번 낸 돈은 낸 날(프로젝트 시작 전에 미리 낸 것도 그날)로 셉니다. 인건비와 매달 나가는 돈은 프로젝트 시작일부터 하루 단위로 나눕니다.")),
        new GuideNote(
            L.T("자원 풀과 배정"),
            L.T("회사가 가진 사람·돈·외주 인력·장비를 '풀'로 보고, 프로젝트마다 얼마나 넣었는지 기록합니다. 직원은 투입률(%), 자금은 금액, 외주 인력은 맡은 일, 장비·좌석은 수량으로 배정합니다. 한눈에 보기의 '회사 전체 풀'에서 아직 배정하지 않은 여유를 봅니다.")),
        new GuideNote(
            L.T("배정 자금, 남은 돈, 배정 안 한 돈"),
            L.T("배정 자금은 그 게임에 쓸 돈 전체(이미 쓴 돈 포함)입니다. 남은 돈 = 배정 − 지금까지 쓴 돈. 배정 안 한 돈 = 회사 현금 − 진행 중 프로젝트의 남은 돈. 배정 안 한 돈이 마이너스면 현금보다 많이 약속한 것이라 대시보드에 알립니다. 종료한 프로젝트의 남은 배정은 회사 풀로 돌아갑니다.")),
        new GuideNote(
            L.T("자금 출처"),
            L.T("투자금·정부 지원금·퍼블리셔 선급금·대출처럼 들어온 돈에 붙이는 이름표입니다. 출처에서 프로젝트로 배정하면 어느 게임용 돈인지, 출처마다 얼마가 남았는지 봅니다. 들어온 돈은 [자금]의 현금 잔고에도 기록하세요.")),
        new GuideNote(
            L.T("월 예산"),
            L.T("프로젝트가 한 달에 써도 되는 돈입니다. 이번 달 비용(인건비·매달 나가는 돈 한 달 치와 이번 달에 낸 돈)이 월 예산을 넘으면 대시보드에 알립니다.")),
        new GuideNote(
            L.T("장비·툴 좌석"),
            L.T("PC, 콘솔 개발 키트, 테스트 기기, 엔진·툴 라이선스 좌석처럼 수가 정해진 것입니다. 프로젝트(와 쓰는 사람)에 나눠 주고 남은 수를 봅니다. 가진 것보다 많이 배정하거나 갱신일이 14일 안이면 알립니다. 값·요금은 [비용 기록]에 넣습니다.")),
        new GuideNote(
            L.T("투입률과 '명분'"),
            L.T("직원 한 명의 근무 시간 중 그 프로젝트에 쓰는 비율입니다. 프로젝트 인건비 = 회사 부담 총비용 × 투입률. 여러 프로젝트 합이 100%를 넘으면 비용은 100%로 줄여 나누고, 100%에 못 미치는 몫은 회사 공통입니다. '2.5명분'은 투입률을 다 더하면 250%라는 뜻입니다.")),
        new GuideNote(
            L.T("회사 공통"),
            L.T("어느 프로젝트에도 넣지 않은 사람·돈입니다. 사무실 임대료, 세무 기장료, 프로젝트에 넣지 않은 근무 시간 등이 여기에 모입니다.")),
        new GuideNote(
            L.T("스토어 수수료와 엔진 로열티"),
            L.T("Steam은 게임별 누적 매출 1천만 달러까지 30%, 5천만 달러까지 25%, 그 위는 20%입니다. 언리얼 엔진은 제품별 누적 매출 100만 달러를 넘는 부분에 5%(에픽게임즈 스토어 매출 제외), 유니티는 런타임 수수료가 폐지되어 좌석 구독료만 냅니다. [프로젝트 > 비용 종류·수수료]에서 계산해 볼 수 있습니다(2026년 10월 확인한 참고치).")),
        new GuideNote(
            L.T("근로자성"),
            L.T("계약서에 프리랜서라고 써도 출퇴근 시간이 정해져 있거나, 업무 지시·감독을 받거나, 회사 장비로 일하면 근로자로 볼 수 있습니다. 외주처 화면의 10개 항목으로 점검합니다.")),
        new GuideNote(
            L.T("2차적저작물작성권"),
            L.T("저작재산권을 전부 넘겨받아도 계약서에 따로 적지 않으면 2차적저작물작성권(고치고 변형해 새 작품을 만들 권리)은 넘어오지 않은 것으로 추정됩니다(저작권법 제45조 제2항). 게임 리소스를 고쳐 쓰려면 계약서에 명시하세요.")),
        new GuideNote(
            L.T("간이지급명세서"),
            L.T("사업소득(3.3% 외주)은 지급한 달의 다음 달 말일까지 매달 냅니다. 근로소득은 2026년 지급분까지 반기별로, 2027년 지급분부터 매달 냅니다.")),
        new GuideNote(
            L.T("입력 요령"),
            L.T("금액은 3,200,000 · 320만 · 1억 2천만처럼 쓸 수 있습니다. 월은 2026-09처럼 씁니다. 날짜 칸은 달력에서 고르거나 2026-10-12처럼 입력합니다.")),
    };
}
