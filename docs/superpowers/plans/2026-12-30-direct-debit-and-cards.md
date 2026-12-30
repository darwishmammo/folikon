# Direct Debit and Card Payments Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** An invoice can say that the seller collects the money by direct debit or card, so that nobody pays twice.

**Architecture:** `Payment` gets two properties, `DirectDebit` and `Card`. `PaymentDetails`, which already decides what the page and the data say about paying, carries them on; the writer and the ready-made design only read it from there. The new checks run only when these values are used, as with discounts for paying early.

**Tech Stack:** C# 14 on .NET 10, xUnit v3, Mustang 2.27.0, KoSIT validator 1.6.3 (XRechnung 3.0.2), veraPDF 1.30.4.

**Spec:** `docs/superpowers/specs/2026-12-30-direct-debit-and-cards-design.md`

## Worth the owner's attention

1. **The page shows the buyer's whole IBAN,** not "DE89 … 3000" as approved. The specification demands that everything in the data is on the page. Whoever does not want this leaves the IBAN out.
2. **Nothing changes for people who do not use it.** The data of 2,000 random invoices are compared with those of today.
3. **The owner looks at three new pictures** before the work counts as finished: direct debit, card, and already paid by card.
4. **Own layouts:** our example would hide a direct debit and ask for a transfer. Task 5 corrects the example, and the guide warns about it.

## Global Constraints

- All work is on the branch `feature/direct-debit`, which starts from `feature/xrechnung`. No push, no merge and no new version without the owner.
- `Folikon`, `Folikon.Layout` and `Folikon.Core` do not change. No new dependencies.
- Public members are only added. After Task 1, run `Folikon.Tests` with `FOLIKON_APPROVE_API=1`; `git diff tests/Folikon.Tests/Api` has no line that begins with a minus.
- The hash in `XmlTests.The_data_do_not_change_by_accident` does not change.
- Every new code that starts with `FOL` gets a heading in `docs/messages.md` in the same commit.
- A full card number never appears in a message, a file or a test output.
- Messages are English, name the property to change, and say how to fix it. No message may ask for something that leads to another error.
- Texts of the page are exactly those in the table of the spec. Amounts and days use the formats of the culture.
- Commit messages end with `Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>`.

## Review Focus

1. **Copies:** a credit note, an invoice that was paid by transfer, and an invoice with a credit balance, each made with `with` from an invoice with a direct debit. Expected: no error about the direct debit, and no trace of it in the data or on the page. (Tasks 1 and 3)
2. **Card numbers as payment services give them:** `**** 1234`, `4111111111111111`, `411111******1111`. Expected: refused at once, without repeating the input. (Task 1)
3. **Messages in a circle:** a direct debit together with `Bic`, or without `DueDate`. Expected: following the message leads to a valid invoice. (Task 3)
4. **Partly paid:** a deposit in `Prepaid`, and the rest is collected. Expected: the big amount and the last row of the totals say "Wird abgebucht" with the rest. (Task 2)
5. **Other currencies and languages:** a direct debit in CHF, and an invoice in Dutch. Expected: code 49 without SEPA checks; day and details without a sentence. (Tasks 1 and 3)

## Files

| File | What it is for |
|---|---|
| `src/Folikon.EInvoice/DirectDebit.cs`, `PaymentCard.cs` (new) | The two public types |
| `src/Folikon.EInvoice/Checks/CreditorId.cs` (new) | Form and check digits of a creditor ID |
| `src/Folikon.EInvoice/{Payment,PaymentDetails}.cs`, `Xml/CiiWriter.cs`, `Design/{Labels,ModernDesign}.cs`, `Checks/{InvoiceChecks,XRechnungChecks}.cs` | Changed |
| `tests/Folikon.EInvoice.Tests/CollectionTests.cs` (new) | Fast tests of data, page and checks |
| `tests/Samples/EInvoice/*.cs`, `tests/Folikon.Conformance.Tests/*.cs` | Samples, mistakes, random invoices, official validators, pictures |
| `docs/`, `CHANGELOG.md`, `src/Folikon.EInvoice/README.md`, `examples/OwnInvoiceDesign/StudioDesign.cs` | Texts and the example |

---

### Task 1: The two ways of paying in the data

**Files:**
- Create: `src/Folikon.EInvoice/DirectDebit.cs`, `src/Folikon.EInvoice/PaymentCard.cs`, `tests/Folikon.EInvoice.Tests/CollectionTests.cs`
- Modify: `Payment.cs`, `PaymentDetails.cs`, `Design/Labels.cs`, `Xml/CiiWriter.cs`, `tests/Samples/EInvoice/EInvoiceSamples.cs`, `tests/Folikon.Tests/Api/Folikon.EInvoice.txt`

**Interfaces, produced:**
- `public sealed record DirectDebit(string MandateReference, string CreditorId)` with `string? Iban { get; init; }`. Tidied with `Given.Text`, `Given.Code` and `Given.OptionalCode`.
- `public sealed record PaymentCard(string LastDigits)` with `string? Holder { get; init; }`. `LastDigits` is trimmed and must be 4 to 6 ASCII digits.
- `Payment.DirectDebit : DirectDebit?`, `Payment.Card : PaymentCard?`
- `PaymentDetails.DirectDebit`, `PaymentDetails.Card` (both null if they are not used), `PaymentDetails.IsPaidByCard : bool`
- `Labels.TermsDirectDebit`, `Labels.TermsCard`, with `{0}` for the amount and `{1}` for the day
- `EInvoiceSamples.DirectDebit()`, `.Card()`, `.PaidByCard()`

- [ ] **Step 1: Add the samples.** All three are `German()` with another `Payment`, so the amount is 1.360,62 €:

```csharp
/// <summary>The seller collects the money from the buyer's account.</summary>
public static Invoice DirectDebit() => German() with { Payment = new() { DueDate = new(2027, 1, 27), DirectDebit = new("M-10482-1", "DE98 ZZZ 0999 9999 999") { Iban = "DE89 3704 0044 0532 0130 00" } } };

/// <summary>The seller charges the buyer's card. In English.</summary>
public static Invoice Card() => German() with { Culture = "en-IE", Payment = new() { DueDate = new(2027, 1, 4), Card = new("1234") { Holder = "Erika Muster" } } };

/// <summary>As in a web shop: the card was charged before the invoice was written. In French.</summary>
public static Invoice PaidByCard()
{
    var invoice = German();
    return invoice with { Culture = "fr-FR", Prepaid = invoice.GetTotals().Gross, Payment = new() { Card = new("1234") } };
}
```

- [ ] **Step 2: Write the failing tests** in `CollectionTests`. `Means`, `Terms` and `Text(element, name)` are small helpers that find the elements in `ToXml()`:

```csharp
[Fact]
public void A_direct_debit_is_in_the_data()
{
    var settlement = Settlement(EInvoiceSamples.DirectDebit());
    // The schema wants it first.
    Assert.Equal(("CreditorReferenceID", "DE98ZZZ09999999999"), (settlement.Elements().First().Name.LocalName, settlement.Elements().First().Value));
    Assert.Equal(["TypeCode: 59", "IBANID: DE89370400440532013000"], Leaves(Means(settlement)));
    Assert.Equal(["Description: Wir buchen 1.360,62\u00A0€ am 27.01.2027 von Ihrem Konto ab. Bitte überweisen Sie nichts.", "DateTimeString: 20270127", "DirectDebitMandateID: M-10482-1"], Leaves(Terms(settlement)));
    Assert.Empty(settlement.Elements(Ram + "PaymentReference"));
}

[Fact]
public void A_card_is_in_the_data()
{
    Assert.Equal(["TypeCode: 48", "ID: 1234", "CardholderName: Erika Muster"], Leaves(Means(Settlement(EInvoiceSamples.Card()))));
    // How it was paid is still worth knowing. When to pay is not.
    var paid = Settlement(EInvoiceSamples.PaidByCard());
    Assert.Equal(["TypeCode: 48", "ID: 1234"], Leaves(Means(paid)));
    Assert.Null(Terms(paid));
}

[Fact]
public void Other_currencies_and_languages_are_possible()
{
    var debit = EInvoiceSamples.DirectDebit();
    Assert.Equal("TypeCode: 49", Leaves(Means(Settlement(debit with { Currency = "CHF" })))[0]);
    Assert.Equal(["DateTimeString: 20270127", "DirectDebitMandateID: M-10482-1"], Leaves(Terms(Settlement(debit with { Culture = "nl-NL" }))));
}

/// <summary>Such invoices are often copies. Nobody should think that money is collected.</summary>
[Fact]
public void Copies_do_not_collect_anything()
{
    var (debit, gross) = (EInvoiceSamples.DirectDebit(), EInvoiceSamples.DirectDebit().GetTotals().Gross);
    var both = debit.Payment! with { Card = new("1234"), Terms = "abc" };
    Invoice[] copies =
    [
        debit with { Kind = InvoiceKind.CreditNote, PrecedingInvoices = [new("1")], Payment = both },
        debit with { Prepaid = gross, Payment = debit.Payment with { Terms = "abc" } },
        debit with { Prepaid = gross + 1, Payment = both },
    ];
    Assert.All(copies, copy => Assert.Equal((copy with { Payment = new() { Terms = "abc" } }).ToXml(), copy.ToXml()));
}

[Theory, InlineData("123"), InlineData("1234567"), InlineData("4111111111111111"), InlineData("**** 1234"), InlineData("411111******1111"), InlineData("١٢٣٤"), InlineData("")]
public void Only_the_last_digits_of_a_card_are_accepted(string digits)
{
    var error = Assert.Throws<ArgumentException>(() => new PaymentCard(digits));
    Assert.Contains("4 to 6 digits", error.Message);
    // It could be a whole number, which must not get into a log.
    if (digits.Length > 0) Assert.DoesNotContain(digits, error.ToString());
}

[Fact]
public void Numbers_are_tidied()
{
    var debit = new DirectDebit(" Ref a-1 ", "de98 zzz 0999 9999 999") { Iban = "de89 3704 0044 0532 0130 00" };
    Assert.Equal(("Ref a-1", "DE98ZZZ09999999999", "DE89370400440532013000"), (debit.MandateReference, debit.CreditorId, debit.Iban));
    Assert.Equal("123456", new PaymentCard(" 123456 ").LastDigits);
}
```

- [ ] **Step 3: Run them.** `dotnet test --project tests/Folikon.EInvoice.Tests -- --filter-class "*CollectionTests"`. Expected: it does not compile, because `DirectDebit` and `PaymentCard` do not exist.
- [ ] **Step 4: Implement.**
  - `PaymentDetails.Of`: with something due, both are taken over, and `Describe` uses `TermsDirectDebit` or `TermsCard` instead of `TermsDue` if one is set and `DueDate` is given. `IsPaidByCard` is true for an invoice (not a credit note) with `Card`, `Due == 0` and `Prepaid > 0`; then only `Card` is taken over.
  - `CiiWriter`: `ram:CreditorReferenceID` is the first element of the settlement. One `ram:SpecifiedTradeSettlementPaymentMeans` has, in this order, `TypeCode`, `ApplicableTradeSettlementFinancialCard` (`ID`, `CardholderName`), `PayerPartyDebtorFinancialAccount/IBANID`, and the seller's account as today. It writes everything that is set, so that the validators can see our mistakes. `TypeCode`: `59` or, for other currencies than the euro, `49` with a direct debit; `48` with a card; otherwise as today. `ram:DirectDebitMandateID` is the last element of the terms, which are also written if there is nothing else in them.
  - `Payment`: the summary of `DueDate` adds that it is the day on which the money is collected, with a direct debit or a card. The remarks say what happens if nothing is due.
- [ ] **Step 5: Run the tests of `Folikon.EInvoice.Tests`.** Expected: all pass, and the hash in `XmlTests` is the old one. Approve the API and look at the difference.
- [ ] **Step 6: Commit** `feat: direct debit and cards in the data of an invoice`

---

### Task 2: The page says that nothing has to be transferred

**Files:**
- Modify: `Design/Labels.cs`, `Design/ModernDesign.cs`, `tests/Folikon.EInvoice.Tests/{CollectionTests,DesignTests}.cs`, `tests/Folikon.Conformance.Tests/ApprovedPictureTests.cs`

**Interfaces:**
- Consumes: `PaymentDetails.DirectDebit`, `.Card`, `.IsPaidByCard`, the three samples.
- Produces in `Labels`, with the texts of the spec: `AmountDebited`, `AmountCharged`, `DebitedOn`, `ChargedOn`, `ByDirectDebit`, `ByCard`, `PaidByCard`, `BuyerAccount`, `MandateReference`, `CreditorId`, `Card`, `CardHolder`.

- [ ] **Step 1: Write the failing tests.** Add `"debit"`, `"card"` and `"paid by card"` to `DesignTests.Samples`, so that `Everything_in_the_xml_is_on_the_page` covers them. In `CollectionTests`:

```csharp
[Theory]
[InlineData("de-DE", "Wird abgebucht", "Abbuchung am", "Zahlung per Lastschrift", "Bitte überweisen Sie nichts.", "Zu zahlen", "So zahlen Sie", "Bitte zahlen bis")]
[InlineData("fr-FR", "Montant à prélever", "Prélèvement le", "Paiement par prélèvement", "Vous n’avez aucun virement à faire.", "À payer", "Règlement", "À payer au plus tard le")]
[InlineData("en-IE", "To be collected", "Collection date", "Payment by direct debit", "Please do not send a transfer.", "Amount due", "How to pay", "Please pay by")]
public void A_direct_debit_does_not_ask_for_a_transfer(string culture, string amount, string day, string heading, string sentence, params string[] never)
{
    var text = PageText(EInvoiceSamples.DirectDebit() with { Culture = culture });
    Assert.All([amount, day, heading, sentence, "M-10482-1", "DE98ZZZ09999999999"], t => Assert.Contains(t, text));
    Assert.All(never, t => Assert.DoesNotContain(t, text));
}
```

  The same for `Card()` as `A_card_does_not_ask_for_a_transfer`, and for `PaidByCard()` as `An_invoice_paid_by_card_says_so`: heading from the spec, `1234`, no sentence, and none of the words for a day or a transfer. Two more: `A_deposit_leaves_the_rest_to_be_collected` (`Prepaid = 360.62m`: "Wird abgebucht" appears twice, each time with `1.000,00 €`), and `Own_terms_replace_only_the_sentence` (the heading and the mandate stay).

- [ ] **Step 2: Run them.** Expected: they fail, because the page says "Zu zahlen" and has no details.
- [ ] **Step 3: Implement.** `DueLabel` and the label of the day follow the way of paying. In `AddPayment`, the details are label and value, as for the account today; the card is shown as `… 1234`, the IBAN in groups of four.
- [ ] **Step 4: Run all tests of `Folikon.EInvoice.Tests`.** Expected: all pass.
- [ ] **Step 5: New pictures.** `ApprovedPictureTests.Electronic_invoices_look_as_approved` gets `"debit"`, `"card"` and `"paid"`, one page each, without a logo, with the accent `#1F4E79`. Run with `FOLIKON_APPROVE=1` and look at each picture. Expected: only three new files, no changed ones.
- [ ] **Step 6: Commit** `feat: the page says that the money is collected`

---

### Task 3: Say what is wrong

**Files:**
- Create: `src/Folikon.EInvoice/Checks/CreditorId.cs`
- Modify: `Checks/InvoiceChecks.cs`, `docs/messages.md`, `tests/Samples/EInvoice/BrokenInvoices.cs`, `tests/Folikon.EInvoice.Tests/CollectionTests.cs`

**Interfaces, produced:** `CreditorId.HasForm(string id) : bool` (`^[A-Z]{2}[0-9]{2}[A-Z0-9]{4,31}$`), `CreditorId.HasRightCheckDigits(string id) : bool` (without characters 5 to 7, the first four moved to the end, `CheckDigits.Mod97` is 1).

- [ ] **Step 1: Write the failing tests.** In `BrokenInvoices.Create`, with `debit = EInvoiceSamples.DirectDebit()` and `D(...)` for `debit` with another `Payment`:

| Code | Hint | Changed |
|---|---|---|
| `FOL130` | `Payment.Iban and Payment.DirectDebit` | `Iban` set as well |
| `FOL130` | `Payment.DirectDebit and Payment.Card` | `Card` set as well |
| `FOL131` | `CreditorId` | `"98ZZZ09999999999"`, and one with 36 characters |
| `FOL131` | `MandateReference` | 36 characters, and `"Mandat Größe"` |
| `FOL133` | `Discounts` | `EarlyPayments` set; the same with a card, and with a culture without texts |
| `FOL101` | `Payment.DirectDebit.Iban` | `"DE88 3704 0044 0532 0130 00"` |
| `FOL108` | `MandateReference`, `CreditorId` | empty |
| `FOL103` | `MandateReference`, `Card.Holder` | `"a\u0002b"` |
| `BR-50` | `Leave them out` | `Bic` set as well |
| `BR-CO-25` | `when you collect the money` | no `DueDate` |

  All with `official: null`, except `BR-CO-25`. In `CollectionTests`:
  - `The_official_example_of_a_creditor_id_is_right`: `DE98ZZZ09999999999` and `DE98ABC09999999999` are right, `DE99ZZZ09999999999` is wrong.
  - `A_typing_mistake_in_the_creditor_id_is_a_warning`: `FOL132`, and the invoice is written.
  - `Other_currencies_have_other_numbers`: `new("1", "123456")` in CHF has no problems.
  - `Copies_are_not_checked`: the copies of Task 1, but with wrong check digits, `Iban` and `EarlyPayments` as well, have no errors.
  - `Following_the_message_leads_to_a_valid_invoice`: starting with a direct debit, `Iban`, `Bic`, `EarlyPayments` and no `DueDate`, do what each message says; at the end, `Check()` is empty.

- [ ] **Step 2: Run them.** Expected: the new cases fail, because nothing is reported.
- [ ] **Step 3: Implement** `CheckCollection()` after `CheckAmounts`, with the same condition as `CheckEarlyPayments`: nothing for credit notes, and nothing if nothing is due. `FOL133` takes the place of `FOL104` and `FOL106`, and also applies to an XRechnung. `Texts()` gets the three new texts. Exact messages:
  - `FOL130`: "{Payment.Iban and Payment.DirectDebit} are both set, so the buyer could pay twice. Keep only one way of paying." With three, all are named.
  - `FOL131`: "Payment.DirectDebit.CreditorId is '{id}', which is not a SEPA creditor identifier. It begins with a country and two digits, such as \"DE98ZZZ09999999999\", and has at most 35 characters." and "Payment.DirectDebit.MandateReference is '{reference}', which banks do not accept. It can have at most 35 characters: letters without accents, digits, spaces and + ? / - : ( ) . , '. Write it as in the mandate."
  - `FOL132`: "Payment.DirectDebit.CreditorId is '{id}', and its check digits are wrong. Compare it with the letter in which you got it. If your country calculates them in another way, you can ignore this."
  - `FOL133`: "You collect the money, so the buyer cannot choose to pay early, and nobody knows which amount is meant. Leave Payment.EarlyPayments out. If the buyer gets the discount in any case, give it in Discounts."
  - `BR-50`: "Payment.Bic and Payment.AccountName belong to an account that the buyer pays into, but you collect the money. Leave them out."
  - `BR-CO-25`: "The invoice does not say when you collect the money. Set Payment.DueDate to this day, or describe it in Payment.Terms."
- [ ] **Step 4: Run all tests of `Folikon.EInvoice.Tests`, `DocsTests` and `EInvoiceMistakeTests`.** Expected: all pass. `Mustang_sees_the_same_mistakes` lists the cases of `BR-CO-25` that the official files only warn about; there are three now instead of two.
- [ ] **Step 5: Commit** `feat: find mistakes in direct debits`

---

### Task 4: XRechnung and the official validators

**Files:**
- Modify: `Checks/XRechnungChecks.cs`, `tests/Samples/EInvoice/{BrokenInvoices,RandomInvoice}.cs`, `tests/Folikon.Conformance.Tests/{XRechnungConformanceTests,XRechnungRandomTests,EInvoiceConformanceTests,EInvoiceMistakeTests}.cs`, `tests/Folikon.EInvoice.Tests/CollectionTests.cs`, `tests/Folikon.Smoke/Program.cs`

**Interfaces, produced:** `RandomInvoice.Collected(Invoice invoice, int seed) : Invoice`: by `seed % 3` a direct debit, a card, or already paid by card (only if the gross amount is above 0, otherwise a card). A third has own `Terms`. The buyer's IBAN is always there. `Create(seed)` itself does not change.

- [ ] **Step 1: Write the failing tests.**
  - `BrokenInvoices.XRechnung`: `BR-DE-31`, hint `Payment.DirectDebit.Iban`, for `Authority()` with a direct debit without `Iban`.
  - `CollectionTests.An_XRechnung_knows_who_collects_the_money`: `Authority()` with the payment of each of the three samples has no problems in `CheckXRechnung()`, above all no `FOL127`. The codes are `59`, `48` and `48`.
  - `XRechnungConformanceTests.All_samples_are_accepted`: these three as `debit`, `card` and `paid-by-card`.
  - `XRechnungConformanceTests.Two_ways_of_paying_are_refused_there_as_well`: written without checks, `Iban` with `DirectDebit` gives `BR-DE-25-b`, `Iban` with `Card` gives `BR-DE-24-b`.
  - `XRechnungRandomTests`: 60 invoices from `Collected(CreateXRechnung(seed), seed)` are accepted.
  - `EInvoiceMistakeTests.Mustang_accepts_direct_debits_and_cards`: 45 from `Collected(Create(seed), seed)` as XML, and the three samples as PDF, which veraPDF checks as well.
  - `EInvoiceConformanceTests.French_invoices_follow_the_official_French_rules`: 20 more from `Collected(CreateFrench(seed), seed)`, without credit notes; the paid ones get `France.PaidOn`.
- [ ] **Step 2: Run them.** Expected: `BR-DE-31` is not reported by us, and `FOL127` appears for the direct debit. The validators may already accept the rest, because Task 1 writes it.
- [ ] **Step 3: Implement.** `BR-DE-31`: "An XRechnung has to name the account from which you collect the money. Set Payment.DirectDebit.Iban to the buyer's IBAN." `FOL127` does not appear with a direct debit or a card.
- [ ] **Step 4: Every system.** `tests/Folikon.Smoke` writes `einvoice-direct-debit` from the sample.
- [ ] **Step 5: Run the conformance tests and `Folikon.EInvoice.Tests`.** Expected: all pass, and no validator reports anything new.
- [ ] **Step 6: Commit** `feat: direct debit and cards in an XRechnung`

---

### Task 5: Guide, example and change log

**Files:**
- Modify: `docs/guide/e-invoices.md`, `tests/Samples/Guide/EInvoiceSample.cs`, `src/Folikon.EInvoice/README.md`, `CHANGELOG.md`, `examples/OwnInvoiceDesign/StudioDesign.cs`, `tests/Folikon.Conformance.Tests/ExampleTests.cs`

- [ ] **Step 1: Write the failing test** `ExampleTests.The_own_design_refuses_a_direct_debit`: `StudioDesign` throws `NotSupportedException` for its sample invoice with a direct debit instead of the IBAN, and with a card.
- [ ] **Step 2: Run it.** Expected: it fails, because the design makes a page that asks for a transfer.
- [ ] **Step 3: Correct the example.** `OnlyWhatIsShown` leaves out `DirectDebit` and `Card`.
- [ ] **Step 4: Write the texts.**
  - Guide, new section "Direct debit and cards" after "Supporting documents": both code samples of the spec, compiled in `EInvoiceSample.cs`; what the page says then; that the invoice announces the direct debit, usually 14 days before, unless something else was agreed; that an invoice paid by card needs `Prepaid`; how to write one paid with PayPal (`Prepaid` and `Terms`); that own layouts have to show the way of paying themselves.
  - README of the package: "direct debit and cards" leaves the list of what is missing. New in this list: other types such as corrected invoices, and a rounding amount.
  - Change log, in "1.1.0 (not published yet)": one paragraph.
- [ ] **Step 5: Compare with the public samples.** In `artifacts/real-invoices/compare`, the program takes over direct debits and cards. Expected: for `EN16931_SEPA_Prenotification`, `03.01a` to `03.05a`, `01.03` and `01.04`, nothing about a mandate, a creditor ID, the buyer's account or a card is missing, except in `03.01a`, where the buyer gets money back.
- [ ] **Step 6: Run `DocsTests`, `ExampleTests` and `eng/check-package.ps1`.** Expected: all pass.
- [ ] **Step 7: Commit** `docs: direct debit and cards`

---

## At the end

1. All nine test runs, `eng/check-package.ps1` and `eng/check-platforms.ps1`.
2. A review of the whole branch by a fresh reviewer who may run code, with the Review Focus above. One pass of corrections, each with a test that failed first.
3. The owner gets the three pictures to look at.
4. The branch stays local. The owner decides whether it joins the open pull request for 1.1.0.
