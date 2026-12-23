namespace GasStation.Application.Automation;

public enum FuelOrderAction
{
    /// <summary>Order now.</summary>
    OrderToday = 0,
    /// <summary>Enough for now; the order day and quantity are an estimate.</summary>
    OrderLater = 1,
    /// <summary>Low, but an open purchase order already covers it.</summary>
    OnTheWay = 2,
    /// <summary>No sales yet and no starting average, so nothing can be worked out.</summary>
    NoPace = 3,
}

public sealed record FuelOrderRules(decimal ReorderDays, decimal CoverDays, decimal MaxLoad, decimal RoundTo);

/// <param name="Litres">Litres to order, now or on the later day.</param>
/// <param name="InDays">Days from today until the order; 0 is today.</param>
/// <param name="CoversDays">Days the stock lasts once the order arrives.</param>
public sealed record FuelOrderAdvice(FuelOrderAction Action, decimal Litres, int InDays, decimal? CoversDays);

/// <summary>When to order a fuel and how much, from its stock, its daily sales and the owner's rules.</summary>
public static class FuelOrderMath
{
    /// <param name="level">Litres on the book, all tanks of the fuel together.</param>
    /// <param name="onOrder">Litres ordered but not received yet.</param>
    public static FuelOrderAdvice Suggest(decimal level, decimal capacity, decimal minLevel, decimal perDay, decimal onOrder, FuelOrderRules rules)
    {
        if (perDay <= 0) return new FuelOrderAdvice(FuelOrderAction.NoPace, 0, 0, null);
        var stock = Math.Max(0, level);
        var coming = stock + Math.Max(0, onOrder);
        bool Due(decimal litres) => litres < rules.ReorderDays * perDay || litres <= minLevel;

        if (Due(coming) && Quantity(coming) is > 0 and var now)
            return new FuelOrderAdvice(FuelOrderAction.OrderToday, now, 0, Days(coming + now));
        if (Due(stock) && onOrder > 0)
            return new FuelOrderAdvice(FuelOrderAction.OnTheWay, 0, 0, Days(coming));

        // First day the stock is due and the tank has room for a load.
        for (var day = 1; day <= 365; day++)
        {
            var left = Math.Max(0, coming - day * perDay);
            if (Due(left) && Quantity(left) is > 0 and var later)
                return new FuelOrderAdvice(FuelOrderAction.OrderLater, later, day, Days(left + later));
            if (left == 0) break;
        }
        return new FuelOrderAdvice(FuelOrderAction.OrderLater, 0, 0, Days(coming));

        decimal Days(decimal litres) => decimal.Round(litres / perDay, 1);

        decimal Quantity(decimal have)
        {
            var target = Math.Max(rules.CoverDays * perDay, minLevel + rules.ReorderDays * perDay);
            var wanted = Math.Ceiling((target - have) / rules.RoundTo) * rules.RoundTo;
            var room = Math.Floor((capacity - have) / rules.RoundTo) * rules.RoundTo;
            return Math.Max(0, Math.Min(wanted, Math.Min(rules.MaxLoad, room)));
        }
    }
}
