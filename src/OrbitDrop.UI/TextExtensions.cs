using System.Windows.Controls;

namespace OrbitDrop.UI;

/// <summary>Small helpers for text in code-built windows.</summary>
public static class TextExtensions
{
    /// <summary>The theme's secondary text colour (follows light and dark).</summary>
    public static TextBlock Secondary(this TextBlock block)
    {
        block.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextSecondary");
        return block;
    }

    public static TextBlock WithSecondaryForeground(this TextBlock block) => block.Secondary();
}
