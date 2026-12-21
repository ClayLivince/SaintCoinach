#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using SaintCoinach.IO;

namespace SaintCoinach.Graphics.Preview;

// Preview only. Never make files from another release visible to scans or lookups.
public sealed class MaterialSources : IDisposable
{
    #region Fields

    static readonly ConditionalWeakTable<PackCollection, MaterialSources> Sources = new();
    readonly PackCollection owner;
    readonly Dictionary<string, PackCollection?> clients = new(StringComparer.OrdinalIgnoreCase);
    readonly string[] paths;
    bool disposed;

    #endregion

    public MaterialSources(PackCollection owner, IEnumerable<string> directories)
    {
        this.owner = owner;
        paths = directories
            .Where(p =>
                !string.Equals(p, owner.DataDirectory.FullName, StringComparison.OrdinalIgnoreCase)
            )
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Sources.Add(owner, this);
    }

    internal static Material? Find(
        PackCollection packs,
        MaterialDefinition binding,
        ImcVariant variant
    )
    {
        string path = binding.ExactPath(variant);
        if (
            string.IsNullOrEmpty(path)
            || !(
                path.StartsWith("chara/equipment/")
                || path.StartsWith("chara/accessory/")
                || path.StartsWith("chara/weapon/")
            )
        )
            return null;
        return TryPreview(
            packs,
            (client, _) =>
            {
                if (!client.TryGetFile(path, out var file))
                    return null;
                var candidate = new Material(binding, file, variant);
                return
                    candidate.TexturesFiles.Length > 0
                    && candidate.TexturesFiles.All(t => t != null)
                    ? candidate
                    : null;
            }
        );
    }

    internal static T? TryPreview<T>(PackCollection packs, Func<PackCollection, string, T?> read)
        where T : class
    {
        if (!Sources.TryGetValue(packs, out var source))
            return null;
        lock (source.clients)
        {
            if (source.disposed)
                return null;
            foreach (string dir in source.paths)
            {
                try
                {
                    if (!source.clients.TryGetValue(dir, out var client))
                    {
                        source.clients[dir] = null;
                        if (!System.IO.Directory.Exists(dir))
                            continue;
                        source.clients[dir] = client = new PackCollection(dir);
                    }
                    if (
                        client != null
                        && read(client, new DirectoryInfo(dir).Parent?.Parent?.Name ?? "Workspace")
                            is { } result
                    )
                        return result;
                }
                catch (Exception e)
                    when (e is not (OperationCanceledException or OutOfMemoryException)) { }
            }
        }
        return null;
    }

    public void Dispose()
    {
        Sources.Remove(owner);
        lock (clients)
        {
            disposed = true;
            foreach (var client in clients.Values)
                client?.Dispose();
            clients.Clear();
        }
    }
}
