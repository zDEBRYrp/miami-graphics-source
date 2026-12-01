using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed record BbProject(int Schema, string Name, BbLook All, IReadOnlyDictionary<string, BbLook> Own, bool DerustFrames = false, BbLook? Banners = null, IReadOnlySet<string>? BannerIds = null);
