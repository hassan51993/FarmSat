using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace FarmSat.Pdf;

/// <summary>
/// Just enough bidirectional text for short report lines: splits a line into right-to-left (Arabic) and
/// left-to-right (Latin, digits) runs, puts them in visual order and shapes each run with HarfBuzz, which joins
/// the Arabic letters. Covers the text FarmSat writes (Arabic sentences with numbers, dates and Latin terms such
/// as NDVI); it is not a full Unicode Bidirectional Algorithm.
/// </summary>
public sealed class BidiText(SKTypeface regular, SKTypeface bold) : IDisposable
{
    private readonly SKShaper _regular = new(regular);
    private readonly SKShaper _bold = new(bold);
    private readonly SKTypeface _regularFace = regular;
    private readonly SKTypeface _boldFace = bold;

    public static bool IsArabic(char c) =>
        c is >= '\u0600' and <= '\u06FF' or >= '\u0750' and <= '\u077F' or >= '\uFB50' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFF';

    /// <summary>True when the first strong character is Arabic.</summary>
    public static bool StartsRtl(string text)
    {
        foreach (var c in text)
        {
            if (IsArabic(c)) return true;
            if (char.IsLetter(c)) return false;
        }
        return false;
    }

    private enum Dir { L, R, EN, N }

    /// <summary>Runs in visual order (left to right on the page). Each run is shaped in its own direction.</summary>
    public static List<(string Text, bool Rtl)> VisualRuns(string text, bool rtlParagraph)
    {
        if (text.Length == 0) return [];
        var dirs = new Dir[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            dirs[i] = IsArabic(c) ? Dir.R : char.IsDigit(c) ? Dir.EN : char.IsLetter(c) ? Dir.L : Dir.N;
        }
        // Keep number punctuation with its number: "90%", "0.65", "2026-12-21", "12:30".
        for (int i = 1; i < text.Length; i++)
        {
            if (dirs[i] != Dir.N || dirs[i - 1] != Dir.EN) continue;
            char c = text[i];
            bool nextDigit = i + 1 < text.Length && char.IsDigit(text[i + 1]);
            if (c == '%' || (c is '.' or ',' or ':' or '-' or '/' && nextDigit)) dirs[i] = Dir.EN;
        }

        var para = rtlParagraph ? Dir.R : Dir.L;
        // For placing neutrals, a number counts as the direction of the last letter before it (W7 in the Unicode
        // algorithm): between Arabic words, "2026-12-25: 20" is two numbers and an Arabic colon, not one Latin run.
        var eff = new Dir[text.Length];
        var lastLetter = para;
        for (int i = 0; i < text.Length; i++)
        {
            if (dirs[i] is Dir.L or Dir.R) lastLetter = dirs[i];
            eff[i] = dirs[i] == Dir.EN ? lastLetter : dirs[i];
        }

        // Neutrals take the direction of the strong characters around them when both sides agree,
        // otherwise the paragraph direction.
        var resolved = (Dir[])eff.Clone();
        for (int i = 0; i < text.Length; i++)
        {
            if (eff[i] != Dir.N) continue;
            int j = i;
            while (j < text.Length && eff[j] == Dir.N) j++;
            var before = i > 0 ? eff[i - 1] : para;
            var after = j < text.Length ? eff[j] : para;
            var d = before == after ? before : para;
            for (int k = i; k < j; k++) resolved[k] = d;
            i = j - 1;
        }

        // Paired brackets follow what they enclose: "(desert road)" stays one left-to-right piece.
        var open = new Stack<int>();
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is '(' or '[') open.Push(i);
            else if (text[i] is ')' or ']' && open.Count > 0)
            {
                int o = open.Pop();
                bool hasL = false, hasR = false;
                for (int k = o + 1; k < i; k++) { hasL |= eff[k] == Dir.L; hasR |= eff[k] == Dir.R; }
                var d = hasL && !hasR ? Dir.L : hasR && !hasL ? Dir.R : para;
                resolved[o] = d;
                resolved[i] = d;
            }
        }

        // Numbers always read left to right inside their run.
        var final = new bool[text.Length];
        for (int i = 0; i < text.Length; i++) final[i] = dirs[i] != Dir.EN && resolved[i] == Dir.R;

        var runs = new List<(string, bool)>();
        int start = 0;
        for (int i = 1; i <= text.Length; i++)
        {
            if (i < text.Length && final[i] == final[start]) continue;
            runs.Add((text[start..i], final[start]));
            start = i;
        }
        if (rtlParagraph) runs.Reverse();
        return runs;
    }

    public SKFont Font(float size, bool bold = false) => new(bold ? _boldFace : _regularFace, size);

    /// <summary>Shapes one run in the direction the layout gave it (not a guess), so brackets mirror correctly.</summary>
    private static SKShaper.Result Shape(SKShaper shaper, string run, bool rtl, SKFont font)
    {
        using var buffer = new HarfBuzzSharp.Buffer();
        buffer.AddUtf16(run);
        buffer.GuessSegmentProperties();
        buffer.Direction = rtl ? HarfBuzzSharp.Direction.RightToLeft : HarfBuzzSharp.Direction.LeftToRight;
        return shaper.Shape(buffer, font);
    }

    public float Measure(string text, float size, bool bold = false, bool? rtl = null)
    {
        using var font = Font(size, bold);
        var shaper = bold ? _bold : _regular;
        return VisualRuns(text, rtl ?? StartsRtl(text)).Sum(r => Shape(shaper, r.Text, r.Rtl, font).Width);
    }

    /// <summary>Draws one line. <paramref name="x"/> is the left edge, or the right edge when <paramref name="alignRight"/>.</summary>
    public float Draw(SKCanvas canvas, string text, float x, float baseline, float size, SKColor color,
        bool bold = false, bool alignRight = false, bool? rtl = null)
    {
        using var font = Font(size, bold);
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        var shaper = bold ? _bold : _regular;
        var shaped = VisualRuns(text, rtl ?? StartsRtl(text)).Select(r => Shape(shaper, r.Text, r.Rtl, font)).ToList();
        float total = shaped.Sum(r => r.Width);
        float pen = alignRight ? x - total : x;
        foreach (var run in shaped)
        {
            if (run.Codepoints.Length > 0)
            {
                using var builder = new SKTextBlobBuilder();
                var glyphs = run.Codepoints.Select(g => (ushort)g).ToArray();
                builder.AddPositionedRun(glyphs, font, run.Points);
                using var blob = builder.Build();
                canvas.DrawText(blob, pen, baseline, paint);
            }
            pen += run.Width;
        }
        return total;
    }

    /// <summary>Greedy word wrap in logical order; each line is laid out on its own when drawn.</summary>
    public List<string> Wrap(string text, float maxWidth, float size, bool bold = false)
    {
        var lines = new List<string>();
        var line = "";
        bool rtl = StartsRtl(text);
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && Measure(candidate, size, bold, rtl) > maxWidth)
            {
                lines.Add(line);
                line = word;
            }
            else line = candidate;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }

    public void Dispose()
    {
        _regular.Dispose();
        _bold.Dispose();
    }
}
