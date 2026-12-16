#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed record RecipeRequirements(long Difficulty, long Quality, long Durability);
public sealed record RecipeMaterial(int Index, ItemRow Item, int Amount, bool IsCrystal, double QualityPerItem);

public sealed partial class CraftTypeRow
{
    public ClassJobRow? ClassJob
    {
        get
        {
            var game = Source.Sheet.Source.Game;
            return game.Rules.Id("craftJobs", RowId) is int job &&
                game.Tables.In(Source.Sheet.Language).ClassJob.TryGetRow(job, out var row) ? row : null;
        }
    }
}

public sealed partial class RecipeRow
{
    public ItemRow? UnlockItem => SecretRecipeBook?.Item;
    public ClassJobRow? ClassJob => CraftType?.ClassJob;

    public RecipeRequirements? Requirements => RecipeLevelTable is { } level ? new(
        (long)level.Difficulty * DifficultyFactor / 100,
        (long)level.Quality * QualityFactor / 100,
        (long)level.Durability * DurabilityFactor / 100) : null;

    public IEnumerable<RecipeMaterial> Materials
    {
        get
        {
            var rules = Source.Sheet.Source.Game.Rules;
            var entries = Ingredients;
            var slots = new List<(int Index, ItemRow Item, int Amount, bool Crystal, int Level)>(entries.Count);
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
}
