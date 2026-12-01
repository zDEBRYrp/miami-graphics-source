using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using CodeWalker.GameFiles;
using ImageMagick;
using MiamiGraphics.Core.Services.Climbs;
using MiamiGraphics.Core.Services.Mapping;

namespace MiamiGraphics.Core.Services.Water;

public static class WaterPreview
{
	public sealed record Spot(string Id, string Label, string LabelEn, WaterBody Body, float[] Center, float Reach, float[] Eye, float[] Look);

	public sealed record QuadInfo(float MinX, float MaxX, float MinY, float MaxY, float Z, int Alpha, WaterBody Body);

	public sealed record FogPatch(byte[] Png, double X0, double Y0, double X1, double Y1);

	public static readonly Spot[] Spots = new Spot[3]
	{
		new Spot("sea", "Пирс Дель Перро", "Del Perro Pier", WaterBody.Sea, new float[3] { -1700f, -1180f, 4f }, 130f, new float[3] { -1615f, -1090f, 17f }, new float[3] { -1630f, -1288f, -11f }),
		new Spot("lake", "Плотина Лэнд-Экт", "Land Act Dam", WaterBody.Lakes, new float[3] { 1800f, 60f, 165f }, 130f, new float[3] { 1700f, 10f, 178f }, new float[3] { 1880f, 120f, 160f }),
		new Spot("swamp", "Болото Занкудо", "Zancudo Swamp", WaterBody.Swamp, new float[3] { -2150f, 2560f, 2f }, 130f, new float[3] { -2040f, 2470f, 12f }, new float[3] { -2230f, 2640f, 0f })
	};

	public static ClimbPlace Place(string gtaRoot, string spotId, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		Spot spot = Spots.FirstOrDefault((Spot s) => s.Id == spotId) ?? throw new ArgumentException("unknown spot: " + spotId);
		string text = "water_" + spot.Id;
		Vector3 vector = new Vector3(spot.Center[0], spot.Center[1], spot.Center[2]);
		string path = Path.Combine(ScheduleScenes.CustomDir, text + ".json");
		try
		{
			if (File.Exists(path))
			{
				ClimbPlace climbPlace = ClimbPlaces.Load(path).FirstOrDefault();
				if (climbPlace != null && Vector3.Distance(new Vector3(climbPlace.Center[0], climbPlace.Center[1], climbPlace.Center[2]), vector) < 0.5f && MathF.Abs(climbPlace.Radius - spot.Reach) < 0.5f && climbPlace.Eye.Length == 3 && MathF.Abs(climbPlace.Eye[0] - spot.Eye[0]) < 0.5f && MathF.Abs(climbPlace.Eye[1] - spot.Eye[1]) < 0.5f)
				{
					climbPlace.Look = spot.Look;
					return climbPlace;
				}
			}
		}
		catch
		{
		}
		(VanillaGameIndex, MappingBaseBuilder.ArchetypeIndex) tuple = ScheduleScenes.Index(gtaRoot, log);
		VanillaGameIndex item = tuple.Item1;
		MappingBaseBuilder.ArchetypeIndex item2 = tuple.Item2;
		ClimbPlace climbPlace2 = ScheduleScenes.DescribeAround(item, item2, text, text, spot.Label, vector, spot.Reach, new Vector3(spot.Eye[0], spot.Eye[1], spot.Eye[2]), new Vector3(spot.Look[0], spot.Look[1], spot.Look[2]), null, log);
		climbPlace2.LabelEn = spot.LabelEn;
		try
		{
			ClimbPlaces.Save(path, new ClimbPlace[1] { climbPlace2 });
		}
		catch (Exception ex)
		{
			log("water: описание места не сохранено: " + ex.Message);
		}
		return climbPlace2;
	}

	public static List<QuadInfo> QuadsNear(WaterQuadsFile.Parsed quads, float[] center, float reach)
	{
		float r = reach * 3f;
		return (from q in quads.Water
			where !q.Invisible && q.MaxX >= center[0] - r && q.MinX <= center[0] + r && q.MaxY >= center[1] - r && q.MinY <= center[1] + r
			select new QuadInfo(q.MinX, q.MaxX, q.MinY, q.MaxY, q.Z, (int)Math.Round(q.Alpha.Average()), WaterQuadsFile.BodyOf(q))).ToList();
	}

	public static FogPatch? Patch(byte[] baseTiles, WaterTuneFile.Tune tune, float[] center, double half = 512.0, int size = 256)
	{
		byte[] array = WaterFogPaint.Patch(baseTiles, tune, center[0], center[1], half, size);
		if (array != null)
		{
			return new FogPatch(Png(array, size, size), (double)center[0] - half, (double)center[1] - half, (double)center[0] + half, (double)center[1] + half);
		}
		return null;
	}

	public static byte[]? TexturePng(byte[] graphicsYtd, string name, int max = 512)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(graphicsYtd);
		Texture texture = WaterFogPaint.Find(ytdFile, name);
		if (texture != null)
		{
			(byte[], int, int)? tuple = WaterFogPaint.Decode(texture);
			if (tuple.HasValue)
			{
				(byte[], int, int) valueOrDefault = tuple.GetValueOrDefault();
				int num = valueOrDefault.Item2;
				int num2 = valueOrDefault.Item3;
				var (array, _, _) = valueOrDefault;
				while (num > max || num2 > max)
				{
					array = WaterFogPaint.Half(array, num, num2);
					num = Math.Max(1, num >> 1);
					num2 = Math.Max(1, num2 >> 1);
				}
				return Png(array, num, num2);
			}
		}
		return null;
	}

	public static byte[] Png(byte[] rgba, int w, int h)
	{
		using MagickImage magickImage = new MagickImage(rgba, new PixelReadSettings((uint)w, (uint)h, StorageType.Char, PixelMapping.RGBA));
		magickImage.Format = MagickFormat.Png;
		return magickImage.ToByteArray();
	}

	public static string DataUrl(byte[] png)
	{
		return "data:image/png;base64," + Convert.ToBase64String(png);
	}
}
