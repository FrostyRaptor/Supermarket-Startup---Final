# Order Products (JSON)

`OrderProducts.json` is loaded by the order system as a `TextAsset` (WebGL-safe, no runtime file I/O). The Orders tab pulls the list of purchasable products from this file.

This file defines **products that can be ordered directly** (e.g. General/Alcohol shelf goods and raw/input products used by production sections).

The Inventory tab is **not** driven by this file. Inventory continues to reflect what is currently inside the store (storage/shelf/finished stock).

## File format

```json
{
  "products": [
    {
      "id": "milk",
      "name": "Milk",
      "section": "General",
      "orderPrice": 12.0,
      "sellPrice": 22.0,
      "baseDailyDemand": 16.0,
      "requiresLicense": false
    },
    {
      "id": "beer",
      "name": "Beer",
      "section": "Alcohol",
      "orderPrice": 18.0,
      "sellPrice": 38.0,
      "baseDailyDemand": 12.0,
      "requiresLicense": true
    }
  ]
}
```

## Product fields

- `id` (string, required): unique stable product key used by orders, inventory, sales, and saves. Keep stable once used.
- `name` (string, required): display name shown in the Orders UI.
- `section` (string, required): product section. **Allowed values:** `General`, `Alcohol`, `Butcher`, `Bakery`, `Deli`. (Butcher/Bakery/Deli entries are intended for raw/input products that are ordered but not sold directly.)
- `orderPrice` (number, required): cost paid by the player when ordering one unit.
- `sellPrice` (number, required): price customers pay when one unit is sold.
- `baseDailyDemand` (number, recommended): baseline daily demand used for order suggestions/demand planning. Use `0` or omit only for products that should not generate demand.
- `requiresLicense` (bool, optional): when `true`, the product can only be ordered/sold when the liquor license requirement is satisfied (used for Alcohol).

## Rules / notes

- Orderable products in this file are currently limited to `General` and `Alcohol` shelf products, plus raw/input products for production sections (e.g. Butcher/Bakery/Deli) when they need to be ordered directly. Use `baseDailyDemand: 0` and `sellPrice: 0` for raw products that are not sold to customers.
- Keep `id` values unique and stable. Changing an ID breaks existing saved stock/deliveries that reference the old ID.
- `orderPrice` and `sellPrice` are per-unit values.
- The order system should validate entries before using them (missing `id`/`name`, invalid section, or negative prices should be skipped with a warning).
- Add/remove orderable products by editing `Assets/Resources/OrderProducts.json`. Unity will reload the TextAsset.

## Relationship to other systems

- **Orders tab / `OrderManager`:** source of orderable product data (General + Alcohol).
- **Inventory tab / `Inventory`:** shows current store stock across products; unaffected by this file.
- **Butcher/Bakery/Deli:** continue to use raw/final product definitions in the main product catalog/config for in-store production, not this order-products JSON.
