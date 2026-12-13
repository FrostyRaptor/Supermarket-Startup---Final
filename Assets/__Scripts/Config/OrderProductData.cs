using System;
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket.Config
{
    /// <summary>
    /// JSON DTO for one directly-orderable product (General or Alcohol).
    /// </summary>
    [Serializable]
    public class OrderProductRecord
    {
        public string id;
        public string name;
        public string section;
        public float orderPrice;
        public float sellPrice;
        public float baseDailyDemand;
        public bool requiresLicense;
    }

    /// <summary>
    /// JSON DTO for Assets/Resources/OrderProducts.json.
    /// </summary>
    [Serializable]
    public class OrderProductFile
    {
        public List<OrderProductRecord> products = new List<OrderProductRecord>();
    }

    /// <summary>
    /// Loads and validates order-product JSON. WebGL-safe (TextAsset/JsonUtility only).
    /// </summary>
    public static class OrderProductLoader
    {
        public const string ResourceName = "OrderProducts";

        public static List<ProductInfo> LoadFromJson(string json)
        {
            List<ProductInfo> result = new List<ProductInfo>();
            if (string.IsNullOrWhiteSpace(json))
            {
                Debug.LogWarning("OrderProducts JSON is empty.");
                return result;
            }

            OrderProductFile file;
            try
            {
                file = JsonUtility.FromJson<OrderProductFile>(json);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Could not parse OrderProducts JSON: " + e.Message);
                return result;
            }

            if (file == null || file.products == null)
            {
                Debug.LogWarning("OrderProducts JSON did not contain a products list.");
                return result;
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < file.products.Count; i++)
            {
                OrderProductRecord record = file.products[i];
                ProductInfo product = ToProductInfo(record, i, seen);
                if (product != null) result.Add(product);
            }

            return result;
        }

        public static List<ProductInfo> LoadFromResource()
        {
            TextAsset asset = Resources.Load<TextAsset>(ResourceName);
            if (asset == null)
            {
                Debug.LogWarning("OrderProducts resource '" + ResourceName + "' was not found.");
                return new List<ProductInfo>();
            }
            return LoadFromJson(asset.text);
        }

        static ProductInfo ToProductInfo(OrderProductRecord record, int index, HashSet<string> seen)
        {
            if (record == null)
            {
                Debug.LogWarning("OrderProducts entry " + index + " is null and was skipped.");
                return null;
            }

            string id = (record.id ?? string.Empty).Trim();
            string name = (record.name ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(id))
            {
                Debug.LogWarning("OrderProducts entry " + index + " is missing an id and was skipped.");
                return null;
            }
            if (string.IsNullOrEmpty(name))
            {
                Debug.LogWarning("OrderProducts entry '" + id + "' is missing a name and was skipped.");
                return null;
            }
            if (!seen.Add(id))
            {
                Debug.LogWarning("OrderProducts entry '" + id + "' is a duplicate id and was skipped.");
                return null;
            }

            StoreSectionType section;
            if (!TryParseSection(record.section, out section))
            {
                Debug.LogWarning("OrderProducts entry '" + id + "' has invalid section '" + record.section + "' and was skipped. Allowed: General, Alcohol, Butcher, Bakery, Deli.");
                return null;
            }
            if (section != StoreSectionType.General && section != StoreSectionType.Alcohol
                && section != StoreSectionType.Butcher && section != StoreSectionType.Bakery && section != StoreSectionType.Deli)
            {
                Debug.LogWarning("OrderProducts entry '" + id + "' uses unsupported section '" + section + "' and was skipped.");
                return null;
            }
            // OrderProducts.json is the source for directly-orderable products.
            // General/Alcohol are shelf goods; Butcher/Bakery/Deli entries are raw inputs.
            if (record.orderPrice < 0f || record.sellPrice < 0f)
            {
                Debug.LogWarning("OrderProducts entry '" + id + "' has a negative price and was skipped.");
                return null;
            }

            return new ProductInfo
            {
                id = id,
                displayName = name,
                section = section,
                kind = ProductKind.Shelf,
                unitCost = record.orderPrice,
                salePrice = record.sellPrice,
                baseDailyDemand = Mathf.Max(0f, record.baseDailyDemand),
                requiresLicense = record.requiresLicense || section == StoreSectionType.Alcohol
            };
        }

        static bool TryParseSection(string value, out StoreSectionType section)
        {
            section = StoreSectionType.General;
            if (string.IsNullOrWhiteSpace(value)) return false;
            string normalized = value.Trim();
            for (int i = 0; i < SectionNames.Length; i++)
            {
                if (string.Equals(normalized, SectionNames[i], StringComparison.OrdinalIgnoreCase))
                {
                    section = SectionValues[i];
                    return true;
                }
            }
            return false;
        }

        static readonly string[] SectionNames = { "General", "Storage", "Butcher", "Bakery", "Deli", "Checkout", "Alcohol" };
        static readonly StoreSectionType[] SectionValues =
        {
            StoreSectionType.General,
            StoreSectionType.Storage,
            StoreSectionType.Butcher,
            StoreSectionType.Bakery,
            StoreSectionType.Deli,
            StoreSectionType.Checkout,
            StoreSectionType.Alcohol
        };
    }
}
