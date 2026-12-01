using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Parser;
using RageLib.Resources.GTA5;
using RageLib.Resources.GTA5.PC.Particles;

namespace MiamiGraphics.Core.Services;

public static class TracerLodGate
{
	public sealed record GatedEffect(string Name, float LodMin, float LodMax);

	public enum TracerKind
	{
		Unknown,
		Normal,
		EnemyOnly,
		None
	}

	public sealed record ByteEdit(int Offset, string Before, string After);

	public sealed record GateChange(List<string> Effects, List<ByteEdit> Edits, string SystemSha)
	{
		public static GateChange None => new GateChange(new List<string>(), new List<ByteEdit>(), "");
	}

	private const long SystemBase = 1342177280L;

	private const int OffFileVersion = 24;

	private const int OffLodMin = 172;

	private const int OffLodMax = 176;

	public const float OpenLodMin = 0f;

	public const float OpenLodMax = 0.05f;

	private const string SpawnRateProp = "ptxEmitterRule:m_spawnRateOverTimeKFP";

	private const string SizeScalarProp = "ptxEmitterRule:m_sizeScalarKFP";

	public const string FlagEnemyOnly = "tracer:enemy_only";

	public const string FlagNone = "tracer:none";

	public const float CloseLodMin = 4f;

	public const float CloseLodMax = 10f;

	private const int EvolvedPropSize = 24;

	private const int OffEvolvedName = 16;

	private const int OffEvolvedBlend = 20;

	private const string ColourMinProp = "ptxu_Colour:m_rgbaMinKFP";

	private const string ColourMaxProp = "ptxu_Colour:m_rgbaMaxKFP";

	public static TracerKind Classify(byte[] yptBytes)
	{
		YptFile yptFile = new YptFile();
		yptFile.Load(yptBytes);
		CodeWalker.GameFiles.ParticleEffectsList ptfxList = yptFile.PtfxList;
		ParticleEffectRule particleEffectRule = ptfxList?.EffectRuleDictionary?.EffectRules?.data_items?.FirstOrDefault((ParticleEffectRule r) => r?.Name?.Value == "bullet_tracer");
		ParticleEventEmitter[] array = particleEffectRule?.EventEmitters?.data_items;
		if (particleEffectRule == null || array == null)
		{
			return TracerKind.Unknown;
		}
		Dictionary<string, int> texSize = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		Texture[] array2 = ptfxList.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
		foreach (Texture texture in array2)
		{
			if (texture != null && texture.Name != null)
			{
				texSize[texture.Name] = Math.Max(texture.Width, texture.Height);
			}
		}
		bool flag = false;
		bool flag2 = false;
		bool flag3 = false;
		ParticleEventEmitter[] array3 = array;
		foreach (ParticleEventEmitter particleEventEmitter in array3)
		{
			if (particleEventEmitter == null)
			{
				continue;
			}
			string text = particleEventEmitter.EmitterRuleName?.Value ?? "";
			string text2 = particleEventEmitter.ParticleRuleName?.Value ?? "";
			if (text.Contains("smoke", StringComparison.OrdinalIgnoreCase) || text2.Contains("smoke", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			flag3 = true;
			List<string> list = (from n in (particleEventEmitter.ParticleRule?.ShaderVars?.data_items ?? Array.Empty<ParticleShaderVar>()).OfType<ParticleShaderVarTexture>().Select((ParticleShaderVarTexture v) =>
				{
					string text3 = v.TextureName?.Value;
					if (text3 == null)
					{
						Texture texture2 = v.Texture;
						if (texture2 == null)
						{
							return (string)null;
						}
						text3 = texture2.Name;
					}
					return text3;
				})
				where !string.IsNullOrEmpty(n)
				select n).ToList();
			if (list.Count <= 0 || !list.All((string n) => texSize.TryGetValue(n, out var value) && value <= 8))
			{
				(bool near, bool far) tuple = EmitterVisibility(particleEventEmitter);
				bool item = tuple.near;
				bool item2 = tuple.far;
				flag |= item;
				flag2 |= item2;
			}
		}
		if (!flag3)
		{
			return TracerKind.None;
		}
		if (flag)
		{
			return TracerKind.Normal;
		}
		if (flag2)
		{
			if (!(particleEffectRule.LodEvoDistanceMax > 0.051f))
			{
				return TracerKind.Normal;
			}
			return TracerKind.EnemyOnly;
		}
		return TracerKind.None;
	}

	public static bool TagComponent(string workDir, ResolvedComponentMap map)
	{
		if (map?.Components == null || !map.Components.TryGetValue("tracers", out ComponentInfo value) || value == null || !value.IsFound)
		{
			return false;
		}
		string path = Path.Combine(workDir, "components", "tracers");
		if (!Directory.Exists(path))
		{
			return false;
		}
		List<string> source = Directory.EnumerateFiles(path, "core.ypt", SearchOption.AllDirectories).ToList();
		string text = source.FirstOrDefault((string c) => c.Replace('\\', '/').Contains("/ptfx.rpf/", StringComparison.OrdinalIgnoreCase)) ?? source.FirstOrDefault();
		if (text == null)
		{
			return false;
		}
		TracerKind tracerKind = Classify(File.ReadAllBytes(text));
		ComponentInfo componentInfo = value;
		if (componentInfo.Flags == null)
		{
			List<string> list = (componentInfo.Flags = new List<string>());
		}
		int count = value.Flags.Count;
		value.Flags.RemoveAll((string f) => f == "tracer:enemy_only" || f == "tracer:none");
		if (tracerKind == TracerKind.EnemyOnly)
		{
			value.Flags.Add("tracer:enemy_only");
		}
		if (tracerKind == TracerKind.None)
		{
			value.Flags.Add("tracer:none");
		}
		Console.WriteLine($"[TracerLodGate] трейсер редукса: {tracerKind}");
		bool flag = value.Flags.Count != count;
		if (!flag)
		{
			bool flag2 = (uint)(tracerKind - 2) <= 1u;
			flag = flag2;
		}
		return flag;
	}

	public static List<GatedEffect> Find(string yptPath)
	{
		return Find(File.ReadAllBytes(yptPath));
	}

	public static List<GatedEffect> Find(byte[] yptBytes)
	{
		List<GatedEffect> list = new List<GatedEffect>();
		YptFile yptFile = new YptFile();
		yptFile.Load(yptBytes);
		ParticleEffectRule[] array = yptFile.PtfxList?.EffectRuleDictionary?.EffectRules?.data_items;
		if (array == null)
		{
			return list;
		}
		ParticleEffectRule[] array2 = array;
		foreach (ParticleEffectRule particleEffectRule in array2)
		{
			string text = particleEffectRule?.Name?.Value ?? "";
			if (text.IndexOf("tracer", StringComparison.OrdinalIgnoreCase) < 0)
			{
				continue;
			}
			ParticleEventEmitter[] array3 = particleEffectRule.EventEmitters?.data_items;
			if (array3 == null || array3.Length == 0)
			{
				continue;
			}
			bool flag = false;
			bool flag2 = false;
			ParticleEventEmitter[] array4 = array3;
			foreach (ParticleEventEmitter particleEventEmitter in array4)
			{
				if (particleEventEmitter != null)
				{
					string text2 = particleEventEmitter.EmitterRuleName?.Value ?? "";
					string text3 = particleEventEmitter.ParticleRuleName?.Value ?? "";
					if (!text2.Contains("smoke", StringComparison.OrdinalIgnoreCase) && !text3.Contains("smoke", StringComparison.OrdinalIgnoreCase))
					{
						(bool near, bool far) tuple = EmitterVisibility(particleEventEmitter);
						bool item = tuple.near;
						bool item2 = tuple.far;
						flag |= item;
						flag2 |= item2;
					}
				}
			}
			if ((!flag & flag2) && particleEffectRule.LodEvoDistanceMax > 0.051f)
			{
				list.Add(new GatedEffect(text, particleEffectRule.LodEvoDistanceMin, particleEffectRule.LodEvoDistanceMax));
			}
		}
		return list;
	}

	public static List<string> Open(string yptPath)
	{
		return OpenJournaled(yptPath).Effects;
	}

	public static GateChange OpenJournaled(string yptPath)
	{
		List<GatedEffect> list = Find(yptPath);
		if (list.Count == 0)
		{
			return GateChange.None;
		}
		Dictionary<string, GatedEffect> dictionary = list.ToDictionary((GatedEffect g) => g.Name, StringComparer.OrdinalIgnoreCase);
		ResourceFile_GTA5_pc<RageLib.Resources.GTA5.PC.Particles.ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<RageLib.Resources.GTA5.PC.Particles.ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		byte[] systemData = resourceFile_GTA5_pc.SystemData;
		List<string> list2 = new List<string>();
		List<ByteEdit> edits = new List<ByteEdit>();
		foreach (EffectRule item in resourceFile_GTA5_pc.ResourceData?.EffectRuleDictionary?.EffectRules?.Entries?.data_items ?? new List<EffectRule>())
		{
			string text = item?.Name?.Value ?? "";
			if (dictionary.TryGetValue(text, out var value))
			{
				long num = item.Position - 1342177280;
				CheckRuleLayout(systemData, num, text, value.LodMin, value.LodMax);
				Put(systemData, (int)num + 172, BitConverter.GetBytes(0f), edits);
				Put(systemData, (int)num + 176, BitConverter.GetBytes(0.05f), edits);
				list2.Add(text);
			}
		}
		if (list2.Count == 0)
		{
			return GateChange.None;
		}
		TracerColorPatcher.SaveRawPatched(resourceFile_GTA5_pc, systemData, yptPath);
		Console.WriteLine("[TracerLodGate] " + Path.GetFileName(yptPath) + ": порог «только у противников» снят у " + string.Join(", ", list2));
		return new GateChange(list2, edits, Sha(systemData));
	}

	public static bool CanClose(byte[] yptBytes)
	{
		YptFile yptFile = new YptFile();
		yptFile.Load(yptBytes);
		ParticleEffectRule[] array = yptFile.PtfxList?.EffectRuleDictionary?.EffectRules?.data_items ?? Array.Empty<ParticleEffectRule>();
		foreach (ParticleEffectRule particleEffectRule in array)
		{
			if (particleEffectRule != null && IsOwnGateTarget(particleEffectRule.Name?.Value))
			{
				List<(long, uint)> list = ClosePlan(particleEffectRule);
				if (list != null && list.Count > 0)
				{
					return true;
				}
			}
		}
		return false;
	}

	public static GateChange Close(string yptPath)
	{
		YptFile yptFile = new YptFile();
		yptFile.Load(File.ReadAllBytes(yptPath));
		ResourcePointerList64<ParticleEffectRule> resourcePointerList = yptFile.PtfxList?.EffectRuleDictionary?.EffectRules;
		ParticleEffectRule[] array = resourcePointerList?.data_items;
		ulong[] array2 = resourcePointerList?.data_pointers;
		if (array == null || array2 == null || array2.Length < array.Length)
		{
			return GateChange.None;
		}
		ResourceFile_GTA5_pc<RageLib.Resources.GTA5.PC.Particles.ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<RageLib.Resources.GTA5.PC.Particles.ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		byte[] systemData = resourceFile_GTA5_pc.SystemData;
		List<string> list = new List<string>();
		List<ByteEdit> edits = new List<ByteEdit>();
		HashSet<long> hashSet = new HashSet<long>();
		for (int i = 0; i < array.Length; i++)
		{
			ParticleEffectRule particleEffectRule = array[i];
			string text = particleEffectRule?.Name?.Value ?? "";
			if (particleEffectRule == null || !IsOwnGateTarget(text))
			{
				continue;
			}
			List<(long, uint)> list2 = ClosePlan(particleEffectRule);
			if (list2 == null || list2.Count <= 0)
			{
				continue;
			}
			long num = (long)(array2[i] - 1342177280);
			CheckRuleLayout(systemData, num, text, particleEffectRule.LodEvoDistanceMin, particleEffectRule.LodEvoDistanceMax);
			foreach (var (num2, num3) in list2)
			{
				if (hashSet.Add(num2))
				{
					long num4 = num2 - 1342177280;
					if (num4 < 0 || num4 + 24 > systemData.Length)
					{
						throw new InvalidOperationException($"TracerLodGate: '{text}' evolved prop outside SystemData ({num4:X})");
					}
					if (BitConverter.ToUInt32(systemData, (int)num4 + 16) != num3 || BitConverter.ToUInt32(systemData, (int)num4 + 20) != 1)
					{
						throw new InvalidOperationException($"TracerLodGate: evolved prop layout mismatch in '{text}' ({num4:X})");
					}
					Put(systemData, (int)num4 + 20, BitConverter.GetBytes(0u), edits);
				}
			}
			Put(systemData, (int)num + 172, BitConverter.GetBytes(4f), edits);
			Put(systemData, (int)num + 176, BitConverter.GetBytes(10f), edits);
			list.Add(text);
		}
		if (list.Count == 0)
		{
			return GateChange.None;
		}
		TracerColorPatcher.SaveRawPatched(resourceFile_GTA5_pc, systemData, yptPath);
		Console.WriteLine("[TracerLodGate] " + Path.GetFileName(yptPath) + ": трейсер только у других - " + string.Join(", ", list));
		return new GateChange(list, edits, Sha(systemData));
	}

	public static bool Revert(string yptPath, IReadOnlyList<ByteEdit> edits)
	{
		if (edits.Count == 0)
		{
			return false;
		}
		ResourceFile_GTA5_pc<RageLib.Resources.GTA5.PC.Particles.ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<RageLib.Resources.GTA5.PC.Particles.ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		byte[] systemData = resourceFile_GTA5_pc.SystemData;
		if (!Matches(systemData, edits))
		{
			return false;
		}
		for (int num = edits.Count - 1; num >= 0; num--)
		{
			Convert.FromHexString(edits[num].Before).CopyTo(systemData, edits[num].Offset);
		}
		TracerColorPatcher.SaveRawPatched(resourceFile_GTA5_pc, systemData, yptPath);
		Console.WriteLine($"[TracerLodGate] {Path.GetFileName(yptPath)}: своя правка трейсеров откачена ({edits.Count} мест)");
		return true;
	}

	public static string ContentSha(byte[] yptBytes)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_trgate_" + Guid.NewGuid().ToString("N") + ".ypt");
		File.WriteAllBytes(text, yptBytes);
		try
		{
			ResourceFile_GTA5_pc<RageLib.Resources.GTA5.PC.Particles.ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<RageLib.Resources.GTA5.PC.Particles.ParticleEffectsList>();
			resourceFile_GTA5_pc.Load(text);
			return Sha(resourceFile_GTA5_pc.SystemData ?? Array.Empty<byte>()) + ":" + Sha(resourceFile_GTA5_pc.GraphicsData ?? Array.Empty<byte>());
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
	}

	public static bool JournalMatches(byte[] yptBytes, IReadOnlyList<ByteEdit> edits)
	{
		if (edits.Count == 0)
		{
			return false;
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_trgate_" + Guid.NewGuid().ToString("N") + ".ypt");
		File.WriteAllBytes(text, yptBytes);
		try
		{
			ResourceFile_GTA5_pc<RageLib.Resources.GTA5.PC.Particles.ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<RageLib.Resources.GTA5.PC.Particles.ParticleEffectsList>();
			resourceFile_GTA5_pc.Load(text);
			return Matches(resourceFile_GTA5_pc.SystemData, edits);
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
	}

	private static bool Matches(byte[] sys, IReadOnlyList<ByteEdit> edits)
	{
		foreach (ByteEdit edit in edits)
		{
			byte[] array = Convert.FromHexString(edit.After);
			if (edit.Offset < 0 || edit.Offset + array.Length > sys.Length || !sys.AsSpan(edit.Offset, array.Length).SequenceEqual(array))
			{
				return false;
			}
		}
		return true;
	}

	private static bool IsOwnGateTarget(string? name)
	{
		if (!string.IsNullOrEmpty(name) && name.IndexOf("tracer", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return !name.StartsWith("mg_", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static List<(long Entry, uint Hash)>? ClosePlan(ParticleEffectRule rule)
	{
		ParticleEventEmitter[] array = rule.EventEmitters?.data_items;
		if (array == null || array.Length == 0)
		{
			return null;
		}
		List<(long, uint)> list = new List<(long, uint)>();
		bool flag = false;
		ParticleEventEmitter[] array2 = array;
		foreach (ParticleEventEmitter ev in array2)
		{
			if (ev == null)
			{
				continue;
			}
			string obj = ev.EmitterRuleName?.Value ?? "";
			string text = ev.ParticleRuleName?.Value ?? "";
			bool flag2 = obj.Contains("smoke", StringComparison.OrdinalIgnoreCase) || text.Contains("smoke", StringComparison.OrdinalIgnoreCase);
			List<(long, uint)> list2 = new List<(long, uint)>();
			ResourceSimpleList64<ParticleEvolvedKeyframeProps> resourceSimpleList = ev.EvolutionList?.EvolvedKeyframeProps;
			ParticleEvolvedKeyframeProps[] array3 = resourceSimpleList?.data_items;
			if (resourceSimpleList != null && array3 != null)
			{
				for (int j = 0; j < array3.Length; j++)
				{
					ParticleEvolvedKeyframeProps particleEvolvedKeyframeProps = array3[j];
					if (particleEvolvedKeyframeProps != null && particleEvolvedKeyframeProps.BlendMode == 1 && !(particleEvolvedKeyframeProps.Name.ToString() != "ptxEmitterRule:m_sizeScalarKFP") && (particleEvolvedKeyframeProps.EvolvedKeyframes?.data_items ?? Array.Empty<ParticleEvolvedKeyframes>()).Any((ParticleEvolvedKeyframes kf) => kf != null && IsLodKeyframes(ev, kf)))
					{
						list2.Add(((long)resourceSimpleList.EntriesPointer + (long)j * 24L, particleEvolvedKeyframeProps.Name.Hash));
					}
				}
			}
			if (!flag2)
			{
				if (!EmitterVisibility(ev).near)
				{
					continue;
				}
				flag = true;
				if (list2.Count == 0)
				{
					return null;
				}
			}
			list.AddRange(list2);
		}
		if (!flag)
		{
			return null;
		}
		return list;
	}

	private static void CheckRuleLayout(byte[] sys, long off, string name, float lodMin, float lodMax)
	{
		if (off < 0 || off + 176 + 4 > sys.Length)
		{
			throw new InvalidOperationException($"TracerLodGate: '{name}' outside SystemData ({off:X})");
		}
		float num = BitConverter.ToSingle(sys, (int)off + 24);
		float num2 = BitConverter.ToSingle(sys, (int)off + 172);
		float num3 = BitConverter.ToSingle(sys, (int)off + 176);
		if (Math.Abs(num - 4.2f) > 0.01f || Math.Abs(num2 - lodMin) > 0.0001f || Math.Abs(num3 - lodMax) > 0.0001f)
		{
			throw new InvalidOperationException($"TracerLodGate: layout mismatch for '{name}' (ver {num}, lod {num2}..{num3}, expected {lodMin}..{lodMax})");
		}
	}

	private static void Put(byte[] sys, int offset, byte[] value, List<ByteEdit> edits)
	{
		byte[] array = sys.AsSpan(offset, value.Length).ToArray();
		if (!array.AsSpan().SequenceEqual(value))
		{
			edits.Add(new ByteEdit(offset, Convert.ToHexString(array), Convert.ToHexString(value)));
			value.CopyTo(sys, offset);
		}
	}

	private static string Sha(byte[] data)
	{
		return Convert.ToHexString(SHA256.HashData(data));
	}

	private static (bool near, bool far) EmitterVisibility(ParticleEventEmitter ev)
	{
		var (num, num2) = ColourAlpha(ev);
		if (num <= 0.01f && num2 <= 0.01f)
		{
			return (near: false, far: false);
		}
		var (flag, flag2) = SpawnSizeVisibility(ev);
		return (near: flag && num > 0.01f, far: flag2 && num2 > 0.01f);
	}

	private static bool IsLodKeyframes(ParticleEventEmitter ev, ParticleEvolvedKeyframes kf)
	{
		ParticleEvolutions[] array = ev.EvolutionList?.Evolutions?.data_items;
		if (kf.IsLodEvolution == 0)
		{
			if (array != null && kf.EvolutionID >= 0 && kf.EvolutionID < array.Length)
			{
				return string.Equals(array[kf.EvolutionID]?.Name?.Value, "LOD", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
		return true;
	}

	private static (float near, float far) ColourAlpha(ParticleEventEmitter ev)
	{
		float num = -1f;
		foreach (ParticleBehaviourColour item2 in (ev.ParticleRule?.AllBehaviours?.data_items ?? Array.Empty<ParticleBehaviour>()).OfType<ParticleBehaviourColour>())
		{
			ParticleKeyframeProp[] array = new ParticleKeyframeProp[2] { item2.RGBAMaxKFP, item2.RGBAMinKFP };
			for (int i = 0; i < array.Length; i++)
			{
				ParticleKeyframePropValue[] array2 = array[i]?.Values?.data_items ?? Array.Empty<ParticleKeyframePropValue>();
				foreach (ParticleKeyframePropValue particleKeyframePropValue in array2)
				{
					num = Math.Max(num, particleKeyframePropValue.KeyframeValue.W);
				}
			}
		}
		if (num < 0f)
		{
			num = 1f;
		}
		float item = num;
		float num2 = num;
		bool flag = false;
		ParticleEvolvedKeyframeProps[] array3 = ev.EvolutionList?.EvolvedKeyframeProps?.data_items ?? Array.Empty<ParticleEvolvedKeyframeProps>();
		foreach (ParticleEvolvedKeyframeProps particleEvolvedKeyframeProps in array3)
		{
			if (particleEvolvedKeyframeProps == null)
			{
				continue;
			}
			string text = particleEvolvedKeyframeProps.Name.ToString();
			if (text != "ptxu_Colour:m_rgbaMinKFP" && text != "ptxu_Colour:m_rgbaMaxKFP")
			{
				continue;
			}
			ParticleEvolvedKeyframes[] array4 = particleEvolvedKeyframeProps.EvolvedKeyframes?.data_items ?? Array.Empty<ParticleEvolvedKeyframes>();
			foreach (ParticleEvolvedKeyframes particleEvolvedKeyframes in array4)
			{
				if (particleEvolvedKeyframes == null || !IsLodKeyframes(ev, particleEvolvedKeyframes))
				{
					continue;
				}
				float num3 = 0f;
				ParticleKeyframePropValue[] array2 = particleEvolvedKeyframes.Keyframe?.data_items ?? Array.Empty<ParticleKeyframePropValue>();
				foreach (ParticleKeyframePropValue particleKeyframePropValue2 in array2)
				{
					if (particleKeyframePropValue2 != null)
					{
						num3 = Math.Max(num3, particleKeyframePropValue2.KeyframeValue.W);
					}
				}
				float num4 = ((particleEvolvedKeyframeProps.BlendMode == 1) ? num3 : (num * num3));
				num2 = (flag ? Math.Max(num2, num4) : num4);
				if (particleEvolvedKeyframeProps.BlendMode != 1)
				{
					item = 0f;
				}
				flag = true;
			}
		}
		return (near: item, far: num2);
	}

	private static (bool near, bool far) SpawnSizeVisibility(ParticleEventEmitter ev)
	{
		float num = MaxX(ev.EmitterRule?.KeyframeProps?.FirstOrDefault((ParticleKeyframeProp k) => k != null && k.Name.ToString() == "ptxEmitterRule:m_spawnRateOverTimeKFP")?.Values?.data_items);
		float num2 = 0f;
		bool flag = false;
		ParticleEvolutions[] evoNames = ev.EvolutionList?.Evolutions?.data_items;
		ParticleEvolvedKeyframeProps[] array = ev.EvolutionList?.EvolvedKeyframeProps?.data_items ?? Array.Empty<ParticleEvolvedKeyframeProps>();
		foreach (ParticleEvolvedKeyframeProps particleEvolvedKeyframeProps in array)
		{
			if (particleEvolvedKeyframeProps == null)
			{
				continue;
			}
			string text = particleEvolvedKeyframeProps.Name.ToString();
			if (text != "ptxEmitterRule:m_spawnRateOverTimeKFP" && text != "ptxEmitterRule:m_sizeScalarKFP")
			{
				continue;
			}
			ParticleEvolvedKeyframes[] array2 = particleEvolvedKeyframeProps.EvolvedKeyframes?.data_items ?? Array.Empty<ParticleEvolvedKeyframes>();
			foreach (ParticleEvolvedKeyframes particleEvolvedKeyframes in array2)
			{
				if (particleEvolvedKeyframes != null && IsLod(particleEvolvedKeyframes))
				{
					if (particleEvolvedKeyframeProps.BlendMode == 0)
					{
						flag = true;
					}
					if (text == "ptxEmitterRule:m_spawnRateOverTimeKFP")
					{
						num2 = Math.Max(num2, MaxX(particleEvolvedKeyframes.Keyframe?.data_items));
					}
				}
			}
		}
		bool item = num > 0f && !flag;
		bool item2 = num > 0f || num2 > 0f;
		return (near: item, far: item2);
		bool IsLod(ParticleEvolvedKeyframes kf)
		{
			if (kf.IsLodEvolution == 0)
			{
				if (evoNames != null && kf.EvolutionID >= 0 && kf.EvolutionID < evoNames.Length)
				{
					return string.Equals(evoNames[kf.EvolutionID]?.Name?.Value, "LOD", StringComparison.OrdinalIgnoreCase);
				}
				return false;
			}
			return true;
		}
	}

	private static float MaxX(IEnumerable<ParticleKeyframePropValue>? values)
	{
		float num = 0f;
		if (values == null)
		{
			return num;
		}
		foreach (ParticleKeyframePropValue value in values)
		{
			if (value != null)
			{
				num = Math.Max(num, value.KeyframeValue.X);
			}
		}
		return num;
	}
}
