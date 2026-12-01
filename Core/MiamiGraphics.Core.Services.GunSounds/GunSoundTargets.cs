using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundTargets
{
	public const string ResourceFileName = "gun_sound_targets.json";

	public const int CurrentVersion = 2;

	internal static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		WriteIndented = true,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
		PropertyNameCaseInsensitive = true
	};

	private static readonly object LoadLock = new object();

	private static GunSoundTargets? _embedded;

	public int V { get; set; } = 2;

	public string GameBuild { get; set; } = "";

	public string GeneratedAt { get; set; } = "";

	public GunSoundHostTarget Host { get; set; } = new GunSoundHostTarget();

	public Dictionary<string, GunSoundWeaponTarget> Weapons { get; set; } = new Dictionary<string, GunSoundWeaponTarget>();

	public static GunSoundTargets Load()
	{
		lock (LoadLock)
		{
			if (_embedded != null)
			{
				return _embedded;
			}
			Assembly assembly = typeof(GunSoundTargets).Assembly;
			string text = assembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith("gun_sound_targets.json", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("Встроенный ресурс gun_sound_targets.json не найден");
			using Stream stream = assembly.GetManifestResourceStream(text) ?? throw new InvalidOperationException("Не открылся встроенный ресурс " + text);
			using StreamReader streamReader = new StreamReader(stream);
			_embedded = Parse(streamReader.ReadToEnd());
			return _embedded;
		}
	}

	public static GunSoundTargets Parse(string json)
	{
		GunSoundTargets? gunSoundTargets = JsonSerializer.Deserialize<GunSoundTargets>(json, JsonOptions) ?? throw new InvalidDataException("Пустой JSON целей звуков оружия");
		gunSoundTargets.Weapons = new Dictionary<string, GunSoundWeaponTarget>(gunSoundTargets.Weapons ?? new Dictionary<string, GunSoundWeaponTarget>(), StringComparer.OrdinalIgnoreCase);
		return gunSoundTargets;
	}

	public static GunSoundTargets LoadFile(string path)
	{
		return Parse(File.ReadAllText(path));
	}

	public string ToJson()
	{
		return JsonSerializer.Serialize(new GunSoundTargets
		{
			V = V,
			GameBuild = GameBuild,
			GeneratedAt = GeneratedAt,
			Host = Host,
			Weapons = Weapons.OrderBy((KeyValuePair<string, GunSoundWeaponTarget> k) => k.Key, StringComparer.Ordinal).ToDictionary((KeyValuePair<string, GunSoundWeaponTarget> k) => k.Key, (KeyValuePair<string, GunSoundWeaponTarget> k) => k.Value)
		}, JsonOptions).Replace("\r\n", "\n") + "\n";
	}

	public GunSoundWeaponTarget? TryGet(string weaponKey)
	{
		if (string.IsNullOrWhiteSpace(weaponKey))
		{
			return null;
		}
		string key = KeyOf(weaponKey);
		if (!Weapons.TryGetValue(key, out GunSoundWeaponTarget value))
		{
			return null;
		}
		return value;
	}

	public bool TryGet(string weaponKey, out GunSoundWeaponTarget target)
	{
		target = TryGet(weaponKey);
		return target != null;
	}

	public static string KeyOf(string weaponName)
	{
		string text = weaponName.Trim().ToLowerInvariant();
		if (!text.StartsWith("weapon_"))
		{
			return text;
		}
		string text2 = text;
		int length = "weapon_".Length;
		return text2.Substring(length, text2.Length - length);
	}

	public GunSoundTargetsValidation ValidateAgainstGame(string gtaRoot, string? stockSfxDir = null)
	{
		GunSoundTargetsValidation gunSoundTargetsValidation = new GunSoundTargetsValidation();
		if (string.IsNullOrWhiteSpace(gtaRoot) || !Directory.Exists(gtaRoot) || !File.Exists(Path.Combine(gtaRoot, "update", "update.rpf")))
		{
			foreach (string key4 in Weapons.Keys)
			{
				gunSoundTargetsValidation.Weapons[key4] = new GunSoundWeaponSupport
				{
					Supported = false,
					Reason = Loc.T("gunSounds.support.gtaNotFound")
				};
			}
			return gunSoundTargetsValidation;
		}
		gunSoundTargetsValidation.GameFound = true;
		try
		{
			string text = Path.Combine(gtaRoot, "GTA5.exe");
			if (File.Exists(text))
			{
				gunSoundTargetsValidation.GameBuild = FileVersionInfo.GetVersionInfo(text).FileVersion;
			}
		}
		catch
		{
		}
		gunSoundTargetsValidation.BuildMatches = !string.IsNullOrEmpty(gunSoundTargetsValidation.GameBuild) && gunSoundTargetsValidation.GameBuild == GameBuild;
		try
		{
			GunSoundKeys.Ensure();
		}
		catch (Exception ex)
		{
			foreach (string key5 in Weapons.Keys)
			{
				gunSoundTargetsValidation.Weapons[key5] = new GunSoundWeaponSupport
				{
					Supported = false,
					Reason = Loc.T("gunSounds.support.keysNotLoaded", ("message", ex.Message))
				};
			}
			return gunSoundTargetsValidation;
		}
		Dictionary<string, Dictionary<uint, byte[]>?> relCache = new Dictionary<string, Dictionary<uint, byte[]>>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, bool> dictionary = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
		foreach (var (key, gunSoundWeaponTarget2) in Weapons.OrderBy((KeyValuePair<string, GunSoundWeaponTarget> k) => k.Key, StringComparer.Ordinal))
		{
			GunSoundWeaponSupport support = new GunSoundWeaponSupport
			{
				Supported = true
			};
			try
			{
				if (gunSoundWeaponTarget2.Item == null)
				{
					Fail(support, Loc.T("gunSounds.support.noAudioItem"));
				}
				if (gunSoundWeaponTarget2.OverridableByHost == false)
				{
					Fail(support, Loc.T("gunSounds.support.definedAfterHost", ("item", gunSoundWeaponTarget2.AudioItem), ("order", gunSoundWeaponTarget2.Item?.Definer.DlcOrder)));
				}
				Check(gunSoundWeaponTarget2.SettingsSource, gunSoundWeaponTarget2.SettingsHashValue, gunSoundWeaponTarget2.SettingsHash, gunSoundWeaponTarget2.SettingsRecord());
				if (gunSoundWeaponTarget2.Item != null)
				{
					Check(gunSoundWeaponTarget2.Item.Source, gunSoundWeaponTarget2.Item.HashValue, gunSoundWeaponTarget2.Item.Hash, gunSoundWeaponTarget2.Item.Record());
				}
				if (support.Supported && gunSoundWeaponTarget2.PlayerBankSource != null)
				{
					string key2 = gunSoundWeaponTarget2.PlayerBankSource.Archive + "::" + gunSoundWeaponTarget2.PlayerBankSource.Entry;
					if (!dictionary.TryGetValue(key2, out var value))
					{
						value = (dictionary[key2] = BankExists(gtaRoot, gunSoundWeaponTarget2.PlayerBankSource) || StockBankExists(stockSfxDir, gunSoundWeaponTarget2.PlayerBankSource));
					}
					if (!value)
					{
						Fail(support, Loc.T("gunSounds.support.noBank", ("bank", gunSoundWeaponTarget2.PlayerBank), ("where", gunSoundWeaponTarget2.PlayerBankSource.Archive + "::" + gunSoundWeaponTarget2.PlayerBankSource.Entry)));
					}
				}
			}
			catch (Exception ex2)
			{
				Fail(support, Loc.T("gunSounds.support.readError", ("message", ex2.Message)));
			}
			gunSoundTargetsValidation.Weapons[key] = support;
			void Check(GunSoundRelLocation loc, uint hash, string hashText, byte[] want)
			{
				Dictionary<uint, byte[]> dictionary2 = Records(loc);
				byte[] value2;
				if (dictionary2 == null)
				{
					Fail(support, Loc.T("gunSounds.support.noFile", ("file", loc.Archive + "::" + loc.Rel)));
				}
				else if (!dictionary2.TryGetValue(hash, out value2))
				{
					Fail(support, Loc.T("gunSounds.support.noRecord", ("file", Path.GetFileName(loc.Rel)), ("record", hashText)));
				}
				else if (!value2.AsSpan().SequenceEqual(want))
				{
					Fail(support, Loc.T("gunSounds.support.recordChanged", ("record", hashText)));
				}
			}
		}
		return gunSoundTargetsValidation;
		static void Fail(GunSoundWeaponSupport s, string reason)
		{
			s.Supported = false;
			if (s.Reason == null)
			{
				string text3 = (s.Reason = reason);
			}
		}
		Dictionary<uint, byte[]>? Records(GunSoundRelLocation loc)
		{
			string key3 = loc.Archive + "::" + loc.Rel;
			if (relCache.TryGetValue(key3, out Dictionary<uint, byte[]> value2))
			{
				return value2;
			}
			value2 = null;
			byte[] array = GunSoundArchives.TryRead(new GunSoundArchiveRef(Path.Combine(gtaRoot, loc.Archive.Replace('/', Path.DirectorySeparatorChar)), loc.Archive, loc.Rel));
			if (array != null)
			{
				RelFile relFile = new RelFile();
				relFile.Load(array, new RpfBinaryFileEntry
				{
					Name = Path.GetFileName(loc.Rel)
				});
				value2 = new Dictionary<uint, byte[]>();
				RelData[] array2 = relFile.RelDatas ?? Array.Empty<RelData>();
				foreach (RelData relData in array2)
				{
					if (relData != null)
					{
						value2[relData.NameHash] = relData.Data;
					}
				}
			}
			relCache[key3] = value2;
			return value2;
		}
	}

	private static bool BankExists(string gtaRoot, GunSoundBankLocation loc)
	{
		return BankExistsIn(Path.Combine(gtaRoot, loc.Archive.Replace('/', Path.DirectorySeparatorChar)), loc);
	}

	private static bool StockBankExists(string? stockSfxDir, GunSoundBankLocation loc)
	{
		if (string.IsNullOrWhiteSpace(stockSfxDir))
		{
			return false;
		}
		string text = loc.Archive.Replace('\\', '/');
		if (!text.StartsWith("x64/audio/sfx/", StringComparison.OrdinalIgnoreCase) || text.Count((char c) => c == '/') != 3 || loc.Entry.Contains(".rpf/", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		return BankExistsIn(Path.Combine(stockSfxDir, Path.GetFileName(text)), loc);
	}

	private static bool BankExistsIn(string disk, GunSoundBankLocation loc)
	{
		try
		{
			if (!File.Exists(disk))
			{
				return false;
			}
			using RageArchiveWrapper7 rageArchiveWrapper = GunSoundArchives.OpenRead(disk);
			using GunSoundArchives.NestedHolder holder = new GunSoundArchives.NestedHolder();
			int num = loc.Entry.LastIndexOf('/');
			IArchiveDirectory? obj = ((num < 0) ? rageArchiveWrapper.Root : GunSoundArchives.OpenNestedRoot(rageArchiveWrapper.Root, loc.Entry.Substring(0, num), holder));
			string text;
			if (num >= 0)
			{
				string entry = loc.Entry;
				int num2 = num + 1;
				text = entry.Substring(num2, entry.Length - num2);
			}
			else
			{
				text = loc.Entry;
			}
			string name = text;
			return obj?.GetFiles().Any((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? false;
		}
		catch
		{
			return false;
		}
	}
}
