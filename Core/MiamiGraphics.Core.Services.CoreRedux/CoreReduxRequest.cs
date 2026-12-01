using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed record CoreReduxRequest(string UpdateRpf, string CleanBase, string KeysDir, string PatchDir, string ReduxId, string? GtaRoot = null, string? KnownSha256Before = null, IReadOnlyList<object>? Features = null);
