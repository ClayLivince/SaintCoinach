#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;
using SaintCoinach.Inspection;
using SC = SaintCoinach.IO;
using Rows = SaintCoinach.Definitions.DefinedSheet.FieldsByName;

namespace SaintCoinach.Graphics.Preview;

public sealed record TimelineSource(string Kind,string Value,bool Suggested=false);
public sealed record TimelineClip(string Path,string? Clip=null,string Label="",string Timeline="",int Frame=0,EffectPlacement? Placement=null,int Frames=0)
{
    public TimelineClip[]? Sequence {get;init;}
    public VisibilityCue[] Visibility {get;init;}=[];
    public int CastFrames {get;init;}
    public MotionTiming? Timing {get;init;}
    public bool Self {get;init;}
    public bool Friendly {get;init;}
    public bool Inferred {get;init;}
    public string Stage {get;init;} = "";
    public bool IsMotion => Path.EndsWith(".pap",StringComparison.OrdinalIgnoreCase);
    public bool IsEffect => Path.EndsWith(".avfx",StringComparison.OrdinalIgnoreCase);
    public TimelineClip[] Overlays(TimelineClip[] items)
    {
        if (Sequence != null) return Sequence.Where(c=>c.IsEffect).DistinctBy(c=>(c.Path,c.Frame,c.Placement,c.Frames)).ToArray();
        if (!IsMotion) return [];
        bool useCast = Stage=="Cast" || Stage=="Action" && !items.Any(c=>c.Stage=="Cast" && c.IsMotion);
        return items.Where(c=>c.IsEffect && (Timeline!="" && c.Timeline==Timeline || useCast && c.Timeline=="" && c.Stage=="Cast"))
            .DistinctBy(c=>(c.Path,c.Frame,c.Placement,c.Frames)).ToArray();
    }
    public override string ToString()=>Sequence!=null?$"Full timeline   ·   {Sequence.Count(x=>x.Path.EndsWith(".pap"))} motions"+(Sequence.Any(x=>x.Inferred)?" (inferred)":""):string.Join("   ",new[]{Label,Clip,Path}.Where(x=>!string.IsNullOrEmpty(x)));
}

public sealed class ActionTimelineResolver(DefinitionGame game, Language language,
    Func<string,CancellationToken,IEnumerable<string>>? paths = null, Action<string>? log = null)
{
    SC.PackCollection Packs => game.GetExcel(language).PackCollection;
    readonly Dictionary<string,Rows> sheets=[];
    readonly Dictionary<string,string[]> files=[];
    readonly Dictionary<string,ILookup<string,TimelineClip>> actors=[];
    Rows Table(string name)
    {
        if(!sheets.TryGetValue(name,out var rows))sheets[name]=rows=new(game,language,name,log);
        return rows;
    }
    readonly HashSet<string> unavailable=[];
    Rows? Optional(string name)
    {
        if(unavailable.Contains(name))return null;
        try { if(game.GetExcel(language).SheetExists(name))return Table(name); }
        catch(Exception e) when(e is not (OperationCanceledException or OutOfMemoryException))
        {
            log?.Invoke($"{name}: {e.Message}");
        }
        unavailable.Add(name);
        return null;
    }
    string[] Paths(string pack,CancellationToken ct)
    {
        if(files.TryGetValue(pack,out var result))return result;
        return files[pack]=(paths?.Invoke(pack,ct) ?? []).Where(p=>p.EndsWith(".pap")||p.EndsWith(".avfx"))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public IEnumerable<(int Id, TimelineSource Source)> Browse(string name,CancellationToken ct)
    {
        if(name is ".pap" or ".avfx")
        {
            string ext=name;
            foreach(var pack in ext==".pap"?new[]{"040000"}:new[]{"080000","040000","010000"})
            foreach(string path in Paths(pack,ct))
            {
                ct.ThrowIfCancellationRequested();
                if(path.EndsWith(ext))yield return (0,new TimelineSource("file",path));
            }
            yield break;
        }
        var rows=Table(name);
        string column=name switch
        {
            "ActionTimeline"=>"Key","MotionTimeline"=>"Filename","VFX"=>"Location","Omen"=>"Path",
            "Channeling" or "WeaponTimeline"=>"File","StatusLoopVFX"=>"VFX[0]",_=>"Name"
        };
        if(name=="Action")rows.RequireAny("Name","AnimationEnd","AnimationStart","ActionTimelineHit","VFX","Omen","OmenAlt");
        else if(name=="Omen")rows.RequireAny("Path","PathAlly");
        else if(name=="Emote")rows.RequireAny(["Name",..Enumerable.Range(0,7).Select(i=>$"ActionTimeline[{i}]")]);
        else rows.RequireAny(column);
        foreach(int id in rows.Keys.Order())
        {
            ct.ThrowIfCancellationRequested();
            var value=rows.Read(id,column);
            if(name=="Omen"&&value=="")value=rows.Read(id,"PathAlly");
            if(value=="" && name=="Action" && new[]{"AnimationEnd","AnimationStart","ActionTimelineHit","VFX","Omen","OmenAlt"}.Any(f=>rows.Id(id,f)>0))
            {
                int timeline=rows.Id(id,"AnimationEnd");
                if(timeline>0)value=Optional("ActionTimeline")?.Read(timeline,"Key")??"";
                if(value=="")value="Unnamed action";
            }
            if(value=="" && name=="Emote" && Enumerable.Range(0,7).Any(i=>rows.Id(id,$"ActionTimeline[{i}]")>0))
                value="Unnamed emote";
            if(value==""&&name!="StatusLoopVFX")continue;
            yield return (id,new TimelineSource(name,value,rows.Suggested));
        }
    }
    ILookup<string,TimelineClip> Index(string root,CancellationToken ct)
    {
        if(actors.TryGetValue(root,out var index))return index;
        var clips=PapFile.FindClips(Packs,Paths("040000",ct),root,ct)
            .Select(x=>new TimelineClip(x.Path,x.Clip.Name));
        if(actors.Count>=4)actors.Clear();
        return actors[root]=clips.ToLookup(x=>x.Clip!,StringComparer.OrdinalIgnoreCase);
    }
    public TimelineClip[] ResolveAction(int id,string? model=null,CancellationToken ct=default) =>
        Resolve(new("Action",""),id,model,ct);

    public TimelineClip[] Resolve(TimelineSource source,int id,string? model,CancellationToken ct)
    {
        string root="chara/human/c0101/animation/a0001/";
        if(model!=null)
        {
            var segments=model.Split('/');
            if(segments.Length>=3&&segments[0]=="chara"&&segments[1] is "monster" or "demihuman" or "human" or "weapon")
                root=string.Join("/",segments.Take(3))+"/animation/a0001/";
        }
        if(source.Kind=="WeaponTimeline"&&!root.StartsWith("chara/weapon/"))root="chara/weapon/";
        var result=new List<TimelineClip>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string path,string label,string? clip=null,string timeline="",int frame=0,EffectPlacement? placement=null,int frames=0,MotionTiming? timing=null)
        {
            if(seen.Add($"{label}#{path}#{clip}#{timeline}#{frame}#{placement}#{frames}")&&Packs.FileExists(path))result.Add(new(path,clip,timeline==""?label:$"{label} · {frame}f",timeline,frame,placement,frames){Timing=timing,Stage=label});
        }
        void Motion(string name,string label,string key="",int frame=0,int frames=0,MotionTiming? timing=null)
        {
            if(name=="")return;
            if(name.EndsWith(".pap",StringComparison.OrdinalIgnoreCase))
            {
                var path=name.ToLowerInvariant();
                Add(path.StartsWith("chara/")?path:root+"bt_common/"+path,label,null,key,frame,frames:frames,timing:timing);
                return;
            }
            string weapon=key.Split('/').FirstOrDefault(x=>x.StartsWith("bt_"))??"bt_common";
            string actor=key.StartsWith("weapon/")&&!root.StartsWith("chara/weapon/")?"chara/weapon/":root;
            var candidates=Index(actor,ct)[name];
            // A TMB key often identifies the PAP even without a community path database.
            if(key.Length!=0 && !candidates.Any())
                candidates=PapFile.FindClips(Packs,[actor+weapon+"/"+key+".pap",actor+"bt_common/"+key+".pap"],actor,ct)
                    .Where(x=>string.Equals(x.Clip.Name,name,StringComparison.OrdinalIgnoreCase))
                    .Select(x=>new TimelineClip(x.Path,x.Clip.Name));
            foreach(var c in candidates.OrderByDescending(c=>c.Path.StartsWith(root+weapon+"/")&&c.Path.EndsWith("/"+key+".pap"))
                .ThenByDescending(c=>key!=""&&c.Path.EndsWith("/"+key+".pap")))
                Add(c.Path,label,name,key,frame,frames:frames,timing:timing);
        }
        void Fx(string name,string folder,string label)
        {
            if(name=="")return;
            string p=name.ToLowerInvariant();
            if(!p.StartsWith("vfx/"))p=$"vfx/{folder}/eff/"+p;
            Add(p.EndsWith(".avfx")?p:p+".avfx",label);
        }
        void Vfx(int id,string label)
        {
            if(id>0)Fx(Optional("VFX")?.Read(id,"Location")??"","common",label);
        }
        void Omen(int id)
        {
            if(id<=0)return;
            Fx(Optional("Omen")?.Read(id,"Path")??"","omen","Omen");
            Fx(Optional("Omen")?.Read(id,"PathAlly")??"","omen","Ally");
        }
        VisibilityCue[] visibility=[];
        var scanned=new HashSet<(string Key,string Stage)>();
        void Timeline(string key,string label)
        {
            key=key.ToLowerInvariant();
            if(key==""||!scanned.Add((key,label)))return;
            int before=result.Count;
            if(AssetInspector.ReadActionTimeline(Packs,key) is {} timeline)
            {
                if(label=="Action")visibility=timeline.Visibility;
                foreach(var evt in timeline.Events)
                {
                    var (type,value,time,duration,placement)=evt;
                    ct.ThrowIfCancellationRequested();
                    if(type==TimelineReferenceKind.Motion)Motion(value,label,key,time,duration,evt.Timing);
                    if(type==TimelineReferenceKind.Effect&&value.EndsWith(".avfx",StringComparison.OrdinalIgnoreCase))Add(value.ToLowerInvariant(),label,null,key,time,placement,duration);
                }
            }
            if(!result.Skip(before).Any(c=>c.IsMotion))Add(root+"bt_common/"+key+".pap",label,null,key);
        }
        void ActionTimeline(int id,string label)
        {
            if(id>0)Timeline(Optional("ActionTimeline")?.Read(id,"Key")??"",label);
        }
        int Field(string field)=>Table(source.Kind).Id(id,field);
        switch(source.Kind)
        {
            case "file":
                if(source.Value.StartsWith("chara/action/")&&source.Value.EndsWith(".tmb"))
                    Timeline(source.Value[13..^4],"Timeline");
                else Add(source.Value,"");
                break;
            case "Action":
                var ids=Xiv.Action.TimelineIds(Field,cast=>Optional("ActionCastTimeline")?.Id(cast,"Name")??0);
                ActionTimeline(ids.Action,"Action");
                int castId=ids.CastId;
                if(castId>0)
                {
                    ActionTimeline(ids.Cast,"Cast");
                    Vfx(Optional("ActionCastTimeline")?.Id(castId,"VFX")??0,"Cast");
                }
                int effect=Field("VFX");
                if(effect>0)Vfx(Optional("ActionCastVFX")?.Id(effect,"VFX")??0,"Cast");
                ActionTimeline(ids.Hit,"Hit");
                Omen(Field("Omen"));Omen(Field("OmenAlt"));break;
            case "Emote":
                for(int i=0;i<7;i++)ActionTimeline(Field($"ActionTimeline[{i}]"),$"Emote {i+1}");
                break;
            case "ActionTimeline":case "WeaponTimeline":Timeline(source.Value,source.Kind);break;
            case "MotionTimeline":Motion(source.Value,"Motion");break;
            case "VFX":Vfx(id,"VFX");break;
            case "Channeling":Fx(source.Value,"channeling","Channeling");break;
            case "Omen":Omen(id);break;
            case "StatusLoopVFX":
                for(int i=0;i<4;i++)Vfx(Field($"VFX[{i}]"),$"Loop {i+1}");
                break;
        }
        if(source.Kind=="Action"&&Table("Action").Read(id,"CanTargetHostile")!="True")
        {
            bool self=Table("Action").Read(id,"Range")=="0";
            bool friendly=Table("Action").Read(id,"CanTargetHostile")=="False";
            result=result.Select(c=>c with{Self=self,Friendly=friendly}).ToList();
        }
        var options=result.OrderByDescending(c=>c.IsMotion).ToArray();
        if(source.Kind is not ("Action" or "ActionTimeline" or "file"))return options;
        // Multiple PAPs at the same frame are usually weapon variants. Never append
        // those as extra steps or drive the caster with a target hit reaction.
        var phases=options.Where(c=>c.IsMotion&&c.Stage!="Hit")
            .GroupBy(c=>(c.Stage,c.Frame)).Select(group=>group.First())
            .OrderBy(c=>c.Stage=="Cast"?0:1).ThenBy(c=>c.Frame).ToList();
        if(phases.Count==0)return options;
        var cast=phases.FirstOrDefault(c=>c.Stage=="Cast");
        int castFrames=cast!=null&&source.Kind=="Action"?Math.Clamp(Field("Cast100ms"),0,1200)*3:0;
        if(cast!=null&&castFrames==0)
        {
            phases.RemoveAll(c=>c.Stage=="Cast");
            cast=null;
        }
        if(cast!=null&&castFrames>0&&cast.Clip?.EndsWith("_1")==true)
        {
            string loop=cast.Clip[..^1]+"2lp";
            var candidate=Index(root,ct)[loop].FirstOrDefault(c=>c.Path==cast.Path);
            if(candidate!=null&&cast.Frames>0&&cast.Frame+cast.Frames<castFrames&&
                !phases.Any(c=>c.Stage=="Cast"&&c.Frame>cast.Frame))
            {
                phases.Insert(1,cast with{Clip=loop,Frame=cast.Frame+cast.Frames,Frames=0,Timing=null,Inferred=true});
                // Some casts reference the loop again at release. Look only in
                // the same PAP for a matching recovery, leaving raw events selectable.
                var last=phases[^1];
                if(last.Stage=="Action"&&last.Clip==loop&&last.Path==cast.Path&&last.Frames>0)
                {
                    var end=new[]{cast.Clip[..^1]+"3",cast.Clip[..^1]+"3b"}
                        .FirstOrDefault(name=>Index(root,ct)[name].Any(c=>c.Path==cast.Path));
                    if(end!=null)
                    {
                        // Release FX and the matching recovery share a cue. Replaying the
                        // cast loop here would postpone the gesture until after the flash.
                        var recovery=last with{Clip=end,Frames=0,Timing=null,Inferred=true};
                        if(options.Any(c=>c.Stage=="Action"&&c.IsEffect&&c.Frame==last.Frame))
                            phases[^1]=recovery;
                        else phases.Add(recovery with{Frame=last.Frame+last.Frames});
                    }
                }
            }
        }
        if(phases.Count<2)return options;
        // A hit timeline may point to the same impact already scheduled on
        // the action. Its frame zero is relative to impact, not cast release.
        var scheduled=options.Where(c=>c.Stage=="Action"&&c.IsEffect)
            .Select(c=>c.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sequence=phases.Where(c=>c.Stage!="Cast"||c.Frame<castFrames)
            .Concat(options.Where(c=>c.IsEffect&&c.Stage is "Cast" or "Action" or "Hit" or "Timeline" or "ActionTimeline"))
            .Where(c=>c.Stage!="Hit"||!scheduled.Contains(c.Path))
            .Select(c=>c.Stage=="Cast"?c with{CastFrames=castFrames}:c with{Frame=c.Frame+castFrames})
            .OrderBy(c=>c.Frame).ToArray();
        var first=sequence.First(c=>c.IsMotion);
        if(first.Self&&visibility.Length>0)
        {
            first=first with{Visibility=visibility.Select(v=>v with{Frame=v.Frame+castFrames}).ToArray()};
            sequence[Array.FindIndex(sequence,c=>c.IsMotion)]=first;
        }
        return [first with{Sequence=sequence,CastFrames=castFrames},..options];
    }
}
