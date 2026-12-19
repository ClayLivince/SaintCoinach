using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Tharga.Console.Commands.Base;

#pragma warning disable CS1998

namespace SaintCoinach.Cmd.Commands {
    public class RawCommand : AsyncActionCommandBase {
        private readonly CommandContext _context;

        public RawCommand(CommandContext context)
            : base("raw", "Save raw contents of a file.") {
            _context = context;
        }

        public override async Task InvokeAsync(string[] paramList) {
            if (paramList == null)
                return;
            
            try {
                if (_context.Packs.TryGetFile(paramList[0].Trim(), out var file)) {
                    var target = new FileInfo(Path.Combine(_context.GameVersion, file.Path));
                    if (!target.Directory.Exists)
                        target.Directory.Create();

                    var data = file.GetData();
                    File.WriteAllBytes(target.FullName, data);
                } else
                    OutputError("File not found.");
            } catch (Exception e) {
                OutputError(e, true);
            }
        }
    }
}
