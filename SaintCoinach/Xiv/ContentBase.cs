using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using SaintCoinach.Ex.Relational;
using SaintCoinach.Imaging;

namespace SaintCoinach.Xiv {
    /// <summary>
    /// Base class representing duties.
    /// </summary>
    public abstract class ContentBase : XivRow {
        #region Properties
        
        /// <summary>
        /// Gets the name of the current content.
        /// </summary>
        /// <value>The name of the current content.</value>
        public virtual Text.XivString Name { get { return AsString("Name"); } }

        /// <summary>
        /// Gets the description of the current content.
        /// </summary>
        /// <value>The description of the current content.</value>
        public virtual Text.XivString Description { get { return AsString("Description"); } }

        /// <summary>
        /// Gets a value indicating whether the current content is shown in the duty finder.
        /// </summary>
        /// <value>A value indicating whether the current content is shown in the duty finder.</value>
        public virtual bool IsInDutyFinder { get { return AsBoolean("IsInDutyFinder"); } }

        /// <summary>
        /// Gets the rewards received upon completing the current content.
        /// </summary>
        /// <value>The rewards received upon completing the current content.</value>
        public abstract IEnumerable<IContentReward> FixedRewards { get; }

        #endregion

        protected IEnumerable<IContentReward> TomestoneRewards(bool roulette) {
            var rules = LegacyRules.Data;
            var items = Sheet.Collection.GetSheet<Item>();
            foreach (var column in new[] { "A", "B", "C" }) {
                var role = rules.Lookup("rewardTomestones", column);
                if (role == null || rules.Id("tomestoneSlots", role) is not int slot ||
                    Sheet.Collection.Tomestones.ResolveSlot(slot) is not int id || !items.ContainsRow(id)) continue;
                var single = roulette ? "Reward{Tome" + column + "}" : "FinalBossCurrency" + column;
                var amount = Sheet.Header.FindColumn(single) == null ? 0 : AsInt32(single);
                if (!roulette) {
                    var prefix = "BossCurrency" + column + "[";
                    foreach (var field in Sheet.Header.Columns)
                        if (field.Name?.StartsWith(prefix, StringComparison.Ordinal) == true)
                            amount += Convert.ToInt32(GetRaw(field.Index));
                }
                if (amount > 0) yield return new ContentReward(items[id], amount);
            }
        }

        #region Constructors

        /// <summary>
        /// Initializes a new instance of the <see cref="ContentBase"/> class.
        /// </summary>
        /// <param name="sheet"><see cref="IXivSheet"/> containing this object.</param>
        /// <param name="sourceRow"><see cref="IRelationalRow"/> to read data from.</param>
        protected ContentBase(IXivSheet sheet, IRelationalRow sourceRow) : base(sheet, sourceRow) { }

        #endregion
    }
}
