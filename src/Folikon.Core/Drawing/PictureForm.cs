using Folikon.Core.Documents;
using Folikon.Core.Objects;

namespace Folikon.Core.Drawing;

/// <summary>Writes drawing steps as a form, which is a piece of content with everything that it needs.</summary>
internal sealed class PictureForm(EmbeddedPictures pictures, Area area)
{
    /// <summary>PDF/A allows 28 settings to be saved at the same time. The page around the picture also needs some.</summary>
    private const int MaxSaved = 20;

    private readonly PdfOutput _content = new();
    private readonly SortedDictionary<string, PdfReference> _settings = new(StringComparer.Ordinal), _forms = new(StringComparer.Ordinal);

    // The operands that each operator was last given, so that long charts do not repeat them for every line.
    private readonly Stack<Dictionary<string, string>> _saved = [];
    private Dictionary<string, string> _current = new(StringComparer.Ordinal);

    public bool HasTransparency { get; private set; }

    public void Draw(IReadOnlyList<DrawingStep> steps)
    {
        foreach (var step in steps)
        {
            switch (step)
            {
                case DrawingStep.Fill fill:
                    if (!SetPaint(fill.Paint, isStroke: false)) break;
                    WritePath(fill.Path);
                    Operator(fill.EvenOdd ? "f*" : "f");
                    break;
                case DrawingStep.Stroke stroke: DrawStroke(stroke); break;
                case DrawingStep.Clip clip: DrawClipped(clip); break;
                case DrawingStep.Group group: DrawGroup(group); break;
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
        Add("XObject", _forms);
        dictionary["Resources"] = resources;
        var content = new MemoryStream();
        _content.FlushTo(content);
        return pictures.Add(dictionary, content.ToArray());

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
        if (!SetPaint(stroke.Paint, isStroke: true)) return;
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
            var form = new PictureForm(pictures, area);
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

    private void DrawGroup(DrawingStep.Group group)
    {
        var form = new PictureForm(pictures, area);
        form.Draw(group.Content);
        SetOpacity(group.Opacity, group.Opacity);
        DrawForm(form, isGroup: true);
    }

    private void DrawForm(PictureForm form, bool isGroup)
    {
        HasTransparency |= form.HasTransparency;
        var name = $"X{_forms.Count + 1}";
        _forms[name] = form.Finish(Matrix.Identity, isGroup);
        Operator("Do", new PdfName(name));
    }

    /// <summary>Returns false if there is nothing to see.</summary>
    private bool SetPaint(Paint paint, bool isStroke)
    {
        switch (paint)
        {
            case Paint.Solid solid:
                if (solid.Opacity <= 0) return false;
                Set(isStroke ? "RG" : "rg", new PdfReal(solid.Color.R / 255.0), new PdfReal(solid.Color.G / 255.0), new PdfReal(solid.Color.B / 255.0));
                SetOpacity(isStroke ? null : solid.Opacity, isStroke ? solid.Opacity : null);
                return true;
            default: return false;
        }
    }

    /// <summary>Changes the opacity of areas, lines or both.</summary>
    private void SetOpacity(double? fill, double? stroke)
    {
        var known = _current.TryGetValue("gs", out var name) ? _opacityOf[name] : (Fill: 1.0, Stroke: 1.0);
        var next = (Fill: fill ?? known.Fill, Stroke: stroke ?? known.Stroke);
        if (next == known) return;
        name = _opacityOf.FirstOrDefault(o => o.Value == next).Key;
        if (name is null)
        {
            name = $"G{_opacityOf.Count + 1}";
            _opacityOf[name] = next;
            _settings[name] = pictures.OpacityOf(next.Fill, next.Stroke);
        }
        if (next.Fill < 1 || next.Stroke < 1) HasTransparency = true;
        _current["gs"] = name;
        Operator("gs", new PdfName(name));
    }

    private readonly Dictionary<string, (double Fill, double Stroke)> _opacityOf = new(StringComparer.Ordinal);

    private void SetPen(Pen pen, double scale)
    {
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
            switch (verb)
            {
                case PathVerb.Move: Operator("m", Points(1)); break;
                case PathVerb.Line: Operator("l", Points(1)); break;
                case PathVerb.Curve: Operator("c", Points(3)); break;
                default: Operator("h"); break;
            }
        }

        PdfObject[] Points(int count)
        {
            var numbers = new PdfObject[2 * count];
            for (var i = 0; i < count; i++, next++) (numbers[2 * i], numbers[2 * i + 1]) = (new PdfReal(path.Points[next].X), new PdfReal(path.Points[next].Y));
            return numbers;
        }
    }

    private void Save()
    {
        Operator("q");
        _saved.Push(new(_current, StringComparer.Ordinal));
    }

    private void Restore()
    {
        Operator("Q");
        _current = _saved.Pop();
    }

    /// <summary>Writes an operator that changes a setting, unless it already has this value.</summary>
    private void Set(string name, params ReadOnlySpan<PdfObject> operands)
    {
        var text = new PdfOutput();
        foreach (var operand in operands) operand.WriteTo(text);
        var bytes = new MemoryStream();
        text.FlushTo(bytes);
        var value = System.Text.Encoding.ASCII.GetString(bytes.GetBuffer().AsSpan(0, (int)bytes.Length));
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
