namespace Folikon.Tests.Shared;

/// <summary>Sample text for the 24 official languages of the European Union.</summary>
internal static class EuText
{
    public static readonly IReadOnlyDictionary<string, string> Sentences = new SortedDictionary<string, string>(StringComparer.Ordinal)
    {
        ["bg"] = "Моля, платете фактурата в срок от четиринадесет дни след получаването ѝ.",
        ["cs"] = "Příliš žluťoučký kůň úpěl ďábelské ódy, faktura je splatná dnes.",
        ["da"] = "Fakturaen på 1.250 kr. skal betales inden fjorten dage, også på Ærø.",
        ["de"] = "Bitte überweisen Sie den Betrag für die größere Lieferung bis zum 31. März.",
        ["el"] = "Παρακαλούμε εξοφλήστε το τιμολόγιο μέσα σε δεκατέσσερις ημέρες.",
        ["en"] = "Please pay this invoice within fourteen days of the date shown above.",
        ["es"] = "El señor Núñez pagará la factura en un plazo de catorce días, ¿verdad?",
        ["et"] = "Palun tasuge arve neljateistkümne päeva jooksul, ärge jätke võlga õhku.",
        ["fi"] = "Maksakaa lasku neljäntoista päivän kuluessa, kiitos hyvästä yhteistyöstä.",
        ["fr"] = "Veuillez régler la facture n°\u00A012 dès réception\u202F; le solde est de 1\u202F234,56\u00A0€.",
        ["ga"] = "Íoc an sonrasc seo laistigh de cheithre lá dhéag ón dáta thuas, le do thoil.",
        ["hr"] = "Molimo platite račun u roku od četrnaest dana; hvala na žurnom plaćanju.",
        ["hu"] = "Kérjük, a számlát tizennégy napon belül fizesse ki; köszönjük, hű ügyfelünk.",
        ["it"] = "Si prega di pagare la fattura entro quattordici giorni, perché così è più facile.",
        ["lt"] = "Prašome apmokėti sąskaitą per keturiolika dienų nuo jos gavimo, ačiū.",
        ["lv"] = "Lūdzu, samaksājiet rēķinu četrpadsmit dienu laikā pēc tā saņemšanas.",
        ["mt"] = "Jekk jogħġbok ħallas il-fattura fi żmien erbatax-il ġurnata mid-data ta’ fuq.",
        ["nl"] = "Gelieve deze factuur binnen veertien dagen te betalen, inclusief één toeslag.",
        ["pl"] = "Prosimy opłacić fakturę w ciągu czternastu dni; życzymy miłego dnia.",
        ["pt"] = "Por favor, pague a fatura no prazo de catorze dias; não há exceções.",
        ["ro"] = "Vă rugăm să plătiți factura în termen de paisprezece zile și să păstrați dovada.",
        ["sk"] = "Prosíme, uhraďte túto faktúru do štrnástich dní, ďakujeme za rýchlu platbu.",
        ["sl"] = "Prosimo, plačajte račun v štirinajstih dneh; hvala za želeno hitrost.",
        ["sv"] = "Vänligen betala fakturan inom fjorton dagar, även om leveransen är på väg.",
    };

    /// <summary>Letters beyond a–z that each language needs, plus shared punctuation under "common".</summary>
    public static readonly IReadOnlyDictionary<string, string> Letters = new SortedDictionary<string, string>(StringComparer.Ordinal)
    {
        ["bg"] = "абвгдежзийклмнопрстуфхцчшщъьюя",
        ["cs"] = "áčďéěíňóřšťúůýž",
        ["da"] = "æøå",
        ["de"] = "äöüßẞ",
        ["el"] = "αβγδεζηθικλμνξοπρστυφχψωςάέήίόύώϊϋΐΰ",
        ["en"] = "abcdefghijklmnopqrstuvwxyz",
        ["es"] = "áéíñóúü¿¡",
        ["et"] = "äöõüšž",
        ["fi"] = "äöåšž",
        ["fr"] = "àâæçéèêëîïôœùûüÿ",
        ["ga"] = "áéíóúḃċḋḟġṁṗṡṫ",
        ["hr"] = "čćđšž",
        ["hu"] = "áéíóöőúüű",
        ["it"] = "àèéìòù",
        ["lt"] = "ąčęėįšųūž",
        ["lv"] = "āčēģīķļņšūž",
        ["mt"] = "ċġħż",
        ["nl"] = "éëïóöüĳ",
        ["pl"] = "ąćęłńóśźż",
        ["pt"] = "àáâãçéêíóôõú",
        ["ro"] = "ăâîșț",
        ["sk"] = "áäčďéíĺľňóôŕšťúýž",
        ["sl"] = "čšž",
        ["sv"] = "åäö",
        ["common"] = "0123456789.,;:!?()/%&+-€„“”»«‘’–—…§°×№\u00A0\u202F\u2011\u2212",
    };
}
