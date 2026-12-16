# vdiff schemas

Status: frozen on 2026-11-21 after review (plan 02-06).

Plan 03-02 added `vdiff-skip-v1.schema.json`, frozen at creation on 2026-11-27, and one optional
run-meta property, `other_merge_bases` (additive inside v1, the one re-pin of the run-meta file).

Four JSON Schema files define what a `vdiff` run writes. Every extractor, the differ, the
hand-written goldens and the private fixtures are written against them.

| File | Covers | Written as |
|------|--------|-----------|
| `vdiff-model-v1.schema.json` | one side's class model: files read, types, members, edges | `base.model.json`, `head.model.json` |
| `vdiff-diff-v1.schema.json` | the structural difference: summary counts, changed types, members, edges, package pins | `diff.json` |
| `vdiff-run-meta-v1.schema.json` | commit ids, tool versions, vdiff version | `run.meta.json` |
| `vdiff-skip-v1.schema.json` | why a pull request was skipped | `skip.json` |

`summary.mmd` and `report.html` have no schema. Each schema file is self-contained: `TypeRef` is
defined in both the model and the diff file.

The records in `src/Vdiff.Core/Model/` are the same contract in C#. A parity test
(`SchemaParityTests`) keeps the two in step in both directions: every record has a definition,
every definition has a record, property names and their order are equal, and `required` equals
the record's non-nullable properties. A property's position in a record is its position in the
JSON.

## Keyword subset

The validator is NJsonSchema 11.6.2. It enforces most of draft-07 and silently ignores the rest,
so a schema that uses an ignored keyword accepts invalid documents. The files therefore use only:

`$schema`, `title`, `description`, `type`, `properties`, `required`, `additionalProperties`,
`items`, `enum`, `pattern`, `minimum`, `maximum`, `minLength`, `uniqueItems`, `definitions`, `$ref`.

Consequences:

- A fixed value is a single-value `enum`, never the fixed-value keyword (`"enum": ["vdiff-model/v1"]`).
- No conditional keywords and no dependency keywords. A rule that depends on another property
  (for example "present exactly when") is written in a description and enforced by a test
  checker, see Presence rules below.
- Every `$ref` is local (`#/definitions/...`). There is no `$id` and nothing is fetched.
- Objects are closed (`additionalProperties: false`), so a field that is missing from a schema
  fails validation.

`SchemaValidationTests` holds the keyword allow-list and at least one negative document for each
validating keyword; a guard fails when a used keyword has no negative document.

## Evolution policy

Inside v1, adding an enum value or an optional property is allowed, because documents written
before the change still validate. Renaming or removing a property, making an optional property
required, adding a required property, and tightening a pattern or an enum need a v2 schema and a
migration of every extractor, every golden and every private fixture.

## Presence rules

The subset cannot express these, so the descriptions state them and tests enforce them
(`DiffPresence.Problems` for the diff, `ModelPresence.Problems` for the model):

- A member's `*_before` field (access, signature, modifiers) is present exactly when the member
  exists on the base side, and its `*_after` field exactly when it exists on the head side.
- `base_file` is present exactly when a type exists on the base side (removed, modified, renamed),
  and `head_file` exactly when it exists on the head side (added, modified, renamed). This is a
  contract-test rule, not a JSON Schema keyword constraint.
- `renamed_from` and `rename` are present exactly for state `renamed` (present when the type is
  renamed, absent in every other state); a member's `renamed_from_key` is present exactly for
  member state `renamed`, and absent otherwise.
- A package's `old_version` is present exactly for states `updated` and `removed`, and its
  `new_version` exactly for `updated` and `added`.
- `via` is present exactly on association edges, in the model and in the diff.
- A file the parser gave up on is listed in both models' `unmodelled` with a side-coded reason (`base-`,
  `head-` or `both-` plus `parse-timeout` or `parse-error`), the same rule as export skips (the head
  side's reason wins when both sides fail), and contributes no type to either model.
- The summary counts equal the number of listed items in each state.
- Unchanged types and unchanged edges are counted, never listed. Unchanged members are never listed.
  Members have no unchanged count. The member and type state enums keep `unchanged` for symmetry.
- A modified edge's `to_before` and `to_after` rules are under Edge identity below.
- A rename's `score_milli` uses the effective weights: `floor(member_jaccard * shared / total)`,
  or zero for that term when `total` is zero, plus the weights for true `same_file_or_rename_pair`,
  `same_namespace` and `same_bases`. The evidence must satisfy `0 <= shared <= total`, and the
  score must meet or exceed the effective threshold. Defaults are 500, 200, 200 and 100 for
  those four terms, with a threshold of 600.
- Only the base commit's `.visualise-diffs.yml` can override `rename_type.threshold_milli` (an
  integer from 0 to 1000) or `rename_type.weights` (all four named weights, nonnegative integers
  summing to 1000). The override profile is not serialized: the diff carries only the score
  and its existing evidence fields.

### Labels

A model labels how it was extracted in two places, `extraction.languages` per language and `files`
per file, and the first never claims more than the second (R-09). Partial extraction is never
presented as complete.

- A language entry exists for every language that has at least one file in `files`. The `cpp` entry
  is always present; with no file at all it is `syntax-only` with no reason. A `csharp` or `cpp-cli`
  entry appears only when at least one file of that language was considered, so a C++-only change
  has neither.
- The language's `mode` is the weakest mode among its files, ordered `semantic`, then
  `syntax-only`, then `scanner`. Its `fallback_reason` is the ordinally first file reason among the
  files at that mode, and absent when none has one. Its `unresolved_symbols` is the sum over the
  files that report one, and absent when no file does.
- A path can carry one `files` entry per language when an extractor splits a file between
  languages; entries are ordered by path, then language.
- Every reason code (`fallback_reason`, and an `unmodelled` entry's `reason`) matches
  `^[a-z][a-z0-9-]*$`.
- A C# project is `semantic` or `syntax-only` as a whole, decided once from both sides, so base and head
  never disagree and no `to` or association edge appears on one side only. A project that would be
  `semantic` falls back to `syntax-only` on both sides, with a reason, when either side:
  - has no assembly that defines `System.Object` (`core-library-missing`), or
  - has more unresolved declaration-level type references than `csharp.max_unresolved_share` (default
    0.25) allows (`unresolved-over-threshold`). The test is `unresolved > threshold x total`, in decimal
    arithmetic with no division and no rounding, so a share exactly at the threshold stays `semantic`
    (also for 0.1, 0.3 and 0.7), a project with no such reference (total 0) stays `semantic`, a threshold of
    0 falls back on any unresolved reference and a threshold of 1 never falls back. The references are those
    of the files the model lists for the project: base list entries, field, property, event and indexer
    types, method, operator and delegate return types, and parameter types; bodies are not read.
- A project the extraction budget cut down is `syntax-only` with `time-budget` on both sides (D-02): once
  the soft budget (default 3 minutes, `VDIFF_EXTRACT_SOFT_SECONDS`) has passed, a project not yet started,
  and when the hard budget (default 10 minutes, `VDIFF_EXTRACT_HARD_SECONDS`) cancels the project in
  progress, that project too, is extracted from its changed files only. A label is never stronger than
  what completed (R-09), and the run still publishes.
- A project that falls back for `unresolved-over-threshold` or `core-library-missing` keeps reporting
  `unresolved_symbols` for each file. A project that falls back for `time-budget`, `unsupported-*`,
  `reference-pack-unavailable` or `no-project` reports none, because no semantic count was made.

## Edge resolution

The schema fixes the edge shape: `from`, an optional `to` and `to_name`. It does not fix how `to`
is resolved; that belongs to each extractor, and a change to a resolution rule is not a schema
change.

- The syntax-only C++ extractors (the tracer and the tree-sitter sidecar) set `to` only for a
  unique exact-fqn match or, when there is no exact match, a unique `::`-suffix match among types
  of the same language.
- Roslyn resolves C# bases semantically. `to` names the final model id of the bound declaration,
  including any repeat suffix. For example, `Document` can resolve to `class Synthetic.Orders.Document`.
  If the bound declaration is not modeled or does not identify a unique model type, the edge keeps
  its written `to_name` and omits `to`.

**Association edges.** One rule for every language (D-11 as amended, D-13). Only a member of kind
`field` can create an `association` edge; properties and events do not. The edge exists only when the
field's type resolves to a modelled type of the same language, and never to the type itself. A field
whose type resolves to nothing modelled (`int`, `std::vector<Formatter>`, `System::Object`) gets no
edge.

- `via` is the field's member key, as it appears in the model (a repeated key carries its path suffix).
- `to_name` is the declared type as written, without cv-qualifiers, `*`, `&`, `^`, `%` or an outer
  `gcroot<...>`, with whitespace collapsed. Template arguments stay as written, so
  `std::vector<Formatter>` stays as it is and, resolved without its arguments as `std::vector`, matches
  no modelled type.
- `cpp` and `cpp-cli` resolve `to_name` with the same rule as a base (exact fqn, else a unique
  `::`-suffix, among types of the same language). `csharp` takes the semantic extractor's resolved
  type id and uses it only when it is a modelled `csharp` type; the syntactic rule is never applied
  to C#.
- For `csharp`, only a field declaration (`B b;`) is a field; an auto-property (`public B Prop { get; set; }`)
  is not, and gives no edge. The edge exists in `semantic` mode only: a `syntax-only` C# project has
  the same member keys and no association edge. The field's type is unwrapped first: arrays of any rank
  and nesting use their element type, and `Nullable<T>` (`S?`) its type argument (a nullable reference
  type is the type itself), so `B`, `B?`, `B[]` and `B?[,][]` all give `to_name` `B`. A constructed generic
  (`List<B>`, `Box<B>`) is not followed, whatever `B` is; nor is an unresolved type, a pointer or a type
  parameter.

## Type access and partial types

A type carries three optional or defaulted fields besides its names.

- `access` is the type's declared accessibility, or the language default where the language has
  one (C#: `internal` at namespace scope, `private` when nested). It is absent when the extractor
  has no type-level access: C++ types at namespace scope have none. The value `none` is never a
  type-level value. The enum is shared with members, where `none` is legal, so that the three
  access enums in the schemas stay identical; absence is the only encoding of "no type-level
  access". `ModelPresence` enforces the restriction.
- `partial` is a required boolean: true only for a type declared in parts, false otherwise.
- `files` is present exactly when `partial` is true. It lists every repository-relative file that
  declares a part, sorted ordinally and without repeats (a one-file partial type lists its one
  file). `file` is the first entry of `files`, and `span` is the span of the earliest part in that
  file, so neither depends on the order in which an extractor visits the parts.

The tracer writes `partial` false and omits `access` and `files` on every type.

The diff reports no type-level attribute change. `TypeDiff` has no access, modifiers, partial or
files property. A type is `modified` only when its bases or members differ, including a member
reported as `body-changed`. A change to the type's access, modifiers, partial or files alone
leaves it unchanged.

Test-side checkers enforce what the subset cannot express. `ModelPresence` checks the type rules
above (files present exactly when partial, ordinal order, no repeats, `file` equal to `files[0]`,
no type-level `none`) and that `via` is present exactly on association edges. `DiffPresence`
checks the diff presence rules (member before and after fields, files per state, rename fields,
counts, package versions, `via`, and the edge rules under Edge identity).

`MemberModel` has no `file`, so the serialized model alone cannot identify the file of a member
declared in another part of a partial type. Body-change attribution uses internal declaration
locations without changing the model or diff shape.

## Identity

What identifies things: a type is (`language`, `id`), and a member is its `key` within its type.
An `id` is the type-kind value, one space and the `fqn`. The `fqn` is the `scope`, the language's
separator and the `name`; it is just the `name` when `scope` is empty.

**Repeated ids and keys.** When one id occurs more than once in one language, every definition of
it carries `#` and the repository-relative path of its file, with forward slashes as in `file`
(`class shop::X#src/b.h`). A definition that is the second or later in its file, in source order,
also carries `@2`, `@3` (`class shop::X#src/c.h@2`). An id that occurs once stays plain, so the
first repeat changes the existing definition's id as well: the diff then shows the plain id
removed and the suffixed ids added, beside the duplicate warning. A member key repeated in one
type follows the same rule, with the path of the file that declares the member. The `fqn` is never
suffixed, and adding a file never renumbers another definition.

**`cpp` and `cpp-cli`** (separator `::`).

- The kind is `class`, `struct`, `union`, `enum` or `interface`. In a C++/CLI file a `ref class` or
  a native class is `class`; a `ref struct`, a `value class` and a `value struct` are `struct`;
  an `interface class` and an `interface struct` are `interface`; and an `enum class` or an
  `enum struct` is `enum`.
- Lane. In a C++/CLI file a type goes to the `cpp-cli` lane when it is a `ref`, `value` or
  `interface` type, when it is an `enum class` or `enum struct`, or when it is a native type with a
  member declared with `gcroot<` or a `^` handle. Every other type in the file stays `cpp`.
- Member access. The members of an `interface class` or an `interface struct` are `public`. A
  `ref class` and a `value class` default to `private`, a `ref struct` and a `value struct` to
  `public`, as for a native `class` and `struct`.
- A C++/CLI `property` or `event` is a member of kind `property` or `event`. Its key is its name
  and its signature starts with the keyword (`property int Count`), as written.
- Not modelled: a `generic` type, a `delegate` declaration and a `!Name` finalizer. Each one adds
  1 to the file's `error_nodes`, so the file reads as partial; it never makes the file `timeout`
  or `error`.
- The `scope` is the enclosing namespaces joined by `::` (`shop::billing`). An anonymous namespace
  is named `(anonymous)` and an inline namespace by its own name.
- A nested type's scope is its enclosing type's fqn (`struct n::Outer::Inner`).
- A union is kind `union`, and its members default to `public` access. A union with no name that
  is declared together with a variable (`union { ... } u;`) is not a type.
- A `typedef` of an anonymous class, struct or union is named by the typedef name
  (`typedef struct { int x; } Point;` is `struct Point`), the first plain declarator when several
  are given. A named specifier keeps its own name (`typedef struct P { } Q;` is `struct P`).
- A macro call in a class body (`DECLARE_THING(W)`) is not a member. Each one adds at least 1 to the
  file's `error_nodes` (the grammar's own missing-semicolon node counts as well when the call has no
  semicolon), so the file reads as partial.
- Template arguments: a class template has its plain name (`struct Box`) and a specialisation has
  its name with the arguments as written (`struct Spec<T*>`). There is no arity marker.
- A member key is the name, then the parameter list as written with whitespace collapsed, then any
  trailing qualifier (`width() const`, `Circle(double r)`, `operator==(const Gadget& o) const`), so
  overloads are told apart by their parameter lists.
- A callable declared without a return type and named for its enclosing type is kind `constructor`,
  including inline definitions and member templates. The key and signature still follow the same rules.
- A field key is its name, with one member per declarator (`height_`).
- A member template's key leaves out its template header, which its signature carries (`put(T t)`
  and `template <class T> void put(T t)`).
- A member's `modifiers` are always empty. Its signature keeps the modifiers as written
  (`virtual void g() override = 0`, `static const int k = 5`), so a change to one shows as a changed
  signature.
- Worked examples: `class synthetic::Widget`, `struct n::Outer::Inner`, and
  `class Synthetic::Interop::EngineWrapper` (language `cpp-cli`).

**`csharp`** (separator `.`, for namespaces and for nesting).

- The kind is `class`, `struct`, `enum`, `interface`, `record` or `delegate`.
- The `scope` is the namespace, or the enclosing type's fqn for a nested type, so a `Receipt`
  nested in `OrderService` is `class Synthetic.Orders.OrderService.Receipt`.
- Generic arity: a generic type's `name` is its plain name followed by `<`, one comma fewer than
  its number of type parameters, and `>`, the C# unbound form (`Foo<>`, `Pair<,>`). The declared
  parameter names are not part of an id, so renaming a type parameter changes nothing. `Foo` and
  `Foo<>` in one namespace are two types with the ids `class Synthetic.Orders.Foo` and
  `class Synthetic.Orders.Foo<>`, and neither carries a repeat suffix.
- A type nested in a generic type takes the generic's fqn as its scope
  (`class Synthetic.Orders.Outer<>.Inner`).
- A member key is the name and then the parameter list as written with whitespace collapsed
  (`Submit(Order order)`), so overloads are told apart by their parameter lists (`Reset()` and
  `Reset(int to)`). A generic method's name carries its arity the same way (`Map<>(int x)`). A
  field, property or event key is its name. A constructor key uses the type's plain name without
  the arity marker (`Foo(int x)` in `Foo<>`).
- A member signature is the return type or member type, one space, the name with its type
  parameters as written (`Map<TKey, TValue>`), and, for a method or constructor, the parameter list
  as written. Each run of whitespace, comments or line ends between two tokens counts as one space,
  and there is none where the tokens touch. A signature carries no access modifier and no other
  modifier (those go to `modifiers`), no attribute on the member, no accessor list, no constraint
  clause and no body; an attribute on a parameter stays, as part of the parameter list. A property
  or a field is `<type> <name>` (`decimal Total`, `int RetryCount`), and a field declared with
  several names gives one member per name. A method is `bool Submit(Order order)`. A constructor is
  its plain type name and its parameter list (`Foo(int x)`), with no type before it.
- A member's `modifiers` are the modifiers written on its declaration (`static`, `const`,
  `readonly`, `volatile`, `virtual`, `abstract`, `override`, `sealed`, `new`, `async`, `extern`,
  `unsafe`, `required`, `partial` and so on), without the access keywords, each once and sorted by
  value. Nothing implied is added: a `const` field is not also `static`, and an interface member
  written with no modifier has none. A modifier on an accessor (`private set`) is not the member's.
  A field or field-like event declared with several names gives each of its members the same
  modifiers. `partial` stays among them, because a member has no `partial` field.
- Only declarations are read. The accessor methods of a property, its backing field, an implicit
  constructor and the members a compiler adds to a record never appear. The positional parameters of
  a record, and the parameters of a primary constructor on any type, are not members; only what the
  body declares is.
- A `record` is kind `record`. A `record struct` is kind `record` with the modifier `struct`; a
  `record class` carries no extra modifier.
- A `delegate` is kind `delegate`. It has one member, of kind `method`, named for the delegate:
  key `D(string s)` (`D<>(T x)` when the delegate is generic), signature `int D(string s)`
  (`T D<T>(T x)`), and the delegate's own access and modifiers. The type has no signature field,
  and this member is where a change to the parameters, the return type, the access or a modifier
  shows.
- The members of an enum are kind `enumerator` with access `none` and no modifiers, as in C++. The
  key is the name.
  The signature is the name and, when the declaration gives one, its value as written (`A`,
  `B = 2`). The underlying type is not a base.
- An event is kind `event`, keyed by its name. Its signature starts with the keyword
  (`event EventHandler Changed`). A field-like event declared with several names gives one member
  per name.
- An indexer is kind `property` named `this`, keyed `this[<parameter types as written>]`: the types
  only, separated by a comma and a space, with a parameter modifier such as `in` kept before its
  type (`this[int]`, `this[int, string]`). Its signature is the type, `this` and the bracketed
  parameter list as written (`int this[int i]`).
- An operator is kind `method` named `operator` and its token (`operator +`; `operator checked +`
  for a checked operator). The key is that name and the parameter list (`operator +(C a, C b)`);
  the signature is the return type, the name and the parameter list (`C operator +(C a, C b)`). A
  conversion is named for its target type: key `operator int(C c)`, signature
  `implicit operator int(C c)` or `explicit operator int(C c)`.
- A finalizer is kind `method` named `~` and the type's plain name, keyed `~Name()` (no arity
  marker, as for a constructor). Its signature is its key.
- An explicit interface implementation (a method, property, indexer, event or operator) is named
  with the interface as written, a dot, and the member's name (`IFoo.Bar`, `IFoo<int>.Size`,
  `IFoo.this`). Its key and signature follow the rules above on that name (`IFoo.Bar(int x)`,
  `IFoo<int>.this[int]`), and its access is `private`.
- A partial type is declared with `partial` in each part. Every part of one project that has the
  same kind, scope and name (so `Foo` and `Foo<>` stay two types) is one type, with `partial` true
  and `files` and `file` as under Type access and partial types. Its members are those of every
  part, in file order and then source order; a member of one kind and key in two parts is a partial
  method or property declared in one part and implemented in another, and is listed once, from the
  first part in that order, with the sorted union of the modifiers both declarations write (`async`,
  for one, is written on the implementing declaration only). The type's modifiers are the sorted
  union of the parts' modifiers. Its bases are the union of the parts' written bases. Its access is
  the one a part declares, else the language default. Parts in two projects are two types, and a
  declaration without `partial` is never merged into one that has it, so the repeat suffixes of the
  previous section still apply.
- Namespaces and types nest at most 64 deep. A file nested deeper is not walked: it reads as
  partial, with one more `error_nodes`, and contributes no type.
- A project is evaluated for one target framework. `TargetFramework` wins over
  `TargetFrameworks`; when only the plural is set, the first framework it lists is evaluated.

A shape this section does not list is added to it before an extractor emits that shape, in the
same commit as the extractor change.

## Edge identity

An edge's identity is `kind`, `from`, `to_name` and `via`; the resolved `to` is not part of it.
Before matching, the base-side ids of renamed types are replaced by their head ids. Two edges with
one identity and one `to` are `unchanged` (counted, never listed), or `renamed` when an endpoint
type was renamed (listed with head-side ids). Two edges with one identity and different `to`
values are one `modified` edge, listed with `to_before` and `to_after` and no `to`. An edge only in
head is `added`, and one only in base is `removed`.

The rules the schema cannot express, enforced by `DiffPresence`:

- `to_before` and `to_after` appear only on an edge in state `modified`.
- A modified edge carries at least one of them; each is absent when that side left `to_name`
  unresolved.
- The two are never equal.
- A modified edge carries no `to`.
- No two listed edges share an identity (kind, from, to_name, via).

Worked example: a syntax-only C++ base written `Base` resolves to `ns::Base` while that is the
only type with the suffix `::Base`. A change that adds an unrelated `other::Base` makes the written
base ambiguous, so the edge's `to` goes from present to absent. That is one `modified` edge with
`to_before` `ns::Base` and no `to_after`, not a removal and a re-addition.
