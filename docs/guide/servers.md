# Servers

Folikon has no native files, needs no fonts or language data from the system, and never uses the settings of the computer. It
runs in every container that runs .NET 10, also in Alpine Linux without cultures, and works with trimming and Native AOT.

## In a web application

ASP.NET Core does not allow a program to block a thread while it sends an answer, so use `SaveAsync`:

```csharp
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
```

```csharp
app.MapGet("/reports/{year:int}.pdf", (int year, ISales sales, CancellationToken cancelled) =>
{
    var report = SalesReport.Create(year, sales);
    // Each page is sent as soon as it is finished, so that a long report needs little memory.
    return Results.Stream(body => report.SaveAsync(body, cancelled), "application/pdf", $"Umsätze {year}.pdf");
});
```

The first way is right for most documents. With the second one, the first pages can already be on their way when an error
comes, and the status can no longer change. ASP.NET Core then cuts the connection, and the browser reports a failed
download. If the user closes the page, `cancelled` stops the work, also while Folikon is still counting pages.

The complete program is in [examples/WebApi](../../examples/WebApi).

## Threads

- Create and save as many documents at the same time as you like. They share nothing that changes.
- Build one document in one thread. A finished `PdfDocument` can be saved by several.
- `ImageSource`, `FontFamily` and `Theme` never change. Create them once when the program starts.
- `document.Warnings` belongs to the last time that the document was saved.

## Time and memory

The first document of a program takes about a quarter of a second, because .NET compiles the code and loads the fonts. If
that matters, create a small one when the program starts. [Speed](../speed.md) has the numbers for others.

The rows of `doc.Table(items, …)` are kept in memory as long as you pass them. Everything that Folikon makes from them is
written page by page.

## Files from strangers

If users can upload images, for example a logo, Folikon reads them safely:

- It never opens another file or website, whatever an SVG file asks for.
- Damaged files, and files that were made to overload a server, give an `ImageException`, usually within a second and at most
  after about five.
- A large image can need up to about 250 MB for a moment, and some SVG files that were made for it 400 MB, even if the file
  itself only has a few megabytes. If many people upload images, only let a few be processed at the same time.
- An SVG file can have at most 10 million characters, draw 250,000 elements and have 2 million points, counting all
  repetitions. A PNG file can have 50 million pixels.

Limit the size of uploads anyway, as for every other file. Text from users needs no preparation. Characters that no font has,
and control characters, are named in an error; see [Fonts](fonts.md#characters-that-a-font-lacks).

## Errors

All errors that you can do something about are a `FolikonException`. The message says what is wrong, where, and how to fix it.

| Exception | When |
|---|---|
| `DocumentException` | Something is missing or does not fit, such as a title or a table that is too wide |
| `MissingCharacterException` | No font has a character |
| `ImageException`, `FontException` | A file is damaged, of another kind, or not allowed |
| `InvoiceException` | An invoice breaks rules; `Problems` lists all of them |

Everything else comes from .NET, such as an `IOException` when the disk is full. An `ArgumentException` means a mistake in the
program itself, for example a negative width, and comes from the line that has it.
