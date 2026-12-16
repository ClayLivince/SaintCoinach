#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class CompanyCraftDraftRow
{
    public IEnumerable<CompanyCraftDraftRow_RequiredItems> Materials =>
        RequiredItems.Where(r => r.Count > 0 && r.RequiredItem != null);

    public IEnumerable<CompanyCraftSequenceRow> UnlockedSequences =>
        Source.Sheet.Source.Game.GetSheet("CompanyCraftSequence", Source.Sheet.Language)
            .LookupAll(RowId, nameof(CompanyCraftSequenceRow.CompanyCraftDraft))
            .Select(v => new CompanyCraftSequenceRow(v)).Where(s => s.ResultItem != null);
}

public sealed record CompanyCraftIngredient(CompanyCraftPartRow Part, int Phase,
    CompanyCraftProcessRow Process, CompanyCraftProcessRow_SupplyItems Request, ItemRow Item);

public sealed partial class CompanyCraftSequenceRow
{
    public AirshipExplorationPartRow? AirshipPart =>
        ResultItem?.AdditionalData.Link is { Sheet.Name: "AirshipExplorationPart" } part ? new(part) : null;
    public SubmarinePartRow? SubmarinePart =>
        ResultItem?.AdditionalData.Link is { Sheet.Name: "SubmarinePart" } part ? new(part) : null;

    public IEnumerable<CompanyCraftPartRow> Parts => CompanyCraftPart.OfType<CompanyCraftPartRow>();

    // Preserve repeated materials in different parts and phases. A single process has no phase number.
    public IEnumerable<CompanyCraftIngredient> Ingredients
    {
        get
        {
            foreach (var part in Parts)
            {
                var processes = part.Processes.ToArray();
                foreach (var (i, process) in processes.Index())
                    foreach (var request in process.Requests)
                        if (request.SupplyItem?.Item is { } item)
                            yield return new(part, processes.Length > 1 ? i + 1 : 0, process, request, item);
            }
        }
    }
}

public sealed partial class CompanyCraftPartRow
{
    public IEnumerable<CompanyCraftProcessRow> Processes => CompanyCraftProcess.OfType<CompanyCraftProcessRow>();
}

public sealed partial class CompanyCraftProcessRow
{
    public IEnumerable<CompanyCraftProcessRow_SupplyItems> Requests =>
        SupplyItems.Where(r => r.SetQuantity > 0 && r.SetsRequired > 0 && r.SupplyItem != null);
}

public sealed partial class CompanyCraftProcessRow_SupplyItems
{
    public uint TotalQuantity => (uint)SetQuantity * SetsRequired;
}
