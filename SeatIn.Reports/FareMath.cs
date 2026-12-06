using System;
using System.Collections.Generic;

namespace SeatIn.Reports
{
    /// <summary>One fare split into its parts.</summary>
    public struct FareParts
    {
        public decimal Gross, DiscountRate, Discount, Vatable, Vat, VatExempt, Total;
    }

    /// <summary>Running totals shown in the summary panel under the report.</summary>
    public class FareTotals
    {
        public int Count;
        public decimal Gross, Discount, Vatable, Vat, VatExempt, Total;
        public readonly SortedDictionary<string, int> CountByType = new SortedDictionary<string, int>();
        public readonly SortedDictionary<string, decimal> DiscountByType = new SortedDictionary<string, decimal>();

        public void Add(FareParts p, string type)
        {
            Count++;
            Gross += p.Gross; Discount += p.Discount; Vatable += p.Vatable; Vat += p.Vat; VatExempt += p.VatExempt; Total += p.Total;
            int c; CountByType.TryGetValue(type, out c); CountByType[type] = c + 1;
            decimal d; DiscountByType.TryGetValue(type, out d); DiscountByType[type] = d + p.Discount;
        }
    }

    /// <summary>
    /// Same fare computation as Fare.cs in the main SeatIn project (keep both in sync):
    /// Student, Senior Citizen and PWD get 20% off; 12% VAT is already included in the price paid,
    /// except Senior Citizen and PWD fares, which are VAT-exempt.
    /// </summary>
    public static class FareMath
    {
        public const decimal VatRate = 0.12m;
        public const decimal DiscountRate = 0.20m;

        public static string Normalize(string type)
        {
            return string.IsNullOrWhiteSpace(type) ? "Regular" : type.Trim();
        }

        public static FareParts Compute(decimal amountPaid, string type)
        {
            type = Normalize(type);
            decimal rate = (type == "Student" || type == "Senior Citizen" || type == "PWD") ? DiscountRate : 0m;
            decimal gross = rate > 0m ? Math.Round(amountPaid / (1m - rate), 2) : amountPaid;
            var p = new FareParts();
            p.Gross = gross; p.DiscountRate = rate; p.Discount = gross - amountPaid; p.Total = amountPaid;
            if (type == "Senior Citizen" || type == "PWD")
            {
                p.VatExempt = amountPaid;   // no VAT on Senior Citizen / PWD fares
                return p;
            }
            decimal vat = Math.Round(amountPaid * VatRate / (1m + VatRate), 2);
            p.Vatable = amountPaid - vat; p.Vat = vat;
            return p;
        }
    }
}
