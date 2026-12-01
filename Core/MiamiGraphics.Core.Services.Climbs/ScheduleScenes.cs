using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MiamiGraphics.Core.Services.Mapping;

namespace MiamiGraphics.Core.Services.Climbs;

public static class ScheduleScenes
{
	public sealed record TcSpot(string Id, string Label, string LabelEn, float[] Center, float Reach, float[] Eye, float[] Look);

	public const float Reach = 55f;

	private static readonly object IndexGate = new object();

	private static (string Key, VanillaGameIndex Vi, MappingBaseBuilder.ArchetypeIndex Ai)? _index;

	public static readonly TcSpot[] TimecycleSpots = new TcSpot[2]
	{
		new TcSpot("legion", "Площадь Легиона", "Legion Square", new float[3] { 195f, -935f, 30f }, 110f, new float[3] { 150f, -1010f, 36f }, new float[3] { 225f, -870f, 52f }),
		new TcSpot("vinewood", "Бульвар Вайнвуд", "Vinewood Boulevard", new float[3] { 300f, 185f, 104f }, 110f, new float[3] { 220f, 150f, 109f }, new float[3] { 360f, 215f, 118f })
	};

	internal static string CustomDir => Path.Combine(ClimbPlaces.Schedule.CacheRoot, "..", "custom");

	private static float[] F3(Vector3 v)
	{
		return new float[3]
		{
			MathF.Round(v.X, 2),
			MathF.Round(v.Y, 2),
			MathF.Round(v.Z, 2)
		};
	}

	public static ClimbPlace Describe(VanillaGameIndex vi, MappingBaseBuilder.ArchetypeIndex ai, string id, string label, SchedulePlace p, Action<string>? log = null)
	{
		Vector3 vector = new Vector3(p.X, p.Y, p.Z);
		float[] rot = p.Rot;
		float[] array = ((rot != null && rot.Length == 4) ? p.Rot : new float[4] { 0f, 0f, 0f, 1f });
		Quaternion rotation = Quaternion.Inverse(new Quaternion(array[0], array[1], array[2], array[3]));
		Vector3 vector2 = Vector3.Transform(new Vector3(0f, -1f, 0f), rotation);
		Vector3 value = new Vector3(vector2.X, vector2.Y, 0f);
		value = ((value.LengthSquared() > 0.0001f) ? Vector3.Normalize(value) : new Vector3(0f, -1f, 0f));
		float num = p.Scale * 0.6963f;
		Vector3 eye = vector + value * (num * 2.2f) + new Vector3(0f, 0f, num * 0.25f);
		return DescribeAround(vi, ai, "sched_" + id, id, label, vector, 55f, eye, vector, "mg_schedule", log);
	}

	public static ClimbPlace DescribeAround(VanillaGameIndex vi, MappingBaseBuilder.ArchetypeIndex ai, string locId, string id, string label, Vector3 center, float reach, Vector3 eye, Vector3 look, string? dropModel, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		MappingLocation loc = new MappingLocation
		{
			Id = locId,
			View = "world",
			Sites = new MappingSite[1]
			{
				new MappingSite
				{
					Id = id,
					Center = center,
					Radius = reach,
					EditRadius = reach
				}
			}
		};
		string text = Path.Combine(Path.GetTempPath(), "mgsched", Guid.NewGuid().ToString("N").Substring(0, 8));
		Directory.CreateDirectory(text);
		try
		{
			MappingBaseBuilder.Build(loc, vi, ai, text, log);
			string text2 = Path.Combine(text, "files");
			List<string> files = (from f in Directory.EnumerateFiles(text2).Select(Path.GetFileName).OfType<string>()
				where !f.Equals("entities.json", StringComparison.OrdinalIgnoreCase) && !f.Equals("gtxd.meta", StringComparison.OrdinalIgnoreCase) && !f.Equals("core_shared.ytd", StringComparison.OrdinalIgnoreCase) && (dropModel == null || !Path.GetFileNameWithoutExtension(f).Equals(dropModel, StringComparison.OrdinalIgnoreCase))
				select f).OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase).ToList();
			JsonNode jsonNode = JsonNode.Parse(File.ReadAllBytes(Path.Combine(text2, "entities.json")));
			if (dropModel != null && jsonNode["entities"] is JsonArray jsonArray)
			{
				foreach (JsonNode item in jsonArray.ToList())
				{
					if (string.Equals((string?)item?["a"], dropModel, StringComparison.OrdinalIgnoreCase))
					{
						jsonArray.Remove(item);
					}
				}
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(jsonNode.ToJsonString());
			return new ClimbPlace
			{
				Id = id,
				Label = label,
				LabelEn = label,
				Center = F3(center),
				Radius = reach,
				Eye = F3(eye),
				Look = F3(look),
				Files = files,
				Entities = jsonDocument.RootElement.Clone(),
				Gtxd = File.ReadAllText(Path.Combine(text2, "gtxd.meta"))
			};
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

	internal static (VanillaGameIndex, MappingBaseBuilder.ArchetypeIndex) Index(string gtaRoot, Action<string> log)
	{
		string text = Path.Combine(gtaRoot, "update", "update.rpf");
		string text2 = gtaRoot + "|" + (File.Exists(text) ? (File.GetLastWriteTimeUtc(text).Ticks + ":" + new FileInfo(text).Length) : "-");
		lock (IndexGate)
		{
			(string, VanillaGameIndex, MappingBaseBuilder.ArchetypeIndex)? index = _index;
			if (index.HasValue)
			{
				(string, VanillaGameIndex, MappingBaseBuilder.ArchetypeIndex) valueOrDefault = index.GetValueOrDefault();
				if (valueOrDefault.Item1 == text2)
				{
					return (valueOrDefault.Item2, valueOrDefault.Item3);
				}
			}
			VanillaGameIndex vanillaGameIndex = VanillaGameIndex.Build(gtaRoot, null, log);
			MappingBaseBuilder.ArchetypeIndex archetypeIndex = MappingBaseBuilder.ArchetypeIndex.Build(vanillaGameIndex, log);
			_index = (text2, vanillaGameIndex, archetypeIndex);
			return (vanillaGameIndex, archetypeIndex);
		}
	}

	public static ClimbPlace Custom(string gtaRoot, string id, SchedulePlace p, Action<string>? log = null)
	{
		if (string.IsNullOrEmpty(id) || id.Length > 40 || id.Any((char c) => !char.IsAsciiLetterOrDigit(c) && c != '_'))
		{
			throw new ArgumentException("bad place id");
		}
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		string path = Path.Combine(CustomDir, id + ".json");
		try
		{
			if (File.Exists(path))
			{
				ClimbPlace climbPlace = ClimbPlaces.Load(path).FirstOrDefault();
				if (climbPlace != null && Vector2.Distance(new Vector2(climbPlace.Center[0], climbPlace.Center[1]), new Vector2(p.X, p.Y)) < 0.5f && MathF.Abs(climbPlace.Center[2] - p.Z) < 0.5f)
				{
					return climbPlace;
				}
			}
		}
		catch
		{
		}
		(VanillaGameIndex, MappingBaseBuilder.ArchetypeIndex) tuple = Index(gtaRoot, log);
		VanillaGameIndex item = tuple.Item1;
		MappingBaseBuilder.ArchetypeIndex item2 = tuple.Item2;
		ClimbPlace climbPlace2 = Describe(item, item2, id, p.Name ?? id, p, log);
		try
		{
			ClimbPlaces.Save(path, new ClimbPlace[1] { climbPlace2 });
		}
		catch (Exception ex)
		{
			log("schedule: описание места не сохранено: " + ex.Message);
		}
		return climbPlace2;
	}

	public static (Vector3 Center, float Reach, Vector3 Eye) BillboardFrame(float[] position, float facing, float[] size)
	{
		Vector3 vector = new Vector3(position[0], position[1], position[2]);
		float num = ((size.Length != 0) ? size[0] : 6f);
		float num2 = ((size.Length > 1) ? size[1] : 6f);
		float item = Math.Clamp(MathF.Max(num, num2) * 1.5f + 30f, 55f, 110f);
		float x = facing * (float)Math.PI / 180f;
		Vector3 vector2 = new Vector3(MathF.Sin(x), MathF.Cos(x), 0f);
		float num3 = MathF.Max(14f, MathF.Max(num2, num * 0.66f) * 1.75f + 8f);
		Vector3 item2 = vector + vector2 * num3 + new Vector3(0f, 0f, 0f - MathF.Min(num2 * 0.25f, 8f));
		return (Center: vector, Reach: item, Eye: item2);
	}

	public static ClimbPlace Billboard(string gtaRoot, string boardId, string label, float[] position, float facing, float[] size, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		string text = "bb_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(boardId))).Substring(0, 12).ToLowerInvariant();
		(Vector3 Center, float Reach, Vector3 Eye) tuple = BillboardFrame(position, facing, size);
		Vector3 item = tuple.Center;
		float item2 = tuple.Reach;
		Vector3 item3 = tuple.Eye;
		string path = Path.Combine(CustomDir, text + ".json");
		try
		{
			if (File.Exists(path))
			{
				ClimbPlace climbPlace = ClimbPlaces.Load(path).FirstOrDefault();
				if (climbPlace != null && Vector3.Distance(new Vector3(climbPlace.Center[0], climbPlace.Center[1], climbPlace.Center[2]), item) < 0.5f && MathF.Abs(climbPlace.Radius - item2) < 0.5f)
				{
					return climbPlace;
				}
			}
		}
		catch
		{
		}
		(VanillaGameIndex, MappingBaseBuilder.ArchetypeIndex) tuple2 = Index(gtaRoot, log);
		VanillaGameIndex item4 = tuple2.Item1;
		MappingBaseBuilder.ArchetypeIndex item5 = tuple2.Item2;
		ClimbPlace climbPlace2 = DescribeAround(item4, item5, "bb_" + text, text, label, item, item2, item3, item, null, log);
		try
		{
			ClimbPlaces.Save(path, new ClimbPlace[1] { climbPlace2 });
		}
		catch (Exception ex)
		{
			log("billboards: описание места не сохранено: " + ex.Message);
		}
		return climbPlace2;
	}

	public static ClimbPlace Timecycle(string gtaRoot, string spotId, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		TcSpot tcSpot = TimecycleSpots.FirstOrDefault((TcSpot x) => x.Id == spotId) ?? throw new ArgumentException("unknown spot: " + spotId);
		string text = "tc_" + tcSpot.Id;
		Vector3 vector = new Vector3(tcSpot.Center[0], tcSpot.Center[1], tcSpot.Center[2]);
		string path = Path.Combine(CustomDir, text + ".json");
		try
		{
			if (File.Exists(path))
			{
				ClimbPlace climbPlace = ClimbPlaces.Load(path).FirstOrDefault();
				if (climbPlace != null && Vector3.Distance(new Vector3(climbPlace.Center[0], climbPlace.Center[1], climbPlace.Center[2]), vector) < 0.5f && MathF.Abs(climbPlace.Radius - tcSpot.Reach) < 0.5f)
				{
					return climbPlace;
				}
			}
		}
		catch
		{
		}
		(VanillaGameIndex, MappingBaseBuilder.ArchetypeIndex) tuple = Index(gtaRoot, log);
		VanillaGameIndex item = tuple.Item1;
		MappingBaseBuilder.ArchetypeIndex item2 = tuple.Item2;
		ClimbPlace climbPlace2 = DescribeAround(item, item2, text, text, tcSpot.Label, vector, tcSpot.Reach, new Vector3(tcSpot.Eye[0], tcSpot.Eye[1], tcSpot.Eye[2]), new Vector3(tcSpot.Look[0], tcSpot.Look[1], tcSpot.Look[2]), null, log);
		climbPlace2.LabelEn = tcSpot.LabelEn;
		try
		{
			ClimbPlaces.Save(path, new ClimbPlace[1] { climbPlace2 });
		}
		catch (Exception ex)
		{
			log("timecycle: описание места не сохранено: " + ex.Message);
		}
		return climbPlace2;
	}
}
