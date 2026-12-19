#nullable enable
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class GrandCompanyRank
{
    public uint MaximumSeals => MaxSeals;
    public IconReference? MaelstromIcon => IconMaelstrom;
    public IconReference? SerpentsIcon => IconSerpents;
    public IconReference? FlamesIcon => IconFlames;
    public Quest? MaelstromQuest => QuestMaelstrom;
    public Quest? SerpentsQuest => QuestSerpents;
    public Quest? FlamesQuest => QuestFlames;
}
