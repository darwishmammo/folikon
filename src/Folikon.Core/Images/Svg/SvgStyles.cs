namespace Folikon.Core.Images.Svg;

/// <summary>Applies style sheets, as far as programs for drawings use them: types, classes, IDs, and elements inside others.</summary>
internal sealed class SvgStyles
{
    /// <summary>Usual files need a few thousand comparisons. Without a limit, a small file could need hours.</summary>
    private const int MaxComparisons = 50_000_000;

    /// <summary>One part of a selector, such as "rect.wide#first".</summary>
    /// <param name="IsParent">True if it has to be the parent of the part before it, and not just anything around it.</param>
    private sealed record Compound(string? Type, string? Id, IReadOnlyList<string> Classes, bool IsParent)
    {
        public bool Matches(SvgElement element) => (Type is null || element.Name == Type) && (Id is null || element.Attribute("id") == Id) && (Classes.Count == 0 || HasClasses(element));

        private bool HasClasses(SvgElement element)
        {
            if (element.Attribute("class") is not { } all) return false;
            foreach (var name in Classes)
            {
                var found = false;
                foreach (var range in all.AsSpan().SplitAny(" \t\r\n\f"))
                    if (all.AsSpan(range).SequenceEqual(name)) { found = true; break; }
                if (!found) return false;
            }
            return true;
        }
    }

    /// <summary>A selector with its declarations.</summary>
    /// <param name="Selector">The element itself first, then those around it.</param>
    /// <param name="Weight">How specific the selector is. The more specific rule wins.</param>
    private sealed record Rule(IReadOnlyList<Compound> Selector, (int Ids, int Classes, int Types) Weight, int Order, List<Declaration> Declarations);

    private readonly record struct Declaration(string Name, string Value, bool IsImportant);

    // By the most selective part, so that not every rule has to be compared with every element.
    private readonly Dictionary<string, List<Rule>> _byId = new(StringComparer.Ordinal), _byClass = new(StringComparer.Ordinal), _byType = new(StringComparer.Ordinal);
    private readonly List<Rule> _others = [];
    private readonly Action<string> _skipped;
    private int _count, _comparisons;

    /// <param name="sheets">The style sheets in the order of the file.</param>
    /// <param name="skipped">Called for each selector that is not understood.</param>
    public SvgStyles(IEnumerable<string> sheets, Action<string> skipped)
    {
        _skipped = skipped;
        foreach (var sheet in sheets) ReadSheet(sheet);
    }

    /// <summary>All properties of an element that come from its attributes, the style sheets and its own style, by their rank.</summary>
    public Dictionary<string, string> PropertiesOf(SvgElement element)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in element.Attributes)
            if (name is not ("style" or "class" or "id") && Resolve(value) is { } resolved) result[name] = resolved;

        var rules = new List<Rule>();
        if (_count > 0)
        {
            if (element.Attribute("id") is { } id && _byId.TryGetValue(id, out var list)) Match(list);
            if (_byClass.Count > 0 && element.Attribute("class") is { } classes)
                foreach (var name in classes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal))
                    if (_byClass.TryGetValue(name, out list)) Match(list);
            if (_byType.TryGetValue(element.Name, out list)) Match(list);
            Match(_others);
            rules.Sort((a, b) => a.Weight != b.Weight ? a.Weight.CompareTo(b.Weight) : a.Order.CompareTo(b.Order));
        }
        var own = element.Attribute("style") is { } style ? ReadDeclarations(style) : [];
        foreach (var isImportant in new[] { false, true })
        {
            foreach (var rule in rules) Apply(rule.Declarations);
            Apply(own);

            void Apply(List<Declaration> declarations)
            {
                foreach (var d in declarations)
                {
                    if (d.IsImportant != isImportant) continue;
                    if (d.Name == "font") ApplyFont(d.Value, result);
                    else if (Resolve(d.Value) is { } value && IsUnderstood(d.Name, value)) result[d.Name] = value;
                }
            }
        }
        return result;

        void Match(List<Rule> candidates)
        {
            foreach (var rule in candidates)
                if (Matches(rule.Selector, element)) rules.Add(rule);
        }
    }

    /// <summary>
    /// Replaces "light-dark(a, b)" by a, because paper is light, and "var(--name, a)" by a, because nothing sets the variable.
    /// Returns null if nothing is left.
    /// </summary>
    private static string? Resolve(string value)
    {
        const int deepest = 10;
        for (var i = 0; i < deepest; i++)
        {
            var isVariable = value.StartsWith("var(", StringComparison.OrdinalIgnoreCase);
            if (!isVariable && !value.StartsWith("light-dark(", StringComparison.OrdinalIgnoreCase)) return value;
            var start = value.IndexOf('(', StringComparison.Ordinal) + 1;
            var (depth, comma, end) = (1, -1, start);
            for (; end < value.Length && depth > 0; end++)
            {
                if (value[end] == '(') depth++;
                else if (value[end] == ')') depth--;
                else if (value[end] == ',' && depth == 1 && comma < 0) comma = end;
            }
            if (depth > 0 || comma < 0) return null;
            value = (isVariable ? value[(comma + 1)..(end - 1)] : value[start..comma]).Trim();
        }
        return null;
    }

    /// <summary>False for colours from newer standards. As in browsers, another rule or attribute then counts.</summary>
    private static bool IsUnderstood(string name, string value) => name switch
    {
        "fill" or "stroke" => value == "inherit" || SvgPaint.Read(value) is not null,
        "color" or "stop-color" => value is "inherit" or "currentColor" or "currentcolor" || SvgValues.Color(value) is not null,
        _ => true,
    };

    /// <summary>Divides "italic bold 12px/1.5 Arial, sans-serif" into its parts. What it does not mention becomes normal.</summary>
    private static void ApplyFont(string value, Dictionary<string, string> result)
    {
        var words = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        // The size is the first word that is a length, and the family is everything after it.
        var size = Array.FindIndex(words, w => SvgValues.Length(w.Split('/')[0]) is { } && !IsWeight(w));
        if (size < 0 || size == words.Length - 1) return;
        result["font-size"] = words[size].Split('/')[0];
        result["font-family"] = string.Join(' ', words[(size + 1)..]);
        result["font-weight"] = words[..size].FirstOrDefault(w => w is "bold" or "bolder" or "lighter" || IsWeight(w)) ?? "normal";
        result["font-style"] = words[..size].FirstOrDefault(w => w is "italic" or "oblique") ?? "normal";

        static bool IsWeight(string word) => SvgValues.Number(word) is >= 1 and <= 1000;
    }

    /// <summary>
    /// Goes from the element outwards. Parts that are connected by ">" have to match together. The first place where they
    /// do is the best one, because it leaves the most elements for the parts that follow.
    /// </summary>
    private bool Matches(IReadOnlyList<Compound> selector, SvgElement element)
    {
        if (MatchConnected(selector, 0, element) is not { } outermost) return false;
        for (var index = EndOfConnected(selector, 0); index < selector.Count; index = EndOfConnected(selector, index))
        {
            SvgElement? found = null;
            for (var around = outermost.Parent; around is not null && found is null; around = around.Parent) found = MatchConnected(selector, index, around);
            if (found is null) return false;
            outermost = found;
        }
        return true;
    }

    private static int EndOfConnected(IReadOnlyList<Compound> selector, int index)
    {
        do index++;
        while (index < selector.Count && selector[index].IsParent);
        return index;
    }

    /// <summary>Compares connected parts with an element and its parents. Returns the outermost of them, or null.</summary>
    private SvgElement? MatchConnected(IReadOnlyList<Compound> selector, int index, SvgElement element)
    {
        for (var end = EndOfConnected(selector, index); ;)
        {
            if (++_comparisons > MaxComparisons) throw new ImageException("The style sheets of the SVG file are too complex. Save the picture without unused styles, or as PNG.");
            if (!selector[index].Matches(element)) return null;
            if (++index == end) return element;
            if (element.Parent is not { } parent) return null;
            element = parent;
        }
    }

    private void ReadSheet(string sheet)
    {
        sheet = RemoveComments(sheet);
        for (var position = 0; position < sheet.Length;)
        {
            var end = sheet.AsSpan(position).IndexOfAny('{', ';');
            if (end < 0) return;
            var head = sheet.AsSpan(position, end).Trim();
            position += end + 1;
            if (head.StartsWith("@"))
            {
                // Rules for printing, animations and fonts from elsewhere. They can contain other rules.
                if (sheet[position - 1] == '{') position = EndOfBlock(sheet, position);
                continue;
            }
            // A mistake outside of a rule reaches up to the next rule.
            if (sheet[position - 1] == ';') continue;
            var close = EndOfBlock(sheet, position);
            var declarations = ReadDeclarations(sheet[position..Math.Max(position, close - 1)]);
            position = close;
            if (declarations.Count == 0) continue;
            foreach (var selector in head.ToString().Split(','))
            {
                if (ReadSelector(selector.Trim()) is not { } parts) _skipped(selector.Trim());
                else Add(new(parts, (parts.Count(p => p.Id is not null), parts.Sum(p => p.Classes.Count), parts.Count(p => p.Type is not null)), _count++, declarations));
            }
        }
    }

    private void Add(Rule rule)
    {
        var own = rule.Selector[0];
        var (index, key) = own.Id is not null ? (_byId, own.Id) : own.Classes.Count > 0 ? (_byClass, own.Classes[0]) : own.Type is not null ? (_byType, own.Type) : (null, "");
        if (index is null) _others.Add(rule);
        else if (index.TryGetValue(key, out var list)) list.Add(rule);
        else index[key] = [rule];
    }

    /// <summary>The place after the bracket that closes a block. If it is missing, the block goes up to the end.</summary>
    private static int EndOfBlock(string sheet, int position)
    {
        for (var depth = 1; position < sheet.Length; position++)
        {
            if (sheet[position] == '{') depth++;
            else if (sheet[position] == '}' && --depth == 0) return position + 1;
        }
        return position + 1;
    }

    private static string RemoveComments(string sheet)
    {
        // Old files hide the sheet from old browsers.
        if (sheet.Contains("<!--", StringComparison.Ordinal)) sheet = sheet.Replace("<!--", "", StringComparison.Ordinal).Replace("-->", "", StringComparison.Ordinal);
        if (!sheet.Contains("/*", StringComparison.Ordinal)) return sheet;
        var result = new System.Text.StringBuilder(sheet.Length);
        for (var position = 0; position < sheet.Length;)
        {
            var start = sheet.IndexOf("/*", position, StringComparison.Ordinal);
            result.Append(sheet, position, (start < 0 ? sheet.Length : start) - position);
            if (start < 0) break;
            var end = sheet.IndexOf("*/", start + 2, StringComparison.Ordinal);
            result.Append(' ');
            position = end < 0 ? sheet.Length : end + 2;
        }
        return result.ToString();
    }

    private static List<Declaration> ReadDeclarations(string text)
    {
        if (text.Contains("/*", StringComparison.Ordinal)) text = RemoveComments(text);
        var result = new List<Declaration>();
        for (var position = 0; position < text.Length;)
        {
            var end = EndOfDeclaration(text, position);
            var declaration = text.AsSpan(position, end - position);
            position = end + 1;
            var colon = declaration.IndexOf(':');
            if (colon <= 0) continue;
            var name = declaration[..colon].Trim().ToString().ToLowerInvariant();
            var value = declaration[(colon + 1)..].Trim();
            var mark = value.LastIndexOf('!');
            var isImportant = mark >= 0 && value[(mark + 1)..].Trim().Equals("important", StringComparison.OrdinalIgnoreCase);
            if (isImportant) value = value[..mark].TrimEnd();
            if (value.Length > 0) result.Add(new(name, value.ToString(), isImportant));
        }
        return result;
    }

    /// <summary>The next semicolon that is not inside quotes or brackets, such as in an address with data.</summary>
    private static int EndOfDeclaration(string text, int position)
    {
        var (quote, depth) = ('\0', 0);
        for (; position < text.Length; position++)
        {
            var c = text[position];
            if (quote != '\0') quote = c == quote ? '\0' : quote;
            else if (c is '"' or '\'') quote = c;
            else if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (c == ';' && depth <= 0) break;
        }
        return position;
    }

    /// <summary>The parts from the inside out, or null if something in it is not understood.</summary>
    private static List<Compound>? ReadSelector(string selector)
    {
        // From the outside in. The bracket in "a > b" is known when b is read, but belongs to a.
        var parts = new List<Compound>();
        for (var position = 0; position < selector.Length;)
        {
            var (type, id, classes, start) = ((string?)null, (string?)null, new List<string>(), position);
            if (selector[position] == '*') position++;
            else if (ReadName(selector, ref position) is { Length: > 0 } name) type = name;
            while (position < selector.Length && selector[position] is '.' or '#')
            {
                var isClass = selector[position++] == '.';
                var value = ReadName(selector, ref position);
                if (value.Length == 0) return null;
                if (isClass) classes.Add(value);
                else id = value;
            }
            if (position == start) return null;
            parts.Add(new(type, id, classes, IsParent: false));

            var hasSpace = position < selector.Length && char.IsWhiteSpace(selector[position]);
            while (position < selector.Length && char.IsWhiteSpace(selector[position])) position++;
            if (position == selector.Length) break;
            if (selector[position] == '>')
            {
                parts[^1] = parts[^1] with { IsParent = true };
                position++;
            }
            else if (!hasSpace) return null;
            while (position < selector.Length && char.IsWhiteSpace(selector[position])) position++;
            if (position == selector.Length) return null;
        }
        parts.Reverse();
        return parts.Count == 0 ? null : parts;
    }

    private static string ReadName(string text, ref int position)
    {
        var start = position;
        while (position < text.Length && (char.IsLetterOrDigit(text[position]) || text[position] is '-' or '_' || text[position] > '\u007F')) position++;
        return text[start..position];
    }
}
