using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace Marstek.Monitor.App.Localization;

/// <summary>UI strings from embedded JSON files (en, uk, ru). Missing keys fall back to English, then to the key.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();
    public static readonly string[] Languages = { "en", "uk", "ru" };

    private Dictionary<string, string> _current = Load("en");
    private readonly Dictionary<string, string> _english = Load("en");

    public event PropertyChangedEventHandler? PropertyChanged;
    public string Language { get; private set; } = "en";

    public string this[string key] => _current.TryGetValue(key, out var v) ? v : _english.GetValueOrDefault(key, key);

    public static string F(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, Instance[key], args);

    /// <summary>"system" follows the OS language and falls back to English.</summary>
    public void SetLanguage(string setting)
    {
        var lang = Resolve(setting, CultureInfo.InstalledUICulture.TwoLetterISOLanguageName);
        Language = lang;
        _current = Load(lang);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(lang);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
    }

    /// <summary>"system" uses the OS language when it is supported, otherwise English. An unknown explicit value also gives English.</summary>
    public static string Resolve(string setting, string systemLanguage)
    {
        var lang = setting == "system" ? systemLanguage : setting;
        return Languages.Contains(lang) ? lang : "en";
    }

    public static Dictionary<string, string> Load(string lang)
    {
        var asm = typeof(Loc).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith($"Strings.{lang}.json", StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(name)!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }
}

/// <summary>XAML: Text="{loc:T main.load}" binds to the localized string and updates when the language changes.</summary>
public sealed class TExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider)
        => new Binding($"[{Key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay };
}
