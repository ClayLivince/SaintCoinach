#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class ENpcBase : ILocatable
{
    public IEnumerable<Level> Locations => Level.ForObject(Source);
    public ENpcResident? Resident =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).ENpcResident.TryGetRow(RowId, out var row) ? row : null;

    public override string ToString() => Resident?.Singular.ToString() ?? base.ToString();
    public int DataCount => ENpcData.Count;
    public DefinedValue? GetData(int index) => ENpcData[index].Link;
    public IEnumerable<DefinedValue> AssignedData => ENpcData.Select(v => v.Link).OfType<DefinedValue>();
    public int GetRawData(int index) => DefinedValue.Key(ENpcData[index].Raw) ?? 0;

    public Quad ModelMain => ModelMainHand;
    public Stain? DyeMain => DyeMainHand;
    public Quad ModelSub => ModelOffHand;
    public Stain? DyeOff => DyeOffHand;
}
