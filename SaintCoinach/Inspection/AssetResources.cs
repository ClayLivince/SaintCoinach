#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Graphics.Preview;

namespace SaintCoinach.Inspection;

public sealed partial class AssetInspector
{
    AssetNode[] Eid()
    {
        var eid = EidFile.Read(bytes);
        return
        [
            new(
                $"EID   v{Reverse(4)}   {(eid.Radians ? "rad" : "deg")}   raw @0x0C {eid.Unknown:X8}"
            ),
            Values("Bind points", eid.Points),
        ];
    }

    static AssetNode Layers(AnimationLayer[] layers) =>
        ListNode("Animation layers", layers, l => Values($"Layer {l.Id} bones", l.Bones));

    AssetNode[] SkeletonParameters()
    {
        var doc = Inspection.SkpFile.Read(bytes);
        var parts = new List<AssetNode>
        {
            new($"SKP   v{doc.Version}   {doc.Sections}"),
            new($"CCD 0x{doc.CcdOffset:X}   foot IK 0x{doc.FootOffset:X}"),
            Layers(doc.Layers),
            Values("Look-at parameters", doc.Parameters),
            ListNode("Look-at groups", doc.Groups, g => Values(g.Name, g.Elements)),
        };
        if (doc.Slope is { } slope)
            parts.Add(Values($"Slope   angles {slope.Angles}", slope.Points));
        return parts.ToArray();
    }

    AssetNode[] Skeleton()
    {
        var doc = Graphics.SklbFile.Read(bytes);
        int havok = Size - doc.Havok.Length;
        return
        [
            new($"SKLB   v{doc.Version}"),
            new(
                $"Havok   0x{havok:X}   {doc.Havok.Length:N0} bytes",
                () => new Havok(bytes, havok, Size).Inspect()
            ),
            new($"Character {doc.Character}"),
            Values("Mapper IDs", doc.Mappers),
            Values("LOD bone counts", doc.LodBoneCounts),
            Values("Connect bones", doc.ConnectBones),
            Layers(doc.Layers),
            Table(
                "Header words",
                8,
                (havok - 8) / 4,
                4,
                (offset, i) => new($"0x{offset:X}   {ReadUInt16(offset)}, {ReadUInt16(offset + 2)}")
            ),
        ];
    }

    AssetNode[] Pbd()
    {
        var doc = PbdFile.Read(bytes);
        return
        [
            ListNode(
                "PBD deformers",
                doc.Deformers,
                d =>
                    Values(
                        $"Skeleton {d.Id}   connection {d.Node}   scale {d.Scale}",
                        d.Bones ?? []
                    )
            ),
            Values("Connections", doc.Nodes),
        ];
    }

    AssetNode[] Attachments()
    {
        var table = AtchFile.Read(bytes);
        return
        [
            ListNode(
                "ATCH points",
                table.Points,
                p => Values($"{p.Tag}   accessory {p.Accessory}   states", p.States)
            ),
        ];
    }

    public static Description DescribeModel(
        Graphics.ModelDefinition definition,
        Graphics.Scene.Scene rendered
    )
    {
        var paths = new System.Collections.Generic.HashSet<string>(
            StringComparer.OrdinalIgnoreCase
        );
        foreach (
            var material in rendered
                .Parts.Select(mesh => mesh.Surface)
                .OfType<StudioMaterial>()
                .Distinct()
        )
        {
            if (!string.IsNullOrWhiteSpace(material.Path))
                paths.Add(material.Path);
            if (material.BindingInfo == null)
                continue;
            foreach (var slot in material.BindingInfo.Slots)
            {
                string? path = slot.ResolvedPath ?? slot.RequestedPath;
                if (!string.IsNullOrWhiteSpace(path))
                    paths.Add(path);
            }
        }
        foreach (var material in definition.Materials)
            if (
                !string.IsNullOrWhiteSpace(material.Name)
                && !paths.Any(path =>
                    path.EndsWith(material.Name, StringComparison.OrdinalIgnoreCase)
                )
            )
                paths.Add(material.Name);
        return new(
            Model(definition),
            paths.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray()
        );
    }

    public static AssetNode[] Model(SaintCoinach.Graphics.ModelDefinition def)
    {
        AssetNode Rows(string label, int count, Func<int, AssetNode> row) =>
            new($"{label}   ({count})", () => AssetNode.Pages(count, row));
        AssetNode Mesh(int i)
        {
            var h = def.MeshHeaders[i];
            var elements = def.VertexFormats[i].Elements;
            return new(
                $"Mesh {i}   {h.VertexCount:N0} vertices   {h.IndexCount / 3:N0} triangles",
                () =>
                    [
                        new(
                            $"Material {h.MaterialIndex}   bone palette {h.BoneListIndex}   index offset {h.IndexBufferOffset}"
                        ),
                        Rows(
                            "Streams",
                            h.VertexBufferCount & 3,
                            j =>
                                new(
                                    $"#{j}   offset {h.VertexOffsets[j]}   stride {h.BytesPerVertexPerBuffer[j]}"
                                )
                        ),
                        Rows(
                            "Vertex layout",
                            elements.Length,
                            j =>
                            {
                                var e = elements[j];
                                return new(
                                    $"{e.Attribute}   {e.DataType}   stream {e.SourcePart} +{e.Offset}"
                                );
                            }
                        ),
                        Rows(
                            "Submeshes",
                            h.PartCount,
                            j =>
                            {
                                var p = def.MeshPartHeaders[h.PartOffset + j];
                                return new(
                                    $"#{j}   indices {p.IndexOffset} +{p.IndexCount}   attribute mask 0x{p.AttributesMask:X8}   bones {p.BoneReferenceOffset} +{p.BoneReferenceCount}"
                                );
                            }
                        ),
                    ]
            );
        }
        return
        [
            new(
                $"MDL   0x{def.File.Version:X8}   {def.MeshHeaders.Length} meshes   {def.BoneNames.Length} bones"
            ),
            .. def.AvailableQualities.Select(lod =>
            {
                var h = def.ModelHeaders[(int)lod];
                return Rows(
                    $"LOD {lod}   vertices {h.VertexDataSize:N0} B   indices {h.IndexDataSize:N0} B",
                    h.MeshCount,
                    i => Mesh(h.MeshOffset + i)
                );
            }),
            Values("Extra LODs", def.ExtraLods),
            Values("Neck morphs", def.NeckMorphs),
            Values("Face vertices", def.FaceVertices),
            ListNode(
                "Shapes",
                def.Shapes,
                shape =>
                    Rows(
                        shape.Name,
                        shape.Levels.Length,
                        lod =>
                            ListNode(
                                $"LOD {lod}",
                                shape.Levels[lod].ToArray(),
                                m => Values($"Mesh start {m.StartIndex}", m.Values.ToArray())
                            )
                    )
            ),
            Rows(
                "Culling grid",
                def.CullingGrid.Length,
                j => new($"{def.CullingGrid[j].PointA} to {def.CullingGrid[j].PointB}")
            ),
            Rows("Materials", def.Materials.Length, i => new($"#{i}   {def.Materials[i].Name}")),
            Rows(
                "Attributes",
                def.Attributes.Length,
                i => new($"0x{def.Attributes[i].AttributeMask:X8}   {def.Attributes[i].Name}")
            ),
            Rows("Bones", def.BoneNames.Length, i => new($"#{i}   {def.BoneNames[i]}")),
            Rows(
                "Bone palettes",
                def.BoneLists.Length,
                i =>
                {
                    var list = def.BoneLists[i];
                    return Rows(
                        $"#{i}",
                        (int)Math.Min(list.ActualCount, list.Bones.Length),
                        j =>
                        {
                            int id = list.Bones[j];
                            return new($"[{j}]   #{id}   {def.BoneNames.ElementAtOrDefault(id)}");
                        }
                    );
                }
            ),
        ];
    }

    AssetNode[] Physics()
    {
        var doc = PhybFile.Read(bytes);
        var result = new List<AssetNode>
        {
            new($"PHYB   v{doc.Version:X8}   type {doc.DataType}"),
            ListNode(
                "Shapes",
                doc.Shapes,
                shape =>
                    shape switch
                    {
                        PhysicsEllipsoid e => Values(e.ToString(), e.Offsets),
                        PhysicsTriangle t => Values(t.ToString(), t.UnknownA),
                        _ => new(shape.ToString()),
                    }
            ),
            ListNode(
                "Simulators",
                doc.Simulators,
                s =>
                    new(
                        $"Group {s.Group}   {s.Flags}",
                        () =>
                            [
                                new(
                                    $"Gravity {s.Gravity}   wind {s.Wind}   constraint loops {s.ConstraintLoops}   collision loops {s.CollisionLoops}"
                                ),
                                Values("Objects", s.Objects),
                                Values("Links", s.Links),
                                ListNode(
                                    "Chains",
                                    s.Chains,
                                    c =>
                                        new(
                                            c.ToString(),
                                            () =>
                                                [
                                                    Values("Nodes", c.Nodes),
                                                    Values("Collisions", c.Collisions),
                                                ]
                                        )
                                ),
                                Values("Connectors", s.Connectors),
                                Values("Attractors", s.Attractors),
                                Values("Pins", s.Pins),
                                Values("Springs", s.Springs),
                                Values("Post alignment", s.Alignments),
                            ]
                    )
            ),
        };
        if (doc.Extended is { } payload)
            result.Add(
                new(
                    $"EPHB   {payload.Length} bytes",
                    () =>
                    {
                        var flat = new FlatTables(payload, "EPHB");
                        return [Values("Root fields", flat.Slots(flat.Root))];
                    }
                )
            );
        return result.ToArray();
    }

    AssetNode[] Kdb()
    {
        var doc = KdbFile.Read(bytes);
        AssetNode Node(KdbOperation op) =>
            new(
                $"#{op.Id}   {op.Kind}   0x{op.Hash:X8}",
                () =>
                    op.Link is { } link
                        ?
                        [
                            new(
                                $"Source #{link.Source.Operation}   slot {link.Source.Slot}   hash {link.Source.Hash:X8}"
                            ),
                            new(
                                $"Target #{link.Target.Operation}   slot {link.Target.Slot}   hash {link.Target.Hash:X8}   input {link.Input}"
                            ),
                            new($"Coefficient {link.Coefficient:G8}"),
                        ]
                        :
                        [
                            new(
                                $"Body 0x{op.BodyOffset:X}   flags 0x{op.FlagsA:X8}   0x{op.FlagsB:X8}"
                            ),
                            new(Hex(op.BodyOffset, Math.Min(32, Size - op.BodyOffset))),
                        ]
            );
        return
        [
            new($"KDB   {doc.Major}.{doc.Minor}.{doc.Revision}   name hash 0x{doc.NameHash:X8}"),
            ListNode(
                "Arrays",
                doc.Arrays,
                table =>
                    table.Type switch
                    {
                        0 => ListNode("Operations", table.Operations, Node),
                        5 => Values("Coordinates", table.Coordinates),
                        _ => new($"Type {table.Type}   count {table.Count}   @ 0x{table.Offset:X}"),
                    }
            ),
        ];
    }

    AssetNode[] Imc()
    {
        var doc = new Graphics.ImcFile(bytes);
        return
        [
            new(
                $"IMC   mask 0x{doc.PartMask:X4}   declared {doc.VariantCount} + default   entries {doc.Entries.Count}   trailing {doc.TrailingBytes}"
            ),
            new(
                "Entries",
                () =>
                    AssetNode.Pages(
                        doc.Entries.Count,
                        j =>
                        {
                            var v = doc.Entries[j];
                            string label =
                                doc.Parts.Count == 0
                                    ? $"Unassigned {j}"
                                    : $"Variant {j / doc.Parts.Count}   part {doc.Parts[j % doc.Parts.Count].Bit}";
                            return new(
                                $"{label}   material {v.MaterialId}   decal {v.DecalId}   mask 0x{v.AttributeMask:X3}   sound {v.SoundId}   VFX {v.VfxId}   animation {v.MaterialAnimationId}"
                            );
                        }
                    )
            ),
        ];
    }

    AssetNode[] Material()
    {
        var doc = Graphics.MtrlFile.Read(bytes);
        relatedFiles.UnionWith(
            doc.Textures.Select(texture => texture.Path)
                .Where(path => !string.IsNullOrWhiteSpace(path))
        );
        return
        [
            new($"MTRL   v{doc.Version:X}   {doc.Shader}   flags 0x{doc.ShaderFlags:X}"),
            ListNode("Textures", doc.Textures, t => Link($"0x{t.Flags:X}", t.Path)),
            Values("UV sets", doc.UvSets),
            Values("Color sets", doc.ColorSets),
            ListNode(
                "Color table",
                doc.Colors,
                row =>
                    new(
                        $"Diffuse {row.Diffuse}   specular {row.Specular}   emissive {row.Emissive}   {row.Dye}",
                        () => [Values("Half values", row.Values)]
                    )
            ),
            ListNode(
                "Shader keys",
                doc.ShaderKeys,
                k => new($"{k.Category:X8}   →   {k.Value:X8}")
            ),
            ListNode(
                "Constants",
                doc.Constants,
                c =>
                    doc.ConstantValues(c) is { } v
                        ? Values($"0x{c.Id:X8}", v)
                        : new($"0x{c.Id:X8}   outside parameter block")
            ),
            ListNode(
                "Samplers",
                doc.Samplers,
                s =>
                    new(
                        $"0x{s.ParameterId:X8}   texture {s.BoundTexture?.ToString() ?? "unbound"}   {s.AddressU}/{s.AddressV}/{s.AddressW}   LOD {s.LodBias}   flags 0x{s.Flags:X8}"
                    )
            ),
        ];
    }

    AssetNode[] Stains() =>
        [
            ListNode(
                "Dye templates",
                StmFile.Read(bytes).Rows,
                t =>
                    new(
                        $"Template {t.Key}",
                        () =>
                            AssetNode.Pages(
                                254,
                                i =>
                                    Values(
                                        $"Stain {i + 1}",
                                        t.Columns.Select(c => c.Value(i + 1)).ToArray()
                                    )
                            )
                    )
            ),
        ];

    AssetNode[] Shader()
    {
        var doc = ShaderFile.Read(bytes);
        var result = new List<AssetNode>
        {
            new($"{Tag(0)}   version 0x{doc.Version:X}   {doc.DirectX}"),
            new($"Bytecode 0x{ReadUInt32(16):X}   names 0x{ReadUInt32(20):X}"),
        };
        foreach (var group in doc.Programs.GroupBy(x => x.Stage))
            result.Add(
                ListNode(
                    group.Key + " shaders",
                    group.ToArray(),
                    program =>
                        new(
                            $"0x{program.Offset:X}   {program.Blob.Length:N0} bytes",
                            () =>
                                program
                                    .Bindings()
                                    .Select(r => new AssetNode(
                                        $"{r.Band}   {r.Name}   slot {r.Slot}   size/index {r.Size}   kind {r.Kind}   ID 0x{r.Id:X8}"
                                    ))
                        )
                )
            );
        if (doc.Package is { } packageData)
        {
            result.AddRange([
                Values("Parameters", packageData.Parameters),
                Values("Defaults", packageData.Defaults.ToArray()),
                Values("Constants", packageData.Constants),
                Values("Samplers", packageData.Samplers),
                Values("Textures", packageData.Textures),
                Values("UAVs", packageData.Uavs),
                Values("System keys", packageData.SystemKeys),
                Values("Scene keys", packageData.SceneKeys),
                Values("Material keys", packageData.MaterialKeys),
                new($"Technique {packageData.Technique:X8}   subview {packageData.Subview:X8}"),
                ListNode(
                    "Nodes",
                    packageData.Nodes,
                    n =>
                        new(
                            $"ID {n.Id:X8}",
                            () => [Values("Keys", n.Keys), Values("Passes", n.Passes)]
                        )
                ),
                Values("Aliases", packageData.Aliases),
                ListNode(
                    "Clusters",
                    packageData.Clusters,
                    c =>
                        ListNode(
                            $"ID {c.Id:X8}",
                            c.Groups,
                            g => Values($"Group {g.Index}   aliases {g.Count}", g.Data)
                        )
                ),
            ]);
        }
        return result.ToArray();
    }

    AssetNode[] Excel()
    {
        int Big(int offset) =>
            BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(CheckRange(offset, 4)));
        return
        [
            new($"EXDF   data {Big(12):N0} bytes"),
            Table(
                "Rows",
                32,
                Big(8) / 8,
                8,
                (offset, i) =>
                {
                    int recordOffset = Big(offset + 4),
                        len = Big(recordOffset);
                    CheckRange(recordOffset + 6, len);
                    return new(
                        $"Row {Big(offset)}   0x{recordOffset:X}   {len} bytes   subrows {BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(recordOffset + 4))}",
                        () => [new(Hex(recordOffset + 6, len))]
                    );
                }
            ),
        ];
    }

    AssetNode[] Font()
    {
        var font = FdtFile.Read(bytes);
        return
        [
            new(
                $"FDT   {font.Size} pt   {font.Width} × {font.Height}   line height {font.LineHeight}   ascent {font.Ascent}"
            ),
            Values("Glyphs", font.Glyphs),
            Values("Kerning", font.Kerning),
        ];
    }
}
