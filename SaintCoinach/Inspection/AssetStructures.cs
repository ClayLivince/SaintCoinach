#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Inspection;

public sealed partial class AssetInspector
{
    static AssetNode ListNode<T>(string label, T[] values, Func<T, AssetNode> row) =>
        new(
            $"{label}   ({values.Length})",
            () => AssetNode.Pages(values.Length, i => row(values[i]))
        );

    static AssetNode Values(string name, object? value) =>
        value switch
        {
            Array a => new(
                $"{name}   ({a.Length})",
                () => AssetNode.Pages(a.Length, i => new($"#{i}   {a.GetValue(i)}"))
            ),
            string s when s.Contains('/') => new($"{name}   {s}", Link: s),
            _ => new($"{name}   {value}"),
        };

    AssetNode[] Timeline(int start) => TimelineNodes(TmbFile.Read(bytes.AsMemory(start)), start);

    static AssetNode[] TimelineNodes(TmbFile doc, int start) =>
        [
            new($"TMLB   {doc.Items.Length} records   ·   {doc.Data.Length:N0} bytes"),
            .. AssetNode.Pages(
                doc.Items.Length,
                i =>
                {
                    var item = doc.Items[i];
                    string name = item.Tag switch
                    {
                        "TMAC" => "Actor",
                        "TMTR" => "Track",
                        "TMFC" => "F-curve",
                        "TMDH" => "Header",
                        "TMAL" => "Actor list",
                        "C004" => "Camera",
                        _ => CommandName(item.Tag),
                    };
                    return new(
                        $"{item.Tag}   {name}   ID {item.Id}   time {item.Time}   duration {item.Duration}   @ 0x{start + item.Offset:X}",
                        () => Details(item)
                    );
                }
            ),
        ];

    static IEnumerable<AssetNode> Details(TimelineItem x)
    {
        if (x.Participant != null)
            yield return new($"Participant {x.Participant}   delay {x.AbilityDelay}");
        if (x.FaceLibrary != null)
            yield return Values("Face library", x.FaceLibrary);
        if (x.References.Length > 0)
            yield return Values("References", x.References);
        if (x.ConditionOffset != 0)
            yield return Values("Conditions", x.Conditions);
        if (x.Curves.Length > 0)
            yield return ListNode(
                "Curves",
                x.Curves,
                curve =>
                    new(
                        $"Target {curve.Target}   role {curve.Role}   parent {curve.Parent}   channel {curve.Channel}",
                        () => AssetNode.Pages(curve.Keys.Length, i => new(curve.Keys[i].ToString()))
                    )
            );
        foreach (var property in Describe(x.Instruction))
            yield return property;
        yield return new(
            $"Raw body   {x.Body.Length} bytes",
            () =>
                AssetNode.Pages(
                    (x.Body.Length + 15) / 16,
                    i =>
                        new(
                            $"+{16 * i:X}   {Convert.ToHexString(x.Body.Span.Slice(16 * i, Math.Min(16, x.Body.Length - 16 * i)))}"
                        )
                )
        );
    }

    // Only the generic tree view needs to enumerate properties of arbitrary records.
    static IEnumerable<AssetNode> Describe(object? record)
    {
        if (record is null)
            yield break;
        foreach (var property in record.GetType().GetProperties())
        {
            var value = property.GetValue(record);
            if (value is null || property.Name == nameof(TimelineCommand.DurationFrames))
                continue;
            yield return value switch
            {
                LayerInstance child => LayerNode(child),
                LayerData or LayerPlacement or SoundAttenuation => new AssetNode(
                    property.Name,
                    () => Describe(value)
                ),
                _ => Values(property.Name, value),
            };
        }
    }

    static AssetNode LayerNode(LayerInstance x) =>
        new(
            $"#{x.Id}   type {x.Kind}   {x.Name}",
            () =>
                [
                    new($"Position {x.Position}   rotation {x.Rotation}   scale {x.Scale}"),
                    .. Describe(x.Data),
                    new($"Payload {x.Payload.Length} bytes   {x.Diagnostic}"),
                ]
        );

    AssetNode[] Cutscene()
    {
        var cut = CutbFile.Read(bytes);
        return
        [
            new(
                $"CUTB   {cut.Nodes.Length} nodes"
                    + (cut.RestoredLineEndings ? "   (offsets after CRLF repair)" : "")
            ),
            .. cut.Nodes.Select(node => new AssetNode(
                $"{node.Tag}   @ 0x{node.Offset:X}   {node.Body.Length} bytes   declared {node.DeclaredSize}",
                () =>
                    node.Content switch
                    {
                        CutsceneContent.InvalidTimeline invalid =>
                        [
                            new($"Invalid timeline at 0x{node.Offset:X}   {invalid.Reason}"),
                        ],
                        CutsceneContent.Timeline { File: var timeline } => TimelineNodes(
                            timeline,
                            node.Offset
                        ),
                        CutsceneScene s =>
                        [
                            new(s.Level),
                            new($"Origin {s.Origin}"),
                            Values("Entries", s.Entries),
                        ],
                        CutsceneContent.Resources { Items: var r } =>
                        [
                            ListNode("Resources", r, x => Link($"{x.Unknown}", x.Path)),
                        ],
                        CutsceneContent.Participants { Items: var actors } =>
                        [
                            ListNode(
                                "Participants",
                                actors,
                                participant => LayerNode(participant.Instance!)
                            ),
                        ],
                        CutsceneContent.Groups { Items: var g } =>
                        [
                            ListNode("Groups", g, x => Values($"Group {x.Id}", x.Records)),
                        ],
                        CutsceneContent.Links { Items: var links } =>
                        [
                            ListNode(
                                "Records",
                                links,
                                x =>
                                    Values(
                                        $"@ {x.Offset}   {x.Kind}   timeline {x.Timeline}   inputs {x.Inputs}",
                                        x.Routes.SelectMany(route => route.Targets).ToArray()
                                    )
                            ),
                        ],
                        CutsceneContent.Tracks { Items: var tracks } =>
                        [
                            ListNode(
                                "Tracks",
                                tracks,
                                x => Values($"Lane {x.Lane}   ID {x.Id}", x.Values)
                            ),
                        ],
                        CutsceneContent.Sheet sheet => [Values(node.Tag, sheet.Name)],
                        _ => [new(Hex(node.Offset, node.Body.Length))],
                    }
            )),
        ];
    }

    AssetNode[] Environments()
    {
        var env = EnvironmentFile.Read(bytes);
        return
        [
            Values($"ENVS v{env.Version}   switches", env.Switches),
            ListNode(
                "Weather",
                env.Weather,
                w =>
                    new(
                        $"#{w.Id}   length {w.Length}   weight {w.Weight}",
                        () =>
                            [
                                Link("Path", w.Path),
                                Link("Alternate", w.Alternate),
                                ListNode(
                                    "Sets",
                                    w.Sets,
                                    s =>
                                        ListNode(
                                            $"{s.Kind}   {s.Name}",
                                            s.Keys,
                                            k =>
                                                new(
                                                    $"Time {k.Time}   @ 0x{k.Offset:X}",
                                                    () => Describe(k.Values)
                                                )
                                        )
                                ),
                            ]
                    )
            ),
        ];
    }

    AssetNode[] Ambient()
    {
        var light = AmbFile.Read(bytes);
        return
        [
            Values($"AMB v{light.Version}   sky visibility", light.Visibility),
            ListNode(
                "Tracks",
                light.Tracks,
                t =>
                    new(
                        $"#{t.Id}   {t.Samples.Length} samples",
                        () =>
                            AssetNode.Pages(
                                t.Samples.Length,
                                i =>
                                {
                                    var sample = t.Samples.Span[i];
                                    return Values(
                                        $"#{i}   seconds {sample.Seconds}",
                                        sample.Coefficients
                                    );
                                }
                            )
                    )
            ),
        ];
    }

    AssetNode[] Grass(bool grid)
    {
        if (!grid)
        {
            var zone = GzdFile.Read(bytes);
            return
            [
                new($"GZD   capacity {zone.Capacity}   layers {zone.Layers}"),
                Values("Colors", zone.Colors),
                ListNode("Models", zone.Models, s => Link("Model", s)),
                Values("Cells", zone.Cells),
            ];
        }
        var g = GgdFile.Read(bytes);
        return
        [
            new($"GGD   origin {g.Origin}   yaw {g.YawMin} – {g.YawMax}"),
            ListNode(
                "Chunks",
                g.Chunks,
                c =>
                    new(
                        $"{c.Min} – {c.Max}",
                        () => [Values("Counts", c.Counts), Values("Placements", c.Placements)]
                    )
            ),
        ];
    }

    AssetNode[] Equipment(string ext)
    {
        if (ext == ".eqdp")
        {
            var table = new EqdpFile(bytes);
            return
            [
                new($"EQDP   version {ReadByte(0)}   block size {table.BlockSize}"),
                .. AssetNode.Pages(
                    table.Count,
                    i =>
                        new(
                            $"Set {i}   0x{table.Entry(i):X4}",
                            () =>
                                Enumerable
                                    .Range(0, 5)
                                    .Select(j => new AssetNode(
                                        $"Slot {j}   material {table.Slot(i, j).Material}   model {table.Slot(i, j).Model}"
                                    ))
                        )
                ),
            ];
        }
        var sets = new EquipmentFile(bytes);
        return
        [
            new($"{ext}   control 0x{sets.Control:X16}"),
            .. AssetNode.Pages(
                10240,
                i =>
                    new(
                        $"Set {i}   {(ext == ".eqp" ? sets.Flags(i).ToString() : sets.Gimmick(i).ToString())}"
                    )
            ),
        ];
    }

    AssetNode[] Profiles()
    {
        var table = SpmFile.Read(bytes);
        return
        [
            Values("Columns", table.Columns),
            ListNode(
                "Profiles",
                table.Profiles,
                p =>
                    new(
                        $"Table {p.Table:X8}   profile {p.Index}",
                        () =>
                            AssetNode.Pages(
                                p.Values.Length,
                                i =>
                                {
                                    var c = table.Columns[i];
                                    uint v = p.Values[i];
                                    return new(
                                        $"{c.Id:X8}   {c.Type}   "
                                            + (
                                                c.Type switch
                                                {
                                                    ShaderCellType.Float => BitConverter
                                                        .UInt32BitsToSingle(v)
                                                        .ToString("G7"),
                                                    ShaderCellType.Name => $"0x{v:X8}",
                                                    _ => v.ToString(),
                                                }
                                            )
                                    );
                                }
                            )
                    )
            ),
        ];
    }

    AssetNode[] DictionaryNodes()
    {
        var dic = DicFile.Read(bytes);
        return
        [
            Values("Skipped", dic.Skipped),
            Values("Replacements", dic.Replacements),
            ListNode("Lists", dic.Lists, x => Values(x.Blocked ? "Blocked" : "Allowed", x.Words)),
        ];
    }

    AssetNode[] CharacterColors()
    {
        var data = CmpFile.Read(bytes);
        AssetNode Shared(string label, MakePalettes colors) =>
            new(
                label,
                () =>
                    [
                        Values("Eyes", colors.Eyes),
                        Values("Highlights", colors.Highlights),
                        Values("Lips", colors.Lips),
                        Values("Features", colors.Features),
                        Values("Face paint", colors.FacePaint),
                        Values("Unused eyes A", colors.UnusedEyesA),
                        Values("Unused eyes B", colors.UnusedEyesB),
                        Values("Unused eyes C", colors.UnusedEyesC),
                        Values("Unused features", colors.UnusedFeatures),
                    ]
            );
        return
        [
            Shared("Model", data.Model),
            Shared("Interface", data.Interface),
            new(
                "Clans",
                () =>
                    data
                        .Clans.Select(
                            (c, i) =>
                                new AssetNode(
                                    $"Tribe {i / 2 + 1}   gender {i % 2}",
                                    () =>
                                        [
                                            Values("Skin", c.Skin),
                                            Values("Hair", c.Hair),
                                            Values("Sheen", c.Sheen),
                                            Values("Interface skin", c.InterfaceSkin),
                                            Values("Interface hair", c.InterfaceHair),
                                        ]
                                )
                        )
                        .ToArray()
            ),
            Values("Scales", data.Scales),
        ];
    }
}
