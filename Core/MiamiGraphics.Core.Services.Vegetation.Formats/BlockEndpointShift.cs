using System;

namespace MiamiGraphics.Core.Services.Vegetation.Formats;

public delegate bool BlockEndpointShift(in BlockSite site, ReadOnlySpan<byte> colourBlock, out ushort c0, out ushort c1);
