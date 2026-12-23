using System.Globalization;
using GasStation.Application.Automation;

namespace GasStation.Infrastructure.Reports;

/// <summary>Words and number formats shared by the morning email and the PDF. Digits stay Latin in both languages, like the app.</summary>
internal sealed class SummaryText(DailySummary s, string language)
{
    private static readonly CultureInfo En = CultureInfo.InvariantCulture;
    private static readonly string[] ArMonths = ["يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"];
    private static readonly string[] ArDays = ["الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];

    public bool Ar { get; } = language == "ar";

    public string L(string en, string ar) => Ar ? ar : en;
    public string Name(string name, string? nameAr) => Ar && !string.IsNullOrWhiteSpace(nameAr) ? nameAr : name;
    public string Branch => Name(s.BranchName, s.BranchNameAr);
    public string Currency => s.Currency == "SAR" ? L("SAR", "ر.س") : s.Currency;

    public static string Money(decimal v) => Signed(v, "N2");
    public static string Whole(decimal v) => Signed(decimal.Round(v, 0, MidpointRounding.AwayFromZero), "N0");
    private static string Signed(decimal v, string format) => (v < 0 ? "\u2212" : "") + Math.Abs(v).ToString(format, En);
    public string Litres(decimal v) => L($"{Whole(v)} L", $"{Whole(v)} لتر");

    /// <summary>"+4%", "−18%", or null when there is nothing to compare with.</summary>
    public static string? Change(decimal value, decimal? against)
    {
        if (against is null or 0) return null;
        var p = decimal.Round((value / against.Value - 1) * 100, 0, MidpointRounding.AwayFromZero);
        return p == 0 ? "0%" : (p > 0 ? "+" : "\u2212") + Math.Abs(p).ToString(En) + "%";
    }

    public string Date(DateOnly d) => Ar ? $"{d.Day} {ArMonths[d.Month - 1]}" : d.ToString("d MMMM", En);
    public string LongDate => Ar ? $"{ArDays[(int)s.Day.DayOfWeek]} {Date(s.Day)} {s.Day.Year}" : s.Day.ToString("dddd d MMMM yyyy", En);
    public string Month => Ar ? ArMonths[s.Day.Month - 1] : s.Day.ToString("MMMM", En);
    public string Time(DateTime t) => t.ToString("h:mm", En) + (t.Hour < 12 ? L(" AM", " ص") : L(" PM", " م"));

    public string DaysLeft(decimal days) => days switch
    {
        < 0.25m => L("empty within hours", "ينفد خلال ساعات"),
        < 0.75m => L("about half a day left", "يكفي نصف يوم تقريبًا"),
        < 1.25m => L("about a day left", "يكفي يومًا تقريبًا"),
        _ => L($"{days.ToString("0.#", En)} days left", ArDaysOf(days)),
    };
    private static string ArDaysOf(decimal days)
    {
        var n = days.ToString("0.#", En);
        return days == 2 ? "يكفي يومين" : days == decimal.Truncate(days) && days <= 10 ? $"يكفي {n} أيام" : $"يكفي {n} يوم";
    }

    public string ShiftsLine => s.ShiftOpen
        ? L("A shift is still open", "توجد وردية لم تُغلق")
        : s.ShiftsClosed switch
        {
            0 => L("No shift was recorded", "لم تُسجَّل أي وردية"),
            1 => L("1 shift closed", "أُغلقت وردية واحدة"),
            2 => L("Both shifts closed", "أُغلقت الورديتان"),
            var n => L($"{n} shifts closed", $"أُغلقت {n} ورديات"),
        };

    public IReadOnlyList<FuelOrderDto> ToOrder => s.Plan?.Fuels.Where(f => f.Action == FuelOrderAction.OrderToday).ToList() ?? [];

    public string OrderLine(FuelOrderDto f) => L($"{Litres(f.Litres)} of {f.FuelName}", $"{Litres(f.Litres)} {Name(f.FuelName, f.FuelNameAr)}");

    public string OrderState(FuelOrderDto f)
    {
        var days = f.OrderOn.DayNumber - s.Plan!.Today.DayNumber;
        return f.Action switch
        {
            FuelOrderAction.OrderToday => L("Order today", "اطلب اليوم"),
            FuelOrderAction.OnTheWay => L("On order", "طلبية في الطريق"),
            FuelOrderAction.NoPace => L("No sales yet", "لا توجد مبيعات بعد"),
            _ when f.Litres == 0 => L("Enough for now", "الكمية كافية"),
            _ when days == 1 => L("Order tomorrow", "اطلب غدًا"),
            _ => L($"Order on {Date(f.OrderOn)}", $"اطلب في {Date(f.OrderOn)}"),
        };
    }

    /// <summary>What the owner should act on, most urgent first. Empty on a quiet day.</summary>
    public List<string> Attention()
    {
        var list = new List<string>();
        if (s.ShiftOpen) list.Add(L("A shift is still open, so these figures are not complete.", "توجد وردية لم تُغلق، لذلك هذه الأرقام غير مكتملة."));
        foreach (var f in ToOrder)
            list.Add(L($"Order {OrderLine(f)} today: {DaysLeft(f.DaysLeft ?? 0)}.", $"اطلب {OrderLine(f)} اليوم: {DaysLeft(f.DaysLeft ?? 0)}."));
        foreach (var f in s.Fuels.Where(f => f.Closing < 0))
            list.Add(L($"{f.Name} book stock is below zero. A delivery may be missing.", $"مخزون {Name(f.Name, f.NameAr)} الدفتري أقل من الصفر. ربما لم تُسجَّل إحدى التوريدات."));
        var gap = s.Shifts.Sum(x => x.Difference ?? 0);
        if (Math.Abs(gap) > s.CashTolerance)
            list.Add(gap < 0 ? L($"Cash is short by {Money(-gap)}.", $"يوجد عجز نقدي قدره {Money(-gap)}.") : L($"Cash is over by {Money(gap)}.", $"توجد زيادة نقدية قدرها {Money(gap)}."));
        var late = s.Bills.Where(b => b.Overdue).ToList();
        if (late.Count > 0)
            list.Add(L($"Supplier bills of {Money(late.Sum(b => b.Amount))} are overdue.", $"فواتير موردين متأخرة السداد بمبلغ {Money(late.Sum(b => b.Amount))}."));
        if (!s.ShiftOpen && s.Recent.Count >= 5 && s.Figures.Takings > 0 && s.Recent.All(r => r.Day == s.Day || r.Takings > s.Figures.Takings))
            list.Add(L($"Takings were the lowest of the last {s.Recent.Count} days.", $"المبيعات هي الأقل خلال آخر {s.Recent.Count} أيام."));
        return list;
    }
}
