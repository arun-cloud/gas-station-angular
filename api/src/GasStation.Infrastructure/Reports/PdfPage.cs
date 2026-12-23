using System.Collections.Concurrent;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace GasStation.Infrastructure.Reports;

/// <summary>
/// Draws on one A4 page in a 794 × 1123 grid (96 dpi). Positions are logical: x grows from the start edge, so the same
/// drawing code gives a left-to-right page in English and a mirrored one in Arabic. Text is shaped with HarfBuzz.
/// </summary>
internal sealed class PdfPage(SKCanvas canvas, bool rtl)
{
    public const float Width = 794, Height = 1123, Margin = 40;
    public const float Inner = Width - 2 * Margin;

    private static readonly ConcurrentDictionary<string, SKTypeface> Faces = new();

    /// <summary>A stretch of text drawn with one font in one direction.</summary>
    internal readonly record struct Run(string Text, bool Arabic);

    public void Text(string text, float x, float baseline, float size, int weight, SKColor color, bool end = false)
    {
        var runs = VisualRuns(text, rtl);
        var width = runs.Sum(r => Measure(r, size, weight));
        // "end" anchors the text's far edge at x; otherwise it starts at x.
        var left = rtl ? Width - x - (end ? 0 : width) : x - (end ? width : 0);
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        foreach (var run in runs)
        {
            using var font = new SKFont(Face(run.Arabic, weight), size) { Subpixel = true };
            using var shaper = new SKShaper(font.Typeface);
            canvas.DrawShapedText(shaper, run.Text, left, baseline, SKTextAlign.Left, font, paint);
            left += Measure(run, size, weight);
        }
    }

    public static float Measure(string text, float size, int weight, bool rtl) => VisualRuns(text, rtl).Sum(r => Measure(r, size, weight));

    private static float Measure(Run run, float size, int weight)
    {
        using var font = new SKFont(Face(run.Arabic, weight), size) { Subpixel = true };
        using var shaper = new SKShaper(font.Typeface);
        return shaper.Shape(run.Text, font).Width;
    }

    /// <summary>Writes wrapped text and returns the baseline of the last line.</summary>
    public float Paragraph(string text, float x, float baseline, float width, float lineHeight, float size, int weight, SKColor color)
    {
        foreach (var line in Wrap(text, width, size, weight, rtl)) { Text(line, x, baseline, size, weight, color); baseline += lineHeight; }
        return baseline - lineHeight;
    }

    public static List<string> Wrap(string text, float width, float size, int weight, bool rtl)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var longer = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && Measure(longer, size, weight, rtl) > width) { lines.Add(line); line = word; }
            else line = longer;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }

    /// <summary>Shortens long names so they stay in their column.</summary>
    public string Fit(string text, float width, float size, int weight)
    {
        if (Measure(text, size, weight, rtl) <= width) return text;
        while (text.Length > 1 && Measure(text + "...", size, weight, rtl) > width) text = text[..^1].TrimEnd();
        return text + "...";
    }

    public void Box(float x, float y, float width, float height, SKColor color, float radius = 0)
    {
        if (width <= 0 || height <= 0) return;
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        canvas.DrawRoundRect(rtl ? Width - x - width : x, y, width, height, radius, radius, paint);
    }

    public void Rule(float x, float y, float width, SKColor color, float thickness = 1) => Box(x, y, width, thickness, color);

    private static SKTypeface Face(bool arabic, int weight) => Faces.GetOrAdd($"ReadexPro-{(arabic ? "arabic" : "latin")}-{weight}.ttf", name =>
    {
        using var stream = typeof(PdfPage).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"Font {name} is missing.");
        using var data = SKData.Create(stream);
        return SKTypeface.FromData(data);
    });

    private static bool IsArabic(char c) => c is (>= '\u0600' and <= '\u06FF') or (>= '\u0750' and <= '\u077F') or (>= '\uFB50' and <= '\uFEFC');

    /// <summary>
    /// Splits text into runs in the order they are drawn, left to right. A small part of the Unicode bidi rules: enough for
    /// labels, names and numbers. Marks next to a number (−18%, 1,250.5) stay with it; other marks follow their neighbours.
    /// </summary>
    internal static List<Run> VisualRuns(string text, bool rtl)
    {
        var n = text.Length;
        var kind = new char[n]; // R = Arabic, L = Latin or number, N = neutral
        for (var i = 0; i < n; i++) kind[i] = char.IsAsciiDigit(text[i]) ? 'L' : IsArabic(text[i]) ? 'R' : char.IsLetter(text[i]) ? 'L' : 'N';
        bool Digit(int i) => i >= 0 && i < n && char.IsAsciiDigit(text[i]);
        for (var i = 0; i < n; i++)
            if (kind[i] == 'N' && ((text[i] is '.' or ',' or ':' or '/' && Digit(i - 1) && Digit(i + 1)) || (text[i] == '%' && Digit(i - 1))
                || (text[i] is '-' or '+' or '\u2212' && Digit(i + 1) && !Digit(i - 1)))) kind[i] = 'L';
        for (var i = 0; i < n; i++)
        {
            if (kind[i] != 'N') continue;
            var j = i;
            while (j < n && kind[j] == 'N') j++;
            var before = i > 0 ? kind[i - 1] : rtl ? 'R' : 'L';
            var after = j < n ? kind[j] : rtl ? 'R' : 'L';
            var fill = before == after ? before : rtl ? 'R' : 'L';
            while (i < j) kind[i++] = fill;
            i--;
        }

        var spans = new List<(int From, int To, bool Right)>();
        for (var i = 0; i < n;)
        {
            var j = i;
            while (j < n && kind[j] == kind[i]) j++;
            spans.Add((i, j, kind[i] == 'R'));
            i = j;
        }
        if (rtl) spans.Reverse();

        var runs = new List<Run>();
        foreach (var (from, to, right) in spans)
        {
            if (!right) { runs.Add(new Run(text[from..to], false)); continue; }
            // The Arabic font has no Latin punctuation, so those marks are drawn from the Latin one, mirrored, in place.
            var parts = new List<Run>();
            for (var i = from; i < to;)
            {
                var arabic = IsArabic(text[i]) || text[i] == ' ';
                var j = i;
                while (j < to && (IsArabic(text[j]) || text[j] == ' ') == arabic) j++;
                parts.Add(new Run(arabic ? text[i..j] : string.Concat(text[i..j].Reverse().Select(Mirror)), arabic));
                i = j;
            }
            parts.Reverse();
            runs.AddRange(parts);
        }
        return runs;
    }

    private static char Mirror(char c) => c switch { '(' => ')', ')' => '(', '[' => ']', ']' => '[', '<' => '>', '>' => '<', _ => c };
}
