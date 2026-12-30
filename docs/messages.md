# Messages

Every warning and every problem of an invoice has a code that stays the same. Programs can check for it; the text can get
clearer with a new version. Codes that begin with `BR-` are not listed here: they are the
[rules of EN 16931](https://docs.peppol.eu/poacc/billing/3.0/rules/ubl-tc434/), those with `BR-FR-` are French, and those with
`BR-DE-` are German. `PEPPOL-` stands for rules that XRechnung takes from Peppol.

Errors without a code are exceptions. Their message always says what is wrong, where, and how to fix it.

**While a document is created** you find warnings in `document.Warnings`:
[FOL001](#fol001) · [FOL002](#fol002) · [FOL010](#fol010) · [FOL011](#fol011) · [FOL012](#fol012)

**Problems of an invoice** are in `invoice.Check()` or `invoice.CheckXRechnung()`, and in `InvoiceException.Problems`. Errors stop
the invoice. The warnings of a PDF are also in `document.Warnings`; those of an XRechnung are only in `CheckXRechnung()`.

## FOL001

**A character was replaced, because no font has it.** This only happens with `doc.ReplaceMissingCharacters()`; otherwise it is an
error. The message names the character and its place. Add a font that has it to `Theme.Fallbacks`; see
[Fonts](guide/fonts.md#characters-that-a-font-lacks).

## FOL002

**The colour profile of an image is damaged or of another kind, so it is ignored.** The colours are then read as sRGB, which
is right for nearly all images. If they look wrong, save the image again as sRGB.

## FOL010

**A part of an SVG image is missing,** because Folikon does not draw it. The message names it, for example `filter`, `marker` or a
colour such as `oklch(…)`. The rest of the image is there. Look at the page: if something important is missing, save the image without
this feature, or as PNG. The same code tells you that the file refers to another file or website, which Folikon never opens. See
[Images](guide/images.md#svg-and-charts).

## FOL011

**A rule in the style sheet of an SVG image is not understood,** such as `rect:hover` or `[x="1"]`. Names of elements,
classes, IDs and elements inside others work. Most such rules only matter in a browser.

## FOL012

**A link in a header or footer became plain text.** Screen readers skip these places, so nobody who needs one would find
the link. If it matters, put it into the document as well.

## FOL101

**The IBAN is wrong.** Its check digits do not match, or it does not have the right form. Copy it again from the bank. The message says
whether it is yours (`Payment.Iban`) or the buyer's (`Payment.DirectDebit.Iban`).

## FOL102

**A number is too large,** or a calculation with it is. Check quantities, prices, and whether a `PriceQuantity` is almost 0.

## FOL103

**A text has a character that is not allowed there:** a line break in the number of the invoice, or an invisible control character that
XML cannot hold. The message says where it is.

## FOL104

**`Payment.Terms` and `Payment.EarlyPayments` are both set.** The first replaces the text of the second, so the discounts would be lost.
Describe them in `Terms`, or leave `Terms` out.

## FOL105

**A discount or charge on a line names a VAT rate.** It always has the one of its line. Leave the rate out, or put the
adjustment on the invoice.

## FOL106

**Discounts for paying early cannot be described in this language.** Folikon has texts in German, French and English. Write your
own in `Payment.Terms`.

## FOL107

**The culture of the invoice is not known.** Set `Invoice.Culture` to a name such as `de-DE`.

## FOL108

**A value is there, but empty,** such as a note without a text. Give it a value, or leave it out.

## FOL109

**A date has an impossible year.** It was probably never set, or has a year with two digits.

## FOL110

**Warning: a credit note does not say which invoice it belongs to.** Set `PrecedingInvoices`, unless it is for no particular one,
such as a yearly bonus.

## FOL111

**Warning: a German invoice does not say when the delivery was.** The law (§ 14 UStG) asks for it, also if it is the date of the
invoice. Set `DeliveryDate` or `Period`.

## FOL112

**Warning: an invoice between French companies lacks the details that are needed since September 2026.** Platforms refuse it without
them. Set `France`, the SIREN numbers and the electronic addresses of both.

## FOL113

**`Prepaid` is negative,** which would raise the amount to pay. Write what the buyer has already paid as a positive amount.

## FOL114

**A percentage belongs to a kind of VAT that no line has,** so it would be lost. Name the VAT of a line, or leave it out to
include all lines.

## FOL115

**An amount has more decimals than the format allows,** probably from a division. Round it before you create the invoice, for
example with `Math.Round(value, 4)`.

## FOL116

**Warning: the invoice is due before its own date.** Check `Payment.DueDate`.

## FOL117

**Warning: the time for a discount for paying early makes no sense.** It ends before the date of the invoice, or after the
invoice is due.

## FOL118

**Warning: a discount makes an amount larger, or a charge makes it smaller.** Both are written as positive numbers. This is only
right if something is taken back with a negative quantity.

## FOL119

**Warning: the amounts of a credit note are negative,** which turns it around: the buyer would have to pay. Write each quantity as on
the invoice that is credited, usually positive.

## FOL120

**The XML of another program cannot be attached.** The message says why, for example because it is not CII, or because the
document already has an invoice.

## FOL121

**The ready-made design has no texts in this language.** It speaks German, French and English. Use your own layout with
`doc.AttachInvoice(invoice)` for others.

## FOL122

**Warning: a credit note has a `Prepaid` amount,** so it says that this part was already paid back. Set it to 0 if the buyer still
gets all of the money.

## FOL123

**An invoice between French companies has supporting documents.** The French rules allow only fixed words as their description, and
Folikon does not know them yet. Leave `SupportingDocuments` empty, and send the documents separately.

## FOL124

**`Invoice.France` is set, but the invoice is written as XRechnung.** That is a German format, which cannot hold these details. Use a
copy without them: `(invoice with { France = null }).SaveXRechnung(path)`.

## FOL125

**An XRechnung names several earlier invoices.** The form of XRechnung that Folikon writes (CII) has room for only one. Leave the most
important one in `PrecedingInvoices`, and name the others in `Notes`.

## FOL126

**Warning: a "Leitweg-ID" has wrong check digits or another form.** The last two digits follow from all others, so one of them was
probably typed wrongly. The authority would not receive the invoice. Compare the number with the one in the order. If the buyer uses
numbers of another kind that only look similar, you can ignore this.

## FOL127

**Warning: an XRechnung does not say where to pay.** Set `Payment.Iban`, or describe the way of paying in `Payment.Terms`.

## FOL128

**Warning: an XRechnung is larger than 15 MB, or has more than 200 supporting documents.** The invoice portal of the German federation
refuses it then. In the XML, a document needs a third more than its own size. Make the documents smaller, put several into one PDF, or
ask the authority for another way.

## FOL129

**Warning: a code is newer than the validator of the authorities.** The European standard allows it, but the validator for XRechnung of
31 August 2026 does not know it and refuses the invoice. This concerns the country `SS` (South Sudan), the currency `STN`, the registers
`0249` to `0251`, the address scheme `9960` and the Spanish reasons `VATEX-ES-…`. Use another code if one fits, or ask the authority.

## FOL130

**An invoice has more than one way of paying.** You collect the money by direct debit or card, but the invoice also has an account for a
transfer, or both of these. The buyer could pay twice. Keep only one of `Payment.Iban`, `Payment.DirectDebit` and `Payment.Card`.

## FOL131

**The details of a SEPA direct debit have a form that no bank accepts.** A creditor identifier begins with a country and two digits, such as
`DE98ZZZ09999999999`. A mandate reference can have letters without accents, digits, spaces and a few signs. Both have at most 35
characters.

## FOL132

**Warning: the check digits of a creditor identifier are wrong,** so it probably has a typing mistake. Compare it with the letter in which
you got it. If your country calculates them in another way, you can ignore this.

## FOL133

**Discounts for paying early, but the seller collects the money.** The buyer cannot choose to pay early then, and nobody knows which amount
is collected. Leave `Payment.EarlyPayments` out. If the buyer gets the discount in any case, give it in `Discounts`.
