using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using SaintCoinach.IO;

using System.Collections.Concurrent;

namespace SaintCoinach.Ex {
    public sealed class ExCollection {
        #region Fields

        private readonly Dictionary<int, string> _SheetIdentifiers = new Dictionary<int, string>();

        private sealed class SheetSlot {
            private WeakReference<ISheet> _sheet;
            public ISheet Get(ExCollection owner, string name) {
                lock (this) {
                    if (_sheet != null && _sheet.TryGetTarget(out var existing)) return existing;
                    var sheet = owner.CreateSheet(owner.GetHeader(name));
                    _sheet = new WeakReference<ISheet>(sheet);
                    return sheet;
                }
            }
        }

        private readonly ConcurrentDictionary<string, SheetSlot> _sheets = new();
        private volatile Language _language;
        public Text.XivStringDecoder StringDecoder { get; } = new();

        private HashSet<string> _AvailableSheets;

        #endregion

        #region Properties

        public PackCollection PackCollection { get; private set; }
        internal bool AllowPartialSheets { get; set; }
        public IEnumerable<string> InstalledSheets => AvailableSheets.Where(n => PackCollection.FileExists($"exd/{n}.exh"));

        public Language AvailableLanguage(Header header, Language preferred)
        {
            var supported = header.AvailableLanguages.Where(l => l != Language.Unsupported).ToArray();
            foreach (var lang in supported.OrderByDescending(l => l == preferred))
                if (header.DataFileRanges.Any(p => PackCollection.FileExists(header.PagePath(p, lang))))
                    return lang;
            return supported.Contains(preferred) ? preferred : supported.FirstOrDefault();
        }

        public IReadOnlyList<Language> DetectLanguages()
        {
            // A partial installation may omit entire sheets or individual pages.
            foreach (var name in new[] { "Item", "Action", "Addon", "ClassJob" }.Concat(AvailableSheets).Distinct())
            {
                if (!SheetExists(name) || !PackCollection.FileExists($"exd/{name}.exh")) continue;
                try
                {
                    var h = GetHeader(name);
                    var found = h.AvailableLanguages.Where(l => l is not (Language.None or Language.Unsupported)
                        && h.DataFileRanges.Any(p => PackCollection.FileExists(h.PagePath(p, l)))).ToArray();
                    if (found.Length > 0) return found;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException and not OperationCanceledException) { }
            }
            return new[] { Language.None };
        }

        public Language ActiveLanguage { get => _language; set => _language = value; }
        public string ActiveLanguageCode { get { return ActiveLanguage.GetCode(); } }
        public IEnumerable<string> AvailableSheets { get { return _AvailableSheets; } }

        #endregion

        #region Constructors

        #region Constructor

        public ExCollection(PackCollection packCollection) {
            PackCollection = packCollection;

            BuildIndex();
        }

        #endregion

        #endregion

        #region Index

        private void BuildIndex() {
            var exRoot = PackCollection.GetFile("exd/root.exl");

            var available = new List<string>();

            using (var ms = new MemoryStream(exRoot.GetData())) {
                using (var s = new StreamReader(ms, Encoding.ASCII)) {
                    s.ReadLine(); // EXLT,2

                    while (!s.EndOfStream) {
                        var line = s.ReadLine();
                        if (string.IsNullOrWhiteSpace(line)) continue;

                        var split = line.Split(',');
                        if (split.Length != 2 || split[0].Length == 0 || line.StartsWith('#') || !int.TryParse(split[1], out var id))
                            continue;

                        var name = split[0];


                        available.Add(name);
                        if (id >= 0)
                            _SheetIdentifiers.TryAdd(id, name);
                    }
                }
            }

            _AvailableSheets = new HashSet<string>(available);
        }

        #endregion

        #region Get

        public bool SheetExists(int id) {
            return _SheetIdentifiers.ContainsKey(id);
        }

        public bool SheetExists(string name) {
            return _AvailableSheets.Contains(name);
        }

        public ISheet<T> GetSheet<T>(int id) where T : IRow {
            return (ISheet<T>)GetSheet(id);
        }

        public ISheet GetSheet(int id) {
            var name = _SheetIdentifiers[id];
            return GetSheet(name);
        }

        public ISheet<T> GetSheet<T>(string name) where T : IRow {
            return (ISheet<T>)GetSheet(name);
        }

        public ISheet GetSheet(string name) {
            if (!_AvailableSheets.Contains(name))
                throw new KeyNotFoundException($"Unknown sheet '{name}'");
            return _sheets.GetOrAdd(name, static _ => new SheetSlot()).Get(this, name);
        }

        /// <summary>Return physical rows pinned to a language without changing ActiveLanguage.</summary>
        public IDataSheet<IDataRow> GetSheet(string name, Language language) {
            if (language == Language.Unsupported || !Enum.IsDefined(language))
                throw new ArgumentOutOfRangeException(nameof(language), language, name);
            var sheet = GetSheet(name);
            if (sheet is IMultiSheet multi)
                sheet = multi.GetLocalisedSheet(language);
            return (IDataSheet<IDataRow>)sheet;
        }

        /// <summary>EXH may advertise languages not shipped with this installation.</summary>
        public IReadOnlyList<Language> GetInstalledLanguages(string name) {
            var header = GetHeader(name);
            var pages = header.DataFileRanges.ToArray();
            return header.AvailableLanguages.Where(language => pages.Length != 0 &&
                pages.All(page => PackCollection.FileExists(header.PagePath(page, language)))).ToArray();
        }

        public string SheetNameFromPath(string path) {
            if (string.IsNullOrEmpty(path)) return null;
            path = path.Replace('\\', '/');
            if (path.StartsWith("exd/", StringComparison.OrdinalIgnoreCase)) path = path[4..];
            bool page = path.EndsWith(".exd", StringComparison.OrdinalIgnoreCase);
            if (!page && !path.EndsWith(".exh", StringComparison.OrdinalIgnoreCase)) return null;
            var stem = path[..^4];
            if (page) {
                var parts = stem.LastIndexOf('_');
                if (parts < 0) return null;
                if (LanguageExtensions.GetFromCode(stem[(parts + 1)..]) is not (Language.Unsupported or Language.None)) {
                    stem = stem[..parts];
                    parts = stem.LastIndexOf('_');
                }
                if (parts < 0 || !uint.TryParse(stem.AsSpan(parts + 1), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out _)) return null;
                stem = stem[..parts];
            }
            return _AvailableSheets.FirstOrDefault(name => name.Equals(stem, StringComparison.OrdinalIgnoreCase));
        }

        public string FixName(string name) {
            var res = _AvailableSheets.Where(_ => string.Equals(name, _, StringComparison.OrdinalIgnoreCase)).ToArray();

            return res.Any() ? res.First() : name;
        }

        public Header GetHeader(string name) {
            const string ExHPathFormat = "exd/{0}.exh";

            if (!_AvailableSheets.Contains(name))
                throw new KeyNotFoundException($"Unknown sheet '{name}'");

            var exhPath = string.Format(ExHPathFormat, name);
            var exh = PackCollection.GetFile(exhPath);

            return new Header(this, name, exh);
        }
        #endregion

        #region Factory

        private ISheet CreateSheet(Header header) {
            if (header.Variant == 1)
                return CreateSheet<Variant1.DataRow>(header);
            return CreateSheet<Variant2.DataRow>(header);
        }

        private ISheet CreateSheet<T>(Header header) where T : IDataRow {
            if (header.AvailableLanguagesCount >= 1)
                return new MultiSheet<MultiRow, T>(this, header);
            return new DataSheet<T>(this, header, header.AvailableLanguages.First());
        }

        #endregion
    }
}
