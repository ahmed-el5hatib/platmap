using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Automation;
using Avalonia.VisualTree;
using System.Diagnostics;
using Platmap.Core;

namespace Platmap.Desktop;

public sealed class MainWindow : Window
{
    private static readonly string[] Palette =
        { "#4b87bd", "#3f9c7c", "#7f66b5", "#52667d", "#ad8440", "#8f6a9c", "#4f7f96", "#7a8f5a", "#a05f5f", "#3f8fa8" };

    internal static readonly IBrush Bg = Solid("#eef1f5");
    internal static readonly IBrush Panel = Solid("#ffffff");
    internal static readonly IBrush Line = Solid("#e0e5ec");
    internal static readonly IBrush TextBrush = Solid("#131a23");
    internal static readonly IBrush Dim = Solid("#5a6a7c");
    internal static readonly IBrush Dim2 = Solid("#8794a3");
    internal static readonly IBrush Accent = Solid("#2f6fd0");
    internal static readonly IBrush Green = Solid("#1c8f61");
    internal static readonly IBrush Red = Solid("#c8382f");
    internal static readonly IBrush MapBg = Solid("#f3f6f9");
    internal static readonly IBrush RowHead = Solid("#f7f9fb");

    private string _root;
    private ScanResult? _scan;
    private FileIndex? _index;
    private TextBox? _searchBox;
    private readonly DispatcherTimer _searchTimer = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private List<SearchHit> _hits = new();

    // Search results can be picked like any other rows: Ctrl with a click toggles one, Shift
    // picks a range, and Delete then moves the whole set to the bin in one batch.
    private readonly HashSet<string> _hitPicked = new(StringComparer.Ordinal);

    // True once a row has been picked by hand (a click, or Ctrl+A). Until then Delete belongs
    // to the query box, so someone fixing a typo in the search does not arm a file delete.
    private bool _hitsPickedByHand;
    private int _selected = -1;
    private readonly StackPanel _resultRows = new() { Spacing = 0 };
    private string _view = "map";
    // Where to come back to after a re-read of the disk: the folder that was open, and
    // the row that was just changed. Without this, any change throws the person back to
    // the root of the drive, which makes a rename feel like it lost their place.
    private string? _reopenPath;
    private string? _selectAfterRefresh;

    // Where the person has been, so Alt+Left and Alt+Right walk back and forward the way
    // a file manager does. Only folders they opened on purpose land here.
    private readonly List<string> _trail = new();
    private int _trailAt = -1;
    private readonly List<Node> _mapOrder = new();

    /// <summary>The canvas the map is drawn on, kept so a selection can redraw it in place.</summary>
    private Canvas? _mapCanvas;
    private int _mapSelected = -1;
    private readonly List<Node> _folderOrder = new();
    private int _folderSelected = -1;

    // How the folder view is ordered, and the name filter over it. The order is kept
    // while you move between folders; the filter is not, because a filter you forgot
    // about makes the next folder look empty.
    private SortKey _sortKey = SortKey.Size;
    private bool _sortAsc;
    private string _filter = "";
    private string _folderShown = "";
    private bool _filterSyncing;

    // What is picked in the folder view: paths, not row numbers, so a re-sort or a filter
    // keeps the same files picked. The cursor (_folderSelected) is always one of them.
    private readonly List<string> _folderPicked = new();

    /// <summary>Two panes side by side: the second one browses a folder to move things into.</summary>
    private bool _split = Program.Settings.SplitView;
    private SidePane? _side;
    private bool _sideActive;

    /// <summary>The drag in flight: where the pointer went down and whether a drag has begun.</summary>
    private Point? _dragFrom;
    private Point? _lastPointer;
    private readonly List<string> _dragPaths = new();
    private bool _dragging;
    internal const string DragFormatName = "platmap-paths";
    private const string DragFormat = DragFormatName;
    private string? _armedDeleteSet;
    private string? _armedEmptyBin;

    // Alt+Enter: what is actually on the selected row, in one card above the list.
    private bool _showDetails;

    // The folders you have been in, newest first, in the sidebar. Filled from the same
    // trail Alt+Left walks, so there is one record of where you have been.
    private readonly StackPanel _recentList = new() { Spacing = 0 };

    // Where the last copy or move was sent, offered again next time. Moving a file to a
    // folder you are not standing in is the common case, and it should not need a trip.
    private string? _lastTransferTo;

    // Copy and cut put paths here rather than in the system clipboard: this is one app
    // moving its own files, and a paste must go through the journal.
    private readonly List<string> _clipboard = new();
    private bool _clipboardCut;
    private readonly TextBlock _filterCount = new() { FontSize = 11.5, Foreground = Dim2, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _filterBox = new()
    {
        FontSize = 13.5,
        MinWidth = 260,
        Padding = new Thickness(8, 5),
        Watermark = "Part of a name",
    };
    private readonly Border _filterBar = new()
    {
        IsVisible = false,
        Background = Solid("#f7f9fb"),
        BorderBrush = Line,
        BorderThickness = new Thickness(0, 0, 0, 1),
        Padding = new Thickness(18, 8),
    };

    private string? _armedDeletePath;
    private DateTime _statusSticky = DateTime.MinValue;

    // The one-line editor a rename or a new folder is typed into. It sits under the
    // status line and takes the keyboard while it is open, so a stray Delete cannot
    // act on a row the person is no longer looking at.
    private readonly TextBlock _promptLabel = new() { FontSize = 12.5, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _promptBox = new() { FontSize = 13.5, MinWidth = 280, Padding = new Thickness(8, 5) };
    private readonly Border _promptBar = new()
    {
        IsVisible = false,
        Background = Solid("#f7f9fb"),
        BorderBrush = Line,
        BorderThickness = new Thickness(0, 0, 0, 1),
        Padding = new Thickness(18, 8),
    };
    private Action<string>? _promptCommit;

    /// <summary>An action's message outranks the scan's own line for a few seconds.</summary>
    private void Say(string message)
    {
        _status.Text = message;
        _statusSticky = DateTime.UtcNow.AddSeconds(10);
    }
    private CancellationTokenSource? _scanCancel;
    private TextBlock? _readingFiles;
    private TextBlock? _readingWhere;
    private Button? _stopReading;
    private DupesResult? _dupes;
    private CleanupPlan? _plan;
    private Node? _node;
    private readonly Stack<Node> _up = new();

    private readonly Grid _content = new();
    private readonly TextBlock _headline = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = TextBrush };
    private readonly TextBlock _meta = new() { FontSize = 12, Foreground = Dim2, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _status = new() { FontSize = 12, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _stats = new() { FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap };

    public MainWindow()
    {
        _root = Program.RootArg is { Length: > 0 } given
            ? Path.GetFullPath(given)
            : Program.Settings.StartFolder
              ?? DefaultRoot();
        if (OperatingSystem.IsWindows() && _root.Length == 2 && _root[1] == ':') _root += "\\";
        if (Program.ViewArg is { Length: > 0 }) _view = Program.ViewArg;
        Title = "Platmap";
        Width = 1440;
        Height = 900;
        Background = Bg;
        _promptBox.KeyDown += OnPromptKey;
        Content = BuildShell();
        Opened += (_, _) => StartScan();
        // Tunnel, not bubble: arrow keys are otherwise eaten by whatever control has
        // focus (a sidebar button swallows them for focus navigation).
        AddHandler(KeyDownEvent, OnWindowKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PointerMoved += OnWindowPointerMoved;
        PointerReleased += (_, _) => { _dragFrom = null; _dragPaths.Clear(); };
    }

    /// <summary>
    /// Where the app opens when nobody says: the person's own folder, not the root of a drive.
    /// A drive root is the slowest thing there is to read and the least useful thing to show
    /// first, so a first run used to sit on a blank window for minutes.
    /// </summary>
    private static string DefaultRoot()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(profile) && Directory.Exists(profile)) return profile;
        if (OperatingSystem.IsWindows())
        {
            var drive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:") + "\\";
            if (Directory.Exists(drive)) return drive;
        }
        return "/";
    }

    internal static IBrush Solid(string hex) => new SolidColorBrush(Color.Parse(hex));

    /// <summary>
    /// FNV-1a, not string.GetHashCode: the built-in hash is salted per process, so the
    /// same folder used to change colour every launch and the map looked like a guess.
    /// </summary>
    /// <summary>The chain from the root down to a path, or empty when that path is gone.</summary>
    private static List<Node> Trail(Node root, string path)
    {
        var want = path.TrimEnd(Path.DirectorySeparatorChar);
        var found = new List<Node>();
        var stack = new Stack<(Node Node, List<Node> Path)>();
        stack.Push((root, new List<Node> { root }));
        while (stack.Count > 0)
        {
            var (node, chain) = stack.Pop();
            if (string.Equals(node.Path.TrimEnd(Path.DirectorySeparatorChar), want, StringComparison.OrdinalIgnoreCase))
            {
                found = chain;
                break;
            }
            foreach (var child in node.Children) stack.Push((child, new List<Node>(chain) { child }));
        }
        return found;
    }

    private static int StableHash(string text)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (var c in text)
            {
                hash ^= c;
                hash *= 16777619;
            }
            return (int)(hash & 0x7FFFFFFF);
        }
    }

    /// <summary>
    /// Keyboard path for the two views that draw their own content: arrows move a
    /// selection, Enter goes in, Backspace comes back out. The search field handles its
    /// own keys and marks them handled, so they never reach here twice.
    /// </summary>
    private void OnWindowKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled) return;
        if (e.Key == Key.L && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (_view == "folder" && _split && _sideActive) AskGoToSide();
            else AskGoTo();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Left && e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            WalkTrail(-1);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Right && e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            WalkTrail(1);
            e.Handled = true;
            return;
        }
        // A text field keeps its own keys, including the arrows and Enter.
        var focused = FocusManager?.GetFocusedElement();
        if (focused is TextBox box && !box.IsEffectivelyVisible) focused = null;   // a closed prompt must not keep the keys
        // In the search view the query box holds the keys, and a text box eats Delete, Ctrl+A
        // and the arrows for its own text. The results are a list, so they answer those keys
        // first; Delete only acts once a row has been picked by hand.
        if (_view == "search" && focused is TextBox && _searchBox is not null && HandleSearchListKey(e))
        {
            e.Handled = true;
            return;
        }
        if (focused is TextBox or ComboBox or Avalonia.Controls.Primitives.SelectingItemsControl) return;
        if (_view == "folder" && e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            if (e.Key == Key.C) { AskTransferTo(copy: true); e.Handled = true; return; }
            if (e.Key == Key.M) { AskTransferTo(copy: false); e.Handled = true; return; }
        }
        if (_view == "folder" && e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            if (e.Key == Key.C) { ClipPicked(cut: false); e.Handled = true; return; }
            if (e.Key == Key.X) { ClipPicked(cut: true); e.Handled = true; return; }
            if (e.Key == Key.V) { PasteIntoFolder(); e.Handled = true; return; }
            if (e.Key == Key.Z) { UndoLast(); e.Handled = true; return; }
        }
        if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            OpenFilter();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (_searchBox is null) ShowSearch();
            _searchBox?.Focus();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F2)
        {
            if (_view == "folder" && _split && _sideActive) RenameInSide();
            else RenameSelected();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.N && e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            if (_view == "folder" && _split && _sideActive) NewFolderInSide();
            else NewFolderHere();
            e.Handled = true;
            return;
        }
        if (_view == "map") MapKey(e);
        else if (_view == "folder") FolderKey(e);
    }

    private void MapKey(KeyEventArgs e)
    {
        // A selection change only redraws the canvas. Rebuilding the whole view on every
        // arrow key threw away the key that came next, which made the arrows drop presses and
        // left Enter with nothing selected to act on.
        switch (e.Key)
        {
            case Key.F2:
                RenameSelected();
                e.Handled = true;
                break;
            case Key.Left:
            case Key.Up:
                if (_mapOrder.Count > 0) { _mapSelected = Math.Max(0, _mapSelected <= 0 ? 0 : _mapSelected - 1); RedrawMap(); }
                e.Handled = true;
                break;
            case Key.Right:
            case Key.Down:
                if (_mapOrder.Count > 0) { _mapSelected = Math.Min(_mapOrder.Count - 1, _mapSelected + 1); RedrawMap(); }
                e.Handled = true;
                break;
            case Key.Enter:
                if (_mapSelected >= 0 && _mapSelected < _mapOrder.Count)
                {
                    var chosen = _mapOrder[_mapSelected];
                    if (!chosen.IsFile)
                    {
                        _up.Push(_node!);
                        _node = chosen;
                        _mapSelected = -1;
                        ShowMap();
                    }
                    else
                    {
                        var problem = OpenPath(chosen.Path);
                        _status.Text = problem.Length == 0 ? "Opened " + chosen.Name : problem;
                        _statusSticky = DateTime.MinValue;
                    }
                }
                e.Handled = true;
                break;
            case Key.Delete:
                if (_mapSelected >= 0 && _mapSelected < _mapOrder.Count) DeleteToBin(_mapOrder[_mapSelected].Path);
                e.Handled = true;
                break;
            case Key.Back:
                if (_up.Count > 0) { _node = _up.Pop(); _mapSelected = -1; ShowMap(); }
                e.Handled = true;
                break;
        }
    }

    private void FolderKey(KeyEventArgs e)
    {
        // With two panes open the keys follow the side that was clicked last, and F6 and F7
        // carry the picked rows across, which is the whole reason the second pane is there.
        if (_split && _side is not null)
        {
            if (e.Key == Key.Tab) { _sideActive = !_sideActive; ShowFolder(); e.Handled = true; return; }
            if (e.Key == Key.F6) { TransferBetweenSides(copy: false); e.Handled = true; return; }
            if (e.Key == Key.F7) { TransferBetweenSides(copy: true); e.Handled = true; return; }
            if (_sideActive)
            {
                switch (e.Key)
                {
                    case Key.Up: _side.MoveBy(-1, extend: e.KeyModifiers.HasFlag(KeyModifiers.Shift)); e.Handled = true; return;
                    case Key.Down: _side.MoveBy(1, extend: e.KeyModifiers.HasFlag(KeyModifiers.Shift)); e.Handled = true; return;
                    case Key.Home: _side.Jump(toEnd: false); e.Handled = true; return;
                    case Key.End: _side.Jump(toEnd: true); e.Handled = true; return;
                    case Key.PageUp: _side.MoveBy(-15); e.Handled = true; return;
                    case Key.PageDown: _side.MoveBy(15); e.Handled = true; return;
                    case Key.Enter: _side.Enter(); e.Handled = true; return;
                    case Key.Back: _side.Up(); e.Handled = true; return;
                    case Key.Delete: DeleteInSide(); e.Handled = true; return;
                    case Key.F5:
                        _side.Reload();
                        Say("Other pane read again: " + _side.Rows.Count + " rows.");
                        ShowFolder();
                        e.Handled = true;
                        return;
                    case Key.A:
                        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) { _side.PickAll(); e.Handled = true; return; }
                        break;
                }
            }
        }
        switch (e.Key)
        {
            case Key.Up:
                if (_folderOrder.Count > 0)
                {
                    _folderSelected = Math.Max(0, _folderSelected <= 0 ? 0 : _folderSelected - 1);
                    if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) PickExtendTo(_folderSelected); else PickOnly(_folderSelected);
                    ShowFolder();
                }
                e.Handled = true;
                break;
            case Key.Down:
                if (_folderOrder.Count > 0)
                {
                    _folderSelected = Math.Min(_folderOrder.Count - 1, _folderSelected + 1);
                    if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) PickExtendTo(_folderSelected); else PickOnly(_folderSelected);
                    ShowFolder();
                }
                e.Handled = true;
                break;
            case Key.A:
                if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
                {
                    PickAll();
                    e.Handled = true;
                }
                break;
            case Key.Escape:
                if (_folderPicked.Count > 1)
                {
                    // Back to the row the cursor is on, the way Esc drops a selection.
                    if (_folderSelected >= 0 && _folderSelected < _folderOrder.Count) PickOnly(_folderSelected);
                    ShowFolder();
                    e.Handled = true;
                }
                break;
            case Key.Enter:
                if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
                {
                    _showDetails = !_showDetails;
                    ShowFolder();
                    e.Handled = true;
                    break;
                }
                if (_folderSelected >= 0 && _folderSelected < _folderOrder.Count)
                {
                    var chosen = _folderOrder[_folderSelected];
                    if (!chosen.IsFile) { _up.Push(_node!); _node = chosen; _folderSelected = -1; _folderPicked.Clear(); Remember(chosen.Path); ShowFolder(); }
                    else { var problem = OpenPath(chosen.Path); _status.Text = problem.Length == 0 ? "Opened " + chosen.Name : problem; }
                }
                e.Handled = true;
                break;
            case Key.Back:
                if (_up.Count > 0) { _node = _up.Pop(); _folderSelected = -1; _folderPicked.Clear(); Remember(_node.Path); ShowFolder(); }
                e.Handled = true;
                break;
            case Key.F2:
                RenameSelected();
                e.Handled = true;
                break;
            case Key.N:
                if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                {
                    NewFolderHere();
                    e.Handled = true;
                }
                break;
            case Key.Delete:
                DeletePicked();
                e.Handled = true;
                break;
            case Key.S:
                if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Alt))
                {
                    CycleSort(backwards: e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                    e.Handled = true;
                }
                break;
            case Key.F:
                if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Alt))
                {
                    ToggleFoldersFirst();
                    e.Handled = true;
                }
                break;
            case Key.Home:
                if (_folderOrder.Count > 0) { PickOnly(0); ShowFolder(); }
                e.Handled = true;
                break;
            case Key.End:
                if (_folderOrder.Count > 0) { PickOnly(_folderOrder.Count - 1); ShowFolder(); }
                e.Handled = true;
                break;
            case Key.PageUp:
                if (_folderOrder.Count > 0) { PickOnly(Math.Max(0, _folderSelected - 15)); ShowFolder(); }
                e.Handled = true;
                break;
            case Key.PageDown:
                if (_folderOrder.Count > 0) { PickOnly(Math.Min(_folderOrder.Count - 1, Math.Max(0, _folderSelected) + 15)); ShowFolder(); }
                e.Handled = true;
                break;
            case Key.F5:
                RereadFolder();
                e.Handled = true;
                break;
            case Key.OemQuestion:   // the / key on a US layout
            case Key.Divide:
                OpenFilter();
                e.Handled = true;
                break;
        }
    }

    private Control BuildShell()
    {
        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("232,*") };
        root.Children.Add(BuildSidebar());
        var main = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*") };
        var head = new Border
        {
            Background = Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(18, 14),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { _headline, _meta } },
        };
        Grid.SetRow(head, 0);
        main.Children.Add(head);
        var bar = new Border
        {
            Background = Solid("#f7f9fb"),
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(18, 8),
            Child = _status,
        };
        Grid.SetRow(bar, 1);
        main.Children.Add(bar);
        _promptBar.Child = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children =
            {
                _promptLabel,
                _promptBox,
                new TextBlock { Text = "Enter saves · Esc cancels", FontSize = 11.5, Foreground = Dim2, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        AutomationProperties.SetName(_promptBox, "Name");
        Grid.SetRow(_promptBar, 3);
        main.Children.Add(_promptBar);
        _filterBar.Child = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Filter", FontSize = 12.5, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center },
                _filterBox,
                _filterCount,
                new TextBlock { Text = "Enter hands the rows back · Esc clears", FontSize = 11.5, Foreground = Dim2, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        AutomationProperties.SetName(_filterBox, "Filter this folder by name");
        _filterBox.TextChanged += OnFilterChanged;
        _filterBox.KeyDown += OnFilterKey;
        Grid.SetRow(_filterBar, 2);
        main.Children.Add(_filterBar);
        _content.Margin = new Thickness(16);
        Grid.SetRow(_content, 4);
        main.Children.Add(_content);
        Grid.SetColumn(main, 1);
        root.Children.Add(main);
        return root;
    }

    private Control BuildSidebar()
    {
        var side = new Border
        {
            Background = Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(12, 16),
        };
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock { Text = "Platmap", FontSize = 17, FontWeight = FontWeight.Bold, Foreground = TextBrush, Margin = new Thickness(6, 0, 0, 14) });
        stack.Children.Add(Nav("Search", () => ShowSearch()));
        stack.Children.Add(Nav("Storage map", () => ShowMap()));
        stack.Children.Add(Nav("Folder view", () => ShowFolder()));
        stack.Children.Add(Nav("Duplicates", () => ShowDuplicates()));
        stack.Children.Add(Nav("Cleanup", () => ShowCleanup()));
        stack.Children.Add(Nav("Settings", () => ShowSettings()));
        stack.Children.Add(new TextBlock { Text = "RECENT", FontSize = 10, Foreground = Dim2, Margin = new Thickness(6, 20, 0, 6) });
        stack.Children.Add(_recentList);
        stack.Children.Add(new TextBlock { Text = "WHAT CHANGES", FontSize = 10, Foreground = Dim2, Margin = new Thickness(6, 20, 0, 6) });
        stack.Children.Add(new TextBlock
        {
            Text = "Deletes go to the bin and can be restored. Renames are written to the same journal.",
            FontSize = 11,
            Foreground = Dim,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(6, 0, 6, 10),
        });
        stack.Children.Add(new Border
        {
            Background = Solid("#f7f9fb"),
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10),
            Child = _stats,
        });
        _stats.Text = "Reading " + _root + " …";
        side.Child = stack;
        return side;
    }

    private Control Nav(string label, Action onClick)
    {
        var b = new Button
        {
            Content = label,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 8),
            FontSize = 13.5,
            Foreground = TextBrush,
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    // ---------- scanning ----------

    /// <summary>Prints the accessible name of every control that has one, for checking without a screen reader.</summary>
    private void DumpAccessibleNames(string view)
    {
        var lines = new List<string>();
        foreach (var control in this.GetVisualDescendants().OfType<Control>())
        {
            var name = AutomationProperties.GetName(control);
            if (string.IsNullOrWhiteSpace(name)) continue;
            var help = AutomationProperties.GetHelpText(control);
            lines.Add(control.GetType().Name + " | " + name + (string.IsNullOrWhiteSpace(help) ? "" : " | " + help));
        }
        Console.WriteLine("A11Y " + view + " " + lines.Count);
        foreach (var line in lines.Take(40)) Console.WriteLine(line);
        Environment.Exit(0);
    }

    private void StartScan()
    {
        if (!Directory.Exists(_root))
        {
            Program.Log.Warn("cannot read " + _root + ": the folder does not exist");
            ShowScanError("That folder does not exist", "Check the path, or pick another folder below.");
            return;
        }
        _scanCancel?.Cancel();
        _scanCancel = new CancellationTokenSource();
        var cancel = _scanCancel;
        // The panel comes first, before any reading: a window that says nothing while it walks a
        // whole drive cannot be told apart from one that has crashed.
        if (_scan is null) ShowReading();
        var sw = Stopwatch.StartNew();
        Task.Run(() =>
        {
            // A saved tree comes first: the map is drawn from last run's walk while the
            // disk is read again in the background.
            var cached = TreeStore.TryLoad(_root);
            if (cached is not null)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (_scan is not null) return;   // the fresh walk got there first
                    _scan = cached;
                    _node = cached.Root;
                    _stats.Text = $"Saved map from {cached.FromCacheAt?.ToLocalTime():HH:mm}\n{Units.Human(cached.Root.Bytes)}\n{cached.FileCount:N0} files\nrefreshing…";
                    _status.Text = $"Map from the saved walk at {cached.FromCacheAt?.ToLocalTime():HH:mm}; reading the disk again now";
                    Program.Log.Info($"map drawn from the saved tree at {cached.FromCacheAt:u}");
                    if (_view == "folder") ShowFolder(); else ShowMap();
                });
            }
        });
        Task.Run(() =>
        {
            // A saved index comes first: the search works before the scan finishes.
            var loaded = IndexStore.TryLoad(_root);
            if (loaded is not null)
            {
                var loadMs = sw.Elapsed.TotalMilliseconds;
                Dispatcher.UIThread.Post(() =>
                {
                    if (_index is null)
                    {
                        _index = loaded;
                        Program.Log.Info($"index loaded from disk: {loaded.Count} files built {loaded.BuiltAt:u} in {loadMs:0} ms");
                        if (_view == "search") ShowSearch();
                    }
                });
            }
        });
        Task.Run(() =>
        {
            var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(_root, ".platmap-bin") };
            foreach (var excluded in Program.Settings.Excluded) skip.Add(excluded);
            ScanResult scan;
            try
            {
                scan = Walker.Scan(_root, new ScanOptions
                {
                    CollectFiles = true,
                    Skip = skip,
                    Cancel = cancel.Token,
                    OnProgress = p => Dispatcher.UIThread.Post(() => ReadingProgress(p)),
                });
            }
            catch (Exception ex)
            {
                Program.Log.Error("cannot read " + _root, ex);
                Dispatcher.UIThread.Post(() => ShowScanError(ex.Message, "The walk stopped before it could measure anything. The reason is in the log."));
                return;
            }
            Dispatcher.UIThread.Post(() =>
            {
                _scan = scan;
                _node = scan.Root;
                if (_reopenPath is { } reopen)
                {
                    var trail = Trail(scan.Root, reopen);
                    if (trail.Count > 0)
                    {
                        _node = trail[^1];
                        _up.Clear();
                        for (int i = 0; i < trail.Count - 1; i++) _up.Push(trail[i]);
                    }
                    _reopenPath = null;
                }
                _stats.Text = $"{Units.Human(scan.Root.Bytes)} read\n{scan.FileCount:N0} files\n{scan.Seconds:0.00} s · {scan.FilesPerSecond:N0} files/s" +
                              (scan.Denied.Count > 0 ? $"\n{scan.Denied.Count} folders unreadable" : "\nNo unreadable folders");
                if (DateTime.UtcNow > _statusSticky)
                    _status.Text = $"Real scan of {_root}: every size here came from reading the disk just now";
                if (scan.Stopped)
                {
                    Say($"Stopped reading {_root} after {scan.FileCount:N0} files. What was read so far is on screen.");
                    Program.Log.Info($"scan of {_root} stopped by hand after {scan.FileCount} files, {scan.Root.Bytes} bytes, {scan.Seconds:0.00} s");
                }
                Program.Log.Info($"scan {_root}: {scan.FileCount} files, {scan.Root.Bytes} bytes, {scan.Seconds:0.00} s, {scan.Denied.Count} folders unreadable");
                foreach (var denied in scan.Denied) Program.Log.Warn("could not read " + denied);
                var scanned = scan;
                Task.Run(() =>
                {
                    try
                    {
                        var bytes = TreeStore.Save(scanned);
                        Program.Log.Info($"tree saved: {bytes} bytes -> {TreeStore.PathFor(scanned.Root.Path)}");
                    }
                    catch (Exception ex)
                    {
                        Program.Log.Error("could not save the tree for " + scanned.Root.Path, ex);
                    }
                });
                Task.Run(() =>
                {
                    var built = FileIndex.Build(scanned);
                    Program.Log.Info($"index built: {built.Count} files in {built.BuildSeconds:0.00} s");
                    var saveSw = Stopwatch.StartNew();
                    long savedBytes = 0;
                    try { savedBytes = IndexStore.Save(built); }
                    catch (Exception ex) { Program.Log.Error("could not save the index for " + scanned.Root.Path, ex); }
                    if (savedBytes > 0) Program.Log.Info($"index saved: {savedBytes} bytes in {saveSw.Elapsed.TotalMilliseconds:0} ms -> {IndexStore.PathFor(scanned.Root.Path)}");
                    Dispatcher.UIThread.Post(() =>
                    {
                        _index = built;
                        if (_searchBox is not null) _searchBox.IsEnabled = true;
                        // The results are answered from the index, so they are asked again once the
                        // fresh one exists: a file deleted from a result row used to stay in the
                        // list until the next search was typed.
                        if (_view == "search")
                        {
                            if (_searchBox is null) ShowSearch();
                            else RunSearch(_searchBox.Text ?? "");
                        }
                        if (Program.DumpA11y) Dispatcher.UIThread.Post(() => DumpAccessibleNames("search"), DispatcherPriority.Background);
                    });
                });
                if (_trail.Count == 0) Remember(_root);
                switch (_view)
                {
                    case "folder": ShowFolder(); break;
                    case "duplicates": ShowDuplicates(); break;
                    case "cleanup": ShowCleanup(); break;
                    case "settings": ShowSettings(); break;
                    case "search":
                        if (_searchBox is not null) RunSearch(_searchBox.Text ?? "");
                        break;
                    default: ShowMap(); break;
                }
                if (Program.DumpA11y) Dispatcher.UIThread.Post(() => DumpAccessibleNames(Program.ViewArg), DispatcherPriority.Background);
            });
        });
    }

    // ---------- search ----------

    private void ShowSearch()
    {
        _view = "search";
        _headline.Text = "Search";
        _meta.Text = _index is null
            ? "Building the index of " + _root + " …"
            : $"{_index.Count:N0} files indexed · {Units.Human(_index.TotalBytes)} · every word has to appear";

        _searchBox = new TextBox
        {
            Watermark = "Type part of a name or a folder, then press Enter",
            FontSize = 15,
            Padding = new Thickness(12, 9),
            IsEnabled = _index is not null,
            Text = Program.SearchArg ?? "",
        };
        AutomationProperties.SetName(_searchBox, "Search every file on this drive");
        _searchBox.TextChanged += (_, _) => { _searchTimer.Stop(); _searchTimer.Start(); };
        _searchBox.KeyDown += OnSearchKey;
        _searchTimer.Tick += (_, _) => { _searchTimer.Stop(); RunSearch(_searchBox?.Text ?? ""); };

        var panel = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        var box = new Border
        {
            Background = Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Child = _searchBox,
        };
        Grid.SetRow(box, 0);
        panel.Children.Add(box);

        var hint = new TextBlock
        {
            Text = "Ctrl+F jumps here · Up and Down move · Enter opens the file · Shift+Enter shows it in its folder · Alt+Enter shows the row · Ctrl or Shift with a click picks several · Ctrl+A picks every result · Delete moves what is picked to the bin · F2 renames it · Esc clears",
            FontSize = 11.5,
            Foreground = Dim2,
            Margin = new Thickness(2, 8, 0, 8),
        };
        Grid.SetRow(hint, 1);
        panel.Children.Add(hint);

        _resultRows.Children.Clear();
        var results = new Border
        {
            Background = Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            ClipToBounds = true,
            Child = new ScrollViewer { Content = _resultRows },
        };
        Grid.SetRow(results, 2);
        panel.Children.Add(results);

        _content.Children.Clear();
        _content.Children.Add(panel);

        if (_index is not null && !string.IsNullOrWhiteSpace(_searchBox.Text)) RunSearch(_searchBox.Text);
        _searchBox.Focus();
        if (Program.SearchArg is { Length: > 0 } q) { _searchBox.Text = q; _searchBox.CaretIndex = q.Length; }
    }

    private void OnSearchKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                if (_hits.Count > 0)
                {
                    _selected = Math.Min(_selected + 1, _hits.Count - 1);
                    PickOnlyHit(_selected);
                    RenderHits();
                }
                e.Handled = true;
                break;
            case Key.Up:
                if (_hits.Count > 0)
                {
                    _selected = Math.Max(_selected - 1, 0);
                    PickOnlyHit(_selected);
                    RenderHits();
                }
                e.Handled = true;
                break;
            case Key.A:
                if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
                {
                    _hitPicked.Clear();
                    foreach (var hit in _hits) _hitPicked.Add(hit.Path);
                    if (_selected < 0 && _hits.Count > 0) _selected = 0;
                    RenderHits();
                    e.Handled = true;
                }
                break;
            case Key.Enter:
            {
                // Alt+Enter is the same question it answers in the folder view: what is on this
                // row, in full, without opening the file.
                if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
                {
                    _showDetails = !_showDetails;
                    RenderHits();
                    e.Handled = true;
                    break;
                }
                var hit = _selected >= 0 && _selected < _hits.Count ? _hits[_selected] : _hits.FirstOrDefault();
                if (hit is not null)
                {
                    if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) Reveal(hit.Path);
                    else
                    {
                        var problem = OpenPath(hit.Path);
                        _status.Text = problem.Length == 0 ? "Opened " + Path.GetFileName(hit.Path) : problem;
                    }
                }
                e.Handled = true;
                break;
            }
            case Key.Escape:
                if (_searchBox is not null) { _searchBox.Text = ""; RunSearch(""); }
                e.Handled = true;
                break;
            case Key.F2:
            {
                var hit = _selected >= 0 && _selected < _hits.Count ? _hits[_selected] : null;
                if (hit is not null) RenameSelected();
                e.Handled = true;
                break;
            }
            case Key.Delete:
            {
                var picked = PickedHits();
                if (picked.Count == 0) Say("Pick a result first, then press Delete.");
                else DeletePaths(picked.Select(h => h.Path).ToList(), picked.Sum(h => h.Bytes), "deleted from search");
                e.Handled = true;
                break;
            }
        }
    }

    private void RunSearch(string query)
    {
        _hitsPickedByHand = false;
        var index = _index;
        if (index is null) return;
        if (string.IsNullOrWhiteSpace(query))
        {
            _hits = new List<SearchHit>();
            _selected = -1;
            RenderHits();
            return;
        }
        var sw = Stopwatch.StartNew();
        Task.Run(() => index.Search(query, Program.Settings.SearchResults)).ContinueWith(t =>
        {
            if (t.IsFaulted)
            {
                Program.Log.Error("search failed for \"" + query + "\"", t.Exception);
                return;
            }
            var hits = t.Result.ToList();
            var ms = sw.Elapsed.TotalMilliseconds;
            Dispatcher.UIThread.Post(() =>
            {
                _hits = hits;
                _selected = hits.Count > 0 ? 0 : -1;
                var shown = hits.Count >= Program.Settings.SearchResults ? "first " + Program.Settings.SearchResults + " matches" : hits.Count + (hits.Count == 1 ? " match" : " matches");
                var fresh = index.BuiltAt == default ? "" : " · index from " + index.BuiltAt.ToLocalTime().ToString("HH:mm:ss");
                _meta.Text = $"{shown} in {ms:0.0} ms · {index.Count:N0} files indexed{fresh}";
                RenderHits();
            });
        });
    }

    private void RenderHits()
    {
        _resultRows.Children.Clear();
        // A new search drops whatever was picked in the old one, so nothing is acted on that
        // is no longer on screen.
        _hitPicked.RemoveWhere(p => !_hits.Any(h => string.Equals(h.Path, p, StringComparison.Ordinal)));
        if (_showDetails && _selected >= 0 && _selected < _hits.Count)
            _resultRows.Children.Add(DetailsCard(AsNode(_hits[_selected])));
        if (_hitPicked.Count > 1)
        {
            long bytes = _hits.Where(h => _hitPicked.Contains(h.Path)).Sum(h => h.Bytes);
            _resultRows.Children.Add(new Border
            {
                Background = Solid("#f7f9fb"),
                BorderBrush = Line,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 7),
                Child = new TextBlock
                {
                    Text = $"{_hitPicked.Count} picked · {Units.Human(bytes)} · Delete moves them all to the bin in one press pair",
                    FontSize = 12,
                    Foreground = Dim,
                    TextWrapping = TextWrapping.Wrap,
                },
            });
        }
        _resultRows.Children.Add(HeaderRow(new[] { "Name", "Size", "Folder", "Why it matched" }));
        if (_hits.Count == 0)
        {
            _resultRows.Children.Add(new Border
            {
                Padding = new Thickness(14, 16),
                Child = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(_searchBox?.Text) ? "Type to search every file on this drive." : "Nothing on this drive matches all of those words.",
                    FontSize = 13,
                    Foreground = Dim,
                },
            });
            return;
        }
        for (int i = 0; i < _hits.Count; i++)
        {
            var hit = _hits[i];
            var row = HitRow(hit, _hitPicked.Contains(hit.Path));
            var captured = i;
            row.PointerPressed += (_, e) =>
            {
                if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                {
                    _hitPicked.Clear();
                    foreach (var path in Picking.Range(_hits.Select(h => h.Path).ToList(), _selected, captured))
                        _hitPicked.Add(path);
                }
                else if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
                {
                    if (!_hitPicked.Remove(hit.Path)) _hitPicked.Add(hit.Path);
                }
                else
                {
                    _hitPicked.Clear();
                    _hitPicked.Add(hit.Path);
                }
                _hitsPickedByHand = true;
                _selected = captured;
                RenderHits();
            };
            row.DoubleTapped += (_, _) => Reveal(hit.Path);
            _resultRows.Children.Add(row);
        }
    }

    private static Control HeaderRow(string[] cells)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,90,*,180"), Margin = new Thickness(12, 0) };
        for (int i = 0; i < cells.Length; i++)
        {
            var tb = new TextBlock { Text = cells[i], FontSize = 11, Foreground = Dim2, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            if (i is 1 or 3) tb.HorizontalAlignment = HorizontalAlignment.Right;
            if (i == 1) tb.Margin = new Thickness(0, 0, 14, 0);
            if (i == 2) tb.Margin = new Thickness(6, 0, 6, 0);
            Grid.SetColumn(tb, i);
            g.Children.Add(tb);
        }
        return new Border { Height = 32, Background = Solid("#f7f9fb"), BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = g };
    }

    private static Control HitRow(SearchHit hit, bool selected)
    {
        var name = Path.GetFileName(hit.Path);
        var folder = Path.GetDirectoryName(hit.Path) ?? "";
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,90,*,180"), Margin = new Thickness(12, 0) };
        var cells = new[]
        {
            new TextBlock { Text = name, FontSize = 13, Foreground = TextBrush, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
            new TextBlock { Text = Units.Human(hit.Bytes), FontSize = 12, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right },
            new TextBlock { Text = folder, FontSize = 12, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
            new TextBlock { Text = hit.Why, FontSize = 11.5, Foreground = Dim2, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis },
        };
        AutomationProperties.SetName(g, $"{name}, {Units.Human(hit.Bytes)}, in {folder}. Matched because {hit.Why}.");
        cells[1].Margin = new Thickness(0, 0, 14, 0);
        cells[2].Margin = new Thickness(6, 0, 6, 0);
        for (int i = 0; i < cells.Length; i++) { Grid.SetColumn(cells[i], i); g.Children.Add(cells[i]); }
        return new Border
        {
            Height = 31,
            Background = selected ? Solid("#e8f0fc") : Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = g,
        };
    }

    /// <summary>
    /// Hands the file to whatever the system uses for it: ShellExecute on Windows, the
    /// desktop handler elsewhere. Returns the sentence to show, empty when it worked.
    /// </summary>
    private string OpenPath(string path)
    {
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return "That file is gone: " + path;
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            else
                Process.Start(new ProcessStartInfo("xdg-open", "\"" + path + "\"") { UseShellExecute = true });
            Program.Log.Info("opened " + path);
            return "";
        }
        catch (Exception ex)
        {
            Program.Log.Warn("could not open " + path + ": " + ex.Message);
            return "Could not open " + Path.GetFileName(path) + ": " + ex.Message;
        }
    }

    /// <summary>
    /// Moves one path into the bin after a second keypress. The journal and the bin are the
    /// same ones cleanup uses, so Restore in the Cleanup view brings it back.
    /// </summary>
    private void DeleteToBin(string path)
    {
        if (_armedDeletePath != path)
        {
            _armedDeletePath = path;
            Say($"Press Delete again to move {Path.GetFileName(path)} to the bin. Nothing is deleted, and it can be restored.");
            return;
        }
        _armedDeletePath = null;
        if (!TryBin(out var bin)) return;
        try
        {
            var entry = bin!.Move(path, "deleted from the window");
            Program.Log.Info($"moved to the bin: {path} -> {entry.BinPath}");
            Say($"Moved {Path.GetFileName(path)} to the bin. Restore it from Cleanup. Nothing was deleted.");
            RefreshAfterChange();
        }
        catch (Exception ex)
        {
            var (_, sentence) = Failures.Describe(ex, path);
            Say(sentence);
            Program.Log.Warn("delete refused: " + sentence);
        }
    }

    /// <summary>The tree and the index are stale after a move: read the disk again in the background.</summary>
    private void RefreshAfterChange()
    {
        _reopenPath ??= _node?.Path;
        _index = null;
        _plan = null;
        _dupes = null;
        // The saved copies still list the file that just moved; without this the refresh
        // would load them first and show the deleted file for a moment.
        IndexStore.Forget(_root);
        TreeStore.Forget(_root);
        StartScan();
    }

    /// <summary>The bin's journal is the record for every change, so one open serves them all.</summary>
    private bool TryBin(out Bin? bin)
    {
        if (Bin.TryOpen(_root, out bin, out var problem) && bin is not null) return true;
        Say(problem ?? "The bin could not be opened.");
        Program.Log.Warn("edit refused: " + _status.Text);
        return false;
    }

    /// <summary>Whatever the person has picked in the view they are looking at.</summary>
    private string? SelectedPath()
    {
        if (_view == "folder" && _folderSelected >= 0 && _folderSelected < _folderOrder.Count)
            return _folderOrder[_folderSelected].Path;
        if (_view == "search" && _selected >= 0 && _selected < _hits.Count)
            return _hits[_selected].Path;
        if (_view == "map" && _mapSelected >= 0 && _mapSelected < _mapOrder.Count)
            return _mapOrder[_mapSelected].Path;
        return null;
    }

    private void RenameSelected()
    {
        if (_view == "folder" && _folderPicked.Count > 1)
        {
            Say($"F2 renames one row at a time. {_folderPicked.Count} are picked; click one, or press Esc to drop the rest.");
            return;
        }
        var path = SelectedPath();
        if (path is null)
        {
            Say("Pick a file or a folder first, then press F2.");
            return;
        }
        if (string.Equals(path.TrimEnd(Path.DirectorySeparatorChar), _root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
        {
            Say("That is the folder Platmap is reading. Pick something inside it.");
            return;
        }
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));
        Ask("Rename " + name + " to", name, typed => DoRename(path, typed));
    }

    private void DoRename(string path, string newName)
    {
        if (!TryBin(out var bin)) return;
        var result = new Edits(bin!.Journal).Rename(path, newName);
        Say(result.Sentence);
        if (result.Ok)
        {
            Program.Log.Info(result.Sentence);
            if (_node is not null && string.Equals(_node.Path.TrimEnd(Path.DirectorySeparatorChar), path.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                _reopenPath = result.NewPath;   // the folder that was open has a new name
            _selectAfterRefresh = result.NewPath;
            RefreshAfterChange();
        }
        else
        {
            Program.Log.Warn("rename refused: " + result.Sentence);
        }
    }

    /// <summary>Jump to a folder by typing its path, or to the folder holding a file.</summary>
    /// <summary>Ctrl+L with the second pane active: jump that pane to a typed folder.</summary>
    private void AskGoToSide()
    {
        if (_side is null) { AskGoTo(); return; }
        Ask("Other pane: go to folder", _side.Folder.TrimEnd(Path.DirectorySeparatorChar), typed =>
        {
            var text = (typed ?? "").Trim().Trim('"');
            if (text.Length == 0) { Say("Nothing was typed, so the other pane did not move."); return; }
            string path;
            try { path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(text)); }
            catch (Exception ex) { Say("That is not a path this machine can read: " + ex.Message + ". The other pane did not move."); return; }
            if (File.Exists(path)) path = Path.GetDirectoryName(path) ?? path;
            _side.GoTo(path);
            Program.Settings.SplitFolder = _side.Folder;
            Program.Settings.Save();
        }, whole: true);
    }

    private void AskGoTo()
    {
        var here = _node?.Path ?? _root;
        Ask("Go to folder", here.TrimEnd(Path.DirectorySeparatorChar), GoTo, whole: true);
    }

    private void Remember(string path)
    {
        var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        if (_trailAt >= 0 && _trailAt < _trail.Count && string.Equals(_trail[_trailAt], full, StringComparison.OrdinalIgnoreCase)) return;
        if (_trailAt + 1 < _trail.Count) _trail.RemoveRange(_trailAt + 1, _trail.Count - _trailAt - 1);
        _trail.Add(full);
        if (_trail.Count > 200) _trail.RemoveAt(0);
        _trailAt = _trail.Count - 1;
        RefreshRecent();
    }

    /// <summary>Up to six folders you were in, newest first, one click away.</summary>
    private void RefreshRecent()
    {
        _recentList.Children.Clear();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int shown = 0;
        for (int i = _trail.Count - 1; i >= 0 && shown < 6; i--)
        {
            var path = _trail[i];
            if (string.Equals(path, _node?.Path?.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)) continue;
            if (!seen.Add(path)) continue;
            var name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(name)) name = path;
            var button = new Button
            {
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = name, FontSize = 12.5, Foreground = TextBrush, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = path, FontSize = 10.5, Foreground = Dim2, TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(10, 5),
            };
            AutomationProperties.SetName(button, "Go to " + path);
            button.Click += (_, _) => GoTo(path);
            _recentList.Children.Add(button);
            shown++;
        }
        if (shown == 0)
            _recentList.Children.Add(new TextBlock { Text = "Nothing yet", FontSize = 11, Foreground = Dim2, Margin = new Thickness(10, 2, 0, 0) });
    }

    private void WalkTrail(int delta)
    {
        if (_trail.Count == 0) return;
        var at = _trailAt + delta;
        if (at < 0)
        {
            Say("That is the first folder you opened.");
            return;
        }
        if (at >= _trail.Count)
        {
            Say("That is the last folder you opened.");
            return;
        }
        _trailAt = at;
        NavigateTo(_trail[at], remember: false);
    }

    /// <summary>Open a folder, whether it is inside the drive being read or somewhere else.</summary>
    private void NavigateTo(string folder, bool remember = true)
    {
        if (!Directory.Exists(folder))
        {
            Say("There is no folder at " + folder + ". Nothing changed.");
            return;
        }
        if (Under(folder, _root))
        {
            var top = _scan?.Root ?? _node;
            if (top is null)
            {
                Say("The disk is still being read. Try again in a moment.");
                return;
            }
            var trail = Trail(top, folder);
            if (trail.Count == 0)
            {
                Say("That folder is inside the drive but not in the map yet. Reading the disk again.");
                _reopenPath = folder;
                RefreshAfterChange();
                return;
            }
            _node = trail[^1];
            _up.Clear();
            for (int i = 0; i < trail.Count - 1; i++) _up.Push(trail[i]);
            _folderSelected = -1;
            _view = "folder";
            ShowFolder();
            if (remember) Remember(folder);
            Say("Went to " + folder + ".");
            return;
        }

        _root = folder;
        _node = null;
        _up.Clear();
        _folderSelected = -1;
        _view = "folder";
        Program.Log.Info("root changed from the window: " + folder);
        // Not Say(): the scan's own line should replace this the moment it lands.
        _status.Text = "Reading " + folder + " …";
        _statusSticky = DateTime.MinValue;
        if (remember) Remember(folder);
        StartScan();
    }

    private void GoTo(string typed)
    {
        var text = (typed ?? "").Trim().Trim('"');
        if (text.Length == 0)
        {
            Say("Nothing was typed, so nothing changed.");
            return;
        }
        string path;
        try
        {
            path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(text));
        }
        catch (Exception ex)
        {
            Say("That is not a path this machine can read: " + ex.Message + ". Nothing changed.");
            return;
        }

        bool isFile = File.Exists(path);
        var folder = isFile ? Path.GetDirectoryName(path) ?? "" : path;
        if (folder.Length == 0 || !Directory.Exists(folder))
        {
            Say("There is no folder at " + path + ". Nothing changed.");
            return;
        }

        if (isFile) _selectAfterRefresh = path;
        NavigateTo(folder);
    }

    /// <summary>True when a path is the same as, or sits inside, a folder.</summary>
    private static bool Under(string path, string folder)
    {
        var p = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        var f = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        if (string.Equals(p, f, StringComparison.OrdinalIgnoreCase)) return true;
        return p.StartsWith(f + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private void NewFolderHere()
    {
        var parent = _view == "folder" && _node is not null ? _node.Path : _root;
        Ask("New folder in " + Short(parent), "New folder", name => DoNewFolder(parent, name));
    }

    private void DoNewFolder(string parent, string name)
    {
        if (!TryBin(out var bin)) return;
        var result = new Edits(bin!.Journal).NewFolder(parent, name);
        Say(result.Sentence);
        if (result.Ok)
        {
            Program.Log.Info(result.Sentence);
            _selectAfterRefresh = result.NewPath;
            RefreshAfterChange();
        }
        else
        {
            Program.Log.Warn("new folder refused: " + result.Sentence);
        }
    }

    private void Ask(string title, string initial, Action<string> commit, bool whole = false)
    {
        _promptLabel.Text = title;
        _promptBox.Text = initial;
        _promptCommit = commit;
        _promptBar.IsVisible = true;
        // The extension stays out of the selection: renaming usually keeps it.
        var dot = whole ? -1 : initial.LastIndexOf('.');
        _promptBox.SelectionStart = 0;
        _promptBox.SelectionEnd = dot > 0 ? dot : initial.Length;
        Dispatcher.UIThread.Post(() => _promptBox.Focus());
    }

    private void ClosePrompt()
    {
        _promptCommit = null;
        _promptBar.IsVisible = false;
        // Without this the keyboard stays on the hidden box, and the window's own
        // keys (F2, arrows, Delete) would be swallowed by a control nobody can see.
        Focus();
    }

    private void OnPromptKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var typed = _promptBox.Text ?? "";
            var commit = _promptCommit;
            ClosePrompt();
            commit?.Invoke(typed);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            ClosePrompt();
            Say("Nothing changed.");
            e.Handled = true;
        }
    }

    /// <summary>Show the file in the folder that holds it. Nothing is opened or changed.</summary>
    private void Reveal(string path)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
            else
                Process.Start(new ProcessStartInfo("xdg-open", "\"" + (Path.GetDirectoryName(path) ?? _root) + "\"") { UseShellExecute = true });
            _status.Text = "Showed " + path + " in its folder";
        }
        catch (Exception ex)
        {
            _status.Text = "Could not open the folder: " + ex.Message;
        }
    }

    // ---------- settings ----------

    private void ShowSettings()
    {
        _view = "settings";
        var settings = Program.Settings;
        _headline.Text = "Settings";
        _meta.Text = "Saved in " + Settings.DefaultPath;

        var panel = new StackPanel { Spacing = 12 };
        var card = new Border
        {
            Background = Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(18, 16),
        };
        var fields = new StackPanel { Spacing = 14 };

        var startFolder = Field("Start folder", "Where the window opens when it is not told a folder", settings.StartFolder ?? "");
        var results = Field("Search results", "How many matches the search asks for (10 to 1000)", settings.SearchResults.ToString());

        var level = new ComboBox { ItemsSource = LogFile.Levels, SelectedItem = settings.LogLevel, Width = 160, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left };
        var levelBox = new StackPanel { Spacing = 5 };
        levelBox.Children.Add(Label("Log level", "Lines quieter than this are not written to the log"));
        levelBox.Children.Add(level);

        var protectedList = PathList(settings.Protected, "Folders never proposed for cleanup",
            "A file inside one of these is never moved to the bin, whatever a rule thinks");
        var excludedList = PathList(settings.Excluded, "Folders left out of scans",
            "Not scanned at all: nothing inside appears in the map, the folder view or a search");
        fields.Children.Add(startFolder.Box);
        fields.Children.Add(results.Box);
        fields.Children.Add(levelBox);
        fields.Children.Add(protectedList.Box);
        fields.Children.Add(excludedList.Box);

        var status = new TextBlock { FontSize = 12, Foreground = Dim, Text = "" };
        var save = new Button
        {
            Content = "Save",
            Background = Accent,
            Foreground = Brushes.White,
            Padding = new Thickness(16, 8),
            CornerRadius = new CornerRadius(7),
        };
        save.Click += (_, _) =>
        {
            settings.StartFolder = string.IsNullOrWhiteSpace(startFolder.Value.Text) ? null : startFolder.Value.Text!.Trim();
            if (int.TryParse(results.Value.Text, out var n)) settings.SearchResults = n;
            settings.LogLevel = level.SelectedItem as string ?? "info";
            settings.Protected = protectedList.Paths().ToList();
            settings.Excluded = excludedList.Paths().ToList();
            settings.Normalised().Save();
            Program.Log.Info($"settings saved: {settings.Protected.Count} protected, {settings.Excluded.Count} excluded, {settings.SearchResults} results, log level {settings.LogLevel}");
            status.Text = "Saved. " + DateTime.Now.ToString("HH:mm:ss");
            _meta.Text = "Saved in " + Settings.DefaultPath;
            results.Value.Text = settings.SearchResults.ToString();
        };

        var openLog = new Button
        {
            Content = "Open the folder with the log",
            Padding = new Thickness(14, 8),
            CornerRadius = new CornerRadius(7),
        };
        openLog.Click += (_, _) => OpenFolder(Settings.Folder);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { save, openLog, status } };
        fields.Children.Add(buttons);

        var logLine = new TextBlock
        {
            Text = "Log: " + Program.Log.FilePath + "  (" + string.Join(", ", Program.Log.Files().Select(Path.GetFileName)) + ")",
            FontSize = 11.5,
            Foreground = Dim2,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0),
        };
        fields.Children.Add(logLine);
        if (settings.LoadWarning is { Length: > 0 } warning)
        {
            fields.Children.Add(new TextBlock { Text = warning, FontSize = 12, Foreground = Red, TextWrapping = TextWrapping.Wrap });
        }

        card.Child = fields;
        panel.Children.Add(card);
        _content.Children.Clear();
        _content.Children.Add(new ScrollViewer { Content = panel });
    }

    private (Control Box, TextBox Value) Field(string title, string hint, string value)
    {
        var box = new StackPanel { Spacing = 5 };
        box.Children.Add(Label(title, hint));
        var input = new TextBox { Text = value, FontSize = 13, Width = 520, HorizontalAlignment = HorizontalAlignment.Left };
        box.Children.Add(input);
        return (box, input);
    }

    private static Control Label(string title, string hint) => new StackPanel
    {
        Spacing = 2,
        Children =
        {
            new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = TextBrush },
            new TextBlock { Text = hint, FontSize = 11.5, Foreground = Dim2 },
        },
    };

    private (Control Box, Func<IEnumerable<string>> Paths) PathList(List<string> items, string title, string hint)
    {
        var rows = new StackPanel { Spacing = 4 };
        var paths = new List<string>(items);
        var box = new StackPanel { Spacing = 6 };
        box.Children.Add(Label(title, hint));

        void Redraw()
        {
            rows.Children.Clear();
            if (paths.Count == 0)
                rows.Children.Add(new TextBlock { Text = "Nothing yet.", FontSize = 12, Foreground = Dim2 });
            foreach (var path in paths.ToList())
            {
                // The button belongs to the path it removes: both sit on one line, and a
                // long path truncates rather than pushing the button away from it.
                var remove = new Button { Content = "Remove", FontSize = 11, Padding = new Thickness(8, 2), CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center };
                var text = new TextBlock
                {
                    Text = path,
                    FontSize = 12.5,
                    Foreground = TextBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 460,
                };
                ToolTip.SetTip(text, path);
                remove.Click += (_, _) => { paths.Remove(path); Redraw(); };
                rows.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { text, remove } });
            }
        }

        var add = new TextBox { Watermark = "Full path of a folder", FontSize = 12.5, Width = 520, HorizontalAlignment = HorizontalAlignment.Left };
        var addButton = new Button { Content = "Add", FontSize = 12, Padding = new Thickness(12, 4), CornerRadius = new CornerRadius(5) };
        addButton.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(add.Text)) return;
            var full = add.Text!.Trim();
            if (!paths.Contains(full, StringComparer.OrdinalIgnoreCase)) paths.Add(full);
            add.Text = "";
            Redraw();
        };
        var addRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { add, addButton } };
        Redraw();
        box.Children.Add(rows);
        box.Children.Add(addRow);
        return (box, () => paths);
    }

    private void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true });
            else Process.Start(new ProcessStartInfo("xdg-open", "\"" + folder + "\"") { UseShellExecute = true });
            _status.Text = "Opened " + folder;
        }
        catch (Exception ex)
        {
            _status.Text = "Could not open " + folder + ": " + ex.Message;
        }
    }

    // ---------- map ----------

    /// <summary>Redraw the map in place, for a change that does not alter the folder shown.</summary>
    private void RedrawMap()
    {
        if (_mapCanvas is { } canvas) DrawMap(canvas);
        else ShowMap();
    }

    private void ShowMap()
    {
        if (_scan is null || _node is null) { Placeholder("Reading the disk…"); return; }
        _view = "map";
        _headline.Text = "Storage map";
        _meta.Text = $"{_node.Path} · {Units.Human(_node.Bytes)} · {_node.Children.Count} items";

        var canvas = new Canvas { Background = MapBg, ClipToBounds = true };
        _mapCanvas = canvas;
        AutomationProperties.SetName(canvas, $"Storage map of {_node.Path}, {Units.Human(_node.Bytes)} in {_node.Children.Count} items");
        var host = new Border { BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = canvas };
        host.SizeChanged += (_, _) => DrawMap(canvas);
        host.AttachedToVisualTree += (_, _) => DrawMap(canvas);
        _content.Children.Clear();

        var notices = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 0, 10) };
        if (!Program.Settings.FirstRunDone) notices.Children.Add(FirstRunCard());
        if (_scan is { Denied.Count: > 0 }) notices.Children.Add(DeniedCard(_scan.Denied));
        if (notices.Children.Count == 0)
        {
            _content.Children.Add(host);
        }
        else
        {
            var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
            Grid.SetRow(notices, 0);
            grid.Children.Add(notices);
            Grid.SetRow(host, 1);
            grid.Children.Add(host);
            _content.Children.Add(grid);
        }
        Dispatcher.UIThread.Post(() => DrawMap(canvas), DispatcherPriority.Loaded);
    }

    /// <summary>
    /// What the window shows when the folder cannot be read at all: the reason, the path
    /// it tried, and the two ways out. No empty map pretending everything is fine.
    /// </summary>
    private void ShowScanError(string reason, string hint)
    {
        _headline.Text = "Cannot read this folder";
        _meta.Text = _root;
        _status.Text = "Nothing was read. Nothing was changed.";
        _stats.Text = "Nothing read\n" + _root;

        var card = new Border
        {
            Background = Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(22, 20),
            VerticalAlignment = VerticalAlignment.Top,
        };
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(new TextBlock { Text = reason, FontSize = 17, FontWeight = FontWeight.SemiBold, Foreground = TextBrush, TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = _root, FontSize = 13, Foreground = Dim, TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = hint, FontSize = 12.5, Foreground = Dim2, TextWrapping = TextWrapping.Wrap, MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left });

        var path = new TextBox { Text = _root, FontSize = 13, Width = 520, HorizontalAlignment = HorizontalAlignment.Left };
        var open = new Button { Content = "Read this folder", Background = Accent, Foreground = Brushes.White, Padding = new Thickness(14, 7), CornerRadius = new CornerRadius(7) };
        open.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(path.Text)) return;
            _root = Path.GetFullPath(path.Text!.Trim());
            _scan = null;
            _node = null;
            _index = null;
            _up.Clear();
            Program.Log.Info("reading " + _root + " after a failed start");
            StartScan();
        };
        var retry = new Button { Content = "Try again", Padding = new Thickness(14, 7), CornerRadius = new CornerRadius(7) };
        retry.Click += (_, _) => StartScan();
        var settings = new Button { Content = "Open settings", Padding = new Thickness(14, 7), CornerRadius = new CornerRadius(7) };
        settings.Click += (_, _) => ShowSettings();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { open, retry, settings } };
        stack.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { path, buttons } });
        card.Child = stack;

        _content.Children.Clear();
        _content.Children.Add(card);
    }

    private Control FirstRunCard()
    {
        var card = new Border
        {
            Background = Solid("#f2f7fd"),
            BorderBrush = Solid("#c9dbf5"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(18, 14),
        };
        var text = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = "Platmap reads a drive and shows you where the space went", FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = TextBrush },
                new TextBlock
                {
                    Text = "Nothing here deletes a file. Delete, cleanup and a rename all write down what they are about to do before they touch anything, a delete moves the file into a bin inside the folder, and Restore puts it back where it came from. F2 renames the row you picked, Ctrl+Shift+N makes a folder, and Ctrl+F searches every file on the drive.",
                    FontSize = 12.5,
                    Foreground = Dim,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 900,
                    HorizontalAlignment = HorizontalAlignment.Left,
                },
                new TextBlock
                {
                    Text = "Settings and the log live in " + Settings.Folder,
                    FontSize = 11.5,
                    Foreground = Dim2,
                    TextWrapping = TextWrapping.Wrap,
                },
            },
        };
        var gotIt = new Button
        {
            Content = "Got it",
            Background = Accent,
            Foreground = Brushes.White,
            Padding = new Thickness(14, 6),
            CornerRadius = new CornerRadius(7),
            VerticalAlignment = VerticalAlignment.Center,
        };
        gotIt.Click += (_, _) =>
        {
            Program.Settings.FirstRunDone = true;
            Program.Settings.Save();
            Program.Log.Info("first-run note dismissed");
            ShowMap();
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        grid.Children.Add(text);
        Grid.SetColumn(gotIt, 1);
        gotIt.Margin = new Thickness(16, 0, 0, 0);
        grid.Children.Add(gotIt);
        card.Child = grid;
        return card;
    }

    private Control DeniedCard(IReadOnlyList<string> denied)
    {
        var shown = denied.Take(3).ToList();
        var card = new Border
        {
            Background = Solid("#fdf3f2"),
            BorderBrush = Solid("#f0cdc9"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(18, 12),
        };
        var stack = new StackPanel { Spacing = 3 };
        stack.Children.Add(new TextBlock
        {
            Text = denied.Count + (denied.Count == 1 ? " folder could not be read" : " folders could not be read") + ", so its size is missing from this map",
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = TextBrush,
        });
        foreach (var path in shown)
            stack.Children.Add(new TextBlock { Text = path, FontSize = 11.5, Foreground = Dim, TextTrimming = TextTrimming.CharacterEllipsis });
        if (denied.Count > shown.Count)
            stack.Children.Add(new TextBlock { Text = "and " + (denied.Count - shown.Count) + " more, listed in the log", FontSize = 11.5, Foreground = Dim2 });
        card.Child = stack;
        return card;
    }

    private void DrawMap(Canvas canvas)
    {
        canvas.Children.Clear();
        if (_node is null) return;
        double w = canvas.Bounds.Width, h = canvas.Bounds.Height;
        if (w < 10 || h < 10) return;

        var kids = _node.Children.Where(c => c.Bytes > 0).ToList();
        var empties = _node.Children.Where(c => c.Bytes == 0).ToList();
        if (kids.Count == 0 && empties.Count == 0) return;
        _mapOrder.Clear();
        _mapOrder.AddRange(kids);
        _mapOrder.AddRange(empties);
        if (_mapSelected >= _mapOrder.Count) _mapSelected = _mapOrder.Count - 1;
        // An empty folder, or a zero-byte file, has no bytes, so on a map where area is bytes it
        // can have no area. It gets a small marker in a strip under the map instead, and the
        // arrows and Enter reach it exactly like a tile.
        double stripH = empties.Count > 0 ? 34 : 0;
        double mapHeight = Math.Max(40, h - 12 - stripH);
        var tiles = kids.Count > 0
            ? Treemap.Squarify(kids.Select(k => (double)k.Bytes).ToList(), new Platmap.Core.Rect(6, 6, w - 12, mapHeight))
            : Array.Empty<Tile>();
        double total = kids.Sum(k => (double)k.Bytes);

        foreach (var tile in tiles)
        {
            var node = kids[tile.Index];
            var color = Palette[StableHash(node.Name) % Palette.Length];
            bool selected = tile.Index == _mapSelected;
            var box = new Border
            {
                Background = new SolidColorBrush(Color.Parse(color)),
                BorderBrush = selected ? Accent : MapBg,
                BorderThickness = new Thickness(selected ? 4 : 2),
                CornerRadius = new CornerRadius(2),
                Width = Math.Max(0, tile.Rect.W),
                Height = Math.Max(0, tile.Rect.H),
                Child = tile.Rect.W > 60 && tile.Rect.H > 26
                    ? new StackPanel
                    {
                        Margin = new Thickness(7, 5),
                        Children =
                        {
                            new TextBlock { Text = node.Name, FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                            new TextBlock
                            {
                                Text = $"{Units.Human(node.Bytes)} · {(total > 0 ? node.Bytes / total * 100 : 0):0}%",
                                FontSize = 11,
                                Foreground = new SolidColorBrush(Color.Parse("#f2f7fd")),
                            },
                        },
                    }
                    : null,
            };
            // A screen reader gets the same sentence a sighted person reads off the tile.
            AutomationProperties.SetName(box, $"{node.Name}, {Units.Human(node.Bytes)}, {(total > 0 ? node.Bytes / total * 100 : 0):0} percent of {_node?.Name ?? "this folder"}");
            AutomationProperties.SetHelpText(box, node.IsFile ? "File." : "Folder. Press Enter to open it.");
            Canvas.SetLeft(box, tile.Rect.X);
            Canvas.SetTop(box, tile.Rect.Y);
            box.PointerPressed += (_, e) =>
            {
                if (e.ClickCount >= 2)
                {
                    if (!node.IsFile) { _up.Push(_node!); _node = node; _mapSelected = -1; ShowMap(); }
                }
                else if (_mapSelected != tile.Index)
                {
                    _mapSelected = tile.Index;
                    ShowMap();
                }
            };
            canvas.Children.Add(box);
        }

        // The markers for what has no bytes. Sized to fit the width so every empty folder in the
        // folder is on the map, not only the first few.
        if (empties.Count > 0)
        {
            double size = Math.Clamp((w - 12) / empties.Count - 4, 6, 22);
            double step = size + 4;
            double x = 6;
            double y = 6 + mapHeight + 6;
            for (int i = 0; i < empties.Count; i++)
            {
                var node = empties[i];
                int order = kids.Count + i;
                bool selected = order == _mapSelected;
                var box = new Border
                {
                    Background = MapBg,
                    BorderBrush = selected ? Accent : Solid("#c3ceda"),
                    BorderThickness = new Thickness(selected ? 3 : 1),
                    CornerRadius = new CornerRadius(4),
                    Width = size,
                    Height = size,
                };
                ToolTip.SetTip(box, node.Name + " · empty");
                AutomationProperties.SetName(box, $"{node.Name}, empty, 0 bytes");
                AutomationProperties.SetHelpText(box, node.IsFile ? "File. Press Enter to open it." : "Empty folder. Press Enter to open it.");
                Canvas.SetLeft(box, x);
                Canvas.SetTop(box, y);
                int at = order;
                box.PointerPressed += (_, e) =>
                {
                    if (e.ClickCount >= 2)
                    {
                        if (!node.IsFile) { _up.Push(_node!); _node = node; _mapSelected = -1; ShowMap(); }
                    }
                    else if (_mapSelected != at)
                    {
                        _mapSelected = at;
                        ShowMap();
                    }
                };
                canvas.Children.Add(box);
                x += step;
            }
        }
    }

    // ---------- folder view ----------

    private void ShowFolder()
    {
        if (_node is null) { Placeholder("Reading the disk…"); return; }
        _view = "folder";
        _headline.Text = "Folder view";
        if (!string.Equals(_folderShown, _node.Path, StringComparison.Ordinal))
        {
            _folderShown = _node.Path;
            if (_filter.Length > 0) { ClearFilter(releaseKeyboard: false); return; }
        }

        // The list comes from the folder itself, not from the scan: the scan keeps only a
        // folder's largest files so a big drive fits in memory, and a list that hides
        // files is not a file manager.
        var known = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in _node.Children) known[c.Path] = c;
        var listing = FolderListing.Read(_node.Path, known);
        if (!listing.Ok) Say(listing.Problem);
        var source = listing.Ok ? listing.Entries : _node.Children;

        var matching = Filtering.ByName(source, _filter);
        var ordered = Sorting.Order(matching, _sortKey, _sortAsc, Program.Settings.FoldersFirst);
        _folderOrder.Clear();
        _folderOrder.AddRange(ordered.Take(300));

        // A picked file that is no longer on screen (filtered out, moved, sorted away)
        // cannot stay picked, and the cursor row is always one of the picked.
        _folderPicked.RemoveAll(p => !_folderOrder.Any(c => string.Equals(c.Path, p, StringComparison.Ordinal)));
        if (_selectAfterRefresh is { } want)
        {
            var at = _folderOrder.FindIndex(c => string.Equals(c.Path, want, StringComparison.Ordinal));
            if (at >= 0)
            {
                // The row that just changed is the one you are looking at, so the pick
                // follows it instead of staying on whatever was picked before.
                _folderSelected = at;
                _folderPicked.Clear();
                _folderPicked.Add(want);
            }
            _selectAfterRefresh = null;
        }
        if (_folderSelected >= _folderOrder.Count) _folderSelected = _folderOrder.Count - 1;
        if (_folderPicked.Count == 0 && _folderSelected >= 0 && _folderSelected < _folderOrder.Count)
            _folderPicked.Add(_folderOrder[_folderSelected].Path);

        _meta.Text = $"{_node.Path} · {Units.Human(_node.Bytes)} · {source.Count:N0} items · {SortLine()}{FoldersLine()}{FilterLine(matching.Count)}{PickedLine()}";
        _filterCount.Text = _filter.Trim().Length == 0 ? "" : $"{matching.Count:N0} of {source.Count:N0}";

        var rows = new StackPanel { Spacing = 0 };
        if (_showDetails && _folderSelected >= 0 && _folderSelected < _folderOrder.Count)
            rows.Children.Add(DetailsCard(_folderOrder[_folderSelected]));
        rows.Children.Add(FolderHeader());
        double total = Math.Max(1, _node.Bytes);
        if (_folderOrder.Count == 0)
        {
            var note = _filter.Length > 0
                ? $"Nothing in this folder has \"{_filter}\" in its name. Esc clears the filter."
                : "This folder is empty.";
            rows.Children.Add(new Border
            {
                Padding = new Thickness(16, 14),
                Child = new TextBlock { Text = note, FontSize = 13, Foreground = Dim, TextWrapping = TextWrapping.Wrap },
            });
        }
        foreach (var c in _folderOrder)
        {
            bool selected = _folderPicked.Contains(c.Path);
            var name = c.Name;
            var size = c.BytesKnown ? Units.Human(c.Bytes) : "—";
            var share = c.BytesKnown ? c.Bytes / total * 100 : 0;
            var items = c.IsFile ? "—" : c.ItemCount.ToString("N0");
            var when = c.Modified?.LocalDateTime.ToString("yyyy-MM-dd HH:mm") ?? "—";
            var row = Row(new[] { name, size, c.BytesKnown ? share.ToString("0.0") + "%" : "—", items, when }, selected: selected,
                spoken: $"{name}, {size}, {share:0.0} percent of the folder, {items} {(c.IsFile ? "" : (c.ItemCount == 1 ? "item" : "items"))}, modified {when}{(selected ? ", picked" : "")}");
            row.PointerPressed += (_, e) =>
            {
                if (e.ClickCount >= 2)
                {
                    if (!c.IsFile) { _up.Push(_node!); _node = c; _folderSelected = -1; _folderPicked.Clear(); ShowFolder(); }
                    else { var problem = OpenPath(c.Path); _status.Text = problem.Length == 0 ? "Opened " + c.Name : problem; }
                }
                else
                {
                    int at = _folderOrder.IndexOf(c);
                    if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) PickRangeTo(at);
                    else if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) PickToggle(at);
                    else PickOnly(at);
                    ShowFolder();
                    if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed) NoteDragStart();
                }
            };
            if (!c.IsFile) AllowDropOn(row, c.Path, DropInto);
            rows.Children.Add(row);
        }
        var hint = _split
            ? "Tab switches sides · F6 moves the picked rows to the other side · F7 copies them there · Ctrl or Shift with a click picks several, Shift picks the whole range · Ctrl+A picks every row · Ctrl+C, Ctrl+X and Ctrl+V copy and paste · Ctrl+Z takes back the last move or copy · Enter opens · Backspace goes up · F2 renames · Delete moves to the bin · / filters by name · Alt+Enter shows the row"
            : "Click a column heading to sort · / filters by name · Ctrl or Shift with a click picks several, Shift picks the whole range · Shift with Up and Down extends · Ctrl+A picks every row · Ctrl+C, Ctrl+X and Ctrl+V copy, cut and paste · Ctrl+Z takes back the last move or copy · Ctrl+Shift+C and Ctrl+Shift+M send the picked rows to a folder you type · Alt+Enter shows what is on the selected row · F5 reads the folder again · F keeps folders above files · Home and End jump · Up and Down move · Enter opens · Backspace goes up · F2 renames · Ctrl+Shift+N makes a folder · Ctrl+L jumps to a path · Alt+Left and Alt+Right go back and forward · Delete moves what is picked to the bin";
        ShowFolderBody(Table(rows), hint);
    }

    /// <summary>How many rows are picked and how big they are, or nothing when it is just the cursor row.</summary>
    private string PickedLine()
    {
        if (_folderPicked.Count <= 1) return "";
        long bytes = _folderOrder.Where(c => _folderPicked.Contains(c.Path)).Sum(c => c.Bytes);
        return $" · {_folderPicked.Count} picked, {Units.Human(bytes)}";
    }

    private void PickOnly(int at)
    {
        if (at < 0 || at >= _folderOrder.Count) return;
        _folderSelected = at;
        _folderPicked.Clear();
        _folderPicked.Add(_folderOrder[at].Path);
    }

    private void PickToggle(int at)
    {
        if (at < 0 || at >= _folderOrder.Count) return;
        var path = _folderOrder[at].Path;
        _folderSelected = at;
        if (!_folderPicked.Remove(path)) _folderPicked.Add(path);
        if (_folderPicked.Count == 0) _folderPicked.Add(path);
    }

    /// <summary>From the cursor row to the clicked row, both ends included.</summary>
    private void PickRangeTo(int at)
    {
        if (at < 0 || at >= _folderOrder.Count || _folderOrder.Count == 0) return;
        _folderPicked.Clear();
        foreach (var path in Picking.Range(_folderOrder.Select(c => c.Path).ToList(), _folderSelected, at))
            _folderPicked.Add(path);
        _folderSelected = at;
    }

    /// <summary>Extending with Shift+arrow: the row the cursor moved onto joins the picked set.</summary>
    private void PickExtendTo(int at)
    {
        if (at < 0 || at >= _folderOrder.Count) return;
        _folderSelected = at;
        var path = _folderOrder[at].Path;
        if (!_folderPicked.Contains(path)) _folderPicked.Add(path);
    }

    private void PickAll()
    {
        _folderPicked.Clear();
        foreach (var c in _folderOrder) _folderPicked.Add(c.Path);
        if (_folderSelected < 0 && _folderOrder.Count > 0) _folderSelected = 0;
        ShowFolder();
    }

    private List<string> PickedPaths()
    {
        var picked = _folderOrder.Where(c => _folderPicked.Contains(c.Path)).Select(c => c.Path).ToList();
        if (picked.Count == 0 && _folderSelected >= 0 && _folderSelected < _folderOrder.Count)
            picked.Add(_folderOrder[_folderSelected].Path);
        return picked;
    }

    /// <summary>True when the keys belong to the second pane rather than the list.</summary>
    private bool SideHasKeys => _split && _sideActive && _side is not null;

    /// <summary>
    /// Ctrl+C and Ctrl+X: hold the picked rows, and say what will happen on paste. With two
    /// panes open the rows come from the side that was clicked last, like every other key:
    /// picking a row in the second pane and pressing Ctrl+C used to copy the list's rows.
    /// </summary>
    private void ClipPicked(bool cut)
    {
        var inSide = SideHasKeys;
        var picked = inSide ? _side!.PickedPaths() : PickedPaths();
        if (picked.Count == 0)
        {
            Say(inSide
                ? "Pick a row in the other pane first, then Ctrl+C to copy it or Ctrl+X to cut it."
                : "Pick a row first, then Ctrl+C to copy it or Ctrl+X to cut it.");
            return;
        }
        var rows = inSide
            ? _side!.Rows.Where(r => _side.Picked.Contains(r.Path)).ToList()
            : _folderOrder.Where(c => _folderPicked.Contains(c.Path)).ToList();
        _clipboard.Clear();
        _clipboard.AddRange(picked);
        _clipboardCut = cut;
        var what = picked.Count == 1 ? "1 item" : picked.Count + " items";
        var where = inSide
            ? "the other pane, or into this pane if you press it here"
            : "the folder you are in";
        Say(cut
            ? $"{what}{SizeOf(rows)} ready to move. Ctrl+V puts it in {where}."
            : $"{what}{SizeOf(rows)} on the clipboard. Ctrl+V copies it into {where}.");
    }

    /// <summary>
    /// The size to put in a sentence about picked rows, or nothing at all when one of them
    /// has not been measured: a folder listed in a folder view has no size until something
    /// walks it, and "1 item (0 B)" would be a lie.
    /// </summary>
    private static string SizeOf(IReadOnlyList<Node> rows)
    {
        if (rows.Count == 0 || rows.Any(r => !r.BytesKnown)) return "";
        return " (" + Units.Human(rows.Sum(r => r.Bytes)) + ")";
    }

    /// <summary>Ctrl+Z: put back the last thing that moved a file, from the journal.</summary>
    private void UndoLast()
    {
        if (!TryBin(out var bin)) return;
        var result = Undo.Last(bin!);
        Program.Log.Info("undo: " + result.Sentence);
        Say(result.Sentence);
        if (result.Ok)
        {
            _folderSelected = -1;
            _folderPicked.Clear();
            RefreshAfterChange();
        }
    }

    /// <summary>
    /// Ctrl+Shift+C and Ctrl+Shift+M: send the picked rows to a folder typed by hand, so a
    /// move does not need you to walk to the destination first. The last destination is
    /// offered back.
    /// </summary>
    private void AskTransferTo(bool copy)
    {
        var picked = PickedPaths();
        if (picked.Count == 0) { Say("Pick a row first."); return; }
        var rows = _folderOrder.Where(c => _folderPicked.Contains(c.Path)).ToList();
        var start = _lastTransferTo ?? _node?.Path ?? _root;
        var what = picked.Count == 1 ? "1 item" : picked.Count + " items";
        Ask($"{what}{SizeOf(rows)} {(copy ? "copied" : "moved")} to which folder", start.TrimEnd(Path.DirectorySeparatorChar), typed => TransferTo(picked, typed, copy), whole: true);
    }

    private void TransferTo(List<string> picked, string destination, bool copy)
    {
        var into = destination.Trim();
        if (into.Length == 0) { Say("No folder was typed, so nothing was " + (copy ? "copied." : "moved.")); return; }
        if (!Directory.Exists(into))
        {
            Say("There is no folder at " + into + ". Nothing was " + (copy ? "copied." : "moved."));
            return;
        }
        if (!TryBin(out var bin)) return;

        var result = Transfers.To(new Edits(bin!.Journal), picked, into, copy);
        Program.Log.Info($"{(result.Copied ? "copy" : "move")}: {result.Done} of {result.Total} items into {into}, {result.Bytes} bytes");
        Say(result.Summary);
        if (result.Done > 0)
        {
            _lastTransferTo = Path.GetFullPath(into);
            _selectAfterRefresh = Path.Combine(into, Path.GetFileName(picked[0].TrimEnd(Path.DirectorySeparatorChar)));
            _folderSelected = -1;
            _folderPicked.Clear();
        }
        RefreshAfterChange();
    }

    /// <summary>
    /// Ctrl+V: copy or move the held rows into the folder on screen, through the journal.
    /// The folder on screen means the pane's folder when the pane has the keys, so Ctrl+C in
    /// one pane and Ctrl+V in the other copies across without reaching for F7.
    /// </summary>
    private void PasteIntoFolder()
    {
        if (_clipboard.Count == 0) { Say("Nothing is on the clipboard. Ctrl+C copies the picked rows, Ctrl+X cuts them."); return; }
        var inSide = SideHasKeys;
        var into = inSide ? _side!.Folder : _node?.Path;
        if (into is null) { Say("Open a folder first, then paste."); return; }
        if (!TryBin(out var bin)) return;

        var result = Transfers.To(new Edits(bin!.Journal), _clipboard, into, copy: !_clipboardCut);
        Program.Log.Info($"{(result.Copied ? "copy" : "move")}: {result.Done} of {result.Total} items into {into}, {result.Bytes} bytes");
        Say(result.Summary);
        if (result.Done > 0)
        {
            if (inSide) _side!.Reload();
            else
            {
                _selectAfterRefresh = Path.Combine(into, Path.GetFileName(_clipboard[0].TrimEnd(Path.DirectorySeparatorChar)));
                _folderSelected = -1;
                _folderPicked.Clear();
            }
        }
        if (_clipboardCut && result.AllDone) _clipboard.Clear();
        RefreshAfterChange();
    }

    /// <summary>
    /// Delete on the folder view. One row keeps the old two-press habit; several rows are
    /// moved in one batch through the same bin and journal, and the second press says how
    /// many and how much before anything moves.
    /// </summary>
    private void DeletePicked()
    {
        var picked = _folderOrder.Where(c => _folderPicked.Contains(c.Path)).ToList();
        DeletePaths(picked.Select(p => p.Path).ToList(), picked.Sum(p => p.Bytes), "deleted from the window");
    }

    /// <summary>
    /// Delete on a set of rows, from the folder view or from search results. One row keeps the
    /// old two-press habit; several go to the bin in one batch, and the second press says how
    /// many and how much before anything moves.
    /// </summary>
    private void DeletePaths(List<string> paths, long bytes, string where)
    {
        if (paths.Count == 0) { Say("Pick a row first, then press Delete."); return; }
        if (paths.Count == 1) { DeleteToBin(paths[0]); return; }

        var key = string.Join("\u0001", paths.OrderBy(p => p, StringComparer.Ordinal));
        if (_armedDeleteSet != key)
        {
            _armedDeleteSet = key;
            Say($"Press Delete again to move {paths.Count} items ({Units.Human(bytes)}) to the bin. Nothing is deleted, and all of them can be restored.");
            return;
        }
        _armedDeleteSet = null;
        if (!TryBin(out var bin)) return;
        var result = BulkActions.MoveToBin(bin!, paths, where);
        Program.Log.Info($"batch to the bin: {result.Moved} of {result.Total} items, {result.Bytes} bytes");
        Say(result.Summary);
        _folderSelected = -1;
        _folderPicked.Clear();
        _hitPicked.Clear();
        RefreshAfterChange();
    }

    /// <summary>
    /// What the selected row actually is, for the times a column is not enough: the whole
    /// path, the exact byte count, when it changed, and how much is inside a folder.
    /// </summary>
    /// <summary>The picked search results, or the row the cursor is on when nothing else is picked.</summary>
    private List<SearchHit> PickedHits()
    {
        var picked = _hits.Where(h => _hitPicked.Contains(h.Path)).ToList();
        if (picked.Count == 0 && _selected >= 0 && _selected < _hits.Count) picked.Add(_hits[_selected]);
        return picked;
    }

    /// <summary>
    /// The keys the results answer while the query box still has the keys. Returns true when the
    /// key was used here, so the box never sees it.
    /// </summary>
    private bool HandleSearchListKey(KeyEventArgs e)
    {
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        switch (e.Key)
        {
            case Key.Down when _hits.Count > 0:
                _selected = Math.Min(_selected + 1, _hits.Count - 1);
                PickOnlyHit(_selected);
                _hitsPickedByHand = true;
                RenderHits();
                return true;
            case Key.Up when _hits.Count > 0:
                _selected = Math.Max(_selected - 1, 0);
                PickOnlyHit(_selected);
                _hitsPickedByHand = true;
                RenderHits();
                return true;
            case Key.A when ctrl && _hits.Count > 0:
                _hitPicked.Clear();
                foreach (var hit in _hits) _hitPicked.Add(hit.Path);
                if (_selected < 0) _selected = 0;
                _hitsPickedByHand = true;
                RenderHits();
                return true;
            case Key.Enter when e.KeyModifiers.HasFlag(KeyModifiers.Alt) && _hits.Count > 0:
                _showDetails = !_showDetails;
                RenderHits();
                return true;
            case Key.Delete when _hitsPickedByHand:
            {
                var picked = PickedHits();
                if (picked.Count == 0) return false;
                DeletePaths(picked.Select(h => h.Path).ToList(), picked.Sum(h => h.Bytes), "deleted from search");
                return true;
            }
        }
        return false;
    }

    private void PickOnlyHit(int at)
    {
        _hitPicked.Clear();
        if (at >= 0 && at < _hits.Count) _hitPicked.Add(_hits[at].Path);
    }

    /// <summary>A search hit as the row the details card knows how to describe.</summary>
    private static Node AsNode(SearchHit hit) => new()
    {
        Name = Path.GetFileName(hit.Path),
        Path = hit.Path,
        IsFile = true,
        Bytes = hit.Bytes,
        Modified = hit.Modified,
    };

    private Control DetailsCard(Node c)
    {
        var facts = new List<(string Label, string Value)>
        {
            ("Path", c.Path),
            ("Kind", c.IsFile ? (string.IsNullOrEmpty(Path.GetExtension(c.Name)) ? "File, no extension" : Path.GetExtension(c.Name).TrimStart('.').ToUpperInvariant() + " file") : "Folder"),
        };

        if (c.IsFile)
        {
            facts.Add(("Size", $"{c.Bytes:N0} bytes ({Units.Human(c.Bytes)})"));
        }
        else
        {
            facts.Add(("Size", c.BytesKnown
                ? $"{Units.Human(c.Bytes)} inside, at every depth ({c.Bytes:N0} bytes)"
                : "not measured yet: the scan has not reached this folder"));
            facts.Add(("Directly inside", $"{c.ItemCount:N0} item{(c.ItemCount == 1 ? "" : "s")}"));
        }

        facts.Add(("Modified", c.Modified is { } when ? when.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss") : "unknown"));

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("140,*") };
        int row = 0;
        foreach (var (label, value) in facts)
        {
            var name = new TextBlock { Text = label, FontSize = 11.5, Foreground = Dim2, Margin = new Thickness(0, 2, 12, 2) };
            var text = new TextBlock { Text = value, FontSize = 12.5, Foreground = TextBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) };
            AutomationProperties.SetName(text, label + ": " + value);
            Grid.SetRow(name, row); Grid.SetColumn(name, 0);
            Grid.SetRow(text, row); Grid.SetColumn(text, 1);
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.Children.Add(name);
            grid.Children.Add(text);
            row++;
        }

        return new Border
        {
            Background = Solid("#f7f9fb"),
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 10),
            Child = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = c.Name, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = TextBrush, TextTrimming = TextTrimming.CharacterEllipsis },
                    grid,
                },
            },
        };
    }

    /// <summary>
    /// The heading row, with each column that can be sorted made clickable. The column in
    /// use carries an arrow, so the order on screen is never a guess.
    /// </summary>
    private Control FolderHeader()
    {
        var cells = new (string Label, SortKey? Key)[]
        {
            ("Name", SortKey.Name), ("Size", SortKey.Size), ("Of folder", null), ("Items", SortKey.Items), ("Modified", SortKey.Modified),
        };
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,110,90,80,150"), Margin = new Thickness(12, 0) };
        for (int i = 0; i < cells.Length; i++)
        {
            var (label, key) = cells[i];
            bool active = key is { } k && k == _sortKey;
            var tb = new TextBlock
            {
                Text = active ? label + (_sortAsc ? " ▲" : " ▼") : label,
                FontSize = 11,
                Foreground = active ? Accent : Dim2,
                FontWeight = active ? FontWeight.Bold : FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            if (i >= 1) tb.HorizontalAlignment = i == 4 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            if (i == 3) tb.Margin = new Thickness(0, 0, 16, 0);
            if (i == 4) tb.Margin = new Thickness(8, 0, 0, 0);
            Control cell = tb;
            if (key is { } sortKey)
            {
                var button = new Border { Background = Brushes.Transparent, Child = tb, Cursor = new Cursor(StandardCursorType.Hand) };
                AutomationProperties.SetName(button, $"Sort by {label.ToLowerInvariant()}");
                button.PointerPressed += (_, e) => { SortBy(sortKey); e.Handled = true; };
                cell = button;
            }
            Grid.SetColumn(cell, i);
            g.Children.Add(cell);
        }
        return new Border
        {
            Height = 32,
            Background = Solid("#f7f9fb"),
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = g,
        };
    }

    /// <summary>Clicking the column already in use turns it around; a new column starts in its natural direction.</summary>
    private void SortBy(SortKey key)
    {
        var keep = _folderSelected >= 0 && _folderSelected < _folderOrder.Count ? _folderOrder[_folderSelected].Path : null;
        if (_sortKey == key) _sortAsc = !_sortAsc;
        else { _sortKey = key; _sortAsc = Sorting.DefaultAscending(key); }
        if (keep is not null) _selectAfterRefresh = keep;
        ShowFolder();
    }

    /// <summary>S cycles the column and Shift+S turns it around, for people who never touch the mouse.</summary>
    private void CycleSort(bool backwards)
    {
        var order = new[] { SortKey.Name, SortKey.Size, SortKey.Items, SortKey.Modified };
        int at = Array.IndexOf(order, _sortKey);
        var keep = _folderSelected >= 0 && _folderSelected < _folderOrder.Count ? _folderOrder[_folderSelected].Path : null;
        if (backwards) _sortAsc = !_sortAsc;
        else
        {
            _sortKey = order[(at + 1) % order.Length];
            _sortAsc = Sorting.DefaultAscending(_sortKey);
        }
        if (keep is not null) _selectAfterRefresh = keep;
        ShowFolder();
    }

    /// <summary>F: folders above files or mixed in, remembered between runs.</summary>
    private void ToggleFoldersFirst()
    {
        Program.Settings.FoldersFirst = !Program.Settings.FoldersFirst;
        try { Program.Settings.Save(); } catch (Exception ex) { Program.Log.Warn("settings not saved: " + ex.Message); }
        Say(Program.Settings.FoldersFirst ? "Folders are kept above files." : "Folders and files are ordered together.");
        ShowFolder();
    }

    /// <summary>F5: read the folder again, so a file that changed on disk shows its new size.</summary>
    private void RereadFolder()
    {
        if (_node is null) return;
        ShowFolder();
        Say("Read " + Short(_node.Path) + " again: " + _folderOrder.Count + " rows.");
    }

    private string SortLine() => _sortKey switch
    {
        SortKey.Name => _sortAsc ? "sorted by name, A to Z" : "sorted by name, Z to A",
        SortKey.Size => _sortAsc ? "sorted by size, smallest first" : "sorted by size, largest first",
        SortKey.Items => _sortAsc ? "sorted by item count, fewest first" : "sorted by item count, most first",
        SortKey.Modified => _sortAsc ? "sorted by modified time, oldest first" : "sorted by modified time, newest first",
        _ => "sorted",
    };

    private string FoldersLine() => Program.Settings.FoldersFirst ? " · folders first" : "";

    private string FilterLine(int matched)
    {
        if (_filter.Trim().Length == 0) return "";
        var text = $" · {matched:N0} of {_node?.Children.Count ?? 0:N0} names match \"{_filter.Trim()}\"";
        if (matched > 300) text += ", showing the first 300";
        return text;
    }

    private void OpenFilter()
    {
        if (_view != "folder") return;
        _filterBar.IsVisible = true;
        _filterBox.Focus();
        _filterBox.CaretIndex = _filterBox.Text?.Length ?? 0;
    }

    private void ClearFilter(bool releaseKeyboard)
    {
        _filter = "";
        _filterSyncing = true;
        _filterBox.Text = "";
        _filterSyncing = false;
        _filterBar.IsVisible = false;
        if (releaseKeyboard) FocusManager?.ClearFocus();
        if (_view == "folder" && _node is not null) ShowFolder();
    }

    private void OnFilterChanged(object? sender, TextChangedEventArgs e)
    {
        if (_filterSyncing) return;
        _filter = _filterBox.Text ?? "";
        if (_view == "folder") ShowFolder();
    }

    private void OnFilterKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                ClearFilter(releaseKeyboard: true);
                e.Handled = true;
                break;
            case Key.Enter:
                // The rows get the keyboard back, and the filter stays on: the heading
                // line keeps saying so.
                _filterBar.IsVisible = false;
                FocusManager?.ClearFocus();
                e.Handled = true;
                break;
            case Key.Up:
            case Key.Down:
                // Arrow keys belong to the rows even while the filter has the keyboard.
                _filterBar.IsVisible = false;
                FocusManager?.ClearFocus();
                FolderKey(e);
                e.Handled = true;
                break;
        }
    }

    internal static Control Row(string[] cells, bool header = false, bool selected = false, string? spoken = null)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,110,90,80,150"), Margin = new Thickness(12, 0) };
        for (int i = 0; i < cells.Length; i++)
        {
            var tb = new TextBlock
            {
                Text = cells[i],
                FontSize = header ? 11 : 13,
                Foreground = header ? Dim2 : (i == 1 ? Dim : TextBrush),
                FontWeight = header ? FontWeight.SemiBold : FontWeight.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            if (i >= 1) tb.HorizontalAlignment = i == 4 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            // Numbers must not run into the column beside them: the item count and the
            // date were reading as one string ("802026-12-12 05:07").
            if (i == 3) tb.Margin = new Thickness(0, 0, 16, 0);
            if (i == 4) tb.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(tb, i);
            g.Children.Add(tb);
        }
        var border = new Border
        {
            Height = header ? 32 : 31,
            Background = header ? Solid("#f7f9fb") : selected ? Solid("#e8f0fc") : Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = g,
        };
        if (spoken is not null) AutomationProperties.SetName(border, spoken);
        return border;
    }

    /// <summary>One rounded table with its own scroller, which both panes are built from.</summary>
    private static Control Table(Control content) => new Border
    {
        Background = Panel,
        BorderBrush = Line,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10),
        ClipToBounds = true,
        Child = new ScrollViewer { Content = content },
    };

    private void Scroll(Control content, string? hint = null)
    {
        _content.Children.Clear();
        var table = Table(content);
        if (hint is null)
        {
            _content.Children.Add(table);
            return;
        }
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var line = new TextBlock { Text = hint, FontSize = 11.5, Foreground = Dim2, Margin = new Thickness(2, 0, 0, 8) };
        Grid.SetRow(line, 0);
        grid.Children.Add(line);
        Grid.SetRow(table, 1);
        grid.Children.Add(table);
        _content.Children.Add(grid);
    }

    // ---------- dragging rows ----------

    /// <summary>
    /// Dragging a row is the mouse version of F6: the row follows the pointer and lands in
    /// the folder it is dropped on. The press that starts a drag is also the press that
    /// picks the row, and the list is rebuilt on that press, so the press records what is
    /// picked and one window-level mover starts the drag from there.
    /// </summary>
    private void NoteDragStart()
    {
        _dragPaths.Clear();
        _dragPaths.AddRange(PickedPaths());
        _dragFrom = _lastPointer;
        if (_dragPaths.Count == 0) _dragFrom = null;
    }

    private async void OnWindowPointerMoved(object? sender, PointerEventArgs e)
    {
        _lastPointer = e.GetPosition(this);
        if (_dragFrom is not { } from || _dragging || _dragPaths.Count == 0) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { _dragFrom = null; return; }
        var now = e.GetPosition(this);
        if (Math.Abs(now.X - from.X) < 6 && Math.Abs(now.Y - from.Y) < 6) return;

        var paths = _dragPaths.ToList();
        _dragging = true;
        _dragFrom = null;
        try
        {
            var data = new DataObject();
            data.Set(DragFormat, string.Join("\n", paths));
            var effect = await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
            Program.Log.Info($"drag of {paths.Count} item(s) ended with {effect}");
        }
        catch (Exception ex)
        {
            Program.Log.Warn("drag failed: " + ex.Message);
        }
        finally
        {
            _dragging = false;
            _dragPaths.Clear();
        }
    }

    /// <summary>
    /// Makes a row a drop target for rows dragged from the other pane. One helper for both
    /// directions, so a drop behaves the same whichever side it lands on.
    /// </summary>
    internal static void AllowDropOn(Control row, string folder, Action<string, List<string>> drop)
    {
        DragDrop.SetAllowDrop(row, true);
        row.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            if (!e.Data.Contains(DragFormatName)) return;
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
        });
        row.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (e.Data.Get(DragFormatName) is not string text) return;
            e.Handled = true;
            drop(folder, text.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList());
        });
    }

    /// <summary>What to do when rows are dropped on a folder: the same move as F6.</summary>
    private void DropInto(string folder, List<string> paths)
    {
        if (paths.Count == 0) return;
        TransferTo(paths, folder, copy: false);
        _side?.Reload();
        if (_view == "folder") ShowFolder();
    }

    // ---------- two panes ----------

    /// <summary>
    /// The folder view with its hint line and, when it is on, a second pane beside the list.
    /// The second pane is there for one job: holding the folder things are going into, so a
    /// move does not need a walk.
    /// </summary>
    private void ShowFolderBody(Control left, string hint)
    {
        _content.Children.Clear();
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(2, 0, 0, 8) };
        var toggle = new Button
        {
            Content = _split ? "One pane" : "Two panes",
            FontSize = 11.5,
            Padding = new Thickness(9, 3),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(toggle, _split ? "Close the second pane" : "Open a second pane beside this folder");
        toggle.Click += (_, _) => ToggleSplit();
        Grid.SetColumn(toggle, 0);
        bar.Children.Add(toggle);
        var hintText = new TextBlock
        {
            Text = hint,
            FontSize = 11.5,
            Foreground = Dim2,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(hintText, 1);
        bar.Children.Add(hintText);
        Grid.SetRow(bar, 0);
        grid.Children.Add(bar);

        Control body = left;
        if (_split)
        {
            EnsureSide();
            _side!.Reload();
            // The second pane is built once and then kept mounted, so typing in its filter
            // box is not interrupted by the window redrawing around it.
            _splitGrid ??= BuildSplitGrid();
            // The split grid outlives one redraw, so it is taken out of the panel it was in
            // before it is added to the new one; without this the second redraw threw
            // "The control Grid already has a visual parent Grid" and took the window down.
            if (_splitGrid.Parent is Panel oldParent) oldParent.Children.Remove(_splitGrid);
            _leftHost!.Content = left;
            _rightHost!.Content ??= _side.Build(_sideActive);
            _side.Update(_sideActive);
            body = _splitGrid;
        }
        Grid.SetRow(body, 1);
        grid.Children.Add(body);
        _content.Children.Add(grid);
    }

    private Grid? _splitGrid;
    private ContentControl? _leftHost;
    private ContentControl? _rightHost;

    private Grid BuildSplitGrid()
    {
        var two = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        _leftHost = new ContentControl();
        Grid.SetColumn(_leftHost, 0);
        two.Children.Add(_leftHost);
        _rightHost = new ContentControl();
        Grid.SetColumn(_rightHost, 2);
        two.Children.Add(_rightHost);
        return two;
    }

    /// <summary>The second pane starts on the folder above this one, which is where things usually go.</summary>
    private void EnsureSide()
    {
        if (_side is null)
        {
            var here = (_node?.Path ?? _root).TrimEnd(Path.DirectorySeparatorChar);
            var start = Program.Settings.SplitFolder is { Length: > 0 } saved && Directory.Exists(saved)
                ? saved
                : Path.GetDirectoryName(here) ?? _root;
            if (!Directory.Exists(start)) start = _root;
            _side = new SidePane(start)
            {
                Say = message => Say(message),
                OpenFile = OpenPath,
                Changed = () => { if (_view == "folder") ShowFolder(); },
                Activated = () => { _sideActive = true; },
                DropInto = DropInto,
                BeginDrag = paths => { _dragPaths.Clear(); _dragPaths.AddRange(paths); _dragFrom = _lastPointer; },
            };
            Program.Log.Info("second pane opened on " + _side.Folder);
        }
    }

    private void ToggleSplit()
    {
        _split = !_split;
        Program.Settings.SplitView = _split;
        if (_split)
        {
            EnsureSide();
            if (_side is not null) Program.Settings.SplitFolder = _side.Folder;
        }
        Program.Settings.Save();
        _sideActive = false;
        if (_view == "folder") ShowFolder();
        Say(_split
            ? "Two panes. Tab switches sides, F6 moves the picked rows to the other side, F7 copies them there."
            : "One pane.");
    }

    /// <summary>F6 and F7: carry the picked rows from the side that was clicked last to the other one.</summary>
    private void TransferBetweenSides(bool copy)
    {
        if (!_split || _side is null)
        {
            Say("The second pane is closed, so there is no other side to send to. The Two panes button opens it.");
            return;
        }
        bool fromLeft = !_sideActive;
        var picked = fromLeft
            ? _folderOrder.Where(c => _folderPicked.Contains(c.Path)).Select(c => c.Path).ToList()
            : _side.PickedPaths();
        var dest = fromLeft ? _side.Folder : (_node?.Path ?? _root);
        if (picked.Count == 0) { Say("Pick a row first, then press " + (copy ? "F7." : "F6.")); return; }
        var from = Path.GetFullPath(fromLeft ? (_node?.Path ?? _root) : _side.Folder).TrimEnd(Path.DirectorySeparatorChar);
        if (string.Equals(Path.GetFullPath(dest).TrimEnd(Path.DirectorySeparatorChar), from, StringComparison.OrdinalIgnoreCase))
        {
            Say("Both panes are showing " + from + ", so there is nowhere to put it.");
            return;
        }
        TransferTo(picked, dest, copy);
        _side.Reload();
    }

    /// <summary>Ctrl+Shift+N on the other pane: make a folder in the folder it is showing.</summary>
    private void NewFolderInSide()
    {
        if (_side is null) { NewFolderHere(); return; }
        var parent = _side.Folder;
        Ask("New folder in " + Short(parent), "New folder", name =>
        {
            if (!TryBin(out var bin)) return;
            var result = new Edits(bin!.Journal).NewFolder(parent, name);
            Say(result.Sentence);
            if (result.Ok)
            {
                Program.Log.Info(result.Sentence);
                _side.Reload();
                RefreshAfterChange();
            }
            else
            {
                Program.Log.Warn("new folder refused: " + result.Sentence);
            }
        });
    }

    /// <summary>F2 on the other pane: rename the row its cursor is on, through the same journal.</summary>
    private void RenameInSide()
    {
        if (_side is null) return;
        if (_side.Picked.Count > 1)
        {
            Say($"F2 renames one row at a time. {_side.Picked.Count} are picked in the other pane; click one, or press Esc to drop the rest.");
            return;
        }
        var row = _side.CursorRow;
        if (row is null) { Say("Pick a row in the other pane first, then press F2."); return; }
        Ask("Rename " + row.Name + " to", row.Name, typed =>
        {
            if (!TryBin(out var bin)) return;
            var result = new Edits(bin!.Journal).Rename(row.Path, typed);
            Say(result.Sentence);
            if (result.Ok)
            {
                Program.Log.Info(result.Sentence);
                _side.Reload();
                RefreshAfterChange();
            }
            else
            {
                Program.Log.Warn("rename refused: " + result.Sentence);
            }
        });
    }

    /// <summary>Delete on the other pane, through the same bin and journal as everywhere else.</summary>
    private void DeleteInSide()
    {
        if (_side is null) return;
        var picked = _side.Rows.Where(c => _side.Picked.Contains(c.Path)).ToList();
        if (picked.Count == 0) { Say("Pick a row in the other pane first, then press Delete."); return; }
        if (picked.Count == 1)
        {
            var path = picked[0].Path;
            if (_armedDeletePath != path)
            {
                _armedDeletePath = path;
                Say($"Press Delete again to move {picked[0].Name} to the bin. Nothing is deleted, and it can be restored.");
                return;
            }
            _armedDeletePath = null;
            if (!TryBin(out var bin)) return;
            try
            {
                var entry = bin!.Move(path, "deleted from the window");
                Program.Log.Info($"moved to the bin: {path} -> {entry.BinPath}");
                Say($"Moved {picked[0].Name} to the bin. Restore it from Cleanup. Nothing was deleted.");
                _side.Reload();
                RefreshAfterChange();
            }
            catch (Exception ex)
            {
                var (_, sentence) = Failures.Describe(ex, path);
                Say(sentence);
                Program.Log.Warn("delete refused: " + sentence);
            }
            return;
        }

        var key = string.Join("\u0001", picked.Select(p => p.Path).OrderBy(p => p, StringComparer.Ordinal));
        long bytes = picked.Sum(p => p.Bytes);
        if (_armedDeleteSet != key)
        {
            _armedDeleteSet = key;
            Say($"Press Delete again to move {picked.Count} items ({Units.Human(bytes)}) to the bin. Nothing is deleted, and all of them can be restored.");
            return;
        }
        _armedDeleteSet = null;
        if (!TryBin(out var bin2)) return;
        var result = BulkActions.MoveToBin(bin2!, picked.Select(p => p.Path).ToList(), "deleted from the window");
        Program.Log.Info($"batch to the bin: {result.Moved} of {result.Total} items, {result.Bytes} bytes");
        Say(result.Summary);
        _side.Reload();
        RefreshAfterChange();
    }

    // ---------- duplicates ----------

    private async void ShowDuplicates()
    {
        _view = "duplicates";
        if (_scan is null) { Placeholder("Reading the disk…"); return; }
        _headline.Text = "Duplicates";
        _meta.Text = "Hashing same-size files, then the whole file for the survivors";
        Placeholder("Reading duplicates…");

        var root = _node?.Path ?? _root;
        _dupes = await Task.Run(() => DuplicateFinder.Find(root, new DupesOptions
        {
            Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(root, ".platmap-bin") },
        }));

        _meta.Text = $"{_dupes.TotalGroups:N0} groups · {Units.Human(_dupes.Wasted)} recoverable · {_dupes.FilesScanned:N0} files walked · {_dupes.Hashed:N0} hashed · {_dupes.Seconds:0.0} s";
        var rows = new StackPanel();
        rows.Children.Add(Row(new[] { "Size", "Copies", "Kept", "Also here" }, header: true));
        foreach (var g in _dupes.Groups.Take(300))
        {
            var keep = DuplicateKeeper.Choose(g.Paths);
            rows.Children.Add(Row(new[]
            {
                Units.Human(g.Bytes),
                g.Exact ? "× " + g.Paths.Count : "× " + g.Paths.Count + " (prefix only)",
                Short(keep),
                Short(g.Paths.First(p => p != keep)),
            }));
        }
        Scroll(rows);
    }

    private static string Short(string path)
    {
        var parts = path.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 3 ? path : ".../" + string.Join('/', parts.Skip(parts.Length - 3));
    }

    // ---------- cleanup ----------

    private async void ShowCleanup()
    {
        _view = "cleanup";
        if (_scan is null) { Placeholder("Reading the disk…"); return; }
        _headline.Text = "Cleanup";
        _meta.Text = "Nothing leaves the disk: files move into a bin inside the folder, and every move is journalled first";
        Placeholder("Working out what could go…");

        var root = _node?.Path ?? _root;
        var dupes = _dupes ?? await Task.Run(() => DuplicateFinder.Find(root, new DupesOptions
        {
            Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(root, ".platmap-bin") },
        }));
        _dupes = dupes;
        _plan = CleanupPlan.FromDuplicates(dupes, protectedPaths: Program.Settings.Protected);
        RenderCleanup(root);
    }

    private void RenderCleanup(string root)
    {
        _content.Children.Clear();
        var stack = new StackPanel { Spacing = 10 };

        // Every delete and every copy-taken-back goes to the bin at the root the app was opened
        // on, whatever folder is on screen, so this reads that bin and not the one for the
        // folder being looked at: standing in a subfolder used to show an empty bin while the
        // file the person had just deleted sat in the root's bin.
        var binOk = Bin.TryOpen(_root, out var openedBin, out var binProblem) && openedBin is not null;
        if (!binOk)
        {
            // No bin means no move button at all: nothing is offered that cannot be done.
            stack.Children.Add(new Border
            {
                Background = Solid("#fdf3f2"),
                BorderBrush = Solid("#f0cdc9"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(18, 14),
                Child = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Text = "Cleanup cannot run in this folder", FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = TextBrush },
                        new TextBlock { Text = binProblem ?? "The bin could not be created.", FontSize = 12.5, Foreground = Dim, TextWrapping = TextWrapping.Wrap, MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left },
                        new TextBlock { Text = "Duplicates are still found and listed below; only moving them is unavailable.", FontSize = 11.5, Foreground = Dim2 },
                    },
                },
            });
            Program.Log.Warn("cleanup unavailable in " + root + ": " + (binProblem ?? "bin could not be created"));
        }

        // What is in the bin, and the one way to make it go away for good. Restore sits
        // beside it in the rows below, so emptying is never the only thing on offer.
        if (binOk && openedBin is not null)
        {
            var inBin = openedBin.Entries();
            if (inBin.Count > 0)
            {
                long binBytes = inBin.Sum(e => e.Bytes);
                var armed = _armedEmptyBin == root;
                var emptyButton = new Button
                {
                    Content = armed
                        ? $"Press again to delete {inBin.Count} item{(inBin.Count == 1 ? "" : "s")} for good"
                        : $"Empty the bin ({inBin.Count} item{(inBin.Count == 1 ? "" : "s")}, {Units.Human(binBytes)})",
                    Background = armed ? Red : Panel,
                    Foreground = armed ? Brushes.White : Red,
                    BorderBrush = Solid("#f0cdc9"),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(14, 8),
                    CornerRadius = new CornerRadius(7),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                AutomationProperties.SetName(emptyButton, "Empty the bin");
                emptyButton.Click += (_, _) =>
                {
                    if (_armedEmptyBin != root)
                    {
                        _armedEmptyBin = root;
                        Say($"Press the button again to delete {inBin.Count} item{(inBin.Count == 1 ? "" : "s")} in the bin for good. Restore anything you want first.");
                        RenderCleanup(root);
                        return;
                    }
                    _armedEmptyBin = null;
                    var gone = openedBin.Empty();
                    Program.Log.Info($"emptied the bin in {root}: {gone} items, {binBytes} bytes");
                    Say($"Deleted {gone} item{(gone == 1 ? "" : "s")} ({Units.Human(binBytes)}) from the bin for good. This one cannot be undone.");
                    RenderCleanup(root);
                };

                var binGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                binGrid.Children.Add(new StackPanel
                {
                    Spacing = 3,
                    Children =
                    {
                        new TextBlock { Text = $"{inBin.Count} item{(inBin.Count == 1 ? "" : "s")} in the bin · {Units.Human(binBytes)}", FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = TextBrush },
                        new TextBlock { Text = "The bin is " + Path.Combine(_root, Bin.DefaultFolderName) + ". Restoring puts one back where it came from. Emptying the bin is the only thing here that deletes for good.", FontSize = 11.5, Foreground = Dim2, TextWrapping = TextWrapping.Wrap, MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left },
                    },
                });
                Grid.SetColumn(emptyButton, 1);
                binGrid.Children.Add(emptyButton);

                stack.Children.Add(new Border
                {
                    Background = Panel,
                    BorderBrush = Line,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(16, 14),
                    Child = binGrid,
                });
            }
        }

        var plan = _plan;
        var head = new Border
        {
            Background = Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16, 14),
        };
        var headGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var headline = new StackPanel
        {
            Spacing = 3,
            Children =
            {
                new TextBlock
                {
                    Text = plan is null || plan.Items.Count == 0 ? "Nothing to propose" : $"{Units.Human(plan.Bytes)} could go to the bin",
                    FontSize = 19,
                    FontWeight = FontWeight.Bold,
                    Foreground = TextBrush,
                },
                new TextBlock
                {
                    Text = plan is null || plan.Items.Count == 0
                        ? "No duplicate groups in this folder."
                        : $"{plan.Items.Count} extra cop{(plan.Items.Count == 1 ? "y" : "ies")} · every file is re-checked before it moves",
                    FontSize = 12,
                    Foreground = Dim,
                },
            },
        };
        headGrid.Children.Add(headline);

        var move = new Button
        {
            Content = !binOk ? "Cannot move here"
                : plan is null || plan.Items.Count == 0 ? "Nothing to move"
                : $"Move {plan.Items.Count} file{(plan.Items.Count == 1 ? "" : "s")} to the bin",
            IsEnabled = binOk && plan is not null && plan.Items.Count > 0,
            Background = Accent,
            Foreground = Brushes.White,
            Padding = new Thickness(14, 8),
            CornerRadius = new CornerRadius(7),
            VerticalAlignment = VerticalAlignment.Center,
        };
        move.Click += async (_, _) =>
        {
            if (_plan is null) return;
            move.IsEnabled = false;
            move.Content = "Moving…";
            var bin = new Bin(root);
            var plan = _plan;
            var outcomes = await Task.Run(() => bin.Execute(plan));
            // Whatever could not be moved stays on the screen: a refusal that empties the
            // list would look like the duplicate had gone.
            var moved = outcomes.Where(o => o.Moved).Select(o => o.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var remaining = plan.Items.Where(i => !moved.Contains(i.Path)).ToList();
            _plan = remaining.Count > 0 ? new CleanupPlan { Items = remaining, Skipped = plan.Skipped } : null;
            _dupes = null;
            RenderCleanup(root);
            var failed = outcomes.Where(o => !o.Moved).ToList();
            _status.Text = failed.Count == 0
                ? $"{outcomes.Count(o => o.Moved)} moved to the bin. Nothing was deleted."
                : $"{outcomes.Count(o => o.Moved)} moved, {failed.Count} left alone. {failed[0].Reason}";
            foreach (var f in failed) Program.Log.Warn("refused to move " + f.Path + ": " + f.Reason);
        };
        Grid.SetColumn(move, 1);
        headGrid.Children.Add(move);
        head.Child = headGrid;
        stack.Children.Add(head);

        if (plan is not null)
        {
            foreach (var item in plan.Items.Take(200))
            {
                var b = new Border
                {
                    Background = Panel,
                    BorderBrush = Line,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(14, 10),
                };
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*") };
                g.Children.Add(new TextBlock { Text = Units.Human(item.Expected.Bytes), FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = TextBrush });
                var info = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = "kept    " + Short(item.Reason.Replace("duplicate of ", "")), FontSize = 12, Foreground = Dim },
                        new TextBlock { Text = "moves   " + Short(item.Path), FontSize = 12, Foreground = TextBrush },
                    },
                };
                Grid.SetColumn(info, 1);
                g.Children.Add(info);
                b.Child = g;
                stack.Children.Add(b);
            }
        }

        var entries = openedBin?.Entries() ?? (IReadOnlyList<BinEntry>)Array.Empty<BinEntry>();
        stack.Children.Add(new TextBlock
        {
            Text = entries.Count == 0
                ? "The bin is empty."
                : $"In the bin: {entries.Count} file{(entries.Count == 1 ? "" : "s")}, {Units.Human(entries.Sum(e => e.Bytes))} · nothing is deleted",
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = TextBrush,
            Margin = new Thickness(2, 8, 0, 0),
        });

        foreach (var entry in entries.Take(100))
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*,Auto,Auto"), Margin = new Thickness(14, 0) };
            row.Children.Add(new TextBlock { Text = Units.Human(entry.Bytes), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Foreground = TextBrush });
            var path = new TextBlock { Text = entry.OriginalPath, FontSize = 12, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(path, 1);
            row.Children.Add(path);
            var restore = new Button { Content = "Restore", Padding = new Thickness(10, 5), CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center };
            var id = entry.Id;
            restore.Click += async (_, _) =>
            {
                restore.IsEnabled = false;
                var result = await Task.Run(() =>
                {
                    try { return new Bin(root).Restore(id).OriginalPath; }
                    catch (Exception ex) { return "!" + Failures.Describe(ex).Sentence; }
                });
                if (result.StartsWith("!"))
                {
                    _status.Text = result[1..];
                    Program.Log.Warn("restore refused: " + _status.Text);
                }
                else _status.Text = "Restored to " + result;
                RenderCleanup(root);
            };
            // The folder a binned file came from, one click away: a person looking at the bin
            // wants to see what is left next to it before deciding to restore.
            var showFolder = new Button
            {
                Content = "Show folder",
                Padding = new Thickness(10, 5),
                CornerRadius = new CornerRadius(6),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
            };
            AutomationProperties.SetName(showFolder, "Show folder " + (Path.GetDirectoryName(entry.OriginalPath) ?? ""));
            var origin = Path.GetDirectoryName(entry.OriginalPath);
            showFolder.Click += (_, _) =>
            {
                Program.Log.Info("cleanup: show folder for " + entry.OriginalPath);
                if (string.IsNullOrEmpty(origin) || !Directory.Exists(origin))
                {
                    Say("The folder " + (origin ?? "that file came from") + " is not there any more, so there is nowhere to show. Nothing changed.");
                    return;
                }
                GoTo(origin);
            };
            Grid.SetColumn(showFolder, 2);
            row.Children.Add(showFolder);
            Grid.SetColumn(restore, 3);
            row.Children.Add(restore);
            stack.Children.Add(new Border
            {
                Height = 40,
                Background = Panel,
                BorderBrush = Line,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = row,
            });
        }

        _content.Children.Add(new ScrollViewer { Content = stack });
    }

    /// <summary>
    /// What the window shows while the first walk runs: the folder being read, how much has been
    /// found so far, where it is now, and two ways out (stop, or read somewhere smaller).
    /// </summary>
    private void ShowReading()
    {
        _content.Children.Clear();
        _headline.Text = "Reading " + _root;
        _meta.Text = "Nothing has been drawn yet: the walk reads every folder before the map means anything";
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(new TextBlock
        {
            Text = "Reading " + _root,
            FontSize = 19,
            FontWeight = FontWeight.Bold,
            Foreground = TextBrush,
        });
        _readingFiles = new TextBlock { Text = "Starting the walk…", FontSize = 14, Foreground = TextBrush };
        stack.Children.Add(_readingFiles);
        _readingWhere = new TextBlock
        {
            Text = "The first read of a whole drive takes a minute or two. You can stop it and read a smaller folder instead.",
            FontSize = 12,
            Foreground = Dim2,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 900,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        stack.Children.Add(_readingWhere);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        _stopReading = new Button
        {
            Content = "Stop reading",
            Padding = new Thickness(14, 8),
            CornerRadius = new CornerRadius(7),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(_stopReading, "Stop reading this folder");
        _stopReading.Click += (_, _) =>
        {
            _scanCancel?.Cancel();
            Say("Stopping the read. What was read so far stays on screen.");
            Program.Log.Info("scan stopped by hand: " + _root);
            if (_stopReading is not null) _stopReading.IsEnabled = false;
        };
        buttons.Children.Add(_stopReading);

        var elsewhere = new Button
        {
            Content = "Read another folder…",
            Background = Accent,
            Foreground = Brushes.White,
            Padding = new Thickness(14, 8),
            CornerRadius = new CornerRadius(7),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(elsewhere, "Read another folder instead");
        elsewhere.Click += (_, _) => Ask("Read another folder", _root, p => GoTo(p));
        buttons.Children.Add(elsewhere);
        stack.Children.Add(buttons);

        _content.Children.Add(new Border
        {
            Background = Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(18, 16),
            Child = stack,
        });
    }

    private void ReadingProgress(ScanProgress p)
    {
        if (_readingFiles is null || _readingWhere is null) return;
        _readingFiles.Text = $"{p.Files:N0} files in {p.Folders:N0} folders so far";
        _readingWhere.Text = "now in " + p.Folder;
    }

    private void Placeholder(string message)
    {
        _content.Children.Clear();
        _content.Children.Add(new Border
        {
            Background = Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Child = new TextBlock { Text = message, Foreground = Dim, FontSize = 13, Margin = new Thickness(18) },
        });
    }
}
