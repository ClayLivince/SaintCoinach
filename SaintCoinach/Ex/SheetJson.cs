#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using ParentRow = SaintCoinach.Ex.Variant2.DataRow;

namespace SaintCoinach.Ex;

public sealed class SheetJson
{
    // Logical paths such as Listing[2].Cost[0].Item drive both the headers and the JSON structure.
    public static string[] Parts(string name) =>
        Regex.Matches(name.TrimStart('~'), @"[^\.\[]+|\[\d+\]").Select(m => m.Value).ToArray();

    #region Fields

    readonly (int Column, string[] Path)[] columns;

    #endregion

    public SheetJson(IEnumerable<(int Column, string Name)> fields)
    {
        columns = fields.Select(f => (f.Column, Parts(f.Name))).ToArray();
    }

    public JsonObject Row(IDataSheet<IDataRow> data, (int Row, int? Sub) key, CancellationToken ct)
    {
        var obj = new JsonObject { ["$row"] = key.Row };
        if (key.Sub is int sub)
            obj["$subrow"] = sub;
        var row = data[key.Row];
        if (key.Sub is int i)
            row = ((ParentRow)row).GetSubRow(i);
        for (int col = 0; col < columns.Length; col++)
        {
            ct.ThrowIfCancellationRequested();
            var field = columns[col];
            object? value = row.GetRaw(field.Column);
            JsonNode? scalar = value switch
            {
                null => null,
                float n when !float.IsFinite(n) => n.ToString(),
                bool
                or byte
                or sbyte
                or short
                or ushort
                or int
                or uint
                or long
                or ulong
                or float
                or double => JsonSerializer.SerializeToNode(value),
                _ => value.ToString(),
            };
            JsonNode parent = obj;
            var path = field.Path;
            for (int part = 0; part < path.Length; part++)
            {
                var name = path[part];
                bool last = part == path.Length - 1;
                JsonNode Child() =>
                    path[part + 1].StartsWith('[') ? new JsonArray() : new JsonObject();
                if (parent is JsonArray array)
                {
                    int index = int.Parse(name[1..^1]);
                    while (array.Count <= index)
                        array.Add((JsonNode?)null);
                    if (last)
                        array[index] = scalar;
                    else
                        parent = array[index] ??= Child();
                }
                else if (last)
                    parent[name] = scalar;
                else
                    parent = parent[name] ??= Child();
            }
        }
        return obj;
    }
}
