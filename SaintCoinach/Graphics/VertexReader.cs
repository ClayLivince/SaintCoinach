using System;

namespace SaintCoinach.Graphics
{
    static class VertexReader
    {
        public static Vertex Read(byte[] buffer, VertexFormat format, int[] offsets)
        {
            Vertex vertex = new Vertex();

            foreach (var element in format.Elements)
            {
                int elementOffset = offsets[element.SourcePart];

                ReadElement(buffer, element, elementOffset, ref vertex);
            }

            return vertex;
        }

        static void ReadElement(
            byte[] buffer,
            VertexFormatElement element,
            int offset,
            ref Vertex vertex
        )
        {
            var type = element.DataType;
            if (type == VertexDataType.Byte8)
            {
                uint extra = BitConverter.ToUInt32(buffer, offset + element.Offset + 4);
                if (element.Attribute == VertexAttribute.BlendWeights)
                    vertex.ExtraBlendWeights = extra;
                else if (element.Attribute == VertexAttribute.BlendIndices)
                    vertex.ExtraBlendIndices = extra;
                else
                    throw new NotSupportedException($"Byte8 attribute {element.Attribute}");
                type = VertexDataType.UInt;
            }
            if (type == VertexDataType.UInt && element.Attribute == VertexAttribute.BlendWeights)
                type = VertexDataType.ByteFloat4;
            var data = ReadData(buffer, type, offset + element.Offset);

            switch (element.Attribute)
            {
                case VertexAttribute.BlendIndices:
                    vertex.BlendIndices = (uint)data;
                    break;
                case VertexAttribute.BlendWeights:
                    vertex.BlendWeights = (Vector4)data;
                    break;
                case VertexAttribute.Color:
                    if (element.UsageIndex == 1)
                        vertex.Color1 = (Vector4)data;
                    else if (element.UsageIndex == 0)
                        vertex.Color = (Vector4)data;
                    break;
                case VertexAttribute.Normal:
                    vertex.Normal = ForceToVector3(data);
                    if (data is Vector4 n)
                        vertex.NormalW = n.W;
                    break;
                case VertexAttribute.Position:
                    vertex.Position = ForceToVector4(data);
                    break;
                case VertexAttribute.Tangent2:
                    vertex.Tangent2 = (Vector4)data;
                    break;
                case VertexAttribute.Tangent1:
                    vertex.Tangent1 = (Vector4)data;
                    break;
                case VertexAttribute.UV:
                    // An additional tile or lightmap declaration must not replace the base UV.
                    if (element.UsageIndex == 0)
                        vertex.UV = ForceToVector4(data);
                    else if (element.UsageIndex == 1)
                        vertex.TexCoord1 = ForceToVector4(data);
                    else if (element.UsageIndex == 2)
                        vertex.TexCoord2 = ForceToVector4(data);
                    else if (element.UsageIndex == 5 && type == VertexDataType.ByteFloat4)
                        vertex.PackedTexCoord5 = BitConverter.ToUInt32(
                            buffer,
                            offset + element.Offset
                        );
                    break;
                default:
                    throw new NotSupportedException();
            }
        }

        static Vector3 ForceToVector3(object value)
        {
            if (value is Vector3)
                return (Vector3)value;
            if (value is Vector4)
            {
                var v4 = (Vector4)value;
                return new Vector3
                {
                    X = v4.X,
                    Y = v4.Y,
                    Z = v4.Z,
                };
            }
            throw new NotSupportedException();
        }

        static Vector4 ForceToVector4(object value)
        {
            if (value is Vector4)
                return (Vector4)value;
            if (value is Vector2)
            {
                var v2 = (Vector2)value;
                return new Vector4
                {
                    X = v2.X,
                    Y = v2.Y,
                    Z = 0,
                    W = 0,
                };
            }
            if (value is Vector3)
            {
                var v3 = (Vector3)value;
                return new Vector4
                {
                    X = v3.X,
                    Y = v3.Y,
                    Z = v3.Z,
                    W = 1,
                };
            }
            throw new NotSupportedException();
        }

        static object ReadData(byte[] buffer, VertexDataType type, int offset)
        {
            switch (type)
            {
                case VertexDataType.Half2:
                    return new Vector2
                    {
                        X = HalfHelper.Unpack(buffer, offset + 0x00),
                        Y = HalfHelper.Unpack(buffer, offset + 0x02),
                    };
                case VertexDataType.Half4:
                    return new Vector4
                    {
                        X = HalfHelper.Unpack(buffer, offset + 0x00),
                        Y = HalfHelper.Unpack(buffer, offset + 0x02),
                        Z = HalfHelper.Unpack(buffer, offset + 0x04),
                        W = HalfHelper.Unpack(buffer, offset + 0x06),
                    };
                case VertexDataType.UInt:
                    return BitConverter.ToUInt32(buffer, offset);
                case VertexDataType.ByteFloat4:
                    return new Vector4
                    {
                        X = buffer[offset + 0] / 255f,
                        Y = buffer[offset + 1] / 255f,
                        Z = buffer[offset + 2] / 255f,
                        W = buffer[offset + 3] / 255f,
                    };
                case VertexDataType.Single3:
                    return buffer.ToStructure<Vector3>(offset);
                case VertexDataType.Single4:
                    return buffer.ToStructure<Vector4>(offset);
                default:
                    throw new NotSupportedException($"Unsupported vertex type {type}.");
            }
        }
    }
}
