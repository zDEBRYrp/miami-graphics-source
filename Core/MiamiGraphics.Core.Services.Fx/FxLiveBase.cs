using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.TracerPreview;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxLiveBase
{
	public sealed class LivePack
	{
		public JsonElement Pack { get; init; }

		public Dictionary<string, string> Tex { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

		public string Label { get; init; } = "";

		public JsonElement? Donors { get; init; }
	}

	public const string CodeVersion = "fxlive-1";

	public const string BloodFxPath = "common/data/effects/bloodfx.dat";

	private static (string Key, FxLiveBase Base)? _cache;

	private static readonly object Lock = new object();

	public string GtaRoot { get; private init; } = "";

	public string UpdateRpf { get; private init; } = "";

	public string Edition { get; private init; } = "unknown";

	public string? GameBuild { get; private init; }

	public FxWeaponMetas.UpdateIndex Index { get; private init; } = new FxWeaponMetas.UpdateIndex();

	public FxVanillaTable Vanilla { get; private init; } = new FxVanillaTable();

	public FxMetaScan Metas { get; private init; } = new FxMetaScan();

	public List<FxLiveCore> Cores { get; } = new List<FxLiveCore>();

	public byte[]? Clip { get; private set; }

	public Dictionary<string, string> Mods { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public string? VisualSettings { get; private set; }

	public byte[]? BloodFx { get; private set; }

	public string? ExplosionFx { get; private set; }

	public static string ResolveUpdateRpf(string gtaRoot)
	{
		return Path.Combine(gtaRoot, "update", "update.rpf");
	}

	public static (string Edition, string? Build) GameInfo(string gtaRoot)
	{
		try
		{
			string text = Path.Combine(gtaRoot, "GTA5_Enhanced.exe");
			string text2 = Path.Combine(gtaRoot, "GTA5.exe");
			string item;
			if (File.Exists(text2))
			{
				item = "legacy";
			}
			else
			{
				item = (File.Exists(text) ? "enhanced" : "unknown");
			}
			string text3;
			if (File.Exists(text2))
			{
				text3 = text2;
			}
			else
			{
				text3 = (File.Exists(text) ? text : null);
			}
			string item2 = ((text3 == null) ? null : FileVersionInfo.GetVersionInfo(text3).FileVersion?.Replace(", ", "."));
			return (Edition: item, Build: item2);
		}
		catch
		{
			return (Edition: "unknown", Build: null);
		}
	}

	public static FxLiveBase Read(string gtaRoot, FxFlags flags, bool fresh = false)
	{
		string text = ResolveUpdateRpf(gtaRoot);
		if (!File.Exists(text))
		{
			throw new FxException("gtaNotFound");
		}
		FileInfo fileInfo = new FileInfo(text);
		string text2 = $"{text}|{fileInfo.Length}|{fileInfo.LastWriteTimeUtc.Ticks}|{"fxlive-1"}|{flags.DlcMount}|{flags.Shotgun}";
		lock (Lock)
		{
			if (!fresh)
			{
				(string, FxLiveBase)? cache = _cache;
				if (cache.HasValue)
				{
					(string, FxLiveBase) valueOrDefault = cache.GetValueOrDefault();
					if (valueOrDefault.Item1 == text2)
					{
						return valueOrDefault.Item2;
					}
				}
			}
		}
		var (edition, text3) = GameInfo(gtaRoot);
		FxWeaponMetas.UpdateIndex updateIndex;
		try
		{
			updateIndex = FxWeaponMetas.IndexUpdate(text);
		}
		catch (Exception ex)
		{
			throw new FxException("busy", ("message", ex.Message));
		}
		FxVanillaTable vanilla = FxVanillaTable.Load(gtaRoot, text, text3 ?? "unknown", FxState.CacheDir);
		FxLiveBase fxLiveBase = new FxLiveBase
		{
			GtaRoot = gtaRoot,
			UpdateRpf = text,
			Edition = edition,
			GameBuild = text3,
			Index = updateIndex,
			Vanilla = vanilla,
			Metas = FxWeaponMetas.Scan(updateIndex, gtaRoot, vanilla, flags.DlcMount, flags.Shotgun)
		};
		List<string> internalPaths = LiveFxWorkspace.CorePaths.Append("common/data/effects/ptxclipregions.dat").Append("common/data/visualsettings.dat").Append("common/data/effects/bloodfx.dat")
			.Append("common/data/effects/explosionfx.dat")
			.Concat(updateIndex.Paths.Where(FxKillWriter.IsModsPath))
			.ToList();
		Dictionary<string, byte[]> dictionary = PatchCustomizationSupport.ExtractManyFromArchive(text, internalPaths);
		string[] corePaths = LiveFxWorkspace.CorePaths;
		foreach (string text4 in corePaths)
		{
			if (dictionary.TryGetValue(text4, out var value) && value.Length != 0)
			{
				fxLiveBase.Cores.Add(new FxLiveCore
				{
					Path = text4,
					Kind = KindOf(text4),
					Bytes = value,
					Version = FxYptXml.ResourceVersion(value)
				});
			}
		}
		foreach (string item in fxLiveBase.OverlayArchives())
		{
			byte[] array = PatchCustomizationSupport.TryExtractLiveFileBytes(text, item + "/core.ypt");
			if (array != null && array.Length > 0)
			{
				fxLiveBase.Cores.Add(new FxLiveCore
				{
					Path = item + "/core.ypt",
					Kind = "overlay",
					Bytes = array,
					Version = FxYptXml.ResourceVersion(array)
				});
			}
		}
		string key;
		byte[] value2;
		if (fxLiveBase.Cores.Count == 0)
		{
			foreach (KeyValuePair<string, byte[]> item2 in LiveFxWorkspace.CleanQualityArchives(FxVanillaTable.CleanUpdateRpf()))
			{
				item2.Deconstruct(out key, out value2);
				string text5 = key;
				byte[] array2 = LiveFxWorkspace.CoreOfArchive(value2, Path.GetFileName(text5));
				fxLiveBase.Cores.Add(new FxLiveCore
				{
					Path = text5 + "/core.ypt",
					Kind = KindOf(text5),
					Bytes = array2,
					Version = FxYptXml.ResourceVersion(array2),
					Restored = true
				});
			}
		}
		if (dictionary.TryGetValue("common/data/effects/ptxclipregions.dat", out var value3))
		{
			fxLiveBase.Clip = value3;
		}
		if (dictionary.TryGetValue("common/data/visualsettings.dat", out var value4))
		{
			fxLiveBase.VisualSettings = FxVisualSettings.Decode(value4);
		}
		if (dictionary.TryGetValue("common/data/effects/bloodfx.dat", out var value5))
		{
			fxLiveBase.BloodFx = value5;
		}
		try
		{
			byte[] array3 = ((dictionary.TryGetValue("common/data/effects/explosionfx.dat", out var value6) && value6.Length != 0) ? value6 : PatchCustomizationSupport.GetVanillaBytesWithCommonRpf(gtaRoot, "common/data/effects/explosionfx.dat"));
			if (array3 != null && array3.Length > 0)
			{
				fxLiveBase.ExplosionFx = Encoding.Latin1.GetString(array3);
			}
		}
		catch (Exception ex2)
		{
			Console.WriteLine("[FxLive] explosionfx.dat не прочитан: " + ex2.Message);
		}
		foreach (KeyValuePair<string, byte[]> item3 in dictionary)
		{
			item3.Deconstruct(out key, out value2);
			string text6 = key;
			byte[] b = value2;
			if (FxKillWriter.IsModsPath(text6))
			{
				fxLiveBase.Mods[Norm(text6)] = FxWeaponMetas.Decode(b);
			}
		}
		lock (Lock)
		{
			_cache = (text2, fxLiveBase);
			return fxLiveBase;
		}
	}

	public static void Invalidate()
	{
		lock (Lock)
		{
			_cache = null;
		}
	}

	public List<string> OverlayArchives()
	{
		byte[] array = PatchCustomizationSupport.TryExtractLiveFileBytes(UpdateRpf, "content.xml");
		if (array == null || array.Length <= 0)
		{
			return new List<string>();
		}
		HashSet<string> quality = new HashSet<string>(TracerCoreResolver.QualityArchives, StringComparer.OrdinalIgnoreCase);
		return (from c in HitFxGraftService.OverlayCoreCandidates(array, Index.Paths)
			where !quality.Contains(Norm(c))
			select c).ToList();
	}

	public static string KindOf(string corePath)
	{
		if (!corePath.Contains("ptfx_hi.rpf", StringComparison.OrdinalIgnoreCase))
		{
			if (!corePath.Contains("ptfx_lo.rpf", StringComparison.OrdinalIgnoreCase))
			{
				if (!corePath.StartsWith("x64/patch/data/effects/ptfx.rpf", StringComparison.OrdinalIgnoreCase))
				{
					return "overlay";
				}
				return "ptfx";
			}
			return "lo";
		}
		return "hi";
	}

	public static string Norm(string p)
	{
		return p.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
	}

	public FxLiveCore? CoreFor(int quality)
	{
		FxLiveCore fxLiveCore = Cores.FirstOrDefault((FxLiveCore c) => c.Kind == "overlay");
		if (fxLiveCore != null)
		{
			return fxLiveCore;
		}
		string kind;
		if (quality <= 0)
		{
			kind = "lo";
		}
		else
		{
			kind = ((quality >= 2) ? "hi" : "ptfx");
		}
		return Cores.FirstOrDefault((FxLiveCore c) => c.Kind == kind) ?? Cores.FirstOrDefault((FxLiveCore c) => c.Kind == "ptfx");
	}

	public Dictionary<string, string> TracerFx()
	{
		return Metas.Weapons.Values.Where((FxWeaponMeta w) => w.Value.TracerFx != null).ToDictionary((FxWeaponMeta w) => w.Id, (FxWeaponMeta w) => w.Value.TracerFx, StringComparer.Ordinal);
	}

	public LivePack? BuildLivePack(int quality, string? reduxName)
	{
		FxLiveCore fxLiveCore = CoreFor(quality);
		byte[] array = Clip ?? PatchCustomizationSupport.GetVanillaBytesWithCommonRpf(GtaRoot, "common/data/effects/ptxclipregions.dat");
		if (fxLiveCore == null || array == null)
		{
			return null;
		}
		Dictionary<string, string> dictionary = TracerFx();
		TracerPackBuilder.Pack pack = TracerPack(fxLiveCore.Bytes, array, dictionary, dictionary.Values);
		if (pack.CoreUnparsed)
		{
			return null;
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(pack.Json);
		Dictionary<string, string> tex = pack.Textures.ToDictionary((KeyValuePair<string, byte[]> kv) => kv.Key, (KeyValuePair<string, byte[]> kv) => "data:image/png;base64," + Convert.ToBase64String(kv.Value), StringComparer.Ordinal);
		JsonElement? donors = null;
		try
		{
			donors = BuildDonors(quality, fxLiveCore.Bytes, array, tex);
		}
		catch (Exception ex)
		{
			Console.WriteLine("[FxLive] доноры кадра не собрались: " + ex.Message);
		}
		return new LivePack
		{
			Pack = jsonDocument.RootElement.Clone(),
			Tex = tex,
			Label = Label(reduxName),
			Donors = donors
		};
	}

	private static TracerPackBuilder.Pack TracerPack(byte[] core, byte[] clip, IReadOnlyDictionary<string, string> tracerFx, IEnumerable<string> extras)
	{
		return FxHudPrimary.TryTracerPack(core, clip, tracerFx, extras) ?? TracerPackBuilder.BuildPack(core, clip, tracerFx, null, null, extras);
	}

	private static JsonElement? BuildDonors(int quality, byte[] liveCore, byte[] liveClip, Dictionary<string, string> tex)
	{
		byte[] array = null;
		byte[] array2 = null;
		string text = FxVanillaTable.CleanUpdateRpf();
		if (text != null)
		{
			try
			{
				array = PatchCustomizationSupport.GetBytesFromArchiveExactPath(text, TracerPackBuilder.VanillaCorePath(Math.Clamp(quality, 0, 2)));
				array2 = PatchCustomizationSupport.GetBytesFromArchiveExactPath(text, "common/data/effects/ptxclipregions.dat");
			}
			catch
			{
				array = null;
			}
		}
		if (array == null || array.Length <= 0)
		{
			array = liveCore;
			array2 = liveClip;
		}
		string[] extras = new string[4] { "bullet_tracer", "bullet_tracer_mg", "bullet_tracer_railgun", "bullet_tracer_jet" };
		TracerPackBuilder.Pack pack = TracerPack(array, (array2 != null && array2.Length > 0) ? array2 : liveClip, new Dictionary<string, string>(StringComparer.Ordinal), extras);
		if (pack.CoreUnparsed)
		{
			return null;
		}
		foreach (var (key, inArray) in pack.Textures)
		{
			tex.TryAdd(key, "data:image/png;base64," + Convert.ToBase64String(inArray));
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(pack.Json);
		JsonElement rootElement = jsonDocument.RootElement;
		return JsonSerializer.SerializeToElement(new Dictionary<string, JsonElement>(StringComparer.Ordinal)
		{
			["effects"] = rootElement.GetProperty("effects").Clone(),
			["tex"] = rootElement.GetProperty("tex").Clone()
		});
	}

	public string Label(string? reduxName)
	{
		int num = 0;
		int num2 = 0;
		(string, string, string)[] weapons = TracerPackBuilder.Weapons;
		for (int i = 0; i < weapons.Length; i++)
		{
			string item = weapons[i].Item2;
			if (!Metas.Weapons.TryGetValue(item, out FxWeaponMeta value))
			{
				continue;
			}
			string text = FxWeaponMetas.OwnerOf(value.Value.TracerFx, Vanilla.Get(item)?.TracerFx);
			if (!(text == "mg"))
			{
				if (text == "redux")
				{
					num2++;
				}
			}
			else
			{
				num++;
			}
		}
		List<string> list = new List<string>();
		if (!string.IsNullOrWhiteSpace(reduxName))
		{
			list.Add(reduxName.Trim());
		}
		else if (num2 > 0)
		{
			list.Add(Loc.T("fxWorkshop.plan.liveRedux"));
		}
		if (num > 0)
		{
			list.Add(Loc.T("fxWorkshop.plan.liveOurs"));
		}
		if (list.Count == 0)
		{
			return Loc.T("fxWorkshop.plan.liveVanilla");
		}
		return string.Join(Loc.T("fxWorkshop.plan.and"), list);
	}
}
