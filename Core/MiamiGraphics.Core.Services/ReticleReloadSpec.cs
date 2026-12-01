using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services;

public sealed record ReticleReloadSpec(bool Enabled = false, string? Kind = "ring", int Segments = 0, double Size = 22.0, double Thickness = 2.5, string? Color = "#ffffff", int TrackOpacity = 35, double OffsetY = 26.0, double OffsetX = 0.0, bool EndFlash = false, IReadOnlyDictionary<string, int>? Times = null)
{
	[JsonIgnore]
	public bool IsActive => Enabled;

	public ReticleReloadSpec Clamped()
	{
		ReticleReloadSpec reticleReloadSpec = this with
		{
			Kind = ReticleReloadKind.Normalize(Kind)
		};
		ReticleReloadSpec reticleReloadSpec2 = reticleReloadSpec;
		bool flag;
		switch (Segments)
		{
		case 4:
		case 6:
		case 8:
		case 12:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		reticleReloadSpec = reticleReloadSpec with { Segments = (flag ? Segments : 0) };
		reticleReloadSpec = reticleReloadSpec with { Size = Math.Clamp(ReticleAnimSpec.Fin(Size), 6.0, 80.0) };
		reticleReloadSpec = reticleReloadSpec with { Thickness = Math.Clamp(ReticleAnimSpec.Fin(Thickness), 1.0, 10.0) };
		reticleReloadSpec = reticleReloadSpec with { TrackOpacity = Math.Clamp(TrackOpacity, 0, 100) };
		reticleReloadSpec = reticleReloadSpec with { OffsetY = Math.Clamp(ReticleAnimSpec.Fin(OffsetY), -80.0, 80.0) };
		reticleReloadSpec = reticleReloadSpec with { OffsetX = Math.Clamp(ReticleAnimSpec.Fin(OffsetX), -80.0, 80.0) };
		reticleReloadSpec = reticleReloadSpec with { Times = Times?.Where((KeyValuePair<string, int> kv) => kv.Key.Length > 0 && kv.Key.All((char c) => char.IsAsciiDigit(c) || c == '-')).ToDictionary((KeyValuePair<string, int> kv) => kv.Key, (KeyValuePair<string, int> kv) => Math.Clamp(kv.Value, 300, 8000)) };
		return reticleReloadSpec;
	}
}
