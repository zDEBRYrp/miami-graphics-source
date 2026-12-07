using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxHitTunePlan
{
	public string BloodText { get; set; } = "";

	public List<FxHitClone> Clones { get; set; } = new List<FxHitClone>();

	public List<string> Notes { get; set; } = new List<string>();

	public int Rerouted { get; set; }

	public List<string> Elsewhere { get; set; } = new List<string>();

	public List<(string Effect, int Id)> Partial { get; set; } = new List<(string, int)>();

	public static FxHitTunePlan Make(string bloodText, FxHitTune tune)
	{
		FxBloodTable t = FxBloodTable.Parse(bloodText);
		List<string> list = new List<string>();
		if (t.TableRows == 0 || t.EntryIds.Count == 0)
		{
			throw new FxException("blood", ("message", "bloodfx.dat без таблиц"));
		}
		bool headApart = tune.HeadMode != "same";
		HashSet<int> bodyIds = new HashSet<int>();
		List<(int, int, int)> list2 = new List<(int, int, int)>();
		for (int i = 0; i < t.TableRows; i++)
		{
			bool flag = string.Equals(t.RowPart(i), "HEAD", StringComparison.OrdinalIgnoreCase);
			int num = t.RowCells(i);
			int[] bulletColumns = FxBloodTable.BulletColumns;
			foreach (int num2 in bulletColumns)
			{
				if (num2 >= num)
				{
					continue;
				}
				int num3 = t.Cell(i, num2);
				if (num3 > 0 && t.HasEntry(num3))
				{
					if (flag)
					{
						list2.Add((i, num2, num3));
					}
					else
					{
						bodyIds.Add(num3);
					}
				}
			}
		}
		int num4 = 0;
		HashSet<int> usedOrphans = new HashSet<int>();
		if (headApart)
		{
			foreach (IGrouping<string, (int, int, int)> item2 in list2.GroupBy(((int Row, int Col, int Id) h) => t.RowTable(h.Row)).ToList())
			{
				List<(int, int, int)> source = item2.ToList();
				List<int> list3 = source.Where(((int Row, int Col, int Id) h) => bodyIds.Contains(h.Id)).Select(((int Row, int Col, int Id) h) => h.Id).Distinct()
					.ToList();
				if (list3.Count == 0)
				{
					continue;
				}
				int target = source.Where(((int Row, int Col, int Id) h) => !bodyIds.Contains(h.Id)).GroupBy(((int Row, int Col, int Id) h) => h.Id).OrderByDescending((IGrouping<int, (int Row, int Col, int Id)> g) => g.Count())
					.ThenBy((IGrouping<int, (int Row, int Col, int Id)> g) => g.Key)
					.Select((IGrouping<int, (int Row, int Col, int Id)> g) => g.Key)
					.FirstOrDefault();
				if (target == 0)
				{
					int num5 = t.Orphans().FirstOrDefault((int o) => !usedOrphans.Contains(o));
					if (num5 > 0)
					{
						int key = source.GroupBy(((int Row, int Col, int Id) h) => h.Id).OrderByDescending((IGrouping<int, (int Row, int Col, int Id)> g) => g.Count()).ThenBy((IGrouping<int, (int Row, int Col, int Id)> g) => g.Key)
							.First()
							.Key;
						t.CopyRecord(exit: false, key, num5);
						if (t.HasExit(key))
						{
							t.CopyRecord(exit: true, key, num5);
						}
						usedOrphans.Add(num5);
						target = num5;
						list.Add($"{item2.Key}: у головы своих записей нет - отдана свободная запись {num5} с полями {key}");
					}
				}
				if (target == 0)
				{
					list.Add(item2.Key + ": голова и тело делят все записи - голова как тело");
					continue;
				}
				int num6 = 0;
				foreach (var item3 in source.Where(((int Row, int Col, int Id) h) => bodyIds.Contains(h.Id)))
				{
					t.SetCell(item3.Item1, item3.Item2, target);
					num6++;
				}
				num4 += num6;
				HashSet<(int, int)> moved = new HashSet<(int, int)>(source.Where(((int Row, int Col, int Id) h) => bodyIds.Contains(h.Id)).Select(((int Row, int Col, int Id) h) => (Row: h.Row, Col: h.Col)));
				list2 = list2.Select(((int Row, int Col, int Id) h) => (!moved.Contains((h.Row, h.Col))) ? h : (Row: h.Row, Col: h.Col, target)).ToList();
				list.Add($"{item2.Key}: клеток головы на запись {target}: {num6} (общие с телом: {string.Join(", ", list3)})");
			}
		}
		HashSet<int> hashSet = new HashSet<int>(from id in list2.Select(((int Row, int Col, int Id) h) => h.Id)
			where !bodyIds.Contains(id)
			select id);
		Dictionary<int, List<(string Table, int Col)>> cellsOf = new Dictionary<int, List<(string, int)>>();
		Dictionary<int, HashSet<int>> dictionary = new Dictionary<int, HashSet<int>>();
		for (int num7 = 0; num7 < t.TableRows; num7++)
		{
			int num8 = t.RowCells(num7);
			for (int num9 = 0; num9 < num8; num9++)
			{
				int num10 = t.Cell(num7, num9);
				if (num10 <= 0)
				{
					continue;
				}
				if (Array.IndexOf(FxBloodTable.BulletColumns, num9) >= 0)
				{
					if (!cellsOf.TryGetValue(num10, out List<(string, int)> value))
					{
						value = (cellsOf[num10] = new List<(string, int)>());
					}
					value.Add((t.RowTable(num7), num9));
				}
				else
				{
					if (!dictionary.TryGetValue(num10, out var value2))
					{
						value2 = (dictionary[num10] = new HashSet<int>());
					}
					value2.Add(num9);
				}
			}
		}
		Dictionary<string, FxHitClone> clones = new Dictionary<string, FxHitClone>(StringComparer.OrdinalIgnoreCase);
		Dictionary<(string Tag, char Side, string Src, string Key), string> composites = new Dictionary<(string, char, string, string), string>();
		HashSet<int> touched = new HashSet<int>();
		List<(string Effect, int Id)> partial = new List<(string, int)>();
		FxHitLayer none = new FxHitLayer();
		int backLost = 0;
		foreach (string zone in FxHitZone.All)
		{
			if (Enumerable.Count(tune.Extras, (FxHitExtra x) => x.Zone == zone) > 5)
			{
				throw new FxException("hitLayers", ("max", 6));
			}
		}
		foreach (FxHitExtra extra in tune.Extras)
		{
			if (FxHitCatalog.Get(extra.Effect) == null)
			{
				throw new FxException("hitLayerUnknown", ("effect", extra.Effect));
			}
		}
		FxHitLayer fxHitLayer = (tune.BodyForm ? tune.Body : null);
		string headMode = tune.HeadMode;
		FxHitLayer fxHitLayer2;
		if (headMode == "none")
		{
			fxHitLayer2 = null;
		}
		else
		{
			fxHitLayer2 = ((!(headMode == "own")) ? fxHitLayer : (tune.Head ?? new FxHitLayer()));
		}
		FxHitLayer fxHitLayer3 = fxHitLayer2;
		foreach (int item4 in bodyIds.OrderBy((int x) => x))
		{
			Apply(item4, "b", "body", fxHitLayer);
		}
		foreach (int item5 in hashSet.OrderBy((int x) => x))
		{
			Apply(item5, headApart ? "h" : "b", headApart ? "head" : "body", fxHitLayer3);
		}
		int num11 = bodyIds.Concat(hashSet).Count((int id) => !t.HasExit(id));
		bool flag2 = num11 > 0;
		if (flag2)
		{
			bool flag3;
			switch (fxHitLayer?.Place)
			{
			case "back":
			case "both":
			case "front":
				flag3 = true;
				break;
			default:
				flag3 = false;
				break;
			}
			bool flag4 = flag3;
			if (!flag4)
			{
				bool flag5;
				switch (fxHitLayer3?.Place)
				{
				case "back":
				case "both":
				case "front":
					flag5 = true;
					break;
				default:
					flag5 = false;
					break;
				}
				flag4 = flag5;
			}
			flag2 = flag4;
		}
		if (flag2)
		{
			list.Add($"у {num11} записей нет выхода пули (тяжёлый пулемёт и т. п.) - там место не меняется");
		}
		if (backLost > 0)
		{
			list.Add($"у {backLost} записей нет выхода пули - слои сзади там не видны");
		}
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.Ordinal);
		foreach (int item6 in touched)
		{
			if (!dictionary.TryGetValue(item6, out var value3))
			{
				continue;
			}
			foreach (int item7 in value3)
			{
				string text = OtherClass(item7);
				if (text != null)
				{
					sortedSet.Add(text);
				}
			}
		}
		return new FxHitTunePlan
		{
			BloodText = t.ToString(),
			Clones = clones.Values.OrderBy((FxHitClone c) => c.Name, StringComparer.Ordinal).ToList(),
			Notes = list,
			Rerouted = num4,
			Elsewhere = sortedSet.ToList(),
			Partial = (from x in partial.Distinct()
				orderby x.Id
				select x).ThenBy(((string Effect, int Id) x) => x.Effect, StringComparer.Ordinal).ToList()
		};
		void Apply(int id, string tag, string zone2, FxHitLayer? layer)
		{
			touched.Add(id);
			bool flag6 = t.HasExit(id);
			List<FxHitExtra> extras = ExtrasFor(id, zone2, "front");
			List<FxHitExtra> list5 = ExtrasFor(id, zone2, "back");
			if (!flag6 && list5.Count > 0)
			{
				backLost++;
				list5.Clear();
			}
			for (int k = 0; k < 3; k++)
			{
				FxHitArmour fxHitArmour = k switch
				{
					2 => tune.ArmourHeavy, 
					1 => tune.ArmourLight, 
					_ => null, 
				};
				if (fxHitArmour != null && fxHitArmour.Mode != "same")
				{
					Armour(id, k, fxHitArmour, flag6);
				}
				else
				{
					string text2 = t.Fx(exit: false, id, k);
					string text3 = (flag6 ? t.Fx(exit: true, id, k) : null);
					string source2 = text2;
					string source3 = text3;
					if (layer == null)
					{
						source2 = (source3 = null);
					}
					else if (flag6)
					{
						switch (layer.Place)
						{
						case "front":
							source2 = text2 ?? text3;
							source3 = null;
							break;
						case "back":
							source3 = text3 ?? text2;
							source2 = null;
							break;
						case "both":
							source2 = text2 ?? text3;
							source3 = text3 ?? text2;
							break;
						}
					}
					t.SetFx(exit: false, id, k, CloneOf(tag, layer ?? none, source2, extras, 'f'));
					if (flag6)
					{
						t.SetFx(exit: true, id, k, CloneOf(tag, layer ?? none, source3, list5, 'r'));
					}
				}
			}
		}
		void Armour(int id, int col, FxHitArmour a, bool hasExit)
		{
			string text2 = t.Fx(exit: false, id, col);
			if (text2 != null && FxHitTuneBuilder.IsHitEntry(text2))
			{
				t.SetFx(exit: false, id, col, FxHitTuneBuilder.SourceOf(text2));
			}
			string mode = a.Mode;
			if (!(mode == "none"))
			{
				if (mode == "own")
				{
					string text3 = FxHitCatalog.Canon(a.Effect);
					if (text3 != null)
					{
						t.SetFx(exit: false, id, col, CloneOf((col == 1) ? "a" : "k", a.Layer ?? none, text3, Array.Empty<FxHitExtra>(), 'f'));
					}
				}
			}
			else
			{
				t.SetFx(exit: false, id, col, null);
				if (hasExit)
				{
					t.SetFx(exit: true, id, col, null);
				}
			}
		}
		string? CloneOf(string tag, FxHitLayer layer, string? text2, IReadOnlyList<FxHitExtra> extras, char side)
		{
			if (text2 != null && FxHitTuneBuilder.IsHitEntry(text2))
			{
				text2 = FxHitTuneBuilder.SourceOf(text2);
			}
			if (extras.Count == 0)
			{
				if (text2 == null)
				{
					return null;
				}
				if (layer.ParamsNeutral)
				{
					return text2;
				}
				string text3 = FxHitTuneBuilder.CloneName(tag, text2);
				if (!clones.ContainsKey(text3))
				{
					clones[text3] = new FxHitClone(tag, text2, text3, layer);
				}
				return clones[text3].Name;
			}
			string src = text2 ?? "";
			string item = FxDoc.HitLayerJson(layer) + "|" + string.Join("|", extras.Select(FxDoc.HitExtraJson));
			if (!composites.TryGetValue((tag, side, src, item), out string value4))
			{
				int index = Enumerable.Count(composites.Keys, ((string Tag, char Side, string Src, string Key) k) => k.Tag == tag && k.Side == side && k.Src == src);
				value4 = FxHitTuneBuilder.CompositeName(tag, side, index, text2);
				composites[(tag, side, src, item)] = value4;
				clones[value4] = new FxHitClone(tag, src, value4, layer)
				{
					Extras = extras.ToList()
				};
			}
			return value4;
		}
		List<FxHitExtra> ExtrasFor(int id, string text2, string side)
		{
			List<FxHitExtra> list5 = new List<FxHitExtra>();
			List<(string, int)> list6 = (cellsOf.TryGetValue(id, out List<(string, int)> value4) ? value4 : new List<(string, int)>());
			foreach (FxHitExtra x in tune.Extras)
			{
				if (!(x.Side != side) && !(x.Zone != text2) && zoneApart(x.Zone))
				{
					int num12 = Enumerable.Count(list6, ((string Table, int Col) c) => x.Matches(c.Table, c.Col));
					if (num12 != 0)
					{
						if (num12 < list6.Count)
						{
							partial.Add((x.Effect, id));
						}
						else
						{
							list5.Add(x);
						}
					}
				}
			}
			return list5;
		}
		bool zoneApart(string text2)
		{
			return (text2 == "body") | headApart;
		}
	}

	public static string? OtherClass(int column)
	{
		if (column <= 17)
		{
			if (column <= 4)
			{
				if (column >= 0)
				{
					return "melee";
				}
			}
			else
			{
				if (column >= 13)
				{
					return "explosion";
				}
				if (column == 8)
				{
					return "rubber";
				}
			}
		}
		else
		{
			if (column >= 22)
			{
				return "special";
			}
			if ((uint)(column - 18) <= 1u)
			{
				return "stungun";
			}
		}
		return null;
	}
}
