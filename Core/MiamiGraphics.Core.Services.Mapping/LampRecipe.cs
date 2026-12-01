using System.Collections.Generic;
using System.Text.Json.Serialization;
using MiamiGraphics.Core.Services.Arena;

namespace MiamiGraphics.Core.Services.Mapping;

public sealed class LampRecipe
{
	[JsonPropertyName("v")]
	public int V { get; set; } = 1;

	[JsonPropertyName("models")]
	public List<string>? Models { get; set; }

	[JsonPropertyName("color")]
	public string? Color { get; set; }

	[JsonPropertyName("intensity")]
	public double Intensity { get; set; } = 1.0;

	[JsonPropertyName("range")]
	public double Range { get; set; } = 1.0;

	[JsonPropertyName("cone")]
	public double Cone { get; set; } = 1.0;

	[JsonPropertyName("beam")]
	public double Beam { get; set; }

	[JsonPropertyName("corona")]
	public double Corona { get; set; } = 1.0;

	[JsonPropertyName("fx")]
	public string? Fx { get; set; }

	[JsonPropertyName("fxScale")]
	public double FxScale { get; set; } = 1.0;

	[JsonPropertyName("model")]
	public LampModel? Model { get; set; }

	[JsonPropertyName("stickers")]
	public List<ArenaSticker>? Stickers { get; set; }

	[JsonPropertyName("groups")]
	public List<string>? Groups { get; set; }

	[JsonPropertyName("groupColors")]
	public Dictionary<string, string?>? GroupColors { get; set; }

	[JsonPropertyName("softness")]
	public double Softness { get; set; } = 1.0;

	[JsonPropertyName("glare")]
	public bool Glare { get; set; } = true;

	[JsonPropertyName("glareSize")]
	public double? GlareSize { get; set; }

	[JsonPropertyName("beamWidth")]
	public double? BeamWidth { get; set; }

	[JsonPropertyName("off")]
	public bool Off { get; set; }

	[JsonPropertyName("hours")]
	public LampHours? Hours { get; set; }

	[JsonPropertyName("flicker")]
	public LampFlicker? Flicker { get; set; }

	[JsonPropertyName("fps")]
	public bool Fps { get; set; }

	[JsonPropertyName("distantOff")]
	public bool DistantOff { get; set; }

	[JsonPropertyName("base")]
	public LampBase? Base { get; set; }

	[JsonPropertyName("particles")]
	public LampParticles? Particles { get; set; }

	[JsonPropertyName("rainbow")]
	public bool Rainbow { get; set; }
}
