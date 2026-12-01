using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Fx;

internal sealed class FxPrepared
{
	public FxDoc Doc = new FxDoc();

	public string DocHash = "";

	public FxLiveBase Live;

	public FxInstalled? Installed;

	public bool Heal;

	public Dictionary<string, string> SlotOf = new Dictionary<string, string>(StringComparer.Ordinal);

	public List<FxSlot> Slots = new List<FxSlot>();

	public FxSlotOptions SlotOptions = new FxSlotOptions();

	public string CoresSig = "";

	public bool CoresChange;

	public HashSet<string> Intact = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public HashSet<string> BaseAbsent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> MetaTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public List<FxMetaJournalEntry> MetaJournal = new List<FxMetaJournalEntry>();

	public Dictionary<string, string> HealedBase = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, FxTracerValue> WantWeapons = new Dictionary<string, FxTracerValue>(StringComparer.Ordinal);

	public int WeaponsChanged;

	public Dictionary<string, string> ModsBase = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> ModsTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public FxKillResult Kill = new FxKillResult();

	public bool KillSkipped;

	public string? VsText;

	public FxVisualSettings.Result? Vs;

	public byte[]? HitsTexBytes;

	public bool HitsTexRestore;

	public Dictionary<string, double> VsWant = new Dictionary<string, double>(StringComparer.Ordinal);

	public string? BloodMode;

	public Dictionary<string, List<string>> HitExpect = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

	public SortedDictionary<string, string> HitTextures = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public bool HitTuneRan;

	public int HitClonesPlanned;

	public List<string> HitElsewhere = new List<string>();

	public List<string> HitPartial = new List<string>();

	public Dictionary<string, int> CloneCountsExtra = new Dictionary<string, int>(StringComparer.Ordinal);

	public Dictionary<string, int> CloneBudget = new Dictionary<string, int>(StringComparer.Ordinal);

	public List<FxFireOrder> FireOrders = new List<FxFireOrder>();

	public Dictionary<string, byte[]> FireDonors = new Dictionary<string, byte[]>(StringComparer.Ordinal);

	public Dictionary<string, List<string>> FireExpect = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

	public SortedDictionary<string, string> FireTextures = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, byte[]> SignBase = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> SignKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public HashSet<string> SignUpToDate = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, byte[]> SignRestore = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

	public bool SignImageMissing;

	public FxAmmoPart? Ammo;

	public FxLampFxPart? LampFx;

	public byte[]? LampFxImage;

	public Dictionary<string, bool> LampFxExpect = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, byte[]> HudBase = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> HudKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public HashSet<string> HudUpToDate = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, byte[]> HudRestore = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

	public HashSet<string> StripOnly = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public FxPlan Plan = new FxPlan();

	public List<FxMuzzleOrder> MuzzleOrders = new List<FxMuzzleOrder>();

	public Dictionary<string, Dictionary<string, Dictionary<string, string>>> MuzzleWants = new Dictionary<string, Dictionary<string, Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);

	public List<FxMuzzleJournalEntry> MuzzleJournal = new List<FxMuzzleJournalEntry>();

	public Dictionary<(string, string, string), string> MuzzleExpectTokens = new Dictionary<(string, string, string), string>();

	public Dictionary<string, List<string>> MuzzleExpect = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

	public SortedDictionary<string, string> MuzzleTextures = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public HashSet<string>? MuzzleAvail;

	public SortedSet<string> MuzzleMissing = new SortedSet<string>(StringComparer.Ordinal);

	public SortedSet<string> MuzzleSkipped = new SortedSet<string>(StringComparer.Ordinal);

	public int MuzzleWeapons;

	public int MuzzleFields;

	public int MuzzleRestored;

	public int MuzzleKept;

	public string? MuzzleRefuse;

	private HashSet<string>? _effects;

	private readonly Dictionary<string, byte[]?> _archives = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

	public HashSet<string> LiveEffects()
	{
		if (_effects != null)
		{
			return _effects;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (FxLiveCore core in Live.Cores)
		{
			hashSet.UnionWith(FxYptXml.EffectNames(core.Bytes));
		}
		return _effects = hashSet;
	}

	public byte[]? LiveBytes(string path)
	{
		path = FxLiveBase.Norm(path);
		FxLiveCore fxLiveCore = Live.Cores.FirstOrDefault((FxLiveCore c) => FxLiveBase.Norm(c.Path) == path);
		if (fxLiveCore != null)
		{
			return fxLiveCore.Bytes;
		}
		if (path.EndsWith(".rpf", StringComparison.Ordinal))
		{
			if (!_archives.TryGetValue(path, out byte[] value))
			{
				value = (_archives[path] = PatchCustomizationSupport.TryExtractLiveFileBytes(Live.UpdateRpf, path));
			}
			return value;
		}
		if (path == FxLiveBase.Norm("x64/textures/graphics.ytd"))
		{
			if (!_archives.TryGetValue(path, out byte[] value2))
			{
				value2 = (_archives[path] = PatchCustomizationSupport.TryExtractLiveFileBytes(Live.UpdateRpf, path));
			}
			return value2;
		}
		if (path.EndsWith(".gfx", StringComparison.Ordinal))
		{
			return FxKillSignFiles.Extract(Live.UpdateRpf, path);
		}
		if (path == FxLiveBase.Norm("common/data/effects/ptxclipregions.dat"))
		{
			return Live.Clip;
		}
		if (path == FxLiveBase.Norm("common/data/visualsettings.dat"))
		{
			if (Live.VisualSettings != null)
			{
				return FxVisualSettings.Encode(Live.VisualSettings);
			}
			return null;
		}
		if (path == FxLiveBase.Norm("common/data/effects/bloodfx.dat"))
		{
			return Live.BloodFx;
		}
		if (Live.Mods.TryGetValue(path, out string value3))
		{
			return FxWeaponMetas.Encode(value3);
		}
		if (Live.Index.Metas.TryGetValue(path, out byte[] value4))
		{
			return value4;
		}
		return null;
	}

	public byte[]? BaseBytes(string path)
	{
		path = FxLiveBase.Norm(path);
		if (Intact.Contains(path) && Installed != null && Installed.Files.TryGetValue(path, out FxFileRecord value))
		{
			if (value.Before.Length != 0)
			{
				return FxJournal.Load(value.Before);
			}
			return null;
		}
		return LiveBytes(path);
	}
}
