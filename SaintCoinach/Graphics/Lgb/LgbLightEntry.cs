using System.IO;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Lgb;

public class LgbLightEntry : ILgbEntry
{
    #region Properties
    public LgbEntryType Type => LgbEntryType.Light;
    public LayerInstance Instance { get; }
    public LayerData.Light Data { get; }
    public string Name => Instance.Name;
    public LayerEmission Emission => LayerEmission.From(Data);
    #endregion

    public LgbLightEntry(IO.PackCollection packs, byte[] buffer, int offset)
    {
        Instance = LayerInstance.Read(buffer, offset, buffer.Length);
        Data =
            Instance.Data as LayerData.Light
            ?? throw new InvalidDataException(Instance.Diagnostic ?? "Expected Light instance");
    }
}
