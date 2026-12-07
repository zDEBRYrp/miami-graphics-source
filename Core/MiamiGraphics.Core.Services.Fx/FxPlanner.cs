using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxPlanner
{
	private static readonly Dictionary<string, bool> StubCache = new Dictionary<string, bool>(StringComparer.Ordinal);

	public static FxPlan Plan(string docJson, FxContext ctx)
	{
		try
		{
			FxDoc doc = FxDoc.Parse(docJson, ctx.Lab);
			FxLiveBase fxLiveBase = FxLiveBase.Read(ctx.GtaRoot, ctx.Flags);
			if (fxLiveBase.Edition == "enhanced")
			{
				throw new FxException("needLegacy");
			}
			return Prepare(doc, fxLiveBase, FxState.ReadInstalled(), ctx, heal: false).Plan;
		}
		catch (FxException ex)
		{
			return new FxPlan
			{
				Ok = false,
				Error = ((ex.Code == "busy") ? "busy" : ex.Message),
				DocHash = SafeHash(docJson, ctx.Lab)
			};
		}
		catch (Exception ex2)
		{
			Console.WriteLine($"[FxPlan] FAIL: {ex2}");
			FxPlan fxPlan = new FxPlan();
			fxPlan.Ok = false;
			fxPlan.Error = Loc.T("error.fxWorkshop.failed", ("message", ex2.Message));
			fxPlan.DocHash = SafeHash(docJson, ctx.Lab);
			return fxPlan;
		}
	}

	private static string SafeHash(string json, bool lab)
	{
		try
		{
			return FxDoc.Hash(FxDoc.Parse(json, lab));
		}
		catch
		{
			return "";
		}
	}

	internal static FxPrepared Prepare(FxDoc doc, FxLiveBase live, FxInstalled? installed, FxContext ctx, bool heal)
	{
		FxPrepared p = new FxPrepared
		{
			Doc = doc,
			DocHash = FxDoc.Hash(doc),
			Live = live,
			Installed = installed,
			Heal = heal,
			Ammo = ctx.Ammo
		};
		p.LampFx = FxLampFxPart.Normalize(ctx.LampFx);
		if (p.LampFx?.Sprite == "image")
		{
			p.LampFxImage = FxLampFxStore.ImageBytes(p.LampFx);
			if (p.LampFxImage == null)
			{
				p.LampFx = null;
			}
		}
		p.Plan.DocHash = p.DocHash;
		if (installed != null)
		{
			foreach (var (text2, fxFileRecord2) in installed.Files)
			{
				byte[] array = p.LiveBytes(text2);
				if (array != null && !(FxJournal.Sha(array) != fxFileRecord2.Written) && (fxFileRecord2.Before.Length <= 0 || FxJournal.Load(fxFileRecord2.Before) != null))
				{
					p.Intact.Add(FxLiveBase.Norm(text2));
					if (fxFileRecord2.Before.Length == 0)
					{
						p.BaseAbsent.Add(FxLiveBase.Norm(text2));
					}
				}
			}
		}
		if (doc.ScreenHits != null && doc.ScreenHits.Mode != "donor" && !ctx.Flags.Hits)
		{
			p.Plan.Blocked.Add(Loc.T("fxWorkshop.plan.hitsClosed"));
			doc.ScreenHits = null;
		}
		FxMuzzlePlanning.Prepare(p, ctx, (FxMetaFile f) => MetaBaseText(p, f));
		PrepareSlots(p, ctx);
		PrepareMetas(p, ctx);
		PrepareKill(p, ctx);
		PrepareVs(p, ctx);
		PrepareHitsTexture(p);
		PrepareBlood(p);
		PrepareCloneBudget(p);
		PrepareKillSign(p);
		PrepareAmmoHud(p);
		BuildPlan(p, ctx);
		return p;
	}

	private static bool ViaVanilla(FxPrepared p, string id)
	{
		if (!p.Live.Metas.Weapons.TryGetValue(id, out FxWeaponMeta value) || !value.Reachable)
		{
			return true;
		}
		return FxLiveBase.Norm(value.Path).Equals("common/data/ai/weapons.meta", StringComparison.OrdinalIgnoreCase);
	}

	private static List<string> VanillaOverrides(FxPrepared p, string lookId)
	{
		List<string> list = new List<string>();
		FxTracersPart tracers = p.Doc.Tracers;
		if (tracers == null)
		{
			return list;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (FxLook look in tracers.Looks)
		{
			SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in p.Live.Metas.Weapons.Keys.Concat(tracers.Weapons.Keys).Distinct(StringComparer.Ordinal))
			{
				if (!((tracers.Weapons.TryGetValue(item, out string value) ? value : tracers.Rest) != look.Id) && ViaVanilla(p, item))
				{
					string text = p.Live.Vanilla.Get(item)?.TracerFx;
					if (!string.IsNullOrEmpty(text))
					{
						sortedSet.Add(text);
					}
				}
			}
			sortedSet.ExceptWith(hashSet);
			hashSet.UnionWith(sortedSet);
			if (look.Id == lookId)
			{
				list.AddRange(sortedSet);
				break;
			}
		}
		return list;
	}

	private static void PrepareSlots(FxPrepared p, FxContext ctx)
	{
		p.SlotOf = FxDoc.AssignSlots(p.Doc);
		if (p.Doc.Tracers != null)
		{
			foreach (FxLook look in p.Doc.Tracers.Looks)
			{
				if (p.SlotOf.TryGetValue(look.Id, out string value))
				{
					p.Slots.Add(new FxSlot
					{
						Name = value,
						Look = look,
						Overrides = VanillaOverrides(p, look.Id)
					});
				}
			}
		}
		p.SlotOptions = new FxSlotOptions
		{
			Lab = ctx.Lab,
			OwnHiddenAllowed = (ctx.Lab || ctx.Flags.OwnHidden),
			CacheDir = FxState.CacheDir
		};
		string text = ((p.Doc.Blood == null) ? "" : FxJson.Write(p.Doc.Blood.Mode + ":" + p.Doc.Blood.Donor?.ReduxId + ":" + p.Doc.Blood.Donor?.VersionId));
		FxHitTune fxHitTune = p.Doc.Blood?.Tune;
		if (fxHitTune != null)
		{
			text = text + "|hit:fxhit-2:" + FxDoc.HitTuneJson(fxHitTune);
		}
		p.CoresSig = FxSlotBuilder.SlotsHash(p.Slots, p.SlotOptions) + "|" + text;
		p.FireOrders = FxFireBuilder.Orders(p.Doc.Fire, p.Live.ExplosionFx);
		if (p.Doc.Fire != null)
		{
			FxPrepared fxPrepared = p;
			fxPrepared.CoresSig = fxPrepared.CoresSig + "|fire:fxfire-1:" + FxDoc.FireJson(p.Doc.Fire);
		}
		bool flag = p.FireOrders.Count > 0;
		if (p.LampFx != null)
		{
			FxPrepared fxPrepared2 = p;
			fxPrepared2.CoresSig = fxPrepared2.CoresSig + "|lampfx:" + FxLampFxBuilder.Sig(p.LampFx, p.LampFxImage);
		}
		bool flag2 = p.LampFx != null;
		p.CoresSig += FxMuzzlePlanning.CoresSig(p);
		bool flag3 = p.MuzzleOrders.Count > 0;
		FxInstalled installed = p.Installed;
		if (installed == null)
		{
			p.CoresChange = (p.Slots.Count > 0 || p.Doc.Blood != null) | flag | flag2 | flag3;
		}
		else
		{
			bool flag4 = installed.Files.Keys.Where(IsCorePath).All((string k) => p.Intact.Contains(FxLiveBase.Norm(k)));
			bool flag5 = installed.SlotOf.Count > 0 || installed.Blood != null || installed.Parts.Contains("fire") || installed.LampFx != null || installed.CoresSig.Contains("|muz:", StringComparison.Ordinal);
			p.CoresChange = p.CoresSig != installed.CoresSig || (flag5 && !flag4) || (!flag5 && ((p.Slots.Count > 0 || p.Doc.Blood != null) | flag | flag2 | flag3));
		}
		if (!p.CoresChange && !flag && p.LiveEffects().Any(FxFireBuilder.IsFireEntry))
		{
			p.CoresChange = true;
		}
		if (!p.CoresChange && !flag2 && p.LiveEffects().Any(FxLampFxBuilder.IsLampEntry))
		{
			p.CoresChange = true;
		}
		if (!p.CoresChange && !flag3 && p.LiveEffects().Any(FxMuzzleBuilder.IsMuzzleEntry))
		{
			p.CoresChange = true;
		}
	}

	public static bool IsCorePath(string path)
	{
		string text = FxLiveBase.Norm(path);
		if (!text.EndsWith("/core.ypt", StringComparison.Ordinal))
		{
			if (text.EndsWith(".rpf", StringComparison.Ordinal))
			{
				return !text.StartsWith("x64/patch/data/effects/ptfx", StringComparison.Ordinal);
			}
			return false;
		}
		return true;
	}

	private static void PrepareMetas(FxPrepared p, FxContext ctx)
	{
		FxLiveBase live = p.Live;
		FxDoc doc = p.Doc;
		List<FxMetaJournalEntry> source = p.Installed?.MetaJournal ?? new List<FxMetaJournalEntry>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.Ordinal);
		Dictionary<string, (FxMetaWant Want, string To)> desired = new Dictionary<string, (FxMetaWant, string)>(StringComparer.Ordinal);
		string currentWeapon = "";
		FxTracersPart t = doc.Tracers;
		string key2;
		if (t != null)
		{
			foreach (KeyValuePair<string, string> weapon in t.Weapons)
			{
				weapon.Deconstruct(out var key, out key2);
				string text = key;
				string text2 = key2;
				if (!live.Metas.Weapons.TryGetValue(text, out FxWeaponMeta value) || !value.Reachable)
				{
					if (!ViaVanilla(p, text))
					{
						p.Plan.Blocked.Add(text);
					}
				}
				else if (!(text2 != "none") || p.SlotOf.ContainsKey(text2))
				{
					currentWeapon = text;
					desired[text] = (WantFor(text2), text2);
				}
			}
			if (t.Rest != null && (t.Rest == "none" || p.SlotOf.ContainsKey(t.Rest)))
			{
				foreach (FxWeaponMeta value12 in live.Metas.Weapons.Values)
				{
					if (value12.Reachable && !t.Weapons.ContainsKey(value12.Id) && !string.IsNullOrEmpty(live.Vanilla.Get(value12.Id)?.TracerFx))
					{
						currentWeapon = value12.Id;
						desired[value12.Id] = (WantFor(t.Rest), t.Rest);
					}
				}
			}
		}
		HashSet<string> newSlots = new HashSet<string>(p.SlotOf.Values, StringComparer.OrdinalIgnoreCase);
		foreach (FxMetaFile value13 in live.Metas.Files.Values)
		{
			string path = FxLiveBase.Norm(value13.Path);
			string text3 = value13.Text;
			string text4 = MetaBaseText(p, value13);
			bool flag = p.Intact.Contains(path);
			int changed;
			if (!flag)
			{
				Dictionary<string, FxTracerValue> dictionary = FxWeaponMetas.Values(text4);
				Dictionary<string, FxMetaWant> dictionary2 = new Dictionary<string, FxMetaWant>(StringComparer.Ordinal);
				foreach (FxMetaJournalEntry item in source.Where((FxMetaJournalEntry x) => FxLiveBase.Norm(x.Path) == path))
				{
					if (!dictionary.TryGetValue(item.Weapon, out var value2))
					{
						continue;
					}
					bool flag2 = string.Equals(value2.TracerFx ?? "", item.Wrote.TracerFx ?? "", StringComparison.OrdinalIgnoreCase);
					bool flag3 = Near(value2.Sp, item.Wrote.Sp);
					bool flag4 = Near(value2.Mp, item.Wrote.Mp);
					if (!flag2 && !flag3 && !flag4)
					{
						sortedSet.Add(item.Weapon);
						continue;
					}
					if (!flag2 || !flag3 || !flag4)
					{
						sortedSet.Add(item.Weapon);
					}
					FxTracerValue before = item.Before;
					string tracerFx;
					if (flag2)
					{
						tracerFx = (Missing(before.TracerFx, item.Weapon) ? VanillaWant(item.Weapon).TracerFx : before.TracerFx);
					}
					else
					{
						tracerFx = null;
					}
					dictionary2[item.Weapon] = new FxMetaWant(tracerFx, flag3 ? before.Sp : ((double?)null), flag4 ? before.Mp : ((double?)null));
					hashSet.Add(item.Weapon);
				}
				text4 = FxWeaponMetas.Edit(text4, dictionary2, out changed);
			}
			Dictionary<string, FxMetaWant> dictionary3 = new Dictionary<string, FxMetaWant>(StringComparer.Ordinal);
			foreach (FxWeaponMetas.Entry item2 in FxWeaponMetas.Parse(text4))
			{
				if (!desired.ContainsKey(item2.Weapon))
				{
					string tracerFx2 = item2.Value.TracerFx;
					bool num = tracerFx2 != null && tracerFx2.StartsWith("mg_tracer_", StringComparison.OrdinalIgnoreCase) && !newSlots.Contains(tracerFx2);
					bool flag5 = p.Heal && tracerFx2 != null && !tracerFx2.StartsWith("mg_tracer_", StringComparison.OrdinalIgnoreCase) && Missing(tracerFx2, item2.Weapon);
					if (num || flag5)
					{
						FxMetaWant fxMetaWant = VanillaWant(item2.Weapon);
						dictionary3[item2.Weapon] = ((fxMetaWant.TracerFx == null) ? new FxMetaWant("", null, null) : fxMetaWant);
					}
				}
			}
			if (dictionary3.Count > 0)
			{
				text4 = FxWeaponMetas.Edit(text4, dictionary3, out changed);
				if (p.Heal)
				{
					p.HealedBase[path] = text4;
				}
				foreach (string key3 in dictionary3.Keys)
				{
					hashSet.Add(key3);
				}
			}
			text4 = FxMuzzlePlanning.ApplyToMeta(p, path, text4, flag);
			Dictionary<string, FxMetaWant> dictionary4 = desired.Where((KeyValuePair<string, (FxMetaWant Want, string To)> kv) => live.Metas.Weapons.TryGetValue(kv.Key, out FxWeaponMeta value11) && FxLiveBase.Norm(value11.Path) == path).ToDictionary((KeyValuePair<string, (FxMetaWant Want, string To)> kv) => kv.Key, (KeyValuePair<string, (FxMetaWant Want, string To)> kv) => kv.Value.Want, StringComparer.Ordinal);
			Dictionary<string, FxTracerValue> dictionary5 = FxWeaponMetas.Values(text4);
			string text5 = FxWeaponMetas.Edit(text4, dictionary4, out changed);
			Dictionary<string, FxTracerValue> dictionary6 = FxWeaponMetas.Values(text5);
			foreach (KeyValuePair<string, FxMetaWant> item3 in dictionary4)
			{
				item3.Deconstruct(out key2, out var _);
				string text6 = key2;
				if (dictionary5.TryGetValue(text6, out var value4) && dictionary6.TryGetValue(text6, out var value5))
				{
					p.WantWeapons[text6] = value5;
					if (!FxState.Same(value5, value4))
					{
						p.MetaJournal.Add(new FxMetaJournalEntry
						{
							Weapon = text6,
							Path = path,
							Before = value4,
							Wrote = value5
						});
					}
				}
			}
			FxTracerValue value6;
			foreach (KeyValuePair<string, FxTracerValue> item4 in dictionary6)
			{
				item4.Deconstruct(out key2, out value6);
				string text7 = key2;
				FxTracerValue value7 = value6;
				if (hashSet.Contains(text7) && !dictionary4.ContainsKey(text7) && live.Metas.Weapons.TryGetValue(text7, out FxWeaponMeta value8) && FxLiveBase.Norm(value8.Path) == path)
				{
					p.WantWeapons[text7] = value7;
				}
			}
			if (value13.InUpdate ? (text5 != text3) : (text5 != (SourceText(live, value13) ?? text3)))
			{
				p.MetaTexts[path] = text5;
			}
			Dictionary<string, FxTracerValue> dictionary7 = FxWeaponMetas.Values(text3);
			foreach (KeyValuePair<string, FxTracerValue> item5 in dictionary6)
			{
				item5.Deconstruct(out key2, out value6);
				string text8 = key2;
				FxTracerValue b = value6;
				dictionary7.TryGetValue(text8, out var value9);
				(FxMetaWant, string) value10;
				if (value9 != null && FxState.Same(value9, b))
				{
					hashSet.Remove(text8);
				}
				else if (desired.TryGetValue(text8, out value10) && dictionary4.ContainsKey(text8))
				{
					p.Plan.Guns.Add(new FxPlanGun
					{
						Id = text8,
						From = (value9?.TracerFx ?? ""),
						To = value10.Item2
					});
					p.WeaponsChanged++;
				}
			}
		}
		foreach (string item6 in hashSet.Where((string x) => !desired.ContainsKey(x)).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			if (!sortedSet.Contains(item6))
			{
				p.Plan.Restored.Add(item6);
			}
		}
		p.Plan.Kept.AddRange(sortedSet);
		bool Missing(string? fx, string weapon)
		{
			if (string.IsNullOrEmpty(fx))
			{
				return false;
			}
			if (fx.StartsWith("mg_tracer_", StringComparison.OrdinalIgnoreCase))
			{
				return !newSlots.Contains(fx);
			}
			if (string.Equals(fx, live.Vanilla.Get(weapon)?.TracerFx, StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			if (FxVanillaTable.CoreTracers.Contains(fx))
			{
				return false;
			}
			return !p.LiveEffects().Contains(fx);
		}
		FxMetaWant VanillaWant(string weapon)
		{
			FxTracerValue fxTracerValue = live.Vanilla.Get(weapon);
			if (!(fxTracerValue == null))
			{
				return new FxMetaWant(fxTracerValue.TracerFx ?? "", fxTracerValue.Sp, fxTracerValue.Mp);
			}
			return new FxMetaWant(null, null, null);
		}
		FxMetaWant WantFor(string v)
		{
			if (v == "none")
			{
				return new FxMetaWant("", null, null);
			}
			FxLook fxLook = t.Looks.First((FxLook l) => l.Id == v);
			if (ViaVanilla(p, currentWeapon))
			{
				return VanillaWant(currentWeapon);
			}
			return new FxMetaWant(p.SlotOf[v], fxLook.Chance, fxLook.Chance);
		}
	}

	private static string MetaBaseText(FxPrepared p, FxMetaFile f)
	{
		string text = FxLiveBase.Norm(f.Path);
		byte[] array = (p.Intact.Contains(text) ? p.BaseBytes(text) : null);
		string text2;
		if (array == null)
		{
			if (!p.Intact.Contains(text) || !p.BaseAbsent.Contains(text))
			{
				return f.Text;
			}
			text2 = SourceText(p.Live, f);
			if (text2 == null)
			{
				return f.Text;
			}
		}
		else
		{
			text2 = FxWeaponMetas.Decode(array);
		}
		return text2;
	}

	private static string? SourceText(FxLiveBase live, FxMetaFile f)
	{
		if (!f.InUpdate)
		{
			return f.Text;
		}
		if (f.Pack == null)
		{
			return null;
		}
		string text = "dlc_patch/" + f.Pack + "/";
		if (!f.Path.StartsWith(text, StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		string source = f.Path;
		int length = text.Length;
		string value = source.Substring(length, source.Length - length);
		foreach (var (text2, b) in FxWeaponMetas.PackMetas(live.GtaRoot, f.Pack, out source))
		{
			if (text2.Equals(value, StringComparison.OrdinalIgnoreCase))
			{
				return FxWeaponMetas.Decode(b);
			}
		}
		return null;
	}

	private static bool Near(double? x, double? y)
	{
		if (x.HasValue && y.HasValue)
		{
			return Math.Abs(x.Value - y.Value) < 5E-07;
		}
		return x == y;
	}

	internal static void PrepareKill(FxPrepared p, FxContext ctx)
	{
		List<string> list = new List<string>();
		string value;
		string key;
		foreach (KeyValuePair<string, string> mod in p.Live.Mods)
		{
			mod.Deconstruct(out value, out key);
			string text = value;
			string text2 = key;
			string value2;
			if (p.Intact.Contains(text))
			{
				byte[] array = p.BaseBytes(text);
				value2 = ((array != null) ? FxWeaponMetas.Decode(array) : FxWeaponMetas.Decode(PatchCustomizationSupport.GetVanillaBytesWithCommonRpf(p.Live.GtaRoot, text) ?? FxWeaponMetas.Encode(text2)));
			}
			else
			{
				value2 = FxKillWriter.Strip(text, text2, p.Installed?.KillJournal ?? new List<FxKillJournalEntry>(), list);
			}
			p.ModsBase[text] = value2;
		}
		p.Kill = FxKillWriter.Apply(p.ModsBase, p.Doc.Kill, () =>
		{
			byte[] vanillaBytesForExactPath = PatchCustomizationSupport.GetVanillaBytesForExactPath(p.Live.GtaRoot, "common/data/timecycle/timecycle_mods_4.xml");
			return (vanillaBytesForExactPath != null) ? FxWeaponMetas.Decode(vanillaBytesForExactPath) : null;
		});
		foreach (string note in p.Kill.Notes)
		{
			Console.WriteLine("[FxPlan] килл: " + note);
		}
		if (p.Kill.Removed)
		{
			if (p.Doc.Tracers == null && p.Doc.Blood == null && p.Doc.ScreenHits == null && p.Doc.KillSign == null && p.Doc.Fire == null && p.Ammo == null && p.LampFx == null)
			{
				throw new FxException("killFlashRemoved");
			}
			p.KillSkipped = true;
			p.Kill.Journal.AddRange(p.Installed?.KillJournal ?? new List<FxKillJournalEntry>());
			p.Plan.Blocked.Add(Loc.T("fxWorkshop.plan.killFlashRemoved"));
			return;
		}
		foreach (KeyValuePair<string, string> item in p.ModsBase)
		{
			item.Deconstruct(out key, out value);
			string key2 = key;
			string text3 = value;
			string text4 = (p.Kill.Texts.TryGetValue(key2, out string value3) ? value3 : text3);
			if (!p.Live.Mods.TryGetValue(key2, out string value4) || value4 != text4)
			{
				p.ModsTexts[key2] = text4;
			}
		}
		foreach (KeyValuePair<string, string> text5 in p.Kill.Texts)
		{
			text5.Deconstruct(out value, out key);
			string key3 = value;
			string value5 = key;
			if (!p.ModsBase.ContainsKey(key3))
			{
				p.ModsTexts[key3] = value5;
			}
		}
		if (list.Count > 0)
		{
			Console.WriteLine("[FxPlan] килл: тела переписаны после нас, оставлены: " + string.Join(", ", list));
		}
	}

	private static void PrepareVs(FxPrepared p, FxContext ctx)
	{
		string text = FxLiveBase.Norm("common/data/visualsettings.dat");
		byte[] vanillaBytesWithCommonRpf = PatchCustomizationSupport.GetVanillaBytesWithCommonRpf(p.Live.GtaRoot, "common/data/visualsettings.dat");
		string text2 = ((vanillaBytesWithCommonRpf == null) ? null : FxVisualSettings.Decode(vanillaBytesWithCommonRpf));
		string visualSettings = p.Live.VisualSettings;
		string baseText;
		if (p.Intact.Contains(text))
		{
			byte[] array = p.BaseBytes(text);
			baseText = ((array != null) ? FxVisualSettings.Decode(array) : text2);
		}
		else if (visualSettings != null)
		{
			baseText = FxVisualSettings.Strip(visualSettings, p.Installed?.VsJournal ?? new List<FxVsJournalEntry>(), new List<string>());
		}
		else
		{
			baseText = text2;
		}
		if (baseText == null)
		{
			return;
		}
		p.VsWant = FxVisualSettings.Wanted(p.Doc.ScreenHits, (!p.KillSkipped) ? p.Doc.Kill : null, (text2 != null) ? FxVisualSettings.Read(text2) : null, ctx.Lab);
		if (p.Doc.ScreenHits?.Mode == "donor")
		{
			List<string> list = p.VsWant.Keys.Where((string k) => FxVisualSettings.Tokens(baseText, k).Count == 0).ToList();
			foreach (string item in list)
			{
				p.VsWant.Remove(item);
			}
			if (list.Count > 0)
			{
				Console.WriteLine("[FxPlan] хит-эффект: в visualsettings.dat базы нет " + string.Join(", ", list));
			}
		}
		FxVisualSettings.Result result = (p.Vs = FxVisualSettings.Apply(baseText, p.VsWant));
		if ((visualSettings != null) ? (result.Text != visualSettings) : (result.Text != baseText))
		{
			p.VsText = result.Text;
		}
	}

	private static void PrepareHitsTexture(FxPrepared p)
	{
		string path = FxLiveBase.Norm("x64/textures/graphics.ytd");
		byte[] array = HitsTextureOf(p.Doc.ScreenHits);
		if (array == null)
		{
			FxInstalled? installed = p.Installed;
			if (installed != null && installed.Files.Keys.Any((string k) => FxLiveBase.Norm(k) == path) && p.Intact.Contains(path))
			{
				byte[] array2 = p.BaseBytes(path);
				if (array2 != null)
				{
					p.HitsTexBytes = array2;
					p.HitsTexRestore = true;
				}
			}
		}
		else
		{
			p.HitsTexBytes = HitsTextureFor(p.LiveBytes(path), () => p.BaseBytes(path), array);
		}
	}

	internal static byte[]? HitsTextureFor(byte[]? live, Func<byte[]?> baseOf, byte[] dds)
	{
		if (live != null && FxHitsTexture.InPlace(live, dds))
		{
			return null;
		}
		byte[] array = baseOf() ?? live ?? throw new FxException("hitsTexture", ("message", "x64/textures/graphics.ytd"));
		if (!FxHitsTexture.InPlace(array, dds))
		{
			return FxHitsTexture.Apply(array, dds);
		}
		return array;
	}

	internal static byte[]? HitsTextureOf(FxScreenHitsPart? part)
	{
		if (part != null && part.Mode == "donor")
		{
			return FxHitsTextureStore.Load(part.Texture) ?? throw new FxException("hitsTextureMissing");
		}
		if (part != null && part.Mode == "custom")
		{
			FxHitsCustom custom = part.Custom;
			if (custom != null)
			{
				if (custom.Shape == "own")
				{
					return FxHitsTextureStore.Load(custom.Texture) ?? throw new FxException("hitsPictureMissing");
				}
				if (!FxHitsMasks.Shapes.Contains(custom.Shape))
				{
					return null;
				}
				return FxHitsMasks.Dds(custom.Shape, custom.Count);
			}
		}
		return null;
	}

	private static void PrepareBlood(FxPrepared p)
	{
		if (!p.CoresChange)
		{
			return;
		}
		if (p.Doc.Blood != null)
		{
			p.BloodMode = p.Doc.Blood.Mode;
		}
		else if (p.Installed?.Blood != null)
		{
			bool flag = p.Installed.Files.Keys.Where(IsCorePath).All((string k) => p.Intact.Contains(FxLiveBase.Norm(k)));
			p.BloodMode = (flag ? null : "restore");
		}
	}

	private static void PrepareCloneBudget(FxPrepared p)
	{
		p.HitClonesPlanned = 0;
		if (p.CoresChange)
		{
			FxHitTune fxHitTune = p.Doc.Blood?.Tune;
			if (fxHitTune != null && !fxHitTune.IsNeutral)
			{
				byte[] array = p.BaseBytes("common/data/effects/bloodfx.dat") ?? p.LiveBytes("common/data/effects/bloodfx.dat");
				if (array != null)
				{
					try
					{
						FxHitTunePlan fxHitTunePlan = FxHitTunePlan.Make(Encoding.Latin1.GetString(array), fxHitTune);
						p.HitClonesPlanned = FxCloneBudget.Used(fxHitTunePlan);
						p.HitElsewhere = fxHitTunePlan.Elsewhere;
						p.HitPartial = fxHitTunePlan.Partial.Select(((string Effect, int Id) x) => x.Effect).Distinct(StringComparer.Ordinal).ToList();
					}
					catch (FxException ex) when (ex.Code == "blood")
					{
					}
				}
			}
		}
		using (FxCloneBudget.Begin())
		{
			foreach (var (owner, count) in FxCloneBudget.Counts(p))
			{
				FxCloneBudget.Reserve(owner, count);
			}
			p.CloneBudget = new Dictionary<string, int>(FxCloneBudget.Reserved, StringComparer.Ordinal);
		}
		if (p.CloneBudget.Count > 0)
		{
			p.Plan.Clones = new FxPlanClones
			{
				Used = p.CloneBudget.Values.Sum(),
				Limit = FxCloneBudget.Limit,
				ByOwner = new Dictionary<string, int>(p.CloneBudget)
			};
		}
	}

	private static void PrepareKillSign(FxPrepared p)
	{
		FxKillSignPart killSign = p.Doc.KillSign;
		bool flag = killSign != null;
		Dictionary<string, FxFileRecord> dictionary = new Dictionary<string, FxFileRecord>(StringComparer.OrdinalIgnoreCase);
		if (p.Installed != null)
		{
			foreach (KeyValuePair<string, FxFileRecord> file in p.Installed.Files)
			{
				file.Deconstruct(out var key, out var value);
				string p2 = key;
				FxFileRecord fxFileRecord = value;
				key = fxFileRecord.Part;
				if ((key == "killSign" || key == "ammo") ? true : false)
				{
					dictionary[FxLiveBase.Norm(p2)] = fxFileRecord;
				}
			}
		}
		if (!flag && dictionary.Count == 0)
		{
			return;
		}
		List<string> list = dictionary.Keys.ToList();
		if (flag)
		{
			if (killSign != null && !FxKillSignStore.Exists(killSign.Image))
			{
				p.SignImageMissing = true;
			}
			foreach (string item in FxKillSignFiles.FindReticles(p.Live.UpdateRpf))
			{
				if (!list.Contains(item, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(item);
				}
			}
			if (list.Count == 0)
			{
				string[] defaultTargetPaths = ReticleBuilderService.DefaultTargetPaths;
				foreach (string text in defaultTargetPaths)
				{
					if (p.LiveBytes(text) != null)
					{
						list.Add(FxLiveBase.Norm(text));
					}
				}
			}
		}
		foreach (string item2 in list)
		{
			byte[] array = p.LiveBytes(item2);
			if (array == null)
			{
				continue;
			}
			bool flag2 = p.Intact.Contains(item2);
			byte[] array2 = (flag2 ? p.BaseBytes(item2) : array);
			if (!flag)
			{
				if (flag2 && array2 != null && FxJournal.Sha(array2) != FxJournal.Sha(array))
				{
					p.SignRestore[item2] = array2;
				}
				else if ((!flag2 || array2 == null) && (FxAmmoScript.HasAmmo(array) || FxKillSignBuilder.HasSign(array)) && ReticleBuilderService.LooksLikeReticleGfx(array))
				{
					p.SignBase[item2] = array;
					p.SignKeys[item2] = FxKillSignBuilder.CacheKey(array, null);
					p.StripOnly.Add(item2);
				}
				continue;
			}
			if (array2 == null)
			{
				array2 = array;
			}
			if (ReticleBuilderService.LooksLikeReticleGfx(array2))
			{
				string text2 = FxKillSignBuilder.CacheKey(array2, killSign);
				p.SignBase[item2] = array2;
				p.SignKeys[item2] = text2;
				if (flag2 && dictionary.TryGetValue(item2, out var value2) && value2.Key == text2)
				{
					p.SignUpToDate.Add(item2);
				}
			}
		}
	}

	private static void PrepareAmmoHud(FxPrepared p)
	{
		FxAmmoPart ammo = p.Ammo;
		FxKillSignPart killSign = p.Doc.KillSign;
		bool flag = ammo != null || killSign != null;
		Dictionary<string, FxFileRecord> dictionary = new Dictionary<string, FxFileRecord>(StringComparer.OrdinalIgnoreCase);
		if (p.Installed != null)
		{
			foreach (var (p2, fxFileRecord2) in p.Installed.Files)
			{
				if (fxFileRecord2.Part == "ammoHud")
				{
					dictionary[FxLiveBase.Norm(p2)] = fxFileRecord2;
				}
			}
		}
		if (!flag && dictionary.Count == 0)
		{
			return;
		}
		List<string> list = dictionary.Keys.ToList();
		if (flag)
		{
			foreach (string item in FxKillSignFiles.FindHuds(p.Live.UpdateRpf))
			{
				if (!list.Contains(item, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(item);
				}
			}
			if (list.Count == 0)
			{
				string[] defaultTargetPaths = FxAmmoHud.DefaultTargetPaths;
				foreach (string text2 in defaultTargetPaths)
				{
					if (p.LiveBytes(text2) != null)
					{
						list.Add(FxLiveBase.Norm(text2));
					}
				}
			}
		}
		foreach (string item2 in list)
		{
			byte[] array = p.LiveBytes(item2);
			if (array == null)
			{
				continue;
			}
			bool flag2 = p.Intact.Contains(item2);
			byte[] array2 = (flag2 ? p.BaseBytes(item2) : array);
			if (array2 == null)
			{
				continue;
			}
			if (!flag)
			{
				if (flag2 && FxJournal.Sha(array2) != FxJournal.Sha(array))
				{
					p.HudRestore[item2] = array2;
				}
				else if (!flag2 && (FxAmmoScript.HasAmmo(array) || FxKillSignBuilder.HasHudSign(array)) && FxAmmoHud.LooksLikeHudGfx(array))
				{
					p.HudBase[item2] = array;
					p.HudKeys[item2] = FxAmmoHud.CacheKey(array, null);
					p.StripOnly.Add(item2);
				}
			}
			else if (FxAmmoHud.LooksLikeHudGfx(array2))
			{
				string text3 = FxAmmoHud.CacheKey(array2, ammo, killSign);
				p.HudBase[item2] = array2;
				p.HudKeys[item2] = text3;
				if (flag2 && dictionary.TryGetValue(item2, out var value) && value.Key == text3)
				{
					p.HudUpToDate.Add(item2);
				}
			}
		}
	}

	private static void BuildPlan(FxPrepared p, FxContext ctx)
	{
		FxPlan plan = p.Plan;
		FxLiveBase live = p.Live;
		if (p.CoresChange)
		{
			foreach (FxLiveCore core in live.Cores)
			{
				plan.Files.Add(new FxPlanFile
				{
					Path = core.Path,
					What = What((core.Kind == "overlay") ? "overlay" : "core")
				});
			}
		}
		if (p.CoresChange)
		{
			if (p.Slots.Count <= 0 && (p.Installed?.SlotOf.Count ?? 0) <= 0 && p.FireOrders.Count <= 0)
			{
				FxInstalled? installed = p.Installed;
				if ((installed == null || !installed.Parts.Contains("fire")) && p.Doc.Blood?.Tune == null)
				{
					goto IL_0190;
				}
			}
			plan.Files.Add(new FxPlanFile
			{
				Path = "common/data/effects/ptxclipregions.dat",
				What = What("clip")
			});
		}
		goto IL_0190;
		IL_0190:
		foreach (string item in p.MetaTexts.Keys.OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			plan.Files.Add(new FxPlanFile
			{
				Path = item,
				What = What("meta")
			});
		}
		foreach (string item2 in p.ModsTexts.Keys.OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			plan.Files.Add(new FxPlanFile
			{
				Path = item2,
				What = What("timecycle")
			});
		}
		if (p.VsText != null)
		{
			plan.Files.Add(new FxPlanFile
			{
				Path = "common/data/visualsettings.dat",
				What = What("visualsettings")
			});
		}
		if (p.HitsTexBytes != null)
		{
			plan.Files.Add(new FxPlanFile
			{
				Path = "x64/textures/graphics.ytd",
				What = What("hitsTexture")
			});
		}
		if (p.BloodMode != null)
		{
			plan.Files.Add(new FxPlanFile
			{
				Path = "common/data/effects/bloodfx.dat",
				What = What("blood")
			});
		}
		string text;
		if (p.Doc.KillSign == null)
		{
			FxInstalled? installed2 = p.Installed;
			if (installed2 == null || !installed2.Parts.Contains("killSign"))
			{
				text = "ammoOld";
				goto IL_03a6;
			}
		}
		text = "killSign";
		goto IL_03a6;
		IL_03a6:
		string key = text;
		foreach (string item3 in p.SignBase.Keys.Where((string x) => !p.SignUpToDate.Contains(x)).Concat(p.SignRestore.Keys).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			plan.Files.Add(new FxPlanFile
			{
				Path = item3,
				What = What(key)
			});
		}
		string key2;
		if (p.Doc.KillSign == null)
		{
			key2 = "ammo";
		}
		else
		{
			key2 = ((p.Ammo == null) ? "hudSign" : "hudBoth");
		}
		foreach (string item4 in p.HudBase.Keys.Where((string x) => !p.HudUpToDate.Contains(x)).Concat(p.HudRestore.Keys).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			plan.Files.Add(new FxPlanFile
			{
				Path = item4,
				What = What(key2)
			});
		}
		if (p.ModsTexts.Count > 0)
		{
			plan.Kill = new FxPlanKill
			{
				Mode = (p.Doc.Kill?.Mode ?? "restore"),
				Copies = p.Kill.Copies
			};
		}
		if (p.BloodMode != null)
		{
			plan.Blood = new FxPlanBlood
			{
				Mode = p.BloodMode,
				Donor = p.Doc.Blood?.Donor?.Name
			};
		}
		if (p.VsText != null || p.HitsTexBytes != null)
		{
			plan.Hits = new FxPlanHits
			{
				Keys = (p.Vs?.Keys ?? 0)
			};
		}
		int num = Enumerable.Count(p.SignBase.Keys, (string x) => !p.SignUpToDate.Contains(x)) + p.SignRestore.Count;
		int num2 = Enumerable.Count(p.HudBase.Keys, (string x) => !p.HudUpToDate.Contains(x)) + p.HudRestore.Count;
		if (p.Doc.KillSign != null && num + num2 > 0)
		{
			plan.KillSign = new FxPlanKillSign
			{
				Mode = "image",
				Copies = ((num > 0) ? num : num2)
			};
		}
		else if (p.Ammo != null && num2 > 0)
		{
			plan.KillSign = new FxPlanKillSign
			{
				Mode = "ammo",
				Copies = num2
			};
		}
		else if (num + num2 > 0)
		{
			plan.KillSign = new FxPlanKillSign
			{
				Mode = "restore",
				Copies = num + num2
			};
		}
		if (p.Doc.KillSign != null && p.SignImageMissing)
		{
			plan.Blocked.Add(Loc.T("fxWorkshop.plan.killSignImageMissing"));
		}
		else if (p.Doc.KillSign != null && p.SignBase.Count == 0)
		{
			plan.Blocked.Add(Loc.T("fxWorkshop.plan.killSignNoReticle"));
		}
		else if (p.Doc.KillSign != null && p.HudBase.Count == 0)
		{
			plan.Blocked.Add(Loc.T("fxWorkshop.plan.killSignNoHud"));
		}
		if (p.Ammo != null && p.HudBase.Count == 0)
		{
			plan.Blocked.Add(Loc.T("fxWorkshop.plan.ammoNoHud"));
		}
		if (p.CoresChange && p.FireOrders.Count > 0)
		{
			HashSet<string> liveFx = p.LiveEffects();
			plan.Fire = new FxPlanFire
			{
				Targets = p.FireOrders.Select((FxFireOrder o) => o.Target).Distinct(StringComparer.Ordinal).Count(),
				Effects = Enumerable.Count(p.FireOrders, (FxFireOrder o) => liveFx.Contains(o.Effect)),
				Missing = (from o in p.FireOrders
					where !liveFx.Contains(o.Effect)
					select o.Effect).ToList()
			};
		}
		plan.Muzzle = FxMuzzlePlanning.PlanOf(p);
		if (p.CoresChange && (p.MuzzleOrders.Count > 0 || p.LiveEffects().Any(FxMuzzleBuilder.IsMuzzleEntry)) && plan.Files.All((FxPlanFile f) => f.Path != "common/data/effects/ptxclipregions.dat"))
		{
			plan.Files.Add(new FxPlanFile
			{
				Path = "common/data/effects/ptxclipregions.dat",
				What = What("clip")
			});
		}
		plan.Nothing = plan.Files.Count == 0;
		if (plan.Guns.Count > 0)
		{
			Warn("server", W("server", Array.Empty<(string, object)>()));
		}
		if (p.HitElsewhere.Count > 0)
		{
			Warn("hitElsewhere", W("hitElsewhere", new (string, object)[1] { ("where", string.Join(", ", p.HitElsewhere.Select((string k) => Loc.T("fxWorkshop.plan.hitClass." + k)))) }));
		}
		FxHitTune fxHitTune = p.Doc.Blood?.Tune;
		if (fxHitTune != null)
		{
			List<FxHitExtra> extras = fxHitTune.Extras;
			if (extras != null && extras.Count > 0)
			{
				Warn("hitAnimals", W("hitAnimals", Array.Empty<(string, object)>()));
			}
		}
		if (p.HitPartial.Count > 0)
		{
			Warn("hitPartial", W("hitPartial", new (string, object)[1] { ("effects", string.Join(", ", p.HitPartial)) }));
		}
		if (p.CoresChange && live.Cores.Any((FxLiveCore c) => c.Kind == "overlay"))
		{
			Warn("overlay", W("overlay", Array.Empty<(string, object)>()));
		}
		if (p.CoresChange && live.Cores.Any((FxLiveCore c) => c.Restored))
		{
			Warn("restoredCores", W("restoredCores", Array.Empty<(string, object)>()));
		}
		if (p.Slots.Count > 0 && BaseStubbed(live))
		{
			Warn("stubbed", W("stubbed", Array.Empty<(string, object)>()));
		}
		if (ctx.OldStudioEnabled && p.Doc.Tracers != null)
		{
			Warn("oldStudio", W("oldStudio", Array.Empty<(string, object)>()));
		}
		int num3 = Enumerable.Count(plan.Guns, (FxPlanGun fxPlanGun) => FxWeaponMetas.OwnerOf(fxPlanGun.From, live.Vanilla.Get(fxPlanGun.Id)?.TracerFx) == "redux");
		if (num3 > 0)
		{
			Warn("donorWeapons", W("donorWeapons", new (string, object)[1] { ("count", num3) }));
		}
		if (p.Doc.Blood != null && !string.IsNullOrWhiteSpace(ctx.DonorBloodName))
		{
			Warn("donorBlood", W("donorBlood", new (string, object)[1] { ("name", ctx.DonorBloodName) }));
		}
		if (p.Slots.Count > 0 && (live.Vanilla.FromLive || FxVanillaTable.CleanUpdateRpf() == null))
		{
			Warn("noVanilla", W("noVanilla", Array.Empty<(string, object)>()));
		}
		if (!plan.Nothing && (p.Installed == null || (p.Installed.GameBuild != null && p.Installed.GameBuild != live.GameBuild)) && live.GameBuild != null)
		{
			Warn("firstOnBuild", W("firstOnBuild", new (string, object)[1] { ("build", live.GameBuild) }));
		}
		bool flag = false;
		FxTracersPart tracers = p.Doc.Tracers;
		if (tracers != null)
		{
			foreach (FxPlanGun g in plan.Guns)
			{
				double? num4 = tracers.Looks.FirstOrDefault((FxLook l) => l.Id == g.To)?.Chance;
				if (!num4.HasValue)
				{
					continue;
				}
				double valueOrDefault = num4.GetValueOrDefault();
				FxTracerValue fxTracerValue = live.Vanilla.Get(g.Id);
				if (!(valueOrDefault <= FxLimits.Chance.Min + 1E-09))
				{
					num4 = fxTracerValue?.Sp;
					if (!num4.HasValue)
					{
						continue;
					}
					double valueOrDefault2 = num4.GetValueOrDefault();
					if (!(valueOrDefault > valueOrDefault2 + 1E-09))
					{
						continue;
					}
				}
				flag = true;
			}
		}
		if (!p.KillSkipped && p.Doc.Kill?.Mode == "none")
		{
			flag = true;
		}
		if (p.Doc.ScreenHits?.Mode == "none")
		{
			flag = true;
		}
		FxFirePart fire = p.Doc.Fire;
		if (fire != null)
		{
			foreach (FxFireLook value in fire.Targets.Values)
			{
				if (value.Scale < 0.999999999)
				{
					flag = true;
				}
				foreach (FxFireLayer value2 in value.Layers.Values)
				{
					if (value2.Size < 0.999999999 || value2.Count < 0.999999999 || value2.Life < 0.999999999 || value2.Brightness < 0.499999999)
					{
						flag = true;
					}
				}
			}
			if (p.FireOrders.Count > 0 && fire.Targets.Values.Any((FxFireLook t) => t.Donor != null))
			{
				Warn("fireDonor", W("fireDonor", Array.Empty<(string, object)>()));
			}
		}
		FxMuzzlePart muzzle = p.Doc.Muzzle;
		if (muzzle != null && p.MuzzleFields > 0)
		{
			if (muzzle.Rest == "none" || muzzle.Weapons.ContainsValue("none") || muzzle.Groups.ContainsValue("none") || muzzle.Suppressor?.Mode == "off" || muzzle.Looks.Any((FxMuzzleLook l) => l.Flash.Mode == "off" || l.Smoke.Mode == "off" || l.Light.Mode == "off" || (l.Flash.Mode == "own" && l.Flash.Size < 0.999999999)))
			{
				flag = true;
			}
			if (p.MuzzleSkipped.Count > 0)
			{
				Warn("muzzleSkipped", W("muzzleSkipped", new (string, object)[1] { ("count", p.MuzzleSkipped.Count) }));
			}
			Warn("serverMuzzle", W("serverMuzzle", Array.Empty<(string, object)>()));
		}
		if (flag && !plan.Nothing)
		{
			Warn("visibility", W("visibility", Array.Empty<(string, object)>()), "visibility");
		}
		static string W(string text2, (string, object?)[] args)
		{
			return Loc.T("fxWorkshop.plan.warn." + text2, args);
		}
		void Warn(string code, string text2, string risk = "none")
		{
			if (!plan.Warnings.Any((FxPlanWarning w) => w.Code == code))
			{
				plan.Warnings.Add(new FxPlanWarning
				{
					Code = code,
					Text = text2,
					Risk = risk
				});
			}
		}
		static string What(string text2)
		{
			return Loc.T("fxWorkshop.plan.file." + text2);
		}
	}

	private static bool BaseStubbed(FxLiveBase live)
	{
		FxLiveCore fxLiveCore = live.CoreFor(1);
		if (fxLiveCore == null)
		{
			return false;
		}
		string key = FxJournal.Sha(fxLiveCore.Bytes);
		lock (StubCache)
		{
			if (StubCache.TryGetValue(key, out var value))
			{
				return value;
			}
		}
		bool flag = false;
		string text = Path.Combine(Path.GetTempPath(), "mg_fxstub_" + Guid.NewGuid().ToString("N") + ".ypt");
		try
		{
			File.WriteAllBytes(text, fxLiveCore.Bytes);
			flag = CoreYptTexturePatcher.HasStubTexture(text, new string[1] { "ptfx_bullet_tracer" });
		}
		catch
		{
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
		lock (StubCache)
		{
			StubCache[key] = flag;
			return flag;
		}
	}
}
