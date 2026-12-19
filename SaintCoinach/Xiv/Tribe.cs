#nullable enable
using System.Collections.Generic;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class Tribe
{
    public int? MaleModelTypeKey => Source.Sheet.Source.Game.Rules.Id("tribeMale", RowId);
    public int? FemaleModelTypeKey => Source.Sheet.Source.Game.Rules.Id("tribeFemale", RowId);

    public sbyte StrengthBonus => STR;
    public sbyte VitalityBonus => VIT;
    public sbyte DexterityBonus => DEX;
    public sbyte IntelligenceBonus => INT;
    public sbyte MindBonus => MND;
    public sbyte PietyBonus => PIE;
}
