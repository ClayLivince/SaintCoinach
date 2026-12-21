namespace SaintCoinach.Graphics.ShPk
{
    public class ShaderParameterReference
    {
        #region Static

        public const int Size = 0x10;

        #endregion

        #region Properties

        public ParameterType Type { get; private set; }
        public int Id { get; private set; }

        #endregion

        #region Constructors

        internal ShaderParameterReference(Inspection.ShaderBinding binding)
        {
            Type =
                binding.Band == Inspection.ShaderBand.Constant
                    ? ParameterType.Scalar
                    : ParameterType.Resource;
            Id = unchecked((int)binding.Id);
        }

        #endregion
    }
}
