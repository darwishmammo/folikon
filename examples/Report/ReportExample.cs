using System.Text;
using Folikon;

namespace Examples;

/// <summary>A report with a cover, contents, a chart, lists and a landscape page. The cooperative and its numbers are made up.</summary>
public static class ReportExample
{
    private static readonly string[] Months = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
    private static readonly Color Green = Color.FromHex("#1D6B4F"), Muted = Color.FromHex("#667085"), Pale = Color.FromHex("#EEF6F2");

    private sealed record Building(string Name, string Anchor, int Flats, decimal[] Heat, string About)
    {
        public decimal Year => Heat.Sum();
    }

    /// <summary>Heat in megawatt hours by month.</summary>
    private static readonly Building[] Buildings =
    [
        new("Mill Lane 1–9", "mill-lane", 54, [71, 63, 52, 33, 15, 6, 5, 5, 12, 31, 50, 66], "The new windows of 2025 show their effect in the first full winter: a fifth less heat than before."),
        new("Harbour Court", "harbour-court", 72, [98, 88, 74, 49, 23, 9, 8, 8, 19, 45, 72, 93], "The oldest boiler of the cooperative is here. It is replaced by a heat pump in summer 2027."),
        new("Garden Row", "garden-row", 28, [22, 19, 15, 9, 4, 2, 2, 2, 3, 9, 15, 20], "Built in 2021. It needs little more than half as much heat per flat as the other two."),
    ];

    public static void Create(string folder)
    {
        var document = Pdf.Create(doc =>
        {
            doc.Title("Heating report 2026").Culture("en-IE").Author("Riverside Housing Cooperative");
            doc.Theme(new Theme { Accent = Green, Links = Green });
            doc.Header(h => h.Paragraph("Heating report 2026").AlignRight());
            doc.Footer(f => f.PageNumbers("Page {0} of {1}").AlignRight());

            doc.Section(Cover);
            doc.Heading("Contents");
            doc.TableOfContents(levels: 2);
            doc.PageBreak();
            Summary(doc);
            foreach (var building in Buildings) Details(doc, building);
            doc.Section(Readings);
        });
        document.Save(Path.Combine(folder, "report.pdf"));

        foreach (var warning in document.Warnings) Console.WriteLine($"{warning.Code}: {warning.Message}");
        Console.WriteLine("report.pdf");
    }

    /// <summary>A section has its own margins and background, and its own header and footer: here none.</summary>
    private static void Cover(SectionBuilder page)
    {
        page.Margins(top: 60.Mm, right: 25.Mm, bottom: 20.Mm, left: 25.Mm).Header(_ => { }).Footer(_ => { });
        page.Background(Svg("cover.svg", """
            <svg viewBox="0 0 210 297" xmlns="http://www.w3.org/2000/svg">
              <path d="M0 190Q60 165 110 185T210 170V297H0Z" fill="#CFE6DB"/><path d="M0 215Q70 195 120 215T210 205V297H0Z" fill="#1D6B4F"/>
            </svg>
            """));
        page.Paragraph("Heating report 2026").Size(34).Bold().Color(Green).SpaceAfter(4);
        page.Paragraph("Riverside Housing Cooperative").Size(14).Color(Muted);
    }

    private static void Summary(DocumentBuilder doc)
    {
        var (heat, flats) = (Buildings.Sum(b => b.Year), Buildings.Sum(b => b.Flats));
        doc.Heading("Summary");
        doc.Paragraph($"Our three buildings used {doc.Format.Number(heat)} MWh of heat in 2026. Most of it was needed from November to March.");
        doc.Row(r =>
        {
            r.Gap(10);
            foreach (var (label, value) in new[] { ("Heat", $"{doc.Format.Number(heat)} MWh"), ("Flats", doc.Format.Number(flats)), ("Heat per flat", $"{doc.Format.Number(heat / flats, 1)} MWh") })
            {
                r.Item(c => c.Box(b =>
                {
                    b.Paragraph(label).Size(8).Color(Muted).SpaceAfter(0);
                    b.Paragraph(value).Size(15).Bold().Color(Green);
                }).Background(Pale).Padding(10));
            }
        });

        var months = Months.Select((_, i) => Buildings.Sum(b => b.Heat[i])).ToArray();
        doc.Image(MonthChart(months, doc.Format), alt: $"Column chart of heat by month in MWh. January is highest with {months.Max()}, July and August are lowest with {months.Min()}.");
        doc.Paragraph("Heat by month in MWh").Size(8.5).Color(Muted).AlignCenter();

        doc.Paragraph("What we do next:").KeepWithNext();
        doc.List(l =>
        {
            l.Item(i => i.Paragraph(p => p.Text("Harbour Court").LinkTo("harbour-court").Text(" gets a heat pump in summer 2027.")));
            l.Item(i =>
            {
                i.Paragraph("Every flat gets a sheet with three hints:");
                i.NumberedList(n => { n.Item("Air the rooms for five minutes instead of tilting the window."); n.Item("Close the curtains at night."); n.Item("Tell us if a radiator stays cold."); });
            });
        });
        doc.Paragraph(p => p.Text("Questions? Write to ").Text("energy@riverside.example").Link("mailto:energy@riverside.example").Text("."));
    }

    private static void Details(DocumentBuilder doc, Building building)
    {
        doc.PageBreak();
        doc.Heading(building.Name).Anchor(building.Anchor);
        doc.Paragraph(building.About);
        doc.Heading("Heat by month", 2);
        doc.Table(Months.Zip(building.Heat), t =>
        {
            t.Column("Month", x => x.First);
            t.Column("Heat in MWh", x => x.Second).AsNumber();
            t.Column("Share of the year", x => x.Second / building.Year).AsPercent(1);
            t.Total("Year", building.Year, 1m);
        });
    }

    private static void Readings(SectionBuilder page)
    {
        page.Page(PageSize.A4.Landscape());
        page.Heading("All readings");
        page.Table(Buildings, t =>
        {
            t.Column("MWh", b => b.Name);
            foreach (var (i, month) in Months.Index()) t.Column(month[..3], b => b.Heat[i]).AsNumber();
            t.Column("Year", b => b.Year).AsNumber().Bold();
            t.Total("Total", [.. Months.Select((_, i) => (object)Buildings.Sum(b => b.Heat[i])), Buildings.Sum(b => b.Year)]);
        });
    }

    /// <summary>Any chart library that writes SVG works. This one is drawn by hand, so that the example needs nothing else.</summary>
    private static ImageSource MonthChart(decimal[] months, Formats format)
    {
        const int left = 36, top = 4, height = 165, step = 48, bar = 26;
        const decimal most = 220;
        var svg = new StringBuilder($"<svg viewBox='0 0 {left + 12 * step} {top + height + 22}' xmlns='http://www.w3.org/2000/svg' font-size='11' fill='#667085'>");
        for (var value = 0; value <= 150; value += 50)
        {
            var y = top + height - (int)(height * value / most);
            svg.Append($"<path d='M{left} {y}H{left + 12 * step}' stroke='{(value == 0 ? "#667085" : "#E4E7EC")}'/><text x='{left - 6}' y='{y + 4}' text-anchor='end'>{value}</text>");
        }
        foreach (var (i, value) in months.Index())
        {
            var (x, length) = (left + i * step + (step - bar) / 2, (int)(height * value / most));
            svg.Append($"<path d='M{x} {top + height}v-{length - 4}q0-4 4-4h{bar - 8}q4 0 4 4v{length - 4}z' fill='#1D6B4F'/><text x='{x + bar / 2}' y='{top + height + 16}' text-anchor='middle'>{Months[i][..3]}</text>");
            if (value == months.Max() || value == months.Min()) svg.Append($"<text x='{x + bar / 2}' y='{top + height - length - 5}' text-anchor='middle' font-weight='600' fill='#101828'>{format.Number(value)}</text>");
        }
        return Svg("months.svg", svg.Append("</svg>").ToString());
    }

    private static ImageSource Svg(string name, string content) => ImageSource.FromBytes(Encoding.UTF8.GetBytes(content), name);
}
