# XRechnung Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `invoice.SaveXRechnung("rechnung.xml")` writes a file that German authorities accept, with supporting documents inside, or says in plain words what is missing.

**Architecture:** The existing writer for CII data and the existing checks get a second format. What XRechnung asks for in addition is in classes of its own (`XRechnungChecks`, `Skonto`, `LeitwegId`), as it is for France. Supporting documents belong to the invoice, so ZUGFeRD files get them too. The official validator of KoSIT joins the conformance tests first, so that every later step is measured against it.

**Tech Stack:** C# 14 on .NET 10, xUnit v3, KoSIT validator 1.6.3 with the configuration of 31 August 2026 (XRechnung 3.0.2), Mustang 2.27.0, veraPDF 1.30.4, Java 21 in Docker.

**Spec:** `docs/superpowers/specs/2026-12-29-xrechnung-design.md`

## Worth the owner's attention

1. **A new tool for the tests:** the KoSIT validator, 10 MB, open source (Apache 2.0). It is downloaded once from GitHub, runs in the same container as Mustang, opens no window, and is not part of the packages.
2. **Nothing changes for people who use none of this.** A test compares the data of 2,000 random invoices with those of today.
3. **The branch stays open until 1.0.0 is published.** Merging it earlier would put XRechnung into 1.0.

## Global Constraints

- All work is on the branch `feature/xrechnung`. No push, no merge and no new version without the owner.
- `Folikon.EInvoice` keeps its only dependency, `Folikon`. The projects `Folikon`, `Folikon.Layout` and `Folikon.Core` do not change.
- Public members are only added. After each task that adds some, run `Folikon.Tests` with `FOLIKON_APPROVE_API=1` and check that `git diff tests/Folikon.Tests/Api` has no line that begins with a minus.
- Every new code that starts with `FOL` gets a heading in `docs/messages.md` in the same commit; a test compares both.
- Messages are English, name the property to change, and say how to fix it. Comments and documentation keep the style of the files around them: short, plain sentences.
- Label of the format: `urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0`. Process: `urn:fdc:peppol.eu:2017:poacc:billing:01:1.0`.
- Allowed supporting documents: `application/pdf` (.pdf), `image/png` (.png), `image/jpeg` (.jpg, .jpeg), `text/csv` (.csv), `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet` (.xlsx), `application/vnd.oasis.opendocument.spreadsheet` (.ods).
- Commit messages end with `Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>`.
- Tests of one class: `dotnet test --project tests/Folikon.EInvoice.Tests -- --filter-class "*XRechnungTests"`.

## Review Focus

1. **Own payment terms:** `Payment.Terms` that end with a Skonto line, or have Windows line breaks. The space around texts is removed when they are set, so the line break that the standard demands is lost. Expected: the file is valid. (Task 4)
2. **Copies of invoices:** a credit note or a paid invoice that still has `EarlyPayments` and an IBAN. Expected: no Skonto line and no account, because nobody should be asked to pay. (Task 4)
3. **Names of files:** `SCAN.PDF`, `Übersicht März.pdf`, and two names that differ only in capital letters. Expected: the first two work, the last is an error. (Tasks 2 and 3)
4. **Other references than a Leitweg-ID:** `2026-117-12` or `KST 4400`. Expected: no warning. A Leitweg-ID in small letters is recognised. (Task 6)
5. **A language without texts,** such as `nl-NL`. Expected: the XRechnung is written, because it has no page. (Task 4)

## Files

| File | What it is for |
|---|---|
| `src/Folikon.EInvoice/SupportingDocument.cs` (new) | One document: name, type, content |
| `src/Folikon.EInvoice/Skonto.cs` (new) | The lines for early payment |
| `src/Folikon.EInvoice/Xml/InvoiceFormat.cs` (new) | `FacturX` or `XRechnung` |
| `src/Folikon.EInvoice/Checks/XRechnungChecks.cs` (new) | What XRechnung asks for in addition |
| `src/Folikon.EInvoice/Checks/LeitwegId.cs` (new) | Form and check digits |
| `src/Folikon.EInvoice/Checks/CheckDigits.cs` (new) | Modulo 97, which the IBAN uses as well |
| `src/Folikon.EInvoice/{Invoice,Parties,PaymentDetails,InvoicePdf}.cs`, `Xml/CiiWriter.cs`, `Checks/InvoiceChecks.cs`, `Design/{Labels,ModernDesign}.cs` | Changed |
| `tests/Folikon.Conformance.Tests/JavaTool.cs` (new), `Mustang.cs` | Downloading and running Java programs, taken out of `Mustang` |
| `tests/Folikon.Conformance.Tests/Kosit.cs`, `XRechnungConformanceTests.cs` (new) | The official validator and what it says |
| `tests/Folikon.EInvoice.Tests/{SupportingDocumentTests,XRechnungTests}.cs` (new) | Fast tests |
| `tests/Samples/EInvoice/*.cs` | New samples, mistakes and random invoices |
| `examples/AuthorityInvoice/` (new) | An invoice to a city, with a timesheet |

---

### Task 1: The official validator joins the tests

**Files:**
- Create: `tests/Folikon.Conformance.Tests/JavaTool.cs`, `tests/Folikon.Conformance.Tests/Kosit.cs`, `tests/Folikon.Conformance.Tests/XRechnungConformanceTests.cs`
- Modify: `tests/Folikon.Conformance.Tests/Mustang.cs`, `.github/workflows/ci.yml` (cache key), `CONTRIBUTING.md` (list of tools)
- Test: `tests/Folikon.EInvoice.Tests/XmlTests.cs`

**Interfaces:**
- Produces:
  - `JavaTool.DownloadAsync(string url, string sha256) : Task<string>`: the path in `artifacts/tools`, with the check of the hash and the message that `Mustang` has today.
  - `JavaTool.RunAsync(...)`: what `Mustang.RunAsync` does today, with `FOLIKON_JAVA`, at most two at a time. Its form is free, but both programs use it.
  - `Kosit.ValidateAsync(string folder, CancellationToken ct) : Task<IReadOnlyList<KositResult>>`
  - `record KositResult(string File, bool IsAccepted, IReadOnlyList<string> Codes, IReadOnlyList<string> Messages)`

- [ ] **Step 1: Hold on to the data of today.** Before anything else changes, add to `XmlTests`:

```csharp
/// <summary>Whoever uses nothing new gets the same data as before. A change on purpose changes this value.</summary>
[Fact]
public void The_data_do_not_change_by_accident()
{
    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    for (var seed = 0; seed < 2000; seed++) hash.AppendData(RandomInvoice.Create(seed).ToXml());
    Assert.Equal("…", Convert.ToHexString(hash.GetHashAndReset()));
}
```

Run it once, and copy the value that it reports. Run it again in both culture modes (`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=0` and `1`). Expected: PASS with the same value.

- [ ] **Step 2: Write the failing test for the validator** in `XRechnungConformanceTests`. There is no XRechnung yet, so the test makes one from ZUGFeRD data:

```csharp
[Fact]
public async Task The_validator_tells_right_from_wrong()
{
    var folder = TestDirectory.Create();
    var good = Relabel(EInvoiceSamples.German() with { /* contact name, both electronic addresses, References.Buyer */ });
    File.WriteAllText(Path.Combine(folder, "good.xml"), good);
    File.WriteAllText(Path.Combine(folder, "no-reference.xml"), Regex.Replace(good, "<ram:BuyerReference>.*?</ram:BuyerReference>", ""));
    File.WriteAllText(Path.Combine(folder, "schema.xml"), good.Replace("ram:TypeCode>380<", "ram:Unknown>380<"));

    var results = (await Kosit.ValidateAsync(folder, Cancellation)).ToDictionary(r => r.File);

    Assert.True(results["good.xml"].IsAccepted);
    Assert.Empty(results["good.xml"].Codes);
    Assert.False(results["no-reference.xml"].IsAccepted);
    Assert.Equal(["BR-DE-15"], results["no-reference.xml"].Codes);
    Assert.False(results["schema.xml"].IsAccepted);
}
```

`Relabel` replaces the ID of the guideline and puts the process in front of it, with the two values from the Global Constraints.

- [ ] **Step 3: Run it.** Expected: it does not compile, because `Kosit` does not exist.
- [ ] **Step 4: Take `JavaTool` out of `Mustang`** without changing what `Mustang` does. Run `EInvoiceConformanceTests` and `EInvoiceMistakeTests`. Expected: PASS.
- [ ] **Step 5: Implement `Kosit`.**
  - Program: `https://github.com/itplr-kosit/validator/releases/download/v1.6.3/validator-1.6.3-standalone.jar`, SHA-256 `799e64befca97d4080e03608c80b85dd5a5ecc5f4ae4f35d1116ec2855b9a7c9`.
  - Rules: `https://github.com/itplr-kosit/validator-configuration-xrechnung/releases/download/v2026-08-31/xrechnung-3.0.2-validator-configuration-2026-08-31.zip`, SHA-256 `2530cd107c414511c5d0462ec10f886910395abfca820db82e83d70bf01221a8`. Unpack it into a fresh `TestDirectory` for each run, so that no missing or changed file goes unnoticed.
  - Arguments: `-jar <jar> -s <rules>/scenarios.xml -r <rules> -o <reports> <files>`. The exit code is not 0 when a file is refused, so do not look at it. In the container, copy the program and the rules to `/tmp` first: reading many small files from Windows is slow.
  - The report of `a.xml` is `a-report.xml`, with the namespace `http://www.xoev.de/de/validator/varl/1`. Accepted: it has an element `accept`. Codes: the attribute `code` of all elements `message`, each once, sorted. A file without a report is an exception with the output of the program.
- [ ] **Step 6: Run the test.** Expected: PASS in less than 15 seconds.
- [ ] **Step 7: Pipeline and guide for contributors.** The cache key in `ci.yml` becomes `tools-mustang-2.27.0-kosit-1.6.3-2026-08-31`. `CONTRIBUTING.md` names the validator beside Mustang.
- [ ] **Step 8: Commit** `test: check with the validator of KoSIT`.

### Task 2: Supporting documents in the invoice and its data

**Files:**
- Create: `src/Folikon.EInvoice/SupportingDocument.cs`, `tests/Folikon.EInvoice.Tests/SupportingDocumentTests.cs`
- Modify: `src/Folikon.EInvoice/Invoice.cs`, `Xml/CiiWriter.cs` (`WriteAgreement`), `Checks/InvoiceChecks.cs`, `Checks/FrenchChecks.cs`, `tests/Samples/EInvoice/BrokenInvoices.cs`, `docs/messages.md`, approved API

**Interfaces:**
- Produces:

```csharp
public sealed class SupportingDocument
{
    public SupportingDocument(string fileName, byte[] content, string? description = null);
    public string FileName { get; }
    public string? Description { get; }
    internal string MediaType { get; }
    internal byte[] Content { get; }      // a copy
    public static SupportingDocument FromFile(string path, string? description = null);
}
// in Invoice, with Given.List like the other lists
public IReadOnlyList<SupportingDocument> SupportingDocuments { get; init; } = [];
```

- [ ] **Step 1: Write failing tests** in `SupportingDocumentTests`:

```csharp
[Theory, InlineData("a.pdf", "application/pdf"), InlineData("SCAN.PDF", "application/pdf"), InlineData("Übersicht März.png", "image/png"), InlineData("a.jpg", "image/jpeg"), InlineData("a.jpeg", "image/jpeg"),
 InlineData("a.csv", "text/csv"), InlineData("a.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"), InlineData("a.ods", "application/vnd.oasis.opendocument.spreadsheet")]
public void The_type_follows_from_the_name(string name, string type) => Assert.Equal(type, new SupportingDocument(name, [1]).MediaType);

[Theory, InlineData("a.docx"), InlineData("a.xml"), InlineData("a"), InlineData(""), InlineData(".pdf"), InlineData("x/a.pdf"), InlineData("x\\a.pdf"), InlineData("a\n.pdf"), InlineData("a?.pdf")]
public void Impossible_names_are_refused_at_once(string name) => Assert.Equal("fileName", Assert.Throws<ArgumentException>(() => new SupportingDocument(name, [1])).ParamName);

[Fact]
public void An_empty_document_is_refused_at_once() => Assert.Equal("content", Assert.Throws<ArgumentException>(() => new SupportingDocument("a.pdf", [])).ParamName);
```

  The data, for `German() with { SupportingDocuments = [new("a.pdf", [1, 2, 3], "Stunden"), new("b.png", [4])] }`: two elements `AdditionalReferencedDocument` between `ContractReferencedDocument` and `SpecifiedProcuringProject`, with these children in this order:

  | Element | First | Second |
  |---|---|---|
  | `IssuerAssignedID` | `a.pdf` | `b.png` |
  | `TypeCode` | `916` | `916` |
  | `Name` | `Stunden` | missing |
  | `AttachmentBinaryObject` | `AQID`, `mimeCode="application/pdf"`, `filename="a.pdf"` | `BA==`, `mimeCode="image/png"`, `filename="b.png"` |

  Another test changes the array after creating the document, and expects the old content.

- [ ] **Step 2: Add the mistakes** to `BrokenInvoices`:
  - `All`: `Other("BR-DE-22", null, "SupportingDocuments[1]", good with { SupportingDocuments = [new("a.pdf", [1]), new("A.PDF", [1])] })`. Mustang does not know this rule.
  - `All`: a description with the character U+0001 is FOL103 with the hint `SupportingDocuments[0]`.
  - `French`: `Add("FOL123", "SupportingDocuments", good with { SupportingDocuments = [new("a.pdf", [1], "Stunden")] }, official: "BR-FR-17")`.
- [ ] **Step 3: Run the tests.** Expected: they do not compile.
- [ ] **Step 4: Implement.** Names must not contain `/\:*?"<>|` or control characters, the same ones that attachments of a PDF refuse. The message for a wrong type: `'a.docx' cannot be a supporting document. The standard allows PDF, PNG, JPEG, CSV, XLSX and ODS, and the ending of the name says which one it is. Save it as PDF.` Write the content with `XmlWriter.WriteBase64`. `Texts()` in `InvoiceChecks` gets name and description.
- [ ] **Step 5: Run** all tests of `Folikon.EInvoice.Tests`, and `EInvoiceMistakeTests` and `French_invoices_follow_the_official_French_rules`. Expected: PASS, also `The_data_do_not_change_by_accident`.
- [ ] **Step 6: Approve the API, explain FOL123 in `docs/messages.md`, commit** `feat: supporting documents in the data of an invoice`.

### Task 3: Supporting documents in the PDF

**Files:**
- Modify: `src/Folikon.EInvoice/InvoicePdf.cs` (`AttachInvoice`), `Design/Labels.cs`, `Design/ModernDesign.cs`, `tests/Samples/EInvoice/EInvoiceSamples.cs` (`Everything`), `tests/Folikon.EInvoice.Tests/{PageCheck,AttachTests,DesignTests}.cs`, `tests/Folikon.Conformance.Tests/{EInvoiceConformanceTests,ExampleTests}.cs`

**Interfaces:**
- Consumes: `Invoice.SupportingDocuments`, `SupportingDocument` from Task 2.
- Produces: `Labels.SupportingDocuments`: "Anlagen", "Pièces jointes", "Attachments". `EInvoiceSamples.Everything()` has one supporting document, `Stundennachweis.pdf` with the description "Stunden im November".

- [ ] **Step 1: Write failing tests.**
  - `AttachTests`: `German()` with two documents as PDF has three attachments, first `factur-x.xml` and then both in their order, with the relationship `Supplement`, the right type and the same bytes. Without a description, the name takes its place.
  - `DesignTests`: the page contains "Anlagen", both names and the description. With documents but without notes, the details of the sender are on the page exactly once outside the footer.
  - `PageCheck.Exceptions`: `["AttachmentBinaryObject"] = "the file itself, which is attached to the PDF"`.
  - `ExampleTests.The_own_design_hides_nothing`: an invoice with a supporting document is one of the refused ones.
- [ ] **Step 2: Run them.** Expected: FAIL, because attachments and texts are missing. The example already refuses it, because its copy does not have the property; that test passes at once and guards against forgetting it.
- [ ] **Step 3: Implement.** `AttachInvoice` attaches the documents, so that own layouts have them too; its documentation says so. `ModernDesign` writes one paragraph after the notes: the label in bold, then a line for each document, `name` or `name: description`. `AddTotals` puts the sender below the totals only if there are neither notes nor documents.
- [ ] **Step 4: Check with the outside tools.** In `EInvoiceConformanceTests`, a new test saves `German()` with two documents. Mustang: valid, no errors, and no other warnings than those with `CII-SR-475` and `CII-SR-476`. veraPDF: both flavours pass. A comment names the reason: https://github.com/ConnectingEurope/eInvoicing-EN16931/issues/508.
- [ ] **Step 5: Run** all tests of `Folikon.EInvoice.Tests` and `Folikon.Conformance.Tests`. Expected: PASS, and no approved picture changes. Look at the page of `Everything()` once as a picture.
- [ ] **Step 6: Commit** `feat: supporting documents on the page and as attachments`.

### Task 4: Write an XRechnung

**Files:**
- Create: `src/Folikon.EInvoice/Xml/InvoiceFormat.cs`, `src/Folikon.EInvoice/Skonto.cs`, `tests/Folikon.EInvoice.Tests/XRechnungTests.cs`
- Modify: `src/Folikon.EInvoice/{Invoice,Parties,PaymentDetails}.cs`, `Xml/CiiWriter.cs`, `Checks/InvoiceChecks.cs`, `tests/Samples/EInvoice/EInvoiceSamples.cs`, `tests/Folikon.Conformance.Tests/XRechnungConformanceTests.cs`, approved API

**Interfaces:**
- Consumes: `Kosit.ValidateAsync` from Task 1, `SupportingDocument` from Task 2.
- Produces:

```csharp
internal enum InvoiceFormat { FacturX, XRechnung }
CiiWriter.Write(Invoice invoice, InvoiceFormat format = InvoiceFormat.FacturX) : byte[]
InvoiceChecks.Run(Invoice invoice, InvoiceFormat format = InvoiceFormat.FacturX) : IReadOnlyList<InvoiceProblem>
PaymentDetails.EarlyPayments : IReadOnlyList<EarlyPayment>   // empty when nothing has to be paid
internal static class Skonto
{
    static string? AddTo(string? terms, DateOnly invoiceDate, IReadOnlyList<EarlyPayment> earlyPayments);
    static bool IsLine(string line);      // ^#SKONTO#TAGE=[0-9]+#PROZENT=[0-9]+\.[0-9]{2}#(BASISBETRAG=-?[0-9]+\.[0-9]{2}#)?$
}
// public
byte[] Invoice.ToXRechnung();
void Invoice.SaveXRechnung(string path);
IReadOnlyList<InvoiceProblem> Invoice.CheckXRechnung();
static ElectronicAddress ElectronicAddress.LeitwegId(string id);   // scheme "0204", spaces around it removed
```

  - `EInvoiceSamples.Authority()`: the invoice of the design document, with two documents: a small valid PDF and a CSV.

- [ ] **Step 1: Write failing tests** in `XRechnungTests`, all with `Authority()`:

| Test | Expected |
|---|---|
| Label and process | the two values from the Global Constraints, process first |
| Early payment | `ram:SpecifiedTradePaymentTerms/ram:Description` ends with `"\n#SKONTO#TAGE=10#PROZENT=2.00#\n"`, and the readable sentence is in front of it |
| Two early payments | two lines, in the order of the invoice, and one line break at the end |
| Own terms `"Zahlbar sofort.\r\n#SKONTO#TAGE=7#PROZENT=3.00#BASISBETRAG=100.00#\r\n"` | `"Zahlbar sofort.\n#SKONTO#TAGE=7#PROZENT=3.00#BASISBETRAG=100.00#\n"` |
| No early payment | the terms as in `ToXml()`, without a line break at the end |
| Without IBAN; as credit note with `Terms`; with `Prepaid` equal to the total | one `SpecifiedTradeSettlementPaymentMeans` that contains only `TypeCode` `1`, and no `#SKONTO#` in the last two |
| With IBAN | `TypeCode` `58`, as in `ToXml()` |
| `Vat.OutsideScope("…")` without VAT IDs | `RateApplicablePercent` `0.00` in the sum of the category, but not in the line |
| Culture `nl-NL` without early payments | is written |
| `ToXml()` of the same invoice | has none of all this |
| `SaveXRechnung` with a mistake (`Number = ""`) over an existing file | throws `InvoiceException`, and the file keeps its content |

- [ ] **Step 2: Write the failing conformance test** `All_samples_are_accepted`: `Authority()`, the same as credit note (`Kind`, `PrecedingInvoices = [new("2026-100", new(2026, 12, 1))]`, `Payment = new() { Terms = "Wir überweisen den Betrag." }`), the same fully paid, the same without an IBAN, one with `Vat.OutsideScope`, and `Everything()` with only its first `PrecedingInvoices`. Each is accepted, and its codes are a part of `["CII-SR-475", "CII-SR-476"]`.
- [ ] **Step 3: Run them.** Expected: they do not compile.
- [ ] **Step 4: Implement.** `Verify` takes the format. `SaveXRechnung` creates the bytes first and writes the file afterwards. `CheckXRechnung` is the same as `Check` until Task 5. The documentation of the three methods says that the file is an invoice without a page, and which version of the standard it follows (3.0).
- [ ] **Step 5: Run** all tests of `Folikon.EInvoice.Tests` and `XRechnungConformanceTests`. Expected: PASS, also `The_data_do_not_change_by_accident`.
- [ ] **Step 6: Approve the API, commit** `feat: write invoices as XRechnung`.

### Task 5: Say what an XRechnung needs

**Files:**
- Create: `src/Folikon.EInvoice/Checks/XRechnungChecks.cs`
- Modify: `Checks/InvoiceChecks.cs`, `tests/Samples/EInvoice/BrokenInvoices.cs`, `tests/Folikon.EInvoice.Tests/XRechnungTests.cs`, `tests/Folikon.Conformance.Tests/XRechnungConformanceTests.cs`, `docs/messages.md`

**Interfaces:**
- Consumes: `InvoiceFormat`, `Skonto.IsLine`, `EInvoiceSamples.Authority()` from Task 4.
- Produces: `XRechnungChecks.Run(Invoice invoice, InvoiceTotals? totals) : IEnumerable<InvoiceProblem>`, called by `InvoiceChecks.Run` for this format, and `BrokenInvoices.XRechnung : IReadOnlyList<BrokenInvoice>`.

- [ ] **Step 1: Add the mistakes** to `BrokenInvoices.XRechnung`, each made from `good = Authority()`:

| Code | Hint in the message | Mistake | Official |
|---|---|---|---|
| BR-DE-5 | `Seller.ContactName` | null | same |
| BR-DE-6 | `Seller.Phone` | null | same |
| BR-DE-7 | `Seller.Email` | null | same |
| BR-DE-3, 4 | `Seller.Address.City`, `.PostalCode` | empty | same |
| BR-DE-8, 9 | `Buyer.Address.City`, `.PostalCode` | empty | same |
| BR-DE-10, 11 | `DeliveryPlace.Address.City`, `.PostalCode` | empty | same |
| BR-DE-15 | `References.Buyer` | null | same |
| PEPPOL-EN16931-R020 | `Seller.ElectronicAddress` | null | same |
| PEPPOL-EN16931-R010 | `Buyer.ElectronicAddress` | null | same |
| BR-DE-18 | `Payment.Terms` | `"#12 beachten"` | same |
| BR-DE-18 "inside a line" | `Payment.Terms` | `"Bestellung #12"` | null: only the specification forbids it |
| BR-DE-18 "past" | `Payment.EarlyPayments[0]` | ends a day before `Date` | same |
| BR-DE-18 "decimals" | `Payment.EarlyPayments[0]` | `0.01255m` | null: rounding would hide it |
| PEPPOL-EN16931-R110, R111 | `Lines[0].Period` | begins before, or ends after `Period` | same |
| PEPPOL-EN16931-R040 | `Lines[0].Discounts[0]` | yen, price 333, `Percent(0.1m, "Rabatt")` | same |
| FOL124 | `France` | set | null |
| FOL125 | `PrecedingInvoices` | two | the schema refuses it: `BrokenInvoice.Schema` |

  All three details of the contact missing at once are three errors, each with its own property. The official rules then report only BR-DE-2, so this is a test in `XRechnungTests` and not in the list.

- [ ] **Step 2: Write failing tests.** `XRechnungTests.Each_mistake_is_reported_with_its_rule` does for this list what `CheckTests` does for `All`: exactly one error, with this code and hint, and `ToXRechnung()` throws the same. A second test proves that `Check()` reports none of them. `XRechnungConformanceTests.The_validator_sees_the_same_mistakes` writes each one that has an official code with `CiiWriter.Write(…, InvoiceFormat.XRechnung)` and expects that it is refused with this code.
- [ ] **Step 3: Run them.** Expected: FAIL, no errors are reported.
- [ ] **Step 4: Implement.**
  - FOL124 takes the place of `FrenchChecks`, which do not run for this format. Otherwise the user would get a list of French rules.
  - R040: for each `AdjustmentAmount` with a `Fraction`, an error if `|Amount − Base × Fraction| > 0.02`. The message suggests `Adjustment.Fixed`.
  - R110 compares only the first days, and R111 only the last days, as the official rules do.
  - BR-DE-18: every line of `Terms` that contains a `#` has to be `Skonto.IsLine`. The message shows a correct line, and says that `Payment.EarlyPayments` writes such lines itself.
  - BR-DE-15 says: `Set References.Buyer to the number that the authority gave you, usually a "Leitweg-ID".`
- [ ] **Step 5: Run** all tests of `Folikon.EInvoice.Tests` and `XRechnungConformanceTests`. Expected: PASS.
- [ ] **Step 6: Explain FOL124 and FOL125 in `docs/messages.md`.** Its beginning says that `BR-DE-` are German rules, and those with `PEPPOL-` rules that XRechnung takes from Peppol. Commit `feat: check what an XRechnung needs`.

### Task 6: Warn about what is probably wrong

**Files:**
- Create: `src/Folikon.EInvoice/Checks/{LeitwegId,CheckDigits}.cs`
- Modify: `Checks/{XRechnungChecks,InvoiceChecks}.cs`, `tests/Folikon.EInvoice.Tests/XRechnungTests.cs`, `docs/messages.md`

**Interfaces:**
- Produces:

```csharp
internal static class CheckDigits { static int Mod97(string lettersAndDigits); }   // A = 10 … Z = 35; IsIban uses it too
internal static class LeitwegId
{
    static bool LooksLikeOne(string text);           // begins with the number of a state (01–16) or of the federation (99)
    static bool IsValid(string text);                // form and check digits: Mod97 without hyphens is 1
}
```

  The form, without regard to capital letters: 2, 3, 5, 8, 9 or 12 digits, then optionally `-` and 1 to 30 letters or digits, then `-` and 2 digits ([specification 2.0.2](https://xeinkauf.de/app/uploads/2022/11/Leitweg-ID-Formatspezifikation-v2-0-2.pdf)).

- [ ] **Step 1: Write failing tests.**

```csharp
[Theory, InlineData("04011000-1234512345-06"), InlineData("991-01484-64"), InlineData("90000000-03083-72"), InlineData("04011000-abc1-68")]
public void Right_check_digits(string id) => Assert.True(LeitwegId.IsValid(id));

[Theory, InlineData("04011000-1234512345-07"), InlineData("04011000-1234512354-06"), InlineData("0401100-1234512345-06"), InlineData("04011000"), InlineData("")]
public void Wrong_ones(string id) => Assert.False(LeitwegId.IsValid(id));

[Theory, InlineData("2026-117-12"), InlineData("KST 4400"), InlineData("K-10482"), InlineData("4500012345")]
public void Other_references_are_left_alone(string reference) => Assert.Empty((Authority() with { References = new() { Buyer = reference } }).CheckXRechnung());
```

  Warnings, each the only one, and `ToXRechnung()` works anyway:

| Code | Invoice |
|---|---|
| BR-DE-27 | `Seller.Phone` = `"siehe Website"` |
| BR-DE-28 | `Seller.Email` = `"rechnung@muster"`. The official pattern is `^[^@\s]+@([^@.\s]+\.)+[^@.\s]+$` |
| FOL126 | `References.Buyer` = `"04011000-1234512345-60"`; another case with `ElectronicAddress.LeitwegId("04011000-1234512345-60")` and the hint `Buyer.ElectronicAddress` |
| FOL127 | an amount is due, with neither `Iban` nor `Terms` |
| FOL128 | a document of 12,000,000 bytes. One of 10,000,000 gives no warning. The limit is 15,000,000 bytes for the finished file; four characters stand for three bytes |

- [ ] **Step 2: Run them.** Expected: they do not compile.
- [ ] **Step 3: Implement,** and let `IsIban` use `CheckDigits.Mod97`. The conformance test of Task 4 gets the file with FOL127: the validator accepts it.
- [ ] **Step 4: Run** all tests of `Folikon.EInvoice.Tests`. Expected: PASS.
- [ ] **Step 5: Explain FOL126 to FOL128 in `docs/messages.md`, commit** `feat: warn about wrong Leitweg-IDs and files that are too large`.

### Task 7: Many invoices, every system

**Files:**
- Modify: `tests/Samples/EInvoice/RandomInvoice.cs`, `tests/Folikon.Conformance.Tests/XRechnungConformanceTests.cs`, `tests/Folikon.EInvoice.Tests/RandomInvoiceTests.cs`, `tests/Folikon.Smoke/Program.cs`

**Interfaces:**
- Produces: `RandomInvoice.CreateXRechnung(int seed)`: `Create(seed)` with euros instead of yen, and with what is missing: contact, phone, e-mail, both electronic addresses, postal code of the buyer, `References.Buyer`. Early payments end 0 to 30 days after the invoice. Up to two supporting documents. It draws from its own `Random`, so that `Create` stays the same.

- [ ] **Step 1: Write the tests.**
  - `Random_XRechnungen_are_accepted`: seeds 0 to 199, all accepted by the validator; other codes than CII-SR-475 and CII-SR-476 are listed as failures with the seeds they come from.
  - `RandomInvoiceTests`: for seeds 0 to 1999, `CheckXRechnung()` has no errors, and `FindWrongAmounts` finds nothing in `ToXRechnung()`.
- [ ] **Step 2: Run them.** A refused file is a finding: correct the writer or the checks with a small test of its own first, not the generator. Expected in the end: PASS, the first in less than 30 seconds.
- [ ] **Step 3: Compare systems.** `Folikon.Smoke` gets `["xrechnung.xml"]` with `Authority().ToXRechnung()`. When it saves files, a name that already has an ending gets no `.pdf`. Run `pwsh eng/check-platforms.ps1`. Expected: 5 of 5 systems with the same hashes.
- [ ] **Step 4: Commit** `test: random XRechnungen, and the same file on every system`.

### Task 8: Example, guide and change log

**Files:**
- Create: `examples/AuthorityInvoice/{AuthorityInvoice.csproj,AuthorityInvoiceExample.cs,Program.cs}`
- Modify: `Folikon.slnx`, `tests/Folikon.Conformance.Tests/{Folikon.Conformance.Tests.csproj,ExampleTests.cs}`, `docs/guide/e-invoices.md`, `tests/Samples/Guide/EInvoiceSample.cs`, `src/Folikon.EInvoice/README.md`, `README.md`, `docs/versions.md`, `CHANGELOG.md`

- [ ] **Step 1: Write the failing test** `ExampleTests.The_invoice_to_an_authority_is_accepted`: `AuthorityInvoiceExample.Create(folder)` writes exactly `authority-invoice.xml` and `authority-invoice.pdf`. The validator accepts the first without any code, Mustang and veraPDF accept the second.
- [ ] **Step 2: Write the example** in the form of `examples/Invoice`: a painter's workshop, an invoice to a city, two early payments. The timesheet is a small PDF that Folikon makes itself with a table of hours. It prints the problems of `CheckXRechnung()`, saves the XRechnung, and saves the PDF for the own records.
- [ ] **Step 3: Run** the test, and `pwsh eng/check-package.ps1`. Expected: PASS, and five examples work with the packages.
- [ ] **Step 4: The guide** gets the section "Authorities in Germany" before "Germany": who needs an XRechnung, the code, what the authority has to tell you (Leitweg-ID, address), supporting documents, and how to send it. It names three things that go wrong: the federal portal takes only the XML file; it deletes e-mails with more than one attachment; the file must not be larger than 15 MB. It links [the terms of the portal](https://xrechnung-bdr.de/edi/assets/ozg/de/Nutzungsbedingungen-OZG-RE.pdf). The code is also in `EInvoiceSample.cs`, because a test compiles and runs every sample.
- [ ] **Step 5: The other texts.**
  - Readme of the package: XRechnung and supporting documents move to "What it covers". "What it does not cover yet" keeps UBL, Peppol, sending, and more than one earlier invoice in an XRechnung.
  - `README.md`: one line about XRechnung where the e-invoices are described.
  - `docs/versions.md`: `ToXRechnung` writes version 3.0 of the standard. A later version gets a method of its own while both are valid.
  - `CHANGELOG.md`: a section `## 1.1.0 (not released yet)` with what is new, in the style of the others.
- [ ] **Step 6: Run everything:** build without warnings, all five test projects in both culture modes, `eng/check-package.ps1`, `eng/check-platforms.ps1`. Expected: 0 failures.
- [ ] **Step 7: Commit** `docs: invoices to German authorities`.

## At the end

- One review of the whole branch, with the Review Focus above. The reviewer may run code, and tries hostile values: that has found the worst mistakes in earlier stages.
- The branch waits for 1.0.0. Then the owner decides about merging it and about the release of 1.1.0.
