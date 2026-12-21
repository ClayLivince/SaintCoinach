using System.IO;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Sgb;

public class SgbVfxEntry : ISgbGroupEntry
{
    #region Properties
    public SgbGroupEntryType Type => SgbGroupEntryType.Vfx;
    public LayerInstance Instance { get; }
    public LayerData.Vfx Data { get; }
    public string Name => Instance.Name;
    public LayerEmission Emission => LayerEmission.From(Data);
    public string AssetPath => Data.AssetPath;
    public IO.File AvfxFile { get; }
    #endregion

    public SgbVfxEntry(IO.PackCollection packs, byte[] buffer, int offset)
    {
        Instance = LayerInstance.Read(buffer, offset, buffer.Length);
        Data =
            Instance.Data as LayerData.Vfx
            ?? throw new InvalidDataException(Instance.Diagnostic ?? "Expected Vfx instance");
        if (!string.IsNullOrEmpty(AssetPath))
            AvfxFile = packs.GetFile(AssetPath);
    }
}
