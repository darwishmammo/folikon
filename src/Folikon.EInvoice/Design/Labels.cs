using System.Globalization;

namespace Folikon.EInvoice.Design;

/// <summary>All texts that Folikon writes on invoices itself. Those with {0} are filled in with <see cref="Fill"/>.</summary>
internal sealed record Labels
{
    private static readonly Labels German = new()
    {
        Language = "de",
        Invoice = "Rechnung",
        // Not "Gutschrift": in German VAT law, that is an invoice which the buyer writes.
        CreditNote = "Rechnungskorrektur",
        Number = "Nr. {0}",
        AmountDue = "Zu zahlen",
        CreditBalance = "Guthaben",
        AmountCredited = "Gutschriftbetrag",
        PayBy = "Bitte zahlen bis",
        PaidOn = "Bezahlt am",
        InvoiceDate = "Rechnungsdatum",
        Date = "Datum",
        BillTo = "Rechnung an",
        Details = "Details",
        DeliverTo = "Lieferadresse",
        HowToPay = "So zahlen Sie",
        AmountDebited = "Wird abgebucht",
        AmountCharged = "Wird abgebucht",
        DebitedOn = "Abbuchung am",
        ChargedOn = "Abbuchung am",
        ByDirectDebit = "Zahlung per Lastschrift",
        ByCard = "Zahlung mit Karte",
        PaidByCard = "Mit Karte bezahlt",
        BuyerAccount = "Ihr Konto",
        MandateReference = "Mandatsreferenz",
        CreditorId = "Gläubiger-ID",
        Card = "Karte",
        CardHolder = "Karteninhaber",
        DeliveryDate = "Lieferdatum",
        Period = "Leistungszeitraum",
        CustomerNumber = "Kundennummer",
        BuyerReference = "Ihre Referenz",
        Order = "Ihre Bestellung",
        SalesOrder = "Unser Auftrag",
        Contract = "Vertrag",
        Project = "Projekt",
        DeliveryNote = "Lieferschein",
        SupportingDocuments = "Anlagen",
        PrecedingInvoice = "Zu Rechnung",
        SupplierNumber = "Lieferantennummer",
        NumberAndDate = "{0} vom {1}",
        VatId = "USt-IdNr. {0}",
        TaxNumber = "Steuernummer {0}",
        CompanyNumber = "Registernummer {0}",
        Position = "Pos.",
        Description = "Beschreibung",
        Quantity = "Menge",
        Price = "Preis",
        VatRate = "USt.",
        Amount = "Betrag",
        PriceFor = "je {0}",
        ArticleNumber = "Art.-Nr. {0}",
        BuyerArticleNumber = "Ihre Art.-Nr. {0}",
        OrderLine = "Bestellposition {0}",
        Discount = "abzüglich {0} {1}",
        Charge = "zuzüglich {0} {1}",
        Subtotal = "Zwischensumme",
        Net = "Netto",
        VatOn = "{0} USt. auf {1}",
        Total = "Gesamt",
        Prepaid = "Bereits gezahlt",
        AccountHolder = "Kontoinhaber",
        PaymentReference = "Verwendungszweck",
        TermsDue = "Zahlbar bis {0} ohne Abzug.",
        TermsEarly = "Bei Zahlung bis {0} gewähren wir {1} Skonto, zu zahlen sind dann {2}.",
        TermsDirectDebit = "Wir buchen {0} am {1} von Ihrem Konto ab. Bitte überweisen Sie nichts.",
        TermsCard = "Wir buchen {0} am {1} von Ihrer Karte ab. Bitte überweisen Sie nichts.",
        ReverseCharge = "Steuerschuldnerschaft des Leistungsempfängers",
        IntraEuSupply = "Steuerfreie innergemeinschaftliche Lieferung",
        Export = "Steuerfreie Ausfuhrlieferung",
    };

    private static readonly Labels French = new()
    {
        Language = "fr",
        Invoice = "Facture",
        CreditNote = "Avoir",
        Number = "N° {0}",
        AmountDue = "À payer",
        CreditBalance = "Crédit en votre faveur",
        AmountCredited = "Montant crédité",
        PayBy = "À payer au plus tard le",
        PaidOn = "Payé le",
        InvoiceDate = "Date de facture",
        Date = "Date",
        BillTo = "Facturé à",
        Details = "Détails",
        DeliverTo = "Adresse de livraison",
        HowToPay = "Règlement",
        AmountDebited = "Montant à prélever",
        AmountCharged = "Montant à débiter",
        DebitedOn = "Prélèvement le",
        ChargedOn = "Débit le",
        ByDirectDebit = "Paiement par prélèvement",
        ByCard = "Paiement par carte",
        PaidByCard = "Payé par carte",
        BuyerAccount = "Votre compte",
        MandateReference = "Référence du mandat",
        CreditorId = "Identifiant créancier",
        Card = "Carte",
        CardHolder = "Titulaire",
        DeliveryDate = "Date de livraison",
        Period = "Période",
        CustomerNumber = "Numéro client",
        BuyerReference = "Votre référence",
        Order = "Votre commande",
        SalesOrder = "Notre commande",
        Contract = "Contrat",
        Project = "Projet",
        DeliveryNote = "Bon de livraison",
        SupportingDocuments = "Pièces jointes",
        PrecedingInvoice = "Facture d’origine",
        SupplierNumber = "Numéro fournisseur",
        NumberAndDate = "{0} du {1}",
        VatId = "N° TVA {0}",
        TaxNumber = "N° fiscal {0}",
        CompanyNumber = "N° d’entreprise {0}",
        Position = "N°",
        Description = "Désignation",
        Quantity = "Quantité",
        Price = "Prix HT",
        VatRate = "TVA",
        Amount = "Montant HT",
        PriceFor = "par {0}",
        ArticleNumber = "Réf. {0}",
        BuyerArticleNumber = "Votre réf. {0}",
        OrderLine = "Ligne de commande {0}",
        Discount = "moins {0} {1}",
        Charge = "plus {0} {1}",
        Subtotal = "Sous-total",
        Net = "Total HT",
        VatOn = "TVA {0} sur {1}",
        Total = "Total TTC",
        Prepaid = "Déjà réglé",
        AccountHolder = "Titulaire",
        PaymentReference = "Référence",
        TermsDue = "Payable au plus tard le {0}.",
        TermsEarly = "En cas de paiement au plus tard le {0}, escompte de {1}, soit {2} à payer.",
        TermsDirectDebit = "Nous prélèverons {0} sur votre compte le {1}. Vous n’avez aucun virement à faire.",
        TermsCard = "Nous débiterons votre carte de {0} le {1}. Vous n’avez aucun virement à faire.",
        ReverseCharge = "Autoliquidation",
        IntraEuSupply = "Livraison intracommunautaire exonérée de TVA",
        Export = "Exportation exonérée de TVA",
    };

    private static readonly Labels English = new()
    {
        Language = "en",
        Invoice = "Invoice",
        CreditNote = "Credit note",
        Number = "No. {0}",
        AmountDue = "Amount due",
        CreditBalance = "Credit balance",
        AmountCredited = "Amount credited",
        PayBy = "Please pay by",
        PaidOn = "Paid on",
        InvoiceDate = "Invoice date",
        Date = "Date",
        BillTo = "Bill to",
        Details = "Details",
        DeliverTo = "Deliver to",
        HowToPay = "How to pay",
        AmountDebited = "To be collected",
        AmountCharged = "To be charged",
        DebitedOn = "Collection date",
        ChargedOn = "Charge date",
        ByDirectDebit = "Payment by direct debit",
        ByCard = "Payment by card",
        PaidByCard = "Paid by card",
        BuyerAccount = "Your account",
        MandateReference = "Mandate reference",
        CreditorId = "Creditor ID",
        Card = "Card",
        CardHolder = "Cardholder",
        DeliveryDate = "Delivery date",
        Period = "Period",
        CustomerNumber = "Customer number",
        BuyerReference = "Your reference",
        Order = "Your order",
        SalesOrder = "Our order",
        Contract = "Contract",
        Project = "Project",
        DeliveryNote = "Delivery note",
        SupportingDocuments = "Attachments",
        PrecedingInvoice = "Original invoice",
        SupplierNumber = "Supplier number",
        NumberAndDate = "{0} of {1}",
        VatId = "VAT ID {0}",
        TaxNumber = "Tax number {0}",
        CompanyNumber = "Company number {0}",
        Position = "No.",
        Description = "Description",
        Quantity = "Quantity",
        Price = "Price",
        VatRate = "VAT",
        Amount = "Amount",
        PriceFor = "per {0}",
        ArticleNumber = "Item no. {0}",
        BuyerArticleNumber = "Your item no. {0}",
        OrderLine = "Order line {0}",
        Discount = "less {0} {1}",
        Charge = "plus {0} {1}",
        Subtotal = "Subtotal",
        Net = "Net",
        VatOn = "{0} VAT on {1}",
        Total = "Total",
        Prepaid = "Already paid",
        AccountHolder = "Account holder",
        PaymentReference = "Reference",
        TermsDue = "Payable by {0} without deduction.",
        TermsEarly = "If you pay by {0}, you get a discount of {1} and pay {2}.",
        TermsDirectDebit = "We will collect {0} from your account on {1}. Please do not send a transfer.",
        TermsCard = "We will charge {0} to your card on {1}. Please do not send a transfer.",
        ReverseCharge = "Reverse charge",
        IntraEuSupply = "Intra-Community supply, exempt from VAT",
        Export = "Export outside the EU, exempt from VAT",
    };

    /// <summary>The language of these texts: "de", "fr" or "en".</summary>
    public required string Language { get; init; }

    public required string Invoice { get; init; }
    public required string CreditNote { get; init; }
    public required string Number { get; init; }
    public required string AmountDue { get; init; }
    public required string CreditBalance { get; init; }
    public required string AmountCredited { get; init; }
    public required string PayBy { get; init; }
    public required string PaidOn { get; init; }
    public required string InvoiceDate { get; init; }
    public required string Date { get; init; }
    public required string BillTo { get; init; }
    public required string Details { get; init; }
    public required string DeliverTo { get; init; }
    public required string HowToPay { get; init; }
    public required string AmountDebited { get; init; }
    public required string AmountCharged { get; init; }
    public required string DebitedOn { get; init; }
    public required string ChargedOn { get; init; }
    public required string ByDirectDebit { get; init; }
    public required string ByCard { get; init; }
    public required string PaidByCard { get; init; }
    public required string BuyerAccount { get; init; }
    public required string MandateReference { get; init; }
    public required string CreditorId { get; init; }
    public required string Card { get; init; }
    public required string CardHolder { get; init; }
    public required string DeliveryDate { get; init; }
    public required string Period { get; init; }
    public required string CustomerNumber { get; init; }
    public required string BuyerReference { get; init; }
    public required string Order { get; init; }
    public required string SalesOrder { get; init; }
    public required string Contract { get; init; }
    public required string Project { get; init; }
    public required string DeliveryNote { get; init; }
    public required string SupportingDocuments { get; init; }
    public required string PrecedingInvoice { get; init; }
    public required string SupplierNumber { get; init; }
    public required string NumberAndDate { get; init; }
    public required string VatId { get; init; }
    public required string TaxNumber { get; init; }
    public required string CompanyNumber { get; init; }
    public required string Position { get; init; }
    public required string Description { get; init; }
    public required string Quantity { get; init; }
    public required string Price { get; init; }
    public required string VatRate { get; init; }
    public required string Amount { get; init; }
    public required string PriceFor { get; init; }
    public required string ArticleNumber { get; init; }
    public required string BuyerArticleNumber { get; init; }
    public required string OrderLine { get; init; }
    public required string Discount { get; init; }
    public required string Charge { get; init; }
    public required string Subtotal { get; init; }
    public required string Net { get; init; }
    public required string VatOn { get; init; }
    public required string Total { get; init; }
    public required string Prepaid { get; init; }
    public required string AccountHolder { get; init; }
    public required string PaymentReference { get; init; }
    public required string TermsDue { get; init; }
    public required string TermsEarly { get; init; }
    public required string TermsDirectDebit { get; init; }
    public required string TermsCard { get; init; }
    public required string ReverseCharge { get; init; }
    public required string IntraEuSupply { get; init; }
    public required string Export { get; init; }

    /// <summary>The texts for a culture such as "de-AT", or null if Folikon has none in this language.</summary>
    public static Labels? Get(string culture) => culture.Split('-')[0].ToLowerInvariant() switch
    {
        "de" => German,
        "fr" => French,
        "en" => English,
        _ => null,
    };

    /// <summary>Puts values into a text.</summary>
    public static string Fill(string text, params ReadOnlySpan<object?> values) => string.Format(CultureInfo.InvariantCulture, text, values);

    /// <summary>Why no VAT is charged, or null if there is nothing to explain.</summary>
    public static string? ReasonFor(Vat vat, Labels? labels) => vat.Reason ?? vat.Category switch
    {
        "AE" => labels?.ReverseCharge,
        "K" => labels?.IntraEuSupply,
        "G" => labels?.Export,
        _ => null,
    };
}
