using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services;

public static class VectorMapGuard
{
	public sealed record Report(int DroppedPhotos, int DroppedStrokes, int DroppedColours, int DroppedErase)
	{
		public bool Any => DroppedPhotos + DroppedStrokes + DroppedColours + DroppedErase > 0;

		public override string ToString()
		{
			return $"картинок отброшено {DroppedPhotos}, фигур {DroppedStrokes}, цветов {DroppedColours}, подписей {DroppedErase}";
		}
	}

	public const float WorldEdge = 16000f;

	public const int MaxPhotos = 64;

	public const int MaxPhotoBytes = 16777216;

	public const float MaxWidth = 20000f;

	public const int MaxStrokes = 60000;

	public const long MaxPointFloats = 8000000L;

	public const int MaxColours = 4096;

	public const int MaxErase = 4000;

	public const int MaxHullFloats = 512;

	public static readonly IReadOnlyList<string> Layers = new string[5] { "land", "buildings", "roads", "zones", "labels" };

	private static bool Coord(float v)
	{
		if (float.IsFinite(v))
		{
			return Math.Abs(v) <= 16000f;
		}
		return false;
	}

	public static IReadOnlyDictionary<uint, uint> Colours(IReadOnlyDictionary<uint, uint> map, out int dropped)
	{
		dropped = Math.Max(0, map.Count - 4096);
		if (dropped != 0)
		{
			return map.Take(4096).ToDictionary((KeyValuePair<uint, uint> kv) => kv.Key, (KeyValuePair<uint, uint> kv) => kv.Value);
		}
		return map;
	}

	public static bool PhotoOk(VectorMapCreator.MapPhoto p)
	{
		byte[] image = p.Image;
		if (image != null)
		{
			int num = image.Length;
			if (num > 0 && num <= 16777216 && Coord(p.CenterX) && Coord(p.CenterY) && float.IsFinite(p.Width) && p.Width > 0f && p.Width <= 20000f && float.IsFinite(p.RotationDeg))
			{
				if (p.Z.HasValue)
				{
					return float.IsFinite(p.Z.Value);
				}
				return true;
			}
		}
		return false;
	}

	public static bool StrokeOk(VectorMapCreator.MapStroke s)
	{
		if (s.Points == null || s.Points.Count < 2 || s.Points.Count % 2 != 0)
		{
			return false;
		}
		if (s.Triangles && s.Points.Count % 6 != 0)
		{
			return false;
		}
		if (!float.IsFinite(s.Width) || s.Width < 0f || s.Width > 20000f)
		{
			return false;
		}
		if (!float.IsFinite(s.Alpha) || s.Alpha < 0f || s.Alpha > 1f)
		{
			return false;
		}
		float? z = s.Z;
		if (z.HasValue)
		{
			float valueOrDefault = z.GetValueOrDefault();
			if (!float.IsFinite(valueOrDefault))
			{
				return false;
			}
		}
		for (int i = 0; i < s.Points.Count; i++)
		{
			if (!Coord(s.Points[i]))
			{
				return false;
			}
		}
		return true;
	}

	public static bool EraseOk(VectorMapCreator.LabelErase e)
	{
		if (float.IsFinite(e.Z0) && float.IsFinite(e.Z1))
		{
			IReadOnlyList<float[]> hulls = e.Hulls;
			if (hulls != null && hulls.Count > 0)
			{
				return e.Hulls.All((float[] h) =>
				{
					if (h != null)
					{
						int num = h.Length;
						if (num >= 6 && num <= 512 && h.Length % 2 == 0)
						{
							return h.All(Coord);
						}
					}
					return false;
				});
			}
		}
		return false;
	}

	public static IReadOnlyList<string>? LayerOrder(IReadOnlyList<string>? order)
	{
		if (order == null)
		{
			return null;
		}
		List<string> list = order.Select((string s) => (s ?? "").Trim().ToLowerInvariant()).ToList();
		if (list.Count != Layers.Count || list.Distinct().Count() != Layers.Count || !list.All(((IEnumerable<string>)Layers).Contains<string>))
		{
			return null;
		}
		return list;
	}

	public static VectorMapCreator.BuildOptions Sanitize(VectorMapCreator.BuildOptions opt, out Report report)
	{
		List<VectorMapCreator.MapPhoto> list = opt.Photos?.Where(PhotoOk).Take(64).ToList();
		List<VectorMapCreator.MapStroke> list2 = new List<VectorMapCreator.MapStroke>();
		long num = 0L;
		foreach (VectorMapCreator.MapStroke item in opt.Strokes ?? Array.Empty<VectorMapCreator.MapStroke>())
		{
			if (list2.Count < 60000 && StrokeOk(item) && num + item.Points.Count <= 8000000)
			{
				num += item.Points.Count;
				list2.Add(item);
			}
		}
		List<VectorMapCreator.LabelErase> list3 = opt.LabelErase?.Where(EraseOk).Take(4000).ToList();
		VectorMapCreator.ReliefOptions relief = opt.Relief;
		VectorMapCreator.ReliefOptions relief2 = (((object)relief != null && float.IsFinite(relief.Opacity)) ? relief with
		{
			Opacity = Math.Clamp(relief.Opacity, 0f, 1f)
		} : null);
		report = new Report((opt.Photos?.Count ?? 0) - (list?.Count ?? 0), (opt.Strokes?.Count ?? 0) - list2.Count, 0, (opt.LabelErase?.Count ?? 0) - (list3?.Count ?? 0));
		return opt with
		{
			Photos = list,
			Strokes = ((opt.Strokes == null) ? null : list2),
			Relief = relief2,
			LayerOrder = LayerOrder(opt.LayerOrder),
			LabelErase = list3
		};
	}
}
