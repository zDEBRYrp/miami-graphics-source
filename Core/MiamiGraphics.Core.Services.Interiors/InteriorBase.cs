using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;
using MiamiGraphics.Core.Services.Mapping;
using MiamiGraphics.Core.System;
using SharpDX;

namespace MiamiGraphics.Core.Services.Interiors;

public static class InteriorBase
{
	public const int ExportVersion = 2;

	private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase
	};

	public static string Root => AppDataRoot.Dir("interiors");

	public static string GameKey(string gtaRoot, string? cleanUpdateRpf, InteriorDef def)
	{
		StringBuilder sb = new StringBuilder($"interiors/{2}/{2}/{def.Id}/{def.Mlo}\n");
		foreach (string item in Directory.EnumerateFiles(gtaRoot, "*.rpf", SearchOption.TopDirectoryOnly).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			Stamp(item);
		}
		string[] array = new string[2]
		{
			Path.Combine(gtaRoot, "x64", "dlcpacks"),
			Path.Combine(gtaRoot, "update", "x64", "dlcpacks")
		};
		foreach (string path in array)
		{
			if (!Directory.Exists(path))
			{
				continue;
			}
			foreach (string item2 in Directory.EnumerateDirectories(path).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
			{
				if (!Path.GetFileName(item2).StartsWith("miami_", StringComparison.OrdinalIgnoreCase))
				{
					Stamp(Path.Combine(item2, "dlc.rpf"));
				}
			}
		}
		Stamp((cleanUpdateRpf != null && File.Exists(cleanUpdateRpf)) ? cleanUpdateRpf : Path.Combine(gtaRoot, "update", "update.rpf"));
		sb.Append((cleanUpdateRpf != null && File.Exists(cleanUpdateRpf)) ? "clean" : "live");
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).Substring(0, 20).ToLowerInvariant();
		void Stamp(string text)
		{
			FileInfo fileInfo = new FileInfo(text);
			if (fileInfo.Exists)
			{
				sb.Append(Path.GetFileName(Path.GetDirectoryName(text)) + "/" + fileInfo.Name + "|" + fileInfo.Length + "|" + fileInfo.LastWriteTimeUtc.Ticks + "\n");
			}
		}
	}

	private static string PlaceDir(InteriorDef def)
	{
		return Path.Combine(Root, def.Id);
	}

	public static InteriorBaseResult? Read(InteriorDef def, string key)
	{
		string text = Path.Combine(PlaceDir(def), key);
		InteriorBaseResult interiorBaseResult = new InteriorBaseResult
		{
			Id = def.Id,
			Dir = text,
			Rel = def.Id + "/" + key + "/scene",
			FromCache = true
		};
		if (!File.Exists(Path.Combine(interiorBaseResult.SceneDir, "scene.json")) || !File.Exists(Path.Combine(interiorBaseResult.CoreDir, "entities.json")) || !File.Exists(interiorBaseResult.InfoPath))
		{
			return null;
		}
		try
		{
			InteriorInfo interiorInfo = LoadInfo(interiorBaseResult);
			interiorBaseResult.Vanilla = interiorInfo.Vanilla;
			string path = Path.Combine(text, "base.json");
			if (File.Exists(path))
			{
				InteriorBaseResult interiorBaseResult2 = JsonSerializer.Deserialize<InteriorBaseResult>(File.ReadAllText(path), Json);
				if (interiorBaseResult2 != null)
				{
					interiorBaseResult.Seconds = interiorBaseResult2.Seconds;
					interiorBaseResult.Missing = interiorBaseResult2.Missing;
				}
			}
			return interiorBaseResult;
		}
		catch
		{
			return null;
		}
	}

	public static InteriorInfo LoadInfo(InteriorBaseResult r)
	{
		return JsonSerializer.Deserialize<InteriorInfo>(File.ReadAllText(r.InfoPath), Json) ?? throw new InvalidDataException("info.json");
	}

	public static InteriorBaseResult? TryCached(string gtaRoot, string? cleanUpdateRpf, InteriorDef def)
	{
		try
		{
			return Read(def, GameKey(gtaRoot, cleanUpdateRpf, def));
		}
		catch
		{
			return null;
		}
	}

	public static InteriorBaseResult Prepare(string gtaRoot, string? cleanUpdateRpf, InteriorDef def, Action<string, double>? progress = null, CancellationToken ct = default(CancellationToken), Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		string key = GameKey(gtaRoot, cleanUpdateRpf, def);
		InteriorBaseResult interiorBaseResult = Read(def, key);
		if (interiorBaseResult != null)
		{
			return interiorBaseResult;
		}
		Gate.Wait(ct);
		try
		{
			InteriorBaseResult interiorBaseResult2 = Read(def, key);
			if (interiorBaseResult2 != null)
			{
				return interiorBaseResult2;
			}
			return Build(gtaRoot, cleanUpdateRpf, def, key, progress, ct, log);
		}
		finally
		{
			Gate.Release();
		}
	}

	private static InteriorBaseResult Build(string gtaRoot, string? cleanUpdateRpf, InteriorDef def, string key, Action<string, double>? progress, CancellationToken ct, Action<string> log)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		bool flag = cleanUpdateRpf != null && File.Exists(cleanUpdateRpf);
		progress?.Invoke("index", 0.0);
		VanillaGameIndex vi = VanillaGameIndex.Build(gtaRoot, flag ? cleanUpdateRpf : null, log);
		progress?.Invoke("index", 0.5);
		ct.ThrowIfCancellationRequested();
		MappingBaseBuilder.ArchetypeIndex ai = MappingBaseBuilder.ArchetypeIndex.Build(vi, log);
		progress?.Invoke("index", 1.0);
		ct.ThrowIfCancellationRequested();
		string text = Path.Combine(Path.GetTempPath(), "mgint", Guid.NewGuid().ToString("N").Substring(0, 8));
		Directory.CreateDirectory(text);
		try
		{
			MappingLocation loc = def.ToLocation();
			progress?.Invoke("base", 0.0);
			MappingBaseBuilder.Result result = MappingBaseBuilder.Build(loc, vi, ai, text, log);
			string text2 = Path.Combine(text, "files");
			ct.ThrowIfCancellationRequested();
			progress?.Invoke("base", 1.0);
			ArenaBase arenaBase = ArenaBase.OpenFolder(text2);
			ArenaMlo arenaMlo = arenaBase.Mlos.FirstOrDefault((ArenaMlo m) => m.Placed && m.Name.Equals(def.Mlo, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException($"в игре нет интерьера {def.Mlo} у точки {def.Preview}");
			progress?.Invoke("scene", 0.0);
			string outDir = Path.Combine(text, "scene");
			HashSet<string> catalogNames = new HashSet<string>(InteriorCatalog.Props.Select((InteriorProp p) => p.Archetype), StringComparer.OrdinalIgnoreCase);
			ArenaSceneExporter.Export(arenaBase, outDir, new ArenaSceneExporter.Options
			{
				HdTextures = true,
				MaxTextureSize = 1024,
				MaxTextureFor = (string name) => (!loc.IsSignature(name) && !catalogNames.Contains(name)) ? 512 : 1024,
				Log = log
			});
			ct.ThrowIfCancellationRequested();
			progress?.Invoke("scene", 1.0);
			progress?.Invoke("info", 0.0);
			InteriorInfo interiorInfo = new InteriorInfo();
			interiorInfo.Id = def.Id;
			interiorInfo.Mlo = arenaMlo.Name;
			interiorInfo.P = new float[3]
			{
				arenaMlo.Position.X,
				arenaMlo.Position.Y,
				arenaMlo.Position.Z
			};
			interiorInfo.Q = new float[4]
			{
				arenaMlo.Orientation.X,
				arenaMlo.Orientation.Y,
				arenaMlo.Orientation.Z,
				arenaMlo.Orientation.W
			};
			interiorInfo.Rooms = arenaMlo.Rooms.Select((ArenaRoom r) => new InteriorRoomInfo
			{
				Name = r.Name,
				Min = new float[3]
				{
					r.Min.X,
					r.Min.Y,
					r.Min.Z
				},
				Max = new float[3]
				{
					r.Max.X,
					r.Max.Y,
					r.Max.Z
				}
			}).ToList();
			interiorInfo.Instances = Instances(vi, def.Mlo, log);
			interiorInfo.Catalog = CatalogItems(ai);
			interiorInfo.Lamps = InteriorLights.Collect(arenaBase, arenaMlo.Name, 96, InteriorCatalog.OwnsFile);
			interiorInfo.ParkZ = def.Preview.Z - 400f;
			interiorInfo.Vanilla = flag;
			InteriorInfo interiorInfo2 = interiorInfo;
			string text3 = Path.Combine(text, "core");
			Directory.CreateDirectory(text3);
			foreach (string item in (JsonSerializer.Deserialize<List<string>>(File.ReadAllText(Path.Combine(text, "core_files.json"))) ?? new List<string>()).Where((string f) => !f.Contains('/')))
			{
				string text4 = Path.Combine(text2, item);
				if (File.Exists(text4))
				{
					File.Copy(text4, Path.Combine(text3, item), overwrite: true);
				}
			}
			JsonNode jsonNode = JsonNode.Parse(File.ReadAllBytes(Path.Combine(text2, "entities.json")));
			if (jsonNode["entities"] is JsonArray jsonArray)
			{
				foreach (JsonNode item2 in jsonArray.ToList())
				{
					if (string.Equals((string?)item2?["ymap"], "mg_catalog", StringComparison.OrdinalIgnoreCase))
					{
						jsonArray.Remove(item2);
					}
				}
			}
			File.WriteAllText(Path.Combine(text3, "entities.json"), jsonNode.ToJsonString());
			InteriorBaseResult interiorBaseResult = new InteriorBaseResult
			{
				Id = def.Id,
				Rel = def.Id + "/" + key + "/scene",
				Vanilla = flag,
				Seconds = Math.Round(stopwatch.Elapsed.TotalSeconds, 1),
				Missing = result.Missing.Take(50).ToList()
			};
			File.WriteAllText(Path.Combine(text, "info.json"), JsonSerializer.Serialize(interiorInfo2, Json));
			File.WriteAllText(Path.Combine(text, "base.json"), JsonSerializer.Serialize(interiorBaseResult, Json));
			Directory.Delete(text2, recursive: true);
			string[] array = new string[2] { "lod", "core_files.json" };
			foreach (string path in array)
			{
				string path2 = Path.Combine(text, path);
				if (Directory.Exists(path2))
				{
					Directory.Delete(path2, recursive: true);
				}
				else if (File.Exists(path2))
				{
					File.Delete(path2);
				}
			}
			progress?.Invoke("info", 1.0);
			string text5 = PlaceDir(def);
			Directory.CreateDirectory(text5);
			string text6 = Path.Combine(text5, key);
			if (Directory.Exists(text6))
			{
				Directory.Delete(text6, recursive: true);
			}
			MoveDir(text, text6);
			interiorBaseResult.Dir = text6;
			foreach (string item3 in Directory.EnumerateDirectories(text5))
			{
				if (!Path.GetFileName(item3).Equals(key, StringComparison.OrdinalIgnoreCase))
				{
					try
					{
						Directory.Delete(item3, recursive: true);
					}
					catch
					{
					}
				}
			}
			log($"интерьер {def.Id}: основа за {interiorBaseResult.Seconds} с, ламп {interiorInfo2.Lamps.Count}, мест на карте {interiorInfo2.Instances.Count}, каталог {interiorInfo2.Catalog.Count}");
			return interiorBaseResult;
		}
		finally
		{
			try
			{
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	public static List<float[]> Instances(VanillaGameIndex vi, string mloName, Action<string>? log = null)
	{
		uint num = JenkHash.GenHash(mloName.ToLowerInvariant());
		List<float[]> list = new List<float[]>();
		foreach (VanillaGameIndex.Hit item in vi.Where((string n) => n.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase) && n.Contains("_milo_", StringComparison.OrdinalIgnoreCase)))
		{
			YmapFile ymapFile;
			try
			{
				ymapFile = new YmapFile();
				ymapFile.Load(VanillaGameIndex.Data(item), item.Entry);
			}
			catch
			{
				continue;
			}
			YmapEntityDef[] array = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
			foreach (YmapEntityDef ymapEntityDef in array)
			{
				if (ymapEntityDef.MloInstance != null && ymapEntityDef._CEntityDef.archetypeName.Hash == num)
				{
					SharpDX.Vector3 p = ymapEntityDef._CEntityDef.position;
					if (!list.Any((float[] x) => global::System.Numerics.Vector3.Distance(new global::System.Numerics.Vector3(x[0], x[1], x[2]), new global::System.Numerics.Vector3(p.X, p.Y, p.Z)) < 5f))
					{
						list.Add(new float[3]
						{
							MathF.Round(p.X, 2),
							MathF.Round(p.Y, 2),
							MathF.Round(p.Z, 2)
						});
					}
				}
			}
		}
		log?.Invoke($"{mloName}: мест на карте {list.Count}");
		return list;
	}

	public static List<InteriorCatalogItem> CatalogItems(MappingBaseBuilder.ArchetypeIndex ai)
	{
		List<InteriorCatalogItem> list = new List<InteriorCatalogItem>();
		foreach (InteriorProp prop in InteriorCatalog.Props)
		{
			if (ai.ByHash.TryGetValue(JenkHash.GenHash(prop.Archetype.ToLowerInvariant()), out (string, Archetype) value) && !(value.Item2 is MloArchetype))
			{
				CBaseArchetypeDef baseArchetypeDef = value.Item2._BaseArchetypeDef;
				list.Add(new InteriorCatalogItem
				{
					A = prop.Archetype,
					Cat = prop.Category,
					Min = new float[3]
					{
						baseArchetypeDef.bbMin.X,
						baseArchetypeDef.bbMin.Y,
						baseArchetypeDef.bbMin.Z
					},
					Max = new float[3]
					{
						baseArchetypeDef.bbMax.X,
						baseArchetypeDef.bbMax.Y,
						baseArchetypeDef.bbMax.Z
					},
					LodDist = baseArchetypeDef.lodDist
				});
			}
		}
		return list;
	}

	private static void MoveDir(string from, string to)
	{
		try
		{
			Directory.Move(from, to);
			return;
		}
		catch (IOException)
		{
		}
		foreach (string item in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
		{
			string text = Path.Combine(to, Path.GetRelativePath(from, item));
			Directory.CreateDirectory(Path.GetDirectoryName(text));
			File.Copy(item, text, overwrite: true);
		}
	}
}
