using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxContext
{
	public string GtaRoot { get; set; } = "";

	public bool Lab { get; set; }

	public FxFlags Flags { get; set; } = FxFlags.Current;

	public Action<string, int, string>? Progress { get; set; }

	public Func<FxBloodStep, Task<bool>>? Blood { get; set; }

	public Func<IReadOnlyDictionary<string, string>, Task>? OnWritten { get; set; }

	public bool OldStudioEnabled { get; set; }

	public string? DonorBloodName { get; set; }

	public Func<bool, Task<(string Java, string Jar)?>>? KillSignTools { get; set; }

	public FxAmmoPart? Ammo { get; set; }

	public Func<FxBloodDonor, Task<byte[]?>>? FireDonor { get; set; }

	public FxLampFxPart? LampFx { get; set; }

	public CancellationToken Cancel { get; set; }
}
