using System.Text;

namespace Vdiff.Core.Extraction.CSharp;

/// <summary>
/// The text of a source file as Roslyn will see it, with a table from each UTF-16 position of that text to the
/// UTF-8 byte offset of the original file (research Pitfall 4). The table is built from the raw bytes in one pass
/// and never by re-encoding the decoded text: an invalid byte decodes to U+FFFD, which re-encodes to three bytes
/// where the file has one, so a re-encoding would drift every later offset. A UTF-8 byte-order mark is skipped for
/// the text but counted in the offsets, as the C++ sidecar counts it. Lines are 1-based and count LF only; a CR
/// before an LF belongs to the line it ends.
/// </summary>
public sealed class Utf8Offsets
{
    readonly int[] _byteAt;
    readonly int[] _lineStarts;

    Utf8Offsets(string text, int[] byteAt, int[] lineStarts)
    {
        Text = text;
        _byteAt = byteAt;
        _lineStarts = lineStarts;
    }

    /// <summary>The decoded text, without the byte-order mark. Parse this, so a position in the tree is a position in the table.</summary>
    public string Text { get; }

    /// <summary>Decodes <paramref name="raw"/> and builds the table. An invalid sequence becomes one U+FFFD that starts at its first byte.</summary>
    public static Utf8Offsets Build(byte[] raw)
    {
        var start = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF ? 3 : 0;
        var text = new StringBuilder(raw.Length - start);

        // One slot per UTF-16 unit, plus one for the end of the text, which maps to the end of the file.
        var byteAt = new List<int>(raw.Length - start + 1);
        var lineStarts = new List<int> { 0 };
        for (var i = start; i < raw.Length;)
        {
            var status = Rune.DecodeFromUtf8(raw.AsSpan(i), out var rune, out var used);
            if (status != System.Buffers.OperationStatus.Done)
            {
                rune = Rune.ReplacementChar;
                used = Math.Max(used, 1);
            }

            foreach (var unit in rune.ToString())
            {
                byteAt.Add(i);
                text.Append(unit);
                if (unit == '\n')
                {
                    lineStarts.Add(text.Length);
                }
            }

            i += used;
        }

        byteAt.Add(raw.Length);
        return new Utf8Offsets(text.ToString(), [.. byteAt], [.. lineStarts]);
    }

    /// <summary>The byte offset in the original file of the UTF-16 <paramref name="position"/> (0 through the text length).</summary>
    public int ByteOffset(int position) => _byteAt[position];

    /// <summary>The 1-based line of the UTF-16 <paramref name="position"/>.</summary>
    public int Line(int position)
    {
        var index = Array.BinarySearch(_lineStarts, position);
        return (index >= 0 ? index : ~index - 1) + 1;
    }
}
