#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Preview;

public sealed record ActionEffect(string Path,int Frame,EffectPlacement? Placement=null,int Frames=0);
public sealed record MonsterAction(int Id,string Name,string Timeline,string Motion,int Frame,ActionEffect[] Effects)
{
    public MotionTiming? Timing {get;init;}
    public override string ToString()=>$"{(Name.Length>0?Name:Motion)}  ·  #{Id}  ·  {Timeline}  ·  {Effects.Length} FX";
    // Several PAPs on the same model can export an identically named clip.
    public bool MatchesFile(PapFile.MonsterAnimation clip)
    {
        string path=$"chara/monster/m{clip.ModelId:D4}/animation/a0001/bt_common/{Timeline}.pap";
        int split=path.LastIndexOf('/');
        if(clip.Entry is IO.IndexFile file)
            return file.FileKey==IO.Hash.Compute(path[(split+1)..]) && file.DirectoryKey==IO.Hash.Compute(path[..split]);
        return clip.Entry.FileKey==IO.Hash.Compute(path);
    }

    // Generic clip names such as cbbm_sp01 are shared by thousands of unrelated enemies.
    public static ILookup<(ushort Model,string Clip),MonsterAction> ByModel(DefinitionGame game,Language language,CancellationToken token)
    {
        var result=new List<(ushort Model,MonsterAction Action)>();
        foreach(var group in Read(game,language,token))
        foreach(var action in group)
        {
            var parts=action.Timeline.Split('/');
            if(parts.Length<3 || parts[0]!="mon_sp" || !parts[1].StartsWith('m') ||
                !ushort.TryParse(parts[1].AsSpan(1),out var model))continue;
            result.Add((model,action));
        }
        return result.ToLookup(x=>(x.Model,x.Action.Motion.ToLowerInvariant()),x=>x.Action);
    }
    private static ILookup<string,MonsterAction> Read(DefinitionGame game,Language language,CancellationToken token)
    {
        var packs=game.GetExcel(language).PackCollection;
        DefinedSheet? Table(string name)=>game.CanReadSheet(name,language)?game.GetSheet(name,language):null;
        var action=Table("Action");
        var timelines=Table("ActionTimeline");
        var cast=Table("ActionCastTimeline");
        static string ReadField(DefinedValue? row,string field)
        {
            if(row==null || row.Sheet.Binding.Find(field) is not {} f)return "";
            try{return row[f.Name!].Raw?.ToString()?.Trim()??"";}
            catch(Exception e) when(e is System.IO.InvalidDataException or System.IO.IOException or KeyNotFoundException or ArgumentException){return "";}
        }
        static int IdOf(DefinedValue? row,string field)=>int.TryParse(ReadField(row,field),out var id)?id:0;
        var routes=new Dictionary<int,List<(int Id,string Name)>>();
        var matches=new List<MonsterAction>();
        if(action!=null && timelines!=null)
        {
            foreach(int id in action.Keys)
            {
                token.ThrowIfCancellationRequested();
                if(!action.TryGetRow(id,out var row))continue;
                var name=ReadField(row,"Name");
                void Link(int key)
                {
                    if(key<=0)return;
                    if(!routes.TryGetValue(key,out var refs))routes[key]=refs=[];
                    if(refs.Count==0||refs[^1].Id!=id)refs.Add((id,name));
                }
                var ids = Xiv.Action.TimelineIds(field => IdOf(row,field), start =>
                    cast!=null && cast.TryGetRow(start,out var intro) ? IdOf(intro,"Name") : 0);
                Link(ids.Action);
                Link(ids.Hit);
                Link(ids.Cast);
            }
            foreach(var (key,refs) in routes)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if(!timelines.TryGetRow(key,out var row))continue;
                    string path=ReadField(row,"Key").ToLowerInvariant();
                    if (AssetInspector.ReadActionTimeline(packs,path) is not {} timeline) continue;
                    var commands=timeline.Events;
                    var effects=commands.Where(c=>c.Type==TimelineReferenceKind.Effect && c.Value.EndsWith(".avfx",StringComparison.OrdinalIgnoreCase))
                        .Select(c=>new ActionEffect(c.Value.ToLowerInvariant(),c.Frame,c.Placement,c.Duration)).Distinct().Where(f=>packs.FileExists(f.Path)).OrderBy(f=>f.Frame).ToArray();
                    foreach(var motion in commands.Where(c=>c.Type==TimelineReferenceKind.Motion && c.Value.Length>0).Distinct())
                    foreach(var link in refs)
                        matches.Add(new(link.Id,link.Name,path,motion.Value,motion.Frame,effects){Timing=motion.Timing});
                }
                catch(Exception e) when(e is System.IO.IOException or System.IO.InvalidDataException or ArgumentException or NotSupportedException or OverflowException){continue;}
            }
        }
        return matches.OrderByDescending(x=>x.Name.Length>0).ThenByDescending(x=>x.Effects.Length>0).ThenBy(x=>x.Id)
            .ToLookup(x=>x.Motion,StringComparer.OrdinalIgnoreCase);
    }
}
