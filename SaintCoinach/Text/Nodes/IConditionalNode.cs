using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SaintCoinach.Text.Nodes {
    public interface IConditionalNode : IExpressionNode {
        #region Properties

        INode Condition { get; }
        INode TrueValue { get; }
        INode FalseValue { get; }

        #endregion
    }
}
