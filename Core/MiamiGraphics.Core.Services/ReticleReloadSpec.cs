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
		bool validSegments = Segments is 4 or 6 or 8 or 12;
		return this with
		{
			Kind = ReticleReloadKind.Normalize(Kind),
			Segments = validSegments ? Segments : 0,
			Size = Math.Clamp(ReticleAnimSpec.Fin(Size), 6.0, 80.0),
			Thickness = Math.Clamp(ReticleAnimSpec.Fin(Thickness), 1.0, 10.0),
			TrackOpacity = Math.Clamp(TrackOpacity, 0, 100),
			OffsetY = Math.Clamp(ReticleAnimSpec.Fin(OffsetY), -80.0, 80.0),
			OffsetX = Math.Clamp(ReticleAnimSpec.Fin(OffsetX), -80.0, 80.0),
			Times = Times?.Where(kv => kv.Key.Length > 0 && kv.Key.All(c => char.IsAsciiDigit(c) || c == '-')).ToDictionary(kv => kv.Key, kv => Math.Clamp(kv.Value, 300, 8000))
		};
	}
}
