#nullable enable
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class CompanionTransient
{
    public LocalizedText GuideDescription => DescriptionEnhanced;
    public bool StrongVsGate => StrengthGate;
    public bool StrongVsEye => StrengthEye;
    public bool StrongVsShield => StrengthShield;
    public bool StrongVsArcana => StrengthArcana;
    public MinionSkillType? SkillType => MinionSkillType;
}
