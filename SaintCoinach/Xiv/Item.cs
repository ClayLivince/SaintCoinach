#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;
using SaintCoinach.Graphics;
using SaintCoinach.IO;

namespace SaintCoinach.Xiv;

public sealed partial class Item : IItem
{
    public TimeSpan Cooldown => TimeSpan.FromSeconds(Cooldowns);

    public ConsumableEffect? GetEffect(bool highQuality = false) =>
        highQuality && !CanBeHq ? null : ItemAction?.GetEffect(highQuality);

    /// <summary>Unconditional stats only. Conditional bonuses remain available on Parameters.</summary>
    public IReadOnlyDictionary<int, EquipmentStat> GetEquipmentStats()
    {
        var result = new Dictionary<int, EquipmentStat>();
        var canHq = CanBeHq;
        foreach (var value in Parameters)
        {
            var id = value.Parameter.RowId;
            if (value.Kind is not ("Base" or "Primary" or "Hq")) continue;
            var delta = value.Kind == "Hq";
            if (delta && !canHq) continue;
            result.TryGetValue(id, out var old);
            result[id] = new(value.Parameter, (old?.Normal ?? 0) + (delta ? 0 : value.Amount),
                (old?.HighQuality ?? 0) + value.Amount);
        }
        return result;
    }

    public MeldEstimate? EstimateMeld(int parameterId, bool highQuality = false)
    {
        if (highQuality && !CanBeHq) return null;
        var game = Source.Sheet.Source.Game;
        var rules = game.Rules;
        if (rules.Lookup("itemLevelFields", parameterId) is not { } levelField ||
            EquipSlotCategory is not { } slot || rules.Lookup("slotFactors", slot.RowId) is not { } factorField ||
            LevelItem is not { } level ||
            !game.Tables.In(Source.Sheet.Language).BaseParam.TryGetRow(parameterId, out var parameter)) return null;

        static int? Read(TypedRecord row, string name) =>
            row.Source.Sheet.Binding.Fields.ContainsKey(name) ? DefinedValue.Key(row.Source[name].Raw) : null;
        var role = BaseParamModifier;
        var modifiers = parameter.MeldParam;
        if (role >= modifiers.Count || Read(level, levelField) is not int basis ||
            Read(parameter, factorField) is not int factor) return null;
        int modifier = modifiers[role];
        var maximum = (int)Math.Round((decimal)basis * factor * modifier / 100000m, MidpointRounding.AwayFromZero);
        var stat = GetEquipmentStats().GetValueOrDefault(parameterId);
        return new(basis, factor, modifier, maximum, (highQuality ? stat?.HighQuality : stat?.Normal) ?? 0);
    }

    public bool IsDyeable => DyeCount > 0;
    public bool IsAetherialReducible => AetherialReduce > 0;
    public bool IsMaterializable => MaterializeType > 0;
    public uint ExpertDeliverySeals => Rarity > 1 && PriceLow > 0 && LevelItem is { } level &&
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GCSupplyDutyReward.TryGetRow(level.RowId, out var reward)
        ? reward.SealsExpertDelivery : 0;

    public IEnumerable<ItemParameter> Parameters
    {
        get
        {
            var game = Source.Sheet.Source.Game;
            var sheet = game.Tables.In(Source.Sheet.Language).BaseParam;
            foreach (var (columnName, amount) in new (string, double)[] {
                (nameof(DamagePhys), DamagePhys), (nameof(DamageMag), DamageMag), (nameof(Delayms), Delayms / 1000d),
                (nameof(BlockRate), BlockRate), (nameof(Block), Block),
                (nameof(DefensePhys), DefensePhys), (nameof(DefenseMag), DefenseMag) })
                if (amount != 0 && game.Rules.Id("primaryParams", columnName) is int id && sheet.TryGetRow(id, out var primary))
                    yield return new(primary, amount, "Primary", null);

            var normal = BaseParams;
            for (var i = 0; i < normal.Count; i++)
                if (normal[i].BaseParam is { } parameter)
                    yield return new(parameter, normal[i].Value, "Base", i);

            var bonus = BaseParams2;
            var kind = DefinedValue.Key(Source[nameof(ItemSpecialBonus)].Raw) is int key
                ? game.Rules.Lookup("bonusKinds", key) : null;
            for (var i = 0; i < bonus.Count; i++)
                if (bonus[i].Special is { } special)
                    yield return new(special, bonus[i].ValueSpecial, kind, i);
        }
    }

    public string? ItemKind => Source.Sheet.Source.Game.Rules.Lookup("itemKinds", ItemUICategory?.RowId ?? 0);
    public int? ModelCharacterType => DefinedValue.Key(Source[nameof(EquipRestriction)].Raw) is int restriction
        ? Source.Sheet.Source.Game.Rules.Id("equipModels", restriction) : null;

    public ModelResource? GetModelResource(EquipmentSlot slot, int? characterType = null, bool secondary = false)
    {
        var key = secondary ? ModelSub : ModelMain;
        if (key.Value1 <= 0 || EquipSlotCategory is not { } category || category.SlotValue(slot) <= 0) return null;
        return ModelResource.FromKey(Source.Sheet.Source.Game.Rules, slot, key, characterType ?? ModelCharacterType);
    }

    public ResolvedModel? OpenModel(EquipmentSlot slot, int? characterType = null, bool secondary = false)
    {
        var packs = Source.Sheet.Source.Excel.PackCollection;
        int body = characterType ?? ModelCharacterType ?? 0;
        var visited = new HashSet<int>();
        while (visited.Add(body) && GetModelResource(slot, body, secondary) is { } resource)
        {
            if (packs.FileExists(resource.ModelPath)) return resource.Open(packs);
            if (slot is EquipmentSlot.MainHand or EquipmentSlot.OffHand ||
                ModelResource.NextBody(packs,Source.Sheet.Source.Game.Rules,body) is not int next) break;
            body = next;
        }
        return null;
    }

    public Item? RepairItem => ItemRepair?.Item;
    public IEnumerable<ItemParameter> SecondaryParameters => Parameters.Where(p => p.Kind != "Primary");

    public IEnumerable<Recipe> RecipesAsMaterial =>
        RecipeRows(nameof(Recipe.Ingredients) + "[]." + nameof(Recipe_Ingredients.Item))
            .Where(r => r.Materials.Any(m => !m.IsCrystal && m.Item.RowId == RowId));

    public IEnumerable<Recipe> RecipesAsResult => RecipeRows(nameof(Recipe.ItemResult));

    private IEnumerable<Recipe> RecipeRows(string field)
    {
        var game = Source.Sheet.Source.Game;
        var language = Source.Sheet.Language;
        if (!game.CanReadSheet(nameof(Recipe), language)) yield break;
        foreach (var row in game.GetSheet(nameof(Recipe), language).LookupAll(RowId, field))
            yield return new Recipe(row);
    }

    private ItemRelations Relations => Source.Sheet.Source.Game.Relations(Source.Sheet.Language);
    public IEnumerable<ShopExchange> AsShopItems
    {
        get { foreach (var e in Relations.Shops.Value.Rewards[RowId]) yield return e; }
    }
    public IEnumerable<ShopExchange> AsShopPayment
    {
        get { foreach (var e in Relations.Shops.Value.Costs[RowId]) yield return e; }
    }

    public IEnumerable<IItemSource> Sources
    {
        get
        {
            foreach (var recipe in RecipesAsResult) yield return recipe;
            foreach (var shop in AsShopItems.Select(e => e.Shop).DistinctBy(s => (s.GetType(), s.RowId)))
                yield return shop;
            foreach (var source in Relations.Other.Value[RowId]) yield return source;
        }
    }

    public ItemLevel? ItemLevel => LevelItem;
    public uint Bid => PriceLow;
    public uint Ask => PriceMid;
    public bool IsConvertable => IsMaterializable;
    public bool IsGlamourous => IsGlamorous;
    public ClassJob? RepairClassJob => ClassJobRepair;
    public byte EquipmentLevel => LevelEquip;
    public byte FreeMateriaSlots => MateriaSlotCount;
    public Quad PrimaryModelKey => ModelMain;
    public Quad SecondaryModelKey => ModelSub;
    public ushort PhysicalDefense => DefensePhys;
    public ushort MagicDefense => DefenseMag;
    public ushort BlockStrength => Block;
    public ushort PhysicalDamage => DamagePhys;
    public ushort MagicDamage => DamageMag;
    public IEnumerable<ItemParameter> AllParameters => Parameters;
    public TimeSpan Delay => TimeSpan.FromMilliseconds(Delayms);
    public IEnumerable<ItemParameter> PrimaryParameters => Parameters.Where(p => p.Kind == "Primary");

    public MateriaDetails? MateriaDetails
    {
        get
        {
            var game = Source.Sheet.Source.Game;
            var language = Source.Sheet.Language;
            if (RowId <= 0 || !game.CanReadSheet(nameof(Materia), language)) return null;
            foreach (var row in game.GetSheet(nameof(Materia), language).LookupAll(RowId, nameof(Materia.Item)))
            {
                var materia = new Materia(row);
                foreach (var grade in materia.Grades)
                    if (grade.Item.RowId == RowId) return new(materia, grade);
            }
            return null;
        }
    }

    public BaseParam? BaseParam => MateriaDetails?.BaseParam;
    public int Tier => MateriaDetails?.Tier ?? -1;
    public int Value => MateriaDetails?.Value ?? 0;
}
