using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Globalization;
using Coreloom.Core.Settings;
using Coreloom.ViewModels.Infrastructure;
using Coreloom.ViewModels.Pages;
using Coreloom.ViewModels.Services;

namespace Coreloom.ViewModels.Overlay;

/// <summary>A reading that can be shown on the overlay (a checkbox in its settings).</summary>
public sealed class OverlayItemOptionViewModel : ObservableObject
{
    private readonly OverlaySettingsViewModel _owner;

    public OverlayItemOptionViewModel(OverlaySettingsViewModel owner, string id, string name)
    {
        _owner = owner;
        Id = id;
        Name = name;
    }

    public string Id { get; }

    public string Name { get; }

    /// <summary>A line on what it is and where it comes from, for the readings that need one (since 2.1.0).</summary>
    public string? Hint { get; init; }

    public bool IsShown
    {
        get => _owner.IsShown(Id);
        set => _owner.SetShown(Id, value);
    }

    internal void Refresh() => OnPropertyChanged(nameof(IsShown));
}

/// <summary>A line of the overlay in its settings: the readings it can show and its size (S, M or L).</summary>
public sealed class OverlayItemGroupViewModel : ObservableObject
{
    private readonly OverlaySettingsViewModel _owner;

    public OverlayItemGroupViewModel(OverlaySettingsViewModel owner, OverlayGroup group, string name, IReadOnlyList<OverlayItemOptionViewModel> items)
    {
        _owner = owner;
        Group = group;
        Name = name;
        Items = items;
    }

    public OverlayGroup Group { get; }

    public string Name { get; }

    public IReadOnlyList<OverlayItemOptionViewModel> Items { get; }

    public IReadOnlyList<Option<OverlaySize>> SizeOptions { get; } =
        [new(OverlaySize.Compact, "S"), new(OverlaySize.Standard, "M"), new(OverlaySize.Expanded, "L")];

    /// <summary>The line's size: S (compact), M (standard) or L (expanded).</summary>
    public Option<OverlaySize> SelectedSize
    {
        get => SizeOptions.First(o => o.Value == _owner.GroupSize(Group));
        set
        {
            if (value is not null)
            {
                _owner.SetGroupSize(Group, value.Value);
            }
        }
    }

    /// <summary>Only lines have a size each; the panels follow the overlay's.</summary>
    public bool ShowsSize => _owner.IsLines;

    internal void Refresh()
    {
        OnPropertyChanged(nameof(SelectedSize));
        OnPropertyChanged(nameof(ShowsSize));
    }
}

/// <summary>A game with a place of its own for the overlay (× forgets it).</summary>
public sealed record OverlayGamePlacementChip(string Program, string PlaceText, IRelayCommand RemoveCommand) : StaticRecord;

/// <summary>One of the eight places the overlay can sit (a cell in the position picker).</summary>
public sealed class OverlayPositionOptionViewModel : ObservableObject
{
    private readonly OverlaySettingsViewModel _owner;

    public OverlayPositionOptionViewModel(OverlaySettingsViewModel owner, OverlayPosition position, string name, int row, int column)
    {
        _owner = owner;
        Position = position;
        Name = name;
        Row = row;
        Column = column;
        SelectCommand = new RelayCommand(() => _owner.Position = Position);
    }

    public OverlayPosition Position { get; }

    public string Name { get; }

    public int Row { get; }

    public int Column { get; }

    public bool IsSelected => _owner.Position == Position;

    public IRelayCommand SelectCommand { get; }

    internal void Refresh() => OnPropertyChanged(nameof(IsSelected));
}

/// <summary>A color dot (text or background).</summary>
public sealed class OverlayColorOption : ObservableObject
{
    private readonly Func<string> _current;

    public OverlayColorOption(string name, string hex, Func<string> current, Action<string> select)
    {
        Name = name;
        Hex = hex;
        _current = current;
        SelectCommand = new RelayCommand(() => select(Hex));
    }

    public string Name { get; }

    public string Hex { get; }

    public bool IsSelected => string.Equals(_current(), Hex, StringComparison.OrdinalIgnoreCase);

    public IRelayCommand SelectCommand { get; }

    internal void Refresh() => OnPropertyChanged(nameof(IsSelected));
}

/// <summary>
/// The in-game overlay's settings card on the Graphics page: on or off, the hotkey, what it shows, where it sits and how
/// it looks. Every change is saved and shows right away, on the overlay and in the card's live preview.
/// </summary>
public sealed class OverlaySettingsViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private bool _isOpen;
    private bool _isCapturingHotkey;
    private string? _textColorText;
    private string? _backgroundColorText;

    /// <param name="mac">
    /// On a Mac: no frame-rate readings (macOS doesn't let one app measure another's frames) and ⌥⌘O as the default hotkey.
    /// </param>
    public OverlaySettingsViewModel(SettingsService settings, OverlayViewModel preview, bool mac = false)
    {
        _settings = settings;
        Preview = preview;
        IsMac = mac;
        OpenCommand = new RelayCommand(() => IsOpen = true);
        CloseCommand = new RelayCommand(() =>
        {
            IsCapturingHotkey = false;
            IsOpen = false;
        });
        ChangeHotkeyCommand = new RelayCommand(() => IsCapturingHotkey = !IsCapturingHotkey);
        ClearHotkeyCommand = new RelayCommand(() =>
        {
            IsCapturingHotkey = false;
            Save(s => s.Hotkey = OverlayHotkey.None);
        });
        ResetHotkeyCommand = new RelayCommand(() =>
        {
            IsCapturingHotkey = false;
            Save(s => s.Hotkey = DefaultHotkey);
        });
        SetTextColorCommand = new RelayCommand<string>(hex => TextColor = hex ?? OverlaySettings.DefaultTextColor);
        SetBackgroundColorCommand = new RelayCommand<string>(hex => BackgroundColor = hex ?? OverlaySettings.DefaultBackgroundColor);
        ResetCommand = new RelayCommand(Reset);
        ResetOffsetCommand = new RelayCommand(() => Save(s =>
        {
            s.OffsetX = 0;
            s.OffsetY = 0;
        }));
        MoveOnScreenCommand = new RelayCommand(() =>
        {
            Enabled = true;
            IsCapturingHotkey = false;
            IsOpen = false; // out of the way, so the overlay can be dragged over the screen
            Preview.IsMoving = true;
        });

        ItemGroups = Enum.GetValues<OverlayGroup>()
            .Where(g => !mac || g is OverlayGroup.Graphics or OverlayGroup.Processor or OverlayGroup.Memory)
            .Select(g => new OverlayItemGroupViewModel(this, g, GroupName(g), OverlayCatalog.All
                .Where(i => i.Group == g && (!mac || OverlayCatalog.OnMac(i.Id)))
                .Select(i => new OverlayItemOptionViewModel(this, i.Id, mac ? MacName(i.Id, i.Name) : i.Name) { Hint = mac ? null : HintFor(i.Id) })
                .ToArray()))
            .ToArray();
        TextColors =
        [
            Color("White", "#FFFFFF"),
            Color("Silver", "#C9D1D9"),
            Color("Blue", "#5B8CFF"),
            Color("Cyan", "#3CC8D8"),
            Color("Green", "#45D6A0"),
            Color("Yellow", "#FFD54A"),
            Color("Orange", "#FFB454"),
            Color("Pink", "#FF7AB6"),
        ];
        BackgroundColors =
        [
            Background("Black", "#000000"),
            Background("Charcoal", "#0E1117"),
            Background("Slate", "#1C2230"),
            Background("Navy", "#0B1A33"),
            Background("Graphite", "#2A2F3A"),
            Background("White", "#FFFFFF"),
        ];
        Positions =
        [
            new(this, OverlayPosition.TopLeft, "Top left", 0, 0),
            new(this, OverlayPosition.TopCenter, "Top center", 0, 1),
            new(this, OverlayPosition.TopRight, "Top right", 0, 2),
            new(this, OverlayPosition.MiddleLeft, "Middle left", 1, 0),
            new(this, OverlayPosition.Center, "Center", 1, 1),
            new(this, OverlayPosition.MiddleRight, "Middle right", 1, 2),
            new(this, OverlayPosition.BottomLeft, "Bottom left", 2, 0),
            new(this, OverlayPosition.BottomCenter, "Bottom center", 2, 1),
            new(this, OverlayPosition.BottomRight, "Bottom right", 2, 2),
        ];

        settings.Changed += section =>
        {
            if (section is "Overlay" or "All")
            {
                Reload();
            }
        };
        preview.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(OverlayViewModel.ScreenScale) or nameof(OverlayViewModel.Factor))
            {
                OnPropertyChanged(nameof(ScreenScaleText));
            }
        };
    }

    // ---- Views (Windows, since 2.1.0) ------------------------------------------------------------------------------

    public IReadOnlyList<Option<OverlayView>> ViewOptions { get; } =
        [new(OverlayView.Compact, "Compact"), new(OverlayView.Expanded, "Expanded"), new(OverlayView.Lines, "Lines")];

    /// <summary>Compact, Expanded or lines of text. Each keeps its own readings, which the list under it shows.</summary>
    public Option<OverlayView> SelectedView
    {
        get => ViewOptions.First(o => o.Value == View);
        set
        {
            if (value is not null)
            {
                Save(s => s.View = value.Value);
            }
        }
    }

    private OverlayView View => IsMac ? OverlayView.Lines : Options.View;

    public bool IsPanel => View != OverlayView.Lines;

    /// <summary>The settings only lines have: one line or stacked, labels, a size for each line.</summary>
    public bool IsLines => View == OverlayView.Lines;

    public string ViewText => View switch
    {
        OverlayView.Compact => "Your frame rate, the real one with frame generation, the resolution and the frame-time graph.",
        OverlayView.Expanded => "Also the lows, your hardware, what the game itself uses, what fills its graphics memory, and its pipelines.",
        _ => "Lines of text, a group on each: the overlay as it was up to 2.0.0.",
    };

    /// <summary>"Ctrl + End switches between Compact and Expanded, also in games."</summary>
    public string SwitchHint => !HasHotkey ? "Set a hotkey to switch between Compact and Expanded from inside games."
        : $"{SwitchHotkeyText} switches between Compact and Expanded, also in games.";

    /// <summary>The hotkey with Ctrl (or Alt, when it has Ctrl itself).</summary>
    private string SwitchHotkeyText => Hotkeys.Describe(Options.Hotkey.Key, Options.Hotkey.Modifiers | Hotkeys.SwitchModifier(Options.Hotkey.Modifiers));

    /// <summary>What the card's preview shows: the overlay itself as lines, else the panel with a sample game.</summary>
    public OverlayViewModel PreviewContent => IsPanel ? Preview.Samples : Preview;

    /// <summary>Tall enough for the view: the Expanded panel is scaled down to fit it.</summary>
    public double PreviewHeight => View switch
    {
        OverlayView.Expanded => 470,
        OverlayView.Compact => 230,
        _ => 190,
    };

    public string PreviewText => IsPanel ? "Preview with a sample game" : "Preview";

    public bool ShowHeader
    {
        get => Options.ShowHeader;
        set => Save(s => s.ShowHeader = value);
    }

    /// <summary>Says what limits the frame rate and one thing that would help (off by default).</summary>
    public bool Suggestions
    {
        get => Options.Suggestions;
        set => Save(s => s.Suggestions = value);
    }

    private static string? HintFor(string id) => id switch
    {
        OverlayCatalog.RealFps => "The frames the game renders itself, shown while DLSS, FSR, XeSS or AMD frame generation adds more",
        OverlayCatalog.Resolution => "What the game renders at and what it shows, for DirectX 11 and 12 games. The rendered size is read from the game's depth buffer.",
        OverlayCatalog.LowFps => "The average frame rate of the slowest 1% of the last ten seconds' frames",
        OverlayCatalog.VeryLowFps => "The average frame rate of the slowest 0.1% of the last minute's frames",
        OverlayCatalog.GameCpu => "The game's share of the whole processor",
        OverlayCatalog.BusiestThread => "The game's busiest thread. Near 100 % that thread holds the frame rate back, whatever the rest of the processor does.",
        OverlayCatalog.GameRam => "The memory only the game uses",
        OverlayCatalog.CopiedPerFrame => "What crosses the PCI Express bus to the graphics card for each frame the game renders (NVIDIA)",
        OverlayCatalog.GameVram => "What the game holds in graphics memory, out of your card's",
        OverlayCatalog.VramKinds => "Textures, render targets, geometry, ray tracing, streaming pools and the rest, for DirectX 12 games (DirectX 11 games: textures, targets and buffers)",
        OverlayCatalog.VramBudget => "How much graphics memory Windows gives the game right now. Past it, Windows moves things to system memory and the game stutters.",
        OverlayCatalog.VramShared => "What the game holds in system memory for the graphics card, out of what Windows allows",
        OverlayCatalog.Pipelines => "Compiled shaders with their settings, ready to use (DirectX 12). While the number climbs, the game is still compiling.",
        _ => null,
    };

    private OverlaySettings Options => _settings.Current.Overlay;

    public bool IsMac { get; }

    /// <summary>The hotkey "Reset" puts back: End on Windows, ⌥⌘O on a Mac (a Mac keyboard has no End key).</summary>
    public OverlayHotkey DefaultHotkey => IsMac ? MacDefaults.OverlayHotkey : OverlayHotkey.Default;

    public string DefaultHotkeyText => DefaultHotkey.ToString();

    /// <summary>A Mac's GPU shares the Mac's memory: no "VRAM".</summary>
    private static string MacName(string id, string name) => id switch
    {
        OverlayCatalog.GpuMemory => "Memory in use",
        OverlayCatalog.Ram => "Memory used",
        _ => name,
    };

    /// <summary>The overlay itself, shown in the card as a live preview.</summary>
    public OverlayViewModel Preview { get; }

    public bool IsOpen
    {
        get => _isOpen;
        private set => SetProperty(ref _isOpen, value);
    }

    public IRelayCommand OpenCommand { get; }

    public IRelayCommand CloseCommand { get; }

    /// <summary>The overlay is on (the switch on the Gaming page and in the card; the hotkey flips it too).</summary>
    public bool Enabled
    {
        get => Options.Enabled;
        set => Save(s =>
        {
            s.Enabled = value;
            s.HasBeenEnabled |= value; // from now on the hotkey works
        });
    }

    public string HotkeyText => Options.Hotkey.ToString();

    public bool HasHotkey => !Options.Hotkey.IsNone;

    /// <summary>"Press End to show or hide it." for the Gaming page.</summary>
    public string HotkeyHint => HasHotkey ? $"Press {HotkeyText} to show or hide it, also in games." : "No hotkey set.";

    /// <summary>A key on its own (no Ctrl, Alt…) is also seen while typing in other apps.</summary>
    public bool HotkeyIsSingleKey => HasHotkey && Options.Hotkey.Modifiers == HotkeyModifiers.None;

    /// <summary>Waiting for the next key press to become the hotkey (the app pauses the hotkey meanwhile).</summary>
    public bool IsCapturingHotkey
    {
        get => _isCapturingHotkey;
        private set => SetProperty(ref _isCapturingHotkey, value);
    }

    public IRelayCommand ChangeHotkeyCommand { get; }

    public IRelayCommand ClearHotkeyCommand { get; }

    public IRelayCommand ResetHotkeyCommand { get; }

    public IReadOnlyList<OverlayItemGroupViewModel> ItemGroups { get; }

    public IReadOnlyList<OverlayPositionOptionViewModel> Positions { get; }

    /// <summary>One of the nine places; picking one starts it there again (the fine-tuning offset goes back to zero).</summary>
    public OverlayPosition Position
    {
        get => Options.Position;
        set => Save(s =>
        {
            s.Position = value;
            s.OffsetX = 0;
            s.OffsetY = 0;
        });
    }

    /// <summary>Fine-tuning: pixels right of the place (negative: left), at 100 % scaling.</summary>
    public int OffsetX
    {
        get => Options.OffsetX;
        set => Save(s => s.OffsetX = value);
    }

    /// <summary>Fine-tuning: pixels below the place (negative: above), at 100 % scaling.</summary>
    public int OffsetY
    {
        get => Options.OffsetY;
        set => Save(s => s.OffsetY = value);
    }

    public IRelayCommand ResetOffsetCommand { get; }

    /// <summary>Shows the overlay so it can be dragged into place and resized by its corner (also Shift + the hotkey, in games).</summary>
    public IRelayCommand MoveOnScreenCommand { get; }

    /// <summary>"Shift + End moves it in games."</summary>
    public string MoveHint => HasHotkey ? IsMac ? $"In a game, ⇧ with {HotkeyText} does the same." : $"In a game, Shift + {HotkeyText} does the same." : "Set a hotkey to move it from inside games too.";

    /// <summary>Keep a place for each game: moving the overlay while a game is in front saves it for that game.</summary>
    public bool PerGamePosition
    {
        get => Options.PerGamePosition;
        set => Save(s => s.PerGamePosition = value);
    }

    /// <summary>
    /// Show the overlay over exclusive-fullscreen games too (Windows, since 1.9.5). Off: it steps aside while such a game
    /// is in front, because a window over it can throw it out of fullscreen or crash it.
    /// </summary>
    public bool ShowOverExclusiveFullscreen
    {
        get => Options.ShowOverExclusiveFullscreen;
        set => Save(s => s.ShowOverExclusiveFullscreen = value);
    }

    /// <summary>
    /// Draw the overlay inside games (Windows, since 1.9.6; on by default): no window over the game, so it costs no
    /// frames. Games with anti-cheat, 32-bit, Vulkan or OpenGL games, and the programs in <see cref="WindowOnlyGames"/>
    /// get the overlay's own window instead.
    /// </summary>
    public bool DrawInsideGames
    {
        get => Options.DrawInsideGames;
        set => Save(s => s.DrawInsideGames = value);
    }

    /// <summary>Programs the overlay is never drawn inside (its own window is used), with × to take one off the list.</summary>
    public IReadOnlyList<OverlayGamePlacementChip> WindowOnlyGames => Options.WindowOnlyGames
        .Select(program => new OverlayGamePlacementChip(program, "Own window", new RelayCommand(() => Save(s => s.WindowOnlyGames.RemoveAll(p => string.Equals(p, program, StringComparison.OrdinalIgnoreCase))))))
        .ToList();

    public bool HasWindowOnlyGames => !IsMac && Options.WindowOnlyGames.Count > 0;

    private string? _liveDrawStatus;

    /// <summary>
    /// The line under "In-game overlay" on the Gaming page: off, or how it's drawn right now (the overlay service sets
    /// what it's doing for the game in front with <see cref="SetLiveDrawStatus"/>).
    /// </summary>
    public string DrawStatus =>
        !Options.Enabled ? "Off. Turn it on to show it over your games."
        : IsMac ? "On: a small window over your games and apps."
        : _liveDrawStatus
          ?? (Options.DrawInsideGames
              ? "On: drawn inside DirectX 11 and 12 games a minute after they start (experimental); games with anti-cheat get its own window."
              : "On: its own window on top of games.");

    /// <summary>What the overlay is doing for the game in front, or null when no game is in front (the overlay service calls it).</summary>
    public void SetLiveDrawStatus(string? status)
    {
        if (!string.Equals(_liveDrawStatus, status, StringComparison.Ordinal))
        {
            _liveDrawStatus = status;
            OnPropertyChanged(nameof(DrawStatus));
        }
    }

    /// <summary>Input latency is chosen (Windows).</summary>
    public bool ShowsInsight => !IsMac && Options.ItemsFor(View).Any(OverlayCatalog.IsInsight);

    /// <summary>Under the readings while input latency is chosen: where it comes from, or why it can't be measured.</summary>
    public string? InsightNote => !ShowsInsight ? null
        : Preview.FrameInsights is { IsAvailable: false } source ? source.Problem
        : InsightExplanation;

    public const string InsightExplanation =
        "Input latency is NVIDIA's PC Latency in Reflex games; in others it's measured from your key presses and mouse input to the screen, so it shows once you play. "
        + "Intel's PresentMon measures it, only while it's shown.";

    /// <summary>Games with a place of their own.</summary>
    public IReadOnlyList<OverlayGamePlacementChip> GamePlacements => Options.GamePlacements
        .Select(p => new OverlayGamePlacementChip(p.Program, $"{p.Program} · {PlaceName(p.Position)}",
            new RelayCommand(() => Save(s => s.GamePlacements.RemoveAll(g => string.Equals(g.Program, p.Program, StringComparison.OrdinalIgnoreCase))))))
        .ToArray();

    public bool HasGamePlacements => Options.GamePlacements.Count > 0;

    public IReadOnlyList<Option<OverlaySize>> SizeOptions { get; } =
        [new(OverlaySize.Compact, "Small"), new(OverlaySize.Standard, "Standard"), new(OverlaySize.Expanded, "Large"), new(OverlaySize.Custom, "Custom")];

    /// <summary>Small, Standard or Large ("Compact" and "Expanded" up to 2.0.0, now the views' names), or Custom (its own scale, e.g. after dragging its corner).</summary>
    public Option<OverlaySize> SelectedSize
    {
        get => SizeOptions.First(o => o.Value == Options.Size);
        set
        {
            if (value is not null)
            {
                Save(s =>
                {
                    if (value.Value == OverlaySize.Custom && s.Size != OverlaySize.Custom)
                    {
                        s.Scale = (int)Math.Round(s.SizeFactor * 100); // starts from the size it had
                    }

                    s.Size = value.Value;
                });
            }
        }
    }

    /// <summary>The overlay's own scale in percent (moving it makes the size Custom).</summary>
    public int Scale
    {
        get => (int)Math.Round(Options.SizeFactor * 100);
        set => Save(s =>
        {
            s.Size = OverlaySize.Custom;
            s.Scale = value;
        });
    }

    /// <summary>Grows on big screens and shrinks on small ones.</summary>
    public bool AutoScale
    {
        get => Options.AutoScale;
        set => Save(s => s.AutoScale = value);
    }

    /// <summary>"× 1.25 on this screen" when the screen changes the size.</summary>
    public string ScreenScaleText => Options.AutoScale && Math.Abs(Preview.ScreenScale - 1) > 0.001
        ? $"× {Preview.ScreenScale.ToString("0.##", CultureInfo.CurrentCulture)} on the screen it's on"
        : "Same size on every screen";

    internal OverlaySize GroupSize(OverlayGroup group) =>
        Options.GroupSizes.TryGetValue(group.ToString(), out var size) ? size : OverlaySize.Standard;

    internal void SetGroupSize(OverlayGroup group, OverlaySize size) => Save(s =>
    {
        if (size == OverlaySize.Standard)
        {
            s.GroupSizes.Remove(group.ToString());
        }
        else
        {
            s.GroupSizes[group.ToString()] = size;
        }
    });

    public IReadOnlyList<Option<OverlayLayout>> LayoutOptions { get; } =
        [new(OverlayLayout.Vertical, "Stacked"), new(OverlayLayout.Horizontal, "One line")];

    public Option<OverlayLayout> SelectedLayout
    {
        get => LayoutOptions.First(o => o.Value == Options.Layout);
        set
        {
            if (value is not null)
            {
                Save(s => s.Layout = value.Value);
            }
        }
    }

    public IReadOnlyList<Option<OverlayFontWeight>> WeightOptions { get; } =
        [new(OverlayFontWeight.Regular, "Regular"), new(OverlayFontWeight.Medium, "Medium"), new(OverlayFontWeight.SemiBold, "Semibold"), new(OverlayFontWeight.Bold, "Bold")];

    public Option<OverlayFontWeight> SelectedWeight
    {
        get => WeightOptions.First(o => o.Value == Options.FontWeight);
        set
        {
            if (value is not null)
            {
                Save(s => s.FontWeight = value.Value);
            }
        }
    }

    public double FontSize
    {
        get => Options.FontSize;
        set => Save(s => s.FontSize = value);
    }

    public int TextOpacity
    {
        get => Options.TextOpacity;
        set => Save(s => s.TextOpacity = value);
    }

    public int BackgroundOpacity
    {
        get => Options.BackgroundOpacity;
        set => Save(s => s.BackgroundOpacity = value);
    }

    public int CornerRadius
    {
        get => Options.CornerRadius;
        set => Save(s => s.CornerRadius = value);
    }

    public int EdgeMargin
    {
        get => Options.EdgeMargin;
        set => Save(s => s.EdgeMargin = value);
    }

    public bool ShowLabels
    {
        get => Options.ShowLabels;
        set => Save(s => s.ShowLabels = value);
    }

    public bool ColorWarnings
    {
        get => Options.ColorWarnings;
        set => Save(s => s.ColorWarnings = value);
    }

    public bool TextShadow
    {
        get => Options.TextShadow;
        set => Save(s => s.TextShadow = value);
    }

    public IReadOnlyList<OverlayColorOption> TextColors { get; }

    public IReadOnlyList<OverlayColorOption> BackgroundColors { get; }

    /// <summary>Text color as #RRGGBB; anything else stays in the box without being applied.</summary>
    public string TextColor
    {
        get => _textColorText ?? Options.TextColor;
        set => SetColor(value, ref _textColorText, (s, hex) => s.TextColor = hex);
    }

    public string BackgroundColor
    {
        get => _backgroundColorText ?? Options.BackgroundColor;
        set => SetColor(value, ref _backgroundColorText, (s, hex) => s.BackgroundColor = hex);
    }

    public IRelayCommand<string> SetTextColorCommand { get; }

    public IRelayCommand<string> SetBackgroundColorCommand { get; }

    /// <summary>Restores what is shown and how it looks (not the on/off switch or the hotkey).</summary>
    public IRelayCommand ResetCommand { get; }

    /// <summary>Why frames per second can't be measured, when they can't.</summary>
    public string? FrameRateNote => Preview.FrameRates is { IsAvailable: false } source ? source.Problem : null;

    public bool IsShown(string id) => Options.ItemsFor(View).Contains(id);

    public void SetShown(string id, bool shown)
    {
        if (shown != IsShown(id))
        {
            var view = View;
            Save(s =>
            {
                var items = OverlayCatalog.Normalize(shown ? s.ItemsFor(view).Append(id) : s.ItemsFor(view).Where(i => i != id));
                switch (view)
                {
                    case OverlayView.Compact: s.CompactItems = items; break;
                    case OverlayView.Expanded: s.ExpandedItems = items; break;
                    default: s.Items = items; break;
                }
            });
        }
    }

    /// <summary>
    /// The key pressed while waiting for a new hotkey. Esc cancels; a modifier on its own keeps waiting. Returns true
    /// when the key press was used.
    /// </summary>
    public bool CaptureHotkey(int key, HotkeyModifiers modifiers)
    {
        if (!IsCapturingHotkey)
        {
            return false;
        }

        if (key == 0x1B && modifiers == HotkeyModifiers.None)
        {
            IsCapturingHotkey = false;
            return true;
        }

        if (key <= 0 || key > 0xFE || Hotkeys.IsModifierKey(key))
        {
            return false;
        }

        IsCapturingHotkey = false;
        Save(s => s.Hotkey = new OverlayHotkey { Key = key, Modifiers = modifiers });
        return true;
    }

    /// <summary>Called when the frame-rate source changes (so the note under FPS updates).</summary>
    public void RefreshFrameRateNote()
    {
        OnPropertyChanged(nameof(FrameRateNote));
        OnPropertyChanged(nameof(InsightNote));
    }

    private void Save(Action<OverlaySettings> change)
    {
        _settings.Update("Overlay", s =>
        {
            change(s.Overlay);
            s.Overlay.Normalize();
        });
    }

    private void SetColor(string? value, ref string? pending, Action<OverlaySettings, string> apply)
    {
        string text = (value ?? string.Empty).Trim();
        if (text.Length == 6 && !text.StartsWith('#'))
        {
            text = "#" + text;
        }

        if (AccentPalette.IsValidHex(text))
        {
            pending = null;
            string hex = text.ToUpperInvariant();
            Save(s => apply(s, hex));
        }
        else
        {
            pending = value;
            OnPropertyChanged(string.Empty);
        }
    }

    private void Reset()
    {
        var defaults = new OverlaySettings();
        _textColorText = null;
        _backgroundColorText = null;
        Save(s =>
        {
            s.Items = IsMac ? defaults.Items.Where(OverlayCatalog.OnMac).ToList() : defaults.Items;
            s.CompactItems = defaults.CompactItems;
            s.ExpandedItems = defaults.ExpandedItems;
            s.ShowHeader = defaults.ShowHeader;
            s.Suggestions = defaults.Suggestions;
            s.Position = defaults.Position;
            s.Layout = defaults.Layout;
            s.FontSize = defaults.FontSize;
            s.FontWeight = defaults.FontWeight;
            s.TextColor = defaults.TextColor;
            s.TextOpacity = defaults.TextOpacity;
            s.BackgroundColor = defaults.BackgroundColor;
            s.BackgroundOpacity = defaults.BackgroundOpacity;
            s.CornerRadius = defaults.CornerRadius;
            s.EdgeMargin = defaults.EdgeMargin;
            s.ShowLabels = defaults.ShowLabels;
            s.ColorWarnings = defaults.ColorWarnings;
            s.TextShadow = defaults.TextShadow;
            s.OffsetX = defaults.OffsetX;
            s.OffsetY = defaults.OffsetY;
            s.Size = defaults.Size;
            s.Scale = defaults.Scale;
            s.AutoScale = defaults.AutoScale;
            s.GroupSizes = [];
        });
    }

    private void Reload()
    {
        OnPropertyChanged(string.Empty);
        foreach (var item in ItemGroups.SelectMany(g => g.Items))
        {
            item.Refresh();
        }

        foreach (var group in ItemGroups)
        {
            group.Refresh();
        }

        foreach (var position in Positions)
        {
            position.Refresh();
        }

        foreach (var color in TextColors.Concat(BackgroundColors))
        {
            color.Refresh();
        }
    }

    private OverlayColorOption Color(string name, string hex) =>
        new(name, hex, () => Options.TextColor, h => TextColor = h);

    private OverlayColorOption Background(string name, string hex) =>
        new(name, hex, () => Options.BackgroundColor, h => BackgroundColor = h);

    private static string PlaceName(OverlayPosition position) => position switch
    {
        OverlayPosition.TopLeft => "top left",
        OverlayPosition.TopCenter => "top center",
        OverlayPosition.TopRight => "top right",
        OverlayPosition.MiddleLeft => "middle left",
        OverlayPosition.Center => "center",
        OverlayPosition.MiddleRight => "middle right",
        OverlayPosition.BottomLeft => "bottom left",
        OverlayPosition.BottomCenter => "bottom center",
        _ => "bottom right",
    };

    private static string GroupName(OverlayGroup group) => group switch
    {
        OverlayGroup.FrameRate => "Frame rate",
        OverlayGroup.Graphics => "Graphics card",
        OverlayGroup.Processor => "Processor",
        OverlayGroup.Memory => "Memory",
        OverlayGroup.Game => "The game's use",
        _ => "Its VRAM",
    };
}
