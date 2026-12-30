# Direct debit and card payments: design

Date: 30 December 2026
Status: approved by the owner on 30 December 2026, and built on the same day. It waits on the branch `feature/direct-debit` for version
1.1.0. While writing the plan, one point had to be corrected: the page shows the buyer's whole IBAN, see
[Proposals to check](#proposals-to-check), number 3. The owner agreed. [What the review changed](#what-the-review-changed) is at the end.

## What we are building, and why

An invoice can say that **the seller collects the money**: by SEPA direct debit, or from a payment card. Today Folikon only knows
transfers.

**Why:** we rebuilt 95 public sample invoices with Folikon, and one real invoice from a hosting company. Six of the realistic samples
are paid by direct debit or card, and so is the real one. Folikon's page of it says "Zu zahlen" and "So zahlen Sie", although the money
is collected. **The buyer could pay twice.** A program that reads the data has the same problem, because they say nothing about the
way of paying.

**Who it is for:** developers whose company collects its money. That is usual for hosting, software subscriptions, telephone,
electricity, rent, insurance and web shops.

**It works if** the page and the data both say clearly that the buyer has nothing to transfer, and the official validators accept the
invoice.

### Decided by the owner

- Direct debit and card payments are the next feature (30 December 2026).

Everything else here is a proposal. The ones most worth checking are under [Proposals to check](#proposals-to-check).

## What it looks like

```csharp
Payment = new()
{
    DueDate = new(2027, 1, 27),                                                     // the day on which you collect
    DirectDebit = new("M-10482-1", "DE98 ZZZ 0999 9999 999")                        // new: mandate and creditor ID
    {
        Iban = "DE89 3704 0044 0532 0130 00",                                       // the buyer's account
    },
},
```

```csharp
Payment = new() { DueDate = new(2027, 1, 4), Card = new("1234") { Holder = "Erika Muster" } },   // new: the last digits
```

The page then changes its words. Everything else stays where it is:

```
┌──────────────────┬──────────────────┬──────────────────┐
│ Wird abgebucht   │ Abbuchung am     │ Rechnungsdatum   │      today: Zu zahlen / Bitte zahlen bis
│ 1.360,62 €       │ 27.01.2027       │ 28.12.2026       │
└──────────────────┴──────────────────┴──────────────────┘
  ...
┌──────────────────────────────────────────────┐
│ Zahlung per Lastschrift                      │               today: So zahlen Sie
│ Wir buchen 1.360,62 € am 27.01.2027 von      │
│ Ihrem Konto ab. Bitte überweisen Sie nichts. │
│                                              │
│ Ihr Konto DE89 3704 0044 0532 0130 00        │
│ Mandatsreferenz M-10482-1                    │
│ Gläubiger-ID DE98ZZZ09999999999              │
└──────────────────────────────────────────────┘
```

With these details, the invoice is also the announcement that a direct debit needs: it has
[the amount, the day, the mandate reference and the creditor ID](https://gocardless.com/de/handbuch/artikel/sepa-pre-notification).

**An invoice that was already paid by card** is common in web shops: `Prepaid` is the whole amount and nothing is due. The box then
says "Mit Karte bezahlt" and shows the last digits. Nobody is asked for money.

## Approaches

| | What it means | For | Against |
|---|---|---|---|
| **A. Two properties** in `Payment`: `DirectDebit` and `Card` | As above | Only an addition. Each has exactly the details it needs, and the page can use the right words. | Two ways of paying can be set at once, so a check has to notice it. |
| **B. One property** `Payment.Method`, which is a transfer, a direct debit or a card | `Method = PaymentMethod.DirectDebit(…)` | Two at once are impossible. | `Payment.Iban` cannot go away after 1.0. There would be two ways to write a transfer. |
| **C. The code of the standard** and a free text | `MeansCode = "59"` | Covers everything: PayPal, cash, cheques. | Developers have to know the codes, and the page cannot explain anything. |

**Recommended: A.** It fits what is already there, and nobody has to look up a code. B would be better for a new library, but not for
one with a fixed API.

## Public API

Only additions. `Payment` gets `DirectDebit? DirectDebit` and `PaymentCard? Card`. Two new types:

- **`DirectDebit(string mandateReference, string creditorId)`** with `string? Iban`, the buyer's account. Spaces in the creditor ID and
  in the IBAN do not matter, as with `Payment.Iban`. The mandate reference stays as it is given.
- **`PaymentCard(string lastDigits)`** with `string? Holder`. It takes the last 4 to 6 digits and nothing else. Anything longer is an
  error at once, and the message does not repeat the number. A full card number must never get into an invoice (rule BR-51).

`Payment.DueDate` is the day on which the money is collected. Its description says so.

## What is written into the data

| | Direct debit | Card |
|---|---|---|
| Kind of payment (BT-81) | `59` for euros, otherwise `49` | `48` |
| Details | mandate (BT-89), creditor ID (BT-90), account of the buyer (BT-91) | last digits (BT-87), holder (BT-88) |
| Terms (BT-20) | the sentence from the page, or `Payment.Terms` | the same |
| When | something is due | something is due, or `Prepaid` is the whole amount |

- This is the same for ZUGFeRD, Factur-X and XRechnung.
- In all other cases, such as a credit note or an invoice with a credit balance, only `Terms` is used, as today. These are often copies
  of another invoice.
- `Payment.Reference` is written if it is given. The number of the invoice does not take its place, as it does for a transfer: the
  seller writes the text for the bank, not the buyer.
- In a language without texts, such as Dutch, the data have the day and all details, but no sentence.

## The page

| | German | French | English |
|---|---|---|---|
| Amount, direct debit | Wird abgebucht | Montant à prélever | To be collected |
| Amount, card | Wird abgebucht | Montant à débiter | To be charged |
| Day, direct debit | Abbuchung am | Prélèvement le | Collection date |
| Day, card | Abbuchung am | Débit le | Charge date |
| Heading, direct debit | Zahlung per Lastschrift | Paiement par prélèvement | Payment by direct debit |
| Heading, card | Zahlung mit Karte | Paiement par carte | Payment by card |
| Heading, already paid | Mit Karte bezahlt | Payé par carte | Paid by card |
| Sentence, direct debit | Wir buchen {amount} am {day} von Ihrem Konto ab. Bitte überweisen Sie nichts. | Nous prélèverons {amount} sur votre compte le {day}. Vous n’avez aucun virement à faire. | We will collect {amount} from your account on {day}. Please do not send a transfer. |
| Sentence, card | Wir buchen {amount} am {day} von Ihrer Karte ab. Bitte überweisen Sie nichts. | Nous débiterons votre carte de {amount} le {day}. Vous n’avez aucun virement à faire. | We will charge {amount} to your card on {day}. Please do not send a transfer. |
| Details | Ihr Konto, Mandatsreferenz, Gläubiger-ID, Karte, Karteninhaber | Votre compte, Référence du mandat, Identifiant créancier, Carte, Titulaire | Your account, Mandate reference, Creditor ID, Card, Cardholder |

- `Payment.Terms` replaces the sentence, as it does today. The headings stay.
- The page shows the buyer's whole IBAN if it is given. Whoever does not want that leaves `Iban` out: only an XRechnung needs it, and
  that has no page.
- For an invoice that was already paid by card, the box has the heading and the details, but no sentence. The big amount keeps its
  words: "Zu zahlen 0,00 €".

## Checks

| Code | When | Kind |
|---|---|---|
| `FOL130` | `Iban`, `DirectDebit` and `Card`: more than one is set. The buyer could pay twice, and XRechnung forbids it (BR-DE-23 to 25). | error |
| `FOL131` | The creditor ID or the mandate reference has a form that no bank accepts: too long, or a creditor ID that does not begin with a country and two digits. Only for euros. | error |
| `FOL132` | The check digits of the creditor ID are wrong, so it probably has a typing mistake. Only a warning, because some countries may calculate them in another way. | warning |
| `FOL133` | `EarlyPayments` with a direct debit or a card. The buyer does not choose the day, so nobody knows which amount is collected. The message names the way out: give the discount in `Discounts`. | error |
| `FOL101` | The buyer's IBAN has a typing mistake: the same check as for `Payment.Iban`. | error |
| `BR-DE-31` | An XRechnung with a direct debit, but without the buyer's IBAN. | error |

**Messages must not lead in a circle.** Today, `BR-50` says "Set Payment.Iban" if there is a `Bic` or `AccountName` alone. With a direct
debit, that would lead straight to `FOL130`. It says "leave them out" then. `BR-CO-25` asks for the day of collection. The warning
`FOL127` (no account given) does not appear, because the buyer needs none.

**Copies stay possible.** For a credit note, and if nothing is due, these checks do not complain about values that are not written.
We made this mistake with discounts for paying early, so each case gets a test.

Nothing that works today becomes an error, because all new errors need one of the new properties.

## What it does not do

- **Collect money,** or write the file for the bank (pain.008).
- **Check the 14 days** between the announcement and the direct debit. Many contracts agree on fewer, so a warning would mostly be
  wrong. The guide explains it.
- **Other ways of paying,** such as PayPal or cash. For an invoice that was paid, `Prepaid` and `Terms = "Bezahlt mit PayPal."` work today.
- **Several ways of paying** in one invoice.
- **The rounding amount.** The same real invoice is one cent off without it. This is a feature of its own.

## How we know that it works

1. **The official validators** accept direct debits and cards in ZUGFeRD and XRechnung, also with random invoices: Mustang, the
   validator of KoSIT, veraPDF, and the French rules for an invoice between French companies.
2. **Each mistake** that the official rules know is refused by us and by the validator.
3. **The public samples** with direct debit or card, rebuilt with Folikon, have the same payment details as the original.
4. **Existing invoices stay the same,** byte for byte. The test with 2,000 random invoices watches this.
5. **The page** gets approved pictures in the three languages: direct debit, card, and already paid. The owner looks at them before the
   release.

The guide gets a section "Direct debit and cards", and the README no longer lists both as missing.

## Release

It becomes part of **1.1.0**, together with XRechnung. The work happens on the branch `feature/direct-debit`, which starts from
`feature/xrechnung`, because XRechnung has rules of its own for it.

## Proposals to check

1. **Approach A,** with two properties.
2. **The words on the page,** above all "Wird abgebucht" and "Bitte überweisen Sie nichts."
3. **The buyer's whole IBAN is on the page.** The approved version shortened it to "DE89 … 3000". But the specification of Factur-X 1.10
   says in its second principle (rule BR-HYBRID-17) that the page contains all information that is in the data. The official sample with a
   direct debit shows the whole number as well.
4. **Setting two ways of paying is an error,** not a warning.
5. **No early-payment discount** together with a direct debit or a card.

## Left to the builder

- How the choice of words is divided between `PaymentDetails`, `Labels` and `ModernDesign`.

Settled while writing the plan: a mandate reference has
[at most 35 characters](https://scelliuspaiement.labanquepostale.fr/doc/en-EN/form-payment/payment-method/sepa/the-unique-mandate-reference.html),
and the French rules (version 1.4.04) say nothing about the way of paying.

## What the review changed

- **A wrong IBAN of the buyer in an XRechnung:** the message no longer says "leave it out", because an XRechnung needs the number. It also
  shows only the beginning and the end of the number, which belongs to somebody else.
- **`PaymentCard.Holder`** refuses texts with 12 or more digits. Somebody could write the whole card number there.
- **Long words with a deposit:** "Montant à prélever" and its amount stay on one line below the totals. The type gets smaller for that.
- **The example for own designs** no longer asks for money if nothing is due. This mistake was older than direct debits.

The reviewer asked whether creditor IDs can have signs such as `/`. The
[overview of the European Payments Council](https://www.oenb.at/dam/jcr:5193cd07-f090-4378-abcd-06d97c700ab2/EPC262-08-v12-0-Creditor-Identifier-Overview.pdf)
(version 12.0) answers it: the numbers of all countries only have letters and digits.
