#nullable enable
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using SaintCoinach.Graphics.Sgb;
using SaintCoinach.Graphics.Lgb;
using G = SaintCoinach.Graphics;

namespace SaintCoinach.Graphics.Preview;

public sealed partial class Scene
{
    public static Scene FromFurniture(SgbFile? root, CancellationToken ct)
    {
        var scene = new Scene();
        void Furniture(SgbFile? file, int depth, Matrix4x4 parent)
        {
            if (file == null || depth > 8 || scene.Limited) return;
            foreach (var group in file.Data.OfType<SgbGroup>())
                foreach (var entry in group.Entries ?? [])
                {
                    ct.ThrowIfCancellationRequested();
                    if (entry is SgbModelEntry { Model: { } m })
                        scene.Add(m.Model, Transform(m.Translation, m.Rotation, m.Scale) * parent, ct);
                    if (entry is SgbGimmickEntry { Gimmick: { } child } g)
                        Furniture(child, depth + 1, Transform(g.Header.Translation, g.Header.Rotation, g.Header.Scale) * parent);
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

    public static Scene FromCharacter(IO.PackCollection packs, Xiv.ModelChara m, string? part, CancellationToken ct)
    {
        if (m.Type != 2)
        {
            if (m.OpenModel() is { } resolved) return FromModel(resolved.File, ct, resolved.Variant);
            if (m.Resource is { } resource && packs.GetFile(resource.ModelPath) is G.ModelFile file)
                return FromModel(file, ct);
            return new Scene();
        }
        var scene = new Scene();
        var folder=$"chara/demihuman/d{m.Model:D4}/obj/equipment/e{m.Base:D4}";
        var variants=packs.TryGetFile($"{folder}/e{m.Base:D4}.imc",out var imc)?new G.ImcFile(imc):null;
        foreach (var (slot,suffix) in new[] { "met", "top", "glv", "dwn", "sho" }.Index())
        {
            if (part != null && suffix != part) continue;
            string mdl = $"chara/demihuman/d{m.Model:D4}/obj/equipment/e{m.Base:D4}/model/d{m.Model:D4}e{m.Base:D4}_{suffix}.mdl";
            if(packs.TryGetFile(mdl,out var model)&&model is G.ModelFile piece)
            {
                var set=variants?.Parts.FirstOrDefault(x=>x.Bit==slot);
                var variant=set!=null&&m.Variant<set.Variants.Count?set.Variants[m.Variant]:(G.ImcVariant?)null;
                scene.Merge(Scene.FromModel(piece,ct,variant));
            }
        }
        return scene;
    }

    public static Scene FromTerritory(Xiv.TerritoryType t, CancellationToken ct)
    {
        return FromTerritory(new G.Territory(t),ct);
    }

    readonly Dictionary<string,List<MeshData>> layers=new();
    public IEnumerable<string> Layers=>layers.Keys;
    public Scene SelectLayer(string name,CancellationToken ct)
    {
        var subset=new Scene{territory=true};
        foreach(var part in layers[name])
        {
            ct.ThrowIfCancellationRequested();
            subset.Parts.Add(part);
            subset.Triangles+=part.Indices.Length/3;
            foreach(var point in part.Positions)
            {
                subset.min=System.Numerics.Vector3.Min(subset.min,point);
                subset.max=System.Numerics.Vector3.Max(subset.max,point);
            }
        }
        // Keep the full bounds of isolated layers, including sparse tall landmarks.
        return subset;
    }

    public static Scene FromTerritory(G.Territory area, CancellationToken ct)
    {
        var scene = new Scene { territory=true };
        foreach (var m in area.Terrain?.Parts ?? [])
        {
            scene.Add(m, ct, true); if (scene.Limited) break;
        }
        if(scene.Parts.Count>0)scene.layers["Terrain"]=[..scene.Parts];
        var shared=new Dictionary<string,SgbFile?>(StringComparer.OrdinalIgnoreCase);
        void Place(SgbFile? file, Matrix4x4 parent,int depth)
        {
            if(file==null||depth>8||scene.Limited)return;
            foreach(var group in file.Data.OfType<SgbGroup>())
            foreach(var item in group.Entries??[])
            {
                ct.ThrowIfCancellationRequested();
                if(item is SgbModelEntry {Model:{Model:not null} m})
                    scene.Add(m.Model,Transform(m.Translation,m.Rotation,m.Scale)*parent,ct,true);
                else if(item is SgbGimmickEntry sub)
                    Place(sub.Gimmick,Transform(sub.Header.Translation,sub.Header.Rotation,sub.Header.Scale)*parent,depth+1);
            }
        }
        // Interleave layers so large decoration groups cannot starve later landmarks.
        var entries=area.LgbFiles.SelectMany(l=>l.Groups)
            .SelectMany(group=>group.Entries.Select((entry,index)=>(entry,index,group))).OrderBy(x=>x.index);
        foreach(var (entry,_,group) in entries)
        {
            if(scene.Limited)break;
            ct.ThrowIfCancellationRequested();
            int start=scene.Parts.Count;
            try
            {
                if(entry is LgbModelEntry model)scene.Add(model.Model,ct,true);
                else if(entry is LgbGimmickEntry instance&&!string.IsNullOrWhiteSpace(instance.AssetPath))
                {
                    var path=instance.AssetPath;
                    if(!shared.TryGetValue(path,out var file))
                        shared[path]=file=area.Packs.TryGetFile(path,out var source)?new SgbFile(source):null;
                    if(file==null)scene.missing.Add(path);
                    var h=instance.Header;
                    Place(file,Transform(h.Translation,h.Rotation,h.Scale),0);
                }
            }
            catch(Exception ex) when(ex is not (OutOfMemoryException or OperationCanceledException))
            {
                scene.missing.Add((entry is LgbGimmickEntry sg?sg.AssetPath:"Level model")+" "+ex.Message);
            }
            if(scene.Parts.Count>start)
            {
                var key=Path.GetFileNameWithoutExtension(group.Parent.File.Path)+" / "+group.Name;
                if(!scene.layers.TryGetValue(key,out var layer))scene.layers[key]=layer=[];
                for(int i=start;i<scene.Parts.Count;i++)layer.Add(scene.Parts[i]);
            }
        }
        scene.FrameTerrain();
        return scene;
    }

    static Matrix4x4 Transform(G.Vector3 p, G.Vector3 r, G.Vector3 s) => Matrix4x4.CreateScale(s.X, s.Y, s.Z) *
        Matrix4x4.CreateFromYawPitchRoll(r.Y, r.X, r.Z) * Matrix4x4.CreateTranslation(p.X, p.Y, p.Z);
}
