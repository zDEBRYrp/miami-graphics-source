using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.Mapping;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.CoreRedux;

internal static class CoreReduxDeltaPrep
{
	public sealed class NotForCoreException(string key, string message) : Exception(message)
	{
		public string Key { get; } = key;
	}

	public sealed class Prepared : IDisposable
	{
		private readonly string _patchDir;

		private readonly bool _swapped;

		private bool _done;

		public int Changed { get; }

		public long Ms { get; }

		public int Removed { get; }

		public int Shrunk { get; }

		internal Prepared(string patchDir, bool swapped, int changed, long ms, int removed = 0, int shrunk = 0)
		{
			_patchDir = patchDir;
			_swapped = swapped;
			Changed = changed;
			Ms = ms;
			Removed = removed;
			Shrunk = shrunk;
		}

		public void Dispose()
		{
			if (_done)
			{
				return;
			}
			_done = true;
			if (!_swapped)
			{
				return;
			}
			string destFileName = Path.Combine(_patchDir, "manifest.json");
			string text = Path.Combine(_patchDir, "manifest.legacy.json");
			if (File.Exists(text))
			{
				File.Move(text, destFileName, overwrite: true);
			}
			try
			{
				Directory.Delete(Path.Combine(_patchDir, "mg_core_sanitized"), recursive: true);
			}
			catch
			{
			}
		}
	}

	public const string SanitizedDir = "mg_core_sanitized";

	private const string LegacyManifest = "manifest.legacy.json";

	public static void Recover(string patchDir)
	{
		string text = Path.Combine(patchDir, "manifest.legacy.json");
		if (File.Exists(text))
		{
			File.Move(text, Path.Combine(patchDir, "manifest.json"), overwrite: true);
		}
	}

	public static Prepared Prepare(string patchDir, Action<string>? log = null)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		Recover(patchDir);
		string text = Path.Combine(patchDir, "manifest.json");
		JsonSerializerOptions jsonSerializerOptions = new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true
		};
		jsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
		DiffManifest diffManifest = JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(text), jsonSerializerOptions);
		if (diffManifest?.Actions == null || diffManifest.Actions.Count == 0)
		{
			return new Prepared(patchDir, swapped: false, 0, stopwatch.ElapsedMilliseconds);
		}
		Func<uint, bool> func = null;
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		string text2 = Path.Combine(patchDir, "mg_core_sanitized");
		for (int i = 0; i < diffManifest.Actions.Count; i++)
		{
			PatchAction patchAction = diffManifest.Actions[i];
			if (patchAction.Type != ActionType.Import && patchAction.Type != ActionType.Replace)
			{
				continue;
			}
			string text3 = LeafName(patchAction.TargetPath);
			if (text3.Length == 0)
			{
				continue;
			}
			if (text3.Equals("miami_graphics_armor.rpf", StringComparison.OrdinalIgnoreCase))
			{
				throw new NotForCoreException("mg.armor_rpf", "в дельте броня под каноническим именем: её ставит прежний путь со своей проверкой");
			}
			bool flag = patchAction.Type == ActionType.Import && !patchAction.PreserveAsIs && text3.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase);
			bool flag2 = MappingModelLevels.IsReduxPlaceProp(text3);
			if ((!flag && !flag2) || !SafePath.TryResolveInside(patchDir, patchAction.SourcePath, out string fullPath, out string _) || !File.Exists(fullPath))
			{
				continue;
			}
			byte[] array = File.ReadAllBytes(fullPath);
			byte[] array2 = array;
			if (flag)
			{
				try
				{
					if (func == null)
					{
						func = RpfInjectEngine.BuildKnownItyps(diffManifest.Actions, patchDir);
					}
					List<string> list = new List<string>();
					List<string> list2 = new List<string>();
					array2 = ModPackSanitizer.Sanitize(array, text3, out List<string> removed, seal: true, null, list, list2, func);
					num2 += removed.Count;
					num3 += list2.Count;
					if (removed.Count > 0)
					{
						log?.Invoke($"[MgCore] санация мод-пака {text3}: вычищено {removed.Count}");
					}
					if (list.Count > 0)
					{
						log?.Invoke($"[MgCore] {text3}: пропы мест со старшим уровнем - {list.Count}");
					}
					if (list2.Count > 0)
					{
						log?.Invoke($"[MgCore] {text3}: ужато больше 100 МБ - {list2.Count}");
					}
				}
				catch (Exception ex)
				{
					log?.Invoke($"[MgCore] санация {text3} не отработала ({ex.GetType().Name}) - кладу оригинал");
					array2 = array;
				}
			}
			byte[] array3 = MappingModelLevels.ReduxPlaceProp(text3, array2);
			if (array3 != null)
			{
				array2 = array3;
			}
			if (array2 != array && !array2.AsSpan().SequenceEqual(array))
			{
				Directory.CreateDirectory(text2);
				string path = SafePath.ResolveLeafInside(text2, $"{i:D5}_{text3}", "mg_core_sanitized");
				File.WriteAllBytes(path, array2);
				patchAction.SourcePath = "mg_core_sanitized/" + Path.GetFileName(path);
				patchAction.Sha256 = Convert.ToHexString(SHA256.HashData(array2)).ToLowerInvariant();
				patchAction.Size = array2.Length;
				num++;
			}
		}
		if (num == 0)
		{
			return new Prepared(patchDir, swapped: false, 0, stopwatch.ElapsedMilliseconds);
		}
		JsonSerializerOptions jsonSerializerOptions2 = new JsonSerializerOptions();
		jsonSerializerOptions2.Converters.Add(new JsonStringEnumConverter());
		string contents = JsonSerializer.Serialize(diffManifest, jsonSerializerOptions2);
		File.Move(text, Path.Combine(patchDir, "manifest.legacy.json"), overwrite: true);
		try
		{
			File.WriteAllText(text, contents);
		}
		catch
		{
			Recover(patchDir);
			throw;
		}
		return new Prepared(patchDir, swapped: true, num, stopwatch.ElapsedMilliseconds, num2, num3);
	}

	private static string LeafName(string? targetPath)
	{
		string text = (targetPath ?? "").Replace('\\', '/');
		int num = text.IndexOf(':');
		string text2;
		int num2;
		if (num >= 0)
		{
			text2 = text;
			num2 = num + 1;
			text = text2.Substring(num2, text2.Length - num2);
		}
		text = text.TrimEnd('/');
		int num3 = text.LastIndexOf('/');
		if (num3 < 0)
		{
			return text;
		}
		text2 = text;
		num2 = num3 + 1;
		return text2.Substring(num2, text2.Length - num2);
	}
}
