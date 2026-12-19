#nullable enable
using SaintCoinach.Definitions;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class ContentFinderCondition
{
    public InstanceContent? Instance => Content.Link is { Sheet.Name: "InstanceContent" } hit ? new(hit) : null;

    // The duty journal uses the same row ID. The conditional Transient field has a separate meaning.
    public ContentFinderConditionTransient? Details =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).ContentFinderConditionTransient
            .TryGetRow(RowId, out var row) ? row : null;
    public LocalizedText? Description => Details?.Description;
    public byte? PartyCount => ContentMemberType?.PartyCount;
    public bool? AllowAllianceRegistration => ContentMemberType?.AllowAllianceRegistration;

    public byte RequiredClassJobLevel => ClassJobLevelRequired;
    public ushort RequiredItemLevel => ItemLevelRequired;
}
