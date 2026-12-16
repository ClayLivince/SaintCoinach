using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using SaintCoinach.Ex.Relational;

namespace SaintCoinach.Xiv {
    public class Tribe : XivRow {

        #region Properties

        public short MaleModelTypeKey { get { return (short)(LegacyRules.Data.Id("tribeMale", Key) ?? 0); } }
        public short FemaleModelTypeKey { get { return (short)(LegacyRules.Data.Id("tribeFemale", Key) ?? 0); } }

        public Text.XivString Masculine { get { return AsString("Masculine"); } }
        public Text.XivString Feminine { get { return AsString("Feminine"); } }

        public int StrengthBonus { get { return AsInt32("STR"); } }
        public int VitalityBonus { get { return AsInt32("VIT"); } }
        public int DexterityBonus { get { return AsInt32("DEX"); } }
        public int IntelligenceBonus { get { return AsInt32("INT"); } }
        public int MindBonus { get { return AsInt32("MND"); } }
        public int PietyBonus { get { return AsInt32("PIE"); } }

        #endregion

        #region Constructor

        public Tribe(IXivSheet sheet, IRelationalRow sourceRow) : base(sheet, sourceRow) { }

        #endregion

        public override string ToString() {
            return Feminine;
        }
    }
}
