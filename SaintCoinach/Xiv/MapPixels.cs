#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SaintCoinach.Imaging;

namespace SaintCoinach.Xiv;

public sealed record MapPixels(int Width, int Height, byte[] Bgra);
