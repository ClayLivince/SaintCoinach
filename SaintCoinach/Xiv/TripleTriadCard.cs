#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class TripleTriadCard
{
    public TripleTriadCardResident? Stats =>
        GameData.Tables.TripleTriadCardResident.TryGetRow(RowId, out var row)
            ? row : null;

    public IconReference? CardIcon => IconFor("card");
    public IconReference? PlateIcon => IconFor("plate");

    private IconReference? IconFor(string kind) =>
        RowId > 0 && GameData.Rules.Id("cardIconOffsets", kind) is int offset
            ? new IconReference(offset + RowId) : null;
    #region Properties

    public byte? Top => Stats?.Top;
    public byte? Bottom => Stats?.Bottom;
    public byte? Left => Stats?.Left;
    public byte? Right => Stats?.Right;
    public TripleTriadCardType? TripleTriadCardType => Stats?.TripleTriadCardType;
    public TripleTriadCardRarity? TripleTriadCardRarity => Stats?.TripleTriadCardRarity;
    public ushort? SaleValue => Stats?.SaleValue;
    public byte? SortKey => Stats?.SortKey;

    public IconReference? Icon => CardIcon;
    public TripleTriadCardResident? TripleTriadCardResident => Stats;

    #endregion
}
