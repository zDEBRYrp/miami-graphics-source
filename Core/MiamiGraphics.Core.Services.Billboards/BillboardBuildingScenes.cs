using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MiamiGraphics.Core.Services.Climbs;

namespace MiamiGraphics.Core.Services.Billboards;

public static class BillboardBuildingScenes
{
	public sealed class Scene
	{
		public string Id { get; set; } = "";

		public string Sha256 { get; set; } = "";

		public long Size { get; set; }

		public float[] Center { get; set; } = new float[3];

		public float Radius { get; set; }

		public List<string> Boards { get; set; } = new List<string>();

		public string Tag
		{
			get
			{
				if (Sha256.Length < 12)
				{
					return Sha256.ToLowerInvariant();
				}
				return Sha256.Substring(0, 12).ToLowerInvariant();
			}
		}

		public string R2Key => $"{"environment/billboards/scenes/v1"}/{Id}-{Tag}.zip";

		public string Rel => Id + "/r2-" + Tag;

		public string Dir => Path.Combine(ClimbPlaces.Schedule.CacheRoot, Id, "r2-" + Tag);

		public bool Ready => File.Exists(Path.Combine(Dir, "scene.json"));
	}

	public sealed class Manifest
	{
		public int V { get; set; } = 1;

		public List<Scene> Scenes { get; set; } = new List<Scene>();
	}

	public const string ManifestFile = "building-scenes.v1.json";

	public const string R2Prefix = "environment/billboards/scenes/v1";

	public const float Join = 40f;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		WriteIndented = true
	};

	private static readonly Lazy<Dictionary<string, Scene>> ByBoard = new Lazy<Dictionary<string, Scene>>(() =>
	{
		Dictionary<string, Scene> dictionary = new Dictionary<string, Scene>(StringComparer.OrdinalIgnoreCase);
		try
		{
			string text = Locate();
			if (text != null)
			{
				foreach (Scene scene in Load(text).Scenes)
				{
					if (scene.Sha256.Length == 64)
					{
						foreach (string board in scene.Boards)
						{
							dictionary[board] = scene;
						}
					}
				}
			}
		}
		catch
		{
		}
		return dictionary;
	});

	public static Scene? Of(string boardId)
	{
		if (!ByBoard.Value.TryGetValue(boardId, out Scene value))
		{
			return null;
		}
		return value;
	}

	public static string? Locate()
	{
		string text = Path.Combine(AppContext.BaseDirectory, "templates", "billboards", "building-scenes.v1.json");
		if (File.Exists(text))
		{
			return text;
		}
		DirectoryInfo directoryInfo = new DirectoryInfo(AppContext.BaseDirectory);
		int num = 0;
		while (num < 8 && directoryInfo != null)
		{
			string text2 = Path.Combine(directoryInfo.FullName, "MiamiGraphics.Core", "templates", "billboards", "building-scenes.v1.json");
			if (File.Exists(text2))
			{
				return text2;
			}
			num++;
			directoryInfo = directoryInfo.Parent;
		}
		return null;
	}

	public static Manifest Load(string path)
	{
		return JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path), Json) ?? new Manifest();
	}

	public static void Save(string path, Manifest m)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		File.WriteAllText(path, JsonSerializer.Serialize(m, Json));
	}

	public static List<Scene> Plan(IEnumerable<BbBoard> boards)
	{
		List<BbBoard> list = boards.ToList();
		int[] parent = Enumerable.Range(0, list.Count).ToArray();
		for (int i = 0; i < list.Count; i++)
		{
			for (int j = i + 1; j < list.Count; j++)
			{
				BbBoard bbBoard = list[i];
				BbBoard bbBoard2 = list[j];
				if (Vector2.Distance(new Vector2((float)bbBoard.Position[0], (float)bbBoard.Position[1]), new Vector2((float)bbBoard2.Position[0], (float)bbBoard2.Position[1])) < 40f || bbBoard.Model.Equals(bbBoard2.Model, StringComparison.OrdinalIgnoreCase))
				{
					parent[Find(i)] = Find(j);
				}
			}
		}
		List<Scene> list2 = new List<Scene>();
		foreach (IGrouping<int, int> item in Enumerable.Range(0, list.Count).GroupBy(Find))
		{
			List<BbBoard> list3 = item.Select((int index) => list[index]).OrderBy((BbBoard b) => b.Id, StringComparer.Ordinal).ToList();
			List<(Vector3, float, Vector3)> source = list3.Select((BbBoard b) => ScheduleScenes.BillboardFrame(b.Position.Select((double v) => (float)v).ToArray(), (float)b.Facing, b.Size.Select((double v) => (float)v).ToArray())).ToList();
			float num = source.Min(((Vector3 Center, float Reach, Vector3 Eye) f) => f.Center.X);
			float num2 = source.Max(((Vector3 Center, float Reach, Vector3 Eye) f) => f.Center.X);
			float num3 = source.Min(((Vector3 Center, float Reach, Vector3 Eye) f) => f.Center.Y);
			float num4 = source.Max(((Vector3 Center, float Reach, Vector3 Eye) f) => f.Center.Y);
			Vector3 c = new Vector3((num + num2) / 2f, (num3 + num4) / 2f, source.Average(((Vector3 Center, float Reach, Vector3 Eye) f) => f.Center.Z));
			float x = source.Max(((Vector3 Center, float Reach, Vector3 Eye) f) => Vector2.Distance(new Vector2(c.X, c.Y), new Vector2(f.Center.X, f.Center.Y)) + f.Reach);
			string text = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(list3[0].Id)));
			list2.Add(new Scene
			{
				Id = "b" + text.Substring(0, 10).ToLowerInvariant(),
				Center = new float[3]
				{
					MathF.Round(c.X, 2),
					MathF.Round(c.Y, 2),
					MathF.Round(c.Z, 2)
				},
				Radius = MathF.Round(MathF.Min(x, 160f), 1),
				Boards = list3.Select((BbBoard b) => b.Id).ToList()
			});
		}
		return list2.OrderBy((Scene s) => s.Id, StringComparer.Ordinal).ToList();
		int Find(int num5)
		{
			while (parent[num5] != num5)
			{
				num5 = (parent[num5] = parent[parent[num5]]);
			}
			return num5;
		}
	}
}
