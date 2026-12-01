using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxContext
{
	public string GtaRoot { get; init; } = "";

	public bool Lab { get; init; }

	public FxFlags Flags { get; init; } = FxFlags.Current;

	public Action<string, int, string>? Progress { get; init; }

	public Func<FxBloodStep, Task<bool>>? Blood { get; init; }

	public Func<IReadOnlyDictionary<string, string>, Task>? OnWritten { get; init; }

	public bool OldStudioEnabled { get; init; }

	public string? DonorBloodName { get; init; }

	public Func<bool, Task<(string Java, string Jar)?>>? KillSignTools { get; init; }

	public FxAmmoPart? Ammo { get; init; }

	public Func<FxBloodDonor, Task<byte[]?>>? FireDonor { get; init; }

	public FxLampFxPart? LampFx { get; init; }

	public CancellationToken Cancel { get; init; }
}
