using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services;

public sealed record ReticleBuildSpec(bool Dot, double DotSize, double Gap, double Length, double Thickness, double Tilt, bool Outline, double OutlineWidth, int Opacity, int Scale, string ColorMain, string ColorAds, bool Permanent, double HipfireSeconds, bool Ring = false, double RingRadius = 10.0, double RingThickness = 1.5, string? ReloadLook = null, ReticleAnimSpec? Anim = null, ReticleReloadSpec? Reload = null, ReticleShapeSpec? Shape = null, bool HitMarkerOff = false)
{
	[JsonIgnore]
	public ReticleShapeSpec ShapeOrDefault => Shape ?? ReticleShapeSpec.Default;

	[JsonIgnore]
	public int? HideDelayMs
	{
		get
		{
			if (Permanent || !(HipfireSeconds > 0.0))
			{
				return null;
			}
			return (int)Math.Round(HipfireSeconds * 1000.0);
		}
	}

	[JsonIgnore]
	public bool NeedsCoreV2
	{
		get
		{
			ReticleAnimSpec anim = Anim;
			if ((object)anim == null || !anim.IsActive)
			{
				ReticleReloadSpec reload = Reload;
				if (((object)reload == null || !reload.IsActive) && !HitMarkerOff && !HideDelayMs.HasValue)
				{
					return Shape?.IsV2 ?? false;
				}
			}
			return true;
		}
	}

	public JsonElement CoreJson()
	{
		return JsonSerializer.SerializeToElement(this);
	}
}
