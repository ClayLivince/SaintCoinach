#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.IO;
using SaintCoinach.Xiv;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;
using SaintCoinach.Graphics;
using Slot=SaintCoinach.Xiv.EquipmentSlot;

namespace SaintCoinach.Graphics.Preview;

// Persist logical choices and the original NPC values. Never store resolved paths across clients.
public sealed record CharacterPreset
{
    public int Race {get;init;}=1;
    public int Tribe {get;init;}=1;
    public int Gender {get;init;}
    public int Face {get;init;}=1;
    public int Hair {get;init;}=1;
    public int Tail {get;init;}=1;
    public int Npc {get;init;}
    public string NpcName {get;init;}="";
    public Dictionary<string,int> Parameters {get;init;}=[];
    public Dictionary<Slot,Garment> Equipment {get;init;}=[];
    public int Body=>100*((Race switch {1=>Tribe==2?3:1,2=>5,3=>11,4=>7,5=>9,6=>13,7=>15,8=>17,_=>0})+Gender)+1;
    public CharacterPreset Copy()=>this with {Equipment=new(Equipment),Parameters=new(Parameters)};
}
public sealed record Garment(int Id,string Name,long Model,Slot[] Blocked)
{
    internal bool Matchable {get;init;}=true;
    public int Uncertainty {get;init;}
    public int Alternatives {get;init;}
    public override string ToString()=>Id>0?$"{(Uncertainty>0?"≈ ":"")}{Id}  {Name}"+(Alternatives>0?$" (+{Alternatives})":""):Name;
}
public sealed record CharacterOrigin(int Race,int Tribe,int Gender,string Name)
{
    public override string ToString()=>Name;
}
public enum ResidentGear { Any, Equipped, Unequipped, Unavailable, Missing }
public sealed record NpcChoice(int Id,string Name,int Race=0,bool HasEquipment=false,int Tribe=0,int Gender=0,
    ResidentGear Gear=ResidentGear.Any,int Loaded=0,int Requested=0)
{
    public override string ToString()=>$"{Id}  {Name}";
}
public sealed record CharacterPart(string Path,ImcVariant? Material,Slot? Slot=null,int SourceBody=0)
{
    internal string? Attachment=>Slot switch {
        Xiv.EquipmentSlot.MainHand=>"n_hte_r", Xiv.EquipmentSlot.OffHand=>"n_hte_l", _=>null
    };
}
public readonly record struct SkinTone(int Index,byte R,byte G,byte B);
public sealed record CharacterModel(string Skeleton,CharacterPart[] Parts,string[] Warnings,SkinTone? Skin=null,int Body=0)
{
    internal CharacterLook? Look {get;init;}
    public string? FaceSkeleton=>Look?.Rig?.Skeleton;
    public string Paths=>string.Join(" + ",Parts.Select(x=>x.Path));
    public Scene Preview(IO.PackCollection packs,CancellationToken ct)
    {
        var scene=new Scene{Skin=Skin};
        var anchors=packs.FileExists(Skeleton)?Motion.BindTransforms(packs,Skeleton):new();
        scene.Customize(Look,anchors);
        foreach(var part in Parts)
        {
            ct.ThrowIfCancellationRequested();
            var transform=System.Numerics.Matrix4x4.Identity;
            if(part.Attachment is {} joint && !anchors!.TryGetValue(joint,out transform))continue;
            scene.FitBody(packs,part.SourceBody,Body);
            if(packs.GetFile(part.Path) is ModelFile mdl)
                scene.Add(mdl.GetModelDefinition(),transform,ct,variant:part.Material);
        }
        return scene;
    }
}
public sealed partial class CharacterBuilder(DefinitionGame game,Language lang)
{
    readonly IO.PackCollection packs=game.GetExcel(lang).PackCollection;
    readonly SheetCatalog tables=game.Tables.In(lang);
    static readonly Dictionary<Slot,string> slots=new()
    {
        [Slot.Head]="Head",[Slot.Body]="Body",[Slot.Gloves]="Hands",[Slot.Legs]="Legs",[Slot.Feet]="Feet",
        [Slot.Ears]="Ears",[Slot.Neck]="Neck",[Slot.Wrists]="Wrists",[Slot.FingerL]="LeftRing",[Slot.FingerR]="RightRing",
        [Slot.MainHand]="MainHand",[Slot.OffHand]="OffHand"
    };
    readonly Lazy<byte[]?> colors=new(()=>{
        try
        {
            var pack=game.GetExcel(lang).PackCollection;
            return pack.TryGetFile("chara/xls/charamake/human.cmp",out var file)?file.GetData():null;
        }
        catch(Exception e) when(e is IOException or InvalidDataException or ArgumentException){return null;}
    });
    public SkinTone[] SkinColors(CharacterPreset c)=>Palette(c,"SkinColor");
    public static IEnumerable<Slot> Slots=>slots.Keys;
    public CharacterOrigin[] Origins()
    {
        var result=new List<CharacterOrigin>();
        if(game.CanReadSheet("CharaMakeType",lang))
        foreach(var entry in tables.CharaMakeType)
        {
            int race=Number(entry.Source,"Race"),tribe=Number(entry.Source,"Tribe"),sex=Number(entry.Source,"Gender");
            if(race<1||tribe<1||sex>1)continue;
            result.Add(new(race,tribe,sex,$"{entry.Race} · {entry.Tribe} · {(sex==0?"M":"F")}"));
        }
        return result.ToArray();
    }
    static int Number(DefinedValue row,string name)=>row.Sheet.Binding.Find(name)!=null?Convert.ToInt32(row[name].Raw):0;
    static string Part(int body,string group,char letter,int id,string suffix)
    {
        string key=$"{letter}{id:D4}";
        return $"chara/human/c{body:D4}/obj/{group}/{key}/model/c{body:D4}{key}_{suffix}.mdl";
    }
    static string Feature(int body,int key,int id)=>key switch {
        5=>Part(body,"face",'f',id,"fac"),6=>Part(body,"hair",'h',id,"hir"),
        _=>body>=1701?Part(body,"zear",'z',id,"zer"):Part(body,"tail",'t',id,"til")
    };
    static string SkeletonPath(int id)=>$"chara/human/c{id:D4}/skeleton/base/b0001/skl_c{id:D4}b0001.sklb";
    public int BodyFor(CharacterPreset c)
    {
        int type=c.Parameters.GetValueOrDefault("BodyType",1);
        if(type is <2 or >4)return c.Body;
        int id=c.Body+type-1;
        if(!packs.FileExists(SkeletonPath(id)))return c.Body;
        if(packs.FileExists(Feature(id,5,c.Face))||packs.FileExists(Feature(id,5,1)))return id;
        return c.Body;
    }
    public int[] Features(CharacterPreset c,int key)
    {
        if(key==22 && c.Race is not (4 or 6 or 7 or 8))return [];
        int body=BodyFor(c);
        var models=Enumerable.Range(1,255).Where(i=>packs.FileExists(Feature(body,key,i))).ToList();
        if(key==6 && game.CanReadSheet("HairMakeType",lang)&&game.CanReadSheet("CharaMakeCustomize",lang))
        {
            var menu=tables.HairMakeType.FirstOrDefault(x=>Number(x.Source,"Tribe")==c.Tribe && x.Gender==c.Gender);
            if(menu!=null)
            {
                var allowed=menu.CharaMakeStruct.Where(s=>s.Customize==6).SelectMany(s=>s.SubMenuParam.Take(s.SubMenuNum))
                    .Where(id=>id>0).Select(id=>tables.CharaMakeCustomize.TryGetRow((int)id,out var r)?(int)r.FeatureID:0).ToHashSet();
                if(models.Any(allowed.Contains))models.RemoveAll(i=>!allowed.Contains(i));
            }
        }
        if(key==5 && models.Any(i=>i%100 is >0 and <=8))
        {
            int start=c.Tribe==2?100:0;
            var playable=models.Where(i=>i>start && i<=start+8).ToList();
            if(playable.Count!=0)models=playable;
        }
        return models.ToArray();
    }
    public ILookup<Slot,Garment> Wardrobe(CancellationToken ct)
    {
        var list=new List<(Slot Slot,Garment Gear)>();
        var categories=new Dictionary<int,(Slot[] Allowed,Slot[] Blocked)>();
        foreach(var item in tables.Item)
        {
            ct.ThrowIfCancellationRequested();
            if(item.ModelMain.Value1<=0 || item.EquipSlotCategory is not {} category)continue;
            if(!categories.TryGetValue(category.RowId,out var set))
                categories[category.RowId]=set=(category.PossibleSlots.Where(slots.ContainsKey).ToArray(),category.BlockedSlots.ToArray());
            if(set.Allowed.Length==0)continue;
            var gear=new Garment(item.RowId,item.Name.ToString(),item.ModelMain.ToInt64(),set.Blocked)
            {
                Matchable=Number(item.Source,"ItemUICategory") is not (33 or 39) &&
                    Number(item.Source,"Rarity")!=7 &&
                    (item.Source.Sheet.Binding.Find("EquipRestriction")==null||Number(item.Source,"EquipRestriction")!=0)
            };
            foreach(var slot in set.Allowed)list.Add((slot,gear));
        }
        return list.ToLookup(x=>x.Slot,x=>x.Gear);
    }
    public bool Available(CharacterPreset c,Slot slot,Garment item)=>FindModel(BodyFor(c),slot,item.Model)!=null;

    // Resolve the same MDL for the list and the actual actor. A null model
    // requests the base body, which never counts as wearable equipment.
    (string Path,int Race,ModelResource? Resource)? FindModel(int body,Slot slot,long? model)
    {
        var seen=new HashSet<int>();
        for(int race=body;race>0&&seen.Add(race);race=ModelResource.NextBody(packs,game.Rules,race)??0)
        {
            var resource=model is long value?tables.GetModelResource(slot,new Quad(value),race):null;
            if(model!=null&&resource==null)return null;
            var path=resource?.ModelPath??$"chara/equipment/e0000/model/c{race:D4}e0000_{game.Rules.Lookup("slotSuffixes",slot.ToString())}.mdl";
            if(packs.FileExists(path))return (path,race,resource);
            if(slot is Slot.MainHand or Slot.OffHand)break;
        }
        return null;
    }
    static bool BaseSlot(Slot slot)=>slot is Slot.Body or Slot.Gloves or Slot.Legs or Slot.Feet;
    public static void Equip(CharacterPreset c,Slot slot,Garment? gear)
    {
        c.Equipment.Remove(slot);
        if(gear==null)return;
        foreach(var other in c.Equipment.Keys.ToArray())
            if(gear.Blocked.Contains(other)||c.Equipment[other].Blocked.Contains(slot))c.Equipment.Remove(other);
        c.Equipment[slot]=gear;
    }
    public NpcChoice[] Residents(CancellationToken ct)
    {
        var result=new List<NpcChoice>();
        var cache=new Dictionary<(int Body,Slot Slot,long? Model),bool>();
        bool Exists(int body,Slot slot,long? model)
        {
            if(!cache.TryGetValue((body,slot,model),out bool found))
                cache[(body,slot,model)]=found=FindModel(body,slot,model)!=null;
            return found;
        }
        var residents=game.CanReadSheet("ENpcResident",lang)?game.GetSheet("ENpcResident",lang):null;
        var bases=game.GetSheet("ENpcBase",lang);
        foreach(int id in bases.Keys)
        {
            ct.ThrowIfCancellationRequested();
            var row=bases[id];
            if(Number(row,"Race") is <1 or >8 || Number(row,"Gender") is <0 or >1)continue;
            int model=Number(row,"ModelChara");
            if(model!=0 && (!tables.ModelChara.TryGetRow(model,out var kind)||kind.Type!=1))continue;
            string name=residents!=null && residents.TryGetRow(id,out var resident)?resident!["Singular"].Raw.ToString()??"":"";
            var template=EquipmentTemplate(row);
            var actor=Appearance(row);
            int body=BodyFor(actor),requested=0,loaded=0;
            bool missingBase=false;
            foreach(var (slot,field) in slots)
            {
                long value=SlotModel(row,template,"Model"+field).Model;
                if((short)value>0)
                {
                    requested++;
                    if(Exists(body,slot,value)){loaded++;continue;}
                }
                if(BaseSlot(slot)&&!Exists(body,slot,null))missingBase=true;
            }
            var state=missingBase||loaded>0&&loaded<requested?ResidentGear.Missing:
                requested==0?ResidentGear.Unequipped:loaded==0?ResidentGear.Unavailable:ResidentGear.Equipped;
            result.Add(new(id,name,actor.Race,requested>0,actor.Tribe,actor.Gender,state,loaded,requested));
        }
        return result.ToArray();
    }
    static CharacterPreset Appearance(DefinedValue row)=>new()
    {
        Race=Number(row,"Race"),Tribe=Number(row,"Tribe"),Gender=Number(row,"Gender"),
        Face=Number(row,"Face"),Hair=Number(row,"HairStyle"),Tail=Number(row,"ExtraFeature1"),
        Parameters=new(){{"BodyType",Number(row,"BodyType")}}
    };
    DefinedValue EquipmentTemplate(DefinedValue row)
    {
        int id=Number(row,"NpcEquip");
        return id is >0 and <65535 && game.CanReadSheet("NpcEquip",lang) &&
            game.GetSheet("NpcEquip",lang).TryGetRow(id,out var external)?external!:row;
    }
    static (DefinedValue Source,long Model) SlotModel(DefinedValue row,DefinedValue template,string key)
    {
        var raw=ReadModel(row,key);
        return raw!=0?(row,raw):(template,ReadModel(template,key));
    }
    static long ReadModel(DefinedValue row,string key)
    {
        if(row.Sheet.Binding.Find(key)==null)return 0;
        var value=row[key].Raw;
        return value is ulong u?unchecked((long)u):Convert.ToInt64(value);
    }
    public CharacterPreset Import(NpcChoice npc,ILookup<Slot,Garment>? wardrobe=null)
    {
        var row=game.GetSheet("ENpcBase",lang)[npc.Id];
        var c=Appearance(row) with{Npc=npc.Id,NpcName=npc.Name};
        foreach(string field in "ModelChara Race Gender BodyType Height Tribe Face HairStyle HairHighlight SkinColor EyeHeterochromia HairColor HairHighlightColor FacialFeature FacialFeatureColor Eyebrows EyeColor EyeShape Nose Jaw Mouth LipColor BustOrTone1 ExtraFeature1 ExtraFeature2OrBust FacePaint FacePaintColor NpcEquip Visor".Split(' '))
            if(row.Sheet.Binding.Find(field)!=null)c.Parameters[field]=Number(row,field);
        var equipment=EquipmentTemplate(row);
        foreach(var (slot,name) in slots)
        {
            string key="Model"+name;
            // The NPC overrides individual template slots. All ones clears a slot.
            var (source,raw)=SlotModel(row,equipment,key);
            int shift=slot is Slot.MainHand or Slot.OffHand?32:16;
            foreach(string prefix in new[]{"Dye","Dye2"})c.Parameters[prefix+name]=Number(source,prefix+name);
            if((short)raw<=0)continue;
            var original=new Garment(0,$"Model {raw&65535} · v{(raw>>shift)&255}",raw,[]);
            c.Equipment[slot]=wardrobe==null?original:Match(slot,original,wardrobe[slot]);
        }
        return c;
    }
    static Garment Match(Slot slot,Garment original,IEnumerable<Garment> items)
    {
        var key=new Quad(original.Model);
        bool weapon=slot is Slot.MainHand or Slot.OffHand;
        var candidates=items.Where(i=>i.Matchable&&(short)i.Model==key.Value1&&(!weapon||new Quad(i.Model).Value2==key.Value2))
            .Select(i=>(Item:i,Distance:Math.Abs((weapon?new Quad(i.Model).Value3:new Quad(i.Model).Value2)-(weapon?key.Value3:key.Value2))))
            .OrderBy(x=>x.Item.Model!=original.Model).ThenBy(x=>x.Distance).ThenBy(x=>x.Item.Name.Length==0).ThenBy(x=>x.Item.Id).ToArray();
        if(candidates.Length==0)return original;
        var best=candidates[0];
        bool exact=best.Item.Model==original.Model;
        // Matching labels must never replace the NPC's own variant or hide adjacent pieces.
        return original with { Id=best.Item.Id,Name=best.Item.Name,
            Uncertainty=exact?0:1+best.Distance/10,
            Alternatives=candidates.Count(x=>x.Item.Model==best.Item.Model)-1 };
    }
    readonly System.Collections.Concurrent.ConcurrentDictionary<string,Lazy<FaceRig?>> faceRigs=new();
    public CharacterModel Resolve(CharacterPreset c,CancellationToken ct)
    {
        if(c.Race is <1 or >8 || c.Gender is <0 or >1)throw new InvalidDataException("No human customization for this NPC.");
        int body=BodyFor(c);
        var parts=new List<CharacterPart>();
        var warnings=new List<string>();
        foreach(var (key,id,label) in new[]{(5,c.Face,"Face"),(6,c.Hair,"Hair"),(22,c.Tail,"Tail / ears")})
        {
            if(key!=5 && (id<=0 || key==22 && c.Race is not (4 or 6 or 7 or 8)))continue;
            var path=Feature(body,key,id);
            if(key==6&&!packs.FileExists(path)&&body!=c.Body&&Features(c,6).FirstOrDefault() is >0 and var style)
            {
                path=Feature(body,key,style);
                warnings.Add($"Hair {id} missing · previewing {style}");
            }
            if(key==5 && (id==0||!packs.FileExists(path)))
            {
                // Some clans encode face 1 as 101, while Highlanders use the opposite mapping.
                int alternate=id is >0 and <100?id+100:id is >100 and <200?id-100:0;
                if(alternate!=0&&packs.FileExists(Feature(body,key,alternate)))path=Feature(body,key,alternate);
                else if(Features(c,5).FirstOrDefault() is >0 and var fallback)
                {
                    path=Feature(body,key,fallback);
                    warnings.Add($"Face {id} missing · previewing {fallback}");
                }
            }
            if(key==22&&!packs.FileExists(path)&&id>=200&&packs.FileExists(Feature(body,key,id-200)))path=Feature(body,key,id-200);
            if(packs.FileExists(path))parts.Add(new(path,null));else warnings.Add($"{label} {id} unavailable");
        }
        foreach(var slot in Slots)
        {
            ct.ThrowIfCancellationRequested();
            if(c.Equipment.Values.Any(e=>e.Blocked.Contains(slot)))continue;
            var gear=c.Equipment.GetValueOrDefault(slot);
            if(gear==null&&!BaseSlot(slot))continue;
            var found=gear==null?null:FindModel(body,slot,gear.Model);
            if(found==null&&gear!=null)warnings.Add($"{slot} unavailable (model {gear.Model&65535})");
            if(found==null&&BaseSlot(slot))
            {
                found=FindModel(body,slot,null);
                if(found==null)warnings.Add(slot+" base missing");
            }
            if(found is not {} match)continue;
            if(match.Race!=body && BoneDeformer.For(packs).Parent(body)==null && !warnings.Contains("Body deformation unavailable"))
                warnings.Add("Body deformation unavailable");
            ImcVariant? variant=null;
            if(match.Resource!=null)
            {
                try {variant=match.Resource.Open(packs)?.Variant;}
                catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException){warnings.Add(slot+" IMC unavailable");}
            }
            parts.Add(new(match.Path,variant,slot,match.Race));
        }
        var skeleton=SkeletonPath(body);
        if(parts.Count==0)throw new InvalidDataException("No character models in this client.");
        var palette=SkinColors(c);
        int index=c.Parameters.GetValueOrDefault("SkinColor",40);
        SkinTone? skin=(uint)index<palette.Length?palette[index]:null;
        if(skin==null)warnings.Add("Skin palette unavailable");
        var facePath=parts.FirstOrDefault(p=>p.Path.Contains("/obj/face/"))?.Path;
        var rig=facePath==null?null:faceRigs.GetOrAdd(facePath,p=>new Lazy<FaceRig?>(()=>FaceRig.Read(packs,p))).Value;
        if(facePath!=null&&rig==null)warnings.Add("Face rig unavailable · base shape");
        var look=Look(c,ct,warnings) with{Rig=rig};
        return new(skeleton,parts.ToArray(),warnings.ToArray(),skin,body){Look=look};
    }
}
