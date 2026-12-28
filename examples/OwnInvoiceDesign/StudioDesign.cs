using System.Text;
using Folikon;
using Folikon.EInvoice;

namespace Examples;

/// <summary>
/// The page of an electronic invoice, built with the same methods as every other document. AttachInvoice adds the data, and
/// GetTotals gives the amounts that are in them. The page has to show everything that is in the data.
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

    public static PdfDocument Create(Invoice invoice)
    {
        // Better no invoice than one that hides something. Add to the page what your invoices need, then remove it here.
        if (invoice.Kind != InvoiceKind.Invoice || invoice.Discounts.Count + invoice.Charges.Count + invoice.Notes.Count > 0 || invoice.DeliveryPlace is not null
            || invoice.Lines.Any(l => l.Charges.Count > 0 || l.PriceQuantity != 1))
        {
            throw new NotSupportedException("This design does not show credit notes, notes, delivery places, base quantities, and discounts or charges on the whole invoice.");
        }

        return Pdf.Create(doc =>
        {
            doc.Title($"Rechnung {invoice.Number}").Culture(invoice.Culture).Author(invoice.Seller.Name);
            doc.AttachInvoice(invoice);
            var (totals, format) = (invoice.GetTotals(), doc.Format);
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
                r.Fit(c => c.Paragraph($"{Address(invoice.Seller.Address)}\n{invoice.Seller.Email}").Color(Pale).AlignRight());
            });
            doc.Space(31.Mm);

            doc.Row(r =>
            {
                r.Gap(10.Mm);
                r.Share(3, c => Fact(c, "Für", $"{invoice.Buyer.Name}\n{Address(invoice.Buyer.Address)}"));
                r.Share(2, c => Fact(c, "Rechnungsdatum", format.Date(invoice.Date)));
                r.Share(3, c => Fact(c, "Leistungszeitraum", $"{format.Date(invoice.Period!.From!.Value)} bis {format.Date(invoice.Period.To!.Value)}"));
            });
            doc.Space(8.Mm);

            doc.Table(t =>
            {
                t.Columns(ColumnSize.Share(1), ColumnSize.Fit, ColumnSize.Fit, ColumnSize.Fit, ColumnSize.Fit);
                t.HeaderRow(r => { r.Cell("Leistung"); r.Cell("Menge").AlignRight(); r.Cell("Einzelpreis").AlignRight(); r.Cell("USt.").AlignRight(); r.Cell("Betrag").AlignRight(); });
                foreach (var line in totals.Lines)
                {
                    t.Row(r =>
                    {
                        r.Cell(c =>
                        {
                            c.Paragraph(line.Line.Name).Bold().SpaceAfter(1);
                            if (line.Line.Description is { } description) c.Paragraph(description).SpaceAfter(1);
                            foreach (var discount in line.Discounts) c.Paragraph($"{discount.Reason}: {Money(-discount.Amount)} von {Money(discount.Base)}");
                        });
                        r.Cell(line.Line.Unit == Unit.LumpSum ? "pauschal" : $"{format.Number(line.Line.Quantity)} {UnitName(line.Line.Unit)}").AlignRight().NoWrap();
                        r.Cell(Money(line.Line.UnitPrice)).AlignRight().NoWrap();
                        r.Cell(format.Percent(line.Line.Vat.Rate)).AlignRight().NoWrap();
                        r.Cell(Money(line.Net)).AlignRight().NoWrap();
                    });
                }
            });

            // Payment and totals stay on one page.
            doc.KeepTogether(k => k.Row(r =>
            {
                r.Gap(10.Mm);
                r.Item(c => c.Box(b =>
                {
                    b.Paragraph($"Bitte bis {format.LongDate(invoice.Payment!.DueDate!.Value)} überweisen").Bold();
                    b.Paragraph($"IBAN {string.Join(' ', invoice.Payment.Iban!.Chunk(4).Select(c => new string(c)))}\nBIC {invoice.Payment.Bic}\nVerwendungszweck {invoice.Payment.Reference ?? invoice.Number}");
                }).Background(Sand).Padding(5.Mm));
                r.Item(c => c.Table(t =>
                {
                    t.Columns(ColumnSize.Share(1), ColumnSize.Fit);
                    Sum(t.Row, "Summe netto", totals.Net);
                    foreach (var vat in totals.VatAmounts) Sum(t.Row, $"{format.Percent(vat.Vat.Rate)} USt. auf {Money(vat.Base)}", vat.Amount);
                    Sum(t.SubtotalRow, "Summe brutto", totals.Gross);
                    if (totals.Prepaid != 0) Sum(t.SubtotalRow, "Schon bezahlt", -totals.Prepaid);
                    Sum(t.TotalRow, "Zu zahlen", totals.Due);
                }));
            }));

            void Sum(Func<Action<FreeRowBuilder>, FreeRowBuilder> row, string label, decimal amount) => row(r => { r.Cell(label).RowHeader(); r.Cell(Money(amount)).AlignRight().NoWrap(); });
        });
    }

    private static void Fact(ContainerBuilder c, string label, string value)
    {
        c.Paragraph(label).Size(8).Color(Color.FromHex("#5B6B70")).SpaceAfter(1);
        c.Paragraph(value);
    }

    private static string Address(Address a) => $"{a.Line1}\n{a.PostalCode} {a.City}";

    private static string UnitName(Unit unit) => unit == Unit.Day ? "Tage" : unit == Unit.Hour ? "Std." : unit == Unit.Piece ? "Stück" : throw new NotSupportedException($"This design has no name for the unit {unit.Code}.");
}
