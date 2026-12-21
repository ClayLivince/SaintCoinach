#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using SaintCoinach.Definitions;
using SaintCoinach.Inspection;
using IOPath = System.IO.Path;

namespace SaintCoinach.Ex;

/// <summary>One opened SqPack installation. Language selection here never crosses installations.</summary>
public sealed class ClientInstallation
{
    private readonly Dictionary<Language, ExCollection> views = new();
    internal SheetSource Source { get; }
    public string Path => Source.Path;
    public string DefinitionSource => Source.DefinitionSource;
    public ClientEdition Edition { get; }
    public string Build { get; }
    public IReadOnlyCollection<Language> Languages => views.Keys;
    public Language DefaultLanguage { get; }
    public ExCollection GameData => In(DefaultLanguage);
    public string LayoutSignature
    {
        get
        {
            Source.Game.EnsureOpen();
            return Source.Signature;
        }
    }

    internal ClientInstallation(SheetSource source, GameClient options, Language preferred)
    {
        Source = source;
        var available = options.AllowPartialSheets
            ? source.Reader.DetectLanguages()
            : source.Reader.GetInstalledLanguages<Xiv.Item>();
        if (available.Count == 0)
            throw new InvalidDataException($"No complete Item language in {Path}.");

        // Classify before applying the caller's language filter.
        Edition = options.Edition ?? DetectEdition(source, available);
        try
        {
            Build = ClientInventory.Build(source.Reader.PackCollection);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Build = "";
        }
        foreach (var language in options.Languages.Length == 0 ? available : options.Languages)
        {
            if (
                (language == Language.None && !options.AllowPartialSheets)
                || !available.Contains(language)
            )
                throw new ArgumentException($"{Path} does not provide {language}.");
            views.Add(language, new ExCollection(this, language));
        }
        DefaultLanguage =
            views.ContainsKey(preferred) && preferred != Language.None ? preferred
            : views.ContainsKey(Language.English) ? Language.English
            : views.Keys.First();
    }

    private static ClientEdition DetectEdition(
        SheetSource source,
        IReadOnlyList<Language> available
    )
    {
        var game = source.Reader.PackCollection.DataDirectory.Parent;
        try
        {
            if (
                game?.Name.Equals("game", StringComparison.OrdinalIgnoreCase) == true
                && game.Parent is { } root
            )
            {
                if (
                    File.Exists(IOPath.Combine(game.FullName, "GraphAdapterDesc.exe"))
                    || root.EnumerateFiles("ffxiv-*-bench.exe").Any()
                )
                    return ClientEdition.Benchmark;
                if (
                    File.Exists(IOPath.Combine(root.FullName, "FFXIVBootV3.exe"))
                    && Directory.Exists(IOPath.Combine(root.FullName, "sdo"))
                )
                    return ClientEdition.China;
                if (
                    File.Exists(IOPath.Combine(root.FullName, "boot", "ffxivboot64.exe"))
                    && available.Contains(Language.English)
                    && available.Contains(Language.Japanese)
                )
                    return ClientEdition.Global;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A caller may have access only to the SqPack directory.
        }

        // Use shipped pages, never the EXH language list or the folder's display name.
        if (available.Count == 1)
            return available[0] switch
            {
                Language.ChineseSimplified => ClientEdition.China,
                Language.Korean => ClientEdition.Korea,
                Language.TraditionalChinese or Language.ChineseTraditional => ClientEdition.Taiwan,
                _ => ClientEdition.Unknown,
            };
        return
            available.Count == 4
            && available.Contains(Language.English)
            && available.Contains(Language.Japanese)
            && available.Contains(Language.German)
            && available.Contains(Language.French)
            ? ClientEdition.Global
            : ClientEdition.Unknown;
    }

    public bool TryIn(Language language, [NotNullWhen(true)] out ExCollection? data)
    {
        Source.Game.EnsureOpen();
        return views.TryGetValue(language, out data);
    }

    public ExCollection In(Language language) =>
        TryIn(language, out var data)
            ? data
            : throw new NotSupportedException($"{Path} does not provide {language}.");

    public IReadOnlyList<DefinitionCheck> CheckLayouts()
    {
        Source.Game.EnsureOpen();
        return Source
            .Reader.AvailableSheets.Where(n => !n.Contains('/'))
            .Union(Source.Definitions.Keys)
            .Order(StringComparer.Ordinal)
            .Select(Source.Inspect)
            .ToArray();
    }

    internal void Clear()
    {
        foreach (var view in views.Values)
            view.Clear();
    }
}
