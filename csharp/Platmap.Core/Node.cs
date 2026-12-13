namespace Platmap.Core;

/// <summary>One entry in the scanned tree: a folder, or a file worth showing.</summary>
public sealed class Node
{
    public required string Name { get; init; }
    public required string Path { get; set; }

    /// <summary>Bytes under this node. For a folder: every file inside it, at any depth.</summary>
    public long Bytes { get; set; }

    /// <summary>False when nothing has measured this node yet, so a size of 0 would be a lie.</summary>
    public bool BytesKnown { get; set; } = true;

    /// <summary>True when the folder exists but could not be read. Never silently zero.</summary>
    public bool Denied { get; set; }

    /// <summary>True for a file leaf.</summary>
    public bool IsFile { get; init; }

    /// <summary>Direct children that exist, whether or not they are all listed.</summary>
    public int ItemCount { get; set; }

    public DateTimeOffset? Modified { get; set; }

    public List<Node> Children { get; } = new();

    /// <summary>Largest child first. Ties broken by name so two runs agree.</summary>
    public void SortBySizeDescending()
    {
        Children.Sort((a, b) =>
        {
            int bySize = b.Bytes.CompareTo(a.Bytes);
            return bySize != 0 ? bySize : string.CompareOrdinal(a.Name, b.Name);
        });
    }

    public override string ToString() => $"{Name} ({Bytes} bytes, {Children.Count} children)";
}
