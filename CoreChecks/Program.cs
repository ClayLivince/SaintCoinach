using System.Buffers.Binary;
using SaintCoinach.Ex;
using SaintCoinach.IO;
using SaintCoinach.Xiv;
using ARealmReversed = SaintCoinach.ARealmReversed;
using Ex = SaintCoinach.Ex;

Console.OutputEncoding = new System.Text.UTF8Encoding(false);
if (args is ["--inspect-list", var clientPath, var manifestPath])
{
    StructureChecks.Sweep(clientPath, manifestPath);
    return;
}
if (args is ["--structures", var samples, var summary])
{
    StructureChecks.Samples(samples, summary);
    return;
}
if (args is ["--assets", var sqpackRoot])
{
    AssetChecks.Run(sqpackRoot);
    return;
}
if (args is ["--bench", var root])
{
    AccessBenchmarks.Run(root);
    return;
}
if (args.FirstOrDefault() == "--xiv")
{
    foreach (var path in args.Skip(1))
        XivChecks.Run(path);
    return;
}
if (args.FirstOrDefault() == "--offers")
{
    RuntimeChecks.CheckOffers(args[1]);
    return;
}
if (args.FirstOrDefault() == "--releases")
{
    ReleaseChecks.Run(args[1], args[2], args[3], args[4], args[5]);
    return;
}
if (args.FirstOrDefault() == "--embedded")
{
    RuntimeChecks.CheckEmbedded(args[1]);
    return;
}
if (args.FirstOrDefault() == "--definitions")
{
    RuntimeChecks.Run(args[1], args[2..]);
    return;
}

static void Check(bool ok, string message)
{
    if (!ok)
        throw new Exception(message);
}
static IIndexFile Decode(uint raw, bool secondary)
{
    using var data = new MemoryStream();
    using var writer = new BinaryWriter(data);
    writer.Write(0u);
    if (!secondary)
        writer.Write(0u);
    writer.Write(raw);
    writer.Write(0u);
    data.Position = 0;
    using var reader = new BinaryReader(data);
    return secondary ? new Index2File(default, reader) : new IndexFile(default, reader);
}
foreach (var secondary in new[] { true, false })
{
    var sample = Decode(0x0C5B9DAA, secondary);
    Check(
        sample.DatFile == 5 && sample.Offset == 1658645760L,
        $"dat{sample.DatFile} @ {sample.Offset}"
    );
    for (uint dat = 0; dat < 8; dat++)
        foreach (uint address in new uint[] { 0, 0x20000000, 0x80000000, 0xfffffff0 })
        {
            var file = Decode(address + dat * 2, secondary);
            Check(file.DatFile == dat && file.Offset == address * 8L, "large offset");
        }
}
Console.WriteLine("Index checks passed");
static void CheckExcel()
{
    byte[] data = new byte[58];
    "EXHF"u8.CopyTo(data);
    void Put(int at, ushort value) => BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(at), value);
    void Page(int at, int start, int length)
    {
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(at), start);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(at + 4), length);
    }
    Put(6, 1);
    Put(8, 2);
    Put(10, 2);
    Put(12, 1);
    Put(16, 2);
    Put(32, 0x19);
    Put(36, 0x20);
    Page(40, 10, 2);
    Page(48, 20, 1);
    var h = Ex.Header.Parse("Fixture", data);
    Check(
        h.TryFindPage(10, out _)
            && h.TryFindPage(11, out _)
            && !h.TryFindPage(12, out _)
            && !h.TryFindPage(19, out _)
            && h.TryFindPage(20, out _)
            && !h.TryFindPage(21, out _),
        "page boundaries"
    );
    void Reject(byte[] bytes)
    {
        try
        {
            Ex.Header.Parse("Fixture", bytes);
            throw new Exception("invalid EXH accepted");
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("Fixture")) { }
    }
    Reject(data[..57]);
    Page(48, 11, 1);
    Reject(data);
    Page(48, int.MaxValue, 2);
    Reject(data);
    Page(48, 20, 1);
    Put(34, 1);
    Reject(data);
    Put(34, 0);
    Put(32, 0x7777);
    try
    {
        Ex.Header.Parse("Fixture", data);
        throw new Exception("unknown type accepted");
    }
    catch (NotSupportedException ex) when (ex.Message.Contains("7777") && ex.Message.Contains("#0"))
    { }

    var sheet = new Ex.DataSheet<Ex.Variant2.DataRow>(null, h, Ex.Language.None);
    Ex.ISheet missing = sheet;
    Check(!missing.TryGetRow(15, out _), "gap should not load pages");
    var bytes = new byte[52];
    "EXDF"u8.CopyTo(bytes);
    bytes[11] = 8;
    bytes[35] = 10;
    bytes[39] = 40;
    bytes[43] = 6;
    bytes[45] = 2;
    bytes[47] = 3;
    bytes[48] = 1;
    bytes[49] = 0xff;
    bytes[50] = 0xff;
    bytes[51] = 0x80;
    var page = new Ex.PartialDataSheet<Ex.Variant2.DataRow>(
        sheet,
        new SaintCoinach.Range(10, 2),
        new FixtureFile(bytes)
    );
    var row = page.GetAllRows().Single();
    Check(
        !((Ex.ISheet)page).TryGetRow(11, out _) && !row.TryGetSubRow(0, out _),
        "missing row or subrow"
    );
    Check(
        (bool)row.GetSubRow(3)[0] && !(bool)row.GetSubRow(3)[1] && (bool)row.GetSubRow(65535)[1],
        "sparse subrows and packed bits"
    );
    Console.WriteLine("EXH, sparse page, subrow and packed bool checks passed");
}
CheckExcel();
static void CheckTyped()
{
    byte[] data = new byte[32 + 12 * 4 + 2];
    "EXHF"u8.CopyTo(data);
    data[7] = 40;
    data[9] = 12;
    data[13] = 1;
    data[17] = 1;
    int i = 32;
    foreach (
        var (code, offset) in new[]
        {
            (1, 0),
            (2, 1),
            (3, 2),
            (4, 3),
            (5, 5),
            (6, 7),
            (7, 11),
            (9, 15),
            (10, 19),
            (11, 27),
            (0x1f, 35),
            (0, 36),
        }
    )
    {
        data[i + 1] = (byte)code;
        data[i + 3] = (byte)offset;
        i += 4;
    }
    var header = Header.Parse("Types", data);
    var sheet = new DataSheet<Ex.Variant1.DataRow>(null, header, Language.None);
    var bytes = new byte[90];
    "EXDF"u8.CopyTo(bytes);
    bytes[11] = 8;
    bytes[39] = 40;
    bytes[43] = 43;
    bytes[45] = 1;
    var b = bytes.AsSpan(46);
    b[0] = 1;
    b[1] = 255;
    b[2] = 251;
    b[35] = 64;
    BinaryPrimitives.WriteInt16BigEndian(b[3..], -345);
    BinaryPrimitives.WriteUInt16BigEndian(b[5..], 65000);
    BinaryPrimitives.WriteInt32BigEndian(b[7..], -9876543);
    BinaryPrimitives.WriteUInt32BigEndian(b[11..], 4000000000);
    BinaryPrimitives.WriteSingleBigEndian(b[15..], -1.25f);
    BinaryPrimitives.WriteInt64BigEndian(b[19..], long.MinValue);
    const ulong bits = 0xFEDC8001FFFF8000;
    BinaryPrimitives.WriteUInt64BigEndian(b[27..], bits);
    var page = new PartialDataSheet<Ex.Variant1.DataRow>(
        sheet,
        new SaintCoinach.Range(0, 1),
        new FixtureFile(bytes)
    );
    var row = page[0];
    Check(
        row.ReadBoolean(0)
            && row.ReadSByte(1) == -1
            && row.ReadByte(2) == 251
            && row.ReadInt16(3) == -345
            && row.ReadUInt16(4) == 65000
            && row.ReadInt32(5) == -9876543
            && row.ReadUInt32(6) == 4000000000
            && row.ReadSingle(7) == -1.25f
            && row.ReadInt64(8) == long.MinValue
            && row.ReadUInt64(9) == bits
            && row.ReadBoolean(10),
        "typed values"
    );
    var raw = row.GetRaw(9);
    Check(raw is ulong u && u == bits && (ulong)Quad.FromValue(raw).ToInt64() == bits, "Quad bits");
    try
    {
        row.ReadInt64(9);
        throw new Exception("wrong type");
    }
    catch (InvalidCastException) { }
    b[40] = 65;
    b[41] = 66;
    Check(row.ReadStringBytes(11).SequenceEqual("AB"u8), "string slice");
    b[42] = 67;
    try
    {
        row.ReadStringBytes(11);
        throw new Exception("cross-row read");
    }
    catch (InvalidDataException) { }
    b[36] = 127;
    try
    {
        row.ReadStringBytes(11);
        throw new Exception("overflow accepted");
    }
    catch (InvalidDataException) { }
    long checksum = 0;
    for (int k = 0; k < 10000; k++)
        checksum += row.ReadUInt32(6);
    var start = GC.GetAllocatedBytesForCurrentThread();
    for (int k = 0; k < 100000; k++)
        checksum += row.ReadUInt32(6);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
    Check(checksum == 440000000000000 && allocated == 0, $"typed allocations {allocated}");
    Console.WriteLine("Typed values, Quad, string bounds and 100000 allocation-free reads passed");
}
CheckTyped();
var header = new byte[128];
BitConverter.GetBytes(128).CopyTo(header, 0);
BitConverter.GetBytes(1u << 25).CopyTo(header, 16);
Check(
    new FileCommonHeader(Decode(0, false), new MemoryStream(header)).Length == 1L << 32,
    "wide header length"
);
foreach (var size in new[] { 20, 32, 128, 256 })
{
    using var data = new MemoryStream(new byte[300]);
    data.Position = 7;
    data.Write(BitConverter.GetBytes(size));
    data.Position = 7;
    var parsed = new FileCommonHeader(Decode(0, false), data);
    Check(
        parsed.GetBuffer().Length == size
            && parsed.EndOfHeader == 7 + size
            && data.Position == 7 + size,
        "header cursor"
    );
}
foreach (var n in new[] { -1, 0, 19, 129, int.MaxValue })
{
    BitConverter.GetBytes(n).CopyTo(header, 0);
    try
    {
        new FileCommonHeader(Decode(0, false), new MemoryStream(header));
        throw new Exception("bad header accepted");
    }
    catch (InvalidDataException) { }
}
static void CheckReaders(string path)
{
    using var collection = new PackCollection(path);
    const string root = "exd/root.exl";
    var results = new byte[32][];
    Parallel.For(0, results.Length, i => results[i] = collection.GetFile(root).GetData());
    Check(
        results[0].Length > 0 && results.All(x => x.SequenceEqual(results[0])),
        "parallel root.exl"
    );
    var pack = collection.Packs.Single();
    using var first = pack.GetDataStream();
    first.Position = 128;
    using (var other = pack.GetDataStream())
    {
        Check(other.Position == 0, "shared cursor");
        other.Seek(-1, SeekOrigin.End);
        Check(other.ReadByte() != -1 && other.ReadByte() == -1, "EOF");
    }
    Check(first.Position == 128, "cursor moved by another reader");
    var expected = new byte[4096];
    first.ReadExactly(expected);
    pack.KeepInMemory = true;
    using var memory = pack.GetDataStream();
    Check(memory is MemoryStream && !memory.CanWrite, "in-memory mode");
    pack.KeepInMemory = false;
    memory.Position = 128;
    var actual = new byte[expected.Length];
    memory.ReadExactly(actual);
    Check(actual.SequenceEqual(expected), "memory snapshot changed");
    Parallel.For(
        0,
        512,
        i =>
        {
            using var cursor = pack.GetDataStream();
            int offset = (i * 17) % (expected.Length - 128);
            cursor.Seek(128 + offset, SeekOrigin.Begin);
            var bytes = new byte[128];
            cursor.ReadExactly(bytes);
            Check(bytes.AsSpan().SequenceEqual(expected.AsSpan(offset, 128)), "parallel cursor");
        }
    );
    collection.Dispose();
    Check(!first.CanRead, "dat handle still open");
    try
    {
        first.ReadByte();
        throw new Exception("closed reader accepted");
    }
    catch (ObjectDisposedException) { }
    try
    {
        pack.GetDataStream();
        throw new Exception("pack reopened");
    }
    catch (ObjectDisposedException) { }
    try
    {
        collection.GetPack(root);
        throw new Exception("collection reopened");
    }
    catch (ObjectDisposedException) { }
    Console.WriteLine("Cursor, parallel read, memory mode and disposal checks passed");
}
static void Benchmark(Pack pack)
{
    const int count = 50000;
    var times = new List<double>();
    var buffer = new byte[128];
    using var first = pack.GetDataStream();
    var length = first.Length;
    for (int sample = 0; sample < 6; sample++)
    {
        long sum = 0;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < count; i++)
        {
            using var cursor = pack.GetDataStream();
            cursor.Position = i * 7919L * 128 % (length / 128 * 128);
            cursor.ReadExactly(buffer);
            sum += buffer[0];
        }
        timer.Stop();
        if (sample > 0)
            times.Add(timer.Elapsed.TotalMilliseconds);
        if (sample == 5)
            Console.WriteLine(
                $"{count} reads, median {times.OrderBy(t => t).ElementAt(2):F1} ms, checksum {sum}"
            );
    }
}
static void CheckClients(string cnPath, string krPath)
{
    using var realm = ARealmReversed.OpenLocal(
        null,
        Language.ChineseSimplified,
        new GameClient(cnPath, Language.ChineseSimplified),
        new GameClient(krPath, Language.Korean)
    );
    var cn = realm.GameData;
    var kr = cn.In(Language.Korean);
    var en = BilingualSheet.Create(cn.Reader, Language.English);
    var ja = BilingualSheet.Create(cn.Reader, Language.Japanese);
    var items = cn.GetSheet<Item>();
    var translated = kr.GetSheet<Item>();
    Check(
        ReferenceEquals(items, cn.Tables.Item)
            && ReferenceEquals(translated, items.In(Language.Korean)),
        "typed views must share the routed cache"
    );
    Check(
        ReferenceEquals(items.Definition, cn.GetDefinedSheet(nameof(Item))),
        "dynamic sheet cache"
    );
    Check(
        ReferenceEquals(
            kr.GetSubrowSheet<GilShopItem>(),
            cn.GetSubrowSheet<GilShopItem>().In(Language.Korean)
        ),
        "subrow sheet cache"
    );
    Check(
        ReferenceEquals(realm.Packs, cn.Packs) && !ReferenceEquals(cn.Packs, kr.Packs),
        "pack ownership"
    );
    Check(
        items[4729].Name.ToString() == "雪峰蛋糕"
            && translated[4729].Name.ToString() == "눈송이 케이크",
        "bound language"
    );
    Parallel.For(
        0,
        256,
        i =>
        {
            var view = realm.GameData.In(i % 2 == 0 ? Language.ChineseSimplified : Language.Korean);
            Check(
                ReferenceEquals(view.GetSheet<Item>(), i % 2 == 0 ? items : translated),
                "parallel language route"
            );
            Check(
                en[0].ReadString(0).ToString() == "EN" && ja[0].ReadString(0).ToString() == "JA",
                "cross-language string cache"
            );
        }
    );
    cn.Reader.StringDecoder.Dash = "CN";
    Check(kr.Reader.StringDecoder.Dash != "CN", "decoder isolation");
    var left = cn.GetRawSheet<Item>();
    var right = kr.GetRawSheet<Item>();
    Console.WriteLine(
        $"Item languages CN [{string.Join(",", left.Header.AvailableLanguages)}] KR [{string.Join(",", right.Header.AvailableLanguages)}]"
    );
    var name = left.Header.Columns.First(c => c.Type == 0).Index;
    int id = left
        .Keys.Take(1000)
        .First(k =>
            right.ContainsRow(k)
            && !left[k].ReadStringBytes(name).SequenceEqual(right[k].ReadStringBytes(name))
        );
    var chinese = left[id].ReadString(name);
    var korean = right[id].ReadString(name);
    Check(ReferenceEquals(chinese, left[id].GetRaw(name)), "raw text cache");
    Check(!chinese.Equals(korean), "different languages");
    GC.Collect();
    Check(ReferenceEquals(left, cn.GetRawSheet<Item>()), "localised sheet lost across GC");
    Parallel.For(
        0,
        256,
        i =>
        {
            Check(
                ReferenceEquals(chinese, cn.GetRawSheet<Item>()[id].ReadString(name)),
                "CN string"
            );
            Check(
                ReferenceEquals(korean, kr.GetRawSheet<Item>()[id].ReadString(name)),
                "KR string"
            );
        }
    );
    Check(cn.Language == Language.ChineseSimplified, "explicit read changed language");
    if (!left.Header.AvailableLanguages.Contains(Language.Japanese))
    {
        try
        {
            cn.Reader.GetRawSheet<Item>(Language.Japanese);
            throw new Exception("unavailable language");
        }
        catch (NotSupportedException) { }
    }
    foreach (var client in new[] { cn, kr, cn })
    {
        var neutral = client.GetRawSheet<TomestonesItem>();
        Check(
            neutral.Language == Language.None && neutral.Collection == client.Reader,
            "neutral sheet ownership"
        );
    }
    realm.Dispose();
    try
    {
        _ = items[4729].Name;
        throw new Exception("typed sheet survived disposal");
    }
    catch (ObjectDisposedException) { }
    try
    {
        _ = kr.GetRawSheet<Item>();
        throw new Exception("language view survived disposal");
    }
    catch (ObjectDisposedException) { }
    Console.WriteLine(
        $"Parallel CN/KR Item#{id}, language binding, decoder and neutral sheet isolation passed"
    );
}
if (args is ["--routes", var cnClient, var krClient])
{
    CheckClients(cnClient, krClient);
    return;
}
if (args.Length >= 2)
    CheckClients(args[0], args[1]);
foreach (var path in args)
{
    CheckReaders(path);
    using var probe = new PackCollection(path);
    Benchmark(probe.GetPack("exd/root.exl"));

    long decoded = 0,
        highDat = 0,
        subrows = 0;
    foreach (
        var file in System.IO.Directory.EnumerateFiles(
            path,
            "*.win32.index",
            SearchOption.AllDirectories
        )
    )
    {
        var second = file + "2";
        if (!System.IO.File.Exists(second))
            continue;
        var entries = new Dictionary<uint, (byte Dat, long Offset)>();
        foreach (var filename in new[] { file, second })
        {
            using var reader = new BinaryReader(
                new MemoryStream(System.IO.File.ReadAllBytes(filename))
            );
            var stream = reader.BaseStream;
            stream.Position = 12;
            stream.Position = reader.ReadUInt32() + 8L;
            var start = reader.ReadUInt32();
            var length = reader.ReadUInt32();
            stream.Position = start;
            while (stream.Position < start + (long)length)
            {
                var pos = stream.Position;
                bool alt = filename == second;
                stream.Position = pos + (alt ? 4 : 8);
                var raw = reader.ReadUInt32();
                stream.Position = pos;
                IIndexFile entry = alt
                    ? new Index2File(default, reader)
                    : new IndexFile(default, reader);
                Check(entry.IsCollision == ((raw & 1) != 0), "collision flag");
                if (entry.IsCollision)
                    continue;
                var pair = (entry.DatFile, entry.Offset);
                if (!alt)
                    entries[raw] = pair;
                else if (entries.TryGetValue(raw, out var first))
                {
                    Check(pair == first && entry.Offset % 128 == 0, filename);
                    decoded++;
                    if (entry.DatFile >= 4)
                        highDat++;
                }
            }
        }
    }
    Console.WriteLine($"Compared {decoded} index2 entries, including {highDat} on dat4-7");
    var elapsed = System.Diagnostics.Stopwatch.StartNew();
    using var packs = new PackCollection(path);
    var excel = new ExcelReader(packs);
    var language = excel.GetHeader<Item>().AvailableLanguages.First();
    Console.WriteLine($"Checking {language}");
    int sheets = 0,
        variants = 0,
        strings = 0;
    foreach (var name in excel.AvailableSheets.OrderBy(n => n))
    {
        try
        {
            var sheet = excel.GetRawSheet(name, language);
            Check(!sheet.TryGetRow(-1, out _), name);
            var count = sheet.Count;
            if (count > 0)
                Check(
                    sheet.TryGetRow(sheet.Keys.First(), out var found)
                        && found.Key == sheet.Keys.First(),
                    name
                );
            Check(count == sheet.Keys.Count(), name);
            if (count > 0 && sheet.Header.Variant == 1)
            {
                Check(sheet[sheet.Keys.First()] != null && sheet[sheet.Keys.Last()] != null, name);
            }
            if (count > 0 && sheet.Header.Variant == 2)
            {
                var key = sheet.Keys.First();
                if (sheet[key] is SaintCoinach.Ex.Variant2.DataRow row)
                {
                    Parallel.For(0, 32, _ => Check(row.SubRows.Count() == row.SubRowCount, name));
                    foreach (var id in sheet.Keys)
                    {
                        var parent = (SaintCoinach.Ex.Variant2.DataRow)sheet[id];
                        Check(parent.SubRows.Count() == parent.SubRowCount, name);
                        subrows += parent.SubRowCount;
                    }
                    variants++;
                }
            }
            if (count > 0 && sheet.Header.Columns.Any(c => c.Type == 0))
            {
                var physical = sheet;
                foreach (
                    int key in new[] { physical.Keys.First(), physical.Keys.Last() }.Distinct()
                )
                {
                    var record = physical[key];
                    IEnumerable<IDataRow> rows = record is Ex.Variant2.DataRow group
                        ? group.SubRows
                        : new[] { record };
                    foreach (var entry in rows)
                    foreach (var column in physical.Header.Columns.Where(c => c.Type == 0))
                    {
                        var bytes = entry.ReadStringBytes(column.Index);
                        var decodedText = entry.ReadString(column.Index);
                        Check(
                            decodedText != null && (!bytes.IsEmpty || decodedText.IsEmpty),
                            "string decode"
                        );
                        strings++;
                    }
                }
            }
            sheets++;
        }
        catch (Exception e)
        {
            Console.WriteLine($"{name}: {e.GetBaseException().Message}");
        }
    }
    Console.WriteLine(
        $"{path} {sheets}/{excel.AvailableSheets.Count()} sheets; {variants} concurrent subrow checks"
    );
    Console.WriteLine(
        $"Checked {subrows} subrows and {strings} string slices in {elapsed.Elapsed.TotalSeconds:F2}s"
    );
    Check(sheets == excel.AvailableSheets.Count(), "sheet failures");
}

sealed class FixtureFile(byte[] data) : SaintCoinach.IO.File(null, null)
{
    public override byte[] GetData() => data;
}

static class BilingualSheet
{
    private static Header CreateHeader()
    {
        var bytes = new byte[40];
        "EXHF"u8.CopyTo(bytes);
        bytes[7] = 4;
        bytes[9] = 1;
        bytes[13] = 2;
        bytes[17] = 1;
        bytes[36] = 1;
        bytes[38] = 2;
        return Header.Parse("Bilingual", bytes);
    }

    public static ISheet<Ex.Variant1.DataRow> Create(ExcelReader reader, Language language)
    {
        var source = new DataSheet<Ex.Variant1.DataRow>(reader, CreateHeader(), language);
        var bytes = new byte[53];
        "EXDF"u8.CopyTo(bytes);
        bytes[11] = 8;
        bytes[39] = 40;
        bytes[43] = 7;
        bytes[45] = 1;
        (language == Language.English ? "EN"u8 : "JA"u8).CopyTo(bytes.AsSpan(50));
        return new PartialDataSheet<Ex.Variant1.DataRow>(
            source,
            new SaintCoinach.Range(0, 1),
            new FixtureFile(bytes)
        );
    }
}
