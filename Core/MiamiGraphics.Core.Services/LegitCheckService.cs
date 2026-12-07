using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;
using RageLib.GTA5.PSOWrappers;
using RageLib.GTA5.PSOWrappers.Types;
using RageLib.Hash;

namespace MiamiGraphics.Core.Services;

public sealed class LegitCheckService
{
	private enum FileClass
	{
		WeaponMeta,
		ComponentsMeta,
		AnimationsMeta,
		PedAccuracy,
		PedHealth,
		PedBounds,
		Explosion,
		TuneBinary,
		CamerasBinary,
		YellowMeta,
		Visual,
		WorldCollision,
		UnknownXml,
		Neutral
	}

	public sealed class VanillaWeaponLocator
	{
		private readonly string? _cleanRpf;

		private readonly string? _gtaRoot;

		private readonly Dictionary<string, (byte[]? bytes, string? where)> _found = new Dictionary<string, (byte[], string)>(StringComparer.OrdinalIgnoreCase);

		private readonly Dictionary<string, List<string>> _aiListing = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

		public VanillaWeaponLocator(string? cleanRpf, string? gtaRoot)
		{
			_cleanRpf = cleanRpf;
			_gtaRoot = gtaRoot;
		}

		public (byte[]? bytes, string? where) Find(string weaponName)
		{
			if (string.IsNullOrWhiteSpace(weaponName))
			{
				return (bytes: null, where: null);
			}
			lock (_found)
			{
				if (_found.TryGetValue(weaponName, out (byte[], string) value))
				{
					return value;
				}
				(byte[], string) tuple = FindCore(weaponName);
				_found[weaponName] = tuple;
				return tuple;
			}
		}

		private (byte[]? bytes, string? where) FindCore(string weaponName)
		{
			string text = weaponName.ToLowerInvariant();
			if (text.StartsWith("weapon_"))
			{
				string text2 = text;
				int length = "weapon_".Length;
				text = text2.Substring(length, text2.Length - length);
			}
			string[] array = new string[5]
			{
				"weapon" + text + ".meta",
				"weapons_" + text + ".meta",
				"weapon_" + text + ".meta",
				text + ".meta",
				"weapons.meta"
			};
			foreach (var (text3, readOnlyList, text4) in Sources())
			{
				foreach (string item in readOnlyList)
				{
					List<string> source = ListAi(text3, item);
					string[] array2 = array;
					foreach (string leaf in array2)
					{
						string text5 = source.FirstOrDefault((string n) => n.Equals(leaf, StringComparison.OrdinalIgnoreCase));
						if (text5 != null)
						{
							byte[] array3 = TryExtractFileResilient(text3, item + "/" + text5);
							if (array3 != null && ContainsWeapon(array3, weaponName))
							{
								return (bytes: array3, where: text4 + " | " + text5);
							}
						}
					}
				}
			}
			return (bytes: null, where: null);
		}

		private IEnumerable<(string archive, IReadOnlyList<string> dirs, string where)> Sources()
		{
			if (!string.IsNullOrWhiteSpace(_cleanRpf) && File.Exists(_cleanRpf))
			{
				List<string> list = new List<string> { "common/data/ai" };
				foreach (string item in ListDirs(_cleanRpf, "dlc_patch"))
				{
					list.Add("dlc_patch/" + item + "/common/data/ai");
				}
				yield return (archive: _cleanRpf, dirs: list, where: Loc.T("legit.originCleanGame"));
			}
			if (string.IsNullOrWhiteSpace(_gtaRoot))
			{
				yield break;
			}
			string path = Path.Combine(_gtaRoot, "update", "x64", "dlcpacks");
			if (Directory.Exists(path))
			{
				foreach (string item2 in Directory.EnumerateDirectories(path))
				{
					string text = Path.Combine(item2, "dlc.rpf");
					if (File.Exists(text))
					{
						yield return (archive: text, dirs: new string[1] { "common/data/ai" }, where: "dlcpack " + Path.GetFileName(item2));
					}
				}
			}
			string text2 = Path.Combine(_gtaRoot, "common.rpf");
			if (File.Exists(text2))
			{
				yield return (archive: text2, dirs: new string[1] { "data/ai" }, where: "common.rpf");
			}
		}

		private List<string> ListAi(string archive, string dir)
		{
			string key = archive + "|" + dir;
			if (_aiListing.TryGetValue(key, out List<string> value))
			{
				return value;
			}
			List<string> list = new List<string>();
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = OpenArchiveResilient(() => new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Path.GetFileName(archive), "update.rpf");
				IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
				string[] array = dir.Split('/', StringSplitOptions.RemoveEmptyEntries);
				foreach (string seg in array)
				{
					archiveDirectory = archiveDirectory?.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(seg, StringComparison.OrdinalIgnoreCase));
					if (archiveDirectory == null)
					{
						break;
					}
				}
				if (archiveDirectory != null)
				{
					list.AddRange(from f in archiveDirectory.GetFiles()
						select f.Name into n
						where n.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)
						select n);
				}
			}
			catch
			{
			}
			_aiListing[key] = list;
			return list;
		}

		private static List<string> ListDirs(string archive, string dir)
		{
			List<string> list = new List<string>();
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = OpenArchiveResilient(() => new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Path.GetFileName(archive), "update.rpf");
				IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(dir, StringComparison.OrdinalIgnoreCase));
				if (archiveDirectory != null)
				{
					list.AddRange(from x in archiveDirectory.GetDirectories()
						select x.Name);
				}
			}
			catch
			{
			}
			return list;
		}
	}

	private static readonly HashSet<string> RedFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"RecoilShakeAmplitude", "RecoilShakeHash", "RecoilShakeHashFirstPerson", "RecoilAccuracyMax", "RecoilErrorTime", "RecoilRecoveryRate", "MinTimeBetweenRecoilShakes", "IkRecoilDisplacement", "IkRecoilDisplacementScope", "IkRecoilDisplacementScaleBackward",
		"IkRecoilDisplacementScaleVertical", "ExplosionShakeAmplitude", "AccuracyOffsetShakeHash", "AccuracySpread", "BatchSpread", "BulletsInBatch", "AccurateModeAccuracyModifier", "RunAndGunAccuracyModifier", "RunAndGunAccuracyMinOverride", "RecoilAccuracyToAllowHeadShotPlayer",
		"RecoilAccuracyToAllowHeadShotAI", "MinHeadShotDistancePlayer", "MaxHeadShotDistancePlayer", "MinHeadShotDistanceAI", "MaxHeadShotDistanceAI", "LockOnRange", "WeaponRange", "Damage", "DamageFallOffRangeMin", "DamageFallOffRangeMax",
		"DamageFallOffModifier", "HeadShotDamageModifierPlayer", "HeadShotDamageModifierAI", "NetworkPlayerDamageModifier", "NetworkPedDamageModifier", "NetworkHeadShotPlayerDamageModifier", "HitLimbsDamageModifier", "NetworkHitLimbsDamageModifier", "LightlyArmouredDamageModifier", "TimeBetweenShots",
		"ClipSize", "AnimReloadRate", "DamageTime", "DamageTimeInVehicle", "DamageTimeInVehicleHeadShot", "FirstPersonScopeFov", "FirstPersonScopeOffset", "FirstPersonScopeRotationOffset", "FirstPersonScopeAttachmentOffset", "FirstPersonScopeAttachmentRotationOffset",
		"AccuracyModifier", "DamageModifier", "AnimFireRateModifier", "AnimBlindFireRateModifier", "AnimWantingToShootFireRateModifier", "PLAYER_RECOIL_MODIFIER_MIN", "PLAYER_RECOIL_MODIFIER_MAX", "PLAYER_RECOIL_CROUCHED_MODIFIER", "PLAYER_BLIND_FIRE_MODIFIER_MIN", "PLAYER_BLIND_FIRE_MODIFIER_MAX",
		"PLAYER_RECENTLY_DAMAGED_MODIFIER", "AI_GLOBAL_MODIFIER", "LockOnRangeModifier", "NoReticuleLockOnRangeModifier", "NoReticuleMaxLockOnRange", "LockOnDistanceRejectionModifier", "DefaultHealth", "DefaultArmour", "FatiguedHealthThreshold", "InjuredHealthThreshold",
		"DyingHealthThreshold", "HurtHealthThreshold", "Invincible", "EndRadius"
	};

	private static readonly HashSet<string> RedFlagTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CanLockonOnFoot", "CanLockonInVehicle" };

	private static readonly string[] PresenceFlagLeafs = new string[4] { "playertargetting.meta", "healthconfig.meta", "pedtargetevaluator.meta", "playerinfo.meta" };

	private static readonly HashSet<string> NonWeaponAiMetas = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "loadouts.meta", "combatbehaviour.meta", "weapontargetsequences.meta", "scenarios.meta", "vehiclelayouts.meta", "taskdata.meta", "relationships.meta" };

	private static Dictionary<int, string>? _psoHashMap;

	private static readonly object _psoLock = new object();

	public Func<string, (byte[]? bytes, string? where)>? VanillaWeaponResolver { get; set; }

	public string? GtaRoot { get; set; }

	private static string FieldCategory(string field)
	{
		string text = field.ToLowerInvariant();
		if (text.Contains("recoil") || text.Contains("shake"))
		{
			return Loc.T("legit.catRecoil");
		}
		if (text.Contains("spread") || text.Contains("accuracy"))
		{
			return Loc.T("legit.catSpread");
		}
		if (text.Contains("headshot") || text.Contains("lockon") || text == "weaponrange")
		{
			return Loc.T("legit.catAim");
		}
		if (text.Contains("damage") || text == "timebetweenshots" || text == "clipsize" || text.Contains("firerate") || text.Contains("reload"))
		{
			return Loc.T("legit.catDamage");
		}
		if (text.Contains("firstperson") || text.Contains("fov"))
		{
			return Loc.T("legit.catViewmodel");
		}
		if (text.Contains("health") || text.Contains("armour") || text == "invincible")
		{
			return Loc.T("legit.catHpArmor");
		}
		return Loc.T("legit.catShooting");
	}

	private static FileClass ClassifyPath(string innerPath)
	{
		string text = innerPath.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
		string text2;
		if (!text.Contains('/'))
		{
			text2 = text;
		}
		else
		{
			string text3 = text;
			int num = text.LastIndexOf('/') + 1;
			text2 = text3.Substring(num, text3.Length - num);
		}
		string text4 = text2;
		bool flag;
		switch (text4)
		{
		case "minimap.ymt":
			return FileClass.Visual;
		case "playertargetting.ymt":
		case "pedtargetevaluator.ymt":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return FileClass.TuneBinary;
		}
		switch (text4)
		{
		case "cameras.ymt":
			return FileClass.CamerasBinary;
		case "pedaccuracy.meta":
			return FileClass.PedAccuracy;
		case "pedhealth.meta":
		case "healthconfig.meta":
			return FileClass.PedHealth;
		case "pedbounds.xml":
			return FileClass.PedBounds;
		case "weaponcomponents.meta":
			return FileClass.ComponentsMeta;
		case "weaponanimations.meta":
			return FileClass.AnimationsMeta;
		default:
			if (Enumerable.Contains(PresenceFlagLeafs, text4))
			{
				return FileClass.UnknownXml;
			}
			if (text4.EndsWith(".ydr.xml"))
			{
				return FileClass.UnknownXml;
			}
			switch (text4)
			{
			case "playerswitch.meta":
				return FileClass.Neutral;
			case "content.xml":
			case "setup2.xml":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				return FileClass.Neutral;
			}
			switch (text4)
			{
			case "mapzoomdata.meta":
				return FileClass.Visual;
			case "explosion.meta":
			case "explosion.ymt":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				return FileClass.Explosion;
			}
			switch (text4)
			{
			case "pickups.meta":
			case "shop_weapon.meta":
			case "weaponarchetypes.meta":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				return FileClass.YellowMeta;
			}
			if (NonWeaponAiMetas.Contains(text4))
			{
				return FileClass.YellowMeta;
			}
			if ((text.Contains("/data/ai/") || text.StartsWith("data/ai/")) && text4.EndsWith(".meta"))
			{
				return FileClass.WeaponMeta;
			}
			if (text4.StartsWith("vehicleweapon") && text4.EndsWith(".meta"))
			{
				return FileClass.WeaponMeta;
			}
			if (text4.EndsWith(".ymap") || text4.EndsWith(".ytyp") || text4.EndsWith(".ybn") || text4.EndsWith(".ynv"))
			{
				return FileClass.WorldCollision;
			}
			flag = text.Contains("/timecycle/") || text.Contains("/weather/") || text.Contains("cloudhat");
			if (!flag)
			{
				bool flag2;
				switch (text4)
				{
				case "cloudkeyframes.xml":
				case "distant_lights.dat":
				case "visualsettings.dat":
				case "weaponfx.dat":
				case "clouds.xml":
				case "distant_lights_hd.dat":
				case "water.xml":
				case "waterreflection.xml":
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			if (flag)
			{
				return FileClass.Visual;
			}
			if (text4.EndsWith(".gfx") || text4.EndsWith(".ytd") || text4.EndsWith(".ydr") || text4.EndsWith(".ydd") || text4.EndsWith(".yft") || text4.EndsWith(".ycd") || text4.EndsWith(".awc") || text4.EndsWith(".rel") || text4.EndsWith(".ypt"))
			{
				return FileClass.Visual;
			}
			if (text.StartsWith("x64/data/tune/"))
			{
				return FileClass.Neutral;
			}
			if (text4.EndsWith(".meta") || text4.EndsWith(".xml") || text4.EndsWith(".ymt"))
			{
				return FileClass.UnknownXml;
			}
			return FileClass.Neutral;
		}
	}

	private static Dictionary<int, string> PsoHashMap()
	{
		if (_psoHashMap != null)
		{
			return _psoHashMap;
		}
		lock (_psoLock)
		{
			if (_psoHashMap != null)
			{
				return _psoHashMap;
			}
			Dictionary<int, string> dictionary = new Dictionary<int, string>();
			try
			{
				Assembly assembly = typeof(LegitCheckService).Assembly;
				foreach (string item in from n in assembly.GetManifestResourceNames()
					where n.Contains(".pso.", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
					select n)
				{
					using Stream stream = assembly.GetManifestResourceStream(item);
					if (stream == null)
					{
						continue;
					}
					using StreamReader streamReader = new StreamReader(stream);
					string text;
					while ((text = streamReader.ReadLine()) != null)
					{
						if (text.Length != 0)
						{
							uint key = Jenkins.Hash(text);
							dictionary.TryAdd((int)key, text);
						}
					}
				}
			}
			catch
			{
			}
			_psoHashMap = dictionary;
			return dictionary;
		}
	}

	private static byte[]? TryDecodePsoToXml(byte[] bytes)
	{
		if (bytes.Length < 4 || bytes[0] != 80 || bytes[1] != 83 || bytes[2] != 73 || bytes[3] != 78)
		{
			return null;
		}
		try
		{
			using MemoryStream fileStream = new MemoryStream(bytes, writable: false);
			IPsoValue value = new PsoReader().Read(fileStream);
			PsoXmlExporter psoXmlExporter = new PsoXmlExporter
			{
				HashMapping = PsoHashMap(),
				TolerateUnknownHashes = true
			};
			using MemoryStream memoryStream = new MemoryStream();
			psoXmlExporter.Export(value, memoryStream);
			return memoryStream.ToArray();
		}
		catch
		{
			return null;
		}
	}

	private static byte[]? NormalizeTuneToXml(byte[] bytes)
	{
		if (TryParseXml(bytes) != null)
		{
			return bytes;
		}
		return TryDecodePsoToXml(bytes);
	}

	private static RageArchiveWrapper7 OpenArchiveResilient(Func<Stream> openStream, params string?[] nameCandidates)
	{
		Exception last = null;
		HashSet<uint> triedKeys = new HashSet<uint>();
		long len = -1L;
		foreach (string text in nameCandidates)
		{
			if (!string.IsNullOrWhiteSpace(text))
			{
				RageArchiveWrapper7 rageArchiveWrapper = TryOne(text);
				if (rageArchiveWrapper != null)
				{
					return rageArchiveWrapper;
				}
			}
		}
		if (GTA5Constants.PC_NG_KEYS != null && GTA5Constants.PC_NG_KEYS.Length != 0)
		{
			for (int j = 0; j < 5000; j++)
			{
				if (triedKeys.Count >= 101)
				{
					break;
				}
				string name = "k" + j.ToString(CultureInfo.InvariantCulture);
				uint? num = KeyIdx(name);
				if (!num.HasValue)
				{
					break;
				}
				if (!triedKeys.Contains(num.Value))
				{
					RageArchiveWrapper7 rageArchiveWrapper2 = TryOne(name);
					if (rageArchiveWrapper2 != null)
					{
						return rageArchiveWrapper2;
					}
				}
			}
		}
		throw last ?? new InvalidOperationException("RPF open failed");
		uint? KeyIdx(string text2)
		{
			if (len < 0)
			{
				return null;
			}
			try
			{
				return (uint)((int)GTA5Hash.CalculateHash(text2) + (int)len + 61) % 101u;
			}
			catch
			{
				return null;
			}
		}
		RageArchiveWrapper7? TryOne(string text2)
		{
			Stream stream;
			try
			{
				stream = openStream();
			}
			catch (Exception ex)
			{
				last = ex;
				return null;
			}
			if (len < 0)
			{
				try
				{
					len = stream.Length;
				}
				catch
				{
				}
			}
			uint? num2 = KeyIdx(text2);
			if (num2.HasValue)
			{
				triedKeys.Add(num2.Value);
			}
			try
			{
				return RageArchiveWrapper7.Open(stream, text2);
			}
			catch (Exception ex2)
			{
				last = ex2;
				try
				{
					stream.Dispose();
				}
				catch
				{
				}
				return null;
			}
		}
	}

	public static byte[]? TryExtractFileResilient(string archivePath, string internalPath)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = OpenArchiveResilient(() => new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Path.GetFileName(archivePath), "update.rpf");
			string[] array = internalPath.Replace('\\', '/').TrimStart('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
			return (array.Length == 0) ? null : ExtractInner(rageArchiveWrapper.Root, array, 0);
		}
		catch
		{
			return null;
		}
	}

	public static string NormalizeGunBase(string leaf)
	{
		string text = leaf.ToLowerInvariant();
		if (text.EndsWith(".meta"))
		{
			string text2 = text;
			text = text2.Substring(0, text2.Length - 5);
		}
		string[] array = new string[5] { "vehicleweapons_", "vehicleweapon_", "weapons_", "weapon_", "vehicle_" };
		foreach (string text3 in array)
		{
			if (text.StartsWith(text3))
			{
				string text2 = text;
				int length = text3.Length;
				text = text2.Substring(length, text2.Length - length);
				break;
			}
		}
		return text;
	}

	public static (byte[]? bytes, string? matchedName) TryExtractByGunBase(string archivePath, string innerDir, string leaf)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = OpenArchiveResilient(() => new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Path.GetFileName(archivePath), "update.rpf");
			IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
			string[] array = innerDir.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
			foreach (string seg in array)
			{
				archiveDirectory = archiveDirectory?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(seg, StringComparison.OrdinalIgnoreCase));
				if (archiveDirectory == null)
				{
					return (bytes: null, matchedName: null);
				}
			}
			string want = NormalizeGunBase(leaf);
			IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) && NormalizeGunBase(x.Name) == want);
			return (archiveFile == null) ? (bytes: null, matchedName: null) : (bytes: SafeDecode(archiveFile), matchedName: archiveFile.Name);
		}
		catch
		{
			return (bytes: null, matchedName: null);
		}
	}

	private static byte[]? ExtractInner(IArchiveDirectory dir, string[] segs, int i)
	{
		if (i == segs.Length - 1)
		{
			IArchiveFile archiveFile = dir.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(segs[i], StringComparison.OrdinalIgnoreCase));
			if (archiveFile != null)
			{
				return SafeDecode(archiveFile);
			}
			return null;
		}
		IArchiveDirectory archiveDirectory = dir.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(segs[i], StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return ExtractInner(archiveDirectory, segs, i + 1);
		}
		IArchiveFile archiveFile2 = dir.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(segs[i], StringComparison.OrdinalIgnoreCase) && x.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase));
		if (archiveFile2 != null)
		{
			byte[] bytes = SafeDecode(archiveFile2);
			if (bytes == null)
			{
				return null;
			}
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = OpenArchiveResilient(() => new MemoryStream(bytes, writable: false), archiveFile2.Name);
				return ExtractInner(rageArchiveWrapper.Root, segs, i + 1);
			}
			catch
			{
				return null;
			}
		}
		return null;
	}

	public static bool ContainsWeapon(byte[] metaBytes, string weaponName)
	{
		return FindWeaponItem(TryParseXml(metaBytes), weaponName) != null;
	}

	private static XElement? FindWeaponItem(XDocument? doc, string weaponName)
	{
		if (doc?.Root == null)
		{
			return null;
		}
		return doc.Root.Descendants().FirstOrDefault((XElement e) => e.Name.LocalName == "Item" && string.Equals(IdentityOf(e), weaponName, StringComparison.OrdinalIgnoreCase));
	}

	private List<(string name, string where)> ReconcileMovedWeapons(List<LegitFieldDiff> diffs, byte[] modBytes)
	{
		List<(string, string)> list = new List<(string, string)>();
		if (VanillaWeaponResolver == null)
		{
			return list;
		}
		List<LegitFieldDiff> list2 = diffs.Where((LegitFieldDiff d) => d.IsRed && d.AddedItemName != null && d.AddedItemName.StartsWith("WEAPON_", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list2.Count == 0)
		{
			return list;
		}
		XDocument doc = TryParseXml(modBytes);
		foreach (LegitFieldDiff item in list2)
		{
			string addedItemName = item.AddedItemName;
			XElement xElement = FindWeaponItem(doc, addedItemName);
			if (xElement == null)
			{
				continue;
			}
			(byte[], string) tuple;
			try
			{
				tuple = VanillaWeaponResolver(addedItemName);
			}
			catch
			{
				tuple = (null, null);
			}
			if (tuple.Item1 == null)
			{
				continue;
			}
			XElement xElement2 = FindWeaponItem(TryParseXml(tuple.Item1), addedItemName);
			if (xElement2 != null)
			{
				List<LegitFieldDiff> list3 = new List<LegitFieldDiff>();
				DiffElements(xElement2, xElement, addedItemName, list3);
				List<LegitFieldDiff> list4 = list3.Where((LegitFieldDiff x) => x.IsRed).ToList();
				string text = tuple.Item2 ?? Loc.T("legit.originCleanGame");
				if (list4.Count == 0)
				{
					item.IsRed = false;
					item.CleanValue = text;
					item.ModValue = Loc.T("legit.valueMovedWeaponValuesMatch", ("origin", text));
					list.Add((addedItemName, text));
				}
				else
				{
					int index = diffs.IndexOf(item);
					diffs.RemoveAt(index);
					diffs.InsertRange(index, list4);
				}
			}
		}
		return list;
	}

	public static bool NeedsBytesForFieldDiff(string innerPath)
	{
		FileClass fileClass = ClassifyPath(innerPath);
		if ((uint)fileClass <= 8u || fileClass == FileClass.UnknownXml)
		{
			return true;
		}
		return false;
	}

	public LegitReport CheckUpdateRpf(string cleanRpfPath, string targetRpfPath, string sourceLabel, Action<int, string>? progress, CancellationToken ct)
	{
		LegitReport legitReport = new LegitReport
		{
			Source = sourceLabel
		};
		RageArchiveWrapper7 rageArchiveWrapper;
		try
		{
			rageArchiveWrapper = OpenArchiveResilient(FileFactory(cleanRpfPath), Path.GetFileName(cleanRpfPath), "update.rpf");
		}
		catch (Exception ex)
		{
			throw new InvalidOperationException(Loc.T("error.legitOpenClean") + " " + ex.Message);
		}
		RageArchiveWrapper7 rageArchiveWrapper2;
		try
		{
			rageArchiveWrapper2 = OpenArchiveResilient(FileFactory(targetRpfPath), Path.GetFileName(targetRpfPath), "update.rpf");
		}
		catch (Exception ex2)
		{
			rageArchiveWrapper.Dispose();
			throw new InvalidOperationException(Loc.T("error.legitOpenTarget") + " " + ex2.Message);
		}
		using (rageArchiveWrapper)
		{
			using (rageArchiveWrapper2)
			{
				int num = CountFiles(rageArchiveWrapper2.Root);
				int done = 0;
				legitReport.CheckedCount = num;
				CompareDirs(rageArchiveWrapper.Root, rageArchiveWrapper2.Root, "", legitReport, ref done, num, progress, ct);
			}
		}
		FinalizeReport(legitReport);
		return legitReport;
		static Func<Stream> FileFactory(string path)
		{
			return () => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		}
	}

	public LegitReport CheckFromManifest(DiffManifest manifest, Func<PatchAction, byte[]?> fetchModBytes, Func<string, (byte[]? bytes, string? where)> resolveVanilla, string sourceLabel, Action<int, string>? progress, CancellationToken ct)
	{
		LegitReport legitReport = new LegitReport
		{
			Source = sourceLabel
		};
		List<PatchAction> list = manifest.Actions ?? new List<PatchAction>();
		legitReport.CheckedCount = list.Count;
		int num = 0;
		foreach (PatchAction item in list)
		{
			ct.ThrowIfCancellationRequested();
			num++;
			progress?.Invoke(Math.Min(99, num * 100 / Math.Max(1, list.Count)), item.TargetPath ?? "");
			string text = item.TargetPath ?? "";
			if (string.IsNullOrWhiteSpace(text))
			{
				continue;
			}
			if (item.Type == ActionType.Delete)
			{
				LegitFileFinding legitFileFinding = MakeDeletedFinding(text);
				if (legitFileFinding != null)
				{
					if (legitFileFinding.Severity == LegitSeverity.Danger)
					{
						ReconcileDeletedPatchFile(legitFileFinding, text, resolveVanilla);
					}
					legitReport.Findings.Add(legitFileFinding);
				}
				continue;
			}
			bool flag = item.Type == ActionType.Import;
			FileClass cls = ClassifyPath(text);
			if (text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				byte[] array = null;
				try
				{
					array = fetchModBytes(item);
				}
				catch
				{
					array = null;
				}
				if (array != null)
				{
					var (flag2, list2) = ScanNestedRpf(array, LeafOf(text), text, resolveVanilla, ct);
					if (!flag2)
					{
						legitReport.Findings.Add(new LegitFileFinding
						{
							Path = text,
							Change = (flag ? "added" : "changed"),
							Size = item.Size,
							Severity = LegitSeverity.Neutral,
							CategoryLabel = Loc.T("legit.labelArchive"),
							Note = Loc.T("legit.noteNestedArchiveUnopenable")
						});
						continue;
					}
					if (list2.Count == 0)
					{
						legitReport.Findings.Add(new LegitFileFinding
						{
							Path = text,
							Change = (flag ? "added" : "changed"),
							Size = item.Size,
							Severity = LegitSeverity.Visual,
							CategoryLabel = Loc.T("legit.labelCheckedClean"),
							Note = Loc.T("legit.noteNestedArchiveClean")
						});
						continue;
					}
					legitReport.Findings.AddRange(list2);
					bool flag3 = list2.Any((LegitFileFinding x) => x.Severity == LegitSeverity.Danger);
					bool flag4 = list2.All((LegitFileFinding x) => x.WorldRelated);
					legitReport.Findings.Add(new LegitFileFinding
					{
						Path = text,
						Change = (flag ? "added" : "changed"),
						Size = item.Size,
						Severity = (flag3 ? LegitSeverity.Danger : LegitSeverity.Warning),
						CategoryLabel = (flag3 ? Loc.T("legit.labelWeaponChangedInside") : (flag4 ? Loc.T("legit.labelWorldCollision") : Loc.T("legit.labelWeaponEditsInside"))),
						WeaponRelated = !flag4,
						WorldRelated = flag4,
						Note = Loc.T("legit.noteArchiveContentsBelow")
					});
				}
				else
				{
					legitReport.Findings.Add(new LegitFileFinding
					{
						Path = text,
						Change = (flag ? "added" : "changed"),
						Size = item.Size,
						Severity = LegitSeverity.Neutral,
						CategoryLabel = (flag ? Loc.T("legit.labelAdded") : Loc.T("legit.labelChanged")),
						Note = Loc.T("legit.noteNestedArchiveNotChecked")
					});
				}
				continue;
			}
			bool flag5 = NeedsBytesForFieldDiff(text);
			byte[] array2 = null;
			byte[] cleanBytes = null;
			string vanillaWhere = null;
			if (flag5)
			{
				try
				{
					array2 = fetchModBytes(item);
				}
				catch
				{
					array2 = null;
				}
				try
				{
					(cleanBytes, vanillaWhere) = resolveVanilla(text);
				}
				catch
				{
					cleanBytes = null;
				}
			}
			LegitFileFinding legitFileFinding2 = BuildFinding(text, flag, cls, cleanBytes, array2, item.Size, vanillaWhere);
			if (flag5 && array2 == null)
			{
				legitReport.Unverified.Add(text);
				if (legitFileFinding2.Severity < LegitSeverity.Warning)
				{
					legitFileFinding2.Severity = LegitSeverity.Warning;
				}
				legitFileFinding2.Note = AppendNote(legitFileFinding2.Note, Loc.T("legit.noteFileUnavailableForDiff"));
			}
			legitReport.Findings.Add(legitFileFinding2);
		}
		FinalizeReport(legitReport);
		return legitReport;
	}

	private static int CountFiles(IArchiveDirectory dir)
	{
		int num = dir.GetFiles().Count();
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory dir2 in directories)
		{
			num += CountFiles(dir2);
		}
		return num;
	}

	private (bool opened, List<LegitFileFinding> findings) ScanNestedRpf(byte[] rpfBytes, string rpfLeaf, string displayPrefix, Func<string, (byte[]? bytes, string? where)> resolveVanilla, CancellationToken ct)
	{
		List<LegitFileFinding> list = new List<LegitFileFinding>();
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = OpenArchiveResilient(() => new MemoryStream(rpfBytes, writable: false), rpfLeaf, "miami_weapon.rpf", "weapon.rpf", "weapons.rpf");
			ScanDirForCombat(rageArchiveWrapper.Root, "", displayPrefix, resolveVanilla, list, ct);
			return (opened: true, findings: list);
		}
		catch
		{
			return (opened: false, findings: list);
		}
	}

	private void ScanDirForCombat(IArchiveDirectory dir, string inner, string displayPrefix, Func<string, (byte[]? bytes, string? where)> resolveVanilla, List<LegitFileFinding> results, CancellationToken ct)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			ct.ThrowIfCancellationRequested();
			string text = ((inner.Length == 0) ? archiveFile.Name : (inner + "/" + archiveFile.Name));
			FileClass fileClass = ClassifyPath(text);
			bool flag;
			switch (fileClass)
			{
			case FileClass.WorldCollision:
				results.Add(BuildFinding(displayPrefix + "/" + text, added: true, fileClass, null, null, archiveFile.Size));
				continue;
			case FileClass.WeaponMeta:
			case FileClass.ComponentsMeta:
			case FileClass.AnimationsMeta:
			case FileClass.PedAccuracy:
			case FileClass.PedHealth:
			case FileClass.PedBounds:
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				continue;
			}
			byte[] array = SafeDecode(archiveFile);
			if (array != null)
			{
				byte[] cleanBytes = null;
				string vanillaWhere = null;
				try
				{
					(cleanBytes, vanillaWhere) = resolveVanilla(text);
				}
				catch
				{
				}
				results.Add(BuildFinding(displayPrefix + "/" + text, added: true, fileClass, cleanBytes, array, array.Length, vanillaWhere));
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			ScanDirForCombat(archiveDirectory, (inner.Length == 0) ? archiveDirectory.Name : (inner + "/" + archiveDirectory.Name), displayPrefix, resolveVanilla, results, ct);
		}
	}

	private void CompareDirs(IArchiveDirectory? cleanDir, IArchiveDirectory? targetDir, string prefix, LegitReport report, ref int done, int total, Action<int, string>? progress, CancellationToken ct)
	{
		Dictionary<string, IArchiveFile> dictionary = cleanDir?.GetFiles().ToDictionary((IArchiveFile f) => f.Name.ToLowerInvariant()) ?? new Dictionary<string, IArchiveFile>();
		Dictionary<string, IArchiveFile> dictionary2 = targetDir?.GetFiles().ToDictionary((IArchiveFile f) => f.Name.ToLowerInvariant()) ?? new Dictionary<string, IArchiveFile>();
		foreach (KeyValuePair<string, IArchiveFile> item in dictionary2)
		{
			ct.ThrowIfCancellationRequested();
			done++;
			if (done % 25 == 0 || done == total)
			{
				progress?.Invoke(Math.Min(99, (int)((long)done * 100L / Math.Max(1, total))), prefix + item.Key);
			}
			string text = prefix + item.Key;
			bool flag = item.Key.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase);
			if (!dictionary.TryGetValue(item.Key, out var value))
			{
				if (flag && TryOpenNested(item.Value, out RageArchiveWrapper7 arc))
				{
					using (arc)
					{
						CollectAllAsAdded(arc.Root, text + "/", report, ct);
					}
				}
				else
				{
					byte[] array = SafeDecode(item.Value);
					FileClass cls = ClassifyPath(text);
					report.Findings.Add(BuildFinding(text, added: true, cls, null, array, array?.LongLength ?? 0));
				}
				continue;
			}
			byte[] array2 = SafeRaw(value);
			byte[] array3 = SafeRaw(item.Value);
			if (array2 != null && array3 != null && array2.AsSpan().SequenceEqual(array3))
			{
				continue;
			}
			if (flag && TryOpenNested(value, out RageArchiveWrapper7 arc2) && TryOpenNested(item.Value, out RageArchiveWrapper7 arc3))
			{
				using (arc2)
				{
					using (arc3)
					{
						CompareDirs(arc2.Root, arc3.Root, text + "/", report, ref done, total, progress, ct);
					}
				}
				continue;
			}
			byte[] array4 = SafeDecode(value);
			byte[] array5 = SafeDecode(item.Value);
			if (array4 == null || array5 == null || !array4.AsSpan().SequenceEqual(array5))
			{
				FileClass cls2 = ClassifyPath(text);
				report.Findings.Add(BuildFinding(text, added: false, cls2, array4, array5, array5?.LongLength ?? 0));
			}
		}
		foreach (KeyValuePair<string, IArchiveFile> item2 in dictionary)
		{
			if (!dictionary2.ContainsKey(item2.Key))
			{
				LegitFileFinding legitFileFinding = MakeDeletedFinding(prefix + item2.Key);
				if (legitFileFinding != null)
				{
					report.Findings.Add(legitFileFinding);
				}
			}
		}
		Dictionary<string, IArchiveDirectory> dictionary3 = cleanDir?.GetDirectories().ToDictionary((IArchiveDirectory d) => d.Name.ToLowerInvariant()) ?? new Dictionary<string, IArchiveDirectory>();
		foreach (KeyValuePair<string, IArchiveDirectory> item3 in targetDir?.GetDirectories().ToDictionary((IArchiveDirectory d) => d.Name.ToLowerInvariant()) ?? new Dictionary<string, IArchiveDirectory>())
		{
			dictionary3.TryGetValue(item3.Key, out var value2);
			CompareDirs(value2, item3.Value, prefix + item3.Key + "/", report, ref done, total, progress, ct);
		}
	}

	private void CollectAllAsAdded(IArchiveDirectory dir, string prefix, LegitReport report, CancellationToken ct)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			ct.ThrowIfCancellationRequested();
			string text = prefix + archiveFile.Name;
			byte[] array = SafeDecode(archiveFile);
			report.Findings.Add(BuildFinding(text, added: true, ClassifyPath(text), null, array, array?.LongLength ?? 0));
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			CollectAllAsAdded(archiveDirectory, prefix + archiveDirectory.Name + "/", report, ct);
		}
	}

	private static bool TryOpenNested(IArchiveFile file, out RageArchiveWrapper7? arc)
	{
		arc = null;
		byte[] bytes = SafeDecode(file);
		if (bytes == null)
		{
			return false;
		}
		try
		{
			arc = OpenArchiveResilient(() => new MemoryStream(bytes, writable: false), file.Name);
			return true;
		}
		catch
		{
			arc = null;
			return false;
		}
	}

	private static byte[]? SafeRaw(IArchiveFile file)
	{
		try
		{
			using MemoryStream memoryStream = new MemoryStream();
			file.Export(memoryStream);
			return memoryStream.ToArray();
		}
		catch
		{
			return null;
		}
	}

	private static byte[]? SafeDecode(IArchiveFile file)
	{
		try
		{
			if (file is IArchiveBinaryFile archiveBinaryFile)
			{
				using MemoryStream memoryStream = new MemoryStream();
				archiveBinaryFile.Export(memoryStream);
				byte[] array = memoryStream.ToArray();
				if (archiveBinaryFile.IsEncrypted)
				{
					uint num = (uint)((int)GTA5Hash.CalculateHash(archiveBinaryFile.Name) + (int)archiveBinaryFile.UncompressedSize + 61) % 101u;
					byte[] array2 = ((GTA5Constants.PC_NG_KEYS != null && GTA5Constants.PC_NG_KEYS.Length > num) ? GTA5Constants.PC_NG_KEYS[num] : null);
					if (array2 != null && array2.Length != 0)
					{
						array = GTA5Crypto.Decrypt(array, array2);
					}
				}
				if (archiveBinaryFile.IsCompressed)
				{
					using (DeflateStream src = new DeflateStream(new MemoryStream(array), CompressionMode.Decompress))
					{
						using MemoryStream memoryStream2 = new MemoryStream();
						StreamLimits.CopyToLimited(src, memoryStream2, 536870912L);
						return memoryStream2.ToArray();
					}
				}
				return array;
			}
			using MemoryStream memoryStream3 = new MemoryStream();
			file.Export(memoryStream3);
			byte[] array3 = memoryStream3.ToArray();
			if (array3.Length >= 4 && array3[0] == 82 && array3[1] == 83 && array3[2] == 67 && array3[3] == 7)
			{
				array3[3] = 55;
			}
			return array3;
		}
		catch
		{
			return null;
		}
	}

	private LegitFileFinding BuildFinding(string path, bool added, FileClass cls, byte[]? cleanBytes, byte[]? modBytes, long size, string? vanillaWhere = null)
	{
		LegitFileFinding legitFileFinding = new LegitFileFinding
		{
			Path = path,
			Change = (added ? "added" : "changed"),
			Size = size
		};
		string item = vanillaWhere ?? Loc.T("legit.originCleanGame");
		string text;
		string categoryLabel;
		byte[] array;
		byte[] array2;
		switch (cls)
		{
		case FileClass.TuneBinary:
			text = Loc.T("legit.labelAimTuning");
			goto IL_0094;
		case FileClass.CamerasBinary:
			text = Loc.T("legit.labelViewmodelCamera");
			goto IL_0094;
		case FileClass.WeaponMeta:
		case FileClass.ComponentsMeta:
		case FileClass.AnimationsMeta:
		case FileClass.PedAccuracy:
		case FileClass.PedHealth:
		case FileClass.PedBounds:
		case FileClass.Explosion:
			if (cleanBytes != null && modBytes != null)
			{
				List<LegitFieldDiff> list2 = DiffMetaXml(cleanBytes, modBytes);
				if (list2 == null)
				{
					legitFileFinding.Severity = ((cls != FileClass.Explosion) ? LegitSeverity.Warning : LegitSeverity.Neutral);
					legitFileFinding.CategoryLabel = (added ? Loc.T("legit.labelAdded") : Loc.T("legit.labelChanged"));
					legitFileFinding.Note = Loc.T("legit.noteBinaryNoValueDiff");
					return legitFileFinding;
				}
				List<(string, string)> list3 = ReconcileMovedWeapons(list2, modBytes);
				legitFileFinding.FieldDiffs = list2;
				if (list2.Count == 0)
				{
					legitFileFinding.FormatOnly = true;
					legitFileFinding.Severity = LegitSeverity.Neutral;
					legitFileFinding.CategoryLabel = Loc.T("legit.labelMatchesOriginal");
					legitFileFinding.Note = (added ? Loc.T("legit.noteAddedButValuesMatch", ("origin", item)) : Loc.T("legit.noteBytesDifferValuesMatch"));
					return legitFileFinding;
				}
				List<string> list4 = (from d in list2
					where d.IsRed
					select FieldCategory(d.Field)).Distinct().ToList();
				if (list4.Count > 0)
				{
					legitFileFinding.Severity = LegitSeverity.Danger;
					legitFileFinding.CategoryLabel = string.Join(" | ", list4);
					legitFileFinding.Note = (added ? Loc.T("legit.noteAddedShootingValuesChanged", ("origin", item)) : Loc.T("legit.noteDiffersFromOriginalShooting", ("origin", item)));
				}
				else if (list3.Count > 0)
				{
					legitFileFinding.Severity = LegitSeverity.Warning;
					legitFileFinding.CategoryLabel = Loc.T("legit.labelWeaponMoved");
					legitFileFinding.WeaponRelated = true;
					legitFileFinding.Note = Loc.T("legit.noteWeaponItemsMovedValuesMatch", ("names", string.Join(", ", list3.Select(((string name, string where) m) => m.name))), ("origin", list3[0].Item2));
				}
				else
				{
					legitFileFinding.Severity = LegitSeverity.Neutral;
					legitFileFinding.CategoryLabel = (added ? Loc.T("legit.labelWeaponAdded") : Loc.T("legit.labelWeaponChanged"));
					legitFileFinding.WeaponRelated = true;
					legitFileFinding.Note = Loc.T("legit.noteShootingValuesMatch", ("origin", item));
				}
				return legitFileFinding;
			}
			legitFileFinding.CategoryLabel = (added ? Loc.T("legit.labelNewWeaponCustom") : Loc.T("legit.labelWeaponChanged"));
			legitFileFinding.WeaponRelated = true;
			if (modBytes != null)
			{
				AppendContentScan(legitFileFinding, modBytes);
			}
			legitFileFinding.Severity = ((!added) ? LegitSeverity.Warning : LegitSeverity.Neutral);
			legitFileFinding.Note = (added ? Loc.T("legit.noteNoVanillaCounterpart") : Loc.T("legit.noteOriginalUnavailable"));
			return legitFileFinding;
		case FileClass.YellowMeta:
			legitFileFinding.Severity = LegitSeverity.Warning;
			legitFileFinding.CategoryLabel = (added ? Loc.T("legit.labelAdded") : Loc.T("legit.labelChanged"));
			if (!added && cleanBytes != null && modBytes != null)
			{
				List<LegitFieldDiff> list5 = DiffMetaXml(cleanBytes, modBytes);
				if (list5 != null)
				{
					legitFileFinding.FieldDiffs = list5;
					if (list5.Count == 0)
					{
						legitFileFinding.FormatOnly = true;
						legitFileFinding.Severity = LegitSeverity.Neutral;
						legitFileFinding.Note = Loc.T("legit.noteFormattingOnly");
					}
				}
			}
			return legitFileFinding;
		case FileClass.Visual:
			legitFileFinding.Severity = LegitSeverity.Visual;
			legitFileFinding.CategoryLabel = Loc.T("legit.labelVisual");
			return legitFileFinding;
		case FileClass.WorldCollision:
			legitFileFinding.Severity = LegitSeverity.Warning;
			legitFileFinding.CategoryLabel = Loc.T("legit.labelWorldCollision");
			legitFileFinding.WorldRelated = true;
			legitFileFinding.Note = Loc.T("legit.noteWorldCollision");
			return legitFileFinding;
		case FileClass.UnknownXml:
		{
			if (!added && cleanBytes != null && modBytes != null)
			{
				List<LegitFieldDiff> list6 = DiffMetaXml(cleanBytes, modBytes);
				if (list6 != null)
				{
					legitFileFinding.FieldDiffs = list6;
					if (list6.Count == 0)
					{
						legitFileFinding.FormatOnly = true;
						legitFileFinding.Severity = LegitSeverity.Neutral;
						legitFileFinding.CategoryLabel = Loc.T("legit.labelFormatting");
						legitFileFinding.Note = Loc.T("legit.noteBytesDifferAllValuesMatch");
						return legitFileFinding;
					}
				}
			}
			else if (modBytes != null)
			{
				AppendContentScan(legitFileFinding, modBytes);
			}
			bool flag3 = legitFileFinding.FieldDiffs.Any((LegitFieldDiff d) => d.IsRed);
			legitFileFinding.Severity = (flag3 ? LegitSeverity.Warning : LegitSeverity.Neutral);
			legitFileFinding.CategoryLabel = (added ? Loc.T("legit.labelAdded") : Loc.T("legit.labelChanged"));
			if (!flag3 && legitFileFinding.FieldDiffs.Count == 0)
			{
				legitFileFinding.Note = AppendNote(legitFileFinding.Note, Loc.T("legit.noteNoDangerousChangesInside"));
			}
			return legitFileFinding;
		}
		default:
			{
				legitFileFinding.Severity = LegitSeverity.Neutral;
				legitFileFinding.CategoryLabel = (added ? Loc.T("legit.labelAdded") : Loc.T("legit.labelChanged"));
				if (added && path.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
				{
					legitFileFinding.Note = Loc.T("legit.noteNestedArchiveValuesNotChecked");
				}
				return legitFileFinding;
			}
			IL_0094:
			categoryLabel = text;
			legitFileFinding.CategoryLabel = categoryLabel;
			array = ((cleanBytes != null) ? NormalizeTuneToXml(cleanBytes) : null);
			array2 = ((modBytes != null) ? NormalizeTuneToXml(modBytes) : null);
			if (array != null && array2 != null)
			{
				List<LegitFieldDiff> list = DiffMetaXml(array, array2);
				if (list != null)
				{
					foreach (LegitFieldDiff item2 in list)
					{
						bool flag = !string.IsNullOrWhiteSpace(item2.CleanValue) && item2.CleanValue != "-" && !string.IsNullOrWhiteSpace(item2.ModValue) && item2.ModValue != "-" && item2.AddedItemName == null && item2.DeletedItemName == null && !item2.Field.EndsWith(")");
						bool flag2 = cls != FileClass.CamerasBinary || RedFields.Contains(item2.Field) || item2.Field.Contains("fov", StringComparison.OrdinalIgnoreCase);
						item2.IsRed = flag & flag2;
					}
					legitFileFinding.FieldDiffs = list;
					if (list.Count == 0)
					{
						legitFileFinding.FormatOnly = true;
						legitFileFinding.Severity = LegitSeverity.Neutral;
						legitFileFinding.CategoryLabel = Loc.T("legit.labelMatchesOriginal");
						legitFileFinding.Note = Loc.T("legit.noteResavedValuesMatch");
						return legitFileFinding;
					}
					int num = Enumerable.Count(list, (LegitFieldDiff d) => d.IsRed);
					if (num > 0)
					{
						legitFileFinding.Severity = LegitSeverity.Danger;
						legitFileFinding.Note = Loc.T("legit.noteValuesChangedDecoded", ("count", num), ("kind", (cls == FileClass.CamerasBinary) ? "cameras" : "playertargetting"));
					}
					else
					{
						legitFileFinding.Severity = LegitSeverity.Warning;
						legitFileFinding.Note = Loc.T("legit.noteTuneStructuralOnly", ("count", list.Count));
					}
					return legitFileFinding;
				}
			}
			if (array2 != null)
			{
				XDocument xDocument = TryParseXml(array2);
				if (xDocument?.Root != null)
				{
					AppendAllLeafValues(legitFileFinding, xDocument);
				}
			}
			if (added)
			{
				legitFileFinding.Severity = LegitSeverity.Warning;
				legitFileFinding.Note = Loc.T("legit.noteTuningAddedNoOriginal");
			}
			else
			{
				legitFileFinding.Severity = LegitSeverity.Danger;
				legitFileFinding.Note = ((legitFileFinding.FieldDiffs.Count > 0) ? Loc.T("legit.noteOriginalUndecodable") : Loc.T("legit.noteBinaryBytesDiffer"));
			}
			return legitFileFinding;
		}
	}

	private static bool IsVehicleWeaponMeta(string innerPath)
	{
		string text = innerPath.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
		string text2;
		if (!text.Contains('/'))
		{
			text2 = text;
		}
		else
		{
			string text3 = text;
			int num = text.LastIndexOf('/') + 1;
			text2 = text3.Substring(num, text3.Length - num);
		}
		string text4 = text2;
		if (text4.StartsWith("vehicleweapon", StringComparison.Ordinal))
		{
			return text4.EndsWith(".meta", StringComparison.Ordinal);
		}
		return false;
	}

	private LegitFileFinding? MakeDeletedFinding(string path)
	{
		FileClass fileClass = ClassifyPath(path);
		switch (fileClass)
		{
		case FileClass.Visual:
			return null;
		case FileClass.WorldCollision:
			return new LegitFileFinding
			{
				Path = path,
				Change = "deleted",
				Severity = LegitSeverity.Warning,
				CategoryLabel = Loc.T("legit.labelWorldCollision"),
				WorldRelated = true,
				Note = Loc.T("legit.noteWorldCollisionDeleted")
			};
		default:
		{
			bool flag = IsVehicleWeaponMeta(path);
			bool flag2 = !flag;
			if (flag2)
			{
				bool flag3 = (((uint)fileClass <= 4u || (uint)(fileClass - 7) <= 1u) ? true : false);
				flag2 = flag3;
			}
			bool flag4 = flag2;
			return new LegitFileFinding
			{
				Path = path,
				Change = "deleted",
				Severity = (flag4 ? LegitSeverity.Danger : LegitSeverity.Neutral),
				CategoryLabel = (flag4 ? Loc.T("legit.labelWeaponFileDeleted") : Loc.T("legit.labelDeleted")),
				WeaponRelated = flag4,
				Note = (flag4 ? Loc.T("legit.noteWeaponFileDeleted") : (flag ? Loc.T("legit.noteVehicleWeaponFileDeleted") : ""))
			};
		}
		}
	}

	private void ReconcileDeletedPatchFile(LegitFileFinding f, string path, Func<string, (byte[]? bytes, string? where)> resolveVanilla)
	{
		Match match = Regex.Match(path.Replace('\\', '/').TrimStart('/'), "^dlc_patch/([^/]+)/(.+)$", RegexOptions.IgnoreCase);
		if (!match.Success || string.IsNullOrWhiteSpace(GtaRoot))
		{
			return;
		}
		FileClass fileClass = ClassifyPath(path);
		if ((uint)fileClass > 2u)
		{
			return;
		}
		byte[] array = null;
		try
		{
			array = resolveVanilla(path).Item1;
		}
		catch
		{
		}
		string text = Path.Combine(GtaRoot, "update", "x64", "dlcpacks", match.Groups[1].Value, "dlc.rpf");
		byte[] array2 = (File.Exists(text) ? TryExtractFileResilient(text, match.Groups[2].Value) : null);
		if (array2 == null)
		{
			f.Severity = LegitSeverity.Warning;
			f.Note = Loc.T("legit.notePatchDeletedNoDlcCopy", ("dlc", match.Groups[1].Value));
		}
		else
		{
			if (array == null)
			{
				return;
			}
			List<LegitFieldDiff> list = DiffMetaXml(array, array2);
			if (list == null)
			{
				return;
			}
			f.FieldDiffs = list;
			List<LegitFieldDiff> list2 = list.Where((LegitFieldDiff d) => d.IsRed).ToList();
			if (list2.Count == 0)
			{
				f.Severity = LegitSeverity.Neutral;
				f.CategoryLabel = Loc.T("legit.labelPatchDeleted");
				f.Note = Loc.T("legit.notePatchDeletedValuesMatch", ("dlc", match.Groups[1].Value));
			}
			else
			{
				f.CategoryLabel = string.Join(" | ", list2.Select((LegitFieldDiff d) => FieldCategory(d.Field)).Distinct());
				f.Note = Loc.T("legit.notePatchDeletedValuesDiffer", ("dlc", match.Groups[1].Value));
			}
		}
	}

	private static void AppendAllLeafValues(LegitFileFinding f, XDocument doc)
	{
		string owner = "";
		foreach (XElement item in doc.Root.DescendantsAndSelf())
		{
			if (f.FieldDiffs.Count >= 60)
			{
				f.Note = AppendNote(f.Note, Loc.T("legit.noteFirst60Values"));
				break;
			}
			XElement xElement = item.Elements().FirstOrDefault((XElement c) => c.Name.LocalName == "Name" && !c.HasElements);
			if (xElement != null)
			{
				string text = xElement.Value.Trim();
				if (text.Length > 0)
				{
					owner = text;
				}
			}
			if (!item.HasElements)
			{
				string text2 = ReadLeafValue(item);
				if (!string.IsNullOrWhiteSpace(text2))
				{
					f.FieldDiffs.Add(new LegitFieldDiff
					{
						Owner = owner,
						Field = item.Name.LocalName,
						CleanValue = "-",
						ModValue = text2,
						IsRed = RedFields.Contains(item.Name.LocalName)
					});
				}
			}
		}
	}

	private static void AppendContentScan(LegitFileFinding f, byte[] bytes)
	{
		XDocument xDocument = TryParseXml(bytes);
		if (xDocument?.Root == null)
		{
			return;
		}
		string owner = "";
		foreach (XElement item in xDocument.Root.DescendantsAndSelf())
		{
			if (f.FieldDiffs.Count >= 60)
			{
				f.Note = AppendNote(f.Note, Loc.T("legit.noteFirst60Values"));
				break;
			}
			XElement xElement = item.Elements().FirstOrDefault((XElement c) => c.Name.LocalName == "Name");
			if (xElement != null && !xElement.HasElements)
			{
				string text = xElement.Value.Trim();
				if (text.Length > 0)
				{
					owner = text;
				}
			}
			if (RedFields.Contains(item.Name.LocalName))
			{
				f.FieldDiffs.Add(new LegitFieldDiff
				{
					Owner = owner,
					Field = item.Name.LocalName,
					CleanValue = "-",
					ModValue = ReadLeafValue(item),
					IsRed = true
				});
			}
		}
	}

	public static List<LegitFieldDiff>? DiffMetaXml(byte[] cleanBytes, byte[] modBytes)
	{
		XDocument xDocument = TryParseXml(cleanBytes);
		XDocument xDocument2 = TryParseXml(modBytes);
		if (xDocument?.Root == null || xDocument2?.Root == null)
		{
			return null;
		}
		List<LegitFieldDiff> list = new List<LegitFieldDiff>();
		DiffElements(xDocument.Root, xDocument2.Root, "", list);
		return list;
	}

	private static XDocument? TryParseXml(byte[] bytes)
	{
		try
		{
			using MemoryStream stream = new MemoryStream(bytes);
			return XDocument.Load(stream, LoadOptions.None);
		}
		catch
		{
			return null;
		}
	}

	private static string? IdentityOf(XElement el)
	{
		string text = el.Elements().FirstOrDefault((XElement c) => c.Name.LocalName == "Name" && !c.HasElements)?.Value.Trim();
		if (!string.IsNullOrEmpty(text))
		{
			return text;
		}
		string text2 = el.Attribute("key")?.Value ?? el.Attribute("name")?.Value;
		if (!string.IsNullOrEmpty(text2))
		{
			return text2.Trim();
		}
		return null;
	}

	private static void DiffElements(XElement clean, XElement mod, string owner, List<LegitFieldDiff> diffs)
	{
		if (!clean.HasElements && !mod.HasElements)
		{
			CompareLeaf(clean, mod, owner, diffs);
			return;
		}
		Dictionary<string, List<XElement>> dictionary = (from e in clean.Elements()
			group e by e.Name.LocalName).ToDictionary((IGrouping<string, XElement> g) => g.Key, (IGrouping<string, XElement> g) => g.ToList());
		Dictionary<string, List<XElement>> dictionary2 = (from e in mod.Elements()
			group e by e.Name.LocalName).ToDictionary((IGrouping<string, XElement> g) => g.Key, (IGrouping<string, XElement> g) => g.ToList());
		foreach (KeyValuePair<string, List<XElement>> item in dictionary2)
		{
			dictionary.TryGetValue(item.Key, out var value);
			if (value == null)
			{
				value = new List<XElement>();
			}
			List<XElement> value2 = item.Value;
			Dictionary<string, XElement> dictionary3 = new Dictionary<string, XElement>();
			List<XElement> list = new List<XElement>();
			foreach (XElement item2 in value)
			{
				string text = IdentityOf(item2);
				if (text != null && !dictionary3.ContainsKey(text))
				{
					dictionary3.Add(text, item2);
				}
				else
				{
					list.Add(item2);
				}
			}
			HashSet<XElement> hashSet = new HashSet<XElement>();
			int num = 0;
			foreach (XElement item3 in value2)
			{
				string text2 = IdentityOf(item3);
				XElement xElement = null;
				if (text2 != null && dictionary3.TryGetValue(text2, out var value3))
				{
					xElement = value3;
				}
				else if (text2 == null && num < list.Count)
				{
					xElement = list[num++];
				}
				if (xElement == null)
				{
					bool isRed = item3.DescendantsAndSelf().Any((XElement d) => RedFields.Contains(d.Name.LocalName));
					diffs.Add(new LegitFieldDiff
					{
						Owner = (text2 ?? owner),
						Field = item3.Name.LocalName + " (" + Loc.T("legit.fieldSuffixAdded") + ")",
						CleanValue = "-",
						ModValue = (text2 ?? Loc.T("legit.valueNewElement")),
						IsRed = isRed,
						AddedItemName = text2
					});
				}
				else
				{
					hashSet.Add(xElement);
					DiffElements(xElement, item3, text2 ?? owner, diffs);
				}
			}
			foreach (XElement item4 in value)
			{
				if (hashSet.Contains(item4))
				{
					continue;
				}
				string text3 = IdentityOf(item4);
				if (text3 != null)
				{
					bool isRed2 = !IsVehicleWeaponName(text3) && !IsCosmeticComponentName(text3) && item4.DescendantsAndSelf().Any((XElement d) => RedFields.Contains(d.Name.LocalName));
					diffs.Add(new LegitFieldDiff
					{
						Owner = text3,
						Field = item4.Name.LocalName + " (" + Loc.T("legit.fieldSuffixDeleted") + ")",
						CleanValue = text3,
						ModValue = "-",
						IsRed = isRed2,
						DeletedItemName = text3
					});
				}
			}
		}
		foreach (KeyValuePair<string, List<XElement>> item5 in dictionary)
		{
			if (dictionary2.ContainsKey(item5.Key))
			{
				continue;
			}
			foreach (XElement item6 in item5.Value)
			{
				string text4 = IdentityOf(item6);
				bool flag = (text4 == null || (!IsVehicleWeaponName(text4) && !IsCosmeticComponentName(text4))) && item6.DescendantsAndSelf().Any((XElement d) => RedFields.Contains(d.Name.LocalName));
				diffs.Add(new LegitFieldDiff
				{
					Owner = (text4 ?? owner),
					Field = item6.Name.LocalName + " (" + Loc.T("legit.fieldSuffixDeleted") + ")",
					CleanValue = ReadLeafValue(item6),
					ModValue = "-",
					IsRed = (flag || RedFields.Contains(item6.Name.LocalName)),
					DeletedItemName = text4
				});
			}
		}
	}

	private static bool IsVehicleWeaponName(string id)
	{
		return id.StartsWith("VEHICLE_WEAPON_", StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsCosmeticComponentName(string id)
	{
		if (id.StartsWith("COMPONENT_", StringComparison.OrdinalIgnoreCase))
		{
			return id.Contains("_VARMOD_", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static void CompareLeaf(XElement clean, XElement mod, string owner, List<LegitFieldDiff> diffs)
	{
		string localName = mod.Name.LocalName;
		bool flag = RedFields.Contains(localName);
		foreach (string an in (from n in (from a in clean.Attributes()
				select a.Name.LocalName).Union(from a in mod.Attributes()
				select a.Name.LocalName, StringComparer.OrdinalIgnoreCase)
			where !n.Equals("type", StringComparison.OrdinalIgnoreCase)
			select n).ToList())
		{
			string text = clean.Attributes().FirstOrDefault((XAttribute a) => a.Name.LocalName.Equals(an, StringComparison.OrdinalIgnoreCase))?.Value ?? "";
			string text2 = mod.Attributes().FirstOrDefault((XAttribute a) => a.Name.LocalName.Equals(an, StringComparison.OrdinalIgnoreCase))?.Value ?? "";
			if (!ValuesEqual(text, text2))
			{
				diffs.Add(new LegitFieldDiff
				{
					Owner = owner,
					Field = (an.Equals("value", StringComparison.OrdinalIgnoreCase) ? localName : (localName + "." + an)),
					CleanValue = text,
					ModValue = text2,
					DeltaPercent = DeltaPercent(text, text2),
					IsRed = flag
				});
			}
		}
		string text3 = Normalize(clean.Value);
		string text4 = Normalize(mod.Value);
		if (text3 == text4)
		{
			return;
		}
		if ((text3.Contains(' ') || text4.Contains(' ')) && !double.TryParse(text3, NumberStyles.Any, CultureInfo.InvariantCulture, out var _))
		{
			HashSet<string> hashSet = new HashSet<string>(text3.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
			HashSet<string> hashSet2 = new HashSet<string>(text4.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
			List<string> list = hashSet2.Except(hashSet).ToList();
			List<string> list2 = hashSet.Except(hashSet2).ToList();
			if (list.Count != 0 || list2.Count != 0)
			{
				bool flag2 = list.Any((string t) => RedFlagTokens.Contains(t));
				diffs.Add(new LegitFieldDiff
				{
					Owner = owner,
					Field = localName,
					CleanValue = ((list2.Count > 0) ? Loc.T("legit.tokensRemoved", ("tokens", string.Join(" ", list2))) : "-"),
					ModValue = ((list.Count > 0) ? Loc.T("legit.tokensAdded", ("tokens", string.Join(" ", list))) : "-"),
					IsRed = (flag | flag2)
				});
			}
		}
		else if (!ValuesEqual(text3, text4))
		{
			diffs.Add(new LegitFieldDiff
			{
				Owner = owner,
				Field = localName,
				CleanValue = text3,
				ModValue = text4,
				DeltaPercent = DeltaPercent(text3, text4),
				IsRed = flag
			});
		}
	}

	private static string ReadLeafValue(XElement el)
	{
		string text = el.Attribute("value")?.Value;
		if (!string.IsNullOrEmpty(text))
		{
			return text;
		}
		List<string> list = (from n in new string[3] { "x", "y", "z" }
			select el.Attribute(n)?.Value into s
			where s != null
			select s).ToList();
		if (list.Count > 0)
		{
			return string.Join(", ", list);
		}
		string text2 = Normalize(el.Value);
		if (text2.Length <= 64)
		{
			return text2;
		}
		return text2.Substring(0, 64) + "…";
	}

	private static string Normalize(string s)
	{
		return Regex.Replace(s ?? "", "\\s+", " ").Trim();
	}

	private static bool ValuesEqual(string a, string b)
	{
		a = Normalize(a);
		b = Normalize(b);
		if (string.Equals(a, b, StringComparison.Ordinal))
		{
			return true;
		}
		if (double.TryParse(a, NumberStyles.Any, CultureInfo.InvariantCulture, out var result) && double.TryParse(b, NumberStyles.Any, CultureInfo.InvariantCulture, out var result2))
		{
			return Math.Abs(result - result2) <= 1E-06 * Math.Max(1.0, Math.Max(Math.Abs(result), Math.Abs(result2)));
		}
		return false;
	}

	private static double? DeltaPercent(string a, string b)
	{
		if (double.TryParse(Normalize(a), NumberStyles.Any, CultureInfo.InvariantCulture, out var result) && double.TryParse(Normalize(b), NumberStyles.Any, CultureInfo.InvariantCulture, out var result2) && Math.Abs(result) > 1E-09)
		{
			return Math.Round((result2 - result) / Math.Abs(result) * 100.0, 1);
		}
		return null;
	}

	private static string AppendNote(string existing, string extra)
	{
		if (!string.IsNullOrEmpty(existing))
		{
			return existing + "; " + extra;
		}
		return extra;
	}

	private static void FinalizeReport(LegitReport report)
	{
		report.Findings = (from f in report.Findings
			group f by f.Change + "|" + f.Path.ToLowerInvariant() into g
			select g.First() into f
			orderby f.Severity descending
			select f).ThenBy((LegitFileFinding f) => f.Path, StringComparer.OrdinalIgnoreCase).ToList();
		report.DangerCount = Enumerable.Count(report.Findings, (LegitFileFinding f) => f.Severity == LegitSeverity.Danger);
		report.WarningCount = Enumerable.Count(report.Findings, (LegitFileFinding f) => f.Severity == LegitSeverity.Warning);
		report.ChangedCount = Enumerable.Count(report.Findings, (LegitFileFinding f) => f.Change == "changed");
		report.AddedCount = Enumerable.Count(report.Findings, (LegitFileFinding f) => f.Change == "added");
		report.DeletedCount = Enumerable.Count(report.Findings, (LegitFileFinding f) => f.Change == "deleted");
		List<string> verdictReasons = report.VerdictReasons;
		List<LegitFileFinding> list = report.Findings.Where((LegitFileFinding f) => f.Severity == LegitSeverity.Danger).ToList();
		if (list.Count > 0)
		{
			report.Verdict = LegitVerdictKind.Danger;
			report.VerdictTitle = Loc.T("legit.verdictDangerTitle");
			List<LegitFieldDiff> source = list.SelectMany((LegitFileFinding f) => f.FieldDiffs.Where((LegitFieldDiff d) => d.IsRed)).ToList();
			List<string> list2 = source.Select((LegitFieldDiff d) => FieldCategory(d.Field)).Distinct().ToList();
			List<string> list3 = (from d in source
				where d.Owner.StartsWith("WEAPON_", StringComparison.OrdinalIgnoreCase)
				select d.Owner).Distinct().ToList();
			if (list2.Count > 0)
			{
				verdictReasons.Add(Loc.T("legit.reasonShootingValuesTouched", ("cats", string.Join(", ", list2))));
			}
			if (list3.Count > 0)
			{
				verdictReasons.Add(Loc.T("legit.reasonWeaponsChanged", ("count", list3.Count), ("names", string.Join(", ", list3.Take(8)) + ((list3.Count > 8) ? "…" : ""))));
			}
			LegitFieldDiff legitFieldDiff = (from d in source
				where d.DeltaPercent.HasValue
				orderby (!(Math.Abs(100.0 + d.DeltaPercent.Value) < Math.Abs(d.DeltaPercent.Value))) ? 1 : 0
				orderby Math.Abs(d.DeltaPercent.Value) descending
				select d).FirstOrDefault();
			if (legitFieldDiff != null)
			{
				verdictReasons.Add(Loc.T("legit.reasonWorstDeviation", ("owner", legitFieldDiff.Owner), ("field", legitFieldDiff.Field), ("clean", legitFieldDiff.CleanValue), ("mod", legitFieldDiff.ModValue), ("delta", ((legitFieldDiff.DeltaPercent > 0.0) ? "+" : "") + legitFieldDiff.DeltaPercent)));
			}
			foreach (LegitFileFinding item in list.Where((LegitFileFinding f) => f.FieldDiffs.Count == 0).Take(4))
			{
				verdictReasons.Add(item.Path + " - " + item.Note);
			}
			report.VerdictText = Loc.T("legit.verdictDangerTextHead") + " " + ((list2.Count > 0) ? (Loc.T("legit.verdictDangerTextCats", ("cats", string.Join(", ", list2))) + " ") : "") + Loc.T("legit.verdictDangerTextTail");
		}
		else if (report.Findings.Any((LegitFileFinding f) => f.Severity == LegitSeverity.Warning))
		{
			report.Verdict = LegitVerdictKind.Mixed;
			report.VerdictTitle = Loc.T("legit.verdictMixedTitle");
			List<LegitFileFinding> source2 = report.Findings.Where((LegitFileFinding f) => f.Severity == LegitSeverity.Warning).ToList();
			List<LegitFileFinding> list4 = source2.Where((LegitFileFinding f) => f.WeaponRelated).ToList();
			if (list4.Count > 0)
			{
				verdictReasons.Add(Loc.T("legit.reasonWeaponFilesChangedValuesOk", ("count", list4.Count)));
			}
			List<LegitFileFinding> list5 = source2.Where((LegitFileFinding f) => f.WorldRelated && !f.WeaponRelated).ToList();
			if (list5.Count > 0)
			{
				verdictReasons.Add(Loc.T("legit.reasonWorldCollision", ("count", list5.Count), ("names", string.Join(", ", from s in list5.Take(5)
					select LeafOf(s.Path)) + ((list5.Count > 5) ? "…" : ""))));
			}
			List<LegitFileFinding> list6 = source2.Where((LegitFileFinding f) => !f.WeaponRelated && !f.WorldRelated).ToList();
			if (list6.Count > 0)
			{
				verdictReasons.Add(Loc.T("legit.reasonStrangeFiles", ("count", list6.Count), ("names", string.Join(", ", from s in list6.Take(5)
					select LeafOf(s.Path)) + ((list6.Count > 5) ? "…" : ""))));
			}
			if (report.Unverified.Count > 0)
			{
				verdictReasons.Add(Loc.T("legit.reasonUnverified", ("count", report.Unverified.Count)));
			}
			report.VerdictText = Loc.T("legit.verdictMixedText");
		}
		else
		{
			report.Verdict = LegitVerdictKind.Safe;
			report.VerdictTitle = Loc.T("legit.verdictSafeTitle");
			int num = Enumerable.Count(report.Findings, (LegitFileFinding f) => f.Severity == LegitSeverity.Visual);
			int num2 = Enumerable.Count(report.Findings, (LegitFileFinding f) => f.FormatOnly);
			int num3 = Enumerable.Count(report.Findings, (LegitFileFinding f) => f.Severity == LegitSeverity.Neutral && f.WeaponRelated);
			if (num > 0)
			{
				verdictReasons.Add(Loc.T("legit.reasonVisualOnly", ("count", num)));
			}
			if (num3 > 0)
			{
				verdictReasons.Add(Loc.T("legit.reasonWeaponFilesChangedAllValuesOk", ("count", num3)));
			}
			if (num2 > 0)
			{
				verdictReasons.Add(Loc.T("legit.reasonFormattingOnlyFiles", ("count", num2)));
			}
			if (report.Findings.Count == 0)
			{
				verdictReasons.Add(Loc.T("legit.reasonNoDifferencesAtAll"));
			}
			if (num3 == 0)
			{
				verdictReasons.Add(Loc.T("legit.reasonCombatFilesUntouched"));
			}
			report.VerdictText = ((num3 > 0) ? Loc.T("legit.verdictSafeTextGuns") : Loc.T("legit.verdictSafeTextVisual"));
		}
	}

	private static string LeafOf(string path)
	{
		string text = path.Replace('\\', '/');
		if (!text.Contains('/'))
		{
			return text;
		}
		string text2 = text;
		int num = text.LastIndexOf('/') + 1;
		return text2.Substring(num, text2.Length - num);
	}
}
