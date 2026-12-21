using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;


using SaintCoinach;
using SaintCoinach.Ex;
using SaintCoinach.Xiv;
using Tharga.Console.Commands.Base;

#pragma warning disable CS1998

namespace SaintCoinach.Cmd.Commands {
    public class AllExdCommand : AsyncActionCommandBase {
        private readonly CommandContext _context;

        public AllExdCommand(CommandContext context)
            : base("allexd", "Export all data (default), or only specific data files, seperated by spaces; including all languages.") {
            _context = context;
        }

        public override async Task InvokeAsync(string[] paramList) {
            const string CsvFileFormat = "exd-all/{0}{1}.csv";

            IEnumerable<string> filesToExport;

            if (paramList.Length == 0)
                filesToExport = _context.GameData.Reader.AvailableSheets;
            else
                filesToExport = paramList.Select(_ => _context.GameData.Reader.FixName(_));

            var successCount = 0;
            var failCount = 0;
            foreach (var name in filesToExport) {
                var sheet = _context.GameData.Reader.GetHeader(name);
                foreach(var lang in _context.GameData.Reader.GetInstalledLanguages(name)) {
                    var code = lang.GetCode();
                    if (code.Length > 0)
                        code = "." + code;
                    var target = new FileInfo(Path.Combine(_context.GameVersion, string.Format(CsvFileFormat, name, code)));
                    try {
                        if (!target.Directory.Exists)
                            target.Directory.Create();
                        ExdHelper.SaveAsCsv(_context, sheet, lang, target.FullName, false);
                        ++successCount;
                    } catch (Exception e) {
                        OutputError($"Export of {name} failed: {e.Message}");
                        ++failCount;
                    }
                }
                
            }
            OutputInformation($"{successCount} files exported, {failCount} failed");
        }
    }
}
