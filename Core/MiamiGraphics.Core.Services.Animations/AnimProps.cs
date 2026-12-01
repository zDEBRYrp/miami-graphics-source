using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MiamiGraphics.Core.Services.Overlays;

namespace MiamiGraphics.Core.Services.Animations;

public static class AnimProps
{
	private static readonly Lazy<Dictionary<string, AnimPropModel>> Models = new Lazy<Dictionary<string, AnimPropModel>>(() =>
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(AnimCatalog.Json);
		Dictionary<string, AnimPropModel> result;
		if (!jsonDocument.RootElement.TryGetProperty("pm", out var value))
		{
			result = new Dictionary<string, AnimPropModel>();
		}
		else
		{
			Dictionary<string, AnimPropModel> dictionary = value.Deserialize<Dictionary<string, AnimPropModel>>();
			result = ((dictionary != null) ? new Dictionary<string, AnimPropModel>(dictionary, StringComparer.OrdinalIgnoreCase) : new Dictionary<string, AnimPropModel>());
		}
		return result;
	});

	public static string GameCacheDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "cache", "anim_props");

	public static AnimPropModel? Model(string name)
	{
		if (!Models.Value.TryGetValue(name, out AnimPropModel value))
		{
			return null;
		}
		return value;
	}

	public static (string Src, string File) SplitGamePath(string path)
	{
		int num = path.Replace('\\', '/').LastIndexOf('/');
		if (num <= 0)
		{
			return (Src: "", File: path);
		}
		string item = path.Substring(0, num);
		int num2 = num + 1;
		return (Src: item, File: path.Substring(num2, path.Length - num2));
	}

	public static string? FromGame(string gtaRoot, string src, string file)
	{
		file = Path.GetFileName(file);
		if (file.Length == 0 || src.Length == 0)
		{
			return null;
		}
		string text = Path.Combine(GameCacheDir, file);
		if (File.Exists(text))
		{
			return text;
		}
		byte[] array = OverlayWorks.ReadFromGame(gtaRoot, src, file);
		if (array == null)
		{
			return null;
		}
		Directory.CreateDirectory(GameCacheDir);
		string text2 = text + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
		File.WriteAllBytes(text2, array);
		File.Move(text2, text, overwrite: true);
		return text;
	}
}
