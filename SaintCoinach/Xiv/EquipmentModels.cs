#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Runtime.CompilerServices;
using SaintCoinach.IO;
using SaintCoinach.Graphics;

namespace SaintCoinach.Xiv;

public sealed record EquipmentModel(string Path,int Id,EquipmentSlot? Slot=null)
{
    #region Fields

    private static readonly ConditionalWeakTable<PackCollection,EquipmentModel[]> cache=new();

    #endregion

    public static string? WeaponNumbers(Item item)
    {
        try
        {
            if(item.EquipSlotCategory is not {} slots||
                slots.SlotValue(EquipmentSlot.MainHand)<=0&&slots.SlotValue(EquipmentSlot.OffHand)<=0)return null;
            return string.Join(" ",new[]{item.ModelMain,item.ModelSub}.Where(k=>k.Value1>0)
                .Select(k=>$"w{k.Value1:D4}b{k.Value2:D4}"));
        }
        catch(Exception ex) when(ex is not (OperationCanceledException or OutOfMemoryException)){return null;}
    }

    public static IEnumerable<EquipmentModel> Unlisted(PackCollection packs,IEnumerable<Item> items,CancellationToken ct)
    {
        var weapons=new HashSet<int>();
        var outfits=new HashSet<(int,EquipmentSlot)>();
        foreach(var item in items)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if(item.EquipSlotCategory is not {} slots)continue;
                var keys=new[]{item.ModelMain,item.ModelSub};
                foreach(var slot in slots.PossibleSlots)
                    foreach(var key in keys)
                        if(key.Value1>0)
                        {
                            if(slot is EquipmentSlot.MainHand or EquipmentSlot.OffHand)
                                weapons.Add(key.Value1*10000+key.Value2);
                            else outfits.Add((key.Value1,slot));
                        }
            }
            catch(Exception ex) when(ex is not (OperationCanceledException or OutOfMemoryException)){ }
        }
        foreach(var model in cache.GetValue(packs,p=>Scan(p,ct).ToArray()))
        {
            ct.ThrowIfCancellationRequested();
            if(model.Slot==null? !weapons.Contains(model.Id):
                !outfits.Contains((model.Id%10000,model.Slot.Value)))yield return model;
        }
    }

    static IEnumerable<EquipmentModel> Scan(PackCollection packs,CancellationToken ct)
    {
        var variants=packs.InstalledVariants(PackIdentifier.Get("chara/weapon/"));
        if(variants.Count==0)yield break;
        var hits=new SortedDictionary<int,EquipmentModel>();
        foreach(var pack in variants)
        {
            bool full=pack.Source is Index2Source;
            // CRC is affine for fixed-length paths. Precompute the contribution of each
            // body number to avoid constructing 100 million strings on the desktop.
            string Key(int w,int b)=>full?$"chara/weapon/w{w:D4}/obj/body/b{b:D4}/model/w{w:D4}b{b:D4}.mdl":
                $"chara/weapon/w{w:D4}/obj/body/b{b:D4}/model";
            var keys=pack.Source is Index2Source f?f.Index.Files.Keys:((IndexSource)pack.Source).Index.Directories.Keys;
            var present=new bool[1<<21];
            foreach(uint key in keys)present[key>>11]=true;
            uint zero=Hash.Compute(Key(0,0));
            var delta=Enumerable.Range(0,10000).Select(i=>Hash.Compute(Key(0,i))^zero).ToArray();
            for(int w=1;w<=9999;w++)
            {
                ct.ThrowIfCancellationRequested();
                uint prefix=Hash.Compute(Key(w,0));
                for(int b=0;b<delta.Length;b++)
                {
                    uint hash=prefix^delta[b];
                    if(!present[hash>>11])continue;
                    if(pack.Source is IndexSource index)
                    {
                        if(!index.Index.Directories.TryGetValue(hash,out var dir)||
                            !dir.Files.ContainsKey(Hash.Compute($"w{w:D4}b{b:D4}.mdl")))continue;
                    }
                    else
                    {
                        if(pack.Source is not Index2Source source||!source.Index.Files.ContainsKey(hash))continue;
                        // A full-path hash alone has accidental matches over such a large search.
                        try
                        {
                            if(pack.OpenEntry(null,hash) is not ModelFile model)continue;
                            if(!pack.FileExists($"chara/weapon/w{w:D4}/obj/body/b{b:D4}/b{b:D4}.imc")&&
                                !model.GetModelDefinition().MaterialNames.Any(x=>x.Contains($"w{w:D4}b{b:D4}",StringComparison.OrdinalIgnoreCase)))continue;
                        }
                        catch(Exception e) when(e is not (OperationCanceledException or OutOfMemoryException)){continue;}
                    }
                    int id=w*10000+b;
                    hits[id]=new($"chara/weapon/w{w:D4}/obj/body/b{b:D4}/model/w{w:D4}b{b:D4}.mdl",id);
                }
            }
        }
        foreach(var hit in hits.Values)yield return hit;
        // One representative body per outfit slot, not one entry per race.
        (EquipmentSlot slot,string suffix)[] slots=[
            (EquipmentSlot.Head,"met"),(EquipmentSlot.Body,"top"),(EquipmentSlot.Gloves,"glv"),
            (EquipmentSlot.Legs,"dwn"),(EquipmentSlot.Feet,"sho"),(EquipmentSlot.Ears,"ear"),
            (EquipmentSlot.Neck,"nek"),(EquipmentSlot.Wrists,"wrs"),(EquipmentSlot.FingerL,"ril"),(EquipmentSlot.FingerR,"rir")];
        for(int i=1;i<=9999;i++)
        {
            ct.ThrowIfCancellationRequested();
            foreach(var (slot,suffix) in slots)
            {
                bool accessory=slot>=EquipmentSlot.Ears;
                string code=$"{(accessory?'a':'e')}{i:D4}";
                string root=$"chara/{(accessory?"accessory":"equipment")}/{code}";
                string dir=root+"/model";
                uint hash=Hash.Compute(dir);
                if(!variants.Any(v=>v.Source is IndexSource ix?ix.Index.Directories.ContainsKey(hash):v.FileExists(root+"/"+code+".imc")))continue;
                for(int body=101;body<=1801;body+=100)
                {
                    string path=$"{dir}/c{body:D4}{code}_{suffix}.mdl";
                    if(!packs.FileExists(path))continue;
                    yield return new(path,100000000+(int)slot*10000+i,slot);
                    break;
                }
            }
        }
    }
}
