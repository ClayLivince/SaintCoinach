#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class Recipe : IItemSource
{
    #region Properties

    public Item? UnlockItem => SecretRecipeBook?.Item;
    public ClassJob? ClassJob => CraftType?.ClassJob;

    public RecipeRequirements? Requirements => RecipeLevelTable is { } level ? new(
        (long)level.Difficulty * DifficultyFactor / 100,
        (long)level.Quality * QualityFactor / 100,
        (long)level.Durability * DurabilityFactor / 100) { RecipeLevelTable = level } : null;

    public IEnumerable<RecipeMaterial> Materials
    {
        get
        {
            var rules = GameData.Rules;
            var entries = Ingredients;
            var slots = new List<(int Index, Item Item, int Amount, bool Crystal, int Level)>(entries.Count);
            long weight = 0;
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry.Amount == 0 || entry.Item is not { } item) continue;
                var crystal = item.ItemUICategory is { } category &&
                    rules.Lookup("recipeCategories", category.RowId) == "Crystal";
                int level = crystal ? 0 : item.LevelItem?.RowId ?? 0;
                slots.Add((i, item, entry.Amount, crystal, level));
                weight += (long)level * entry.Amount;
            }
            var perLevel = weight == 0 ? 0 : (Requirements?.Quality ?? 0) * (MaterialQualityFactor / 100d) / weight;
            foreach (var slot in slots)
                yield return new(slot.Index, slot.Item, slot.Amount, slot.Crystal, slot.Level * perLevel);
        }
    }
    public IEnumerable<Item> Items { get { if (ItemResult is { } item) yield return item; } }

    public RecipeRequirements? RecipeLevel => Requirements;
    public Item? ResultItem => ItemResult;
    public byte ResultCount => AmountResult;
    public Status? RequiredStatus => StatusRequired;
    public Item? RequiredItem => ItemRequired;

    #endregion
}
