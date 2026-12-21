#nullable enable
using SaintCoinach.Ex;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class ContentFinderCondition
{
    #region Properties

    public InstanceContent? Instance => Content.Link?.AsRow<InstanceContent>();

    // The duty journal uses the same row ID. The conditional Transient field has a separate meaning.
    public ContentFinderConditionTransient? Details =>
        GameData.Tables.ContentFinderConditionTransient
            .TryGetRow(RowId, out var row) ? row : null;
    public LocalizedText? Description => Details?.Description;
    public byte? PartyCount => ContentMemberType?.PartyCount;
    public bool? AllowAllianceRegistration => ContentMemberType?.AllowAllianceRegistration;

    public byte RequiredClassJobLevel => ClassJobLevelRequired;
    public ushort RequiredItemLevel => ItemLevelRequired;

    #endregion
}
