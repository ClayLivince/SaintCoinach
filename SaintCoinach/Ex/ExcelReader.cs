using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SaintCoinach.IO;

namespace SaintCoinach.Ex
{
    /// <summary>Reads physical EXH/EXD data from a single borrowed pack collection.</summary>
    public sealed class ExcelReader
    {
        #region Fields

        private readonly Dictionary<int, string> sheetIdentifiers = new();

        private readonly ConcurrentDictionary<string, Lazy<Header>> headers = new();
        private readonly ConcurrentDictionary<(string Name, Language Language), SheetSlot> sheets =
            new();

        private sealed class SheetSlot
        {
            private WeakReference<IDataSheet<IDataRow>> sheet;

            public IDataSheet<IDataRow> Get(ExcelReader reader, Header header, Language language)
            {
                lock (this)
                {
                    if (sheet != null && sheet.TryGetTarget(out var existing))
                        return existing;
                    IDataSheet<IDataRow> data =
                        header.Variant == 1
                            ? new DataSheet<Variant1.DataRow>(reader, header, language)
                            : new DataSheet<Variant2.DataRow>(reader, header, language);
                    sheet = new(data);
                    return data;
                }
            }
        }

        public Text.XivStringDecoder StringDecoder { get; } = new();

        private HashSet<string> availableSheets;

        #endregion

        #region Properties

        public PackCollection PackCollection { get; private set; }
        internal bool AllowPartialSheets { get; }
        public IEnumerable<string> InstalledSheets =>
            AvailableSheets.Where(n => PackCollection.FileExists($"exd/{n}.exh"));

        public Language AvailableLanguage(Header header, Language preferred)
        {
            var supported = header
                .AvailableLanguages.Where(l => l != Language.Unsupported)
                .ToArray();
            foreach (var lang in supported.OrderByDescending(l => l == preferred))
                if (
                    header.DataFileRanges.Any(p =>
                        PackCollection.FileExists(header.PagePath(p, lang))
                    )
                )
                    return lang;
            return supported.Contains(preferred) ? preferred : supported.FirstOrDefault();
        }

        public IReadOnlyList<Language> DetectLanguages()
        {
            // A partial installation may omit entire sheets or individual pages.
            foreach (
                var name in new[]
                {
                    nameof(Xiv.Item),
                    nameof(Xiv.Action),
                    nameof(Xiv.Addon),
                    nameof(Xiv.ClassJob),
                }
                    .Concat(AvailableSheets)
                    .Distinct()
            )
            {
                if (!SheetExists(name) || !PackCollection.FileExists($"exd/{name}.exh"))
                    continue;
                try
                {
                    var h = GetHeader(name);
                    var found = h
                        .AvailableLanguages.Where(l =>
                            l is not (Language.None or Language.Unsupported)
                            && h.DataFileRanges.Any(p =>
                                PackCollection.FileExists(h.PagePath(p, l))
                            )
                        )
                        .ToArray();
                    if (found.Length > 0)
                        return found;
                }
                catch (Exception ex)
                    when (ex is not OutOfMemoryException and not OperationCanceledException) { }
            }
            return new[] { Language.None };
        }

        public IEnumerable<string> AvailableSheets
        {
            get { return availableSheets; }
        }

        #endregion

        #region Constructor

        public ExcelReader(PackCollection packCollection, bool allowPartialSheets = false)
        {
            AllowPartialSheets = allowPartialSheets;
            PackCollection = packCollection;

            BuildIndex();
        }

        #endregion

        #region Index

        private void BuildIndex()
        {
            var exRoot = PackCollection.GetFile("exd/root.exl");

            availableSheets = new HashSet<string>(StringComparer.Ordinal);

            using (var ms = new MemoryStream(exRoot.GetData()))
            {
                using (var s = new StreamReader(ms, Encoding.ASCII))
                {
                    s.ReadLine(); // EXLT,2

                    while (!s.EndOfStream)
                    {
                        var line = s.ReadLine();
                        if (string.IsNullOrWhiteSpace(line))
                            continue;

                        var split = line.Split(',');
                        if (
                            split.Length != 2
                            || split[0].Length == 0
                            || line.StartsWith('#')
                            || !int.TryParse(split[1], out var id)
                        )
                            continue;

                        var name = split[0];

                        availableSheets.Add(name);
                        if (id >= 0)
                            sheetIdentifiers.TryAdd(id, name);
                    }
                }
            }
        }

        #endregion

        #region Get

        public bool SheetExists(int id)
        {
            return sheetIdentifiers.ContainsKey(id);
        }

        public bool SheetExists<T>()
            where T : TypedRecord, ISheetType<T> => SheetExists(T.SheetName);

        public bool SheetExists(string name)
        {
            return availableSheets.Contains(name);
        }

        public IDataSheet<IDataRow> GetRawSheet<T>(Language language)
            where T : TypedRecord, ISheetType<T> => GetRawSheet(T.SheetName, language);

        public IDataSheet<IDataRow> GetRawSheet(int id, Language language) =>
            GetRawSheet(sheetIdentifiers[id], language);

        public IDataSheet<IDataRow> GetRawSheet(string name, Language language)
        {
            if (language == Language.Unsupported || !Enum.IsDefined(language))
                throw new ArgumentOutOfRangeException(nameof(language), language, name);
            var header = GetHeader(name);
            if (header.AvailableLanguagesCount == 0)
                language = Language.None;
            else if (!header.AvailableLanguages.Contains(language))
                throw new NotSupportedException($"{name}: language {language} is unavailable.");
            return sheets
                .GetOrAdd((name, language), static _ => new SheetSlot())
                .Get(this, header, language);
        }

        public IReadOnlyList<Language> GetInstalledLanguages<T>()
            where T : TypedRecord, ISheetType<T> => GetInstalledLanguages(T.SheetName);

        /// <summary>EXH may advertise languages not shipped with this installation.</summary>
        public IReadOnlyList<Language> GetInstalledLanguages(string name)
        {
            var header = GetHeader(name);
            var pages = header.DataFileRanges.ToArray();
            return header
                .AvailableLanguages.Where(language =>
                    pages.Length != 0
                    && pages.All(page => PackCollection.FileExists(header.PagePath(page, language)))
                )
                .ToArray();
        }

        public string SheetNameFromPath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            path = path.Replace('\\', '/');
            if (path.StartsWith("exd/", StringComparison.OrdinalIgnoreCase))
                path = path[4..];
            bool page = path.EndsWith(".exd", StringComparison.OrdinalIgnoreCase);
            if (!page && !path.EndsWith(".exh", StringComparison.OrdinalIgnoreCase))
                return null;
            var stem = path[..^4];
            if (page)
            {
                var parts = stem.LastIndexOf('_');
                if (parts < 0)
                    return null;
                if (
                    LanguageExtensions.GetFromCode(stem[(parts + 1)..])
                    is not (Language.Unsupported or Language.None)
                )
                {
                    stem = stem[..parts];
                    parts = stem.LastIndexOf('_');
                }
                if (
                    parts < 0
                    || !uint.TryParse(
                        stem.AsSpan(parts + 1),
                        System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out _
                    )
                )
                    return null;
                stem = stem[..parts];
            }
            return availableSheets.FirstOrDefault(name =>
                name.Equals(stem, StringComparison.OrdinalIgnoreCase)
            );
        }

        public string FixName(string name)
        {
            return availableSheets.FirstOrDefault(key =>
                    string.Equals(name, key, StringComparison.OrdinalIgnoreCase)
                ) ?? name;
        }

        public Header GetHeader<T>()
            where T : TypedRecord, ISheetType<T> => GetHeader(T.SheetName);

        public Header GetHeader(string name)
        {
            if (!availableSheets.Contains(name))
                throw new KeyNotFoundException($"Unknown sheet '{name}'");
            return headers
                .GetOrAdd(
                    name,
                    static (key, reader) =>
                        new Lazy<Header>(() =>
                            new Header(reader, key, reader.PackCollection.GetFile($"exd/{key}.exh"))
                        ),
                    this
                )
                .Value;
        }
        #endregion
    }
}
