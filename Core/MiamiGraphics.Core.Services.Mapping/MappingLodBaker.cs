using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using CodeWalker;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using ImageMagick;
using MiamiGraphics.Core.Services.Arena;
using MiamiGraphics.Core.System;
using SharpDX;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingLodBaker
{
	public sealed class LodRef
	{
		[JsonPropertyName("h")]
		public uint Hash { get; set; }

		[JsonPropertyName("lvl")]
		public int Level { get; set; }

		[JsonPropertyName("ydd")]
		public string Ydd { get; set; } = "";

		[JsonPropertyName("txd")]
		public string Txd { get; set; } = "";

		[JsonPropertyName("p")]
		public float[] P { get; set; } = new float[3];

		[JsonPropertyName("q")]
		public float[] Q { get; set; } = new float[4] { 0f, 0f, 0f, 1f };

		[JsonPropertyName("s")]
		public float[] S { get; set; } = new float[3] { 1f, 1f, 1f };

		[JsonPropertyName("of")]
		public List<string> Of { get; set; } = new List<string>();

		[JsonIgnore]
		public bool StandIn { get; set; }
	}

	public sealed class LodIndex
	{
		[JsonPropertyName("v")]
		public int V { get; set; } = 1;

		[JsonPropertyName("lods")]
		public List<LodRef> Lods { get; set; } = new List<LodRef>();

		[JsonPropertyName("parents")]
		public Dictionary<string, string> Parents { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		[JsonPropertyName("users")]
		public Dictionary<string, List<string>> Users { get; set; } = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

		[JsonPropertyName("inst")]
		public List<PropInst> Inst { get; set; } = new List<PropInst>();

		[JsonPropertyName("daySigns")]
		public List<string> DaySigns { get; set; } = new List<string>();

		[JsonPropertyName("strict")]
		public bool Strict { get; set; }

		[JsonPropertyName("ydr")]
		public List<string> Ydr { get; set; } = new List<string>();

		[JsonPropertyName("hd")]
		public List<PropInst> Hd { get; set; } = new List<PropInst>();
	}

	public sealed class PropInst
	{
		[JsonPropertyName("a")]
		public string A { get; set; } = "";

		[JsonPropertyName("p")]
		public float[] P { get; set; } = new float[3];

		[JsonPropertyName("q")]
		public float[] Q { get; set; } = new float[4] { 0f, 0f, 0f, 1f };

		[JsonPropertyName("tint")]
		public int Tint { get; set; }

		[JsonPropertyName("txd")]
		[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
		public string? Txd { get; set; }
	}

	private sealed class Mips
	{
		public readonly List<(byte[] px, int w, int h)> Levels = new List<(byte[], int, int)>();

		private const int MaxSide = 1024;

		private readonly int _skip;

		public int W { get; }

		public int H { get; }

		public Mips(byte[] px, int w, int h)
		{
			int num = w;
			int num2 = h;
			W = num;
			H = num2;
			while ((w > 1024 || h > 1024) && (w > 1 || h > 1))
			{
				(px, w, h) = ArenaBuilder.Half(px, w, h);
				_skip++;
			}
			Levels.Add((px, w, h));
			while (w > 1 || h > 1)
			{
				(px, w, h) = ArenaBuilder.Half(px, w, h);
				Levels.Add((px, w, h));
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public global::System.Numerics.Vector4 Sample(global::System.Numerics.Vector2 uv, float level)
		{
			int index = Math.Clamp((int)MathF.Round(level) - _skip, 0, Levels.Count - 1);
			(byte[], int, int) tuple = Levels[index];
			byte[] px = tuple.Item1;
			int w = tuple.Item2;
			int h = tuple.Item3;
			float num = uv.X * (float)w - 0.5f;
			float num2 = uv.Y * (float)h - 0.5f;
			int num3 = (int)MathF.Floor(num);
			int num4 = (int)MathF.Floor(num2);
			float amount = num - (float)num3;
			float amount2 = num2 - (float)num4;
			global::System.Numerics.Vector4 value = global::System.Numerics.Vector4.Lerp(P(num3, num4), P(num3 + 1, num4), amount);
			global::System.Numerics.Vector4 value2 = global::System.Numerics.Vector4.Lerp(P(num3, num4 + 1), P(num3 + 1, num4 + 1), amount);
			return global::System.Numerics.Vector4.Lerp(value, value2, amount2);
			global::System.Numerics.Vector4 P(int xi, int yi)
			{
				xi = (xi % w + w) % w;
				yi = (yi % h + h) % h;
				int num5 = (yi * w + xi) * 4;
				return new global::System.Numerics.Vector4((int)px[num5 + 2], (int)px[num5 + 1], (int)px[num5], (int)px[num5 + 3]);
			}
		}

		public static byte[] Premultiply(byte[] px)
		{
			for (int i = 0; i + 3 < px.Length; i += 4)
			{
				int num = px[i + 3];
				px[i] = (byte)(px[i] * num / 255);
				px[i + 1] = (byte)(px[i + 1] * num / 255);
				px[i + 2] = (byte)(px[i + 2] * num / 255);
			}
			return px;
		}
	}

	private enum Layer : byte
	{
		Opaque,
		Blend,
		Cutout
	}

	private struct HdTri
	{
		public global::System.Numerics.Vector3 A;

		public global::System.Numerics.Vector3 B;

		public global::System.Numerics.Vector3 C;

		public global::System.Numerics.Vector3 N;

		public global::System.Numerics.Vector2 Ta;

		public global::System.Numerics.Vector2 Tb;

		public global::System.Numerics.Vector2 Tc;

		public int Tex;

		public global::System.Numerics.Vector3 Pa;

		public global::System.Numerics.Vector3 Pb;

		public global::System.Numerics.Vector3 Pc;

		public float Va;

		public float Vb;

		public float Vc;

		public Layer Layer;

		public byte Set;

		public int Model;

		public float WorldPerUv;

		public bool Emissive;
	}

	private sealed class HdSet
	{
		public sealed class View
		{
			public readonly struct Cand(int i, float u0, float u1, float v0, float v1, float d0, float d1)
			{
				public readonly int I = i;

				public readonly float U0 = u0;

				public readonly float U1 = u1;

				public readonly float V0 = v0;

				public readonly float V1 = v1;

				public readonly float D0 = d0;

				public readonly float D1 = d1;
			}

			private readonly HdSet _set;

			private readonly global::System.Numerics.Vector3 _n;

			private readonly bool[]? _accept;

			private readonly global::System.Numerics.Vector3 _u;

			private readonly global::System.Numerics.Vector3 _v;

			private readonly Dictionary<(int, int, int), Cand[]> _cells = new Dictionary<(int, int, int), Cand[]>();

			public readonly List<(int, int, int)> Path = new List<(int, int, int)>(8);

			public readonly List<(float t, int i, global::System.Numerics.Vector3 bary)> Hits = new List<(float, int, global::System.Numerics.Vector3)>(8);

			public global::System.Numerics.Vector3 N => _n;

			public View(HdSet set, global::System.Numerics.Vector3 n, bool[]? accept)
			{
				_set = set;
				_n = n;
				_accept = accept;
				global::System.Numerics.Vector3 vector = ((n.LengthSquared() > 0f) ? global::System.Numerics.Vector3.Normalize(n) : global::System.Numerics.Vector3.UnitZ);
				_u = global::System.Numerics.Vector3.Normalize(global::System.Numerics.Vector3.Cross(vector, (MathF.Abs(vector.Z) < 0.9f) ? global::System.Numerics.Vector3.UnitZ : global::System.Numerics.Vector3.UnitX));
				_v = global::System.Numerics.Vector3.Cross(vector, _u);
			}

			public float U(global::System.Numerics.Vector3 p)
			{
				return global::System.Numerics.Vector3.Dot(p, _u);
			}

			public float V(global::System.Numerics.Vector3 p)
			{
				return global::System.Numerics.Vector3.Dot(p, _v);
			}

			[MethodImpl(MethodImplOptions.AggressiveOptimization)]
			public Cand[] Cell((int, int, int) c)
			{
				if (_cells.TryGetValue(c, out Cand[] value))
				{
					return value;
				}
				if (!_set.Grid.TryGetValue(c, out List<int> value2))
				{
					value = Array.Empty<Cand>();
				}
				else
				{
					List<Cand> list = new List<Cand>(value2.Count);
					foreach (int item in value2)
					{
						HdTri hdTri = _set.Tris[item];
						if (!(global::System.Numerics.Vector3.Dot(hdTri.N, _n) < 0.3f) && (hdTri.Model < 0 || _accept == null || _accept[hdTri.Model]))
						{
							float val = U(hdTri.A);
							float val2 = U(hdTri.B);
							float val3 = U(hdTri.C);
							float val4 = V(hdTri.A);
							float val5 = V(hdTri.B);
							float val6 = V(hdTri.C);
							float val7 = global::System.Numerics.Vector3.Dot(hdTri.A, _n);
							float val8 = global::System.Numerics.Vector3.Dot(hdTri.B, _n);
							float val9 = global::System.Numerics.Vector3.Dot(hdTri.C, _n);
							float num = Math.Min(val, Math.Min(val2, val3));
							float num2 = Math.Max(val, Math.Max(val2, val3));
							float num3 = Math.Min(val4, Math.Min(val5, val6));
							float num4 = Math.Max(val4, Math.Max(val5, val6));
							float num5 = Math.Min(val7, Math.Min(val8, val9));
							float num6 = Math.Max(val7, Math.Max(val8, val9));
							float num7 = (num2 - num) * 0.0003f + 0.01f;
							float num8 = (num4 - num3) * 0.0003f + 0.01f;
							float num9 = (num6 - num5) * 0.0003f + 0.01f;
							list.Add(new Cand(item, num - num7, num2 + num7, num3 - num8, num4 + num8, num5 - num9, num6 + num9));
						}
					}
					value = list.ToArray();
				}
				return _cells[c] = value;
			}
		}

		public readonly List<HdTri> Tris = new List<HdTri>();

		public readonly List<Lazy<Mips?>> Textures = new List<Lazy<Mips>>();

		public readonly List<string> Models = new List<string>();

		public readonly Dictionary<(int, int, int), List<int>> Grid = new Dictionary<(int, int, int), List<int>>();

		public readonly HashSet<(int, int, int)> ChangedCells = new HashSet<(int, int, int)>();

		public global::System.Numerics.Vector3 Min = new global::System.Numerics.Vector3(float.MaxValue);

		public global::System.Numerics.Vector3 Max = new global::System.Numerics.Vector3(float.MinValue);

		public int Changed;

		public void Build()
		{
			for (int i = 0; i < Tris.Count; i++)
			{
				HdTri hdTri = Tris[i];
				global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Min(hdTri.A, global::System.Numerics.Vector3.Min(hdTri.B, hdTri.C));
				global::System.Numerics.Vector3 value2 = global::System.Numerics.Vector3.Max(hdTri.A, global::System.Numerics.Vector3.Max(hdTri.B, hdTri.C));
				bool flag = hdTri.Set != 3;
				if (flag)
				{
					Min = global::System.Numerics.Vector3.Min(Min, value);
					Max = global::System.Numerics.Vector3.Max(Max, value2);
					Changed++;
				}
				for (int j = Cl(value.X); j <= Cl(value2.X); j++)
				{
					for (int k = Cl(value.Y); k <= Cl(value2.Y); k++)
					{
						for (int l = Cl(value.Z); l <= Cl(value2.Z); l++)
						{
							if (!Grid.TryGetValue((j, k, l), out List<int> value3))
							{
								value3 = (Grid[(j, k, l)] = new List<int>());
							}
							value3.Add(i);
							if (flag)
							{
								ChangedCells.Add((j, k, l));
							}
						}
					}
				}
			}
		}

		public bool AnyChanged(global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi)
		{
			lo -= new global::System.Numerics.Vector3(2.5f);
			hi += new global::System.Numerics.Vector3(2.5f);
			for (int i = Cl(lo.X); i <= Cl(hi.X); i++)
			{
				for (int j = Cl(lo.Y); j <= Cl(hi.Y); j++)
				{
					for (int k = Cl(lo.Z); k <= Cl(hi.Z); k++)
					{
						if (ChangedCells.Contains((i, j, k)))
						{
							return true;
						}
					}
				}
			}
			return false;
		}

		public static int Cl(float v)
		{
			return (int)MathF.Floor(v / 2f);
		}

		private static void SegmentCells(global::System.Numerics.Vector3 o, global::System.Numerics.Vector3 d, float len, List<(int, int, int)> path)
		{
			path.Clear();
			int num = Cl(o.X);
			int num2 = Cl(o.Y);
			int num3 = Cl(o.Z);
			global::System.Numerics.Vector3 vector = o + d * len;
			int num4 = Cl(vector.X);
			int num5 = Cl(vector.Y);
			int num6 = Cl(vector.Z);
			int num7 = Math.Sign(d.X);
			int num8 = Math.Sign(d.Y);
			int num9 = Math.Sign(d.Z);
			float num10 = First(o.X, num, num7, d.X);
			float num11 = First(o.Y, num2, num8, d.Y);
			float num12 = First(o.Z, num3, num9, d.Z);
			float num13 = ((num7 == 0) ? float.MaxValue : (2f / MathF.Abs(d.X)));
			float num14 = ((num8 == 0) ? float.MaxValue : (2f / MathF.Abs(d.Y)));
			float num15 = ((num9 == 0) ? float.MaxValue : (2f / MathF.Abs(d.Z)));
			path.Add((num, num2, num3));
			int num16 = 0;
			while ((num != num4 || num2 != num5 || num3 != num6) && num16 < 64)
			{
				if (num10 <= num11 && num10 <= num12)
				{
					if (num10 > len)
					{
						break;
					}
					num += num7;
					num10 += num13;
				}
				else if (num11 <= num12)
				{
					if (num11 > len)
					{
						break;
					}
					num2 += num8;
					num11 += num14;
				}
				else
				{
					if (num12 > len)
					{
						break;
					}
					num3 += num9;
					num12 += num15;
				}
				path.Add((num, num2, num3));
				num16++;
			}
			static float First(float pos, int cell, int s, float dd)
			{
				if (s != 0)
				{
					return (((s > 0) ? ((float)(cell + 1) * 2f) : ((float)cell * 2f)) - pos) / dd;
				}
				return float.MaxValue;
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public void Query(global::System.Numerics.Vector3 p, global::System.Numerics.Vector3 n, View view)
		{
			global::System.Numerics.Vector3 vector = p + n * 2.5f;
			global::System.Numerics.Vector3 d = -n;
			List<(float, int, global::System.Numerics.Vector3)> hits = view.Hits;
			hits.Clear();
			SegmentCells(vector, d, 5f, view.Path);
			bool flag = n == view.N;
			float num = (flag ? view.U(vector) : 0f);
			float num2 = (flag ? view.V(vector) : 0f);
			float num3 = (flag ? n.LengthSquared() : 0f);
			float num4 = (flag ? global::System.Numerics.Vector3.Dot(vector, n) : 0f);
			float num5 = (flag ? (num4 - 5f * num3) : 0f);
			foreach (var item in view.Path)
			{
				View.Cand[] array = view.Cell(item);
				for (int i = 0; i < array.Length; i++)
				{
					View.Cand cand = array[i];
					if (flag && (num < cand.U0 || num > cand.U1 || num2 < cand.V0 || num2 > cand.V1 || cand.D1 < num5 || cand.D0 > num4))
					{
						continue;
					}
					int i2 = cand.I;
					HdTri hdTri = Tris[i2];
					if (!RayTri(vector, d, hdTri.A, hdTri.B, hdTri.C, out var t, out var bary) || t > 5f)
					{
						continue;
					}
					bool flag2 = false;
					foreach (var item2 in hits)
					{
						if (item2.Item2 == i2)
						{
							flag2 = true;
							break;
						}
					}
					if (!flag2)
					{
						hits.Add((t, i2, bary));
					}
				}
			}
			if (hits.Count > 1)
			{
				hits.Sort(((float t, int i, global::System.Numerics.Vector3 bary) a, (float t, int i, global::System.Numerics.Vector3 bary) b) => a.t.CompareTo(b.t));
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public bool Differs(List<(float t, int i, global::System.Numerics.Vector3 bary)> hits)
		{
			foreach (var hit in hits)
			{
				int item = hit.i;
				HdTri hdTri = Tris[item];
				if (hdTri.Set != 3)
				{
					return true;
				}
				if (hdTri.Layer == Layer.Opaque)
				{
					return false;
				}
			}
			return false;
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public bool Removed(List<(float t, int i, global::System.Numerics.Vector3 bary)> hits)
		{
			float num = -1f;
			foreach (var hit in hits)
			{
				float item = hit.t;
				int item2 = hit.i;
				HdTri hdTri = Tris[item2];
				if (num < 0f)
				{
					if (hdTri.Set == 3)
					{
						if (hdTri.Layer == Layer.Opaque)
						{
							return false;
						}
						continue;
					}
					if (hdTri.Set != 1)
					{
						return false;
					}
					num = item;
				}
				else if ((hdTri.Set & 2) != 0)
				{
					return item - num > 0.001f;
				}
			}
			return num >= 0f;
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public bool RemovedDetail(List<(float t, int i, global::System.Numerics.Vector3 bary)> hits)
		{
			foreach (var hit in hits)
			{
				float item = hit.t;
				int item2 = hit.i;
				HdTri hdTri = Tris[item2];
				if (hdTri.Set == 3)
				{
					if (hdTri.Layer == Layer.Opaque)
					{
						return false;
					}
				}
				else
				{
					if (hdTri.Set != 1 || hdTri.Model < 0)
					{
						continue;
					}
					bool flag = false;
					foreach (var hit2 in hits)
					{
						float item3 = hit2.t;
						int item4 = hit2.i;
						HdTri hdTri2 = Tris[item4];
						if ((hdTri2.Set & 2) != 0 && hdTri2.Model == hdTri.Model && MathF.Abs(item3 - item) <= 0.001f)
						{
							flag = true;
							break;
						}
					}
					if (!flag)
					{
						return true;
					}
				}
			}
			return false;
		}

		public global::System.Numerics.Vector3 Composite(List<(float t, int i, global::System.Numerics.Vector3 bary)> hits, byte set, float step, global::System.Numerics.Vector3 bg)
		{
			float cover;
			return Composite(hits, set, step, bg, out cover);
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public global::System.Numerics.Vector3 Composite(List<(float t, int i, global::System.Numerics.Vector3 bary)> hits, byte set, float step, global::System.Numerics.Vector3 bg, out float cover)
		{
			global::System.Numerics.Vector3 zero = global::System.Numerics.Vector3.Zero;
			float num = 0f;
			foreach (var hit in hits)
			{
				int item = hit.i;
				global::System.Numerics.Vector3 item2 = hit.bary;
				HdTri hdTri = Tris[item];
				if ((hdTri.Set & set) == 0)
				{
					continue;
				}
				Mips mips = ((hdTri.Tex >= 0) ? Textures[hdTri.Tex].Value : null);
				if (mips == null)
				{
					if (hdTri.Layer == Layer.Opaque)
					{
						zero += (1f - num) * bg;
						num = 1f;
						break;
					}
					continue;
				}
				global::System.Numerics.Vector2 uv = hdTri.Ta * item2.X + hdTri.Tb * item2.Y + hdTri.Tc * item2.Z;
				float level = MathF.Log2(Math.Max(1f, step * MathF.Sqrt(mips.W * mips.H) / Math.Max(0.0001f, hdTri.WorldPerUv)));
				global::System.Numerics.Vector4 vector = mips.Sample(uv, level);
				global::System.Numerics.Vector3 vector2 = hdTri.Pa * item2.X + hdTri.Pb * item2.Y + hdTri.Pc * item2.Z;
				global::System.Numerics.Vector3 vector3 = new global::System.Numerics.Vector3(vector.X * vector2.X, vector.Y * vector2.Y, vector.Z * vector2.Z);
				if (hdTri.Layer == Layer.Opaque)
				{
					zero += (1f - num) * vector3;
					num = 1f;
					break;
				}
				float num2 = ((hdTri.Layer == Layer.Blend) ? Math.Clamp(hdTri.Va * item2.X + hdTri.Vb * item2.Y + hdTri.Vc * item2.Z, 0f, 1f) : 1f);
				zero += (1f - num) * num2 * vector3;
				num += (1f - num) * num2 * Math.Clamp(vector.W / 255f, 0f, 1f);
				if (num >= 0.995f)
				{
					break;
				}
			}
			cover = num;
			if (num < 0.995f)
			{
				zero += (1f - num) * bg;
			}
			return zero;
		}
	}

	private struct LodTri
	{
		public global::System.Numerics.Vector3 A;

		public global::System.Numerics.Vector3 B;

		public global::System.Numerics.Vector3 C;

		public global::System.Numerics.Vector3 N;

		public global::System.Numerics.Vector2 Ta;

		public global::System.Numerics.Vector2 Tb;

		public global::System.Numerics.Vector2 Tc;

		public int Ref;

		public int Geo;

		public int Ia;

		public int Ib;

		public int Ic;
	}

	private sealed record TexSpace(byte[] Px, int W, int H, int[] Covered, global::System.Numerics.Vector2 Scale, global::System.Numerics.Vector2 Off, bool Wrap);

	private sealed class SplitPanel
	{
		public readonly List<LodTri> Tris = new List<LodTri>();

		public readonly List<int> Faces = new List<int>();

		public int X0;

		public int Y0;

		public int CW;

		public int CH;

		public float KX = 1f;

		public float KY = 1f;

		public byte[] Img = Array.Empty<byte>();

		public int SW => Side(CW, KX);

		public int SH => Side(CH, KY);
	}

	internal readonly record struct PanelSum(global::System.Numerics.Vector3 Acc, float W, int Parts, float Score);

	private sealed class FaceCells
	{
		public readonly List<(int ti, bool inside, global::System.Numerics.Vector3 bg, global::System.Numerics.Vector3 e, global::System.Numerics.Vector3 o, float f, float wgt)> Cells = new List<(int, bool, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, float)>();

		public readonly List<(int ti, bool inside, global::System.Numerics.Vector3 bg)> Blind = new List<(int, bool, global::System.Numerics.Vector3)>();

		private int _dropped;

		public float Dens;

		public FaceMap Map;

		public int SeenTex;

		public int Seen;

		public int Removed;

		public int CellsIn;

		public int Gone;

		public bool Dropped { get; private set; }

		public int Count
		{
			get
			{
				if (!Dropped)
				{
					return Cells.Count;
				}
				return _dropped;
			}
		}

		public void Drop()
		{
			_dropped = Cells.Count;
			Dropped = true;
			Cells.Clear();
			Cells.TrimExcess();
			Blind.Clear();
			Blind.TrimExcess();
		}

		public bool BlindOk(FaceMap map)
		{
			if (Blind.Count > 0 && map.Replace < 0.5f && CellsIn >= 8)
			{
				return CellsIn * 5 >= SeenTex * 4;
			}
			return false;
		}
	}

	internal readonly struct FaceMap
	{
		private readonly global::System.Numerics.Vector3 _k;

		private readonly global::System.Numerics.Vector3 _b;

		private readonly bool _byLuma;

		private readonly float _replace;

		public float Replace => _replace;

		public bool Flat { get; init; }

		public static FaceMap Swap => new FaceMap(global::System.Numerics.Vector3.One, global::System.Numerics.Vector3.Zero, byLuma: false, 1f);

		private FaceMap(global::System.Numerics.Vector3 k, global::System.Numerics.Vector3 b, bool byLuma, float replace)
		{
			Flat = false;
			_k = k;
			_b = b;
			_byLuma = byLuma;
			_replace = replace;
		}

		public global::System.Numerics.Vector3 Apply(global::System.Numerics.Vector3 lod, global::System.Numerics.Vector3 e)
		{
			return global::System.Numerics.Vector3.Lerp(Map(lod), e, _replace);
		}

		public global::System.Numerics.Vector3 Map(global::System.Numerics.Vector3 lod)
		{
			return _k * (_byLuma ? new global::System.Numerics.Vector3(Luma(lod)) : lod) + _b;
		}

		public static FaceMap Fit(List<(global::System.Numerics.Vector3 e, global::System.Numerics.Vector3 o)> s)
		{
			int count = s.Count;
			global::System.Numerics.Vector3 vector = default;
			global::System.Numerics.Vector3 vector2 = default;
			foreach (var (vector3, vector4) in s)
			{
				vector += vector3;
				vector2 += vector4;
			}
			vector /= (float)count;
			vector2 /= (float)count;
			global::System.Numerics.Vector3 ve = default;
			foreach (var item3 in s)
			{
				global::System.Numerics.Vector3 vector5 = item3.e - vector;
				ve += vector5 * vector5;
			}
			ve /= (float)count;
			bool flat = Math.Max(ve.X, Math.Max(ve.Y, ve.Z)) < 144f;
			if (Luma(vector2) < 40f)
			{
				return Build(s, global::System.Numerics.Vector3.One, vector - vector2, byLuma: false, ve, flat);
			}
			global::System.Numerics.Vector3 vector6 = default;
			global::System.Numerics.Vector3 vector7 = default;
			foreach (var item4 in s)
			{
				global::System.Numerics.Vector3 item = item4.e;
				global::System.Numerics.Vector3 vector8 = item4.o - vector2;
				global::System.Numerics.Vector3 vector9 = item - vector;
				vector6 += vector8 * vector8;
				vector7 += vector8 * vector9;
			}
			vector6 /= (float)count;
			vector7 /= (float)count;
			global::System.Numerics.Vector3 vector10 = global::System.Numerics.Vector3.Clamp(vector / global::System.Numerics.Vector3.Max(vector2, new global::System.Numerics.Vector3(4f)), global::System.Numerics.Vector3.Zero, new global::System.Numerics.Vector3(4f));
			global::System.Numerics.Vector3 vector11 = new global::System.Numerics.Vector3(Slope(vector6.X, vector7.X, vector10.X, count), Slope(vector6.Y, vector7.Y, vector10.Y, count), Slope(vector6.Z, vector7.Z, vector10.Z, count));
			FaceMap result = Build(s, vector11, vector - vector11 * vector2, byLuma: false, ve, flat);
			float num = Luma(vector2);
			float num2 = 0f;
			global::System.Numerics.Vector3 vector12 = default;
			foreach (var item5 in s)
			{
				global::System.Numerics.Vector3 item2 = item5.e;
				float num3 = Luma(item5.o) - num;
				num2 += num3 * num3;
				vector12 += num3 * (item2 - vector);
			}
			num2 /= (float)count;
			vector12 /= (float)count;
			global::System.Numerics.Vector3 vector13 = ((count < 6 || num2 < 16f) ? global::System.Numerics.Vector3.Clamp(vector / Math.Max(num, 4f), global::System.Numerics.Vector3.Zero, new global::System.Numerics.Vector3(4f)) : global::System.Numerics.Vector3.Clamp(vector12 / num2, global::System.Numerics.Vector3.Zero, new global::System.Numerics.Vector3(4f)));
			FaceMap result2 = Build(s, vector13, vector - vector13 * num, byLuma: true, ve, flat);
			if (!(result2._replace < result._replace))
			{
				return result;
			}
			return result2;
		}

		private static FaceMap Build(List<(global::System.Numerics.Vector3 e, global::System.Numerics.Vector3 o)> s, global::System.Numerics.Vector3 k, global::System.Numerics.Vector3 b, bool byLuma, global::System.Numerics.Vector3 ve, bool flat)
		{
			FaceMap faceMap = new FaceMap(k, b, byLuma, 0f);
			global::System.Numerics.Vector3 vector = default;
			foreach (var item3 in s)
			{
				global::System.Numerics.Vector3 item = item3.e;
				global::System.Numerics.Vector3 item2 = item3.o;
				global::System.Numerics.Vector3 vector2 = item - faceMap.Map(item2);
				vector += vector2 * vector2;
			}
			vector /= (float)s.Count;
			float num = Math.Max(MathF.Sqrt(vector.X) / Math.Max(MathF.Sqrt(ve.X), 8f), Math.Max(MathF.Sqrt(vector.Y) / Math.Max(MathF.Sqrt(ve.Y), 8f), MathF.Sqrt(vector.Z) / Math.Max(MathF.Sqrt(ve.Z), 8f)));
			return new FaceMap(k, b, byLuma, Math.Clamp((num - 0.15f) / 0.2f, 0f, 1f))
			{
				Flat = flat
			};
		}

		public static FaceMap Means(List<(global::System.Numerics.Vector3 e, global::System.Numerics.Vector3 o)> s)
		{
			global::System.Numerics.Vector3 vector = default;
			global::System.Numerics.Vector3 vector2 = default;
			foreach (var (vector3, vector4) in s)
			{
				vector += vector3;
				vector2 += vector4;
			}
			vector /= (float)s.Count;
			vector2 /= (float)s.Count;
			if (!(Luma(vector2) < 40f))
			{
				return new FaceMap(global::System.Numerics.Vector3.Clamp(vector / global::System.Numerics.Vector3.Max(vector2, new global::System.Numerics.Vector3(4f)), global::System.Numerics.Vector3.Zero, new global::System.Numerics.Vector3(4f)), global::System.Numerics.Vector3.Zero, byLuma: false, 0f);
			}
			return new FaceMap(global::System.Numerics.Vector3.One, vector - vector2, byLuma: false, 0f);
		}

		private static float Slope(float vo, float co, float ratio, int n)
		{
			if (n >= 6 && !(vo < 16f))
			{
				return Math.Clamp(co / vo, 0f, 4f);
			}
			return ratio;
		}
	}

	private struct TileTri
	{
		public LodTri Tri;

		public string Ydd;

		public uint Hash;

		public (string src, string tn) Key;

		public bool Overlap;
	}

	private struct PalTri
	{
		public LodTri Tri;

		public string Ydd;

		public string Txd;

		public string Pal;

		public uint Hash;

		public int Col;
	}

	private sealed class GeoSplit
	{
		public int Geo;

		public readonly Dictionary<(int, int, int), int> Slot = new Dictionary<(int, int, int), int>();

		public List<(float su, float ou, float sv, float ov)> Uv = new List<(float, float, float, float)>();

		public Dictionary<string, string> Renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	}

	private struct LookTri
	{
		public global::System.Numerics.Vector3 A;

		public global::System.Numerics.Vector3 B;

		public global::System.Numerics.Vector3 C;

		public global::System.Numerics.Vector3 N;

		public global::System.Numerics.Vector2 Ta;

		public global::System.Numerics.Vector2 Tb;

		public global::System.Numerics.Vector2 Tc;

		public global::System.Numerics.Vector3 Pa;

		public global::System.Numerics.Vector3 Pb;

		public global::System.Numerics.Vector3 Pc;

		public int Tex;

		public bool Decal;

		public float WorldPerUv;
	}

	private sealed class PropLook
	{
		public readonly List<LookTri> Tris = new List<LookTri>();

		public readonly List<Mips> Tex = new List<Mips>();

		private readonly Dictionary<(int, int, int), List<int>> _grid = new Dictionary<(int, int, int), List<int>>();

		private static int Cl(float v)
		{
			return (int)MathF.Floor(v / 0.25f);
		}

		public void Build()
		{
			for (int i = 0; i < Tris.Count; i++)
			{
				LookTri lookTri = Tris[i];
				global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Min(lookTri.A, global::System.Numerics.Vector3.Min(lookTri.B, lookTri.C));
				global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Max(lookTri.A, global::System.Numerics.Vector3.Max(lookTri.B, lookTri.C));
				for (int j = Cl(vector.X); j <= Cl(vector2.X); j++)
				{
					for (int k = Cl(vector.Y); k <= Cl(vector2.Y); k++)
					{
						for (int l = Cl(vector.Z); l <= Cl(vector2.Z); l++)
						{
							if (!_grid.TryGetValue((j, k, l), out List<int> value))
							{
								value = (_grid[(j, k, l)] = new List<int>());
							}
							value.Add(i);
						}
					}
				}
			}
		}

		public global::System.Numerics.Vector3? Look(global::System.Numerics.Vector3 p, global::System.Numerics.Vector3 n, float step)
		{
			global::System.Numerics.Vector3 vector = p + n * 0.6f;
			global::System.Numerics.Vector3 vector2 = -n;
			float num = 1.2f;
			global::System.Numerics.Vector3 value = vector + vector2 * num;
			global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Min(vector, value);
			global::System.Numerics.Vector3 vector4 = global::System.Numerics.Vector3.Max(vector, value);
			List<(float, int, global::System.Numerics.Vector3)> list = new List<(float, int, global::System.Numerics.Vector3)>();
			HashSet<int> hashSet = new HashSet<int>();
			for (int i = Cl(vector3.X); i <= Cl(vector4.X); i++)
			{
				for (int j = Cl(vector3.Y); j <= Cl(vector4.Y); j++)
				{
					for (int k = Cl(vector3.Z); k <= Cl(vector4.Z); k++)
					{
						if (!_grid.TryGetValue((i, j, k), out List<int> value2))
						{
							continue;
						}
						foreach (int item3 in value2)
						{
							if (hashSet.Add(item3))
							{
								LookTri lookTri = Tris[item3];
								if (!(global::System.Numerics.Vector3.Dot(lookTri.N, n) < 0.3f) && RayTri(vector, vector2, lookTri.A, lookTri.B, lookTri.C, out var t, out var bary) && t <= num)
								{
									list.Add((t, item3, bary));
								}
							}
						}
					}
				}
			}
			foreach (var item4 in list.OrderBy(((float t, int i, global::System.Numerics.Vector3 bary) h) => h.t))
			{
				int item = item4.Item2;
				global::System.Numerics.Vector3 item2 = item4.Item3;
				LookTri lookTri2 = Tris[item];
				global::System.Numerics.Vector2 uv = lookTri2.Ta * item2.X + lookTri2.Tb * item2.Y + lookTri2.Tc * item2.Z;
				Mips mips = Tex[lookTri2.Tex];
				float level = MathF.Log2(Math.Max(1f, step * MathF.Sqrt(mips.W * mips.H) / Math.Max(0.0001f, lookTri2.WorldPerUv)));
				global::System.Numerics.Vector4 vector5 = mips.Sample(uv, level);
				if (!lookTri2.Decal || !(vector5.W < 128f))
				{
					global::System.Numerics.Vector3 vector6 = lookTri2.Pa * item2.X + lookTri2.Pb * item2.Y + lookTri2.Pc * item2.Z;
					return new global::System.Numerics.Vector3(vector5.X * vector6.X, vector5.Y * vector6.Y, vector5.Z * vector6.Z);
				}
			}
			return null;
		}
	}

	private sealed class SwatchTex
	{
		public Texture Src;

		public byte[]? Px;

		public readonly Dictionary<(int, int), Swatch> Sw = new Dictionary<(int, int), Swatch>();

		public readonly HashSet<int> Foreign = new HashSet<int>();

		public byte[] Pixels()
		{
			return Px ?? (Px = ArenaBuilder.Pixels(Src));
		}

		public global::System.Numerics.Vector3 Color(int x, int y)
		{
			try
			{
				byte[] array = Pixels();
				int num = (y * Src.Width + x) * 4;
				return new global::System.Numerics.Vector3((int)array[num + 2], (int)array[num + 1], (int)array[num]);
			}
			catch
			{
				return new global::System.Numerics.Vector3(128f);
			}
		}
	}

	private sealed class Swatch
	{
		public int X;

		public int Y;

		public global::System.Numerics.Vector3 Mine;

		public global::System.Numerics.Vector3 Vanilla;

		public float Area;

		public float Changed;
	}

	private sealed class TiledPiece
	{
		public readonly SplitPanel Panel = new SplitPanel();

		public int SeenTex;

		public int CellsIn;

		public FaceMap? Map;

		public bool Changed => CellsIn >= 4;
	}

	private sealed class TiledJob
	{
		public required List<LodTri> Tris;

		public required List<List<int>> Groups;

		public required Mips Mips;

		public required int W;

		public required int H;

		public required string Tn;

		public required TiledPiece[] Res;

		public Exception? Error;
	}

	public const string Dir = "lod";

	public const string IndexFile = "lods.json";

	private const float Gap = 2.5f;

	private const float MinFacing = 0.3f;

	private const float DiffFrom = 6f;

	private const float DiffFull = 16f;

	private const float RemovedGap = 0.001f;

	private const float Cell = 2f;

	private const float FloatGap = 0.01f;

	private const float BehindMax = 0.5f;

	internal const float SwatchTexels = 0.05f;

	private static readonly Regex DoorName = new Regex("(?:^|_)door", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private const int SplitAtlasMax = 2048;

	private const int SplitKeepArea = 16384;

	private const float SplitFrom = 24f;

	private const float PanelConflict = 20f;

	private const int PanelRivalMin = 64;

	private const int LeanChunk = 16;

	private const float NightStep = 0.75f;

	private const float NightOff = 0.2f;

	private const float PropGap = 0.6f;

	private const float PropCell = 0.25f;

	private const int SwatchRadius = 3;

	private static readonly global::System.Numerics.Vector3[] PropSamples = new global::System.Numerics.Vector3[4]
	{
		new global::System.Numerics.Vector3(1f / 3f, 1f / 3f, 1f / 3f),
		new global::System.Numerics.Vector3(0.6f, 0.2f, 0.2f),
		new global::System.Numerics.Vector3(0.2f, 0.6f, 0.2f),
		new global::System.Numerics.Vector3(0.2f, 0.2f, 0.6f)
	};

	private const float TiledTexel = 0.15f;

	private const int TiledPieceMax = 512;

	private const float TiledKMax = 8f;

	public static LodIndex? ReadIndex(string coreDir)
	{
		string path = Path.Combine(coreDir, "lod", "lods.json");
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			LodIndex lodIndex = JsonSerializer.Deserialize<LodIndex>(File.ReadAllText(path));
			if (lodIndex != null)
			{
				lodIndex.Parents = new Dictionary<string, string>(lodIndex.Parents ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
				lodIndex.Users = new Dictionary<string, List<string>>(lodIndex.Users ?? new Dictionary<string, List<string>>(), StringComparer.OrdinalIgnoreCase);
				LodIndex lodIndex2 = lodIndex;
				if (lodIndex2.Inst == null)
				{
					List<PropInst> list = (lodIndex2.Inst = new List<PropInst>());
				}
				lodIndex2 = lodIndex;
				if (lodIndex2.Hd == null)
				{
					List<PropInst> list = (lodIndex2.Hd = new List<PropInst>());
				}
			}
			return lodIndex;
		}
		catch
		{
			return null;
		}
	}

	public static ArenaEntity GameHdEntity(PropInst i)
	{
		global::System.Numerics.Quaternion quaternion = new global::System.Numerics.Quaternion(i.Q[0], i.Q[1], i.Q[2], i.Q[3]);
		if (quaternion != global::System.Numerics.Quaternion.Identity)
		{
			quaternion = global::System.Numerics.Quaternion.Inverse(quaternion);
		}
		return new ArenaEntity
		{
			ArchetypeHash = JenkHash.GenHash(i.A.ToLowerInvariant()),
			Archetype = i.A,
			Room = "exterior",
			Mlo = "exterior",
			Position = new global::System.Numerics.Vector3(i.P[0], i.P[1], i.P[2]),
			Orientation = global::System.Numerics.Quaternion.Normalize(quaternion),
			Scale = global::System.Numerics.Vector3.One,
			Tint = (uint)i.Tint
		};
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static bool RayTri(global::System.Numerics.Vector3 o, global::System.Numerics.Vector3 d, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, out float t, out global::System.Numerics.Vector3 bary)
	{
		t = 0f;
		bary = default;
		global::System.Numerics.Vector3 vector = b - a;
		global::System.Numerics.Vector3 vector2 = c - a;
		global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Cross(d, vector2);
		float num = global::System.Numerics.Vector3.Dot(vector, vector3);
		if (MathF.Abs(num) < 1E-09f)
		{
			return false;
		}
		float num2 = 1f / num;
		global::System.Numerics.Vector3 vector4 = o - a;
		float num3 = global::System.Numerics.Vector3.Dot(vector4, vector3) * num2;
		if (num3 < -0.0001f || num3 > 1.0001f)
		{
			return false;
		}
		global::System.Numerics.Vector3 vector5 = global::System.Numerics.Vector3.Cross(vector4, vector);
		float num4 = global::System.Numerics.Vector3.Dot(d, vector5) * num2;
		if (num4 < -0.0001f || num3 + num4 > 1.0001f)
		{
			return false;
		}
		t = global::System.Numerics.Vector3.Dot(vector2, vector5) * num2;
		if (t < 0f)
		{
			return false;
		}
		bary = new global::System.Numerics.Vector3(1f - num3 - num4, num3, num4);
		return true;
	}

	private static global::System.Numerics.Vector3 Facing(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, global::System.Numerics.Vector3? vertexNormal)
	{
		global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Normalize(global::System.Numerics.Vector3.Cross(b - a, c - a));
		if (vertexNormal.HasValue)
		{
			global::System.Numerics.Vector3 valueOrDefault = vertexNormal.GetValueOrDefault();
			if (global::System.Numerics.Vector3.Dot(vector, valueOrDefault) < 0f)
			{
				return -vector;
			}
		}
		return vector;
	}

	public static int Bake(ArenaBase b, string coreDir, string outDir, ArenaBuilder.Report rep, Action<string>? log = null, IReadOnlyList<(ArenaBuilder.ModelMesh mesh, global::System.Numerics.Vector3 at, byte[] image)>? stickers = null, bool upscale = true, bool split = true, float maxWrap = 16f, IReadOnlySet<string>? byName = null, float maxOverlap = 0f, IReadOnlyList<LodRef>? extraLods = null, IReadOnlyList<ArenaEntity>? extraHd = null)
	{
		LodIndex ix = ReadIndex(coreDir);
		if (ix == null || ix.Lods.Count == 0)
		{
			return 0;
		}
		if (ix.Inst.Count > 0)
		{
			return BakeProps(b, ix, coreDir, outDir, rep, log);
		}
		string lodDir = Path.Combine(coreDir, "lod");
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<ArenaEntity> second = ix.Hd.Select(GameHdEntity).ToList();
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (PropInst item20 in ix.Hd)
		{
			if (!string.IsNullOrEmpty(item20.Txd))
			{
				dictionary.TryAdd(item20.A, item20.Txd);
			}
		}
		HdSet hd = CollectHd(b, outDir, rep, hashSet, (extraHd ?? Array.Empty<ArenaEntity>()).Concat(second).ToList(), dictionary);
		HashSet<string> innerOnly = new HashSet<string>((extraHd ?? Array.Empty<ArenaEntity>()).Select((ArenaEntity e) => Twinless(e.Archetype)), StringComparer.OrdinalIgnoreCase);
		innerOnly.ExceptWith(from e in b.Outside.Concat(b.Mlos.SelectMany((ArenaMlo m) => m.Entities).Where(IsDoor)).Concat(second)
			select Twinless(e.Archetype));
		AddStickers(hd, stickers, rep);
		hd.Build();
		BuildClock.Lap("дальние: ближние сцены");
		if (hd.Changed == 0)
		{
			return 0;
		}
		log?.Invoke($"lod: треугольников ближних сцен {hd.Tris.Count}, отличаются {hd.Changed}, моделей {hd.Models.Count}, текстур {hd.Textures.Count}, спрятано {hashSet.Count}");
		global::System.Numerics.Vector3 lo = hd.Min - new global::System.Numerics.Vector3(3.5f);
		global::System.Numerics.Vector3 hi = hd.Max + new global::System.Numerics.Vector3(3.5f);
		Dictionary<string, YddFile> ydds = new Dictionary<string, YddFile>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, YtdFile?> ytds = new Dictionary<string, YtdFile>(StringComparer.OrdinalIgnoreCase);
		List<LodRef> refs = (from r in ix.Lods
			group r by (Hash: r.Hash, Ydd: r.Ydd, (int)MathF.Round(r.P[0] * 10f), (int)MathF.Round(r.P[1] * 10f), (int)MathF.Round(r.P[2] * 10f)) into g
			select g.First()).ToList();
		refs.AddRange(StandIns(ix, (string f) => File.Exists(Path.Combine(outDir, f)) || File.Exists(Path.Combine(lodDir, f))));
		if (extraLods != null)
		{
			refs.AddRange(extraLods.Where((LodRef r) => !refs.Any((LodRef x) => x.Hash == r.Hash && string.Equals(x.Ydd, r.Ydd, StringComparison.OrdinalIgnoreCase))));
		}
		HashSet<string> withLod = new HashSet<string>(ix.Lods.Concat(extraLods ?? Array.Empty<LodRef>()).SelectMany((LodRef r) => r.Of).Select(Twinless), StringComparer.OrdinalIgnoreCase);
		(global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi)[] modelBox = new (global::System.Numerics.Vector3, global::System.Numerics.Vector3)[hd.Models.Count];
		for (int num = 0; num < modelBox.Length; num++)
		{
			modelBox[num] = (lo: new global::System.Numerics.Vector3(float.MaxValue), hi: new global::System.Numerics.Vector3(float.MinValue));
		}
		foreach (HdTri tri in hd.Tris)
		{
			if (tri.Model >= 0)
			{
				var (value, value2) = modelBox[tri.Model];
				modelBox[tri.Model] = (lo: global::System.Numerics.Vector3.Min(value, global::System.Numerics.Vector3.Min(tri.A, global::System.Numerics.Vector3.Min(tri.B, tri.C))), hi: global::System.Numerics.Vector3.Max(value2, global::System.Numerics.Vector3.Max(tri.A, global::System.Numerics.Vector3.Max(tri.B, tri.C))));
			}
		}
		bool[][] accept = new bool[refs.Count][];
		HashSet<string> hiddenAll = new HashSet<string>(hashSet.Select(Twinless), StringComparer.OrdinalIgnoreCase);
		Dictionary<(string, string), List<LodTri>> dictionary2 = new Dictionary<(string, string), List<LodTri>>();
		Dictionary<(string src, string tn), Texture> texOf = new Dictionary<(string, string), Texture>();
		Dictionary<(string src, string tn), HashSet<(string ydd, uint hash)>> users = new Dictionary<(string, string), HashSet<(string, uint)>>();
		Dictionary<(string src, string tn), int> levelOf = new Dictionary<(string, string), int>();
		List<PalTri> list = new List<PalTri>();
		List<TileTri> list2 = new List<TileTri>();
		Dictionary<(string ydd, uint hash, (string, string) key), int> unTiled = new Dictionary<(string, uint, (string, string)), int>();
		Dictionary<string, HashSet<uint>> dictionary3 = new Dictionary<string, HashSet<uint>>(StringComparer.OrdinalIgnoreCase);
		List<LodTri> list3 = new List<LodTri>();
		List<LodRef> list4 = new List<LodRef>();
		Dictionary<(string src, string tn), List<LodTri>> flat = new Dictionary<(string, string), List<LodTri>>();
		for (int num2 = 0; num2 < refs.Count; num2++)
		{
			LodRef lodRef = refs[num2];
			YddFile yddFile = Ydd(lodRef.Ydd);
			if (yddFile?.Dict == null || !yddFile.Dict.TryGetValue(lodRef.Hash, out var value3))
			{
				if (yddFile != null)
				{
					rep.Warnings.Add($"lod: в {lodRef.Ydd}.ydd нет 0x{lodRef.Hash:X8}");
				}
				continue;
			}
			accept[num2] = Accept(lodRef, value3);
			if (lodRef.Level == 1 && lodRef.Of.Count > 0 && lodRef.Of.All((string o) => hiddenAll.Contains(Twinless(o))) && OneToOne(lodRef, value3))
			{
				if (!dictionary3.TryGetValue(lodRef.Ydd, out var value4))
				{
					value4 = (dictionary3[lodRef.Ydd] = new HashSet<uint>());
				}
				value4.Add(lodRef.Hash);
				continue;
			}
			Matrix4x4 matrix4x = WorldMatrix(lodRef);
			bool flag = false;
			int num3 = -1;
			foreach (var item21 in SceneGeoms(value3))
			{
				DrawableGeometry item = item21.g;
				ShaderFX item2 = item21.sh;
				num3++;
				if (item2 == null)
				{
					continue;
				}
				ArenaSceneExporter.Params obj = ArenaSceneExporter.ShaderParams(item2);
				string text = obj.Tex("DiffuseSampler");
				if (string.IsNullOrEmpty(text) || (byName != null && byName.Contains(text)))
				{
					continue;
				}
				if (ArenaBuilder.IsEmissive(item2) && !ix.DaySigns.Contains(text, StringComparer.OrdinalIgnoreCase))
				{
					NightLodTris(list3, item, matrix4x, num2, num3, lo, hi, hd);
					continue;
				}
				string text2 = obj.Tex("TintPaletteSampler");
				if (!ReadGeometry(item, out global::System.Numerics.Vector3[] pos, out global::System.Numerics.Vector2[] uv, out int[] idx, out global::System.Numerics.Vector3[] nrm))
				{
					continue;
				}
				if (IsSwatchTexture(text))
				{
					flag = true;
					continue;
				}
				Texture texture = PalTex(value3, lodRef.Txd, text);
				float num4 = ((texture != null) ? ((float)(int)texture.Width * (float)(int)texture.Height) : 65536f);
				byte[] array = (string.IsNullOrEmpty(text2) ? null : VertexBlue(item));
				List<LodTri> value5 = null;
				(string, string) tuple2 = default;
				for (int num5 = 0; num5 + 2 < idx.Length; num5 += 3)
				{
					global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Transform(pos[idx[num5]], matrix4x);
					global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Transform(pos[idx[num5 + 1]], matrix4x);
					global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Transform(pos[idx[num5 + 2]], matrix4x);
					global::System.Numerics.Vector3 tlo = global::System.Numerics.Vector3.Min(vector, global::System.Numerics.Vector3.Min(vector2, vector3));
					global::System.Numerics.Vector3 thi = global::System.Numerics.Vector3.Max(vector, global::System.Numerics.Vector3.Max(vector2, vector3));
					if (tlo.X > hi.X || tlo.Y > hi.Y || tlo.Z > hi.Z || thi.X < lo.X || thi.Y < lo.Y || thi.Z < lo.Z || !Near(tlo, thi) || global::System.Numerics.Vector3.Cross(vector2 - vector, vector3 - vector).LengthSquared() < 1E-10f)
					{
						continue;
					}
					global::System.Numerics.Vector2 ta = uv[idx[num5]];
					global::System.Numerics.Vector2 tb = uv[idx[num5 + 1]];
					global::System.Numerics.Vector2 tc = uv[idx[num5 + 2]];
					if (MathF.Abs((tb.X - ta.X) * (tc.Y - ta.Y) - (tc.X - ta.X) * (tb.Y - ta.Y)) / 2f * num4 < 0.05f)
					{
						flag = true;
						if (!split || !ix.Strict || !string.IsNullOrEmpty(text2))
						{
							continue;
						}
						(string, string)? tuple3 = FlatKey(lodRef, value3, text);
						if (tuple3.HasValue)
						{
							(string, string) valueOrDefault = tuple3.GetValueOrDefault();
							global::System.Numerics.Vector3? vertexNormal = ((nrm == null) ? ((global::System.Numerics.Vector3?)null) : new global::System.Numerics.Vector3?(global::System.Numerics.Vector3.TransformNormal(nrm[idx[num5]] + nrm[idx[num5 + 1]] + nrm[idx[num5 + 2]], matrix4x)));
							if (!flat.TryGetValue(valueOrDefault, out List<LodTri> value6))
							{
								value6 = (flat[valueOrDefault] = new List<LodTri>());
							}
							value6.Add(new LodTri
							{
								A = vector,
								B = vector2,
								C = vector3,
								N = Facing(vector, vector2, vector3, vertexNormal),
								Ta = ta,
								Tb = tb,
								Tc = tc,
								Ref = num2,
								Geo = num3,
								Ia = idx[num5],
								Ib = idx[num5 + 1],
								Ic = idx[num5 + 2]
							});
						}
						continue;
					}
					global::System.Numerics.Vector3? vertexNormal2 = ((nrm == null) ? ((global::System.Numerics.Vector3?)null) : new global::System.Numerics.Vector3?(global::System.Numerics.Vector3.TransformNormal(nrm[idx[num5]] + nrm[idx[num5 + 1]] + nrm[idx[num5 + 2]], matrix4x)));
					LodTri lodTri = new LodTri
					{
						A = vector,
						B = vector2,
						C = vector3,
						N = Facing(vector, vector2, vector3, vertexNormal2),
						Ta = uv[idx[num5]],
						Tb = uv[idx[num5 + 1]],
						Tc = uv[idx[num5 + 2]],
						Ref = num2,
						Geo = num3,
						Ia = idx[num5],
						Ib = idx[num5 + 1],
						Ic = idx[num5 + 2]
					};
					if (!string.IsNullOrEmpty(text2))
					{
						if (array != null)
						{
							list.Add(new PalTri
							{
								Tri = lodTri,
								Ydd = lodRef.Ydd,
								Hash = lodRef.Hash,
								Txd = lodRef.Txd,
								Pal = text2,
								Col = array[idx[num5]]
							});
						}
						continue;
					}
					if (value5 == null)
					{
						(string, Texture)? tuple4 = FindTex(lodRef, value3, text);
						if (!tuple4.HasValue)
						{
							break;
						}
						tuple2 = (tuple4.Value.Item1, tuple4.Value.Item2.Name);
						texOf[tuple2] = tuple4.Value.Item2;
						if (!dictionary2.TryGetValue(tuple2, out value5))
						{
							value5 = (dictionary2[tuple2] = new List<LodTri>());
						}
						if (!users.TryGetValue(tuple2, out HashSet<(string, uint)> value7))
						{
							value7 = (users[tuple2] = new HashSet<(string, uint)>());
						}
						value7.Add((lodRef.Ydd, lodRef.Hash));
						levelOf[tuple2] = Math.Min(levelOf.TryGetValue(tuple2, out var value8) ? value8 : 9, lodRef.Level);
					}
					global::System.Numerics.Vector2 vector4 = global::System.Numerics.Vector2.Min(lodTri.Ta, global::System.Numerics.Vector2.Min(lodTri.Tb, lodTri.Tc));
					global::System.Numerics.Vector2 vector5 = global::System.Numerics.Vector2.Max(lodTri.Ta, global::System.Numerics.Vector2.Max(lodTri.Tb, lodTri.Tc));
					if (vector5.X - vector4.X > 1.5f || vector5.Y - vector4.Y > 1.5f)
					{
						list2.Add(new TileTri
						{
							Tri = lodTri,
							Ydd = lodRef.Ydd,
							Hash = lodRef.Hash,
							Key = tuple2
						});
					}
					else
					{
						unTiled[(lodRef.Ydd, lodRef.Hash, tuple2)] = unTiled.GetValueOrDefault((lodRef.Ydd, lodRef.Hash, tuple2)) + 1;
					}
					value5.Add(lodTri);
				}
			}
			if (flag)
			{
				list4.Add(lodRef);
			}
		}
		Dictionary<string, Dictionary<uint, HashSet<(int, int, int, int)>>> dictionary4 = new Dictionary<string, Dictionary<uint, HashSet<(int, int, int, int)>>>(StringComparer.OrdinalIgnoreCase);
		if (split)
		{
			List<LodTri> list7 = dictionary2.Values.SelectMany((List<LodTri> l) => l).ToList();
			HashSet<(int ri, int geo, int a, int b, int c)> gone = FloatingOverRemoved(list7, list.Select((PalTri p) => p.Tri).ToList(), hd, accept);
			if (gone.Count > 0)
			{
				log?.Invoke("lod: грани-заглушки (центр): " + string.Join(" ", (from t in list7
					where gone.Contains(Key(t))
					select (t.A + t.B + t.C) / 3f into c
					select FormattableString.Invariant($"({c.X:F1},{c.Y:F1},{c.Z:F1})")).Distinct().Take(24)));
				foreach (List<LodTri> value25 in dictionary2.Values)
				{
					value25.RemoveAll((LodTri t) => gone.Contains(Key(t)));
				}
				foreach (var item22 in dictionary2.Where((KeyValuePair<(string src, string tn), List<LodTri>> kv) => kv.Value.Count == 0).Select((KeyValuePair<(string src, string tn), List<LodTri>> kv) => kv.Key).ToList())
				{
					dictionary2.Remove(item22);
				}
				list2.RemoveAll((TileTri t) => gone.Contains(Key(t.Tri)));
				foreach (var item23 in gone)
				{
					int item3 = item23.ri;
					int item4 = item23.geo;
					int item5 = item23.a;
					int item6 = item23.b;
					int item7 = item23.c;
					LodRef lodRef2 = refs[item3];
					if (!dictionary4.TryGetValue(lodRef2.Ydd, out var value9))
					{
						value9 = (dictionary4[lodRef2.Ydd] = new Dictionary<uint, HashSet<(int, int, int, int)>>());
					}
					if (!value9.TryGetValue(lodRef2.Hash, out var value10))
					{
						value10 = (value9[lodRef2.Hash] = new HashSet<(int, int, int, int)>());
					}
					value10.Add((item4, item5, item6, item7));
				}
				foreach (var (value11, dictionary7) in dictionary4)
				{
					foreach (var (value12, hashSet6) in dictionary7)
					{
						log?.Invoke($"lod: {value11} 0x{value12:X8} - граней-заглушек спрятанного перед правленым убрано {hashSet6.Count}");
					}
				}
			}
		}
		AddNightDrops(dictionary4, refs, NightWindowsGone(list3, hd, accept), log);
		foreach (var key7 in flat.Keys)
		{
			if (!dictionary2.ContainsKey(key7))
			{
				dictionary2[key7] = new List<LodTri>();
			}
		}
		Dictionary<(string Ydd, uint Hash, (string src, string tn) Key), int> tiledN = (from t in list2
			group t by (Ydd: t.Ydd, Hash: t.Hash, Key: t.Key)).ToDictionary((IGrouping<(string Ydd, uint Hash, (string src, string tn) Key), TileTri> g) => g.Key, (IGrouping<(string Ydd, uint Hash, (string src, string tn) Key), TileTri> g) => g.Count());
		list2.RemoveAll((TileTri t) => unTiled.GetValueOrDefault((t.Ydd, t.Hash, t.Key)) * 2 > tiledN[(t.Ydd, t.Hash, t.Key)]);
		Dictionary<(string, string), (byte[], Texture)> dictionary8 = new Dictionary<(string, string), (byte[], Texture)>();
		foreach (var item24 in list2.Select((TileTri t) => t.Key).Distinct())
		{
			try
			{
				dictionary8[item24] = ((byte[])ArenaBuilder.Pixels(texOf[item24]).Clone(), CopyMeta(texOf[item24]));
			}
			catch
			{
			}
		}
		BuildClock.Lap("дальние: кандидаты");
		Dictionary<(string src, string tn), Texture> changed = new Dictionary<(string, string), Texture>();
		Dictionary<(string, string), Texture> dictionary9 = new Dictionary<(string, string), Texture>();
		Dictionary<string, Dictionary<uint, List<GeoSplit>>> splits = new Dictionary<string, Dictionary<uint, List<GeoSplit>>>(StringComparer.OrdinalIgnoreCase);
		List<(string ydd, uint hash, Texture tex)> splitTex = new List<(string, uint, Texture)>();
		bool[] solo = refs.Select((LodRef r) => Enumerable.Count(refs, (LodRef x) => x.Hash == r.Hash && string.Equals(x.Ydd, r.Ydd, StringComparison.OrdinalIgnoreCase)) == 1).ToArray();
		bool[] standIn = refs.Select((LodRef r) => r.StandIn).ToArray();
		List<KeyValuePair<(string src, string tn), List<LodTri>>> bakeList = dictionary2.ToList();
		(string, string) key;
		List<LodTri> value13;
		foreach (KeyValuePair<(string, string), List<LodTri>> item25 in bakeList)
		{
			item25.Deconstruct(out key, out value13);
			(string, string) key2 = key;
			List<string> value14;
			foreach (string item26 in IsEmbeddedSrc(key2.Item1) ? users[key2].Select(((string ydd, uint hash) u) => u.ydd) : users[key2].Select(((string ydd, uint hash) u) => u.ydd).Concat(ix.Users.TryGetValue(key2.Item1, out value14) ? value14 : new List<string>()).Distinct(StringComparer.OrdinalIgnoreCase))
			{
				Ydd(item26);
			}
		}
		BuildClock.Lap("дальние: модели для покрытия");
		(byte[]? px, int w, int h, int n, List<SplitPanel>? parts, string? warn, Exception? error, byte[]? own)[] baked = new (byte[], int, int, int, List<SplitPanel>, string, Exception, byte[])[bakeList.Count];
		double[] bakeSec = new double[bakeList.Count];
		bool[] overlapTiled = new bool[bakeList.Count];
		Parallel.For(0, bakeList.Count, new ParallelOptions
		{
			MaxDegreeOfParallelism = HeavyWork.Workers
		}, (int bi) =>
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			try
			{
				BakeOne(bi);
			}
			catch (Exception item10)
			{
				baked[bi].error = item10;
			}
			bakeSec[bi] = stopwatch.Elapsed.TotalSeconds;
		});
		IEnumerable<string> values = from i in (from i in Enumerable.Range(0, bakeList.Count)
				orderby bakeSec[i] descending
				select i).Take(3)
			select bakeList[i].Key.tn + " " + bakeSec[i].ToString("F1", CultureInfo.InvariantCulture);
		BuildClock.Lap($"дальние: запекание ({bakeList.Count}; {string.Join(", ", values)})");
		for (int num7 = 0; num7 < bakeList.Count; num7++)
		{
			(string, string) key3 = bakeList[num7].Key;
			Exception item8 = baked[num7].error;
			if (item8 != null)
			{
				ExceptionDispatchInfo.Capture(item8).Throw();
			}
			string item9 = baked[num7].warn;
			if (item9 != null)
			{
				rep.Warnings.Add(item9);
				continue;
			}
			var (array2, num8, num9, num10, list8, _, _, array3) = baked[num7];
			baked[num7] = default;
			if (list8 != null && list8.Count > 0)
			{
				try
				{
					MakeSplits(list8, key3, num8, num9);
				}
				catch (Exception ex)
				{
					rep.Warnings.Add("lod: " + key3.Item2 + " - свои панели: " + ex.Message);
				}
			}
			Texture texture2 = ((array3 != null && !array3.AsSpan().SequenceEqual(array2)) ? CopyMeta(texOf[key3]) : null);
			if (num10 > 0)
			{
				Texture texture3 = texOf[key3];
				ArenaBuilder.Encode(texture3, array2, num8, num9);
				changed[key3] = texture3;
				Action<string>? action = log;
				if (action != null)
				{
					DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(20, 5);
					defaultInterpolatedStringHandler.AppendLiteral("lod: ");
					string value15;
					if (!IsEmbeddedSrc(key3.Item1))
					{
						(value15, _) = key3;
					}
					else
					{
						value15 = "встроенная " + key3.Item1;
					}
					defaultInterpolatedStringHandler.AppendFormatted(value15);
					defaultInterpolatedStringHandler.AppendLiteral("/");
					defaultInterpolatedStringHandler.AppendFormatted(key3.Item2);
					defaultInterpolatedStringHandler.AppendLiteral(" ");
					defaultInterpolatedStringHandler.AppendFormatted(num8);
					defaultInterpolatedStringHandler.AppendLiteral("x");
					defaultInterpolatedStringHandler.AppendFormatted(num9);
					defaultInterpolatedStringHandler.AppendLiteral(" - ");
					defaultInterpolatedStringHandler.AppendFormatted(num10);
					defaultInterpolatedStringHandler.AppendLiteral(" текселей");
					action(defaultInterpolatedStringHandler.ToStringAndClear());
				}
			}
			if (texture2 != null)
			{
				ArenaBuilder.Encode(texture2, array3, num8, num9);
				dictionary9[key3] = texture2;
				log?.Invoke($"lod: {key3.Item1}/{key3.Item2} {num8}x{num9} - своя копия дальних моделей места");
			}
		}
		BuildClock.Lap($"дальние: кодирование ({dictionary2.Count})");
		HashSet<int>[] array4 = new HashSet<int>[bakeList.Count];
		TiledJob[] array5 = new TiledJob[bakeList.Count];
		Exception[] array6 = new Exception[bakeList.Count];
		for (int num11 = 0; num11 < bakeList.Count; num11++)
		{
			if (!overlapTiled[num11])
			{
				continue;
			}
			bakeList[num11].Deconstruct(out key, out value13);
			(string, string) key4 = key;
			List<LodTri> list9 = value13;
			HashSet<int> own = (array4[num11] = TiledSplitRefs(list9, solo, hd, accept));
			if (own.Count == 0)
			{
				continue;
			}
			try
			{
				Texture texture4 = texOf[key4];
				array5[num11] = TiledPrepare(list9.Where((LodTri t) => own.Contains(t.Ref)).ToList(), ArenaBuilder.Pixels(texture4), texture4.Width, texture4.Height, key4.Item2);
			}
			catch (Exception ex2)
			{
				array6[num11] = ex2;
			}
		}
		TiledBake(array5.OfType<TiledJob>().ToList(), hd, accept);
		for (int num12 = 0; num12 < bakeList.Count; num12++)
		{
			if (!overlapTiled[num12])
			{
				continue;
			}
			bakeList[num12].Deconstruct(out key, out value13);
			(string src, string tn) key5 = key;
			List<LodTri> list10 = value13;
			HashSet<int> own2 = array4[num12];
			if (own2.Count > 0)
			{
				try
				{
					Exception ex3 = array6[num12];
					if (ex3 != null)
					{
						ExceptionDispatchInfo.Capture(ex3).Throw();
					}
					Texture texture5 = texOf[key5];
					List<SplitPanel> list11 = TiledFinish(array5[num12], hd, accept, log);
					if (list11.Count > 0)
					{
						MakeSplits(list11, key5, texture5.Width, texture5.Height);
					}
					list2.RemoveAll((TileTri t) =>
					{
						(string, string) key6 = t.Key;
						(string, string) tuple10 = key5;
						return key6.Item1 == tuple10.Item1 && key6.Item2 == tuple10.Item2 && own2.Contains(t.Tri.Ref);
					});
				}
				catch (Exception ex4)
				{
					rep.Warnings.Add("lod: " + key5.tn + " - свои куски плитки: " + ex4.Message);
					own2.Clear();
				}
			}
			HashSet<(int, int, int, int, int)> hashSet7 = (from t in list2.Where((TileTri t) =>
				{
					(string, string) key6 = t.Key;
					(string, string) tuple10 = key5;
					return key6.Item1 == tuple10.Item1 && key6.Item2 == tuple10.Item2;
				})
				select (Ref: t.Tri.Ref, Geo: t.Tri.Geo, Ia: t.Tri.Ia, Ib: t.Tri.Ib, Ic: t.Tri.Ic)).ToHashSet();
			foreach (LodTri item27 in list10)
			{
				if (!own2.Contains(item27.Ref) && hashSet7.Add((item27.Ref, item27.Geo, item27.Ia, item27.Ib, item27.Ic)))
				{
					list2.Add(new TileTri
					{
						Tri = item27,
						Ydd = refs[item27.Ref].Ydd,
						Hash = refs[item27.Ref].Hash,
						Key = key5,
						Overlap = true
					});
				}
			}
			if (!dictionary8.ContainsKey(key5))
			{
				try
				{
					dictionary8[key5] = ((byte[])ArenaBuilder.Pixels(texOf[key5]).Clone(), CopyMeta(texOf[key5]));
				}
				catch
				{
				}
			}
		}
		List<(string, uint, Texture)> list12 = BakeTiled(list2, hd, accept, texOf, dictionary8, rep, log);
		BuildClock.Lap("дальние: плитки");
		foreach (string item28 in (from k in changed.Keys
			where !IsEmbeddedSrc(k.src)
			select k.src).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			YtdFile ytdFile = Ytd(item28);
			File.WriteAllBytes(Path.Combine(outDir, item28 + ".ytd"), ytdFile.Save());
			if (!rep.Files.Contains(item28 + ".ytd", StringComparer.OrdinalIgnoreCase))
			{
				rep.Files.Add(item28 + ".ytd");
			}
		}
		Dictionary<string, Dictionary<uint, List<Texture>>> embed = new Dictionary<string, Dictionary<uint, List<Texture>>>(StringComparer.OrdinalIgnoreCase);
		foreach (var item29 in changed.Keys.Union(dictionary9.Keys))
		{
			foreach (var (yddName, hash) in users[item29])
			{
				Embed(yddName, hash, dictionary9.TryGetValue(item29, out var value16) ? value16 : changed[item29]);
			}
		}
		foreach (var (yddName2, hash2, tex) in list12)
		{
			Embed(yddName2, hash2, tex);
		}
		foreach (var (yddName3, hash3, tex2) in splitTex)
		{
			Embed(yddName3, hash3, tex2);
		}
		BuildClock.Lap("дальние: словари");
		int num13 = BakePalettes(list, hd, accept, (string ydd, uint key6) =>
		{
			Dictionary<uint, Drawable> dictionary10 = Ydd(ydd)?.Dict;
			Drawable value21;
			return (dictionary10 == null || !dictionary10.TryGetValue(key6, out value21)) ? null : value21;
		}, PalTex, Embed, rep, log);
		BuildClock.Lap("дальние: палитры");
		int num14 = 0;
		foreach (string item30 in embed.Keys.Union(dictionary3.Keys, StringComparer.OrdinalIgnoreCase).Union(dictionary4.Keys, StringComparer.OrdinalIgnoreCase).ToList())
		{
			try
			{
				HashSet<uint> hashSet8 = (dictionary3.TryGetValue(item30, out var value17) ? value17 : null);
				byte[] bytes = EmbedInYdd(Ydd(item30), embed.TryGetValue(item30, out Dictionary<uint, List<Texture>> value18) ? value18 : new Dictionary<uint, List<Texture>>(), ownFiles: true, hashSet8, splits.TryGetValue(item30, out Dictionary<uint, List<GeoSplit>> value19) ? value19 : null, dictionary4.TryGetValue(item30, out var value20) ? value20 : null);
				File.WriteAllBytes(Path.Combine(outDir, item30 + ".ydd"), bytes);
				if (!rep.Files.Contains(item30 + ".ydd", StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(item30 + ".ydd");
				}
				num14 += hashSet8?.Count ?? 0;
				if (hashSet8 != null)
				{
					log?.Invoke($"lod: {item30} - пустых дальних {hashSet8.Count} (модель спрятана)");
				}
			}
			catch (Exception ex5)
			{
				rep.Warnings.Add("lod: " + item30 + ".ydd - " + ex5.Message);
			}
		}
		int num15 = Enumerable.Count(dictionary9.Keys, ((string src, string tn) k) => !changed.ContainsKey(k));
		rep.LodTextures += changed.Count + num15 + num13 + list12.Count + splitTex.Count;
		BuildClock.Lap($"дальние: ydd ({embed.Count})");
		int num16 = ((list4.Count > 0) ? BakeWorldProps(b, ix, list4, coreDir, outDir, rep, log) : 0);
		BuildClock.Lap("дальние: пропы");
		return changed.Count + num15 + num13 + list12.Count + splitTex.Count + num14 + num16 + dictionary4.Values.Sum((Dictionary<uint, HashSet<(int geo, int a, int b, int c)>> d) => d.Count);
		bool[] Accept(LodRef r, Drawable d)
		{
			HashSet<string> of = new HashSet<string>(r.Of.Select(Twinless), StringComparer.OrdinalIgnoreCase);
			var (rlo, rhi) = WorldBox(d, WorldMatrix(r));
			return hd.Models.Select((string m, int i) => (!innerOnly.Contains(Twinless(m))) ? (!withLod.Contains(Twinless(m)) || of.Contains(Twinless(m)) || MostlyInside(modelBox[i], rlo, rhi)) : of.Contains(Twinless(m))).ToArray();
		}
		void BakeOne(int bi)
		{
			var (key6, list14) = bakeList[bi];
			Texture texture6 = texOf[key6];
			byte[] array7;
			try
			{
				array7 = ArenaBuilder.Pixels(texture6);
			}
			catch (Exception ex6)
			{
				baked[bi].warn = "lod: " + key6.Item2 + " не читается - " + ex6.Message;
				return;
			}
			int num17 = texture6.Width;
			int num18 = texture6.Height;
			bool flag2 = upscale && levelOf[key6] == 1 && Math.Max(num17, num18) <= (IsEmbeddedSrc(key6.Item1) ? 512 : 1024) && users[key6].Count <= 2;
			if (flag2)
			{
				array7 = ArenaBuilder.Upscale(array7, num17, num18, 2);
				num17 *= 2;
				num18 *= 2;
			}
			int[] array8 = new int[num17 * num18];
			float[] coverW = new float[num17 * num18];
			if (IsEmbeddedSrc(key6.Item1))
			{
				foreach (var item31 in users[key6])
				{
					string item10 = item31.ydd;
					uint item11 = item31.hash;
					Dictionary<uint, Drawable> dictionary10 = Loaded(item10)?.Dict;
					if (dictionary10 != null && dictionary10.TryGetValue(item11, out var value21))
					{
						CoverDrawable(array8, coverW, num17, num18, value21, key6.Item2, skipEmbedded: false);
					}
				}
			}
			else
			{
				List<string> value22;
				foreach (string item32 in users[key6].Select(((string ydd, uint hash) u) => u.ydd).Concat(ix.Users.TryGetValue(key6.Item1, out value22) ? value22 : new List<string>()).Distinct(StringComparer.OrdinalIgnoreCase))
				{
					IEnumerable<Drawable> enumerable = Loaded(item32)?.Dict?.Values;
					foreach (Drawable item33 in enumerable ?? Enumerable.Empty<Drawable>())
					{
						CoverDrawable(array8, coverW, num17, num18, item33, key6.Item2, skipEmbedded: true);
					}
				}
			}
			if (maxOverlap > 0f)
			{
				long num19 = 0L;
				int num20 = 0;
				for (int num21 = 0; num21 < array8.Length; num21++)
				{
					if (array8[num21] > 0)
					{
						num19 += array8[num21];
						num20++;
					}
				}
				if (num20 > 0 && (float)num19 > maxOverlap * (float)num20)
				{
					log?.Invoke($"lod: {key6.Item2} {num17}x{num18} - плиточный материал (граней на тексель {(double)num19 / (double)num20:F1}), не печётся - перекраска целиком");
					baked[bi] = (px: null, w: num17, h: num18, n: 0, parts: null, warn: null, error: null, own: null);
					overlapTiled[bi] = true;
					return;
				}
			}
			int[] array9 = null;
			float[] array10 = null;
			byte[] array11 = null;
			if (!IsEmbeddedSrc(key6.Item1))
			{
				array9 = new int[num17 * num18];
				array10 = new float[num17 * num18];
				foreach (var item34 in users[key6])
				{
					string item12 = item34.ydd;
					uint item13 = item34.hash;
					Dictionary<uint, Drawable> dictionary11 = Loaded(item12)?.Dict;
					if (dictionary11 != null && dictionary11.TryGetValue(item13, out var value23))
					{
						CoverDrawable(array9, array10, num17, num18, value23, key6.Item2, skipEmbedded: false);
					}
				}
				array11 = (byte[])array7.Clone();
			}
			List<SplitPanel> list15 = new List<SplitPanel>();
			byte[] array12 = (flat.TryGetValue(key6, out List<LodTri> value24) ? ((byte[])array7.Clone()) : null);
			double num22 = 0.0;
			foreach (LodTri item35 in list14)
			{
				global::System.Numerics.Vector2 vector6 = global::System.Numerics.Vector2.Min(item35.Ta, global::System.Numerics.Vector2.Min(item35.Tb, item35.Tc)) * new global::System.Numerics.Vector2(num17, num18);
				global::System.Numerics.Vector2 vector7 = global::System.Numerics.Vector2.Max(item35.Ta, global::System.Numerics.Vector2.Max(item35.Tb, item35.Tc)) * new global::System.Numerics.Vector2(num17, num18);
				double num23 = (double)(vector7.X - vector6.X + 3f) * (double)(vector7.Y - vector6.Y + 3f);
				if (num23 <= (double)maxWrap * (double)num17 * (double)num18)
				{
					num22 += num23;
				}
			}
			if (num22 > 4000000.0)
			{
				log?.Invoke($"lod: {key6.Item2} {num17}x{num18} - граней {list14.Count}, ячеек до {num22 / 1000000.0:F1} млн");
			}
			int item14 = BakeTexture(array7, num17, num18, array8, coverW, list14, hd, accept, flag2, split ? list15 : null, solo, standIn, ix.Strict, maxWrap, array9, array10, array11);
			if (array12 != null)
			{
				FlatPanels(value24, array12, num17, num18, hd, accept, solo, list15);
			}
			baked[bi] = (px: array7, w: num17, h: num18, n: item14, parts: list15, warn: null, error: null, own: array11);
		}
		void Embed(string key6, uint key7, Texture item10)
		{
			if (!embed.TryGetValue(key6, out Dictionary<uint, List<Texture>> value21))
			{
				value21 = (embed[key6] = new Dictionary<uint, List<Texture>>());
			}
			if (!value21.TryGetValue(key7, out var value22))
			{
				value22 = (value21[key7] = new List<Texture>());
			}
			if (!value22.Contains(item10))
			{
				value22.Add(item10);
			}
		}
		(string src, Texture tex)? FindTex(LodRef r, Drawable d, string tn)
		{
			Texture texture6 = In(d.ShaderGroup?.TextureDictionary, tn);
			if (texture6 != null)
			{
				return (EmbeddedSrc(r.Ydd, r.Hash), texture6);
			}
			Texture texture7 = In(Ytd(r.Txd)?.TextureDict, tn);
			if (texture7 != null)
			{
				return (r.Txd, texture7);
			}
			return null;
		}
		(string src, string tn)? FlatKey(LodRef r, Drawable d, string tn)
		{
			(string, Texture)? tuple10 = FindTex(r, d, tn);
			if (!tuple10.HasValue)
			{
				return null;
			}
			(string, string) tuple11 = (tuple10.Value.Item1, tuple10.Value.Item2.Name);
			texOf[tuple11] = tuple10.Value.Item2;
			if (!users.TryGetValue(tuple11, out HashSet<(string, uint)> value21))
			{
				value21 = (users[tuple11] = new HashSet<(string, uint)>());
			}
			value21.Add((r.Ydd, r.Hash));
			levelOf[tuple11] = Math.Min(levelOf.TryGetValue(tuple11, out var value22) ? value22 : 9, r.Level);
			return tuple11;
		}
		static Texture? In(TextureDictionary? td, string tn)
		{
			return td?.Textures?.data_items?.FirstOrDefault((Texture x) => string.Equals(x?.Name, tn, StringComparison.OrdinalIgnoreCase));
		}
		static (int, int, int, int, int) Key(LodTri t)
		{
			return (t.Ref, t.Geo, t.Ia, t.Ib, t.Ic);
		}
		YddFile? Loaded(string name)
		{
			if (!ydds.TryGetValue(name, out YddFile value21))
			{
				return null;
			}
			return value21;
		}
		void MakeSplits(List<SplitPanel> parts, (string src, string tn) key6, int w, int h)
		{
			foreach (IGrouping<int, SplitPanel> item36 in from p in parts
				where p.Img.Length != 0
				group p by p.Tris[0].Ref)
			{
				LodRef r = refs[item36.Key];
				Drawable drawable = Ydd(r.Ydd).Dict[r.Hash];
				List<(DrawableGeometry, ShaderFX, Matrix4x4?)> list13 = SceneGeoms(drawable);
				List<SplitPanel> list14 = item36.ToList();
				List<(string, byte[], int, int, Texture, int, int)> list15 = new List<(string, byte[], int, int, Texture, int, int)>();
				foreach (int item37 in (from t in list14.SelectMany((SplitPanel p) => p.Tris)
					select t.Geo).Distinct())
				{
					foreach (var (text5, obj5) in ArenaSceneExporter.ShaderParams(list13[item37].Item2).Map)
					{
						TextureBase tb2 = obj5 as TextureBase;
						bool flag2 = tb2 == null || string.IsNullOrEmpty(tb2.Name);
						if (!flag2)
						{
							bool flag3 = ((text5 == "TintPaletteSampler" || text5 == "DetailSampler") ? true : false);
							flag2 = flag3;
						}
						if (!flag2 && !string.Equals(tb2.Name, key6.tn, StringComparison.OrdinalIgnoreCase) && !list15.Any(((string name, byte[] px, int w, int h, Texture meta, int fx, int fy) x) => string.Equals(x.name, tb2.Name, StringComparison.OrdinalIgnoreCase)))
						{
							(string, Texture)? tuple10 = FindTex(r, drawable, tb2.Name);
							if (tuple10.HasValue)
							{
								(string, Texture) valueOrDefault2 = tuple10.GetValueOrDefault();
								int width = valueOrDefault2.Item2.Width;
								int height = valueOrDefault2.Item2.Height;
								if (width <= w && height <= h && w % width == 0 && h % height == 0 && width * 8 >= w && height * 8 >= h)
								{
									try
									{
										list15.Add((tb2.Name, ArenaBuilder.Pixels(valueOrDefault2.Item2), width, height, valueOrDefault2.Item2, w / width, h / height));
									}
									catch
									{
									}
								}
							}
						}
					}
				}
				int ax = 4 * list15.Select(((string name, byte[] px, int w, int h, Texture meta, int fx, int fy) x) => x.fx).DefaultIfEmpty(1).Max();
				int ay = 4 * list15.Select(((string name, byte[] px, int w, int h, Texture meta, int fx, int fy) x) => x.fy).DefaultIfEmpty(1).Max();
				List<SplitPanel> slots = new List<SplitPanel>();
				int[] array7 = new int[list14.Count];
				for (int num17 = 0; num17 < list14.Count; num17++)
				{
					SplitPanel pk = list14[num17];
					int num18 = slots.FindIndex((SplitPanel x) => x.X0 == pk.X0 && x.Y0 == pk.Y0 && x.CW == pk.CW && x.CH == pk.CH && x.KX.Equals(pk.KX) && x.KY.Equals(pk.KY) && SameImg(x.Img, pk.Img));
					if (num18 >= 0)
					{
						array7[num17] = num18;
					}
					else
					{
						array7[num17] = slots.Count;
						slots.Add(pk);
					}
				}
				List<(int, int)> list16 = Sizes(slots.Select((SplitPanel x) => (KX: x.KX, KY: x.KY)));
				float num19 = 0f;
				float[] lu;
				float[] lv;
				bool[] keep;
				if (!Pack(list16, 2048, out var place, out var pw, out var ph))
				{
					lu = new float[slots.Count];
					lv = new float[slots.Count];
					for (int num20 = 0; num20 < slots.Count; num20++)
					{
						foreach (LodTri tri2 in slots[num20].Tris)
						{
							var (val, val2) = TexelAxes(tri2, w, h);
							lu[num20] = Math.Max(lu[num20], val);
							lv[num20] = Math.Max(lv[num20], val2);
						}
					}
					keep = slots.Select((SplitPanel s) => (long)s.SW * (long)s.SH <= 16384).ToArray();
					num19 = Limit();
					if (num19 == 0f)
					{
						Array.Clear(keep);
						num19 = Limit();
					}
					if (num19 > 0f && Pack(At(num19), 2048, out place, out pw, out ph))
					{
						for (int num21 = 0; num21 < slots.Count; num21++)
						{
							SplitPanel splitPanel = slots[num21];
							var (num22, num23) = K(num21, num19);
							if (!(num22 >= splitPanel.KX) || !(num23 >= splitPanel.KY))
							{
								int sW = splitPanel.SW;
								int sH = splitPanel.SH;
								float rx = splitPanel.KX / num22;
								float ry = splitPanel.KY / num23;
								splitPanel.KX = num22;
								splitPanel.KY = num23;
								splitPanel.Img = Shrink(splitPanel.Img, sW, sH, splitPanel.SW, splitPanel.SH, rx, ry);
							}
						}
						list16 = Sizes(slots.Select((SplitPanel x) => (KX: x.KX, KY: x.KY)));
					}
					else
					{
						num19 = 0f;
						if (!Pack(list16, 8192, out place, out pw, out ph))
						{
							throw new InvalidDataException("куски панелей не легли в атлас");
						}
					}
				}
				List<List<(global::System.Numerics.Vector2 a, global::System.Numerics.Vector2 b, global::System.Numerics.Vector2 c)>> slotTris = (from _ in Enumerable.Range(0, slots.Count)
					select new List<(global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector2)>()).ToList();
				for (int num24 = 0; num24 < list14.Count; num24++)
				{
					foreach (LodTri tri3 in list14[num24].Tris)
					{
						slotTris[array7[num24]].Add((tri3.Ta, tri3.Tb, tri3.Tc));
					}
				}
				uint id = JenkHash.GenHash($"{r.Ydd}|{r.Hash}|{key6.tn}".ToLowerInvariant()) & 0xFFFFFF;
				Dictionary<string, string> renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				byte[] array8 = new byte[pw * ph * 4];
				for (int num25 = 0; num25 < slots.Count; num25++)
				{
					SplitPanel sp = slots[num25];
					(int x, int y) tuple13 = place[num25];
					int item10 = tuple13.x;
					int item11 = tuple13.y;
					for (int num26 = 0; num26 < sp.SH; num26++)
					{
						Buffer.BlockCopy(sp.Img, num26 * sp.SW * 4, array8, ((item11 + num26) * pw + item10) * 4, sp.SW * 4);
					}
					int kk = num25;
					ExtendEdges(array8, pw, item10, item11, list16[num25].Item1, list16[num25].Item2, (int X, int Y) => X < sp.SW && Y < sp.SH && Inside(kk, SrcUv(sp, (float)X + 0.5f, (float)Y + 0.5f)));
				}
				Put(key6.tn, texOf[key6], array8, pw, ph);
				foreach (var item38 in list15)
				{
					string item12 = item38.Item1;
					byte[] item13 = item38.Item2;
					int item14 = item38.Item3;
					int item15 = item38.Item4;
					Texture item16 = item38.Item5;
					int fx = item38.Item6;
					int fy = item38.Item7;
					int num27 = pw / fx;
					int num28 = ph / fy;
					byte[] array9 = new byte[num27 * num28 * 4];
					for (int num29 = 0; num29 < slots.Count; num29++)
					{
						SplitPanel sp2 = slots[num29];
						int num30 = place[num29].x / fx;
						int num31 = place[num29].y / fy;
						int num32 = list16[num29].Item1 / fx;
						int num33 = list16[num29].Item2 / fy;
						for (int num34 = 0; num34 < num33; num34++)
						{
							for (int num35 = 0; num35 < num32; num35++)
							{
								global::System.Numerics.Vector2 uv2 = SrcUv(sp2, Math.Min(((float)num35 + 0.5f) * (float)fx, (float)sp2.SW - 0.5f), Math.Min(((float)num34 + 0.5f) * (float)fy, (float)sp2.SH - 0.5f));
								(byte, byte, byte, byte) tuple14 = Bilinear(item13, item14, item15, uv2);
								int num36 = ((num31 + num34) * num27 + num30 + num35) * 4;
								array9[num36] = tuple14.Item1;
								array9[num36 + 1] = tuple14.Item2;
								array9[num36 + 2] = tuple14.Item3;
								array9[num36 + 3] = tuple14.Item4;
							}
						}
						int kk2 = num29;
						ExtendEdges(array9, num27, num30, num31, num32, num33, (int X, int Y) => ((float)X + 0.5f) * (float)fx < (float)sp2.SW && ((float)Y + 0.5f) * (float)fy < (float)sp2.SH && Inside(kk2, SrcUv(sp2, ((float)X + 0.5f) * (float)fx, ((float)Y + 0.5f) * (float)fy)));
					}
					Put(item12, item16, array9, num27, num28);
				}
				List<(float, float, float, float)> uv3 = (from k in Enumerable.Range(0, slots.Count)
					select ((float)w * slots[k].KX / (float)pw, ((float)place[k].x - (float)slots[k].X0 * slots[k].KX) / (float)pw, (float)h * slots[k].KY / (float)ph, ((float)place[k].y - (float)slots[k].Y0 * slots[k].KY) / (float)ph)).ToList();
				if (!splits.TryGetValue(r.Ydd, out Dictionary<uint, List<GeoSplit>> value21))
				{
					value21 = (splits[r.Ydd] = new Dictionary<uint, List<GeoSplit>>());
				}
				if (!value21.TryGetValue(r.Hash, out var value22))
				{
					value22 = (value21[r.Hash] = new List<GeoSplit>());
				}
				foreach (IGrouping<int, (LodTri, int)> item39 in from x in list14.SelectMany((SplitPanel p, int k) => p.Tris.Select((LodTri t) => (t: t, k: k)))
					group x by x.t.Geo)
				{
					GeoSplit geoSplit = new GeoSplit
					{
						Geo = item39.Key,
						Uv = uv3,
						Renames = renames
					};
					foreach (var (lodTri2, num37) in item39)
					{
						geoSplit.Slot[(lodTri2.Ia, lodTri2.Ib, lodTri2.Ic)] = array7[num37];
					}
					value22.Add(geoSplit);
				}
				log?.Invoke($"lod: {r.Ydd} 0x{r.Hash:X8} {key6.tn} - своих панелей {list14.Count} (кусков {slots.Count}), атлас {pw}x{ph}" + ((num19 > 0f) ? (", куски не мельче " + (num19 * 100f).ToString("F1", CultureInfo.InvariantCulture) + " см на тексель") : ""));
				List<(int, int)> At(float d)
				{
					return Sizes(from k in Enumerable.Range(0, slots.Count)
						select K(k, d));
				}
				bool Inside(int k, global::System.Numerics.Vector2 q)
				{
					foreach (var item40 in slotTris[k])
					{
						global::System.Numerics.Vector2 item17 = item40.a;
						global::System.Numerics.Vector2 item18 = item40.b;
						global::System.Numerics.Vector2 item19 = item40.c;
						global::System.Numerics.Vector3 vector6 = Bary2(q, item17, item18, item19);
						if (vector6.X >= -0.0001f && vector6.Y >= -0.0001f && vector6.Z >= -0.0001f)
						{
							return true;
						}
					}
					return false;
				}
				(float kx, float ky) K(int k, float d)
				{
					if (!keep[k])
					{
						return (kx: (lu[k] > 0f) ? Math.Min(slots[k].KX, lu[k] / d) : slots[k].KX, ky: (lv[k] > 0f) ? Math.Min(slots[k].KY, lv[k] / d) : slots[k].KY);
					}
					return (kx: slots[k].KX, ky: slots[k].KY);
				}
				float Limit()
				{
					float num38 = 0.0001f;
					float num39 = 0.01f;
					(int, int)[] at;
					int aw;
					int ah;
					while (!Pack(At(num39), 2048, out at, out aw, out ah))
					{
						if (num39 > 10000f)
						{
							return 0f;
						}
						num38 = num39;
						num39 *= 2f;
					}
					for (int i = 0; i < 20; i++)
					{
						if (!(num39 > num38 * 1.01f))
						{
							break;
						}
						float num40 = MathF.Sqrt(num38 * num39);
						if (Pack(At(num40), 2048, out at, out ah, out aw))
						{
							num39 = num40;
						}
						else
						{
							num38 = num40;
						}
					}
					return num39;
				}
				bool Pack(List<(int, int)> sz, int max, out (int x, int y)[] at, out int aw, out int ah)
				{
					at = Array.Empty<(int, int)>();
					aw = (ah = 0);
					for (int num38 = Math.Max(ax, ay); num38 <= max; num38 <<= 1)
					{
						if (num38 >= sz.Max(((int, int) x) => x.Item1))
						{
							((int x, int y)[] at, int height) tuple16 = Skyline(sz, num38);
							(int, int)[] item17 = tuple16.at;
							int item18 = tuple16.height;
							int num39;
							for (num39 = Math.Max(ax, ay); num39 < item18; num39 <<= 1)
							{
							}
							if (num39 <= num38 * 4 && num39 <= max)
							{
								if (aw == 0 || (long)num38 * (long)num39 < (long)aw * (long)ah || ((long)num38 * (long)num39 == (long)aw * (long)ah && Math.Abs(num38 - num39) < Math.Abs(aw - ah)))
								{
									at = item17;
									aw = num38;
									ah = num39;
								}
								if (num38 > num39)
								{
									break;
								}
							}
						}
					}
					return aw > 0;
				}
				void Put(string name, Texture meta, byte[] outPx, int PW, int PH)
				{
					string text6 = $"{name.ToLowerInvariant()}_mg{id:x6}";
					Texture texture6 = CopyMeta(meta);
					texture6.Name = text6;
					texture6.NameHash = JenkHash.GenHash(text6);
					texture6.Width = (ushort)PW;
					texture6.Height = (ushort)PH;
					ArenaBuilder.Encode(texture6, outPx, PW, PH, forceDxt: true, meta.Format == TextureFormat.D3DFMT_DXT1);
					renames[name] = text6;
					splitTex.Add((r.Ydd, r.Hash, texture6));
				}
				List<(int, int)> Sizes(IEnumerable<(float kx, float ky)> ks)
				{
					return slots.Zip(ks, (SplitPanel x, (float kx, float ky) k) => ((Side(x.CW, k.kx) + ax - 1) / ax * ax, (Side(x.CH, k.ky) + ay - 1) / ay * ay)).ToList();
				}
			}
			global::System.Numerics.Vector2 SrcUv(SplitPanel splitPanel2, float x, float y)
			{
				return new global::System.Numerics.Vector2(((float)splitPanel2.X0 + x / splitPanel2.KX) / (float)w, ((float)splitPanel2.Y0 + y / splitPanel2.KY) / (float)h);
			}
		}
		bool Near(global::System.Numerics.Vector3 lo2, global::System.Numerics.Vector3 hi2)
		{
			return hd.AnyChanged(lo2, hi2);
		}
		bool OneToOne(LodRef r, Drawable d)
		{
			HashSet<string> hashSet9 = new HashSet<string>(r.Of.Select(Twinless), StringComparer.OrdinalIgnoreCase);
			global::System.Numerics.Vector3 vector6 = new global::System.Numerics.Vector3(float.MaxValue);
			global::System.Numerics.Vector3 vector7 = new global::System.Numerics.Vector3(float.MinValue);
			for (int i = 0; i < hd.Models.Count; i++)
			{
				if (hashSet9.Contains(Twinless(hd.Models[i])) && modelBox[i].lo.X <= modelBox[i].hi.X)
				{
					vector6 = global::System.Numerics.Vector3.Min(vector6, modelBox[i].lo);
					vector7 = global::System.Numerics.Vector3.Max(vector7, modelBox[i].hi);
				}
			}
			if (vector6.X > vector7.X)
			{
				return false;
			}
			var (vector8, vector9) = WorldBox(d, WorldMatrix(r));
			if (MostlyInside((lo: vector8, hi: vector9), vector6, vector7))
			{
				return MostlyInside((lo: vector6, hi: vector7), vector8, vector9);
			}
			return false;
		}
		Texture? PalTex(Drawable d, string txd, string tn)
		{
			Texture texture6 = In(d.ShaderGroup?.TextureDictionary, tn);
			if (texture6 != null)
			{
				return texture6;
			}
			int num17 = 0;
			while (!string.IsNullOrEmpty(txd) && num17 < 8)
			{
				Texture texture7 = In(Ytd(txd)?.TextureDict, tn);
				if (texture7 != null)
				{
					return texture7;
				}
				if (!ix.Parents.TryGetValue(txd, out string value21))
				{
					break;
				}
				txd = value21;
				num17++;
			}
			return null;
		}
		byte[]? ReadLod(string file)
		{
			if (!File.Exists(Path.Combine(outDir, file)))
			{
				if (!File.Exists(Path.Combine(lodDir, file)))
				{
					return null;
				}
				return File.ReadAllBytes(Path.Combine(lodDir, file));
			}
			return File.ReadAllBytes(Path.Combine(outDir, file));
		}
		static bool SameImg(byte[] a, byte[] array7)
		{
			if (a.Length != array7.Length)
			{
				return false;
			}
			long num17 = 0L;
			int num18 = 0;
			for (int i = 0; i + 3 < a.Length; i += 4)
			{
				int num19 = Math.Max(Math.Abs(a[i] - array7[i]), Math.Max(Math.Abs(a[i + 1] - array7[i + 1]), Math.Abs(a[i + 2] - array7[i + 2])));
				num17 += num19;
				if (num19 > 16)
				{
					num18++;
				}
			}
			int num20 = a.Length / 4;
			if (num17 < 3L * (long)num20)
			{
				return num18 * 200 <= num20;
			}
			return false;
		}
		YddFile? Ydd(string name)
		{
			if (ydds.TryGetValue(name, out YddFile value21))
			{
				return value21;
			}
			byte[] array7 = ReadLod(name + ".ydd");
			if (array7 == null)
			{
				rep.Warnings.Add("lod: нет " + name + ".ydd");
				return null;
			}
			value21 = new YddFile();
			value21.Load(array7);
			return ydds[name] = value21;
		}
		YtdFile? Ytd(string name)
		{
			if (ytds.TryGetValue(name, out YtdFile value21))
			{
				return value21;
			}
			byte[] array7 = ReadLod(name + ".ytd");
			if (array7 != null)
			{
				value21 = new YtdFile();
				value21.Load(array7);
			}
			return ytds[name] = value21;
		}
	}

	private static string Twinless(string model)
	{
		if (!model.StartsWith("hei_", StringComparison.OrdinalIgnoreCase))
		{
			return model;
		}
		return model.Substring(4, model.Length - 4);
	}

	internal static List<LodRef> StandIns(LodIndex ix, Func<string, bool> has)
	{
		return (from s in MappingLocations.All.SelectMany((MappingLocation l) => l.LodStandIns)
			where !ix.Lods.Any((LodRef r) => r.Hash == s.Hash && string.Equals(r.Ydd, s.Ydd, StringComparison.OrdinalIgnoreCase)) && has(s.Ydd + ".ydd")
			select new LodRef
			{
				Hash = s.Hash,
				Level = s.Level,
				Ydd = s.Ydd,
				Txd = s.Txd,
				P = (float[])s.P.Clone(),
				Q = (float[])s.Q.Clone(),
				S = (float[])s.S.Clone(),
				Of = new List<string>(s.Of),
				StandIn = true
			}).ToList();
	}

	private static HashSet<(int ri, int geo, int a, int b, int c)> FloatingOverRemoved(List<LodTri> tris, List<LodTri> more, HdSet hd, bool[][] accept)
	{
		global::System.Numerics.Vector3[] bary = new global::System.Numerics.Vector3[4]
		{
			new global::System.Numerics.Vector3(1f / 3f, 1f / 3f, 1f / 3f),
			new global::System.Numerics.Vector3(0.6f, 0.2f, 0.2f),
			new global::System.Numerics.Vector3(0.2f, 0.6f, 0.2f),
			new global::System.Numerics.Vector3(0.2f, 0.2f, 0.6f)
		};
		bool[] floating = new bool[tris.Count];
		ParallelOptions parallelOptions = new ParallelOptions
		{
			MaxDegreeOfParallelism = HeavyWork.Workers
		};
		Parallel.For(0, tris.Count, parallelOptions, (int i) =>
		{
			LodTri lodTri = tris[i];
			HdSet.View view = new HdSet.View(hd, lodTri.N, accept[lodTri.Ref]);
			global::System.Numerics.Vector3[] array = bary;
			for (int j = 0; j < array.Length; j++)
			{
				global::System.Numerics.Vector3 vector = array[j];
				hd.Query(lodTri.A * vector.X + lodTri.B * vector.Y + lodTri.C * vector.Z, lodTri.N, view);
				if (view.Hits.Count == 0 || !hd.RemovedDetail(view.Hits))
				{
					return;
				}
				float num2 = 5f;
				foreach (var (num3, index, _) in view.Hits)
				{
					if ((hd.Tris[index].Set & 2) != 0)
					{
						num2 = num3;
						break;
					}
				}
				if (num2 - 2.5f <= 0.01f)
				{
					return;
				}
			}
			floating[i] = true;
		});
		HashSet<(int, int, int, int, int)> hashSet = new HashSet<(int, int, int, int, int)>();
		if (!floating.Any((bool x) => x))
		{
			return hashSet;
		}
		Dictionary<int, List<LodTri>> dictionary = (from lodTri in tris.Where((LodTri _, int i) => !floating[i]).Concat(more)
			group lodTri by lodTri.Ref).ToDictionary((IGrouping<int, LodTri> g) => g.Key, (IGrouping<int, LodTri> g) => g.ToList());
		for (int num = 0; num < tris.Count; num++)
		{
			if (floating[num])
			{
				LodTri t = tris[num];
				if (dictionary.TryGetValue(t.Ref, out var own) && bary.All((global::System.Numerics.Vector3 b) =>
				{
					global::System.Numerics.Vector3 p = t.A * b.X + t.B * b.Y + t.C * b.Z;
					return own.Any((LodTri w) => global::System.Numerics.Vector3.Dot(w.N, t.N) >= 0.5f && RayTri(p, -t.N, w.A, w.B, w.C, out var t2, out var _) && t2 > 0.002f && t2 <= 0.5f);
				}))
				{
					hashSet.Add((t.Ref, t.Geo, t.Ia, t.Ib, t.Ic));
				}
			}
		}
		return hashSet;
	}

	private static (global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi) WorldBox(DrawableBase d, Matrix4x4 m)
	{
		global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(d.BoundingBoxMin.X, d.BoundingBoxMin.Y, d.BoundingBoxMin.Z);
		global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(d.BoundingBoxMax.X, d.BoundingBoxMax.Y, d.BoundingBoxMax.Z);
		global::System.Numerics.Vector3 vector3 = new global::System.Numerics.Vector3(float.MaxValue);
		global::System.Numerics.Vector3 vector4 = new global::System.Numerics.Vector3(float.MinValue);
		for (int i = 0; i < 8; i++)
		{
			global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(((i & 1) != 0) ? vector2.X : vector.X, ((i & 2) != 0) ? vector2.Y : vector.Y, ((i & 4) != 0) ? vector2.Z : vector.Z), m);
			vector3 = global::System.Numerics.Vector3.Min(vector3, value);
			vector4 = global::System.Numerics.Vector3.Max(vector4, value);
		}
		return (lo: vector3, hi: vector4);
	}

	internal static bool MostlyInside((global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi) a, global::System.Numerics.Vector3 blo, global::System.Numerics.Vector3 bhi)
	{
		if (a.lo.X > a.hi.X)
		{
			return false;
		}
		global::System.Numerics.Vector3 item = a.lo;
		global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Max(a.hi, a.lo + new global::System.Numerics.Vector3(0.5f));
		blo -= global::System.Numerics.Vector3.One;
		bhi += global::System.Numerics.Vector3.One;
		global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Max(item, blo);
		global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Min(vector, bhi);
		if (vector2.X >= vector3.X || vector2.Y >= vector3.Y || vector2.Z >= vector3.Z)
		{
			return false;
		}
		global::System.Numerics.Vector3 vector4 = vector3 - vector2;
		global::System.Numerics.Vector3 vector5 = vector - item;
		return vector4.X * vector4.Y * vector4.Z >= 0.5f * vector5.X * vector5.Y * vector5.Z;
	}

	private static string EmbeddedSrc(string ydd, uint hash)
	{
		return $"#{ydd}#{hash:X8}";
	}

	private static bool IsEmbeddedSrc(string src)
	{
		return src.StartsWith('#');
	}

	internal static bool IsSwatchTexture(string tn)
	{
		return tn.StartsWith("prop_lod", StringComparison.OrdinalIgnoreCase);
	}

	private static int BakeWorldProps(ArenaBase b, LodIndex ix, List<LodRef> refs, string coreDir, string outDir, ArenaBuilder.Report rep, Action<string>? log)
	{
		HashSet<string> hashSet = new HashSet<string>(refs.SelectMany((LodRef lodRef) => lodRef.Of).Select(Twinless), StringComparer.OrdinalIgnoreCase);
		LodIndex lodIndex = new LodIndex
		{
			Parents = ix.Parents,
			Users = ix.Users
		};
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		HashSet<(string, int, int, int)> hashSet3 = new HashSet<(string, int, int, int)>();
		foreach (ArenaEntity item in b.Outside)
		{
			if (hashSet.Contains(Twinless(item.Archetype)) && b.Archetypes.TryGetValue(item.ArchetypeHash, out Archetype value) && !(value._BaseArchetypeDef.bsRadius > 8f) && hashSet3.Add((Twinless(item.Archetype).ToLowerInvariant(), (int)MathF.Round(item.Position.X * 10f), (int)MathF.Round(item.Position.Y * 10f), (int)MathF.Round(item.Position.Z * 10f))))
			{
				global::System.Numerics.Quaternion quaternion = item.Orientation;
				if (quaternion != global::System.Numerics.Quaternion.Identity)
				{
					quaternion = global::System.Numerics.Quaternion.Inverse(quaternion);
				}
				lodIndex.Inst.Add(new PropInst
				{
					A = item.Archetype,
					P = new float[3]
					{
						item.Position.X,
						item.Position.Y,
						item.Position.Z
					},
					Q = new float[4] { quaternion.X, quaternion.Y, quaternion.Z, quaternion.W },
					Tint = (int)item.Tint
				});
				hashSet2.Add(item.Archetype);
			}
		}
		if (lodIndex.Inst.Count == 0)
		{
			return 0;
		}
		foreach (LodRef r in refs)
		{
			lodIndex.Lods.Add(new LodRef
			{
				Hash = r.Hash,
				Level = r.Level,
				Ydd = r.Ydd,
				Txd = r.Txd,
				P = r.P,
				Q = r.Q,
				S = r.S,
				Of = r.Of.Concat(hashSet2.Where((string n) => r.Of.Any((string o) => string.Equals(Twinless(o), Twinless(n), StringComparison.OrdinalIgnoreCase)))).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
			});
		}
		return BakeProps(b, lodIndex, coreDir, outDir, rep, log, world: true);
	}

	public static byte[] BakeArchive(byte[] open, string coreDir, ArenaBuilder.Report rep, Action<string>? log = null)
	{
		LodIndex lodIndex = ReadIndex(coreDir);
		if (lodIndex != null)
		{
			List<LodRef> lods = lodIndex.Lods;
			if (lods != null && lods.Count > 0)
			{
				if (HasBakedLods(open))
				{
					return open;
				}
				string text = Path.Combine(Path.GetTempPath(), "mg_mapping_lods_" + Guid.NewGuid().ToString("N"));
				Directory.CreateDirectory(text);
				try
				{
					foreach (var (path, bytes) in ArenaReduxPack.CollectOverlay(new (string, byte[])[1] { ("place.rpf", open) }))
					{
						File.WriteAllBytes(Path.Combine(text, path), bytes);
					}
					return (Bake(ArenaBase.OpenFolder(coreDir), coreDir, text, rep, log) > 0) ? BigMapAnalyzer.RepackFolderToOpenRpf(text) : open;
				}
				finally
				{
					try
					{
						Directory.Delete(text, recursive: true);
					}
					catch
					{
					}
				}
			}
		}
		return open;
	}

	public static bool HasBakedLods(byte[] open)
	{
		bool found = false;
		ArenaReduxPack.CollectOverlay(new (string, byte[])[1] { ("place.rpf", open) }, (string n) =>
		{
			if (n.EndsWith("_children.ydd", StringComparison.OrdinalIgnoreCase))
			{
				found = true;
			}
			return false;
		});
		return found;
	}

	private static HdSet CollectHd(ArenaBase b, string outDir, ArenaBuilder.Report rep, HashSet<string> hidden, IReadOnlyList<ArenaEntity>? extra = null, IReadOnlyDictionary<string, string>? gameTxd = null)
	{
		HdSet set = new HdSet();
		List<ArenaEntity> source = b.Outside.Concat(b.Mlos.SelectMany((ArenaMlo arenaMlo) => arenaMlo.Entities).Where(IsDoor)).Concat(extra ?? Array.Empty<ArenaEntity>()).ToList();
		List<string> list = (from e in source
			select e.Archetype into text5
			where b.Has(text5 + ".ydr") || b.Has(text5 + ".yft")
			select text5).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (b.VanillaDir != null)
		{
			Dictionary<uint, string> vnames = new Dictionary<uint, string>();
			foreach (string item5 in Directory.EnumerateFiles(b.VanillaDir))
			{
				if (item5.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || item5.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
				{
					vnames.TryAdd(JenkHash.GenHash(Path.GetFileNameWithoutExtension(item5).ToLowerInvariant()), Path.GetFileNameWithoutExtension(item5));
				}
			}
			foreach (IGrouping<uint, ArenaEntity> item6 in from e in b.Outside
				where !b.Archetypes.ContainsKey(e.ArchetypeHash) && vnames.ContainsKey(e.ArchetypeHash)
				group e by e.ArchetypeHash)
			{
				string text = vnames[item6.Key];
				if (b.ExteriorVanillaIsOwn(text) && !list.Contains(text, StringComparer.OrdinalIgnoreCase) && !b.HasModel(text))
				{
					(string, byte[])? tuple = b.ReadVanilla(text);
					if (tuple.HasValue)
					{
						(string, byte[]) valueOrDefault = tuple.GetValueOrDefault();
						AddVanillaHd(b, set, outDir, text, valueOrDefault.Item1, valueOrDefault.Item2, item6.ToList(), ArenaBuilder.VanillaCopyName(text, b.Place));
					}
				}
			}
			foreach (ArenaBase.GameOwnModel item7 in b.GameOwn)
			{
				if (!list.Contains(item7.Model, StringComparer.OrdinalIgnoreCase))
				{
					(string, byte[])? tuple = b.ReadVanilla(item7.Model);
					if (tuple.HasValue)
					{
						(string, byte[]) valueOrDefault2 = tuple.GetValueOrDefault();
						AddVanillaHd(b, set, outDir, item7.Model, valueOrDefault2.Item1, valueOrDefault2.Item2, item7.Entities.ToList(), item7.Model.ToLowerInvariant());
					}
				}
			}
		}
		Dictionary<string, YtdFile?> outYtd = new Dictionary<string, YtdFile>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, YtdFile?> baseYtd = new Dictionary<string, YtdFile>(StringComparer.OrdinalIgnoreCase);
		Dictionary<(Texture, bool), int> mipsOf = new Dictionary<(Texture, bool), int>();
		Dictionary<Texture, (byte[] px, int w, int h)?> palOf = new Dictionary<Texture, (byte[], int, int)?>();
		foreach (string item8 in list)
		{
			string m = item8;
			List<ArenaEntity> list2 = source.Where((ArenaEntity e) => string.Equals(e.Archetype, m, StringComparison.OrdinalIgnoreCase)).ToList();
			if (list2.Count == 0)
			{
				continue;
			}
			bool flag = !b.Has(m + ".ydr");
			string text2 = m + (flag ? ".yft" : ".ydr");
			string hdDict = m + (flag ? "+hifr.ytd" : "+hidr.ytd");
			byte[] array = b.Read(text2);
			if (array == null)
			{
				continue;
			}
			byte[] outBytes = ReadOut(text2);
			DrawableBase db;
			DrawableBase de;
			try
			{
				db = LoadDrawable(array, flag);
				de = ((outBytes != null) ? LoadDrawable(outBytes, flag) : db);
			}
			catch
			{
				continue;
			}
			if (db == null)
			{
				continue;
			}
			if (outBytes != null && (de == null || SurfaceArea(de) < 0.0001f))
			{
				hidden.Add(m);
				de = null;
			}
			List<string> chain = new List<string>();
			string value2;
			if (b.Archetypes.TryGetValue(JenkHash.GenHash(m.ToLowerInvariant()), out Archetype value))
			{
				chain = b.TxdChain(b.NameOf(value._BaseArchetypeDef.textureDictionary.Hash));
			}
			else if (gameTxd != null && gameTxd.TryGetValue(m, out value2))
			{
				chain = b.TxdChain(value2);
			}
			Dictionary<string, bool> changedTex = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
			int count = set.Models.Count;
			set.Models.Add(m);
			List<(DrawableGeometry, ShaderFX, Matrix4x4?)> list3 = SceneGeoms(db);
			List<(DrawableGeometry, ShaderFX, Matrix4x4?)> list4 = ((de != null) ? SceneGeoms(de) : new List<(DrawableGeometry, ShaderFX, Matrix4x4?)>());
			bool flag2 = de != null && list3.Count == list4.Count;
			bool[] array2 = new bool[list3.Count];
			if (flag2)
			{
				for (int num = 0; num < list3.Count; num++)
				{
					(DrawableGeometry, ShaderFX, Matrix4x4?) tuple2 = list3[num];
					DrawableGeometry item = tuple2.Item1;
					ShaderFX item2 = tuple2.Item2;
					(DrawableGeometry, ShaderFX, Matrix4x4?) tuple3 = list4[num];
					DrawableGeometry item3 = tuple3.Item1;
					ShaderFX item4 = tuple3.Item2;
					ArenaSceneExporter.Params obj2 = ArenaSceneExporter.ShaderParams(item2);
					ArenaSceneExporter.Params obj3 = ArenaSceneExporter.ShaderParams(item4);
					string a = obj2.Tex("DiffuseSampler");
					string text3 = obj3.Tex("DiffuseSampler");
					string a2 = obj2.Tex("TintPaletteSampler");
					string text4 = obj3.Tex("TintPaletteSampler");
					array2[num] = string.Equals(a, text3, StringComparison.OrdinalIgnoreCase) && string.Equals(a2, text4, StringComparison.OrdinalIgnoreCase) && item2?.RenderBucket == item4?.RenderBucket && !TexChanged(text3) && !TexChanged(text4) && SameMesh(item, item3);
				}
			}
			HashSet<(int, int, int)> hashSet = new HashSet<(int, int, int)>();
			foreach (ArenaEntity item9 in list2)
			{
				if (!hashSet.Add(((int)MathF.Round(item9.Position.X * 10f), (int)MathF.Round(item9.Position.Y * 10f), (int)MathF.Round(item9.Position.Z * 10f))))
				{
					continue;
				}
				Matrix4x4 mx = Matrix4x4.CreateScale(item9.Scale) * Matrix4x4.CreateFromQuaternion(item9.Orientation) * Matrix4x4.CreateTranslation(item9.Position);
				int tint = (int)item9.Tint;
				for (int num2 = 0; num2 < list3.Count; num2++)
				{
					AddGeometry(set, list3[num2], mx, tint, (byte)((!flag2 || !array2[num2]) ? 1 : 3), count, (string tn, bool p) => TexIndex(Original(tn), p), (string pn) => PalPx(Original(pn)));
				}
				for (int num3 = 0; num3 < list4.Count; num3++)
				{
					if (!flag2 || !array2[num3])
					{
						AddGeometry(set, list4[num3], mx, tint, 2, count, (string tn, bool p) => TexIndex(EditedOrOriginal(tn), p), (string pn) => PalPx(EditedOrOriginal(pn)));
					}
				}
			}
			Texture? Edited(string tn)
			{
				if (outBytes != null && de != null)
				{
					Texture texture = In(de.ShaderGroup?.TextureDictionary, tn);
					if (texture != null)
					{
						return texture;
					}
				}
				Texture texture2 = In(LoadYtd(outYtd, hdDict, ReadOut)?.TextureDict, tn);
				if (texture2 != null)
				{
					return texture2;
				}
				foreach (string item10 in chain)
				{
					string[] array3 = new string[2]
					{
						item10 + "+hi.ytd",
						item10 + ".ytd"
					};
					foreach (string file in array3)
					{
						Texture texture3 = In(LoadYtd(outYtd, file, ReadOut)?.TextureDict, tn);
						if (texture3 != null)
						{
							return texture3;
						}
					}
				}
				if (chain.Count > 0)
				{
					for (int j = 1; j <= 16; j++)
					{
						string file2 = "miami_" + chain[0] + ((j == 1) ? "" : ("_" + j)) + ".ytd";
						YtdFile ytdFile = LoadYtd(outYtd, file2, ReadOut);
						if (ytdFile == null)
						{
							break;
						}
						Texture texture4 = In(ytdFile.TextureDict, tn);
						if (texture4 != null)
						{
							return texture4;
						}
					}
				}
				return null;
			}
			Texture? EditedOrOriginal(string tn)
			{
				return Edited(tn) ?? Original(tn);
			}
			Texture? Original(string tn)
			{
				Texture texture = In(db.ShaderGroup?.TextureDictionary, tn);
				if (texture != null)
				{
					return texture;
				}
				Texture texture2 = In(LoadYtd(baseYtd, hdDict, b.Read)?.TextureDict, tn);
				if (texture2 != null)
				{
					return texture2;
				}
				foreach (string item11 in chain)
				{
					string[] array3 = new string[2]
					{
						item11 + "+hi.ytd",
						item11 + ".ytd"
					};
					foreach (string file in array3)
					{
						Texture texture3 = In(LoadYtd(baseYtd, file, b.Read)?.TextureDict, tn);
						if (texture3 != null)
						{
							return texture3;
						}
					}
				}
				return In(LoadYtd(baseYtd, "core_shared.ytd", b.Read)?.TextureDict, tn);
			}
			bool TexChanged(string? tn)
			{
				if (string.IsNullOrEmpty(tn))
				{
					return false;
				}
				if (changedTex.TryGetValue(tn, out var value3))
				{
					return value3;
				}
				value3 = false;
				try
				{
					Texture texture = Edited(tn);
					if (texture != null)
					{
						Texture texture2 = Original(tn);
						value3 = texture2 == null || texture2.Width != texture.Width || texture2.Height != texture.Height || !(texture2.Data?.FullData ?? Array.Empty<byte>()).AsSpan().SequenceEqual(texture.Data?.FullData ?? Array.Empty<byte>());
					}
				}
				catch (Exception ex)
				{
					rep.Warnings.Add($"lod: {m}/{tn} - {ex.Message}");
				}
				return changedTex[tn] = value3;
			}
		}
		return set;
		static Texture? In(TextureDictionary? td, string tn)
		{
			return td?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase));
		}
		static YtdFile? LoadYtd(Dictionary<string, YtdFile?> cache, string file, Func<string, byte[]?> read)
		{
			if (cache.TryGetValue(file, out YtdFile value3))
			{
				return value3;
			}
			byte[] array3 = read(file);
			if (array3 != null)
			{
				try
				{
					value3 = new YtdFile();
					value3.Load(array3);
				}
				catch
				{
					value3 = null;
				}
			}
			return cache[file] = value3;
		}
		(byte[] px, int w, int h)? PalPx(Texture? t)
		{
			if (t == null)
			{
				return null;
			}
			if (palOf.TryGetValue(t, out (byte[], int, int)? value3))
			{
				return value3;
			}
			try
			{
				value3 = (ArenaBuilder.Pixels(t), t.Width, t.Height);
			}
			catch
			{
				value3 = null;
			}
			return palOf[t] = value3;
		}
		byte[]? ReadOut(string f)
		{
			if (!File.Exists(Path.Combine(outDir, f)))
			{
				return null;
			}
			return File.ReadAllBytes(Path.Combine(outDir, f));
		}
		int TexIndex(Texture? t, bool premul)
		{
			if (t == null)
			{
				return -1;
			}
			if (mipsOf.TryGetValue((t, premul), out var value3))
			{
				return value3;
			}
			Texture tex = t;
			set.Textures.Add(new Lazy<Mips>(() =>
			{
				try
				{
					byte[] array3 = ArenaBuilder.Pixels(tex);
					return new Mips(premul ? Mips.Premultiply(array3) : array3, tex.Width, tex.Height);
				}
				catch
				{
					return (Mips?)null;
				}
			}));
			return mipsOf[(t, premul)] = set.Textures.Count - 1;
		}
	}

	private static void AddVanillaHd(ArenaBase b, HdSet set, string outDir, string arch, string kind, byte[] baseBytes, List<ArenaEntity> ents, string copyName)
	{
		if (ents.Count == 0)
		{
			return;
		}
		bool frag = kind == "yft";
		string path = Path.Combine(outDir, copyName + "." + kind);
		DrawableBase db;
		DrawableBase de;
		try
		{
			db = LoadDrawable(baseBytes, frag);
			de = (File.Exists(path) ? LoadDrawable(File.ReadAllBytes(path), frag) : null);
		}
		catch
		{
			return;
		}
		if (db == null)
		{
			return;
		}
		Dictionary<(string, bool), int> idx = new Dictionary<(string, bool), int>();
		int count = set.Models.Count;
		set.Models.Add(arch);
		List<(DrawableGeometry, ShaderFX, Matrix4x4?)> list = SceneGeoms(db);
		List<(DrawableGeometry, ShaderFX, Matrix4x4?)> list2 = ((de != null) ? SceneGeoms(de) : null);
		bool flag = list2 != null && list.Count == list2.Count;
		bool[] array = new bool[list.Count];
		for (int i = 0; i < list.Count; i++)
		{
			if (list2 == null)
			{
				array[i] = true;
				continue;
			}
			if (!flag)
			{
				continue;
			}
			(DrawableGeometry, ShaderFX, Matrix4x4?) tuple = list[i];
			DrawableGeometry item = tuple.Item1;
			ShaderFX item2 = tuple.Item2;
			(DrawableGeometry, ShaderFX, Matrix4x4?) tuple2 = list2[i];
			DrawableGeometry item3 = tuple2.Item1;
			ShaderFX item4 = tuple2.Item2;
			string a = ArenaSceneExporter.ShaderParams(item2).Tex("DiffuseSampler");
			string text = ArenaSceneExporter.ShaderParams(item4).Tex("DiffuseSampler");
			int num;
			if (!string.IsNullOrEmpty(text))
			{
				Texture texture = In(de, text);
				if (texture != null)
				{
					Texture texture2 = In(db, text);
					num = ((texture2 == null || !(texture2.Data?.FullData ?? Array.Empty<byte>()).AsSpan().SequenceEqual(texture.Data?.FullData ?? Array.Empty<byte>())) ? 1 : 0);
					goto IL_01f4;
				}
			}
			num = 0;
			goto IL_01f4;
			IL_01f4:
			bool flag2 = (byte)num != 0;
			array[i] = string.Equals(a, text, StringComparison.OrdinalIgnoreCase) && item2?.RenderBucket == item4?.RenderBucket && !flag2 && SameMesh(item, item3);
		}
		HashSet<(int, int, int)> hashSet = new HashSet<(int, int, int)>();
		foreach (ArenaEntity ent in ents)
		{
			if (!hashSet.Add(((int)MathF.Round(ent.Position.X * 10f), (int)MathF.Round(ent.Position.Y * 10f), (int)MathF.Round(ent.Position.Z * 10f))))
			{
				continue;
			}
			Matrix4x4 mx = Matrix4x4.CreateScale(ent.Scale) * Matrix4x4.CreateFromQuaternion(ent.Orientation) * Matrix4x4.CreateTranslation(ent.Position);
			int tint = (int)ent.Tint;
			for (int j = 0; j < list.Count; j++)
			{
				AddGeometry(set, list[j], mx, tint, (byte)((!array[j]) ? 1 : 3), count, Original, (string pn) => Pal(db, pn));
			}
			if (list2 == null)
			{
				continue;
			}
			for (int num2 = 0; num2 < list2.Count; num2++)
			{
				if (!flag || !array[num2])
				{
					AddGeometry(set, list2[num2], mx, tint, 2, count, Edited, (string pn) => Pal(de, pn) ?? Pal(db, pn));
				}
			}
		}
		int Add(Func<byte[]?> px, int w, int h, bool premul)
		{
			set.Textures.Add(new Lazy<Mips>(() =>
			{
				try
				{
					byte[] array2 = px();
					return (array2 != null) ? new Mips(premul ? Mips.Premultiply(array2) : array2, w, h) : null;
				}
				catch
				{
					return (Mips?)null;
				}
			}));
			return set.Textures.Count - 1;
		}
		int Edited(string tn, bool premul)
		{
			Texture texture3 = In(de, tn);
			if (texture3 == null)
			{
				return Original(tn, premul);
			}
			return Of(texture3, tn, "e|" + tn.ToLowerInvariant(), premul);
		}
		static Texture? In(DrawableBase? d, string tn)
		{
			return d?.ShaderGroup?.TextureDictionary?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase));
		}
		int Of(Texture? t, string tn, string key, bool premul)
		{
			if (idx.TryGetValue((key, premul), out var value))
			{
				return value;
			}
			if (t != null)
			{
				return idx[(key, premul)] = Add(() => ArenaBuilder.Pixels(t), t.Width, t.Height, premul);
			}
			string text2 = b.SceneTexture(arch, tn);
			if (text2 == null)
			{
				return idx[(key, premul)] = -1;
			}
			int num5;
			try
			{
				using MagickImage magickImage = new MagickImage(text2);
				magickImage.Alpha(AlphaOption.Set);
				byte[] bytes = magickImage.GetPixels().ToByteArray(PixelMapping.BGRA);
				int width = (int)magickImage.Width;
				int height = (int)magickImage.Height;
				if (bytes == null || bytes.Length != width * height * 4)
				{
					num5 = (idx[(key, premul)] = -1);
					num5 = num5;
				}
				else
				{
					int num7 = (idx[(key, premul)] = Add(() => bytes, width, height, premul));
					num5 = num7;
				}
			}
			catch
			{
				int num7 = (idx[(key, premul)] = -1);
				num5 = num7;
			}
			return num5;
		}
		int Original(string tn, bool premul)
		{
			return Of(In(db, tn), tn, "o|" + tn.ToLowerInvariant(), premul);
		}
		static (byte[] px, int w, int h)? Pal(DrawableBase? d, string pn)
		{
			Texture texture3 = In(d, pn);
			if (texture3 == null)
			{
				return null;
			}
			try
			{
				return (ArenaBuilder.Pixels(texture3), texture3.Width, texture3.Height);
			}
			catch
			{
				return null;
			}
		}
	}

	internal static bool IsDoor(ArenaEntity e)
	{
		return DoorName.IsMatch(e.Archetype);
	}

	private static void AddGeometry(HdSet set, (DrawableGeometry g, ShaderFX? sh, Matrix4x4? bone) geo, Matrix4x4 mx, int tint, byte which, int model, Func<string, bool, int> texOf, Func<string, (byte[] px, int w, int h)?> palOf)
	{
		var (g, shaderFX, matrix4x) = geo;
		if (shaderFX == null)
		{
			return;
		}
		ArenaSceneExporter.Params obj = ArenaSceneExporter.ShaderParams(shaderFX);
		Layer layer;
		switch (shaderFX.RenderBucket)
		{
		case 1:
		case 2:
		case 7:
			layer = Layer.Blend;
			break;
		case 3:
			layer = Layer.Cutout;
			break;
		default:
			layer = Layer.Opaque;
			break;
		}
		Layer layer2 = layer;
		string text = obj.Tex("DiffuseSampler");
		int num = (string.IsNullOrEmpty(text) ? (-1) : texOf(text, layer2 != Layer.Opaque));
		if ((num < 0 && layer2 != Layer.Opaque) || !ReadGeometry(g, out global::System.Numerics.Vector3[] pos, out global::System.Numerics.Vector2[] uv, out int[] idx, out global::System.Numerics.Vector3[] nrm))
		{
			return;
		}
		byte[] col = ReadColour0(g);
		string text2 = obj.Tex("TintPaletteSampler");
		(byte[] px, int w, int h)? pal = ((text2 != null && text2.Length > 0) ? palOf(text2) : (((byte[], int, int)?)null));
		Matrix4x4 matrix4x2;
		if (matrix4x.HasValue)
		{
			Matrix4x4 valueOrDefault = matrix4x.GetValueOrDefault();
			matrix4x2 = valueOrDefault * mx;
		}
		else
		{
			matrix4x2 = mx;
		}
		Matrix4x4 matrix = matrix4x2;
		for (int i = 0; i + 2 < idx.Length; i += 3)
		{
			int num2 = idx[i];
			int num3 = idx[i + 1];
			int num4 = idx[i + 2];
			global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Transform(pos[num2], matrix);
			global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Transform(pos[num3], matrix);
			global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Transform(pos[num4], matrix);
			float num5 = global::System.Numerics.Vector3.Cross(vector2 - vector, vector3 - vector).Length() / 2f;
			if (!(num5 < 1E-06f))
			{
				global::System.Numerics.Vector2 ta = uv[num2];
				global::System.Numerics.Vector2 tb = uv[num3];
				global::System.Numerics.Vector2 tc = uv[num4];
				float num6 = MathF.Abs((tb.X - ta.X) * (tc.Y - ta.Y) - (tc.X - ta.X) * (tb.Y - ta.Y)) / 2f;
				global::System.Numerics.Vector3? vertexNormal = ((nrm == null) ? ((global::System.Numerics.Vector3?)null) : new global::System.Numerics.Vector3?(global::System.Numerics.Vector3.TransformNormal(nrm[num2] + nrm[num3] + nrm[num4], matrix)));
				set.Tris.Add(new HdTri
				{
					A = vector,
					B = vector2,
					C = vector3,
					N = Facing(vector, vector2, vector3, vertexNormal),
					Ta = ta,
					Tb = tb,
					Tc = tc,
					Tex = num,
					Pa = Pal(num2),
					Pb = Pal(num3),
					Pc = Pal(num4),
					Va = Va(num2),
					Vb = Va(num3),
					Vc = Va(num4),
					Layer = layer2,
					Set = which,
					Model = model,
					WorldPerUv = ((num6 > 1E-12f) ? MathF.Sqrt(num5 / num6) : 10000f),
					Emissive = ArenaBuilder.IsEmissive(shaderFX)
				});
			}
		}
		global::System.Numerics.Vector3 Pal(int v)
		{
			if (pal.HasValue)
			{
				(byte[], int, int) valueOrDefault2 = pal.GetValueOrDefault();
				if (col != null)
				{
					int num7 = Math.Clamp(col[v * 4 + 2], 0, valueOrDefault2.Item2 - 1);
					int num8 = (Math.Clamp(tint, 0, valueOrDefault2.Item3 - 1) * valueOrDefault2.Item2 + num7) * 4;
					return new global::System.Numerics.Vector3((int)valueOrDefault2.Item1[num8 + 2], (int)valueOrDefault2.Item1[num8 + 1], (int)valueOrDefault2.Item1[num8]) / 255f;
				}
			}
			return global::System.Numerics.Vector3.One;
		}
		float Va(int v)
		{
			if (layer2 != Layer.Blend || col == null)
			{
				return 1f;
			}
			return (float)(int)col[v * 4 + 3] / 255f;
		}
	}

	private static void AddStickers(HdSet set, IReadOnlyList<(ArenaBuilder.ModelMesh mesh, global::System.Numerics.Vector3 at, byte[] image)>? stickers, ArenaBuilder.Report rep)
	{
		foreach (var item2 in stickers ?? Array.Empty<(ArenaBuilder.ModelMesh, global::System.Numerics.Vector3, byte[])>())
		{
			var (modelMesh, at, data) = item2;
			int tex;
			try
			{
				using MagickImage magickImage = new MagickImage(data);
				if (Math.Max(magickImage.Width, magickImage.Height) > 1024)
				{
					magickImage.Resize(new MagickGeometry(1024u, 1024u)
					{
						IgnoreAspectRatio = false
					});
				}
				magickImage.Alpha(AlphaOption.Set);
				byte[] array = magickImage.GetPixels().ToByteArray(PixelMapping.BGRA) ?? Array.Empty<byte>();
				if (array.Length != (int)(magickImage.Width * magickImage.Height * 4))
				{
					continue;
				}
				Mips mips = new Mips(Mips.Premultiply(array), (int)magickImage.Width, (int)magickImage.Height);
				set.Textures.Add(new Lazy<Mips>(() => mips));
				tex = set.Textures.Count - 1;
				goto IL_013e;
			}
			catch (Exception ex)
			{
				rep.Warnings.Add("lod: наклейка - " + ex.Message);
			}
			continue;
			IL_013e:
			foreach (var group in modelMesh.Groups)
			{
				float[] v = group.Verts;
				uint[] item = group.Idx;
				int num = v.Length / 8;
				for (int num2 = 0; num2 + 2 < item.Length; num2 += 3)
				{
					uint num3 = item[num2];
					uint num4 = item[num2 + 1];
					uint num5 = item[num2 + 2];
					if (num3 < num && num4 < num && num5 < num)
					{
						global::System.Numerics.Vector3 vector = P(num3);
						global::System.Numerics.Vector3 vector2 = P(num4);
						global::System.Numerics.Vector3 vector3 = P(num5);
						float num6 = global::System.Numerics.Vector3.Cross(vector2 - vector, vector3 - vector).Length() / 2f;
						global::System.Numerics.Vector2 ta = T(num3);
						global::System.Numerics.Vector2 tb = T(num4);
						global::System.Numerics.Vector2 tc = T(num5);
						float num7 = MathF.Abs((tb.X - ta.X) * (tc.Y - ta.Y) - (tc.X - ta.X) * (tb.Y - ta.Y)) / 2f;
						if (!(num6 < 1E-06f) && !(num7 < 1E-09f))
						{
							global::System.Numerics.Vector3 value = new global::System.Numerics.Vector3(v[num3 * 8 + 3] + v[num4 * 8 + 3] + v[num5 * 8 + 3], v[num3 * 8 + 4] + v[num4 * 8 + 4] + v[num5 * 8 + 4], v[num3 * 8 + 5] + v[num4 * 8 + 5] + v[num5 * 8 + 5]);
							set.Tris.Add(new HdTri
							{
								A = vector,
								B = vector2,
								C = vector3,
								N = Facing(vector, vector2, vector3, value),
								Ta = ta,
								Tb = tb,
								Tc = tc,
								Tex = tex,
								Pa = global::System.Numerics.Vector3.One,
								Pb = global::System.Numerics.Vector3.One,
								Pc = global::System.Numerics.Vector3.One,
								Va = 1f,
								Vb = 1f,
								Vc = 1f,
								Layer = Layer.Blend,
								Set = 2,
								Model = -1,
								WorldPerUv = MathF.Sqrt(num6 / num7)
							});
						}
					}
				}
				global::System.Numerics.Vector3 P(uint i)
				{
					return at + new global::System.Numerics.Vector3(v[i * 8], v[i * 8 + 1], v[i * 8 + 2]);
				}
				global::System.Numerics.Vector2 T(uint i)
				{
					return new global::System.Numerics.Vector2(v[i * 8 + 6], v[i * 8 + 7]);
				}
			}
		}
	}

	private static int BakeTexture(byte[] px, int w, int h, int[] covered, float[] coverW, List<LodTri> tris, HdSet hd, bool[][] accept, bool upscaled, List<SplitPanel>? own = null, bool[]? solo = null, bool[]? standIn = null, bool strict = false, float maxWrap = 16f, int[]? ownCovered = null, float[]? ownCoverW = null, byte[]? ownPx = null)
	{
		int[] hits = new int[w * h];
		float[] hitsW = new float[w * h];
		global::System.Numerics.Vector3[] acc = new global::System.Numerics.Vector3[w * h];
		float[] wsum = new float[w * h];
		int[] parts = new int[w * h];
		global::System.Numerics.Vector2[] offs = ((!upscaled) ? new global::System.Numerics.Vector2[4]
		{
			new global::System.Numerics.Vector2(-0.25f, -0.25f),
			new global::System.Numerics.Vector2(0.25f, -0.25f),
			new global::System.Numerics.Vector2(-0.25f, 0.25f),
			new global::System.Numerics.Vector2(0.25f, 0.25f)
		} : new global::System.Numerics.Vector2[1] { global::System.Numerics.Vector2.Zero });
		TexSpace atlas = new TexSpace(px, w, h, covered, new global::System.Numerics.Vector2(w, h), global::System.Numerics.Vector2.Zero, Wrap: true);
		ParallelOptions parallelOptions = new ParallelOptions
		{
			MaxDegreeOfParallelism = HeavyWork.Workers
		};
		FaceCells?[] faces = new FaceCells[tris.Count];
		bool lean = own == null;
		Parallel.For(0, tris.Count, parallelOptions, (int i) =>
		{
			FaceCells faceCells2 = Scan(tris[i], whole: false);
			if (faceCells2 != null)
			{
				List<(int, bool, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, float)> cells = faceCells2.Cells;
				if (cells != null && cells.Count > 0)
				{
					faceCells2.Map = FaceMap.Fit(faceCells2.Cells.Select(((int ti, bool inside, global::System.Numerics.Vector3 bg, global::System.Numerics.Vector3 e, global::System.Numerics.Vector3 o, float f, float wgt) c) => (e: c.e, o: c.o)).ToList());
				}
			}
			if (lean)
			{
				faceCells2?.Drop();
			}
			faces[i] = faceCells2;
		});
		int[] panel = Panels(tris);
		Dictionary<int, (int seenTex, int seen, int removed, int cellsIn, int gone, int cells, float swap)> sums = new Dictionary<int, (int, int, int, int, int, int, float)>();
		for (int num = 0; num < tris.Count; num++)
		{
			FaceCells faceCells = faces[num];
			if (faceCells != null)
			{
				(int, int, int, int, int, int, float) valueOrDefault = sums.GetValueOrDefault(panel[num]);
				sums[panel[num]] = (valueOrDefault.Item1 + faceCells.SeenTex, valueOrDefault.Item2 + faceCells.Seen, valueOrDefault.Item3 + faceCells.Removed, valueOrDefault.Item4 + faceCells.CellsIn, valueOrDefault.Item5 + faceCells.Gone, valueOrDefault.Item6 + faceCells.Count, valueOrDefault.Item7 + (float)faceCells.Count * faceCells.Map.Replace);
			}
		}
		HashSet<int> stand = new HashSet<int>();
		if (standIn != null)
		{
			for (int num2 = 0; num2 < tris.Count; num2++)
			{
				if (standIn[tris[num2].Ref])
				{
					stand.Add(panel[num2]);
				}
			}
		}
		FaceMap?[] borrow = Borrow(tris, faces, panel, (int p) => Whole(p) || Swapped(p));
		(int ti, bool inside, global::System.Numerics.Vector3 d, float wgt)[]?[] contrib = new (int, bool, global::System.Numerics.Vector3, float)[tris.Count][];
		float[] dens = new float[tris.Count];
		if (!lean)
		{
			Parallel.For(0, tris.Count, parallelOptions, (int i) =>
			{
				contrib[i] = Contribution(i);
			});
		}
		for (int num3 = 0; num3 < tris.Count; num3++)
		{
			if (contrib[num3] != null)
			{
				Add(num3, 1);
			}
		}
		if (own != null && solo != null)
		{
			SplitOff(tris, panel, contrib, dens, w, h, covered, coverW, hitsW, Final, Add, own, solo, strict, ownCovered, ownCoverW);
			if (own.Count > 0)
			{
				float target = TypicalTexel(tris, w, h);
				Parallel.ForEach(own, parallelOptions, (SplitPanel sp) =>
				{
					BakeSlot(sp, target);
				});
			}
		}
		Array.Clear(hits);
		Array.Clear(hitsW);
		Array.Clear(acc);
		Array.Clear(wsum);
		Array.Clear(parts);
		int[] array = new int[w * h];
		Array.Fill(array, -1);
		float[] array2 = new float[w * h];
		Dictionary<(int, int), PanelSum> dictionary = new Dictionary<(int, int), PanelSum>();
		HashSet<int> hashSet = own?.SelectMany((SplitPanel sp) => sp.Faces).ToHashSet() ?? new HashSet<int>();
		global::System.Numerics.Vector3[] array3 = null;
		float[] array4 = null;
		int[] array5 = null;
		bool[] array6 = null;
		if (lean)
		{
			array3 = new global::System.Numerics.Vector3[w * h];
			array4 = new float[w * h];
			array5 = new int[w * h];
			(global::System.Numerics.Vector4[], global::System.Numerics.Vector3[]) tuple = PanelFrames(tris, panel);
			global::System.Numerics.Vector4[] item = tuple.Item1;
			global::System.Numerics.Vector3[] pdir = tuple.Item2;
			List<int> list = (from p in Enumerable.Range(0, tris.Count)
				where pdir[p].LengthSquared() > 0f
				select p).ToList();
			array6 = new bool[tris.Count];
			for (int num4 = 0; num4 < list.Count; num4++)
			{
				for (int num5 = num4 + 1; num5 < list.Count; num5++)
				{
					int num6 = list[num4];
					int num7 = list[num5];
					if (global::System.Numerics.Vector3.Dot(pdir[num6], pdir[num7]) < -0.5f && SameArea(item[num6], item[num7]))
					{
						array6[num6] = (array6[num7] = true);
					}
				}
			}
		}
		for (int num8 = 0; num8 < tris.Count; num8 += (lean ? 16 : tris.Count))
		{
			int num9 = (lean ? Math.Min(tris.Count, num8 + 16) : tris.Count);
			if (lean)
			{
				Parallel.For(num8, num9, parallelOptions, (int i) =>
				{
					contrib[i] = Contribution(i);
				});
			}
			for (int num10 = num8; num10 < num9; num10++)
			{
				(int, bool, global::System.Numerics.Vector3, float)[] array7 = contrib[num10];
				if (array7 == null || hashSet.Contains(num10))
				{
					continue;
				}
				if (lean)
				{
					contrib[num10] = null;
				}
				int num11 = panel[num10];
				(int, bool, global::System.Numerics.Vector3, float)[] array8 = array7;
				for (int num12 = 0; num12 < array8.Length; num12++)
				{
					var (num13, flag, vector, num14) = array8[num12];
					if (flag)
					{
						hits[num13]++;
						hitsW[num13] += dens[num10];
					}
					if (array6 != null && !array6[num11])
					{
						array3[num13] += vector * num14;
						array4[num13] += num14;
						array5[num13]++;
					}
					else if (array[num13] < 0 || array[num13] == num11)
					{
						array[num13] = num11;
						acc[num13] += vector * num14;
						wsum[num13] += num14;
						parts[num13]++;
						array2[num13] += num14 * dens[num10];
					}
					else
					{
						PanelSum valueOrDefault2 = dictionary.GetValueOrDefault((num13, num11));
						dictionary[(num13, num11)] = new PanelSum(valueOrDefault2.Acc + vector * num14, valueOrDefault2.W + num14, valueOrDefault2.Parts + 1, valueOrDefault2.Score + num14 * dens[num10]);
					}
				}
			}
		}
		global::System.Numerics.Vector4[] box;
		bool[] hasBox;
		global::System.Numerics.Vector3[] unit;
		bool[] hasDir;
		if (dictionary.Count > 0)
		{
			box = new global::System.Numerics.Vector4[tris.Count];
			hasBox = new bool[tris.Count];
			global::System.Numerics.Vector3[] array9 = new global::System.Numerics.Vector3[tris.Count];
			for (int num15 = 0; num15 < tris.Count; num15++)
			{
				LodTri lodTri = tris[num15];
				int num16 = panel[num15];
				global::System.Numerics.Vector2 vector2 = global::System.Numerics.Vector2.Min(lodTri.Ta, global::System.Numerics.Vector2.Min(lodTri.Tb, lodTri.Tc));
				global::System.Numerics.Vector2 vector3 = global::System.Numerics.Vector2.Max(lodTri.Ta, global::System.Numerics.Vector2.Max(lodTri.Tb, lodTri.Tc));
				global::System.Numerics.Vector4 vector4 = box[num16];
				box[num16] = (hasBox[num16] ? new global::System.Numerics.Vector4(MathF.Min(vector4.X, vector2.X), MathF.Min(vector4.Y, vector2.Y), MathF.Max(vector4.Z, vector3.X), MathF.Max(vector4.W, vector3.Y)) : new global::System.Numerics.Vector4(vector2.X, vector2.Y, vector3.X, vector3.Y));
				hasBox[num16] = true;
				array9[num16] += lodTri.N;
			}
			unit = new global::System.Numerics.Vector3[tris.Count];
			hasDir = new bool[tris.Count];
			for (int num17 = 0; num17 < tris.Count; num17++)
			{
				if (hasBox[num17] && array9[num17].LengthSquared() > 0f)
				{
					unit[num17] = global::System.Numerics.Vector3.Normalize(array9[num17]);
					hasDir[num17] = true;
				}
			}
			ResolvePanels(array, acc, wsum, parts, array2, dictionary, FrontBack);
		}
		if (array3 != null)
		{
			for (int num18 = 0; num18 < acc.Length; num18++)
			{
				acc[num18] += array3[num18];
				wsum[num18] += array4[num18];
				parts[num18] += array5[num18];
			}
		}
		int num19 = 0;
		for (int num20 = 0; num20 < hits.Length; num20++)
		{
			global::System.Numerics.Vector3? vector5;
			if (ownPx != null)
			{
				vector5 = FinalOwn(num20);
				if (vector5.HasValue)
				{
					global::System.Numerics.Vector3 valueOrDefault3 = vector5.GetValueOrDefault();
					int num21 = num20 * 4;
					ownPx[num21 + 2] = (byte)Math.Clamp(MathF.Round((float)(int)ownPx[num21 + 2] + valueOrDefault3.X), 0f, 255f);
					ownPx[num21 + 1] = (byte)Math.Clamp(MathF.Round((float)(int)ownPx[num21 + 1] + valueOrDefault3.Y), 0f, 255f);
					ownPx[num21] = (byte)Math.Clamp(MathF.Round((float)(int)ownPx[num21] + valueOrDefault3.Z), 0f, 255f);
				}
			}
			vector5 = Final(num20);
			if (vector5.HasValue)
			{
				global::System.Numerics.Vector3 valueOrDefault4 = vector5.GetValueOrDefault();
				int num22 = num20 * 4;
				px[num22 + 2] = (byte)Math.Clamp(MathF.Round((float)(int)px[num22 + 2] + valueOrDefault4.X), 0f, 255f);
				px[num22 + 1] = (byte)Math.Clamp(MathF.Round((float)(int)px[num22 + 1] + valueOrDefault4.Y), 0f, 255f);
				px[num22] = (byte)Math.Clamp(MathF.Round((float)(int)px[num22] + valueOrDefault4.Z), 0f, 255f);
				num19++;
			}
		}
		return num19;
		void Add(int i, int sign)
		{
			(int, bool, global::System.Numerics.Vector3, float)[] array10 = contrib[i];
			for (int j = 0; j < array10.Length; j++)
			{
				var (num23, flag2, vector6, num24) = array10[j];
				if (flag2)
				{
					hits[num23] += sign;
					hitsW[num23] += (float)sign * dens[i];
				}
				acc[num23] += sign * vector6 * num24;
				wsum[num23] += (float)sign * num24;
				parts[num23] += sign;
			}
		}
		void BakeSlot(SplitPanel sp, float num33)
		{
			List<global::System.Numerics.Vector2> source = sp.Tris.SelectMany((LodTri t) => new global::System.Numerics.Vector2[3] { t.Ta, t.Tb, t.Tc }).ToList();
			float num23 = source.Min((global::System.Numerics.Vector2 t) => t.X);
			float num24 = source.Max((global::System.Numerics.Vector2 t) => t.X);
			float num25 = source.Min((global::System.Numerics.Vector2 t) => t.Y);
			float num26 = source.Max((global::System.Numerics.Vector2 t) => t.Y);
			bool wrapU = num23 < -0.0001f || num24 > 1.0001f;
			bool wrapV = num25 < -0.0001f || num26 > 1.0001f;
			int num27 = (int)MathF.Floor(num23 * (float)w) - 2;
			int num28 = (int)MathF.Ceiling(num24 * (float)w) + 2;
			int num29 = (int)MathF.Floor(num25 * (float)h) - 2;
			int num30 = (int)MathF.Ceiling(num26 * (float)h) + 2;
			sp.X0 = (wrapU ? num27 : Math.Max(0, num27));
			sp.Y0 = (wrapV ? num29 : Math.Max(0, num29));
			sp.CW = Math.Max(1, (wrapU ? num28 : Math.Min(w, num28)) - sp.X0);
			sp.CH = Math.Max(1, (wrapV ? num30 : Math.Min(h, num30)) - sp.Y0);
			float num31 = 1f;
			float num32 = 1f;
			foreach (LodTri tri in sp.Tris)
			{
				(float lx, float ly) tuple3 = TexelAxes(tri, w, h);
				float item2 = tuple3.lx;
				float item3 = tuple3.ly;
				num31 = Math.Max(num31, item2 / (num33 * 1.25f));
				num32 = Math.Max(num32, item3 / (num33 * 1.25f));
			}
			sp.KX = Pow(num31);
			sp.KY = Pow(num32);
			while (sp.SW > 2048 && sp.KX > 1f)
			{
				sp.KX /= 2f;
			}
			while (sp.SH > 2048 && sp.KY > 1f)
			{
				sp.KY /= 2f;
			}
			if (upscaled && sp.KX <= 1f && sp.KY <= 1f && sp.Faces.All((int i) => !Whole(panel[i]) && !Swapped(panel[i])) && sums.TryGetValue(panel[sp.Faces[0]], out (int, int, int, int, int, int, float) value) && value.Item7 < 0.5f * (float)value.Item6)
			{
				sp.KX = (sp.KY = 0.5f);
			}
			int sW = sp.SW;
			int sH = sp.SH;
			byte[] array10 = new byte[sW * sH * 4];
			for (int num34 = 0; num34 < sH; num34++)
			{
				for (int num35 = 0; num35 < sW; num35++)
				{
					float num36 = (float)sp.X0 + ((float)num35 + 0.5f) / sp.KX - 0.5f;
					float num37 = (float)sp.Y0 + ((float)num34 + 0.5f) / sp.KY - 0.5f;
					int num38 = (int)MathF.Floor(num36);
					int num39 = (int)MathF.Floor(num37);
					float num40 = num36 - (float)num38;
					float num41 = num37 - (float)num39;
					int c;
					for (c = 0; c < 4; c++)
					{
						float x = (P(num38, num39) * (1f - num40) + P(num38 + 1, num39) * num40) * (1f - num41) + (P(num38, num39 + 1) * (1f - num40) + P(num38 + 1, num39 + 1) * num40) * num41;
						array10[(num34 * sW + num35) * 4 + c] = (byte)Math.Clamp(MathF.Round(x), 0f, 255f);
					}
					float P(int xx, int yy)
					{
						return (int)px[((wrapV ? ((yy % h + h) % h) : Math.Clamp(yy, 0, h - 1)) * w + (wrapU ? ((xx % w + w) % w) : Math.Clamp(xx, 0, w - 1))) * 4 + c];
					}
				}
			}
			int[] covered2 = new int[sW * sH];
			global::System.Numerics.Vector2 vector6 = new global::System.Numerics.Vector2((float)w * sp.KX, (float)h * sp.KY);
			global::System.Numerics.Vector2 vector7 = new global::System.Numerics.Vector2((float)(-sp.X0) * sp.KX, (float)(-sp.Y0) * sp.KY);
			foreach (LodTri tri2 in sp.Tris)
			{
				Cover(covered2, sW, sH, (tri2.Ta * vector6 + vector7) / new global::System.Numerics.Vector2(sW, sH), (tri2.Tb * vector6 + vector7) / new global::System.Numerics.Vector2(sW, sH), (tri2.Tc * vector6 + vector7) / new global::System.Numerics.Vector2(sW, sH));
			}
			TexSpace sp2 = new TexSpace(array10, sW, sH, covered2, vector6, vector7, Wrap: false);
			global::System.Numerics.Vector3[] array11 = new global::System.Numerics.Vector3[sW * sH];
			float[] array12 = new float[sW * sH];
			int[] array13 = new int[sW * sH];
			foreach (int face in sp.Faces)
			{
				FaceMap? faceMap = borrow[face];
				if (faceMap.HasValue)
				{
					FaceMap valueOrDefault5 = faceMap.GetValueOrDefault();
					foreach (var (num42, _, vector8) in Texels(tris[face], sp2))
					{
						array11[num42] += valueOrDefault5.Map(vector8) - vector8;
						array12[num42]++;
						array13[num42]++;
					}
				}
				else
				{
					bool flag2 = Whole(panel[face]);
					FaceCells faceCells2 = ScanIn(tris[face], flag2, sp2);
					if (faceCells2 != null && faceCells2.Cells.Count != 0)
					{
						FaceMap map = ((flag2 || Swapped(panel[face])) ? FaceMap.Swap : FaceMap.Fit(faceCells2.Cells.Select(((int ti, bool inside, global::System.Numerics.Vector3 bg, global::System.Numerics.Vector3 e, global::System.Numerics.Vector3 o, float f, float wgt) tuple7) => (e: tuple7.e, o: tuple7.o)).ToList()));
						foreach (var (num43, _, vector9, e, _, num44, num45) in faceCells2.Cells)
						{
							array11[num43] += (map.Apply(vector9, e) - vector9) * num44 * num45;
							array12[num43] += num45;
							array13[num43]++;
						}
						if (!flag2 && !Swapped(panel[face]) && faceCells2.BlindOk(map))
						{
							foreach (var (num46, _, vector10) in faceCells2.Blind)
							{
								array11[num46] += map.Map(vector10) - vector10;
								array12[num46]++;
								array13[num46]++;
							}
						}
					}
				}
			}
			for (int num47 = 0; num47 < array11.Length; num47++)
			{
				if (!(array12[num47] <= 1E-06f))
				{
					global::System.Numerics.Vector3 vector11 = array11[num47] / array12[num47] * Math.Min(1f, array12[num47] / (float)Math.Max(1, array13[num47]));
					int num48 = num47 * 4;
					array10[num48 + 2] = (byte)Math.Clamp(MathF.Round((float)(int)array10[num48 + 2] + vector11.X), 0f, 255f);
					array10[num48 + 1] = (byte)Math.Clamp(MathF.Round((float)(int)array10[num48 + 1] + vector11.Y), 0f, 255f);
					array10[num48] = (byte)Math.Clamp(MathF.Round((float)(int)array10[num48] + vector11.Z), 0f, 255f);
				}
			}
			sp.Img = array10;
		}
		(int ti, bool inside, global::System.Numerics.Vector3 d, float wgt)[]? Contribution(int i)
		{
			FaceCells faceCells2 = faces[i];
			faces[i] = null;
			if (faceCells2 == null)
			{
				return null;
			}
			FaceMap? faceMap = borrow[i];
			if (faceMap.HasValue)
			{
				FaceMap bm = faceMap.GetValueOrDefault();
				dens[i] = faceCells2.Dens;
				return (from c in Texels(tris[i], atlas)
					select (ti: c.ti, inside: c.inside, bm.Map(c.bg) - c.bg, 1f)).ToArray();
			}
			FaceMap map;
			if (Whole(panel[i]))
			{
				faceCells2 = Scan(tris[i], whole: true);
				if (faceCells2 == null)
				{
					return null;
				}
				map = FaceMap.Swap;
			}
			else
			{
				if (faceCells2.Count == 0)
				{
					return null;
				}
				map = (Swapped(panel[i]) ? FaceMap.Swap : faceCells2.Map);
				if (faceCells2.Dropped)
				{
					faceCells2 = Scan(tris[i], whole: false);
					if (faceCells2 == null)
					{
						return null;
					}
				}
			}
			bool flag2 = !Whole(panel[i]) && !Swapped(panel[i]) && faceCells2.BlindOk(map);
			(int, bool, global::System.Numerics.Vector3, float)[] array10 = new (int, bool, global::System.Numerics.Vector3, float)[faceCells2.Cells.Count + (flag2 ? faceCells2.Blind.Count : 0)];
			int num23 = 0;
			foreach (var (item2, item3, vector6, e, _, num24, item4) in faceCells2.Cells)
			{
				array10[num23++] = (item2, item3, (map.Apply(vector6, e) - vector6) * num24, item4);
			}
			if (flag2)
			{
				foreach (var (item5, item6, vector7) in faceCells2.Blind)
				{
					array10[num23++] = (item5, item6, map.Map(vector7) - vector7, 1f);
				}
			}
			dens[i] = faceCells2.Dens;
			return array10;
		}
		global::System.Numerics.Vector3? Final(int ti)
		{
			if (!(wsum[ti] <= 1E-06f) && (covered[ti] <= 0 || !(hitsW[ti] * 2f < coverW[ti])))
			{
				return acc[ti] / wsum[ti] * Math.Min(1f, wsum[ti] / (float)Math.Max(1, parts[ti]));
			}
			return null;
		}
		global::System.Numerics.Vector3? FinalOwn(int ti)
		{
			if (!(wsum[ti] <= 1E-06f) && (ownCovered[ti] <= 0 || !(hitsW[ti] * 2f < ownCoverW[ti])))
			{
				return acc[ti] / wsum[ti] * Math.Min(1f, wsum[ti] / (float)Math.Max(1, parts[ti]));
			}
			return null;
		}
		bool FrontBack(int a, int b)
		{
			if (hasBox[a] && hasBox[b] && hasDir[a] && hasDir[b] && global::System.Numerics.Vector3.Dot(unit[a], unit[b]) < -0.5f)
			{
				return SameArea(box[a], box[b]);
			}
			return false;
		}
		static int Pow(float k)
		{
			int num23 = 1;
			while ((float)num23 < k - 0.25f && num23 < 4)
			{
				num23 <<= 1;
			}
			return num23;
		}
		FaceCells? Scan(LodTri t, bool whole)
		{
			return ScanIn(t, whole, atlas);
		}
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		FaceCells? ScanIn(LodTri t, bool whole, TexSpace sp)
		{
			if (!hd.AnyChanged(global::System.Numerics.Vector3.Min(t.A, global::System.Numerics.Vector3.Min(t.B, t.C)), global::System.Numerics.Vector3.Max(t.A, global::System.Numerics.Vector3.Max(t.B, t.C))))
			{
				return null;
			}
			int w2 = sp.W;
			int h2 = sp.H;
			global::System.Numerics.Vector2 a = t.Ta * sp.Scale + sp.Off;
			global::System.Numerics.Vector2 b = t.Tb * sp.Scale + sp.Off;
			global::System.Numerics.Vector2 c = t.Tc * sp.Scale + sp.Off;
			float num23 = MathF.Abs((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y)) / 2f;
			if (num23 < 1E-06f)
			{
				return null;
			}
			float num24 = global::System.Numerics.Vector3.Cross(t.B - t.A, t.C - t.A).Length() / 2f;
			float step = MathF.Sqrt(num24 / num23) / MathF.Sqrt(offs.Length);
			int num25 = (int)MathF.Floor(Math.Min(a.X, Math.Min(b.X, c.X))) - 1;
			int num26 = (int)MathF.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))) + 1;
			int num27 = (int)MathF.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))) - 1;
			int num28 = (int)MathF.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))) + 1;
			if ((double)((long)(num26 - num25) * (long)(num28 - num27)) > (double)maxWrap * (double)w2 * (double)h2)
			{
				return null;
			}
			HdSet.View view = new HdSet.View(hd, t.N, accept[t.Ref]);
			FaceCells faceCells2 = new FaceCells
			{
				Dens = TexelArea(num24, num23)
			};
			for (int i = num27; i < num28; i++)
			{
				for (int j = num25; j < num26; j++)
				{
					if (sp.Wrap || (j >= 0 && i >= 0 && j < w2 && i < h2))
					{
						int num29 = (j % w2 + w2) % w2;
						int num30 = (i % h2 + h2) % h2 * w2 + num29;
						global::System.Numerics.Vector2 vector6 = new global::System.Numerics.Vector2((float)j + 0.5f, (float)i + 0.5f);
						global::System.Numerics.Vector3 vector7 = Bary2(vector6, a, b, c);
						bool flag2 = vector7.X >= -0.0001f && vector7.Y >= -0.0001f && vector7.Z >= -0.0001f;
						if (flag2 || (sp.Covered[num30] <= 0 && !(global::System.Numerics.Vector2.Distance(Closest2(vector6, a, b, c).p, vector6) > 1.5f)))
						{
							int num31 = num30 * 4;
							global::System.Numerics.Vector3 vector8 = new global::System.Numerics.Vector3((int)sp.Px[num31 + 2], (int)sp.Px[num31 + 1], (int)sp.Px[num31]);
							global::System.Numerics.Vector3 vector9 = default;
							global::System.Numerics.Vector3 vector10 = default;
							int num32 = 0;
							int num33 = 0;
							int num34 = 0;
							global::System.Numerics.Vector2[] array10 = offs;
							foreach (global::System.Numerics.Vector2 vector11 in array10)
							{
								global::System.Numerics.Vector2 p = vector6 + vector11;
								global::System.Numerics.Vector3 vector12 = Bary2(p, a, b, c);
								if (vector12.X < 0f || vector12.Y < 0f || vector12.Z < 0f)
								{
									vector12 = Closest2(p, a, b, c).bary;
								}
								global::System.Numerics.Vector3 p2 = t.A * vector12.X + t.B * vector12.Y + t.C * vector12.Z;
								hd.Query(p2, t.N, view);
								if (view.Hits.Count != 0)
								{
									num32++;
									bool flag3 = !whole && hd.Removed(view.Hits);
									if (!whole & flag2)
									{
										faceCells2.Seen++;
										if (flag3)
										{
											faceCells2.Removed++;
										}
									}
									if (whole || hd.Differs(view.Hits))
									{
										global::System.Numerics.Vector3 vector13 = hd.Composite(view.Hits, 2, step, vector8, out var cover);
										if (!(cover < 0.05f))
										{
											vector9 += vector13;
											if (!whole)
											{
												vector10 += hd.Composite(view.Hits, 1, step, vector8);
											}
											num33++;
											if (flag3)
											{
												num34++;
											}
										}
									}
								}
							}
							if ((!whole & flag2) && num32 > 0)
							{
								faceCells2.SeenTex++;
							}
							if (num32 == 0 && !whole)
							{
								faceCells2.Blind.Add((num30, flag2, vector8));
							}
							else if (num33 != 0)
							{
								global::System.Numerics.Vector3 vector14 = vector9 / num33;
								global::System.Numerics.Vector3 item2 = (whole ? vector14 : (vector10 / num33));
								float num35 = (float)num33 / (float)num32;
								float num36 = (float)num32 / (float)offs.Length;
								if (!whole)
								{
									float num37 = num35 * Math.Max(MathF.Abs(vector14.X - item2.X), Math.Max(MathF.Abs(vector14.Y - item2.Y), MathF.Abs(vector14.Z - item2.Z)));
									num36 *= Math.Clamp((num37 - 6f) / 10f, 0f, 1f);
									if (num36 <= 0.01f)
									{
										continue;
									}
									if (flag2)
									{
										faceCells2.CellsIn++;
									}
									if (num34 * 2 >= num33)
									{
										faceCells2.Gone++;
									}
								}
								faceCells2.Cells.Add((num30, flag2, vector8, vector14, item2, num35, num36));
							}
						}
					}
				}
			}
			return faceCells2;
		}
		bool Swapped(int p)
		{
			if (sums.TryGetValue(p, out (int, int, int, int, int, int, float) value))
			{
				return value.Item5 * 2 >= value.Item6;
			}
			return false;
		}
		List<(int ti, bool inside, global::System.Numerics.Vector3 bg)> Texels(LodTri t, TexSpace sp)
		{
			List<(int, bool, global::System.Numerics.Vector3)> list2 = new List<(int, bool, global::System.Numerics.Vector3)>();
			int w2 = sp.W;
			int h2 = sp.H;
			global::System.Numerics.Vector2 a = t.Ta * sp.Scale + sp.Off;
			global::System.Numerics.Vector2 b = t.Tb * sp.Scale + sp.Off;
			global::System.Numerics.Vector2 c = t.Tc * sp.Scale + sp.Off;
			if (MathF.Abs((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y)) / 2f < 1E-06f)
			{
				return list2;
			}
			int num23 = (int)MathF.Floor(Math.Min(a.X, Math.Min(b.X, c.X))) - 1;
			int num24 = (int)MathF.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))) + 1;
			int num25 = (int)MathF.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))) - 1;
			int num26 = (int)MathF.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))) + 1;
			if ((double)((long)(num24 - num23) * (long)(num26 - num25)) > (double)maxWrap * (double)w2 * (double)h2)
			{
				return list2;
			}
			for (int i = num25; i < num26; i++)
			{
				for (int j = num23; j < num24; j++)
				{
					if (sp.Wrap || (j >= 0 && i >= 0 && j < w2 && i < h2))
					{
						int num27 = (j % w2 + w2) % w2;
						int num28 = (i % h2 + h2) % h2 * w2 + num27;
						global::System.Numerics.Vector2 vector6 = new global::System.Numerics.Vector2((float)j + 0.5f, (float)i + 0.5f);
						global::System.Numerics.Vector3 vector7 = Bary2(vector6, a, b, c);
						bool flag2 = vector7.X >= -0.0001f && vector7.Y >= -0.0001f && vector7.Z >= -0.0001f;
						if (flag2 || (sp.Covered[num28] <= 0 && !(global::System.Numerics.Vector2.Distance(Closest2(vector6, a, b, c).p, vector6) > 1.5f)))
						{
							int num29 = num28 * 4;
							list2.Add((num28, flag2, new global::System.Numerics.Vector3((int)sp.Px[num29 + 2], (int)sp.Px[num29 + 1], (int)sp.Px[num29])));
						}
					}
				}
			}
			return list2;
		}
		bool Whole(int p)
		{
			if (sums.TryGetValue(p, out (int, int, int, int, int, int, float) value) && value.Item4 > 0)
			{
				if (!stand.Contains(p) && (value.Item3 * 2 < value.Item2 || value.Item4 * 4 < value.Item1))
				{
					if (value.Item1 >= 16 && value.Item4 * 10 >= value.Item1 * 9)
					{
						return value.Item7 >= 0.9f * (float)value.Item6;
					}
					return false;
				}
				return true;
			}
			return false;
		}
	}

	private static int Side(int n, float k)
	{
		return Math.Max(1, (int)MathF.Ceiling((float)n * k));
	}

	private static byte[] Shrink(byte[] px, int sw, int sh, int nw, int nh, float rx, float ry)
	{
		(int, float)[][] array = Taps(nw, sw, rx);
		(int, float)[][] array2 = Taps(nh, sh, ry);
		float[] array3 = new float[nw * sh * 4];
		for (int i = 0; i < sh; i++)
		{
			for (int j = 0; j < nw; j++)
			{
				(int, float)[] array4 = array[j];
				for (int k = 0; k < array4.Length; k++)
				{
					(int, float) tuple = array4[k];
					int item = tuple.Item1;
					float item2 = tuple.Item2;
					for (int l = 0; l < 4; l++)
					{
						array3[(i * nw + j) * 4 + l] += (float)(int)px[(i * sw + item) * 4 + l] * item2;
					}
				}
			}
		}
		byte[] array5 = new byte[nw * nh * 4];
		for (int m = 0; m < nh; m++)
		{
			for (int n = 0; n < nw; n++)
			{
				for (int num = 0; num < 4; num++)
				{
					float num2 = 0f;
					(int, float)[] array4 = array2[m];
					for (int k = 0; k < array4.Length; k++)
					{
						(int, float) tuple2 = array4[k];
						int item3 = tuple2.Item1;
						float item4 = tuple2.Item2;
						num2 += array3[(item3 * nw + n) * 4 + num] * item4;
					}
					array5[(m * nw + n) * 4 + num] = (byte)Math.Clamp(MathF.Round(num2), 0f, 255f);
				}
			}
		}
		return array5;
		static (int i, float wt)[][] Taps(int num3, int src, float r)
		{
			(int, float)[][] array6 = new (int, float)[num3][];
			for (int num4 = 0; num4 < num3; num4++)
			{
				float x = (float)num4 * r;
				float num5 = (float)(num4 + 1) * r;
				List<(int, float)> list = new List<(int, float)>();
				for (int num6 = (int)MathF.Floor(x); (float)num6 < num5; num6++)
				{
					float num7 = MathF.Min(num5, num6 + 1) - MathF.Max(x, num6);
					if (num7 > 1E-06f)
					{
						list.Add((Math.Clamp(num6, 0, src - 1), num7 / r));
					}
				}
				array6[num4] = list.ToArray();
			}
			return array6;
		}
	}

	private static void ExtendEdges(byte[] px, int W, int x0, int y0, int cw, int ch, Func<int, int, bool> inside)
	{
		bool[] array = new bool[cw * ch];
		Queue<int> queue = new Queue<int>();
		for (int i = 0; i < ch; i++)
		{
			for (int j = 0; j < cw; j++)
			{
				if (inside(j, i))
				{
					array[i * cw + j] = true;
					queue.Enqueue(i * cw + j);
				}
			}
		}
		if (queue.Count == 0)
		{
			return;
		}
		while (queue.Count > 0)
		{
			int num = queue.Dequeue();
			int num2 = num % cw;
			int num3 = num / cw;
			int srcOffset = ((y0 + num3) * W + x0 + num2) * 4;
			(int, int)[] array2 = new (int, int)[4]
			{
				(1, 0),
				(-1, 0),
				(0, 1),
				(0, -1)
			};
			for (int k = 0; k < array2.Length; k++)
			{
				(int, int) tuple = array2[k];
				int item = tuple.Item1;
				int item2 = tuple.Item2;
				int num4 = num2 + item;
				int num5 = num3 + item2;
				if (num4 >= 0 && num5 >= 0 && num4 < cw && num5 < ch && !array[num5 * cw + num4])
				{
					array[num5 * cw + num4] = true;
					Buffer.BlockCopy(px, srcOffset, px, ((y0 + num5) * W + x0 + num4) * 4, 4);
					queue.Enqueue(num5 * cw + num4);
				}
			}
		}
	}

	internal static ((int x, int y)[] at, int height) Skyline(IReadOnlyList<(int w, int h)> rects, int W)
	{
		(int, int)[] array = new (int, int)[rects.Count];
		List<(int, int, int)> list = new List<(int, int, int)> { (0, 0, W) };
		int num = 0;
		foreach (int item5 in from i in Enumerable.Range(0, rects.Count)
			orderby rects[i].h descending, rects[i].w descending
			select i)
		{
			(int w, int h) tuple = rects[item5];
			int item = tuple.w;
			int item2 = tuple.h;
			int num2 = int.MaxValue;
			int num3 = 0;
			int num4 = -1;
			for (int num5 = 0; num5 < list.Count; num5++)
			{
				int item3 = list[num5].Item1;
				if (item3 + item > W)
				{
					break;
				}
				int num6 = 0;
				int num7 = 0;
				for (int num8 = num5; num8 < list.Count; num8++)
				{
					if (num7 >= item)
					{
						break;
					}
					num6 = Math.Max(num6, list[num8].Item2);
					num7 = list[num8].Item1 + list[num8].Item3 - item3;
				}
				if (num6 < num2)
				{
					num2 = num6;
					num3 = item3;
					num4 = num5;
				}
			}
			if (num4 < 0)
			{
				throw new InvalidDataException("кусок шире атласа");
			}
			array[item5] = (num3, num2);
			num = Math.Max(num, num2 + item2);
			List<(int, int, int)> list2 = new List<(int, int, int)>();
			int num9 = num3 + item;
			foreach (var item6 in list)
			{
				int item4 = item6.Item1;
				int num10 = item6.Item1 + item6.Item3;
				if (num10 <= num3 || item4 >= num9)
				{
					list2.Add(item6);
					continue;
				}
				if (item4 < num3)
				{
					list2.Add((item4, item6.Item2, num3 - item4));
				}
				if (num10 > num9)
				{
					list2.Add((num9, item6.Item2, num10 - num9));
				}
			}
			list2.Add((num3, num2 + item2, item));
			list2.Sort(((int x, int y, int w) a, (int x, int y, int w) b) => a.x.CompareTo(b.x));
			list.Clear();
			foreach (var item7 in list2)
			{
				if (list.Count > 0)
				{
					if (list[list.Count - 1].Item2 == item7.Item2)
					{
						if (list[list.Count - 1].Item1 + list[list.Count - 1].Item3 == item7.Item1)
						{
							list[list.Count - 1] = (list[list.Count - 1].Item1, item7.Item2, list[list.Count - 1].Item3 + item7.Item3);
							continue;
						}
					}
				}
				list.Add(item7);
			}
		}
		return (at: array, height: num);
	}

	private static (byte b, byte g, byte r, byte a) Bilinear(byte[] px, int w, int h, global::System.Numerics.Vector2 uv)
	{
		float num = uv.X * (float)w - 0.5f;
		float num2 = uv.Y * (float)h - 0.5f;
		int ix = (int)MathF.Floor(num);
		int iy = (int)MathF.Floor(num2);
		float ax = num - (float)ix;
		float ay = num2 - (float)iy;
		return (b: C(0), g: C(1), r: C(2), a: C(3));
		byte C(int c)
		{
			return (byte)Math.Clamp(MathF.Round((P(ix, iy) * (1f - ax) + P(ix + 1, iy) * ax) * (1f - ay) + (P(ix, iy + 1) * (1f - ax) + P(ix + 1, iy + 1) * ax) * ay), 0f, 255f);
			float P(int xx, int yy)
			{
				return (int)px[(Math.Clamp(yy, 0, h - 1) * w + Math.Clamp(xx, 0, w - 1)) * 4 + c];
			}
		}
	}

	private static float TypicalTexel(List<LodTri> tris, int w, int h)
	{
		List<(float, float)> list = new List<(float, float)>();
		foreach (LodTri tri in tris)
		{
			global::System.Numerics.Vector2 vector = tri.Ta * new global::System.Numerics.Vector2(w, h);
			global::System.Numerics.Vector2 vector2 = tri.Tb * new global::System.Numerics.Vector2(w, h);
			global::System.Numerics.Vector2 vector3 = tri.Tc * new global::System.Numerics.Vector2(w, h);
			float num = MathF.Abs((vector2.X - vector.X) * (vector3.Y - vector.Y) - (vector3.X - vector.X) * (vector2.Y - vector.Y)) / 2f;
			float num2 = global::System.Numerics.Vector3.Cross(tri.B - tri.A, tri.C - tri.A).Length() / 2f;
			if (!(num < 1E-06f) && !(num2 < 1E-06f))
			{
				list.Add((MathF.Sqrt(num2 / num), num2));
			}
		}
		if (list.Count == 0)
		{
			return 1f;
		}
		list.Sort(((float texel, float area) a, (float texel, float area) b) => a.texel.CompareTo(b.texel));
		float num3 = list.Sum(((float texel, float area) x) => x.area) / 2f;
		float num4 = 0f;
		foreach (var item3 in list)
		{
			float item = item3.Item1;
			float item2 = item3.Item2;
			num4 += item2;
			if (num4 >= num3)
			{
				return item;
			}
		}
		return list[list.Count - 1].Item1;
	}

	private static (float lx, float ly) TexelAxes(LodTri t, int w, int h)
	{
		global::System.Numerics.Vector2 vector = t.Ta * new global::System.Numerics.Vector2(w, h);
		global::System.Numerics.Vector2 vector2 = t.Tb * new global::System.Numerics.Vector2(w, h);
		global::System.Numerics.Vector2 vector3 = t.Tc * new global::System.Numerics.Vector2(w, h);
		global::System.Numerics.Vector2 vector4 = vector2 - vector;
		global::System.Numerics.Vector2 vector5 = vector3 - vector;
		float num = vector4.X * vector5.Y - vector5.X * vector4.Y;
		if (MathF.Abs(num) < 1E-09f)
		{
			return (lx: 0f, ly: 0f);
		}
		global::System.Numerics.Vector3 vector6 = t.B - t.A;
		global::System.Numerics.Vector3 vector7 = t.C - t.A;
		global::System.Numerics.Vector3 vector8 = (vector6 * vector5.Y - vector7 * vector4.Y) / num;
		global::System.Numerics.Vector3 vector9 = (vector7 * vector4.X - vector6 * vector5.X) / num;
		return (lx: vector8.Length(), ly: vector9.Length());
	}

	private static void SplitOff(List<LodTri> tris, int[] panel, (int ti, bool inside, global::System.Numerics.Vector3 d, float wgt)[]?[] contrib, float[] dens, int w, int h, int[] covered, float[] coverW, float[] hitsW, Func<int, global::System.Numerics.Vector3?> final, Action<int, int> add, List<SplitPanel> own, bool[] solo, bool wrap = false, int[]? ownCovered = null, float[]? ownCoverW = null)
	{
		Dictionary<int, List<int>> members = new Dictionary<int, List<int>>();
		for (int i = 0; i < tris.Count; i++)
		{
			if (contrib[i] != null)
			{
				if (!members.TryGetValue(panel[i], out List<int> value))
				{
					value = (members[panel[i]] = new List<int>());
				}
				value.Add(i);
			}
		}
		Dictionary<int, List<int>> all = new Dictionary<int, List<int>>();
		for (int j = 0; j < tris.Count; j++)
		{
			if (members.ContainsKey(panel[j]))
			{
				if (!all.TryGetValue(panel[j], out List<int> value2))
				{
					value2 = (all[panel[j]] = new List<int>());
				}
				value2.Add(j);
			}
		}
		List<int> source = members.Keys.Where((int p) => all[p].All((int index) => solo[tris[index].Ref] && tris[index].Geo >= 0) && (all[p].All((int index) => InUnit(tris[index].Ta) && InUnit(tris[index].Tb) && InUnit(tris[index].Tc)) || (wrap && OneAtlas(all[p])))).ToList();
		Dictionary<int, Dictionary<int, (global::System.Numerics.Vector3 acc, float wsum, int parts, float dens)>> owns = source.ToDictionary((int p) => p, Own);
		foreach (int item5 in (from p in source
			select (p: p, d: Dispute(p)) into x
			where Disputed(x.d)
			orderby x.d.n descending
			select x.p).ToList())
		{
			if (!Disputed(Dispute(item5)))
			{
				continue;
			}
			SplitPanel splitPanel = new SplitPanel();
			foreach (int item6 in all[item5])
			{
				splitPanel.Tris.Add(tris[item6]);
				splitPanel.Faces.Add(item6);
				if (contrib[item6] != null)
				{
					add(item6, -1);
				}
				LodTri lodTri = tris[item6];
				float worldArea = global::System.Numerics.Vector3.Cross(lodTri.B - lodTri.A, lodTri.C - lodTri.A).Length() / 2f;
				float texArea = MathF.Abs((lodTri.Tb.X - lodTri.Ta.X) * (float)w * (lodTri.Tc.Y - lodTri.Ta.Y) * (float)h - (lodTri.Tc.X - lodTri.Ta.X) * (float)w * (lodTri.Tb.Y - lodTri.Ta.Y) * (float)h) / 2f;
				Cover(covered, w, h, lodTri.Ta, lodTri.Tb, lodTri.Tc, coverW, TexelArea(worldArea, texArea), -1);
				if (ownCovered != null)
				{
					Cover(ownCovered, w, h, lodTri.Ta, lodTri.Tb, lodTri.Tc, ownCoverW, TexelArea(worldArea, texArea), -1);
				}
			}
			own.Add(splitPanel);
		}
		(int n, int total) Dispute(int p)
		{
			Dictionary<int, (global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int)> dictionary = new Dictionary<int, (global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int)>();
			int key;
			foreach (KeyValuePair<int, (global::System.Numerics.Vector3, float, int, float)> item7 in owns[p])
			{
				item7.Deconstruct(out key, out var value3);
				int num = key;
				(global::System.Numerics.Vector3, float, int, float) s = value3;
				if (!(s.Item4 <= 0f) && !(s.Item2 <= 0.5f * (float)s.Item3))
				{
					int key2 = num / w / 8 * ((w + 7) / 8) + num % w / 8;
					(global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int) valueOrDefault = dictionary.GetValueOrDefault(key2);
					dictionary[key2] = (valueOrDefault.Item1 + Mean(s), valueOrDefault.Item2 + (final(num) ?? global::System.Numerics.Vector3.Zero), valueOrDefault.Item3 + (float)((covered[num] > 0 && coverW[num] - hitsW[num] > 0.25f * coverW[num]) ? 1 : 0), valueOrDefault.Item4 + 1);
				}
			}
			int num2 = 0;
			int num3 = 0;
			foreach (KeyValuePair<int, (global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int)> item8 in dictionary)
			{
				item8.Deconstruct(out key, out var value4);
				(global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int) tuple = value4;
				global::System.Numerics.Vector3 vector = tuple.Item1 / tuple.Item4;
				if (!(Max(vector) <= 24f))
				{
					num3 += tuple.Item4;
					if (Max(tuple.Item2 / tuple.Item4 - vector) > 24f || tuple.Item3 * 2f > (float)tuple.Item4)
					{
						num2 += tuple.Item4;
					}
				}
			}
			return (n: num2, total: num3);
		}
		static bool Disputed((int n, int total) d)
		{
			if (d.n >= 64)
			{
				return d.n * 10 >= d.total;
			}
			return false;
		}
		static bool InUnit(global::System.Numerics.Vector2 uv)
		{
			if (uv.X >= -0.001f && uv.X <= 1.001f && uv.Y >= -0.001f)
			{
				return uv.Y <= 1.001f;
			}
			return false;
		}
		static float Max(global::System.Numerics.Vector3 v)
		{
			return Math.Max(Math.Abs(v.X), Math.Max(Math.Abs(v.Y), Math.Abs(v.Z)));
		}
		static global::System.Numerics.Vector3 Mean((global::System.Numerics.Vector3 acc, float wsum, int parts, float dens) s)
		{
			return s.acc / s.wsum * Math.Min(1f, s.wsum / (float)Math.Max(1, s.parts));
		}
		bool OneAtlas(List<int> l)
		{
			List<global::System.Numerics.Vector2> source2 = l.SelectMany((int index) => new global::System.Numerics.Vector2[3]
			{
				tris[index].Ta,
				tris[index].Tb,
				tris[index].Tc
			}).ToList();
			if (source2.Max((global::System.Numerics.Vector2 u) => u.X) - source2.Min((global::System.Numerics.Vector2 u) => u.X) <= 1f)
			{
				return source2.Max((global::System.Numerics.Vector2 u) => u.Y) - source2.Min((global::System.Numerics.Vector2 u) => u.Y) <= 1f;
			}
			return false;
		}
		Dictionary<int, (global::System.Numerics.Vector3 acc, float wsum, int parts, float dens)> Own(int p)
		{
			Dictionary<int, (global::System.Numerics.Vector3, float, int, float)> dictionary = new Dictionary<int, (global::System.Numerics.Vector3, float, int, float)>();
			foreach (int item9 in members[p])
			{
				(int, bool, global::System.Numerics.Vector3, float)[] array = contrib[item9];
				for (int k = 0; k < array.Length; k++)
				{
					(int, bool, global::System.Numerics.Vector3, float) tuple = array[k];
					int item = tuple.Item1;
					bool item2 = tuple.Item2;
					global::System.Numerics.Vector3 item3 = tuple.Item3;
					float item4 = tuple.Item4;
					(global::System.Numerics.Vector3, float, int, float) valueOrDefault = dictionary.GetValueOrDefault(item);
					dictionary[item] = (valueOrDefault.Item1 + item3 * item4, valueOrDefault.Item2 + item4, valueOrDefault.Item3 + 1, valueOrDefault.Item4 + (item2 ? dens[item9] : 0f));
				}
			}
			return dictionary;
		}
	}

	private static FaceMap?[] Borrow(List<LodTri> tris, FaceCells?[] faces, int[] panel, Func<int, bool> swapped)
	{
		FaceMap?[] res = new FaceMap?[tris.Count];
		List<int> list = new List<int>();
		for (int i = 0; i < tris.Count; i++)
		{
			FaceCells faceCells = faces[i];
			if (faceCells != null && faceCells.Count == 0 && faceCells.SeenTex == 0)
			{
				list.Add(i);
			}
		}
		if (list.Count == 0)
		{
			return res;
		}
		Dictionary<(int, int, int), List<int>> dictionary = new Dictionary<(int, int, int), List<int>>();
		for (int j = 0; j < tris.Count; j++)
		{
			global::System.Numerics.Vector3[] array = new global::System.Numerics.Vector3[3]
			{
				tris[j].A,
				tris[j].B,
				tris[j].C
			};
			for (int k = 0; k < array.Length; k++)
			{
				(int, int, int) key = Key(array[k]);
				if (!dictionary.TryGetValue(key, out var value))
				{
					value = (dictionary[key] = new List<int>());
				}
				value.Add(j);
			}
		}
		for (int l = 0; l < 3; l++)
		{
			List<(int, FaceMap)> list3 = new List<(int, FaceMap)>();
			foreach (int item in list)
			{
				if (res[item].HasValue)
				{
					continue;
				}
				LodTri lodTri = tris[item];
				Dictionary<int, int> dictionary2 = new Dictionary<int, int>();
				global::System.Numerics.Vector3[] array = new global::System.Numerics.Vector3[3] { lodTri.A, lodTri.B, lodTri.C };
				int k;
				for (k = 0; k < array.Length; k++)
				{
					global::System.Numerics.Vector3 p = array[k];
					foreach (int item2 in dictionary[Key(p)])
					{
						if (item2 != item && tris[item2].Ref == lodTri.Ref)
						{
							dictionary2[item2] = dictionary2.GetValueOrDefault(item2) + 1;
						}
					}
				}
				int num = -1;
				int num2 = -1;
				foreach (KeyValuePair<int, int> item3 in dictionary2)
				{
					item3.Deconstruct(out k, out var value2);
					int num3 = k;
					if (value2 >= 2 && Wall(tris[num3].N) == Wall(lodTri.N) && Lend(num3).HasValue)
					{
						int num4 = faces[num3]?.Count ?? 0;
						if (num4 > num2)
						{
							num = num3;
							num2 = num4;
						}
					}
				}
				if (num >= 0)
				{
					list3.Add((item, Lend(num).Value));
				}
			}
			if (list3.Count == 0)
			{
				break;
			}
			foreach (var (num5, value3) in list3)
			{
				res[num5] = value3;
			}
		}
		return res;
		static (int, int, int) Key(global::System.Numerics.Vector3 vector)
		{
			return ((int)MathF.Round(vector.X * 100f), (int)MathF.Round(vector.Y * 100f), (int)MathF.Round(vector.Z * 100f));
		}
		FaceMap? Lend(int num6)
		{
			FaceMap? result = res[num6];
			if (!result.HasValue)
			{
				FaceCells faceCells2 = faces[num6];
				if (faceCells2 == null || faceCells2.Count < 8 || !(faceCells2.Map.Replace < 0.5f) || swapped(panel[num6]))
				{
					return null;
				}
				return faceCells2.Map;
			}
			return result;
		}
		static bool Wall(global::System.Numerics.Vector3 n)
		{
			return MathF.Abs(n.Z) < 0.7f;
		}
	}

	internal static void ResolvePanels(int[] owner, global::System.Numerics.Vector3[] acc, float[] wsum, int[] parts, float[] ownScore, Dictionary<(int ti, int panel), PanelSum> other, Func<int, int, bool> samePicture)
	{
		List<(int, List<(int, PanelSum)>)> list = new List<(int, List<(int, PanelSum)>)>();
		Dictionary<(int, int), (int, int)> dictionary = new Dictionary<(int, int), (int, int)>();
		List<int> list2 = new List<int>();
		foreach (IGrouping<int, KeyValuePair<(int, int), PanelSum>> item10 in from kv in other
			group kv by kv.Key.ti)
		{
			int key = item10.Key;
			List<(int, PanelSum)> list3 = new List<(int, PanelSum)> { (owner[key], new PanelSum(acc[key], wsum[key], parts[key], ownScore[key])) };
			list3.AddRange(item10.Select((KeyValuePair<(int ti, int panel), PanelSum> kv) => (panel: kv.Key.panel, Value: kv.Value)));
			list.Add((key, list3));
			list2.Clear();
			for (int num = 0; num < list3.Count; num++)
			{
				if (list3[num].Item2.W > 0f)
				{
					list2.Add(num);
				}
			}
			for (int num2 = 0; num2 < list2.Count; num2++)
			{
				for (int num3 = num2 + 1; num3 < list2.Count; num3++)
				{
					int index = list2[num2];
					int index2 = list2[num3];
					if (samePicture(list3[index].Item1, list3[index2].Item1))
					{
						(int, int) key2 = Pair(list3[index].Item1, list3[index2].Item1);
						(int, int) valueOrDefault = dictionary.GetValueOrDefault(key2);
						dictionary[key2] = (valueOrDefault.Item1 + 1, valueOrDefault.Item2 + (Differ(list3[index].Item2, list3[index2].Item2) ? 1 : 0));
					}
				}
			}
		}
		HashSet<(int, int)> hashSet = dictionary.Where((KeyValuePair<(int, int), (int shared, int conflict)> kv) => kv.Value.shared >= 64 && kv.Value.conflict * 2 >= kv.Value.shared).Select((KeyValuePair<(int, int), (int shared, int conflict)> kv) => kv.Key).ToHashSet();
		Dictionary<int, float> score = new Dictionary<int, float>();
		List<(int, List<(int, PanelSum)>, List<PanelSum>)> list4 = new List<(int, List<(int, PanelSum)>, List<PanelSum>)>();
		HashSet<int> hashSet2 = new HashSet<int>();
		foreach (var (item, item2) in hashSet)
		{
			hashSet2.Add(item);
			hashSet2.Add(item2);
		}
		List<(int, PanelSum)> list5 = new List<(int, PanelSum)>();
		foreach (var item11 in list)
		{
			int item3 = item11.Item1;
			List<(int, PanelSum)> item4 = item11.Item2;
			List<(int, PanelSum)> list6 = new List<(int, PanelSum)>();
			if (hashSet.Count > 0)
			{
				list5.Clear();
				foreach (var item12 in item4)
				{
					if (item12.Item2.W > 0f && hashSet2.Contains(item12.Item1))
					{
						list5.Add(item12);
					}
				}
				if (list5.Count > 1)
				{
					foreach (var item13 in list5)
					{
						foreach (var item14 in list5)
						{
							if (item14.Item1 != item13.Item1 && hashSet.Contains(Pair(item13.Item1, item14.Item1)) && Differ(item13.Item2, item14.Item2))
							{
								list6.Add(item13);
								break;
							}
						}
					}
				}
			}
			if (list6.Count == 0)
			{
				foreach (var item15 in item4.Skip(1))
				{
					PanelSum item5 = item15.Item2;
					acc[item3] += item5.Acc;
					wsum[item3] += item5.W;
					parts[item3] += item5.Parts;
				}
				continue;
			}
			foreach (var (key3, panelSum) in list6)
			{
				score[key3] = score.GetValueOrDefault(key3) + panelSum.Score;
			}
			HashSet<int> rivalSet = list6.Select(((int panel, PanelSum s) r) => r.panel).ToHashSet();
			list4.Add((item3, list6, item4.Where(((int panel, PanelSum s) c) => !rivalSet.Contains(c.panel)).Select(((int panel, PanelSum s) c) => c.s).ToList()));
		}
		foreach (var item16 in list4)
		{
			int item6 = item16.Item1;
			List<(int, PanelSum)> item7 = item16.Item2;
			List<PanelSum> item8 = item16.Item3;
			PanelSum item9 = item7.OrderByDescending(((int panel, PanelSum s) c) => score[c.panel]).ThenBy(((int panel, PanelSum s) c) => c.panel).First()
				.Item2;
			acc[item6] = item9.Acc;
			wsum[item6] = item9.W;
			parts[item6] = item9.Parts;
			foreach (PanelSum item17 in item8)
			{
				acc[item6] += item17.Acc;
				wsum[item6] += item17.W;
				parts[item6] += item17.Parts;
			}
		}
		static bool Differ(PanelSum a, PanelSum b)
		{
			global::System.Numerics.Vector3 vector = Mean(a) - Mean(b);
			return Math.Max(MathF.Abs(vector.X), Math.Max(MathF.Abs(vector.Y), MathF.Abs(vector.Z))) > 20f;
		}
		static global::System.Numerics.Vector3 Mean(PanelSum s)
		{
			return s.Acc / s.W;
		}
		static (int, int) Pair(int a, int b)
		{
			if (a >= b)
			{
				return (b, a);
			}
			return (a, b);
		}
	}

	private static (global::System.Numerics.Vector4[] box, global::System.Numerics.Vector3[] dir) PanelFrames(List<LodTri> tris, int[] panel)
	{
		global::System.Numerics.Vector4[] array = new global::System.Numerics.Vector4[tris.Count];
		bool[] array2 = new bool[tris.Count];
		global::System.Numerics.Vector3[] array3 = new global::System.Numerics.Vector3[tris.Count];
		for (int i = 0; i < tris.Count; i++)
		{
			LodTri lodTri = tris[i];
			int num = panel[i];
			global::System.Numerics.Vector2 vector = global::System.Numerics.Vector2.Min(lodTri.Ta, global::System.Numerics.Vector2.Min(lodTri.Tb, lodTri.Tc));
			global::System.Numerics.Vector2 vector2 = global::System.Numerics.Vector2.Max(lodTri.Ta, global::System.Numerics.Vector2.Max(lodTri.Tb, lodTri.Tc));
			global::System.Numerics.Vector4 vector3 = array[num];
			array[num] = (array2[num] ? new global::System.Numerics.Vector4(MathF.Min(vector3.X, vector.X), MathF.Min(vector3.Y, vector.Y), MathF.Max(vector3.Z, vector2.X), MathF.Max(vector3.W, vector2.Y)) : new global::System.Numerics.Vector4(vector.X, vector.Y, vector2.X, vector2.Y));
			array2[num] = true;
			array3[num] += lodTri.N;
		}
		for (int j = 0; j < tris.Count; j++)
		{
			array3[j] = ((array2[j] && array3[j].LengthSquared() > 0f) ? global::System.Numerics.Vector3.Normalize(array3[j]) : global::System.Numerics.Vector3.Zero);
		}
		return (box: array, dir: array3);
	}

	internal static bool SameArea(global::System.Numerics.Vector4 a, global::System.Numerics.Vector4 b)
	{
		float num = MathF.Min(a.Z, b.Z) - MathF.Max(a.X, b.X);
		float num2 = MathF.Min(a.W, b.W) - MathF.Max(a.Y, b.Y);
		if (num <= 0f || num2 <= 0f)
		{
			return false;
		}
		float num3 = num * num2;
		float num4 = (a.Z - a.X) * (a.W - a.Y);
		float num5 = (b.Z - b.X) * (b.W - b.Y);
		return num3 >= 0.8f * (num4 + num5 - num3);
	}

	private static int[] Panels(List<LodTri> tris)
	{
		int[] parent = new int[tris.Count];
		for (int i = 0; i < parent.Length; i++)
		{
			parent[i] = i;
		}
		Dictionary<(int, (long, long, long, long, long), (long, long, long, long, long)), int> dictionary = new Dictionary<(int, (long, long, long, long, long), (long, long, long, long, long)), int>();
		for (int j = 0; j < tris.Count; j++)
		{
			LodTri lodTri = tris[j];
			(long, long, long, long, long)[] array = new (long, long, long, long, long)[3]
			{
				Key(lodTri.A, lodTri.Ta),
				Key(lodTri.B, lodTri.Tb),
				Key(lodTri.C, lodTri.Tc)
			};
			for (int k = 0; k < 3; k++)
			{
				(long, long, long, long, long) tuple = array[k];
				(long, long, long, long, long) tuple2 = array[(k + 1) % 3];
				(long, long, long, long, long) tuple3 = tuple;
				(int, (long, long, long, long, long), (long, long, long, long, long)) key = ((tuple3.CompareTo(tuple2) <= 0) ? (lodTri.Ref, tuple3, tuple2) : (lodTri.Ref, tuple2, tuple3));
				if (!dictionary.TryGetValue(key, out var value))
				{
					dictionary[key] = j;
				}
				else if (!(global::System.Numerics.Vector3.Dot(tris[value].N, lodTri.N) < 0.98f))
				{
					int num = Find(j);
					int num2 = Find(value);
					if (num != num2)
					{
						parent[num] = num2;
					}
				}
			}
		}
		int[] array2 = new int[tris.Count];
		for (int l = 0; l < array2.Length; l++)
		{
			array2[l] = Find(l);
		}
		return array2;
		int Find(int num3)
		{
			while (parent[num3] != num3)
			{
				num3 = (parent[num3] = parent[parent[num3]]);
			}
			return num3;
		}
		static (long, long, long, long, long) Key(global::System.Numerics.Vector3 p, global::System.Numerics.Vector2 uv)
		{
			return ((long)MathF.Round(p.X * 1000f), (long)MathF.Round(p.Y * 1000f), (long)MathF.Round(p.Z * 1000f), (long)MathF.Round(uv.X * 65536f), (long)MathF.Round(uv.Y * 65536f));
		}
	}

	private static List<(string ydd, uint hash, Texture tex)> BakeTiled(List<TileTri> tris, HdSet hd, bool[][] accept, Dictionary<(string src, string tn), Texture> texOf, Dictionary<(string src, string tn), (byte[] px, Texture meta)> original, ArenaBuilder.Report rep, Action<string>? log)
	{
		List<(string, uint, Texture)> list = new List<(string, uint, Texture)>();
		global::System.Numerics.Vector3 bg = new global::System.Numerics.Vector3(128f);
		foreach (IGrouping<(string, uint, (string, string)), TileTri> item3 in from t in tris
			group t by (Ydd: t.Ydd, Hash: t.Hash, Key: t.Key))
		{
			List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list2 = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
			int num = 0;
			foreach (TileTri item4 in item3)
			{
				LodTri tri = item4.Tri;
				HdSet.View view = new HdSet.View(hd, tri.N, accept[tri.Ref]);
				float num2 = global::System.Numerics.Vector3.Cross(tri.B - tri.A, tri.C - tri.A).Length() / 2f;
				int num3 = Math.Clamp((int)MathF.Sqrt(num2 / 2f), 1, 6);
				float step = Math.Clamp(MathF.Sqrt(num2) / (float)(num3 + 1), 0.1f, 2f);
				for (int num4 = 0; num4 < num3; num4++)
				{
					for (int num5 = 0; num5 < num3; num5++)
					{
						float num6 = ((float)num4 + 0.5f) / (float)num3;
						float num7 = ((float)num5 + 0.5f) / (float)num3;
						if (num6 + num7 > 1f)
						{
							num6 = 1f - num6;
							num7 = 1f - num7;
						}
						hd.Query(tri.A + (tri.B - tri.A) * num6 + (tri.C - tri.A) * num7, tri.N, view);
						if (view.Hits.Count == 0)
						{
							continue;
						}
						num++;
						if (hd.Differs(view.Hits))
						{
							global::System.Numerics.Vector3 item = hd.Composite(view.Hits, 2, step, bg, out var cover);
							if (!(cover < 0.05f))
							{
								list2.Add((item, hd.Composite(view.Hits, 1, step, bg)));
							}
						}
					}
				}
			}
			bool flag = (item3.Any((TileTri t) => t.Overlap) ? (list2.Count * 5 < num * 2) : (list2.Count * 2 < num));
			if (((list2.Count < 8) | flag) || !original.TryGetValue(item3.Key.Item3, out (byte[], Texture) value))
			{
				if (list2.Count > 0)
				{
					log?.Invoke($"lod: {item3.Key.Item1} 0x{item3.Key.Item2:X8} плитка {item3.Key.Item3.Item2} - правку видят {list2.Count} отсчётов из {num}, не перекрашивается");
				}
				continue;
			}
			FaceMap faceMap = FaceMap.Fit(list2);
			if (faceMap.Replace > 0.5f && !faceMap.Flat)
			{
				faceMap = FaceMap.Means(list2);
			}
			Texture item2 = value.Item2;
			byte[] array = (byte[])value.Item1.Clone();
			for (int num8 = 0; num8 + 3 < array.Length; num8 += 4)
			{
				global::System.Numerics.Vector3 vector = faceMap.Map(new global::System.Numerics.Vector3((int)array[num8 + 2], (int)array[num8 + 1], (int)array[num8]));
				array[num8 + 2] = (byte)Math.Clamp(MathF.Round(vector.X), 0f, 255f);
				array[num8 + 1] = (byte)Math.Clamp(MathF.Round(vector.Y), 0f, 255f);
				array[num8] = (byte)Math.Clamp(MathF.Round(vector.Z), 0f, 255f);
			}
			Texture texture = CopyMeta(item2);
			try
			{
				ArenaBuilder.Encode(texture, array, item2.Width, item2.Height);
			}
			catch (Exception ex)
			{
				rep.Warnings.Add("lod: " + item2.Name + " - " + ex.Message);
				continue;
			}
			list.Add((item3.Key.Item1, item3.Key.Item2, texture));
			log?.Invoke($"lod: {item3.Key.Item1} 0x{item3.Key.Item2:X8} плитка {item2.Name} - отсчётов с правкой {list2.Count} из {num}");
		}
		return list;
	}

	private static Texture CopyMeta(Texture src)
	{
		return new Texture
		{
			Name = src.Name,
			NameHash = src.NameHash,
			UsageData = src.UsageData,
			ExtraFlags = src.ExtraFlags,
			Unknown_32h = src.Unknown_32h,
			Width = src.Width,
			Height = src.Height,
			Depth = 1,
			Format = src.Format,
			Levels = src.Levels,
			Stride = src.Stride
		};
	}

	private static int BakePalettes(List<PalTri> tris, HdSet hd, bool[][] accept, Func<string, uint, Drawable?> drawable, Func<Drawable, string, string, Texture?> palTex, Action<string, uint, Texture> embed, ArenaBuilder.Report rep, Action<string>? log)
	{
		if (tris.Count == 0)
		{
			return 0;
		}
		global::System.Numerics.Vector3 bg = new global::System.Numerics.Vector3(128f);
		Dictionary<(string, uint, string, string), Dictionary<int, (global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int)>> dictionary = new Dictionary<(string, uint, string, string), Dictionary<int, (global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int)>>();
		(global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int) value3;
		int i;
		foreach (PalTri tri2 in tris)
		{
			LodTri tri = tri2.Tri;
			if (!hd.AnyChanged(global::System.Numerics.Vector3.Min(tri.A, global::System.Numerics.Vector3.Min(tri.B, tri.C)), global::System.Numerics.Vector3.Max(tri.A, global::System.Numerics.Vector3.Max(tri.B, tri.C))))
			{
				continue;
			}
			HdSet.View view = new HdSet.View(hd, tri.N, accept[tri.Ref]);
			float step = Math.Clamp(MathF.Sqrt(global::System.Numerics.Vector3.Cross(tri.B - tri.A, tri.C - tri.A).Length() / 2f) / 2f, 0.05f, 1f);
			(string, uint, string, string) key = (tri2.Ydd, tri2.Hash, tri2.Pal, tri2.Txd);
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = (dictionary[key] = new Dictionary<int, (global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int)>());
			}
			(global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int) tuple;
			if (!value.TryGetValue(tri2.Col, out var value2))
			{
				value3 = default;
				tuple = value3;
			}
			else
			{
				tuple = value2;
			}
			(global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int) value4 = tuple;
			global::System.Numerics.Vector3[] propSamples = PropSamples;
			for (i = 0; i < propSamples.Length; i++)
			{
				global::System.Numerics.Vector3 vector = propSamples[i];
				hd.Query(tri.A * vector.X + tri.B * vector.Y + tri.C * vector.Z, tri.N, view);
				if (view.Hits.Count == 0)
				{
					continue;
				}
				value4.Item4++;
				if (!hd.Differs(view.Hits))
				{
					continue;
				}
				global::System.Numerics.Vector3 vector2 = hd.Composite(view.Hits, 2, step, bg, out var cover);
				if (!(cover < 0.05f))
				{
					global::System.Numerics.Vector3 vector3 = hd.Composite(view.Hits, 1, step, bg);
					float num = Math.Clamp((Math.Max(MathF.Abs(vector2.X - vector3.X), Math.Max(MathF.Abs(vector2.Y - vector3.Y), MathF.Abs(vector2.Z - vector3.Z))) - 6f) / 10f, 0f, 1f);
					if (!(num <= 0f))
					{
						value4.Item1 += vector2 * num;
						value4.Item2 += vector3 * num;
						value4.Item3 += num;
					}
				}
			}
			value[tri2.Col] = value4;
		}
		int num2 = 0;
		foreach (var (tuple3, source) in dictionary)
		{
			string item = tuple3.Item1;
			uint item2 = tuple3.Item2;
			string item3 = tuple3.Item3;
			string item4 = tuple3.Item4;
			List<KeyValuePair<int, (global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int)>> list = source.Where((KeyValuePair<int, (global::System.Numerics.Vector3 e, global::System.Numerics.Vector3 o, float changed, int all)> kv) => kv.Value.all > 0 && kv.Value.changed / (float)kv.Value.all > 0.02f).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			Drawable drawable2 = drawable(item, item2);
			Texture texture = ((drawable2 == null) ? null : palTex(drawable2, item4, item3));
			if (texture == null)
			{
				rep.Warnings.Add($"lod: {item} 0x{item2:X8} - нет палитры {item3}");
				continue;
			}
			byte[] array;
			try
			{
				array = (byte[])ArenaBuilder.Pixels(texture).Clone();
			}
			catch (Exception ex)
			{
				rep.Warnings.Add("lod: " + item3 + " не читается - " + ex.Message);
				continue;
			}
			int width = texture.Width;
			int height = texture.Height;
			foreach (KeyValuePair<int, (global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int)> item5 in list)
			{
				item5.Deconstruct(out i, out value3);
				int num3 = i;
				(global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, int) tuple4 = value3;
				if (num3 >= 0 && num3 < width)
				{
					float f = Math.Clamp(tuple4.Item3 / (float)tuple4.Item4, 0f, 1f);
					global::System.Numerics.Vector3 e = tuple4.Item1 / tuple4.Item3;
					global::System.Numerics.Vector3 o = tuple4.Item2 / tuple4.Item3;
					for (int num4 = 0; num4 < height; num4++)
					{
						int num5 = (num4 * width + num3) * 4;
						global::System.Numerics.Vector3 vector4 = PaletteRecolor(new global::System.Numerics.Vector3((int)array[num5 + 2], (int)array[num5 + 1], (int)array[num5]), e, o, f);
						array[num5 + 2] = (byte)Math.Clamp(MathF.Round(vector4.X), 0f, 255f);
						array[num5 + 1] = (byte)Math.Clamp(MathF.Round(vector4.Y), 0f, 255f);
						array[num5] = (byte)Math.Clamp(MathF.Round(vector4.Z), 0f, 255f);
					}
				}
			}
			Texture texture2 = new Texture
			{
				Name = texture.Name,
				NameHash = texture.NameHash,
				UsageData = texture.UsageData,
				ExtraFlags = texture.ExtraFlags,
				Unknown_32h = texture.Unknown_32h,
				Width = texture.Width,
				Height = texture.Height,
				Depth = 1,
				Format = texture.Format,
				Levels = texture.Levels,
				Stride = texture.Stride
			};
			try
			{
				ArenaBuilder.Encode(texture2, array, width, height, forceDxt: false, null, best: true);
			}
			catch (Exception ex2)
			{
				rep.Warnings.Add("lod: " + item3 + " - " + ex2.Message);
				continue;
			}
			embed(item, item2, texture2);
			num2++;
			log?.Invoke($"lod: {item} 0x{item2:X8} палитра {item3} - колонок {list.Count}");
		}
		return num2;
	}

	private static void FlatPanels(List<LodTri> tris, byte[] px, int w, int h, HdSet hd, bool[][] accept, bool[]? solo, List<SplitPanel> parts)
	{
		global::System.Numerics.Vector3 bg = new global::System.Numerics.Vector3(128f);
		Dictionary<(int, int, int, int, int, int), SplitPanel> dictionary = new Dictionary<(int, int, int, int, int, int), SplitPanel>();
		foreach (LodTri tri in tris)
		{
			if ((solo != null && !solo[tri.Ref]) || !hd.AnyChanged(global::System.Numerics.Vector3.Min(tri.A, global::System.Numerics.Vector3.Min(tri.B, tri.C)), global::System.Numerics.Vector3.Max(tri.A, global::System.Numerics.Vector3.Max(tri.B, tri.C))))
			{
				continue;
			}
			global::System.Numerics.Vector2 vector = new global::System.Numerics.Vector2(w, h);
			global::System.Numerics.Vector2 vector2 = tri.Ta * vector;
			global::System.Numerics.Vector2 vector3 = tri.Tb * vector;
			global::System.Numerics.Vector2 vector4 = tri.Tc * vector;
			global::System.Numerics.Vector3 vector5 = (Px(vector2) + Px(vector3) + Px(vector4) + Px((vector2 + vector3 + vector4) / 3f)) / 4f;
			HdSet.View view = new HdSet.View(hd, tri.N, accept[tri.Ref]);
			float step = Math.Clamp(MathF.Sqrt(global::System.Numerics.Vector3.Cross(tri.B - tri.A, tri.C - tri.A).Length() / 2f) / 2f, 0.05f, 1f);
			global::System.Numerics.Vector3 vector6 = default;
			global::System.Numerics.Vector3 vector7 = default;
			float num = 0f;
			float num2 = 0f;
			global::System.Numerics.Vector3[] propSamples = PropSamples;
			for (int i = 0; i < propSamples.Length; i++)
			{
				global::System.Numerics.Vector3 vector8 = propSamples[i];
				hd.Query(tri.A * vector8.X + tri.B * vector8.Y + tri.C * vector8.Z, tri.N, view);
				if (view.Hits.Count == 0)
				{
					continue;
				}
				global::System.Numerics.Vector3 vector9 = hd.Composite(view.Hits, 1, step, bg);
				float num3 = Alike(vector9, vector5);
				num2 += num3;
				if (num3 < 0.001f || !hd.Differs(view.Hits))
				{
					continue;
				}
				global::System.Numerics.Vector3 vector10 = hd.Composite(view.Hits, 2, step, bg, out var cover);
				if (!(cover < 0.05f))
				{
					float num4 = Math.Clamp((Math.Max(MathF.Abs(vector10.X - vector9.X), Math.Max(MathF.Abs(vector10.Y - vector9.Y), MathF.Abs(vector10.Z - vector9.Z))) - 6f) / 10f, 0f, 1f) * num3;
					if (!(num4 <= 0f))
					{
						vector6 += vector10 * num4;
						vector7 += vector9 * num4;
						num += num4;
					}
				}
			}
			if (num2 < 0.5f || num / num2 < 0.25f)
			{
				continue;
			}
			global::System.Numerics.Vector3 vector11 = PaletteRecolor(vector5, vector6 / num, vector7 / num, num / num2);
			byte b = (byte)Math.Clamp(MathF.Round(vector11.X), 0f, 255f);
			byte b2 = (byte)Math.Clamp(MathF.Round(vector11.Y), 0f, 255f);
			byte b3 = (byte)Math.Clamp(MathF.Round(vector11.Z), 0f, 255f);
			int num5 = Span(Math.Min(vector2.X, Math.Min(vector3.X, vector4.X)), Math.Max(vector2.X, Math.Max(vector3.X, vector4.X)), out var start);
			int num6 = Span(Math.Min(vector2.Y, Math.Min(vector3.Y, vector4.Y)), Math.Max(vector2.Y, Math.Max(vector3.Y, vector4.Y)), out var start2);
			(int, int, int, int, int, int) key = (tri.Ref, start, start2, num5, num6, (b >> 2 << 12) | (b2 >> 2 << 6) | (b3 >> 2));
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = new SplitPanel
				{
					X0 = start,
					Y0 = start2,
					CW = num5,
					CH = num6,
					KX = 16f / ((float)num5 + 0.001f),
					KY = 16f / ((float)num6 + 0.001f)
				};
				byte[] array = new byte[1024];
				for (int j = 0; j < array.Length; j += 4)
				{
					array[j] = b3;
					array[j + 1] = b2;
					array[j + 2] = b;
					array[j + 3] = byte.MaxValue;
				}
				value.Img = array;
				dictionary[key] = value;
				parts.Add(value);
			}
			value.Tris.Add(tri);
		}
		static float Alike(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 vector12)
		{
			float num7 = a.Length();
			float num8 = vector12.Length();
			if (num7 < 8f || num8 < 8f)
			{
				if (!(num7 < 8f) || !(num8 < 8f))
				{
					return 0f;
				}
				return 1f;
			}
			return MathF.Exp((0f - (1f - global::System.Numerics.Vector3.Dot(a, vector12) / (num7 * num8))) / 0.03f);
		}
		global::System.Numerics.Vector3 Px(global::System.Numerics.Vector2 p)
		{
			int num7 = ((int)MathF.Floor(p.X) % w + w) % w;
			int num8 = (((int)MathF.Floor(p.Y) % h + h) % h * w + num7) * 4;
			return new global::System.Numerics.Vector3((int)px[num8 + 2], (int)px[num8 + 1], (int)px[num8]);
		}
		static int Span(float lo, float hi, out int reference)
		{
			int num7 = (int)MathF.Floor(lo);
			int num8 = Math.Max(num7 + 1, (int)MathF.Ceiling(hi));
			int num9 = Math.Max(1, (int)MathF.Ceiling((float)(num8 - num7) * 0.15f));
			reference = num7 - num9;
			return num8 - num7 + 2 * num9;
		}
	}

	internal static global::System.Numerics.Vector3 PaletteRecolor(global::System.Numerics.Vector3 lod, global::System.Numerics.Vector3 e, global::System.Numerics.Vector3 o, float f)
	{
		global::System.Numerics.Vector3 vector = e * Math.Clamp(Luma(lod) / Math.Max(Luma(o), 8f), 0.125f, 8f);
		return lod + (vector - lod) * Math.Clamp(f, 0f, 1f);
	}

	private static void CoverDrawable(int[] covered, float[] coverW, int w, int h, Drawable d, string tn, bool skipEmbedded)
	{
		if (skipEmbedded)
		{
			ShaderGroup shaderGroup = d.ShaderGroup;
			if (shaderGroup != null && shaderGroup.TextureDictionary?.Textures?.data_items?.Any((Texture x) => string.Equals(x?.Name, tn, StringComparison.OrdinalIgnoreCase)) == true)
			{
				return;
			}
		}
		foreach (var item in SceneGeoms(d))
		{
			var (g, _, _) = item;
			if (string.Equals(ArenaSceneExporter.ShaderParams(item.sh).Tex("DiffuseSampler"), tn, StringComparison.OrdinalIgnoreCase) && ReadGeometry(g, out global::System.Numerics.Vector3[] pos, out global::System.Numerics.Vector2[] uv, out int[] idx, out global::System.Numerics.Vector3[] _))
			{
				for (int num = 0; num + 2 < idx.Length; num += 3)
				{
					global::System.Numerics.Vector2 ua = uv[idx[num]];
					global::System.Numerics.Vector2 ub = uv[idx[num + 1]];
					global::System.Numerics.Vector2 uc = uv[idx[num + 2]];
					float worldArea = global::System.Numerics.Vector3.Cross(pos[idx[num + 1]] - pos[idx[num]], pos[idx[num + 2]] - pos[idx[num]]).Length() / 2f;
					float texArea = MathF.Abs((ub.X - ua.X) * (float)w * (uc.Y - ua.Y) * (float)h - (uc.X - ua.X) * (float)w * (ub.Y - ua.Y) * (float)h) / 2f;
					Cover(covered, w, h, ua, ub, uc, coverW, TexelArea(worldArea, texArea));
				}
			}
		}
	}

	private static void Cover(int[] covered, int w, int h, global::System.Numerics.Vector2 ua, global::System.Numerics.Vector2 ub, global::System.Numerics.Vector2 uc, float[]? weight = null, float wt = 0f, int sign = 1)
	{
		global::System.Numerics.Vector2 a = new global::System.Numerics.Vector2(ua.X * (float)w, ua.Y * (float)h);
		global::System.Numerics.Vector2 b = new global::System.Numerics.Vector2(ub.X * (float)w, ub.Y * (float)h);
		global::System.Numerics.Vector2 c = new global::System.Numerics.Vector2(uc.X * (float)w, uc.Y * (float)h);
		int num = (int)MathF.Floor(Math.Min(a.X, Math.Min(b.X, c.X)));
		int num2 = (int)MathF.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X)));
		int num3 = (int)MathF.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y)));
		int num4 = (int)MathF.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y)));
		if ((long)(num2 - num) * (long)(num4 - num3) > 16L * (long)w * h || MathF.Abs((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y)) < 1E-06f)
		{
			return;
		}
		for (int i = num3; i < num4; i++)
		{
			for (int j = num; j < num2; j++)
			{
				global::System.Numerics.Vector3 vector = Bary2(new global::System.Numerics.Vector2((float)j + 0.5f, (float)i + 0.5f), a, b, c);
				if (!(vector.X < -0.0001f) && !(vector.Y < -0.0001f) && !(vector.Z < -0.0001f))
				{
					int num5 = (i % h + h) % h * w + (j % w + w) % w;
					covered[num5] += sign;
					if (weight != null)
					{
						weight[num5] += (float)sign * wt;
					}
				}
			}
		}
	}

	private static float TexelArea(float worldArea, float texArea)
	{
		return worldArea / Math.Max(texArea, 0.5f);
	}

	private static List<(DrawableGeometry g, ShaderFX? sh, Matrix4x4? bone)> SceneGeoms(DrawableBase dr)
	{
		List<(DrawableGeometry, ShaderFX, Matrix4x4?)> list = new List<(DrawableGeometry, ShaderFX, Matrix4x4?)>();
		ShaderFX[] array = dr.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		Bone[] array2 = dr.Skeleton?.Bones?.Items;
		DrawableModel[] array3 = ArenaSceneExporter.HighestModels(dr);
		foreach (DrawableModel drawableModel in array3)
		{
			Matrix4x4? item = null;
			if (drawableModel.HasSkin == 0 && array2 != null && drawableModel.BoneIndex > 0 && drawableModel.BoneIndex < array2.Length)
			{
				Matrix absTransform = array2[drawableModel.BoneIndex].AbsTransform;
				Matrix4x4 value = new Matrix4x4(absTransform.M11, absTransform.M12, absTransform.M13, 0f, absTransform.M21, absTransform.M22, absTransform.M23, 0f, absTransform.M31, absTransform.M32, absTransform.M33, 0f, absTransform.M41, absTransform.M42, absTransform.M43, 1f);
				if (!value.IsIdentity)
				{
					item = value;
				}
			}
			DrawableGeometry[] array4 = drawableModel.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array4)
			{
				if (drawableGeometry != null)
				{
					list.Add((drawableGeometry, (drawableGeometry.ShaderID < array.Length) ? array[drawableGeometry.ShaderID] : null, item));
				}
			}
		}
		return list;
	}

	private static DrawableBase? LoadDrawable(byte[] bytes, bool frag)
	{
		if (frag)
		{
			YftFile yftFile = new YftFile();
			yftFile.Load(bytes);
			return yftFile.Fragment?.Drawable;
		}
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(bytes);
		return ydrFile.Drawable;
	}

	private static float SurfaceArea(DrawableBase dr)
	{
		float num = 0f;
		foreach (var item in SceneGeoms(dr))
		{
			if (ReadGeometry(item.g, out global::System.Numerics.Vector3[] pos, out global::System.Numerics.Vector2[] _, out int[] idx, out global::System.Numerics.Vector3[] _))
			{
				for (int i = 0; i + 2 < idx.Length; i += 3)
				{
					num += global::System.Numerics.Vector3.Cross(pos[idx[i + 1]] - pos[idx[i]], pos[idx[i + 2]] - pos[idx[i]]).Length() / 2f;
				}
			}
		}
		return num;
	}

	private static bool SameMesh(DrawableGeometry a, DrawableGeometry b)
	{
		if (a != b)
		{
			byte[] array = a.VertexData?.VertexBytes;
			if (array != null)
			{
				byte[] array2 = b.VertexData?.VertexBytes;
				if (array2 != null && array.AsSpan().SequenceEqual(array2))
				{
					ushort[] array3 = a.IndexBuffer?.Indices;
					if (array3 != null)
					{
						ushort[] array4 = b.IndexBuffer?.Indices;
						if (array4 != null)
						{
							return array3.AsSpan().SequenceEqual(array4);
						}
					}
				}
			}
			return false;
		}
		return true;
	}

	private static byte[]? ReadColour0(DrawableGeometry g)
	{
		VertexData vertexData = g.VertexData;
		VertexDeclaration vertexDeclaration = vertexData?.Info;
		if (vertexData?.VertexBytes == null || vertexDeclaration == null || ((vertexDeclaration.Flags >> 4) & 1) == 0)
		{
			return null;
		}
		int componentOffset = vertexDeclaration.GetComponentOffset(4);
		int vertexStride = vertexData.VertexStride;
		if (componentOffset < 0 || componentOffset + 4 > vertexStride || (long)vertexData.VertexCount * (long)vertexStride > vertexData.VertexBytes.Length)
		{
			return null;
		}
		byte[] array = new byte[vertexData.VertexCount * 4];
		for (int i = 0; i < vertexData.VertexCount; i++)
		{
			Buffer.BlockCopy(vertexData.VertexBytes, i * vertexStride + componentOffset, array, i * 4, 4);
		}
		return array;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static global::System.Numerics.Vector3 Bary2(global::System.Numerics.Vector2 p, global::System.Numerics.Vector2 a, global::System.Numerics.Vector2 b, global::System.Numerics.Vector2 c)
	{
		global::System.Numerics.Vector2 vector = b - a;
		global::System.Numerics.Vector2 vector2 = c - a;
		global::System.Numerics.Vector2 vector3 = p - a;
		float num = vector.X * vector2.Y - vector2.X * vector.Y;
		if (MathF.Abs(num) < 1E-12f)
		{
			return new global::System.Numerics.Vector3(-1f);
		}
		float num2 = (vector3.X * vector2.Y - vector2.X * vector3.Y) / num;
		float num3 = (vector.X * vector3.Y - vector3.X * vector.Y) / num;
		return new global::System.Numerics.Vector3(1f - num2 - num3, num2, num3);
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static (global::System.Numerics.Vector2 p, global::System.Numerics.Vector3 bary) Closest2(global::System.Numerics.Vector2 p, global::System.Numerics.Vector2 a, global::System.Numerics.Vector2 b, global::System.Numerics.Vector2 c)
	{
		global::System.Numerics.Vector3 item = Bary2(p, a, b, c);
		if (item.X >= 0f && item.Y >= 0f && item.Z >= 0f)
		{
			return (p: p, bary: item);
		}
		(global::System.Numerics.Vector2, global::System.Numerics.Vector3) tuple = Seg(a, b, 0, 1);
		(global::System.Numerics.Vector2, global::System.Numerics.Vector3) tuple2 = Seg(b, c, 1, 2);
		(global::System.Numerics.Vector2, global::System.Numerics.Vector3) tuple3 = Seg(c, a, 2, 0);
		(global::System.Numerics.Vector2, global::System.Numerics.Vector3) result = tuple;
		if (global::System.Numerics.Vector2.DistanceSquared(tuple2.Item1, p) < global::System.Numerics.Vector2.DistanceSquared(result.Item1, p))
		{
			result = tuple2;
		}
		if (global::System.Numerics.Vector2.DistanceSquared(tuple3.Item1, p) < global::System.Numerics.Vector2.DistanceSquared(result.Item1, p))
		{
			result = tuple3;
		}
		return result;
		(global::System.Numerics.Vector2, global::System.Numerics.Vector3) Seg(global::System.Numerics.Vector2 s0, global::System.Numerics.Vector2 s1, int i0, int i1)
		{
			global::System.Numerics.Vector2 vector = s1 - s0;
			float num = ((vector.LengthSquared() < 1E-12f) ? 0f : Math.Clamp(global::System.Numerics.Vector2.Dot(p - s0, vector) / vector.LengthSquared(), 0f, 1f));
			float[] array = new float[3];
			array[i0] = 1f - num;
			array[i1] = num;
			return (s0 + vector * num, new global::System.Numerics.Vector3(array[0], array[1], array[2]));
		}
	}

	private static Matrix4x4 WorldMatrix(LodRef r)
	{
		global::System.Numerics.Quaternion quaternion = new global::System.Numerics.Quaternion(r.Q[0], r.Q[1], r.Q[2], r.Q[3]);
		if (quaternion != global::System.Numerics.Quaternion.Identity)
		{
			quaternion = global::System.Numerics.Quaternion.Inverse(quaternion);
		}
		return Matrix4x4.CreateScale(new global::System.Numerics.Vector3(r.S[0], r.S[1], r.S[2])) * Matrix4x4.CreateFromQuaternion(global::System.Numerics.Quaternion.Normalize(quaternion)) * Matrix4x4.CreateTranslation(new global::System.Numerics.Vector3(r.P[0], r.P[1], r.P[2]));
	}

	internal static bool ReadGeometry(DrawableGeometry g, out global::System.Numerics.Vector3[] pos, out global::System.Numerics.Vector2[] uv, out int[] idx, out global::System.Numerics.Vector3[]? nrm)
	{
		pos = Array.Empty<global::System.Numerics.Vector3>();
		uv = Array.Empty<global::System.Numerics.Vector2>();
		idx = Array.Empty<int>();
		nrm = null;
		VertexData vertexData = g?.VertexData;
		if (vertexData?.VertexBytes == null || g.IndexBuffer?.Indices == null)
		{
			return false;
		}
		VertexDeclaration info = vertexData.Info;
		int stride = vertexData.VertexStride;
		int vertexCount = vertexData.VertexCount;
		byte[] vertexBytes = vertexData.VertexBytes;
		if (stride <= 0 || (long)vertexCount * (long)stride > vertexBytes.Length)
		{
			return false;
		}
		int num = Off(VertexSemantics.Position);
		int num2 = Off(VertexSemantics.TexCoord0);
		int num3 = Off(VertexSemantics.Normal);
		if (num < 0 || num2 < 0)
		{
			return false;
		}
		VertexComponentType componentType = info.GetComponentType(0);
		VertexComponentType componentType2 = info.GetComponentType(6);
		VertexComponentType t = ((num3 >= 0) ? info.GetComponentType(3) : VertexComponentType.Nothing);
		pos = new global::System.Numerics.Vector3[vertexCount];
		uv = new global::System.Numerics.Vector2[vertexCount];
		if (num3 >= 0)
		{
			nrm = new global::System.Numerics.Vector3[vertexCount];
		}
		for (int i = 0; i < vertexCount; i++)
		{
			pos[i] = ArenaSceneExporter.Read3(vertexBytes, i * stride + num, componentType);
			uv[i] = ArenaSceneExporter.Read2(vertexBytes, i * stride + num2, componentType2);
			if (nrm != null)
			{
				nrm[i] = ArenaSceneExporter.Read3(vertexBytes, i * stride + num3, t);
			}
		}
		ushort[] indices = g.IndexBuffer.Indices;
		List<int> list = new List<int>(indices.Length);
		for (int j = 0; j + 2 < indices.Length; j += 3)
		{
			int num4 = indices[j];
			int num5 = indices[j + 1];
			int num6 = indices[j + 2];
			if (num4 < vertexCount && num5 < vertexCount && num6 < vertexCount && num4 != num5 && num5 != num6 && num4 != num6)
			{
				list.Add(num4);
				list.Add(num5);
				list.Add(num6);
			}
		}
		idx = list.ToArray();
		return idx.Length != 0;
		int Off(VertexSemantics s)
		{
			if (((info.Flags >> (int)s) & 1) == 0)
			{
				return -1;
			}
			int componentOffset = info.GetComponentOffset((int)s);
			int sizeInBytes = VertexComponentTypes.GetSizeInBytes(info.GetComponentType((int)s));
			if (componentOffset < 0 || sizeInBytes <= 0 || componentOffset + sizeInBytes > stride)
			{
				return -1;
			}
			return componentOffset;
		}
	}

	private static int SplitGeometries(XmlElement item, List<GeoSplit> splits)
	{
		XmlElement xmlElement = null;
		string[] array = new string[4] { "DrawableModelsHigh", "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" };
		foreach (string xpath in array)
		{
			if (item.SelectSingleNode(xpath) is XmlElement xmlElement2 && xmlElement2.SelectNodes("Item").Count > 0)
			{
				xmlElement = xmlElement2;
				break;
			}
		}
		if (xmlElement == null || !(item.SelectSingleNode("ShaderGroup/Shaders") is XmlElement xmlElement3))
		{
			return 0;
		}
		List<XmlElement> list = xmlElement.SelectNodes("Item/Geometries/Item").Cast<XmlElement>().ToList();
		List<XmlElement> list2 = xmlElement3.SelectNodes("Item").Cast<XmlElement>().ToList();
		CultureInfo inv = CultureInfo.InvariantCulture;
		int num = 0;
		foreach (GeoSplit split in splits)
		{
			if (split.Geo < 0 || split.Geo >= list.Count)
			{
				continue;
			}
			XmlElement xmlElement4 = list[split.Geo];
			if (!(xmlElement4.SelectSingleNode("IndexBuffer/Data") is XmlElement xmlElement5) || !((xmlElement4.SelectSingleNode("VertexBuffer/Data") ?? xmlElement4.SelectSingleNode("VertexBuffer/Data2")) is XmlElement xmlElement6))
			{
				continue;
			}
			XmlNode? xmlNode = xmlElement4.SelectSingleNode("VertexBuffer/Layout");
			int num2 = (((xmlNode != null) ? (from e in xmlNode.ChildNodes.OfType<XmlElement>()
				select e.Name).ToList() : null) ?? new List<string>()).IndexOf("TexCoord0");
			if (num2 < 0 || !int.TryParse((xmlElement4.SelectSingleNode("ShaderIndex") as XmlElement)?.GetAttribute("value"), NumberStyles.Integer, inv, out var result) || result < 0 || result >= list2.Count)
			{
				continue;
			}
			List<string> list3 = (from x in xmlElement6.InnerText.Split('\n')
				select x.Trim() into x
				where x.Length > 0
				select x).ToList();
			List<int> list4 = (from x in xmlElement5.InnerText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
				select int.Parse(x, inv)).ToList();
			List<int> list5 = new List<int>(list4.Count);
			List<int> list6 = new List<int>();
			List<string> list7 = new List<string>();
			Dictionary<(int, int), int> dictionary = new Dictionary<(int, int), int>();
			for (int num3 = 0; num3 + 2 < list4.Count; num3 += 3)
			{
				if (!split.Slot.TryGetValue((list4[num3], list4[num3 + 1], list4[num3 + 2]), out var value) || list4[num3] >= list3.Count || list4[num3 + 1] >= list3.Count || list4[num3 + 2] >= list3.Count)
				{
					list5.Add(list4[num3]);
					list5.Add(list4[num3 + 1]);
					list5.Add(list4[num3 + 2]);
					continue;
				}
				for (int num4 = 0; num4 < 3; num4++)
				{
					int num5 = list4[num3 + num4];
					if (!dictionary.TryGetValue((num5, value), out var value2))
					{
						string[] array2 = list3[num5].Split("   ");
						var (num6, num7, num8, num9) = split.Uv[value];
						if (num2 < array2.Length)
						{
							string[] array3 = array2[num2].Split(' ', StringSplitOptions.RemoveEmptyEntries);
							if (array3 != null && array3.Length >= 2 && float.TryParse(array3[0], NumberStyles.Float, inv, out var result2) && float.TryParse(array3[1], NumberStyles.Float, inv, out var result3))
							{
								array2[num2] = FloatUtil.ToString(result2 * num6 + num7) + " " + FloatUtil.ToString(result3 * num8 + num9);
							}
						}
						value2 = (dictionary[(num5, value)] = list7.Count);
						list7.Add(string.Join("   ", array2));
					}
					list6.Add(value2);
				}
			}
			if (list6.Count == 0 || list7.Count > 65535)
			{
				continue;
			}
			xmlElement5.InnerText = ((list5.Count > 0) ? string.Join(" ", list5.Select((int x) => x.ToString(inv))) : "0 0 0");
			XmlElement xmlElement7 = (XmlElement)list2[result].CloneNode(deep: true);
			foreach (XmlElement item2 in xmlElement7.SelectNodes("Parameters/Item[@type='Texture']/Name").Cast<XmlElement>().ToList())
			{
				if (split.Renames.TryGetValue(item2.InnerText.Trim(), out string value3))
				{
					item2.InnerText = value3;
				}
			}
			xmlElement3.AppendChild(xmlElement7);
			int num10 = xmlElement3.SelectNodes("Item").Count - 1;
			XmlElement xmlElement8 = (XmlElement)xmlElement4.CloneNode(deep: true);
			((XmlElement)xmlElement8.SelectSingleNode("ShaderIndex")).SetAttribute("value", num10.ToString(inv));
			((XmlElement)xmlElement8.SelectSingleNode("IndexBuffer/Data")).InnerText = string.Join(" ", list6.Select((int x) => x.ToString(inv)));
			((XmlElement)xmlElement8.SelectSingleNode("VertexBuffer/" + xmlElement6.Name)).InnerText = "\n" + string.Join("\n", list7) + "\n";
			xmlElement4.ParentNode.InsertAfter(xmlElement8, xmlElement4);
			num++;
		}
		return num;
	}

	private static int DropTriangles(XmlElement item, HashSet<(int geo, int a, int b, int c)> drops)
	{
		XmlElement xmlElement = null;
		string[] array = new string[4] { "DrawableModelsHigh", "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" };
		foreach (string xpath in array)
		{
			if (item.SelectSingleNode(xpath) is XmlElement xmlElement2 && xmlElement2.SelectNodes("Item").Count > 0)
			{
				xmlElement = xmlElement2;
				break;
			}
		}
		if (xmlElement == null)
		{
			return 0;
		}
		List<XmlElement> list = xmlElement.SelectNodes("Item/Geometries/Item").Cast<XmlElement>().ToList();
		CultureInfo inv = CultureInfo.InvariantCulture;
		int num = 0;
		foreach (int item2 in drops.Select(((int geo, int a, int b, int c) d) => d.geo).Distinct())
		{
			if (item2 < 0 || item2 >= list.Count || !(list[item2].SelectSingleNode("IndexBuffer/Data") is XmlElement xmlElement3))
			{
				continue;
			}
			List<int> list2 = (from x in xmlElement3.InnerText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
				select int.Parse(x, inv)).ToList();
			List<int> list3 = new List<int>(list2.Count);
			for (int num2 = 0; num2 + 2 < list2.Count; num2 += 3)
			{
				if (!drops.Contains((item2, list2[num2], list2[num2 + 1], list2[num2 + 2])))
				{
					list3.Add(list2[num2]);
					list3.Add(list2[num2 + 1]);
					list3.Add(list2[num2 + 2]);
				}
			}
			if (list3.Count != list2.Count)
			{
				xmlElement3.InnerText = ((list3.Count > 0) ? string.Join(" ", list3.Select((int x) => x.ToString(inv))) : "0 0 0");
				num++;
			}
		}
		return num;
	}

	private static byte[] EmbedInYdd(YddFile ydd, Dictionary<uint, List<Texture>> byHash, bool ownFiles = false, IReadOnlySet<uint>? empty = null, Dictionary<uint, List<GeoSplit>>? splits = null, Dictionary<uint, HashSet<(int geo, int a, int b, int c)>>? drops = null)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_lod_ydd_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YddXml.GetXml(ydd, text));
			int num = 0;
			foreach (XmlElement item in xmlDocument.DocumentElement.SelectNodes("Item"))
			{
				string text2 = item.SelectSingleNode("Name")?.InnerText;
				if (string.IsNullOrEmpty(text2))
				{
					continue;
				}
				uint hash = XmlMeta.GetHash(text2).Hash;
				if (ydd.Dict != null && ydd.Dict.TryGetValue(hash, out var value))
				{
					foreach (XmlElement item2 in item.SelectNodes("ShaderGroup/TextureDictionary/Item").Cast<XmlElement>().ToList())
					{
						string tn = item2.SelectSingleNode("Name")?.InnerText;
						Texture texture = value.ShaderGroup?.TextureDictionary?.Textures?.data_items?.FirstOrDefault((Texture x) => string.Equals(x?.Name, tn, StringComparison.OrdinalIgnoreCase));
						if (texture != null && item2.SelectSingleNode("FileName") is XmlElement xmlElement2)
						{
							string text3 = $"mg_{hash:x8}_{texture.Name}.dds";
							File.WriteAllBytes(Path.Combine(text, text3), DDSIO.GetDDSFile(texture));
							xmlElement2.InnerText = text3;
						}
					}
				}
				if (empty != null && empty.Contains(hash))
				{
					foreach (XmlElement item3 in item.SelectNodes(".//Geometries/Item/IndexBuffer/Data").Cast<XmlElement>().ToList())
					{
						item3.InnerText = "0 0 0";
						num++;
					}
					continue;
				}
				if (drops != null && drops.TryGetValue(hash, out HashSet<(int, int, int, int)> value2))
				{
					num += DropTriangles(item, value2);
				}
				if (splits != null && splits.TryGetValue(hash, out List<GeoSplit> value3))
				{
					num += SplitGeometries(item, value3);
				}
				if (!byHash.TryGetValue(hash, out List<Texture> value4) || !(item.SelectSingleNode("ShaderGroup") is XmlElement xmlElement3))
				{
					continue;
				}
				XmlElement xmlElement4 = xmlElement3.SelectSingleNode("TextureDictionary") as XmlElement;
				if (xmlElement4 == null)
				{
					xmlElement4 = xmlDocument.CreateElement("TextureDictionary");
					xmlElement3.PrependChild(xmlElement4);
				}
				foreach (Texture item4 in value4)
				{
					foreach (XmlElement item5 in xmlElement4.SelectNodes("Item").Cast<XmlElement>().ToList())
					{
						if (string.Equals(item5.SelectSingleNode("Name")?.InnerText, item4.Name, StringComparison.OrdinalIgnoreCase))
						{
							xmlElement4.RemoveChild(item5);
						}
					}
					StringBuilder stringBuilder = new StringBuilder();
					item4.WriteXml(stringBuilder, 0, ownFiles ? null : text);
					XmlElement xmlElement5 = xmlDocument.CreateElement("Item");
					xmlElement5.InnerXml = stringBuilder.ToString();
					if (ownFiles && xmlElement5.SelectSingleNode("FileName") is XmlElement xmlElement6)
					{
						string text4 = $"mg_{hash:x8}_{item4.Name}.dds";
						File.WriteAllBytes(Path.Combine(text, text4), DDSIO.GetDDSFile(item4));
						xmlElement6.InnerText = text4;
					}
					xmlElement4.AppendChild(xmlElement5);
					num++;
				}
			}
			if (num == 0)
			{
				throw new InvalidDataException("модели не нашлись");
			}
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydd, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("ydd не собрался");
			}
			return data;
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static void NightLodTris(List<LodTri> list, DrawableGeometry g, Matrix4x4 m, int ri, int geo, global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi, HdSet hd)
	{
		if (!ReadGeometry(g, out global::System.Numerics.Vector3[] pos, out global::System.Numerics.Vector2[] uv, out int[] idx, out global::System.Numerics.Vector3[] nrm))
		{
			return;
		}
		for (int i = 0; i + 2 < idx.Length; i += 3)
		{
			global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Transform(pos[idx[i]], m);
			global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Transform(pos[idx[i + 1]], m);
			global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Transform(pos[idx[i + 2]], m);
			global::System.Numerics.Vector3 lo2 = global::System.Numerics.Vector3.Min(vector, global::System.Numerics.Vector3.Min(vector2, vector3));
			global::System.Numerics.Vector3 hi2 = global::System.Numerics.Vector3.Max(vector, global::System.Numerics.Vector3.Max(vector2, vector3));
			if (!(lo2.X > hi.X) && !(lo2.Y > hi.Y) && !(lo2.Z > hi.Z) && !(hi2.X < lo.X) && !(hi2.Y < lo.Y) && !(hi2.Z < lo.Z) && hd.AnyChanged(lo2, hi2) && !(global::System.Numerics.Vector3.Cross(vector2 - vector, vector3 - vector).LengthSquared() < 1E-10f))
			{
				global::System.Numerics.Vector3? vertexNormal = ((nrm == null) ? ((global::System.Numerics.Vector3?)null) : new global::System.Numerics.Vector3?(global::System.Numerics.Vector3.TransformNormal(nrm[idx[i]] + nrm[idx[i + 1]] + nrm[idx[i + 2]], m)));
				list.Add(new LodTri
				{
					A = vector,
					B = vector2,
					C = vector3,
					N = Facing(vector, vector2, vector3, vertexNormal),
					Ta = uv[idx[i]],
					Tb = uv[idx[i + 1]],
					Tc = uv[idx[i + 2]],
					Ref = ri,
					Geo = geo,
					Ia = idx[i],
					Ib = idx[i + 1],
					Ic = idx[i + 2]
				});
			}
		}
	}

	private static HashSet<(int ri, int geo, int a, int b, int c)> NightWindowsGone(List<LodTri> tris, HdSet hd, bool[][] accept)
	{
		HashSet<(int, int, int, int, int)> hashSet = new HashSet<(int, int, int, int, int)>();
		if (tris.Count == 0)
		{
			return hashSet;
		}
		bool[] gone = new bool[tris.Count];
		ParallelOptions parallelOptions = new ParallelOptions
		{
			MaxDegreeOfParallelism = HeavyWork.Workers
		};
		Parallel.For(0, tris.Count, parallelOptions, (int i) =>
		{
			LodTri t = tris[i];
			HdSet.View view = new HdSet.View(hd, t.N, accept[t.Ref]);
			int num2 = 0;
			int num3 = 0;
			float num4 = 0f;
			float num5 = 0f;
			foreach (global::System.Numerics.Vector3 item3 in NightSamples(t))
			{
				hd.Query(t.A * item3.X + t.B * item3.Y + t.C * item3.Z, t.N, view);
				float? num6 = null;
				float? num7 = null;
				foreach (var hit in view.Hits)
				{
					int item = hit.i;
					global::System.Numerics.Vector3 item2 = hit.bary;
					HdTri t2 = hd.Tris[item];
					if (t2.Emissive)
					{
						if (!num6.HasValue && (t2.Set & 1) != 0)
						{
							num6 = NightLuma(hd, t2, item2);
						}
						if (!num7.HasValue && (t2.Set & 2) != 0)
						{
							num7 = NightLuma(hd, t2, item2);
						}
						if (num6.HasValue && num7.HasValue)
						{
							break;
						}
					}
				}
				if (num6.HasValue)
				{
					num2++;
					if (!num7.HasValue)
					{
						num3++;
					}
					else
					{
						num4 += num6.Value;
						num5 += num7.Value;
					}
				}
			}
			if (num2 != 0)
			{
				gone[i] = num3 * 2 >= num2 || (num4 > 1f && num5 < 0.2f * num4);
			}
		});
		for (int num = 0; num < tris.Count; num++)
		{
			if (gone[num])
			{
				hashSet.Add((tris[num].Ref, tris[num].Geo, tris[num].Ia, tris[num].Ib, tris[num].Ic));
			}
		}
		return hashSet;
	}

	private static void AddNightDrops(Dictionary<string, Dictionary<uint, HashSet<(int geo, int a, int b, int c)>>> drops, List<LodRef> refs, HashSet<(int ri, int geo, int a, int b, int c)> gone, Action<string>? log)
	{
		if (gone.Count == 0)
		{
			return;
		}
		foreach (IGrouping<int, (int, int, int, int, int)> item5 in from x in gone
			group x by x.ri)
		{
			LodRef lodRef = refs[item5.Key];
			if (!drops.TryGetValue(lodRef.Ydd, out Dictionary<uint, HashSet<(int, int, int, int)>> value))
			{
				value = (drops[lodRef.Ydd] = new Dictionary<uint, HashSet<(int, int, int, int)>>());
			}
			if (!value.TryGetValue(lodRef.Hash, out var value2))
			{
				value2 = (value[lodRef.Hash] = new HashSet<(int, int, int, int)>());
			}
			foreach (var item6 in item5)
			{
				int item = item6.Item2;
				int item2 = item6.Item3;
				int item3 = item6.Item4;
				int item4 = item6.Item5;
				value2.Add((item, item2, item3, item4));
			}
			log?.Invoke($"lod: {lodRef.Ydd} 0x{lodRef.Hash:X8} - ночных окон, погасших вблизи, убрано граней {item5.Count()}");
		}
	}

	private static IEnumerable<global::System.Numerics.Vector3> NightSamples(LodTri t)
	{
		float num = Math.Max((t.B - t.A).Length(), Math.Max((t.C - t.B).Length(), (t.A - t.C).Length()));
		int n = Math.Clamp((int)MathF.Ceiling(num / 0.75f), 2, 22);
		for (int i = 0; i < n; i++)
		{
			for (int j = 0; i + j < n; j++)
			{
				float num2 = ((float)i + 1f / 3f) / (float)n;
				float num3 = ((float)j + 1f / 3f) / (float)n;
				yield return new global::System.Numerics.Vector3(1f - num2 - num3, num2, num3);
			}
		}
	}

	private static float NightLuma(HdSet hd, HdTri t, global::System.Numerics.Vector3 bary)
	{
		Mips mips = ((t.Tex >= 0) ? hd.Textures[t.Tex].Value : null);
		if (mips == null)
		{
			return 0f;
		}
		global::System.Numerics.Vector4 vector = mips.Sample(t.Ta * bary.X + t.Tb * bary.Y + t.Tc * bary.Z, 2f);
		return ArenaBuilder.Luma((byte)Math.Clamp(vector.X, 0f, 255f), (byte)Math.Clamp(vector.Y, 0f, 255f), (byte)Math.Clamp(vector.Z, 0f, 255f));
	}

	private static PropLook? LookOf(ArenaBase b, string model, int tint)
	{
		DrawableBase dr = null;
		byte[] array = b.Read(model + ".yft");
		if (array != null)
		{
			YftFile yftFile = new YftFile();
			yftFile.Load(array);
			dr = yftFile.Fragment?.Drawable;
		}
		else
		{
			byte[] array2 = b.Read(model + ".ydr");
			if (array2 != null)
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(array2);
				dr = ydrFile.Drawable;
			}
		}
		if (dr == null)
		{
			return null;
		}
		List<string> chain = (b.Archetypes.TryGetValue(JenkHash.GenHash(model.ToLowerInvariant()), out Archetype value) ? b.TxdChain(b.NameOf(value._BaseArchetypeDef.textureDictionary.Hash)) : new List<string>());
		Dictionary<string, YtdFile?> ytds = new Dictionary<string, YtdFile>(StringComparer.OrdinalIgnoreCase);
		PropLook propLook = new PropLook();
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, (byte[], int, int)?> dictionary2 = new Dictionary<string, (byte[], int, int)?>(StringComparer.OrdinalIgnoreCase);
		foreach (var (g, shaderFX, matrix4x) in SceneGeoms(dr))
		{
			if (shaderFX == null || ArenaBuilder.IsEmissive(shaderFX))
			{
				continue;
			}
			ArenaSceneExporter.Params obj = ArenaSceneExporter.ShaderParams(shaderFX);
			string text = obj.Tex("DiffuseSampler");
			if (string.IsNullOrEmpty(text))
			{
				continue;
			}
			if (!dictionary.TryGetValue(text, out var value2))
			{
				value2 = -1;
				Texture texture = Find(text);
				if (texture != null)
				{
					try
					{
						propLook.Tex.Add(new Mips(ArenaBuilder.Pixels(texture), texture.Width, texture.Height));
						value2 = propLook.Tex.Count - 1;
					}
					catch
					{
					}
				}
				dictionary[text] = value2;
			}
			if (value2 < 0 || !ReadGeometry(g, out global::System.Numerics.Vector3[] pos, out global::System.Numerics.Vector2[] uv, out int[] idx, out global::System.Numerics.Vector3[] nrm))
			{
				continue;
			}
			(byte[] px, int w, int h)? pal = null;
			string text2 = obj.Tex("TintPaletteSampler");
			if (text2 != null && text2.Length > 0 && !dictionary2.TryGetValue(text2, out pal))
			{
				pal = null;
				Texture texture2 = Find(text2);
				if (texture2 != null)
				{
					try
					{
						pal = (ArenaBuilder.Pixels(texture2), texture2.Width, texture2.Height);
					}
					catch
					{
					}
				}
				dictionary2[text2] = pal;
			}
			byte[] cols = (pal.HasValue ? VertexBlue(g) : null);
			byte renderBucket = shaderFX.RenderBucket;
			bool flag = (uint)(renderBucket - 1) <= 1u;
			bool decal = flag;
			for (int i = 0; i + 2 < idx.Length; i += 3)
			{
				int num = idx[i];
				int num2 = idx[i + 1];
				int num3 = idx[i + 2];
				global::System.Numerics.Vector3 vector = pos[num];
				global::System.Numerics.Vector3 vector2 = pos[num2];
				global::System.Numerics.Vector3 vector3 = pos[num3];
				if (matrix4x.HasValue)
				{
					Matrix4x4 valueOrDefault = matrix4x.GetValueOrDefault();
					vector = global::System.Numerics.Vector3.Transform(vector, valueOrDefault);
					vector2 = global::System.Numerics.Vector3.Transform(vector2, valueOrDefault);
					vector3 = global::System.Numerics.Vector3.Transform(vector3, valueOrDefault);
				}
				float num4 = global::System.Numerics.Vector3.Cross(vector2 - vector, vector3 - vector).Length() / 2f;
				if (num4 < 1E-07f)
				{
					continue;
				}
				global::System.Numerics.Vector2 ta = uv[num];
				global::System.Numerics.Vector2 tb = uv[num2];
				global::System.Numerics.Vector2 tc = uv[num3];
				float num5 = MathF.Abs((tb.X - ta.X) * (tc.Y - ta.Y) - (tc.X - ta.X) * (tb.Y - ta.Y)) / 2f;
				global::System.Numerics.Vector3? vertexNormal = ((nrm == null) ? ((global::System.Numerics.Vector3?)null) : new global::System.Numerics.Vector3?(nrm[num] + nrm[num2] + nrm[num3]));
				if (vertexNormal.HasValue)
				{
					global::System.Numerics.Vector3 valueOrDefault2 = vertexNormal.GetValueOrDefault();
					if (matrix4x.HasValue)
					{
						Matrix4x4 valueOrDefault3 = matrix4x.GetValueOrDefault();
						vertexNormal = global::System.Numerics.Vector3.TransformNormal(valueOrDefault2, valueOrDefault3);
					}
				}
				propLook.Tris.Add(new LookTri
				{
					A = vector,
					B = vector2,
					C = vector3,
					N = Facing(vector, vector2, vector3, vertexNormal),
					Ta = ta,
					Tb = tb,
					Tc = tc,
					Pa = Pal(num),
					Pb = Pal(num2),
					Pc = Pal(num3),
					Tex = value2,
					Decal = decal,
					WorldPerUv = ((num5 > 1E-12f) ? MathF.Sqrt(num4 / num5) : 10000f)
				});
			}
			global::System.Numerics.Vector3 Pal(int v)
			{
				if (pal.HasValue)
				{
					(byte[], int, int) valueOrDefault4 = pal.GetValueOrDefault();
					if (cols != null && v < cols.Length)
					{
						int num6 = Math.Clamp(cols[v], 0, valueOrDefault4.Item2 - 1);
						int num7 = (Math.Clamp(tint, 0, valueOrDefault4.Item3 - 1) * valueOrDefault4.Item2 + num6) * 4;
						return new global::System.Numerics.Vector3((int)valueOrDefault4.Item1[num7 + 2], (int)valueOrDefault4.Item1[num7 + 1], (int)valueOrDefault4.Item1[num7]) / 255f;
					}
				}
				return global::System.Numerics.Vector3.One;
			}
		}
		propLook.Build();
		return propLook;
		Texture? Find(string tn)
		{
			return In(dr.ShaderGroup?.TextureDictionary, tn) ?? In(Ytd(model + "+hifr.ytd")?.TextureDict, tn) ?? In(Ytd(model + "+hidr.ytd")?.TextureDict, tn) ?? (from f in chain.SelectMany((string t) => new string[2]
				{
					t + "+hi.ytd",
					t + ".ytd"
				})
				select In(Ytd(f)?.TextureDict, tn)).FirstOrDefault((Texture x) => x != null);
		}
		static Texture? In(TextureDictionary? td, string tn)
		{
			return td?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase));
		}
		YtdFile? Ytd(string f)
		{
			if (ytds.TryGetValue(f, out YtdFile value3))
			{
				return value3;
			}
			byte[] array3 = b.Read(f);
			if (array3 != null)
			{
				try
				{
					value3 = new YtdFile();
					value3.Load(array3);
				}
				catch
				{
					value3 = null;
				}
			}
			return ytds[f] = value3;
		}
	}

	private static byte[]? VertexBlue(DrawableGeometry g)
	{
		VertexData vertexData = g.VertexData;
		VertexDeclaration vertexDeclaration = vertexData?.Info;
		if (vertexData?.VertexBytes == null || vertexDeclaration == null || ((vertexDeclaration.Flags >> 4) & 1) == 0)
		{
			return null;
		}
		int componentOffset = vertexDeclaration.GetComponentOffset(4);
		if (componentOffset < 0 || componentOffset + 4 > vertexData.VertexStride)
		{
			return null;
		}
		byte[] array = new byte[vertexData.VertexCount];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = vertexData.VertexBytes[i * vertexData.VertexStride + componentOffset + 2];
		}
		return array;
	}

	private static int BakeProps(ArenaBase b, LodIndex ix, string coreDir, string outDir, ArenaBuilder.Report rep, Action<string>? log, bool world = false)
	{
		string lodDir = Path.Combine(coreDir, "lod");
		Dictionary<string, byte[]> over = Directory.EnumerateFiles(outDir).ToDictionary((string f) => Path.GetFileName(f), File.ReadAllBytes, StringComparer.OrdinalIgnoreCase);
		ArenaBase custom = ArenaBase.OpenFolder(coreDir, over);
		HashSet<string> touched = new HashSet<string>(ix.Inst.Select((PropInst i) => i.A).Distinct(StringComparer.OrdinalIgnoreCase).Where(Touched), StringComparer.OrdinalIgnoreCase);
		if (touched.Count == 0)
		{
			return 0;
		}
		Dictionary<(string, int, bool), PropLook?> looks = new Dictionary<(string, int, bool), PropLook>();
		Dictionary<string, (global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi)> boxes = new Dictionary<string, (global::System.Numerics.Vector3, global::System.Numerics.Vector3)>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in touched)
		{
			if (b.Archetypes.TryGetValue(JenkHash.GenHash(item.ToLowerInvariant()), out Archetype value))
			{
				CBaseArchetypeDef baseArchetypeDef = value._BaseArchetypeDef;
				boxes[item] = (new global::System.Numerics.Vector3(baseArchetypeDef.bbMin.X, baseArchetypeDef.bbMin.Y, baseArchetypeDef.bbMin.Z) - new global::System.Numerics.Vector3(0.4f), new global::System.Numerics.Vector3(baseArchetypeDef.bbMax.X, baseArchetypeDef.bbMax.Y, baseArchetypeDef.bbMax.Z) + new global::System.Numerics.Vector3(0.4f));
			}
		}
		List<(PropInst, global::System.Numerics.Vector3, global::System.Numerics.Quaternion, global::System.Numerics.Quaternion)> source = ix.Inst.Where((PropInst i) => touched.Contains(i.A) && boxes.ContainsKey(i.A)).Select((PropInst i) =>
		{
			global::System.Numerics.Quaternion quaternion = new global::System.Numerics.Quaternion(i.Q[0], i.Q[1], i.Q[2], i.Q[3]);
			if (quaternion != global::System.Numerics.Quaternion.Identity)
			{
				quaternion = global::System.Numerics.Quaternion.Inverse(quaternion);
			}
			quaternion = global::System.Numerics.Quaternion.Normalize(quaternion);
			return (i: i, p: new global::System.Numerics.Vector3(i.P[0], i.P[1], i.P[2]), q: quaternion, inv: global::System.Numerics.Quaternion.Inverse(quaternion));
		}).ToList();
		Dictionary<string, YddFile?> ydds = new Dictionary<string, YddFile>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, YtdFile?> ytds = new Dictionary<string, YtdFile>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, Dictionary<uint, List<Texture>>> dictionary = new Dictionary<string, Dictionary<uint, List<Texture>>>(StringComparer.OrdinalIgnoreCase);
		int num = 0;
		int num2 = 0;
		string key2;
		foreach (LodRef item2 in from r in ix.Lods
			where r.Of.Any(touched.Contains)
			group r by (Hash: r.Hash, Ydd: r.Ydd) into g
			select g.First())
		{
			YddFile yddFile = Ydd(item2.Ydd);
			if (yddFile?.Dict == null || !yddFile.Dict.TryGetValue(item2.Hash, out var value2))
			{
				if (yddFile != null)
				{
					rep.Warnings.Add($"lod: в {item2.Ydd}.ydd нет 0x{item2.Hash:X8}");
				}
				continue;
			}
			Matrix4x4 matrix = WorldMatrix(item2);
			global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(value2.BoundingBoxMin.X, value2.BoundingBoxMin.Y, value2.BoundingBoxMin.Z);
			global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(value2.BoundingBoxMax.X, value2.BoundingBoxMax.Y, value2.BoundingBoxMax.Z);
			global::System.Numerics.Vector3 wlo = new global::System.Numerics.Vector3(float.MaxValue);
			global::System.Numerics.Vector3 whi = new global::System.Numerics.Vector3(float.MinValue);
			for (int num3 = 0; num3 < 8; num3++)
			{
				global::System.Numerics.Vector3 value3 = global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(((num3 & 1) != 0) ? vector2.X : vector.X, ((num3 & 2) != 0) ? vector2.Y : vector.Y, ((num3 & 4) != 0) ? vector2.Z : vector.Z), matrix);
				wlo = global::System.Numerics.Vector3.Min(wlo, value3);
				whi = global::System.Numerics.Vector3.Max(whi, value3);
			}
			wlo -= new global::System.Numerics.Vector3(2f);
			whi += new global::System.Numerics.Vector3(2f);
			List<(PropInst, global::System.Numerics.Vector3, global::System.Numerics.Quaternion, global::System.Numerics.Quaternion)> list = source.Where(((PropInst i, global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Quaternion inv) i) => i.p.X >= wlo.X && i.p.Y >= wlo.Y && i.p.Z >= wlo.Z && i.p.X <= whi.X && i.p.Y <= whi.Y && i.p.Z <= whi.Z).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			ShaderFX[] array = value2.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
			Dictionary<string, SwatchTex> dictionary2 = new Dictionary<string, SwatchTex>(StringComparer.OrdinalIgnoreCase);
			DrawableModel[] array2 = ArenaSceneExporter.HighestModels(value2);
			for (int num4 = 0; num4 < array2.Length; num4++)
			{
				DrawableGeometry[] array3 = array2[num4].Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry drawableGeometry in array3)
				{
					ShaderFX shaderFX = ((drawableGeometry.ShaderID < array.Length) ? array[drawableGeometry.ShaderID] : null);
					if (shaderFX == null || ArenaBuilder.IsEmissive(shaderFX))
					{
						continue;
					}
					string text = ArenaSceneExporter.ShaderParams(shaderFX).Tex("DiffuseSampler");
					if (string.IsNullOrEmpty(text) || text.Equals("givemechecker", StringComparison.OrdinalIgnoreCase) || !ReadGeometry(drawableGeometry, out global::System.Numerics.Vector3[] pos, out global::System.Numerics.Vector2[] uv, out int[] idx, out global::System.Numerics.Vector3[] nrm))
					{
						continue;
					}
					if (!dictionary2.TryGetValue(text, out var value4))
					{
						Texture texture = LodTex(value2, item2.Txd, text);
						if (texture == null)
						{
							rep.Warnings.Add($"lod: {item2.Ydd} 0x{item2.Hash:X8} - нет текстуры {text}");
							continue;
						}
						value4 = (dictionary2[text] = new SwatchTex
						{
							Src = texture
						});
					}
					int width = value4.Src.Width;
					int height = value4.Src.Height;
					for (int num6 = 0; num6 + 2 < idx.Length; num6 += 3)
					{
						global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Transform(pos[idx[num6]], matrix);
						global::System.Numerics.Vector3 vector4 = global::System.Numerics.Vector3.Transform(pos[idx[num6 + 1]], matrix);
						global::System.Numerics.Vector3 vector5 = global::System.Numerics.Vector3.Transform(pos[idx[num6 + 2]], matrix);
						float num7 = global::System.Numerics.Vector3.Cross(vector4 - vector3, vector5 - vector3).Length() / 2f;
						if (num7 < 1E-06f)
						{
							continue;
						}
						global::System.Numerics.Vector2 vector6 = uv[idx[num6]];
						global::System.Numerics.Vector2 vector7 = uv[idx[num6 + 1]];
						global::System.Numerics.Vector2 vector8 = uv[idx[num6 + 2]];
						global::System.Numerics.Vector2 vector9 = (vector6 + vector7 + vector8) / 3f;
						int num8 = ((int)MathF.Floor(vector9.X * (float)width) % width + width) % width;
						int num9 = ((int)MathF.Floor(vector9.Y * (float)height) % height + height) % height;
						float num10 = MathF.Abs((vector7.X - vector6.X) * (vector8.Y - vector6.Y) - (vector8.X - vector6.X) * (vector7.Y - vector6.Y)) / 2f * (float)width * (float)height;
						global::System.Numerics.Vector3 vector10 = (vector3 + vector4 + vector5) / 3f;
						int num11 = -1;
						for (int num12 = 0; num12 < list.Count; num12++)
						{
							if (num11 >= 0)
							{
								break;
							}
							global::System.Numerics.Vector3 vector11 = global::System.Numerics.Vector3.Transform(vector10 - list[num12].Item2, list[num12].Item4);
							var (vector12, vector13) = boxes[list[num12].Item1.A];
							if (vector11.X >= vector12.X && vector11.Y >= vector12.Y && vector11.Z >= vector12.Z && vector11.X <= vector13.X && vector11.Y <= vector13.Y && vector11.Z <= vector13.Z)
							{
								num11 = num12;
							}
						}
						if (num11 < 0 || num10 >= 1f)
						{
							if (num11 >= 0)
							{
								num2++;
							}
							MarkTexels(value4.Foreign, width, height, vector6, vector7, vector8);
							continue;
						}
						(PropInst, global::System.Numerics.Vector3, global::System.Numerics.Quaternion, global::System.Numerics.Quaternion) tuple2 = list[num11];
						PropLook propLook = Look(tuple2.Item1.A, tuple2.Item1.Tint, mine: true);
						PropLook propLook2 = Look(tuple2.Item1.A, tuple2.Item1.Tint, mine: false);
						if (propLook == null)
						{
							continue;
						}
						global::System.Numerics.Vector3 vector14 = global::System.Numerics.Vector3.Transform(vector3 - tuple2.Item2, tuple2.Item4);
						global::System.Numerics.Vector3 vector15 = global::System.Numerics.Vector3.Transform(vector4 - tuple2.Item2, tuple2.Item4);
						global::System.Numerics.Vector3 vector16 = global::System.Numerics.Vector3.Transform(vector5 - tuple2.Item2, tuple2.Item4);
						global::System.Numerics.Vector3? vertexNormal = ((nrm == null) ? ((global::System.Numerics.Vector3?)null) : new global::System.Numerics.Vector3?(global::System.Numerics.Vector3.Transform(global::System.Numerics.Vector3.TransformNormal(nrm[idx[num6]] + nrm[idx[num6 + 1]] + nrm[idx[num6 + 2]], matrix), tuple2.Item4)));
						global::System.Numerics.Vector3 n = Facing(vector14, vector15, vector16, vertexNormal);
						if (!value4.Sw.TryGetValue((num8, num9), out Swatch value5))
						{
							Dictionary<(int, int), Swatch> sw = value4.Sw;
							(int, int) key = (num8, num9);
							Swatch swatch = new Swatch
							{
								X = num8,
								Y = num9
							};
							value5 = swatch;
							sw[key] = swatch;
						}
						float step = Math.Clamp(MathF.Sqrt(num7) / 2f, 0.05f, 0.5f);
						global::System.Numerics.Vector3[] propSamples = PropSamples;
						for (int num13 = 0; num13 < propSamples.Length; num13++)
						{
							global::System.Numerics.Vector3 vector17 = propSamples[num13];
							global::System.Numerics.Vector3 p = vector14 * vector17.X + vector15 * vector17.Y + vector16 * vector17.Z;
							global::System.Numerics.Vector3? vector18 = propLook.Look(p, n, step);
							if (vector18.HasValue)
							{
								global::System.Numerics.Vector3 vector19 = propLook2?.Look(p, n, step) ?? value4.Color(num8, num9);
								global::System.Numerics.Vector3 vector20 = vector18.Value - vector19;
								float num14 = Math.Max(MathF.Abs(vector20.X), Math.Max(MathF.Abs(vector20.Y), MathF.Abs(vector20.Z)));
								float num15 = num7 / (float)PropSamples.Length;
								value5.Mine += vector18.Value * num15;
								value5.Vanilla += vector19 * num15;
								value5.Area += num15;
								value5.Changed += num15 * Math.Clamp((num14 - 6f) / 10f, 0f, 1f);
							}
						}
					}
				}
			}
			foreach (KeyValuePair<string, SwatchTex> item3 in dictionary2)
			{
				item3.Deconstruct(out key2, out var value6);
				string text2 = key2;
				SwatchTex swatchTex2 = value6;
				Texture src = swatchTex2.Src;
				Dictionary<(int, int), Swatch> sw2 = swatchTex2.Sw;
				HashSet<int> foreign = swatchTex2.Foreign;
				Dictionary<(int, int), Swatch> dictionary3 = sw2;
				Texture texture2 = src;
				List<Swatch> list2 = dictionary3.Values.Where((Swatch swatch2) => swatch2.Area > 0f && swatch2.Changed / swatch2.Area > 0.02f).ToList();
				if (list2.Count == 0)
				{
					continue;
				}
				int w = texture2.Width;
				int h = texture2.Height;
				byte[] array4;
				try
				{
					array4 = swatchTex2.Pixels();
				}
				catch (Exception ex)
				{
					rep.Warnings.Add("lod: " + text2 + " не читается - " + ex.Message);
					continue;
				}
				byte[] array5 = (byte[])array4.Clone();
				List<Swatch> source2 = dictionary3.Values.ToList();
				foreach (Swatch s in list2)
				{
					int num16 = (s.Y * w + s.X) * 4;
					global::System.Numerics.Vector3 vector21 = SwatchTarget(new global::System.Numerics.Vector3((int)array4[num16 + 2], (int)array4[num16 + 1], (int)array4[num16]), s.Mine / s.Area, s.Vanilla / s.Area, s.Changed / s.Area);
					for (int num17 = -3; num17 <= 3; num17++)
					{
						for (int num18 = -3; num18 <= 3; num18++)
						{
							int x = ((s.X + num18) % w + w) % w;
							int yy = ((s.Y + num17) % h + h) % h;
							int num19 = yy * w + x;
							if (!foreign.Contains(num19))
							{
								int d2 = num18 * num18 + num17 * num17;
								if (!source2.Any((Swatch q) => q != s && WrapDist2(q.X, q.Y, x, yy, w, h) < d2))
								{
									int num20 = num19 * 4;
									array5[num20 + 2] = (byte)Math.Clamp(MathF.Round(vector21.X), 0f, 255f);
									array5[num20 + 1] = (byte)Math.Clamp(MathF.Round(vector21.Y), 0f, 255f);
									array5[num20] = (byte)Math.Clamp(MathF.Round(vector21.Z), 0f, 255f);
								}
							}
						}
					}
				}
				Texture texture3 = new Texture
				{
					Name = texture2.Name,
					NameHash = texture2.NameHash,
					UsageData = texture2.UsageData,
					ExtraFlags = texture2.ExtraFlags,
					Unknown_32h = texture2.Unknown_32h,
					Width = texture2.Width,
					Height = texture2.Height,
					Depth = 1,
					Format = texture2.Format,
					Levels = texture2.Levels,
					Stride = texture2.Stride
				};
				ArenaBuilder.Encode(texture3, array5, w, h, forceDxt: false, null, best: true);
				if (!dictionary.TryGetValue(item2.Ydd, out var value7))
				{
					value7 = (dictionary[item2.Ydd] = new Dictionary<uint, List<Texture>>());
				}
				if (!value7.TryGetValue(item2.Hash, out var value8))
				{
					value8 = (value7[item2.Hash] = new List<Texture>());
				}
				value8.Add(texture3);
				num++;
				log?.Invoke($"lod: {item2.Ydd} 0x{item2.Hash:X8} {text2} - образцов {list2.Count} из {dictionary3.Count} ({string.Join(",", list.Select(((PropInst i, global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Quaternion inv) u) => u.i.A).Distinct())} x{list.Count})");
			}
		}
		if (num2 > 0 && !world)
		{
			rep.Warnings.Add($"lod: {num2} граней пропов с настоящей развёрткой не тронуты");
		}
		foreach (KeyValuePair<string, Dictionary<uint, List<Texture>>> item4 in dictionary)
		{
			item4.Deconstruct(out key2, out var value9);
			string text3 = key2;
			Dictionary<uint, List<Texture>> dictionary5 = value9;
			try
			{
				File.WriteAllBytes(Path.Combine(outDir, text3 + ".ydd"), EmbedInYdd(Ydd(text3), dictionary5, ownFiles: true));
				if (!rep.Files.Contains(text3 + ".ydd", StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(text3 + ".ydd");
				}
			}
			catch (Exception ex2)
			{
				rep.Warnings.Add("lod: " + text3 + ".ydd - " + ex2.Message);
				num -= dictionary5.Values.Sum((List<Texture> l) => l.Count);
			}
		}
		rep.LodTextures += Math.Max(0, num);
		return Math.Max(0, num);
		Texture? LodTex(Drawable drawable, string txd, string tn)
		{
			Texture texture4 = drawable.ShaderGroup?.TextureDictionary?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase));
			if (texture4 != null)
			{
				return texture4;
			}
			int num21 = 0;
			while (!string.IsNullOrEmpty(txd) && num21 < 8)
			{
				if (!ytds.TryGetValue(txd, out YtdFile value10))
				{
					value10 = null;
					byte[] array6 = ReadLod(txd + ".ytd");
					if (array6 != null)
					{
						try
						{
							value10 = new YtdFile();
							value10.Load(array6);
						}
						catch
						{
							value10 = null;
						}
					}
					ytds[txd] = value10;
				}
				Texture texture5 = value10?.TextureDict?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase));
				if (texture5 != null)
				{
					return texture5;
				}
				if (!ix.Parents.TryGetValue(txd, out string value11))
				{
					break;
				}
				txd = value11;
				num21++;
			}
			return null;
		}
		PropLook? Look(string m, int tint, bool mine)
		{
			if (looks.TryGetValue((m, tint, mine), out PropLook value10))
			{
				return value10;
			}
			try
			{
				value10 = LookOf(mine ? custom : b, m, tint);
			}
			catch (Exception ex3)
			{
				rep.Warnings.Add("lod: " + m + " - " + ex3.Message);
				value10 = null;
			}
			return looks[(m, tint, mine)] = value10;
		}
		byte[]? ReadLod(string file)
		{
			if (!over.TryGetValue(file, out var value10))
			{
				if (!File.Exists(Path.Combine(lodDir, file)))
				{
					return null;
				}
				return File.ReadAllBytes(Path.Combine(lodDir, file));
			}
			return value10;
		}
		bool Touched(string m)
		{
			if (over.ContainsKey(m + ".yft") || over.ContainsKey(m + ".ydr") || over.ContainsKey(m + "+hifr.ytd") || over.ContainsKey(m + "+hidr.ytd"))
			{
				return true;
			}
			if (!b.Archetypes.TryGetValue(JenkHash.GenHash(m.ToLowerInvariant()), out Archetype value10))
			{
				return false;
			}
			return b.TxdChain(b.NameOf(value10._BaseArchetypeDef.textureDictionary.Hash)).Any((string t) => over.ContainsKey(t + ".ytd") || over.ContainsKey(t + "+hi.ytd"));
		}
		YddFile? Ydd(string name)
		{
			if (ydds.TryGetValue(name, out YddFile value10))
			{
				return value10;
			}
			value10 = null;
			byte[] array6 = ReadLod(name + ".ydd");
			if (array6 != null)
			{
				try
				{
					value10 = new YddFile();
					value10.Load(array6);
				}
				catch (Exception ex3)
				{
					rep.Warnings.Add("lod: " + name + ".ydd - " + ex3.Message);
					value10 = null;
				}
			}
			else
			{
				rep.Warnings.Add("lod: нет " + name + ".ydd");
			}
			return ydds[name] = value10;
		}
	}

	private static global::System.Numerics.Vector3 SwatchTarget(global::System.Numerics.Vector3 orig, global::System.Numerics.Vector3 mine, global::System.Numerics.Vector3 vanilla, float changed)
	{
		float num = Luma(orig);
		float num2 = Luma(vanilla);
		float num3 = ((num2 < 4f) ? 1f : Math.Clamp(num / num2, 0.6f, 1.8f));
		global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Clamp(mine * num3, global::System.Numerics.Vector3.Zero, new global::System.Numerics.Vector3(255f));
		return global::System.Numerics.Vector3.Lerp(orig, value, Math.Clamp(changed * 2f, 0f, 1f));
	}

	private static float Luma(global::System.Numerics.Vector3 c)
	{
		return 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
	}

	private static int WrapDist2(int ax, int ay, int bx, int by, int w, int h)
	{
		int num = Math.Abs(ax - bx);
		int num2 = Math.Abs(ay - by);
		num = Math.Min(num, w - num);
		num2 = Math.Min(num2, h - num2);
		return num * num + num2 * num2;
	}

	private static void MarkTexels(HashSet<int> set, int w, int h, global::System.Numerics.Vector2 ua, global::System.Numerics.Vector2 ub, global::System.Numerics.Vector2 uc)
	{
		float num = Math.Min(ua.X, Math.Min(ub.X, uc.X)) * (float)w;
		float num2 = Math.Max(ua.X, Math.Max(ub.X, uc.X)) * (float)w;
		float num3 = Math.Min(ua.Y, Math.Min(ub.Y, uc.Y)) * (float)h;
		float num4 = Math.Max(ua.Y, Math.Max(ub.Y, uc.Y)) * (float)h;
		if ((num2 - num) * (num4 - num3) > 4f * (float)w * (float)h)
		{
			return;
		}
		for (int i = (int)MathF.Floor(num3) - 1; i <= (int)MathF.Ceiling(num4); i++)
		{
			for (int j = (int)MathF.Floor(num) - 1; j <= (int)MathF.Ceiling(num2); j++)
			{
				set.Add((i % h + h) % h * w + (j % w + w) % w);
			}
		}
	}

	private static HashSet<int> TiledSplitRefs(List<LodTri> tris, bool[] solo, HdSet hd, bool[][] accept)
	{
		HashSet<int> hashSet = new HashSet<int>();
		foreach (IGrouping<int, LodTri> item in from t in tris
			group t by t.Ref)
		{
			if (solo[item.Key])
			{
				var (list, num) = TileSamples(item, hd, accept);
				if (list.Count != 0 && (list.Count < 8 || list.Count * 5 < num * 2 || !(FaceMap.Fit(list).Replace <= 0.5f)))
				{
					hashSet.Add(item.Key);
				}
			}
		}
		return hashSet;
	}

	private static (List<(global::System.Numerics.Vector3 e, global::System.Numerics.Vector3 o)> samples, int all) TileSamples(IEnumerable<LodTri> tris, HdSet hd, bool[][] accept)
	{
		global::System.Numerics.Vector3 bg = new global::System.Numerics.Vector3(128f);
		List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
		int num = 0;
		foreach (LodTri tri in tris)
		{
			HdSet.View view = new HdSet.View(hd, tri.N, accept[tri.Ref]);
			float num2 = global::System.Numerics.Vector3.Cross(tri.B - tri.A, tri.C - tri.A).Length() / 2f;
			int num3 = Math.Clamp((int)MathF.Sqrt(num2 / 2f), 1, 6);
			float step = Math.Clamp(MathF.Sqrt(num2) / (float)(num3 + 1), 0.1f, 2f);
			for (int i = 0; i < num3; i++)
			{
				for (int j = 0; j < num3; j++)
				{
					float num4 = ((float)i + 0.5f) / (float)num3;
					float num5 = ((float)j + 0.5f) / (float)num3;
					if (num4 + num5 > 1f)
					{
						num4 = 1f - num4;
						num5 = 1f - num5;
					}
					hd.Query(tri.A + (tri.B - tri.A) * num4 + (tri.C - tri.A) * num5, tri.N, view);
					if (view.Hits.Count == 0)
					{
						continue;
					}
					num++;
					if (hd.Differs(view.Hits))
					{
						global::System.Numerics.Vector3 item = hd.Composite(view.Hits, 2, step, bg, out var cover);
						if (!(cover < 0.05f))
						{
							list.Add((item, hd.Composite(view.Hits, 1, step, bg)));
						}
					}
				}
			}
		}
		return (samples: list, all: num);
	}

	private static List<SplitPanel> TiledPanels(List<LodTri> tris, byte[] px, int w, int h, HdSet hd, bool[][] accept, Action<string>? log, string tn)
	{
		TiledJob tiledJob = TiledPrepare(tris, px, w, h, tn);
		TiledBake(new TiledJob[1] { tiledJob }, hd, accept);
		return TiledFinish(tiledJob, hd, accept, log);
	}

	private static TiledJob TiledPrepare(List<LodTri> tris, byte[] px, int w, int h, string tn)
	{
		int[] panel = Panels(tris);
		List<List<int>> list = (from i in Enumerable.Range(0, tris.Count)
			group i by panel[i] into g
			select g.ToList()).ToList();
		return new TiledJob
		{
			Tris = tris,
			Groups = list,
			Mips = new Mips(px, w, h),
			W = w,
			H = h,
			Tn = tn,
			Res = new TiledPiece[list.Count]
		};
	}

	private static void TiledBake(IReadOnlyList<TiledJob> jobs, HdSet hd, bool[][] accept)
	{
		List<(TiledJob, int, int)> list = new List<(TiledJob, int, int)>();
		foreach (TiledJob job in jobs)
		{
			for (int i = 0; i < job.Groups.Count; i++)
			{
				list.Add((job, i, job.Groups[i].Count));
			}
		}
		list.Sort(((TiledJob job, int gi, int size) a, (TiledJob job, int gi, int size) b) => b.size.CompareTo(a.size));
		ParallelOptions parallelOptions = new ParallelOptions
		{
			MaxDegreeOfParallelism = HeavyWork.Workers
		};
		Parallel.ForEach(Partitioner.Create(list, loadBalance: true), parallelOptions, ((TiledJob job, int gi, int size) item) =>
		{
			var (j, _, _) = item;
			if (Volatile.Read(in j.Error) != null)
			{
				return;
			}
			try
			{
				j.Res[item.gi] = BakeTiledPiece(j.Groups[item.gi].Select((int index) => j.Tris[index]).ToList(), j.Mips, j.W, j.H, hd, accept, null);
			}
			catch (Exception value)
			{
				Interlocked.CompareExchange(ref j.Error, value, null);
			}
		});
	}

	private static List<SplitPanel> TiledFinish(TiledJob job, HdSet hd, bool[][] accept, Action<string>? log)
	{
		if (job.Error != null)
		{
			ExceptionDispatchInfo.Capture(job.Error).Throw();
		}
		List<LodTri> tris = job.Tris;
		List<List<int>> groups = job.Groups;
		Mips mips = job.Mips;
		TiledPiece[] res = job.Res;
		int w = job.W;
		int h = job.H;
		string tn = job.Tn;
		int h2 = h;
		int w2 = w;
		TiledPiece[] array = res;
		Mips mips2 = mips;
		List<List<int>> list = groups;
		List<LodTri> tris2 = tris;
		Dictionary<(int, int, int), List<int>> dictionary = new Dictionary<(int, int, int), List<int>>();
		int j;
		for (int i = 0; i < list.Count; i++)
		{
			foreach (int item in list[i])
			{
				global::System.Numerics.Vector3[] array2 = new global::System.Numerics.Vector3[3]
				{
					tris2[item].A,
					tris2[item].B,
					tris2[item].C
				};
				for (j = 0; j < array2.Length; j++)
				{
					(int, int, int) key = Key(array2[j]);
					if (!dictionary.TryGetValue(key, out var value))
					{
						value = (dictionary[key] = new List<int>());
					}
					if (value.Count != 0)
					{
						List<int> list3 = value;
						if (list3[list3.Count - 1] == i)
						{
							continue;
						}
					}
					value.Add(i);
				}
			}
		}
		int num = 0;
		for (int k = 0; k < 3; k++)
		{
			List<(int, FaceMap)> list4 = new List<(int, FaceMap)>();
			for (int l = 0; l < list.Count; l++)
			{
				if (array[l].SeenTex > 0 || array[l].Changed)
				{
					continue;
				}
				LodTri lodTri = tris2[list[l][0]];
				Dictionary<int, int> dictionary2 = new Dictionary<int, int>();
				foreach (var item2 in list[l].SelectMany((int index) => new global::System.Numerics.Vector3[3]
				{
					tris2[index].A,
					tris2[index].B,
					tris2[index].C
				}).Select(Key).Distinct())
				{
					foreach (int item3 in dictionary[item2])
					{
						if (item3 != l && tris2[list[item3][0]].Ref == lodTri.Ref)
						{
							dictionary2[item3] = dictionary2.GetValueOrDefault(item3) + 1;
						}
					}
				}
				int num2 = -1;
				foreach (KeyValuePair<int, int> item4 in dictionary2)
				{
					item4.Deconstruct(out j, out var value2);
					int num3 = j;
					if (value2 >= 2 && array[num3].Changed)
					{
						FaceMap? map = array[num3].Map;
						if (map.HasValue && map.GetValueOrDefault().Replace < 0.5f && Wall(tris2[list[num3][0]].N) == Wall(lodTri.N) && (num2 < 0 || array[num3].CellsIn > array[num2].CellsIn))
						{
							num2 = num3;
						}
					}
				}
				if (num2 >= 0)
				{
					list4.Add((l, array[num2].Map.Value));
				}
			}
			if (list4.Count == 0)
			{
				break;
			}
			foreach (var (num4, value3) in list4)
			{
				array[num4] = BakeTiledPiece(list[num4].Select((int index) => tris2[index]).ToList(), mips2, w2, h2, hd, accept, value3);
				num++;
			}
		}
		List<SplitPanel> list5 = (from r in array
			where r.Changed
			select r.Panel).ToList();
		long value4 = list5.Sum((SplitPanel p) => (long)p.SW * (long)p.SH);
		log?.Invoke($"lod: {tn} - плиточный материал своими кусками: панелей {list5.Count} из {list.Count} (слепых по соседу {num}), текселей {value4}");
		return list5;
		static (int, int, int) Key(global::System.Numerics.Vector3 p)
		{
			return ((int)MathF.Round(p.X * 100f), (int)MathF.Round(p.Y * 100f), (int)MathF.Round(p.Z * 100f));
		}
		static bool Wall(global::System.Numerics.Vector3 n)
		{
			return MathF.Abs(n.Z) < 0.7f;
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static TiledPiece BakeTiledPiece(List<LodTri> pt, Mips mips, int w, int h, HdSet hd, bool[][] accept, FaceMap? borrowed)
	{
		TiledPiece tiledPiece = new TiledPiece();
		SplitPanel panel = tiledPiece.Panel;
		panel.Tris.AddRange(pt);
		global::System.Numerics.Vector2 vector = new global::System.Numerics.Vector2(w, h);
		int count = pt.Count;
		global::System.Numerics.Vector2[] array = new global::System.Numerics.Vector2[count];
		global::System.Numerics.Vector2[] array2 = new global::System.Numerics.Vector2[count];
		global::System.Numerics.Vector2[] array3 = new global::System.Numerics.Vector2[count];
		global::System.Numerics.Vector2 value = new global::System.Numerics.Vector2(float.MaxValue);
		global::System.Numerics.Vector2 value2 = new global::System.Numerics.Vector2(float.MinValue);
		float num = 0f;
		float num2 = 0f;
		for (int i = 0; i < count; i++)
		{
			array[i] = pt[i].Ta * vector;
			array2[i] = pt[i].Tb * vector;
			array3[i] = pt[i].Tc * vector;
			value = global::System.Numerics.Vector2.Min(value, global::System.Numerics.Vector2.Min(array[i], global::System.Numerics.Vector2.Min(array2[i], array3[i])));
			value2 = global::System.Numerics.Vector2.Max(value2, global::System.Numerics.Vector2.Max(array[i], global::System.Numerics.Vector2.Max(array2[i], array3[i])));
			(float lx, float ly) tuple = TexelAxes(pt[i], w, h);
			float item = tuple.lx;
			float item2 = tuple.ly;
			num = Math.Max(num, item);
			num2 = Math.Max(num2, item2);
		}
		float num3 = Math.Min((num > 0f) ? (num / 0.15f) : 1f, 8f);
		float num4 = Math.Min((num2 > 0f) ? (num2 / 0.15f) : 1f, 8f);
		panel.X0 = (int)MathF.Floor(value.X - 2f / num3);
		panel.Y0 = (int)MathF.Floor(value.Y - 2f / num4);
		panel.CW = Math.Max(1, (int)MathF.Ceiling(value2.X + 2f / num3) - panel.X0);
		panel.CH = Math.Max(1, (int)MathF.Ceiling(value2.Y + 2f / num4) - panel.Y0);
		panel.KX = Math.Min(num3, 512f / (float)panel.CW);
		panel.KY = Math.Min(num4, 512f / (float)panel.CH);
		int sW = panel.SW;
		int sH = panel.SH;
		num3 = panel.KX;
		num4 = panel.KY;
		float num5 = MathF.Max(0f, MathF.Log2(1f / Math.Max(num3, num4)));
		float num6 = MathF.Pow(2f, MathF.Round(num5));
		int num7 = Math.Clamp((int)MathF.Ceiling(1f / num3 / num6), 1, 8);
		int num8 = Math.Clamp((int)MathF.Ceiling(1f / num4 / num6), 1, 8);
		byte[] array4 = new byte[sW * sH * 4];
		global::System.Numerics.Vector3[] array5 = new global::System.Numerics.Vector3[sW * sH];
		for (int j = 0; j < sH; j++)
		{
			for (int k = 0; k < sW; k++)
			{
				global::System.Numerics.Vector4 zero = global::System.Numerics.Vector4.Zero;
				for (int l = 0; l < num8; l++)
				{
					for (int m = 0; m < num7; m++)
					{
						global::System.Numerics.Vector2 vector2 = new global::System.Numerics.Vector2((float)panel.X0 + ((float)k + ((float)m + 0.5f) / (float)num7) / num3, (float)panel.Y0 + ((float)j + ((float)l + 0.5f) / (float)num8) / num4);
						zero += mips.Sample(vector2 / vector, num5);
					}
				}
				zero /= (float)(num7 * num8);
				int num9 = (j * sW + k) * 4;
				array4[num9] = (byte)Math.Clamp(MathF.Round(zero.Z), 0f, 255f);
				array4[num9 + 1] = (byte)Math.Clamp(MathF.Round(zero.Y), 0f, 255f);
				array4[num9 + 2] = (byte)Math.Clamp(MathF.Round(zero.X), 0f, 255f);
				array4[num9 + 3] = (byte)Math.Clamp(MathF.Round(zero.W), 0f, 255f);
				array5[j * sW + k] = new global::System.Numerics.Vector3(zero.X, zero.Y, zero.Z);
			}
		}
		panel.Img = array4;
		if (borrowed.HasValue)
		{
			FaceMap valueOrDefault = borrowed.GetValueOrDefault();
			for (int n = 0; n < array5.Length; n++)
			{
				Put(array4, n, valueOrDefault.Map(array5[n]));
			}
			tiledPiece.CellsIn = sW * sH;
			tiledPiece.Map = valueOrDefault;
			return tiledPiece;
		}
		HdSet.View[] array6 = new HdSet.View[count];
		float step = MathF.Sqrt(num / num3 * (num2 / num4)) / 2f;
		global::System.Numerics.Vector2[] array7 = new global::System.Numerics.Vector2[4]
		{
			new global::System.Numerics.Vector2(0.25f, 0.25f),
			new global::System.Numerics.Vector2(0.75f, 0.25f),
			new global::System.Numerics.Vector2(0.25f, 0.75f),
			new global::System.Numerics.Vector2(0.75f, 0.75f)
		};
		List<(int, global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, float, int)> list = new List<(int, global::System.Numerics.Vector3, global::System.Numerics.Vector3, float, float, int)>();
		List<int> list2 = new List<int>();
		for (int num10 = 0; num10 < sH; num10++)
		{
			for (int num11 = 0; num11 < sW; num11++)
			{
				int num12 = num10 * sW + num11;
				global::System.Numerics.Vector3 bg = array5[num12];
				bool item3 = Locate(new global::System.Numerics.Vector2((float)panel.X0 + ((float)num11 + 0.5f) / num3, (float)panel.Y0 + ((float)num10 + 0.5f) / num4), array, array2, array3).inside;
				global::System.Numerics.Vector3 vector3 = default;
				global::System.Numerics.Vector3 vector4 = default;
				int num13 = 0;
				int num14 = 0;
				int num15 = -1;
				global::System.Numerics.Vector2[] array8 = array7;
				for (int num16 = 0; num16 < array8.Length; num16++)
				{
					global::System.Numerics.Vector2 vector5 = array8[num16];
					(int tri, global::System.Numerics.Vector3 bary, bool inside) tuple2 = Locate(new global::System.Numerics.Vector2((float)panel.X0 + ((float)num11 + vector5.X) / num3, (float)panel.Y0 + ((float)num10 + vector5.Y) / num4), array, array2, array3);
					int item4 = tuple2.tri;
					global::System.Numerics.Vector3 item5 = tuple2.bary;
					LodTri lodTri = pt[item4];
					ref HdSet.View reference = ref array6[item4];
					HdSet.View view = reference ?? (reference = new HdSet.View(hd, lodTri.N, accept[lodTri.Ref]));
					hd.Query(lodTri.A * item5.X + lodTri.B * item5.Y + lodTri.C * item5.Z, lodTri.N, view);
					if (view.Hits.Count == 0)
					{
						continue;
					}
					num13++;
					if (!hd.Differs(view.Hits))
					{
						continue;
					}
					global::System.Numerics.Vector3 vector6 = hd.Composite(view.Hits, 2, step, bg, out var cover);
					if (!(cover < 0.05f))
					{
						vector3 += vector6;
						vector4 += hd.Composite(view.Hits, 1, step, bg);
						if (num15 < 0)
						{
							num15 = TopTex(hd, view.Hits);
						}
						num14++;
					}
				}
				if (num13 == 0)
				{
					list2.Add(num12);
					continue;
				}
				if (item3)
				{
					tiledPiece.SeenTex++;
				}
				if (num14 == 0)
				{
					continue;
				}
				global::System.Numerics.Vector3 item6 = vector3 / num14;
				global::System.Numerics.Vector3 item7 = vector4 / num14;
				float num17 = (float)num14 / (float)num13;
				float num18 = num17 * Math.Max(MathF.Abs(item6.X - item7.X), Math.Max(MathF.Abs(item6.Y - item7.Y), MathF.Abs(item6.Z - item7.Z)));
				float num19 = (float)num13 / (float)array7.Length * Math.Clamp((num18 - 6f) / 10f, 0f, 1f);
				if (!(num19 <= 0.01f))
				{
					if (item3)
					{
						tiledPiece.CellsIn++;
					}
					list.Add((num12, item6, item7, num17, num19, num15));
				}
			}
		}
		if (list.Count == 0)
		{
			return tiledPiece;
		}
		(FaceMap all, Dictionary<int, FaceMap> byMat) tuple3 = TiledMaps(list.Select(((int ti, global::System.Numerics.Vector3 e, global::System.Numerics.Vector3 o, float f, float wgt, int mat) c) => (e: c.e, o: c.o, mat: c.mat)).ToList());
		FaceMap item8 = tuple3.all;
		Dictionary<int, FaceMap> item9 = tuple3.byMat;
		tiledPiece.Map = item8;
		foreach (var item15 in list)
		{
			int item10 = item15.Item1;
			global::System.Numerics.Vector3 item11 = item15.Item2;
			float item12 = item15.Item4;
			float item13 = item15.Item5;
			int item14 = item15.Item6;
			FaceMap faceMap = (item9.TryGetValue(item14, out var value3) ? value3 : item8);
			global::System.Numerics.Vector3 vector7 = array5[item10];
			Put(array4, item10, vector7 + (faceMap.Apply(vector7, item11) - vector7) * item12 * item13);
		}
		if (item8.Replace < 0.5f && tiledPiece.CellsIn >= 8 && tiledPiece.CellsIn * 5 >= tiledPiece.SeenTex * 4)
		{
			foreach (int item16 in list2)
			{
				Put(array4, item16, item8.Map(array5[item16]));
			}
		}
		return tiledPiece;
		static void Put(byte[] img, int ti, global::System.Numerics.Vector3 c)
		{
			int num20 = ti * 4;
			img[num20 + 2] = (byte)Math.Clamp(MathF.Round(c.X), 0f, 255f);
			img[num20 + 1] = (byte)Math.Clamp(MathF.Round(c.Y), 0f, 255f);
			img[num20] = (byte)Math.Clamp(MathF.Round(c.Z), 0f, 255f);
		}
	}

	internal static (FaceMap all, Dictionary<int, FaceMap> byMat) TiledMaps(IReadOnlyList<(global::System.Numerics.Vector3 e, global::System.Numerics.Vector3 o, int mat)> cells)
	{
		FaceMap item = FaceMap.Fit(cells.Select(((global::System.Numerics.Vector3 e, global::System.Numerics.Vector3 o, int mat) c) => (e: c.e, o: c.o)).ToList());
		Dictionary<int, FaceMap> dictionary = new Dictionary<int, FaceMap>();
		if (item.Replace > 0.1f)
		{
			foreach (IGrouping<int, (global::System.Numerics.Vector3, global::System.Numerics.Vector3, int)> item2 in from c in cells
				group c by c.mat into g
				where g.Key >= 0 && g.Count() >= 8
				select g)
			{
				FaceMap value = FaceMap.Fit(item2.Select(((global::System.Numerics.Vector3 e, global::System.Numerics.Vector3 o, int mat) c) => (e: c.e, o: c.o)).ToList());
				if (value.Replace < item.Replace)
				{
					dictionary[item2.Key] = value;
				}
			}
		}
		return (all: item, byMat: dictionary);
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static (int tri, global::System.Numerics.Vector3 bary, bool inside) Locate(global::System.Numerics.Vector2 q, global::System.Numerics.Vector2[] ta, global::System.Numerics.Vector2[] tb, global::System.Numerics.Vector2[] tc)
	{
		for (int i = 0; i < ta.Length; i++)
		{
			global::System.Numerics.Vector3 item = Bary2(q, ta[i], tb[i], tc[i]);
			if (item.X >= -0.0001f && item.Y >= -0.0001f && item.Z >= -0.0001f)
			{
				return (tri: i, bary: item, inside: true);
			}
		}
		int item2 = 0;
		float num = float.MaxValue;
		global::System.Numerics.Vector3 item3 = new global::System.Numerics.Vector3(1f / 3f);
		for (int j = 0; j < ta.Length; j++)
		{
			(global::System.Numerics.Vector2 p, global::System.Numerics.Vector3 bary) tuple = Closest2(q, ta[j], tb[j], tc[j]);
			global::System.Numerics.Vector2 item4 = tuple.p;
			global::System.Numerics.Vector3 item5 = tuple.bary;
			float num2 = global::System.Numerics.Vector2.DistanceSquared(item4, q);
			if (num2 < num)
			{
				num = num2;
				item2 = j;
				item3 = item5;
			}
		}
		return (tri: item2, bary: item3, inside: false);
	}

	private static int TopTex(HdSet hd, List<(float t, int i, global::System.Numerics.Vector3 bary)> hits)
	{
		foreach (var hit in hits)
		{
			int item = hit.i;
			HdTri hdTri = hd.Tris[item];
			if ((hdTri.Set & 2) != 0 && hdTri.Layer == Layer.Opaque)
			{
				return hdTri.Tex;
			}
		}
		return -1;
	}
}
