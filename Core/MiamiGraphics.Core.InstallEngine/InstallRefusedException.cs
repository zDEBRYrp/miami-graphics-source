using System;

namespace MiamiGraphics.Core.InstallEngine;

public sealed class InstallRefusedException : Exception
{
	public InstallRefusal Refusal { get; }

	public InstallRefusedException(InstallRefusal refusal)
		: base(refusal.Message)
	{
		Refusal = refusal;
	}
}
