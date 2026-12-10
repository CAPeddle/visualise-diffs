using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Vdiff.Core.Extraction;
using Vdiff.Core.Extraction.CSharp;

namespace Vdiff.Tests.Extraction.CSharp;

/// <summary>
/// C# spans are UTF-8 byte offsets of the original file with 1-based lines, the convention the C++ sidecar uses
/// (research Pitfall 4). The sources are inline: committed fixtures forbid CR and a byte-order mark.
/// </summary>
[Trait("Category", "Extractors")]
public class CSharpSpanTests
{
    static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];

    static byte[] Bytes(string text) => new UTF8Encoding(false).GetBytes(text);

    static byte[] Concat(params byte[][] parts) => [.. parts.SelectMany(p => p)];

    static IReadOnlyList<ExtractedType> Walk(byte[] raw)
    {
        var offsets = Utf8Offsets.Build(raw);
        var tree = CSharpSyntaxTree.ParseText(SourceText.From(offsets.Text), path: "a.cs");
        return CSharpSyntaxModel.Walk(tree, "a.cs", offsets);
    }

    static (int StartByte, int StartLine) ClassStart(byte[] raw)
    {
        var type = Assert.Single(Walk(raw));
        return (type.Span.StartByte, type.Span.StartLine);
    }

    [Fact]
    public void A_class_at_the_start_of_the_file_starts_at_byte_0_on_line_1()
    {
        Assert.Equal((0, 1), ClassStart(Bytes("class A {}")));
    }

    [Fact]
    public void A_byte_order_mark_is_counted_in_the_offsets()
    {
        // The sidecar's own span test starts at byte 3 after a BOM; the two languages agree.
        Assert.Equal((3, 1), ClassStart(Concat(Bom, Bytes("class A {}"))));
    }

    [Fact]
    public void Multi_byte_characters_in_a_comment_shift_the_start_by_their_byte_length()
    {
        // Two slashes, a space, a two-byte letter, a three-byte sign and the line feed: nine bytes.
        Assert.Equal((9, 2), ClassStart(Bytes("// é€\nclass A {}")));
    }

    [Fact]
    public void A_character_outside_the_basic_plane_counts_four_bytes_and_two_utf16_units()
    {
        // "// " is 3 bytes, the emoji 4, the line feed 1.
        Assert.Equal((8, 2), ClassStart(Bytes("// \U0001F600\nclass A {}")));
    }

    [Fact]
    public void Crlf_line_ends_count_both_bytes_and_one_line_each()
    {
        // "// one" is 6 bytes plus CR LF, so the second comment starts at 8 and the class at 8 + 8.
        Assert.Equal((16, 3), ClassStart(Bytes("// one\r\n// two\r\nclass A {}")));
    }

    [Fact]
    public void An_invalid_byte_counts_as_one_byte_and_shifts_later_offsets_by_exactly_one()
    {
        var clean = ClassStart(Bytes("// \nclass A {}"));
        var withInvalid = ClassStart(Concat(Bytes("// "), [0xFF], Bytes("\nclass A {}")));
        Assert.Equal((clean.StartByte + 1, clean.StartLine), withInvalid);
    }

    [Fact]
    public void A_truncated_multi_byte_sequence_does_not_drift_later_offsets()
    {
        // 0xE2 0x82 starts a three-byte sign and stops; the replacement is one character for two bytes.
        var raw = Concat(Bytes("// "), [0xE2, 0x82], Bytes("x\nclass A {}"));
        Assert.Equal((3 + 2 + 1 + 1, 2), ClassStart(raw));
    }

    [Fact]
    public void Offsets_at_the_end_of_the_text_are_the_length_of_the_file()
    {
        var raw = Concat(Bom, Bytes("// é\nclass A {}"));
        var type = Assert.Single(Walk(raw));
        Assert.Equal(raw.Length, type.Span.EndByte);
    }

    [Fact]
    public void A_cr_before_a_line_feed_belongs_to_the_line_it_ends()
    {
        var raw = Bytes("class A\r\n{\r\n    public int Size;\r\n}");
        var type = Assert.Single(Walk(raw));
        Assert.Equal((1, 4), (type.Span.StartLine, type.Span.EndLine));
        var field = Assert.Single(type.Members);
        Assert.Equal((3, 3), (field.Span.StartLine, field.Span.EndLine));
    }

    [Fact]
    public void Every_type_and_member_span_slices_the_raw_bytes_to_the_declaration()
    {
        // A byte-order mark, CRLF line ends, multi-byte text in comments and identifiers, an emoji, an invalid
        // byte before most declarations and attributes before some of them.
        var text = string.Join(
            "\r\n",
            "// é and then the invalid byte follows:",
            "namespace Synthetic.Spans;",
            "",
            "/// <summary>\U0001F600</summary>",
            "[System.Obsolete]",
            "public class Café : Base",
            "{",
            "    // €",
            "    [System.Obsolete] public int Count { get; set; }",
            "    protected string Name = \"é\", Other = \"\";",
            "    public Café(int x) { }",
            "    public bool Submit(Order order)",
            "    {",
            "        return true;",
            "    }",
            "",
            "    public struct Inner",
            "    {",
            "        public void Reset() { }",
            "    }",
            "}",
            "",
            "interface IShape { double Area(); }",
            "enum Color { Red, Green }");

        // One invalid byte at the end of the first comment, before the line end.
        var firstLineEnd = text.IndexOf("\r\n", StringComparison.Ordinal);
        var raw = Concat(Bom, Bytes(text[..firstLineEnd]), [0xFF], Bytes(text[firstLineEnd..]));

        var types = Walk(raw);
        var expectedStarts = new Dictionary<string, string>
        {
            ["class Synthetic.Spans.Café"] = "[System.Obsolete]",
            ["struct Synthetic.Spans.Café.Inner"] = "public struct",
            ["interface Synthetic.Spans.IShape"] = "interface IShape",
            ["enum Synthetic.Spans.Color"] = "enum Color",
        };
        var expectedMemberStarts = new Dictionary<string, string>
        {
            ["Count"] = "[System.Obsolete] public int Count",
            ["Name"] = "protected string Name",
            ["Other"] = "protected string Name",
            ["Café(int x)"] = "public Café(int x)",
            ["Submit(Order order)"] = "public bool Submit",
            ["Reset()"] = "public void Reset",
            ["Area()"] = "double Area",
            ["Red"] = "Red",
            ["Green"] = "Green",
        };

        Assert.Equal(expectedStarts.Count, types.Count);
        foreach (var type in types)
        {
            var id = type.Kind + " " + type.Scope + "." + type.Name;
            Assert.StartsWith(expectedStarts[id], Slice(raw, type.Span), StringComparison.Ordinal);
            foreach (var member in type.Members)
            {
                Assert.StartsWith(expectedMemberStarts[member.Key], Slice(raw, member.Span), StringComparison.Ordinal);
                Assert.InRange(member.Span.StartLine, type.Span.StartLine, type.Span.EndLine);
            }
        }

        Assert.Equal(9, types.Sum(t => t.Members.Count));
        var outer = types.Single(t => t.Kind == "class");
        Assert.EndsWith("}", Slice(raw, outer.Span), StringComparison.Ordinal);
    }

    static string Slice(byte[] raw, Vdiff.Core.Model.SourceSpan span) =>
        new UTF8Encoding(false).GetString(raw, span.StartByte, span.EndByte - span.StartByte);
}
