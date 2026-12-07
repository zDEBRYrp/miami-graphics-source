using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.Climbs;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class WorldOverlayShadow
{
	public sealed class GpsRoutesDry
	{
		internal WorldCoreShadow.Dry? Dry;

		internal string StateDir = "";

		internal Dictionary<string, (long Len, long Ticks)> Before = new Dictionary<string, (long, long)>(StringComparer.OrdinalIgnoreCase);
	}

	public sealed class BigMapDry
	{
		internal WorldCoreShadow.Dry? Dry;

		internal bool Apply;

		internal Dictionary<string, bool> Backup = new Dictionary<string, bool>(StringComparer.Ordinal);
	}

	public static WorldCoreShadow.Dry? ScheduleBegin(string updateRpf, bool enabled, IReadOnlyList<SchedulePlace> places, byte[]? sheet)
	{
		try
		{
			List<Dictionary<string, object>> snapPlaces = places.Select((SchedulePlace p) => new Dictionary<string, object>
			{
				["id"] = p.Id,
				["name"] = p.Name,
				["x"] = p.X,
				["y"] = p.Y,
				["z"] = p.Z,
				["rot"] = p.Rot.ToArray(),
				["scale"] = p.Scale,
				["flags"] = p.Flags
			}).ToList();
			byte[] sheetCopy = sheet?.ToArray();
			return WorldCoreShadow.Begin("world.schedule.set", enabled ? ($"мест {places.Count}" + ((sheet == null) ? "" : ", свой лист")) : "снять", (string dir) =>
			{
				Dictionary<string, object?> a = Common(updateRpf, dir);
				a["enabled"] = enabled;
				if (enabled)
				{
					string text = Path.Combine(dir, "templates");
					Directory.CreateDirectory(text);
					File.WriteAllBytes(Path.Combine(text, "yoopiyo_schedule.ydr"), ScheduleBoards.TemplateYdr());
					File.WriteAllBytes(Path.Combine(text, "yoopiyo_mapping.ytyp"), ScheduleBoards.TemplateTypes());
					a["templates"] = text;
					a["places"] = snapPlaces;
					if (sheetCopy != null && sheetCopy.Length > 0)
					{
						string text2 = Path.Combine(dir, "sheet.png");
						File.WriteAllBytes(text2, sheetCopy);
						a["sheet"] = text2;
					}
				}
				return (MgCore core, CancellationToken ct) => core.RunAsync("world.schedule.set", a, null, ct);
			});
		}
		catch
		{
			return null;
		}
	}

	public static void ScheduleFinish(WorldCoreShadow.Dry? d, string updateRpf, byte[]? pack, int boards, string? mgError, long mgMs)
	{
		Finish(d, updateRpf, "schedule_boards", "mg_schedule.rpf", pack, packBytes: false, mgError, mgMs, (JsonElement r) =>
		{
			if (pack != null)
			{
				JsonElement? jsonElement = WorldCoreShadow.Prop(r, "build");
				if (jsonElement.HasValue)
				{
					JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Object && WorldCoreShadow.Long(valueOrDefault, "boards") != boards)
					{
						return $"табло: MG {boards}, ядро {WorldCoreShadow.Long(valueOrDefault, "boards")}";
					}
				}
				return (string?)null;
			}
			return (string?)null;
		});
	}

	public static WorldCoreShadow.Dry? ZonesBegin(string updateRpf, bool green, byte[]? pack)
	{
		try
		{
			string op = (green ? "world.zones.green" : "world.zones.matka");
			byte[] copy = pack?.ToArray();
			return WorldCoreShadow.Begin(op, (pack == null) ? "снять" : $"поставить, пак {pack.Length} Б", (string dir) =>
			{
				Dictionary<string, object?> a = Common(updateRpf, dir);
				if (copy != null)
				{
					string text = Path.Combine(dir, green ? "gz.rpf" : "matka_zones.rpf");
					File.WriteAllBytes(text, copy);
					a["pack"] = text;
				}
				return (MgCore core, CancellationToken ct) => core.RunAsync(op, a, null, ct);
			});
		}
		catch
		{
			return null;
		}
	}

	public static void ZonesFinish(WorldCoreShadow.Dry? d, string updateRpf, bool green, byte[]? pack, string? mgError, long mgMs)
	{
		Finish(d, updateRpf, green ? "green_zone" : "matka_zones", green ? "gz.rpf" : "matka_zones.rpf", pack, packBytes: true, mgError, mgMs);
	}

	public static WorldCoreShadow.Dry? ClimbsBegin(string updateRpf, ClimbLookSpec? spec, string? zalazyDir)
	{
		try
		{
			if (spec != null && zalazyDir == null)
			{
				return null;
			}
			string op = ((spec == null) ? "world.climbs.set" : "world.climbs.build");
			ClimbLookSpec? climbLookSpec = spec;
			Dictionary<string, (byte[] Png, bool Hidden, int Scale, string Glow, double Emissive, string Back)> slots = ((climbLookSpec != null) ? climbLookSpec.Slots.ToDictionary((KeyValuePair<string, ClimbSlotLook> kv) => kv.Key, (KeyValuePair<string, ClimbSlotLook> kv) =>
			{
				byte[] item = kv.Value.Png?.ToArray();
				bool hidden2 = kv.Value.Hidden;
				int scale = kv.Value.Scale;
				string item2 = kv.Value.Glow switch
				{
					ClimbGlow.Night => "night", 
					ClimbGlow.None => "none", 
					_ => "always", 
				};
				double emissive = kv.Value.Emissive;
				return (Png: item, Hidden: hidden2, Scale: scale, Glow: item2, Emissive: emissive, Back: kv.Value.Back switch
				{
					ClimbBack.Mod => "mod", 
					ClimbBack.None => "none", 
					_ => "readable", 
				});
			}) : null);
			bool fix = spec?.FixOverlaps ?? true;
			int lod = spec?.LodDistance ?? 0;
			List<int> hidden = spec?.HiddenPlaces.ToList();
			string name = ((spec == null) ? "снять" : ($"меток {slots.Count}" + ((hidden != null && hidden.Count > 0) ? $", скрыто мест {hidden.Count}" : "")));
			return WorldCoreShadow.Begin(op, name, (string dir) =>
			{
				Dictionary<string, object?> a = Common(updateRpf, dir);
				if (spec != null)
				{
					a["zalazy"] = zalazyDir;
					Dictionary<string, object> dictionary = new Dictionary<string, object>();
					foreach (var (key, tuple2) in slots)
					{
						Dictionary<string, object> dictionary2 = new Dictionary<string, object>
						{
							["hidden"] = tuple2.Item2,
							["scale"] = tuple2.Item3,
							["glow"] = tuple2.Item4,
							["emissive"] = tuple2.Item5,
							["back"] = tuple2.Item6
						};
						var (array, _, _, _, _, _) = tuple2;
						if (array != null && array.Length > 0)
						{
							string text2 = Path.Combine(dir, "slot_" + dictionary.Count + ".png");
							File.WriteAllBytes(text2, array);
							dictionary2["png"] = text2;
						}
						dictionary[key] = dictionary2;
					}
					a["slots"] = dictionary;
					a["fix_overlaps"] = fix;
					a["lod_distance"] = lod;
					if (hidden != null && hidden.Count > 0)
					{
						a["hidden_places"] = hidden;
					}
				}
				return (MgCore core, CancellationToken ct) => core.RunAsync(op, a, null, ct);
			});
		}
		catch
		{
			return null;
		}
	}

	public static void ClimbsFinish(WorldCoreShadow.Dry? d, string updateRpf, byte[]? pack, ClimbLookBuilder.Result? build, string? mgError, long mgMs)
	{
		Finish(d, updateRpf, "miami_climbs", "look.rpf", pack, packBytes: false, mgError, mgMs, (JsonElement r) =>
		{
			JsonElement valueOrDefault;
			List<string> list;
			JsonElement? jsonElement;
			if (pack != null && (object)build != null)
			{
				jsonElement = WorldCoreShadow.Prop(r, "build");
				if (jsonElement.HasValue)
				{
					valueOrDefault = jsonElement.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Object)
					{
						list = new List<string>();
						List<string> list2 = build.Files.Select((string f) => f.Replace('\\', '/').ToLowerInvariant()).OrderBy((string f) => f, StringComparer.Ordinal).ToList();
						jsonElement = WorldCoreShadow.Prop(valueOrDefault, "files");
						if (jsonElement.HasValue)
						{
							JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
							if (valueOrDefault2.ValueKind == JsonValueKind.Array)
							{
								List<string> core = (from f in valueOrDefault2.EnumerateArray()
									select ((f.ValueKind == JsonValueKind.String) ? f.GetString() : (WorldCoreShadow.Str(f, "name") ?? WorldCoreShadow.Str(f, "path"))) ?? "" into f
									select f.Replace('\\', '/').ToLowerInvariant()).OrderBy((string f) => f, StringComparer.Ordinal).ToList();
								string text = WorldCoreShadow.ListDiff("файлы пака", list2, core);
								if (text != null)
								{
									list.Add(text);
								}
								goto IL_01ca;
							}
						}
						long num = WorldCoreShadow.Long(valueOrDefault, "files");
						if (num != list2.Count)
						{
							list.Add($"файлов в паке: MG {list2.Count}, ядро {num}");
						}
						goto IL_01ca;
					}
				}
			}
			return (string?)null;
			IL_01ca:
			if (WorldCoreShadow.Long(valueOrDefault, "front_copies") != build.FrontCopies)
			{
				list.Add($"копий «только лицо»: MG {build.FrontCopies}, ядро {WorldCoreShadow.Long(valueOrDefault, "front_copies")}");
			}
			if (WorldCoreShadow.Long(valueOrDefault, "removed_places") != build.RemovedPlaces)
			{
				list.Add($"убрано мест: MG {build.RemovedPlaces}, ядро {WorldCoreShadow.Long(valueOrDefault, "removed_places")}");
			}
			jsonElement = WorldCoreShadow.Prop(valueOrDefault, "removed_by_set");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault3 = jsonElement.GetValueOrDefault();
				if (valueOrDefault3.ValueKind == JsonValueKind.Object)
				{
					foreach (JsonProperty item in valueOrDefault3.EnumerateObject())
					{
						if (!build.RemovedBySet.TryGetValue(item.Name, out var value) || value != ((item.Value.ValueKind == JsonValueKind.Number) ? item.Value.GetInt64() : (-1)))
						{
							list.Add($"убрано мест в {item.Name}: MG {(build.RemovedBySet.TryGetValue(item.Name, out var value2) ? value2 : 0)}, ядро {item.Value}");
						}
					}
				}
			}
			jsonElement = WorldCoreShadow.Prop(valueOrDefault, "notes");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault4 = jsonElement.GetValueOrDefault();
				if (valueOrDefault4.ValueKind == JsonValueKind.Array && valueOrDefault4.GetArrayLength() != build.Notes.Count)
				{
					list.Add($"заметок сборки: MG {build.Notes.Count}, ядро {valueOrDefault4.GetArrayLength()}");
				}
			}
			if (list.Count != 0)
			{
				return string.Join("; ", list);
			}
			return (string?)null;
		});
	}

	public static WorldCoreShadow.Dry? GpsFilesBegin(string updateRpf, MinimapGps? gps, string storeDir, byte[]? markerCell, bool gfxRebuilt)
	{
		try
		{
			byte[] cell = markerCell?.ToArray();
			string name = (((object)gps == null) ? "как в игре" : $"значок {gps.MarkerIcon}, цвет {gps.MarkerColor ?? "-"}, маршрут {gps.RouteMode}");
			return WorldCoreShadow.Begin("world.gps.files", name, (string dir) =>
			{
				Dictionary<string, object?> a = Common(updateRpf, dir);
				a["store"] = storeDir;
				a["gps"] = gps;
				a["gfx_rebuilt"] = gfxRebuilt;
				if (cell != null)
				{
					string text = Path.Combine(dir, "cell.rgba");
					File.WriteAllBytes(text, cell);
					a["marker_cell"] = text;
				}
				return (MgCore core, CancellationToken ct) => core.RunAsync("world.gps.files", a, null, ct);
			});
		}
		catch
		{
			return null;
		}
	}

	public static void GpsFilesFinish(WorldCoreShadow.Dry? d, IReadOnlyList<KeyValuePair<string, byte[]>> writes, int warnings, string? mgError, long mgMs)
	{
		Dictionary<string, string> mine = (from w in writes
			group w by N(w.Key)).ToDictionary((IGrouping<string, KeyValuePair<string, byte[]>> g) => g.Key, (IGrouping<string, KeyValuePair<string, byte[]>> g) => ContentSha(g.Last().Value), StringComparer.Ordinal);
		Dictionary<string, long> mineLen = (from w in writes
			group w by N(w.Key)).ToDictionary((Func<IGrouping<string, KeyValuePair<string, byte[]>>, string>)((IGrouping<string, KeyValuePair<string, byte[]>> g) => g.Key), (Func<IGrouping<string, KeyValuePair<string, byte[]>>, long>)((IGrouping<string, KeyValuePair<string, byte[]>> g) => g.Last().Value.Length), (IEqualityComparer<string>?)StringComparer.Ordinal);
		WorldCoreShadow.Finish(d, mgMs, mgError, (JsonElement r, WorldCoreShadow.Live? _) =>
		{
			List<string> list = new List<string>();
			List<string> list2 = new List<string>();
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
			Dictionary<string, long> dictionary2 = new Dictionary<string, long>(StringComparer.Ordinal);
			JsonElement? jsonElement = WorldCoreShadow.Prop(r, "plan");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
				if (valueOrDefault.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item in valueOrDefault.EnumerateArray())
					{
						if (WorldCoreShadow.Str(item, "op") == "put")
						{
							string text = WorldCoreShadow.Str(item, "path");
							if (text != null)
							{
								dictionary[N(text)] = (WorldCoreShadow.Str(item, "sha256") ?? "").ToLowerInvariant();
								dictionary2[N(text)] = WorldCoreShadow.Long(item, "bytes");
							}
						}
					}
				}
			}
			foreach (var (text4, text5) in mine.OrderBy((KeyValuePair<string, string> k) => k.Key, StringComparer.Ordinal))
			{
				if (!dictionary.TryGetValue(text4, out var value))
				{
					list.Add(text4 + ": пишет только C#");
				}
				else if (value != text5 && text4.EndsWith(".gfx", StringComparison.Ordinal))
				{
					list2.Add("gfx_zlib:" + Path.GetFileName(text4));
				}
				else if (value != text5)
				{
					list.Add($"{text4}: sha256 MG {text5.Substring(0, 12)} {mineLen[text4]} Б / ядро {value.Substring(0, Math.Min(12, value.Length))} {dictionary2[text4]} Б");
				}
			}
			foreach (string item2 in dictionary.Keys.Where((string k) => !mine.ContainsKey(k)).OrderBy((string k) => k, StringComparer.Ordinal))
			{
				list.Add(item2 + ": пишет только ядро");
			}
			jsonElement = WorldCoreShadow.Prop(r, "warnings");
			int num;
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
				if (valueOrDefault2.ValueKind == JsonValueKind.Array)
				{
					num = valueOrDefault2.GetArrayLength();
					goto IL_0339;
				}
			}
			num = 0;
			goto IL_0339;
			IL_03ea:
			string text6;
			string value2 = (string)text6;
			int num2;
			return new WorldCoreShadow.Cmp($"файлов {mine.Count}, предупреждений {warnings}", $"файлов {dictionary.Count}, предупреждений {num2}{value2}", (list.Count == 0) ? null : string.Join("; ", list.Take(12)), (list2.Count == 0) ? "files" : ("files," + string.Join(",", list2)));
			IL_0339:
			num2 = num;
			if (num2 != warnings)
			{
				list.Add($"предупреждений игроку: MG {warnings}, ядро {num2}");
			}
			JsonElement? jsonElement2 = WorldCoreShadow.Prop(r, "route");
			if (jsonElement2.HasValue)
			{
				JsonElement valueOrDefault3 = jsonElement2.GetValueOrDefault();
				if (valueOrDefault3.ValueKind == JsonValueKind.Object)
				{
					text6 = $", «Короче» узлов {WorldCoreShadow.Long(valueOrDefault3, "nodes")}";
					goto IL_03ea;
				}
			}
			text6 = "";
			goto IL_03ea;
		});
		static string N(string p)
		{
			return p.Trim().Replace('\\', '/').Trim('/')
				.ToLowerInvariant();
		}
	}

	private static Dictionary<string, (long Len, long Ticks)> StateSnap(string dir)
	{
		Dictionary<string, (long, long)> dictionary = new Dictionary<string, (long, long)>(StringComparer.OrdinalIgnoreCase);
		try
		{
			if (Directory.Exists(dir))
			{
				foreach (FileInfo item in new DirectoryInfo(dir).EnumerateFiles())
				{
					dictionary[item.Name] = (item.Length, item.LastWriteTimeUtc.Ticks);
				}
			}
		}
		catch
		{
		}
		return dictionary;
	}

	public static GpsRoutesDry? GpsRoutesBegin(string updateRpf, string stateDir, byte[]? pack, bool foreign)
	{
		try
		{
			string op;
			if (pack != null)
			{
				op = "world.gps.routes.apply";
			}
			else
			{
				op = (foreign ? "world.gps.routes.restore_vanilla" : "world.gps.routes.remove");
			}
			string name;
			if (pack != null)
			{
				name = $"поставить, пак {pack.Length} Б";
			}
			else
			{
				name = (foreign ? "убрать чужой" : "снять");
			}
			string clean = GpsRoutesService.CleanCopy()?.FullName;
			byte[] copy = pack?.ToArray();
			GpsRoutesDry gpsRoutesDry = new GpsRoutesDry
			{
				StateDir = stateDir,
				Before = StateSnap(stateDir)
			};
			gpsRoutesDry.Dry = WorldCoreShadow.Begin(op, name, (string dir) =>
			{
				Dictionary<string, object?> a = Common(updateRpf, dir);
				a["state"] = stateDir;
				if (clean != null)
				{
					a["clean"] = clean;
				}
				if (copy != null)
				{
					string text = Path.Combine(dir, "paths.rpf");
					File.WriteAllBytes(text, copy);
					a["pack"] = text;
				}
				return (MgCore core, CancellationToken ct) => core.RunAsync(op, a, null, ct);
			});
			return (gpsRoutesDry.Dry == null) ? null : gpsRoutesDry;
		}
		catch
		{
			return null;
		}
	}

	public static void GpsRoutesFinish(GpsRoutesDry? s, string updateRpf, bool? mgOk, string? mgException, long mgMs)
	{
		WorldCoreShadow.Dry dry = s?.Dry;
		if (dry == null)
		{
			return;
		}
		string text = mgException ?? ((!mgOk.HasValue) ? "вернуть нечем (нет базы и чистой копии)" : ((mgOk == false) ? "paths.rpf не записался" : null));
		string liveSha = null;
		Dictionary<string, (long Len, long Ticks)> after = new Dictionary<string, (long, long)>(StringComparer.OrdinalIgnoreCase);
		string stateJson = null;
		if (text == null && dry.Run.IsCompletedSuccessfully && !dry.Cancelled)
		{
			try
			{
				byte[] array = GpsRoutesService.ReadPathsRpfRaw(updateRpf, Path.GetFileName(updateRpf));
				liveSha = ((array != null) ? WorldCoreShadow.Sha(array) : "-");
			}
			catch (Exception ex)
			{
				liveSha = "!" + ex.GetType().Name;
			}
			after = StateSnap(s.StateDir);
			try
			{
				string path = Path.Combine(s.StateDir, "state.json");
				if (File.Exists(path))
				{
					stateJson = File.ReadAllText(path);
				}
			}
			catch
			{
			}
		}
		Dictionary<string, (long Len, long Ticks)> before = s.Before;
		WorldCoreShadow.Finish(dry, mgMs, text, (JsonElement r, WorldCoreShadow.Live? _) =>
		{
			List<string> list = new List<string>();
			List<string> list2 = new List<string>();
			string text2 = WorldCoreShadow.Str(r, "outcome") ?? "?";
			string text3 = null;
			JsonElement? jsonElement = WorldCoreShadow.Prop(r, "plan");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
				if (valueOrDefault.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item in valueOrDefault.EnumerateArray())
					{
						if (WorldCoreShadow.Str(item, "op") == "put" && (WorldCoreShadow.Str(item, "path") ?? "").EndsWith("paths.rpf", StringComparison.OrdinalIgnoreCase))
						{
							text3 = (WorldCoreShadow.Str(item, "sha256") ?? "").ToLowerInvariant();
						}
					}
				}
			}
			if (liveSha == null)
			{
				list2.Add("игра не прочитана");
			}
			else if (text3 != null && !string.Equals(text3, liveSha, StringComparison.OrdinalIgnoreCase))
			{
				list.Add("paths.rpf в игре " + liveSha.Substring(0, Math.Min(12, liveSha.Length)) + " / ядро кладёт " + text3.Substring(0, Math.Min(12, text3.Length)));
			}
			else if (text3 == null && text2 != "forgotten")
			{
				list2.Add("ядро без записи: в игре тот же файл");
			}
			Dictionary<string, bool> dictionary = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
			jsonElement = WorldCoreShadow.Prop(r, "state_files");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
				if (valueOrDefault2.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item2 in valueOrDefault2.EnumerateArray())
					{
						string text4 = WorldCoreShadow.Str(item2, "path");
						if (text4 != null)
						{
							dictionary[Path.GetFileName(text4)] = item2.TryGetProperty("write", out var value) && value.ValueKind == JsonValueKind.True;
						}
					}
				}
			}
			foreach (string item3 in (from n in dictionary.Keys.Concat(before.Keys).Concat(after.Keys).Distinct(StringComparer.OrdinalIgnoreCase)
				where !n.Equals("state.json", StringComparison.OrdinalIgnoreCase)
				select n).OrderBy((string n) => n, StringComparer.OrdinalIgnoreCase))
			{
				bool flag = before.TryGetValue(item3, out (long, long) value2);
				bool flag2 = after.TryGetValue(item3, out (long, long) value3);
				int num;
				if (flag == flag2)
				{
					if (flag2)
					{
						(long, long) tuple = value3;
						(long, long) tuple2 = value2;
						num = ((tuple.Item1 != tuple2.Item1 || tuple.Item2 != tuple2.Item2) ? 1 : 0);
					}
					else
					{
						num = 0;
					}
				}
				else
				{
					num = 1;
				}
				bool flag3 = (byte)num != 0;
				if (dictionary.TryGetValue(item3, out var value4))
				{
					if (value4 && !flag2)
					{
						list.Add(item3 + ": ядро пишет, у C# нет");
					}
					else if (!value4 & flag2)
					{
						list.Add(item3 + ": ядро удаляет, у C# остался");
					}
				}
				else if (flag3)
				{
					if (item3.StartsWith("vanilla_", StringComparison.OrdinalIgnoreCase) & flag2 & flag)
					{
						list2.Add("кэш ванили переписан C#");
					}
					else
					{
						List<string> list3 = list;
						string text5 = item3;
						string text6 = ((!flag2) ? "удалил" : (flag ? "переписал" : "записал"));
						list3.Add(text5 + ": C# " + text6 + ", ядро не трогает");
					}
				}
			}
			bool flag4 = false;
			bool flag5 = false;
			if (stateJson != null)
			{
				try
				{
					using JsonDocument jsonDocument = JsonDocument.Parse(stateJson);
					flag4 = jsonDocument.RootElement.TryGetProperty("HasBase", out var value5) && value5.ValueKind == JsonValueKind.True;
					flag5 = jsonDocument.RootElement.TryGetProperty("Ours", out var value6) && value6.ValueKind == JsonValueKind.Object;
				}
				catch
				{
					list2.Add("state.json C# не читается");
				}
			}
			if (liveSha != null)
			{
				jsonElement = WorldCoreShadow.Prop(r, "has_base");
				bool flag6 = jsonElement.HasValue && jsonElement.GetValueOrDefault().ValueKind == JsonValueKind.True;
				bool flag7 = text2 == "applied";
				if (flag4 != flag6)
				{
					list.Add($"HasBase: MG {flag4}, ядро {flag6}");
				}
				if (flag5 != flag7)
				{
					list.Add("Ours: MG " + (flag5 ? "есть" : "null") + ", ядро " + (flag7 ? "есть" : "null"));
				}
			}
			JsonElement? jsonElement2 = WorldCoreShadow.Prop(r, "before");
			string text7;
			if (jsonElement2.HasValue)
			{
				JsonElement valueOrDefault3 = jsonElement2.GetValueOrDefault();
				if (valueOrDefault3.ValueKind == JsonValueKind.Object)
				{
					text7 = $", до: ours={WorldCoreShadow.Bool(valueOrDefault3, "ours")} changed={WorldCoreShadow.Long(valueOrDefault3, "changed")}/{WorldCoreShadow.Long(valueOrDefault3, "total")}";
					goto IL_05bd;
				}
			}
			text7 = "";
			goto IL_05bd;
			IL_05bd:
			string value7 = text7;
			string mg = ((liveSha == null) ? "-" : $"paths.rpf {liveSha.Substring(0, Math.Min(12, liveSha.Length))}, HasBase={flag4}, Ours={(flag5 ? "есть" : "null")}");
			string core = $"{text2}, записей {WorldCoreShadow.Long(r, "written")}, состояние {dictionary.Count}{value7}";
			return new WorldCoreShadow.Cmp(mg, core, (list.Count == 0) ? null : string.Join("; ", list), (list2.Count == 0) ? "paths+state" : ("paths+state," + string.Join(",", list2)));
		});
	}

	private static string NormPath(string p)
	{
		return p.Replace('\\', '/').Trim().TrimStart('/')
			.ToLowerInvariant();
	}

	private static Dictionary<string, bool> BigMapBackup(string backupDir)
	{
		Dictionary<string, bool> dictionary = new Dictionary<string, bool>(StringComparer.Ordinal);
		try
		{
			string path = Path.Combine(backupDir, "backup.json");
			if (!File.Exists(path))
			{
				return dictionary;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(path));
			foreach (JsonProperty item in jsonDocument.RootElement.GetProperty("entries").EnumerateObject())
			{
				dictionary[NormPath(item.Name)] = item.Value.TryGetProperty("existed", out var value) && value.ValueKind == JsonValueKind.True;
			}
			dictionary.Remove("content.xml");
		}
		catch
		{
			dictionary.Clear();
		}
		return dictionary;
	}

	public static BigMapDry? BigMapBegin(string updateRpf, string? packageDir, string backupDir, string? cleanRpf, bool freshBase, string? name = null)
	{
		try
		{
			string op = ((packageDir != null) ? "world.bigmap.apply" : "world.bigmap.remove");
			BigMapDry bigMapDry = new BigMapDry
			{
				Apply = (packageDir != null),
				Backup = BigMapBackup(backupDir)
			};
			bigMapDry.Dry = WorldCoreShadow.Begin(op, name ?? (((packageDir == null) ? "снять" : Path.GetFileName(packageDir.TrimEnd('\\', '/'))) + (freshBase ? ", свежая основа" : "")), (string dir) =>
			{
				Dictionary<string, object?> a = Common(updateRpf, dir);
				a["backup"] = backupDir;
				if (packageDir != null)
				{
					a["package"] = packageDir;
				}
				if (cleanRpf != null)
				{
					a["clean"] = cleanRpf;
				}
				if (freshBase)
				{
					a["fresh_base"] = true;
				}
				return (MgCore core, CancellationToken ct) => core.RunAsync(op, a, null, ct);
			});
			return (bigMapDry.Dry == null) ? null : bigMapDry;
		}
		catch
		{
			return null;
		}
	}

	public static void BigMapFinish(BigMapDry? s, string updateRpf, string backupDir, IReadOnlyList<KeyValuePair<string, byte[]>>? writes, string? mgError, long mgMs)
	{
		WorldCoreShadow.Dry dry = s?.Dry;
		if (dry == null)
		{
			return;
		}
		Dictionary<string, bool> backupAfter = ((mgError == null && s.Apply) ? BigMapBackup(backupDir) : null);
		Dictionary<string, bool> before = s.Backup;
		WorldCoreShadow.Finish(dry, mgMs, mgError, (JsonElement r, WorldCoreShadow.Live? live) =>
		{
			List<string> list = new List<string>();
			List<string> list2 = new List<string>();
			Dictionary<string, (string, string)> dictionary = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
			JsonElement? jsonElement = WorldCoreShadow.Prop(r, "plan");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
				if (valueOrDefault.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item in valueOrDefault.EnumerateArray())
					{
						string text = WorldCoreShadow.Str(item, "path");
						if (text != null)
						{
							dictionary[NormPath(text)] = (WorldCoreShadow.Str(item, "op") ?? "", (WorldCoreShadow.Str(item, "sha256") ?? "").ToLowerInvariant());
						}
					}
				}
			}
			int value = 0;
			string key2;
			if (s.Apply)
			{
				Dictionary<string, string> mine = (from w in writes ?? Array.Empty<KeyValuePair<string, byte[]>>()
					group w by NormPath(w.Key)).ToDictionary((IGrouping<string, KeyValuePair<string, byte[]>> g) => g.Key, (IGrouping<string, KeyValuePair<string, byte[]>> g) => ContentSha(g.Last().Value), StringComparer.Ordinal);
				value = mine.Count;
				foreach (KeyValuePair<string, string> item2 in mine.OrderBy((KeyValuePair<string, string> k) => k.Key, StringComparer.Ordinal))
				{
					item2.Deconstruct(out var key, out key2);
					string text2 = key;
					string text3 = key2;
					if (!dictionary.TryGetValue(text2, out var value2) || value2.Item1 != "put")
					{
						list.Add(text2 + ": C# кладёт, ядро " + (dictionary.ContainsKey(text2) ? "удаляет" : "не трогает"));
					}
					else if (value2.Item2 != text3)
					{
						list.Add($"{text2}: sha256 MG {text3.Substring(0, 12)} / ядро {value2.Item2.Substring(0, Math.Min(12, value2.Item2.Length))}");
					}
				}
				foreach (string item3 in dictionary.Keys.Where((string k) => !mine.ContainsKey(k) && !before.ContainsKey(k) && !Redux(k)).OrderBy((string k) => k, StringComparer.Ordinal))
				{
					list.Add(item3 + ": ядро " + ((dictionary[item3].Item1 == "delete") ? "удаляет" : "кладёт") + ", у C# не в пакете и не в резерве");
				}
				if (backupAfter != null)
				{
					long num = WorldCoreShadow.Long(r, "backup_entries");
					if (num != backupAfter.Count)
					{
						list.Add($"записей резерва: MG {backupAfter.Count}, ядро {num}");
					}
				}
			}
			else
			{
				foreach (KeyValuePair<string, bool> item4 in before.OrderBy((KeyValuePair<string, bool> k) => k.Key, StringComparer.Ordinal))
				{
					item4.Deconstruct(out key2, out var value3);
					string text4 = key2;
					bool flag = value3;
					if (!dictionary.TryGetValue(text4, out var value4))
					{
						list2.Add("резерв без правки");
					}
					else if (flag && value4.Item1 != "put")
					{
						list.Add(text4 + ": в резерве был, ядро удаляет");
					}
					else if (!flag && value4.Item1 != "delete")
					{
						list.Add(text4 + ": в резерве не было, ядро кладёт");
					}
				}
				foreach (string item5 in dictionary.Keys.Where((string k) => !before.ContainsKey(k) && !Redux(k)).OrderBy((string k) => k, StringComparer.Ordinal))
				{
					list.Add(item5 + ": ядро " + ((dictionary[item5].Item1 == "delete") ? "удаляет" : "кладёт") + ", в резерве C# нет");
				}
			}
			var (collection, value5) = WorldCoreShadow.PlanCheck(r, live);
			list.AddRange(collection);
			string text5 = WorldCoreShadow.PlanText(r, "content.xml");
			if (text5 != null)
			{
				if (live != null && live.Files.TryGetValue("content.xml", out byte[] value6))
				{
					string text6 = WorldCoreShadow.ListDiff("content.xml", WorldCoreShadow.ContentDigest(WorldCoreShadow.DecodeXml(value6)), WorldCoreShadow.ContentDigest(text5.TrimStart('\ufeff')));
					if (text6 != null)
					{
						list.Add(text6);
					}
				}
				else
				{
					list2.Add("content.xml не прочитан");
				}
			}
			string mg = (s.Apply ? $"пакет {value}, резерв {before.Count}→{backupAfter?.Count.ToString() ?? "-"}" : $"резерв {before.Count}");
			string core = $"правок {dictionary.Count}, резерв {WorldCoreShadow.Long(r, "backup_entries")}, возврат {WorldCoreShadow.Long(r, "restored")}, {value5}";
			return new WorldCoreShadow.Cmp(mg, core, (list.Count == 0) ? null : (string.Join("; ", list.Take(12)) + ((list.Count > 12) ? $" (+{list.Count - 12})" : "")), (list2.Count == 0) ? "plan+backup" : ("plan+backup," + string.Join(",", list2.Distinct())));
		}, updateRpf);
		static bool Redux(string p)
		{
			if (!(p == "content.xml"))
			{
				return p == NormPath("common/data/levels/gta5/images.meta");
			}
			return true;
		}
	}

	internal static string ContentSha(byte[] b)
	{
		if (b.Length < 16 || b[0] != 82 || b[1] != 83 || b[2] != 67 || b[3] != 55)
		{
			return WorldCoreShadow.Sha(b);
		}
		try
		{
			using DeflateStream deflateStream = new DeflateStream(new MemoryStream(b, 16, b.Length - 16), CompressionMode.Decompress);
			using MemoryStream memoryStream = new MemoryStream();
			memoryStream.Write(b, 8, 8);
			deflateStream.CopyTo(memoryStream);
			return WorldCoreShadow.Sha(memoryStream.ToArray());
		}
		catch
		{
			return WorldCoreShadow.Sha(b);
		}
	}

	private static Dictionary<string, object?> Common(string updateRpf, string dir)
	{
		return new Dictionary<string, object>
		{
			["update"] = updateRpf,
			["keys"] = WorldCoreShadow.KeysDir(),
			["journal"] = Path.Combine(dir, "journal"),
			["dry_run"] = true
		};
	}

	private static void Finish(WorldCoreShadow.Dry? d, string updateRpf, string folder, string file, byte[]? mgPack, bool packBytes, string? mgError, long mgMs, Func<JsonElement, string?>? extra = null)
	{
		string mgSha = ((mgPack == null) ? null : WorldCoreShadow.Sha(mgPack));
		WorldCoreShadow.Finish(d, mgMs, mgError, (JsonElement r, WorldCoreShadow.Live? live) =>
		{
			List<string> list = new List<string>();
			List<string> list2 = new List<string>();
			string text = null;
			bool flag = false;
			JsonElement? jsonElement = WorldCoreShadow.Prop(r, "plan");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
				if (valueOrDefault.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item2 in valueOrDefault.EnumerateArray())
					{
						string text2 = (WorldCoreShadow.Str(item2, "path") ?? "").Replace('\\', '/');
						if (text2.EndsWith("/" + file, StringComparison.OrdinalIgnoreCase) || text2.Equals(file, StringComparison.OrdinalIgnoreCase))
						{
							if (WorldCoreShadow.Str(item2, "op") == "delete")
							{
								flag = true;
								text = null;
							}
							else
							{
								text = WorldCoreShadow.Str(item2, "sha256");
								flag = false;
							}
						}
					}
				}
			}
			bool flag2 = !flag && WorldCoreShadow.Long(r, "written") == 0L && (WorldCoreShadow.Bool(r, "installed") || WorldCoreShadow.Bool(r, "unchanged"));
			if ((mgSha != null && text == null) & flag2)
			{
				list2.Add("тот же пак уже стоит: ядро без записи");
			}
			else if (mgSha != null && text == null)
			{
				list.Add(file + ": MG кладёт, ядро " + (flag ? "снимает" : "не кладёт"));
			}
			else if (mgSha != null && !string.Equals(mgSha, text, StringComparison.OrdinalIgnoreCase))
			{
				string item = $"{file}: sha256 MG {mgSha.Substring(0, 12)} / ядро {text.Substring(0, Math.Min(12, text.Length))}";
				if (packBytes)
				{
					list.Add(item);
				}
				else
				{
					list2.Add("раскладка пака разная");
				}
			}
			else if (mgSha == null && text != null)
			{
				list.Add(file + ": MG снимает, ядро кладёт");
			}
			string text3 = WorldCoreShadow.PlanText(r, "content.xml");
			if (text3 != null)
			{
				if (live != null && live.Files.TryGetValue("content.xml", out byte[] value))
				{
					string text4 = WorldCoreShadow.ListDiff("content.xml", WorldCoreShadow.ContentDigest(WorldCoreShadow.DecodeXml(value), Ours), WorldCoreShadow.ContentDigest(text3.TrimStart('\ufeff'), Ours));
					if (text4 != null)
					{
						list.Add(text4);
					}
				}
				else
				{
					list2.Add("content.xml не прочитан");
				}
			}
			else
			{
				list2.Add("content.xml ядро не меняет");
			}
			string text5 = extra?.Invoke(r);
			if (text5 != null)
			{
				list.Add(text5);
			}
			string mg = ((mgSha == null) ? "снять" : $"{file} {mgPack.Length} Б {mgSha.Substring(0, 12)}");
			string core = ((text != null) ? (file + " " + text.Substring(0, Math.Min(12, text.Length))) : (flag ? "снять" : "без пака"));
			return new WorldCoreShadow.Cmp(mg, core, (list.Count == 0) ? null : string.Join("; ", list), (list2.Count == 0) ? "pack+content" : string.Join(",", list2));
		}, updateRpf);
		bool Ours(string f)
		{
			if (!f.Contains(folder + "/", StringComparison.OrdinalIgnoreCase))
			{
				return f.Contains(folder + "\\", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
	}
}
