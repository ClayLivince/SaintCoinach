#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using SaintCoinach.IO;

namespace SaintCoinach.Inspection;

/// <summary>Root LGB instance followed by up to four little-endian SGB member IDs.</summary>
public readonly record struct InstancePath(uint Root, uint Members = 0)
{
    public InstancePath Child(uint id, int depth) =>
        (uint)depth >= 4 ? this : new(Root, Members | ((id & byte.MaxValue) << (8 * depth)));

    public InstancePath Parent()
    {
        if (Members == 0)
            return this;
        int shift = BitOperations.Log2(Members) & ~7;
        return new(Root, Members & ~(255u << shift));
    }
}

public sealed class InstanceEnvironment
{
    #region Fields
    private readonly Dictionary<InstancePath, ZoneEntry> visibility = [];
    private readonly Dictionary<InstancePath, ZoneEntry> clips = [];
    #endregion

    #region Properties
    public int VisibilityCount => visibility.Count;
    public int ClipCount => clips.Count;
    public List<string> Diagnostics { get; } = [];
    #endregion

    public void Load(PackCollection packs, LvbFile layout)
    {
        LoadGroup(layout.Visibility, visibility);
        LoadGroup(layout.Culling, clips);
        void LoadGroup(string path, Dictionary<InstancePath, ZoneEntry> target)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;
            try
            {
                if (!packs.TryGetFile(path, out var file))
                {
                    Diagnostics.Add(path + " missing");
                    return;
                }
                foreach (var group in ZoneGroupFile.Read(file.GetData()).Rows)
                foreach (var entry in group.Entries)
                    target[new(entry.Instance, entry.Members)] = entry;
            }
            catch (Exception error)
                when (error is IOException or InvalidDataException or OverflowException)
            {
                Diagnostics.Add(path + " " + error.Message);
            }
        }
    }

    private static ZoneEntry? Resolve(
        Dictionary<InstancePath, ZoneEntry> entries,
        InstancePath path
    )
    {
        while (true)
        {
            if (entries.TryGetValue(path, out var entry))
                return entry;
            if (path.Members == 0)
                return null;
            path = path.Parent();
        }
    }

    public float SkyVisibility(InstancePath path) =>
        Resolve(visibility, path)?.Visibility is float value && float.IsFinite(value)
            ? Math.Clamp(value, 0, 1)
            : 1;

    public ZoneEntry? LightBounds(InstancePath path) => Resolve(clips, path);
}
