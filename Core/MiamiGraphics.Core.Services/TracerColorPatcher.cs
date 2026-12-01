using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MiamiGraphics.Core.I18n;
using RageLib.Resources.Common;
using RageLib.Resources.GTA5;
using RageLib.Resources.GTA5.PC.Particles;

namespace MiamiGraphics.Core.Services;

public static class TracerColorPatcher
{
	private const long SystemBase = 1342177280L;

	private const int OffR = 16;

	private const int OffG = 20;

	private const int OffB = 24;

	private const float SaneValueLimit = 10000f;

	public static int PatchTracerColor(string yptPath, byte red, byte green, byte blue, IReadOnlyCollection<string>? onlyRules = null)
	{
		HashSet<string> hashSet = ((onlyRules != null && onlyRules.Count > 0) ? new HashSet<string>(onlyRules, StringComparer.OrdinalIgnoreCase) : null);
		float value = (float)(int)red / 255f;
		float value2 = (float)(int)green / 255f;
		float value3 = (float)(int)blue / 255f;
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		byte[] systemData = resourceFile_GTA5_pc.SystemData;
		List<ParticleRule> list = resourceFile_GTA5_pc.ResourceData?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items;
		if (list == null || list.Count == 0)
		{
			Console.WriteLine("[TracerColor] " + Path.GetFileName(yptPath) + ": нет ParticleRules - skip");
			return 0;
		}
		HashSet<long> hashSet2 = new HashSet<long>();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		foreach (ParticleRule item in list)
		{
			string text = item?.Name?.Value ?? "";
			if (hashSet != null)
			{
				if (!hashSet.Contains(text))
				{
					continue;
				}
			}
			else if (text.IndexOf("tracer", StringComparison.OrdinalIgnoreCase) < 0 || text.IndexOf("smoke", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				continue;
			}
			bool flag = false;
			ResourcePointerList64<Behaviour>[] array = new ResourcePointerList64<Behaviour>[5] { item.Unknown_128h, item.Unknown_138h, item.Unknown_148h, item.Unknown_158h, item.Unknown_168h };
			for (int i = 0; i < array.Length; i++)
			{
				List<Behaviour> list2 = array[i]?.Entries?.data_items;
				if (list2 == null)
				{
					continue;
				}
				foreach (Behaviour item2 in list2)
				{
					if (!(item2 is BehaviourColour behaviourColour))
					{
						continue;
					}
					KeyframeProp[] array2 = new KeyframeProp[2] { behaviourColour.KeyframeProp0, behaviourColour.KeyframeProp1 };
					for (int j = 0; j < array2.Length; j++)
					{
						ResourceSimpleArray<Unknown_P_011> resourceSimpleArray = array2[j]?.Unknown_70h?.Entries;
						if (resourceSimpleArray == null)
						{
							continue;
						}
						foreach (Unknown_P_011 item3 in resourceSimpleArray)
						{
							long num4 = item3.Position - 1342177280;
							if (num4 < 0 || num4 + 32 > systemData.Length)
							{
								num2++;
								continue;
							}
							if (!hashSet2.Add(item3.Position))
							{
								flag = true;
								continue;
							}
							if (Math.Abs(BitConverter.ToSingle(systemData, (int)(num4 + 16)) - item3.Unknown_10h) > 1E-06f)
							{
								num2++;
								continue;
							}
							BitConverter.GetBytes(value).CopyTo(systemData, (int)(num4 + 16));
							BitConverter.GetBytes(value2).CopyTo(systemData, (int)(num4 + 20));
							BitConverter.GetBytes(value3).CopyTo(systemData, (int)(num4 + 24));
							num++;
							flag = true;
						}
					}
				}
			}
			if (flag)
			{
				num3++;
			}
		}
		if (num2 > 0)
		{
			throw new InvalidOperationException(Loc.T("error.tracer.colorSelfCheckFailed", ("badmap", num2), ("yptPath", yptPath)));
		}
		if (num == 0)
		{
			Console.WriteLine("[TracerColor] " + Path.GetFileName(yptPath) + ": правил трейсера с цветом не найдено" + ((hashSet == null) ? "" : (" (искали: " + string.Join(", ", hashSet) + ")")) + " - skip");
			return 0;
		}
		SaveRaw(resourceFile_GTA5_pc, systemData, yptPath);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc2 = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc2.Load(yptPath);
		int valueOrDefault = (resourceFile_GTA5_pc2.ResourceData?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items?.Count).GetValueOrDefault();
		if (valueOrDefault == 0)
		{
			throw new InvalidOperationException(Loc.T("error.tracerColorReloadEmpty", ("path", yptPath)));
		}
		Console.WriteLine($"[TracerColor] {Path.GetFileName(yptPath)}: RGB({red},{green},{blue}) rules={num3} keyframes={num} reload-rules={valueOrDefault}");
		return num;
	}

	public static int TransferDonorTracerRules(string targetYptPath, string donorYptPath)
	{
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(donorYptPath);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc2 = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc2.Load(targetYptPath);
		byte[] systemData = resourceFile_GTA5_pc.SystemData;
		byte[] systemData2 = resourceFile_GTA5_pc2.SystemData;
		Dictionary<string, List<long>> dictionary = CollectTracerKfpSlots(resourceFile_GTA5_pc.ResourceData);
		Dictionary<string, List<long>> dictionary2 = CollectTracerKfpSlots(resourceFile_GTA5_pc2.ResourceData);
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		foreach (KeyValuePair<string, List<long>> item in dictionary2)
		{
			if (!dictionary.TryGetValue(item.Key, out var value))
			{
				num2++;
				continue;
			}
			List<long> value2 = item.Value;
			if (value.Count != value2.Count)
			{
				num3++;
				continue;
			}
			for (int i = 0; i < value2.Count; i++)
			{
				int num6 = (int)(value[i] - 1342177280) + 16;
				int num7 = (int)(value2[i] - 1342177280) + 16;
				if (num6 < 16 || num6 + 16 > systemData.Length || num7 < 16 || num7 + 16 > systemData2.Length)
				{
					num4++;
					continue;
				}
				bool flag = true;
				for (int j = 0; j < 16; j += 4)
				{
					float num8 = BitConverter.ToSingle(systemData, num6 + j);
					if (!float.IsFinite(num8) || Math.Abs(num8) > 10000f)
					{
						flag = false;
						break;
					}
				}
				if (!flag)
				{
					num5++;
					continue;
				}
				Array.Copy(systemData, num6, systemData2, num7, 16);
				num++;
			}
		}
		if (num == 0)
		{
			Console.WriteLine($"[TracerColor] перенос донора: 0 значений (структуры не совпали/отсеяны: no-match={num2}, count-diff={num3}, guard={num5}) - цель без изменений");
			return 0;
		}
		SaveRaw(resourceFile_GTA5_pc2, systemData2, targetYptPath);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc3 = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc3.Load(targetYptPath);
		if ((resourceFile_GTA5_pc3.ResourceData?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items?.Count).GetValueOrDefault() == 0)
		{
			throw new InvalidOperationException(Loc.T("error.transferDonorReloadEmpty", ("path", targetYptPath)));
		}
		Console.WriteLine($"[TracerColor] перенос донора → {Path.GetFileName(targetYptPath)}: values={num} (skip: no-match={num2}, count-diff={num3}, guard={num5}, bounds={num4})");
		return num;
	}

	private static Dictionary<string, List<long>> CollectTracerKfpSlots(ParticleEffectsList p)
	{
		Dictionary<string, List<long>> dictionary = new Dictionary<string, List<long>>();
		List<ParticleRule> list = p?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items;
		if (list != null)
		{
			foreach (ParticleRule item in list)
			{
				string text = item?.Name?.Value ?? "";
				if (!IsTracerRuleName(text))
				{
					continue;
				}
				int num = 0;
				ResourcePointerList64<Behaviour>[] array = new ResourcePointerList64<Behaviour>[5] { item.Unknown_128h, item.Unknown_138h, item.Unknown_148h, item.Unknown_158h, item.Unknown_168h };
				for (int i = 0; i < array.Length; i++)
				{
					List<Behaviour> list2 = array[i]?.Entries?.data_items;
					if (list2 == null)
					{
						continue;
					}
					foreach (Behaviour item2 in list2)
					{
						List<KeyframeProp> keyframeProps = GetKeyframeProps(item2);
						for (int j = 0; j < keyframeProps.Count; j++)
						{
							AddSlot(dictionary, $"P|{text}|{num}|{item2.Type}|{j}", keyframeProps[j]);
						}
						num++;
					}
				}
			}
		}
		return dictionary;
	}

	private static void AddSlot(Dictionary<string, List<long>> map, string key, KeyframeProp kfp)
	{
		ResourceSimpleArray<Unknown_P_011> resourceSimpleArray = kfp?.Unknown_70h?.Entries;
		if (resourceSimpleArray == null)
		{
			return;
		}
		List<long> list = new List<long>();
		foreach (Unknown_P_011 item in resourceSimpleArray)
		{
			list.Add(item.Position);
		}
		if (list.Count > 0)
		{
			map[key] = list;
		}
	}

	private static List<KeyframeProp> GetKeyframeProps(object o)
	{
		object obj = o.GetType().GetField("KeyframeProps", BindingFlags.Instance | BindingFlags.Public)?.GetValue(o);
		if (obj is ResourcePointerArray64<KeyframeProp> { data_items: var list })
		{
			if (list == null)
			{
				list = new List<KeyframeProp>();
			}
			return list;
		}
		if (obj is ResourcePointerList64<KeyframeProp> { Entries: var entries })
		{
			return entries?.data_items ?? new List<KeyframeProp>();
		}
		return new List<KeyframeProp>();
	}

	private static bool IsTracerRuleName(string name)
	{
		if (name.IndexOf("tracer", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return name.IndexOf("smoke", StringComparison.OrdinalIgnoreCase) < 0;
		}
		return false;
	}

	public static (byte r, byte g, byte b)? TryReadDominantTracerColor(string yptPath)
	{
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		List<ParticleRule> list = resourceFile_GTA5_pc.ResourceData?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items;
		if (list == null)
		{
			return null;
		}
		foreach (ParticleRule item in list)
		{
			string text = item?.Name?.Value ?? "";
			if (text.IndexOf("tracer", StringComparison.OrdinalIgnoreCase) < 0 || text.IndexOf("smoke", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				continue;
			}
			ResourcePointerList64<Behaviour>[] array = new ResourcePointerList64<Behaviour>[5] { item.Unknown_128h, item.Unknown_138h, item.Unknown_148h, item.Unknown_158h, item.Unknown_168h };
			for (int i = 0; i < array.Length; i++)
			{
				List<Behaviour> list2 = array[i]?.Entries?.data_items;
				if (list2 == null)
				{
					continue;
				}
				foreach (Behaviour item2 in list2)
				{
					if (!(item2 is BehaviourColour { KeyframeProp1: var keyframeProp }))
					{
						continue;
					}
					ResourceSimpleArray<Unknown_P_011> resourceSimpleArray = keyframeProp?.Unknown_70h?.Entries;
					if (resourceSimpleArray == null)
					{
						continue;
					}
					float num = -1f;
					float f = 0f;
					float f2 = 0f;
					float f3 = 0f;
					foreach (Unknown_P_011 item3 in resourceSimpleArray)
					{
						float num2 = item3.Unknown_10h + item3.Unknown_14h + item3.Unknown_18h;
						if (num2 > num)
						{
							num = num2;
							f = item3.Unknown_10h;
							f2 = item3.Unknown_14h;
							f3 = item3.Unknown_18h;
						}
					}
					if (num >= 0f)
					{
						return (FloatToByte(f), FloatToByte(f2), FloatToByte(f3));
					}
				}
			}
		}
		return null;
	}

	private static byte FloatToByte(float f)
	{
		int num = (int)Math.Round(f * 255f);
		return (byte)((num >= 0) ? ((num > 255) ? 255u : ((uint)num)) : 0u);
	}

	public static int PatchTracerGradient(string yptPath, IReadOnlyCollection<string> rules, IReadOnlyList<(byte r, byte g, byte b)> stops)
	{
		if (rules == null || rules.Count == 0 || stops == null || stops.Count == 0)
		{
			return 0;
		}
		HashSet<string> hashSet = new HashSet<string>(rules, StringComparer.OrdinalIgnoreCase);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		byte[] systemData = resourceFile_GTA5_pc.SystemData;
		List<ParticleRule> list = resourceFile_GTA5_pc.ResourceData?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items;
		if (list == null || list.Count == 0)
		{
			Console.WriteLine("[TracerGradient] " + Path.GetFileName(yptPath) + ": нет ParticleRules - skip");
			return 0;
		}
		HashSet<long> hashSet2 = new HashSet<long>();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		foreach (ParticleRule item2 in list)
		{
			string item = item2?.Name?.Value ?? "";
			if (!hashSet.Contains(item))
			{
				continue;
			}
			bool flag = false;
			ResourcePointerList64<Behaviour>[] array = new ResourcePointerList64<Behaviour>[5] { item2.Unknown_128h, item2.Unknown_138h, item2.Unknown_148h, item2.Unknown_158h, item2.Unknown_168h };
			for (int i = 0; i < array.Length; i++)
			{
				List<Behaviour> list2 = array[i]?.Entries?.data_items;
				if (list2 == null)
				{
					continue;
				}
				foreach (Behaviour item3 in list2)
				{
					if (!(item3 is BehaviourColour behaviourColour))
					{
						continue;
					}
					KeyframeProp[] array2 = new KeyframeProp[2] { behaviourColour.KeyframeProp0, behaviourColour.KeyframeProp1 };
					for (int j = 0; j < array2.Length; j++)
					{
						ResourceSimpleArray<Unknown_P_011> resourceSimpleArray = array2[j]?.Unknown_70h?.Entries;
						if (resourceSimpleArray == null || resourceSimpleArray.Count == 0)
						{
							continue;
						}
						List<Unknown_P_011> list3 = resourceSimpleArray.OrderBy((Unknown_P_011 v) => v.Unknown_0h).ToList();
						for (int num4 = 0; num4 < list3.Count; num4++)
						{
							Unknown_P_011 unknown_P_ = list3[num4];
							long num5 = unknown_P_.Position - 1342177280;
							if (num5 < 0 || num5 + 32 > systemData.Length)
							{
								num2++;
								continue;
							}
							if (!hashSet2.Add(unknown_P_.Position))
							{
								flag = true;
								continue;
							}
							if (Math.Abs(BitConverter.ToSingle(systemData, (int)(num5 + 16)) - unknown_P_.Unknown_10h) > 1E-06f)
							{
								num2++;
								continue;
							}
							int value = ((list3.Count != 1) ? ((int)Math.Round((double)num4 / (double)(list3.Count - 1) * (double)(stops.Count - 1))) : 0);
							(byte r, byte g, byte b) tuple = stops[Math.Clamp(value, 0, stops.Count - 1)];
							BitConverter.GetBytes((float)(int)tuple.r / 255f).CopyTo(systemData, (int)(num5 + 16));
							BitConverter.GetBytes((float)(int)tuple.g / 255f).CopyTo(systemData, (int)(num5 + 20));
							BitConverter.GetBytes((float)(int)tuple.b / 255f).CopyTo(systemData, (int)(num5 + 24));
							num++;
							flag = true;
						}
					}
				}
			}
			if (flag)
			{
				num3++;
			}
		}
		if (num2 > 0)
		{
			throw new InvalidOperationException(Loc.T("error.tracer.gradientSelfCheckFailed", ("badmap", num2), ("yptPath", yptPath)));
		}
		if (num == 0)
		{
			Console.WriteLine($"[TracerGradient] {Path.GetFileName(yptPath)}: правил не найдено (искали: {string.Join(", ", hashSet)}) - skip");
			return 0;
		}
		SaveRaw(resourceFile_GTA5_pc, systemData, yptPath);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc2 = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc2.Load(yptPath);
		int valueOrDefault = (resourceFile_GTA5_pc2.ResourceData?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items?.Count).GetValueOrDefault();
		if (valueOrDefault == 0)
		{
			throw new InvalidOperationException(Loc.T("error.tracerColorReloadEmpty", ("path", yptPath)));
		}
		Console.WriteLine($"[TracerGradient] {Path.GetFileName(yptPath)}: стопов={stops.Count} rules={num3} keyframes={num} reload-rules={valueOrDefault}");
		return num;
	}

	public static int PatchTracerSize(string yptPath, IReadOnlyCollection<string> rules, float? thickness, float? length)
	{
		if (!thickness.HasValue && !length.HasValue)
		{
			return 0;
		}
		if (rules == null || rules.Count == 0)
		{
			return 0;
		}
		HashSet<string> hashSet = new HashSet<string>(rules, StringComparer.OrdinalIgnoreCase);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		byte[] systemData = resourceFile_GTA5_pc.SystemData;
		List<ParticleRule> list = resourceFile_GTA5_pc.ResourceData?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items;
		if (list == null || list.Count == 0)
		{
			Console.WriteLine("[TracerSize] " + Path.GetFileName(yptPath) + ": нет ParticleRules - skip");
			return 0;
		}
		HashSet<long> hashSet2 = new HashSet<long>();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		foreach (ParticleRule item2 in list)
		{
			string item = item2?.Name?.Value ?? "";
			if (!hashSet.Contains(item))
			{
				continue;
			}
			bool flag = false;
			ResourcePointerList64<Behaviour>[] array = new ResourcePointerList64<Behaviour>[5] { item2.Unknown_128h, item2.Unknown_138h, item2.Unknown_148h, item2.Unknown_158h, item2.Unknown_168h };
			for (int i = 0; i < array.Length; i++)
			{
				List<Behaviour> list2 = array[i]?.Entries?.data_items;
				if (list2 == null)
				{
					continue;
				}
				foreach (Behaviour item3 in list2)
				{
					if (!(item3 is BehaviourSize behaviourSize))
					{
						continue;
					}
					KeyframeProp[] array2 = new KeyframeProp[2] { behaviourSize.KeyframeProp0, behaviourSize.KeyframeProp1 };
					for (int j = 0; j < array2.Length; j++)
					{
						ResourceSimpleArray<Unknown_P_011> resourceSimpleArray = array2[j]?.Unknown_70h?.Entries;
						if (resourceSimpleArray == null)
						{
							continue;
						}
						foreach (Unknown_P_011 item4 in resourceSimpleArray)
						{
							long num4 = item4.Position - 1342177280;
							if (num4 < 0 || num4 + 32 > systemData.Length)
							{
								num2++;
								continue;
							}
							if (!hashSet2.Add(item4.Position))
							{
								flag = true;
								continue;
							}
							if (Math.Abs(BitConverter.ToSingle(systemData, (int)(num4 + 16)) - item4.Unknown_10h) > 1E-06f)
							{
								num2++;
								continue;
							}
							if (thickness.HasValue)
							{
								BitConverter.GetBytes(thickness.Value).CopyTo(systemData, (int)(num4 + 16));
							}
							if (length.HasValue)
							{
								BitConverter.GetBytes(length.Value).CopyTo(systemData, (int)(num4 + 20));
							}
							num++;
							flag = true;
						}
					}
				}
			}
			if (flag)
			{
				num3++;
			}
		}
		if (num2 > 0)
		{
			throw new InvalidOperationException(Loc.T("error.tracer.sizeSelfCheckFailed", ("badmap", num2), ("yptPath", yptPath)));
		}
		if (num == 0)
		{
			Console.WriteLine($"[TracerSize] {Path.GetFileName(yptPath)}: правил формы не найдено (искали: {string.Join(", ", hashSet)}) - skip");
			return 0;
		}
		SaveRaw(resourceFile_GTA5_pc, systemData, yptPath);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc2 = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc2.Load(yptPath);
		int valueOrDefault = (resourceFile_GTA5_pc2.ResourceData?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items?.Count).GetValueOrDefault();
		if (valueOrDefault == 0)
		{
			throw new InvalidOperationException(Loc.T("error.tracerColorReloadEmpty", ("path", yptPath)));
		}
		Console.WriteLine($"[TracerSize] {Path.GetFileName(yptPath)}: толщина={thickness?.ToString() ?? "-"} длина={length?.ToString() ?? "-"} rules={num3} keyframes={num} reload-rules={valueOrDefault}");
		return num;
	}

	public static (float thickness, float length)? TryReadSize(string yptPath, IReadOnlyCollection<string> rules)
	{
		HashSet<string> hashSet = new HashSet<string>(rules ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		List<ParticleRule> list = resourceFile_GTA5_pc.ResourceData?.ParticleRuleDictionary?.ParticleRules?.Entries?.data_items;
		if (list == null)
		{
			return null;
		}
		foreach (ParticleRule item in list)
		{
			if (!hashSet.Contains(item?.Name?.Value ?? ""))
			{
				continue;
			}
			ResourcePointerList64<Behaviour>[] array = new ResourcePointerList64<Behaviour>[5] { item.Unknown_128h, item.Unknown_138h, item.Unknown_148h, item.Unknown_158h, item.Unknown_168h };
			for (int i = 0; i < array.Length; i++)
			{
				List<Behaviour> list2 = array[i]?.Entries?.data_items;
				if (list2 == null)
				{
					continue;
				}
				foreach (Behaviour item2 in list2)
				{
					if (item2 is BehaviourSize { KeyframeProp0: var keyframeProp })
					{
						ResourceSimpleArray<Unknown_P_011> resourceSimpleArray = keyframeProp?.Unknown_70h?.Entries;
						if (resourceSimpleArray != null && resourceSimpleArray.Count != 0)
						{
							return (resourceSimpleArray[0].Unknown_10h, resourceSimpleArray[0].Unknown_14h);
						}
					}
				}
			}
		}
		return null;
	}

	internal static void SaveRawPatched(ResourceFile_GTA5_pc<ParticleEffectsList> src, byte[] patchedSystem, string outPath)
	{
		SaveRaw(src, patchedSystem, outPath);
	}

	private static void SaveRaw(ResourceFile_GTA5_pc<ParticleEffectsList> src, byte[] patchedSystem, string outPath)
	{
		ResourceFile_GTA5_pc resourceFile_GTA5_pc = new ResourceFile_GTA5_pc();
		resourceFile_GTA5_pc.Version = src.Version;
		resourceFile_GTA5_pc.SystemData = patchedSystem;
		resourceFile_GTA5_pc.GraphicsData = src.GraphicsData;
		resourceFile_GTA5_pc.SystemPagesDiv16 = src.SystemPagesDiv16;
		resourceFile_GTA5_pc.SystemPagesDiv8 = src.SystemPagesDiv8;
		resourceFile_GTA5_pc.SystemPagesDiv4 = src.SystemPagesDiv4;
		resourceFile_GTA5_pc.SystemPagesDiv2 = src.SystemPagesDiv2;
		resourceFile_GTA5_pc.SystemPagesMul1 = src.SystemPagesMul1;
		resourceFile_GTA5_pc.SystemPagesMul2 = src.SystemPagesMul2;
		resourceFile_GTA5_pc.SystemPagesMul4 = src.SystemPagesMul4;
		resourceFile_GTA5_pc.SystemPagesMul8 = src.SystemPagesMul8;
		resourceFile_GTA5_pc.SystemPagesMul16 = src.SystemPagesMul16;
		resourceFile_GTA5_pc.SystemPagesSizeShift = src.SystemPagesSizeShift;
		resourceFile_GTA5_pc.GraphicsPagesDiv16 = src.GraphicsPagesDiv16;
		resourceFile_GTA5_pc.GraphicsPagesDiv8 = src.GraphicsPagesDiv8;
		resourceFile_GTA5_pc.GraphicsPagesDiv4 = src.GraphicsPagesDiv4;
		resourceFile_GTA5_pc.GraphicsPagesDiv2 = src.GraphicsPagesDiv2;
		resourceFile_GTA5_pc.GraphicsPagesMul1 = src.GraphicsPagesMul1;
		resourceFile_GTA5_pc.GraphicsPagesMul2 = src.GraphicsPagesMul2;
		resourceFile_GTA5_pc.GraphicsPagesMul4 = src.GraphicsPagesMul4;
		resourceFile_GTA5_pc.GraphicsPagesMul8 = src.GraphicsPagesMul8;
		resourceFile_GTA5_pc.GraphicsPagesMul16 = src.GraphicsPagesMul16;
		resourceFile_GTA5_pc.GraphicsPagesSizeShift = src.GraphicsPagesSizeShift;
		resourceFile_GTA5_pc.Save(outPath);
	}
}
