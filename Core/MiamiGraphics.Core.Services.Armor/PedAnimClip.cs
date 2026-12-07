using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedAnimClip
{
	public string Name { get; set; } = "idle";

	public float[] Times { get; set; } = Array.Empty<float>();

	public SortedDictionary<int, float[]> Rotations { get; } = new SortedDictionary<int, float[]>();

	public SortedDictionary<int, float[]> Translations { get; } = new SortedDictionary<int, float[]>();

	public float Duration
	{
		get
		{
			if (Times.Length == 0)
			{
				return 0f;
			}
			return Times[^1];
		}
	}
}
