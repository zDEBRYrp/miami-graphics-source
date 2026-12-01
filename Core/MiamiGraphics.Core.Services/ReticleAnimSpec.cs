using System;
using System.Linq;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services;

public sealed record ReticleAnimSpec(double FadeMs = 0.0, double AppearMs = 0.0, bool HitPulse = false, double PulseStrength = 35.0, double PulseMs = 250.0, bool HitFlash = false, string? HitColor = "#ff3b3b", string? KillColor = "#ffd22e", double FlashMs = 180.0, string[]? Cycle = null, double CycleMs = 1000.0)
{
	[JsonIgnore]
	public bool CycleOn
	{
		get
		{
			string[] cycle = Cycle;
			if (cycle != null)
			{
				return cycle.Length >= 2;
			}
			return false;
		}
	}

	[JsonIgnore]
	public bool IsActive
	{
		get
		{
			if (!(FadeMs > 0.0) && !(AppearMs > 0.0) && !HitPulse && !HitFlash)
			{
				return CycleOn;
			}
			return true;
		}
	}

	public ReticleAnimSpec Clamped()
	{
		return this with
		{
			FadeMs = Math.Clamp(Fin(FadeMs), 0.0, 2000.0),
			AppearMs = Math.Clamp(Fin(AppearMs), 0.0, 1500.0),
			PulseStrength = Math.Clamp(Fin(PulseStrength), 10.0, 80.0),
			PulseMs = Math.Clamp(Fin(PulseMs), 80.0, 800.0),
			FlashMs = Math.Clamp(Fin(FlashMs), 60.0, 1000.0),
			CycleMs = Math.Clamp(Fin(CycleMs), 200.0, 5000.0),
			Cycle = Cycle?.Take(4).ToArray()
		};
	}

	internal static double Fin(double v)
	{
		if (!double.IsFinite(v))
		{
			return 0.0;
		}
		return v;
	}
}
