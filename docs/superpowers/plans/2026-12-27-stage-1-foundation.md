# Folikon Stage 1 (Foundation) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build the core that writes a tagged one-page text PDF which passes veraPDF for both PDF/A-3a and PDF/UA-1.

**Architecture:** One assembly, `Folikon.Core`, with small layers: PDF objects, file writer, font reading, text shaping, font embedding, tagged pages, document assembly. Everything is `internal` except exception types; the public C# API arrives in stage 2. Risky parts are checked against independent tools: HarfBuzz (shaping), PdfPig (text extraction), PDFium (rendering) and veraPDF (standards).

**Tech Stack:** C# on .NET 10, xUnit v3 on Microsoft.Testing.Platform, Docker for veraPDF and Linux checks, PowerShell 7 scripts.

**Spec:** `docs/superpowers/specs/2026-12-27-folikon-v1-design.md`

## Global Constraints

- Target framework is `net10.0` only. SDK 10.0.400 or later feature band.
- `Folikon.Core` references no NuGet packages and ships no native files. Test projects may use packages.
- `IsAotCompatible`, `Nullable` and `TreatWarningsAsErrors` are `true` for all `src` projects.
- Output is PDF 1.7, conforming to PDF/A-3a and PDF/UA-1. No encryption. Colours are RGB.
- Supported scripts are Latin, Greek and Cyrillic. Anything else fails with a clear error by default.
- Same input and same date give identical bytes on every operating system.
- No static mutable state. Creating documents on many threads at once is safe.
- Never use the machine's culture, installed fonts or clock.
- Never use `string.Normalize` or `CultureInfo.GetCultureInfo` in `src`. On Alpine images .NET runs without culture data: `Normalize` silently returns its input and `GetCultureInfo("fr-FR")` throws (verified 27 December 2026).
- Every error message says what is wrong, where, and how to fix it.
- Licence is MIT. Third-party assets keep their licence file next to them.

## Review Focus

1. **Accents stored as two characters** (`e` + U+0301, common in names from macOS or databases) must render as `é`, also on Alpine. Test in Task 5.
2. **A company font without the narrow no-break space** (U+202F, used in every French amount) must still work, using a narrowed space. Test in Task 7.
3. **A damaged, truncated or web font file** (`.woff`) must give a `FontException`, never a crash or a hang. Test in Task 4.
4. **Titles containing `&`, `<`, emoji or control characters** must give valid metadata or a clear error. Test in Task 11.
5. **Saving to an HTTP response:** the stream cannot seek or report its position, and must stay open afterwards. Test in Task 12.

## File Structure

```
Folikon.slnx  global.json  Directory.Build.props  Directory.Packages.props
.editorconfig  .gitignore  .gitattributes  LICENSE  README.md  THIRD-PARTY-NOTICES.md
.github/workflows/ci.yml
eng/check-platforms.ps1            same bytes on Windows, Debian, Alpine; Native AOT run
eng/UnicodeTables/                 console tool that generates Text/UnicodeData.g.cs
src/Folikon.Core/
  FolikonException.cs              public exception types
  Diagnostic.cs
  Objects/                         PdfObject types, PdfOutput
  Files/PdfFileWriter.cs           numbering, object streams, cross-reference stream
  Fonts/                           SfntFile, FontFace, DefaultFonts, subsetters
  Fonts/Layout/                    GSUB and GPOS readers
  Text/                            scripts, composition, OpenTypeShaper, TextPreparer
  Documents/                       EmbeddedFont, PageCanvas, StructureElement,
                                   XmpMetadata, DocumentWriter
  Assets/                          Noto Sans (4 files, OFL.txt), sRGB profile
tests/assets/                      SourceSans3-Regular.otf and its licence
tests/Shared/EuText.cs             text samples linked into both test projects
tests/Folikon.Core.Tests/          fast tests, no Docker
tests/Folikon.Conformance.Tests/   veraPDF and PDFium
tests/Folikon.Smoke/               console app that writes the sample and prints its hash
```

Namespaces follow folders: `Folikon.Core.Objects`, `Folikon.Core.Fonts` and so on. Public exceptions are in namespace `Folikon`.

---

### Task 1: Repository, projects and the validator

**Files:**
- Create: all root files above except `.github`, `eng` and `README.md`; `src/Folikon.Core/Folikon.Core.csproj`; both test projects
- Create: `tests/Folikon.Conformance.Tests/VeraPdf.cs`
- Modify: `Folikon.slnx`
- Test: `tests/Folikon.Conformance.Tests/VeraPdfTests.cs`

**Interfaces:**
- Produces: `VeraPdf.ValidateAsync(IReadOnlyCollection<string> pdfPaths, CancellationToken ct) : Task<IReadOnlyList<VeraResult>>` and `record VeraResult(string File, string Flavour, bool Compliant, string Details)`. Every file is checked against `3a` and `ua1`.

- [ ] **Step 1: Create the repository and configuration**

  `git init -b main`, commit the existing docs and solution, then work on branch `stage-1-foundation`. Ignore `.vs/`, `bin/`, `obj/` and `artifacts/`. Set `* text=auto` and mark `*.ttf *.otf *.icc *.pdf` as binary.

  `global.json`:
  ```json
  { "sdk": { "version": "10.0.400", "rollForward": "latestFeature" },
    "test": { "runner": "Microsoft.Testing.Platform" } }
  ```
  `Directory.Packages.props` (central versions): `xunit.v3.mtp-v2` 4.0.4, `HarfBuzzSharp` 15.0.0.100, `HarfBuzzSharp.NativeAssets.Linux` 15.0.0.100, `PdfPig` 0.1.16, `PDFtoImage` 6.1.0.

  Test projects set `OutputType` to `Exe`. `Folikon.Core` sets `IsPackable` to `false` (packaging comes later) and grants `InternalsVisibleTo` to `Folikon.Core.Tests`, `Folikon.Conformance.Tests` and `Folikon.Smoke`. `LICENSE` is MIT, "Copyright (c) 2026 Folikon contributors".

- [ ] **Step 2: Write the failing tests**

  ```csharp
  [Fact] public async Task Reports_a_plain_pdf_as_not_compliant()
  {
      // MinimalPdf.Write creates a valid, empty, untagged one-page PDF with a correct xref table.
      var path = MinimalPdf.Write(TestDirectory.Create());
      var results = await VeraPdf.ValidateAsync([path], TestContext.Current.CancellationToken);
      Assert.Equal(["3a", "ua1"], results.Select(r => r.Flavour).Order());
      Assert.All(results, r => { Assert.False(r.Compliant); Assert.NotEmpty(r.Details); });
  }
  [Fact] public async Task Reports_an_unreadable_file_as_not_compliant()   // file content: "not a pdf"
  ```

- [ ] **Step 3: Run them and see them fail**

  Run: `dotnet test --project tests/Folikon.Conformance.Tests`
  Expected: build error, `VeraPdf` does not exist.

- [ ] **Step 4: Implement `VeraPdf`**

  Default command: `docker run --rm -v <folder>:/data:ro verapdf/cli:v1.30.4 --format json -f <flavour> /data/<file>...`. Run the two flavours at the same time, each over all files in one call (about 2 seconds). If the environment variable `FOLIKON_VERAPDF` is set, call that local command instead. A file is compliant only if its job has a validation result marked compliant and no `taskException`. `Details` lists the failed clauses or the exception message. If Docker is missing, **fail** with "Start Docker or set FOLIKON_VERAPDF"; never skip.

- [ ] **Step 5: Run the tests and see them pass.** Same command. Expected: `failed: 0, succeeded: 2`.

- [ ] **Step 6: Commit** with message `build: add solution, test projects and veraPDF runner`

---

### Task 2: PDF objects

**Files:**
- Create: `src/Folikon.Core/Objects/*.cs`, `src/Folikon.Core/FolikonException.cs`
- Test: `tests/Folikon.Core.Tests/Objects/PdfObjectTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  internal abstract class PdfObject { internal abstract void WriteTo(PdfOutput output); }
  // PdfNull.Instance, PdfBoolean(bool), PdfInteger(long), PdfReal(double), PdfName(string), PdfReference(int Number)
  // PdfString.FromText(string), PdfString.FromBytes(ReadOnlySpan<byte>)
  // PdfArray(params IEnumerable<PdfObject>) with Add; PdfDictionary with this[string key], keeps insertion order
  // PdfStream(PdfDictionary dictionary, ReadOnlyMemory<byte> data)
  internal sealed class PdfOutput : IBufferWriter<byte>
  {
      long Position { get; }          // total bytes ever written
      int BufferedBytes { get; }
      void WriteAscii(string text);
      void FlushTo(Stream stream);
      Task FlushToAsync(Stream stream, CancellationToken ct);
      byte[] FinishHash();            // SHA-256 of all bytes written so far
  }
  public class FolikonException : Exception;
  public sealed class FontException : FolikonException;
  public sealed class MissingCharacterException : FolikonException;
  public sealed class DocumentException : FolikonException;
  ```

- [ ] **Step 1: Write the failing tests**

  One theory comparing serialised text, run with `CultureInfo.CurrentCulture` set to `de-DE`:

  | Object | Expected |
  |---|---|
  | `PdfReal(0.5)`, `PdfReal(100)`, `PdfReal(1234.56789)` | `0.5`, `100`, `1234.56789` |
  | `PdfReal(1e-7)`, `PdfReal(-0.0)` | `0`, `0` |
  | `PdfName("A B#/é")` | `/A#20B#23#2F#C3#A9` |
  | `PdfString.FromText("a(b)\\")` | `(a\(b\)\\)` |
  | `PdfString.FromText("é")` | `<FEFF00E9>` |
  | `PdfString.FromBytes([1, 255])` | `<01FF>` |
  | `PdfArray(PdfInteger(1), PdfName("X"), PdfReference(3))` | `[1/X 3 0 R]` |
  | dictionary with `Type`=`/Page`, `Count`=`1` | `<</Type/Page/Count 1>>` |

  Also: `PdfReal(double.NaN)` and infinity throw `ArgumentOutOfRangeException`; `PdfOutput.Position` keeps counting after `FlushTo`.

- [ ] **Step 2: Run and see them fail.** `dotnet test --project tests/Folikon.Core.Tests --filter-class "*PdfObjectTests"`

- [ ] **Step 3: Implement.** Reals: at most 5 decimals, invariant culture, no exponent. A separator is written only when two tokens would otherwise run together.

- [ ] **Step 4: Run and see them pass.** Same command, `failed: 0`.

- [ ] **Step 5: Commit** `feat: add PDF object model`

---

### Task 3: File writer

**Files:**
- Create: `src/Folikon.Core/Files/PdfFileWriter.cs`
- Test: `tests/Folikon.Core.Tests/Files/PdfFileWriterTests.cs`

**Interfaces:**
- Consumes: Task 2 types.
- Produces:
  ```csharp
  internal sealed class PdfFileWriter(PdfOutput output)
  {
      PdfReference Reserve();
      void Write(PdfReference reference, PdfObject value);
      PdfReference Add(PdfObject value);                       // Reserve + Write
      PdfReference AddCompressed(PdfDictionary dictionary, ReadOnlyMemory<byte> data);
      void Finish(PdfReference catalog, PdfReference info);
  }
  ```

- [ ] **Step 1: Write the failing tests**
  - `Starts_with_header_and_binary_marker`: `%PDF-1.7\n%` followed by four bytes above 127.
  - `Can_be_read_by_another_library`: write 450 dictionaries, one stream, pages and a catalog; `UglyToad.PdfPig.PdfDocument.Open` succeeds with 1 page.
  - `Same_objects_give_identical_bytes`, and changing one value changes the file ID.
  - `Writing_an_object_twice_throws` and `Finish_names_reserved_objects_never_written` (`InvalidOperationException`, message contains the object number).

- [ ] **Step 2: Run and see them fail.** `--filter-class "*PdfFileWriterTests"`

- [ ] **Step 3: Implement.** Non-stream objects are grouped in object streams of up to 200. End with a cross-reference stream holding `/Size /Root /Info /ID`. Both ID strings are the first 16 bytes of the hash of everything written before the cross-reference stream. Compress with `ZLibStream` at `CompressionLevel.Optimal`.

- [ ] **Step 4: Run and see them pass.**

- [ ] **Step 5: Commit** `feat: add PDF file writer with object streams`

---

### Task 4: Reading fonts, and the default font

**Files:**
- Create: `src/Folikon.Core/Fonts/{SfntFile,FontFace,CharacterMap,DefaultFonts}.cs`, `src/Folikon.Core/Assets/Fonts/*`, `tests/assets/*`, `tests/Shared/EuText.cs`, `THIRD-PARTY-NOTICES.md`
- Test: `tests/Folikon.Core.Tests/Fonts/{FontFaceTests,DefaultFontTests}.cs`

**Interfaces:**
- Produces:
  ```csharp
  internal sealed class SfntFile
  {
      static SfntFile Parse(ReadOnlyMemory<byte> data, int collectionIndex = 0);
      bool TryGetTable(string tag, out ReadOnlyMemory<byte> table);
  }
  internal enum OutlineKind { TrueType, Cff }
  internal sealed class FontFace
  {
      static FontFace Load(ReadOnlyMemory<byte> data, int collectionIndex = 0);
      SfntFile File; OutlineKind Outlines; bool CanSubset;
      string FamilyName, PostScriptName;
      int UnitsPerEm, GlyphCount, Ascender, Descender, LineGap, CapHeight, Weight;
      double ItalicAngle; bool IsFixedPitch; (int XMin, int YMin, int XMax, int YMax) Bounds;
      ushort GetGlyph(int codePoint);     // 0 when missing
      int GetAdvance(ushort glyph);       // font units
  }
  internal static class DefaultFonts { FontFace Regular, Bold, Italic, BoldItalic; }  // loaded lazily, immutable
  // tests/Shared
  internal static class EuText { IReadOnlyDictionary<string, string> Sentences; IReadOnlyDictionary<string, string> Letters; }
  ```

- [ ] **Step 1: Add the assets and check their SHA-256**

  | File | Source | SHA-256 starts with |
  |---|---|---|
  | `NotoSans-Regular.ttf` | `raw.githubusercontent.com/notofonts/notofonts.github.io/main/fonts/NotoSans/hinted/ttf/` | `478c558ea716033c` |
  | `NotoSans-Bold.ttf` | same | `1df075a380fc7cb8` |
  | `NotoSans-Italic.ttf` | same | `8be95ae8f9c6f46d` |
  | `NotoSans-BoldItalic.ttf` | same | `1b602a9d6353be42` |
  | `OFL.txt` | `raw.githubusercontent.com/notofonts/latin-greek-cyrillic/main/OFL.txt` | |
  | `SourceSans3-Regular.otf` (tests only) and `LICENSE.md` | `raw.githubusercontent.com/adobe-fonts/source-sans/release/` (`OTF/` for the font) | `08df266400933d31` |

  Use the Noto files unmodified, as embedded resources.

- [ ] **Step 2: Write `EuText`**

  `Sentences`: one natural sentence of 40 to 80 characters for each of the 24 official EU languages, keyed by language code. `Letters` holds the letters beyond a–z that must be supported:

  ```
  bg абвгдежзийклмнопрстуфхцчшщъьюя   cs áčďéěíňóřšťúůýž   da æøå   de äöüßẞ
  el αβγδεζηθικλμνξοπρστυφχψωςάέήίόύώϊϋΐΰ   en (none)   es áéíñóúü¿¡   et äöõüšž   fi äöåšž
  fr àâæçéèêëîïôœùûüÿ   ga áéíóúḃċḋḟġṁṗṡṫ   hr čćđšž   hu áéíóöőúüű   it àèéìòù
  lt ąčęėįšųūž   lv āčēģīķļņšūž   mt ċġħż   nl éëïóöüĳ   pl ąćęłńóśźż   pt àáâãçéêíóôõú
  ro ăâîșț   sk áäčďéíĺľňóôŕšťúýž   sl čšž   sv åäö
  common €„“”»«‘’–—…§°×№ plus U+00A0 U+202F U+2011 U+2212
  ```

- [ ] **Step 3: Write the failing tests**
  - Regular: 3884 glyphs, 1000 units per em, `GetGlyph('A')` = 36, `GetGlyph(0x410)` = 424, `GetGlyph(0x391)` = 350, unknown U+6F22 = 0.
  - Every default face has all `EuText.Letters` in both cases, and equal advances for digits 0–9 (572 in Regular, 551 in Italic).
  - `SourceSans3-Regular.otf` loads as `Cff` with 2478 glyphs.
  - Embedding rights, by patching `fsType` in the OS/2 table: `0x0002` and `0x0200` throw a `FontException` that names the font; `0x0000`, `0x0004` and `0x0008` load; `0x0100` loads with `CanSubset == false`.
  - A two-font collection built in the test loads both indexes; index 2 throws `FontException`.
  - **Review Focus 3:** Regular cut at 100 evenly spaced lengths, and 500 copies with 20 random bytes changed (seed 1), either load or throw `FontException`, nothing else, within 10 seconds in total.
  - Files starting with `wOFF` or `wOF2` throw `FontException` with "Convert it to .ttf or .otf".

- [ ] **Step 4: Run and see them fail.** `--filter-class "*FontFaceTests" "*DefaultFontTests"`

- [ ] **Step 5: Implement.** Character maps: formats 4 and 12. Line metrics come from `hhea`, or from OS/2 typographic values when `USE_TYPO_METRICS` is set. Variable `glyf` fonts use their default instance. `CFF2` throws `FontException`. All reads are bounds-checked.

- [ ] **Step 6: Run and see them pass.**

- [ ] **Step 7: Commit** `feat: read TrueType and OpenType fonts, add Noto Sans`

---

### Task 5: Text shaping, part 1: choosing glyphs

**Files:**
- Create: `eng/UnicodeTables/*`, `src/Folikon.Core/Text/{UnicodeData.g,ScriptClassifier,Composition,ITextShaper,OpenTypeShaper}.cs`, `src/Folikon.Core/Fonts/Layout/{LayoutTable,GlyphDefinitions,Substitution}.cs`
- Test: `tests/Folikon.Core.Tests/Text/{HarfBuzzOracle,SubstitutionTests}.cs`

**Interfaces:**
- Consumes: `FontFace`, `EuText`.
- Produces:
  ```csharp
  internal enum TextDirection { LeftToRight, RightToLeft }
  internal enum TextScript { Common, Latin, Greek, Cyrillic, Unsupported }
  internal readonly record struct ShapedGlyph(ushort GlyphId, int Cluster, int AdvanceX, int OffsetX, int OffsetY);
  internal sealed record ShapedRun(FontFace Font, string Text, IReadOnlyList<ShapedGlyph> Glyphs);
  internal interface ITextShaper { ShapedRun Shape(string text, FontFace font, string language, TextDirection direction); }
  internal static class ScriptClassifier { static TextScript Classify(Rune rune); static bool IsIgnorable(Rune rune); }
  ```
  `Cluster` is the UTF-16 index of the first character a glyph represents. Values are in font units. `RightToLeft` throws `NotSupportedException` until the HarfBuzz add-on exists.

- [ ] **Step 1: Generate the Unicode tables.** The tool reads `UnicodeData.txt`, `Scripts.txt` and `DerivedCoreProperties.txt` from `https://www.unicode.org/Public/17.0.0/ucd/` and writes canonical compositions and decompositions, combining classes, script ranges and default-ignorable ranges. Commit the generated file, so normal builds need no download.

- [ ] **Step 2: Write the failing tests**

  `HarfBuzzOracle.Shape(...)` shapes with HarfBuzzSharp, using the same language, the detected script and a scale equal to units per em.
  - `Matches_HarfBuzz`: glyph IDs and clusters are equal for all `EuText` sentences and letters, with the four Noto faces and Source Sans.
  - `Matches_HarfBuzz_on_random_text`: 2,000 strings of 1–12 characters (seed 1) from supported letters plus combining marks U+0300–U+0304, U+0306–U+030C, U+0323, U+0327, U+0328. On failure, print the code points.
  - **Review Focus 1:** `"e\u0301"` gives the same single glyph as `"é"`, and `"и\u0306"` the same as `"й"`.
  - `"f\u200Ci"` (with a zero-width non-joiner) gives exactly the glyphs of `f` and `i`, with no ligature and no extra glyph. A soft hyphen gives no glyph.

- [ ] **Step 3: Run and see them fail.** `--filter-class "*SubstitutionTests"`

- [ ] **Step 4: Implement.** Order: decompose, sort marks, recompose when the font has the composed glyph; map to glyphs; apply GSUB features `ccmp locl rlig calt clig liga` in lookup order. Support lookup types 1, 2, 4, 5, 6 and 7 with GDEF-based skipping. Map language codes to OpenType language tags for the 24 EU languages plus `ca is mk nb nn sr tr uk`; others use the default.

- [ ] **Step 5: Run and see them pass**, then again with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` set, which reproduces Alpine. Run both at the same time using `--no-build`.

- [ ] **Step 6: Commit** `feat: add glyph substitution matching HarfBuzz`

---

### Task 6: Text shaping, part 2: positioning glyphs

**Files:**
- Create: `src/Folikon.Core/Fonts/Layout/Positioning.cs`
- Modify: `src/Folikon.Core/Text/OpenTypeShaper.cs`
- Test: `tests/Folikon.Core.Tests/Text/PositioningTests.cs`

**Interfaces:**
- Produces: `ShapedGlyph.AdvanceX`, `OffsetX` and `OffsetY` now hold final values.

- [ ] **Step 1: Write the failing tests**
  - Both `Matches_HarfBuzz` tests from Task 5, now comparing complete `ShapedGlyph` values.
  - `Kerning_brings_AV_closer`: the advance of `"AV"` is less than the sum of the advances of `A` and `V`.
  - `Digits_are_not_kerned`: `"1171"` is exactly four digit widths in every default face, so amount columns line up.

- [ ] **Step 2: Run and see them fail.** `--filter-class "*PositioningTests"`

- [ ] **Step 3: Implement** GPOS features `kern mark mkmk` with lookup types 1, 2, 4, 5, 6, 8 and 9. Glyphs classed as marks in GDEF get zero advance after positioning. Fonts without GPOS kerning are not kerned.

- [ ] **Step 4: Run and see them pass**, in normal and invariant mode.

- [ ] **Step 5: Commit** `feat: add kerning and mark positioning`

---

### Task 7: Fallback fonts and missing characters

**Files:**
- Create: `src/Folikon.Core/Text/TextPreparer.cs`, `src/Folikon.Core/Diagnostic.cs`
- Test: `tests/Folikon.Core.Tests/Text/TextPreparerTests.cs`

**Interfaces:**
- Consumes: `ITextShaper`, `ScriptClassifier`.
- Produces:
  ```csharp
  internal sealed record FontSet(FontFace Primary, params IReadOnlyList<FontFace> Fallbacks);
  internal enum MissingCharacterPolicy { Fail, Substitute }
  internal sealed record Diagnostic(string Code, string Message);
  internal sealed class TextPreparer(ITextShaper shaper, FontSet fonts, MissingCharacterPolicy policy, Action<Diagnostic> report)
  { IReadOnlyList<ShapedRun> Prepare(string text, string language); }
  ```

- [ ] **Step 1: Write the failing tests**
  - `"Kunde 漢字"` with only Noto Sans throws `MissingCharacterException` with exactly:
    `The font 'Noto Sans' has no glyph for '漢' (U+6F22) at position 6 in "Kunde 漢字". Add a fallback font that contains it.`
  - Arabic text throws `MissingCharacterException` saying the script is not supported in this version, even if a font contains the glyphs.
  - With `Substitute`, the same text gives U+FFFD glyphs, keeps the original characters in `ShapedRun.Text`, and reports one `Diagnostic` with code `FOL001` per distinct character.
  - A primary font without `№` uses the fallback for that character only, giving three runs. An accent stays in the same run as its letter.
  - **Review Focus 2:** in a font whose character map lacks them (patched in the test), U+00A0 uses the space glyph, U+202F uses the space glyph at half its advance, and U+2011 uses U+2010 or else the hyphen. None of them throws.
  - A tab, line break or lone surrogate throws `ArgumentException` giving its position. Text errors quote at most 40 characters of the text.

- [ ] **Step 2: Run and see them fail.** `--filter-class "*TextPreparerTests"`

- [ ] **Step 3: Implement.** Split into user-perceived characters with `StringInfo`; choose the first font that has all of them; merge neighbours with the same font and script. `Common` characters join the run before them.

- [ ] **Step 4: Run and see them pass**, in normal and invariant mode.

- [ ] **Step 5: Commit** `feat: add font fallback and strict missing-character errors`

---

### Task 8: TrueType subsets

**Files:**
- Create: `src/Folikon.Core/Fonts/TrueTypeSubsetter.cs`
- Test: `tests/Folikon.Core.Tests/Fonts/TrueTypeSubsetterTests.cs`

**Interfaces:**
- Produces: `static byte[] TrueTypeSubsetter.Subset(FontFace font, IReadOnlySet<ushort> glyphs)`

- [ ] **Step 1: Write the failing tests** for the text `"Übergrößenträger € 1.234,50"`:
  - Each used glyph, and every part of a composite glyph, has the same `glyf` bytes as the original. Unused glyphs are empty.
  - Glyph IDs are unchanged, and the glyph count is the highest used ID plus one. Glyph 0 is always kept.
  - Tables are exactly `cvt fpgm glyf head hhea hmtx loca maxp prep`, table checksums are correct, and the size is under 10% of the original.

- [ ] **Step 2: Run and see them fail.** `--filter-class "*TrueTypeSubsetterTests"`
- [ ] **Step 3: Implement.** Keeping glyph IDs lets the PDF use an identity mapping. Unused `hmtx` entries become zero.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: subset TrueType fonts`

---

### Task 9: CFF subsets

**Files:**
- Create: `src/Folikon.Core/Fonts/{CffFile,CffSubsetter}.cs`
- Test: `tests/Folikon.Core.Tests/Fonts/CffSubsetterTests.cs`

**Interfaces:**
- Produces: `static byte[] CffSubsetter.Subset(FontFace font, IReadOnlySet<ushort> glyphs)`, a bare CFF table.

- [ ] **Step 1: Write the failing tests** with Source Sans and the Task 8 text:
  - The result parses with `CffFile` and is CID-keyed (its Top DICT starts with `ROS`, Adobe-Identity-0) with an identity charset.
  - Used glyphs keep identical charstrings; unused ones are the single byte `0x0E` (`endchar`).
  - The size is under 40% of the original table.
  - Truncated CFF data throws `FontException`.

- [ ] **Step 2: Run and see them fail.** `--filter-class "*CffSubsetterTests"`
- [ ] **Step 3: Implement.** Convert name-keyed fonts to CID-keyed with one font dictionary and an `FDSelect` format 3 table, because viewers handle that form most reliably. Fonts that are already CID-keyed keep their font dictionaries and get an identity charset. Subroutines are kept whole.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: subset CFF fonts`

---

### Task 10: Embedding fonts in the PDF

**Files:**
- Create: `src/Folikon.Core/Documents/EmbeddedFont.cs`
- Test: `tests/Folikon.Core.Tests/Documents/EmbeddedFontTests.cs`

**Interfaces:**
- Consumes: `PdfFileWriter`, both subsetters, `ShapedRun`.
- Produces:
  ```csharp
  internal sealed class EmbeddedFont(FontFace face, PdfFileWriter writer)
  {
      PdfReference Reference { get; }          // usable before Finish
      IReadOnlyList<EncodedCluster> Encode(ShapedRun run);
      void Finish();                           // writes the font objects
  }
  // ActualText is null when the glyph's Unicode mapping already gives the right text
  internal sealed record EncodedCluster(IReadOnlyList<ShapedGlyph> Glyphs, string? ActualText);
  ```

- [ ] **Step 1: Write the failing tests**
  - The font is `Type0` with `Identity-H`. TrueType uses `CIDFontType2`, `CIDToGIDMap /Identity` and `FontFile2`. CFF uses `CIDFontType0` and `FontFile3` with subtype `CIDFontType0C`.
  - The name is six capital letters, `+` and the PostScript name, and is the same on every run. A font with `CanSubset == false` is embedded whole, without the prefix.
  - Widths equal the advances scaled to 1000 units per em.
  - The Unicode map gives `fi` for an `fi` ligature. A glyph used for two different texts keeps the first in the map, and later clusters with the other text get `ActualText`. So does any cluster with more than one glyph.
  - The Unicode map never contains U+0000, U+FEFF or U+FFFE.

- [ ] **Step 2: Run and see them fail.** `--filter-class "*EmbeddedFontTests"`
- [ ] **Step 3: Implement.** Character codes are glyph IDs. The name prefix comes from a hash of the used glyphs.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: embed fonts with Unicode mapping`

---

### Task 11: Metadata

**Files:**
- Create: `src/Folikon.Core/Documents/{DocumentProperties,XmpMetadata}.cs`
- Test: `tests/Folikon.Core.Tests/Documents/XmpMetadataTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  internal sealed record DocumentProperties
  {
      required string? Title; required string? Language; required DateTimeOffset Created;
      string? Author; string? Subject; IReadOnlyList<string> Keywords;
      void Validate();                                     // throws DocumentException
  }
  internal static class XmpMetadata { static byte[] BuildXmp(DocumentProperties p); static PdfDictionary BuildInfo(DocumentProperties p); }
  ```

- [ ] **Step 1: Write the failing tests**
  - The XMP is well-formed XML and contains `pdfaid:part` 3, `pdfaid:conformance` A, `pdfuaid:part` 1, `dc:title` (`x-default`), `dc:language`, `xmp:CreateDate`, `xmp:ModifyDate` and `pdf:Producer`.
  - It declares the PDF/A extension schema for prefix `pdfuaid`, namespace `http://www.aiim.org/pdfua/ns/id/`, property `part`, type `Integer`, category `internal`.
  - Title, author, subject, keywords, producer and dates are the same in the Info dictionary and the XMP.
  - A missing title throws `DocumentException`: `The document has no title. Set one, for example doc.Title("Invoice 2026-001").` A missing language: `The document has no language. Set one, for example doc.Culture("de-DE").`
  - A language such as `german` or `de_DE` throws `DocumentException` showing the correct form. `de`, `de-DE` and `sr-Latn-RS` pass.
  - **Review Focus 4:** the title `Müller & Söhne <AG> ]]> 😀` survives a round trip through an XML reader. A title containing U+0001 throws `DocumentException` naming the character and its position.

- [ ] **Step 2: Run and see them fail.** `--filter-class "*XmpMetadataTests"`
- [ ] **Step 3: Implement.** Check the language by its shape, not with `CultureInfo`. The producer is `Folikon` plus the assembly version.
- [ ] **Step 4: Run and see them pass**, in normal and invariant mode.
- [ ] **Step 5: Commit** `feat: add XMP and Info metadata`

---

### Task 12: Tagged pages and the first valid document

**Files:**
- Create: `src/Folikon.Core/Documents/{DocumentWriter,PageCanvas,StructureElement,RgbColor}.cs`, `src/Folikon.Core/Assets/sRGB-v2-magic.icc`
- Create: `tests/Shared/SampleDocuments.cs`, `tests/Folikon.Conformance.Tests/{ConformanceTests,RenderingTests}.cs`
- Test: also `tests/Folikon.Core.Tests/Documents/DocumentWriterTests.cs`

**Interfaces:**
- Consumes: everything above.
- Produces:
  ```csharp
  internal readonly record struct RgbColor(byte R, byte G, byte B);
  internal enum StructureType { Document, Heading1, Heading2, Heading3, Heading4, Heading5, Heading6, Paragraph }
  internal sealed class StructureElement { StructureType Type; StructureElement AddChild(StructureType type); }
  internal sealed class DocumentWriter
  {
      DocumentWriter(Stream stream, DocumentProperties properties);   // validates properties first
      StructureElement Root { get; }                                  // the Document element
      PageCanvas BeginPage(double width, double height);              // points; ends the previous page
      void Flush();  Task FlushAsync(CancellationToken ct);           // sends finished pages to the stream
      void Finish(); Task FinishAsync(CancellationToken ct);          // leaves the stream open
  }
  internal sealed class PageCanvas                                    // origin top left, y is the baseline
  {
      void DrawText(StructureElement element, double x, double y, double size, RgbColor color, ShapedRun run);
      void DrawDecorationText(double x, double y, double size, RgbColor color, ShapedRun run);
      void FillDecoration(double x, double y, double width, double height, RgbColor color);
  }
  // tests/Shared
  internal static class SampleDocuments { static void WriteOnePage(Stream s); static void WriteEuLanguages(Stream s); static void WriteCffFont(Stream s); }
  ```
  There is no way to draw content that is neither tagged nor marked as decoration.

- [ ] **Step 1: Add the colour profile.** `sRGB-v2-magic.icc` (736 bytes, CC0, SHA-256 starts with `af4efe28f6d31179`) from `raw.githubusercontent.com/saucecontrol/Compact-ICC-Profiles/master/profiles/`. Add it to `THIRD-PARTY-NOTICES.md`.

- [ ] **Step 2: Write the failing conformance tests**
  - `All_samples_pass_both_standards`: writes the three samples, validates them in one call, and asserts all six results are compliant, printing `Details` on failure.
  - Samples: A4 pages of 595.28 × 841.89 points. `WriteOnePage` has a heading, two paragraphs, a decoration line and a page number as decoration text. `WriteEuLanguages` has every `EuText` sentence. `WriteCffFont` uses Source Sans.
  - `Renders_text_where_it_was_drawn`: with PDFium at 72 dpi, dark pixels appear inside the heading's expected rectangle, and none appear in the page margins. Run it for the Noto and Source Sans samples.

- [ ] **Step 3: Write the failing document tests**
  - PdfPig extracts exactly the drawn text, in order, from all three samples.
  - The catalog has `MarkInfo/Marked true`, `Lang`, `ViewerPreferences/DisplayDocTitle true`, `StructTreeRoot`, `Metadata` and an `OutputIntents` entry of type `GTS_PDFA1`.
  - A paragraph drawn on two pages is one structure element with content on both pages.
  - **Review Focus 5:** saving to a stream that is write-only and throws on `Position`, `Length` and `Seek` works, and the stream is still open afterwards.
  - A cancelled token stops `FinishAsync` with `OperationCanceledException`. `Finish` with no pages throws `DocumentException`.
  - `Finish` and `FinishAsync` give identical bytes.

- [ ] **Step 4: Run both projects at the same time and see them fail**

  `dotnet test --project tests/Folikon.Core.Tests --filter-class "*DocumentWriterTests"` and `dotnet test --project tests/Folikon.Conformance.Tests`

- [ ] **Step 5: Implement.** Text uses `TJ` with adjustments where the advance differs from the font's width, and text rise for vertical offsets. `ActualText` clusters are wrapped in a `Span` marked-content sequence. Page `StructParents` equals the page index. An element's `Pg` is its first page; content on other pages uses marked-content reference dictionaries.

- [ ] **Step 6: Run both and see them pass.** Expected: six compliant results.

- [ ] **Step 7: Open `WriteOnePage` output by hand** in Adobe Acrobat and a browser: the text is sharp, selectable and copies correctly, and the title shows in the window title. Record the result in the commit message. If Acrobat is not installed, say so there.

- [ ] **Step 8: Commit** `feat: write tagged documents that pass PDF/A-3a and PDF/UA-1`

---

### Task 13: Same bytes everywhere, Native AOT, memory and CI

**Files:**
- Create: `tests/Folikon.Smoke/*`, `eng/check-platforms.ps1`, `.github/workflows/ci.yml`, `README.md`
- Test: `tests/Folikon.Core.Tests/Documents/{DeterminismTests,MemoryTests}.cs`

**Interfaces:**
- Consumes: `DocumentWriter`, `SampleDocuments`.

- [ ] **Step 1: Write the failing tests**
  - `Same_input_gives_identical_bytes`, also when 32 documents are written in parallel.
  - `Long_documents_are_streamed`: write 1,000 pages of 50 lines, calling `Flush` after each page. `PdfOutput.BufferedBytes` never exceeds 1 MB before a flush and is 0 after it. Must finish in 30 seconds.

- [ ] **Step 2: Run and see what fails.** `--filter-class "*DeterminismTests" "*MemoryTests"`. If they already pass, break one on purpose (use a random file ID) to prove the test can fail, then undo it.

- [ ] **Step 3: Fix whatever the tests found.**

- [ ] **Step 4: Write `Folikon.Smoke` and `eng/check-platforms.ps1`**

  The app writes all samples to memory and prints one SHA-256 line per sample. The script publishes it once, then runs these at the same time and fails unless all hashes match:
  - Windows, directly
  - `mcr.microsoft.com/dotnet/runtime:10.0`
  - `mcr.microsoft.com/dotnet/runtime:10.0-alpine`
  - a Native AOT build made and run in `mcr.microsoft.com/dotnet/sdk:10.0-aot`, failing on any trim or AOT warning

- [ ] **Step 5: Run it.** `pwsh eng/check-platforms.ps1`. Expected: `4 of 4 platforms produced identical files`.

- [ ] **Step 6: Write the CI workflow** (`actions/checkout@v7`, `actions/setup-dotnet@v6`) with jobs that run in parallel:
  - Core tests on Windows, Ubuntu and macOS, plus Ubuntu in invariant mode
  - Conformance tests on Ubuntu
  - Smoke hashes on all three systems, compared in a final job. macOS runners use ARM processors, which is the one combination not tested locally. If its compressed bytes differ, stop and report it, because that needs a design decision.

  CI can only be proven once the repository is on GitHub. Publishing it is the owner's decision; do not push.

- [ ] **Step 7: Write `README.md`**: what Folikon is, that it is an early foundation with no public API yet, how to build and test, and the licence.

- [ ] **Step 8: Run everything once more**, the two test projects and the platform script in parallel. Expected: no failures.

- [ ] **Step 9: Commit** `build: verify identical output across platforms and Native AOT`

---

## Stage 1 is done when

- Three samples pass veraPDF for PDF/A-3a and PDF/UA-1.
- Shaping matches HarfBuzz for all 24 official EU languages.
- Windows, Debian, Alpine and Native AOT produce identical files.

## Carried forward to stage 2

- **Cultures on Alpine:** `doc.Culture("de-DE")` cannot rely on .NET's culture data there. Stage 2 must choose between built-in formats for European cultures and a clear error that explains the setting to change.
- Tables, figures, lists, links and contents need more `StructureType` values.
- The public API, NuGet packaging and approved-image tests start in stage 2.
