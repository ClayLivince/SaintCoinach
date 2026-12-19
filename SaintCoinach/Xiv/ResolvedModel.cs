#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Graphics;
using SaintCoinach.IO;

namespace SaintCoinach.Xiv;

public sealed record ResolvedModel(ModelResource Resource, ModelFile File, ImcVariant Variant)
{
    public ModelDefinition ReadDefinition() => File.GetModelDefinition();
}
