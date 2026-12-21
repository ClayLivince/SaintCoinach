#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace SaintCoinach.Xiv;

public enum ActionOwner { All, Player, Monster, Mount, Other }
public sealed record ActionInfo(ActionOwner Owner,int[] Jobs,int ActorType=0,int Model=0);
public sealed record JobFilter(int Id,string Name,string Abbreviation,int Icon);
public sealed class ActionIndex
{
    #region Fields

    readonly Dictionary<int,ActionInfo> entries=[];
    static readonly ActionInfo Unknown=new(ActionOwner.Other,[]);

    #endregion
    #region Properties

    public ActionInfo this[int id]=>entries.GetValueOrDefault(id,Unknown);
    public JobFilter[] Jobs {get;private set;}=[];

    #endregion
    public static ActionIndex Build(SheetCatalog tables,CancellationToken ct,System.Action<string>? log=null)
    {
        var index=new ActionIndex();
        var mounts=new HashSet<int>();
        var groups=new Dictionary<int,int[]>();
        bool Recover(Exception ex)=>ex is not (OperationCanceledException or OutOfMemoryException);
        try{
            foreach(var row in tables.MountAction){
                ct.ThrowIfCancellationRequested();
                foreach(var action in row.Action)if(action?.RowId>0)mounts.Add(action.RowId);
            }
        }catch(Exception e) when(Recover(e)){log?.Invoke(e.Message);}
        try{
            index.Jobs=tables.ClassJob.Where(j=>j.RowId>0).Select(j=>new JobFilter(j.RowId,j.Name.ToString(),j.Abbreviation.ToString(),j.Icon?.Id??0)).ToArray();
        }catch(Exception e) when(Recover(e)){log?.Invoke(e.Message);}
        try{
            foreach(var action in tables.Action){
                ct.ThrowIfCancellationRequested();
                try{
                    string route="";
                    try{route=action.AnimationEnd?.Key.ToString()??"";}
                    catch(Exception e) when(Recover(e)){}
                    if(!route.StartsWith("mon_sp/",StringComparison.OrdinalIgnoreCase)&&!route.StartsWith("mount_sp/",StringComparison.OrdinalIgnoreCase)){
                        // Cast-only skills may identify the caster here. Hit timelines belong to the target.
                        try{route=action.AnimationStart?.Name?.Key.ToString()??"";}
                        catch(Exception e) when(Recover(e)){}
                    }
                    route=route.ToLowerInvariant();
                    var parts=route.Split('/');
                    int type=0,model=0;
                    if(parts.Length>=3&&parts[0] is "mon_sp" or "mount_sp"&&parts[1].Length==5&&int.TryParse(parts[1].AsSpan(1),out model))
                        type=parts[1][0] switch{'m'=>1,'d'=>2,_=>0};
                    if(mounts.Contains(action.RowId)||route.StartsWith("mount_sp/")){
                        index.entries[action.RowId]=new(ActionOwner.Mount,[],type,model);
                        continue;
                    }
                    if(type!=0){
                        index.entries[action.RowId]=new(ActionOwner.Monster,[],type,model);
                        continue;
                    }
                    int job=action.ClassJob?.RowId??0;
                    if(!action.IsPlayerAction&&job<=0&&!action.IsRoleAction)continue;
                    int[] jobs=[];
                    if(action.ClassJobCategory is {RowId:>0} category){
                        if(!groups.TryGetValue(category.RowId,out var members))
                            groups[category.RowId]=members=index.Jobs.Where(x=>category.Membership(x.Id)==true).Select(x=>x.Id).ToArray();
                        jobs=members;
                    }
                    if(job>0&&!jobs.Contains(job))jobs=[..jobs,job];
                    index.entries[action.RowId]=new(ActionOwner.Player,jobs);
                }catch(Exception e) when(Recover(e)){continue;}
            }
        }catch(Exception e) when(Recover(e)){log?.Invoke(e.Message);}
        return index;
    }
}
