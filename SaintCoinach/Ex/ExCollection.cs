using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using SaintCoinach.IO;

using File = SaintCoinach.IO.File;
using System.Collections.Concurrent;

namespace SaintCoinach.Ex {
    public class ExCollection {
        #region Fields

        private readonly Dictionary<int, string> _SheetIdentifiers = new Dictionary<int, string>();

        private sealed class SheetSlot {
            private WeakReference<ISheet> _sheet;
            public ISheet Get(ExCollection owner, string name, bool physical) {
                lock (this) {
                    if (_sheet != null && _sheet.TryGetTarget(out var existing)) return existing;
                    var header = physical
                        ? new Header(owner, name, owner.PackCollection.GetFile($"exd/{name}.exh"))
                        : owner.GetHeader(name);
                    var sheet = physical ? owner.CreatePhysicalSheet(header) : owner.CreateSheet(header);
                    _sheet = new WeakReference<ISheet>(sheet);
                    return sheet;
                }
            }
        }

        private readonly ConcurrentDictionary<(string, bool), SheetSlot> _sheets = new();
        private volatile Language _language;
        public Text.XivStringDecoder StringDecoder { get; } = new();

        private HashSet<string> _AvailableSheets;

        #endregion

        #region Properties

        public PackCollection PackCollection { get; private set; }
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
                        if (split.Length != 2)
                            continue;

                        var name = split[0];
                        var id = int.Parse(split[1]);

                        available.Add(name);
                        if (id >= 0)
                            _SheetIdentifiers.Add(id, name);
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
            //name = FixName(name);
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
            return GetCached(name, false);
        }

        private ISheet GetCached(string name, bool physical) {
            if (!_AvailableSheets.Contains(name))
                throw new KeyNotFoundException($"Unknown sheet '{name}'");
            return _sheets.GetOrAdd((name, physical), static _ => new SheetSlot()).Get(this, name, physical);
        }

        /// <summary>Return physical rows pinned to a language without changing ActiveLanguage.</summary>
        public IDataSheet<IDataRow> GetSheet(string name, Language language) {
            if (language == Language.Unsupported || !Enum.IsDefined(language))
                throw new ArgumentOutOfRangeException(nameof(language), language, name);
            var sheet = GetCached(name, GetType() != typeof(ExCollection));
            if (sheet is IMultiSheet multi)
                sheet = multi.GetLocalisedSheet(language);
            return (IDataSheet<IDataRow>)sheet;
        }

        /// <summary>EXH may advertise languages not shipped with this installation.</summary>
        public IReadOnlyList<Language> GetInstalledLanguages(string name) {
            var header = GetHeader(name);
            var pages = header.DataFileRanges.ToArray();
            return header.AvailableLanguages.Where(language => pages.Length != 0 &&
                pages.All(page => PackCollection.FileExists($"exd/{name}_{page.Start}{language.GetSuffix()}.exd"))).ToArray();
        }

        public string FixName(string name) {
            var res = _AvailableSheets.Where(_ => string.Equals(name, _, StringComparison.OrdinalIgnoreCase)).ToArray();

            return res.Any() ? res.First() : name;
        }

        public Header GetHeader(string name) {
            const string ExHPathFormat = "exd/{0}.exh";

            //name = FixName(name);
            if (!_AvailableSheets.Contains(name))
                throw new KeyNotFoundException($"Unknown sheet '{name}'");

            var exhPath = string.Format(ExHPathFormat, name);
            var exh = PackCollection.GetFile(exhPath);

            var header = CreateHeader(name, exh);
            return header;
        }
        #endregion

        #region Factory

        protected virtual Header CreateHeader(string name, File file) {
            return new Header(this, name, file);
        }

        protected virtual ISheet CreateSheet(Header header) => CreatePhysicalSheet(header);

        private ISheet CreatePhysicalSheet(Header header) {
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
