using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SaintCoinach.Graphics.Viewer.RendererSources {
    public class EquipmentImageRendererSource : BaseImageRendererSource {
        #region Fields
        private bool _IsCurrentStained;
        private ModelDefinition _CurrentModel;
        private ImcVariant _CurrentVariant;
        private IEnumerator<Xiv.Item> _EquipmentIterator;
        private IEnumerator<Xiv.Stain> _StainEnumerator;
        #endregion

        #region Constructor
        public EquipmentImageRendererSource(IEnumerable<Xiv.Item> equipmentItems) : this(equipmentItems, null) { }
        public EquipmentImageRendererSource(IEnumerable<Xiv.Item> equipmentItems, IEnumerable<Xiv.Stain> stains) {
            // Doing a ToList first LINQ enumerators can't reset.
            _EquipmentIterator = equipmentItems.ToList().GetEnumerator();
            if (stains != null)
                _StainEnumerator = stains.ToList().GetEnumerator();
        }
        #endregion

        #region IImageRendererSource Members

        public override bool MoveNext() {
            if (MoveNextStain())
                return true;

            while (_EquipmentIterator.MoveNext()) {
                var eq = _EquipmentIterator.Current;
                if (eq.EquipSlotCategory is not { } slots) continue;
                var model = slots.PossibleSlots.Select(slot => eq.OpenModel(slot, eq.ModelCharacterType + 100))
                    .FirstOrDefault(result => result != null);
                if (model == null) continue;
                _CurrentModel = model.ReadDefinition();
                _CurrentVariant = model.Variant;
                RenderFromOppositeSide = eq.ItemUICategory?.RowId is 1 or 10;
                CurrentBoundingBox = _CurrentModel.BoundingBoxes.Value2.Scale(1.35f);    // Not sure what the first one is for, but some are very strange.

                if (_StainEnumerator == null)
                    _IsCurrentStained = false;
                else
                    _IsCurrentStained = eq.DyeCount > 0;

                if (_IsCurrentStained) {
                    _StainEnumerator.Reset();
                    MoveNextStain();
                } else {
                    CurrentComponent = new Content.ContentModel(_Engine, _CurrentVariant, _CurrentModel);
                    CurrentTargetFile = GetTargetFile(_EquipmentIterator.Current);
                    CurrentName = GetName(_EquipmentIterator.Current);
                }

                return true;
            }
            return false;
        }
        private bool MoveNextStain() {
            if (!_IsCurrentStained)
                return false;
            if (!_StainEnumerator.MoveNext())
                return false;

            var variant = new ModelVariantIdentifier {
                ImcVariant = _CurrentVariant,
                StainKey = null
            };
            if(_StainEnumerator.Current.RowId > 0)
                variant.StainKey = _StainEnumerator.Current.RowId;

            CurrentComponent = new Content.ContentModel(_Engine, variant, _CurrentModel);
            CurrentTargetFile = GetTargetFile(_EquipmentIterator.Current, _StainEnumerator.Current);
            CurrentName = GetName(_EquipmentIterator.Current, _StainEnumerator.Current);

            return true;
        }

        protected System.IO.FileInfo GetTargetFile(Xiv.Item item) {
            return GetTargetFile(item, null);
        }
        protected virtual System.IO.FileInfo GetTargetFile(Xiv.Item item, Xiv.Stain stain) {
            const int DirectorySeperationInterval = 100;

            var fileName = string.Format("{0} - {1}", item.RowId, item.Name);
            if (stain != null)
                fileName += string.Format(" (s{0:D4} {1})", stain.RowId, stain.Name);
            return new System.IO.FileInfo(System.IO.Path.Combine("Renders", (item.RowId - item.RowId % DirectorySeperationInterval).ToString(), fileName));
        }
        protected string GetName(Xiv.Item item) {
            return GetName(item, null);
        }
        protected virtual string GetName(Xiv.Item item, Xiv.Stain stain) {
            var sb = new StringBuilder();
            sb.Append(item.Name);
            if(stain != null && stain.RowId > 0)
                sb.AppendFormat(" (s{0:D4} {1})", stain.RowId, stain.Name);
            return sb.ToString();
        }

        public override void Reset(Engine engine) {
            base.Reset(engine);

            _EquipmentIterator.Reset();
        }

        #endregion
    }
}
