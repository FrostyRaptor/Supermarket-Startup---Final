using System.Collections.Generic;
using UnityEngine;
using Supermarket.Config;
using Supermarket.Core;
using Supermarket.Economy;
using Supermarket.Progression;

namespace Supermarket.Products
{
    /// <summary>
    /// Purchase orders. Suggestions are slightly above projected demand; the
    /// player always has final say over the ordered quantity.
    /// Orderable products are loaded from OrderProducts.json (General/Alcohol only).
    /// </summary>
    public class OrderManager : MonoBehaviour
    {
        public GameConfig config;
        public ProductCatalog catalog;
        public Inventory inventory;
        public Economy.Economy economy;
        public Customers.SalesProcessor sales;
        public ProgressionManager progression;
        public GameClock clock;
        public NotificationCenter notices;

        [Header("Order Products (JSON)")]
        [Tooltip("JSON TextAsset defining directly orderable products (General/Alcohol). Falls back to Resources/OrderProducts.")]
        public TextAsset orderProductsJson;

        readonly List<ProductInfo> _orderableProducts = new List<ProductInfo>();
        bool _orderProductsLoaded;

        /// <summary>Directly orderable products (General/Alcohol) loaded from JSON.</summary>
        public IReadOnlyList<ProductInfo> OrderableProducts
        {
            get
            {
                EnsureOrderProductsLoaded();
                return _orderableProducts;
            }
        }

        /// <summary>
        /// Extension point for future storage/equipment gating. Return false to
        /// gray out a product and prevent it from being ordered.
        /// </summary>
        public System.Func<ProductInfo, bool> ProductOrderGate = delegate { return true; };

        void Awake()
        {
            EnsureOrderProductsLoaded();
        }

        /// <summary>Reloads orderable products from JSON (useful for tests/editor refresh).</summary>
        public void ReloadOrderProducts()
        {
            _orderProductsLoaded = false;
            _orderableProducts.Clear();
            EnsureOrderProductsLoaded();
        }

        void EnsureOrderProductsLoaded()
        {
            if (_orderProductsLoaded) return;

            List<ProductInfo> loaded = null;
            bool hasJsonSource = orderProductsJson != null && !string.IsNullOrWhiteSpace(orderProductsJson.text);
            if (hasJsonSource)
                loaded = OrderProductLoader.LoadFromJson(orderProductsJson.text);
            if (loaded == null || loaded.Count == 0)
            {
                TextAsset resource = Resources.Load<TextAsset>(OrderProductLoader.ResourceName);
                if (resource != null && !string.IsNullOrWhiteSpace(resource.text))
                {
                    loaded = OrderProductLoader.LoadFromJson(resource.text);
                    hasJsonSource = true;
                }
            }

            // Fallback for tests/legacy setups: use General/Alcohol shelf products from catalog.
            if ((loaded == null || loaded.Count == 0) && catalog != null && catalog.products != null)
            {
                loaded = new List<ProductInfo>();
                for (int i = 0; i < catalog.products.Count; i++)
                {
                    ProductInfo p = catalog.products[i];
                    if (p == null) continue;
                    if (p.kind != ProductKind.Shelf) continue;
                    if (p.section != StoreSectionType.General && p.section != StoreSectionType.Alcohol) continue;
                    loaded.Add(CloneProduct(p));
                }
                _orderProductsLoaded = true; // catalog fallback is authoritative for this configuration
            }
            else if (loaded != null && loaded.Count > 0)
            {
                _orderProductsLoaded = true;
            }
            else
            {
                // No JSON and no catalog yet (common in tests where catalog is assigned after Awake).
                // Leave unloaded so we can retry once catalog/data becomes available.
                if (catalog != null || hasJsonSource) _orderProductsLoaded = true;
                loaded = new List<ProductInfo>();
            }

            _orderableProducts.Clear();
            for (int i = 0; i < loaded.Count; i++)
            {
                ProductInfo p = loaded[i];
                if (p == null || string.IsNullOrEmpty(p.id)) continue;
                _orderableProducts.Add(p);
            }

            if (_orderableProducts.Count > 0)
                SyncOrderProductsToCatalog();
        }

        void SyncOrderProductsToCatalog()
        {
            if (catalog == null) return;
            if (catalog.products == null) catalog.products = new List<ProductInfo>();
            for (int i = 0; i < _orderableProducts.Count; i++)
            {
                ProductInfo source = _orderableProducts[i];
                if (source == null || string.IsNullOrEmpty(source.id)) continue;
                // Only add products the catalog doesn't know yet (e.g. new
                // JSON-only products). Existing entries are authored assets
                // and must never be mutated at runtime — doing so persisted
                // into the Editor session and silently re-kinded products.
                if (catalog.Get(source.id) == null)
                    catalog.products.Add(CloneProduct(source));
            }
        }

        static ProductInfo CloneProduct(ProductInfo source)
        {
            return new ProductInfo
            {
                id = source.id,
                displayName = source.displayName,
                section = source.section,
                kind = source.kind,
                unitCost = source.unitCost,
                salePrice = source.salePrice,
                baseDailyDemand = source.baseDailyDemand,
                inputProductId = source.inputProductId,
                inputUnits = source.inputUnits,
                requiresLicense = source.requiresLicense
            };
        }

        ProductInfo GetOrderableProduct(string productId)
        {
            EnsureOrderProductsLoaded();
            if (string.IsNullOrEmpty(productId)) return null;
            for (int i = 0; i < _orderableProducts.Count; i++)
            {
                ProductInfo p = _orderableProducts[i];
                if (p != null && p.id == productId) return p;
            }
            // Fallback keeps existing behavior if JSON is unavailable.
            return catalog == null ? null : catalog.Get(productId);
        }

        /// <summary>Rules-based check for whether a catalog product may be ordered.</summary>
        public bool CanOrderProduct(ProductInfo product)
        {
            if (product == null) return false;
            if (product.requiresLicense && progression != null && !progression.CanSellAlcohol) return false;
            return ProductOrderGate == null || ProductOrderGate(product);
        }

        public int SuggestQuantity(string productId)
        {
            EnsureOrderProductsLoaded();
            ProductInfo p = GetOrderableProduct(productId);
            if (p == null || inventory == null || !CanOrderProduct(p)) return 0;

            int nextDay = clock == null ? 1 : clock.BusinessDay + 1;
            float factor = config == null ? 1.12f : Mathf.Max(1f, config.suggestionFactor);

            // Ingredients have no demand of their own; derive it from the finished
            // goods that consume them (demand shortfall x units per recipe).
            if (catalog != null && catalog.IsIngredient(productId))
            {
                int needed = 0;
                for (int i = 0; i < catalog.products.Count; i++)
                {
                    ProductInfo finished = catalog.products[i];
                    if (finished == null || finished.kind != ProductKind.Finished) continue;
                    if (finished.inputProductId != productId) continue;

                    int demand = sales == null
                        ? Mathf.RoundToInt(finished.baseDailyDemand)
                        : sales.EstimateDemand(finished.id, nextDay);
                    int onHand = inventory.FinishedCount(finished.id);
                    int shortfall = Mathf.Max(0, demand - onHand);
                    needed += shortfall * Mathf.Max(1, finished.inputUnits);
                }

                int ingredientTarget = Mathf.CeilToInt(needed * factor);
                return Mathf.Max(0, ingredientTarget - inventory.TotalOnHand(productId));
            }

            int expectedDemand = sales == null ? Mathf.RoundToInt(p.baseDailyDemand) : sales.EstimateDemand(productId, nextDay);
            int target = Mathf.CeilToInt(expectedDemand * factor);
            return Mathf.Max(0, target - inventory.TotalOnHand(productId));
        }

        public int OrderCost(string productId, int quantity)
        {
            ProductInfo p = GetOrderableProduct(productId);
            if (p == null || quantity <= 0) return 0;
            return Mathf.CeilToInt(p.unitCost * quantity);
        }

        public bool TryPlaceOrder(string productId, int quantity)
        {
            ProductInfo p = GetOrderableProduct(productId);
            if (p == null || quantity <= 0 || inventory == null || economy == null || !CanOrderProduct(p)) return false;
            int cost = OrderCost(productId, quantity);
            if (!economy.CanAfford(cost))
            {
                if (notices != null) notices.Notify("Not enough money for that order.", NoticeKind.Warning);
                return false;
            }

            int balanceBefore = economy.Balance;
            economy.RecordOrderSpend(cost);
            if (cost > 0 && economy.Balance == balanceBefore)
            {
                if (notices != null) notices.Notify("Not enough money for that order.", NoticeKind.Warning);
                return false;
            }

            int arrival = clock == null ? 1 : clock.BusinessDay + 1;
            inventory.ScheduleDelivery(productId, quantity, arrival);
            if (notices != null) notices.Notify("Ordered " + quantity + " x " + p.displayName + " for delivery tomorrow.", NoticeKind.Success);
            return true;
        }
    }
}
