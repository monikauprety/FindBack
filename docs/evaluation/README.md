# Matching evaluation

`backend/tools/FindBack.Evaluation` measures the matching engine that the API uses. From `backend/`:

```bash
dotnet run -c Release --project tools/FindBack.Evaluation
```

It takes a few seconds and overwrites:

- `matching-evaluation-results.md`: the results, with the limits of what they show
- `grid-results.csv`: every setting tried on the tuning set

The same code and pairs always give the same numbers.

The first version of this tool was not kept in the repository, so it was rewritten in December 2026 with a new generator. Its numbers cannot be compared with the older ones, including those in the Word and PDF report.

## Pairs written by people

The generated reports only show how the matcher handles variation we thought of. `human-pairs.csv` is for 40–60 pairs that people wrote.

1. Show one person an item, or a photo of it, and ask for a **lost** report.
2. Show the same item to **another person**, who must not see the first text, and ask for a **found** report.
3. Do not correct spelling or wording. Do not use real names, numbers or addresses.
4. Include some similar items (two black wallets, for example), so there is something to confuse.
5. Add one row for each pair and run the tool again.

Texts written by an AI tool, or both halves by one person, do not count as human-written pairs.

| Column | Content |
|---|---|
| `pair` | Any name for the pair |
| `lost_category_id`, `found_category_id` | Number from the list below |
| `lost_title`, `lost_description`, `found_title`, `found_description` | As written. Put text with commas in `"quotes"` |
| `…_color`, `…_brand`, `…_place`, `…_area` | May be empty |
| `lost_date`, `found_date` | `2026-01-31` |

The pairs are used only for reporting, never for choosing weights.

Categories: 11 Mobile phones, 12 Tablets, 13 Laptops, 14 Headphones & earbuds, 15 Chargers & cables, 16 Cameras, 17 Smartwatches & wearables, 21 Identity cards, 22 Passports, 23 Bank & payment cards, 24 Student & staff cards, 25 Driving licences, 26 Certificates & papers, 31 House keys, 32 Vehicle keys, 33 Access cards & fobs, 41 Backpacks, 42 Handbags, 43 Suitcases & travel bags, 44 Laptop bags, 51 Wallets & purses, 52 Glasses & sunglasses, 53 Watches, 54 Jewellery, 55 Umbrellas, 61 Jackets & coats, 62 Hats, scarves & gloves, 63 Shoes, 64 Other clothing, 71 Books, 72 Notebooks, 73 Pens & stationery, 81 Sports equipment, 82 Bicycles & accessories, 83 Musical instruments, 91 Other items.
