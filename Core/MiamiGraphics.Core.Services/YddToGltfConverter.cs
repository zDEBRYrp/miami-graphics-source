using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services;

public static class YddToGltfConverter
{
	private static void Log(string s)
	{
		Console.WriteLine("[YDD→GLB] " + s);
	}

	public static Task<bool> ConvertAsync(string yddPath, string outputPath)
	{
		return Task.Run(() => ConvertCore(yddPath, outputPath));
	}

	public static Task<bool> ConvertBytesAsync(byte[] yddBytes, string outputPath)
	{
		return Task.Run(() => ConvertBytesCore(yddBytes, null, outputPath));
	}

	public static Task<bool> ConvertBytesAsync(byte[] yddBytes, IList<byte[]> ytdBytesList, string outputPath)
	{
		return Task.Run(() => ConvertBytesCore(yddBytes, ytdBytesList, outputPath));
	}

	public static bool ConvertBytesWithPngs(byte[] yddBytes, Dictionary<string, byte[]> pngs, string outputPath)
	{
		YddFile yddFile = new YddFile();
		yddFile.Load(yddBytes);
		Drawable drawable = yddFile.Drawables?.FirstOrDefault((Drawable d) => d?.DrawableModels?.High != null && d.DrawableModels.High.Length != 0);
		if (drawable != null)
		{
			return YdrToGltfConverter.ConvertDrawableCore(drawable, outputPath, pngs);
		}
		return false;
	}

	public static Dictionary<string, byte[]> DecodeYtdPngs(byte[] ytdBytes)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(ytdBytes);
		return YdrToGltfConverter.ExtractTexturesFromDict(ytdFile.TextureDict);
	}

	private static bool ConvertCore(string yddPath, string outputPath)
	{
		try
		{
			Log("Чтение: " + yddPath);
			return ConvertBytesCore(File.ReadAllBytes(yddPath), null, outputPath);
		}
		catch (Exception ex)
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("YDD→GLB EXCEPTION:");
			Console.WriteLine(ex.ToString());
			Console.ResetColor();
			return false;
		}
	}

	private static bool ConvertBytesCore(byte[] yddBytes, IList<byte[]> ytdBytesList, string outputPath)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		bool mgOk = false;
		try
		{
			return mgOk = ConvertBytesCoreInner(yddBytes, ytdBytesList, outputPath);
		}
		finally
		{
			ModelCoreShadow.Glb("model.ydd", "ydd", yddBytes, ytdBytesList?.ToList(), outputPath, mgOk, null, null, stopwatch.ElapsedMilliseconds);
		}
	}

	private static bool ConvertBytesCoreInner(byte[] yddBytes, IList<byte[]> ytdBytesList, string outputPath)
	{
		try
		{
			if (yddBytes == null || yddBytes.Length == 0)
			{
				Log("ERROR: пустой буфер YDD");
				return false;
			}
			YddFile yddFile = new YddFile();
			yddFile.Load(yddBytes);
			Drawable[] drawables = yddFile.Drawables;
			if (drawables == null || drawables.Length == 0)
			{
				Log("ERROR: YDD не содержит drawables");
				return false;
			}
			Drawable drawable = drawables.FirstOrDefault((Drawable d) => d?.DrawableModels?.High != null && d.DrawableModels.High.Length != 0);
			if (drawable == null)
			{
				Log("ERROR: ни один drawable не содержит High LOD моделей");
				return false;
			}
			Log($"Конвертирую drawable '{drawable.Name ?? "<unnamed>"}' (всего в YDD: {drawables.Length})");
			Dictionary<string, byte[]> dictionary = null;
			if (ytdBytesList != null && ytdBytesList.Count > 0)
			{
				dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
				int num = 0;
				foreach (byte[] ytdBytes in ytdBytesList)
				{
					num++;
					if (ytdBytes == null || ytdBytes.Length == 0)
					{
						continue;
					}
					try
					{
						YtdFile ytdFile = new YtdFile();
						ytdFile.Load(ytdBytes);
						Dictionary<string, byte[]> dictionary2 = YdrToGltfConverter.ExtractTexturesFromDict(ytdFile.TextureDict);
						Log($"YTD #{num}: декодировано {dictionary2.Count} текстур");
						foreach (KeyValuePair<string, byte[]> item in dictionary2)
						{
							dictionary[item.Key] = item.Value;
						}
					}
					catch (Exception ex)
					{
						Log($"YTD #{num}: ошибка парсинга - {ex.GetType().Name}: {ex.Message}");
					}
				}
				Log($"Итого внешних текстур: {dictionary.Count}");
			}
			return YdrToGltfConverter.ConvertDrawableCore(drawable, outputPath, dictionary);
		}
		catch (Exception ex2)
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("YDD→GLB EXCEPTION:");
			Console.WriteLine(ex2.ToString());
			Console.ResetColor();
			return false;
		}
	}
}
