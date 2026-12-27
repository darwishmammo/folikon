using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Core.Text;
using Folikon.Tests.Shared;

namespace Folikon.Conformance.Tests;

/// <summary>Documents that are unusual but allowed. They must conform just like ordinary ones.</summary>
internal static class AwkwardDocuments
{
    public static IReadOnlyDictionary<string, Action<Stream>> All { get; } = new SortedDictionary<string, Action<Stream>>(StringComparer.Ordinal)
    {
        ["composed-letters"] = s => Write(s, ComposedLetters.Load(('é', 'e', '´', 101, 0), ('ñ', 'n', '˜', 101, 0)), (StructureType.Paragraph, "Café Núñez, señor")),
        ["empty-page"] = s => Write(s, DefaultFonts.Regular),
        ["heading-levels"] = s => Write(s, DefaultFonts.Regular, [.. "1231233456121".Select(level => (StructureType.Heading1 + (level - '1'), $"Level {level}"))]),
        ["no-heading"] = s => Write(s, DefaultFonts.Regular, (StructureType.Paragraph, "Text")),
        ["substituted-characters"] = s => Write(s, DefaultFonts.Regular,
            (StructureType.Paragraph, "Icon \uE000 end"), (StructureType.Paragraph, "Never a character: \uFFFE \uFDD0 \U0001FFFF"),
            (StructureType.Paragraph, "Invisible \u3164 end"), (StructureType.Paragraph, "Other scripts: 漢字 \U000F0000 عميل \uE000")),
    };

    private static void Write(Stream stream, FontFace font, params (StructureType Type, string Text)[] lines)
    {
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Awkward", "en"));
        var page = document.BeginPage(SampleDocuments.PageWidth, SampleDocuments.PageHeight);
        var preparer = new TextPreparer(new OpenTypeShaper(), new(font), MissingCharacterPolicy.Substitute, _ => { });
        foreach (var (i, (type, text)) in lines.Index())
        {
            var (element, x) = (document.Root.AddChild(type), SampleDocuments.Margin);
            foreach (var run in preparer.Prepare(text, "en"))
            {
                page.DrawText(element, x, 100 + 20 * i, 12, new(0, 0, 0), run);
                x += SampleDocuments.WidthOf(run, 12);
            }
        }
        document.Finish();
    }
}
