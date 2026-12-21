// Standalone reader for the vendored XIViewer luadec crate (see LICENSE).
// Input is a binary Lua chunk on stdin. No Lua interpreter is invoked.
use std::io::{self, Read, Write};

fn main() -> Result<(), Box<dyn std::error::Error>> {
    let mut bytes = Vec::new();
    io::stdin().take(16 * 1024 * 1024 + 1).read_to_end(&mut bytes)?;
    if bytes.len() > 16 * 1024 * 1024 { return Err("chunk too large".into()); }
    let chunk = luadec::Chunk::parse(&bytes)?;
    let source = luadec::decompile(&chunk);
    let mut out = io::BufWriter::new(io::stdout().lock());
    writeln!(out, "{} {}", source.functions, source.disassembled)?;
    for line in source.lines { writeln!(out, "{}", line)?; }
    out.flush()?;
    Ok(())
}
