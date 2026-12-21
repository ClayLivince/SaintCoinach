using System.Text.Json;
using System.Text.Json.Serialization;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Tharga.Console.Commands.Base;

namespace SaintCoinach.Cmd.Commands {
    public class ExdHeaderCommand : AsyncActionCommandBase {
        private readonly CommandContext _context;

        public ExdHeaderCommand(CommandContext context)
            :base("exdheader", "Export all data headers.") {
            _context = context;
        }

        #pragma warning disable CS1998
        public override async Task InvokeAsync(string[] paramList) {
            var headers = new List<SheetHeader>();
            foreach (var name in _context.GameData.Reader.AvailableSheets) {
                var header = new SheetHeader() { Name = name, Columns = new List<SheetColumn>() };
                headers.Add(header);

                var sheet = _context.GameData.Reader.GetHeader(name);
                var names = _context.ColumnNames(name);
                foreach (var column in sheet.Columns) {
                    header.Columns.Add(new SheetColumn() {
                        Name = names.GetValueOrDefault(column.Index),
                        Type = column.Reader.Type.Name
                    });
                }
            }

            System.IO.Directory.CreateDirectory(_context.GameVersion);

            var settings = new JsonSerializerOptions {
                IncludeFields = true,
                WriteIndented = true,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
            };
            var json = JsonSerializer.Serialize(headers, settings);
            File.WriteAllText(Path.Combine(_context.GameVersion, "exd-header.json"), json);
        }

        private class SheetHeader {
            public string Name;
            public List<SheetColumn> Columns;
        }

        private class SheetColumn {
            public string Name;
            public string Type;
        }
    }
}
