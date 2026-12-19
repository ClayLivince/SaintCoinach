#nullable enable
using SaintCoinach.Definitions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace SaintCoinach.Xiv;

public sealed partial class Mount
{
    public MountTransient? Details =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).MountTransient.TryGetRow(RowId, out var row) ? row : null;
    public LocalizedText? Description => Details?.Description;
    public LocalizedText? GuideDescription => Details?.DescriptionEnhanced;
    public LocalizedText? Tooltip => Details?.Tooltip;
}

public sealed class MountIndex
{
    readonly HashSet<int> MultiRows=[];
    readonly HashSet<string> MultiPaths=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<int,string> Rows=[];
    readonly Dictionary<string,string> Paths=new(StringComparer.OrdinalIgnoreCase);

    public static MountIndex Build(SheetCatalog tables, CancellationToken ct, System.Action<string>? log = null)
    {
        var result=new MountIndex();
        static void Add<T>(Dictionary<T,string> names,T key,string name) where T:notnull
        {
            if(!names.TryGetValue(key,out var old))names[key]=name;
            else if(!old.Split(" / ").Contains(name,StringComparer.OrdinalIgnoreCase))names[key]=old+" / "+name;
        }
        try{
            foreach(var mount in tables.Mount){
                ct.ThrowIfCancellationRequested();
                try{
                    if(mount.ModelChara is not {} model)continue;
                    var path=model.Resource?.ModelPath;
                    if(mount.ExtraSeats>0){
                        result.MultiRows.Add(model.RowId);
                        if(path!=null)result.MultiPaths.Add(path);
                    }
                    var name=mount.Singular.ToString().Trim();
                    if(name.Length==0)continue;
                    Add(result.Rows,model.RowId,name);
                    if(path!=null)Add(result.Paths,path,name);
                }
                catch(Exception ex) when(ex is not (OperationCanceledException or OutOfMemoryException)){log?.Invoke(ex.Message);}
            }
        }catch(Exception ex) when(ex is not (OperationCanceledException or OutOfMemoryException)){log?.Invoke(ex.Message);}
        return result;
    }
    // Only raw MDL scans lack a ModelChara row. Don't leak names across variants.
    public string? Name(int row) => Rows.GetValueOrDefault(row);
    public string? Name(string path) => Paths.GetValueOrDefault(path);
    public bool IsMulti(int row,string path) => row > 0 ? MultiRows.Contains(row) : MultiPaths.Contains(path);
}
