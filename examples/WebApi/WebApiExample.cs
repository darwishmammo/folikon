using Folikon.EInvoice;

namespace Examples;

public static class WebApiExample
{
    public static void MapDocuments(this WebApplication app)
    {
        app.MapGet("/invoices/{number}.pdf", (string number) =>
        {
            if (Invoices.Find(number) is not { } invoice) return Results.NotFound();
            try
            {
                // Built completely before anything is sent, so that an error becomes a proper answer.
                var pdf = invoice.ToPdf().ToArray();
                return Results.File(pdf, "application/pdf", $"Rechnung {number} für {invoice.Buyer.Name}.pdf");
            }
            catch (InvoiceException e)
            {
                var errors = e.Problems.GroupBy(p => p.Code).ToDictionary(g => g.Key, g => g.Select(p => p.Message).ToArray());
                return Results.ValidationProblem(errors, statusCode: StatusCodes.Status422UnprocessableEntity);
            }
        });

        app.MapGet("/reports/{year:int}.pdf", (int year, ISales sales, CancellationToken cancelled) =>
        {
            var report = SalesReport.Create(year, sales);
            // Each page is sent as soon as it is finished, so that a long report needs little memory.
            return Results.Stream(body => report.SaveAsync(body, cancelled), "application/pdf", $"Umsätze {year}.pdf");
        });
    }
}
