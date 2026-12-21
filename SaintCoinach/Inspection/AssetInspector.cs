#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SaintCoinach.Graphics.Lgb;
using SC = SaintCoinach.IO;

namespace SaintCoinach.Inspection;

// Read-only, bounded views. Relative offsets are resolved against the individual
// structure. Resource links are exposed without opening their targets.
public sealed partial class AssetInspector(byte[] bytes, CancellationToken token)
{
    #region Fields

    private readonly AssetBuffer asset = new(bytes);

    #endregion
    #region Properties

    int Size => asset.Length;

    #endregion

    int CheckRange(int offset, int length = 1) => asset.Check(offset, length);

    byte ReadByte(int offset) => asset.ReadByte(offset);

    ushort ReadUInt16(int offset) => asset.ReadUInt16(offset);

    int ReadInt32(int offset) => asset.ReadInt32(offset);

    uint ReadUInt32(int offset) => asset.ReadUInt32(offset);

    float ReadSingle(int offset) => asset.ReadSingle(offset);

    int ResolveOffset(int start, int field) => CheckRange(checked(start + ReadInt32(field)), 0);

    string FormatVector3(int offset) =>
        $"{ReadSingle(offset):G6}, {ReadSingle(offset + 4):G6}, {ReadSingle(offset + 8):G6}";

    string Text(int offset, int max = 512)
    {
        int n = Math.Min(max, Size - CheckRange(offset, 0));
        var s = bytes.AsSpan(offset, n);
        int end = s.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? s : s[..end]).Trim();
    }

    string Name(int offset, int field) =>
        ReadInt32(field) == 0 ? "" : Text(ResolveOffset(offset, field));

    string Tag(int offset) =>
        Encoding.ASCII.GetString(bytes, CheckRange(offset, 4), 4).TrimEnd('\0');

    string Reverse(int offset) => new(Tag(offset).Reverse().ToArray());

    string Hex(int offset, int length) =>
        Convert.ToHexString(bytes.AsSpan(CheckRange(offset, length), Math.Min(length, 48)))
        + (length > 48 ? " …" : "");

    AssetNode Link(string name, string path) =>
        new($"{name}   {path}", Link: path.Contains('/') ? path : null);

    AssetNode Table(string title, int p, int count, int stride, Func<int, int, AssetNode> row)
    {
        CheckRange(p, checked(count * stride));
        if (count < 0 || count > 3000000)
            throw new InvalidDataException("Invalid table count");
        return new(
            $"{title}   ({count:N0})",
            count == 0 ? null : () => AssetNode.Pages(count, i => row(p + i * stride, i))
        );
    }

    public static AssetNode[]? Inspect(string path, byte[] data, CancellationToken ct) =>
        Describe(path, data, ct).Nodes;

    public sealed record Description(AssetNode[]? Nodes, string[] RelatedFiles);

    public static Description Describe(string path, byte[] data, CancellationToken ct)
    {
        var view = new AssetInspector(data, ct);
        var nodes = view.InspectFile(path);
        return new(
            nodes,
            view.relatedFiles.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray()
        );
    }

    private readonly HashSet<string> relatedFiles = new(StringComparer.OrdinalIgnoreCase);

    private AssetNode[]? InspectFile(string path)
    {
        if (bytes.Length < 4)
            return null;
        try
        {
            var parts = Parse(
                Path.GetExtension(path).ToLowerInvariant(),
                Path.GetFileNameWithoutExtension(path).ToLowerInvariant()
            );
            if (parts == null)
                return null;
            var refs = Paths();
            if (refs.Length != 0)
                parts =
                [
                    .. parts,
                    new(
                        $"Resource paths   ({refs.Length})",
                        () => AssetNode.Pages(refs.Length, i => Link("", refs[i]))
                    ),
                ];
            return parts;
        }
        catch (Exception ex)
            when (ex
                    is InvalidDataException
                        or OverflowException
                        or ArgumentException
                        or IndexOutOfRangeException
            )
        {
            return [new("Incomplete or unsupported layout   " + ex.Message)];
        }
    }

    string[] Paths()
    {
        var paths = relatedFiles;
        int begin = 0,
            limit = Math.Min(Size, 4194304);
        for (int i = 0; i < limit && paths.Count < 512; i++)
        {
            if ((i & 65535) == 0)
                token.ThrowIfCancellationRequested();
            if (bytes[i] is >= 33 and <= 126)
                continue;
            if (bytes[i] == 0 && i - begin is >= 6 and <= 512)
            {
                var text = bytes.AsSpan(begin, i - begin);
                int slash = text.IndexOf((byte)'/'),
                    dot = text.LastIndexOf((byte)'.');
                if (slash > 0 && dot > slash && text.Length - dot is >= 3 and <= 6)
                {
                    string name = Encoding.ASCII.GetString(text).ToLowerInvariant();
                    if (
                        SC.PackIdentifier.KeyToTypeMap.Values.Contains(name[..slash])
                        && !name.Contains("..")
                    )
                        paths.Add(name);
                }
            }
            begin = i + 1;
        }
        return paths.ToArray();
    }

    AssetNode[] TerrainLayout()
    {
        var doc = TeraFile.Read(bytes);
        return
        [
            new(
                $"Terrain   version 0x{doc.Version:X}   grid {doc.PlateSize}   clip {doc.ClipDistance}   edge {doc.EdgeBias}   sampler bias {doc.SamplerBias:X}"
            ),
            new(
                $"Plates ({doc.Plates.Length})",
                () =>
                    AssetNode.Pages(
                        doc.Plates.Length,
                        j => new($"#{j}   {doc.Plates[j]}   center {doc.Position(doc.Plates[j])}")
                    )
            ),
        ];
    }

    AssetNode[]? Parse(string ext, string stem)
    {
        if (ext == ".pap" && Graphics.PapFile.IsLegacy(bytes))
            return Pap();
        string magic = Tag(0);
        if (magic is "LGB1" or "SGB1" or "LVB1")
        {
            var file = LayoutFile.Read(bytes);
            var parts = new List<AssetNode> { new($"{magic}   {Size:N0} bytes") };
            foreach (var group in file.Groups)
                parts.Add(
                    ListNode(
                        $"Group {group.Id}   {group.Name}   /   layers",
                        group.Layers,
                        layer =>
                            new(
                                $"Layer {layer.Id}   {layer.Name}   ({layer.Objects.Length:N0})",
                                () =>
                                    new AssetNode[]
                                    {
                                        new(
                                            $"Visible {layer.Visible}   festival {layer.FestivalId}   phase {layer.FestivalPhaseId}   0x{layer.Offset:X}"
                                        ),
                                    }.Concat(
                                        AssetNode.Pages(
                                            layer.Objects.Length,
                                            j =>
                                            {
                                                var obj = layer.Objects[j];
                                                return Instance(obj.Offset, j, obj.End);
                                            }
                                        )
                                    )
                            )
                    )
                );
            if (file.GroupPaths.Length != 0)
                parts.Add(ListNode("Layer resources", file.GroupPaths, p => Link("Layer", p)));
            if (file.Filters.Length != 0)
                parts.Add(Values("Scene filters", file.Filters));
            if (magic != "LGB1")
                parts.Add(
                    new(
                        "Scene timelines",
                        () =>
                            file.Timelines()
                                .Select(t => new AssetNode(
                                    $"#{t.Id}   {t.Kind}   auto {t.AutoPlay}   loop {t.Loop}",
                                    () =>
                                        [
                                            Values("Bindings", t.Bindings),
                                            .. TimelineNodes(t.Timeline, 0),
                                        ]
                                ))
                    )
                );
            if (magic != "LGB1")
                parts.Add(
                    new(
                        "Scene handlers",
                        () =>
                        {
                            var h = file.Handlers();
                            var objects = file
                                .Groups.SelectMany(g => g.Layers)
                                .SelectMany(l => l.Objects)
                                .ToLookup(o => ReadUInt32(o.Offset + 4));
                            AssetNode Reference(string role, uint id)
                            {
                                if (id == 0)
                                    return new(role + "   none");
                                var matches = objects[id].Select(o => o.Read()).ToArray();
                                return new(
                                    $"{role}   #{id}"
                                        + (matches.Length == 0 ? "   unresolved" : ""),
                                    () =>
                                        matches.Select(instance =>
                                            instance.AssetPath is { } name
                                                ? Link(instance.Name, name)
                                                : new AssetNode(instance.Name)
                                        )
                                );
                            }
                            return
                            [
                                ListNode(
                                    "Doors (inferred)",
                                    h.Doors,
                                    d =>
                                        new(
                                            d.ToString(),
                                            () =>
                                                [
                                                    Reference("Panel A", d.PanelA),
                                                    Reference("Panel B", d.PanelB),
                                                    Reference("Open sound", d.OpenSound),
                                                    Reference("Close sound", d.CloseSound),
                                                ]
                                        )
                                ),
                                Values("Spins", h.Spins),
                                Values("Animations", h.Animations),
                                Values("Glows", h.Glows),
                                Values("Other handlers", h.Other),
                                Values("Diagnostics", h.Diagnostics),
                            ];
                        }
                    )
                );
            if (file.Settings is { } z)
                parts.Add(
                    new(
                        "Scene settings",
                        () =>
                            [
                                new($"Sun tilt {file.SunTiltDegrees}°"),
                                Values("General", file.General),
                                Link("Background", z.Background),
                                Link("Visibility", z.Visibility),
                                Link("Culling", z.Culling),
                                ListNode(
                                    "Environments",
                                    z.Environments,
                                    e =>
                                        new(
                                            $"#{e.Index}   location {e.Location}",
                                            () =>
                                                [
                                                    Link("Environment", e.Path),
                                                    Link("Sound", e.Sound),
                                                ]
                                        )
                                ),
                            ]
                    )
                );
            return parts.ToArray();
        }
        return magic switch
        {
            "XFVA" => Vfx(),
            "TMLB" => Timeline(0),
            "uldh" => Layout(),
            "pap " => Pap(),
            "die" => Eid(),
            "blks" => Skeleton(),
            "plks" => SkeletonParameters(),
            "ShCd" or "ShPk" => Shader(),
            "EXDF" => Excel(),
            "EXHF" => ExcelHeader(),
            "EXLT" =>
            [
                Values(
                    "Sheet list",
                    Encoding
                        .UTF8.GetString(bytes)
                        .Split(
                            '\n',
                            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                        )
                ),
            ],
            "MSBF" => Score(),
            "tlm" when ext == ".mlt" => MotionLines(),
            "fcsv" => Font(),
            "gftd" => [new("GFD   " + Tag(4)), Values("Glyphs", GfdFile.Read(bytes).Glyphs)],
            "CUTB" => Cutscene(),
            "ENVB" or "ESSB" or "OBSB" => Environments(),
            "LCB1" or "SVB1" or "UWB1" =>
            [
                ListNode(
                    magic,
                    ZoneGroupFile.Read(bytes).Rows,
                    g =>
                        g.Water == null
                            ? Values($"Group v{g.Version}", g.Entries)
                            : new(g.Water.ToString())
                ),
            ],
            "AMB" => Ambient(),
            "dzg" => Grass(false),
            " dgg" => Grass(true),
            "\u001bLua" => LuabFile.Read(bytes, token).Nodes,
            _ => ext switch
            {
                ".imc" => Imc(),
                ".mtrl" => Material(),
                ".pbd" => Pbd(),
                ".atch" => Attachments(),
                ".mdw" =>
                [
                    ListNode(
                        "Model weights",
                        MdwFile.Read(bytes).Weights,
                        w => Values($"Weights ({w.Length})", w)
                    ),
                ],
                ".kdb" => Kdb(),
                ".phyb" => Physics(),
                ".stm" => Stains(),
                ".est" => [Values("Skeleton overrides", new EstFile(bytes).Entries().ToArray())],
                ".eqdp" or ".eqp" or ".gmp" => Equipment(ext),
                ".evp" =>
                [
                    ListNode(
                        "VFX sets",
                        EvpFile.Read(bytes).Rows,
                        v =>
                            new(
                                $"Set {v.Set}",
                                () =>
                                    AssetNode.Pages(
                                        512,
                                        i =>
                                            new(
                                                $"#{i}   body {v.Flags.Span[i] & 1}   head {(v.Flags.Span[i] >> 1) & 1}"
                                            )
                                    )
                            )
                    ),
                ],
                ".spm" => Profiles(),
                ".dic" => DictionaryNodes(),
                ".patch" =>
                [
                    ListNode(
                        "ZiPatch",
                        PatchFile.Read(bytes).ToArray(),
                        c =>
                            new(
                                $"{c.Tag}   @ 0x{c.Offset:X}   {c.Body.Length} bytes   {c.Description}",
                                () => [Values("Blocks", c.Blocks)]
                            )
                    ),
                ],
                ".hwc" when Size == 16384 =>
                [
                    Table(
                        "64 × 64 cursor",
                        0,
                        64,
                        256,
                        (offset, y) =>
                            Table(
                                $"Row {y}",
                                offset,
                                64,
                                4,
                                (recordOffset, x) => new($"X {x}   ARGB {Hex(recordOffset, 4)}")
                            )
                    ),
                ],
                ".tera" => TerrainLayout(),
                ".pcb" => Collision(),
                ".cmp" => CharacterColors(),
                ".wtd" => [Values("Weapon types", WtdFile.Read(bytes).Rows)],
                ".waoe" => [Values("Attach offsets", WaoeFile.Read(bytes).Rows)],
                ".fpeb" => [Values("Facial parameters", FpebFile.Read(bytes).Rows)],
                ".bklb" or ".kdlb" or ".eslb" =>
                [
                    Values("Rig parts", RigListFile.Read(bytes).Parts),
                ],
                ".eanb" => [Values("Saccade settings", EanbFile.Read(bytes).Settings)],
                ".awt" when magic == "twa" =>
                [
                    new($"Animation work table v{ReadUInt32(4):X8}"),
                    Table(
                        "Records",
                        24,
                        ReadInt32(8),
                        8,
                        (offset, i) =>
                            new(
                                $"#{i}   {ReadUInt16(offset)}   {ReadUInt16(offset + 2)}   0x{ReadUInt32(offset + 4):X8}"
                            )
                    ),
                ],
                ".aet" when magic == "tea" =>
                [
                    new($"AET   v{Reverse(4)}   {ReadUInt16(8)} / {ReadUInt16(10)}"),
                    new("Animation names", () => StringList(12)),
                ],
                ".plt" => PapLoadTable(),
                ".ugd" => UiData(stem),
                ".cmt" => CameraShake(),
                ".cldb" when ReadUInt32(0) == 0x01000000 && Size == 96 + 32 * ReadUInt16(8) =>
                [
                    new($"Cloud model   v{ReadUInt32(0):X8}   {ReadUInt32(4)}   {ReadUInt16(10)}"),
                    Table(
                        "Cloud entries",
                        96,
                        ReadUInt16(8),
                        32,
                        (offset, i) =>
                            new(
                                $"#{i}   {FormatVector3(offset)}   {ReadSingle(offset + 12)}   {Hex(offset + 16, 16)}"
                            )
                    ),
                ],
                ".png" => Png(),
                ".tex" or ".atex" =>
                [
                    new(
                        $"{ext}   {ReadUInt16(8)} × {ReadUInt16(10)} × {ReadUInt16(12)}   format 0x{ReadUInt32(4):X}   mip levels {ReadByte(14) & 127}"
                    ),
                    Table(
                        "Mip offsets",
                        28,
                        Math.Min(13, ReadByte(14) & 127),
                        4,
                        (offset, i) => new($"#{i}   0x{ReadUInt32(offset):X}")
                    ),
                ],
                _ => null,
            },
        };
    }

    IEnumerable<AssetNode> StringList(int start)
    {
        var items = new List<AssetNode>();
        for (int offset = start; offset < Size && items.Count < 4096; )
        {
            int recordOffset = offset;
            while (
                recordOffset < Size
                && recordOffset - offset < 256
                && ReadByte(recordOffset) is >= 32 and <= 126
            )
                recordOffset++;
            if (recordOffset - offset < 2 || recordOffset == Size || ReadByte(recordOffset) != 0)
                break;
            items.Add(new AssetNode($"0x{offset:X}   {Text(offset, 256)}"));
            offset = recordOffset + 1;
        }
        return AssetNode.Pages(items.Count, i => items[i]);
    }

    AssetNode[] Collision()
    {
        var doc = Graphics.Pcb.CollisionFile.Read(bytes);
        if (doc.Entries != null)
            return [Values("PCB meshes", doc.Entries)];
        return
        [
            new($"PCB v{doc.Version}   material bits {(doc.Wide ? 64 : 16)}"),
            ListNode(
                "Nodes",
                doc.Nodes,
                n =>
                    new(
                        $"0x{n.Offset:X}   {n.Min} – {n.Max}",
                        () =>
                            [
                                Values("Children", n.Children),
                                Values("Vertices", n.Vertices),
                                Values("Faces", n.Faces),
                            ]
                    )
            ),
        ];
    }

    AssetNode Instance(int p, int index, int end)
    {
        var kind = (LgbEntryType)ReadInt32(p);
        IEnumerable<AssetNode> Details()
        {
            yield return new($"Instance {ReadUInt32(p + 4)}   ·   type {(int)kind}   ·   0x{p:X}");
            yield return new("Position   " + FormatVector3(p + 12));
            yield return new("Rotation   " + FormatVector3(p + 24));
            yield return new("Scale   " + FormatVector3(p + 36));
            var parsed = LayerInstance.Read(bytes, p, end);
            foreach (var property in Describe(parsed.Data))
                yield return property;
            if (parsed.Diagnostic != null)
                yield return new(parsed.Diagnostic);
        }
        return new($"#{index}   {kind}   {ReadUInt32(p + 4)}   {Name(p, p + 8)}", Details);
    }
}
