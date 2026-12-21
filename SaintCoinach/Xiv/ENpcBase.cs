#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class ENpcBase : ILocatable
{
    public IEnumerable<Level> Locations => Level.ForObject(Source);
    public ENpcResident? Resident =>
        GameData.Tables.ENpcResident.TryGetRow(RowId, out var row) ? row : null;

    public override string ToString() => Resident?.Singular.ToString() ?? base.ToString();
    public int DataCount => ENpcData.Count;
    public DefinedValue? GetData(int index) => ENpcData[index].Link;
    public IEnumerable<DefinedValue> AssignedData => ENpcData.Select(v => v.Link).OfType<DefinedValue>();
    public int GetRawData(int index) => ENpcDataIds[index];

    #region Properties

    public Quad ModelMain => ModelMainHand;
    public Stain? DyeMain => DyeMainHand;
    public Quad ModelSub => ModelOffHand;
    public Stain? DyeOff => DyeOffHand;

    #endregion
}
