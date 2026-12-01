using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiamiGraphics.Core.I18n;
using RageLib.Resources.Common;
using RageLib.Resources.GTA5;
using RageLib.Resources.GTA5.PC.Particles;

namespace MiamiGraphics.Core.Services;

public static class WheelSmokePatcher
{
	public sealed record Outcome(int Rules, int Keyframes);

	private const long SystemBase = 1342177280L;

	private const int ValOff = 16;

	private const int ValLen = 16;

	private const int OffR = 16;

	private const int OffG = 20;

	private const int OffB = 24;

	private const int OffA = 28;

	public static readonly string[] BurnoutRules = new string[5] { "wheel_burnout_plume", "wheel_burnout_lingering", "wheel_burnout_low_mist", "wheel_burnout_disc", "wheel_burnout_pool" };

	public static readonly string[] DriftRules = new string[1] { "wheel_fric_tyre" };

	private static readonly Func<ParticleRule, IEnumerable<ResourcePointerList64<Behaviour>?>> BehaviourLists = (ParticleRule r) => new ResourcePointerList64<Behaviour>[5] { r.Unknown_128h, r.Unknown_138h, r.Unknown_148h, r.Unknown_158h, r.Unknown_168h };

	public static IEnumerable<string> AllRules => BurnoutRules.Concat(DriftRules);

	private static Dictionary<string, List<long>> ColourSlots(ParticleEffectsList p, ISet<string> rules, Dictionary<string, string>? ruleOfSlot)
	{
		Dictionary<string, List<long>> dictionary = new Dictionary<string, List<long>>(StringComparer.Ordinal);
		List<ParticleRule> list = p?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items;
		if (list == null)
		{
			return dictionary;
		}
		foreach (ParticleRule item in list)
		{
			string text = item?.Name?.Value ?? "";
			if (!rules.Contains(text))
			{
				continue;
			}
			int num = 0;
			foreach (ResourcePointerList64<Behaviour> item2 in BehaviourLists(item))
			{
				List<Behaviour> list2 = item2?.Entries?.data_items;
				if (list2 == null)
				{
					continue;
				}
				foreach (Behaviour item3 in list2)
				{
					if (item3 is BehaviourColour behaviourColour)
					{
						KeyframeProp[] array = new KeyframeProp[2] { behaviourColour.KeyframeProp0, behaviourColour.KeyframeProp1 };
						for (int i = 0; i < array.Length; i++)
						{
							ResourceSimpleArray<Unknown_P_011> resourceSimpleArray = array[i]?.Unknown_70h?.Entries;
							if (resourceSimpleArray != null && resourceSimpleArray.Count != 0)
							{
								string key = $"{text}|{num}|{i}";
								dictionary[key] = resourceSimpleArray.Select((Unknown_P_011 v) => v.Position).ToList();
								if (ruleOfSlot != null)
								{
									ruleOfSlot[key] = text;
								}
							}
						}
					}
					num++;
				}
			}
		}
		return dictionary;
	}

	public static IReadOnlyList<string> FoundRules(string yptPath)
	{
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		HashSet<string> hashSet = new HashSet<string>(resourceFile_GTA5_pc.ResourceData?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items?.Select((ParticleRule r) => r?.Name?.Value ?? "") ?? Array.Empty<string>(), StringComparer.Ordinal);
		return AllRules.Where(hashSet.Contains).ToList();
	}

	public static Outcome Apply(string yptPath, string? stockYptPath, WheelSmokeLook look)
	{
		look = WheelSmokeLook.Normalize(look);
		Dictionary<string, WheelSmokePart> dictionary = new Dictionary<string, WheelSmokePart>(StringComparer.Ordinal);
		string[] burnoutRules = BurnoutRules;
		foreach (string key in burnoutRules)
		{
			dictionary[key] = look.Burnout;
		}
		burnoutRules = DriftRules;
		foreach (string key2 in burnoutRules)
		{
			dictionary[key2] = look.Drift;
		}
		HashSet<string> rules = new HashSet<string>(dictionary.Keys, StringComparer.Ordinal);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		byte[] systemData = resourceFile_GTA5_pc.SystemData;
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.Ordinal);
		Dictionary<string, List<long>> dictionary3 = ColourSlots(resourceFile_GTA5_pc.ResourceData, rules, dictionary2);
		if (dictionary3.Count == 0)
		{
			Console.WriteLine("[WheelSmoke] " + Path.GetFileName(yptPath) + ": правил дыма колёс с цветом нет - skip");
			return new Outcome(0, 0);
		}
		string key3;
		List<long> value;
		if (stockYptPath != null)
		{
			ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc2 = new ResourceFile_GTA5_pc<ParticleEffectsList>();
			resourceFile_GTA5_pc2.Load(stockYptPath);
			byte[] systemData2 = resourceFile_GTA5_pc2.SystemData;
			Dictionary<string, List<long>> dictionary4 = ColourSlots(resourceFile_GTA5_pc2.ResourceData, rules, null);
			foreach (KeyValuePair<string, List<long>> item in dictionary3)
			{
				item.Deconstruct(out key3, out value);
				string key4 = key3;
				List<long> list = value;
				if (!dictionary4.TryGetValue(key4, out var value2) || value2.Count != list.Count)
				{
					continue;
				}
				for (int j = 0; j < list.Count; j++)
				{
					int num = (int)(list[j] - 1342177280) + 16;
					int num2 = (int)(value2[j] - 1342177280) + 16;
					if (num >= 16 && num + 16 <= systemData.Length && num2 >= 16 && num2 + 16 <= systemData2.Length)
					{
						Array.Copy(systemData2, num2, systemData, num, 16);
					}
				}
			}
		}
		HashSet<long> hashSet = new HashSet<long>();
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.Ordinal);
		int num3 = 0;
		int num4 = 0;
		foreach (KeyValuePair<string, List<long>> item2 in dictionary3)
		{
			item2.Deconstruct(out key3, out value);
			string key5 = key3;
			List<long> list2 = value;
			string text = dictionary2[key5];
			WheelSmokePart wheelSmokePart = dictionary[text];
			if (wheelSmokePart.IsStock)
			{
				hashSet2.Add(text);
				continue;
			}
			float num5 = (float)(wheelSmokePart.Density / 100.0);
			byte b = 0;
			byte b2 = 0;
			byte b3 = 0;
			bool flag = wheelSmokePart.Colour != null;
			if (flag)
			{
				key3 = wheelSmokePart.Colour;
				string text2 = key3.Substring(1, key3.Length - 1);
				b = Convert.ToByte(text2.Substring(0, 2), 16);
				b2 = Convert.ToByte(text2.Substring(2, 2), 16);
				b3 = Convert.ToByte(text2.Substring(4, 2), 16);
			}
			foreach (long item3 in list2)
			{
				long num6 = item3 - 1342177280;
				if (num6 < 0 || num6 + 32 > systemData.Length)
				{
					num4++;
				}
				else
				{
					if (!hashSet.Add(item3))
					{
						continue;
					}
					if (flag)
					{
						BitConverter.GetBytes((float)(int)b / 255f).CopyTo(systemData, (int)(num6 + 16));
						BitConverter.GetBytes((float)(int)b2 / 255f).CopyTo(systemData, (int)(num6 + 20));
						BitConverter.GetBytes((float)(int)b3 / 255f).CopyTo(systemData, (int)(num6 + 24));
					}
					if (Math.Abs(num5 - 1f) > 0.0001f)
					{
						float num7 = BitConverter.ToSingle(systemData, (int)(num6 + 28));
						if (float.IsFinite(num7))
						{
							BitConverter.GetBytes(Math.Clamp(num7 * num5, 0f, 1f)).CopyTo(systemData, (int)(num6 + 28));
						}
					}
					num3++;
				}
			}
			hashSet2.Add(text);
		}
		if (num4 > 0)
		{
			throw new InvalidOperationException(Loc.T("error.wheelSmoke.selfCheckFailed", ("badmap", num4), ("yptPath", yptPath)));
		}
		TracerColorPatcher.SaveRawPatched(resourceFile_GTA5_pc, systemData, yptPath);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc3 = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc3.Load(yptPath);
		if ((resourceFile_GTA5_pc3.ResourceData?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items?.Count).GetValueOrDefault() == 0)
		{
			throw new InvalidOperationException(Loc.T("error.wheelSmoke.reloadEmpty", ("path", yptPath)));
		}
		Console.WriteLine($"[WheelSmoke] {Path.GetFileName(yptPath)}: rules={hashSet2.Count} keyframes={num3}" + ((stockYptPath == null) ? " (без чистого образца)" : ""));
		return new Outcome(hashSet2.Count, num3);
	}

	public static IReadOnlyDictionary<string, (float R, float G, float B, float PeakAlpha)> Read(string yptPath)
	{
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		HashSet<string> hashSet = new HashSet<string>(AllRules, StringComparer.Ordinal);
		Dictionary<string, (float, float, float, float)> dictionary = new Dictionary<string, (float, float, float, float)>(StringComparer.Ordinal);
		List<ParticleRule> list = resourceFile_GTA5_pc.ResourceData?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items;
		if (list == null)
		{
			return dictionary;
		}
		foreach (ParticleRule item2 in list)
		{
			string text = item2?.Name?.Value ?? "";
			if (!hashSet.Contains(text))
			{
				continue;
			}
			foreach (ResourcePointerList64<Behaviour> item3 in BehaviourLists(item2))
			{
				foreach (Behaviour item4 in item3?.Entries?.data_items ?? new List<Behaviour>())
				{
					if (!(item4 is BehaviourColour { KeyframeProp1: var keyframeProp }))
					{
						continue;
					}
					ResourceSimpleArray<Unknown_P_011> resourceSimpleArray = keyframeProp?.Unknown_70h?.Entries;
					if (resourceSimpleArray != null && resourceSimpleArray.Count != 0)
					{
						float item = resourceSimpleArray.Max((Unknown_P_011 v) => v.Unknown_1Ch);
						Unknown_P_011 unknown_P_ = resourceSimpleArray[0];
						dictionary[text] = (unknown_P_.Unknown_10h, unknown_P_.Unknown_14h, unknown_P_.Unknown_18h, item);
					}
				}
			}
		}
		return dictionary;
	}
}
