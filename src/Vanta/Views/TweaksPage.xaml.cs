using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Vanta.Apps;
using Vanta.Core;
using Vanta.Tweaks;

namespace Vanta.Views;

public sealed partial class TweaksPage : UserControl
{
    public ObservableCollection<CardVm> AppCards { get; } = new();
    public ObservableCollection<CardVm> SystemCards { get; } = new();
    public ObservableCollection<CardVm> VisibleAppCards { get; } = new();
    public ObservableCollection<CardVm> VisibleSystemCards { get; } = new();

    public event EventHandler<TaskRequestEventArgs>? TaskRequested;

    public TweaksPage()
    {
        InitializeComponent();
        foreach (var card in CardCatalog.Apps) AppCards.Add(new CardVm(card));
        foreach (var card in CardCatalog.System) SystemCards.Add(new CardVm(card));
        DataContext = this;
        ApplyFilter();
    }

    private IEnumerable<CardVm> AllCards => AppCards.Concat(SystemCards);

    private void SetNotice(string text)
    {
        NoticeBar.Message = text;
        NoticeBar.IsOpen = !string.IsNullOrWhiteSpace(text);
    }

    public void SetRunning(string taskId)
    {
        var card = AllCards.FirstOrDefault(c => c.Actions.Any(a => a.TaskId.Equals(taskId, StringComparison.OrdinalIgnoreCase)));
        card?.SetStatus(new CardStatus("Running...", CardStatusKind.NeedsAdmin));
    }

    public void SetTaskResult(string taskId, bool ok)
    {
        var card = AllCards.FirstOrDefault(c => c.Actions.Any(a => a.TaskId.Equals(taskId, StringComparison.OrdinalIgnoreCase)));
        if (card is null) return;
        if (!ok)
        {
            card.SetStatus(new CardStatus("Last run had a problem", CardStatusKind.Custom));
            SetNotice("The last task did not finish cleanly. Open Activity for the full log.");
            return;
        }

        SetNotice("");
        if (taskId.Contains("restore", StringComparison.OrdinalIgnoreCase)
            || taskId.Contains("reset", StringComparison.OrdinalIgnoreCase))
        {
            card.SetStatus(new CardStatus("Restored", CardStatusKind.NotApplied));
        }
        else if (taskId.Contains("install", StringComparison.OrdinalIgnoreCase)
                 || taskId.Contains("update", StringComparison.OrdinalIgnoreCase))
        {
            card.SetStatus(new CardStatus("Installed", CardStatusKind.Applied));
        }
        else if (taskId.EndsWith("_off", StringComparison.OrdinalIgnoreCase))
        {
            card.SetStatus(new CardStatus("Disabled", CardStatusKind.AppliedOutside));
        }
        else if (taskId.EndsWith("_on", StringComparison.OrdinalIgnoreCase))
        {
            card.SetStatus(new CardStatus("Enabled", CardStatusKind.Applied));
        }
        else if (taskId.EndsWith("_open", StringComparison.OrdinalIgnoreCase)
                 || taskId.EndsWith("_page", StringComparison.OrdinalIgnoreCase)
                 || taskId.Equals("npp_defaults", StringComparison.OrdinalIgnoreCase))
        {
            card.SetStatus(new CardStatus("Opened", CardStatusKind.AppliedOutside));
        }
        else if (taskId.Equals("prio_set", StringComparison.OrdinalIgnoreCase))
        {
            card.SetStatus(new CardStatus("Applied", CardStatusKind.Applied));
        }
        else
        {
            card.SetStatus(new CardStatus("Applied", CardStatusKind.Applied));
        }
    }

    private void Action_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not ActionVm action) return;
        var payload = new Dictionary<string, string>();

        if (action.TaskId.Equals("prio_set", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryParsePriority(action.Card.PriorityText, out var value))
            {
                SetNotice("Priority must be a whole number from 0 to 63.");
                return;
            }
            payload["value"] = value.ToString(CultureInfo.InvariantCulture);
            SettingsStore.Current.PriorityDefault = value;
            SettingsStore.Save();
        }

        SetNotice("");
        TaskRequested?.Invoke(this, new TaskRequestEventArgs(action.TaskId, payload));
    }

    private static bool TryParsePriority(string raw, out int value)
    {
        raw = (raw ?? "").Trim();
        if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return int.TryParse(raw[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value) && value is >= 0 and <= 63;
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value is >= 0 and <= 63;
    }

    private void PriorityPreset_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox combo && combo.DataContext is CardVm card && combo.SelectedItem is PriorityPresetVm preset)
        {
            card.PriorityText = preset.Value.ToString(CultureInfo.InvariantCulture);
            SetNotice("");
        }
    }

    private void Search_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => ApplyFilter();

    private void ApplyFilter()
    {
        var query = (SearchBox.Text ?? "").Trim();
        Fill(VisibleAppCards, AppCards, query);
        Fill(VisibleSystemCards, SystemCards, query);

        AppCountText.Text = query.Length == 0 ? AppCards.Count.ToString(CultureInfo.InvariantCulture)
            : VisibleAppCards.Count + " / " + AppCards.Count;
        SystemCountText.Text = query.Length == 0 ? SystemCards.Count.ToString(CultureInfo.InvariantCulture)
            : VisibleSystemCards.Count + " / " + SystemCards.Count;
        NoAppsText.Visibility = VisibleAppCards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NoSystemText.Visibility = VisibleSystemCards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void Fill(ObservableCollection<CardVm> target, IEnumerable<CardVm> source, string query)
    {
        target.Clear();
        foreach (var card in source)
        {
            if (query.Length == 0
                || card.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                || card.Kind.Contains(query, StringComparison.OrdinalIgnoreCase)
                || card.Tagline.Contains(query, StringComparison.OrdinalIgnoreCase)
                || card.Chips.Any(c => c.Contains(query, StringComparison.OrdinalIgnoreCase)))
            {
                target.Add(card);
            }
        }
    }
}

public sealed class CardVm : INotifyPropertyChanged
{
    private CardStatus _status;
    private string _priorityText;

    public CardVm(ToolCard card)
    {
        Card = card;
        Actions = card.Actions.Select(action => new ActionVm(this, action)).ToList();
        _status = InitialStatus(card);
        _priorityText = Math.Clamp(SettingsStore.Current.PriorityDefault, 0, 63).ToString(CultureInfo.InvariantCulture);
    }

    public ToolCard Card { get; }
    public List<ActionVm> Actions { get; }

    public string Title => Card.Title;
    public string Kind => Card.Kind;
    public string Tagline => Card.Tagline;
    public string Description => Card.Description;
    public string Glyph => Card.Glyph;
    public List<string> Chips => Card.Chips;
    public List<PriorityPresetVm> PriorityPresets { get; } = SystemTweaks.PriorityChoices
        .Select(p => new PriorityPresetVm(p.Label + "  (" + p.Value + ")", p.Value))
        .ToList();
    public bool IsPriority => Card.IsPriority;
    public Visibility PriorityVisibility => Card.IsPriority ? Visibility.Visible : Visibility.Collapsed;

    public override string ToString() => Title;

    public string StatusText => _status.Text;
    public Brush StatusBrush => _status.Kind switch
    {
        CardStatusKind.Applied => ThemeManager.Success,
        CardStatusKind.Partial => ThemeManager.Warning,
        CardStatusKind.NeedsAdmin => ThemeManager.Accent,
        CardStatusKind.Custom => ThemeManager.Danger,
        CardStatusKind.AppliedOutside => ThemeManager.Muted,
        _ => ThemeManager.Muted
    };

    public string PriorityText
    {
        get => _priorityText;
        set
        {
            if (_priorityText == value) return;
            _priorityText = value;
            OnPropertyChanged();
        }
    }

    public void SetStatus(CardStatus status)
    {
        _status = status;
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusBrush));
    }

    private static CardStatus InitialStatus(ToolCard card)
    {
        var group = card.Title switch
        {
            "True black (OLED) theme" => "oled",
            "Scheduler priority" => "prio",
            "Heterogeneous scheduling" => "hetero",
            _ => null
        };
        return group is not null && TweakEngine.HasSnapshot(group)
            ? new CardStatus("Applied", CardStatusKind.Applied)
            : new CardStatus("Ready", CardStatusKind.NotApplied);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class PriorityPresetVm
{
    public PriorityPresetVm(string label, int value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; set; }
    public int Value { get; set; }
}

public sealed class ActionVm
{
    public ActionVm(CardVm card, CardAction action)
    {
        Card = card;
        Action = action;
    }

    public CardVm Card { get; }
    public CardAction Action { get; }
    public string TaskId => Action.TaskId;
    public string Text => Action.Text;
    public string Glyph => Action.Glyph;
    public bool Primary => Action.Primary;
    public Visibility PrimaryVisibility => Action.Primary ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SecondaryVisibility => Action.Primary ? Visibility.Collapsed : Visibility.Visible;
}
