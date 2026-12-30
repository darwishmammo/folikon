using System.Text;
using Folikon;
using Folikon.EInvoice;

namespace Examples;

/// <summary>
/// The page of an electronic invoice, built with the same methods as every other document. AttachInvoice adds the data, and
/// GetTotals gives the amounts that are in them. By law, the page has to show everything that is in the data.
/// </summary>
public static class StudioDesign
{
    private static readonly Color Night = Color.FromHex("#12303B"), White = new(255, 255, 255), Pale = Color.FromHex("#BFE3DC"), Sand = Color.FromHex("#F4F1EA");

    private static readonly ImageSource Band = ImageSource.FromBytes(Encoding.UTF8.GetBytes("""
        <svg viewBox="0 0 210 297" xmlns="http://www.w3.org/2000/svg">
          <linearGradient id="light"><stop offset="0" stop-color="#12303B"/><stop offset="1" stop-color="#1E6B66"/></linearGradient>
          <path d="M0 0H210V58Q150 74 95 64T0 66Z" fill="url(#light)"/>
        </svg>
        """), "band.svg");

    /// <exception cref="NotSupportedException">The invoice has something that this design does not show.</exception>
    public static PdfDocument Create(Invoice invoice)
    {
        // Better no invoice than one that hides something.
        if (!ShowsEverythingOf(invoice))
            throw new NotSupportedException($"The invoice {invoice.Number} has something that this design does not show. Add it to the page and to OnlyWhatIsShown.");

        return Pdf.Create(doc =>
        {
            doc.Title($"Rechnung {invoice.Number}").Culture(invoice.Culture).Author(invoice.Seller.Name);
            doc.AttachInvoice(invoice);
            var (totals, format) = (invoice.GetTotals(), doc.Format);
            // If nothing is due, nobody should be asked to pay by mistake. The data have only the terms then as well.
            var payment = totals.Due > 0 ? invoice.Payment ?? new() : new Payment { Terms = invoice.Payment?.Terms };
            string Money(decimal value) => format.Money(value, invoice.Currency);

            doc.Theme(new Theme { Accent = Night, TextSize = 9.5, StrongLines = Night, TableHeader = White });
            doc.Margins(top: 16.Mm, right: 20.Mm, bottom: 16.Mm, left: 20.Mm).FirstPageBackground(Band);
            doc.Footer(f => f.Row(r =>
            {
                r.Item(c => c.Paragraph($"{invoice.Seller.Name}, USt-IdNr. {invoice.Seller.VatId}"));
                r.Fit(c => c.PageNumbers("Seite {0} von {1}"));
            }));

            doc.Row(r =>
            {
                r.Item(c =>
                {
                    c.Paragraph(invoice.Seller.Name).Size(11).Bold().Color(Pale).SpaceAfter(14);
                    c.Heading($"Rechnung {invoice.Number}").Size(24).Color(White).SpaceAfter(0);
                });
                // Screen readers skip the footer, so the tax number is here as well.
                r.Fit(c =>
                {
                    c.Paragraph($"{Address(invoice.Seller)}\nUSt-IdNr. {invoice.Seller.VatId}").Color(Pale).AlignRight().SpaceAfter(0);
                    if (invoice.Seller.Email is { } email) c.Paragraph(email).Link($"mailto:{email}").Color(Pale).AlignRight();
                });
            });
            doc.Space(31.Mm);

            doc.Row(r =>
            {
                r.Gap(10.Mm);
                r.Share(3, c => Fact(c, "Für", $"{invoice.Buyer.Name}\n{Address(invoice.Buyer)}"));
                r.Share(2, c =>
                {
                    Fact(c, "Rechnungsdatum", format.Date(invoice.Date));
                    Fact(c, "Ihre Bestellung", invoice.References.Order);
                });
                r.Share(3, c =>
                {
                    if (invoice.Period is { From: { } from, To: { } to }) Fact(c, "Leistungszeitraum", $"{format.Date(from)} bis {format.Date(to)}");
                    if (invoice.DeliveryDate is { } delivery) Fact(c, "Lieferdatum", format.Date(delivery));
                    Fact(c, "Ihre Referenz", invoice.References.Buyer);
                });
            });
            doc.Space(8.Mm);

            doc.Table(t =>
            {
                t.Columns(ColumnSize.Share(1), ColumnSize.Fit, ColumnSize.Fit, ColumnSize.Fit, ColumnSize.Fit);
                t.HeaderRow(r => { r.Cell("Leistung"); r.Cell("Menge").AlignRight(); r.Cell("Einzelpreis").AlignRight(); r.Cell("USt.").AlignRight(); r.Cell("Betrag").AlignRight(); });
                foreach (var amounts in totals.Lines)
                {
                    var line = amounts.Line;
                    t.Row(r =>
                    {
                        r.Cell(c =>
                        {
                            c.Paragraph(line.Name).Bold().SpaceAfter(1);
                            foreach (var text in new[] { line.Description, line.Note, line.ArticleNumber is { } number ? $"Art.-Nr. {number}" : null })
                                if (text is not null) c.Paragraph(text).SpaceAfter(1);
                            foreach (var discount in amounts.Discounts)
                                c.Paragraph($"{discount.Reason}{(discount.Fraction is { } share ? $" {format.Percent(share)}" : "")}: {Money(-discount.Amount)} von {Money(discount.Base)}");
                        });
                        r.Cell(line.Unit == Unit.LumpSum && line.Quantity == 1 ? "pauschal" : $"{format.Number(line.Quantity)} {Units[line.Unit]}").AlignRight().NoWrap();
                        // Prices can have more decimals than amounts, such as 0.0125 for a paper clip.
                        r.Cell(format.Money(line.UnitPrice, invoice.Currency, Math.Max(line.UnitPrice.Scale, format.Decimals(invoice.Currency)))).AlignRight().NoWrap();
                        r.Cell(format.Percent(line.Vat.Rate)).AlignRight().NoWrap();
                        r.Cell(Money(amounts.Net)).AlignRight().NoWrap();
                    });
                }
            });

            // Payment and totals stay on one page.
            doc.KeepTogether(k => k.Row(r =>
            {
                r.Gap(10.Mm);
                r.Item(c => c.Box(b =>
                {
                    b.Paragraph(totals.Due <= 0 ? "Nichts mehr zu zahlen" : payment.DueDate is { } due ? $"Bitte bis {format.LongDate(due)} zahlen" : "Zahlung").Bold();
                    foreach (var early in payment.EarlyPayments) b.Paragraph($"{format.Percent(early.Discount)} Skonto bei Zahlung bis {format.Date(early.Until)}");
                    b.Paragraph(payment.Terms);
                    if (payment.Iban is null) return;
                    b.Paragraph($"IBAN {string.Join(' ', payment.Iban.Chunk(4).Select(c => new string(c)))}").SpaceAfter(0);
                    if (payment.Bic is not null) b.Paragraph($"BIC {payment.Bic}").SpaceAfter(0);
                    if (payment.AccountName is not null) b.Paragraph($"Konto von {payment.AccountName}").SpaceAfter(0);
                    b.Paragraph($"Verwendungszweck {payment.Reference ?? invoice.Number}");
                }).Background(Sand).Padding(5.Mm));
                r.Item(c =>
                {
                    c.Table(t =>
                    {
                        t.Columns(ColumnSize.Share(1), ColumnSize.Fit);
                        Sum(t.Row, "Summe netto", totals.Net);
                        foreach (var vat in totals.VatAmounts) Sum(t.Row, $"{format.Percent(vat.Vat.Rate)} USt. auf {Money(vat.Base)}", vat.Amount);
                        Sum(t.SubtotalRow, "Summe brutto", totals.Gross);
                        if (totals.Prepaid != 0) Sum(t.SubtotalRow, "Schon bezahlt", -totals.Prepaid);
                        Sum(t.TotalRow, "Zu zahlen", totals.Due);
                    });
                    // Why there is no tax, which the law wants to be on the page.
                    foreach (var vat in totals.VatAmounts) c.Paragraph(vat.Vat.Reason ?? Reasons.GetValueOrDefault(vat.Vat));
                });
            }));

            void Sum(Func<Action<FreeRowBuilder>, FreeRowBuilder> row, string label, decimal amount) => row(r => { r.Cell(label).RowHeader(); r.Cell(Money(amount)).AlignRight().NoWrap(); });

            string Address(Party party)
            {
                var a = party.Address;
                // The country only if it is another one, as in "AT-1010 Wien".
                string?[] lines = [a.Line1, a.Line2, a.Line3, $"{(a.Country == invoice.Seller.Address.Country ? "" : a.Country + "-")}{a.PostalCode} {a.City}", party == invoice.Seller ? null : party.VatId];
                return string.Join('\n', lines.Where(l => l is not null));
            }
        });
    }

    private static bool ShowsEverythingOf(Invoice invoice)
    {
        var data = invoice.ToXml();
        try { return OnlyWhatIsShown(invoice).ToXml().SequenceEqual(data); }
        // What is not shown can be something that a rule asks for.
        catch (InvoiceException) { return false; }
    }

    /// <summary>
    /// A copy that has only what is on the page. If it makes other data than the invoice, the page would hide something.
    /// Whoever adds something to the page adds it here as well.
    /// </summary>
    private static Invoice OnlyWhatIsShown(Invoice i) => new()
    {
        Number = i.Number, Date = i.Date, Culture = i.Culture, Currency = i.Currency, DeliveryDate = i.DeliveryDate, Period = i.Period, Prepaid = i.Prepaid,
        // The page asks for a transfer. If the money is collected instead, the buyer would pay twice.
        Payment = i.Payment is { } payment ? payment with { DirectDebit = null, Card = null } : null,
        // The electronic address says where to send the file, which readers of the page do not need.
        Seller = new() { Name = i.Seller.Name, Address = OnlyWhatIsShown(i.Seller.Address), VatId = i.Seller.VatId, Email = i.Seller.Email, ElectronicAddress = i.Seller.ElectronicAddress },
        Buyer = new() { Name = i.Buyer.Name, Address = OnlyWhatIsShown(i.Buyer.Address), VatId = i.Buyer.VatId, ElectronicAddress = i.Buyer.ElectronicAddress },
        References = new() { Order = i.References.Order, Buyer = i.References.Buyer },
        Lines =
        [
            .. i.Lines.Select(l => new InvoiceLine(l.Name, l.Quantity, Units.ContainsKey(l.Unit) || l is { Quantity: 1 } && l.Unit == Unit.LumpSum ? l.Unit : Unit.Other("ZZ", "?"), l.UnitPrice, l.Vat)
                { Description = l.Description, Note = l.Note, ArticleNumber = l.ArticleNumber, Discounts = l.Discounts }),
        ],
    };

    private static Address OnlyWhatIsShown(Address a) => new(a.Line1, a.PostalCode, a.City, a.Country) { Line2 = a.Line2, Line3 = a.Line3 };

    private static readonly Dictionary<Unit, string> Units = new() { [Unit.Piece] = "Stück", [Unit.Hour] = "Std.", [Unit.Day] = "Tage", [Unit.Month] = "Monate" };

    private static readonly Dictionary<Vat, string> Reasons = new()
    {
        [Vat.ReverseCharge] = "Steuerschuldnerschaft des Leistungsempfängers",
        [Vat.IntraEuSupply] = "Steuerfreie innergemeinschaftliche Lieferung",
        [Vat.Export] = "Steuerfreie Ausfuhrlieferung",
    };

    private static void Fact(ContainerBuilder c, string label, string? value)
    {
        if (value is null) return;
        c.Paragraph(label).Size(8).Color(Color.FromHex("#5B6B70")).SpaceAfter(1);
        c.Paragraph(value);
    }
}
