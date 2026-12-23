using System.Net;
using System.Text;
using GasStation.Application.Automation;

namespace GasStation.Infrastructure.Reports;

/// <summary>
/// The morning email. Built from tables with inline styles, because mail apps ignore most other CSS. It must stay
/// readable without images, custom fonts or rounded corners.
/// </summary>
internal sealed class SummaryEmail(DailySummary s, string language, string? appUrl)
{
    private const string Ink = "#13201B", Muted = "#5B6B65", Green = "#0A7558", Rule = "#E1E8E5", Red = "#B42318";
    private readonly SummaryText _t = new(s, language);
    private string Start => _t.Ar ? "right" : "left";
    private string End => _t.Ar ? "left" : "right";

    public EmailContent Build() => new(Subject(), Html(), PlainText());

    private string Subject()
    {
        var order = _t.ToOrder;
        var tail = order.Count > 0 ? _t.L($"order {string.Join(" and ", order.Select(_t.OrderLine))}", $"اطلب {string.Join(" و", order.Select(_t.OrderLine))}")
            : _t.L($"takings {SummaryText.Whole(s.Figures.Takings)} {_t.Currency}", $"المبيعات {SummaryText.Whole(s.Figures.Takings)} {_t.Currency}");
        return $"{_t.Branch}{_t.L(", ", "، ")}{_t.Date(s.Day)}: {tail}".ReplaceLineEndings(" ");
    }

    private static string H(string text) => WebUtility.HtmlEncode(text);
    /// <summary>A number kept left to right inside Arabic text.</summary>
    private static string N(string number) => $"<span dir=\"ltr\">{H(number)}</span>";

    private string Html()
    {
        var b = new StringBuilder();
        b.Append($"""
            <!DOCTYPE html>
            <html lang="{language}" dir="{(_t.Ar ? "rtl" : "ltr")}">
            <head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>{H(Subject())}</title></head>
            <body style="margin:0;padding:0;background:#F4F7F6">
            <table role="presentation" dir="{(_t.Ar ? "rtl" : "ltr")}" width="100%" cellpadding="0" cellspacing="0" style="background:#F4F7F6"><tr><td align="center" style="padding:20px 12px">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:600px;background:#FFFFFF;border:1px solid {Rule};border-radius:14px;font-family:'Readex Pro','Segoe UI',Tahoma,Arial,sans-serif;font-size:15px;line-height:1.5;color:{Ink};text-align:{Start}">
            <tr><td style="padding:24px"><h1 style="margin:0;font-size:22px;line-height:1.3;font-weight:600">{H(_t.L($"{_t.Branch} daily report", $"التقرير اليومي: {_t.Branch}"))}</h1>
            <div style="color:{Muted}">{H(_t.LongDate)}</div></td></tr>
            """);
        Orders(b);
        Notes(b);
        Takings(b);
        foreach (var f in s.Plan?.Fuels ?? []) Tank(b, f);
        Balances(b);
        if (appUrl is not null)
            b.Append($"""<tr><td style="padding:24px"><a href="{H(appUrl)}/reports" style="display:inline-block;background:{Green};color:#FFFFFF;font-weight:600;text-decoration:none;padding:12px 22px;border-radius:10px">{H(_t.L("Open the reports", "افتح التقارير"))}</a></td></tr>""");
        b.Append($"""
            </table>
            <div style="max-width:600px;padding:14px 24px;color:{Muted};font-family:'Segoe UI',Tahoma,Arial,sans-serif;font-size:12px;line-height:1.5;text-align:{Start}">{H(_t.L("The full daily performance summary is attached as a PDF. You can change the time, the addresses and the language in Settings.", "ملخص الأداء اليومي الكامل مرفق بصيغة PDF. يمكنك تغيير الوقت والعناوين واللغة من الإعدادات."))}</div>
            </td></tr></table></body></html>
            """);
        return b.ToString();
    }

    private void Orders(StringBuilder b)
    {
        if (s.Plan is null || s.Plan.Fuels.All(f => f.Action == FuelOrderAction.NoPace)) return;
        var order = _t.ToOrder;
        if (order.Count == 0)
        {
            b.Append($"""<tr><td style="background:#E2F2EB;padding:16px 24px;font-weight:600">{H(_t.L("No fuel to order today", "لا يوجد وقود مطلوب طلبه اليوم"))}</td></tr>""");
            return;
        }
        b.Append($"""<tr><td style="background:{Green};color:#FFFFFF;padding:20px 24px"><div style="font-size:14px">{H(_t.L("Fuel to order today", "الوقود المطلوب طلبه اليوم"))}</div>""");
        foreach (var f in order)
            b.Append($"""<div style="font-size:28px;font-weight:700;line-height:1.35">{H(_t.OrderLine(f))}</div><div>{H(_t.DaysLeft(f.DaysLeft ?? 0))}</div>""");
        b.Append("</td></tr>");
    }

    private void Notes(StringBuilder b)
    {
        // The order has its own band above.
        var orders = _t.ToOrder.Count;
        var notes = _t.Attention();
        notes.RemoveRange(s.ShiftOpen ? 1 : 0, orders);
        if (notes.Count == 0) return;
        b.Append("""<tr><td style="background:#FFF3D6;padding:14px 24px">""");
        foreach (var n in notes) b.Append($"<div>{H(n)}</div>");
        b.Append("</td></tr>");
    }

    private void Takings(StringBuilder b)
    {
        var f = s.Figures;
        var change = SummaryText.Change(f.Takings, s.Average?.Takings);
        b.Append($"""
            <tr><td style="padding:22px 24px"><div style="color:{Muted};font-size:13px">{H(_t.L("Takings, including VAT", "المبيعات شاملة الضريبة"))}</div>
            <div style="font-size:36px;font-weight:700;color:{Green};line-height:1.3">{N(SummaryText.Money(f.Takings))} <span style="font-size:16px">{H(_t.Currency)}</span></div>
            <div>{H(_t.L($"{SummaryText.Whole(f.Litres)} L sold", $"{SummaryText.Whole(f.Litres)} لتر مباع"))}{(change is null ? "" : $" &middot; {N(change)} {H(_t.L("against the daily average", "مقارنة بالمتوسط اليومي"))}")}</div>
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="margin-top:16px;font-size:15px;color:{Ink}"><tr>
            <td align="{Start}">{H(_t.L("Card", "بطاقة"))} <b>{N(SummaryText.Money(f.Card))}</b></td><td align="{End}">{H(_t.L("Cash", "نقدًا"))} <b>{N(SummaryText.Money(f.Cash))}</b></td></tr></table>
            """);
        if (f.Takings > 0) Bar(b, f.Card / f.Takings, Green, "#CFE8DD");
        b.Append("</td></tr>");
    }

    /// <summary>A two-colour bar made of table cells, which every mail app draws.</summary>
    private static void Bar(StringBuilder b, decimal share, string fill, string track)
    {
        var p = (int)Math.Clamp(Math.Round(share * 100), 0, 100);
        b.Append("""<table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="margin-top:8px"><tr>""");
        if (p > 0) b.Append($"""<td width="{p}%" height="10" bgcolor="{fill}" style="font-size:0;line-height:10px">&nbsp;</td>""");
        if (p < 100) b.Append($"""<td width="{100 - p}%" height="10" bgcolor="{track}" style="font-size:0;line-height:10px">&nbsp;</td>""");
        b.Append("</tr></table>");
    }

    private void Tank(StringBuilder b, FuelOrderDto f)
    {
        var urgent = f.Action == FuelOrderAction.OrderToday;
        var color = urgent ? Red : Green;
        b.Append($"""
            <tr><td style="padding:16px 24px;border-top:1px solid {Rule}">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="font-size:15px;color:{Ink}"><tr>
            <td align="{Start}" style="font-weight:600">{H(_t.Name(f.FuelName, f.FuelNameAr))}</td><td align="{End}" style="font-weight:600;color:{color}">{H(_t.OrderState(f))}</td></tr></table>
            """);
        Bar(b, f.Capacity > 0 ? f.Level / f.Capacity : 0, color, "#E2F2EB");
        b.Append($"""<div style="margin-top:8px;color:{Muted};font-size:14px">{H(_t.L($"{SummaryText.Whole(f.Level)} L in the tank", $"في الخزان {SummaryText.Whole(f.Level)} لتر"))}""");
        if (f.DaysLeft is { } d) b.Append($" &middot; {H(_t.DaysLeft(d))}");
        if (f.OnOrder > 0) b.Append($" &middot; {H(_t.L($"{SummaryText.Whole(f.OnOrder)} L on order", $"قيد التوريد {SummaryText.Whole(f.OnOrder)} لتر"))}");
        b.Append("</div></td></tr>");
    }

    private void Balances(StringBuilder b)
    {
        string Cell(string label, decimal v) => $"""<td width="50%" align="{Start}" style="padding:12px 24px"><div style="color:{Muted};font-size:13px">{H(label)}</div><div style="font-size:19px;font-weight:600{(v < 0 ? $";color:{Red}" : "")}">{N(SummaryText.Money(v))}</div></td>""";
        b.Append($"""<tr><td style="border-top:1px solid {Rule};background:#F7FAF9;padding:6px 0"><table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="color:{Ink}"><tr>""")
            .Append(Cell(_t.L("Safe, end of day", "الخزنة آخر اليوم"), s.Safe)).Append(Cell(_t.L("Bank, end of day", "البنك آخر اليوم"), s.Bank))
            .Append("</tr><tr>").Append(Cell(_t.L("Expenses", "المصروفات"), s.Figures.Expenses)).Append(Cell(_t.L("Owed to suppliers", "المستحق للموردين"), s.Owed ?? 0))
            .Append("</tr></table></td></tr>");
    }

    private string PlainText()
    {
        var lines = new List<string> { $"{_t.Branch}{_t.L(", ", "، ")}{_t.LongDate}", "" };
        lines.AddRange(_t.Attention());
        lines.Add($"{_t.L("Takings", "المبيعات")}: {SummaryText.Money(s.Figures.Takings)} {_t.Currency}");
        lines.Add($"{_t.L("Card", "بطاقة")}: {SummaryText.Money(s.Figures.Card)}");
        lines.Add($"{_t.L("Cash", "نقدًا")}: {SummaryText.Money(s.Figures.Cash)}");
        lines.AddRange((s.Plan?.Fuels ?? []).Select(f => $"{_t.Name(f.FuelName, f.FuelNameAr)}: {_t.Litres(f.Level)}{_t.L(", ", "، ")}{_t.OrderState(f)}"));
        lines.Add($"{_t.L("Safe", "الخزنة")}: {SummaryText.Money(s.Safe)}");
        lines.Add($"{_t.L("Bank", "البنك")}: {SummaryText.Money(s.Bank)}");
        return string.Join("\n", lines);
    }
}

public sealed class SummaryRenderer : ISummaryRenderer
{
    public EmailContent Email(DailySummary summary, string language, string? appUrl) => new SummaryEmail(summary, language, appUrl).Build();
    public byte[] Pdf(DailySummary summary, string language) => new SummaryPdf(summary, language).Render();
}
