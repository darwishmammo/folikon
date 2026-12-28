using Examples;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<ISales, SampleSales>();

var app = builder.Build();
app.MapDocuments();
app.MapGet("/", () => Results.Content("""
    <!DOCTYPE html>
    <html lang="en"><meta charset="utf-8"><title>Folikon in a web application</title>
    <h1>Folikon in a web application</h1>
    <ul>
      <li><a href="/invoices/2026-117.pdf">An invoice</a></li>
      <li><a href="/invoices/2026-118.pdf">An invoice that breaks two rules</a></li>
      <li><a href="/reports/2026.pdf">A report with more than 50 pages, sent page by page</a></li>
    </ul>
    </html>
    """, "text/html"));
app.Run();
