using StudioOps.Core.Models;

namespace StudioOps.Core.Services;

/// <summary>비용 종류 하나의 안내.</summary>
/// <param name="Title">이름.</param>
/// <param name="Group">묶음(사람·개발 도구·출시·운영·회사 공통).</param>
/// <param name="What">무엇이 들어가는지.</param>
/// <param name="Examples">예.</param>
/// <param name="Reference">참고 금액·요율·기록 방법(확인한 시점은 <see cref="CostGuide.AsOf"/>).</param>
/// <param name="Category">입력할 때 고르는 비용 종류. 인건비·외주비처럼 자동으로 계산되는 것은 null.</param>
public sealed record CostGuideEntry(
    string Title,
    string Group,
    string What,
    string Examples,
    string Reference,
    ExpenseCategory? Category);

public sealed record GuideSource(string Title, string Url);

/// <summary>
/// 게임 프로젝트에 돈이 나가는 곳(비용 출처) 안내. 금액·요율은 <see cref="AsOf"/>에 공개 자료로 확인한 참고치이며 바뀔 수 있습니다.
/// </summary>
public static class CostGuide
{
    public static string AsOf => L.T("2026년 10월");

    /// <summary>수수료 계산기의 기본 환율(원/달러). 2026-10-02 1,345.75원을 반올림.</summary>
    public const decimal ReferenceKrwPerUsd = 1_350m;

    public static string ReferenceRateNote => L.T("2026-10-02 기준 약 1,346원");

    private static readonly PerLanguage<IReadOnlyList<CostGuideEntry>> EntriesByLanguage = new(CreateEntries);

    private static readonly PerLanguage<IReadOnlyList<GuideSource>> SourcesByLanguage = new(CreateSources);

    /// <summary>비용 종류 안내(화면 언어로).</summary>
    public static IReadOnlyList<CostGuideEntry> Entries => EntriesByLanguage.Value;

    /// <summary>참고 금액의 출처.</summary>
    public static IReadOnlyList<GuideSource> Sources => SourcesByLanguage.Value;

    private static string People => L.T("사람");

    private static string Tools => L.T("개발 도구·자산");

    private static string Launch => L.T("출시·홍보");

    private static string Live => L.T("출시 후 운영");

    private static string Company => L.T("회사 공통");

    public static CostGuideEntry? For(ExpenseCategory category) => Entries.FirstOrDefault(e => e.Category == category);

    private static IReadOnlyList<CostGuideEntry> CreateEntries() => new[]
    {
        new CostGuideEntry(
            L.T("직원 인건비"), People,
            L.T("직원에게 드는 돈을 프로젝트 투입률로 나눈 것. 회사 부담 월 총비용(급여 × (1 + 사업주 4대보험 + 퇴직금 적립))을 씁니다."),
            L.T("출시 전 달은 개발 인건비, 출시 후는 운영(유지) 인건비가 됩니다. 어느 프로젝트에도 넣지 않은 몫은 회사 공통입니다."),
            L.T("자동 계산 — [프로젝트 > 인력 투입]에서 사람마다 프로젝트와 비율(%)을 정하세요."),
            null),
        new CostGuideEntry(
            L.T("외주비"), People,
            L.T("외주 발주 금액(발주일 기준). 발주에 프로젝트를 정하면 그 프로젝트 비용이 됩니다."),
            L.T("아트·애니메이션·사운드·번역·QA 외주."),
            L.T("자동 계산 — [외주 > 발주·지급]의 발주에서 프로젝트를 고르세요."),
            null),
        new CostGuideEntry(
            L.T("에셋·소스"), Tools,
            L.T("게임에 넣을 남이 만든 자산을 사는 돈. 대개 한 번 결제합니다."),
            L.T("Unity Asset Store·Fab(언리얼) 에셋, 효과음·음악 라이선스, 폰트(게임 안에서 써도 되는 라이선스인지 확인)."),
            L.T("영수증 금액을 원화로 '한 번 낸 돈'에 기록."),
            ExpenseCategory.Assets),
        new CostGuideEntry(
            L.T("엔진·미들웨어"), Tools,
            L.T("엔진 구독료·로열티와 사운드·물리 같은 미들웨어 라이선스."),
            L.T("Unity Pro 좌석, 언리얼 로열티 납부, FMOD·Wwise 라이선스."),
            L.T("Unity: 로열티 없음(2024-09 런타임 요금 폐지). 연 매출·투자 합계 20만 달러 이하면 Personal 무료, 넘으면 Pro 좌석당 연 2,310달러(2026-01-12부터 적용된 가격). ") +
            L.T("언리얼: 제품별 누적 총매출 100만 달러를 넘는 부분에 5%, 분기마다 신고, 에픽게임즈 스토어 매출은 제외. Godot: 무료."),
            ExpenseCategory.Engine),
        new CostGuideEntry(
            L.T("소프트웨어·툴"), Tools,
            L.T("개발과 협업에 쓰는 프로그램 구독."),
            L.T("그래픽 툴, 코드 편집기(IDE), 버전 관리(Perforce 등), 일정·문서 협업 도구."),
            L.T("좌석 수 × 월 요금을 '매달 나가는 돈'에 기록."),
            ExpenseCategory.Software),
        new CostGuideEntry(
            L.T("AI·업무 도구"), Tools,
            L.T("업무에 쓰는 AI·클라우드 서비스. 게임을 돌리는 서버는 '게임 서버·클라우드'에 넣습니다."),
            L.T("LLM 구독, 코딩 에이전트, 생성형 이미지·음성 도구, 클라우드 드라이브."),
            L.T("매달 내는 구독은 '매달 나가는 돈'에 기록."),
            ExpenseCategory.AiAndCloud),
        new CostGuideEntry(
            L.T("비용§장비"), Tools,
            L.T("개발용 PC·모니터·테스트 기기와 콘솔 개발킷."),
            L.T("개발 PC, 테스트용 휴대폰, 콘솔 개발킷(플랫폼 승인 후 구매·대여)."),
            L.T("산 날에 '한 번 낸 돈'으로 기록."),
            ExpenseCategory.Hardware),
        new CostGuideEntry(
            L.T("스토어 등록·심사"), Launch,
            L.T("스토어에 게임을 내기 위한 등록비, 등급분류, 인증 비용."),
            L.T("Steam Direct, 앱 마켓 개발자 등록, 게임물관리위원회 등급분류, 콘솔 인증 대응."),
            L.T("Steam Direct 게임당 100달러(조정 매출 1,000달러를 넘으면 돌려받음). Apple 개발자 프로그램 연 99달러, Google Play 등록 1회 25달러. ") +
            L.T("구글 플레이·원스토어는 IARC 설문으로 연령 등급을 받고, 게임물관리위원회 심의는 수수료가 있습니다(위원회 사이트의 모의 계산으로 확인)."),
            ExpenseCategory.Platform),
        new CostGuideEntry(
            L.T("마케팅"), Launch,
            L.T("게임을 알리고 파는 데 드는 돈."),
            L.T("트레일러·키아트·스토어 이미지, 광고, 행사 부스(BIC·G-STAR 등), 인플루언서·PR."),
            L.T("한 번 낸 돈으로 기록. 매달 나가는 광고비는 '매달 나가는 돈'."),
            ExpenseCategory.Marketing),
        new CostGuideEntry(
            L.T("법무·지식재산"), Launch,
            L.T("상표·계약·저작권을 챙기는 데 드는 돈."),
            L.T("상표 출원, 계약서 검토, 저작권 등록."),
            L.T("한 번 낸 돈으로 기록."),
            ExpenseCategory.Legal),
        new CostGuideEntry(
            L.T("게임 서버·클라우드"), Live,
            L.T("출시 후 게임을 돌리는 서버·저장소·네트워크 비용. 접속자 수와 트래픽에 따라 달라집니다."),
            L.T("AWS: 게임 서버(EC2·GameLift), 저장(S3), 전송(CloudFront·데이터 전송), DB·로그. PlayFab·Photon 같은 게임 백엔드."),
            L.T("청구서 금액을 '매달 나가는 돈'에 기록하고, 크게 바뀌면 금액을 고치고 메모를 남기세요."),
            ExpenseCategory.Server),
        new CostGuideEntry(
            L.T("운영 도구·CS"), Live,
            L.T("라이브 게임을 관리하는 서비스와 고객 대응 비용."),
            L.T("분석·크래시 리포트, 안티치트, 고객 문의(CS) 도구, 커뮤니티 운영."),
            L.T("구독은 '매달 나가는 돈', 일회성은 '한 번 낸 돈'."),
            ExpenseCategory.LiveOps),
        new CostGuideEntry(
            L.T("스토어·결제 수수료"), Live,
            L.T("판매액에서 스토어·결제사가 떼는 몫. 매출을 입금액(수수료를 뺀 금액)으로 기록했다면 따로 넣지 않습니다."),
            L.T("스토어 판매 수수료, 웹 직판의 결제대행(PG) 수수료."),
            L.T("스팀: 게임별 누적 매출 1,000만 달러까지 30%, 5,000만 달러까지 25%, 넘는 부분 20%. 에픽: 제품별로 해마다 첫 100만 달러 0%, 넘는 부분 12%(2025-06부터). ") +
            L.T("구글 플레이(한국): 해마다 첫 100만 달러 15%, 넘는 부분 30%, 정기 구독 15%, 제3자 결제는 4%p 낮음(2026년부터 나라별 새 요율 적용 중). ") +
            L.T("앱스토어: 30%, 소규모 사업자 프로그램 15%(전년도 수익 100만 달러 이하)."),
            ExpenseCategory.StoreFees),
        new CostGuideEntry(
            L.T("임대료"), Company,
            L.T("사무실·공유 오피스 비용."),
            L.T("월세, 관리비, 공유 오피스 좌석."),
            L.T("매달 나가는 돈. 보통 프로젝트를 정하지 않고 회사 공통으로 둡니다."),
            ExpenseCategory.Rent),
        new CostGuideEntry(
            L.T("세무·노무"), Company,
            L.T("세무 기장, 노무 자문, 급여 대행."),
            L.T("세무사 기장료, 노무사 자문료."),
            L.T("매달 나가는 돈, 회사 공통."),
            ExpenseCategory.Tax),
        new CostGuideEntry(
            L.T("기타"), Company,
            L.T("어디에도 맞지 않는 비용."),
            L.T("은행 수수료, 소모품."),
            L.T("자주 쓰게 되면 알맞은 종류로 옮기세요."),
            ExpenseCategory.Other),
    };

    private static IReadOnlyList<GuideSource> CreateSources() => new[]
    {
        new GuideSource(L.T("Steam 수수료·Steam Direct (presskit.gg, 2026-09)"), "https://presskit.gg/field-guides/how-much-does-steam-take"),
        new GuideSource(L.T("Unreal Engine 라이선스(로열티)"), "https://www.unrealengine.com/en-US/license"),
        new GuideSource(L.T("Unity 요금 변경(Personal 한도·Pro 가격)"), "https://unity.com/products/pricing-updates"),
        new GuideSource(L.T("에픽게임즈 스토어 수익 배분(첫 100만 달러)"), "https://store.epicgames.com/en-US/news/epic-games-store-updates-revenue-share-keep-100-of-the-first-1m-per-product-per-year"),
        new GuideSource(L.T("Google Play 서비스 수수료"), "https://support.google.com/googleplay/android-developer/answer/112622"),
        new GuideSource(L.T("App Store 소규모 사업자 프로그램(2026-01)"), "https://adapty.io/blog/app-store-small-business-program/"),
        new GuideSource(L.T("게임 등급분류 안내(토스, 2025-11)"), "https://toss.im/apps-in-toss/blog/game_rating_classification"),
        new GuideSource(L.T("원/달러 환율(YCharts, 2026-10-02)"), "https://ycharts.com/indicators/south_korean_won_to_us_dollar_exchange_rate"),
    };
}
