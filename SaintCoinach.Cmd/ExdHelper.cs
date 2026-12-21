using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SaintCoinach.Ex;
using SaintCoinach.Ex.Variant2;

namespace SaintCoinach.Cmd;

static class ExdHelper
{
    public static IEnumerable<(int Id, int? Sub, IDataRow Data)> Rows(IDataSheet<IDataRow> sheet)
    {
        foreach (int id in sheet.Keys.Order())
        {
            if (sheet[id] is DataRow parent)
                foreach (var sub in parent.SubRows.OrderBy(s => s.Key))
                    yield return (id, sub.Key, sub);
            else
                yield return (id, null, sheet[id]);
        }
    }

    private static string Csv(object value) =>
        value switch
        {
            null => "",
            DefinedValue link => Csv(link.DefaultField?.Raw ?? link.RowId),
            IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
            bool b => b.ToString(),
            _ => "\"" + value.ToString().Replace("\"", "\"\"") + "\"",
        };

    public static void SaveAsCsv(
        CommandContext context,
        Header sheet,
        Language language,
        string path,
        bool writeRaw
    )
    {
        var lang = language == Language.None ? context.Language : language;
        var data = context.GameData.Reader.GetRawSheet(sheet.Name, lang);
        var names = context.ColumnNames(sheet.Name);
        var defined =
            !writeRaw && names.Count > 0
                ? context.GameData.In(lang).GetDefinedSheet(sheet.Name)
                : null;
        var columns = sheet.Columns.ToArray();
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new StreamWriter(temp, false, Encoding.UTF8))
                Write(output, columns, names, defined, data);
            File.Move(temp, path, true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static void Write(
        TextWriter output,
        Column[] columns,
        Dictionary<int, string> names,
        DefinedSheet defined,
        IDataSheet<IDataRow> data
    )
    {
        output.WriteLine("key," + string.Join(",", columns.Select(c => c.Index)));
        output.WriteLine(
            "#," + string.Join(",", columns.Select(c => Csv(names.GetValueOrDefault(c.Index))))
        );
        output.WriteLine("int32," + string.Join(",", columns.Select(c => c.ValueType)));
        foreach (var (id, sub, row) in Rows(data))
        {
            var record = sub.HasValue ? defined?[id, sub.Value] : defined?[id];
            output.Write(sub.HasValue ? $"{id}.{sub}" : id.ToString());
            foreach (var col in columns)
            {
                output.Write(',');
                output.Write(
                    Csv(
                        record != null && names.TryGetValue(col.Index, out var field)
                            ? record[field].Value
                            : row.GetRaw(col.Index)
                    )
                );
            }
            output.WriteLine();
        }
    }
}
