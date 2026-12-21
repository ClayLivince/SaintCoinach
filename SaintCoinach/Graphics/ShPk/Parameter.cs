namespace SaintCoinach.Graphics.ShPk
{
    public class Parameter
    {
        #region Properties

        public ParameterHeader Header { get; private set; }
        public ParameterType Type
        {
            get { return Header.Type; }
        }
        public int Id
        {
            get { return Header.Id; }
        }
        public string Name { get; private set; }

        #endregion

        #region Constructors

        internal Parameter(ParameterHeader header)
        {
            Header = header;
            Name = header.Name;
        }

        #endregion
    }
}
