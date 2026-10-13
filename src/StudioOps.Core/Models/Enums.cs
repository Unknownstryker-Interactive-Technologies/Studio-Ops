namespace StudioOps.Core.Models;

/// <summary>근로계약 형태. 수습은 형태가 아니라 기간이므로 <see cref="Employee.ProbationEndDate"/>로 따로 관리합니다.</summary>
public enum EmploymentType
{
    Regular,    // 정규직(기간의 정함이 없음)
    FixedTerm,  // 기간제(계약직)
    PartTime,   // 단시간
}

public enum ContractorCategory
{
    Art,
    Animation,
    Sound,
    Localization,
    QA,
    Programming,
    Marketing,
    Other,
}

/// <summary>외주처 유형. 원천징수·부가세 처리 방식이 달라집니다.</summary>
public enum ContractorKind
{
    Individual, // 개인(인적용역 사업소득, 3.3% 원천징수)
    Business,   // 사업자(세금계산서, 부가세 별도)
    Overseas,   // 해외(조세조약에 따라 별도 확인)
}

public enum OrderStatus
{
    Ordered,    // 발주
    Submitted,  // 검수 대기(결과물 제출됨)
    Accepted,   // 검수 완료
    Paid,       // 지급 완료
    Cancelled,  // 취소
}

/// <summary>
/// 돈이 나가는 곳(비용 종류). 매달 나가는 돈과 한 번 낸 돈에 함께 씁니다.
/// 파일에는 이름으로 저장되므로 순서를 바꿔도 되지만, 이름은 바꾸지 마세요(예전 파일 호환).
/// </summary>
public enum ExpenseCategory
{
    Rent,        // 임대료
    Software,    // 소프트웨어·툴
    AiAndCloud,  // AI·업무 도구
    Hardware,    // 장비
    Marketing,   // 마케팅
    Tax,         // 세무·노무
    Other,       // 기타
    Assets,      // 에셋·소스
    Engine,      // 엔진·미들웨어
    Platform,    // 스토어 등록·심사
    Server,      // 게임 서버·클라우드
    LiveOps,     // 운영 도구·CS
    StoreFees,   // 스토어·결제 수수료
    Legal,       // 법무·지식재산
}

/// <summary>비용 종류의 큰 묶음(안내·합계용).</summary>
public enum CostGroup
{
    DevelopmentTools,  // 개발 도구·자산
    LaunchAndMarketing,// 출시·홍보
    LiveOperations,    // 출시 후 운영
    Company,           // 회사 공통
}

public enum Severity
{
    Info,
    Warning,
    Critical,
}

public enum DueCategory
{
    Tax,
    Insurance,
    Payroll,
    Staff,
    Outsourcing,
    Reminder,
}

/// <summary>화면에 보이는 이름(화면 언어로). 짧아서 뜻이 겹치는 말은 "맥락§원문" 키로 따로 번역합니다.</summary>
public static class DisplayNames
{
    public static string Of(EmploymentType value) => value switch
    {
        EmploymentType.Regular => L.T("정규직"),
        EmploymentType.FixedTerm => L.T("기간제"),
        EmploymentType.PartTime => L.T("단시간"),
        _ => value.ToString(),
    };

    public static string Of(ContractorCategory value) => value switch
    {
        ContractorCategory.Art => L.T("아트"),
        ContractorCategory.Animation => L.T("애니메이션"),
        ContractorCategory.Sound => L.T("사운드"),
        ContractorCategory.Localization => L.T("번역·현지화"),
        ContractorCategory.QA => "QA",
        ContractorCategory.Programming => L.T("분야§개발"),
        ContractorCategory.Marketing => L.T("마케팅"),
        ContractorCategory.Other => L.T("기타"),
        _ => value.ToString(),
    };

    public static string Of(ContractorKind value) => value switch
    {
        ContractorKind.Individual => L.T("개인 (사업소득 3.3%)"),
        ContractorKind.Business => L.T("사업자 (세금계산서)"),
        ContractorKind.Overseas => L.T("해외"),
        _ => value.ToString(),
    };

    public static string Short(ContractorKind value) => value switch
    {
        ContractorKind.Individual => L.T("개인"),
        ContractorKind.Business => L.T("사업자"),
        ContractorKind.Overseas => L.T("해외"),
        _ => value.ToString(),
    };

    public static string Of(OrderStatus value) => value switch
    {
        OrderStatus.Ordered => L.T("발주상태§발주"),
        OrderStatus.Submitted => L.T("검수 대기"),
        OrderStatus.Accepted => L.T("검수 완료"),
        OrderStatus.Paid => L.T("지급 완료"),
        OrderStatus.Cancelled => L.T("발주상태§취소"),
        _ => value.ToString(),
    };

    public static string Of(ExpenseCategory value) => value switch
    {
        ExpenseCategory.Rent => L.T("임대료"),
        ExpenseCategory.Software => L.T("소프트웨어·툴"),
        ExpenseCategory.AiAndCloud => L.T("AI·업무 도구"),
        ExpenseCategory.Hardware => L.T("비용§장비"),
        ExpenseCategory.Marketing => L.T("마케팅"),
        ExpenseCategory.Tax => L.T("세무·노무"),
        ExpenseCategory.Other => L.T("기타"),
        ExpenseCategory.Assets => L.T("에셋·소스"),
        ExpenseCategory.Engine => L.T("엔진·미들웨어"),
        ExpenseCategory.Platform => L.T("스토어 등록·심사"),
        ExpenseCategory.Server => L.T("게임 서버·클라우드"),
        ExpenseCategory.LiveOps => L.T("운영 도구·CS"),
        ExpenseCategory.StoreFees => L.T("스토어·결제 수수료"),
        ExpenseCategory.Legal => L.T("법무·지식재산"),
        _ => value.ToString(),
    };

    public static CostGroup GroupOf(ExpenseCategory value) => value switch
    {
        ExpenseCategory.Assets or ExpenseCategory.Engine or ExpenseCategory.Software
            or ExpenseCategory.AiAndCloud or ExpenseCategory.Hardware => CostGroup.DevelopmentTools,
        ExpenseCategory.Platform or ExpenseCategory.Marketing or ExpenseCategory.Legal => CostGroup.LaunchAndMarketing,
        ExpenseCategory.Server or ExpenseCategory.LiveOps or ExpenseCategory.StoreFees => CostGroup.LiveOperations,
        _ => CostGroup.Company,
    };

    public static string Of(CostGroup value) => value switch
    {
        CostGroup.DevelopmentTools => L.T("개발 도구·자산"),
        CostGroup.LaunchAndMarketing => L.T("출시·홍보"),
        CostGroup.LiveOperations => L.T("출시 후 운영"),
        CostGroup.Company => L.T("회사 공통"),
        _ => value.ToString(),
    };

    public static string Of(ProjectStage value) => value switch
    {
        ProjectStage.Planning => L.T("단계§기획"),
        ProjectStage.Development => L.T("단계§개발"),
        ProjectStage.PreLaunch => L.T("출시 준비"),
        ProjectStage.Live => L.T("라이브 운영"),
        ProjectStage.OnHold => L.T("단계§보류"),
        ProjectStage.Closed => L.T("단계§종료"),
        _ => value.ToString(),
    };

    public static string Of(GameEngine value) => value switch
    {
        GameEngine.Unity => "Unity",
        GameEngine.Unreal => "Unreal Engine",
        GameEngine.Godot => "Godot",
        GameEngine.Custom => L.T("자체 엔진"),
        GameEngine.Other => L.T("기타·미정"),
        _ => value.ToString(),
    };

    public static string Of(FundingKind value) => value switch
    {
        FundingKind.Investment => L.T("투자금"),
        FundingKind.Grant => L.T("정부·기관 지원금"),
        FundingKind.PublisherAdvance => L.T("퍼블리셔 선급금"),
        FundingKind.Loan => L.T("대출"),
        FundingKind.OwnCapital => L.T("자기자본(대표 출자)"),
        FundingKind.Other => L.T("기타"),
        _ => value.ToString(),
    };

    public static string Of(GearKind value) => value switch
    {
        GearKind.Computer => L.T("PC·워크스테이션"),
        GearKind.Peripheral => L.T("모니터·주변기기"),
        GearKind.DevKit => L.T("콘솔 개발 키트"),
        GearKind.TestDevice => L.T("테스트 기기(폰·태블릿)"),
        GearKind.SoftwareSeat => L.T("엔진·툴 라이선스 좌석"),
        GearKind.Other => L.T("기타"),
        _ => value.ToString(),
    };

    public static string Of(WorkStatus value) => value switch
    {
        WorkStatus.Todo => L.T("상태§할 일"),
        WorkStatus.InProgress => L.T("진행 중"),
        WorkStatus.OnHold => L.T("상태§보류"),
        WorkStatus.Done => L.T("완료"),
        _ => value.ToString(),
    };

    public static string Of(Severity value) => value switch
    {
        Severity.Info => L.T("심각도§안내"),
        Severity.Warning => L.T("심각도§주의"),
        Severity.Critical => L.T("심각도§긴급"),
        _ => value.ToString(),
    };

    public static string Of(DueCategory value) => value switch
    {
        DueCategory.Tax => L.T("일정§세무"),
        DueCategory.Insurance => L.T("4대보험"),
        DueCategory.Payroll => L.T("일정§급여"),
        DueCategory.Staff => L.T("일정§인력"),
        DueCategory.Outsourcing => L.T("일정§외주"),
        DueCategory.Reminder => L.T("일정§메모"),
        _ => value.ToString(),
    };

    public static string Of(DayOfWeek value) => value switch
    {
        DayOfWeek.Monday => L.T("요일§월"),
        DayOfWeek.Tuesday => L.T("요일§화"),
        DayOfWeek.Wednesday => L.T("요일§수"),
        DayOfWeek.Thursday => L.T("요일§목"),
        DayOfWeek.Friday => L.T("요일§금"),
        DayOfWeek.Saturday => L.T("요일§토"),
        DayOfWeek.Sunday => L.T("요일§일"),
        _ => value.ToString(),
    };
}
