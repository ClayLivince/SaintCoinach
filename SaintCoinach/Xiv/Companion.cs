#nullable enable
using SaintCoinach.Definitions;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class Companion
{
    // Combat stats, strengths, skill and descriptions share the companion's row ID.
    public CompanionTransient? Details =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).CompanionTransient.TryGetRow(RowId, out var row)
            ? row : null;

    public string DisplayPlural => Source.Sheet.Language == Language.Japanese ? Singular.ToString() : Plural.ToString();
    public LocalizedText? Description => Details?.Description;
    public LocalizedText? GuideDescription => Details?.DescriptionEnhanced;
    public LocalizedText? Tooltip => Details?.Tooltip;
    public MinionSkillType? SkillType => Details?.MinionSkillType;

    public byte SpecialActionCost => SkillCost;
    public ushort SpecialActionAngle => SkillAngle;
    public MinionRace? Race => MinionRace;
    public ModelChara? ModelChara => Model;
    public CompanionTransient? CompanionTransient => Details;
    public byte? Attack => Details?.Attack;
    public byte? Defense => Details?.Defense;
    public byte? Speed => Details?.Speed;
    public bool? HasAreaAttack => Details?.HasAreaAttack;
    public bool? StrongVsGate => Details?.StrengthGate;
    public bool? StrongVsShield => Details?.StrengthShield;
    public bool? StrongVsEye => Details?.StrengthEye;
    public bool? StrongVsArcana => Details?.StrengthArcana;
}
