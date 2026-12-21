#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SaintCoinach.Inspection;

[Flags]
public enum UldFlags : ushort
{
    Visible = 1,
    Enabled = 2,
    Clip = 4,
    Fill = 8,
    Top = 16,
    Bottom = 32,
    Left = 64,
    Right = 128,
    Collision = 256,
}

public enum UldComponentKind : byte
{
    Base,
    Button,
    Window,
    CheckBox,
    RadioButton,
    GaugeBar,
    Slider,
    TextInput,
    NumericInput,
    List,
    DropDownList,
    Tab,
    TreeList,
    ScrollBar,
    ListItemRenderer,
    Icon,
    IconText,
    DragDrop,
    GuildLeveCard,
    TextNineGrid,
    JournalCanvas,
    Multipurpose,
    Map,
    Preview,
    HoldButton,
    Portrait,
    XbmItem,
    XbmContentStageEventMap,
}

public enum UldUsage : ushort
{
    Position,
    Rotation,
    Scale,
    Alpha,
    NodeColor,
    TextColor,
    EdgeColor,
}

public enum UldKeyKind : ushort
{
    Float1,
    Float2,
    Float3,
    SByte1,
    SByte2,
    SByte3,
    Byte1,
    Byte2,
    Byte3,
    Short1,
    Short2,
    Short3,
    UShort1,
    UShort2,
    UShort3,
    Int1,
    Int2,
    Int3,
    UInt1,
    UInt2,
    UInt3,
    Bool1,
    Bool2,
    Bool3,
    Color,
    Label,
}

public sealed record UldTexture(uint Id, string Path, uint Icon, byte? ThemeMask);

public sealed record UldPart(uint Texture, ushort X, ushort Y, ushort Width, ushort Height);

public sealed record UldParts(uint Id, UldPart[] Parts);

public sealed record UldComponent(
    uint Id,
    byte IgnoreInput,
    byte DragArrow,
    byte DropArrow,
    UldComponentKind Kind,
    ReadOnlyMemory<byte> Parameters,
    UldNode[] Nodes
);

public sealed record UldWidget(
    uint Id,
    byte Alignment,
    byte ThemedAssets,
    short X,
    short Y,
    UldNode[] Nodes
);

public sealed record UldTimeline(uint Id, UldAnimation[] Animations, UldAnimation[] Labels);

public sealed record UldAnimation(uint Start, uint End, UldKeys[] Groups);

public sealed record UldKeys(
    UldUsage Usage,
    UldKeyKind Kind,
    ushort Count,
    ReadOnlyMemory<byte> Data
)
{
    public int? Stride => Count != 0 && Data.Length % Count == 0 ? Data.Length / Count : null;
}

public abstract record UldPayload;

public sealed record UldImage(
    uint Parts,
    uint Part,
    byte FlipX,
    byte FlipY,
    byte Wrap,
    byte Unknown
) : UldPayload;

public sealed record UldText(
    uint TextId,
    uint Color,
    byte Alignment,
    byte Font,
    byte FontSize,
    uint EdgeColor,
    byte Flags,
    byte Sheet,
    byte CharSpacing,
    byte LineSpacing,
    byte Flags2
) : UldPayload;

public sealed record UldNineGrid(
    uint Parts,
    uint Part,
    byte PartsType,
    byte RenderType,
    short Top,
    short Bottom,
    short Left,
    short Right,
    byte Blend,
    byte Unknown
) : UldPayload;

public sealed record UldCounter(
    uint Parts,
    byte Part,
    byte NumberWidth,
    byte CommaWidth,
    byte SpaceWidth,
    ushort Alignment,
    ushort Unknown
) : UldPayload;

public sealed record UldCollision(ushort Kind, ushort Unknown, int X, int Y, uint Radius)
    : UldPayload;

public sealed record UldMask(uint Parts, uint Part) : UldPayload;

public sealed record UldInstance(
    int Component,
    byte Index,
    byte Up,
    byte Down,
    byte Left,
    byte Right,
    byte Cursor,
    byte Flags,
    byte Unknown,
    short X,
    short Y
) : UldPayload;

public sealed record UldNode(
    uint Id,
    int Parent,
    int Next,
    int Previous,
    int Child,
    int Type,
    short TabIndex,
    short X,
    short Y,
    ushort Width,
    ushort Height,
    float Rotation,
    float ScaleX,
    float ScaleY,
    short OriginX,
    short OriginY,
    ushort Priority,
    UldFlags Flags,
    short MultiplyR,
    short MultiplyG,
    short MultiplyB,
    short AddR,
    short AddG,
    short AddB,
    byte Alpha,
    byte ClipCount,
    ushort Timeline,
    UldPayload? Payload,
    ReadOnlyMemory<byte> Raw
);

public sealed record UldFile(
    string Version,
    UldTexture[] Textures,
    UldParts[] PartLists,
    UldComponent[] Components,
    UldTimeline[] Timelines,
    UldWidget[] Widgets
)
{
    // Variable-length records always own their children. A malformed child must not consume its sibling.
    static T[] Sequence<T>(
        AssetBuffer b,
        int p,
        int count,
        int min,
        Func<int, int> size,
        Func<AssetBuffer, T> parse
    )
    {
        if (count < 0 || count > 200000 || count > (b.Length - p) / min)
            throw new InvalidDataException("Invalid ULD count");
        var rows = new T[count];
        for (int j = 0; j < count; j++)
        {
            b.Check(p, min);
            int length = size(p);
            if (length < min)
                throw new InvalidDataException("Short ULD record");
            rows[j] = parse(b.Slice(p, length));
            p += length;
        }
        return rows;
    }

    public static UldFile Read(ReadOnlyMemory<byte> bytes, bool atlasOnly = false)
    {
        var reader = new AssetBuffer(bytes);
        if (reader.Tag(0) != "uldh")
            throw new InvalidDataException("Expected ULD");
        int[] offsets = new int[5];
        foreach (int section in new[] { reader.ReadInt32(8), reader.ReadInt32(12) }.Distinct())
        {
            if (section == 0)
                continue;
            reader.Check(section, 36);
            if (reader.Tag(section) != "atkh")
                throw new InvalidDataException("Expected ATK section");
            for (int j = 0; j < 5; j++)
            {
                int offset = reader.ReadInt32(section + 8 + 4 * j);
                if (offset == 0 || offsets[j] != 0)
                    continue;
                if (offset < 0 || offset > reader.Length - section)
                    throw new InvalidDataException("Invalid ATK offset");
                offsets[j] = section + offset;
            }
        }
        T[] List<T>(
            int index,
            string magic,
            int min,
            Func<int, int> size,
            Func<AssetBuffer, T> parse
        )
        {
            int p = offsets[index];
            if (p == 0 || atlasOnly && index > 1)
                return [];
            reader.Check(p, 16);
            if (reader.Tag(p) != magic)
                throw new InvalidDataException("Expected " + magic);
            return Sequence(reader, p + 16, reader.ReadInt32(p + 8), min, size, parse);
        }
        int version = 0;
        if (
            offsets[0] != 0
            && !int.TryParse(
                reader.Tag(offsets[0] + 4),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out version
            )
        )
            throw new InvalidDataException("Invalid ULD texture version");
        return new(
            reader.Tag(4),
            List(
                0,
                "ashd",
                52,
                _ => version > 100 ? 56 : 52,
                tableReader => new UldTexture(
                    tableReader.ReadUInt32(0),
                    Encoding.UTF8.GetString(tableReader.Data.Span.Slice(4, 44)).Split('\0')[0],
                    tableReader.ReadUInt32(48),
                    version > 100 ? tableReader.ReadByte(52) : null
                )
            ),
            List(
                1,
                "tphd",
                12,
                p => reader.ReadInt32(p + 8),
                tableReader => new UldParts(
                    tableReader.ReadUInt32(0),
                    tableReader.Rows(
                        12,
                        tableReader.ReadInt32(4),
                        12,
                        recordOffset => new UldPart(
                            tableReader.ReadUInt32(recordOffset),
                            tableReader.ReadUInt16(recordOffset + 4),
                            tableReader.ReadUInt16(recordOffset + 6),
                            tableReader.ReadUInt16(recordOffset + 8),
                            tableReader.ReadUInt16(recordOffset + 10)
                        )
                    )
                )
            ),
            List(
                2,
                "cohd",
                16,
                p => reader.ReadUInt16(p + 12),
                tableReader => new UldComponent(
                    tableReader.ReadUInt32(0),
                    tableReader.ReadByte(4),
                    tableReader.ReadByte(5),
                    tableReader.ReadByte(6),
                    (UldComponentKind)tableReader.ReadByte(7),
                    tableReader.Slice(16, tableReader.ReadUInt16(14) - 16).Data,
                    Nodes(tableReader, tableReader.ReadUInt16(14), tableReader.ReadInt32(8))
                )
            ),
            List(3, "tlhd", 12, p => reader.ReadInt32(p + 4), Timeline),
            List(
                4,
                "wdhd",
                16,
                p => reader.ReadUInt16(p + 14),
                tableReader => new UldWidget(
                    tableReader.ReadUInt32(0),
                    tableReader.ReadByte(4),
                    tableReader.ReadByte(5),
                    tableReader.ReadInt16(8),
                    tableReader.ReadInt16(10),
                    Nodes(tableReader, 16, tableReader.ReadUInt16(12))
                )
            )
        );
    }

    static UldTimeline Timeline(AssetBuffer t)
    {
        int split = t.ReadUInt16(8);
        var all = Sequence(
            t,
            12,
            split + t.ReadUInt16(10),
            16,
            offset => t.ReadInt32(offset + 8),
            a => new UldAnimation(
                a.ReadUInt32(0),
                a.ReadUInt32(4),
                Sequence(
                    a,
                    16,
                    a.ReadInt32(12),
                    8,
                    recordOffset => a.ReadUInt16(recordOffset + 4),
                    k => new UldKeys(
                        (UldUsage)k.ReadUInt16(0),
                        (UldKeyKind)k.ReadUInt16(2),
                        k.ReadUInt16(6),
                        k.Data[8..]
                    )
                )
            )
        );
        return new(t.ReadUInt32(0), all[..split], all[split..]);
    }

    static UldNode[] Nodes(AssetBuffer t, int start, int count) =>
        Sequence(
            t,
            start,
            count,
            88,
            offset => t.ReadUInt16(offset + 24),
            n =>
            {
                var d = n.Slice(88, n.Length - 88);
                int type = n.ReadInt32(20);
                UldPayload? payload = type switch
                {
                    2 when d.Length >= 12 => new UldImage(
                        d.ReadUInt32(0),
                        d.ReadUInt32(4),
                        d.ReadByte(8),
                        d.ReadByte(9),
                        d.ReadByte(10),
                        d.ReadByte(11)
                    ),
                    3 when d.Length >= 24 => new UldText(
                        d.ReadUInt32(0),
                        d.ReadUInt32(4),
                        d.ReadByte(8),
                        d.ReadByte(10),
                        d.ReadByte(11),
                        d.ReadUInt32(12),
                        d.ReadByte(16),
                        d.ReadByte(17),
                        d.ReadByte(18),
                        d.ReadByte(19),
                        d.ReadByte(20)
                    ),
                    4 when d.Length >= 20 => new UldNineGrid(
                        d.ReadUInt32(0),
                        d.ReadUInt32(4),
                        d.ReadByte(8),
                        d.ReadByte(9),
                        d.ReadInt16(10),
                        d.ReadInt16(12),
                        d.ReadInt16(14),
                        d.ReadInt16(16),
                        d.ReadByte(18),
                        d.ReadByte(19)
                    ),
                    5 when d.Length >= 12 => new UldCounter(
                        d.ReadUInt32(0),
                        d.ReadByte(4),
                        d.ReadByte(5),
                        d.ReadByte(6),
                        d.ReadByte(7),
                        d.ReadUInt16(8),
                        d.ReadUInt16(10)
                    ),
                    8 when d.Length >= 16 => new UldCollision(
                        d.ReadUInt16(0),
                        d.ReadUInt16(2),
                        d.ReadInt32(4),
                        d.ReadInt32(8),
                        d.ReadUInt32(12)
                    ),
                    10 when d.Length >= 8 => new UldMask(d.ReadUInt32(0), d.ReadUInt32(4)),
                    >= 1000 when d.Length >= 12 => new UldInstance(
                        type,
                        d.ReadByte(0),
                        d.ReadByte(1),
                        d.ReadByte(2),
                        d.ReadByte(3),
                        d.ReadByte(4),
                        d.ReadByte(5),
                        d.ReadByte(6),
                        d.ReadByte(7),
                        d.ReadInt16(8),
                        d.ReadInt16(10)
                    ),
                    _ => null,
                };
                return new UldNode(
                    n.ReadUInt32(0),
                    n.ReadInt32(4),
                    n.ReadInt32(8),
                    n.ReadInt32(12),
                    n.ReadInt32(16),
                    type,
                    n.ReadInt16(26),
                    n.ReadInt16(44),
                    n.ReadInt16(46),
                    n.ReadUInt16(48),
                    n.ReadUInt16(50),
                    n.ReadSingle(52),
                    n.ReadSingle(56),
                    n.ReadSingle(60),
                    n.ReadInt16(64),
                    n.ReadInt16(66),
                    n.ReadUInt16(68),
                    (UldFlags)n.ReadUInt16(70),
                    n.ReadInt16(72),
                    n.ReadInt16(74),
                    n.ReadInt16(76),
                    n.ReadInt16(78),
                    n.ReadInt16(80),
                    n.ReadInt16(82),
                    n.ReadByte(84),
                    n.ReadByte(85),
                    n.ReadUInt16(86),
                    payload,
                    n.Data
                );
            }
        );
}
