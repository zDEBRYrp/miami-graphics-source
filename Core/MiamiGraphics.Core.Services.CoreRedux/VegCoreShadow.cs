using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.Vegetation.Build;
using MiamiGraphics.Core.Services.Vegetation.Contract;
using MiamiGraphics.Core.Services.Vegetation.Data;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class VegCoreShadow
{
	private static readonly object Gate = new object();

	private static readonly List<Task> Running = new List<Task>();

	private static string? _tripped;

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(2.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_veg_shadow");

	public static string? TrippedBy
	{
		get
		{
			lock (Gate)
			{
				return _tripped;
			}
		}
	}

	public static bool Off
	{
		get
		{
			if (VegCoreShadowSwitch.DisabledReason() == null)
			{
				return TrippedBy != null;
			}
			return true;
		}
	}

	internal static byte[] PlanJson(VegetationPlan plan, VegetationInventory inv)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (Utf8JsonWriter utf8JsonWriter = new Utf8JsonWriter(memoryStream, new JsonWriterOptions
		{
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
		}))
		{
			utf8JsonWriter.WriteStartObject();
			utf8JsonWriter.WriteNumber("schema", 1);
			utf8JsonWriter.WriteString("signature", plan.Signature);
			utf8JsonWriter.WritePropertyName("project");
			using (JsonDocument jsonDocument = JsonDocument.Parse(VegetationProject.Serialize(plan.Project)))
			{
				jsonDocument.RootElement.WriteTo(utf8JsonWriter);
			}
			utf8JsonWriter.WriteString("inventorySha256", inv.Sha256);
			utf8JsonWriter.WriteStartArray("jobs");
			foreach (VegJob job in plan.Jobs)
			{
				Job(utf8JsonWriter, job);
			}
			utf8JsonWriter.WriteEndArray();
			utf8JsonWriter.WriteStartArray("missing");
			foreach (VegJob item in plan.Missing)
			{
				Job(utf8JsonWriter, item);
			}
			utf8JsonWriter.WriteEndArray();
			utf8JsonWriter.WriteEndObject();
		}
		return memoryStream.ToArray();
	}

	private static void Strs(Utf8JsonWriter w, string name, IReadOnlyList<string>? list)
	{
		if (list == null)
		{
			return;
		}
		w.WriteStartArray(name);
		foreach (string item in list)
		{
			w.WriteStringValue(item);
		}
		w.WriteEndArray();
	}

	private static void Job(Utf8JsonWriter w, VegJob j)
	{
		w.WriteStartObject();
		w.WriteString("kind", j.Kind.ToString());
		w.WriteString("name", j.Name);
		if (j.District != null)
		{
			w.WriteString("district", j.District);
		}
		VegPlace? place = j.Place;
		if (place.HasValue)
		{
			VegPlace valueOrDefault = place.GetValueOrDefault();
			w.WriteStartObject("place");
			w.WriteNumber("cx", valueOrDefault.Cx);
			w.WriteNumber("cy", valueOrDefault.Cy);
			w.WriteNumber("minX", valueOrDefault.MinX);
			w.WriteNumber("minY", valueOrDefault.MinY);
			w.WriteNumber("maxX", valueOrDefault.MaxX);
			w.WriteNumber("maxY", valueOrDefault.MaxY);
			w.WriteEndObject();
		}
		VegLeafEdit leaves = j.Leaves;
		if ((object)leaves != null)
		{
			w.WriteStartObject("leaves");
			Strs(w, "textures", leaves.Textures);
			w.WriteString("group", leaves.Group);
			if (leaves.Species != null)
			{
				w.WriteString("species", leaves.Species);
			}
			w.WriteEndObject();
		}
		Strs(w, "cards", j.Cards);
		Strs(w, "hedges", j.Hedges);
		Strs(w, "hedgePalettes", j.HedgePalettes);
		if (j.TreePalettes)
		{
			w.WriteBoolean("treePalettes", value: true);
		}
		if (j.Green != null)
		{
			w.WriteStartArray("green");
			foreach (VegGreenTexture item in j.Green)
			{
				w.WriteStartObject();
				w.WriteString("texture", item.Texture);
				w.WriteNumber("image", item.Image);
				w.WriteBoolean("tint", item.Tint);
				w.WriteEndObject();
			}
			w.WriteEndArray();
		}
		if (j.Distant != null)
		{
			w.WriteString("distant", j.Distant);
		}
		Strs(w, "lawns", j.Lawns);
		Strs(w, "palettes", j.Palettes);
		Strs(w, "plants", j.Plants);
		if (j.GrassArea != null)
		{
			w.WriteString("grassArea", j.GrassArea);
		}
		if (j.PlantArea != null)
		{
			w.WriteString("plantArea", j.PlantArea);
		}
		VegGrassEdit grass = j.Grass;
		if ((object)grass != null)
		{
			w.WriteStartObject("grass");
			w.WriteBoolean("flowers", grass.Flowers);
			w.WriteBoolean("colour", grass.Colour);
			w.WriteNumber("density", grass.Density);
			w.WriteNumber("height", grass.Height);
			w.WriteNumber("reach", grass.Reach);
			w.WriteEndObject();
		}
		Strs(w, "parts", j.Parts);
		w.WriteString("look", j.Look);
		w.WriteString("spec", j.Spec);
		w.WriteEndObject();
	}

	internal static bool NeedsGreen(VegJob j)
	{
		if (j.Kind != VegJobKind.Stub)
		{
			IReadOnlyList<VegGreenTexture> green = j.Green;
			if (green == null || green.Count <= 0)
			{
				if (j.Distant != null)
				{
					return j.District != "city";
				}
				return false;
			}
		}
		return true;
	}

	public static void Plan(VegetationPlan plan, VegetationInventory inv, long mgMs)
	{
		try
		{
			if (Off)
			{
				return;
			}
			byte[] json = PlanJson(plan, inv);
			List<(string Name, string Kind, string Parts)> jobs = plan.Jobs.Select((VegJob j) => (Name: j.Name, Kind: j.Kind.ToString().ToLowerInvariant(), Parts: string.Join(",", j.Parts))).ToList();
			int needs = Enumerable.Count(plan.Jobs, NeedsGreen);
			int missing = plan.Missing.Count;
			Dictionary<string, int> byKind = (from j in plan.Jobs
				group j by j.Kind.ToString().ToLowerInvariant()).ToDictionary((IGrouping<string, VegJob> g) => g.Key, (IGrouping<string, VegJob> g) => g.Count());
			string signature = plan.Signature;
			string invSha = inv.Sha256;
			Task task = Task.Run(async () =>
			{
				WorldShadowRecord rec = new WorldShadowRecord
				{
					Area = "veg",
					Op = "veg.plan",
					Name = $"jobs={jobs.Count} missing={missing}",
					MgMs = mgMs
				};
				string dir = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
				try
				{
					MgCoreLoadResult mgCoreLoadResult = _load();
					MgCore core = mgCoreLoadResult.Core;
					if (core == null)
					{
						rec.Result = "core_unavailable";
						rec.Key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
						rec.Detail = mgCoreLoadResult.Message;
						Trip(rec.Key, mgCoreLoadResult.Message);
					}
					else
					{
						rec.CoreVersion = CoreReduxDll.BuildOf(core);
						Directory.CreateDirectory(dir);
						string text = Path.Combine(dir, "plan.json");
						File.WriteAllBytes(text, json);
						using CancellationTokenSource cts = new CancellationTokenSource(Timeout);
						Stopwatch sw = Stopwatch.StartNew();
						MgCoreResult mgCoreResult = await core.RunAsync("veg.plan", new Dictionary<string, object>
						{
							["plan"] = text,
							["limit"] = Math.Max(1, jobs.Count)
						}, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
						rec.CoreMs = sw.ElapsedMilliseconds;
						if (!mgCoreResult.Ok)
						{
							rec.Result = "core_refused";
							rec.Key = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
							rec.Detail = mgCoreResult.Error?.Message;
							return;
						}
						JsonElement e = mgCoreResult.Result;
						List<string> list = new List<string>();
						if (S("signature") != signature)
						{
							list.Add("signature C# " + signature + ", ядро " + S("signature"));
						}
						if (!string.Equals(S("inventory_sha256"), invSha, StringComparison.OrdinalIgnoreCase))
						{
							list.Add("inventory_sha256");
						}
						if (N("jobs") != jobs.Count)
						{
							list.Add($"jobs C# {jobs.Count}, ядро {N("jobs")}");
						}
						if (N("needs_green") != needs)
						{
							list.Add($"needs_green C# {needs}, ядро {N("needs_green")}");
						}
						if (N("missing_total") != missing)
						{
							list.Add($"missing_total C# {missing}, ядро {N("missing_total")}");
						}
						Dictionary<string, int> dictionary = ((e.TryGetProperty("by_kind", out var value) && value.ValueKind == JsonValueKind.Object) ? value.EnumerateObject().ToDictionary((JsonProperty p) => p.Name, (JsonProperty p) => p.Value.GetInt32()) : new Dictionary<string, int>());
						foreach (string item in byKind.Keys.Union(dictionary.Keys))
						{
							if (byKind.GetValueOrDefault(item) != dictionary.GetValueOrDefault(item))
							{
								list.Add($"by_kind.{item} C# {byKind.GetValueOrDefault(item)}, ядро {dictionary.GetValueOrDefault(item)}");
							}
						}
						if (e.TryGetProperty("names", out var value2) && value2.ValueKind == JsonValueKind.Array)
						{
							int num = 0;
							foreach (JsonElement item2 in value2.EnumerateArray())
							{
								if (num >= jobs.Count || list.Count > 12)
								{
									break;
								}
								string text2 = item2.GetProperty("name").GetString();
								string text3 = item2.GetProperty("kind").GetString();
								string text4 = ((item2.TryGetProperty("parts", out var value3) && value3.ValueKind == JsonValueKind.Array) ? string.Join(",", from x in value3.EnumerateArray()
									select x.GetString()) : "");
								(string, string, string) tuple = jobs[num];
								if (text2 != tuple.Item1 || text3 != tuple.Item2 || text4 != tuple.Item3)
								{
									list.Add($"#{num}: C# {tuple.Item1}/{tuple.Item2}/{tuple.Item3}, ядро {text2}/{text3}/{text4}");
								}
								num++;
							}
						}
						rec.Mg = $"jobs={jobs.Count} needs_green={needs} missing={missing} " + string.Join(" ", from x in byKind
							orderby x.Key
							select $"{x.Key}={x.Value}");
						rec.Core = $"jobs={N("jobs")} needs_green={N("needs_green")} missing={N("missing_total")} " + string.Join(" ", from x in dictionary
							orderby x.Key
							select $"{x.Key}={x.Value}");
						rec.Result = ((list.Count == 0) ? "equal" : "diff");
						if (list.Count > 0)
						{
							rec.Detail = string.Join("; ", list);
						}
						long N(string k)
						{
							if (!e.TryGetProperty(k, out var value4) || value4.ValueKind != JsonValueKind.Number)
							{
								return -1L;
							}
							return value4.GetInt64();
						}
						string? S(string k)
						{
							if (!e.TryGetProperty(k, out var value4) || value4.ValueKind != JsonValueKind.String)
							{
								return null;
							}
							return value4.GetString();
						}
					}
				}
				catch (OperationCanceledException)
				{
					rec.Result = "timeout";
					rec.Key = "veg.timeout";
				}
				catch (Exception ex2)
				{
					rec.Result = "error";
					rec.Key = "veg.exception";
					rec.Detail = ex2.GetType().Name + ": " + ex2.Message;
				}
				finally
				{
					try
					{
						if (Directory.Exists(dir))
						{
							Directory.Delete(dir, recursive: true);
						}
					}
					catch
					{
					}
					CoreShadowJournal.Veg.Write(rec.ToLogLine(), rec.ToJson());
				}
			});
			lock (Gate)
			{
				Running.Add(task);
			}
			task.ContinueWith((Task _) =>
			{
				lock (Gate)
				{
					Running.Remove(task);
				}
			}, TaskScheduler.Default);
		}
		catch
		{
		}
	}

	public static Task DrainAsync()
	{
		lock (Gate)
		{
			return Task.WhenAll(Running.ToArray());
		}
	}

	private static void Trip(string key, string? detail)
	{
		bool flag;
		lock (Gate)
		{
			flag = _tripped == null;
			if (flag)
			{
				_tripped = key;
			}
		}
		if (flag)
		{
			try
			{
				Console.WriteLine("[MgCore] veg: сверка растительности выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		lock (Gate)
		{
			_tripped = null;
		}
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromMinutes(2.0);
	}
}
