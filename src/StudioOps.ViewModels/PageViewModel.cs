using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

/// <summary>왼쪽 메뉴의 화면 하나.</summary>
public abstract class PageViewModel : ObservableObject
{
    protected PageViewModel(StudioSession session)
    {
        Session = session;
    }

    public abstract string Title { get; }

    public abstract string Subtitle { get; }

    protected StudioSession Session { get; }

    protected IDialogService Dialogs => Session.Dialogs;

    /// <summary>화면에 들어올 때마다 데이터에서 다시 계산합니다.</summary>
    public abstract void Refresh();

    /// <summary>파일 열기·되살리기로 데이터 전체가 바뀐 뒤. 편집 중이던 내용은 버리고 새로 그립니다.</summary>
    public virtual void OnDataReplaced() => Refresh();

    /// <summary>
    /// 바꾼 내용을 파일에 저장합니다. 저장하려는데 파일이 다른 곳에서 바뀌어 사용자가 '다시 불러오기'를 고르면
    /// 데이터가 통째로 바뀌고(화면은 이미 새로 그려짐) false를 돌려줍니다. 그때는 예전 데이터로 편집 칸을 다시 채우지 마세요.
    /// </summary>
    protected bool CommitChange(string message)
    {
        var before = Session.Data;
        Session.Commit(message);
        return ReferenceEquals(before, Session.Data);
    }

    /// <summary>화면 안의 특정 부분(탭)으로 바로 가기. 예: 외주 화면의 "orders".</summary>
    public virtual void ShowSection(string section)
    {
    }
}

public sealed class NavItem
{
    public NavItem(string key, string title, string glyph, PageViewModel page, bool startsGroup = false)
    {
        Key = key;
        Title = title;
        Glyph = glyph;
        Page = page;
        StartsGroup = startsGroup;
    }

    public string Key { get; }

    public string Title { get; }

    /// <summary>Segoe MDL2 Assets 글리프 문자.</summary>
    public string Glyph { get; }

    public PageViewModel Page { get; }

    /// <summary>메뉴에서 앞 항목과 간격을 두고 새 묶음을 시작하는지(사용법·파일·설정).</summary>
    public bool StartsGroup { get; }
}
