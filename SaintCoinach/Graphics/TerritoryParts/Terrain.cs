namespace SaintCoinach.Graphics.TerritoryParts
{
    public class Terrain
    {
        #region Properties
        public IO.File File { get; private set; }
        public Inspection.TeraFile Layout { get; private set; }
        public TransformedModel[] Parts { get; private set; }
        #endregion

        #region Constructor
        public Terrain(IO.File file)
        {
            this.File = file;

            Build();
        }
        #endregion

        #region Build
        private void Build()
        {
            Layout = Inspection.TeraFile.Read(File.GetData());
            int blockCount = Layout.Plates.Length;
            var blockDirectory = File.Path.Substring(0, File.Path.LastIndexOf('/') + 1);

            Parts = new TransformedModel[blockCount];
            for (var i = 0; i < blockCount; ++i)
            {
                var blockPath = blockDirectory + string.Format("{0:D4}.mdl", i);
                var blockModelFile = (ModelFile)File.Pack.Collection.GetFile(blockPath);

                var pos = Layout.Position(Layout.Plates[i]);
                var translation = new Vector3
                {
                    X = pos.X,
                    Y = 0,
                    Z = pos.Y,
                };
                Parts[i] = new TransformedModel(
                    blockModelFile.GetModelDefinition(),
                    translation,
                    Vector3.Zero,
                    Vector3.One
                );
            }
        }
        #endregion
    }
}
