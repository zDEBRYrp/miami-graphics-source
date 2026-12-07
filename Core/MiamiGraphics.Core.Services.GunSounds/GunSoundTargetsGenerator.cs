using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using CodeWalker.GameFiles;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundTargetsGenerator
{
	public const string HostRel = "update/x64/dlcpacks/patch2023_02/dlc.rpf";

	public const long HostVanillaSize = 12335104L;

	public const string HostVanillaSha256 = "f05e9316b00039ea0011a18a364a17e2b2f34b8f925d3dd3ec17d1526c93d747";

	public const int HostSetupOrder = 34;

	public const string HostVanillaBuild = "1.0.3889.0";

	public static IReadOnlyList<PropertyInfo> MetaHashFields { get; } = (from p in typeof(Dat151WeaponSettings).GetProperties(BindingFlags.Instance | BindingFlags.Public)
		where p.DeclaringType == typeof(Dat151WeaponSettings) && p.PropertyType == typeof(MetaHash)
		orderby p.MetadataToken
		select p).ToList();

	public static GunSoundTargets Generate(string gtaRoot, Action<string>? log = null)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		GunSoundGameIndex ix = GunSoundGameIndex.Build(gtaRoot, GunSoundIndexParts.All, log);
		log?.Invoke($"индекс собран за {stopwatch.Elapsed.TotalSeconds:0.0} с");
		GunSoundTargets gunSoundTargets = Generate(ix, log);
		gunSoundTargets.Host = ReadHost(gtaRoot, log);
		return gunSoundTargets;
	}

	public static GunSoundTargets Generate(GunSoundGameIndex ix, Action<string>? log = null)
	{
		GunSoundTargets gunSoundTargets = new GunSoundTargets
		{
			V = 2,
			GameBuild = (ReadGameBuild(ix.GtaRoot) ?? ""),
			GeneratedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
		};
		string hostPack = "update/x64/dlcpacks/patch2023_02/dlc.rpf".Split('/')[^2];
		int num = ix.DlcOrder.ToList().FindIndex((string x) => x.Equals(hostPack, StringComparison.OrdinalIgnoreCase));
		if (num < 0)
		{
			log?.Invoke("ВНИМАНИЕ: хост " + hostPack + " не найден в dlclist.xml");
		}
		int? num2 = (ix.PackMetas.TryGetValue(hostPack, out GunSoundPackMeta value) ? value.SetupOrder : ((int?)null));
		foreach (GunSoundWeaponMeta item in ix.Weapons.Values.OrderBy((GunSoundWeaponMeta w) => w.Name, StringComparer.Ordinal))
		{
			if (string.IsNullOrEmpty(item.Audio) || !ix.TryGetPlayerSettings(item.Audio, out var settingsHash, out var winner))
			{
				continue;
			}
			Dat151WeaponSettings dat151WeaponSettings = (Dat151WeaponSettings)winner.Data;
			string text = GunSoundTargets.KeyOf(item.Name);
			uint num3 = GunSoundGameIndex.Hash(item.Audio);
			GunSoundRelEntry itemWin = ix.Game[num3];
			Dictionary<string, string> dictionary = new Dictionary<string, string>();
			foreach (PropertyInfo metaHashField in MetaHashFields)
			{
				dictionary[metaHashField.Name] = GunSoundWeaponTarget.FormatHash(((MetaHash)metaHashField.GetValue(dat151WeaponSettings)).Hash);
			}
			string bank = null;
			List<string> list = (from l in ix.Leaves(dat151WeaponSettings.BankSound.Hash)
				select l.Container ?? $"0x{l.ContainerHash:X8}").Distinct().ToList();
			if (list.Count > 0)
			{
				bank = list[0];
				if (list.Count > 1)
				{
					log?.Invoke(text + ": BankSound смотрит в несколько банков (" + string.Join(", ", list) + "), взят первый");
				}
			}
			GunSoundBankLocation playerBankSource = null;
			if (bank != null && ix.Containers.TryGetValue(bank, out GunSoundArchiveRef value2))
			{
				playerBankSource = new GunSoundBankLocation
				{
					Archive = value2.ArchiveRel,
					Entry = value2.Inner
				};
			}
			else if (bank != null)
			{
				log?.Invoke(text + ": банк " + bank + " не найден среди архивов игры");
			}
			List<string> list2 = new List<string>();
			if (bank != null)
			{
				foreach (PropertyInfo metaHashField2 in MetaHashFields)
				{
					if (!(metaHashField2.Name == "BankSound"))
					{
						uint hash = ((MetaHash)metaHashField2.GetValue(dat151WeaponSettings)).Hash;
						if (hash != 0 && hash != 3817852694u && ix.Leaves(hash).Any((GunSoundLeaf l) => string.Equals(l.Container, bank, StringComparison.OrdinalIgnoreCase)))
						{
							list2.Add(metaHashField2.Name);
						}
					}
				}
			}
			GunSoundWeaponTarget gunSoundWeaponTarget = new GunSoundWeaponTarget
			{
				WeaponName = item.Name,
				AudioItem = item.Audio,
				SettingsHash = GunSoundWeaponTarget.FormatHash(settingsHash),
				SettingsRecordB64 = Convert.ToBase64String(winner.Data.Data),
				SettingsSource = new GunSoundRelLocation
				{
					Archive = winner.Src.Where.ArchiveRel,
					Rel = winner.Src.Where.Inner
				},
				Fields = dictionary,
				PlayerBank = bank,
				PlayerBankSource = playerBankSource,
				BankDependentFields = list2,
				IsAuto = item.IsAutomatic
			};
			double? timeBetweenShots = item.TimeBetweenShots;
			int fireRateMs;
			if (timeBetweenShots.HasValue)
			{
				double valueOrDefault = timeBetweenShots.GetValueOrDefault();
				fireRateMs = (int)Math.Round(valueOrDefault * 1000.0, MidpointRounding.AwayFromZero);
			}
			else
			{
				fireRateMs = 0;
			}
			gunSoundWeaponTarget.FireRateMs = fireRateMs;
			gunSoundWeaponTarget.HoldRateMs = HoldOrZero(ix, item);
			gunSoundWeaponTarget.HasSuppressor = item.AttachComponents.Any(ix.SuppressorComponents.Contains);
			gunSoundWeaponTarget.AutoRetriggerMs = ix.FindRetriggerDelayMs(dat151WeaponSettings.AutoSound.Hash);
			gunSoundWeaponTarget.SettingsOrder = winner.Src.Order;
			gunSoundWeaponTarget.OverridableByHost = num >= 0 && itemWin.Src.Order < num;
			gunSoundWeaponTarget.SettingsDefiner = ix.DescribeDefiner(winner.Src);
			GunSoundWeaponTarget gunSoundWeaponTarget2 = gunSoundWeaponTarget;
			GunSoundDefiner gunSoundDefiner = ix.DescribeDefiner(itemWin.Src);
			gunSoundWeaponTarget2.Item = new GunSoundItemTarget
			{
				Name = item.Audio,
				Hash = GunSoundWeaponTarget.FormatHash(num3),
				RecordB64 = Convert.ToBase64String(itemWin.Data.Data),
				Source = new GunSoundRelLocation
				{
					Archive = itemWin.Src.Where.ArchiveRel,
					Rel = itemWin.Src.Where.Inner
				},
				Definer = gunSoundDefiner,
				Definers = DescribeAll(ix, num3)
			};
			gunSoundWeaponTarget2.RegistrationGroup = RegistrationGroupFor(gunSoundDefiner);
			List<GunSoundDefiner> list3 = (from d in ix.GameDefiners.TryGetValue(num3, out List<GunSoundRelEntry> value3) ? value3 : new List<GunSoundRelEntry>()
				where d.Src != itemWin.Src
				select ix.DescribeDefiner(d.Src) into d
				where d.IsCompatStartup
				select d).ToList();
			if (list3.Count > 0 && gunSoundWeaponTarget2.RegistrationGroup != "startup")
			{
				log?.Invoke($"ВНИМАНИЕ: {text}: {item.Audio} определяют и compat-паки в GROUP_STARTUP ({string.Join(", ", list3.Select((GunSoundDefiner d) => d.Pack))}), а победитель по dlclist - {gunSoundDefiner.Pack} ({gunSoundDefiner.Kind}) - группа {gunSoundWeaponTarget2.RegistrationGroup}");
			}
			if (gunSoundWeaponTarget2.RegistrationGroup == "startup" && num2.HasValue)
			{
				int valueOrDefault2 = num2.GetValueOrDefault();
				int? setupOrder = gunSoundDefiner.SetupOrder;
				if (setupOrder.HasValue)
				{
					int valueOrDefault3 = setupOrder.GetValueOrDefault();
					if (valueOrDefault3 > valueOrDefault2)
					{
						log?.Invoke($"ВНИМАНИЕ: {text}: {item.Audio} из {gunSoundDefiner.Pack} (order {valueOrDefault3}) > хост (order {valueOrDefault2}) - если GROUP_STARTUP идёт по order, наш item проиграет");
					}
				}
			}
			if (gunSoundWeaponTarget2.OverridableByHost == false)
			{
				log?.Invoke($"ВНИМАНИЕ: {text}: {item.Audio} из #{itemWin.Src.Order} {itemWin.Src.Pack} грузится после хоста #{num} - переопределить нельзя");
			}
			gunSoundTargets.Weapons[text] = gunSoundWeaponTarget2;
			string value4 = (ix.GameDefiners.TryGetValue(settingsHash, out List<GunSoundRelEntry> value5) ? string.Join(" → ", value5.Select((GunSoundRelEntry d) => $"#{d.Src.Order} {d.Src.Pack}")) : "?");
			log?.Invoke($"{text,-22} {gunSoundWeaponTarget2.SettingsHash} [{value4}] item [{string.Join(" → ", gunSoundWeaponTarget2.Item.Definers ?? new List<string>())}] → {gunSoundWeaponTarget2.RegistrationGroup} bank={bank ?? "-"} dep=[{string.Join(",", list2)}] auto={gunSoundWeaponTarget2.IsAuto} rate={gunSoundWeaponTarget2.FireRateMs} supp={gunSoundWeaponTarget2.HasSuppressor}");
		}
		foreach (IGrouping<string, KeyValuePair<string, GunSoundWeaponTarget>> item2 in from k in gunSoundTargets.Weapons
			group k by k.Value.SettingsHash into g
			where g.Count() > 1
			select g)
		{
			foreach (KeyValuePair<string, GunSoundWeaponTarget> kv in item2)
			{
				kv.Value.SharedSettingsWith = (from o in item2
					where o.Key != kv.Key
					select o.Key).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
			}
		}
		foreach (IGrouping<string, KeyValuePair<string, GunSoundWeaponTarget>> item3 in from k in gunSoundTargets.Weapons
			group k by k.Value.Item.Hash into g
			where g.Count() > 1
			select g)
		{
			foreach (KeyValuePair<string, GunSoundWeaponTarget> kv2 in item3)
			{
				kv2.Value.SharedItemWith = (from o in item3
					where o.Key != kv2.Key
					select o.Key).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
			}
		}
		log?.Invoke($"стволов с player-записью: {gunSoundTargets.Weapons.Count}, из них в стартовой группе: {Enumerable.Count(gunSoundTargets.Weapons, (KeyValuePair<string, GunSoundWeaponTarget> w) => w.Value.RegistrationGroup == "startup")}");
		return gunSoundTargets;
	}

	public static string RegistrationGroupFor(GunSoundDefiner itemDefiner)
	{
		if (!itemDefiner.IsCompatStartup)
		{
			return "streaming";
		}
		return "startup";
	}

	private static int HoldOrZero(GunSoundGameIndex ix, GunSoundWeaponMeta w)
	{
		int num = ix.HoldIntervalMs(w.Name);
		double? timeBetweenShots = w.TimeBetweenShots;
		int num2;
		if (timeBetweenShots.HasValue)
		{
			double valueOrDefault = timeBetweenShots.GetValueOrDefault();
			num2 = (int)Math.Round(valueOrDefault * 1000.0, MidpointRounding.AwayFromZero);
		}
		else
		{
			num2 = 0;
		}
		int num3 = num2;
		if (num <= num3)
		{
			return 0;
		}
		return num;
	}

	private static List<string> DescribeAll(GunSoundGameIndex ix, uint hash)
	{
		if (!ix.GameDefiners.TryGetValue(hash, out List<GunSoundRelEntry> value))
		{
			return new List<string>();
		}
		return (from d in value
			select ix.DescribeDefiner(d.Src) into d
			select $"#{d.DlcOrder} {d.Pack}({d.Kind}{((d.Group != null) ? (", " + d.Group) : "")})").ToList();
	}

	public static string? ReadGameBuild(string gtaRoot)
	{
		try
		{
			string text = Path.Combine(gtaRoot, "GTA5.exe");
			return File.Exists(text) ? FileVersionInfo.GetVersionInfo(text).FileVersion : null;
		}
		catch
		{
			return null;
		}
	}

	public static GunSoundHostTarget ReadHost(string gtaRoot, Action<string>? log = null)
	{
		GunSoundHostTarget gunSoundHostTarget = new GunSoundHostTarget
		{
			Rel = "update/x64/dlcpacks/patch2023_02/dlc.rpf",
			VanillaSize = 12335104L,
			VanillaSha256 = "f05e9316b00039ea0011a18a364a17e2b2f34b8f925d3dd3ec17d1526c93d747",
			SetupOrder = 34
		};
		string text = Path.Combine(gtaRoot, "update/x64/dlcpacks/patch2023_02/dlc.rpf".Replace('/', Path.DirectorySeparatorChar));
		try
		{
			if (!File.Exists(text))
			{
				log?.Invoke("ВНИМАНИЕ: хост-пак не найден: " + text);
				return gunSoundHostTarget;
			}
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = GunSoundArchives.OpenRead(text);
				string text2 = GunSoundArchives.TryReadText(rageArchiveWrapper.Root, "setup2.xml");
				if (text2 != null)
				{
					int? setupOrder = GunSoundPackMeta.Parse("host", text2, null, log).SetupOrder;
					if (setupOrder.HasValue)
					{
						int valueOrDefault = setupOrder.GetValueOrDefault();
						gunSoundHostTarget.SetupOrder = valueOrDefault;
					}
				}
			}
			catch (Exception ex)
			{
				log?.Invoke("setup2.xml хоста не прочитан: " + ex.Message);
			}
			using FileStream source = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1048576);
			string text3 = Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant();
			long length = new FileInfo(text).Length;
			if (text3 == "f05e9316b00039ea0011a18a364a17e2b2f34b8f925d3dd3ec17d1526c93d747" && length == 12335104)
			{
				log?.Invoke($"хост {"update/x64/dlcpacks/patch2023_02/dlc.rpf"}: эталон ({length} Б, sha {text3.Substring(0, 12)}…)");
				return gunSoundHostTarget;
			}
			if (ReadGameBuild(gtaRoot) == "1.0.3889.0")
			{
				log?.Invoke($"ВНИМАНИЕ: хост {"update/x64/dlcpacks/patch2023_02/dlc.rpf"} не эталонный (size={length} sha={text3}); в JSON записан эталон билда {"1.0.3889.0"}");
				return gunSoundHostTarget;
			}
			gunSoundHostTarget.VanillaSize = length;
			gunSoundHostTarget.VanillaSha256 = text3;
			log?.Invoke($"ВНИМАНИЕ: билд не {"1.0.3889.0"} - записан ТЕКУЩИЙ хост (size={length} sha={text3}); проверьте, что он ванильный!");
		}
		catch (Exception ex2)
		{
			log?.Invoke("хост не прочитан: " + ex2.Message);
		}
		return gunSoundHostTarget;
	}
}
