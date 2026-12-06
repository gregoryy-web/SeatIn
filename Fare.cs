namespace SeatIn;

/// <summary>One fare split into its parts: what it cost before discount, the discount, and the VAT inside the price.</summary>
public readonly record struct FareParts(decimal Gross, decimal DiscountRate, decimal Discount, decimal Vatable, decimal Vat, decimal VatExempt, decimal Total);

/// <summary>Running totals for a report: money columns plus a count and discount per passenger type.</summary>
public sealed class FareTotals
{
    public int Count;
    public decimal Gross, Discount, Vatable, Vat, VatExempt, Total;
    public readonly SortedDictionary<string, (int Count, decimal Discount)> ByType = new();

    public void Add(FareParts p, string passengerType)
    {
        Count++;
        Gross += p.Gross;
        Discount += p.Discount;
        Vatable += p.Vatable;
        Vat += p.Vat;
        VatExempt += p.VatExempt;
        Total += p.Total;
        ByType.TryGetValue(passengerType, out var cur);
        ByType[passengerType] = (cur.Count + 1, cur.Discount + p.Discount);
    }
}

/// <summary>
/// The fare computation used by every report and the ticket.
/// The amount stored in the payment is what the passenger really paid (already discounted, VAT included).
/// From it we work backwards: Student, Senior Citizen and PWD fares get 20% off (see Data.DiscountRate),
/// and 12% VAT is already inside the price, so VAT = paid x 12 / 112.
/// Senior Citizen and PWD fares are VAT-exempt: their VAT is 0 and the whole amount is VAT-exempt sales.
/// Keep in sync with SeatIn.Reports\FareMath.cs (the Crystal viewer is a separate project).
/// </summary>
public static class Fare
{
    public const decimal VatRate = 0.12m;

    public static FareParts Compute(decimal amountPaid, string? passengerType)
    {
        string type = string.IsNullOrWhiteSpace(passengerType) ? "Regular" : passengerType;
        decimal rate = Data.DiscountRate(type);
        decimal gross = rate > 0m ? Math.Round(amountPaid / (1m - rate), 2) : amountPaid;
        if (IsVatExempt(type))
            return new FareParts(gross, rate, gross - amountPaid, 0m, 0m, amountPaid, amountPaid);

        decimal vat = Math.Round(amountPaid * VatRate / (1m + VatRate), 2);
        return new FareParts(gross, rate, gross - amountPaid, amountPaid - vat, vat, 0m, amountPaid);
    }

    /// <summary>Senior Citizen and PWD pay no VAT. Students and regular passengers do.</summary>
    public static bool IsVatExempt(string? passengerType) => passengerType is "Senior Citizen" or "PWD";

    public static string Money(decimal value) => "PHP " + value.ToString("N2");

    /// <summary>The boxed computation printed at the end of a report. The last line is the grand total.</summary>
    public static List<(string Label, string Value)> Summary(FareTotals t, string totalLabel) => new()
    {
        ("Gross fare", Money(t.Gross)),
        ("Less: 20% discount (Student / Senior / PWD)", "-" + Money(t.Discount)),
        ("VATable sales (net of VAT)", Money(t.Vatable)),
        ("VAT-exempt sales (Senior / PWD)", Money(t.VatExempt)),
        ("VAT 12% (Student / Regular, included)", Money(t.Vat)),
        (totalLabel, Money(t.Total))
    };

    /// <summary>The computation printed on one ticket. Only the lines that apply to this passenger are shown.</summary>
    public static List<(string Label, string Value)> TicketSummary(FareParts p, string passengerType)
    {
        var list = new List<(string Label, string Value)> { ("Base fare", Money(p.Gross)) };
        if (p.Discount > 0m)
            list.Add(("Less: " + (p.DiscountRate * 100m).ToString("0") + "% discount (" + passengerType + ")", "-" + Money(p.Discount)));
        if (p.VatExempt > 0m)
        {
            list.Add(("VAT-exempt sales (" + passengerType + ")", Money(p.VatExempt)));
            list.Add(("VAT 12%", "Exempt"));
        }
        else
        {
            list.Add(("VATable sales (net of VAT)", Money(p.Vatable)));
            list.Add(("VAT 12% (included in fare)", Money(p.Vat)));
        }
        list.Add(("TOTAL PAID", Money(p.Total)));
        return list;
    }

    /// <summary>"Student: 3 passenger(s)  (discount PHP 120.00)" style lines.</summary>
    public static IEnumerable<string> TypeLines(FareTotals t)
    {
        foreach (var kv in t.ByType)
            yield return kv.Key + ": " + kv.Value.Count + " ticket(s)" +
                         (kv.Value.Discount > 0m ? "   (discount " + Money(kv.Value.Discount) + ")" : "");
    }
}
