namespace Vdiff.Core.Git;

/// <summary>
/// The per-component rules for a tree entry's path (D-07, T-03-14). A fetched commit is not checked by
/// fsck, so its author chooses every name the export would create. Two verdicts: a path no file system
/// can safely hold (<see cref="ExportReasons.PathUnsafe"/>, the same on every OS, so the Windows and Linux
/// legs agree), and a name only Windows refuses (<see cref="ExportReasons.PathInvalidOnOs"/>, Windows
/// only). The check reads the path text alone: no disk, never throws for a bad path, never echoes it.
/// </summary>
public static class PathRules
{
    static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    const string WindowsForbiddenCharacters = "<>:\"|?*\\";

    /// <summary>Returns the skip reason for <paramref name="path"/>, or null when it may be written.</summary>
    public static string? Check(string path, bool isWindows)
    {
        if (path.Length == 0 || path[0] == '/')
        {
            return ExportReasons.PathUnsafe;
        }

        var components = path.Split('/');
        foreach (var component in components)
        {
            if (component.Length == 0 || component == "." || component == ".." || IsGitAlias(component))
            {
                return ExportReasons.PathUnsafe;
            }
        }

        if (!isWindows)
        {
            return null;
        }

        foreach (var component in components)
        {
            if (IsInvalidOnWindows(component))
            {
                return ExportReasons.PathInvalidOnOs;
            }
        }

        return null;
    }

    /// <summary>
    /// A component names the repository's own directory when, after removing the code points HFS+ ignores,
    /// cutting at a stream suffix and trimming trailing dots and spaces (which Windows drops), it is
    /// <c>.git</c> or its NTFS short name <c>git~1</c>, in any letter case.
    /// </summary>
    static bool IsGitAlias(string component)
    {
        var text = new string(component.Where(c => !IsHfsIgnorable(c)).ToArray());

        var colon = text.IndexOf(':');
        if (colon >= 0)
        {
            text = text[..colon];
        }

        text = text.TrimEnd('.', ' ');
        return string.Equals(text, ".git", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "git~1", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsHfsIgnorable(char c) =>
        c is (>= '‌' and <= '‏') or (>= '‪' and <= '‮') or (>= '⁪' and <= '⁯') or '﻿';

    static bool IsInvalidOnWindows(string component)
    {
        foreach (var c in component)
        {
            if (c < ' ' || WindowsForbiddenCharacters.Contains(c))
            {
                return true;
            }
        }

        if (component[^1] is '.' or ' ')
        {
            return true;
        }

        var dot = component.IndexOf('.');
        var stem = (dot < 0 ? component : component[..dot]).TrimEnd(' ');
        return ReservedDeviceNames.Contains(stem);
    }
}
