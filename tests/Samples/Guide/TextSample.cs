namespace Folikon.Samples.Guide;

internal static class TextSample
{
    public static PdfDocument Create(string folder)
    {
        var document = Pdf.Create(doc =>
        {
            doc.Title("House rules").Culture("en-GB");
            doc.Theme(new Theme { Accent = Color.FromHex("#0B6E4F"), TextSize = 11, ParagraphSpacing = 6.Pt });

            doc.Heading("House rules");
            doc.Paragraph(p => p.Text("Breakfast is from ").Text("7 to 10").Bold().Text(". ").Text("Later on request.").Italic());

            doc.Heading("Good to know", 2);
            doc.List(l =>
            {
                l.Item("Please leave the key at the reception.");
                l.Item(i =>
                {
                    i.Paragraph("If something is missing:");
                    i.NumberedList(n => n.Item("Call 9 from your room.").Item("Ask for the night porter."));
                });
            });

            doc.Paragraph(p => p.Text("More on ").Text("our website").Link("https://www.example.org/").Text(", or under ")
                .Text("Contact").LinkTo("contact").Text("."));
            doc.Paragraph("Bon séjour !").Language("fr").AlignCenter();
            doc.Heading("Contact", 2).Anchor("contact");
            doc.Paragraph("hello@example.org").Link("mailto:hello@example.org?subject=Question about my stay");
            doc.Paragraph("Prices include VAT.").Size(8).Color(Color.FromHex("#667085"));
        });
        document.Save(Path.Combine(folder, "rules.pdf"));
        return document;
    }
}
