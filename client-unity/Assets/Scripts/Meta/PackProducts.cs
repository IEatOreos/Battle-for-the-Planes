// Battle for the Planes - pack products. A product is what sits in your inventory, in the Store and on the
// Packs page; its key is also its art key ("pack/<KEY>", "pack/<KEY>/print", "pack/<KEY>/back"). Most sets have
// one product whose key is the set code itself, so every pack already saved keeps its meaning. A set can have
// more: Aetherdrift has its Play Booster (key DFT, the packs saved before the Collector Booster existed) and its
// Collector Booster (key DFT_COLLECTOR). Both open as eight-card packs of the card set DFT; the engine makes a
// Collector Booster from the set's special versions (borderless, showcase, extended art, etched) with two rares.
using System.Collections.Generic;
using System.Linq;

namespace Planes
{
    public static class PackProducts
    {
        sealed class Product
        {
            public string Key, Set, Label, Variant;
            public bool Collector;
        }

        // Every product beyond "one per set, keyed by the set code", and those sets' own products, in the order
        // they are shown (Play before Collector).
        static readonly Product[] Named =
        {
            new Product { Key = "DFT", Set = "DFT", Label = "Aetherdrift Play Booster", Variant = "Play Booster" },
            new Product { Key = "DFT_COLLECTOR", Set = "DFT", Label = "Aetherdrift Collector Booster", Variant = "Collector Booster", Collector = true },
        };

        static Product Find(string key)
        {
            return string.IsNullOrEmpty(key) ? null : Named.FirstOrDefault(p => p.Key == key);
        }

        /// <summary>The card set a product's packs are opened from (the key itself for a set's only product).</summary>
        public static string SetOf(string key)
        {
            var p = Find(key);
            return p != null ? p.Set : key;
        }

        /// <summary>The products of a set, in the order they are shown: the set code alone for most sets.</summary>
        public static IEnumerable<string> Of(string set)
        {
            if (string.IsNullOrEmpty(set)) return new[] { set };
            var own = Named.Where(p => p.Set == set).Select(p => p.Key).ToList();
            return own.Count > 0 ? (IEnumerable<string>)own : new[] { set };
        }

        /// <summary>Where a product sits among its set's products (0 for the first).</summary>
        public static int Rank(string key)
        {
            var p = Find(key);
            return p == null ? 0 : Named.Where(x => x.Set == p.Set).ToList().IndexOf(p);
        }

        public static bool IsCollector(string key)
        {
            var p = Find(key);
            return p != null && p.Collector;
        }

        /// <summary>A set with more than one product (its packs are named in full everywhere).</summary>
        public static bool HasSeveral(string set)
        {
            return Named.Count(p => p.Set == set) > 1;
        }

        /// <summary>The product's full name ("Aetherdrift Collector Booster"), or setName for a set's only product.</summary>
        public static string Label(string key, string setName)
        {
            var p = Find(key);
            return p != null ? p.Label : setName;
        }

        /// <summary>The product's own kind, without the set ("Play Booster", "Collector Booster"), or null for a
        /// set's only product (its set name is all there is to say).</summary>
        public static string Variant(string key)
        {
            var p = Find(key);
            return p != null ? p.Variant : null;
        }

        /// <summary>Unopened packs of every product of a set.</summary>
        public static int CountOfSet(string set)
        {
            return Of(set).Sum(k => Profile.PackCount(k));
        }
    }
}
