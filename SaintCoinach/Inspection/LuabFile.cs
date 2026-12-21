#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SaintCoinach.Inspection;

public sealed record LuaListing(string Source, int Functions, int Disassembled);

public sealed record LuabFile(AssetNode[] Nodes)
{
    public static LuabFile Read(byte[] bytes, System.Threading.CancellationToken token = default)
    {
        if (!bytes.AsSpan().StartsWith("\u001bLua"u8))
            throw new InvalidDataException("Invalid Lua signature");
        return new(Parse(bytes, token));
    }

    // Run the bundled reader out of process. Never execute a path supplied by a chunk.
    public static async Task<LuaListing> DecompileAsync(
        byte[] bytes,
        CancellationToken ct = default
    )
    {
        if (bytes.Length > 16 * 1024 * 1024 || !bytes.AsSpan().StartsWith("\u001bLua"u8))
            throw new InvalidDataException("Invalid or oversized Lua chunk");
        var exe = Path.Combine(AppContext.BaseDirectory, "ScLua.exe");
        if (!OperatingSystem.IsWindows() || !File.Exists(exe))
            throw new NotSupportedException(
                "The bundled Lua reader requires ScLua.exe on Windows x64."
            );
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        token.ThrowIfCancellationRequested();
        using var proc = new Process
        {
            StartInfo = new(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
            },
        };
        proc.Start();
        using var stop = token.Register(() =>
        {
            try
            {
                if (!proc.HasExited)
                    proc.Kill();
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });
        try
        {
            var error = proc.StandardError.ReadToEndAsync(token);
            await proc.StandardInput.BaseStream.WriteAsync(bytes, token);
            proc.StandardInput.Close();
            var counts = (await proc.StandardOutput.ReadLineAsync(token))?.Split(' ');
            var text = new StringBuilder();
            var buffer = new char[8192];
            int n;
            while ((n = await proc.StandardOutput.ReadAsync(buffer.AsMemory(), token)) != 0)
            {
                if (text.Length + n > 16 * 1024 * 1024)
                    throw new InvalidDataException("Lua listing exceeds preview limit");
                text.Append(buffer, 0, n);
            }
            await proc.WaitForExitAsync(token);
            var message = await error;
            if (
                proc.ExitCode != 0
                || counts?.Length != 2
                || !int.TryParse(counts[0], out int functions)
                || !int.TryParse(counts[1], out int disassembled)
            )
                throw new InvalidDataException("Cannot reconstruct Lua. " + message.Trim());
            return new(text.ToString(), functions, disassembled);
        }
        finally
        {
            if (!proc.HasExited)
                timeout.Cancel();
        }
    }

    #region Fields

    // Lua 5.1 binary chunks. Never execute a script while inspecting a client.
    static readonly string[] Opcodes = (
        "MOVE LOADK LOADBOOL LOADNIL GETUPVAL GETGLOBAL GETTABLE SETGLOBAL SETUPVAL SETTABLE NEWTABLE SELF "
        + "ADD SUB MUL DIV MOD POW UNM NOT LEN CONCAT JMP EQ LT LE TEST TESTSET CALL TAILCALL RETURN FORLOOP FORPREP TFORLOOP SETLIST CLOSE CLOSURE VARARG"
    ).Split(' ');

    #endregion

    private readonly record struct BytecodeHeader(
        byte Version,
        byte Format,
        byte Endian,
        byte IntSize,
        byte SizeT,
        byte InstructionSize,
        byte NumberSize,
        byte IntegralNumbers
    )
    {
        public bool Supported =>
            Version == 0x51
            && Format == 0
            && Endian == 1
            && IntSize == 4
            && SizeT is 4 or 8
            && InstructionSize == 4
            && NumberSize == 8
            && IntegralNumbers == 0;
    }

    static AssetNode[] Parse(byte[] bytes, System.Threading.CancellationToken token)
    {
        var buffer = new AssetBuffer(bytes);
        int Size = buffer.Length;
        int At(int offset, int length) => buffer.Check(offset, length);
        byte ReadByte(int offset) => buffer.ReadByte(offset);
        int ReadInt32(int offset) => buffer.ReadInt32(offset);
        uint ReadUInt32(int offset) => buffer.ReadUInt32(offset);
        var header = new BytecodeHeader(
            ReadByte(4),
            ReadByte(5),
            ReadByte(6),
            ReadByte(7),
            ReadByte(8),
            ReadByte(9),
            ReadByte(10),
            ReadByte(11)
        );
        var version = new AssetNode(
            $"Lua bytecode   v{header.Version >> 4}.{header.Version & 15}   format {header.Format}"
        );
        var layout = new AssetNode(
            $"Endian {(header.Endian == 1 ? "LE" : "BE")}   int {header.IntSize}   size_t {header.SizeT}   instruction {header.InstructionSize}   number {header.NumberSize}"
        );
        if (!header.Supported)
            return [version, layout, new("Unsupported bytecode layout")];
        int offset = 12,
            budget = 2_000_000;
        int Word()
        {
            int n = ReadInt32(offset);
            offset += 4;
            return n;
        }
        int Count(int size)
        {
            int n = Word();
            if (n < 0 || n > (Size - offset) / size || (budget -= n) < 0)
                throw new InvalidDataException($"Invalid Lua count at {offset - 4:X}");
            return n;
        }
        string StringValue()
        {
            int length = Word();
            if (header.SizeT == 8 && Word() != 0)
                throw new InvalidDataException("Oversized Lua string");
            if (length == 0)
                return "";
            int start = At(offset, length);
            offset += length;
            if (ReadByte(offset - 1) != 0)
                throw new InvalidDataException("Unterminated Lua string");
            return Encoding.UTF8.GetString(bytes, start, Math.Min(length - 1, 8192))
                + (length > 8193 ? "..." : "");
        }
        AssetNode Function(int depth, int ordinal)
        {
            token.ThrowIfCancellationRequested();
            if (depth > 160)
                throw new InvalidDataException("Lua nesting limit");
            string source = StringValue();
            int first = Word(),
                last = Word();
            int up = ReadByte(offset++),
                args = ReadByte(offset++),
                flags = ReadByte(offset++),
                stack = ReadByte(offset++);
            int count = Count(4),
                code = offset;
            offset += 4 * count;
            var constants = new string[Count(1)];
            for (int i = 0; i < constants.Length; i++)
            {
                int tag = ReadByte(offset++);
                switch (tag)
                {
                    case 0:
                        constants[i] = "nil";
                        break;
                    case 1:
                        constants[i] = ReadByte(offset++) == 0 ? "false" : "true";
                        break;
                    case 3:
                        constants[i] = BitConverter
                            .ToDouble(bytes, At(offset, 8))
                            .ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                        offset += 8;
                        break;
                    case 4:
                        constants[i] = JsonSerializer.Serialize(StringValue());
                        break;
                    default:
                        throw new InvalidDataException($"Lua constant tag {tag} at {offset - 1:X}");
                }
            }
            var children = new AssetNode[Count(40)];
            for (int i = 0; i < children.Length; i++)
                children[i] = Function(depth + 1, i);
            int lines = Count(4),
                lineOffset = offset;
            offset += 4 * lines;
            var locals = new string[Count(12)];
            for (int i = 0; i < locals.Length; i++)
                locals[i] = $"{StringValue()}   [{Word()}..{Word()})";
            var captures = new string[Count(4)];
            for (int i = 0; i < captures.Length; i++)
                captures[i] = StringValue();
            AssetNode Instruction(int i)
            {
                uint word = ReadUInt32(code + i * 4);
                int op = (int)(word & 63),
                    a = (int)(word >> 6 & 255),
                    b = (int)(word >> 23),
                    c = (int)(word >> 14 & 511),
                    bx = (int)(word >> 14);
                string name = op < Opcodes.Length ? Opcodes[op] : $"OP_{op}";
                string operands = op switch
                {
                    1 or 5 or 7 => $"{a} K{bx}   {constants.ElementAtOrDefault(bx)}",
                    36 => $"{a} function #{bx}",
                    22 or 31 or 32 => $"{a}   -> {i + 1 + bx - 131071}",
                    _ => $"{a} {b} {c}",
                };
                string line = i < lines ? $"line {ReadInt32(lineOffset + 4 * i)}" : "";
                return new($"{i:D4}   {line}   {name}   {operands}");
            }
            return new(
                $"Function #{ordinal}   {source}   lines {first}-{last}",
                () =>
                    [
                        new(
                            $"Parameters {args}   vararg flags {flags}   stack {stack}   upvalues {up}"
                        ),
                        new($"Instructions ({count})", () => AssetNode.Pages(count, Instruction)),
                        new(
                            $"Constants ({constants.Length})",
                            () =>
                                AssetNode.Pages(
                                    constants.Length,
                                    i => new($"K{i}   {constants[i]}")
                                )
                        ),
                        new(
                            $"Nested functions ({children.Length})",
                            () => AssetNode.Pages(children.Length, i => children[i])
                        ),
                        new(
                            $"Locals ({locals.Length})",
                            () => AssetNode.Pages(locals.Length, i => new(locals[i]))
                        ),
                        new(
                            $"Upvalue names ({captures.Length})",
                            () => AssetNode.Pages(captures.Length, i => new(captures[i]))
                        ),
                    ]
            );
        }
        var main = Function(0, 0);
        return offset == Size
            ? [version, layout, main]
            : [version, layout, main, new($"Trailing data   {Size - offset} bytes")];
    }
}
