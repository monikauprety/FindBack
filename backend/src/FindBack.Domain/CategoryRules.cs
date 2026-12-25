namespace FindBack.Domain;

/// <summary>Extra protection for some of the seeded categories. New sub-categories of "Documents &amp; cards" are covered too.</summary>
public static class CategoryRules
{
    public const int DocumentsGroup = 2;
    private static readonly int[] Numbered = [11, 12, 13, 21, 22, 24, 25]; // phones, tablets, laptops, ID cards, passports, student cards, licences

    /// <summary>Photos of documents show names, faces and numbers, so only an accepted claimant sees them.</summary>
    public static bool HidesPhotos(Category c) => c.Id == DocumentsGroup || c.ParentId == DocumentsGroup;

    /// <summary>Items that carry a serial, IMEI or document number their owner can know.</summary>
    public static bool AsksForNumber(int categoryId) => Numbered.Contains(categoryId);
}
