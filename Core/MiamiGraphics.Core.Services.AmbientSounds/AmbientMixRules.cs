using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public static class AmbientMixRules
{
	public const string SoundsPath = "x64/audio/config/sounds.dat54.rel";

	private static readonly object Gate = new object();

	private static readonly List<(string Sha, AmbientMixPlan Plan)> PlanCache = new List<(string, AmbientMixPlan)>();

	public static bool IsSoundsDat54(string path)
	{
		return path.Replace('\\', '/').EndsWith("/sounds.dat54.rel", StringComparison.OrdinalIgnoreCase);
	}

	public static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	public static Dictionary<uint, SoundVolume>? ReadVolumes(byte[] bytes, IEnumerable<uint>? hashes)
	{
		try
		{
			if (bytes.Length < 16 || BitConverter.ToUInt32(bytes, 0) != 54)
			{
				return null;
			}
			HashSet<uint> hashSet = hashes?.ToHashSet();
			int num = BitConverter.ToInt32(bytes, 4);
			int num2 = 8 + num;
			num2 += 4;
			int num3 = BitConverter.ToInt32(bytes, num2);
			num2 += 4;
			num2 += 4 * num3;
			for (int i = 0; i < num3; i++)
			{
				for (; bytes[num2] != 0; num2++)
				{
				}
				num2++;
			}
			int num4 = BitConverter.ToInt32(bytes, num2);
			num2 += 4;
			Dictionary<uint, SoundVolume> dictionary = new Dictionary<uint, SoundVolume>();
			int num5 = 0;
			while (num5 < num4)
			{
				uint num6 = BitConverter.ToUInt32(bytes, num2);
				if (hashSet == null || hashSet.Contains(num6))
				{
					int num7 = 8 + BitConverter.ToInt32(bytes, num2 + 4) + 1;
					uint num8 = BitConverter.ToUInt32(bytes, num7);
					byte b = (byte)(num8 & 0xFF);
					if (b != 170 && (num8 & 4) != 0)
					{
						short volume = BitConverter.ToInt16(bytes, num7 + 4 + (((num8 & 1) != 0) ? 4 : 0) + (((num8 & 2) != 0) ? 2 : 0));
						dictionary[num6] = new SoundVolume(Has: true, volume, b);
					}
					else
					{
						dictionary[num6] = new SoundVolume(Has: false, 0, b);
					}
				}
				num5++;
				num2 += 12;
			}
			return dictionary;
		}
		catch
		{
			return null;
		}
	}

	private static RelFile LoadRel(byte[] bytes)
	{
		RelFile relFile = new RelFile();
		relFile.Load(bytes, null);
		return relFile;
	}

	public static byte[]? SetVolumes(byte[] live, IReadOnlyDictionary<uint, SoundVolume> want)
	{
		if (want.Count == 0)
		{
			return live;
		}
		RelFile relFile = LoadRel(live);
		int num = 0;
		RelData[] relDatas = relFile.RelDatas;
		foreach (RelSound item in ((relDatas != null) ? relDatas.OfType<RelSound>() : null) ?? Enumerable.Empty<RelSound>())
		{
			if (item.Header == null || !want.TryGetValue(item.NameHash, out var value))
			{
				continue;
			}
			uint value2 = item.Header.Flags.Value;
			if (value.Has)
			{
				value2 = (((value2 & 0xFF) != 170) ? (value2 | 4) : ((value2 & 0xFFFFFF00u) | 4));
				item.Header.Flags = new FlagsUint(value2);
				item.Header.Volume = value.Volume;
			}
			else
			{
				value2 &= 0xFFFFFFFBu;
				if (value.Group0 == 170 && (value2 & 0xFF) == 0)
				{
					value2 = (value2 & 0xFFFFFF00u) | 0xAA;
				}
				item.Header.Flags = new FlagsUint(value2);
				item.Header.Volume = 0;
			}
			num++;
		}
		if (num != 0)
		{
			return relFile.Save();
		}
		return null;
	}

	public static bool VanillaExcept(byte[] live, byte[] vanilla, IEnumerable<uint> mixTargets, Func<byte[], byte[], bool>? also = null)
	{
		if (live.Length == vanilla.Length && live.AsSpan().SequenceEqual(vanilla))
		{
			return true;
		}
		HashSet<uint> hashes = mixTargets.Concat(OtherTweaksRules.CollisionSounds.Select(((uint Sound, short Volume) x) => x.Sound)).Concat(OtherTweaksRules.SilenceTargetsFor(vanilla)).ToHashSet();
		Dictionary<uint, SoundVolume> dictionary = ReadVolumes(vanilla, hashes);
		Dictionary<uint, SoundVolume> dictionary2 = ReadVolumes(live, hashes);
		if (dictionary == null || dictionary2 == null)
		{
			return false;
		}
		Dictionary<uint, SoundVolume> dictionary3 = new Dictionary<uint, SoundVolume>();
		foreach (var (key, soundVolume2) in dictionary2)
		{
			if (dictionary.TryGetValue(key, out var value) && value != soundVolume2)
			{
				dictionary3[key] = value;
			}
		}
		try
		{
			byte[] array = ((dictionary3.Count == 0) ? live : SetVolumes(live, dictionary3));
			if (array == null)
			{
				return false;
			}
			return array.AsSpan().SequenceEqual(vanilla) || (also?.Invoke(array, vanilla) ?? false);
		}
		catch
		{
			return false;
		}
	}

	public static AmbientMixPlan PlanFor(byte[] soundsDat54)
	{
		string sha = Sha(soundsDat54);
		lock (Gate)
		{
			int num = PlanCache.FindIndex(((string Sha, AmbientMixPlan Plan) c) => c.Sha == sha);
			if (num >= 0)
			{
				return PlanCache[num].Plan;
			}
		}
		AmbientMixPlan ambientMixPlan = AmbientMixPlan.Build(soundsDat54);
		lock (Gate)
		{
			PlanCache.Insert(0, (sha, ambientMixPlan));
			if (PlanCache.Count > 4)
			{
				PlanCache.RemoveAt(PlanCache.Count - 1);
			}
		}
		return ambientMixPlan;
	}

	public static bool SoundsVanillaExcept(byte[] live, byte[] vanilla, Func<byte[], byte[], bool>? also = null)
	{
		try
		{
			return VanillaExcept(live, vanilla, PlanFor(vanilla).AllTargets(), also);
		}
		catch
		{
			return false;
		}
	}
}
