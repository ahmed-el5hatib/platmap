using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Platmap.Core;

namespace Platmap.Desktop;

/// <summary>
/// The second pane of the folder view: another folder you can browse while the one on the
/// left stays where it is. It exists so a move or a copy does not need a walk: pick rows on
/// one side, press F6 or F7, and they land in the folder the other side is showing. Its list
/// comes from the disk, the same read the left pane does, so it never hides files.
/// </summary>
public sealed class SidePane
{
    public string Folder { get; private set; }
    public List<Node> Rows { get; } = new();
    public HashSet<string> Picked { get; } = new(StringComparer.Ordinal);
    public int Cursor { get; private set; } = -1;

    /// <summary>How many rows the filter matched, and how many the folder holds.</summary>
    private int _matched;
    private int _total;

    private SortKey _key = SortKey.Name;
    private bool _asc = true;
    private string _filter = "";
    private Border? _control;
    private StackPanel? _head;
    private readonly TextBlock _titleText = new();
    private readonly TextBlock _countsText = new();
    private readonly StackPanel _rowsPanel = new() { Spacing = 0 };
    private bool _active;
    private readonly TextBox _filterBox = new()
    {
        Watermark = "filter by name",
        FontSize = 11.5,
        MinWidth = 150,
        Padding = new Thickness(6, 2),
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Says something on the window's status line.</summary>
    public Action<string> Say { get; set; } = _ => { };

    /// <summary>Hands a file to the system; returns the problem, or an empty string.</summary>
    public Func<string, string> OpenFile { get; set; } = _ => "";

    /// <summary>Asked for a redraw, either because this pane changed or because it was clicked.</summary>
    public Action Changed { get; set; } = () => { };

    /// <summary>This pane is the one the keys act on now.</summary>
    public Action Activated { get; set; } = () => { };

    /// <summary>Rows were dropped on a folder here: the folder, and the paths dropped.</summary>
    public Action<string, List<string>> DropInto { get; set; } = (_, _) => { };

    /// <summary>A press here may become a drag: the window tracks the pointer and starts it.</summary>
    public Action<List<string>> BeginDrag { get; set; } = _ => { };

    public SidePane(string folder)
    {
        Folder = folder;
        Reload();
    }

    public long KnownBytes => Rows.Where(r => r.BytesKnown).Sum(r => r.Bytes);

    /// <summary>The row the cursor is on, which is what F2 renames.</summary>
    public Node? CursorRow => Cursor >= 0 && Cursor < Rows.Count ? Rows[Cursor] : null;

    public List<string> PickedPaths() => Rows.Where(r => Picked.Contains(r.Path)).Select(r => r.Path).ToList();

    /// <summary>Reads the folder again from the disk and keeps whatever is still there picked.</summary>
    public void Reload()
    {
        Rows.Clear();
        if (!Directory.Exists(Folder)) { Cursor = -1; Picked.Clear(); return; }
        var listing = FolderListing.Read(Folder);
        if (!listing.Ok) { Cursor = -1; Picked.Clear(); Say(listing.Problem); return; }
        var matching = Filtering.ByName(listing.Entries, _filter);
        _matched = matching.Count;
        _total = listing.Entries.Count;
        Rows.AddRange(Sorting.Order(matching, _key, _asc, Program.Settings.FoldersFirst).Take(300));
        Picked.RemoveWhere(p => !Rows.Any(r => string.Equals(r.Path, p, StringComparison.Ordinal)));
        if (Cursor >= Rows.Count) Cursor = Rows.Count - 1;
        if (Picked.Count == 0 && Cursor >= 0 && Cursor < Rows.Count) Picked.Add(Rows[Cursor].Path);
    }

    public void GoTo(string folder)
    {
        if (!Directory.Exists(folder)) { Say("There is no folder at " + folder + ". The other pane did not move."); return; }
        Folder = Path.GetFullPath(folder);
        Cursor = -1;
        Picked.Clear();
        Reload();
        Say("Other pane: " + Folder + ".");
        Changed();
    }

    /// <summary>True when this pane is showing the folder it was given.</summary>
    public bool Showing(string folder) => string.Equals(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar),
        Folder.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

    /// <summary>The arrow keys. Shift keeps what was picked and adds the row the cursor lands on.</summary>
    public void MoveBy(int delta, bool extend = false)
    {
        if (Rows.Count == 0) return;
        Cursor = Cursor < 0 ? 0 : Math.Clamp(Cursor + delta, 0, Rows.Count - 1);
        if (!extend) Picked.Clear();
        Picked.Add(Rows[Cursor].Path);
        Changed();
    }

    public void Jump(bool toEnd)
    {
        if (Rows.Count == 0) return;
        Cursor = toEnd ? Rows.Count - 1 : 0;
        Picked.Clear();
        Picked.Add(Rows[Cursor].Path);
        Changed();
    }

    /// <summary>Shift with a click: everything from the row the cursor was on to this one.</summary>
    public void PickRangeTo(int at)
    {
        if (at < 0 || at >= Rows.Count) return;
        Picked.Clear();
        foreach (var path in Picking.Range(Rows.Select(r => r.Path).ToList(), Cursor, at)) Picked.Add(path);
        Cursor = at;
    }

    public void PickAll()
    {
        if (Rows.Count == 0) { Say("The other pane is empty."); return; }
        foreach (var r in Rows) Picked.Add(r.Path);
        Say($"Picked {Picked.Count} in the other pane.");
        Changed();
    }

    public void Enter()
    {
        if (Cursor < 0 || Cursor >= Rows.Count) { Say("Pick a row in the other pane first."); return; }
        var row = Rows[Cursor];
        if (row.IsFile)
        {
            var problem = OpenFile(row.Path);
            Say(problem.Length == 0 ? "Opened " + row.Name : problem);
            return;
        }
        GoTo(row.Path);
    }

    public void Up()
    {
        var parent = Path.GetDirectoryName(Folder.TrimEnd(Path.DirectorySeparatorChar));
        if (string.IsNullOrEmpty(parent)) { Say("The other pane is at the top of the drive."); return; }
        GoTo(parent);
    }

    public void SortBy(SortKey key)
    {
        if (_key == key) _asc = !_asc; else { _key = key; _asc = key != SortKey.Modified; }
        var keep = Cursor >= 0 && Cursor < Rows.Count ? Rows[Cursor].Path : null;
        Reload();
        if (keep is not null)
        {
            var at = Rows.FindIndex(r => string.Equals(r.Path, keep, StringComparison.Ordinal));
            if (at >= 0) Cursor = at;
        }
        Changed();
    }

    /// <summary>The pane as a control. <paramref name="active"/> draws it as the side the keys act on.</summary>
    /// <summary>
    /// The pane as a control, built once. The window keeps it mounted and calls
    /// <see cref="Update"/> on every redraw, so the filter box keeps its focus and its caret
    /// while you type; rebuilding it on each keystroke swallowed every second letter.
    /// </summary>
    public Control Build(bool active)
    {
        if (_control is not null)
        {
            Update(active);
            return _control;
        }

        _head = new StackPanel { Spacing = 4, Margin = new Thickness(12, 9, 12, 7) };
        _titleText.FontSize = 12.5;
        _titleText.FontWeight = FontWeight.SemiBold;
        _titleText.Foreground = MainWindow.TextBrush;
        _titleText.TextTrimming = TextTrimming.CharacterEllipsis;
        _head.Children.Add(_titleText);
        _countsText.FontSize = 11.5;
        _countsText.Foreground = MainWindow.Dim2;
        _head.Children.Add(_countsText);

        _filterBox.Text = _filter;
        _filterBox.TextChanged += (_, _) =>
        {
            if (_filterBox.Text == _filter) return;
            _filter = _filterBox.Text ?? "";
            Cursor = -1;
            Picked.Clear();
            Reload();
            Update(_active);
        };
        _filterBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            _filterBox.Text = "";
            e.Handled = true;
        };
        AutomationProperties.SetName(_filterBox, "Filter the other pane by name");
        _head.Children.Add(_filterBox);

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var headBorder = new Border
        {
            Child = _head,
            BorderBrush = MainWindow.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
        };
        Grid.SetRow(headBorder, 0);
        grid.Children.Add(headBorder);
        var scroller = new ScrollViewer { Content = _rowsPanel };
        Grid.SetRow(scroller, 1);
        grid.Children.Add(scroller);

        _control = new Border
        {
            Background = MainWindow.Panel,
            CornerRadius = new CornerRadius(10),
            ClipToBounds = true,
            Child = grid,
        };
        // Any click inside the pane gives it the keys, not only a click on a row: a person
        // clicking the empty space under the last row means this pane, and pressing Ctrl+C
        // straight after must not copy the list's rows instead.
        _control.PointerPressed += (_, _) => Activated();
        Update(active);
        return _control;
    }

    /// <summary>Redraws what the pane says without taking the filter box out of the tree.</summary>
    public void Update(bool active)
    {
        _active = active;
        if (_control is null) return;
        _control.BorderBrush = active ? MainWindow.Accent : MainWindow.Line;
        _control.BorderThickness = new Thickness(active ? 2 : 1);
        AutomationProperties.SetName(_control, $"Other pane, {Folder}, {Rows.Count} items{(active ? ", the side the keys act on" : "")}");
        _titleText.Text = Folder;
        var picked = Picked.Count > 1 ? $" · {Picked.Count} picked" : "";
        // Folders whose size the scan has not measured are not zero bytes, so say nothing
        // about the total rather than a total that reads as empty.
        var totalLine = KnownBytes > 0 ? $" · {Units.Human(KnownBytes)}" : "";
        var filterLine = _filter.Trim().Length > 0 ? $" · {_matched:N0} of {_total:N0} match" : "";
        _countsText.Text = $"{Rows.Count:N0} items{totalLine}{filterLine}{picked}";

        _rowsPanel.Children.Clear();
        _rowsPanel.Children.Add(Header());
        if (Rows.Count == 0)
        {
            var note = _filter.Trim().Length > 0
                ? $"Nothing here has \"{_filter.Trim()}\" in its name."
                : "This folder is empty.";
            _rowsPanel.Children.Add(new Border
            {
                Padding = new Thickness(14, 12),
                Child = new TextBlock { Text = note, FontSize = 12.5, Foreground = MainWindow.Dim, TextWrapping = TextWrapping.Wrap },
            });
        }
        double total = Math.Max(1, KnownBytes);
        foreach (var c in Rows) _rowsPanel.Children.Add(RowFor(c, total));
    }

    private Control Header()
    {
        var cells = new (string Label, SortKey? Key)[] { ("Name", SortKey.Name), ("Size", SortKey.Size), ("Of folder", null), ("Items", SortKey.Items), ("Modified", SortKey.Modified) };
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,110,90,80,150"), Margin = new Thickness(12, 0) };
        for (int i = 0; i < cells.Length; i++)
        {
            var (label, key) = cells[i];
            bool on = key is { } k && k == _key;
            var tb = new TextBlock
            {
                Text = on ? label + (_asc ? " ▲" : " ▼") : label,
                FontSize = 11,
                Foreground = on ? MainWindow.Accent : MainWindow.Dim2,
                FontWeight = on ? FontWeight.Bold : FontWeight.SemiBold,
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
                AutomationProperties.SetName(button, $"Sort the other pane by {label.ToLowerInvariant()}");
                button.PointerPressed += (_, e) => { SortBy(sortKey); e.Handled = true; };
                cell = button;
            }
            Grid.SetColumn(cell, i);
            g.Children.Add(cell);
        }
        return new Border
        {
            Height = 30,
            Background = MainWindow.RowHead,
            BorderBrush = MainWindow.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = g,
        };
    }

    /// <summary>A folder row here takes rows dragged from the other pane and moves them in.</summary>
    private void AcceptDrop(Control row, string folder) => MainWindow.AllowDropOn(row, folder, DropInto);

    private Control RowFor(Node c, double total)
    {
        bool selected = Picked.Contains(c.Path);
        var size = c.BytesKnown ? Units.Human(c.Bytes) : "—";
        var share = c.BytesKnown ? c.Bytes / total * 100 : 0;
        var items = c.IsFile ? "—" : c.ItemCount.ToString("N0");
        var when = c.Modified?.LocalDateTime.ToString("yyyy-MM-dd HH:mm") ?? "—";
        var row = MainWindow.Row(new[] { c.Name, size, c.BytesKnown ? share.ToString("0.0") + "%" : "—", items, when }, selected: selected,
            spoken: $"{c.Name}, {size}, {items} {(c.IsFile ? "" : (c.ItemCount == 1 ? "item" : "items"))}, modified {when}{(selected ? ", picked" : "")}");
        if (!c.IsFile) AcceptDrop(row, c.Path);
        row.PointerPressed += (_, e) =>
        {
            Activated();
            if (e.ClickCount >= 2)
            {
                if (!c.IsFile) { GoTo(c.Path); return; }
                var problem = OpenFile(c.Path);
                Say(problem.Length == 0 ? "Opened " + c.Name : problem);
                return;
            }
            int at = Rows.IndexOf(c);
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                // Shift picks everything from the row the cursor was on to this one, the same
                // way the list does: a person moving a folder's worth of files needs a range,
                // not thirty Ctrl clicks.
                PickRangeTo(at);
            }
            else if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                if (!Picked.Remove(c.Path)) Picked.Add(c.Path);
                Cursor = at;
            }
            else
            {
                Picked.Clear();
                Picked.Add(c.Path);
                Cursor = at;
            }
            Changed();
            if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed) BeginDrag(PickedPaths());
        };
        return row;
    }
}
