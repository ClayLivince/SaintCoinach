#nullable enable
using System;
using System.Collections.Generic;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

/// <summary>Estimated stat ceiling, not a guarantee of materia eligibility.</summary>
public sealed record MeldEstimate(int LevelValue, int SlotPermille, int ModifierPercent, int Maximum,
    double Present)
{
    public double Remaining => Math.Max(0, Maximum - Present);
}
