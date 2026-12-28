using System.Runtime.InteropServices;

namespace Folikon.Core.Drawing;

/// <summary>A rectangle with the corners (Left, Top) and (Right, Bottom).</summary>
internal readonly record struct Area(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;
    public double Height => Bottom - Top;

    public Area Union(Area other) => new(Math.Min(Left, other.Left), Math.Min(Top, other.Top), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));
}

internal enum PathVerb : byte { Move, Line, Curve, Close }

/// <summary>Lines and Bézier curves. It is filled by one owner and does not change after that.</summary>
internal sealed class VectorPath
{
    /// <summary>Readers calculate with about seven digits. Above this number, places that are a tenth of a pixel apart become the same.</summary>
    public const double Far = 1e5;

    /// <summary>The largest coordinate in a PDF, and the largest that is read from another file. The latter has enough for times in milliseconds.</summary>
    public const double Farthest = 1e9, FarthestInFile = 1e15;

    private readonly List<PathVerb> _verbs = [];
    private readonly List<Point> _points = [];
    private Point _start;

    public IReadOnlyList<PathVerb> Verbs => _verbs;

    /// <summary>One point for each move and line, and three for each curve.</summary>
    public IReadOnlyList<Point> Points => _points;

    public bool IsEmpty => _verbs.Count == 0;

    /// <summary>Where the next line would start.</summary>
    public Point Current { get; private set; }

    public void MoveTo(Point p)
    {
        // Several moves in a row leave nothing behind.
        if (_verbs.Count > 0 && _verbs[^1] == PathVerb.Move)
        {
            _verbs.RemoveAt(_verbs.Count - 1);
            _points.RemoveAt(_points.Count - 1);
        }
        Add(PathVerb.Move, p);
        _start = p;
    }

    public void LineTo(Point p)
    {
        StartAgain();
        Add(PathVerb.Line, p);
    }

    public void CurveTo(Point control1, Point control2, Point end)
    {
        StartAgain();
        // Not every reader knows the direction of a curve whose control points are at its ends.
        if ((control1 == Current || control1 == end) && (control2 == Current || control2 == end))
        {
            Add(PathVerb.Line, end);
            return;
        }
        _points.Add(control1);
        _points.Add(control2);
        Add(PathVerb.Curve, end);
    }

    /// <summary>A curve with one control point.</summary>
    public void QuadraticTo(Point control, Point end)
    {
        var start = Current;
        CurveTo(new(start.X + 2 * (control.X - start.X) / 3, start.Y + 2 * (control.Y - start.Y) / 3), new(end.X + 2 * (control.X - end.X) / 3, end.Y + 2 * (control.Y - end.Y) / 3), end);
    }

    public void Close()
    {
        if (_verbs.Count == 0 || _verbs[^1] == PathVerb.Close) return;
        _verbs.Add(PathVerb.Close);
        Current = _start;
    }

    /// <summary>Part of an ellipse up to a point, as SVG describes it.</summary>
    /// <param name="rx">The radius along the first axis.</param>
    /// <param name="ry">The radius along the second axis.</param>
    /// <param name="rotation">How far the first axis is turned, in degrees.</param>
    /// <param name="isLarge">True for the part with more than 180 degrees.</param>
    /// <param name="isClockwise">True for the part that goes clockwise.</param>
    /// <param name="end">Where it ends.</param>
    public void ArcTo(double rx, double ry, double rotation, bool isLarge, bool isClockwise, Point end)
    {
        var start = Current;
        if (start == end) return;
        (rx, ry) = (Math.Abs(rx), Math.Abs(ry));
        if (rx == 0 || ry == 0)
        {
            LineTo(end);
            return;
        }

        // The formulas of appendix B.2.4 of SVG 2. First the centre, in the direction of the axes.
        var (sin, cos) = Math.SinCos(rotation % 360 * Math.PI / 180);
        double dx = (start.X - end.X) / 2, dy = (start.Y - end.Y) / 2;
        double x = cos * dx + sin * dy, y = cos * dy - sin * dx;
        var size = x * x / (rx * rx) + y * y / (ry * ry);
        if (size > 1) (rx, ry) = (rx * Math.Sqrt(size), ry * Math.Sqrt(size));
        double rx2 = rx * rx, ry2 = ry * ry, d = rx2 * y * y + ry2 * x * x;
        var factor = Math.Sqrt(Math.Max(0, (rx2 * ry2 - d) / d)) * (isLarge == isClockwise ? -1 : 1);
        double cx = factor * rx * y / ry, cy = -factor * ry * x / rx;
        var toPlace = new Matrix(rx * cos, rx * sin, -ry * sin, ry * cos, cos * cx - sin * cy + (start.X + end.X) / 2, sin * cx + cos * cy + (start.Y + end.Y) / 2);

        double first = Math.Atan2((y - cy) / ry, (x - cx) / rx), last = Math.Atan2((-y - cy) / ry, (-x - cx) / rx), sweep = last - first;
        if (isClockwise && sweep < 0) sweep += 2 * Math.PI;
        if (!isClockwise && sweep > 0) sweep -= 2 * Math.PI;
        AddArc(toPlace, first, sweep);
        // The angles are rounded, but the next line must start exactly here.
        _points[^1] = Current = end;
    }

    /// <summary>An ellipse, starting on the right and going clockwise.</summary>
    public static VectorPath Ellipse(double x, double y, double rx, double ry)
    {
        var path = new VectorPath();
        path.MoveTo(new(x + rx, y));
        path.AddArc(new(rx, 0, 0, ry, x, y), 0, 2 * Math.PI);
        path.Close();
        return path;
    }

    /// <summary>A rectangle, whose corners can be round.</summary>
    public static VectorPath Rectangle(double x, double y, double width, double height, double rx = 0, double ry = 0)
    {
        var path = new VectorPath();
        if (rx <= 0 || ry <= 0)
        {
            path.MoveTo(new(x, y));
            path.LineTo(new(x + width, y));
            path.LineTo(new(x + width, y + height));
            path.LineTo(new(x, y + height));
            path.Close();
            return path;
        }
        path.MoveTo(new(x + rx, y));
        Corner(new(x + width - rx, y), x + width - rx, y + ry, -Math.PI / 2);
        Corner(new(x + width, y + height - ry), x + width - rx, y + height - ry, 0);
        Corner(new(x + rx, y + height), x + rx, y + height - ry, Math.PI / 2);
        Corner(new(x, y + ry), x + rx, y + ry, Math.PI);
        path.Close();
        return path;

        void Corner(Point start, double cx, double cy, double angle)
        {
            if (path.Current != start) path.LineTo(start);
            path.AddArc(new(rx, 0, 0, ry, cx, cy), angle, Math.PI / 2);
        }
    }

    public VectorPath Transform(Matrix matrix)
    {
        if (matrix == Matrix.Identity) return this;
        var result = new VectorPath { Current = matrix.Apply(Current), _start = matrix.Apply(_start) };
        result._verbs.AddRange(_verbs);
        result._points.EnsureCapacity(_points.Count);
        foreach (var p in _points) result._points.Add(matrix.Apply(p));
        return result;
    }

    /// <summary>The path with numbers that readers can handle, or null if some of them are none at all.</summary>
    public VectorPath? Limit()
    {
        var isFine = true;
        foreach (var p in _points)
        {
            if (double.IsNaN(p.X) || double.IsNaN(p.Y)) return null;
            isFine &= Math.Abs(p.X) <= Farthest && Math.Abs(p.Y) <= Farthest;
        }
        if (isFine) return this;
        var result = new VectorPath();
        result._verbs.AddRange(_verbs);
        foreach (var p in _points) result._points.Add(new(Math.Clamp(p.X, -Farthest, Farthest), Math.Clamp(p.Y, -Farthest, Farthest)));
        return result;
    }

    /// <summary>A number of at most this size, or 0 if it is none.</summary>
    public static double Limit(double value, double most) => double.IsNaN(value) ? 0 : Math.Clamp(value, -most, most);

    /// <summary>
    /// Writes a line that a matrix places in smaller numbers, if they are too large. Charts can have the seconds since 1970
    /// as coordinates, and readers would show them all at the same place.
    /// </summary>
    /// <returns>The line and its matrix, or null if some of its numbers are none.</returns>
    public (VectorPath Path, Matrix Matrix)? MoveCloser(Matrix matrix)
    {
        var most = 0.0;
        foreach (var p in _points) most = Math.Max(most, Math.Max(Math.Abs(p.X), Math.Abs(p.Y)));
        // The highest number that the matrix can make of it.
        if (most <= Far && most * (Math.Abs(matrix.A) + Math.Abs(matrix.B) + Math.Abs(matrix.C) + Math.Abs(matrix.D)) + Math.Abs(matrix.E) + Math.Abs(matrix.F) <= Farthest) return (this, matrix);
        if (_points.Count == 0) return null;

        // All points relative to the first one, and none of them outside of what a page can show.
        var start = new Point(Limit(_points[0].X, FarthestInFile), Limit(_points[0].Y, FarthestInFile));
        var (toStart, moved) = (Matrix.Translate(-start.X, -start.Y), Matrix.Translate(start.X, start.Y).Then(matrix));
        var close = Transform(toStart);
        var placed = close.Transform(moved);
        if (placed.Limit() is not { } limited) return null;
        return (ReferenceEquals(placed, limited) ? close : limited.Transform(moved.Inverse()), moved);
    }

    public void Append(VectorPath other)
    {
        _verbs.AddRange(other._verbs);
        _points.AddRange(other._points);
    }

    /// <summary>The smallest rectangle around it, or null if it is empty. Control points outside of a curve do not count.</summary>
    public Area? Bounds()
    {
        Area? area = null;
        var (next, current) = (0, default(Point));
        foreach (var verb in _verbs)
        {
            if (verb == PathVerb.Close) continue;
            if (verb == PathVerb.Curve)
            {
                var (a, b, c, d) = (current, _points[next], _points[next + 1], _points[next + 2]);
                foreach (var t in Extremes(a.X, b.X, c.X, d.X)) Include(At(a, b, c, d, t));
                foreach (var t in Extremes(a.Y, b.Y, c.Y, d.Y)) Include(At(a, b, c, d, t));
                next += 2;
            }
            current = _points[next++];
            Include(current);
        }
        return area;

        void Include(Point p)
        {
            var own = new Area(p.X, p.Y, p.X, p.Y);
            area = area?.Union(own) ?? own;
        }
    }

    /// <summary>
    /// Takes out the parts that begin and end at the same point without going anywhere. Drawings use them for round or
    /// square dots, but readers do not agree on how to show such lines.
    /// </summary>
    /// <param name="addDot">Receives the dots.</param>
    /// <returns>The lines that remain.</returns>
    public VectorPath SeparateDots(Action<Point> addDot) => Without((verbs, points) =>
    {
        if (verbs < 2 || points.ContainsAnyExcept(points[0])) return false;
        addDot(points[0]);
        return true;
    });

    /// <summary>The path without parts that have no area, because all of their points are on one straight line.</summary>
    public VectorPath WithoutLines() => Without((_, points) =>
    {
        var first = points[0];
        // The point that is farthest away gives the direction.
        var far = first;
        foreach (var p in points)
            if (Math.Abs(p.X - first.X) + Math.Abs(p.Y - first.Y) > Math.Abs(far.X - first.X) + Math.Abs(far.Y - first.Y)) far = p;
        double dx = far.X - first.X, dy = far.Y - first.Y, length = Math.Abs(dx) + Math.Abs(dy);
        foreach (var p in points)
            if (Math.Abs((p.X - first.X) * dy - (p.Y - first.Y) * dx) > 1e-9 * length * length) return false;
        return true;
    });

    private delegate bool PartFilter(int verbs, ReadOnlySpan<Point> points);

    /// <summary>Leaves out some of the parts that begin with a move.</summary>
    private VectorPath Without(PartFilter isLeftOut)
    {
        VectorPath? result = null;
        for (int verb = 0, point = 0; verb < _verbs.Count;)
        {
            var (firstVerb, firstPoint) = (verb, point);
            do point += _verbs[verb++] switch { PathVerb.Close => 0, PathVerb.Curve => 3, _ => 1 };
            while (verb < _verbs.Count && _verbs[verb] != PathVerb.Move);
            var points = CollectionsMarshal.AsSpan(_points)[firstPoint..point];
            if (isLeftOut(verb - firstVerb, points))
            {
                if (result is not null) continue;
                // Most paths stay as they are, so a copy is only made now.
                result = new();
                result._verbs.AddRange(_verbs.GetRange(0, firstVerb));
                result._points.AddRange(_points.GetRange(0, firstPoint));
            }
            else if (result is not null)
            {
                result._verbs.AddRange(_verbs.GetRange(firstVerb, verb - firstVerb));
                result._points.AddRange(points);
            }
        }
        return result ?? this;
    }

    /// <summary>The length of all lines and curves together.</summary>
    public double Length()
    {
        const int steps = 32;
        double length = 0;
        var (next, current, start) = (0, default(Point), default(Point));
        foreach (var verb in _verbs)
        {
            if (verb == PathVerb.Curve)
            {
                var (from, previous) = (current, current);
                for (var i = 1; i <= steps; i++)
                {
                    var p = At(from, _points[next], _points[next + 1], _points[next + 2], (double)i / steps);
                    length += Distance(previous, p);
                    previous = p;
                }
                next += 2;
            }
            var end = verb == PathVerb.Close ? start : _points[next++];
            if (verb == PathVerb.Move) start = end;
            else if (verb != PathVerb.Curve) length += Distance(current, end);
            current = end;
        }
        return length;

        static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }

    private void Add(PathVerb verb, Point end)
    {
        _verbs.Add(verb);
        _points.Add(end);
        Current = end;
    }

    /// <summary>After a closed part, drawing goes on where that part began.</summary>
    private void StartAgain()
    {
        if (_verbs.Count == 0 || _verbs[^1] == PathVerb.Close) MoveTo(Current);
    }

    /// <summary>Adds part of the unit circle, moved to its place by a matrix. Each curve covers at most a quarter.</summary>
    private void AddArc(Matrix toPlace, double start, double sweep)
    {
        var count = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 2) - 1e-9));
        var step = sweep / count;
        var handle = 4.0 / 3 * Math.Tan(step / 4);
        for (var i = 0; i < count; i++)
        {
            var ((sin1, cos1), (sin2, cos2)) = (Math.SinCos(start + i * step), Math.SinCos(start + (i + 1) * step));
            CurveTo(toPlace.Apply(new(cos1 - handle * sin1, sin1 + handle * cos1)), toPlace.Apply(new(cos2 + handle * sin2, sin2 - handle * cos2)), toPlace.Apply(new(cos2, sin2)));
        }
    }

    private static Point At(Point a, Point b, Point c, Point d, double t)
    {
        var s = 1 - t;
        double wa = s * s * s, wb = 3 * s * s * t, wc = 3 * s * t * t, wd = t * t * t;
        return new(wa * a.X + wb * b.X + wc * c.X + wd * d.X, wa * a.Y + wb * b.Y + wc * c.Y + wd * d.Y);
    }

    /// <summary>Where a coordinate of a curve turns around.</summary>
    private static IEnumerable<double> Extremes(double a, double b, double c, double d)
    {
        double qa = -a + 3 * b - 3 * c + d, qb = 2 * (a - 2 * b + c), qc = b - a;
        if (Math.Abs(qa) < 1e-12)
        {
            if (Math.Abs(qb) > 1e-12 && -qc / qb is > 0 and < 1 and var single) yield return single;
            yield break;
        }
        var root = qb * qb - 4 * qa * qc;
        if (root < 0) yield break;
        root = Math.Sqrt(root);
        if ((-qb + root) / (2 * qa) is > 0 and < 1 and var first) yield return first;
        if ((-qb - root) / (2 * qa) is > 0 and < 1 and var second) yield return second;
    }
}
