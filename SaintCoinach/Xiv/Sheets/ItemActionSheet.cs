using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;

using SaintCoinach.Ex.Relational;

namespace SaintCoinach.Xiv.Sheets {
    using IA = ItemActions;

    public class ItemActionSheet : XivSheet<ItemAction> {
        #region Static

        private static readonly Type DefaultItemActionType = typeof(ItemAction);

        // Only compiled, known implementations may be instantiated.
        private static Type Resolve(int id) => LegacyRules.Data.Lookup("actionKinds", id) switch {
            nameof(IA.AchievementScroll) => typeof(IA.AchievementScroll),
            nameof(IA.AdventureBook) => typeof(IA.AdventureBook),
            nameof(IA.AttributeReset) => typeof(IA.AttributeReset),
            nameof(IA.BuddyEquipUnlock) => typeof(IA.BuddyEquipUnlock),
            nameof(IA.BuddySummon) => typeof(IA.BuddySummon),
            nameof(IA.ChocoboActionReset) => typeof(IA.ChocoboActionReset),
            nameof(IA.ChocoboFeed) => typeof(IA.ChocoboFeed),
            nameof(IA.ChocoboLevelCapIncrease) => typeof(IA.ChocoboLevelCapIncrease),
            nameof(IA.CompanionUnlock) => typeof(IA.CompanionUnlock),
            nameof(IA.CompanyEffect) => typeof(IA.CompanyEffect),
            nameof(IA.CustomizeUnlock) => typeof(IA.CustomizeUnlock),
            nameof(IA.DesynthSkillReset) => typeof(IA.DesynthSkillReset),
            nameof(IA.Enhancement) => typeof(IA.Enhancement),
            nameof(IA.EquipmentCoffer) => typeof(IA.EquipmentCoffer),
            nameof(IA.EternalBondInvitation) => typeof(IA.EternalBondInvitation),
            nameof(IA.EternityRing) => typeof(IA.EternityRing),
            nameof(IA.Fantasia) => typeof(IA.Fantasia),
            nameof(IA.FateContentAction) => typeof(IA.FateContentAction),
            nameof(IA.FieldNoteUnlock) => typeof(IA.FieldNoteUnlock),
            nameof(IA.Fireworks) => typeof(IA.Fireworks),
            nameof(IA.FolkloreBook) => typeof(IA.FolkloreBook),
            nameof(IA.Food) => typeof(IA.Food),
            nameof(IA.FriendlyEffect) => typeof(IA.FriendlyEffect),
            nameof(IA.GpRecovery) => typeof(IA.GpRecovery),
            nameof(IA.Heavenscracker) => typeof(IA.Heavenscracker),
            nameof(IA.HostileEffect) => typeof(IA.HostileEffect),
            nameof(IA.HpMpRecovery) => typeof(IA.HpMpRecovery),
            nameof(IA.HpRecovery) => typeof(IA.HpRecovery),
            nameof(IA.ItemRoulette) => typeof(IA.ItemRoulette),
            nameof(IA.MgpCard) => typeof(IA.MgpCard),
            nameof(IA.MountUnlock) => typeof(IA.MountUnlock),
            nameof(IA.MpRecovery) => typeof(IA.MpRecovery),
            nameof(IA.OrchestrionRollUnlock) => typeof(IA.OrchestrionRollUnlock),
            nameof(IA.OrnamentUnlock) => typeof(IA.OrnamentUnlock),
            nameof(IA.Raise) => typeof(IA.Raise),
            nameof(IA.RealmRebornRed) => typeof(IA.RealmRebornRed),
            nameof(IA.RecipeBookUnlock) => typeof(IA.RecipeBookUnlock),
            nameof(IA.Sanction) => typeof(IA.Sanction),
            nameof(IA.SphereScroll) => typeof(IA.SphereScroll),
            nameof(IA.StatusRemoval) => typeof(IA.StatusRemoval),
            nameof(IA.SustainPotion) => typeof(IA.SustainPotion),
            nameof(IA.TeleportationTicket) => typeof(IA.TeleportationTicket),
            nameof(IA.TpRecovery) => typeof(IA.TpRecovery),
            nameof(IA.TripleTriadCardUnlock) => typeof(IA.TripleTriadCardUnlock),
            _ => DefaultItemActionType
        };

        #endregion

        #region Constructors

        public ItemActionSheet(XivCollection collection, IRelationalSheet source) : base(collection, source) { }

        #endregion

        #region Factory

        protected override ItemAction CreateRow(IRelationalRow sourceRow) {
            var typeKey = Convert.ToInt32(sourceRow["Type"]);

            var type = Resolve(typeKey);
            var args = new object[] {
                this, sourceRow
            };
            const BindingFlags ActivatorBindFlags =
                BindingFlags.Instance | BindingFlags.CreateInstance | BindingFlags.Public
                | BindingFlags.NonPublic;
            return (ItemAction)Activator.CreateInstance(type, ActivatorBindFlags, null, args, null);
        }

        #endregion
    }
}
