#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Graphics;
using SaintCoinach.IO;

namespace SaintCoinach.Xiv;

public sealed partial class ModelChara
{
    public ModelResource? Resource
    {
        get
        {
            if (Model == 0 || Source.Sheet.Source.Game.Rules.Lookup("modelBodyKinds", Type) != "monster") return null;
            var folder = $"chara/monster/m{Model:D4}/obj/body/b{Base:D4}";
            return new($"{folder}/model/m{Model:D4}b{Base:D4}.mdl", $"{folder}/b{Base:D4}.imc", 0, Variant);
        }
    }

    public ResolvedModel? OpenModel() => Resource?.Open(Source.Sheet.Source.Excel.PackCollection);

    public ushort ModelKey => Model;
    public byte BaseKey => Base;

    public static IEnumerable<string> FindModelPaths(PackCollection packs, bool demi, int model, System.Threading.CancellationToken token)
    {
        string prefix = demi ? $"d{model:D4}" : $"m{model:D4}";
        string root = demi ? $"chara/demihuman/{prefix}/obj/equipment" : $"chara/monster/{prefix}/obj/body";
        var variants = packs.InstalledVariants(PackIdentifier.Get(root + "/"));
        if (variants.Count == 0) yield break;
        string[] suffixes = demi ? ["_met", "_top", "_glv", "_dwn", "_sho"] : [""];
        for (int i = 0; i <= 9999; i++)
        {
            token.ThrowIfCancellationRequested();
            string key = (demi ? "e" : "b") + i.ToString("D4");
            string dir = $"{root}/{key}/model";
            uint hash = Hash.Compute(dir);
            if (variants.All(p => p.Source is IndexSource index && !index.Index.Directories.ContainsKey(hash))) continue;
            foreach (string suffix in suffixes)
            {
                string name = prefix + key + suffix + ".mdl";
                if (packs.FileExists(dir + "/" + name))
                    yield return dir + "/" + name;
            }
        }
    }
}
