using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.ReduxShots;

namespace MiamiGraphics.Core.Services.GameFonts;

public static class GameFontBuilder
{
	public const string CoreFlag = "hud_fonts";

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal static TimeSpan CoreTimeout { get; set; } = TimeSpan.FromSeconds(60.0);

	public static Dictionary<string, GameFontBody> BuildFromFont(FfdecCli ff, byte[] stockLib, string fontPath, IReadOnlyCollection<string> slotIds, string workDir, List<GameFontText>? texts = null)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		IReadOnlyList<GameFontLib.FontTag> readOnlyList = GameFontLib.Read(stockLib);
		HudCoreShadow.FontRead(stockLib, readOnlyList, stopwatch.ElapsedMilliseconds);
		List<string> list = new List<string> { "-replace" };
		Directory.CreateDirectory(workDir);
		string text = Path.Combine(workDir, "in.gfx");
		string text2 = Path.Combine(workDir, "out.gfx");
		string text3 = Path.Combine(workDir, "font" + Path.GetExtension(fontPath).ToLowerInvariant());
		File.WriteAllBytes(text, stockLib);
		File.Copy(fontPath, text3, overwrite: true);
		if (File.Exists(text2))
		{
			File.Delete(text2);
		}
		list.Add(text);
		list.Add(text2);
		List<string> list2 = new List<string>();
		foreach (string item in slotIds.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			string sym = GameFontSlots.SymbolOf(item) ?? throw new ArgumentException("нет слота " + item);
			GameFontLib.FontTag fontTag = readOnlyList.FirstOrDefault((GameFontLib.FontTag f) => f.Symbol == sym) ?? throw new InvalidDataException("в библиотеке нет " + sym);
			list.Add(fontTag.CharId.ToString());
			list.Add(text3);
			list2.Add(sym);
		}
		if (list2.Count == 0)
		{
			throw new ArgumentException("не выбрано ни одного слота");
		}
		Dictionary<string, GameFontBody> dictionary = TryCore(stockLib, fontPath, slotIds, list2, workDir, texts);
		if (dictionary != null)
		{
			return dictionary;
		}
		HudCoreShadow.Ticket t = HudCoreShadow.StartFontBuild(stockLib, fontPath, (from s in slotIds.Distinct(StringComparer.OrdinalIgnoreCase)
			select s.ToLowerInvariant()).ToList());
		Stopwatch stopwatch2 = Stopwatch.StartNew();
		byte[] outLibBytes = null;
		string text4 = null;
		try
		{
			return BuildViaFfdec(ff, stockLib, list, text2, list2, texts, out outLibBytes);
		}
		catch (Exception ex)
		{
			text4 = ex.Message;
			throw;
		}
		finally
		{
			HudCoreShadow.Finish(t, (text4 == null) ? outLibBytes : null, text4, stopwatch2.ElapsedMilliseconds);
		}
	}

	internal static void ResetForTests(Func<MgCoreLoadResult>? load = null)
	{
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
	}

	private static Dictionary<string, GameFontBody>? TryCore(byte[] stockLib, string fontPath, IReadOnlyCollection<string> slotIds, List<string> symbols, string workDir, List<GameFontText>? texts)
	{
		try
		{
			if (!CorePrimary.On("hud_fonts"))
			{
				return null;
			}
		}
		catch
		{
			return null;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		string result = "error";
		string key = "hud.exception";
		string coreMessage = null;
		string text = Path.Combine(workDir, "core");
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				result = "unavailable";
				key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				return null;
			}
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "in.gfx");
			string text3 = Path.Combine(text, "out.gfx");
			string text4 = Path.Combine(text, "font" + Path.GetExtension(fontPath).ToLowerInvariant());
			File.WriteAllBytes(text2, stockLib);
			File.Copy(fontPath, text4, overwrite: true);
			List<string> value = (from s in slotIds.Distinct(StringComparer.OrdinalIgnoreCase)
				select s.ToLowerInvariant()).ToList();
			Dictionary<string, object?> args = new Dictionary<string, object>
			{
				["gfx"] = text2,
				["font"] = text4,
				["slots"] = value,
				["out"] = text3
			};
			Task<MgCoreResult> task = Task.Run(() => core.RunAsync("hud.font_build", args));
			if (!task.Wait(CoreTimeout))
			{
				result = "refused";
				key = "hud.timeout";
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
			if (!File.Exists(text3))
			{
				result = "refused";
				key = "hud.no_output";
				return null;
			}
			byte[] gfx = File.ReadAllBytes(text3);
			Dictionary<string, GameFontBody> dictionary = GameFontLib.ExtractBodies(gfx, symbols);
			Dictionary<string, GameFontBody> dictionary2 = GameFontLib.ExtractBodies(stockLib, symbols);
			foreach (string symbol in symbols)
			{
				if (!dictionary.TryGetValue(symbol, out var value2) || (dictionary2.TryGetValue(symbol, out var value3) && value3.Sha == value2.Sha))
				{
					result = "refused";
					key = "hud.font_not_imported";
					return null;
				}
			}
			texts?.AddRange(GameFontLib.ExtractTexts(gfx, symbols));
			result = "core";
			key = null;
			return dictionary;
		}
		catch (Exception)
		{
			result = "error";
			key = "hud.exception";
			return null;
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
			CorePrimary.Log("hud_fonts", "hud.font_build", result, key, stopwatch.ElapsedMilliseconds, null, coreMessage);
		}
	}

	private static Dictionary<string, GameFontBody> BuildViaFfdec(FfdecCli ff, byte[] stockLib, List<string> args, string output, List<string> symbols, List<GameFontText>? texts, out byte[]? outLibBytes)
	{
		outLibBytes = null;
		string text;
		try
		{
			text = ff.Run(args.ToArray());
		}
		catch (InvalidOperationException ex) when (ex.Message.Contains("Font name not found", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("FONT_NO_NAME", ex);
		}
		if (!File.Exists(output))
		{
			throw new InvalidOperationException(text.Contains("Font name not found", StringComparison.OrdinalIgnoreCase) ? "FONT_NO_NAME" : ("FFDec: " + Tail(text)));
		}
		byte[] gfx = (outLibBytes = File.ReadAllBytes(output));
		Dictionary<string, GameFontBody> dictionary = GameFontLib.ExtractBodies(gfx, symbols);
		texts?.AddRange(GameFontLib.ExtractTexts(gfx, symbols));
		Dictionary<string, GameFontBody> dictionary2 = GameFontLib.ExtractBodies(stockLib, symbols);
		foreach (string symbol in symbols)
		{
			if (!dictionary.TryGetValue(symbol, out var value) || (dictionary2.TryGetValue(symbol, out var value2) && value2.Sha == value.Sha))
			{
				throw new InvalidOperationException("FONT_NOT_IMPORTED");
			}
		}
		return dictionary;
	}

	private static string Tail(string s)
	{
		if (s.Length > 300)
		{
			int length = s.Length;
			int num = length - 300;
			return s.Substring(num, length - num).Trim();
		}
		return s.Trim();
	}
}
