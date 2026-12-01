using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxVerifyResult
{
	public bool Passed => Checks.All((FxVerifyCheck c) => c.Ok);

	public List<FxVerifyCheck> Checks { get; } = new List<FxVerifyCheck>();

	public FxVerifyCheck? FirstFailed => Checks.FirstOrDefault((FxVerifyCheck c) => !c.Ok);

	public Dictionary<string, string> BackShas { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
