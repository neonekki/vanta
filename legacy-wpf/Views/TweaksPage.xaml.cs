using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Vanta.Apps;
using Vanta.Core;
using Vanta.Tweaks;

namespace Vanta.Views;

public partial class TweaksPage : UserControl
{
    public ObservableCollection<CardVm> AppCards { get; } = new();
    public ObservableCollection<CardVm> SystemCards { get; } = new();
    public event EventHandler<TaskRequestEventArgs>? TaskRequested;

    public TweaksPage()
    {
        InitializeComponent();
        foreach (var card in CardCatalog.Apps) AppCards.Add(new CardVm(card));
        foreach (var card in CardCatalog.System) SystemCards.Add(new CardVm(card));
        DataContext = this;
    }

    private void SetNotice(string text)
    {
        Notice.Text = text;
    }

    private IEnumerable<CardVm> AllCards => AppCards.Concat(SystemCards);

    public void SetRunning(string taskId)
    {
        foreach (var card in AllCards)
        {
            if (card.Actions.Any(a => a.TaskId.Equals(taskId, StringComparison.OrdinalIgnoreCase)))
            {
                card.SetStatus(new CardStatus("Running…", CardStatusKind.NeedsAdmin));
                return;
            }
        }
    }

    public void SetTaskResult(string taskId, bool ok)
    {
        foreach (var card in AllCards)
        {
            if (!card.Actions.Any(a => a.TaskId.Equals(taskId, StringComparison.OrdinalIgnoreCase))) continue;
            if (!ok)
            {
                card.SetStatus(new CardStatus("Last run had a problem", CardStatusKind.Custom));
                return;
            }
            if (taskId.Contains("restore", StringComparison.OrdinalIgnoreCase)
                || taskId.Contains("reset", StringComparison.OrdinalIgnoreCase))
            {
                card.SetStatus(new CardStatus("Restored", CardStatusKind.NotApplied));
            }
            else if (taskId.Contains("install", StringComparison.OrdinalIgnoreCase)
                     || taskId.Contains("update", StringComparison.OrdinalIgnoreCase))
            {
                card.SetStatus(new CardStatus("Installed / updated", CardStatusKind.Applied));
            }
            else if (taskId.EndsWith("_off", StringComparison.OrdinalIgnoreCase))
            {
                card.SetStatus(new CardStatus("Disabled", CardStatusKind.Applied));
            }
            else if (taskId.Contains("open", StringComparison.OrdinalIgnoreCase)
                     || taskId.Contains("page", StringComparison.OrdinalIgnoreCase)
                     || taskId.Contains("defaults", StringComparison.OrdinalIgnoreCase))
            {
                card.SetStatus(new CardStatus("Done", CardStatusKind.NotApplied));
            }
            else
            {
                card.SetStatus(new CardStatus("Applied", CardStatusKind.Applied));
            }
            return;
        }
    }

    private void Action_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not ActionVm action) return;
        var payload = new Dictionary<string, string>();
        if (action.TaskId.Equals("prio_set", StringComparison.OrdinalIgnoreCase))
        {
            var raw = action.Card.PriorityText.Trim();
            var parsed = raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? int.TryParse(raw[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hexValue) ? hexValue : -1
                : int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var decValue) ? decValue : -1;
            if (parsed is < 0 or > 63)
            {
                SetNotice("Priority must be a whole number from 0 to 63.");
                return;
            }
            payload["value"] = parsed.ToString(CultureInfo.InvariantCulture);
            SettingsStore.Current.PriorityDefault = parsed;
            SettingsStore.Save();
        }
        SetNotice("");
        TaskRequested?.Invoke(this, new TaskRequestEventArgs(action.TaskId, payload));
    }

    private void PriorityPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not CardVm card) return;
        if (element.Tag is string value) card.PriorityText = value;
        SetNotice("");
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
        var group = Card.Title switch
        {
            "True black (OLED) theme" => "oled",
            "Scheduler priority" => "prio",
            "Heterogeneous scheduling" => "hetero",
            _ => null
        };
        _status = group is not null && TweakEngine.HasSnapshot(group)
            ? new CardStatus("Applied", CardStatusKind.Applied)
            : new CardStatus("Ready", CardStatusKind.NotApplied);
        _priorityText = Math.Clamp(SettingsStore.Current.PriorityDefault, 0, 63).ToString(CultureInfo.InvariantCulture);
    }

    public ToolCard Card { get; }
    public List<ActionVm> Actions { get; }
    public Visibility PriorityVisibility => Card.IsPriority ? Visibility.Visible : Visibility.Collapsed;

    public string StatusText => _status.Text;
    public Brush StatusBrush => (Brush)Application.Current.FindResource(_status.Kind switch
    {
        CardStatusKind.Applied => "Success",
        CardStatusKind.Partial => "Warning",
        CardStatusKind.NeedsAdmin => "Accent",
        CardStatusKind.Custom => "Danger",
        CardStatusKind.AppliedOutside => "TextMid",
        _ => "TextDim"
    });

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

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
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
}
