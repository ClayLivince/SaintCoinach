namespace SaintCoinach.Graphics.Pcb
{
    public class PcbBlockData
    {
        public struct VertexI16
        {
            #region Fields

            ushort X;
            ushort Y;
            ushort Z;

            #endregion
        };

        public struct IndexData
        {
            #region Fields

            byte Index1;
            byte Index2;
            byte Index3;
            byte Unknown1;
            byte Unknown2;
            byte Unknown3;
            byte Unknown4;
            byte Unknown5;
            byte Unknown6;
            byte Unknown7;
            byte Unknown8;
            byte Unknown9;

            #endregion
        };

        #region Fields

        public Vector3[] Vertices;
        public VertexI16[] VerticesI16;
        public IndexData[] Indices;

        #endregion
    }
}
