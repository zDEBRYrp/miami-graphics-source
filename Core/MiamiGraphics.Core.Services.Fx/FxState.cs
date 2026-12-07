using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services.KillFx;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxState
{
	public const int WorksLimit = 100;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNameCaseInsensitive = true
	};

	private static readonly Regex WorkId = new Regex("^fx_[a-z0-9]{1,24}$", RegexOptions.CultureInvariant);

	private static Tuple<string, bool>? _hitsLost;

	internal static string? RootOverride { get; set; }

	public static string Root
	{
		get
		{
			string? obj = RootOverride ?? AppDataRoot.Dir("fx_workshop");
			Directory.CreateDirectory(obj);
			return obj;
		}
	}

	public static string CacheDir => Path.Combine(Root, "cache");

	public static string WorksDir => Path.Combine(Root, "works");

	private static string InstalledPath => Path.Combine(Root, "installed.json");

	private static string DraftPath => Path.Combine(Root, "draft.json");

	public static FxInstalled? ReadInstalled()
	{
		try
		{
			if (!File.Exists(InstalledPath))
			{
				return null;
			}
			FxInstalled fxInstalled = JsonSerializer.Deserialize<FxInstalled>(File.ReadAllText(InstalledPath), Json);
			if (fxInstalled == null)
			{
				return null;
			}
			fxInstalled.Files = new Dictionary<string, FxFileRecord>(fxInstalled.Files ?? new Dictionary<string, FxFileRecord>(), StringComparer.OrdinalIgnoreCase);
			FxInstalled fxInstalled2 = fxInstalled;
			if (fxInstalled2.SlotOf == null)
			{
				Dictionary<string, string> dictionary = (fxInstalled2.SlotOf = new Dictionary<string, string>());
			}
			fxInstalled2 = fxInstalled;
			if (fxInstalled2.MetaJournal == null)
			{
				List<FxMetaJournalEntry> list = (fxInstalled2.MetaJournal = new List<FxMetaJournalEntry>());
			}
			fxInstalled2 = fxInstalled;
			if (fxInstalled2.KillJournal == null)
			{
				List<FxKillJournalEntry> list3 = (fxInstalled2.KillJournal = new List<FxKillJournalEntry>());
			}
			fxInstalled2 = fxInstalled;
			if (fxInstalled2.VsJournal == null)
			{
				List<FxVsJournalEntry> list5 = (fxInstalled2.VsJournal = new List<FxVsJournalEntry>());
			}
			fxInstalled2 = fxInstalled;
			if (fxInstalled2.Parts == null)
			{
				List<string> list7 = (fxInstalled2.Parts = new List<string>());
			}
			return fxInstalled;
		}
		catch (Exception ex)
		{
			Console.WriteLine("[FxState] installed.json не прочитан: " + ex.Message);
			return null;
		}
	}

	public static void WriteInstalled(FxInstalled i)
	{
		WriteAtomic(InstalledPath, JsonSerializer.Serialize(i, Json));
	}

	public static void DeleteInstalled()
	{
		try
		{
			if (File.Exists(InstalledPath))
			{
				File.Delete(InstalledPath);
			}
		}
		catch
		{
		}
	}

	public static void ForgetInstalledAfterCleanGame()
	{
		DeleteInstalled();
		FxJournal.DeleteAll();
		FxAmmoStore.Write(null);
		FxLampFxStore.Write(null);
	}

	public static FxInstalledStatus Status(FxInstalled inst, IReadOnlyDictionary<string, byte[]> live, string? gameBuild, IReadOnlyDictionary<string, FxTracerValue>? liveWeapons, bool? slotsInCores)
	{
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.Ordinal);
		int num = 0;
		bool flag = inst.Parts.Contains("killSign");
		foreach (KeyValuePair<string, FxFileRecord> file in inst.Files)
		{
			file.Deconstruct(out var key, out var value);
			string text = key;
			FxFileRecord fxFileRecord = value;
			if (((fxFileRecord.Part == "ammoHud") & flag) && live.TryGetValue(text, out byte[] value2) && FxJournal.Sha(value2) != fxFileRecord.Written && !FxKillSignBuilder.HasHudSign(value2))
			{
				num++;
				sortedSet.Add("killSign");
				continue;
			}
			key = fxFileRecord.Part;
			bool flag2;
			switch (key)
			{
			case "ammo":
			case "ammoHud":
			case "lampFx":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			if (flag2)
			{
				continue;
			}
			string text2 = (live.TryGetValue(text, out byte[] value3) ? FxJournal.Sha(value3) : null);
			if ((!(text2 == fxFileRecord.Written) || HitsFieldsLost(text, text2, value3)) && (!(fxFileRecord.Part == "killSign") || fxFileRecord.Key == null || value3 == null || !(FxKillSignBuilder.StampIn(value3) == FxKillSignBuilder.StampOfKey(fxFileRecord.Key))))
			{
				num++;
				if (fxFileRecord.Part.Length > 0)
				{
					sortedSet.Add(fxFileRecord.Part);
				}
			}
		}
		int num2 = 0;
		if (liveWeapons != null)
		{
			foreach (FxMetaJournalEntry item in inst.MetaJournal)
			{
				if (!liveWeapons.TryGetValue(item.Weapon, out FxTracerValue value4) || !Same(value4, item.Wrote))
				{
					num2++;
				}
			}
		}
		bool flag3 = gameBuild != null && inst.GameBuild != null && gameBuild != inst.GameBuild;
		string text3;
		if ((inst.SlotOf.Count > 0 && slotsInCores == false) || (flag3 && num > 0))
		{
			text3 = "lost";
		}
		else
		{
			text3 = ((num > 0) ? "drift" : "ok");
		}
		return new FxInstalledStatus
		{
			DocHash = inst.DocHash,
			Doc = inst.Doc,
			At = inst.At,
			Parts = inst.Parts.ToList(),
			Status = text3,
			DriftParts = ((text3 == "ok") ? new List<string>() : sortedSet.ToList()),
			DriftWeapons = num2,
			GameBuild = inst.GameBuild
		};
	}

	private static bool HitsFieldsLost(string path, string? sha, byte[]? bytes)
	{
		if (sha == null || bytes == null || FxLiveBase.Norm(path) != FxLiveBase.Norm("x64/textures/graphics.ytd"))
		{
			return false;
		}
		Tuple<string, bool> hitsLost = _hitsLost;
		if (hitsLost != null && hitsLost.Item1 == sha)
		{
			return hitsLost.Item2;
		}
		bool flag = FxHitsTexture.FieldsLost(bytes);
		_hitsLost = Tuple.Create(sha, flag);
		return flag;
	}

	public static bool Same(FxTracerValue a, FxTracerValue b)
	{
		if (string.Equals(a.TracerFx ?? "", b.TracerFx ?? "", StringComparison.OrdinalIgnoreCase) && Near(a.Sp, b.Sp))
		{
			return Near(a.Mp, b.Mp);
		}
		return false;
	}

	private static bool Near(double? x, double? y)
	{
		if (x.HasValue && y.HasValue)
		{
			return Math.Abs(x.Value - y.Value) < 5E-07;
		}
		return x == y;
	}

	public static string? Load(string id)
	{
		string text = PathOf(id);
		try
		{
			return (text != null && File.Exists(text)) ? File.ReadAllText(text, Encoding.UTF8) : null;
		}
		catch
		{
			return null;
		}
	}

	public static FxWorkMeta Save(string id, string docJson)
	{
		string path = PathOf(id) ?? throw new FxException("workId");
		using (JsonDocument jsonDocument = JsonDocument.Parse(docJson))
		{
			if (jsonDocument.RootElement.ValueKind != JsonValueKind.Object)
			{
				throw new FxException("workId");
			}
		}
		if (id != "draft" && !File.Exists(path) && List().Count >= 100)
		{
			throw new FxException("worksLimit", ("count", 100));
		}
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		WriteAtomic(path, docJson);
		return MetaOf(id, docJson);
	}

	public static void Delete(string id)
	{
		string text = PathOf(id);
		try
		{
			if (text != null && File.Exists(text))
			{
				File.Delete(text);
			}
		}
		catch
		{
		}
	}

	public static List<FxWorkMeta> List()
	{
		List<FxWorkMeta> list = new List<FxWorkMeta>();
		try
		{
			if (!Directory.Exists(WorksDir))
			{
				return list;
			}
			foreach (string item in Directory.EnumerateFiles(WorksDir, "fx_*.json"))
			{
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(item);
				if (WorkId.IsMatch(fileNameWithoutExtension))
				{
					try
					{
						list.Add(MetaOf(fileNameWithoutExtension, File.ReadAllText(item, Encoding.UTF8)));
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
		return list.OrderByDescending((FxWorkMeta m) => m.UpdatedAt).ToList();
	}

	private static FxWorkMeta MetaOf(string id, string json)
	{
		FxDoc fxDoc = FxDoc.Parse(json, lab: true);
		return new FxWorkMeta(id, fxDoc.Name, fxDoc.UpdatedAt, fxDoc.Parts());
	}

	private static string? PathOf(string id)
	{
		if (id == "draft")
		{
			return DraftPath;
		}
		if (!WorkId.IsMatch(id))
		{
			return null;
		}
		return Path.Combine(WorksDir, id + ".json");
	}

	private static void WriteAtomic(string path, string text)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		File.WriteAllText(path + ".tmp", text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		File.Move(path + ".tmp", path, overwrite: true);
	}

	public static FxWorkshopInfo Describe(string? gtaRoot, FxFlags flags, bool lab, bool light)
	{
		FxWorkshopInfo fxWorkshopInfo = new FxWorkshopInfo
		{
			Lab = lab,
			Flags = flags
		};
		if (string.IsNullOrWhiteSpace(gtaRoot) || !File.Exists(FxLiveBase.ResolveUpdateRpf(gtaRoot)))
		{
			return fxWorkshopInfo;
		}
		fxWorkshopInfo.GtaFound = true;
		(string Edition, string? Build) tuple = FxLiveBase.GameInfo(gtaRoot);
		string item = tuple.Edition;
		string item2 = tuple.Build;
		fxWorkshopInfo.Edition = item;
		fxWorkshopInfo.GameBuild = item2;
		FxInstalled fxInstalled = ReadInstalled();
		if (light)
		{
			if (fxInstalled != null)
			{
				Dictionary<string, byte[]> live = PatchCustomizationSupport.ExtractManyFromArchive(FxLiveBase.ResolveUpdateRpf(gtaRoot), fxInstalled.Files.Keys);
				fxWorkshopInfo.Installed = Status(fxInstalled, live, item2, null, null);
			}
			return fxWorkshopInfo;
		}
		FxLiveBase fxLiveBase = FxLiveBase.Read(gtaRoot, flags);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string text = FxVanillaTable.CleanUpdateRpf();
		bool value = true;
		foreach (FxLiveCore core in fxLiveBase.Cores)
		{
			HashSet<string> names = FxYptXml.EffectNames(core.Bytes);
			hashSet.UnionWith(names);
			bool ok = core.Version == 68 && names.Count > 0;
			int slots = Enumerable.Count(names, FxSlotBuilder.IsSlotEntry);
			if (fxInstalled != null && fxInstalled.SlotOf.Count > 0 && fxInstalled.SlotOf.Values.Any((string v) => !names.Contains(v)))
			{
				value = false;
			}
			fxWorkshopInfo.Cores.Add(new FxCoreInfo
			{
				Path = core.Path,
				Kind = core.Kind,
				Ok = ok,
				DonorOk = (text != null),
				Slots = slots,
				Note = ((core.Kind == "ptfx" && !fxLiveBase.Cores.Any((FxLiveCore x) => x.Kind == "hi")) ? "noHi" : null)
			});
		}
		IEnumerable<string> enumerable = fxInstalled?.SlotOf.Values;
		HashSet<string> hashSet2 = new HashSet<string>(enumerable ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		foreach (FxWeaponMeta value2 in fxLiveBase.Metas.Weapons.Values)
		{
			string tracerFx = value2.Value.TracerFx;
			string text2 = FxWeaponMetas.OwnerOf(tracerFx, fxLiveBase.Vanilla.Get(value2.Id)?.TracerFx);
			if (text2 == "redux")
			{
				fxWorkshopInfo.OtherGuns.Add(value2.Id);
			}
			if (!string.IsNullOrEmpty(tracerFx) && ((tracerFx.StartsWith("mg_tracer_", StringComparison.OrdinalIgnoreCase) && !hashSet2.Contains(tracerFx)) || (text2 == "redux" && !FxVanillaTable.CoreTracers.Contains(tracerFx) && !hashSet.Contains(tracerFx))))
			{
				fxWorkshopInfo.Orphans++;
			}
		}
		List<FxKillJournalEntry> journal = fxInstalled?.KillJournal ?? new List<FxKillJournalEntry>();
		(KillFxInfo Info, bool Ours) tuple2 = FxKillWriter.Status(fxLiveBase.Mods, journal);
		KillFxInfo item3 = tuple2.Info;
		bool item4 = tuple2.Ours;
		fxWorkshopInfo.KillStatus = ((fxLiveBase.Mods.Count == 0) ? "missing" : item3.Status);
		fxWorkshopInfo.KillCopies = item3.Occurrences.Count;
		fxWorkshopInfo.KillOurs = item4;
		fxWorkshopInfo.KillEmpty = item3.Looks.Contains("empty");
		if (fxInstalled != null)
		{
			Dictionary<string, byte[]> live2 = PatchCustomizationSupport.ExtractManyFromArchive(fxLiveBase.UpdateRpf, fxInstalled.Files.Keys.ToList());
			Dictionary<string, FxTracerValue> liveWeapons = fxLiveBase.Metas.Weapons.Values.ToDictionary((FxWeaponMeta w) => w.Id, (FxWeaponMeta w) => w.Value, StringComparer.Ordinal);
			fxWorkshopInfo.Installed = Status(fxInstalled, live2, item2, liveWeapons, (fxInstalled.SlotOf.Count > 0) ? new bool?(value) : ((bool?)null));
		}
		return fxWorkshopInfo;
	}

	public static List<FxWeaponRow> Weapons(string gtaRoot, FxFlags flags)
	{
		FxLiveBase fxLiveBase = FxLiveBase.Read(gtaRoot, flags);
		List<FxWeaponRow> list = new List<FxWeaponRow>();
		foreach (FxWeaponMeta value in fxLiveBase.Metas.Weapons.Values)
		{
			FxTracerValue fxTracerValue = fxLiveBase.Vanilla.Get(value.Id);
			list.Add(new FxWeaponRow
			{
				Id = value.Id,
				Group = value.Group,
				Current = new FxWeaponCurrent
				{
					TracerFx = (string.IsNullOrEmpty(value.Value.TracerFx) ? null : value.Value.TracerFx),
					Sp = value.Value.Sp,
					Mp = value.Value.Mp,
					Owner = FxWeaponMetas.OwnerOf(value.Value.TracerFx, fxTracerValue?.TracerFx)
				},
				Vanilla = ((fxTracerValue == null) ? null : new FxWeaponVanilla
				{
					TracerFx = (string.IsNullOrEmpty(fxTracerValue.TracerFx) ? null : fxTracerValue.TracerFx),
					Sp = (fxTracerValue.Sp ?? 0.15),
					Mp = (fxTracerValue.Mp ?? 0.75)
				}),
				Reachable = value.Reachable,
				Reason = value.Reason,
				Source = value.Source
			});
		}
		return list;
	}

	public static void ClearCoreCache()
	{
		try
		{
			if (!Directory.Exists(CacheDir))
			{
				return;
			}
			foreach (string item in Directory.EnumerateFiles(CacheDir, "*.ypt"))
			{
				try
				{
					File.Delete(item);
				}
				catch
				{
				}
			}
			foreach (string item2 in Directory.EnumerateFiles(CacheDir, "fire_pack_*.json"))
			{
				try
				{
					File.Delete(item2);
				}
				catch
				{
				}
			}
			foreach (string item3 in Directory.EnumerateDirectories(CacheDir, "blood_*"))
			{
				try
				{
					Directory.Delete(item3, recursive: true);
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
	}
}
