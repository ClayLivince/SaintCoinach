using Newtonsoft.Json.Linq;
using SaintCoinach.Ex.Relational.Definition;
using SaintCoinach.Xiv;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SaintCoinach.Ex.Relational.ValueConverters {
    public class TomestoneOrItemReferenceConverter : IValueConverter {

        #region IValueConverter Members

        public string TargetTypeName => "Item";
        public Type TargetType => typeof(IRelationalRow);

        public object Convert(IDataRow row, object rawValue) {
            var collection = (RelationalExCollection)row.Sheet.Collection;
            var key = collection.Tomestones.RewardOrItem(System.Convert.ToInt32(rawValue));
            var items = collection.GetSheet("Item");
            return items.ContainsRow(key) ? items[key] : rawValue;
        }

        #endregion

        #region Serialization

        public JObject ToJson() {
            return new JObject() {
                ["type"] = "tomestone"
            };
        }

        public static TomestoneOrItemReferenceConverter FromJson(JToken obj) {
            return new TomestoneOrItemReferenceConverter();
        }

        public void ResolveReferences(SheetDefinition sheetDef) { }

        #endregion
    }
}
