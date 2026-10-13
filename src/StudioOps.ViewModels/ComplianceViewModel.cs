using System.Collections.ObjectModel;
using StudioOps.Core.Models;
using StudioOps.Core.Services;
using StudioOps.ViewModels.Infrastructure;

namespace StudioOps.ViewModels;

public sealed class ReminderRow : ObservableObject
{
    private readonly Action<ReminderRow> _onDoneChanged;
    private bool _isDone;

    public ReminderRow(Reminder model, Action<ReminderRow> onDoneChanged)
    {
        Model = model;
        _isDone = model.Done;
        _onDoneChanged = onDoneChanged;
    }

    public Reminder Model { get; }
    public string DateText => Fmt.DateWithDay(Model.Date);
    public string Title => Model.Title;
    public string Note => Model.Note;

    public bool IsDone
    {
        get => _isDone;
        set
        {
            if (SetProperty(ref _isDone, value))
            {
                _onDoneChanged(this);
            }
        }
    }
}

public sealed class ComplianceViewModel : PageViewModel
{
    private Option<int> _window;
    private int _appliedSettingWindow;
    private ReminderRow? _selectedReminder;
    private string _newReminderTitle = "";
    private DateTime? _newReminderDate;
    private string _newReminderNote = "";
    private string _reminderError = "";

    public ComplianceViewModel(StudioSession session) : base(session)
    {
        WindowOptions = new ObservableCollection<Option<int>>
        {
            new(14, L.T("2주")),
            new(30, L.T("30일")),
            new(60, L.T("60일")),
            new(90, L.T("90일")),
            new(180, L.T("6개월")),
        };
        _appliedSettingWindow = session.Settings.AlertWindowDays;
        _window = EnsureWindowOption(_appliedSettingWindow);

        AddReminderCommand = new RelayCommand(AddReminder);
        DeleteReminderCommand = new RelayCommand(DeleteReminder, () => _selectedReminder is not null);
        CompleteItemCommand = new RelayCommand<DueRow>(CompleteItem, row => row?.IsReminder == true);
        _newReminderDate = InputParser.ToDateTime(session.Today.AddDays(7));
    }

    public override string Title => L.T("일정·신고");

    public override string Subtitle => L.T("원천세·4대보험·간이지급명세서 기한과 인력·외주 일정");

    public ObservableCollection<Option<int>> WindowOptions { get; }

    public Option<int> Window
    {
        get => _window;
        set
        {
            // 화면을 떠날 때 WPF가 콤보박스 선택을 null로 되돌려 보내므로 무시합니다.
            if (value is not null && SetProperty(ref _window, value))
            {
                RebuildItems();
            }
        }
    }

    public ObservableCollection<DueRow> Items { get; } = new();

    public bool HasItems => Items.Count > 0;

    public string Disclaimer =>
        L.T("기한이 토·일요일이나 공휴일이면 다음 영업일로 계산합니다(공휴일 목록은 설정에서 관리). 원천세는 지급한 달의 다음 달 10일, 사업소득 간이지급명세서는 다음 달 말일, 근로소득 간이지급명세서는 2026년 지급분까지 반기(7월 말·1월 말)·2027년 지급분부터 매월입니다. 실제 신고는 세무대리인 일정과 대조하세요.");

    public ObservableCollection<ReminderRow> Reminders { get; } = new();

    public ReminderRow? SelectedReminder
    {
        get => _selectedReminder;
        set
        {
            if (SetProperty(ref _selectedReminder, value))
            {
                DeleteReminderCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string NewReminderTitle { get => _newReminderTitle; set => SetProperty(ref _newReminderTitle, value); }

    public DateTime? NewReminderDate { get => _newReminderDate; set => SetProperty(ref _newReminderDate, value); }

    public string NewReminderNote { get => _newReminderNote; set => SetProperty(ref _newReminderNote, value); }

    public string ReminderError { get => _reminderError; private set => SetProperty(ref _reminderError, value); }

    public RelayCommand AddReminderCommand { get; }

    public RelayCommand DeleteReminderCommand { get; }

    public RelayCommand<DueRow> CompleteItemCommand { get; }

    public override void Refresh()
    {
        // 설정에서 기본 표시 기간을 바꿨으면 반영합니다(목록에 없는 값은 새 항목으로 추가).
        var setting = Session.Settings.AlertWindowDays;
        if (setting != _appliedSettingWindow)
        {
            _appliedSettingWindow = setting;
            _window = EnsureWindowOption(setting);
            OnPropertyChanged(nameof(Window));
        }

        RebuildItems();
        RebuildReminders();
    }

    private Option<int> EnsureWindowOption(int days)
    {
        var existing = WindowOptions.FirstOrDefault(o => o.Value == days);
        if (existing is not null)
        {
            return existing;
        }

        var option = new Option<int>(days, L.F("기간§{0}일", days));
        var index = WindowOptions.TakeWhile(o => o.Value < days).Count();
        WindowOptions.Insert(index, option);
        return option;
    }

    private void RebuildItems()
    {
        var today = Session.Today;
        Items.Clear();
        foreach (var item in ComplianceScheduler.Generate(Session.Data, today, _window.Value))
        {
            Items.Add(new DueRow(item, today));
        }

        OnPropertyChanged(nameof(HasItems));
    }

    private void RebuildReminders()
    {
        Reminders.Clear();
        foreach (var r in Session.Data.Reminders.OrderBy(r => r.Done).ThenBy(r => r.Date))
        {
            Reminders.Add(new ReminderRow(r, OnReminderDoneChanged));
        }

        SelectedReminder = null;
    }

    private void OnReminderDoneChanged(ReminderRow row)
    {
        row.Model.Done = row.IsDone;
        if (!CommitChange(row.IsDone ? L.F("완료: {0}", row.Title) : L.F("다시 열기: {0}", row.Title)))
        {
            return;
        }

        RebuildItems();
    }

    private void AddReminder()
    {
        var date = InputParser.ToDateOnly(NewReminderDate);
        if (string.IsNullOrWhiteSpace(NewReminderTitle))
        {
            ReminderError = L.T("할 일을 입력하세요.");
            return;
        }

        if (date is null)
        {
            ReminderError = L.T("날짜를 입력하세요.");
            return;
        }

        ReminderError = "";
        Session.Data.Reminders.Add(new Reminder { Title = NewReminderTitle.Trim(), Date = date.Value, Note = NewReminderNote.Trim() });
        if (!CommitChange(L.F("메모 추가: {0}", NewReminderTitle.Trim())))
        {
            return;
        }

        NewReminderTitle = "";
        NewReminderNote = "";
        Refresh();
    }

    private void DeleteReminder()
    {
        if (_selectedReminder is null || !Dialogs.Confirm(L.F("'{0}' 메모를 삭제할까요?", _selectedReminder.Title), L.T("메모 삭제")))
        {
            return;
        }

        Session.Data.Reminders.Remove(_selectedReminder.Model);
        if (!CommitChange(L.T("메모 삭제")))
        {
            return;
        }

        Refresh();
    }

    private void CompleteItem(DueRow? row)
    {
        var reminder = row?.Item.ReminderId is { } id ? Session.Data.Reminders.FirstOrDefault(r => r.Id == id) : null;
        if (reminder is null)
        {
            return;
        }

        reminder.Done = true;
        if (!CommitChange(L.F("완료: {0}", reminder.Title)))
        {
            return;
        }

        Refresh();
    }
}
