using System;

namespace MiamiGraphics.Core.Services;

public sealed record ReticleShapeSpec(bool ArmTop = true, bool ArmRight = true, bool ArmBottom = true, bool ArmLeft = true, string? DotShape = "circle", int RingSegments = 1, double RingGap = 12.0, double RingRotation = 0.0, bool Corners = false, double CornerSize = 10.0, double CornerLength = 5.0, bool Chevron = false, double ChevronSize = 8.0, double ChevronAngle = 40.0, double ChevronOffset = 4.0, string? Frame = "none", double FrameSize = 10.0, double Rotation = 0.0, string? OutlineColor = null, int? OutlineOpacity = null)
{
	public string DotKind
	{
		get
		{
			if (!string.Equals(DotShape, "square", StringComparison.OrdinalIgnoreCase))
			{
				if (!string.Equals(DotShape, "diamond", StringComparison.OrdinalIgnoreCase))
				{
					return "circle";
				}
				return "diamond";
			}
			return "square";
		}
	}

	public string FrameKind
	{
		get
		{
			if (!string.Equals(Frame, "diamond", StringComparison.OrdinalIgnoreCase))
			{
				if (!string.Equals(Frame, "square", StringComparison.OrdinalIgnoreCase))
				{
					return "none";
				}
				return "square";
			}
			return "diamond";
		}
	}

	public bool HasExtras
	{
		get
		{
			if (!Corners && !Chevron)
			{
				return FrameKind != "none";
			}
			return true;
		}
	}

	public bool IsV2
	{
		get
		{
			if (ArmTop && ArmRight && ArmBottom && ArmLeft && !(DotKind != "circle") && Math.Clamp(RingSegments, 1, 8) <= 1 && !HasExtras && ReticleGeometry.Deg360(Rotation) == 0.0 && OutlineColor == null)
			{
				return OutlineOpacity.HasValue;
			}
			return true;
		}
	}

	public static readonly ReticleShapeSpec Default = new ReticleShapeSpec();

	public ReticleShapeSpec Clamped()
	{
		ReticleShapeSpec reticleShapeSpec = this with
		{
			RingSegments = Math.Clamp(RingSegments, 1, 8),
			RingGap = Math.Clamp(ReticleAnimSpec.Fin(RingGap), 2.0, 60.0),
			RingRotation = ReticleGeometry.Deg360(RingRotation),
			CornerSize = Math.Clamp(ReticleAnimSpec.Fin(CornerSize), 2.0, 40.0),
			CornerLength = Math.Clamp(ReticleAnimSpec.Fin(CornerLength), 1.0, 30.0),
			ChevronSize = Math.Clamp(ReticleAnimSpec.Fin(ChevronSize), 2.0, 30.0),
			ChevronAngle = Math.Clamp(ReticleAnimSpec.Fin(ChevronAngle), 15.0, 75.0),
			ChevronOffset = Math.Clamp(ReticleAnimSpec.Fin(ChevronOffset), -20.0, 40.0),
			FrameSize = Math.Clamp(ReticleAnimSpec.Fin(FrameSize), 3.0, 40.0),
			Rotation = ReticleGeometry.Deg360(Rotation)
		};
		int? outlineOpacity = OutlineOpacity;
		int? outlineOpacity2;
		if (outlineOpacity.HasValue)
		{
			int valueOrDefault = outlineOpacity.GetValueOrDefault();
			outlineOpacity2 = Math.Clamp(valueOrDefault, 0, 100);
		}
		else
		{
			outlineOpacity2 = null;
		}
		reticleShapeSpec = reticleShapeSpec with { OutlineOpacity = outlineOpacity2 };
		return reticleShapeSpec;
	}
}
