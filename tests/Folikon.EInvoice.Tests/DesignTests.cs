using Folikon.Core.Tests;
using Folikon.Samples;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Tokens;

namespace Folikon.EInvoice.Tests;

public class DesignTests
{
    private static readonly InvoiceDesign Fixed = new() { Created = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero), Website = "www.muster.example" };

    public static TheoryData<string> Samples => ["de", "fr", "en", "everything", "debit", "card", "paid by card"];

    private static Invoice Get(string sample) => sample switch
    {
        "de" => EInvoiceSamples.German(),
        "fr" => EInvoiceSamples.French(40),
        "en" => EInvoiceSamples.EnglishCreditNote(),
        "debit" => EInvoiceSamples.DirectDebit(),
        "card" => EInvoiceSamples.Card(),
        "paid by card" => EInvoiceSamples.PaidByCard(),
        _ => EInvoiceSamples.Everything(),
    };

    [Theory, MemberData(nameof(Samples))]
    public void Everything_in_the_xml_is_on_the_page(string sample)
    {
        var invoice = Get(sample);
        var missing = PageCheck.FindMissing(invoice, invoice.ToPdf(Fixed).ToArray());
        Assert.True(missing.Count == 0, string.Join("\n", missing));
    }

    [Fact]
    public void The_page_check_finds_what_is_missing()
    {
        var invoice = EInvoiceSamples.German();
        var other = invoice with { Number = "2026-118", Lines = [.. invoice.Lines.Skip(1)] };
        var missing = PageCheck.FindMissing(invoice, other.ToPdf(Fixed).ToArray());
        Assert.Contains("ExchangedDocument/ID: 2026-117", missing);
        Assert.Contains(missing, m => m.StartsWith("SpecifiedTradeProduct/Name", StringComparison.Ordinal));
        Assert.Contains(missing, m => m.StartsWith("TradeSettlementHeader", StringComparison.Ordinal) || m.Contains("GrandTotalAmount", StringComparison.Ordinal));
    }

    [Theory, InlineData("1360.62", "0,00\u00A0€"), InlineData("1400", "39,38\u00A0€")]
    public void Nothing_due_means_no_request_to_pay(string prepaid, string due)
    {
        var text = Text(EInvoiceSamples.German() with { Prepaid = decimal.Parse(prepaid, System.Globalization.CultureInfo.InvariantCulture) });
        Assert.Contains(due, text);
        Assert.Contains("Bereits gezahlt", text);
        Assert.All(["Bitte zahlen bis", "Zahlbar bis", "So zahlen Sie", "DE89", "27.01.2027"], t => Assert.DoesNotContain(t, text));
        Assert.Contains("Bitte zahlen bis", Text(EInvoiceSamples.German()));
    }

    [Fact]
    public void A_paid_French_invoice_says_when_it_was_paid()
    {
        var invoice = EInvoiceSamples.French(3);
        invoice = invoice with { Prepaid = invoice.GetTotals().Gross, France = invoice.France! with { PaidOn = new(2026, 12, 19) } };
        var text = Text(invoice);
        Assert.All(["Payé le", "19/12/2026", "Déjà réglé"], t => Assert.Contains(t, text));
        Assert.All(["À payer au plus tard le", "Règlement", "AGRIFRPP", "27/01/2027"], t => Assert.DoesNotContain(t, text));
        Assert.Empty(PageCheck.FindMissing(invoice, invoice.ToPdf(Fixed).ToArray()));
        Assert.Contains("Paid on", Text(invoice with { Culture = "en-IE" }));
        Assert.Contains("Bezahlt am", Text(invoice with { Culture = "de-DE" }));
    }

    [Theory, InlineData("de-DE", "Guthaben", "Zu zahlen"), InlineData("fr-FR", "Crédit en votre faveur", "À payer"), InlineData("en-IE", "Credit balance", "Amount due")]
    public void An_overpaid_invoice_shows_a_credit(string culture, string credit, string due)
    {
        var invoice = EInvoiceSamples.German() with { Culture = culture, Prepaid = 1400 };
        using var pdf = new PdfInspector(invoice.ToPdf(Fixed).ToArray());
        var lines = LinesOf(pdf);
        var amount = Formats.For(culture).Money(39.38m, "EUR");

        // In the card, the amount is below its label. In the last row of the totals, it is next to it.
        Assert.Contains(lines, l => l.StartsWith(credit, StringComparison.Ordinal) && !l.Contains(amount, StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains(credit.Split(' ')[0], StringComparison.Ordinal) && l.EndsWith(amount, StringComparison.Ordinal));
        Assert.All(lines, l => Assert.DoesNotContain("-" + amount, l));
        Assert.All(lines, l => Assert.DoesNotContain(due, l));
        Assert.Empty(PageCheck.FindMissing(invoice, invoice.ToPdf(Fixed).ToArray()));
    }

    /// <summary>The law wants to know for each line why it has no VAT.</summary>
    [Fact]
    public void Several_reasons_for_no_vat_are_numbered()
    {
        var german = EInvoiceSamples.German();
        InvoiceLine Line(string name, Vat vat) => german.Lines[1] with { Name = name, Vat = vat, Discounts = [] };
        var invoice = german with
        {
            Discounts = [], Charges = [],
            Buyer = german.Buyer with { VatId = "ATU12345678" },
            DeliveryPlace = new(new("Ringstraße 9", "1010", "Wien", "AT")),
            Lines = [Line("Beratung", Vat.ReverseCharge), Line("Ware", Vat.IntraEuSupply), Line("Fracht", Vat.Export), Line("Montage", Vat.ReverseCharge), Line("Kabel", Vat.Standard(0.19m))],
        };
        var lines = Text(invoice).Split('\n');
        foreach (var (name, sign) in new[] { ("Beratung", "¹"), ("Ware", "²"), ("Fracht", "³"), ("Montage", "¹") })
            Assert.Contains($"0\u00A0%\u00A0{sign}", lines.Single(l => l.Contains(name, StringComparison.Ordinal)));
        Assert.DoesNotMatch("[¹²³]", lines.Single(l => l.Contains("Kabel", StringComparison.Ordinal)));
        Assert.All(["¹\u00A0Steuerschuldnerschaft", "²\u00A0Steuerfreie innergemeinschaftliche", "³\u00A0Steuerfreie Ausfuhr"], t => Assert.Contains(lines, l => l.StartsWith(t, StringComparison.Ordinal)));

        // With one reason, it is clear which one is meant.
        var text = Text(invoice with { Lines = [.. invoice.Lines.Where(l => l.Vat.Category is "AE" or "S")] });
        Assert.Contains("Steuerschuldnerschaft", text);
        Assert.DoesNotMatch("[¹²³]", text);

        // There can be four at most, because all lines that are exempt need the same reason.
        text = Text(invoice with { Lines = [.. invoice.Lines, Line("Kurs", Vat.Exempt("Befreit nach § 4"))] });
        Assert.Contains("⁴\u00A0Befreit nach § 4", text);
    }

    [Fact]
    public void Long_words_do_not_shrink_discounts()
    {
        var invoice = EInvoiceSamples.German();
        invoice = invoice with { Discounts = [Adjustment.Fixed(12.34m, new string('x', 200), invoice.Lines[1].Vat)] };
        using var pdf = new PdfInspector(invoice.ToPdf(Fixed).ToArray());
        var letters = pdf.Pdf.GetPages().SelectMany(p => p.Letters).Where(l => l.Value == "x").ToList();
        Assert.True(letters.Count >= 200);
        Assert.All(letters, l => Assert.InRange(l.PointSize, 7, 9.5));
        Assert.True(letters.Select(l => Math.Round(l.StartBaseLine.Y, 1)).Distinct().Count() > 3);
        Assert.Contains(LinesOf(pdf), l => l.EndsWith("-12,34\u00A0€", StringComparison.Ordinal));
        Assert.All(pdf.Pdf.GetPages().SelectMany(p => p.Letters), l => Assert.InRange(l.EndBaseLine.X, 0, 595.28 - 50));
    }

    [Fact]
    public void A_vat_id_is_never_divided()
    {
        var invoice = EInvoiceSamples.German();
        // As the word gets longer, its column takes more and more from the other one.
        for (var letters = 50; letters <= 90; letters += 2)
        {
            var text = Text(invoice with { References = new() { Buyer = new string('x', letters) } });
            Assert.True(text.Contains("USt-IdNr. DE987654321", StringComparison.Ordinal), $"The VAT ID is divided if the reference has {letters} letters.");
        }
        invoice = invoice with { References = new() { Buyer = new string('x', 70) } };
        // Nonsense is divided like any long word, instead of having no room.
        Assert.NotEmpty((invoice with { Buyer = invoice.Buyer with { VatId = "DE" + new string('9', 150) } }).ToPdf(Fixed).ToArray());
    }

    [Fact]
    public void A_credit_note_says_who_gets_the_money()
    {
        var credit = EInvoiceSamples.EnglishCreditNote();
        // Made as a copy of an invoice, it still has bank details. They must not appear.
        var text = Text(credit with { Payment = credit.Payment! with { Iban = "DE89370400440532013000", DueDate = new(2027, 1, 27) } });
        Assert.All(["Credit note", "Amount credited", "€2,544.00", "2026-1187 of 30/11/2026", "Reverse charge", "We will transfer"], t => Assert.Contains(t, text));
        Assert.All(["Amount due", "How to pay", "Please pay by", "DE89", "Invoice date"], t => Assert.DoesNotContain(t, text));
    }

    [Fact]
    public void Large_amounts_and_long_words_fit()
    {
        var everything = EInvoiceSamples.Everything();
        var line = everything.Lines[1] with { Name = "Donaudampfschifffahrtskapitänsmützenband", Quantity = 12345.678m, UnitPrice = 1234567.89m, Unit = Unit.LumpSum };
        foreach (var culture in new[] { "de-DE", "fr-FR", "en-GB" })
        {
            foreach (var currency in new[] { "EUR", "SEK" })
            {
                var invoice = everything with { Culture = culture, Currency = currency, Lines = [.. Enumerable.Repeat(line, 12), everything.Lines[0]] };
                using var pdf = new PdfInspector(invoice.ToPdf(Fixed).ToArray());
                var totals = invoice.GetTotals();
                var formats = Formats.For(culture);
                foreach (var amount in new[] { formats.Money(1234567.89m, currency), formats.Money(totals.Lines[0].Net, currency), formats.Money(totals.Gross, currency), formats.Money(totals.Due, currency), formats.Number(12345.678m) })
                    Assert.True(LinesOf(pdf).Exists(l => l.Contains(amount, StringComparison.Ordinal)), $"{amount} is divided or missing for {culture}.");
                Assert.All(pdf.Pdf.GetPages().SelectMany(p => p.Letters), l => Assert.InRange(l.EndBaseLine.X, 0, 595.28 - 40));
            }
        }
    }

    [Theory, InlineData("#FFD400"), InlineData("#1F4E79"), InlineData("#FFFFFF"), InlineData("#000000"), InlineData("#7FB800"), InlineData("#E5484D")]
    public void Text_stays_readable_on_every_accent(string accent)
    {
        using var pdf = new PdfInspector(EInvoiceSamples.Everything().ToPdf(Fixed with { Accent = Color.FromHex(accent) }).ToArray());
        foreach (var page in pdf.Pdf.GetPages())
        {
            var areas = page.Paths.Where(p => p.IsFilled && p.GetBoundingRectangle() is not null).Select(p => (Box: p.GetBoundingRectangle()!.Value, Color: p.FillColor!.ToRGBValues())).ToList();
            foreach (var letter in page.Letters.Where(l => !string.IsNullOrWhiteSpace(l.Value)))
            {
                var (x, y) = (letter.BoundingBox.Centroid.X, letter.BoundingBox.Centroid.Y);
                var background = areas.Where(a => a.Box.Left <= x && a.Box.Right >= x && a.Box.Bottom <= y && a.Box.Top >= y).Select(a => a.Color).LastOrDefault((1, 1, 1));
                var contrast = Contrast(letter.Color.ToRGBValues(), background);
                Assert.True(contrast >= 4.5, $"'{letter.Value}' at {x:0}, {y:0} on page {page.Number} has a contrast of {contrast:0.00}.");
            }
        }

        static double Contrast((double R, double G, double B) a, (double R, double G, double B) b)
        {
            var (first, second) = (Luminance(a), Luminance(b));
            return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
        }
        static double Luminance((double R, double G, double B) c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        static double Linear(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    [Fact]
    public void Other_languages_are_refused_clearly()
    {
        var italian = EInvoiceSamples.German() with { Culture = "it-IT", Payment = new() { DueDate = new(2027, 1, 27) } };
        var message = Assert.Throws<InvoiceException>(() => italian.ToPdf()).Message;
        Assert.All(["'it-IT'", "German", "French", "English", "AttachInvoice"], part => Assert.Contains(part, message));
        Assert.All([("de-AT", "Rechnung"), ("fr-BE", "Facture"), ("en-IE", "Invoice"), ("de", "Rechnung")], c => Assert.Contains(c.Item2, Text(EInvoiceSamples.German() with { Culture = c.Item1 })));
    }

    /// <summary>The built-in font has no arrows or check marks, which are common in descriptions.</summary>
    [Fact]
    public void Missing_characters_can_be_added_or_replaced()
    {
        var invoice = EInvoiceSamples.German() with { Notes = [new("Größe ≥ 5 → geprüft ✓")] };
        var error = Assert.Throws<MissingCharacterException>(() => invoice.ToPdf(Fixed).ToArray());
        Assert.Contains("U+", error.Message);

        var replaced = invoice.ToPdf(Fixed with { ReplacesMissingCharacters = true });
        Assert.NotEmpty(replaced.ToArray());
        Assert.Contains(replaced.Warnings, w => w.Code == "FOL001");

        // Any font can help out. This one shows that it is asked, although it has none of these characters either.
        var other = FontFamily.FromFiles(Path.Combine(AppContext.BaseDirectory, "fonts", "SourceSans3-Regular.otf"));
        Assert.Equal([other], (Fixed with { Fallbacks = [other] }).Fallbacks);
        using var pdf = new PdfInspector((EInvoiceSamples.German() with { Notes = [new("Größe ≥ 5")] }).ToPdf(Fixed with { Fallbacks = [other] }).ToArray());
        Assert.Contains(pdf.Pdf.GetPage(1).Letters, l => l.Value == "≥" && l.FontName!.Contains("SourceSans", StringComparison.Ordinal));
    }

    [Fact]
    public void Problems_are_reported_before_anything_is_written() =>
        Assert.Contains("BR-02", Assert.Throws<InvoiceException>(() => (EInvoiceSamples.German() with { Number = "" }).ToPdf()).Message);

    [Fact]
    public async Task All_ways_to_save_give_the_same_file()
    {
        var invoice = EInvoiceSamples.German();
        var ct = TestContext.Current.CancellationToken;
        var expected = invoice.ToPdf(Fixed).ToArray();
        var folder = Directory.CreateTempSubdirectory("folikon").FullName;
        try
        {
            invoice.SavePdf(Path.Combine(folder, "a.pdf"), Fixed);
            await invoice.SavePdfAsync(Path.Combine(folder, "b.pdf"), Fixed, ct);
            var (stream, asyncStream) = (new MemoryStream(), new MemoryStream());
            invoice.SavePdf(stream, Fixed);
            await invoice.SavePdfAsync(asyncStream, Fixed, ct);
            Assert.All([File.ReadAllBytes(Path.Combine(folder, "a.pdf")), File.ReadAllBytes(Path.Combine(folder, "b.pdf")), stream.ToArray(), asyncStream.ToArray()], b => Assert.Equal(expected, b));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void The_document_describes_itself()
    {
        var logo = ImageSource.FromFile(Path.Combine(AppContext.BaseDirectory, "sample-logo.png"));
        using var pdf = new PdfInspector(EInvoiceSamples.German().ToPdf(Fixed with { Logo = logo }).ToArray());
        Assert.Equal(("Rechnung 2026-117", "Muster Werkzeug GmbH"), (pdf.Pdf.Information.Title, pdf.Pdf.Information.Author));
        Assert.Equal("de-DE", pdf.Get<StringToken>(pdf.Catalog, "Lang").Data);
        Assert.Equal("Alternative", pdf.Name(pdf.Catalog, "AF/0/AFRelationship"));

        // Screen readers skip the footer, so the sender has to be in the document as well.
        Assert.All(["Muster Werkzeug GmbH", "Industriestraße 12", "50667 Köln", "DE123456789"], t => Assert.Contains(PageCheck.Squeeze(t), ReadAloud(pdf)));
    }

    /// <summary>The law wants some of this on the invoice, and somebody who cannot see it needs the telephone number most.</summary>
    [Fact]
    public void Nothing_is_only_in_the_footer()
    {
        using var pdf = new PdfInspector(EInvoiceSamples.Everything().ToPdf(Fixed with { Website = "www.verkaeufer.example" }).ToArray());
        var text = ReadAloud(pdf);
        Assert.All(["Vorstand: Bo Meier", "Amtsgericht Hamburg", "22/815/08154", "DE-HRB-98765", "Buchhaltung", "+49 40 555 0199", "fragen@verkaeufer.example", "www.verkaeufer.example"], t => Assert.Contains(PageCheck.Squeeze(t), text));
        // At the end, so that nobody has to listen to it before the amounts.
        Assert.True(text.IndexOf("22/815/08154", StringComparison.Ordinal) > text.LastIndexOf("SEK", StringComparison.Ordinal));
    }

    [Theory, InlineData("de-DE", "Anlagen"), InlineData("fr-FR", "Pièces jointes"), InlineData("en-GB", "Attachments")]
    public void Supporting_documents_are_named(string culture, string label)
    {
        var invoice = EInvoiceSamples.German() with { Culture = culture, SupportingDocuments = [new("a.pdf", [1], "Stunden im Dezember"), new("b.png", [1])] };
        var lines = Text(invoice).Split('\n');
        Assert.Equal([label, "a.pdf: Stunden im Dezember", "b.png"], lines.Select(l => l.TrimEnd()).SkipWhile(l => l != label).Take(3));
        // What is said about the sender follows once, as after notes.
        using var pdf = new PdfInspector(invoice.ToPdf(Fixed).ToArray());
        Assert.Equal(2, ReadAloud(pdf).Split("AmtsgerichtKöln").Length);
        Assert.Contains("b.pngGeschäftsführung", ReadAloud(pdf));
    }

    /// <summary>A last page with nothing but the small line about the sender would look like a mistake.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public void The_sender_is_never_alone_on_the_last_page(bool hasNotes)
    {
        var invoice = EInvoiceSamples.German();
        for (var lines = 8; lines < 40; lines++)
        {
            using var pdf = new PdfInspector((invoice with { Lines = [.. Enumerable.Repeat(invoice.Lines[1], lines)], Notes = hasNotes ? [new("Vielen Dank für Ihren Auftrag.")] : [] }).ToPdf(Fixed).ToArray());
            var last = PageCheck.Squeeze(string.Concat(pdf.Pdf.GetPages().Last().GetMarkedContents().Where(m => m.Tag != "Artifact" && !m.IsArtifact).SelectMany(m => m.Letters).Select(l => l.Value)));
            Assert.Contains("rechnung@muster.example", last);
            Assert.Contains(hasNotes ? "VielenDank" : "Gesamt", last);
        }
        // A note can be longer than a page.
        using var terms = new PdfInspector((invoice with { Notes = [new(string.Concat(Enumerable.Repeat("Es gelten unsere Bedingungen. ", 500)))] }).ToPdf(Fixed).ToArray());
        Assert.Contains("Bedingungen.Geschäftsführung", ReadAloud(terms));
    }

    [Fact]
    public void Addresses_are_links_if_they_are_addresses()
    {
        var invoice = EInvoiceSamples.Everything();
        Assert.Equal(["https://www.verkaeufer.example", "mailto:einkauf@kaeufer.example", "mailto:fragen@verkaeufer.example"], Links(invoice, "www.verkaeufer.example"));
        Assert.Equal(["https://verkaeufer.example/shop?a=1"], Links(invoice with { Seller = invoice.Seller with { Email = null }, Buyer = invoice.Buyer with { Email = null } }, "https://verkaeufer.example/shop?a=1"));
        // People write all kinds of things into these fields. A stranger must not be able to add a hidden receiver.
        foreach (var text in new[] { "nur Fax", "a@b.example?bcc=c@d.example", "a@b.example, c@d.example", "@", "a@b", "javascript:alert(1)", "http://", "..", "a@..", "a@b.example\nc@d.example" })
            Assert.Empty(Links(invoice with { Seller = invoice.Seller with { Email = text }, Buyer = invoice.Buyer with { Email = text } }, text));

        static List<string> Links(Invoice invoice, string website)
        {
            using var pdf = new PdfInspector(invoice.ToPdf(Fixed with { Website = website }).ToArray());
            return [.. pdf.Pdf.GetPages().SelectMany(p => p.GetHyperlinks()).Select(l => l.Uri).Distinct().Order(StringComparer.Ordinal)];
        }
    }

    /// <summary>All text that screen readers find, in the order of the pages, without any spaces.</summary>
    private static string ReadAloud(PdfInspector pdf) =>
        PageCheck.Squeeze(string.Concat(pdf.Pdf.GetPages().SelectMany(p => p.GetMarkedContents()).Where(m => m.Tag != "Artifact" && !m.IsArtifact).SelectMany(m => m.Letters).Select(l => l.Value)));

    [Fact]
    public void The_example_in_the_readme_works()
    {
        var file = Path.GetTempFileName();
        try
        {
            ReadmeExample.Run(file);
            using var pdf = new PdfInspector(File.ReadAllBytes(file));
            Assert.Contains("Rechnung", pdf.Pdf.GetPage(1).Text);
            Assert.Contains(PageCheck.Squeeze("442,18 €"), PageCheck.Squeeze(pdf.Pdf.GetPage(1).Text));
        }
        finally { File.Delete(file); }

        // The readme shows exactly the code that ran here.
        string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name)).ReplaceLineEndings("\n");
        var example = Read("ReadmeExample.cs").Split("// <example>\n")[1].Split("        // </example>")[0].Split('\n').Select(l => l.Length > 8 ? l[8..] : "");
        Assert.Contains(string.Join("\n", example).Trim(), Read("README.md"));
    }

    [Fact]
    public void Words_that_belong_together_stay_on_one_line()
    {
        var text = Text(EInvoiceSamples.Everything());
        Assert.All(["(USt.\u00A019\u00A0%)", "(USt.\u00A07\u00A0%)", "GTIN\u00A04012345001235", "Bestellposition\u00A030"], t => Assert.Contains(t, text));
    }

    [Fact]
    public void Several_pages_repeat_the_header_and_count()
    {
        using var pdf = new PdfInspector(EInvoiceSamples.French(100).ToPdf(Fixed).ToArray());
        var pages = pdf.Pdf.GetPages().ToList();
        Assert.InRange(pages.Count, 3, 6);
        foreach (var page in pages.Skip(1)) Assert.All(["Facture 2026-0342", "Atelier Dupré SARL", "Désignation", $"{page.Number} / {pages.Count}"], t => Assert.Contains(PageCheck.Squeeze(t), PageCheck.Squeeze(page.Text)));
        // The totals and how to pay them are on one page.
        Assert.Single(pages, p => PageCheck.Squeeze(p.Text).Contains("TotalTTC", StringComparison.Ordinal));
        Assert.Single(pages, p => p.Text.Contains("AGRIFRPP", StringComparison.Ordinal) && PageCheck.Squeeze(p.Text).Contains("TotalTTC", StringComparison.Ordinal));
    }

    private static string Text(Invoice invoice)
    {
        using var pdf = new PdfInspector(invoice.ToPdf(Fixed).ToArray());
        return string.Join('\n', LinesOf(pdf));
    }

    /// <summary>What stands on one line, from left to right.</summary>
    private static List<string> LinesOf(PdfInspector pdf) => [.. pdf.Pdf.GetPages().SelectMany(page => page.Letters.GroupBy(l => Math.Round(l.StartBaseLine.Y, 1)).OrderByDescending(g => g.Key)
        .Select(g => string.Concat(g.OrderBy(l => l.StartBaseLine.X).Select(l => l.Value))))];
}
