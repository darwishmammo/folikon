using Folikon.Core.Documents;
using Folikon.Core.Images;
using Folikon.Core.Objects;

namespace Folikon.Core.Drawing;

/// <summary>Writes drawing steps as a form, which is a piece of content with everything that it needs.</summary>
internal sealed class PictureForm(EmbeddedPictures pictures, IPictureFonts fonts, Area area)
{
    /// <summary>PDF/A allows 28 settings to be saved at the same time. The page around the picture also needs some.</summary>
    private const int MaxSaved = 20;

    private readonly PdfOutput _content = new(), _operands = new();
    private readonly SortedDictionary<string, PdfReference> _settings = new(StringComparer.Ordinal), _forms = new(StringComparer.Ordinal), _patterns = new(StringComparer.Ordinal), _fontReferences = new(StringComparer.Ordinal);
    private readonly Dictionary<Paint.Gradient, string> _patternOf = [], _maskOf = [];
    private readonly Dictionary<(string, double), string> _nameOfOpacity = [];
    private readonly Dictionary<int, string> _nameOfForm = [];

    // The opacity that all stops of a gradient have, or null if there are several.
    private readonly Dictionary<IReadOnlyList<GradientStop>, double?> _opacityOfStops = new(ReferenceEqualityComparer.Instance);

    // The operands that each operator was last given, so that long charts do not repeat them for every line. A pen has many.
    private readonly Stack<(Dictionary<string, string> Operands, (Pen, double)? Pen)> _saved = [];
    private Dictionary<string, string> _current = new(StringComparer.Ordinal);
    private (Pen Pen, double Scale)? _pen;

    public bool HasTransparency { get; private set; }

    /// <summary>True if a part of it is only visible through a mask.</summary>
    public bool HasMask { get; private set; }

    /// <summary>Draws a picture that is already in the file, in the same units.</summary>
    public void DrawPicture(PdfReference picture) => Operator("Do", new PdfName(NameOf(picture)));

    public void Draw(IReadOnlyList<DrawingStep> steps)
    {
        foreach (var step in steps)
        {
            switch (step)
            {
                case DrawingStep.Fill fill:
                    DrawWith(fill.Paint, isStroke: false, () =>
                    {
                        WritePath(fill.Path);
                        Operator(fill.EvenOdd ? "f*" : "f");
                    });
                    break;
                case DrawingStep.Stroke stroke: DrawWith(stroke.Paint, isStroke: true, () => DrawStroke(stroke)); break;
                case DrawingStep.Clip clip: DrawClipped(clip); break;
                case DrawingStep.Mask mask: DrawMasked(mask); break;
                case DrawingStep.Group group: DrawGroup(group); break;
                case DrawingStep.Image image: DrawImage(image); break;
                case DrawingStep.Text text: DrawText(text); break;
            }
        }
    }

    /// <summary>Writes the form.</summary>
    /// <param name="matrix">From the units of the picture to those of the place where the form is used.</param>
    /// <param name="isGroup">True if everything in it is first drawn together and then put on the page as one.</param>
    public PdfReference Finish(Matrix matrix, bool isGroup)
    {
        var dictionary = new PdfDictionary
        {
            ["Type"] = new PdfName("XObject"),
            ["Subtype"] = new PdfName("Form"),
            ["BBox"] = new PdfArray(new PdfReal(area.Left), new PdfReal(area.Top), new PdfReal(area.Right), new PdfReal(area.Bottom)),
        };
        if (matrix != Matrix.Identity)
            dictionary["Matrix"] = new PdfArray(new PdfPrecise(matrix.A), new PdfPrecise(matrix.B), new PdfPrecise(matrix.C), new PdfPrecise(matrix.D), new PdfPrecise(matrix.E), new PdfPrecise(matrix.F));
        if (isGroup) dictionary["Group"] = TransparencyGroup();
        // Some readers refuse a form without this, even if it is empty.
        var resources = new PdfDictionary();
        Add("ExtGState", _settings);
        Add("Pattern", _patterns);
        Add("XObject", _forms);
        Add("Font", _fontReferences);
        dictionary["Resources"] = resources;
        return pictures.Add(dictionary, _content.Written);

        void Add(string kind, SortedDictionary<string, PdfReference> references)
        {
            if (references.Count == 0) return;
            var names = new PdfDictionary();
            foreach (var (name, reference) in references) names[name] = reference;
            resources[kind] = names;
        }
    }

    public static PdfDictionary TransparencyGroup() => new() { ["Type"] = new PdfName("Group"), ["S"] = new PdfName("Transparency"), ["CS"] = new PdfName("DeviceRGB") };

    private void DrawStroke(DrawingStep.Stroke stroke)
    {
        if (stroke.Matrix.KeepsShapes)
        {
            // A pen that stays round can be made wider instead, which needs no change of all units.
            SetPen(stroke.Pen, stroke.Matrix.Scale);
            WritePath(stroke.Path.Transform(stroke.Matrix));
            Operator("S");
            return;
        }
        Save();
        var m = stroke.Matrix;
        Operator("cm", new PdfPrecise(m.A), new PdfPrecise(m.B), new PdfPrecise(m.C), new PdfPrecise(m.D), new PdfReal(m.E), new PdfReal(m.F));
        SetPen(stroke.Pen, 1);
        WritePath(stroke.Path);
        Operator("S");
        Restore();
    }

    private void DrawClipped(DrawingStep.Clip clip)
    {
        if (_saved.Count >= MaxSaved)
        {
            // A form starts counting again.
            var form = new PictureForm(pictures, fonts, area);
            form.DrawClipped(clip);
            DrawForm(form, isGroup: false);
            return;
        }
        Save();
        WritePath(clip.Path);
        Operator(clip.EvenOdd ? "W*" : "W");
        Operator("n");
        Draw(clip.Content);
        Restore();
    }

    private void DrawMasked(DrawingStep.Mask mask)
    {
        var shape = new PictureForm(pictures, fonts, area);
        shape.Draw(mask.Shape);
        var content = new PictureForm(pictures, fonts, area);
        content.Draw(mask.Content);
        Save();
        UseMask("Alpha", shape);
        DrawForm(content, isGroup: true);
        Restore();
    }

    private void DrawImage(DrawingStep.Image image)
    {
        var (reference, hasTransparency, hasMask, matrix) = pictures.FindInside(image.Picture, fonts);
        HasTransparency |= hasTransparency;
        HasMask |= hasMask;
        // Images have their origin at the bottom left, and y grows upwards in them.
        var m = ((image.Picture as RasterImage)?.Placement ?? (hasMask ? matrix : Matrix.Identity)).Then(new(1, 0, 0, -1, 0, 1)).Then(image.Matrix);
        Save();
        SetOpacity(image.Opacity, null);
        Operator("cm", new PdfPrecise(m.A), new PdfPrecise(m.B), new PdfPrecise(m.C), new PdfPrecise(m.D), new PdfReal(m.E), new PdfReal(m.F));
        Operator("Do", new PdfName(NameOf(reference)));
        Restore();
    }

    private void DrawText(DrawingStep.Text text)
    {
        var letters = PictureText.LayOut(text, fonts);
        var box = new Lazy<Area?>(() => PictureText.BoundsOf(letters, Matrix.Identity));
        var (span, fill, stroke) = ((TextSpan?)null, (Paint?)null, (Paint?)null);
        Save();
        var m = text.Matrix;
        Operator("cm", new PdfPrecise(m.A), new PdfPrecise(m.B), new PdfPrecise(m.C), new PdfPrecise(m.D), new PdfReal(m.E), new PdfReal(m.F));
        foreach (var run in letters)
        {
            // Each letter can be a run, and a gradient can have thousands of colours.
            if (!ReferenceEquals(span, run.Span)) (span, fill, stroke) = (run.Span, Place(run.Span.Fill), Place(run.Span.Stroke));
            if (run.Span.Pen is { } pen && stroke is not null) SetPen(pen, 1);
            switch (fill, stroke)
            {
                case (not null, null): DrawWith(fill, isStroke: false, () => WriteLetters(run, mode: 0)); break;
                case (null, not null): DrawWith(stroke, isStroke: true, () => WriteLetters(run, mode: 1)); break;
                case (not null, not null) when run.Span.StrokesFirst:
                    // Drawn twice, but there only once for people who copy the text.
                    Operator("BDC", new PdfName("Span"), new PdfDictionary { ["ActualText"] = PdfString.FromText("") });
                    DrawWith(stroke, isStroke: true, () => WriteLetters(run, mode: 1));
                    Operator("EMC");
                    DrawWith(fill, isStroke: false, () => WriteLetters(run, mode: 0));
                    break;
                case (not null, not null): DrawWith(fill, isStroke: false, () => DrawWith(stroke, isStroke: true, () => WriteLetters(run, mode: 2))); break;
            }
        }
        Restore();

        Paint? Place(Paint? paint) => paint is Paint.Gradient gradient ? gradient.PlaceOn(box.Value, text.Matrix) : paint;
    }

    /// <summary>Writes letters in the current colours.</summary>
    /// <param name="text">The letters.</param>
    /// <param name="mode">0 for areas, 1 for outlines, 2 for both.</param>
    private void WriteLetters(PlacedText text, int mode)
    {
        var (name, font) = pictures.FindFont(text.Run.Font);
        font.Use(text.Run);
        _fontReferences[name] = font.Reference;
        Operator("BT");
        Set("Tr", new PdfInteger(mode));
        Operator("Tf", new PdfName(name), new PdfReal(text.Span.Size));
        // In fonts, y grows upwards.
        var m = new Matrix(text.ScaleX, 0, 0, -1, 0, 0).Then(PictureText.PlaceOf(text.X, text.Y, text.Rotation));
        Operator("Tm", new PdfPrecise(m.A), new PdfPrecise(m.B), new PdfPrecise(m.C), new PdfPrecise(m.D), new PdfReal(m.E), new PdfReal(m.F));
        GlyphWriter.Write(_content, font, text.Run, text.Span.Size);
        Operator("ET");
    }

    private void DrawGroup(DrawingStep.Group group)
    {
        var form = new PictureForm(pictures, fonts, area);
        form.Draw(group.Content);
        SetOpacity(group.Opacity, group.Opacity);
        DrawForm(form, isGroup: true);
    }

    private void DrawForm(PictureForm form, bool isGroup)
    {
        HasTransparency |= form.HasTransparency || isGroup;
        HasMask |= form.HasMask;
        Operator("Do", new PdfName(NameOf(form.Finish(Matrix.Identity, isGroup))));
    }

    private string NameOf(PdfReference form)
    {
        if (_nameOfForm.TryGetValue(form.Number, out var name)) return name;
        _nameOfForm[form.Number] = name = $"X{_forms.Count + 1}";
        _forms[name] = form;
        return name;
    }

    /// <summary>From now on, only what is under the mask is visible.</summary>
    /// <param name="kind">Alpha if the opacity of the mask counts, or Luminosity if its brightness does.</param>
    /// <param name="mask">The mask.</param>
    /// <returns>The name of this setting, to use it again.</returns>
    private string UseMask(string kind, PictureForm mask)
    {
        HasTransparency = HasMask = true;
        var name = $"M{_settings.Count + 1}";
        _settings[name] = pictures.Add(new PdfDictionary
        {
            ["Type"] = new PdfName("ExtGState"),
            ["SMask"] = new PdfDictionary { ["Type"] = new PdfName("Mask"), ["S"] = new PdfName(kind), ["G"] = mask.Finish(Matrix.Identity, isGroup: true) },
        });
        Operator("gs", new PdfName(name));
        return name;
    }

    /// <summary>Sets the colour or gradient and draws, unless nothing would be visible.</summary>
    private void DrawWith(Paint paint, bool isStroke, Action draw)
    {
        // Lines and areas have their own operators.
        var (rgb, space, pattern) = isStroke ? ("RG", "CS", "SCN") : ("rg", "cs", "scn");
        switch (paint)
        {
            case Paint.Solid { Opacity: > 0 } solid:
                Set(rgb, new PdfReal(solid.Color.R / 255.0), new PdfReal(solid.Color.G / 255.0), new PdfReal(solid.Color.B / 255.0));
                SetOpacity(isStroke ? null : solid.Opacity, isStroke ? solid.Opacity : null);
                draw();
                break;
            case Paint.Gradient gradient:
                var (common, opacity) = (OpacityOf(gradient.Stops), gradient.Opacity);
                if (opacity * (common ?? 1) == 0) break;
                // The opacity is a setting of its own, so the same gradient with another one is the same pattern.
                gradient = gradient with { Opacity = 1 };
                if (common is null)
                {
                    // A gradient of colours cannot be transparent itself. A second one in grey is the mask for it.
                    Save();
                    if (_maskOf.TryGetValue(gradient, out var known)) Operator("gs", new PdfName(known));
                    else
                    {
                        var mask = new PictureForm(pictures, fonts, area);
                        mask.Fill(Shadings.Opacities(gradient, pictures), gradient.Matrix);
                        _maskOf[gradient] = UseMask("Luminosity", mask);
                    }
                }
                // Both are the same setting: the last one counts.
                if (_current.GetValueOrDefault(rgb) != PatternName(gradient))
                {
                    Operator(space, new PdfName("Pattern"));
                    Operator(pattern, new PdfName(PatternName(gradient)));
                    _current[rgb] = PatternName(gradient);
                }
                opacity *= common ?? 1;
                SetOpacity(isStroke ? null : opacity, isStroke ? opacity : null);
                draw();
                if (common is null) Restore();
                break;
        }
    }

    private double? OpacityOf(IReadOnlyList<GradientStop> stops)
    {
        if (!_opacityOfStops.TryGetValue(stops, out var opacity)) _opacityOfStops[stops] = opacity = stops.All(s => s.Opacity == stops[0].Opacity) ? stops[0].Opacity : null;
        return opacity;
    }

    private string PatternName(Paint.Gradient gradient)
    {
        if (!_patternOf.TryGetValue(gradient, out var name))
        {
            _patternOf[gradient] = name = $"P{_patterns.Count + 1}";
            var m = gradient.Matrix;
            _patterns[name] = pictures.Add(new PdfDictionary
            {
                ["Type"] = new PdfName("Pattern"),
                ["PatternType"] = new PdfInteger(2),
                ["Shading"] = pictures.Add(Shadings.Colors(gradient, pictures)),
                ["Matrix"] = new PdfArray(new PdfPrecise(m.A), new PdfPrecise(m.B), new PdfPrecise(m.C), new PdfPrecise(m.D), new PdfPrecise(m.E), new PdfPrecise(m.F)),
            });
        }
        return name;
    }

    /// <summary>Fills the whole form with a gradient.</summary>
    private void Fill(PdfDictionary shading, Matrix matrix)
    {
        _patterns["P1"] = pictures.Add(new PdfDictionary
        {
            ["Type"] = new PdfName("Pattern"),
            ["PatternType"] = new PdfInteger(2),
            ["Shading"] = pictures.Add(shading),
            ["Matrix"] = new PdfArray(new PdfPrecise(matrix.A), new PdfPrecise(matrix.B), new PdfPrecise(matrix.C), new PdfPrecise(matrix.D), new PdfPrecise(matrix.E), new PdfPrecise(matrix.F)),
        });
        Operator("cs", new PdfName("Pattern"));
        Operator("scn", new PdfName("P1"));
        WritePath(VectorPath.Rectangle(area.Left, area.Top, area.Width, area.Height));
        Operator("f");
    }

    /// <summary>Changes the opacity of areas, lines or both.</summary>
    private void SetOpacity(double? fill, double? stroke)
    {
        // More digits make no difference that anyone can see, and every opacity becomes an object in the file.
        const int digits = 3;
        if (fill is { } ofAreas) SetOne("ca", Math.Round(ofAreas, digits));
        if (stroke is { } ofLines) SetOne("CA", Math.Round(ofLines, digits));

        void SetOne(string kind, double opacity)
        {
            var known = _current.GetValueOrDefault(kind);
            if (known is null && opacity == 1) return;
            if (!_nameOfOpacity.TryGetValue((kind, opacity), out var name))
            {
                _nameOfOpacity[(kind, opacity)] = name = $"G{_nameOfOpacity.Count + 1}";
                _settings[name] = pictures.FindOpacity(kind, opacity);
            }
            if (known == name) return;
            if (opacity < 1) HasTransparency = true;
            _current[kind] = name;
            Operator("gs", new PdfName(name));
        }
    }

    private void SetPen(Pen pen, double scale)
    {
        if (_pen is var (known, knownScale) && ReferenceEquals(known, pen) && knownScale == scale) return;
        _pen = (pen, scale);
        Set("w", new PdfReal(pen.Width * scale));
        Set("J", new PdfInteger((int)pen.Cap));
        Set("j", new PdfInteger((int)pen.Join));
        Set("M", new PdfReal(pen.MiterLimit));
        Set("d", new PdfArray(pen.Dashes.Select(d => new PdfReal(d * scale))), new PdfReal(pen.Dashes.Count == 0 ? 0 : pen.DashOffset * scale));
    }

    private void WritePath(VectorPath path)
    {
        var next = 0;
        foreach (var verb in path.Verbs)
        {
            for (var points = verb switch { PathVerb.Close => 0, PathVerb.Curve => 3, _ => 1 }; points > 0; points--, next++)
            {
                _content.WriteReal(path.Points[next].X);
                _content.WriteReal(path.Points[next].Y);
            }
            _content.WriteOperator(verb switch { PathVerb.Move => "m"u8, PathVerb.Line => "l"u8, PathVerb.Curve => "c"u8, _ => "h"u8 });
        }
    }

    private void Save()
    {
        Operator("q");
        _saved.Push((new(_current, StringComparer.Ordinal), _pen));
    }

    private void Restore()
    {
        Operator("Q");
        (_current, _pen) = _saved.Pop();
    }

    /// <summary>Writes an operator that changes a setting, unless it already has this value.</summary>
    private void Set(string name, params ReadOnlySpan<PdfObject> operands)
    {
        _operands.Clear();
        foreach (var operand in operands) operand.WriteTo(_operands);
        var value = System.Text.Encoding.ASCII.GetString(_operands.Written.Span);
        if (_current.TryGetValue(name, out var known) && known == value) return;
        _current[name] = value;
        Operator(name, operands);
    }

    private void Operator(string name, params ReadOnlySpan<PdfObject> operands)
    {
        foreach (var operand in operands) operand.WriteTo(_content);
        _content.WriteToken(name);
        _content.WriteAscii("\n");
    }
}
