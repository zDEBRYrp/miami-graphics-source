using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Sky;

public sealed class SkyRainbowSettings
{
	public static readonly string[] Schedules = new string[3] { "evening", "day", "custom" };

	public const double DefaultAzimuth = 40.0;

	[JsonPropertyName("on")]
	public bool On { get; set; }

	[JsonPropertyName("schedule")]
	public string Schedule { get; set; } = "evening";

	[JsonPropertyName("hours")]
	public List<int> Hours { get; set; } = new List<int>();

	[JsonPropertyName("brightness")]
	public double Brightness { get; set; } = 1.0;

	[JsonPropertyName("azimuth")]
	public double Azimuth { get; set; } = 40.0;

	public IReadOnlyList<int> VisibleHours()
	{
		string schedule = Schedule;
		if (!(schedule == "day"))
		{
			if (schedule == "custom" && Hours.Count > 0)
			{
				return Hours;
			}
			return new int[3] { 17, 18, 19 };
		}
		return Enumerable.Range(6, 15).ToList();
	}
}
