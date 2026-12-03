using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.AmbientSounds;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.GunSounds;
using MiamiGraphics.Core.Services.Sky;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class OtherTweaksService
{
	public enum TweakArchive
	{
		Update,
		Update2
	}

	public sealed class Tweak
	{
		public required string Id { get; init; }

		public required TweakArchive Archive { get; init; }

		public required IReadOnlyList<string> Paths { get; init; }

		public string PayloadVersion { get; init; } = "v1";

		public Func<string, byte[], bool?>? Effect { get; init; }

		public bool EffectInAll { get; init; } = true;

		public Func<string, byte[], byte[]?, byte[]>? Patch { get; init; }

		public bool PatchNeedsPayload { get; init; }

		public Func<string, byte[], byte[]?, byte[]?>? Unpatch { get; init; }

		public IReadOnlyDictionary<string, string[]>? KnownEffectSha { get; init; }

		public IReadOnlyDictionary<string, string[]>? VanillaSha { get; init; }

		public IReadOnlyDictionary<string, string[]>? ForeignCompanions { get; init; }

		public Func<Func<string, byte[]?>, IReadOnlyList<string>>? ExtraPaths { get; init; }

		public Func<string, byte[], bool>? VanillaLike { get; init; }

		public Func<string, byte[], byte[], bool>? VanillaExcept { get; init; }

		public IReadOnlyList<string>? Levels { get; init; }

		public Func<string, byte[], string?, byte[]>? LevelPatch { get; init; }

		public Func<string, byte[], byte[]?, string?, byte[]>? LevelPatchFrom { get; init; }

		public Func<string, byte[], string?>? LevelOf { get; init; }

		public string? DefaultLevel { get; init; }

		public bool VanillaInCommon { get; init; }

		public IReadOnlyList<string>? NotInVanilla { get; init; }

		public bool SkipMissing { get; init; }

		public string? With { get; init; }

		public Func<string, byte[], byte[], bool?>? EffectVs { get; init; }

		public bool FromVanilla { get; init; }

		public bool RebaseOnRewrite { get; init; }

		public bool NeedsPayload
		{
			get
			{
				if (Patch != null || FromVanilla)
				{
					return PatchNeedsPayload;
				}
				return true;
			}
		}

		public bool HasEffect
		{
			get
			{
				if (Effect == null)
				{
					return EffectVs != null;
				}
				return true;
			}
		}

		public bool IsExtra(string path)
		{
			return !Paths.Contains(path, StringComparer.OrdinalIgnoreCase);
		}

		public bool IsNotInVanilla(string path)
		{
			return NotInVanilla?.Contains(path, StringComparer.OrdinalIgnoreCase) ?? false;
		}
	}

	private sealed class State
	{
		public Dictionary<string, string>? Ours { get; set; }

		public Dictionary<string, string>? Base { get; set; }

		public DateTime? AppliedAt { get; set; }

		public string? Level { get; set; }
	}

	public sealed record OursCheck(List<Tweak> Ours, List<Tweak> Forgotten, string? Unread);

	public sealed record Probe(string Id, string State, bool Present, string? Detail, bool Ours, bool VanillaKnown, IReadOnlyList<string> Changed, bool ReduxOwned, bool Readable = true)
	{
		public string? Level { get; init; }
	}

	private sealed class Prepared
	{
		public required string ArchivePath;

		public required Tweak T;

		public required string StateRoot;

		public required State State;

		public required string? Level;

		public required Dictionary<string, byte[]?> Bases;

		public required List<string> Paths;

		public required List<KeyValuePair<string, byte[]>> Write;

		public required bool IsOurs;

		public required bool AlreadyThere;

		public required List<KeyValuePair<string, byte[]>> ToWrite;

		public void KeepBase()
		{
			if (!IsOurs)
			{
				if (AlreadyThere)
				{
					State.Base = null;
					DropBase(StateRoot, T);
				}
				else
				{
					SaveBase(StateRoot, T, State, Bases, Paths);
				}
			}
		}

		public void Finish()
		{
			State.Ours = Write.ToDictionary((KeyValuePair<string, byte[]> kv) => kv.Key, (KeyValuePair<string, byte[]> kv) => Sha(kv.Value), StringComparer.OrdinalIgnoreCase);
			State.AppliedAt = DateTime.UtcNow;
			State.Level = ((T.Levels != null) ? Level : null);
			WriteState(StateRoot, T, State);
			if (!AlreadyThere)
			{
				AdoptSiblings(ArchivePath, T, StateRoot);
			}
		}
	}

	public sealed record TweakPlan(IReadOnlyList<KeyValuePair<string, byte[]>> Write, Action Commit);

	public const string StateOff = "off";

	public const string StateOn = "on";

	public const string StateRedux = "redux";

	public const string StateForeign = "foreign";

	private const string DoorTuningPath = "x64/levels/gta5/doortuning.ymt";

	public static readonly Tweak Gates = new Tweak
	{
		Id = "gates",
		Archive = TweakArchive.Update,
		Paths = new string[1] { "x64/levels/gta5/doortuning.ymt" },
		Effect = OtherTweaksRules.GatesEffect,
		Patch = (string p, byte[] live, byte[]? payload) => GatesPrimary.Patch(p, live, payload) ?? OtherTweaksRules.GatesPatch(p, live, payload),
		Unpatch = (string p, byte[] live, byte[]? reference) => GatesPrimary.Unpatch(p, live, reference, OtherTweaksRules.GatesUnpatch),
		PatchNeedsPayload = true,
		KnownEffectSha = Shas(("x64/levels/gta5/doortuning.ymt", new string[2] { "aacce7471fafb24f256584d91915a50d433f6b6177582608570dc08efe293517", "fabab93179777c1c606ee3fbef840faf66c197ed8796929653872c7e752c05a1" }))
	};

	private const string AudioCategoriesPath = "x64/audio/config/categories.dat22.rel";

	public static readonly Tweak Blizzard = new Tweak
	{
		Id = "blizzard",
		Archive = TweakArchive.Update,
		Paths = new string[1] { "x64/audio/config/categories.dat22.rel" },
		Effect = OtherTweaksRules.BlizzardEffect,
		Patch = OtherTweaksRules.BlizzardPatch,
		Unpatch = OtherTweaksRules.BlizzardUnpatch,
		VanillaExcept = OtherTweaksRules.CategoriesVanillaExcept("blizzard"),
		KnownEffectSha = Shas(("x64/audio/config/categories.dat22.rel", new string[3] { "18bbef158700add59f1a7b43058e4089e7ec59279c9497a1a7f5e8516790749b", "2cbb8874b002e53cefdeb2e02acabc27054c6858efd8bf9d53225818ca864771", "35e531fa8fa33b9001291028a201e91fca6d21bede47ccdf1dc73a48499a532f" })),
		ForeignCompanions = Shas(("x64/audio/config/audioconfig.dat4.rel", new string[1] { "66961280e1532330b0802e4700ad7412e105f123eb2962023298e0dda2744b89" }), ("x64/audio/config/curves.dat16.rel", new string[1] { "878499c52470a296e9e04daf660c49ddf7a2c09946641b2ea348c5d999ac3c27" }), ("x64/audio/config/dlc_gtao_game.dat151.rel", new string[1] { "43f1679a3e086b2ed7e39cecc2093946bc06decdfc88d5fadac82ebf25234650" }), ("x64/audio/config/dlc_gtao_mix.dat15.rel", new string[1] { "81b8eb811297823f6834ffbef5246d1ebd107db1962b2d29c68e4579fa11df5a" }), ("x64/audio/config/dlc_gtao_sounds.dat54.rel", new string[1] { "62019f244224c589a95079cefdc3da6f2010eb5b85e291a6efdac6e48f82a384" }), ("x64/audio/config/dlc_gtao_speech.dat4.rel", new string[1] { "35e909583cf138204468746f9d847c4807773bf5e361a250b6a944a69c3a9ff7" }), ("x64/audio/config/dynamix.dat15.rel", new string[1] { "372a88f3003a91f673d5cf80cb60f9054de258b3b616071e5270d652e22d0093" }), ("x64/audio/config/game.dat151.rel", new string[1] { "2b8be7a57bea2ce983637fe9ae87c5b4ea97ac63cfe5a3cc5471a95c10dc61a7" }), ("x64/audio/config/optamp.dat10.rel", new string[1] { "cc5af3569f73ba99e7cec64d2b4e306f4eac0250ccaeb8663b58221472602221" }), ("x64/audio/config/sounds.dat54.rel", new string[1] { "41f9c965d465b81a3fe787d9e7a53a1f0bc12e1f0eeb5d602e0f22995d694269" }), ("x64/audio/config/sp_sounds.dat54.rel", new string[1] { "dc4c434b01de8df396965ff3683996541e5e3bebce4fd57a9b39e5c571d1aab7" }), ("x64/audio/config/speech2.dat4.rel", new string[1] { "3664ec1cbc2e205ad69b99b48fa455fad89bc0195ff10766b9da19fc1de60635" }))
	};

	public static readonly Tweak Ambience = new Tweak
	{
		Id = "ambience",
		Archive = TweakArchive.Update,
		Paths = new string[3] { "x64/audio/config/categories.dat22.rel", "x64/audio/config/game.dat151.rel", "x64/audio/config/sounds.dat54.rel" },
		Effect = OtherTweaksRules.AmbienceEffect,
		Patch = OtherTweaksRules.AmbiencePatch,
		Unpatch = OtherTweaksRules.AmbienceUnpatch,
		VanillaExcept = OtherTweaksRules.AmbienceVanillaExcept
	};

	private const string GameDat151Path = "x64/audio/config/game.dat151.rel";

	public static readonly Tweak Collisions = new Tweak
	{
		Id = "collisions",
		Archive = TweakArchive.Update,
		Paths = new string[2] { "x64/audio/config/categories.dat22.rel", "x64/audio/config/sounds.dat54.rel" },
		Effect = (string p, byte[] b) => (!OtherTweaksRules.IsSoundsDat54(p)) ? OtherTweaksRules.CollisionsEffect(p, b) : OtherTweaksRules.CollisionSoundsEffect(b),
		Patch = (string p, byte[] live, byte[]? _) => (!OtherTweaksRules.IsSoundsDat54(p)) ? OtherTweaksRules.CollisionsPatch(p, live, null) : OtherTweaksRules.CollisionSoundsPatchFrom(p, live, null, null),
		LevelPatch = (string p, byte[] live, string? level) => (!OtherTweaksRules.IsSoundsDat54(p)) ? OtherTweaksRules.CollisionsPatch(p, live, level) : OtherTweaksRules.CollisionSoundsPatchFrom(p, live, null, level),
		LevelPatchFrom = (string p, byte[] live, byte[]? reference, string? level) => (!OtherTweaksRules.IsSoundsDat54(p)) ? OtherTweaksRules.CollisionsPatchFrom(p, live, reference, level) : OtherTweaksRules.CollisionSoundsPatchFrom(p, live, reference, level),
		LevelOf = OtherTweaksRules.CollisionsLevel,
		Levels = OtherTweaksRules.CollisionLevels.Select(((string Id, short Volume) l) => l.Id).ToArray(),
		Unpatch = (string p, byte[] live, byte[]? reference) => (!OtherTweaksRules.IsSoundsDat54(p)) ? OtherTweaksRules.CollisionsUnpatch(p, live, reference) : OtherTweaksRules.CollisionSoundsUnpatch(live, reference),
		VanillaExcept = (string p, byte[] live, byte[] vanilla) => (!OtherTweaksRules.IsSoundsDat54(p)) ? OtherTweaksRules.CategoriesVanillaExcept("collisions")(p, live, vanilla) : AmbientMixRules.SoundsVanillaExcept(live, vanilla, HitSounds.SameExceptHits)
	};

	private const string SoundsDat54Path = "x64/audio/config/sounds.dat54.rel";

	private static readonly string[] SnowShaderPaths = new string[9] { "common/shaders/win32_40_final/deferred_lighting.fxc", "common/shaders/win32_40_final/deferred_lightingms.fxc", "common/shaders/win32_40_final/deferred_lightingms0.fxc", "common/shaders/win32_40_lq_final/deferred_lighting.fxc", "common/shaders/win32_40_lq_final/deferred_lightingms.fxc", "common/shaders/win32_40_lq_final/deferred_lightingms0.fxc", "common/shaders/win32_nvstereo_final/deferred_lighting.fxc", "common/shaders/win32_nvstereo_final/deferred_lightingms.fxc", "common/shaders/win32_nvstereo_final/deferred_lightingms0.fxc" };

	public static readonly Tweak Snow = new Tweak
	{
		Id = "snow",
		Archive = TweakArchive.Update2,
		Paths = SnowShaderPaths,
		Effect = OtherTweaksRules.SnowEffect,
		Patch = OtherTweaksRules.SnowPatch,
		Unpatch = OtherTweaksRules.SnowUnpatch,
		VanillaLike = OtherTweaksRules.SnowVanillaLike,
		PatchNeedsPayload = true,
		KnownEffectSha = Shas((SnowShaderPaths[0], new string[1] { "5b24d3c9a3b15d243b0dffdeed9437ee050b68dfbb7149d1a01b57bea0251241" }), (SnowShaderPaths[1], new string[1] { "fe14609bb08553bf4390ec78961da7b4117eb472924d6da52c9f1528eb746bd1" }), (SnowShaderPaths[2], new string[1] { "1c9944a065f7bbcb1efabb0f2ee7bae7a267c418727d735c703148ff0d539800" }), (SnowShaderPaths[3], new string[2] { "53965665b4b5009b823b94fccbe582e986829e8927c0235809c126e36d3d0e88", "5b24d3c9a3b15d243b0dffdeed9437ee050b68dfbb7149d1a01b57bea0251241" }), (SnowShaderPaths[4], new string[2] { "d2548e868bf848dabd381f3e3fd3b008a23bf2c5e99ca2c280ce16bfe6c25f9b", "fe14609bb08553bf4390ec78961da7b4117eb472924d6da52c9f1528eb746bd1" }), (SnowShaderPaths[5], new string[2] { "19d7db108f244f1c56dd8cde960aaff11a006d1fc6c934c772712c8e74892068", "1c9944a065f7bbcb1efabb0f2ee7bae7a267c418727d735c703148ff0d539800" }), (SnowShaderPaths[6], new string[2] { "ea1d4da467db978b76882ee0a7866229601bcfdcc1339eac4963aef979618078", "5b24d3c9a3b15d243b0dffdeed9437ee050b68dfbb7149d1a01b57bea0251241" }), (SnowShaderPaths[7], new string[2] { "8c56e1d4c4407eae7db3012bbf55f3456400a00885fdeeb001c45681703e7353", "fe14609bb08553bf4390ec78961da7b4117eb472924d6da52c9f1528eb746bd1" }), (SnowShaderPaths[8], new string[2] { "88e6788c448a74d6c76e8bef93eb2fa021641dd7397b5a8752384f3e6a06ee74", "1c9944a065f7bbcb1efabb0f2ee7bae7a267c418727d735c703148ff0d539800" })),
		VanillaSha = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
		{
			[SnowShaderPaths[0]] = new string[1] { "d92fac84ab10bfe511120714422ba71995127ebfb171b9075ab585498eacbf02" },
			[SnowShaderPaths[1]] = new string[1] { "911c3899533f53a7d66ba31630fd08e88528a977f8adc42157dbb52456caf64a" },
			[SnowShaderPaths[2]] = new string[1] { "3e13c4a73bfccd4dbf58ad4c20c934af31c5f3e7c0b568b7a7e57c9d3397f6b4" },
			[SnowShaderPaths[3]] = new string[1] { "5e7d000ec554b71bf32c410fdc5b486ab891cca567a1842f550cd3e67da08960" },
			[SnowShaderPaths[4]] = new string[1] { "9ca484004032084234ffde09395012e01fa130e3da4b25bbf3fa39c1a7e82a87" },
			[SnowShaderPaths[5]] = new string[1] { "35adb18f2b108993dea18f0e38de229191a9271f906060ae304bf20693314193" },
			[SnowShaderPaths[6]] = new string[1] { "141164353ae74ba99273319e64beb3ff3bf337802791498bf3e5c7e3db84ef18" },
			[SnowShaderPaths[7]] = new string[1] { "d61a55312e0f55d8bd0b7dfe43d5433f2719b456ad0d16227733c4060e89ad6d" },
			[SnowShaderPaths[8]] = new string[1] { "86773643e6ee8edccefe31331e312f22967d0a7ecbc899c134c5bf0f3019fabf" }
		}
	};

	private const string WheelFxPath = "common/data/effects/wheelfx.dat";

	public static readonly Tweak WheelSmoke = new Tweak
	{
		Id = "wheelsmoke",
		Archive = TweakArchive.Update,
		Paths = new string[1] { "common/data/effects/wheelfx.dat" },
		Effect = OtherTweaksRules.WheelSmokeEffect,
		Patch = OtherTweaksRules.WheelSmokePatch,
		Unpatch = OtherTweaksRules.WheelSmokeUnpatch,
		KnownEffectSha = Shas(("common/data/effects/wheelfx.dat", new string[3] { "d16beb516a084c70b786a8d1e686b878f7a2a77b9e2620b82e9af75d9205cde4", "6b321cafe6e326fa700e37292114697b5e59602d90cd8c112543ba1297a6ac80", "1b76a2c4cae7e9e4185cc894f0394168256fe85d3738cbf910a9a048724b369b" }))
	};

	public const string WeatherXmlPath = "common/data/levels/gta5/weather.xml";

	public static readonly Tweak Thunder = new Tweak
	{
		Id = "thunder",
		Archive = TweakArchive.Update,
		Paths = new string[2] { "common/data/levels/gta5/weather.xml", "x64/audio/config/categories.dat22.rel" },
		ExtraPaths = (Func<string, byte[]?> read) => OtherTweaksRules.WeatherFiles(read("content.xml")),
		Effect = OtherTweaksRules.ThunderEffect,
		Patch = OtherTweaksRules.ThunderPatch,
		Unpatch = OtherTweaksRules.ThunderUnpatch,
		VanillaExcept = OtherTweaksRules.ThunderAnyVanillaExcept,
		KnownEffectSha = Shas(("common/data/levels/gta5/weather.xml", new string[2] { "2b0ba80378f6661f21031a443498c44880c3fc270f4146ddbdc52bde7e0df83a", "f1e8874f4743745a02847963ac00ef0ac76b9c56e1dd8c09014f8ad6e2990492" }))
	};

	private static readonly string[] DayNightPaths = TimecycleEditApplier.VanillaWeathers.Select((string w) => "common/data/timecycle/" + w + ".xml").Append("common/data/cloudkeyframes.xml").ToArray();

	public static readonly Tweak RainSky = new Tweak
	{
		Id = "rainsky",
		Archive = TweakArchive.Update,
		Paths = OtherTweaksRules.RainSkyWeathers.Select((string w) => "common/data/timecycle/" + w + ".xml").ToArray(),
		EffectVs = OtherTweaksRules.RainSkyEffect,
		FromVanilla = true,
		Unpatch = OtherTweaksRules.RainSkyUnpatch
	};

	public static readonly Tweak AlwaysDay = new Tweak
	{
		Id = "alwaysday",
		Archive = TweakArchive.Update,
		Paths = DayNightPaths,
		SkipMissing = true,
		ExtraPaths = DayNightExtra,
		Effect = OtherTweaksRules.DayNightEffect,
		Patch = OtherTweaksRules.DayNightPatch(5, 12.0)
	};

	public static readonly Tweak AlwaysNight = new Tweak
	{
		Id = "alwaysnight",
		Archive = TweakArchive.Update,
		Paths = DayNightPaths,
		SkipMissing = true,
		ExtraPaths = DayNightExtra,
		Effect = OtherTweaksRules.DayNightEffect,
		Patch = OtherTweaksRules.DayNightPatch(0, 0.0, OtherTweaksRules.NightZeroVars)
	};

	public const string WaterXmlPath = "common/data/levels/gta5/water.xml";

	public static readonly Tweak Water = new Tweak
	{
		Id = "water",
		Archive = TweakArchive.Update,
		Paths = new string[1] { "common/data/levels/gta5/water.xml" },
		Effect = OtherTweaksRules.WaterEffect,
		Patch = (string p, byte[] live, byte[]? _) => OtherTweaksRules.WaterPatch(p, live, null),
		LevelPatch = OtherTweaksRules.WaterPatch,
		LevelOf = OtherTweaksRules.WaterLevelOf,
		Levels = OtherTweaksRules.WaterLevels.Select(((string Id, int Alpha) l) => l.Id).ToArray(),
		DefaultLevel = "clear",
		Unpatch = OtherTweaksRules.WaterUnpatch,
		VanillaInCommon = true
	};

	public static readonly Tweak Puddles = new Tweak
	{
		Id = "puddles",
		Archive = TweakArchive.Update2,
		Paths = SnowShaderPaths,
		Effect = OtherTweaksRules.PuddlesEffect,
		Patch = OtherTweaksRules.PuddlesPatch,
		Unpatch = OtherTweaksRules.PuddlesUnpatch,
		VanillaLike = OtherTweaksRules.PuddlesVanillaLike,
		VanillaSha = Snow.VanillaSha
	};

	public static readonly Tweak NoRain = new Tweak
	{
		Id = "norain",
		Archive = TweakArchive.Update,
		Paths = new string[2] { "common/data/levels/gta5/weather.xml", "x64/audio/config/categories.dat22.rel" },
		ExtraPaths = (Func<string, byte[]?> read) => OtherTweaksRules.WeatherFiles(read("content.xml")),
		Effect = OtherTweaksRules.NoRainEffect,
		Patch = OtherTweaksRules.NoRainPatch,
		Unpatch = OtherTweaksRules.NoRainUnpatch,
		VanillaExcept = OtherTweaksRules.NoRainVanillaExcept,
		With = Puddles.Id
	};

	public static readonly Tweak NoPuddles = new Tweak
	{
		Id = "nopuddles",
		Archive = TweakArchive.Update,
		Paths = new string[1] { "common/data/levels/gta5/weather.xml" },
		ExtraPaths = (Func<string, byte[]?> read) => OtherTweaksRules.WeatherFiles(read("content.xml")),
		Effect = OtherTweaksRules.NoPuddlesEffect,
		Patch = OtherTweaksRules.NoPuddlesPatch,
		Unpatch = OtherTweaksRules.NoPuddlesUnpatch,
		VanillaExcept = OtherTweaksRules.NoPuddlesVanillaExcept,
		With = Puddles.Id
	};

	public static readonly Tweak ExplosionShake = new Tweak
	{
		Id = "explshake",
		Archive = TweakArchive.Update,
		Paths = new string[1] { "x64/data/metadata/explosion.ymt" },
		Effect = OtherTweaksRules.ExplosionShakeEffect,
		Patch = OtherTweaksRules.ExplosionShakePatch,
		Unpatch = OtherTweaksRules.ExplosionShakeUnpatch,
		KnownEffectSha = Shas(("x64/data/metadata/explosion.ymt", new string[4] { "123795cfcf086ff5e68c7a5fa59237e6d0655ec211c7a5c813c7e84333752ec2", "1c4679486d04f6bfa9b70653a89a861967083c7861e324bfca9c4728afce7954", "1dc602665b954b9e43c7798e0cab6ecf4d2c547e8c6615f86b2542bc1e867042", "446f84ab4495867a73ed659805d2cef60e1b00bdb85ba6ea2bd13584c1b4cab3" }))
	};

	public static readonly Tweak NoBlood = new Tweak
	{
		Id = "noblood",
		Archive = TweakArchive.Update,
		Paths = new string[2] { "x64/textures/peddamagedecals.ytd", "common/data/effects/decals.dat" },
		NotInVanilla = new string[1] { "x64/textures/peddamagedecals.ytd" },
		Effect = OtherTweaksRules.NoBloodEffect,
		Patch = OtherTweaksRules.NoBloodPatch,
		Unpatch = OtherTweaksRules.NoBloodUnpatch,
		KnownEffectSha = Shas(("x64/textures/peddamagedecals.ytd", new string[3] { "e92613bf5df4a0f519a034b131bbd121a31e0a7f0d3d347353317381c451332d", "957457047a1ce3cfad2e6a9e6062f24e9ca6671061d20e433cc19a2549be4112", "b9d68486dfa9887199bfa0bf4661e3a672144db6756c9b416f1ce57b7cf2303f" }))
	};

	public static readonly Tweak NoStockMods = new Tweak
	{
		Id = "nomods",
		Archive = TweakArchive.Update,
		Paths = OtherTweaksRules.StockModsPaths,
		SkipMissing = true,
		Effect = OtherTweaksRules.StockModsEffect,
		Patch = OtherTweaksRules.StockModsPatch,
		Unpatch = OtherTweaksRules.StockModsUnpatch,
		RebaseOnRewrite = true
	};

	public static readonly IReadOnlyList<Tweak> All = new Tweak[17]
	{
		Gates, Blizzard, Snow, WheelSmoke, Thunder, Ambience, Collisions, RainSky, AlwaysDay, AlwaysNight,
		NoStockMods, Water, NoRain, NoPuddles, Puddles, ExplosionShake, NoBlood
	};

	internal static Func<FileInfo?> CleanUpdateCopyOverride = () => (FileInfo?)null;

	internal static Func<FileInfo?> CommonRpfOverride = () => (FileInfo?)null;

	internal static Func<string, IReadOnlyList<KeyValuePair<string, byte[]>>, bool> Writer = (string archive, IReadOnlyList<KeyValuePair<string, byte[]>> files) => PatchCustomizationSupport.ReplaceFilesInLiveArchive(archive, files, out int appliedCount, out List<string> _, addMissingPlainPaths: true) && appliedCount == files.Count;

	internal static Func<string, IReadOnlyList<string>, bool> Deleter = DeleteFromLiveArchive;

	private static Dictionary<string, string[]> Shas(params (string Path, string[] Sha)[] rows)
	{
		return rows.ToDictionary(((string Path, string[] Sha) r) => r.Path, ((string Path, string[] Sha) r) => r.Sha, StringComparer.OrdinalIgnoreCase);
	}

	private static IReadOnlyList<string> DayNightExtra(Func<string, byte[]?> read)
	{
		return OtherTweaksRules.TimecycleFiles(read);
	}

	public static Tweak? ExclusiveWith(Tweak t)
	{
		if (t != AlwaysDay)
		{
			if (t != AlwaysNight)
			{
				if (t != NoRain)
				{
					if (t != NoPuddles)
					{
						return null;
					}
					return NoRain;
				}
				return NoPuddles;
			}
			return AlwaysDay;
		}
		return AlwaysNight;
	}

	public static IEnumerable<Tweak> OwnersOf(Tweak companion)
	{
		return All.Where((Tweak t) => string.Equals(t.With, companion.Id, StringComparison.OrdinalIgnoreCase));
	}

	public static Tweak? Find(string? id)
	{
		return All.FirstOrDefault((Tweak t) => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
	}

	public static string ArchiveFileName(TweakArchive a)
	{
		if (a != TweakArchive.Update2)
		{
			return "update.rpf";
		}
		return "update2.rpf";
	}

	public static string ArchivePath(string gtaRoot, TweakArchive a)
	{
		return Path.Combine(gtaRoot, "update", ArchiveFileName(a));
	}

	public static string PayloadFile(string additionalsRoot, Tweak t, string path)
	{
		return Path.Combine(new string[4] { additionalsRoot, "other_tweaks", t.Id, t.PayloadVersion }.Concat(path.Split('/', StringSplitOptions.RemoveEmptyEntries)).ToArray());
	}

	public static string PayloadR2Key(Tweak t, string path)
	{
		return $"environment/misc/other_tweaks/{t.Id}/{t.PayloadVersion}/{path}";
	}

	public static IEnumerable<string> StateFiles(string stateRoot)
	{
		return All.Select((Tweak t) => Path.Combine(stateRoot, t.Id, "state.json"));
	}

	private static string TweakDir(string stateRoot, Tweak t)
	{
		return Path.Combine(stateRoot, t.Id);
	}

	private static State ReadState(string stateRoot, Tweak t)
	{
		try
		{
			State state = AtomicFile.ReadJson<State>(Path.Combine(TweakDir(stateRoot, t), "state.json"));
			if (state != null)
			{
				return state;
			}
		}
		catch
		{
		}
		return new State();
	}

	private static void WriteState(string stateRoot, Tweak t, State s)
	{
		string text = TweakDir(stateRoot, t);
		Directory.CreateDirectory(text);
		AtomicFile.WriteAllText(Path.Combine(text, "state.json"), JsonSerializer.Serialize(s));
	}

	private static void Forget(string stateRoot, Tweak t)
	{
		try
		{
			string path = Path.Combine(TweakDir(stateRoot, t), "base");
			if (Directory.Exists(path))
			{
				Directory.Delete(path, recursive: true);
			}
		}
		catch
		{
		}
		try
		{
			WriteState(stateRoot, t, new State());
		}
		catch
		{
		}
	}

	public static bool HasOurState(string stateRoot, Tweak t)
	{
		Dictionary<string, string> ours = ReadState(stateRoot, t).Ours;
		if (ours != null)
		{
			return ours.Count > 0;
		}
		return false;
	}

	public static List<Tweak> OursIn(string stateRoot, TweakArchive archive)
	{
		return All.Where((Tweak t) => t.Archive == archive && HasOurState(stateRoot, t)).ToList();
	}

	public static Dictionary<string, string> OurFiles(string stateRoot, TweakArchive archive)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (Tweak item in OursIn(stateRoot, archive))
		{
			IEnumerable<string> enumerable = ReadState(stateRoot, item).Ours?.Keys;
			foreach (string item2 in enumerable ?? Enumerable.Empty<string>())
			{
				dictionary.TryAdd(item2.Replace('\\', '/').TrimStart('/'), item.Id);
			}
		}
		return dictionary;
	}

	public static List<Tweak> OursInArchive(string archivePath, TweakArchive archive, string stateRoot)
	{
		return (from t in OursIn(stateRoot, archive)
			where t.RebaseOnRewrite || StillOurs(archivePath, t, stateRoot)
			select t).ToList();
	}

	public static List<Tweak> ForgetGone(string archivePath, TweakArchive archive, string stateRoot)
	{
		List<Tweak> list = new List<Tweak>();
		foreach (Tweak item in OursIn(stateRoot, archive))
		{
			if (item.RebaseOnRewrite)
			{
				continue;
			}
			try
			{
				if (StillOurs(archivePath, item, stateRoot))
				{
					continue;
				}
			}
			catch
			{
				continue;
			}
			Forget(stateRoot, item);
			list.Add(item);
		}
		return list;
	}

	public static OursCheck VerifyOursIn(string archivePath, TweakArchive archive, string stateRoot, bool forget = true)
	{
		List<Tweak> list = new List<Tweak>();
		List<Tweak> list2 = new List<Tweak>();
		string text = null;
		foreach (Tweak item in OursIn(stateRoot, archive))
		{
			if (item.RebaseOnRewrite)
			{
				list.Add(item);
				continue;
			}
			bool flag;
			try
			{
				flag = StillOurs(archivePath, item, stateRoot);
			}
			catch (Exception ex)
			{
				if (text == null)
				{
					text = ex.GetType().Name + ": " + ex.Message;
				}
				list.Add(item);
				continue;
			}
			if (flag)
			{
				list.Add(item);
				continue;
			}
			if (forget)
			{
				Forget(stateRoot, item);
			}
			list2.Add(item);
		}
		return new OursCheck(list, list2, text);
	}

	private static bool StillOurs(string archivePath, Tweak t, string stateRoot)
	{
		var (live, paths) = ReadTweak(archivePath, t);
		return IsOurs(ReadState(stateRoot, t), paths, live);
	}

	public static (string? OursId, byte[]? Base) DayNightBase(string stateRoot, string path, byte[]? live)
	{
		if (live == null)
		{
			return (OursId: null, Base: null);
		}
		string text = Sha(live);
		Tweak[] array = new Tweak[2] { AlwaysDay, AlwaysNight };
		foreach (Tweak tweak in array)
		{
			State state = ReadState(stateRoot, tweak);
			if (state.Ours != null && state.Ours.TryGetValue(path, out string value) && !(value != text))
			{
				return (OursId: tweak.Id, Base: BaseBytes(stateRoot, tweak, state, path));
			}
		}
		return (OursId: null, Base: null);
	}

	public static bool DayNightFlat(string path, byte[] bytes)
	{
		return OtherTweaksRules.DayNightEffect(path, bytes) == true;
	}

	public static string? SavedLevel(string stateRoot, Tweak t)
	{
		return ReadState(stateRoot, t).Level;
	}

	internal static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	private static string Flat(string path)
	{
		return path.Replace('\\', '/').Trim('/').Replace("/", "__");
	}

	private static string Leaf(string path)
	{
		int num = path.LastIndexOf('/') + 1;
		return path.Substring(num, path.Length - num);
	}

	public static Dictionary<string, byte[]?> ReadFiles(string archivePath, IReadOnlyList<string> paths)
	{
		using FileStream stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		using IArchive archive = RageArchiveWrapper7.Open(stream, Path.GetFileName(archivePath), leaveOpen: true);
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (string path in paths)
		{
			dictionary[path] = ReadOne(archive.Root, path);
		}
		return dictionary;
	}

	private static (Dictionary<string, byte[]?> Live, List<string> Paths) ReadTweak(string archivePath, Tweak t, IEnumerable<string>? more = null)
	{
		using FileStream stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		IArchive arc = RageArchiveWrapper7.Open(stream, Path.GetFileName(archivePath), leaveOpen: true);
		try
		{
			return ReadTweakWith((string p) => ReadOne(arc.Root, p), t, more);
		}
		finally
		{
			if (arc != null)
			{
				arc.Dispose();
			}
		}
	}

	private static (Dictionary<string, byte[]?> Live, List<string> Paths) ReadTweakTolerant(string archivePath, Tweak t, ISet<string> damaged)
	{
		IArchive arc;
		using (FileStream stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
		{
			arc = RageArchiveWrapper7.Open(stream, Path.GetFileName(archivePath), leaveOpen: true);
			try
			{
				var (item, list) = ReadTweakWith(Read, t);
				foreach (string path in t.Paths)
				{
					if (damaged.Contains(path) && !list.Contains(path, StringComparer.OrdinalIgnoreCase))
					{
						list.Add(path);
					}
				}
				return (Live: item, Paths: list);
			}
			finally
			{
				if (arc != null)
				{
					arc.Dispose();
				}
			}
		}
		byte[]? Read(string p)
		{
			try
			{
				return ReadOne(arc.Root, p);
			}
			catch (InvalidDataException)
			{
				damaged.Add(p);
				return null;
			}
		}
	}

	private static (Dictionary<string, byte[]?> Live, List<string> Paths) ReadTweakWith(Func<string, byte[]?> read, Tweak t, IEnumerable<string>? more = null)
	{
		Dictionary<string, byte[]?> live = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>(t.Paths);
		foreach (string item in t.Paths.Concat(more ?? Enumerable.Empty<string>()))
		{
			live[item] = read(item);
		}
		if (t.SkipMissing)
		{
			list.RemoveAll((string p) => live[p] == null);
		}
		if (t.ExtraPaths != null)
		{
			foreach (string item2 in TweaksCoreShadow.ExtraPaths(t, read))
			{
				if (!list.Contains(item2, StringComparer.OrdinalIgnoreCase))
				{
					byte[] array = read(item2);
					if (array != null)
					{
						live[item2] = array;
						list.Add(item2);
					}
				}
			}
		}
		return (Live: live, Paths: list);
	}

	internal static byte[]? ReadOne(IArchiveDirectory root, string path)
	{
		string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			if (archiveDirectory == null)
			{
				break;
			}
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
		}
		IArchiveFile archiveFile = archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
		if (archiveFile != null)
		{
			return PatchCustomizationSupport.GetRealFileBytes(archiveFile);
		}
		return null;
	}

	internal static FileInfo? CleanUpdateCopy(string? archivePath)
	{
		try
		{
			string text = ((archivePath == null) ? null : Path.GetDirectoryName(Path.GetDirectoryName(archivePath)));
			string text2 = ((text == null) ? null : Path.Combine(text, "GTA5.exe"));
			if (text2 != null && File.Exists(text2))
			{
				return GameBackupHome.CleanUpdateCopyFor(FileVersionInfo.GetVersionInfo(text2).FileVersion ?? "unknown");
			}
			return GameBackupHome.CleanUpdateCopies().FirstOrDefault();
		}
		catch
		{
			return null;
		}
	}

	private static void WriteAtomic(string file, byte[] bytes)
	{
		string text = file + ".tmp";
		File.WriteAllBytes(text, bytes);
		File.Move(text, file, overwrite: true);
	}

	private static Dictionary<string, byte[]?> Vanilla(Tweak t, string stateRoot, string? archivePath, IReadOnlyDictionary<string, byte[]?>? seen, IReadOnlyList<string>? paths = null)
	{
		Dictionary<string, byte[]> dictionary = VanillaUpdate(t, stateRoot, archivePath, seen, paths);
		if (t.VanillaInCommon && dictionary.Any((KeyValuePair<string, byte[]> kv) => kv.Value == null))
		{
			FillFromCommon(stateRoot, archivePath, dictionary);
		}
		return dictionary;
	}

	private static void FillFromCommon(string stateRoot, string? archivePath, Dictionary<string, byte[]?> res)
	{
		FileInfo fileInfo = CommonRpfOverride();
		if (fileInfo == null && archivePath != null)
		{
			string directoryName = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(archivePath)));
			if (directoryName != null)
			{
				fileInfo = new FileInfo(Path.Combine(directoryName, "common.rpf"));
			}
		}
		if (fileInfo == null || !fileInfo.Exists)
		{
			return;
		}
		string text = Path.Combine(stateRoot, "vanilla", "common", $"common_{fileInfo.Length}_{fileInfo.LastWriteTimeUtc.Ticks}");
		List<string> list = new List<string>();
		foreach (string item in res.Keys.ToList())
		{
			if (res[item] != null || !item.StartsWith("common/", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string path = Path.Combine(text, Flat(item));
			try
			{
				if (File.Exists(path))
				{
					res[item] = File.ReadAllBytes(path);
					continue;
				}
			}
			catch
			{
			}
			list.Add(item);
		}
		if (list.Count == 0)
		{
			return;
		}
		try
		{
			using FileStream stream = new FileStream(fileInfo.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			using IArchive archive = RageArchiveWrapper7.Open(stream, fileInfo.Name, leaveOpen: true);
			Directory.CreateDirectory(text);
			foreach (string item2 in list)
			{
				IArchiveDirectory root = archive.Root;
				string text2 = item2;
				int length = "common/".Length;
				byte[] array = ReadOne(root, text2.Substring(length, text2.Length - length));
				if (array != null)
				{
					res[item2] = array;
					try
					{
						WriteAtomic(Path.Combine(text, Flat(item2)), array);
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
	}

	private static Dictionary<string, byte[]?> VanillaUpdate(Tweak t, string stateRoot, string? archivePath, IReadOnlyDictionary<string, byte[]?>? seen, IReadOnlyList<string>? paths)
	{
		if (paths == null)
		{
			paths = t.Paths;
		}
		Dictionary<string, byte[]> dictionary = paths.ToDictionary((string p) => p, (string _) => (byte[])null, StringComparer.OrdinalIgnoreCase);
		if (t.Archive == TweakArchive.Update2 || t.VanillaSha != null)
		{
			string text = Path.Combine(stateRoot, "vanilla", (t.Archive == TweakArchive.Update2) ? "update2" : "update");
			foreach (string path2 in paths)
			{
				string text2 = Path.Combine(text, Flat(path2));
				try
				{
					if (!File.Exists(text2))
					{
						goto IL_00e3;
					}
					byte[] array = File.ReadAllBytes(text2);
					if (!IsKnownVanilla(t, path2, Sha(array)))
					{
						goto IL_00e3;
					}
					dictionary[path2] = array;
					goto end_IL_00b4;
					IL_00e3:
					if (seen != null && seen.TryGetValue(path2, out byte[] value) && value != null && IsKnownVanilla(t, path2, Sha(value)))
					{
						Directory.CreateDirectory(text);
						WriteAtomic(text2, value);
						dictionary[path2] = value;
					}
					end_IL_00b4:;
				}
				catch
				{
				}
			}
			if (t.Archive == TweakArchive.Update2)
			{
				return dictionary;
			}
		}
		FileInfo fileInfo = CleanUpdateCopyOverride() ?? CleanUpdateCopy(archivePath);
		if (fileInfo == null)
		{
			return dictionary;
		}
		string text3 = Path.Combine(stateRoot, "vanilla", "update", $"{Path.GetFileNameWithoutExtension(fileInfo.Name)}_{fileInfo.Length}");
		List<string> list = new List<string>();
		foreach (string path3 in paths)
		{
			if (dictionary[path3] != null)
			{
				continue;
			}
			string path = Path.Combine(text3, Flat(path3));
			try
			{
				if (File.Exists(path))
				{
					dictionary[path3] = File.ReadAllBytes(path);
					continue;
				}
			}
			catch
			{
			}
			list.Add(path3);
		}
		if (list.Count == 0)
		{
			return dictionary;
		}
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(fileInfo.FullName);
			Directory.CreateDirectory(text3);
			foreach (string item in list)
			{
				byte[] array2 = ReadOne(rageArchiveWrapper.Root, item);
				if (array2 != null)
				{
					dictionary[item] = array2;
					try
					{
						WriteAtomic(Path.Combine(text3, Flat(item)), array2);
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
		return dictionary;
	}

	private static bool IsKnownVanilla(Tweak t, string path, string sha)
	{
		if (t.VanillaSha != null && t.VanillaSha.TryGetValue(path, out string[] value))
		{
			return value.Contains(sha, StringComparer.OrdinalIgnoreCase);
		}
		return false;
	}

	public static Probe Detect(string archivePath, Tweak t, string stateRoot, IReadOnlyCollection<string>? reduxOwned = null, IReadOnlyDictionary<string, byte[]>? payload = null)
	{
		List<string> more = t.ForeignCompanions?.Keys.ToList() ?? new List<string>();
		Dictionary<string, byte[]> dictionary;
		List<string> paths;
		try
		{
			(dictionary, paths) = ReadTweak(archivePath, t, more);
		}
		catch
		{
			string id = t.Id;
			Dictionary<string, string> ours = ReadState(stateRoot, t).Ours;
			return new Probe(id, (ours != null && ours.Count > 0) ? "on" : "off", Present: false, Loc.T("otherTweaks.detail.unreadable"), Ours: false, VanillaKnown: false, Array.Empty<string>(), ReduxOwned: false, Readable: false);
		}
		Dictionary<string, byte[]> vanilla = Vanilla(t, stateRoot, archivePath, dictionary);
		Probe probe = Classify(t, dictionary, vanilla, ReadState(stateRoot, t).Ours, reduxOwned, payload, CompanionsInGame(t, dictionary), paths);
		if (t.LevelOf == null || !probe.Present)
		{
			return probe;
		}
		return probe with
		{
			Level = LevelIn(t, dictionary)
		};
	}

	private static string? LevelIn(Tweak t, IReadOnlyDictionary<string, byte[]?> live)
	{
		try
		{
			byte[] value;
			return (live.TryGetValue(t.Paths[0], out value) && value != null) ? TweaksCoreShadow.LevelOf(t, t.Paths[0], value) : null;
		}
		catch
		{
			return null;
		}
	}

	private static List<string> CompanionsInGame(Tweak t, IReadOnlyDictionary<string, byte[]?> live)
	{
		return (from kv in t.ForeignCompanions ?? new Dictionary<string, string[]>()
			where live.TryGetValue(kv.Key, out byte[] value) && value != null && kv.Value.Contains(Sha(value), StringComparer.OrdinalIgnoreCase)
			select kv.Key).ToList();
	}

	internal static Probe Classify(Tweak t, IReadOnlyDictionary<string, byte[]?> live, IReadOnlyDictionary<string, byte[]?> vanilla, IReadOnlyDictionary<string, string>? ours, IReadOnlyCollection<string>? reduxOwned, IReadOnlyDictionary<string, byte[]>? payload, IReadOnlyList<string>? companionsInGame = null, IReadOnlyList<string>? paths = null)
	{
		if (paths == null)
		{
			paths = t.Paths;
		}
		Dictionary<string, string> liveSha = paths.ToDictionary((string p) => p, (string p) => (!live.TryGetValue(p, out byte[] value) || value == null) ? null : Sha(value), StringComparer.OrdinalIgnoreCase);
		bool isOurs = ours != null && ours.Count > 0 && paths.All((string p) =>
		{
			string text = liveSha[p];
			string value;
			return text != null && ours.TryGetValue(p, out value) && string.Equals(value, text, StringComparison.OrdinalIgnoreCase);
		});
		bool flag = paths.All(VanKnown);
		List<string> list = paths.Where((string p) =>
		{
			if (VanKnown(p))
			{
				return !IsVan(p);
			}
			return liveSha[p] != null && !isOurs;
		}).ToList();
		if (!isOurs && companionsInGame != null && companionsInGame.Count > 0)
		{
			list.AddRange(companionsInGame);
		}
		bool? flag2 = null;
		if (t.HasEffect)
		{
			List<bool?> source = paths.Select((string p) => (!live.TryGetValue(p, out byte[] value) || value == null) ? new bool?(false) : SafeEffect(t, p, value, vanilla)).ToList();
			if (t.EffectInAll)
			{
				if (source.Any((bool? x) => x == false))
				{
					flag2 = false;
				}
				else
				{
					flag2 = (source.Any((bool? x) => x == true) ? new bool?(true) : ((bool?)null));
				}
			}
			else if (source.Any((bool? x) => x == true))
			{
				flag2 = true;
			}
			else
			{
				flag2 = (source.All((bool? x) => x.HasValue) ? new bool?(false) : ((bool?)null));
			}
		}
		bool flag3 = payload != null && t.Paths.All((string p) =>
		{
			string text = liveSha[p];
			byte[] value;
			return text != null && payload.TryGetValue(p, out value) && Sha(value) == text;
		});
		bool flag4 = (t.EffectInAll ? t.Paths.All(ByHash) : t.Paths.Any(ByHash));
		bool flag5 = flag2 ?? flag4;
		if (isOurs && flag2 == false)
		{
			return new Probe(t.Id, "off", Present: false, null, Ours: false, flag, list, ReduxOwned: false);
		}
		if (isOurs)
		{
			return new Probe(t.Id, "on", flag2 ?? true, null, Ours: true, flag, list, ReduxOwned: false);
		}
		bool flag6 = reduxOwned != null && reduxOwned.Count > 0 && list.Any((string p) => reduxOwned.Contains(OverlayModDetector.NormalizeArchivePath(p)));
		if (t.RebaseOnRewrite && ours != null && ours.Count > 0 && flag2 == true && !flag6)
		{
			return new Probe(t.Id, "on", Present: true, null, Ours: true, flag, list, ReduxOwned: false);
		}
		if (ours != null && ours.Count > 0 && ours.All((KeyValuePair<string, string> kv) =>
		{
			if (liveSha.ContainsKey(kv.Key))
			{
				string text = liveSha[kv.Key];
				if (text != null)
				{
					return string.Equals(text, kv.Value, StringComparison.OrdinalIgnoreCase);
				}
				return false;
			}
			return true;
		}) && paths.Any((string p) => !t.IsExtra(p) && !ours.ContainsKey(p)) && paths.Any((string p) => ours.ContainsKey(p)) && flag2 != true)
		{
			return new Probe(t.Id, "off", Present: false, null, Ours: false, flag, list, ReduxOwned: false);
		}
		IReadOnlyList<string> source2;
		if (list.Count <= 0)
		{
			source2 = t.Paths;
		}
		else
		{
			IReadOnlyList<string> readOnlyList = list;
			source2 = readOnlyList;
		}
		string item = string.Join(", ", source2.Select(Leaf).Take(3)) + ((list.Count > 3) ? Loc.T("otherTweaks.detail.more", ("count", list.Count - 3)) : "");
		if (flag && list.Count == 0)
		{
			return new Probe(t.Id, "off", Present: false, null, Ours: false, VanillaKnown: true, list, ReduxOwned: false);
		}
		if (flag5)
		{
			if (flag6)
			{
				return new Probe(t.Id, "redux", Present: true, Loc.T("otherTweaks.detail.redux", ("files", item)), Ours: false, flag, list, ReduxOwned: true);
			}
			return new Probe(t.Id, "foreign", Present: true, Loc.T(flag3 ? "otherTweaks.detail.oursForeign" : "otherTweaks.detail.foreign", ("files", item)), Ours: false, flag, list, ReduxOwned: false);
		}
		if (flag2 == false)
		{
			if (list.Count == 0)
			{
				return new Probe(t.Id, "off", Present: false, null, Ours: false, flag, list, ReduxOwned: false);
			}
			if (!flag)
			{
				return new Probe(t.Id, "off", Present: false, Loc.T("otherTweaks.detail.noVanilla"), Ours: false, VanillaKnown: false, list, flag6);
			}
			if (flag6)
			{
				return new Probe(t.Id, "off", Present: false, Loc.T("otherTweaks.detail.reduxNoEffect", ("files", item)), Ours: false, flag, list, ReduxOwned: true);
			}
			return new Probe(t.Id, "foreign", Present: false, Loc.T("otherTweaks.detail.changedNoEffect", ("files", item)), Ours: false, flag, list, ReduxOwned: false);
		}
		if (!flag)
		{
			return new Probe(t.Id, "off", Present: false, Loc.T("otherTweaks.detail.noVanilla"), Ours: false, VanillaKnown: false, list, flag6);
		}
		if (flag6)
		{
			return new Probe(t.Id, "off", Present: false, Loc.T("otherTweaks.detail.reduxFile", ("files", item)), Ours: false, VanillaKnown: true, list, ReduxOwned: true);
		}
		return new Probe(t.Id, "foreign", Present: false, Loc.T("otherTweaks.detail.changedUnknown", ("files", item)), Ours: false, VanillaKnown: true, list, ReduxOwned: false);
		bool ByHash(string p)
		{
			string text = liveSha[p];
			if (text != null)
			{
				IReadOnlyDictionary<string, string[]>? knownEffectSha = t.KnownEffectSha;
				if (knownEffectSha == null || !knownEffectSha.TryGetValue(p, out string[] value) || !value.Contains(text, StringComparer.OrdinalIgnoreCase))
				{
					IReadOnlyDictionary<string, byte[]>? readOnlyDictionary = payload;
					if (readOnlyDictionary != null && readOnlyDictionary.TryGetValue(p, out byte[] value2))
					{
						return Sha(value2) == text;
					}
					return false;
				}
				return true;
			}
			return false;
		}
		bool IsVan(string p)
		{
			string text = liveSha[p];
			if (t.IsExtra(p))
			{
				return text == null;
			}
			if (text == null)
			{
				if (!t.VanillaInCommon)
				{
					if (VanSha(p) == null)
					{
						return !(t.VanillaSha?.ContainsKey(p) ?? false);
					}
					return false;
				}
				return true;
			}
			string text2 = VanSha(p);
			if ((text2 != null) ? (text2 == text) : IsKnownVanilla(t, p, text))
			{
				return true;
			}
			if (t.VanillaLike != null && live.TryGetValue(p, out byte[] value) && value != null && TweaksCoreShadow.VanillaLike(t, p, value))
			{
				return true;
			}
			if (t.VanillaExcept != null && live.TryGetValue(p, out byte[] value2) && value2 != null && vanilla.TryGetValue(p, out byte[] value3) && value3 != null)
			{
				return TweaksCoreShadow.VanillaExcept(t, p, value2, value3);
			}
			return false;
		}
		bool VanKnown(string p)
		{
			if (!t.IsExtra(p) && !t.IsNotInVanilla(p) && VanSha(p) == null)
			{
				return t.VanillaSha?.ContainsKey(p) ?? false;
			}
			return true;
		}
		string? VanSha(string p)
		{
			if (!vanilla.TryGetValue(p, out byte[] value) || value == null)
			{
				return null;
			}
			return Sha(value);
		}
	}

	private static bool? SafeEffect(Tweak t, string path, byte[] bytes, IReadOnlyDictionary<string, byte[]?>? vanilla = null)
	{
		try
		{
			byte[] value;
			if (t.EffectVs != null)
			{
				return (vanilla != null && vanilla.TryGetValue(path, out value) && value != null) ? TweaksCoreShadow.EffectVs(t, path, bytes, value) : ((bool?)null);
			}
			return TweaksCoreShadow.Effect(t, path, bytes);
		}
		catch
		{
			return null;
		}
	}

	public static bool Apply(string archivePath, Tweak t, IReadOnlyDictionary<string, byte[]>? payload, string stateRoot, string? level = null)
	{
		(Dictionary<string, byte[]?> Live, List<string> Paths) tuple = ReadTweak(archivePath, t);
		Dictionary<string, byte[]> item = tuple.Live;
		List<string> item2 = tuple.Paths;
		Prepared prepared = Prepare(archivePath, t, payload, stateRoot, level, item, item2);
		prepared.KeepBase();
		int num;
		if (!prepared.AlreadyThere)
		{
			num = (Writer(archivePath, prepared.ToWrite) ? 1 : 0);
			if (num == 0)
			{
				goto IL_004e;
			}
		}
		else
		{
			num = 1;
		}
		prepared.Finish();
		goto IL_004e;
		IL_004e:
		return (byte)num != 0;
	}

	public static TweakPlan PlanApply(Func<string, byte[]?> read, string archivePath, Tweak t, IReadOnlyDictionary<string, byte[]>? payload, string stateRoot, string? level = null)
	{
		(Dictionary<string, byte[]?> Live, List<string> Paths) tuple = ReadTweakWith(read, t);
		Dictionary<string, byte[]> item = tuple.Live;
		List<string> item2 = tuple.Paths;
		Prepared plan = Prepare(archivePath, t, payload, stateRoot, level, item, item2);
		return new TweakPlan(plan.ToWrite, () =>
		{
			plan.KeepBase();
			plan.Finish();
		});
	}

	private static Prepared Prepare(string archivePath, Tweak t, IReadOnlyDictionary<string, byte[]>? payload, string stateRoot, string? level, Dictionary<string, byte[]?> live, List<string> paths)
	{
		if (paths.Count == 0)
		{
			throw new FileNotFoundException(Loc.T("errors.otherTweaks.fileMissing", ("file", t.Paths[0])));
		}
		State state = ReadState(stateRoot, t);
		Dictionary<string, byte[]> dictionary = Vanilla(t, stateRoot, archivePath, live);
		IReadOnlyList<string> levels = t.Levels;
		if (levels != null && levels.Count > 0)
		{
			level = levels.FirstOrDefault((string l) => string.Equals(l, level ?? state.Level, StringComparison.OrdinalIgnoreCase)) ?? t.DefaultLevel ?? levels[0];
		}
		Dictionary<string, byte[]> dictionary2 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		using (List<string>.Enumerator enumerator = paths.GetEnumerator())
		{
			bool flag;
			int num;
			string current;
			string value2;
			for (; enumerator.MoveNext(); flag = (byte)num != 0, dictionary2[current] = ((!flag) ? (Rebased(t, stateRoot, state, dictionary, current, live[current]) ?? live[current]) : ((state.Base != null && state.Base.TryGetValue(current, out value2) && string.IsNullOrEmpty(value2)) ? null : (BaseBytes(stateRoot, t, state, current) ?? dictionary.GetValueOrDefault(current)))))
			{
				current = enumerator.Current;
				if (state.Ours != null && state.Ours.TryGetValue(current, out string value))
				{
					byte[] array = live[current];
					if (array != null)
					{
						num = ((value == Sha(array)) ? 1 : 0);
						continue;
					}
				}
				num = 0;
			}
		}
		List<KeyValuePair<string, byte[]>> list = new List<KeyValuePair<string, byte[]>>();
		foreach (string path in paths)
		{
			byte[] array2 = ((payload != null && payload.TryGetValue(path, out byte[] value3)) ? value3 : null);
			byte[] array3;
			if (t.FromVanilla)
			{
				array3 = dictionary.GetValueOrDefault(path) ?? throw new FileNotFoundException(Loc.T("errors.otherTweaks.noVanillaFile", ("file", Leaf(path))));
			}
			else if (t.Patch != null)
			{
				if (t.PatchNeedsPayload && array2 == null && !t.IsExtra(path))
				{
					throw new FileNotFoundException(Loc.T("errors.otherTweaks.payloadMissing", ("file", path)));
				}
				byte[] live2 = live[path] ?? dictionary.GetValueOrDefault(path) ?? (t.IsNotInVanilla(path) ? Array.Empty<byte>() : null) ?? throw new FileNotFoundException(Loc.T("errors.otherTweaks.fileMissing", ("file", path)));
				if (t.LevelPatchFrom != null)
				{
					array3 = TweaksCoreShadow.LevelPatchFrom(t, path, live2, dictionary2[path] ?? dictionary.GetValueOrDefault(path), level);
				}
				else
				{
					array3 = ((t.LevelPatch != null) ? TweaksCoreShadow.LevelPatch(t, path, live2, level) : TweaksCoreShadow.Patch(t, path, live2, array2));
				}
				if (t.HasEffect && SafeEffect(t, path, array3, dictionary) == false)
				{
					throw new InvalidDataException(Loc.T("errors.otherTweaks.formatUnknown", ("file", Leaf(path))));
				}
			}
			else
			{
				array3 = array2 ?? throw new FileNotFoundException(Loc.T("errors.otherTweaks.payloadMissing", ("file", path)));
			}
			list.Add(new KeyValuePair<string, byte[]>(path, array3));
		}
		return new Prepared
		{
			ArchivePath = archivePath,
			T = t,
			StateRoot = stateRoot,
			State = state,
			Level = level,
			Bases = dictionary2,
			Paths = paths,
			Write = list,
			IsOurs = IsOurs(state, paths, live),
			AlreadyThere = list.All((KeyValuePair<string, byte[]> kv) =>
			{
				byte[] array4 = live[kv.Key];
				return array4 != null && Sha(array4) == Sha(kv.Value);
			}),
			ToWrite = list.Where((KeyValuePair<string, byte[]> kv) =>
			{
				byte[] array4 = live[kv.Key];
				return array4 == null || !(Sha(array4) == Sha(kv.Value));
			}).ToList()
		};
	}

	private static void AdoptSiblings(string archivePath, Tweak t, string stateRoot)
	{
		foreach (Tweak item in All)
		{
			if (item == t || item.Archive != t.Archive || !item.Paths.Intersect(t.Paths, StringComparer.OrdinalIgnoreCase).Any())
			{
				continue;
			}
			try
			{
				if (HasOurState(stateRoot, item))
				{
					Adopt(archivePath, item, stateRoot);
				}
			}
			catch
			{
			}
		}
	}

	private static byte[]? Rebased(Tweak t, string stateRoot, State state, IReadOnlyDictionary<string, byte[]?> vanilla, string path, byte[]? live)
	{
		if (!t.RebaseOnRewrite || t.Unpatch == null || live == null || state.Ours == null || !state.Ours.ContainsKey(path))
		{
			return null;
		}
		byte[] array = BaseBytes(stateRoot, t, state, path) ?? Reference(t, vanilla, path);
		if (array == null)
		{
			return null;
		}
		try
		{
			return TweaksCoreShadow.Unpatch(t, path, live, array);
		}
		catch
		{
			return null;
		}
	}

	private static bool IsOurs(State state, IReadOnlyList<string> paths, IReadOnlyDictionary<string, byte[]?> live)
	{
		Dictionary<string, string> ours = state.Ours;
		if (ours != null && ours.Count > 0)
		{
			return paths.All((string p) => live.TryGetValue(p, out byte[] value) && value != null && state.Ours.TryGetValue(p, out string value2) && value2 == Sha(value));
		}
		return false;
	}

	private static void SaveBase(string stateRoot, Tweak t, State state, IReadOnlyDictionary<string, byte[]?> live, IReadOnlyList<string> paths)
	{
		string text = Path.Combine(TweakDir(stateRoot, t), "base");
		DropBase(stateRoot, t);
		Directory.CreateDirectory(text);
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (string path in paths)
		{
			if (live.TryGetValue(path, out byte[] value) && value != null)
			{
				File.WriteAllBytes(Path.Combine(text, Flat(path)), value);
				dictionary[path] = Sha(value);
			}
			else
			{
				dictionary[path] = "";
			}
		}
		state.Base = dictionary;
	}

	private static void DropBase(string stateRoot, Tweak t)
	{
		try
		{
			string path = Path.Combine(TweakDir(stateRoot, t), "base");
			if (Directory.Exists(path))
			{
				Directory.Delete(path, recursive: true);
			}
		}
		catch
		{
		}
	}

	private static byte[]? BaseBytes(string stateRoot, Tweak t, State state, string path)
	{
		if (state.Base == null || !state.Base.TryGetValue(path, out string value) || string.IsNullOrEmpty(value))
		{
			return null;
		}
		try
		{
			string path2 = Path.Combine(TweakDir(stateRoot, t), "base", Flat(path));
			if (!File.Exists(path2))
			{
				return null;
			}
			byte[] array = File.ReadAllBytes(path2);
			return (Sha(array) == value) ? array : null;
		}
		catch
		{
			return null;
		}
	}

	private static bool BaseLost(string stateRoot, Tweak t, State state, string path)
	{
		if (state.Base != null && state.Base.TryGetValue(path, out string value) && !string.IsNullOrEmpty(value))
		{
			return BaseBytes(stateRoot, t, state, path) == null;
		}
		return false;
	}

	private static byte[]? Reference(Tweak t, IReadOnlyDictionary<string, byte[]?> vanilla, string path)
	{
		byte[]? valueOrDefault = vanilla.GetValueOrDefault(path);
		if (valueOrDefault == null)
		{
			if (!t.IsExtra(path))
			{
				return null;
			}
			valueOrDefault = vanilla.GetValueOrDefault(t.Paths[0]);
		}
		return valueOrDefault;
	}

	public static bool? Remove(string archivePath, Tweak t, string stateRoot, Func<IReadOnlyDictionary<string, byte[]>?>? referenceProvider = null)
	{
		HashSet<string> damaged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		(Dictionary<string, byte[]>, List<string>) tuple = ReadTweakTolerant(archivePath, t, damaged);
		Dictionary<string, byte[]?> live = tuple.Item1;
		List<string> paths = tuple.Item2;
		State state = ReadState(stateRoot, t);
		if (!Ours() && damaged.Count == 0 && t.RebaseOnRewrite)
		{
			Dictionary<string, string> ours = state.Ours;
			if (ours != null && ours.Count > 0 && Adopt(archivePath, t, stateRoot))
			{
				state = ReadState(stateRoot, t);
			}
		}
		if (!Ours())
		{
			if (damaged.Count > 0)
			{
				throw new InvalidDataException(Loc.T("error.otherTweaks.damagedEntries", ("files", string.Join(", ", damaged.Select((string p) => p.Split('/')[^1]).Take(5)))));
			}
			Forget(stateRoot, t);
			return true;
		}
		if (damaged.Count > 0)
		{
			Console.WriteLine($"[OtherTweaks] {t.Id}: битых записей {damaged.Count}, снимаем поверх: {string.Join(", ", damaged)}");
		}
		Dictionary<string, byte[]> dictionary = Vanilla(t, stateRoot, archivePath, null);
		List<KeyValuePair<string, byte[]>> list = new List<KeyValuePair<string, byte[]>>();
		List<string> list2 = new List<string>();
		IReadOnlyDictionary<string, byte[]> readOnlyDictionary = null;
		bool flag = false;
		foreach (string item in paths)
		{
			if (BaseLost(stateRoot, t, state, item))
			{
				return null;
			}
			byte[] array = BaseBytes(stateRoot, t, state, item) ?? (t.IsExtra(item) ? null : dictionary.GetValueOrDefault(item));
			if (array == null && t.IsNotInVanilla(item))
			{
				if (live[item] != null)
				{
					list2.Add(item);
				}
				continue;
			}
			if (array == null && t.Unpatch != null && !t.IsExtra(item) && referenceProvider != null)
			{
				byte[] array2 = live[item];
				if (array2 != null)
				{
					if (!flag)
					{
						flag = true;
						try
						{
							readOnlyDictionary = referenceProvider();
						}
						catch
						{
							readOnlyDictionary = null;
						}
					}
					if (readOnlyDictionary != null && readOnlyDictionary.TryGetValue(item, out var value))
					{
						byte[] array3 = null;
						try
						{
							array3 = TweaksCoreShadow.Unpatch(t, item, array2, value);
						}
						catch
						{
							array3 = null;
						}
						if (array3 != null && t.HasEffect && SafeEffect(t, item, array3) == true)
						{
							array3 = null;
						}
						if (array3 != null)
						{
							if (Sha(array2) != Sha(array3))
							{
								list.Add(new KeyValuePair<string, byte[]>(item, array3));
							}
							continue;
						}
					}
				}
			}
			if (array == null)
			{
				return null;
			}
			byte[] array4 = live[item];
			if (array4 == null || !(Sha(array4) == Sha(array)))
			{
				list.Add(new KeyValuePair<string, byte[]>(item, array));
			}
		}
		int num;
		if (list.Count == 0 || Writer(archivePath, list))
		{
			if (list2.Count != 0)
			{
				num = (Deleter(archivePath, list2) ? 1 : 0);
				if (num == 0)
				{
					goto IL_03bc;
				}
			}
			else
			{
				num = 1;
			}
			Forget(stateRoot, t);
		}
		else
		{
			num = 0;
		}
		goto IL_03bc;
		IL_03bc:
		if (num != 0 && list.Count + list2.Count > 0)
		{
			AdoptSiblings(archivePath, t, stateRoot);
		}
		return (byte)num != 0;
		bool Ours()
		{
			if (damaged.Count != 0)
			{
				Dictionary<string, string> ours2 = state.Ours;
				if (ours2 != null && ours2.Count > 0 && damaged.All(ours2.ContainsKey))
				{
					return IsOurs(state, paths.Where((string p) => !damaged.Contains(p)).ToList(), live);
				}
				return false;
			}
			return IsOurs(state, paths, live);
		}
	}

	private static bool DeleteFromLiveArchive(string archivePath, IReadOnlyList<string> paths)
	{
		int num = 0;
		using (IArchive archive = PatchCustomizationSupport.OpenLiveArchiveWithRetry(archivePath))
		{
			foreach (string path in paths)
			{
				string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
				if (parts.SkipLast(1).Any((string x) => x.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)))
				{
					return false;
				}
				IArchiveDirectory archiveDirectory = archive.Root;
				int i;
				for (i = 0; i < parts.Length - 1; i++)
				{
					if (archiveDirectory == null)
					{
						break;
					}
					archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
				}
				IArchiveFile archiveFile = archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
				if (archiveFile != null)
				{
					archiveDirectory.DeleteFile(archiveFile);
					num++;
				}
			}
			if (num == 0)
			{
				return true;
			}
			archive.Flush();
		}
		if (!PatchCustomizationSupport.FixLiveArchiveChecksums(archivePath, Array.Empty<string>()))
		{
			return false;
		}
		try
		{
			return ReadFiles(archivePath, paths).Values.All((byte[] b) => b == null);
		}
		catch
		{
			return false;
		}
	}

	public static bool? RestoreVanilla(string archivePath, Tweak t, string stateRoot)
	{
		List<string> more = t.ForeignCompanions?.Keys.ToList() ?? new List<string>();
		(Dictionary<string, byte[]?> Live, List<string> Paths) tuple = ReadTweak(archivePath, t, more);
		Dictionary<string, byte[]> item = tuple.Live;
		List<string> item2 = tuple.Paths;
		Dictionary<string, byte[]> dictionary = Vanilla(t, stateRoot, archivePath, item);
		List<KeyValuePair<string, byte[]>> list = new List<KeyValuePair<string, byte[]>>();
		List<string> list2 = CompanionsInGame(t, item);
		if (list2.Count > 0)
		{
			Dictionary<string, byte[]> dictionary2 = Vanilla(t, stateRoot, archivePath, item, list2);
			foreach (string item3 in list2)
			{
				byte[] array = dictionary2[item3];
				if (array != null)
				{
					list.Add(new KeyValuePair<string, byte[]>(item3, array));
				}
			}
		}
		List<string> list3 = new List<string>();
		foreach (string item4 in item2)
		{
			if ((t.VanillaInCommon || t.IsNotInVanilla(item4)) && item[item4] == null)
			{
				continue;
			}
			byte[] array2 = null;
			if (t.Unpatch != null)
			{
				byte[] array3 = item[item4];
				if (array3 != null && !IsKnownModFile(t, item4, Sha(array3)))
				{
					try
					{
						array2 = TweaksCoreShadow.Unpatch(t, item4, array3, Reference(t, dictionary, item4));
					}
					catch
					{
						array2 = null;
					}
					if (array2 != null && t.HasEffect && SafeEffect(t, item4, array2, dictionary) == true)
					{
						array2 = null;
					}
				}
			}
			if (array2 == null)
			{
				array2 = (t.IsExtra(item4) ? null : dictionary.GetValueOrDefault(item4));
			}
			if (array2 == null && t.IsNotInVanilla(item4))
			{
				list3.Add(item4);
				continue;
			}
			if (array2 == null)
			{
				return null;
			}
			byte[] array4 = item[item4];
			if (array4 == null || !(Sha(array4) == Sha(array2)))
			{
				list.Add(new KeyValuePair<string, byte[]>(item4, array2));
			}
		}
		int num;
		if (list.Count == 0 || Writer(archivePath, list))
		{
			if (list3.Count != 0)
			{
				num = (Deleter(archivePath, list3) ? 1 : 0);
				if (num == 0)
				{
					goto IL_0232;
				}
			}
			else
			{
				num = 1;
			}
			Forget(stateRoot, t);
		}
		else
		{
			num = 0;
		}
		goto IL_0232;
		IL_0232:
		if (num != 0 && list.Count + list3.Count > 0)
		{
			AdoptSiblings(archivePath, t, stateRoot);
		}
		return (byte)num != 0;
	}

	private static bool IsKnownModFile(Tweak t, string path, string sha)
	{
		if (t.KnownEffectSha != null && t.KnownEffectSha.TryGetValue(path, out string[] value))
		{
			return value.Contains(sha, StringComparer.OrdinalIgnoreCase);
		}
		return false;
	}

	public static bool Adopt(string archivePath, Tweak t, string stateRoot)
	{
		State state = ReadState(stateRoot, t);
		Dictionary<string, string> ours = state.Ours;
		if (ours == null || ours.Count <= 0 || t.Unpatch == null || !t.HasEffect)
		{
			return false;
		}
		(Dictionary<string, byte[]>, List<string>) tuple = ReadTweak(archivePath, t);
		Dictionary<string, byte[]?> live = tuple.Item1;
		List<string> item = tuple.Item2;
		Dictionary<string, byte[]?> vanilla = Vanilla(t, stateRoot, archivePath, live);
		if (item.Any((string p) => live[p] == null || SafeEffect(t, p, live[p], vanilla) == false))
		{
			return false;
		}
		if (IsOurs(state, item, live))
		{
			return true;
		}
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (string item2 in item)
		{
			byte[] reference = BaseBytes(stateRoot, t, state, item2) ?? Reference(t, vanilla, item2);
			byte[] array;
			try
			{
				array = TweaksCoreShadow.Unpatch(t, item2, live[item2], reference);
			}
			catch
			{
				array = null;
			}
			if (array == null)
			{
				return false;
			}
			dictionary[item2] = array;
		}
		SaveBase(stateRoot, t, state, dictionary, item);
		state.Ours = item.ToDictionary((string p) => p, (string p) => Sha(live[p]), StringComparer.OrdinalIgnoreCase);
		state.AppliedAt = DateTime.UtcNow;
		WriteState(stateRoot, t, state);
		return true;
	}
}
