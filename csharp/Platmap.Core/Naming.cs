namespace Platmap.Core;

public enum NameProblem
{
    None,
    Empty,
    TooLong,
    Separator,
    BadCharacter,
    Reserved,
    TrailingDotOrSpace,
    DotName,
}

/// <summary>
/// What a file name may be. The rules are Windows' rules on every platform on purpose:
/// a name that only breaks on his machine is worse than one refused everywhere, and the
/// sentence says which rule it broke instead of "invalid name".
/// </summary>
public static class Naming
{
    public const int MaxLength = 255;

    private static readonly char[] Forbidden = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };

    private static readonly string[] DeviceNames =
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public static NameProblem Check(string? name, out string sentence)
    {
        sentence = "";
        if (string.IsNullOrEmpty(name))
        {
            sentence = "A name cannot be empty.";
            return NameProblem.Empty;
        }
        if (name == "." || name == "..")
        {
            sentence = "A file cannot be called " + name + ".";
            return NameProblem.DotName;
        }
        if (name.Length > MaxLength)
        {
            sentence = "That name is too long: " + MaxLength + " characters at most, and this one is " + name.Length + ".";
            return NameProblem.TooLong;
        }
        foreach (var c in name)
        {
            if (c == '/' || c == '\\')
            {
                sentence = "A name cannot contain / or \\, because those separate folders.";
                return NameProblem.Separator;
            }
            if (Array.IndexOf(Forbidden, c) >= 0)
            {
                sentence = "A name cannot contain any of < > : \" | ? *";
                return NameProblem.BadCharacter;
            }
            if (char.IsControl(c))
            {
                sentence = "A name cannot contain a control character.";
                return NameProblem.BadCharacter;
            }
        }
        if (name.EndsWith('.') || name.EndsWith(' '))
        {
            sentence = "A name cannot end with a dot or a space. Windows drops it, so the name would not be the one you typed.";
            return NameProblem.TrailingDotOrSpace;
        }
        var stem = name.Split('.')[0].TrimEnd(' ');
        if (Array.IndexOf(DeviceNames, stem.ToUpperInvariant()) >= 0)
        {
            sentence = "Windows keeps the name " + stem.ToUpperInvariant() + " for a device. Pick another name.";
            return NameProblem.Reserved;
        }
        return NameProblem.None;
    }
}
