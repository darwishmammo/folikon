# Folikon Stage 3 (E-invoices) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A developer describes an invoice once in C# and gets a finished Factur-X / ZUGFeRD invoice: a PDF in a ready-made design with the matching XML inside, checked before it is written.

**Architecture:** A new package `Folikon.EInvoice` on top of the public API of `Folikon`. One immutable `Invoice` object is the only source. `InvoiceTotals` calculates every amount once, and both the XML writer and the page design read from it. `Folikon` itself gains general building blocks (attachments, extra metadata) that know nothing about invoices.

**Tech Stack:** C# 14 on .NET 10, xUnit v3, PdfPig, PDFium (tests only), veraPDF 1.30.4 and Mustang 2.27.0 in Docker.

**Spec:** `docs/superpowers/specs/2026-12-27-folikon-v1-design.md`

## What the result looks like

```csharp
var invoice = new Invoice
{
    Number = "2026-117", Date = new(2026, 12, 28), Culture = "de-DE",
    Seller = new()
    {
        Name = "Muster Werkzeug GmbH", Address = new("Industriestraße 12", "50667", "Köln", "DE"),
        VatId = "DE123456789", LegalInformation = "Geschäftsführung: Anna Muster\nAmtsgericht Köln, HRB 12345",
        Phone = "+49 221 555 010", Email = "rechnung@muster.example",
    },
    Buyer = new() { Name = "Schreinerei Groß & Söhne", ContactName = "Frau Jäger", Address = new("Lindenallee 8", "10115", "Berlin", "DE"), VatId = "DE987654321", Number = "K-10482" },
    DeliveryDate = new(2026, 12, 21),
    References = new() { Order = "B-2026-88" },
    Lines =
    [
        new("Akku-Bohrschrauber BS 18", 2, Unit.Piece, 189.00m, Vat.Standard(0.19m)) { Description = "Seriennummer 4711-0815", Discounts = [Adjustment.Percent(0.10m, "Rabatt")] },
        new("Fachbuch „Moderne Tischverbindungen“", 1, Unit.Piece, 34.90m, Vat.Standard(0.07m)),
    ],
    Payment = new() { DueDate = new(2027, 1, 27), EarlyPayments = [new(new(2027, 1, 7), 0.02m)], Iban = "DE89 3704 0044 0532 0130 00", Bic = "MUSTDEFFXXX" },
};

invoice.SavePdf("rechnung.pdf", new InvoiceDesign { Logo = ImageSource.FromFile("logo.png") });   // 1. ready-made design
Pdf.Create(doc => { doc.AttachInvoice(invoice); /* own layout */ }).Save("own.pdf");              // 2. own layout
Pdf.Create(doc => { doc.AttachInvoiceXml(xml);  /* own layout */ }).Save("other.pdf");            // 3. XML from another system
```

The owner chose design **B "Modern" with line numbers** on 27 December 2026. The mockup is `artifacts/mockups/B-modern-mit-Pos.pdf`.

## Changes to the approved design

These follow from reading the Factur-X 1.10 specification. The owner approves them together with this plan; Task 1 then writes them into the design document.

1. **Relationship:** the design said `Data` for French sellers, from secondary sources. The specification (6.2.2, page 26) allows all three values in France and only `Alternative` in Germany. Folikon therefore always uses `Alternative`; it can be overridden, but not for German sellers.
2. **French details are added.** Since 1 September 2026, invoices between French companies need more than EN 16931 asks for: company numbers (SIREN), electronic addresses, a code for goods or services, and three legal notes. Folikon supports them (Task 9), and sample 2 must pass the official French rules too.
3. **Everything in the XML must be readable on the page** (BR-HYBRID-17). This becomes a test of the ready-made design.

## Global Constraints

- Everything in the Global Constraints of stages 1 and 2 still applies: `net10.0`, no NuGet packages in `src`, warnings as errors, AOT compatible, no machine culture, no static mutable state, identical bytes on every system, and error messages that say what is wrong, where, and how to fix it.
- `Folikon.EInvoice` uses **only the public API of `Folikon`** (no `InternalsVisibleTo`), because the two packages can have different versions. Its only dependency is `Folikon`.
- Profile EN 16931 only: `urn:cen.eu:en16931:2017`, attached as `factur-x.xml`, MIME type `text/xml`, `fx:Version` `1.0`, `fx:ConformanceLevel` `EN 16931`, namespace `urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#`, prefix `fx`, `fx:DocumentType` `INVOICE`.
- Amounts are `decimal`, with at most 2 decimals after each calculation, rounded half away from zero (BR-FX-03). VAT rates and percentages are fractions: `0.19m` is 19 %, as everywhere in Folikon.
- `null`, empty and white space all mean "not given", in every optional property.
- XML is UTF-8 without a byte order mark, indented by 2 spaces, with `\n` line ends.
- Mustang and the French rules run only in tests. Nothing of them ships.

**Verified on 27 December 2026 with a throwaway build** (veraPDF 1.30.4, Mustang 2.27.0, whose rules are from Factur-X 1.10.0 of 8 December 2026):

| Mistake in the PDF | Caught by |
|---|---|
| No `/AFRelationship`, no `/AF` in the catalog, no MIME type | veraPDF (6.8-3, 6.8-4, 6.8-1) |
| Not in the `/Names` tree | Mustang only |
| **Wrong relationship value, such as `Supplement`** | **nobody; our own test must** |

- An empty `<ram:ApplicableHeaderTradeDelivery/>` gives a warning; without the element, Mustang 2.27 accepts the invoice, but validators with an older schema (KoSIT 1.6.3, according to e-rechnung-validator.de) reject it. **We always write it.**
- Mustang needs 4 s for one file and 4 s for a folder of 10 in one run. It does not apply the French rules to EN 16931 invoices; the same jar can run them with `java -cp Mustang-CLI-2.27.0.jar net.sf.saxon.Transform -s:invoice.xml "-xsl:jar:file:/…/Mustang-CLI-2.27.0.jar!/xslt/XP_Z12_014/BR-FR-Flux2-Schematron-CII_V1.4.04.xslt"`.

**Left out of this stage**, each with a line in the README: payee other than the seller (factoring), tax representative, direct debit and card payment, supporting documents inside the XML (BG-24), self-billing, VAT accounting in a second currency, Italian split payment, Canary Islands taxes, and labels in other languages than German, French and English.

## Review Focus

1. **A fully paid or overpaid invoice** must not ask for money: no "please pay by", no bank details, and amounts of 0 or below read correctly. Test in Task 10.
2. **A credit note** looks like an invoice in the XML (positive amounts, same fields). On the page it must be clear that the buyer receives money. Test in Task 10.
3. **Large amounts and long words** (`1.234.567,89 €`, a 40-letter product name, all 11 details filled) must fit without being divided, cut or refused. Test in Task 10.
4. **A pale accent colour** such as yellow must not make text unreadable. Test in Task 10.
5. **The same number twice, or a corrected invoice object:** saving the same `Invoice` from several threads, or `invoice with { … }`, must give independent, correct results. Test in Task 8.

## File Structure

```
src/Folikon.Core/Documents/          EmbeddedFile (new); DocumentWriter, DocumentProperties, XmpMetadata
src/Folikon/                         Attachment, MetadataSchema, Builders/LineBuilder (new); small additions
src/Folikon.EInvoice/                public API and package
  Invoice.cs  InvoiceLine.cs  Parties.cs  Payment.cs  Vat.cs  Unit.cs  Adjustment.cs  References.cs  FrenchDetails.cs
  InvoiceTotals.cs                   every calculated amount
  InvoiceProblem.cs  InvoiceException.cs
  Checks/InvoiceChecks.cs  Checks/FrenchChecks.cs
  Xml/CiiWriter.cs  Xml/InvoiceXmlReader.cs  Xml/CodeLists.g.cs
  InvoicePdf.cs                      ToPdf, SavePdf, AttachInvoice, AttachInvoiceXml
  Design/InvoiceDesign.cs  Design/ModernDesign.cs  Design/Labels.cs  Design/CountryNames.g.cs
eng/InvoiceCodes/                    generates the two *.g.cs files
tests/Folikon.EInvoice.Tests/        public API only; Expected/*.xml
tests/Samples/EInvoiceSamples.cs     samples 1 to 3 of the design
tests/Folikon.Conformance.Tests/     Mustang.cs, EInvoiceConformanceTests.cs, Approved/einvoice-*.png
```

Work on branch `stage-3-einvoices`, created from `main`. Commit this plan first.

---

### Task 1: What the public API still needs

Changing these after the first preview would break compiled programs.

**Files:**
- Create: `src/Folikon/Builders/LineBuilder.cs`
- Modify: `src/Folikon/Builders/{ContainerBuilder,TableBuilder,FreeTableBuilder,ParagraphBuilder,ColumnSize,DocumentBuilder}.cs`, `src/Folikon/Formats.cs`, `docs/superpowers/specs/2026-12-27-folikon-v1-design.md`
- Test: `tests/Folikon.Tests/{TableTests,DocumentTests,ValueTests}.cs`

**Interfaces:**
- Produces:
  ```csharp
  LineBuilder ContainerBuilder.Line();                       // .Color(Color) .Thickness(Length) .SpaceBefore(Length) .SpaceAfter(Length)
  TableTotalBuilder TableBuilder<T>.Total(…), .Subtotal(…);  // .Background(Color)
  void FreeTableBuilder.SubtotalRow(Action<FreeRowBuilder> cells);   // like TotalRow, not bold
  ParagraphBuilder.NoWrap(), TableColumnBuilder.NoWrap(), FreeCellBuilder.NoWrap();
  static ColumnSize ColumnSize.Fit { get; }                  // as wide as the content, never wider
  static Formats Formats.For(string culture);                // same names and errors as DocumentBuilder.Culture
  int Formats.Decimals(string currency);                     // 2 for EUR, 0 for JPY
  DocumentBuilder DocumentBuilder.Warn(Diagnostic warning);  // appears in PdfDocument.Warnings after each save
  ```

- [ ] **Step 1: Update the design document** with the three changes above and the owner's choice of design B with line numbers.
- [ ] **Step 2: Write the failing tests**
  - `A_line_can_have_another_colour_and_thickness`: `doc.Line().Color(red).Thickness(2)` draws a red line 2 points high; without changes the bytes equal those from before this task.
  - `Text_without_wrapping_stays_on_one_line`: `"B-2026 88/1"` with `NoWrap()` in a row item 30 points wide throws `DocumentException` naming the text; in an automatic column it makes the column wide enough. Its own `\n` still starts a new line.
  - `A_fitting_column_takes_no_spare_room`: a free table with columns `Fit`, `Share(1)` in 400 points: the first column is as wide as its widest cell with padding (± 0.01).
  - `A_subtotal_row_is_not_bold`, `A_total_can_have_a_background`.
  - `Formats_work_without_a_document`: `Formats.For("de-DE").Money(1234.5m, "EUR")` is `1.234,50\u00A0€`; `Formats.For("xx-YY")` throws `DocumentException`.
  - `A_library_can_add_warnings`: `doc.Warn(new("X1", "text"))` appears once in `Warnings`, also after saving twice.
- [ ] **Step 3: Run and see them fail.** `dotnet test --project tests/Folikon.Tests`
- [ ] **Step 4: Implement.**
- [ ] **Step 5: Run the API, layout and conformance tests and see them pass.** The approved pictures do not change.
- [ ] **Step 6: Commit** `feat: let lines, totals and cells be adjusted`

---

### Task 2: Loose ends of the public API

The first impression of the preview: errors from ordinary mistakes must be clear.

**Files:**
- Modify: `src/Folikon/{PdfDocument,Theme,DocumentSettings}.cs`, `src/Folikon/Builders/*.cs`, `src/Folikon.Layout/Text/LineBuilder.cs`
- Test: `tests/Folikon.Tests/{SavingTests,ValueTests,TableTests,DocumentTests}.cs`

- [ ] **Step 1: Write the failing tests**

  | Test | Input | Expected |
  |---|---|---|
  | `A_missing_folder_is_named` | `Save("missing/a.pdf")` | `DirectoryNotFoundException` with the full folder path, not the temporary file; the same for `SaveAsync` |
  | `Margins_must_leave_room` | left and right margin 110 mm on A4 | `DocumentException` with `margins`, the page width and the sum |
  | `Negative_spacing_is_refused` | `new Theme { ParagraphSpacing = -1 }` | `ArgumentOutOfRangeException` when it is set |
  | `Null_arguments_are_named` | `Title(null!)`, `Heading(null!)`, `PageNumbers(null!)`, `Author(null)` | `ArgumentNullException` with the parameter name, except `Author(null)`, which is allowed |
  | `Values_without_a_format_are_refused` | a column that returns `true`, and one that returns `new object()` | `DocumentException` naming the column, the row and the type, and suggesting to return a text |
  | `Special_line_breaks_start_a_new_line` | `"a\vb"`, `"a\fb"`, `"a\u2028b"` | the same page as `"a\nb"` |

- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** Enums keep printing their name.
- [ ] **Step 4: Run all test projects and see them pass.**
- [ ] **Step 5: Commit** `fix: explain ordinary mistakes clearly`

---

### Task 3: Files inside a PDF

**Files:**
- Create: `src/Folikon.Core/Documents/EmbeddedFile.cs`, `src/Folikon/{Attachment,MetadataSchema}.cs`
- Modify: `src/Folikon.Core/Documents/{DocumentWriter,DocumentProperties,XmpMetadata}.cs`, `src/Folikon/{DocumentSettings,PdfDocument}.cs`, `src/Folikon/Builders/DocumentBuilder.cs`
- Test: `tests/Folikon.Core.Tests/Documents/{EmbeddedFileTests,XmpMetadataTests}.cs`, `tests/Folikon.Tests/AttachmentTests.cs`, `tests/Folikon.Conformance.Tests/AwkwardDocuments.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum AttachmentRelationship { Unspecified, Source, Data, Alternative, Supplement }
  public sealed class Attachment(string name, byte[] content, string mediaType, string description)
  {   // properties with the same names, and:
      AttachmentRelationship Relationship { get; init; }
      static Attachment FromFile(string path, string mediaType, string description);
  }
  /// Metadata of another standard. PDF/A needs the description of each property inside the document.
  public sealed record MetadataSchema(string Name, string NamespaceUri, string Prefix, IReadOnlyList<MetadataProperty> Properties);
  public sealed record MetadataProperty(string Name, string Value, string Description);
  DocumentBuilder DocumentBuilder.Attach(Attachment attachment);
  DocumentBuilder DocumentBuilder.Metadata(MetadataSchema schema);
  ```

- [ ] **Step 1: Write the failing tests**
  - `An_attachment_is_connected_in_every_place_readers_look`: the catalog has `/AF [n 0 R]` and `/Names <</EmbeddedFiles <</Names [(factur-x.xml) n 0 R]>>>>`, both with the same file specification. It has `/F`, `/UF`, `/Desc`, `/AFRelationship /Alternative` and `/EF` with `/F` and `/UF`. The stream has `/Type /EmbeddedFile`, `/Subtype /text#2Fxml` and `/Params` with `/Size` and `/ModDate` (the document's date). Its content is the original bytes.
  - `Attachments_are_sorted_by_name_in_the_tree`: `b.txt`, `a.txt`, `ä.txt` are found by PdfPig, and the tree is in the byte order of the written names.
  - `Refuses_names_that_do_not_work_as_files`: empty, `a/b.xml`, `a\\b.xml`, a control character, and the same name twice each throw `DocumentException` containing the name.
  - `Extra_metadata_is_written_with_its_description`: a schema with two properties appears as one `rdf:Description` with the values and one more `rdf:li` in the only `pdfaExtension:schemas`, category `external`, value type `Text`. `&` and `<` in values are escaped. A prefix that Folikon uses itself (`dc`, `xmp`, `pdf`, `pdfaid`, `pdfuaid`) or that is used twice is refused.
  - `Documents_without_attachments_have_not_changed`: same bytes as before for a small document with a fixed date.
  - Awkward document `attachments` (XML, an empty file, a name with umlauts, extra metadata) passes both standards.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run core, API and conformance tests and see them pass.**
- [ ] **Step 5: Commit** `feat: attach files and metadata of other standards`

---

### Task 4: The invoice model

**Files:**
- Create: `src/Folikon.EInvoice/Folikon.EInvoice.csproj`, the model files listed above, `Xml/CodeLists.g.cs`, `Design/CountryNames.g.cs`, `eng/InvoiceCodes/`, `tests/Folikon.EInvoice.Tests/`
- Modify: `Folikon.slnx`, `THIRD-PARTY-NOTICES.md`
- Test: `tests/Folikon.EInvoice.Tests/ModelTests.cs`

**Interfaces:**
- Produces (namespace `Folikon.EInvoice`; BT and BG are the numbers in EN 16931, and each goes into the property's documentation):
  ```csharp
  public enum InvoiceKind { Invoice, CreditNote }              // 380, 381
  public sealed record Invoice
  {
      InvoiceKind Kind;  required string Number;  required DateOnly Date;  required string Culture;  string Currency = "EUR";
      required Seller Seller;  required Buyer Buyer;  required IReadOnlyList<InvoiceLine> Lines;
      DateOnly? DeliveryDate;  Period? Period;  DeliveryPlace? DeliveryPlace;          // BT-72, BG-14, BG-13
      IReadOnlyList<Adjustment> Discounts, Charges;  decimal Prepaid;                  // BG-20, BG-21, BT-113
      Payment? Payment;  References References;                                         // never null
      IReadOnlyList<PrecedingInvoice> PrecedingInvoices;  IReadOnlyList<InvoiceNote> Notes;   // BG-3, BG-1
      FrenchDetails? France;                                                           // Task 9
  }
  public abstract record Party { required string Name; required Address Address; string? VatId; CompanyId? CompanyId; string? Number;
      ElectronicAddress? ElectronicAddress; string? ContactName, Phone, Email; }
  public sealed record Seller : Party { string? TaxNumber; string? LegalInformation; }        // BT-32, BT-33
  public sealed record Buyer : Party;                          // Number is the customer number, BT-46
  public sealed record Address(string Line1, string PostalCode, string City, string Country) { string? Line2, Line3, Region; }
  public sealed record CompanyId(string Value, string? Scheme = null) { static CompanyId Siren(string value); }       // scheme 0002
  public sealed record ElectronicAddress(string Value, string Scheme) { static … Email(string); static … French(string); }   // EM, 0225
  public sealed record DeliveryPlace(Address Address) { string? Name; }
  public sealed record Period(DateOnly? From, DateOnly? To);
  public sealed record PrecedingInvoice(string Number, DateOnly? Date = null);
  public sealed record InvoiceNote(string Text, string? Subject = null);                      // BT-22, BT-21
  public sealed record References { string? Buyer, Order, SalesOrder, Contract, Project, DeliveryNote; }   // BT-10, 13, 14, 12, 11, 16
  public sealed record InvoiceLine
  {
      [SetsRequiredMembers] InvoiceLine(string name, decimal quantity, Unit unit, decimal unitPrice, Vat vat);
      decimal PriceQuantity = 1;                               // BT-149: the price is for this many, such as 100
      string? Description, Note, ArticleNumber, BuyerArticleNumber, Gtin, OrderLine;   // BT-154, 127, 155, 156, 157 (0160), 132
      Period? Period;  IReadOnlyList<Adjustment> Discounts, Charges;                   // BG-26, BG-27, BG-28
  }
  public sealed record Adjustment                              // a discount or charge, depending on the list it is in
  {   static Adjustment Percent(decimal fraction, string reason, Vat? vat = null);  static Adjustment Fixed(decimal amount, string reason, Vat? vat = null); }
  public sealed record Vat
  {
      static Vat Standard(decimal rate);  static Vat Zero, ReverseCharge, IntraEuSupply, Export;     // S; Z, AE, K, G
      static Vat Exempt(string reason, string? code = null), OutsideScope(string reason, string? code = null);   // E, O
      string Category;  decimal Rate;  string? Reason;  string? ReasonCode;
  }
  public sealed record Unit { string Code;  static Unit Other(string code, string label);  /* and the units below */ }
  public sealed record Payment
  {   DateOnly? DueDate;  IReadOnlyList<EarlyPayment> EarlyPayments;  string? Terms;  string? Iban, Bic, AccountName, Reference; }
  public sealed record EarlyPayment(DateOnly Until, decimal Discount);
  internal static class CodeLists { bool IsCountry(string), IsCurrency(…), IsUnit(…), IsAddressScheme(…), IsCompanyScheme(…), IsExemption(…), IsNoteSubject(…); }
  internal static class CountryNames { string Get(string country, string language); }         // "de", "fr", "en"
  ```
- `ReverseCharge`, `IntraEuSupply` and `Export` have the codes `VATEX-EU-AE`, `VATEX-EU-IC` and `VATEX-EU-G`; their text depends on the language (Task 10).

  | Unit | Code | de | fr | en |
  |---|---|---|---|---|
  | `Piece` | H87 | Stück | pièce / pièces | piece / pieces |
  | `Pack` | XPK | Pack | paquet / paquets | pack / packs |
  | `Set` | SET | Satz / Sätze | jeu / jeux | set / sets |
  | `Pair` | PR | Paar | paire / paires | pair / pairs |
  | `LumpSum` | LS | Pausch. | forfait / forfaits | lump sum |
  | `Minute`, `Hour` | MIN, HUR | Min., Std. | min, h | min, h |
  | `Day` | DAY | Tag / Tage | jour / jours | day / days |
  | `Week` | WEE | Woche / Wochen | semaine / semaines | week / weeks |
  | `Month` | MON | Monat / Monate | mois | month / months |
  | `Year` | ANN | Jahr / Jahre | an / ans | year / years |
  | `Gram`, `Kilogram`, `Tonne` | GRM, KGM, TNE | g, kg, t | g, kg, t | g, kg, t |
  | `Metre`, `Kilometre`, `SquareMetre`, `CubicMetre` | MTR, KMT, MTK, MTQ | m, km, m², m³ | same | same |
  | `Litre`, `KilowattHour` | LTR, KWH | l, kWh | l, kWh | l, kWh |

  The plural is used in German and English unless the quantity is 1 or −1, and in French from 2 (also −2).

- [ ] **Step 1: Write the failing tests**
  - `A_rate_is_a_fraction`: `Vat.Standard(19m)` throws `ArgumentOutOfRangeException` containing `0.19`; so do `0` (hint: `Vat.Zero`) and `-0.19m`. The same for `Adjustment.Percent(10m, …)` and `new EarlyPayment(date, 2m)`.
  - `Every_built_in_unit_is_in_the_official_list`; `Other("CMT", "cm")` works; `Other("CMT", "")` is refused, because a code alone means nothing to a reader.
  - `The_official_lists_are_complete`: 253 countries, 178 currencies, 2,162 units, 103 address schemes, 246 company schemes, 106 exemption codes, 401 note subjects. Every country has a name in all three languages, also `1A` (Kosovo) and `XI` (Nordirland, Irlande du Nord, Northern Ireland), which CLDR does not contain.
  - `A_credit_note_can_be_made_from_an_invoice`: `invoice with { Kind = CreditNote, Number = "G-1", PrecedingInvoices = [new(invoice.Number, invoice.Date)] }` leaves the original as it was.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement the generator.** `eng/InvoiceCodes <Mustang jar>` reads `xslt/ZF_260/FACTUR-X_EN16931_codedb.xml` in the jar (lists 7, 24, 8, 17, 5, 26 and 4) and the country names from CLDR 48.0.0 (`cldr-localenames-full/main/{de,fr,en}/territories.json`).
- [ ] **Step 4: Implement the model.** Lists are copied when they are set, so that later changes to the caller's list have no effect.
- [ ] **Step 5: Run and see them pass**, also in invariant culture mode.
- [ ] **Step 6: Commit** `feat: add the invoice model`

---

### Task 5: Amounts

**Files:**
- Create: `src/Folikon.EInvoice/InvoiceTotals.cs`
- Test: `tests/Folikon.EInvoice.Tests/TotalsTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  InvoiceTotals Invoice.GetTotals();
  public sealed record InvoiceTotals(IReadOnlyList<LineAmounts> Lines, IReadOnlyList<AdjustmentAmount> Discounts, IReadOnlyList<AdjustmentAmount> Charges,
      decimal LineTotal, decimal DiscountTotal, decimal ChargeTotal, decimal Net, IReadOnlyList<VatAmount> VatAmounts,
      decimal Vat, decimal Gross, decimal Prepaid, decimal Due);           // BT-106, 107, 108, 109, BG-23, 110, 112, 113, 115
  public sealed record LineAmounts(InvoiceLine Line, string Id, decimal Base, IReadOnlyList<AdjustmentAmount> Discounts, IReadOnlyList<AdjustmentAmount> Charges, decimal Net);
  public sealed record AdjustmentAmount(string Reason, decimal? Percent, decimal Base, decimal Amount, Vat Vat);
  public sealed record VatAmount(Vat Vat, decimal Base, decimal Amount);
  ```

- [ ] **Step 1: Write the failing tests** (EUR unless stated)

  | Test | Input | Expected |
  |---|---|---|
  | `The_sample_adds_up` | the 7 lines of the mockup, 10 % off the first | net 1,146.90; VAT 211.28 on 1,112.00 and 2.44 on 34.90; gross 1,360.62 |
  | `Half_cents_go_away_from_zero` | price 13.455, quantity 1 and −1 | 13.46 and −13.46 |
  | `Prices_can_be_per_hundred` | 1,250 pieces at 2.99 per 100 | 37.38 |
  | `Vat_is_calculated_per_rate_not_per_line` | 3 lines of 1.13 at 19 % | VAT 0.64, not 0.63 |
  | `A_percentage_off_everything_is_split_by_rate` | 100.00 at 19 %, 50.00 at 7 %, discount of 5 % without `Vat` | discounts 5.00 and 2.50; net 142.50; VAT 18.05 and 3.33; gross 163.88 |
  | `A_fixed_discount_belongs_to_the_only_rate` | one rate, `Fixed(10, …)` without `Vat` | takes that rate |
  | `Paid_amounts_reduce_only_what_is_due` | gross 119.00, `Prepaid = 119.00` | gross 119.00, due 0.00 |
  | `Currencies_without_decimals_have_none` | JPY, 3 × 33.5 at 10 % | net 101, VAT 10, gross 111 |

  `VatAmounts` are sorted by rate, highest first, then by category code. Line `Id`s are `1`, `2`, `3` and so on.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement** by section 7.1.7 of the specification: line = round(price × quantity ÷ price quantity) − round(each discount) + round(each charge); percentages of a line refer to the first of these; percentages of the invoice refer to the sum of line amounts with the same VAT; VAT = round(base × rate) per category and rate. Decimals are the smaller of 2 and `Formats.Decimals(currency)`. An adjustment that names no VAT although there are several, and is not a percentage, stays for the checks in Task 7; here it throws `InvoiceException`.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: calculate invoice amounts by the rules of EN 16931`

---

### Task 6: The XML, and Mustang to prove it

**Files:**
- Create: `src/Folikon.EInvoice/Xml/CiiWriter.cs`, `src/Folikon.EInvoice/Design/Labels.cs`, `tests/Samples/EInvoiceSamples.cs`, `tests/Folikon.Conformance.Tests/{Mustang,EInvoiceConformanceTests}.cs`
- Test: `tests/Folikon.EInvoice.Tests/{XmlTests.cs,Expected/*.xml}`

**Interfaces:**
- Consumes: `Invoice`, `InvoiceTotals`.
- Produces:
  ```csharp
  byte[] Invoice.ToXml();
  internal sealed record Labels { static Labels? Get(string culture); … }      // all texts of the table in Task 10; null for other languages
  internal static class PaymentTerms { static string? Text(Invoice invoice, InvoiceTotals totals); }   // the same text for page and XML
  static class EInvoiceSamples { Invoice German();  Invoice French(int lines = 300);  Invoice EnglishCreditNote();  Invoice Everything(); }
  static class Mustang
  {   // one run for all files; the jar is downloaded once to artifacts/tools and must have this SHA-256:
      // 731ec37f62048202ca28b0d05c4e66ec96363acd547ae0c39fec1d979a83bb70
      Task<IReadOnlyList<MustangResult>> ValidateAsync(IReadOnlyCollection<string> files, CancellationToken ct);
      Task<IReadOnlyList<string>> FindFrenchErrorsAsync(string xmlPath, CancellationToken ct);      // rule and text
  }
  sealed record MustangResult(string File, bool IsValid, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);
  ```
- The samples: `German` is the mockup's invoice. `French` has 300 lines with 20, 10, 5.5 and 2.1 %, a discount and a charge on the invoice, and a prepaid amount. `EnglishCreditNote` is from Dublin to Utrecht with reverse charge and refers to an invoice. `Everything` is a German invoice that sets every property once, except those that exclude each other (`Payment.Terms`) or belong to France.

- [ ] **Step 1: Write the failing tests**
  - `The_German_sample_gives_the_expected_xml` and the same for the credit note: byte for byte equal to files in `Expected/`, which are written by hand from the schema before the code exists.
  - `All_samples_pass_Mustang`: valid, no errors, no warnings.
  - `Mustang_finds_a_mistake`: the German sample with the total changed by 0.01 in the XML is invalid and names `BR-CO-15`. Without this, a broken test setup would look like success.
  - `An_invoice_without_delivery_details_still_has_the_section`: the only warning allowed is the one about the empty element.
  - `Values_that_were_not_given_leave_no_trace`: an invoice whose optional texts are `""` and `" "` gives the same XML as one with `null`.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement the writer** with `XmlWriter`, in the order of the 1.10 schema. Rules that the schema does not show:
  - Dates: `<udt:DateTimeString format="102">20261228</udt:DateTimeString>`; for BT-26 the same with `qdt`.
  - Amounts `0.00`, percentages `0.00##`, prices and quantities with all their decimals, at least 2 for prices. A percentage is written times 100.
  - A discount or charge has `CalculationPercent` and `BasisAmount` only if it is a percentage. There is no gross price (BT-148): discounts are line discounts.
  - `RateApplicablePercent` is left out for `OutsideScope`. `ExemptionReason` and its code are in the VAT breakdown only, not in lines.
  - IBAN without spaces. Payment means 58 (SEPA) for EUR, 30 for others, and only if there is an IBAN. `PaymentReference` is `Payment.Reference` or the invoice number.
  - Payment terms: `Terms`, or the texts "Terms: due" and "Terms: early" from the table in Task 10, one sentence for each early payment. `DueDateDateTime` as well if there is a due date.
  - The reasons for `ReverseCharge`, `IntraEuSupply` and `Export` come from the same table. In a language without labels, only the due date and the reason codes are written, which the standard allows.
  - `ram:Name` of BT-11 is the project number again, because the schema requires a name.
- [ ] **Step 4: Implement `Mustang.cs`.** Run `eclipse-temurin:21-jre` in Docker with the jar and the files mounted read-only, or the program in `FOLIKON_JAVA`. All files are validated by one container, at most four at a time.
- [ ] **Step 5: Run and see them pass.** The conformance tests stay below one minute.
- [ ] **Step 6: Commit** `feat: write invoices as Factur-X XML`

---

### Task 7: Checks before writing

**Files:**
- Create: `src/Folikon.EInvoice/{InvoiceProblem,InvoiceException}.cs`, `Checks/InvoiceChecks.cs`
- Test: `tests/Folikon.EInvoice.Tests/CheckTests.cs`, `tests/Folikon.Conformance.Tests/EInvoiceConformanceTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  IReadOnlyList<InvoiceProblem> Invoice.Check();              // errors first, then warnings
  public sealed record InvoiceProblem(string Code, string Message, bool IsWarning = false);
  public sealed class InvoiceException : FolikonException { IReadOnlyList<InvoiceProblem> Problems { get; } }
  ```
  `ToXml()` throws `InvoiceException` with **all** errors, one per line, such as `BR-CO-25: The invoice does not say when to pay. Set Payment.DueDate, or describe it in Payment.Terms.`

- [ ] **Step 1: Write the failing tests.** `Each_mistake_is_reported_with_its_rule`: one row per line below; each changes a valid invoice in one way and expects exactly this code, and a message that contains the name of the property to fix.

  | Code | Mistake |
  |---|---|
  | BR-02, BR-06, BR-07, BR-25 | number, seller name, buyer name or line name is empty |
  | BR-16 | no lines |
  | BR-CL-14, BR-CL-04, BR-CL-23, BR-CL-25, BR-CL-11, BR-CL-22, BR-CL-08 | unknown country, currency, unit, address scheme, company scheme, exemption code, note subject |
  | BR-27 | negative price (hint: a negative quantity) |
  | BR-29, BR-30, BR-CO-19, BR-CO-20 | period ends before it starts, or has neither date |
  | BR-32 | a fixed discount or charge on the invoice names no VAT although there are several |
  | BR-33, BR-38, BR-42, BR-44 | a discount or charge without a reason |
  | BR-S-02, BR-Z-02, BR-E-02 | seller has neither VAT ID nor tax number |
  | BR-AE-02 | reverse charge without the seller's VAT ID or tax number, or without the buyer's VAT ID or company number |
  | BR-IC-02, BR-IC-11, BR-IC-12 | intra-EU supply without both VAT IDs; without delivery date or period; without delivery place |
  | BR-G-02 | export without the seller's VAT ID |
  | BR-E-01, BR-E-10, BR-O-10 | two different reasons for an exemption; an empty reason |
  | BR-O-02, BR-O-11 | outside the scope of VAT, but with a VAT ID; mixed with other VAT |
  | BR-CO-09 | a VAT ID that does not start with a country code (`EL` is allowed) |
  | BR-CO-25 | something is due, but there is neither due date nor terms |
  | BR-CO-26 | seller has neither number, company number nor VAT ID |
  | BR-55 | a preceding invoice without a number |
  | FOL101 | an IBAN with a wrong check digit or length |
  | FOL102 | a quantity, price or amount above 1,000,000,000,000 |
  | FOL103 | a character that XML cannot hold; the message names the place, such as `Lines[2].Description` |
  | FOL104 | `Payment.Terms` together with `EarlyPayments`, which would be lost |
  | FOL105 | a discount or charge of a line names a VAT of its own |
  | FOL106 | early payments in a language without labels (hint: write them in `Payment.Terms`) |
  | Warning FOL110 | a credit note that refers to no invoice |
  | Warning FOL111 | a German seller, but neither delivery date nor period (§ 14 UStG requires it) |

  Also: `All_problems_are_reported_at_once` (three mistakes, three problems) and `The_samples_have_no_problems`.
- [ ] **Step 2: Add the conformance test** `Mustang_sees_the_same_mistakes`: for each BR row, make the same mistake directly in the XML of the valid invoice and expect Mustang to report the same rule number. This proves that our codes are the official ones. Where Mustang reports another rule, such as a schema error for a missing element, the test lists it with the reason.
- [ ] **Step 3: Run and see them fail.**
- [ ] **Step 4: Implement.** `null` in a list or in a required property is an `ArgumentNullException` when it is set.
- [ ] **Step 5: Run and see them pass.**
- [ ] **Step 6: Commit** `feat: check invoices before writing them`

---

### Task 8: The XML inside the PDF

**Files:**
- Create: `src/Folikon.EInvoice/InvoicePdf.cs`, `Xml/InvoiceXmlReader.cs`
- Test: `tests/Folikon.EInvoice.Tests/AttachTests.cs`, `tests/Folikon.Conformance.Tests/EInvoiceConformanceTests.cs`

**Interfaces:**
- Consumes: `DocumentBuilder.Attach`, `Metadata`, `Warn` (Tasks 1 and 3).
- Produces:
  ```csharp
  public static class InvoiceDocumentExtensions
  {
      DocumentBuilder AttachInvoice(this DocumentBuilder doc, Invoice invoice, AttachmentRelationship relationship = Alternative);
      DocumentBuilder AttachInvoiceXml(this DocumentBuilder doc, byte[] xml, AttachmentRelationship? relationship = null);
  }
  ```

  | Identifier (BT-24) in foreign XML | Level | File name | `fx:Version` | Relationship |
  |---|---|---|---|---|
  | `urn:factur-x.eu:1p0:minimum` | MINIMUM | factur-x.xml | 1.0 | Data |
  | `urn:factur-x.eu:1p0:basicwl` | BASIC WL | factur-x.xml | 1.0 | Data |
  | `urn:cen.eu:en16931:2017#compliant#urn:factur-x.eu:1p0:basic` | BASIC | factur-x.xml | 1.0 | Alternative |
  | `urn:cen.eu:en16931:2017` | EN 16931 | factur-x.xml | 1.0 | Alternative |
  | `urn:cen.eu:en16931:2017#conformant#urn:factur-x.eu:1p0:extended` | EXTENDED | factur-x.xml | 1.0 | Alternative |
  | `urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0` | XRECHNUNG | xrechnung.xml | 3.0 | Alternative |

- [ ] **Step 1: Write the failing tests**
  - `The_relationship_is_always_the_intended_one`: read `/AFRelationship` from the PDF: `Alternative` by default, `Data` for a French seller who asks for it. For a German seller any other value throws `InvoiceException` with `BR-HYBRID-11`. **No validator notices this mistake.**
  - `Foreign_xml_is_labelled_by_its_profile`: one row per line of the table; the attached bytes are unchanged.
  - `Refuses_what_is_not_an_invoice`: broken XML, UBL (hint: only CII is possible in Factur-X), another root element, an unknown identifier (the message shows it), and XML with a document type declaration.
  - `Only_one_invoice_per_document`: a second `AttachInvoice` throws `DocumentException`.
  - `Warnings_reach_the_document`: FOL111 appears in `PdfDocument.Warnings`.
  - **Review Focus 5:** `An_invoice_can_be_saved_by_many_threads`: 8 threads save the same `Invoice` with a fixed date and get equal bytes.
  - Conformance: own layout with each of the three samples passes veraPDF (both standards) and Mustang.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** The attachment's description is "Factur-X invoice data". Foreign XML is read with DTDs prohibited and no resolver, and only as far as the identifier and the seller's country.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: attach invoices to PDF documents`

---

### Task 9: Invoices between French companies

**Files:**
- Create: `src/Folikon.EInvoice/FrenchDetails.cs`, `Checks/FrenchChecks.cs`
- Modify: `Xml/CiiWriter.cs`, `tests/Samples/EInvoiceSamples.cs`
- Test: `tests/Folikon.EInvoice.Tests/FrenchTests.cs`, `tests/Folikon.Conformance.Tests/EInvoiceConformanceTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum FrenchSale { Goods, Services, Mixed }           // B, S, M
  public sealed record FrenchDetails
  {
      required FrenchSale Sale;                               // BT-23: letter + "1", or "2" if it was paid in full before
      string? Framework;                                      // replaces the code, such as "B4" for the final invoice after a deposit
      required string LatePaymentPenalties;                   // note PMD; the seller's own terms, so there is no default
      string RecoveryCosts = "Indemnité forfaitaire pour frais de recouvrement en cas de retard de paiement : 40 €.";   // note PMT, fixed by law
      string? EarlyPayment;                                   // note AAB; default: the early payment terms, or "Pas d'escompte pour paiement anticipé."
  }
  ```

- [ ] **Step 1: Write the failing tests**
  - `The_French_sample_passes_the_official_French_rules`: `FindFrenchErrorsAsync` returns nothing for `French(300)`.
  - `The_French_rules_find_a_mistake`: without the note PMD, it returns `BR-FR-05`.
  - `Missing_French_details_are_named`: with `France` set, each of these gives an error with this code: number longer than 35 characters (BR-FR-01) or with other characters than letters, digits and `+ - _ /` (BR-FR-02); seller's SIREN missing or not 9 digits (BR-FR-10); buyer's electronic address missing (BR-FR-12); seller's electronic address missing (BR-FR-13); a rate that France does not have (BR-FR-16).
  - `French_companies_are_told_about_the_reform`: seller and buyer in France, both with VAT IDs, `France` is null: warning FOL112, and the invoice is still written.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** The allowed rates are those in the rule file: 0, 0.9, 1.05, 1.75, 2.1, 5.5, 7, 8.5, 9.2, 9.6, 10, 13, 19.6, 20, 20.6.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: support the details that French companies need`

---

### Task 10: The ready-made design

**Files:**
- Create: `src/Folikon.EInvoice/Design/{InvoiceDesign,ModernDesign}.cs`
- Modify: `src/Folikon.EInvoice/InvoicePdf.cs`
- Test: `tests/Folikon.EInvoice.Tests/DesignTests.cs`, `tests/Folikon.Conformance.Tests/ApprovedPictureTests.cs`, `Approved/einvoice-{de,fr,en}-page-*.png`

**Interfaces:**
- Produces:
  ```csharp
  public sealed record InvoiceDesign
  {
      ImageSource? Logo;  Color Accent = #1F4E79;  FontFamily Font = FontFamily.BuiltIn;  string? Website;
      DateTimeOffset? Created;                                // a fixed date gives the same file every time
      AttachmentRelationship Relationship = Alternative;
  }
  PdfDocument Invoice.ToPdf(InvoiceDesign? design = null);
  void Invoice.SavePdf(string path, InvoiceDesign? design = null);   void Invoice.SavePdf(Stream stream, …);
  Task Invoice.SavePdfAsync(string path, InvoiceDesign? design = null, CancellationToken ct = default);   // and for Stream
  ```

**Where everything goes.** Measurements, sizes and colours come from the mockup's code (Appendix). New compared with the mockup: the line of the sender, because screen readers skip the footer; the amount after a line discount; and whatever the mockup's invoice does not have.

| Place | Content, left out if not given |
|---|---|
| Top | logo (within 50 × 18 mm, described by the seller's name) or the seller's name in the accent colour; title; number |
| Line of the sender | name · street · postal code and city · VAT ID, small and grey |
| Cards | amount due (accent), due date, invoice date. Nothing due: no due date card. Credit note: "amount credited" |
| Left | "Bill to": name, contact, address, VAT ID, company number |
| Right | details, one row each: delivery date, period, customer number, your reference, order, our order, contract, project, delivery note, original invoices, our number at the buyer |
| Second row | delivery place, only if given |
| Table | No., description, quantity with unit, price, VAT, amount. Below the name, small and grey: description, note, article numbers, GTIN, order line, period, each discount and charge. "per 100" below the price |
| Below, right | subtotal, discounts and charges (only if there are any), net, VAT per rate, **total**. If something was prepaid: total, already paid, **amount due** |
| Below, left | box "How to pay": terms, account holder, IBAN in groups of four, BIC, reference. Nothing due or credit note: only the terms, if there are any |
| Below both | reasons for 0 % VAT; notes |
| All addresses | with the name of the country if the seller, the buyer and the delivery place are not all in the same one |
| Header from page 2 | title and number; seller |
| Footer | seller's name and address; legal information, VAT ID, tax number, company number; phone, e-mail, website; page |

| Label | de | fr | en |
|---|---|---|---|
| Titles | Rechnung, Rechnungskorrektur | Facture, Avoir | Invoice, Credit note |
| Number | Nr. {0} | N° {0} | No. {0} |
| Cards | Zu zahlen; Gutschriftbetrag; Bitte zahlen bis; Rechnungsdatum; Datum | À payer; Montant crédité; À payer au plus tard le; Date de facture; Date | Amount due; Amount credited; Please pay by; Invoice date; Date |
| Blocks | Rechnung an; Details; Lieferadresse; So zahlen Sie | Facturé à; Détails; Adresse de livraison; Règlement | Bill to; Details; Deliver to; How to pay |
| Details | Lieferdatum; Leistungszeitraum; Kundennummer; Ihre Referenz; Ihre Bestellung; Unser Auftrag; Vertrag; Projekt; Lieferschein; Zu Rechnung; Lieferantennummer | Date de livraison; Période; Numéro client; Votre référence; Votre commande; Notre commande; Contrat; Projet; Bon de livraison; Facture d'origine; Numéro fournisseur | Delivery date; Period; Customer number; Your reference; Your order; Our order; Contract; Project; Delivery note; Original invoice; Supplier number |
| Original invoice | {0} vom {1} | {0} du {1} | {0} of {1} |
| Numbers | USt-IdNr. {0}; Steuernummer {0}; Registernummer {0} | N° TVA {0}; N° fiscal {0}; SIREN {0} (scheme 0002) or N° d'entreprise {0} | VAT ID {0}; Tax number {0}; Company number {0} |
| Table | Pos.; Beschreibung; Menge; Preis; USt.; Betrag | N°; Désignation; Quantité; Prix HT; TVA; Montant HT | No.; Description; Quantity; Price; VAT; Amount |
| In a line | je {0}; Art.-Nr. {0}; Ihre Art.-Nr. {0}; GTIN {0}; Bestellposition {0} | par {0}; Réf. {0}; Votre réf. {0}; GTIN {0}; Ligne de commande {0} | per {0}; Item no. {0}; Your item no. {0}; GTIN {0}; Order line {0} |
| Discount, charge | abzüglich {0} {1} ({2}); zuzüglich {0} {1} ({2}) | moins {0} {1} ({2}); plus {0} {1} ({2}) | less {0} {1} ({2}); plus {0} {1} ({2}) |
| Totals | Zwischensumme; Netto; {0} USt. auf {1}; Gesamt; Bereits gezahlt | Sous-total; Total HT; TVA {0} sur {1}; Total TTC; Déjà réglé | Subtotal; Net; {0} VAT on {1}; Total; Already paid |
| Payment | Kontoinhaber; Verwendungszweck | Titulaire; Référence | Account holder; Reference |
| Terms: due | Zahlbar bis {0} ohne Abzug. | Payable au plus tard le {0}. | Payable by {0} without deduction. |
| Terms: early | Bei Zahlung bis {0} gewähren wir {1} Skonto ({2}). | En cas de paiement au plus tard le {0}, escompte de {1}, soit {2} à payer. | If you pay by {0}, you get a discount of {1} and pay {2}. |
| Reverse charge | Steuerschuldnerschaft des Leistungsempfängers | Autoliquidation | Reverse charge |
| Intra-EU | Steuerfreie innergemeinschaftliche Lieferung | Livraison intracommunautaire exonérée de TVA | Intra-Community supply, exempt from VAT |
| Export | Steuerfreie Ausfuhrlieferung | Exportation exonérée de TVA | Export outside the EU, exempt from VAT |

In "Discount, charge", {0} is the percentage, {1} the reason and {2} the amount; for a fixed amount, {0} is the amount and the brackets are left out. The German credit note is not called "Gutschrift", because in German VAT law that word means an invoice written by the buyer.

- [ ] **Step 1: Write the failing tests** (text is read from the PDF with PdfPig)
  - `Everything_in_the_xml_is_on_the_page`: for `Everything()`, walk through all elements of the XML that contain text and look for each value, formatted by its type, in the text of the pages. The exceptions are a list in the test, each with a reason: identifiers of the profile and process, type and category codes, unit and currency codes (shown as names and signs), scheme identifiers, electronic addresses, countries if all are the same, and base amounts of percentages.
  - **Review Focus 1:** `Nothing_due_means_no_request_to_pay`: with `Prepaid` equal to and above the total, the page has neither the due date label nor the IBAN; overpaid shows a negative amount due.
  - **Review Focus 2:** `A_credit_note_says_who_gets_the_money`: "Amount credited" instead of "Amount due", no "How to pay", and the number and date of the original invoice.
  - **Review Focus 3:** `Large_amounts_and_long_words_fit`: 12 lines of 1,234,567.89 with quantity 12,345.678, a name of 40 letters without spaces, and all 11 details filled. Saving works, and each amount is one word in the text.
  - **Review Focus 4:** `Text_stays_readable_on_every_accent`: for `#FFD400`, `#1F4E79`, `#FFFFFF` and `#000000`, every text drawn has a contrast of at least 4.5 to 1 with its background.
  - `Other_languages_are_refused_clearly`: `Culture = "it-IT"` throws `InvoiceException` naming the three languages and `AttachInvoice` as the way for an own layout. `de-AT`, `fr-BE` and `en-IE` work.
  - `The_payment_terms_are_the_same_on_the_page_and_in_the_xml`.
  - `The_same_input_gives_the_same_file` with `Created` set.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** Columns are `Fit` except the description, which gets the rest. The pale background is 7 % accent and 93 % white; labels on the accent are 25 % accent and 75 % white. Text on the accent is white if that has a contrast of 4.5, otherwise `#101828`; the accent is used for text on white only if it has that contrast. The block with totals and payment stays together. The title of the document is title and number, its author the seller.
- [ ] **Step 4: Run and see them pass.** Conformance: the three samples and `Everything()` in the ready-made design pass veraPDF, Mustang and, for the French one, the French rules.
- [ ] **Step 5: Look at every page** of the three samples and `Everything()` at 110 dpi, compare the first with the mockup, and fix what is ugly. Then approve the pictures: page 1 of `German`, pages 1 and last of `French`, page 1 of `EnglishCreditNote`.
- [ ] **Step 6: Commit** `feat: add the ready-made invoice design`

---

### Task 11: Random invoices

**Files:**
- Create: `tests/Shared/RandomInvoice.cs`
- Test: `tests/Folikon.EInvoice.Tests/RandomInvoiceTests.cs`, `tests/Folikon.Conformance.Tests/EInvoiceConformanceTests.cs`

**Interfaces:**
- Produces: `static Invoice RandomInvoice.Create(int seed)`: valid by our checks; all VAT categories in allowed combinations, 1 to 40 lines, prices with 0 to 6 decimals, negative quantities, price quantities, discounts and charges on both levels, all three languages, EUR, SEK, HUF and JPY.

- [ ] **Step 1: Write the tests**
  - `Amounts_obey_every_rule` (2,000 seeds): read the numbers back from the XML and calculate BR-CO-10 to BR-CO-17 again in the test, without using `InvoiceTotals`.
  - `Everything_in_the_xml_is_on_the_page` (100 seeds), with the same helper as in Task 10.
  - `Mustang_accepts_random_invoices`: 60 XML files and 10 PDFs in one run; the PDFs also pass veraPDF.
- [ ] **Step 2: Run them.** If they pass at once, prove that they can fail: round VAT down in a throwaway change and see the first and third fail.
- [ ] **Step 3: Fix what they find**, each with its own small test first.
- [ ] **Step 4: Run all test projects and see them pass.**
- [ ] **Step 5: Commit** `test: check random invoices against the official rules`

---

### Task 12: Package, platforms and the first preview

**Files:**
- Modify: `Directory.Build.props` (version `0.1.0-preview.1`), `eng/{check-package,check-platforms}.ps1`, `tests/Folikon.Smoke/`, `.github/workflows/ci.yml`, `README.md`, `THIRD-PARTY-NOTICES.md`
- Create: `src/Folikon.EInvoice/README.md`
- Test: `tests/Folikon.EInvoice.Tests/ReadmeExample.cs`

- [ ] **Step 1: Extend the package check first and see it fail.** `Folikon.EInvoice` contains its assembly, documentation, README and notices, depends on `Folikon` in the same version and nothing else, and saves an invoice from a new project. `Folikon` still has no dependencies.
- [ ] **Step 2: Extend the sample hashes** with the three invoices, and run `eng/check-platforms.ps1`. Expected: equal hashes on all 5 platforms, including Native AOT.
- [ ] **Step 3: Add the new tests and a cache for Mustang to the CI file.**
- [ ] **Step 4: Write the READMEs.** The example at the top of this plan, compiled as a test; the three ways; that Folikon cannot check what an own layout shows; that a passed check does not replace tax advice; the list of what is left out.
- [ ] **Step 5: Measure** `French(300)` in Release: time and memory for one invoice, and for 1,000 invoices like `German()` on one thread. Put the numbers into the README without a comparison (stage 5 does that).
- [ ] **Step 6: Open one invoice in Adobe Acrobat** with `check.ps1` if Acrobat is not already running: the attachment is listed, and no error is shown.
- [ ] **Step 7: Look for the name "Folikon"** in EUIPO and TMview (classes 9 and 42) and report what was found. The owner decides.
- [ ] **Step 8: Run everything** in both culture modes. Expected: all green.
- [ ] **Step 9: Commit** `feat: prepare the first preview`

**Publishing is not part of this plan.** It needs the owner's decision on the name and the licence, a GitHub repository and a NuGet account. Afterwards the owner gets the two package files and a list of these steps.

## Appendix: the mockup's measurements

Points unless stated otherwise. Page margins 16, 18, 11 and 18 mm (top, right, bottom, left). Text 9.5, line height 1.4. Accent `#1F4E79`, grey `#667085`, thin lines `#D0D5DD`, table header without a background and with a line in the accent colour.

| Part | Values |
|---|---|
| Logo | 50 mm wide; title 26 bold, right; number grey below; 5 mm space |
| Cards | gap 8, padding 9 and 11; label 8; value 15 bold; 3 mm space below |
| Bill to, details | label 8 grey, 2 below it; details in two columns with a gap of 10 |
| Table | small text 8 grey, no space between the lines of a cell |
| Payment box | padding 10, pale background; heading bold in the accent colour; text 8.5; IBAN and reference bold; gap of 20 to the totals |
| Totals | 200 wide; last row 12 bold on the accent, padding 7 and 9 |
| Footer | 7; three equal columns, page number `{0} / {1}` at the bottom right |
| Header from page 2 | title and number bold in the accent colour, seller on the right |
