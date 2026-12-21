using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Globalization;
using Tharga.Console.Commands.Base;

#pragma warning disable CS1998

namespace SaintCoinach.Cmd.Commands
{
    public class SqlExport : AsyncActionCommandBase
    {
        private readonly CommandContext _context;

        public SqlExport(CommandContext context) :
            base("sql", "Exports the EXD data as SQL schema and associated imports.")
        {
            _context = context;
        }

        private string GetSqlType(Type type)
        {
            switch (type.Name)
            {
                case "UInt32":
                    return "INT UNSIGNED";
                case "Int32":
                    return "INT";
                case "SByte":
                    return "TINYINT";
                case "Byte":
                    return "TINYINT UNSIGNED";
                case "XivString":
                    return "TEXT";
                case "Boolean":
                    return "BIT";
                case "UInt16":
                    return "SMALLINT UNSIGNED";
                case "Int16":
                    return "SMALLINT";
                case "Single":
                    return "FLOAT";
                case "Double":
                    return "DOUBLE";
                case "Int64": return "BIGINT";
                case "UInt64":
                    return "BIGINT UNSIGNED";

                default:
                    throw new NotImplementedException( $"The type {type.Name} doesn't have an SQL type mapping");
            }
        }

        private static string Literal(object value) => value switch
        {
            null => "NULL",
            bool flag => flag ? "1" : "0",
            IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
            _ => "'" + value.ToString().Replace("\\", "\\\\").Replace("'", "''").Replace("\0", "\\0") + "'"
        };

        public override async Task InvokeAsync(string[] paramList)
        {
            var excel = _context.GameData.Reader;
            IEnumerable<string> tables = paramList.Length == 0 ? excel.AvailableSheets : paramList.Select(excel.FixName);
            using var output = new StreamWriter("schema.sql", false, new UTF8Encoding(false));
            foreach (var name in tables)
            {
                var sheet = _context.GameData.GetRawSheet(name);
                var names = _context.ColumnNames(name);
                var table = name.Replace("/", "_").Replace("`", "``");
                var columns = sheet.Header.Columns.ToArray();
                var hasSub = sheet.Header.Variant == 2;
                output.WriteLine($"CREATE TABLE `{table}` (");
                output.WriteLine("  `_Key` INT NOT NULL,");
                if (hasSub) output.WriteLine("  `_SubKey` INT NOT NULL,");
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "_Key", "_SubKey" };
                foreach (var column in columns)
                {
                    var label = names.GetValueOrDefault(column.Index, $"unk{column.Index}");
                    if (label.Length > 64 || !seen.Add(label))
                    {
                        label = $"column_{column.Index}";
                        while (!seen.Add(label)) label += "_";
                    }
                    output.WriteLine($"  `{label.Replace("`", "``")}` {GetSqlType(column.Reader.Type)},");
                }
                output.WriteLine(hasSub ? "  PRIMARY KEY (`_Key`, `_SubKey`)" : "  PRIMARY KEY (`_Key`)");
                output.WriteLine(") COLLATE='utf8mb4_unicode_ci' ENGINE=MyISAM;");
                foreach (var (id, sub, row) in ExdHelper.Rows(sheet))
                {
                    output.Write($"INSERT INTO `{table}` VALUES ({id}");
                    if (sub.HasValue) output.Write($",{sub}");
                    foreach (var column in columns) output.Write("," + Literal(row.GetRaw(column.Index)));
                    output.WriteLine(");");
                }
            }
        }
    }
}
