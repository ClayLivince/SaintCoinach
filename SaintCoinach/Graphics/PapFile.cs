using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace SaintCoinach.Graphics
{
    public class PapFile
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct HeaderData
        {
            #region Fields

            public uint Magic;
            public uint Version;
            public short AnimationCount;
            public ushort ModelId;
            public byte ModelType;
            public byte Variant;
            public int AnimationOffset;

            #endregion
            #region Properties

            public bool IsLegacy => Magic == 1;
            public bool HasAnimation => ParametersOffset - HavokDataOffset > 8;

            #endregion
            public int HavokDataOffset;
            public int ParametersOffset;
        }

        #region Properties
        public IO.File File { get; private set; }
        public HeaderData Header { get; private set; }
        public PapAnimation[] Animations { get; private set; }
        public byte[] HavokData { get; private set; }
        public byte[] Parameters { get; private set; }
        #endregion

        #region Constructor
        public PapFile(IO.File file)
        {
            this.File = file;

            Build();
        }
        #endregion

        #region Build
        public readonly record struct Clip(string Name, ushort Type, short Index, bool IsFace);

        internal const int ClipSize = 40;

        // Older single-clip files have a 24-byte name followed directly by a v3 tagfile.
        // They have no model identifier or TMLB directory. Preserve the second word as opaque.
        public static bool IsLegacy(ReadOnlySpan<byte> bytes) =>
            bytes.Length >= 42
            && BitConverter.ToUInt32(bytes) == 1
            && bytes[8] != 0
            && BitConverter.ToUInt64(bytes[32..]) == 0xd011facecab00d1eUL
            && bytes[40] == 2
            && bytes[41] == 6;

        private static HeaderData ParseHeader(byte[] buffer, long length)
        {
            if (IsLegacy(buffer) && length >= 42 && length <= int.MaxValue)
                return new HeaderData
                {
                    Magic = 1,
                    Version = BitConverter.ToUInt32(buffer, 4),
                    AnimationCount = 1,
                    ModelType = 255,
                    AnimationOffset = 8,
                    HavokDataOffset = 32,
                    ParametersOffset = (int)length,
                };
            if (buffer.Length < 26 || !buffer.AsSpan().StartsWith("pap "u8))
                throw new System.IO.InvalidDataException(
                    "Invalid PAP signature or truncated header."
                );
            int offset = 0;
            var header = buffer.ToStructure<HeaderData>(ref offset);
            if (
                header.AnimationCount is < 0 or > 4096
                || header.AnimationOffset < 26
                || header.AnimationOffset
                    > header.HavokDataOffset - (long)ClipSize * header.AnimationCount
                || header.HavokDataOffset > header.ParametersOffset
                || header.ParametersOffset > length
            )
                throw new System.IO.InvalidDataException("Invalid PAP section bounds.");
            return header;
        }

        public static HeaderData ReadHeader(byte[] buffer) => ParseHeader(buffer, buffer.Length);

        public static bool CanPlay(byte[] buffer)
        {
            try
            {
                return ReadHeader(buffer) is { HasAnimation: true, AnimationCount: > 0 };
            }
            catch (System.IO.InvalidDataException)
            {
                return false;
            }
        }

        internal static Clip ReadClip(byte[] buffer, int offset)
        {
            if (offset == 8 && IsLegacy(buffer))
            {
                var legacy = buffer.AsSpan(8, 24);
                int zero = legacy.IndexOf((byte)0);
                return new Clip(
                    Encoding.UTF8.GetString(zero < 0 ? legacy : legacy[..zero]),
                    0,
                    0,
                    false
                );
            }
            var name = buffer.AsSpan(offset, 32);
            int end = name.IndexOf((byte)0);
            return new Clip(
                Encoding.UTF8.GetString(end < 0 ? name : name[..end]),
                BitConverter.ToUInt16(buffer, offset + 32),
                BitConverter.ToInt16(buffer, offset + 34),
                BitConverter.ToInt32(buffer, offset + 36) != 0
            );
        }

        internal static Inspection.HavokFile ReadContainer(byte[] buffer)
        {
            var header = ReadHeader(buffer);
            return new Inspection.HavokFile(
                buffer,
                header.HavokDataOffset,
                header.ParametersOffset
            );
        }

        public static Inspection.AnimationBinding[] ReadBindings(byte[] buffer)
        {
            var header = ReadHeader(buffer);
            if (header.ParametersOffset - header.HavokDataOffset <= 8)
                return [];
            return new Inspection.HavokFile(
                buffer,
                header.HavokDataOffset,
                header.ParametersOffset
            ).Bindings();
        }

        public static Clip[] ReadClips(byte[] buffer) => ReadClips(buffer, ReadHeader(buffer));

        private static Clip[] ReadClips(byte[] buffer, HeaderData header)
        {
            if (header.IsLegacy)
                return [ReadClip(buffer, 8)];
            if (header.AnimationOffset + ClipSize * header.AnimationCount > buffer.Length)
                throw new System.IO.InvalidDataException("Truncated PAP clip table.");
            var clips = new Clip[header.AnimationCount];
            for (int i = 0; i < clips.Length; i++)
                clips[i] = ReadClip(buffer, header.AnimationOffset + i * ClipSize);
            return clips;
        }

        // Indexing thousands of files should never decompress the animation payload.
        public static Clip[] ReadClipIndex(IO.FileDefault file)
        {
            var buffer = file.ReadPrefix(4096);
            var header = ParseHeader(buffer, file.UncompressedLength);
            int end = header.AnimationOffset + header.AnimationCount * ClipSize;
            if (!header.HasAnimation || end > 262144)
                return [];
            return ReadClips(buffer.Length < end ? file.ReadPrefix(end) : buffer, header);
        }

        public sealed record MonsterAnimation(
            ushort ModelId,
            byte Variant,
            Clip Clip,
            IO.Pack Pack,
            IO.IIndexFile Entry
        )
        {
            public IO.FileDefault File => (IO.FileDefault)IO.FileFactory.Get(Pack, Entry);

            public override string ToString() =>
                $"{Clip.Name}   ·   {Entry.FileKey:X8} / {Clip.Index}";
        }

        private sealed record CachedClip(int Position, ushort Model, byte Variant, Clip Clip);

        // Read the embedded actor key even when the client has no directory names (.index2).
        public static ILookup<ushort, MonsterAnimation> MonsterAnimations(
            IO.PackCollection packs,
            System.Threading.CancellationToken ct,
            string cacheDirectory = null,
            Action<int> progress = null,
            byte modelType = 1
        )
        {
            var variants = packs.InstalledVariants(new IO.PackIdentifier(4, 0, 0));
            if (variants.Count == 1)
                return MonsterAnimations(variants[0], ct, cacheDirectory, progress, modelType);
            return variants
                .SelectMany(
                    (pack, i) =>
                        MonsterAnimations(
                                pack,
                                ct,
                                cacheDirectory,
                                p => progress?.Invoke((100 * i + p) / variants.Count),
                                modelType
                            )
                            .SelectMany(group => group)
                )
                .ToLookup(animation => animation.ModelId);
        }

        internal static IEnumerable<(string Path, Clip Clip)> FindClips(
            IO.PackCollection packs,
            IEnumerable<string> paths,
            string root,
            System.Threading.CancellationToken ct
        )
        {
            foreach (
                var path in paths
                    .Append(root + "bt_common/resident/action.pap")
                    .Distinct(StringComparer.OrdinalIgnoreCase)
            )
            {
                ct.ThrowIfCancellationRequested();
                if (
                    !path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                    || !path.EndsWith(".pap", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith("/material.pap")
                )
                    continue;
                Clip[] clips;
                try
                {
                    if (!packs.TryGetFile(path, out var file) || file is not IO.FileDefault pap)
                        continue;
                    clips = ReadClipIndex(pap);
                }
                catch (Exception e)
                    when (e
                            is System.IO.InvalidDataException
                                or System.IO.IOException
                                or NotSupportedException
                    )
                {
                    continue;
                }
                foreach (var clip in clips)
                    if (clip.Index >= 0 && clip.Name.Length != 0)
                        yield return (path, clip);
            }
        }

        public static ILookup<ushort, MonsterAnimation> MonsterAnimations(
            IO.Pack pack,
            System.Threading.CancellationToken ct,
            string cacheDirectory = null,
            Action<int> progress = null,
            byte modelType = 1
        )
        {
            IEnumerable<IO.IIndexFile> files = pack.Source switch
            {
                IO.IndexSource idx => idx.Index.Directories.Values.SelectMany(d => d.Files.Values),
                IO.Index2Source idx => idx.Index.Files.Values,
                _ => throw new NotSupportedException("Unknown character archive index."),
            };
            var sorted = files
                .Where(i => !i.IsCollision)
                .OrderBy(i => i.DatFile)
                .ThenBy(i => i.Offset)
                .ToArray();
            var entries = new List<CachedClip>();
            ILookup<ushort, MonsterAnimation> Finish(IEnumerable<CachedClip> clips) =>
                clips
                    .OrderBy(x => x.Clip.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(x => new MonsterAnimation(
                        x.Model,
                        x.Variant,
                        x.Clip,
                        pack,
                        sorted[x.Position]
                    ))
                    .ToLookup(animation => animation.ModelId);
            string cache = null;
            if (cacheDirectory != null)
            {
                try
                {
                    var folder = new System.IO.DirectoryInfo(
                        System.IO.Path.Combine(pack.DataDirectory.FullName, pack.Id.Expansion)
                    );
                    string key =
                        $"{pack.Id.TypeKey:x2}{pack.Id.ExpansionKey:x2}{pack.Id.Number:x2}";
                    var stamp =
                        (pack.DVariant ? "d|" : "")
                        + string.Join(
                            "|",
                            folder
                                .GetFiles(key + ".win32.*")
                                .OrderBy(f => f.Name)
                                .Select(f => $"{f.FullName}:{f.Length}:{f.LastWriteTimeUtc.Ticks}")
                        );
                    var digest = Convert.ToHexString(
                        System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(stamp))
                    );
                    cache = System.IO.Path.Combine(
                        cacheDirectory,
                        (modelType == 1 ? "monster-v1-" : $"pap-{modelType}-v1-") + digest + ".json"
                    );
                    if (System.IO.File.Exists(cache))
                    {
                        using var input = System.IO.File.OpenRead(cache);
                        var saved = System.Text.Json.JsonSerializer.Deserialize<CachedClip[]>(
                            input
                        );
                        if (
                            saved != null
                            && saved.All(x =>
                                x != null
                                && (uint)x.Position < sorted.Length
                                && x.Clip.Index >= 0
                                && x.Clip.Name != null
                            )
                        )
                            return Finish(saved);
                    }
                }
                catch (Exception e)
                    when (e
                            is System.IO.IOException
                                or UnauthorizedAccessException
                                or System.Text.Json.JsonException
                    ) { }
            }
            for (int pos = 0; pos < sorted.Length; pos++)
            {
                var index = sorted[pos];
                if (pos % 2048 == 0)
                    progress?.Invoke(pos * 100 / sorted.Length);
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (
                        IO.FileFactory.Get(pack, index) is not IO.FileDefault file
                        || file.UncompressedLength < 26
                    )
                        continue;
                    var prefix = file.ReadPrefix(1024);
                    if (!prefix.AsSpan().StartsWith("pap "u8))
                        continue;
                    var header = ParseHeader(prefix, file.UncompressedLength);
                    if (header.ModelType != modelType || !header.HasAnimation)
                        continue;
                    int end = header.AnimationOffset + header.AnimationCount * ClipSize;
                    if (end > 262144)
                        continue;
                    foreach (
                        var clip in ReadClips(
                            end <= prefix.Length ? prefix : file.ReadPrefix(end),
                            header
                        )
                    )
                        if (clip.Index >= 0)
                            entries.Add(new(pos, header.ModelId, header.Variant, clip));
                }
                catch (Exception e)
                    when (e
                            is System.IO.IOException
                                or System.IO.InvalidDataException
                                or NotSupportedException
                                or ArgumentException
                    )
                {
                    continue;
                }
            }
            ct.ThrowIfCancellationRequested();
            if (cache != null)
            {
                string temp = cache + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    System.IO.Directory.CreateDirectory(cacheDirectory);
                    using (var output = System.IO.File.Create(temp))
                        System.Text.Json.JsonSerializer.Serialize(output, entries);
                    System.IO.File.Move(temp, cache, true);
                }
                catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
                { }
                finally
                {
                    try
                    {
                        System.IO.File.Delete(temp);
                    }
                    catch (System.IO.IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            return Finish(entries);
        }

        private void Build()
        {
            var buffer = File.GetData();
            Header = ReadHeader(buffer);
            var offset = Header.AnimationOffset;
            Animations = new PapAnimation[Header.AnimationCount];
            for (var i = 0; i < Header.AnimationCount; ++i)
                Animations[i] = new PapAnimation(this, buffer, ref offset);

            HavokData = new byte[Header.ParametersOffset - Header.HavokDataOffset];
            Array.Copy(buffer, Header.HavokDataOffset, HavokData, 0, HavokData.Length);

            Parameters = new byte[buffer.Length - Header.ParametersOffset];
            Array.Copy(buffer, Header.ParametersOffset, Parameters, 0, Parameters.Length);
        }
        #endregion
    }
}
