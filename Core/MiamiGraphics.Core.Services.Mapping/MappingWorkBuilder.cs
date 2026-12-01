using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using ImageMagick;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.Arena;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;
using SharpDX;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingWorkBuilder
{
	public sealed class Result
	{
		public byte[] Rpf { get; set; } = Array.Empty<byte>();

		public ArenaBuilder.Report Report { get; set; } = new ArenaBuilder.Report();

		public int Added { get; set; }

		public string? Ytyp { get; set; }

		public string? Timing { get; set; }

		public int PropCopies { get; set; }
	}

	private static Dictionary<string, byte[]>? _mallWall;

	private static readonly object _mallWallGate = new object();

	public static Result Build(MappingLocation loc, string coreDir, ArenaRecipe recipe, Func<string, byte[]?> image, Action<string>? log = null, Action<string>? beforePack = null)
	{
		using BuildClock buildClock = BuildClock.Begin();
		bool flag = loc.Id == "megamall";
		string text = (flag ? PlacePrimary.MallBaseDir(coreDir) : null);
		try
		{
			ArenaBase b = ((text != null) ? ArenaBase.OpenFolder(text) : ArenaBase.OpenFolder(coreDir, flag ? MallWallOverlay() : null));
			BuildClock.Lap("основа: файлы");
			bool flag2 = loc.View == "interior";
			bool flag3 = loc.View == "studio";
			Dictionary<string, ArenaTexEdit> dictionary = recipe.Textures.Where((KeyValuePair<string, ArenaTexEdit> kv) => kv.Value.Mode != "video").ToDictionary((KeyValuePair<string, ArenaTexEdit> kv) => kv.Key, (KeyValuePair<string, ArenaTexEdit> kv) => kv.Value, StringComparer.OrdinalIgnoreCase);
			List<string> list = recipe.Hidden.ToList();
			foreach (KeyValuePair<string, ArenaTexEdit> item9 in dictionary.ToList())
			{
				item9.Deconstruct(out var key, out var value);
				string text2 = key;
				ArenaTexEdit value2 = value;
				int num = text2.LastIndexOf('@');
				if (num > 0)
				{
					key = text2;
					int num2 = num + 1;
					string text3 = Twin(key.Substring(num2, key.Length - num2));
					if (text3 != null)
					{
						dictionary.TryAdd(text2.Substring(0, num) + "@" + text3, value2);
					}
				}
			}
			foreach (string item10 in list.ToList())
			{
				string text4 = Twin(item10);
				if (text4 != null && !list.Contains(text4, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(text4);
				}
			}
			List<string> list2 = new List<string>();
			ArenaBuilder.ClothEditsToDictionary(b, dictionary, list2);
			List<string> shared = new List<string>();
			if (loc.GraftInMlo && loc.Mlo != null)
			{
				foreach (string item11 in MappingMloGraft.FullyRemovedOwnModels(b, loc.Mlo, recipe.Removed, out shared))
				{
					if (!list.Contains(item11, StringComparer.OrdinalIgnoreCase))
					{
						list.Add(item11);
					}
				}
			}
			Dictionary<string, List<string>> texIndex = ArenaBuilder.TextureIndex(b);
			BuildClock.Lap("основа: текстуры");
			List<ArenaAdd> list3 = (recipe.Add ?? new List<ArenaAdd>()).Take(40).ToList();
			bool floorOnly = loc.View == "world";
			List<ArenaAdd> list4;
			List<ArenaAdd> list5;
			if (loc.Mlo != null && !flag3)
			{
				(list4, list5) = SplitByMlo(b, list3, AddProbe, floorOnly);
			}
			else
			{
				List<ArenaAdd> list6 = new List<ArenaAdd>();
				List<ArenaAdd> list7 = list3;
				list5 = list7;
				list4 = list6;
			}
			List<ArenaSticker> list8;
			List<ArenaSticker> stickers;
			if (loc.Mlo != null && !flag3)
			{
				(list8, stickers) = SplitByMlo(b, recipe.Stickers ?? new List<ArenaSticker>(), StickerProbe, floorOnly);
			}
			else
			{
				List<ArenaSticker> list9 = new List<ArenaSticker>();
				List<ArenaSticker> list10 = recipe.Stickers ?? new List<ArenaSticker>();
				stickers = list10;
				list8 = list9;
			}
			ArenaRecipe arenaRecipe = new ArenaRecipe
			{
				Textures = dictionary,
				Palettes = ArenaBuilder.WithLodPalettes(b, texIndex, recipe.Palettes),
				Hidden = list.Where((string h) => b.Has(h + ".ydr") || b.Has(h + ".yft")).ToList(),
				UvFix = recipe.UvFix,
				HiddenParts = recipe.HiddenParts,
				Add = null,
				Stickers = null,
				Removed = (flag2 ? recipe.Removed : ((loc.Mlo == null) ? null : recipe.Removed?.Where((string k) => k.StartsWith(loc.Mlo + "|", StringComparison.OrdinalIgnoreCase)).ToList()))
			};
			List<string> list11 = new List<string>();
			arenaRecipe.HiddenParts = MappingTwinParts.Mirror(b, arenaRecipe.HiddenParts, Twin, list11);
			arenaRecipe.UvFix = MappingTwinParts.Mirror(b, arenaRecipe.UvFix, Twin, list11);
			arenaRecipe.UvFix = ArenaBuilder.DropNeedlessFlips(b, arenaRecipe.UvFix, arenaRecipe.Textures, list11);
			BuildClock.Lap("палитры и двойники");
			string text5 = Path.Combine(Path.GetTempPath(), "mg_mapping_work_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(text5);
			try
			{
				Result result = new Result();
				result.Report = PlacePrimary.PlaceFiles(loc.Id, text ?? coreDir, text != null, flag, arenaRecipe, image, text5, false, loc.View == "world", flag3) ?? ArenaBuilder.BuildFiles(b, arenaRecipe, image, text5, texIndex, false, loc.View == "world", flag3);
				result.Report.Warnings.AddRange(list2);
				result.Report.Warnings.AddRange(list11);
				if (shared.Count > 0)
				{
					result.Report.Warnings.Add(loc.Mlo + ": убранные экземпляры общих моделей (" + string.Join(", ", from result2 in shared.Distinct(StringComparer.OrdinalIgnoreCase)
						orderby result2
						select result2) + ") - только в ytyp интерьера: на сервере со своим описанием интерьера (Majestic gun_store) они останутся");
				}
				BuildClock.Lap("текстуры и модели");
				MappingBoards.Apply(loc, arenaRecipe, b, text5, result.Report);
				if (loc.Id == "megamall")
				{
					MappingMall.HideLetters(b, text5, result.Report);
				}
				BuildClock.Lap("щиты и буквы");
				if (list4.Count > 0 || list8.Count > 0)
				{
					List<ArenaAdd> list12 = list4.Concat(new ArenaRecipe
					{
						Stickers = list8
					}.StickerAdds()).ToList();
					if (loc.GraftInMlo && loc.Mlo != null)
					{
						list12 = MappingMloGraft.Graft(b, coreDir, loc.Mlo, list12, new HashSet<string>(arenaRecipe.Hidden, StringComparer.OrdinalIgnoreCase), image, text5, result.Report);
					}
					if (list12.Count > 0)
					{
						ArenaBuilder.BuildMloAdds(b, list12, image, text5, result.Report);
					}
				}
				BuildClock.Lap("своё в интерьере");
				if (loc.View == "studio")
				{
					result.Report.Added += MappingStudioModels.Graft(loc, b, coreDir, list3, image, text5, result.Report.Files, result.Report.Warnings);
					result.Report.Added += MappingStickers.Graft(recipe.Stickers, coreDir, text5, image, result.Report.Files, result.Report.Warnings);
					if (loc.Id == "atms")
					{
						MappingAtms.ApplyGlow(b, recipe, text5, result.Report.Files, result.Report.Warnings);
					}
					BuildClock.Lap("модели и наклейки пропов");
					try
					{
						MappingLodBaker.Bake(b, coreDir, text5, result.Report);
					}
					catch (Exception ex)
					{
						result.Report.Warnings.Add("lod: " + ex.Message);
					}
					BuildClock.Lap("дальние модели");
				}
				List<ArenaAdd> list13 = ((loc.View == "studio") ? new List<ArenaAdd>() : new ArenaRecipe
				{
					Stickers = stickers
				}.StickerAdds());
				List<MappingMall.Placed> list14 = ((loc.Id == "megamall") ? MappingMall.Finish(b, arenaRecipe, text5, result.Report, texIndex) : new List<MappingMall.Placed>());
				if (list14.Count > 0 && !flag2)
				{
					MappingMall.LiftStickers(list13, recipe.Stickers, list14, text5, image);
				}
				if (loc.Id == "megamall")
				{
					BuildClock.Lap("обшивка и копии молла");
				}
				if (!flag2 && !flag3)
				{
					MappingBoards.LiftStickers(loc, arenaRecipe, b, text5, list13, recipe.Stickers);
				}
				List<ArenaAdd> list15 = (flag3 ? new List<ArenaAdd>() : list5.Concat(list13).ToList());
				if (loc.View == "world")
				{
					List<(ArenaBuilder.ModelMesh, global::System.Numerics.Vector3, byte[])> list16 = new List<(ArenaBuilder.ModelMesh, global::System.Numerics.Vector3, byte[])>();
					foreach (ArenaAdd item12 in list13)
					{
						double[] at = item12.At;
						if (at == null || at.Length != 3)
						{
							continue;
						}
						global::System.Numerics.Vector3 at2 = new global::System.Numerics.Vector3((float)item12.At[0], (float)item12.At[1], (float)item12.At[2]);
						foreach (var (arenaAdd, item) in new (ArenaAdd, global::System.Numerics.Vector3)[1] { (item12, at2) }.Concat(from l in (item12.Layers ?? new List<ArenaAdd>()).Where((ArenaAdd l) =>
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
										list16.Add((ArenaBuilder.ReadModelMesh(array), item, array2));
									}
								}
							}
							catch (Exception ex2)
							{
								result.Report.Warnings.Add("lod: наклейка " + arenaAdd.Name + " - " + ex2.Message);
							}
						}
					}
					foreach (ArenaAdd item13 in list5)
					{
						try
						{
							byte[] array3 = image(item13.Mesh);
							if (array3 == null)
							{
								continue;
							}
							double[] at = item13.At;
							if (at == null || at.Length != 3)
							{
								continue;
							}
							ArenaBuilder.ModelMesh modelMesh = ArenaBuilder.ReadModelMesh(array3);
							(global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Vector3 s) tuple4 = ArenaBuilder.ReadOffset(item13.Offset);
							global::System.Numerics.Vector3 item2 = tuple4.p;
							global::System.Numerics.Quaternion item3 = tuple4.q;
							global::System.Numerics.Vector3 item4 = tuple4.s;
							global::System.Numerics.Vector3 item5 = new global::System.Numerics.Vector3((float)item13.At[0], (float)item13.At[1], (float)item13.At[2]);
							for (int num3 = 0; num3 < modelMesh.Groups.Count; num3++)
							{
								if (num3 >= item13.Textures.Count || string.IsNullOrEmpty(item13.Textures[num3]))
								{
									continue;
								}
								byte[] array4 = image(item13.Textures[num3]);
								if (array4 != null)
								{
									(float[] Verts, uint[] Idx) tuple5 = modelMesh.Groups[num3];
									float[] item6 = tuple5.Verts;
									uint[] item7 = tuple5.Idx;
									float[] array5 = (float[])item6.Clone();
									for (int num4 = 0; num4 + 7 < array5.Length; num4 += 8)
									{
										global::System.Numerics.Vector3 vector = item2 + global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(item6[num4], item6[num4 + 1], item6[num4 + 2]) * item4, item3);
										global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(item6[num4 + 3] / item4.X, item6[num4 + 4] / item4.Y, item6[num4 + 5] / item4.Z), item3);
										ref float reference = ref array5[num4];
										ref float reference2 = ref array5[num4 + 1];
										ref float reference3 = ref array5[num4 + 2];
										ref float reference4 = ref array5[num4 + 3];
										ref float reference5 = ref array5[num4 + 4];
										ref float reference6 = ref array5[num4 + 5];
										float x = vector.X;
										float y = vector.Y;
										float z = vector.Z;
										float x2 = vector2.X;
										float y2 = vector2.Y;
										float z2 = vector2.Z;
										reference = x;
										reference2 = y;
										reference3 = z;
										reference4 = x2;
										reference5 = y2;
										reference6 = z2;
									}
									ArenaBuilder.ModelMesh modelMesh2 = new ArenaBuilder.ModelMesh();
									modelMesh2.Groups.Add((array5, item7));
									list16.Add((modelMesh2, item5, array4));
								}
							}
						}
						catch (Exception ex3)
						{
							result.Report.Warnings.Add("lod: своя модель " + item13.Name + " - " + ex3.Message);
						}
					}
					BuildClock.Lap("наклейки для дальних");
					try
					{
						ArenaBuilder.HideNightWindows(b, arenaRecipe, image, text5, result.Report, list16, log);
					}
					catch (Exception ex4)
					{
						result.Report.Warnings.Add("ночные окна: " + ex4.Message);
					}
					BuildClock.Lap("ночные окна");
					try
					{
						MappingLodBaker.Bake(b, coreDir, text5, result.Report, log, list16);
					}
					catch (Exception ex5)
					{
						result.Report.Warnings.Add("lod: " + ex5.Message);
					}
					BuildClock.Lap("дальние модели");
				}
				if (list14.Any((MappingMall.Placed p) => p.Replaces != null))
				{
					list14 = MappingMall.HideReplaced(b, text5, list14, result.Report);
				}
				if (list15.Count > 0 || list14.Count > 0)
				{
					if (BuildOutdoorAdds(loc, list15, image, text5, result.Report, list14) > 0)
					{
						result.Ytyp = YtypName(loc.Id);
					}
					BuildClock.Lap("свои модели на улице");
					if (loc.Id == "megamall")
					{
						List<(string, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> stickers2 = list13.Where((ArenaAdd a) =>
						{
							double[] at3 = a.At;
							return at3 != null && at3.Length == 3;
						}).Select((ArenaAdd a) =>
						{
							string name = a.Name;
							global::System.Numerics.Vector3 item8 = new global::System.Numerics.Vector3((float)a.At[0], (float)a.At[1], (float)a.At[2]);
							double[] array6 = recipe.Stickers?.FirstOrDefault((ArenaSticker s) => s.Id == a.Id || s.Id + "_f" == a.Id)?.N;
							return (Name: name, item8, (array6 != null && array6.Length == 3) ? new global::System.Numerics.Vector3((float)array6[0], (float)array6[1], (float)array6[2]) : global::System.Numerics.Vector3.UnitZ);
						}).ToList();
						try
						{
							MappingMall.AddFarCopies(text5, coreDir, result.Report, null, stickers2);
						}
						catch (Exception ex6)
						{
							result.Report.Warnings.Add("молл: дальние копии - " + ex6.Message);
						}
						BuildClock.Lap("дальние копии молла");
					}
				}
				if (!flag3)
				{
					result.PropCopies = MappingPropCopies.Apply(loc, b, text5, result.Report);
					if (result.PropCopies > 0)
					{
						result.Ytyp = YtypName(loc.Id);
					}
					BuildClock.Lap("копии пропов");
				}
				result.Added = result.Report.Added;
				if (!Directory.EnumerateFiles(text5).Any())
				{
					throw new InvalidOperationException(Loc.T("error.arena.recipeNoChanges"));
				}
				beforePack?.Invoke(text5);
				result.Rpf = BigMapAnalyzer.RepackFolderToOpenRpf(text5);
				BuildClock.Lap("архив");
				result.Timing = buildClock.Summary();
				return result;
			}
			finally
			{
				try
				{
					Directory.Delete(text5, recursive: true);
				}
				catch
				{
				}
			}
			string? Twin(string model)
			{
				if (model.StartsWith("hei_", StringComparison.OrdinalIgnoreCase))
				{
					ArenaBase arenaBase = b;
					string text6 = model;
					if (!arenaBase.Has(text6.Substring(4, text6.Length - 4) + ".ydr"))
					{
						ArenaBase arenaBase2 = b;
						text6 = model;
						if (!arenaBase2.Has(text6.Substring(4, text6.Length - 4) + ".yft"))
						{
							goto IL_005e;
						}
					}
					text6 = model;
					return text6.Substring(4, text6.Length - 4);
				}
				goto IL_005e;
				IL_005e:
				return null;
			}
		}
		finally
		{
			PlacePrimary.TryDelete(text);
		}
	}

	public static string YtypName(string locId)
	{
		return "miami_" + locId + ".ytyp";
	}

	private static Dictionary<string, byte[]> MallWallOverlay()
	{
		Dictionary<string, byte[]> dictionary = PlacePrimary.WallOverlay();
		if (dictionary != null)
		{
			return dictionary;
		}
		lock (_mallWallGate)
		{
			if (_mallWall == null)
			{
				string text = null;
				try
				{
					string value = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(MagickNET.Version))).Substring(0, 8);
					text = Path.Combine(AppDataRoot.Dir("mapping", "megamall"), $"wall-{typeof(MappingWorkBuilder).Assembly.ManifestModule.ModuleVersionId:N}-{value}.zip");
					if (File.Exists(text))
					{
						using ZipArchive zipArchive = ZipFile.OpenRead(text);
						Dictionary<string, byte[]> dictionary2 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
						foreach (ZipArchiveEntry entry in zipArchive.Entries)
						{
							using MemoryStream memoryStream = new MemoryStream();
							using (Stream stream = entry.Open())
							{
								stream.CopyTo(memoryStream);
							}
							dictionary2[entry.Name] = memoryStream.ToArray();
						}
						if (dictionary2.Count > 0)
						{
							_mallWall = dictionary2;
						}
					}
				}
				catch
				{
					_mallWall = null;
				}
				if (_mallWall == null)
				{
					_mallWall = MappingMall.WallOverlay();
					if (text != null)
					{
						try
						{
							string text2 = text + ".part";
							using (ZipArchive zipArchive2 = ZipFile.Open(text2, ZipArchiveMode.Create))
							{
								foreach (var (entryName, array2) in _mallWall)
								{
									using Stream stream2 = zipArchive2.CreateEntry(entryName, CompressionLevel.NoCompression).Open();
									stream2.Write(array2);
								}
							}
							File.Move(text2, text, overwrite: true);
							foreach (string item in Directory.EnumerateFiles(Path.GetDirectoryName(text), "wall-*.zip"))
							{
								if (!item.Equals(text, StringComparison.OrdinalIgnoreCase))
								{
									File.Delete(item);
								}
							}
						}
						catch
						{
						}
					}
				}
			}
			return _mallWall.ToDictionary((KeyValuePair<string, byte[]> kv) => kv.Key, (KeyValuePair<string, byte[]> kv) => (byte[])kv.Value.Clone(), StringComparer.OrdinalIgnoreCase);
		}
	}

	internal static (List<T> inside, List<T> outside) SplitByMlo<T>(ArenaBase b, IEnumerable<T> items, Func<T, global::System.Numerics.Vector3?> probe, bool floorOnly = false)
	{
		List<T> list = new List<T>();
		List<T> list2 = new List<T>();
		using (IEnumerator<T> enumerator = items.GetEnumerator())
		{
			List<T> list3;
			T current;
			for (; enumerator.MoveNext(); list3.Add(current))
			{
				current = enumerator.Current;
				global::System.Numerics.Vector3? vector = probe(current);
				if (vector.HasValue)
				{
					global::System.Numerics.Vector3 valueOrDefault = vector.GetValueOrDefault();
					bool num;
					if (!floorOnly)
					{
						num = ArenaBuilder.PlaceOf(b, valueOrDefault).mlo != null;
					}
					else
					{
						(ArenaMlo, int)? tuple = ArenaBuilder.FloorRoom(b, valueOrDefault);
						if (!tuple.HasValue)
						{
							goto IL_0076;
						}
						num = tuple.GetValueOrDefault().Item1 != null;
					}
					if (num)
					{
						list3 = list;
						continue;
					}
				}
				goto IL_0076;
				IL_0076:
				list3 = list2;
			}
		}
		return (inside: list, outside: list2);
	}

	private static global::System.Numerics.Vector3? AddProbe(ArenaAdd a)
	{
		double[] at = a.At;
		if (at == null || at.Length != 3)
		{
			return null;
		}
		try
		{
			return new global::System.Numerics.Vector3((float)a.At[0], (float)a.At[1], (float)a.At[2]) + ArenaBuilder.ReadOffset(a.Offset).p;
		}
		catch
		{
			return null;
		}
	}

	private static global::System.Numerics.Vector3? StickerProbe(ArenaSticker s)
	{
		double[] at = s.At;
		if (at != null && at.Length == 3)
		{
			double[] n = s.N;
			return (n != null && n.Length == 3) ? new global::System.Numerics.Vector3((float)(s.At[0] + n[0] * 0.3), (float)(s.At[1] + n[1] * 0.3), (float)(s.At[2] + n[2] * 0.3)) : new global::System.Numerics.Vector3((float)s.At[0], (float)s.At[1], (float)s.At[2]);
		}
		return null;
	}

	private static int BuildOutdoorAdds(MappingLocation loc, List<ArenaAdd> adds, Func<string, byte[]?> image, string outDir, ArenaBuilder.Report rep, List<MappingMall.Placed>? placed = null)
	{
		YtypFile ytypFile = new YtypFile();
		ytypFile.Name = YtypName(loc.Id);
		ytypFile._CMapTypes.name = JenkHash.GenHash("miami_" + loc.Id);
		YmapFile ymapFile = new YmapFile();
		ymapFile.Name = "miami_" + loc.Id + ".ymap";
		ymapFile._CMapData.name = JenkHash.GenHash("miami_" + loc.Id);
		int num = 0;
		Dictionary<string, Archetype> dictionary = new Dictionary<string, Archetype>(StringComparer.OrdinalIgnoreCase);
		(bool noMesh, byte[]? ydr, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max, List<string> warn, Exception? error)[] made = new (bool, byte[], global::System.Numerics.Vector3, global::System.Numerics.Vector3, List<string>, Exception)[adds.Count];
		Parallel.For(0, adds.Count, new ParallelOptions
		{
			MaxDegreeOfParallelism = HeavyWork.Workers
		}, (int i) =>
		{
			ArenaAdd arenaAdd2 = adds[i];
			if (!Valid(arenaAdd2))
			{
				return;
			}
			List<string> list = new List<string>();
			try
			{
				byte[] array = image(arenaAdd2.Mesh);
				if (array == null)
				{
					made[i] = (noMesh: true, ydr: null, min: default, max: default, warn: list, error: null);
				}
				else
				{
					(ArenaBuilder.ModelMesh Mesh, List<string> Textures) tuple2 = ArenaBuilder.AddedMesh(arenaAdd2, array, image, list);
					ArenaBuilder.ModelMesh item7 = tuple2.Mesh;
					List<string> item8 = tuple2.Textures;
					(global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Vector3 s) tuple3 = ArenaBuilder.ReadOffset(arenaAdd2.Offset);
					global::System.Numerics.Quaternion item9 = tuple3.q;
					global::System.Numerics.Vector3 item10 = tuple3.s;
					var (item11, item12, item13) = ArenaBuilder.ModelYdr(item7, arenaAdd2.Name, item8, global::System.Numerics.Vector3.Zero, item9, item10, image, arenaAdd2.Decal, 2048u, twoSided: true);
					made[i] = (noMesh: false, ydr: item11, min: item12, max: item13, warn: list, error: null);
				}
			}
			catch (Exception item14)
			{
				made[i] = (noMesh: false, ydr: null, min: default, max: default, warn: list, error: item14);
			}
		});
		for (int num2 = 0; num2 < adds.Count; num2++)
		{
			ArenaAdd arenaAdd = adds[num2];
			string text = (string.IsNullOrWhiteSpace(arenaAdd.Label) ? arenaAdd.Name : arenaAdd.Label);
			try
			{
				if (!Valid(arenaAdd))
				{
					continue;
				}
				(bool, byte[], global::System.Numerics.Vector3, global::System.Numerics.Vector3, List<string>, Exception) tuple = made[num2];
				if (tuple.Item1)
				{
					rep.Warnings.Add(text + ": нет сетки своей модели");
					continue;
				}
				rep.Warnings.AddRange(tuple.Item5);
				if (tuple.Item6 != null)
				{
					ExceptionDispatchInfo.Capture(tuple.Item6).Throw();
				}
				global::System.Numerics.Vector3 item = ArenaBuilder.ReadOffset(arenaAdd.Offset).p;
				global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3((float)arenaAdd.At[0], (float)arenaAdd.At[1], (float)arenaAdd.At[2]) + item;
				byte[] item2 = tuple.Item2;
				global::System.Numerics.Vector3 item3 = tuple.Item3;
				global::System.Numerics.Vector3 item4 = tuple.Item4;
				global::System.Numerics.Vector3 vector2 = item3;
				byte[] bytes = item2;
				File.WriteAllBytes(Path.Combine(outDir, arenaAdd.Name + ".ydr"), bytes);
				rep.Files.Add(arenaAdd.Name + ".ydr");
				if (!dictionary.TryGetValue(arenaAdd.Name, out var value))
				{
					value = ytypFile.AddArchetype();
					CBaseArchetypeDef arch = value._BaseArchetypeDef;
					uint num3 = JenkHash.GenHash(arenaAdd.Name.ToLowerInvariant());
					JenkIndex.Ensure(arenaAdd.Name.ToLowerInvariant());
					arch.name = num3;
					arch.assetName = num3;
					arch.textureDictionary = 0u;
					arch.lodDist = ArenaBuilder.ModelLodDist(vector2, item4);
					arch.hdTextureDist = Math.Max(15f, (item4 - vector2).Length() / 2f * 6f);
					arch.bbMin = new SharpDX.Vector3(vector2.X, vector2.Y, vector2.Z);
					arch.bbMax = new SharpDX.Vector3(item4.X, item4.Y, item4.Z);
					global::System.Numerics.Vector3 vector3 = (vector2 + item4) / 2f;
					arch.bsCentre = new SharpDX.Vector3(vector3.X, vector3.Y, vector3.Z);
					arch.bsRadius = (item4 - vector2).Length() / 2f;
					arch.flags = 0u;
					value.Init(ytypFile, ref arch);
					dictionary[arenaAdd.Name] = value;
				}
				CEntityDef def = new CEntityDef
				{
					archetypeName = JenkHash.GenHash(arenaAdd.Name.ToLowerInvariant()),
					position = new SharpDX.Vector3(vector.X, vector.Y, vector.Z),
					rotation = new SharpDX.Vector4(0f, 0f, 0f, 1f),
					scaleXY = 1f,
					scaleZ = 1f,
					parentIndex = -1,
					lodDist = ArenaBuilder.ModelLodDist(vector2, item4),
					lodLevel = rage__eLodType.LODTYPES_DEPTH_ORPHANHD,
					priorityLevel = rage__ePriorityLevel.PRI_REQUIRED,
					ambientOcclusionMultiplier = 255,
					artificialAmbientOcclusion = 255,
					guid = JenkHash.GenHash("miami_" + loc.Id + "_" + arenaAdd.Id)
				};
				YmapEntityDef ymapEntityDef = new YmapEntityDef(ymapFile, ymapFile.AllEntities?.Length ?? 0, ref def);
				ymapEntityDef.SetArchetype(value);
				ymapFile.AddEntity(ymapEntityDef);
				num++;
			}
			catch (Exception ex)
			{
				rep.Warnings.Add(text + ": своя модель - " + ex.Message);
			}
		}
		foreach (MappingMall.Placed item15 in placed ?? new List<MappingMall.Placed>())
		{
			if (dictionary.ContainsKey(item15.Name))
			{
				rep.Warnings.Add(item15.Name + ": имя уже занято своей моделью");
				continue;
			}
			Archetype archetype = MappingMall.AddArchetype(ytypFile, item15.Name, item15.Min, item15.Max, item15.LodDist, item15.Txd, item15.Like);
			dictionary[item15.Name] = archetype;
			int num4 = 0;
			foreach (var item16 in item15.At)
			{
				global::System.Numerics.Vector3 item5 = item16.p;
				global::System.Numerics.Quaternion item6 = item16.stored;
				CEntityDef def2 = new CEntityDef
				{
					archetypeName = JenkHash.GenHash(item15.Name.ToLowerInvariant()),
					position = new SharpDX.Vector3(item5.X, item5.Y, item5.Z),
					rotation = new SharpDX.Vector4(item6.X, item6.Y, item6.Z, item6.W),
					scaleXY = 1f,
					scaleZ = 1f,
					parentIndex = -1,
					lodDist = item15.LodDist,
					lodLevel = rage__eLodType.LODTYPES_DEPTH_ORPHANHD,
					priorityLevel = rage__ePriorityLevel.PRI_REQUIRED,
					ambientOcclusionMultiplier = 255,
					artificialAmbientOcclusion = 255,
					guid = JenkHash.GenHash($"miami_{loc.Id}_{item15.Name}_{num4++}")
				};
				YmapEntityDef ymapEntityDef2 = new YmapEntityDef(ymapFile, ymapFile.AllEntities?.Length ?? 0, ref def2);
				ymapEntityDef2.SetArchetype(archetype);
				ymapFile.AddEntity(ymapEntityDef2);
				num++;
			}
		}
		if (num == 0)
		{
			return 0;
		}
		ymapFile.CalcExtents();
		ymapFile.CalcFlags();
		File.WriteAllBytes(Path.Combine(outDir, ytypFile.Name), ytypFile.Save());
		File.WriteAllBytes(Path.Combine(outDir, ymapFile.Name), ymapFile.Save());
		rep.Files.Add(ytypFile.Name);
		rep.Files.Add(ymapFile.Name);
		rep.Added += num;
		return num;
		static bool Valid(ArenaAdd a)
		{
			if (!string.IsNullOrWhiteSpace(a.Name) && !a.Name.Any((char ch) => !char.IsAsciiLetterOrDigit(ch) && ch != '_'))
			{
				double[] at = a.At;
				if (at != null)
				{
					return at.Length == 3;
				}
				return false;
			}
			return false;
		}
	}
}
