using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class CoreReduxSettings
{
	private static string? _pathOverride;

	private static readonly string[] Keys = new string[21]
	{
		"enabled", "core", "clean_sets", "fx_core", "seal_shadow", "legit_shadow", "hud_shadow", "weapons_shadow", "tweaks_shadow", "sky_shadow",
		"tex_shadow", "world_shadow", "model_shadow", "sound_shadow", "wear_shadow", "bb_shadow", "veg_shadow", "opt_shadow", "gunsmith_shadow", "place_build_shadow",
		"maps_shadow"
	};

	public static string FilePath => _pathOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "core_redux.json");

	public static bool Enabled
	{
		get
		{
			return Flag("enabled");
		}
		set
		{
			Set("enabled", value);
		}
	}

	public static bool Core
	{
		get
		{
			return Flag("core");
		}
		set
		{
			Set("core", value);
		}
	}

	public static bool FxCore
	{
		get
		{
			return Flag("fx_core");
		}
		set
		{
			Set("fx_core", value);
		}
	}

	public static bool CleanSets
	{
		get
		{
			return Flag("clean_sets");
		}
		set
		{
			Set("clean_sets", value);
		}
	}

	public static bool SealShadow
	{
		get
		{
			return Flag("seal_shadow");
		}
		set
		{
			Set("seal_shadow", value);
		}
	}

	public static bool LegitShadow
	{
		get
		{
			return Flag("legit_shadow");
		}
		set
		{
			Set("legit_shadow", value);
		}
	}

	public static bool HudShadow
	{
		get
		{
			return Flag("hud_shadow");
		}
		set
		{
			Set("hud_shadow", value);
		}
	}

	public static bool WeaponsShadow
	{
		get
		{
			return Flag("weapons_shadow");
		}
		set
		{
			Set("weapons_shadow", value);
		}
	}

	public static bool TweaksShadow
	{
		get
		{
			return Flag("tweaks_shadow");
		}
		set
		{
			Set("tweaks_shadow", value);
		}
	}

	public static bool SkyShadow
	{
		get
		{
			return Flag("sky_shadow");
		}
		set
		{
			Set("sky_shadow", value);
		}
	}

	public static bool TexShadow
	{
		get
		{
			return Flag("tex_shadow");
		}
		set
		{
			Set("tex_shadow", value);
		}
	}

	public static bool WorldShadow
	{
		get
		{
			return Flag("world_shadow");
		}
		set
		{
			Set("world_shadow", value);
		}
	}

	public static bool ModelShadow
	{
		get
		{
			return Flag("model_shadow");
		}
		set
		{
			Set("model_shadow", value);
		}
	}

	public static bool SoundShadow
	{
		get
		{
			return Flag("sound_shadow");
		}
		set
		{
			Set("sound_shadow", value);
		}
	}

	public static bool WearShadow
	{
		get
		{
			return Flag("wear_shadow");
		}
		set
		{
			Set("wear_shadow", value);
		}
	}

	public static bool BbShadow
	{
		get
		{
			return Flag("bb_shadow");
		}
		set
		{
			Set("bb_shadow", value);
		}
	}

	public static bool VegShadow
	{
		get
		{
			return Flag("veg_shadow");
		}
		set
		{
			Set("veg_shadow", value);
		}
	}

	public static bool OptShadow
	{
		get
		{
			return Flag("opt_shadow");
		}
		set
		{
			Set("opt_shadow", value);
		}
	}

	public static bool GunsmithShadow
	{
		get
		{
			return Flag("gunsmith_shadow");
		}
		set
		{
			Set("gunsmith_shadow", value);
		}
	}

	public static bool PlaceBuildShadow
	{
		get
		{
			return Flag("place_build_shadow");
		}
		set
		{
			Set("place_build_shadow", value);
		}
	}

	public static bool MapsShadow
	{
		get
		{
			return Flag("maps_shadow");
		}
		set
		{
			Set("maps_shadow", value);
		}
	}

	private static bool Flag(string key)
	{
		try
		{
			string filePath = FilePath;
			if (!File.Exists(filePath))
			{
				return true;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(filePath));
			JsonElement value;
			return jsonDocument.RootElement.ValueKind != JsonValueKind.Object || !jsonDocument.RootElement.TryGetProperty(key, out value) || value.ValueKind != JsonValueKind.False;
		}
		catch
		{
			return true;
		}
	}

	private static void Set(string key, bool value)
	{
		StringBuilder stringBuilder = new StringBuilder("{");
		string[] keys = Keys;
		foreach (string text in keys)
		{
			bool flag = ((text == key) ? value : Flag(text));
			if (text == "enabled")
			{
				stringBuilder.Append("\"enabled\": ").Append(flag ? "true" : "false");
			}
			else if (!flag)
			{
				stringBuilder.Append(", \"").Append(text).Append("\": false");
			}
		}
		stringBuilder.Append('}');
		string filePath = FilePath;
		Directory.CreateDirectory(Path.GetDirectoryName(filePath));
		string text2 = filePath + ".tmp";
		File.WriteAllText(text2, stringBuilder.ToString());
		File.Move(text2, filePath, overwrite: true);
	}

	internal static void UsePathForTests(string? path)
	{
		_pathOverride = path;
	}
}
