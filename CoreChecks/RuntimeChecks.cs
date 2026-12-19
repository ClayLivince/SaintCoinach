using SaintCoinach.Definitions;
using SaintCoinach.Ex;
using SaintCoinach.Xiv;

static class RuntimeChecks {
    static void Check(bool ok, string message) {
        if (!ok) throw new Exception(message);
    }

    public static void Run(string definitions, string[] clients) {
        using var game = new DefinitionGame(definitions, Language.ChineseSimplified,
            clients.Select(p => new GameClient(p)).ToArray());
        Console.WriteLine(string.Join(", ", game.Languages));
        Check(game.Rules.Warning == null && game.Rules.Id("scripItems", 2) == 33913, "external config");
        Check(game.Rules.Lookup("itemKinds", -1) == null, "unmapped category");
        Check(game.Tables.Tribe[16].FemaleModelTypeKey == 1801, "tribe model");
        Check(game.Tables.Quest.First(q => Convert.ToInt32(q.Source["Expansion"].Raw) == 0).ExpansionCode == "ffxiv", "expansion zero");
        Check(game.Tables.ItemAction.First(a => a.Action?.RowId == 844).ActionKind == "Food", "action mapping");
        foreach (var group in game.Tables.ItemAction.Where(a => a.ActionKind != null &&
                     game.Rules.Lookup("actionTargets", a.ActionKind) != null).GroupBy(a => a.ActionKind))
        {
            var matches = group.Select(a => a.Targets().Count()).ToArray();
            Console.WriteLine($"{group.Key}: {matches.Count(n => n > 0)}/{matches.Length}, max {matches.Max()}");
            if (group.Key == "CustomizeUnlock")
                Check(matches.Max() > 1 && group.SelectMany(a => a.Targets()).Any(t => t.Sheet.Name == "Emote"), "multi-target unlock");
            else Check(matches.All(n => n == 1), $"Unresolved {group.Key}");
        }
        foreach (var language in new[] { Language.ChineseSimplified, Language.English, Language.Japanese, Language.Korean })
        {
            var tables = game.Tables.In(language);
            var minion = tables.Companion.First(c => c.HP > 0);
            Check(minion.Details?.Source.Sheet.Language == language, "minion details language");
            if (language == Language.Japanese) Check(minion.DisplayPlural == minion.Singular.ToString(), "Japanese minion plural");
            Check(tables.CompanyCraftDraft[0].UnlockedSequences.All(s => s.Source.Sheet.Language == language),
                "workshop index language");
        }
        var sample = game.Items[52609];
        Check(sample.Parameters.Any(p => p.Parameter.RowId == 5 && p.Kind == "Base"), "generated parameter groups");
        Check(game.Items[4729].ItemKind == "Usable", "item category");
        var tcTomes = game.Tables.In(Language.TraditionalChinese).GetTomestones();
        Check(tcTomes.Current == null && tcTomes.Previous?.Item?.RowId == 46 &&
            tcTomes.BySlot(4)?.Item?.RowId == 45, "missing slot must not shift retired currencies");
        Check(game.Tables.GetTomestones().Current?.Tomestones?.RowId == 3, "client-specific tomestones");
        var item = game.GetSheet("Item")[1];
        var name = item["Name"];
        var names = game.Languages.ToDictionary(lang => lang, lang => name[lang].Read<string>());
        foreach (var lang in game.Languages) {
            using var packs = new SaintCoinach.IO.PackCollection(game.ClientPath(lang));
            var sheet = new ExCollection(packs).GetSheet("Item", lang);
            Check(sheet[1].ReadString(9).ToString() == names[lang], $"physical {lang}");
            Check(sheet[4729].ReadString(9).ToString() == game.GetSheet("Item")[4729]["Name"][lang].Read<string>(), $"route {lang}");
            Check(game.GetSheet<Item>(lang)[4729].Name.ToString() == sheet[4729].ReadString(9).ToString(), $"generic {lang}");
            Console.WriteLine($"{lang} Item#4729 {sheet[4729].ReadString(9)}");
        }
        foreach (var pair in names) Console.WriteLine($"{pair.Key} Item#1 {pair.Value}");
        Check(names.Count == 7 && names[Language.English] == "Gil", "language routes");
        Parallel.For(0, 500, i => {
            var lang = names.Keys.ElementAt(i % names.Count);
            Check(name[lang].Value.ToString() == names[lang], "unstable language");
        });
        foreach (var lang in new[] { Language.ChineseSimplified, Language.English, Language.Korean, Language.TraditionalChinese }) {
            var checks = game.CheckLayouts(lang);
            Console.WriteLine($"{lang} " + string.Join(" ", checks.GroupBy(c => c.Status).Select(g => $"{g.Key}={g.Count()}")));
            int bound = 0;
            foreach (var check in checks.Where(c => c.Compatible)) {
                try {
                    var sheet = game.GetSheet(check.Sheet, lang);
                    _ = sheet.Fields.Count();
                    bound++;
                } catch (Exception ex) { Console.WriteLine($"{lang} {check.Sheet} {ex.Message}"); }
            }
            Check(bound == checks.Count(c => c.Compatible), "binding");
        }
        Check(game.CheckSheet("Action", Language.TraditionalChinese).Status == LayoutStatus.MissingVersion, "old variant");
        try {
            _ = game.GetSheet("Action", Language.TraditionalChinese);
            throw new Exception("layout drift ignored");
        } catch (InvalidDataException) { }
        var shops = game.GetSheet("SpecialShop");
        var shop = shops[shops.Keys.First()];
        var listing = shop["Listing"];
        Check(listing.Count == 60, "listing count");
        for (int i = 0; i < listing.Count; i++) {
            var line = listing[i];
            Check(line["Receives"].Count == 2 && line["Costs"].Count == 3, "nested counts");
            for (int j = 0; j < 2; j++) Check(line["Receives"][j]["Item"].Column == 1+i+240*j, "receive stride");
            for (int j = 0; j < 3; j++) Check(line["Costs"][j]["Item"].Column == 481+i+240*j, "cost stride");
        }
        var receive = shops.Keys.SelectMany(id => shops[id]["Listing"].Elements)
            .SelectMany(line => line["Receives"].Elements).Select(r => r["Item"]).First(v => v.Link != null);
        var linked = receive[Language.English].Link!;
        Check(linked.RowId == Convert.ToInt32(receive.Raw) && linked.Sheet.Language == Language.English, "language link");
        Console.WriteLine($"SpecialShop#{receive.RowId} {receive.Path} -> Item#{linked.RowId} {linked["Name"].Value}");
        Check(item["ModelMain"].Value is Quad && item["Icon"].Value is IconReference, "model or icon");
        var sub = game.CheckLayouts(Language.English).Where(c => c.Compatible)
            .Select(c => game.GetSheet(c.Sheet, Language.English)).First(s => s.HasSubrows && s.Keys.Any() && s.Fields.Any());
        var first = sub[sub.Keys.First()].Subrows.First();
        var field = sub.Fields.First();
        Check(Equals(first[field].Raw, sub[first.RowId,first.SubId!.Value][field].Raw), "subrow id");
        var condition = game.GetSheet("Item").Keys.Select(id => game.GetSheet("Item")[id])
            .First(row => Convert.ToInt32(row["FilterGroup"].Raw) == 15 && row["AdditionalData"].Link != null);
        Check(condition["AdditionalData"].Link!.Sheet.Name == "Stain", "conditional reference");
        var typed = game.Items[4729];
        Check(typed.Name.English == "Snowflake Peak" && typed.Name.ChineseSimplified == "雪峰蛋糕" &&
              typed.Name.Japanese == "ガトー・オ・フレーズ" && typed.Name.Korean == "눈송이 케이크", "typed text");
        Check(typed.Name.TryGet(Language.TraditionalChinese, out var tc) && tc == "雪峰蛋糕", "typed TC");
        Check(!typed.Name.TryGet(Language.Unsupported, out _), "absent language");
        Check(game.Tables.In(Language.English).Item[4729].Name.ToString() == typed.Name.English, "catalog route");
        Check(game.Items.In(Language.Japanese)[4729].Name.ToString() == typed.Name.Japanese, "table route");
        Check(typed.ToString() == typed.Name.ToString(), "item display");
        var title = game.Tables.Title[1];
        Check(title.ToString() == $"{title.Feminine} / {title.Masculine}", "title display");
        Check(game.Tables.PlaceName[1].ToString() == game.Tables.PlaceName[1].Name.ToString(), "place display");
        Check(!ReferenceEquals(game.GetSheet<Item>(Language.English), game.GetSheet<Item>(Language.Japanese)), "localized sheet cache");
        var typedShop = game.SpecialShops[1769473];
        var reward = typedShop.Listing[0].Receives[0];
        Check(reward.Item?.Name.English == typed.Name.English && reward.ReceiveCount > 0, "typed foreign key");
        Check(typedShop.Listing.All(l => l.Receives.Count == 2 && l.Costs.Count == 3), "typed listings");
        Check(typedShop.Listing[59].Costs[2].Source["Item"].Column == 1020, "typed last cost");
        Check(!game.Items.TryGetRow(-1, out _), "invalid ID");
        var subSheet = game.Tables.AOZArrangement;
        var some = subSheet.First();
        Check(subSheet.TryGetRow(some.RowId, some.SubId!.Value, out var again) && again.SubId == some.SubId, "typed subrows");
        Check(typeof(SaintCoinach.Xiv.SheetCatalog).GetProperties().Length == game.CheckLayouts(Language.English).Count,
              "generated catalog");
        Console.WriteLine($"Typed shop reward: {reward.ReceiveCount} x {reward.Item.Name.English}");
        CheckRemapping(clients);
        Console.WriteLine("Definition runtime checks passed");
    }

    public static void CheckOffers(string path)
    {
        using var game = new DefinitionGame(null, Language.None, new GameClient(path));
        var costs = new Dictionary<byte, int>();
        var missing = new Dictionary<byte, int>();
        int total = 0, mapped = 0;
        foreach (var shop in game.SpecialShops)
        {
            foreach (var offer in shop.Offers)
            {
                Check(offer.Rewards.Count > 0 && offer.Rewards.All(r => r.ReceiveCount > 0), "empty offer");
                total++;
                foreach (var cost in offer.Costs)
                {
                    Check(cost.RawId > 0 && cost.Count > 0, "empty cost");
                    costs[cost.CostType] = costs.GetValueOrDefault(cost.CostType) + 1;
                    if (cost.Item == null)
                        missing[cost.CostType] = missing.GetValueOrDefault(cost.CostType) + 1;
                    else if (cost.Item.RowId != cost.RawId) mapped++;
                }
            }
        }
        Check(missing.Count == 0, $"Unresolved shop costs: {string.Join(", ", missing)}");
        Check(mapped == costs.GetValueOrDefault((byte)2) + costs.GetValueOrDefault((byte)3), "currency mapping count");
        Check(game.SpecialShops[1770637].Offers.First().Costs[0].Item?.RowId == 33913, "purple scrip");
        Check(game.SpecialShops[1770699].Offers.First().Costs[0].Item?.RowId == 28, "poetics");
        Check(total > 0 && mapped > 0, "no shop offers or currency mappings");
        Check(game.SpecialShops[1769473].Offers.First().Rewards[0].Item?.RowId == 4729, "incorrect first reward");
        Console.WriteLine($"{total} offers, {mapped} currency mappings, costs {string.Join(", ", costs)}, {missing.Values.Sum()} unresolved");
    }

    public static void CheckEmbedded(string path) {
        using var game = new DefinitionGame(null, Language.None, new GameClient(path));
        Check(game.DefinitionSource == "embedded", "unexpected external definitions");
        int rows = 0, members = 0, errors = 0, empty = 0;
        void Visit(object value, string field) {
            if (value is LocalizedText text) _ = text.ToString();
            if (value is TypedRecord record && record.Source.Path.Length != 0)
                ReadMembers(record, field);
            if (value?.GetType().IsGenericType != true ||
                value.GetType().GetGenericTypeDefinition() != typeof(FieldArray<>)) return;
            var array = (System.Collections.IEnumerable)value;
            foreach (var element in array) Visit(element, field + "[]");
        }

        void ReadMembers(TypedRecord row, string prefix) {
            foreach (var property in row.GetType().GetProperties().Where(p => p.DeclaringType == row.GetType())) {
                var field = prefix + "." + property.Name;
                try {
                    members++;
                    Visit(property.GetValue(row), field);
                } catch (Exception ex) {
                    Console.WriteLine($"{field}: {ex.GetBaseException().Message}");
                    errors++;
                }
            }
        }

        var catalog = game.Tables;
        foreach (var property in catalog.GetType().GetProperties()) {
            try {
                var table = (System.Collections.IEnumerable)property.GetValue(catalog)!;
                var type = property.PropertyType.GetGenericArguments().Single();
                Check(type.Name == property.Name, $"row name {type.Name}");
                string accessor = property.PropertyType.GetGenericTypeDefinition() == typeof(TypedSheet<>)
                    ? "GetSheet" : "GetSubrowSheet";
                var method = typeof(DefinitionGame).GetMethods().Single(m => m.Name == accessor && m.IsGenericMethodDefinition);
                var generic = method.MakeGenericMethod(type).Invoke(game, [null]);
                Check(ReferenceEquals(table, generic), $"generic sheet {property.Name}");
                var row = table.Cast<TypedRecord>().FirstOrDefault();
                if (row == null) { empty++; continue; }
                rows++;
                _ = row.ToString();
                ReadMembers(row, property.Name);
            } catch (Exception ex) {
                Console.WriteLine($"{property.Name}: {ex.GetBaseException().Message}");
                errors++;
            }
        }
        Console.WriteLine($"{rows} sampled rows, {empty} empty sheets, {members} getters, {errors} failures");
        Check(rows > 0 && errors == 0, "generated API sweep");
    }

    private static void CheckRemapping(string[] clients) {
        // Different physical slots of the same type at offset 56 on the two Action layouts.
        var temp = Directory.CreateTempSubdirectory("sc-versions-");
        var path = Path.Combine(temp.FullName, "Action.json");
        try {
            File.WriteAllText(path, """
                {"sheet":"Action","versions":[
                  {"fingerprints":[3307302936],"fields":[{"name":"Probe","column":15}]},
                  {"fingerprints":[4168753411],"fields":[{"name":"Probe","column":14}]}
                ]}
                """);
            using var two = new DefinitionGame(temp.FullName, Language.ChineseSimplified,
                new GameClient(clients[0]), new GameClient(clients[3]));
            var field = two.GetSheet("Action")[1]["Probe"];
            var translated = field[Language.TraditionalChinese];
            Check(field.Column == 15 && translated.Column == 14 && translated.Raw is sbyte, "version-specific rebinding");
            Console.WriteLine($"Action probe CN #{field.Column} -> TC #{translated.Column}");
        } finally {
            File.Delete(path);
            temp.Delete();
        }
    }
}
