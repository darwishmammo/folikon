using System.Globalization;
using System.Text;
using System.Xml;
using Folikon.EInvoice.Design;

namespace Folikon.EInvoice.Xml;

/// <summary>
/// Writes an invoice as UN/CEFACT Cross Industry Invoice: version D25A-1 in the EN 16931 profile of Factur-X, or version D16B as
/// XRechnung. The order of the elements is fixed by the schema, and the same in both.
/// </summary>
internal sealed class CiiWriter
{
    public const string Profile = "urn:cen.eu:en16931:2017";

    private const string XRechnungProfile = Profile + "#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0", XRechnungProcess = "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0";

    private const string Rsm = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100",
        Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100",
        Qdt = "urn:un:unece:uncefact:data:standard:QualifiedDataType:100",
        Udt = "urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100";

    private const string AmountFormat = "0.00", PriceFormat = "0.00##########################", QuantityFormat = "0.############################";

    private readonly XmlWriter _xml;
    private readonly Invoice _invoice;
    private readonly InvoiceTotals _totals;
    private readonly PaymentDetails _payment;
    private readonly Labels? _labels;
    private readonly bool _isXRechnung;

    private CiiWriter(XmlWriter xml, Invoice invoice, InvoiceFormat format)
    {
        (_xml, _invoice, _totals, _labels, _isXRechnung) = (xml, invoice, invoice.GetTotals(), Labels.Get(invoice.Culture), format == InvoiceFormat.XRechnung);
        _payment = PaymentDetails.Of(invoice, _totals);
        if (_isXRechnung) _payment = _payment with { Terms = Skonto.AddTo(_payment.Terms, invoice.Date, _payment.EarlyPayments) };
    }

    public static byte[] Write(Invoice invoice, InvoiceFormat format = InvoiceFormat.FacturX)
    {
        var stream = new MemoryStream();
        using (var xml = XmlWriter.Create(stream, new() { Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), Indent = true, IndentChars = "  ", NewLineChars = "\n" }))
            new CiiWriter(xml, invoice, format).WriteInvoice();
        return stream.ToArray();
    }

    private void WriteInvoice()
    {
        _xml.WriteStartDocument();
        _xml.WriteStartElement("rsm", "CrossIndustryInvoice", Rsm);
        foreach (var (prefix, uri) in new[] { ("rsm", Rsm), ("ram", Ram), ("qdt", Qdt), ("udt", Udt) }) _xml.WriteAttributeString("xmlns", prefix, null, uri);
        Part("rsm:ExchangedDocumentContext", () =>
        {
            if ((_isXRechnung ? XRechnungProcess : _invoice.France?.CodeFor(_invoice, _totals)) is { } process) Part("ram:BusinessProcessSpecifiedDocumentContextParameter", () => Text("ram:ID", process));
            Part("ram:GuidelineSpecifiedDocumentContextParameter", () => Text("ram:ID", _isXRechnung ? XRechnungProfile : Profile));
        });
        Part("rsm:ExchangedDocument", () =>
        {
            Text("ram:ID", _invoice.Number);
            Text("ram:TypeCode", _invoice.Kind == InvoiceKind.CreditNote ? "381" : "380");
            Date("ram:IssueDateTime", _invoice.Date);
            foreach (var note in FrenchDetails.AllNotes(_invoice, _payment)) Part("ram:IncludedNote", () => { Text("ram:Content", note.Text); Text("ram:SubjectCode", note.Subject); });
        });
        Part("rsm:SupplyChainTradeTransaction", () =>
        {
            foreach (var line in _totals.Lines) Part("ram:IncludedSupplyChainTradeLineItem", () => WriteLine(line));
            Part("ram:ApplicableHeaderTradeAgreement", WriteAgreement);
            // Version 1.10 allows leaving this out if it is empty, but programs with an older schema then refuse the whole invoice.
            Part("ram:ApplicableHeaderTradeDelivery", WriteDelivery);
            Part("ram:ApplicableHeaderTradeSettlement", WriteSettlement);
        });
        _xml.WriteEndDocument();
    }

    private void WriteLine(LineAmounts amounts)
    {
        var line = amounts.Line;
        Part("ram:AssociatedDocumentLineDocument", () =>
        {
            Text("ram:LineID", amounts.Id);
            if (line.Note is not null) Part("ram:IncludedNote", () => Text("ram:Content", line.Note));
        });
        Part("ram:SpecifiedTradeProduct", () =>
        {
            Text("ram:GlobalID", line.Gtin, "schemeID", "0160");
            Text("ram:SellerAssignedID", line.ArticleNumber);
            Text("ram:BuyerAssignedID", line.BuyerArticleNumber);
            Text("ram:Name", line.Name);
            Text("ram:Description", line.Description);
        });
        Part("ram:SpecifiedLineTradeAgreement", () =>
        {
            if (line.OrderLine is not null) Part("ram:BuyerOrderReferencedDocument", () => Text("ram:LineID", line.OrderLine));
            Part("ram:NetPriceProductTradePrice", () =>
            {
                Text("ram:ChargeAmount", Number(line.UnitPrice, PriceFormat));
                if (line.PriceQuantity != 1) Text("ram:BasisQuantity", Number(line.PriceQuantity, QuantityFormat), "unitCode", line.Unit.Code);
            });
        });
        Part("ram:SpecifiedLineTradeDelivery", () => Text("ram:BilledQuantity", Number(line.Quantity, QuantityFormat), "unitCode", line.Unit.Code));
        Part("ram:SpecifiedLineTradeSettlement", () =>
        {
            Part("ram:ApplicableTradeTax", () => WriteVat(line.Vat));
            WritePeriod(line.Period);
            foreach (var discount in amounts.Discounts) WriteAdjustment(discount, isCharge: false, hasVat: false);
            foreach (var charge in amounts.Charges) WriteAdjustment(charge, isCharge: true, hasVat: false);
            Part("ram:SpecifiedTradeSettlementLineMonetarySummation", () => Text("ram:LineTotalAmount", Amount(amounts.Net)));
        });
    }

    private void WriteAgreement()
    {
        var references = _invoice.References;
        Text("ram:BuyerReference", references.Buyer);
        Part("ram:SellerTradeParty", () => WriteParty(_invoice.Seller, _invoice.Seller.LegalInformation, _invoice.Seller.TaxNumber));
        Part("ram:BuyerTradeParty", () => WriteParty(_invoice.Buyer, null, null));
        WriteReference("ram:SellerOrderReferencedDocument", references.SalesOrder);
        WriteReference("ram:BuyerOrderReferencedDocument", references.Order);
        WriteReference("ram:ContractReferencedDocument", references.Contract);
        foreach (var document in _invoice.SupportingDocuments) WriteDocument(document);
        // The schema requires a name as well as the number that the standard asks for.
        if (references.Project is not null) Part("ram:SpecifiedProcuringProject", () => { Text("ram:ID", references.Project); Text("ram:Name", references.Project); });
    }

    private void WriteDocument(SupportingDocument document) => Part("ram:AdditionalReferencedDocument", () =>
    {
        Text("ram:IssuerAssignedID", document.FileName);
        // UNTDID 1001: a document that belongs to the invoice.
        Text("ram:TypeCode", "916");
        Text("ram:Name", document.Description);
        Start("ram:AttachmentBinaryObject");
        _xml.WriteAttributeString("mimeCode", document.MediaType);
        _xml.WriteAttributeString("filename", document.FileName);
        _xml.WriteBase64(document.Content, 0, document.Content.Length);
        _xml.WriteEndElement();
    });

    private void WriteParty(Party party, string? legalInformation, string? taxNumber)
    {
        Text("ram:ID", party.Number);
        Text("ram:Name", party.Name);
        Text("ram:Description", legalInformation);
        if (party.CompanyId is { } company) Part("ram:SpecifiedLegalOrganization", () => Text("ram:ID", company.Value, "schemeID", company.Scheme));
        if ((party.ContactName ?? party.Phone ?? party.Email) is not null)
        {
            Part("ram:DefinedTradeContact", () =>
            {
                Text("ram:PersonName", party.ContactName);
                if (party.Phone is not null) Part("ram:TelephoneUniversalCommunication", () => Text("ram:CompleteNumber", party.Phone));
                if (party.Email is not null) Part("ram:EmailURIUniversalCommunication", () => Text("ram:URIID", party.Email));
            });
        }
        WriteAddress(party.Address);
        if (party.ElectronicAddress is { } address) Part("ram:URIUniversalCommunication", () => Text("ram:URIID", address.Value, "schemeID", address.Scheme));
        if (party.VatId is not null) Part("ram:SpecifiedTaxRegistration", () => Text("ram:ID", party.VatId, "schemeID", "VA"));
        if (taxNumber is not null) Part("ram:SpecifiedTaxRegistration", () => Text("ram:ID", taxNumber, "schemeID", "FC"));
    }

    private void WriteAddress(Address address) => Part("ram:PostalTradeAddress", () =>
    {
        Text("ram:PostcodeCode", address.PostalCode);
        Text("ram:LineOne", address.Line1);
        Text("ram:LineTwo", address.Line2);
        Text("ram:LineThree", address.Line3);
        Text("ram:CityName", address.City);
        Text("ram:CountryID", address.Country);
        Text("ram:CountrySubDivisionName", address.Region);
    });

    private void WriteDelivery()
    {
        if (_invoice.DeliveryPlace is { } place) Part("ram:ShipToTradeParty", () => { Text("ram:Name", place.Name); WriteAddress(place.Address); });
        if (_invoice.DeliveryDate is { } date) Part("ram:ActualDeliverySupplyChainEvent", () => Date("ram:OccurrenceDateTime", date));
        WriteReference("ram:DespatchAdviceReferencedDocument", _invoice.References.DeliveryNote);
    }

    private void WriteSettlement()
    {
        Text("ram:CreditorReferenceID", _payment.DirectDebit?.CreditorId);
        Text("ram:PaymentReference", _payment.Reference);
        Text("ram:InvoiceCurrencyCode", _invoice.Currency);
        if (_payment is not { Iban: null, DirectDebit: null, Card: null })
        {
            Part("ram:SpecifiedTradeSettlementPaymentMeans", () =>
            {
                // UNTDID 4461: a direct debit, a card or a transfer. SEPA has codes of its own, and is only possible in euros.
                var isEuro = _invoice.Currency == "EUR";
                Text("ram:TypeCode", _payment.DirectDebit is not null ? (isEuro ? "59" : "49") : _payment.Card is not null ? "48" : isEuro ? "58" : "30");
                if (_payment.Card is { } card) Part("ram:ApplicableTradeSettlementFinancialCard", () => { Text("ram:ID", card.LastDigits); Text("ram:CardholderName", card.Holder); });
                if (_payment.DirectDebit?.Iban is { } debited) Part("ram:PayerPartyDebtorFinancialAccount", () => Text("ram:IBANID", debited));
                if (_payment.Iban is not null) Part("ram:PayeePartyCreditorFinancialAccount", () => { Text("ram:IBANID", _payment.Iban); Text("ram:AccountName", _payment.AccountName); });
                if (_payment.Bic is not null) Part("ram:PayeeSpecifiedCreditorFinancialInstitution", () => Text("ram:BICID", _payment.Bic));
            });
        }
        // UNTDID 4461: not defined. An XRechnung always has to say something about paying, also if there is nothing to pay.
        else if (_isXRechnung) Part("ram:SpecifiedTradeSettlementPaymentMeans", () => Text("ram:TypeCode", "1"));
        foreach (var vat in _totals.VatAmounts)
        {
            Part("ram:ApplicableTradeTax", () =>
            {
                Text("ram:CalculatedAmount", Amount(vat.Amount));
                WriteVat(vat.Vat, vat.Base);
            });
        }
        WritePeriod(_invoice.Period);
        foreach (var discount in _totals.Discounts) WriteAdjustment(discount, isCharge: false, hasVat: true);
        foreach (var charge in _totals.Charges) WriteAdjustment(charge, isCharge: true, hasVat: true);
        var payday = _payment.DueDate ?? _payment.PaidOn;
        if (_payment.Terms is not null || payday is not null || _payment.DirectDebit is not null)
        {
            Part("ram:SpecifiedTradePaymentTerms", () =>
            {
                Text("ram:Description", _payment.Terms);
                if (payday is { } date) Date("ram:DueDateDateTime", date);
                Text("ram:DirectDebitMandateID", _payment.DirectDebit?.MandateReference);
            });
        }
        Part("ram:SpecifiedTradeSettlementHeaderMonetarySummation", () =>
        {
            Text("ram:LineTotalAmount", Amount(_totals.LineTotal));
            if (_totals.Charges.Count > 0) Text("ram:ChargeTotalAmount", Amount(_totals.ChargeTotal));
            if (_totals.Discounts.Count > 0) Text("ram:AllowanceTotalAmount", Amount(_totals.DiscountTotal));
            Text("ram:TaxBasisTotalAmount", Amount(_totals.Net));
            Text("ram:TaxTotalAmount", Amount(_totals.Vat), "currencyID", _invoice.Currency);
            Text("ram:GrandTotalAmount", Amount(_totals.Gross));
            if (_totals.Prepaid != 0) Text("ram:TotalPrepaidAmount", Amount(_totals.Prepaid));
            Text("ram:DuePayableAmount", Amount(_totals.Due));
        });
        foreach (var preceding in _invoice.PrecedingInvoices)
        {
            Part("ram:InvoiceReferencedDocument", () =>
            {
                Text("ram:IssuerAssignedID", preceding.Number);
                if (preceding.Date is { } date) Part("ram:FormattedIssueDateTime", () => DateText("qdt:DateTimeString", date));
            });
        }
    }

    /// <summary>The VAT of a line or adjustment or, with an amount, of everything that is taxed alike. Only there, reasons are allowed.</summary>
    private void WriteVat(Vat vat, decimal? basis = null)
    {
        Text("ram:TypeCode", "VAT");
        if (basis is { } amount)
        {
            Text("ram:ExemptionReason", Labels.ReasonFor(vat, _labels));
            Text("ram:BasisAmount", Amount(amount));
        }
        Text("ram:CategoryCode", vat.Category);
        if (basis is not null) Text("ram:ExemptionReasonCode", vat.ReasonCode);
        // Something that VAT does not cover has no rate, not even 0 (BR-O-05). But XRechnung wants one for the sum (BR-DE-14).
        if (vat.Category != "O" || (_isXRechnung && basis is not null)) Text("ram:RateApplicablePercent", Percent(vat.Rate));
    }

    private void WriteAdjustment(AdjustmentAmount adjustment, bool isCharge, bool hasVat) => Part("ram:SpecifiedTradeAllowanceCharge", () =>
    {
        Part("ram:ChargeIndicator", () => Text("udt:Indicator", isCharge ? "true" : "false"));
        if (adjustment.Fraction is { } fraction)
        {
            Text("ram:CalculationPercent", Percent(fraction));
            Text("ram:BasisAmount", Amount(adjustment.Base));
        }
        Text("ram:ActualAmount", Amount(adjustment.Amount));
        Text("ram:Reason", adjustment.Reason);
        if (hasVat) Part("ram:CategoryTradeTax", () => WriteVat(adjustment.Vat));
    });

    private void WritePeriod(Period? period)
    {
        if (period is null) return;
        Part("ram:BillingSpecifiedPeriod", () =>
        {
            if (period.From is { } from) Date("ram:StartDateTime", from);
            if (period.To is { } to) Date("ram:EndDateTime", to);
        });
    }

    private void WriteReference(string name, string? number)
    {
        if (number is not null) Part(name, () => Text("ram:IssuerAssignedID", number));
    }

    private void Date(string name, DateOnly date) => Part(name, () => DateText("udt:DateTimeString", date));

    /// <summary>102 is the code for year, month and day without separators.</summary>
    private void DateText(string name, DateOnly date) => Text(name, date.ToString("yyyyMMdd", CultureInfo.InvariantCulture), "format", "102");

    private void Part(string name, Action content)
    {
        Start(name);
        content();
        _xml.WriteEndElement();
    }

    /// <summary>An element with a text. Without a text, nothing is written, because empty elements are not allowed.</summary>
    private void Text(string name, string? text, string? attribute = null, string? value = null)
    {
        if (string.IsNullOrEmpty(text)) return;
        Start(name);
        if (attribute is not null && value is not null) _xml.WriteAttributeString(attribute, value);
        _xml.WriteString(text);
        _xml.WriteEndElement();
    }

    private void Start(string name)
    {
        var prefix = name[..3];
        _xml.WriteStartElement(prefix, name[4..], prefix switch { "ram" => Ram, "udt" => Udt, "qdt" => Qdt, _ => Rsm });
    }

    private static string Amount(decimal amount) => Number(amount, AmountFormat);

    private static string Percent(decimal fraction) => Number(fraction * 100, PriceFormat);

    private static string Number(decimal number, string format) => number.ToString(format, CultureInfo.InvariantCulture);
}
