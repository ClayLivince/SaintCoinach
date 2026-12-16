using System;
using System.Collections.Generic;
using System.Reflection;

using SaintCoinach.Ex.Relational;
using SaintCoinach.Xiv.Items;

namespace SaintCoinach.Xiv.Sheets {
    public class InventoryItemSheet : XivSheet<Item> {
        #region Static

        // Types as defined in ItemUICategory
        private static readonly Type DefaultItemType = typeof(Item);

        // Only compiled, known implementations may be instantiated.
        private static Type Resolve(int id) => LegacyRules.Data.Lookup("itemKinds", id) switch {
            nameof(Accessory) => typeof(Accessory),
            nameof(Armour) => typeof(Armour),
            nameof(CraftingTool) => typeof(CraftingTool),
            nameof(GatheringTool) => typeof(GatheringTool),
            nameof(Housing) => typeof(Housing),
            nameof(MagicWeapon) => typeof(MagicWeapon),
            nameof(MateriaItem) => typeof(MateriaItem),
            nameof(PhysicalWeapon) => typeof(PhysicalWeapon),
            nameof(Shield) => typeof(Shield),
            nameof(SoulCrystal) => typeof(SoulCrystal),
            nameof(Usable) => typeof(Usable),
            _ => DefaultItemType
        };

        #endregion

        #region Constructors

        public InventoryItemSheet(XivCollection collection, IRelationalSheet source) : base(collection, source) { }

        #endregion

        #region Factory

        protected override Item CreateRow(IRelationalRow sourceRow) {
            var uiCategory = (ItemUICategory)sourceRow["ItemUICategory"];

            var type = Resolve(uiCategory.Key);
            var args = new object[] {
                this, sourceRow
            };

            const BindingFlags ActivatorBindFlags =
                BindingFlags.Instance | BindingFlags.CreateInstance | BindingFlags.Public
                | BindingFlags.NonPublic;
            return (Item)Activator.CreateInstance(type, ActivatorBindFlags, null, args, null);
        }

        #endregion
    }
}
