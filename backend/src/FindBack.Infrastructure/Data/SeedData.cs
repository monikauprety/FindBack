using FindBack.Domain;

namespace FindBack.Infrastructure.Data;

/// <summary>Reference data seeded through migrations. Categories can be changed later by administrators.</summary>
public static class SeedData
{
    public static readonly Category[] Categories =
    [
        Group(1, "Electronics", "Phones, computers and other electronic devices", 10),
        Leaf(11, 1, "Mobile phones", 1), Leaf(12, 1, "Tablets", 2), Leaf(13, 1, "Laptops", 3),
        Leaf(14, 1, "Headphones & earbuds", 4), Leaf(15, 1, "Chargers & cables", 5), Leaf(16, 1, "Cameras", 6),
        Leaf(17, 1, "Smartwatches & wearables", 7),

        Group(2, "Documents & cards", "Identity documents, bank cards and papers", 20),
        Leaf(21, 2, "Identity cards", 1), Leaf(22, 2, "Passports", 2), Leaf(23, 2, "Bank & payment cards", 3),
        Leaf(24, 2, "Student & staff cards", 4), Leaf(25, 2, "Driving licences", 5), Leaf(26, 2, "Certificates & papers", 6),

        Group(3, "Keys", "Keys, key cards and fobs", 30),
        Leaf(31, 3, "House keys", 1), Leaf(32, 3, "Vehicle keys", 2), Leaf(33, 3, "Access cards & fobs", 3),

        Group(4, "Bags & luggage", "Bags, backpacks and luggage", 40),
        Leaf(41, 4, "Backpacks", 1), Leaf(42, 4, "Handbags", 2), Leaf(43, 4, "Suitcases & travel bags", 3), Leaf(44, 4, "Laptop bags", 4),

        Group(5, "Personal accessories", "Wallets, glasses, watches and jewellery", 50),
        Leaf(51, 5, "Wallets & purses", 1), Leaf(52, 5, "Glasses & sunglasses", 2), Leaf(53, 5, "Watches", 3),
        Leaf(54, 5, "Jewellery", 4), Leaf(55, 5, "Umbrellas", 5),

        Group(6, "Clothing", "Clothing and footwear", 60),
        Leaf(61, 6, "Jackets & coats", 1), Leaf(62, 6, "Hats, scarves & gloves", 2), Leaf(63, 6, "Shoes", 3), Leaf(64, 6, "Other clothing", 4),

        Group(7, "Books & stationery", "Books, notebooks and stationery", 70),
        Leaf(71, 7, "Books", 1), Leaf(72, 7, "Notebooks", 2), Leaf(73, 7, "Pens & stationery", 3),

        Group(8, "Sports & leisure", "Sports equipment, bicycles and instruments", 80),
        Leaf(81, 8, "Sports equipment", 1), Leaf(82, 8, "Bicycles & accessories", 2), Leaf(83, 8, "Musical instruments", 3),

        Group(9, "Other", "Items that do not fit another category", 90),
        Leaf(91, 9, "Other items", 1)
    ];

    private static Category Group(int id, string name, string description, int order) =>
        new() { Id = id, Name = name, Description = description, ParentId = null, IsActive = true, SortOrder = order };

    private static Category Leaf(int id, int parent, string name, int order) =>
        new() { Id = id, Name = name, ParentId = parent, IsActive = true, SortOrder = order };
}
