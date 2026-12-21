namespace SaintCoinach.Graphics.ShPk
{
    public class ParameterHeader
    {
        #region Static

        public const int Size = 0x10;

        #endregion

        #region Properties

        public ParameterType Type { get; private set; }
        public int Id { get; private set; }
        public int NameOffset { get; private set; }
        public int NameLength { get; private set; }

        #endregion

        #region Constructors

        internal string Name { get; }

        internal ParameterHeader(ParameterType type, Inspection.PackageResource resource)
        {
            Type = type;
            Id = unchecked((int)resource.Id);
            NameOffset = (int)resource.StringOffset;
            NameLength = resource.StringLength;
            Name = resource.Name;
        }

        #endregion
    }
}
