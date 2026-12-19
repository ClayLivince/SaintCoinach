using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SaintCoinach.Graphics {
    public struct Vertex {
        public Vector4? Position;
        public Vector4? BlendWeights;
        public uint? BlendIndices;
        public uint ExtraBlendIndices;
        public uint ExtraBlendWeights;
        public Vector3? Normal;

        // TEXCOORD0 packs the base UV in XY and optionally another pair in ZW.
        public Vector4? UV;
        public Vector4? TexCoord1;
        // Some environment meshes declare a normalized byte vector at TEXCOORD5.
        public uint? PackedTexCoord5;
        public Vector4? Color;
        public Vector4? Tangent2;
        public Vector4? Tangent1;
    }
}
