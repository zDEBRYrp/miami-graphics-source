using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using ImageMagick;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using SharpDX;

namespace MiamiGraphics.Core.Services;

public static class VectorMapCreator
{
	public sealed record PaletteEntry(string Rgba, long Vertices, string Group);

	public sealed record OverlayInfo(bool HasLabels, bool HasZones, long LabelTris, long ZoneTris);

	public sealed record StageOptions(bool AddLabels, bool AddZones, bool RemoveLabels = false, bool RemoveZones = false);

	public sealed record StageResult(bool Ok, string? Error, OverlayInfo BaseOverlays, bool LabelsAdded, bool ZonesAdded, IReadOnlyList<string> Warnings, bool LabelsRemoved = false, bool ZonesRemoved = false, bool Fort = false, LayerHeights? Layers = null);

	public sealed record LayerHeights(float Sea, float Land, float Buildings, float Roads, float Zones, float Labels);

	public sealed record MapPhoto(byte[] Image, float CenterX, float CenterY, float Width, float RotationDeg, bool AboveLabels, int Order = 0, float? Z = null);

	public sealed record MapStroke(uint Rgba, float Width, bool AboveLabels, IReadOnlyList<float> Points, bool Filled = false, int Order = 0, bool Triangles = false, float? Z = null, float Alpha = 1f);

	public sealed record BuildOptions(uint? SeaFill, IReadOnlyList<MapPhoto>? Photos = null, IReadOnlyList<MapStroke>? Strokes = null, bool RemoveWater = false, ReliefOptions? Relief = null, IReadOnlyList<string>? LayerOrder = null, IReadOnlyList<LabelErase>? LabelErase = null, bool ForPreview = false);

	public sealed record LabelErase(IReadOnlyList<float[]> Hulls, float Z0, float Z1);

	public sealed record ReliefOptions(uint Rgba, float Opacity);

	public sealed record BuildResult(bool Ok, string? Error, int MapTiles, int RasterTiles, IReadOnlyList<string> Warnings, string? LimitWarning = null, bool RadarWaterRemoved = false);

	private sealed class OverlayRules
	{
		private readonly record struct ZTri(ulong Key, uint Rgba, float Z, double AX, double AY, double BX, double BY, double CX, double CY)
		{
			public double Area => 0.5 * Math.Abs((BX - AX) * (CY - AY) - (CX - AX) * (BY - AY));
		}

		private enum ZKind
		{
			Mark,
			Text,
			Circle,
			Zone
		}

		private readonly record struct ZFeat(double Span, double Area, double Mean, double Fill, double Ring, double R, double CX, double CY, int Cover);

		private readonly HashSet<ulong>? _vanilla;

		private readonly HashSet<long>? _vanillaLand;

		private readonly HashSet<ulong> _zones = new HashSet<ulong>();

		private readonly HashSet<ulong> _lowMarks = new HashSet<ulong>();

		private readonly Dictionary<uint, uint> _landShade = new Dictionary<uint, uint>();

		private readonly HashSet<long> _land = new HashSet<long>();

		private readonly Dictionary<int, (uint Main, Dictionary<uint, long> Counts, long Total)> _base;

		private const float ReliefMaxZ = 5f;

		public float LabelBase { get; }

		public int LandShadeCount => _landShade.Count;

		private OverlayRules(VanillaIndex? vanilla, Dictionary<int, (uint, Dictionary<uint, long>, long)> baseLayers, float labelBase)
		{
			_vanilla = vanilla?.Keys;
			_vanillaLand = vanilla?.Land;
			_base = baseLayers;
			LabelBase = labelBase;
		}

		public static OverlayRules For(IEnumerable<(string Name, YddFile Ydd)> ydds, VanillaIndex? vanilla)
		{
			Dictionary<int, (long Ink, long Colour)> layers = new Dictionary<int, (long, long)>();
			Dictionary<int, Dictionary<uint, long>> lows = new Dictionary<int, Dictionary<uint, long>>();
			foreach (var ydd in ydds)
			{
				ForEachTriangle(ydd.Ydd, (Tri t) =>
				{
					int key = Layer(t.Z);
					string text = Classify(t.Rgba);
					if (!(text == "hidden"))
					{
						if (t.Z > 12.5f)
						{
							(long, long) valueOrDefault = layers.GetValueOrDefault(key);
							if (text != "grey")
							{
								valueOrDefault.Item2++;
							}
							else
							{
								if (!IsInk(t.Rgba))
								{
									return;
								}
								valueOrDefault.Item1++;
							}
							layers[key] = valueOrDefault;
						}
						else
						{
							if (!lows.TryGetValue(key, out Dictionary<uint, long> value))
							{
								value = (lows[key] = new Dictionary<uint, long>());
							}
							value[t.Rgba] = value.GetValueOrDefault(t.Rgba) + 1;
						}
					}
				});
			}
			float num = float.PositiveInfinity;
			foreach (var (num3, tuple2) in layers.OrderBy((KeyValuePair<int, (long Ink, long Colour)> kv) => kv.Key))
			{
				if (tuple2.Item1 + tuple2.Item2 >= 500 && tuple2.Item1 >= tuple2.Item2)
				{
					num = num3;
					break;
				}
			}
			Dictionary<int, (uint, Dictionary<uint, long>, long)> baseLayers = lows.ToDictionary((KeyValuePair<int, Dictionary<uint, long>> kv) => kv.Key, (KeyValuePair<int, Dictionary<uint, long>> kv) => (Key: kv.Value.MaxBy((KeyValuePair<uint, long> c) => c.Value).Key, Value: kv.Value, kv.Value.Values.Sum()));
			OverlayRules rules = new OverlayRules(vanilla, baseLayers, num);
			if (vanilla != null)
			{
				foreach (var ydd2 in ydds)
				{
					ForEachTriangleXY(ydd2.Ydd, (Tri t, (float X, float Y) a, (float X, float Y) b, (float X, float Y) c) =>
					{
						if (t.Z >= -1.5f && t.Z <= 12.5f && vanilla.Keys.Contains(t.Key))
						{
							MarkCells(rules._land, a, b, c);
						}
					});
				}
			}
			rules.FindZones(ydds);
			if (vanilla != null)
			{
				rules.FindLowMarks(ydds);
			}
			if (vanilla != null)
			{
				rules.FindLandShades(ydds);
			}
			Log($"подписи с {num} м, слоёв выше дорог {layers.Count}, районов выше дорог {rules._zones.Count:N0} треуг., разметки внизу {rules._lowMarks.Count:N0}, тёмный рельеф районов {string.Join(" ", rules._landShade.Select((KeyValuePair<uint, uint> kv) => $"{kv.Key:X8}->{kv.Value:X8}"))}.");
			return rules;
		}

		private void FindZones(IEnumerable<(string Name, YddFile Ydd)> ydds)
		{
			List<ZTri>[] array = new List<ZTri>[4];
			for (int i = 0; i < 4; i++)
			{
				array[i] = new List<ZTri>();
			}
			HashSet<VertexData> hashSet = new HashSet<VertexData>();
			foreach (var ydd in ydds)
			{
				Drawable[] array2 = DictDrawables(ydd.Ydd);
				for (int j = 0; j < array2.Length; j++)
				{
					DrawableModelsBlock drawableModelsBlock = array2[j]?.DrawableModels;
					if (drawableModelsBlock == null)
					{
						continue;
					}
					DrawableModel[][] array3 = new DrawableModel[4][] { drawableModelsBlock.High, drawableModelsBlock.Med, drawableModelsBlock.Low, drawableModelsBlock.VLow };
					for (int k = 0; k < 4; k++)
					{
						DrawableModel[] array4 = array3[k] ?? Array.Empty<DrawableModel>();
						for (int l = 0; l < array4.Length; l++)
						{
							DrawableGeometry[] array5 = array4[l]?.Geometries ?? Array.Empty<DrawableGeometry>();
							foreach (DrawableGeometry drawableGeometry in array5)
							{
								VertexData vd = drawableGeometry?.VertexData;
								ushort[] array6 = drawableGeometry?.IndexBuffer?.Indices;
								if (vd?.VertexBytes == null || array6 == null || !hashSet.Add(vd) || !TryLayout(vd, out var po, out var colOff))
								{
									continue;
								}
								for (int n = 0; n + 2 < array6.Length; n += 3)
								{
									Tri tri = MakeTri(vd, po, colOff, array6[n], array6[n + 1], array6[n + 2]);
									bool flag = tri.Z <= 12.5f;
									if (!flag)
									{
										string text = Classify(tri.Rgba);
										bool flag2 = ((text == "color" || text == "water") ? true : false);
										flag = !flag2;
									}
									if (!flag)
									{
										int v = array6[n];
										int v2 = array6[n + 1];
										int v3 = array6[n + 2];
										array[k].Add(new ZTri(tri.Key, tri.Rgba, tri.Z, X(v), Y(v), X(v2), Y(v2), X(v3), Y(v3)));
									}
								}
								double X(int num)
								{
									return BitConverter.ToSingle(vd.VertexBytes, num * vd.VertexStride + po);
								}
								double Y(int num)
								{
									return BitConverter.ToSingle(vd.VertexBytes, num * vd.VertexStride + po + 4);
								}
							}
						}
					}
				}
			}
			List<ZTri>[] array7 = array;
			foreach (List<ZTri> list in array7)
			{
				if (list.Count > 0)
				{
					FindZones(list);
				}
			}
		}

		private void FindZones(List<ZTri> tris)
		{
			List<(List<int>, ZFeat)> list = (from c in Components(tris)
				select (Tris: c, F: ZFeatures(tris, c))).ToList();
			ZKind[] kind = list.Select(((List<int> Tris, ZFeat F) it) => ClassifyZ(in it.F)).ToArray();
			FindZones(tris, list, kind);
		}

		private static List<List<int>> Components(List<ZTri> tris)
		{
			int[] parent = new int[tris.Count];
			for (int i = 0; i < parent.Length; i++)
			{
				parent[i] = i;
			}
			Dictionary<long, List<int>> dictionary = new Dictionary<long, List<int>>();
			for (int j = 0; j < tris.Count; j++)
			{
				ZTri zTri = tris[j];
				long[] array = new long[3]
				{
					VKey(zTri.AX, zTri.AY),
					VKey(zTri.BX, zTri.BY),
					VKey(zTri.CX, zTri.CY)
				};
				foreach (long key in array)
				{
					if (!dictionary.TryGetValue(key, out var value))
					{
						value = (dictionary[key] = new List<int>());
					}
					value.Add(j);
				}
			}
			foreach (List<int> value3 in dictionary.Values)
			{
				if (value3.Count < 2)
				{
					continue;
				}
				value3.Sort((int p, int q) => tris[p].Z.CompareTo(tris[q].Z));
				for (int num = 1; num < value3.Count; num++)
				{
					if (tris[value3[num]].Z - tris[value3[num - 1]].Z <= 3f)
					{
						int num2 = Find(value3[num - 1]);
						int num3 = Find(value3[num]);
						if (num2 != num3)
						{
							parent[num3] = num2;
						}
					}
				}
			}
			Dictionary<int, List<int>> dictionary2 = new Dictionary<int, List<int>>();
			for (int num4 = 0; num4 < tris.Count; num4++)
			{
				int key2 = Find(num4);
				if (!dictionary2.TryGetValue(key2, out var value2))
				{
					value2 = (dictionary2[key2] = new List<int>());
				}
				value2.Add(num4);
			}
			return dictionary2.Values.ToList();
			int Find(int x)
			{
				while (parent[x] != x)
				{
					parent[x] = parent[parent[x]];
					x = parent[x];
				}
				return x;
			}
			static long VKey(double x, double y)
			{
				return ((long)Math.Round(x * 10.0) << 32) ^ (uint)(long)Math.Round(y * 10.0);
			}
		}

		private void FindZones(List<ZTri> tris, List<(List<int> Tris, ZFeat F)> items, ZKind[] kind)
		{
			List<(double, double, double)> list = new List<(double, double, double)>();
			for (int i = 0; i < items.Count; i++)
			{
				if (kind[i] == ZKind.Circle)
				{
					list.Add((items[i].F.CX, items[i].F.CY, items[i].F.R));
				}
			}
			Dictionary<int, List<(double X, double Y)>> hulls = new Dictionary<int, List<(double, double)>>();
			for (int j = 0; j < items.Count; j++)
			{
				if (kind[j] == ZKind.Zone)
				{
					List<(double X, double Y)> pts = Points(tris, items[j].Tris);
					if (list.Any(((double X, double Y, double R) c) => Percentile(pts.Select(((double X, double Y) p) => Math.Abs(Math.Sqrt((p.X - c.X) * (p.X - c.X) + (p.Y - c.Y) * (p.Y - c.Y)) - c.R)), 95.0) < 0.04 * c.R))
					{
						kind[j] = ZKind.Circle;
					}
					else if (items[j].F.Span >= 120.0)
					{
						hulls[j] = ConvexHull(pts);
					}
				}
			}
			double gx0 = tris.Min((ZTri t) => Math.Min(t.AX, Math.Min(t.BX, t.CX))) - 50.0;
			double gy0 = tris.Min((ZTri t) => Math.Min(t.AY, Math.Min(t.BY, t.CY))) - 50.0;
			int gw = (int)((tris.Max((ZTri t) => Math.Max(t.AX, Math.Max(t.BX, t.CX))) - gx0) / 5.0) + 100;
			int gh = (int)((tris.Max((ZTri t) => Math.Max(t.AY, Math.Max(t.BY, t.CY))) - gy0) / 5.0) + 100;
			bool[,] grid = Region(hulls.Keys.Where((int i3) => !Small(i3)));
			Dictionary<long, HashSet<int>> dictionary = new Dictionary<long, HashSet<int>>();
			for (int num = 0; num < items.Count; num++)
			{
				if (kind[num] != ZKind.Zone)
				{
					continue;
				}
				foreach (var item2 in Points(tris, items[num].Tris))
				{
					long key = Cell(item2.X, item2.Y);
					if (!dictionary.TryGetValue(key, out var value))
					{
						value = (dictionary[key] = new HashSet<int>());
					}
					value.Add(num);
				}
			}
			int i2;
			for (i2 = 0; i2 < items.Count; i2++)
			{
				if (kind[i2] != ZKind.Zone || !Small(i2) || items[i2].F.Fill < 0.15)
				{
					continue;
				}
				bool flag = false;
				foreach (var item3 in Points(tris, items[i2].Tris))
				{
					if (In(grid, item3.X, item3.Y))
					{
						flag = true;
						break;
					}
					long num2 = (long)Math.Floor(item3.X / 50.0);
					long num3 = (long)Math.Floor(item3.Y / 50.0);
					for (long num4 = -1L; num4 <= 1; num4++)
					{
						if (flag)
						{
							break;
						}
						for (long num5 = -1L; num5 <= 1; num5++)
						{
							if (flag)
							{
								break;
							}
							if (dictionary.TryGetValue((num2 + num4 << 32) ^ (uint)(num3 + num5), out var value2) && value2.Any((int num11) => num11 != i2))
							{
								flag = true;
							}
						}
					}
					if (flag)
					{
						break;
					}
				}
				if (!flag)
				{
					kind[i2] = ZKind.Text;
					hulls.Remove(i2);
				}
			}
			bool[,] region = Region(hulls.Keys);
			float ztop = float.NegativeInfinity;
			for (int num6 = 0; num6 < items.Count; num6++)
			{
				if (kind[num6] != ZKind.Zone)
				{
					continue;
				}
				foreach (int item4 in items[num6].Tris)
				{
					ztop = Math.Max(ztop, tris[item4].Z);
				}
			}
			ztop += 0.5f;
			List<int> list2 = (from num11 in Enumerable.Range(0, items.Count)
				where kind[num11] == ZKind.Mark && items[num11].F.Mean >= 3.0 && items[num11].Tris.All((int ti) => tris[ti].Z <= ztop)
				select num11).ToList();
			foreach (int item5 in list2)
			{
				if (!(items[item5].F.Span < 120.0))
				{
					List<(double, double)> list3 = Points(tris, items[item5].Tris);
					if ((double)list3.Count(((double X, double Y) p) => Inside(p.X, p.Y)) >= 0.75 * (double)list3.Count)
					{
						kind[item5] = ZKind.Zone;
					}
				}
			}
			Dictionary<uint, double> dictionary2 = new Dictionary<uint, double>();
			Dictionary<uint, double> inZones = new Dictionary<uint, double>();
			for (int num7 = 0; num7 < items.Count; num7++)
			{
				foreach (int item6 in items[num7].Tris)
				{
					ZTri zTri = tris[item6];
					dictionary2[zTri.Rgba] = dictionary2.GetValueOrDefault(zTri.Rgba) + zTri.Area;
					if (kind[num7] == ZKind.Zone)
					{
						inZones[zTri.Rgba] = inZones.GetValueOrDefault(zTri.Rgba) + zTri.Area;
					}
				}
			}
			HashSet<uint> zoneColours = (from kv in dictionary2
				where inZones.GetValueOrDefault(kv.Key) >= 0.7 * kv.Value
				select kv.Key).ToHashSet();
			foreach (int item7 in list2)
			{
				if (kind[item7] == ZKind.Zone)
				{
					continue;
				}
				List<int> item = items[item7].Tris;
				double num8 = 0.0;
				double num9 = 0.0;
				foreach (int item8 in item)
				{
					ZTri zTri2 = tris[item8];
					num8 += zTri2.AX + zTri2.BX + zTri2.CX;
					num9 += zTri2.AY + zTri2.BY + zTri2.CY;
				}
				if (item.All((int ti) => zoneColours.Contains(tris[ti].Rgba) || Dark(tris[ti].Rgba)) && Inside(num8 / (double)(3 * item.Count), num9 / (double)(3 * item.Count)))
				{
					kind[item7] = ZKind.Zone;
				}
			}
			for (int num10 = 0; num10 < items.Count; num10++)
			{
				if (kind[num10] != ZKind.Zone)
				{
					continue;
				}
				foreach (int item9 in items[num10].Tris)
				{
					_zones.Add(tris[item9].Key);
				}
			}
			static long Cell(double x, double y)
			{
				return ((long)Math.Floor(x / 50.0) << 32) ^ (uint)(long)Math.Floor(y / 50.0);
			}
			static bool Dark(uint c)
			{
				return Math.Max(c >> 24, Math.Max((c >> 16) & 0xFF, (c >> 8) & 0xFF)) < 112;
			}
			bool In(bool[,] array, double x, double y)
			{
				int num11 = (int)((y - gy0) / 5.0);
				int num12 = (int)((x - gx0) / 5.0);
				if (num11 >= 0 && num11 < gh && num12 >= 0 && num12 < gw)
				{
					return array[num11, num12];
				}
				return false;
			}
			bool Inside(double x, double y)
			{
				return In(region, x, y);
			}
			bool[,] Region(IEnumerable<int> which)
			{
				bool[,] grid2 = new bool[gh, gw];
				foreach (int item10 in which)
				{
					FillConvex(grid2, hulls[item10].Select(((double X, double Y) p) => ((p.X - gx0) / 5.0, (p.Y - gy0) / 5.0)).ToList());
				}
				return Dilate(grid2, 5);
			}
			bool Small(int index)
			{
				if (items[index].F.Area < 25000.0)
				{
					return items[index].F.Span < 600.0;
				}
				return false;
			}
		}

		private void FindLowMarks(IEnumerable<(string Name, YddFile Ydd)> ydds)
		{
			List<ZTri>[] array = new List<ZTri>[4];
			for (int i = 0; i < 4; i++)
			{
				array[i] = new List<ZTri>();
			}
			HashSet<long> hashSet = new HashSet<long>();
			HashSet<VertexData> hashSet2 = new HashSet<VertexData>();
			foreach (var ydd in ydds)
			{
				Drawable[] array2 = DictDrawables(ydd.Ydd);
				for (int j = 0; j < array2.Length; j++)
				{
					DrawableModelsBlock drawableModelsBlock = array2[j]?.DrawableModels;
					if (drawableModelsBlock == null)
					{
						continue;
					}
					DrawableModel[][] array3 = new DrawableModel[4][] { drawableModelsBlock.High, drawableModelsBlock.Med, drawableModelsBlock.Low, drawableModelsBlock.VLow };
					for (int k = 0; k < 4; k++)
					{
						DrawableModel[] array4 = array3[k] ?? Array.Empty<DrawableModel>();
						for (int l = 0; l < array4.Length; l++)
						{
							DrawableGeometry[] array5 = array4[l]?.Geometries ?? Array.Empty<DrawableGeometry>();
							foreach (DrawableGeometry drawableGeometry in array5)
							{
								VertexData vd = drawableGeometry?.VertexData;
								ushort[] array6 = drawableGeometry?.IndexBuffer?.Indices;
								if (vd?.VertexBytes == null || array6 == null || !hashSet2.Add(vd) || !TryLayout(vd, out var po, out var colOff))
								{
									continue;
								}
								for (int n = 0; n + 2 < array6.Length; n += 3)
								{
									Tri t = MakeTri(vd, po, colOff, array6[n], array6[n + 1], array6[n + 2]);
									int v = array6[n];
									int v2 = array6[n + 1];
									int v3 = array6[n + 2];
									if (t.Z > 12.5f)
									{
										if (_zones.Contains(t.Key))
										{
											hashSet.Add(CellOf(X(v), Y(v)));
											hashSet.Add(CellOf(X(v2), Y(v2)));
											hashSet.Add(CellOf(X(v3), Y(v3)));
										}
									}
									else if (IsZone(in t) || IsTintedBase(in t))
									{
										array[k].Add(new ZTri(t.Key, t.Rgba, t.Z, X(v), Y(v), X(v2), Y(v2), X(v3), Y(v3)));
									}
								}
								double X(int num8)
								{
									return BitConverter.ToSingle(vd.VertexBytes, num8 * vd.VertexStride + po);
								}
								double Y(int num8)
								{
									return BitConverter.ToSingle(vd.VertexBytes, num8 * vd.VertexStride + po + 4);
								}
							}
						}
					}
				}
			}
			List<ZTri>[] array7 = array;
			foreach (List<ZTri> tris in array7)
			{
				if (tris.Count == 0)
				{
					continue;
				}
				List<List<int>> list = Components(tris);
				Dictionary<long, int> dictionary = new Dictionary<long, int>();
				for (int num = 0; num < list.Count; num++)
				{
					foreach (var item in Points(tris, list[num]))
					{
						long key = CellOf(item.X, item.Y);
						if (!dictionary.TryGetValue(key, out var value))
						{
							dictionary[key] = num;
						}
						else if (value != num)
						{
							dictionary[key] = -1;
						}
					}
				}
				for (int num2 = 0; num2 < list.Count; num2++)
				{
					if (list[num2].Any((int ti) => tris[ti].Z < 9f))
					{
						continue;
					}
					ZFeat zFeat = ZFeatures(tris, list[num2]);
					if (zFeat.Area >= 25000.0 || zFeat.Span >= 600.0 || zFeat.Fill < 0.15)
					{
						continue;
					}
					bool flag = false;
					foreach (var item2 in Points(tris, list[num2]))
					{
						long num3 = (long)Math.Floor(item2.X / 50.0);
						long num4 = (long)Math.Floor(item2.Y / 50.0);
						for (long num5 = -1L; num5 <= 1; num5++)
						{
							if (flag)
							{
								break;
							}
							for (long num6 = -1L; num6 <= 1; num6++)
							{
								if (flag)
								{
									break;
								}
								long num7 = Cell(num3 + num5, num4 + num6);
								if (hashSet.Contains(num7) || (dictionary.TryGetValue(num7, out var value2) && value2 != num2))
								{
									flag = true;
								}
							}
						}
						if (flag)
						{
							break;
						}
					}
					if (flag)
					{
						continue;
					}
					foreach (int item3 in list[num2])
					{
						_lowMarks.Add(tris[item3].Key);
					}
				}
			}
			static long Cell(long cx, long cy)
			{
				return (cx << 32) ^ (uint)cy;
			}
			static long CellOf(double x, double y)
			{
				return Cell((long)Math.Floor(x / 50.0), (long)Math.Floor(y / 50.0));
			}
		}

		private void FindLandShades(IEnumerable<(string Name, YddFile Ydd)> ydds)
		{
			Dictionary<uint, double> area = new Dictionary<uint, double>();
			foreach (var ydd in ydds)
			{
				ForEachTriangleXY(ydd.Ydd, (Tri t, (float X, float Y) a, (float X, float Y) b, (float X, float Y) c) =>
				{
					if (!(t.Z < -5f) && !(t.Z >= 5f) && IsTint(t.Rgba) && (IsZone(in t) || IsTintedBase(in t)))
					{
						double num8 = 0.5 * (double)Math.Abs((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y));
						area[t.Rgba] = area.GetValueOrDefault(t.Rgba) + num8;
					}
				});
			}
			foreach (KeyValuePair<uint, double> item8 in area)
			{
				item8.Deconstruct(out var key, out var value);
				uint num = key;
				double num2 = value;
				(double H, double S, double L) tuple = Hsl(num);
				double item = tuple.H;
				double item2 = tuple.S;
				double item3 = tuple.L;
				uint num3 = num;
				double num4 = num2;
				foreach (KeyValuePair<uint, double> item9 in area)
				{
					item9.Deconstruct(out key, out value);
					uint num5 = key;
					double num6 = value;
					if (num5 != num && !(num6 <= num4))
					{
						(double H, double S, double L) tuple2 = Hsl(num5);
						double item4 = tuple2.H;
						double item5 = tuple2.S;
						double item6 = tuple2.L;
						double num7 = Math.Abs(item4 - item);
						num7 = Math.Min(num7, 360.0 - num7);
						if (num7 <= 6.0 && Math.Abs(item5 - item2) <= 0.15 && item6 > item3 && item3 >= 0.6 * item6)
						{
							num3 = num5;
							num4 = num6;
						}
					}
				}
				if (num3 != num)
				{
					_landShade[num] = num3;
				}
			}
			static (double H, double S, double L) Hsl(uint c)
			{
				double num8 = (double)(c >> 24) / 255.0;
				double num9 = (double)((c >> 16) & 0xFF) / 255.0;
				double num10 = (double)((c >> 8) & 0xFF) / 255.0;
				double num11 = Math.Max(num8, Math.Max(num9, num10));
				double num12 = Math.Min(num8, Math.Min(num9, num10));
				double num13 = (num11 + num12) / 2.0;
				double num14 = num11 - num12;
				if (num14 < 1E-09)
				{
					return (H: 0.0, S: 0.0, L: num13);
				}
				double item7 = ((num13 > 0.5) ? (num14 / (2.0 - num11 - num12)) : (num14 / (num11 + num12)));
				return (H: ((num11 == num8) ? ((num9 - num10) / num14 + (double)((num9 < num10) ? 6 : 0)) : ((num11 == num9) ? ((num10 - num8) / num14 + 2.0) : ((num8 - num9) / num14 + 4.0))) * 60.0, S: item7, L: num13);
			}
		}

		public uint ZoneColour(float z, uint colour)
		{
			if (!(z >= -5f) || !(z < 5f) || !_landShade.TryGetValue(colour, out var value))
			{
				return colour;
			}
			return value;
		}

		private static ZKind ClassifyZ(in ZFeat f)
		{
			if (f.Span < 120.0)
			{
				return ZKind.Mark;
			}
			if (f.Mean < 3.0 && (!(f.Span >= 300.0) || !(f.Fill < 0.15)))
			{
				return ZKind.Text;
			}
			if (f.Ring < 0.04 && f.Fill < 0.5 && f.Cover >= 90 && f.R > 30.0 && f.R < 2000.0)
			{
				return ZKind.Circle;
			}
			if (f.Fill >= 0.5 && f.Area < 25000.0)
			{
				return ZKind.Mark;
			}
			return ZKind.Zone;
		}

		private static List<(double X, double Y)> Points(List<ZTri> tris, List<int> comp)
		{
			List<(double, double)> list = new List<(double, double)>(comp.Count * 3);
			foreach (int item in comp)
			{
				ZTri zTri = tris[item];
				list.Add((zTri.AX, zTri.AY));
				list.Add((zTri.BX, zTri.BY));
				list.Add((zTri.CX, zTri.CY));
			}
			return list;
		}

		private static ZFeat ZFeatures(List<ZTri> tris, List<int> comp)
		{
			List<(double, double)> list = Points(tris, comp);
			double num = list.Min(((double X, double Y) p) => p.X);
			double num2 = list.Max(((double X, double Y) p) => p.X);
			double num3 = list.Min(((double X, double Y) p) => p.Y);
			double num4 = list.Max(((double X, double Y) p) => p.Y);
			double span = Math.Max(num2 - num, num4 - num3);
			double num5 = comp.Sum((int ti) => tris[ti].Area);
			double num6 = Math.Max(PolygonArea(ConvexHull(list)), 1E-06);
			double mx = list.Average(((double X, double Y) p) => p.X);
			double my = list.Average(((double X, double Y) p) => p.Y);
			double num7 = 0.0;
			double num8 = 0.0;
			double num9 = 0.0;
			double num10 = 0.0;
			double num11 = 0.0;
			double i = list.Count;
			double num12 = 0.0;
			double num13 = 0.0;
			double num14 = 0.0;
			foreach (var item4 in list)
			{
				double item = item4.Item1;
				double item2 = item4.Item2;
				double num15 = item - mx;
				double num16 = item2 - my;
				double num17 = num15 * num15 + num16 * num16;
				num7 += num15 * num15;
				num8 += num15 * num16;
				num9 += num16 * num16;
				num10 += num15;
				num11 += num16;
				num12 += num15 * num17;
				num13 += num16 * num17;
				num14 += num17;
			}
			(double, double, double) tuple = Solve3(4.0 * num7, 4.0 * num8, 2.0 * num10, 4.0 * num8, 4.0 * num9, 2.0 * num11, 2.0 * num10, 2.0 * num11, i, 2.0 * num12, 2.0 * num13, num14);
			double ccx = tuple.Item1;
			double ccy = tuple.Item2;
			double item3 = tuple.Item3;
			double R = Math.Sqrt(Math.Max(item3 + ccx * ccx + ccy * ccy, 1E-09));
			double ring = Percentile(list.Select(((double X, double Y) p) => Math.Abs(Math.Sqrt((p.X - mx - ccx) * (p.X - mx - ccx) + (p.Y - my - ccy) * (p.Y - my - ccy)) - R)), 95.0) / R;
			int cover = list.Select(((double X, double Y) p) => (int)Math.Floor((Math.Atan2(p.Y - my - ccy, p.X - mx - ccx) * 180.0 / Math.PI + 180.0) / 10.0)).Distinct().Count() * 10;
			return new ZFeat(span, num5, num5 / (double)comp.Count, num5 / num6, ring, R, ccx + mx, ccy + my, cover);
		}

		private static (double, double, double) Solve3(double a, double b, double c, double d, double e, double f, double g, double h, double i, double r1, double r2, double r3)
		{
			double num = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
			if (Math.Abs(num) < 1E-12)
			{
				return (0.0, 0.0, 0.0);
			}
			double item = (r1 * (e * i - f * h) - b * (r2 * i - f * r3) + c * (r2 * h - e * r3)) / num;
			double item2 = (a * (r2 * i - f * r3) - r1 * (d * i - f * g) + c * (d * r3 - r2 * g)) / num;
			double item3 = (a * (e * r3 - r2 * h) - b * (d * r3 - r2 * g) + r1 * (d * h - e * g)) / num;
			return (item, item2, item3);
		}

		private static double Percentile(IEnumerable<double> values, double q)
		{
			double[] array = values.OrderBy((double x) => x).ToArray();
			if (array.Length == 0)
			{
				return double.PositiveInfinity;
			}
			double num = (double)(array.Length - 1) * q / 100.0;
			int num2 = (int)Math.Floor(num);
			int num3 = Math.Min(num2 + 1, array.Length - 1);
			return array[num2] + (array[num3] - array[num2]) * (num - (double)num2);
		}

		private static List<(double X, double Y)> ConvexHull(List<(double X, double Y)> pts)
		{
			List<(double, double)> list = (from q in pts.Distinct()
				orderby q.X, q.Y
				select q).ToList();
			if (list.Count < 3)
			{
				return list;
			}
			List<(double, double)> list2 = new List<(double, double)>();
			foreach (var item in list)
			{
				while (list2.Count >= 2)
				{
					if (!(Cross(list2[list2.Count - 2], list2[list2.Count - 1], item) <= 0.0))
					{
						break;
					}
					list2.RemoveAt(list2.Count - 1);
				}
				list2.Add(item);
			}
			int num = list2.Count + 1;
			for (int num2 = list.Count - 2; num2 >= 0; num2--)
			{
				while (list2.Count >= num)
				{
					if (!(Cross(list2[list2.Count - 2], list2[list2.Count - 1], list[num2]) <= 0.0))
					{
						break;
					}
					list2.RemoveAt(list2.Count - 1);
				}
				list2.Add(list[num2]);
			}
			list2.RemoveAt(list2.Count - 1);
			return list2;
			static double Cross((double X, double Y) o, (double X, double Y) a, (double X, double Y) b)
			{
				return (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
			}
		}

		private static double PolygonArea(List<(double X, double Y)> poly)
		{
			double num = 0.0;
			for (int i = 0; i < poly.Count; i++)
			{
				(double X, double Y) tuple = poly[i];
				double item = tuple.X;
				double item2 = tuple.Y;
				(double X, double Y) tuple2 = poly[(i + 1) % poly.Count];
				double item3 = tuple2.X;
				double item4 = tuple2.Y;
				num += item * item4 - item3 * item2;
			}
			return Math.Abs(num) / 2.0;
		}

		private static bool[,] Dilate(bool[,] grid, int r)
		{
			int length = grid.GetLength(0);
			int length2 = grid.GetLength(1);
			bool[,] array = new bool[length, length2];
			for (int i = 0; i < length; i++)
			{
				int num = -1073741824;
				for (int j = 0; j < length2; j++)
				{
					if (grid[i, j])
					{
						num = j;
					}
					if (j - num <= r)
					{
						array[i, j] = true;
					}
				}
				num = 1073741823;
				for (int num2 = length2 - 1; num2 >= 0; num2--)
				{
					if (grid[i, num2])
					{
						num = num2;
					}
					if (num - num2 <= r)
					{
						array[i, num2] = true;
					}
				}
			}
			bool[,] array2 = new bool[length, length2];
			for (int k = 0; k < length2; k++)
			{
				int num3 = -1073741824;
				for (int l = 0; l < length; l++)
				{
					if (array[l, k])
					{
						num3 = l;
					}
					if (l - num3 <= r)
					{
						array2[l, k] = true;
					}
				}
				num3 = 1073741823;
				for (int num4 = length - 1; num4 >= 0; num4--)
				{
					if (array[num4, k])
					{
						num3 = num4;
					}
					if (num3 - num4 <= r)
					{
						array2[num4, k] = true;
					}
				}
			}
			return array2;
		}

		private static void FillConvex(bool[,] grid, List<(double X, double Y)> poly)
		{
			if (poly.Count < 3)
			{
				return;
			}
			int length = grid.GetLength(0);
			int length2 = grid.GetLength(1);
			int num = Math.Max(0, (int)Math.Floor(poly.Min(((double X, double Y) p) => p.Y)));
			int num2 = Math.Min(length - 1, (int)Math.Ceiling(poly.Max(((double X, double Y) p) => p.Y)));
			for (int num3 = num; num3 <= num2; num3++)
			{
				double num4 = (double)num3 + 0.5;
				double num5 = double.PositiveInfinity;
				double num6 = double.NegativeInfinity;
				for (int num7 = 0; num7 < poly.Count; num7++)
				{
					var (num8, num9) = poly[num7];
					var (num10, num11) = poly[(num7 + 1) % poly.Count];
					if ((num9 <= num4 && num4 <= num11) || (num11 <= num4 && num4 <= num9))
					{
						double num12 = ((num9 == num11) ? Math.Min(num8, num10) : (num8 + (num4 - num9) * (num10 - num8) / (num11 - num9)));
						double val = ((num9 == num11) ? Math.Max(num8, num10) : num12);
						num5 = Math.Min(num5, num12);
						num6 = Math.Max(num6, val);
					}
				}
				if (!(num5 > num6))
				{
					for (int num13 = Math.Max(0, (int)Math.Floor(num5)); num13 <= Math.Min(length2 - 1, (int)Math.Floor(num6)); num13++)
					{
						grid[num3, num13] = true;
					}
				}
			}
		}

		private static int Layer(float z)
		{
			return (int)MathF.Floor(z);
		}

		private static bool IsInk(uint rgba)
		{
			uint num = rgba >> 24;
			if (num < 160)
			{
				return num <= 8;
			}
			return true;
		}

		public bool IsLabel(in Tri t)
		{
			if (t.Z <= 12.5f)
			{
				return _lowMarks.Contains(t.Key);
			}
			string text = Classify(t.Rgba);
			if (text == "hidden")
			{
				return false;
			}
			if (text == "grey")
			{
				if (!IsInk(t.Rgba))
				{
					return t.Z >= LabelBase;
				}
				return true;
			}
			return !_zones.Contains(t.Key);
		}

		private bool OverLand(in Tri t)
		{
			return _land.Contains(LandCellOf(t.CX, t.CY));
		}

		private bool ReplacesLand(in Tri t)
		{
			if (_vanillaLand != null && !OverLand(in t))
			{
				return _vanillaLand.Contains(LandCellOf(t.CX, t.CY));
			}
			return false;
		}

		public bool IsZone(in Tri t)
		{
			if (t.Z < -5f)
			{
				return false;
			}
			if (t.Z > 12.5f)
			{
				if (IsTint(t.Rgba))
				{
					return !IsLabel(in t);
				}
				return false;
			}
			if (_lowMarks.Contains(t.Key))
			{
				return false;
			}
			if (!IsTint(t.Rgba) && !IsTint(t.RgbaB) && !IsTint(t.RgbaC))
			{
				return false;
			}
			if (_vanilla != null && !_vanilla.Contains(t.Key))
			{
				return !ReplacesLand(in t);
			}
			return false;
		}

		private static bool IsTint(uint rgba)
		{
			string text = Classify(rgba);
			if (text == "color" || text == "water")
			{
				return true;
			}
			return false;
		}

		public bool IsTintedBase(in Tri t)
		{
			if (_vanilla != null && t.Z >= -5f && !_lowMarks.Contains(t.Key) && (_vanilla.Contains(t.Key) || ReplacesLand(in t)))
			{
				if (!UntintTo(in t, t.Rgba).HasValue && !UntintTo(in t, t.RgbaB).HasValue)
				{
					return UntintTo(in t, t.RgbaC).HasValue;
				}
				return true;
			}
			return false;
		}

		public bool IsTintedWater(in Tri t)
		{
			if (_vanilla != null && t.Z < -5f)
			{
				if (!UntintTo(in t, t.Rgba).HasValue && !UntintTo(in t, t.RgbaB).HasValue)
				{
					return UntintTo(in t, t.RgbaC).HasValue;
				}
				return true;
			}
			return false;
		}

		public bool IsLowMark(in Tri t)
		{
			if (t.Z <= 12.5f)
			{
				return _lowMarks.Contains(t.Key);
			}
			return false;
		}

		public uint? UntintMarkTo(in Tri t, uint colour)
		{
			Tri t2 = t with
			{
				Z = MathF.Round(t.Z)
			};
			return UntintTo(in t2, colour);
		}

		public uint? UntintTo(in Tri t, uint colour)
		{
			if (t.Z > 12.5f)
			{
				return null;
			}
			string text = Classify(colour);
			bool flag;
			if (t.Z < -5f)
			{
				flag = text != "color";
			}
			else
			{
				bool flag2 = ((text == "color" || text == "water") ? true : false);
				flag = !flag2;
			}
			if (flag)
			{
				return null;
			}
			if (!_base.TryGetValue(Layer(t.Z), out (uint, Dictionary<uint, long>, long) value) || colour == value.Item1)
			{
				return null;
			}
			if ((double)value.Item2.GetValueOrDefault(colour) >= (double)value.Item3 * 0.15)
			{
				return null;
			}
			return value.Item1;
		}
	}

	private readonly record struct Tri(float Z, uint Rgba, ulong Key, float CX, float CY, uint RgbaB = 0u, uint RgbaC = 0u);

	private sealed record VanillaIndex(HashSet<ulong> Keys, HashSet<long> Land);

	private readonly record struct MeshVertex(float X, float Y, float Z, uint Rgba);

	private sealed class RasterTransfer
	{
		private readonly (int R, int G, int B, int DR, int DG, int DB)[] _pairs;

		private readonly Dictionary<int, int> _cache = new Dictionary<int, int>();

		private const int MaxDist = 48;

		public bool IsIdentity { get; }

		public RasterTransfer(IEnumerable<uint> palette, IReadOnlyDictionary<uint, uint> map)
		{
			_pairs = (from p in palette.Where((uint c) => (c & 0xFF) != 0).Select((uint c) =>
				{
					uint num = (map.TryGetValue(c, out var value) ? value : c);
					int num2 = (int)(c >> 24);
					int num3 = (int)((c >> 16) & 0xFF);
					int num4 = (int)((c >> 8) & 0xFF);
					return (R: num2, G: num3, B: num4, DR: (int)(num >> 24) - num2, DG: (int)((num >> 16) & 0xFF) - num3, DB: (int)((num >> 8) & 0xFF) - num4);
				})
				group p by (R: p.R, G: p.G, B: p.B) into g
				select g.First()).ToArray();
			IsIdentity = _pairs.All(((int R, int G, int B, int DR, int DG, int DB) p) => p.DR == 0 && p.DG == 0 && p.DB == 0);
		}

		public int Map(int rgb)
		{
			if (IsIdentity)
			{
				return rgb;
			}
			if (_cache.TryGetValue(rgb, out var value))
			{
				return value;
			}
			int num = (rgb >> 16) & 0xFF;
			int num2 = (rgb >> 8) & 0xFF;
			int num3 = rgb & 0xFF;
			int num4 = -1;
			int num5 = -1;
			double num6 = double.MaxValue;
			double num7 = double.MaxValue;
			for (int i = 0; i < _pairs.Length; i++)
			{
				(int, int, int, int, int, int) tuple = _pairs[i];
				double num8 = Math.Sqrt((tuple.Item1 - num) * (tuple.Item1 - num) + (tuple.Item2 - num2) * (tuple.Item2 - num2) + (tuple.Item3 - num3) * (tuple.Item3 - num3));
				if (num8 < num6)
				{
					num5 = num4;
					num7 = num6;
					num4 = i;
					num6 = num8;
				}
				else if (num8 < num7)
				{
					num5 = i;
					num7 = num8;
				}
			}
			int num9 = rgb;
			if (num4 >= 0 && num6 <= 48.0)
			{
				double num10 = 1.0 / ((num6 + 1.0) * (num6 + 1.0));
				double num11 = ((num5 >= 0 && num7 <= 48.0) ? (1.0 / ((num7 + 1.0) * (num7 + 1.0))) : 0.0);
				double num12 = num10 + num11;
				(int R, int G, int B, int DR, int DG, int DB) tuple2 = _pairs[num4];
				double num13 = (double)tuple2.DR * num10;
				double num14 = (double)tuple2.DG * num10;
				double num15 = (double)tuple2.DB * num10;
				if (num11 > 0.0)
				{
					(int, int, int, int, int, int) tuple3 = _pairs[num5];
					num13 += (double)tuple3.Item4 * num11;
					num14 += (double)tuple3.Item5 * num11;
					num15 += (double)tuple3.Item6 * num11;
				}
				int num16 = Math.Clamp((int)Math.Round((double)num + num13 / num12), 0, 255);
				int num17 = Math.Clamp((int)Math.Round((double)num2 + num14 / num12), 0, 255);
				int num18 = Math.Clamp((int)Math.Round((double)num3 + num15 / num12), 0, 255);
				num9 = (num16 << 16) | (num17 << 8) | num18;
			}
			_cache[rgb] = num9;
			return num9;
		}
	}

	public const float PauseVectorBitmapZoom = 800000f;

	private const float OverlayMinZ = 12.5f;

	private const float ZoneMinZ = 26.5f;

	private const float ZoneMaxZ = 29f;

	private const long OverlayPresentTris = 500L;

	public const int PhotoMaxCells = 256;

	public const int MeshMaxTris = 1100000;

	private const int PhotoMinCells = 16;

	private const float PhotoUnderZ = 12.5f;

	private const float PhotoAboveMaxZ = 52f;

	private const float UnderLabelsGap = 2f;

	private const int MaxGeometryVertices = 65000;

	private const string MainMapGfxTarget = "x64/patch/data/cdimages/scaleform_minimap.rpf/minimap_main_map.gfx";

	private const float FortLightZ = 12.15f;

	private const float FortDarkZ = 12.2f;

	private static readonly Regex RasterTileRx = new Regex("(^|/)minimap_((sea_)?\\d+_\\d+|lod_128)\\.ytd$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private const float LandCell = 25f;

	private const float LandMinZ = -1.5f;

	private const double TintMaxShare = 0.15;

	private const long LayerMinTris = 500L;

	private const float WaterMaxZ = -5f;

	private const float BuildingsMinZ = 3f;

	private const float RoadsMinZ = 9f;

	private static readonly Dictionary<string, (DateTime Stamp, VanillaIndex Index)> _vanillaCache = new Dictionary<string, (DateTime, VanillaIndex)>(StringComparer.OrdinalIgnoreCase);

	private static readonly Dictionary<string, OverlayRules> _donorRules = new Dictionary<string, OverlayRules>();

	private const float ZoneBandMinZ = 12.2f;

	private const float ZoneBandMaxZ = 12.49f;

	private const float TintedWaterZ = -2f;

	private const float RoadsTopZ = 12.005f;

	private const int StrokeCapSegments = 12;

	private const float TintLift = 1E-05f;

	private const float FortDarkShare = 55f / 152f;

	private const float ReliefZ = 1f;

	private const float TileX2 = -2150f;

	private const float TileDX = 1175f;

	private const float TileY3 = 3836f;

	private const float TileDY = 1388f;

	private static readonly Regex TileNameRx = new Regex("minimap_(\\d+)_(\\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly string[] DefaultLayerOrder = new string[5] { "land", "buildings", "roads", "zones", "labels" };

	private const float LayerStackGap = 0.0085f;

	private const float LayerBandBase = 4f;

	private const float LayerBandStep = 9f;

	private const float LayerBandHeight = 4.5f;

	private const int SeaBandMinAlpha = 16;

	private static void Log(string s)
	{
		Console.WriteLine("[MapCreator] " + s);
	}

	public static void PrepareVanillaBase(string gtaRoot, string? cleanUpdateRpf, string outDir)
	{
		List<(string, byte[])> list = new List<(string, byte[])>();
		using (RageArchiveWrapper7 rageArchiveWrapper = OpenGameArchive(Path.Combine(gtaRoot, "x64e.rpf")))
		{
			IArchiveFile f = FindFile(rageArchiveWrapper.Root, "levels/gta5/minimap.rpf") ?? throw new FileNotFoundException("x64e.rpf/levels/gta5/minimap.rpf");
			list.Add(("x64/levels/gta5/minimap.rpf", ExportRaw(f)));
		}
		using (RageArchiveWrapper7 rageArchiveWrapper2 = OpenGameArchive(Path.Combine(gtaRoot, "x64a.rpf")))
		{
			IArchiveFile file = FindFile(rageArchiveWrapper2.Root, "data/tune/minimap.ymt") ?? throw new FileNotFoundException("x64a.rpf/data/tune/minimap.ymt");
			list.Add(("x64/data/tune/minimap.ymt", ContentXmlAnalyzer.GetRealFileBytes(file)));
		}
		using (RageArchiveWrapper7 rageArchiveWrapper3 = OpenGameArchive(Path.Combine(gtaRoot, "common.rpf")))
		{
			IArchiveFile file2 = FindFile(rageArchiveWrapper3.Root, "data/ui/mapzoomdata.meta") ?? throw new FileNotFoundException("common.rpf/data/ui/mapzoomdata.meta");
			list.Add(("common/data/ui/mapzoomdata.meta", ContentXmlAnalyzer.GetRealFileBytes(file2)));
		}
		using (FileStream stream = new FileStream((!string.IsNullOrWhiteSpace(cleanUpdateRpf) && File.Exists(cleanUpdateRpf)) ? cleanUpdateRpf : Path.Combine(gtaRoot, "update", "update.rpf"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
		{
			using RageArchiveWrapper7 rageArchiveWrapper4 = RageArchiveWrapper7.Open(stream, "update.rpf", leaveOpen: true);
			if (FindFile(rageArchiveWrapper4.Root, "x64/data/cdimages/scaleform_generic.rpf") is IArchiveBinaryFile archiveBinaryFile)
			{
				using Stream stream2 = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper5 = RageArchiveWrapper7.Open(stream2, archiveBinaryFile.Name, leaveOpen: true);
				foreach (IArchiveFile item in from t in rageArchiveWrapper5.Root.GetFiles()
					where RasterTileRx.IsMatch(t.Name)
					select t)
				{
					list.Add(("x64/data/cdimages/scaleform_generic.rpf/" + item.Name.ToLowerInvariant(), ExportRaw(item)));
				}
			}
			else
			{
				Log("в update.rpf нет scaleform_generic.rpf - растр не берём");
			}
			if (FindFile(rageArchiveWrapper4.Root, "x64/patch/data/cdimages/scaleform_minimap.rpf") is IArchiveBinaryFile archiveBinaryFile2)
			{
				using Stream stream3 = archiveBinaryFile2.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper6 = RageArchiveWrapper7.Open(stream3, archiveBinaryFile2.Name, leaveOpen: true);
				IArchiveFile archiveFile = rageArchiveWrapper6.Root.GetFiles().FirstOrDefault((IArchiveFile t) => t.Name.Equals(Path.GetFileName("x64/patch/data/cdimages/scaleform_minimap.rpf/minimap_main_map.gfx"), StringComparison.OrdinalIgnoreCase));
				if (archiveFile != null)
				{
					list.Add(("x64/patch/data/cdimages/scaleform_minimap.rpf/minimap_main_map.gfx", ContentXmlAnalyzer.GetRealFileBytes(archiveFile)));
				}
				else
				{
					Log("в scaleform_minimap.rpf нет minimap_main_map.gfx - форт останется роликом");
				}
			}
		}
		WritePackage(outDir, list);
		Log($"ванильная основа: {list.Count} файлов -> {outDir}");
		static RageArchiveWrapper7 OpenGameArchive(string path)
		{
			FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			try
			{
				return RageArchiveWrapper7.Open(fileStream, Path.GetFileName(path));
			}
			catch
			{
				fileStream.Dispose();
				throw;
			}
		}
	}

	public static bool VanillaBaseIsCurrent(string vanillaPkgDir)
	{
		if (File.Exists(Path.Combine(vanillaPkgDir, "manifest.json")))
		{
			return BigMapAnalyzer.ReadManifest(vanillaPkgDir).Any((BigMapAnalyzer.PlanEntry e) => e.TargetPath.Replace('\\', '/').Equals("x64/patch/data/cdimages/scaleform_minimap.rpf/minimap_main_map.gfx", StringComparison.OrdinalIgnoreCase));
		}
		return false;
	}

	public static List<PaletteEntry> ReadPalette(string packageDir, string? vanillaPkgDir = null)
	{
		List<(string, YddFile)> list = LoadPackageYdds(packageDir);
		OverlayRules rules = OverlayRules.For(list, VanillaTris(vanillaPkgDir));
		Dictionary<uint, long> counts = new Dictionary<uint, long>();
		Dictionary<uint, (long Water, long Overlay, long Land, long Buildings, long Roads)> votes = new Dictionary<uint, (long, long, long, long, long)>();
		foreach (var item2 in list)
		{
			YddFile item = item2.Item2;
			ForEachVertexColour(item, (byte[] bytes, int o) =>
			{
				uint key = Pack(bytes[o], bytes[o + 1], bytes[o + 2], bytes[o + 3]);
				counts[key] = counts.GetValueOrDefault(key) + 1;
			});
			ForEachTriangle(item, (Tri t) =>
			{
				(long, long, long, long, long) valueOrDefault = votes.GetValueOrDefault(t.Rgba);
				if (t.Z < -5f)
				{
					valueOrDefault.Item1++;
				}
				else if (rules.IsLabel(in t) || rules.IsZone(in t) || rules.IsTintedBase(in t))
				{
					valueOrDefault.Item2++;
				}
				else if (t.Z >= 9f)
				{
					valueOrDefault.Item5++;
				}
				else if (t.Z >= 3f)
				{
					valueOrDefault.Item4++;
				}
				else
				{
					valueOrDefault.Item3++;
				}
				votes[t.Rgba] = valueOrDefault;
			});
		}
		return (from kv in counts
			orderby kv.Value descending
			select new PaletteEntry(kv.Key.ToString("X8"), kv.Value, Group(kv.Key))).ToList();
		string Group(uint c)
		{
			if ((c & 0xFF) == 0)
			{
				return "hidden";
			}
			if (!votes.TryGetValue(c, out (long, long, long, long, long) value))
			{
				if (!(Classify(c) == "water"))
				{
					return "grey";
				}
				return "water";
			}
			long num = value.Item3 + value.Item4 + value.Item5;
			if (value.Item2 >= value.Item1 && value.Item2 >= num)
			{
				return "color";
			}
			if (value.Item1 > num)
			{
				return "water";
			}
			if (value.Item5 >= value.Item3 && value.Item5 >= value.Item4)
			{
				return "roads";
			}
			if (value.Item4 <= value.Item3)
			{
				return "grey";
			}
			return "buildings";
		}
	}

	public static OverlayInfo DetectOverlays(string packageDir, string? vanillaPkgDir = null)
	{
		List<(string, YddFile)> ydds = LoadPackageYdds(packageDir);
		return DetectOverlays(ydds, OverlayRules.For(ydds, VanillaTris(vanillaPkgDir)));
	}

	public static void DumpOverlayTris(string packageDir, string? vanillaPkgDir, string outCsv)
	{
		DumpOverlayTris(LoadPackageYdds(packageDir), vanillaPkgDir, outCsv);
	}

	public static void DumpOverlayTrisFromRpf(string rpfPath, string? vanillaPkgDir, string outCsv)
	{
		DumpOverlayTris(MinimapGlbExporter.LoadMapYdds(rpfPath), vanillaPkgDir, outCsv);
	}

	private static void DumpOverlayTris(List<(string Name, YddFile Ydd)> ydds, string? vanillaPkgDir, string outCsv)
	{
		OverlayRules overlayRules = OverlayRules.For(ydds, VanillaTris(vanillaPkgDir));
		using StreamWriter streamWriter = new StreamWriter(outCsv);
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		bool flag = Environment.GetEnvironmentVariable("OVDUMP_ALL") == "1";
		int num = 0;
		foreach (var ydd in ydds)
		{
			Drawable[] array = DictDrawables(ydd.Ydd);
			for (int i = 0; i < array.Length; i++)
			{
				DrawableModel[] array2 = array[i]?.DrawableModels?.High ?? Array.Empty<DrawableModel>();
				for (int j = 0; j < array2.Length; j++)
				{
					DrawableGeometry[] array3 = array2[j]?.Geometries ?? Array.Empty<DrawableGeometry>();
					foreach (DrawableGeometry drawableGeometry in array3)
					{
						VertexData vd = drawableGeometry?.VertexData;
						ushort[] array4 = drawableGeometry?.IndexBuffer?.Indices;
						if (vd?.VertexBytes == null || array4 == null || !TryLayout(vd, out var po, out var colOff))
						{
							continue;
						}
						num++;
						for (int l = 0; l + 2 < array4.Length; l += 3)
						{
							Tri t = MakeTri(vd, po, colOff, array4[l], array4[l + 1], array4[l + 2]);
							string text;
							if (overlayRules.IsLabel(in t))
							{
								text = "L";
							}
							else if (overlayRules.IsZone(in t))
							{
								text = "Z";
							}
							else if (overlayRules.IsTintedBase(in t))
							{
								text = "T";
							}
							else
							{
								text = (overlayRules.IsTintedWater(in t) ? "W" : "");
							}
							if (!(text == "") || !(t.Z <= 12.5f) || flag)
							{
								int v = array4[l];
								int v2 = array4[l + 1];
								int v3 = array4[l + 2];
								streamWriter.WriteLine(string.Format(invariantCulture, "{0:F2},{1:F2},{2:F2},{3:F2},{4:F2},{5:F2},{6:F2},{7:X8},{8},{9}", X(v), Y(v), X(v2), Y(v2), X(v3), Y(v3), t.Z, t.Rgba, (text == "") ? "-" : text, num));
							}
						}
						float X(int num2)
						{
							return BitConverter.ToSingle(vd.VertexBytes, num2 * vd.VertexStride + po);
						}
						float Y(int num2)
						{
							return BitConverter.ToSingle(vd.VertexBytes, num2 * vd.VertexStride + po + 4);
						}
					}
				}
			}
		}
	}

	private static OverlayInfo DetectOverlays(IEnumerable<(string Name, YddFile Ydd)> ydds, OverlayRules rules)
	{
		long labels = 0L;
		long zones = 0L;
		foreach (var ydd in ydds)
		{
			ForEachTriangle(ydd.Ydd, (Tri t) =>
			{
				if (rules.IsLabel(in t))
				{
					labels++;
				}
				else if (rules.IsZone(in t) || rules.IsTintedBase(in t))
				{
					zones++;
				}
			});
		}
		return new OverlayInfo(labels >= 500, zones >= 500, labels, zones);
	}

	private static ulong TriKey(VertexData vd, int po, int a, int b, int c)
	{
		ulong num = PosKey(vd, po, a);
		ulong num2 = PosKey(vd, po, b);
		ulong num3 = PosKey(vd, po, c);
		if (num > num2)
		{
			ulong num4 = num2;
			num2 = num;
			num = num4;
		}
		if (num2 > num3)
		{
			ulong num5 = num3;
			num3 = num2;
			num2 = num5;
		}
		if (num > num2)
		{
			ulong num6 = num2;
			num2 = num;
			num = num6;
		}
		long num7 = (long)num * -7046029254386353131L;
		long num8 = (long)((ulong)(num7 ^ (num7 >>> 31)) ^ num2) * -4658895280553007687L;
		long num9 = (long)((ulong)(num8 ^ (num8 >>> 29)) ^ num3) * -7723592293110705685L;
		return (ulong)(num9 ^ (num9 >>> 32));
	}

	private static ulong PosKey(VertexData vd, int po, int v)
	{
		int num = v * vd.VertexStride + po;
		return (Q(BitConverter.ToSingle(vd.VertexBytes, num)) << 42) | (Q(BitConverter.ToSingle(vd.VertexBytes, num + 4)) << 21) | Q(BitConverter.ToSingle(vd.VertexBytes, num + 8));
		static ulong Q(float f)
		{
			return (ulong)(((long)MathF.Round(f * 10f) + 1048576) & 0x1FFFFF);
		}
	}

	private static VanillaIndex? VanillaTris(string? vanillaPkgDir)
	{
		if (string.IsNullOrEmpty(vanillaPkgDir))
		{
			return null;
		}
		string path = Path.Combine(vanillaPkgDir, "manifest.json");
		if (!File.Exists(path))
		{
			return null;
		}
		DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(path);
		lock (_vanillaCache)
		{
			if (_vanillaCache.TryGetValue(vanillaPkgDir, out (DateTime, VanillaIndex) value) && value.Item1 == lastWriteTimeUtc)
			{
				return value.Item2;
			}
			HashSet<ulong> keys = new HashSet<ulong>();
			HashSet<long> land = new HashSet<long>();
			foreach (var item2 in LoadPackageYdds(vanillaPkgDir))
			{
				YddFile item = item2.Ydd;
				ForEachTriangle(item, (Tri t) =>
				{
					keys.Add(t.Key);
				}, allLods: true);
				ForEachTriangleXY(item, (Tri t, (float X, float Y) a, (float X, float Y) b, (float X, float Y) c) =>
				{
					if (t.Z >= -1.5f && t.Z <= 12.5f)
					{
						MarkCells(land, a, b, c);
					}
				});
			}
			VanillaIndex vanillaIndex = new VanillaIndex(keys, land);
			_vanillaCache[vanillaPkgDir] = (lastWriteTimeUtc, vanillaIndex);
			Log($"ванильных треугольников: {keys.Count:N0}, клеток земли {land.Count:N0}");
			return vanillaIndex;
		}
	}

	private static long LandCellOf(float x, float y)
	{
		return ((long)MathF.Floor(x / 25f) << 32) ^ (uint)(int)MathF.Floor(y / 25f);
	}

	private static void MarkCells(HashSet<long> cells, (float X, float Y) a, (float X, float Y) b, (float X, float Y) c)
	{
		float num = Math.Min(a.X, Math.Min(b.X, c.X));
		float num2 = Math.Max(a.X, Math.Max(b.X, c.X));
		float num3 = Math.Min(a.Y, Math.Min(b.Y, c.Y));
		float num4 = Math.Max(a.Y, Math.Max(b.Y, c.Y));
		for (int i = (int)MathF.Floor(num / 25f); i <= (int)MathF.Floor(num2 / 25f); i++)
		{
			for (int j = (int)MathF.Floor(num3 / 25f); j <= (int)MathF.Floor(num4 / 25f); j++)
			{
				float x = ((float)i + 0.5f) * 25f;
				float y = ((float)j + 0.5f) * 25f;
				float num5 = Side(a, b, x, y);
				float num6 = Side(b, c, x, y);
				float num7 = Side(c, a, x, y);
				bool flag = num5 < 0f || num6 < 0f || num7 < 0f;
				bool flag2 = num5 > 0f || num6 > 0f || num7 > 0f;
				if (!(flag & flag2))
				{
					cells.Add(((long)i << 32) ^ (uint)j);
				}
			}
		}
		static float Side((float X, float Y) p, (float X, float Y) q, float num9, float num8)
		{
			return (q.X - p.X) * (num8 - p.Y) - (q.Y - p.Y) * (num9 - p.X);
		}
	}

	private static string Classify(uint rgba)
	{
		int num = (int)(rgba >> 24);
		int num2 = (int)((rgba >> 16) & 0xFF);
		int num3 = (int)((rgba >> 8) & 0xFF);
		if ((rgba & 0xFF) == 0)
		{
			return "hidden";
		}
		int num4 = Math.Max(num, Math.Max(num2, num3));
		int num5 = Math.Min(num, Math.Min(num2, num3));
		if (num4 - num5 <= 8)
		{
			return "grey";
		}
		if (num3 > num + 4 && num3 >= num2 && num4 - num5 < 100)
		{
			return "water";
		}
		return "color";
	}

	public static Dictionary<uint, uint> ParseColourMap(IReadOnlyDictionary<string, string>? map)
	{
		Dictionary<uint, uint> dictionary = new Dictionary<uint, uint>();
		if (map == null)
		{
			return dictionary;
		}
		foreach (var (s, s2) in map)
		{
			if (TryParseRgba(s, out var v) && TryParseRgba(s2, out var v2) && v != v2)
			{
				dictionary[v] = v2;
			}
		}
		return dictionary;
	}

	public static bool TryParseRgba(string? s, out uint v)
	{
		v = 0u;
		if (string.IsNullOrWhiteSpace(s))
		{
			return false;
		}
		s = s.Trim().TrimStart('#');
		if (s.Length == 6)
		{
			s += "FF";
		}
		if (s.Length == 8)
		{
			return uint.TryParse(s, NumberStyles.HexNumber, null, out v);
		}
		return false;
	}

	public static StageResult Stage(string basePkgDir, string? vanillaPkgDir, string? overlayPkgDir, StageOptions opt, string outDir, string? labelsDonorPkgDir = null, string? zonesDonorPkgDir = null)
	{
		List<string> list = new List<string>();
		OverlayInfo overlayInfo = new OverlayInfo(HasLabels: false, HasZones: false, 0L, 0L);
		try
		{
			List<BigMapAnalyzer.PlanEntry> list2 = BigMapAnalyzer.ReadManifest(basePkgDir);
			List<(string, byte[])> list3 = new List<(string, byte[])>();
			bool flag = false;
			bool flag2 = false;
			bool flag3 = false;
			bool flag4 = false;
			bool flag5 = false;
			bool flag6 = false;
			bool flag7 = false;
			bool flag8 = false;
			bool flag9 = false;
			LayerHeights layerHeights = null;
			foreach (BigMapAnalyzer.PlanEntry item8 in list2)
			{
				string text = SafePath.ResolveInside(basePkgDir, item8.SourceRel, Loc.T("misc.mapBaseFile"));
				string text2 = item8.TargetPath.Replace('\\', '/');
				Stopwatch sw;
				if (MinimapGlbExporter.IsMapRpfName(Path.GetFileName(text2)))
				{
					flag4 = true;
					sw = Stopwatch.StartNew();
					List<(string, YddFile)> list4 = MinimapGlbExporter.LoadMapYdds(text);
					if (list4.Count == 0)
					{
						throw new InvalidDataException(Loc.T("mapCreator.err.baseTilesUnreadable"));
					}
					VanillaIndex vanillaIndex = VanillaTris(vanillaPkgDir);
					if (vanillaIndex == null && (opt.RemoveZones || opt.AddZones))
					{
						Log("ванили нет - зоны ниже 12.5 м не распознаются");
					}
					OverlayRules rules = OverlayRules.For(list4, vanillaIndex);
					overlayInfo = DetectOverlays(list4, rules);
					Log("основа прочитана и разобрана: " + Ms());
					if ((opt.RemoveLabels && overlayInfo.HasLabels) || (opt.RemoveZones && overlayInfo.HasZones))
					{
						(long Labels, long Zones) tuple = StripOverlays(list4, opt.RemoveLabels, opt.RemoveZones, rules);
						long item = tuple.Labels;
						long item2 = tuple.Zones;
						flag8 = item > 0;
						flag9 = item2 > 0;
						Log($"срезано: подписи {item:N0} треуг., зоны {item2:N0} треуг.");
					}
					bool flag10 = overlayInfo.HasLabels && !flag8;
					bool flag11 = overlayInfo.HasZones && !flag9;
					bool num = opt.AddLabels && !flag10;
					bool flag12 = opt.AddZones && !flag11;
					if (opt.AddLabels & flag10)
					{
						list.Add(Loc.T("mapCreator.warn.baseHasLabels"));
					}
					if (opt.AddZones & flag11)
					{
						list.Add(Loc.T("mapCreator.warn.baseHasZones"));
					}
					long num2 = (flag11 ? LowerZonesUnderLabels(list4, rules) : 0);
					if (num2 > 0)
					{
						Log($"зоны основы под подписи: {num2:N0} треуг.");
					}
					string text3 = (num ? (labelsDonorPkgDir ?? overlayPkgDir) : null);
					string text4 = (flag12 ? (zonesDonorPkgDir ?? overlayPkgDir) : null);
					List<(string, bool, bool)> list5 = new List<(string, bool, bool)>();
					if (text3 != null && text4 != null && PathsEqual(text3, text4))
					{
						list5.Add((text3, true, true));
					}
					else
					{
						if (text3 != null)
						{
							list5.Add((text3, true, false));
						}
						if (text4 != null)
						{
							list5.Add((text4, false, true));
						}
					}
					if ((num && text3 == null) || (flag12 && text4 == null))
					{
						list.Add(Loc.T("mapCreator.warn.noDonor"));
					}
					foreach (var item9 in list5)
					{
						string item3 = item9.Item1;
						bool item4 = item9.Item2;
						bool item5 = item9.Item3;
						List<(string, YddFile)> list6 = LoadPackageYdds(item3);
						if (list6.Count == 0)
						{
							list.Add(Loc.T("mapCreator.warn.donorUnreadable"));
							continue;
						}
						string value = Ms();
						OverlayRules rules2 = DonorRules(item3, list6, vanillaIndex);
						string value2 = Ms();
						(long Labels, long Zones) tuple2 = GraftOverlays(list4, list6, item4, item5, list, rules2, vanillaIndex);
						long item6 = tuple2.Labels;
						long item7 = tuple2.Zones;
						flag6 |= item6 > 0;
						flag7 |= item7 > 0;
						Log($"пересажено с {Path.GetFileName(item3)}: подписи {item6:N0} треуг., зоны {item7:N0} треуг. (чтение {value}, правила {value2}, пересадка {Ms()})");
					}
					layerHeights = ComputeLayerHeights(list4);
					Log($"слои: море {layerHeights.Sea:0.###}, суша {layerHeights.Land:0.###}, постройки {layerHeights.Buildings:0.###}, дороги {layerHeights.Roads:0.###}, зоны {layerHeights.Zones:0.###}, подписи {layerHeights.Labels:0.###}");
					list3.Add((text2, ((flag6 | flag7 | flag8 | flag9) || num2 > 0) ? RepackMap(text, list4) : File.ReadAllBytes(text)));
					Log("слои и упаковка: " + Ms());
				}
				else if (RasterTileRx.IsMatch(text2))
				{
					list3.Add((text2, File.ReadAllBytes(text)));
					flag3 = true;
				}
				else if (text2.Equals("x64/data/tune/minimap.ymt", StringComparison.OrdinalIgnoreCase))
				{
					list3.Add((text2, EnsurePauseVectorYmt(File.ReadAllBytes(text), list)));
					flag = true;
				}
				else if (text2.Equals("common/data/ui/mapzoomdata.meta", StringComparison.OrdinalIgnoreCase))
				{
					list3.Add((text2, EnsureVectorZoom(File.ReadAllBytes(text))));
					flag2 = true;
				}
				else
				{
					flag5 |= text2.Equals("x64/patch/data/cdimages/scaleform_minimap.rpf/minimap_main_map.gfx", StringComparison.OrdinalIgnoreCase);
					if (text2.Equals("x64/data/cdimages/scaleform_generic.rpf", StringComparison.OrdinalIgnoreCase))
					{
						flag3 = true;
						list.Add(Loc.T("mapCreator.warn.wholeGenericRpf"));
					}
					list3.Add((text2, File.ReadAllBytes(text)));
				}
				string Ms()
				{
					long elapsedMilliseconds = sw.ElapsedMilliseconds;
					sw.Restart();
					return $"{elapsedMilliseconds} мс";
				}
			}
			if (!flag4)
			{
				return new StageResult(Ok: false, Loc.T("mapCreator.err.noVectorInBase"), overlayInfo, LabelsAdded: false, ZonesAdded: false, list);
			}
			if (vanillaPkgDir != null && Directory.Exists(vanillaPkgDir) && (!flag || !flag2 || !flag3 || !flag5))
			{
				foreach (BigMapAnalyzer.PlanEntry item10 in BigMapAnalyzer.ReadManifest(vanillaPkgDir))
				{
					string text5 = item10.TargetPath.Replace('\\', '/');
					string path = SafePath.ResolveInside(vanillaPkgDir, item10.SourceRel, Loc.T("misc.mapVanillaFile"));
					if (!flag && text5.Equals("x64/data/tune/minimap.ymt", StringComparison.OrdinalIgnoreCase))
					{
						list3.Add((text5, EnsurePauseVectorYmt(File.ReadAllBytes(path), list)));
					}
					else if (!flag2 && text5.Equals("common/data/ui/mapzoomdata.meta", StringComparison.OrdinalIgnoreCase))
					{
						list3.Add((text5, EnsureVectorZoom(File.ReadAllBytes(path))));
					}
					else if (!flag3 && RasterTileRx.IsMatch(text5))
					{
						list3.Add((text5, File.ReadAllBytes(path)));
					}
					else if (!flag5 && text5.Equals("x64/patch/data/cdimages/scaleform_minimap.rpf/minimap_main_map.gfx", StringComparison.OrdinalIgnoreCase))
					{
						list3.Add((text5, File.ReadAllBytes(path)));
					}
				}
			}
			else if (!flag || !flag2)
			{
				list.Add(Loc.T("mapCreator.warn.noVanilla"));
			}
			WritePackage(outDir, list3);
			bool fort = list3.Any(((string Target, byte[] Bytes) f) => f.Target.Equals("x64/patch/data/cdimages/scaleform_minimap.rpf/minimap_main_map.gfx", StringComparison.OrdinalIgnoreCase) && GfxHasFort(f.Bytes));
			return new StageResult(Ok: true, null, overlayInfo, flag6, flag7, list, flag8, flag9, fort, layerHeights);
		}
		catch (Exception ex)
		{
			Log("ошибка подготовки: " + ex);
			return new StageResult(Ok: false, ex.GetType().Name + ": " + ex.Message, overlayInfo, LabelsAdded: false, ZonesAdded: false, list);
		}
	}

	public static BuildResult Build(string stagedPkgDir, IReadOnlyDictionary<uint, uint> colourMap, BuildOptions opt, string outPkgDir)
	{
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		opt = VectorMapGuard.Sanitize(opt, out VectorMapGuard.Report report);
		colourMap = VectorMapGuard.Colours(colourMap, out var dropped);
		if (report.Any || dropped > 0)
		{
			Log("вход карты: " + report?.ToString() + ((dropped > 0) ? $", цветов сверх предела {dropped}" : ""));
		}
		try
		{
			List<BigMapAnalyzer.PlanEntry> list3 = BigMapAnalyzer.ReadManifest(stagedPkgDir);
			List<PaletteEntry> list4 = ReadPalette(stagedPkgDir);
			RasterTransfer transfer = new RasterTransfer(list4.Select((PaletteEntry p) => uint.Parse(p.Rgba, NumberStyles.HexNumber)), colourMap);
			List<(string, byte[])> list5 = new List<(string, byte[])>();
			int num = 0;
			int num2 = 0;
			byte[] array = null;
			foreach (BigMapAnalyzer.PlanEntry item in list3)
			{
				if (!item.TargetPath.Replace('\\', '/').Equals("x64/patch/data/cdimages/scaleform_minimap.rpf/minimap_main_map.gfx", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				string path = SafePath.ResolveInside(stagedPkgDir, item.SourceRel, Loc.T("misc.mapDraftFile"));
				try
				{
					if (MainMapGfxFort.TryRemoveFort(File.ReadAllBytes(path), out byte[] patched))
					{
						array = patched;
					}
					else
					{
						Log("форта в ролике паузы нет - не трогаем");
					}
				}
				catch (Exception ex)
				{
					Log("ролик паузы не разобран, форт оставлен: " + ex.Message);
				}
			}
			byte[] array2 = null;
			bool flag = false;
			if (opt.RemoveWater && opt.ForPreview)
			{
				flag = true;
			}
			else if (opt.RemoveWater)
			{
				foreach (BigMapAnalyzer.PlanEntry item2 in list3)
				{
					if (item2.TargetPath.Replace('\\', '/').Equals("x64/data/tune/minimap.ymt", StringComparison.OrdinalIgnoreCase))
					{
						array2 = EnsureNoPausedVectorSea(File.ReadAllBytes(SafePath.ResolveInside(stagedPkgDir, item2.SourceRel, Loc.T("misc.mapDraftFile"))), out var ok);
						flag = !ok;
					}
				}
				if (flag)
				{
					Log("пауза у основы рисует векторное море, флаг не выключен - вода убирается и с радара");
				}
			}
			foreach (BigMapAnalyzer.PlanEntry item3 in list3)
			{
				string text = SafePath.ResolveInside(stagedPkgDir, item3.SourceRel, Loc.T("misc.mapDraftFile"));
				string text2 = item3.TargetPath.Replace('\\', '/');
				string fileName = Path.GetFileName(text2);
				if (MinimapGlbExporter.IsMapRpfName(fileName))
				{
					List<(string, YddFile)> list6 = MinimapGlbExporter.LoadMapYdds(text);
					if (list6.Count == 0)
					{
						throw new InvalidDataException(Loc.T("mapCreator.err.tilesUnreadable", ("file", fileName)));
					}
					Func<float, float> func = ((opt.LayerOrder != null) ? LayerOrderZMap(ComputeLayerHeights(list6), opt.LayerOrder) : null);
					long num3 = 0L;
					Func<float, float, float, bool> erased = LabelEraseTest(opt.LabelErase);
					if (erased != null)
					{
						num3 = StripWhere(list6, (Tri t) => !erased(t.Z, t.CX, t.CY));
						Log($"{fileName}: убрано подписей {opt.LabelErase.Count}, {num3:N0} треуг.");
					}
					long num4 = ((colourMap.Count == 0) ? 0 : RecolourYdds(list6, colourMap));
					if (flag)
					{
						long num5 = StripWhere(list6, (Tri t) => t.Z >= -5f);
						Log($"{fileName}: вода убрана, {num5:N0} треуг.");
						num4 += num5;
					}
					else if (opt.RemoveWater)
					{
						Log(fileName + ": векторная вода оставлена радару, море паузы убирается растром");
					}
					long num6 = 0L;
					IReadOnlyList<MapPhoto> readOnlyList = opt.Photos ?? Array.Empty<MapPhoto>();
					IReadOnlyList<MapStroke>? source = opt.Strokes ?? Array.Empty<MapStroke>();
					List<MapStroke> list7 = source.Where((MapStroke st) => st.Triangles && st.Alpha < 1f).ToList();
					List<MapStroke> list8 = source.Where((MapStroke st) => !st.Triangles || !(st.Alpha < 1f)).ToList();
					float aboveZ = ((readOnlyList.Any((MapPhoto p) => p.AboveLabels) || list8.Any((MapStroke st) => st.AboveLabels)) ? Math.Min(TopZ(list6) + 0.5f, 52f) : 0f);
					float underZ = ((readOnlyList.Any((MapPhoto p) => !p.AboveLabels) || list8.Any((MapStroke st) => !st.AboveLabels)) ? UnderLabelsZ(list6) : 12.5f);
					List<MeshVertex> list9 = new List<MeshVertex>();
					List<int> list10 = new List<int>();
					if (list7.Count > 0)
					{
						AddTints(list6, list7, aboveZ, underZ, list9, list10);
					}
					AddStrokes(list8, aboveZ, underZ, list9, list10);
					if (opt.Relief != null)
					{
						AddRelief(opt.Relief, LandColour(list6), list9, list10);
					}
					if (array != null)
					{
						AddFort(list9, list10, FortRecolour(list4, colourMap));
					}
					int num7 = list10.Count / 3;
					if (num7 > 1100000)
					{
						AddOnce(list2, Loc.T("mapCreator.warn.drawingHeavy", ("tris", num7.ToString("N0", CultureInfo.InvariantCulture)), ("limit", 1100000.ToString("N0", CultureInfo.InvariantCulture))));
					}
					int[] array3 = PhotoCellsWithin(readOnlyList, 1100000 - num7, out var want, out var shrunk);
					if (shrunk)
					{
						AddOnce(list2, Loc.T("mapCreator.warn.photosShrunk", ("count", readOnlyList.Count.ToString(CultureInfo.InvariantCulture)), ("tris", want.ToString("N0", CultureInfo.InvariantCulture)), ("limit", 1100000.ToString("N0", CultureInfo.InvariantCulture)), ("cells", array3.Max().ToString(CultureInfo.InvariantCulture))));
						Log($"{fileName}: картинок {readOnlyList.Count}, сетка вышла бы {want:N0} треуг. при рисунке {num7:N0} - ужаты до {array3.Max()} точек");
					}
					List<MeshVertex> list11 = new List<MeshVertex>();
					List<int> list12 = new List<int>();
					for (int num8 = 0; num8 < readOnlyList.Count; num8++)
					{
						MapPhoto mapPhoto = readOnlyList[num8];
						float? z = mapPhoto.Z;
						float z2;
						if (z.HasValue)
						{
							float valueOrDefault = z.GetValueOrDefault();
							z2 = LayerZ(valueOrDefault);
						}
						else
						{
							z2 = ObjectZ(mapPhoto.AboveLabels, mapPhoto.Order, aboveZ, underZ);
						}
						AddPhoto(mapPhoto, z2, list, list11, list12, array3[num8]);
					}
					int count = list11.Count;
					list11.AddRange(list9);
					foreach (int item4 in list10)
					{
						list12.Add(count + item4);
					}
					if (list12.Count > 0)
					{
						num6 = AddColourMesh(list6, list11, list12);
					}
					Log($"{fileName}: тайлов {list6.Count}, перекрашено вершин {num4:N0}, картинки и рисунок {num6:N0} треуг.");
					if (func != null)
					{
						Log(fileName + ": свой порядок слоёв " + string.Join(" < ", opt.LayerOrder));
					}
					list5.Add((text2, (num4 > 0 || num3 > 0 || num6 > 0 || func != null) ? RepackMap(text, list6, func) : File.ReadAllBytes(text)));
					num += list6.Count;
				}
				else if (RasterTileRx.IsMatch(text2))
				{
					bool flag2 = fileName.Contains("_sea_", StringComparison.OrdinalIgnoreCase);
					list5.Add((text2, (flag2 && opt.RemoveWater) ? ClearRasterTile(File.ReadAllBytes(text), fileName, list) : RecolourRasterTile(File.ReadAllBytes(text), transfer, flag2, flag2 ? opt.SeaFill : ((uint?)null), fileName, list)));
					num2++;
				}
				else if (array != null && text2.Equals("x64/patch/data/cdimages/scaleform_minimap.rpf/minimap_main_map.gfx", StringComparison.OrdinalIgnoreCase))
				{
					list5.Add((text2, array));
				}
				else if (array2 != null && text2.Equals("x64/data/tune/minimap.ymt", StringComparison.OrdinalIgnoreCase))
				{
					list5.Add((text2, array2));
				}
				else
				{
					list5.Add((text2, File.ReadAllBytes(text)));
				}
			}
			if (num == 0)
			{
				return new BuildResult(Ok: false, Loc.T("mapCreator.err.noVectorInStaged"), 0, 0, list);
			}
			if (opt.SeaFill.HasValue && num2 == 0)
			{
				list.Add(Loc.T("mapCreator.warn.noSeaTiles"));
			}
			WritePackage(outPkgDir, list5);
			Log($"собрано: плиток {num}, растр {num2}, замен цвета {colourMap.Count}, файлов {list5.Count}");
			list.AddRange(list2);
			return new BuildResult(Ok: true, null, num, num2, list, (list2.Count > 0) ? string.Join("; ", list2) : null, flag && !opt.ForPreview);
		}
		catch (Exception ex2)
		{
			Log("ошибка сборки: " + ex2);
			return new BuildResult(Ok: false, ex2.GetType().Name + ": " + ex2.Message, 0, 0, list);
		}
	}

	private static List<(string Name, YddFile Ydd)> LoadPackageYdds(string packageDir)
	{
		List<(string, YddFile)> list = new List<(string, YddFile)>();
		foreach (BigMapAnalyzer.PlanEntry item in BigMapAnalyzer.ReadManifest(packageDir))
		{
			if (MinimapGlbExporter.IsMapRpfName(Path.GetFileName(item.TargetPath)))
			{
				string rpfPath = SafePath.ResolveInside(packageDir, item.SourceRel, Loc.T("misc.mapFile"));
				list.AddRange(MinimapGlbExporter.LoadMapYdds(rpfPath));
			}
		}
		return list;
	}

	private static Drawable[] DictDrawables(YddFile ydd)
	{
		return ydd.DrawableDict?.Drawables?.data_items ?? ydd.Drawables ?? Array.Empty<Drawable>();
	}

	private static IEnumerable<VertexData> UniqueVertexData(YddFile ydd)
	{
		HashSet<VertexData> seen = new HashSet<VertexData>(ReferenceEqualityComparer.Instance);
		Drawable[] array = DictDrawables(ydd);
		for (int i = 0; i < array.Length; i++)
		{
			DrawableModelsBlock drawableModelsBlock = array[i]?.DrawableModels;
			if (drawableModelsBlock == null)
			{
				continue;
			}
			DrawableModel[][] array2 = new DrawableModel[4][] { drawableModelsBlock.High, drawableModelsBlock.Med, drawableModelsBlock.Low, drawableModelsBlock.VLow };
			foreach (DrawableModel[] array3 in array2)
			{
				DrawableModel[] array4 = array3 ?? Array.Empty<DrawableModel>();
				for (int k = 0; k < array4.Length; k++)
				{
					DrawableGeometry[] array5 = array4[k]?.Geometries ?? Array.Empty<DrawableGeometry>();
					for (int l = 0; l < array5.Length; l++)
					{
						VertexData vertexData = array5[l]?.VertexData;
						if (vertexData?.VertexBytes != null && seen.Add(vertexData))
						{
							yield return vertexData;
						}
					}
				}
			}
		}
	}

	private static void ForEachVertexColour(YddFile ydd, Action<byte[], int> visit)
	{
		foreach (VertexData item in UniqueVertexData(ydd))
		{
			if (item.Info.GetComponentType(4) != VertexComponentType.Nothing)
			{
				int componentOffset = item.Info.GetComponentOffset(4);
				for (int i = 0; i < item.VertexCount; i++)
				{
					visit(item.VertexBytes, i * item.VertexStride + componentOffset);
				}
			}
		}
	}

	private static void ForEachTriangle(YddFile ydd, Action<Tri> visit, bool allLods = false)
	{
		Drawable[] array = DictDrawables(ydd);
		for (int i = 0; i < array.Length; i++)
		{
			DrawableModelsBlock drawableModelsBlock = array[i]?.DrawableModels;
			if (drawableModelsBlock == null)
			{
				continue;
			}
			DrawableModel[][] array2 = ((!allLods) ? new DrawableModel[1][] { drawableModelsBlock.High } : new DrawableModel[4][] { drawableModelsBlock.High, drawableModelsBlock.Med, drawableModelsBlock.Low, drawableModelsBlock.VLow });
			for (int j = 0; j < array2.Length; j++)
			{
				DrawableModel[] array3 = array2[j] ?? Array.Empty<DrawableModel>();
				for (int k = 0; k < array3.Length; k++)
				{
					DrawableGeometry[] array4 = array3[k]?.Geometries ?? Array.Empty<DrawableGeometry>();
					foreach (DrawableGeometry obj in array4)
					{
						VertexData vertexData = obj?.VertexData;
						ushort[] array5 = obj?.IndexBuffer?.Indices;
						if (vertexData?.VertexBytes != null && array5 != null && TryLayout(vertexData, out var posOff, out var colOff))
						{
							for (int m = 0; m + 2 < array5.Length; m += 3)
							{
								visit(MakeTri(vertexData, posOff, colOff, array5[m], array5[m + 1], array5[m + 2]));
							}
						}
					}
				}
			}
		}
	}

	private static float UnderLabelsZ(List<(string Name, YddFile Ydd)> ydds)
	{
		float floor = float.MaxValue;
		foreach (var ydd in ydds)
		{
			ForEachTriangle(ydd.Ydd, (Tri t) =>
			{
				if (t.Z > 12.5f && t.Z < floor)
				{
					floor = t.Z;
				}
			});
		}
		if (floor != float.MaxValue)
		{
			return Math.Max(12.5f, floor - 2f);
		}
		return 12.5f;
	}

	private static float TopZ(List<(string Name, YddFile Ydd)> ydds)
	{
		float num = 0f;
		foreach (var ydd in ydds)
		{
			Drawable[] array = DictDrawables(ydd.Ydd);
			for (int i = 0; i < array.Length; i++)
			{
				DrawableModel[] array2 = array[i]?.DrawableModels?.High ?? Array.Empty<DrawableModel>();
				for (int j = 0; j < array2.Length; j++)
				{
					DrawableGeometry[] array3 = array2[j]?.Geometries ?? Array.Empty<DrawableGeometry>();
					for (int k = 0; k < array3.Length; k++)
					{
						VertexData vertexData = array3[k]?.VertexData;
						if (vertexData?.VertexBytes != null && TryLayout(vertexData, out var posOff, out var _))
						{
							for (int l = 0; l < vertexData.VertexCount; l++)
							{
								num = Math.Max(num, VertexZ(vertexData, posOff, l));
							}
						}
					}
				}
			}
		}
		return num;
	}

	private static Tri MakeTri(VertexData vd, int po, int co, int a, int b, int c)
	{
		return new Tri(MinZ(vd, po, a, b, c), TriColour(vd, co, a), TriKey(vd, po, a, b, c), (X(a) + X(b) + X(c)) / 3f, (Y(a) + Y(b) + Y(c)) / 3f, TriColour(vd, co, b), TriColour(vd, co, c));
		float X(int v)
		{
			return BitConverter.ToSingle(vd.VertexBytes, v * vd.VertexStride + po);
		}
		float Y(int v)
		{
			return BitConverter.ToSingle(vd.VertexBytes, v * vd.VertexStride + po + 4);
		}
	}

	private static void ForEachTriangleXY(YddFile ydd, Action<Tri, (float X, float Y), (float X, float Y), (float X, float Y)> visit)
	{
		Drawable[] array = DictDrawables(ydd);
		for (int i = 0; i < array.Length; i++)
		{
			DrawableModel[] array2 = array[i]?.DrawableModels?.High ?? Array.Empty<DrawableModel>();
			for (int j = 0; j < array2.Length; j++)
			{
				DrawableGeometry[] array3 = array2[j]?.Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry drawableGeometry in array3)
				{
					VertexData vd = drawableGeometry?.VertexData;
					ushort[] array4 = drawableGeometry?.IndexBuffer?.Indices;
					if (vd?.VertexBytes != null && array4 != null && TryLayout(vd, out var po, out var colOff))
					{
						for (int l = 0; l + 2 < array4.Length; l += 3)
						{
							visit(MakeTri(vd, po, colOff, array4[l], array4[l + 1], array4[l + 2]), P(array4[l]), P(array4[l + 1]), P(array4[l + 2]));
						}
					}
					(float, float) P(int v)
					{
						return (BitConverter.ToSingle(vd.VertexBytes, v * vd.VertexStride + po), BitConverter.ToSingle(vd.VertexBytes, v * vd.VertexStride + po + 4));
					}
				}
			}
		}
	}

	private static bool TryLayout(VertexData vd, out int posOff, out int colOff)
	{
		posOff = (colOff = -1);
		VertexDeclaration info = vd.Info;
		if (info == null)
		{
			return false;
		}
		VertexComponentType componentType = info.GetComponentType(0);
		if (componentType - 6 > VertexComponentType.Half2)
		{
			return false;
		}
		if (info.GetComponentType(4) == VertexComponentType.Nothing)
		{
			return false;
		}
		posOff = info.GetComponentOffset(0);
		colOff = info.GetComponentOffset(4);
		return true;
	}

	private static float VertexZ(VertexData vd, int posOff, int v)
	{
		return BitConverter.ToSingle(vd.VertexBytes, v * vd.VertexStride + posOff + 8);
	}

	private static float MinZ(VertexData vd, int posOff, int a, int b, int c)
	{
		return Math.Min(VertexZ(vd, posOff, a), Math.Min(VertexZ(vd, posOff, b), VertexZ(vd, posOff, c)));
	}

	private static long RecolourYdds(List<(string Name, YddFile Ydd)> ydds, IReadOnlyDictionary<uint, uint> map)
	{
		long changed = 0L;
		foreach (var ydd in ydds)
		{
			ForEachVertexColour(ydd.Ydd, (byte[] b, int o) =>
			{
				if (map.TryGetValue(Pack(b[o], b[o + 1], b[o + 2], b[o + 3]), out var value))
				{
					b[o] = (byte)(value >> 24);
					b[o + 1] = (byte)(value >> 16);
					b[o + 2] = (byte)(value >> 8);
					b[o + 3] = (byte)value;
					changed++;
				}
			});
		}
		return changed;
	}

	private static byte[] RepackMap(string srcRpfPath, List<(string Name, YddFile Ydd)> ydds, Func<float, float>? zMap = null)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_mapcreator_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			MergeTiles(ydds, zMap);
			long elapsedMilliseconds = stopwatch.ElapsedMilliseconds;
			stopwatch.Restart();
			foreach (var ydd in ydds)
			{
				string item = ydd.Name;
				YddFile item2 = ydd.Ydd;
				string path = Path.Combine(text, item.ToLowerInvariant());
				if (File.Exists(path))
				{
					continue;
				}
				Drawable[] array = DictDrawables(item2);
				foreach (Drawable drawable in array)
				{
					if (drawable != null)
					{
						SyncCounts(drawable);
					}
				}
				byte[] bytes;
				try
				{
					bytes = item2.Save();
				}
				catch (Exception ex)
				{
					throw new InvalidDataException(Loc.T("mapCreator.err.tileSaveFailed", ("name", item), ("message", ex.Message)), ex);
				}
				File.WriteAllBytes(path, bytes);
			}
			long elapsedMilliseconds2 = stopwatch.ElapsedMilliseconds;
			stopwatch.Restart();
			try
			{
				using FileStream stream = new FileStream(srcRpfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(srcRpfPath), leaveOpen: true);
				CopyOtherFiles(rageArchiveWrapper.Root, text);
			}
			catch
			{
			}
			byte[] result = BigMapAnalyzer.RepackFolderToOpenRpf(text);
			Log($"упаковка: слияние тайлов {elapsedMilliseconds} мс, сохранение тайлов {elapsedMilliseconds2} мс, rpf {stopwatch.ElapsedMilliseconds} мс");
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
	}

	private static void CopyOtherFiles(IArchiveDirectory dir, string outDir)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string text = archiveFile.Name.ToLowerInvariant();
			if (text.EndsWith(".ydd"))
			{
				continue;
			}
			if (text.EndsWith(".rpf") && archiveFile is IArchiveBinaryFile archiveBinaryFile)
			{
				try
				{
					using Stream stream = archiveBinaryFile.GetStream();
					using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
					CopyOtherFiles(rageArchiveWrapper.Root, outDir);
				}
				catch
				{
				}
			}
			else
			{
				string path = Path.Combine(outDir, text);
				if (!File.Exists(path))
				{
					File.WriteAllBytes(path, (archiveFile is IArchiveResourceFile) ? ExportRaw(archiveFile) : ContentXmlAnalyzer.GetRealFileBytes(archiveFile));
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			CopyOtherFiles(directories[i], outDir);
		}
	}

	private static OverlayRules DonorRules(string dir, List<(string Name, YddFile Ydd)> donor, VanillaIndex? vanillaTris)
	{
		string path = Path.Combine(dir, "manifest.json");
		string key = Path.GetFullPath(dir).ToLowerInvariant() + "|" + (File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0) + "|" + ((vanillaTris == null) ? (-1) : RuntimeHelpers.GetHashCode(vanillaTris));
		lock (_donorRules)
		{
			if (_donorRules.TryGetValue(key, out OverlayRules value))
			{
				return value;
			}
		}
		OverlayRules overlayRules = OverlayRules.For(donor, vanillaTris);
		lock (_donorRules)
		{
			if (_donorRules.Count >= 8)
			{
				_donorRules.Clear();
			}
			_donorRules[key] = overlayRules;
			return overlayRules;
		}
	}

	private static bool PathsEqual(string a, string b)
	{
		return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
	}

	internal static float LowZoneZ(float z)
	{
		if (!(z < -5f))
		{
			if (!(z < 3f))
			{
				if (!(z < 9f))
				{
					if (!(z < 12f))
					{
						return 12.05f + (Math.Min(z, 12.5f) - 12f) / 0.5f * 0.14999962f;
					}
					return 12.03f + (z - 9f) / 3f * 0.015f;
				}
				return 12.01f + (z - 3f) / 6f * 0.02f;
			}
			return 2.5f + Math.Max(z, 0f) * 0.1f;
		}
		return -2f;
	}

	internal static float ZoneBandZ(float z)
	{
		return 12.2f + Math.Clamp((z - 12.5f) / 60f, 0f, 1f) * 0.28999996f;
	}

	private static long LowerZonesUnderLabels(List<(string Name, YddFile Ydd)> ydds, OverlayRules rules)
	{
		long num = 0L;
		foreach (var ydd in ydds)
		{
			Drawable[] array = DictDrawables(ydd.Ydd);
			for (int i = 0; i < array.Length; i++)
			{
				DrawableModel[] array2 = array[i]?.DrawableModels?.High ?? Array.Empty<DrawableModel>();
				for (int j = 0; j < array2.Length; j++)
				{
					DrawableGeometry[] array3 = array2[j]?.Geometries ?? Array.Empty<DrawableGeometry>();
					foreach (DrawableGeometry obj in array3)
					{
						VertexData vertexData = obj?.VertexData;
						ushort[] array4 = obj?.IndexBuffer?.Indices;
						if (vertexData?.VertexBytes == null || array4 == null || !TryLayout(vertexData, out var posOff, out var colOff))
						{
							continue;
						}
						HashSet<int> hashSet = new HashSet<int>();
						HashSet<int> hashSet2 = new HashSet<int>();
						long num2 = 0L;
						int num3 = 0;
						while (num3 + 2 < array4.Length)
						{
							Tri t = MakeTri(vertexData, posOff, colOff, array4[num3], array4[num3 + 1], array4[num3 + 2]);
							int num4;
							HashSet<int> hashSet3;
							if (t.Z > 12.5f)
							{
								num4 = (rules.IsZone(in t) ? 1 : 0);
								if (num4 != 0)
								{
									hashSet3 = hashSet;
									goto IL_012b;
								}
							}
							else
							{
								num4 = 0;
							}
							hashSet3 = hashSet2;
							goto IL_012b;
							IL_012b:
							hashSet3.Add(array4[num3]);
							hashSet3.Add(array4[num3 + 1]);
							hashSet3.Add(array4[num3 + 2]);
							if (num4 != 0)
							{
								num2++;
							}
							num3 += 3;
						}
						if (num2 == 0L)
						{
							continue;
						}
						foreach (int item in hashSet)
						{
							if (!hashSet2.Contains(item))
							{
								int num5 = item * vertexData.VertexStride + posOff + 8;
								float num6 = BitConverter.ToSingle(vertexData.VertexBytes, num5);
								if (num6 > 12.5f)
								{
									BitConverter.TryWriteBytes(vertexData.VertexBytes.AsSpan(num5, 4), ZoneBandZ(num6));
								}
							}
						}
						num += num2;
					}
				}
			}
		}
		return num;
	}

	private static HashSet<long> ZoneCells(List<(string Name, YddFile Ydd)> donor, OverlayRules rules)
	{
		HashSet<long> cells = new HashSet<long>();
		foreach (var item in donor)
		{
			ForEachTriangleXY(item.Ydd, (Tri t, (float X, float Y) a, (float X, float Y) b, (float X, float Y) c) =>
			{
				if (!rules.IsLabel(in t) && rules.IsZone(in t))
				{
					MarkCells(cells, a, b, c);
				}
			});
		}
		return cells;
	}

	private static bool IsZoneTri(float z)
	{
		if (z >= 26.5f)
		{
			return z < 29f;
		}
		return false;
	}

	private static bool IsLabelTri(float z)
	{
		if (z > 12.5f)
		{
			return !IsZoneTri(z);
		}
		return false;
	}

	private static (long Labels, long Zones) GraftOverlays(List<(string Name, YddFile Ydd)> baseYdds, List<(string Name, YddFile Ydd)> donor, bool labels, bool zones, List<string> warnings, OverlayRules? rules = null, VanillaIndex? vanilla = null)
	{
		long lTris = 0L;
		long zTris = 0L;
		HashSet<long> zoneCells = ((zones && rules != null && vanilla != null) ? ZoneCells(donor, rules) : null);
		if (zoneCells != null)
		{
			HashSet<ulong> donorKeys = new HashSet<ulong>();
			foreach (var item5 in donor)
			{
				ForEachTriangle(item5.Ydd, (Tri t) =>
				{
					donorKeys.Add(t.Key);
				}, allLods: true);
			}
			long num = StripWhere(baseYdds, (Tri t) => !(t.Z >= 3f) || !(t.Z <= 12.5f) || !vanilla.Keys.Contains(t.Key) || donorKeys.Contains(t.Key) || !zoneCells.Contains(LandCellOf(t.CX, t.CY)));
			if (num > 0)
			{
				Log($"в районах донора стёрто ванильного, чего у донора нет: {num:N0} треуг.");
			}
		}
		Func<float, float> item = ((rules != null) ? ((Func<float, float>)((float z) => (!(z < 12.5f)) ? z : LowZoneZ(z))) : null);
		Func<float, float> item2 = (float z) =>
		{
			float result = ((!(z > 12.5f)) ? ((rules == null) ? z : LowZoneZ(z)) : ZoneBandZ(z));
			return result;
		};
		List<(Func<Tri, bool>, Func<float, float>, Func<float, uint, uint>)> list = new List<(Func<Tri, bool>, Func<float, float>, Func<float, uint, uint>)>();
		if (zones)
		{
			list.Add((KeepZone, item2, (rules != null) ? new Func<float, uint, uint>(rules.ZoneColour) : null));
		}
		if (labels)
		{
			list.Add((KeepLabel, item, null));
		}
		Dictionary<string, YddFile> dictionary = baseYdds.GroupBy(((string Name, YddFile Ydd) y) => y.Name, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, (string Name, YddFile Ydd)> g) => g.Key, (IGrouping<string, (string Name, YddFile Ydd)> g) => g.First().Ydd, StringComparer.OrdinalIgnoreCase);
		foreach (var item6 in donor)
		{
			string item3 = item6.Name;
			YddFile item4 = item6.Ydd;
			DrawableDictionary drawableDict = item4.DrawableDict;
			if (drawableDict?.Drawables?.data_items == null || drawableDict.Hashes == null)
			{
				continue;
			}
			dictionary.TryGetValue(item3, out var value);
			if (value != null && LastDrawable(value) != null)
			{
				List<MeshVertex> verts = new List<MeshVertex>();
				List<int> tris = new List<int>();
				Drawable[] data_items = drawableDict.Drawables.data_items;
				foreach (Drawable dr in data_items)
				{
					foreach (var (keep, zMap, recolour) in list)
					{
						CollectTris(dr, keep, zMap, verts, tris, recolour);
					}
				}
				AppendMeshSorted(value, verts, tris);
				continue;
			}
			List<(uint, Drawable)> list2 = new List<(uint, Drawable)>();
			for (int num3 = 0; num3 < drawableDict.Drawables.data_items.Length && num3 < drawableDict.Hashes.Length; num3++)
			{
				Drawable drawable = drawableDict.Drawables.data_items[num3];
				uint num4 = drawableDict.Hashes[num3];
				(DrawableModel, ShaderFX)? tuple2 = ExtractOverlayModel(drawable, list.Select(((Func<Tri, bool> Keep, Func<float, float> ZMap, Func<float, uint, uint> Recolour) p) => (Keep: p.Keep, ZMap: p.ZMap)).ToList());
				if (!tuple2.HasValue)
				{
					continue;
				}
				Drawable drawable2 = ((value == null) ? null : FindDrawable(value, num4));
				if (drawable2 != null)
				{
					AppendModel(drawable2, tuple2.Value.Item1, tuple2.Value.Item2);
					continue;
				}
				drawable.DrawableModels.High = new DrawableModel[1] { tuple2.Value.Item1 };
				DrawableModelsBlock drawableModels = drawable.DrawableModels;
				DrawableModelsBlock drawableModels2 = drawable.DrawableModels;
				DrawableModelsBlock drawableModels3 = drawable.DrawableModels;
				DrawableModel[] array = (drawable.DrawableModels.Extra = null);
				DrawableModel[] array3 = (drawableModels3.VLow = array);
				DrawableModel[] med = (drawableModels2.Low = array3);
				drawableModels.Med = med;
				drawable.ShaderGroup.Shaders.data_items = new ShaderFX[1] { tuple2.Value.Item2 };
				DrawableGeometry[] geometries = tuple2.Value.Item1.Geometries;
				for (int num2 = 0; num2 < geometries.Length; num2++)
				{
					geometries[num2].ShaderID = 0;
				}
				tuple2.Value.Item1.ShaderMapping = ((IEnumerable<DrawableGeometry>)tuple2.Value.Item1.Geometries).Select((Func<DrawableGeometry, ushort>)((DrawableGeometry _) => 0)).ToArray();
				FinishDrawable(drawable, resetBounds: true);
				list2.Add((num4, drawable));
			}
			if (list2.Count == 0)
			{
				continue;
			}
			if (value != null)
			{
				AddDrawables(value, list2);
				continue;
			}
			drawableDict.Hashes = list2.OrderBy(((uint Hash, Drawable Drawable) e) => e.Hash).Select(((uint Hash, Drawable Drawable) e) => e.Hash).ToArray();
			drawableDict.Drawables.data_items = list2.OrderBy(((uint Hash, Drawable Drawable) e) => e.Hash).Select(((uint Hash, Drawable Drawable) e) => e.Drawable).ToArray();
			baseYdds.Add((item3, item4));
			warnings.Add(Loc.T("mapCreator.warn.tileOverlayOnly", ("name", item3)));
		}
		return (Labels: lTris, Zones: zTris);
		bool IsLabel(Tri t)
		{
			if (rules == null)
			{
				return IsLabelTri(t.Z);
			}
			return rules.IsLabel(in t);
		}
		bool KeepLabel(Tri t)
		{
			if (!labels || !IsLabel(t))
			{
				return false;
			}
			lTris++;
			return true;
		}
		bool KeepZone(Tri t)
		{
			if (!zones)
			{
				return false;
			}
			bool num5;
			if (rules == null)
			{
				num5 = IsZoneTri(t.Z);
			}
			else
			{
				if (IsLabel(t))
				{
					goto IL_005c;
				}
				if (rules.IsZone(in t) || rules.IsTintedBase(in t))
				{
					goto IL_005e;
				}
				num5 = rules.IsTintedWater(in t);
			}
			if (!num5)
			{
				goto IL_005c;
			}
			goto IL_005e;
			IL_005c:
			return false;
			IL_005e:
			zTris++;
			return true;
		}
	}

	private static Drawable? FindDrawable(YddFile ydd, uint hash)
	{
		DrawableDictionary drawableDict = ydd.DrawableDict;
		if (drawableDict?.Hashes == null || drawableDict.Drawables?.data_items == null)
		{
			return null;
		}
		int num = Array.IndexOf(drawableDict.Hashes, hash);
		if (num < 0 || num >= drawableDict.Drawables.data_items.Length)
		{
			return null;
		}
		return drawableDict.Drawables.data_items[num];
	}

	private static void AddDrawables(YddFile ydd, List<(uint Hash, Drawable Drawable)> add)
	{
		DrawableDictionary drawableDict = ydd.DrawableDict;
		List<(uint, Drawable)> source = (from e in drawableDict.Hashes.Zip(drawableDict.Drawables.data_items, (uint h, Drawable d) => (h: h, d: d)).Concat(add)
			orderby e.Item1
			select e).ToList();
		drawableDict.Hashes = source.Select(((uint, Drawable) e) => e.Item1).ToArray();
		drawableDict.Drawables.data_items = source.Select(((uint, Drawable) e) => e.Item2).ToArray();
	}

	private static void CollectTris(Drawable? dr, Func<Tri, bool> keep, Func<float, float>? zMap, List<MeshVertex> verts, List<int> tris, Func<float, uint, uint>? recolour = null)
	{
		DrawableModel[] array = dr?.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		for (int i = 0; i < array.Length; i++)
		{
			DrawableGeometry[] array2 = array[i]?.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry obj in array2)
			{
				VertexData vertexData = obj?.VertexData;
				ushort[] array3 = obj?.IndexBuffer?.Indices;
				if (vertexData?.VertexBytes == null || array3 == null || !TryLayout(vertexData, out var posOff, out var colOff))
				{
					continue;
				}
				for (int k = 0; k + 2 < array3.Length; k += 3)
				{
					if (keep(MakeTri(vertexData, posOff, colOff, array3[k], array3[k + 1], array3[k + 2])))
					{
						for (int l = 0; l < 3; l++)
						{
							int num = array3[k + l];
							int num2 = num * vertexData.VertexStride + posOff;
							float num3 = BitConverter.ToSingle(vertexData.VertexBytes, num2 + 8);
							tris.Add(verts.Count);
							uint num4 = TriColour(vertexData, colOff, num);
							verts.Add(new MeshVertex(BitConverter.ToSingle(vertexData.VertexBytes, num2), BitConverter.ToSingle(vertexData.VertexBytes, num2 + 4), zMap?.Invoke(num3) ?? num3, recolour?.Invoke(num3, num4) ?? num4));
						}
					}
				}
			}
		}
	}

	private static (DrawableModel Model, ShaderFX Shader)? ExtractOverlayModel(Drawable dr, List<(Func<Tri, bool> Keep, Func<float, float>? ZMap)> passes)
	{
		DrawableModel[] array = dr?.DrawableModels?.High;
		ShaderFX[] array2 = dr?.ShaderGroup?.Shaders?.data_items;
		if (array == null || array2 == null || array2.Length == 0)
		{
			return null;
		}
		List<DrawableGeometry> list = new List<DrawableGeometry>();
		DrawableModel drawableModel = null;
		ShaderFX shaderFX = null;
		foreach (var pass in passes)
		{
			Func<Tri, bool> item = pass.Keep;
			Func<float, float> item2 = pass.ZMap;
			DrawableModel[] array3 = array;
			foreach (DrawableModel drawableModel2 in array3)
			{
				DrawableGeometry[] array4 = drawableModel2?.Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry drawableGeometry in array4)
				{
					DrawableGeometry drawableGeometry2 = FilterGeometry(drawableGeometry, item, item2);
					if (drawableGeometry2 != null)
					{
						list.Add(drawableGeometry2);
						if (drawableModel == null)
						{
							drawableModel = drawableModel2;
						}
						if (shaderFX == null)
						{
							shaderFX = ((drawableGeometry.ShaderID < array2.Length) ? array2[drawableGeometry.ShaderID] : array2[0]);
						}
					}
				}
			}
		}
		if (list.Count == 0 || drawableModel == null || shaderFX == null)
		{
			return null;
		}
		DrawableModel drawableModel3 = drawableModel;
		drawableModel3.Geometries = list.ToArray();
		drawableModel3.ShaderMapping = ((IEnumerable<DrawableGeometry>)list).Select((Func<DrawableGeometry, ushort>)((DrawableGeometry _) => 0)).ToArray();
		ushort num = (drawableModel3.GeometriesCount3 = (ushort)list.Count);
		ushort geometriesCount = (drawableModel3.GeometriesCount2 = num);
		drawableModel3.GeometriesCount1 = geometriesCount;
		List<AABB_s> list2 = list.Select((DrawableGeometry g) => g.AABB).ToList();
		if (list2.Count > 1)
		{
			list2.Insert(0, new AABB_s
			{
				Min = list2.Aggregate(new Vector4(float.MaxValue), (Vector4 a, AABB_s b) => Vector4.Min(a, b.Min)),
				Max = list2.Aggregate(new Vector4(float.MinValue), (Vector4 a, AABB_s b) => Vector4.Max(a, b.Max))
			});
		}
		drawableModel3.BoundsData = list2.ToArray();
		return (drawableModel3, shaderFX);
	}

	private static DrawableGeometry? FilterGeometry(DrawableGeometry g, Func<Tri, bool> keep, Func<float, float>? zMap = null)
	{
		VertexData vertexData = g?.VertexData;
		ushort[] array = g?.IndexBuffer?.Indices;
		if (vertexData?.VertexBytes == null || array == null || !TryLayout(vertexData, out var posOff, out var colOff))
		{
			return null;
		}
		Dictionary<ushort, ushort> dictionary = new Dictionary<ushort, ushort>();
		List<ushort> list = new List<ushort>();
		for (int i = 0; i + 2 < array.Length; i += 3)
		{
			if (!keep(MakeTri(vertexData, posOff, colOff, array[i], array[i + 1], array[i + 2])))
			{
				continue;
			}
			for (int j = 0; j < 3; j++)
			{
				if (!dictionary.TryGetValue(array[i + j], out var value))
				{
					value = (ushort)dictionary.Count;
					dictionary[array[i + j]] = value;
				}
				list.Add(value);
			}
		}
		if (list.Count == 0)
		{
			return null;
		}
		int vertexStride = vertexData.VertexStride;
		byte[] array2 = new byte[dictionary.Count * vertexStride];
		Vector3 vector = new Vector3(float.MaxValue);
		Vector3 vector2 = new Vector3(float.MinValue);
		foreach (var (num3, num4) in dictionary)
		{
			Buffer.BlockCopy(vertexData.VertexBytes, num3 * vertexStride, array2, num4 * vertexStride, vertexStride);
			if (zMap != null)
			{
				int num5 = num4 * vertexStride + posOff + 8;
				BitConverter.TryWriteBytes(array2.AsSpan(num5, 4), zMap(BitConverter.ToSingle(array2, num5)));
			}
			Vector3 right = new Vector3(BitConverter.ToSingle(array2, num4 * vertexStride + posOff), BitConverter.ToSingle(array2, num4 * vertexStride + posOff + 4), BitConverter.ToSingle(array2, num4 * vertexStride + posOff + 8));
			vector = Vector3.Min(vector, right);
			vector2 = Vector3.Max(vector2, right);
		}
		VertexBuffer vertexBuffer = g.VertexBuffer;
		VertexDeclaration info = new VertexDeclaration
		{
			Flags = vertexData.Info.Flags,
			Stride = vertexData.Info.Stride,
			Unknown_6h = vertexData.Info.Unknown_6h,
			Count = vertexData.Info.Count,
			Types = vertexData.Info.Types
		};
		VertexData vertexData2 = new VertexData
		{
			VertexStride = vertexStride,
			VertexCount = dictionary.Count,
			Info = info,
			VertexType = vertexData.VertexType,
			VertexBytes = array2
		};
		VertexBuffer vertexBuffer2 = new VertexBuffer
		{
			VertexStride = (ushort)vertexStride,
			Flags = (vertexBuffer?.Flags ?? 0),
			Info = info,
			Data1 = vertexData2,
			Data2 = ((vertexBuffer?.Data2 != null) ? vertexData2 : null)
		};
		return new DrawableGeometry
		{
			VertexBuffer = vertexBuffer2,
			IndexBuffer = NewIndexBuffer(list.ToArray()),
			VertexData = vertexData2,
			AABB = new AABB_s
			{
				Min = new Vector4(vector, g.AABB.Min.W),
				Max = new Vector4(vector2, g.AABB.Max.W)
			}
		};
	}

	private static void AppendModel(Drawable dr, DrawableModel model, ShaderFX shader)
	{
		ShaderGroup shaderGroup = dr.ShaderGroup;
		ShaderFX[] array = shaderGroup.Shaders.data_items ?? Array.Empty<ShaderFX>();
		ushort sid = (ushort)array.Length;
		shaderGroup.Shaders.data_items = array.Append(shader).ToArray();
		DrawableGeometry[] geometries = model.Geometries;
		for (int i = 0; i < geometries.Length; i++)
		{
			geometries[i].ShaderID = sid;
		}
		model.ShaderMapping = model.Geometries.Select((DrawableGeometry _) => sid).ToArray();
		if (dr.DrawableModels == null)
		{
			DrawableModelsBlock drawableModelsBlock = (dr.DrawableModels = new DrawableModelsBlock());
		}
		dr.DrawableModels.High = (dr.DrawableModels.High ?? Array.Empty<DrawableModel>()).Append(model).ToArray();
		FinishDrawable(dr, resetBounds: false);
	}

	private static void FinishDrawable(Drawable dr, bool resetBounds)
	{
		dr.FlagsHigh = (byte)(dr.DrawableModels?.High?.Length).GetValueOrDefault();
		dr.FlagsMed = (byte)(dr.DrawableModels?.Med?.Length).GetValueOrDefault();
		dr.FlagsLow = (byte)(dr.DrawableModels?.Low?.Length).GetValueOrDefault();
		dr.FlagsVlow = (byte)(dr.DrawableModels?.VLow?.Length).GetValueOrDefault();
		dr.BuildRenderMasks();
		dr.BuildAllModels();
		dr.BuildVertexDecls();
		SyncCounts(dr);
		Vector3 vector = (resetBounds ? new Vector3(float.MaxValue) : dr.BoundingBoxMin);
		Vector3 vector2 = (resetBounds ? new Vector3(float.MinValue) : dr.BoundingBoxMax);
		DrawableModel[] array = dr.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		for (int i = 0; i < array.Length; i++)
		{
			DrawableGeometry[] array2 = array[i].Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array2)
			{
				vector = Vector3.Min(vector, new Vector3(drawableGeometry.AABB.Min.X, drawableGeometry.AABB.Min.Y, drawableGeometry.AABB.Min.Z));
				vector2 = Vector3.Max(vector2, new Vector3(drawableGeometry.AABB.Max.X, drawableGeometry.AABB.Max.Y, drawableGeometry.AABB.Max.Z));
			}
		}
		dr.BoundingBoxMin = vector;
		dr.BoundingBoxMax = vector2;
		dr.BoundingCenter = (vector + vector2) * 0.5f;
		dr.BoundingSphereRadius = (vector2 - vector).Length() * 0.5f;
	}

	private static IndexBuffer NewIndexBuffer(ushort[] idx)
	{
		return new IndexBuffer
		{
			Indices = idx,
			IndicesCount = (uint)idx.Length
		};
	}

	private static void SyncCounts(Drawable dr)
	{
		DrawableModel[][] array = new DrawableModel[4][]
		{
			dr.DrawableModels?.High,
			dr.DrawableModels?.Med,
			dr.DrawableModels?.Low,
			dr.DrawableModels?.VLow
		};
		for (int i = 0; i < array.Length; i++)
		{
			DrawableModel[] array2 = array[i] ?? Array.Empty<DrawableModel>();
			for (int j = 0; j < array2.Length; j++)
			{
				DrawableGeometry[] array3 = array2[j]?.Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry drawableGeometry in array3)
				{
					if (drawableGeometry?.IndexBuffer?.Indices != null)
					{
						drawableGeometry.IndexBuffer.IndicesCount = (uint)drawableGeometry.IndexBuffer.Indices.Length;
						drawableGeometry.IndicesCount = drawableGeometry.IndexBuffer.IndicesCount;
						drawableGeometry.TrianglesCount = drawableGeometry.IndicesCount / 3;
					}
					if (drawableGeometry?.VertexData != null)
					{
						drawableGeometry.VerticesCount = (ushort)drawableGeometry.VertexData.VertexCount;
						if (drawableGeometry.VertexBuffer != null)
						{
							drawableGeometry.VertexBuffer.VertexCount = (uint)drawableGeometry.VertexData.VertexCount;
						}
					}
				}
			}
		}
	}

	private static uint TriColour(VertexData vd, int colOff, int v)
	{
		int num = v * vd.VertexStride + colOff;
		byte[] vertexBytes = vd.VertexBytes;
		return Pack(vertexBytes[num], vertexBytes[num + 1], vertexBytes[num + 2], vertexBytes[num + 3]);
	}

	private static void SetGeometries(DrawableModel model, List<DrawableGeometry> geoms, List<ushort> shaderIds)
	{
		model.Geometries = geoms.ToArray();
		model.ShaderMapping = shaderIds.ToArray();
		for (int i = 0; i < geoms.Count; i++)
		{
			geoms[i].ShaderID = shaderIds[i];
		}
		ushort num = (model.GeometriesCount3 = (ushort)geoms.Count);
		ushort geometriesCount = (model.GeometriesCount2 = num);
		model.GeometriesCount1 = geometriesCount;
		List<AABB_s> list = geoms.Select((DrawableGeometry g) => g.AABB).ToList();
		if (list.Count > 1)
		{
			list.Insert(0, new AABB_s
			{
				Min = list.Aggregate(new Vector4(float.MaxValue), (Vector4 a, AABB_s b) => Vector4.Min(a, b.Min)),
				Max = list.Aggregate(new Vector4(float.MinValue), (Vector4 a, AABB_s b) => Vector4.Max(a, b.Max))
			});
		}
		model.BoundsData = list.ToArray();
	}

	private static (long Labels, long Zones) StripOverlays(List<(string Name, YddFile Ydd)> ydds, bool labels, bool zones, OverlayRules rules)
	{
		long lTris = 0L;
		long zTris = 0L;
		StripWhere(ydds, Keep);
		if (zones | labels)
		{
			foreach (var ydd in ydds)
			{
				var (num, num2) = UntintBase(ydd.Ydd, rules, labels, zones);
				lTris += num;
				zTris += num2;
			}
		}
		return (Labels: lTris, Zones: zTris);
		bool Keep(Tri t)
		{
			if (labels && rules.IsLabel(in t) && !rules.IsLowMark(in t))
			{
				lTris++;
				return false;
			}
			if (zones && rules.IsZone(in t))
			{
				zTris++;
				return false;
			}
			return true;
		}
	}

	internal static Func<float, float, float, bool>? LabelEraseTest(IReadOnlyList<LabelErase>? erase)
	{
		if (erase == null || erase.Count == 0)
		{
			return null;
		}
		List<(float Z0, float Z1, float X0, float Y0, float X1, float Y1, (float[] H, float X0, float Y0, float X1, float Y1)[] Hulls)> items = new List<(float, float, float, float, float, float, (float[], float, float, float, float)[])>();
		foreach (LabelErase item2 in erase)
		{
			if (item2?.Hulls == null || item2.Z1 <= 12.49f)
			{
				continue;
			}
			(float[], float, float, float, float)[] array = item2.Hulls.Where((float[] h) => h != null && h.Length >= 6 && h.Length % 2 == 0).Select((float[] h) =>
			{
				float num = float.MaxValue;
				float num2 = float.MaxValue;
				float num3 = float.MinValue;
				float num4 = float.MinValue;
				for (int i = 0; i + 1 < h.Length; i += 2)
				{
					num = Math.Min(num, h[i]);
					num3 = Math.Max(num3, h[i]);
					num2 = Math.Min(num2, h[i + 1]);
					num4 = Math.Max(num4, h[i + 1]);
				}
				return (h: h, x0: num, y0: num2, x1: num3, y1: num4);
			}).ToArray();
			if (array.Length != 0)
			{
				items.Add((Math.Max(item2.Z0, 12.49f), item2.Z1, array.Min(((float[] h, float x0, float y0, float x1, float y1) q) => q.x0), array.Min(((float[] h, float x0, float y0, float x1, float y1) q) => q.y0), array.Max(((float[] h, float x0, float y0, float x1, float y1) q) => q.x1), array.Max(((float[] h, float x0, float y0, float x1, float y1) q) => q.y1), array));
			}
		}
		if (items.Count == 0)
		{
			return null;
		}
		return (float z, float x, float y) =>
		{
			foreach (var item3 in items)
			{
				if (!(z < item3.Z0) && !(z > item3.Z1) && !(x < item3.X0) && !(x > item3.X1) && !(y < item3.Y0) && !(y > item3.Y1))
				{
					(float[], float, float, float, float)[] item = item3.Hulls;
					for (int i = 0; i < item.Length; i++)
					{
						(float[], float, float, float, float) tuple = item[i];
						if (x >= tuple.Item2 && x <= tuple.Item4 && y >= tuple.Item3 && y <= tuple.Item5 && InsideConvex(tuple.Item1, x, y))
						{
							return true;
						}
					}
				}
			}
			return false;
		};
	}

	private static bool InsideConvex(float[] h, float x, float y)
	{
		int num = 0;
		int i = 0;
		int num2 = h.Length - 2;
		for (; i < h.Length; i += 2)
		{
			double num3 = ((double)h[i] - (double)h[num2]) * ((double)y - (double)h[num2 + 1]) - ((double)h[i + 1] - (double)h[num2 + 1]) * ((double)x - (double)h[num2]);
			if (!(Math.Abs(num3) < 1E-09))
			{
				int num4 = ((num3 > 0.0) ? 1 : (-1));
				if (num == 0)
				{
					num = num4;
				}
				else if (num4 != num)
				{
					return false;
				}
			}
			num2 = i;
		}
		return true;
	}

	private static long StripWhere(List<(string Name, YddFile Ydd)> ydds, Func<Tri, bool> keep)
	{
		long dropped = 0L;
		foreach (var ydd in ydds)
		{
			DrawableDictionary drawableDict = ydd.Ydd.DrawableDict;
			if (drawableDict?.Drawables?.data_items == null || drawableDict.Hashes == null)
			{
				continue;
			}
			List<(uint, Drawable)> list = new List<(uint, Drawable)>();
			bool flag = false;
			for (int i = 0; i < drawableDict.Drawables.data_items.Length && i < drawableDict.Hashes.Length; i++)
			{
				Drawable drawable = drawableDict.Drawables.data_items[i];
				DrawableModelsBlock drawableModelsBlock = drawable?.DrawableModels;
				if (drawableModelsBlock == null)
				{
					list.Add((drawableDict.Hashes[i], drawable));
					continue;
				}
				bool changed = false;
				DrawableModel[] array = StripLod(drawableModelsBlock.High);
				DrawableModel[] array2 = StripLod(drawableModelsBlock.Med);
				DrawableModel[] array3 = StripLod(drawableModelsBlock.Low);
				DrawableModel[] array4 = StripLod(drawableModelsBlock.VLow);
				if (!changed)
				{
					list.Add((drawableDict.Hashes[i], drawable));
					continue;
				}
				flag = true;
				if (array != null || array2 != null || array3 != null || array4 != null)
				{
					drawableModelsBlock.High = array;
					drawableModelsBlock.Med = array2;
					drawableModelsBlock.Low = array3;
					drawableModelsBlock.VLow = array4;
					FinishDrawable(drawable, resetBounds: true);
					list.Add((drawableDict.Hashes[i], drawable));
				}
				DrawableModel[]? StripLod(DrawableModel[]? lod)
				{
					if (lod == null)
					{
						return null;
					}
					List<DrawableModel> list2 = new List<DrawableModel>();
					foreach (DrawableModel drawableModel in lod)
					{
						if (drawableModel?.Geometries != null)
						{
							List<DrawableGeometry> list3 = new List<DrawableGeometry>();
							List<ushort> list4 = new List<ushort>();
							bool flag2 = false;
							for (int k = 0; k < drawableModel.Geometries.Length; k++)
							{
								DrawableGeometry drawableGeometry = drawableModel.Geometries[k];
								ushort item = ((drawableModel.ShaderMapping != null && k < drawableModel.ShaderMapping.Length) ? drawableModel.ShaderMapping[k] : drawableGeometry.ShaderID);
								int valueOrDefault = (drawableGeometry?.IndexBuffer?.Indices?.Length).GetValueOrDefault();
								DrawableGeometry drawableGeometry2 = ((drawableGeometry == null) ? null : FilterGeometry(drawableGeometry, Keep));
								if ((drawableGeometry2?.IndexBuffer?.Indices?.Length).GetValueOrDefault() == valueOrDefault && drawableGeometry != null)
								{
									list3.Add(drawableGeometry);
									list4.Add(item);
								}
								else
								{
									flag2 = true;
									if (drawableGeometry2 != null)
									{
										list3.Add(drawableGeometry2);
										list4.Add(item);
									}
								}
							}
							if (!flag2)
							{
								list2.Add(drawableModel);
							}
							else
							{
								changed = true;
								if (list3.Count != 0)
								{
									SetGeometries(drawableModel, list3, list4);
									list2.Add(drawableModel);
								}
							}
						}
					}
					if (list2.Count != 0)
					{
						return list2.ToArray();
					}
					return null;
				}
			}
			if (flag)
			{
				drawableDict.Hashes = list.Select(((uint, Drawable) e) => e.Item1).ToArray();
				drawableDict.Drawables.data_items = list.Select(((uint, Drawable) e) => e.Item2).ToArray();
			}
		}
		return dropped;
		bool Keep(Tri t)
		{
			if (keep(t))
			{
				return true;
			}
			dropped++;
			return false;
		}
	}

	private static (long Labels, long Zones) UntintBase(YddFile ydd, OverlayRules rules, bool labels, bool zones)
	{
		long num = 0L;
		long num2 = 0L;
		HashSet<VertexData> hashSet = new HashSet<VertexData>();
		Drawable[] array = DictDrawables(ydd);
		for (int i = 0; i < array.Length; i++)
		{
			DrawableModelsBlock drawableModelsBlock = array[i]?.DrawableModels;
			if (drawableModelsBlock == null)
			{
				continue;
			}
			DrawableModel[][] array2 = new DrawableModel[4][] { drawableModelsBlock.High, drawableModelsBlock.Med, drawableModelsBlock.Low, drawableModelsBlock.VLow };
			for (int j = 0; j < array2.Length; j++)
			{
				DrawableModel[] array3 = array2[j] ?? Array.Empty<DrawableModel>();
				for (int k = 0; k < array3.Length; k++)
				{
					DrawableGeometry[] array4 = array3[k]?.Geometries ?? Array.Empty<DrawableGeometry>();
					foreach (DrawableGeometry obj in array4)
					{
						VertexData vertexData = obj?.VertexData;
						ushort[] array5 = obj?.IndexBuffer?.Indices;
						if (vertexData?.VertexBytes == null || array5 == null || !hashSet.Add(vertexData) || !TryLayout(vertexData, out var posOff, out var colOff))
						{
							continue;
						}
						Dictionary<int, uint> dictionary = new Dictionary<int, uint>();
						for (int m = 0; m + 2 < array5.Length; m += 3)
						{
							Tri t = MakeTri(vertexData, posOff, colOff, array5[m], array5[m + 1], array5[m + 2]);
							bool flag = rules.IsLowMark(in t);
							if (flag ? (!labels) : (!zones))
							{
								continue;
							}
							bool flag2 = false;
							for (int n = 0; n < 3; n++)
							{
								uint colour = TriColour(vertexData, colOff, array5[m + n]);
								uint? num3 = (flag ? rules.UntintMarkTo(in t, colour) : rules.UntintTo(in t, colour));
								if (num3.HasValue)
								{
									uint valueOrDefault = num3.GetValueOrDefault();
									dictionary[array5[m + n]] = valueOrDefault;
									flag2 = true;
								}
							}
							if (flag2)
							{
								if (flag)
								{
									num++;
								}
								else
								{
									num2++;
								}
							}
						}
						foreach (var (num6, num7) in dictionary)
						{
							int num8 = num6 * vertexData.VertexStride + colOff;
							byte[] vertexBytes = vertexData.VertexBytes;
							vertexBytes[num8] = (byte)(num7 >> 24);
							vertexBytes[num8 + 1] = (byte)(num7 >> 16);
							vertexBytes[num8 + 2] = (byte)(num7 >> 8);
							vertexBytes[num8 + 3] = (byte)num7;
						}
					}
				}
			}
		}
		return (Labels: num, Zones: num2);
	}

	internal static int[] PhotoCellsWithin(IReadOnlyList<MapPhoto> photos, long budget, out long want, out bool shrunk)
	{
		(int W, int H)[] size = new (int, int)[photos.Count];
		for (int i = 0; i < photos.Count; i++)
		{
			try
			{
				MagickImageInfo magickImageInfo = new MagickImageInfo(photos[i].Image);
				size[i] = (W: (int)magickImageInfo.Width, H: (int)magickImageInfo.Height);
			}
			catch
			{
				size[i] = (W: 256, H: 256);
			}
		}
		int[] array = size.Select(((int W, int H) z) => Math.Min(Math.Max(z.W, z.H), 256)).ToArray();
		want = Tris(array);
		shrunk = false;
		if (want <= budget)
		{
			return array;
		}
		shrunk = true;
		double f = Math.Sqrt((double)Math.Max(budget, 0L) / (double)want);
		int[] array2 = array;
		for (int num = 0; num < 40; num++)
		{
			array2 = array.Select((int n) => Math.Min(n, Math.Max(16, (int)Math.Floor((double)n * f)))).ToArray();
			if (Tris(array2) <= budget)
			{
				break;
			}
			f *= 0.95;
		}
		return array2;
		long Tris(int[] caps)
		{
			long num2 = 0L;
			for (int j = 0; j < size.Length; j++)
			{
				(int W, int H) tuple = size[j];
				int item = tuple.W;
				int item2 = tuple.H;
				int num3 = Math.Max(item, item2);
				int num4 = Math.Min(item, item2);
				if (num4 >= 2 && caps[j] >= 2)
				{
					int num5 = Math.Min(num3, caps[j]);
					int num6 = Math.Max(1, (int)Math.Round((double)num4 * (double)num5 / (double)num3));
					num2 += 2L * (long)(num5 - 1) * Math.Max(0, num6 - 1);
				}
			}
			return num2;
		}
	}

	private static void AddOnce(List<string> list, string s)
	{
		if (!list.Contains(s))
		{
			list.Add(s);
		}
	}

	private static void AddPhoto(MapPhoto photo, float z, List<string> warnings, List<MeshVertex> verts, List<int> tris, int maxCells = 256)
	{
		int w;
		int height;
		byte[] rgba;
		try
		{
			using MagickImage magickImage = new MagickImage(photo.Image);
			magickImage.AutoOrient();
			uint num = (uint)Math.Clamp(maxCells, 2, 256);
			if (Math.Max(magickImage.Width, magickImage.Height) > num)
			{
				magickImage.Resize(new MagickGeometry(num, num));
			}
			w = (int)magickImage.Width;
			height = (int)magickImage.Height;
			rgba = magickImage.GetPixels().ToByteArray(PixelMapping.RGBA);
			bool Opaque(int num13, int num12)
			{
				return rgba[(num12 * w + num13) * 4 + 3] >= 128;
			}
		}
		catch (Exception ex)
		{
			warnings.Add(Loc.T("mapCreator.warn.photoUnreadable", ("message", ex.Message)));
			return;
		}
		if (w < 2 || height < 2 || photo.Width <= 0f)
		{
			return;
		}
		float num2 = photo.Width * (float)(height - 1) / (float)(w - 1);
		float x = photo.RotationDeg * (float)Math.PI / 180f;
		float num3 = MathF.Cos(x);
		float num4 = MathF.Sin(x);
		int count = verts.Count;
		int count2 = tris.Count;
		for (int i = 0; i < height; i++)
		{
			for (int j = 0; j < w; j++)
			{
				float num5 = ((float)j / (float)(w - 1) - 0.5f) * photo.Width;
				float num6 = (0.5f - (float)i / (float)(height - 1)) * num2;
				int num7 = (i * w + j) * 4;
				verts.Add(new MeshVertex(photo.CenterX + num5 * num3 - num6 * num4, photo.CenterY + num5 * num4 + num6 * num3, z, Pack(rgba[num7], rgba[num7 + 1], rgba[num7 + 2], byte.MaxValue)));
			}
		}
		for (int k = 0; k + 1 < height; k++)
		{
			for (int l = 0; l + 1 < w; l++)
			{
				if (Opaque(l, k) && Opaque(l + 1, k) && Opaque(l, k + 1) && Opaque(l + 1, k + 1))
				{
					int num8 = count + k * w + l;
					int num9 = num8 + 1;
					int num10 = num8 + w;
					int num11 = num10 + 1;
					tris.AddRange(new int[6] { num8, num10, num9, num9, num10, num11 });
				}
			}
		}
		Log($"картинка {w}x{height} → {(tris.Count - count2) / 3:N0} треуг.");
	}

	private static float ObjectZ(bool above, int order, float aboveZ, float underZ)
	{
		if (!above)
		{
			return underZ + 0.0002f * (float)Math.Clamp(order, 0, 900);
		}
		return aboveZ + 0.004f * (float)Math.Clamp(order, 0, 2000);
	}

	private static float LayerZ(float z)
	{
		return Math.Clamp(z, -4.9f, 60f);
	}

	private static LayerHeights ComputeLayerHeights(List<(string Name, YddFile Ydd)> ydds)
	{
		float landMin = float.MaxValue;
		Dictionary<int, (long N, float Min, float Max)> bins = new Dictionary<int, (long, float, float)>();
		foreach (var ydd in ydds)
		{
			ForEachTriangle(ydd.Ydd, (Tri t) =>
			{
				if (!(t.Z < -5f))
				{
					landMin = Math.Min(landMin, t.Z);
					if (!(t.Z < 3f) && !(t.Z > 12.005f))
					{
						int key = (int)MathF.Floor(t.Z * 4f);
						(long, float, float) valueOrDefault = bins.GetValueOrDefault(key, (0L, float.MaxValue, float.MinValue));
						bins[key] = (valueOrDefault.Item1 + 1, Math.Min(valueOrDefault.Item2, t.Z), Math.Max(valueOrDefault.Item3, t.Z));
					}
				}
			});
		}
		(long, float, float)? tuple = Dominant(3f, 9f);
		(long, float, float)? tuple2 = Dominant(9f, 12.255f);
		float sea = ((landMin == float.MaxValue) ? (-1f) : Math.Max(-4.9f, landMin - 0.5f));
		float land = (tuple?.Item2 ?? 6f) - 0.02f;
		float buildings = (tuple2?.Item2 ?? 12f) - 0.02f;
		float roads = (tuple2?.Item3 ?? 12f) + 0.001f;
		return new LayerHeights(sea, land, buildings, roads, 12.4904995f, Math.Min(TopZ(ydds) + 0.5f, 52f));
		(long N, float Min, float Max)? Dominant(float lo, float hi)
		{
			(long, float, float)? result = null;
			foreach (var (num2, value) in bins)
			{
				if ((float)num2 / 4f >= lo && (float)num2 / 4f < hi && (!result.HasValue || value.Item1 > result.Value.Item1))
				{
					result = value;
				}
			}
			return result;
		}
	}

	private static void AddStrokes(IReadOnlyList<MapStroke> strokes, float aboveZ, float underZ, List<MeshVertex> verts, List<int> tris)
	{
		int count = tris.Count;
		foreach (MapStroke stroke in strokes)
		{
			float? z = stroke.Z;
			float num;
			if (z.HasValue)
			{
				float valueOrDefault = z.GetValueOrDefault();
				num = LayerZ(valueOrDefault);
			}
			else
			{
				num = ObjectZ(stroke.AboveLabels, stroke.Order, aboveZ, underZ);
			}
			float z2 = num;
			if (stroke.Triangles)
			{
				AppendTriangles(verts, tris, stroke, z2);
			}
			else if (stroke.Filled)
			{
				AppendFill(verts, tris, stroke, z2);
			}
			else if (stroke.Width > 0f && stroke.Points.Count >= 2)
			{
				AppendStroke(verts, tris, stroke, z2);
			}
		}
		if (strokes.Count > 0)
		{
			Log($"рисунок: мазков {strokes.Count}, {(tris.Count - count) / 3:N0} треуг.");
		}
	}

	private static void AddTints(List<(string Name, YddFile Ydd)> ydds, IReadOnlyList<MapStroke> tints, float aboveZ, float underZ, List<MeshVertex> verts, List<int> tris)
	{
		List<(float, float, float, float, float, float, uint, float, float)> list = new List<(float, float, float, float, float, float, uint, float, float)>();
		foreach (MapStroke tint in tints)
		{
			float? z = tint.Z;
			float num;
			if (z.HasValue)
			{
				float valueOrDefault = z.GetValueOrDefault();
				num = LayerZ(valueOrDefault);
			}
			else
			{
				num = ObjectZ(tint.AboveLabels, tint.Order, aboveZ, underZ);
			}
			float item = num;
			float num2 = Math.Clamp(tint.Alpha, 0f, 1f);
			if (!(num2 <= 0f))
			{
				for (int i = 0; i + 5 < tint.Points.Count; i += 6)
				{
					list.Add((tint.Points[i], tint.Points[i + 1], tint.Points[i + 2], tint.Points[i + 3], tint.Points[i + 4], tint.Points[i + 5], tint.Rgba, num2, item));
				}
			}
		}
		if (list.Count == 0)
		{
			return;
		}
		Dictionary<long, List<int>> dictionary = new Dictionary<long, List<int>>();
		for (int j = 0; j < list.Count; j++)
		{
			(float, float, float, float, float, float, uint, float, float) tuple = list[j];
			int num3 = (int)MathF.Floor(MathF.Min(tuple.Item1, MathF.Min(tuple.Item3, tuple.Item5)) / 64f);
			int num4 = (int)MathF.Floor(MathF.Max(tuple.Item1, MathF.Max(tuple.Item3, tuple.Item5)) / 64f);
			int num5 = (int)MathF.Floor(MathF.Min(tuple.Item2, MathF.Min(tuple.Item4, tuple.Item6)) / 64f);
			int num6 = (int)MathF.Floor(MathF.Max(tuple.Item2, MathF.Max(tuple.Item4, tuple.Item6)) / 64f);
			for (int k = num3; k <= num4; k++)
			{
				for (int l = num5; l <= num6; l++)
				{
					if (!dictionary.TryGetValue(CellKey(k, l), out var value))
					{
						value = (dictionary[CellKey(k, l)] = new List<int>());
					}
					value.Add(j);
				}
			}
		}
		long num7 = 0L;
		long num8 = 0L;
		HashSet<int> hashSet = new HashSet<int>();
		List<(float, float)> list3 = new List<(float, float)>(9);
		List<(float, float)> list4 = new List<(float, float)>(9);
		foreach (var ydd in ydds)
		{
			Drawable[] array = DictDrawables(ydd.Ydd);
			for (int m = 0; m < array.Length; m++)
			{
				DrawableModel[] array2 = array[m]?.DrawableModels?.High ?? Array.Empty<DrawableModel>();
				for (int n = 0; n < array2.Length; n++)
				{
					DrawableGeometry[] array3 = array2[n]?.Geometries ?? Array.Empty<DrawableGeometry>();
					foreach (DrawableGeometry drawableGeometry in array3)
					{
						VertexData vd = drawableGeometry?.VertexData;
						ushort[] array4 = drawableGeometry?.IndexBuffer?.Indices;
						if (vd?.VertexBytes == null || array4 == null || !TryLayout(vd, out var po, out var colOff))
						{
							continue;
						}
						for (int num10 = 0; num10 + 2 < array4.Length; num10 += 3)
						{
							int num11 = array4[num10];
							int num12 = array4[num10 + 1];
							int num13 = array4[num10 + 2];
							Tri tri = MakeTri(vd, po, colOff, num11, num12, num13);
							if (tri.Z < -5f || Classify(tri.Rgba) == "hidden")
							{
								continue;
							}
							float z2 = (Z(num11) + Z(num12) + Z(num13)) / 3f + 1E-05f;
							float num14 = X(num11);
							float num15 = Y(num11);
							float num16 = X(num12);
							float num17 = Y(num12);
							float num18 = X(num13);
							float num19 = Y(num13);
							float num20 = MathF.Min(num14, MathF.Min(num16, num18));
							float num21 = MathF.Max(num14, MathF.Max(num16, num18));
							float num22 = MathF.Min(num15, MathF.Min(num17, num19));
							float num23 = MathF.Max(num15, MathF.Max(num17, num19));
							hashSet.Clear();
							bool flag = false;
							for (int num24 = (int)MathF.Floor(num20 / 64f); num24 <= (int)MathF.Floor(num21 / 64f); num24++)
							{
								for (int num25 = (int)MathF.Floor(num22 / 64f); num25 <= (int)MathF.Floor(num23 / 64f); num25++)
								{
									if (!dictionary.TryGetValue(CellKey(num24, num25), out var value2))
									{
										continue;
									}
									foreach (int item3 in value2)
									{
										if (!hashSet.Add(item3))
										{
											continue;
										}
										(float, float, float, float, float, float, uint, float, float) tuple2 = list[item3];
										if (tri.Z >= tuple2.Item9 || MathF.Max(tuple2.Item1, MathF.Max(tuple2.Item3, tuple2.Item5)) < num20 || MathF.Min(tuple2.Item1, MathF.Min(tuple2.Item3, tuple2.Item5)) > num21 || MathF.Max(tuple2.Item2, MathF.Max(tuple2.Item4, tuple2.Item6)) < num22 || MathF.Min(tuple2.Item2, MathF.Min(tuple2.Item4, tuple2.Item6)) > num23)
										{
											continue;
										}
										list3.Clear();
										list3.Add((num14, num15));
										list3.Add((num16, num17));
										list3.Add((num18, num19));
										float num26 = (tuple2.Item3 - tuple2.Item1) * (tuple2.Item6 - tuple2.Item2) - (tuple2.Item4 - tuple2.Item2) * (tuple2.Item5 - tuple2.Item1);
										if (MathF.Abs(num26) < 1E-06f)
										{
											continue;
										}
										float sg = ((num26 > 0f) ? 1f : (-1f));
										(float, float, float, float)[] array5 = new (float, float, float, float)[3]
										{
											(tuple2.Item1, tuple2.Item2, tuple2.Item3, tuple2.Item4),
											(tuple2.Item3, tuple2.Item4, tuple2.Item5, tuple2.Item6),
											(tuple2.Item5, tuple2.Item6, tuple2.Item1, tuple2.Item2)
										};
										for (int num27 = 0; num27 < array5.Length; num27++)
										{
											var (px, py, qx, qy) = array5[num27];
											list4.Clear();
											for (int num28 = 0; num28 < list3.Count; num28++)
											{
												(float, float) item2 = list3[num28];
												(float, float) tuple4 = list3[(num28 + 1) % list3.Count];
												float num29 = Side(item2.Item1, item2.Item2);
												float num30 = Side(tuple4.Item1, tuple4.Item2);
												if (num29 >= 0f)
												{
													list4.Add(item2);
												}
												if (num29 >= 0f != num30 >= 0f)
												{
													float num31 = num29 / (num29 - num30);
													list4.Add((item2.Item1 + (tuple4.Item1 - item2.Item1) * num31, item2.Item2 + (tuple4.Item2 - item2.Item2) * num31));
												}
											}
											List<(float, float)> list5 = list4;
											list4 = list3;
											list3 = list5;
											if (list3.Count < 3)
											{
												break;
											}
											float Side(float x, float y)
											{
												return sg * ((qx - px) * (y - py) - (qy - py) * (x - px));
											}
										}
										if (list3.Count < 3)
										{
											continue;
										}
										uint rgba = Mix(tri.Rgba, tuple2.Item7, tuple2.Item8);
										int count = verts.Count;
										foreach (var item4 in list3)
										{
											verts.Add(new MeshVertex(item4.Item1, item4.Item2, z2, rgba));
										}
										for (int num32 = 1; num32 + 1 < list3.Count; num32++)
										{
											tris.AddRange(new int[3]
											{
												count,
												count + num32,
												count + num32 + 1
											});
										}
										num7++;
										flag = true;
									}
								}
							}
							if (flag)
							{
								num8++;
							}
						}
						float X(int v)
						{
							return BitConverter.ToSingle(vd.VertexBytes, v * vd.VertexStride + po);
						}
						float Y(int v)
						{
							return BitConverter.ToSingle(vd.VertexBytes, v * vd.VertexStride + po + 4);
						}
						float Z(int v)
						{
							return BitConverter.ToSingle(vd.VertexBytes, v * vd.VertexStride + po + 8);
						}
					}
				}
			}
		}
		Log($"прозрачные слои: {list.Count:N0} треуг., задето треугольников карты {num8:N0}, кусков {num7:N0}");
		static long CellKey(int num33, int num34)
		{
			return ((long)num33 << 32) ^ (uint)num34;
		}
		static uint Mix(uint under, uint over, float a)
		{
			return (uint)((C(24) << 24) | (C(16) << 16) | (C(8) << 8) | 0xFF);
			byte C(int sh)
			{
				return (byte)Math.Round((float)((under >> sh) & 0xFF) * (1f - a) + (float)((over >> sh) & 0xFF) * a);
			}
		}
	}

	private static void AppendTriangles(List<MeshVertex> verts, List<int> tris, MapStroke st, float z)
	{
		for (int i = 0; i + 5 < st.Points.Count; i += 6)
		{
			int count = verts.Count;
			for (int j = 0; j < 3; j++)
			{
				verts.Add(new MeshVertex(st.Points[i + 2 * j], st.Points[i + 2 * j + 1], z, st.Rgba));
			}
			tris.AddRange(new int[3]
			{
				count,
				count + 1,
				count + 2
			});
		}
	}

	private static void AppendFill(List<MeshVertex> verts, List<int> tris, MapStroke st, float z)
	{
		int num = st.Points.Count / 2;
		if (num >= 3)
		{
			float num2 = 0f;
			float num3 = 0f;
			for (int i = 0; i < num; i++)
			{
				num2 += st.Points[2 * i];
				num3 += st.Points[2 * i + 1];
			}
			int count = verts.Count;
			verts.Add(new MeshVertex(num2 / (float)num, num3 / (float)num, z, st.Rgba));
			int count2 = verts.Count;
			for (int j = 0; j < num; j++)
			{
				verts.Add(new MeshVertex(st.Points[2 * j], st.Points[2 * j + 1], z, st.Rgba));
			}
			for (int k = 0; k < num; k++)
			{
				tris.AddRange(new int[3]
				{
					count,
					count2 + k,
					count2 + (k + 1) % num
				});
			}
		}
	}

	private static void AppendStroke(List<MeshVertex> verts, List<int> tris, MapStroke st, float z)
	{
		float num = st.Width / 2f;
		List<(float, float)> list = new List<(float, float)>();
		for (int i = 0; i + 1 < st.Points.Count; i += 2)
		{
			(float, float) item = (st.Points[i], st.Points[i + 1]);
			if (list.Count != 0)
			{
				if (!(MathF.Abs(item.Item1 - list[list.Count - 1].Item1) + MathF.Abs(item.Item2 - list[list.Count - 1].Item2) > 0.05f))
				{
					continue;
				}
			}
			list.Add(item);
		}
		foreach (var item8 in list)
		{
			float item2 = item8.Item1;
			float item3 = item8.Item2;
			int num2 = V(item2, item3);
			int count = verts.Count;
			for (int j = 0; j < 12; j++)
			{
				float x = (float)(j * 2) * (float)Math.PI / 12f;
				V(item2 + num * MathF.Cos(x), item3 + num * MathF.Sin(x));
			}
			for (int k = 0; k < 12; k++)
			{
				tris.AddRange(new int[3]
				{
					num2,
					count + k,
					count + (k + 1) % 12
				});
			}
		}
		for (int l = 0; l + 1 < list.Count; l++)
		{
			(float, float) tuple = list[l];
			float item4 = tuple.Item1;
			float item5 = tuple.Item2;
			(float, float) tuple2 = list[l + 1];
			float item6 = tuple2.Item1;
			float item7 = tuple2.Item2;
			float num3 = item6 - item4;
			float num4 = item7 - item5;
			float num5 = MathF.Sqrt(num3 * num3 + num4 * num4);
			if (!(num5 < 0.001f))
			{
				float num6 = (0f - num4) / num5 * num;
				float num7 = num3 / num5 * num;
				int num8 = V(item4 + num6, item5 + num7);
				int num9 = V(item4 - num6, item5 - num7);
				int num10 = V(item6 + num6, item7 + num7);
				int num11 = V(item6 - num6, item7 - num7);
				tris.AddRange(new int[6] { num8, num9, num10, num10, num9, num11 });
			}
		}
		int V(float x2, float y)
		{
			verts.Add(new MeshVertex(x2, y, z, st.Rgba));
			return verts.Count - 1;
		}
	}

	private static void AddFort(List<MeshVertex> verts, List<int> tris, (uint Light, uint Dark)? recolour = null)
	{
		Assembly assembly = typeof(VectorMapCreator).Assembly;
		string name = assembly.GetManifestResourceNames().First((string n) => n.EndsWith("fort_tris.json", StringComparison.OrdinalIgnoreCase));
		using Stream utf8Json = assembly.GetManifestResourceStream(name);
		using JsonDocument jsonDocument = JsonDocument.Parse(utf8Json);
		JsonElement rootElement = jsonDocument.RootElement;
		(string, float)[] array = new (string, float)[2]
		{
			("light", 12.15f),
			("dark", 12.2f)
		};
		for (int num = 0; num < array.Length; num++)
		{
			var (text, z) = array[num];
			int num2;
			if (recolour.HasValue)
			{
				(uint, uint) valueOrDefault = recolour.GetValueOrDefault();
				num2 = (int)((text == "light") ? valueOrDefault.Item1 : valueOrDefault.Item2);
			}
			else
			{
				num2 = (int)((uint.Parse(rootElement.GetProperty("colors").GetProperty(text).GetString()
					.TrimStart('#'), NumberStyles.HexNumber) << 8) | 0xFF);
			}
			uint rgba = (uint)num2;
			float[] array2 = (from v in rootElement.GetProperty(text).EnumerateArray()
				select v.GetSingle()).ToArray();
			for (int num3 = 0; num3 + 1 < array2.Length; num3 += 2)
			{
				tris.Add(verts.Count);
				verts.Add(new MeshVertex(array2[num3], array2[num3 + 1], z, rgba));
			}
		}
	}

	private static (uint Light, uint Dark)? FortRecolour(List<PaletteEntry> palette, IReadOnlyDictionary<uint, uint> colourMap)
	{
		PaletteEntry paletteEntry = palette.Where((PaletteEntry p) => p.Group == "buildings").MaxBy((PaletteEntry p) => p.Vertices) ?? palette.Where((PaletteEntry p) => p.Group == "grey").MaxBy((PaletteEntry p) => p.Vertices);
		if (paletteEntry == null || !uint.TryParse(paletteEntry.Rgba, NumberStyles.HexNumber, null, out var result) || !colourMap.TryGetValue(result, out var value) || value >> 8 == result >> 8)
		{
			return null;
		}
		uint light = (value & 0xFFFFFF00u) | 0xFF;
		uint num = Ch(24) | Ch(16) | Ch(8) | 0xFF;
		Log($"форт под постройки: {light:X8} / {num:X8} (основной цвет построек {paletteEntry.Rgba})");
		return (light, num);
		uint Ch(int shift)
		{
			return (uint)(Math.Clamp((int)MathF.Round((float)((light >> shift) & 0xFF) * (55f / 152f)), 0, 255) << shift);
		}
	}

	private static void AddRelief(ReliefOptions relief, uint land, List<MeshVertex> verts, List<int> tris)
	{
		float a = Math.Clamp(relief.Opacity, 0f, 1f);
		if (a <= 0f)
		{
			return;
		}
		uint num = (uint)((Mix(24) << 24) | (Mix(16) << 16) | (Mix(8) << 8) | 0xFF);
		Assembly assembly = typeof(VectorMapCreator).Assembly;
		string name = assembly.GetManifestResourceNames().First((string n) => n.EndsWith("relief_tris.json", StringComparison.OrdinalIgnoreCase));
		using (Stream utf8Json = assembly.GetManifestResourceStream(name))
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(utf8Json);
			float[] array = (from v in jsonDocument.RootElement.GetProperty("tris").EnumerateArray()
				select v.GetSingle()).ToArray();
			for (int num2 = 0; num2 + 1 < array.Length; num2 += 2)
			{
				tris.Add(verts.Count);
				verts.Add(new MeshVertex(array[num2], array[num2 + 1], 1f, num));
			}
			Log($"рельеф: {array.Length / 6:N0} треуг., цвет {num:X8} (суша {land:X8}, непрозрачность {a:F2})");
		}
		byte Mix(int shift)
		{
			return (byte)Math.Round((float)((land >> shift) & 0xFF) * (1f - a) + (float)((relief.Rgba >> shift) & 0xFF) * a);
		}
	}

	public static string? ReadLandColour(string pkgDir)
	{
		try
		{
			foreach (BigMapAnalyzer.PlanEntry item in BigMapAnalyzer.ReadManifest(pkgDir))
			{
				if (MinimapGlbExporter.IsMapRpfName(Path.GetFileName(item.TargetPath.Replace('\\', '/'))))
				{
					List<(string, YddFile)> list = MinimapGlbExporter.LoadMapYdds(SafePath.ResolveInside(pkgDir, item.SourceRel, Loc.T("misc.mapDraftFile")));
					if (list.Count > 0)
					{
						return LandColour(list).ToString("X8");
					}
				}
			}
		}
		catch (Exception ex)
		{
			Log("цвет суши не прочитан: " + ex.Message);
		}
		return null;
	}

	private static uint LandColour(List<(string Name, YddFile Ydd)> ydds)
	{
		Dictionary<uint, double> area = new Dictionary<uint, double>();
		foreach (var ydd in ydds)
		{
			ForEachTriangleXY(ydd.Ydd, (Tri t, (float X, float Y) p, (float X, float Y) q, (float X, float Y) r) =>
			{
				if (!(t.Z < -1.5f) && !(t.Z >= 3f))
				{
					double num = Math.Abs((q.X - p.X) * (r.Y - p.Y) - (r.X - p.X) * (q.Y - p.Y)) / 2f;
					area[t.Rgba] = area.GetValueOrDefault(t.Rgba) + num;
				}
			});
		}
		if (area.Count != 0)
		{
			return area.MaxBy((KeyValuePair<uint, double> kv) => kv.Value).Key;
		}
		return 488447487u;
	}

	private static bool GfxHasFort(byte[] gfx)
	{
		try
		{
			return MainMapGfxFort.HasFort(gfx);
		}
		catch
		{
			return false;
		}
	}

	private static long AddColourMesh(List<(string Name, YddFile Ydd)> ydds, List<MeshVertex> verts, List<int> tris)
	{
		List<(YddFile Ydd, float MinX, float MinY, float MaxX, float MaxY)> targets = new List<(YddFile, float, float, float, float)>();
		foreach (var ydd2 in ydds)
		{
			YddFile item = ydd2.Ydd;
			if (LastDrawable(item) == null)
			{
				continue;
			}
			Drawable[] array = DictDrawables(item);
			foreach (Drawable drawable in array)
			{
				if (drawable?.DrawableModels?.High?.FirstOrDefault((DrawableModel x) => x != null && x.Geometries?.Length > 0) != null)
				{
					targets.Add((item, drawable.BoundingBoxMin.X, drawable.BoundingBoxMin.Y, drawable.BoundingBoxMax.X, drawable.BoundingBoxMax.Y));
				}
			}
		}
		if (targets.Count == 0)
		{
			return 0L;
		}
		Dictionary<YddFile, List<int>> dictionary = new Dictionary<YddFile, List<int>>(ReferenceEqualityComparer.Instance);
		for (int num = 0; num + 2 < tris.Count; num += 3)
		{
			MeshVertex meshVertex = verts[tris[num]];
			MeshVertex meshVertex2 = verts[tris[num + 1]];
			MeshVertex meshVertex3 = verts[tris[num + 2]];
			int num2 = Pick((meshVertex.X + meshVertex2.X + meshVertex3.X) / 3f, (meshVertex.Y + meshVertex2.Y + meshVertex3.Y) / 3f);
			if (num2 >= 0)
			{
				if (!dictionary.TryGetValue(targets[num2].Ydd, out var value))
				{
					value = (dictionary[targets[num2].Ydd] = new List<int>());
				}
				value.Add(tris[num]);
				value.Add(tris[num + 1]);
				value.Add(tris[num + 2]);
			}
		}
		long num3 = 0L;
		foreach (var (ydd, tris2) in dictionary)
		{
			num3 += AppendMeshSorted(ydd, verts, tris2);
		}
		return num3;
		int Pick(float x, float y)
		{
			int result = -1;
			float num4 = float.MaxValue;
			float num5 = float.MaxValue;
			bool flag = false;
			for (int j = 0; j < targets.Count; j++)
			{
				(YddFile, float, float, float, float) tuple = targets[j];
				if (x >= tuple.Item2 && x <= tuple.Item4 && y >= tuple.Item3 && y <= tuple.Item5)
				{
					float num6 = (tuple.Item4 - tuple.Item2) * (tuple.Item5 - tuple.Item3);
					if (!flag || num6 < num4)
					{
						result = j;
						num4 = num6;
						flag = true;
					}
				}
				else if (!flag)
				{
					float num7 = Math.Max(Math.Max(tuple.Item2 - x, 0f), x - tuple.Item4);
					float num8 = Math.Max(Math.Max(tuple.Item3 - y, 0f), y - tuple.Item5);
					float num9 = num7 * num7 + num8 * num8;
					if (num9 < num5)
					{
						result = j;
						num5 = num9;
					}
				}
			}
			return result;
		}
	}

	private static void MergeTiles(List<(string Name, YddFile Ydd)> ydds, Func<float, float>? zMap = null)
	{
		List<(YddFile Ydd, Drawable Template, (int I, int J)? Cell, List<MeshVertex> Verts, List<int> Tris)> tiles = new List<(YddFile, Drawable, (int, int)?, List<MeshVertex>, List<int>)>();
		HashSet<YddFile> hashSet = new HashSet<YddFile>(ReferenceEqualityComparer.Instance);
		Dictionary<uint, int> dictionary = new Dictionary<uint, int>();
		foreach (var ydd in ydds)
		{
			YddFile item = ydd.Ydd;
			if (hashSet.Add(item))
			{
				uint[] array = item.DrawableDict?.Hashes ?? Array.Empty<uint>();
				foreach (uint key in array)
				{
					dictionary[key] = dictionary.GetValueOrDefault(key) + 1;
				}
			}
		}
		hashSet.Clear();
		foreach (var (input, yddFile) in ydds)
		{
			if (hashSet.Add(yddFile))
			{
				Match match = TileNameRx.Match(input);
				(int, int)? tuple2 = (match.Success ? new (int, int)?((int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value))) : (((int, int)?)null));
				Drawable drawable = MergeTemplate(yddFile, tuple2, dictionary);
				if (drawable != null)
				{
					tiles.Add((yddFile, drawable, tuple2, new List<MeshVertex>(), new List<int>()));
				}
			}
		}
		Dictionary<(int, int), int> byCell = new Dictionary<(int, int), int>();
		for (int j = 0; j < tiles.Count; j++)
		{
			(int, int)? item2 = tiles[j].Cell;
			if (item2.HasValue)
			{
				(int, int) valueOrDefault = item2.GetValueOrDefault();
				byCell.TryAdd(valueOrDefault, j);
			}
		}
		long cut = 0L;
		for (int k = 0; k < tiles.Count; k++)
		{
			int own = k;
			ForEachMergeTri(tiles[k].Ydd, (MeshVertex a, MeshVertex b, MeshVertex c) =>
			{
				if (!tiles[own].Cell.HasValue)
				{
					Add(own, a, b, c);
				}
				else
				{
					int num = CellI(Math.Min(a.X, Math.Min(b.X, c.X)) + 0.01f);
					int num2 = CellI(Math.Max(a.X, Math.Max(b.X, c.X)) - 0.01f);
					int num3 = CellJ(Math.Max(a.Y, Math.Max(b.Y, c.Y)) - 0.01f);
					int num4 = CellJ(Math.Min(a.Y, Math.Min(b.Y, c.Y)) + 0.01f);
					if (num2 < num)
					{
						num2 = num;
					}
					if (num4 < num3)
					{
						num4 = num3;
					}
					if (num == num2 && num3 == num4)
					{
						Add(byCell.TryGetValue((num, num3), out var value) ? value : own, a, b, c);
					}
					else
					{
						long num5 = cut;
						cut = num5 + 1;
						for (int l = num; l <= num2; l++)
						{
							for (int m = num3; m <= num4; m++)
							{
								float num6 = -2150f + (float)(l - 2) * 1175f;
								float num7 = 3836f - (float)(m - 3) * 1388f;
								List<MeshVertex> list = ClipToRect(new List<MeshVertex> { a, b, c }, num6, num7 - 1388f, num6 + 1175f, num7);
								if (list.Count >= 3)
								{
									int k2 = (byCell.TryGetValue((l, m), out var value2) ? value2 : own);
									for (int n = 1; n + 1 < list.Count; n++)
									{
										MeshVertex meshVertex = list[0];
										MeshVertex meshVertex2 = list[n];
										MeshVertex c2 = list[n + 1];
										MeshVertex b2 = meshVertex2;
										MeshVertex a2 = meshVertex;
										if (!(MathF.Abs((b2.X - a2.X) * (c2.Y - a2.Y) - (c2.X - a2.X) * (b2.Y - a2.Y)) < 0.0001f))
										{
											Add(k2, a2, b2, c2);
										}
									}
								}
							}
						}
					}
				}
			});
		}
		foreach (var item5 in tiles)
		{
			RebuildTile(item5.Ydd, item5.Template, item5.Verts, item5.Tris);
		}
		Log($"тайлы: слито {tiles.Count}, разрезано по клеткам {cut:N0} треуг.");
		void Add(int index, MeshVertex a, MeshVertex b, MeshVertex c)
		{
			if (zMap != null)
			{
				a = a with
				{
					Z = zMap(a.Z)
				};
				b = b with
				{
					Z = zMap(b.Z)
				};
				c = c with
				{
					Z = zMap(c.Z)
				};
			}
			List<MeshVertex> item3 = tiles[index].Verts;
			List<int> item4 = tiles[index].Tris;
			List<MeshVertex> list = item3;
			item4.Add(list.Count);
			list.Add(a);
			item4.Add(list.Count);
			list.Add(b);
			item4.Add(list.Count);
			list.Add(c);
		}
		static int CellI(float x)
		{
			return (int)MathF.Floor((x - -2150f) / 1175f) + 2;
		}
		static int CellJ(float y)
		{
			return (int)MathF.Floor((3836f - y) / 1388f) + 3;
		}
	}

	internal static Func<float, float>? LayerOrderZMap(LayerHeights h, IReadOnlyList<string> orderBottomUp)
	{
		List<string> order = orderBottomUp.Select((string s) => s.Trim().ToLowerInvariant()).ToList();
		if (order.Count != DefaultLayerOrder.Length || !DefaultLayerOrder.All(order.Contains))
		{
			return null;
		}
		if (order.SequenceEqual(DefaultLayerOrder))
		{
			return null;
		}
		float[] hi = new float[5]
		{
			h.Land + 0.0085f,
			h.Buildings + 0.0085f,
			h.Roads + 0.0085f,
			h.Zones + 0.0085f,
			60f
		};
		float[] lo = new float[5]
		{
			-5f,
			hi[0],
			hi[1],
			hi[2],
			hi[3]
		};
		int[] rank = DefaultLayerOrder.Select((string l) => order.IndexOf(l)).ToArray();
		return (float z) =>
		{
			if (z < -5f)
			{
				return z;
			}
			int i;
			for (i = 0; i < 4 && z > hi[i]; i++)
			{
			}
			float num = Math.Clamp((z - lo[i]) / (hi[i] - lo[i]), 0f, 1f);
			return 4f + (float)rank[i] * 9f + num * 4.5f;
		};
	}

	private static Drawable? MergeTemplate(YddFile ydd, (int I, int J)? cell, Dictionary<uint, int> hashUse)
	{
		DrawableDictionary drawableDict = ydd.DrawableDict;
		Drawable[] array = drawableDict?.Drawables?.data_items;
		if (drawableDict?.Hashes == null || array == null || array.Length == 0)
		{
			return null;
		}
		Drawable result = null;
		(int, int, long) other = (-1, -1, -1L);
		int num = 0;
		while (num < array.Length)
		{
			Drawable drawable = array[num];
			DrawableModelsBlock drawableModelsBlock = drawable?.DrawableModels;
			if (drawableModelsBlock == null)
			{
				return null;
			}
			DrawableModel[] med = drawableModelsBlock.Med;
			if (med == null || med.Length == 0)
			{
				DrawableModel[] low = drawableModelsBlock.Low;
				if (low == null || low.Length == 0)
				{
					DrawableModel[] vLow = drawableModelsBlock.VLow;
					if (vLow == null || vLow.Length == 0)
					{
						long num2 = 0L;
						DrawableModel[] array2 = drawableModelsBlock.High ?? Array.Empty<DrawableModel>();
						for (int i = 0; i < array2.Length; i++)
						{
							DrawableGeometry[] array3 = array2[i]?.Geometries ?? Array.Empty<DrawableGeometry>();
							foreach (DrawableGeometry drawableGeometry in array3)
							{
								if (drawableGeometry?.VertexData?.VertexBytes != null && drawableGeometry.IndexBuffer?.Indices != null)
								{
									if (!TryLayout(drawableGeometry.VertexData, out var _, out var _))
									{
										return null;
									}
									num2 += drawableGeometry.IndexBuffer.Indices.Length / 3;
								}
							}
						}
						if (num2 != 0L && !HasWater(drawable))
						{
							int item = ((num < drawableDict.Hashes.Length && hashUse.GetValueOrDefault(drawableDict.Hashes[num]) <= 1) ? 1 : 0);
							int item2 = 0;
							if (cell.HasValue)
							{
								(int I, int J) valueOrDefault = cell.GetValueOrDefault();
								int item3 = valueOrDefault.I;
								int item4 = valueOrDefault.J;
								Vector3 vector = (drawable.BoundingBoxMin + drawable.BoundingBoxMax) * 0.5f;
								float num3 = -2150f + (float)(item3 - 2) * 1175f;
								float num4 = 3836f - (float)(item4 - 3) * 1388f;
								item2 = ((vector.X >= num3 && vector.X <= num3 + 1175f && vector.Y >= num4 - 1388f && vector.Y <= num4) ? 1 : 0);
							}
							(int, int, long) tuple = (item, item2, num2);
							if (tuple.CompareTo(other) > 0)
							{
								result = drawable;
								other = tuple;
							}
						}
						num++;
						continue;
					}
				}
			}
			return null;
		}
		return result;
	}

	private static void ForEachMergeTri(YddFile ydd, Action<MeshVertex, MeshVertex, MeshVertex> visit)
	{
		Drawable[] array = DictDrawables(ydd);
		for (int i = 0; i < array.Length; i++)
		{
			ForEachMergeTri(array[i], water: false, visit);
		}
	}

	private static void ForEachMergeTri(Drawable? dr, bool water, Action<MeshVertex, MeshVertex, MeshVertex> visit)
	{
		DrawableModel[] array = dr?.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		for (int i = 0; i < array.Length; i++)
		{
			DrawableGeometry[] array2 = array[i]?.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array2)
			{
				VertexData vd = drawableGeometry?.VertexData;
				ushort[] array3 = drawableGeometry?.IndexBuffer?.Indices;
				if (vd?.VertexBytes == null || array3 == null || !TryLayout(vd, out var po, out var co))
				{
					continue;
				}
				for (int k = 0; k + 2 < array3.Length; k += 3)
				{
					MeshVertex arg = P(array3[k]);
					MeshVertex arg2 = P(array3[k + 1]);
					MeshVertex arg3 = P(array3[k + 2]);
					if ((arg.Z + arg2.Z + arg3.Z) / 3f < -5f == water)
					{
						visit(arg, arg2, arg3);
					}
				}
				MeshVertex P(int v)
				{
					int num = v * vd.VertexStride + po;
					return new MeshVertex(BitConverter.ToSingle(vd.VertexBytes, num), BitConverter.ToSingle(vd.VertexBytes, num + 4), BitConverter.ToSingle(vd.VertexBytes, num + 8), TriColour(vd, co, v));
				}
			}
		}
	}

	private static bool HasWater(Drawable? dr)
	{
		bool any = false;
		ForEachMergeTri(dr, water: true, (MeshVertex _, MeshVertex _, MeshVertex _) =>
		{
			any = true;
		});
		return any;
	}

	private static List<MeshVertex> ClipToRect(List<MeshVertex> poly, float minX, float minY, float maxX, float maxY)
	{
		poly = Clip(poly, (MeshVertex v) => v.X - minX);
		if (poly.Count >= 3)
		{
			poly = Clip(poly, (MeshVertex v) => maxX - v.X);
		}
		if (poly.Count >= 3)
		{
			poly = Clip(poly, (MeshVertex v) => v.Y - minY);
		}
		if (poly.Count >= 3)
		{
			poly = Clip(poly, (MeshVertex v) => maxY - v.Y);
		}
		return poly;
		static List<MeshVertex> Clip(List<MeshVertex> src, Func<MeshVertex, float> d)
		{
			List<MeshVertex> list = new List<MeshVertex>(src.Count + 2);
			for (int i = 0; i < src.Count; i++)
			{
				MeshVertex meshVertex = src[i];
				MeshVertex meshVertex2 = src[(i + 1) % src.Count];
				float num = d(meshVertex);
				float num2 = d(meshVertex2);
				if (num >= 0f)
				{
					list.Add(meshVertex);
				}
				if (num >= 0f != num2 >= 0f)
				{
					list.Add(Lerp(meshVertex, meshVertex2, num / (num - num2)));
				}
			}
			return list;
		}
	}

	private static MeshVertex Lerp(MeshVertex p, MeshVertex q, float t)
	{
		return new MeshVertex(p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t, p.Z + (q.Z - p.Z) * t, Ch(24) | Ch(16) | Ch(8) | Ch(0));
		uint Ch(int sh)
		{
			return (uint)Math.Clamp(MathF.Round((float)((p.Rgba >> sh) & 0xFF) + ((float)((q.Rgba >> sh) & 0xFF) - (float)((p.Rgba >> sh) & 0xFF)) * t), 0f, 255f) << sh;
		}
	}

	private static void RebuildTile(YddFile ydd, Drawable template, List<MeshVertex> verts, List<int> tris)
	{
		DrawableDictionary drawableDict = ydd.DrawableDict;
		Drawable[] data_items = drawableDict.Drawables.data_items;
		DrawableModel drawableModel = template.DrawableModels.High.First((DrawableModel x) => x != null && x.Geometries?.Length > 0);
		DrawableGeometry tg = drawableModel.Geometries.First((DrawableGeometry x) => x?.VertexData?.Info != null);
		ushort[] shaderMapping = drawableModel.ShaderMapping;
		ushort sid = ((shaderMapping != null && shaderMapping.Length != 0) ? drawableModel.ShaderMapping[0] : tg.ShaderID);
		List<int> list = (from i in Enumerable.Range(0, tris.Count / 3)
			select i * 3).OrderBy(TriZ).ToList();
		List<DrawableGeometry> geoms = new List<DrawableGeometry>();
		Dictionary<int, ushort> vmap = new Dictionary<int, ushort>();
		List<MeshVertex> gv = new List<MeshVertex>();
		List<ushort> gi = new List<ushort>();
		foreach (int item in list)
		{
			if (gv.Count + 3 > 65000)
			{
				Flush();
			}
			gi.Add(V(tris[item]));
			gi.Add(V(tris[item + 1]));
			gi.Add(V(tris[item + 2]));
		}
		Flush();
		if (geoms.Count == 0)
		{
			return;
		}
		DrawableModel drawableModel2 = new DrawableModel
		{
			VFT = drawableModel.VFT,
			Unknown_4h = drawableModel.Unknown_4h,
			SkeletonBinding = drawableModel.SkeletonBinding,
			RenderMaskFlags = drawableModel.RenderMaskFlags
		};
		SetGeometries(drawableModel2, geoms, geoms.Select((DrawableGeometry _) => sid).ToList());
		List<(uint, Drawable)> list2 = new List<(uint, Drawable)>();
		for (int num = 0; num < data_items.Length && num < drawableDict.Hashes.Length; num++)
		{
			Drawable drawable = data_items[num];
			if (drawable == template || !HasWater(drawable))
			{
				continue;
			}
			bool other = false;
			ForEachMergeTri(drawable, water: false, (MeshVertex _, MeshVertex _, MeshVertex _) =>
			{
				other = true;
			});
			if (other)
			{
				List<MeshVertex> wv = new List<MeshVertex>();
				List<int> wt = new List<int>();
				ForEachMergeTri(drawable, water: true, (MeshVertex a, MeshVertex b, MeshVertex c) =>
				{
					wt.Add(wv.Count);
					wv.Add(a);
					wt.Add(wv.Count);
					wv.Add(b);
					wt.Add(wv.Count);
					wv.Add(c);
				});
				DrawableModel drawableModel3 = drawable.DrawableModels.High.First((DrawableModel x) => x != null && x.Geometries?.Length > 0);
				DrawableGeometry drawableGeometry = drawableModel3.Geometries.First((DrawableGeometry x) => x?.VertexData?.Info != null);
				ushort[] shaderMapping2 = drawableModel3.ShaderMapping;
				ushort wsid = ((shaderMapping2 != null && shaderMapping2.Length != 0) ? drawableModel3.ShaderMapping[0] : drawableGeometry.ShaderID);
				List<DrawableGeometry> list3 = new List<DrawableGeometry>();
				for (int num2 = 0; num2 < wt.Count; num2 += 64998)
				{
					int count = Math.Min(64998, wt.Count - num2);
					list3.Add(MakeMeshGeometry(drawableGeometry, wv.GetRange(num2, count), (from x in Enumerable.Range(0, count)
						select (ushort)x).ToList()));
				}
				DrawableModel drawableModel4 = new DrawableModel
				{
					VFT = drawableModel3.VFT,
					Unknown_4h = drawableModel3.Unknown_4h,
					SkeletonBinding = drawableModel3.SkeletonBinding,
					RenderMaskFlags = drawableModel3.RenderMaskFlags
				};
				SetGeometries(drawableModel4, list3, list3.Select((DrawableGeometry _) => wsid).ToList());
				drawable.DrawableModels.High = new DrawableModel[1] { drawableModel4 };
				FinishDrawable(drawable, resetBounds: true);
			}
			list2.Add((drawableDict.Hashes[num], drawable));
		}
		template.DrawableModels.High = new DrawableModel[1] { drawableModel2 };
		FinishDrawable(template, resetBounds: true);
		list2.Add((drawableDict.Hashes[Array.IndexOf(data_items, template)], template));
		list2.Sort(((uint Hash, Drawable Dr) x, (uint Hash, Drawable Dr) y) => x.Hash.CompareTo(y.Hash));
		drawableDict.Hashes = list2.Select(((uint Hash, Drawable Dr) e) => e.Hash).ToArray();
		drawableDict.Drawables.data_items = list2.Select(((uint Hash, Drawable Dr) e) => e.Dr).ToArray();
		void Flush()
		{
			if (gi.Count != 0)
			{
				geoms.Add(MakeMeshGeometry(tg, gv, gi));
				vmap.Clear();
				gv.Clear();
				gi.Clear();
			}
		}
		float TriZ(int t)
		{
			return (verts[tris[t]].Z + verts[tris[t + 1]].Z + verts[tris[t + 2]].Z) / 3f;
		}
		ushort V(int src)
		{
			if (!vmap.TryGetValue(src, out var value))
			{
				value = (ushort)gv.Count;
				vmap[src] = value;
				gv.Add(verts[src]);
			}
			return value;
		}
	}

	private static Drawable? LastDrawable(YddFile ydd)
	{
		Drawable[] array = DictDrawables(ydd);
		for (int num = array.Length - 1; num >= 0; num--)
		{
			DrawableGeometry drawableGeometry = (array[num]?.DrawableModels?.High?.FirstOrDefault((DrawableModel x) => x != null && x.Geometries?.Length > 0))?.Geometries?.FirstOrDefault((DrawableGeometry x) => x?.VertexData?.Info != null);
			if (drawableGeometry != null && TryLayout(drawableGeometry.VertexData, out var _, out var _) && !HasWater(array[num]))
			{
				return array[num];
			}
		}
		return null;
	}

	private static long AppendMeshSorted(YddFile ydd, List<MeshVertex> verts, List<int> tris)
	{
		if (tris.Count < 3)
		{
			return 0L;
		}
		Drawable drawable = LastDrawable(ydd);
		if (drawable == null)
		{
			return 0L;
		}
		DrawableModel drawableModel = drawable.DrawableModels.High.First((DrawableModel x) => x != null && x.Geometries?.Length > 0);
		DrawableGeometry tg = drawableModel.Geometries.First((DrawableGeometry x) => x?.VertexData?.Info != null);
		ushort[] shaderMapping = drawableModel.ShaderMapping;
		ushort sid = ((shaderMapping != null && shaderMapping.Length != 0) ? drawableModel.ShaderMapping[0] : tg.ShaderID);
		List<int> list = (from i in Enumerable.Range(0, tris.Count / 3)
			select i * 3).OrderBy(TriZ).ToList();
		long added = 0L;
		List<DrawableGeometry> geoms = new List<DrawableGeometry>();
		Dictionary<int, ushort> vmap = new Dictionary<int, ushort>();
		List<MeshVertex> gv = new List<MeshVertex>();
		List<ushort> idx = new List<ushort>();
		foreach (int item in list)
		{
			if (gv.Count + 3 > 65000)
			{
				Flush();
			}
			idx.Add(V(tris[item]));
			idx.Add(V(tris[item + 1]));
			idx.Add(V(tris[item + 2]));
		}
		Flush();
		DrawableModel drawableModel2 = new DrawableModel
		{
			VFT = drawableModel.VFT,
			Unknown_4h = drawableModel.Unknown_4h,
			SkeletonBinding = drawableModel.SkeletonBinding,
			RenderMaskFlags = drawableModel.RenderMaskFlags
		};
		SetGeometries(drawableModel2, geoms, geoms.Select((DrawableGeometry _) => sid).ToList());
		drawable.DrawableModels.High = drawable.DrawableModels.High.Append(drawableModel2).ToArray();
		FinishDrawable(drawable, resetBounds: false);
		return added;
		void Flush()
		{
			if (idx.Count != 0)
			{
				geoms.Add(MakeMeshGeometry(tg, gv, idx));
				added += idx.Count / 3;
				vmap.Clear();
				gv.Clear();
				idx.Clear();
			}
		}
		float TriZ(int t)
		{
			return Math.Min(verts[tris[t]].Z, Math.Min(verts[tris[t + 1]].Z, verts[tris[t + 2]].Z));
		}
		ushort V(int src)
		{
			if (!vmap.TryGetValue(src, out var value))
			{
				value = (ushort)gv.Count;
				vmap[src] = value;
				gv.Add(verts[src]);
			}
			return value;
		}
	}

	private static DrawableGeometry MakeMeshGeometry(DrawableGeometry template, List<MeshVertex> verts, List<ushort> idx)
	{
		VertexData vertexData = template.VertexData;
		TryLayout(vertexData, out var posOff, out var colOff);
		int vertexStride = vertexData.VertexStride;
		byte[] array = new byte[verts.Count * vertexStride];
		Vector3 vector = new Vector3(float.MaxValue);
		Vector3 vector2 = new Vector3(float.MinValue);
		for (int i = 0; i < verts.Count; i++)
		{
			MeshVertex meshVertex = verts[i];
			int num = i * vertexStride;
			BitConverter.TryWriteBytes(array.AsSpan(num + posOff), meshVertex.X);
			BitConverter.TryWriteBytes(array.AsSpan(num + posOff + 4), meshVertex.Y);
			BitConverter.TryWriteBytes(array.AsSpan(num + posOff + 8), meshVertex.Z);
			array[num + colOff] = (byte)(meshVertex.Rgba >> 24);
			array[num + colOff + 1] = (byte)(meshVertex.Rgba >> 16);
			array[num + colOff + 2] = (byte)(meshVertex.Rgba >> 8);
			array[num + colOff + 3] = (byte)meshVertex.Rgba;
			Vector3 right = new Vector3(meshVertex.X, meshVertex.Y, meshVertex.Z);
			vector = Vector3.Min(vector, right);
			vector2 = Vector3.Max(vector2, right);
		}
		VertexDeclaration info = new VertexDeclaration
		{
			Flags = vertexData.Info.Flags,
			Stride = vertexData.Info.Stride,
			Unknown_6h = vertexData.Info.Unknown_6h,
			Count = vertexData.Info.Count,
			Types = vertexData.Info.Types
		};
		VertexData vertexData2 = new VertexData
		{
			VertexStride = vertexStride,
			VertexCount = verts.Count,
			Info = info,
			VertexType = vertexData.VertexType,
			VertexBytes = array
		};
		VertexBuffer vertexBuffer = template.VertexBuffer;
		return new DrawableGeometry
		{
			VertexBuffer = new VertexBuffer
			{
				VertexStride = (ushort)vertexStride,
				Flags = (vertexBuffer?.Flags ?? 0),
				Info = info,
				Data1 = vertexData2,
				Data2 = ((vertexBuffer?.Data2 != null) ? vertexData2 : null)
			},
			IndexBuffer = NewIndexBuffer(idx.ToArray()),
			VertexData = vertexData2,
			AABB = new AABB_s
			{
				Min = new Vector4(vector, template.AABB.Min.W),
				Max = new Vector4(vector2, template.AABB.Max.W)
			}
		};
	}

	private static byte[] RecolourRasterTile(byte[] ytdBytes, RasterTransfer transfer, bool sea, uint? seaFill, string name, List<string> warnings)
	{
		if (transfer.IsIdentity && !sea)
		{
			return ytdBytes;
		}
		try
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(ytdBytes);
			Texture[] obj = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
			int num = 0;
			int num2 = 0;
			int num3 = 0;
			if (seaFill.HasValue)
			{
				uint valueOrDefault = seaFill.GetValueOrDefault();
				num = (int)(valueOrDefault >> 24);
				num2 = (int)((valueOrDefault >> 16) & 0xFF);
				num3 = (int)((valueOrDefault >> 8) & 0xFF);
			}
			Texture[] array = obj;
			foreach (Texture texture in array)
			{
				byte[] pixels = DDSIO.GetPixels(texture, 0);
				int width = texture.Width;
				int height = texture.Height;
				if (pixels == null || pixels.Length < (long)width * (long)height * 4)
				{
					throw new InvalidDataException(Loc.T("mapCreator.err.textureDecode"));
				}
				for (int j = 0; j < width * height * 4; j += 4)
				{
					int num4 = pixels[j + 2];
					int num5 = pixels[j + 1];
					int num6 = pixels[j];
					int num7 = pixels[j + 3];
					int num8 = transfer.Map((num4 << 16) | (num5 << 8) | num6);
					int num9 = (num8 >> 16) & 0xFF;
					int num10 = (num8 >> 8) & 0xFF;
					int num11 = num8 & 0xFF;
					if (sea)
					{
						double num12 = Math.Min(1.0, (double)num7 / 16.0);
						if (seaFill.HasValue)
						{
							num9 = (int)Math.Round((double)num + (double)(num9 - num) * num12);
							num10 = (int)Math.Round((double)num2 + (double)(num10 - num2) * num12);
							num11 = (int)Math.Round((double)num3 + (double)(num11 - num3) * num12);
							num7 = 255;
						}
						else
						{
							num7 = (int)Math.Round(255.0 * num12);
						}
					}
					pixels[j + 2] = (byte)num9;
					pixels[j + 1] = (byte)num10;
					pixels[j] = (byte)num11;
					pixels[j + 3] = (byte)num7;
				}
				EncodeInto(texture, pixels, width, height);
			}
			return ytdFile.Save();
		}
		catch (Exception ex)
		{
			warnings.Add(Loc.T("mapCreator.warn.rasterNotRecoloured", ("name", name), ("message", ex.Message)));
			return ytdBytes;
		}
	}

	private static byte[] ClearRasterTile(byte[] ytdBytes, string name, List<string> warnings)
	{
		try
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(ytdBytes);
			Texture[] array = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
			foreach (Texture obj in array)
			{
				int width = obj.Width;
				int height = obj.Height;
				EncodeInto(obj, new byte[width * height * 4], width, height);
			}
			return ytdFile.Save();
		}
		catch (Exception ex)
		{
			warnings.Add(Loc.T("mapCreator.warn.rasterNotRecoloured", ("name", name), ("message", ex.Message)));
			return ytdBytes;
		}
	}

	private static void EncodeInto(Texture tex, byte[] bgra, int w, int h)
	{
		using MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(bgra, new PixelReadSettings((uint)w, (uint)h, StorageType.Char, PixelMapping.BGRA));
		magickImage.Settings.SetDefine(MagickFormat.Dds, "compression", (tex.Format == TextureFormat.D3DFMT_DXT1) ? "dxt1" : "dxt5");
		magickImage.Settings.SetDefine(MagickFormat.Dds, "mipmaps", Math.Max(0, tex.Levels - 1).ToString());
		magickImage.Format = MagickFormat.Dds;
		Texture texture = DDSIO.GetTexture(magickImage.ToByteArray());
		byte[] array = texture?.Data?.FullData;
		if (array == null || array.Length <= 0)
		{
			throw new InvalidDataException(Loc.T("mapCreator.err.textureEncode"));
		}
		tex.Width = texture.Width;
		tex.Height = texture.Height;
		tex.Depth = texture.Depth;
		tex.Stride = texture.Stride;
		tex.Format = texture.Format;
		tex.Levels = texture.Levels;
		tex.Data = texture.Data;
	}

	public static byte[] EnsurePauseVectorYmt(byte[] ymt, List<string>? warnings = null)
	{
		try
		{
			PsoFile psoFile = new PsoFile();
			psoFile.Load(ymt);
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(PsoXml.GetXml(psoFile));
			if (!(xmlDocument.SelectSingleNode("//Camera/fBitmapRequiredZoom") is XmlElement xmlElement))
			{
				warnings?.Add(Loc.T("mapCreator.warn.ymtNoField"));
				return ymt;
			}
			if (float.TryParse(xmlElement.GetAttribute("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && result >= 800000f)
			{
				return ymt;
			}
			string s = (xmlDocument.SelectSingleNode("//Camera/fPauseMenuTilt") as XmlElement)?.GetAttribute("value");
			string s2 = (xmlDocument.SelectSingleNode("//Camera/fExteriorFootZoom") as XmlElement)?.GetAttribute("value");
			if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var result2) && float.TryParse(s2, NumberStyles.Float, CultureInfo.InvariantCulture, out var result3))
			{
				byte[] needle = BeFloats(result2, result, result3);
				int num = IndexOf(ymt, needle, 0);
				if (num >= 0 && IndexOf(ymt, needle, num + 1) < 0)
				{
					byte[] array = (byte[])ymt.Clone();
					BeFloats(800000f).CopyTo(array, num + 4);
					return array;
				}
			}
			xmlElement.SetAttribute("value", 800000f.ToString(CultureInfo.InvariantCulture));
			byte[] array2 = XmlPso.GetPso(xmlDocument).Save();
			PsoFile psoFile2 = new PsoFile();
			psoFile2.Load(array2);
			if (!PsoXml.GetXml(psoFile2).Contains("fBitmapRequiredZoom value=\"800000\"", StringComparison.Ordinal))
			{
				throw new InvalidDataException(Loc.T("mapCreator.err.ymtFieldUnreadable"));
			}
			return array2;
		}
		catch (Exception ex)
		{
			warnings?.Add(Loc.T("mapCreator.warn.ymtNotRebuilt", ("message", ex.Message)));
			return ymt;
		}
	}

	internal static byte[] EnsureNoPausedVectorSea(byte[] ymt, out bool ok)
	{
		ok = false;
		try
		{
			PsoFile psoFile = new PsoFile();
			psoFile.Load(ymt);
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(PsoXml.GetXml(psoFile));
			if (!(xmlDocument.SelectSingleNode("//bDrawVectorSeaPaused") is XmlElement xmlElement))
			{
				return ymt;
			}
			if (!string.Equals(xmlElement.GetAttribute("value"), "true", StringComparison.OrdinalIgnoreCase))
			{
				ok = true;
				return ymt;
			}
			xmlElement.SetAttribute("value", "false");
			byte[] array = XmlPso.GetPso(xmlDocument).Save();
			PsoFile psoFile2 = new PsoFile();
			psoFile2.Load(array);
			if (!PsoXml.GetXml(psoFile2).Contains("bDrawVectorSeaPaused value=\"false\"", StringComparison.Ordinal))
			{
				return ymt;
			}
			Log("minimap.ymt: bDrawVectorSeaPaused выключен - пауза не рисует векторное море");
			ok = true;
			return array;
		}
		catch (Exception ex)
		{
			Log("minimap.ymt: флаг векторного моря паузы не прочитан: " + ex.Message);
			return ymt;
		}
	}

	public static byte[] EnsureVectorZoom(byte[] meta)
	{
		XDocument xDocument = XDocument.Parse(Encoding.UTF8.GetString(meta).TrimStart('\ufeff').Replace("\0", ""), LoadOptions.PreserveWhitespace);
		List<XElement> list = xDocument.Root?.Element("zoomLevels")?.Elements("Item").ToList();
		if (list == null || list.Count < 2)
		{
			return meta;
		}
		bool flag = false;
		(string, string)[] array = new (string, string)[2]
		{
			("1.0", "0.9"),
			("1.1", "0.5")
		};
		for (int i = 0; i < 2; i++)
		{
			XElement xElement = list[i].Element("vTiles");
			if (xElement == null || !float.TryParse(xElement.Attribute("x")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || !(result > 0f))
			{
				list[i].Element("fZoomScale")?.SetAttributeValue("value", array[i].Item1);
				list[i].Element("fZoomSpeed")?.SetAttributeValue("value", array[i].Item2);
				xElement?.SetAttributeValue("x", "44.0");
				xElement?.SetAttributeValue("y", "44.0");
				flag = true;
			}
		}
		if (!flag)
		{
			return meta;
		}
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
		stringBuilder.Append(xDocument.Root.ToString(SaveOptions.DisableFormatting));
		return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(stringBuilder.ToString());
	}

	private static uint Pack(byte r, byte g, byte b, byte a)
	{
		return (uint)((r << 24) | (g << 16) | (b << 8) | a);
	}

	private static byte[] BeFloats(params float[] values)
	{
		byte[] array = new byte[values.Length * 4];
		for (int i = 0; i < values.Length; i++)
		{
			BinaryPrimitives.WriteSingleBigEndian(array.AsSpan(i * 4), values[i]);
		}
		return array;
	}

	private static int IndexOf(byte[] hay, byte[] needle, int from)
	{
		if (from < hay.Length)
		{
			int num = hay.AsSpan(from).IndexOf(needle);
			if (num < 0)
			{
				return -1;
			}
			return num + from;
		}
		return -1;
	}

	private static byte[] ExportRaw(IArchiveFile f)
	{
		using MemoryStream memoryStream = new MemoryStream();
		f.Export(memoryStream);
		return memoryStream.ToArray();
	}

	private static IArchiveFile? FindFile(IArchiveDirectory root, string path)
	{
		string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		return archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
	}

	public static void WritePackage(string outDir, List<(string Target, byte[] Bytes)> files)
	{
		if (Directory.Exists(outDir))
		{
			Directory.Delete(outDir, recursive: true);
		}
		Directory.CreateDirectory(outDir);
		List<object> list = new List<object>();
		foreach (var file in files)
		{
			string item = file.Target;
			byte[] item2 = file.Bytes;
			string text = "files/" + item;
			string path = Path.Combine(outDir, text.Replace('/', Path.DirectorySeparatorChar));
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllBytes(path, item2);
			list.Add(new
			{
				sourceRel = text,
				targetPath = item,
				sizeBytes = (long)item2.Length,
				sha256 = Convert.ToHexString(SHA256.HashData(item2))
			});
		}
		File.WriteAllText(Path.Combine(outDir, "manifest.json"), JsonSerializer.Serialize(new
		{
			entries = list
		}, new JsonSerializerOptions
		{
			WriteIndented = true
		}), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
	}
}
