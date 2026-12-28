using Folikon.Core.Images;
using Folikon.Layout.Text;

namespace Folikon.Layout.Pages;

/// <summary>What the pages of a section have in common. Sizes are in points.</summary>
/// <param name="Header">Repeated at the top of each page. Screen readers skip it.</param>
/// <param name="FirstHeader">Replaces the header on the first page of the document. An empty block means no header there.</param>
/// <param name="Footer">Repeated at the bottom of each page.</param>
/// <param name="Gap">The distance between header or footer and the content.</param>
/// <param name="ShowOutlines">Draws a thin line around each block, to see why something is where it is.</param>
/// <param name="Background">Behind everything on each page. Screen readers skip it.</param>
/// <param name="FirstBackground">Replaces the background on the first page of the document. One without a picture means none there.</param>
internal sealed record PageTemplate(double Width, double Height, Blocks.Edges Margins, Block? Header, Block? FirstHeader, Block? Footer, double Gap, bool ShowOutlines = false, PageBackground? Background = null, PageBackground? FirstBackground = null);

/// <summary>A picture that is as large as possible on a page.</summary>
/// <param name="Name">What to call it in error messages.</param>
/// <param name="TextStyle">The font and language for text in it.</param>
internal sealed record PageBackground(IPicture? Picture, string Name, TextStyle TextStyle);

/// <summary>A part of the document that begins on a new page and has its own kind of pages.</summary>
internal sealed record Section(Block Body, PageTemplate Template);
