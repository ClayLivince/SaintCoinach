using System.Collections.Generic;

namespace SaintCoinach.Graphics.ShPk
{
    public class ShaderHeader
    {
        #region Properties

        public int Size { get; private set; }
        public ShaderType Type { get; private set; }
        public int DataOffset { get; private set; }
        public int DataLength { get; private set; }
        public IReadOnlyList<ShaderParameterReference> ParameterReferences { get; private set; }

        #endregion

        #region Constructors

        internal ShaderHeader(ShaderType type, Inspection.ShaderProgram program, int codeOffset)
        {
            Type = type;
            DataOffset = program.Offset - codeOffset;
            DataLength = program.Blob.Length;
            var references = new List<ShaderParameterReference>();
            foreach (var binding in program.Bindings())
                references.Add(new ShaderParameterReference(binding));
            ParameterReferences = references.AsReadOnly();
            Size =
                (program.Extra.HasValue ? 20 : 16)
                + references.Count * ShaderParameterReference.Size;
        }

        #endregion
    }
}
