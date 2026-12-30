using System.Text.RegularExpressions;

namespace Folikon.EInvoice.Design;

/// <summary>
/// The ready-made design. It is made for reading on a screen: what to pay, until when and to which account is visible
/// at once. Everything that is in the data also has a place here, because the specification asks for it.
/// </summary>
internal sealed partial class ModernDesign
{
    private const double TextSize = 9.5, SmallSize = 8, PaymentSize = 8.5, FooterSize = 7, TitleSize = 26, CardSize = 15, TotalSize = 12, SmallestSize = 7, TotalsWidth = 200, Spacing = 8;
    private const char NoBreakSpace = '\u00A0';

    /// <summary>More are not possible, because all lines that are exempt need the same reason.</summary>
    private const string Signs = "¹²³⁴";

    /// <summary>The longest real ones have 14 characters, and some people add spaces.</summary>
    private const int LongestVatId = 20;

    private static readonly Color White = new(255, 255, 255), Grey = Color.FromHex("#667085"), Hairline = Color.FromHex("#D0D5DD");

    private readonly Invoice _invoice;
    private readonly InvoiceDesign _design;
    private readonly Labels _labels;
    private readonly Formats _formats;
    private readonly InvoiceTotals _totals;
    private readonly PaymentDetails _payment;
    private readonly List<string> _reasons;
    private readonly bool _isCredit, _showsCountries;
    private readonly Color _accent, _accentText, _pale, _greyOnPale, _onAccent, _labelOnAccent;

    private ModernDesign(Invoice invoice, InvoiceDesign design, Labels labels)
    {
        (_invoice, _design, _labels, _formats, _totals) = (invoice, design, labels, Formats.For(invoice.Culture), invoice.GetTotals());
        _payment = PaymentDetails.Of(invoice, _totals);
        _isCredit = invoice.Kind == InvoiceKind.CreditNote;
        // In the order of the lines. A charge can have one that no line has.
        _reasons = [.. _totals.Lines.Select(l => l.Line.Vat).Concat(_totals.VatAmounts.Select(v => v.Vat)).Select(v => Labels.ReasonFor(v, labels)).OfType<string>().Distinct()];
        string?[] countries = [invoice.Seller.Address.Country, invoice.Buyer.Address.Country, invoice.DeliveryPlace?.Address.Country];
        _showsCountries = countries.OfType<string>().Distinct().Skip(1).Any();

        _accent = design.Accent;
        _pale = Contrast.Mix(_accent, White, 0.07);
        _accentText = Contrast.Readable(_accent, _pale);
        _greyOnPale = Contrast.Readable(Color.FromHex("#5B6578"), _pale);
        _onAccent = Contrast.On(_accent);
        var label = Contrast.Mix(_accent, White, 0.25);
        _labelOnAccent = Contrast.Readable(label, _accent) == label ? label : _onAccent;
    }

    private string Title => _isCredit ? _labels.CreditNote : _labels.Invoice;

    /// <summary>True if the buyer has paid too much, or gave back more than they bought.</summary>
    private bool IsOverpaid => !_isCredit && _totals.Due < 0;

    /// <summary>True if the seller charges the buyer's card, and has not done it yet.</summary>
    private bool IsCharged => _payment is { Card: not null, IsPaidByCard: false };

    private string DueLabel => _isCredit ? _labels.AmountCredited : IsOverpaid ? _labels.CreditBalance : _payment.DirectDebit is not null ? _labels.AmountDebited : IsCharged ? _labels.AmountCharged : _labels.AmountDue;

    private string DayLabel => _payment.DirectDebit is not null ? _labels.DebitedOn : IsCharged ? _labels.ChargedOn : _labels.PayBy;

    /// <summary>How the invoice is paid, or null if it only has terms in the seller's own words.</summary>
    private string? PaymentHeading => _payment.DirectDebit is not null ? _labels.ByDirectDebit : IsCharged ? _labels.ByCard : _payment.IsPaidByCard ? _labels.PaidByCard
        : _payment is { DueDate: null, Iban: null, Reference: null } ? null : _labels.HowToPay;

    private decimal DueAmount => IsOverpaid ? -_totals.Due : _totals.Due;

    public static PdfDocument Create(Invoice invoice, InvoiceDesign design)
    {
        // First of all, so that nothing below meets missing or impossible values.
        invoice.Verify();
        var labels = Labels.Get(invoice.Culture) ?? throw new InvoiceException(new InvoiceProblem("FOL121",
            $"The ready-made design has texts in German, French and English, but not for '{invoice.Culture}'. Use one of these for Culture, or make your own layout and add the data with doc.AttachInvoice(invoice)."));
        return Pdf.Create(new ModernDesign(invoice, design, labels).Build);
    }

    private void Build(DocumentBuilder doc)
    {
        doc.Title($"{Title} {_invoice.Number}").Culture(_invoice.Culture).Author(_invoice.Seller.Name.ReplaceLineEndings(" "));
        if (_design.Created is { } created) doc.Created(created);
        doc.AttachInvoice(_invoice, _design.Relationship);
        // All distances are given where they belong, so the theme adds none.
        doc.Theme(new Theme { Font = _design.Font, Fallbacks = _design.Fallbacks, TextSize = TextSize, ParagraphSpacing = 0, Accent = _accentText, Links = _accentText, TableHeader = White, StrongLines = _accentText, Lines = Hairline });
        if (_design.ReplacesMissingCharacters) doc.ReplaceMissingCharacters();
        doc.Margins(top: 16.Mm, right: 18.Mm, bottom: 11.Mm, left: 18.Mm);
        doc.FirstPageHeader(_ => { });
        doc.Header(h => h.Row(r =>
        {
            r.Fit(c => c.Paragraph($"{Title} {_invoice.Number}").Color(_accentText).Bold());
            r.Item(c => c.Paragraph(_invoice.Seller.Name).AlignRight());
        }));
        doc.Footer(AddFooter);

        AddTop(doc);
        AddCards(doc);
        AddPartiesAndDetails(doc);
        AddLines(doc);
        AddTotals(doc);
        AddNotes(doc);
    }

    private void AddTop(DocumentBuilder doc)
    {
        var seller = _invoice.Seller;
        doc.Row(r =>
        {
            r.Item(c =>
            {
                if (_design.Logo is { } logo) c.Image(logo, seller.Name).Width(50.Mm).Height(18.Mm);
                else c.Paragraph(seller.Name).Size(CardSize).Bold().Color(_accentText);
            });
            r.Fit(c =>
            {
                c.Heading(Title).Size(TitleSize).AlignRight().NoWrap().SpaceAfter(0);
                c.Paragraph(Labels.Fill(_labels.Number, _invoice.Number)).AlignRight().Color(Grey);
            });
        });
        doc.Space(Spacing);
        // Screen readers skip the footer, so the sender is here as well.
        string?[] sender = [seller.Name, .. AddressLines(seller.Address), seller.VatId is null ? null : Labels.Fill(_labels.VatId, seller.VatId)];
        doc.Paragraph(string.Join(" · ", sender.OfType<string>())).Size(FooterSize).Color(Grey);
        doc.Space(12);
    }

    private void AddCards(DocumentBuilder doc)
    {
        doc.Row(r =>
        {
            r.Gap(Spacing);
            Card(DueLabel, Money(DueAmount), isStrong: true);
            if (_payment.DueDate is { } due) Card(DayLabel, _formats.Date(due));
            if (_payment.PaidOn is { } paid) Card(_labels.PaidOn, _formats.Date(paid));
            Card(_isCredit ? _labels.Date : _labels.InvoiceDate, _formats.Date(_invoice.Date));

            void Card(string label, string value, bool isStrong = false) => r.Item(c => c.Box(b =>
            {
                b.Paragraph(label).Size(SmallSize).Color(isStrong ? _labelOnAccent : _greyOnPale).SpaceAfter(1);
                b.Paragraph(value).Size(SizeFor(CardSize, room: 15, value)).Bold().Color(isStrong ? _onAccent : _accentText).NoWrap();
            }).Background(isStrong ? _accent : _pale).Padding(9, 11));
        });
        doc.Space(16);
    }

    private void AddPartiesAndDetails(DocumentBuilder doc)
    {
        var buyer = _invoice.Buyer;
        doc.Row(r =>
        {
            r.Item(c =>
            {
                Label(c, _labels.BillTo);
                Lines(c, [buyer.Name, buyer.ContactName, .. AddressLines(buyer.Address)]);
                // Next to very long words, this column gets narrow. People copy this number, so it stays in one piece.
                if (buyer.VatId is { } vatId)
                {
                    var line = c.Paragraph(Labels.Fill(_labels.VatId, vatId));
                    if (vatId.Length <= LongestVatId) line.NoWrap();
                }
                Lines(c, [CompanyNumber(buyer.CompanyId), buyer.Phone]);
                if (buyer.Email is { } email) c.Paragraph(p => AddWithLink(p, email));
                if (_invoice.DeliveryPlace is not { } place) return;
                c.Space(Spacing);
                Label(c, _labels.DeliverTo);
                Lines(c, [place.Name, .. AddressLines(place.Address)]);
            });
            r.Item(c =>
            {
                var details = Details().ToList();
                if (details.Count == 0) return;
                Label(c, _labels.Details);
                // As wide as the longest label, so that all values start below each other.
                var width = 10 + 5.8 * details.Max(d => d.Label.Length);
                foreach (var (label, value) in details)
                {
                    c.Row(d =>
                    {
                        d.Gap(0);
                        d.Item(width, l => l.Paragraph(label));
                        d.Item(v => v.Paragraph(value));
                    });
                }
            });
        });
        doc.Space(12);

        void Label(ContainerBuilder c, string text) => c.Paragraph(text).Size(SmallSize).Color(Grey).SpaceAfter(2).KeepWithNext();
        static void Lines(ContainerBuilder c, IEnumerable<string?> lines)
        {
            var text = string.Join('\n', lines.OfType<string>());
            if (text.Length > 0) c.Paragraph(text);
        }
    }

    private IEnumerable<(string Label, string Value)> Details()
    {
        var references = _invoice.References;
        (string, string?)[] all =
        [
            (_labels.DeliveryDate, _invoice.DeliveryDate is { } date ? _formats.Date(date) : null),
            (_labels.Period, PeriodText(_invoice.Period)),
            (_labels.CustomerNumber, _invoice.Buyer.Number),
            (_labels.BuyerReference, references.Buyer),
            (_labels.Order, references.Order),
            (_labels.SalesOrder, references.SalesOrder),
            (_labels.Contract, references.Contract),
            (_labels.Project, references.Project),
            (_labels.DeliveryNote, references.DeliveryNote),
            .. _invoice.PrecedingInvoices.Select(p => (_labels.PrecedingInvoice, (string?)(p.Date is { } d ? Labels.Fill(_labels.NumberAndDate, p.Number, _formats.Date(d)) : p.Number))),
            (_labels.SupplierNumber, _invoice.Seller.Number),
        ];
        return all.Where(d => d.Item2 is not null).Select(d => (d.Item1, d.Item2!));
    }

    private void AddLines(DocumentBuilder doc) => doc.Table(t =>
    {
        t.Columns(ColumnSize.Fit, ColumnSize.Share(1), ColumnSize.Fit, ColumnSize.Fit, ColumnSize.Fit, ColumnSize.Fit);
        t.HeaderRow(r =>
        {
            r.Cell(_labels.Position).NoWrap();
            r.Cell(_labels.Description);
            foreach (var label in new[] { _labels.Quantity, _labels.Price, _labels.VatRate, _labels.Amount }) r.Cell(label).AlignRight().NoWrap();
        });
        foreach (var amounts in _totals.Lines)
        {
            var line = amounts.Line;
            t.Row(r =>
            {
                r.Cell(amounts.Id).NoWrap();
                r.Cell(c => AddDescription(c, amounts));
                r.Cell(QuantityText(line.Quantity, line.Unit)).AlignRight().NoWrap();
                r.Cell(c =>
                {
                    c.Paragraph(PriceText(line.UnitPrice)).AlignRight().NoWrap();
                    if (line.PriceQuantity != 1) c.Paragraph(Labels.Fill(_labels.PriceFor, QuantityText(line.PriceQuantity, line.Unit))).AlignRight().NoWrap().Size(SmallSize).Color(Grey);
                });
                r.Cell((line.Vat.Category == "O" ? "–" : _formats.Percent(line.Vat.Rate)) + (SignOf(Labels.ReasonFor(line.Vat, _labels)) is { } sign ? $"{NoBreakSpace}{sign}" : "")).AlignRight().NoWrap();
                r.Cell(Money(amounts.Net)).AlignRight().NoWrap();
            });
        }
    });

    private void AddDescription(ContainerBuilder cell, LineAmounts amounts)
    {
        var line = amounts.Line;
        cell.Paragraph(line.Name);
        string?[] numbers = [Filled(_labels.ArticleNumber, line.ArticleNumber), Filled(_labels.BuyerArticleNumber, line.BuyerArticleNumber), line.Gtin is null ? null : $"GTIN {line.Gtin}", Filled(_labels.OrderLine, line.OrderLine)];
        string?[] small =
        [
            line.Description, line.Note, string.Join(" · ", numbers.OfType<string>().Select(Joined)), PeriodText(line.Period),
            .. amounts.Discounts.Select(d => AdjustmentText(_labels.Discount, d)), .. amounts.Charges.Select(c => AdjustmentText(_labels.Charge, c)),
        ];
        foreach (var text in small.Where(s => !string.IsNullOrEmpty(s))) cell.Paragraph(text).Size(SmallSize).Color(Grey);
    }

    /// <summary>For example "abzüglich 10 % Rabatt (37,80 €)" or "abzüglich 5,00 € Kulanz".</summary>
    private string AdjustmentText(string label, AdjustmentAmount adjustment) => adjustment.Fraction is { } fraction
        ? $"{Labels.Fill(label, _formats.Percent(fraction), adjustment.Reason)} ({Money(adjustment.Amount)})"
        : Labels.Fill(label, Money(adjustment.Amount), adjustment.Reason);

    private void AddTotals(DocumentBuilder doc) => doc.KeepTogether(k =>
    {
        k.Space(14);
        k.Row(r =>
        {
            r.Gap(20);
            r.Item(AddPayment);
            r.Item(TotalsWidth, AddAmounts);
        });
        // The law asks for these words. Where VAT is charged, there is nothing to explain.
        foreach (var reason in _reasons)
        {
            k.Space(Spacing);
            k.Paragraph(SignOf(reason) is { } sign ? $"{sign}{NoBreakSpace}{reason}" : reason);
        }
        if (!Notes.Any() && _invoice.SupportingDocuments.Count == 0) AddSender(k, Spacing);
    });

    /// <summary>What connects a line with the reason why it has no VAT. With only one reason, nothing is needed.</summary>
    private char? SignOf(string? reason) => reason is null || _reasons.Count < 2 ? null : Signs[_reasons.IndexOf(reason)];

    private void AddPayment(ContainerBuilder place)
    {
        if (_payment is { Terms: null, Iban: null, Reference: null, DirectDebit: null, Card: null }) return;
        place.Box(b =>
        {
            if (PaymentHeading is { } heading) b.Paragraph(heading).Bold().Color(_accentText).SpaceAfter(3);
            if (_payment.Terms is not null) b.Paragraph(_payment.Terms).Size(PaymentSize);
            (string Label, string? Value, bool IsBold)[] account =
            [
                (_labels.BuyerAccount, Grouped(_payment.DirectDebit?.Iban), false),
                (_labels.MandateReference, _payment.DirectDebit?.MandateReference, false),
                (_labels.CreditorId, _payment.DirectDebit?.CreditorId, false),
                (_labels.Card, _payment.Card is { } card ? $"…{NoBreakSpace}{card.LastDigits}" : null, false),
                (_labels.CardHolder, _payment.Card?.Holder, false),
                (_labels.AccountHolder, _payment.AccountName, false),
                ("IBAN", Grouped(_payment.Iban), true),
                ("BIC", _payment.Bic, false),
                (_labels.PaymentReference, _payment.Reference, true),
            ];
            var given = account.Where(a => a.Value is not null).ToList();
            if (given.Count == 0) return;
            if (_payment.Terms is not null) b.Space(Spacing);
            b.Paragraph(p =>
            {
                foreach (var (i, (label, value, isBold)) in given.Index())
                {
                    if (i > 0) p.LineBreak();
                    p.Text(label + " ").Color(_greyOnPale).Text(value);
                    if (isBold) p.Bold();
                }
            }).Size(PaymentSize);
        }).Background(_pale).Padding(10);

        // As people read and compare these long numbers.
        static string? Grouped(string? iban) => iban is null ? null : string.Join(NoBreakSpace, iban.Chunk(4).Select(g => new string(g)));
    }

    private void AddAmounts(ContainerBuilder place)
    {
        if (_totals.Discounts.Count + _totals.Charges.Count > 0)
        {
            Row(_labels.Subtotal, _totals.LineTotal);
            foreach (var discount in _totals.Discounts) Row(Describe(_labels.Discount, discount), -discount.Amount);
            foreach (var charge in _totals.Charges) Row(Describe(_labels.Charge, charge), charge.Amount);
        }
        Row(_labels.Net, _totals.Net);
        // Something that VAT does not cover has no rate. The reason is below.
        foreach (var vat in _totals.VatAmounts.Where(v => v.Vat.Category != "O"))
            Row(Labels.Fill(_labels.VatOn, _formats.Percent(vat.Vat.Rate), Money(vat.Base)), vat.Amount);
        if (_totals.Prepaid != 0)
        {
            Row(_labels.Total, _totals.Gross, isBold: true);
            Row(_labels.Prepaid, -_totals.Prepaid);
        }
        var (label, amount) = _totals.Prepaid == 0 ? (_labels.Total, _totals.Gross) : (DueLabel, DueAmount);
        var text = Money(amount);
        // The words for collecting are longer than "Zu zahlen", but belong on one line as well.
        var size = SizeFor(TotalSize, room: 24, _payment.DirectDebit is not null || IsCharged ? Joined(label) : label, text);
        place.Box(b => b.Row(r =>
        {
            r.Item(c => c.Paragraph(label).Bold().Color(_onAccent).Size(size));
            r.Fit(c => c.Paragraph(text).Bold().Color(_onAccent).Size(size).AlignRight().NoWrap());
        })).Background(_accent).Padding(7, 9);

        void Row(string label, decimal amount, bool isBold = false)
        {
            var text = Money(amount);
            var size = SizeFor(TextSize, room: 33, label, text);
            place.Row(r =>
            {
                r.Item(c => { var p = c.Paragraph(label).Size(size); if (isBold) p.Bold(); });
                r.Fit(c => { var p = c.Paragraph(text).Size(size).AlignRight().NoWrap(); if (isBold) p.Bold(); });
            });
            place.Space(Spacing);
        }

        // If there are several rates, it matters which of them a discount belongs to.
        string Describe(string label, AdjustmentAmount adjustment)
        {
            var text = Labels.Fill(label, adjustment.Fraction is { } fraction ? _formats.Percent(fraction) : "", adjustment.Reason).Replace("  ", " ", StringComparison.Ordinal);
            return _totals.VatAmounts.Count > 1 ? $"{text} {Joined($"({_labels.VatRate} {_formats.Percent(adjustment.Vat.Rate)})")}" : text;
        }
    }

    private IEnumerable<InvoiceNote> Notes => FrenchDetails.AllNotes(_invoice, _payment);

    private void AddNotes(DocumentBuilder doc)
    {
        ParagraphBuilder? last = null;
        foreach (var note in Notes)
        {
            doc.Space(Spacing);
            last = doc.Paragraph(note.Text);
        }
        if (_invoice.SupportingDocuments.Count > 0)
        {
            doc.Space(Spacing);
            last = doc.Paragraph(p =>
            {
                p.Text(_labels.SupportingDocuments).Bold();
                foreach (var document in _invoice.SupportingDocuments) p.Text($"\n{document.FileName}{(document.Description is { } text ? ": " + text : "")}");
            });
        }
        if (last is null) return;
        last.SpaceAfter(Spacing).KeepWithNext();
        AddSender(doc, spaceBefore: 0);
    }

    /// <summary>
    /// Screen readers skip the footer. What is only there comes here once more: at the end, so that nobody has to listen to it
    /// before the amounts. It stays with what is before it, because a page with nothing else would look like a mistake.
    /// </summary>
    private void AddSender(ContainerBuilder c, double spaceBefore)
    {
        var seller = _invoice.Seller;
        string?[] all = [.. (seller.LegalInformation ?? "").ReplaceLineEndings("\n").Split('\n'), Filled(_labels.TaxNumber, seller.TaxNumber), CompanyNumber(seller.CompanyId), seller.ContactName, seller.Phone, seller.Email, _design.Website];
        var parts = all.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!).ToList();
        if (parts.Count == 0) return;
        c.Space(spaceBefore);
        c.Paragraph(p =>
        {
            foreach (var (i, part) in parts.Index())
            {
                if (i > 0) p.Text(" · ");
                AddWithLink(p, part);
            }
        }).Size(FooterSize).Color(Grey);
    }

    /// <summary>Adds a text, and a link if it is an e-mail address or a website. Any text can be in these fields.</summary>
    private static void AddWithLink(TextBuilder p, string text)
    {
        p.Text(text);
        var address = MailAddress().IsMatch(text) ? "mailto:" + text : !WebAddress().IsMatch(text) ? null : text.Contains("://", StringComparison.Ordinal) ? text : "https://" + text;
        if (address is null) return;
        try { p.Link(address); }
        // It only looked like one.
        catch (DocumentException) { }
    }

    /// <summary>One address, without the signs that would add other receivers or a text.</summary>
    [GeneratedRegex(@"^[^\s@?&%#,;:/<>""\\]+@[^\s@?&%#,;:/<>""\\.]+(\.[^\s@?&%#,;:/<>""\\.]+)+\z")]
    private static partial Regex MailAddress();

    [GeneratedRegex(@"^(https?://)?[^\s@?&%#,;:/<>""\\.]+(\.[^\s@?&%#,;:/<>""\\.]+)+(/[^\s<>""\\]*)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex WebAddress();

    private void AddFooter(ContainerBuilder footer)
    {
        var seller = _invoice.Seller;
        string?[][] columns =
        [
            [seller.Name, .. AddressLines(seller.Address)],
            [seller.LegalInformation, Filled(_labels.VatId, seller.VatId), Filled(_labels.TaxNumber, seller.TaxNumber), CompanyNumber(seller.CompanyId)],
            [seller.ContactName, seller.Phone, seller.Email, _design.Website],
        ];
        footer.Row(r =>
        {
            foreach (var column in columns) r.Item(c => c.Paragraph(string.Join('\n', column.OfType<string>())).Size(FooterSize));
            r.Fit(c => c.PageNumbers("{0} / {1}").Size(FooterSize).AlignRight()).AlignBottom();
        });
    }

    private IEnumerable<string> AddressLines(Address address)
    {
        string?[] lines = [address.Line1, address.Line2, address.Line3, $"{address.PostalCode} {address.City}".Trim(), address.Region, _showsCountries ? CountryNames.Get(address.Country, _labels.Language) : null];
        return lines.Where(l => !string.IsNullOrEmpty(l))!;
    }

    private string? CompanyNumber(CompanyId? company) => company switch
    {
        null => null,
        { Scheme: CompanyId.SirenScheme } => $"SIREN {company.Value}",
        _ => Labels.Fill(_labels.CompanyNumber, company.Value),
    };

    private string? PeriodText(Period? period) => period is null ? null
        : $"{(period.From is { } from ? _formats.Date(from) : "")} – {(period.To is { } to ? _formats.Date(to) : "")}".Trim();

    private string QuantityText(decimal quantity, Unit unit) => $"{_formats.Number(quantity)}{NoBreakSpace}{unit.LabelIn(_labels.Language, quantity)}";

    private string Money(decimal amount) => _formats.Money(amount, _invoice.Currency);

    /// <summary>With all decimals, because prices can be below a cent.</summary>
    private string PriceText(decimal price)
    {
        // Dividing by 1 with as many decimals as possible removes zeros at the end.
        var decimals = (price / 1.0000000000000000000000000000m).Scale;
        return _formats.Money(price, _invoice.Currency, Math.Max(decimals, _formats.Decimals(_invoice.Currency)));
    }

    /// <summary>Keeps words that belong together on one line, if it is long enough.</summary>
    private static string Joined(string text) => text.Replace(' ', NoBreakSpace);

    private static string? Filled(string label, string? value) => value is null ? null : Labels.Fill(label, value);

    /// <summary>
    /// Makes texts with long amounts smaller, because their place cannot grow and amounts must not be divided. Very long
    /// words are divided instead, because nobody can read what is smaller than <see cref="SmallestSize"/>.
    /// </summary>
    /// <param name="usual">The size that the texts have if they fit.</param>
    /// <param name="room">How many digits of this size fit next to each other.</param>
    /// <param name="texts">The texts, which are next to each other. Lines can end between their words.</param>
    private static double SizeFor(double usual, double room, params ReadOnlySpan<string> texts)
    {
        var needed = 0;
        foreach (var text in texts) needed += text.Split(' ').Max(w => w.Length);
        return needed <= room ? usual : Math.Max(SmallestSize, Math.Round(usual * room / needed, 1));
    }
}
