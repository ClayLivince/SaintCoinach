using SaintCoinach.Definitions;
using SaintCoinach.Ex;
using SaintCoinach.Xiv;
using ARealmReversed = SaintCoinach.ARealmReversed;

static class RuntimeChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok)
            throw new Exception(message);
    }

    public static void Run(string definitions, string[] clients)
    {
        using var game = new ARealmReversed(
            definitions,
            Language.ChineseSimplified,
            clients.Select(p => new GameClient(p)).ToArray()
        );
        Console.WriteLine(string.Join(", ", game.Languages));
        Check(
            game.Rules.Warning == null && game.Rules.Id("scripItems", 2) == 33913,
            "external config"
        );
        Check(game.Rules.Lookup("itemKinds", -1) == null, "unmapped category");
        Check(game.Tables.Tribe[16].FemaleModelTypeKey == 1801, "tribe model");
        Check(
            game.Tables.Quest.First(q =>
                Convert.ToInt32(q.Source["Expansion"].Raw) == 0
            ).ExpansionCode == "ffxiv",
            "expansion zero"
        );
        Check(
            game.Tables.ItemAction.First(a => a.Action?.RowId == 844).ActionKind == "Food",
            "action mapping"
        );
        foreach (
            var group in game
                .Tables.ItemAction.Where(a =>
                    a.ActionKind != null && game.Rules.Lookup("actionTargets", a.ActionKind) != null
                )
                .GroupBy(a => a.ActionKind)
        )
        {
            var matches = group.Select(a => a.Targets().Count()).ToArray();
            Console.WriteLine(
                $"{group.Key}: {matches.Count(n => n > 0)}/{matches.Length}, max {matches.Max()}"
            );
            if (group.Key == "CustomizeUnlock")
                Check(
                    matches.Max() > 1
                        && group.SelectMany(a => a.Targets()).Any(t => t.Sheet.Name == "Emote"),
                    "multi-target unlock"
                );
            else
                Check(matches.All(n => n == 1), $"Unresolved {group.Key}");
        }
        foreach (
            var language in new[]
            {
                Language.ChineseSimplified,
                Language.English,
                Language.Japanese,
                Language.Korean,
            }
        )
        {
            var tables = game.Tables.In(language);
            var minion = tables.Companion.First(c => c.HP > 0);
            Check(minion.Details?.Source.Sheet.Language == language, "minion details language");
            if (language == Language.Japanese)
                Check(minion.DisplayPlural == minion.Singular.ToString(), "Japanese minion plural");
            Check(
                tables
                    .CompanyCraftDraft[0]
                    .UnlockedSequences.All(s => s.Source.Sheet.Language == language),
                "workshop index language"
            );
        }
        var sample = game.GameData.GetSheet<Item>()[52609];
        Check(
            sample.Parameters.Any(p => p.Parameter.RowId == 5 && p.Kind == "Base"),
            "generated parameter groups"
        );
        Check(game.GameData.GetSheet<Item>()[4729].ItemKind == "Usable", "item category");
        var tcTomes = game.Tables.In(Language.TraditionalChinese).GetTomestones();
        Check(
            tcTomes.Current == null
                && tcTomes.Previous?.Item?.RowId == 46
                && tcTomes.BySlot(4)?.Item?.RowId == 45,
            "missing slot must not shift retired currencies"
        );
        Check(
            game.Tables.GetTomestones().Current?.Tomestones?.RowId == 3,
            "client-specific tomestones"
        );
        var english = game.GameData.In(Language.English);
        var japanese = english.In(Language.Japanese);
        Check(ReferenceEquals(english.Reader, japanese.Reader), "one physical reader per client");
        Check(!ReferenceEquals(english, japanese), "language views must be independent");
        var rawEnglish = english.GetRawSheet<Item>();
        var rawJapanese = japanese.GetRawSheet<Item>();
        Check(!ReferenceEquals(rawEnglish, rawJapanese), "distinct physical pages by language");
        Check(
            ReferenceEquals(
                english.GetRawSheet<TomestonesItem>(),
                japanese.GetRawSheet<TomestonesItem>()
            ),
            "share neutral physical pages within a client"
        );
        Parallel.For(
            0,
            256,
            index =>
            {
                var data = index % 2 == 0 ? english : japanese;
                var expected = index % 2 == 0 ? "Snowflake Peak" : "ガトー・オ・フレーズ";
                var sheet = data.GetSheet<Item>();
                Check(sheet[4729].Name.ToString() == expected, "parallel typed language");
                Check(
                    data.GetRawSheet<Item>()[4729]
                        .ReadString(sheet.Definition.GetColumnIndex(nameof(Item.Name)))
                        .ToString() == expected,
                    "parallel raw language"
                );
            }
        );
        var item = game.GameData.GetSheet<Item>().Definition[1];
        var name = item["Name"];
        var names = game.Languages.ToDictionary(lang => lang, lang => name[lang].Read<string>());
        foreach (var lang in game.Languages)
        {
            using var packs = new SaintCoinach.IO.PackCollection(game.ClientPath(lang));
            var sheet = new ExcelReader(packs).GetRawSheet<Item>(lang);
            Check(
                sheet[1].ReadString(name[lang].Column).ToString() == names[lang],
                $"physical {lang}"
            );
            Check(
                sheet[4729].ReadString(name[lang].Column).ToString()
                    == game.GameData.GetSheet<Item>().Definition[4729]["Name"][lang].Read<string>(),
                $"route {lang}"
            );
            Check(
                game.GameData.In(lang).GetSheet<Item>()[4729].Name.ToString()
                    == sheet[4729].ReadString(name[lang].Column).ToString(),
                $"generic {lang}"
            );
            Console.WriteLine($"{lang} Item#4729 {sheet[4729].ReadString(name[lang].Column)}");
        }
        foreach (var pair in names)
            Console.WriteLine($"{pair.Key} Item#1 {pair.Value}");
        Check(names.Count == 7 && names[Language.English] == "Gil", "language routes");
        Parallel.For(
            0,
            500,
            i =>
            {
                var lang = names.Keys.ElementAt(i % names.Count);
                Check(name[lang].Value.ToString() == names[lang], "unstable language");
            }
        );
        foreach (
            var lang in new[]
            {
                Language.ChineseSimplified,
                Language.English,
                Language.Korean,
                Language.TraditionalChinese,
            }
        )
        {
            var checks = game.CheckLayouts(lang);
            Console.WriteLine(
                $"{lang} "
                    + string.Join(
                        " ",
                        checks.GroupBy(c => c.Status).Select(g => $"{g.Key}={g.Count()}")
                    )
            );
            int bound = 0;
            foreach (var check in checks.Where(c => c.Compatible))
            {
                try
                {
                    var sheet = game.GameData.In(lang).GetDefinedSheet(check.Sheet);
                    _ = sheet.Fields.Count();
                    bound++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"{lang} {check.Sheet} {ex.Message}");
                }
            }
            Check(bound == checks.Count(c => c.Compatible), "binding");
        }
        Check(
            game.GameData.In(Language.TraditionalChinese)
                .CheckSheet<SaintCoinach.Xiv.Action>()
                .Status == LayoutStatus.MissingVersion,
            "old variant"
        );
        var traditional = game.GameData.In(Language.TraditionalChinese);
        Check(
            traditional.GetSheet<SaintCoinach.Xiv.Action>().IsInferred,
            "default partial binding"
        );
        CheckInferredQuests(game);
        var shops = game.GameData.GetSheet<SpecialShop>().Definition;
        var shop = shops[shops.Keys.First()];
        var listing = shop["Listing"];
        Check(listing.Count == 60, "listing count");
        for (int i = 0; i < listing.Count; i++)
        {
            var line = listing[i];
            Check(line["Receives"].Count == 2 && line["Costs"].Count == 3, "nested counts");
            for (int j = 0; j < 2; j++)
                Check(line["Receives"][j]["Item"].Column == 1 + i + 240 * j, "receive stride");
            for (int j = 0; j < 3; j++)
                Check(line["Costs"][j]["Item"].Column == 481 + i + 240 * j, "cost stride");
        }
        var receive = shops
            .Keys.SelectMany(id => shops[id]["Listing"].Elements)
            .SelectMany(line => line["Receives"].Elements)
            .Select(r => r["Item"])
            .First(v => v.Link != null);
        var linked = receive[Language.English].Link!;
        Check(
            linked.RowId == Convert.ToInt32(receive.Raw)
                && linked.Sheet.Language == Language.English,
            "language link"
        );
        Console.WriteLine(
            $"SpecialShop#{receive.RowId} {receive.Path} -> Item#{linked.RowId} {linked["Name"].Value}"
        );
        Check(
            item["ModelMain"].Value is Quad && item["Icon"].Value is IconReference,
            "model or icon"
        );
        var sub = game.CheckLayouts(Language.English)
            .Where(c => c.Compatible)
            .Select(c => game.GameData.In(Language.English).GetDefinedSheet(c.Sheet))
            .First(s => s.HasSubrows && s.Keys.Any() && s.Fields.Any());
        var first = sub[sub.Keys.First()].Subrows.First();
        var field = sub.Fields.First();
        Check(
            Equals(first[field].Raw, sub[first.RowId, first.SubId!.Value][field].Raw),
            "subrow id"
        );
        var condition = game
            .GameData.GetSheet<Item>()
            .Definition.Keys.Select(id => game.GameData.GetSheet<Item>().Definition[id])
            .First(row =>
                Convert.ToInt32(row["FilterGroup"].Raw) == 15 && row["AdditionalData"].Link != null
            );
        Check(condition["AdditionalData"].Link!.Sheet.Name == "Stain", "conditional reference");
        var typed = game.GameData.GetSheet<Item>()[4729];
        Check(
            typed.Name.English == "Snowflake Peak"
                && typed.Name.ChineseSimplified == "雪峰蛋糕"
                && typed.Name.Japanese == "ガトー・オ・フレーズ"
                && typed.Name.Korean == "눈송이 케이크",
            "typed text"
        );
        Check(
            typed.Name.TryGet(Language.TraditionalChinese, out var tc) && tc == "雪峰蛋糕",
            "typed TC"
        );
        Check(!typed.Name.TryGet(Language.Unsupported, out _), "absent language");
        CheckLanguageAliases(game.GameData);
        Check(
            game.Tables.In(Language.English).Item[4729].Name.ToString() == typed.Name.English,
            "catalog route"
        );
        Check(
            game.GameData.GetSheet<Item>().In(Language.Japanese)[4729].Name.ToString()
                == typed.Name.Japanese,
            "table route"
        );
        Check(typed.ToString() == typed.Name.ToString(), "item display");
        var title = game.Tables.Title[1];
        Check(title.ToString() == $"{title.Feminine} / {title.Masculine}", "title display");
        Check(
            game.Tables.PlaceName[1].ToString() == game.Tables.PlaceName[1].Name.ToString(),
            "place display"
        );
        Check(
            !ReferenceEquals(
                game.GameData.In(Language.English).GetSheet<Item>(),
                game.GameData.In(Language.Japanese).GetSheet<Item>()
            ),
            "localized sheet cache"
        );
        var typedShop = game.GameData.GetSheet<SpecialShop>()[1769473];
        var reward = typedShop.Listing[0].Receives[0];
        Check(
            reward.Item?.Name.English == typed.Name.English && reward.ReceiveCount > 0,
            "typed foreign key"
        );
        Check(
            typedShop.Listing.All(l => l.Receives.Count == 2 && l.Costs.Count == 3),
            "typed listings"
        );
        Check(typedShop.Listing[59].Costs[2].Source["Item"].Column == 1020, "typed last cost");
        Check(!game.GameData.GetSheet<Item>().TryGetRow(-1, out _), "invalid ID");
        var subSheet = game.Tables.AOZArrangement;
        var some = subSheet.First();
        Check(
            subSheet.TryGetRow(some.RowId, some.SubId!.Value, out var again)
                && again.SubId == some.SubId,
            "typed subrows"
        );
        Check(
            typeof(SaintCoinach.Xiv.SheetCatalog).GetProperties().Length
                == game.CheckLayouts(Language.English).Count,
            "generated catalog"
        );
        Console.WriteLine($"Typed shop reward: {reward.ReceiveCount} x {reward.Item.Name.English}");
        CheckRemapping(clients);
        CheckQuestVersions(game);
        CheckInstallations(game);
        CheckMergedSheets(game);
        Console.WriteLine("Definition runtime checks passed");
    }

    public static void CheckOffers(string path)
    {
        using var game = new ARealmReversed(null, Language.None, new GameClient(path));
        var costs = new Dictionary<byte, int>();
        var missing = new Dictionary<byte, int>();
        int total = 0,
            mapped = 0;
        foreach (var shop in game.GameData.GetSheet<SpecialShop>())
        {
            foreach (var offer in shop.Offers)
            {
                Check(
                    offer.Rewards.Count > 0 && offer.Rewards.All(r => r.ReceiveCount > 0),
                    "empty offer"
                );
                total++;
                foreach (var cost in offer.Costs)
                {
                    Check(cost.RawId > 0 && cost.Count > 0, "empty cost");
                    costs[cost.CostType] = costs.GetValueOrDefault(cost.CostType) + 1;
                    if (cost.Item == null)
                        missing[cost.CostType] = missing.GetValueOrDefault(cost.CostType) + 1;
                    else if (cost.Item.RowId != cost.RawId)
                        mapped++;
                }
            }
        }
        Check(missing.Count == 0, $"Unresolved shop costs: {string.Join(", ", missing)}");
        Check(
            mapped == costs.GetValueOrDefault((byte)2) + costs.GetValueOrDefault((byte)3),
            "currency mapping count"
        );
        Check(
            game.GameData.GetSheet<SpecialShop>()[1770637].Offers.First().Costs[0].Item?.RowId
                == 33913,
            "purple scrip"
        );
        Check(
            game.GameData.GetSheet<SpecialShop>()[1770699].Offers.First().Costs[0].Item?.RowId
                == 28,
            "poetics"
        );
        Check(total > 0 && mapped > 0, "no shop offers or currency mappings");
        Check(
            game.GameData.GetSheet<SpecialShop>()[1769473].Offers.First().Rewards[0].Item?.RowId
                == 4729,
            "incorrect first reward"
        );
        Console.WriteLine(
            $"{total} offers, {mapped} currency mappings, costs {string.Join(", ", costs)}, {missing.Values.Sum()} unresolved"
        );
    }

    public static void CheckEmbedded(string path)
    {
        using var game = new ARealmReversed(null, Language.None, new GameClient(path));
        Check(game.DefinitionSource == "embedded", "unexpected external definitions");
        int rows = 0,
            members = 0,
            errors = 0,
            empty = 0;
        void Visit(object value, string field)
        {
            if (value is LocalizedText text)
                _ = text.ToString();
            if (value is TypedRecord record && record.Source.Path.Length != 0)
                ReadMembers(record, field);
            if (
                value?.GetType().IsGenericType != true
                || value.GetType().GetGenericTypeDefinition() != typeof(FieldArray<>)
            )
                return;
            var array = (System.Collections.IEnumerable)value;
            foreach (var element in array)
                Visit(element, field + "[]");
        }

        void ReadMembers(TypedRecord row, string prefix)
        {
            foreach (
                var property in row.GetType()
                    .GetProperties()
                    .Where(p => p.DeclaringType == row.GetType())
            )
            {
                var field = prefix + "." + property.Name;
                try
                {
                    members++;
                    Visit(property.GetValue(row), field);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"{field}: {ex.GetBaseException().Message}");
                    errors++;
                }
            }
        }

        var catalog = game.Tables;
        foreach (var property in catalog.GetType().GetProperties())
        {
            try
            {
                var table = (System.Collections.IEnumerable)property.GetValue(catalog)!;
                var type = property.PropertyType.GetGenericArguments().Single();
                Check(type.Name == property.Name, $"row name {type.Name}");
                string accessor =
                    property.PropertyType.GetGenericTypeDefinition() == typeof(TypedSheet<>)
                        ? "GetSheet"
                        : "GetSubrowSheet";
                var method = typeof(ExCollection)
                    .GetMethods()
                    .Single(m => m.Name == accessor && m.IsGenericMethodDefinition);
                var generic = method.MakeGenericMethod(type).Invoke(game.GameData, null);
                Check(ReferenceEquals(table, generic), $"generic sheet {property.Name}");
                var row = table.Cast<TypedRecord>().FirstOrDefault();
                if (row == null)
                {
                    empty++;
                    continue;
                }
                rows++;
                _ = row.ToString();
                ReadMembers(row, property.Name);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"{property.Name}: {ex.GetBaseException().Message}");
                errors++;
            }
        }
        Console.WriteLine(
            $"{rows} sampled rows, {empty} empty sheets, {members} getters, {errors} failures"
        );
        Check(rows > 0 && errors == 0, "generated API sweep");
    }

    private static void CheckLanguageAliases(ExCollection data)
    {
        var text = data.GetSheet<Item>()[4729].Name;
        Check(
            text.En == text.English
                && text.Ja == text.Japanese
                && text.Fr == text.French
                && text.De == text.German
                && text.Chs == text.ChineseSimplified
                && text.Tc == text.TraditionalChinese
                && text.Ko == text.Korean,
            "localized text aliases"
        );
        Check(
            LanguageExtensions.GetFromCode("Ko") == Language.Korean
                && LanguageExtensions.GetFromCode("Kr") == Language.Unsupported
                && Language.Korean.GetSuffix() == "_ko",
            "Korean alias and physical file suffix"
        );

        var japanese = data.In(Language.Japanese);
        Check(
            data.GetSheet<Status>()[2].Description.Ja
                == japanese.GetSheet<Status>()[2].Description.ToString(),
            "description alias"
        );
        Check(
            data.GetSheet<DefaultTalk>()[589824].Text[0].Ja
                == japanese.GetSheet<DefaultTalk>()[589824].Text[0].ToString(),
            "text array alias"
        );
        Check(
            data.GetSheet<Quest>()[65537].QuestParams[0].ScriptInstruction.Ja
                == japanese.GetSheet<Quest>()[65537].QuestParams[0].ScriptInstruction.ToString(),
            "nested text alias"
        );
        Check(
            data.GetSubrowSheet<QuestDefineClient>()[65776, 0].Text.Ja
                == japanese.GetSubrowSheet<QuestDefineClient>()[65776, 0].Text.ToString(),
            "subrow text alias"
        );
    }

    private static void CheckInstallations(ARealmReversed realm)
    {
        var china = realm.GetClient(ClientEdition.China);
        var global = realm.GetClient(ClientEdition.Global);
        var korean = realm.GetClient(ClientEdition.Korea);
        var taiwan = realm.GetClient(ClientEdition.Taiwan);
        Check(china == realm.DefaultClient && china.GameData == realm.GameData, "default client");
        Check(!china.TryIn(Language.English, out _), "strict client language selection");
        Check(korean.In(Language.Korean).Client == korean, "Korean client");
        var english = global.In(Language.English);
        var quest = china.GameData.GetSheet<Quest>()[65537];
        Check(quest.TryIn(english, out var other) && other.GameData == english, "explicit quest");
        Check(quest.In(Language.English).GameData == english, "unique language route");
        Check(quest.QuestParams[0].In(english).GameData == english, "explicit nested fields");
        var sub = china.GameData.GetSubrowSheet<QuestDefineClient>()[65776, 0];
        Check(
            sub.TryIn(english, out var translated) && translated.SubId == sub.SubId,
            "explicit subrow"
        );
        var items = china.GameData.GetSheet<Item>();
        var olderItems = taiwan.GameData.GetSheet<Item>();
        var missing = items.Keys.Except(olderItems.Keys).Take(1);
        foreach (var id in missing)
            Check(!items[id].TryIn(taiwan.GameData, out _), "missing row in older installation");
        var seasonal = china.GameData.GetSheet<Quest>()[67080];
        Check(
            seasonal.Name.ToString().Length > 0
                && seasonal.TryIn(english, out var blank)
                && blank.Name.ToString() == ""
                && seasonal.Name[english] == "",
            "preserve empty seasonal quest in the target client"
        );

        // Two independent opens of the same build exercise overlapping languages and caches.
        using var multiple = ARealmReversed.OpenLocal(
            null,
            Language.ChineseSimplified,
            new GameClient(china.Path),
            new GameClient(global.Path),
            new GameClient(global.Path, Language.English, Language.Japanese),
            new GameClient(global.Path, Language.English) { Edition = ClientEdition.Benchmark }
        );
        var first = multiple.Clients[1].In(Language.English);
        var second = multiple.Clients[2].In(Language.English);
        Check(first.Client.Edition == second.Client.Edition, "edition before filtering");
        Check(first.GetSheet<Item>() != second.GetSheet<Item>(), "same-language cache isolation");
        var item = multiple.GameData.GetSheet<Item>()[4729];
        Check(!item.Name.TryGet(Language.English, out _), "ambiguous cross-client language");
        try
        {
            _ = item.In(Language.English);
            throw new Exception("ambiguous client selected");
        }
        catch (InvalidOperationException) { }
        var switched = item.In(first).In(second);
        Check(
            switched.GameData == second
                && switched.In(Language.Japanese).GameData.Client == second.Client,
            "same-language installation switch and local language preference"
        );
        Check(
            item.Name.TryGet(second, out var name) && name == switched.Name.En,
            "explicit text route"
        );
        var merged = multiple.GetMergedSheet<Item>()[4729];
        Check(
            merged.Localizations.Count() == 5
                && merged.Variants.Count() == 3
                && merged.Name.En == item.Name[first],
            "overlapping language views"
        );
        var reward = multiple.GameData.GetSheet<SpecialShop>()[1769473].Listing[0].Receives[0];
        Check(reward.In(second).Item?.GameData == second, "foreign key follows installation");
    }

    private static void CheckInferredQuests(ARealmReversed game)
    {
        var taiwan = game.GetClient(ClientEdition.Taiwan);
        var china = game.GetClient(ClientEdition.China);
        var data = taiwan.GameData;
        var check = data.CheckSheet<Quest>();
        if (check.Status != LayoutStatus.MissingVersion)
            return;
        var quests = data.TryGetSheet<Quest>();
        Check(quests?.IsInferred == true, "inferred Quest available");
        var first = quests![65537];
        Check(
            first.IsInferred
                && first.HasField(nameof(Quest.Id))
                && first.Name.Tc == "招募冒險者"
                && first.Id.ToString() == china.GameData.GetSheet<Quest>()[65537].Id.ToString(),
            "cross-version identity and name"
        );
        var merged = game.GetMergedSheet<Quest>();
        var primary = merged[65537];
        Check(
            !primary.IsInferred
                && primary.Name.Translations.GetValueOrDefault("tc") == first.Name.Tc
                && primary.Localizations.Single(q => q.GameData == data).IsInferred
                && primary.Variants.Any(q => q.GameData.Client == taiwan)
                && merged.Checks[taiwan].Status == LayoutStatus.MissingVersion,
            "inference preserves installation identity and strict status"
        );
        if (
            check.Fingerprint == 529298480
            && china.GameData.CheckSheet<Quest>().Fingerprint == 179568153
        )
        {
            Check(
                !first.HasField(nameof(Quest.Festival))
                    && quests.Definition.GetColumnIndex(nameof(Quest.EventIconType)) == 1520
                    && first.IssuerStartId == primary.IssuerStartId,
                "partial column mapping"
            );
            try
            {
                _ = first.FestivalId;
                throw new Exception("unmapped link returned a stored value");
            }
            catch (KeyNotFoundException) { }
        }
        using var strict = ARealmReversed.OpenLocal(
            null,
            Language.ChineseSimplified,
            new GameClient(china.Path),
            new GameClient(taiwan.Path) { AllowInferredColumns = false }
        );
        var old = strict.GetClient(ClientEdition.Taiwan);
        Check(
            old.GameData.TryGetSheet<Quest>() == null
                && strict.GetMergedSheet<Quest>().SkippedClients.ContainsKey(old),
            "strict client excluded"
        );
        try
        {
            _ = old.GameData.GetSheet<Quest>();
            throw new Exception("strict read accepted inferred layout");
        }
        catch (InvalidDataException) { }
        Console.WriteLine(
            $"Inferred Quest {quests.Definition.Fields.Count()} fields, {first.Name.Tc}"
        );
    }

    private static void CheckMergedSheets(ARealmReversed realm)
    {
        var china = realm.GetClient(ClientEdition.China);
        var global = realm.GetClient(ClientEdition.Global);
        var korea = realm.GetClient(ClientEdition.Korea);
        var taiwan = realm.GetClient(ClientEdition.Taiwan);
        var quests = realm.GetMergedSheet<Quest>();
        Check(ReferenceEquals(quests, realm.GetMergedSheet<Quest>()), "merged cache");
        Check(
            !quests.TryGetRow(65536, out _)
                && china.GameData.GetSheet<Quest>().TryGetRow(65536, out _),
            "raw placeholder retained"
        );
        Check(
            quests[69275].Id.ToString().Length > 0 && !quests[69275].IsEmpty,
            "unnamed scripted quest"
        );
        var seasonal = quests[67080];
        var korean = quests[67679];
        Check(
            seasonal.GameData.Client == china && korean.GameData.Client == korea,
            "seasonal quest primary"
        );
        Check(
            korean.Name.Ko.Length > 0
                && korean.Name.Chs == ""
                && korean.Name.En == ""
                && !korean.Name.TryGet(Language.English, out _)
                && korean.Name.Translations.GetValueOrDefault("ko") == korean.Name.Ko,
            "Korean seasonal translations"
        );
        Check(
            korean.IssuerNpc?.GameData.Client == korea && korean.In(china.GameData).IsEmpty,
            "local links and explicit whole-row switch"
        );
        Check(
            seasonal.AvailableClients.Contains(china)
                && !seasonal.AvailableClients.Contains(global)
                && !seasonal.AvailableLanguages.Contains(Language.English)
                && seasonal.In(global.GameData).Name.ToString() == "",
            "seasonal availability"
        );
        Check(
            !quests.SkippedClients.ContainsKey(taiwan)
                && quests.InferredClients.Contains(taiwan) == !quests.Checks[taiwan].Compatible,
            "readable inferred client retained with layout diagnostics"
        );
        var expected = realm
            .Clients.Where(c => c.GameData.CanReadSheet<Quest>())
            .SelectMany(c => c.GameData.GetSheet<Quest>())
            .Where(q => q.Name.ToString().Length > 0 || q.Id.ToString().Length > 0)
            .Select(q => q.RowId)
            .Distinct()
            .Order()
            .ToArray();
        Check(quests.Select(q => q.RowId).SequenceEqual(expected), "quest key union and order");
        var items = realm.GetMergedSheet<Item>();
        var cake = items[4729];
        Check(
            cake.Name.En == "Snowflake Peak"
                && cake.AvailableLanguages.Count() == 7
                && cake.Localizations.Select(row => row.GameData.Language).Distinct().Count() == 7
                && cake.Variants.Count() == 4
                && cake.Name.Translations.Count == 7,
            "language vs installation"
        );
        Check(items[8219].Name.En == "" && items[8219].Name.Chs.Length != 0, "item placeholder");
        var subrows = realm.GetMergedSubrowSheet<GilShopItem>();
        var first = subrows[262144, 0];
        Check(
            first.SubId == 0
                && first.Localizations.All(row => row.SubId == 0)
                && subrows[262144]
                    .Select(r => r.SubId)
                    .SequenceEqual(subrows[262144].Select(r => r.SubId).Distinct().Order()),
            "subrow union"
        );
        Check(!subrows.TryGetRow(262144, -1, out _), "absent subrow");
        Parallel.For(
            0,
            64,
            _ =>
            {
                Check(
                    realm.GetMergedSheet<Quest>()[67679].GameData.Client == korea,
                    "concurrent primary"
                );
                Check(items[4729].Name.Ja == cake.Name.Ja, "concurrent translations");
            }
        );
        Console.WriteLine(
            $"Merged {expected.Length} quests. Item #4729 spans {cake.AvailableLanguages.Count()} languages and {cake.Variants.Count()} installations"
        );
    }

    private static void CheckQuestVersions(ARealmReversed game)
    {
        // Minimal fixture only. The older installation deliberately lacks all generated links.
        var china = game.GetClient(ClientEdition.China);
        var taiwan = game.GetClient(ClientEdition.Taiwan);
        if (
            china.GameData.CheckSheet<Quest>().Fingerprint != 179568153
            || taiwan.GameData.CheckSheet<Quest>().Fingerprint != 529298480
        )
            return;
        var temp = Directory.CreateTempSubdirectory("sc-merged-versions-");
        try
        {
            File.WriteAllText(
                Path.Combine(temp.FullName, "Quest.json"),
                """
                {"sheet":"Quest","versions":[
                  {"fingerprints":[529298480],"fields":[{"name":"Name","column":0},{"name":"Id","column":1}]}
                ]}
                """
            );
            using var both = ARealmReversed.OpenLocal(
                null,
                Language.TraditionalChinese,
                new GameClient(taiwan.Path) { DefinitionDirectory = temp.FullName },
                new GameClient(china.Path)
            );
            var merged = both.GetMergedSheet<Quest>();
            var row = merged[65537];
            Check(
                row.GameData == both.GameData
                    && row.Variants.Count() == 2
                    && row.Name.Tc == "招募冒險者"
                    && row.Name.Chs == "招募冒险者",
                "multi-version typed merge"
            );
            Check(
                row.HasField(nameof(Quest.Name))
                    && !row.HasField(nameof(Quest.IssuerStart))
                    && row.In(Language.ChineseSimplified).IssuerStartId > 0
                    && row.GameData.Client.DefinitionSource == temp.FullName
                    && both.Clients[1].DefinitionSource == "embedded",
                "field availability"
            );
            try
            {
                _ = row.IssuerStartId;
                throw new Exception("missing link silently returned a stored key");
            }
            catch (KeyNotFoundException) { }
            var old = both.GameData.GetSheet<Quest>();
            var newer = both.Clients[1].GameData.GetSheet<Quest>();
            var extra = newer.Keys.Except(old.Keys).Where(id => !newer[id].IsEmpty).ToArray();
            Check(
                extra.Length != 0
                    && extra.All(id =>
                        merged[id].GameData == both.Clients[1].GameData && merged[id].Name.Tc == ""
                    ),
                "newer-only quest keys with older default"
            );
            Check(
                merged.Keys.SequenceEqual(
                    old.Concat(newer).Where(q => !q.IsEmpty).Select(q => q.RowId).Distinct().Order()
                ),
                "exact union with different key sets"
            );
            both.Dispose();
            try
            {
                _ = merged[65537];
                throw new Exception("merged sheet survived disposal");
            }
            catch (ObjectDisposedException) { }
        }
        finally
        {
            temp.Delete(true);
        }
    }

    private static void CheckRemapping(string[] clients)
    {
        // Different physical slots of the same type at offset 56 on the two Action layouts.
        var temp = Directory.CreateTempSubdirectory("sc-versions-");
        var path = Path.Combine(temp.FullName, "Action.json");
        try
        {
            File.WriteAllText(
                path,
                """
                {"sheet":"Action","versions":[
                  {"fingerprints":[3307302936],"fields":[{"name":"Probe","column":15}]},
                  {"fingerprints":[4168753411],"fields":[{"name":"Probe","column":14}]}
                ]}
                """
            );
            using var two = new ARealmReversed(
                temp.FullName,
                Language.ChineseSimplified,
                new GameClient(clients[0]),
                new GameClient(clients[3])
            );
            var field = two.GameData.GetDefinedSheet<SaintCoinach.Xiv.Action>()[1]["Probe"];
            var translated = field[Language.TraditionalChinese];
            Check(
                field.Column == 15 && translated.Column == 14 && translated.Raw is sbyte,
                "version-specific rebinding"
            );
            Console.WriteLine($"Action probe CN #{field.Column} -> TC #{translated.Column}");
        }
        finally
        {
            File.Delete(path);
            temp.Delete();
        }
    }
}
