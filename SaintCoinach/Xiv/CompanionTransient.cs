#nullable enable
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class CompanionTransient
{
    #region Properties

    public LocalizedText GuideDescription => DescriptionEnhanced;
    public bool StrongVsGate => StrengthGate;
    public bool StrongVsEye => StrengthEye;
    public bool StrongVsShield => StrengthShield;
    public bool StrongVsArcana => StrengthArcana;
    public MinionSkillType? SkillType => MinionSkillType;

    #endregion
}
