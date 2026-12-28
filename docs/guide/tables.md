# Tables

## One row for each item

```csharp
doc.Table(orders, t =>
{
    t.Column("No.", x => x.Number).NoWrap();
    t.Column("Date", x => x.Date);
    t.Column("Customer", x => x.Customer);
    t.Column("Discount", x => x.Discount).AsPercent();
    t.Column("Amount", x => x.Amount).AsMoney("GBP").Bold();
    t.Subtotal("Net", orders.Sum(x => x.Amount));
    t.Subtotal("VAT 20%", orders.Sum(x => x.Amount) * 0.2m);
    t.Total("Total", orders.Sum(x => x.Amount) * 1.2m).Background(Color.FromHex("#E8F1FA"));
});
```

<img src="../../tests/Folikon.Conformance.Tests/Approved/guide-tables.png" alt="A table of three orders with number, date, customer, discount and amount, and three rows with net, VAT and total" width="560">

- **Values** are written in the culture of the document. `AsNumber`, `AsMoney` and `AsPercent` put them on the right and can set
  the decimals: `AsNumber(2)`. Without them, a number is written as it is and on the left, which is right for a number that only
  names something, such as that of a customer. Dates need no format. `null` leaves the cell empty.
- **Other types** need a text: `x => x.IsPaid ? "yes" : "no"`. Folikon does not guess how a value should look.
- **Totals** take the last columns, and their label takes the others. Pass one value for each column from the right:
  `t.Total("Total", 12, 99.50m)`. Folikon does not add anything up, so the numbers are yours.
- **The functions of the columns run when the document is saved,** not in `Pdf.Create`, and several times for each item. So
  they must always return the same, and what they need, such as a database, must still be there. The list of items itself is
  read at once.

## Widths

Without any settings, columns are as wide as their content, and text columns share what is left. If there is not enough
room, texts get more lines, but words, amounts and dates stay whole. You can change it for each column:

| Method | The column is |
|---|---|
| `Width(30.Mm)` | exactly this wide |
| `Share(2)` | twice as wide as one with `Share(1)`, in the room that the others leave |
| `NoWrap()` | wide enough to keep each value on one line |

If a table cannot fit, saving stops with an error that says which part is too wide.

## Cell by cell

For everything that is not a list of items, write the cells yourself:

```csharp
doc.Table(t =>
{
    t.Columns(ColumnSize.Fit, ColumnSize.Share(1), ColumnSize.Share(1));
    t.HeaderRow(r => { r.Cell("Day"); r.Cell("Shop"); r.Cell("Workshop"); });
    t.Row(r => { r.Cell("Mon–Thu").RowHeader(); r.Cell("9:00–18:00"); r.Cell("8:00–16:00"); });
    t.Row(r => { r.Cell("Fri").RowHeader(); r.Cell("9:00–20:00"); r.Cell("8:00–14:00"); });
    t.Row(r => { r.Cell("Sat").RowHeader(); r.Cell("Closed on the first Saturday of the month").Span(columns: 2).AlignCenter(); });
});
```

<img src="../../tests/Folikon.Conformance.Tests/Approved/guide-tables-free.png" alt="Opening hours of a shop and a workshop, with a cell over two columns" width="560">

- `Span` lets a cell cover several columns or rows. Leave out the cells that it covers.
- A cell can contain anything: `r.Cell(c => { c.Paragraph("…"); c.Image(…); })`.
- `SubtotalRow` and `TotalRow` add rows below all others, and come last.
- Every table needs a header row, or a `RowHeader` in each row. Without one, a screen reader could only read numbers
  without saying what they mean.

## At the end of a page

- The header is repeated on every page. Screen readers only read it once.
- Rows stay whole. Only a row that is taller than a page is divided.
- Totals stay on the page of the last row.
- The rows of `Table(items, …)` are made for their page and then forgotten, so that a table with 100,000 rows needs little
  memory. A table that is written cell by cell is in memory as a whole.
