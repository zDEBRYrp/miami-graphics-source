using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services;

public static class TracerChannels
{
	public sealed class Channel
	{
		public string EffectRule { get; init; } = "";

		public string RuLabel { get; init; } = "";

		public IReadOnlyList<string> ParticleRules { get; init; } = Array.Empty<string>();

		public IReadOnlyList<string> ExclusiveParticleRules { get; init; } = Array.Empty<string>();

		public IReadOnlyList<string> Textures { get; init; } = Array.Empty<string>();

		public bool RequiresCustomCore { get; init; }

		public float BaseThickness { get; init; }

		public float BaseLength { get; init; }

		public IReadOnlyList<string> BodyRules => ExclusiveParticleRules.Where((string r) => r.IndexOf("smoke", StringComparison.OrdinalIgnoreCase) < 0).ToList();

		public IReadOnlyList<string> SmokeRules => ExclusiveParticleRules.Where((string r) => r.IndexOf("smoke", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
	}

	public static readonly IReadOnlyList<Channel> All = new Channel[5]
	{
		new Channel
		{
			EffectRule = "bullet_tracer",
			BaseThickness = 0.6f,
			BaseLength = 500f,
			RuLabel = "Обычный",
			ParticleRules = new string[2] { "bullet_tracer", "bullet_tracer_smoke" },
			ExclusiveParticleRules = new string[2] { "bullet_tracer", "bullet_tracer_smoke" },
			Textures = new string[1] { "ptfx_bullet_tracer" }
		},
		new Channel
		{
			EffectRule = "bullet_tracer_mg",
			BaseThickness = 8f,
			BaseLength = 100f,
			RuLabel = "Пулемётный",
			ParticleRules = new string[2] { "bullet_tracer_lazer", "bullet_tracer_lazer_smoke" },
			ExclusiveParticleRules = new string[1] { "bullet_tracer_lazer" },
			Textures = new string[1] { "ptfx_bullet_tracer" }
		},
		new Channel
		{
			EffectRule = "bullet_tracer_railgun",
			BaseThickness = 0.6f,
			BaseLength = 500f,
			RuLabel = "Рельса",
			ParticleRules = new string[3] { "bullet_rg_tracer", "bullet_tracer_rg_smoke", "bullet_tracer_lazer_smoke" },
			ExclusiveParticleRules = new string[2] { "bullet_rg_tracer", "bullet_tracer_rg_smoke" },
			Textures = new string[2] { "ptfx_bullet_tracer_rg", "ptfx_bullet_tacer_heat" }
		},
		new Channel
		{
			EffectRule = "bullet_shotgun_tracer",
			BaseThickness = 0.4f,
			BaseLength = 0.501675f,
			RuLabel = "Дробовик",
			ParticleRules = new string[2] { "bullet_sg_tracer", "bullet_sg_tracer_smoke" },
			ExclusiveParticleRules = new string[2] { "bullet_sg_tracer", "bullet_sg_tracer_smoke" },
			Textures = new string[1] { "ptfx_bullet_tracer" }
		},
		new Channel
		{
			EffectRule = "bullet_tracer_jet",
			BaseThickness = 4f,
			BaseLength = 30f,
			RuLabel = "Реактивный",
			ParticleRules = new string[3] { "bullet_tracer_jet", "bullet_tracer_jet_smoke", "bullet_tracer_jet_heat" },
			ExclusiveParticleRules = new string[3] { "bullet_tracer_jet", "bullet_tracer_jet_smoke", "bullet_tracer_jet_heat" },
			Textures = new string[2] { "ptfx_bullet_tracer", "ptfx_bullet_tacer_heat" }
		}
	};

	public static readonly IReadOnlyList<Channel> CustomCoreSlots = new Channel[2]
	{
		new Channel
		{
			EffectRule = "yampai_h",
			RuLabel = "Свой слот 1",
			RequiresCustomCore = true,
			ParticleRules = new string[1] { "yampai_h" },
			ExclusiveParticleRules = new string[1] { "yampai_h" },
			Textures = new string[1] { "ptfx_yampai_tracer" }
		},
		new Channel
		{
			EffectRule = "yampai_m",
			RuLabel = "Свой слот 2",
			RequiresCustomCore = true,
			ParticleRules = new string[1] { "yampai_m" },
			ExclusiveParticleRules = new string[1] { "yampai_m" },
			Textures = new string[1] { "ptfx_yampai_tracer" }
		}
	};

	public const string SharedShapeTexture = "ptfx_bullet_tracer";

	public static Channel? ByEffectRule(string? effectRule)
	{
		if (!string.IsNullOrWhiteSpace(effectRule))
		{
			return All.Concat(CustomCoreSlots).FirstOrDefault((Channel c) => c.EffectRule.Equals(effectRule, StringComparison.OrdinalIgnoreCase));
		}
		return null;
	}
}
