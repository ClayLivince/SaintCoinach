using System;

namespace SaintCoinach.IO
{
    public interface IIndexFile : IEquatable<IIndexFile>
    {
        #region Properties

        PackIdentifier PackId { get; }
        uint FileKey { get; }
        long Offset { get; }
        bool IsCollision { get; }
        byte DatFile { get; }

        #endregion
    }
}
