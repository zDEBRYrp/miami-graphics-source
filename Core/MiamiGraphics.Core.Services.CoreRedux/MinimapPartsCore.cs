using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class MinimapPartsCore
{
	public readonly record struct Input(string Key, string Name)
	{
		public static readonly Input Gfx = new Input("gfx", "minimap.gfx");

		public static readonly Input Ymt = new Input("ymt", "minimap.ymt");

		public static readonly Input Meta = new Input("meta", "mapzoomdata.meta");

		public static readonly Input Frontend = new Input("frontend", "frontend.xml");
	}

	public sealed record Rgba(int Width, int Height, byte[] Bytes);

	public sealed class Call
	{
		internal HudCoreShadow.Ticket? Shadow;

		internal Stopwatch Sw = Stopwatch.StartNew();

		public byte[]? Bytes { get; internal set; }

		public JsonElement Result { get; internal set; }

		public bool Done => Bytes != null;

		public string? Str(string name)
		{
			if (Result.ValueKind != JsonValueKind.Object || !Result.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
			{
				return null;
			}
			return value.GetString();
		}

		public int Int(string name)
		{
			if (Result.ValueKind != JsonValueKind.Object || !Result.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var value2))
			{
				return 0;
			}
			return value2;
		}

		public bool Bool(string name)
		{
			if (Result.ValueKind == JsonValueKind.Object && Result.TryGetProperty(name, out var value))
			{
				return value.ValueKind == JsonValueKind.True;
			}
			return false;
		}

		public IEnumerable<string> Notes(string name = "notes")
		{
			if (Result.ValueKind != JsonValueKind.Object || !Result.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
			{
				return Enumerable.Empty<string>();
			}
			return (from x in value.EnumerateArray()
				where x.ValueKind == JsonValueKind.String
				select x.GetString()).ToList();
		}

		public void Finish(byte[]? csharp, string? error = null)
		{
			if (Shadow != null)
			{
				try
				{
					HudCoreShadow.Finish(Shadow, csharp, error, Sw.ElapsedMilliseconds);
				}
				catch
				{
				}
				Shadow = null;
			}
		}
	}

	public const string Flag = "minimap_parts";

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static readonly object FontsGate = new object();

	private static string? _fontsDir;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30.0);

	private static string Root => Path.Combine(Path.GetTempPath(), "mg_minimap_parts");

	public static Call Run(string part, Input inp, byte[]? input, IReadOnlyDictionary<string, object?> args)
	{
		Call call = new Call();
		try
		{
			if (input == null || input.Length <= 0)
			{
				return call;
			}
			if (CorePrimary.On("minimap_parts"))
			{
				call.Bytes = Primary(part, inp, input, args, out var res);
				call.Result = res;
				return call;
			}
			call.Shadow = HudCoreShadow.StartPart("minimap.parts." + part, inp.Name, input, (MgCore core, HudCoreShadow.Ticket t, CancellationToken ct) => core.RunAsync("minimap.parts." + part, Args(inp, t.Input, t.Out, t.Dir, args), null, ct));
		}
		catch
		{
		}
		return call;
	}

	public static Call RunPrimary(string part, Input inp, byte[]? input, IReadOnlyDictionary<string, object?> args)
	{
		Call call = new Call();
		try
		{
			if (input == null || input.Length <= 0)
			{
				return call;
			}
			call.Bytes = Primary(part, inp, input, args, out var res);
			call.Result = res;
		}
		catch
		{
		}
		return call;
	}

	public static string? Settings(MinimapTweaks? t)
	{
		if ((object)t == null)
		{
			return null;
		}
		try
		{
			return MinimapTweaksKv.ToKv(t);
		}
		catch
		{
			return null;
		}
	}

	public static string? FontsDir()
	{
		lock (FontsGate)
		{
			if (_fontsDir != null && Directory.Exists(_fontsDir))
			{
				return _fontsDir;
			}
			try
			{
				string text = Path.Combine(Root, "fonts_" + Environment.ProcessId);
				Directory.CreateDirectory(text);
				foreach (MinimapFontCatalog.Entry item in MinimapFontCatalog.Available())
				{
					if (!string.IsNullOrEmpty(item.Blob))
					{
						byte[] array = MinimapFontCatalog.LoadBlob(item);
						if (array != null)
						{
							File.WriteAllBytes(Path.Combine(text, item.Blob + ".bin"), array);
						}
					}
				}
				return _fontsDir = text;
			}
			catch
			{
				return null;
			}
		}
	}

	private static Dictionary<string, object?> Args(Input inp, string input, string output, string dir, IReadOnlyDictionary<string, object?> args)
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>(StringComparer.Ordinal)
		{
			[inp.Key] = input,
			["out"] = output
		};
		int num = 0;
		foreach (KeyValuePair<string, object> arg in args)
		{
			if (arg.Value is Rgba rgba)
			{
				string text = Path.Combine(dir, $"img{num++}.rgba");
				File.WriteAllBytes(text, rgba.Bytes);
				dictionary[arg.Key] = text;
				dictionary["width"] = rgba.Width;
				dictionary["height"] = rgba.Height;
			}
			else
			{
				dictionary[arg.Key] = arg.Value;
			}
		}
		return dictionary;
	}

	private static byte[]? Primary(string part, Input inp, byte[] input, IReadOnlyDictionary<string, object?> args, out JsonElement res)
	{
		res = default;
		string op = "minimap.parts." + part;
		Stopwatch stopwatch = Stopwatch.StartNew();
		string result = "error";
		string key = "minimap.exception";
		string coreMessage = null;
		string text = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			if (input.LongLength > 67108864)
			{
				result = "refused";
				key = "hud.input_too_big";
				return null;
			}
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				result = "unavailable";
				key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				return null;
			}
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "in_" + inp.Name);
			File.WriteAllBytes(text2, input);
			string text3 = Path.Combine(text, "out_" + inp.Name);
			Dictionary<string, object?> a = Args(inp, text2, text3, text, args);
			Task<MgCoreResult> task = Task.Run(() => core.RunAsync(op, a));
			if (!task.Wait(Timeout))
			{
				result = "refused";
				key = "hud.timeout";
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
				return null;
			}
			MgCoreResult result2 = task.Result;
			if (!result2.Ok)
			{
				result = "refused";
				key = result2.Error?.Key ?? $"core.code_{result2.Code}";
				coreMessage = result2.Error?.Message;
				return null;
			}
			res = result2.Result.Clone();
			byte[] array;
			if (res.ValueKind == JsonValueKind.Object && res.TryGetProperty("changed", out var value) && value.ValueKind == JsonValueKind.True)
			{
				if (!File.Exists(text3))
				{
					result = "refused";
					key = "minimap.no_output";
					return null;
				}
				array = File.ReadAllBytes(text3);
				if (!LooksLike(inp, array))
				{
					result = "refused";
					key = "minimap.bad_output";
					return null;
				}
			}
			else
			{
				array = (byte[])input.Clone();
			}
			result = "core";
			key = null;
			return array;
		}
		catch (Exception)
		{
			result = "error";
			key = "minimap.exception";
			return null;
		}
		finally
		{
			try
			{
				if (text.Length > 0 && Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
			}
			catch
			{
			}
			CorePrimary.Log("minimap_parts", op, result, key, stopwatch.ElapsedMilliseconds, null, coreMessage);
		}
	}

	private static bool LooksLike(Input inp, byte[] b)
	{
		if (b.Length == 0)
		{
			return false;
		}
		if (inp.Key == "gfx")
		{
			if (b.Length >= 1000 && b[0] == 71 && b[1] == 70)
			{
				return b[2] == 88;
			}
			return false;
		}
		return true;
	}

	internal static void ResetForTests(Func<MgCoreLoadResult>? load = null)
	{
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromSeconds(30.0);
	}
}
