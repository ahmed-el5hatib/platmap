using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using System.Diagnostics;
using Platmap.Core;

namespace Platmap.Desktop;

public sealed class MainWindow : Window
{
    private static readonly string[] Palette =
        { "#4b87bd", "#3f9c7c", "#7f66b5", "#52667d", "#ad8440", "#8f6a9c", "#4f7f96", "#7a8f5a", "#a05f5f", "#3f8fa8" };

    private static readonly IBrush Bg = Solid("#eef1f5");
    private static readonly IBrush Panel = Solid("#ffffff");
    private static readonly IBrush Line = Solid("#e0e5ec");
    private static readonly IBrush TextBrush = Solid("#131a23");
    private static readonly IBrush Dim = Solid("#5a6a7c");
    private static readonly IBrush Dim2 = Solid("#8794a3");
    private static readonly IBrush Accent = Solid("#2f6fd0");
    private static readonly IBrush Green = Solid("#1c8f61");
    private static readonly IBrush Red = Solid("#c8382f");
    private static readonly IBrush MapBg = Solid("#f3f6f9");

    private readonly string _root;
    private ScanResult? _scan;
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
            : (OperatingSystem.IsWindows() ? (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:") + "\\" : "/");
        if (OperatingSystem.IsWindows() && _root.Length == 2 && _root[1] == ':') _root += "\\";
        Title = "Platmap";
        Width = 1440;
        Height = 900;
        Background = Bg;
        Content = BuildShell();
        Opened += (_, _) => StartScan();
    }

    private static IBrush Solid(string hex) => new SolidColorBrush(Color.Parse(hex));

    private Control BuildShell()
    {
        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("232,*") };
        root.Children.Add(BuildSidebar());
        var main = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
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
        _content.Margin = new Thickness(16);
        Grid.SetRow(_content, 2);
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
        stack.Children.Add(Nav("Storage map", () => ShowMap()));
        stack.Children.Add(Nav("Folder view", () => ShowFolder()));
        stack.Children.Add(Nav("Duplicates", () => ShowDuplicates()));
        stack.Children.Add(Nav("Cleanup", () => ShowCleanup()));
        stack.Children.Add(new TextBlock { Text = "READ-ONLY", FontSize = 10, Foreground = Dim2, Margin = new Thickness(6, 20, 0, 6) });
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

    private void StartScan()
    {
        var sw = Stopwatch.StartNew();
        Task.Run(() =>
        {
            var scan = Walker.Scan(_root, new ScanOptions { CollectFiles = true });
            Dispatcher.UIThread.Post(() =>
            {
                _scan = scan;
                _node = scan.Root;
                _stats.Text = $"{Units.Human(scan.Root.Bytes)} read\n{scan.FileCount:N0} files\n{scan.Seconds:0.00} s · {scan.FilesPerSecond:N0} files/s" +
                              (scan.Denied.Count > 0 ? $"\n{scan.Denied.Count} folders unreadable" : "\nNo unreadable folders");
                _status.Text = $"Real scan of {_root}: every size here came from reading the disk just now";
                switch (Program.ViewArg)
                {
                    case "folder": ShowFolder(); break;
                    case "duplicates": ShowDuplicates(); break;
                    case "cleanup": ShowCleanup(); break;
                    default: ShowMap(); break;
                }
            });
        });
    }

    // ---------- map ----------

    private void ShowMap()
    {
        if (_scan is null || _node is null) { Placeholder("Reading the disk…"); return; }
        _headline.Text = "Storage map";
        _meta.Text = $"{_node.Path} · {Units.Human(_node.Bytes)} · {_node.Children.Count} items";

        var canvas = new Canvas { Background = MapBg, ClipToBounds = true };
        var host = new Border { BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = canvas };
        host.SizeChanged += (_, _) => DrawMap(canvas);
        host.AttachedToVisualTree += (_, _) => DrawMap(canvas);
        _content.Children.Clear();
        _content.Children.Add(host);
        Dispatcher.UIThread.Post(() => DrawMap(canvas), DispatcherPriority.Loaded);
    }

    private void DrawMap(Canvas canvas)
    {
        canvas.Children.Clear();
        if (_node is null) return;
        double w = canvas.Bounds.Width, h = canvas.Bounds.Height;
        if (w < 10 || h < 10) return;

        var kids = _node.Children.Where(c => c.Bytes > 0).ToList();
        if (kids.Count == 0) return;
        var tiles = Treemap.Squarify(kids.Select(k => (double)k.Bytes).ToList(), new Platmap.Core.Rect(6, 6, w - 12, h - 12));
        double total = kids.Sum(k => (double)k.Bytes);

        foreach (var tile in tiles)
        {
            var node = kids[tile.Index];
            var color = Palette[Math.Abs(node.Name.GetHashCode()) % Palette.Length];
            var box = new Border
            {
                Background = new SolidColorBrush(Color.Parse(color)),
                BorderBrush = MapBg,
                BorderThickness = new Thickness(2),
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
            Canvas.SetLeft(box, tile.Rect.X);
            Canvas.SetTop(box, tile.Rect.Y);
            box.PointerPressed += (_, e) =>
            {
                if (e.ClickCount >= 2)
                {
                    if (node.Children.Count > 0) { _up.Push(_node!); _node = node; ShowMap(); }
                }
            };
            canvas.Children.Add(box);
        }
    }

    // ---------- folder view ----------

    private void ShowFolder()
    {
        if (_node is null) { Placeholder("Reading the disk…"); return; }
        _headline.Text = "Folder view";
        _meta.Text = $"{_node.Path} · {Units.Human(_node.Bytes)} · {_node.ItemCount} items";

        var rows = new StackPanel { Spacing = 0 };
        rows.Children.Add(Row(new[] { "Name", "Size", "Of folder", "Items", "Modified" }, header: true));
        double total = Math.Max(1, _node.Bytes);
        foreach (var c in _node.Children.OrderByDescending(c => c.Bytes).Take(300))
        {
            var name = c.Name;
            var size = Units.Human(c.Bytes);
            var share = c.Bytes / total * 100;
            var items = c.IsFile ? "—" : c.ItemCount.ToString("N0");
            var when = c.Modified?.LocalDateTime.ToString("yyyy-MM-dd HH:mm") ?? "—";
            var row = Row(new[] { name, size, share.ToString("0.0") + "%", items, when });
            row.PointerPressed += (_, e) =>
            {
                if (e.ClickCount >= 2 && c.Children.Count > 0) { _up.Push(_node!); _node = c; ShowFolder(); }
            };
            rows.Children.Add(row);
        }
        Scroll(rows);
    }

    private Control Row(string[] cells, bool header = false)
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
            Grid.SetColumn(tb, i);
            g.Children.Add(tb);
        }
        return new Border
        {
            Height = header ? 32 : 31,
            Background = header ? Solid("#f7f9fb") : Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = g,
        };
    }

    private void Scroll(Control content)
    {
        _content.Children.Clear();
        _content.Children.Add(new Border
        {
            Background = Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            ClipToBounds = true,
            Child = new ScrollViewer { Content = content },
        });
    }

    // ---------- duplicates ----------

    private async void ShowDuplicates()
    {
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
        _plan = CleanupPlan.FromDuplicates(dupes);
        RenderCleanup(root);
    }

    private void RenderCleanup(string root)
    {
        _content.Children.Clear();
        var stack = new StackPanel { Spacing = 10 };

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
            Content = plan is null || plan.Items.Count == 0 ? "Nothing to move" : $"Move {plan.Items.Count} files to the bin",
            IsEnabled = plan is not null && plan.Items.Count > 0,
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
            var outcomes = await Task.Run(() => bin.Execute(_plan));
            _plan = null;
            _dupes = null;
            RenderCleanup(root);
            _status.Text = $"{outcomes.Count(o => o.Moved)} moved to the bin, {outcomes.Count(o => !o.Moved)} refused. Nothing was deleted.";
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

        var bin = new Bin(root);
        var entries = bin.Entries();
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
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*,Auto"), Margin = new Thickness(14, 0) };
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
                    catch (Exception ex) { return "refused: " + ex.Message; }
                });
                _status.Text = result.StartsWith("refused") ? result : "Restored to " + result;
                RenderCleanup(root);
            };
            Grid.SetColumn(restore, 2);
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
