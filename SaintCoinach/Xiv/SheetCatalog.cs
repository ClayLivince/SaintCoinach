#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class SheetCatalog
{
    private readonly ExCollection data;
    private readonly System.Lazy<ItemRelations> relations;

    internal SheetCatalog(ExCollection data)
    {
        this.data = data;
        relations = new(() => new ItemRelations(this));
    }

    internal ItemRelations Relations
    {
        get
        {
            data.EnsureOpen();
            return relations.Value;
        }
    }

    public SheetCatalog In(Language language) => data.In(language).Tables;

    public TomestoneCurrencies GetTomestones() => new(data);

    public IEnumerable<ENpcBase> FindNpcsWithData(int id) =>
        data.GetSheet<ENpcBase>().LookupAll(id, nameof(Xiv.ENpcBase.ENpcData));

    // Walk backwards from an event handler through menus. Several paths may lead to the same NPC.
    internal IEnumerable<ENpcBase> ShopNpcs(int id)
    {
        var pending = new Queue<int>();
        var seen = new HashSet<int>();
        var returned = new HashSet<int>();
        pending.Enqueue(id);
        while (pending.TryDequeue(out int handler))
        {
            if (handler <= 0 || !seen.Add(handler))
                continue;
            foreach (var npc in FindNpcsWithData(handler))
                if (returned.Add(npc.RowId))
                    yield return npc;
            foreach (
                var menu in data.GetSheet<TopicSelect>()
                    .LookupAll(handler, nameof(Xiv.TopicSelect.Shop))
            )
                pending.Enqueue(menu.RowId);
            foreach (
                var gate in data.GetSheet<PreHandler>()
                    .LookupAll(handler, nameof(Xiv.PreHandler.Target))
            )
                pending.Enqueue(gate.RowId);
        }
    }

    public IEnumerable<IItem> GetItems() => Item.Cast<IItem>().Concat(EventItem);

    public IItem? FindItem(int id) =>
        Item.TryGetRow(id, out var item) ? item
        : EventItem.TryGetRow(id, out var special) ? special
        : null;

    public IEnumerable<IClassJobAction> GetActions() =>
        Action.Cast<IClassJobAction>().Concat(CraftAction);

    public IClassJobAction? FindAction(int id) =>
        Action.TryGetRow(id, out var action) ? action
        : CraftAction.TryGetRow(id, out var craft) ? craft
        : null;

    internal bool Supports<T>()
        where T : TypedRecord, ISheetType<T> => data.CanReadSheet<T>();

    /// <summary>Enumerates shop families with compatible layouts on this client.</summary>
    public IEnumerable<IShop> GetShops()
    {
        if (!Supports<Item>())
            yield break;
        if (Supports<GilShop>() && Supports<GilShopItem>())
            foreach (var shop in GilShop)
                yield return shop;
        if (
            Supports<GCShop>()
            && Supports<GCScripShopCategory>()
            && Supports<GCScripShopItem>()
            && Supports<GrandCompany>()
        )
            foreach (var shop in GCShop)
                yield return shop;
        if (Supports<FccShop>())
            foreach (var shop in FccShop)
                yield return shop;
        if (Supports<DisposalShop>() && Supports<DisposalShopItem>())
            foreach (var shop in DisposalShop)
                yield return shop;
        if (Supports<SpecialShop>())
            foreach (var shop in SpecialShop)
                yield return shop;
    }

    public IEnumerable<ShopExchange> GetShopExchanges() =>
        GetShops().SelectMany(shop => shop.Exchanges);

    public IEnumerable<IHousingItem> GetHousingItems() =>
        HousingFurniture.Cast<IHousingItem>().Concat(HousingYardObject);

    public IReadOnlyList<EquipmentSlot> GetEquipmentSlots() => Xiv.EquipSlotCategory.Slots;

    public ModelResource? GetModelResource(
        EquipmentSlot slot,
        Quad key,
        int? characterType = null
    ) => ModelResource.FromKey(data.Rules, slot, key, characterType);
}
