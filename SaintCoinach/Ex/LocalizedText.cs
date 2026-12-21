#nullable enable
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using SaintCoinach.Text;

namespace SaintCoinach.Ex;

public readonly struct LocalizedText
{
    #region Fields

    private readonly DefinedValue source;
    private readonly string? fieldName;

    #endregion
    public LocalizedText(DefinedValue source) => this.source = source;

    internal LocalizedText(DefinedValue parent, string fieldName) =>
        (source, this.fieldName) = (parent, fieldName);

    #region Properties

    private DefinedValue Value => fieldName == null ? source : source[fieldName];
    public XivString RichText =>
        fieldName == null
            ? source.Read<XivString>()
            : source.ReadField(fieldName, PhysicalRowExtensions.ReadString);
    public string this[Language language] =>
        source.Merged != null ? (TryGet(language, out var text) ? text : string.Empty)
        : language == source.Sheet.Language ? ToString()
        : Value.In(language).Read<string>();
    public string this[ExCollection target] =>
        target == source.Sheet.GameData ? ToString() : Value.In(target).Read<string>();
    public IReadOnlyDictionary<string, string> Translations
    {
        get
        {
            var translations = new Dictionary<string, string>();
            foreach (var language in source.Sheet.GameData.Source.Game.Languages)
                if (TryGet(language, out var text) && !string.IsNullOrWhiteSpace(text))
                    translations.Add(language.GetCode(), text);
            return translations;
        }
    }

    public string ChineseSimplified => this[Language.ChineseSimplified];
    public string TraditionalChinese => this[Language.TraditionalChinese];
    public string ChineseTraditional => this[Language.ChineseTraditional];
    public string Japanese => this[Language.Japanese];
    public string English => this[Language.English];
    public string German => this[Language.German];
    public string French => this[Language.French];
    public string Korean => this[Language.Korean];

    public string En => English;
    public string Ja => Japanese;
    public string Fr => French;
    public string De => German;
    public string Chs => ChineseSimplified;
    public string Tc => TraditionalChinese;
    public string Ko => Korean;

    #endregion
    public override string ToString() => RichText.ToString();

    public bool TryGet(Language language, [NotNullWhen(true)] out string? text)
    {
        text = null;
        source.Sheet.GameData.EnsureOpen();
        if (source.Merged is { } merged)
            return merged.Find(language) is { } sheet && TryGet(sheet.GameData, out text);
        return source.Sheet.GameData.TryIn(language, out var data) && TryGet(data, out text);
    }

    public bool TryGet(ExCollection target, [NotNullWhen(true)] out string? text)
    {
        text = null;
        source.Sheet.GameData.EnsureOpen();
        var translated = source;
        if (source.Sheet.GameData != target && !source.TryIn(target, out translated))
            return false;
        if (fieldName != null)
        {
            if (
                !translated.Sheet.HasField(
                    translated.Sheet.Binding.Child(translated.Path, fieldName)
                )
            )
                return false;
            translated = translated[fieldName];
        }
        text = translated.Read<string>();
        return true;
    }
}
