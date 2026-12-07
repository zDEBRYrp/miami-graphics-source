using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using ImageMagick;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.Mapping;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;
using SharpDX;

namespace MiamiGraphics.Core.Services.Arena;

public static class ArenaBuilder
{
	internal sealed class ColPoly
	{
		public string Kind = "Triangle";

		public global::System.Numerics.Vector3[] V = Array.Empty<global::System.Numerics.Vector3>();

		public float R;

		public BoundMaterial_s Mat;

		public byte F;

		public ColPoly Moved(Matrix4x4 m, int room = -1)
		{
			global::System.Numerics.Vector3[] array = V.Select((global::System.Numerics.Vector3 p) => global::System.Numerics.Vector3.Transform(p, m)).ToArray();
			float determinant = m.GetDeterminant();
			float num = MathF.Cbrt(MathF.Abs(determinant));
			byte f = F;
			if (determinant < 0f && Kind == "Triangle" && array.Length == 3)
			{
				ref global::System.Numerics.Vector3 reference = ref array[1];
				ref global::System.Numerics.Vector3 reference2 = ref array[2];
				global::System.Numerics.Vector3 vector = array[2];
				global::System.Numerics.Vector3 vector2 = array[1];
				reference = vector;
				reference2 = vector2;
				f = (byte)((F & 1) | ((F & 2) << 1) | ((F & 4) >> 1));
			}
			BoundMaterial_s mat = Mat;
			if (room >= 0)
			{
				mat.RoomId = (byte)Math.Min(room, 31);
			}
			return new ColPoly
			{
				Kind = Kind,
				V = array,
				R = R * num,
				Mat = mat,
				F = f
			};
		}
	}

	internal sealed record CopyCollision(List<ColPoly> Polys, bool Embedded);

	public static class Options
	{
		public static bool OwnTxds = true;

		public static bool AnimScreens = true;

		public static bool AddModels = true;
	}

	public sealed class Report
	{
		public List<string> Files { get; } = new List<string>();

		public List<string> Warnings { get; } = new List<string>();

		public int TexturesChanged { get; set; }

		public int LodTextures { get; set; }

		public int PaletteColumns { get; set; }

		public int Hidden { get; set; }

		public int Texts { get; set; }

		public int SignLetters { get; set; }

		public int UvFixed { get; set; }

		public int PartsHidden { get; set; }

		public int LowerLooks { get; set; }

		public int SpecDimmed { get; set; }

		public int VideoClips { get; set; }

		public int Removed { get; set; }

		public int Objects { get; set; }

		public int Replaced { get; set; }

		public int Added { get; set; }

		public int Copies { get; set; }

		public int CopyCollisions { get; set; }

		public int Moved { get; set; }

		public int VanillaRecolored { get; set; }

		public int LampsOff { get; set; }

		public int AlphaFixed { get; set; }

		public int RoomsRelit { get; set; }

		public string? HallTimecycleMissing { get; set; }

		public int LightLifted { get; set; }

		public int FacadeSign { get; set; }

		public int LawnLetters { get; set; }

		public int FacadeLods { get; set; }

		public int NightWindows { get; set; }

		public int DayWindows { get; set; }

		public string? Timing { get; set; }

		public List<string> PackItyps { get; } = new List<string>();

		public List<string> RejectedKept { get; } = new List<string>();

		public List<string> TextureMisses { get; } = new List<string>();
	}

	private sealed class TexSnap
	{
		public ushort Width;

		public ushort Height;

		public ushort Depth;

		public ushort Stride;

		public TextureFormat Format;

		public byte Levels;

		public byte[] Data = Array.Empty<byte>();

		public int Edits;

		public static TexSnap Of(Texture t, int edits)
		{
			return new TexSnap
			{
				Width = t.Width,
				Height = t.Height,
				Depth = t.Depth,
				Stride = t.Stride,
				Format = t.Format,
				Levels = t.Levels,
				Data = (t.Data?.FullData ?? Array.Empty<byte>()),
				Edits = edits
			};
		}

		public void ApplyTo(Texture t)
		{
			t.Width = Width;
			t.Height = Height;
			t.Depth = Depth;
			t.Stride = Stride;
			t.Format = Format;
			t.Levels = Levels;
			t.Data = new TextureData
			{
				FullData = Data
			};
		}
	}

	private sealed class DeferMips : IDisposable
	{
		[ThreadStatic]
		private static DeferMips? _current;

		private readonly DeferMips? _outer;

		private readonly Texture _tex;

		public bool Active;

		public (byte[] px, int w, int h, bool dxt1, bool cluster, bool keepHue, TextureData? data)? Pending;

		public DeferMips(Texture tex)
		{
			_tex = tex;
			_outer = _current;
			_current = this;
		}

		public static DeferMips? For(Texture tex)
		{
			DeferMips current = _current;
			if (current == null || !current.Active || current._tex != tex)
			{
				return null;
			}
			return current;
		}

		public void Finish()
		{
			(byte[], int, int, bool, bool, bool, TextureData)? pending = Pending;
			if (pending.HasValue)
			{
				(byte[], int, int, bool, bool, bool, TextureData) valueOrDefault = pending.GetValueOrDefault();
				if (_tex.Data == valueOrDefault.Item7)
				{
					byte[] array = MagickDds(valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3, valueOrDefault.Item4, valueOrDefault.Item5, MipCount(valueOrDefault.Item2, valueOrDefault.Item3) - 1);
					ApplyDds(_tex, valueOrDefault.Item6 ? HueBlocks(array, valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3, valueOrDefault.Item4) : array);
				}
			}
			Pending = null;
		}

		public void Dispose()
		{
			_current = _outer;
		}
	}

	private sealed record VideoUse(int Shader, ArenaTexEdit Video, double U0, double V0, double U1, double V1, bool NeedsAnim = false);

	private sealed class YtypDocs
	{
		private readonly Dictionary<string, XmlDocument> _docs = new Dictionary<string, XmlDocument>(StringComparer.OrdinalIgnoreCase);

		public Dictionary<uint, uint> CloneOf { get; } = new Dictionary<uint, uint>();

		public Dictionary<uint, uint> TxdSourceOf { get; } = new Dictionary<uint, uint>();

		public Dictionary<uint, string> Recolored { get; } = new Dictionary<uint, string>();

		public HashSet<string> Own { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public HashSet<string>? Requested { get; set; }

		public Dictionary<string, List<ColPoly>> Collision { get; } = new Dictionary<string, List<ColPoly>>(StringComparer.OrdinalIgnoreCase);

		public void AddCollision(string mlo, IEnumerable<ColPoly> polys)
		{
			if (!Collision.TryGetValue(mlo, out List<ColPoly> value))
			{
				value = (Collision[mlo] = new List<ColPoly>());
			}
			value.AddRange(polys);
		}

		public XmlDocument Edit(YtypFile y)
		{
			return Edit(y.RpfFileEntry.Name, () => MetaXml.GetXml(y, out var _));
		}

		public IEnumerable<XmlDocument> Documents()
		{
			return _docs.Values;
		}

		public XmlDocument Edit(string name, Func<string> xml)
		{
			if (!_docs.TryGetValue(name, out XmlDocument value))
			{
				value = new XmlDocument();
				value.LoadXml(xml());
				_docs[name] = value;
			}
			return value;
		}

		public void Save(string outDir, Report rep)
		{
			if (_docs.Count == 0)
			{
				return;
			}
			string text = Path.Combine(Path.GetTempPath(), "mg_arena_ytyp_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(text);
			try
			{
				foreach (var (text3, xmlDocument2) in _docs)
				{
					if (Own.Contains(text3))
					{
						foreach (XmlNode item in xmlDocument2.DocumentElement.SelectNodes("miamiArchetypeTemplate").Cast<XmlNode>().ToList())
						{
							xmlDocument2.DocumentElement.RemoveChild(item);
						}
						if (xmlDocument2.SelectNodes("//archetypes/Item").Count == 0)
						{
							continue;
						}
					}
					byte[] data = XmlMeta.GetData(xmlDocument2, MetaFormat.RSC, text);
					if (data == null || data.Length == 0)
					{
						rep.Warnings.Add(text3 + ": не собрался");
						continue;
					}
					File.WriteAllBytes(Path.Combine(outDir, text3), data);
					if (!rep.Files.Contains(text3, StringComparer.OrdinalIgnoreCase))
					{
						rep.Files.Add(text3);
					}
					if (Own.Contains(text3) && !rep.PackItyps.Contains(text3, StringComparer.OrdinalIgnoreCase))
					{
						rep.PackItyps.Add(text3);
					}
				}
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

	private sealed class ScopeTextures
	{
		public Dictionary<string, byte[]> Models { get; } = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

		public Dictionary<string, List<string>> Embedded { get; } = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

		public HashSet<string> Covered { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
	}

	private sealed class ModelLook
	{
		public readonly HashSet<string> Uses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public readonly HashSet<string> Own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public bool Cloth;

		public static ModelLook? Of(string file, byte[] src)
		{
			bool cloth = false;
			DrawableBase drawableBase;
			try
			{
				if (file.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
				{
					YftFile yftFile = new YftFile();
					yftFile.Load(src);
					drawableBase = yftFile.Fragment?.Drawable;
					cloth = IsCloth(yftFile.Fragment);
				}
				else
				{
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(src);
					drawableBase = ydrFile.Drawable;
				}
			}
			catch
			{
				return null;
			}
			if (drawableBase == null)
			{
				return null;
			}
			ModelLook modelLook = new ModelLook
			{
				Cloth = cloth
			};
			ShaderFX[] array = drawableBase.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
			for (int i = 0; i < array.Length; i++)
			{
				ShaderParameter[] array2 = array[i]?.ParametersList?.Parameters ?? Array.Empty<ShaderParameter>();
				for (int j = 0; j < array2.Length; j++)
				{
					if (array2[j]?.Data is TextureBase { Name: not null } textureBase)
					{
						modelLook.Uses.Add(textureBase.Name);
					}
				}
			}
			Texture[] array3 = drawableBase.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
			foreach (Texture texture in array3)
			{
				if (texture != null && texture.Name != null)
				{
					modelLook.Own.Add(texture.Name);
				}
			}
			return modelLook;
		}
	}

	public sealed class TextMesh
	{
		public float[] Verts = Array.Empty<float>();

		public ushort[] Idx = Array.Empty<ushort>();

		public int Count => Verts.Length / 12;
	}

	public sealed class ModelMesh
	{
		public List<(float[] Verts, uint[] Idx)> Groups { get; } = new List<(float[], uint[])>();
	}

	internal sealed record StadiumLodRef(uint Hash, int Level, string Ydd, string Txd, global::System.Numerics.Vector3 P, string[] Of);

	internal readonly record struct LodFace(global::System.Numerics.Vector3 A, global::System.Numerics.Vector3 B, global::System.Numerics.Vector3 C, global::System.Numerics.Vector2 Ta, global::System.Numerics.Vector2 Tb, global::System.Numerics.Vector2 Tc);

	internal sealed record MloProp(string Id, string Archetype, global::System.Numerics.Vector3 Local, float YawDeg, float LodDist);

	internal sealed class LevelMesh
	{
		public int Level;

		public DrawableModel Model;

		public DrawableGeometry Geom;

		public global::System.Numerics.Vector3[] Pos = Array.Empty<global::System.Numerics.Vector3>();

		public global::System.Numerics.Vector3[]? Nrm;

		public global::System.Numerics.Vector2[]? Uv;

		public ushort[] Idx = Array.Empty<ushort>();

		public bool Live(int t)
		{
			int num = Idx[t];
			int num2 = Idx[t + 1];
			int num3 = Idx[t + 2];
			int num4 = Pos.Length;
			if (num < num4 && num2 < num4 && num3 < num4 && num != num2 && num2 != num3)
			{
				return num != num3;
			}
			return false;
		}

		public global::System.Numerics.Vector3 Facing(int t)
		{
			global::System.Numerics.Vector3 vector = Pos[Idx[t]];
			global::System.Numerics.Vector3 vector2 = Pos[Idx[t + 1]];
			global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Cross(vector2: Pos[Idx[t + 2]] - vector, vector1: vector2 - vector);
			if (value.LengthSquared() < 1E-14f)
			{
				return global::System.Numerics.Vector3.Zero;
			}
			value = global::System.Numerics.Vector3.Normalize(value);
			if (Nrm != null && global::System.Numerics.Vector3.Dot(Nrm[Idx[t]] + Nrm[Idx[t + 1]] + Nrm[Idx[t + 2]], value) < 0f)
			{
				value = -value;
			}
			return value;
		}
	}

	internal sealed class TriGrid
	{
		private readonly float _cell;

		private readonly List<global::System.Numerics.Vector3> _v = new List<global::System.Numerics.Vector3>();

		private readonly List<int> _tags = new List<int>();

		private readonly Dictionary<(int, int, int), List<int>> _grid = new Dictionary<(int, int, int), List<int>>();

		private readonly List<int> _big = new List<int>();

		private int[] _stamp = Array.Empty<int>();

		private int _query;

		public int Count => _tags.Count;

		public TriGrid(float cell)
		{
			_cell = Math.Max(0.05f, cell);
		}

		public int Tag(int i)
		{
			return _tags[i];
		}

		public (global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c) Tri(int i)
		{
			return (a: _v[i * 3], b: _v[i * 3 + 1], c: _v[i * 3 + 2]);
		}

		private int C(float x)
		{
			return (int)MathF.Floor(x / _cell);
		}

		public int Add(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, int tag)
		{
			int count = _tags.Count;
			_v.Add(a);
			_v.Add(b);
			_v.Add(c);
			_tags.Add(tag);
			global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Min(a, global::System.Numerics.Vector3.Min(b, c));
			global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Max(a, global::System.Numerics.Vector3.Max(b, c));
			int num = C(vector.X);
			int num2 = C(vector.Y);
			int num3 = C(vector.Z);
			int num4 = C(vector2.X);
			int num5 = C(vector2.Y);
			int num6 = C(vector2.Z);
			if (num4 - num > 16 || num5 - num2 > 16 || num6 - num3 > 16)
			{
				_big.Add(count);
				return count;
			}
			for (int i = num; i <= num4; i++)
			{
				for (int j = num2; j <= num5; j++)
				{
					for (int k = num3; k <= num6; k++)
					{
						if (!_grid.TryGetValue((i, j, k), out List<int> value))
						{
							value = (_grid[(i, j, k)] = new List<int>());
						}
						value.Add(count);
					}
				}
			}
			return count;
		}

		public int Nearest(global::System.Numerics.Vector3 p, float maxDist, out global::System.Numerics.Vector3 bary, out float dist, Func<int, bool>? ok = null)
		{
			dist = float.MaxValue;
			if (_stamp.Length < _tags.Count)
			{
				_stamp = new int[Math.Max(_tags.Count, _stamp.Length * 2)];
			}
			if (++_query == int.MaxValue)
			{
				Array.Clear(_stamp);
				_query = 1;
			}
			int best = -1;
			float bestD2 = maxDist * maxDist;
			global::System.Numerics.Vector3 bestBary = default;
			foreach (int item in _big)
			{
				Try(item);
			}
			float num = Math.Min(maxDist, _cell);
			while (true)
			{
				int num2 = C(p.X - num);
				int num3 = C(p.Y - num);
				int num4 = C(p.Z - num);
				int num5 = C(p.X + num);
				int num6 = C(p.Y + num);
				int num7 = C(p.Z + num);
				for (int i = num2; i <= num5; i++)
				{
					for (int j = num3; j <= num6; j++)
					{
						for (int k = num4; k <= num7; k++)
						{
							if (!_grid.TryGetValue((i, j, k), out List<int> value))
							{
								continue;
							}
							foreach (int item2 in value)
							{
								Try(item2);
							}
						}
					}
				}
				if ((best >= 0 && bestD2 <= num * num) || num >= maxDist)
				{
					break;
				}
				num = Math.Min(maxDist, num * 2f);
			}
			bary = bestBary;
			if (best >= 0)
			{
				dist = MathF.Sqrt(bestD2);
			}
			return best;
			void Try(int num8)
			{
				if (_stamp[num8] != _query)
				{
					_stamp[num8] = _query;
					if (ok == null || ok(num8))
					{
						global::System.Numerics.Vector3 value2 = ClosestOnTri(p, _v[num8 * 3], _v[num8 * 3 + 1], _v[num8 * 3 + 2], out var bary2);
						float num9 = global::System.Numerics.Vector3.DistanceSquared(p, value2);
						if (num9 <= bestD2)
						{
							bestD2 = num9;
							best = num8;
							bestBary = bary2;
						}
					}
				}
			}
		}
	}

	internal readonly record struct UvTwin(global::System.Numerics.Vector3 Lo, global::System.Numerics.Vector3 Hi, double U0, double V0, double U1, double V1);

	private sealed class ModelFile
	{
		public bool Yft;

		public DrawableBase? Drawable;

		private YdrFile? _ydr;

		private YftFile? _yft;

		public DrawableBase? Cloth => _yft?.Fragment?.DrawableCloth;

		public static ModelFile Load(string file, byte[] src)
		{
			if (file.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
			{
				YftFile yftFile = new YftFile();
				yftFile.Load(src);
				return new ModelFile
				{
					Yft = true,
					_yft = yftFile,
					Drawable = yftFile.Fragment?.Drawable
				};
			}
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(src);
			return new ModelFile
			{
				_ydr = ydrFile,
				Drawable = ydrFile.Drawable
			};
		}

		public byte[] Save()
		{
			if (_yft == null)
			{
				return _ydr.Save();
			}
			return _yft.Save();
		}
	}

	private sealed class LookAcc
	{
		public float W;

		public float Wh;

		public float Wch;

		public global::System.Numerics.Vector3 Ha;

		public global::System.Numerics.Vector3 Hb;

		public global::System.Numerics.Vector3 Lb;

		public global::System.Numerics.Vector3 Dl;

		public bool Moved
		{
			get
			{
				if (W > 0f && Wh > 0f)
				{
					return Wch / W > 0.02f;
				}
				return false;
			}
		}

		public void Add((global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 a)? high, global::System.Numerics.Vector3 dl, global::System.Numerics.Vector3 lb, float w)
		{
			W += w;
			Dl += dl * w;
			Lb += lb * w;
			if (high.HasValue)
			{
				(global::System.Numerics.Vector3, global::System.Numerics.Vector3) valueOrDefault = high.GetValueOrDefault();
				Wh += w;
				Ha += valueOrDefault.Item2 * w;
				Hb += valueOrDefault.Item1 * w;
				Wch += w * Changedness(valueOrDefault.Item1, valueOrDefault.Item2);
			}
		}

		public global::System.Numerics.Vector3 Target(global::System.Numerics.Vector3? orig = null)
		{
			global::System.Numerics.Vector3 vector = orig ?? (Lb / W);
			if (!(Wh <= 0f))
			{
				return LookTarget(vector, Ha / Wh, Hb / Wh, Wch / W);
			}
			return vector;
		}
	}

	private sealed class HighLook
	{
		public LevelMesh MeshA;

		public LevelMesh MeshB;

		public TexSampler DifB;

		public TexSampler DifA;

		public PaletteRead? PalB;

		public PaletteRead? PalA;

		public byte[]? Blue;
	}

	internal sealed class TexSampler
	{
		private readonly byte[] _px;

		private readonly int _w;

		private readonly int _h;

		public TexSampler(byte[] px, int w, int h)
		{
			while (Math.Max(w, h) > 128 && w > 1 && h > 1)
			{
				(px, w, h) = Half(px, w, h);
			}
			_px = px;
			_w = w;
			_h = h;
		}

		public global::System.Numerics.Vector3 Sample(global::System.Numerics.Vector2 uv)
		{
			float num = uv.X * (float)_w - 0.5f;
			float num2 = uv.Y * (float)_h - 0.5f;
			if (!float.IsFinite(num) || !float.IsFinite(num2))
			{
				return new global::System.Numerics.Vector3(128f);
			}
			int num3 = (int)MathF.Floor(num);
			int num4 = (int)MathF.Floor(num2);
			float amount = num - (float)num3;
			float amount2 = num2 - (float)num4;
			return global::System.Numerics.Vector3.Lerp(global::System.Numerics.Vector3.Lerp(At(num3, num4), At(num3 + 1, num4), amount), global::System.Numerics.Vector3.Lerp(At(num3, num4 + 1), At(num3 + 1, num4 + 1), amount), amount2);
			global::System.Numerics.Vector3 At(int xx, int yy)
			{
				xx = (xx % _w + _w) % _w;
				yy = (yy % _h + _h) % _h;
				int num5 = (yy * _w + xx) * 4;
				return new global::System.Numerics.Vector3((int)_px[num5 + 2], (int)_px[num5 + 1], (int)_px[num5]);
			}
		}
	}

	internal sealed class PaletteRead
	{
		private readonly byte[] _px;

		private readonly int _w;

		private readonly int _h;

		public int Rows => _h;

		public PaletteRead(byte[] px, int w, int h)
		{
			_px = px;
			_w = w;
			_h = h;
		}

		public global::System.Numerics.Vector3 At(int col, int row)
		{
			int num = Math.Clamp(col, 0, _w - 1);
			int num2 = (Math.Clamp(row, 0, _h - 1) * _w + num) * 4;
			return new global::System.Numerics.Vector3((int)_px[num2 + 2], (int)_px[num2 + 1], (int)_px[num2]) / 255f;
		}
	}

	internal sealed class LookSource
	{
		private readonly ArenaBase _b;

		private readonly string _outDir;

		private readonly IReadOnlyDictionary<string, string>? _swap;

		private readonly object _baseLock = new object();

		private readonly ConcurrentDictionary<string, Lazy<YtdFile?>> _ytd = new ConcurrentDictionary<string, Lazy<YtdFile>>(StringComparer.OrdinalIgnoreCase);

		private readonly ConcurrentDictionary<string, List<string>> _chains = new ConcurrentDictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

		private readonly ConcurrentDictionary<Texture, Lazy<TexSampler?>> _samplers = new ConcurrentDictionary<Texture, Lazy<TexSampler>>(ReferenceEqualityComparer.Instance);

		private readonly ConcurrentDictionary<Texture, Lazy<PaletteRead?>> _palettes = new ConcurrentDictionary<Texture, Lazy<PaletteRead>>(ReferenceEqualityComparer.Instance);

		public LookSource(ArenaBase b, string outDir, IReadOnlyDictionary<string, string>? swap)
		{
			_b = b;
			_outDir = outDir;
			_swap = swap;
		}

		public List<string> Chain(string model)
		{
			if (_chains.TryGetValue(model, out List<string> value))
			{
				return value;
			}
			lock (_baseLock)
			{
				value = (_b.Archetypes.TryGetValue(JenkHash.GenHash(model.ToLowerInvariant()), out Archetype value2) ? _b.TxdChain(_b.NameOf(value2._BaseArchetypeDef.textureDictionary.Hash)) : new List<string>());
			}
			return _chains.GetOrAdd(model, value);
		}

		private string? OutTxd(string txd)
		{
			string text = ((_swap != null && _swap.TryGetValue(txd, out string value)) ? value : txd);
			if (!File.Exists(Path.Combine(_outDir, text + ".ytd")))
			{
				return null;
			}
			return text;
		}

		public bool MayChange(string file)
		{
			if (File.Exists(Path.Combine(_outDir, file)))
			{
				return true;
			}
			return Chain(Path.GetFileNameWithoutExtension(file)).Any((string t) => OutTxd(t) != null);
		}

		private YtdFile? Ytd(string key, Func<byte[]?> bytes)
		{
			return _ytd.GetOrAdd(key, (string _) => new Lazy<YtdFile>(() =>
			{
				try
				{
					byte[] array = bytes();
					if (array == null)
					{
						return (YtdFile?)null;
					}
					YtdFile ytdFile = new YtdFile();
					ytdFile.Load(array);
					return ytdFile;
				}
				catch
				{
					return (YtdFile?)null;
				}
			})).Value;
		}

		private byte[]? ReadBase(string file)
		{
			lock (_baseLock)
			{
				return _b.Read(file);
			}
		}

		private static Texture? In(TextureDictionary? td, string tn)
		{
			return td?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase));
		}

		public Texture? Find(DrawableBase d, string model, string tn, bool after, DrawableBase? main = null)
		{
			Texture texture = In(d.ShaderGroup?.TextureDictionary, tn);
			if (texture != null)
			{
				return texture;
			}
			if (main != null)
			{
				Texture texture2 = In(main.ShaderGroup?.TextureDictionary, tn);
				if (texture2 != null)
				{
					return texture2;
				}
			}
			foreach (string txd in Chain(model))
			{
				if (after)
				{
					string o = OutTxd(txd);
					if (o != null)
					{
						Texture texture3 = In(Ytd("out:" + o, () => File.ReadAllBytes(Path.Combine(_outDir, o + ".ytd")))?.TextureDict, tn);
						if (texture3 != null)
						{
							return texture3;
						}
					}
				}
				Texture texture4 = In(Ytd("base:" + txd, () => ReadBase(txd + ".ytd"))?.TextureDict, tn);
				if (texture4 != null)
				{
					return texture4;
				}
			}
			Texture texture5 = In(Ytd("base:core_shared.ytd", () => ReadBase("core_shared.ytd"))?.TextureDict, tn);
			if (texture5 != null)
			{
				return texture5;
			}
			return null;
		}

		public TexSampler? Sampler(Texture? t)
		{
			if (t == null)
			{
				return null;
			}
			return _samplers.GetOrAdd(t, (Texture tt) => new Lazy<TexSampler>(() =>
			{
				try
				{
					return new TexSampler(Pixels(tt), tt.Width, tt.Height);
				}
				catch
				{
					return (TexSampler?)null;
				}
			})).Value;
		}

		public PaletteRead? Palette(Texture t)
		{
			return _palettes.GetOrAdd(t, (Texture tt) => new Lazy<PaletteRead>(() =>
			{
				try
				{
					return new PaletteRead(Pixels(tt), tt.Width, tt.Height);
				}
				catch
				{
					return (PaletteRead?)null;
				}
			})).Value;
		}
	}

	private sealed class NightPic
	{
		public string? Owner;

		public double U0;

		public double V0;

		public double U1;

		public double V1;

		public byte[]? Mask;

		public int W;

		public int H;

		public bool Covers(global::System.Numerics.Vector2 uv)
		{
			double num = uv.X;
			double num2 = uv.Y;
			if (num < 0.0 || num > 1.0)
			{
				num -= Math.Floor(num);
			}
			if (num2 < 0.0 || num2 > 1.0)
			{
				num2 -= Math.Floor(num2);
			}
			if (num < U0 || num > U1 || num2 < V0 || num2 > V1)
			{
				return false;
			}
			if (Mask == null)
			{
				return true;
			}
			int num3 = Math.Clamp((int)((num - U0) / Math.Max(1E-09, U1 - U0) * (double)W), 0, W - 1);
			int num4 = Math.Clamp((int)((num2 - V0) / Math.Max(1E-09, V1 - V0) * (double)H), 0, H - 1);
			return Mask[num4 * W + num3] >= 128;
		}
	}

	private struct NightTri
	{
		public global::System.Numerics.Vector3 A;

		public global::System.Numerics.Vector3 B;

		public global::System.Numerics.Vector3 C;

		public global::System.Numerics.Vector3 N;

		public global::System.Numerics.Vector2 Ta;

		public global::System.Numerics.Vector2 Tb;

		public global::System.Numerics.Vector2 Tc;

		public NightPic[]? Pics;

		public bool Opaque;

		public bool Removed;
	}

	private sealed class FloorTris
	{
		public readonly List<(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, int room)> Tris = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, int)>();
	}

	public sealed record TextureMiss(string Archetype, string Model, string Texture, string Txd, string Kind)
	{
		public override string ToString()
		{
			return $"{Archetype} ({Model}): {Texture} нет в {Txd} [{Kind}]";
		}
	}

	private enum TexState
	{
		Found,
		Missing,
		Unknown
	}

	private readonly record struct ArchRef(uint Asset, uint Txd, uint Dd);

	internal const string BannerTex = "xj_v_fameorshamebanner";

	internal const string BannerLodTex = "sp1_10_banners_lod";

	internal const string BannerLodTxd = "sp1_10_lod.ytd";

	internal const uint NoEmbeddedCollision = 4u;

	private static readonly ConditionalWeakTable<ArenaBase, Dictionary<string, List<ColPoly>?>> MloColCache = new ConditionalWeakTable<ArenaBase, Dictionary<string, List<ColPoly>>>();

	private static readonly ConditionalWeakTable<ArenaBase, Dictionary<uint, List<ColPoly>?>> EmbColCache = new ConditionalWeakTable<ArenaBase, Dictionary<uint, List<ColPoly>>>();

	private static readonly ConditionalWeakTable<ArenaBase, Dictionary<uint, global::System.Numerics.Vector3[]?>> RenderTrisCache = new ConditionalWeakTable<ArenaBase, Dictionary<uint, global::System.Numerics.Vector3[]>>();

	private static readonly (int, int, int)[] BoxTris = new (int, int, int)[12]
	{
		(0, 2, 3),
		(0, 3, 1),
		(4, 5, 7),
		(4, 7, 6),
		(0, 1, 5),
		(0, 5, 4),
		(2, 6, 7),
		(2, 7, 3),
		(0, 4, 6),
		(0, 6, 2),
		(1, 3, 7),
		(1, 7, 5)
	};

	private const float OwnColReach = 0.5f;

	private const float OwnColMean = 0.4f;

	private static readonly SemaphoreSlim Heavy = new SemaphoreSlim(Math.Clamp(Environment.ProcessorCount - 1, 1, 4));

	internal const int VideoAtlasMax = 8192;

	private static readonly SemaphoreSlim VideoGate = new SemaphoreSlim(1, 1);

	private const string VideoCacheTag = "_c1";

	private const int VideoCacheKeep = 16;

	private static readonly HashSet<uint> EmissiveShaders = new string[19]
	{
		"emissive", "emissive_alpha", "emissive_tnt", "emissive_alpha_tnt", "emissive_clip", "emissive_speedometer", "emissivestrong", "emissivestrong_alpha", "emissivenight", "emissivenight_alpha",
		"emissivenight_geomnightonly", "decal_emissive_only", "decal_emissivenight_only", "glass_emissive", "glass_emissive_alpha", "glass_emissivenight", "glass_emissivenight_alpha", "normal_spec_emissive", "normal_spec_reflect_emissivenight"
	}.SelectMany((string n) => new uint[2]
	{
		JenkHash.GenHash(n),
		JenkHash.GenHash(n + ".sps")
	}).ToHashSet();

	private const int StripRows = 256;

	private const string VoidArch = "miami_void";

	private const uint PortalAllowClosing = 64u;

	private const string OwnTemplateTag = "miamiArchetypeTemplate";

	internal const float OpaqueStickerLift = 0.006f;

	private const int StepKeysMax = 256;

	private const int SeqFrames = 1024;

	public const int MaxAdded = 40;

	public const int MaxStickers = 80;

	public const int MaxCopies = 100;

	public const int MaxMoves = 300;

	private const float OwnYmapReach = 250f;

	private const double DarkPaintLuma = 64.0;

	private static readonly uint SpecIntensityHash = JenkHash.GenHash("specularintensitymult");

	private static readonly uint ReflectPowerHash = JenkHash.GenHash("reflectivepower");

	public const string FacadeSignModel = "sp1_10_mainwall_1";

	private const string SignPalette = "arena_sign_normal_spec_tnt";

	private const string SignDiffuse = "plastic_tnt_new_basecolor";

	private const string SignDots = "emissive";

	private const string SignGlow = "plane_light_512";

	public static readonly int[] SignColumn = new int[2] { 64, 192 };

	public const string LawnLettersModel = "sp1_10_ground_1";

	public const string LawnPostsModel = "sp1_10_sign_bars_hd";

	private const string LawnLettersTex = "dh_ch02_signmetal02";

	private const string LawnLettersOwnTex = "miami_lawn_letters";

	internal static readonly float[] LawnLettersBox = new float[6] { -4f, 98.5f, 4f, 30.5f, 105f, 8.2f };

	public const string FarLodRpfRel = "x64/levels/gta5/_cityw/sanpedro_01/sanpedro.rpf";

	public const string OutsideLodDir = "lod";

	internal static readonly Dictionary<string, string?> StadiumLodHome = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["sp1_10_slod1_children.ydd"] = "x64/levels/gta5/_cityw/sanpedro_01/sanpedro.rpf",
		["sp1_lod_10_11_children.ydd"] = "x64/levels/gta5/_cityw/sanpedro_01/sanpedro.rpf",
		["sp1_lod_10_11_children.ytd"] = "x64/levels/gta5/_cityw/sanpedro_01/sanpedro.rpf",
		["sp1_10_roofbars_slod_children.ydd"] = "x64/levels/gta5/_cityw/sanpedro_01/sanpedro.rpf",
		["sp1_lod_slod4_children.ydd"] = "x64/levels/gta5/_cityw/sanpedro_01/sanpedro.rpf",
		["sp1_10_lod.ytd"] = "x64/levels/gta5/_cityw/sanpedro_01/sp1_10.rpf",
		["sp1_10__roofbars_lod.ytd"] = "x64/levels/gta5/_cityw/sanpedro_01/sp1_10.rpf",
		["sp1_lod_slod2.ytd"] = null
	};

	internal static readonly (string model, global::System.Numerics.Vector3 p)[] StadiumHd = new (string, global::System.Numerics.Vector3)[28]
	{
		("sp1_10_mainwall_1", new global::System.Numerics.Vector3(-324.3099f, -1968.5984f, 43.685905f)),
		("sp1_10_ground_1", new global::System.Numerics.Vector3(-352.18372f, -1955.1145f, 23.32814f)),
		("sp1_10_ground_2", new global::System.Numerics.Vector3(-259.2732f, -1986.8108f, 25.73375f)),
		("sp1_10_roof01", new global::System.Numerics.Vector3(-324.08548f, -1968.5984f, 54.467453f)),
		("sp1_10_roofbars", new global::System.Numerics.Vector3(-324.08545f, -1968.5984f, 54.467453f)),
		("sp1_10_sidebars_hd", new global::System.Numerics.Vector3(-324.3098f, -1968.5984f, 48.323402f)),
		("sp1_10_fizza_01", new global::System.Numerics.Vector3(-324.30994f, -1968.5986f, 43.426445f)),
		("sp1_10_brand_01_wip_dontdelq", new global::System.Numerics.Vector3(-324.30707f, -1968.586f, 43.22357f)),
		("sp1_10_wind01", new global::System.Numerics.Vector3(-263.0603f, -1977.6011f, 35.93563f)),
		("sp1_10_wind02", new global::System.Numerics.Vector3(-309.9931f, -2031.6797f, 35.935646f)),
		("sp1_10_wind03", new global::System.Numerics.Vector3(-385.58557f, -1962.6833f, 35.929665f)),
		("sp1_10_wind04", new global::System.Numerics.Vector3(-338.34106f, -1907.1868f, 35.935646f)),
		("sp1_10_hedge01", new global::System.Numerics.Vector3(-395.31317f, -1967.02f, 27.632782f)),
		("sp1_10_hedge02", new global::System.Numerics.Vector3(-328.49384f, -1871.922f, 26.731003f)),
		("sp1_10_hedge03", new global::System.Numerics.Vector3(-270.21555f, -1977.3796f, 29.156708f)),
		("sp1_10_details2", new global::System.Numerics.Vector3(-229.09908f, -2054.5383f, 37.475693f)),
		("sp1_10_details3", new global::System.Numerics.Vector3(-352.46783f, -2035.7144f, 39.932007f)),
		("sp1_10_details4", new global::System.Numerics.Vector3(-417.8258f, -1936.9689f, 36.48832f)),
		("sp1_10_details5", new global::System.Numerics.Vector3(-361.53638f, -1871.3093f, 31.705688f)),
		("sp1_10_details6", new global::System.Numerics.Vector3(-286.2205f, -1886.6655f, 39.61644f)),
		("sp1_10_details7", new global::System.Numerics.Vector3(-218.89377f, -1938.2559f, 33.31607f)),
		("sp1_10_sign_bars_hd", new global::System.Numerics.Vector3(-340.58264f, -1853.4873f, 26.635605f)),
		("sp1_10_fences_hd_01", new global::System.Numerics.Vector3(-177.4211f, -1939.2261f, 27.397964f)),
		("sp1_10_fences_hd_02", new global::System.Numerics.Vector3(-177.942f, -2033.0771f, 27.397964f)),
		("sp1_10_fences_hd_03", new global::System.Numerics.Vector3(-195.30554f, -2070.5845f, 27.397964f)),
		("sp1_10_fences_hd_04", new global::System.Numerics.Vector3(-232.20845f, -2099.6748f, 27.397934f)),
		("sp1_10_fences_hd_05", new global::System.Numerics.Vector3(-269.63403f, -2094.019f, 27.397934f)),
		("sp1_10_fences_hd_06", new global::System.Numerics.Vector3(-175.6437f, -1981.5356f, 27.397964f))
	};

	private static readonly string[] StadiumLod1Of = new string[18]
	{
		"sp1_10_mainwall_1", "sp1_10_ground_1", "sp1_10_ground_2", "sp1_10_roof01", "sp1_10_wind01", "sp1_10_wind02", "sp1_10_wind03", "sp1_10_wind04", "sp1_10_sidebars_hd", "sp1_10_hedge01",
		"sp1_10_hedge02", "sp1_10_hedge03", "sp1_10_fences_hd_01", "sp1_10_fences_hd_02", "sp1_10_fences_hd_03", "sp1_10_fences_hd_04", "sp1_10_fences_hd_05", "sp1_10_fences_hd_06"
	};

	internal static readonly StadiumLodRef[] StadiumLods = new StadiumLodRef[22]
	{
		new StadiumLodRef(1617459313u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-324.3098f, -1968.5984f, 43.57628f), new string[1] { "sp1_10_mainwall_1" }),
		new StadiumLodRef(468932142u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-310.95947f, -1963.0776f, 26.399338f), new string[1] { "sp1_10_ground_1" }),
		new StadiumLodRef(2546057270u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-310.95947f, -1963.0776f, 26.399338f), new string[1] { "sp1_10_ground_2" }),
		new StadiumLodRef(3742701450u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-324.30908f, -1968.5991f, 65.18001f), new string[1] { "sp1_10_roof01" }),
		new StadiumLodRef(1729078652u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-262.44525f, -1975.6841f, 35.10047f), new string[1] { "sp1_10_wind01" }),
		new StadiumLodRef(1391501783u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-309.69675f, -2032.2571f, 35.100456f), new string[1] { "sp1_10_wind02" }),
		new StadiumLodRef(1220379959u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-386.19897f, -1963.5913f, 35.10047f), new string[1] { "sp1_10_wind03" }),
		new StadiumLodRef(1790997551u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-340.70587f, -1904.9443f, 35.10047f), new string[1] { "sp1_10_wind04" }),
		new StadiumLodRef(1817845103u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-324.3098f, -1968.5984f, 48.281822f), new string[1] { "sp1_10_sidebars_hd" }),
		new StadiumLodRef(3795168006u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-395.30875f, -1967.0242f, 27.5988f), new string[1] { "sp1_10_hedge01" }),
		new StadiumLodRef(2799067879u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-328.51f, -1871.9169f, 26.703995f), new string[1] { "sp1_10_hedge02" }),
		new StadiumLodRef(3509218670u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-270.22235f, -1977.3833f, 29.159012f), new string[1] { "sp1_10_hedge03" }),
		new StadiumLodRef(385126455u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-177.4211f, -1939.2261f, 27.397964f), new string[1] { "sp1_10_fences_hd_01" }),
		new StadiumLodRef(4100442910u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-177.942f, -2033.0771f, 27.397964f), new string[1] { "sp1_10_fences_hd_02" }),
		new StadiumLodRef(114454515u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-195.30554f, -2070.5845f, 27.397964f), new string[1] { "sp1_10_fences_hd_03" }),
		new StadiumLodRef(3490251361u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-232.20845f, -2099.6748f, 27.397934f), new string[1] { "sp1_10_fences_hd_04" }),
		new StadiumLodRef(98135557u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-269.63403f, -2094.019f, 27.397934f), new string[1] { "sp1_10_fences_hd_05" }),
		new StadiumLodRef(692466906u, 1, "sp1_10_slod1_children", "sp1_10_lod", new global::System.Numerics.Vector3(-175.6437f, -1981.5356f, 27.397964f), new string[1] { "sp1_10_fences_hd_06" }),
		new StadiumLodRef(2214327426u, 1, "sp1_10_roofbars_slod_children", "sp1_10__roofbars_lod", new global::System.Numerics.Vector3(-324.08545f, -1968.5984f, 54.467453f), new string[1] { "sp1_10_roofbars" }),
		new StadiumLodRef(767379765u, 2, "sp1_lod_10_11_children", "sp1_lod_10_11_children", new global::System.Numerics.Vector3(-308.54312f, -1978.1084f, 40.4749f), StadiumLod1Of),
		new StadiumLodRef(607501095u, 2, "sp1_lod_10_11_children", "sp1_lod_10_11_children", new global::System.Numerics.Vector3(-308.5473f, -1978.1084f, 39.756493f), new string[1] { "sp1_10_roofbars" }),
		new StadiumLodRef(345787702u, 3, "sp1_lod_slod4_children", "sp1_lod_slod2", new global::System.Numerics.Vector3(-230.67712f, -2018.0107f, 36.00287f), StadiumLod1Of.Append("sp1_10_roofbars").ToArray())
	};

	private static readonly (string ydd, uint hash, string tex)[] SignLods = new (string, uint, string)[2]
	{
		("sp1_10_slod1_children", 1617459313u, "sp1_10_roof_lod_mj"),
		("sp1_lod_10_11_children", 767379765u, "sp1_10_rsd_dr_ground_slod_mj")
	};

	internal static readonly float[] SignLodBox = new float[6] { 33f, 42f, 7.5f, 54f, 62f, 14.5f };

	private static readonly (string ydd, uint hash)[] LetterLods = new (string, uint)[2]
	{
		("sp1_10_slod1_children", 468932142u),
		("sp1_lod_10_11_children", 767379765u)
	};

	private const string SignWallTex = "sp1_10_rsn_mc_wall_0001";

	private const float PlateGap = 1f;

	public const string FacadeDlc = "mazearena";

	public const string FacadeRpfRel = "x64/levels/gta5/_cityw/sanpedro_01/sp1_10.rpf";

	private const double HueWeight = 16.0;

	private const double HueTolerance = 1.25;

	internal static readonly string[] LevelTags = new string[4] { "DrawableModelsHigh", "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" };

	internal static readonly global::System.Numerics.Vector3[] FaceSamples = new global::System.Numerics.Vector3[4]
	{
		new global::System.Numerics.Vector3(1f / 3f, 1f / 3f, 1f / 3f),
		new global::System.Numerics.Vector3(0.6f, 0.2f, 0.2f),
		new global::System.Numerics.Vector3(0.2f, 0.6f, 0.2f),
		new global::System.Numerics.Vector3(0.2f, 0.2f, 0.6f)
	};

	private const double HighFixSlack = 0.02;

	private const double TwinIoU = 0.8;

	private const float TwinMargin = 0.01f;

	internal const float LookSpacing = 0.005f;

	internal const int LookMaxSamples = 16384;

	private const float MloGapMin = 30f;

	internal const float MloGapSize = 3f;

	private static readonly string[] GraftLodTags = new string[4] { "DrawableModelsHigh", "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" };

	private const float NightBehind = 0.6f;

	private const float NightFront = 2.5f;

	private const float NightDark = 32f;

	internal const byte OwnAlphaCut = 77;

	internal const float BackFaceGap = 0.001f;

	private const float StubHdSize = 3f;

	internal const float CopyLodMin = 200f;

	private const float FloorReach = 15f;

	private static readonly ConditionalWeakTable<ArenaBase, Dictionary<string, FloorTris?>> FloorCache = new ConditionalWeakTable<ArenaBase, Dictionary<string, FloorTris>>();

	private static readonly (int e0, int e1)[] Mix5 = MixTable(5);

	private static readonly (int e0, int e1)[] Mix6 = MixTable(6);

	private const float StickerLevelGap = 0.004f;

	private const float StickerLevelMiss = 0.01f;

	private const float StickerLevelReach = 0.15f;

	private const float StickerLevelMaxLift = 0.08f;

	private static readonly Regex SceneWhereRx = new Regex("^(ytd|ydr|yft):(.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly HashSet<uint> LitShaders = new string[23]
	{
		"default", "default_spec", "default_tnt", "default_detail", "normal", "normal_tnt", "normal_spec", "normal_spec_tnt", "spec", "spec_tnt",
		"normal_detail", "normal_detail_tnt", "normal_spec_detail", "normal_spec_detail_tnt", "normal_reflect", "normal_spec_reflect", "normal_spec_reflect_tnt", "spec_reflect", "reflect", "normal_pxm",
		"normal_pxm_tnt", "normal_spec_pxm", "normal_spec_pxm_tnt"
	}.SelectMany((string n) => new uint[2]
	{
		JenkHash.GenHash(n),
		JenkHash.GenHash(n + ".sps")
	}).ToHashSet();

	private static readonly HashSet<uint> CutoutShaders = new string[8] { "cutout", "cutout_tnt", "normal_cutout", "normal_cutout_tnt", "normal_spec_cutout", "normal_spec_cutout_tnt", "cutout_fence", "cutout_fence_normal" }.SelectMany((string n) => new uint[2]
	{
		JenkHash.GenHash(n),
		JenkHash.GenHash(n + ".sps")
	}).ToHashSet();

	private const byte UnlitLight = 16;

	private const string HallMlo = "mj_ma_int2_shell_col";

	private static int Workers => HeavyWork.Workers;

	internal static int BannersOnLods(ArenaBase b, string outDir, Report rep)
	{
		Texture texture = null;
		string[] array = new string[2] { "sp1_10_stadium+hi.ytd", "sp1_10_stadium.ytd" };
		foreach (string text in array)
		{
			string path = Path.Combine(outDir, text);
			if (!File.Exists(path))
			{
				continue;
			}
			Texture texture2 = YtdTexture(File.ReadAllBytes(path), "xj_v_fameorshamebanner");
			if (texture2 == null)
			{
				continue;
			}
			byte[] array2 = b.Read(text);
			if (array2 != null)
			{
				Texture texture3 = YtdTexture(array2, "xj_v_fameorshamebanner");
				if (texture3 != null && SameTexture(texture2, texture3))
				{
					continue;
				}
			}
			texture = texture2;
			break;
		}
		if (texture == null)
		{
			return 0;
		}
		byte[] array3 = LodBytes(b, outDir, "sp1_10_lod.ytd");
		if (array3 == null)
		{
			rep.Warnings.Add("баннеры на колоннах издалека: нет sp1_10_lod.ytd (исходники снаружи без outside/lod - нужен outside_v2), с 90 м на них прежняя картинка");
			return 0;
		}
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(array3);
		Texture texture4 = ytdFile.TextureDict?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, "sp1_10_banners_lod", StringComparison.OrdinalIgnoreCase));
		if (texture4 == null)
		{
			rep.Warnings.Add("баннеры на колоннах издалека: в sp1_10_lod.ytd нет sp1_10_banners_lod");
			return 0;
		}
		byte[] array4 = Pixels(texture4);
		BannerLodPixels(Pixels(texture), texture.Width, texture.Height, array4, texture4.Width, texture4.Height);
		Encode(texture4, array4, texture4.Width, texture4.Height);
		File.WriteAllBytes(Path.Combine(outDir, "sp1_10_lod.ytd"), ytdFile.Save());
		return 1;
	}

	private static Texture? YtdTexture(byte[] ytd, string name)
	{
		try
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(ytd);
			return ytdFile.TextureDict?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, name, StringComparison.OrdinalIgnoreCase));
		}
		catch
		{
			return null;
		}
	}

	internal static void BannerLodPixels(byte[] hd, int W, int H, byte[] lod, int w, int h)
	{
		int num = h / 2;
		int num2 = w / 2;
		int num3 = W / 2;
		if (num2 == 0 || num3 == 0 || h - num == 0)
		{
			return;
		}
		for (int i = num; i < h; i++)
		{
			double d = (double)(i - num) * (double)H / (double)(h - num);
			double a = (double)(i + 1 - num) * (double)H / (double)(h - num);
			int num4 = Math.Clamp((int)Math.Floor(d), 0, H - 1);
			int num5 = Math.Clamp((int)Math.Ceiling(a), num4 + 1, H);
			for (int j = 0; j < w; j++)
			{
				bool flag = j >= num2;
				int num6 = (flag ? num2 : 0);
				int num7 = (flag ? (w - num2) : num2);
				int num8 = (flag ? num3 : 0);
				int num9 = (flag ? (W - num3) : num3);
				double d2 = (double)num8 + (double)(j - num6) * (double)num9 / (double)num7;
				double a2 = (double)num8 + (double)(j + 1 - num6) * (double)num9 / (double)num7;
				int num10 = Math.Clamp((int)Math.Floor(d2), num8, num8 + num9 - 1);
				int num11 = Math.Clamp((int)Math.Ceiling(a2), num10 + 1, num8 + num9);
				double num12 = 0.0;
				double num13 = 0.0;
				double num14 = 0.0;
				double num15 = 0.0;
				double num16 = 0.0;
				double num17 = 0.0;
				double num18 = 0.0;
				int num19 = 0;
				for (int k = num4; k < num5; k++)
				{
					for (int l = num10; l < num11; l++)
					{
						int num20 = (k * W + l) * 4;
						double num21 = (int)hd[num20 + 3];
						num14 += (double)(int)hd[num20];
						num13 += (double)(int)hd[num20 + 1];
						num12 += (double)(int)hd[num20 + 2];
						num17 += (double)(int)hd[num20] * num21;
						num16 += (double)(int)hd[num20 + 1] * num21;
						num15 += (double)(int)hd[num20 + 2] * num21;
						num18 += num21;
						num19++;
					}
				}
				int num22 = (i * w + j) * 4;
				if (num18 > 0.0)
				{
					lod[num22] = (byte)Math.Round(num17 / num18);
					lod[num22 + 1] = (byte)Math.Round(num16 / num18);
					lod[num22 + 2] = (byte)Math.Round(num15 / num18);
				}
				else
				{
					lod[num22] = (byte)Math.Round(num14 / (double)num19);
					lod[num22 + 1] = (byte)Math.Round(num13 / (double)num19);
					lod[num22 + 2] = (byte)Math.Round(num12 / (double)num19);
				}
				lod[num22 + 3] = byte.MaxValue;
			}
		}
	}

	internal static CopyCollision? CopyCollisionOf(ArenaBase b, ArenaEntity e, float sxy, float sz)
	{
		ArenaMlo arenaMlo = b.Mlos.FirstOrDefault((ArenaMlo m) => m.Placed && m.Name.Equals(e.Mlo, StringComparison.OrdinalIgnoreCase));
		if (arenaMlo == null)
		{
			return null;
		}
		if (!b.Archetypes.ContainsKey(e.ArchetypeHash))
		{
			return null;
		}
		List<ColPoly> list = EmbeddedCollision(b, e.ArchetypeHash);
		if (list != null)
		{
			if ((e.Flags & 4) != 0)
			{
				return null;
			}
			if ((!(MathF.Abs(sxy - e.Scale.X) <= 0.02f * MathF.Max(1f, MathF.Abs(e.Scale.X))) || !(MathF.Abs(sz - e.Scale.Z) <= 0.02f * MathF.Max(1f, MathF.Abs(e.Scale.Z)))) && list.Count != 0)
			{
				return new CopyCollision(list, Embedded: true);
			}
			return null;
		}
		List<ColPoly> list2 = OwnStaticCollision(b, arenaMlo, e);
		if (list2.Count == 0)
		{
			return null;
		}
		if (!Matrix4x4.Invert(EntityPose(arenaMlo, e), out var toModel))
		{
			return null;
		}
		return new CopyCollision(list2.Select((ColPoly p) => p.Moved(toModel)).ToList(), Embedded: false);
	}

	private static Matrix4x4 EntityPose(ArenaMlo mlo, ArenaEntity e)
	{
		global::System.Numerics.Vector3 position = global::System.Numerics.Vector3.Transform(e.Position - mlo.Position, global::System.Numerics.Quaternion.Conjugate(mlo.Orientation));
		global::System.Numerics.Quaternion quaternion = global::System.Numerics.Quaternion.Normalize(global::System.Numerics.Quaternion.Conjugate(mlo.Orientation) * e.Orientation);
		return Matrix4x4.CreateScale(new global::System.Numerics.Vector3((e.Scale.X == 0f) ? 1f : e.Scale.X, (e.Scale.Y == 0f) ? 1f : e.Scale.Y, (e.Scale.Z == 0f) ? 1f : e.Scale.Z)) * Matrix4x4.CreateFromQuaternion(quaternion) * Matrix4x4.CreateTranslation(position);
	}

	internal static List<ColPoly> BoundPolys(Bounds? root)
	{
		List<ColPoly> res = new List<ColPoly>();
		Walk(root);
		return res;
		static global::System.Numerics.Vector3 N(SharpDX.Vector3 v)
		{
			return new global::System.Numerics.Vector3(v.X, v.Y, v.Z);
		}
		void Walk(Bounds? x)
		{
			if (x != null)
			{
				if (!(x is BoundComposite { Children: var children }))
				{
					if (x is BoundGeometry boundGeometry)
					{
						BoundPolygon[] array = boundGeometry.Polygons ?? Array.Empty<BoundPolygon>();
						foreach (BoundPolygon boundPolygon in array)
						{
							if (!(boundPolygon is BoundPolygonTriangle boundPolygonTriangle))
							{
								if (!(boundPolygon is BoundPolygonBox boundPolygonBox))
								{
									if (!(boundPolygon is BoundPolygonSphere boundPolygonSphere))
									{
										if (!(boundPolygon is BoundPolygonCapsule boundPolygonCapsule))
										{
											if (boundPolygon is BoundPolygonCylinder boundPolygonCylinder)
											{
												res.Add(new ColPoly
												{
													Kind = "Cylinder",
													V = new global::System.Numerics.Vector3[2]
													{
														N(boundPolygonCylinder.Vertex1),
														N(boundPolygonCylinder.Vertex2)
													},
													R = boundPolygonCylinder.cylinderRadius,
													Mat = boundPolygonCylinder.Material
												});
											}
										}
										else
										{
											res.Add(new ColPoly
											{
												Kind = "Capsule",
												V = new global::System.Numerics.Vector3[2]
												{
													N(boundPolygonCapsule.Vertex1),
													N(boundPolygonCapsule.Vertex2)
												},
												R = boundPolygonCapsule.capsuleRadius,
												Mat = boundPolygonCapsule.Material
											});
										}
									}
									else
									{
										res.Add(new ColPoly
										{
											Kind = "Sphere",
											V = new global::System.Numerics.Vector3[1] { N(boundGeometry.GetVertexPos(boundPolygonSphere.sphereIndex)) },
											R = boundPolygonSphere.sphereRadius,
											Mat = boundPolygonSphere.Material
										});
									}
								}
								else
								{
									res.Add(new ColPoly
									{
										Kind = "Box",
										V = new global::System.Numerics.Vector3[4]
										{
											N(boundPolygonBox.Vertex1),
											N(boundPolygonBox.Vertex2),
											N(boundPolygonBox.Vertex3),
											N(boundPolygonBox.Vertex4)
										},
										Mat = boundPolygonBox.Material
									});
								}
							}
							else
							{
								res.Add(new ColPoly
								{
									Kind = "Triangle",
									V = new global::System.Numerics.Vector3[3]
									{
										N(boundPolygonTriangle.Vertex1),
										N(boundPolygonTriangle.Vertex2),
										N(boundPolygonTriangle.Vertex3)
									},
									Mat = boundPolygonTriangle.Material,
									F = (byte)((boundPolygonTriangle.vertFlag1 ? 1u : 0u) | (uint)(boundPolygonTriangle.vertFlag2 ? 2 : 0) | (uint)(boundPolygonTriangle.vertFlag3 ? 4 : 0))
								});
							}
						}
					}
					else
					{
						SharpDX.Vector3 boxMin = x.BoxMin;
						SharpDX.Vector3 boxMax = x.BoxMax;
						global::System.Numerics.Vector3[] array2 = new global::System.Numerics.Vector3[8];
						for (int j = 0; j < 8; j++)
						{
							SharpDX.Vector3 coordinate = new SharpDX.Vector3(((j & 1) == 0) ? boxMin.X : boxMax.X, ((j & 2) == 0) ? boxMin.Y : boxMax.Y, ((j & 4) == 0) ? boxMin.Z : boxMax.Z);
							array2[j] = N(SharpDX.Vector3.TransformCoordinate(coordinate, x.Transform));
						}
						BoundMaterial_s mat = new BoundMaterial_s
						{
							Data1 = (uint)(x.MaterialIndex | (x.ProceduralId << 8))
						};
						(int, int, int)[] boxTris = BoxTris;
						for (int i = 0; i < boxTris.Length; i++)
						{
							var (num, num2, num3) = boxTris[i];
							res.Add(new ColPoly
							{
								Kind = "Triangle",
								V = new global::System.Numerics.Vector3[3]
								{
									array2[num],
									array2[num2],
									array2[num3]
								},
								Mat = mat
							});
						}
					}
				}
				else
				{
					Bounds[] array3 = children?.data_items ?? Array.Empty<Bounds>();
					for (int i = 0; i < array3.Length; i++)
					{
						Walk(array3[i]);
					}
				}
			}
		}
	}

	internal static List<ColPoly>? MloCollision(ArenaBase b, ArenaMlo m)
	{
		Dictionary<string, List<ColPoly>> value = MloColCache.GetValue(b, (ArenaBase _) => new Dictionary<string, List<ColPoly>>(StringComparer.OrdinalIgnoreCase));
		lock (value)
		{
			if (value.TryGetValue(m.Name, out var value2))
			{
				return value2;
			}
			List<ColPoly> list = null;
			try
			{
				byte[] array = b.Read(m.Name + ".ybn");
				if (array != null)
				{
					YbnFile ybnFile = new YbnFile();
					ybnFile.Load(array);
					list = BoundPolys(ybnFile.Bounds);
				}
			}
			catch
			{
				list = null;
			}
			return value[m.Name] = list;
		}
	}

	internal static List<ColPoly>? EmbeddedCollision(ArenaBase b, uint arch)
	{
		Dictionary<uint, List<ColPoly>> value = EmbColCache.GetValue(b, (ArenaBase _) => new Dictionary<uint, List<ColPoly>>());
		lock (value)
		{
			if (value.TryGetValue(arch, out var value2))
			{
				return value2;
			}
			List<ColPoly> list = null;
			string text = b.NameOf(arch);
			try
			{
				byte[] array = b.Read(text + ".ydr");
				if (array != null)
				{
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(array);
					Bounds bounds = ydrFile.Drawable?.Bound;
					if (bounds != null)
					{
						list = BoundPolys(bounds);
					}
				}
				else
				{
					byte[] array2 = b.Read(text + ".yft");
					if (array2 != null)
					{
						YftFile yftFile = new YftFile();
						yftFile.Load(array2);
						Bounds bounds2 = yftFile.Fragment?.PhysicsLODGroup?.PhysicsLOD1?.Bound ?? yftFile.Fragment?.Drawable?.Bound;
						if (bounds2 != null)
						{
							list = BoundPolys(bounds2);
						}
					}
				}
			}
			catch
			{
				list = null;
			}
			return value[arch] = list;
		}
	}

	private static global::System.Numerics.Vector3[]? RenderTris(ArenaBase b, uint arch)
	{
		Dictionary<uint, global::System.Numerics.Vector3[]> value = RenderTrisCache.GetValue(b, (ArenaBase _) => new Dictionary<uint, global::System.Numerics.Vector3[]>());
		lock (value)
		{
			if (value.TryGetValue(arch, out var value2))
			{
				return value2;
			}
			global::System.Numerics.Vector3[] array = null;
			string text = b.NameOf(arch);
			try
			{
				DrawableBase drawableBase = null;
				byte[] array2 = b.Read(text + ".ydr");
				if (array2 != null)
				{
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(array2);
					drawableBase = ydrFile.Drawable;
				}
				else
				{
					byte[] array3 = b.Read(text + ".yft");
					if (array3 != null)
					{
						YftFile yftFile = new YftFile();
						yftFile.Load(array3);
						drawableBase = yftFile.Fragment?.Drawable;
					}
				}
				if (drawableBase != null)
				{
					List<global::System.Numerics.Vector3> list = new List<global::System.Numerics.Vector3>();
					foreach (LevelMesh item in SceneMeshes(drawableBase))
					{
						for (int num = 0; num + 2 < item.Idx.Length; num += 3)
						{
							if (item.Live(num))
							{
								list.Add(item.Pos[item.Idx[num]]);
								list.Add(item.Pos[item.Idx[num + 1]]);
								list.Add(item.Pos[item.Idx[num + 2]]);
							}
						}
					}
					array = list.ToArray();
				}
			}
			catch
			{
				array = null;
			}
			return value[arch] = array;
		}
	}

	internal static List<ColPoly> OwnStaticCollision(ArenaBase b, ArenaMlo mlo, ArenaEntity e)
	{
		List<ColPoly> list = new List<ColPoly>();
		List<ColPoly> list2 = MloCollision(b, mlo);
		global::System.Numerics.Vector3[] array = RenderTris(b, e.ArchetypeHash);
		if (list2 == null || list2.Count == 0 || array == null || array.Length == 0)
		{
			return list;
		}
		Matrix4x4 matrix = EntityPose(mlo, e);
		TriGrid triGrid = new TriGrid(0.25f);
		global::System.Numerics.Vector3 lo = new global::System.Numerics.Vector3(float.MaxValue);
		global::System.Numerics.Vector3 hi = new global::System.Numerics.Vector3(float.MinValue);
		for (int i = 0; i + 2 < array.Length; i += 3)
		{
			global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Transform(array[i], matrix);
			global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Transform(array[i + 1], matrix);
			global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Transform(array[i + 2], matrix);
			triGrid.Add(vector, vector2, vector3, 0);
			lo = global::System.Numerics.Vector3.Min(lo, global::System.Numerics.Vector3.Min(vector, global::System.Numerics.Vector3.Min(vector2, vector3)));
			hi = global::System.Numerics.Vector3.Max(hi, global::System.Numerics.Vector3.Max(vector, global::System.Numerics.Vector3.Max(vector2, vector3)));
		}
		lo -= new global::System.Numerics.Vector3(0.3f);
		hi += new global::System.Numerics.Vector3(0.3f);
		List<ColPoly> list3 = list2.Where((ColPoly p) => p.V.All((global::System.Numerics.Vector3 v) => In(v, p.R))).ToList();
		if (list3.Count == 0)
		{
			return list;
		}
		TriGrid triGrid2 = new TriGrid(0.25f);
		global::System.Numerics.Vector3 vector4 = lo - new global::System.Numerics.Vector3(0.5f);
		global::System.Numerics.Vector3 vector5 = hi + new global::System.Numerics.Vector3(0.5f);
		foreach (ArenaEntity entity in mlo.Entities)
		{
			if (entity == e || entity.EntitySet != null || !b.Archetypes.TryGetValue(entity.ArchetypeHash, out Archetype value))
			{
				continue;
			}
			Matrix4x4 matrix2 = EntityPose(mlo, entity);
			CBaseArchetypeDef baseArchetypeDef = value._BaseArchetypeDef;
			global::System.Numerics.Vector3 value2 = new global::System.Numerics.Vector3(float.MaxValue);
			global::System.Numerics.Vector3 value3 = new global::System.Numerics.Vector3(float.MinValue);
			for (int num = 0; num < 8; num++)
			{
				global::System.Numerics.Vector3 value4 = global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(((num & 1) == 0) ? baseArchetypeDef.bbMin.X : baseArchetypeDef.bbMax.X, ((num & 2) == 0) ? baseArchetypeDef.bbMin.Y : baseArchetypeDef.bbMax.Y, ((num & 4) == 0) ? baseArchetypeDef.bbMin.Z : baseArchetypeDef.bbMax.Z), matrix2);
				value2 = global::System.Numerics.Vector3.Min(value2, value4);
				value3 = global::System.Numerics.Vector3.Max(value3, value4);
			}
			if ((!(baseArchetypeDef.bbMin.X >= baseArchetypeDef.bbMax.X) || !(baseArchetypeDef.bbMin.Y >= baseArchetypeDef.bbMax.Y) || !(baseArchetypeDef.bbMin.Z >= baseArchetypeDef.bbMax.Z)) && (value3.X < vector4.X || value3.Y < vector4.Y || value3.Z < vector4.Z || value2.X > vector5.X || value2.Y > vector5.Y || value2.Z > vector5.Z))
			{
				continue;
			}
			global::System.Numerics.Vector3[] array2 = RenderTris(b, entity.ArchetypeHash);
			if (array2 == null || array2.Length == 0)
			{
				continue;
			}
			for (int num2 = 0; num2 + 2 < array2.Length; num2 += 3)
			{
				global::System.Numerics.Vector3 vector6 = global::System.Numerics.Vector3.Transform(array2[num2], matrix2);
				global::System.Numerics.Vector3 vector7 = global::System.Numerics.Vector3.Transform(array2[num2 + 1], matrix2);
				global::System.Numerics.Vector3 vector8 = global::System.Numerics.Vector3.Transform(array2[num2 + 2], matrix2);
				global::System.Numerics.Vector3 vector9 = global::System.Numerics.Vector3.Min(vector6, global::System.Numerics.Vector3.Min(vector7, vector8));
				global::System.Numerics.Vector3 vector10 = global::System.Numerics.Vector3.Max(vector6, global::System.Numerics.Vector3.Max(vector7, vector8));
				if (!(vector10.X < vector4.X) && !(vector10.Y < vector4.Y) && !(vector10.Z < vector4.Z) && !(vector9.X > vector5.X) && !(vector9.Y > vector5.Y) && !(vector9.Z > vector5.Z))
				{
					triGrid2.Add(vector6, vector7, vector8, 1);
				}
			}
		}
		foreach (ColPoly item in list3)
		{
			List<global::System.Numerics.Vector3> list4 = item.V.Append(item.V.Aggregate(global::System.Numerics.Vector3.Zero, (global::System.Numerics.Vector3 s, global::System.Numerics.Vector3 v) => s + v) / item.V.Length).ToList();
			int num3 = 0;
			float num4 = 0f;
			foreach (global::System.Numerics.Vector3 item2 in list4)
			{
				triGrid.Nearest(item2, 0.5f, out var bary, out var dist);
				triGrid2.Nearest(item2, 0.5f, out bary, out var dist2);
				if (dist == float.MaxValue)
				{
					num4 += 0.5f;
					continue;
				}
				num4 += dist;
				if (dist + 0.003f < dist2)
				{
					num3++;
				}
			}
			if (num3 * 2 > list4.Count && num4 / (float)list4.Count <= 0.4f)
			{
				list.Add(item);
			}
		}
		return list;
		bool In(global::System.Numerics.Vector3 p, float r)
		{
			if (p.X - r >= lo.X && p.Y - r >= lo.Y && p.Z - r >= lo.Z && p.X + r <= hi.X && p.Y + r <= hi.Y)
			{
				return p.Z + r <= hi.Z;
			}
			return false;
		}
	}

	internal static void WriteMloCollision(ArenaBase b, Dictionary<string, List<ColPoly>> byMlo, string outDir, Report rep)
	{
		foreach (var (text2, list2) in byMlo)
		{
			if (list2.Count == 0)
			{
				continue;
			}
			string text3 = text2 + ".ybn";
			try
			{
				string path = Path.Combine(outDir, text3);
				byte[] array = (File.Exists(path) ? File.ReadAllBytes(path) : b.Read(text3));
				if (array == null)
				{
					rep.Warnings.Add("коллизия копий: у интерьера " + text2 + " нет своей коллизии - копии без неё");
					continue;
				}
				YbnFile ybnFile = new YbnFile();
				ybnFile.Load(array);
				XmlDocument xmlDocument = new XmlDocument();
				xmlDocument.LoadXml(YbnXml.GetXml(ybnFile));
				if (!(xmlDocument.DocumentElement?.SelectSingleNode("Bounds") is XmlElement xmlElement) || xmlElement.GetAttribute("type") != "Composite" || !(xmlElement.SelectSingleNode("Children") is XmlElement xmlElement2))
				{
					rep.Warnings.Add("коллизия копий: коллизия интерьера " + text2 + " не составная - копии без неё");
					continue;
				}
				XmlElement obj = xmlElement2.SelectSingleNode("Item") as XmlElement;
				string flags = obj?.SelectSingleNode("CompositeFlags1")?.InnerText ?? "MAP_WEAPON, MAP_DYNAMIC, MAP_ANIMAL, MAP_COVER, MAP_VEHICLE";
				string flags2 = obj?.SelectSingleNode("CompositeFlags2")?.InnerText ?? "VEHICLE_NOT_BVH, VEHICLE_BVH, PED, RAGDOLL, ANIMAL, ANIMAL_RAGDOLL, OBJECT, PLANT, PROJECTILE, EXPLOSION, FORKLIFT_FORKS, TEST_WEAPON, TEST_CAMERA, TEST_AI, TEST_SCRIPT, TEST_VEHICLE_WHEEL, GLASS";
				string text4 = (obj?.SelectSingleNode("Margin") as XmlElement)?.GetAttribute("value");
				string margin = ((text4 != null && text4.Length > 0) ? text4 : "0.04");
				global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(float.MaxValue);
				global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(float.MinValue);
				foreach (List<ColPoly> item4 in ColChunks(list2))
				{
					(string xml, global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi) tuple = BvhChildXml(item4, flags, flags2, margin);
					string item = tuple.xml;
					global::System.Numerics.Vector3 item2 = tuple.lo;
					global::System.Numerics.Vector3 item3 = tuple.hi;
					XmlDocumentFragment xmlDocumentFragment = xmlDocument.CreateDocumentFragment();
					xmlDocumentFragment.InnerXml = item;
					xmlElement2.AppendChild(xmlDocumentFragment);
					vector = global::System.Numerics.Vector3.Min(vector, item2);
					vector2 = global::System.Numerics.Vector3.Max(vector2, item3);
				}
				GrowBoundRoot(xmlElement, vector, vector2);
				byte[] array2 = XmlYbn.GetYbn(xmlDocument).Save();
				if (array2 == null || array2.Length == 0)
				{
					rep.Warnings.Add("коллизия копий: " + text3 + " не собрался");
					continue;
				}
				File.WriteAllBytes(path, array2);
				if (!rep.Files.Contains(text3, StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(text3);
				}
			}
			catch (Exception ex)
			{
				rep.Warnings.Add("коллизия копий в " + text3 + ": " + ex.Message);
			}
		}
	}

	private static IEnumerable<List<ColPoly>> ColChunks(List<ColPoly> polys)
	{
		List<ColPoly> list = new List<ColPoly>();
		int num = 0;
		HashSet<(uint, uint)> mats = new HashSet<(uint, uint)>();
		foreach (ColPoly p in polys)
		{
			if (list.Count > 0 && (num + p.V.Length > 32000 || (!mats.Contains((p.Mat.Data1, p.Mat.Data2)) && mats.Count >= 250)))
			{
				yield return list;
				list = new List<ColPoly>();
				num = 0;
				mats.Clear();
			}
			list.Add(p);
			num += p.V.Length;
			mats.Add((p.Mat.Data1, p.Mat.Data2));
		}
		if (list.Count > 0)
		{
			yield return list;
		}
	}

	private static (string xml, global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi) BvhChildXml(List<ColPoly> polys, string flags1, string flags2, string margin)
	{
		List<global::System.Numerics.Vector3> verts = new List<global::System.Numerics.Vector3>();
		Dictionary<global::System.Numerics.Vector3, int> vmap = new Dictionary<global::System.Numerics.Vector3, int>();
		List<BoundMaterial_s> mats = new List<BoundMaterial_s>();
		Dictionary<(uint, uint), int> mmap = new Dictionary<(uint, uint), int>();
		global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(float.MaxValue);
		global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(float.MinValue);
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler;
		foreach (ColPoly poly in polys)
		{
			int[] array = poly.V.Select(V).ToArray();
			global::System.Numerics.Vector3[] v = poly.V;
			foreach (global::System.Numerics.Vector3 vector3 in v)
			{
				vector = global::System.Numerics.Vector3.Min(vector, vector3 - new global::System.Numerics.Vector3(poly.R));
				vector2 = global::System.Numerics.Vector3.Max(vector2, vector3 + new global::System.Numerics.Vector3(poly.R));
			}
			int value = M(poly.Mat);
			stringBuilder.Append("     <").Append(poly.Kind).Append(" m=\"")
				.Append(value)
				.Append('"');
			switch (poly.Kind)
			{
			case "Triangle":
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder6 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(36, 6, stringBuilder2);
				handler.AppendLiteral(" v1=\"");
				handler.AppendFormatted(array[0]);
				handler.AppendLiteral("\" v2=\"");
				handler.AppendFormatted(array[1]);
				handler.AppendLiteral("\" v3=\"");
				handler.AppendFormatted(array[2]);
				handler.AppendLiteral("\" f1=\"");
				handler.AppendFormatted(poly.F & 1);
				handler.AppendLiteral("\" f2=\"");
				handler.AppendFormatted((poly.F >> 1) & 1);
				handler.AppendLiteral("\" f3=\"");
				handler.AppendFormatted((poly.F >> 2) & 1);
				handler.AppendLiteral("\"");
				stringBuilder6.Append(ref handler);
				break;
			}
			case "Box":
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder5 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(24, 4, stringBuilder2);
				handler.AppendLiteral(" v1=\"");
				handler.AppendFormatted(array[0]);
				handler.AppendLiteral("\" v2=\"");
				handler.AppendFormatted(array[1]);
				handler.AppendLiteral("\" v3=\"");
				handler.AppendFormatted(array[2]);
				handler.AppendLiteral("\" v4=\"");
				handler.AppendFormatted(array[3]);
				handler.AppendLiteral("\"");
				stringBuilder5.Append(ref handler);
				break;
			}
			case "Sphere":
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder4 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(15, 2, stringBuilder2);
				handler.AppendLiteral(" v=\"");
				handler.AppendFormatted(array[0]);
				handler.AppendLiteral("\" radius=\"");
				handler.AppendFormatted(F(poly.R));
				handler.AppendLiteral("\"");
				stringBuilder4.Append(ref handler);
				break;
			}
			default:
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder3 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(22, 3, stringBuilder2);
				handler.AppendLiteral(" v1=\"");
				handler.AppendFormatted(array[0]);
				handler.AppendLiteral("\" v2=\"");
				handler.AppendFormatted(array[1]);
				handler.AppendLiteral("\" radius=\"");
				handler.AppendFormatted(F(poly.R));
				handler.AppendLiteral("\"");
				stringBuilder3.Append(ref handler);
				break;
			}
			}
			stringBuilder.Append(" />\n");
		}
		global::System.Numerics.Vector3 v2 = (vector + vector2) / 2f;
		float x = (vector2 - vector).Length() / 2f;
		StringBuilder stringBuilder7 = new StringBuilder();
		stringBuilder7.Append("<Item type=\"GeometryBVH\">\n");
		stringBuilder7.Append(Vec("BoxMin", vector)).Append(Vec("BoxMax", vector2)).Append(Vec("BoxCenter", v2))
			.Append(Vec("SphereCenter", v2));
		stringBuilder2 = stringBuilder7;
		StringBuilder stringBuilder8 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(82, 2, stringBuilder2);
		handler.AppendLiteral("     <SphereRadius value=\"");
		handler.AppendFormatted(F(x));
		handler.AppendLiteral("\" />\n     <Margin value=\"");
		handler.AppendFormatted(margin);
		handler.AppendLiteral("\" />\n     <Volume value=\"1\" />\n");
		stringBuilder8.Append(ref handler);
		stringBuilder7.Append("     <Inertia x=\"1\" y=\"1\" z=\"1\" />\n     <MaterialIndex value=\"0\" />\n     <MaterialColourIndex value=\"0\" />\n");
		stringBuilder7.Append("     <ProceduralID value=\"0\" />\n     <RoomID value=\"0\" />\n     <PedDensity value=\"0\" />\n     <UnkFlags value=\"0\" />\n");
		stringBuilder7.Append("     <PolyFlags value=\"0\" />\n     <UnkType value=\"1\" />\n");
		stringBuilder7.Append("     <CompositeTransform>\n      1 0 0 0\n      0 1 0 0\n      0 0 1 0\n      0 0 0 1\n     </CompositeTransform>\n");
		stringBuilder7.Append("     <CompositeFlags1>").Append(flags1).Append("</CompositeFlags1>\n");
		stringBuilder7.Append("     <CompositeFlags2>").Append(flags2).Append("</CompositeFlags2>\n");
		stringBuilder7.Append(Vec("GeometryCenter", v2)).Append("     <UnkFloat1 value=\"0\" />\n     <UnkFloat2 value=\"0\" />\n");
		stringBuilder7.Append("     <Materials>\n");
		foreach (BoundMaterial_s item in mats)
		{
			stringBuilder7.Append("      <Item>\n");
			item.WriteXml(stringBuilder7, 7);
			stringBuilder7.Append("      </Item>\n");
		}
		stringBuilder7.Append("     </Materials>\n     <Vertices>\n");
		foreach (global::System.Numerics.Vector3 item2 in verts)
		{
			stringBuilder7.Append("      ").Append(F(item2.X - v2.X)).Append(", ")
				.Append(F(item2.Y - v2.Y))
				.Append(", ")
				.Append(F(item2.Z - v2.Z))
				.Append('\n');
		}
		stringBuilder7.Append("     </Vertices>\n     <Polygons>\n").Append(stringBuilder).Append("     </Polygons>\n</Item>\n");
		return (xml: stringBuilder7.ToString(), lo: vector, hi: vector2);
		static string F(float num)
		{
			return num.ToString("0.######", CultureInfo.InvariantCulture);
		}
		int M(BoundMaterial_s m)
		{
			if (!mmap.TryGetValue((m.Data1, m.Data2), out var value2))
			{
				value2 = mats.Count;
				mmap[(m.Data1, m.Data2)] = value2;
				mats.Add(m);
			}
			return value2;
		}
		int V(global::System.Numerics.Vector3 p)
		{
			if (!vmap.TryGetValue(p, out var value2))
			{
				value2 = verts.Count;
				vmap[p] = value2;
				verts.Add(p);
			}
			return value2;
		}
		static string Vec(string tag, global::System.Numerics.Vector3 vector4)
		{
			return $"     <{tag} x=\"{F(vector4.X)}\" y=\"{F(vector4.Y)}\" z=\"{F(vector4.Z)}\" />\n";
		}
	}

	private static void GrowBoundRoot(XmlElement root, global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi)
	{
		XmlElement xmlElement = root.SelectSingleNode("BoxMin") as XmlElement;
		XmlElement xmlElement2 = root.SelectSingleNode("BoxMax") as XmlElement;
		if (xmlElement == null || xmlElement2 == null)
		{
			return;
		}
		global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Min(new global::System.Numerics.Vector3(G(xmlElement, "x"), G(xmlElement, "y"), G(xmlElement, "z")), lo);
		global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Max(new global::System.Numerics.Vector3(G(xmlElement2, "x"), G(xmlElement2, "y"), G(xmlElement2, "z")), hi);
		xmlElement.SetAttribute("x", F(vector.X));
		xmlElement.SetAttribute("y", F(vector.Y));
		xmlElement.SetAttribute("z", F(vector.Z));
		xmlElement2.SetAttribute("x", F(vector2.X));
		xmlElement2.SetAttribute("y", F(vector2.Y));
		xmlElement2.SetAttribute("z", F(vector2.Z));
		if (root.SelectSingleNode("SphereCenter") is XmlElement e && root.SelectSingleNode("SphereRadius") is XmlElement xmlElement3)
		{
			global::System.Numerics.Vector3 value = new global::System.Numerics.Vector3(G(e, "x"), G(e, "y"), G(e, "z"));
			float x = G(xmlElement3, "value");
			for (int i = 0; i < 8; i++)
			{
				global::System.Numerics.Vector3 value2 = new global::System.Numerics.Vector3(((i & 1) == 0) ? lo.X : hi.X, ((i & 2) == 0) ? lo.Y : hi.Y, ((i & 4) == 0) ? lo.Z : hi.Z);
				x = MathF.Max(x, global::System.Numerics.Vector3.Distance(value, value2));
			}
			xmlElement3.SetAttribute("value", F(x));
		}
		static string F(float num)
		{
			return num.ToString("0.######", CultureInfo.InvariantCulture);
		}
		static float G(XmlElement? xmlElement4, string k)
		{
			if (xmlElement4 == null || !float.TryParse(xmlElement4.GetAttribute(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				return 0f;
			}
			return result;
		}
	}

	public static Dictionary<string, List<string>> TextureIndex(ArenaBase b)
	{
		Dictionary<string, List<string>> dictionary = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
		List<string> fileNames = b.Files.Keys.Where((string f) => f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".yft", StringComparison.OrdinalIgnoreCase)).ToList();
		List<KeyValuePair<string, byte[]>> files = b.Read(fileNames).ToList();
		List<string>?[] texNames = new List<string>[files.Count];
		Parallel.For(0, files.Count, new ParallelOptions
		{
			MaxDegreeOfParallelism = Workers
		}, (int i) =>
		{
			string key = files[i].Key;
			byte[] value2 = files[i].Value;
			string text = key;
			try
			{
				IEnumerable<Texture> source;
				if (text.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
				{
					YtdFile ytdFile = new YtdFile();
					ytdFile.Load(value2);
					source = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
				}
				else if (text.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
				{
					YftFile yftFile = new YftFile();
					yftFile.Load(value2);
					source = yftFile.Fragment?.Drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
				}
				else
				{
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(value2);
					source = ydrFile.Drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
				}
				texNames[i] = (from t in source
					where t?.Name != null
					select t.Name).ToList();
			}
			catch
			{
			}
		});
		for (int num = 0; num < files.Count; num++)
		{
			List<string> list = texNames[num];
			if (list == null)
			{
				continue;
			}
			foreach (string item in list)
			{
				if (!dictionary.TryGetValue(item, out var value))
				{
					value = (dictionary[item] = new List<string>());
				}
				if (!value.Contains(files[num].Key, StringComparer.OrdinalIgnoreCase))
				{
					value.Add(files[num].Key);
				}
			}
		}
		return dictionary;
	}

	public static Report BuildFiles(ArenaBase b, ArenaRecipe r, Func<string, byte[]?> image, string outDir, Dictionary<string, List<string>>? texIndex = null, bool? ownTxds = null, bool modelScope = false, bool modelKeys = false, IReadOnlyCollection<string>? rejected = null, IReadOnlySet<uint>? gameTcMods = null)
	{
		Report rep = new Report();
		HashSet<string> rejects = new HashSet<string>(rejected ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		Directory.CreateDirectory(outDir);
		if (texIndex == null)
		{
			texIndex = TextureIndex(b);
			BuildClock.Lap("основа: текстуры");
		}
		List<ArenaClone> clones = (from c in r.Clones ?? new List<ArenaClone>()
			where string.IsNullOrWhiteSpace(c.Key) || !r.Hidden.Contains(c.Src, StringComparer.OrdinalIgnoreCase)
			where CloneOk(b, c, rep)
			select c).ToList();
		Dictionary<string, string> cloneSrc = clones.ToDictionary((ArenaClone c) => c.Name + ".ydr", (ArenaClone c) => c.Src + ".ydr", StringComparer.OrdinalIgnoreCase);
		Dictionary<string, byte[]> cloneOwn = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (ArenaClone item4 in clones.Where((ArenaClone c) => c.AllTex().Count > 0))
		{
			try
			{
				byte[] array = CloneWithOwnTexture(b, item4, texIndex);
				if (array != null)
				{
					cloneOwn[item4.Name + ".ydr"] = array;
				}
			}
			catch (Exception ex)
			{
				rep.Warnings.Add($"копия {item4.Name}: текстура {string.Join(", ", item4.AllTex())} не вшилась - {ex.Message}");
			}
		}
		BuildClock.Lap("копии со своей текстурой");
		ScopeTextures scope;
		if (modelScope)
		{
			scope = EmbedScopeTextures(b, r, texIndex, rep);
		}
		else
		{
			scope = ((ownTxds ?? Options.OwnTxds) ? MergeScopes(OutsideScope(b, r, texIndex, rep), VideoScope(b, r, texIndex, rep)) : null);
		}
		if (!b.IsArena && !modelScope)
		{
			scope = MergeScopes(scope, SceneTexScope(b, r, texIndex, rep));
		}
		HashSet<string> ownFiles = null;
		HashSet<string> modelOwners = (from o in r.Textures.Keys.Select((string k) => SplitKey(k).owner).OfType<string>()
			where !clones.Any((ArenaClone c) => c.Name.Equals(o, StringComparison.OrdinalIgnoreCase))
			select o).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if ((!b.IsArena | modelKeys) && !modelScope && modelOwners.Count > 0)
		{
			ownFiles = b.Files.Keys.Where((string f) => (f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".yft", StringComparison.OrdinalIgnoreCase)) && modelOwners.Contains(Path.GetFileNameWithoutExtension(f))).ToHashSet(StringComparer.OrdinalIgnoreCase);
			foreach (string item5 in b.Files.Keys.Where((string f) => f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)).ToList())
			{
				string text = ScopeModelOf(b, item5);
				if (text != null && modelOwners.Contains(text))
				{
					ownFiles.Add(item5);
				}
			}
			scope = MergeScopes(scope, EmbedScopeTextures(b, r, texIndex, rep, null, null, fromScene: true, ownersOnly: true, scope?.Models));
		}
		BuildClock.Lap("вшивка в модели");
		string key;
		if (scope != null)
		{
			Dictionary<string, byte[]> models = scope.Models;
			if (models != null && models.Count > 0)
			{
				texIndex = texIndex.ToDictionary((KeyValuePair<string, List<string>> kv) => kv.Key, (KeyValuePair<string, List<string>> kv) => kv.Value.ToList(), StringComparer.OrdinalIgnoreCase);
				foreach (KeyValuePair<string, List<string>> item6 in scope.Embedded)
				{
					item6.Deconstruct(out key, out var value);
					string text2 = key;
					foreach (string item7 in value)
					{
						if (!texIndex.TryGetValue(item7, out List<string> value2))
						{
							value2 = (texIndex[item7] = new List<string>());
						}
						if (!value2.Contains(text2, StringComparer.OrdinalIgnoreCase))
						{
							value2.Add(text2);
						}
					}
				}
			}
		}
		string key2;
		if (clones.Count > 0)
		{
			texIndex = texIndex.ToDictionary((KeyValuePair<string, List<string>> kv) => kv.Key, (KeyValuePair<string, List<string>> kv) => kv.Value.ToList(), StringComparer.OrdinalIgnoreCase);
			foreach (List<string> value9 in texIndex.Values)
			{
				foreach (KeyValuePair<string, string> item8 in cloneSrc)
				{
					item8.Deconstruct(out key, out key2);
					string item = key;
					string value3 = key2;
					if (value9.Contains(value3, StringComparer.OrdinalIgnoreCase))
					{
						value9.Add(item);
					}
				}
			}
			foreach (ArenaClone item9 in clones.Where((ArenaClone c) => cloneOwn.ContainsKey(c.Name + ".ydr")))
			{
				foreach (string item10 in item9.AllTex())
				{
					if (texIndex.TryGetValue(item10, out List<string> value4) && !value4.Contains(item9.Name + ".ydr", StringComparer.OrdinalIgnoreCase))
					{
						value4.Add(item9.Name + ".ydr");
					}
				}
			}
		}
		Dictionary<string, List<string>> texByFile = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
		foreach (string item11 in r.Textures.Keys.Select(BaseName).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			Want(item11, palette: false);
		}
		foreach (string item12 in from p in r.Palettes
			where p.Value.Count > 0
			select p.Key)
		{
			Want(item12, palette: true);
		}
		HashSet<string> hidden = new HashSet<string>(r.Hidden.Where((string h) => ModelFileOf(h) != null), StringComparer.OrdinalIgnoreCase);
		foreach (string item13 in r.Hidden.Where((string h) => ModelFileOf(h) == null))
		{
			rep.Warnings.Add("модели " + item13 + " нет в основе - спрятать нельзя");
		}
		Dictionary<string, List<VideoUse>> dictionary = null;
		Dictionary<string, ArenaTexEdit> dictionary2 = VideoEdits(r);
		if (dictionary2 != null && dictionary2.Count > 0)
		{
			dictionary = VideoUses(b, dictionary2, hidden, clones, rep);
			(r, image) = VideoStills(b, r, image, dictionary2, dictionary, clones, rep);
		}
		byte[] bytes = (hidden.Any((string h) => Has(h + ".ydr")) ? StubYdr() : null);
		Dictionary<string, MagickImage?> imgCache = new Dictionary<string, MagickImage>(StringComparer.OrdinalIgnoreCase);
		YtypDocs ytypDocs = new YtypDocs();
		BuildClock.Lap("что править");
		try
		{
			foreach (string item14 in hidden)
			{
				string text3 = ModelFileOf(item14);
				if (text3.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
				{
					try
					{
						byte[] array2 = Read(text3);
						if (array2 == null)
						{
							rep.Warnings.Add("не прочитан " + text3);
							continue;
						}
						File.WriteAllBytes(Path.Combine(outDir, text3), HiddenYft(array2));
					}
					catch (Exception ex2)
					{
						rep.Warnings.Add(text3 + ": спрятать не вышло - " + ex2.Message);
						continue;
					}
				}
				else
				{
					File.WriteAllBytes(Path.Combine(outDir, text3), bytes);
				}
				rep.Files.Add(text3);
				rep.Hidden++;
				texByFile.Remove(text3);
			}
			Dictionary<string, byte[]> fileBytes = texByFile.Keys.ToDictionary((string f) => f, (string f) => Read(f), StringComparer.OrdinalIgnoreCase);
			ConcurrentDictionary<string, Lazy<TexSnap?>> encCache = new ConcurrentDictionary<string, Lazy<TexSnap>>(StringComparer.Ordinal);
			ConcurrentDictionary<string, bool> written = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
			Parallel.ForEach(texByFile, new ParallelOptions
			{
				MaxDegreeOfParallelism = Workers
			}, (KeyValuePair<string, List<string>> kv) =>
			{
				string key3 = kv.Key;
				List<string> value6 = kv.Value;
				string text7 = key3;
				Report report = new Report();
				try
				{
					byte[] array6 = fileBytes[text7];
					if (array6 == null)
					{
						report.Warnings.Add("не прочитан " + text7);
					}
					else
					{
						byte[] array7 = null;
						if (text7.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
						{
							YtdFile ytdFile = new YtdFile();
							ytdFile.Load(array6);
							if (Apply(ytdFile.TextureDict?.Textures?.data_items, value6, r, image, imgCache, report, text7, OwnerOf(text7), null, encCache, PlainFallback(text7)))
							{
								array7 = ytdFile.Save();
							}
						}
						else if (text7.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
						{
							YftFile yftFile = new YftFile();
							yftFile.Load(array6);
							if (Apply(yftFile.Fragment?.Drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items, value6, r, image, imgCache, report, text7, OwnerOf(text7), null, encCache, PlainFallback(text7)))
							{
								array7 = yftFile.Save();
							}
						}
						else
						{
							YdrFile ydrFile = new YdrFile();
							ydrFile.Load(array6);
							if (Apply(ydrFile.Drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items, value6, r, image, imgCache, report, text7, OwnerOf(text7), LightTextures(ydrFile.Drawable), encCache, PlainFallback(text7)))
							{
								array7 = ydrFile.Save();
							}
						}
						if (array7 != null)
						{
							File.WriteAllBytes(Path.Combine(outDir, text7), array7);
							written[text7] = true;
						}
					}
				}
				catch (Exception ex3)
				{
					report.Warnings.Add(text7 + ": " + ex3.Message);
				}
				finally
				{
					lock (rep)
					{
						rep.Warnings.AddRange(report.Warnings);
						rep.TexturesChanged += report.TexturesChanged;
						rep.PaletteColumns += report.PaletteColumns;
					}
				}
			});
			foreach (string key6 in texByFile.Keys)
			{
				if (written.ContainsKey(key6))
				{
					rep.Files.Add(key6);
				}
			}
			BuildClock.Lap($"текстуры ({texByFile.Count} файлов)");
			Dictionary<uint, string> archSwap = new Dictionary<uint, string>();
			Dictionary<string, string> dictionary3 = ((ownTxds ?? Options.OwnTxds) ? MergeTxdChains(b, outDir, rep, archSwap) : new Dictionary<string, string>());
			BuildClock.Lap("свои словари");
			HashSet<string> replacedKeys = new HashSet<string>((r.Replace ?? new List<ArenaReplace>()).SelectMany((ArenaReplace x) => x.Keys), StringComparer.OrdinalIgnoreCase);
			List<string> list2 = (r.Removed ?? new List<string>()).Where((string k) => !replacedKeys.Contains(k)).ToList();
			if (list2.Count > 0)
			{
				rep.Removed = RemoveEntities(b, list2, ytypDocs, outDir, rep, modelScope || ownTxds == false);
			}
			if (b.VanillaDir != null && r.Textures.Count > 0)
			{
				rep.VanillaRecolored = RecolorVanilla(b, r, texIndex, image, imgCache, encCache, outDir, rep, ytypDocs);
			}
			BuildClock.Lap("убранное и предметы GTA");
			foreach (ArenaClone item15 in clones)
			{
				string text4 = item15.Name + ".ydr";
				if (!File.Exists(Path.Combine(outDir, text4)))
				{
					byte[] array3 = Read(text4);
					if (array3 != null)
					{
						File.WriteAllBytes(Path.Combine(outDir, text4), array3);
						rep.Files.Add(text4);
					}
				}
				AddClone(b, item15, ytypDocs, rep, list2);
			}
			BuildClock.Lap("копии моделей");
			if (dictionary != null && dictionary.Count > 0)
			{
				HashSet<object> playing = VideoEdits(r).Values.ToHashSet(ReferenceEqualityComparer.Instance);
				Dictionary<string, List<VideoUse>> dictionary4 = (from kv in dictionary
					select (Key: kv.Key, list: kv.Value.Where((VideoUse u) => playing.Contains(u.Video)).ToList()) into x
					where x.list.Count > 0
					select x).ToDictionary(((string Key, List<VideoUse> list) x) => x.Key, ((string Key, List<VideoUse> list) x) => x.list, StringComparer.OrdinalIgnoreCase);
				if (dictionary4.Count > 0)
				{
					BuildVideoClips(b, dictionary4, outDir, rep, clones, ytypDocs);
				}
			}
			BuildClock.Lap("видео");
			EditMeshes<bool>(from k in (r.UvPlanar ?? new List<string>()).Distinct(StringComparer.OrdinalIgnoreCase)
				select new KeyValuePair<string, bool>(k, value: true), null, "развёртка не построилась", (DrawableBase d, int mi, bool _) => PlanarUv(d, mi), (DrawableBase d, Dictionary<int, bool> ok) => PlanarUvLower(d, ok.Keys), (int keys, int _) =>
			{
				rep.UvFixed += keys;
			});
			EditMeshes<List<double[]>>(r.UvFix ?? new Dictionary<string, List<double[]>>(), "развёртку не поправить", "развёртка не нашлась", FixUv, FixUvLower, (int keys, int _) =>
			{
				rep.UvFixed += keys;
			});
			List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> goneParts = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
			EditMeshes<List<double[]>>(r.HiddenParts ?? new Dictionary<string, List<double[]>>(), "деталь не спрятать", "деталь не нашлась", (DrawableBase d, int mi, List<double[]> boxes) =>
			{
				List<LevelMesh> list4 = SceneMeshes(d);
				return (mi >= 0 && mi < list4.Count) ? HidePartsMesh(list4[mi], boxes, goneParts) : 0;
			}, (DrawableBase d, Dictionary<int, List<double[]>> _) =>
			{
				int result = HideLowerLike(d, goneParts);
				goneParts.Clear();
				return result;
			}, (int _, int tris) =>
			{
				rep.PartsHidden += tris;
			});
			BuildClock.Lap("развёртка и детали");
			foreach (KeyValuePair<string, ArenaTextEdit> item16 in r.Texts ?? new Dictionary<string, ArenaTextEdit>())
			{
				item16.Deconstruct(out key2, out var value5);
				string text5 = key2;
				ArenaTextEdit arenaTextEdit = value5;
				if (hidden.Contains(text5))
				{
					continue;
				}
				string text6 = text5 + ".ydr";
				if (!Has(text6))
				{
					rep.Warnings.Add("модели " + text5 + " нет в основе - надпись не встанет");
					continue;
				}
				byte[] array4 = (string.IsNullOrEmpty(arenaTextEdit.Mesh) ? null : image(arenaTextEdit.Mesh));
				if (array4 == null)
				{
					rep.Warnings.Add("нет сетки надписи " + text5);
					continue;
				}
				string path = Path.Combine(outDir, text6);
				byte[] array5 = (File.Exists(path) ? File.ReadAllBytes(path) : Read(text6));
				if (array5 == null)
				{
					rep.Warnings.Add("не прочитан " + text6);
					continue;
				}
				File.WriteAllBytes(path, TextYdr(array5, ReadTextMesh(array4), (string name) => DictTexture(b, texIndex, outDir, name)));
				if (!rep.Files.Contains(text6, StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(text6);
				}
				rep.Texts++;
			}
			Dictionary<string, ArenaSignLetters> signLetters = r.SignLetters;
			if (signLetters != null && signLetters.Count > 0)
			{
				rep.SignLetters = BuildSignLetters(b, r.SignLetters, image, Read, hidden, outDir, rep);
			}
			BuildClock.Lap("надписи");
			rep.LowerLooks = SyncLowerLooks(b, hidden, outDir, rep, dictionary3);
			BuildClock.Lap("младшие уровни");
			rep.SpecDimmed = DimDarkPaint(b, r, hidden, clones, Read, outDir, rep);
			BuildClock.Lap("блик тёмной краски");
			if (r.Facade?.Sign != null)
			{
				rep.FacadeSign = BuildFacadeSign(b, r.Facade.Sign, image, Read, hidden, outDir, rep);
			}
			if (r.Facade?.Letters != null)
			{
				rep.LawnLetters = BuildLawnLetters(b, r.Facade.Letters, image, Read, hidden, outDir, rep);
			}
			BuildClock.Lap("фасад");
			int num;
			if (ownTxds ?? Options.OwnTxds)
			{
				num = (b.IsArena ? 1 : 0);
				if (num != 0)
				{
					rep.AlphaFixed = FixZeroVertexAlpha(b, hidden, clones, Read, outDir, rep);
				}
			}
			else
			{
				num = 0;
			}
			if (num != 0)
			{
				rep.RoomsRelit = RelightLikeHall(b, ytypDocs, gameTcMods, rep);
			}
			if (num != 0)
			{
				rep.LightLifted = LiftArenaLight(b, hidden, clones, Read, outDir, rep);
			}
			BuildClock.Lap("свет");
			if (r.LampsOff == true)
			{
				rep.LampsOff = SwitchOffLamps(b, hidden, clones, Read, outDir, rep);
			}
			BuildClock.Lap("лампы");
			DropRejected(b, rejects, outDir, rep);
			List<ArenaObjectEdit> objects = r.Objects;
			if (objects != null && objects.Count > 0)
			{
				rep.Objects = BuildObjects(b, r, image, hidden, outDir, rep, ytypDocs, rejects);
			}
			List<ArenaReplace> replace = r.Replace;
			if (replace != null && replace.Count > 0)
			{
				rep.Replaced = BuildReplacements(b, r, image, outDir, rep, ytypDocs);
			}
			List<ArenaAdd> list3 = (r.Add ?? new List<ArenaAdd>()).Take(40).Concat(r.StickerAdds()).ToList();
			if (list3.Count > 0 && Options.AddModels)
			{
				rep.Added = BuildAdded(b, list3, image, outDir, rep, ytypDocs);
			}
			List<ArenaMove> moves = r.Moves;
			if (moves != null && moves.Count > 0)
			{
				rep.Moved = BuildMoves(b, r, rep, ytypDocs, outDir);
			}
			List<ArenaCopy> copies = r.Copies;
			if (copies != null && copies.Count > 0 && Options.AddModels)
			{
				rep.Copies = BuildCopies(b, r, rep, ytypDocs);
			}
			BuildClock.Lap("студия, замены, свои модели");
			if (r.Textures.Count > 0 && (ownTxds ?? Options.OwnTxds))
			{
				rep.DayWindows = DayNightWindows(b, r, outDir, rep, ytypDocs);
			}
			if (dictionary3.Count > 0)
			{
				RetargetTxds(b, ytypDocs, dictionary3, rep, archSwap);
			}
			ytypDocs.Save(outDir, rep);
			if (ytypDocs.Collision.Count > 0)
			{
				WriteMloCollision(b, ytypDocs.Collision, outDir, rep);
			}
			BuildClock.Lap("ytyp");
			DropRejected(b, rejects, outDir, rep);
			ShrinkOversized(outDir, rep);
			BuildClock.Lap("потолок 100 МБ");
		}
		finally
		{
			foreach (MagickImage value10 in imgCache.Values)
			{
				value10?.Dispose();
			}
		}
		return rep;
		void EditMeshes<T>(IEnumerable<KeyValuePair<string, T>> keys, string? missing, string notFound, Func<DrawableBase, int, T, int> high, Func<DrawableBase, Dictionary<int, T>, int> lower, Action<int, int> done) where T : notnull
		{
			foreach (IGrouping<string, (KeyValuePair<string, T>, int)> item17 in keys.Select((KeyValuePair<string, T> kv) => (kv: kv, sep: kv.Key.LastIndexOf('#'))).Where(((KeyValuePair<string, T> kv, int sep) x) =>
			{
				if (x.sep > 0)
				{
					string key5 = x.kv.Key;
					int num6 = x.sep + 1;
					int result;
					return int.TryParse(key5.Substring(num6, key5.Length - num6), NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
				}
				return false;
			}).GroupBy(((KeyValuePair<string, T> kv, int sep) x) => x.kv.Key.Substring(0, x.sep), StringComparer.OrdinalIgnoreCase))
			{
				string key3 = item17.Key;
				if (!hidden.Contains(key3))
				{
					string text7 = ModelFileOf(key3);
					if (text7 == null)
					{
						if (missing != null)
						{
							rep.Warnings.Add("модели " + key3 + " нет в основе - " + missing);
						}
					}
					else
					{
						string path2 = Path.Combine(outDir, text7);
						byte[] array6 = (File.Exists(path2) ? File.ReadAllBytes(path2) : Read(text7));
						if (array6 == null)
						{
							rep.Warnings.Add("не прочитан " + text7);
						}
						else
						{
							try
							{
								ModelFile modelFile = ModelFile.Load(text7, array6);
								if (modelFile.Drawable == null)
								{
									rep.Warnings.Add(text7 + ": нет модели");
								}
								else
								{
									Dictionary<int, T> dictionary5 = new Dictionary<int, T>();
									int num2 = 0;
									foreach (var item18 in item17)
									{
										KeyValuePair<string, T> item2 = item18.Item1;
										int item3 = item18.Item2;
										string key4 = item2.Key;
										int num3 = item3 + 1;
										int num4 = int.Parse(key4.Substring(num3, key4.Length - num3), NumberStyles.Integer, CultureInfo.InvariantCulture);
										int num5 = high(modelFile.Drawable, num4, item2.Value);
										if (num5 == 0)
										{
											rep.Warnings.Add(item2.Key + ": " + notFound);
										}
										else
										{
											dictionary5[num4] = item2.Value;
											num2 += num5;
										}
									}
									if (dictionary5.Count != 0)
									{
										done(dictionary5.Count, num2 + lower(modelFile.Drawable, dictionary5));
										File.WriteAllBytes(path2, modelFile.Save());
										if (!rep.Files.Contains(text7, StringComparer.OrdinalIgnoreCase))
										{
											rep.Files.Add(text7);
										}
									}
								}
							}
							catch (Exception ex3)
							{
								rep.Warnings.Add(text7 + ": " + ex3.Message);
							}
						}
					}
				}
			}
		}
		bool Has(string f)
		{
			if (!cloneSrc.ContainsKey(f))
			{
				return b.Has(f);
			}
			return true;
		}
		string? ModelFileOf(string arch)
		{
			if (!Has(arch + ".ydr"))
			{
				if (!Has(arch + ".yft"))
				{
					return null;
				}
				return arch + ".yft";
			}
			return arch + ".ydr";
		}
		string? OwnerOf(string f)
		{
			if (!cloneSrc.ContainsKey(f))
			{
				if (!modelScope)
				{
					HashSet<string> hashSet = ownFiles;
					if (hashSet == null || !hashSet.Contains(f))
					{
						return null;
					}
				}
				return ScopeModelOf(b, f);
			}
			return Path.GetFileNameWithoutExtension(f);
		}
		bool PlainFallback(string f)
		{
			if (!modelScope)
			{
				HashSet<string> hashSet = ownFiles;
				if (hashSet == null || !hashSet.Contains(f))
				{
					return false;
				}
			}
			return !cloneSrc.ContainsKey(f);
		}
		byte[]? Read(string f)
		{
			if (!cloneOwn.TryGetValue(f, out byte[] value6))
			{
				string value8;
				if (scope == null || !scope.Models.TryGetValue(f, out byte[] value7))
				{
					return b.Read(cloneSrc.TryGetValue(f, out value8) ? value8 : f);
				}
				return value7;
			}
			return value6;
		}
		void Want(string key3, bool palette)
		{
			var (text7, text8) = SplitKey(key3);
			if (!texIndex.TryGetValue(text7, out List<string> value6))
			{
				if (b.VanillaDir == null)
				{
					rep.Warnings.Add("текстуры " + text7 + " нет в основе");
				}
				return;
			}
			foreach (string item19 in value6)
			{
				if (item19.Equals("core_shared.ytd", StringComparison.OrdinalIgnoreCase) || (scope != null && !palette && scope.Covered.Contains(text7) && item19.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) && !item19.Contains("+hidr", StringComparison.OrdinalIgnoreCase) && !item19.Contains("+hifr", StringComparison.OrdinalIgnoreCase)))
				{
					continue;
				}
				string a = OwnerOf(item19);
				bool flag = cloneSrc.ContainsKey(item19);
				bool num2;
				if (!palette)
				{
					num2 = ((text8 == null) ? flag : (!string.Equals(a, text8, StringComparison.OrdinalIgnoreCase)));
				}
				else
				{
					if (text8 == null)
					{
						goto IL_010b;
					}
					num2 = !string.Equals(a, text8, StringComparison.OrdinalIgnoreCase);
				}
				if (num2)
				{
					continue;
				}
				goto IL_010b;
				IL_010b:
				if (!texByFile.TryGetValue(item19, out List<string> value7))
				{
					value7 = (texByFile[item19] = new List<string>());
				}
				if (!value7.Contains(text7, StringComparer.OrdinalIgnoreCase))
				{
					value7.Add(text7);
				}
			}
		}
	}

	private static void ShrinkOversized(string outDir, Report rep)
	{
		foreach (string item in from f in Directory.EnumerateFiles(outDir)
			where OversizedResourceShrinker.IsShrinkable(f)
			select f)
		{
			byte[] bytes = File.ReadAllBytes(item);
			if (OversizedResourceShrinker.PayloadSizeFromHeader(bytes) > 100663296)
			{
				OversizedResourceShrinker.Outcome outcome = OversizedResourceShrinker.ShrinkIfNeeded(Path.GetFileName(item), bytes, 100663296L, batch: true);
				if (outcome.Changed)
				{
					File.WriteAllBytes(item, outcome.Bytes);
				}
				rep.Warnings.AddRange(outcome.Steps);
			}
		}
	}

	private static void DropRejected(ArenaBase b, HashSet<string> rejects, string outDir, Report rep)
	{
		if (rejects.Count == 0)
		{
			return;
		}
		foreach (string f in rejects)
		{
			if (!b.Has(f))
			{
				continue;
			}
			string path = Path.Combine(outDir, f);
			if (File.Exists(path))
			{
				File.Delete(path);
				rep.Files.RemoveAll((string x) => x.Equals(f, StringComparison.OrdinalIgnoreCase));
				if (!rep.RejectedKept.Contains(f, StringComparer.OrdinalIgnoreCase))
				{
					rep.RejectedKept.Add(f);
				}
				rep.Warnings.Add(f + ": Majestic не принял модель - стоит без правок");
			}
		}
	}

	public static byte[] BuildRpf(ArenaBase b, ArenaRecipe r, Func<string, byte[]?> image, out Report rep, Dictionary<string, List<string>>? texIndex = null, bool? ownTxds = null)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_" + Guid.NewGuid().ToString("N"));
		try
		{
			rep = BuildFiles(b, r, image, text, texIndex, ownTxds);
			if (rep.Files.Count == 0)
			{
				throw new InvalidOperationException(Loc.T("error.arena.recipeNoChanges"));
			}
			return BigMapAnalyzer.RepackFolderToOpenRpf(text);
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

	public static (byte[]? main, byte[]? txds, byte[]? facade) BuildPacks(ArenaBase b, ArenaRecipe r, Func<string, byte[]?> image, out Report rep)
	{
		byte[] farLods;
		return BuildPacks(b, r, image, out rep, out farLods);
	}

	public static (byte[]? main, byte[]? txds, byte[]? facade) BuildPacks(ArenaBase b, ArenaRecipe r, Func<string, byte[]?> image, out Report rep, out byte[]? farLods)
	{
		return BuildPacks(b, r, image, out rep, out farLods, null);
	}

	public static (byte[]? main, byte[]? txds, byte[]? facade) BuildPacks(ArenaBase b, ArenaRecipe r, Func<string, byte[]?> image, out Report rep, out byte[]? farLods, List<(string rel, byte[] bytes)>? mapPatches, IReadOnlyCollection<string>? rejected = null, IReadOnlySet<uint>? gameTcMods = null)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_" + Guid.NewGuid().ToString("N"));
		string text2 = text + "_txd";
		using BuildClock buildClock = BuildClock.Begin();
		try
		{
			rep = BuildFiles(b, r, image, text, null, null, modelScope: false, modelKeys: false, rejected, gameTcMods);
			if (rep.Files.Count == 0)
			{
				throw new InvalidOperationException(Loc.T("error.arena.recipeNoChanges"));
			}
			if (!b.IsArena)
			{
				try
				{
					HideNightWindows(b, r, image, text, rep);
				}
				catch (Exception ex)
				{
					rep.Warnings.Add("ночные окна: " + ex.Message);
				}
			}
			BuildFacadeLods(b, r, image, text, rep);
			BuildClock.Lap("дальние модели стадиона");
			if (BuildPlaceLods(b, r, image, text, rep) > 0)
			{
				BuildClock.Lap("дальние модели места");
			}
			CloseMloLodGap(b, text, rep);
			if (rejected != null && rejected.Count > 0)
			{
				DropRejected(b, new HashSet<string>(rejected, StringComparer.OrdinalIgnoreCase), text, rep);
			}
			try
			{
				rep.TextureMisses.AddRange(from m in AuditTextures(b, text)
					select m.ToString());
			}
			catch (Exception ex2)
			{
				rep.TextureMisses.Add("проверка текстур не прошла: " + ex2.Message);
			}
			BuildClock.Lap("проверка текстур");
			farLods = FarLodPatchRpf(b, text);
			byte[] item = FacadePatchRpf(b, text);
			mapPatches?.AddRange(MapOverlayPatches(b, text));
			BuildClock.Lap("архивы фасада");
			string[] files = Directory.GetFiles(text, "*.ytd");
			if (files.Length != 0)
			{
				Directory.CreateDirectory(text2);
				string[] array = files;
				foreach (string text3 in array)
				{
					File.Move(text3, Path.Combine(text2, Path.GetFileName(text3)));
				}
			}
			byte[] item2 = (Directory.EnumerateFiles(text).Any() ? BigMapAnalyzer.RepackFolderToOpenRpf(text) : null);
			byte[] item3 = ((files.Length != 0) ? BigMapAnalyzer.RepackFolderToOpenRpf(text2) : null);
			BuildClock.Lap("архивы");
			rep.Timing = buildClock.Summary();
			return (main: item2, txds: item3, facade: item);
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
			try
			{
				if (Directory.Exists(text2))
				{
					Directory.Delete(text2, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	public static string BaseName(string key)
	{
		int num = key.IndexOf('#');
		if (num >= 0)
		{
			return key.Substring(0, num);
		}
		return key;
	}

	public static Dictionary<string, Dictionary<string, string>> WithLodPalettes(ArenaBase b, Dictionary<string, List<string>> texIndex, Dictionary<string, Dictionary<string, string>> palettes)
	{
		Dictionary<string, Dictionary<string, string>> dictionary = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
		string key;
		Dictionary<string, string> value;
		foreach (KeyValuePair<string, Dictionary<string, string>> palette in palettes)
		{
			palette.Deconstruct(out key, out value);
			string key2 = key;
			Dictionary<string, string> dictionary2 = value;
			dictionary[key2] = new Dictionary<string, string>(dictionary2, StringComparer.OrdinalIgnoreCase);
		}
		foreach (KeyValuePair<string, Dictionary<string, string>> item2 in palettes.Where((KeyValuePair<string, Dictionary<string, string>> p) => p.Value.Count > 0).ToList())
		{
			item2.Deconstruct(out key, out value);
			string key3 = key;
			Dictionary<string, string> cols = value;
			string item = SplitKey(key3).tex;
			if (!texIndex.TryGetValue(item, out List<string> value2))
			{
				continue;
			}
			foreach (string item3 in value2.Where((string f) => f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".yft", StringComparison.OrdinalIgnoreCase)))
			{
				byte[] array = b.Read(item3);
				if (array == null)
				{
					continue;
				}
				List<DrawableBase> list = new List<DrawableBase>();
				try
				{
					if (item3.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
					{
						YftFile yftFile = new YftFile();
						yftFile.Load(array);
						FragDrawable fragDrawable = yftFile.Fragment?.Drawable;
						if (fragDrawable != null)
						{
							list.Add(fragDrawable);
						}
						list.AddRange(yftFile.Fragment?.DrawableArray?.data_items ?? Array.Empty<FragDrawable>());
					}
					else
					{
						YdrFile ydrFile = new YdrFile();
						ydrFile.Load(array);
						Drawable drawable = ydrFile.Drawable;
						if (drawable != null)
						{
							list.Add(drawable);
						}
					}
				}
				catch
				{
					continue;
				}
				foreach (DrawableBase item4 in list)
				{
					foreach (var (key4, num, value3) in LodPaletteVotes(item4, item, cols))
					{
						if (!dictionary.TryGetValue(key4, out var value4))
						{
							value4 = (dictionary[key4] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
						}
						value4.TryAdd(num.ToString(CultureInfo.InvariantCulture), value3);
					}
				}
			}
		}
		return dictionary;
	}

	public static (string tex, string? owner) SplitKey(string key)
	{
		string text = BaseName(key);
		int num = text.IndexOf('@');
		if (num >= 0)
		{
			string item = text.Substring(0, num);
			string text2 = text;
			int num2 = num + 1;
			return (tex: item, owner: text2.Substring(num2, text2.Length - num2));
		}
		return (tex: text, owner: null);
	}

	private static bool Apply(Texture[]? textures, List<string> wanted, ArenaRecipe r, Func<string, byte[]?> image, Dictionary<string, MagickImage?> imgCache, Report rep, string file, string? owner, HashSet<string>? lightOk, ConcurrentDictionary<string, Lazy<TexSnap?>> encCache, bool plainFallback = false)
	{
		if (textures == null)
		{
			return false;
		}
		int touched = 0;
		List<Texture> source = textures.Where((Texture t) => t != null && t.Name != null && wanted.Contains(t.Name, StringComparer.OrdinalIgnoreCase)).ToList();
		List<string> kept = ((r.KeepTex != null && r.KeepTex.TryGetValue(Path.GetFileNameWithoutExtension(file), out List<string> value)) ? value : null);
		Parallel.ForEach(source, new ParallelOptions
		{
			MaxDegreeOfParallelism = Workers
		}, (Texture tex) =>
		{
			Report tr = new Report();
			try
			{
				bool flag = false;
				if (r.Palettes.TryGetValue(tex.Name, out Dictionary<string, string> value2) && value2.Count > 0)
				{
					EditPalette(tex, value2);
					tr.PaletteColumns += value2.Count;
					flag = true;
				}
				string key = ((owner == null) ? tex.Name : (tex.Name + "@" + owner));
				Dictionary<string, ArenaAtlasSplit>? atlasSplit = r.AtlasSplit;
				ArenaAtlasSplit arenaAtlasSplit = ((atlasSplit != null) ? atlasSplit.FirstOrDefault((KeyValuePair<string, ArenaAtlasSplit> kv) => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value : null);
				if (arenaAtlasSplit != null)
				{
					List<double[]> cells = arenaAtlasSplit.Cells;
					if (cells != null && cells.Count > 0)
					{
						SplitTexture(tex, arenaAtlasSplit);
						flag = true;
					}
				}
				List<KeyValuePair<string, ArenaTexEdit>> edits = EditsOf(owner);
				if (((edits.Count == 0) & plainFallback) && owner != null)
				{
					edits = EditsOf(null);
				}
				if (edits.Count > 0)
				{
					TexSnap value3 = encCache.GetOrAdd(SnapKey(tex, edits), (string _) => new Lazy<TexSnap>(() =>
					{
						Heavy.Wait();
						try
						{
							int num = 0;
							using (DeferMips deferMips = ((edits.Count > 1) ? new DeferMips(tex) : null))
							{
								try
								{
									for (int i = 0; i < edits.Count; i++)
									{
										if (deferMips != null)
										{
											deferMips.Active = i < edits.Count - 1;
										}
										if (EditTexture(tex, edits[i].Value, image, imgCache, tr))
										{
											num++;
										}
									}
								}
								finally
								{
									deferMips?.Finish();
								}
							}
							return (num > 0) ? TexSnap.Of(tex, num) : null;
						}
						finally
						{
							Heavy.Release();
						}
					}, LazyThreadSafetyMode.ExecutionAndPublication)).Value;
					if (value3 != null)
					{
						value3.ApplyTo(tex);
						tr.TexturesChanged += value3.Edits;
						flag = true;
					}
				}
				if (flag)
				{
					Interlocked.Increment(ref touched);
				}
			}
			catch (Exception ex)
			{
				tr.Warnings.Add($"{file}/{tex.Name}: {ex.Message}");
			}
			lock (rep)
			{
				rep.Warnings.AddRange(tr.Warnings);
				rep.TexturesChanged += tr.TexturesChanged;
				rep.PaletteColumns += tr.PaletteColumns;
			}
			List<KeyValuePair<string, ArenaTexEdit>> EditsOf(string? o0)
			{
				return (from kv in r.Textures.Where((KeyValuePair<string, ArenaTexEdit> kv) =>
					{
						var (text, a) = SplitKey(kv.Key);
						return text.Equals(tex.Name, StringComparison.OrdinalIgnoreCase) && string.Equals(a, o0, StringComparison.OrdinalIgnoreCase);
					}).Where((KeyValuePair<string, ArenaTexEdit> kv) =>
					{
						string mode = kv.Value.Mode;
						bool flag2 = ((mode == "light" || mode == "off") ? true : false);
						return !flag2 || lightOk == null || lightOk.Contains(tex.Name);
					})
					where kept == null || !kept.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)
					select kv).OrderBy((KeyValuePair<string, ArenaTexEdit> kv) => kv.Key, StringComparer.Ordinal).ToList();
			}
		});
		return touched > 0;
	}

	private static string SnapKey(Texture t, List<KeyValuePair<string, ArenaTexEdit>> edits)
	{
		string value = Convert.ToHexString(SHA1.HashData(t.Data?.FullData ?? Array.Empty<byte>()));
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append(t.Name).Append('|').Append(t.Format)
			.Append('|')
			.Append(t.Width)
			.Append('x')
			.Append(t.Height)
			.Append('|')
			.Append(t.Levels)
			.Append('|')
			.Append(value);
		foreach (KeyValuePair<string, ArenaTexEdit> edit in edits)
		{
			stringBuilder.Append('|').Append(edit.Key).Append('=')
				.Append(JsonSerializer.Serialize(edit.Value));
		}
		return stringBuilder.ToString();
	}

	public static bool IsEmissive(ShaderFX sh)
	{
		if (!EmissiveShaders.Contains(sh.Name.Hash))
		{
			return EmissiveShaders.Contains(sh.FileName.Hash);
		}
		return true;
	}

	private static HashSet<string> LightTextures(DrawableBase? d)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		ShaderFX[] array = d?.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		foreach (ShaderFX shaderFX in array)
		{
			if (shaderFX == null)
			{
				continue;
			}
			byte renderBucket = shaderFX.RenderBucket;
			bool flag = (uint)(renderBucket - 1) <= 1u;
			if (!flag && !EmissiveShaders.Contains(shaderFX.Name.Hash) && !EmissiveShaders.Contains(shaderFX.FileName.Hash))
			{
				continue;
			}
			ShaderParameter[] array2 = shaderFX.ParametersList?.Parameters ?? Array.Empty<ShaderParameter>();
			for (int j = 0; j < array2.Length; j++)
			{
				if (array2[j]?.Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name))
				{
					hashSet.Add(textureBase.Name);
				}
			}
		}
		return hashSet;
	}

	private static MagickImage? CachedImage(Dictionary<string, MagickImage?> cache, string id, Func<string, byte[]?> image)
	{
		lock (cache)
		{
			if (!cache.TryGetValue(id, out MagickImage value))
			{
				byte[] array = image(id);
				value = (cache[id] = ((array == null) ? null : new MagickImage(array)));
			}
			return value;
		}
	}

	private static bool EditTexture(Texture tex, ArenaTexEdit e, Func<string, byte[]?> image, Dictionary<string, MagickImage?> imgCache, Report rep)
	{
		int num = tex.Width;
		int num2 = tex.Height;
		MagickImage magickImage;
		double num3;
		byte[] array3;
		int num6;
		int num7;
		int num8;
		int x;
		int y;
		double[] array4;
		double num9;
		double[] rect5;
		ArenaOrient orient;
		int? tile;
		double? aspect;
		switch (e.Mode)
		{
		case "fill":
		case "tint":
		case "light":
		{
			(byte, byte, byte) c = ParseHex(e.Color) ?? throw new InvalidDataException("цвет " + e.Color);
			byte[] array5 = Pixels(tex);
			double[] rect3 = e.Rect;
			if (rect3 != null && rect3.Length == 4 && (rect3[0] > 0.01 || rect3[1] > 0.01 || rect3[2] < 0.99 || rect3[3] < 0.99))
			{
				int num10 = Math.Clamp((int)Math.Round(rect3[0] * (double)num), 0, num - 1);
				int num11 = Math.Clamp((int)Math.Round(rect3[1] * (double)num2), 0, num2 - 1);
				int num12 = Math.Clamp((int)Math.Round(rect3[2] * (double)num), num10 + 1, num);
				int num13 = Math.Clamp((int)Math.Round(rect3[3] * (double)num2), num11 + 1, num2);
				int num14 = num12 - num10;
				byte[] array6 = new byte[num14 * (num13 - num11) * 4];
				for (int num15 = num11; num15 < num13; num15++)
				{
					Buffer.BlockCopy(array5, (num15 * num + num10) * 4, array6, (num15 - num11) * num14 * 4, num14 * 4);
				}
				if (e.Mode == "tint")
				{
					Tint(array6, c, (e.Clean == true) ? num14 : 0);
				}
				else if (e.Mode == "light")
				{
					Light(array6, c);
				}
				else
				{
					Fill(array6, c);
				}
				for (int num16 = num11; num16 < num13; num16++)
				{
					Buffer.BlockCopy(array6, (num16 - num11) * num14 * 4, array5, (num16 * num + num10) * 4, num14 * 4);
				}
			}
			else if (e.Mode == "tint")
			{
				Tint(array5, c, (e.Clean == true) ? num : 0);
			}
			else if (e.Mode == "light")
			{
				Light(array5, c);
			}
			else
			{
				Fill(array5, c);
			}
			if (e.Opaque == true && e.Mode != "light")
			{
				double[] rect4 = e.Rect;
				int val;
				int val2;
				int val3;
				int val4;
				if (rect4 == null || rect4.Length != 4 || (!(rect4[0] > 0.01) && !(rect4[1] > 0.01) && !(rect4[2] < 0.99) && !(rect4[3] < 0.99)))
				{
					int num17 = num;
					int num18 = num2;
					val = num18;
					val2 = num17;
					val3 = 0;
					val4 = 0;
				}
				else
				{
					int num19 = (int)Math.Round(rect4[0] * (double)num);
					int num18 = (int)Math.Round(rect4[1] * (double)num2);
					int num17 = (int)Math.Round(rect4[2] * (double)num);
					int num20 = (int)Math.Round(rect4[3] * (double)num2);
					val = num20;
					val2 = num17;
					val3 = num18;
					val4 = num19;
				}
				for (int num21 = Math.Max(0, val3); num21 < Math.Min(num2, val); num21++)
				{
					for (int num22 = Math.Max(0, val4); num22 < Math.Min(num, val2); num22++)
					{
						array5[(num21 * num + num22) * 4 + 3] = byte.MaxValue;
					}
				}
			}
			Encode(tex, array5, num, num2, forceDxt: false, null, best: false, keepHue: true);
			return true;
		}
		case "off":
		{
			byte[] array11 = Pixels(tex);
			Array.Clear(array11);
			Encode(tex, array11, num, num2);
			return true;
		}
		case "rustcolor":
		{
			(byte r, byte g, byte b) rgb = ParseHex(e.Color) ?? throw new InvalidDataException("цвет " + e.Color);
			byte[] bgra4 = Pixels(tex);
			InRect(bgra4, num, num2, e.Rect, (byte[] px, int pw) =>
			{
				RustColor(px, rgb, pw);
			});
			Encode(tex, bgra4, num, num2);
			return true;
		}
		case "derust":
		{
			byte[] bgra5 = Pixels(tex);
			InRect(bgra5, num, num2, e.Rect, Derust);
			Encode(tex, bgra5, num, num2);
			return true;
		}
		case "clear":
		{
			double[] rect2 = e.Rect;
			if (rect2 != null && rect2.Length == 4 && (rect2[0] > 0.01 || rect2[1] > 0.01 || rect2[2] < 0.99 || rect2[3] < 0.99))
			{
				byte[] bgra3 = Pixels(tex);
				ClearAreas(bgra3, num, num2, e.Rect, e.Rects);
				Encode(tex, bgra3, num, num2, forceDxt: true, false);
			}
			else
			{
				Encode(tex, new byte[num * num2 * 4], num, num2, forceDxt: true, false);
			}
			return true;
		}
		case "video":
		{
			if (string.IsNullOrEmpty(e.Image))
			{
				return false;
			}
			byte[] array = image(e.Image);
			if (array == null)
			{
				rep.Warnings.Add("нет атласа " + e.Image + " для " + tex.Name);
				return false;
			}
			string text = Path.Combine(AppDataRoot.Dir("arena", "video"), Convert.ToHexString(SHA1.HashData(array)).ToLowerInvariant() + "_c1.dds");
			if (File.Exists(text))
			{
				try
				{
					ApplyDds(tex, File.ReadAllBytes(text));
					File.SetLastWriteTimeUtc(text, DateTime.UtcNow);
					return true;
				}
				catch
				{
				}
			}
			VideoGate.Wait();
			try
			{
				if (File.Exists(text))
				{
					ApplyDds(tex, File.ReadAllBytes(text));
					return true;
				}
				int num4;
				int num5;
				byte[] bgra2;
				using (MagickImage magickImage2 = new MagickImage(array))
				{
					num4 = P((int)magickImage2.Width);
					num5 = P((int)magickImage2.Height);
					if (magickImage2.Width != num4 || magickImage2.Height != num5)
					{
						magickImage2.Resize(new MagickGeometry((uint)num4, (uint)num5)
						{
							IgnoreAspectRatio = true
						});
					}
					magickImage2.Alpha(AlphaOption.Off);
					bgra2 = Bgra8(magickImage2);
				}
				byte[] array2 = DdsStrips(bgra2, num4, num5, dxt1: true);
				ApplyDds(tex, array2);
				try
				{
					File.WriteAllBytes(text + ".part", array2);
					File.Move(text + ".part", text, overwrite: true);
					foreach (FileInfo item3 in (from f in new DirectoryInfo(Path.GetDirectoryName(text)).GetFiles("*.dds")
						orderby f.LastWriteTimeUtc descending
						select f).Skip(16))
					{
						item3.Delete();
					}
				}
				catch
				{
				}
				return true;
			}
			finally
			{
				VideoGate.Release();
			}
		}
		case "image":
			magickImage = (string.IsNullOrEmpty(e.Image) ? null : CachedImage(imgCache, e.Image, image));
			if (magickImage == null)
			{
				if (!string.IsNullOrEmpty(e.Image))
				{
					rep.Warnings.Add("нет картинки " + e.Image + " для " + tex.Name);
				}
				if (e.Clear == true)
				{
					double[] rect = e.Rect;
					if (rect != null && rect.Length == 4)
					{
						byte[] bgra = Pixels(tex);
						ClearAreas(bgra, num, num2, e.Rect, null);
						Encode(tex, bgra, num, num2, forceDxt: true, false);
						return true;
					}
				}
				return false;
			}
			aspect = e.Aspect;
			if (aspect.HasValue)
			{
				double valueOrDefault = aspect.GetValueOrDefault();
				if (valueOrDefault > 0.05 && valueOrDefault < 20.0)
				{
					num3 = e.Aspect.Value;
					goto IL_094c;
				}
			}
			num3 = (double)num / (double)num2;
			goto IL_094c;
		default:
			{
				return false;
			}
			IL_0a15:
			array3 = Pixels(tex);
			num6 = 1;
			while (Math.Max(num, num2) * num6 < 1024 && Math.Max(num, num2) * num6 * 2 <= 2048)
			{
				num6 *= 2;
			}
			if (num6 > 1)
			{
				array3 = Upscale(array3, num, num2, num6);
				num *= num6;
				num2 *= num6;
			}
			num7 = 0;
			num8 = 0;
			x = num;
			y = num2;
			if (array4 != null)
			{
				num7 = Math.Clamp((int)Math.Round(array4[0] * (double)num), 0, num - 1);
				num8 = Math.Clamp((int)Math.Round(array4[1] * (double)num2), 0, num2 - 1);
				x = Math.Clamp((int)Math.Round(array4[2] * (double)num), num7 + 1, num);
				y = Math.Clamp((int)Math.Round(array4[3] * (double)num2), num8 + 1, num2);
			}
			PictureOver(array3, num, num7, num8, x, y, magickImage, e, num9);
			Encode(tex, array3, num, num2);
			return true;
			IL_094c:
			num9 = num3;
			rect5 = e.Rect;
			array4 = ((rect5 != null && rect5.Length == 4 && (rect5[0] > 0.01 || rect5[1] > 0.01 || rect5[2] < 0.99 || rect5[3] < 0.99)) ? rect5 : null);
			orient = e.Orient;
			tile = e.Tile;
			if ((tile.HasValue && tile.GetValueOrDefault() > 0) || e.Over == true)
			{
				goto IL_0a15;
			}
			aspect = e.Scale;
			if (aspect.HasValue)
			{
				double valueOrDefault = aspect.GetValueOrDefault();
				if (valueOrDefault > 0.0 && valueOrDefault < 1.0)
				{
					goto IL_0a15;
				}
			}
			if (array4 == null)
			{
				(int w, int h) tuple = ScreenSize((orient != null && orient.Rot) ? (1.0 / num9) : num9);
				int item = tuple.w;
				int item2 = tuple.h;
				bool flag = e.Clear != true;
				ArenaFrameStrip frame = e.Frame;
				if (frame != null)
				{
					double valueOrDefault = frame.Strip;
					if (valueOrDefault > 0.0 && valueOrDefault < 0.5)
					{
						int num23 = Math.Max(1, (int)Math.Round((double)item2 * frame.Strip));
						byte[] array7 = FitImage(magickImage, item, item2 - num23, e.Fit ?? "cover", num9, orient, e.Clear == true);
						byte[] array8 = new byte[item * item2 * 4];
						Buffer.BlockCopy(array7, 0, array8, 0, Math.Min(array7.Length, item * (item2 - num23) * 4));
						(byte, byte, byte) tuple2 = ParseHex(frame.Color) ?? (64, 64, 64);
						for (int num24 = item * (item2 - num23) * 4; num24 < array8.Length; num24 += 4)
						{
							array8[num24] = tuple2.Item3;
							array8[num24 + 1] = tuple2.Item2;
							array8[num24 + 2] = tuple2.Item1;
							array8[num24 + 3] = byte.MaxValue;
						}
						Encode(tex, array8, item, item2, forceDxt: true, flag ? new bool?(true) : ((bool?)null), best: true);
						goto IL_0ef7;
					}
				}
				Encode(tex, FitImage(magickImage, item, item2, e.Fit ?? "cover", num9, orient, e.Clear == true), item, item2, forceDxt: true, flag ? new bool?(true) : ((bool?)null), best: true);
			}
			else
			{
				byte[] array9 = Pixels(tex);
				int num25 = 1;
				while (Math.Max((array4[2] - array4[0]) * (double)num, (array4[3] - array4[1]) * (double)num2) * (double)num25 < 768.0 && Math.Max(num, num2) * num25 * 2 <= 2048)
				{
					num25 *= 2;
				}
				if (num25 > 1)
				{
					array9 = Upscale(array9, num, num2, num25);
					num *= num25;
					num2 *= num25;
				}
				int num26 = Math.Clamp((int)Math.Round(array4[0] * (double)num), 0, num - 1);
				int num27 = Math.Clamp((int)Math.Round(array4[1] * (double)num2), 0, num2 - 1);
				int num28 = Math.Clamp((int)Math.Round(array4[2] * (double)num), num26 + 1, num);
				int num29 = Math.Clamp((int)Math.Round(array4[3] * (double)num2), num27 + 1, num2);
				byte[] src = FitImage(magickImage, num28 - num26, num29 - num27, e.Fit ?? "cover", num9, orient, e.Clear == true);
				for (int num30 = num27; num30 < num29; num30++)
				{
					Buffer.BlockCopy(src, (num30 - num27) * (num28 - num26) * 4, array9, (num30 * num + num26) * 4, (num28 - num26) * 4);
				}
				double[] pad = e.Pad;
				double[] array10 = ((pad != null && pad.Length == 4 && e.Clear != true) ? pad : array4);
				Bleed(array9, num, num26, num27, num28, num29, Math.Max(0, Math.Min(num26, (int)Math.Floor(array10[0] * (double)num))), Math.Max(0, Math.Min(num27, (int)Math.Floor(array10[1] * (double)num2))), Math.Min(num, Math.Max(num28, (int)Math.Ceiling(array10[2] * (double)num))), Math.Min(num2, Math.Max(num29, (int)Math.Ceiling(array10[3] * (double)num2))));
				Encode(tex, array9, num, num2);
			}
			goto IL_0ef7;
			IL_0ef7:
			return true;
		}
		static int P(int v)
		{
			int num31 = 64;
			while (num31 * 2 <= v && num31 < 8192)
			{
				num31 *= 2;
			}
			return num31;
		}
	}

	internal static void Bleed(byte[] px, int w, int x0, int y0, int x1, int y1, int px0, int py0, int px1, int py1)
	{
		for (int i = py0; i < py1; i++)
		{
			int num = Math.Clamp(i, y0, y1 - 1);
			for (int j = px0; j < px1; j++)
			{
				if (j >= x0 && j < x1 && i >= y0 && i < y1)
				{
					j = x1 - 1;
					continue;
				}
				int num2 = (num * w + Math.Clamp(j, x0, x1 - 1)) * 4;
				int num3 = (i * w + j) * 4;
				px[num3] = px[num2];
				px[num3 + 1] = px[num2 + 1];
				px[num3 + 2] = px[num2 + 2];
				px[num3 + 3] = px[num2 + 3];
			}
		}
	}

	private static void SplitTexture(Texture tex, ArenaAtlasSplit split)
	{
		int width = tex.Width;
		int height = tex.Height;
		int num = width * Math.Clamp(split.ScaleW, 1, 4);
		int num2 = height * Math.Clamp(split.ScaleH, 1, 4);
		byte[] array = Pixels(tex);
		using MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(array, new PixelReadSettings((uint)width, (uint)height, StorageType.Char, PixelMapping.BGRA));
		byte[] array2;
		if (split.Keep)
		{
			using MagickImage magickImage2 = (MagickImage)magickImage.Clone();
			magickImage2.Resize(new MagickGeometry((uint)num, (uint)num2)
			{
				IgnoreAspectRatio = true
			});
			array2 = Bgra8(magickImage2);
		}
		else
		{
			array2 = new byte[num * num2 * 4];
			for (int i = 3; i < array2.Length; i += 4)
			{
				array2[i] = byte.MaxValue;
			}
		}
		foreach (double[] cell in split.Cells)
		{
			if (cell.Length < 8)
			{
				continue;
			}
			int num3 = (int)Math.Round(cell[0] * (double)width);
			int num4 = (int)Math.Round(cell[1] * (double)height);
			int num5 = Math.Max(1, (int)Math.Round((cell[2] - cell[0]) * (double)width));
			int num6 = Math.Max(1, (int)Math.Round((cell[3] - cell[1]) * (double)height));
			int num7 = (int)Math.Round(cell[4] * (double)num);
			int num8 = (int)Math.Round(cell[5] * (double)num2);
			int val = Math.Max(1, (int)Math.Round((cell[6] - cell[4]) * (double)num));
			int val2 = Math.Max(1, (int)Math.Round((cell[7] - cell[5]) * (double)num2));
			val = Math.Min(val, num - num7);
			val2 = Math.Min(val2, num2 - num8);
			MagickImage magickImage3;
			if (num3 >= 0 && num4 >= 0 && num3 + num5 <= width && num4 + num6 <= height)
			{
				magickImage3 = (MagickImage)magickImage.Clone();
				magickImage3.Crop(new MagickGeometry(num3, num4, (uint)num5, (uint)num6));
				magickImage3.ResetPage();
			}
			else
			{
				byte[] array3 = new byte[num5 * num6 * 4];
				for (int j = 0; j < num6; j++)
				{
					int num9 = ((num4 + j) % height + height) % height;
					for (int k = 0; k < num5; k++)
					{
						int num10 = ((num3 + k) % width + width) % width;
						Buffer.BlockCopy(array, (num9 * width + num10) * 4, array3, (j * num5 + k) * 4, 4);
					}
				}
				magickImage3 = new MagickImage();
				magickImage3.ReadPixels(array3, new PixelReadSettings((uint)num5, (uint)num6, StorageType.Char, PixelMapping.BGRA));
			}
			using (magickImage3)
			{
				magickImage3.Resize(new MagickGeometry((uint)val, (uint)val2)
				{
					IgnoreAspectRatio = true
				});
				byte[] src = Bgra8(magickImage3);
				int width2 = (int)magickImage3.Width;
				for (int l = 0; l < val2 && l < (int)magickImage3.Height; l++)
				{
					Buffer.BlockCopy(src, l * width2 * 4, array2, ((num8 + l) * num + num7) * 4, Math.Min(val, width2) * 4);
				}
			}
		}
		Encode(tex, array2, num, num2, forceDxt: true);
	}

	private static void EditPalette(Texture tex, Dictionary<string, string> cols)
	{
		int width = tex.Width;
		int height = tex.Height;
		byte[] array = Pixels(tex);
		foreach (var (s, hex) in cols)
		{
			if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) || result < 0 || result >= width)
			{
				continue;
			}
			(byte, byte, byte)? tuple = ParseHex(hex);
			if (tuple.HasValue)
			{
				for (int i = 0; i < height; i++)
				{
					int num = (i * width + result) * 4;
					array[num] = tuple.Value.Item3;
					array[num + 1] = tuple.Value.Item2;
					array[num + 2] = tuple.Value.Item1;
					array[num + 3] = byte.MaxValue;
				}
			}
		}
		Encode(tex, array, width, height);
	}

	internal static byte[] Pixels(Texture tex)
	{
		if (NativeCodecs.Textures)
		{
			BcFormat? bcFormat = NativeCodecs.FromCodeWalker(tex.Format);
			if (bcFormat.HasValue)
			{
				BcFormat valueOrDefault = bcFormat.GetValueOrDefault();
				byte[] array = tex.Data?.FullData;
				if (array != null && array.Length >= DdsFile.LevelBytes(valueOrDefault, tex.Width, tex.Height))
				{
					byte[] array2 = MgNative.TryDecode(valueOrDefault, array, tex.Width, tex.Height);
					if (array2 != null)
					{
						return array2;
					}
				}
			}
		}
		byte[] pixels = DDSIO.GetPixels(tex, 0);
		if (pixels != null && pixels.Length >= (long)tex.Width * (long)tex.Height * 4)
		{
			return pixels;
		}
		using MagickImage img = new MagickImage(DDSIO.GetDDSFile(tex));
		return Bgra8(img);
	}

	public static float Luma(byte r, byte g, byte b)
	{
		return 0.2126f * (float)(int)r + 0.7152f * (float)(int)g + 0.0722f * (float)(int)b;
	}

	public static void Tint(byte[] bgra, (byte r, byte g, byte b) c, int cleanWidth = 0)
	{
		float[] cl = ((cleanWidth > 0) ? CleanLuma(bgra, cleanWidth) : null);
		double num = 0.0;
		long num2 = 0L;
		for (int i = 0; i < bgra.Length; i += 4)
		{
			if (bgra[i + 3] >= 8)
			{
				num += Lum(i);
				num2++;
			}
		}
		double num3 = ((num2 > 0) ? Math.Max(1.0, num / (double)num2) : 1.0);
		for (int j = 0; j < bgra.Length; j += 4)
		{
			double k = Math.Min(3.0, Lum(j) / num3);
			var (v, v2, v3) = TintOne(c, k);
			bgra[j] = Clamp(v3);
			bgra[j + 1] = Clamp(v2);
			bgra[j + 2] = Clamp(v);
		}
		double Lum(int num4)
		{
			return (cl != null) ? cl[num4 >> 2] : Luma(bgra[num4 + 2], bgra[num4 + 1], bgra[num4]);
		}
	}

	public static float[] CleanLuma(byte[] bgra, int w)
	{
		int num = bgra.Length >> 2;
		int h = Math.Max(1, num / w);
		int r = Math.Min(32, Math.Max(1, (int)Math.Round((double)Math.Max(w, h) / 40.0, MidpointRounding.AwayFromZero)));
		float[] array = new float[num];
		byte[] l8 = new byte[num];
		for (int i = 0; i < num; i++)
		{
			array[i] = Luma(bgra[i * 4 + 2], bgra[i * 4 + 1], bgra[i * 4]);
			l8[i] = (byte)Math.Min(255.0, Math.Round(array[i], MidpointRounding.AwayFromZero));
		}
		byte[] hm = new byte[num];
		byte[] med = new byte[num];
		Parallel.For(0, h, () => new int[256], (int y, ParallelLoopState _, int[] hist) =>
		{
			SlideMedian(l8, hm, y * w, 1, w, r, hist);
			return hist;
		}, (int[] _) =>
		{
		});
		Parallel.For(0, w, () => new int[256], (int x, ParallelLoopState _, int[] hist) =>
		{
			SlideMedian(hm, med, x, w, h, r, hist);
			return hist;
		}, (int[] _) =>
		{
		});
		float[] array2 = (float[])array.Clone();
		for (int num2 = 0; num2 < w * h; num2++)
		{
			float num3 = (int)med[num2];
			float num4 = 0.05f * num3 + 3f;
			float num5 = Math.Min(1f, Math.Max(0f, (array[num2] - num3 - num4) / (num4 + 6f)));
			array2[num2] = array[num2] + (num3 - array[num2]) * num5;
		}
		return array2;
	}

	private static void SlideMedian(byte[] src, byte[] dst, int start, int stride, int n, int r, int[] hist)
	{
		Array.Clear(hist);
		for (int i = -r; i <= r; i++)
		{
			hist[At(i)]++;
		}
		int m = 0;
		int lt = 0;
		Fix();
		for (int j = 0; j < n; j++)
		{
			dst[start + j * stride] = (byte)m;
			if (j + 1 != n)
			{
				int num = At(j - r);
				int num2 = At(j + r + 1);
				hist[num]--;
				if (num < m)
				{
					lt--;
				}
				hist[num2]++;
				if (num2 < m)
				{
					lt++;
				}
				Fix();
				continue;
			}
			break;
		}
		int At(int val)
		{
			return src[start + Math.Min(n - 1, Math.Max(0, val)) * stride];
		}
		void Fix()
		{
			for (; lt > r; lt -= hist[m])
			{
				m--;
			}
			for (; lt + hist[m] <= r; m++)
			{
				lt += hist[m];
			}
		}
	}

	public static (double r, double g, double b) TintOne((byte r, byte g, byte b) c, double k)
	{
		double num = (double)(int)c.r * k;
		double num2 = (double)(int)c.g * k;
		double num3 = (double)(int)c.b * k;
		double num4 = Math.Max(num, Math.Max(num2, num3));
		if (num4 > 255.0)
		{
			double num5 = (double)Luma(c.r, c.g, c.b) * k;
			num *= 255.0 / num4;
			num2 *= 255.0 / num4;
			num3 *= 255.0 / num4;
			double num6 = 0.2126 * num + 0.7152 * num2 + 0.0722 * num3;
			double num7 = ((num6 < 254.5) ? Math.Min(1.0, Math.Max(0.0, (num5 - num6) / (255.0 - num6))) : 0.0);
			num += (255.0 - num) * num7;
			num2 += (255.0 - num2) * num7;
			num3 += (255.0 - num3) * num7;
		}
		return (r: num, g: num2, b: num3);
	}

	public static void Light(byte[] bgra, (byte r, byte g, byte b) c)
	{
		double num = 1.0;
		for (int i = 0; i < bgra.Length; i += 4)
		{
			if (bgra[i + 3] >= 8)
			{
				num = Math.Max(num, Luma(bgra[i + 2], bgra[i + 1], bgra[i]));
			}
		}
		for (int j = 0; j < bgra.Length; j += 4)
		{
			double num2 = Math.Min(1.0, (double)Luma(bgra[j + 2], bgra[j + 1], bgra[j]) / num);
			bgra[j] = Clamp((double)(int)c.b * num2);
			bgra[j + 1] = Clamp((double)(int)c.g * num2);
			bgra[j + 2] = Clamp((double)(int)c.r * num2);
		}
	}

	private static double Ramp(double x, double a, double b)
	{
		return Math.Min(1.0, Math.Max(0.0, (x - a) / (b - a)));
	}

	public static double RustWeight(byte r, byte g, byte b)
	{
		int num = Math.Max(r, Math.Max(g, b));
		int num2 = num - Math.Min(r, Math.Min(g, b));
		if (num2 <= 0 || num != r)
		{
			return 0.0;
		}
		double x = 60.0 * (double)(g - b) / (double)num2;
		return Ramp(x, 2.0, 6.0) * (1.0 - Ramp(x, 38.0, 46.0)) * Ramp((double)num2 / (double)num, 0.08, 0.24) * Ramp(num, 18.0, 40.0);
	}

	private static void BoxBlur(float[] a, int w, int h, int r)
	{
		int num = 2 * r + 1;
		float[] array = new float[Math.Max(w, h)];
		for (int i = 0; i < h; i++)
		{
			int num2 = i * w;
			float num3 = 0f;
			for (int j = -r; j <= r; j++)
			{
				num3 += a[num2 + Wrap(j, w)];
			}
			for (int k = 0; k < w; k++)
			{
				array[k] = num3 / (float)num;
				num3 += a[num2 + Wrap(k + r + 1, w)] - a[num2 + Wrap(k - r, w)];
			}
			Array.Copy(array, 0, a, num2, w);
		}
		for (int l = 0; l < w; l++)
		{
			float num4 = 0f;
			for (int m = -r; m <= r; m++)
			{
				num4 += a[Wrap(m, h) * w + l];
			}
			for (int n = 0; n < h; n++)
			{
				array[n] = num4 / (float)num;
				num4 += a[Wrap(n + r + 1, h) * w + l] - a[Wrap(n - r, h) * w + l];
			}
			for (int num5 = 0; num5 < h; num5++)
			{
				a[num5 * w + l] = array[num5];
			}
		}
		static int Wrap(int num6, int num7)
		{
			return (num6 % num7 + num7) % num7;
		}
	}

	public static float[] RustMask(byte[] bgra, int width)
	{
		int num = bgra.Length / 4;
		float[] array = new float[num];
		for (int i = 0; i < num; i++)
		{
			array[i] = (float)RustWeight(bgra[i * 4 + 2], bgra[i * 4 + 1], bgra[i * 4]);
		}
		int num2 = ((width > 0) ? (num / width) : 0);
		if (num2 > 0)
		{
			float[] array2 = (float[])array.Clone();
			BoxBlur(array2, width, num2, Math.Max(1, (int)Math.Round((double)Math.Min(width, num2) / 400.0)));
			for (int j = 0; j < num; j++)
			{
				if (array2[j] > array[j])
				{
					array[j] = array2[j];
				}
			}
		}
		return array;
	}

	public static (double r, double g, double b) CleanColor(byte[] bgra, float[] mask)
	{
		int[] array = new int[256];
		int[] array2 = new int[256];
		int[] array3 = new int[256];
		int[] array4 = new int[256];
		long num = 0L;
		long num2 = 0L;
		int num3 = 0;
		int num4 = 0;
		while (num3 < bgra.Length)
		{
			if (bgra[num3 + 3] >= 8)
			{
				num2++;
				array4[(int)Math.Round(Luma(bgra[num3 + 2], bgra[num3 + 1], bgra[num3]))]++;
				if (!(mask[num4] >= 0.05f))
				{
					array[bgra[num3 + 2]]++;
					array2[bgra[num3 + 1]]++;
					array3[bgra[num3]]++;
					num++;
				}
			}
			num3 += 4;
			num4++;
		}
		if (num2 == 0L)
		{
			return (r: 128.0, g: 128.0, b: 128.0);
		}
		if ((double)num < (double)num2 * 0.08)
		{
			int num5 = Med(array4, num2);
			return (r: Math.Round((double)num5 * 0.98), g: num5, b: Math.Min(255.0, Math.Round((double)num5 * 1.04)));
		}
		return (r: Med(array, num), g: Med(array2, num), b: Med(array3, num));
		static int Med(int[] h, long c)
		{
			long num6 = 0L;
			for (int i = 0; i < 256; i++)
			{
				num6 += h[i];
				if (num6 * 2 >= c)
				{
					return i;
				}
			}
			return 255;
		}
	}

	private static void InRect(byte[] bgra, int w, int h, double[]? rect, Action<byte[], int> edit)
	{
		if (rect != null && rect.Length == 4)
		{
			if (!(rect[0] <= 0.01) || !(rect[1] <= 0.01) || !(rect[2] >= 0.99) || !(rect[3] >= 0.99))
			{
				int num = Math.Clamp((int)Math.Round(rect[0] * (double)w), 0, w - 1);
				int num2 = Math.Clamp((int)Math.Round(rect[1] * (double)h), 0, h - 1);
				int num3 = Math.Clamp((int)Math.Round(rect[2] * (double)w), num + 1, w);
				int num4 = Math.Clamp((int)Math.Round(rect[3] * (double)h), num2 + 1, h);
				int num5 = num3 - num;
				byte[] array = new byte[num5 * (num4 - num2) * 4];
				for (int i = num2; i < num4; i++)
				{
					Buffer.BlockCopy(bgra, (i * w + num) * 4, array, (i - num2) * num5 * 4, num5 * 4);
				}
				edit(array, num5);
				for (int j = num2; j < num4; j++)
				{
					Buffer.BlockCopy(array, (j - num2) * num5 * 4, bgra, (j * w + num) * 4, num5 * 4);
				}
				return;
			}
		}
		edit(bgra, w);
	}

	internal static void ClearAreas(byte[] bgra, int w, int h, double[]? rect, double[][]? rects)
	{
		IEnumerable<double[]?> enumerable2;
		if (rects == null || rects.Length <= 0)
		{
			IEnumerable<double[]> enumerable = new double[1][] { rect };
			enumerable2 = enumerable;
		}
		else
		{
			enumerable2 = rects.Prepend(rect);
		}
		foreach (double[] item in enumerable2)
		{
			if (item != null && item.Length == 4)
			{
				int num = Math.Clamp((int)Math.Round(item[0] * (double)w), 0, w - 1);
				int num2 = Math.Clamp((int)Math.Round(item[1] * (double)h), 0, h - 1);
				int num3 = Math.Clamp((int)Math.Round(item[2] * (double)w), num + 1, w);
				int num4 = Math.Clamp((int)Math.Round(item[3] * (double)h), num2 + 1, h);
				for (int i = num2; i < num4; i++)
				{
					Array.Clear(bgra, (i * w + num) * 4, (num3 - num) * 4);
				}
			}
		}
	}

	public static void Derust(byte[] bgra, int width)
	{
		float[] array = RustMask(bgra, width);
		(double, double, double) tuple = CleanColor(bgra, array);
		double num = Math.Max(1f, Luma((byte)tuple.Item1, (byte)tuple.Item2, (byte)tuple.Item3));
		int num2 = 0;
		int num3 = 0;
		while (num2 < bgra.Length)
		{
			double num4 = array[num3];
			if (!(num4 <= 0.002))
			{
				byte b = bgra[num2 + 2];
				byte b2 = bgra[num2 + 1];
				byte b3 = bgra[num2];
				double num5 = Luma(b, b2, b3);
				double num6 = (num5 + (num - num5) * 0.5 * num4) / num;
				bgra[num2 + 2] = Clamp((double)(int)b + (tuple.Item1 * num6 - (double)(int)b) * num4);
				bgra[num2 + 1] = Clamp((double)(int)b2 + (tuple.Item2 * num6 - (double)(int)b2) * num4);
				bgra[num2] = Clamp((double)(int)b3 + (tuple.Item3 * num6 - (double)(int)b3) * num4);
			}
			num2 += 4;
			num3++;
		}
	}

	public static void RustColor(byte[] bgra, (byte r, byte g, byte b) c, int width)
	{
		float[] array = RustMask(bgra, width);
		double num = Math.Max(1f, Luma(c.r, c.g, c.b));
		int num2 = 0;
		int num3 = 0;
		while (num2 < bgra.Length)
		{
			byte b = bgra[num2 + 2];
			byte b2 = bgra[num2 + 1];
			byte b3 = bgra[num2];
			double num4 = array[num3];
			if (!(num4 <= 0.002))
			{
				var (num5, num6, num7) = TintOne(c, Math.Min(3.0, (double)Luma(b, b2, b3) / num));
				bgra[num2 + 2] = Clamp((double)(int)b + (num5 - (double)(int)b) * num4);
				bgra[num2 + 1] = Clamp((double)(int)b2 + (num6 - (double)(int)b2) * num4);
				bgra[num2] = Clamp((double)(int)b3 + (num7 - (double)(int)b3) * num4);
			}
			num2 += 4;
			num3++;
		}
	}

	public static void Fill(byte[] bgra, (byte r, byte g, byte b) c)
	{
		for (int i = 0; i < bgra.Length; i += 4)
		{
			bgra[i] = c.b;
			bgra[i + 1] = c.g;
			bgra[i + 2] = c.r;
		}
	}

	private static byte Clamp(double v)
	{
		return (byte)Math.Max(0.0, Math.Min(255.0, Math.Round(v)));
	}

	public static (byte r, byte g, byte b)? ParseHex(string? hex)
	{
		string text = (hex ?? "").Trim().TrimStart('#');
		if (text.Length != 6 || !int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return ((byte)(result >> 16), (byte)(result >> 8), (byte)result);
	}

	public static (int w, int h) ScreenSize(double aspect)
	{
		int num = ((Math.Max(aspect, 1.0 / aspect) >= 2.0) ? 4096 : 2048);
		if (!(aspect >= 1.0))
		{
			return (w: Pow((double)num * aspect), h: num);
		}
		return (w: num, h: Pow((double)num / aspect));
		static int Pow(double v)
		{
			int num2 = 4;
			while ((double)(num2 * 2) <= v * 1.41 && num2 < 2048)
			{
				num2 *= 2;
			}
			return num2;
		}
	}

	private static byte[] FitImage(MagickImage src, int w, int h, string fit, double aspect, ArenaOrient? orient = null, bool clear = false)
	{
		bool flag = orient?.Rot ?? false;
		int num = (flag ? w : h);
		int num2 = Math.Max(4, (int)Math.Round((double)num * aspect));
		using MagickImage magickImage = new MagickImage(clear ? MagickColors.Transparent : MagickColors.Black, (uint)num2, (uint)num);
		MagickImage magickImage2;
		lock (src)
		{
			magickImage2 = (MagickImage)src.Clone();
		}
		using (magickImage2)
		{
			magickImage2.AutoOrient();
			if (fit == "stretch")
			{
				magickImage2.Resize(new MagickGeometry((uint)num2, (uint)num)
				{
					IgnoreAspectRatio = true
				});
				magickImage.Composite(magickImage2, 0, 0, CompositeOperator.Over);
			}
			else
			{
				double num3 = ((fit == "contain") ? Math.Min((double)num2 / (double)magickImage2.Width, (double)num / (double)magickImage2.Height) : Math.Max((double)num2 / (double)magickImage2.Width, (double)num / (double)magickImage2.Height));
				uint num4 = (uint)Math.Max(1.0, Math.Round((double)magickImage2.Width * num3));
				uint num5 = (uint)Math.Max(1.0, Math.Round((double)magickImage2.Height * num3));
				magickImage2.Resize(new MagickGeometry(num4, num5)
				{
					IgnoreAspectRatio = true
				});
				magickImage.Composite(magickImage2, (num2 - (int)num4) / 2, (num - (int)num5) / 2, CompositeOperator.Over);
			}
			if (flag)
			{
				magickImage.Transpose();
			}
			if (orient != null && orient.FlipU)
			{
				magickImage.Flop();
			}
			if (orient != null && orient.FlipV)
			{
				magickImage.Flip();
			}
			if (magickImage.Width != w || magickImage.Height != h)
			{
				magickImage.Resize(new MagickGeometry((uint)w, (uint)h)
				{
					IgnoreAspectRatio = true
				});
			}
			if (!clear)
			{
				magickImage.Alpha(AlphaOption.Opaque);
			}
			return Bgra8(magickImage);
		}
	}

	internal static (int cols, int rows) TileGrid(int tile, int w, int h, double iw, double ih)
	{
		int num = Math.Clamp(tile, 1, 32);
		return (cols: num, rows: Math.Max(1, (int)Math.Round((double)h / ((double)w / (double)num * (ih / Math.Max(1.0, iw))), MidpointRounding.AwayFromZero)));
	}

	internal static void PictureOver(byte[] px, int w, int x0, int y0, int x1, int y1, MagickImage src, ArenaTexEdit e, double aspect)
	{
		int num = x1 - x0;
		int num2 = y1 - y0;
		int num3 = 0;
		int num4 = 0;
		int num5 = num;
		int num6 = num2;
		int? tile = e.Tile;
		byte[] array;
		if (tile.HasValue && tile.GetValueOrDefault() > 0)
		{
			MagickImage magickImage;
			lock (src)
			{
				magickImage = (MagickImage)src.Clone();
			}
			using (magickImage)
			{
				magickImage.AutoOrient();
				var (num7, num8) = TileGrid(e.Tile.Value, num, num2, magickImage.Width, magickImage.Height);
				using MagickImage magickImage2 = new MagickImage(MagickColors.Transparent, (uint)num, (uint)num2);
				Dictionary<(int, int), MagickImage> dictionary = new Dictionary<(int, int), MagickImage>();
				try
				{
					for (int i = 0; i < num8; i++)
					{
						for (int j = 0; j < num7; j++)
						{
							int num9 = R((double)j * (double)num / (double)num7);
							int num10 = R((double)(j + 1) * (double)num / (double)num7);
							int num11 = R((double)i * (double)num2 / (double)num8);
							int num12 = R((double)(i + 1) * (double)num2 / (double)num8);
							if (num10 > num9 && num12 > num11)
							{
								if (!dictionary.TryGetValue((num10 - num9, num12 - num11), out var value))
								{
									value = (MagickImage)magickImage.Clone();
									value.Resize(new MagickGeometry((uint)(num10 - num9), (uint)(num12 - num11))
									{
										IgnoreAspectRatio = true
									});
									dictionary[(num10 - num9, num12 - num11)] = value;
								}
								magickImage2.Composite(value, num9, num11, CompositeOperator.Over);
							}
						}
					}
				}
				finally
				{
					foreach (MagickImage value2 in dictionary.Values)
					{
						value2.Dispose();
					}
				}
				array = Bgra8(magickImage2);
			}
		}
		else
		{
			double num13 = Math.Clamp(e.Scale ?? 1.0, 0.05, 1.0);
			num5 = Math.Max(1, (int)Math.Round((double)num * num13));
			num6 = Math.Max(1, (int)Math.Round((double)num2 * num13));
			num3 = (int)Math.Round((double)(num - num5) / 2.0);
			num4 = (int)Math.Round((double)(num2 - num6) / 2.0);
			array = FitImage(src, num5, num6, e.Fit ?? "cover", aspect, e.Orient, e.Over == true);
		}
		bool valueOrDefault = e.Over == true;
		for (int k = 0; k < num6; k++)
		{
			int num14 = (y0 + num4 + k) * w + x0 + num3;
			for (int l = 0; l < num5; l++)
			{
				int num15 = (k * num5 + l) * 4;
				int num16 = (num14 + l) * 4;
				int num17 = array[num15 + 3];
				if (!valueOrDefault)
				{
					tile = e.Tile;
					if (tile.HasValue && tile.GetValueOrDefault() > 0)
					{
						px[num16] = (byte)(array[num15] * num17 / 255);
						px[num16 + 1] = (byte)(array[num15 + 1] * num17 / 255);
						px[num16 + 2] = (byte)(array[num15 + 2] * num17 / 255);
						px[num16 + 3] = byte.MaxValue;
						continue;
					}
				}
				if (num17 != 0)
				{
					int num18 = px[num16 + 3];
					int num19 = 255 - num17;
					px[num16] = (byte)((array[num15] * num17 + px[num16] * num19) / 255);
					px[num16 + 1] = (byte)((array[num15 + 1] * num17 + px[num16 + 1] * num19) / 255);
					px[num16 + 2] = (byte)((array[num15 + 2] * num17 + px[num16 + 2] * num19) / 255);
					px[num16 + 3] = (byte)(num17 + num18 * num19 / 255);
				}
			}
		}
		static int R(double v)
		{
			return (int)Math.Round(v, MidpointRounding.AwayFromZero);
		}
	}

	internal static byte[] Upscale(byte[] bgra, int w, int h, int s)
	{
		using MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(bgra, new PixelReadSettings((uint)w, (uint)h, StorageType.Char, PixelMapping.BGRA));
		magickImage.Resize(new MagickGeometry((uint)(w * s), (uint)(h * s))
		{
			IgnoreAspectRatio = true
		});
		return Bgra8(magickImage);
	}

	private static byte[] Bgra8(MagickImage img)
	{
		using IPixelCollection<ushort> pixelCollection = img.GetPixels();
		return pixelCollection.ToByteArray(PixelMapping.BGRA) ?? throw new InvalidDataException("пиксели не прочитаны");
	}

	internal static void Encode(Texture tex, byte[] bgra, int w, int h, bool forceDxt = false, bool? dxt1 = null, bool best = false, bool keepHue = false)
	{
		bool flag = !forceDxt;
		if (flag)
		{
			TextureFormat format = tex.Format;
			bool flag2 = ((format == TextureFormat.D3DFMT_A8R8G8B8 || format == TextureFormat.D3DFMT_A8B8G8R8) ? true : false);
			flag = flag2;
		}
		if (flag && w == tex.Width && h == tex.Height)
		{
			bool flag3 = tex.Format == TextureFormat.D3DFMT_A8B8G8R8;
			int num = Math.Max(1, (int)tex.Levels);
			using MemoryStream memoryStream = new MemoryStream();
			byte[] array = bgra;
			int num2 = w;
			int num3 = h;
			for (int i = 0; i < num; i++)
			{
				byte[] array2 = new byte[num2 * num3 * 4];
				for (int j = 0; j < array2.Length; j += 4)
				{
					if (flag3)
					{
						array2[j] = array[j + 2];
						array2[j + 1] = array[j + 1];
						array2[j + 2] = array[j];
						array2[j + 3] = array[j + 3];
					}
					else
					{
						array2[j] = array[j];
						array2[j + 1] = array[j + 1];
						array2[j + 2] = array[j + 2];
						array2[j + 3] = array[j + 3];
					}
				}
				memoryStream.Write(array2);
				if (i + 1 < num)
				{
					(array, num2, num3) = Half(array, num2, num3);
				}
			}
			tex.Data = new TextureData
			{
				FullData = memoryStream.ToArray()
			};
			tex.Stride = (ushort)(w * 4);
			return;
		}
		bool isDxt1 = dxt1 ?? (tex.Format == TextureFormat.D3DFMT_DXT1);
		(byte, byte, byte)? tuple2 = SolidRgb(bgra);
		if (tuple2.HasValue)
		{
			(byte, byte, byte) valueOrDefault = tuple2.GetValueOrDefault();
			ApplyDds(tex, SolidDds(MagickDds(bgra, w, h, isDxt1, cluster: false, MipCount(w, h) - 1), valueOrDefault, isDxt1));
			return;
		}
		if (best && (long)w * (long)h > 1048576 && w % 4 == 0 && h % 4 == 0)
		{
			ApplyDds(tex, CachedDds(bgra, w, h, $"best{(isDxt1 ? 1 : 5)}", () => DdsStrips(bgra, w, h, isDxt1)));
			return;
		}
		bool flag4 = best || w * h <= 262144;
		DeferMips deferMips = DeferMips.For(tex);
		if (deferMips != null && (long)w * (long)h >= 1048576 && (w & (w - 1)) == 0 && (h & (h - 1)) == 0)
		{
			ApplyDds(tex, Hue(MagickDds(bgra, w, h, isDxt1, flag4, 0)));
			deferMips.Pending = ((byte[])bgra.Clone(), w, h, isDxt1, flag4, keepHue, tex.Data);
		}
		else
		{
			ApplyDds(tex, Hue(MagickDds(bgra, w, h, isDxt1, flag4, MipCount(w, h) - 1)));
		}
		byte[] Hue(byte[] dds)
		{
			if (!keepHue)
			{
				return dds;
			}
			return HueBlocks(dds, bgra, w, h, isDxt1);
		}
	}

	private static byte[] MagickDds(byte[] bgra, int w, int h, bool dxt1, bool cluster, int mipmaps)
	{
		if (!NativeCodecs.Textures)
		{
			return CachedDds(bgra, w, h, $"magick{(dxt1 ? 1 : 5)}c{(cluster ? 1 : 0)}m{mipmaps}", () =>
			{
				using MagickImage magickImage = new MagickImage();
				magickImage.ReadPixels(bgra, new PixelReadSettings((uint)w, (uint)h, StorageType.Char, PixelMapping.BGRA));
				magickImage.Settings.SetDefine(MagickFormat.Dds, "compression", dxt1 ? "dxt1" : "dxt5");
				magickImage.Settings.SetDefine(MagickFormat.Dds, "mipmaps", mipmaps.ToString(CultureInfo.InvariantCulture));
				if (cluster)
				{
					magickImage.Settings.SetDefine(MagickFormat.Dds, "cluster-fit", "true");
				}
				if (dxt1)
				{
					magickImage.Alpha(AlphaOption.Off);
				}
				byte[] array = MagickDdsStrips.TryEncode(magickImage, dxt1, cluster, mipmaps);
				if (array != null)
				{
					return array;
				}
				magickImage.Format = MagickFormat.Dds;
				return magickImage.ToByteArray();
			});
		}
		return NativeDds(bgra, w, h, dxt1, mipmaps);
	}

	private static byte[] NativeDds(byte[] bgra, int w, int h, bool dxt1, int mipmaps)
	{
		bool flag = dxt1 || !HasAnyAlpha(bgra, w * h);
		int mips = (((w & (w - 1)) != 0 || (h & (h - 1)) != 0) ? 1 : (mipmaps + 1));
		return DdsFile.TryEncode(bgra, w, h, flag ? BcFormat.Bc1 : BcFormat.Bc3, mips, BcQuality.Best) ?? throw new InvalidOperationException("mg_native недоступна");
	}

	private static bool HasAnyAlpha(byte[] bgra, int pixels)
	{
		for (int i = 3; i < pixels * 4; i += 4)
		{
			if (bgra[i] != byte.MaxValue)
			{
				return true;
			}
		}
		return false;
	}

	private static byte[] CachedDds(byte[] bgra, int w, int h, string how, Func<byte[]> encode)
	{
		if ((long)w * (long)h < 1048576)
		{
			return encode();
		}
		string key = DdsCache.Key(bgra.AsSpan(0, Math.Min(bgra.Length, w * h * 4)), w, h, how);
		byte[] array = DdsCache.Get(key);
		if (array != null)
		{
			return array;
		}
		byte[] array2 = encode();
		DdsCache.Put(key, array2);
		return array2;
	}

	private static void ApplyDds(Texture tex, byte[] dds)
	{
		Texture texture = DDSIO.GetTexture(dds);
		byte[] array = texture?.Data?.FullData;
		if (array == null || array.Length <= 0)
		{
			throw new InvalidDataException("пустая текстура после кодирования");
		}
		tex.Width = texture.Width;
		tex.Height = texture.Height;
		tex.Depth = texture.Depth;
		tex.Stride = texture.Stride;
		tex.Format = texture.Format;
		tex.Levels = texture.Levels;
		tex.Data = texture.Data;
	}

	internal static (byte[] px, int w, int h) Half(byte[] px, int w, int h)
	{
		int num = Math.Max(1, w / 2);
		int num2 = Math.Max(1, h / 2);
		byte[] array = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				for (int k = 0; k < 4; k++)
				{
					int num3 = Math.Min(w - 1, j * 2);
					int num4 = Math.Min(w - 1, j * 2 + 1);
					int num5 = Math.Min(h - 1, i * 2);
					int num6 = Math.Min(h - 1, i * 2 + 1);
					int num7 = px[(num5 * w + num3) * 4 + k] + px[(num5 * w + num4) * 4 + k] + px[(num6 * w + num3) * 4 + k] + px[(num6 * w + num4) * 4 + k];
					array[(i * num + j) * 4 + k] = (byte)((num7 + 2) / 4);
				}
			}
		}
		return (px: array, w: num, h: num2);
	}

	private static int MipCount(int w, int h)
	{
		int num = 1;
		int num2 = Math.Max(w, h);
		while (num2 > 4)
		{
			num2 >>= 1;
			num++;
		}
		return num;
	}

	internal static byte[] DdsStrips(byte[] bgra, int w, int h, bool dxt1)
	{
		int num = MipCount(w, h);
		if (NativeCodecs.Textures)
		{
			return DdsFile.TryEncode(bgra, w, h, dxt1 ? BcFormat.Bc1 : BcFormat.Bc3, num, BcQuality.Best) ?? throw new InvalidOperationException("mg_native недоступна");
		}
		List<(byte[] px, int w, int h)> lv = new List<(byte[], int, int)> { (bgra, w, h) };
		for (int i = 1; i < num; i++)
		{
			List<(byte[] px, int w, int h)> list = lv;
			(byte[], int, int) tuple = list[list.Count - 1];
			lv.Add(Half(tuple.Item1, tuple.Item2, tuple.Item3));
		}
		List<(int l, int y, int rows)> jobs = new List<(int, int, int)>();
		for (int j = 0; j < num; j++)
		{
			int item = lv[j].h;
			if (item >= 512 && item % 4 == 0)
			{
				for (int k = 0; k < item; k += 256)
				{
					jobs.Add((j, k, Math.Min(256, item - k)));
				}
			}
			else
			{
				jobs.Add((j, 0, item));
			}
		}
		byte[][] parts = new byte[jobs.Count][];
		Parallel.For(0, jobs.Count, new ParallelOptions
		{
			MaxDegreeOfParallelism = Workers
		}, (int num5) =>
		{
			(int l, int y, int rows) tuple2 = jobs[num5];
			int item2 = tuple2.l;
			int item3 = tuple2.y;
			int item4 = tuple2.rows;
			(byte[] px, int w, int h) tuple3 = lv[item2];
			byte[] item5 = tuple3.px;
			int item6 = tuple3.w;
			byte[] array2 = new byte[item6 * item4 * 4];
			Buffer.BlockCopy(item5, item3 * item6 * 4, array2, 0, array2.Length);
			using MagickImage magickImage = new MagickImage();
			magickImage.ReadPixels(array2, new PixelReadSettings((uint)item6, (uint)item4, StorageType.Char, PixelMapping.BGRA));
			magickImage.Settings.SetDefine(MagickFormat.Dds, "compression", dxt1 ? "dxt1" : "dxt5");
			magickImage.Settings.SetDefine(MagickFormat.Dds, "mipmaps", "0");
			magickImage.Settings.SetDefine(MagickFormat.Dds, "cluster-fit", "true");
			if (dxt1)
			{
				magickImage.Alpha(AlphaOption.Off);
			}
			magickImage.Format = MagickFormat.Dds;
			byte[] array3 = magickImage.ToByteArray();
			int num6 = (item6 + 3) / 4 * ((item4 + 3) / 4) * (dxt1 ? 8 : 16);
			if (array3.Length < 128 + num6)
			{
				throw new InvalidDataException($"DDS полосы {item6}x{item4}: {array3.Length} байт");
			}
			parts[num5] = array3.AsSpan(128, num6).ToArray();
		});
		using MemoryStream memoryStream = new MemoryStream();
		using (BinaryWriter binaryWriter = new BinaryWriter(memoryStream, Encoding.ASCII, leaveOpen: true))
		{
			binaryWriter.Write(542327876u);
			binaryWriter.Write(124u);
			binaryWriter.Write(659463u);
			binaryWriter.Write((uint)h);
			binaryWriter.Write((uint)w);
			binaryWriter.Write((uint)((w + 3) / 4 * ((h + 3) / 4) * (dxt1 ? 8 : 16)));
			binaryWriter.Write(0u);
			binaryWriter.Write((uint)num);
			for (int num2 = 0; num2 < 11; num2++)
			{
				binaryWriter.Write(0u);
			}
			binaryWriter.Write(32u);
			binaryWriter.Write(4u);
			binaryWriter.Write(dxt1 ? 827611204u : 894720068u);
			for (int num3 = 0; num3 < 5; num3++)
			{
				binaryWriter.Write(0u);
			}
			binaryWriter.Write(4198408u);
			binaryWriter.Write(0u);
			binaryWriter.Write(0u);
			binaryWriter.Write(0u);
			binaryWriter.Write(0u);
			byte[][] array = parts;
			foreach (byte[] buffer in array)
			{
				binaryWriter.Write(buffer);
			}
		}
		return memoryStream.ToArray();
	}

	private static void BuildVideoClips(ArenaBase b, Dictionary<string, List<VideoUse>> uses, string outDir, Report rep, List<ArenaClone> clones, YtypDocs ytyps)
	{
		Dictionary<string, string> dictionary = clones.ToDictionary((ArenaClone c) => c.Name, (ArenaClone c) => c.Src, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, List<(uint, string)>> dictionary2 = new Dictionary<string, List<(uint, string)>>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, YtypFile> dictionary3 = new Dictionary<string, YtypFile>(StringComparer.OrdinalIgnoreCase);
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_ycd_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			foreach (var (text3, list2) in uses)
			{
				uint num = JenkHash.GenHash(text3);
				bool flag = dictionary.TryGetValue(text3, out var value);
				if (!b.Archetypes.TryGetValue(flag ? JenkHash.GenHash(value.ToLowerInvariant()) : num, out Archetype value2))
				{
					rep.Warnings.Add(text3 + ": нет архетипа - видео не встанет");
					continue;
				}
				uint dict = ((!flag) ? value2._BaseArchetypeDef.clipDictionary.Hash : 0u);
				string text4 = ((dict == 0) ? null : b.Files.Keys.FirstOrDefault((string f) => f.EndsWith(".ycd", StringComparison.OrdinalIgnoreCase) && JenkHash.GenHash(Path.GetFileNameWithoutExtension(f).ToLowerInvariant()) == dict));
				XmlDocument xmlDocument;
				string text5;
				if (text4 != null)
				{
					byte[] array = b.Read(text4);
					if (array != null)
					{
						YcdFile ycdFile = new YcdFile();
						RpfFile.LoadResourceFile(ycdFile, array, 46u);
						xmlDocument = new XmlDocument();
						xmlDocument.LoadXml(YcdXml.GetXml(ycdFile));
						text5 = text4;
						goto IL_0241;
					}
				}
				xmlDocument = new XmlDocument();
				xmlDocument.LoadXml("<?xml version=\"1.0\" encoding=\"UTF-8\"?><ClipDictionary><Clips /><Animations /></ClipDictionary>");
				text5 = text3 + ".ycd";
				string text6 = value2.Ytyp?.RpfFileEntry?.Name;
				if (text6 == null)
				{
					rep.Warnings.Add(text3 + ": не найден ytyp - видео не встанет");
					continue;
				}
				if (!dictionary2.TryGetValue(text6, out var value3))
				{
					value3 = (dictionary2[text6] = new List<(uint, string)>());
					dictionary3[text6] = value2.Ytyp;
				}
				value3.Add((num, text3));
				goto IL_0241;
				IL_0241:
				foreach (VideoUse item in list2)
				{
					AddUvClip(xmlDocument, text3, item);
				}
				List<int> list4 = (Options.AnimScreens ? (from u in list2
					where u.NeedsAnim
					select u.Shader).Distinct().ToList() : new List<int>());
				if (list4.Count > 0)
				{
					string text7 = text3 + ".ydr";
					string path = Path.Combine(outDir, text7);
					byte[] array2 = (File.Exists(path) ? File.ReadAllBytes(path) : b.Read(flag ? (value + ".ydr") : text7));
					if (array2 == null)
					{
						rep.Warnings.Add(text3 + ": модель экрана не прочитана - видео не встанет");
						continue;
					}
					File.WriteAllBytes(path, AnimScreenShaders(array2, list4));
					if (!rep.Files.Contains(text7, StringComparer.OrdinalIgnoreCase))
					{
						rep.Files.Add(text7);
					}
				}
				byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ycd, text);
				if (data == null || data.Length == 0)
				{
					rep.Warnings.Add(text3 + ": не собрался клип");
					continue;
				}
				File.WriteAllBytes(Path.Combine(outDir, text5), data);
				if (!rep.Files.Contains(text5, StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(text5);
				}
				rep.VideoClips += list2.Count;
			}
			YtypVideoArchetypes(dictionary2, dictionary3, ytyps, rep);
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

	private static bool VideoPlayable(ArenaBase b, string arch, Dictionary<string, string> cloneOf)
	{
		bool flag = cloneOf.TryGetValue(arch, out string value);
		if (!b.Archetypes.TryGetValue(JenkHash.GenHash((flag ? value : arch).ToLowerInvariant()), out Archetype value2))
		{
			return false;
		}
		uint dict = ((!flag) ? value2._BaseArchetypeDef.clipDictionary.Hash : 0u);
		if (dict != 0 && b.Files.Keys.Any((string f) => f.EndsWith(".ycd", StringComparison.OrdinalIgnoreCase) && JenkHash.GenHash(Path.GetFileNameWithoutExtension(f).ToLowerInvariant()) == dict))
		{
			return true;
		}
		return value2.Ytyp?.RpfFileEntry?.Name != null;
	}

	private static Dictionary<string, List<VideoUse>> VideoUses(ArenaBase b, Dictionary<string, ArenaTexEdit> videos, HashSet<string> hidden, List<ArenaClone> clones, Report rep)
	{
		Dictionary<string, List<VideoUse>> dictionary = new Dictionary<string, List<VideoUse>>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> dictionary2 = clones.ToDictionary((ArenaClone c) => c.Name, (ArenaClone c) => c.Src, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, byte[]> dictionary3 = b.Read(b.Files.Keys.Where((string f) => f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase)));
		foreach (ArenaClone clone in clones)
		{
			if (dictionary3.TryGetValue(clone.Src + ".ydr", out var value))
			{
				dictionary3[clone.Name + ".ydr"] = value;
			}
		}
		foreach (KeyValuePair<string, byte[]> item in dictionary3)
		{
			string text = Path.GetFileNameWithoutExtension(item.Key).ToLowerInvariant();
			if (hidden.Contains(text))
			{
				continue;
			}
			string text2 = (dictionary2.ContainsKey(text) ? ("@" + text) : "");
			YdrFile ydrFile;
			try
			{
				ydrFile = new YdrFile();
				ydrFile.Load(item.Value);
			}
			catch
			{
				continue;
			}
			Drawable drawable = ydrFile.Drawable;
			if (drawable == null)
			{
				continue;
			}
			ShaderFX[] array = drawable.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
			List<DrawableGeometry> source = SceneGeometries(drawable);
			int si;
			for (si = 0; si < array.Length; si++)
			{
				string text3 = ArenaSceneExporter.ShaderParams(array[si]).Tex("DiffuseSampler");
				if (text3 == null || !videos.TryGetValue(text3 + text2, out ArenaTexEdit value2))
				{
					continue;
				}
				double num = double.MaxValue;
				double num2 = double.MaxValue;
				double num3 = double.MinValue;
				double num4 = double.MinValue;
				foreach (DrawableGeometry item2 in source.Where((DrawableGeometry g) => g.ShaderID == si))
				{
					VertexData vertexData = item2.VertexData;
					if (((vertexData.Info.Flags >> 6) & 1) == 0)
					{
						continue;
					}
					VertexComponentType componentType = vertexData.Info.GetComponentType(6);
					float num6;
					float num7;
					for (int num5 = 0; num5 < vertexData.VertexCount; num = Math.Min(num, num6), num2 = Math.Min(num2, num7), num3 = Math.Max(num3, num6), num4 = Math.Max(num4, num7), num5++)
					{
						switch (componentType)
						{
						case VertexComponentType.Float2:
						{
							SharpDX.Vector2 vector = vertexData.GetVector2(num5, 6);
							num6 = vector.X;
							num7 = vector.Y;
							continue;
						}
						case VertexComponentType.Half2:
						{
							Half2 half = vertexData.GetHalf2(num5, 6);
							num6 = half.X;
							num7 = half.Y;
							continue;
						}
						}
						break;
					}
				}
				double[] rect = value2.Rect;
				if (rect != null && rect.Length == 4 && rect[2] > rect[0] && rect[3] > rect[1])
				{
					double num8 = Math.Max(1E-06, rect[2] - rect[0]);
					double num9 = Math.Max(1E-06, rect[3] - rect[1]);
					if (num < rect[0] - 0.05 * num8 || num3 > rect[2] + 0.05 * num8 || num2 < rect[1] - 0.05 * num9 || num4 > rect[3] + 0.05 * num9)
					{
						rep.Warnings.Add(FormattableString.Invariant($"{text}#{si}: развёртка {num:0.###}..{num3:0.###} x {num2:0.###}..{num4:0.###} шире рамки видео {rect[0]:0.###}..{rect[2]:0.###} x {rect[1]:0.###}..{rect[3]:0.###}"));
					}
					num = rect[0];
					num2 = rect[1];
					num3 = rect[2];
					num4 = rect[3];
				}
				if (num3 - num < 1E-06 || num4 - num2 < 1E-06)
				{
					rep.Warnings.Add(text + ": у экрана нет развёртки - видео не встанет");
					continue;
				}
				if (!dictionary.TryGetValue(text, out var value3))
				{
					value3 = (dictionary[text] = new List<VideoUse>());
				}
				bool needsAnim = !ArenaSceneExporter.ShaderParams(array[si]).Map.ContainsKey("globalAnimUV0");
				value3.Add(new VideoUse(si, value2, num, num2, num3, num4, needsAnim));
			}
		}
		return dictionary;
	}

	private static void YtypVideoArchetypes(Dictionary<string, List<(uint arch, string name)>> ytypEdits, Dictionary<string, YtypFile> ytypSrc, YtypDocs ytyps, Report rep)
	{
		foreach (var (text2, source) in ytypEdits)
		{
			XmlDocument xmlDocument = ytyps.Edit(ytypSrc[text2]);
			int num = 0;
			foreach (XmlElement item in xmlDocument.SelectNodes("//archetypes/Item"))
			{
				uint h = MetaHashOf(item.SelectSingleNode("name")?.InnerText);
				(uint, string) tuple = source.FirstOrDefault(((uint arch, string name) x) => x.arch == h);
				if (tuple.Item2 != null)
				{
					if (item.SelectSingleNode("flags") is XmlElement xmlElement2 && uint.TryParse(xmlElement2.GetAttribute("value"), out var result))
					{
						xmlElement2.SetAttribute("value", (result | 0x400 | 0x80000).ToString(CultureInfo.InvariantCulture));
					}
					((item.SelectSingleNode("clipDictionary") as XmlElement) ?? ((XmlElement)item.AppendChild(xmlDocument.CreateElement("clipDictionary")))).InnerText = tuple.Item2;
					if (item.SelectSingleNode("lodDist") is XmlElement xmlElement3 && float.TryParse(xmlElement3.GetAttribute("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result2) && result2 < 200f)
					{
						xmlElement3.SetAttribute("value", "200");
					}
					if (item.SelectSingleNode("hdTextureDist") is XmlElement xmlElement4 && float.TryParse(xmlElement4.GetAttribute("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result3) && result3 < 100f)
					{
						xmlElement4.SetAttribute("value", "100");
					}
					num++;
				}
			}
			if (num == 0)
			{
				rep.Warnings.Add(text2 + ": архетипы видео не найдены");
			}
		}
	}

	private static Dictionary<string, string> TxdParents(ArenaBase b)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		byte[] array = b.Read("gtxd.meta");
		if (array == null)
		{
			return dictionary;
		}
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(Encoding.UTF8.GetString(array).TrimStart('\ufeff'));
			foreach (XmlElement item in (from x in xmlDocument.GetElementsByTagName("*").OfType<XmlElement>()
				where Is(x, "item") && Is(x.ParentNode, "txdRelationships")
				select x).ToList())
			{
				string text = Kid(item, "child");
				string value = Kid(item, "parent");
				if (!string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(value))
				{
					dictionary[text] = value;
				}
			}
		}
		catch
		{
		}
		return dictionary;
		static bool Is(XmlNode? n, string name)
		{
			return n?.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase) ?? false;
		}
		static string? Kid(XmlElement e, string name)
		{
			return e.ChildNodes.OfType<XmlElement>().FirstOrDefault((XmlElement x) => Is(x, name))?.InnerText.Trim();
		}
	}

	private static Dictionary<string, string> MergeTxdChains(ArenaBase b, string outDir, Report rep, Dictionary<uint, string>? archSwap = null)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = rep.Files.Where((string f) => f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (hashSet.Count == 0)
		{
			return dictionary;
		}
		Dictionary<string, string> parents = TxdParents(b);
		HashSet<uint> used = (from a in b.Archetypes.Values
			select a._BaseArchetypeDef.textureDictionary.Hash into h
			where h != 0
			select h).ToHashSet();
		List<string?> source = b.Files.Keys.Where((string f) => f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileNameWithoutExtension).ToList();
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in source.Where((string n) => used.Contains(JenkHash.GenHash(n.ToLowerInvariant()))))
		{
			List<string> list = Chain(item);
			if (!list.Any(hashSet.Contains))
			{
				continue;
			}
			hashSet2.UnionWith(list);
			List<Texture> list2 = new List<Texture>();
			HashSet<string> hashSet3 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (string item2 in list)
			{
				string text = item2 + ".ytd";
				string path = Path.Combine(outDir, text);
				byte[] array = (File.Exists(path) ? File.ReadAllBytes(path) : b.Read(text));
				if (array == null)
				{
					rep.Warnings.Add("словарь " + item2 + ": не прочитан");
					continue;
				}
				YtdFile ytdFile = new YtdFile();
				ytdFile.Load(array);
				Texture[] array2 = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
				foreach (Texture texture in array2)
				{
					if (texture != null && texture.Name != null && hashSet3.Add(texture.Name))
					{
						list2.Add(texture);
					}
				}
			}
			if (list2.Count != 0)
			{
				string text2 = "miami_" + item.ToLowerInvariant();
				TextureDictionary textureDictionary = new TextureDictionary();
				textureDictionary.BuildFromTextureList(list2);
				byte[] bytes = new YtdFile
				{
					TextureDict = textureDictionary
				}.Save();
				if (archSwap == null || OversizedResourceShrinker.PayloadSizeFromHeader(bytes) <= 100663296 || SplitTxdChain(b, item, list2, text2, outDir, rep, archSwap) == 0)
				{
					File.WriteAllBytes(Path.Combine(outDir, text2 + ".ytd"), bytes);
					rep.Files.Add(text2 + ".ytd");
				}
				dictionary[item] = text2;
			}
		}
		if (dictionary.Count > 0)
		{
			foreach (string item3 in hashSet.Where(hashSet2.Contains))
			{
				string file = item3 + ".ytd";
				try
				{
					File.Delete(Path.Combine(outDir, file));
				}
				catch
				{
				}
				rep.Files.RemoveAll((string f) => f.Equals(file, StringComparison.OrdinalIgnoreCase));
			}
		}
		return dictionary;
		List<string> Chain(string t)
		{
			List<string> list3 = new List<string>();
			string text3 = t;
			while (text3 != null && !list3.Contains(text3, StringComparer.OrdinalIgnoreCase) && list3.Count < 8)
			{
				list3.Add(text3);
				text3 = (parents.TryGetValue(text3, out string value) ? value : null);
			}
			return list3;
		}
	}

	private static int SplitTxdChain(ArenaBase b, string t, List<Texture> all, string newName, string outDir, Report rep, Dictionary<uint, string> archSwap)
	{
		Dictionary<string, Texture> byName = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);
		foreach (Texture item in all)
		{
			byName.TryAdd(item.Name, item);
		}
		uint th = JenkHash.GenHash(t.ToLowerInvariant());
		List<(uint, HashSet<string>, long)> list = new List<(uint, HashSet<string>, long)>();
		foreach (Archetype item2 in b.Archetypes.Values.Where((Archetype a) => a._BaseArchetypeDef.textureDictionary.Hash == th))
		{
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			string text = b.NameOf(item2._BaseArchetypeDef.assetName.Hash);
			if (string.IsNullOrEmpty(text) || text.StartsWith("0x", StringComparison.Ordinal))
			{
				text = item2.Name;
			}
			string text2;
			if (b.Has(text + ".ydr"))
			{
				text2 = text + ".ydr";
			}
			else
			{
				text2 = (b.Has(text + ".yft") ? (text + ".yft") : null);
			}
			if (text2 != null)
			{
				byte[] array = b.Read(text2);
				if (array != null)
				{
					ModelLook modelLook = ModelLook.Of(text2, array);
					if (modelLook != null)
					{
						foreach (string use in modelLook.Uses)
						{
							if (byName.ContainsKey(use) && !modelLook.Own.Contains(use))
							{
								hashSet.Add(use);
							}
						}
					}
				}
			}
			list.Add((item2._BaseArchetypeDef.name.Hash, hashSet, ((IEnumerable<string>)hashSet).Sum((Func<string, long>)Size)));
		}
		if (list.Count == 0)
		{
			return 0;
		}
		long num = 100663296L;
		for (double num2 = (double)num * 0.6; num2 > (double)num * 0.05; num2 *= 0.8)
		{
			List<(HashSet<string> tex, long size, List<uint> archs)> bins = new List<(HashSet<string>, long, List<uint>)>();
			foreach (var item3 in list.OrderByDescending(((uint hash, HashSet<string> need, long size) x) => x.size))
			{
				int num3 = -1;
				long num4 = long.MaxValue;
				int i;
				for (i = 0; i < bins.Count; i++)
				{
					long num5 = item3.Item2.Where((string n) => !bins[i].tex.Contains(n)).Sum((Func<string, long>)Size);
					if ((double)(bins[i].size + num5) <= num2 && num5 < num4)
					{
						num3 = i;
						num4 = num5;
					}
				}
				if (num3 < 0)
				{
					bins.Add((new HashSet<string>(StringComparer.OrdinalIgnoreCase), 0L, new List<uint>()));
					num3 = bins.Count - 1;
					num4 = ((IEnumerable<string>)item3.Item2).Sum((Func<string, long>)Size);
				}
				(HashSet<string>, long, List<uint>) tuple = bins[num3];
				tuple.Item1.UnionWith(item3.Item2);
				tuple.Item3.Add(item3.Item1);
				bins[num3] = (tuple.Item1, tuple.Item2 + num4, tuple.Item3);
			}
			List<byte[]> list2 = new List<byte[]>();
			foreach (var bin in bins)
			{
				TextureDictionary textureDictionary = new TextureDictionary();
				textureDictionary.BuildFromTextureList(all.Where((Texture x) => bin.tex.Contains(x.Name)).ToList());
				byte[] array2 = new YtdFile
				{
					TextureDict = textureDictionary
				}.Save();
				if (OversizedResourceShrinker.PayloadSizeFromHeader(array2) > num)
				{
					list2 = null;
					break;
				}
				list2.Add(array2);
			}
			if (list2 != null)
			{
				for (int num6 = 0; num6 < bins.Count; num6++)
				{
					string text3 = ((num6 == 0) ? newName : $"{newName}_{num6 + 1}");
					File.WriteAllBytes(Path.Combine(outDir, text3 + ".ytd"), list2[num6]);
					rep.Files.Add(text3 + ".ytd");
					if (num6 <= 0)
					{
						continue;
					}
					foreach (uint item4 in bins[num6].archs)
					{
						archSwap[item4] = text3;
					}
				}
				rep.Warnings.Add($"{newName}: цепочка словарей больше потолка {num / 1048576} МБ - разложена по моделям на {bins.Count} словаря");
				return bins.Count;
			}
		}
		return 0;
		long Size(string n)
		{
			Texture value;
			return byName.TryGetValue(n, out value) ? (value.Data?.FullData?.Length).GetValueOrDefault() : 0;
		}
	}

	private static void RetargetTxds(ArenaBase b, YtypDocs ytyps, Dictionary<string, string> swap, Report rep, Dictionary<uint, string>? archSwap = null)
	{
		Dictionary<uint, string> byHash = swap.ToDictionary((KeyValuePair<string, string> kv) => JenkHash.GenHash(kv.Key.ToLowerInvariant()), (KeyValuePair<string, string> kv) => kv.Value);
		foreach (YtypFile item in (from a in b.Archetypes.Values
			where a.Ytyp != null && byHash.ContainsKey(a._BaseArchetypeDef.textureDictionary.Hash)
			select a.Ytyp).Distinct())
		{
			ytyps.Edit(item);
		}
		int num = 0;
		foreach (XmlDocument item2 in ytyps.Documents())
		{
			foreach (XmlElement item3 in item2.SelectNodes("//archetypes/Item"))
			{
				if (!(item3.SelectSingleNode("textureDictionary") is XmlElement xmlElement2) || !byHash.TryGetValue(MetaHashOf(xmlElement2.InnerText), out var value))
				{
					continue;
				}
				if (archSwap != null && archSwap.Count > 0 && item3.SelectSingleNode("name") is XmlElement xmlElement3)
				{
					uint key = MetaHashOf(xmlElement3.InnerText);
					if (archSwap.TryGetValue(key, out string value2) || (ytyps.CloneOf.TryGetValue(key, out var value3) && archSwap.TryGetValue(value3, out value2)) || (ytyps.TxdSourceOf.TryGetValue(key, out value3) && archSwap.TryGetValue(value3, out value2)))
					{
						value = value2;
					}
				}
				xmlElement2.InnerText = value.ToLowerInvariant();
				num++;
			}
		}
		if (num == 0)
		{
			rep.Warnings.Add("свои словари текстур: архетипы не найдены");
		}
	}

	private static uint MetaHashOf(string? text)
	{
		string text2 = text?.Trim() ?? "";
		if (text2.Length == 0)
		{
			return 0u;
		}
		if (!text2.StartsWith("hash_", StringComparison.OrdinalIgnoreCase))
		{
			return JenkHash.GenHash(text2.ToLowerInvariant());
		}
		string text3 = text2;
		return Convert.ToUInt32(text3.Substring(5, text3.Length - 5), 16);
	}

	private static XmlElement? FindArchetype(XmlDocument doc, uint hash)
	{
		return doc.SelectNodes("//archetypes/Item").Cast<XmlElement>().FirstOrDefault((XmlElement it) => MetaHashOf(it.SelectSingleNode("name")?.InnerText) == hash);
	}

	private static global::System.Numerics.Vector3? ReadPos(XmlElement en)
	{
		if (!(en.SelectSingleNode("position") is XmlElement xmlElement))
		{
			return null;
		}
		try
		{
			return new global::System.Numerics.Vector3(F(xmlElement.GetAttribute("x")), F(xmlElement.GetAttribute("y")), F(xmlElement.GetAttribute("z")));
		}
		catch
		{
			return null;
		}
		static float F(string s)
		{
			return float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
		}
	}

	private static void NotADoor(XmlElement en)
	{
		if (en.SelectSingleNode("extensions") is XmlElement xmlElement)
		{
			foreach (XmlElement item in xmlElement.SelectNodes("Item[@type='CExtensionDefDoor']").Cast<XmlElement>().ToList())
			{
				xmlElement.RemoveChild(item);
			}
		}
		if (en.ParentNode is XmlElement xmlElement2 && !(xmlElement2.Name != "entities") && xmlElement2.ParentNode is XmlElement xmlElement3 && !(xmlElement3.GetAttribute("type") != "CMloArchetypeDef"))
		{
			int num = xmlElement2.SelectNodes("Item").Cast<XmlElement>().ToList()
				.IndexOf(en);
			if (num >= 0)
			{
				UnclosePortals(xmlElement3, num);
			}
		}
	}

	private static void UnclosePortals(XmlElement mloItem, int idx)
	{
		string value = idx.ToString(CultureInfo.InvariantCulture);
		foreach (XmlElement item in mloItem.SelectNodes("portals/Item").Cast<XmlElement>())
		{
			if (item.SelectSingleNode("attachedObjects") is XmlElement xmlElement && Enumerable.Contains(xmlElement.InnerText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), value) && item.SelectSingleNode("flags") is XmlElement xmlElement2 && uint.TryParse(xmlElement2.GetAttribute("value"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) && (result & 0x40) != 0)
			{
				xmlElement2.SetAttribute("value", (result & 0xFFFFFFBFu).ToString(CultureInfo.InvariantCulture));
			}
		}
	}

	private static HashSet<string> RetargetEntities(ArenaBase b, IEnumerable<string> keys, string target, YtypDocs docs, bool notDoor = false)
	{
		List<(string, string, uint, global::System.Numerics.Vector3)> list = new List<(string, string, uint, global::System.Numerics.Vector3)>();
		foreach (string item2 in keys.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			string[] array = item2.Split('|');
			string[] array2 = ((array.Length == 3) ? array[2].Split(',') : Array.Empty<string>());
			if (array2.Length != 3 || !array2.All((string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var _)))
			{
				continue;
			}
			string text = array[1].Trim();
			uint num;
			if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
			{
				string text2 = text;
				if (uint.TryParse(text2.Substring(2, text2.Length - 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
				{
					num = result;
					goto IL_00d9;
				}
			}
			num = JenkHash.GenHash(text.ToLowerInvariant());
			goto IL_00d9;
			IL_00d9:
			uint item = num;
			list.Add((item2, array[0].Trim(), item, new global::System.Numerics.Vector3(float.Parse(array2[0], CultureInfo.InvariantCulture), float.Parse(array2[1], CultureInfo.InvariantCulture), float.Parse(array2[2], CultureInfo.InvariantCulture))));
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (list.Count == 0)
		{
			return hashSet;
		}
		foreach (IGrouping<string, (string, string, uint, global::System.Numerics.Vector3)> g in list.Where(((string key, string mlo, uint arch, global::System.Numerics.Vector3 pos) w) => !w.mlo.Equals("exterior", StringComparison.OrdinalIgnoreCase)).GroupBy(((string key, string mlo, uint arch, global::System.Numerics.Vector3 pos) w) => w.mlo, StringComparer.OrdinalIgnoreCase))
		{
			ArenaMlo arenaMlo = b.Mlos.FirstOrDefault((ArenaMlo m) => m.Name.Equals(g.Key, StringComparison.OrdinalIgnoreCase));
			uint num2 = JenkHash.GenHash(g.Key.ToLowerInvariant());
			if (arenaMlo == null || !b.Archetypes.TryGetValue(num2, out Archetype value) || value.Ytyp == null)
			{
				continue;
			}
			XmlElement? xmlElement = FindArchetype(docs.Edit(value.Ytyp), num2);
			foreach (XmlElement item3 in ((xmlElement != null) ? xmlElement.SelectNodes(".//entities/Item").Cast<XmlElement>() : null) ?? Enumerable.Empty<XmlElement>())
			{
				if (!(item3.SelectSingleNode("archetypeName") is XmlElement xmlElement2))
				{
					continue;
				}
				global::System.Numerics.Vector3? vector = ReadPos(item3);
				if (!vector.HasValue)
				{
					continue;
				}
				global::System.Numerics.Vector3 valueOrDefault = vector.GetValueOrDefault();
				global::System.Numerics.Vector3 value2 = arenaMlo.Position + global::System.Numerics.Vector3.Transform(valueOrDefault, arenaMlo.Orientation);
				uint num3 = MetaHashOf(xmlElement2.InnerText);
				if (docs.CloneOf.TryGetValue(num3, out var value3))
				{
					num3 = value3;
				}
				foreach (var item4 in g)
				{
					if (item4.Item3 == num3 && global::System.Numerics.Vector3.Distance(value2, item4.Item4) < 0.05f)
					{
						xmlElement2.InnerText = target;
						hashSet.Add(item4.Item1);
						if (notDoor)
						{
							NotADoor(item3);
						}
					}
				}
			}
		}
		List<(string key, string mlo, uint arch, global::System.Numerics.Vector3 pos)> outside = list.Where(((string key, string mlo, uint arch, global::System.Numerics.Vector3 pos) w) => w.mlo.Equals("exterior", StringComparison.OrdinalIgnoreCase)).ToList();
		if (outside.Count > 0)
		{
			foreach (string item5 in b.Files.Keys.Where((string f) => f.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase)).ToList())
			{
				YmapFile ym;
				try
				{
					ym = b.LoadYmap(item5);
				}
				catch
				{
					continue;
				}
				if (ym == null || !(ym.AllEntities ?? Array.Empty<YmapEntityDef>()).Any((YmapEntityDef e) => e.MloInstance == null && Hit(e._CEntityDef.archetypeName.Hash, new global::System.Numerics.Vector3(e._CEntityDef.position.X, e._CEntityDef.position.Y, e._CEntityDef.position.Z))))
				{
					continue;
				}
				foreach (XmlElement item6 in docs.Edit(item5, () => MetaXml.GetXml(ym, out var _)).SelectNodes("//entities/Item"))
				{
					if (item6.GetAttribute("type") == "CMloInstanceDef" || !(item6.SelectSingleNode("archetypeName") is XmlElement xmlElement4))
					{
						continue;
					}
					global::System.Numerics.Vector3? vector = ReadPos(item6);
					if (!vector.HasValue)
					{
						continue;
					}
					global::System.Numerics.Vector3 valueOrDefault2 = vector.GetValueOrDefault();
					uint num4 = MetaHashOf(xmlElement4.InnerText);
					if (docs.CloneOf.TryGetValue(num4, out var value4))
					{
						num4 = value4;
					}
					foreach (var item7 in outside)
					{
						if (item7.arch == num4 && global::System.Numerics.Vector3.Distance(valueOrDefault2, item7.pos) < 0.05f)
						{
							xmlElement4.InnerText = target;
							hashSet.Add(item7.key);
							if (notDoor)
							{
								NotADoor(item6);
							}
						}
					}
				}
			}
		}
		return hashSet;
		bool Hit(uint h, global::System.Numerics.Vector3 p)
		{
			return outside.Any(((string key, string mlo, uint arch, global::System.Numerics.Vector3 pos) w) => w.arch == h && global::System.Numerics.Vector3.Distance(p, w.pos) < 0.05f);
		}
	}

	private static XmlDocument? PropsYtyp(ArenaBase b, YtypDocs docs)
	{
		IEnumerable<IGrouping<string, Archetype>> source = b.Archetypes.Values.Where((Archetype a) => !(a is MloArchetype) && a.Ytyp?.RpfFileEntry != null).GroupBy((Archetype a) => a.Ytyp.RpfFileEntry.Name, StringComparer.OrdinalIgnoreCase);
		if (!b.IsArena)
		{
			YtypDocs ytypDocs = docs;
			if (ytypDocs.Requested == null)
			{
				HashSet<string> hashSet = (ytypDocs.Requested = (from n in DlcItypRequests(ReadXml(b, "content.xml")).Select(Path.GetFileNameWithoutExtension)
					where !string.IsNullOrEmpty(n)
					select n).ToHashSet(StringComparer.OrdinalIgnoreCase));
			}
			source = source.Where((IGrouping<string, Archetype> g) => docs.Requested.Contains(Path.GetFileNameWithoutExtension(g.Key)));
		}
		IGrouping<string, Archetype> grouping = source.OrderByDescending((IGrouping<string, Archetype> x) => x.Count()).FirstOrDefault();
		if (grouping == null)
		{
			if (!b.IsArena)
			{
				return OwnYtyp(b, docs);
			}
			return null;
		}
		return docs.Edit(grouping.First().Ytyp);
	}

	public static string OwnYtypName(ArenaBase b)
	{
		return "miami_" + b.Place + "_own.ytyp";
	}

	private static XmlDocument? OwnYtyp(ArenaBase b, YtypDocs docs)
	{
		string name = OwnYtypName(b);
		if (docs.Own.Contains(name))
		{
			return docs.Edit(name, () =>
			{
				throw new InvalidOperationException(name);
			});
		}
		YtypFile src = b.Archetypes.Values.FirstOrDefault((Archetype a) => !(a is MloArchetype) && a.Ytyp?.RpfFileEntry != null)?.Ytyp;
		if (src == null)
		{
			return null;
		}
		XmlDocument xmlDocument = docs.Edit(name, () => MetaXml.GetXml(src, out var _));
		XmlElement documentElement = xmlDocument.DocumentElement;
		if (documentElement.SelectSingleNode("archetypes") is XmlElement xmlElement)
		{
			XmlElement xmlElement2 = xmlElement.SelectNodes("Item").Cast<XmlElement>().FirstOrDefault((XmlElement i) => i.GetAttribute("type") == "CBaseArchetypeDef");
			if (xmlElement2 != null)
			{
				XmlElement xmlElement3 = xmlDocument.CreateElement("miamiArchetypeTemplate");
				xmlElement3.AppendChild(xmlElement2.CloneNode(deep: true));
				string[] array = new string[4] { "textureDictionary", "clipDictionary", "drawableDictionary", "physicsDictionary" };
				foreach (string text in array)
				{
					if (xmlElement3.SelectSingleNode("Item/" + text) is XmlElement xmlElement4)
					{
						xmlElement4.InnerText = "";
					}
				}
				if (xmlElement3.SelectSingleNode("Item/extensions") is XmlElement xmlElement5)
				{
					foreach (XmlNode item in xmlElement5.ChildNodes.Cast<XmlNode>().ToList())
					{
						xmlElement5.RemoveChild(item);
					}
				}
				array = new string[4] { "archetypes", "extensions", "dependencies", "compositeEntityTypes" };
				foreach (string xpath in array)
				{
					if (!(documentElement.SelectSingleNode(xpath) is XmlElement xmlElement6))
					{
						continue;
					}
					foreach (XmlNode item2 in xmlElement6.ChildNodes.Cast<XmlNode>().ToList())
					{
						xmlElement6.RemoveChild(item2);
					}
				}
				if (documentElement.SelectSingleNode("name") is XmlElement xmlElement7)
				{
					xmlElement7.InnerText = Path.GetFileNameWithoutExtension(name);
				}
				documentElement.AppendChild(xmlElement3);
				docs.Own.Add(name);
				return xmlDocument;
			}
		}
		return null;
	}

	private static int RemoveEntities(ArenaBase b, List<string> keys, YtypDocs docs, string outDir, Report rep, bool voidInMlo = false)
	{
		HashSet<string> done = RetargetEntities(b, keys, "miami_void", docs, notDoor: true);
		foreach (string item in from k in keys.Distinct(StringComparer.OrdinalIgnoreCase)
			where !done.Contains(k)
			select k)
		{
			rep.Warnings.Add("не найден экземпляр " + item + " - останется на месте");
		}
		if (done.Count == 0)
		{
			return 0;
		}
		XmlDocument xmlDocument = null;
		if (voidInMlo)
		{
			string text = done.Select((string k) => k.Split('|')[0].Trim()).First();
			if (b.Archetypes.TryGetValue(JenkHash.GenHash(text.ToLowerInvariant()), out Archetype value) && value.Ytyp != null)
			{
				XmlDocument xmlDocument2 = docs.Edit(value.Ytyp);
				if (xmlDocument2.SelectNodes("//archetypes/Item[@type='CBaseArchetypeDef']").Count > 0)
				{
					xmlDocument = xmlDocument2;
				}
			}
		}
		if (xmlDocument == null)
		{
			xmlDocument = PropsYtyp(b, docs);
		}
		if (xmlDocument == null)
		{
			rep.Warnings.Add("нет ytyp предметов - убрать нельзя");
			return 0;
		}
		XmlElement v;
		if (FindArchetype(xmlDocument, JenkHash.GenHash("miami_void")) == null)
		{
			v = NewArchetypeItem(xmlDocument, "miami_void");
			if (v == null)
			{
				rep.Warnings.Add("нет образца архетипа - убрать нельзя");
				return 0;
			}
			Val("lodDist", "30");
			Val("flags", "0");
			Val("specialAttribute", "0");
			Val("hdTextureDist", "5");
			Val("bsRadius", "0.02");
			Vec("bbMin", "-0.01", "-0.01", "-0.01");
			Vec("bbMax", "0.01", "0.01", "0.01");
			Vec("bsCentre", "0", "0", "0");
		}
		File.WriteAllBytes(Path.Combine(outDir, "miami_void.ydr"), StubYdr());
		if (!rep.Files.Contains("miami_void.ydr", StringComparer.OrdinalIgnoreCase))
		{
			rep.Files.Add("miami_void.ydr");
		}
		return done.Count;
		void Val(string tag, string val)
		{
			if (v.SelectSingleNode(tag) is XmlElement xmlElement)
			{
				xmlElement.SetAttribute("value", val);
			}
		}
		void Vec(string tag, string x, string y, string z)
		{
			if (v.SelectSingleNode(tag) is XmlElement xmlElement)
			{
				xmlElement.SetAttribute("x", x);
				xmlElement.SetAttribute("y", y);
				xmlElement.SetAttribute("z", z);
			}
		}
	}

	private static XmlElement? NewArchetypeItem(XmlDocument doc, string name)
	{
		XmlElement xmlElement = doc.SelectNodes("//archetypes/Item").Cast<XmlElement>().FirstOrDefault((XmlElement i) => i.GetAttribute("type") == "CBaseArchetypeDef") ?? (doc.DocumentElement?.SelectSingleNode("miamiArchetypeTemplate/Item") as XmlElement);
		if (xmlElement == null || !(doc.DocumentElement?.SelectSingleNode("archetypes") is XmlElement xmlElement2))
		{
			return null;
		}
		XmlElement v = (XmlElement)xmlElement.CloneNode(deep: true);
		Set("name", name);
		Set("assetName", name);
		Set("clipDictionary", "");
		Set("drawableDictionary", "");
		Set("physicsDictionary", "");
		Set("assetType", "ASSET_TYPE_DRAWABLE");
		if (v.SelectSingleNode("extensions") is XmlElement xmlElement3)
		{
			foreach (XmlNode item in xmlElement3.ChildNodes.Cast<XmlNode>().ToList())
			{
				xmlElement3.RemoveChild(item);
			}
		}
		xmlElement2.AppendChild(v);
		return v;
		void Set(string tag, string text)
		{
			if (v.SelectSingleNode(tag) is XmlElement xmlElement4)
			{
				xmlElement4.InnerText = text;
			}
		}
	}

	private static int BuildObjects(ArenaBase b, ArenaRecipe r, Func<string, byte[]?> image, HashSet<string> hidden, string outDir, Report rep, YtypDocs docs, HashSet<string>? rejects = null)
	{
		int num = 0;
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (ArenaObjectEdit item in r.Objects ?? new List<ArenaObjectEdit>())
		{
			ArenaObjectEdit arenaObjectEdit = item;
			try
			{
				bool flag;
				if (!string.IsNullOrWhiteSpace(arenaObjectEdit.Name) && !arenaObjectEdit.Name.Any((char ch) => !char.IsAsciiLetterOrDigit(ch) && ch != '_') && hashSet.Add(arenaObjectEdit.Name) && arenaObjectEdit.Keys.Count != 0 && !hidden.Contains(arenaObjectEdit.Arch))
				{
					flag = rejects != null && (rejects.Contains(arenaObjectEdit.Name + ".ydr") || rejects.Contains(arenaObjectEdit.Name + ".yft"));
					if (!flag)
					{
						goto IL_01cd;
					}
					arenaObjectEdit = new ArenaObjectEdit
					{
						Arch = arenaObjectEdit.Arch,
						Name = arenaObjectEdit.Name,
						Keys = arenaObjectEdit.Keys,
						Parts = arenaObjectEdit.Parts.Where((KeyValuePair<string, ArenaPartEdit> p) => p.Value.Hidden).ToDictionary((KeyValuePair<string, ArenaPartEdit> p) => p.Key, (KeyValuePair<string, ArenaPartEdit> p) => p.Value)
					};
					rep.RejectedKept.Add(arenaObjectEdit.Name);
					rep.Warnings.Add(arenaObjectEdit.Name + " (" + arenaObjectEdit.Arch + "): Majestic не принял копию - без своих картинок");
					if (arenaObjectEdit.Parts.Count != 0)
					{
						goto IL_01cd;
					}
				}
				continue;
				IL_04ae:
				bool flag2;
				uint num2;
				if (flag2)
				{
					docs.TxdSourceOf[JenkHash.GenHash(arenaObjectEdit.Name.ToLowerInvariant())] = num2;
				}
				HashSet<string> done = RetargetEntities(b, arenaObjectEdit.Keys, arenaObjectEdit.Name, docs);
				foreach (string item2 in arenaObjectEdit.Keys.Where((string k) => !done.Contains(k)))
				{
					rep.Warnings.Add(arenaObjectEdit.Arch + ": не найден экземпляр " + item2);
				}
				if (done.Count > 0)
				{
					num++;
				}
				continue;
				IL_02e5:
				byte[] array;
				if (array == null)
				{
					rep.Warnings.Add("не прочитан " + arenaObjectEdit.Arch);
					continue;
				}
				string text;
				byte[] array2 = ObjectModel(array, text, arenaObjectEdit, image, rep);
				if (array2 == null)
				{
					continue;
				}
				File.WriteAllBytes(Path.Combine(outDir, arenaObjectEdit.Name + "." + text), array2);
				rep.Files.Add(arenaObjectEdit.Name + "." + text);
				XmlDocument xmlDocument = PropsYtyp(b, docs);
				if (xmlDocument == null)
				{
					rep.Warnings.Add("нет ytyp предметов - копию не прописать");
					continue;
				}
				num2 = JenkHash.GenHash(arenaObjectEdit.Arch.ToLowerInvariant());
				if (FindArchetype(xmlDocument, JenkHash.GenHash(arenaObjectEdit.Name.ToLowerInvariant())) != null)
				{
					goto IL_04ae;
				}
				if (flag2 && b.Archetypes.TryGetValue(num2, out Archetype value) && value.Ytyp != null)
				{
					XmlElement xmlElement = FindArchetype(docs.Edit(value.Ytyp), num2);
					if (xmlElement != null)
					{
						XmlElement xmlElement2 = (XmlElement)xmlElement.CloneNode(deep: true);
						string[] array3 = new string[2] { "name", "assetName" };
						foreach (string xpath in array3)
						{
							if (xmlElement2.SelectSingleNode(xpath) is XmlElement xmlElement3)
							{
								xmlElement3.InnerText = arenaObjectEdit.Name;
							}
						}
						if (xmlElement2.SelectSingleNode("clipDictionary") is XmlElement xmlElement4)
						{
							xmlElement4.InnerText = "";
						}
						xmlElement.ParentNode.InsertAfter(xmlElement2, xmlElement);
						goto IL_04ae;
					}
				}
				if (AddVanillaArchetype(b, xmlDocument, arenaObjectEdit.Arch, arenaObjectEdit.Name, text, rep))
				{
					goto IL_04ae;
				}
				continue;
				IL_01cd:
				flag2 = b.Has(arenaObjectEdit.Arch + ".ydr");
				if (flag2)
				{
					text = "ydr";
					string path = Path.Combine(outDir, arenaObjectEdit.Arch + ".ydr");
					array = ((!flag && File.Exists(path)) ? File.ReadAllBytes(path) : b.Read(arenaObjectEdit.Arch + ".ydr"));
					goto IL_02e5;
				}
				(string, byte[])? tuple = b.ReadVanilla(arenaObjectEdit.Arch);
				if (tuple.HasValue)
				{
					(string, byte[]) valueOrDefault = tuple.GetValueOrDefault();
					text = valueOrDefault.Item1;
					string text2 = (docs.Recolored.TryGetValue(JenkHash.GenHash(arenaObjectEdit.Arch.ToLowerInvariant()), out string value2) ? Path.Combine(outDir, value2 + "." + text) : null);
					array = ((!flag && text2 != null && File.Exists(text2)) ? File.ReadAllBytes(text2) : valueOrDefault.Item2);
					goto IL_02e5;
				}
				rep.Warnings.Add(arenaObjectEdit.Arch + ": модели нет в основе - предмет не изменить");
			}
			catch (Exception ex)
			{
				rep.Warnings.Add(arenaObjectEdit.Arch + ": " + ex.Message);
			}
		}
		return num;
	}

	private static bool AddVanillaArchetype(ArenaBase b, XmlDocument pdoc, string src, string name, string kind, Report rep)
	{
		JsonElement? jsonElement = b.VanillaDef(src);
		JsonElement def;
		XmlElement it;
		if (jsonElement.HasValue)
		{
			def = jsonElement.GetValueOrDefault();
			it = NewArchetypeItem(pdoc, name);
			if (it == null)
			{
				rep.Warnings.Add("нет образца архетипа");
				return false;
			}
			Val("lodDist", F(def.GetProperty("lodDist")));
			Val("flags", def.GetProperty("flags").GetUInt32().ToString(CultureInfo.InvariantCulture));
			Val("specialAttribute", def.GetProperty("specialAttribute").GetUInt32().ToString(CultureInfo.InvariantCulture));
			Val("hdTextureDist", F(def.GetProperty("hdTextureDist")));
			Val("bsRadius", F(def.GetProperty("bsRadius")));
			Vec("bbMin", "bbMin");
			Vec("bbMax", "bbMax");
			Vec("bsCentre", "bsCentre");
			Set("textureDictionary", def.GetProperty("txd").GetString() ?? "");
			Set("physicsDictionary", def.GetProperty("physics").GetString() ?? "");
			Set("assetType", (kind == "yft") ? "ASSET_TYPE_FRAGMENT" : "ASSET_TYPE_DRAWABLE");
			return true;
		}
		rep.Warnings.Add(src + ": нет описания архетипа - копию не прописать");
		return false;
		static string F(JsonElement e)
		{
			return e.GetDouble().ToString("0.#######", CultureInfo.InvariantCulture);
		}
		void Set(string tag, string text)
		{
			if (it.SelectSingleNode(tag) is XmlElement xmlElement)
			{
				xmlElement.InnerText = text;
			}
		}
		void Val(string tag, string val)
		{
			if (it.SelectSingleNode(tag) is XmlElement xmlElement)
			{
				xmlElement.SetAttribute("value", val);
			}
		}
		void Vec(string tag, string prop)
		{
			if (it.SelectSingleNode(tag) is XmlElement xmlElement && def.TryGetProperty(prop, out var value) && value.GetArrayLength() == 3)
			{
				xmlElement.SetAttribute("x", F(value[0]));
				xmlElement.SetAttribute("y", F(value[1]));
				xmlElement.SetAttribute("z", F(value[2]));
			}
		}
	}

	public static string VanillaCopyName(string arch, string place = "arena")
	{
		return ((place == "arena") ? "miami_v_" : ("miami_" + place + "_v_")) + arch.ToLowerInvariant();
	}

	private static int RecolorVanilla(ArenaBase b, ArenaRecipe r, Dictionary<string, List<string>> texIndex, Func<string, byte[]?> image, Dictionary<string, MagickImage?> imgCache, ConcurrentDictionary<string, Lazy<TexSnap?>> encCache, string outDir, Report rep, YtypDocs docs)
	{
		HashSet<string> hashSet = r.Textures.Keys.Where((string k) => SplitKey(k).owner == null).Select(BaseName).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (hashSet.Count == 0 || b.VanillaDir == null)
		{
			return 0;
		}
		Dictionary<uint, string> names = new Dictionary<uint, string>();
		foreach (string item in Directory.EnumerateFiles(b.VanillaDir))
		{
			if (item.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || item.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
			{
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(item);
				names.TryAdd(JenkHash.GenHash(fileNameWithoutExtension.ToLowerInvariant()), fileNameWithoutExtension);
			}
		}
		HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		int num = 0;
		foreach (IGrouping<uint, ArenaEntity> item2 in from e in b.Mlos.SelectMany((ArenaMlo m) => m.Entities).Concat(b.Outside)
			where !b.Archetypes.ContainsKey(e.ArchetypeHash) && names.ContainsKey(e.ArchetypeHash) && (b.IsArena || !b.HasModel(names[e.ArchetypeHash]))
			group e by e.ArchetypeHash)
		{
			string text = names[item2.Key];
			HashSet<string> hashSet2 = hashSet;
			if (!b.IsArena && !b.ExteriorVanillaIsOwn(text) && item2.All((ArenaEntity e) => e.Mlo == "exterior"))
			{
				hashSet2 = hashSet.Where((string t) => !b.SceneBaseUses(t)).ToHashSet(StringComparer.OrdinalIgnoreCase);
				if (hashSet2.Count == 0)
				{
					continue;
				}
			}
			try
			{
				(string, byte[])? tuple = b.ReadVanilla(text);
				if (!tuple.HasValue)
				{
					continue;
				}
				(string, byte[]) valueOrDefault = tuple.GetValueOrDefault();
				Report report = new Report();
				byte[] array = RecolorVanillaModel(b, text, valueOrDefault.Item1, valueOrDefault.Item2, hashSet2, r, image, imgCache, encCache, report, used);
				rep.Warnings.AddRange(report.Warnings);
				rep.TexturesChanged += report.TexturesChanged;
				if (array == null)
				{
					continue;
				}
				string text2 = VanillaCopyName(text, b.Place);
				XmlDocument xmlDocument = PropsYtyp(b, docs);
				if (xmlDocument == null)
				{
					rep.Warnings.Add("нет ytyp предметов - предметы GTA не перекрасить");
					return num;
				}
				uint num2 = JenkHash.GenHash(text2);
				if (FindArchetype(xmlDocument, num2) != null || AddVanillaArchetype(b, xmlDocument, text, text2, valueOrDefault.Item1, rep))
				{
					File.WriteAllBytes(Path.Combine(outDir, text2 + "." + valueOrDefault.Item1), array);
					if (!rep.Files.Contains(text2 + "." + valueOrDefault.Item1, StringComparer.OrdinalIgnoreCase))
					{
						rep.Files.Add(text2 + "." + valueOrDefault.Item1);
					}
					docs.CloneOf[num2] = item2.Key;
					docs.Recolored[item2.Key] = text2;
					IEnumerable<string> keys = item2.Select((ArenaEntity e) => $"{e.Mlo}|0x{e.ArchetypeHash:X8}|{F(e.Position.X)},{F(e.Position.Y)},{F(e.Position.Z)}");
					if (RetargetEntities(b, keys, text2, docs).Count > 0)
					{
						num++;
					}
					else
					{
						rep.Warnings.Add(text + ": в арене не найден - перекраска не встанет");
					}
				}
			}
			catch (Exception ex)
			{
				rep.Warnings.Add(text + ": " + ex.Message);
			}
		}
		foreach (ArenaBase.GameOwnModel item3 in b.GameOwn)
		{
			try
			{
				(string, byte[])? tuple = b.ReadVanilla(item3.Model);
				if (!tuple.HasValue)
				{
					continue;
				}
				(string, byte[]) valueOrDefault2 = tuple.GetValueOrDefault();
				Report report2 = new Report();
				byte[] array2 = RecolorVanillaModel(b, item3.Model, valueOrDefault2.Item1, valueOrDefault2.Item2, hashSet, r, image, imgCache, encCache, report2, used);
				rep.Warnings.AddRange(report2.Warnings);
				rep.TexturesChanged += report2.TexturesChanged;
				if (array2 != null)
				{
					string text3 = item3.Model.ToLowerInvariant() + "." + valueOrDefault2.Item1;
					File.WriteAllBytes(Path.Combine(outDir, text3), array2);
					if (!rep.Files.Contains(text3, StringComparer.OrdinalIgnoreCase))
					{
						rep.Files.Add(text3);
					}
					num++;
				}
			}
			catch (Exception ex2)
			{
				rep.Warnings.Add(item3.Model + ": " + ex2.Message);
			}
		}
		foreach (string item4 in hashSet.Where((string t) => !texIndex.ContainsKey(t) && !used.Contains(t) && !b.SceneBaseUses(t)))
		{
			rep.Warnings.Add("текстуры " + item4 + " нет ни в основе, ни у предметов GTA");
		}
		return num;
		static string F(float x)
		{
			return x.ToString("R", CultureInfo.InvariantCulture);
		}
	}

	private static byte[]? RecolorVanillaModel(ArenaBase b, string arch, string kind, byte[] bytes, HashSet<string> edits, ArenaRecipe r, Func<string, byte[]?> image, Dictionary<string, MagickImage?> imgCache, ConcurrentDictionary<string, Lazy<TexSnap?>> encCache, Report rep, HashSet<string> used)
	{
		YdrFile ydrFile = null;
		YftFile yftFile = null;
		DrawableBase drawableBase;
		if (kind == "yft")
		{
			yftFile = new YftFile();
			yftFile.Load(bytes);
			drawableBase = yftFile.Fragment?.Drawable;
		}
		else
		{
			ydrFile = new YdrFile();
			ydrFile.Load(bytes);
			drawableBase = ydrFile.Drawable;
		}
		ShaderGroup shaderGroup = drawableBase?.ShaderGroup;
		ShaderFX[] array = shaderGroup?.Shaders?.data_items;
		if (shaderGroup == null || array == null)
		{
			return null;
		}
		List<string> list = new List<string>();
		ShaderFX[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			ShaderParameter[] array3 = array2[i]?.ParametersList?.Parameters ?? Array.Empty<ShaderParameter>();
			for (int j = 0; j < array3.Length; j++)
			{
				if (array3[j]?.Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name) && edits.Contains(textureBase.Name) && !list.Contains(textureBase.Name, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(textureBase.Name);
				}
			}
		}
		if (list.Count == 0)
		{
			return null;
		}
		List<Texture> list2 = (shaderGroup.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>()).Where((Texture t) => t != null).ToList();
		Texture texture = list2.FirstOrDefault();
		List<Texture> list3 = new List<Texture>();
		foreach (string item in list.Where((string n) => !list2.Any((Texture t) => n.Equals(t.Name, StringComparison.OrdinalIgnoreCase))))
		{
			string text = b.SceneTexture(arch, item);
			if (text == null)
			{
				rep.Warnings.Add(arch + ": текстуры " + item + " нет в основе - не перекрасить");
				continue;
			}
			using MagickImage magickImage = new MagickImage(text);
			byte[] array4 = Bgra8(magickImage);
			bool flag = false;
			for (int num = 3; num < array4.Length; num += 4)
			{
				if (flag)
				{
					break;
				}
				flag = array4[num] < 250;
			}
			Texture texture2 = new Texture
			{
				Name = item,
				NameHash = JenkHash.GenHash(item.ToLowerInvariant()),
				Depth = 1,
				VFT = (texture?.VFT ?? 0),
				Unknown_4h = (texture?.Unknown_4h ?? 1),
				Unknown_30h = (texture?.Unknown_30h ?? 1),
				Unknown_32h = (texture?.Unknown_32h ?? 0),
				UsageData = (texture?.UsageData ?? 538269056)
			};
			Encode(texture2, array4, (int)magickImage.Width, (int)magickImage.Height, forceDxt: true, !flag);
			list3.Add(texture2);
		}
		if (list3.Count > 0)
		{
			list2.AddRange(list3);
			TextureDictionary textureDictionary = shaderGroup.TextureDictionary ?? new TextureDictionary();
			textureDictionary.BuildFromTextureList(list2);
			shaderGroup.TextureDictionary = textureDictionary;
			Dictionary<uint, Texture> dictionary = list3.ToDictionary((Texture t) => t.NameHash);
			array2 = array;
			for (int i = 0; i < array2.Length; i++)
			{
				ShaderParameter[] array3 = array2[i]?.ParametersList?.Parameters ?? Array.Empty<ShaderParameter>();
				foreach (ShaderParameter shaderParameter in array3)
				{
					if (shaderParameter?.Data is TextureBase textureBase2 && !(textureBase2 is Texture) && !string.IsNullOrEmpty(textureBase2.Name) && dictionary.TryGetValue(JenkHash.GenHash(textureBase2.Name.ToLowerInvariant()), out var value))
					{
						shaderParameter.Data = value;
					}
				}
			}
		}
		if (!Apply(list2.ToArray(), list, r, image, imgCache, rep, arch + "." + kind, null, LightTextures(drawableBase), encCache))
		{
			return null;
		}
		foreach (string item2 in list)
		{
			used.Add(item2);
		}
		if (yftFile == null)
		{
			return ydrFile.Save();
		}
		return yftFile.Save();
	}

	private static int SwitchOffLamps(ArenaBase b, HashSet<string> hidden, List<ArenaClone> clones, Func<string, byte[]?> read, string outDir, Report rep)
	{
		List<string> models = (from e in b.Mlos.SelectMany((ArenaMlo m) => m.Entities)
			select e.Archetype into a
			where !string.IsNullOrEmpty(a) && !hidden.Contains(a) && b.Has(a + ".ydr")
			select a).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		models.AddRange(from c in clones
			where models.Contains(c.Src, StringComparer.OrdinalIgnoreCase)
			select c.Name);
		int off = 0;
		Parallel.ForEach(models, new ParallelOptions
		{
			MaxDegreeOfParallelism = Workers
		}, (string arch) =>
		{
			string text = arch + ".ydr";
			string path = Path.Combine(outDir, text);
			try
			{
				byte[] array = (File.Exists(path) ? File.ReadAllBytes(path) : read(text));
				if (array != null)
				{
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(array);
					LightAttributes[] array2 = ydrFile.Drawable?.LightAttributes?.data_items;
					if (array2 != null && array2.Length != 0)
					{
						LightAttributes[] array3 = array2;
						foreach (LightAttributes obj in array3)
						{
							obj.Intensity = 0f;
							obj.CoronaIntensity = 0f;
							obj.VolumeIntensity = 0f;
							obj.VolumeOuterIntensity = 0f;
						}
						File.WriteAllBytes(path, ydrFile.Save());
						lock (rep)
						{
							if (!rep.Files.Contains(text, StringComparer.OrdinalIgnoreCase))
							{
								rep.Files.Add(text);
							}
							off += array2.Length;
							return;
						}
					}
				}
			}
			catch (Exception ex)
			{
				lock (rep)
				{
					rep.Warnings.Add(text + ": лампы не выключены - " + ex.Message);
				}
			}
		});
		return off;
	}

	private static byte[]? ObjectModel(byte[] src, string kind, ArenaObjectEdit o, Func<string, byte[]?> image, Report rep)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_obj_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			if (kind == "yft")
			{
				YftFile yftFile = new YftFile();
				yftFile.Load(src);
				xmlDocument.LoadXml(YftXml.GetXml(yftFile, text));
			}
			else
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(src);
				xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			}
			XmlElement xmlElement = xmlDocument.DocumentElement ?? throw new InvalidDataException(Loc.T("error.arena.modelEmpty"));
			XmlElement dr = ((kind == "yft") ? ((xmlElement.SelectSingleNode("Drawable") as XmlElement) ?? throw new InvalidDataException("у фрагмента нет модели")) : xmlElement);
			string[] source = new string[4] { "DrawableModelsHigh", "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" };
			XmlElement top = (source.Select((string l) => dr.SelectSingleNode(l)).FirstOrDefault((XmlNode n) => n != null) as XmlElement) ?? throw new InvalidDataException(Loc.T("error.arena.modelNoGeometry"));
			List<XmlElement> list = (from XmlElement g in top.SelectNodes("Item/Geometries/Item")
				where g.SelectSingleNode("VertexBuffer/Data") != null && g.SelectSingleNode("IndexBuffer/Data") != null
				select g).ToList();
			XmlElement xmlElement2 = (dr.SelectSingleNode("ShaderGroup/Shaders") as XmlElement) ?? throw new InvalidDataException("у модели нет шейдеров");
			List<XmlElement> list2 = xmlElement2.SelectNodes("Item").Cast<XmlElement>().ToList();
			int num = 0;
			List<XmlElement> list3 = new List<XmlElement>();
			foreach (var (s, arenaPartEdit2) in o.Parts)
			{
				if (!int.TryParse(s, out var result) || result < 0 || result >= list.Count)
				{
					continue;
				}
				XmlElement xmlElement3 = list[result];
				if (arenaPartEdit2.Hidden)
				{
					list3.Add(xmlElement3);
					num++;
				}
				else
				{
					if (string.IsNullOrEmpty(arenaPartEdit2.Image))
					{
						continue;
					}
					byte[] array = image(arenaPartEdit2.Image);
					int result2;
					if (array == null)
					{
						rep.Warnings.Add($"{o.Arch}: нет картинки части {result}");
					}
					else if (xmlElement3.SelectSingleNode("ShaderIndex") is XmlElement xmlElement4 && int.TryParse(xmlElement4.GetAttribute("value"), out result2) && result2 >= 0 && result2 < list2.Count)
					{
						string text3 = $"{o.Name}_p{result}";
						XmlElement xmlElement5 = (XmlElement)list2[result2].CloneNode(deep: true);
						XmlElement xmlElement6 = xmlElement5.SelectNodes("Parameters/Item").Cast<XmlElement>().FirstOrDefault((XmlElement p) => p.GetAttribute("name") == "DiffuseSampler");
						if (xmlElement6 == null)
						{
							rep.Warnings.Add($"{o.Arch}: у части {result} нет текстуры");
						}
						else
						{
							((xmlElement6.SelectSingleNode("Name") as XmlElement) ?? ((XmlElement)xmlElement6.AppendChild(xmlDocument.CreateElement("Name")))).InnerText = text3;
							xmlElement2.AppendChild(xmlElement5);
							xmlElement4.SetAttribute("value", (xmlElement2.SelectNodes("Item").Count - 1).ToString(CultureInfo.InvariantCulture));
							AddTexture(xmlDocument, dr, text, text3, array);
							num++;
						}
					}
				}
			}
			if (num == 0)
			{
				rep.Warnings.Add(o.Arch + ": в предмете ничего не изменено");
				return null;
			}
			foreach (XmlElement item in list3)
			{
				item.ParentNode.RemoveChild(item);
			}
			foreach (XmlElement item2 in top.SelectNodes("Item").Cast<XmlElement>().ToList())
			{
				if (item2.SelectSingleNode("Geometries/Item") == null)
				{
					top.RemoveChild(item2);
				}
			}
			if (top.SelectSingleNode("Item") == null)
			{
				if (!(kind == "ydr"))
				{
					throw new InvalidDataException("у фрагмента скрыты все части - убери его целиком");
				}
				return StubYdr();
			}
			foreach (string item3 in source.Where((string l) => l != top.Name))
			{
				XmlNode xmlNode = dr.SelectSingleNode(item3);
				if (xmlNode != null)
				{
					dr.RemoveChild(xmlNode);
				}
			}
			if (top.Name != "DrawableModelsHigh")
			{
				XmlElement xmlElement7 = xmlDocument.CreateElement("DrawableModelsHigh");
				foreach (XmlNode item4 in top.ChildNodes.Cast<XmlNode>().ToList())
				{
					xmlElement7.AppendChild(item4);
				}
				dr.ReplaceChild(xmlElement7, top);
			}
			float num2 = 0f;
			string[] array2 = new string[4] { "LodDistHigh", "LodDistMed", "LodDistLow", "LodDistVlow" };
			foreach (string xpath in array2)
			{
				if (dr.SelectSingleNode(xpath) is XmlElement xmlElement8 && float.TryParse(xmlElement8.GetAttribute("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result3))
				{
					num2 = Math.Max(num2, result3);
				}
			}
			if (dr.SelectSingleNode("LodDistHigh") is XmlElement xmlElement9 && num2 > 0f)
			{
				xmlElement9.SetAttribute("value", num2.ToString("0.###", CultureInfo.InvariantCulture));
			}
			byte[] data = XmlMeta.GetData(xmlDocument, (kind == "yft") ? MetaFormat.Yft : MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("не собралась модель");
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

	internal static bool ImageHasAlpha(byte[] imageBytes)
	{
		using MagickImage img = new MagickImage(imageBytes);
		return HasAlpha(img);
	}

	private static bool HasAlpha(MagickImage img)
	{
		if (!img.HasAlpha)
		{
			return false;
		}
		byte[] array = img.GetPixels().ToByteArray(PixelMapping.RGBA) ?? Array.Empty<byte>();
		for (int i = 3; i < array.Length; i += 4)
		{
			if (array[i] < 250)
			{
				return true;
			}
		}
		return false;
	}

	private static void AddTexture(XmlDocument doc, XmlElement dr, string folder, string name, byte[] imageBytes, uint maxTex = 2048u)
	{
		uint maxTex2 = maxTex;
		XmlDocument doc2 = doc;
		string text = null;
		try
		{
			MagickImageInfo magickImageInfo = new MagickImageInfo(imageBytes);
			if ((long)P(magickImageInfo.Width) * (long)P(magickImageInfo.Height) >= 1048576)
			{
				text = DdsCache.Key(imageBytes, (int)maxTex2, 0, "addtex");
			}
		}
		catch
		{
		}
		byte[] array = default;
		int num;
		if (text != null)
		{
			array = DdsCache.Get(text);
			if (array != null)
			{
				num = ((array.Length >= 128) ? 1 : 0);
				goto IL_0085;
			}
		}
		num = 0;
		goto IL_0085;
		IL_0085:
		bool flag = (byte)num != 0;
		if (flag)
		{
			uint num2 = BitConverter.ToUInt32(array, 84);
			bool flag2 = ((num2 == 827611204 || num2 == 894720068) ? true : false);
			flag = flag2;
		}
		byte[] array2;
		bool flag3;
		uint num5;
		uint num6;
		if (flag)
		{
			array2 = array;
			uint num3 = BitConverter.ToUInt32(array, 12);
			uint num4 = BitConverter.ToUInt32(array, 16);
			flag3 = BitConverter.ToUInt32(array, 84) == 894720068;
			num5 = num4;
			num6 = num3;
		}
		else
		{
			using MagickImage magickImage = new MagickImage(imageBytes);
			num5 = P(magickImage.Width);
			num6 = P(magickImage.Height);
			if (magickImage.Width != num5 || magickImage.Height != num6)
			{
				magickImage.Resize(new MagickGeometry(num5, num6)
				{
					IgnoreAspectRatio = true
				});
			}
			flag3 = HasAlpha(magickImage);
			magickImage.Settings.SetDefine(MagickFormat.Dds, "compression", flag3 ? "dxt5" : "dxt1");
			magickImage.Settings.SetDefine(MagickFormat.Dds, "mipmaps", (MipCount((int)num5, (int)num6) - 1).ToString(CultureInfo.InvariantCulture));
			if (num5 * num6 <= 262144)
			{
				magickImage.Settings.SetDefine(MagickFormat.Dds, "cluster-fit", "true");
			}
			if (!flag3)
			{
				magickImage.Alpha(AlphaOption.Off);
			}
			byte[] array3 = MagickDdsStrips.TryEncode(magickImage, !flag3, num5 * num6 <= 262144, MipCount((int)num5, (int)num6) - 1);
			if (array3 == null)
			{
				magickImage.Format = MagickFormat.Dds;
				array3 = magickImage.ToByteArray();
			}
			array2 = array3;
			if (text != null)
			{
				DdsCache.Put(text, array2);
			}
		}
		File.WriteAllBytes(Path.Combine(folder, name + ".dds"), array2);
		XmlElement xmlElement = (dr.SelectSingleNode("ShaderGroup") as XmlElement) ?? throw new InvalidDataException("нет ShaderGroup");
		XmlElement xmlElement2 = xmlElement.SelectSingleNode("TextureDictionary") as XmlElement;
		if (xmlElement2 == null)
		{
			xmlElement2 = doc2.CreateElement("TextureDictionary");
			xmlElement.PrependChild(xmlElement2);
		}
		XmlElement it = doc2.CreateElement("Item");
		El("Name", name);
		El("Unk32", null, "128");
		El("Usage", "DIFFUSE");
		El("UsageFlags", "UNK24");
		El("ExtraFlags", null, "0");
		El("Width", null, num5.ToString(CultureInfo.InvariantCulture));
		El("Height", null, num6.ToString(CultureInfo.InvariantCulture));
		El("MipLevels", null, MipCount((int)num5, (int)num6).ToString(CultureInfo.InvariantCulture));
		El("Format", flag3 ? "D3DFMT_DXT5" : "D3DFMT_DXT1");
		El("FileName", name + ".dds");
		xmlElement2.AppendChild(it);
		void El(string tag, string? text2 = null, string? val = null)
		{
			XmlElement xmlElement3 = doc2.CreateElement(tag);
			if (text2 != null)
			{
				xmlElement3.InnerText = text2;
			}
			if (val != null)
			{
				xmlElement3.SetAttribute("value", val);
			}
			it.AppendChild(xmlElement3);
		}
		uint P(uint x)
		{
			uint num7 = 4u;
			while (num7 < x && num7 < maxTex2)
			{
				num7 <<= 1;
			}
			return num7;
		}
	}

	private static bool CloneOk(ArenaBase b, ArenaClone c, Report rep)
	{
		if (string.IsNullOrWhiteSpace(c.Name) || string.IsNullOrWhiteSpace(c.Src) || string.IsNullOrWhiteSpace(c.Mlo) || c.Name.Any((char ch) => !char.IsAsciiLetterOrDigit(ch) && ch != '_'))
		{
			return false;
		}
		if (b.Has(c.Name + ".ydr"))
		{
			rep.Warnings.Add("копия " + c.Name + ": имя занято в основе");
			return false;
		}
		if (!b.Has(c.Src + ".ydr") || !b.Archetypes.ContainsKey(JenkHash.GenHash(c.Src.ToLowerInvariant())))
		{
			rep.Warnings.Add("копия " + c.Name + ": нет модели " + c.Src);
			return false;
		}
		if (!b.Archetypes.TryGetValue(JenkHash.GenHash(c.Mlo.ToLowerInvariant()), out Archetype value) || !(value is MloArchetype))
		{
			rep.Warnings.Add("копия " + c.Name + ": нет интерьера " + c.Mlo);
			return false;
		}
		return true;
	}

	private static void AddClone(ArenaBase b, ArenaClone c, YtypDocs ytyps, Report rep, IReadOnlyCollection<string>? removed = null)
	{
		uint num = JenkHash.GenHash(c.Src.ToLowerInvariant());
		uint num2 = JenkHash.GenHash(c.Mlo.ToLowerInvariant());
		Archetype archetype = b.Archetypes[num];
		Archetype archetype2 = b.Archetypes[num2];
		if (archetype.Ytyp == null || archetype2.Ytyp == null)
		{
			rep.Warnings.Add("копия " + c.Name + ": не найден ytyp");
			return;
		}
		XmlElement xmlElement = FindArchetype(ytyps.Edit(archetype.Ytyp), num);
		if (xmlElement == null)
		{
			rep.Warnings.Add($"копия {c.Name}: архетип {c.Src} не найден в ytyp");
			return;
		}
		XmlElement xmlElement2 = (XmlElement)xmlElement.CloneNode(deep: true);
		string[] array = new string[2] { "name", "assetName" };
		foreach (string xpath in array)
		{
			if (xmlElement2.SelectSingleNode(xpath) is XmlElement xmlElement3)
			{
				xmlElement3.InnerText = c.Name;
			}
		}
		xmlElement.ParentNode.InsertAfter(xmlElement2, xmlElement);
		if (!string.IsNullOrWhiteSpace(c.Key))
		{
			if (RetargetEntities(b, new string[1] { c.Key }, c.Name, ytyps).Count == 0 && (removed == null || !removed.Contains(c.Key, StringComparer.OrdinalIgnoreCase)))
			{
				rep.Warnings.Add("копия " + c.Name + ": не найден экземпляр " + c.Key);
			}
			ytyps.CloneOf[JenkHash.GenHash(c.Name.ToLowerInvariant())] = num;
			return;
		}
		XmlElement? xmlElement4 = FindArchetype(ytyps.Edit(archetype2.Ytyp), num2);
		int num3 = 0;
		foreach (XmlElement item in ((xmlElement4 != null) ? xmlElement4.SelectNodes(".//archetypeName").Cast<XmlElement>() : null) ?? Enumerable.Empty<XmlElement>())
		{
			if (MetaHashOf(item.InnerText) == num)
			{
				item.InnerText = c.Name;
				num3++;
			}
		}
		if (num3 == 0)
		{
			rep.Warnings.Add($"копия {c.Name}: в интерьере {c.Mlo} нет {c.Src}");
		}
		ytyps.CloneOf[JenkHash.GenHash(c.Name.ToLowerInvariant())] = num;
	}

	private static ScopeTextures EmbedScopeTextures(ArenaBase b, ArenaRecipe r, Dictionary<string, List<string>> texIndex, Report rep, ISet<string>? texOk = null, Func<string, bool>? modelOk = null, bool fromScene = false, bool ownersOnly = false, IReadOnlyDictionary<string, byte[]>? prior = null)
	{
		ScopeTextures scopeTextures = new ScopeTextures();
		List<(string tex, string owner)> keys = (from k in r.Textures.Keys.Select(SplitKey).Distinct()
			where (!ownersOnly) ? (texOk == null || (k.owner == null && texOk.Contains(k.tex))) : (k.owner != null)
			select k).ToList();
		if (keys.Count == 0)
		{
			return scopeTextures;
		}
		List<string> list = (from f in b.Files.Keys
			where f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".yft", StringComparison.OrdinalIgnoreCase)
			where modelOk == null || modelOk(f)
			select f).ToList();
		HashSet<string> owners = (from k in keys
			where k.owner != null
			select k.owner).ToHashSet(StringComparer.OrdinalIgnoreCase);
		List<string> need = (keys.Any(((string tex, string owner) k) => k.owner == null) ? list : list.Where((string f) => owners.Contains(Path.GetFileNameWithoutExtension(f))).ToList());
		Dictionary<string, byte[]> bytes = b.Read(need);
		if (prior != null)
		{
			foreach (string item in need)
			{
				if (prior.TryGetValue(item, out byte[] value))
				{
					bytes[item] = value;
				}
			}
		}
		Dictionary<string, Texture?> found = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);
		byte[,] outcome = new byte[keys.Count, need.Count];
		string?[,] warnAt = new string[keys.Count, need.Count];
		(byte[] bytes, List<string> names, int first)?[] own = new (byte[], List<string>, int)?[need.Count];
		Parallel.For(0, need.Count, new ParallelOptions
		{
			MaxDegreeOfParallelism = Math.Min(Workers, 8)
		}, (int mi) =>
		{
			string text2 = need[mi];
			if (bytes.TryGetValue(text2, out byte[] value2))
			{
				ModelLook modelLook = ModelLook.Of(text2, value2);
				bool flag3 = false;
				List<string> list2 = null;
				int num3 = -1;
				for (int i = 0; i < keys.Count; i++)
				{
					var (text3, text4) = keys[i];
					if (text4 == null || string.Equals(Path.GetFileNameWithoutExtension(text2), text4, StringComparison.OrdinalIgnoreCase))
					{
						if (flag3)
						{
							modelLook = ModelLook.Of(text2, value2);
							flag3 = false;
						}
						if (modelLook != null && modelLook.Uses.Contains(text3))
						{
							outcome[i, mi] = 1;
							if (!modelLook.Own.Contains(text3))
							{
								if (modelLook.Cloth)
								{
									outcome[i, mi] = 2;
								}
								else if (list2 == null || !list2.Contains(text3, StringComparer.OrdinalIgnoreCase))
								{
									try
									{
										byte[] array = EmbedTexture(b, value2, text3, texIndex, found, fromScene ? Path.GetFileNameWithoutExtension(text2) : null, text2.EndsWith(".yft", StringComparison.OrdinalIgnoreCase));
										if (array == null)
										{
											outcome[i, mi] = 2;
										}
										else
										{
											value2 = array;
											flag3 = true;
											(list2 ?? (list2 = new List<string>())).Add(text3);
											if (num3 < 0)
											{
												num3 = i;
											}
										}
									}
									catch (Exception ex)
									{
										outcome[i, mi] = 2;
										warnAt[i, mi] = $"{text2}: текстура {text3} не вшилась - {ex.Message}";
									}
								}
							}
						}
					}
				}
				if (list2 != null)
				{
					own[mi] = (value2, list2, num3);
				}
			}
		});
		foreach (int item2 in from i in Enumerable.Range(0, need.Count)
			where own[i].HasValue
			orderby own[i].Value.first, i
			select i)
		{
			scopeTextures.Models[need[item2]] = own[item2].Value.bytes;
			scopeTextures.Embedded[need[item2]] = own[item2].Value.names;
		}
		for (int num = 0; num < keys.Count; num++)
		{
			bool flag = true;
			bool flag2 = false;
			for (int num2 = 0; num2 < need.Count; num2++)
			{
				if (outcome[num, num2] > 0)
				{
					flag2 = true;
				}
				if (outcome[num, num2] == 2)
				{
					flag = false;
				}
				string text = warnAt[num, num2];
				if (text != null)
				{
					rep.Warnings.Add(text);
				}
			}
			if (keys[num].owner == null)
			{
				if (flag2 & flag)
				{
					scopeTextures.Covered.Add(keys[num].tex);
				}
				else if (flag2)
				{
					rep.Warnings.Add(keys[num].tex + ": часть моделей берёт её из общего словаря - он правится целиком");
				}
			}
		}
		return scopeTextures;
	}

	private static ScopeTextures? VideoScope(ArenaBase b, ArenaRecipe r, Dictionary<string, List<string>> texIndex, Report rep)
	{
		HashSet<string> hashSet = (from kv in r.Textures
			where kv.Value.Mode == "video"
			select SplitKey(kv.Key) into k
			where k.owner == null
			select k.tex into tn
			where texIndex.TryGetValue(tn, out List<string> value) && value.Any((string f) => f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
			select tn).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (hashSet.Count != 0)
		{
			return EmbedScopeTextures(b, r, texIndex, rep, hashSet, (string f) => !IsOutsideModel(b, f));
		}
		return null;
	}

	private static ScopeTextures? SceneTexScope(ArenaBase b, ArenaRecipe r, Dictionary<string, List<string>> texIndex, Report rep)
	{
		HashSet<string> names = (from k in r.Textures.Keys.Select(SplitKey)
			where k.owner == null
			select k.tex).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (names.Count == 0)
		{
			return null;
		}
		ScopeTextures scopeTextures = EmbedScopeTextures(b, r, texIndex, rep, names, (string f) => f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) && !b.IsOutsideSource(f) && names.Any((string tn) => b.SceneTextureFromGame(Path.GetFileNameWithoutExtension(f), tn)), fromScene: true);
		scopeTextures.Covered.Clear();
		return scopeTextures;
	}

	private static Texture? SceneTextureCopy(ArenaBase b, string arch, string tn, DrawableBase? dr)
	{
		string text = b.SceneTexture(arch, tn);
		if (text == null)
		{
			return null;
		}
		using MagickImage magickImage = new MagickImage(text);
		byte[] array = Bgra8(magickImage);
		bool flag = false;
		for (int i = 3; i < array.Length; i += 4)
		{
			if (flag)
			{
				break;
			}
			flag = array[i] < 250;
		}
		Texture texture = dr?.ShaderGroup?.TextureDictionary?.Textures?.data_items?.FirstOrDefault((Texture t) => t != null);
		Texture texture2 = new Texture
		{
			Name = tn,
			NameHash = JenkHash.GenHash(tn.ToLowerInvariant()),
			Depth = 1,
			VFT = (texture?.VFT ?? 0),
			Unknown_4h = (texture?.Unknown_4h ?? 1),
			Unknown_30h = (texture?.Unknown_30h ?? 1),
			Unknown_32h = (texture?.Unknown_32h ?? 0),
			UsageData = (texture?.UsageData ?? 538269056)
		};
		Encode(texture2, array, (int)magickImage.Width, (int)magickImage.Height, forceDxt: true, !flag);
		return texture2;
	}

	private static ScopeTextures? MergeScopes(ScopeTextures? a, ScopeTextures? c)
	{
		if (a == null || c == null)
		{
			return a ?? c;
		}
		string key;
		foreach (KeyValuePair<string, byte[]> model in c.Models)
		{
			model.Deconstruct(out key, out var value);
			string key2 = key;
			byte[] value2 = value;
			a.Models[key2] = value2;
		}
		foreach (KeyValuePair<string, List<string>> item in c.Embedded)
		{
			item.Deconstruct(out key, out var value3);
			string key3 = key;
			List<string> list = value3;
			if (!a.Embedded.TryGetValue(key3, out List<string> value4))
			{
				value4 = (a.Embedded[key3] = new List<string>());
			}
			foreach (string item2 in list)
			{
				if (!value4.Contains(item2, StringComparer.OrdinalIgnoreCase))
				{
					value4.Add(item2);
				}
			}
		}
		a.Covered.UnionWith(c.Covered);
		return a;
	}

	private static string? ScopeModelOf(ArenaBase b, string f)
	{
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(f);
		if (f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
		{
			return fileNameWithoutExtension;
		}
		string[] array = new string[2] { "+hidr", "+hifr" };
		foreach (string text in array)
		{
			if (fileNameWithoutExtension.EndsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				string text2 = fileNameWithoutExtension;
				int length = text.Length;
				string text3 = text2.Substring(0, text2.Length - length);
				if (!b.Has(text3 + ".ydr") && !b.Has(text3 + ".yft"))
				{
					return null;
				}
				return text3;
			}
		}
		return null;
	}

	private static bool UsesTexture(DrawableBase d, string tn)
	{
		ShaderFX[] array = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		for (int i = 0; i < array.Length; i++)
		{
			ShaderParameter[] array2 = array[i]?.ParametersList?.Parameters ?? Array.Empty<ShaderParameter>();
			for (int j = 0; j < array2.Length; j++)
			{
				if (array2[j]?.Data is TextureBase textureBase && string.Equals(textureBase.Name, tn, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
		}
		return false;
	}

	internal static bool IsCloth(FragType? f)
	{
		if (f != null)
		{
			if (f.DrawableCloth == null)
			{
				EnvironmentCloth[] array = f.Cloths?.data_items;
				if (array != null)
				{
					return array.Length > 0;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	internal static int ClothEditsToDictionary(ArenaBase b, Dictionary<string, ArenaTexEdit> textures, List<string> warnings)
	{
		Dictionary<string, ModelLook?> looks = new Dictionary<string, ModelLook>(StringComparer.OrdinalIgnoreCase);
		List<(string, string, string, string)> list = new List<(string, string, string, string)>();
		foreach (string item5 in textures.Keys.OrderBy((string k) => k, StringComparer.Ordinal))
		{
			string text = BaseName(item5);
			var (text2, text3) = SplitKey(text);
			if (text3 != null && b.Has(text3 + ".yft"))
			{
				ModelLook modelLook = Look(text3 + ".yft");
				if (modelLook != null && modelLook.Cloth && modelLook.Uses.Contains(text2) && !modelLook.Own.Contains(text2))
				{
					string text4 = item5;
					int length = text.Length;
					list.Add((item5, text2, text3, text4.Substring(length, text4.Length - length)));
				}
			}
		}
		if (list.Count == 0)
		{
			return 0;
		}
		Dictionary<string, List<(string, bool)>> dictionary = new Dictionary<string, List<(string, bool)>>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> source = list.Select(((string key, string tex, string owner, string suffix) m) => m.tex).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (string item6 in b.Files.Keys.Where((string f) => f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".yft", StringComparison.OrdinalIgnoreCase)))
		{
			ModelLook modelLook2 = Look(item6);
			if (modelLook2 == null)
			{
				continue;
			}
			foreach (string item7 in source.Where(modelLook2.Uses.Contains))
			{
				List<(string, bool)> list4;
				if (!dictionary.TryGetValue(item7, out var value))
				{
					List<(string, bool)> list2 = (dictionary[item7] = new List<(string, bool)>());
					list4 = list2;
				}
				else
				{
					list4 = value;
				}
				list4.Add((item6, modelLook2.Cloth));
			}
		}
		int num = 0;
		foreach (var item8 in list)
		{
			string item = item8.Item1;
			string item2 = item8.Item2;
			string item3 = item8.Item3;
			string item4 = item8.Item4;
			List<string> list5 = (dictionary.TryGetValue(item2, out var value2) ? value2 : new List<(string, bool)>()).Where(((string file, bool cloth) x) => !x.cloth).Select(((string file, bool cloth) x) => x.file).ToList();
			if (list5.Count > 0)
			{
				warnings.Add($"{item2}@{item3}: ткань берёт текстуру из общего словаря, его правка перекрасила бы и {string.Join(", ", list5.Take(5))} - не применена");
				continue;
			}
			ArenaTexEdit value3 = textures[item];
			textures.Remove(item);
			string text5 = item2 + item4;
			if (textures.TryGetValue(text5, out ArenaTexEdit value4))
			{
				if (JsonSerializer.Serialize(value4) != JsonSerializer.Serialize(value3))
				{
					warnings.Add(item2 + ": у тканей разные правки, а словарь один - взята " + text5);
				}
			}
			else
			{
				textures[text5] = value3;
				num++;
			}
		}
		return num;
		ModelLook? Look(string file)
		{
			if (looks.TryGetValue(file, out ModelLook value5))
			{
				return value5;
			}
			Dictionary<string, ModelLook?> dictionary2 = looks;
			byte[] array = b.Read(file);
			return dictionary2[file] = ((array != null) ? ModelLook.Of(file, array) : null);
		}
	}

	private static byte[]? EmbedTexture(ArenaBase b, byte[] src, string tn, Dictionary<string, List<string>> texIndex, Dictionary<string, Texture?>? found = null, string? sceneArch = null, bool yft = false)
	{
		if (!texIndex.TryGetValue(tn, out List<string> files))
		{
			if (sceneArch == null)
			{
				return null;
			}
			files = new List<string>();
		}
		YftFile yftFile = null;
		YdrFile ydrFile = null;
		if (yft)
		{
			yftFile = new YftFile();
			yftFile.Load(src);
		}
		else
		{
			ydrFile = new YdrFile();
			ydrFile.Load(src);
		}
		DrawableBase model = ((!yft) ? ((DrawableBase)ydrFile.Drawable) : ((DrawableBase)(yftFile.Fragment?.Drawable)));
		Texture value;
		if (found == null)
		{
			value = Search();
		}
		else
		{
			lock (found)
			{
				if (!found.TryGetValue(tn, out value))
				{
					value = (found[tn] = Search());
				}
			}
		}
		if (value == null)
		{
			return null;
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_map_own_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(yft ? YftXml.GetXml(yftFile, text) : YdrXml.GetXml(ydrFile, text));
			XmlElement xmlElement = ((yft ? ((xmlDocument.DocumentElement.SelectSingleNode("Drawable") as XmlElement) ?? throw new InvalidDataException("у фрагмента нет модели")) : xmlDocument.DocumentElement).SelectSingleNode("ShaderGroup") as XmlElement) ?? throw new InvalidDataException("нет ShaderGroup");
			XmlElement xmlElement2 = xmlElement.SelectSingleNode("TextureDictionary") as XmlElement;
			if (xmlElement2 == null)
			{
				xmlElement2 = xmlDocument.CreateElement("TextureDictionary");
				xmlElement.PrependChild(xmlElement2);
			}
			StringBuilder stringBuilder = new StringBuilder();
			value.WriteXml(stringBuilder, 0, text);
			XmlElement xmlElement3 = xmlDocument.CreateElement("Item");
			xmlElement3.InnerXml = stringBuilder.ToString();
			xmlElement2.AppendChild(xmlElement3);
			byte[] data = XmlMeta.GetData(xmlDocument, yft ? MetaFormat.Yft : MetaFormat.Ydr, text);
			return (data != null && data.Length > 0) ? data : null;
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
		Texture? Search()
		{
			foreach (string item in from f in files
				where f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)
				orderby (!f.Contains("+hi", StringComparison.OrdinalIgnoreCase)) ? 1 : 0
				select f)
			{
				byte[] array = b.Read(item);
				if (array != null)
				{
					YtdFile ytdFile = new YtdFile();
					ytdFile.Load(array);
					Texture texture2 = ytdFile.TextureDict?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase));
					if (texture2 != null)
					{
						return texture2;
					}
				}
			}
			if (sceneArch == null)
			{
				return null;
			}
			foreach (string item2 in files.Where((string f) => f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase)))
			{
				byte[] array2 = b.Read(item2);
				if (array2 != null)
				{
					YdrFile ydrFile2 = new YdrFile();
					ydrFile2.Load(array2);
					Texture texture3 = ydrFile2.Drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase));
					if (texture3 != null)
					{
						return texture3;
					}
				}
			}
			return SceneTextureCopy(b, sceneArch, tn, model);
		}
	}

	private static byte[]? CloneWithOwnTexture(ArenaBase b, ArenaClone c, Dictionary<string, List<string>> texIndex)
	{
		byte[] array = b.Read(c.Src + ".ydr");
		if (array == null)
		{
			return null;
		}
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(array);
		Texture[] array2 = ydrFile.Drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items;
		List<Texture> list = new List<Texture>();
		Dictionary<string, YtdFile> dictionary = new Dictionary<string, YtdFile>(StringComparer.OrdinalIgnoreCase);
		foreach (string tn in c.AllTex())
		{
			if ((array2 != null && array2.Any((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase))) || list.Any((Texture t) => string.Equals(t.Name, tn, StringComparison.OrdinalIgnoreCase)) || !texIndex.TryGetValue(tn, out List<string> value))
			{
				continue;
			}
			foreach (string item in value.Where((string f) => f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)))
			{
				if (!dictionary.TryGetValue(item, out var value2))
				{
					value2 = null;
					byte[] array3 = b.Read(item);
					if (array3 != null)
					{
						value2 = new YtdFile();
						value2.Load(array3);
					}
					dictionary[item] = value2;
				}
				Texture texture = value2?.TextureDict?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase));
				if (texture != null)
				{
					list.Add(texture);
					break;
				}
			}
		}
		if (list.Count == 0)
		{
			return null;
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_own_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			XmlElement xmlElement = (xmlDocument.DocumentElement.SelectSingleNode("ShaderGroup") as XmlElement) ?? throw new InvalidDataException("нет ShaderGroup");
			XmlElement xmlElement2 = xmlElement.SelectSingleNode("TextureDictionary") as XmlElement;
			if (xmlElement2 == null)
			{
				xmlElement2 = xmlDocument.CreateElement("TextureDictionary");
				xmlElement.PrependChild(xmlElement2);
			}
			foreach (Texture item2 in list)
			{
				StringBuilder stringBuilder = new StringBuilder();
				item2.WriteXml(stringBuilder, 0, text);
				XmlElement xmlElement3 = xmlDocument.CreateElement("Item");
				xmlElement3.InnerXml = stringBuilder.ToString();
				xmlElement2.AppendChild(xmlElement3);
			}
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("модель не собралась");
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

	private static byte[] AnimScreenShaders(byte[] ydr, List<int> shaderIdx)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_scr_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(ydr);
			XmlDocument doc = new XmlDocument();
			doc.LoadXml(YdrXml.GetXml(ydrFile, text));
			List<XmlElement> list = doc.DocumentElement.SelectNodes("ShaderGroup/Shaders/Item").Cast<XmlElement>().ToList();
			foreach (int item in shaderIdx)
			{
				XmlElement prms;
				if (item >= 0 && item < list.Count)
				{
					XmlElement xmlElement = list[item];
					prms = (xmlElement.SelectSingleNode("Parameters") as XmlElement) ?? throw new InvalidDataException(Loc.T("error.arena.shaderNoParams"));
					XmlElement obj = (prms.SelectSingleNode("Item[@name='DiffuseSampler']") as XmlElement) ?? throw new InvalidDataException(Loc.T("error.arena.screenNoTexture"));
					if (xmlElement.SelectSingleNode("Name") is XmlElement xmlElement2)
					{
						xmlElement2.InnerText = "emissive";
					}
					if (xmlElement.SelectSingleNode("FileName") is XmlElement xmlElement3)
					{
						xmlElement3.InnerText = "emissive.sps";
					}
					if (xmlElement.SelectSingleNode("RenderBucket") is XmlElement xmlElement4)
					{
						xmlElement4.SetAttribute("value", "0");
					}
					XmlElement newChild = (XmlElement)obj.CloneNode(deep: true);
					prms.RemoveAll();
					prms.AppendChild(newChild);
					Vec("matMaterialColorScale", "1", "0", "0", "1");
					Vec("HardAlphaBlend", "1", "0", "0", "0");
					Vec("useTessellation", "0", "0", "0", "0");
					Vec("emissiveMultiplier", "10", "0", "0", "0");
					Vec("globalAnimUV1", "0", "1", "0", "0");
					Vec("globalAnimUV0", "1", "0", "0", "0");
				}
				void Vec(string name, string x, string yv, string z, string w)
				{
					XmlElement xmlElement5 = doc.CreateElement("Item");
					xmlElement5.SetAttribute("name", name);
					xmlElement5.SetAttribute("type", "Vector");
					xmlElement5.SetAttribute("x", x);
					xmlElement5.SetAttribute("y", yv);
					xmlElement5.SetAttribute("z", z);
					xmlElement5.SetAttribute("w", w);
					prms.AppendChild(xmlElement5);
				}
			}
			byte[] data = XmlMeta.GetData(doc, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException(Loc.T("error.arena.screenModelNotBuilt"));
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

	private static void AddUvClip(XmlDocument doc, string arch, VideoUse u)
	{
		uint num = JenkHash.GenHash(arch) + 1 + (uint)u.Shader;
		uint num2 = JenkHash.GenHash($"{arch}_uv_{u.Shader}_miami");
		XmlNode xmlNode = doc.SelectSingleNode("/ClipDictionary/Clips");
		XmlNode xmlNode2 = doc.SelectSingleNode("/ClipDictionary/Animations");
		foreach (XmlNode item in xmlNode.SelectNodes("Item").Cast<XmlNode>().ToList())
		{
			string text = item.SelectSingleNode("Hash")?.InnerText?.Trim() ?? "";
			uint num3;
			if (!text.StartsWith("hash_", StringComparison.OrdinalIgnoreCase))
			{
				num3 = JenkHash.GenHash(text.ToLowerInvariant());
			}
			else
			{
				string text2 = text;
				num3 = Convert.ToUInt32(text2.Substring(5, text2.Length - 5), 16);
			}
			if (num3 != num)
			{
				continue;
			}
			string text3 = item.SelectSingleNode("AnimationHash")?.InnerText?.Trim();
			xmlNode.RemoveChild(item);
			foreach (XmlNode item2 in xmlNode2.SelectNodes("Item").Cast<XmlNode>().ToList())
			{
				if (item2.SelectSingleNode("Hash")?.InnerText?.Trim() == text3)
				{
					xmlNode2.RemoveChild(item2);
				}
			}
		}
		ArenaTexEdit video = u.Video;
		int num4 = Math.Max(1, video.Cols);
		int num5 = Math.Max(1, video.Rows);
		int num6 = Math.Clamp(video.Frames, 2, num4 * num5);
		double fps = video.Fps;
		double num7 = ((fps > 1.0 && fps <= 60.0) ? video.Fps : 24.0);
		double num8 = u.U1 - u.U0;
		double num9 = u.V1 - u.V0;
		double num10 = 1.0 / (double)num4 / num8;
		double num11 = 1.0 / (double)num5 / num9;
		int num12 = Math.Clamp(60000 / num6, 8, 256);
		if ((num6 * num12 - 1) % 1024 == 0)
		{
			num12--;
		}
		int num13 = num6 * num12;
		int[] array = new int[num13];
		int[] array2 = new int[num13];
		for (int i = 0; i < num13; i++)
		{
			int num14 = i / num12;
			array[i] = num14 % num4;
			array2[i] = num14 / num4;
		}
		num7 *= (double)num12;
		StringBuilder stringBuilder = new StringBuilder();
		for (int j = 0; j < num13 - 1; j += 1024)
		{
			int num15 = Math.Min(1025, num13 - j);
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(51, 1, stringBuilder2);
			handler.AppendLiteral("<Item><Hash /><FrameCount value=\"");
			handler.AppendFormatted(num15);
			handler.AppendLiteral("\" /><SequenceData>");
			StringBuilder stringBuilder3 = stringBuilder2.Append(ref handler);
			StringBuilder.AppendInterpolatedStringHandler handler2 = new StringBuilder.AppendInterpolatedStringHandler(34, 3, stringBuilder3);
			handler2.AppendLiteral("<Item><Channels>");
			handler2.AppendFormatted(Static(num10));
			handler2.AppendFormatted(Static(0.0));
			handler2.AppendFormatted(Track(array, j, num15, num4, (0.0 - u.U0) * num10));
			handler2.AppendLiteral("</Channels></Item>");
			StringBuilder stringBuilder4 = stringBuilder3.Append(ref handler2);
			StringBuilder.AppendInterpolatedStringHandler handler3 = new StringBuilder.AppendInterpolatedStringHandler(34, 3, stringBuilder4);
			handler3.AppendLiteral("<Item><Channels>");
			handler3.AppendFormatted(Static(0.0));
			handler3.AppendFormatted(Static(num11));
			handler3.AppendFormatted(Track(array2, j, num15, num5, (0.0 - u.V0) * num11));
			handler3.AppendLiteral("</Channels></Item>");
			stringBuilder4.Append(ref handler3).Append("</SequenceData></Item>");
		}
		double x = (double)(num13 - 1) / 24.0;
		string innerXml = $"<Item><Hash>{H(num)}</Hash><Name>pack:/{arch}_uv_{u.Shader}.clip</Name><Type value=\"Animation\" /><Unknown30 value=\"0\" /><Tags /><Properties /><AnimationHash>{H(num2)}</AnimationHash><StartTime value=\"0\" /><EndTime value=\"{F(x)}\" /><Rate value=\"{F(num7 / 24.0)}\" /></Item>";
		string innerXml2 = $"<Item><Hash>{H(num2)}</Hash><Unknown10 value=\"0\" /><FrameCount value=\"{num13}\" /><SequenceFrameLimit value=\"{1024}\" /><Duration value=\"{F(x)}\" /><Unknown1C>{H(num2 + 1)}</Unknown1C>" + "<BoneIds><Item><BoneId value=\"0\" /><Track value=\"17\" /><Unk0 value=\"0\" /></Item><Item><BoneId value=\"0\" /><Track value=\"18\" /><Unk0 value=\"0\" /></Item></BoneIds>" + $"<Sequences>{stringBuilder}</Sequences></Item>";
		XmlDocumentFragment xmlDocumentFragment = doc.CreateDocumentFragment();
		xmlDocumentFragment.InnerXml = innerXml;
		xmlNode.AppendChild(xmlDocumentFragment);
		XmlDocumentFragment xmlDocumentFragment2 = doc.CreateDocumentFragment();
		xmlDocumentFragment2.InnerXml = innerXml2;
		xmlNode2.AppendChild(xmlDocumentFragment2);
		static string F(double num16)
		{
			return num16.ToString("0.#########", CultureInfo.InvariantCulture);
		}
		static string H(uint num16)
		{
			return "hash_" + num16.ToString("X8");
		}
		static string Static(double x2)
		{
			return "<Item><Type value=\"StaticFloat\" /><Value value=\"" + F(x2) + "\" /></Item>";
		}
		static string Track(int[] cells, int from, int count, int div, double off)
		{
			int num16 = cells[from];
			bool flag = true;
			for (int k = from + 1; (k < from + count) & flag; k++)
			{
				flag = cells[k] == num16;
			}
			if (flag)
			{
				return Static((double)num16 / (double)div + off);
			}
			StringBuilder stringBuilder5 = new StringBuilder();
			stringBuilder5.Append("<Item><Type value=\"QuantizeFloat\" /><Quantum value=\"").Append(F(1.0 / (double)div)).Append("\" /><Offset value=\"")
				.Append(F(off))
				.Append("\" /><Values>");
			for (int l = from; l < from + count; l++)
			{
				if (l > from)
				{
					stringBuilder5.Append(' ');
				}
				stringBuilder5.Append(F((double)cells[l] / (double)div + off));
			}
			stringBuilder5.Append("</Values></Item>");
			return stringBuilder5.ToString();
		}
	}

	public static int PlanarUv(DrawableBase dr, int meshIndex)
	{
		List<LevelMesh> list = SceneMeshes(dr);
		if (meshIndex < 0 || meshIndex >= list.Count)
		{
			return 0;
		}
		return PlanarUvMesh(list[meshIndex]);
	}

	private static int PlanarUvMesh(LevelMesh mesh)
	{
		VertexData vd = mesh.Geom.VertexData;
		if (((vd.Info.Flags >> 6) & 1) == 0)
		{
			return 0;
		}
		VertexComponentType type = vd.Info.GetComponentType(6);
		if (type != VertexComponentType.Float2 && type != VertexComponentType.Half2)
		{
			return 0;
		}
		ushort[] idx = mesh.Idx;
		List<(int, int, int, global::System.Numerics.Vector3, float)> list = new List<(int, int, int, global::System.Numerics.Vector3, float)>();
		for (int i = 0; i + 2 < idx.Length; i += 3)
		{
			int num = idx[i];
			int num2 = idx[i + 1];
			int num3 = idx[i + 2];
			if (num >= mesh.Pos.Length || num2 >= mesh.Pos.Length || num3 >= mesh.Pos.Length)
			{
				continue;
			}
			var (num4, num5) = Get(num);
			var (num6, num7) = Get(num2);
			var (num8, num9) = Get(num3);
			if (!(Math.Abs(num4 - num6) + Math.Abs(num4 - num8) + Math.Abs(num5 - num7) + Math.Abs(num5 - num9) > 1E-05f))
			{
				global::System.Numerics.Vector3 vector = mesh.Pos[num];
				global::System.Numerics.Vector3 vector2 = mesh.Pos[num2];
				global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Cross(vector2: mesh.Pos[num3] - vector, vector1: vector2 - vector);
				float num10 = value.Length() / 2f;
				if (num10 > 1E-09f)
				{
					list.Add((num, num2, num3, global::System.Numerics.Vector3.Normalize(value), num10));
				}
			}
		}
		double num11 = list.Sum(((int a, int b, int c, global::System.Numerics.Vector3 n, float area) t) => Math.Abs(t.n.X) * t.area);
		double num12 = list.Sum(((int a, int b, int c, global::System.Numerics.Vector3 n, float area) t) => Math.Abs(t.n.Y) * t.area);
		global::System.Numerics.Vector3 axis = ((num11 > num12) ? global::System.Numerics.Vector3.UnitX : global::System.Numerics.Vector3.UnitY);
		HashSet<int> hashSet = new HashSet<int>(list.Where(((int a, int b, int c, global::System.Numerics.Vector3 n, float area) t) => Math.Abs(global::System.Numerics.Vector3.Dot(t.n, axis)) > 0.5f).SelectMany(((int a, int b, int c, global::System.Numerics.Vector3 n, float area) t) => new int[3] { t.a, t.b, t.c }));
		for (int num13 = 0; num13 < vd.VertexCount; num13++)
		{
			if (!hashSet.Contains(num13))
			{
				Set(num13, 0.5f, 63f / 64f);
			}
		}
		int num14 = 0;
		float[] array = new float[2] { 1f, -1f };
		foreach (float num16 in array)
		{
			global::System.Numerics.Vector3 nrm = axis * num16;
			global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Cross(-nrm, global::System.Numerics.Vector3.UnitZ);
			List<(int, int, int, global::System.Numerics.Vector3, float)> list2 = list.Where(((int a, int b, int c, global::System.Numerics.Vector3 n, float area) t) => global::System.Numerics.Vector3.Dot(t.n, nrm) > 0.5f).ToList();
			if (list2.Count == 0)
			{
				continue;
			}
			float num17 = float.MaxValue;
			float num18 = float.MinValue;
			float num19 = float.MaxValue;
			float num20 = float.MinValue;
			List<int> list3 = list2.SelectMany(((int a, int b, int c, global::System.Numerics.Vector3 n, float area) t) => new int[3] { t.a, t.b, t.c }).Distinct().ToList();
			foreach (int item in list3)
			{
				global::System.Numerics.Vector3 vector4 = mesh.Pos[item];
				float val = vector4.X * vector3.X + vector4.Y * vector3.Y + vector4.Z * vector3.Z;
				num17 = Math.Min(num17, val);
				num18 = Math.Max(num18, val);
				num19 = Math.Min(num19, vector4.Z);
				num20 = Math.Max(num20, vector4.Z);
			}
			if (!(num18 > num17) || !(num20 > num19))
			{
				continue;
			}
			foreach (int item2 in list3)
			{
				global::System.Numerics.Vector3 vector5 = mesh.Pos[item2];
				float num21 = vector5.X * vector3.X + vector5.Y * vector3.Y + vector5.Z * vector3.Z;
				Set(item2, (num21 - num17) / (num18 - num17), (num20 - vector5.Z) / (num20 - num19) * (31f / 32f));
				num14++;
			}
		}
		return num14;
		(float u, float v) Get(int v)
		{
			if (type == VertexComponentType.Float2)
			{
				SharpDX.Vector2 vector6 = vd.GetVector2(v, 6);
				return (u: vector6.X, v: vector6.Y);
			}
			Half2 half = vd.GetHalf2(v, 6);
			return (u: half.X, v: half.Y);
		}
		void Set(int v2, float u, float v)
		{
			if (type == VertexComponentType.Float2)
			{
				vd.SetVector2(v2, 6, new SharpDX.Vector2(u, v));
			}
			else
			{
				vd.SetHalf2(v2, 6, new Half2(u, v));
			}
		}
	}

	public static List<DrawableGeometry> SceneGeometries(DrawableBase dr)
	{
		List<DrawableGeometry> list = new List<DrawableGeometry>();
		DrawableModel[] array = ArenaSceneExporter.HighestModels(dr);
		for (int i = 0; i < array.Length; i++)
		{
			DrawableGeometry[] array2 = array[i].Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array2)
			{
				VertexData vertexData = drawableGeometry?.VertexData;
				if (vertexData?.VertexBytes != null && drawableGeometry.IndexBuffer?.Indices != null && vertexData.Info != null)
				{
					int stride = vertexData.Info.Stride;
					if (stride > 0 && (long)vertexData.VertexCount * (long)stride <= vertexData.VertexBytes.Length && (vertexData.Info.Flags & 1) != 0)
					{
						list.Add(drawableGeometry);
					}
				}
			}
		}
		return list;
	}

	public static int FixUv(DrawableBase dr, int meshIndex, List<double[]> fixes)
	{
		List<LevelMesh> list = SceneMeshes(dr);
		if (meshIndex < 0 || meshIndex >= list.Count)
		{
			return 0;
		}
		return FixUvMesh(list[meshIndex], fixes, lower: false);
	}

	private static int FixUvMesh(LevelMesh mesh, List<double[]> fixes, bool lower, IReadOnlyList<UvTwin>? twins = null)
	{
		DrawableGeometry geom = mesh.Geom;
		VertexData vd = geom.VertexData;
		if (((vd.Info.Flags >> 6) & 1) == 0)
		{
			return 0;
		}
		VertexComponentType type = vd.Info.GetComponentType(6);
		if (type != VertexComponentType.Float2 && type != VertexComponentType.Half2)
		{
			return 0;
		}
		int vertexCount = vd.VertexCount;
		int num = 0;
		foreach (List<int> item5 in IndexPieces(geom.IndexBuffer.Indices, vertexCount))
		{
			double num2 = double.MaxValue;
			double num3 = double.MaxValue;
			double num4 = double.MinValue;
			double num5 = double.MinValue;
			foreach (int item6 in item5)
			{
				(float u, float v) tuple = Get(item6);
				float item = tuple.u;
				float item2 = tuple.v;
				num2 = Math.Min(num2, item);
				num3 = Math.Min(num3, item2);
				num4 = Math.Max(num4, item);
				num5 = Math.Max(num5, item2);
			}
			float x0 = float.MaxValue;
			float y0 = float.MaxValue;
			float z0 = float.MaxValue;
			float x1 = float.MinValue;
			float y1 = float.MinValue;
			float z1 = float.MinValue;
			foreach (int item7 in item5)
			{
				global::System.Numerics.Vector3 vector = mesh.Pos[item7];
				x0 = Math.Min(x0, vector.X);
				y0 = Math.Min(y0, vector.Y);
				z0 = Math.Min(z0, vector.Z);
				x1 = Math.Max(x1, vector.X);
				y1 = Math.Max(y1, vector.Y);
				z1 = Math.Max(z1, vector.Z);
			}
			double num6 = Math.Max(1E-09, (num4 - num2) * (num5 - num3));
			double[] array = null;
			double num7 = 0.0;
			foreach (double[] fix in fixes)
			{
				if (fix.Length >= 8 && InBox(fix))
				{
					(double su, double sv) tuple2 = FixShift(fix);
					double item3 = tuple2.su;
					double item4 = tuple2.sv;
					double num8 = Math.Min(num4 - item3, fix[2]) - Math.Max(num2 - item3, fix[0]);
					double num9 = Math.Min(num5 - item4, fix[3]) - Math.Max(num3 - item4, fix[1]);
					double num10 = ((num8 <= 0.0 || num9 <= 0.0) ? 0.0 : (num8 * num9 / num6));
					if ((num4 - num2) * (num5 - num3) < 1E-09)
					{
						double num11 = (num2 + num4) / 2.0 - item3;
						double num12 = (num3 + num5) / 2.0 - item4;
						num10 = ((num11 >= fix[0] - 0.0001 && num11 <= fix[2] + 0.0001 && num12 >= fix[1] - 0.0001 && num12 <= fix[3] + 0.0001) ? 1 : 0);
					}
					double num13 = (fix[2] - fix[0]) * (fix[3] - fix[1]);
					double num14 = ((num8 <= 0.0 || num9 <= 0.0) ? 0.0 : (num8 * num9));
					double num15 = num14 / Math.Max(1E-09, num6 + num13 - num14);
					if (!(num10 < 0.6) && num10 + num15 > num7)
					{
						num7 = num10 + num15;
						array = fix;
					}
				}
			}
			if (array == null)
			{
				if (lower)
				{
					num += FixUvVerts(mesh, item5, fixes, Get, Set, twins);
				}
				continue;
			}
			double num16 = array[2] - array[0];
			double num17 = array[3] - array[1];
			if (num16 <= 0.0 || num17 <= 0.0)
			{
				continue;
			}
			var (num18, num19) = FixShift(array);
			foreach (int item8 in item5)
			{
				if (!lower || !NearerTwin(mesh.Pos[item8], array, twins))
				{
					var (num20, num21) = Get(item8);
					Set(item8, (float)(array[4] + ((double)num20 - num18 - array[0]) * (array[6] - array[4]) / num16), (float)(array[5] + ((double)num21 - num19 - array[1]) * (array[7] - array[5]) / num17));
					num++;
				}
			}
			bool InBox(double[] f)
			{
				if (f.Length >= 14)
				{
					return InFixBox(f, new global::System.Numerics.Vector3(x0, y0, z0), new global::System.Numerics.Vector3(x1, y1, z1), lower ? BoxSlack(f) : 0.02);
				}
				return true;
			}
		}
		return num;
		(float u, float v) Get(int i)
		{
			if (type == VertexComponentType.Float2)
			{
				SharpDX.Vector2 vector2 = vd.GetVector2(i, 6);
				return (u: vector2.X, v: vector2.Y);
			}
			Half2 half = vd.GetHalf2(i, 6);
			return (u: half.X, v: half.Y);
		}
		void Set(int i, float u, float v)
		{
			if (type == VertexComponentType.Float2)
			{
				vd.SetVector2(i, 6, new SharpDX.Vector2(u, v));
			}
			else
			{
				vd.SetHalf2(i, 6, new Half2(u, v));
			}
		}
	}

	public static int HideParts(DrawableBase dr, int meshIndex, List<double[]> boxes)
	{
		List<LevelMesh> list = SceneMeshes(dr);
		if (meshIndex < 0 || meshIndex >= list.Count)
		{
			return 0;
		}
		List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> gone = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
		int num = HidePartsMesh(list[meshIndex], boxes, gone);
		if (num > 0)
		{
			HideLowerLike(dr, gone);
		}
		return num;
	}

	private static int HidePartsMesh(LevelMesh mesh, List<double[]> boxes, List<(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c)>? gone)
	{
		int num = mesh.Pos.Length;
		ushort[] idx = mesh.Idx;
		int[] parent = new int[num];
		for (int i = 0; i < num; i++)
		{
			parent[i] = i;
		}
		for (int j = 0; j + 2 < idx.Length; j += 3)
		{
			if (idx[j] < num && idx[j + 1] < num && idx[j + 2] < num)
			{
				int num2 = Find(idx[j]);
				parent[Find(idx[j + 1])] = num2;
				parent[Find(idx[j + 2])] = Find(num2);
			}
		}
		Dictionary<int, global::System.Numerics.Vector3> lo = new Dictionary<int, global::System.Numerics.Vector3>();
		Dictionary<int, global::System.Numerics.Vector3> hi = new Dictionary<int, global::System.Numerics.Vector3>();
		for (int k = 0; k < num; k++)
		{
			global::System.Numerics.Vector3 vector = mesh.Pos[k];
			int key = Find(k);
			lo[key] = (lo.TryGetValue(key, out var value) ? global::System.Numerics.Vector3.Min(value, vector) : vector);
			hi[key] = (hi.TryGetValue(key, out var value2) ? global::System.Numerics.Vector3.Max(value2, vector) : vector);
		}
		int num3 = 0;
		for (int l = 0; l + 2 < idx.Length; l += 3)
		{
			if (idx[l] < num && Inside(Find(idx[l])))
			{
				if (gone != null && mesh.Live(l))
				{
					gone.Add((mesh.Pos[idx[l]], mesh.Pos[idx[l + 1]], mesh.Pos[idx[l + 2]]));
				}
				idx[l + 1] = idx[l];
				idx[l + 2] = idx[l];
				num3++;
			}
		}
		return num3;
		int Find(int x)
		{
			while (parent[x] != x)
			{
				parent[x] = parent[parent[x]];
				x = parent[x];
			}
			return x;
		}
		bool Inside(int r)
		{
			return boxes.Any((double[] f) => f.Length >= 6 && (double)lo[r].X >= f[0] - 0.02 && (double)lo[r].Y >= f[1] - 0.02 && (double)lo[r].Z >= f[2] - 0.02 && (double)hi[r].X <= f[3] + 0.02 && (double)hi[r].Y <= f[4] + 0.02 && (double)hi[r].Z <= f[5] + 0.02);
		}
	}

	public static ModelMesh ReadModelMesh(byte[] b)
	{
		if (b.Length < 12 || b[0] != 65 || b[1] != 77 || b[2] != 79 || b[3] != 68)
		{
			throw new InvalidDataException(Loc.T("error.arena.notModelMesh"));
		}
		if (BitConverter.ToUInt32(b, 4) != 1)
		{
			throw new InvalidDataException(Loc.T("error.arena.modelMeshVersion"));
		}
		int num = (int)BitConverter.ToUInt32(b, 8);
		if (num < 1 || num > 64)
		{
			throw new InvalidDataException(Loc.T("error.arena.modelMeshBroken"));
		}
		long num2 = 12L;
		long num3 = 0L;
		ModelMesh modelMesh = new ModelMesh();
		for (int i = 0; i < num; i++)
		{
			if (num2 + 8 > b.Length)
			{
				throw new InvalidDataException(Loc.T("error.arena.modelMeshBroken"));
			}
			long num4 = BitConverter.ToUInt32(b, (int)num2);
			long num5 = BitConverter.ToUInt32(b, (int)num2 + 4);
			num2 += 8;
			if (num4 < 3 || num4 > 65535 || num5 < 3 || num5 % 3 != 0L || num2 + num4 * 32 + num5 * 4 > b.Length)
			{
				throw new InvalidDataException(Loc.T("error.arena.modelMeshBroken"));
			}
			num3 += num5 / 3;
			float[] array = new float[num4 * 8];
			Buffer.BlockCopy(b, (int)num2, array, 0, (int)(num4 * 32));
			num2 += num4 * 32;
			uint[] array2 = new uint[num5];
			Buffer.BlockCopy(b, (int)num2, array2, 0, (int)(num5 * 4));
			num2 += num5 * 4;
			float[] array3 = array;
			foreach (float num6 in array3)
			{
				if (!float.IsFinite(num6) || Math.Abs(num6) > 1000f)
				{
					throw new InvalidDataException(Loc.T("error.arena.modelMeshBroken"));
				}
			}
			uint[] array4 = array2;
			for (int j = 0; j < array4.Length; j++)
			{
				if (array4[j] >= num4)
				{
					throw new InvalidDataException(Loc.T("error.arena.modelMeshBroken"));
				}
			}
			modelMesh.Groups.Add((array, array2));
		}
		if (num2 != b.Length || num3 > 400000)
		{
			throw new InvalidDataException(Loc.T("error.arena.modelMeshBroken"));
		}
		return modelMesh;
	}

	internal static (ModelMesh Mesh, List<string> Textures) AddedMesh(ArenaAdd a, byte[] blob, Func<string, byte[]?> image, List<string>? warnings = null)
	{
		ModelMesh modelMesh = ReadModelMesh(blob);
		List<ArenaAdd> layers = a.Layers;
		if (layers == null || layers.Count <= 0)
		{
			return (Mesh: modelMesh, Textures: a.Textures);
		}
		List<string> list = (from g in Enumerable.Range(0, modelMesh.Groups.Count)
			select (g >= a.Textures.Count) ? "" : a.Textures[g]).ToList();
		foreach (ArenaAdd layer in a.Layers)
		{
			string text = (string.IsNullOrWhiteSpace(layer.Label) ? layer.Name : layer.Label);
			try
			{
				double[] at = layer.At;
				if (at == null || at.Length != 3)
				{
					goto IL_00cd;
				}
				byte[] array = image(layer.Mesh);
				if (array == null)
				{
					goto IL_00cd;
				}
				ModelMesh modelMesh2 = ReadModelMesh(array);
				float num = (float)layer.At[0];
				float num2 = (float)layer.At[1];
				float num3 = (float)layer.At[2];
				for (int num4 = 0; num4 < modelMesh2.Groups.Count; num4++)
				{
					(float[] Verts, uint[] Idx) tuple = modelMesh2.Groups[num4];
					float[] item = tuple.Verts;
					uint[] item2 = tuple.Idx;
					float[] array2 = (float[])item.Clone();
					for (int num5 = 0; num5 + 7 < array2.Length; num5 += 8)
					{
						array2[num5] += num;
						array2[num5 + 1] += num2;
						array2[num5 + 2] += num3;
					}
					modelMesh.Groups.Add((array2, item2));
					list.Add((num4 < layer.Textures.Count) ? layer.Textures[num4] : "");
				}
				continue;
				IL_00cd:
				warnings?.Add(text + ": нет сетки наклейки");
			}
			catch (Exception ex)
			{
				warnings?.Add(text + ": " + ex.Message);
			}
		}
		return (Mesh: modelMesh, Textures: list);
	}

	private static int BuildReplacements(ArenaBase b, ArenaRecipe r, Func<string, byte[]?> image, string outDir, Report rep, YtypDocs docs)
	{
		int num = 0;
		foreach (ArenaReplace item in r.Replace ?? new List<ArenaReplace>())
		{
			try
			{
				if (string.IsNullOrWhiteSpace(item.Name) || item.Name.Any((char ch) => !char.IsAsciiLetterOrDigit(ch) && ch != '_') || item.Keys.Count == 0)
				{
					continue;
				}
				byte[] array = image(item.Mesh);
				if (array == null)
				{
					rep.Warnings.Add(item.Arch + ": нет сетки своей модели");
					continue;
				}
				var (bytes, min, max) = ReplacementYdr(ReadModelMesh(array), item, image);
				File.WriteAllBytes(Path.Combine(outDir, item.Name + ".ydr"), bytes);
				rep.Files.Add(item.Name + ".ydr");
				if (!ModelArchetype(b, docs, item.Name, min, max, rep))
				{
					continue;
				}
				HashSet<string> done = RetargetEntities(b, item.Keys, item.Name, docs, notDoor: true);
				foreach (string item2 in item.Keys.Where((string k) => !done.Contains(k)))
				{
					rep.Warnings.Add(item.Arch + ": не найден экземпляр " + item2);
				}
				if (done.Count > 0)
				{
					num++;
				}
			}
			catch (Exception ex)
			{
				rep.Warnings.Add(item.Arch + ": своя модель - " + ex.Message);
			}
		}
		return num;
	}

	private static int BuildAdded(ArenaBase b, List<ArenaAdd> adds, Func<string, byte[]?> image, string outDir, Report rep, YtypDocs docs)
	{
		int num = 0;
		(List<string> warn, string? skip, Exception? error, ModelMesh? mesh, List<string>? textures, global::System.Numerics.Vector3 world, ArenaMlo? mlo, int room, global::System.Numerics.Quaternion rot, global::System.Numerics.Vector3 s)?[] plan = new (List<string>, string, Exception, ModelMesh, List<string>, global::System.Numerics.Vector3, ArenaMlo, int, global::System.Numerics.Quaternion, global::System.Numerics.Vector3)?[adds.Count];
		for (int i = 0; i < adds.Count; i++)
		{
			ArenaAdd arenaAdd = adds[i];
			string text = (string.IsNullOrWhiteSpace(arenaAdd.Label) ? arenaAdd.Name : arenaAdd.Label);
			List<string> list = new List<string>();
			try
			{
				if (string.IsNullOrWhiteSpace(arenaAdd.Name) || arenaAdd.Name.Any((char ch) => !char.IsAsciiLetterOrDigit(ch) && ch != '_'))
				{
					continue;
				}
				double[] at = arenaAdd.At;
				if (at == null || at.Length != 3)
				{
					continue;
				}
				if (b.Has(arenaAdd.Name + ".ydr"))
				{
					plan[i] = (list, text + ": имя " + arenaAdd.Name + " занято в основе", null, null, null, default, null, 0, default, default);
					continue;
				}
				byte[] array = image(arenaAdd.Mesh);
				if (array == null)
				{
					plan[i] = (list, text + ": нет сетки своей модели", null, null, null, default, null, 0, default, default);
					continue;
				}
				(ModelMesh Mesh, List<string> Textures) tuple = AddedMesh(arenaAdd, array, image, list);
				ModelMesh item = tuple.Mesh;
				List<string> item2 = tuple.Textures;
				(global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Vector3 s) tuple2 = ReadOffset(arenaAdd.Offset);
				global::System.Numerics.Vector3 item3 = tuple2.p;
				global::System.Numerics.Quaternion item4 = tuple2.q;
				global::System.Numerics.Vector3 item5 = tuple2.s;
				global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3((float)arenaAdd.At[0], (float)arenaAdd.At[1], (float)arenaAdd.At[2]) + item3;
				double[] probe = arenaAdd.Probe;
				global::System.Numerics.Vector3 world = ((probe != null && probe.Length == 3) ? new global::System.Numerics.Vector3((float)probe[0], (float)probe[1], (float)probe[2]) : vector);
				(ArenaMlo? mlo, int room) tuple3 = PlaceOf(b, world);
				ArenaMlo item6 = tuple3.mlo;
				int item7 = tuple3.room;
				global::System.Numerics.Quaternion value = item6?.Orientation ?? global::System.Numerics.Quaternion.Identity;
				plan[i] = (list, null, null, item, item2, vector, item6, item7, global::System.Numerics.Quaternion.Normalize(global::System.Numerics.Quaternion.Conjugate(value) * item4), item5);
			}
			catch (Exception item8)
			{
				plan[i] = (list, null, item8, null, null, default, null, 0, default, default);
			}
		}
		(byte[] ydr, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max)?[] made = new (byte[], global::System.Numerics.Vector3, global::System.Numerics.Vector3)?[adds.Count];
		Exception?[] failed = new Exception[adds.Count];
		Parallel.For(0, adds.Count, new ParallelOptions
		{
			MaxDegreeOfParallelism = Math.Min(Workers, 6)
		}, (int num3) =>
		{
			(List<string>, string, Exception, ModelMesh, List<string>, global::System.Numerics.Vector3, ArenaMlo, int, global::System.Numerics.Quaternion, global::System.Numerics.Vector3)? tuple6 = plan[num3];
			if (tuple6.HasValue)
			{
				(List<string>, string, Exception, ModelMesh, List<string>, global::System.Numerics.Vector3, ArenaMlo, int, global::System.Numerics.Quaternion, global::System.Numerics.Vector3) valueOrDefault2 = tuple6.GetValueOrDefault();
				ModelMesh item12 = valueOrDefault2.Item4;
				if (item12 != null)
				{
					List<string> item13 = valueOrDefault2.Item5;
					if (item13 != null)
					{
						try
						{
							made[num3] = ModelYdr(item12, adds[num3].Name, item13, global::System.Numerics.Vector3.Zero, valueOrDefault2.Item9, valueOrDefault2.Item10, image, adds[num3].Decal, 2048u, twoSided: true);
						}
						catch (Exception ex3)
						{
							failed[num3] = ex3;
						}
					}
				}
			}
		});
		for (int num2 = 0; num2 < adds.Count; num2++)
		{
			ArenaAdd arenaAdd2 = adds[num2];
			string text2 = (string.IsNullOrWhiteSpace(arenaAdd2.Label) ? arenaAdd2.Name : arenaAdd2.Label);
			try
			{
				(List<string>, string, Exception, ModelMesh, List<string>, global::System.Numerics.Vector3, ArenaMlo, int, global::System.Numerics.Quaternion, global::System.Numerics.Vector3)? tuple4 = plan[num2];
				if (!tuple4.HasValue)
				{
					continue;
				}
				(List<string>, string, Exception, ModelMesh, List<string>, global::System.Numerics.Vector3, ArenaMlo, int, global::System.Numerics.Quaternion, global::System.Numerics.Vector3) valueOrDefault = tuple4.GetValueOrDefault();
				rep.Warnings.AddRange(valueOrDefault.Item1);
				if (valueOrDefault.Item2 != null)
				{
					rep.Warnings.Add(valueOrDefault.Item2);
					continue;
				}
				Exception ex = valueOrDefault.Item3 ?? failed[num2];
				if (ex != null)
				{
					ExceptionDispatchInfo.Capture(ex).Throw();
				}
				global::System.Numerics.Vector3 item9 = valueOrDefault.Item6;
				ArenaMlo item10 = valueOrDefault.Item7;
				int item11 = valueOrDefault.Item8;
				ArenaMlo arenaMlo = item10;
				global::System.Numerics.Vector3 vector2 = item9;
				var (bytes, min, max) = made[num2].Value;
				File.WriteAllBytes(Path.Combine(outDir, arenaAdd2.Name + ".ydr"), bytes);
				if (!rep.Files.Contains(arenaAdd2.Name + ".ydr", StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(arenaAdd2.Name + ".ydr");
				}
				if (ModelArchetype(b, docs, arenaAdd2.Name, min, max, rep))
				{
					if ((arenaMlo != null) ? AddMloEntity(b, docs, arenaMlo, item11, arenaAdd2.Name, global::System.Numerics.Vector3.Transform(vector2 - arenaMlo.Position, global::System.Numerics.Quaternion.Conjugate(arenaMlo.Orientation)), ModelLodDist(min, max)) : AddOutdoorEntity(b, docs, arenaAdd2.Name, vector2, min, max, ModelLodDist(min, max)))
					{
						num++;
					}
					else
					{
						rep.Warnings.Add(text2 + ": некуда поставить модель");
					}
				}
			}
			catch (Exception ex2)
			{
				rep.Warnings.Add(text2 + ": своя модель - " + ex2.Message);
			}
		}
		return num;
	}

	private static bool TryParseKey(string k, out string mlo, out uint arch, out global::System.Numerics.Vector3 pos)
	{
		mlo = "";
		arch = 0u;
		pos = default;
		string[] array = k.Split('|');
		string[] array2 = ((array.Length == 3) ? array[2].Split(',') : Array.Empty<string>());
		if (array2.Length != 3)
		{
			return false;
		}
		float[] array3 = new float[3];
		for (int i = 0; i < 3; i++)
		{
			if (!float.TryParse(array2[i], NumberStyles.Float, CultureInfo.InvariantCulture, out array3[i]))
			{
				return false;
			}
		}
		string text = array[1].Trim();
		uint num;
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			string text2 = text;
			if (uint.TryParse(text2.Substring(2, text2.Length - 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
			{
				num = result;
				goto IL_00c0;
			}
		}
		num = JenkHash.GenHash(text.ToLowerInvariant());
		goto IL_00c0;
		IL_00c0:
		arch = num;
		mlo = array[0].Trim();
		pos = new global::System.Numerics.Vector3(array3[0], array3[1], array3[2]);
		return true;
	}

	private static int BuildCopies(ArenaBase b, ArenaRecipe r, Report rep, YtypDocs docs)
	{
		int num = 0;
		List<ArenaEntity> source = b.Mlos.SelectMany((ArenaMlo m) => m.Entities).Concat(b.Outside).ToList();
		Func<ArenaEntity, float> func = EntityLodDists(b);
		XmlDocument props = null;
		foreach (ArenaCopy c in (r.Copies ?? new List<ArenaCopy>()).Take(100))
		{
			try
			{
				if (!TryParseKey(c.Src, out string smlo, out uint sarch, out global::System.Numerics.Vector3 spos))
				{
					rep.Warnings.Add("копия " + c.Id + ": кривой ключ " + c.Src);
					continue;
				}
				ArenaEntity arenaEntity = source.FirstOrDefault((ArenaEntity x) => x.ArchetypeHash == sarch && x.Mlo.Equals(smlo, StringComparison.OrdinalIgnoreCase) && global::System.Numerics.Vector3.Distance(x.Position, spos) < 0.05f);
				if (arenaEntity == null)
				{
					rep.Warnings.Add("копия " + c.Id + ": не найден экземпляр " + c.Src);
					continue;
				}
				ArenaReplace arenaReplace = r.Replace?.FirstOrDefault((ArenaReplace x) => x.Keys.Contains(c.Src, StringComparer.OrdinalIgnoreCase));
				ArenaObjectEdit arenaObjectEdit = r.Objects?.FirstOrDefault((ArenaObjectEdit x) => x.Keys.Contains(c.Src, StringComparer.OrdinalIgnoreCase));
				string text;
				if (arenaReplace != null && Built(arenaReplace.Name))
				{
					text = arenaReplace.Name;
				}
				else if (arenaObjectEdit != null && Built(arenaObjectEdit.Name))
				{
					text = arenaObjectEdit.Name;
				}
				else
				{
					text = (docs.Recolored.TryGetValue(sarch, out string value) ? value : b.NameOf(sarch));
				}
				if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
				{
					string text2 = text;
					text = "hash_" + text2.Substring(2, text2.Length - 2);
				}
				(global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Vector3 s) tuple = ReadOffset(c.Offset);
				global::System.Numerics.Vector3 item = tuple.p;
				global::System.Numerics.Quaternion item2 = tuple.q;
				global::System.Numerics.Vector3 item3 = tuple.s;
				(global::System.Numerics.Vector3 pos, global::System.Numerics.Quaternion ori, global::System.Numerics.Vector3 scale) tuple2 = MovedPose(arenaEntity, r, c.Src);
				global::System.Numerics.Vector3 item4 = tuple2.pos;
				global::System.Numerics.Quaternion item5 = tuple2.ori;
				global::System.Numerics.Vector3 item6 = tuple2.scale;
				global::System.Numerics.Vector3 vector = item4 + global::System.Numerics.Vector3.Transform(item6 * item, item5);
				global::System.Numerics.Quaternion quaternion = global::System.Numerics.Quaternion.Normalize(item5 * item2);
				global::System.Numerics.Vector3 vector2 = item6 * item3;
				float num2 = (vector2.X + vector2.Y) / 2f;
				float z = vector2.Z;
				float val = 0f;
				float num3 = 2f;
				if (b.Archetypes.TryGetValue(sarch, out Archetype value2))
				{
					CBaseArchetypeDef baseArchetypeDef = value2._BaseArchetypeDef;
					val = baseArchetypeDef.lodDist;
					num3 = Math.Max(0.5f, baseArchetypeDef.bsRadius * Math.Max(num2, z));
				}
				float num4 = func(arenaEntity);
				val = ((num4 > 0f) ? num4 : Math.Max(val, 200f));
				(ArenaMlo, int) tuple3 = FloorRoom(b, vector) ?? SameRoom(b, arenaEntity, vector) ?? PlaceOf(b, vector);
				ArenaMlo item7 = tuple3.Item1;
				int room = tuple3.Item2;
				string guidSeed = text + "|" + c.Id;
				uint num5 = arenaEntity.Flags & 0xFFFFFFE7u;
				if (global::System.Numerics.Vector3.Dot(global::System.Numerics.Vector3.Transform(global::System.Numerics.Vector3.UnitZ, quaternion), global::System.Numerics.Vector3.UnitZ) < 0.9999f)
				{
					num5 |= 1;
				}
				bool flag;
				if (item7 != null)
				{
					global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Transform(vector - item7.Position, global::System.Numerics.Quaternion.Conjugate(item7.Orientation));
					global::System.Numerics.Quaternion quaternion2 = global::System.Numerics.Quaternion.Normalize(global::System.Numerics.Quaternion.Conjugate(item7.Orientation) * quaternion);
					CopyCollision copyCollision = ((arenaReplace != null && text == arenaReplace.Name) ? null : CopyCollisionOf(b, arenaEntity, num2, z));
					flag = AddMloEntity(b, docs, item7, room, text, vector3, val, global::System.Numerics.Quaternion.Conjugate(quaternion2), num2, z, guidSeed, num5 | (uint)(((object)copyCollision != null && copyCollision.Embedded) ? 4 : 0));
					if (flag && (object)copyCollision != null)
					{
						List<ColPoly> polys = copyCollision.Polys;
						if (polys != null && polys.Count > 0)
						{
							Matrix4x4 pose = Matrix4x4.CreateScale(num2, num2, z) * Matrix4x4.CreateFromQuaternion(quaternion2) * Matrix4x4.CreateTranslation(vector3);
							docs.AddCollision(item7.Name, copyCollision.Polys.Select((ColPoly p) => p.Moved(pose, room)));
							rep.CopyCollisions++;
						}
					}
				}
				else
				{
					flag = AddOutdoorEntity(b, docs, text, vector, new global::System.Numerics.Vector3(0f - num3), new global::System.Numerics.Vector3(num3), val, global::System.Numerics.Quaternion.Conjugate(quaternion), num2, z, guidSeed, num5);
				}
				if (flag)
				{
					num++;
					continue;
				}
				rep.Warnings.Add($"копия {c.Id} ({text}): некуда поставить");
			}
			catch (Exception ex)
			{
				rep.Warnings.Add("копия " + c.Id + ": " + ex.Message);
			}
		}
		return num;
		bool Built(string name)
		{
			if (props == null)
			{
				props = PropsYtyp(b, docs);
			}
			if (props != null)
			{
				return FindArchetype(props, JenkHash.GenHash(name.ToLowerInvariant())) != null;
			}
			return false;
		}
	}

	private static (global::System.Numerics.Vector3 pos, global::System.Numerics.Quaternion ori, global::System.Numerics.Vector3 scale) MovedPose(ArenaEntity e, ArenaRecipe r, string key)
	{
		ArenaMove arenaMove = r.Moves?.FirstOrDefault((ArenaMove x) => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
		if (arenaMove == null)
		{
			return (pos: e.Position, ori: e.Orientation, scale: e.Scale);
		}
		var (vector, quaternion, vector2) = ReadOffset(arenaMove.Offset);
		return (pos: e.Position + global::System.Numerics.Vector3.Transform(e.Scale * vector, e.Orientation), ori: global::System.Numerics.Quaternion.Normalize(e.Orientation * quaternion), scale: e.Scale * vector2);
	}

	private static int BuildMoves(ArenaBase b, ArenaRecipe r, Report rep, YtypDocs docs, string outDir)
	{
		int num = 0;
		List<ArenaEntity> source = b.Mlos.SelectMany((ArenaMlo m) => m.Entities).Concat(b.Outside).ToList();
		foreach (ArenaMove item in (r.Moves ?? new List<ArenaMove>()).Take(300))
		{
			try
			{
				if (!TryParseKey(item.Key, out string smlo, out uint sarch, out global::System.Numerics.Vector3 spos))
				{
					rep.Warnings.Add("перестановка: кривой ключ " + item.Key);
					continue;
				}
				ArenaEntity arenaEntity = source.FirstOrDefault((ArenaEntity x) => x.ArchetypeHash == sarch && x.Mlo.Equals(smlo, StringComparison.OrdinalIgnoreCase) && global::System.Numerics.Vector3.Distance(x.Position, spos) < 0.05f);
				if (arenaEntity == null)
				{
					rep.Warnings.Add("перестановка: не найден экземпляр " + item.Key);
					continue;
				}
				var (vector, quaternion, value) = MovedPose(arenaEntity, r, item.Key);
				if (global::System.Numerics.Vector3.Distance(vector, arenaEntity.Position) < 0.0001f && Math.Abs(global::System.Numerics.Quaternion.Dot(quaternion, arenaEntity.Orientation)) > 0.999999f && global::System.Numerics.Vector3.Distance(value, arenaEntity.Scale) < 0.0001f)
				{
					continue;
				}
				HashSet<uint> hashSet = new HashSet<uint> { sarch };
				foreach (ArenaReplace item2 in r.Replace ?? new List<ArenaReplace>())
				{
					if (item2.Keys.Contains(item.Key, StringComparer.OrdinalIgnoreCase))
					{
						hashSet.Add(JenkHash.GenHash(item2.Name.ToLowerInvariant()));
					}
				}
				foreach (ArenaObjectEdit item3 in r.Objects ?? new List<ArenaObjectEdit>())
				{
					if (item3.Keys.Contains(item.Key, StringComparer.OrdinalIgnoreCase))
					{
						hashSet.Add(JenkHash.GenHash(item3.Name.ToLowerInvariant()));
					}
				}
				float sxy = (value.X + value.Y) / 2f;
				float z = value.Z;
				if (smlo.Equals("exterior", StringComparison.OrdinalIgnoreCase) ? MoveOutdoor(b, docs, hashSet, spos, vector, global::System.Numerics.Quaternion.Conjugate(quaternion), sxy, z) : MoveInMlo(b, docs, smlo, hashSet, spos, vector, quaternion, sxy, z, outDir, rep, item.Key))
				{
					num++;
				}
				else
				{
					rep.Warnings.Add("перестановка: сущность " + item.Key + " не найдена в файлах основы");
				}
			}
			catch (Exception ex)
			{
				rep.Warnings.Add("перестановка " + item.Key + ": " + ex.Message);
			}
		}
		return num;
	}

	private static void WritePose(XmlElement en, global::System.Numerics.Vector3 pos, global::System.Numerics.Quaternion storedRot, float sxy, float sz)
	{
		if (en.SelectSingleNode("position") is XmlElement xmlElement)
		{
			xmlElement.SetAttribute("x", F(pos.X));
			xmlElement.SetAttribute("y", F(pos.Y));
			xmlElement.SetAttribute("z", F(pos.Z));
		}
		if (en.SelectSingleNode("rotation") is XmlElement xmlElement2)
		{
			xmlElement2.SetAttribute("x", F(storedRot.X));
			xmlElement2.SetAttribute("y", F(storedRot.Y));
			xmlElement2.SetAttribute("z", F(storedRot.Z));
			xmlElement2.SetAttribute("w", F(storedRot.W));
		}
		if (en.SelectSingleNode("scaleXY") is XmlElement xmlElement3)
		{
			xmlElement3.SetAttribute("value", F(sxy));
		}
		if (en.SelectSingleNode("scaleZ") is XmlElement xmlElement4)
		{
			xmlElement4.SetAttribute("value", F(sz));
		}
		static string F(float x)
		{
			return x.ToString("0.#####", CultureInfo.InvariantCulture);
		}
	}

	private static bool MoveInMlo(ArenaBase b, YtypDocs docs, string mloName, HashSet<uint> archs, global::System.Numerics.Vector3 from, global::System.Numerics.Vector3 world, global::System.Numerics.Quaternion ori, float sxy, float sz, string? outDir = null, Report? rep = null, string? seed = null)
	{
		ArenaMlo arenaMlo = b.Mlos.FirstOrDefault((ArenaMlo m) => m.Name.Equals(mloName, StringComparison.OrdinalIgnoreCase));
		uint num = JenkHash.GenHash(mloName.ToLowerInvariant());
		if (arenaMlo == null || !b.Archetypes.TryGetValue(num, out Archetype value) || value.Ytyp == null)
		{
			return false;
		}
		XmlElement xmlElement = FindArchetype(docs.Edit(value.Ytyp), num);
		foreach (XmlElement item in ((xmlElement != null) ? xmlElement.SelectNodes(".//entities/Item").Cast<XmlElement>() : null) ?? Enumerable.Empty<XmlElement>())
		{
			if (!(item.SelectSingleNode("archetypeName") is XmlElement xmlElement2))
			{
				continue;
			}
			global::System.Numerics.Vector3? vector = ReadPos(item);
			if (!vector.HasValue)
			{
				continue;
			}
			global::System.Numerics.Vector3 valueOrDefault = vector.GetValueOrDefault();
			uint num2 = MetaHashOf(xmlElement2.InnerText);
			if (docs.CloneOf.TryGetValue(num2, out var value2))
			{
				num2 = value2;
			}
			if ((!archs.Contains(num2) && !archs.Contains(MetaHashOf(xmlElement2.InnerText))) || global::System.Numerics.Vector3.Distance(arenaMlo.Position + global::System.Numerics.Vector3.Transform(valueOrDefault, arenaMlo.Orientation), from) >= 0.05f)
			{
				continue;
			}
			(ArenaMlo, int)? tuple = RoomAfterMove(b, from, world);
			if (tuple.HasValue)
			{
				(ArenaMlo, int) valueOrDefault2 = tuple.GetValueOrDefault();
				if (valueOrDefault2.Item1 == arenaMlo)
				{
					SetEntityRoom(xmlElement, item, valueOrDefault2.Item2);
				}
				else if (outDir != null && rep != null && MoveToMlo(b, docs, item, valueOrDefault2.Item1, valueOrDefault2.Item2, world, ori, sxy, sz, outDir, rep, seed ?? xmlElement2.InnerText))
				{
					return true;
				}
			}
			global::System.Numerics.Vector3 pos = global::System.Numerics.Vector3.Transform(world - arenaMlo.Position, global::System.Numerics.Quaternion.Conjugate(arenaMlo.Orientation));
			global::System.Numerics.Quaternion value3 = global::System.Numerics.Quaternion.Normalize(global::System.Numerics.Quaternion.Conjugate(arenaMlo.Orientation) * ori);
			WritePose(item, pos, global::System.Numerics.Quaternion.Conjugate(value3), sxy, sz);
			return true;
		}
		return false;
	}

	private static bool MoveOutdoor(ArenaBase b, YtypDocs docs, HashSet<uint> archs, global::System.Numerics.Vector3 from, global::System.Numerics.Vector3 world, global::System.Numerics.Quaternion storedRot, float sxy, float sz)
	{
		foreach (string item in b.Files.Keys.Where((string f) => f.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase)).ToList())
		{
			YmapFile ym;
			try
			{
				ym = b.LoadYmap(item);
			}
			catch
			{
				continue;
			}
			if (ym == null || !(ym.AllEntities ?? Array.Empty<YmapEntityDef>()).Any((YmapEntityDef e) => e.MloInstance == null && global::System.Numerics.Vector3.Distance(new global::System.Numerics.Vector3(e._CEntityDef.position.X, e._CEntityDef.position.Y, e._CEntityDef.position.Z), from) < 0.05f))
			{
				continue;
			}
			XmlDocument xmlDocument = docs.Edit(item, () => MetaXml.GetXml(ym, out var _));
			foreach (XmlElement item2 in xmlDocument.SelectNodes("//entities/Item"))
			{
				if (!(item2.SelectSingleNode("archetypeName") is XmlElement xmlElement2))
				{
					continue;
				}
				global::System.Numerics.Vector3? vector = ReadPos(item2);
				if (vector.HasValue)
				{
					global::System.Numerics.Vector3 valueOrDefault = vector.GetValueOrDefault();
					uint num = MetaHashOf(xmlElement2.InnerText);
					if ((archs.Contains(num) || (docs.CloneOf.TryGetValue(num, out var value) && archs.Contains(value))) && !(global::System.Numerics.Vector3.Distance(valueOrDefault, from) >= 0.05f))
					{
						WritePose(item2, world, storedRot, sxy, sz);
						global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(Math.Max(sxy, sz) * 4f);
						Grow(xmlDocument, "entitiesExtentsMin", "entitiesExtentsMax", world - vector2, world + vector2);
						return true;
					}
				}
			}
		}
		return false;
	}

	public static (ArenaMlo? mlo, int room) PlaceOf(ArenaBase b, global::System.Numerics.Vector3 world)
	{
		(ArenaMlo, int)? tuple = FloorRoom(b, world);
		if (tuple.HasValue)
		{
			return tuple.GetValueOrDefault();
		}
		List<(ArenaMlo, int, float)> list = new List<(ArenaMlo, int, float)>();
		foreach (ArenaMlo item in b.Mlos.Where((ArenaMlo m) => m.Placed))
		{
			global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Transform(world - item.Position, global::System.Numerics.Quaternion.Conjugate(item.Orientation));
			for (int num = 0; num < item.Rooms.Count; num++)
			{
				ArenaRoom arenaRoom = item.Rooms[num];
				if (!arenaRoom.Name.Equals("limbo", StringComparison.OrdinalIgnoreCase))
				{
					global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Min(arenaRoom.Min, arenaRoom.Max);
					global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Max(arenaRoom.Min, arenaRoom.Max);
					if (!(global::System.Numerics.Vector3.Distance(value, global::System.Numerics.Vector3.Clamp(value, vector, vector2)) > 1f))
					{
						global::System.Numerics.Vector3 vector3 = vector2 - vector;
						list.Add((item, num, vector3.X * vector3.Y * vector3.Z));
					}
				}
			}
		}
		if (list.Count == 0)
		{
			return (mlo: null, room: -1);
		}
		Dictionary<(ArenaMlo, int), float> score = new Dictionary<(ArenaMlo, int), float>();
		foreach (var (key, num2) in (from x in list.SelectMany(((ArenaMlo m, int i, float vol) c) => from e in c.m.Entities
				where e.EntitySet == null && e.Room.Equals(c.m.Rooms[c.i].Name, StringComparison.OrdinalIgnoreCase)
				select (((ArenaMlo m, int i) key, float d))(key: (c.m, c.i), d: global::System.Numerics.Vector3.Distance(world, e.Position)))
			orderby x.d
			select x).Take(8))
		{
			score[key] = score.GetValueOrDefault(key) + 1f / (num2 + 0.5f);
		}
		(ArenaMlo, int, float) tuple3 = ((score.Count > 0) ? list.OrderByDescending(((ArenaMlo m, int i, float vol) c) => score.GetValueOrDefault((c.m, c.i))).First() : list.OrderBy(((ArenaMlo m, int i, float vol) c) => c.vol).First());
		return (mlo: tuple3.Item1, room: tuple3.Item2);
	}

	private static (ArenaMlo? mlo, int room)? SameRoom(ArenaBase b, ArenaEntity src, global::System.Numerics.Vector3 world)
	{
		ArenaMlo arenaMlo = b.Mlos.FirstOrDefault((ArenaMlo x) => x.Placed && x.Name.Equals(src.Mlo, StringComparison.OrdinalIgnoreCase));
		if (arenaMlo == null)
		{
			return null;
		}
		int num = arenaMlo.Rooms.FindIndex((ArenaRoom rm) => rm.Name.Equals(src.Room, StringComparison.OrdinalIgnoreCase));
		if (num < 0 || arenaMlo.Rooms[num].Name.Equals("limbo", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Transform(world - arenaMlo.Position, global::System.Numerics.Quaternion.Conjugate(arenaMlo.Orientation));
		global::System.Numerics.Vector3 min = global::System.Numerics.Vector3.Min(arenaMlo.Rooms[num].Min, arenaMlo.Rooms[num].Max);
		global::System.Numerics.Vector3 max = global::System.Numerics.Vector3.Max(arenaMlo.Rooms[num].Min, arenaMlo.Rooms[num].Max);
		if (!(global::System.Numerics.Vector3.Distance(value, global::System.Numerics.Vector3.Clamp(value, min, max)) <= 1f))
		{
			return null;
		}
		return (arenaMlo, num);
	}

	private static bool AddMloEntity(ArenaBase b, YtypDocs docs, ArenaMlo mlo, int room, string arch, global::System.Numerics.Vector3 local, float lodDist, global::System.Numerics.Quaternion? rot = null, float sxy = 1f, float sz = 1f, string? guidSeed = null, uint flags = 0u)
	{
		uint num = JenkHash.GenHash(mlo.Name.ToLowerInvariant());
		if (!b.Archetypes.TryGetValue(num, out Archetype value) || value.Ytyp == null)
		{
			return false;
		}
		XmlElement xmlElement = FindArchetype(docs.Edit(value.Ytyp), num);
		if (xmlElement == null || !(xmlElement.SelectSingleNode("entities") is XmlElement xmlElement2))
		{
			return false;
		}
		List<XmlElement> list = xmlElement2.SelectNodes("Item").Cast<XmlElement>().ToList();
		XmlElement xmlElement3 = list.FirstOrDefault((XmlElement e) => e.GetAttribute("type") == "CEntityDef");
		List<XmlElement> list2 = xmlElement.SelectNodes("rooms/Item").Cast<XmlElement>().ToList();
		if (xmlElement3 == null || room < 0 || room >= list2.Count || !(list2[room].SelectSingleNode("attachedObjects") is XmlElement xmlElement4))
		{
			return false;
		}
		XmlElement newChild = NewEntity(xmlElement3, arch, local, lodDist, rot, sxy, sz, guidSeed, flags);
		xmlElement2.AppendChild(newChild);
		xmlElement4.InnerText = (xmlElement4.InnerText.Trim() + " " + list.Count.ToString(CultureInfo.InvariantCulture)).Trim();
		return true;
	}

	private static bool AddOutdoorEntity(ArenaBase b, YtypDocs docs, string arch, global::System.Numerics.Vector3 world, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max, float lodDist, global::System.Numerics.Quaternion? rot = null, float sxy = 1f, float sz = 1f, string? guidSeed = null, uint flags = 0u)
	{
		(string, YmapFile)? tuple = OutdoorYmapFor(b, world);
		if (tuple.HasValue)
		{
			(string, YmapFile) valueOrDefault = tuple.GetValueOrDefault();
			(string, YmapFile) tuple2 = valueOrDefault;
			string item = tuple2.Item1;
			YmapFile best = tuple2.Item2;
			XmlDocument xmlDocument = docs.Edit(item, () => MetaXml.GetXml(best, out var _));
			XmlElement xmlElement = xmlDocument.SelectNodes("//entities/Item").Cast<XmlElement>().FirstOrDefault((XmlElement e) => e.GetAttribute("type") == "CEntityDef");
			if (xmlElement == null)
			{
				return false;
			}
			xmlElement.ParentNode.AppendChild(NewEntity(xmlElement, arch, world, lodDist, rot, sxy, sz, guidSeed, flags));
			Grow(xmlDocument, "entitiesExtentsMin", "entitiesExtentsMax", world + min, world + max);
			Grow(xmlDocument, "streamingExtentsMin", "streamingExtentsMax", world + min - new global::System.Numerics.Vector3(lodDist), world + max + new global::System.Numerics.Vector3(lodDist));
			return true;
		}
		return false;
	}

	internal static (string name, YmapFile ymap)? OutdoorYmapFor(ArenaBase b, global::System.Numerics.Vector3 world)
	{
		List<string> overlay = MapOverlayRpfs(b);
		string text = null;
		string text2 = null;
		YmapFile ymapFile = null;
		YmapFile ymapFile2 = null;
		float num = float.MaxValue;
		float num2 = float.MaxValue;
		foreach (string item in b.Files.Keys.Where((string f) => f.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase)).ToList())
		{
			YmapFile ymapFile3;
			try
			{
				ymapFile3 = b.LoadYmap(item);
			}
			catch
			{
				continue;
			}
			bool flag = Own(item);
			YmapEntityDef[] array = ymapFile3?.AllEntities ?? Array.Empty<YmapEntityDef>();
			foreach (YmapEntityDef ymapEntityDef in array)
			{
				if (ymapEntityDef.MloInstance != null)
				{
					continue;
				}
				rage__eLodType lodLevel = ymapEntityDef._CEntityDef.lodLevel;
				if ((lodLevel == rage__eLodType.LODTYPES_DEPTH_HD || lodLevel == rage__eLodType.LODTYPES_DEPTH_ORPHANHD) ? true : false)
				{
					float num4 = global::System.Numerics.Vector3.Distance(world, new global::System.Numerics.Vector3(ymapEntityDef._CEntityDef.position.X, ymapEntityDef._CEntityDef.position.Y, ymapEntityDef._CEntityDef.position.Z));
					if (num4 < num)
					{
						num = num4;
						text = item;
						ymapFile = ymapFile3;
					}
					if (flag && num4 < num2)
					{
						num2 = num4;
						text2 = item;
						ymapFile2 = ymapFile3;
					}
				}
			}
		}
		if (text2 != null && ymapFile2 != null && num2 <= 250f)
		{
			return (text2, ymapFile2);
		}
		if (text != null && ymapFile != null)
		{
			return (text, ymapFile);
		}
		return null;
		bool Own(string ymap)
		{
			if (!b.IsOutsideSource(ymap) && b.Files.TryGetValue(ymap, out string p))
			{
				return !overlay.Any((string o) => p.StartsWith(o + "/", StringComparison.OrdinalIgnoreCase));
			}
			return false;
		}
	}

	private static void Grow(XmlDocument doc, string minTag, string maxTag, global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi)
	{
		if (doc.DocumentElement?.SelectSingleNode(minTag) is XmlElement xmlElement && doc.DocumentElement.SelectSingleNode(maxTag) is XmlElement xmlElement2)
		{
			string[] array = new string[3] { "x", "y", "z" };
			foreach (string text in array)
			{
				float val;
				if (text == "x")
				{
					val = lo.X;
				}
				else
				{
					val = ((text == "y") ? lo.Y : lo.Z);
				}
				float val2;
				if (text == "x")
				{
					val2 = hi.X;
				}
				else
				{
					val2 = ((text == "y") ? hi.Y : hi.Z);
				}
				xmlElement.SetAttribute(text, F(Math.Min(G(xmlElement, text), val)));
				xmlElement2.SetAttribute(text, F(Math.Max(G(xmlElement2, text), val2)));
			}
		}
		static string F(float x)
		{
			return x.ToString("0.#####", CultureInfo.InvariantCulture);
		}
		static float G(XmlElement e, string k)
		{
			if (!float.TryParse(e.GetAttribute(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				return 0f;
			}
			return result;
		}
	}

	private static XmlElement NewEntity(XmlElement tmpl, string arch, global::System.Numerics.Vector3 pos, float lodDist, global::System.Numerics.Quaternion? rot = null, float sxy = 1f, float sz = 1f, string? guidSeed = null, uint flags = 0u)
	{
		XmlElement en = (XmlElement)tmpl.CloneNode(deep: true);
		Text("archetypeName", arch);
		Val("flags", flags.ToString(CultureInfo.InvariantCulture));
		Val("guid", JenkHash.GenHash((guidSeed ?? arch).ToLowerInvariant()).ToString(CultureInfo.InvariantCulture));
		if (en.SelectSingleNode("position") is XmlElement xmlElement)
		{
			xmlElement.SetAttribute("x", F(pos.X));
			xmlElement.SetAttribute("y", F(pos.Y));
			xmlElement.SetAttribute("z", F(pos.Z));
		}
		global::System.Numerics.Quaternion quaternion = rot ?? global::System.Numerics.Quaternion.Identity;
		if (en.SelectSingleNode("rotation") is XmlElement xmlElement2)
		{
			xmlElement2.SetAttribute("x", F(quaternion.X));
			xmlElement2.SetAttribute("y", F(quaternion.Y));
			xmlElement2.SetAttribute("z", F(quaternion.Z));
			xmlElement2.SetAttribute("w", F(quaternion.W));
		}
		Val("scaleXY", F(sxy));
		Val("scaleZ", F(sz));
		Val("parentIndex", "-1");
		Val("lodDist", F(lodDist));
		Val("childLodDist", "0");
		Val("numChildren", "0");
		Text("lodLevel", "LODTYPES_DEPTH_ORPHANHD");
		Text("priorityLevel", "PRI_REQUIRED");
		Val("tintValue", "0");
		if (en.SelectSingleNode("extensions") is XmlElement xmlElement3)
		{
			xmlElement3.RemoveAll();
		}
		return en;
		static string F(float x)
		{
			return x.ToString("0.#####", CultureInfo.InvariantCulture);
		}
		void Text(string tag, string v)
		{
			if (en.SelectSingleNode(tag) is XmlElement xmlElement4)
			{
				xmlElement4.InnerText = v;
			}
		}
		void Val(string tag, string v)
		{
			if (en.SelectSingleNode(tag) is XmlElement xmlElement4)
			{
				xmlElement4.SetAttribute("value", v);
			}
		}
	}

	internal static (global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Vector3 s) ReadOffset(ArenaOffset o)
	{
		double[] p = o.P;
		if (p != null && p.Length == 3)
		{
			p = o.R;
			if (p != null && p.Length == 4)
			{
				p = o.S;
				if (p != null && p.Length == 3)
				{
					global::System.Numerics.Quaternion item = global::System.Numerics.Quaternion.Normalize(new global::System.Numerics.Quaternion((float)o.R[0], (float)o.R[1], (float)o.R[2], (float)o.R[3]));
					global::System.Numerics.Vector3 item2 = new global::System.Numerics.Vector3((float)o.S[0], (float)o.S[1], (float)o.S[2]);
					global::System.Numerics.Vector3 item3 = new global::System.Numerics.Vector3((float)o.P[0], (float)o.P[1], (float)o.P[2]);
					if ((double)Math.Abs(item2.X) < 0.0001 || (double)Math.Abs(item2.Y) < 0.0001 || (double)Math.Abs(item2.Z) < 0.0001)
					{
						throw new InvalidDataException("нулевой масштаб");
					}
					return (p: item3, q: item, s: item2);
				}
			}
		}
		throw new InvalidDataException("кривая подгонка");
	}

	private static bool ModelArchetype(ArenaBase b, YtypDocs docs, string name, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max, Report rep)
	{
		XmlDocument xmlDocument = PropsYtyp(b, docs);
		if (xmlDocument == null)
		{
			rep.Warnings.Add("нет ytyp предметов - модель не прописать");
			return false;
		}
		if (FindArchetype(xmlDocument, JenkHash.GenHash(name.ToLowerInvariant())) != null)
		{
			return true;
		}
		XmlElement it = NewArchetypeItem(xmlDocument, name);
		if (it == null)
		{
			rep.Warnings.Add("нет образца архетипа");
			return false;
		}
		global::System.Numerics.Vector3 vector = (min + max) / 2f;
		float num = (max - min).Length() / 2f;
		Val("lodDist", F(ModelLodDist(min, max)));
		Val("flags", "0");
		Val("specialAttribute", "0");
		Val("hdTextureDist", F(Math.Max(15f, num * 6f)));
		Val("bsRadius", F(num));
		Vec("bbMin", min.X, min.Y, min.Z);
		Vec("bbMax", max.X, max.Y, max.Z);
		Vec("bsCentre", vector.X, vector.Y, vector.Z);
		return true;
		static string F(float x)
		{
			return x.ToString("0.#####", CultureInfo.InvariantCulture);
		}
		void Val(string tag, string val)
		{
			if (it.SelectSingleNode(tag) is XmlElement xmlElement)
			{
				xmlElement.SetAttribute("value", val);
			}
		}
		void Vec(string tag, float x, float y, float z)
		{
			if (it.SelectSingleNode(tag) is XmlElement xmlElement)
			{
				xmlElement.SetAttribute("x", F(x));
				xmlElement.SetAttribute("y", F(y));
				xmlElement.SetAttribute("z", F(z));
			}
		}
	}

	internal static float ModelLodDist(global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max)
	{
		return Math.Clamp((max - min).Length() / 2f * 30f, 250f, 1500f);
	}

	private static (byte[] ydr, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max) ReplacementYdr(ModelMesh mesh, ArenaReplace rp, Func<string, byte[]?> image)
	{
		var (p, q, s) = ReadOffset(rp.Offset);
		return ModelYdr(mesh, rp.Name, rp.Textures, p, q, s, image, decal: false, 2048u, twoSided: true);
	}

	internal static (byte[] ydr, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max) ModelYdr(ModelMesh mesh, string name, List<string> textures, global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Vector3 s, Func<string, byte[]?> image, bool decal = false, uint maxTex = 2048u, bool twoSided = false)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_rep_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(Encoding.UTF8.GetString(StubYdrXml()));
			XmlElement documentElement = xmlDocument.DocumentElement;
			XmlElement xmlElement = (XmlElement)documentElement.SelectSingleNode("ShaderGroup/Shaders");
			XmlElement xmlElement2 = (XmlElement)xmlElement.SelectSingleNode("Item");
			XmlElement xmlElement3 = (XmlElement)documentElement.SelectSingleNode("DrawableModelsHigh/Item/Geometries");
			XmlElement xmlElement4 = (XmlElement)xmlElement3.SelectSingleNode("Item");
			xmlElement.RemoveChild(xmlElement2);
			xmlElement3.RemoveChild(xmlElement4);
			global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(float.MaxValue);
			global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(float.MinValue);
			List<(float[], uint[])> list = new List<(float[], uint[])>();
			List<(byte[], bool, bool)> list2 = new List<(byte[], bool, bool)>();
			for (int i = 0; i < mesh.Groups.Count; i++)
			{
				(float[] Verts, uint[] Idx) tuple = mesh.Groups[i];
				float[] item = tuple.Verts;
				uint[] item2 = tuple.Idx;
				byte[] array = ((i < textures.Count && !string.IsNullOrEmpty(textures[i])) ? image(textures[i]) : null);
				bool flag = decal && ImageHasAlpha(array ?? WhitePng());
				float num = ((decal && !flag) ? 0.006f : 0f);
				bool item3 = false;
				if (!decal && array != null)
				{
					(byte[], bool)? tuple2 = CutoutTexture(array);
					if (tuple2.HasValue)
					{
						(array, item3) = tuple2.GetValueOrDefault();
					}
				}
				list2.Add((array ?? WhitePng(), flag, item3));
				int num2 = item.Length / 8;
				global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Zero;
				if (num > 0f)
				{
					for (int j = 0; j < num2; j++)
					{
						vector3 += global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(item[j * 8 + 3] / s.X, item[j * 8 + 4] / s.Y, item[j * 8 + 5] / s.Z), q);
					}
					vector3 = ((vector3.LengthSquared() > 1E-12f) ? global::System.Numerics.Vector3.Normalize(vector3) : global::System.Numerics.Vector3.UnitZ);
				}
				float[] array2 = new float[num2 * 8];
				for (int k = 0; k < num2; k++)
				{
					int num3 = k * 8;
					global::System.Numerics.Vector3 vector4 = p + global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(item[num3], item[num3 + 1], item[num3 + 2]) * s, q);
					global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(item[num3 + 3] / s.X, item[num3 + 4] / s.Y, item[num3 + 5] / s.Z), q);
					value = ((value.LengthSquared() > 1E-12f) ? global::System.Numerics.Vector3.Normalize(value) : global::System.Numerics.Vector3.UnitZ);
					global::System.Numerics.Vector3 vector5 = vector4 + vector3 * num;
					ref float reference = ref array2[num3];
					ref float reference2 = ref array2[num3 + 1];
					ref float reference3 = ref array2[num3 + 2];
					ref float reference4 = ref array2[num3 + 3];
					ref float reference5 = ref array2[num3 + 4];
					ref float reference6 = ref array2[num3 + 5];
					ref float reference7 = ref array2[num3 + 6];
					ref float reference8 = ref array2[num3 + 7];
					float x = vector5.X;
					float y = vector5.Y;
					float z = vector5.Z;
					float x2 = value.X;
					float y2 = value.Y;
					float z2 = value.Z;
					float num4 = item[num3 + 6];
					float num5 = item[num3 + 7];
					reference = x;
					reference2 = y;
					reference3 = z;
					reference4 = x2;
					reference5 = y2;
					reference6 = z2;
					reference7 = num4;
					reference8 = num5;
				}
				uint[] array3 = (uint[])item2.Clone();
				if (s.X * s.Y * s.Z < 0f)
				{
					for (int l = 0; l + 2 < array3.Length; l += 3)
					{
						ref uint reference9 = ref array3[l + 1];
						ref uint reference10 = ref array3[l + 2];
						uint num6 = array3[l + 2];
						uint num7 = array3[l + 1];
						reference9 = num6;
						reference10 = num7;
					}
				}
				list.Add((array2, array3));
			}
			List<int>[] array4 = ((twoSided && !decal) ? BackFaceTriangles(list, list2.Select(((byte[] Tex, bool AsDecal, bool Cut) tuple5) => tuple5.Cut).ToList()) : null);
			for (int num8 = 0; num8 < list.Count; num8++)
			{
				string text2 = $"{name}_t{num8}";
				XmlElement xmlElement5 = (XmlElement)xmlElement2.CloneNode(deep: true);
				((XmlElement)xmlElement5.SelectSingleNode("Parameters/Item[@name='DiffuseSampler']/Name")).InnerText = text2;
				var (imageBytes, flag2, flag3) = list2[num8];
				if (flag2)
				{
					DecalShader(xmlElement5);
				}
				else if (flag3)
				{
					CutoutShader(xmlElement5);
				}
				xmlElement.AppendChild(xmlElement5);
				AddTexture(xmlDocument, documentElement, text, text2, imageBytes, maxTex);
				List<(float[], uint[])> list3 = new List<(float[], uint[])> { list[num8] };
				List<int> list4 = ((array4 != null) ? array4[num8] : null);
				if (list4 != null && list4.Count > 0)
				{
					list3.Add(BackFaceCopy(list[num8].Item1, list[num8].Item2, list4));
				}
				foreach (var item6 in list3)
				{
					float[] item4 = item6.Item1;
					uint[] item5 = item6.Item2;
					global::System.Numerics.Vector3 vector6 = new global::System.Numerics.Vector3(float.MaxValue);
					global::System.Numerics.Vector3 vector7 = new global::System.Numerics.Vector3(float.MinValue);
					for (int num9 = 0; num9 + 7 < item4.Length; num9 += 8)
					{
						global::System.Numerics.Vector3 value2 = new global::System.Numerics.Vector3(item4[num9], item4[num9 + 1], item4[num9 + 2]);
						vector6 = global::System.Numerics.Vector3.Min(vector6, value2);
						vector7 = global::System.Numerics.Vector3.Max(vector7, value2);
					}
					XmlElement xmlElement6 = (XmlElement)xmlElement4.CloneNode(deep: true);
					((XmlElement)xmlElement6.SelectSingleNode("ShaderIndex")).SetAttribute("value", num8.ToString(CultureInfo.InvariantCulture));
					SetVec(xmlElement6, "BoundingBoxMin", new float[3] { vector6.X, vector6.Y, vector6.Z }, w: true);
					SetVec(xmlElement6, "BoundingBoxMax", new float[3] { vector7.X, vector7.Y, vector7.Z }, w: true);
					xmlElement6.SelectSingleNode("VertexBuffer/Data").InnerText = ModelVertexText(item4);
					xmlElement6.SelectSingleNode("IndexBuffer/Data").InnerText = ModelIndexText(item5);
					xmlElement3.AppendChild(xmlElement6);
					vector = global::System.Numerics.Vector3.Min(vector, vector6);
					vector2 = global::System.Numerics.Vector3.Max(vector2, vector7);
				}
			}
			documentElement.SelectSingleNode("Name").InnerText = name;
			SetVec(documentElement, "BoundingBoxMin", new float[3] { vector.X, vector.Y, vector.Z }, w: false);
			SetVec(documentElement, "BoundingBoxMax", new float[3] { vector2.X, vector2.Y, vector2.Z }, w: false);
			global::System.Numerics.Vector3 vector8 = (vector + vector2) / 2f;
			SetVec(documentElement, "BoundingSphereCenter", new float[3] { vector8.X, vector8.Y, vector8.Z }, w: false);
			if (documentElement.SelectSingleNode("BoundingSphereRadius") is XmlElement xmlElement7)
			{
				xmlElement7.SetAttribute("value", ((vector2 - vector).Length() / 2f).ToString("0.#####", CultureInfo.InvariantCulture));
			}
			SyncBucketFlags(documentElement);
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("не собралась своя модель");
			}
			return (ydr: data, min: vector, max: vector2);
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

	internal static void SyncBucketFlags(XmlElement dr)
	{
		List<int> list = new List<int>();
		XmlNodeList? xmlNodeList = dr.SelectNodes("ShaderGroup/Shaders/Item");
		foreach (XmlElement item in ((xmlNodeList != null) ? xmlNodeList.OfType<XmlElement>() : null) ?? Enumerable.Empty<XmlElement>())
		{
			list.Add(int.TryParse((item.SelectSingleNode("RenderBucket") as XmlElement)?.GetAttribute("value"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : 0);
		}
		(string, string)[] array = new (string, string)[4]
		{
			("DrawableModelsHigh", "FlagsHigh"),
			("DrawableModelsMedium", "FlagsMed"),
			("DrawableModelsLow", "FlagsLow"),
			("DrawableModelsVeryLow", "FlagsVlow")
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (xpath, xpath2) = array[i];
			if (!(dr.SelectSingleNode(xpath) is XmlElement xmlElement) || !(dr.SelectSingleNode(xpath2) is XmlElement xmlElement2))
			{
				continue;
			}
			int num = 0;
			XmlNodeList? xmlNodeList2 = xmlElement.SelectNodes("Item/Geometries/Item/ShaderIndex");
			foreach (XmlElement item2 in ((xmlNodeList2 != null) ? xmlNodeList2.OfType<XmlElement>() : null) ?? Enumerable.Empty<XmlElement>())
			{
				if (int.TryParse(item2.GetAttribute("value"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2) && result2 >= 0 && result2 < list.Count)
				{
					int num2 = list[result2];
					if (num2 >= 0 && num2 < 8)
					{
						num |= 1 << list[result2];
					}
				}
			}
			if (num != 0)
			{
				int num3 = (int.TryParse(xmlElement2.GetAttribute("value"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result3) ? result3 : 0);
				xmlElement2.SetAttribute("value", (num3 | num).ToString(CultureInfo.InvariantCulture));
			}
		}
	}

	private static void DecalShader(XmlElement sh)
	{
		XmlDocument doc = sh.OwnerDocument;
		((XmlElement)sh.SelectSingleNode("Name")).InnerText = "decal";
		((XmlElement)sh.SelectSingleNode("FileName")).InnerText = "decal.sps";
		((XmlElement)sh.SelectSingleNode("RenderBucket")).SetAttribute("value", "2");
		XmlElement pars = (XmlElement)sh.SelectSingleNode("Parameters");
		foreach (XmlElement item in (from e in pars.ChildNodes.OfType<XmlElement>()
			where e.GetAttribute("name") != "DiffuseSampler"
			select e).ToList())
		{
			pars.RemoveChild(item);
		}
		Vec("useTessellation", "0");
		Vec("wetnessMultiplier", "1");
		Vec("specularIntensityMult", "0");
		Vec("specularFalloffMult", "100");
		Vec("specularFresnel", "0.97");
		void Vec(string n, string x)
		{
			XmlElement xmlElement = doc.CreateElement("Item");
			xmlElement.SetAttribute("name", n);
			xmlElement.SetAttribute("type", "Vector");
			xmlElement.SetAttribute("x", x);
			xmlElement.SetAttribute("y", "0");
			xmlElement.SetAttribute("z", "0");
			xmlElement.SetAttribute("w", "0");
			pars.AppendChild(xmlElement);
		}
	}

	private static byte[] WhitePng()
	{
		using MagickImage magickImage = new MagickImage(MagickColors.White, 4u, 4u);
		magickImage.Format = MagickFormat.Png;
		return magickImage.ToByteArray();
	}

	public static TextMesh ReadTextMesh(byte[] b)
	{
		if (b.Length < 16 || b[0] != 65 || b[1] != 77 || b[2] != 83 || b[3] != 72)
		{
			throw new InvalidDataException(Loc.T("error.arena.notTextMesh"));
		}
		if (BitConverter.ToUInt32(b, 4) != 1)
		{
			throw new InvalidDataException(Loc.T("error.arena.textMeshVersion"));
		}
		long num = BitConverter.ToUInt32(b, 8);
		long num2 = BitConverter.ToUInt32(b, 12);
		if (num < 3 || num > 65535 || num2 < 3 || num2 % 3 != 0L || num2 > 1000000 || b.Length != 16 + num * 48 + num2 * 2)
		{
			throw new InvalidDataException(Loc.T("error.arena.textMeshBroken"));
		}
		TextMesh textMesh = new TextMesh
		{
			Verts = new float[num * 12],
			Idx = new ushort[num2]
		};
		Buffer.BlockCopy(b, 16, textMesh.Verts, 0, (int)(num * 48));
		Buffer.BlockCopy(b, (int)(16 + num * 48), textMesh.Idx, 0, (int)(num2 * 2));
		float[] verts = textMesh.Verts;
		foreach (float num3 in verts)
		{
			if (!float.IsFinite(num3) || Math.Abs(num3) > 1000f)
			{
				throw new InvalidDataException(Loc.T("error.arena.textMeshBroken"));
			}
		}
		ushort[] idx = textMesh.Idx;
		for (int i = 0; i < idx.Length; i++)
		{
			if (idx[i] >= num)
			{
				throw new InvalidDataException(Loc.T("error.arena.textMeshBroken"));
			}
		}
		return textMesh;
	}

	public static byte[] TextYdr(byte[] ydrBytes, TextMesh m, Func<string, Texture?>? findTexture = null)
	{
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(ydrBytes);
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_text_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			XmlElement xmlElement = xmlDocument.DocumentElement ?? throw new InvalidDataException(Loc.T("error.arena.modelEmpty"));
			XmlElement xmlElement2 = (xmlElement.SelectSingleNode("DrawableModelsHigh/Item/Geometries/Item") as XmlElement) ?? throw new InvalidDataException(Loc.T("error.arena.modelNoGeometry"));
			XmlElement xmlElement3 = xmlElement2.SelectSingleNode("VertexBuffer/Layout") as XmlElement;
			string[] array = ((xmlElement3 != null) ? (from e in xmlElement3.ChildNodes.OfType<XmlElement>()
				select e.Name).ToArray() : null);
			if (array == null || !Enumerable.SequenceEqual(array, new string[4] { "Position", "Normal", "TexCoord0", "Tangent" }))
			{
				throw new InvalidDataException(Loc.T("error.arena.modelVertexFormat", ("layout", string.Join(",", array ?? Array.Empty<string>()))));
			}
			xmlElement3.InsertAfter(xmlDocument.CreateElement("Colour0"), xmlElement3.SelectSingleNode("Normal"));
			float[] verts = m.Verts;
			float num = 0f;
			float num2 = 0f;
			float num3 = 1f;
			float num4 = 1f;
			if (findTexture != null && m.Count > 0)
			{
				(float, float, float, float)? tuple = OwnTextTextures(xmlDocument, xmlElement, xmlElement2, text, verts, m.Count, findTexture);
				if (tuple.HasValue)
				{
					(num, num2, num3, num4) = tuple.GetValueOrDefault();
				}
			}
			StringBuilder stringBuilder = new StringBuilder("\n");
			for (int num5 = 0; num5 < m.Count; num5++)
			{
				int num6 = num5 * 12;
				stringBuilder.Append(F(verts[num6])).Append(' ').Append(F(verts[num6 + 1]))
					.Append(' ')
					.Append(F(verts[num6 + 2]))
					.Append("   ")
					.Append(F(verts[num6 + 3]))
					.Append(' ')
					.Append(F(verts[num6 + 4]))
					.Append(' ')
					.Append(F(verts[num6 + 5]))
					.Append("   ")
					.Append("255 255 255 255   ")
					.Append(F((verts[num6 + 6] - num) / num3))
					.Append(' ')
					.Append(F((verts[num6 + 7] - num2) / num4))
					.Append("   ")
					.Append(F(verts[num6 + 8]))
					.Append(' ')
					.Append(F(verts[num6 + 9]))
					.Append(' ')
					.Append(F(verts[num6 + 10]))
					.Append(' ')
					.Append(F(verts[num6 + 11]))
					.Append('\n');
			}
			XmlNode xmlNode = xmlElement2.SelectSingleNode("VertexBuffer");
			(xmlNode.SelectSingleNode("Data") ?? xmlNode.AppendChild(xmlDocument.CreateElement("Data"))).InnerText = stringBuilder.ToString();
			XmlNode xmlNode2 = xmlNode.SelectSingleNode("Data2");
			if (xmlNode2 != null)
			{
				xmlNode.RemoveChild(xmlNode2);
			}
			XmlNode xmlNode3 = xmlElement2.SelectSingleNode("IndexBuffer") ?? xmlElement2.AppendChild(xmlDocument.CreateElement("IndexBuffer"));
			(xmlNode3.SelectSingleNode("Data") ?? xmlNode3.AppendChild(xmlDocument.CreateElement("Data"))).InnerText = string.Join(" ", m.Idx);
			float[] array2 = new float[3]
			{
				float.MaxValue,
				float.MaxValue,
				float.MaxValue
			};
			float[] array3 = new float[3]
			{
				float.MinValue,
				float.MinValue,
				float.MinValue
			};
			for (int num7 = 0; num7 < m.Count; num7++)
			{
				for (int num8 = 0; num8 < 3; num8++)
				{
					array2[num8] = Math.Min(array2[num8], verts[num7 * 12 + num8]);
					array3[num8] = Math.Max(array3[num8], verts[num7 * 12 + num8]);
				}
			}
			SetVec(xmlElement2, "BoundingBoxMin", array2, w: true);
			SetVec(xmlElement2, "BoundingBoxMax", array3, w: true);
			string[] array4 = new string[3] { "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" };
			foreach (string xpath in array4)
			{
				XmlNode xmlNode4 = xmlElement.SelectSingleNode(xpath);
				if (xmlNode4 != null)
				{
					xmlElement.RemoveChild(xmlNode4);
				}
			}
			foreach (XmlElement item in xmlElement.SelectNodes("DrawableModelsHigh/Item/Geometries/Item"))
			{
				float[] array5 = ReadVec(item, "BoundingBoxMin");
				float[] array6 = ReadVec(item, "BoundingBoxMax");
				if (array5 != null && array6 != null)
				{
					for (int num10 = 0; num10 < 3; num10++)
					{
						array2[num10] = Math.Min(array2[num10], array5[num10]);
						array3[num10] = Math.Max(array3[num10], array6[num10]);
					}
				}
			}
			SetVec(xmlElement, "BoundingBoxMin", array2, w: false);
			SetVec(xmlElement, "BoundingBoxMax", array3, w: false);
			float[] array7 = new float[3]
			{
				(array2[0] + array3[0]) / 2f,
				(array2[1] + array3[1]) / 2f,
				(array2[2] + array3[2]) / 2f
			};
			SetVec(xmlElement, "BoundingSphereCenter", array7, w: false);
			float x = (float)Math.Sqrt(Math.Pow(array3[0] - array7[0], 2.0) + Math.Pow(array3[1] - array7[1], 2.0) + Math.Pow(array3[2] - array7[2], 2.0));
			if (xmlElement.SelectSingleNode("BoundingSphereRadius") is XmlElement xmlElement4)
			{
				xmlElement4.SetAttribute("value", F(x));
			}
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException(Loc.T("error.arena.textModelNotBuilt"));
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
		static string F(float num11)
		{
			return num11.ToString("0.#######", CultureInfo.InvariantCulture);
		}
	}

	private static void SetVec(XmlNode parent, string name, float[] v, bool w)
	{
		XmlElement xmlElement = parent.SelectSingleNode(name) as XmlElement;
		if (xmlElement == null)
		{
			xmlElement = parent.OwnerDocument.CreateElement(name);
			parent.PrependChild(xmlElement);
		}
		xmlElement.SetAttribute("x", v[0].ToString("0.#######", CultureInfo.InvariantCulture));
		xmlElement.SetAttribute("y", v[1].ToString("0.#######", CultureInfo.InvariantCulture));
		xmlElement.SetAttribute("z", v[2].ToString("0.#######", CultureInfo.InvariantCulture));
		if (w)
		{
			xmlElement.SetAttribute("w", "0");
		}
	}

	private static float[]? ReadVec(XmlNode parent, string name)
	{
		XmlNode xmlNode = parent.SelectSingleNode(name);
		XmlElement e = xmlNode as XmlElement;
		if (e == null)
		{
			return null;
		}
		return new float[3]
		{
			P("x"),
			P("y"),
			P("z")
		};
		float P(string a)
		{
			if (!float.TryParse(e.GetAttribute(a), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				return 0f;
			}
			return result;
		}
	}

	public static byte[] StubYdr()
	{
		XmlDocument xmlDocument = new XmlDocument();
		xmlDocument.LoadXml(Encoding.UTF8.GetString(StubYdrXml()));
		byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydr, Path.GetTempPath());
		if (data == null || data.Length == 0)
		{
			throw new InvalidOperationException(Loc.T("error.arena.stubModelNotBuilt"));
		}
		return data;
	}

	private static byte[] StubYdrXml()
	{
		return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<Drawable>\r\n <Name>miami_arena_hidden</Name>\r\n <BoundingSphereCenter x=\"0\" y=\"0\" z=\"0\" />\r\n <BoundingSphereRadius value=\"0.001\" />\r\n <BoundingBoxMin x=\"-0.001\" y=\"-0.001\" z=\"-0.001\" />\r\n <BoundingBoxMax x=\"0.001\" y=\"0.001\" z=\"0.001\" />\r\n <LodDistHigh value=\"9998\" />\r\n <LodDistMed value=\"9998\" />\r\n <LodDistLow value=\"9998\" />\r\n <LodDistVlow value=\"9998\" />\r\n <FlagsHigh value=\"1\" />\r\n <FlagsMed value=\"0\" />\r\n <FlagsLow value=\"0\" />\r\n <FlagsVlow value=\"0\" />\r\n <ShaderGroup>\r\n  <Shaders>\r\n   <Item>\r\n    <Name>default</Name>\r\n    <FileName>default.sps</FileName>\r\n    <RenderBucket value=\"0\" />\r\n    <Parameters>\r\n     <Item name=\"DiffuseSampler\" type=\"Texture\"><Name>miami_arena_none</Name></Item>\r\n     <Item name=\"HardAlphaBlend\" type=\"Vector\" x=\"1\" y=\"0\" z=\"0\" w=\"0\" />\r\n     <Item name=\"globalAnimUV0\" type=\"Vector\" x=\"1\" y=\"0\" z=\"0\" w=\"0\" />\r\n     <Item name=\"globalAnimUV1\" type=\"Vector\" x=\"0\" y=\"1\" z=\"0\" w=\"0\" />\r\n     <Item name=\"matMaterialColorScale\" type=\"Vector\" x=\"1\" y=\"0\" z=\"0\" w=\"1\" />\r\n     <Item name=\"useTessellation\" type=\"Vector\" x=\"0\" y=\"0\" z=\"0\" w=\"0\" />\r\n     <Item name=\"wetnessMultiplier\" type=\"Vector\" x=\"1\" y=\"0\" z=\"0\" w=\"0\" />\r\n    </Parameters>\r\n   </Item>\r\n  </Shaders>\r\n </ShaderGroup>\r\n <DrawableModelsHigh>\r\n  <Item>\r\n   <RenderMask value=\"255\" />\r\n   <Flags value=\"0\" />\r\n   <HasSkin value=\"0\" />\r\n   <BoneIndex value=\"0\" />\r\n   <Unknown1 value=\"0\" />\r\n   <Geometries>\r\n    <Item>\r\n     <ShaderIndex value=\"0\" />\r\n     <BoundingBoxMin x=\"-0.001\" y=\"-0.001\" z=\"-0.001\" w=\"0\" />\r\n     <BoundingBoxMax x=\"0.001\" y=\"0.001\" z=\"0.001\" w=\"0\" />\r\n     <VertexBuffer>\r\n      <Flags value=\"0\" />\r\n      <Layout type=\"GTAV1\">\r\n       <Position />\r\n       <Normal />\r\n       <Colour0 />\r\n       <TexCoord0 />\r\n      </Layout>\r\n      <Data>\r\n       0 0 0   0 0 1   255 255 255 255   0 0\r\n       0.001 0 0   0 0 1   255 255 255 255   1 0\r\n       0 0.001 0   0 0 1   255 255 255 255   0 1\r\n      </Data>\r\n     </VertexBuffer>\r\n     <IndexBuffer>\r\n      <Data>0 1 2</Data>\r\n     </IndexBuffer>\r\n    </Item>\r\n   </Geometries>\r\n  </Item>\r\n </DrawableModelsHigh>\r\n <Lights />\r\n</Drawable>");
	}

	private static int DimDarkPaint(ArenaBase b, ArenaRecipe r, HashSet<string> hidden, List<ArenaClone> clones, Func<string, byte[]?> read, string outDir, Report rep)
	{
		Dictionary<string, double> dim = DarkPaintFactors(r);
		if (dim.Count == 0)
		{
			return 0;
		}
		List<string> source = (from f in b.Files.Keys
			where f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".yft", StringComparison.OrdinalIgnoreCase)
			where !hidden.Contains(Path.GetFileNameWithoutExtension(f))
			select f).Concat(clones.Select((ArenaClone c) => c.Name + ".ydr")).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		int total = 0;
		Parallel.ForEach(source, new ParallelOptions
		{
			MaxDegreeOfParallelism = Workers
		}, (string file) =>
		{
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(file);
			string path = Path.Combine(outDir, file);
			try
			{
				byte[] array = (File.Exists(path) ? File.ReadAllBytes(path) : read(file));
				if (array != null)
				{
					ModelFile modelFile = ModelFile.Load(file, array);
					List<DrawableBase> list = new List<DrawableBase>();
					if (modelFile.Drawable != null)
					{
						list.Add(modelFile.Drawable);
					}
					if (modelFile.Cloth != null)
					{
						list.Add(modelFile.Cloth);
					}
					int num = 0;
					foreach (ShaderFX item in list.SelectMany((DrawableBase d) => d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>()).Distinct())
					{
						if (item != null)
						{
							string text = ArenaSceneExporter.ShaderParams(item).Tex("DiffuseSampler");
							if (text != null && (dim.TryGetValue(text + "@" + fileNameWithoutExtension, out var value) || dim.TryGetValue(text, out value)) && ScaleSpecular(item, value))
							{
								num++;
							}
						}
					}
					if (num != 0)
					{
						File.WriteAllBytes(path, modelFile.Save());
						lock (rep)
						{
							if (!rep.Files.Contains(file, StringComparer.OrdinalIgnoreCase))
							{
								rep.Files.Add(file);
							}
							total += num;
							return;
						}
					}
				}
			}
			catch (Exception ex)
			{
				lock (rep)
				{
					rep.Warnings.Add(file + ": блик тёмной краски не погашен - " + ex.Message);
				}
			}
		});
		return total;
	}

	internal static Dictionary<string, double> DarkPaintFactors(ArenaRecipe r)
	{
		Dictionary<string, double> dictionary = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
		foreach (IGrouping<string, KeyValuePair<string, ArenaTexEdit>> item in r.Textures.GroupBy((KeyValuePair<string, ArenaTexEdit> kv) =>
		{
			var (text, text2) = SplitKey(kv.Key);
			return (text2 != null) ? (text + "@" + text2) : text;
		}, StringComparer.OrdinalIgnoreCase))
		{
			double? num = null;
			foreach (KeyValuePair<string, ArenaTexEdit> item2 in item.OrderBy((KeyValuePair<string, ArenaTexEdit> kv) => kv.Key, StringComparer.Ordinal))
			{
				item2.Deconstruct(out var key, out var value);
				ArenaTexEdit arenaTexEdit = value;
				double[] rect = arenaTexEdit.Rect;
				if (rect != null && rect.Length == 4 && (rect[0] > 0.01 || rect[1] > 0.01 || rect[2] < 0.99 || rect[3] < 0.99))
				{
					continue;
				}
				key = arenaTexEdit.Mode;
				if ((key == "fill" || key == "tint") ? true : false)
				{
					(byte, byte, byte)? tuple = ParseHex(arenaTexEdit.Color);
					if (tuple.HasValue)
					{
						(byte, byte, byte) valueOrDefault = tuple.GetValueOrDefault();
						num = Math.Clamp((double)Luma(valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3) / 64.0, 0.0, 1.0);
						continue;
					}
				}
				key = arenaTexEdit.Mode;
				if ((key == "image" || key == "video") ? true : false)
				{
					num = null;
				}
			}
			if (num.HasValue && num.GetValueOrDefault() < 0.999)
			{
				dictionary[item.Key] = num.Value;
			}
		}
		return dictionary;
	}

	private static bool ScaleSpecular(ShaderFX sh, double k)
	{
		ShaderParametersBlock parametersList = sh.ParametersList;
		if (parametersList?.Parameters == null || parametersList.Hashes == null)
		{
			return false;
		}
		bool result = false;
		for (int i = 0; i < parametersList.Parameters.Length && i < parametersList.Hashes.Length; i++)
		{
			uint num = (uint)parametersList.Hashes[i];
			if ((num == SpecIntensityHash || num == ReflectPowerHash) && parametersList.Parameters[i].Data is SharpDX.Vector4 vector)
			{
				parametersList.Parameters[i].Data = new SharpDX.Vector4((float)((double)vector.X * k), vector.Y, vector.Z, vector.W);
				result = true;
			}
		}
		return result;
	}

	public static string DayCopyName(string arch, string place)
	{
		return "miami_" + place + "_day_" + arch.ToLowerInvariant();
	}

	private static int DayNightWindows(ArenaBase b, ArenaRecipe r, string outDir, Report rep, YtypDocs docs)
	{
		if (b.IsArena)
		{
			return 0;
		}
		List<(string, string)> list = (from kv in r.Textures.Where((KeyValuePair<string, ArenaTexEdit> kv) =>
			{
				switch (kv.Value.Mode)
				{
				case "tint":
				case "fill":
				case "image":
				case "derust":
				case "rustcolor":
				case "video":
					return true;
				default:
					return false;
				}
			})
			select SplitKey(BaseName(kv.Key))).ToList();
		if (list.Count == 0)
		{
			return 0;
		}
		HashSet<uint> hashSet = docs.CloneOf.Values.ToHashSet();
		int num = 0;
		foreach (IGrouping<uint, ArenaEntity> item in from e in b.Outside
			where e.Mlo.Equals("exterior", StringComparison.OrdinalIgnoreCase)
			group e by e.ArchetypeHash)
		{
			string arch = item.First().Archetype;
			string text = Path.Combine(outDir, arch + ".ydr");
			if (hashSet.Contains(item.Key) || string.IsNullOrEmpty(arch) || !File.Exists(text) || r.Hidden.Contains(arch, StringComparer.OrdinalIgnoreCase))
			{
				continue;
			}
			b.Archetypes.TryGetValue(item.Key, out Archetype value);
			if ((value != null && (!(value is TimeArchetype timeArchetype) || timeArchetype.IsActive(12f))) || (value == null && !b.VanillaDef(arch).HasValue))
			{
				continue;
			}
			byte[] array = File.ReadAllBytes(text);
			if (value == null)
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(array);
				ShaderFX[] array2 = ydrFile.Drawable?.ShaderGroup?.Shaders?.data_items;
				if (array2 == null || array2.Length <= 0 || !array2.All((ShaderFX sh) => sh != null && IsEmissive(sh)))
				{
					continue;
				}
			}
			ModelLook look = ModelLook.Of(text, array);
			if (look == null || !list.Any(((string tex, string owner) e) => look.Uses.Contains(e.tex) && (e.owner == null || e.owner.Equals(arch, StringComparison.OrdinalIgnoreCase))))
			{
				continue;
			}
			string text2 = DayCopyName(arch, b.Place);
			uint num2 = JenkHash.GenHash(text2);
			XmlDocument xmlDocument = PropsYtyp(b, docs);
			if (xmlDocument == null)
			{
				rep.Warnings.Add("нет ytyp предметов - ночные окна днём не показать");
				return num;
			}
			if (FindArchetype(xmlDocument, num2) == null)
			{
				if (value?.Ytyp != null)
				{
					XmlDocument xmlDocument2 = new XmlDocument();
					xmlDocument2.LoadXml(MetaXml.GetXml(value.Ytyp, out var _));
					XmlElement xmlElement = FindArchetype(xmlDocument2, item.Key);
					if (xmlElement == null || !(xmlDocument.DocumentElement?.SelectSingleNode("archetypes") is XmlElement xmlElement2))
					{
						rep.Warnings.Add(arch + ": архетип не найден - ночные окна днём не показать");
						continue;
					}
					XmlElement xmlElement3 = (XmlElement)xmlDocument.ImportNode(xmlElement, deep: true);
					xmlElement3.SetAttribute("type", "CBaseArchetypeDef");
					XmlNode xmlNode = xmlElement3.SelectSingleNode("timeFlags");
					if (xmlNode != null)
					{
						xmlElement3.RemoveChild(xmlNode);
					}
					if (xmlElement3.SelectSingleNode("name") is XmlElement xmlElement4)
					{
						xmlElement4.InnerText = text2;
					}
					xmlElement2.AppendChild(xmlElement3);
				}
				else if (!AddVanillaArchetype(b, xmlDocument, arch, text2, "ydr", rep))
				{
					continue;
				}
				if (FindArchetype(xmlDocument, num2)?.SelectSingleNode("assetName") is XmlElement xmlElement5)
				{
					xmlElement5.InnerText = arch;
				}
			}
			docs.CloneOf[num2] = item.Key;
			IEnumerable<string> keys = item.Select((ArenaEntity e) => $"{e.Mlo}|0x{e.ArchetypeHash:X8}|{F(e.Position.X)},{F(e.Position.Y)},{F(e.Position.Z)}");
			if (RetargetEntities(b, keys, text2, docs).Count > 0)
			{
				num++;
			}
			else
			{
				rep.Warnings.Add(arch + ": экземпляр не найден - ночные окна днём не показать");
			}
		}
		return num;
		static string F(float x)
		{
			return x.ToString("R", CultureInfo.InvariantCulture);
		}
	}

	public static HashSet<string> OutsideYtds(ArenaBase b)
	{
		HashSet<uint> hashSet = (from a in b.Archetypes.Values
			select a._BaseArchetypeDef.textureDictionary.Hash into h
			where h != 0
			select h).ToHashSet();
		HashSet<string> inChain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in b.Files.Keys.Where((string f) => f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)))
		{
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(item);
			if (hashSet.Contains(JenkHash.GenHash(fileNameWithoutExtension.ToLowerInvariant())))
			{
				string text = fileNameWithoutExtension;
				while (text != null && inChain.Add(text) && inChain.Count < 256)
				{
					text = (b.TxdParents.TryGetValue(text, out string value) ? value : null);
				}
			}
		}
		return b.Files.Keys.Where((string f) => f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) && !inChain.Contains(Path.GetFileNameWithoutExtension(f))).ToHashSet(StringComparer.OrdinalIgnoreCase);
	}

	private static bool IsOutsideModel(ArenaBase b, string file)
	{
		if (file.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
		{
			return !b.Archetypes.ContainsKey(JenkHash.GenHash(Path.GetFileNameWithoutExtension(file).ToLowerInvariant()));
		}
		return false;
	}

	private static ScopeTextures? OutsideScope(ArenaBase b, ArenaRecipe r, Dictionary<string, List<string>> texIndex, Report rep)
	{
		if (r.Textures.Count == 0)
		{
			return null;
		}
		HashSet<string> outside = OutsideYtds(b);
		if (outside.Count == 0)
		{
			return null;
		}
		HashSet<string> hashSet = (from k in r.Textures.Keys.Select(SplitKey)
			where k.owner == null
			select k.tex into tn
			where texIndex.TryGetValue(tn, out List<string> value) && value.Any(outside.Contains)
			select tn).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (hashSet.Count == 0)
		{
			return null;
		}
		ScopeTextures scopeTextures = EmbedScopeTextures(b, r, texIndex, rep, hashSet, (string f) => IsOutsideModel(b, f));
		scopeTextures.Covered.Clear();
		return scopeTextures;
	}

	internal static int BuildFacadeSign(ArenaBase b, ArenaFacadeSign s, Func<string, byte[]?> image, Func<string, byte[]?> read, HashSet<string> hidden, string outDir, Report rep)
	{
		string text = "sp1_10_mainwall_1.ydr";
		if (hidden.Contains("sp1_10_mainwall_1"))
		{
			return 0;
		}
		if (!b.Has(text))
		{
			rep.Warnings.Add("модели sp1_10_mainwall_1 нет в основе - надпись на фасаде не поменять");
			return 0;
		}
		TextMesh textMesh = null;
		TextMesh textMesh2 = null;
		if (s.Mode == "text")
		{
			textMesh = Mesh(s.Mesh);
			textMesh2 = Mesh(s.Mesh2);
			if (textMesh == null && textMesh2 == null)
			{
				rep.Warnings.Add("надпись фасада без букв - оставлена как в игре");
				return 0;
			}
		}
		else if (s.Mode != "none")
		{
			return 0;
		}
		string path = Path.Combine(outDir, text);
		byte[] array = (File.Exists(path) ? File.ReadAllBytes(path) : read(text));
		if (array == null)
		{
			rep.Warnings.Add("не прочитан " + text);
			return 0;
		}
		File.WriteAllBytes(path, FacadeSignYdr(array, s, textMesh, textMesh2));
		if (!rep.Files.Contains(text, StringComparer.OrdinalIgnoreCase))
		{
			rep.Files.Add(text);
		}
		return 1;
		TextMesh? Mesh(string? id)
		{
			if (string.IsNullOrEmpty(id))
			{
				return null;
			}
			byte[] array2 = image(id);
			if (array2 == null)
			{
				rep.Warnings.Add("нет сетки надписи фасада " + id);
				return null;
			}
			return ReadTextMesh(array2);
		}
	}

	private static int ShaderWithTexture(DrawableBase d, string param, string tex)
	{
		uint num = JenkHash.GenHash(param.ToLowerInvariant());
		ShaderFX[] array = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		for (int i = 0; i < array.Length; i++)
		{
			ShaderParametersBlock shaderParametersBlock = array[i]?.ParametersList;
			for (int j = 0; j < (shaderParametersBlock?.Parameters?.Length).GetValueOrDefault(); j++)
			{
				if (j < (shaderParametersBlock.Hashes?.Length ?? 0) && shaderParametersBlock.Hashes[j] == (MetaName)num && shaderParametersBlock.Parameters[j].Data is TextureBase textureBase && string.Equals(textureBase.Name, tex, StringComparison.OrdinalIgnoreCase))
				{
					return i;
				}
			}
		}
		return -1;
	}

	public static byte[] FacadeSignYdr(byte[] src, ArenaFacadeSign s, TextMesh? line1, TextMesh? line2)
	{
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(src);
		Drawable drawable = ydrFile.Drawable ?? throw new InvalidDataException("модель фасада пустая");
		int num = ShaderWithTexture(drawable, "TintPaletteSampler", "arena_sign_normal_spec_tnt");
		int num2 = ShaderWithTexture(drawable, "DiffuseSampler", "emissive");
		int num3 = ShaderWithTexture(drawable, "DiffuseSampler", "plane_light_512");
		if (num < 0)
		{
			throw new InvalidDataException("в модели фасада нет букв надписи");
		}
		bool flag = s.Mode == "text" && (line1 != null || line2 != null);
		if (flag)
		{
			Texture[] source = drawable.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
			Report rep = new Report();
			Texture texture = source.FirstOrDefault((Texture t) => string.Equals(t?.Name, "plastic_tnt_new_basecolor", StringComparison.OrdinalIgnoreCase));
			if (texture != null)
			{
				EditTexture(texture, new ArenaTexEdit
				{
					Mode = "fill",
					Color = "#ffffff"
				}, (string _) => (byte[]?)null, new Dictionary<string, MagickImage>(), rep);
			}
			Texture pal = source.FirstOrDefault((Texture t) => string.Equals(t?.Name, "arena_sign_normal_spec_tnt", StringComparison.OrdinalIgnoreCase));
			if (pal != null)
			{
				string c1 = (ParseHex(s.Color1).HasValue ? s.Color1 : "#ffffff");
				string c2 = (ParseHex(s.Color2).HasValue ? s.Color2 : c1);
				EditPalette(pal, Enumerable.Range(0, pal.Width).ToDictionary((int num6) => num6.ToString(CultureInfo.InvariantCulture), (int num6) => (num6 >= pal.Width / 2) ? c2 : c1));
			}
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_facade_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			XmlElement xmlElement = xmlDocument.DocumentElement ?? throw new InvalidDataException("модель фасада пустая");
			bool flag2 = false;
			string[] array = new string[4] { "DrawableModelsHigh", "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" };
			foreach (string text2 in array)
			{
				foreach (XmlElement item in xmlElement.SelectNodes(text2 + "/Item/Geometries/Item").Cast<XmlElement>().ToList())
				{
					int num5 = (int.TryParse((item.SelectSingleNode("ShaderIndex") as XmlElement)?.GetAttribute("value"), out var result) ? result : (-1));
					bool flag3 = num5 == num2 || (num5 == num3 && (!flag || !s.Glow)) || (num5 == num && ((!flag | flag2) || text2 != "DrawableModelsHigh"));
					if (num5 == num && !flag3)
					{
						WriteSignGeometry(item, line1, line2);
						flag2 = true;
					}
					else if (flag3)
					{
						item.ParentNode.RemoveChild(item);
					}
				}
			}
			FitBounds(xmlElement);
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("модель фасада не собралась");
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

	private static void WriteSignGeometry(XmlElement geo, TextMesh? line1, TextMesh? line2)
	{
		List<(TextMesh, Func<float[], int, string>)> list = new List<(TextMesh, Func<float[], int, string>)>();
		if (line1 != null)
		{
			list.Add((line1, (float[] _, int _) => $"255 255 {SignColumn[0]} 255"));
		}
		if (line2 != null)
		{
			list.Add((line2, (float[] _, int _) => $"255 255 {SignColumn[1]} 255"));
		}
		WriteMeshGeometry(geo, list, "надпись фасада");
	}

	private static void WriteMeshGeometry(XmlElement geo, List<(TextMesh m, Func<float[], int, string> colour0)> parts, string what)
	{
		XmlNode? xmlNode = geo.SelectSingleNode("VertexBuffer/Layout");
		string[] array = ((xmlNode != null) ? (from e in xmlNode.ChildNodes.OfType<XmlElement>()
			select e.Name).ToArray() : null) ?? throw new InvalidDataException(what + ": у геометрии нет слоя вершин");
		if (parts.Sum(((TextMesh m, Func<float[], int, string> colour0) p) => p.m.Count) > 65535)
		{
			throw new InvalidDataException(what + " слишком сложная - короче текст или другой шрифт");
		}
		StringBuilder stringBuilder = new StringBuilder("\n");
		StringBuilder stringBuilder2 = new StringBuilder();
		float[] array2 = new float[3]
		{
			float.MaxValue,
			float.MaxValue,
			float.MaxValue
		};
		float[] array3 = new float[3]
		{
			float.MinValue,
			float.MinValue,
			float.MinValue
		};
		int num = 0;
		foreach (var part in parts)
		{
			TextMesh item = part.m;
			Func<float[], int, string> item2 = part.colour0;
			float[] verts = item.Verts;
			for (int num2 = 0; num2 < item.Count; num2++)
			{
				int num3 = num2 * 12;
				for (int num4 = 0; num4 < 3; num4++)
				{
					array2[num4] = Math.Min(array2[num4], verts[num3 + num4]);
					array3[num4] = Math.Max(array3[num4], verts[num3 + num4]);
				}
				List<string> list = new List<string>();
				string[] array4 = array;
				foreach (string text in array4)
				{
					List<string> list2 = list;
					string item3;
					switch (text)
					{
					case "Position":
						item3 = $"{F(verts[num3])} {F(verts[num3 + 1])} {F(verts[num3 + 2])}";
						break;
					case "Normal":
						item3 = $"{F(verts[num3 + 3])} {F(verts[num3 + 4])} {F(verts[num3 + 5])}";
						break;
					case "Colour0":
						item3 = item2(verts, num3);
						break;
					case "Colour1":
						item3 = "255 255 255 255";
						break;
					case "TexCoord0":
					case "TexCoord1":
					case "TexCoord2":
						item3 = F(verts[num3 + 6]) + " " + F(verts[num3 + 7]);
						break;
					case "Tangent":
						item3 = $"{F(verts[num3 + 8])} {F(verts[num3 + 9])} {F(verts[num3 + 10])} {F(verts[num3 + 11])}";
						break;
					default:
						throw new InvalidDataException(what + ": неизвестный слой вершин " + text);
					}
					list2.Add(item3);
				}
				stringBuilder.Append(string.Join("   ", list)).Append('\n');
			}
			ushort[] idx = item.Idx;
			foreach (ushort num6 in idx)
			{
				stringBuilder2.Append(num6 + num).Append(' ');
			}
			num += item.Count;
		}
		XmlDocument ownerDocument = geo.OwnerDocument;
		XmlNode xmlNode2 = geo.SelectSingleNode("VertexBuffer");
		(xmlNode2.SelectSingleNode("Data") ?? xmlNode2.AppendChild(ownerDocument.CreateElement("Data"))).InnerText = stringBuilder.ToString();
		XmlNode xmlNode3 = xmlNode2.SelectSingleNode("Data2");
		if (xmlNode3 != null)
		{
			xmlNode2.RemoveChild(xmlNode3);
		}
		XmlNode xmlNode4 = geo.SelectSingleNode("IndexBuffer") ?? geo.AppendChild(ownerDocument.CreateElement("IndexBuffer"));
		(xmlNode4.SelectSingleNode("Data") ?? xmlNode4.AppendChild(ownerDocument.CreateElement("Data"))).InnerText = stringBuilder2.ToString().TrimEnd();
		SetVec(geo, "BoundingBoxMin", array2, w: true);
		SetVec(geo, "BoundingBoxMax", array3, w: true);
		static string F(float x)
		{
			return x.ToString("0.#######", CultureInfo.InvariantCulture);
		}
	}

	private static void FitBounds(XmlElement root)
	{
		float[] array = new float[3]
		{
			float.MaxValue,
			float.MaxValue,
			float.MaxValue
		};
		float[] array2 = new float[3]
		{
			float.MinValue,
			float.MinValue,
			float.MinValue
		};
		foreach (XmlElement item in root.SelectNodes("DrawableModelsHigh/Item/Geometries/Item"))
		{
			float[] array3 = ReadVec(item, "BoundingBoxMin");
			float[] array4 = ReadVec(item, "BoundingBoxMax");
			if (array3 != null && array4 != null)
			{
				for (int i = 0; i < 3; i++)
				{
					array[i] = Math.Min(array[i], array3[i]);
					array2[i] = Math.Max(array2[i], array4[i]);
				}
			}
		}
		if (!(array[0] > array2[0]))
		{
			SetVec(root, "BoundingBoxMin", array, w: false);
			SetVec(root, "BoundingBoxMax", array2, w: false);
			float[] array5 = new float[3]
			{
				(array[0] + array2[0]) / 2f,
				(array[1] + array2[1]) / 2f,
				(array[2] + array2[2]) / 2f
			};
			SetVec(root, "BoundingSphereCenter", array5, w: false);
			float num = (float)Math.Sqrt(Math.Pow(array2[0] - array5[0], 2.0) + Math.Pow(array2[1] - array5[1], 2.0) + Math.Pow(array2[2] - array5[2], 2.0));
			if (root.SelectSingleNode("BoundingSphereRadius") is XmlElement xmlElement)
			{
				xmlElement.SetAttribute("value", num.ToString("0.#######", CultureInfo.InvariantCulture));
			}
		}
	}

	internal static int BuildLawnLetters(ArenaBase b, ArenaLawnLetters l, Func<string, byte[]?> image, Func<string, byte[]?> read, HashSet<string> hidden, string outDir, Report rep)
	{
		TextMesh textMesh = null;
		TextMesh textMesh2 = null;
		if (l.Mode == "text")
		{
			textMesh = Mesh(l.Mesh);
			if (textMesh == null)
			{
				rep.Warnings.Add("буквы у дороги без сетки - оставлены как в игре");
				return 0;
			}
			textMesh2 = Mesh(l.Posts);
		}
		else if (l.Mode != "none")
		{
			return 0;
		}
		int done = 0;
		string text = "sp1_10_ground_1.ydr";
		if (!hidden.Contains("sp1_10_ground_1"))
		{
			if (!b.Has(text))
			{
				rep.Warnings.Add("модели sp1_10_ground_1 нет в основе - буквы у дороги не поменять");
			}
			else
			{
				byte[] array = Src(text);
				if (array == null)
				{
					rep.Warnings.Add("не прочитан " + text);
				}
				else
				{
					Put(text, LawnLettersYdr(array, textMesh, l.Color));
				}
			}
		}
		string text2 = "sp1_10_sign_bars_hd.ydr";
		if (!hidden.Contains("sp1_10_sign_bars_hd") && b.Has(text2))
		{
			if (textMesh == null)
			{
				Put(text2, StubYdr());
			}
			else if (textMesh2 == null)
			{
				rep.Warnings.Add("нет сетки стоек под буквами - стойки как в игре");
			}
			else
			{
				byte[] array2 = Src(text2);
				if (array2 == null)
				{
					rep.Warnings.Add("не прочитан " + text2);
				}
				else
				{
					Put(text2, LawnPostsYdr(array2, textMesh2));
				}
			}
		}
		return done;
		TextMesh? Mesh(string? id)
		{
			if (string.IsNullOrEmpty(id))
			{
				return null;
			}
			byte[] array3 = image(id);
			if (array3 == null)
			{
				rep.Warnings.Add("нет сетки букв у дороги " + id);
				return null;
			}
			return ReadTextMesh(array3);
		}
		void Put(string file, byte[] bytes)
		{
			File.WriteAllBytes(Path.Combine(outDir, file), bytes);
			if (!rep.Files.Contains(file, StringComparer.OrdinalIgnoreCase))
			{
				rep.Files.Add(file);
			}
			done++;
		}
		byte[]? Src(string file)
		{
			string path = Path.Combine(outDir, file);
			if (!File.Exists(path))
			{
				return read(file);
			}
			return File.ReadAllBytes(path);
		}
	}

	public static byte[] LawnLettersYdr(byte[] src, TextMesh? letters, string? color)
	{
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(src);
		int num = ShaderWithTexture(ydrFile.Drawable ?? throw new InvalidDataException("модель площади пустая"), "DiffuseSampler", "dh_ch02_signmetal02");
		if (num < 0)
		{
			throw new InvalidDataException("в модели площади нет букв у дороги");
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_letters_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			XmlElement root = xmlDocument.DocumentElement ?? throw new InvalidDataException("модель площади пустая");
			if (LawnLettersXml(xmlDocument, root, num, LawnLettersBox, letters, color, text) == 0)
			{
				throw new InvalidDataException("буквы у дороги не нашлись в модели площади");
			}
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("модель площади не собралась");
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

	private static int LawnLettersXml(XmlDocument doc, XmlElement root, int metal, float[] box, TextMesh? letters, string? color, string tmp)
	{
		int num = 0;
		XmlElement xmlElement = null;
		string[] array = new string[4] { "DrawableModelsHigh", "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" };
		foreach (string text in array)
		{
			foreach (XmlElement item in root.SelectNodes(text + "/Item/Geometries/Item").Cast<XmlElement>().ToList())
			{
				if (ShaderIndexOf(item) == metal)
				{
					if (text == "DrawableModelsHigh" && xmlElement == null)
					{
						xmlElement = (XmlElement)item.CloneNode(deep: true);
					}
					num += DropTrianglesInBox(item, box);
				}
			}
		}
		if (num == 0)
		{
			return 0;
		}
		foreach (XmlElement item2 in root.SelectNodes("*/Item/Geometries/Item").Cast<XmlElement>().ToList())
		{
			if (string.IsNullOrWhiteSpace(item2.SelectSingleNode("IndexBuffer/Data")?.InnerText))
			{
				item2.ParentNode.RemoveChild(item2);
			}
		}
		foreach (XmlElement item3 in root.SelectNodes("*/Item").Cast<XmlElement>().ToList())
		{
			if (item3.SelectSingleNode("Geometries") != null && item3.SelectSingleNode("Geometries/Item") == null)
			{
				item3.ParentNode.RemoveChild(item3);
			}
		}
		array = new string[3] { "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" };
		foreach (string xpath in array)
		{
			if (root.SelectSingleNode(xpath) is XmlElement xmlElement2 && xmlElement2.SelectSingleNode("Item") == null)
			{
				root.RemoveChild(xmlElement2);
			}
		}
		if (letters != null && xmlElement != null)
		{
			int num2 = metal;
			(byte, byte, byte)? tuple = ParseHex(color);
			if (tuple.HasValue)
			{
				(byte, byte, byte) valueOrDefault = tuple.GetValueOrDefault();
				if (root.SelectSingleNode("ShaderGroup/Shaders") is XmlElement xmlElement3)
				{
					List<XmlElement> list = xmlElement3.SelectNodes("Item").Cast<XmlElement>().ToList();
					XmlElement xmlElement4 = (XmlElement)list[metal].CloneNode(deep: true);
					XmlElement xmlElement5 = xmlElement4.SelectNodes("Parameters/Item").Cast<XmlElement>().FirstOrDefault((XmlElement p) => p.GetAttribute("name") == "DiffuseSampler");
					if (xmlElement5 != null)
					{
						((xmlElement5.SelectSingleNode("Name") as XmlElement) ?? ((XmlElement)xmlElement5.AppendChild(doc.CreateElement("Name")))).InnerText = "miami_lawn_letters";
						xmlElement3.AppendChild(xmlElement4);
						num2 = list.Count;
						using MagickImage magickImage = new MagickImage(MagickColor.FromRgb(valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3), 64u, 64u);
						magickImage.Format = MagickFormat.Png;
						AddTexture(doc, root, tmp, "miami_lawn_letters", magickImage.ToByteArray());
					}
				}
			}
			(xmlElement.SelectSingleNode("ShaderIndex") as XmlElement)?.SetAttribute("value", num2.ToString(CultureInfo.InvariantCulture));
			WriteMeshGeometry(xmlElement, new List<(TextMesh, Func<float[], int, string>)> { (letters, (float[] _, int _) => "255 255 255 255") }, "надпись у дороги");
			((root.SelectSingleNode("DrawableModelsHigh/Item/Geometries") as XmlElement) ?? throw new InvalidDataException("у модели площади нет старшего LOD")).AppendChild(xmlElement);
		}
		FitBounds(root);
		return num;
	}

	public static byte[] LawnPostsYdr(byte[] src, TextMesh posts)
	{
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(src);
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_posts_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			XmlElement xmlElement = xmlDocument.DocumentElement ?? throw new InvalidDataException("модель стоек пустая");
			List<XmlElement> list = xmlElement.SelectNodes("DrawableModelsHigh/Item/Geometries/Item").Cast<XmlElement>().ToList();
			if (list.Count == 0)
			{
				throw new InvalidDataException("у модели стоек нет геометрии");
			}
			WriteMeshGeometry(list[0], new List<(TextMesh, Func<float[], int, string>)> { (posts, (float[] v, int o) => (!(v[o + 2] < 0f)) ? "145 10 255 255" : "145 10 0 255") }, "стойки под буквами");
			foreach (XmlElement item in list.Skip(1))
			{
				item.ParentNode.RemoveChild(item);
			}
			float num = 0f;
			string[] array = new string[4] { "LodDistHigh", "LodDistMed", "LodDistLow", "LodDistVlow" };
			foreach (string xpath in array)
			{
				if (xmlElement.SelectSingleNode(xpath) is XmlElement xmlElement2 && float.TryParse(xmlElement2.GetAttribute("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
				{
					num = Math.Max(num, result);
				}
			}
			array = new string[3] { "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" };
			foreach (string xpath2 in array)
			{
				XmlNode xmlNode = xmlElement.SelectSingleNode(xpath2);
				if (xmlNode != null)
				{
					xmlElement.RemoveChild(xmlNode);
				}
			}
			if (xmlElement.SelectSingleNode("LodDistHigh") is XmlElement xmlElement3 && num > 0f)
			{
				xmlElement3.SetAttribute("value", num.ToString("0.###", CultureInfo.InvariantCulture));
			}
			FitBounds(xmlElement);
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("модель стоек не собралась");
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

	private static int ShaderIndexOf(XmlElement g)
	{
		if (!int.TryParse((g.SelectSingleNode("ShaderIndex") as XmlElement)?.GetAttribute("value"), out var result))
		{
			return -1;
		}
		return result;
	}

	private static int DropTrianglesInBox(XmlElement g, float[] box)
	{
		XmlNode? xmlNode = g.SelectSingleNode("VertexBuffer/Layout");
		string[] array = ((xmlNode != null) ? (from e in xmlNode.ChildNodes.OfType<XmlElement>()
			select e.Name).ToArray() : null);
		if (array == null || array.Length == 0 || array[0] != "Position")
		{
			return 0;
		}
		List<string> list = (from r in (g.SelectSingleNode("VertexBuffer/Data")?.InnerText ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)
			select r.Trim() into r
			where r.Length > 0
			select r).ToList();
		bool[] inside = new bool[list.Count];
		for (int num = 0; num < list.Count; num++)
		{
			string[] c = list[num].Split(new char[2] { ' ', '\t' }, 4, StringSplitOptions.RemoveEmptyEntries);
			if (c.Length >= 3)
			{
				float num2 = X(0);
				float num3 = X(1);
				float num4 = X(2);
				inside[num] = num2 >= box[0] && num2 <= box[3] && num3 >= box[1] && num3 <= box[4] && num4 >= box[2] && num4 <= box[5];
			}
			float X(int k)
			{
				return float.Parse(c[k], NumberStyles.Float, CultureInfo.InvariantCulture);
			}
		}
		XmlNode xmlNode2 = g.SelectSingleNode("IndexBuffer/Data");
		if (xmlNode2 == null)
		{
			return 0;
		}
		List<int> idx = xmlNode2.InnerText.Split(new char[4] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
		StringBuilder stringBuilder = new StringBuilder();
		int num5 = 0;
		int t;
		for (t = 0; t + 2 < idx.Count; t += 3)
		{
			if (In(0) && In(1) && In(2))
			{
				num5++;
			}
			else
			{
				stringBuilder.Append(idx[t]).Append(' ').Append(idx[t + 1])
					.Append(' ')
					.Append(idx[t + 2])
					.Append(' ');
			}
		}
		if (num5 > 0)
		{
			xmlNode2.InnerText = stringBuilder.ToString().TrimEnd();
		}
		return num5;
		bool In(int k)
		{
			if (idx[t + k] < inside.Length)
			{
				return inside[idx[t + k]];
			}
			return false;
		}
	}

	private static global::System.Numerics.Vector3 HdPos(string model)
	{
		return StadiumHd.First(((string model, global::System.Numerics.Vector3 p) h) => h.model.Equals(model, StringComparison.OrdinalIgnoreCase)).p;
	}

	private static global::System.Numerics.Vector3 LodPos(uint hash)
	{
		return StadiumLods.First((StadiumLodRef l) => l.Hash == hash).P;
	}

	private static byte[]? StadiumLodSource(ArenaBase b, string file)
	{
		if (b.Has(file) && !b.IsOutsideSource(file))
		{
			byte[] array = b.Read(file);
			if (array != null)
			{
				return array;
			}
		}
		string path = Path.Combine(Path.GetDirectoryName(b.RpfPath) ?? "", "outside", "lod", file);
		if (!File.Exists(path))
		{
			return null;
		}
		return File.ReadAllBytes(path);
	}

	internal static List<StadiumLodRef> StadiumLodsToBake(Func<string, bool> has, ICollection<string> warnings)
	{
		List<StadiumLodRef> list = new List<StadiumLodRef>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<string> list2 = new List<string>();
		SortedSet<int> sortedSet = new SortedSet<int>();
		foreach (IGrouping<int, StadiumLodRef> item in from l in StadiumLods
			group l by l.Level into g
			orderby g.Key
			select g)
		{
			List<string> list3 = new List<string>();
			foreach (StadiumLodRef item2 in item)
			{
				if (item2.Of.Any(hashSet.Contains))
				{
					sortedSet.Add(item2.Level);
					list3.AddRange(item2.Of);
					continue;
				}
				if (!has(item2.Ydd + ".ydd"))
				{
					if (!list2.Contains(item2.Ydd + ".ydd"))
					{
						list2.Add(item2.Ydd + ".ydd");
					}
					list3.AddRange(item2.Of);
					continue;
				}
				if (!has(item2.Txd + ".ytd"))
				{
					if (!list2.Contains(item2.Txd + ".ytd"))
					{
						list2.Add(item2.Txd + ".ytd");
					}
					list3.AddRange(item2.Of);
				}
				list.Add(item2);
			}
			hashSet.UnionWith(list3);
		}
		if (list2.Count > 0)
		{
			warnings.Add($"дальние модели стадиона: нет {string.Join(", ", list2)} (исходники снаружи без {"outside"}/{"lod"} - " + "нужен outside_v2), их цвета издалека прежние" + ((sortedSet.Count > 0) ? ("; " + string.Join(", ", sortedSet.Select(Name)) + " у тех же моделей оставлены как были, чтобы не было полосы старого цвета") : ""));
		}
		return list;
		static string Name(int level)
		{
			return level switch
			{
				1 => "LOD", 
				2 => "SLOD1", 
				3 => "SLOD2", 
				_ => "уровень " + level, 
			};
		}
	}

	internal static int BuildFacadeLods(ArenaBase b, ArenaRecipe r, Func<string, byte[]?> image, string outDir, Report rep, Action<string>? log = null)
	{
		if (FacadeRpfPath(b) == null || !b.Has("sp1_10_slod1_children.ydd"))
		{
			return 0;
		}
		if (Directory.EnumerateFiles(outDir).Any((string f) => IsStadiumFile(Path.GetFileName(f))))
		{
			try
			{
				BakeStadiumLods(b, outDir, rep, log);
			}
			catch (Exception ex)
			{
				rep.Warnings.Add("дальние модели стадиона: цвета не запеклись - " + ex.Message);
			}
			try
			{
				BannersOnLods(b, outDir, rep);
			}
			catch (Exception ex2)
			{
				rep.Warnings.Add("баннеры на колоннах издалека: " + ex2.Message);
			}
		}
		if (rep.LawnLetters > 0)
		{
			ArenaLawnLetters arenaLawnLetters = r.Facade?.Letters;
			if (arenaLawnLetters != null)
			{
				try
				{
					LettersOnLods(b, arenaLawnLetters, image, outDir, rep);
				}
				catch (Exception ex3)
				{
					rep.Warnings.Add("буквы у дороги издалека: " + ex3.Message);
				}
			}
		}
		if (rep.FacadeSign > 0)
		{
			ArenaFacadeSign arenaFacadeSign = r.Facade?.Sign;
			if (arenaFacadeSign != null)
			{
				try
				{
					SignOnLods(b, arenaFacadeSign, image, outDir, rep);
				}
				catch (Exception ex4)
				{
					rep.Warnings.Add("надпись на башне издалека: " + ex4.Message);
				}
			}
		}
		List<string> list = (from f in Directory.EnumerateFiles(outDir)
			select Path.GetFileName(f) into f
			where StadiumLodHome.ContainsKey(f)
			select f).ToList();
		foreach (string item in list)
		{
			if (!rep.Files.Contains(item, StringComparer.OrdinalIgnoreCase))
			{
				rep.Files.Add(item);
			}
		}
		rep.FacadeLods = list.Count;
		return list.Count;
	}

	private static int BakeStadiumLods(ArenaBase b, string outDir, Report rep, Action<string>? log)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_lods_" + Guid.NewGuid().ToString("N"));
		string text2 = Path.Combine(text, "core");
		string text3 = Path.Combine(text, "out");
		string lodDir = Path.Combine(text2, "lod");
		Directory.CreateDirectory(lodDir);
		Directory.CreateDirectory(text3);
		HashSet<string> have;
		try
		{
			have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			MappingLodBaker.LodIndex lodIndex = new MappingLodBaker.LodIndex();
			foreach (StadiumLodRef item3 in StadiumLodsToBake(Put, rep.Warnings))
			{
				lodIndex.Lods.Add(new MappingLodBaker.LodRef
				{
					Hash = item3.Hash,
					Level = item3.Level,
					Ydd = item3.Ydd,
					Txd = item3.Txd,
					P = new float[3]
					{
						item3.P.X,
						item3.P.Y,
						item3.P.Z
					},
					Of = item3.Of.ToList()
				});
			}
			if (lodIndex.Lods.Count == 0)
			{
				return 0;
			}
			File.WriteAllText(Path.Combine(lodDir, "lods.json"), JsonSerializer.Serialize(lodIndex));
			Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
			List<object> list = new List<object>();
			(string, global::System.Numerics.Vector3)[] stadiumHd = StadiumHd;
			for (int i = 0; i < stadiumHd.Length; i++)
			{
				(string, global::System.Numerics.Vector3) tuple = stadiumHd[i];
				string item = tuple.Item1;
				global::System.Numerics.Vector3 item2 = tuple.Item2;
				byte[] array = b.Read(item + ".ydr");
				if (array != null)
				{
					dictionary[item + ".ydr"] = array;
					list.Add(new
					{
						a = item,
						p = new float[3] { item2.X, item2.Y, item2.Z },
						q = new float[4] { 0f, 0f, 0f, 1f }
					});
				}
			}
			foreach (string item4 in b.Files.Keys.Where((string f) => IsStadiumFile(f) && f.EndsWith("+hidr.ytd", StringComparison.OrdinalIgnoreCase)).ToList())
			{
				byte[] array2 = b.Read(item4);
				if (array2 != null)
				{
					dictionary[item4] = array2;
				}
			}
			dictionary["entities.json"] = JsonSerializer.SerializeToUtf8Bytes(new
			{
				entities = list
			});
			byte[] array3 = StadiumOriginals(b);
			if (array3 != null)
			{
				dictionary["core_shared.ytd"] = array3;
			}
			ArenaBase b2 = ArenaBase.OpenFiles("stadium", dictionary);
			foreach (string item5 in from f in Directory.EnumerateFiles(outDir)
				where IsStadiumFile(Path.GetFileName(f)) && (f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
				select f)
			{
				File.Copy(item5, Path.Combine(text3, Path.GetFileName(item5)));
			}
			int result = MappingLodBaker.Bake(b2, text2, text3, rep, log, null, upscale: false, split: false);
			foreach (string item6 in from f in Directory.EnumerateFiles(text3)
				where StadiumLodHome.ContainsKey(Path.GetFileName(f))
				select f)
			{
				File.Copy(item6, Path.Combine(outDir, Path.GetFileName(item6)), overwrite: true);
			}
			return result;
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
		bool Put(string file)
		{
			if (have.Contains(file))
			{
				return true;
			}
			byte[] array4 = StadiumLodSource(b, file);
			if (array4 == null)
			{
				return false;
			}
			File.WriteAllBytes(Path.Combine(lodDir, file), array4);
			have.Add(file);
			return true;
		}
	}

	private static byte[]? StadiumOriginals(ArenaBase b)
	{
		Dictionary<string, Texture> dictionary = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);
		string[] array = new string[2] { "sp1_10_stadium.ytd", "core_shared.ytd" };
		foreach (string fileName in array)
		{
			byte[] array2 = b.Read(fileName);
			if (array2 == null)
			{
				continue;
			}
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(array2);
			Texture[] array3 = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
			foreach (Texture texture in array3)
			{
				if (texture != null && texture.Name != null)
				{
					dictionary.TryAdd(texture.Name, texture);
				}
			}
		}
		if (dictionary.Count == 0)
		{
			return null;
		}
		YtdFile ytdFile2 = new YtdFile();
		ytdFile2.TextureDict = new TextureDictionary();
		ytdFile2.TextureDict.BuildFromTextureList(dictionary.Values.ToList());
		return ytdFile2.Save();
	}

	private static byte[]? LodBytes(ArenaBase b, string outDir, string file)
	{
		string path = Path.Combine(outDir, file);
		if (!File.Exists(path))
		{
			return StadiumLodSource(b, file);
		}
		return File.ReadAllBytes(path);
	}

	private static int SignOnLods(ArenaBase b, ArenaFacadeSign s, Func<string, byte[]?> image, string outDir, Report rep)
	{
		List<(IReadOnlyList<LodFace>, (byte, byte, byte))> list = new List<(IReadOnlyList<LodFace>, (byte, byte, byte))>();
		if (s.Mode == "text")
		{
			(byte, byte, byte) tuple = ParseHex(s.Color1) ?? (byte.MaxValue, byte.MaxValue, byte.MaxValue);
			(byte, byte, byte) item = ParseHex(s.Color2) ?? tuple;
			(string, (byte, byte, byte))[] array = new (string, (byte, byte, byte))[2]
			{
				(s.Mesh, tuple),
				(s.Mesh2, item)
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (text, item2) = array[i];
				if (!string.IsNullOrEmpty(text))
				{
					byte[] array2 = image(text);
					if (array2 != null)
					{
						list.Add((MeshFaces(ReadTextMesh(array2)), item2));
					}
				}
			}
		}
		(byte, byte, byte) bg = SignWallColor(b, outDir);
		global::System.Numerics.Vector3 vector = HdPos("sp1_10_mainwall_1");
		int num = 0;
		foreach (IGrouping<string, (string, uint, string)> item4 in from t in SignLods
			group t by t.ydd)
		{
			string text2 = item4.Key + ".ydd";
			byte[] array3 = LodBytes(b, outDir, text2);
			if (array3 == null)
			{
				continue;
			}
			YddFile yddFile = new YddFile();
			yddFile.Load(array3);
			bool flag = false;
			foreach (var item5 in item4)
			{
				uint item3 = item5.Item2;
				string texName = item5.Item3;
				if (yddFile.Dict == null || !yddFile.Dict.TryGetValue(item3, out var value))
				{
					rep.Warnings.Add($"{text2}: нет модели 0x{item3:X8}");
					continue;
				}
				Texture texture = value.ShaderGroup?.TextureDictionary?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, texName, StringComparison.OrdinalIgnoreCase));
				if (texture == null)
				{
					rep.Warnings.Add($"{text2}: у 0x{item3:X8} нет {texName}");
					continue;
				}
				global::System.Numerics.Vector3 off = vector - LodPos(item3);
				float[] box = new float[6]
				{
					SignLodBox[0] + off.X,
					SignLodBox[1] + off.Y,
					SignLodBox[2] + off.Z,
					SignLodBox[3] + off.X,
					SignLodBox[4] + off.Y,
					SignLodBox[5] + off.Z
				};
				var (list2, others) = FacesWithTexture(value, texName, box);
				if (list2.Count == 0)
				{
					rep.Warnings.Add($"{text2}: у 0x{item3:X8} не нашлась табличка надписи");
					continue;
				}
				List<(IReadOnlyList<LodFace>, (byte, byte, byte))> letters = list.Select(((IReadOnlyList<LodFace> tris, (byte r, byte g, byte b) color) l) => ((IReadOnlyList<LodFace>, (byte r, byte g, byte b) color))(l.tris.Select((LodFace f) => f with
				{
					A = f.A + off,
					B = f.B + off,
					C = f.C + off
				}).ToList(), color: l.color)).ToList();
				byte[] array4 = Pixels(texture);
				int width = texture.Width;
				int height = texture.Height;
				if (RepaintPlate(array4, width, height, list2, others, letters, bg) != 0)
				{
					Encode(texture, array4, width, height);
					flag = true;
				}
			}
			if (flag)
			{
				File.WriteAllBytes(Path.Combine(outDir, text2), yddFile.Save());
				num++;
			}
		}
		return num;
	}

	private static List<LodFace> MeshFaces(TextMesh m)
	{
		List<LodFace> list = new List<LodFace>(m.Idx.Length / 3);
		for (int i = 0; i + 2 < m.Idx.Length; i += 3)
		{
			list.Add(new LodFace(P(m.Idx[i]), P(m.Idx[i + 1]), P(m.Idx[i + 2]), default, default, default));
		}
		return list;
		global::System.Numerics.Vector3 P(int num)
		{
			return new global::System.Numerics.Vector3(m.Verts[num * 12], m.Verts[num * 12 + 1], m.Verts[num * 12 + 2]);
		}
	}

	private static (List<LodFace> inside, List<LodFace> rest) FacesWithTexture(DrawableBase d, string tex, float[] box)
	{
		List<LodFace> list = new List<LodFace>();
		List<LodFace> list2 = new List<LodFace>();
		ShaderFX[] array = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		DrawableModel[] array2 = ArenaSceneExporter.HighestModels(d);
		for (int i = 0; i < array2.Length; i++)
		{
			DrawableGeometry[] array3 = array2[i].Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array3)
			{
				if (string.Equals(ArenaSceneExporter.ShaderParams((drawableGeometry.ShaderID < array.Length) ? array[drawableGeometry.ShaderID] : null).Tex("DiffuseSampler"), tex, StringComparison.OrdinalIgnoreCase) && MappingLodBaker.ReadGeometry(drawableGeometry, out global::System.Numerics.Vector3[] pos, out global::System.Numerics.Vector2[] uv, out int[] idx, out global::System.Numerics.Vector3[] _))
				{
					for (int k = 0; k + 2 < idx.Length; k += 3)
					{
						LodFace item = new LodFace(pos[idx[k]], pos[idx[k + 1]], pos[idx[k + 2]], uv[idx[k]], uv[idx[k + 1]], uv[idx[k + 2]]);
						((In(item.A) && In(item.B) && In(item.C)) ? list : list2).Add(item);
					}
				}
			}
		}
		return (inside: list, rest: list2);
		bool In(global::System.Numerics.Vector3 p)
		{
			if (p.X >= box[0] && p.X <= box[3] && p.Y >= box[1] && p.Y <= box[4] && p.Z >= box[2])
			{
				return p.Z <= box[5];
			}
			return false;
		}
	}

	private static (byte r, byte g, byte b) SignWallColor(ArenaBase b, string outDir)
	{
		Texture texture = Find(Out("sp1_10_mainwall_1.ydr"), ytd: false) ?? Find(Out("sp1_10_stadium.ytd"), ytd: true) ?? Find(b.Read("sp1_10_mainwall_1.ydr"), ytd: false) ?? Find(b.Read("sp1_10_stadium.ytd"), ytd: true);
		if (texture == null)
		{
			return (r: 128, g: 128, b: 128);
		}
		byte[] array = Pixels(texture);
		long num = 0L;
		long num2 = 0L;
		long num3 = 0L;
		long num4 = array.Length / 4;
		for (int i = 0; i < array.Length; i += 4)
		{
			num3 += array[i];
			num2 += array[i + 1];
			num += array[i + 2];
		}
		if (num4 != 0L)
		{
			return (r: (byte)(num / num4), g: (byte)(num2 / num4), b: (byte)(num3 / num4));
		}
		return (r: 128, g: 128, b: 128);
		static Texture? Find(byte[]? bytes, bool ytd)
		{
			if (bytes == null)
			{
				return null;
			}
			try
			{
				TextureDictionary textureDictionary;
				if (ytd)
				{
					YtdFile ytdFile = new YtdFile();
					ytdFile.Load(bytes);
					textureDictionary = ytdFile.TextureDict;
				}
				else
				{
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(bytes);
					textureDictionary = ydrFile.Drawable?.ShaderGroup?.TextureDictionary;
				}
				return textureDictionary?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, "sp1_10_rsn_mc_wall_0001", StringComparison.OrdinalIgnoreCase));
			}
			catch
			{
				return null;
			}
		}
		byte[]? Out(string f)
		{
			if (!File.Exists(Path.Combine(outDir, f)))
			{
				return null;
			}
			return File.ReadAllBytes(Path.Combine(outDir, f));
		}
	}

	internal static int RepaintPlate(byte[] px, int w, int h, IReadOnlyList<LodFace> plate, IReadOnlyList<LodFace> others, IReadOnlyList<(IReadOnlyList<LodFace> tris, (byte r, byte g, byte b) color)> letters, (byte r, byte g, byte b) bg)
	{
		bool[] array = new bool[w * h];
		foreach (LodFace other in others)
		{
			global::System.Numerics.Vector2 vector = new global::System.Numerics.Vector2(other.Ta.X * (float)w, other.Ta.Y * (float)h);
			global::System.Numerics.Vector2 vector2 = new global::System.Numerics.Vector2(other.Tb.X * (float)w, other.Tb.Y * (float)h);
			global::System.Numerics.Vector2 c = new global::System.Numerics.Vector2(other.Tc.X * (float)w, other.Tc.Y * (float)h);
			global::System.Numerics.Vector2 b = vector2;
			global::System.Numerics.Vector2 a = vector;
			int num = (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)));
			int num2 = (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X)));
			int num3 = (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)));
			int num4 = (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y)));
			if ((long)(num2 - num) * (long)(num4 - num3) > 4L * (long)w * h)
			{
				continue;
			}
			for (int i = num3; i < num4; i++)
			{
				for (int j = num; j < num2; j++)
				{
					global::System.Numerics.Vector3 vector3 = Bary(new global::System.Numerics.Vector2((float)j + 0.5f, (float)i + 0.5f), a, b, c);
					if (vector3.X >= -0.0001f && vector3.Y >= -0.0001f && vector3.Z >= -0.0001f)
					{
						array[Wrap(j, i)] = true;
					}
				}
			}
		}
		foreach (LodFace item2 in plate)
		{
			global::System.Numerics.Vector2 vector4 = new global::System.Numerics.Vector2(item2.Ta.X * (float)w, item2.Ta.Y * (float)h);
			global::System.Numerics.Vector2 vector5 = new global::System.Numerics.Vector2(item2.Tb.X * (float)w, item2.Tb.Y * (float)h);
			global::System.Numerics.Vector2 c2 = new global::System.Numerics.Vector2(item2.Tc.X * (float)w, item2.Tc.Y * (float)h);
			global::System.Numerics.Vector2 b2 = vector5;
			global::System.Numerics.Vector2 a2 = vector4;
			int num5 = (int)MathF.Floor(MathF.Min(a2.X, MathF.Min(b2.X, c2.X)));
			int num6 = (int)MathF.Ceiling(MathF.Max(a2.X, MathF.Max(b2.X, c2.X)));
			int num7 = (int)MathF.Floor(MathF.Min(a2.Y, MathF.Min(b2.Y, c2.Y)));
			int num8 = (int)MathF.Ceiling(MathF.Max(a2.Y, MathF.Max(b2.Y, c2.Y)));
			if ((long)(num6 - num5) * (long)(num8 - num7) > 4L * (long)w * h)
			{
				continue;
			}
			for (int k = num7; k < num8; k++)
			{
				for (int l = num5; l < num6; l++)
				{
					global::System.Numerics.Vector3 vector6 = Bary(new global::System.Numerics.Vector2((float)l + 0.5f, (float)k + 0.5f), a2, b2, c2);
					if (vector6.X >= -0.0001f && vector6.Y >= -0.0001f && vector6.Z >= -0.0001f)
					{
						array[Wrap(l, k)] = true;
					}
				}
			}
		}
		bool[] array2 = new bool[w * h];
		global::System.Numerics.Vector2[] array3 = new global::System.Numerics.Vector2[4]
		{
			new global::System.Numerics.Vector2(-0.25f, -0.25f),
			new global::System.Numerics.Vector2(0.25f, -0.25f),
			new global::System.Numerics.Vector2(-0.25f, 0.25f),
			new global::System.Numerics.Vector2(0.25f, 0.25f)
		};
		int num9 = 0;
		foreach (LodFace item3 in plate)
		{
			LodFace f = item3;
			global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Cross(f.B - f.A, f.C - f.A);
			if (value.LengthSquared() < 1E-12f)
			{
				continue;
			}
			global::System.Numerics.Vector3 vector7 = global::System.Numerics.Vector3.Normalize(value);
			global::System.Numerics.Vector3 u = global::System.Numerics.Vector3.Normalize(f.B - f.A);
			global::System.Numerics.Vector3 v = global::System.Numerics.Vector3.Cross(vector7, u);
			List<(global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector2, (byte, byte, byte))> list = new List<(global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector2, (byte, byte, byte))>();
			foreach (var (readOnlyList, item) in letters)
			{
				foreach (LodFace item4 in readOnlyList)
				{
					global::System.Numerics.Vector3 value2 = global::System.Numerics.Vector3.Cross(item4.B - item4.A, item4.C - item4.A);
					if (!(value2.LengthSquared() < 1E-12f) && !(MathF.Abs(global::System.Numerics.Vector3.Dot(global::System.Numerics.Vector3.Normalize(value2), vector7)) < 0.3f) && !(MathF.Abs(global::System.Numerics.Vector3.Dot((item4.A + item4.B + item4.C) / 3f - f.A, vector7)) > 1f))
					{
						global::System.Numerics.Vector2 vector8 = P(item4.A);
						global::System.Numerics.Vector2 vector9 = P(item4.B);
						global::System.Numerics.Vector2 vector10 = P(item4.C);
						list.Add((vector8, vector9, vector10, global::System.Numerics.Vector2.Min(vector8, global::System.Numerics.Vector2.Min(vector9, vector10)), global::System.Numerics.Vector2.Max(vector8, global::System.Numerics.Vector2.Max(vector9, vector10)), item));
					}
				}
			}
			global::System.Numerics.Vector2 vector11 = new global::System.Numerics.Vector2(f.Ta.X * (float)w, f.Ta.Y * (float)h);
			global::System.Numerics.Vector2 vector12 = new global::System.Numerics.Vector2(f.Tb.X * (float)w, f.Tb.Y * (float)h);
			global::System.Numerics.Vector2 c3 = new global::System.Numerics.Vector2(f.Tc.X * (float)w, f.Tc.Y * (float)h);
			global::System.Numerics.Vector2 b3 = vector12;
			global::System.Numerics.Vector2 a3 = vector11;
			int num10 = (int)MathF.Floor(MathF.Min(a3.X, MathF.Min(b3.X, c3.X))) - 2;
			int num11 = (int)MathF.Ceiling(MathF.Max(a3.X, MathF.Max(b3.X, c3.X))) + 2;
			int num12 = (int)MathF.Floor(MathF.Min(a3.Y, MathF.Min(b3.Y, c3.Y))) - 2;
			int num13 = (int)MathF.Ceiling(MathF.Max(a3.Y, MathF.Max(b3.Y, c3.Y))) + 2;
			if ((long)(num11 - num10) * (long)(num13 - num12) > 4L * (long)w * h)
			{
				continue;
			}
			for (int m = num12; m < num13; m++)
			{
				for (int n = num10; n < num11; n++)
				{
					int num14 = Wrap(n, m);
					global::System.Numerics.Vector2 vector13 = new global::System.Numerics.Vector2((float)n + 0.5f, (float)m + 0.5f);
					global::System.Numerics.Vector3 vector14 = Bary(vector13, a3, b3, c3);
					if ((!(vector14.X >= -0.0001f) || !(vector14.Y >= -0.0001f) || !(vector14.Z >= -0.0001f)) && (array[num14] || array2[num14] || global::System.Numerics.Vector2.Distance(ClosestOn(vector13, a3, b3, c3).p, vector13) > 1.5f))
					{
						continue;
					}
					array2[num14] = true;
					float num15 = 0f;
					float num16 = 0f;
					float num17 = 0f;
					global::System.Numerics.Vector2[] array4 = array3;
					foreach (global::System.Numerics.Vector2 vector15 in array4)
					{
						global::System.Numerics.Vector2 p = vector13 + vector15;
						global::System.Numerics.Vector3 vector16 = Bary(p, a3, b3, c3);
						if (vector16.X < 0f || vector16.Y < 0f || vector16.Z < 0f)
						{
							vector16 = ClosestOn(p, a3, b3, c3).bary;
						}
						global::System.Numerics.Vector2 p2 = P(f.A * vector16.X + f.B * vector16.Y + f.C * vector16.Z);
						(byte, byte, byte) tuple2 = bg;
						foreach (var item5 in list)
						{
							if (!(p2.X < item5.Item4.X) && !(p2.Y < item5.Item4.Y) && !(p2.X > item5.Item5.X) && !(p2.Y > item5.Item5.Y))
							{
								global::System.Numerics.Vector3 vector17 = Bary(p2, item5.Item1, item5.Item2, item5.Item3);
								if (vector17.X >= -0.0001f && vector17.Y >= -0.0001f && vector17.Z >= -0.0001f)
								{
									tuple2 = item5.Item6;
									break;
								}
							}
						}
						num15 += (float)(int)tuple2.Item1;
						num16 += (float)(int)tuple2.Item2;
						num17 += (float)(int)tuple2.Item3;
					}
					int num19 = num14 * 4;
					px[num19] = (byte)MathF.Round(num17 / (float)array3.Length);
					px[num19 + 1] = (byte)MathF.Round(num16 / (float)array3.Length);
					px[num19 + 2] = (byte)MathF.Round(num15 / (float)array3.Length);
					px[num19 + 3] = byte.MaxValue;
					num9++;
				}
			}
			global::System.Numerics.Vector2 P(global::System.Numerics.Vector3 vector18)
			{
				return new global::System.Numerics.Vector2(global::System.Numerics.Vector3.Dot(vector18 - f.A, u), global::System.Numerics.Vector3.Dot(vector18 - f.A, v));
			}
		}
		return num9;
		int Wrap(int x, int y)
		{
			return (y % h + h) % h * w + (x % w + w) % w;
		}
	}

	private static global::System.Numerics.Vector3 Bary(global::System.Numerics.Vector2 p, global::System.Numerics.Vector2 a, global::System.Numerics.Vector2 b, global::System.Numerics.Vector2 c)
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

	private static (global::System.Numerics.Vector2 p, global::System.Numerics.Vector3 bary) ClosestOn(global::System.Numerics.Vector2 p, global::System.Numerics.Vector2 a, global::System.Numerics.Vector2 b, global::System.Numerics.Vector2 c)
	{
		global::System.Numerics.Vector3 item = Bary(p, a, b, c);
		if (item.X >= 0f && item.Y >= 0f && item.Z >= 0f)
		{
			return (p: p, bary: item);
		}
		(global::System.Numerics.Vector2, global::System.Numerics.Vector3) result = Seg(a, b, 0, 1);
		(global::System.Numerics.Vector2, global::System.Numerics.Vector3)[] array = new (global::System.Numerics.Vector2, global::System.Numerics.Vector3)[2]
		{
			Seg(b, c, 1, 2),
			Seg(c, a, 2, 0)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(global::System.Numerics.Vector2, global::System.Numerics.Vector3) tuple = array[i];
			if (global::System.Numerics.Vector2.DistanceSquared(tuple.Item1, p) < global::System.Numerics.Vector2.DistanceSquared(result.Item1, p))
			{
				result = tuple;
			}
		}
		return result;
		(global::System.Numerics.Vector2, global::System.Numerics.Vector3) Seg(global::System.Numerics.Vector2 s0, global::System.Numerics.Vector2 s1, int num2, int num3)
		{
			global::System.Numerics.Vector2 vector = s1 - s0;
			float num = ((vector.LengthSquared() < 1E-12f) ? 0f : Math.Clamp(global::System.Numerics.Vector2.Dot(p - s0, vector) / vector.LengthSquared(), 0f, 1f));
			float[] array2 = new float[3];
			array2[num2] = 1f - num;
			array2[num3] = num;
			return (s0 + vector * num, new global::System.Numerics.Vector3(array2[0], array2[1], array2[2]));
		}
	}

	private static int LettersOnLods(ArenaBase b, ArenaLawnLetters l, Func<string, byte[]?> image, string outDir, Report rep)
	{
		TextMesh textMesh = null;
		if (l.Mode == "text" && !string.IsNullOrEmpty(l.Mesh))
		{
			byte[] array = image(l.Mesh);
			if (array != null)
			{
				textMesh = ReadTextMesh(array);
			}
		}
		global::System.Numerics.Vector3 vector = HdPos("sp1_10_ground_1");
		int num = 0;
		foreach (IGrouping<string, (string, uint)> item in from t in LetterLods
			group t by t.ydd)
		{
			string text = item.Key + ".ydd";
			byte[] array2 = LodBytes(b, outDir, text);
			if (array2 == null)
			{
				continue;
			}
			YddFile yddFile = new YddFile();
			yddFile.Load(array2);
			string text2 = Path.Combine(Path.GetTempPath(), "mg_arena_lodletters_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(text2);
			try
			{
				XmlDocument xmlDocument = YddXmlOwnTextures(yddFile, text2);
				int num2 = 0;
				foreach (var item2 in item)
				{
					uint hash = item2.Item2;
					if (yddFile.Dict == null || !yddFile.Dict.TryGetValue(hash, out var value))
					{
						rep.Warnings.Add($"{text}: нет модели 0x{hash:X8}");
						continue;
					}
					int num3 = ShaderWithTexture(value, "DiffuseSampler", "dh_ch02_signmetal02");
					XmlElement xmlElement = xmlDocument.DocumentElement.SelectNodes("Item").Cast<XmlElement>().FirstOrDefault((XmlElement it) =>
					{
						string text3 = it.SelectSingleNode("Name")?.InnerText;
						return text3 != null && XmlMeta.GetHash(text3).Hash == hash;
					});
					if (num3 < 0 || xmlElement == null)
					{
						rep.Warnings.Add($"{text}: у 0x{hash:X8} нет букв у дороги");
						continue;
					}
					global::System.Numerics.Vector3 off = vector - LodPos(hash);
					float[] box = new float[6]
					{
						LawnLettersBox[0] + off.X,
						LawnLettersBox[1] + off.Y,
						LawnLettersBox[2] + off.Z,
						LawnLettersBox[3] + off.X,
						LawnLettersBox[4] + off.Y,
						LawnLettersBox[5] + off.Z
					};
					int num4 = LawnLettersXml(xmlDocument, xmlElement, num3, box, (textMesh == null) ? null : Shifted(textMesh, off), l.Color, text2);
					if (num4 == 0)
					{
						rep.Warnings.Add($"{text}: у 0x{hash:X8} буквы у дороги не нашлись");
					}
					num2 += num4;
				}
				if (num2 != 0)
				{
					byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydd, text2);
					if (data == null || data.Length == 0)
					{
						rep.Warnings.Add(text + ": не собрался");
						continue;
					}
					File.WriteAllBytes(Path.Combine(outDir, text), data);
					num++;
				}
			}
			finally
			{
				try
				{
					Directory.Delete(text2, recursive: true);
				}
				catch
				{
				}
			}
		}
		return num;
	}

	private static XmlDocument YddXmlOwnTextures(YddFile y, string tmp)
	{
		XmlDocument xmlDocument = new XmlDocument();
		xmlDocument.LoadXml(YddXml.GetXml(y, tmp));
		foreach (XmlElement item in xmlDocument.DocumentElement.SelectNodes("Item"))
		{
			string text = item.SelectSingleNode("Name")?.InnerText;
			if (text == null)
			{
				continue;
			}
			uint hash = XmlMeta.GetHash(text).Hash;
			if (y.Dict == null || !y.Dict.TryGetValue(hash, out var value))
			{
				continue;
			}
			Texture[] source = value.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
			foreach (XmlElement item2 in item.SelectNodes("ShaderGroup/TextureDictionary/Item"))
			{
				string name = item2.SelectSingleNode("Name")?.InnerText;
				Texture texture = source.FirstOrDefault((Texture t) => string.Equals(t?.Name, name, StringComparison.OrdinalIgnoreCase));
				if (texture != null && item2.SelectSingleNode("FileName") is XmlElement xmlElement3)
				{
					string text2 = $"mg_{hash:x8}_{texture.Name}.dds";
					File.WriteAllBytes(Path.Combine(tmp, text2), DDSIO.GetDDSFile(texture));
					xmlElement3.InnerText = text2;
				}
			}
		}
		return xmlDocument;
	}

	private static TextMesh Shifted(TextMesh m, global::System.Numerics.Vector3 off)
	{
		float[] array = (float[])m.Verts.Clone();
		for (int i = 0; i < m.Count; i++)
		{
			array[i * 12] += off.X;
			array[i * 12 + 1] += off.Y;
			array[i * 12 + 2] += off.Z;
		}
		return new TextMesh
		{
			Verts = array,
			Idx = m.Idx
		};
	}

	public static string? FacadeRpfPath(ArenaBase b)
	{
		if (!b.Files.TryGetValue("sp1_10_mainwall_1.ydr", out string value))
		{
			return null;
		}
		int num = value.LastIndexOf(".rpf/", StringComparison.OrdinalIgnoreCase);
		if (num <= 0)
		{
			return null;
		}
		return value.Substring(0, num + 4);
	}

	private static bool InFacadeRpf(ArenaBase b, string rpf, string name)
	{
		if ((!b.Files.TryGetValue(name, out string value) || b.IsOutsideSource(name) || !value.StartsWith(rpf + "/", StringComparison.OrdinalIgnoreCase)) && (!b.IsOutsideSource(name) || !IsStadiumFile(name)))
		{
			if (StadiumLodHome.TryGetValue(name, out string value2))
			{
				return value2 == "x64/levels/gta5/_cityw/sanpedro_01/sp1_10.rpf";
			}
			return false;
		}
		return true;
	}

	internal static bool IsStadiumFile(string name)
	{
		if (!name.StartsWith("sp1_10_", StringComparison.OrdinalIgnoreCase))
		{
			return name.StartsWith("sp1_10+", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static byte[]? FacadePatchRpf(ArenaBase b, string outDir)
	{
		string rpf = FacadeRpfPath(b);
		if (rpf == null || !Directory.Exists(outDir))
		{
			return null;
		}
		List<string> list = (from f in Directory.GetFiles(outDir)
			where InFacadeRpf(b, rpf, Path.GetFileName(f))
			select f).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		return CopyRpfWith(b.Read(Path.GetFileName(rpf)) ?? throw new InvalidOperationException("нет " + rpf + " в основе арены"), list);
	}

	public static byte[]? FarLodPatchRpf(ArenaBase b, string outDir)
	{
		if (!Directory.Exists(outDir))
		{
			return null;
		}
		foreach (string item in from f in Directory.GetFiles(outDir)
			where StadiumLodHome.TryGetValue(Path.GetFileName(f), out string value2) && value2 == null
			select f)
		{
			File.Delete(item);
		}
		List<string> list = (from f in Directory.GetFiles(outDir)
			where StadiumLodHome.TryGetValue(Path.GetFileName(f), out string value2) && value2 == "x64/levels/gta5/_cityw/sanpedro_01/sanpedro.rpf"
			select f).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		if (b.Files.TryGetValue(Path.GetFileName("x64/levels/gta5/_cityw/sanpedro_01/sanpedro.rpf"), out string value) && value.Equals("x64/levels/gta5/_cityw/sanpedro_01/sanpedro.rpf", StringComparison.OrdinalIgnoreCase))
		{
			byte[] array = b.Read(Path.GetFileName("x64/levels/gta5/_cityw/sanpedro_01/sanpedro.rpf"));
			if (array != null)
			{
				return CopyRpfWith(array, list);
			}
		}
		throw new InvalidOperationException("нет x64/levels/gta5/_cityw/sanpedro_01/sanpedro.rpf в основе арены");
	}

	private static byte[] CopyRpfWith(byte[] src, List<string> files)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_facade_" + Guid.NewGuid().ToString("N") + ".rpf");
		try
		{
			File.WriteAllBytes(text, src);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text))
			{
				foreach (string file in files)
				{
					string name = Path.GetFileName(file).ToLowerInvariant();
					IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
					if (archiveFile != null)
					{
						rageArchiveWrapper.Root.DeleteFile(archiveFile);
					}
					byte[] array = File.ReadAllBytes(file);
					if (array.Length >= 4 && array[0] == 82 && array[1] == 83 && array[2] == 67)
					{
						IArchiveResourceFile archiveResourceFile = rageArchiveWrapper.Root.CreateResourceFile();
						archiveResourceFile.Name = name;
						archiveResourceFile.Import(new MemoryStream(array));
					}
					else
					{
						IArchiveBinaryFile archiveBinaryFile = rageArchiveWrapper.Root.CreateBinaryFile();
						archiveBinaryFile.Name = name;
						archiveBinaryFile.IsCompressed = true;
						archiveBinaryFile.UncompressedSize = (uint)array.Length;
						archiveBinaryFile.Import(new MemoryStream(array));
					}
				}
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			foreach (string file2 in files)
			{
				File.Delete(file2);
			}
			return File.ReadAllBytes(text);
		}
		finally
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch
			{
			}
		}
	}

	internal static byte[] HueBlocks(byte[] dds, byte[] bgra, int w, int h, bool dxt1)
	{
		if (dds.Length <= 128 || dds[0] != 68 || dds[1] != 68 || dds[2] != 83 || dds[3] != 32)
		{
			return dds;
		}
		if (dds[84] != 68 || dds[85] != 88 || dds[86] != 84 || dds[87] != (dxt1 ? 49 : 53) || BitConverter.ToInt32(dds, 12) != h || BitConverter.ToInt32(dds, 16) != w || bgra.Length < w * h * 4)
		{
			return dds;
		}
		int num = Math.Max(1, BitConverter.ToInt32(dds, 28));
		int block = (dxt1 ? 8 : 16);
		long num2 = 128L;
		int num3 = 0;
		int num4 = w;
		int num5 = h;
		while (num3 < num)
		{
			num2 += (long)Math.Max(1, (num4 + 3) / 4) * (long)Math.Max(1, (num5 + 3) / 4) * block;
			num3++;
			num4 = Math.Max(1, num4 / 2);
			num5 = Math.Max(1, num5 / 2);
		}
		if (num2 != dds.Length)
		{
			return dds;
		}
		byte[] o = (byte[])dds.Clone();
		byte[] array = bgra;
		int num6 = w;
		int num7 = h;
		long num8 = 128L;
		for (int i = 0; i < num; i++)
		{
			int bw = Math.Max(1, (num6 + 3) / 4);
			int num9 = Math.Max(1, (num7 + 3) / 4);
			byte[] cur = array;
			int lw = num6;
			int lh = num7;
			long start = num8;
			Parallel.For(0, num9, (int by) =>
			{
				int[] array2 = new int[48];
				byte[] array3 = new byte[8];
				for (int j = 0; j < bw; j++)
				{
					for (int k = 0; k < 16; k++)
					{
						int num10 = Math.Min(lw - 1, j * 4 + (k & 3));
						int num11 = (Math.Min(lh - 1, by * 4 + (k >> 2)) * lw + num10) * 4;
						array2[k * 3] = cur[num11 + 2];
						array2[k * 3 + 1] = cur[num11 + 1];
						array2[k * 3 + 2] = cur[num11];
					}
					if (HueBlock(array2, array3))
					{
						Buffer.BlockCopy(array3, 0, o, (int)(start + ((long)by * (long)bw + j) * block + ((!dxt1) ? 8 : 0)), 8);
					}
				}
			});
			num8 += (long)bw * (long)num9 * block;
			if (i + 1 < num)
			{
				(array, num6, num7) = Half(array, num6, num7);
			}
		}
		return o;
	}

	internal static bool HueBlock(int[] p, byte[] dst)
	{
		bool flag = true;
		for (int i = 3; (i < 48) & flag; i += 3)
		{
			flag = p[i] == p[0] && p[i + 1] == p[1] && p[i + 2] == p[2];
		}
		if (flag)
		{
			SolidColorBlock((r: (byte)p[0], g: (byte)p[1], b: (byte)p[2]), dst);
			return true;
		}
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		for (int j = 0; j < 48; j += 3)
		{
			num += (double)p[j];
			num2 += (double)p[j + 1];
			num3 += (double)p[j + 2];
		}
		double num4 = Math.Sqrt(num * num + num2 * num2 + num3 * num3);
		if (num4 < 1E-09)
		{
			return false;
		}
		double num5 = num / num4;
		double num6 = num2 / num4;
		double num7 = num3 / num4;
		Span<double> span = stackalloc double[16];
		double num8 = double.MaxValue;
		double num9 = double.MinValue;
		for (int k = 0; k < 16; k++)
		{
			int num10 = p[k * 3];
			int num11 = p[k * 3 + 1];
			int num12 = p[k * 3 + 2];
			double num13 = (double)num10 * num5 + (double)num11 * num6 + (double)num12 * num7;
			if ((double)(num10 * num10 + num11 * num11 + num12 * num12) - num13 * num13 > 1.5625)
			{
				return false;
			}
			span[k] = num13;
			num8 = Math.Min(num8, num13);
			num9 = Math.Max(num9, num13);
		}
		Span<int> span2 = stackalloc int[4];
		Span<int> span3 = stackalloc int[4];
		Nearest565(num5, num6, num7, num9, span2);
		Nearest565(num5, num6, num7, num8, span3);
		Span<int> span4 = stackalloc int[34];
		int num14 = 0;
		Span<int> span5 = span2;
		for (int l = 0; l < span5.Length; l++)
		{
			int num15 = span5[l];
			Span<int> span6 = span3;
			for (int m = 0; m < span6.Length; m++)
			{
				int num16 = span6[m];
				span4[num14++] = num15;
				span4[num14++] = num16;
			}
		}
		Span<byte> dst2 = stackalloc byte[8];
		SolidColorBlock((r: (byte)Math.Round(num / 16.0), g: (byte)Math.Round(num2 / 16.0), b: (byte)Math.Round(num3 / 16.0)), dst2);
		span4[num14++] = dst2[0] | (dst2[1] << 8);
		span4[num14++] = dst2[2] | (dst2[3] << 8);
		Span<double> along = stackalloc double[4];
		Span<double> off = stackalloc double[4];
		double num17 = double.MaxValue;
		int num18 = 0;
		int num19 = 0;
		for (int n = 0; n < num14; n += 2)
		{
			Palette(span4[n], span4[n + 1], num5, num6, num7, along, off);
			double num20 = 0.0;
			for (int num21 = 0; num21 < 16; num21++)
			{
				if (!(num20 < num17))
				{
					break;
				}
				double num22 = double.MaxValue;
				for (int num23 = 0; num23 < 4; num23++)
				{
					num22 = Math.Min(num22, off[num23] + (along[num23] - span[num21]) * (along[num23] - span[num21]));
				}
				num20 += num22;
			}
			if (num20 < num17)
			{
				num17 = num20;
				num18 = span4[n];
				num19 = span4[n + 1];
			}
		}
		Palette(num18, num19, num5, num6, num7, along, off);
		uint num24 = 0u;
		if (num18 != num19)
		{
			for (int num25 = 0; num25 < 16; num25++)
			{
				int num26 = 0;
				double num27 = double.MaxValue;
				for (int num28 = 0; num28 < 4; num28++)
				{
					double num29 = off[num28] + (along[num28] - span[num25]) * (along[num28] - span[num25]);
					if (num29 < num27)
					{
						num27 = num29;
						num26 = num28;
					}
				}
				num24 |= (uint)(num26 << 2 * num25);
			}
		}
		if (num18 < num19)
		{
			int num30 = num19;
			num19 = num18;
			num18 = num30;
			num24 ^= 0x55555555;
		}
		dst[0] = (byte)num18;
		dst[1] = (byte)(num18 >> 8);
		dst[2] = (byte)num19;
		dst[3] = (byte)(num19 >> 8);
		dst[4] = (byte)num24;
		dst[5] = (byte)(num24 >> 8);
		dst[6] = (byte)(num24 >> 16);
		dst[7] = (byte)(num24 >> 24);
		return true;
	}

	private static int Expand5(int v)
	{
		return (v << 3) | (v >> 2);
	}

	private static int Expand6(int v)
	{
		return (v << 2) | (v >> 4);
	}

	private static void Palette(int c0, int c1, double ur, double ug, double ub, Span<double> along, Span<double> off)
	{
		double num = Expand5((c0 >> 11) & 0x1F);
		double num2 = Expand6((c0 >> 5) & 0x3F);
		double num3 = Expand5(c0 & 0x1F);
		double num4 = Expand5((c1 >> 11) & 0x1F);
		double num5 = Expand6((c1 >> 5) & 0x3F);
		double num6 = Expand5(c1 & 0x1F);
		for (int i = 0; i < 4; i++)
		{
			double num7 = i switch
			{
				0 => 1.0, 
				1 => 0.0, 
				2 => 2.0 / 3.0, 
				_ => 1.0 / 3.0, 
			};
			double num8 = num * num7 + num4 * (1.0 - num7);
			double num9 = num2 * num7 + num5 * (1.0 - num7);
			double num10 = num3 * num7 + num6 * (1.0 - num7);
			double num11 = num8 * ur + num9 * ug + num10 * ub;
			along[i] = num11;
			off[i] = 16.0 * Math.Max(0.0, num8 * num8 + num9 * num9 + num10 * num10 - num11 * num11);
		}
	}

	private static void Nearest565(double ur, double ug, double ub, double t, Span<int> best)
	{
		Span<double> span = stackalloc double[best.Length];
		span.Fill(double.MaxValue);
		best.Fill(0);
		int num = (int)Math.Round(t * ur * 31.0 / 255.0);
		int num2 = (int)Math.Round(t * ug * 63.0 / 255.0);
		int num3 = (int)Math.Round(t * ub * 31.0 / 255.0);
		for (int i = Math.Max(0, num - 2); i <= Math.Min(31, num + 2); i++)
		{
			for (int j = Math.Max(0, num2 - 2); j <= Math.Min(63, num2 + 2); j++)
			{
				for (int k = Math.Max(0, num3 - 2); k <= Math.Min(31, num3 + 2); k++)
				{
					double num4 = Expand5(i);
					double num5 = Expand6(j);
					double num6 = Expand5(k);
					double num7 = num4 * ur + num5 * ug + num6 * ub;
					double num8 = 16.0 * Math.Max(0.0, num4 * num4 + num5 * num5 + num6 * num6 - num7 * num7) + (num7 - t) * (num7 - t);
					int num9 = (i << 11) | (j << 5) | k;
					for (int l = 0; l < best.Length; l++)
					{
						if (!(num8 >= span[l]))
						{
							for (int num10 = best.Length - 1; num10 > l; num10--)
							{
								span[num10] = span[num10 - 1];
								best[num10] = best[num10 - 1];
							}
							span[l] = num8;
							best[l] = num9;
							break;
						}
					}
				}
			}
		}
	}

	internal static int BuildMloProps(ArenaBase b, string mloName, IReadOnlyList<MloProp> props, string outDir, Report rep)
	{
		if (props.Count == 0)
		{
			return 0;
		}
		ArenaMlo arenaMlo = b.Mlos.FirstOrDefault((ArenaMlo m) => m.Placed && m.Name.Equals(mloName, StringComparison.OrdinalIgnoreCase));
		if (arenaMlo == null)
		{
			rep.Warnings.Add("нет интерьера " + mloName + " в основе - предметы не поставить");
			return 0;
		}
		YtypDocs ytypDocs = new YtypDocs();
		if (b.Archetypes.TryGetValue(JenkHash.GenHash(arenaMlo.Name.ToLowerInvariant()), out Archetype value))
		{
			string text = value.Ytyp?.RpfFileEntry?.Name;
			if (text != null && File.Exists(Path.Combine(outDir, text)))
			{
				YtypFile built0 = new YtypFile();
				built0.Load(File.ReadAllBytes(Path.Combine(outDir, text)));
				ytypDocs.Edit(text, () => MetaXml.GetXml(built0, out var _));
			}
		}
		int num = 0;
		foreach (MloProp prop in props)
		{
			try
			{
				global::System.Numerics.Vector3 world = arenaMlo.Position + global::System.Numerics.Vector3.Transform(prop.Local, arenaMlo.Orientation);
				var (arenaMlo2, num2) = PlaceOf(b, world);
				if (arenaMlo2 != arenaMlo)
				{
					num2 = NearestRoom(arenaMlo, prop.Local);
				}
				if (num2 < 0)
				{
					rep.Warnings.Add(prop.Id + ": " + prop.Archetype + " - вне комнат интерьера");
					continue;
				}
				global::System.Numerics.Quaternion value2 = global::System.Numerics.Quaternion.Normalize(global::System.Numerics.Quaternion.Inverse(global::System.Numerics.Quaternion.CreateFromAxisAngle(global::System.Numerics.Vector3.UnitZ, prop.YawDeg * (float)Math.PI / 180f)));
				if (AddMloEntity(b, ytypDocs, arenaMlo, num2, prop.Archetype, prop.Local, prop.LodDist, value2, 1f, 1f, "mg_int_" + prop.Id))
				{
					num++;
				}
				else
				{
					rep.Warnings.Add(prop.Id + ": " + prop.Archetype + " - некуда поставить");
				}
			}
			catch (Exception ex)
			{
				rep.Warnings.Add($"{prop.Id}: {prop.Archetype} - {ex.Message}");
			}
		}
		ytypDocs.Save(outDir, rep);
		rep.Added += num;
		return num;
	}

	internal static int NearestRoom(ArenaMlo mlo, global::System.Numerics.Vector3 local)
	{
		int result = -1;
		float num = float.MaxValue;
		for (int i = 0; i < mlo.Rooms.Count; i++)
		{
			ArenaRoom arenaRoom = mlo.Rooms[i];
			if (!arenaRoom.Name.Equals("limbo", StringComparison.OrdinalIgnoreCase))
			{
				global::System.Numerics.Vector3 min = global::System.Numerics.Vector3.Min(arenaRoom.Min, arenaRoom.Max);
				global::System.Numerics.Vector3 max = global::System.Numerics.Vector3.Max(arenaRoom.Min, arenaRoom.Max);
				float num2 = global::System.Numerics.Vector3.Distance(local, global::System.Numerics.Vector3.Clamp(local, min, max));
				if (num2 < num)
				{
					num = num2;
					result = i;
				}
			}
		}
		if (!(num <= 3f))
		{
			return -1;
		}
		return result;
	}

	internal static DrawableModel[]? LevelModels(DrawableBase dr, int level)
	{
		DrawableModelsBlock drawableModels = dr.DrawableModels;
		if (drawableModels == null)
		{
			return null;
		}
		return level switch
		{
			0 => drawableModels.High, 
			1 => drawableModels.Med, 
			2 => drawableModels.Low, 
			3 => drawableModels.VLow, 
			_ => null, 
		};
	}

	internal static int SceneLevel(DrawableBase dr)
	{
		for (int i = 0; i < LevelTags.Length; i++)
		{
			DrawableModel[] array = LevelModels(dr, i);
			if (array != null && array.Length > 0)
			{
				return i;
			}
		}
		return -1;
	}

	internal static LevelMesh? ReadLevelMesh(DrawableBase dr, int level, DrawableModel model, DrawableGeometry? g)
	{
		VertexData vertexData = g?.VertexData;
		if (vertexData?.VertexBytes == null || g.IndexBuffer?.Indices == null || vertexData.Info == null)
		{
			return null;
		}
		VertexDeclaration info = vertexData.Info;
		int stride = info.Stride;
		int vertexCount = vertexData.VertexCount;
		if (stride <= 0 || (long)vertexCount * (long)stride > vertexData.VertexBytes.Length)
		{
			return null;
		}
		if ((info.Flags & 1) == 0)
		{
			return null;
		}
		int num = Off(VertexSemantics.Position);
		int num2 = Off(VertexSemantics.Normal);
		int num3 = Off(VertexSemantics.TexCoord0);
		if (num < 0)
		{
			return null;
		}
		VertexComponentType componentType = info.GetComponentType(0);
		VertexComponentType t = ((num2 >= 0) ? info.GetComponentType(3) : VertexComponentType.Nothing);
		VertexComponentType t2 = ((num3 >= 0) ? info.GetComponentType(6) : VertexComponentType.Nothing);
		DrawableBase d = ((dr.Skeleton == null && dr is FragDrawable { OwnerDrawable: { } ownerDrawable }) ? ownerDrawable : dr);
		Matrix4x4? matrix4x2;
		if (model.HasSkin == 0 && model.BoneIndex > 0)
		{
			Matrix4x4? matrix4x = BoneMatrix(d, model.BoneIndex);
			if (matrix4x.HasValue)
			{
				Matrix4x4 valueOrDefault = matrix4x.GetValueOrDefault();
				if (!valueOrDefault.IsIdentity)
				{
					matrix4x2 = valueOrDefault;
					goto IL_0163;
				}
			}
		}
		matrix4x2 = null;
		goto IL_0163;
		IL_0163:
		Matrix4x4? matrix4x3 = matrix4x2;
		LevelMesh levelMesh = new LevelMesh
		{
			Level = level,
			Model = model,
			Geom = g,
			Idx = g.IndexBuffer.Indices,
			Pos = new global::System.Numerics.Vector3[vertexCount]
		};
		if (num2 >= 0)
		{
			levelMesh.Nrm = new global::System.Numerics.Vector3[vertexCount];
		}
		if (num3 >= 0)
		{
			levelMesh.Uv = new global::System.Numerics.Vector2[vertexCount];
		}
		byte[] vertexBytes = vertexData.VertexBytes;
		for (int i = 0; i < vertexCount; i++)
		{
			int num4 = i * stride;
			global::System.Numerics.Vector3 vector = ArenaSceneExporter.Read3(vertexBytes, num4 + num, componentType);
			if (matrix4x3.HasValue)
			{
				Matrix4x4 valueOrDefault2 = matrix4x3.GetValueOrDefault();
				vector = global::System.Numerics.Vector3.Transform(vector, valueOrDefault2);
			}
			levelMesh.Pos[i] = vector;
			if (levelMesh.Nrm != null)
			{
				global::System.Numerics.Vector3 vector2 = ArenaSceneExporter.Read3(vertexBytes, num4 + num2, t);
				if (matrix4x3.HasValue)
				{
					Matrix4x4 valueOrDefault3 = matrix4x3.GetValueOrDefault();
					vector2 = global::System.Numerics.Vector3.TransformNormal(vector2, valueOrDefault3);
				}
				levelMesh.Nrm[i] = ((vector2.LengthSquared() > 1E-12f) ? global::System.Numerics.Vector3.Normalize(vector2) : global::System.Numerics.Vector3.UnitZ);
			}
			if (levelMesh.Uv != null)
			{
				levelMesh.Uv[i] = ArenaSceneExporter.Read2(vertexBytes, num4 + num3, t2);
			}
		}
		return levelMesh;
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

	internal static List<LevelMesh> LevelMeshes(DrawableBase dr, int level)
	{
		List<LevelMesh> list = new List<LevelMesh>();
		DrawableModel[] array = LevelModels(dr, level) ?? Array.Empty<DrawableModel>();
		foreach (DrawableModel drawableModel in array)
		{
			DrawableGeometry[] array2 = drawableModel?.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry g in array2)
			{
				if (drawableModel != null)
				{
					LevelMesh levelMesh = ReadLevelMesh(dr, level, drawableModel, g);
					if (levelMesh != null)
					{
						list.Add(levelMesh);
					}
				}
			}
		}
		return list;
	}

	internal static List<LevelMesh> SceneMeshes(DrawableBase dr)
	{
		int num = SceneLevel(dr);
		if (num >= 0)
		{
			return LevelMeshes(dr, num);
		}
		return new List<LevelMesh>();
	}

	internal static List<LevelMesh> LowerMeshes(DrawableBase dr)
	{
		List<LevelMesh> list = new List<LevelMesh>();
		int num = SceneLevel(dr);
		if (num < 0)
		{
			return list;
		}
		for (int i = num + 1; i < LevelTags.Length; i++)
		{
			list.AddRange(LevelMeshes(dr, i));
		}
		return list;
	}

	internal static List<LevelMesh> DamagedMeshes(DrawableBase dr)
	{
		List<LevelMesh> list = new List<LevelMesh>();
		if (!(dr is FragDrawable { OwnerFragment: { } ownerFragment }) || ownerFragment.Drawable != dr)
		{
			return list;
		}
		FragDrawable[] array = ownerFragment.DrawableArray?.data_items ?? Array.Empty<FragDrawable>();
		foreach (FragDrawable fragDrawable2 in array)
		{
			if (fragDrawable2 != null && fragDrawable2 != dr)
			{
				for (int j = 0; j < LevelTags.Length; j++)
				{
					list.AddRange(LevelMeshes(fragDrawable2, j));
				}
			}
		}
		return list;
	}

	internal static string? DiffuseOf(DrawableBase dr, DrawableGeometry g)
	{
		ShaderFX[] array = dr.ShaderGroup?.Shaders?.data_items;
		if (array == null || g.ShaderID >= array.Length)
		{
			return null;
		}
		return ArenaSceneExporter.ShaderParams(array[g.ShaderID]).Tex("DiffuseSampler");
	}

	private static void Collapse(ushort[] idx, int t)
	{
		idx[t + 1] = idx[t];
		idx[t + 2] = idx[t];
	}

	internal static global::System.Numerics.Vector3 ClosestOnTri(global::System.Numerics.Vector3 p, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, out global::System.Numerics.Vector3 bary)
	{
		global::System.Numerics.Vector3 vector = b - a;
		global::System.Numerics.Vector3 vector2 = c - a;
		global::System.Numerics.Vector3 vector3 = p - a;
		float num = global::System.Numerics.Vector3.Dot(vector, vector3);
		float num2 = global::System.Numerics.Vector3.Dot(vector2, vector3);
		if (num <= 0f && num2 <= 0f)
		{
			bary = new global::System.Numerics.Vector3(1f, 0f, 0f);
			return a;
		}
		global::System.Numerics.Vector3 vector4 = p - b;
		float num3 = global::System.Numerics.Vector3.Dot(vector, vector4);
		float num4 = global::System.Numerics.Vector3.Dot(vector2, vector4);
		if (num3 >= 0f && num4 <= num3)
		{
			bary = new global::System.Numerics.Vector3(0f, 1f, 0f);
			return b;
		}
		float num5 = num * num4 - num3 * num2;
		if (num5 <= 0f && num >= 0f && num3 <= 0f)
		{
			float num6 = ((num - num3 == 0f) ? 0f : (num / (num - num3)));
			bary = new global::System.Numerics.Vector3(1f - num6, num6, 0f);
			return a + vector * num6;
		}
		global::System.Numerics.Vector3 vector5 = p - c;
		float num7 = global::System.Numerics.Vector3.Dot(vector, vector5);
		float num8 = global::System.Numerics.Vector3.Dot(vector2, vector5);
		if (num8 >= 0f && num7 <= num8)
		{
			bary = new global::System.Numerics.Vector3(0f, 0f, 1f);
			return c;
		}
		float num9 = num7 * num2 - num * num8;
		if (num9 <= 0f && num2 >= 0f && num8 <= 0f)
		{
			float num10 = ((num2 - num8 == 0f) ? 0f : (num2 / (num2 - num8)));
			bary = new global::System.Numerics.Vector3(1f - num10, 0f, num10);
			return a + vector2 * num10;
		}
		float num11 = num3 * num8 - num7 * num4;
		if (num11 <= 0f && num4 - num3 >= 0f && num7 - num8 >= 0f)
		{
			float num12 = ((num4 - num3 + (num7 - num8) == 0f) ? 0f : ((num4 - num3) / (num4 - num3 + (num7 - num8))));
			bary = new global::System.Numerics.Vector3(0f, 1f - num12, num12);
			return b + (c - b) * num12;
		}
		float num13 = num11 + num9 + num5;
		if (MathF.Abs(num13) < 1E-20f)
		{
			bary = new global::System.Numerics.Vector3(1f, 0f, 0f);
			return a;
		}
		float num14 = num9 / num13;
		float num15 = num5 / num13;
		bary = new global::System.Numerics.Vector3(1f - num14 - num15, num14, num15);
		return a + vector * num14 + vector2 * num15;
	}

	internal static float CellFor(IEnumerable<LevelMesh> meshes)
	{
		double num = 0.0;
		int num2 = 0;
		foreach (LevelMesh mesh in meshes)
		{
			for (int i = 0; i + 2 < mesh.Idx.Length; i += 3)
			{
				if (mesh.Live(i))
				{
					global::System.Numerics.Vector3 value = mesh.Pos[mesh.Idx[i]];
					global::System.Numerics.Vector3 value2 = mesh.Pos[mesh.Idx[i + 1]];
					global::System.Numerics.Vector3 value3 = mesh.Pos[mesh.Idx[i + 2]];
					global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Max(value, global::System.Numerics.Vector3.Max(value2, value3)) - global::System.Numerics.Vector3.Min(value, global::System.Numerics.Vector3.Min(value2, value3));
					num += (double)Math.Max(vector.X, Math.Max(vector.Y, vector.Z));
					num2++;
				}
			}
		}
		if (num2 != 0)
		{
			return Math.Clamp((float)(num / (double)num2), 0.05f, 1f);
		}
		return 0.25f;
	}

	internal static float MatchRadius(IEnumerable<LevelMesh> meshes)
	{
		global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(float.MaxValue);
		global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(float.MinValue);
		foreach (LevelMesh mesh in meshes)
		{
			global::System.Numerics.Vector3[] pos = mesh.Pos;
			foreach (global::System.Numerics.Vector3 value in pos)
			{
				vector = global::System.Numerics.Vector3.Min(vector, value);
				vector2 = global::System.Numerics.Vector3.Max(vector2, value);
			}
		}
		if (vector.X > vector2.X)
		{
			return 0.3f;
		}
		return Math.Clamp((vector2 - vector).Length() * 0.05f, 0.3f, 1.5f);
	}

	internal static int HideLowerLike(DrawableBase dr, List<(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c)> gone)
	{
		if (gone.Count == 0)
		{
			return 0;
		}
		List<LevelMesh> list = LowerMeshes(dr);
		list.AddRange(DamagedMeshes(dr));
		if (list.Count == 0)
		{
			return 0;
		}
		List<LevelMesh> list2 = SceneMeshes(dr);
		List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list3 = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
		foreach (LevelMesh item in list2)
		{
			for (int i = 0; i + 2 < item.Idx.Length; i += 3)
			{
				if (item.Live(i))
				{
					list3.Add((item.Pos[item.Idx[i]], item.Pos[item.Idx[i + 1]], item.Pos[item.Idx[i + 2]]));
				}
			}
		}
		int num = 0;
		if (list3.Count == 0)
		{
			foreach (LevelMesh item2 in list)
			{
				for (int j = 0; j + 2 < item2.Idx.Length; j += 3)
				{
					if (item2.Live(j))
					{
						Collapse(item2.Idx, j);
						num++;
					}
				}
			}
			return num;
		}
		float maxDist = MatchRadius(list2);
		TriGrid triGrid = new TriGrid(CellFor(list2));
		foreach (var (a, b, c) in gone)
		{
			triGrid.Add(a, b, c, 1);
		}
		foreach (var (a2, b2, c2) in list3)
		{
			triGrid.Add(a2, b2, c2, 0);
		}
		foreach (LevelMesh item3 in list)
		{
			for (int k = 0; k + 2 < item3.Idx.Length; k += 3)
			{
				if (!item3.Live(k))
				{
					continue;
				}
				global::System.Numerics.Vector3 vector = item3.Pos[item3.Idx[k]];
				global::System.Numerics.Vector3 vector2 = item3.Pos[item3.Idx[k + 1]];
				global::System.Numerics.Vector3 vector3 = item3.Pos[item3.Idx[k + 2]];
				int num2 = 0;
				int num3 = 0;
				global::System.Numerics.Vector3[] faceSamples = FaceSamples;
				for (int l = 0; l < faceSamples.Length; l++)
				{
					global::System.Numerics.Vector3 vector4 = faceSamples[l];
					int num4 = triGrid.Nearest(vector * vector4.X + vector2 * vector4.Y + vector3 * vector4.Z, maxDist, out var _, out var _);
					if (num4 >= 0)
					{
						if (triGrid.Tag(num4) == 1)
						{
							num2++;
						}
						else
						{
							num3++;
						}
					}
				}
				if (num2 > num3)
				{
					Collapse(item3.Idx, k);
					num++;
				}
			}
		}
		return num;
	}

	internal static int FixUvLower(DrawableBase dr, IReadOnlyDictionary<int, List<double[]>> fixes)
	{
		List<LevelMesh> list = SceneMeshes(dr);
		Dictionary<string, List<double[]>> dictionary = new Dictionary<string, List<double[]>>(StringComparer.OrdinalIgnoreCase);
		foreach (var (num2, collection) in fixes)
		{
			if (num2 < 0 || num2 >= list.Count)
			{
				continue;
			}
			string text = DiffuseOf(dr, list[num2].Geom);
			if (text != null)
			{
				if (!dictionary.TryGetValue(text, out var value))
				{
					value = (dictionary[text] = new List<double[]>());
				}
				value.AddRange(collection);
			}
		}
		int num3 = 0;
		if (dictionary.Count == 0)
		{
			return 0;
		}
		Dictionary<string, List<UvTwin>> dictionary2 = HighTwins(dr, list, dictionary);
		foreach (LevelMesh item in LowerMeshes(dr).Concat(DamagedMeshes(dr)))
		{
			string text2 = DiffuseOf(dr, item.Geom);
			if (text2 != null && dictionary.TryGetValue(text2, out var value2))
			{
				num3 += FixUvMesh(item, value2, lower: true, dictionary2.TryGetValue(text2, out var value3) ? value3 : null);
			}
		}
		return num3;
	}

	private static Dictionary<string, List<UvTwin>> HighTwins(DrawableBase dr, List<LevelMesh> scene, Dictionary<string, List<double[]>> byTex)
	{
		Dictionary<string, List<UvTwin>> dictionary = new Dictionary<string, List<UvTwin>>(StringComparer.OrdinalIgnoreCase);
		foreach (LevelMesh item in scene)
		{
			if (item.Uv == null)
			{
				continue;
			}
			string text = DiffuseOf(dr, item.Geom);
			if (text == null || !byTex.TryGetValue(text, out List<double[]> value))
			{
				continue;
			}
			foreach (List<int> item2 in IndexPieces(item.Idx, item.Pos.Length))
			{
				global::System.Numerics.Vector3 lo = new global::System.Numerics.Vector3(float.MaxValue);
				global::System.Numerics.Vector3 hi = new global::System.Numerics.Vector3(float.MinValue);
				double num = double.MaxValue;
				double num2 = double.MaxValue;
				double num3 = double.MinValue;
				double num4 = double.MinValue;
				foreach (int item3 in item2)
				{
					lo = global::System.Numerics.Vector3.Min(lo, item.Pos[item3]);
					hi = global::System.Numerics.Vector3.Max(hi, item.Pos[item3]);
					global::System.Numerics.Vector2 vector = item.Uv[item3];
					num = Math.Min(num, vector.X);
					num2 = Math.Min(num2, vector.Y);
					num3 = Math.Max(num3, vector.X);
					num4 = Math.Max(num4, vector.Y);
				}
				if (!value.Any((double[] f) => f.Length >= 14 && InFixBox(f, lo, hi, 0.02)))
				{
					if (!dictionary.TryGetValue(text, out var value2))
					{
						value2 = (dictionary[text] = new List<UvTwin>());
					}
					value2.Add(new UvTwin(lo, hi, num, num2, num3, num4));
				}
			}
		}
		return dictionary;
	}

	private static bool NearerTwin(global::System.Numerics.Vector3 p, double[] f, IReadOnlyList<UvTwin>? twins)
	{
		if (twins == null || twins.Count == 0 || f.Length < 14)
		{
			return false;
		}
		float num = BoxDist(p, new global::System.Numerics.Vector3((float)f[8], (float)f[9], (float)f[10]), new global::System.Numerics.Vector3((float)f[11], (float)f[12], (float)f[13]));
		var (num2, num3) = FixShift(f);
		foreach (UvTwin twin in twins)
		{
			double num4 = Math.Min(twin.U1 - num2, f[2]) - Math.Max(twin.U0 - num2, f[0]);
			double num5 = Math.Min(twin.V1 - num3, f[3]) - Math.Max(twin.V0 - num3, f[1]);
			double num6 = ((num4 <= 0.0 || num5 <= 0.0) ? 0.0 : (num4 * num5));
			double num7 = (twin.U1 - twin.U0) * (twin.V1 - twin.V0) + (f[2] - f[0]) * (f[3] - f[1]) - num6;
			if (!(num7 <= 0.0) && !(num6 / num7 <= 0.8) && BoxDist(p, twin.Lo, twin.Hi) + 0.01f < num)
			{
				return true;
			}
		}
		return false;
	}

	private static float BoxDist(global::System.Numerics.Vector3 p, global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi)
	{
		return global::System.Numerics.Vector3.Max(global::System.Numerics.Vector3.Zero, global::System.Numerics.Vector3.Max(lo - p, p - hi)).Length();
	}

	internal static (double su, double sv) FixShift(double[] f)
	{
		if (f.Length < 16)
		{
			return (su: 0.0, sv: 0.0);
		}
		return (su: f[14], sv: f[15]);
	}

	private static bool InFixBox(double[] f, global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi, double slack)
	{
		if ((double)lo.X >= f[8] - slack && (double)lo.Y >= f[9] - slack && (double)lo.Z >= f[10] - slack && (double)hi.X <= f[11] + slack && (double)hi.Y <= f[12] + slack)
		{
			return (double)hi.Z <= f[13] + slack;
		}
		return false;
	}

	internal static List<List<int>> IndexPieces(ushort[] idx, int n)
	{
		int[] parent = new int[n];
		for (int i = 0; i < n; i++)
		{
			parent[i] = i;
		}
		bool[] array = new bool[n];
		for (int j = 0; j + 2 < idx.Length; j += 3)
		{
			int num = idx[j];
			int num2 = idx[j + 1];
			int num3 = idx[j + 2];
			if (num < n && num2 < n && num3 < n)
			{
				bool flag;
				array[num2] = (flag = (array[num3] = true));
				array[num] = flag;
				parent[Find(num2)] = Find(num);
				parent[Find(num3)] = Find(num);
			}
		}
		Dictionary<int, List<int>> dictionary = new Dictionary<int, List<int>>();
		for (int k = 0; k < n; k++)
		{
			if (array[k])
			{
				int key = Find(k);
				if (!dictionary.TryGetValue(key, out var value))
				{
					value = (dictionary[key] = new List<int>());
				}
				value.Add(k);
			}
		}
		return dictionary.Values.ToList();
		int Find(int x)
		{
			while (parent[x] != x)
			{
				parent[x] = parent[parent[x]];
				x = parent[x];
			}
			return x;
		}
	}

	internal static int PlanarUvLower(DrawableBase dr, IEnumerable<int> meshes)
	{
		List<LevelMesh> scene = SceneMeshes(dr);
		HashSet<string> hashSet = new HashSet<string>((from mi in meshes
			where mi >= 0 && mi < scene.Count
			select DiffuseOf(dr, scene[mi].Geom)).OfType<string>(), StringComparer.OrdinalIgnoreCase);
		int num = 0;
		if (hashSet.Count == 0)
		{
			return 0;
		}
		foreach (LevelMesh item in LowerMeshes(dr).Concat(DamagedMeshes(dr)))
		{
			string text = DiffuseOf(dr, item.Geom);
			if (text != null && hashSet.Contains(text) && HasFlatUvFaces(item))
			{
				num += PlanarUvMesh(item);
			}
		}
		return num;
	}

	private static double BoxSlack(double[] f)
	{
		double num = f[11] - f[8];
		double num2 = f[12] - f[9];
		double num3 = f[13] - f[10];
		return Math.Clamp(Math.Sqrt(num * num + num2 * num2 + num3 * num3) * 0.15, 0.05, 0.3);
	}

	private static int FixUvVerts(LevelMesh mesh, List<int> verts, List<double[]> fixes, Func<int, (float u, float v)> get, Action<int, float, float> set, IReadOnlyList<UvTwin>? twins = null)
	{
		int num = 0;
		foreach (int vert in verts)
		{
			(float, float) tuple = get(vert);
			float item = tuple.Item1;
			float item2 = tuple.Item2;
			global::System.Numerics.Vector3 p = mesh.Pos[vert];
			double[] array = null;
			double num2 = double.MaxValue;
			foreach (double[] fix in fixes)
			{
				if (fix.Length < 8 || fix[2] <= fix[0] || fix[3] <= fix[1])
				{
					continue;
				}
				var (num3, num4) = FixShift(fix);
				if ((double)item - num3 < fix[0] - 0.0001 || (double)item - num3 > fix[2] + 0.0001 || (double)item2 - num4 < fix[1] - 0.0001 || (double)item2 - num4 > fix[3] + 0.0001)
				{
					continue;
				}
				if (fix.Length >= 14)
				{
					double num5 = BoxSlack(fix);
					if ((double)p.X < fix[8] - num5 || (double)p.Y < fix[9] - num5 || (double)p.Z < fix[10] - num5 || (double)p.X > fix[11] + num5 || (double)p.Y > fix[12] + num5 || (double)p.Z > fix[13] + num5)
					{
						continue;
					}
				}
				double num6 = (fix[2] - fix[0]) * (fix[3] - fix[1]);
				if (num6 < num2)
				{
					num2 = num6;
					array = fix;
				}
			}
			if (array != null && !NearerTwin(p, array, twins))
			{
				var (num7, num8) = FixShift(array);
				set(vert, (float)(array[4] + ((double)item - num7 - array[0]) * (array[6] - array[4]) / (array[2] - array[0])), (float)(array[5] + ((double)item2 - num8 - array[1]) * (array[7] - array[5]) / (array[3] - array[1])));
				num++;
			}
		}
		return num;
	}

	private static bool HasFlatUvFaces(LevelMesh m)
	{
		if (m.Uv == null)
		{
			return false;
		}
		for (int i = 0; i + 2 < m.Idx.Length; i += 3)
		{
			if (m.Live(i))
			{
				global::System.Numerics.Vector2 vector = m.Uv[m.Idx[i]];
				global::System.Numerics.Vector2 vector2 = m.Uv[m.Idx[i + 1]];
				global::System.Numerics.Vector2 vector3 = m.Uv[m.Idx[i + 2]];
				if (MathF.Abs(vector.X - vector2.X) + MathF.Abs(vector.X - vector3.X) + MathF.Abs(vector.Y - vector2.Y) + MathF.Abs(vector.Y - vector3.Y) <= 1E-05f)
				{
					return true;
				}
			}
		}
		return false;
	}

	internal static List<(string pal, int col, string hex)> LodPaletteVotes(DrawableBase d, string palName, IReadOnlyDictionary<string, string> cols)
	{
		List<(string, int, string)> list = new List<(string, int, string)>();
		int num = SceneLevel(d);
		if (num < 0 || num + 1 >= LevelTags.Length)
		{
			return list;
		}
		Dictionary<int, string> edited = new Dictionary<int, string>();
		foreach (var (s, value) in cols)
		{
			if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) && result >= 0)
			{
				edited[result] = value;
			}
		}
		if (edited.Count == 0)
		{
			return list;
		}
		ShaderFX[] shaders = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		List<LevelMesh> list2 = LevelMeshes(d, num);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (LevelMesh item10 in list2)
		{
			(string, string) tuple = Tex(item10);
			var (text3, _) = tuple;
			if (text3 == null)
			{
				continue;
			}
			string item = tuple.Item2;
			if (Is(item, palName))
			{
				byte[] array = VertexBlue(item10.Geom);
				if (array != null && array.Any((byte c) => edited.ContainsKey(c)))
				{
					hashSet.Add(text3);
				}
			}
		}
		if (hashSet.Count == 0)
		{
			return list;
		}
		float maxDist = MatchRadius(list2);
		Dictionary<string, (TriGrid, List<(LevelMesh, byte[], int)>)> dictionary = new Dictionary<string, (TriGrid, List<(LevelMesh, byte[], int)>)>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (LevelMesh item11 in list2)
		{
			(string, string) tuple = Tex(item11);
			var (text4, _) = tuple;
			if (text4 == null)
			{
				continue;
			}
			string item2 = tuple.Item2;
			if (!Is(item2, palName) || !hashSet.Contains(text4))
			{
				continue;
			}
			byte[] array2 = VertexBlue(item11.Geom);
			if (array2 == null)
			{
				continue;
			}
			if (!dictionary.TryGetValue(text4, out var value2))
			{
				value2 = (dictionary[text4] = (new TriGrid(CellFor(list2)), new List<(LevelMesh, byte[], int)>()));
			}
			for (int num2 = 0; num2 + 2 < item11.Idx.Length; num2 += 3)
			{
				if (item11.Live(num2))
				{
					value2.Item1.Add(item11.Pos[item11.Idx[num2]], item11.Pos[item11.Idx[num2 + 1]], item11.Pos[item11.Idx[num2 + 2]], value2.Item2.Count);
					value2.Item2.Add((item11, array2, num2));
				}
			}
			foreach (byte item12 in array2.Distinct())
			{
				string text5 = (edited.TryGetValue(item12, out string value3) ? value3 : null);
				Dictionary<string, string> dictionary3 = dictionary2;
				string key = text4;
				string value5;
				if (dictionary2.TryGetValue(text4, out var value4))
				{
					value5 = ((value4 != null && Is(value4, text5 ?? "")) ? value4 : null);
				}
				else
				{
					value5 = text5;
				}
				dictionary3[key] = value5;
			}
		}
		Dictionary<(string, int), Dictionary<string, int>> dictionary4 = new Dictionary<(string, int), Dictionary<string, int>>();
		Dictionary<(string pal, int col), int> keep = new Dictionary<(string, int), int>();
		for (int num3 = 0; num3 < LevelTags.Length; num3++)
		{
			foreach (LevelMesh item13 in LevelMeshes(d, num3))
			{
				var (text6, text7) = Tex(item13);
				if (text7 == null)
				{
					continue;
				}
				byte[] array3 = VertexBlue(item13.Geom);
				if (array3 == null)
				{
					continue;
				}
				string item3 = text7.ToLowerInvariant();
				bool flag = text6 != null && hashSet.Contains(text6);
				if (num3 == num || !flag)
				{
					if (!((num3 == num) & flag) || !Is(text7, palName))
					{
						byte[] array4 = array3;
						foreach (byte item4 in array4)
						{
							Keep((item3, item4));
						}
					}
				}
				else
				{
					if (!dictionary.TryGetValue(text6, out var value6))
					{
						continue;
					}
					bool[] array5 = new bool[item13.Pos.Length];
					for (int num5 = 0; num5 + 2 < item13.Idx.Length; num5 += 3)
					{
						if (item13.Live(num5))
						{
							array5[item13.Idx[num5]] = true;
							array5[item13.Idx[num5 + 1]] = true;
							array5[item13.Idx[num5 + 2]] = true;
						}
					}
					for (int num6 = 0; num6 < item13.Pos.Length && num6 < array3.Length; num6++)
					{
						if (!array5[num6])
						{
							continue;
						}
						(string, int) tuple6 = (item3, array3[num6]);
						int num7 = value6.Item1.Nearest(item13.Pos[num6], maxDist, out var bary, out var _);
						string text8;
						if (num7 >= 0)
						{
							(LevelMesh, byte[], int) tuple7 = value6.Item2[value6.Item1.Tag(num7)];
							LevelMesh item5 = tuple7.Item1;
							byte[] item6 = tuple7.Item2;
							int item7 = tuple7.Item3;
							int num8;
							if (bary.X >= bary.Y && bary.X >= bary.Z)
							{
								num8 = item5.Idx[item7];
							}
							else
							{
								num8 = ((bary.Y >= bary.Z) ? item5.Idx[item7 + 1] : item5.Idx[item7 + 2]);
							}
							text8 = ((num8 < item6.Length && edited.TryGetValue(item6[num8], out string value7)) ? value7 : null);
						}
						else
						{
							text8 = (dictionary2.TryGetValue(text6, out var value8) ? value8 : null);
						}
						if (text8 == null)
						{
							Keep(tuple6);
							continue;
						}
						if (!dictionary4.TryGetValue(tuple6, out var value9))
						{
							value9 = (dictionary4[tuple6] = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase));
						}
						value9[text8] = ((!value9.TryGetValue(text8, out var value10)) ? 1 : (value10 + 1));
					}
				}
			}
		}
		foreach (var (tuple9, dictionary7) in dictionary4.OrderBy((KeyValuePair<(string pal, int col), Dictionary<string, int>> kv) => kv.Key.pal, StringComparer.Ordinal).ThenBy((KeyValuePair<(string pal, int col), Dictionary<string, int>> kv) => kv.Key.col))
		{
			string item8 = tuple9.Item1;
			int item9 = tuple9.Item2;
			Dictionary<string, int> dictionary8 = dictionary7;
			if (dictionary8.Values.Sum() > (keep.TryGetValue((item8, item9), out var value11) ? value11 : 0) && (!Is(item8, palName) || !edited.ContainsKey(item9)))
			{
				list.Add((item8, item9, dictionary8.OrderByDescending((KeyValuePair<string, int> kv) => kv.Value).ThenBy((KeyValuePair<string, int> kv) => kv.Key, StringComparer.Ordinal).First()
					.Key));
			}
		}
		return list;
		static bool Is(string? a, string b)
		{
			return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
		}
		void Keep((string, int) k)
		{
			keep[k] = ((!keep.TryGetValue(k, out var value12)) ? 1 : (value12 + 1));
		}
		(string? dif, string? pal) Tex(LevelMesh m)
		{
			ArenaSceneExporter.Params obj = ArenaSceneExporter.ShaderParams((m.Geom.ShaderID < shaders.Length) ? shaders[m.Geom.ShaderID] : null);
			return (dif: obj.Tex("DiffuseSampler"), pal: obj.Tex("TintPaletteSampler"));
		}
	}

	internal static byte[] KeepHighOnly(byte[] src, bool yft)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_hionly_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			if (yft)
			{
				YftFile yftFile = new YftFile();
				yftFile.Load(src);
				xmlDocument.LoadXml(YftXml.GetXml(yftFile, text));
			}
			else
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(src);
				xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			}
			XmlElement xmlElement = xmlDocument.DocumentElement ?? throw new InvalidDataException("пустая модель");
			XmlElement dr = (yft ? ((xmlElement.SelectSingleNode("Drawable") as XmlElement) ?? throw new InvalidDataException("у фрагмента нет модели")) : xmlElement);
			XmlElement top = LevelTags.Select((string l) => dr.SelectSingleNode(l) as XmlElement).FirstOrDefault((XmlElement n) => n?.SelectSingleNode("Item") != null);
			if (top == null)
			{
				return src;
			}
			float num = 0f;
			string[] array = new string[4] { "LodDistHigh", "LodDistMed", "LodDistLow", "LodDistVlow" };
			foreach (string xpath in array)
			{
				if (dr.SelectSingleNode(xpath) is XmlElement xmlElement2 && float.TryParse(xmlElement2.GetAttribute("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
				{
					num = Math.Max(num, result);
				}
			}
			foreach (string item in LevelTags.Where((string l) => l != top.Name))
			{
				XmlNode xmlNode = dr.SelectSingleNode(item);
				if (xmlNode != null)
				{
					dr.RemoveChild(xmlNode);
				}
			}
			if (top.Name != LevelTags[0])
			{
				XmlElement xmlElement3 = xmlDocument.CreateElement(LevelTags[0]);
				foreach (XmlNode item2 in top.ChildNodes.Cast<XmlNode>().ToList())
				{
					xmlElement3.AppendChild(item2);
				}
				dr.ReplaceChild(xmlElement3, top);
			}
			if (dr.SelectSingleNode("LodDistHigh") is XmlElement xmlElement4 && num > 0f)
			{
				xmlElement4.SetAttribute("value", num.ToString("0.###", CultureInfo.InvariantCulture));
			}
			SyncBucketFlags(dr);
			byte[] data = XmlMeta.GetData(xmlDocument, yft ? MetaFormat.Yft : MetaFormat.Ydr, text);
			if (data == null || data.Length <= 0)
			{
				throw new InvalidOperationException("модель не собралась");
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

	internal static List<DrawableBase> FragmentDrawables(FragType? f)
	{
		List<DrawableBase> list = new List<DrawableBase>();
		if (f == null)
		{
			return list;
		}
		Add(f.Drawable);
		Add(f.DrawableCloth);
		FragDrawable[] array = f.DrawableArray?.data_items ?? Array.Empty<FragDrawable>();
		for (int i = 0; i < array.Length; i++)
		{
			Add(array[i]);
		}
		FragPhysicsLOD[] array2 = new FragPhysicsLOD[3]
		{
			f.PhysicsLODGroup?.PhysicsLOD1,
			f.PhysicsLODGroup?.PhysicsLOD2,
			f.PhysicsLODGroup?.PhysicsLOD3
		};
		for (int i = 0; i < array2.Length; i++)
		{
			FragPhysTypeChild[] array3 = array2[i]?.Children?.data_items ?? Array.Empty<FragPhysTypeChild>();
			foreach (FragPhysTypeChild obj in array3)
			{
				Add(obj?.Drawable1);
				Add(obj?.Drawable2);
			}
		}
		return list;
		void Add(DrawableBase? d)
		{
			if (d != null && !list.Contains(d))
			{
				list.Add(d);
			}
		}
	}

	internal static byte[] HiddenYft(byte[] src)
	{
		YftFile yftFile = new YftFile();
		yftFile.Load(src);
		FragType fragType = yftFile.Fragment ?? throw new InvalidDataException("пустой фрагмент");
		foreach (DrawableBase d in FragmentDrawables(fragType))
		{
			foreach (DrawableModel item in Enumerable.Range(0, LevelTags.Length).SelectMany((int l) => LevelModels(d, l) ?? Array.Empty<DrawableModel>()))
			{
				DrawableGeometry[] array = item?.Geometries ?? Array.Empty<DrawableGeometry>();
				for (int num = 0; num < array.Length; num++)
				{
					ushort[] array2 = array[num]?.IndexBuffer?.Indices;
					if (array2 != null)
					{
						for (int num2 = 0; num2 + 2 < array2.Length; num2 += 3)
						{
							Collapse(array2, num2);
						}
					}
				}
			}
		}
		LightAttributes[] array3 = fragType.LightAttributes?.data_items;
		if (array3 != null && array3.Length > 0)
		{
			fragType.LightAttributes.data_items = Array.Empty<LightAttributes>();
		}
		return yftFile.Save();
	}

	internal static int SyncLowerLooks(ArenaBase b, ISet<string> hidden, string outDir, Report rep, IReadOnlyDictionary<string, string>? txdSwap = null)
	{
		LookSource looks = new LookSource(b, outDir, txdSwap);
		List<(string file, byte[] before)> todo = new List<(string, byte[])>();
		foreach (string item4 in (from f in b.Files.Keys
			where f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".yft", StringComparison.OrdinalIgnoreCase)
			where !hidden.Contains(Path.GetFileNameWithoutExtension(f))
			select f).OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase).ToList())
		{
			if (!looks.MayChange(item4))
			{
				continue;
			}
			try
			{
				byte[] array = b.Read(item4);
				if (array != null)
				{
					todo.Add((item4, array));
				}
			}
			catch (Exception ex)
			{
				rep.Warnings.Add(item4 + ": младшие уровни - " + ex.Message);
			}
		}
		(bool written, Report rep)[] results = new (bool, Report)[todo.Count];
		Parallel.For(0, todo.Count, new ParallelOptions
		{
			MaxDegreeOfParallelism = Workers
		}, (int i) =>
		{
			(string file, byte[] before) tuple2 = todo[i];
			string item = tuple2.file;
			byte[] item2 = tuple2.before;
			Report report2 = new Report();
			bool item3 = false;
			try
			{
				string path = Path.Combine(outDir, item);
				byte[] afterBytes = (File.Exists(path) ? File.ReadAllBytes(path) : item2);
				byte[] array2 = SyncModelLooks(item, item2, afterBytes, looks, report2);
				if (array2 != null)
				{
					File.WriteAllBytes(path, array2);
					item3 = true;
				}
			}
			catch (Exception ex2)
			{
				report2.Warnings.Add(item + ": младшие уровни - " + ex2.Message);
			}
			results[i] = (written: item3, rep: report2);
		});
		int num = 0;
		for (int num2 = 0; num2 < todo.Count; num2++)
		{
			var (flag, report) = results[num2];
			if (report != null)
			{
				rep.Warnings.AddRange(report.Warnings);
			}
			if (flag)
			{
				if (!rep.Files.Contains(todo[num2].file, StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(todo[num2].file);
				}
				num++;
			}
		}
		return num;
	}

	internal static byte[]? SyncModelLooks(string file, byte[] beforeBytes, byte[] afterBytes, LookSource looks, Report rep)
	{
		ModelFile modelFile = ModelFile.Load(file, beforeBytes);
		DrawableBase drawable = modelFile.Drawable;
		if (drawable == null || !OwnLowerLooks(drawable))
		{
			return null;
		}
		ModelFile modelFile2 = ModelFile.Load(file, afterBytes);
		DrawableBase bd = modelFile.Drawable;
		DrawableBase ad;
		string model;
		List<HighLook> high;
		float radius;
		TriGrid grid;
		List<(int mesh, int tri)> owner;
		List<global::System.Numerics.Vector3> facing;
		if (bd != null)
		{
			ad = modelFile2.Drawable;
			if (ad != null)
			{
				int num = SceneLevel(ad);
				if (num < 0 || SceneLevel(bd) != num)
				{
					return null;
				}
				List<LevelMesh> list = LowerMeshes(ad);
				if (list.Count == 0)
				{
					return null;
				}
				List<LevelMesh> list2 = LevelMeshes(ad, num);
				List<LevelMesh> list3 = LevelMeshes(bd, num);
				if (list2.Count != list3.Count)
				{
					return null;
				}
				model = Path.GetFileNameWithoutExtension(file);
				List<(DrawableBase, DrawableBase, List<LevelMesh>, List<LevelMesh>)> list4 = new List<(DrawableBase, DrawableBase, List<LevelMesh>, List<LevelMesh>)> { (ad, bd, list2, list3) };
				DrawableBase cloth = modelFile2.Cloth;
				if (cloth != null)
				{
					DrawableBase cloth2 = modelFile.Cloth;
					if (cloth2 != null)
					{
						int num2 = SceneLevel(cloth);
						if (num2 >= 0 && SceneLevel(cloth2) == num2)
						{
							List<LevelMesh> list5 = LevelMeshes(cloth, num2);
							List<LevelMesh> list6 = LevelMeshes(cloth2, num2);
							if (list5.Count == list6.Count)
							{
								list4.Add((cloth, cloth2, list5, list6));
							}
						}
					}
				}
				high = new List<HighLook>();
				bool flag = false;
				foreach (var item15 in list4)
				{
					DrawableBase pa0 = item15.Item1;
					DrawableBase pb0 = item15.Item2;
					List<LevelMesh> item = item15.Item3;
					List<LevelMesh> item2 = item15.Item4;
					for (int i = 0; i < item.Count; i++)
					{
						ShaderFX sh = ShaderIn(pa0, item[i]);
						if (Skip(sh))
						{
							continue;
						}
						ArenaSceneExporter.Params obj = ArenaSceneExporter.ShaderParams(sh);
						(Texture? b, Texture? a) tuple = PairIn(obj.Tex("DiffuseSampler"));
						Texture item3 = tuple.b;
						Texture item4 = tuple.a;
						(Texture? b, Texture? a) tuple2 = PairIn(obj.Tex("TintPaletteSampler"));
						Texture item5 = tuple2.b;
						Texture item6 = tuple2.a;
						TexSampler texSampler = looks.Sampler(item3);
						if (texSampler != null)
						{
							TexSampler texSampler2 = looks.Sampler(item4);
							if (texSampler2 != null)
							{
								flag |= !SameTexture(item3, item4) || !SameTexture(item5, item6);
								high.Add(new HighLook
								{
									MeshA = item[i],
									MeshB = item2[i],
									DifB = texSampler,
									DifA = texSampler2,
									PalB = ((item5 != null) ? looks.Palette(item5) : null),
									PalA = ((item6 != null) ? looks.Palette(item6) : null),
									Blue = VertexBlue(item[i].Geom)
								});
							}
						}
					}
					(Texture? b, Texture? a) PairIn(string? tn)
					{
						if (tn != null)
						{
							return (b: looks.Find(pb0, model, tn, after: false, bd), a: looks.Find(pa0, model, tn, after: true, ad));
						}
						return (b: null, a: null);
					}
				}
				if (!flag)
				{
					return null;
				}
				List<(LevelMesh, string, string)> list7 = new List<(LevelMesh, string, string)>();
				foreach (LevelMesh item16 in list)
				{
					ShaderFX sh2 = Shader(item16);
					if (Skip(sh2))
					{
						continue;
					}
					ArenaSceneExporter.Params obj2 = ArenaSceneExporter.ShaderParams(sh2);
					string text = obj2.Tex("DiffuseSampler");
					string text2 = obj2.Tex("TintPaletteSampler");
					if (text != null && item16.Uv != null)
					{
						var (x, y) = Pair(text);
						var (before, after) = Pair(text2);
						if (SameTexture(x, y) && SamePaletteColumns(looks, before, after, VertexBlue(item16.Geom)))
						{
							list7.Add((item16, text, text2));
						}
					}
				}
				if (list7.Count == 0)
				{
					return null;
				}
				radius = MatchRadius(high.Select((HighLook highLook) => highLook.MeshA));
				grid = new TriGrid(CellFor(high.Select((HighLook highLook) => highLook.MeshA)));
				owner = new List<(int, int)>();
				facing = new List<global::System.Numerics.Vector3>();
				for (int num3 = 0; num3 < high.Count; num3++)
				{
					LevelMesh meshA = high[num3].MeshA;
					for (int num4 = 0; num4 + 2 < meshA.Idx.Length; num4 += 3)
					{
						if (meshA.Live(num4))
						{
							grid.Add(meshA.Pos[meshA.Idx[num4]], meshA.Pos[meshA.Idx[num4 + 1]], meshA.Pos[meshA.Idx[num4 + 2]], owner.Count);
							owner.Add((num3, num4));
							facing.Add(meshA.Facing(num4));
						}
					}
				}
				if (grid.Count == 0)
				{
					return null;
				}
				bool flag2 = false;
				bool flag3 = false;
				List<Texture> list8 = new List<Texture>();
				Dictionary<string, Texture> dictionary = (ad.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>()).Where((Texture t) => t?.Name != null).GroupBy((Texture t) => t.Name, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, Texture> g) => g.Key, (IGrouping<string, Texture> g) => g.First(), StringComparer.OrdinalIgnoreCase);
				HashSet<(string pal, int col)> highCols = new HashSet<(string, int)>();
				HashSet<DrawableGeometry> hashSet = new HashSet<DrawableGeometry>(list7.Select(((LevelMesh m, string dif, string pal) s) => s.m.Geom));
				for (int num5 = 0; num5 < LevelTags.Length; num5++)
				{
					foreach (LevelMesh item17 in LevelMeshes(ad, num5))
					{
						if (hashSet.Contains(item17.Geom))
						{
							continue;
						}
						string text3 = ArenaSceneExporter.ShaderParams(Shader(item17)).Tex("TintPaletteSampler");
						if (text3 == null)
						{
							continue;
						}
						byte[] array = VertexBlue(item17.Geom);
						if (array == null)
						{
							continue;
						}
						foreach (byte item18 in array.Distinct())
						{
							highCols.Add((text3.ToLowerInvariant(), item18));
						}
					}
				}
				Dictionary<(string, int), LookAcc> dictionary2 = new Dictionary<(string, int), LookAcc>();
				int key;
				foreach (var item19 in list7.Where(((LevelMesh m, string dif, string pal) s) => s.pal != null))
				{
					LevelMesh item7 = item19.Item1;
					string item8 = item19.Item2;
					string item9 = item19.Item3;
					TexSampler texSampler3 = looks.Sampler(looks.Find(ad, model, item8, after: true));
					Texture texture = looks.Find(ad, model, item9, after: true);
					PaletteRead paletteRead = ((texture != null) ? looks.Palette(texture) : null);
					byte[] array2 = VertexBlue(item7.Geom);
					if (texSampler3 == null || paletteRead == null || array2 == null)
					{
						flag3 |= MovedNear(item7, HighAt);
						continue;
					}
					for (int num6 = 0; num6 + 2 < item7.Idx.Length; num6 += 3)
					{
						if (!item7.Live(num6))
						{
							continue;
						}
						int num7 = item7.Idx[num6];
						int num8 = item7.Idx[num6 + 1];
						int num9 = item7.Idx[num6 + 2];
						global::System.Numerics.Vector3 vector = item7.Pos[num7];
						global::System.Numerics.Vector3 vector2 = item7.Pos[num8];
						global::System.Numerics.Vector3 vector3 = item7.Pos[num9];
						float num10 = global::System.Numerics.Vector3.Cross(vector2 - vector, vector3 - vector).Length() / 2f / (float)FaceSamples.Length;
						if (num10 <= 0f)
						{
							continue;
						}
						global::System.Numerics.Vector3 n = item7.Facing(num6);
						global::System.Numerics.Vector3[] faceSamples = FaceSamples;
						for (key = 0; key < faceSamples.Length; key++)
						{
							global::System.Numerics.Vector3 vector4 = faceSamples[key];
							int num11;
							if (vector4.X >= vector4.Y && vector4.X >= vector4.Z)
							{
								num11 = num7;
							}
							else
							{
								num11 = ((vector4.Y >= vector4.Z) ? num8 : num9);
							}
							int num12 = array2[num11];
							(string, int) key2 = (item9.ToLowerInvariant(), num12);
							if (!dictionary2.TryGetValue(key2, out var value))
							{
								value = (dictionary2[key2] = new LookAcc());
							}
							global::System.Numerics.Vector3 vector5 = texSampler3.Sample(item7.Uv[num7] * vector4.X + item7.Uv[num8] * vector4.Y + item7.Uv[num9] * vector4.Z);
							value.Add(HighAt(vector * vector4.X + vector2 * vector4.Y + vector3 * vector4.Z, n), vector5, vector5 * paletteRead.At(num12, 0), num10);
						}
					}
				}
				LookAcc value3;
				foreach (string palName in dictionary2.Keys.Select(((string pal, int col) k) => k.pal).Distinct().ToList())
				{
					List<KeyValuePair<(string, int), LookAcc>> list9 = dictionary2.Where((KeyValuePair<(string pal, int col), LookAcc> kv) => kv.Key.pal == palName && !highCols.Contains(kv.Key) && kv.Value.Moved).ToList();
					if (list9.Count == 0)
					{
						continue;
					}
					if (!dictionary.TryGetValue(palName, out var value2))
					{
						flag3 = true;
						continue;
					}
					byte[] array3 = Pixels(value2);
					int width = value2.Width;
					int height = value2.Height;
					foreach (KeyValuePair<(string, int), LookAcc> item20 in list9)
					{
						item20.Deconstruct(out var key3, out value3);
						(string, int) tuple5 = key3;
						LookAcc lookAcc2 = value3;
						if (tuple5.Item2 >= 0 && tuple5.Item2 < width)
						{
							global::System.Numerics.Vector3 vector6 = lookAcc2.Target();
							global::System.Numerics.Vector3 vector7 = lookAcc2.Dl / lookAcc2.W;
							for (int num13 = 0; num13 < height; num13++)
							{
								int num14 = (num13 * width + tuple5.Item2) * 4;
								array3[num14 + 2] = Ch(vector6.X, vector7.X, array3[num14 + 2]);
								array3[num14 + 1] = Ch(vector6.Y, vector7.Y, array3[num14 + 1]);
								array3[num14] = Ch(vector6.Z, vector7.Z, array3[num14]);
							}
						}
					}
					Encode(value2, array3, width, height);
					flag2 = true;
				}
				foreach (IGrouping<string, (LevelMesh, string, string)> item21 in list7.Where(((LevelMesh m, string dif, string pal) s) => s.pal == null).GroupBy(((LevelMesh m, string dif, string pal) s) => s.dif, StringComparer.OrdinalIgnoreCase))
				{
					Texture texture2 = looks.Find(ad, model, item21.Key, after: true);
					if (texture2 == null)
					{
						flag3 |= item21.Any(((LevelMesh m, string dif, string pal) s) => MovedNear(s.m, HighAt));
						continue;
					}
					int w = texture2.Width;
					int h = texture2.Height;
					if (w < 1 || h < 1)
					{
						continue;
					}
					HashSet<DrawableGeometry> hashSet2 = new HashSet<DrawableGeometry>(item21.Select(((LevelMesh m, string dif, string pal) s) => s.m.Geom));
					bool[] foreign = new bool[w * h];
					foreach (int item22 in Enumerable.Range(0, LevelTags.Length))
					{
						foreach (LevelMesh item23 in LevelMeshes(ad, item22))
						{
							if (hashSet2.Contains(item23.Geom) || item23.Uv == null || !string.Equals(DiffuseOf(ad, item23.Geom), item21.Key, StringComparison.OrdinalIgnoreCase))
							{
								continue;
							}
							for (int num15 = 0; num15 + 2 < item23.Idx.Length; num15 += 3)
							{
								if (item23.Live(num15))
								{
									ForTexels(item23.Uv[item23.Idx[num15]], item23.Uv[item23.Idx[num15 + 1]], item23.Uv[item23.Idx[num15 + 2]], w, h, (int ti, int _, int _, global::System.Numerics.Vector3 _) =>
									{
										foreign[ti] = true;
									});
								}
							}
						}
					}
					Dictionary<int, LookAcc> texels = new Dictionary<int, LookAcc>();
					Dictionary<long, (global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 a)?> cells = new Dictionary<long, (global::System.Numerics.Vector3, global::System.Numerics.Vector3)?>();
					foreach (var item24 in item21)
					{
						LevelMesh item10 = item24.Item1;
						for (int num16 = 0; num16 + 2 < item10.Idx.Length; num16 += 3)
						{
							if (!item10.Live(num16))
							{
								continue;
							}
							global::System.Numerics.Vector3 pa1 = item10.Pos[item10.Idx[num16]];
							global::System.Numerics.Vector3 pb1 = item10.Pos[item10.Idx[num16 + 1]];
							global::System.Numerics.Vector3 pc = item10.Pos[item10.Idx[num16 + 2]];
							global::System.Numerics.Vector2 ua = item10.Uv[item10.Idx[num16]];
							global::System.Numerics.Vector2 ub = item10.Uv[item10.Idx[num16 + 1]];
							global::System.Numerics.Vector2 uc = item10.Uv[item10.Idx[num16 + 2]];
							global::System.Numerics.Vector3 fn = item10.Facing(num16);
							int step = LookStep(ua, ub, uc, pa1, pb1, pc, w, h);
							cells.Clear();
							ForTexels(ua, ub, uc, w, h, (int ti, int a, int a2, global::System.Numerics.Vector3 bc) =>
							{
								if (!foreign[ti])
								{
									if (!texels.TryGetValue(ti, out LookAcc value7))
									{
										value7 = (texels[ti] = new LookAcc());
									}
									(global::System.Numerics.Vector3, global::System.Numerics.Vector3)? value8;
									if (step == 1)
									{
										value8 = HighAt(pa1 * bc.X + pb1 * bc.Y + pc * bc.Z, fn);
									}
									else
									{
										int num26 = FloorDiv(a, step);
										int num27 = FloorDiv(a2, step);
										long key4 = ((long)num26 << 32) ^ (uint)num27;
										if (!cells.TryGetValue(key4, out value8))
										{
											global::System.Numerics.Vector3 vector9 = TexelBary(ua, ub, uc, w, h, (float)(num26 * step) + (float)(step - 1) / 2f, (float)(num27 * step) + (float)(step - 1) / 2f) ?? bc;
											value8 = (cells[key4] = HighAt(pa1 * vector9.X + pb1 * vector9.Y + pc * vector9.Z, fn));
										}
									}
									value7.Add(value8, global::System.Numerics.Vector3.One, global::System.Numerics.Vector3.Zero, 1f);
								}
							});
						}
					}
					List<KeyValuePair<int, LookAcc>> list10 = texels.Where((KeyValuePair<int, LookAcc> kv) => kv.Value.Moved).ToList();
					if (list10.Count == 0)
					{
						continue;
					}
					byte[] array4;
					try
					{
						array4 = Pixels(texture2);
					}
					catch (Exception ex)
					{
						rep.Warnings.Add($"{file}: {item21.Key} не читается - {ex.Message}");
						flag3 = true;
						continue;
					}
					byte[] array5 = (byte[])array4.Clone();
					Dictionary<int, (byte, byte, byte)> dictionary3 = new Dictionary<int, (byte, byte, byte)>();
					foreach (KeyValuePair<int, LookAcc> item25 in list10)
					{
						item25.Deconstruct(out key, out value3);
						int num17 = key;
						LookAcc lookAcc3 = value3;
						int num18 = num17 * 4;
						global::System.Numerics.Vector3 vector8 = lookAcc3.Target(new global::System.Numerics.Vector3((int)array5[num18 + 2], (int)array5[num18 + 1], (int)array5[num18]));
						(byte, byte, byte) value4 = ((byte)Math.Clamp(MathF.Round(vector8.X), 0f, 255f), (byte)Math.Clamp(MathF.Round(vector8.Y), 0f, 255f), (byte)Math.Clamp(MathF.Round(vector8.Z), 0f, 255f));
						array4[num18 + 2] = value4.Item1;
						array4[num18 + 1] = value4.Item2;
						array4[num18] = value4.Item3;
						dictionary3[num17] = value4;
					}
					bool[] array6 = foreign;
					foreach (int key5 in texels.Keys)
					{
						array6[key5] = true;
					}
					foreach (KeyValuePair<int, (byte, byte, byte)> item26 in dictionary3)
					{
						item26.Deconstruct(out key, out var value5);
						int num19 = key;
						(byte, byte, byte) tuple6 = value5;
						int num20 = num19 % w;
						int num21 = num19 / w;
						for (int num22 = -2; num22 <= 2; num22++)
						{
							for (int num23 = -2; num23 <= 2; num23++)
							{
								int num24 = ((num20 + num23) % w + w) % w;
								int num25 = ((num21 + num22) % h + h) % h * w + num24;
								if (!array6[num25])
								{
									array6[num25] = true;
									array4[num25 * 4 + 2] = tuple6.Item1;
									array4[num25 * 4 + 1] = tuple6.Item2;
									array4[num25 * 4] = tuple6.Item3;
								}
							}
						}
					}
					if (dictionary.TryGetValue(item21.Key, out var value6) && value6 == texture2)
					{
						Encode(texture2, array4, w, h);
					}
					else
					{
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
						Encode(texture3, array4, w, h);
						list8.Add(texture3);
					}
					flag2 = true;
				}
				if (!flag2 && !flag3)
				{
					return null;
				}
				byte[] array7 = (flag2 ? modelFile2.Save() : afterBytes);
				if (list8.Count > 0)
				{
					array7 = EmbedTexturesXml(array7, modelFile2.Yft, list8);
				}
				if (flag3)
				{
					array7 = KeepHighOnly(array7, modelFile2.Yft);
					rep.Warnings.Add(file + ": младший уровень не перекрасить - рисуется старший до lodDist");
				}
				return array7;
			}
		}
		return null;
		static byte Ch(float tgt, float d, byte old)
		{
			if (!(d < 4f))
			{
				return (byte)Math.Clamp(MathF.Round(255f * tgt / d), 0f, 255f);
			}
			return old;
		}
		(global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 a)? HighAt(global::System.Numerics.Vector3 p, global::System.Numerics.Vector3 vector9)
		{
			global::System.Numerics.Vector3 bc = default;
			int num26 = ((vector9 == global::System.Numerics.Vector3.Zero) ? (-1) : grid.Nearest(p, radius, out bc, out var dist, (int i2) => global::System.Numerics.Vector3.Dot(facing[grid.Tag(i2)], vector9) > 0.3f));
			if (num26 < 0)
			{
				num26 = grid.Nearest(p, radius, out bc, out dist);
			}
			if (num26 < 0)
			{
				return null;
			}
			(int mesh, int tri) tuple7 = owner[grid.Tag(num26)];
			int item11 = tuple7.mesh;
			int item12 = tuple7.tri;
			HighLook highLook = high[item11];
			int ia = highLook.MeshA.Idx[item12];
			int ib = highLook.MeshA.Idx[item12 + 1];
			int ic = highLook.MeshA.Idx[item12 + 2];
			int num27;
			if (bc.X >= bc.Y && bc.X >= bc.Z)
			{
				num27 = ia;
			}
			else
			{
				num27 = ((bc.Y >= bc.Z) ? ib : ic);
			}
			int col = ((highLook.Blue != null && num27 < highLook.Blue.Length) ? highLook.Blue[num27] : 0);
			global::System.Numerics.Vector3 item13 = highLook.DifB.Sample(Uv(highLook.MeshB)) * (highLook.PalB?.At(col, 0) ?? global::System.Numerics.Vector3.One);
			global::System.Numerics.Vector3 item14 = highLook.DifA.Sample(Uv(highLook.MeshA)) * (highLook.PalA?.At(col, 0) ?? global::System.Numerics.Vector3.One);
			return (item13, item14);
			global::System.Numerics.Vector2 Uv(LevelMesh m)
			{
				if (m.Uv != null)
				{
					return m.Uv[ia] * bc.X + m.Uv[ib] * bc.Y + m.Uv[ic] * bc.Z;
				}
				return global::System.Numerics.Vector2.Zero;
			}
		}
		(Texture? b, Texture? a) Pair(string? tn)
		{
			if (tn != null)
			{
				return (b: looks.Find(bd, model, tn, after: false), a: looks.Find(ad, model, tn, after: true));
			}
			return (b: null, a: null);
		}
		ShaderFX? Shader(LevelMesh m)
		{
			return ShaderIn(ad, m);
		}
		static ShaderFX? ShaderIn(DrawableBase d, LevelMesh m)
		{
			ShaderFX[] array8 = d.ShaderGroup?.Shaders?.data_items;
			if (array8 == null || m.Geom.ShaderID >= array8.Length)
			{
				return null;
			}
			return array8[m.Geom.ShaderID];
		}
		static bool Skip(ShaderFX? shaderFX)
		{
			if (shaderFX != null && shaderFX.RenderBucket != 2)
			{
				return IsEmissive(shaderFX);
			}
			return true;
		}
	}

	private static bool OwnLowerLooks(DrawableBase d)
	{
		int num = SceneLevel(d);
		if (num < 0 || num + 1 >= LevelTags.Length)
		{
			return false;
		}
		ShaderFX[] shaders = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		HashSet<(string, string)> hashSet = new HashSet<(string, string)>();
		DrawableModel[] array = LevelModels(d, num) ?? Array.Empty<DrawableModel>();
		for (int i = 0; i < array.Length; i++)
		{
			DrawableGeometry[] array2 = array[i]?.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array2)
			{
				if (drawableGeometry != null)
				{
					hashSet.Add(Pair(drawableGeometry));
				}
			}
		}
		for (int k = num + 1; k < LevelTags.Length; k++)
		{
			array = LevelModels(d, k) ?? Array.Empty<DrawableModel>();
			for (int i = 0; i < array.Length; i++)
			{
				DrawableGeometry[] array2 = array[i]?.Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry drawableGeometry2 in array2)
				{
					if (drawableGeometry2 != null)
					{
						(string, string) item = Pair(drawableGeometry2);
						if (item.Item1 != null && !hashSet.Contains(item))
						{
							return true;
						}
					}
				}
			}
		}
		return false;
		(string?, string?) Pair(DrawableGeometry g)
		{
			ArenaSceneExporter.Params obj = ArenaSceneExporter.ShaderParams((g.ShaderID < shaders.Length) ? shaders[g.ShaderID] : null);
			return (obj.Tex("DiffuseSampler")?.ToLowerInvariant(), obj.Tex("TintPaletteSampler")?.ToLowerInvariant());
		}
	}

	private static bool MovedNear(LevelMesh m, Func<global::System.Numerics.Vector3, global::System.Numerics.Vector3, (global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 a)?> highAt)
	{
		LookAcc lookAcc = new LookAcc();
		for (int i = 0; i + 2 < m.Idx.Length; i += 3)
		{
			if (m.Live(i))
			{
				global::System.Numerics.Vector3 vector = m.Pos[m.Idx[i]];
				global::System.Numerics.Vector3 vector2 = m.Pos[m.Idx[i + 1]];
				global::System.Numerics.Vector3 vector3 = m.Pos[m.Idx[i + 2]];
				lookAcc.Add(highAt((vector + vector2 + vector3) / 3f, m.Facing(i)), global::System.Numerics.Vector3.One, global::System.Numerics.Vector3.Zero, global::System.Numerics.Vector3.Cross(vector2 - vector, vector3 - vector).Length());
			}
		}
		return lookAcc.Moved;
	}

	internal static global::System.Numerics.Vector3 LookTarget(global::System.Numerics.Vector3 orig, global::System.Numerics.Vector3 after, global::System.Numerics.Vector3 before, float changed)
	{
		float num = LumaOf(orig);
		float num2 = LumaOf(before);
		float num3 = ((num2 < 4f) ? 1f : Math.Clamp(num / num2, 0.6f, 1.8f));
		global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Clamp(after * num3, global::System.Numerics.Vector3.Zero, new global::System.Numerics.Vector3(255f));
		return global::System.Numerics.Vector3.Lerp(orig, value, Math.Clamp(changed * 2f, 0f, 1f));
	}

	private static float LumaOf(global::System.Numerics.Vector3 c)
	{
		return 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
	}

	private static float Changedness(global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 a)
	{
		global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Abs(a - b);
		return Math.Clamp((Math.Max(vector.X, Math.Max(vector.Y, vector.Z)) - 6f) / 10f, 0f, 1f);
	}

	internal static int LookStep(global::System.Numerics.Vector2 ua, global::System.Numerics.Vector2 ub, global::System.Numerics.Vector2 uc, global::System.Numerics.Vector3 pa, global::System.Numerics.Vector3 pb, global::System.Numerics.Vector3 pc, int w, int h)
	{
		float num = (ub.X - ua.X) * (float)w;
		float num2 = (ub.Y - ua.Y) * (float)h;
		float num3 = (uc.X - ua.X) * (float)w;
		float num4 = (uc.Y - ua.Y) * (float)h;
		float num5 = MathF.Abs(num * num4 - num3 * num2) / 2f;
		float num6 = global::System.Numerics.Vector3.Cross(pb - pa, pc - pa).Length() / 2f;
		if (!float.IsFinite(num5) || !float.IsFinite(num6) || num5 <= 1f)
		{
			return 1;
		}
		float num7 = MathF.Sqrt(num6 / num5);
		int num8 = 1;
		while (num8 < 4096 && ((float)num8 * num7 < 0.005f || num5 / ((float)num8 * (float)num8) > 16384f))
		{
			num8 *= 2;
		}
		return num8;
	}

	private static int FloorDiv(int a, int b)
	{
		if (a < 0)
		{
			return -((-a + b - 1) / b);
		}
		return a / b;
	}

	private static global::System.Numerics.Vector3? TexelBary(global::System.Numerics.Vector2 ua, global::System.Numerics.Vector2 ub, global::System.Numerics.Vector2 uc, int w, int h, float x, float y)
	{
		global::System.Numerics.Vector2 vector = new global::System.Numerics.Vector2(ua.X * (float)w - 0.5f, ua.Y * (float)h - 0.5f);
		global::System.Numerics.Vector2 vector2 = new global::System.Numerics.Vector2(ub.X * (float)w - 0.5f, ub.Y * (float)h - 0.5f);
		global::System.Numerics.Vector2 vector3 = new global::System.Numerics.Vector2(uc.X * (float)w - 0.5f, uc.Y * (float)h - 0.5f);
		float num = (vector2.X - vector.X) * (vector3.Y - vector.Y) - (vector3.X - vector.X) * (vector2.Y - vector.Y);
		if (!(MathF.Abs(num) > 1E-09f))
		{
			return null;
		}
		float num2 = ((vector2.X - x) * (vector3.Y - y) - (vector3.X - x) * (vector2.Y - y)) / num;
		float num3 = ((vector3.X - x) * (vector.Y - y) - (vector.X - x) * (vector3.Y - y)) / num;
		float val = 1f - num2 - num3;
		num2 = Math.Max(0f, num2);
		num3 = Math.Max(0f, num3);
		val = Math.Max(0f, val);
		float num4 = num2 + num3 + val;
		if (!(num4 > 0f) || !float.IsFinite(num4))
		{
			return null;
		}
		return new global::System.Numerics.Vector3(num2, num3, val) / num4;
	}

	private static void ForTexels(global::System.Numerics.Vector2 ua, global::System.Numerics.Vector2 ub, global::System.Numerics.Vector2 uc, int w, int h, Action<int, int, int, global::System.Numerics.Vector3> visit)
	{
		global::System.Numerics.Vector2 vector = new global::System.Numerics.Vector2(ua.X * (float)w - 0.5f, ua.Y * (float)h - 0.5f);
		global::System.Numerics.Vector2 vector2 = new global::System.Numerics.Vector2(ub.X * (float)w - 0.5f, ub.Y * (float)h - 0.5f);
		global::System.Numerics.Vector2 vector3 = new global::System.Numerics.Vector2(uc.X * (float)w - 0.5f, uc.Y * (float)h - 0.5f);
		if (!float.IsFinite(vector.X + vector.Y + vector2.X + vector2.Y + vector3.X + vector3.Y))
		{
			return;
		}
		float num = (vector2.X - vector.X) * (vector3.Y - vector.Y) - (vector3.X - vector.X) * (vector2.Y - vector.Y);
		int num2 = (int)MathF.Floor(Math.Min(vector.X, Math.Min(vector2.X, vector3.X)));
		int num3 = (int)MathF.Ceiling(Math.Max(vector.X, Math.Max(vector2.X, vector3.X)));
		int num4 = (int)MathF.Floor(Math.Min(vector.Y, Math.Min(vector2.Y, vector3.Y)));
		int num5 = (int)MathF.Ceiling(Math.Max(vector.Y, Math.Max(vector2.Y, vector3.Y)));
		bool flag = false;
		if (MathF.Abs(num) > 1E-09f && (long)(num3 - num2 + 1) * (long)(num5 - num4 + 1) <= 1048576)
		{
			for (int i = num4; i <= num5; i++)
			{
				for (int j = num2; j <= num3; j++)
				{
					float num6 = ((vector2.X - (float)j) * (vector3.Y - (float)i) - (vector3.X - (float)j) * (vector2.Y - (float)i)) / num;
					float num7 = ((vector3.X - (float)j) * (vector.Y - (float)i) - (vector.X - (float)j) * (vector3.Y - (float)i)) / num;
					float num8 = 1f - num6 - num7;
					if (!(num6 < -0.0001f) && !(num7 < -0.0001f) && !(num8 < -0.0001f))
					{
						visit(Wrap(i, h) * w + Wrap(j, w), j, i, new global::System.Numerics.Vector3(num6, num7, num8));
						flag = true;
					}
				}
			}
		}
		if (!flag)
		{
			global::System.Numerics.Vector2 vector4 = (vector + vector2 + vector3) / 3f;
			int num9 = (int)MathF.Round(vector4.X);
			int num10 = (int)MathF.Round(vector4.Y);
			visit(Wrap(num10, h) * w + Wrap(num9, w), num9, num10, new global::System.Numerics.Vector3(1f / 3f));
		}
		static int Wrap(int v, int n)
		{
			return (v % n + n) % n;
		}
	}

	internal static byte[]? VertexBlue(DrawableGeometry g)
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

	private static bool SamePaletteColumns(LookSource looks, Texture? before, Texture? after, byte[]? cols)
	{
		if (SameTexture(before, after))
		{
			return true;
		}
		if (before == null || after == null || cols == null)
		{
			return false;
		}
		PaletteRead paletteRead = looks.Palette(before);
		PaletteRead paletteRead2 = looks.Palette(after);
		if (paletteRead == null || paletteRead2 == null)
		{
			return false;
		}
		foreach (byte item in cols.Distinct())
		{
			for (int i = 0; i < Math.Min(paletteRead.Rows, paletteRead2.Rows); i++)
			{
				if (global::System.Numerics.Vector3.DistanceSquared(paletteRead.At(item, i), paletteRead2.At(item, i)) > 1E-06f)
				{
					return false;
				}
			}
		}
		return true;
	}

	private static bool SameTexture(Texture? x, Texture? y)
	{
		if (x == y)
		{
			return true;
		}
		if (x == null || y == null)
		{
			return false;
		}
		if (x.Width != y.Width || x.Height != y.Height || x.Format != y.Format)
		{
			return false;
		}
		byte[] array = x.Data?.FullData;
		byte[] array2 = y.Data?.FullData;
		if (array != null && array2 != null)
		{
			return array.AsSpan().SequenceEqual(array2);
		}
		return false;
	}

	internal static byte[] EmbedTexturesXml(byte[] src, bool yft, IEnumerable<Texture> textures)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_lodtex_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			if (yft)
			{
				YftFile yftFile = new YftFile();
				yftFile.Load(src);
				xmlDocument.LoadXml(YftXml.GetXml(yftFile, text));
			}
			else
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(src);
				xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			}
			XmlElement xmlElement = xmlDocument.DocumentElement ?? throw new InvalidDataException("пустая модель");
			XmlElement xmlElement2 = ((yft ? ((xmlElement.SelectSingleNode("Drawable") as XmlElement) ?? throw new InvalidDataException("у фрагмента нет модели")) : xmlElement).SelectSingleNode("ShaderGroup") as XmlElement) ?? throw new InvalidDataException("нет ShaderGroup");
			XmlElement xmlElement3 = xmlElement2.SelectSingleNode("TextureDictionary") as XmlElement;
			if (xmlElement3 == null)
			{
				xmlElement3 = xmlDocument.CreateElement("TextureDictionary");
				xmlElement2.PrependChild(xmlElement3);
			}
			foreach (Texture tex in textures)
			{
				foreach (XmlElement item in (from XmlElement it in xmlElement3.SelectNodes("Item")
					where string.Equals(it.SelectSingleNode("Name")?.InnerText, tex.Name, StringComparison.OrdinalIgnoreCase)
					select it).ToList())
				{
					xmlElement3.RemoveChild(item);
				}
				StringBuilder stringBuilder = new StringBuilder();
				tex.WriteXml(stringBuilder, 0, text);
				XmlElement xmlElement4 = xmlDocument.CreateElement("Item");
				xmlElement4.InnerXml = stringBuilder.ToString();
				xmlElement3.AppendChild(xmlElement4);
			}
			byte[] data = XmlMeta.GetData(xmlDocument, yft ? MetaFormat.Yft : MetaFormat.Ydr, text);
			if (data == null || data.Length <= 0)
			{
				throw new InvalidOperationException("модель не собралась");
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

	public static string? DlcPatchName(ArenaBase b)
	{
		return DlcPatchName(ReadXml(b, "setup2.xml"));
	}

	public static List<string> MapOverlayRpfs(ArenaBase b)
	{
		return MapOverlayRpfs(ReadXml(b, "content.xml"));
	}

	public static (string? dlc, List<string> rpfs) MapOverlayTargets(string dlcRpfPath)
	{
		Dictionary<string, byte[]> dictionary = PatchCustomizationSupport.ExtractManyFromArchive(dlcRpfPath, new string[2] { "setup2.xml", "content.xml" });
		List<string> list = MapOverlayRpfs(dictionary.TryGetValue("content.xml", out var value) ? ParseXml(value) : null);
		Dictionary<string, string> dictionary2;
		try
		{
			dictionary2 = ManifestBoundYmaps(dlcRpfPath);
		}
		catch
		{
			dictionary2 = new Dictionary<string, string>();
		}
		foreach (string value3 in dictionary2.Values)
		{
			if (!list.Contains(value3, StringComparer.OrdinalIgnoreCase))
			{
				list.Add(value3);
			}
		}
		try
		{
			RpfFile rpfFile = new RpfFile(dlcRpfPath, Path.GetFileName(dlcRpfPath));
			rpfFile.ScanStructure((string _) =>
			{
			}, (string _) =>
			{
			});
			foreach (RpfFile item in rpfFile.Children ?? new List<RpfFile>())
			{
				string text = string.Join("/", item.Path.Replace('\\', '/').Split('/').Skip(1));
				if (!list.Contains(text, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(text);
				}
			}
		}
		catch
		{
		}
		byte[] value2;
		return (dlc: DlcPatchName(dictionary.TryGetValue("setup2.xml", out value2) ? ParseXml(value2) : null), rpfs: list);
	}

	internal static string? DirectArchiveOf(ArenaBase b, string name)
	{
		if (!b.Files.TryGetValue(name, out string value) || b.IsOutsideSource(name))
		{
			return null;
		}
		int num = value.LastIndexOf('/');
		if (num < 0)
		{
			return null;
		}
		string text = value.Substring(0, num);
		if (!text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || text.IndexOf(".rpf/", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return null;
		}
		return text;
	}

	public static Dictionary<string, string> ManifestBoundYmaps(string dlcRpfPath)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (!dlcRpfPath.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !File.Exists(dlcRpfPath))
		{
			return dictionary;
		}
		RpfFile rpfFile = new RpfFile(dlcRpfPath, Path.GetFileName(dlcRpfPath));
		rpfFile.ScanStructure((string _) =>
		{
		}, (string _) =>
		{
		});
		Dictionary<uint, (string, string)> dictionary2 = new Dictionary<uint, (string, string)>();
		Dictionary<uint, HashSet<uint>> deps = new Dictionary<uint, HashSet<uint>>();
		XDocument content = null;
		foreach (RpfFile f in AllRpfs(rpfFile))
		{
			foreach (RpfFileEntry item in from x in (f.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
				where x.File == f
				select x)
			{
				if (f == rpfFile && item.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase))
				{
					byte[] array = f.ExtractFile(item);
					content = ((array != null) ? ParseXml(array) : null);
				}
				else if (f.Parent == rpfFile && item.Name.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase))
				{
					dictionary2[Hash(item.Name)] = (item.Name, Rel(f));
				}
				else
				{
					if (!item.Name.Equals("_manifest.ymf", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					try
					{
						YmfFile ymfFile = new YmfFile();
						ymfFile.Load(f.ExtractFile(item), item);
						YmfImapDependency2[] array2 = ymfFile.imapDependencies2 ?? Array.Empty<YmfImapDependency2>();
						foreach (YmfImapDependency2 ymfImapDependency in array2)
						{
							MetaHash[] array3 = ymfImapDependency.itypDepArray ?? Array.Empty<MetaHash>();
							foreach (MetaHash metaHash in array3)
							{
								Dep(ymfImapDependency.Dep.imapName.Hash, metaHash.Hash);
							}
						}
						CImapDependency[] array4 = ymfFile.imapDependencies ?? Array.Empty<CImapDependency>();
						for (int num = 0; num < array4.Length; num++)
						{
							CImapDependency cImapDependency = array4[num];
							Dep(cImapDependency.imapName.Hash, cImapDependency.itypName.Hash);
						}
					}
					catch
					{
					}
				}
			}
		}
		HashSet<uint> requested = DlcItypRequests(content).Select(Hash).ToHashSet();
		foreach (var (key, source) in deps)
		{
			if (source.Any((uint t) => !requested.Contains(t)) && dictionary2.TryGetValue(key, out var value))
			{
				dictionary[value.Item1] = value.Item2;
			}
		}
		return dictionary;
		void Dep(uint imap, uint ityp)
		{
			if (!deps.TryGetValue(imap, out HashSet<uint> value2))
			{
				value2 = (deps[imap] = new HashSet<uint>());
			}
			value2.Add(ityp);
		}
		static uint Hash(string file)
		{
			return JenkHash.GenHash(Path.GetFileNameWithoutExtension(file).ToLowerInvariant());
		}
		static string Rel(RpfFile rpfFile2)
		{
			return string.Join("/", rpfFile2.Path.Replace('\\', '/').Split('/').Skip(1));
		}
	}

	internal static List<string> DlcItypRequests(XDocument? content)
	{
		List<string> list = new List<string>();
		if (content == null)
		{
			return list;
		}
		foreach (XElement item in (from e in content.Descendants()
			where Is(e, "dataFiles")
			select e).SelectMany((XElement e) => e.Elements()))
		{
			if (item.Elements().FirstOrDefault((XElement x) => Is(x, "fileType"))?.Value.Trim() == "DLC_ITYP_REQUEST")
			{
				string text = item.Elements().FirstOrDefault((XElement x) => Is(x, "filename"))?.Value.Trim();
				if (text != null && text.Length > 0)
				{
					list.Add(text.Replace('\\', '/').Split('/').Last());
				}
			}
		}
		return list;
		static bool Is(XElement e, string n)
		{
			return e.Name.LocalName.Equals(n, StringComparison.OrdinalIgnoreCase);
		}
	}

	private static IEnumerable<RpfFile> AllRpfs(RpfFile f)
	{
		return new RpfFile[1] { f }.Concat((f.Children ?? new List<RpfFile>()).SelectMany(AllRpfs));
	}

	private static string? DlcPatchName(XDocument? setup2)
	{
		string text = setup2?.Descendants().FirstOrDefault((XElement e) => e.Name.LocalName.Equals("deviceName", StringComparison.OrdinalIgnoreCase))?.Value.Trim();
		if (string.IsNullOrEmpty(text))
		{
			return null;
		}
		if (!text.StartsWith("dlc_", StringComparison.OrdinalIgnoreCase))
		{
			return text;
		}
		string text2 = text;
		return text2.Substring(4, text2.Length - 4);
	}

	private static List<string> MapOverlayRpfs(XDocument? xml)
	{
		List<string> list = new List<string>();
		if (xml == null)
		{
			return list;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (XElement item in (from e in xml.Descendants()
			where Is(e, "dataFiles")
			select e).SelectMany((XElement e) => e.Elements()))
		{
			if (!(Kid(item, "fileType") == "RPF_FILE"))
			{
				continue;
			}
			string? text = Kid(item, "overlay");
			if (text != null && text.Equals("true", StringComparison.OrdinalIgnoreCase))
			{
				string text2 = Kid(item, "filename");
				if (text2 != null && text2.Length > 0)
				{
					hashSet.Add(RelOf(text2));
				}
			}
		}
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (XElement item2 in from e in xml.Descendants()
			where Is(e, "mapChangeSetData") || Is(e, "contentChangeSets")
			select e)
		{
			foreach (XElement item3 in from e in item2.Descendants()
				where Is(e, "filesToEnable")
				select e)
			{
				foreach (XElement item4 in item3.Elements())
				{
					string text3 = item4.Value.Trim();
					if (text3 != null && text3.Length > 0)
					{
						hashSet2.Add(RelOf(text3));
					}
				}
			}
		}
		foreach (string item5 in hashSet)
		{
			if (hashSet2.Contains(item5))
			{
				list.Add(item5);
			}
		}
		return list;
		static bool Is(XElement e, string n)
		{
			return e.Name.LocalName.Equals(n, StringComparison.OrdinalIgnoreCase);
		}
		static string? Kid(XElement e, string n)
		{
			XElement xElement = e.Elements().FirstOrDefault((XElement x) => Is(x, n));
			if (xElement == null)
			{
				return null;
			}
			return (xElement.Attribute("value")?.Value ?? xElement.Value).Trim();
		}
	}

	public static List<(string rel, byte[] bytes)> MapOverlayPatches(ArenaBase b, string outDir)
	{
		List<(string, byte[])> list = new List<(string, byte[])>();
		if (!Directory.Exists(outDir))
		{
			return list;
		}
		List<string> list2 = (b.IsArena ? new List<string>() : MapOverlayRpfs(b));
		Dictionary<string, string> dictionary = ManifestBoundYmaps(b.RpfPath);
		string[] files = Directory.GetFiles(outDir, "*.ymap");
		foreach (string path in files)
		{
			if (dictionary.TryGetValue(Path.GetFileName(path), out var value) && !b.IsOutsideSource(Path.GetFileName(path)) && !list2.Contains(value, StringComparer.OrdinalIgnoreCase))
			{
				list2.Add(value);
			}
		}
		if (!b.IsArena)
		{
			files = Directory.GetFiles(outDir);
			foreach (string path2 in files)
			{
				string text = DirectArchiveOf(b, Path.GetFileName(path2)) ?? b.GameOwnArchive(Path.GetFileName(path2));
				if (text != null && !list2.Contains(text, StringComparer.OrdinalIgnoreCase))
				{
					list2.Add(text);
				}
			}
		}
		foreach (string rpf in list2)
		{
			List<string> list3 = Directory.GetFiles(outDir).Where((string f) =>
			{
				string fileName = Path.GetFileName(f);
				if (!b.Files.ContainsKey(fileName))
				{
					string text2 = b.GameOwnArchive(fileName);
					if (text2 != null)
					{
						return text2.Equals(rpf, StringComparison.OrdinalIgnoreCase);
					}
				}
				string value2;
				return b.Files.TryGetValue(fileName, out value2) && !b.IsOutsideSource(fileName) && value2.StartsWith(rpf + "/", StringComparison.OrdinalIgnoreCase) && value2.IndexOf('/', rpf.Length + 1) < 0;
			}).ToList();
			if (list3.Count != 0)
			{
				byte[] src = b.Read(Path.GetFileName(rpf)) ?? throw new InvalidOperationException("нет " + rpf + " в основе");
				list.Add((rpf, CopyRpfWith(src, list3)));
			}
		}
		return list;
	}

	private static string RelOf(string devicePath)
	{
		string text = devicePath.Replace('\\', '/').Trim();
		int num = text.IndexOf(":/", StringComparison.Ordinal);
		if (num >= 0)
		{
			string text2 = text;
			int num2 = num + 2;
			text = text2.Substring(num2, text2.Length - num2);
		}
		return text.Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase).Trim('/');
	}

	private static XDocument? ReadXml(ArenaBase b, string name)
	{
		byte[] array = b.Read(name);
		if (array == null)
		{
			return null;
		}
		return ParseXml(array);
	}

	private static XDocument? ParseXml(byte[] bytes)
	{
		try
		{
			return XDocument.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\ufeff'));
		}
		catch
		{
			return null;
		}
	}

	internal static int BuildMloAdds(ArenaBase b, IReadOnlyList<ArenaAdd> adds, Func<string, byte[]?> image, string outDir, Report rep)
	{
		if (adds.Count == 0)
		{
			return 0;
		}
		YtypDocs ytypDocs = new YtypDocs();
		foreach (ArenaMlo item4 in b.Mlos.Where((ArenaMlo m) => m.Placed))
		{
			if (!b.Archetypes.TryGetValue(JenkHash.GenHash(item4.Name.ToLowerInvariant()), out Archetype value))
			{
				continue;
			}
			string text = value.Ytyp?.RpfFileEntry?.Name;
			if (text != null && File.Exists(Path.Combine(outDir, text)))
			{
				YtypFile built0 = new YtypFile();
				built0.Load(File.ReadAllBytes(Path.Combine(outDir, text)));
				ytypDocs.Edit(text, () => MetaXml.GetXml(built0, out var _));
			}
		}
		int num = 0;
		foreach (ArenaAdd add in adds)
		{
			string text2 = (string.IsNullOrWhiteSpace(add.Label) ? add.Name : add.Label);
			try
			{
				if (string.IsNullOrWhiteSpace(add.Name) || add.Name.Any((char ch) => !char.IsAsciiLetterOrDigit(ch) && ch != '_'))
				{
					continue;
				}
				double[] at = add.At;
				if (at == null || at.Length != 3)
				{
					continue;
				}
				if (b.HasModel(add.Name))
				{
					rep.Warnings.Add(text2 + ": имя " + add.Name + " занято в основе");
					continue;
				}
				byte[] array = image(add.Mesh);
				if (array == null)
				{
					rep.Warnings.Add(text2 + ": нет сетки своей модели");
					continue;
				}
				ModelMesh mesh = ReadModelMesh(array);
				(global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Vector3 s) tuple = ReadOffset(add.Offset);
				global::System.Numerics.Vector3 item = tuple.p;
				global::System.Numerics.Quaternion item2 = tuple.q;
				global::System.Numerics.Vector3 item3 = tuple.s;
				global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3((float)add.At[0], (float)add.At[1], (float)add.At[2]) + item;
				double[] probe = add.Probe;
				global::System.Numerics.Vector3 world = ((probe != null && probe.Length == 3) ? new global::System.Numerics.Vector3((float)probe[0], (float)probe[1], (float)probe[2]) : vector);
				var (arenaMlo, room) = PlaceOf(b, world);
				if (arenaMlo == null)
				{
					rep.Warnings.Add(text2 + ": не в интерьере - некуда поставить модель");
					continue;
				}
				var (bytes, min, max) = ModelYdr(mesh, add.Name, add.Textures, global::System.Numerics.Vector3.Zero, global::System.Numerics.Quaternion.Normalize(global::System.Numerics.Quaternion.Conjugate(arenaMlo.Orientation) * item2), item3, image, add.Decal, 2048u, twoSided: true);
				File.WriteAllBytes(Path.Combine(outDir, add.Name + ".ydr"), bytes);
				if (!rep.Files.Contains(add.Name + ".ydr", StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(add.Name + ".ydr");
				}
				if (MloModelArchetype(b, ytypDocs, arenaMlo, add.Name, min, max, rep))
				{
					if (AddMloEntity(b, ytypDocs, arenaMlo, room, add.Name, global::System.Numerics.Vector3.Transform(vector - arenaMlo.Position, global::System.Numerics.Quaternion.Conjugate(arenaMlo.Orientation)), ModelLodDist(min, max)))
					{
						num++;
					}
					else
					{
						rep.Warnings.Add(text2 + ": некуда поставить модель");
					}
				}
			}
			catch (Exception ex)
			{
				rep.Warnings.Add(text2 + ": своя модель - " + ex.Message);
			}
		}
		ytypDocs.Save(outDir, rep);
		rep.Added += num;
		return num;
	}

	private static bool MloModelArchetype(ArenaBase b, YtypDocs docs, ArenaMlo mlo, string name, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max, Report rep)
	{
		if (!b.Archetypes.TryGetValue(JenkHash.GenHash(mlo.Name.ToLowerInvariant()), out Archetype value) || value.Ytyp == null)
		{
			rep.Warnings.Add("нет ytyp интерьера " + mlo.Name + " - модель не прописать");
			return false;
		}
		XmlDocument doc = docs.Edit(value.Ytyp);
		if (FindArchetype(doc, JenkHash.GenHash(name.ToLowerInvariant())) != null)
		{
			return true;
		}
		XmlElement it = NewArchetypeItem(doc, name);
		if (it == null)
		{
			rep.Warnings.Add("в ytyp интерьера " + mlo.Name + " нет образца архетипа");
			return false;
		}
		if (it.SelectSingleNode("textureDictionary") is XmlElement xmlElement)
		{
			xmlElement.InnerText = "";
		}
		global::System.Numerics.Vector3 vector = (min + max) / 2f;
		float num = (max - min).Length() / 2f;
		Val("lodDist", F(ModelLodDist(min, max)));
		Val("flags", "0");
		Val("specialAttribute", "0");
		Val("hdTextureDist", F(Math.Max(15f, num * 6f)));
		Val("bsRadius", F(num));
		Vec("bbMin", min.X, min.Y, min.Z);
		Vec("bbMax", max.X, max.Y, max.Z);
		Vec("bsCentre", vector.X, vector.Y, vector.Z);
		return true;
		static string F(float x)
		{
			return x.ToString("0.#####", CultureInfo.InvariantCulture);
		}
		void Val(string tag, string val)
		{
			if (it.SelectSingleNode(tag) is XmlElement xmlElement2)
			{
				xmlElement2.SetAttribute("value", val);
			}
		}
		void Vec(string tag, float x, float y, float z)
		{
			if (it.SelectSingleNode(tag) is XmlElement xmlElement2)
			{
				xmlElement2.SetAttribute("x", F(x));
				xmlElement2.SetAttribute("y", F(y));
				xmlElement2.SetAttribute("z", F(z));
			}
		}
	}

	public static int CloseMloLodGap(ArenaBase b, string outDir, Report rep, Action<string>? log = null)
	{
		if (b.IsArena)
		{
			return 0;
		}
		List<string> list = b.Files.Keys.Where((string f) => f.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase) && !b.IsOutsideSource(f)).ToList();
		Dictionary<uint, string> byHash = new Dictionary<uint, string>();
		foreach (string item in list)
		{
			byHash.TryAdd(JenkHash.GenHash(Path.GetFileNameWithoutExtension(item).ToLowerInvariant()), item);
		}
		Dictionary<string, YmapFile?> cache = new Dictionary<string, YmapFile>(StringComparer.OrdinalIgnoreCase);
		RaiseMloInstancesToStub(b, outDir, list, Load, ParentYmap, (string n) =>
		{
			cache.Remove(n);
		}, rep, log);
		Dictionary<uint, (MloArchetype, float, float, string)> dictionary = new Dictionary<uint, (MloArchetype, float, float, string)>();
		foreach (string item2 in list)
		{
			YmapFile ymapFile = Load(item2);
			if (ymapFile == null)
			{
				continue;
			}
			YmapEntityDef[] array = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
			foreach (YmapEntityDef obj in array)
			{
				CEntityDef cEntityDef = obj._CEntityDef;
				if (obj.MloInstance == null || cEntityDef.parentIndex < 0 || !b.Archetypes.TryGetValue(cEntityDef.archetypeName.Hash, out Archetype value) || !(value is MloArchetype mloArchetype))
				{
					continue;
				}
				float num2 = MloInnerLodDist(b, mloArchetype, cEntityDef.lodDist);
				if (num2 < 30f || cEntityDef.lodDist <= num2 + 1f)
				{
					continue;
				}
				string text = ParentYmap(item2, ymapFile, cEntityDef.lodLevel);
				if (text == null)
				{
					continue;
				}
				YmapFile ymapFile2 = Load(text);
				if (ymapFile2 != null)
				{
					YmapEntityDef ymapEntityDef = ymapFile2.AllEntities?.ElementAtOrDefault(cEntityDef.parentIndex);
					if (ymapEntityDef != null && ymapEntityDef._CEntityDef.lodLevel != rage__eLodType.LODTYPES_DEPTH_HD && !(MathF.Abs(ymapEntityDef._CEntityDef.childLodDist - cEntityDef.lodDist) > 1f) && (!dictionary.TryGetValue(cEntityDef.archetypeName.Hash, out var value2) || !(value2.Item2 >= cEntityDef.lodDist)))
					{
						dictionary[cEntityDef.archetypeName.Hash] = (mloArchetype, cEntityDef.lodDist, num2, b.NameOf(ymapEntityDef._CEntityDef.archetypeName.Hash));
					}
				}
			}
		}
		if (dictionary.Count == 0)
		{
			return 0;
		}
		int num3 = 0;
		string text2 = Path.Combine(Path.GetTempPath(), "mg_mlogap_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text2);
		try
		{
			foreach (IGrouping<string, KeyValuePair<uint, (MloArchetype, float, float, string)>> item3 in dictionary.Where((KeyValuePair<uint, (MloArchetype ma, float cap, float inner, string stub)> kv) =>
			{
				string text3 = kv.Value.ma.Ytyp?.RpfFileEntry?.Name;
				return text3 != null && text3.Length > 0;
			}).GroupBy((KeyValuePair<uint, (MloArchetype ma, float cap, float inner, string stub)> kv) => kv.Value.ma.Ytyp.RpfFileEntry.Name, StringComparer.OrdinalIgnoreCase))
			{
				string key = item3.Key;
				XmlDocument xmlDocument = new XmlDocument();
				try
				{
					string path = Path.Combine(outDir, key);
					string filename;
					if (File.Exists(path))
					{
						YtypFile ytypFile = new YtypFile();
						ytypFile.Load(File.ReadAllBytes(path));
						xmlDocument.LoadXml(MetaXml.GetXml(ytypFile, out filename));
					}
					else
					{
						xmlDocument.LoadXml(MetaXml.GetXml(item3.First().Value.Item1.Ytyp, out filename));
					}
				}
				catch (Exception ex)
				{
					rep.Warnings.Add(key + ": не прочитан (дальность интерьера) - " + ex.Message);
					continue;
				}
				int num4 = 0;
				foreach (var (hash, tuple2) in item3)
				{
					XmlElement xmlElement = FindArchetype(xmlDocument, hash);
					if (xmlElement != null)
					{
						int num6 = RaiseMloOutsideLods(b, xmlElement, tuple2.Item3, tuple2.Item2);
						if (num6 != 0)
						{
							num4 += num6;
							log?.Invoke($"интерьер {b.NameOf(hash)}: сущностей у фасада {num6} - дальность {tuple2.Item3:F0} -> {tuple2.Item2:F0} (до заглушки {tuple2.Item4}), {key}");
						}
					}
				}
				if (num4 == 0)
				{
					continue;
				}
				byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.RSC, text2);
				if (data == null || data.Length == 0)
				{
					rep.Warnings.Add(key + ": не собрался (дальность интерьера)");
					continue;
				}
				File.WriteAllBytes(Path.Combine(outDir, key), data);
				if (!rep.Files.Contains(key, StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(key);
				}
				num3 += num4;
			}
			return num3;
		}
		finally
		{
			try
			{
				Directory.Delete(text2, recursive: true);
			}
			catch
			{
			}
		}
		YmapFile? Load(string name)
		{
			if (cache.TryGetValue(name, out YmapFile value3))
			{
				return value3;
			}
			try
			{
				string path2 = Path.Combine(outDir, name);
				if (File.Exists(path2))
				{
					value3 = new YmapFile();
					value3.Load(File.ReadAllBytes(path2));
				}
				else
				{
					value3 = b.LoadYmap(name);
				}
			}
			catch
			{
				value3 = null;
			}
			return cache[name] = value3;
		}
		string? ParentYmap(string name, YmapFile ym, rage__eLodType level)
		{
			if ((ym.AllEntities ?? Array.Empty<YmapEntityDef>()).Any((YmapEntityDef x) => x._CEntityDef.lodLevel == level + 1))
			{
				return name;
			}
			if (!byHash.TryGetValue(ym._CMapData.parent, out string value3))
			{
				return null;
			}
			return value3;
		}
	}

	private static int RaiseMloInstancesToStub(ArenaBase b, string outDir, List<string> names, Func<string, YmapFile?> load, Func<string, YmapFile, rage__eLodType, string?> parentYmap, Action<string> forget, Report rep, Action<string>? log)
	{
		Dictionary<string, string> dictionary = ManifestBoundYmaps(b.RpfPath);
		if (dictionary.Count == 0)
		{
			return 0;
		}
		int num = 0;
		string text = null;
		try
		{
			foreach (string item in names.Where(dictionary.ContainsKey))
			{
				YmapFile ymapFile = load(item);
				if (ymapFile == null)
				{
					continue;
				}
				YmapEntityDef[] array = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
				List<(int, float, float, string)> list = new List<(int, float, float, string)>();
				for (int i = 0; i < array.Length; i++)
				{
					CEntityDef cEntityDef = array[i]._CEntityDef;
					if (array[i].MloInstance == null || cEntityDef.parentIndex < 0 || cEntityDef.lodDist <= 0f)
					{
						continue;
					}
					string text2 = parentYmap(item, ymapFile, cEntityDef.lodLevel);
					if (text2 == null)
					{
						continue;
					}
					YmapFile ymapFile2 = load(text2);
					if (ymapFile2 != null)
					{
						YmapEntityDef ymapEntityDef = ymapFile2.AllEntities?.ElementAtOrDefault(cEntityDef.parentIndex);
						if (ymapEntityDef != null && ymapEntityDef._CEntityDef.lodLevel != rage__eLodType.LODTYPES_DEPTH_HD && !(ymapEntityDef._CEntityDef.childLodDist <= cEntityDef.lodDist + 1f))
						{
							list.Add((i, cEntityDef.lodDist, ymapEntityDef._CEntityDef.childLodDist, b.NameOf(ymapEntityDef._CEntityDef.archetypeName.Hash)));
						}
					}
				}
				if (list.Count == 0)
				{
					continue;
				}
				XmlDocument xmlDocument = new XmlDocument();
				xmlDocument.LoadXml(MetaXml.GetXml(ymapFile, out var _));
				XmlElement? documentElement = xmlDocument.DocumentElement;
				object obj;
				if (documentElement == null)
				{
					obj = null;
				}
				else
				{
					XmlNode? xmlNode = documentElement.SelectSingleNode("entities");
					if (xmlNode == null)
					{
						obj = null;
					}
					else
					{
						XmlNodeList? xmlNodeList = xmlNode.SelectNodes("Item");
						obj = ((xmlNodeList != null) ? xmlNodeList.Cast<XmlElement>() : null);
					}
				}
				if (obj == null)
				{
					obj = Enumerable.Empty<XmlElement>();
				}
				List<XmlElement> list2 = ((IEnumerable<XmlElement>)obj).ToList();
				if (list2.Count != array.Length)
				{
					rep.Warnings.Add($"{item}: сущностей в XML {list2.Count} из {array.Length} - дальность интерьера не поднята");
					continue;
				}
				float num2 = 0f;
				foreach (var (num3, num4, num5, value) in list)
				{
					if (list2[num3].SelectSingleNode("lodDist") is XmlElement xmlElement)
					{
						xmlElement.SetAttribute("value", num5.ToString("0.######", CultureInfo.InvariantCulture));
						num2 = Math.Max(num2, num5 - num4);
						log?.Invoke($"интерьер {b.NameOf(array[num3]._CEntityDef.archetypeName.Hash)}: экземпляр {num4:F0} -> {num5:F0} (заглушка {value} встаёт с {num5:F0}), {item}");
						num++;
					}
				}
				if (num2 <= 0f)
				{
					continue;
				}
				if (xmlDocument.DocumentElement.SelectSingleNode("streamingExtentsMin") is XmlElement xmlElement2 && xmlDocument.DocumentElement.SelectSingleNode("streamingExtentsMax") is XmlElement xmlElement3)
				{
					string[] array2 = new string[3] { "x", "y", "z" };
					foreach (string text3 in array2)
					{
						xmlElement2.SetAttribute(text3, (G(xmlElement2, text3) - num2).ToString("0.#####", CultureInfo.InvariantCulture));
						xmlElement3.SetAttribute(text3, (G(xmlElement3, text3) + num2).ToString("0.#####", CultureInfo.InvariantCulture));
					}
				}
				if (text == null)
				{
					text = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "mg_mloinst_" + Guid.NewGuid().ToString("N"))).FullName;
				}
				byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.RSC, text);
				if (data == null || data.Length == 0)
				{
					rep.Warnings.Add(item + ": не собрался (дальность интерьера)");
					continue;
				}
				File.WriteAllBytes(Path.Combine(outDir, item), data);
				if (!rep.Files.Contains(item, StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(item);
				}
				forget(item);
			}
			return num;
		}
		finally
		{
			if (text != null)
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
		static float G(XmlElement e, string a)
		{
			if (!float.TryParse(e.GetAttribute(a), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				return 0f;
			}
			return result;
		}
	}

	internal static int RaiseMloOutsideLods(ArenaBase b, XmlElement item, float inner, float cap)
	{
		HashSet<int> outside = new HashSet<int> { 0 };
		foreach (XmlElement item2 in item.SelectNodes("portals/Item"))
		{
			int num = Int(item2.SelectSingleNode("roomFrom") as XmlElement);
			int num2 = Int(item2.SelectSingleNode("roomTo") as XmlElement);
			if (num == 0 && num2 > 0)
			{
				outside.Add(num2);
			}
			if (num2 == 0 && num > 0)
			{
				outside.Add(num);
			}
		}
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		List<XmlElement> list = item.SelectNodes("rooms/Item").Cast<XmlElement>().ToList();
		for (int i = 0; i < list.Count; i++)
		{
			foreach (int item3 in Ints(list[i].SelectSingleNode("attachedObjects")?.InnerText))
			{
				dictionary.TryAdd(item3, i);
			}
		}
		string capText = cap.ToString("0.######", CultureInfo.InvariantCulture);
		int num3 = 0;
		List<XmlElement> list2 = item.SelectNodes("entities/Item").Cast<XmlElement>().ToList();
		for (int j = 0; j < list2.Count; j++)
		{
			if (dictionary.TryGetValue(j, out var value) && Raise(list2[j], value))
			{
				num3++;
			}
		}
		foreach (XmlElement item4 in item.SelectNodes("entitySets/Item"))
		{
			List<int> list3 = Ints(item4.SelectSingleNode("locations")?.InnerText).ToList();
			List<XmlElement> list4 = item4.SelectNodes("entities/Item").Cast<XmlElement>().ToList();
			for (int k = 0; k < list4.Count && k < list3.Count; k++)
			{
				if (Raise(list4[k], list3[k]))
				{
					num3++;
				}
			}
		}
		return num3;
		static int Int(XmlElement? el)
		{
			if (el == null || !int.TryParse(el.GetAttribute("value"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
			{
				return -1;
			}
			return result;
		}
		static IEnumerable<int> Ints(string? text)
		{
			return from s in (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
				select (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result)) ? (-1) : result into v
				where v >= 0
				select v;
		}
		bool Raise(XmlElement en, int room)
		{
			if (!outside.Contains(room) || !(en.SelectSingleNode("lodDist") is XmlElement xmlElement3))
			{
				return false;
			}
			if (!b.Archetypes.TryGetValue(MetaHashOf(en.SelectSingleNode("archetypeName")?.InnerText), out Archetype value2))
			{
				return false;
			}
			CBaseArchetypeDef baseArchetypeDef = value2._BaseArchetypeDef;
			float num4 = ((float.TryParse(xmlElement3.GetAttribute("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && result > 0f) ? result : baseArchetypeDef.lodDist);
			if (num4 < inner - 0.5f || num4 >= cap)
			{
				return false;
			}
			float val = new global::System.Numerics.Vector3(baseArchetypeDef.bbMax.X - baseArchetypeDef.bbMin.X, baseArchetypeDef.bbMax.Y - baseArchetypeDef.bbMin.Y, baseArchetypeDef.bbMax.Z - baseArchetypeDef.bbMin.Z).Length() / 2f;
			if (Math.Max(baseArchetypeDef.bsRadius, val) < 3f)
			{
				return false;
			}
			xmlElement3.SetAttribute("value", capText);
			return true;
		}
	}

	internal static float MloInnerLodDist(ArenaBase b, MloArchetype m, float cap)
	{
		float max = 0f;
		bool unknown = false;
		MCEntityDef[] array = m.entities ?? Array.Empty<MCEntityDef>();
		for (int i = 0; i < array.Length; i++)
		{
			Take(array[i]._Data);
		}
		MCMloEntitySet[] array2 = m.entitySets ?? Array.Empty<MCMloEntitySet>();
		for (int i = 0; i < array2.Length; i++)
		{
			array = array2[i].Entities ?? Array.Empty<MCEntityDef>();
			for (int j = 0; j < array.Length; j++)
			{
				Take(array[j]._Data);
			}
		}
		if (!unknown)
		{
			return max;
		}
		return 0f;
		void Take(CEntityDef d)
		{
			float num;
			if (d.lodDist > 0f)
			{
				num = d.lodDist;
			}
			else
			{
				num = ((b.Archetypes.TryGetValue(d.archetypeName.Hash, out Archetype value) && value._BaseArchetypeDef.lodDist > 0f) ? value._BaseArchetypeDef.lodDist : (-1f));
			}
			if (num <= 0f)
			{
				unknown = true;
			}
			else if (num <= cap + 0.5f)
			{
				max = Math.Max(max, num);
			}
		}
	}

	internal static byte[] GraftModels(byte[] src, bool yft, IReadOnlyList<(ModelMesh Mesh, IReadOnlyList<byte[]?> Textures, string Name)> models)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_model_graft_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument doc = new XmlDocument();
			DrawableBase d;
			if (yft)
			{
				YftFile yftFile = new YftFile();
				yftFile.Load(src);
				d = yftFile.Fragment?.Drawable;
				doc.LoadXml(YftXml.GetXml(yftFile, text));
			}
			else
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(src);
				d = ydrFile.Drawable;
				doc.LoadXml(YdrXml.GetXml(ydrFile, text));
			}
			XmlElement xmlElement = doc.DocumentElement ?? throw new InvalidDataException(Loc.T("error.arena.modelEmpty"));
			XmlElement dr = (yft ? ((xmlElement.SelectSingleNode("Drawable") as XmlElement) ?? throw new InvalidDataException("у фрагмента нет модели")) : xmlElement);
			XmlElement xmlElement2 = (dr.SelectSingleNode("ShaderGroup/Shaders") as XmlElement) ?? throw new InvalidDataException("у модели нет шейдеров");
			if (!(dr.SelectSingleNode("DrawableModelsHigh") is XmlElement))
			{
				throw new InvalidDataException(Loc.T("error.arena.modelNoGeometry"));
			}
			List<string> list = GraftLodTags.Where((string t) => dr.SelectSingleNode(t) is XmlElement xmlElement7 && xmlElement7.SelectNodes("Item").Count > 0).ToList();
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(Encoding.UTF8.GetString(StubYdrXml()));
			XmlElement xmlElement3 = (XmlElement)doc.ImportNode(xmlDocument.SelectSingleNode("Drawable/ShaderGroup/Shaders/Item"), deep: true);
			XmlElement tmplModel = (XmlElement)doc.ImportNode(xmlDocument.SelectSingleNode("Drawable/DrawableModelsHigh/Item"), deep: true);
			XmlElement xmlElement4 = (XmlElement)tmplModel.SelectSingleNode("Geometries/Item");
			xmlElement4.ParentNode.RemoveChild(xmlElement4);
			List<(global::System.Numerics.Vector3, int)> list2 = SolidSurfacePoints(d);
			Dictionary<(string lod, int bone), XmlElement> geomsOf = new Dictionary<(string, int), XmlElement>();
			global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(float.MaxValue);
			global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(float.MinValue);
			int num = 0;
			foreach (var model in models)
			{
				ModelMesh item = model.Mesh;
				IReadOnlyList<byte[]> item2 = model.Textures;
				string item3 = model.Name;
				global::System.Numerics.Vector3 zero = global::System.Numerics.Vector3.Zero;
				int num2 = 0;
				foreach (var group in item.Groups)
				{
					float[] item4 = group.Verts;
					for (int num3 = 0; num3 + 2 < item4.Length; num3 += 8)
					{
						zero += new global::System.Numerics.Vector3(item4[num3], item4[num3 + 1], item4[num3 + 2]);
						num2++;
					}
				}
				if (num2 == 0)
				{
					continue;
				}
				zero /= (float)num2;
				int num4 = 0;
				float num5 = float.MaxValue;
				foreach (var item10 in list2)
				{
					global::System.Numerics.Vector3 item5 = item10.Item1;
					int item6 = item10.Item2;
					float num6 = global::System.Numerics.Vector3.DistanceSquared(item5, zero);
					if (num6 < num5)
					{
						num5 = num6;
						num4 = item6;
					}
				}
				Matrix4x4 matrix = Matrix4x4.Identity;
				if (num4 > 0)
				{
					Matrix4x4? matrix4x = BoneMatrix(d, num4);
					if (matrix4x.HasValue)
					{
						Matrix4x4 valueOrDefault = matrix4x.GetValueOrDefault();
						if (Matrix4x4.Invert(valueOrDefault, out var result))
						{
							matrix = result;
						}
					}
				}
				List<(byte[], bool)> list3 = new List<(byte[], bool)>();
				for (int num7 = 0; num7 < item.Groups.Count; num7++)
				{
					byte[] array = ((num7 < item2.Count) ? item2[num7] : null);
					bool item7 = false;
					if (array != null)
					{
						(byte[], bool)? tuple = CutoutTexture(array);
						if (tuple.HasValue)
						{
							(array, item7) = tuple.GetValueOrDefault();
						}
					}
					list3.Add((array ?? WhitePng(), item7));
				}
				List<int>[] array2 = BackFaceTriangles(item.Groups, list3.Select(((byte[] Tex, bool Cut) l) => l.Cut).ToList());
				for (int num8 = 0; num8 < item.Groups.Count; num8++)
				{
					string text2 = $"{item3}_t{num8}";
					XmlElement xmlElement5 = (XmlElement)xmlElement3.CloneNode(deep: true);
					((XmlElement)xmlElement5.SelectSingleNode("Parameters/Item[@name='DiffuseSampler']/Name")).InnerText = text2;
					if (list3[num8].Item2)
					{
						CutoutShader(xmlElement5);
					}
					xmlElement2.AppendChild(xmlElement5);
					int num9 = xmlElement2.SelectNodes("Item").Count - 1;
					AddTexture(doc, dr, text, text2, list3[num8].Item1);
					List<(float[], uint[])> list4 = new List<(float[], uint[])> { item.Groups[num8] };
					if (array2[num8].Count > 0)
					{
						list4.Add(BackFaceCopy(item.Groups[num8].Verts, item.Groups[num8].Idx, array2[num8]));
					}
					foreach (var item11 in list4)
					{
						float[] item8 = item11.Item1;
						uint[] item9 = item11.Item2;
						StringBuilder stringBuilder = new StringBuilder("\n");
						global::System.Numerics.Vector3 value = new global::System.Numerics.Vector3(float.MaxValue);
						global::System.Numerics.Vector3 value2 = new global::System.Numerics.Vector3(float.MinValue);
						int num10 = 0;
						for (int num11 = item8.Length / 8; num10 < num11; num10++)
						{
							int num12 = num10 * 8;
							global::System.Numerics.Vector3 vector3 = new global::System.Numerics.Vector3(item8[num12], item8[num12 + 1], item8[num12 + 2]);
							global::System.Numerics.Vector3 value3 = new global::System.Numerics.Vector3(item8[num12 + 3], item8[num12 + 4], item8[num12 + 5]);
							value3 = ((value3.LengthSquared() > 1E-12f) ? global::System.Numerics.Vector3.Normalize(value3) : global::System.Numerics.Vector3.UnitZ);
							vector = global::System.Numerics.Vector3.Min(vector, vector3);
							vector2 = global::System.Numerics.Vector3.Max(vector2, vector3);
							global::System.Numerics.Vector3 value4 = global::System.Numerics.Vector3.Transform(vector3, matrix);
							global::System.Numerics.Vector3 value5 = global::System.Numerics.Vector3.TransformNormal(value3, matrix);
							value5 = ((value5.LengthSquared() > 1E-12f) ? global::System.Numerics.Vector3.Normalize(value5) : value3);
							value = global::System.Numerics.Vector3.Min(value, value4);
							value2 = global::System.Numerics.Vector3.Max(value2, value4);
							stringBuilder.Append(F(value4.X)).Append(' ').Append(F(value4.Y))
								.Append(' ')
								.Append(F(value4.Z))
								.Append("   ")
								.Append(F(value5.X))
								.Append(' ')
								.Append(F(value5.Y))
								.Append(' ')
								.Append(F(value5.Z))
								.Append("   255 255 255 255   ")
								.Append(F(item8[num12 + 6]))
								.Append(' ')
								.Append(F(item8[num12 + 7]))
								.Append('\n');
						}
						XmlElement xmlElement6 = (XmlElement)xmlElement4.CloneNode(deep: true);
						((XmlElement)xmlElement6.SelectSingleNode("ShaderIndex")).SetAttribute("value", num9.ToString(CultureInfo.InvariantCulture));
						SetVec(xmlElement6, "BoundingBoxMin", new float[3] { value.X, value.Y, value.Z }, w: true);
						SetVec(xmlElement6, "BoundingBoxMax", new float[3] { value2.X, value2.Y, value2.Z }, w: true);
						xmlElement6.SelectSingleNode("VertexBuffer/Data").InnerText = stringBuilder.ToString();
						xmlElement6.SelectSingleNode("IndexBuffer/Data").InnerText = ModelIndexText(item9);
						foreach (string item12 in list)
						{
							Geoms(item12, num4)?.AppendChild(xmlElement6.CloneNode(deep: true));
						}
					}
				}
				num++;
			}
			if (num == 0)
			{
				return src;
			}
			GrowBounds(dr, vector, vector2);
			if (yft)
			{
				GrowSphere(xmlElement, vector, vector2);
			}
			SyncBucketFlags(dr);
			byte[] data = XmlMeta.GetData(doc, yft ? MetaFormat.Yft : MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("не собралась модель со своей моделью");
			}
			return data;
			XmlElement? Geoms(string tag, int bone)
			{
				if (geomsOf.TryGetValue((tag, bone), out XmlElement value6))
				{
					return value6;
				}
				if (!(dr.SelectSingleNode(tag) is XmlElement xmlElement7))
				{
					return null;
				}
				string bi = bone.ToString(CultureInfo.InvariantCulture);
				XmlElement xmlElement8 = xmlElement7.SelectNodes("Item").Cast<XmlElement>().FirstOrDefault((XmlElement m) => Val(m, "HasSkin") == "0" && Val(m, "BoneIndex") == bi);
				if (xmlElement8 == null)
				{
					xmlElement8 = (XmlElement)tmplModel.CloneNode(deep: true);
					((XmlElement)xmlElement8.SelectSingleNode("BoneIndex")).SetAttribute("value", bi);
					xmlElement7.AppendChild(xmlElement8);
				}
				value6 = (xmlElement8.SelectSingleNode("Geometries") as XmlElement) ?? ((XmlElement)xmlElement8.AppendChild(doc.CreateElement("Geometries")));
				return geomsOf[(tag, bone)] = value6;
			}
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
		static string F(float x)
		{
			return x.ToString("0.#####", CultureInfo.InvariantCulture);
		}
		static string Val(XmlElement e, string tag)
		{
			return (e.SelectSingleNode(tag) as XmlElement)?.GetAttribute("value") ?? "";
		}
	}

	private static List<(global::System.Numerics.Vector3 p, int bone)> SolidSurfacePoints(DrawableBase? d)
	{
		ShaderFX[] array = d?.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		List<(global::System.Numerics.Vector3, int)> list = new List<(global::System.Numerics.Vector3, int)>();
		DrawableModel[] array2 = d?.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		foreach (DrawableModel drawableModel in array2)
		{
			bool flag = drawableModel.HasSkin != 0;
			Matrix4x4? matrix4x = ((!flag && drawableModel.BoneIndex > 0) ? BoneMatrix(d, drawableModel.BoneIndex) : ((Matrix4x4?)null));
			DrawableGeometry[] array3 = drawableModel.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array3)
			{
				bool flag2;
				switch (ArenaSceneExporter.KindOf(((drawableGeometry != null && drawableGeometry.ShaderID < array.Length) ? array[drawableGeometry.ShaderID] : null)?.Name.ToString() ?? ""))
				{
				case "glass":
				case "decal":
				case "proxy":
				case "mirror":
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				if (flag2)
				{
					continue;
				}
				VertexData vertexData = drawableGeometry?.VertexData;
				VertexDeclaration info = vertexData?.Info;
				if (vertexData?.VertexBytes == null || info == null)
				{
					continue;
				}
				int stride = vertexData.VertexStride;
				int vertexCount = vertexData.VertexCount;
				byte[] vertexBytes = vertexData.VertexBytes;
				if (stride <= 0 || (long)vertexCount * (long)stride > vertexBytes.Length || info.GetComponentType(0) != VertexComponentType.Float3)
				{
					continue;
				}
				int num = Off(VertexSemantics.Position, 12);
				int num2 = (flag ? Off(VertexSemantics.BlendWeights, 4) : (-1));
				int num3 = (flag ? Off(VertexSemantics.BlendIndices, 4) : (-1));
				if (num < 0)
				{
					continue;
				}
				ushort[] boneIds = drawableGeometry.BoneIds;
				for (int k = 0; k < vertexCount; k++)
				{
					int num4 = k * stride;
					global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(BitConverter.ToSingle(vertexBytes, num4 + num), BitConverter.ToSingle(vertexBytes, num4 + num + 4), BitConverter.ToSingle(vertexBytes, num4 + num + 8));
					if (matrix4x.HasValue)
					{
						Matrix4x4 valueOrDefault = matrix4x.GetValueOrDefault();
						vector = global::System.Numerics.Vector3.Transform(vector, valueOrDefault);
					}
					int item = ((!flag) ? drawableModel.BoneIndex : 0);
					if (flag && num2 >= 0 && num3 >= 0)
					{
						int num5 = 0;
						for (int l = 1; l < 4; l++)
						{
							if (vertexBytes[num4 + num2 + l] > vertexBytes[num4 + num2 + num5])
							{
								num5 = l;
							}
						}
						int num6 = vertexBytes[num4 + num3 + num5];
						item = ((boneIds != null && num6 < boneIds.Length) ? boneIds[num6] : num6);
					}
					list.Add((vector, item));
				}
				int Off(VertexSemantics s, int size)
				{
					if (((info.Flags >> (int)s) & 1) == 0)
					{
						return -1;
					}
					int componentOffset = info.GetComponentOffset((int)s);
					if (componentOffset < 0 || componentOffset + size > stride)
					{
						return -1;
					}
					return componentOffset;
				}
			}
		}
		if (list.Count <= 0)
		{
			return SurfacePoints(d);
		}
		return list;
	}

	public static int HideNightWindows(ArenaBase b, ArenaRecipe r, Func<string, byte[]?> image, string outDir, Report rep, IReadOnlyList<(ModelMesh mesh, global::System.Numerics.Vector3 at, byte[] image)>? stickers = null, Action<string>? log = null)
	{
		Dictionary<string, List<NightPic>> dictionary = NightPictures(r, image, rep);
		int num;
		if (r.Hidden.Count <= 0)
		{
			Dictionary<string, List<double[]>> hiddenParts = r.HiddenParts;
			num = ((hiddenParts != null && hiddenParts.Count > 0) ? 1 : 0);
		}
		else
		{
			num = 1;
		}
		bool flag = (byte)num != 0;
		if (dictionary.Count == 0 && !flag && (stickers == null || stickers.Count == 0))
		{
			return 0;
		}
		Dictionary<string, List<Matrix4x4>> dictionary2 = new Dictionary<string, List<Matrix4x4>>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, HashSet<string>> dictionary3 = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
		HashSet<(string, int, int, int)> hashSet = new HashSet<(string, int, int, int)>();
		foreach (ArenaEntity item4 in b.Outside)
		{
			string text = ModelOf(item4);
			if (text == null)
			{
				continue;
			}
			if (!dictionary3.TryGetValue(text, out var value))
			{
				HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { text };
				value = hashSet2;
				dictionary3[text] = hashSet2;
			}
			value.Add(item4.Archetype);
			if (hashSet.Add((text.ToLowerInvariant(), (int)MathF.Round(item4.Position.X * 10f), (int)MathF.Round(item4.Position.Y * 10f), (int)MathF.Round(item4.Position.Z * 10f))))
			{
				if (!dictionary2.TryGetValue(text, out var value2))
				{
					value2 = (dictionary2[text] = new List<Matrix4x4>());
				}
				value2.Add(Matrix4x4.CreateScale(item4.Scale) * Matrix4x4.CreateFromQuaternion(item4.Orientation) * Matrix4x4.CreateTranslation(item4.Position));
			}
		}
		if (!dictionary2.Keys.Any((string m) =>
		{
			ModelFile? modelFile3 = Load(FileOf(m), edited: false);
			return modelFile3 != null && modelFile3.Drawable?.ShaderGroup?.Shaders?.data_items?.Any((ShaderFX sh) => sh != null && IsWindow(sh)) == true;
		}))
		{
			return 0;
		}
		List<NightTri> tris = new List<NightTri>();
		Dictionary<string, (ModelFile, List<int>)> dictionary4 = new Dictionary<string, (ModelFile, List<int>)>(StringComparer.OrdinalIgnoreCase);
		string key;
		foreach (KeyValuePair<string, List<Matrix4x4>> item5 in dictionary2)
		{
			item5.Deconstruct(out key, out var value3);
			string text2 = key;
			List<Matrix4x4> list2 = value3;
			string file = FileOf(text2);
			ModelFile modelFile = Load(file, edited: false);
			ModelFile modelFile2 = Load(file, edited: true);
			if (modelFile?.Drawable == null)
			{
				continue;
			}
			List<LevelMesh> list3 = SceneMeshes(modelFile.Drawable);
			List<LevelMesh> list4 = ((modelFile2?.Drawable != null) ? SceneMeshes(modelFile2.Drawable) : new List<LevelMesh>());
			bool flag2 = dictionary3[text2].Any((string n) => r.Hidden.Contains(n, StringComparer.OrdinalIgnoreCase)) || list4.All((LevelMesh x) => Enumerable.Range(0, x.Idx.Length / 3).All((int t) => !x.Live(t * 3)));
			bool flag3 = !flag2 && list4.Count == list3.Count;
			for (int num2 = 0; num2 < list3.Count; num2++)
			{
				ShaderFX shaderFX = ShaderOf(modelFile.Drawable, list3[num2].Geom);
				if (shaderFX == null)
				{
					continue;
				}
				if (IsEmissive(shaderFX))
				{
					if ((!flag2 & flag3) && IsWindow(shaderFX))
					{
						if (!dictionary4.TryGetValue(text2, out var value4))
						{
							value4 = (dictionary4[text2] = (modelFile2, new List<int>()));
						}
						value4.Item2.Add(num2);
					}
					continue;
				}
				string text3 = ArenaSceneExporter.ShaderParams(shaderFX).Tex("DiffuseSampler");
				NightPic[] pics = ((text3 == null) ? null : NightPicsFor(dictionary, dictionary3[text2], text3));
				byte renderBucket = shaderFX.RenderBucket;
				bool flag4 = (((uint)(renderBucket - 1) <= 1u || renderBucket == 7) ? true : false);
				bool opaque = !flag4;
				foreach (Matrix4x4 item6 in list2)
				{
					if (flag3)
					{
						AddNightTris(tris, list4[num2], item6, pics, opaque, removed: false, null);
					}
					if (flag2)
					{
						AddNightTris(tris, list3[num2], item6, null, opaque, removed: true, null);
					}
					else if (flag3)
					{
						AddNightTris(tris, list3[num2], item6, null, opaque, removed: true, list4[num2]);
					}
					else
					{
						AddNightTris(tris, list3[num2], item6, pics, opaque, removed: false, null);
					}
				}
			}
		}
		foreach (var item7 in stickers ?? Array.Empty<(ModelMesh, global::System.Numerics.Vector3, byte[])>())
		{
			var (modelMesh, at, bytes) = item7;
			NightPic nightPic;
			try
			{
				nightPic = StickerPic(bytes);
			}
			catch
			{
				continue;
			}
			NightPic[] pics2 = new NightPic[1] { nightPic };
			foreach (var group in modelMesh.Groups)
			{
				float[] v = group.Verts;
				uint[] item = group.Idx;
				int num3 = v.Length / 8;
				for (int num4 = 0; num4 + 2 < item.Length; num4 += 3)
				{
					uint num5 = item[num4];
					uint num6 = item[num4 + 1];
					uint num7 = item[num4 + 2];
					if (num5 >= num3 || num6 >= num3 || num7 >= num3)
					{
						continue;
					}
					global::System.Numerics.Vector3 vector = P(num5);
					global::System.Numerics.Vector3 vector2 = P(num6);
					global::System.Numerics.Vector3 vector3 = P(num7);
					global::System.Numerics.Vector3 vector4 = vector2;
					global::System.Numerics.Vector3 vector5 = vector;
					global::System.Numerics.Vector3 value5 = global::System.Numerics.Vector3.Cross(vector4 - vector5, vector3 - vector5);
					if (!(value5.LengthSquared() < 1E-12f))
					{
						value5 = global::System.Numerics.Vector3.Normalize(value5);
						if (global::System.Numerics.Vector3.Dot(new global::System.Numerics.Vector3(v[num5 * 8 + 3] + v[num6 * 8 + 3] + v[num7 * 8 + 3], v[num5 * 8 + 4] + v[num6 * 8 + 4] + v[num7 * 8 + 4], v[num5 * 8 + 5] + v[num6 * 8 + 5] + v[num7 * 8 + 5]), value5) < 0f)
						{
							value5 = -value5;
						}
						tris.Add(new NightTri
						{
							A = vector5,
							B = vector4,
							C = vector3,
							N = value5,
							Ta = T(num5),
							Tb = T(num6),
							Tc = T(num7),
							Pics = pics2,
							Opaque = false
						});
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
		if (dictionary4.Count == 0 || tris.Count == 0)
		{
			return 0;
		}
		Dictionary<(int, int, int), List<int>> grid = new Dictionary<(int, int, int), List<int>>();
		for (int num8 = 0; num8 < tris.Count; num8++)
		{
			NightTri nightTri = tris[num8];
			global::System.Numerics.Vector3 vector6 = global::System.Numerics.Vector3.Min(nightTri.A, global::System.Numerics.Vector3.Min(nightTri.B, nightTri.C));
			global::System.Numerics.Vector3 vector7 = global::System.Numerics.Vector3.Max(nightTri.A, global::System.Numerics.Vector3.Max(nightTri.B, nightTri.C));
			if ((long)(Cl(vector7.X) - Cl(vector6.X) + 1) * (long)(Cl(vector7.Y) - Cl(vector6.Y) + 1) * (Cl(vector7.Z) - Cl(vector6.Z) + 1) > 4096)
			{
				continue;
			}
			for (int num9 = Cl(vector6.X); num9 <= Cl(vector7.X); num9++)
			{
				for (int num10 = Cl(vector6.Y); num10 <= Cl(vector7.Y); num10++)
				{
					for (int num11 = Cl(vector6.Z); num11 <= Cl(vector7.Z); num11++)
					{
						if (!grid.TryGetValue((num9, num10, num11), out List<int> value6))
						{
							value6 = (grid[(num9, num10, num11)] = new List<int>());
						}
						value6.Add(num8);
					}
				}
			}
		}
		HashSet<int> cand = new HashSet<int>();
		int num12 = 0;
		global::System.Numerics.Vector3[] samples = new global::System.Numerics.Vector3[7]
		{
			new global::System.Numerics.Vector3(1f / 3f, 1f / 3f, 1f / 3f),
			new global::System.Numerics.Vector3(0.8f, 0.1f, 0.1f),
			new global::System.Numerics.Vector3(0.1f, 0.8f, 0.1f),
			new global::System.Numerics.Vector3(0.1f, 0.1f, 0.8f),
			new global::System.Numerics.Vector3(0.45f, 0.45f, 0.1f),
			new global::System.Numerics.Vector3(0.1f, 0.45f, 0.45f),
			new global::System.Numerics.Vector3(0.45f, 0.1f, 0.45f)
		};
		foreach (KeyValuePair<string, (ModelFile, List<int>)> item8 in dictionary4)
		{
			item8.Deconstruct(out key, out var value7);
			(ModelFile, List<int>) tuple3 = value7;
			string text4 = key;
			ModelFile item2 = tuple3.Item1;
			List<int> item3 = tuple3.Item2;
			DrawableBase drawable = item2.Drawable;
			List<LevelMesh> list6 = SceneMeshes(drawable);
			List<Matrix4x4> source = dictionary2[text4];
			List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list7 = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
			int num13 = 0;
			foreach (int item9 in item3)
			{
				if (item9 >= list6.Count)
				{
					continue;
				}
				LevelMesh levelMesh = list6[item9];
				for (int num14 = 0; num14 + 2 < levelMesh.Idx.Length; num14 += 3)
				{
					if (!levelMesh.Live(num14))
					{
						continue;
					}
					global::System.Numerics.Vector3 fn = levelMesh.Facing(num14);
					if (!(fn == global::System.Numerics.Vector3.Zero))
					{
						global::System.Numerics.Vector3 vector8 = levelMesh.Pos[levelMesh.Idx[num14]];
						global::System.Numerics.Vector3 vector9 = levelMesh.Pos[levelMesh.Idx[num14 + 1]];
						global::System.Numerics.Vector3 vector10 = levelMesh.Pos[levelMesh.Idx[num14 + 2]];
						global::System.Numerics.Vector3 c = vector10;
						global::System.Numerics.Vector3 bb = vector9;
						global::System.Numerics.Vector3 a = vector8;
						if (source.All((Matrix4x4 mx) =>
						{
							global::System.Numerics.Vector3 vector11 = global::System.Numerics.Vector3.Transform(a, mx);
							global::System.Numerics.Vector3 vector12 = global::System.Numerics.Vector3.Transform(bb, mx);
							global::System.Numerics.Vector3 vector13 = global::System.Numerics.Vector3.Transform(c, mx);
							global::System.Numerics.Vector3 value9 = global::System.Numerics.Vector3.TransformNormal(fn, mx);
							if (value9.LengthSquared() < 1E-12f)
							{
								return false;
							}
							value9 = global::System.Numerics.Vector3.Normalize(value9);
							int num16 = 0;
							global::System.Numerics.Vector3[] array = samples;
							for (int i = 0; i < array.Length; i++)
							{
								global::System.Numerics.Vector3 vector14 = array[i];
								if (Covered(vector11 * vector14.X + vector12 * vector14.Y + vector13 * vector14.Z, value9))
								{
									num16++;
								}
							}
							return num16 * 2 > samples.Length;
						}))
						{
							list7.Add((a, bb, c));
							Collapse(levelMesh.Idx, num14);
							num13++;
						}
					}
				}
			}
			if (num13 == 0)
			{
				continue;
			}
			int value8 = HideLowerLike(drawable, list7);
			string text5 = FileOf(text4);
			File.WriteAllBytes(Path.Combine(outDir, text5), item2.Save());
			if (!rep.Files.Contains(text5, StringComparer.OrdinalIgnoreCase))
			{
				rep.Files.Add(text5);
			}
			log?.Invoke($"ночные окна: {text4} - убрано граней {num13} (младших уровней {value8})");
			num12 += num13;
			if (!text4.StartsWith("hei_", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			key = text4;
			if (dictionary2.ContainsKey(key.Substring(4, key.Length - 4)))
			{
				continue;
			}
			ArenaBase arenaBase = b;
			key = text4;
			if (!arenaBase.Has(key.Substring(4, key.Length - 4) + ".ydr"))
			{
				ArenaBase arenaBase2 = b;
				key = text4;
				if (!arenaBase2.Has(key.Substring(4, key.Length - 4) + ".yft"))
				{
					continue;
				}
			}
			int num15 = num12;
			ArenaBase b2 = b;
			key = text4;
			string twin = key.Substring(4, key.Length - 4);
			key = text4;
			num12 = num15 + NightTwin(b2, twin, FileOf(key.Substring(4, key.Length - 4)), list7, outDir, rep, log, Load);
		}
		rep.NightWindows += num12;
		return num12;
		static int Cl(float x)
		{
			return (int)MathF.Floor(x / 2f);
		}
		bool Covered(global::System.Numerics.Vector3 p, global::System.Numerics.Vector3 n)
		{
			global::System.Numerics.Vector3 vector11 = p + n * 2.5f;
			global::System.Numerics.Vector3 value9 = p - n * 0.6f;
			global::System.Numerics.Vector3 vector12 = global::System.Numerics.Vector3.Min(vector11, value9);
			global::System.Numerics.Vector3 vector13 = global::System.Numerics.Vector3.Max(vector11, value9);
			cand.Clear();
			for (int i = Cl(vector12.X); i <= Cl(vector13.X); i++)
			{
				for (int j = Cl(vector12.Y); j <= Cl(vector13.Y); j++)
				{
					for (int k = Cl(vector12.Z); k <= Cl(vector13.Z); k++)
					{
						if (grid.TryGetValue((i, j, k), out List<int> value10))
						{
							foreach (int item10 in value10)
							{
								cand.Add(item10);
							}
						}
					}
				}
			}
			float num16 = float.MaxValue;
			float num17 = float.MinValue;
			float num18 = float.MinValue;
			bool result = false;
			bool flag5 = false;
			foreach (int item11 in cand)
			{
				NightTri t = tris[item11];
				if (!(global::System.Numerics.Vector3.Dot(t.N, n) < 0.3f) && NightRay(vector11, -n, t.A, t.B, t.C, out var t2, out var bary))
				{
					float num19 = 2.5f - t2;
					if (!(num19 < -0.6f) && !(num19 > 2.5f))
					{
						if (t.Removed)
						{
							if (num19 <= 0.002f && num19 > num18)
							{
								num18 = num19;
							}
						}
						else
						{
							bool flag6 = t.Pics != null && t.Pics.Any((NightPic x) => x.Covers(t.Ta * bary.X + t.Tb * bary.Y + t.Tc * bary.Z));
							if (flag6 || t.Opaque)
							{
								if (num19 > 0.002f)
								{
									if (num19 < num16)
									{
										num16 = num19;
										result = flag6;
									}
								}
								else if (num19 > num17)
								{
									num17 = num19;
									flag5 = flag6;
								}
							}
						}
					}
				}
			}
			if (num16 != float.MaxValue)
			{
				return result;
			}
			if (num18 != float.MinValue && num18 > num17 + 0.01f)
			{
				return true;
			}
			return (num17 != float.MinValue) & flag5;
		}
		string FileOf(string m)
		{
			if (!b.Has(m + ".ydr"))
			{
				return m + ".yft";
			}
			return m + ".ydr";
		}
		bool HasModel(string m)
		{
			if (!b.Has(m + ".ydr"))
			{
				return b.Has(m + ".yft");
			}
			return true;
		}
		static bool IsWindow(ShaderFX sh)
		{
			if (IsEmissive(sh))
			{
				string text6 = ArenaSceneExporter.ShaderParams(sh).Tex("DiffuseSampler");
				if (text6 != null)
				{
					return text6.Contains("window", StringComparison.OrdinalIgnoreCase);
				}
			}
			return false;
		}
		ModelFile? Load(string text6, bool edited)
		{
			string path = Path.Combine(outDir, text6);
			byte[] array = ((edited && File.Exists(path)) ? File.ReadAllBytes(path) : b.Read(text6));
			if (array == null)
			{
				return null;
			}
			try
			{
				return ModelFile.Load(text6, array);
			}
			catch
			{
				return null;
			}
		}
		string? ModelOf(ArenaEntity e)
		{
			if (HasModel(e.Archetype))
			{
				return e.Archetype;
			}
			if (b.Archetypes.TryGetValue(e.ArchetypeHash, out Archetype value9))
			{
				string text6 = b.NameOf(value9._BaseArchetypeDef.assetName.Hash);
				if (text6 != null && text6.Length > 0 && HasModel(text6))
				{
					return text6;
				}
			}
			if (e.Archetype.StartsWith("hei_", StringComparison.OrdinalIgnoreCase))
			{
				string archetype = e.Archetype;
				if (HasModel(archetype.Substring(4, archetype.Length - 4)))
				{
					archetype = e.Archetype;
					return archetype.Substring(4, archetype.Length - 4);
				}
			}
			return null;
		}
		static ShaderFX? ShaderOf(DrawableBase dr, DrawableGeometry g)
		{
			ShaderFX[] array = dr.ShaderGroup?.Shaders?.data_items;
			if (array == null || g.ShaderID >= array.Length)
			{
				return null;
			}
			return array[g.ShaderID];
		}
	}

	private static int NightTwin(ArenaBase b, string twin, string file, List<(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c)> gone, string outDir, Report rep, Action<string>? log, Func<string, bool, ModelFile?> load)
	{
		ModelFile modelFile = load(file, arg2: true);
		if (modelFile?.Drawable == null)
		{
			return 0;
		}
		HashSet<(int, int, int, int, int, int, int, int, int)> hashSet = new HashSet<(int, int, int, int, int, int, int, int, int)>(gone.Select(((global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c) g) => NightKey(g.a, g.b, g.c)));
		List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
		int num = 0;
		foreach (LevelMesh item in SceneMeshes(modelFile.Drawable))
		{
			for (int num2 = 0; num2 + 2 < item.Idx.Length; num2 += 3)
			{
				if (item.Live(num2))
				{
					global::System.Numerics.Vector3 vector = item.Pos[item.Idx[num2]];
					global::System.Numerics.Vector3 vector2 = item.Pos[item.Idx[num2 + 1]];
					global::System.Numerics.Vector3 vector3 = item.Pos[item.Idx[num2 + 2]];
					global::System.Numerics.Vector3 vector4 = vector2;
					global::System.Numerics.Vector3 vector5 = vector;
					if (hashSet.Contains(NightKey(vector5, vector4, vector3)))
					{
						list.Add((vector5, vector4, vector3));
						Collapse(item.Idx, num2);
						num++;
					}
				}
			}
		}
		if (num == 0)
		{
			return 0;
		}
		HideLowerLike(modelFile.Drawable, list);
		File.WriteAllBytes(Path.Combine(outDir, file), modelFile.Save());
		if (!rep.Files.Contains(file, StringComparer.OrdinalIgnoreCase))
		{
			rep.Files.Add(file);
		}
		log?.Invoke($"ночные окна: {twin} (двойник) - убрано граней {num}");
		return 0;
	}

	private static (int, int, int, int, int, int, int, int, int) NightKey(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c)
	{
		return (R(a.X), R(a.Y), R(a.Z), R(b.X), R(b.Y), R(b.Z), R(c.X), R(c.Y), R(c.Z));
		static int R(float x)
		{
			return (int)MathF.Round(x * 100f);
		}
	}

	private static void AddNightTris(List<NightTri> list, LevelMesh mesh, Matrix4x4 mx, NightPic[]? pics, bool opaque, bool removed, LevelMesh? skipLiveIn)
	{
		if (mesh.Uv == null && pics != null)
		{
			pics = null;
		}
		for (int i = 0; i + 2 < mesh.Idx.Length; i += 3)
		{
			if (!mesh.Live(i) || (skipLiveIn != null && i + 2 < skipLiveIn.Idx.Length && skipLiveIn.Live(i)))
			{
				continue;
			}
			global::System.Numerics.Vector3 vector = mesh.Facing(i);
			if (!(vector == global::System.Numerics.Vector3.Zero))
			{
				global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.TransformNormal(vector, mx);
				if (!(value.LengthSquared() < 1E-12f))
				{
					int num = mesh.Idx[i];
					int num2 = mesh.Idx[i + 1];
					int num3 = mesh.Idx[i + 2];
					NightTri item = new NightTri
					{
						A = global::System.Numerics.Vector3.Transform(mesh.Pos[num], mx),
						B = global::System.Numerics.Vector3.Transform(mesh.Pos[num2], mx),
						C = global::System.Numerics.Vector3.Transform(mesh.Pos[num3], mx),
						N = global::System.Numerics.Vector3.Normalize(value)
					};
					global::System.Numerics.Vector2[]? uv = mesh.Uv;
					item.Ta = ((uv != null) ? uv[num] : default(global::System.Numerics.Vector2));
					global::System.Numerics.Vector2[]? uv2 = mesh.Uv;
					item.Tb = ((uv2 != null) ? uv2[num2] : default(global::System.Numerics.Vector2));
					global::System.Numerics.Vector2[]? uv3 = mesh.Uv;
					item.Tc = ((uv3 != null) ? uv3[num3] : default(global::System.Numerics.Vector2));
					item.Pics = pics;
					item.Opaque = opaque;
					item.Removed = removed;
					list.Add(item);
				}
			}
		}
	}

	private static Dictionary<string, List<NightPic>> NightPictures(ArenaRecipe r, Func<string, byte[]?> image, Report rep)
	{
		Dictionary<string, List<NightPic>> dictionary = new Dictionary<string, List<NightPic>>(StringComparer.OrdinalIgnoreCase);
		foreach (var (key, arenaTexEdit2) in r.Textures)
		{
			int num;
			if (!(arenaTexEdit2.Mode == "fill"))
			{
				if (arenaTexEdit2.Mode == "tint")
				{
					(byte, byte, byte)? tuple = ParseHex(arenaTexEdit2.Color);
					if (tuple.HasValue)
					{
						(byte, byte, byte) valueOrDefault = tuple.GetValueOrDefault();
						num = ((Luma(valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3) < 32f) ? 1 : 0);
						goto IL_00a0;
					}
				}
				num = 0;
			}
			else
			{
				num = 1;
			}
			goto IL_00a0;
			IL_021e:
			NightPic nightPic2;
			string item;
			try
			{
				byte[] array = image(arenaTexEdit2.Image);
				if (array == null)
				{
					continue;
				}
				(nightPic2.Mask, nightPic2.W, nightPic2.H) = NightMask(array, arenaTexEdit2);
				goto IL_029a;
			}
			catch (Exception ex)
			{
				rep.Warnings.Add("ночные окна: картинка " + item + " - " + ex.Message);
			}
			continue;
			IL_00a0:
			bool flag = (byte)num != 0;
			if (!flag && (arenaTexEdit2.Mode != "image" || string.IsNullOrEmpty(arenaTexEdit2.Image)))
			{
				continue;
			}
			(string tex, string? owner) tuple3 = SplitKey(key);
			item = tuple3.tex;
			string item2 = tuple3.owner;
			double[] rect = arenaTexEdit2.Rect;
			double[] array2 = ((rect != null && rect.Length == 4 && (rect[0] > 0.01 || rect[1] > 0.01 || rect[2] < 0.99 || rect[3] < 0.99)) ? rect : new double[4] { 0.0, 0.0, 1.0, 1.0 });
			nightPic2 = new NightPic
			{
				Owner = item2,
				U0 = array2[0],
				V0 = array2[1],
				U1 = array2[2],
				V1 = array2[3]
			};
			bool num2;
			if (!flag)
			{
				int? tile = arenaTexEdit2.Tile;
				if (tile.HasValue && tile.GetValueOrDefault() > 0)
				{
					num2 = arenaTexEdit2.Over == true;
					goto IL_021c;
				}
				if (arenaTexEdit2.Over == true || arenaTexEdit2.Clear == true)
				{
					goto IL_021e;
				}
				double? scale = arenaTexEdit2.Scale;
				if (scale.HasValue)
				{
					double valueOrDefault2 = scale.GetValueOrDefault();
					if (valueOrDefault2 > 0.0)
					{
						num2 = valueOrDefault2 < 1.0;
						goto IL_021c;
					}
				}
			}
			goto IL_029a;
			IL_029a:
			if (!dictionary.TryGetValue(item, out var value))
			{
				value = (dictionary[item] = new List<NightPic>());
			}
			value.Add(nightPic2);
			continue;
			IL_021c:
			if (num2)
			{
				goto IL_021e;
			}
			goto IL_029a;
		}
		return dictionary;
	}

	private static NightPic[]? NightPicsFor(Dictionary<string, List<NightPic>> pics, HashSet<string> model, string tex)
	{
		if (!pics.TryGetValue(tex, out List<NightPic> value))
		{
			return null;
		}
		NightPic[] array = value.Where((NightPic p) => p.Owner != null && model.Contains(p.Owner)).ToArray();
		if (array.Length != 0)
		{
			return array;
		}
		NightPic[] array2 = value.Where((NightPic p) => p.Owner == null).ToArray();
		if (array2.Length == 0)
		{
			return null;
		}
		return array2;
	}

	private static (byte[] mask, int w, int h) NightMask(byte[] bytes, ArenaTexEdit e)
	{
		using MagickImage src = new MagickImage(bytes);
		double? aspect = e.Aspect;
		double num;
		if (aspect.HasValue)
		{
			double valueOrDefault = aspect.GetValueOrDefault();
			if (valueOrDefault > 0.05 && valueOrDefault < 20.0)
			{
				num = e.Aspect.Value;
				goto IL_0055;
			}
		}
		num = 1.0;
		goto IL_0055;
		IL_015b:
		ArenaTexEdit arenaTexEdit;
		ArenaTexEdit e2 = (ArenaTexEdit)arenaTexEdit;
		byte[] array;
		int num2;
		int num3;
		double num4;
		PictureOver(array, num2, 0, 0, num2, num3, src, e2, num4);
		byte[] array2 = new byte[num2 * num3];
		for (int i = 0; i < array2.Length; i++)
		{
			array2[i] = array[i * 4 + 3];
		}
		return (mask: array2, w: num2, h: num3);
		IL_0055:
		num4 = num;
		num2 = ((num4 >= 1.0) ? 128 : Math.Clamp((int)Math.Round(128.0 * num4), 8, 128));
		num3 = ((num4 >= 1.0) ? Math.Clamp((int)Math.Round(128.0 / num4), 8, 128) : 128);
		array = new byte[num2 * num3 * 4];
		if (e.Clear == true && e.Over != true)
		{
			int? tile = e.Tile;
			if (!tile.HasValue || tile.GetValueOrDefault() <= 0)
			{
				arenaTexEdit = new ArenaTexEdit
				{
					Mode = e.Mode,
					Image = e.Image,
					Fit = e.Fit,
					Aspect = e.Aspect,
					Orient = e.Orient,
					Scale = e.Scale,
					Over = true
				};
				goto IL_015b;
			}
		}
		arenaTexEdit = e;
		goto IL_015b;
	}

	private static NightPic StickerPic(byte[] bytes)
	{
		using MagickImage magickImage = new MagickImage(bytes);
		if (!magickImage.HasAlpha)
		{
			return new NightPic
			{
				U0 = 0.0,
				V0 = 0.0,
				U1 = 1.0,
				V1 = 1.0
			};
		}
		magickImage.Resize(new MagickGeometry(128u, 128u)
		{
			IgnoreAspectRatio = true
		});
		byte[] array = magickImage.GetPixels().ToByteArray(PixelMapping.BGRA) ?? Array.Empty<byte>();
		byte[] array2 = new byte[16384];
		for (int i = 0; i < array2.Length && i * 4 + 3 < array.Length; i++)
		{
			array2[i] = array[i * 4 + 3];
		}
		return new NightPic
		{
			U0 = 0.0,
			V0 = 0.0,
			U1 = 1.0,
			V1 = 1.0,
			Mask = array2,
			W = 128,
			H = 128
		};
	}

	private static bool NightRay(global::System.Numerics.Vector3 o, global::System.Numerics.Vector3 d, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, out float t, out global::System.Numerics.Vector3 bary)
	{
		t = 0f;
		bary = default;
		global::System.Numerics.Vector3 vector = b - a;
		global::System.Numerics.Vector3 vector2 = c - a;
		global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Cross(d, vector2);
		float num = global::System.Numerics.Vector3.Dot(vector, vector3);
		if (MathF.Abs(num) < 1E-12f)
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
		bary = new global::System.Numerics.Vector3(1f - num3 - num4, num3, num4);
		return t >= 0f;
	}

	internal static (byte[] Png, bool Cut)? CutoutTexture(byte[] imageBytes)
	{
		using MagickImage magickImage = new MagickImage(imageBytes);
		if (!HasAlpha(magickImage))
		{
			return null;
		}
		uint width = magickImage.Width;
		uint height = magickImage.Height;
		byte[] array = magickImage.GetPixels().ToByteArray(PixelMapping.RGBA) ?? throw new InvalidOperationException("картинка без пикселей");
		int num = (int)(width * height);
		bool[] array2 = new bool[num];
		int[] array3 = new int[num];
		int num2 = 0;
		int num3 = 0;
		for (int i = 0; i < num; i++)
		{
			bool flag = array[i * 4 + 3] >= 77;
			array[i * 4 + 3] = (byte)(flag ? byte.MaxValue : 0);
			if (flag)
			{
				array2[i] = true;
				array3[num3++] = i;
			}
		}
		bool item = num3 < num;
		while (num2 < num3)
		{
			int num4 = array3[num2++];
			int num5 = (int)(num4 % width);
			int num6 = (int)(num4 / width);
			for (int j = 0; j < 4; j++)
			{
				int num7 = num5 + j switch
				{
					1 => -1, 
					0 => 1, 
					_ => 0, 
				};
				int num8 = num6 + j switch
				{
					3 => -1, 
					2 => 1, 
					_ => 0, 
				};
				if (num7 >= 0 && num8 >= 0 && num7 < width && num8 < height)
				{
					int num9 = (int)(num8 * width + num7);
					if (!array2[num9])
					{
						array2[num9] = true;
						array[num9 * 4] = array[num4 * 4];
						array[num9 * 4 + 1] = array[num4 * 4 + 1];
						array[num9 * 4 + 2] = array[num4 * 4 + 2];
						array3[num3++] = num9;
					}
				}
			}
		}
		using MagickImage magickImage2 = new MagickImage();
		magickImage2.ReadPixels(array, new PixelReadSettings(width, height, StorageType.Char, PixelMapping.RGBA));
		magickImage2.Format = MagickFormat.Png;
		return (magickImage2.ToByteArray(), item);
	}

	internal static void CutoutShader(XmlElement sh)
	{
		((XmlElement)sh.SelectSingleNode("FileName")).InnerText = "cutout.sps";
		((XmlElement)sh.SelectSingleNode("RenderBucket")).SetAttribute("value", "3");
	}

	internal static List<int>[] BackFaceTriangles(IReadOnlyList<(float[] V, uint[] Idx)> groups, IReadOnlyList<bool> cut)
	{
		List<int>[] array = new List<int>[groups.Count];
		Dictionary<(long, long, long), int> dictionary = new Dictionary<(long, long, long), int>();
		int[][] array2 = new int[groups.Count][];
		List<global::System.Numerics.Vector3> list = new List<global::System.Numerics.Vector3>();
		for (int i = 0; i < groups.Count; i++)
		{
			float[] item = groups[i].V;
			int num = item.Length / 8;
			int[] array3 = (array2[i] = new int[num]);
			for (int j = 0; j < num; j++)
			{
				(long, long, long) key = ((long)Math.Round((double)item[j * 8] * 10000.0), (long)Math.Round((double)item[j * 8 + 1] * 10000.0), (long)Math.Round((double)item[j * 8 + 2] * 10000.0));
				if (!dictionary.TryGetValue(key, out var value))
				{
					value = (dictionary[key] = list.Count);
					list.Add(new global::System.Numerics.Vector3(item[j * 8], item[j * 8 + 1], item[j * 8 + 2]));
				}
				array3[j] = value;
			}
		}
		int[] parent = new int[list.Count];
		for (int k = 0; k < parent.Length; k++)
		{
			parent[k] = k;
		}
		List<(int, int, int, int, int)> list2 = new List<(int, int, int, int, int)>();
		Dictionary<(int, int), int> dictionary2 = new Dictionary<(int, int), int>();
		for (int l = 0; l < groups.Count; l++)
		{
			array[l] = new List<int>();
			uint[] item2 = groups[l].Idx;
			int[] array4 = array2[l];
			for (int m = 0; m + 2 < item2.Length; m += 3)
			{
				if (item2[m] >= array4.Length || item2[m + 1] >= array4.Length || item2[m + 2] >= array4.Length)
				{
					continue;
				}
				int num2 = array4[item2[m]];
				int num3 = array4[item2[m + 1]];
				int num4 = array4[item2[m + 2]];
				if (num2 != num3 && num3 != num4 && num2 != num4)
				{
					list2.Add((l, m / 3, num2, num3, num4));
					parent[Find(num3)] = Find(num2);
					parent[Find(num4)] = Find(num2);
					(int, int)[] array5 = new (int, int)[3]
					{
						(num2, num3),
						(num3, num4),
						(num4, num2)
					};
					foreach ((int, int) key2 in array5)
					{
						dictionary2[key2] = dictionary2.GetValueOrDefault(key2) + 1;
					}
				}
			}
		}
		Dictionary<int, bool> dictionary3 = new Dictionary<int, bool>();
		Dictionary<int, global::System.Numerics.Vector3> dictionary4 = new Dictionary<int, global::System.Numerics.Vector3>();
		Dictionary<int, double> dictionary5 = new Dictionary<int, double>();
		foreach (var item9 in list2)
		{
			int item3 = item9.Item1;
			int item4 = item9.Item3;
			int item5 = item9.Item4;
			int item6 = item9.Item5;
			int key3 = Find(item4);
			bool value2 = dictionary3.GetValueOrDefault(key3) || cut[item3] || dictionary2.GetValueOrDefault((item4, item5)) != 1 || dictionary2.GetValueOrDefault((item5, item4)) != 1 || dictionary2.GetValueOrDefault((item5, item6)) != 1 || dictionary2.GetValueOrDefault((item6, item5)) != 1 || dictionary2.GetValueOrDefault((item6, item4)) != 1 || dictionary2.GetValueOrDefault((item4, item6)) != 1;
			dictionary3[key3] = value2;
			if (!dictionary4.TryGetValue(key3, out var value3))
			{
				value3 = (dictionary4[key3] = list[item4]);
			}
			global::System.Numerics.Vector3 vector2 = list[item4] - value3;
			global::System.Numerics.Vector3 vector3 = list[item5] - value3;
			global::System.Numerics.Vector3 vector4 = list[item6] - value3;
			dictionary5[key3] = dictionary5.GetValueOrDefault(key3) + (double)vector2.X * ((double)vector3.Y * (double)vector4.Z - (double)vector3.Z * (double)vector4.Y) - (double)vector2.Y * ((double)vector3.X * (double)vector4.Z - (double)vector3.Z * (double)vector4.X) + (double)vector2.Z * ((double)vector3.X * (double)vector4.Y - (double)vector3.Y * (double)vector4.X);
		}
		foreach (var item10 in list2)
		{
			int item7 = item10.Item1;
			int item8 = item10.Item2;
			int key4 = Find(item10.Item3);
			if (dictionary3[key4] || dictionary5[key4] <= 0.0)
			{
				array[item7].Add(item8);
			}
		}
		return array;
		int Find(int x)
		{
			while (parent[x] != x)
			{
				parent[x] = parent[parent[x]];
				x = parent[x];
			}
			return x;
		}
	}

	internal static (float[] V, uint[] Idx) BackFaceCopy(float[] v, uint[] idx, IReadOnlyList<int> tris)
	{
		Dictionary<uint, global::System.Numerics.Vector3> face = new Dictionary<uint, global::System.Numerics.Vector3>();
		foreach (int tri in tris)
		{
			int num = tri * 3;
			global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Cross(P(idx[num + 1]) - P(idx[num]), P(idx[num + 2]) - P(idx[num]));
			for (int i = 0; i < 3; i++)
			{
				face[idx[num + i]] = face.GetValueOrDefault(idx[num + i]) + vector;
			}
		}
		Dictionary<uint, uint> map = new Dictionary<uint, uint>();
		List<float> nv = new List<float>(tris.Count * 3 * 8);
		uint[] array = new uint[tris.Count * 3];
		for (int j = 0; j < tris.Count; j++)
		{
			int num2 = tris[j] * 3;
			array[j * 3] = Vert(idx[num2]);
			array[j * 3 + 1] = Vert(idx[num2 + 2]);
			array[j * 3 + 2] = Vert(idx[num2 + 1]);
		}
		return (V: nv.ToArray(), Idx: array);
		global::System.Numerics.Vector3 P(uint num3)
		{
			return new global::System.Numerics.Vector3(v[num3 * 8], v[num3 * 8 + 1], v[num3 * 8 + 2]);
		}
		uint Vert(uint num3)
		{
			if (map.TryGetValue(num3, out var value))
			{
				return value;
			}
			value = (uint)(nv.Count / 8);
			int num4 = (int)(num3 * 8);
			global::System.Numerics.Vector3 valueOrDefault = face.GetValueOrDefault(num3);
			valueOrDefault = ((valueOrDefault.LengthSquared() > 1E-20f) ? global::System.Numerics.Vector3.Normalize(valueOrDefault) : global::System.Numerics.Vector3.Zero);
			global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(v[num4 + 3], v[num4 + 4], v[num4 + 5]);
			global::System.Numerics.Vector3 vector3 = ((global::System.Numerics.Vector3.Dot(vector2, valueOrDefault) >= 0f) ? (-vector2) : vector2);
			global::System.Numerics.Vector3 vector4 = P(num3) - valueOrDefault * 0.001f;
			nv.Add(vector4.X);
			nv.Add(vector4.Y);
			nv.Add(vector4.Z);
			nv.Add(vector3.X);
			nv.Add(vector3.Y);
			nv.Add(vector3.Z);
			nv.Add(v[num4 + 6]);
			nv.Add(v[num4 + 7]);
			map[num3] = value;
			return value;
		}
	}

	public static bool IsOwnModelWarning(string w)
	{
		if (!w.Contains("своя модель", StringComparison.Ordinal) && !w.Contains("своей модели", StringComparison.Ordinal) && !w.Contains("некуда поставить модель", StringComparison.Ordinal))
		{
			return w.Contains("занято в основе", StringComparison.Ordinal);
		}
		return true;
	}

	private static string ModelVertexText(float[] w)
	{
		StringBuilder stringBuilder = new StringBuilder("\n");
		for (int i = 0; i + 7 < w.Length; i += 8)
		{
			stringBuilder.Append(F(w[i])).Append(' ').Append(F(w[i + 1]))
				.Append(' ')
				.Append(F(w[i + 2]))
				.Append("   ")
				.Append(F(w[i + 3]))
				.Append(' ')
				.Append(F(w[i + 4]))
				.Append(' ')
				.Append(F(w[i + 5]))
				.Append("   255 255 255 255   ")
				.Append(F(w[i + 6]))
				.Append(' ')
				.Append(F(w[i + 7]))
				.Append('\n');
		}
		return stringBuilder.ToString();
		static string F(float x)
		{
			return x.ToString("0.#####", CultureInfo.InvariantCulture);
		}
	}

	private static string ModelIndexText(uint[] idx)
	{
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = 0; i + 2 < idx.Length; i += 3)
		{
			if (i > 0)
			{
				stringBuilder.Append(' ');
			}
			stringBuilder.Append(idx[i]).Append(' ').Append(idx[i + 1])
				.Append(' ')
				.Append(idx[i + 2]);
		}
		return stringBuilder.ToString();
	}

	public static int BuildPlaceLods(ArenaBase b, ArenaRecipe r, Func<string, byte[]?> image, string outDir, Report rep, Action<string>? log = null, bool split = false)
	{
		if (b.IsArena)
		{
			return 0;
		}
		string coreDir = Path.GetDirectoryName(b.RpfPath) ?? "";
		MappingLodBaker.LodIndex lodIndex = MappingLodBaker.ReadIndex(coreDir);
		if (lodIndex != null)
		{
			List<MappingLodBaker.LodRef> lods = lodIndex.Lods;
			if (lods != null && lods.Count > 0)
			{
				List<(ModelMesh, global::System.Numerics.Vector3, byte[])> list = new List<(ModelMesh, global::System.Numerics.Vector3, byte[])>();
				foreach (ArenaAdd item5 in new ArenaRecipe
				{
					Stickers = r.Stickers
				}.StickerAdds())
				{
					double[] at = item5.At;
					if (at == null || at.Length != 3)
					{
						continue;
					}
					global::System.Numerics.Vector3 at2 = new global::System.Numerics.Vector3((float)item5.At[0], (float)item5.At[1], (float)item5.At[2]);
					if (FloorRoom(b, at2).HasValue)
					{
						continue;
					}
					foreach (var (arenaAdd, item) in new (ArenaAdd, global::System.Numerics.Vector3)[1] { (item5, at2) }.Concat(from l in (item5.Layers ?? new List<ArenaAdd>()).Where((ArenaAdd l) =>
						{
							double[] at3 = l.At;
							return at3 != null && at3.Length == 3;
						})
						select (l: l, at2 + new global::System.Numerics.Vector3((float)l.At[0], (float)l.At[1], (float)l.At[2]))))
					{
						try
						{
							byte[] array = image(arenaAdd.Mesh);
							if (array != null && arenaAdd.Textures.Count != 0)
							{
								byte[] array2 = image(arenaAdd.Textures[0]);
								if (array2 != null)
								{
									list.Add((ReadModelMesh(array), item, array2));
								}
							}
						}
						catch (Exception ex)
						{
							rep.Warnings.Add("lod: наклейка " + arenaAdd.Name + " - " + ex.Message);
						}
					}
				}
				HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				foreach (string key in r.Textures.Keys)
				{
					(string tex, string? owner) tuple2 = SplitKey(key);
					var (item2, _) = tuple2;
					if (tuple2.owner == null)
					{
						hashSet.Add(item2);
					}
				}
				foreach (string key2 in r.Palettes.Keys)
				{
					(string tex, string? owner) tuple4 = SplitKey(key2);
					var (item3, _) = tuple4;
					if (tuple4.owner == null)
					{
						hashSet.Add(item3);
					}
				}
				(List<MappingLodBaker.LodRef>, List<ArenaEntity>, List<(string, bool)>) tuple6 = InteriorStubs(b, lodIndex, outDir, rep, log);
				int result = 0;
				bool flag = false;
				try
				{
					result = MappingLodBaker.Bake(b, coreDir, outDir, rep, log, list, upscale: true, split, 2f, hashSet, 6f, tuple6.Item1, tuple6.Item2);
				}
				catch (Exception ex2)
				{
					rep.Warnings.Add("дальние модели места: " + ex2.Message);
					log?.Invoke(ex2.ToString());
					flag = true;
				}
				foreach (var item6 in tuple6.Item3)
				{
					string name = item6.Item1;
					bool item4 = item6.Item2;
					string path = Path.Combine(outDir, name + ".ydd");
					bool flag2 = rep.Files.Contains(name + ".ydd", StringComparer.OrdinalIgnoreCase);
					if (flag2 & item4)
					{
						rep.Files.RemoveAll((string text) => text.Equals(name + ".ydd", StringComparison.OrdinalIgnoreCase));
						try
						{
							File.WriteAllBytes(Path.Combine(outDir, name + ".ydr"), MappingPlaceLods.YddAsYdr(File.ReadAllBytes(path)));
							if (!rep.Files.Contains(name + ".ydr", StringComparer.OrdinalIgnoreCase))
							{
								rep.Files.Add(name + ".ydr");
							}
							log?.Invoke("lod: заглушка интерьера " + name + ".ydr запечена");
						}
						catch (Exception ex3)
						{
							rep.Warnings.Add("lod: " + name + ".ydr - " + ex3.Message);
						}
					}
					if (!flag2 | item4)
					{
						File.Delete(path);
					}
				}
				if (flag)
				{
					return 0;
				}
				foreach (string f in rep.Files.Where((string text) => text.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)).ToList())
				{
					if (File.Exists(Path.Combine(outDir, "miami_" + f)) && lodIndex.Lods.Any((MappingLodBaker.LodRef l) => (l.Txd + ".ytd").Equals(f, StringComparison.OrdinalIgnoreCase)))
					{
						File.Delete(Path.Combine(outDir, f));
						rep.Files.Remove(f);
					}
				}
				{
					foreach (string name2 in lodIndex.Ydr)
					{
						string path2 = Path.Combine(outDir, name2 + ".ydd");
						if (!File.Exists(path2))
						{
							continue;
						}
						rep.Files.RemoveAll((string text) => text.Equals(name2 + ".ydd", StringComparison.OrdinalIgnoreCase));
						try
						{
							File.WriteAllBytes(Path.Combine(outDir, name2 + ".ydr"), MappingPlaceLods.YddAsYdr(File.ReadAllBytes(path2)));
							if (!rep.Files.Contains(name2 + ".ydr", StringComparer.OrdinalIgnoreCase))
							{
								rep.Files.Add(name2 + ".ydr");
							}
						}
						catch (Exception ex4)
						{
							rep.Warnings.Add("lod: " + name2 + ".ydr - " + ex4.Message);
						}
						File.Delete(path2);
					}
					return result;
				}
			}
		}
		return 0;
	}

	private static float Half(CBaseArchetypeDef bd)
	{
		return new global::System.Numerics.Vector3(bd.bbMax.X - bd.bbMin.X, bd.bbMax.Y - bd.bbMin.Y, bd.bbMax.Z - bd.bbMin.Z).Length() / 2f;
	}

	internal static (List<MappingLodBaker.LodRef> refs, List<ArenaEntity> inner, List<(string name, bool ydr)> files) InteriorStubs(ArenaBase b, MappingLodBaker.LodIndex ix, string outDir, Report rep, Action<string>? log = null)
	{
		List<MappingLodBaker.LodRef> list = new List<MappingLodBaker.LodRef>();
		List<ArenaEntity> list2 = new List<ArenaEntity>();
		List<(string, bool)> list3 = new List<(string, bool)>();
		List<string> list4 = b.Files.Keys.Where((string f) => f.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase) && !b.IsOutsideSource(f)).ToList();
		Dictionary<uint, string> dictionary = new Dictionary<uint, string>();
		foreach (string item in list4)
		{
			dictionary.TryAdd(JenkHash.GenHash(Path.GetFileNameWithoutExtension(item).ToLowerInvariant()), item);
		}
		Dictionary<string, YmapFile?> cache = new Dictionary<string, YmapFile>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item2 in list4)
		{
			YmapFile ymapFile = Load(item2);
			if (ymapFile == null)
			{
				continue;
			}
			YmapEntityDef[] array = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
			foreach (YmapEntityDef ymapEntityDef in array)
			{
				CEntityDef d = ymapEntityDef._CEntityDef;
				if (ymapEntityDef.MloInstance == null || d.parentIndex < 0)
				{
					continue;
				}
				string text;
				if ((ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>()).Any((YmapEntityDef x) => x._CEntityDef.lodLevel == d.lodLevel + 1))
				{
					text = item2;
				}
				else
				{
					text = (dictionary.TryGetValue(ymapFile._CMapData.parent, out var value) ? value : null);
				}
				if (text == null)
				{
					continue;
				}
				YmapFile ymapFile2 = Load(text);
				if (ymapFile2 == null)
				{
					continue;
				}
				YmapEntityDef ymapEntityDef2 = ymapFile2.AllEntities?.ElementAtOrDefault(d.parentIndex);
				if (ymapEntityDef2 == null)
				{
					continue;
				}
				CEntityDef pd = ymapEntityDef2._CEntityDef;
				if (pd.lodLevel == rage__eLodType.LODTYPES_DEPTH_HD || ix.Lods.Any((MappingLodBaker.LodRef r) => r.Hash == pd.archetypeName.Hash) || !b.Archetypes.TryGetValue(pd.archetypeName.Hash, out Archetype value2))
				{
					continue;
				}
				CBaseArchetypeDef baseArchetypeDef = value2._BaseArchetypeDef;
				string text2 = b.NameOf(pd.archetypeName.Hash);
				string text3 = ((baseArchetypeDef.drawableDictionary.Hash != 0) ? b.NameOf(baseArchetypeDef.drawableDictionary.Hash) : b.NameOf(baseArchetypeDef.assetName.Hash));
				if (text3.StartsWith("0x", StringComparison.Ordinal))
				{
					text3 = text2;
				}
				if (text3.StartsWith("0x", StringComparison.Ordinal) || !hashSet.Add(text3 + "|" + pd.archetypeName.Hash))
				{
					continue;
				}
				ArenaMlo arenaMlo = b.Mlos.FirstOrDefault((ArenaMlo m) => m.Placed && JenkHash.GenHash(m.Name.ToLowerInvariant()) == d.archetypeName.Hash && global::System.Numerics.Vector3.Distance(m.Position, new global::System.Numerics.Vector3(d.position.X, d.position.Y, d.position.Z)) < 1f);
				if (arenaMlo == null)
				{
					continue;
				}
				List<ArenaEntity> list5 = arenaMlo.Entities.Where((ArenaEntity x) => !MappingLodBaker.IsDoor(x) && b.HasModel(x.Archetype) && b.Archetypes.TryGetValue(x.ArchetypeHash, out Archetype value3) && Math.Max(value3._BaseArchetypeDef.bsRadius, Half(value3._BaseArchetypeDef)) >= 3f).ToList();
				if (list5.Count == 0)
				{
					continue;
				}
				bool flag = baseArchetypeDef.drawableDictionary.Hash == 0;
				string path = Path.Combine(outDir, text3 + ".ydd");
				try
				{
					if (flag)
					{
						byte[] array2 = (File.Exists(Path.Combine(outDir, text3 + ".ydr")) ? File.ReadAllBytes(Path.Combine(outDir, text3 + ".ydr")) : b.Read(text3 + ".ydr"));
						if (array2 == null)
						{
							continue;
						}
						File.WriteAllBytes(path, MappingPlaceLods.YdrAsYdd(array2, text2.ToLowerInvariant()));
						list3.Add((text3, true));
					}
					else if (!File.Exists(path))
					{
						byte[] array3 = b.Read(text3 + ".ydd");
						if (array3 == null)
						{
							continue;
						}
						File.WriteAllBytes(path, array3);
						list3.Add((text3, false));
					}
				}
				catch (Exception ex)
				{
					rep.Warnings.Add("lod: заглушка " + text2 + " - " + ex.Message);
					continue;
				}
				list.Add(new MappingLodBaker.LodRef
				{
					Hash = pd.archetypeName.Hash,
					Level = 1,
					Ydd = text3,
					Txd = b.NameOf(baseArchetypeDef.textureDictionary.Hash),
					P = new float[3]
					{
						pd.position.X,
						pd.position.Y,
						pd.position.Z
					},
					Q = new float[4]
					{
						pd.rotation.X,
						pd.rotation.Y,
						pd.rotation.Z,
						pd.rotation.W
					},
					S = new float[3] { pd.scaleXY, pd.scaleXY, pd.scaleZ },
					Of = list5.Select((ArenaEntity x) => x.Archetype).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
				});
				list2.AddRange(list5);
				if (log != null)
				{
					DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(48, 5);
					defaultInterpolatedStringHandler.AppendLiteral("lod: заглушка интерьера ");
					defaultInterpolatedStringHandler.AppendFormatted(arenaMlo.Name);
					defaultInterpolatedStringHandler.AppendLiteral(" - ");
					defaultInterpolatedStringHandler.AppendFormatted(text2);
					defaultInterpolatedStringHandler.AppendLiteral(" (");
					defaultInterpolatedStringHandler.AppendFormatted(text3);
					defaultInterpolatedStringHandler.AppendFormatted(flag ? ".ydr" : ".ydd");
					defaultInterpolatedStringHandler.AppendLiteral("), ближних моделей ");
					defaultInterpolatedStringHandler.AppendFormatted(list[list.Count - 1].Of.Count);
					log(defaultInterpolatedStringHandler.ToStringAndClear());
				}
			}
		}
		return (refs: list, inner: list2, files: list3);
		YmapFile? Load(string name)
		{
			if (cache.TryGetValue(name, out YmapFile value3))
			{
				return value3;
			}
			try
			{
				value3 = b.LoadYmap(name);
			}
			catch
			{
				value3 = null;
			}
			return cache[name] = value3;
		}
	}

	internal static Func<ArenaEntity, float> EntityLodDists(ArenaBase b)
	{
		List<(uint arch, global::System.Numerics.Vector3 pos, float lod)> outdoor = null;
		return (ArenaEntity e) =>
		{
			if (!e.Mlo.Equals("exterior", StringComparison.OrdinalIgnoreCase))
			{
				ArenaMlo arenaMlo = b.Mlos.FirstOrDefault((ArenaMlo m) => m.Name.Equals(e.Mlo, StringComparison.OrdinalIgnoreCase));
				if (arenaMlo == null || !b.Archetypes.TryGetValue(JenkHash.GenHash(e.Mlo.ToLowerInvariant()), out Archetype value) || !(value is MloArchetype mloArchetype))
				{
					return 0f;
				}
				global::System.Numerics.Vector3 value2 = global::System.Numerics.Vector3.Transform(e.Position - arenaMlo.Position, global::System.Numerics.Quaternion.Conjugate(arenaMlo.Orientation));
				foreach (CEntityDef item in (mloArchetype.entities ?? Array.Empty<MCEntityDef>()).Select((MCEntityDef x) => x._Data).Concat((mloArchetype.entitySets ?? Array.Empty<MCMloEntitySet>()).SelectMany((MCMloEntitySet s) => (s.Entities ?? Array.Empty<MCEntityDef>()).Select((MCEntityDef x) => x._Data))))
				{
					if (item.archetypeName.Hash == e.ArchetypeHash && global::System.Numerics.Vector3.Distance(new global::System.Numerics.Vector3(item.position.X, item.position.Y, item.position.Z), value2) < 0.05f)
					{
						return item.lodDist;
					}
				}
				return 0f;
			}
			if (outdoor == null)
			{
				outdoor = new List<(uint, global::System.Numerics.Vector3, float)>();
				foreach (string item2 in b.Files.Keys.Where((string f) => f.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase)).ToList())
				{
					YmapFile ymapFile;
					try
					{
						ymapFile = b.LoadYmap(item2);
					}
					catch
					{
						continue;
					}
					YmapEntityDef[] array = ymapFile?.AllEntities ?? Array.Empty<YmapEntityDef>();
					foreach (YmapEntityDef ymapEntityDef in array)
					{
						if (ymapEntityDef.MloInstance == null)
						{
							CEntityDef cEntityDef = ymapEntityDef._CEntityDef;
							outdoor.Add((cEntityDef.archetypeName.Hash, new global::System.Numerics.Vector3(cEntityDef.position.X, cEntityDef.position.Y, cEntityDef.position.Z), cEntityDef.lodDist));
						}
					}
				}
			}
			foreach (var (num2, value3, result) in outdoor)
			{
				if (num2 == e.ArchetypeHash && global::System.Numerics.Vector3.Distance(value3, e.Position) < 0.05f)
				{
					return result;
				}
			}
			return 0f;
		};
	}

	internal static (ArenaMlo mlo, int room)? RoomAfterMove(ArenaBase b, global::System.Numerics.Vector3 from, global::System.Numerics.Vector3 to)
	{
		var (arenaMlo, num) = PlaceOf(b, to);
		if (arenaMlo == null)
		{
			return null;
		}
		var (arenaMlo2, num2) = PlaceOf(b, from);
		if (arenaMlo2 == arenaMlo && num2 == num)
		{
			return null;
		}
		return (arenaMlo, num);
	}

	private static void SetEntityRoom(XmlElement mloItem, XmlElement en, int room)
	{
		if (!(en.ParentNode is XmlElement xmlElement))
		{
			return;
		}
		int idx = xmlElement.SelectNodes("Item").Cast<XmlElement>().ToList()
			.IndexOf(en);
		if (idx < 0)
		{
			return;
		}
		if (xmlElement.ParentNode == mloItem)
		{
			List<XmlElement> list = mloItem.SelectNodes("rooms/Item").Cast<XmlElement>().ToList();
			if (room < 0 || room >= list.Count || !(list[room].SelectSingleNode("attachedObjects") is XmlElement xmlElement2))
			{
				return;
			}
			UnclosePortals(mloItem, idx);
			foreach (XmlElement item in mloItem.SelectNodes("rooms/Item/attachedObjects|portals/Item/attachedObjects").Cast<XmlElement>())
			{
				string[] source = item.InnerText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
				if (Enumerable.Contains(source, Id(idx)))
				{
					item.InnerText = string.Join(" ", source.Where((string x) => x != Id(idx)));
				}
			}
			xmlElement2.InnerText = (xmlElement2.InnerText.Trim() + " " + Id(idx)).Trim();
		}
		else if (xmlElement.ParentNode is XmlElement xmlElement3 && xmlElement3.SelectSingleNode("locations") is XmlElement xmlElement4)
		{
			string[] array = xmlElement4.InnerText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			if (idx < array.Length)
			{
				array[idx] = Id(room);
				xmlElement4.InnerText = string.Join(" ", array);
			}
		}
		static string Id(int i)
		{
			return i.ToString(CultureInfo.InvariantCulture);
		}
	}

	private static bool MoveToMlo(ArenaBase b, YtypDocs docs, XmlElement en, ArenaMlo to, int room, global::System.Numerics.Vector3 world, global::System.Numerics.Quaternion ori, float sxy, float sz, string outDir, Report rep, string seed)
	{
		uint num = JenkHash.GenHash(to.Name.ToLowerInvariant());
		if (!b.Archetypes.TryGetValue(num, out Archetype value) || value.Ytyp == null)
		{
			return false;
		}
		XmlDocument xmlDocument = docs.Edit(value.Ytyp);
		XmlElement xmlElement = FindArchetype(xmlDocument, num);
		if (xmlElement == null || !(xmlElement.SelectSingleNode("entities") is XmlElement xmlElement2))
		{
			return false;
		}
		List<XmlElement> list = xmlElement.SelectNodes("rooms/Item").Cast<XmlElement>().ToList();
		if (room < 0 || room >= list.Count || !(list[room].SelectSingleNode("attachedObjects") is XmlElement xmlElement3))
		{
			return false;
		}
		if (!EnsureVoidArchetype(b, docs, outDir, rep))
		{
			return false;
		}
		int count = xmlElement2.SelectNodes("Item").Count;
		XmlElement xmlElement4 = (XmlElement)xmlDocument.ImportNode(en, deep: true);
		global::System.Numerics.Vector3 pos = global::System.Numerics.Vector3.Transform(world - to.Position, global::System.Numerics.Quaternion.Conjugate(to.Orientation));
		global::System.Numerics.Quaternion value2 = global::System.Numerics.Quaternion.Normalize(global::System.Numerics.Quaternion.Conjugate(to.Orientation) * ori);
		WritePose(xmlElement4, pos, global::System.Numerics.Quaternion.Conjugate(value2), sxy, sz);
		if (xmlElement4.SelectSingleNode("guid") is XmlElement xmlElement5)
		{
			xmlElement5.SetAttribute("value", JenkHash.GenHash(("move|" + seed).ToLowerInvariant()).ToString(CultureInfo.InvariantCulture));
		}
		xmlElement2.AppendChild(xmlElement4);
		xmlElement3.InnerText = (xmlElement3.InnerText.Trim() + " " + count.ToString(CultureInfo.InvariantCulture)).Trim();
		if (en.SelectSingleNode("archetypeName") is XmlElement xmlElement6)
		{
			xmlElement6.InnerText = "miami_void";
		}
		NotADoor(en);
		return true;
	}

	private static bool EnsureVoidArchetype(ArenaBase b, YtypDocs docs, string outDir, Report rep)
	{
		uint vh = JenkHash.GenHash("miami_void");
		XmlElement v;
		if (!docs.Documents().Any((XmlDocument d) => FindArchetype(d, vh) != null))
		{
			XmlDocument xmlDocument = PropsYtyp(b, docs);
			v = ((xmlDocument == null) ? null : NewArchetypeItem(xmlDocument, "miami_void"));
			if (v == null)
			{
				rep.Warnings.Add("нет ytyp предметов - перенести в другой интерьер нельзя");
				return false;
			}
			Val("lodDist", "30");
			Val("flags", "0");
			Val("specialAttribute", "0");
			Val("hdTextureDist", "5");
			Val("bsRadius", "0.02");
			Vec("bbMin", "-0.01", "-0.01", "-0.01");
			Vec("bbMax", "0.01", "0.01", "0.01");
			Vec("bsCentre", "0", "0", "0");
		}
		string text = "miami_void.ydr";
		if (!File.Exists(Path.Combine(outDir, text)))
		{
			File.WriteAllBytes(Path.Combine(outDir, text), StubYdr());
		}
		if (!rep.Files.Contains(text, StringComparer.OrdinalIgnoreCase))
		{
			rep.Files.Add(text);
		}
		return true;
		void Val(string tag, string val)
		{
			if (v.SelectSingleNode(tag) is XmlElement xmlElement)
			{
				xmlElement.SetAttribute("value", val);
			}
		}
		void Vec(string tag, string x, string y, string z)
		{
			if (v.SelectSingleNode(tag) is XmlElement xmlElement)
			{
				xmlElement.SetAttribute("x", x);
				xmlElement.SetAttribute("y", y);
				xmlElement.SetAttribute("z", z);
			}
		}
	}

	public static (ArenaMlo? mlo, int room)? FloorRoom(ArenaBase b, global::System.Numerics.Vector3 world)
	{
		(ArenaMlo, int, float)? tuple = null;
		foreach (ArenaMlo item2 in b.Mlos.Where((ArenaMlo x) => x.Placed))
		{
			FloorTris floorTris = FloorsOf(b, item2);
			if (floorTris == null)
			{
				continue;
			}
			global::System.Numerics.Vector3 o = global::System.Numerics.Vector3.Transform(world - item2.Position, global::System.Numerics.Quaternion.Conjugate(item2.Orientation)) + new global::System.Numerics.Vector3(0f, 0f, 0.5f);
			foreach (var (a, b2, c, item) in floorTris.Tris)
			{
				if (DownHit(o, a, b2, c, out var t) && t <= 15f && (!tuple.HasValue || t < tuple.Value.Item3))
				{
					tuple = (item2, item, t);
				}
			}
		}
		if (tuple.HasValue)
		{
			(ArenaMlo, int, float) valueOrDefault = tuple.GetValueOrDefault();
			if (valueOrDefault.Item2 <= 0 || valueOrDefault.Item2 >= valueOrDefault.Item1.Rooms.Count || valueOrDefault.Item1.Rooms[valueOrDefault.Item2].Name.Equals("limbo", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			return (valueOrDefault.Item1, valueOrDefault.Item2);
		}
		return null;
	}

	private static bool DownHit(global::System.Numerics.Vector3 o, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, out float t)
	{
		t = 0f;
		float num = (b.Y - c.Y) * (a.X - c.X) + (c.X - b.X) * (a.Y - c.Y);
		if (Math.Abs(num) < 1E-09f)
		{
			return false;
		}
		float num2 = ((b.Y - c.Y) * (o.X - c.X) + (c.X - b.X) * (o.Y - c.Y)) / num;
		float num3 = ((c.Y - a.Y) * (o.X - c.X) + (a.X - c.X) * (o.Y - c.Y)) / num;
		float num4 = 1f - num2 - num3;
		if (num2 < -1E-05f || num3 < -1E-05f || num4 < -1E-05f)
		{
			return false;
		}
		t = o.Z - (num2 * a.Z + num3 * b.Z + num4 * c.Z);
		return t >= 0f;
	}

	private static FloorTris? FloorsOf(ArenaBase b, ArenaMlo m)
	{
		Dictionary<string, FloorTris> value = FloorCache.GetValue(b, (ArenaBase _) => new Dictionary<string, FloorTris>(StringComparer.OrdinalIgnoreCase));
		lock (value)
		{
			if (value.TryGetValue(m.Name, out var value2))
			{
				return value2;
			}
			FloorTris floorTris = null;
			try
			{
				byte[] array = b.Read(m.Name + ".ybn");
				if (array != null)
				{
					YbnFile ybnFile = new YbnFile();
					ybnFile.Load(array);
					floorTris = new FloorTris();
					CollectFloors(ybnFile.Bounds, null, floorTris);
					if (floorTris.Tris.Count == 0)
					{
						floorTris = null;
					}
				}
			}
			catch
			{
				floorTris = null;
			}
			value[m.Name] = floorTris;
			return floorTris;
		}
	}

	private static void CollectFloors(Bounds? bounds, Matrix? xf, FloorTris ft)
	{
		if (bounds is BoundComposite { Children: var children } boundComposite)
		{
			Bounds[] array = children?.data_items;
			if (array == null)
			{
				return;
			}
			for (int i = 0; i < array.Length; i++)
			{
				Matrix? xf2 = ((boundComposite.ChildrenTransformation1 != null && i < boundComposite.ChildrenTransformation1.Length) ? new Matrix?(boundComposite.ChildrenTransformation1[i].ToMatrix()) : ((Matrix?)null));
				if (array[i] != null)
				{
					CollectFloors(array[i], xf2, ft);
				}
			}
		}
		else
		{
			if (!(bounds is BoundGeometry boundGeometry))
			{
				return;
			}
			BoundPolygon[] array2 = boundGeometry.Polygons ?? Array.Empty<BoundPolygon>();
			for (int j = 0; j < array2.Length; j++)
			{
				if (array2[j] is BoundPolygonTriangle { Vertex1: var vector, Vertex2: var vector2, Vertex3: var vector3 } boundPolygonTriangle)
				{
					if (xf.HasValue)
					{
						vector = SharpDX.Vector3.TransformCoordinate(vector, xf.Value);
						vector2 = SharpDX.Vector3.TransformCoordinate(vector2, xf.Value);
						vector3 = SharpDX.Vector3.TransformCoordinate(vector3, xf.Value);
					}
					SharpDX.Vector3 vector4 = SharpDX.Vector3.Cross(vector2 - vector, vector3 - vector);
					float num = vector4.Length();
					if (!(num < 1E-08f) && !(Math.Abs(vector4.Z) / num < 0.5f))
					{
						ft.Tris.Add((new global::System.Numerics.Vector3(vector.X, vector.Y, vector.Z), new global::System.Numerics.Vector3(vector2.X, vector2.Y, vector2.Z), new global::System.Numerics.Vector3(vector3.X, vector3.Y, vector3.Z), boundPolygonTriangle.Material.RoomId));
					}
				}
			}
		}
	}

	internal static int BuildSignLetters(ArenaBase b, Dictionary<string, ArenaSignLetters> signs, Func<string, byte[]?> image, Func<string, byte[]?> read, HashSet<string> hidden, string outDir, Report rep)
	{
		Dictionary<string, List<(int, TextMesh)>> dictionary = new Dictionary<string, List<(int, TextMesh)>>(StringComparer.OrdinalIgnoreCase);
		string key;
		foreach (KeyValuePair<string, ArenaSignLetters> sign in signs)
		{
			sign.Deconstruct(out key, out var value);
			string text = key;
			foreach (ArenaSignPart item in value.Parts ?? new List<ArenaSignPart>())
			{
				if (string.IsNullOrEmpty(item.Arch) || string.IsNullOrEmpty(item.Geo))
				{
					continue;
				}
				byte[] array = image(item.Geo);
				if (array == null)
				{
					rep.Warnings.Add("нет сетки букв вывески " + text);
					continue;
				}
				if (!dictionary.TryGetValue(item.Arch, out var value2))
				{
					value2 = (dictionary[item.Arch] = new List<(int, TextMesh)>());
				}
				value2.Add((item.Mesh, ReadTextMesh(array)));
			}
		}
		int num = 0;
		foreach (KeyValuePair<string, List<(int, TextMesh)>> item2 in dictionary)
		{
			item2.Deconstruct(out key, out var value3);
			string text2 = key;
			List<(int, TextMesh)> list2 = value3;
			if (hidden.Contains(text2))
			{
				continue;
			}
			string text3 = text2 + ".ydr";
			if (!b.Has(text3))
			{
				rep.Warnings.Add("модели " + text2 + " нет в основе - свои буквы вывески не встанут");
				continue;
			}
			string path = Path.Combine(outDir, text3);
			byte[] array2 = (File.Exists(path) ? File.ReadAllBytes(path) : read(text3));
			if (array2 == null)
			{
				rep.Warnings.Add("не прочитан " + text3);
				continue;
			}
			try
			{
				File.WriteAllBytes(path, SignLettersYdr(array2, list2));
				if (!rep.Files.Contains(text3, StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(text3);
				}
				num += list2.Count;
			}
			catch (Exception ex)
			{
				rep.Warnings.Add(text3 + ": свои буквы вывески не встали - " + ex.Message);
			}
		}
		return num;
	}

	public static byte[] SignLettersYdr(byte[] src, IReadOnlyList<(int mesh, TextMesh m)> parts)
	{
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(src);
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_signs_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			XmlElement root = xmlDocument.DocumentElement ?? throw new InvalidDataException("модель букв пустая");
			List<XmlElement> list = (from XmlElement g in ((new string[4] { "DrawableModelsHigh", "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" }.Select((string l) => root.SelectSingleNode(l)).FirstOrDefault((XmlNode n) => n != null) as XmlElement) ?? throw new InvalidDataException("у модели букв нет геометрии")).SelectNodes("Item/Geometries/Item")
				where (g.SelectSingleNode("VertexBuffer/Data") ?? g.SelectSingleNode("VertexBuffer/Data2")) != null && g.SelectSingleNode("IndexBuffer/Data") != null
				select g).ToList();
			foreach (var part in parts)
			{
				int item = part.mesh;
				TextMesh item2 = part.m;
				if (item < 0 || item >= list.Count)
				{
					throw new InvalidDataException($"в модели букв нет меша {item}");
				}
				XmlElement xmlElement = (XmlElement)list[item].CloneNode(deep: true);
				string colour = MeanColour0(list[item]) ?? "255 255 255 255";
				WriteMeshGeometry(xmlElement, new List<(TextMesh, Func<float[], int, string>)> { (item2, (float[] _, int _) => colour) }, "надпись вывески");
				list[item].ParentNode.AppendChild(xmlElement);
			}
			FitBounds(root);
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("модель букв не собралась");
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

	private static string? MeanColour0(XmlElement g)
	{
		XmlNode? xmlNode = g.SelectSingleNode("VertexBuffer/Layout");
		int num = ((xmlNode != null) ? (from e in xmlNode.ChildNodes.OfType<XmlElement>()
			select e.Name).ToList() : null)?.IndexOf("Colour0") ?? (-1);
		if (num < 0)
		{
			return null;
		}
		string obj = (g.SelectSingleNode("VertexBuffer/Data") ?? g.SelectSingleNode("VertexBuffer/Data2"))?.InnerText ?? "";
		double[] array = new double[4];
		int n = 0;
		string[] array2 = obj.Split('\n');
		for (int num2 = 0; num2 < array2.Length; num2++)
		{
			string[] array3 = array2[num2].Trim().Split("   ", StringSplitOptions.RemoveEmptyEntries);
			if (array3.Length <= num)
			{
				continue;
			}
			string[] array4 = array3[num].Split(' ', StringSplitOptions.RemoveEmptyEntries);
			if (array4.Length == 4)
			{
				for (int num3 = 0; num3 < 4; num3++)
				{
					array[num3] += double.Parse(array4[num3], CultureInfo.InvariantCulture);
				}
				n++;
			}
		}
		if (n != 0)
		{
			return string.Join(" ", array.Select((double x) => Math.Round(x / (double)n).ToString(CultureInfo.InvariantCulture)));
		}
		return null;
	}

	internal static (byte r, byte g, byte b)? SolidRgb(byte[] bgra)
	{
		if (bgra.Length < 4)
		{
			return null;
		}
		byte b = bgra[0];
		byte b2 = bgra[1];
		byte b3 = bgra[2];
		for (int i = 4; i + 2 < bgra.Length; i += 4)
		{
			if (bgra[i] != b || bgra[i + 1] != b2 || bgra[i + 2] != b3)
			{
				return null;
			}
		}
		return (b3, b2, b);
	}

	internal static byte[] SolidDds(byte[] dds, (byte r, byte g, byte b) c, bool dxt1)
	{
		if (dds.Length <= 128 || dds[0] != 68 || dds[1] != 68 || dds[2] != 83 || dds[3] != 32)
		{
			return dds;
		}
		bool num = dds[84] == 68 && dds[85] == 88 && dds[86] == 84 && dds[87] == (dxt1 ? 49 : 53);
		int num2 = (dxt1 ? 8 : 16);
		if (!num || (dds.Length - 128) % num2 != 0)
		{
			return dds;
		}
		byte[] src = SolidColorBlock(c);
		byte[] array = (byte[])dds.Clone();
		for (int i = 128 + ((!dxt1) ? 8 : 0); i < array.Length; i += num2)
		{
			Buffer.BlockCopy(src, 0, array, i, 8);
		}
		return array;
	}

	internal static byte[] SolidColorBlock((byte r, byte g, byte b) c)
	{
		byte[] array = new byte[8];
		SolidColorBlock(c, array);
		return array;
	}

	internal static void SolidColorBlock((byte r, byte g, byte b) c, Span<byte> dst)
	{
		(int e0, int e1) tuple = Mix5[c.r];
		int item = tuple.e0;
		int item2 = tuple.e1;
		(int e0, int e1) tuple2 = Mix6[c.g];
		int item3 = tuple2.e0;
		int item4 = tuple2.e1;
		(int e0, int e1) tuple3 = Mix5[c.b];
		int item5 = tuple3.e0;
		int item6 = tuple3.e1;
		int num = (item << 11) | (item3 << 5) | item5;
		int num2 = (item2 << 11) | (item4 << 5) | item6;
		int num3;
		if (num == num2)
		{
			num3 = 0;
		}
		else if (num > num2)
		{
			num3 = 2;
		}
		else
		{
			int num4 = num2;
			num2 = num;
			num = num4;
			num3 = 3;
		}
		byte b = (byte)(num3 | (num3 << 2) | (num3 << 4) | (num3 << 6));
		dst[0] = (byte)num;
		dst[1] = (byte)(num >> 8);
		dst[2] = (byte)num2;
		dst[3] = (byte)(num2 >> 8);
		dst[4] = (dst[5] = (dst[6] = (dst[7] = b)));
	}

	private static (int, int)[] MixTable(int bits)
	{
		(int, int)[] array = new (int, int)[256];
		for (int i = 0; i < 256; i++)
		{
			array[i] = MixPair(i, bits);
		}
		return array;
	}

	internal static (int e0, int e1) MixPair(int target, int bits)
	{
		int num = (1 << bits) - 1;
		(int, int) result = (0, 0);
		double num2 = double.MaxValue;
		for (int i = 0; i <= num; i++)
		{
			for (int j = 0; j <= num; j++)
			{
				double num3 = Math.Abs((2.0 * (double)Expand(i) + (double)Expand(j)) / 3.0 - (double)target);
				if (num3 < num2 - 1E-09 || (Math.Abs(num3 - num2) < 1E-09 && i == j && result.Item1 != result.Item2))
				{
					num2 = num3;
					result = (i, j);
				}
			}
		}
		return result;
		int Expand(int v)
		{
			if (bits != 5)
			{
				return (v << 2) | (v >> 4);
			}
			return (v << 3) | (v >> 2);
		}
	}

	public static byte[] GraftStickers(byte[] src, bool yft, IReadOnlyList<(ModelMesh Mesh, byte[] Image, string Name)> stickers)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_sticker_graft_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument doc = new XmlDocument();
			DrawableBase drawableBase;
			if (yft)
			{
				YftFile yftFile = new YftFile();
				yftFile.Load(src);
				drawableBase = yftFile.Fragment?.Drawable;
				doc.LoadXml(YftXml.GetXml(yftFile, text));
			}
			else
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(src);
				drawableBase = ydrFile.Drawable;
				doc.LoadXml(YdrXml.GetXml(ydrFile, text));
			}
			XmlElement xmlElement = doc.DocumentElement ?? throw new InvalidDataException(Loc.T("error.arena.modelEmpty"));
			XmlElement dr = (yft ? ((xmlElement.SelectSingleNode("Drawable") as XmlElement) ?? throw new InvalidDataException("у фрагмента нет модели")) : xmlElement);
			XmlElement xmlElement2 = (dr.SelectSingleNode("ShaderGroup/Shaders") as XmlElement) ?? throw new InvalidDataException("у модели нет шейдеров");
			if (!(dr.SelectSingleNode("DrawableModelsHigh") is XmlElement))
			{
				throw new InvalidDataException(Loc.T("error.arena.modelNoGeometry"));
			}
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(Encoding.UTF8.GetString(StubYdrXml()));
			XmlElement xmlElement3 = (XmlElement)doc.ImportNode(xmlDocument.SelectSingleNode("Drawable/ShaderGroup/Shaders/Item"), deep: true);
			XmlElement tmplModel = (XmlElement)doc.ImportNode(xmlDocument.SelectSingleNode("Drawable/DrawableModelsHigh/Item"), deep: true);
			XmlElement xmlElement4 = (XmlElement)tmplModel.SelectSingleNode("Geometries/Item");
			xmlElement4.ParentNode.RemoveChild(xmlElement4);
			List<(global::System.Numerics.Vector3, int)> list = SurfacePoints(drawableBase);
			Dictionary<string, List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>> dictionary = new Dictionary<string, List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>>();
			for (int i = 0; i < LevelTags.Length; i++)
			{
				if (drawableBase == null)
				{
					continue;
				}
				DrawableModel[] array = LevelModels(drawableBase, i);
				if (array == null || array.Length <= 0)
				{
					continue;
				}
				List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list2 = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
				foreach (LevelMesh item9 in LevelMeshes(drawableBase, i))
				{
					ShaderFX[] array2 = drawableBase.ShaderGroup?.Shaders?.data_items;
					if (((array2 != null && item9.Geom.ShaderID < array2.Length) ? array2[item9.Geom.ShaderID] : null)?.RenderBucket == 2)
					{
						continue;
					}
					for (int j = 0; j + 2 < item9.Idx.Length; j += 3)
					{
						if (item9.Live(j))
						{
							global::System.Numerics.Vector3 vector = item9.Facing(j);
							if (vector != global::System.Numerics.Vector3.Zero)
							{
								list2.Add((item9.Pos[item9.Idx[j]], item9.Pos[item9.Idx[j + 1]], item9.Pos[item9.Idx[j + 2]], vector));
							}
						}
					}
				}
				dictionary[LevelTags[i]] = list2;
			}
			Dictionary<(string lod, int bone), XmlElement> geomsOf = new Dictionary<(string, int), XmlElement>();
			global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(float.MaxValue);
			global::System.Numerics.Vector3 vector3 = new global::System.Numerics.Vector3(float.MinValue);
			int num = 0;
			foreach (var sticker in stickers)
			{
				ModelMesh item = sticker.Mesh;
				byte[] item2 = sticker.Image;
				string item3 = sticker.Name;
				global::System.Numerics.Vector3 zero = global::System.Numerics.Vector3.Zero;
				int num2 = 0;
				foreach (var group in item.Groups)
				{
					float[] item4 = group.Verts;
					for (int k = 0; k + 2 < item4.Length; k += 8)
					{
						zero += new global::System.Numerics.Vector3(item4[k], item4[k + 1], item4[k + 2]);
						num2++;
					}
				}
				if (num2 > 0)
				{
					zero /= (float)num2;
				}
				int num3 = 0;
				float num4 = float.MaxValue;
				foreach (var item10 in list)
				{
					global::System.Numerics.Vector3 item5 = item10.Item1;
					int item6 = item10.Item2;
					float num5 = global::System.Numerics.Vector3.DistanceSquared(item5, zero);
					if (num5 < num4)
					{
						num4 = num5;
						num3 = item6;
					}
				}
				Matrix4x4 matrix = Matrix4x4.Identity;
				if (num3 > 0)
				{
					Matrix4x4? matrix4x = BoneMatrix(drawableBase, num3);
					if (matrix4x.HasValue)
					{
						Matrix4x4 valueOrDefault = matrix4x.GetValueOrDefault();
						if (Matrix4x4.Invert(valueOrDefault, out var result))
						{
							matrix = result;
						}
					}
				}
				string text2 = item3 + "_t0";
				XmlElement xmlElement5 = (XmlElement)xmlElement3.CloneNode(deep: true);
				((XmlElement)xmlElement5.SelectSingleNode("Parameters/Item[@name='DiffuseSampler']/Name")).InnerText = text2;
				DecalShader(xmlElement5);
				xmlElement2.AppendChild(xmlElement5);
				int num6 = xmlElement2.SelectNodes("Item").Count - 1;
				AddTexture(doc, dr, text, text2, item2);
				foreach (var group2 in item.Groups)
				{
					float[] item7 = group2.Verts;
					uint[] item8 = group2.Idx;
					StringBuilder stringBuilder = new StringBuilder();
					for (int l = 0; l + 2 < item8.Length; l += 3)
					{
						if (l > 0)
						{
							stringBuilder.Append(' ');
						}
						stringBuilder.Append(item8[l]).Append(' ').Append(item8[l + 1])
							.Append(' ')
							.Append(item8[l + 2]);
					}
					string[] levelTags = LevelTags;
					foreach (string text3 in levelTags)
					{
						if (!dictionary.TryGetValue(text3, out var value))
						{
							continue;
						}
						XmlElement xmlElement6 = Geoms(text3, num3);
						if (xmlElement6 == null)
						{
							continue;
						}
						bool flag = text3 == LevelTags[0];
						List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> tris = (flag ? value : NearTris(value, item7));
						StringBuilder stringBuilder2 = new StringBuilder("\n");
						global::System.Numerics.Vector3 value2 = new global::System.Numerics.Vector3(float.MaxValue);
						global::System.Numerics.Vector3 value3 = new global::System.Numerics.Vector3(float.MinValue);
						int n = 0;
						for (int num7 = item7.Length / 8; n < num7; n++)
						{
							int num8 = n * 8;
							global::System.Numerics.Vector3 value4 = new global::System.Numerics.Vector3(item7[num8 + 3], item7[num8 + 4], item7[num8 + 5]);
							value4 = ((value4.LengthSquared() > 1E-12f) ? global::System.Numerics.Vector3.Normalize(value4) : global::System.Numerics.Vector3.UnitZ);
							global::System.Numerics.Vector3 vector4 = new global::System.Numerics.Vector3(item7[num8], item7[num8 + 1], item7[num8 + 2]);
							if (!flag)
							{
								vector4 = LiftOnto(tris, vector4, value4);
							}
							vector2 = global::System.Numerics.Vector3.Min(vector2, vector4);
							vector3 = global::System.Numerics.Vector3.Max(vector3, vector4);
							global::System.Numerics.Vector3 value5 = global::System.Numerics.Vector3.Transform(vector4, matrix);
							global::System.Numerics.Vector3 value6 = global::System.Numerics.Vector3.TransformNormal(value4, matrix);
							value6 = ((value6.LengthSquared() > 1E-12f) ? global::System.Numerics.Vector3.Normalize(value6) : value4);
							value2 = global::System.Numerics.Vector3.Min(value2, value5);
							value3 = global::System.Numerics.Vector3.Max(value3, value5);
							stringBuilder2.Append(F(value5.X)).Append(' ').Append(F(value5.Y))
								.Append(' ')
								.Append(F(value5.Z))
								.Append("   ")
								.Append(F(value6.X))
								.Append(' ')
								.Append(F(value6.Y))
								.Append(' ')
								.Append(F(value6.Z))
								.Append("   255 255 255 255   ")
								.Append(F(item7[num8 + 6]))
								.Append(' ')
								.Append(F(item7[num8 + 7]))
								.Append('\n');
						}
						XmlElement xmlElement7 = (XmlElement)xmlElement4.CloneNode(deep: true);
						((XmlElement)xmlElement7.SelectSingleNode("ShaderIndex")).SetAttribute("value", num6.ToString(CultureInfo.InvariantCulture));
						SetVec(xmlElement7, "BoundingBoxMin", new float[3] { value2.X, value2.Y, value2.Z }, w: true);
						SetVec(xmlElement7, "BoundingBoxMax", new float[3] { value3.X, value3.Y, value3.Z }, w: true);
						xmlElement7.SelectSingleNode("VertexBuffer/Data").InnerText = stringBuilder2.ToString();
						xmlElement7.SelectSingleNode("IndexBuffer/Data").InnerText = stringBuilder.ToString();
						xmlElement6.AppendChild(xmlElement7);
					}
				}
				num++;
			}
			if (num == 0)
			{
				return src;
			}
			GrowBounds(dr, vector2, vector3);
			if (yft)
			{
				GrowSphere(xmlElement, vector2, vector3);
			}
			SyncBucketFlags(dr);
			byte[] data = XmlMeta.GetData(doc, yft ? MetaFormat.Yft : MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("не собралась модель с наклейками");
			}
			return data;
			XmlElement? Geoms(string tag, int bone)
			{
				if (geomsOf.TryGetValue((tag, bone), out XmlElement value7))
				{
					return value7;
				}
				if (!(dr.SelectSingleNode(tag) is XmlElement xmlElement8))
				{
					return null;
				}
				string bi = bone.ToString(CultureInfo.InvariantCulture);
				XmlElement xmlElement9 = xmlElement8.SelectNodes("Item").Cast<XmlElement>().FirstOrDefault((XmlElement e) => Val(e, "HasSkin") == "0" && Val(e, "BoneIndex") == bi);
				if (xmlElement9 == null)
				{
					xmlElement9 = (XmlElement)tmplModel.CloneNode(deep: true);
					((XmlElement)xmlElement9.SelectSingleNode("BoneIndex")).SetAttribute("value", bi);
					xmlElement8.AppendChild(xmlElement9);
				}
				value7 = (xmlElement9.SelectSingleNode("Geometries") as XmlElement) ?? ((XmlElement)xmlElement9.AppendChild(doc.CreateElement("Geometries")));
				return geomsOf[(tag, bone)] = value7;
			}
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
		static string F(float x)
		{
			return x.ToString("0.#####", CultureInfo.InvariantCulture);
		}
		static string Val(XmlElement e, string tag)
		{
			return (e.SelectSingleNode(tag) as XmlElement)?.GetAttribute("value") ?? "";
		}
	}

	private static List<(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, global::System.Numerics.Vector3 n)> NearTris(List<(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, global::System.Numerics.Vector3 n)> tris, float[] v)
	{
		global::System.Numerics.Vector3 lo = new global::System.Numerics.Vector3(float.MaxValue);
		global::System.Numerics.Vector3 hi = new global::System.Numerics.Vector3(float.MinValue);
		for (int i = 0; i + 2 < v.Length; i += 8)
		{
			global::System.Numerics.Vector3 value = new global::System.Numerics.Vector3(v[i], v[i + 1], v[i + 2]);
			lo = global::System.Numerics.Vector3.Min(lo, value);
			hi = global::System.Numerics.Vector3.Max(hi, value);
		}
		lo -= new global::System.Numerics.Vector3(0.22500001f);
		hi += new global::System.Numerics.Vector3(0.22500001f);
		return tris.Where(((global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, global::System.Numerics.Vector3 n) t) =>
		{
			global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Min(t.a, global::System.Numerics.Vector3.Min(t.b, t.c));
			global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Max(t.a, global::System.Numerics.Vector3.Max(t.b, t.c));
			return vector.X <= hi.X && vector.Y <= hi.Y && vector.Z <= hi.Z && vector2.X >= lo.X && vector2.Y >= lo.Y && vector2.Z >= lo.Z;
		}).ToList();
	}

	internal static global::System.Numerics.Vector3 LiftOnto(List<(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, global::System.Numerics.Vector3 n)> tris, global::System.Numerics.Vector3 p, global::System.Numerics.Vector3 n)
	{
		global::System.Numerics.Vector3 o = p + n * 0.15f;
		global::System.Numerics.Vector3 d = -n;
		float num = float.MaxValue;
		foreach (var tri in tris)
		{
			var (a, b, c, _) = tri;
			if (!(global::System.Numerics.Vector3.Dot(tri.n, n) < 0.3f) && RayHit(o, d, a, b, c, out var t) && t >= 0.07000001f && t <= 0.3f && t < num)
			{
				num = t;
			}
		}
		if (num == float.MaxValue)
		{
			return p + n * 0.01f;
		}
		float num2 = 0.15f - num;
		return p + n * Math.Max(0f, num2 + 0.004f);
	}

	private static bool RayHit(global::System.Numerics.Vector3 o, global::System.Numerics.Vector3 d, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, out float t)
	{
		t = 0f;
		global::System.Numerics.Vector3 vector = b - a;
		global::System.Numerics.Vector3 vector2 = c - a;
		global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Cross(d, vector2);
		float num = global::System.Numerics.Vector3.Dot(vector, vector3);
		if (MathF.Abs(num) < 1E-12f)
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
		return t >= 0f;
	}

	private static Matrix4x4? BoneMatrix(DrawableBase? d, int bone)
	{
		Bone[] array = d?.Skeleton?.Bones?.Items;
		if (array == null || bone < 0 || bone >= array.Length)
		{
			return null;
		}
		Matrix absTransform = array[bone].AbsTransform;
		return new Matrix4x4(absTransform.M11, absTransform.M12, absTransform.M13, 0f, absTransform.M21, absTransform.M22, absTransform.M23, 0f, absTransform.M31, absTransform.M32, absTransform.M33, 0f, absTransform.M41, absTransform.M42, absTransform.M43, 1f);
	}

	private static List<(global::System.Numerics.Vector3 p, int bone)> SurfacePoints(DrawableBase? d)
	{
		List<(global::System.Numerics.Vector3, int)> list = new List<(global::System.Numerics.Vector3, int)>();
		DrawableModel[] array = d?.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		foreach (DrawableModel drawableModel in array)
		{
			bool flag = drawableModel.HasSkin != 0;
			Matrix4x4? matrix4x = ((!flag && drawableModel.BoneIndex > 0) ? BoneMatrix(d, drawableModel.BoneIndex) : ((Matrix4x4?)null));
			DrawableGeometry[] array2 = drawableModel.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array2)
			{
				VertexData vertexData = drawableGeometry?.VertexData;
				VertexDeclaration info = vertexData?.Info;
				if (vertexData?.VertexBytes == null || info == null)
				{
					continue;
				}
				int stride = vertexData.VertexStride;
				int vertexCount = vertexData.VertexCount;
				byte[] vertexBytes = vertexData.VertexBytes;
				if (stride <= 0 || (long)vertexCount * (long)stride > vertexBytes.Length || info.GetComponentType(0) != VertexComponentType.Float3)
				{
					continue;
				}
				int num = Off(VertexSemantics.Position, 12);
				int num2 = (flag ? Off(VertexSemantics.BlendWeights, 4) : (-1));
				int num3 = (flag ? Off(VertexSemantics.BlendIndices, 4) : (-1));
				if (num < 0)
				{
					continue;
				}
				ushort[] boneIds = drawableGeometry.BoneIds;
				for (int k = 0; k < vertexCount; k++)
				{
					int num4 = k * stride;
					global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(BitConverter.ToSingle(vertexBytes, num4 + num), BitConverter.ToSingle(vertexBytes, num4 + num + 4), BitConverter.ToSingle(vertexBytes, num4 + num + 8));
					if (matrix4x.HasValue)
					{
						Matrix4x4 valueOrDefault = matrix4x.GetValueOrDefault();
						vector = global::System.Numerics.Vector3.Transform(vector, valueOrDefault);
					}
					int item = ((!flag) ? drawableModel.BoneIndex : 0);
					if (flag && num2 >= 0 && num3 >= 0)
					{
						int num5 = 0;
						for (int l = 1; l < 4; l++)
						{
							if (vertexBytes[num4 + num2 + l] > vertexBytes[num4 + num2 + num5])
							{
								num5 = l;
							}
						}
						int num6 = vertexBytes[num4 + num3 + num5];
						item = ((boneIds != null && num6 < boneIds.Length) ? boneIds[num6] : num6);
					}
					list.Add((vector, item));
				}
				int Off(VertexSemantics s, int size)
				{
					if (((info.Flags >> (int)s) & 1) == 0)
					{
						return -1;
					}
					int componentOffset = info.GetComponentOffset((int)s);
					if (componentOffset < 0 || componentOffset + size > stride)
					{
						return -1;
					}
					return componentOffset;
				}
			}
		}
		return list;
	}

	private static void GrowBounds(XmlElement dr, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max)
	{
		float[] array = ReadVec(dr, "BoundingBoxMin");
		float[] array2 = ReadVec(dr, "BoundingBoxMax");
		if (array != null && array2 != null)
		{
			global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Min(new global::System.Numerics.Vector3(array[0], array[1], array[2]), min);
			global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Max(new global::System.Numerics.Vector3(array2[0], array2[1], array2[2]), max);
			SetVec(dr, "BoundingBoxMin", new float[3] { vector.X, vector.Y, vector.Z }, w: false);
			SetVec(dr, "BoundingBoxMax", new float[3] { vector2.X, vector2.Y, vector2.Z }, w: false);
		}
		GrowSphere(dr, min, max);
	}

	private static void GrowSphere(XmlElement el, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max)
	{
		float[] array = ReadVec(el, "BoundingSphereCenter");
		if (array != null && el.SelectSingleNode("BoundingSphereRadius") is XmlElement xmlElement)
		{
			global::System.Numerics.Vector3 value = new global::System.Numerics.Vector3(array[0], array[1], array[2]);
			float val = (float.TryParse(xmlElement.GetAttribute("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) ? result : 0f);
			for (int i = 0; i < 8; i++)
			{
				global::System.Numerics.Vector3 value2 = new global::System.Numerics.Vector3(((i & 1) != 0) ? max.X : min.X, ((i & 2) != 0) ? max.Y : min.Y, ((i & 4) != 0) ? max.Z : min.Z);
				val = Math.Max(val, global::System.Numerics.Vector3.Distance(value, value2));
			}
			xmlElement.SetAttribute("value", val.ToString("0.######", CultureInfo.InvariantCulture));
		}
	}

	public static byte[] TextureRgba(Texture tex)
	{
		byte[] array = Pixels(tex);
		int num = checked(tex.Width * tex.Height * 4);
		byte[] array2 = new byte[num];
		for (int i = 0; i < num; i += 4)
		{
			array2[i] = array[i + 2];
			array2[i + 1] = array[i + 1];
			array2[i + 2] = array[i];
			array2[i + 3] = array[i + 3];
		}
		return array2;
	}

	public static byte[] TexturePng(Texture tex)
	{
		byte[] array = Pixels(tex);
		int width = tex.Width;
		int height = tex.Height;
		int num = checked(width * height * 4);
		if (array.Length > num)
		{
			array = array.AsSpan(0, num).ToArray();
		}
		bool flag = false;
		for (int i = 3; i < num; i += 4)
		{
			if (array[i] != byte.MaxValue)
			{
				flag = true;
				break;
			}
		}
		using MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(array, new PixelReadSettings((uint)width, (uint)height, StorageType.Char, PixelMapping.BGRA));
		if (!flag)
		{
			magickImage.Alpha(AlphaOption.Off);
		}
		magickImage.Depth = 8u;
		magickImage.Format = MagickFormat.Png;
		return magickImage.ToByteArray();
	}

	public static (string file, Texture tex)? FindTexture(ArenaBase b, string tex, string? arch, Func<Dictionary<string, List<string>>>? index = null)
	{
		if (string.IsNullOrWhiteSpace(tex))
		{
			return null;
		}
		string text = null;
		(string, Texture)? result;
		if (!string.IsNullOrWhiteSpace(arch))
		{
			Match match = SceneWhereRx.Match(arch.Trim());
			if (!match.Success)
			{
				text = arch.Trim();
			}
			else if (match.Groups[1].Value.Equals("ytd", StringComparison.OrdinalIgnoreCase))
			{
				result = Best(new string[1] { match.Groups[2].Value + ".ytd" });
				if (result.HasValue)
				{
					return result.GetValueOrDefault();
				}
			}
			else
			{
				text = match.Groups[2].Value;
			}
		}
		if (text != null)
		{
			result = Best(new string[4]
			{
				text + ".ydr",
				text + ".yft",
				text + "+hidr.ytd",
				text + "+hifr.ytd"
			});
			if (result.HasValue)
			{
				return result.GetValueOrDefault();
			}
			foreach (string item in ArchetypeTxdChain(b, text))
			{
				result = Best(new string[2]
				{
					item + "+hi.ytd",
					item + ".ytd"
				});
				if (!result.HasValue)
				{
					continue;
				}
				(string, Texture) valueOrDefault = result.GetValueOrDefault();
				result = valueOrDefault;
				goto IL_028c;
			}
		}
		if (!((index != null) ? index() : TextureIndex(b)).TryGetValue(tex, out List<string> value))
		{
			return null;
		}
		foreach (IGrouping<int, string> item2 in from g in value.GroupBy(Rank)
			orderby g.Key
			select g)
		{
			(string, Texture)? tuple = Best(item2.Take(16));
			if (!tuple.HasValue)
			{
				continue;
			}
			(string, Texture) valueOrDefault2 = tuple.GetValueOrDefault();
			result = valueOrDefault2;
			goto IL_028c;
		}
		return null;
		IL_028c:
		return result;
		(string file, Texture tex)? Best(IEnumerable<string> files)
		{
			(string, Texture)? result2 = null;
			foreach (string item3 in files.Distinct(StringComparer.OrdinalIgnoreCase))
			{
				if (b.Has(item3))
				{
					byte[] array = b.Read(item3);
					if (array != null)
					{
						Texture texture = TextureInFile(item3, array, tex);
						if (texture != null && (!result2.HasValue || texture.Width * texture.Height > result2.Value.Item2.Width * result2.Value.Item2.Height))
						{
							result2 = (item3, texture);
						}
					}
				}
			}
			return result2;
		}
		static int Rank(string f)
		{
			if (!f.Equals("core_shared.ytd", StringComparison.OrdinalIgnoreCase))
			{
				if (f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
				{
					return (!f.Contains("+hi", StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
				}
				return 2;
			}
			return 3;
		}
	}

	private static Texture? TextureInFile(string file, byte[] bytes, string name)
	{
		if (file.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
		{
			return YtdTexture(bytes, name);
		}
		try
		{
			IEnumerable<Texture> enumerable;
			if (file.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
			{
				YftFile yftFile = new YftFile();
				yftFile.Load(bytes);
				enumerable = yftFile.Fragment?.Drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items;
			}
			else
			{
				if (!file.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
				{
					return null;
				}
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(bytes);
				enumerable = ydrFile.Drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items;
			}
			return enumerable?.FirstOrDefault((Texture t) => string.Equals(t?.Name, name, StringComparison.OrdinalIgnoreCase));
		}
		catch
		{
			return null;
		}
	}

	private static List<string> ArchetypeTxdChain(ArenaBase b, string model)
	{
		if (!b.Archetypes.TryGetValue(JenkHash.GenHash(model.ToLowerInvariant()), out Archetype value))
		{
			return new List<string>();
		}
		string text = b.NameOf(value._BaseArchetypeDef.textureDictionary.Hash);
		if (!text.StartsWith("0x", StringComparison.Ordinal))
		{
			return b.TxdChain(text).Take(8).ToList();
		}
		return new List<string>();
	}

	private static (float u0, float v0, float us, float vs)? OwnTextTextures(XmlDocument doc, XmlElement root, XmlElement geo, string folder, float[] verts, int count, Func<string, Texture?> findTexture)
	{
		float num = float.MaxValue;
		float num2 = float.MaxValue;
		float num3 = float.MinValue;
		float num4 = float.MinValue;
		for (int i = 0; i < count; i++)
		{
			float val = verts[i * 12 + 6];
			float val2 = verts[i * 12 + 7];
			num = Math.Min(num, val);
			num3 = Math.Max(num3, val);
			num2 = Math.Min(num2, val2);
			num4 = Math.Max(num4, val2);
		}
		if (num < 0f || num2 < 0f || num3 > 1f || num4 > 1f || (double)(num3 - num) < 0.001 || (double)(num4 - num2) < 0.001)
		{
			return null;
		}
		if (!int.TryParse((geo.SelectSingleNode("ShaderIndex") as XmlElement)?.GetAttribute("value"), out var result))
		{
			return null;
		}
		if (!(root.SelectNodes("ShaderGroup/Shaders/Item")?[result] is XmlElement xmlElement))
		{
			return null;
		}
		bool flag = false;
		(string, string)[] array = new (string, string)[3]
		{
			("DiffuseSampler", "d"),
			("BumpSampler", "n"),
			("SpecSampler", "s")
		};
		for (int j = 0; j < array.Length; j++)
		{
			var (text, text2) = array[j];
			if (!(xmlElement.SelectSingleNode("Parameters/Item[@name='" + text + "']/Name") is XmlElement xmlElement2))
			{
				continue;
			}
			Texture texture = findTexture(xmlElement2.InnerText);
			if (texture == null)
			{
				if (text == "DiffuseSampler")
				{
					return null;
				}
				continue;
			}
			byte[] pixels = DDSIO.GetPixels(texture, 0);
			using MagickImage magickImage = new MagickImage();
			magickImage.ReadPixels(pixels, new PixelReadSettings(texture.Width, texture.Height, StorageType.Char, PixelMapping.BGRA));
			int num5 = (int)Math.Floor(num * (float)(int)texture.Width);
			int num6 = (int)Math.Floor(num2 * (float)(int)texture.Height);
			int num7 = Math.Max(num5 + 1, (int)Math.Ceiling(num3 * (float)(int)texture.Width));
			int num8 = Math.Max(num6 + 1, (int)Math.Ceiling(num4 * (float)(int)texture.Height));
			magickImage.Crop(new MagickGeometry(num5, num6, (uint)(num7 - num5), (uint)(num8 - num6)));
			magickImage.ResetPage();
			string text3 = "miami_text_" + text2;
			AddTexture(doc, root, folder, text3, magickImage.ToByteArray(MagickFormat.Png), 256u);
			xmlElement2.InnerText = text3;
			flag = true;
		}
		if (!flag)
		{
			return null;
		}
		return (num, num2, num3 - num, num4 - num2);
	}

	private static Texture? DictTexture(ArenaBase b, Dictionary<string, List<string>> texIndex, string outDir, string name)
	{
		string[] files = Directory.GetFiles(outDir, "*.ytd");
		for (int i = 0; i < files.Length; i++)
		{
			Texture texture = Find(File.ReadAllBytes(files[i]), name);
			if (texture != null)
			{
				return texture;
			}
		}
		if (!texIndex.TryGetValue(name, out List<string> value))
		{
			return null;
		}
		foreach (string item in value.Where((string f) => f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)))
		{
			byte[] array = b.Read(item);
			if (array != null)
			{
				Texture texture2 = Find(array, name);
				if (texture2 != null)
				{
					return texture2;
				}
			}
		}
		return null;
		static Texture? Find(byte[] ytd, string n)
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(ytd);
			return ytdFile.TextureDict?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, n, StringComparison.OrdinalIgnoreCase));
		}
	}

	public static List<TextureMiss> AuditTextures(ArenaBase b, string outDir)
	{
		HashSet<string> outNames = (Directory.Exists(outDir) ? (from f in Directory.EnumerateFiles(outDir)
			select Path.GetFileName(f)).ToHashSet(StringComparer.OrdinalIgnoreCase) : new HashSet<string>(StringComparer.OrdinalIgnoreCase));
		Dictionary<uint, string> names = new Dictionary<uint, string>();
		foreach (string item6 in outNames)
		{
			names[JenkHash.GenHash(Bare(item6))] = Bare(item6);
		}
		Dictionary<uint, ArchRef> dictionary = new Dictionary<uint, ArchRef>();
		uint key;
		foreach (KeyValuePair<uint, Archetype> archetype4 in b.Archetypes)
		{
			archetype4.Deconstruct(out key, out var value);
			uint key2 = key;
			Archetype archetype = value;
			if (!(archetype is MloArchetype))
			{
				dictionary[key2] = new ArchRef(archetype._BaseArchetypeDef.assetName.Hash, archetype._BaseArchetypeDef.textureDictionary.Hash, archetype._BaseArchetypeDef.drawableDictionary.Hash);
			}
		}
		Dictionary<uint, ArchRef> dictionary2 = new Dictionary<uint, ArchRef>();
		Dictionary<uint, string> archName = new Dictionary<uint, string>();
		foreach (string item7 in outNames.Where((string f) => f.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)).OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase))
		{
			try
			{
				YtypFile ytypFile = new YtypFile();
				ytypFile.Load(File.ReadAllBytes(Path.Combine(outDir, item7)));
				Archetype[] array = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
				foreach (Archetype archetype2 in array)
				{
					if (!(archetype2 is MloArchetype))
					{
						CBaseArchetypeDef baseArchetypeDef = archetype2._BaseArchetypeDef;
						dictionary2[baseArchetypeDef.name.Hash] = new ArchRef(baseArchetypeDef.assetName.Hash, baseArchetypeDef.textureDictionary.Hash, baseArchetypeDef.drawableDictionary.Hash);
						if (!string.IsNullOrEmpty(archetype2.Name))
						{
							archName[baseArchetypeDef.name.Hash] = archetype2.Name;
						}
					}
				}
			}
			catch
			{
			}
		}
		HashSet<string> hashSet = outNames.Where(IsYtd).Select(Bare).ToHashSet(StringComparer.OrdinalIgnoreCase);
		HashSet<uint> hashSet2 = new HashSet<uint>(dictionary2.Keys);
		foreach (KeyValuePair<uint, ArchRef> item8 in dictionary)
		{
			item8.Deconstruct(out key, out var value2);
			uint item = key;
			ArchRef archRef = value2;
			if (hashSet2.Contains(item))
			{
				continue;
			}
			string text = Name(archRef.Asset);
			if (text != null && (InOut(text + ".ydr") || InOut(text + ".yft")))
			{
				hashSet2.Add(item);
			}
			else if (hashSet.Count > 0)
			{
				string text2 = Name(archRef.Txd);
				if (text2 != null && Chain(text2).Any(hashSet.Contains))
				{
					hashSet2.Add(item);
				}
			}
		}
		List<(uint, ArchRef, ArchRef?, string, string, string)> list = new List<(uint, ArchRef, ArchRef?, string, string, string)>();
		Dictionary<(string File, bool Out), byte[]?> modelBytes = new Dictionary<(string, bool), byte[]>();
		Dictionary<(string File, bool Out), byte[]?> dictBytes = new Dictionary<(string, bool), byte[]>();
		foreach (uint item9 in hashSet2.OrderBy((uint x) => x))
		{
			ArchRef item2 = (dictionary2.TryGetValue(item9, out var value3) ? value3 : dictionary[item9]);
			ArchRef? archRef2 = (dictionary.TryGetValue(item9, out var value4) ? new ArchRef?(value4) : ((ArchRef?)null));
			if (item2.Dd != 0)
			{
				continue;
			}
			string text3 = Name(item2.Asset);
			if (text3 == null)
			{
				continue;
			}
			string text4 = ModelFile(text3, useOut: true);
			if (text4 == null)
			{
				continue;
			}
			object obj2;
			if (archRef2.HasValue)
			{
				ArchRef valueOrDefault = archRef2.GetValueOrDefault();
				if (valueOrDefault.Dd == 0)
				{
					string text5 = Name(valueOrDefault.Asset);
					if (text5 != null)
					{
						obj2 = ModelFile(text5, useOut: false);
						goto IL_0518;
					}
				}
			}
			obj2 = null;
			goto IL_0518;
			IL_0518:
			string text6 = (string)obj2;
			list.Add((item9, item2, archRef2, text3, text4, text6));
			Get(modelBytes, text4, useOut: true);
			if (text6 != null)
			{
				Get(modelBytes, text6, useOut: false);
			}
			(uint, bool)[] array2 = new (uint, bool)[2]
			{
				(item2.Txd, true),
				(archRef2?.Txd ?? 0, false)
			};
			for (int num = 0; num < array2.Length; num++)
			{
				(uint, bool) tuple = array2[num];
				uint item3 = tuple.Item1;
				bool item4 = tuple.Item2;
				string text7 = Name(item3);
				if (text7 == null)
				{
					continue;
				}
				foreach (string item10 in Chain(text7))
				{
					string text8 = YtdOf(item10, item4);
					if (text8 != null)
					{
						Get(dictBytes, text8, item4);
					}
				}
			}
		}
		ConcurrentDictionary<(string, bool), Lazy<ModelLook?>> looks = new ConcurrentDictionary<(string, bool), Lazy<ModelLook>>();
		ConcurrentDictionary<(string, bool), Lazy<HashSet<string>?>> dicts = new ConcurrentDictionary<(string, bool), Lazy<HashSet<string>>>();
		ConcurrentBag<TextureMiss> misses = new ConcurrentBag<TextureMiss>();
		Parallel.ForEach(list, new ParallelOptions
		{
			MaxDegreeOfParallelism = Workers
		}, ((uint Hash, ArchRef Out, ArchRef? Base, string Model, string File, string BaseFile) j) =>
		{
			ModelLook modelLook = Look(j.File, useOut: true);
			if (modelLook == null)
			{
				return;
			}
			ModelLook modelLook2 = null;
			bool flag = false;
			foreach (string use in modelLook.Uses)
			{
				if (!modelLook.Own.Contains(use) && Resolve(use, j.Out.Txd, useOut: true) == TexState.Missing)
				{
					ArchRef? item5 = j.Base;
					string kind;
					if (item5.HasValue)
					{
						ArchRef valueOrDefault2 = item5.GetValueOrDefault();
						if (!flag)
						{
							modelLook2 = ((j.BaseFile == null) ? null : Look(j.BaseFile, useOut: false));
							flag = true;
						}
						TexState texState = ((modelLook2 == null || !modelLook2.Own.Contains(use)) ? Resolve(use, valueOrDefault2.Txd, useOut: false) : TexState.Found);
						if (texState == TexState.Missing)
						{
							continue;
						}
						kind = ((texState == TexState.Found) ? "regression" : "parent");
					}
					else
					{
						kind = "new";
					}
					string archetype3 = Name(j.Hash) ?? ((archName.TryGetValue(j.Hash, out string value5) && !uint.TryParse(value5, out var _)) ? value5 : $"0x{j.Hash:X8}");
					misses.Add(new TextureMiss(archetype3, j.Model, use, Name(j.Out.Txd) ?? $"0x{j.Out.Txd:X8}", kind));
				}
			}
		});
		return misses.OrderBy((TextureMiss m) => m.Archetype, StringComparer.OrdinalIgnoreCase).ThenBy((TextureMiss m) => m.Texture, StringComparer.OrdinalIgnoreCase).ToList();
		static string Bare(string f)
		{
			return Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
		}
		List<string> Chain(string txd)
		{
			return b.TxdChain(txd);
		}
		HashSet<string>? Dict(string name, bool useOut)
		{
			string text9 = YtdOf(name, useOut);
			if (text9 == null)
			{
				return null;
			}
			(string, bool) key3 = (text9.ToLowerInvariant(), useOut && InOut(text9));
			return dicts.GetOrAdd(key3, ((string, bool) kk) => new Lazy<HashSet<string>>(() =>
			{
				if (!dictBytes.TryGetValue(kk, out byte[] value5) || value5 == null)
				{
					return (HashSet<string>?)null;
				}
				try
				{
					YtdFile ytdFile = new YtdFile();
					ytdFile.Load(value5);
					return (from t in ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>()
						where t?.Name != null
						select t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
				}
				catch
				{
					return (HashSet<string>?)null;
				}
			})).Value;
		}
		byte[]? Get(Dictionary<(string, bool), byte[]?> cache, string file, bool useOut)
		{
			(string, bool) key3 = (file.ToLowerInvariant(), useOut && InOut(file));
			if (!cache.TryGetValue(key3, out byte[] value5))
			{
				value5 = (cache[key3] = (key3.Item2 ? File.ReadAllBytes(Path.Combine(outDir, file)) : b.Read(file)));
			}
			return value5;
		}
		bool InOut(string f)
		{
			return outNames.Contains(f);
		}
		static bool IsYtd(string f)
		{
			return f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase);
		}
		ModelLook? Look(string file, bool useOut)
		{
			(string, bool) key3 = (file.ToLowerInvariant(), useOut && InOut(file));
			return looks.GetOrAdd(key3, ((string, bool) kk) => new Lazy<ModelLook>(() => (!modelBytes.TryGetValue(kk, out byte[] value5) || value5 == null) ? null : ModelLook.Of(file, value5))).Value;
		}
		string? ModelFile(string model, bool useOut)
		{
			string[] array3 = new string[2] { ".ydr", ".yft" };
			foreach (string text9 in array3)
			{
				if ((useOut && InOut(model + text9)) || b.Has(model + text9))
				{
					return model + text9;
				}
			}
			return null;
		}
		string? Name(uint h)
		{
			if (h != 0)
			{
				if (!names.TryGetValue(h, out string value5))
				{
					string text9 = b.NameOf(h);
					if (text9 == null || text9.StartsWith("0x", StringComparison.Ordinal))
					{
						return null;
					}
					return text9;
				}
				return value5;
			}
			return null;
		}
		TexState Resolve(string tex, uint txdHash, bool useOut)
		{
			string text9 = Name(txdHash);
			if (text9 == null)
			{
				return TexState.Unknown;
			}
			foreach (string item11 in Chain(text9))
			{
				HashSet<string> hashSet3 = Dict(item11, useOut);
				if (hashSet3 == null)
				{
					return TexState.Unknown;
				}
				if (hashSet3.Contains(tex))
				{
					return TexState.Found;
				}
			}
			return TexState.Missing;
		}
		string? YtdOf(string name, bool useOut)
		{
			if ((!useOut || !InOut(name + ".ytd")) && !b.Has(name + ".ytd"))
			{
				return null;
			}
			return name + ".ytd";
		}
	}

	internal static Dictionary<string, List<double[]>>? DropNeedlessFlips(ArenaBase b, Dictionary<string, List<double[]>>? uvFix, IReadOnlyDictionary<string, ArenaTexEdit> textures, List<string> warnings)
	{
		if (uvFix == null || uvFix.Count == 0)
		{
			return uvFix;
		}
		Dictionary<string, List<double[]>> dictionary = null;
		foreach (KeyValuePair<string, List<double[]>> item in uvFix)
		{
			item.Deconstruct(out var key, out var value);
			string text = key;
			List<double[]> list = value;
			int num = text.LastIndexOf('#');
			if (num <= 0)
			{
				continue;
			}
			key = text;
			int num2 = num + 1;
			if (!int.TryParse(key.Substring(num2, key.Length - num2), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) || !list.Any((double[] f) => f.Length >= 14 && (Flipped(f, 0) || Flipped(f, 1))))
			{
				continue;
			}
			string text2 = text.Substring(0, num);
			string text3;
			if (b.Has(text2 + ".ydr"))
			{
				text3 = text2 + ".ydr";
			}
			else
			{
				text3 = (b.Has(text2 + ".yft") ? (text2 + ".yft") : null);
			}
			if (text3 == null)
			{
				continue;
			}
			byte[] array = b.Read(text3);
			if (array == null)
			{
				continue;
			}
			LevelMesh levelMesh;
			string text4;
			try
			{
				ModelFile modelFile = ModelFile.Load(text3, array);
				if (modelFile.Drawable != null)
				{
					List<LevelMesh> list2 = SceneMeshes(modelFile.Drawable);
					if (result >= 0 && result < list2.Count && list2[result].Uv != null)
					{
						levelMesh = list2[result];
						ShaderFX[] array2 = modelFile.Drawable.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
						text4 = ((levelMesh.Geom.ShaderID < array2.Length) ? ArenaSceneExporter.ShaderParams(array2[levelMesh.Geom.ShaderID]).Tex("DiffuseSampler") : null);
						goto IL_01cd;
					}
				}
			}
			catch
			{
			}
			continue;
			IL_01cd:
			if (text4 == null)
			{
				continue;
			}
			ArenaOrient arenaOrient = MainOrient(textures, text4, text2);
			if (arenaOrient == null || arenaOrient.Rot)
			{
				continue;
			}
			List<double[]> list3 = new List<double[]>(list.Count);
			bool flag = false;
			foreach (double[] item2 in list)
			{
				bool flag2 = item2.Length >= 14 && Flipped(item2, 0);
				bool flag3 = item2.Length >= 14 && Flipped(item2, 1);
				if (flag2 || flag3)
				{
					(bool, bool)? tuple = PieceLook(levelMesh, item2);
					if (tuple.HasValue)
					{
						(bool, bool) valueOrDefault = tuple.GetValueOrDefault();
						bool flag4 = valueOrDefault.Item1 != arenaOrient.FlipU;
						bool flag5 = valueOrDefault.Item2 != arenaOrient.FlipV;
						if ((!flag2 | flag4) && (!flag3 | flag5))
						{
							list3.Add(item2);
							continue;
						}
						double[] array3 = (double[])item2.Clone();
						if (flag2 && !flag4)
						{
							Unflip(array3, 0);
						}
						if (flag3 && !flag5)
						{
							Unflip(array3, 1);
						}
						flag = true;
						warnings.Add(FormattableString.Invariant($"{text}: развёртка двойника не отражается (рисунок на нём и так лежит как на главном экране, рамка {item2[8]:0.#},{item2[9]:0.#},{item2[10]:0.#}..{item2[11]:0.#},{item2[12]:0.#},{item2[13]:0.#})"));
						if (Math.Abs(array3[4] - array3[0]) > 1E-06 || Math.Abs(array3[5] - array3[1]) > 1E-06 || Math.Abs(array3[6] - array3[2]) > 1E-06 || Math.Abs(array3[7] - array3[3]) > 1E-06)
						{
							list3.Add(array3);
						}
						continue;
					}
				}
				list3.Add(item2);
			}
			if (flag)
			{
				if (dictionary == null)
				{
					dictionary = new Dictionary<string, List<double[]>>(uvFix, uvFix.Comparer);
				}
				if (list3.Count > 0)
				{
					dictionary[text] = list3;
				}
				else
				{
					dictionary.Remove(text);
				}
			}
		}
		return dictionary ?? uvFix;
	}

	private static bool Flipped(double[] f, int axis)
	{
		return (f[6 + axis] - f[4 + axis]) * (f[2 + axis] - f[axis]) < 0.0;
	}

	private static void Unflip(double[] f, int axis)
	{
		double num = Math.Min(f[4 + axis], f[6 + axis]);
		double num2 = Math.Max(f[4 + axis], f[6 + axis]);
		bool flag = f[2 + axis] >= f[axis];
		f[4 + axis] = (flag ? num : num2);
		f[6 + axis] = (flag ? num2 : num);
	}

	private static ArenaOrient? MainOrient(IReadOnlyDictionary<string, ArenaTexEdit> textures, string tex, string arch)
	{
		ArenaOrient arenaOrient = null;
		foreach (var (key, arenaTexEdit2) in textures)
		{
			if (arenaTexEdit2.Mode != "image" || arenaTexEdit2.Orient == null)
			{
				continue;
			}
			var (text2, text3) = SplitKey(key);
			if (text2.Equals(tex, StringComparison.OrdinalIgnoreCase))
			{
				if (text3 != null && text3.Equals(arch, StringComparison.OrdinalIgnoreCase))
				{
					return arenaTexEdit2.Orient;
				}
				if (text3 == null && arenaOrient == null)
				{
					arenaOrient = arenaTexEdit2.Orient;
				}
			}
		}
		return arenaOrient;
	}

	private static (bool flipU, bool flipV)? PieceLook(LevelMesh mesh, double[] f)
	{
		global::System.Numerics.Vector2[] uv = mesh.Uv;
		global::System.Numerics.Vector3 value = default;
		global::System.Numerics.Vector3 value2 = default;
		global::System.Numerics.Vector3 value3 = default;
		float num = 0f;
		for (int i = 0; i + 2 < mesh.Idx.Length; i += 3)
		{
			int num2 = mesh.Idx[i];
			int num3 = mesh.Idx[i + 1];
			int num4 = mesh.Idx[i + 2];
			if (num2 >= mesh.Pos.Length || num3 >= mesh.Pos.Length || num4 >= mesh.Pos.Length || num2 >= uv.Length || num3 >= uv.Length || num4 >= uv.Length || !In(mesh.Pos[num2]) || !In(mesh.Pos[num3]) || !In(mesh.Pos[num4]))
			{
				continue;
			}
			global::System.Numerics.Vector3 vector = mesh.Pos[num3] - mesh.Pos[num2];
			global::System.Numerics.Vector3 vector2 = mesh.Pos[num4] - mesh.Pos[num2];
			global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Cross(vector, vector2);
			float num5 = vector3.Length() / 2f;
			if (num5 < 1E-08f)
			{
				continue;
			}
			float num6 = uv[num3].X - uv[num2].X;
			float num7 = uv[num3].Y - uv[num2].Y;
			float num8 = uv[num4].X - uv[num2].X;
			float num9 = uv[num4].Y - uv[num2].Y;
			float num10 = num6 * num9 - num8 * num7;
			if (!(MathF.Abs(num10) < 1E-12f))
			{
				global::System.Numerics.Vector3 value4 = (vector * num9 - vector2 * num7) / num10;
				global::System.Numerics.Vector3 value5 = (vector2 * num6 - vector * num8) / num10;
				if (!(value4.LengthSquared() < 1E-12f) && !(value5.LengthSquared() < 1E-12f))
				{
					value += global::System.Numerics.Vector3.Normalize(value4) * num5;
					value2 += global::System.Numerics.Vector3.Normalize(value5) * num5;
					value3 += vector3 / 2f;
					num += num5;
				}
			}
		}
		if (num <= 0f || value3.Length() <= 0.5f * num)
		{
			return null;
		}
		value3 = global::System.Numerics.Vector3.Normalize(value3);
		if (MathF.Abs(value3.Z) > 0.85f || value.LengthSquared() < 1E-12f || value2.LengthSquared() < 1E-12f)
		{
			return null;
		}
		value = global::System.Numerics.Vector3.Normalize(value);
		value2 = global::System.Numerics.Vector3.Normalize(value2);
		if (MathF.Abs(value.Z) > 0.5f || MathF.Abs(value2.Z) < 0.5f)
		{
			return null;
		}
		global::System.Numerics.Vector3 value6 = global::System.Numerics.Vector3.Cross(global::System.Numerics.Vector3.UnitZ, value3);
		if (value6.LengthSquared() < 1E-08f)
		{
			return null;
		}
		value6 = global::System.Numerics.Vector3.Normalize(value6);
		return (global::System.Numerics.Vector3.Dot(value, value6) < 0f, value2.Z > 0f);
		bool In(global::System.Numerics.Vector3 p)
		{
			if ((double)p.X >= f[8] - 0.019999999552965164 && (double)p.Y >= f[9] - 0.019999999552965164 && (double)p.Z >= f[10] - 0.019999999552965164 && (double)p.X <= f[11] + 0.019999999552965164 && (double)p.Y <= f[12] + 0.019999999552965164)
			{
				return (double)p.Z <= f[13] + 0.019999999552965164;
			}
			return false;
		}
	}

	private static int FixZeroVertexAlpha(ArenaBase b, HashSet<string> hidden, List<ArenaClone> clones, Func<string, byte[]?> read, string outDir, Report rep)
	{
		List<string> models = (from e in b.Mlos.SelectMany((ArenaMlo m) => m.Entities)
			select e.Archetype into a
			where !string.IsNullOrEmpty(a) && !hidden.Contains(a) && b.Has(a + ".ydr")
			select a).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		models.AddRange(from c in clones
			where models.Contains(c.Src, StringComparer.OrdinalIgnoreCase)
			select c.Name);
		int fixedGeoms = 0;
		Parallel.ForEach(models, new ParallelOptions
		{
			MaxDegreeOfParallelism = Workers
		}, (string arch) =>
		{
			string text = arch + ".ydr";
			string path = Path.Combine(outDir, text);
			try
			{
				byte[] array = (File.Exists(path) ? File.ReadAllBytes(path) : read(text));
				if (array != null)
				{
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(array);
					if (ydrFile.Drawable != null)
					{
						int num = RaiseZeroVertexAlpha(ydrFile.Drawable);
						if (num != 0)
						{
							File.WriteAllBytes(path, ydrFile.Save());
							lock (rep)
							{
								if (!rep.Files.Contains(text, StringComparer.OrdinalIgnoreCase))
								{
									rep.Files.Add(text);
								}
								fixedGeoms += num;
								return;
							}
						}
					}
				}
			}
			catch (Exception ex)
			{
				lock (rep)
				{
					rep.Warnings.Add(text + ": альфа вершин не исправлена - " + ex.Message);
				}
			}
		});
		return fixedGeoms;
	}

	private static int RelightLikeHall(ArenaBase b, YtypDocs docs, IReadOnlySet<uint>? gameTcMods = null, Report? rep = null)
	{
		Archetype archetype = MloArch("mj_ma_int2_shell_col");
		if (archetype == null)
		{
			return 0;
		}
		string text = (from t in Timecycles(Peek(archetype, "mj_ma_int2_shell_col"))
			select t.InnerText).FirstOrDefault();
		if (text == null)
		{
			return 0;
		}
		uint targetHash = MetaHashOf(text);
		if (gameTcMods != null && !gameTcMods.Contains(targetHash))
		{
			if (rep != null)
			{
				rep.HallTimecycleMissing = text;
			}
			return 0;
		}
		int num = 0;
		foreach (ArenaMlo item in b.Mlos.Where((ArenaMlo m) => !m.Name.Equals("mj_ma_int2_shell_col", StringComparison.OrdinalIgnoreCase)))
		{
			Archetype archetype2 = MloArch(item.Name);
			if (archetype2 == null || !Timecycles(Peek(archetype2, item.Name)).Any((XmlElement t) => MetaHashOf(t.InnerText) != targetHash))
			{
				continue;
			}
			foreach (XmlElement item2 in from t in Timecycles(MloItem(docs.Edit(archetype2.Ytyp), item.Name))
				where MetaHashOf(t.InnerText) != targetHash
				select t)
			{
				item2.InnerText = text;
				num++;
			}
		}
		return num;
		Archetype? MloArch(string mloName)
		{
			if (!b.Archetypes.TryGetValue(JenkHash.GenHash(mloName.ToLowerInvariant()), out Archetype value) || value.Ytyp == null)
			{
				return null;
			}
			return value;
		}
		static XmlElement? MloItem(XmlDocument doc, string mloName)
		{
			return FindArchetype(doc, JenkHash.GenHash(mloName.ToLowerInvariant()));
		}
		static XmlElement? Peek(Archetype a, string mloName)
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(MetaXml.GetXml(a.Ytyp, out var _));
			return MloItem(xmlDocument, mloName);
		}
		static IEnumerable<XmlElement> Timecycles(XmlElement? mlo)
		{
			object obj;
			if (mlo == null)
			{
				obj = null;
			}
			else
			{
				XmlNodeList? xmlNodeList = mlo.SelectNodes("rooms/Item/timecycleName");
				obj = ((xmlNodeList != null) ? (from XmlElement t in xmlNodeList
					where !string.IsNullOrWhiteSpace(t.InnerText)
					select t) : null);
			}
			if (obj == null)
			{
				IEnumerable<XmlElement> enumerable = Enumerable.Empty<XmlElement>();
				obj = enumerable;
			}
			return (IEnumerable<XmlElement>)obj;
		}
	}

	private static int LiftArenaLight(ArenaBase b, HashSet<string> hidden, List<ArenaClone> clones, Func<string, byte[]?> read, string outDir, Report rep)
	{
		List<string> models = (from e in b.Mlos.SelectMany((ArenaMlo m) => m.Entities)
			select e.Archetype into a
			where !string.IsNullOrEmpty(a) && !hidden.Contains(a) && b.Has(a + ".ydr")
			select a).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		models.AddRange(from c in clones
			where models.Contains(c.Src, StringComparer.OrdinalIgnoreCase)
			select c.Name);
		int lifted = 0;
		Parallel.ForEach(models, new ParallelOptions
		{
			MaxDegreeOfParallelism = Workers
		}, (string arch) =>
		{
			string text = arch + ".ydr";
			string path = Path.Combine(outDir, text);
			try
			{
				byte[] array = (File.Exists(path) ? File.ReadAllBytes(path) : read(text));
				if (array != null)
				{
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(array);
					if (ydrFile.Drawable != null && RaiseNaturalLight(ydrFile.Drawable) != 0)
					{
						File.WriteAllBytes(path, ydrFile.Save());
						lock (rep)
						{
							if (!rep.Files.Contains(text, StringComparer.OrdinalIgnoreCase))
							{
								rep.Files.Add(text);
							}
							lifted++;
							return;
						}
					}
				}
			}
			catch (Exception ex)
			{
				lock (rep)
				{
					rep.Warnings.Add(text + ": свет вершин не поправлен - " + ex.Message);
				}
			}
		});
		return lifted;
	}

	public static int RaiseNaturalLight(DrawableBase d)
	{
		int num = 0;
		int c = 4;
		foreach (VertexData item in LitVertexData(d, cutout: true))
		{
			int vertexCount = item.VertexCount;
			int num2 = 0;
			for (int i = 0; i < vertexCount; i++)
			{
				Color colour = item.GetColour(i, c);
				if (colour.R <= 16 && colour.G <= 16 && colour.A > 0)
				{
					num2++;
				}
			}
			bool flag = num2 * 2 > vertexCount;
			for (int j = 0; j < vertexCount; j++)
			{
				Color colour2 = item.GetColour(j, c);
				if (flag)
				{
					if (colour2.A == 0 || (colour2.R == byte.MaxValue && colour2.G == byte.MaxValue))
					{
						continue;
					}
					item.SetColour(j, c, new Color(byte.MaxValue, byte.MaxValue, colour2.B, colour2.A));
				}
				else
				{
					if (colour2.R != 0 || colour2.G == 0)
					{
						continue;
					}
					item.SetColour(j, c, new Color(colour2.G, colour2.G, colour2.B, colour2.A));
				}
				num++;
			}
		}
		return num;
	}

	private static IEnumerable<VertexData> LitVertexData(DrawableBase d, bool cutout = false)
	{
		ShaderFX[] shaders = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		DrawableModelsBlock drawableModels = d.DrawableModels;
		if (drawableModels == null)
		{
			yield break;
		}
		HashSet<VertexData> done = new HashSet<VertexData>();
		foreach (DrawableModel item in new DrawableModel[4][] { drawableModels.High, drawableModels.Med, drawableModels.Low, drawableModels.VLow }.Where((DrawableModel[] l) => l != null).SelectMany((DrawableModel[] l) => l))
		{
			DrawableGeometry[] array = item?.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array)
			{
				ShaderFX shaderFX = ((drawableGeometry != null && drawableGeometry.ShaderID < shaders.Length) ? shaders[drawableGeometry.ShaderID] : null);
				if (shaderFX != null && ((shaderFX.RenderBucket == 0 && (LitShaders.Contains(shaderFX.Name.Hash) || LitShaders.Contains(shaderFX.FileName.Hash))) || (cutout && (CutoutShaders.Contains(shaderFX.Name.Hash) || CutoutShaders.Contains(shaderFX.FileName.Hash)))))
				{
					VertexData vertexData = drawableGeometry.VertexData;
					VertexDeclaration vertexDeclaration = vertexData?.Info;
					if (vertexData?.VertexBytes != null && vertexDeclaration != null && done.Add(vertexData) && ((vertexDeclaration.Flags >> 4) & 1) != 0 && vertexDeclaration.GetComponentType(4) == VertexComponentType.Colour)
					{
						yield return vertexData;
					}
				}
			}
		}
	}

	public static int RaiseZeroVertexAlpha(DrawableBase d)
	{
		int num = 0;
		foreach (VertexData item in LitVertexData(d))
		{
			int c = 4;
			int vertexCount = item.VertexCount;
			int num2 = 0;
			for (int i = 0; i < vertexCount; i++)
			{
				Color colour = item.GetColour(i, c);
				if (colour.A == 0 && (colour.R > 0 || colour.G > 0))
				{
					num2++;
				}
			}
			if (num2 * 2 <= vertexCount)
			{
				continue;
			}
			for (int j = 0; j < vertexCount; j++)
			{
				Color colour2 = item.GetColour(j, c);
				if (colour2.A == 0 && (colour2.R != 0 || colour2.G != 0))
				{
					item.SetColour(j, c, new Color((colour2.R == 0) ? colour2.G : colour2.R, colour2.G, colour2.B, byte.MaxValue));
				}
			}
			num++;
		}
		return num;
	}

	private static Dictionary<string, ArenaTexEdit> VideoEdits(ArenaRecipe r)
	{
		return r.Textures.Where((KeyValuePair<string, ArenaTexEdit> kv) => kv.Value.Mode == "video" && kv.Value.Cols > 0 && kv.Value.Rows > 0 && kv.Value.Frames > 1).GroupBy((KeyValuePair<string, ArenaTexEdit> kv) => BaseName(kv.Key), StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, KeyValuePair<string, ArenaTexEdit>> g) => g.Key, (IGrouping<string, KeyValuePair<string, ArenaTexEdit>> g) => g.First().Value, StringComparer.OrdinalIgnoreCase);
	}

	private static (ArenaRecipe r, Func<string, byte[]?> image) VideoStills(ArenaBase b, ArenaRecipe r, Func<string, byte[]?> image, Dictionary<string, ArenaTexEdit> videos, Dictionary<string, List<VideoUse>> uses, List<ArenaClone> clones, Report rep)
	{
		Dictionary<string, string> cloneOf = clones.ToDictionary((ArenaClone c) => c.Name, (ArenaClone c) => c.Src, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, ArenaTexEdit> dictionary = null;
		Dictionary<string, byte[]> frames = new Dictionary<string, byte[]>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, ArenaTexEdit> video in videos)
		{
			var (key, v) = video;
			List<string> list = (from kv in uses
				where kv.Value.Any((VideoUse u) => u.Video == v)
				select kv.Key).ToList();
			if (list.Any((string a) => VideoPlayable(b, a, cloneOf)))
			{
				continue;
			}
			foreach (string item in r.Textures.Keys.Where((string k) => BaseName(k).Equals(key, StringComparison.OrdinalIgnoreCase)).ToList())
			{
				ArenaTexEdit arenaTexEdit2 = r.Textures[item];
				if (arenaTexEdit2.Mode != "video" || string.IsNullOrEmpty(arenaTexEdit2.Image))
				{
					continue;
				}
				string text2 = $"still_{arenaTexEdit2.Image}_{arenaTexEdit2.Cols}x{arenaTexEdit2.Rows}_{arenaTexEdit2.Frames}";
				if (!frames.ContainsKey(text2))
				{
					byte[] array = null;
					try
					{
						byte[] array2 = image(arenaTexEdit2.Image);
						if (array2 != null)
						{
							array = VideoStill(arenaTexEdit2, array2);
						}
					}
					catch (Exception ex)
					{
						rep.Warnings.Add(item + ": кадр из видео не вырезан - " + ex.Message);
					}
					if (array == null)
					{
						continue;
					}
					frames[text2] = array;
				}
				if (dictionary == null)
				{
					dictionary = new Dictionary<string, ArenaTexEdit>(r.Textures, StringComparer.OrdinalIgnoreCase);
				}
				dictionary[item] = StillEdit(arenaTexEdit2, text2, frames[text2]);
				rep.Warnings.Add(item + ": видео на " + ((list.Count > 0) ? string.Join(", ", list) : "этой текстуре") + " игра не прокрутит (модели нет в ytyp основы) - стоит кадр из него");
			}
		}
		if (dictionary == null)
		{
			return (r: r, image: image);
		}
		Func<string, byte[]?> src = image;
		return (r: r.WithTextures(dictionary), image: (string id) => (!frames.TryGetValue(id, out byte[] value)) ? src(id) : value);
	}

	private static ArenaTexEdit StillEdit(ArenaTexEdit e, string id, byte[] png)
	{
		double value = e.Aspect ?? 1.0;
		try
		{
			MagickImageInfo magickImageInfo = new MagickImageInfo(png);
			if (magickImageInfo.Height != 0)
			{
				value = (double)magickImageInfo.Width / (double)magickImageInfo.Height;
			}
		}
		catch
		{
		}
		return new ArenaTexEdit
		{
			Mode = "image",
			Image = id,
			Rect = e.Rect,
			Rects = e.Rects,
			Aspect = value,
			Fit = "stretch",
			Frame = e.Frame,
			Clear = e.Clear
		};
	}

	internal static byte[]? VideoStill(ArenaTexEdit e, byte[] atlasBytes)
	{
		int cols = Math.Max(1, e.Cols);
		int num = Math.Max(1, e.Rows);
		int num2 = Math.Clamp(e.Frames, 1, cols * num);
		VideoGate.Wait();
		try
		{
			using MagickImage magickImage = new MagickImage(atlasBytes);
			int W = (int)magickImage.Width;
			int H = (int)magickImage.Height;
			double cw = (double)W / (double)cols;
			double ch = (double)H / (double)num;
			int w = Math.Max(1, (int)Math.Round(cw));
			int num3 = Math.Max(1, (int)Math.Round(ch));
			ArenaFrameStrip frame = e.Frame;
			int num4;
			if (frame != null)
			{
				double strip = frame.Strip;
				if (strip > 0.0 && strip < 0.5)
				{
					num4 = Math.Max(1, (int)Math.Round((double)num3 * frame.Strip));
					goto IL_0100;
				}
			}
			num4 = 0;
			goto IL_0100;
			IL_0100:
			int num5 = num4;
			int fh = Math.Max(1, num3 - num5);
			int k = 0;
			double num6 = -1.0;
			using (IPixelCollection<ushort> pixelCollection = magickImage.GetPixels())
			{
				int channelCount = (int)magickImage.ChannelCount;
				for (int i = 0; i < 9; i++)
				{
					int num7 = Math.Min(num2 - 1, (int)(((double)i + 0.5) * (double)num2 / 9.0));
					(int x, int y) tuple = Cell(num7);
					int item = tuple.x;
					int item2 = tuple.y;
					ushort[] area = pixelCollection.GetArea(item, item2, (uint)w, (uint)fh);
					if (area == null || channelCount < 3)
					{
						continue;
					}
					double num8 = 0.0;
					double num9 = 0.0;
					int num10 = 0;
					int num11 = Math.Max(1, w * fh / 4096);
					for (int j = 0; j < w * fh; j += num11)
					{
						int num12 = j * channelCount;
						double num13 = 0.299 * (double)(int)area[num12] + 0.587 * (double)(int)area[num12 + 1] + 0.114 * (double)(int)area[num12 + 2];
						num8 += num13;
						num9 += num13 * num13;
						num10++;
					}
					if (num10 != 0)
					{
						double num14 = num9 / (double)num10 - num8 / (double)num10 * (num8 / (double)num10);
						if (num14 > num6 * 1.0001)
						{
							num6 = num14;
							k = num7;
						}
					}
				}
			}
			var (x, y) = Cell(k);
			magickImage.Crop(new MagickGeometry(x, y, (uint)w, (uint)fh));
			magickImage.ResetPage();
			magickImage.Alpha(AlphaOption.Off);
			return magickImage.ToByteArray(MagickFormat.Png);
			(int x, int y) Cell(int num15)
			{
				return (x: Math.Min(W - w, (int)Math.Round((double)(num15 % cols) * cw)), y: Math.Min(H - fh, (int)Math.Round((double)(num15 / cols) * ch)));
			}
		}
		finally
		{
			VideoGate.Release();
		}
	}
}
