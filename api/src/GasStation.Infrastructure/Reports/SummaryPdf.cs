using GasStation.Application.Automation;
using SkiaSharp;

namespace GasStation.Infrastructure.Reports;

/// <summary>The two-page daily performance summary. Page 1 is the day; page 2 is the month, shifts, pumps, fuel ahead and bills.</summary>
internal sealed class SummaryPdf(DailySummary s, string language)
{
    private static readonly SKColor Ink = SKColor.Parse("#13201B"), Muted = SKColor.Parse("#5B6B65"), Green = SKColor.Parse("#0A7558"),
        Soft = SKColor.Parse("#E2F2EB"), Track = SKColor.Parse("#CFE8DD"), Column = SKColor.Parse("#8DBFAE"), Line = SKColor.Parse("#E1E8E5"),
        Edge = SKColor.Parse("#7F8F88"), Warn = SKColor.Parse("#FFF3D6"), Red = SKColor.Parse("#B42318");

    private const float Row = 30, M = PdfPage.Margin, W = PdfPage.Inner, End = M + W;
    private const int Regular = 400, Semi = 600, Bold = 700;
    private const string Dash = "\u2013";

    private readonly SummaryText _t = new(s, language);
    private PdfPage _p = null!;

    public byte[] Render()
    {
        using var stream = new MemoryStream();
        var meta = new SKDocumentPdfMetadata { Title = $"{_t.L("Daily performance summary", "ملخص الأداء اليومي")} {s.Day:yyyy-MM-dd}", Creator = "Forecourt" };
        using (var doc = SKDocument.CreatePdf(stream, meta))
        {
            foreach (var draw in new Action[] { DayPage, DetailPage })
            {
                using var canvas = doc.BeginPage(595.28f, 841.89f);
                canvas.Scale(595.28f / PdfPage.Width);
                _p = new PdfPage(canvas, _t.Ar);
                draw();
                doc.EndPage();
            }
            doc.Close();
        }
        return stream.ToArray();
    }

    private void Header(float size)
    {
        _p.Text(_t.L("Daily performance summary", "ملخص الأداء اليومي"), M, 66, size, Semi, Ink);
        _p.Text(_p.Fit($"{_t.Branch}{_t.L(", ", "، ")}{_t.LongDate}", 500, 14, Regular), M, 90, 14, Regular, Muted);
        _p.Text(_t.L($"Amounts in {_t.Currency}", $"المبالغ بعملة {_t.Currency}"), End, 90, 13, Regular, Muted, end: true);
        _p.Rule(M, 106, W, Green, 3);
    }

    private void DayPage()
    {
        Header(25);
        var f = s.Figures;

        // Headline figures.
        Figure(M, _t.L("Takings, including VAT", "المبيعات شاملة الضريبة"), SummaryText.Money(f.Takings), 38, Green,
            SummaryText.Change(f.Takings, s.Average?.Takings) is { } a ? _t.L($"{a} against the daily average", $"{a} مقارنة بالمتوسط اليومي") : _t.ShiftsLine);
        _p.Box(M + 290, 128, 1, 86, Line);
        Figure(M + 310, _t.L("Litres sold", "اللترات المباعة"), SummaryText.Whole(f.Litres), 24, Ink,
            SummaryText.Change(f.Litres, s.Previous?.Litres) is { } b ? _t.L($"{b} against the day before", $"{b} مقارنة باليوم السابق") : "");
        _p.Box(M + 500, 128, 1, 86, Line);
        Figure(M + 520, _t.L("Fuel profit, estimate", "ربح الوقود التقديري"), f.FuelProfit is { } gp ? SummaryText.Whole(gp) : Dash, 24, Ink,
            f.FuelProfit is null ? _t.L("Needs deliveries with a price", "يلزم إدخال سعر التوريد") : _t.L("Before expenses and VAT", "قبل المصروفات والضريبة"));

        // What needs attention.
        var y = 238f;
        var notes = _t.Attention();
        if (notes.Count > 0)
        {
            var lines = notes.Take(5).SelectMany(n => PdfPage.Wrap(n, W - 32, 13.5f, Regular, _t.Ar)).ToList();
            _p.Box(M, y, W, 40 + lines.Count * 21, Warn, 10);
            _p.Text(_t.L("Needs attention", "يحتاج إلى انتباه"), M + 16, y + 26, 13.5f, Semi, Ink);
            foreach (var (line, i) in lines.Select((l, i) => (l, i))) _p.Text(line, M + 16, y + 48 + i * 21, 13.5f, Regular, Ink);
            y += 40 + lines.Count * 21;
        }

        y = Chart(y + 38);
        y = Compared(y + 34);

        // Tanks and balances side by side.
        var half = (W - 36) / 2;
        var top = Heading(_t.L("Fuel in the tanks at the end of the day", "الوقود في الخزانات آخر اليوم"), M, y + 34);
        Heading(_t.L("Balances at the end of the day", "الأرصدة آخر اليوم"), M + half + 36, y + 34);
        var ty = top;
        foreach (var fuel in s.Fuels.Take(4))
            ty = Pair(M, ty, half, _t.Name(fuel.Name, fuel.NameAr), _t.Litres(fuel.Closing), fuel.Closing < 0 ? Red : Ink);
        var by = Pair(M + half + 36, top, half, _t.L("Safe", "الخزنة"), SummaryText.Money(s.Safe), s.Safe < 0 ? Red : Ink);
        by = Pair(M + half + 36, by, half, _t.L("Bank", "البنك"), SummaryText.Money(s.Bank), s.Bank < 0 ? Red : Ink);
        if (s.Owed is { } owed) Pair(M + half + 36, by, half, _t.L("Owed to suppliers now", "المستحق للموردين الآن"), SummaryText.Money(owed), Ink);

        Foot(s.Average is null
            ? _t.L("The daily average appears after three days with sales.", "يظهر المتوسط اليومي بعد ثلاثة أيام من المبيعات.")
            : _t.L($"The daily average covers the {s.AverageDays} days with sales in the four weeks before.", $"يُحسب المتوسط اليومي من {s.AverageDays} من أيام المبيعات في الأسابيع الأربعة السابقة."),
            _t.L("Fuel profit is sales without VAT less the average delivered cost of the last 90 days.", "ربح الوقود هو المبيعات بدون الضريبة ناقص متوسط تكلفة التوريد لآخر 90 يومًا."));
    }

    private void Figure(float x, string label, string value, float size, SKColor color, string note)
    {
        _p.Text(label, x, 142, 13, Regular, Muted);
        _p.Text(value, x, 184, size, size > 30 ? Bold : Semi, color);
        _p.Text(note, x, 210, 13, Regular, Ink);
    }

    private float Heading(string text, float x, float y) { _p.Text(text, x, y, 16, Semi, Ink); return y + 14; }

    /// <summary>One "label … value" line under a rule. Returns the top of the next one.</summary>
    private float Pair(float x, float y, float width, string label, string value, SKColor color, int weight = Semi)
    {
        _p.Rule(x, y, width, Line);
        _p.Text(_p.Fit(label, width * 0.62f, 13.5f, Regular), x, y + 20, 13.5f, Regular, Ink);
        _p.Text(value, x + width, y + 20, 13.5f, weight, color, end: true);
        return y + Row;
    }

    private float Chart(float y)
    {
        _p.Text(_t.L("Takings by day", "المبيعات حسب اليوم"), M, y, 16, Semi, Ink);
        const float height = 104;
        var top = y + 34;
        var floor = top + height;
        var max = Math.Max(1m, Math.Max(s.Recent.Max(r => r.Takings), s.Average?.Takings ?? 0));
        float Up(decimal v) => floor - (float)(Math.Max(0, v) / max) * height;
        var plot = s.Average is null ? W : W - 110;
        var step = Math.Min(plot / s.Recent.Count, 76);
        // Time runs left to right in both languages, like the charts in the app, so Arabic counts from the far side.
        float At(int i) => _t.Ar ? M + plot - (i + 1) * step + (step - 24) / 2 : M + i * step + (step - 24) / 2;
        var best = s.Recent.MaxBy(r => r.Takings)!.Day;
        foreach (var (r, i) in s.Recent.Select((r, i) => (r, i)))
        {
            var last = r.Day == s.Day;
            _p.Box(At(i), Up(r.Takings), 24, floor - Up(r.Takings), last ? Green : Column, 3);
            Centered(r.Day.Day.ToString(), At(i) + 12, floor + 18, 12, last ? Semi : Regular);
        }
        _p.Rule(M, floor, plot, Edge);
        if (s.Average is { } avg)
        {
            _p.Rule(M, Up(avg.Takings), plot, Muted);
            _p.Text(_t.L("Average", "المتوسط"), M + plot + 8, Up(avg.Takings) - 2, 12, Regular, Muted);
            _p.Text(SummaryText.Whole(avg.Takings), M + plot + 8, Up(avg.Takings) + 14, 12, Regular, Muted);
        }
        // Amounts come last, on a white patch, so the average line never runs through a figure.
        foreach (var (r, i) in s.Recent.Select((r, i) => (r, i)).Where(x => x.r.Day == s.Day || x.r.Day == best))
        {
            var text = SummaryText.Whole(r.Takings);
            var wide = PdfPage.Measure(text, 12, Semi, _t.Ar) + 6;
            _p.Box(At(i) + 12 - wide / 2, Up(r.Takings) - 19, wide, 16, SKColors.White);
            Centered(text, At(i) + 12, Up(r.Takings) - 7, 12, Semi);
        }
        return floor + 18;
    }

    private void Centered(string text, float x, float y, float size, int weight) =>
        _p.Text(text, x - PdfPage.Measure(text, size, weight, _t.Ar) / 2, y, size, weight, Ink);

    private float Compared(float y)
    {
        y = Heading(_t.L("The day compared", "مقارنة اليوم"), M, y);
        float[] at = [M + 280, M + 370, M + 490, M + 594, End];
        string[] heads = [_t.Date(s.Day), _t.Date(s.Day.AddDays(-1)), _t.L("Daily average", "المتوسط اليومي"), _t.L("Difference", "الفرق"), _t.L("Month so far", "الشهر حتى الآن")];
        for (var i = 0; i < heads.Length; i++) _p.Text(heads[i], at[i] - 8, y + 12, 12, Regular, Muted, end: true);
        y += 20;

        void Line3(string label, Func<SummaryFigures, decimal?> pick, bool strong = false)
        {
            var weight = strong ? Semi : Regular;
            var day = pick(s.Figures);
            var avg = s.Average is null ? null : pick(s.Average);
            _p.Rule(M, y, W, Line);
            _p.Box(at[0] - 88, y + 1, 88, 26, Soft);
            _p.Text(_p.Fit(label, 185, 13.5f, weight), M, y + 19, 13.5f, weight, Ink);
            string[] cells = [Cell(day), Cell(s.Previous is null ? null : pick(s.Previous)), Cell(avg), day is { } d ? SummaryText.Change(d, avg) ?? Dash : Dash, Cell(pick(s.Month))];
            for (var i = 0; i < cells.Length; i++) _p.Text(cells[i], at[i] - 8, y + 19, 13.5f, i == 0 ? Semi : weight, Ink, end: true);
            y += 27;
        }
        static string Cell(decimal? v) => v is { } x ? SummaryText.Whole(x) : Dash;

        Line3(_t.L("Takings", "المبيعات"), f => f.Takings, strong: true);
        Line3(_t.L("Card", "بطاقة"), f => f.Card);
        Line3(_t.L("Cash", "نقدًا"), f => f.Cash);
        for (var i = 0; i < Math.Min(4, s.Fuels.Count); i++)
        {
            var index = i;
            Line3(_t.L($"{s.Fuels[i].Name}, litres", $"{_t.Name(s.Fuels[i].Name, s.Fuels[i].NameAr)}، لتر"), f => f.LitresByFuel[index]);
        }
        Line3(_t.L("Fuel profit, estimate", "ربح الوقود التقديري"), f => f.FuelProfit);
        Line3(_t.L("Expenses", "المصروفات"), f => f.Expenses);
        return y;
    }

    private void DetailPage()
    {
        Header(20);
        var y = MonthBlock(140);
        y = ShiftTable(y + 36);
        if (s.Pumps.Count > 0) y = PumpBars(y + 36);

        if (s.Plan is null) return;
        var half = (W - 36) / 2;
        var withPace = s.Plan.Fuels.Where(f => f.PerDay > 0).Take(3).ToList();
        if (withPace.Count > 0) Forecast(withPace, M, y + 36, half);
        Bills(M + half + 36, y + 36, half);
        Foot(_t.L("The forecast uses the average litres sold a day. A minus difference means cash is short.", "يعتمد التوقع على متوسط اللترات المباعة يوميًا. الفرق السالب يعني عجزًا نقديًا."));
    }

    private float MonthBlock(float y)
    {
        _p.Text(s.MonthTarget is null ? _t.L($"{_t.Month} so far", $"{_t.Month} حتى الآن") : _t.L($"{_t.Month} against target", $"{_t.Month} مقارنة بالهدف"), M, y, 16, Semi, Ink);
        y += 28;
        if (s.MonthTarget is { } target)
        {
            var share = s.Month.Takings / target * 100;
            var passed = (decimal)s.Day.Day / DateTime.DaysInMonth(s.Day.Year, s.Day.Month) * 100;
            _p.Text(_t.L($"{SummaryText.Whole(s.Month.Takings)} of {SummaryText.Whole(target)}, {share:0}% reached",
                $"{SummaryText.Whole(s.Month.Takings)} من {SummaryText.Whole(target)}، تحقق {share:0}%"), M, y, 14, Semi, Ink);
            _p.Text(_t.L($"{passed:0}% of the month has passed", $"مضى {passed:0}% من الشهر"), End, y, 13.5f, Regular, Muted, end: true);
            _p.Box(M, y + 12, W, 12, Track, 5);
            _p.Box(M, y + 12, W * (float)Math.Clamp(share / 100, 0, 1), 12, Green, 5);
            y += 48;
        }
        else
        {
            _p.Text(_t.L($"Takings {SummaryText.Whole(s.Month.Takings)}, {_t.Litres(s.Month.Litres)} sold", $"المبيعات {SummaryText.Whole(s.Month.Takings)}، والكمية المباعة {_t.Litres(s.Month.Litres)}"), M, y, 14, Semi, Ink);
            y += 26;
        }
        if (s.MonthProjection is not { } end) return y - 26;
        var rounded = decimal.Round(end / 1000, 0) * 1000;
        var verdict = s.MonthTarget is not { } goal ? _t.L(".", ".")
            : end >= goal ? _t.L(", above the target.", "، أي أعلى من الهدف.") : _t.L(", below the target.", "، أي أقل من الهدف.");
        _p.Text(_t.L($"At this pace the month ends near {SummaryText.Whole(rounded)}{verdict}", $"بهذه الوتيرة ينتهي الشهر عند نحو {SummaryText.Whole(rounded)}{verdict}"), M, y, 13.5f, Regular, Ink);
        return y;
    }

    private float ShiftTable(float y)
    {
        y = Heading(_t.L("Shifts and cash check", "الورديات وفحص النقد"), M, y);
        if (s.Shifts.Count == 0) { _p.Text(_t.L("No shift was recorded on this day.", "لم تُسجَّل أي وردية في هذا اليوم."), M, y + 18, 13.5f, Regular, Muted); return y + 18; }
        float[] at = [M + 240, M + 340, M + 434, M + 524, M + 620, End];
        string[] heads = [_t.L("Litres", "اللترات"), _t.L("Takings", "المبيعات"), _t.L("Card", "بطاقة"), _t.L("Cash due", "النقد المطلوب"), _t.L("Counted", "المعدود"), _t.L("Difference", "الفرق")];
        for (var i = 0; i < heads.Length; i++) _p.Text(heads[i], at[i], y + 12, 12, Regular, Muted, end: true);
        y += 20;
        void Cells(string label, decimal litres, decimal takings, decimal card, decimal? due, decimal? counted, decimal? gap, int weight)
        {
            _p.Rule(M, y, W, Line);
            _p.Text(_p.Fit(label, 185, 13.5f, weight), M, y + 20, 13.5f, weight, Ink);
            static string Cell(decimal? v) => v is { } x ? SummaryText.Money(x) : Dash;
            string[] cells = [SummaryText.Whole(litres), SummaryText.Money(takings), SummaryText.Money(card), Cell(due), Cell(counted), Cell(gap)];
            for (var i = 0; i < cells.Length; i++)
                _p.Text(cells[i], at[i], y + 20, 13, weight, i == 5 && gap < -s.CashTolerance ? Red : Ink, end: true);
            y += Row;
        }
        foreach (var x in s.Shifts.Take(5))
            Cells(x.ClosedAt is null ? _t.L($"Shift {x.Number}, still open", $"الوردية {x.Number}، لم تُغلق") : _t.L($"Shift {x.Number}, from {_t.Time(x.OpenedAt)}", $"الوردية {x.Number}، من {_t.Time(x.OpenedAt)}"),
                x.Litres, x.Takings, x.Card, x.CashDue, x.CashCounted, x.Difference, Regular);
        if (s.Shifts.Count > 1)
        {
            decimal? Total(Func<SummaryShift, decimal?> pick) => s.Shifts.All(x => pick(x) is null) ? null : s.Shifts.Sum(x => pick(x) ?? 0);
            Cells(_t.L("Total", "الإجمالي"), s.Shifts.Sum(x => x.Litres), s.Shifts.Sum(x => x.Takings), s.Shifts.Sum(x => x.Card), Total(x => x.CashDue), Total(x => x.CashCounted), Total(x => x.Difference), Semi);
        }
        return y;
    }

    private float PumpBars(float y)
    {
        y = Heading(_t.L("Litres by pump", "اللترات حسب المضخة"), M, y);
        var max = Math.Max(1, s.Pumps.Max(p => p.Litres));
        var all = Math.Max(1, s.Pumps.Sum(p => p.Litres));
        foreach (var p in s.Pumps.Take(8))
        {
            _p.Rule(M, y, W, Line);
            _p.Text(_t.L($"Pump {p.Number}", $"المضخة {p.Number}"), M, y + 20, 13.5f, Regular, Ink);
            _p.Box(M + 110, y + 9, 400 * (float)(p.Litres / max), 12, Green, 3);
            _p.Text(SummaryText.Whole(p.Litres), End - 80, y + 20, 13.5f, Regular, Ink, end: true);
            _p.Text($"{p.Litres / all * 100:0}%", End, y + 20, 13.5f, Regular, Muted, end: true);
            y += Row;
        }
        return y;
    }

    private void Forecast(List<FuelOrderDto> fuels, float x, float y, float width)
    {
        y = Heading(_t.L("Fuel left if nothing is delivered", "الوقود المتبقي بدون توريد"), x, y);
        var column = (width - 110) / fuels.Count;
        for (var i = 0; i < fuels.Count; i++)
            _p.Text(_p.Fit(_t.Name(fuels[i].FuelName, fuels[i].FuelNameAr), column - 8, 12, Regular), x + 110 + (i + 1) * column, y + 12, 12, Regular, Muted, end: true);
        y += 20;
        for (var day = 1; day <= 3; day++)
        {
            _p.Rule(x, y, width, Line);
            _p.Text(day == 1 ? _t.L("In 1 day", "بعد يوم") : day == 2 ? _t.L("In 2 days", "بعد يومين") : _t.L("In 3 days", "بعد 3 أيام"), x, y + 20, 13.5f, Regular, Ink);
            for (var i = 0; i < fuels.Count; i++)
            {
                var left = fuels[i].Level - day * fuels[i].PerDay;
                _p.Text(left > 0 ? SummaryText.Whole(left) : _t.L("Empty", "فارغ"), x + 110 + (i + 1) * column, y + 20, 13.5f, left > 0 ? Regular : Semi, left > 0 ? Ink : Red, end: true);
            }
            y += Row;
        }
    }

    private void Bills(float x, float y, float width)
    {
        y = Heading(_t.L("Payments due", "المدفوعات المستحقة"), x, y);
        if (s.Bills.Count == 0) { _p.Text(_t.L("No unpaid supplier bills.", "لا توجد فواتير موردين غير مدفوعة."), x, y + 18, 13.5f, Regular, Muted); return; }
        const int most = 4;
        foreach (var b in s.Bills.Take(most))
            y = Pair(x, y, width, $"{_p.Fit(_t.Name(b.Supplier, b.SupplierAr), width * 0.3f, 13.5f, Regular)}{_t.L(", ", "، ")}{_t.Date(b.DueDate)}", SummaryText.Money(b.Amount), b.Overdue ? Red : Ink);
        if (s.Bills.Count > most)
            Pair(x, y, width, _t.L($"{s.Bills.Count - most} more", $"{s.Bills.Count - most} أخرى"), SummaryText.Money(s.Bills.Skip(most).Sum(b => b.Amount)), Ink, Regular);
    }

    private void Foot(params string[] lines)
    {
        for (var i = 0; i < lines.Length; i++) _p.Text(lines[i], M, PdfPage.Height - 26 - (lines.Length - 1 - i) * 17, 11.5f, Regular, Muted);
    }
}
