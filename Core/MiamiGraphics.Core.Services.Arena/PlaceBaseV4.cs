using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using CodeWalker.GameFiles;
using ImageMagick;
using MiamiGraphics.Core.Gunsmith;

namespace MiamiGraphics.Core.Services.Arena;

public static class PlaceBaseV4
{
	public enum Stream
	{
		Pos,
		Nrm,
		Col,
		Uv0,
		Uv1,
		Idx
	}

	public enum WebpFallback
	{
		None,
		Rgtc,
		All
	}

	public sealed class Settings
	{
		public int PosBits { get; init; } = 12;

		public long GeoPackMaxBytes { get; init; } = 12582912L;

		public long TexPackMaxBytes { get; init; } = 33554432L;

		public bool Meshopt { get; init; } = true;

		public WebpFallback Fallback { get; init; } = WebpFallback.Rgtc;

		public int WebpQuality { get; init; } = 82;
	}

	internal sealed class MeshData
	{
		public int VertexCount;

		public float[] Pos = Array.Empty<float>();

		public float[] Nrm = Array.Empty<float>();

		public byte[] Col = Array.Empty<byte>();

		public float[] Uv0 = Array.Empty<float>();

		public float[]? Uv1;

		public int[] Idx = Array.Empty<int>();

		public bool Terrain;
	}

	private readonly record struct VKey(Vector3 P, Vector3 N, uint C, Vector2 T0, Vector2 T1);

	internal sealed class EncodedMesh
	{
		public int VertexCount;

		public int IndexCount;

		public byte PosFmt;

		public byte Uv0Fmt;

		public byte Uv1Fmt;

		public byte IdxSize;

		public byte Flags;

		public byte PosBits;

		public readonly int[] Origin = new int[3];

		public Vector3 Min;

		public Vector3 Max;

		public readonly byte[][] Streams = new byte[6][];

		public long RawBytes;

		public long Bytes => Streams.Sum((byte[] s) => (s != null) ? Align4(s.Length) : 0);
	}

	internal sealed class DdsPlan
	{
		public string Bc = "";

		public int Drop;

		public int Mips;

		public int W;

		public int H;

		public int HeaderBytes;
	}

	internal sealed class TexEntry
	{
		public string Key = "";

		public byte Kind;

		public byte[] Bytes = Array.Empty<byte>();

		public readonly long[] At = new long[3] { -1L, 0L, 0L };

		public TexEntry? Fallback;

		public long Vram;

		public long VramRgba8;
	}

	public sealed class Stats
	{
		public int Archetypes;

		public int Meshes;

		public int MeshesEmpty;

		public int MeshesQ16;

		public int MeshesQ32;

		public int UvHalf;

		public int UvF32;

		public int Vertices;

		public int Triangles;

		public long GeoRaw;

		public long GeoBytes;

		public int Dds;

		public int Png;

		public int Webp;

		public int DdsFallback;

		public int DdsMipsCut;

		public readonly Dictionary<string, int> DdsByFormat = new Dictionary<string, int>();

		public long TexBytes;

		public long VramV4;

		public long VramV3;

		public int GeoPacks;

		public int TexPacks;
	}

	public sealed class Writer
	{
		private readonly string _outDir;

		private readonly Settings _s;

		private readonly Action<string> _log;

		private readonly List<(string arch, List<EncodedMesh> meshes, int[] pk)> _archs = new List<(string, List<EncodedMesh>, int[])>();

		private List<EncodedMesh>? _cur;

		private readonly Dictionary<string, TexEntry> _tex = new Dictionary<string, TexEntry>(StringComparer.OrdinalIgnoreCase);

		private readonly Dictionary<string, List<string>> _texUsers = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

		public Stats Stats { get; } = new Stats();

		public Writer(string outDir, Settings s, Action<string> log)
		{
			_outDir = outDir;
			_s = s;
			_log = log;
		}

		public void BeginArchetype()
		{
			_cur = new List<EncodedMesh>();
		}

		public bool AddMesh(DrawableGeometry g, Matrix4x4? xf, bool terrain)
		{
			MeshData meshData = Extract(g, xf, terrain);
			if (meshData == null)
			{
				return false;
			}
			_cur.Add(Encode(meshData, _s));
			return true;
		}

		public int[] EndArchetype(string name)
		{
			int[] array = new int[2] { -1, -1 };
			_archs.RemoveAll(((string arch, List<EncodedMesh> meshes, int[] pk) a) => a.arch.Equals(name, StringComparison.OrdinalIgnoreCase));
			List<EncodedMesh> cur = _cur;
			if (cur != null && cur.Count > 0)
			{
				_archs.Add((name, _cur, array));
			}
			_cur = null;
			return array;
		}

		public void DiscardArchetype()
		{
			_cur = null;
		}

		internal void AddMeshData(MeshData md)
		{
			_cur.Add(Encode(md, _s));
		}

		internal long[] AddRawTexture(string key, byte kind, byte[] bytes, long vram)
		{
			TexEntry texEntry = new TexEntry
			{
				Key = key,
				Kind = kind,
				Bytes = bytes,
				Vram = vram,
				VramRgba8 = vram
			};
			if (kind == 2)
			{
				Stats.Png++;
			}
			else
			{
				Stats.Webp++;
			}
			_tex[key] = texEntry;
			return texEntry.At;
		}

		public void UseTexture(string key, string arch)
		{
			if (!_texUsers.TryGetValue(key, out List<string> value))
			{
				value = (_texUsers[key] = new List<string>());
			}
			if (!value.Contains(arch, StringComparer.OrdinalIgnoreCase))
			{
				value.Add(arch);
			}
		}

		public object AddTexture(Texture t, string key, string where, bool palette, int max)
		{
			TexEntry texEntry = new TexEntry
			{
				Key = key
			};
			int num = t.Width;
			int num2 = t.Height;
			DdsPlan ddsPlan = (palette ? null : PlanDds(t, max));
			string bc;
			if (ddsPlan != null)
			{
				texEntry.Kind = 1;
				texEntry.Bytes = WriteDds(t, ddsPlan);
				num = ddsPlan.W;
				num2 = ddsPlan.H;
				texEntry.Vram = texEntry.Bytes.Length - ddsPlan.HeaderBytes;
				Stats.Dds++;
				Stats.DdsByFormat[ddsPlan.Bc] = Stats.DdsByFormat.GetValueOrDefault(ddsPlan.Bc) + 1;
				if (ddsPlan.Mips < Math.Max(1, (int)t.Levels) - ddsPlan.Drop)
				{
					Stats.DdsMipsCut++;
				}
				bool flag = _s.Fallback == WebpFallback.All;
				if (!flag)
				{
					bool flag2 = _s.Fallback == WebpFallback.Rgtc;
					if (flag2)
					{
						bc = ddsPlan.Bc;
						bool flag3 = ((bc == "BC4" || bc == "BC5") ? true : false);
						flag2 = flag3;
					}
					flag = flag2;
				}
				if (flag)
				{
					byte[] item = Webp(t, max).bytes;
					texEntry.Fallback = new TexEntry
					{
						Key = key,
						Kind = 3,
						Bytes = item
					};
					Stats.DdsFallback++;
				}
			}
			else
			{
				byte[] array = TextureCodec.ToPng(t);
				if (palette)
				{
					texEntry.Kind = 2;
					texEntry.Bytes = array;
					Stats.Png++;
				}
				else
				{
					(byte[], int, int) tuple = Webp(t, max, array);
					texEntry.Bytes = tuple.Item1;
					num = tuple.Item2;
					num2 = tuple.Item3;
					texEntry.Kind = 3;
					Stats.Webp++;
				}
				texEntry.Vram = (long)num * (long)num2 * 4 * (palette ? 3 : 4) / 3;
			}
			int num3 = t.Width;
			int num4 = t.Height;
			if (!palette && (num3 > max || num4 > max))
			{
				double num5 = Math.Min((double)max / (double)num3, (double)max / (double)num4);
				num3 = Math.Max(1, (int)Math.Round((double)num3 * num5));
				num4 = Math.Max(1, (int)Math.Round((double)num4 * num5));
			}
			texEntry.VramRgba8 = (long)num3 * (long)num4 * 4 * (palette ? 3 : 4) / 3;
			_tex[key] = texEntry;
			bc = t.Name;
			int width = t.Width;
			int height = t.Height;
			int pw = num;
			int ph = num2;
			string fmt = t.Format.ToString();
			return new
			{
				file = (string)null,
				name = bc,
				w = width,
				h = height,
				pw = pw,
				ph = ph,
				where = where,
				fmt = fmt,
				k = texEntry.Kind switch
				{
					1 => "dds", 
					2 => "png", 
					_ => "webp", 
				},
				p = texEntry.At,
				dds = ((ddsPlan == null) ? null : new
				{
					f = ddsPlan.Bc,
					m = ddsPlan.Mips,
					hdr = ddsPlan.HeaderBytes,
					drop = ddsPlan.Drop
				}),
				fb = texEntry.Fallback?.At
			};
		}

		private (byte[] bytes, int w, int h) Webp(Texture t, int max, byte[]? png = null)
		{
			using MagickImage magickImage = new MagickImage(png ?? TextureCodec.ToPng(t));
			if (magickImage.Width > max || magickImage.Height > max)
			{
				magickImage.Resize(new MagickGeometry((uint)max, (uint)max)
				{
					IgnoreAspectRatio = false
				});
			}
			magickImage.Quality = (uint)_s.WebpQuality;
			magickImage.Settings.SetDefine(MagickFormat.WebP, "alpha-quality", "90");
			return (bytes: magickImage.ToByteArray(MagickFormat.WebP), w: (int)magickImage.Width, h: (int)magickImage.Height);
		}

		public object Finish(Func<string, string> zoneOf, IReadOnlyList<string> zoneOrder)
		{
			List<object> geoPacks = new List<object>();
			foreach (IGrouping<string, (string, List<EncodedMesh>, int[])> item2 in (from a in _archs
				group a by zoneOf(a.arch) into g
				orderby ZoneRank(g.Key)
				select g).ThenBy((IGrouping<string, (string arch, List<EncodedMesh> meshes, int[] pk)> g) => g.Key, StringComparer.Ordinal).ToList())
			{
				IGrouping<string, (string arch, List<EncodedMesh> meshes, int[] pk)> zg = item2;
				List<(string arch, List<EncodedMesh> meshes, int[] pk)> cur = new List<(string, List<EncodedMesh>, int[])>();
				long bytes = 0L;
				int part = 0;
				foreach (var item3 in zg)
				{
					long num = item3.meshes.Sum((EncodedMesh m) => m.Bytes) + item3.meshes.Count * 112;
					if (cur.Count > 0 && bytes + num > _s.GeoPackMaxBytes)
					{
						Flush();
					}
					cur.Add(item3);
					bytes += num;
				}
				Flush();
				void Flush()
				{
					if (cur.Count != 0)
					{
						string file = $"geo/{SafeZone(zg.Key)}.{part++}.mgp";
						geoPacks.Add(WriteGeoPack(file, zg.Key, geoPacks.Count, cur));
						cur = new List<(string, List<EncodedMesh>, int[])>();
						bytes = 0L;
					}
				}
			}
			Dictionary<string, string> archZone = _archs.ToDictionary(((string arch, List<EncodedMesh> meshes, int[] pk) a) => a.arch, ((string arch, List<EncodedMesh> meshes, int[] pk) a) => zoneOf(a.arch), StringComparer.OrdinalIgnoreCase);
			List<object> texPacks = new List<object>();
			foreach (IGrouping<string, (TexEntry, int, string)> item4 in from x in (from x in _tex.Values.Select((TexEntry e, int i) => (e: e, i: i, z: TexZone(e.Key)))
					orderby ZoneRank(x.z)
					select x).ThenBy(((TexEntry e, int i, string z) x) => x.z, StringComparer.Ordinal).ThenBy(((TexEntry e, int i, string z) x) => x.i).ToList()
				group x by x.z)
			{
				IGrouping<string, (TexEntry e, int i, string z)> zg2 = item4;
				List<TexEntry> cur2 = new List<TexEntry>();
				long bytes2 = 0L;
				int part2 = 0;
				foreach (var item5 in zg2)
				{
					TexEntry item = item5.e;
					long num2 = Align16(item.Bytes.Length) + ((item.Fallback != null) ? Align16(item.Fallback.Bytes.Length) : 0);
					if (cur2.Count > 0 && bytes2 + num2 > _s.TexPackMaxBytes)
					{
						Flush2();
					}
					cur2.Add(item);
					if (item.Fallback != null)
					{
						cur2.Add(item.Fallback);
					}
					bytes2 += num2;
				}
				Flush2();
				void Flush2()
				{
					if (cur2.Count != 0)
					{
						string file = $"tex/{SafeZone(zg2.Key)}.{part2++}.mgt";
						texPacks.Add(WriteTexPack(file, zg2.Key, texPacks.Count, cur2));
						cur2 = new List<TexEntry>();
						bytes2 = 0L;
					}
				}
			}
			foreach (TexEntry value3 in _tex.Values)
			{
				Stats.VramV4 += value3.Vram;
				Stats.VramV3 += value3.VramRgba8;
			}
			Stats.GeoPacks = geoPacks.Count;
			Stats.TexPacks = texPacks.Count;
			return new
			{
				geo = geoPacks,
				tex = texPacks
			};
			string TexZone(string key)
			{
				if (!_texUsers.TryGetValue(key, out List<string> value) || value.Count == 0)
				{
					return "shared";
				}
				return value.Select((string u) => (!archZone.TryGetValue(u, out var value2)) ? zoneOf(u) : value2).OrderBy(ZoneRank).First();
			}
			int ZoneRank(string z)
			{
				int num3 = -1;
				for (int i = 0; i < zoneOrder.Count; i++)
				{
					if (zoneOrder[i] == z)
					{
						num3 = i;
						break;
					}
				}
				if (num3 >= 0)
				{
					return num3;
				}
				return zoneOrder.Count;
			}
		}

		private object WriteGeoPack(string file, string zone, int packIndex, List<(string arch, List<EncodedMesh> meshes, int[] pk)> archs)
		{
			List<EncodedMesh> list = new List<EncodedMesh>();
			foreach (var arch in archs)
			{
				arch.pk[0] = packIndex;
				arch.pk[1] = list.Count;
				list.AddRange(arch.meshes);
			}
			long num = 32L;
			long num2 = num + (long)list.Count * 112L;
			long num3 = num2;
			long[,] array = new long[list.Count, 6];
			for (int i = 0; i < list.Count; i++)
			{
				for (int j = 0; j < 6; j++)
				{
					byte[] array2 = list[i].Streams[j];
					if (array2 != null)
					{
						array[i, j] = num3;
						num3 += Align4(array2.Length);
					}
				}
			}
			byte[] array3 = new byte[num3];
			Span<byte> destination = array3.AsSpan();
			BinaryPrimitives.WriteUInt32LittleEndian(destination, 877676365u);
			ref Span<byte> reference = ref destination;
			BinaryPrimitives.WriteUInt16LittleEndian(reference.Slice(4, reference.Length - 4), 1);
			reference = ref destination;
			BinaryPrimitives.WriteUInt16LittleEndian(reference.Slice(6, reference.Length - 6), _s.Meshopt ? ((ushort)1) : ((ushort)0));
			reference = ref destination;
			BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(8, reference.Length - 8), (uint)list.Count);
			reference = ref destination;
			BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(12, reference.Length - 12), 112u);
			reference = ref destination;
			BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(16, reference.Length - 16), (uint)num);
			reference = ref destination;
			BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(20, reference.Length - 20), (uint)num2);
			reference = ref destination;
			BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(24, reference.Length - 24), (uint)num3);
			long num4 = 0L;
			int num5 = 0;
			int num6 = 0;
			for (int k = 0; k < list.Count; k++)
			{
				EncodedMesh encodedMesh = list[k];
				Span<byte> destination2 = destination.Slice((int)(num + k * 112), 112);
				BinaryPrimitives.WriteUInt32LittleEndian(destination2, (uint)encodedMesh.VertexCount);
				reference = ref destination2;
				BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(4, reference.Length - 4), (uint)encodedMesh.IndexCount);
				destination2[8] = encodedMesh.PosFmt;
				destination2[9] = encodedMesh.Uv0Fmt;
				destination2[10] = encodedMesh.Uv1Fmt;
				destination2[11] = encodedMesh.IdxSize;
				destination2[12] = encodedMesh.Flags;
				destination2[13] = encodedMesh.PosBits;
				for (int l = 0; l < 3; l++)
				{
					reference = ref destination2;
					int num7 = 16 + l * 4;
					BinaryPrimitives.WriteInt32LittleEndian(reference.Slice(num7, reference.Length - num7), encodedMesh.Origin[l]);
				}
				reference = ref destination2;
				BinaryPrimitives.WriteSingleLittleEndian(reference.Slice(28, reference.Length - 28), encodedMesh.Min.X);
				reference = ref destination2;
				BinaryPrimitives.WriteSingleLittleEndian(reference.Slice(32, reference.Length - 32), encodedMesh.Min.Y);
				reference = ref destination2;
				BinaryPrimitives.WriteSingleLittleEndian(reference.Slice(36, reference.Length - 36), encodedMesh.Min.Z);
				reference = ref destination2;
				BinaryPrimitives.WriteSingleLittleEndian(reference.Slice(40, reference.Length - 40), encodedMesh.Max.X);
				reference = ref destination2;
				BinaryPrimitives.WriteSingleLittleEndian(reference.Slice(44, reference.Length - 44), encodedMesh.Max.Y);
				reference = ref destination2;
				BinaryPrimitives.WriteSingleLittleEndian(reference.Slice(48, reference.Length - 48), encodedMesh.Max.Z);
				for (int m = 0; m < 6; m++)
				{
					byte[] array4 = encodedMesh.Streams[m];
					reference = ref destination2;
					int num7 = 52 + m * 8;
					BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(num7, reference.Length - num7), (uint)((array4 != null) ? array[k, m] : 0u));
					reference = ref destination2;
					num7 = 56 + m * 8;
					BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(num7, reference.Length - num7), (uint)(array4?.Length ?? 0));
					if (array4 != null)
					{
						reference = ref destination;
						num7 = (int)array[k, m];
						array4.CopyTo(reference.Slice(num7, reference.Length - num7));
					}
				}
				num4 += encodedMesh.RawBytes;
				num5 += encodedMesh.VertexCount;
				num6 += encodedMesh.IndexCount / 3;
				Stats.Meshes++;
				if (encodedMesh.VertexCount == 0)
				{
					Stats.MeshesEmpty++;
					continue;
				}
				if (encodedMesh.PosFmt == 1)
				{
					Stats.MeshesQ16++;
				}
				else
				{
					Stats.MeshesQ32++;
				}
				if (encodedMesh.Uv0Fmt == 1)
				{
					Stats.UvHalf++;
				}
				else
				{
					Stats.UvF32++;
				}
			}
			File.WriteAllBytes(Path.Combine(_outDir, file), array3);
			Stats.Archetypes += archs.Count;
			Stats.Vertices += num5;
			Stats.Triangles += num6;
			Stats.GeoRaw += num4;
			Stats.GeoBytes += num3;
			return new
			{
				file = file,
				zone = zone,
				archetypes = archs.Count,
				meshes = list.Count,
				bytes = num3,
				raw = num4
			};
		}

		private object WriteTexPack(string file, string zone, int packIndex, List<TexEntry> entries)
		{
			long num = 32L;
			long num2 = Align16(num + (long)entries.Count * 16L);
			long num3 = num2;
			long[] array = new long[entries.Count];
			for (int i = 0; i < entries.Count; i++)
			{
				array[i] = num3;
				num3 += Align16(entries[i].Bytes.Length);
			}
			byte[] array2 = new byte[num3];
			Span<byte> destination = array2.AsSpan();
			BinaryPrimitives.WriteUInt32LittleEndian(destination, 877938509u);
			ref Span<byte> reference = ref destination;
			BinaryPrimitives.WriteUInt16LittleEndian(reference.Slice(4, reference.Length - 4), 1);
			reference = ref destination;
			BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(8, reference.Length - 8), (uint)entries.Count);
			reference = ref destination;
			BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(12, reference.Length - 12), 16u);
			reference = ref destination;
			BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(16, reference.Length - 16), (uint)num);
			reference = ref destination;
			BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(20, reference.Length - 20), (uint)num2);
			reference = ref destination;
			BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(24, reference.Length - 24), (uint)num3);
			for (int j = 0; j < entries.Count; j++)
			{
				TexEntry texEntry = entries[j];
				Span<byte> destination2 = destination.Slice((int)(num + j * 16), 16);
				BinaryPrimitives.WriteUInt32LittleEndian(destination2, (uint)array[j]);
				reference = ref destination2;
				BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(4, reference.Length - 4), (uint)texEntry.Bytes.Length);
				destination2[8] = texEntry.Kind;
				reference = ref destination2;
				BinaryPrimitives.WriteUInt32LittleEndian(reference.Slice(12, reference.Length - 12), JenkHash.GenHash(texEntry.Key.ToLowerInvariant()));
				byte[] bytes = texEntry.Bytes;
				reference = ref destination;
				int num4 = (int)array[j];
				bytes.CopyTo(reference.Slice(num4, reference.Length - num4));
				texEntry.At[0] = packIndex;
				texEntry.At[1] = array[j];
				texEntry.At[2] = texEntry.Bytes.Length;
			}
			File.WriteAllBytes(Path.Combine(_outDir, file), array2);
			Stats.TexBytes += num3;
			return new
			{
				file = file,
				zone = zone,
				count = entries.Count,
				bytes = num3
			};
		}

		private static string SafeZone(string z)
		{
			char[] array = (from c in z.ToLowerInvariant()
				select ((!char.IsLetterOrDigit(c) || c >= '\u0080') && c != '_' && c != '-') ? '_' : c).ToArray();
			if (array.Length != 0)
			{
				return new string(array);
			}
			return "zone";
		}
	}

	internal static class MeshoptCodec
	{
		private const int ByteGroup = 16;

		private const int TailMin = 32;

		public static byte[] EncodeVertexBuffer(byte[] data, int count, int stride)
		{
			if (stride <= 0 || stride > 256 || stride % 4 != 0)
			{
				throw new ArgumentOutOfRangeException("stride");
			}
			MemoryStream memoryStream = new MemoryStream(data.Length / 2 + 64);
			memoryStream.WriteByte(160);
			int num = Math.Min((8192 / stride) & -16, 256);
			byte[] array = new byte[stride];
			if (count > 0)
			{
				Buffer.BlockCopy(data, 0, array, 0, stride);
			}
			byte[] array2 = new byte[256];
			for (int i = 0; i < count; i += num)
			{
				int num2 = Math.Min(num, count - i);
				int num3 = (num2 + 16 - 1) & -16;
				for (int j = 0; j < stride; j++)
				{
					byte b = array[j];
					for (int k = 0; k < num2; k++)
					{
						byte b2 = data[(i + k) * stride + j];
						array2[k] = Zigzag8((byte)(b2 - b));
						b = b2;
					}
					Array.Clear(array2, num2, num3 - num2);
					EncodeBytes(memoryStream, array2, num3);
				}
				Buffer.BlockCopy(data, (i + num2 - 1) * stride, array, 0, stride);
			}
			int num4 = Math.Max(stride, 32);
			for (int l = 0; l < num4 - stride; l++)
			{
				memoryStream.WriteByte(0);
			}
			if (count > 0)
			{
				memoryStream.Write(data, 0, stride);
			}
			else
			{
				memoryStream.Write(new byte[stride]);
			}
			return memoryStream.ToArray();
		}

		private static byte Zigzag8(byte v)
		{
			return (byte)(((sbyte)v >> 7) ^ (v << 1));
		}

		private static void EncodeBytes(MemoryStream o, byte[] buf, int size)
		{
			int num = size / 16;
			byte[] array = new byte[(num + 3) / 4];
			long position = o.Position;
			o.Write(array);
			for (int i = 0; i < num; i++)
			{
				int num2 = i * 16;
				bool flag = true;
				int num3 = 0;
				int num4 = 0;
				for (int j = 0; j < 16; j++)
				{
					byte b = buf[num2 + j];
					if (b != 0)
					{
						flag = false;
					}
					if (b >= 3)
					{
						num3++;
					}
					if (b >= 15)
					{
						num4++;
					}
				}
				int num5;
				if (flag)
				{
					num5 = 0;
				}
				else
				{
					int num6 = 4 + num3;
					int num7 = 8 + num4;
					num5 = ((num6 <= num7 && num6 < 16) ? 1 : ((num7 < 16) ? 2 : 3));
				}
				array[i / 4] |= (byte)(num5 << i % 4 * 2);
				switch (num5)
				{
				case 1:
				{
					for (int m = 0; m < 16; m += 4)
					{
						int num8 = 0;
						for (int n = 0; n < 4; n++)
						{
							num8 |= Math.Min((int)buf[num2 + m + n], 3) << 6 - n * 2;
						}
						o.WriteByte((byte)num8);
					}
					for (int num9 = 0; num9 < 16; num9++)
					{
						if (buf[num2 + num9] >= 3)
						{
							o.WriteByte(buf[num2 + num9]);
						}
					}
					break;
				}
				case 2:
				{
					for (int k = 0; k < 16; k += 2)
					{
						o.WriteByte((byte)((Math.Min((int)buf[num2 + k], 15) << 4) | Math.Min((int)buf[num2 + k + 1], 15)));
					}
					for (int l = 0; l < 16; l++)
					{
						if (buf[num2 + l] >= 15)
						{
							o.WriteByte(buf[num2 + l]);
						}
					}
					break;
				}
				case 3:
					o.Write(buf, num2, 16);
					break;
				}
			}
			long position2 = o.Position;
			o.Position = position;
			o.Write(array);
			o.Position = position2;
		}

		public static byte[] EncodeIndexSequence(int[] idx, int count)
		{
			MemoryStream memoryStream = new MemoryStream(count * 2 + 8);
			memoryStream.WriteByte(209);
			uint[] array = new uint[2];
			int num = 0;
			for (int i = 0; i < count; i++)
			{
				uint num2 = (uint)idx[i];
				if (Math.Abs((long)(int)(num2 - array[num])) >= 30)
				{
					num ^= 1;
				}
				uint num3 = num2 - array[num];
				uint num4 = (num3 << 1) ^ (uint)((int)num3 >> 31);
				WriteVByte(memoryStream, (num4 << 1) | (uint)num);
				array[num] = num2;
			}
			memoryStream.Write(new byte[4]);
			return memoryStream.ToArray();
		}

		private static void WriteVByte(MemoryStream o, uint v)
		{
			while (v >= 128)
			{
				o.WriteByte((byte)(v | 0x80));
				v >>= 7;
			}
			o.WriteByte((byte)v);
		}
	}

	public const int FormatVersion = 4;

	public const uint GeoMagic = 877676365u;

	public const uint TexMagic = 877938509u;

	public const int HeaderSize = 32;

	public const int MeshRecordSize = 112;

	public const int TexRecordSize = 16;

	public const int StreamCount = 6;

	internal const byte MeshFlagTerrain = 1;

	private static readonly (uint bit, string name)[] PortalFlagNames = new (uint, string)[14]
	{
		(1u, "oneWay"),
		(2u, "link"),
		(4u, "mirror"),
		(8u, "ignoreModifier"),
		(16u, "expensiveShaders"),
		(32u, "lowLodOnly"),
		(64u, "allowClosing"),
		(128u, "mirrorCanSeeDirectional"),
		(256u, "mirrorPortalTraversal"),
		(512u, "mirrorFloor"),
		(1024u, "mirrorCanSeeExterior"),
		(2048u, "waterSurface"),
		(4096u, "waterExtendToHorizon"),
		(8192u, "lightBleed")
	};

	internal static MeshData? Extract(DrawableGeometry g, Matrix4x4? xf, bool terrain)
	{
		VertexData vertexData = g.VertexData;
		VertexDeclaration info = vertexData.Info;
		int stride = vertexData.VertexStride;
		int vertexCount = vertexData.VertexCount;
		byte[] vertexBytes = vertexData.VertexBytes;
		if (stride <= 0 || (long)vertexCount * (long)stride > vertexBytes.Length)
		{
			return null;
		}
		int num = Off(VertexSemantics.Position);
		int num2 = Off(VertexSemantics.Normal);
		int num3 = Off(VertexSemantics.TexCoord0);
		int num4 = (terrain ? Off(VertexSemantics.TexCoord1) : (-1));
		int num5 = Off(VertexSemantics.Colour0);
		int num6 = (terrain ? Off(VertexSemantics.Colour1) : (-1));
		if (num < 0)
		{
			return null;
		}
		VertexComponentType componentType = info.GetComponentType(0);
		VertexComponentType t = ((num2 >= 0) ? info.GetComponentType(3) : VertexComponentType.Nothing);
		VertexComponentType t2 = ((num3 >= 0) ? info.GetComponentType(6) : VertexComponentType.Nothing);
		VertexComponentType t3 = ((num4 >= 0) ? info.GetComponentType(7) : VertexComponentType.Nothing);
		int num7 = ((num6 >= 0) ? num6 : num5);
		VKey[] array = new VKey[vertexCount];
		for (int i = 0; i < vertexCount; i++)
		{
			int num8 = i * stride;
			Vector3 vector = ArenaSceneExporter.Read3(vertexBytes, num8 + num, componentType);
			Vector3 vector2 = ((num2 >= 0) ? ArenaSceneExporter.Read3(vertexBytes, num8 + num2, t) : Vector3.UnitZ);
			if (xf.HasValue)
			{
				Matrix4x4 valueOrDefault = xf.GetValueOrDefault();
				vector = Vector3.Transform(vector, valueOrDefault);
				vector2 = Vector3.TransformNormal(vector2, valueOrDefault);
			}
			vector2 = ((!(vector2.LengthSquared() < 1E-08f)) ? Vector3.Normalize(vector2) : Vector3.UnitZ);
			Vector2 vector3 = ((num3 >= 0) ? ArenaSceneExporter.Read2(vertexBytes, num8 + num3, t2) : Vector2.Zero);
			Vector2 t4 = default;
			uint c;
			if (terrain)
			{
				t4 = ((num4 >= 0) ? ArenaSceneExporter.Read2(vertexBytes, num8 + num4, t3) : vector3);
				c = ((num7 >= 0) ? Rgba(vertexBytes[num8 + num7], vertexBytes[num8 + num7 + 1], vertexBytes[num8 + num7 + 2], (num5 >= 0) ? vertexBytes[num8 + num5 + 3] : byte.MaxValue) : Rgba(0, 0, 0, byte.MaxValue));
			}
			else
			{
				c = ((num5 >= 0) ? Rgba(vertexBytes[num8 + num5], vertexBytes[num8 + num5 + 1], vertexBytes[num8 + num5 + 2], vertexBytes[num8 + num5 + 3]) : uint.MaxValue);
			}
			array[i] = new VKey(vector, vector2, c, vector3, t4);
		}
		Dictionary<VKey, int> map = new Dictionary<VKey, int>();
		List<VKey> order = new List<VKey>();
		List<int> list = new List<int>();
		ushort[] indices = g.IndexBuffer.Indices;
		int num9 = 0;
		for (int j = 0; j + 2 < indices.Length; j += 3)
		{
			int num10 = indices[j];
			int num11 = indices[j + 1];
			int num12 = indices[j + 2];
			if (num10 >= vertexCount || num11 >= vertexCount || num12 >= vertexCount || num10 == num11 || num11 == num12 || num10 == num12)
			{
				continue;
			}
			num9++;
			if (!(array[num10].P == array[num11].P) && !(array[num10].P == array[num12].P) && !(array[num11].P == array[num12].P))
			{
				int num13 = Use(in array[num10]);
				int num14 = Use(in array[num11]);
				int num15 = Use(in array[num12]);
				if (num13 != num14 && num13 != num15 && num14 != num15)
				{
					list.Add(num13);
					list.Add(num14);
					list.Add(num15);
				}
			}
		}
		if (num9 == 0)
		{
			return null;
		}
		int count = order.Count;
		MeshData meshData = new MeshData
		{
			VertexCount = count,
			Terrain = terrain,
			Idx = list.ToArray(),
			Pos = new float[count * 3],
			Nrm = new float[count * 3],
			Col = new byte[count * 4],
			Uv0 = new float[count * 2],
			Uv1 = (terrain ? new float[count * 2] : null)
		};
		for (int k = 0; k < count; k++)
		{
			VKey vKey = order[k];
			meshData.Pos[k * 3] = vKey.P.X;
			meshData.Pos[k * 3 + 1] = vKey.P.Y;
			meshData.Pos[k * 3 + 2] = vKey.P.Z;
			meshData.Nrm[k * 3] = vKey.N.X;
			meshData.Nrm[k * 3 + 1] = vKey.N.Y;
			meshData.Nrm[k * 3 + 2] = vKey.N.Z;
			BinaryPrimitives.WriteUInt32LittleEndian(meshData.Col.AsSpan(k * 4), vKey.C);
			meshData.Uv0[k * 2] = vKey.T0.X;
			meshData.Uv0[k * 2 + 1] = vKey.T0.Y;
			if (meshData.Uv1 != null)
			{
				meshData.Uv1[k * 2] = vKey.T1.X;
				meshData.Uv1[k * 2 + 1] = vKey.T1.Y;
			}
		}
		return meshData;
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
		int Use(in VKey reference)
		{
			if (map.TryGetValue(reference, out var value))
			{
				return value;
			}
			value = (map[reference] = order.Count);
			order.Add(reference);
			return value;
		}
	}

	private static uint Rgba(byte r, byte g, byte b, byte a)
	{
		return (uint)(r | (g << 8) | (b << 16) | (a << 24));
	}

	internal static EncodedMesh Encode(MeshData md, Settings s)
	{
		int vertexCount = md.VertexCount;
		EncodedMesh encodedMesh = new EncodedMesh
		{
			VertexCount = vertexCount,
			IndexCount = md.Idx.Length,
			PosBits = (byte)s.PosBits,
			Flags = (md.Terrain ? ((byte)1) : ((byte)0))
		};
		if (vertexCount == 0 || md.Idx.Length == 0)
		{
			encodedMesh.VertexCount = 0;
			encodedMesh.IndexCount = 0;
			encodedMesh.PosFmt = 1;
			encodedMesh.IdxSize = 2;
			return encodedMesh;
		}
		double num = Math.Pow(2.0, s.PosBits);
		long[] array = new long[vertexCount * 3];
		long[] array2 = new long[3] { 9223372036854775807L, 9223372036854775807L, 9223372036854775807L };
		long[] array3 = new long[3] { -9223372036854775808L, -9223372036854775808L, -9223372036854775808L };
		for (int i = 0; i < vertexCount * 3; i++)
		{
			long num2 = (array[i] = (long)Math.Floor((double)md.Pos[i] * num + 0.5));
			int num3 = i % 3;
			if (num2 < array2[num3])
			{
				array2[num3] = num2;
			}
			if (num2 > array3[num3])
			{
				array3[num3] = num2;
			}
		}
		bool flag = true;
		for (int j = 0; j < 3; j++)
		{
			long num4 = (long)Math.Floor((double)(array2[j] + array3[j]) / 2.0);
			encodedMesh.Origin[j] = checked((int)num4);
			if (array2[j] - num4 < -32767 || array3[j] - num4 > 32767)
			{
				flag = false;
			}
		}
		encodedMesh.Min = new Vector3((float)((double)array2[0] / num), (float)((double)array2[1] / num), (float)((double)array2[2] / num));
		encodedMesh.Max = new Vector3((float)((double)array3[0] / num), (float)((double)array3[1] / num), (float)((double)array3[2] / num));
		int stride;
		byte[] array4;
		if (flag)
		{
			encodedMesh.PosFmt = 1;
			stride = 8;
			array4 = new byte[vertexCount * 8];
			for (int k = 0; k < vertexCount; k++)
			{
				for (int l = 0; l < 3; l++)
				{
					BinaryPrimitives.WriteInt16LittleEndian(array4.AsSpan(k * 8 + l * 2), (short)(array[k * 3 + l] - encodedMesh.Origin[l]));
				}
			}
		}
		else
		{
			encodedMesh.PosFmt = 2;
			stride = 12;
			array4 = new byte[vertexCount * 12];
			for (int m = 0; m < vertexCount; m++)
			{
				for (int n = 0; n < 3; n++)
				{
					BinaryPrimitives.WriteInt32LittleEndian(array4.AsSpan(m * 12 + n * 4), checked((int)(array[m * 3 + n] - encodedMesh.Origin[n])));
				}
			}
		}
		byte[] array5 = new byte[vertexCount * 8];
		for (int num5 = 0; num5 < vertexCount; num5++)
		{
			var (value, value2) = OctEncode(md.Nrm[num5 * 3], md.Nrm[num5 * 3 + 1], md.Nrm[num5 * 3 + 2]);
			BinaryPrimitives.WriteInt16LittleEndian(array5.AsSpan(num5 * 8), value);
			BinaryPrimitives.WriteInt16LittleEndian(array5.AsSpan(num5 * 8 + 2), value2);
			BinaryPrimitives.WriteInt16LittleEndian(array5.AsSpan(num5 * 8 + 4), short.MaxValue);
		}
		(byte[] data, byte fmt) tuple2 = UvStream(md.Uv0);
		byte[] item = tuple2.data;
		byte b = (encodedMesh.Uv0Fmt = tuple2.fmt);
		byte[] array6 = null;
		if (md.Uv1 != null)
		{
			(array6, encodedMesh.Uv1Fmt) = UvStream(md.Uv1);
		}
		encodedMesh.IdxSize = (byte)((vertexCount <= 65536) ? 2u : 4u);
		byte[] array7 = new byte[md.Idx.Length * encodedMesh.IdxSize];
		for (int num6 = 0; num6 < md.Idx.Length; num6++)
		{
			if (encodedMesh.IdxSize == 2)
			{
				BinaryPrimitives.WriteUInt16LittleEndian(array7.AsSpan(num6 * 2), (ushort)md.Idx[num6]);
			}
			else
			{
				BinaryPrimitives.WriteUInt32LittleEndian(array7.AsSpan(num6 * 4), (uint)md.Idx[num6]);
			}
		}
		encodedMesh.RawBytes = array4.Length + array5.Length + md.Col.Length + item.Length + (array6?.Length ?? 0) + array7.Length;
		encodedMesh.Streams[0] = (s.Meshopt ? MeshoptCodec.EncodeVertexBuffer(array4, vertexCount, stride) : array4);
		encodedMesh.Streams[1] = (s.Meshopt ? MeshoptCodec.EncodeVertexBuffer(array5, vertexCount, 8) : array5);
		encodedMesh.Streams[2] = (s.Meshopt ? MeshoptCodec.EncodeVertexBuffer(md.Col, vertexCount, 4) : md.Col);
		encodedMesh.Streams[3] = (s.Meshopt ? MeshoptCodec.EncodeVertexBuffer(item, vertexCount, (b == 1) ? 4 : 8) : item);
		if (array6 != null)
		{
			encodedMesh.Streams[4] = (s.Meshopt ? MeshoptCodec.EncodeVertexBuffer(array6, vertexCount, (encodedMesh.Uv1Fmt == 1) ? 4 : 8) : array6);
		}
		encodedMesh.Streams[5] = (s.Meshopt ? MeshoptCodec.EncodeIndexSequence(md.Idx, md.Idx.Length) : array7);
		return encodedMesh;
	}

	private static (byte[] data, byte fmt) UvStream(float[] uv)
	{
		bool flag = true;
		foreach (float num in uv)
		{
			if (!float.IsFinite(num) || (float)(Half)num != num)
			{
				flag = false;
				break;
			}
		}
		if (flag)
		{
			byte[] array = new byte[uv.Length * 2];
			for (int j = 0; j < uv.Length; j++)
			{
				BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(j * 2), BitConverter.HalfToUInt16Bits((Half)uv[j]));
			}
			return (data: array, fmt: 1);
		}
		byte[] array2 = new byte[uv.Length * 4];
		for (int k = 0; k < uv.Length; k++)
		{
			BinaryPrimitives.WriteSingleLittleEndian(array2.AsSpan(k * 4), uv[k]);
		}
		return (data: array2, fmt: 2);
	}

	internal static (short u, short v) OctEncode(float x, float y, float z)
	{
		float num = MathF.Abs(x) + MathF.Abs(y) + MathF.Abs(z);
		if (num <= 0f)
		{
			return (u: 0, v: 0);
		}
		x /= num;
		y /= num;
		float f = ((z >= 0f) ? x : ((1f - MathF.Abs(y)) * (float)((x >= 0f) ? 1 : (-1))));
		return new ValueTuple<short, short>(item2: Snorm((z >= 0f) ? y : ((1f - MathF.Abs(x)) * (float)((y >= 0f) ? 1 : (-1)))), item1: Snorm(f));
		static short Snorm(float value)
		{
			return (short)Math.Clamp((int)MathF.Round(Math.Clamp(value, -1f, 1f) * 32767f, MidpointRounding.AwayFromZero), -32767, 32767);
		}
	}

	private static int Align4(int x)
	{
		return (x + 3) & -4;
	}

	private static long Align16(long x)
	{
		return (x + 15) & -16;
	}

	internal static string? BcName(TextureFormat f)
	{
		return f switch
		{
			TextureFormat.D3DFMT_DXT1 => "BC1", 
			TextureFormat.D3DFMT_DXT3 => "BC2", 
			TextureFormat.D3DFMT_DXT5 => "BC3", 
			TextureFormat.D3DFMT_ATI1 => "BC4", 
			TextureFormat.D3DFMT_ATI2 => "BC5", 
			TextureFormat.D3DFMT_BC7 => "BC7", 
			_ => null, 
		};
	}

	private static int BlockBytes(string bc)
	{
		if ((!(bc == "BC1") && !(bc == "BC4")) || 1 == 0)
		{
			return 16;
		}
		return 8;
	}

	internal static long LevelSize(string bc, int w, int h)
	{
		return (long)Math.Max(1, (w + 3) / 4) * (long)Math.Max(1, (h + 3) / 4) * BlockBytes(bc);
	}

	private static bool WebGlLevelOk(int w, int h)
	{
		bool flag = (uint)(w - 1) <= 1u;
		bool flag2 = flag || w % 4 == 0;
		if (flag2)
		{
			bool flag3 = (uint)(h - 1) <= 1u;
			flag2 = flag3 || h % 4 == 0;
		}
		return flag2;
	}

	internal static DdsPlan? PlanDds(Texture t, int max)
	{
		string text = BcName(t.Format);
		byte[] array = t.Data?.FullData;
		if (text == null || array == null || t.Width <= 0 || t.Height <= 0)
		{
			return null;
		}
		int num = Math.Max(1, (int)t.Levels);
		int i;
		for (i = 0; (Math.Max(1, t.Width >> i) > max || Math.Max(1, t.Height >> i) > max) && i < num - 1; i++)
		{
		}
		int num2 = Math.Max(1, t.Width >> i);
		int num3 = Math.Max(1, t.Height >> i);
		if (num2 > max || num3 > max || num2 % 4 != 0 || num3 % 4 != 0)
		{
			return null;
		}
		long num4 = 0L;
		for (int j = 0; j < i; j++)
		{
			num4 += LevelSize(text, Math.Max(1, t.Width >> j), Math.Max(1, t.Height >> j));
		}
		int num5 = 0;
		for (int k = i; k < num; k++)
		{
			int w = Math.Max(1, t.Width >> k);
			int h = Math.Max(1, t.Height >> k);
			long num6 = LevelSize(text, w, h);
			if (!WebGlLevelOk(w, h) || num4 + num6 > array.Length)
			{
				break;
			}
			num4 += num6;
			num5++;
		}
		if (num5 == 0)
		{
			return null;
		}
		return new DdsPlan
		{
			Bc = text,
			Drop = i,
			Mips = num5,
			W = num2,
			H = num3,
			HeaderBytes = ((text == "BC7") ? 148 : 128)
		};
	}

	internal static byte[] WriteDds(Texture t, DdsPlan p)
	{
		byte[] fullData = t.Data.FullData;
		long num = 0L;
		long num2 = 0L;
		for (int i = 0; i < p.Drop; i++)
		{
			num += LevelSize(p.Bc, Math.Max(1, t.Width >> i), Math.Max(1, t.Height >> i));
		}
		for (int j = p.Drop; j < p.Drop + p.Mips; j++)
		{
			num2 += LevelSize(p.Bc, Math.Max(1, t.Width >> j), Math.Max(1, t.Height >> j));
		}
		byte[] res = new byte[p.HeaderBytes + num2];
		U(0, 542327876u);
		U(4, 124u);
		U(8, 659463u);
		U(12, (uint)p.H);
		U(16, (uint)p.W);
		U(20, (uint)LevelSize(p.Bc, p.W, p.H));
		U(28, (uint)p.Mips);
		U(76, 32u);
		U(80, 4u);
		U(84, p.Bc switch
		{
			"BC1" => FourCc("DXT1"), 
			"BC2" => FourCc("DXT3"), 
			"BC3" => FourCc("DXT5"), 
			"BC4" => FourCc("ATI1"), 
			"BC5" => FourCc("ATI2"), 
			_ => FourCc("DX10"), 
		});
		U(108, (uint)(0x1000 | ((p.Mips > 1) ? 4194312 : 0)));
		if (p.Bc == "BC7")
		{
			U(128, 98u);
			U(132, 3u);
			U(136, 0u);
			U(140, 1u);
			U(144, 0u);
		}
		Buffer.BlockCopy(fullData, (int)num, res, p.HeaderBytes, (int)num2);
		return res;
		void U(int o, uint v)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(res.AsSpan(o), v);
		}
	}

	private static uint FourCc(string s)
	{
		return s[0] | ((uint)s[1] << 8) | ((uint)s[2] << 16) | ((uint)s[3] << 24);
	}

	internal static string[] PortalTags(uint flags)
	{
		return (from f in PortalFlagNames
			where (flags & f.bit) != 0
			select f.name).ToArray();
	}
}
