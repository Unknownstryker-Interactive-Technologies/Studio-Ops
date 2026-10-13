using System.ComponentModel;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace StudioOps.App.Infrastructure;

/// <summary>번역된 글자 하나. 언어를 바꾸면 <see cref="Value"/>가 바뀌었다고 알려 화면 글자가 바로 바뀝니다.</summary>
public sealed class LocItem : INotifyPropertyChanged
{
    private static readonly Dictionary<string, LocItem> Items = new(StringComparer.Ordinal);

    static LocItem()
    {
        L.LanguageChanged += (_, _) =>
        {
            foreach (var item in Items.Values)
            {
                item.PropertyChanged?.Invoke(item, new PropertyChangedEventArgs(nameof(Value)));
            }
        };
    }

    private LocItem(string key) => Key = key;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Key { get; }

    public string Value => L.T(Key);

    public static LocItem For(string key)
    {
        if (!Items.TryGetValue(key, out var item))
        {
            item = new LocItem(key);
            Items[key] = item;
        }

        return item;
    }
}

/// <summary>
/// XAML의 화면 글자: <c>Text="{l:T '저장'}"</c>. 한국어 원문이 번역 키입니다(번역표: StudioOps.Core/Localization/en).
/// 언어를 바꾸면 바로 바뀌도록 바인딩으로 넣습니다(스타일의 Setter와 템플릿 안에서도 동작).
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension : MarkupExtension
{
    public TExtension()
    {
    }

    public TExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new Binding(nameof(LocItem.Value)) { Source = LocItem.For(Key), Mode = BindingMode.OneWay };
        var target = serviceProvider.GetService(typeof(IProvideValueTarget)) as IProvideValueTarget;
        return target?.TargetObject switch
        {
            Setter => binding,
            _ when target?.TargetProperty is DependencyProperty || target?.TargetObject is not DependencyObject => binding.ProvideValue(serviceProvider),
            _ => L.T(Key),
        };
    }
}

/// <summary>언어에 맞는 날짜·숫자 형식(DatePicker·달력 포함).</summary>
public static class LanguageCulture
{
    /// <summary>영어: 미국 영어에 날짜만 yyyy-MM-dd(앱의 다른 날짜 표시와 같게).</summary>
    public static CultureInfo For(AppLanguage language)
    {
        if (language != AppLanguage.English)
        {
            return CultureInfo.GetCultureInfo("ko-KR");
        }

        var english = (CultureInfo)CultureInfo.GetCultureInfo("en-US").Clone();
        english.DateTimeFormat.ShortDatePattern = "yyyy-MM-dd";
        english.DateTimeFormat.LongDatePattern = "dddd, MMMM d, yyyy";
        return english;
    }

    public static void Apply(AppLanguage language)
    {
        var culture = For(language);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
    }
}
