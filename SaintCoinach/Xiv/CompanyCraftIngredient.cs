#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed record CompanyCraftIngredient(CompanyCraftPart Part, int Phase,
    CompanyCraftProcess Process, CompanyCraftProcess_SupplyItems Request, Item Item);
