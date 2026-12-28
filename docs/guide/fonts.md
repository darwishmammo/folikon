# Fonts

Folikon has a font of its own, Noto Sans, in regular, bold, italic and bold italic. It covers all official languages of the
EU, and its digits are equally wide, so that amounts line up. You do not have to do anything to use it, also in a
container without any fonts.

## Fonts of your own

```csharp
var corporate = FontFamily.FromFiles("Corporate-Regular.ttf", bold: "Corporate-Bold.ttf", italic: "Corporate-Italic.ttf", boldItalic: "Corporate-BoldItalic.ttf");
return new Theme { Font = corporate };
```

TrueType and OpenType fonts work (`.ttf`, `.otf`, `.ttc`). `FromBytes` takes them from memory, for example from the resources of
your program. Load a family once and use it again: it can be shared by documents and threads.

Headings, table headers and totals are bold, so nearly every document needs the regular and the bold font. The others can be
left out if you do not use them. If a style is missing, saving stops with an error, because a made-up bold would look wrong.

**Licences:** Folikon puts the characters that you use into the file. The font has to allow that. If it says that it does
not, Folikon refuses it. What it says is not always the whole contract, so check the licence of fonts that you buy.

## Characters that a font lacks

```csharp
doc.Theme(new Theme { Fallbacks = [font] });
```

Folikon looks for each character in the font of the text, then in the `Fallbacks` in their order, and then in Noto Sans. If
none has it, saving stops with an error that names the character and its place. This is the default, because an empty box in
an invoice is worse than an error. `doc.ReplaceMissingCharacters()` shows a replacement sign instead and adds a
[warning](../messages.md#fol001).

## Fonts of the computer

```csharp
return new Theme { Font = FontFamily.Installed("Segoe UI") };
```

This finds a font by its name on the computer that runs the program. Use it only if you control this computer. A server often
has other fonts than your desk, and then you get an error there, or another version of the font with other widths.

## What is not supported

Variable fonts use their default style. Fonts with colours, such as emoji fonts, are shown in one colour or refused.
