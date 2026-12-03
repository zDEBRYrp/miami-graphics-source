using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class TweaksCoreShadow
{
	internal delegate(bool Ok, T Value) Parser<T>(JsonElement r);

	internal static class Parse
	{
		private static string Kind(JsonElement r)
		{
			if (r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("kind", out var value) || value.ValueKind != JsonValueKind.String)
			{
				return "";
			}
			return value.GetString() ?? "";
		}

		private static JsonElement Value(JsonElement r)
		{
			if (!r.TryGetProperty("value", out var value))
			{
				return default;
			}
			return value;
		}

		public static (bool, bool?) BoolOrNull(JsonElement r)
		{
			string text = Kind(r);
			if (!(text == "null"))
			{
				if (text == "bool")
				{
					JsonValueKind valueKind = Value(r).ValueKind;
					if (valueKind - 5 <= JsonValueKind.Object)
					{
						return (true, Value(r).ValueKind == JsonValueKind.True);
					}
				}
				return (false, null);
			}
			return (true, null);
		}

		public static (bool, bool) Bool(JsonElement r)
		{
			bool flag = Kind(r) == "bool";
			if (flag)
			{
				JsonValueKind valueKind = Value(r).ValueKind;
				bool flag2 = valueKind - 5 <= JsonValueKind.Object;
				flag = flag2;
			}
			if (!flag)
			{
				return (false, false);
			}
			return (true, Value(r).ValueKind == JsonValueKind.True);
		}

		public static (bool, string?) StrOrNull(JsonElement r)
		{
			string text = Kind(r);
			if (!(text == "null"))
			{
				if (text == "str" && Value(r).ValueKind == JsonValueKind.String)
				{
					return (true, Value(r).GetString());
				}
				return (false, null);
			}
			return (true, null);
		}

		public static (bool, byte[]?) BytesOrNull(JsonElement r)
		{
			if (Kind(r) == "null")
			{
				return (true, null);
			}
			var (item, item2) = Bytes(r);
			return (item, item2);
		}

		public static (bool, byte[]) Bytes(JsonElement r)
		{
			if (Kind(r) != "bytes" || !r.TryGetProperty("out", out var value) || value.ValueKind != JsonValueKind.String)
			{
				return (false, null);
			}
			string text = value.GetString();
			if (string.IsNullOrEmpty(text) || !File.Exists(text))
			{
				return (false, null);
			}
			byte[] array = File.ReadAllBytes(text);
			if (r.TryGetProperty("size", out var value2) && value2.TryGetInt64(out var value3) && value3 != array.LongLength)
			{
				return (false, null);
			}
			if (r.TryGetProperty("sha256", out var value4) && value4.ValueKind == JsonValueKind.String && !string.Equals(value4.GetString(), Sha(array), StringComparison.OrdinalIgnoreCase))
			{
				return (false, null);
			}
			return (true, array);
		}
	}

	private sealed record Req(string Tweak, string Op, string Path, byte[]? Live, byte[]? Aux, string? Level, Dictionary<string, byte[]?>? Root);

	internal sealed record Val(string Kind, string? Text, string? File = null)
	{
		public byte[]? Bytes { get; init; }

		public static readonly Val Null = new Val("null", null);

		public static Val Of(bool? v)
		{
			if (v.HasValue)
			{
				return new Val("bool", v.Value ? "true" : "false");
			}
			return Null;
		}

		public static Val Of(bool v)
		{
			return new Val("bool", v ? "true" : "false");
		}

		public static Val Of(byte[]? v)
		{
			if (v != null)
			{
				return new Val("bytes", Sha(v))
				{
					Bytes = v
				};
			}
			return Null;
		}

		public static Val Of(string? v)
		{
			if (v != null)
			{
				return new Val("str", v);
			}
			return Null;
		}

		public static Val Of(IReadOnlyList<string>? v)
		{
			if (v != null)
			{
				return new Val("list", string.Join("\n", v));
			}
			return Null;
		}

		public override string ToString()
		{
			return Kind + ((Text == null) ? "" : (":" + ((Text.Length > 80) ? (Text.Substring(0, 80) + "…") : Text.Replace('\n', '|'))));
		}
	}

	private delegate Task<MgCoreResult> CoreCall(MgCore core);

	internal static class YtdStructure
	{
		public static string? Diff(byte[] a, byte[] b)
		{
			List<string> list = Read(a);
			List<string> list2 = Read(b);
			if (list.Count != list2.Count)
			{
				return $"текстур MG {list.Count}, ядро {list2.Count}";
			}
			foreach (var (text, text2) in list.Zip(list2))
			{
				if (text != text2)
				{
					return "MG " + text + " / ядро " + text2;
				}
			}
			return null;
		}

		private static List<string> Read(byte[] bytes)
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(bytes);
			List<string> list = new List<string>();
			Texture[] array = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
			foreach (Texture texture in array)
			{
				byte[] b = texture.Data?.FullData ?? Array.Empty<byte>();
				list.Add($"{texture.Name}|{texture.NameHash:X8}|{texture.Width}x{texture.Height}|{texture.Format}|{texture.Levels}|{Sha(b).Substring(0, 16)}");
			}
			list.Sort(StringComparer.Ordinal);
			return list;
		}
	}

	internal const long MaxInput = 67108864L;

	internal const int MaxPending = 64;

	private static readonly SemaphoreSlim Slots = new SemaphoreSlim(2);

	private const int MaxSeen = 4000;

	private static readonly object Gate = new object();

	private static string? _tripped;

	private static readonly List<Task> Running = new List<Task>();

	private static readonly HashSet<string> Seen = new HashSet<string>(StringComparer.Ordinal);

	private static int _pending;

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static readonly ConditionalWeakTable<object, string> DonorRoots = new ConditionalWeakTable<object, string>();

	public const string SecondInputFile = "second.bin";

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_tweaks_shadow");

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

	public static bool? Effect(OtherTweaksService.Tweak t, string path, byte[] live)
	{
		return Rule(t, "effect", path, live, null, null, () => t.Effect(path, live), Val.Of, Parse.BoolOrNull);
	}

	public static bool? EffectVs(OtherTweaksService.Tweak t, string path, byte[] live, byte[] vanilla)
	{
		return Rule(t, "effectvs", path, live, vanilla, null, () => t.EffectVs(path, live, vanilla), Val.Of, Parse.BoolOrNull);
	}

	public static byte[] Patch(OtherTweaksService.Tweak t, string path, byte[] live, byte[]? payload)
	{
		return Rule(t, "patch", path, live, payload, null, () => t.Patch(path, live, payload), Val.Of, Parse.Bytes);
	}

	public static byte[] LevelPatch(OtherTweaksService.Tweak t, string path, byte[] live, string? level)
	{
		return Rule(t, "levelpatch", path, live, null, level, () => t.LevelPatch(path, live, level), Val.Of, Parse.Bytes);
	}

	public static byte[] LevelPatchFrom(OtherTweaksService.Tweak t, string path, byte[] live, byte[]? baseBytes, string? level)
	{
		return Rule(t, "levelpatchfrom", path, live, baseBytes, level, () => t.LevelPatchFrom(path, live, baseBytes, level), Val.Of, Parse.Bytes);
	}

	public static string? LevelOf(OtherTweaksService.Tweak t, string path, byte[] live)
	{
		return Rule(t, "levelof", path, live, null, null, () => t.LevelOf(path, live), Val.Of, Parse.StrOrNull);
	}

	public static byte[]? Unpatch(OtherTweaksService.Tweak t, string path, byte[] live, byte[]? reference)
	{
		return Rule(t, "unpatch", path, live, reference, null, () => t.Unpatch(path, live, reference), Val.Of, Parse.BytesOrNull);
	}

	public static bool VanillaLike(OtherTweaksService.Tweak t, string path, byte[] live)
	{
		return Rule(t, "vanillalike", path, live, null, null, () => t.VanillaLike(path, live), (bool v) => Val.Of(v), Parse.Bool);
	}

	public static bool VanillaExcept(OtherTweaksService.Tweak t, string path, byte[] live, byte[] vanilla)
	{
		return Rule(t, "vanillaexcept", path, live, vanilla, null, () => t.VanillaExcept(path, live, vanilla), (bool v) => Val.Of(v), Parse.Bool);
	}

	public static IReadOnlyList<string> ExtraPaths(OtherTweaksService.Tweak t, Func<string, byte[]?> read)
	{
		Dictionary<string, byte[]?> seen = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		Stopwatch stopwatch = Stopwatch.StartNew();
		IReadOnlyList<string> readOnlyList;
		try
		{
			readOnlyList = t.ExtraPaths(Read);
		}
		catch (Exception mgError)
		{
			Shadow(new Req(t.Id, "extra", t.Paths[0], null, null, null, seen), null, mgError, stopwatch.ElapsedMilliseconds);
			throw;
		}
		Shadow(new Req(t.Id, "extra", t.Paths[0], null, null, null, seen), Val.Of(readOnlyList), null, stopwatch.ElapsedMilliseconds);
		return readOnlyList;
		byte[]? Read(string p)
		{
			byte[] array = read(p);
			seen[p] = array;
			return array;
		}
	}

	private static T Rule<T>(OtherTweaksService.Tweak t, string op, string path, byte[] live, byte[]? aux, string? level, Func<T> mg, Func<T, Val> val, Parser<T> parse)
	{
		if (TryRulePrimary(t, op, path, live, aux, level, mg, parse, out var value))
		{
			return value;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		T val2;
		try
		{
			val2 = mg();
		}
		catch (Exception mgError)
		{
			Shadow(new Req(t.Id, op, path, live, aux, level, null), null, mgError, stopwatch.ElapsedMilliseconds);
			throw;
		}
		Shadow(new Req(t.Id, op, path, live, aux, level, null), val(val2), null, stopwatch.ElapsedMilliseconds);
		return val2;
	}

	private static bool TryRulePrimary<T>(OtherTweaksService.Tweak t, string op, string path, byte[]? live, byte[]? aux, string? level, Func<T> mg, Parser<T> parse, out T value)
	{
		value = default;
		string text;
		try
		{
			if (OtherTweaksPrimary.OwnedElsewhere(t, op))
			{
				return false;
			}
			text = OtherTweaksPrimary.FlagOf(t);
			if (!CorePrimary.On(text))
			{
				return false;
			}
		}
		catch
		{
			return false;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		string text2 = "error";
		string op2 = "tweaks.rule";
		string text3 = "tweaks.exception";
		string coreMessage = null;
		bool flag = true;
		string text4 = Path.Combine(Root, "primary_" + Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			try
			{
				if ((live?.LongLength ?? 0) + (aux?.LongLength ?? 0) > 67108864)
				{
					text2 = "refused";
					text3 = "tweaks.input_too_big";
				}
				else
				{
					MgCoreLoadResult mgCoreLoadResult = _load();
					MgCore core = mgCoreLoadResult.Core;
					if (core == null)
					{
						text2 = "unavailable";
						text3 = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
						coreMessage = mgCoreLoadResult.Message;
					}
					else
					{
						Directory.CreateDirectory(text4);
						string value2 = Path.Combine(text4, "out.bin");
						Dictionary<string, object?> args = new Dictionary<string, object>
						{
							["tweak"] = t.Id,
							["op"] = op,
							["path"] = path,
							["live"] = Put(text4, "live.bin", live),
							["aux"] = Put(text4, "second.bin", aux),
							["level"] = level,
							["out"] = value2
						};
						Task<MgCoreResult> task = Task.Run(() => core.RunAsync("tweaks.rule", args));
						if (!task.Wait(Timeout))
						{
							text2 = "refused";
							text3 = "tweaks.timeout";
							string left = text4;
							task.ContinueWith((Task<MgCoreResult> _) =>
							{
								try
								{
									Directory.Delete(left, recursive: true);
								}
								catch
								{
								}
							}, TaskScheduler.Default);
							text4 = "";
						}
						else
						{
							MgCoreResult result = task.Result;
							if (result != null && !result.Ok)
							{
								text2 = "refused";
								text3 = result.Error?.Key ?? $"core.code_{result.Code}";
								coreMessage = result.Error?.Message;
							}
							else
							{
								var (flag2, val) = parse(task.Result.Result);
								if (!flag2)
								{
									text2 = "refused";
									text3 = "tweaks.bad_output";
								}
								else
								{
									value = val;
									text2 = "core";
									text3 = null;
									flag = false;
								}
							}
						}
					}
				}
			}
			catch (Exception ex)
			{
				text2 = "error";
				text3 = "tweaks.exception";
				coreMessage = ex.GetType().Name + ": " + ex.Message;
			}
			if (!flag)
			{
				return true;
			}
			try
			{
				value = mg();
			}
			catch when (((Func<bool>)delegate
			{
				// Could not convert BlockContainer to single expression
				bool flag3 = text2 == "refused" && text3 != null && text3.StartsWith("tweaks.", StringComparison.Ordinal);
				if (flag3)
				{
					bool flag4 = default;
					switch (text3)
					{
					case "tweaks.timeout":
					case "tweaks.bad_output":
					case "tweaks.input_too_big":
					case "tweaks.exception":
					case "tweaks.not_ported":
						flag4 = true;
						break;
					default:
						flag4 = false;
						break;
					}
					flag3 = !flag4;
				}
				return flag3;
			}).Invoke())
			{
				text2 = "core";
				throw;
			}
			return true;
		}
		finally
		{
			CorePrimary.Log(text, op2, text2, text3, stopwatch.ElapsedMilliseconds, null, coreMessage);
			if (text4.Length > 0)
			{
				try
				{
					if (Directory.Exists(text4))
					{
						Directory.Delete(text4, recursive: true);
					}
				}
				catch
				{
				}
			}
		}
	}

	private static void Shadow(Req q, Val? mg, Exception? mgError, long mgMs)
	{
		try
		{
			if (TweaksCoreShadowSwitch.TweaksDisabledReason() != null || TrippedBy != null)
			{
				return;
			}
			string key = "tweaks.rule|" + q.Tweak + "|" + q.Op + "|" + q.Path + "|" + Sha(q.Live) + "|" + Sha(q.Aux) + "|" + q.Level + "|" + ((q.Root == null) ? "" : string.Join(",", from kv in q.Root.OrderBy((KeyValuePair<string, byte[]> kv) => kv.Key, StringComparer.OrdinalIgnoreCase)
				select kv.Key + ":" + Sha(kv.Value)));
			if ((q.Live?.LongLength ?? 0) + (q.Aux?.LongLength ?? 0) > 67108864)
			{
				return;
			}
			Launch("tweaks.rule", q.Tweak + ":" + q.Op + " " + q.Path, key, mgMs, mg, mgError, (string dir) =>
			{
				string live = Put(dir, "live.bin", q.Live);
				string aux = Put(dir, "second.bin", q.Aux);
				string root = null;
				if (q.Root != null)
				{
					root = Path.Combine(dir, "root");
					Directory.CreateDirectory(root);
					foreach (var (text2, array2) in q.Root)
					{
						if (array2 != null)
						{
							string fullPath = Path.GetFullPath(Path.Combine(root, text2.Replace('/', Path.DirectorySeparatorChar)));
							if (fullPath.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase))
							{
								Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
								File.WriteAllBytes(fullPath, array2);
							}
						}
					}
				}
				string outPath = Path.Combine(dir, "out.bin");
				return (MgCore core) => core.RunAsync("tweaks.rule", new Dictionary<string, object>
				{
					["tweak"] = q.Tweak,
					["op"] = q.Op,
					["path"] = q.Path,
					["live"] = live,
					["aux"] = aux,
					["level"] = q.Level,
					["root"] = root,
					["out"] = outPath
				});
			}, (JsonElement json, string dir) => CoreRuleValue(json, dir, q.Path));
		}
		catch
		{
		}
	}

	private static Val CoreRuleValue(JsonElement r, string dir, string path)
	{
		string text = (r.TryGetProperty("kind", out var value) ? (value.GetString() ?? "") : "");
		JsonElement jsonElement = (r.TryGetProperty("value", out var value2) ? value2 : default(JsonElement));
		JsonElement value3;
		return text switch
		{
			"null" => Val.Null, 
			"bool" => new Val("bool", (jsonElement.ValueKind == JsonValueKind.True) ? "true" : "false"), 
			"str" => new Val("str", jsonElement.GetString()), 
			"list" => new Val("list", string.Join("\n", from x in jsonElement.EnumerateArray()
				select x.GetString())), 
			"bytes" => new Val("bytes", (r.TryGetProperty("sha256", out value3) ? (value3.GetString() ?? "") : "").ToLowerInvariant(), File.Exists(Path.Combine(dir, "out.bin")) ? Path.Combine(dir, "out.bin") : null), 
			_ => new Val("?" + text, r.GetRawText()), 
		};
	}

	internal static bool TryPrimary<T>(string flag, string op, Func<string, Dictionary<string, object?>?> args, Func<JsonElement, string, (bool Ok, T Value)> parse, out T value, string refuseKey = "core.no_input", TimeSpan? timeout = null)
	{
		value = default;
		try
		{
			if (!CorePrimary.On(flag))
			{
				return false;
			}
		}
		catch
		{
			return false;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		string result = "error";
		string key = op.Split('.')[0] + ".exception";
		string coreMessage = null;
		string text = Path.Combine(Root, "primary_" + Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				result = "unavailable";
				key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				coreMessage = mgCoreLoadResult.Message;
				return false;
			}
			Directory.CreateDirectory(text);
			Dictionary<string, object?> a = args(text);
			if (a == null)
			{
				result = "refused";
				key = refuseKey;
				return false;
			}
			Task<MgCoreResult> task = Task.Run(() => core.RunAsync(op, a));
			if (!task.Wait(timeout ?? Timeout))
			{
				result = "refused";
				key = op.Split('.')[0] + ".timeout";
				string left = text;
				task.ContinueWith((Task<MgCoreResult> _) =>
				{
					try
					{
						Directory.Delete(left, recursive: true);
					}
					catch
					{
					}
				}, TaskScheduler.Default);
				text = "";
				return false;
			}
			MgCoreResult result2 = task.Result;
			if (!result2.Ok)
			{
				result = "refused";
				key = result2.Error?.Key ?? $"core.code_{result2.Code}";
				coreMessage = result2.Error?.Message;
				return false;
			}
			var (flag2, val) = parse(result2.Result, text);
			if (!flag2)
			{
				result = "refused";
				key = op.Split('.')[0] + ".bad_output";
				return false;
			}
			value = val;
			result = "core";
			key = null;
			return true;
		}
		catch (Exception ex)
		{
			result = "error";
			key = op.Split('.')[0] + ".exception";
			coreMessage = ex.GetType().Name + ": " + ex.Message;
			return false;
		}
		finally
		{
			CorePrimary.Log(flag, op, result, key, stopwatch.ElapsedMilliseconds, null, coreMessage);
			if (text.Length > 0)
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
	}

	public static CloudHatPolicy.Verdict? CloudsPrimary(IReadOnlyDictionary<string, string> weather, bool donorShipsClouds, byte[]? liveClouds)
	{
		if (!TryPrimary("tc_swap", "sky.clouds", (string dir) =>
		{
			string text = Path.Combine(dir, "root", "common/data/timecycle/".Replace('/', Path.DirectorySeparatorChar));
			Directory.CreateDirectory(text);
			foreach (var (path, contents) in weather)
			{
				string fileName = Path.GetFileName(path);
				if (fileName.Length == 0 || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
				{
					return (Dictionary<string, object?>?)null;
				}
				File.WriteAllText(Path.Combine(text, fileName + ".xml"), contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			}
			return new Dictionary<string, object>
			{
				["root"] = Path.Combine(dir, "root"),
				["donor_ships_clouds"] = donorShipsClouds,
				["live"] = Put(dir, "clouds.xml", liveClouds)
			};
		}, (JsonElement r, string _) => ((bool Ok, CloudHatPolicy.Verdict? Value))((!r.TryGetProperty("verdict", out var value2) || value2.ValueKind != JsonValueKind.String || !Enum.TryParse<CloudHatPolicy.Verdict>(value2.GetString(), ignoreCase: false, out var result) || !Enum.IsDefined(result)) ? (Ok: false, Value: (CloudHatPolicy.Verdict?)null) : (Ok: true, Value: result)), out var value, "sky.weather_name"))
		{
			return null;
		}
		return value;
	}

	public static string? VanillaRainPrimary(string text, string? vanilla)
	{
		if (!TryPrimary("tc_swap", "sky.vanilla_rain", (string dir) => new Dictionary<string, object>
		{
			["text"] = Put(dir, "text.xml", Encoding.UTF8.GetBytes(text)),
			["vanilla"] = ((vanilla == null) ? null : Put(dir, "vanilla.xml", Encoding.UTF8.GetBytes(vanilla))),
			["out"] = Path.Combine(dir, "out.xml")
		}, (JsonElement r, string dir) =>
		{
			string path = Path.Combine(dir, "out.xml");
			if (!File.Exists(path))
			{
				return ((bool Ok, string Value))(Ok: false, Value: null);
			}
			byte[] array = File.ReadAllBytes(path);
			JsonElement value2;
			return (r.TryGetProperty("sha256", out value2) && !string.Equals(value2.GetString(), Sha(array), StringComparison.OrdinalIgnoreCase)) ? (Ok: false, Value: null) : (Ok: true, Value: new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(array));
		}, out var value))
		{
			return null;
		}
		return value;
	}

	public static List<KeyValuePair<string, byte[]>>? SwapPlanPrimary(IReadOnlyDictionary<string, byte[]> prevDonorFiles, Func<string, byte[]?> live, Func<string, byte[]?> stock, IReadOnlyList<string>? newDonorPaths)
	{
		Dictionary<string, byte[]?> stockB = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		if (!TryPrimary("tc_swap", "sky.swap_plan", (string dir) =>
		{
			if (!DonorRoots.TryGetValue(prevDonorFiles, out string value2))
			{
				return (Dictionary<string, object?>?)null;
			}
			string text = Path.Combine(dir, "live");
			string text2 = Path.Combine(dir, "stock");
			Directory.CreateDirectory(text);
			Directory.CreateDirectory(text2);
			foreach (string key in prevDonorFiles.Keys)
			{
				PutAt(text, key, live(key));
				byte[] bytes = (stockB[key] = stock(key));
				PutAt(text2, key, bytes);
			}
			return new Dictionary<string, object>
			{
				["donor_root"] = value2,
				["live_dir"] = text,
				["stock_dir"] = text2,
				["new_paths"] = (newDonorPaths ?? Array.Empty<string>()).ToArray()
			};
		}, (JsonElement r, string _) =>
		{
			if (!r.TryGetProperty("plan", out var value2) || value2.ValueKind != JsonValueKind.Array)
			{
				return ((bool Ok, List<KeyValuePair<string, byte[]>> Value))(Ok: false, Value: null);
			}
			List<KeyValuePair<string, byte[]>> list = new List<KeyValuePair<string, byte[]>>();
			foreach (JsonElement item in value2.EnumerateArray())
			{
				string p = (item.GetProperty("path").GetString() ?? "").Replace('\\', '/').TrimStart('/');
				string text = prevDonorFiles.Keys.FirstOrDefault((string k) => string.Equals(k.Replace('\\', '/').TrimStart('/'), p, StringComparison.OrdinalIgnoreCase));
				if (text != null)
				{
					byte[] valueOrDefault = stockB.GetValueOrDefault(text);
					if (valueOrDefault != null)
					{
						if (!string.Equals(item.GetProperty("sha256").GetString(), Sha(valueOrDefault), StringComparison.OrdinalIgnoreCase))
						{
							return ((bool Ok, List<KeyValuePair<string, byte[]>> Value))(Ok: false, Value: null);
						}
						list.Add(new KeyValuePair<string, byte[]>(text.Replace('\\', '/').TrimStart('/'), valueOrDefault));
						continue;
					}
				}
				return ((bool Ok, List<KeyValuePair<string, byte[]>> Value))(Ok: false, Value: null);
			}
			list.Sort((KeyValuePair<string, byte[]> a, KeyValuePair<string, byte[]> b) => StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key));
			return (Ok: true, Value: list);
		}, out var value, "sky.donor_root_unknown"))
		{
			return null;
		}
		return value;
	}

	public static void Clouds(IReadOnlyDictionary<string, string> weather, bool donorShipsClouds, byte[]? liveClouds, CloudHatPolicy.Verdict mgVerdict, long mgMs)
	{
		try
		{
			if (TweaksCoreShadowSwitch.SkyDisabledReason() != null || TrippedBy != null)
			{
				return;
			}
			string key = "sky.clouds|" + donorShipsClouds + "|" + Sha(liveClouds) + "|" + string.Join(",", from kv in weather.OrderBy((KeyValuePair<string, string> kv) => kv.Key, StringComparer.OrdinalIgnoreCase)
				select kv.Key + ":" + Sha(Encoding.UTF8.GetBytes(kv.Value)));
			bool flag = CloudHatPolicy.WeatherWantsNoClouds(weather);
			Val mg = new Val("str", $"{mgVerdict}|{(flag ? "no_clouds" : "clouds")}" + ((mgVerdict == CloudHatPolicy.Verdict.HideHats) ? ("|" + Sha(CloudHatPolicy.NoHatsCloudsXml())) : ""));
			Launch("sky.clouds", "clouds.xml", key, mgMs, mg, null, (string dir) =>
			{
				string root = Path.Combine(dir, "root");
				string text = Path.Combine(root, "common/data/timecycle/".Replace('/', Path.DirectorySeparatorChar));
				Directory.CreateDirectory(text);
				foreach (var (path, contents) in weather)
				{
					string fileName = Path.GetFileName(path);
					if (fileName.Length != 0 && fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
					{
						File.WriteAllText(Path.Combine(text, fileName + ".xml"), contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
					}
				}
				string live = Put(dir, "clouds.xml", liveClouds);
				string nohats = Path.Combine(dir, "nohats.xml");
				return (MgCore core) => core.RunAsync("sky.clouds", new Dictionary<string, object>
				{
					["root"] = root,
					["donor_ships_clouds"] = donorShipsClouds,
					["live"] = live,
					["nohats_out"] = nohats
				});
			}, (JsonElement r, string dir) =>
			{
				string text = r.GetProperty("verdict").GetString();
				bool flag2 = r.TryGetProperty("wants_no_clouds", out var value) && value.ValueKind == JsonValueKind.True;
				string text2 = "";
				if (text == "HideHats" && r.TryGetProperty("nohats", out var value2) && value2.ValueKind == JsonValueKind.Object)
				{
					text2 = "|" + (value2.GetProperty("sha256").GetString() ?? "").ToLowerInvariant();
				}
				return new Val("str", text + "|" + (flag2 ? "no_clouds" : "clouds") + text2);
			});
		}
		catch
		{
		}
	}

	public static void VanillaRain(string text, string? vanilla, string mgOut, long mgMs)
	{
		try
		{
			if (TweaksCoreShadowSwitch.SkyDisabledReason() != null || TrippedBy != null)
			{
				return;
			}
			byte[] tb = Encoding.UTF8.GetBytes(text);
			byte[] vb = ((vanilla == null) ? null : Encoding.UTF8.GetBytes(vanilla));
			string key = "sky.vanilla_rain|" + Sha(tb) + "|" + Sha(vb);
			Val mg = new Val("bytes", Sha(Encoding.UTF8.GetBytes(mgOut)));
			Launch("sky.vanilla_rain", "weather.xml", key, mgMs, mg, null, (string dir) =>
			{
				string t = Put(dir, "text.xml", tb);
				string v = Put(dir, "vanilla.xml", vb);
				string o = Path.Combine(dir, "out.xml");
				return (MgCore core) => core.RunAsync("sky.vanilla_rain", new Dictionary<string, object>
				{
					["text"] = t,
					["vanilla"] = v,
					["out"] = o
				});
			}, (JsonElement r, string dir) => new Val("bytes", (r.GetProperty("sha256").GetString() ?? "").ToLowerInvariant()));
		}
		catch
		{
		}
	}

	internal static void RememberDonorRoot(Dictionary<string, byte[]> files, string donorRoot)
	{
		try
		{
			DonorRoots.AddOrUpdate(files, donorRoot);
		}
		catch
		{
		}
	}

	public static void SwapPlan(IReadOnlyDictionary<string, byte[]> prevDonorFiles, Func<string, byte[]?> live, Func<string, byte[]?> stock, IEnumerable<string>? newDonorPaths, List<KeyValuePair<string, byte[]>> mgPlan, long mgMs)
	{
		try
		{
			if (TweaksCoreShadowSwitch.SkyDisabledReason() != null || TrippedBy != null || !DonorRoots.TryGetValue(prevDonorFiles, out string donorRoot))
			{
				return;
			}
			List<string> paths = prevDonorFiles.Keys.ToList();
			Dictionary<string, byte[]> liveB = paths.ToDictionary((string p) => p, live, StringComparer.OrdinalIgnoreCase);
			Dictionary<string, byte[]> stockB = paths.ToDictionary((string p) => p, stock, StringComparer.OrdinalIgnoreCase);
			List<string> newList = newDonorPaths?.ToList() ?? new List<string>();
			Val val = new Val("str", "donor:\n" + Files(prevDonorFiles) + "\nplan:\n" + Files(mgPlan));
			string key = "sky.swap_plan|" + donorRoot + "|" + Sha(Encoding.UTF8.GetBytes(val.Text)) + "|" + string.Join(",", liveB.Select((KeyValuePair<string, byte[]> kv) => Sha(kv.Value))) + "|" + string.Join(",", newList);
			Launch("sky.swap_plan", Path.GetFileName(donorRoot.TrimEnd('\\', '/')), key, mgMs, val, null, (string dir) =>
			{
				string liveDir = Path.Combine(dir, "live");
				string stockDir = Path.Combine(dir, "stock");
				Directory.CreateDirectory(liveDir);
				Directory.CreateDirectory(stockDir);
				foreach (string item in paths)
				{
					PutAt(liveDir, item, liveB[item]);
					PutAt(stockDir, item, stockB[item]);
				}
				return (MgCore core) => core.RunAsync("sky.swap_plan", new Dictionary<string, object>
				{
					["donor_root"] = donorRoot,
					["live_dir"] = liveDir,
					["stock_dir"] = stockDir,
					["new_paths"] = newList.ToArray()
				});
			}, (JsonElement r, string dir) => new Val("str", "donor:\n" + List(r.GetProperty("donor_files")) + "\nplan:\n" + List(r.GetProperty("plan"))));
		}
		catch
		{
		}
		static string Files(IEnumerable<KeyValuePair<string, byte[]>> f)
		{
			return string.Join("\n", from kv in f.OrderBy((KeyValuePair<string, byte[]> kv) => kv.Key.Replace('\\', '/').ToLowerInvariant(), StringComparer.Ordinal)
				select $"{kv.Key.Replace('\\', '/').ToLowerInvariant()}|{kv.Value.Length}|{Sha(kv.Value)}");
		}
		static string List(JsonElement a)
		{
			return string.Join("\n", from x in (from x in a.EnumerateArray()
					select (Path: (x.GetProperty("path").GetString() ?? "").Replace('\\', '/').ToLowerInvariant(), Size: x.GetProperty("size").GetInt64(), Sha: (x.GetProperty("sha256").GetString() ?? "").ToLowerInvariant())).OrderBy(((string Path, long Size, string Sha) x) => x.Path, StringComparer.Ordinal)
				select $"{x.Path}|{x.Size}|{x.Sha}");
		}
	}

	private static void Launch(string op, string name, string key, long mgMs, Val? mg, Exception? mgError, Func<string, Func<MgCore, Task<MgCoreResult>>> prepare, Func<JsonElement, string, Val> coreVal)
	{
		lock (Gate)
		{
			if (Seen.Contains(key))
			{
				return;
			}
			if (Seen.Count >= 4000)
			{
				Seen.Clear();
			}
			Seen.Add(key);
		}
		if (Interlocked.Increment(ref _pending) > 64)
		{
			Interlocked.Decrement(ref _pending);
			lock (Gate)
			{
				Seen.Remove(key);
			}
			Write(new TweaksShadowRecord
			{
				Op = op,
				Name = name,
				Result = "skipped_busy",
				MgMs = mgMs
			});
			return;
		}
		Task task = Task.Run(async () =>
		{
			TweaksShadowRecord rec = new TweaksShadowRecord
			{
				Op = op,
				Name = name,
				MgMs = mgMs,
				Mg = mg?.ToString(),
				MgError = ((mgError == null) ? null : (mgError.GetType().Name + ": " + mgError.Message))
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
					MgCoreResult mgCoreResult;
					try
					{
						Directory.CreateDirectory(dir);
						Func<MgCore, Task<MgCoreResult>> func = prepare(dir);
						Stopwatch sw = Stopwatch.StartNew();
						Task<MgCoreResult> run = func(core);
						if (await Task.WhenAny(run, Task.Delay(Timeout)).ConfigureAwait(continueOnCapturedContext: false) != run)
						{
							rec.CoreMs = sw.ElapsedMilliseconds;
							rec.Result = "timeout";
							rec.Key = "tweaks.timeout";
							return;
						}
						mgCoreResult = await run.ConfigureAwait(continueOnCapturedContext: false);
						rec.CoreMs = sw.ElapsedMilliseconds;
					}
					finally
					{
						Slots.Release();
					}
					if (!mgCoreResult.Ok)
					{
						rec.Key = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
						rec.Detail = mgCoreResult.Error?.Message;
						TweaksShadowRecord tweaksShadowRecord = rec;
						string result = ((rec.Key == "tweaks.not_ported") ? "not_ported" : ((mgError != null) ? "both_refused" : "core_refused"));
						tweaksShadowRecord.Result = result;
					}
					else
					{
						Val val = coreVal(mgCoreResult.Result, dir);
						rec.Core = val.ToString();
						if (mgError != null)
						{
							rec.Result = "mg_failed";
						}
						else if (mg.Kind == val.Kind && mg.Text == val.Text)
						{
							rec.Result = "equal";
						}
						else if (mg.Kind == "bytes" && val.Kind == "bytes" && mg.Bytes != null && val.File != null && name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
						{
							string text = YtdStructure.Diff(mg.Bytes, File.ReadAllBytes(val.File));
							if (text == null)
							{
								rec.Result = "equal";
								rec.Note = "ytd_structure";
							}
							else
							{
								rec.Result = "diff";
								rec.Detail = "словарь текстур: " + text;
							}
						}
						else
						{
							rec.Result = "diff";
							rec.Detail = $"MG {mg} / ядро {val}";
						}
					}
				}
			}
			catch (Exception ex)
			{
				rec.Result = "error";
				rec.Key = "tweaks.exception";
				rec.Detail = ex.GetType().Name + ": " + ex.Message;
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

	private static string? Put(string dir, string name, byte[]? bytes)
	{
		if (bytes == null)
		{
			return null;
		}
		string text = Path.Combine(dir, name);
		File.WriteAllBytes(text, bytes);
		return text;
	}

	private static void PutAt(string root, string path, byte[]? bytes)
	{
		if (bytes != null)
		{
			string fullPath = Path.GetFullPath(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)));
			if (fullPath.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase))
			{
				Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
				File.WriteAllBytes(fullPath, bytes);
			}
		}
	}

	internal static string Sha(byte[]? b)
	{
		if (b != null)
		{
			return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
		}
		return "-";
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
				Console.WriteLine("[MgCore] tweaks: тень «Прочего» и неба выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	private static void Write(TweaksShadowRecord rec)
	{
		CoreShadowJournal.Tweaks.Write(rec.ToLogLine(), rec.ToJson());
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		lock (Gate)
		{
			_tripped = null;
			Seen.Clear();
		}
		Interlocked.Exchange(ref _pending, 0);
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromSeconds(30.0);
	}
}
