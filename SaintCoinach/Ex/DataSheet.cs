using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

using SaintCoinach.IO;

namespace SaintCoinach.Ex {
    public partial class DataSheet<T> : IDataSheet<T> where T : IDataRow {
        #region Fields

        private readonly ConcurrentDictionary<Range, Lazy<ISheet<T>>> _pages = new();

        private ISheet<T> LoadPage(Range range) =>
            _pages.GetOrAdd(range, static (r, owner) =>
                new Lazy<ISheet<T>>(() => owner.CreatePartialSheet(r, owner.GetPartialFile(r))), this).Value;

        private IEnumerable<ISheet<T>> Pages => Header.DataFileRanges.Select(LoadPage);

        #endregion

        #region Constructors

        public DataSheet(ExCollection collection, Header header, Language language) {
            Collection = collection;
            Header = header;
            Language = language;
        }

        #endregion

        public ExCollection Collection { get; private set; }
        public Header Header { get; private set; }
        public Language Language { get; private set; }
        // Keep the weakly cached parent reachable while a caller holds a localized sheet.
        internal IMultiSheet LanguageSource { get; set; }

        public int Count => Pages.Sum(page => page.Count);
        public IEnumerable<int> Keys => Pages.SelectMany(page => page.Keys);

        #region IEnumerable<T> Members

        public IEnumerator<T> GetEnumerator() {
            return new Enumerator(this);
        }

        #endregion

        #region IEnumerable Members

        IEnumerator IEnumerable.GetEnumerator() {
            return GetEnumerator();
        }

        #endregion

        #region IDataSheet Members

        public byte[] GetBuffer() {
            throw new NotSupportedException();
        }

        #endregion

        #region Factory

        protected virtual ISheet<T> CreatePartialSheet(Range range, File file) {
            return new PartialDataSheet<T>(this, range, file);
        }

        #endregion

        #region Helpers

        protected File GetPartialFile(Range range) {
            const string PartialFileNameFormat = "exd/{0}_{1}{2}.exd";

            var partialFileName = string.Format(PartialFileNameFormat, Header.Name, range.Start, Language.GetSuffix());
            var file = Collection.PackCollection.GetFile(partialFileName);

            return file;
        }

        protected ISheet<T> GetPartialSheet(int row) {
            if (!Header.TryFindPage(row, out var page))
                throw new KeyNotFoundException($"{Name}: no page covers row {row}.");
            return LoadPage(page);
        }

        #endregion

        #region ISheet<T> Members

        public T this[int row] { get { return GetPartialSheet(row)[row]; } }

        #endregion

        #region ISheet Members

        public string Name { get { return Header.Name + Language.GetSuffix(); } }

        public bool ContainsRow(int row) {
            return Header.TryFindPage(row, out var page) && LoadPage(page).ContainsRow(row);
        }

        IRow ISheet.this[int row] { get { return this[row]; } }

        public object this[int row, int column] { get { return this[row]?[column]; } }

        #endregion
    }
}
