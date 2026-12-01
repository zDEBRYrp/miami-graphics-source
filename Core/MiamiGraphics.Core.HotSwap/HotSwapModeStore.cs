using System;
using System.IO;
using System.Text.Json;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.HotSwap;

public static class HotSwapModeStore
{
	public static string ConfigPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "hotswap_mode.json");

	public static HotSwapMode Read()
	{
		try
		{
			if (!File.Exists(ConfigPath))
			{
				return new HotSwapMode();
			}
			HotSwapMode? obj = JsonSerializer.Deserialize<HotSwapMode>(File.ReadAllText(ConfigPath)) ?? new HotSwapMode();
			obj.Method = (int)HotSwapPlan.Normalize(obj.Method);
			return obj;
		}
		catch
		{
			return new HotSwapMode();
		}
	}

	public static void Update(Action<HotSwapMode> mutate)
	{
		HotSwapMode hotSwapMode = Read();
		mutate(hotSwapMode);
		Write(hotSwapMode);
	}

	public static void Write(HotSwapMode mode)
	{
		FileSwap.WriteAllTextAtomic(ConfigPath, JsonSerializer.Serialize(mode, new JsonSerializerOptions
		{
			WriteIndented = true
		}));
		HotSwapStore.InvalidateCache();
	}
}
