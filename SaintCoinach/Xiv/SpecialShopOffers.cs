#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv
{
    internal static class LegacyRules
    {
        internal static readonly XivRules Data = XivRules.Load(
            Environment.GetEnvironmentVariable("SAINTCOINACH_DEFINITIONS") ?? AppContext.BaseDirectory);
    }

    internal static class ShopCurrency
    {
        internal static int ResolveLegacy(int shop, int type, int key, Func<int, int> slot)
        {
            var rules = LegacyRules.Data;
            int Currency() => key == rules.Id("tomestoneSlots", "poetics") ? slot(key) : rules.Id("scripItems", key) ?? key;
            return (rules.Lookup("legacyShopOverrides", shop) ?? rules.Lookup("legacyShopKinds", type)) switch
            {
                "currency" => Currency(),
                "mixed" => key <= 3 ? slot(key) : Currency(),
                "limitedMixed" when key < 10 => key <= 3 ? slot(key) : Currency(),
                "gil" when key < 8 => rules.Id("currencyItems", "gil") ?? key,
                "slot" when key < 8 => slot(key),
                _ => key
            };
        }
    }

    public sealed record ShopCost(SpecialShopRow_Listing_Costs Source, int RawId, ItemRow? Item)
    {
        public uint Count => Source.CurrencyCost;
        public byte CostType => Source.CostType;
        public ushort Collectability => Source.CollectabilityCost;
    }

    public sealed record ShopOffer(int Index, SpecialShopRow_Listing Source,
        IReadOnlyList<SpecialShopRow_Listing_Receives> Rewards, IReadOnlyList<ShopCost> Costs);

    public sealed partial class SpecialShopRow
    {
        public IEnumerable<ShopOffer> Offers
        {
            get
            {
                var table = Source.Sheet;
                var game = table.Source.Game;
                var language = table.Language;
                var items = game.Tables.In(language).Item;
                var tomestones = game.Tables.In(language).GetTomestones();
                var listings = Listing;
                for (int index = 0; index < listings.Count; index++)
                {
                    var listing = listings[index];
                    var rewards = listing.Receives.Where(r => r.ReceiveCount > 0 &&
                        DefinedValue.Key(r.Source[nameof(r.Item)].Raw) is > 0).ToArray();
                    if (rewards.Length == 0) continue;
                    var costs = new List<ShopCost>();
                    foreach (var cost in listing.Costs)
                    {
                        if (cost.CurrencyCost == 0 || DefinedValue.Key(cost.Source[nameof(cost.Item)].Raw) is not int key || key == 0)
                            continue;
                        // Interpret each cost independently. Never confuse a new currency key with an Item ID.
                        int? id = game.Rules.Lookup("shopCostKinds", cost.CostType) switch
                        {
                            "item" => key,
                            "tomestone" => tomestones.BySlot(key)?.Item?.RowId,
                            "scrip" => game.Rules.Id("scripItems", key),
                            _ => null
                        };
                        ItemRow? item = null;
                        if (id is > 0) items.TryGetRow(id.Value, out item);
                        costs.Add(new ShopCost(cost, key, item));
                    }
                    yield return new ShopOffer(index, listing, rewards, costs);
                }
            }
        }
    }
}
