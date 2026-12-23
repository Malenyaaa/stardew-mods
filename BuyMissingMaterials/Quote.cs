using System.Collections.Generic;
using System.Linq;
using StardewValley;

namespace BuyMissingMaterials;

/// <summary>What the materials missing for the selected building would cost.</summary>
internal sealed record Quote(IReadOnlyList<QuoteLine> Lines)
{
    public int Total { get; } = Lines.Sum(line => line.Price);
}

internal sealed record QuoteLine(Item Item, int Count, int Price);
