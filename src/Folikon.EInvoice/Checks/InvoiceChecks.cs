using System.Xml;
using Folikon.EInvoice.Design;
using Folikon.EInvoice.Xml;

namespace Folikon.EInvoice.Checks;

/// <summary>
/// Finds what is missing or wrong in an invoice. The codes are those of the official rules, so that people can look
/// them up. Rules that Folikon cannot break, such as those for totals, are left to the tests.
/// </summary>
internal sealed class InvoiceChecks
{
    private const decimal MaxNumber = 1_000_000_000_000;

    /// <summary>The first is from section 7.1.5 of Factur-X. For prices, it names no limit that anybody follows; more decimals come from a division.</summary>
    internal const int MaxQuantityDecimals = 4, MaxPriceDecimals = 10;

    /// <summary>A year before this comes from a date that was never set, or from one with two digits.</summary>
    private const int FirstYear = 1900;

    private const string Greece = "EL", LineBreaks = "\n\r\u0085\u2028\u2029";

    /// <summary>What a mandate reference can have in SEPA, besides letters and digits.</summary>
    private const string SepaSigns = " +?/-:().,'";

    private const int LongestMandate = 35;

    private readonly Invoice _invoice;
    private readonly List<InvoiceProblem> _errors = [], _warnings = [];
    private InvoiceTotals? _totals;

    private InvoiceChecks(Invoice invoice) => _invoice = invoice;

    public static IReadOnlyList<InvoiceProblem> Run(Invoice invoice, InvoiceFormat format = InvoiceFormat.FacturX)
    {
        var checks = new InvoiceChecks(invoice);
        checks.CheckTexts();
        checks.CheckDates();
        checks.CheckNeeded();
        checks.CheckCodes();
        checks.CheckLines();
        checks.CheckPeriod(invoice.Period, "BR-CO-19", "BR-29", nameof(Invoice.Period));
        checks.CheckAdjustments();
        checks.CheckVat();
        checks.CheckPayment();
        checks.CheckAmounts();
        checks.CheckEarlyPayments(format);
        checks.CheckCollection(format);
        checks.LookForWarnings();
        // What France asks for does not matter for an XRechnung, and would only confuse.
        foreach (var problem in format == InvoiceFormat.XRechnung ? XRechnungChecks.Run(invoice, checks._totals) : FrenchChecks.Run(invoice, checks._totals)) (problem.IsWarning ? checks._warnings : checks._errors).Add(problem);
        return [.. checks._errors, .. checks._warnings];
    }

    private void Error(string code, string message) => _errors.Add(new(code, message));

    private void Warn(string code, string message) => _warnings.Add(new(code, message, isWarning: true));

    private void CheckNeeded()
    {
        var (seller, buyer) = (_invoice.Seller, _invoice.Buyer);
        if (_invoice.Number.Length == 0) Error("BR-02", "The invoice has no number. Set Number.");
        if (_invoice.Number.AsSpan().ContainsAny(LineBreaks)) Error("FOL103", "Number contains a line break. The number is also the title of the document, so it has to be on one line. Remove the line break.");
        if (seller.Name.Length == 0) Error("BR-06", "The seller has no name. Set Seller.Name.");
        if (buyer.Name.Length == 0) Error("BR-07", "The buyer has no name. Set Buyer.Name.");
        if (_invoice.Lines.Count == 0) Error("BR-16", "The invoice has no lines. Add at least one to Lines.");
        if (seller.VatId is null && seller.CompanyId is null && seller.Number is null)
            Error("BR-CO-26", "The buyer's software cannot recognise the seller. Set Seller.VatId, Seller.CompanyId or Seller.Number. If you only have a tax number, as many small businesses do, repeat it in Seller.Number.");
        foreach (var (i, preceding) in _invoice.PrecedingInvoices.Index())
            if (preceding.Number.Length == 0) Error("BR-55", $"PrecedingInvoices[{i}].Number is empty. Give the number of the earlier invoice.");
        foreach (var (i, note) in _invoice.Notes.Index())
            if (note.Text.Length == 0) Error("FOL108", $"Notes[{i}].Text is empty. Write a text, or leave the note out.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (i, document) in _invoice.SupportingDocuments.Index())
            if (!names.Add(document.FileName)) Error("BR-DE-22", $"SupportingDocuments[{i}] has the name '{document.FileName}', which another one already has. Capital letters make no difference. Give it another name, because the buyer's software saves both in the same place.");
        foreach (var (name, party) in Parties())
        {
            if (party.CompanyId is { Value.Length: 0 }) Error("FOL108", $"{name}.CompanyId is empty. Give the number, or leave it null.");
            if (party.ElectronicAddress is { Value.Length: 0 }) Error("FOL108", $"{name}.ElectronicAddress is empty. Give the address, or leave it null.");
        }
    }

    private void CheckCodes()
    {
        if (!CodeLists.IsCurrency(_invoice.Currency))
            Error("BR-CL-04", $"'{_invoice.Currency}' is not a currency. Set Currency to a code from ISO 4217, such as \"EUR\".");
        if (!IsKnownCulture(_invoice.Culture, out var message)) Error("FOL107", $"{message} Set Culture.");

        CheckCountry(_invoice.Seller.Address, "Seller.Address");
        CheckCountry(_invoice.Buyer.Address, "Buyer.Address");
        if (_invoice.DeliveryPlace is { } place) CheckCountry(place.Address, "DeliveryPlace.Address");
        foreach (var (name, party) in Parties())
        {
            if (party.VatId is { } vatId && (vatId.Length < 3 || !(CodeLists.IsCountry(vatId[..2]) || vatId.StartsWith(Greece, StringComparison.Ordinal))))
                Error("BR-CO-09", $"{name}.VatId is '{vatId}', which does not start with a country. Write it with the country, such as \"DE123456789\". A tax number for one country only belongs in Seller.TaxNumber.");
            if (party.CompanyId is { Scheme: { } scheme } && !CodeLists.IsCompanyScheme(scheme))
                Error("BR-CL-11", $"{name}.CompanyId has the scheme '{scheme}', which is not in the list of ISO/IEC 6523. Leave the scheme out if you do not know it.");
            if (party.ElectronicAddress is { } address && !CodeLists.IsAddressScheme(address.Scheme))
                Error("BR-CL-25", $"{name}.ElectronicAddress has the scheme '{address.Scheme}', which is not in the list of Electronic Address Schemes. For an e-mail address, use ElectronicAddress.Email.");
        }
        foreach (var (i, note) in _invoice.Notes.Index())
            if (note.Subject is { } subject && !CodeLists.IsNoteSubject(subject))
                Error("BR-CL-08", $"Notes[{i}] has the subject '{subject}', which is not in the list UNTDID 4451. Leave the subject out if no program needs it.");
        foreach (var code in AllVat().Select(v => v.Vat.ReasonCode).OfType<string>().Distinct().Where(c => !CodeLists.IsExemption(c)))
            Error("BR-CL-22", $"'{code}' is not in the VATEX list of reasons for not charging VAT. Correct the code in Vat.Exempt or Vat.OutsideScope, or leave it out; the text is enough.");

        void CheckCountry(Address address, string where)
        {
            if (!CodeLists.IsCountry(address.Country))
                Error("BR-CL-14", $"{where}.Country is '{address.Country}', which is not a country. Use two letters from ISO 3166-1, such as \"DE\", or \"GB\" for the United Kingdom.");
        }
    }

    private void CheckLines()
    {
        foreach (var (i, line) in _invoice.Lines.Index())
        {
            var where = $"Lines[{i}]";
            if (line.Name.Length == 0) Error("BR-25", $"{where}.Name is empty. Say what was sold.");
            if (line.UnitPrice < 0) Error("BR-27", $"{where}.UnitPrice is negative. To take something back, use a negative quantity with a positive price.");
            if (!CodeLists.IsUnit(line.Unit.Code))
                Error("BR-CL-23", $"{where}.Unit has the code '{line.Unit.Code}', which is not in UN/ECE Recommendation 20 or 21. Use one of the units of the class Unit, or look up the code.");
            CheckPeriod(line.Period, "BR-CO-20", "BR-30", $"{where}.Period");
            CheckDecimals(line.Quantity, MaxQuantityDecimals, $"{where}.Quantity");
            CheckDecimals(line.PriceQuantity, MaxQuantityDecimals, $"{where}.PriceQuantity");
            CheckDecimals(line.UnitPrice, MaxPriceDecimals, $"{where}.UnitPrice");
        }

        void CheckDecimals(decimal number, int most, string where)
        {
            if (HasMoreDecimals(number, most))
                Error("FOL115", $"{where} has more than {most} decimals, probably from a division. Round it before you create the invoice, for example with Math.Round(value, {Math.Min(most, 4)}).");
        }
    }

    private void CheckPeriod(Period? period, string emptyRule, string orderRule, string where)
    {
        if (period is { From: null, To: null }) Error(emptyRule, $"{where} has no dates. Set the first day, the last day, or both, or leave the period out.");
        if (period is { From: { } from, To: { } to } && to < from) Error(orderRule, $"{where} ends before it starts. Exchange the two dates.");
    }

    private void CheckAdjustments()
    {
        foreach (var (where, adjustment, rule, isOnLine) in AllAdjustments())
        {
            if (adjustment.Reason.Length == 0) Error(rule, $"{where} has no reason. Say what it is for, such as \"Rabatt\" or \"Shipping\".");
            if (!isOnLine && adjustment is { Fraction: not null, Vat: { } vat } && _invoice.Lines.All(l => l.Vat != vat))
                Error("FOL114", $"{where} is a percentage of the lines with one kind of VAT, but no line has it, so it would be lost. Name the VAT of a line, or leave it out to include all lines.");
            if (isOnLine && adjustment.Vat is not null) Error("FOL105", $"{where} names a VAT rate, but it always has the one of its line. Leave the rate out, or put it on the invoice instead of the line.");
        }
    }

    private void CheckVat()
    {
        var (seller, buyer) = (_invoice.Seller, _invoice.Buyer);
        var hasTaxId = seller.VatId is not null || seller.TaxNumber is not null;
        // The rules have other numbers for lines (02), discounts (03) and charges (04), but say the same.
        foreach (var group in AllVat().GroupBy(v => v.Vat.Category, StringComparer.Ordinal))
        {
            var number = group.Min(v => v.RuleNumber);
            switch (group.Key)
            {
                case "S" or "Z" or "E" when !hasTaxId:
                    Error($"BR-{group.Key}-{number}", "The seller has no tax number. Set Seller.VatId or Seller.TaxNumber.");
                    break;
                case "AE":
                    if (!hasTaxId) Error($"BR-AE-{number}", "For reverse charge, the seller needs a tax number. Set Seller.VatId.");
                    if (buyer.VatId is null && buyer.CompanyId is null) Error($"BR-AE-{number}", "For reverse charge, the buyer has to be known to the tax office. Set Buyer.VatId.");
                    break;
                case "K":
                    if (seller.VatId is null) Error($"BR-IC-{number}", "For a supply to another EU country, the seller needs a VAT ID. Set Seller.VatId.");
                    if (buyer.VatId is null) Error($"BR-IC-{number}", "For a supply to another EU country, the buyer needs a VAT ID. Set Buyer.VatId.");
                    if (_invoice.DeliveryDate is null && _invoice.Period is null) Error("BR-IC-11", "For a supply to another EU country, the invoice has to say when it was delivered. Set DeliveryDate or Period.");
                    if (_invoice.DeliveryPlace is null) Error("BR-IC-12", "For a supply to another EU country, the invoice has to say where it was delivered. Set DeliveryPlace, also if that is the buyer's address.");
                    break;
                case "G" when seller.VatId is null:
                    Error($"BR-G-{number}", "For an export, the seller needs a VAT ID. Set Seller.VatId.");
                    break;
                case "O":
                    if (seller.VatId is not null) Error($"BR-O-{number}", "An invoice for something outside the scope of VAT must not contain VAT IDs. Leave Seller.VatId out and use Seller.TaxNumber or Seller.CompanyId.");
                    if (buyer.VatId is not null) Error($"BR-O-{number}", "An invoice for something outside the scope of VAT must not contain VAT IDs. Leave Buyer.VatId out.");
                    if (AllVat().Any(v => v.Vat.Category != "O")) Error("BR-O-11", "Lines with Vat.OutsideScope cannot be on the same invoice as lines with other VAT. Write two invoices.");
                    break;
            }
            if (group.Key is not ("E" or "O")) continue;
            var (method, rule) = group.Key == "E" ? ("Vat.Exempt", "BR-E") : ("Vat.OutsideScope", "BR-O");
            if (group.Any(v => v.Vat.Reason is { Length: 0 })) Error($"{rule}-10", $"There is no reason why no VAT is charged. Give it in {method}, because the law asks for it on the invoice.");
            else if (group.Select(v => (v.Vat.Reason, v.Vat.ReasonCode)).Distinct().Skip(1).Any())
                Error($"{rule}-01", $"The invoice gives different reasons for not charging VAT, but the standard allows only one. Use the same text and code in each {method}, for example with both reasons, or write two invoices.");
        }
    }

    private void CheckPayment()
    {
        if (_invoice.Payment is not { } payment) return;
        if (payment.Iban is { } iban && !IsIban(iban))
        {
            Error("FOL101", iban.Length >= 4 && iban[..2].All(char.IsAsciiLetter) && iban[2..4].All(char.IsAsciiDigit)
                ? $"Payment.Iban is '{iban}', which has a typing mistake: the length or the check digits are wrong."
                : $"Payment.Iban is '{iban}', which is not an IBAN. Folikon can only write accounts with an IBAN into the data. Leave Payment.Iban out, and describe the account in Payment.Terms.");
        }
        if (payment.Iban is null && (payment.Bic ?? payment.AccountName) is not null)
        {
            Error("BR-50", payment.IsCollected
                ? "Payment.Bic and Payment.AccountName belong to an account that the buyer pays into, but you collect the money. Leave them out."
                : "There are details of a bank account, but not its number. Set Payment.Iban.");
        }
    }

    /// <summary>
    /// Whether the seller can collect the money, and nobody pays twice. If nothing is due, as with a copy that became a credit note,
    /// none of this is written, and it does not matter.
    /// </summary>
    private void CheckCollection(InvoiceFormat format)
    {
        if (_invoice.Kind == InvoiceKind.CreditNote || _totals?.Due <= 0 || _invoice.Payment is not { IsCollected: true } payment) return;
        List<string> ways = [];
        if (payment.Iban is not null) ways.Add("Payment.Iban");
        if (payment.DirectDebit is not null) ways.Add("Payment.DirectDebit");
        if (payment.Card is not null) ways.Add("Payment.Card");
        if (ways.Count > 1) Error("FOL130", $"{string.Join(" and ", ways)} are {(ways.Count == 2 ? "both" : "all")} set, so the buyer could pay twice. Keep only one way of paying.");
        if (payment.EarlyPayments.Count > 0)
            Error("FOL133", "You collect the money, so the buyer cannot choose to pay early, and nobody knows which amount is meant. Leave Payment.EarlyPayments out. If the buyer gets the discount in any case, give it in Discounts.");
        if (payment.DirectDebit is not { } debit) return;

        if (debit.Iban is { } iban && !IsIban(iban))
        {
            // It belongs to somebody else, and messages end up in log files, so it is not repeated completely.
            Error("FOL101", $"Payment.DirectDebit.Iban is '{(iban.Length > 8 ? $"{iban[..4]}…{iban[^4..]}" : iban)}', which is not an IBAN: it has a typing mistake, or it is another kind of number. "
                + (format == InvoiceFormat.XRechnung ? "Correct it. An XRechnung needs it, so it cannot collect money from an account without an IBAN." : "Correct it, or leave it out."));
        }
        // Only SEPA has rules for these two, and it only knows euros.
        var isSepa = _invoice.Currency == "EUR";
        if (debit.MandateReference.Length == 0) Error("FOL108", "Payment.DirectDebit.MandateReference is empty. Give the reference of the mandate that the buyer signed.");
        else if (isSepa && (debit.MandateReference.Length > LongestMandate || debit.MandateReference.Any(c => !char.IsAsciiLetterOrDigit(c) && !SepaSigns.Contains(c, StringComparison.Ordinal))))
            Error("FOL131", $"Payment.DirectDebit.MandateReference is '{debit.MandateReference}', which banks do not accept. It can have at most {LongestMandate} characters: letters without accents, digits, spaces and + ? / - : ( ) . , '. Write it as in the mandate.");
        if (debit.CreditorId.Length == 0) Error("FOL108", "Payment.DirectDebit.CreditorId is empty. Give the creditor identifier under which you collect money.");
        else if (isSepa && !CreditorId.HasForm(debit.CreditorId))
            Error("FOL131", $"Payment.DirectDebit.CreditorId is '{debit.CreditorId}', which is not a SEPA creditor identifier. It begins with a country and two digits, such as \"DE98ZZZ09999999999\", and has at most 35 characters.");
        else if (isSepa && !CreditorId.HasRightCheckDigits(debit.CreditorId))
            Warn("FOL132", $"Payment.DirectDebit.CreditorId is '{debit.CreditorId}', and its check digits are wrong. Compare it with the letter in which you got it. If your country calculates them in another way, you can ignore this.");
    }

    /// <summary>
    /// Whether discounts for paying early would get lost. An XRechnung has lines for them that need no language. If nothing has to be
    /// paid, as with a copy that became a credit note, only the terms are used, and nobody needs the discounts.
    /// </summary>
    private void CheckEarlyPayments(InvoiceFormat format)
    {
        if (format == InvoiceFormat.XRechnung || _invoice.Kind == InvoiceKind.CreditNote || _totals?.Due <= 0 || _invoice.Payment is not { EarlyPayments.Count: > 0, IsCollected: false } payment) return;
        if (payment.Terms is not null)
            Error("FOL104", "Payment.Terms replaces the text for Payment.EarlyPayments, so the discounts would be lost. Describe them in Terms, or leave Terms out.");
        else if (IsKnownCulture(_invoice.Culture, out _) && Labels.Get(_invoice.Culture) is null)
            Error("FOL106", $"Folikon can describe discounts for paying early only in German, French and English, and not for '{_invoice.Culture}'. Describe them in Payment.Terms instead of Payment.EarlyPayments.");
    }

    /// <summary>Whether everything can be calculated, and what follows from the result.</summary>
    private void CheckAmounts()
    {
        var count = _errors.Count;
        foreach (var (i, line) in _invoice.Lines.Index())
        {
            CheckNumber(line.Quantity, $"Lines[{i}].Quantity");
            CheckNumber(line.UnitPrice, $"Lines[{i}].UnitPrice");
        }
        foreach (var (where, adjustment, _, _) in AllAdjustments()) CheckNumber(adjustment.Amount ?? 0, where);
        CheckNumber(_invoice.Prepaid, "Prepaid");
        if (_invoice.Prepaid is < 0 and >= -MaxNumber) Error("FOL113", "Prepaid is negative, which would raise the amount to pay. Write what the buyer has already paid as a positive amount.");
        if (_errors.Count > count || !CodeLists.IsCurrency(_invoice.Currency)) return;

        InvoiceTotals totals;
        try { totals = _totals = _invoice.GetTotals(); }
        catch (InvoiceException e)
        {
            _errors.AddRange(e.Problems);
            return;
        }
        catch (OverflowException)
        {
            Error("FOL102", "An amount is too large to be calculated. Check the quantities and prices, and whether a PriceQuantity is almost 0.");
            return;
        }
        LookForContradictions(totals);
        if (totals.Due <= 0) return;
        if (_invoice.Kind == InvoiceKind.CreditNote)
        {
            if (_invoice.Payment?.Terms is null)
                Error("BR-CO-25", "The credit note does not say how the buyer gets the money. Describe it in Payment.Terms, such as \"We will transfer this amount to your account.\"");
        }
        else if (_invoice.Payment is not { } payment || (payment.DueDate is null && payment.Terms is null))
        {
            Error("BR-CO-25", _invoice.Payment is { IsCollected: true }
                ? "The invoice does not say when you collect the money. Set Payment.DueDate to this day, or describe it in Payment.Terms."
                : "The invoice does not say when to pay. Set Payment.DueDate, or describe it in Payment.Terms.");
        }

        void CheckNumber(decimal number, string where)
        {
            if (Math.Abs(number) > MaxNumber) Error("FOL102", $"{where} is above 1,000,000,000,000, which must be a mistake.");
        }
    }

    /// <summary>Things that are allowed, but hardly ever meant.</summary>
    private void LookForContradictions(InvoiceTotals totals)
    {
        foreach (var (i, line) in _invoice.Lines.Index())
        {
            foreach (var (j, a) in line.Discounts.Index()) CheckSign(a, line.UnitPrice * line.Quantity, $"Lines[{i}].Discounts[{j}]");
            foreach (var (j, a) in line.Charges.Index()) CheckSign(a, line.UnitPrice * line.Quantity, $"Lines[{i}].Charges[{j}]");
        }
        foreach (var (i, a) in _invoice.Discounts.Index()) CheckSign(a, totals.LineTotal, $"Discounts[{i}]");
        foreach (var (i, a) in _invoice.Charges.Index()) CheckSign(a, totals.LineTotal, $"Charges[{i}]");

        if (_invoice.Kind == InvoiceKind.CreditNote)
        {
            if (totals.Gross < 0)
                Warn("FOL119", "The amounts of this credit note are negative, which turns it around: the buyer would have to pay. Write each Quantity as on the invoice that is credited, usually positive. This is only right if that invoice was negative itself.");
            // This happens when a credit note is made as a copy of an invoice that was already paid.
            if (totals.Prepaid > 0)
                Warn("FOL122", "The credit note has a Prepaid amount, so it says that this part was already paid back. Set Prepaid to 0 if the buyer still gets all of the money.");
            return;
        }
        // After payment, these dates are not used.
        if (totals.Due <= 0 || _invoice.Payment is not { } payment) return;
        if (payment.DueDate < _invoice.Date && _invoice.France is null) Warn("FOL116", "Payment.DueDate is before the date of the invoice.");
        foreach (var (i, early) in payment.EarlyPayments.Index())
        {
            if (early.Until < _invoice.Date) Warn("FOL117", $"Payment.EarlyPayments[{i}] ends before the date of the invoice, so nobody can use it.");
            else if (early.Until > payment.DueDate) Warn("FOL117", $"Payment.EarlyPayments[{i}] ends after Payment.DueDate, so the invoice offers a discount for paying late.");
        }

        void CheckSign(Adjustment adjustment, decimal basis, string where)
        {
            if (adjustment.Amount is { } amount && Math.Sign(amount) * Math.Sign(basis) < 0)
                Warn("FOL118", $"{where} (\"{adjustment.Reason}\") has another sign than the amount it belongs to, so a discount makes it larger and a charge makes it smaller. Discounts and charges are positive, except when something is taken back with a negative quantity.");
        }
    }

    private void LookForWarnings()
    {
        if (_invoice.Kind == InvoiceKind.CreditNote && _invoice.PrecedingInvoices.Count == 0)
            Warn("FOL110", "The credit note does not say which invoice it belongs to. Set PrecedingInvoices, unless it is for no particular one, such as a yearly bonus.");
        if (_invoice is { Seller.Address.Country: "DE", Kind: InvoiceKind.Invoice, DeliveryDate: null, Period: null })
            Warn("FOL111", "German law (§ 14 UStG) asks for the date of the delivery or service, also if it is the date of the invoice. Set DeliveryDate or Period.");
    }

    private IEnumerable<(string Name, Party Party)> Parties() => [("Seller", _invoice.Seller), ("Buyer", _invoice.Buyer)];

    /// <summary>All discounts and charges, with the rule that asks for their reason.</summary>
    private IEnumerable<(string Where, Adjustment Adjustment, string ReasonRule, bool IsOnLine)> AllAdjustments()
    {
        foreach (var (i, a) in _invoice.Discounts.Index()) yield return ($"Discounts[{i}]", a, "BR-33", false);
        foreach (var (i, a) in _invoice.Charges.Index()) yield return ($"Charges[{i}]", a, "BR-38", false);
        foreach (var (line, l) in _invoice.Lines.Index())
        {
            foreach (var (i, a) in l.Discounts.Index()) yield return ($"Lines[{line}].Discounts[{i}]", a, "BR-42", true);
            foreach (var (i, a) in l.Charges.Index()) yield return ($"Lines[{line}].Charges[{i}]", a, "BR-44", true);
        }
    }

    /// <summary>All VAT that is mentioned, with the end of the number that rules have for this place.</summary>
    private IEnumerable<(Vat Vat, string RuleNumber)> AllVat() => _invoice.Lines.Select(l => (l.Vat, "02"))
        .Concat(_invoice.Discounts.Where(d => d.Vat is not null).Select(d => (d.Vat!, "03")))
        .Concat(_invoice.Charges.Where(c => c.Vat is not null).Select(c => (c.Vat!, "04")));

    private static bool IsKnownCulture(string culture, out string message)
    {
        try
        {
            Formats.For(culture);
            message = "";
            return true;
        }
        catch (DocumentException e)
        {
            message = e.Message;
            return false;
        }
    }

    /// <summary>Checks the length and the check digits, which find almost all typing mistakes (ISO 13616).</summary>
    private static bool IsIban(string iban)
    {
        if (iban.Length is < 15 or > 34 || !iban.All(char.IsAsciiLetterOrDigit) || !iban[..2].All(char.IsAsciiLetter) || !iban[2..4].All(char.IsAsciiDigit)) return false;
        return CheckDigits.Mod97(iban[4..] + iban[..4]) == 1;
    }

    private void CheckDates()
    {
        foreach (var (where, date) in DatesOf(_invoice).Where(d => d.Date.Year < FirstYear))
            Error("FOL109", $"{where} has the year {date.Year}. It was probably never set, or has a year with two digits.");
    }

    /// <summary>Every date of an invoice.</summary>
    internal static IEnumerable<(string Where, DateOnly Date)> DatesOf(Invoice invoice)
    {
        IEnumerable<(string, DateOnly?)> all =
        [
            ("Date", invoice.Date), ("DeliveryDate", invoice.DeliveryDate), ("Period", invoice.Period?.From), ("Period", invoice.Period?.To), ("Payment.DueDate", invoice.Payment?.DueDate), ("France.PaidOn", invoice.France?.PaidOn),
            .. invoice.Lines.Index().SelectMany(l => new[] { ($"Lines[{l.Index}].Period", l.Item.Period?.From), ($"Lines[{l.Index}].Period", l.Item.Period?.To) }),
            .. invoice.PrecedingInvoices.Index().Select(p => ($"PrecedingInvoices[{p.Index}].Date", p.Item.Date)),
            .. (invoice.Payment?.EarlyPayments ?? []).Index().Select(e => ($"Payment.EarlyPayments[{e.Index}]", (DateOnly?)e.Item.Until)),
        ];
        return all.Where(d => d.Item2 is not null).Select(d => (d.Item1, d.Item2!.Value));
    }

    internal static bool HasMoreDecimals(decimal value, int decimals) => decimal.Round(value, decimals) != value;

    private void CheckTexts()
    {
        foreach (var (where, text) in Texts())
        {
            for (var i = 0; i < text?.Length; i++)
            {
                if (XmlConvert.IsXmlChar(text[i])) continue;
                if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i])) { i++; continue; }
                Error("FOL103", $"{where} contains the character U+{(int)text[i]:X4} at position {i}, which XML cannot hold. Remove it.");
                break;
            }
        }
    }

    /// <summary>Every text that ends up in the file. Codes are left out, because they are compared with lists.</summary>
    private IEnumerable<(string Where, string? Text)> Texts()
    {
        yield return ("Number", _invoice.Number);
        yield return ("Seller.TaxNumber", _invoice.Seller.TaxNumber);
        yield return ("Seller.LegalInformation", _invoice.Seller.LegalInformation);
        foreach (var (name, party) in Parties())
        {
            yield return ($"{name}.Name", party.Name);
            yield return ($"{name}.VatId", party.VatId);
            yield return ($"{name}.Number", party.Number);
            yield return ($"{name}.CompanyId.Value", party.CompanyId?.Value);
            yield return ($"{name}.ElectronicAddress.Value", party.ElectronicAddress?.Value);
            yield return ($"{name}.ContactName", party.ContactName);
            yield return ($"{name}.Phone", party.Phone);
            yield return ($"{name}.Email", party.Email);
            foreach (var text in Address($"{name}.Address", party.Address)) yield return text;
        }
        if (_invoice.DeliveryPlace is { } place)
        {
            yield return ("DeliveryPlace.Name", place.Name);
            foreach (var text in Address("DeliveryPlace.Address", place.Address)) yield return text;
        }
        foreach (var (i, line) in _invoice.Lines.Index())
        {
            yield return ($"Lines[{i}].Name", line.Name);
            yield return ($"Lines[{i}].Description", line.Description);
            yield return ($"Lines[{i}].Note", line.Note);
            yield return ($"Lines[{i}].ArticleNumber", line.ArticleNumber);
            yield return ($"Lines[{i}].BuyerArticleNumber", line.BuyerArticleNumber);
            yield return ($"Lines[{i}].Gtin", line.Gtin);
            yield return ($"Lines[{i}].OrderLine", line.OrderLine);
        }
        foreach (var (where, adjustment, _, _) in AllAdjustments()) yield return (where, adjustment.Reason);
        foreach (var reason in AllVat().Select(v => v.Vat.Reason).Distinct()) yield return ("Vat.Exempt or Vat.OutsideScope", reason);
        var references = _invoice.References;
        yield return ("References.Buyer", references.Buyer);
        yield return ("References.Order", references.Order);
        yield return ("References.SalesOrder", references.SalesOrder);
        yield return ("References.Contract", references.Contract);
        yield return ("References.Project", references.Project);
        yield return ("References.DeliveryNote", references.DeliveryNote);
        foreach (var (i, preceding) in _invoice.PrecedingInvoices.Index()) yield return ($"PrecedingInvoices[{i}].Number", preceding.Number);
        foreach (var (i, note) in _invoice.Notes.Index()) yield return ($"Notes[{i}].Text", note.Text);
        foreach (var (i, document) in _invoice.SupportingDocuments.Index())
        {
            yield return ($"SupportingDocuments[{i}].FileName", document.FileName);
            yield return ($"SupportingDocuments[{i}].Description", document.Description);
        }
        yield return ("France.LatePaymentPenalties", _invoice.France?.LatePaymentPenalties);
        yield return ("France.RecoveryCosts", _invoice.France?.RecoveryCosts);
        yield return ("France.EarlyPayment", _invoice.France?.EarlyPayment);
        yield return ("Payment.Terms", _invoice.Payment?.Terms);
        yield return ("Payment.Bic", _invoice.Payment?.Bic);
        yield return ("Payment.AccountName", _invoice.Payment?.AccountName);
        yield return ("Payment.Reference", _invoice.Payment?.Reference);
        yield return ("Payment.DirectDebit.MandateReference", _invoice.Payment?.DirectDebit?.MandateReference);
        yield return ("Payment.DirectDebit.CreditorId", _invoice.Payment?.DirectDebit?.CreditorId);
        yield return ("Payment.Card.Holder", _invoice.Payment?.Card?.Holder);

        static IEnumerable<(string, string?)> Address(string where, Address address) =>
        [
            ($"{where}.Line1", address.Line1), ($"{where}.Line2", address.Line2), ($"{where}.Line3", address.Line3),
            ($"{where}.PostalCode", address.PostalCode), ($"{where}.City", address.City), ($"{where}.Region", address.Region),
        ];
    }
}
