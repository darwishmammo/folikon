using System.Net;
using System.Text.Json;
using Examples;
using Folikon.EInvoice;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Reader = UglyToad.PdfPig.PdfDocument;

namespace Folikon.Conformance.Tests;

/// <summary>People start from the examples. So they have to work, and what they write has to be valid.</summary>
public class ExampleTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Examples_pass_all_validators()
    {
        var (all, invoices) = (TestDirectory.Create(), TestDirectory.Create());
        InvoiceExample.Create(all);
        OwnInvoiceDesignExample.Create(all);
        ReportExample.Create(all);
        var files = Directory.GetFiles(all).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["invoice.pdf", "own-invoice.pdf", "report.pdf"], files.Select(Path.GetFileName));
        foreach (var file in files.SkipLast(1)) File.Copy(file, Path.Combine(invoices, Path.GetFileName(file)));

        var mustang = Mustang.ValidateAsync(invoices, Cancellation);
        var vera = await VeraPdf.ValidateAsync(files, Cancellation);

        Assert.Equal(2 * files.Count, vera.Count);
        Assert.All(vera, r => Assert.True(r.Compliant, $"{r.File} fails {r.Flavour}:\n{r.Details}"));
        Assert.Equal(2, (await mustang).Count);
        Assert.All(await mustang, r => Assert.True(r.IsValid && r.Errors.Count == 0, $"{r.File}: {string.Join("\n", r.Errors)}"));
    }

    /// <summary>The file for the authority, and the page for the own records.</summary>
    [Fact]
    public async Task The_invoice_to_an_authority_is_accepted()
    {
        var (folder, xml) = (TestDirectory.Create(), TestDirectory.Create());
        AuthorityInvoiceExample.Create(folder);
        Assert.Equal(["authority-invoice.pdf", "authority-invoice.xml"], Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        File.Move(Path.Combine(folder, "authority-invoice.xml"), Path.Combine(xml, "authority-invoice.xml"));

        var (kosit, mustang, vera) = (Kosit.ValidateAsync(xml, Cancellation), Mustang.ValidateAsync(folder, Cancellation), VeraPdf.ValidateAsync(Directory.GetFiles(folder), Cancellation));

        var accepted = Assert.Single(await kosit);
        Assert.True(accepted.IsAccepted && accepted.Codes.Count == 0, string.Join("\n", accepted.Messages));
        var valid = Assert.Single(await mustang);
        Assert.True(valid.IsValid && valid.Errors.Count == 0, string.Join("\n", valid.Errors));
        // It has a period instead of a date of delivery; see EInvoiceConformanceTests.
        Assert.All(valid.Warnings, w => Assert.Contains("PEPPOL-EN16931-R008", w));
        Assert.All(await vera, r => Assert.True(r.Compliant, $"{r.File} fails {r.Flavour}:\n{r.Details}"));
    }

    [Fact]
    public void The_own_design_shows_every_amount()
    {
        var folder = TestDirectory.Create();
        OwnInvoiceDesignExample.Create(folder);
        using var pdf = Reader.Open(Path.Combine(folder, "own-invoice.pdf"));
        // Without the footer, which screen readers skip.
        var page = Plain(string.Concat(Assert.Single(pdf.GetPages()).GetMarkedContents().Where(m => m.Tag != "Artifact" && !m.IsArtifact).SelectMany(m => m.Letters).Select(l => l.Value)));

        var (invoice, totals) = (OwnInvoiceDesignExample.Invoice, OwnInvoiceDesignExample.Invoice.GetTotals());
        decimal[] amounts = [.. totals.Lines.SelectMany(l => new[] { l.Line.UnitPrice, l.Net }.Concat(l.Discounts.Select(d => d.Amount))), .. totals.VatAmounts.SelectMany(v => new[] { v.Base, v.Amount }), totals.Net, totals.Gross, totals.Prepaid, totals.Due];
        Assert.All(amounts, a => Assert.Contains(Plain(Formats.For("de-DE").Money(a, "EUR")), page));
        string[] texts = [invoice.Number, invoice.Seller.Name, invoice.Seller.VatId!, invoice.Seller.Address.Line1, invoice.Seller.Address.City, invoice.Buyer.Name, invoice.Buyer.Address.Line1, invoice.Buyer.Address.City,
            invoice.Payment!.Iban!, invoice.Payment.Bic!, "14.01.2027", "02.11.2026", "18.12.2026", .. invoice.Lines.Select(l => l.Name), .. invoice.Lines.SelectMany(l => l.Discounts).Select(d => d.Reason)];
        Assert.All(texts, t => Assert.Contains(Plain(t), page));

        static string Plain(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
    }

    /// <summary>The data have no account and no day then, so the comparison with them does not notice it.</summary>
    [Fact]
    public void The_own_design_does_not_ask_for_money_that_is_not_due()
    {
        var invoice = OwnInvoiceDesignExample.Invoice;
        var (gross, transfer) = (invoice.GetTotals().Gross, invoice.Payment! with { EarlyPayments = [new(new(2027, 1, 24), 0.03m)] });
        Invoice[] nothingDue = [invoice with { Prepaid = gross, Payment = transfer }, invoice with { Prepaid = gross + 10, Payment = transfer }, invoice with { Prepaid = gross, Payment = Folikon.Samples.EInvoiceSamples.DirectDebit().Payment }];
        Assert.All(nothingDue, i =>
        {
            using var pdf = Reader.Open(StudioDesign.Create(i).ToArray());
            var page = string.Concat(pdf.GetPages().SelectMany(p => p.Letters).Select(l => l.Value));
            Assert.All(["Bitte", "IBAN", "Skonto", "Verwendungszweck", "2027 zahlen"], t => Assert.DoesNotContain(t, page));
        });
    }

    /// <summary>People will use this design for their own invoices. So it shows each of these things, or refuses the invoice.</summary>
    [Fact]
    public void The_own_design_hides_nothing()
    {
        var invoice = OwnInvoiceDesignExample.Invoice;
        var (line, payment) = (invoice.Lines[0], invoice.Payment!);
        var shown = new Dictionary<string, Invoice>
        {
            ["ATU12345678"] = invoice with { Buyer = invoice.Buyer with { VatId = "ATU12345678", Address = new("Ring 1", "1010", "Wien", "AT") }, Lines = [new("Beratung", 1, Unit.Hour, 90, Vat.ReverseCharge)], Prepaid = 0 },
            ["Steuerschuldnerschaft des Leistungsempfängers"] = invoice with { Buyer = invoice.Buyer with { VatId = "ATU12345678", Address = new("Ring 1", "1010", "Wien", "AT") }, Lines = [new("Beratung", 1, Unit.Hour, 90, Vat.ReverseCharge)], Prepaid = 0 },
            ["Aus gutem Grund"] = invoice with { Lines = [new("Kurs", 1, Unit.Hour, 90, Vat.Exempt("Aus gutem Grund"))], Prepaid = 0 },
            ["Hinterhaus"] = invoice with { Buyer = invoice.Buyer with { Address = invoice.Buyer.Address with { Line2 = "Hinterhaus" } } },
            ["PO-1"] = invoice with { References = new() { Order = "PO-1" } },
            ["KST-2"] = invoice with { References = new() { Buyer = "KST-2" } },
            ["Zahlbar in drei Raten"] = invoice with { Payment = payment with { Terms = "Zahlbar in drei Raten", DueDate = null } },
            ["24.01.2027"] = invoice with { Payment = payment with { EarlyPayments = [new(new(2027, 1, 24), 0.03m)] } },
            ["Konto Nordlicht"] = invoice with { Payment = payment with { AccountName = "Konto Nordlicht" } },
            ["RF-9"] = invoice with { Payment = payment with { Reference = "RF-9" } },
            ["17.12.2026"] = invoice with { Period = null, DeliveryDate = new(2026, 12, 17) },
            ["Mit Sorgfalt"] = invoice with { Lines = [line with { Note = "Mit Sorgfalt" }] },
            ["ART-7"] = invoice with { Lines = [line with { ArticleNumber = "ART-7" }] },
            ["4. Februar 2027"] = invoice with { Payment = payment with { Iban = null, Bic = null } },
            ["0,0125"] = invoice with { Lines = [new("Klammern", 4000, Unit.Piece, 0.0125m, Vat.Standard(0.19m))], Prepaid = 0 },
        };
        foreach (var (text, changed) in shown)
        {
            using var pdf = Reader.Open(StudioDesign.Create(changed).ToArray());
            Assert.Contains(Plain(text), Plain(string.Concat(pdf.GetPages().SelectMany(p => p.Letters).Select(l => l.Value))));
        }

        Invoice[] refused =
        [
            invoice with { Kind = InvoiceKind.CreditNote, Prepaid = 0, PrecedingInvoices = [new("1")], Payment = new() { Terms = "Wir überweisen den Betrag." } },
            // Without the number of the company, the invoice would break a rule.
            invoice with { Buyer = invoice.Buyer with { CompanyId = new("FN 445566x") }, Lines = [new("Beratung", 1, Unit.Hour, 90, Vat.ReverseCharge)], Prepaid = 0 },
            invoice with { Notes = [new("Danke")] }, invoice with { DeliveryPlace = new(invoice.Buyer.Address) }, invoice with { SupportingDocuments = [new("a.pdf", [1])] },
            invoice with { Discounts = [Adjustment.Fixed(10, "Treue", Vat.Standard(0.19m))] }, invoice with { Lines = [line with { PriceQuantity = 100 }] }, invoice with { Lines = [line with { Gtin = "4012345001235" }] },
            invoice with { Lines = [line with { Unit = Unit.Metre }] }, invoice with { References = new() { Contract = "V-1" } }, invoice with { Seller = invoice.Seller with { TaxNumber = "22/815/08154" } },
            invoice with { Buyer = invoice.Buyer with { ContactName = "Kim" } }, Folikon.Samples.EInvoiceSamples.Everything(),
            // The page would ask for a transfer, although the money is collected.
            invoice with { Payment = Folikon.Samples.EInvoiceSamples.DirectDebit().Payment }, invoice with { Payment = Folikon.Samples.EInvoiceSamples.Card().Payment },
            invoice with { Prepaid = invoice.GetTotals().Gross, Payment = Folikon.Samples.EInvoiceSamples.PaidByCard().Payment },
        ];
        Assert.All(refused, i => Assert.Throws<NotSupportedException>(() => StudioDesign.Create(i)));

        static string Plain(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
    }

    [Fact]
    public async Task The_web_example_sends_documents()
    {
        await using var server = await Server.StartAsync();
        var requests = Enumerable.Range(0, 20).Select(async i =>
        {
            using var response = await server.Client.GetAsync(i % 5 == 0 ? "reports/2026.pdf" : "invoices/2026-117.pdf", Cancellation);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
            Assert.Equal(i % 5 == 0 ? "Umsätze 2026.pdf" : "Rechnung 2026-117 für Schreinerei Groß & Söhne.pdf", response.Content.Headers.ContentDisposition!.FileNameStar);
            return await response.Content.ReadAsByteArrayAsync(Cancellation);
        });
        var files = await Task.WhenAll(requests);

        var folder = TestDirectory.Create();
        foreach (var (i, name) in new[] { "report.pdf", "invoice.pdf" }.Index()) await File.WriteAllBytesAsync(Path.Combine(folder, name), files[i], Cancellation);
        Assert.All(await VeraPdf.ValidateAsync(Directory.GetFiles(folder), Cancellation), r => Assert.True(r.Compliant, $"{r.File} fails {r.Flavour}:\n{r.Details}"));
        // They were made at the same time, and must not contain anything of each other. After the pages comes the time, which differs.
        Assert.All(files.Index(), f => Assert.True(BeforeTime(files[f.Index % 5 == 0 ? 0 : 1]).SequenceEqual(BeforeTime(f.Item)), $"File {f.Index} has other content."));
        using var report = Reader.Open(files[0]);
        Assert.True(report.NumberOfPages > 50);

        static ReadOnlySpan<byte> BeforeTime(byte[] file)
        {
            var time = file.AsSpan().IndexOf("<xmp:CreateDate>"u8);
            Assert.True(time > file.Length / 2, $"The time is at {time} of {file.Length} bytes.");
            return file.AsSpan(0, time);
        }
    }

    [Fact]
    public async Task Errors_never_look_like_a_document()
    {
        await using var server = await Server.StartAsync(new OtherSales(comment: "Alles gut \U0001F600"));

        using var wrong = await server.Client.GetAsync("invoices/2026-118.pdf", Cancellation);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrong.StatusCode);
        Assert.Equal("application/problem+json", wrong.Content.Headers.ContentType!.MediaType);
        using var problem = JsonDocument.Parse(await wrong.Content.ReadAsStringAsync(Cancellation));
        Assert.Equal(["BR-CO-25", "FOL101"], problem.RootElement.GetProperty("errors").EnumerateObject().Select(e => e.Name).Order(StringComparer.Ordinal));
        using var unknown = await server.Client.GetAsync("invoices/1.pdf", Cancellation);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        // The first pages are already on their way when the error comes. The missing end is what tells the browser.
        using var report = await server.Client.GetAsync("reports/2026.pdf", HttpCompletionOption.ResponseHeadersRead, Cancellation);
        Assert.Equal(HttpStatusCode.OK, report.StatusCode);
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => report.Content.ReadAsByteArrayAsync(Cancellation));
        var error = Assert.IsType<MissingCharacterException>(await server.Ended.WaitAsync(TimeSpan.FromSeconds(30), Cancellation));
        Assert.Contains("U+1F600", error.Message);
        Assert.True(server.Sent > 50_000, $"Only {server.Sent} bytes were sent before the error.");
    }

    /// <summary>All rows are measured before the first page, so an error in a table comes early enough.</summary>
    [Fact]
    public async Task An_error_in_a_table_is_a_proper_answer()
    {
        await using var server = await Server.StartAsync(new OtherSales(customer: "Malerei \U0001F600"));
        using var response = await server.Client.GetAsync("reports/2026.pdf", Cancellation);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.IsType<MissingCharacterException>(await server.Ended);
        Assert.Equal(0, server.Sent);
    }

    [Fact]
    public async Task A_request_that_is_given_up_stops_the_work()
    {
        await using var server = await Server.StartAsync(new OtherSales(repeat: 20));
        using (var response = await server.Client.GetAsync("reports/2026.pdf", HttpCompletionOption.ResponseHeadersRead, Cancellation))
        {
            await using var body = await response.Content.ReadAsStreamAsync(Cancellation);
            await body.ReadExactlyAsync(new byte[1000], Cancellation);
        }

        Assert.IsAssignableFrom<OperationCanceledException>(await server.Ended.WaitAsync(TimeSpan.FromSeconds(30), Cancellation));
        // The whole file has 13 MB.
        Assert.True(server.Sent < 6_000_000, $"{server.Sent} bytes were created for nobody.");
    }

    /// <summary>The sales of the example with something else at the end.</summary>
    private sealed class OtherSales(string? customer = null, string? comment = null, int repeat = 1) : ISales
    {
        private readonly SampleSales _sales = new();

        public IEnumerable<Sale> In(int year) => Enumerable.Repeat(_sales.In(year), repeat).SelectMany(s => s).Select((s, i) => i == 2300 && customer is not null ? s with { Customer = customer } : s);

        public string CommentOn(int year) => comment ?? _sales.CommentOn(year);
    }

    /// <summary>The web example in a real server, which also notes how the last report ended.</summary>
    private sealed class Server : IAsyncDisposable
    {
        private readonly WebApplication _app;
        private readonly TaskCompletionSource<Exception?> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Counter? _counter;

        public HttpClient Client { get; } = new() { Timeout = TimeSpan.FromSeconds(60) };

        public Task<Exception?> Ended => _ended.Task;

        public long Sent => _counter?.Sent ?? 0;

        private Server(ISales sales)
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddSingleton(sales);
            _app = builder.Build();
            _app.Use(async (http, next) =>
            {
                if (!http.Request.Path.StartsWithSegments("/reports", StringComparison.Ordinal))
                {
                    await next(http);
                    return;
                }
                http.Response.Body = _counter = new Counter(http.Response.Body);
                try
                {
                    await next(http);
                    _ended.TrySetResult(null);
                }
                catch (Exception e)
                {
                    _ended.TrySetResult(e);
                    throw;
                }
            });
            _app.MapDocuments();
        }

        public static async Task<Server> StartAsync(ISales? sales = null)
        {
            var server = new Server(sales ?? new SampleSales());
            await server._app.StartAsync(Cancellation);
            server.Client.BaseAddress = new Uri(server._app.Urls.Single());
            return server;
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await _app.DisposeAsync();
        }
    }

    private sealed class Counter(Stream inner) : Stream
    {
        public long Sent { get; private set; }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await inner.WriteAsync(buffer, cancellationToken);
            Sent += buffer.Length;
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
        public override void Flush() => inner.Flush();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("ASP.NET Core does not allow writing that blocks a thread.");
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
