using System;

namespace MiamiGraphics.Core.PcDiag;

public sealed record PowerInfo(Guid SchemeGuid, string SchemeName, PowerSchemeKind Kind);
