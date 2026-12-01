using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxVanillaTable
{
	private sealed class Persisted
	{
		public string Code { get; set; } = "";

		public string GameBuild { get; set; } = "";

		public bool FromLive { get; set; }

		public Dictionary<string, FxTracerValue> Weapons { get; set; } = new Dictionary<string, FxTracerValue>();
	}

	public static readonly HashSet<string> CoreTracers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bullet_tracer", "bullet_tracer_mg", "bullet_tracer_railgun", "bullet_shotgun_tracer", "bullet_tracer_jet" };

	public const string CodeVersion = "fxvan-1";

	private static FxVanillaTable? _mem;

	private static readonly object Lock = new object();

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = false,
		PropertyNameCaseInsensitive = true
	};

	public string GameBuild { get; set; } = "";

	public bool FromLive { get; set; }

	public Dictionary<string, FxTracerValue> Weapons { get; set; } = new Dictionary<string, FxTracerValue>(StringComparer.Ordinal);

	public FxTracerValue? Get(string weapon)
	{
		if (!Weapons.TryGetValue(weapon, out FxTracerValue value))
		{
			return null;
		}
		return value;
	}

	public static string? CleanUpdateRpf()
	{
		try
		{
			return GameBackupHome.CleanUpdateCopies().FirstOrDefault()?.FullName;
		}
		catch
		{
			return null;
		}
	}

	public static FxVanillaTable Load(string gtaRoot, string liveUpdateRpf, string gameBuild, string cacheDir)
	{
		lock (Lock)
		{
			if (_mem != null && _mem.GameBuild == gameBuild && !_mem.FromLive)
			{
				return _mem;
			}
			string path = Path.Combine(cacheDir, "vanilla_" + Safe(gameBuild) + ".json");
			try
			{
				if (File.Exists(path))
				{
					Persisted persisted = JsonSerializer.Deserialize<Persisted>(File.ReadAllText(path), Json);
					if (persisted != null && persisted.Code == "fxvan-1" && persisted.GameBuild == gameBuild && !persisted.FromLive)
					{
						FxVanillaTable fxVanillaTable = new FxVanillaTable
						{
							GameBuild = gameBuild,
							Weapons = new Dictionary<string, FxTracerValue>(persisted.Weapons, StringComparer.Ordinal)
						};
						_mem = fxVanillaTable;
						return fxVanillaTable;
					}
				}
			}
			catch
			{
			}
			FxVanillaTable fxVanillaTable2 = Build(gtaRoot, liveUpdateRpf);
			fxVanillaTable2.GameBuild = gameBuild;
			if (!fxVanillaTable2.FromLive)
			{
				try
				{
					Directory.CreateDirectory(cacheDir);
					File.WriteAllText(path, JsonSerializer.Serialize(new Persisted
					{
						Code = "fxvan-1",
						GameBuild = gameBuild,
						FromLive = false,
						Weapons = fxVanillaTable2.Weapons
					}, Json));
				}
				catch (Exception ex)
				{
					Console.WriteLine("[FxVanilla] кеш не записан: " + ex.Message);
				}
			}
			return _mem = fxVanillaTable2;
		}
	}

	public static void Invalidate()
	{
		lock (Lock)
		{
			_mem = null;
		}
	}

	private static FxVanillaTable Build(string gtaRoot, string liveUpdateRpf)
	{
		string text = CleanUpdateRpf();
		FxVanillaTable t = new FxVanillaTable
		{
			FromLive = (text == null)
		};
		FxWeaponMetas.UpdateIndex updateIndex;
		try
		{
			updateIndex = FxWeaponMetas.IndexUpdate(text ?? liveUpdateRpf);
		}
		catch (Exception ex)
		{
			Console.WriteLine("[FxVanilla] update.rpf не прочитан: " + ex.Message);
			t.FromLive = true;
			return t;
		}
		string source;
		byte[] value;
		foreach (KeyValuePair<string, byte[]> item3 in updateIndex.Metas.Where((KeyValuePair<string, byte[]> kv) => !kv.Key.StartsWith("dlc_patch/", StringComparison.OrdinalIgnoreCase)).OrderBy((KeyValuePair<string, byte[]> kv) => kv.Key, StringComparer.OrdinalIgnoreCase))
		{
			item3.Deconstruct(out source, out value);
			Absorb(FxWeaponMetas.Decode(value));
		}
		List<string> list = FxWeaponMetas.DlcPacks(updateIndex.DlcList) ?? new List<string>();
		foreach (string item4 in list)
		{
			foreach (var item5 in FxWeaponMetas.PackMetas(gtaRoot, item4, out source))
			{
				string item = item5.Rel;
				byte[] item2 = item5.Bytes;
				string key = "dlc_patch/" + item4 + "/" + item;
				Absorb(FxWeaponMetas.Decode(updateIndex.Metas.TryGetValue(key, out byte[] value2) ? value2 : item2));
			}
		}
		foreach (KeyValuePair<string, byte[]> item6 in updateIndex.Metas.Where((KeyValuePair<string, byte[]> kv) => kv.Key.StartsWith("dlc_patch/", StringComparison.OrdinalIgnoreCase)).OrderBy((KeyValuePair<string, byte[]> kv) => kv.Key, StringComparer.OrdinalIgnoreCase))
		{
			item6.Deconstruct(out source, out value);
			string text2 = source;
			byte[] b = value;
			if (!list.Contains(text2.Split('/')[1], StringComparer.OrdinalIgnoreCase))
			{
				Absorb(FxWeaponMetas.Decode(b));
			}
		}
		Console.WriteLine($"[FxVanilla] стволов {t.Weapons.Count} из {text ?? "живого update.rpf"}");
		return t;
		void Absorb(string text3)
		{
			foreach (FxWeaponMetas.Entry item7 in FxWeaponMetas.Parse(text3))
			{
				if (item7.Weapon.StartsWith("WEAPON_", StringComparison.Ordinal) && item7.Tracer != null)
				{
					FxTracerValue value3 = item7.Value;
					t.Weapons[item7.Weapon] = new FxTracerValue(value3.TracerFx, value3.Sp ?? 0.15, value3.Mp ?? 0.75);
				}
			}
		}
	}

	private static string Safe(string s)
	{
		return new string(s.Select((char c) => (!char.IsLetterOrDigit(c) && c != '.') ? '_' : c).ToArray());
	}
}
