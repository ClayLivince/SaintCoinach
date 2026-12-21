#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class Tribe
{
    #region Properties

    public int? MaleModelTypeKey => GameData.Rules.Id("tribeMale", RowId);
    public int? FemaleModelTypeKey => GameData.Rules.Id("tribeFemale", RowId);

    public sbyte StrengthBonus => STR;
    public sbyte VitalityBonus => VIT;
    public sbyte DexterityBonus => DEX;
    public sbyte IntelligenceBonus => INT;
    public sbyte MindBonus => MND;
    public sbyte PietyBonus => PIE;

    #endregion
}
