namespace BuyMissingMaterials;

internal sealed class ModConfig
{
    /// <summary>Whether missing materials can be bought in the build menu.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Multiplies the price of the missing materials.</summary>
    public float PriceMultiplier { get; set; } = 1f;

    /// <summary>Also allow it for builders other than Robin, like the Wizard.</summary>
    public bool AllBuilders { get; set; } = false;
}
