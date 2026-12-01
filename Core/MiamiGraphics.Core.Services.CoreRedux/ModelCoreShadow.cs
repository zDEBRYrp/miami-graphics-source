using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ImageMagick;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class ModelCoreShadow
{
	internal sealed record GlbStats(long Vertices, long Indices, int Primitives, int Materials, int Images, double[]? Box, double[]? Uv)
	{
		public override string ToString()
		{
			return $"vertices={Vertices} indices={Indices} primitives={Primitives} materials={Materials} images={Images}" + ((Box == null) ? "" : (" box=[" + string.Join(",", Box.Select(F)) + "]")) + ((Uv == null) ? "" : (" uv=[" + string.Join(",", Uv.Select(F)) + "]"));
		}

		public static GlbStats Read(string path)
		{
			byte[] array = File.ReadAllBytes(path);
			byte[] array2 = null;
			string json;
			if (array.Length >= 20 && array[0] == 103 && array[1] == 108 && array[2] == 84 && array[3] == 70)
			{
				int num = BitConverter.ToInt32(array, 12);
				json = Encoding.UTF8.GetString(array, 20, num);
				int num2 = 20 + num;
				if (num2 + 8 <= array.Length)
				{
					int num3 = BitConverter.ToInt32(array, num2);
					array2 = new byte[num3];
					Buffer.BlockCopy(array, num2 + 8, array2, 0, Math.Min(num3, array.Length - num2 - 8));
				}
			}
			else
			{
				json = Encoding.UTF8.GetString(array);
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			JsonElement root = jsonDocument.RootElement;
			JsonElement jsonElement = (root.TryGetProperty("accessors", out var value) ? value : default(JsonElement));
			long num4 = 0L;
			long num5 = 0L;
			int num6 = 0;
			double[] array3 = null;
			double[] array4 = null;
			if (root.TryGetProperty("meshes", out var value2))
			{
				foreach (JsonElement item in value2.EnumerateArray())
				{
					foreach (JsonElement item2 in item.GetProperty("primitives").EnumerateArray())
					{
						num6++;
						JsonElement property = item2.GetProperty("attributes");
						if (property.TryGetProperty("POSITION", out var value3))
						{
							JsonElement jsonElement2 = jsonElement[value3.GetInt32()];
							num4 += jsonElement2.GetProperty("count").GetInt64();
							if (jsonElement2.TryGetProperty("min", out var value4) && jsonElement2.TryGetProperty("max", out var value5) && value4.GetArrayLength() >= 3)
							{
								if (array3 == null)
								{
									array3 = new double[6]
									{
										double.MaxValue,
										double.MaxValue,
										double.MaxValue,
										double.MinValue,
										double.MinValue,
										double.MinValue
									};
								}
								for (int i = 0; i < 3; i++)
								{
									array3[i] = Math.Min(array3[i], value4[i].GetDouble());
									array3[i + 3] = Math.Max(array3[i + 3], value5[i].GetDouble());
								}
							}
						}
						if (item2.TryGetProperty("indices", out var value6))
						{
							num5 += jsonElement[value6.GetInt32()].GetProperty("count").GetInt64();
						}
						if (array2 == null || !property.TryGetProperty("TEXCOORD_0", out var value7))
						{
							continue;
						}
						double[] array5 = UvBounds(root, jsonElement[value7.GetInt32()], array2);
						if (array5 != null)
						{
							if (array4 == null)
							{
								array4 = new double[4]
								{
									double.MaxValue,
									double.MaxValue,
									double.MinValue,
									double.MinValue
								};
							}
							array4[0] = Math.Min(array4[0], array5[0]);
							array4[1] = Math.Min(array4[1], array5[1]);
							array4[2] = Math.Max(array4[2], array5[2]);
							array4[3] = Math.Max(array4[3], array5[3]);
						}
					}
				}
			}
			return new GlbStats(num4, num5, num6, Len("materials"), Len("images"), array3, array4);
			int Len(string k)
			{
				if (!root.TryGetProperty(k, out var value8) || value8.ValueKind != JsonValueKind.Array)
				{
					return 0;
				}
				return value8.GetArrayLength();
			}
		}

		private static double[]? UvBounds(JsonElement root, JsonElement a, byte[] bin)
		{
			if (a.GetProperty("componentType").GetInt32() != 5126 || a.GetProperty("type").GetString() != "VEC2")
			{
				return null;
			}
			if (!a.TryGetProperty("bufferView", out var value))
			{
				return null;
			}
			JsonElement value2 = root.GetProperty("bufferViews");
			JsonElement jsonElement = value2[value.GetInt32()];
			if (jsonElement.TryGetProperty("extensions", out value2))
			{
				return null;
			}
			int num = (jsonElement.TryGetProperty("byteOffset", out var value3) ? value3.GetInt32() : 0) + (a.TryGetProperty("byteOffset", out var value4) ? value4.GetInt32() : 0);
			int num2 = (jsonElement.TryGetProperty("byteStride", out var value5) ? value5.GetInt32() : 8);
			long @int = a.GetProperty("count").GetInt64();
			double[] array = new double[4]
			{
				double.MaxValue,
				double.MaxValue,
				double.MinValue,
				double.MinValue
			};
			for (long num3 = 0L; num3 < @int; num3++)
			{
				long num4 = num + num3 * num2;
				if (num4 + 8 > bin.Length)
				{
					return null;
				}
				double val = BitConverter.ToSingle(bin, (int)num4);
				double val2 = BitConverter.ToSingle(bin, (int)num4 + 4);
				array[0] = Math.Min(array[0], val);
				array[1] = Math.Min(array[1], val2);
				array[2] = Math.Max(array[2], val);
				array[3] = Math.Max(array[3], val2);
			}
			if (@int <= 0)
			{
				return null;
			}
			return array;
		}

		public static void Compare(GlbStats a, GlbStats b, List<string> diffs)
		{
			if (a.Vertices != b.Vertices)
			{
				diffs.Add($"вершин C# {a.Vertices}, ядро {b.Vertices}");
			}
			if (a.Indices != b.Indices)
			{
				diffs.Add($"индексов C# {a.Indices}, ядро {b.Indices}");
			}
			if (a.Materials != b.Materials)
			{
				diffs.Add($"материалов C# {a.Materials}, ядро {b.Materials}");
			}
			if (a.Images != b.Images)
			{
				diffs.Add($"картинок C# {a.Images}, ядро {b.Images}");
			}
			if (!Near(a.Box, b.Box))
			{
				diffs.Add("рамка вершин C# " + Arr(a.Box) + ", ядро " + Arr(b.Box));
			}
			if (a.Uv != null && b.Uv != null && !Near(a.Uv, b.Uv))
			{
				diffs.Add("границы UV C# " + Arr(a.Uv) + ", ядро " + Arr(b.Uv));
			}
		}

		private static bool Near(double[]? a, double[]? b)
		{
			if (a == null || b == null)
			{
				if (a == null)
				{
					return b == null;
				}
				return false;
			}
			if (a.Length != b.Length)
			{
				return false;
			}
			for (int i = 0; i < a.Length; i++)
			{
				if (Math.Abs(a[i] - b[i]) > 0.001 * Math.Max(1.0, Math.Abs(a[i])))
				{
					return false;
				}
			}
			return true;
		}

		private static string Arr(double[]? a)
		{
			if (a != null)
			{
				return "[" + string.Join(",", a.Select(F)) + "]";
			}
			return "нет";
		}
	}

	internal const int MaxPending = 32;

	internal const long MaxInput = 268435456L;

	private static readonly SemaphoreSlim Slots = new SemaphoreSlim(1);

	private static readonly object Gate = new object();

	private static readonly List<Task> Running = new List<Task>();

	private static string? _tripped;

	private static int _pending;

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(3.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_model_shadow");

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

	private static bool Off(string op)
	{
		if (ModelCoreShadowSwitch.DisabledReason(op) == null)
		{
			return TrippedBy != null;
		}
		return true;
	}

	public static void Glb(string name, string kind, byte[]? model, IReadOnlyList<byte[]>? ytds, string? mgOut, bool mgOk, string? mgError, YdrToGltfConverter.ConvertReport? report, long mgMs)
	{
		try
		{
			if (Off("model.glb") || model == null || model.Length <= 0 || model.LongLength > 268435456)
			{
				return;
			}
			model = model.ToArray();
			List<byte[]> ytdCopy = ytds?.Where((byte[] y) => y != null && y.Length > 0).Select((byte[] y) => y.ToArray()).ToList();
			GlbStats mg = null;
			string mgReadError = null;
			if (mgOk && mgOut != null && File.Exists(mgOut))
			{
				try
				{
					mg = GlbStats.Read(mgOut);
				}
				catch (Exception ex)
				{
					mgReadError = ex.Message;
				}
			}
			int[] rep = ((report == null) ? null : new int[5] { report.EmbeddedTextures, report.ExternalAdded, report.ExternalShadowed, report.SalvagedDiffuse, report.MissingDiffuse });
			Launch("model.glb", name, mgMs, mgOk ? mgError : (mgError ?? "C# не собрал GLB"), (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["model"] = Put(dir, "model." + kind, model),
					["kind"] = kind,
					["out"] = Path.Combine(dir, "out.glb"),
					["layout"] = "parity"
				};
				if (ytdCopy != null && ytdCopy.Count > 0)
				{
					dictionary["ytds"] = ytdCopy.Select((byte[] y, int i) => Put(dir, $"ext{i}.ytd", y)).ToArray();
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				if ((object)mg == null)
				{
					throw new InvalidOperationException("GLB C# не прочитан: " + mgReadError);
				}
				GlbStats glbStats = GlbStats.Read(r.GetProperty("out").GetString());
				List<string> list = new List<string>();
				GlbStats.Compare(mg, glbStats, list);
				Num(r, "vertices", glbStats.Vertices, "ответ ядра vertices", list);
				Num(r, "indices", glbStats.Indices, "ответ ядра indices", list);
				if (rep != null)
				{
					string[] array = new string[5] { "embedded_textures", "external_added", "external_shadowed", "salvaged_diffuse", "missing_diffuse" };
					for (int i = 0; i < array.Length; i++)
					{
						Num(r, array[i], rep[i], array[i], list);
					}
				}
				rec.Mg = mg.ToString();
				rec.Core = glbStats?.ToString() + $" bytes={Int(r, "bytes")}";
				return list;
			});
		}
		catch
		{
		}
	}

	public static void GlbFromFiles(string modelPath, IReadOnlyList<string>? ytdPaths, string? mgOut, bool mgOk, string? mgError, YdrToGltfConverter.ConvertReport? report, long mgMs)
	{
		try
		{
			if (!Off("model.glb") && File.Exists(modelPath) && new FileInfo(modelPath).Length <= 268435456)
			{
				List<byte[]> ytds = ytdPaths?.Where(File.Exists).Select(File.ReadAllBytes).ToList();
				Glb(Path.GetFileName(modelPath), "ydr", File.ReadAllBytes(modelPath), ytds, mgOut, mgOk, mgError, report, mgMs);
			}
		}
		catch
		{
		}
	}

	public static void Cover(string glbPath, string mgOut, int width, int height, bool mgOk, long mgMs)
	{
		try
		{
			if (Off("model.cover") || !File.Exists(glbPath) || new FileInfo(glbPath).Length > 268435456)
			{
				return;
			}
			byte[] glb = File.ReadAllBytes(glbPath);
			string format = (mgOut.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) ? "webp" : "png");
			(int W, int H, long Bytes)? mg = null;
			if (mgOk && File.Exists(mgOut))
			{
				try
				{
					MagickImageInfo magickImageInfo = new MagickImageInfo(mgOut);
					mg = ((int)magickImageInfo.Width, (int)magickImageInfo.Height, new FileInfo(mgOut).Length);
				}
				catch
				{
				}
			}
			Launch("model.cover", Path.GetFileName(glbPath), mgMs, mgOk ? null : "C# не снял обложку", (string dir) => new Dictionary<string, object>
			{
				["glb"] = Put(dir, "model.glb", glb),
				["out"] = Path.Combine(dir, "cover." + format),
				["width"] = width,
				["height"] = height,
				["format"] = format
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				if (!File.Exists(r.GetProperty("out").GetString()))
				{
					list.Add("файла ядра нет");
				}
				int num = (int)Int(r, "width");
				int num2 = (int)Int(r, "height");
				if (!mg.HasValue)
				{
					list.Add("кадр C# не прочитан");
				}
				else if (mg.Value.W != num || mg.Value.H != num2)
				{
					list.Add($"размер C# {mg.Value.W}x{mg.Value.H}, ядро {num}x{num2}");
				}
				rec.Mg = ((!mg.HasValue) ? null : $"{mg.Value.W}x{mg.Value.H} bytes={mg.Value.Bytes}");
				rec.Core = $"{num}x{num2} bytes={Int(r, "bytes")} triangles={Int(r, "triangles")}";
				long num3 = Int(r, "unreadable_textures");
				if (num3 > 0)
				{
					rec.Note = $"unreadable_textures={num3}";
				}
				return list;
			});
		}
		catch
		{
		}
	}

	public static void Scale(string fileName, byte[]? input, float scale, WeaponModelScaler.Outcome? mg, string? mgError, long mgMs)
	{
		try
		{
			if (Off("model.scale") || input == null || input.Length <= 0 || input.LongLength > 268435456 || !fileName.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || !WeaponModelScaler.IsMeaningful(scale))
			{
				return;
			}
			input = input.ToArray();
			byte[] mgBytes = (((object)mg != null && mg.Changed) ? mg.Bytes.ToArray() : null);
			Launch("model.scale", fileName + " x" + scale.ToString("0.###", CultureInfo.InvariantCulture), mgMs, ((object)mg == null) ? (mgError ?? "C# не отработал") : null, (string dir) => new Dictionary<string, object>
			{
				["model"] = Put(dir, fileName, input),
				["out"] = Path.Combine(dir, "core_" + fileName),
				["scale"] = (double)scale
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				bool flag = r.TryGetProperty("changed", out var value) && value.ValueKind == JsonValueKind.True;
				long num = Int(r, "vertices");
				long num2 = Int(r, "bones");
				long num3 = Int(r, "composite_bvh");
				if (flag != mg.Changed)
				{
					list.Add($"changed C# {mg.Changed}, ядро {flag}");
				}
				if (flag && mg.Changed)
				{
					if (num != mg.Vertices)
					{
						list.Add($"vertices C# {mg.Vertices}, ядро {num}");
					}
					if (num2 != mg.Bones)
					{
						list.Add($"bones C# {mg.Bones}, ядро {num2}");
					}
				}
				rec.Mg = $"changed={mg.Changed} vertices={mg.Vertices} bones={mg.Bones}" + ((mg.Note == null) ? "" : (" note=" + mg.Note));
				rec.Core = $"changed={flag} vertices={num} bones={num2} composite_bvh={num3}";
				if (num3 > 0)
				{
					rec.Note = $"composite_bvh={num3} (известное отличие: рамка BVH ядра = рамка коллизии)";
				}
				return (flag && mgBytes != null) ? InfoCompare(rec, list, r.GetProperty("out").GetString(), mgBytes, fileName) : Task.FromResult(list);
			});
		}
		catch
		{
		}
	}

	private static async Task<List<string>> InfoCompare(WorldShadowRecord rec, List<string> diffs, string coreOut, byte[] mgBytes, string fileName)
	{
		string value = Put(Path.GetDirectoryName(coreOut), "mg_" + fileName, mgBytes);
		MgCore core = _load().Core;
		using CancellationTokenSource cts = new CancellationTokenSource(Timeout);
		MgCoreResult a = await core.RunAsync("model.info", new Dictionary<string, object> { ["model"] = value }, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
		MgCoreResult mgCoreResult = await core.RunAsync("model.info", new Dictionary<string, object> { ["model"] = coreOut }, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
		if (!a.Ok || !mgCoreResult.Ok)
		{
			diffs.Add("model.info: C# " + (a.Ok ? "ok" : a.Error?.Key) + ", ядро " + (mgCoreResult.Ok ? "ok" : mgCoreResult.Error?.Key));
			return diffs;
		}
		JsonDiff(a.Result, mgCoreResult.Result, "info", diffs, 12);
		return diffs;
	}

	internal static void JsonDiff(JsonElement a, JsonElement b, string path, List<string> diffs, int max)
	{
		if (diffs.Count >= max || path.EndsWith(".ms", StringComparison.Ordinal))
		{
			return;
		}
		if (a.ValueKind != b.ValueKind)
		{
			diffs.Add($"{path}: {Short(a)} / {Short(b)}");
			return;
		}
		switch (a.ValueKind)
		{
		case JsonValueKind.Object:
		{
			foreach (string item in (from p in a.EnumerateObject()
				select p.Name).Union(from p in b.EnumerateObject()
				select p.Name).ToList())
			{
				bool flag = a.TryGetProperty(item, out var value);
				bool flag2 = b.TryGetProperty(item, out var value2);
				if (flag != flag2)
				{
					diffs.Add(path + "." + item + ": " + (flag ? "только C#" : "только ядро"));
					if (diffs.Count >= max)
					{
						break;
					}
				}
				else
				{
					JsonDiff(value, value2, path + "." + item, diffs, max);
				}
			}
			break;
		}
		case JsonValueKind.Array:
		{
			int arrayLength = a.GetArrayLength();
			int arrayLength2 = b.GetArrayLength();
			if (arrayLength != arrayLength2)
			{
				diffs.Add($"{path}: длина {arrayLength} / {arrayLength2}");
				break;
			}
			for (int i = 0; i < arrayLength; i++)
			{
				if (diffs.Count >= max)
				{
					break;
				}
				JsonDiff(a[i], b[i], $"{path}[{i}]", diffs, max);
			}
			break;
		}
		case JsonValueKind.Number:
		{
			double num = a.GetDouble();
			double num2 = b.GetDouble();
			if (Math.Abs(num - num2) > 0.001 * Math.Max(1.0, Math.Max(Math.Abs(num), Math.Abs(num2))))
			{
				diffs.Add($"{path}: {F(num)} / {F(num2)}");
			}
			break;
		}
		default:
			if (a.GetRawText() != b.GetRawText())
			{
				diffs.Add($"{path}: {Short(a)} / {Short(b)}");
			}
			break;
		}
	}

	private static string Short(JsonElement e)
	{
		string rawText = e.GetRawText();
		if (rawText.Length <= 60)
		{
			return rawText;
		}
		return rawText.Substring(0, 60) + "…";
	}

	private static void Launch(string op, string name, long mgMs, string? mgError, Func<string, Dictionary<string, object?>> args, Func<JsonElement, WorldShadowRecord, List<string>> compare)
	{
		Launch(op, name, mgMs, mgError, args, (JsonElement r, WorldShadowRecord rec) => Task.FromResult(compare(r, rec)));
	}

	private static void Launch(string op, string name, long mgMs, string? mgError, Func<string, Dictionary<string, object?>> args, Func<JsonElement, WorldShadowRecord, Task<List<string>>> compare)
	{
		if (Interlocked.Increment(ref _pending) > 32)
		{
			Interlocked.Decrement(ref _pending);
			Write(new WorldShadowRecord
			{
				Area = "model",
				Op = op,
				Name = name,
				Result = "skipped",
				Key = "model.busy",
				MgMs = mgMs
			});
			return;
		}
		Task task = Task.Run(async () =>
		{
			WorldShadowRecord rec = new WorldShadowRecord
			{
				Area = "model",
				Op = op,
				Name = name,
				MgMs = mgMs,
				MgError = mgError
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
					await Slots.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
					try
					{
						Directory.CreateDirectory(dir);
						Dictionary<string, object> args2 = args(dir);
						using CancellationTokenSource cts = new CancellationTokenSource(Timeout);
						Stopwatch sw = Stopwatch.StartNew();
						MgCoreResult mgCoreResult;
						try
						{
							mgCoreResult = await core.RunAsync(op, args2, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
						}
						catch (OperationCanceledException)
						{
							rec.CoreMs = sw.ElapsedMilliseconds;
							rec.Result = "timeout";
							rec.Key = "model.timeout";
							return;
						}
						rec.CoreMs = sw.ElapsedMilliseconds;
						if (!mgCoreResult.Ok)
						{
							rec.Key = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
							rec.Detail = mgCoreResult.Error?.Message;
							rec.Result = ((mgError != null) ? "both_refused" : "core_refused");
							return;
						}
						if (mgError != null)
						{
							rec.Result = "mg_failed";
							return;
						}
						List<string> list = await compare(mgCoreResult.Result, rec).ConfigureAwait(continueOnCapturedContext: false);
						rec.Result = ((list.Count == 0) ? "equal" : "diff");
						if (list.Count > 0)
						{
							rec.Detail = string.Join("; ", list);
						}
					}
					finally
					{
						Slots.Release();
					}
				}
			}
			catch (Exception ex2)
			{
				rec.Result = "error";
				rec.Key = "model.exception";
				rec.Detail = ex2.GetType().Name + ": " + ex2.Message;
			}
			finally
			{
				Interlocked.Decrement(ref _pending);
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
				Write(rec);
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

	private static long Int(JsonElement r, string k)
	{
		if (!r.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var value2))
		{
			return -1L;
		}
		return value2;
	}

	private static void Num(JsonElement r, string k, long want, string label, List<string> diffs)
	{
		long num = Int(r, k);
		if (num >= 0 && num != want)
		{
			diffs.Add($"{label}: C# {want}, ядро {num}");
		}
	}

	private static string F(double v)
	{
		return v.ToString("0.####", CultureInfo.InvariantCulture);
	}

	private static string Put(string dir, string name, byte[] bytes)
	{
		string text = Path.Combine(dir, name);
		File.WriteAllBytes(text, bytes);
		return text;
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
				Console.WriteLine("[MgCore] model: тень моделей выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	private static void Write(WorldShadowRecord rec)
	{
		CoreShadowJournal.Model.Write(rec.ToLogLine(), rec.ToJson());
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		lock (Gate)
		{
			_tripped = null;
		}
		Interlocked.Exchange(ref _pending, 0);
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromMinutes(3.0);
	}
}
