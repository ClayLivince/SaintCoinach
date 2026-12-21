# SaintCoinach V2

SaintCoinach reads **Final Fantasy XIV** data directly from a local game installation. Use the .NET 10 library to follow links between sheets, compare regional clients or inspect files inside SqPack archives. The command-line tool can read a single field or export a sheet without writing C#.

For a desktop browser with maps, audio playback and 3D previews, see [Godbert V2](https://github.com/ClayLivince/SaintCoinach.Godbert). This guide covers the `v2/core` branch of the library.

| Goal | Start here |
| --- | --- |
| Look up an item or export a table | [SaintCoinach.Cmd](#saintcoinachcmd) |
| Build an application with strongly typed game data | [Read sheets](#read-sheets) |
| Compare translations or regional releases | [Select an installation](#select-an-installation) and [merge rows](#merge-rows-across-clients) |
| Investigate a layout change after a patch | [Definition selection](#definition-selection) |
| Find textures referenced by a UI layout | [Inspect client files](#inspect-client-files) |

## Build

Use the .NET 10 SDK or a compatible newer SDK with .NET 10 targeting support. The full solution includes a Windows graphics viewer. For the library alone, build `SaintCoinach/SaintCoinach.csproj`.

The [SaintCoinach.Definitions](SaintCoinach.Definitions/SaintCoinach.Definitions.csproj) project in this repository reads definitions and matches sheet layouts. The [JSON data](https://github.com/ClayLivince/SaintCoinach.Definitions/tree/v2) lives in the `definitions` submodule. A recursive clone checks out the revision pinned by SaintCoinach. You can build without a separate `SaintCoinach.Schema` checkout.

```powershell
git clone --branch v2/core --recurse-submodules https://github.com/ClayLivince/SaintCoinach.git SaintCoinach.V2
cd SaintCoinach.V2
dotnet build SaintCoinach.sln -c Release
dotnet ./CoreChecks/bin/Release/net10.0/CoreChecks.dll
```

For an existing checkout, run `git submodule update --init --recursive` before building and whenever a pull changes the pinned revision.

The build reads `definitions/Definitions`, generates the C# types in `SaintCoinach.Xiv` and embeds the sheet definitions and layouts. To build against another local set, pass `-p:DefinitionRoot="D:\src\SaintCoinach.Definitions\Definitions"` to MSBuild.

Reference `SaintCoinach/SaintCoinach.csproj` from your application. If you copy build outputs manually, keep the `config` directory and runtime dependencies alongside the library. The default CoreChecks run uses fixtures. To exercise asset readers against a local installation, append `--assets "C:\Games\FINAL FANTASY XIV Online\game\sqpack"` to the last command.

## Read sheets

`ARealmReversed` owns the clients and their packs. Use `GameData` for the default language and keep the realm open while reading rows or following links. Replace the sample path and language with ones available on your machine.

```csharp
using System;
using System.Linq;
using SaintCoinach;
using SaintCoinach.Ex;
using SaintCoinach.Xiv;
using Action = SaintCoinach.Xiv.Action;

using var realm = new ARealmReversed(@"C:\Games\FINAL FANTASY XIV Online", Language.English);
var data = realm.GameData;
var item = data.GetSheet<Item>()[4729];
var action = data.GetSheet<Action>()[9];
var entry = data.GetSubrowSheet<GilShopItem>().First();

Console.WriteLine($"{item.Name} · {action.Name} · {entry.RowId}.{entry.SubId}");
```

The alias distinguishes the generated `Action` row from `System.Action`. Generated rows, subrows and nested field groups inherit `SaintCoinach.Ex.TypedRecord`. A row's `GameData` selects the same client and language as its sheet. For a subrow sheet, use `sheet[id]` to enumerate a group or `sheet[id, subId]` to read one entry.

```csharp
var japanese = data.In(Language.Japanese);
var japaneseItem = japanese.GetSheet<Item>()[4729];
Console.WriteLine(japaneseItem.Name);
```

Generated text fields expose `LocalizedText`, including descriptions, array elements, subrows and nested fields. Use `item.Name.ToString()` for the current language, or select a language directly with `.En`, `.Ja`, `.Fr`, `.De`, `.Chs`, `.Tc` or `.Ko`. These are aliases for the full language properties. For example, `status.Description.Ja` returns the same string as `status.Description.Japanese`. When a client, row or field may be unavailable, use `item.Name.TryGet(Language.Korean, out var text)`. Use `ko` for Korean on the command line.

Cross-client lookups use the same sheet, row ID, subrow ID and logical field path. Each client resolves that path against its own layout. For example, `item.Name.En` reads only the name from the English client. Use `data.In(Language.English).GetSheet<Item>().TryGetRow(item.RowId, out var englishItem)` to check the entire English row, including its icon and numeric fields.

A readable field can contain an empty string. `TryGet` returns `true` in that case and `false` for a missing language, incompatible sheet, missing row or missing target field. A direct language property throws if the target row is absent. No other language is substituted. For a display label, choose a fallback explicitly.

```csharp
var label = item.Name.TryGet(Language.English, out var en) && !string.IsNullOrWhiteSpace(en)
    ? en
    : item.Name.ToString();
```

Language views can be used concurrently. The selected client must provide the requested language. For multiple installations, pass a default language and one `GameClient` per installation to the realm constructor. `realm.Tables.Item` shares the cached sheet returned by `realm.GameData.GetSheet<Item>()`.

| Task | API |
| --- | --- |
| Read a generated row | `data.GetSheet<Item>()[id]` |
| Check availability before reading | `data.CanReadSheet<Item>()` or `data.TryGetSheet<Item>()` |
| Inspect the layout match | `data.CheckSheet<Item>()` |
| Resolve a name supplied by a browser or export command | `data.GetDefinedSheet(name)` |
| Read physical columns without a definition | `data.GetRawSheet<Item>()` or `data.GetRawSheet(name)` |
| Open files from the selected client | `data.Packs` |

### Select an installation

`realm.Clients` exposes each opened installation in input order. Each owns its own packs, layout bindings and cached language views, including when two copies have the same build and language. `realm.DefaultClient` is the first installation providing the requested default language. With `Language.None`, the realm prefers English when available.

The following examples use `cnPath` and `globalPath` for the installation directories of the Chinese and global clients. Set these strings to your own paths.

```csharp
using var clients = new ARealmReversed(
    Language.ChineseSimplified,
    new GameClient(cnPath),
    new GameClient(globalPath)
);
var china = clients.GetClient(ClientEdition.China);
var global = clients.GetClient(ClientEdition.Global);
var enData = global.In(Language.English);
var selectedQuest = china.GameData.GetSheet<Quest>()[67080];

if (selectedQuest.TryIn(enData, out var other))
    Console.WriteLine(other.Name.ToString());

var japaneseQuest = selectedQuest.In(global.In(Language.Japanese));
var englishName = selectedQuest.Name[enData];
```

- `client.In(language)` is restricted to that installation. `row.In(targetData)` transfers the whole record, including linked rows. `TryIn` tests whether the target row and path exist. An empty placeholder row still exists.
- `row.In(language)`, `data.In(language)` and text aliases prefer the current installation. If it lacks that language, they use the unique matching installation. An ambiguous cross-client request throws `InvalidOperationException` or returns `false` from `TryGet`. Use an explicit view in that case.
- `GetClient(edition)` requires a unique match. Select a specific entry from `Clients` by input position or `Path` for multiple installations of the same edition. `Build` may be empty or shared by multiple installations.
- Edition detection uses installation markers and the shipped EXD languages before applying any caller language filter. Custom or incomplete installations can be ambiguous. Override the hint with `new GameClient(path) { Edition = ClientEdition.Global }`. The edition never determines cache identity.

### Merge rows across clients

Use `GetMergedSheet<T>()` to export all populated rows once, including regional quests and rows that only exist in a newer installation. The entries are the same generated types returned by `GetSheet<T>()`. Use `GetMergedSubrowSheet<T>()` for groups keyed by row ID and subrow ID.

```csharp
var quests = clients.GetMergedSheet<Quest>();
foreach (var quest in quests)
{
    Console.WriteLine($"{quest.RowId} {quest.Name} ({quest.GameData.Client.Edition})");
    foreach (var localized in quest.Localizations)
        Console.WriteLine($"{localized.GameData.Language.GetCode()} {localized.Name}");
}

var entries = clients.GetMergedSubrowSheet<GilShopItem>()[262144];
foreach (var skipped in quests.SkippedClients)
    Console.WriteLine($"{skipped.Key.Path} ({skipped.Value})");
```

The union uses the actual keys in sorted order. The default installation and its preferred language have priority. If that row is missing or empty, the first populated view in installation order supplies the entire row. Links, rewards and NPCs stay on that view. Each realm caches merged sheets and their row selections. Ordinary sheets still expose the original rows, including placeholders.

- `quest.Localizations` yields one populated row per language. `quest.Variants` yields one per installation. `AvailableLanguages` and `AvailableClients` list the corresponding keys. For overlapping languages the first populated view wins. Explicit `quest.In(client.In(language))` can still examine a physical placeholder.
- A language shortcut such as `quest.Name.En` returns an empty string on a merged row when that language has no populated row. `TryGet` distinguishes this case from a readable empty field. `quest.Name.Translations` maps language codes such as `chs` and `ko` to nonblank strings. Ordinary rows retain strict language access.
- A quest with a script ID but no name is retained. Item placeholders require an empty name, no icon and no UI category. The generic rule only drops text-bearing rows with empty text and zero values in every other physical column. Numeric-only rows are preserved.
- Merged views include installations with a usable partial mapping. `InferredClients` lists those installations, `Checks` preserves the original layout diagnostics, and `SkippedClients` lists excluded installations such as benchmarks and unreadable sheets. If no installation can supply the sheet, the request fails.

### Definition selection

When an exact layout is unavailable, the reader uses the available V2 layout snapshots to align columns by default. Only same-type, one-to-one matches within the same row variant are bound. Inference cannot establish that two columns have identical meaning. An absent table, an unknown definition, or a missing usable snapshot cannot supply a typed row. Raw access remains available for installed sheets.

```csharp
foreach (var variant in clients.GetMergedSheet<Quest>()[65537].Variants)
{
    Console.WriteLine($"{variant.GameData.Client.Edition} {variant.Name} {variant.IsInferred}");
    if (variant.HasField(nameof(Quest.Festival)))
        Console.WriteLine(variant.FestivalId);
}
```

`CheckSheet<T>()` and the CLI `check` command report exact compatibility. Use `CanReadSheet<T>()` to test readability, `IsInferred` on a sheet or row to identify a partial mapping, and `HasField` before accessing a field that might be missing. To require exact layouts, set `new GameClient(path) { AllowInferredColumns = false }`. An explicitly pinned definition release always requires exact matches.

By default each installation resolves the layout version for its own EXH fingerprint. Separate local V2 definition sets can also be used in the same realm.

```csharp
using var versions = ARealmReversed.OpenLocal(null, Language.ChineseSimplified,
    new GameClient(cnPath),
    new GameClient(tcPath) { DefinitionDirectory = tcDefinitions });
```

Here `tcPath` points to the Traditional Chinese client and `tcDefinitions` to its local `Definitions` folder. `DefinitionDirectory` takes precedence over the realm's definition source, including release selection. Its `config/xiv.json` is used when present, otherwise the realm rules apply. Check `client.DefinitionSource` for the selected directory. Generated properties share the same public types across compatible layouts. Check `selectedQuest.HasField(nameof(Quest.IssuerStart))` before reading `selectedQuest.IssuerStartId` on older layouts. Missing link fields throw `KeyNotFoundException` so they remain distinct from a stored zero.

The standard constructor uses embedded definitions by default. `SAINTCOINACH_DEFINITIONS` selects a local directory. When no directory is set, `SAINTCOINACH_DEFINITION_REPO` and the optional `SAINTCOINACH_DEFINITION_PIN` select a release source. Use `ARealmReversed.OpenLocal(null, Language.English, new GameClient(path))` for embedded definitions independent of process settings, or pass an explicit directory in place of `null`. Use `ARealmReversed.Open` with `ReleaseOptions` for explicit release selection.

## Inspect client files

Use a game-relative path with forward slashes. For example, this reads the UI layout for the server information bar and lists its resource references without opening every linked file. It reuses the `data` view from [Read sheets](#read-sheets).

```csharp
const string path = "ui/uld/dtr.uld";
if (data.Packs.TryGetFile(path, out var file))
{
    var layout = SaintCoinach.Inspection.AssetInspector.Describe(
        path, file.GetData(), System.Threading.CancellationToken.None);
    foreach (var resource in layout.RelatedFiles)
        Console.WriteLine(resource);
}
```

`Describe` returns a tree of inspection nodes and a list of related files. The library also contains readers for textures, SCD audio, models, materials, animations, effects, territory layouts and cutscenes. Godbert uses these readers to build interactive previews.

## SaintCoinach.Cmd

From the repository root on Windows, run the following commands after a Release build. Choose a language your client supports and a new filename for CSV output.

```powershell
$game = "C:\Games\FINAL FANTASY XIV Online"
$cli = ".\SaintCoinach.Cmd\bin\Release\net10.0\SaintCoinach.Cmd.exe"
& $cli read Item 4729 Name --game $game --lang en
& $cli read Action 9 Name --game $game --lang en
& $cli check --game $game --details
& $cli csv Item --game $game --out Item.csv
& $cli shop 1769473 --game $game
```

Repeat `--game` for additional clients. Omit `--lang` on a `read` command to see all available translations. Use `& $cli --help` for language, directory and release options. To start the interactive console, run `& $cli $game global`. The other client selectors are `cn`, `ko` and `tc`.

| Interactive commands | Operation |
| --- | --- |
| `lang` | Show or change the selected language |
| `exd`, `allexd`, `exdheader` | Export named sheet data or headers |
| `exd json` | Export structured JSON arrays, one record per line by default |
| `rawexd`, `allrawexd`, `sql` | Export physical values or SQL |
| `raw`, `image`, `ui`, `uiHD` | Extract files, images and icons |
| `bgm`, `scd`, `maps`, `furn_mdl_tex` | Export audio, maps or furniture assets |

### Export JSON

In the interactive console, use `exd json` for all sheets or add sheet names to select a subset.
Each sheet goes to `<game-version>/exd/<sheet>.json` in the current working directory.
Plain `exd` still exports CSV. From PowerShell, quote each complete console command.

```powershell
& $cli $game global "exd json Item Action" "exit"
& $cli $game global "exd json --indent Map" "exit"
& $cli $game global "exd json --compact SpecialShop" "exit"
```

Each file is a UTF-8 JSON array. The default (`--lines`) puts each record on its own line
with the array brackets on separate lines. Use `--indent` for nested indentation or
`--compact` for a single line. All three preserve the same data.

Records include `$row` and, for subrows, `$subrow`. Groups and repeated fields become
objects and arrays. Links retain their raw IDs. Unnamed columns use `Column` followed by
the zero-based column index.

## Project history and licenses

This branch builds on [SaintCoinach](https://github.com/xivapi/SaintCoinach). The desktop application now lives in the separate [Godbert repository](https://github.com/ClayLivince/SaintCoinach.Godbert). See [LICENSE](LICENSE) for the library license and [third-party notices](SaintCoinach/licenses) for bundled components.
