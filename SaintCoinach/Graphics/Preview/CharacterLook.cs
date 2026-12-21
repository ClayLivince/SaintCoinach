#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using SaintCoinach.Imaging;
using SaintCoinach.Xiv;
using G = SaintCoinach.Graphics;

namespace SaintCoinach.Graphics.Preview;

using Vector3 = System.Numerics.Vector3;

// A snapshot of the active client's customization resources, shared by stills and PAPs.
public sealed partial class CharacterBuilder
{
    public SkinTone[] Palette(CharacterPreset c, string field) => Palette(c, field, true);

    SkinTone[] Palette(CharacterPreset c, string field, bool forInterface)
    {
        if (colors.Value is not { } data || data.Clan(c.Tribe, c.Gender) is not { } clan)
            return [];
        var shared = forInterface ? data.Interface : data.Model;
        var palette = field switch
        {
            "HairColor" => forInterface ? clan.InterfaceHair : clan.Hair,
            "SkinColor" => forInterface ? clan.InterfaceSkin : clan.Skin,
            "HairHighlightColor" => shared.Highlights,
            "LipColor" => shared.Lips,
            "FacialFeatureColor" => shared.Features,
            "FacePaintColor" => shared.FacePaint,
            _ => shared.Eyes,
        };
        return palette.Select((color, i) => new SkinTone(i, color.R, color.G, color.B)).ToArray();
    }

    public Dictionary<(int Code, int Value), int> ChoiceIcons(CharacterPreset c)
    {
        var icons = new Dictionary<(int, int), int>();
        void Menu(int code, IEnumerable<uint> ids)
        {
            int index = 0;
            foreach (var raw in ids)
            {
                int value = index++,
                    icon = 0;
                if (raw == 0)
                    continue;
                if (raw >= 100000)
                {
                    icon = (int)raw;
                    value++;
                }
                else if (tables.CharaMakeCustomize.TryGetRow((int)raw, out var entry))
                {
                    icon = entry.Icon?.Id ?? 0;
                    // Face part feature IDs are global. Presets store a menu index.
                    if (code is 6 or 22 or 24)
                        value = entry.FeatureID;
                }
                if (icon > 0)
                    icons[(code, value)] = icon;
            }
        }
        try
        {
            var row = tables.CharaMakeType.FirstOrDefault(r =>
                r.TribeId == c.Tribe && r.Gender == c.Gender
            );
            if (row != null)
            {
                foreach (var m in row.CharaMakeStruct)
                    if (m.Customize is 5 or 6 or 14 or 15 or 16 or 17 or 18 or 19 or 22 or 24)
                        Menu(
                            (int)m.Customize,
                            m.SubMenuParam.Take(m.SubMenuNum).Select(n => (uint)n)
                        );
                int face = c.Face % 100 - 1;
                if (face is >= 0 and < 8)
                {
                    var options = row.FacialFeatureOption[face];
                    int[] values =
                    [
                        options.Option1?.Id ?? 0,
                        options.Option2?.Id ?? 0,
                        options.Option3?.Id ?? 0,
                        options.Option4?.Id ?? 0,
                        options.Option5?.Id ?? 0,
                        options.Option6?.Id ?? 0,
                        options.Option7?.Id ?? 0,
                    ];
                    for (int i = 0; i < values.Length; i++)
                        if (values[i] > 0)
                            icons[(12, i)] = values[i];
                }
            }
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException)) { }
        try
        {
            var row = tables.HairMakeType.FirstOrDefault(r =>
                r.TribeId == c.Tribe && r.Gender == c.Gender
            );
            if (row != null)
                foreach (var m in row.CharaMakeStruct)
                    if (m.Customize is 6 or 24)
                        Menu(
                            (int)m.Customize,
                            m.SubMenuParam.Take(m.SubMenuNum).Select(n => (uint)n)
                        );
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException)) { }
        return icons;
    }

    public Dictionary<int, int> Options(CharacterPreset c)
    {
        var result = new Dictionary<int, int>();
        if (gameData.CanReadSheet<Xiv.CharaMakeType>())
        {
            var row = tables.CharaMakeType.FirstOrDefault(r =>
                r.TribeId == c.Tribe && r.Gender == c.Gender
            );
            if (row != null && row.Source.Sheet.HasPath(nameof(Xiv.CharaMakeType.CharaMakeStruct)))
                foreach (var m in row.CharaMakeStruct)
                    if (m.Customize > 0 && m.SubMenuNum > 0)
                        result[(int)m.Customize] = m.SubMenuNum;
        }
        if (result.Count == 0)
        {
            // Partial clients can omit the menu array.
            result = new()
            {
                [3] = 100,
                [14] = 5,
                [15] = 2,
                [16] = 6,
                [17] = 6,
                [18] = 4,
                [19] = 4,
                [24] = 27,
            };
            if (c.Gender == 1)
                result[23] = 100;
            if (c.Race is 1 or 4 or 5 or 6 or 7 or 8)
                result[21] = 100;
        }
        return result;
    }

    public int[] Paints() =>
        Enumerable.Range(1, 127).Where(i => packs.FileExists(PaintPath(i))).Prepend(0).ToArray();

    static string PaintPath(int id) => $"chara/common/texture/decal_face/_decal_{id}.tex";

    CharacterLook Look(CharacterPreset c, CancellationToken ct, List<string> warnings)
    {
        var values = new Dictionary<string, int>(c.Parameters);
        int Value(string key, int fallback = 0) => values.GetValueOrDefault(key, fallback);
        SkinTone Color(string key, int fallback)
        {
            var palette = Palette(c, key, false);
            int id = Value(key, fallback) & 255;
            return id < palette.Length ? palette[id] : new(id, 150, 120, 100);
        }
        var scale = colors.Value?.Scale(c.Tribe);
        float Range(System.Numerics.Vector2? limits, string key, float min, float max)
        {
            if (limits is { } range && range.X is > 0 and < 3 && range.Y >= range.X && range.Y < 3)
            {
                min = range.X;
                max = range.Y;
            }
            return float.Lerp(min, max, Math.Clamp(Value(key, 50), 0, 100) / 100f);
        }
        int paint = Value("FacePaint") & 127;
        Pixels? decal = null;
        if (paint > 0)
        {
            try
            {
                if (packs.TryGetFile(PaintPath(paint), out var file) && file is ImageFile image)
                    decal = TextureDecoder.Decode(image, 512, ct);
            }
            catch (Exception e)
                when (e
                        is IOException
                            or InvalidDataException
                            or ArgumentException
                            or NotSupportedException
                ) { }
            if (decal == null)
                warnings.Add($"Face paint {paint} unavailable");
        }
        return new(
            values,
            Color("HairColor", 5),
            Color("HairHighlightColor", 1),
            Color("EyeColor", 37),
            Color("EyeHeterochromia", Value("EyeColor", 37)),
            Color("FacialFeatureColor", 5),
            Color("LipColor", 20),
            Color("FacePaintColor", 5),
            decal,
            Range(c.Gender == 0 ? scale?.MaleHeight : scale?.FemaleHeight, "Height", .96f, 1.04f),
            Range(c.Gender == 0 ? scale?.MaleTail : scale?.FemaleTail, "BustOrTone1", .8f, 1.2f),
            c.Gender == 1 ? Math.Clamp(Value("ExtraFeature2OrBust", 50), 0, 100) / 100f : .5f,
            c.Race is 1 or 5 ? Math.Clamp(Value("BustOrTone1", 50), 0, 100) / 100f : .5f
        );
    }
}

internal sealed record CharacterLook(
    Dictionary<string, int> Values,
    SkinTone Hair,
    SkinTone Highlight,
    SkinTone Left,
    SkinTone Right,
    SkinTone Tattoo,
    SkinTone Lip,
    SkinTone Paint,
    Pixels? Decal,
    float Height,
    float Tail,
    float Bust,
    float Tone
)
{
    #region Properties

    internal Inspection.Gimmick Hinge { get; init; }
    internal FaceRig? Helmet { get; init; }
    internal FaceRig? Rig { get; init; }

    #endregion

    public int Get(string field) => Values.GetValueOrDefault(field);

    public bool Enabled(string field) => (Get(field) & 128) != 0;

    internal HashSet<string> Covered { get; init; } = [];

    public bool Visible(string attribute) =>
        !Covered.Contains(attribute)
        && (
            !attribute.StartsWith("atr_fv_", StringComparison.Ordinal)
            || attribute.Length != 8
            || attribute[7] is < 'a' or > 'g'
            || (Get("FacialFeature") & (1 << (attribute[7] - 'a'))) != 0
        );

    // Facial options alter local bone influences. Relative offsets approximate the
    // menu shapes without substituting a different face or moving the neck seam.
    public Matrix4x4[]? Shape(G.Mesh mesh, Dictionary<string, Matrix4x4> anchors)
    {
        var def = mesh.Model.Definition;
        int table = mesh.Header.BoneListIndex;
        if ((uint)table >= def.BoneLists.Length)
            return null;
        var path = def.File.Path;
        bool face = path.Contains("/obj/face/"),
            ears = path.Contains("/obj/zear/"),
            tail = path.Contains("/obj/tail/");
        bool visor = Hinge.Enabled && path.EndsWith("_met.mdl");
        if (!visor && !face && !ears && !tail && (Bust == .5f || !path.EndsWith("_top.mdl")))
            return null;
        Matrix4x4 For(string name)
        {
            if (visor)
            {
                int degrees = name switch
                {
                    "j_ex_met_va" => Hinge.RotationA,
                    "j_ex_met_vb" => Hinge.RotationB,
                    "j_ex_met_vc" => Hinge.RotationC,
                    _ => 0,
                };
                if (
                    degrees != 0
                    && (Helmet?.Bones ?? anchors).TryGetValue(name, out var pivot)
                    && Matrix4x4.Invert(pivot, out var inverse)
                )
                    return inverse * Matrix4x4.CreateRotationZ(degrees * MathF.PI / 180) * pivot;
                return Matrix4x4.Identity;
            }
            if (tail && name.Contains("sippo") && anchors.TryGetValue("n_sippo_a", out var root))
                return Matrix4x4.CreateScale(Tail, root.Translation);
            if (ears && name.Contains("mimi"))
            {
                var pivot = anchors.GetValueOrDefault("j_kao").Translation;
                return Matrix4x4.CreateScale(
                    new Vector3(1, Tail, 1),
                    pivot + new Vector3(0, .14f, 0)
                );
            }
            if (name.Contains("mune") && anchors.TryGetValue(name, out var chest))
                return Matrix4x4.CreateScale(
                    new Vector3(
                        1 + (Bust - .5f) * .16f,
                        1 + (Bust - .5f) * .4f,
                        1 + (Bust - .5f) * .368f
                    ),
                    chest.Translation
                );
            if (!face || !name.StartsWith("j_f_"))
                return Matrix4x4.Identity;
            return Rig?.Transform(name, this) ?? Matrix4x4.Identity;
        }
        return def.BoneLists[table]
            .Bones.Select(i =>
                i < def.BoneNames.Length ? For(def.BoneNames[i]) : Matrix4x4.Identity
            )
            .ToArray();
    }
}
