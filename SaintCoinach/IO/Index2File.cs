using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SaintCoinach.IO {
    public class Index2File : IIndexFile {
        #region Properties

        public PackIdentifier PackId { get; private set; }
        public uint FileKey { get; private set; }
        public long Offset { get; private set; }
        public bool IsCollision { get; }

        /// <summary>
        ///     In which .dat* file the data is located.
        /// </summary>
        public byte DatFile { get; private set; }

        #endregion
        
        #region Constructor

        public Index2File(PackIdentifier packId, BinaryReader reader) {
            PackId = packId;
            FileKey = reader.ReadUInt32();

            (DatFile, Offset, IsCollision) = IndexLocation.Decode(reader.ReadUInt32());
        }

        #endregion

        #region IEquatable<IIndexFile> Members

        public override int GetHashCode() {
            return (int)(((DatFile << 24) | PackId.GetHashCode()) ^ Offset);
        }
        public override bool Equals(object obj) {
            if (obj is IIndexFile)
                return Equals((IIndexFile)obj);
            return false;
        }
        public bool Equals(IIndexFile other) {
            return other.PackId.Equals(this.PackId)
                && other.DatFile == this.DatFile
                && other.Offset == this.Offset;
        }

        #endregion
    }
}
