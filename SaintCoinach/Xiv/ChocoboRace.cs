#nullable enable

namespace SaintCoinach.Xiv;

public sealed partial class ChocoboRace
{
    public override string ToString() => $"{ChocoboRaceRank}: {ChocoboRaceTerritory}";

    public ChocoboRaceRank? Rank => ChocoboRaceRank;
    public ChocoboRaceTerritory? Territory => ChocoboRaceTerritory;
}
