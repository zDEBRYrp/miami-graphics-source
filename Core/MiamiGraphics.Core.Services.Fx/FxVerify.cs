using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxVerify
{
	internal static FxVerifyResult Run(string updateRpf, IReadOnlyList<KeyValuePair<string, byte[]>> written, FxPrepared p, IReadOnlyCollection<string> corePaths, IReadOnlyDictionary<string, FxSlotReport> reports)
	{
		FxVerifyResult r = new FxVerifyResult();
		List<string> internalPaths = written.Select((KeyValuePair<string, byte[]> w) => w.Key).ToList();
		Dictionary<string, byte[]> back = PatchCustomizationSupport.ExtractManyFromArchive(updateRpf, internalPaths);
		List<string> list = (from w in written
			where !back.TryGetValue(w.Key, out byte[] value26) || !Same(w.Key, value26, w.Value)
			select w.Key).ToList();
		string key;
		foreach (KeyValuePair<string, byte[]> item3 in back)
		{
			item3.Deconstruct(out key, out var value);
			string key2 = key;
			byte[] b = value;
			r.BackShas[key2] = FxJournal.Sha(b);
		}
		Add("written", list.Count == 0, (list.Count == 0) ? $"{written.Count}" : string.Join(", ", list.Take(3)));
		Dictionary<string, byte[]> dictionary = written.ToDictionary((KeyValuePair<string, byte[]> w) => FxLiveBase.Norm(w.Key), (KeyValuePair<string, byte[]> w) => w.Value, StringComparer.OrdinalIgnoreCase);
		if (p.CoresChange)
		{
			HashSet<string> want = new HashSet<string>(p.Slots.Select((FxSlot s) => s.Name), StringComparer.OrdinalIgnoreCase);
			Dictionary<string, byte[]> dictionary2 = PatchCustomizationSupport.ExtractManyFromArchive(updateRpf, corePaths);
			List<string> list2 = new List<string>();
			foreach (string corePath in corePaths)
			{
				if (!dictionary2.TryGetValue(corePath, out var value2) || value2.Length == 0)
				{
					list2.Add(corePath + ": не извлеклось");
					continue;
				}
				if (FxYptXml.ResourceVersion(value2) != 68)
				{
					list2.Add(corePath + ": версия");
					continue;
				}
				HashSet<string> hashSet = FxYptXml.EffectNames(value2);
				if (hashSet.Count == 0)
				{
					list2.Add(corePath + ": не читается");
					continue;
				}
				HashSet<string> ours = hashSet.Where(FxSlotBuilder.IsSlotEntry).ToHashSet(StringComparer.OrdinalIgnoreCase);
				List<string> list3 = want.Where((string w) => !ours.Contains(w)).ToList();
				List<string> list4 = ours.Where((string o) => !want.Contains(o)).ToList();
				if (list3.Count > 0)
				{
					list2.Add(corePath + ": нет " + string.Join(", ", list3));
				}
				if (list4.Count > 0)
				{
					list2.Add(corePath + ": лишние " + string.Join(", ", list4));
				}
			}
			Add("slots", list2.Count == 0, (list2.Count == 0) ? $"{corePaths.Count}" : string.Join("; ", list2.Take(3)));
			if (p.HitExpect.Values.Any((List<string> v) => v.Count > 0))
			{
				List<string> list5 = new List<string>();
				foreach (string corePath2 in corePaths)
				{
					if (!p.HitExpect.TryGetValue(FxLiveBase.Norm(corePath2), out List<string> value3) || value3.Count == 0)
					{
						continue;
					}
					if (!dictionary2.TryGetValue(corePath2, out var value4) || value4.Length == 0)
					{
						list5.Add(corePath2 + ": не извлеклось");
						continue;
					}
					HashSet<string> names = FxYptXml.EffectNames(value4);
					List<string> list6 = value3.Where((string w) => !names.Contains(w)).ToList();
					if (list6.Count > 0)
					{
						list5.Add(corePath2 + ": нет " + string.Join(", ", list6.Take(3)));
					}
				}
				Add("hitTune", list5.Count == 0, (list5.Count == 0) ? $"{p.HitExpect.Values.Sum((List<string> v) => v.Count)}" : string.Join("; ", list5.Take(3)));
			}
			if (p.FireExpect.Values.Any((List<string> v) => v.Count > 0))
			{
				List<string> list7 = new List<string>();
				foreach (string corePath3 in corePaths)
				{
					if (!p.FireExpect.TryGetValue(FxLiveBase.Norm(corePath3), out List<string> value5) || value5.Count == 0)
					{
						continue;
					}
					if (!dictionary2.TryGetValue(corePath3, out var value6) || value6.Length == 0)
					{
						list7.Add(corePath3 + ": не извлеклось");
						continue;
					}
					HashSet<string> names2 = FxYptXml.EffectNames(value6);
					List<string> list8 = value5.Where((string w) => !names2.Contains(w) || !names2.Contains("mg_fire_k_" + w)).ToList();
					if (list8.Count > 0)
					{
						list7.Add(corePath3 + ": нет " + string.Join(", ", list8.Take(3)));
					}
				}
				Add("fire", list7.Count == 0, (list7.Count == 0) ? $"{p.FireExpect.Values.Sum((List<string> v) => v.Count)}" : string.Join("; ", list7.Take(3)));
			}
			if (p.LampFxExpect.Values.Any((bool result) => result))
			{
				List<string> list9 = new List<string>();
				foreach (string corePath4 in corePaths)
				{
					if (p.LampFxExpect.TryGetValue(FxLiveBase.Norm(corePath4), out var value7) && value7)
					{
						if (!dictionary2.TryGetValue(corePath4, out var value8) || value8.Length == 0)
						{
							list9.Add(corePath4 + ": не извлеклось");
						}
						else if (!FxYptXml.EffectNames(value8).Contains("mg_lamp_fx"))
						{
							list9.Add(corePath4 + ": нет mg_lamp_fx");
						}
					}
				}
				Add("lampFx", list9.Count == 0, (list9.Count == 0) ? $"{Enumerable.Count(p.LampFxExpect.Values, (bool result) => result)}" : string.Join("; ", list9.Take(3)));
			}
			if (p.MuzzleExpect.Values.Any((List<string> v) => v.Count > 0))
			{
				List<string> list10 = new List<string>();
				foreach (string corePath5 in corePaths)
				{
					if (!p.MuzzleExpect.TryGetValue(FxLiveBase.Norm(corePath5), out List<string> value9) || value9.Count == 0)
					{
						continue;
					}
					if (!dictionary2.TryGetValue(corePath5, out var value10) || value10.Length == 0)
					{
						list10.Add(corePath5 + ": не извлеклось");
						continue;
					}
					HashSet<string> names3 = FxYptXml.EffectNames(value10);
					List<string> list11 = value9.Where((string w) => !names3.Contains(w)).ToList();
					if (list11.Count > 0)
					{
						list10.Add(corePath5 + ": нет " + string.Join(", ", list11.Take(3)));
					}
				}
				Add("muzzle", list10.Count == 0, (list10.Count == 0) ? $"{p.MuzzleExpect.Values.Sum((List<string> v) => v.Count)}" : string.Join("; ", list10.Take(3)));
			}
			int value11 = reports.Values.Count((FxSlotReport x) => !x.Unchanged && !x.FromCache);
			Add("digest", ok: true, $"{value11}");
			byte[] array = (dictionary.TryGetValue(FxLiveBase.Norm("common/data/effects/ptxclipregions.dat"), out var value12) ? value12 : PatchCustomizationSupport.TryExtractLiveFileBytes(updateRpf, "common/data/effects/ptxclipregions.dat"));
			if (array != null)
			{
				bool flag = FxClipRegions.Check(FxClipRegions.Decode(array), p.Slots.Count > 0, out string why);
				Add("clip", flag, flag ? null : why);
			}
			else
			{
				Add("clip", p.Slots.Count == 0, "нет файла");
			}
		}
		if (p.WantWeapons.Count > 0)
		{
			List<string> list12 = new List<string>();
			foreach (KeyValuePair<string, FxTracerValue> wantWeapon in p.WantWeapons)
			{
				wantWeapon.Deconstruct(out key, out var value13);
				string text = key;
				FxTracerValue b2 = value13;
				if (p.Live.Metas.Weapons.TryGetValue(text, out FxWeaponMeta value14))
				{
					string key3 = FxLiveBase.Norm(value14.Path);
					string text2;
					if (dictionary.TryGetValue(key3, out var value15))
					{
						text2 = FxWeaponMetas.Decode(value15);
					}
					else
					{
						text2 = (p.Live.Metas.Files.TryGetValue(value14.Path, out FxMetaFile value16) ? value16.Text : null);
					}
					FxTracerValue value17;
					if (text2 == null)
					{
						list12.Add(text + ": нет меты");
					}
					else if (!FxWeaponMetas.Values(text2).TryGetValue(text, out value17) || !FxState.Same(value17, b2))
					{
						list12.Add(text);
					}
				}
			}
			Add("metas", list12.Count == 0, (list12.Count == 0) ? $"{p.WantWeapons.Count}" : string.Join(", ", list12.Take(5)));
		}
		if (p.MuzzleExpectTokens.Count > 0)
		{
			List<string> list13 = new List<string>();
			Dictionary<string, Dictionary<string, Dictionary<string, string>>> dictionary3 = new Dictionary<string, Dictionary<string, Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
			foreach (KeyValuePair<(string, string, string), string> muzzleExpectToken in p.MuzzleExpectTokens)
			{
				muzzleExpectToken.Deconstruct(out var key4, out key);
				(string, string, string) tuple = key4;
				string path = tuple.Item1;
				string item = tuple.Item2;
				string item2 = tuple.Item3;
				string text3 = key;
				if (!dictionary3.TryGetValue(path, out var value18))
				{
					string text4 = (dictionary.TryGetValue(path, out var value19) ? FxWeaponMetas.Decode(value19) : p.Live.Metas.Files.Values.FirstOrDefault((FxMetaFile f) => FxLiveBase.Norm(f.Path) == path)?.Text);
					value18 = (dictionary3[path] = ((text4 == null) ? null : FxMuzzleMetas.Tokens(text4)));
				}
				if (value18 == null || !value18.TryGetValue(item, out var value20) || !value20.TryGetValue(item2, out var value21) || value21 != text3)
				{
					list13.Add(item + "." + item2);
				}
			}
			Add("muzzleMetas", list13.Count == 0, (list13.Count == 0) ? $"{p.MuzzleExpectTokens.Count}" : string.Join(", ", list13.Take(5)));
		}
		string key5;
		if (p.ModsTexts.Count > 0)
		{
			List<string> list14 = new List<string>();
			foreach (KeyValuePair<string, string> modsText in p.ModsTexts)
			{
				modsText.Deconstruct(out key, out key5);
				string text5 = key;
				string text6 = key5;
				if (dictionary.TryGetValue(text5, out var value22))
				{
					string text7 = FxWeaponMetas.Decode(value22);
					if (p.ModsBase.TryGetValue(text5, out string value23) && !FxKillWriter.Names(text7).SequenceEqual(FxKillWriter.Names(value23), StringComparer.Ordinal))
					{
						list14.Add(text5);
					}
					else if (text7 != text6)
					{
						list14.Add(text5);
					}
				}
			}
			Add("timecycle", list14.Count == 0, (list14.Count == 0) ? $"{p.ModsTexts.Count}" : string.Join(", ", list14.Take(3)));
		}
		List<KeyValuePair<string, byte[]>> list15 = written.Where((KeyValuePair<string, byte[]> w) => p.SignBase.ContainsKey(FxLiveBase.Norm(w.Key))).ToList();
		if (list15.Count > 0 && p.Doc.KillSign != null)
		{
			List<string> list16 = (from w in list15
				where !back.TryGetValue(w.Key, out byte[] value26) || !FxKillSignBuilder.HasSign(value26)
				select w.Key).ToList();
			Add("killSign", list16.Count == 0, (list16.Count == 0) ? $"{list15.Count}" : string.Join(", ", list16.Take(3)));
		}
		List<KeyValuePair<string, byte[]>> list17 = written.Where((KeyValuePair<string, byte[]> w) => p.HudBase.ContainsKey(FxLiveBase.Norm(w.Key))).ToList();
		if (list17.Count > 0 || (list15.Count > 0 && (p.Ammo != null || p.StripOnly.Count > 0)))
		{
			List<string> list18 = (from w in list17.Where((KeyValuePair<string, byte[]> w) => !back.TryGetValue(w.Key, out byte[] value26) || ((!Want(w.Key)) ? FxAmmoScript.HasAmmo(value26) : (!FxAmmoScript.HasCurrentAmmo(value26)))).Concat(list15.Where((KeyValuePair<string, byte[]> w) => back.TryGetValue(w.Key, out byte[] value26) && FxAmmoScript.HasAmmo(value26)))
				select w.Key).ToList();
			Add("ammo", list18.Count == 0, (list18.Count == 0) ? $"{list17.Count}" : string.Join(", ", list18.Take(3)));
		}
		if (list17.Count > 0)
		{
			if (p.Doc.KillSign == null)
			{
				FxInstalled? installed = p.Installed;
				if (installed == null || !installed.Parts.Contains("killSign"))
				{
					goto IL_11ad;
				}
			}
			List<string> list19 = (from w in list17
				where !back.TryGetValue(w.Key, out byte[] value26) || FxKillSignBuilder.HasHudSign(value26) != WantSign(w.Key)
				select w.Key).ToList();
			Add("killSignHud", list19.Count == 0, (list19.Count == 0) ? $"{list17.Count}" : string.Join(", ", list19.Take(3)));
		}
		goto IL_11ad;
		IL_11ad:
		if (p.VsText != null && dictionary.TryGetValue(FxLiveBase.Norm("common/data/visualsettings.dat"), out var value24))
		{
			string text8 = FxVisualSettings.Decode(value24);
			List<string> list20 = new List<string>();
			foreach (KeyValuePair<string, double> item4 in p.VsWant)
			{
				item4.Deconstruct(out key5, out var value25);
				string text9 = key5;
				double num = value25;
				double? num2 = FxVisualSettings.Value(text8, text9);
				if (!num2.HasValue || Math.Abs(num2.Value - num) > 0.001)
				{
					list20.Add(text9);
				}
			}
			Add("visualsettings", list20.Count == 0, (list20.Count == 0) ? $"{p.VsWant.Count}" : string.Join(", ", list20.Take(4)));
		}
		return r;
		void Add(string name, bool ok, string? detail = null)
		{
			r.Checks.Add(new FxVerifyCheck
			{
				Name = name,
				Ok = ok,
				Detail = detail
			});
		}
		static bool Same(string text10, byte[] array2, byte[] array3)
		{
			if (FxJournal.Sha(array2) == FxJournal.Sha(array3))
			{
				return true;
			}
			if (!text10.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			string name = text10.Substring(text10.LastIndexOf('/') + 1);
			byte[] array4 = LiveFxWorkspace.CoreOfArchive(array2, name);
			byte[] array5 = LiveFxWorkspace.CoreOfArchive(array3, name);
			if (array4 != null && array4.Length > 0 && array5 != null && array5.Length > 0)
			{
				return FxJournal.Sha(array4) == FxJournal.Sha(array5);
			}
			return false;
		}
		bool Want(string p2)
		{
			if (p.Ammo != null)
			{
				return !p.StripOnly.Contains(FxLiveBase.Norm(p2));
			}
			return false;
		}
		bool WantSign(string p2)
		{
			if (p.Doc.KillSign != null)
			{
				return !p.StripOnly.Contains(FxLiveBase.Norm(p2));
			}
			return false;
		}
	}
}
