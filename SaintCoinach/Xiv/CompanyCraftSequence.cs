#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class CompanyCraftSequence : IItemSource
{
    public AirshipExplorationPart? AirshipPart =>
        ResultItem?.AdditionalData.Link is { Sheet.Name: "AirshipExplorationPart" } part ? new(part) : null;
    public SubmarinePart? SubmarinePart =>
        ResultItem?.AdditionalData.Link is { Sheet.Name: "SubmarinePart" } part ? new(part) : null;

    public IEnumerable<CompanyCraftPart> Parts => CompanyCraftPart.OfType<CompanyCraftPart>();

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
    public IEnumerable<Item> Items { get { if (ResultItem is { } item) yield return item; } }

    public IEnumerable<CompanyCraftPart> CompanyCraftParts => Parts;
}
