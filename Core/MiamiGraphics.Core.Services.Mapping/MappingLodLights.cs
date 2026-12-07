using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingLodLights
{
	public sealed record VanillaLight(string Model, int Index, byte Type, byte R, byte G, byte B, float Intensity, float Falloff, float FalloffExponent, float ConeInner, float ConeOuter, float CoronaSize, float CoronaIntensity, float X, float Y, float Z, uint Hours = 15728703u);

	public readonly record struct Look(byte R, byte G, byte B, byte I, float Falloff, float Exponent, byte ConeIn, byte ConeOut, byte Corona, uint Hours = 0u)
	{
		public uint Rgbi => (uint)((I << 24) | (R << 16) | (G << 8) | B);
	}

	public readonly record struct Lamp(byte R, byte G, byte B, float Intensity);

	public readonly record struct Step(int Index, Look Final, Look Vanilla);

	private sealed class RscYmap
	{
		private byte[] _header = Array.Empty<byte>();

		private byte[] _data = Array.Empty<byte>();

		private bool _dirty;

		public YmapFile Ymap { get; private set; }

		public static RscYmap? Load(byte[] rsc)
		{
			try
			{
				if (rsc.Length <= 16 || BitConverter.ToUInt32(rsc, 0) != 927159122)
				{
					return null;
				}
				byte[] data = rsc.AsSpan(16).ToArray();
				byte[] data2 = (byte[])rsc.Clone();
				RpfResourceFileEntry entry = RpfFile.CreateResourceFileEntry(ref data2, 2u);
				byte[] array = ResourceBuilder.Decompress(data);
				YmapFile ymapFile = new YmapFile();
				ymapFile.Load((byte[])array.Clone(), entry);
				return new RscYmap
				{
					_header = rsc.AsSpan(0, 16).ToArray(),
					_data = array,
					Ymap = ymapFile
				};
			}
			catch
			{
				return null;
			}
		}

		private int Offset(ulong pointer, int itemSize, int index)
		{
			ResourceSimpleArray<MetaDataBlock> dataBlocks = Ymap.Meta.DataBlocks;
			int i = (int)(pointer & 0xFFF) - 1;
			int num = (int)((pointer >> 12) & 0xFFFFF) / itemSize;
			int num2 = index;
			for (; i >= 0 && i < dataBlocks.Count; i++)
			{
				MetaDataBlock metaDataBlock = dataBlocks[i];
				int num3 = metaDataBlock.DataLength / itemSize - num;
				if (num2 < num3)
				{
					return (int)(metaDataBlock.DataPointer & 0xFFFFFFF) + (num + num2) * itemSize;
				}
				num2 -= num3;
				num = 0;
			}
			throw new IndexOutOfRangeException($"meta array item {index}");
		}

		public void SetUInt(ulong pointer, int i, uint v)
		{
			BitConverter.TryWriteBytes(_data.AsSpan(Offset(pointer, 4, i), 4), v);
			_dirty = true;
		}

		public void SetFloat(ulong pointer, int i, float v)
		{
			BitConverter.TryWriteBytes(_data.AsSpan(Offset(pointer, 4, i), 4), v);
			_dirty = true;
		}

		public void SetByte(ulong pointer, int i, byte v)
		{
			_data[Offset(pointer, 1, i)] = v;
			_dirty = true;
		}

		public byte[]? Save()
		{
			if (!_dirty)
			{
				return null;
			}
			byte[] array = ResourceBuilder.Compress(_data);
			byte[] array2 = new byte[16 + array.Length];
			Buffer.BlockCopy(_header, 0, array2, 0, 16);
			Buffer.BlockCopy(array, 0, array2, 16, array.Length);
			return array2;
		}
	}

	public static readonly VanillaLight[] Vanilla = new VanillaLight[51]
	{
		new VanillaLight("prop_streetlight_01", 0, 2, byte.MaxValue, 104, 0, 32f, 18f, 96f, 10f, 70f, 3f, 0.1f, -0.01281f, -2.18359f, 9.10861f),
		new VanillaLight("prop_streetlight_01b", 0, 2, 120, byte.MaxValue, 232, 32f, 14f, 128f, 0f, 70f, 2f, 0.05f, -0.00057f, -2.26715f, 9.10798f),
		new VanillaLight("prop_streetlight_02", 0, 1, 219, byte.MaxValue, 218, 12f, 12f, 128f, 10f, 25f, 1f, 1f, 0.63419f, 0f, 9.15975f),
		new VanillaLight("prop_streetlight_02", 1, 1, 219, byte.MaxValue, 218, 12f, 12f, 128f, 10f, 25f, 1f, 1f, -0.60142f, 0f, 9.15975f),
		new VanillaLight("prop_streetlight_03", 0, 2, byte.MaxValue, 120, 10, 32f, 18f, 96f, 10f, 70f, 3f, 0.133f, -0.00184f, -2.23339f, 8.64967f),
		new VanillaLight("prop_streetlight_03b", 0, 2, byte.MaxValue, 110, 10, 32f, 18f, 96f, 10f, 60f, 3f, 0.133f, -0.00184f, -4.98051f, 8.63026f),
		new VanillaLight("prop_streetlight_03c", 0, 2, byte.MaxValue, 104, 0, 32f, 18f, 96f, 10f, 60f, 3f, 0.133f, -0.00184f, -4.98051f, 8.64601f),
		new VanillaLight("prop_streetlight_03d", 0, 2, byte.MaxValue, 89, 7, 32f, 18f, 64f, 10f, 45f, 3f, 0.133f, -0.00164f, -5.00027f, 8.68227f),
		new VanillaLight("prop_streetlight_03d", 1, 2, byte.MaxValue, 89, 7, 32f, 18f, 64f, 10f, 45f, 3f, 0.133f, -0.00995f, 5.00641f, 8.68227f),
		new VanillaLight("prop_streetlight_03e", 0, 2, byte.MaxValue, 104, 0, 16f, 15f, 96f, 0f, 50f, 3f, 0.133f, -0.00027f, -2.18547f, 8.66138f),
		new VanillaLight("prop_streetlight_04", 0, 2, byte.MaxValue, 120, 10, 32f, 17f, 96f, 10f, 60f, 3f, 0.01f, -0.01382f, -2.22202f, 8.43959f),
		new VanillaLight("prop_streetlight_04", 1, 2, byte.MaxValue, 115, 5, 32f, 17f, 96f, 10f, 60f, 3f, 0.01f, 0.00205f, 2.1965f, 8.43823f),
		new VanillaLight("prop_streetlight_05", 0, 2, byte.MaxValue, 162, 52, 16f, 13f, 96f, 10f, 60f, 1f, 0.75f, 1.02949f, -1.03352f, 8.69648f),
		new VanillaLight("prop_streetlight_05", 1, 2, byte.MaxValue, 159, 45, 16f, 13f, 96f, 10f, 60f, 1f, 0.75f, -1.0171f, -1.02133f, 8.69648f),
		new VanillaLight("prop_streetlight_05_b", 0, 2, byte.MaxValue, 191, 37, 32f, 17f, 128f, 10f, 60f, 2.5f, 0.5f, -1.22052f, 0.0181f, 8.47998f),
		new VanillaLight("prop_streetlight_05_b", 1, 2, byte.MaxValue, 191, 37, 16f, 3f, 96f, 10f, 90f, 3f, 1f, -1.22052f, 0.0181f, 8.43146f, 14680191u),
		new VanillaLight("prop_streetlight_05_b", 2, 2, byte.MaxValue, 191, 37, 32f, 17f, 128f, 10f, 60f, 2.5f, 0.5f, 1.2208f, -0.00722f, 8.48126f),
		new VanillaLight("prop_streetlight_05_b", 3, 2, byte.MaxValue, 191, 37, 16f, 3f, 96f, 10f, 90f, 3f, 1f, 1.2208f, -0.00722f, 8.43275f, 14680191u),
		new VanillaLight("prop_streetlight_06", 0, 1, byte.MaxValue, 227, 166, 12f, 12f, 256f, 10f, 25f, 0.8f, 1f, -0.32464f, 0.00067f, 5.24432f),
		new VanillaLight("prop_streetlight_06", 1, 1, byte.MaxValue, 227, 166, 12f, 12f, 256f, 10f, 25f, 0.8f, 1f, 0.32355f, -0.01923f, 5.24632f),
		new VanillaLight("prop_streetlight_07a", 0, 1, byte.MaxValue, 227, 166, 8f, 6f, 64f, 10f, 25f, 0.5f, 1f, -0.00954f, -0.50526f, 3.37028f),
		new VanillaLight("prop_streetlight_07b", 0, 1, byte.MaxValue, 227, 166, 8f, 6f, 64f, 10f, 25f, 0.5f, 1f, -0.00955f, -0.48432f, 3.37374f),
		new VanillaLight("prop_streetlight_07b", 1, 1, byte.MaxValue, 227, 166, 8f, 6f, 64f, 10f, 25f, 0.5f, 1f, -0.00955f, 0.48079f, 3.37374f),
		new VanillaLight("prop_streetlight_08", 0, 1, byte.MaxValue, 227, 166, 16f, 8f, 256f, 10f, 25f, 0.8f, 0.3f, 0f, 0f, 3.81722f),
		new VanillaLight("prop_streetlight_09", 0, 1, byte.MaxValue, 227, 166, 32f, 7f, 256f, 10f, 25f, 0.5f, 0.1f, -0.00318f, 0f, 4.32012f),
		new VanillaLight("prop_streetlight_10", 0, 1, byte.MaxValue, 227, 166, 7f, 2f, 64f, 10f, 25f, 0.8f, 1f, -0.43813f, 0.00334f, 3.79045f),
		new VanillaLight("prop_streetlight_10", 1, 2, byte.MaxValue, 227, 166, 7f, 6f, 64f, 10f, 85f, 0.8f, 1f, -0.43813f, 0.00334f, 3.89471f),
		new VanillaLight("prop_streetlight_10", 2, 1, byte.MaxValue, 227, 166, 7f, 2f, 64f, 10f, 90f, 0.8f, 1f, 0.43672f, 0.00661f, 3.79045f),
		new VanillaLight("prop_streetlight_10", 3, 2, byte.MaxValue, 227, 166, 7f, 6f, 64f, 10f, 85f, 0.8f, 1f, 0.43672f, 0.00661f, 3.89471f),
		new VanillaLight("prop_streetlight_11a", 0, 2, 221, 236, 231, 3f, 9f, 45f, 9f, 80f, 1.5f, 1f, -0.45395f, -0.0136f, 3.54913f),
		new VanillaLight("prop_streetlight_11b", 0, 2, 221, 236, 231, 8f, 11f, 64f, 25f, 80f, 1.5f, 1f, -0.44373f, 0f, 5.77053f),
		new VanillaLight("prop_streetlight_11c", 0, 2, 221, 236, 231, 16f, 13f, 64f, 5f, 45f, 0f, 1f, -0.44373f, 0f, 5.76738f),
		new VanillaLight("prop_streetlight_11c", 1, 2, 221, 236, 231, 16f, 2f, 64f, 5f, 90f, 1.5f, 1f, -0.44373f, 0f, 5.76738f),
		new VanillaLight("prop_streetlight_11c", 2, 2, 221, 236, 231, 16f, 13f, 64f, 5f, 45f, 0f, 1f, 0.4434f, 0f, 5.7665f),
		new VanillaLight("prop_streetlight_11c", 3, 2, 221, 236, 231, 16f, 2f, 64f, 5f, 90f, 1.5f, 1f, 0.4434f, 0f, 5.74546f),
		new VanillaLight("prop_streetlight_12a", 0, 1, 186, 230, byte.MaxValue, 32f, 5f, 256f, 10f, 25f, 0f, 0.2f, -0.23634f, -0.00684f, 2.62301f),
		new VanillaLight("prop_streetlight_12b", 0, 2, byte.MaxValue, 193, 99, 32f, 8f, 256f, 2f, 75f, 3f, 0.352f, -0.28139f, -0.00684f, 3.05775f),
		new VanillaLight("prop_streetlight_14a", 0, 2, 221, 236, 231, 16f, 14f, 96f, 10f, 45f, 0f, 0.2f, -0.0001f, 0.7266f, 8.60956f),
		new VanillaLight("prop_streetlight_14a", 1, 2, 221, 236, 231, 16f, 3f, 96f, 10f, 72f, 3f, 0.2f, -0.0001f, 0.7266f, 8.65083f),
		new VanillaLight("prop_streetlight_14a", 2, 2, 197, 240, byte.MaxValue, 16f, 14f, 96f, 10f, 45f, 0f, 0.2f, -0.0001f, -0.74135f, 8.5608f),
		new VanillaLight("prop_streetlight_14a", 3, 2, 197, 240, byte.MaxValue, 16f, 3f, 96f, 10f, 72f, 3f, 0.2f, -0.0001f, -0.71141f, 8.648f),
		new VanillaLight("prop_streetlight_15a", 0, 2, 234, 247, 225, 12f, 5f, 120f, 0f, 70f, 1.5f, 1f, 0.00839f, -0.40693f, 3.73612f),
		new VanillaLight("prop_streetlight_15a", 1, 2, 234, 247, 225, 12f, 5f, 120f, 0f, 70f, 1.5f, 1f, 0.00839f, 0.39463f, 3.73317f),
		new VanillaLight("prop_streetlight_16a", 0, 2, 234, 247, 225, 4f, 10f, 45f, 45f, 80f, 0f, 1f, -1.03564f, 0.05473f, 4.81931f),
		new VanillaLight("prop_streetlight_16a", 1, 2, 234, 247, 225, 4f, 10f, 45f, 45f, 80f, 0f, 1f, 1.02457f, 0.05473f, 4.8136f),
		new VanillaLight("prop_oldlight_01a", 0, 2, byte.MaxValue, 239, 210, 5f, 7f, 64f, 10f, 70f, 1f, 1f, 0.45966f, 0.00536f, 3.72576f),
		new VanillaLight("prop_oldlight_01b", 0, 2, byte.MaxValue, 248, 220, 5f, 10f, 64f, 10f, 70f, 1f, 1f, 0.5508f, -0.00129f, -0.35918f),
		new VanillaLight("prop_oldlight_01c", 0, 2, byte.MaxValue, 244, 200, 5f, 10f, 64f, 10f, 70f, 1f, 1f, 0.00203f, -0.00097f, -0.36447f),
		new VanillaLight("prop_traffic_01a", 0, 2, byte.MaxValue, 100, 10, 32f, 20f, 64f, 5f, 60f, 2f, 0.2f, -2.52731f, 0.00152f, 9.23971f),
		new VanillaLight("prop_traffic_01b", 0, 2, byte.MaxValue, 100, 10, 32f, 20f, 64f, 5f, 60f, 2f, 0.2f, -2.5415f, 0.00152f, 9.24527f),
		new VanillaLight("prop_traffic_01d", 0, 2, byte.MaxValue, 100, 10, 32f, 20f, 64f, 5f, 60f, 2f, 0.2f, -2.52731f, 0.00152f, 9.24895f)
	};

	public static readonly IReadOnlySet<string> NonStreetModels = new HashSet<string>(new string[3] { "prop_traffic_01a", "prop_traffic_01b", "prop_traffic_01d" }, StringComparer.OrdinalIgnoreCase);

	private static readonly Regex ParentRx = new Regex("^(?<set>[a-z0-9_]*?)distlodlights_(?<cell>(?:large|medium|small)\\d+)\\.ymap$", RegexOptions.IgnoreCase);

	private static readonly Regex ChildRx = new Regex("^(?<set>[a-z0-9_]*?)lodlights_(?<cell>(?:large|medium|small)\\d+)\\.ymap$", RegexOptions.IgnoreCase);

	public static byte EncodeIntensity(double v)
	{
		return (byte)Math.Clamp(Math.Floor(v * 255.0 / 48.0 + 1E-06), 0.0, 255.0);
	}

	public static byte EncodeAngle(double deg)
	{
		return (byte)Math.Clamp(Math.Floor(deg * 255.0 / 180.0 + 1E-06), 0.0, 255.0);
	}

	public static byte EncodeCorona(double size, double intensity)
	{
		if (!(size <= 0.0))
		{
			return (byte)Math.Clamp(Math.Floor(intensity * 255.0 / 32.0 + 1E-06), 0.0, 255.0);
		}
		return 0;
	}

	public static Look LookOf(VanillaLight v)
	{
		return new Look(v.R, v.G, v.B, EncodeIntensity(v.Intensity), v.Falloff, v.FalloffExponent, EncodeAngle(v.ConeInner), EncodeAngle(v.ConeOuter), EncodeCorona(v.CoronaSize, v.CoronaIntensity), v.Hours & 0xFFFFFF);
	}

	public static Look LookOf(LightAttributes l)
	{
		return new Look(l.ColorR, l.ColorG, l.ColorB, EncodeIntensity(l.Intensity), l.Falloff, l.FalloffExponent, EncodeAngle(l.ConeInnerAngle), EncodeAngle(l.ConeOuterAngle), EncodeCorona(l.CoronaSize, l.CoronaIntensity), l.TimeFlags & 0xFFFFFF);
	}

	public static Dictionary<(string Model, int Index), Look> FinalLooks(IReadOnlyDictionary<string, byte[]> files)
	{
		return Final(files, (VanillaLight v, LightAttributes? la) => (la != null) ? LookOf(la) : LookOf(v) with
		{
			I = 0
		});
	}

	public static Dictionary<(string Model, int Index), Lamp> FinalLamps(IReadOnlyDictionary<string, byte[]> files)
	{
		return Final(files, (VanillaLight v, LightAttributes? la) => (la != null) ? new Lamp(la.ColorR, la.ColorG, la.ColorB, la.Intensity) : new Lamp(v.R, v.G, v.B, 0f));
	}

	private static Dictionary<(string Model, int Index), T> Final<T>(IReadOnlyDictionary<string, byte[]> files, Func<VanillaLight, LightAttributes?, T> map)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (var (key, value) in files)
		{
			dictionary[key] = value;
		}
		Dictionary<(string, int), T> dictionary2 = new Dictionary<(string, int), T>();
		foreach (IGrouping<string, VanillaLight> item in Vanilla.GroupBy((VanillaLight v) => v.Model, StringComparer.OrdinalIgnoreCase))
		{
			List<(LightAttributes, global::System.Numerics.Vector3)> list = ModelLights(dictionary, item.Key);
			if (list == null)
			{
				continue;
			}
			List<VanillaLight> list2 = item.ToList();
			foreach (VanillaLight item2 in list2)
			{
				if (list.Count == 0)
				{
					dictionary2[(item2.Model, item2.Index)] = map(item2, null);
					continue;
				}
				global::System.Numerics.Vector3 at = new global::System.Numerics.Vector3(item2.X, item2.Y, item2.Z);
				(LightAttributes, global::System.Numerics.Vector3) tuple = ((list.Count == list2.Count) ? list[item2.Index] : list.OrderBy(((LightAttributes la, global::System.Numerics.Vector3 pos) l) => global::System.Numerics.Vector3.DistanceSquared(l.pos, at)).First());
				dictionary2[(item2.Model, item2.Index)] = map(item2, tuple.Item1);
			}
		}
		return dictionary2;
	}

	private static List<(LightAttributes la, global::System.Numerics.Vector3 pos)>? ModelLights(Dictionary<string, byte[]> files, string model)
	{
		try
		{
			if (files.TryGetValue(model + ".ydr", out byte[] value))
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(value);
				return (ydrFile.Drawable?.LightAttributes?.data_items ?? Array.Empty<LightAttributes>()).Select((LightAttributes lightAttributes) => (l: lightAttributes, new global::System.Numerics.Vector3(lightAttributes.Position.X, lightAttributes.Position.Y, lightAttributes.Position.Z))).ToList();
			}
			if (!files.TryGetValue(model + ".yft", out byte[] value2))
			{
				return null;
			}
			YftFile yftFile = new YftFile();
			yftFile.Load(value2);
			Bone[] array = yftFile.Fragment?.Drawable?.Skeleton?.Bones?.Items;
			List<(LightAttributes, global::System.Numerics.Vector3)> list = new List<(LightAttributes, global::System.Numerics.Vector3)>();
			LightAttributes[] array2 = yftFile.Fragment?.LightAttributes?.data_items ?? Array.Empty<LightAttributes>();
			foreach (LightAttributes l in array2)
			{
				global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(l.Position.X, l.Position.Y, l.Position.Z);
				Bone bone = ((array != null) ? array.FirstOrDefault((Bone b) => b.Tag == l.BoneId) : null);
				if (bone != null)
				{
					Matrix absTransform = bone.AbsTransform;
					vector = global::System.Numerics.Vector3.Transform(vector, new Matrix4x4(absTransform.M11, absTransform.M12, absTransform.M13, absTransform.M14, absTransform.M21, absTransform.M22, absTransform.M23, absTransform.M24, absTransform.M31, absTransform.M32, absTransform.M33, absTransform.M34, absTransform.M41, absTransform.M42, absTransform.M43, absTransform.M44));
				}
				list.Add((l, vector));
			}
			return list;
		}
		catch
		{
			return null;
		}
	}

	public static List<VanillaLight> Candidates(uint timeAndStateFlags, float falloff, float exponent, byte coneIn, byte coneOut, byte corona, uint rgbi)
	{
		int type = (int)((timeAndStateFlags >> 26) & 7);
		byte r = (byte)(rgbi >> 16);
		byte g = (byte)(rgbi >> 8);
		byte b = (byte)rgbi;
		List<VanillaLight> list = Vanilla.Where((VanillaLight v) => Base(v) && Cone(v) && EncodeCorona(v.CoronaSize, v.CoronaIntensity) == corona).ToList();
		if (list.Count == 0)
		{
			list = Vanilla.Where(Base).ToList();
		}
		if (list.Count == 0)
		{
			list = Vanilla.Where((VanillaLight v) => v.Type == type && Cone(v) && Colour(v)).ToList();
		}
		if (list.Count > 1)
		{
			List<VanillaLight> list2 = list.Where(Colour).ToList();
			if (list2.Count > 0)
			{
				list = list2;
			}
		}
		return list;
		bool Base(VanillaLight v)
		{
			if (v.Type == type && Math.Abs(v.Falloff - falloff) < 0.01f)
			{
				return Math.Abs(v.FalloffExponent - exponent) < 0.01f;
			}
			return false;
		}
		bool Colour(VanillaLight v)
		{
			if (Math.Abs(v.R - r) <= 2 && Math.Abs(v.G - g) <= 2)
			{
				return Math.Abs(v.B - b) <= 2;
			}
			return false;
		}
		bool Cone(VanillaLight v)
		{
			if (EncodeAngle(v.ConeInner) == coneIn)
			{
				return EncodeAngle(v.ConeOuter) == coneOut;
			}
			return false;
		}
	}

	public static VanillaLight? NonStreetMatch(uint timeAndStateFlags, float falloff, float exponent, byte coneIn, byte coneOut, uint rgbi)
	{
		int type = (int)((timeAndStateFlags >> 26) & 7);
		byte r = (byte)(rgbi >> 16);
		byte g = (byte)(rgbi >> 8);
		byte b = (byte)rgbi;
		return Vanilla.FirstOrDefault((VanillaLight v) => NonStreetModels.Contains(v.Model) && v.Type == type && Math.Abs(v.Falloff - falloff) < 0.01f && Math.Abs(v.FalloffExponent - exponent) < 0.01f && EncodeAngle(v.ConeInner) == coneIn && EncodeAngle(v.ConeOuter) == coneOut && Math.Abs(v.R - r) <= 2 && Math.Abs(v.G - g) <= 2 && Math.Abs(v.B - b) <= 2);
	}

	public static List<Step> Plan(YmapFile parent, YmapFile child, IReadOnlyDictionary<(string Model, int Index), Look> looks)
	{
		List<Step> list = new List<Step>();
		YmapDistantLODLights distantLODLights = parent.DistantLODLights;
		YmapLODLights lODLights = child.LODLights;
		if (distantLODLights?.colours == null || lODLights?.falloff == null || looks.Count == 0)
		{
			return list;
		}
		int val = Math.Min(distantLODLights.CDistantLODLight.numStreetLights, distantLODLights.colours.Length);
		val = Math.Min(val, new int[6]
		{
			lODLights.falloff.Length,
			lODLights.falloffExponent?.Length ?? 0,
			lODLights.timeAndStateFlags?.Length ?? 0,
			lODLights.coneInnerAngle?.Length ?? 0,
			lODLights.coneOuterAngleOrCapExt?.Length ?? 0,
			lODLights.coronaIntensity?.Length ?? 0
		}.Min());
		for (int i = 0; i < val; i++)
		{
			foreach (VanillaLight item in Candidates(lODLights.timeAndStateFlags[i], lODLights.falloff[i], lODLights.falloffExponent[i], lODLights.coneInnerAngle[i], lODLights.coneOuterAngleOrCapExt[i], lODLights.coronaIntensity[i], distantLODLights.colours[i]))
			{
				if (!NonStreetModels.Contains(item.Model) && looks.TryGetValue((item.Model, item.Index), out var value))
				{
					list.Add(new Step(i, value, LookOf(item)));
					break;
				}
			}
		}
		if (looks.Keys.Any(((string Model, int Index) k) => NonStreetModels.Contains(k.Model)))
		{
			int num = new int[7]
			{
				distantLODLights.colours.Length,
				lODLights.falloff.Length,
				lODLights.falloffExponent?.Length ?? 0,
				lODLights.timeAndStateFlags?.Length ?? 0,
				lODLights.coneInnerAngle?.Length ?? 0,
				lODLights.coneOuterAngleOrCapExt?.Length ?? 0,
				lODLights.coronaIntensity?.Length ?? 0
			}.Min();
			for (int num2 = val; num2 < num; num2++)
			{
				VanillaLight vanillaLight = NonStreetMatch(lODLights.timeAndStateFlags[num2], lODLights.falloff[num2], lODLights.falloffExponent[num2], lODLights.coneInnerAngle[num2], lODLights.coneOuterAngleOrCapExt[num2], distantLODLights.colours[num2]);
				if (vanillaLight != null && looks.TryGetValue((vanillaLight.Model, vanillaLight.Index), out var value2))
				{
					list.Add(new Step(num2, value2, LookOf(vanillaLight)));
				}
			}
		}
		return list;
	}

	public static bool IsParent(string name, out string set, out string cell)
	{
		Match match = ParentRx.Match(name);
		set = (match.Success ? match.Groups["set"].Value.ToLowerInvariant() : "");
		cell = (match.Success ? match.Groups["cell"].Value.ToLowerInvariant() : "");
		return match.Success;
	}

	public static bool IsChild(string name, out string set, out string cell)
	{
		set = (cell = "");
		if (ParentRx.IsMatch(name))
		{
			return false;
		}
		Match match = ChildRx.Match(name);
		if (!match.Success)
		{
			return false;
		}
		set = match.Groups["set"].Value.ToLowerInvariant();
		cell = match.Groups["cell"].Value.ToLowerInvariant();
		return true;
	}

	public static byte[]? PatchParent(byte[] rsc, IReadOnlyList<Step> plan)
	{
		RscYmap rscYmap = RscYmap.Load(rsc);
		YmapDistantLODLights ymapDistantLODLights = rscYmap?.Ymap.DistantLODLights;
		if (rscYmap == null || ymapDistantLODLights?.colours == null)
		{
			return null;
		}
		ulong pointer = ymapDistantLODLights.CDistantLODLight.RGBI.Pointer;
		foreach (Step item in plan)
		{
			if (item.Index < ymapDistantLODLights.colours.Length)
			{
				uint num = ymapDistantLODLights.colours[item.Index];
				if (num >> 24 != item.Final.I || Math.Abs((int)(((num >> 16) & 0xFF) - item.Final.R)) > 2 || Math.Abs((int)(((num >> 8) & 0xFF) - item.Final.G)) > 2 || Math.Abs((int)((num & 0xFF) - item.Final.B)) > 2)
				{
					rscYmap.SetUInt(pointer, item.Index, item.Final.Rgbi);
				}
			}
		}
		return rscYmap.Save();
	}

	public static byte[]? PatchChild(byte[] rsc, IReadOnlyList<Step> plan)
	{
		RscYmap rscYmap = RscYmap.Load(rsc);
		YmapLODLights ymapLODLights = rscYmap?.Ymap.LODLights;
		if (rscYmap == null || ymapLODLights?.falloff == null)
		{
			return null;
		}
		CLODLight cLODLight = ymapLODLights.CLODLight;
		foreach (Step item in plan)
		{
			int index = item.Index;
			if (index >= ymapLODLights.falloff.Length)
			{
				continue;
			}
			Look final = item.Final;
			Look vanilla = item.Vanilla;
			Look look = final;
			if (look.Falloff != vanilla.Falloff && vanilla.Falloff > 0f)
			{
				float num = (float)Math.Clamp((double)ymapLODLights.falloff[index] * (double)look.Falloff / (double)vanilla.Falloff, 0.5, 120.0);
				if (num != ymapLODLights.falloff[index])
				{
					rscYmap.SetFloat(cLODLight.falloff.Pointer, index, num);
				}
			}
			if (look.Exponent != vanilla.Exponent && ymapLODLights.falloffExponent[index] != look.Exponent)
			{
				rscYmap.SetFloat(cLODLight.falloffExponent.Pointer, index, look.Exponent);
			}
			if (look.ConeIn != vanilla.ConeIn && ymapLODLights.coneInnerAngle[index] != look.ConeIn)
			{
				rscYmap.SetByte(cLODLight.coneInnerAngle.Pointer, index, look.ConeIn);
			}
			if (look.ConeOut != vanilla.ConeOut && ymapLODLights.coneOuterAngleOrCapExt[index] != look.ConeOut)
			{
				rscYmap.SetByte(cLODLight.coneOuterAngleOrCapExt.Pointer, index, look.ConeOut);
			}
			if (look.Corona != vanilla.Corona && ymapLODLights.coronaIntensity[index] != look.Corona)
			{
				rscYmap.SetByte(cLODLight.coronaIntensity.Pointer, index, look.Corona);
			}
			if (look.Hours != 0 && vanilla.Hours != 0 && look.Hours != vanilla.Hours)
			{
				uint num2 = ymapLODLights.timeAndStateFlags[index];
				uint num3 = (num2 & 0xFF000000u) | (look.Hours & 0xFFFFFF);
				if (num3 != num2)
				{
					rscYmap.SetUInt(cLODLight.timeAndStateFlags.Pointer, index, num3);
				}
			}
		}
		return rscYmap.Save();
	}

	public static YmapFile? LoadYmap(byte[] rsc)
	{
		return RscYmap.Load(rsc)?.Ymap;
	}

	public static string ContentHash(byte[] rsc)
	{
		byte[] array = rsc;
		try
		{
			if (rsc.Length > 16 && BitConverter.ToUInt32(rsc, 0) == 927159122)
			{
				byte[] array2 = ResourceBuilder.Decompress(rsc.AsSpan(16).ToArray());
				array = new byte[array2.Length + 8];
				Buffer.BlockCopy(rsc, 8, array, 0, 8);
				Buffer.BlockCopy(array2, 0, array, 8, array2.Length);
			}
		}
		catch
		{
			array = rsc;
		}
		return Convert.ToHexString(SHA256.HashData(array)).ToLowerInvariant();
	}
}
