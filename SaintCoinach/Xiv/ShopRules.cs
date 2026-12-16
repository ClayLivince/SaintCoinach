#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class SheetCatalog
{
    public IEnumerable<ENpcBaseRow> FindNpcsWithData(int id) =>
        game.GetSheet("ENpcBase", language).LookupAll(id, nameof(ENpcBaseRow.ENpcData))
            .Select(v => new ENpcBaseRow(v));

    // Walk backwards from an event handler through menus. Several paths may lead to the same NPC.
    internal IEnumerable<ENpcBaseRow> ShopNpcs(int id)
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
            foreach (var menu in game.GetSheet("TopicSelect", language).LookupAll(handler, nameof(TopicSelectRow.Shop)))
                pending.Enqueue(menu.RowId);
            foreach (var gate in game.GetSheet("PreHandler", language).LookupAll(handler, nameof(PreHandlerRow.Target)))
                pending.Enqueue(gate.RowId);
        }
    }
}

public sealed partial class ENpcResidentRow
{
    public ENpcBaseRow? Npc =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).ENpcBase.TryGetRow(RowId, out var row) ? row : null;
}

public sealed partial class ENpcBaseRow
{
    public IEnumerable<LevelRow> Locations => LevelRow.ForObject(Source);
    public ENpcResidentRow? Resident =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).ENpcResident.TryGetRow(RowId, out var row) ? row : null;
}

public sealed partial class GilShopItemRow
{
    public uint? Price => Item?.PriceMid;
}

public sealed partial class GrandCompanyRow
{
    public ItemRow? SealItem => Source.Sheet.Source.Game.Rules.Id("companySeals", RowId) is int id &&
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).Item.TryGetRow(id, out var item) ? item : null;
}

public sealed partial class GCScripShopCategoryRow
{
    public IEnumerable<GCScripShopItemRow> Offers =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GCScripShopItem.GetOrEmpty(RowId)
            .Where(o => o.Item != null).OrderBy(o => o.SortKey);
}

public sealed partial class GilShopRow
{
    private SheetCatalog ShopTables => Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language);
    public IEnumerable<ENpcBaseRow> Vendors => ShopTables.ShopNpcs(RowId);
    public IEnumerable<GilShopItemRow> Offers => ShopTables.GilShopItem.GetOrEmpty(RowId).Where(o => o.Item != null);
    public ItemRow? Currency => Source.Sheet.Source.Game.Rules.Id("currencyItems", "gil") is int id &&
        ShopTables.Item.TryGetRow(id, out var item) ? item : null;
}

public sealed partial class DisposalShopRow
{
    private SheetCatalog ShopTables => Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language);
    public IEnumerable<ENpcBaseRow> Vendors => ShopTables.ShopNpcs(RowId);
    public IEnumerable<DisposalShopItemRow> Offers =>
        ShopTables.DisposalShopItem.GetOrEmpty(RowId).Where(o => o.ItemReceived != null);
}

public sealed partial class FccShopRow
{
    private SheetCatalog ShopTables => Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language);
    public IEnumerable<ENpcBaseRow> Vendors => ShopTables.ShopNpcs(RowId);
    public IEnumerable<FccShopRow_ItemData> Offers => ItemData.Where(o => o.Item != null);
    public ItemRow? CreditDisplayProxy => Source.Sheet.Source.Game.Rules.Id("currencyItems", "companyCreditProxy") is int id &&
        ShopTables.Item.TryGetRow(id, out var item) ? item : null;
}

public sealed partial class GCShopRow
{
    private SheetCatalog ShopTables => Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language);
    public IEnumerable<ENpcBaseRow> Vendors => ShopTables.ShopNpcs(RowId);
    public IEnumerable<GCScripShopCategoryRow> Categories => GrandCompany is { } company
        ? Source.Sheet.Source.Game.GetSheet("GCScripShopCategory", Source.Sheet.Language)
            .LookupAll(company.RowId, nameof(GCScripShopCategoryRow.GrandCompany))
            .Select(v => new GCScripShopCategoryRow(v)) : [];
    public IEnumerable<GCScripShopItemRow> Offers => Categories.SelectMany(c => c.Offers);
}

public sealed partial class SpecialShopRow
{
    private SheetCatalog ShopTables => Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language);
    public IEnumerable<ENpcBaseRow> Vendors => ShopTables.ShopNpcs(RowId);
}
