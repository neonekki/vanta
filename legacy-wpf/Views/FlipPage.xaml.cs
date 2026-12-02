using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using Vanta.Core;
using Vanta.Flip;

namespace Vanta.Views;

public partial class FlipPage : UserControl
{
    private bool _scanning;
    private bool _busy;

    public List<FlipMode> Modes { get; } = FlipModes.All;
    public ObservableCollection<GameVm> Games { get; } = new();
    public ICollectionView GamesView { get; }

    public FlipPage()
    {
        InitializeComponent();
        GamesView = CollectionViewSource.GetDefaultView(Games);
        GamesView.Filter = FilterGame;
        DataContext = this;
        Games.CollectionChanged += (_, _) => UpdateCounts();
        Loaded += async (_, _) =>
        {
            if (ModeList.SelectedItem is null)
                ModeList.SelectedItem = Modes.FirstOrDefault(m => m.Id == "indep") ?? Modes.FirstOrDefault();
            if (!_scanning && Games.Count == 0) await ScanAsync();
        };
    }

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private void SetStatus(string text, string brushKey = "TextDim")
    {
        FlipStatus.Text = text;
        FlipStatus.Foreground = Res(brushKey);
    }

    private bool FilterGame(object item)
    {
        if (item is not GameVm game) return false;
        var query = SearchBox.Text.Trim();
        if (query.Length == 0) return true;
        return game.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
               || game.Path.Contains(query, StringComparison.OrdinalIgnoreCase)
               || game.Source.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateCounts()
    {
        var visible = GamesView.Cast<object>().Count();
        GameCountText.Text = visible + (visible == 1 ? " found" : " found");
        EmptyText.Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateSelection()
    {
        var count = Games.Count(g => g.Selected);
        SelectionText.Text = count + (count == 1 ? " game selected" : " games selected");
        ApplyButton.Content = count > 0 ? "Apply to " + count : "Apply";
        ApplyButton.IsEnabled = count > 0 && !_busy;
        RestoreButton.IsEnabled = count > 0 && !_busy;
        RefreshButton.IsEnabled = !_busy && !_scanning;
    }

    private async Task ScanAsync()
    {
        if (_scanning) return;
        _scanning = true;
        UpdateSelection();
        SetStatus("Scanning installed games...", "TextMid");

        var keep = Games.Where(g => g.Selected).Select(g => g.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = Games.Where(g => g.Source == "Added").Select(g => g.Path).ToList();
        try
        {
            var infos = await Task.Run(() =>
            {
                var merged = new Dictionary<string, GameInfo>(StringComparer.OrdinalIgnoreCase);
                foreach (var game in GameScanner.GetInstalledGames()) merged[game.Path] = game;
                foreach (var path in added)
                {
                    if (!File.Exists(path) || merged.ContainsKey(path)) continue;
                    merged[path] = new GameInfo(Path.GetFileNameWithoutExtension(path), "Added", path);
                }
                foreach (var entry in FlipStore.Current.Entries)
                {
                    if (!File.Exists(entry.ExePath) || merged.ContainsKey(entry.ExePath)) continue;
                    merged[entry.ExePath] = new GameInfo(Path.GetFileNameWithoutExtension(entry.ExePath), "Tracked", entry.ExePath);
                }
                return merged.Values.OrderBy(g => g.Game, StringComparer.OrdinalIgnoreCase).ToList();
            });

            var vms = await Task.Run(() => infos.Select(info => new GameVm(info)
            {
                Icon = Win32.FileIcon(info.Path, 32)
            }).ToList());

            Games.Clear();
            foreach (var vm in vms)
            {
                vm.Selected = keep.Contains(vm.Path);
                vm.PropertyChanged += Game_PropertyChanged;
                Games.Add(vm);
            }

            LoadFlags();
            UpdateCounts();
            UpdateSelection();
            SetStatus(Games.Count == 0
                ? "No installed games were found. Add an .exe by hand."
                : Games.Count + " game(s) found. Check the ones to change, then Apply.", Games.Count == 0 ? "Warning" : "TextDim");
        }
        catch (Exception ex)
        {
            SetStatus("Scan failed: " + ex.Message, "Danger");
        }
        finally
        {
            _scanning = false;
            UpdateSelection();
        }
    }

    private void Game_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GameVm.Selected)) UpdateSelection();
    }

    private void LoadFlags()
    {
        var map = FlipEngine.ReadRegistryMap();
        foreach (var game in Games)
        {
            var tracked = FlipStore.Tracked(game.Path) is not null;
            if (map.TryGetValue(game.Path, out var entry))
            {
                var flags = entry.Flags is int value ? "0x" + value.ToString("X") : "entry without flags";
                game.Flags = tracked ? flags + "  ·  Vanta" : flags;
            }
            else game.Flags = tracked ? "tracked" : "";
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ScanAsync();

    private void AddExe_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a game executable",
            Filter = "Programs (*.exe)|*.exe",
            Multiselect = true,
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;
        var added = 0;
        foreach (var path in dialog.FileNames)
        {
            if (Games.Any(g => g.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) continue;
            var vm = new GameVm(new GameInfo(Path.GetFileNameWithoutExtension(path), "Added", path))
            {
                Selected = true,
                Icon = Win32.FileIcon(path, 32)
            };
            vm.PropertyChanged += Game_PropertyChanged;
            Games.Add(vm);
            added++;
        }
        if (added > 0)
        {
            LoadFlags();
            GamesView.Refresh();
            UpdateCounts();
            UpdateSelection();
            SetStatus(added + " executable(s) added.", "TextMid");
        }
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        GamesView.Refresh();
        UpdateCounts();
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var game in GamesView.Cast<object>().OfType<GameVm>()) game.Selected = true;
    }

    private void ClearSelection_Click(object sender, RoutedEventArgs e)
    {
        foreach (var game in Games) game.Selected = false;
    }

    private void ModeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var mode = ModeList.SelectedItem as FlipMode;
        CustomPanel.Visibility = mode?.Id == "custom" ? Visibility.Visible : Visibility.Collapsed;
        RiskNote.Visibility = mode?.Risky == true ? Visibility.Visible : Visibility.Collapsed;
        if (mode?.Id == "custom" && string.IsNullOrWhiteSpace(CustomHex.Text)) CustomHex.Text = "211";
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        var selected = Games.Where(g => g.Selected).Select(g => g.Path).ToList();
        var mode = ModeList.SelectedItem as FlipMode;
        if (mode is null || selected.Count == 0) return;

        var flags = mode.Flags ?? 0;
        if (mode.Id == "custom")
        {
            if (!FlipModes.TryParseCustom(CustomHex.Text, out flags))
            {
                SetStatus("The custom value must be hexadecimal from 1 to FFFF.", "Danger");
                CustomHex.Focus();
                return;
            }
        }

        _busy = true;
        UpdateSelection();
        SetStatus("Applying " + mode.Name + " to " + selected.Count + " game(s)...", "Accent");
        try
        {
            var result = await FlipEngine.ApplyAsync(selected, mode, flags,
                FsoCheck.IsChecked == true, DpiCheck.IsChecked == true, line => SetStatus(line, "TextMid"));
            FlipStore.Save();
            LoadFlags();
            var brush = result.Failed > 0 ? "Warning" : "Success";
            SetStatus(result.Message, brush);
        }
        catch (Exception ex)
        {
            SetStatus("Apply failed: " + ex.Message, "Danger");
        }
        finally
        {
            _busy = false;
            UpdateSelection();
        }
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        var selected = Games.Where(g => g.Selected).Select(g => g.Path).ToList();
        if (selected.Count == 0) return;
        _busy = true;
        UpdateSelection();
        SetStatus("Restoring " + selected.Count + " game(s)...", "Accent");
        try
        {
            var result = FlipEngine.Revert(selected, line => SetStatus(line, "TextMid"));
            FlipStore.Save();
            LoadFlags();
            SetStatus(result.Message, result.Failed > 0 ? "Warning" : "Success");
        }
        catch (Exception ex)
        {
            SetStatus("Restore failed: " + ex.Message, "Danger");
        }
        finally
        {
            _busy = false;
            UpdateSelection();
        }
    }
}

public sealed class GameVm : INotifyPropertyChanged
{
    private bool _selected;
    private string _flags = "";

    public GameVm(GameInfo info)
    {
        Path = info.Path;
        Name = info.Game;
        Source = info.Source;
    }

    public string Path { get; }
    public string Name { get; }
    public string Source { get; }
    public ImageSource? Icon { get; init; }

    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            OnPropertyChanged();
        }
    }

    public string Flags
    {
        get => _flags;
        set
        {
            if (_flags == value) return;
            _flags = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
