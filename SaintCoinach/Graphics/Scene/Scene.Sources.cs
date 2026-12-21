#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using SaintCoinach.Graphics.Lgb;
using SaintCoinach.Graphics.Sgb;
using G = SaintCoinach.Graphics;

namespace SaintCoinach.Graphics.Scene;

using SaintCoinach.Graphics.Preview;

public sealed partial class Scene
{
    public static Scene FromFurniture(SgbFile? root, CancellationToken ct)
    {
        var scene = new Scene();
        void Furniture(SgbFile? file, int depth, Matrix4x4 parent)
        {
            if (file == null || depth > 8 || scene.Limited)
                return;
            foreach (var group in file.Data.OfType<SgbGroup>().Where(g => g.Visible))
            foreach (var entry in group.Entries ?? [])
            {
                ct.ThrowIfCancellationRequested();
                if (entry is SgbModelEntry { Model: { } m })
                    scene.Add(m.Model, Transform(m.Translation, m.Rotation, m.Scale) * parent, ct);
                if (entry is SgbGimmickEntry { Gimmick: { } child } g)
                    Furniture(
                        child,
                        depth + 1,
                        Transform(g.Header.Translation, g.Header.Rotation, g.Header.Scale) * parent
                    );
            }
        }
        Furniture(root, 0, Matrix4x4.Identity);
        return scene;
    }

    public static Scene FromEquipment(Xiv.Item item, int? body, bool sub, CancellationToken ct)
    {
        if (item.EquipSlotCategory != null)
            foreach (var slot in item.EquipSlotCategory.PossibleSlots)
                if (item.OpenModel(slot, body, sub) is { } model)
                    return FromModel(model.File, ct, model.Variant);
        return new Scene();
    }

    public static Scene FromCharacter(
        IO.PackCollection packs,
        Xiv.ModelChara m,
        string? part,
        CancellationToken ct
    )
    {
        if (m.Type != 2)
        {
            if (m.OpenModel() is { } resolved)
                return FromModel(resolved.File, ct, resolved.Variant);
            if (m.Resource is { } resource && packs.GetFile(resource.ModelPath) is G.ModelFile file)
                return FromModel(file, ct);
            return new Scene();
        }
        var scene = new Scene();
        foreach (var piece in DemiParts(packs, m, part, ct))
            scene.Merge(FromModel((G.ModelFile)packs.GetFile(piece.Path), ct, piece.Material));
        return scene;
    }

    public static IEnumerable<CharacterPart> DemiParts(
        IO.PackCollection packs,
        Xiv.ModelChara m,
        string? part,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var folder = $"chara/demihuman/d{m.Model:D4}/obj/equipment/e{m.Base:D4}";
        var variants = packs.TryGetFile($"{folder}/e{m.Base:D4}.imc", out var imc)
            ? new G.ImcFile(imc)
            : null;
        foreach (var (slot, suffix) in new[] { "met", "top", "glv", "dwn", "sho" }.Index())
        {
            if (part != null && suffix != part)
                continue;
            string mdl =
                $"chara/demihuman/d{m.Model:D4}/obj/equipment/e{m.Base:D4}/model/d{m.Model:D4}e{m.Base:D4}_{suffix}.mdl";
            if (packs.TryGetFile(mdl, out var model) && model is G.ModelFile piece)
            {
                var variant = variants?.Entry(slot, m.Variant);
                yield return new(mdl, variant);
            }
        }
    }

    private static string? EventObjectPath(Xiv.SheetCatalog? tables, int id)
    {
        if (tables == null || !tables.Supports<Xiv.EObj>() || !tables.Supports<Xiv.ExportedSG>())
            return null;
        var group = tables.EObj.GetOrDefault(id)?.SgbPathId ?? 0;
        return group > 0 ? tables.ExportedSG.GetOrDefault(group)?.SgbPath.ToString() : null;
    }

    public static Scene FromTerritory(Xiv.TerritoryType t, CancellationToken ct)
    {
        return FromTerritory(new G.Territory(t), ct);
    }

    public sealed record WeatherChoice(Inspection.WeatherProfile Profile, string Name, int Chance);

    public WeatherChoice[] WeatherChoices(Ex.ExCollection gameData, int territoryId)
    {
        var catalog = gameData.Tables;
        var rates = new Dictionary<int, int>();
        try
        {
            if (
                territoryId > 0
                && catalog.TerritoryType.TryGetRow(territoryId, out var zone)
                && zone.EffectiveWeatherRate is { } rate
            )
                foreach (var slot in rate.Weathers)
                    if (slot.Rate > 0 && slot.Weather is { } weather)
                        rates[weather.RowId] = rates.GetValueOrDefault(weather.RowId) + slot.Rate;
        }
        catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException))
        {
            System.Diagnostics.Debug.WriteLine(e.Message);
        }
        return (WeatherData?.Weather ?? [])
            .Select(p =>
            {
                string? name = null;
                int id = (int)p.Id;
                try
                {
                    if (catalog.Weather.TryGetRow(id, out var weather))
                        name = weather.Name.ToString();
                }
                catch (Exception e)
                    when (e is not (OutOfMemoryException or OperationCanceledException))
                {
                    System.Diagnostics.Debug.WriteLine(e.Message);
                }
                return new WeatherChoice(
                    p,
                    string.IsNullOrWhiteSpace(name) ? $"Weather #{id}" : name,
                    rates.GetValueOrDefault(id)
                );
            })
            .ToArray();
    }

    #region Properties

    public Inspection.EnvironmentFile? SoundEnvironment { get; private set; }
    public Inspection.WaterSettings? Underwater { get; private set; }
    public Inspection.EnvironmentFile? WeatherData { get; private set; }

    #endregion
    #region Fields

    readonly Dictionary<string, List<MeshData>> layers = new();

    #endregion

    public int MeshCount(string layer) => layers.GetValueOrDefault(layer)?.Count ?? 0;

    public IEnumerable<string> Layers => layers.Keys.Concat(points.Select(p => p.Layer)).Distinct();

    public Scene SelectLayer(string name, CancellationToken ct)
    {
        var subset = new Scene
        {
            territory = true,
            FullGeometry = FullGeometry,
            WeatherData = WeatherData,
            SoundEnvironment = SoundEnvironment,
            Underwater = Underwater,
            Ambient = Ambient,
            worldPacks = worldPacks,
        };
        subset.doors.AddRange(doors);
        subset.points.AddRange(points.Where(p => p.Layer == name));
        if (!layers.ContainsKey(name))
            return SelectFestival(null, true, ct, name);
        foreach (var part in layers[name])
        {
            ct.ThrowIfCancellationRequested();
            subset.Parts.Add(part);
            subset.Triangles += part.Indices.Length / 3;
            foreach (var point in part.Positions)
            {
                subset.min = System.Numerics.Vector3.Min(subset.min, point);
                subset.max = System.Numerics.Vector3.Max(subset.max, point);
            }
        }
        // Keep the full bounds of isolated layers, including sparse tall landmarks.
        var included = new HashSet<MeshData>(subset.Parts, ReferenceEqualityComparer.Instance);
        subset.placements.AddRange(
            placements.Where(p =>
                p.Layer == name || p.Original.Length > 0 && included.Contains(p.Original[0])
            )
        );
        return subset;
    }

    public static Scene FromTerritory(
        G.Territory area,
        CancellationToken ct,
        bool fullGeometry = false,
        Action<Scene>? terrainReady = null,
        System.Numerics.Vector3? initialEye = null
    )
    {
        var scene = new Scene
        {
            territory = true,
            FullGeometry = fullGeometry,
            WeatherData = area.Environment,
            SoundEnvironment = area.SoundEnvironment,
            Underwater = area.Underwater,
            Ambient = area.Ambient,
            worldPacks = area.Packs,
        };
        // Pack-only callers may have no Excel data, for example an extracted benchmark.
        var plates = area.Terrain?.Parts ?? [];
        // Give the first shot a local terrain preview without blocking on distant
        // plates. All plates still participate in the final scene.
        const int previewPlates = 16;
        if (terrainReady != null && initialEye is { } origin && plates.Length > previewPlates)
            plates = plates
                .OrderBy(plate =>
                    MathF.Pow(plate.Translation.X - origin.X, 2)
                    + MathF.Pow(plate.Translation.Z - origin.Z, 2)
                )
                .ToArray();
        for (int index = 0; index < plates.Length; index++)
        {
            scene.Add(plates[index], ct, true);
            if (
                terrainReady != null
                && scene.Parts.Count > 0
                && (index + 1 == plates.Length || initialEye != null && index + 1 == previewPlates)
            )
            {
                scene.layers["Terrain"] = [.. scene.Parts];
                terrainReady(scene.SelectLayer("Terrain", ct));
            }
        }
        if (scene.Parts.Count > 0)
            scene.layers["Terrain"] = [.. scene.Parts];
        scene.LoadGrass(area);
        scene.LoadCollision(area);
        var bound = area
            .LgbFiles.SelectMany(layerFile => layerFile.Groups)
            .SelectMany(g => g.Entries)
            .OfType<LgbGimmickEntry>()
            .DistinctBy(g => g.Header.GimmickId)
            .ToDictionary(g => g.Header.GimmickId, g => g.AssetPath);

        var shared = new Dictionary<string, SgbFile?>(StringComparer.OrdinalIgnoreCase);
        void Place(
            SgbFile? file,
            Matrix4x4 parent,
            int depth,
            Inspection.InstancePath instancePath,
            SceneTransform? ancestor = null,
            Inspection.DoorState initial = Inspection.DoorState.Auto
        )
        {
            if (file == null || depth > 8)
                return;
            var controllers = file
                .Movement.Doors.Where(d =>
                    d.PanelA != 0
                    && float.IsFinite(d.DurationTicks)
                    && float.IsFinite(d.Travel)
                    && float.IsFinite(d.AngleRadians)
                )
                .Select(d => new SceneDoorMotion(d, parent, ancestor, initial))
                .ToArray();
            scene.doors.AddRange(controllers);
            SceneTransform? Motion(uint id, Matrix4x4 local)
            {
                var controller = controllers.FirstOrDefault(door => door.Controls(id));
                return
                    (controller != null || file.Movement.Has(id))
                    && Matrix4x4.Invert(local * parent, out _)
                    ? new(local, parent, ancestor, file.Movement, id, controller)
                    : ancestor;
            }
            foreach (var group in file.Data.OfType<SgbGroup>().Where(g => g.Visible))
            foreach (var item in group.Entries ?? [])
            {
                ct.ThrowIfCancellationRequested();
                if (item is SgbModelEntry { Model: { Model: not null } m } model)
                {
                    var local = Transform(m.Translation, m.Rotation, m.Scale);
                    scene.currentVisibility = area.Instances.SkyVisibility(
                        instancePath.Child(model.Header.GimmickId, depth)
                    );
                    scene.movement = Motion(model.Header.GimmickId, local);
                    try
                    {
                        scene.Add(m.Model, local * parent, ct, true);
                    }
                    finally
                    {
                        scene.movement = null;
                    }
                }
                else if (item is SgbGimmickEntry sub)
                {
                    var local = Transform(
                        sub.Header.Translation,
                        sub.Header.Rotation,
                        sub.Header.Scale
                    );
                    Place(
                        sub.Gimmick,
                        local * parent,
                        depth + 1,
                        instancePath.Child(sub.Header.GimmickId, depth),
                        Motion(sub.Header.GimmickId, local),
                        sub.Header.InitialDoorState
                    );
                }
                else if (item is SgbVfxEntry fx)
                {
                    var local = Transform(
                        fx.Instance.Position,
                        fx.Instance.Rotation,
                        fx.Instance.Scale
                    );
                    scene.points.Add(
                        EffectPointAt(
                            scene.currentLayer,
                            fx.Instance.Id,
                            fx.Name,
                            local * parent,
                            fx.AssetPath,
                            fx.Emission,
                            Motion(fx.Instance.Id, local)
                        )
                    );
                }
                else if (item is SgbLightEntry light)
                    scene.points.Add(
                        LightPoint(
                            scene.currentLayer,
                            light.Instance.Id,
                            light.Name,
                            System.Numerics.Vector3.Transform(light.Instance.Position, parent),
                            light.Emission,
                            area.Instances.LightBounds(
                                instancePath.Child(light.Instance.Id, depth)
                            ),
                            Motion(
                                light.Instance.Id,
                                Transform(
                                    light.Instance.Position,
                                    light.Instance.Rotation,
                                    light.Instance.Scale
                                )
                            )
                        )
                    );
            }
        }
        // Interleave layers so large decoration groups cannot starve later landmarks.
        var behaviours = new Dictionary<string, Inspection.ObjectBehaviour?>(
            StringComparer.OrdinalIgnoreCase
        );
        Inspection.ObjectBehaviour? ResolveBehaviour(ILgbEntry? entry, LgbGroup group)
        {
            if (group.Behaviours.Length == 0 || entry == null)
                return null;
            uint id = entry switch
            {
                LgbLightEntry light => light.Instance.Id,
                LgbVfxEntry effect => effect.Instance.Id,
                LgbGimmickEntry sharedGroup => sharedGroup.Header.GimmickId,
                LgbModelEntry model => model.Header.InstanceId,
                LgbEventObjectEntry obj => obj.Header.InstanceId,
                _ => 0,
            };
            if (id == 0)
                return null;
            var kind = (Inspection.LayerKind)entry.Type;
            var path = group
                .Behaviours.FirstOrDefault(binding =>
                    binding.InstanceId == id && binding.Kind == kind
                )
                .Path;
            if (string.IsNullOrWhiteSpace(path))
                return null;
            if (behaviours.TryGetValue(path, out var cached))
                return cached;
            try
            {
                if (area.Packs.TryGetFile(path, out var source))
                    return behaviours[path] = new(
                        path,
                        Inspection.EnvironmentFile.Read(source.GetData())
                    );
                scene.missing.Add(path);
            }
            catch (Exception error)
                when (error is IOException or InvalidDataException or OverflowException)
            {
                scene.missing.Add(path + " " + error.Message);
            }
            return behaviours[path] = null;
        }
        var entries = area
            .LgbFiles.SelectMany(layerFile => layerFile.Groups)
            .SelectMany(group => group.Entries.Select((entry, index) => (entry, index, group)))
            .OrderBy(x => x.index);
        foreach (var (entry, _, group) in entries)
        {
            ct.ThrowIfCancellationRequested();
            string key =
                Path.GetFileNameWithoutExtension(group.Parent.File.Path) + " / " + group.Name;
            var festival = new Festival(group.Header.FestivalId, group.Header.FestivalPhaseId);
            if (festival.Id != 0)
                key += " / " + festival;
            if (group.Header.Visible == 0)
            {
                key += " (hidden)";
                scene.hiddenLayers.Add(key);
            }
            scene.festivals[key] = festival;
            scene.currentLayer = key;
            scene.currentBehaviour = ResolveBehaviour(entry, group);
            int pointStart = scene.points.Count;
            scene.currentVisibility = 1;
            int start = scene.Parts.Count;
            try
            {
                if (entry is LgbVfxEntry fx)
                    scene.points.Add(
                        EffectPointAt(
                            key,
                            fx.Instance.Id,
                            fx.Name,
                            Transform(
                                fx.Instance.Position,
                                fx.Instance.Rotation,
                                fx.Instance.Scale
                            ),
                            fx.AssetPath,
                            fx.Emission,
                            null
                        )
                    );
                else if (entry is LgbLightEntry light)
                    scene.points.Add(
                        LightPoint(
                            key,
                            light.Instance.Id,
                            light.Name,
                            light.Instance.Position,
                            light.Emission,
                            area.Instances.LightBounds(new(light.Instance.Id))
                        )
                    );
                else if (entry is LgbENpcEntry npc)
                    scene.points.Add(
                        new(
                            key,
                            "NPC",
                            npc.Header.ENpcId,
                            npc.Name,
                            ToNumerics(npc.Header.Translation)
                        )
                        {
                            World = Transform(
                                npc.Header.Translation,
                                npc.Header.Rotation,
                                npc.Header.Scale
                            ),
                        }
                    );
                else if (entry is LgbPointEntry { Instance: var info } point)
                {
                    if (float.IsFinite(info.Position.LengthSquared()))
                        scene.points.Add(
                            new(key, point.Type.ToString(), info.Id, info.Name, info.Position)
                            {
                                Sound = info.Data as Inspection.LayerData.Sound,
                            }
                        );
                }
                else if (entry is LgbFateRangeEntry range)
                    scene.points.Add(
                        new(
                            key,
                            range.Type.ToString(),
                            range.Header.InstanceId,
                            range.Name ?? "",
                            ToNumerics(range.Header.Translation)
                        )
                    );
                else if (entry is LgbEventObjectEntry obj)
                {
                    var header = obj.Header;
                    bool crystal = header.Type == LgbEntryType.Aetheryte;
                    string? path =
                        header.GimmickId != 0 ? bound.GetValueOrDefault(header.GimmickId) : null;
                    bool placed = !string.IsNullOrEmpty(path);
                    // Bound instances are already present in the layer. Only resolve standalone objects.
                    if (!placed && !crystal && header.EventObjectId != 0)
                        path = EventObjectPath(area.Tables, (int)header.EventObjectId);
                    scene.points.Add(
                        new(
                            key,
                            crystal ? "Aetheryte" : "Object",
                            header.EventObjectId,
                            obj.Name,
                            ToNumerics(header.Translation),
                            path
                        )
                    );
                    if (
                        !placed
                        && path?.EndsWith(".sgb", StringComparison.OrdinalIgnoreCase) == true
                    )
                    {
                        if (!shared.TryGetValue(path, out var file))
                            shared[path] = file = area.Packs.TryGetFile(path, out var source)
                                ? new SgbFile(source)
                                : null;
                        Place(
                            file,
                            Transform(header.Translation, header.Rotation, header.Scale),
                            0,
                            new(header.InstanceId)
                        );
                    }
                }
                else if (entry is LgbModelEntry model)
                {
                    scene.currentVisibility = area.Instances.SkyVisibility(
                        new(model.Header.InstanceId)
                    );
                    scene.Add(model.Model, ct, true);
                }
                else if (
                    entry is LgbGimmickEntry instance
                    && !string.IsNullOrWhiteSpace(instance.AssetPath)
                )
                {
                    var path = instance.AssetPath;
                    if (!shared.TryGetValue(path, out var file))
                        shared[path] = file = area.Packs.TryGetFile(path, out var source)
                            ? new SgbFile(source)
                            : null;
                    if (file == null)
                        scene.missing.Add(path);
                    var header = instance.Header;
                    Place(
                        file,
                        Transform(header.Translation, header.Rotation, header.Scale),
                        0,
                        new(header.GimmickId),
                        initial: header.InitialDoorState
                    );
                }
            }
            catch (Exception ex)
                when (ex is not (OutOfMemoryException or OperationCanceledException))
            {
                scene.missing.Add(
                    (entry is LgbGimmickEntry sg ? sg.AssetPath : "Level model") + " " + ex.Message
                );
            }
            if (scene.currentBehaviour != null)
                for (int index = pointStart; index < scene.points.Count; index++)
                    scene.points[index] = scene.points[index] with
                    {
                        Behaviour = scene.currentBehaviour,
                    };
            if (scene.Parts.Count > start)
            {
                if (!scene.layers.TryGetValue(key, out var layer))
                    scene.layers[key] = layer = [];
                for (int i = start; i < scene.Parts.Count; i++)
                    layer.Add(scene.Parts[i]);
            }
        }
        scene.currentBehaviour = null;
        scene.currentVisibility = 1;
        scene.FrameTerrain();
        return scene;
    }

    // LGB and nested SGB instances use XYZ Euler angles, including (pi,y,pi)
    // representations for turns past 90 degrees. Numerics multiplies row vectors.
    static Matrix4x4 Transform(G.Vector3 p, G.Vector3 r, G.Vector3 s) =>
        Transform(ToNumerics(p), ToNumerics(r), ToNumerics(s));

    static Matrix4x4 Transform(
        System.Numerics.Vector3 p,
        System.Numerics.Vector3 r,
        System.Numerics.Vector3 s
    ) =>
        Matrix4x4.CreateScale(s.X, s.Y, s.Z)
        * Matrix4x4.CreateRotationX(r.X)
        * Matrix4x4.CreateRotationY(r.Y)
        * Matrix4x4.CreateRotationZ(r.Z)
        * Matrix4x4.CreateTranslation(p.X, p.Y, p.Z);
}
