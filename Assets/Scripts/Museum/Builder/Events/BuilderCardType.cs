namespace ProjectMuseum.Builder
{
    /// <summary>
    /// The categories of placeable object shown in the builder panel. Mirrors the
    /// Godot <c>BuilderCardType</c> enum.
    /// </summary>
    public enum BuilderCardType
    {
        Exhibit,
        DecorationShop,
        DecorationOther,
        Sanitation,
        Flooring,
        Wallpaper,
        /// <summary>Hireable staff (Staff ▸ Hiring). Not a placeable — clicking a card hires.
        /// Appended last so the saved ints of every other type stay the same.</summary>
        Staff
    }
}
