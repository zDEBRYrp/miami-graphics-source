using System;
using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.Fx;

internal static class FxMuzzlePlanning
{
	public static HashSet<string> Available(FxPrepared p)
	{
		return p.MuzzleAvail ?? (p.MuzzleAvail = CommonEffects(p.Live.Cores.Select((FxLiveCore c) => c.Bytes)));
	}

	public static HashSet<string> CommonEffects(IEnumerable<byte[]> cores)
	{
		HashSet<string> hashSet = null;
		foreach (byte[] core in cores)
		{
			HashSet<string> hashSet2 = FxYptXml.EffectNames(core);
			if (hashSet2.Count != 0)
			{
				if (hashSet == null)
				{
					hashSet = new HashSet<string>(hashSet2, StringComparer.OrdinalIgnoreCase);
				}
				else
				{
					hashSet.IntersectWith(hashSet2);
				}
			}
		}
		if (hashSet == null)
		{
			hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		}
		hashSet.RemoveWhere(FxMuzzleDesire.IsMuzzleEntry);
		return hashSet;
	}

	private static bool Reachable(FxPrepared p, FxWeaponMeta w, bool dlcMount)
	{
		if (w.Path.Length > 0 && p.Live.Metas.Files.TryGetValue(w.Path, out FxMetaFile value))
		{
			return (value.InUpdate || value.Registered) | dlcMount;
		}
		return false;
	}

	public static string StripJournal(string text, IEnumerable<FxMuzzleJournalEntry> journal, Action<string, string>? kept = null)
	{
		Dictionary<string, Dictionary<string, string>> dictionary = FxMuzzleMetas.Tokens(text);
		Dictionary<string, Dictionary<string, string>> dictionary2 = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
		foreach (FxMuzzleJournalEntry item in journal)
		{
			if (!dictionary.TryGetValue(item.Weapon, out var value) || !value.TryGetValue(item.Field, out var value2))
			{
				continue;
			}
			if (value2 != item.Wrote)
			{
				kept?.Invoke(item.Weapon, item.Field);
				continue;
			}
			if (!dictionary2.TryGetValue(item.Weapon, out var value3))
			{
				value3 = (dictionary2[item.Weapon] = new Dictionary<string, string>(StringComparer.Ordinal));
			}
			value3[item.Field] = item.Before;
		}
		int changed;
		return FxMuzzleMetas.Edit(text, dictionary2, out changed);
	}

	public static string Orphans(string text, IReadOnlyDictionary<string, Dictionary<string, string>> wants, out int healed)
	{
		Dictionary<string, Dictionary<string, string>> dictionary = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
		foreach (FxMuzzleMetas.Entry item in FxMuzzleMetas.Parse(text))
		{
			foreach (string textField in FxMuzzleMetas.TextFields)
			{
				string text2 = item.Text(textField);
				if (text2 != null && FxMuzzleDesire.IsMuzzleEntry(text2) && (!wants.TryGetValue(item.Weapon, out Dictionary<string, string> value) || !value.ContainsKey(textField)))
				{
					if (!dictionary.TryGetValue(item.Weapon, out var value2))
					{
						value2 = (dictionary[item.Weapon] = new Dictionary<string, string>(StringComparer.Ordinal));
					}
					value2[textField] = FxMuzzleMetas.TextToken(textField, FxMuzzleDesire.SourceOf(text2));
				}
			}
		}
		return FxMuzzleMetas.Edit(text, dictionary, out healed);
	}

	public static void Prepare(FxPrepared p, FxContext ctx, Func<FxMetaFile, string> baseText)
	{
		p.MuzzleWants.Clear();
		p.MuzzleOrders.Clear();
		FxMuzzlePart muzzle = p.Doc.Muzzle;
		List<FxMuzzleJournalEntry> list = p.Installed?.MuzzleJournal ?? new List<FxMuzzleJournalEntry>();
		if (muzzle == null && list.Count == 0 && !p.Live.Metas.Files.Values.Any((FxMetaFile f) => f.Text.Contains("mg_muz_", StringComparison.OrdinalIgnoreCase)))
		{
			p.CloneCountsExtra.Remove("muzzle");
			return;
		}
		HashSet<string> hashSet = Available(p);
		Dictionary<string, FxMuzzleOrder> dictionary = new Dictionary<string, FxMuzzleOrder>(StringComparer.OrdinalIgnoreCase);
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.Ordinal);
		SortedSet<string> sortedSet2 = new SortedSet<string>(StringComparer.Ordinal);
		foreach (FxMetaFile value2 in p.Live.Metas.Files.Values)
		{
			string path = FxLiveBase.Norm(value2.Path);
			string text = baseText(value2);
			if (!p.Intact.Contains(path))
			{
				text = StripJournal(text, list.Where((FxMuzzleJournalEntry j) => FxLiveBase.Norm(j.Path) == path));
			}
			if (muzzle == null)
			{
				continue;
			}
			Dictionary<string, Dictionary<string, string>> dictionary2 = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
			bool flag = value2.InUpdate || value2.Registered || ctx.Flags.DlcMount;
			foreach (FxMuzzleMetas.Entry item in FxMuzzleMetas.Parse(text))
			{
				if (item.Suppressor)
				{
					if (muzzle.Suppressor == null || !flag)
					{
						continue;
					}
					FxMuzzleDesire.Result result = FxMuzzleDesire.ForSuppressor(muzzle.Suppressor, item, hashSet.Contains);
					foreach (FxMuzzleOrder order in result.Orders)
					{
						dictionary.TryAdd(order.Name, order);
					}
					foreach (string item2 in result.Missing)
					{
						if (item2.StartsWith("shape:", StringComparison.Ordinal))
						{
							string text2 = item2;
							sortedSet.Add(text2.Substring(6, text2.Length - 6));
						}
						else
						{
							sortedSet2.Add(item.Weapon);
						}
					}
					if (result.Tokens.Count > 0)
					{
						dictionary2[item.Weapon] = result.Tokens;
					}
				}
				else
				{
					if (!p.Live.Metas.Weapons.TryGetValue(item.Weapon, out FxWeaponMeta value) || FxLiveBase.Norm(value.Path) != path || !Reachable(p, value, ctx.Flags.DlcMount))
					{
						continue;
					}
					string text3 = muzzle.TargetOf(item.Weapon, value.Group);
					if (text3 == null)
					{
						continue;
					}
					FxMuzzleLook fxMuzzleLook = ((text3 == "none") ? null : muzzle.Look(text3));
					if (text3 != "none" && fxMuzzleLook == null)
					{
						continue;
					}
					FxMuzzleDesire.Result result2 = FxMuzzleDesire.For(fxMuzzleLook, item, hashSet.Contains);
					foreach (FxMuzzleOrder order2 in result2.Orders)
					{
						dictionary.TryAdd(order2.Name, order2);
					}
					foreach (string item3 in result2.Missing)
					{
						if (item3.StartsWith("shape:", StringComparison.Ordinal))
						{
							string text2 = item3;
							sortedSet.Add(text2.Substring(6, text2.Length - 6));
						}
						else
						{
							sortedSet2.Add(item.Weapon);
						}
					}
					if (result2.Tokens.Count > 0)
					{
						dictionary2[item.Weapon] = result2.Tokens;
					}
				}
			}
			if (dictionary2.Count > 0)
			{
				p.MuzzleWants[path] = dictionary2;
			}
		}
		p.MuzzleOrders.AddRange(dictionary.Values.OrderBy((FxMuzzleOrder o) => o.Name, StringComparer.Ordinal));
		p.MuzzleMissing.Clear();
		p.MuzzleMissing.UnionWith(sortedSet);
		p.MuzzleSkipped.Clear();
		p.MuzzleSkipped.UnionWith(sortedSet2);
		p.MuzzleRefuse = null;
		if (sortedSet.Count > 0)
		{
			p.MuzzleRefuse = Loc.T("fxWorkshop.plan.muzzleMissing", ("names", string.Join(", ", sortedSet.Take(6))));
		}
		else if (p.MuzzleOrders.Count > 48)
		{
			p.MuzzleRefuse = Loc.T("fxWorkshop.plan.muzzleClones", ("count", p.MuzzleOrders.Count), ("limit", 48));
		}
		if (p.MuzzleRefuse != null)
		{
			p.Plan.Blocked.Add(p.MuzzleRefuse);
		}
		if (p.MuzzleOrders.Count > 0 && p.MuzzleRefuse == null)
		{
			p.CloneCountsExtra["muzzle"] = p.MuzzleOrders.Count;
		}
		else
		{
			p.CloneCountsExtra.Remove("muzzle");
		}
	}

	public static string ApplyToMeta(FxPrepared p, string path, string text, bool fromOriginals)
	{
		List<FxMuzzleJournalEntry> source = p.Installed?.MuzzleJournal ?? new List<FxMuzzleJournalEntry>();
		if (!fromOriginals)
		{
			List<FxMuzzleJournalEntry> list = source.Where((FxMuzzleJournalEntry j) => FxLiveBase.Norm(j.Path) == path).ToList();
			if (list.Count > 0)
			{
				string text2 = StripJournal(text, list, (string _, string _) =>
				{
					p.MuzzleKept++;
				});
				Dictionary<string, Dictionary<string, string>> before = FxMuzzleMetas.Tokens(text);
				Dictionary<string, Dictionary<string, string>> after = FxMuzzleMetas.Tokens(text2);
				p.MuzzleRestored += Enumerable.Count(list, (FxMuzzleJournalEntry j) => before.TryGetValue(j.Weapon, out Dictionary<string, string> value6) && after.TryGetValue(j.Weapon, out Dictionary<string, string> value7) && value6.TryGetValue(j.Field, out var value8) && value7.TryGetValue(j.Field, out var value9) && value8 != value9);
				text = text2;
			}
		}
		Dictionary<string, Dictionary<string, string>> dictionary = (p.MuzzleWants.TryGetValue(path, out Dictionary<string, Dictionary<string, string>> value) ? value : new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal));
		text = Orphans(text, dictionary, out var healed);
		p.MuzzleRestored += healed;
		if (dictionary.Count == 0)
		{
			return text;
		}
		Dictionary<string, Dictionary<string, string>> dictionary2 = FxMuzzleMetas.Tokens(text);
		string text3 = FxMuzzleMetas.Edit(text, dictionary, out var _);
		Dictionary<string, Dictionary<string, string>> dictionary3 = FxMuzzleMetas.Tokens(text3);
		foreach (var (text5, dictionary5) in dictionary)
		{
			if (!dictionary2.TryGetValue(text5, out var value2) || !dictionary3.TryGetValue(text5, out var value3))
			{
				continue;
			}
			bool flag = false;
			foreach (string key in dictionary5.Keys)
			{
				if (value2.TryGetValue(key, out var value4) && value3.TryGetValue(key, out var value5) && !(value4 == value5))
				{
					p.MuzzleJournal.Add(new FxMuzzleJournalEntry
					{
						Weapon = text5,
						Path = path,
						Field = key,
						Before = value4,
						Wrote = value5
					});
					p.MuzzleExpectTokens[(path, text5, key)] = value5;
					p.MuzzleFields++;
					flag = true;
				}
			}
			if (flag)
			{
				p.MuzzleWeapons++;
			}
		}
		return text3;
	}

	public static string CoresSig(FxPrepared p)
	{
		if (p.MuzzleOrders.Count != 0)
		{
			return "|muz:" + FxMuzzleBuilder.OrdersHash(p.MuzzleOrders);
		}
		return "";
	}

	public static FxPlanMuzzle? PlanOf(FxPrepared p)
	{
		if (p.Doc.Muzzle == null && p.MuzzleFields == 0 && p.MuzzleRestored == 0 && p.MuzzleOrders.Count == 0)
		{
			return null;
		}
		return new FxPlanMuzzle
		{
			Weapons = p.MuzzleWeapons,
			Fields = p.MuzzleFields,
			Clones = p.MuzzleOrders.Count,
			Restored = p.MuzzleRestored,
			BudgetUsed = FxCloneBudget.Used(p),
			BudgetLimit = FxCloneBudget.Limit,
			Skipped = p.MuzzleSkipped.ToList()
		};
	}
}
