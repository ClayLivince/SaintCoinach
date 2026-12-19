#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class SheetCatalog
{
    public TomestoneCurrencies GetTomestones() => new(game, language ?? game.DefaultLanguage);

    public IEnumerable<ENpcBase> FindNpcsWithData(int id) =>
        game.GetSheet("ENpcBase", language).LookupAll(id, nameof(Xiv.ENpcBase.ENpcData))
            .Select(v => new ENpcBase(v));

    // Walk backwards from an event handler through menus. Several paths may lead to the same NPC.
    internal IEnumerable<ENpcBase> ShopNpcs(int id)
    {
        var pending = new Queue<int>();
        var seen = new HashSet<int>();
        var returned = new HashSet<int>();
        pending.Enqueue(id);
        while (pending.TryDequeue(out int handler))
        {
            if (handler <= 0 || !seen.Add(handler)) continue;
            foreach (var npc in FindNpcsWithData(handler))
                if (returned.Add(npc.RowId)) yield return npc;
            foreach (var menu in game.GetSheet("TopicSelect", language).LookupAll(handler, nameof(Xiv.TopicSelect.Shop)))
                pending.Enqueue(menu.RowId);
            foreach (var gate in game.GetSheet("PreHandler", language).LookupAll(handler, nameof(Xiv.PreHandler.Target)))
                pending.Enqueue(gate.RowId);
        }
    }
    public IEnumerable<IItem> GetItems() => Item.Cast<IItem>().Concat(EventItem);
    public IItem? FindItem(int id) => Item.TryGetRow(id, out var item) ? item :
        EventItem.TryGetRow(id, out var special) ? special : null;
    public IEnumerable<IClassJobAction> GetActions() => Action.Cast<IClassJobAction>().Concat(CraftAction);
    public IClassJobAction? FindAction(int id) => Action.TryGetRow(id, out var action) ? action :
        CraftAction.TryGetRow(id, out var craft) ? craft : null;

    internal bool Supports(params string[] sheets) =>
        sheets.All(name => game.CanReadSheet(name, language ?? game.DefaultLanguage));

    /// <summary>Enumerates shop families with compatible layouts on this client.</summary>
    public IEnumerable<IShop> GetShops()
    {
        if (!Supports(nameof(Item))) yield break;
        if (Supports(nameof(GilShop), nameof(GilShopItem))) foreach (var shop in GilShop) yield return shop;
        if (Supports(nameof(GCShop), nameof(GCScripShopCategory), nameof(GCScripShopItem), nameof(GrandCompany)))
            foreach (var shop in GCShop) yield return shop;
        if (Supports(nameof(FccShop))) foreach (var shop in FccShop) yield return shop;
        if (Supports(nameof(DisposalShop), nameof(DisposalShopItem))) foreach (var shop in DisposalShop) yield return shop;
        if (Supports(nameof(SpecialShop))) foreach (var shop in SpecialShop) yield return shop;
    }

    public IEnumerable<ShopExchange> GetShopExchanges() => GetShops().SelectMany(shop => shop.Exchanges);
    public IEnumerable<IHousingItem> GetHousingItems() =>
        HousingFurniture.Cast<IHousingItem>().Concat(HousingYardObject);

    public IReadOnlyList<EquipmentSlot> GetEquipmentSlots() => Xiv.EquipSlotCategory.Slots;

    public ModelResource? GetModelResource(EquipmentSlot slot, Quad key, int? characterType = null) =>
        ModelResource.FromKey(game.Rules, slot, key, characterType);
}
