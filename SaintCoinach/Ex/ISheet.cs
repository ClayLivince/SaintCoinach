using System.Collections;
using System.Collections.Generic;

namespace SaintCoinach.Ex {
    public interface ISheet : IEnumerable {
        #region Properties

        string Name { get; }
        Header Header { get; }
        ExCollection Collection { get; }
        int Count { get; }
        IRow this[int row] { get; }
        object this[int row, int column] { get; }
        IEnumerable<int> Keys { get; }

        #endregion

        bool ContainsRow(int row);

        bool TryGetRow(int row, out IRow value) {
            if (ContainsRow(row)) {
                value = this[row];
                return true;
            }
            value = null;
            return false;
        }
    }
}
