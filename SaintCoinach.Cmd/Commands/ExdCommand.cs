using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tharga.Console.Commands.Base;

#pragma warning disable CS1998

namespace SaintCoinach.Cmd.Commands {
    public class ExdCommand : AsyncActionCommandBase {
        private readonly CommandContext _context;

        public ExdCommand(CommandContext context)
            : base("exd", "Export all or selected sheets: exd [json [--lines|--indent|--compact]] [sheet ...].") {
            _context = context;
        }

        public override async Task InvokeAsync(string[] paramList) {
            JsonLayout? layout = null;
            if (paramList.Length > 0 && paramList[0].Equals("json", StringComparison.OrdinalIgnoreCase)) {
                layout = JsonLayout.Lines;
                var sheets = new List<string>();
                foreach (var arg in paramList.Skip(1)) {
                    switch (arg.ToLowerInvariant()) {
                        case "--lines": layout = JsonLayout.Lines; break;
                        case "--indent": layout = JsonLayout.Indent; break;
                        case "--compact": layout = JsonLayout.Compact; break;
                        default:
                            if (arg.StartsWith("-")) {
                                OutputError($"Unknown JSON option {arg}. Use --lines, --indent or --compact.");
                                return;
                            }
                            sheets.Add(arg);
                            break;
                    }
                }
                paramList = sheets.ToArray();
            }
            var extension = layout.HasValue ? ".json" : ".csv";

            IEnumerable<string> filesToExport;

            if (paramList.Length == 0)
                filesToExport = _context.GameData.Reader.AvailableSheets;
            else
                filesToExport = paramList.Select(_ => _context.GameData.Reader.FixName(_));

            var successCount = 0;
            var failCount = 0;
            foreach (var name in filesToExport) {
                var target = new FileInfo(Path.Combine(_context.GameVersion, "exd", name + extension));
                try {
                    var sheet = _context.GameData.Reader.GetHeader(name);

                    if (!target.Directory.Exists)
                        target.Directory.Create();

                    if (layout.HasValue)
                        ExdHelper.SaveAsJson(_context, sheet, target.FullName, layout.Value);
                    else
                        ExdHelper.SaveAsCsv(_context, sheet, Ex.Language.None, target.FullName, false);

                    ++successCount;
                } catch (Exception e) {
                    OutputError($"Export of {name} failed: {e.Message}");
                    ++failCount;
                }
            }
            OutputInformation($"{successCount} files exported, {failCount} failed");
        }
    }
}
