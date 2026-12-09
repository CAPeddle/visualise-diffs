//! C++/CLI normaliser (D-12).
//!
//! tree-sitter-cpp has no C++/CLI productions: `public ref class Foo` loses the whole type. For a
//! file the request marks `clr`, this pass rewrites the C++/CLI-only tokens in a copy so the C++
//! grammar sees plain C++, and records what it rewrote so the extractor can say which types were
//! managed. Like macro blanking, every rewrite is in place and length-preserving, so a byte offset
//! or line number found in the copy is also true in the original. The copy is only ever parsed:
//! every name, key and signature is cut from the original text, which is what keeps the `^` of
//! `gcroot<System::Object^> payload`.
//!
//! The pass is one linear scan. It skips preprocessor lines (the shared rule of `blank`), comments
//! and string or character literals, so a keyword in a comment neither changes the copy nor records
//! a marker.

use crate::blank::{is_id, is_preprocessor_line};

/// The result of [`normalise`].
#[derive(Debug, Default)]
pub struct Normalised {
    /// The rewritten copy, exactly as long as the input.
    pub bytes: Vec<u8>,
    /// `(offset of the class, struct or enum keyword, marker)`, marker one of `ref`, `value`,
    /// `interface` or `enum`. The offset is where the type's specifier starts in the parse.
    pub markers: Vec<(usize, &'static str)>,
    /// `(offset of the property or event keyword, member kind)`, kind `property` or `event`.
    pub member_markers: Vec<(usize, &'static str)>,
    /// Constructs the scanner cannot model: each `generic<`, each `delegate` and each `!Name(`
    /// finalizer. The caller adds this to the file's error nodes.
    pub unmodelled: usize,
}

/// Identifier bytes, plus every byte of a multi-byte UTF-8 sequence so a non-ASCII identifier is one
/// word and never exposes an ASCII keyword inside it.
fn is_word_byte(c: u8) -> bool {
    is_id(c) || c >= 0x80
}

fn is_space(c: u8) -> bool {
    matches!(c, b' ' | b'\t' | b'\r' | b'\n')
}

fn skip_spaces(src: &[u8], mut pos: usize) -> usize {
    while pos < src.len() && is_space(src[pos]) {
        pos += 1;
    }
    pos
}

/// The word that starts at `pos` as `(start, end)`, if one does.
fn word_at(src: &[u8], pos: usize) -> Option<(usize, usize)> {
    if pos >= src.len() || !is_word_byte(src[pos]) {
        return None;
    }
    let mut end = pos;
    while end < src.len() && is_word_byte(src[end]) {
        end += 1;
    }
    Some((pos, end))
}

/// The first word after `pos`, skipping white space (line breaks included).
fn next_word(src: &[u8], pos: usize) -> Option<(usize, usize)> {
    word_at(src, skip_spaces(src, pos))
}

fn fill(out: &mut [u8], start: usize, end: usize, with: u8) {
    for b in &mut out[start..end] {
        *b = with;
    }
}

/// The last significant token the scan passed.
#[derive(Clone, Copy)]
enum Last {
    None,
    Word(usize, usize),
    Punct(u8),
}

struct Scan {
    in_block_comment: bool,
    last: Last,
    /// The next token may start a member declaration: after `{`, `}`, `;`, `]` or an access-label
    /// `:`, and across the modifiers that may precede `property` or `event`.
    decl_start: bool,
}

/// Words that may sit between a declaration start and `property` or `event`.
const MEMBER_MODIFIERS: [&[u8]; 6] = [b"static", b"virtual", b"abstract", b"override", b"sealed", b"new"];

/// Rewrites the C++/CLI-only tokens of `src` in a copy. See the module documentation.
pub fn normalise(src: &[u8]) -> Normalised {
    let mut n = Normalised { bytes: src.to_vec(), ..Normalised::default() };
    let mut scan = Scan { in_block_comment: false, last: Last::None, decl_start: false };
    let mut line_start = 0;
    while line_start < src.len() {
        let line_end = src[line_start..]
            .iter()
            .position(|&b| b == b'\n')
            .map_or(src.len(), |p| line_start + p);
        if scan.in_block_comment || !is_preprocessor_line(src, line_start, line_end) {
            scan_line(src, line_start, line_end, &mut scan, &mut n);
        }
        line_start = line_end + 1;
    }
    debug_assert_eq!(n.bytes.len(), src.len(), "the normaliser must preserve the length");
    n
}

fn scan_line(src: &[u8], line_start: usize, line_end: usize, scan: &mut Scan, n: &mut Normalised) {
    let mut i = line_start;
    while i < line_end {
        let c = src[i];
        if scan.in_block_comment {
            if c == b'*' && i + 1 < line_end && src[i + 1] == b'/' {
                scan.in_block_comment = false;
                i += 2;
            } else {
                i += 1;
            }
            continue;
        }
        match c {
            b' ' | b'\t' | b'\r' => i += 1,
            b'/' if i + 1 < line_end && src[i + 1] == b'/' => return,
            b'/' if i + 1 < line_end && src[i + 1] == b'*' => {
                scan.in_block_comment = true;
                i += 2;
            }
            b'"' | b'\'' => {
                i += 1;
                while i < line_end && src[i] != c {
                    i += if src[i] == b'\\' { 2 } else { 1 };
                }
                i += 1;
                scan.last = Last::Punct(c);
                scan.decl_start = false;
            }
            b'^' | b'%' => {
                n.bytes[i] = if c == b'^' { b'*' } else { b'&' };
                i += 1;
                scan.last = Last::Punct(n.bytes[i - 1]);
                scan.decl_start = false;
            }
            b':' => {
                if i + 1 < line_end && src[i + 1] == b':' {
                    i += 2;
                    scan.decl_start = false;
                } else {
                    i += 1;
                    scan.decl_start = true;
                }
                scan.last = Last::Punct(b':');
            }
            b'!' => {
                // A finalizer `!Name(` at the start of a member declaration.
                if scan.decl_start {
                    if let Some((_, end)) = word_at(src, i + 1) {
                        if src.get(skip_spaces(src, end)) == Some(&b'(') {
                            n.unmodelled += 1;
                        }
                    }
                }
                i += 1;
                scan.last = Last::Punct(c);
                scan.decl_start = false;
            }
            _ if is_word_byte(c) => {
                let (start, end) = word_at(src, i).expect("a word starts here");
                word(src, start, end, scan, n);
                i = end;
            }
            _ => {
                i += 1;
                scan.last = Last::Punct(c);
                scan.decl_start = matches!(c, b'{' | b'}' | b';' | b']');
            }
        }
    }
}

/// Blanks the `public`, `private` or `internal` that sits right before the keyword just found.
fn blank_preceding_access(src: &[u8], out: &mut [u8], last: Last) {
    if let Last::Word(s, e) = last {
        if matches!(&src[s..e], b"public" | b"private" | b"internal") {
            fill(out, s, e, b' ');
        }
    }
}

fn is_class_or_struct(src: &[u8], word: Option<(usize, usize)>) -> bool {
    word.is_some_and(|(s, e)| matches!(&src[s..e], b"class" | b"struct"))
}

fn word(src: &[u8], start: usize, end: usize, scan: &mut Scan, n: &mut Normalised) {
    let text = &src[start..end];
    let mut keeps_decl_start = false;
    match text {
        b"ref" | b"value" | b"interface" => {
            let keyword = next_word(src, end);
            if is_class_or_struct(src, keyword) {
                let marker = match text {
                    b"ref" => "ref",
                    b"value" => "value",
                    _ => "interface",
                };
                blank_preceding_access(src, &mut n.bytes, scan.last);
                fill(&mut n.bytes, start, end, b' ');
                n.markers.push((keyword.map_or(end, |(s, _)| s), marker));
            }
        }
        b"enum" => {
            if is_class_or_struct(src, next_word(src, end)) {
                blank_preceding_access(src, &mut n.bytes, scan.last);
                n.markers.push((start, "enum"));
            }
        }
        b"sealed" | b"abstract" => {
            let after_name = matches!(scan.last, Last::Word(..) | Last::Punct(b'>'));
            if after_name && ends_class_head(src, end) {
                fill(&mut n.bytes, start, end, b' ');
            }
            keeps_decl_start = scan.decl_start && MEMBER_MODIFIERS.contains(&text);
        }
        b"property" | b"event" => {
            let next = src.get(skip_spaces(src, end)).copied();
            if scan.decl_start && next.is_some_and(|b| is_word_byte(b) || b == b':') {
                fill(&mut n.bytes, start, end, b' ');
                n.member_markers.push((start, if text == b"property" { "property" } else { "event" }));
            }
        }
        b"generic" => {
            if src.get(skip_spaces(src, end)) == Some(&b'<') {
                n.unmodelled += 1;
            }
        }
        b"delegate" => n.unmodelled += 1,
        _ => keeps_decl_start = scan.decl_start && MEMBER_MODIFIERS.contains(&text),
    }
    scan.last = Last::Word(start, end);
    scan.decl_start = keeps_decl_start;
}

/// True when, after any further `sealed` or `abstract` words, the next byte opens a class body or a
/// base list (`{`, or a `:` that is not `::`): the words are class-head modifiers, not part of a
/// declaration with no body.
fn ends_class_head(src: &[u8], mut pos: usize) -> bool {
    loop {
        pos = skip_spaces(src, pos);
        match word_at(src, pos) {
            Some((s, e)) if matches!(&src[s..e], b"sealed" | b"abstract") => pos = e,
            Some(_) => return false,
            None => break,
        }
    }
    match src.get(pos) {
        Some(b'{') => true,
        Some(b':') => src.get(pos + 1) != Some(&b':'),
        _ => false,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn run(text: &str) -> (String, Normalised) {
        let n = normalise(text.as_bytes());
        assert_eq!(n.bytes.len(), text.len(), "the normaliser must preserve the length");
        (String::from_utf8(n.bytes.clone()).expect("valid UTF-8 stays valid"), n)
    }

    #[test]
    fn a_ref_class_loses_its_ref_and_its_access_word_and_leaves_a_marker_at_the_class_keyword() {
        let text = "public ref class A {};";
        let (out, n) = run(text);
        assert_eq!(out, format!("{} class A {{}};", " ".repeat("public ref".len())));
        let class_at = text.find("class").unwrap();
        assert_eq!(n.markers, [(class_at, "ref")]);
        assert_eq!(&out.as_bytes()[class_at..class_at + 5], b"class");
        assert!(n.member_markers.is_empty());
        assert_eq!(n.unmodelled, 0);
    }

    #[test]
    fn handle_and_tracking_reference_symbols_become_pointer_and_reference() {
        let (out, _) = run("gcroot<System::Object^> payload; void f(String^% s);");
        assert_eq!(out, "gcroot<System::Object*> payload; void f(String*& s);");
    }

    #[test]
    fn a_keyword_inside_an_identifier_or_on_a_preprocessor_line_is_untouched() {
        let text = "#define ref class X\n  # define value struct\nint refCount; int valueref; int my_ref;\n";
        let (out, n) = run(text);
        assert_eq!(out, text);
        assert!(n.markers.is_empty());
    }

    #[test]
    fn a_keyword_in_a_comment_or_a_string_is_untouched() {
        let text = "// ref class A\n/* value class B\n interface class C ^ */ int a;\nconst char* s = \"ref class ^\";\n";
        let (out, n) = run(text);
        assert_eq!(out, text);
        assert!(n.markers.is_empty());
    }

    #[test]
    fn value_interface_and_struct_forms_leave_their_markers() {
        let text = "value class V {}; value struct S {}; ref struct R {}; interface class I {}; interface struct J {};";
        let (out, n) = run(text);
        let markers: Vec<&str> = n.markers.iter().map(|m| m.1).collect();
        assert_eq!(markers, ["value", "value", "ref", "interface", "interface"]);
        for (offset, _) in &n.markers {
            let keyword = &out[*offset..*offset + 5];
            assert!(keyword == "class" || keyword == "struc", "{keyword}");
        }
        assert!(!out.contains("ref ") && !out.contains("value ") && !out.contains("interface "));
    }

    #[test]
    fn a_ref_class_split_over_two_lines_is_still_found() {
        let (out, n) = run("public ref\nclass A {};");
        assert_eq!(n.markers.len(), 1);
        assert!(out.ends_with("class A {};"));
    }

    #[test]
    fn enum_class_and_enum_struct_leave_a_marker_and_stay_in_the_text() {
        let text = "enum class A { X }; enum struct B { Y }; enum C { Z }; public enum class D { W };";
        let (out, n) = run(text);
        let at: Vec<usize> = n.markers.iter().map(|m| m.0).collect();
        assert_eq!(n.markers.iter().map(|m| m.1).collect::<Vec<_>>(), ["enum", "enum", "enum"]);
        assert_eq!(at[0], 0);
        assert_eq!(at[1], text.find("enum struct").unwrap());
        assert_eq!(at[2], text.find("enum class D").unwrap());
        assert!(out.contains("enum class A") && out.contains("enum struct B") && out.contains("enum C"));
        assert!(out.contains("       enum class D"), "the public before a managed enum is blanked: {out}");
    }

    #[test]
    fn sealed_and_abstract_are_blanked_only_in_a_class_head() {
        let (out, _) = run("ref class A sealed : public B {}; ref class C abstract sealed {};");
        assert!(!out.contains("sealed") && !out.contains("abstract"), "{out}");
        let kept = "virtual void F() abstract; int sealed; ";
        assert_eq!(run(kept).0, kept);
    }

    #[test]
    fn property_and_event_at_a_member_start_are_blanked_and_recorded() {
        let text = "ref class W { public: property int Count; static event System::EventHandler^ Changed; };";
        let (out, n) = run(text);
        assert_eq!(
            n.member_markers,
            [(text.find("property").unwrap(), "property"), (text.find("event").unwrap(), "event")]
        );
        assert!(!out.contains("property") && !out.contains("event"), "{out}");
        assert!(out.contains(&format!("static {} System::EventHandler* Changed;", " ".repeat("event".len()))), "{out}");
    }

    #[test]
    fn property_and_event_used_as_ordinary_words_are_untouched() {
        for text in ["int property; ", "void f() { event = 1; property->x = 2; }", "a::property b; x event;"] {
            let (out, n) = run(text);
            assert_eq!(out, text);
            assert!(n.member_markers.is_empty(), "{text}");
        }
    }

    #[test]
    fn generic_delegate_and_finalizer_are_counted_once_each() {
        let (out, n) = run("generic<typename T> ref class G {};");
        assert_eq!(n.unmodelled, 1);
        assert!(out.contains("generic<typename T>"), "not rewritten");
        assert_eq!(run("delegate void D(int);").1.unmodelled, 1);
        assert_eq!(run("ref class W { ~W(); !W(); };").1.unmodelled, 1);
        assert_eq!(run("ref class W { int f() { return !flag(); } };").1.unmodelled, 0);
        assert_eq!(run("int a = b ? !c(1) : 2; generic_x g;").1.unmodelled, 0);
    }

    #[test]
    fn multi_byte_text_is_untouched_and_never_hides_or_exposes_a_keyword() {
        let text = "// caf\u{e9}\nclass \u{e9}ref { }; ref\u{e9} class X {}; \u{4e2d} ref class Y {};";
        let (out, n) = run(text);
        assert_eq!(n.markers.len(), 1, "only the plain `ref class Y`");
        assert!(out.contains("class \u{e9}ref") && out.contains("ref\u{e9} class X"));
    }

    #[test]
    fn for_any_input_the_length_is_kept_and_only_ascii_bytes_change() {
        let mut state: u64 = 0x9E37_79B9_7F4A_7C15;
        let mut next = move || {
            state ^= state << 13;
            state ^= state >> 7;
            state ^= state << 17;
            state
        };
        let fragments: [&[u8]; 24] = [
            b"public ", b"ref ", b"value ", b"interface ", b"class ", b"struct ", b"enum ", b"sealed ", b"abstract ",
            b"property ", b"event ", b"generic<", b"delegate ", b"!W(", b"^", b"%", b"{", b"}", b";", b":", b"\n",
            b"#", b"/*", b"\xC3\xA9\xFF\x00 ",
        ];
        for _ in 0..500 {
            let mut input = Vec::new();
            for _ in 0..(next() % 60) {
                input.extend_from_slice(fragments[(next() % fragments.len() as u64) as usize]);
            }
            let n = normalise(&input);
            assert_eq!(n.bytes.len(), input.len());
            for (i, (a, b)) in input.iter().zip(&n.bytes).enumerate() {
                if a != b {
                    assert!(a.is_ascii() && (b.is_ascii_punctuation() || *b == b' '), "byte {i}: {a:#x} -> {b:#x}");
                }
            }
            for (offset, _) in n.markers.iter().chain(&n.member_markers) {
                assert!(*offset < input.len());
            }
        }
    }
}
