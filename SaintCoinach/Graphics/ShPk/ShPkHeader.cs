using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Graphics.ShPk
{
    public class ShPkHeader
    {
        #region Static

        public const int Size = 0x48;

        #endregion

        #region Properties

        public Inspection.ShaderFile Package { get; }
        public int FileLength { get; private set; }
        public int ShaderDataOffset { get; private set; }
        public int ParameterListOffset { get; private set; }
        public int VertexShaderCount { get; private set; }
        public int PixelShaderCount { get; private set; }
        public int ScalarParameterCount { get; private set; }
        public int ResourceParameterCount { get; private set; }
        public IReadOnlyList<ShaderHeader> ShaderHeaders { get; private set; }
        public IReadOnlyList<ParameterHeader> ParameterHeaders { get; private set; }

        #endregion

        #region Constructors

        public ShPkHeader(byte[] buffer)
        {
            Package = Inspection.ShaderFile.Read(buffer);
            var selectors =
                Package.Package ?? throw new System.IO.InvalidDataException("Expected SHPK");
            FileLength = buffer.Length;
            ShaderDataOffset = Package.CodeOffset;
            ParameterListOffset = Package.StringOffset;
            VertexShaderCount = Package.Programs.Count(program =>
                program.Stage == Inspection.ShaderStageKind.Vertex
            );
            PixelShaderCount = Package.Programs.Count(program =>
                program.Stage == Inspection.ShaderStageKind.Pixel
            );
            ScalarParameterCount = selectors.Constants.Length;
            ResourceParameterCount =
                selectors.Samplers.Length + selectors.Textures.Length + selectors.Uavs.Length;
            var stages = new List<ShaderHeader>();
            foreach (var program in Package.Programs)
            {
                var type = program.Stage switch
                {
                    Inspection.ShaderStageKind.Vertex => ShaderType.Vertex,
                    Inspection.ShaderStageKind.Pixel => ShaderType.Pixel,
                    Inspection.ShaderStageKind.Geometry => ShaderType.Geometry,
                    Inspection.ShaderStageKind.Hull => ShaderType.Hull,
                    Inspection.ShaderStageKind.Domain => ShaderType.Domain,
                    _ => ShaderType.Unknown,
                };
                stages.Add(new ShaderHeader(type, program, ShaderDataOffset));
            }
            ShaderHeaders = stages.AsReadOnly();
            ParameterHeaders = selectors
                .Constants.Select(resource => new ParameterHeader(ParameterType.Scalar, resource))
                .Concat(
                    selectors
                        .Samplers.Concat(selectors.Textures)
                        .Concat(selectors.Uavs)
                        .Select(resource => new ParameterHeader(ParameterType.Resource, resource))
                )
                .ToArray();
        }
        #endregion
    }
}
