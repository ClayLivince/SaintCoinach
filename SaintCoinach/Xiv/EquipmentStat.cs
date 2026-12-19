#nullable enable
using System;
using System.Collections.Generic;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed record EquipmentStat(BaseParam Parameter, double Normal, double HighQuality);
