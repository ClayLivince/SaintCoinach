using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using SaintCoinach.Ex;
using Tharga.Console.Commands.Base;

#pragma warning disable CS1998

namespace SaintCoinach.Cmd.Commands
{
    public class AllExdRawCommand : AsyncActionCommandBase
    {
        private readonly CommandContext _context;

        /// <summary>
        /// Setup the command
        /// </summary>
        /// <param name="context"></param>
        public AllExdRawCommand(CommandContext context)
            : base("allrawexd", "Export all data (default), or only specific data files, seperated by spaces; including all languages. No post-processing is applied to values.")
        {
            _context = context;
        }

        /// <summary>
        /// Obtain game sheets from the game data
        /// </summary>
        /// <param name="paramList"></param>
        /// <returns></returns>
        public override async Task InvokeAsync(string[] paramList)
        {
            var versionPath = _context.GameVersion;
            if (paramList.Contains("/UseDefinitionVersion")) {
                versionPath = _context.Game.LayoutSignature(_context.Language);
                paramList = paramList.Where(p => p != "/UseDefinitionVersion").ToArray();
            }
            
            const string CsvFileFormat = "raw-exd-all/{0}{1}.csv";

            IEnumerable<string> filesToExport;

            // Gather files to export, may be split by params.
            if (paramList.Length == 0)
                filesToExport = _context.GameData.Reader.AvailableSheets;
            else
                filesToExport = paramList.Select(_ => _context.GameData.Reader.FixName(_));

            // Action counts
            var successCount = 0;
            var failCount = 0;
            var currentCount = 0;
            var total = filesToExport.Count();

            // Process game files.
            foreach (var name in filesToExport)
            {
                currentCount++;
                var sheet = _context.GameData.Reader.GetHeader(name);

                // Loop through all available languages
                foreach (var lang in _context.GameData.Reader.GetInstalledLanguages(name))
                {
                    var code = lang.GetCode();
                    if (code.Length > 0)
                        code = "." + code;

                    var target = new FileInfo(Path.Combine(versionPath, string.Format(CsvFileFormat, name, code)));

                    try
                    {
                        if (!target.Directory.Exists)
                            target.Directory.Create();

                        // Save
                        OutputInformation($"[{currentCount}/{total}] Processing: {name} - Language: {lang.GetSuffix()}");
                        ExdHelper.SaveAsCsv(_context, sheet, lang, target.FullName, true);
                        ++successCount;
                    }
                    catch (Exception e)
                    {
                        OutputError($"Export of {name} failed: {e.Message}");
                        ++failCount;
                    }
                }
            }
            OutputInformation($"{successCount} files exported, {failCount} failed");
        }
    }
}