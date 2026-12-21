#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Preview;

static class MaterialDyes
{
    static readonly ConditionalWeakTable<
        IO.PackCollection,
        Lazy<Dictionary<uint, StainTemplate>>
    > cache = new();

    static Dictionary<uint, StainTemplate> Load(IO.PackCollection packs)
    {
        var result = new Dictionary<uint, StainTemplate>();
        foreach (var name in new[] { "stainingtemplate", "stainingtemplate_gud" })
            try
            {
                if (!packs.TryGetFile("chara/base_material/" + name + ".stm", out var file))
                    continue;
                foreach (var entry in StainTemplate.Read(file.GetData()))
                    result.TryAdd(entry.Key, entry);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or OverflowException)
            {
                System.Diagnostics.Debug.WriteLine(e.Message);
            }
        return result;
    }

    public static byte[] Apply(Material material, (int First, int Second) stains)
    {
        var source = material.DataSetData;
        if (stains == default || source.Length < 544)
            return source;
        var tables = cache
            .GetValue(material.File.Pack.Collection, packs => new(() => Load(packs)))
            .Value;
        try
        {
            var colors = material.Source.Colors;
            return StainTemplate.Apply(source, colors, tables, stains.First, stains.Second);
        }
        catch (InvalidDataException)
        {
            return source;
        }
    }
}
