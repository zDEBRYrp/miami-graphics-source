using System;
using System.IO;
using System.Text.Json;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.HotSwap;

public static class HotSwapStore
{
	private const string Leaf1 = "MiamiGraphics";

	private const string Leaf2 = "hotswap";

	private static readonly object Gate = new object();

	private static string? _cacheKey;

	private static HotSwapBinding? _cacheVal;

	private static DateTime _cacheAt = DateTime.MinValue;

	internal static string? TestVolumeRoot { get; set; }

	public static string DefaultRoot(string gtaRoot)
	{
		string testVolumeRoot = TestVolumeRoot;
		if (testVolumeRoot != null)
		{
			return Path.Combine(testVolumeRoot, "MiamiGraphics", "hotswap");
		}
		return Path.Combine(Path.GetPathRoot(Path.GetFullPath(gtaRoot)) ?? throw new InvalidOperationException(Loc.T("error.gameVolumeUnknown")), "MiamiGraphics", "hotswap");
	}

	public static string RootFor(string gtaRoot, HotSwapMethod method, string? storeRoot)
	{
		if (HotSwapPlan.For(method).Store != HotSwapStoreKind.CustomFolder)
		{
			return DefaultRoot(gtaRoot);
		}
		if (!string.IsNullOrWhiteSpace(storeRoot))
		{
			return Path.Combine(Path.GetFullPath(storeRoot), "MiamiGraphics", "hotswap");
		}
		return FallbackCustomRoot(gtaRoot, method);
	}

	public static string FallbackCustomRoot(string gtaRoot, HotSwapMethod method)
	{
		if (HotSwapPlan.For(method).RequireSameVolume)
		{
			return Path.Combine(Path.GetPathRoot(Path.GetFullPath(gtaRoot)) ?? throw new InvalidOperationException(Loc.T("error.gameVolumeUnknown")), "MiamiGraphicsSwap", "hotswap");
		}
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "hotswap_store", "hotswap");
	}

	private static string BindingPath(string gtaRoot)
	{
		return Path.Combine(DefaultRoot(gtaRoot), "store.json");
	}

	public static void InvalidateCache()
	{
		lock (Gate)
		{
			_cacheKey = null;
			_cacheVal = null;
			_cacheAt = DateTime.MinValue;
		}
	}

	private static HotSwapBinding? ReadBinding(string gtaRoot)
	{
		lock (Gate)
		{
			string text = gtaRoot.TrimEnd('\\', '/').ToLowerInvariant();
			if (_cacheKey == text && (DateTime.UtcNow - _cacheAt).TotalMilliseconds < 1000.0)
			{
				return _cacheVal;
			}
			HotSwapBinding hotSwapBinding = null;
			try
			{
				string path = BindingPath(gtaRoot);
				if (File.Exists(path))
				{
					hotSwapBinding = JsonSerializer.Deserialize<HotSwapBinding>(File.ReadAllText(path));
					if (hotSwapBinding != null && string.IsNullOrWhiteSpace(hotSwapBinding.Root))
					{
						hotSwapBinding = null;
					}
				}
			}
			catch
			{
				hotSwapBinding = null;
			}
			_cacheKey = text;
			_cacheVal = hotSwapBinding;
			_cacheAt = DateTime.UtcNow;
			return hotSwapBinding;
		}
	}

	public static HotSwapMethod ActiveMethod(string gtaRoot)
	{
		HotSwapBinding hotSwapBinding = ReadBinding(gtaRoot);
		if (hotSwapBinding != null)
		{
			return HotSwapPlan.Normalize(hotSwapBinding.Method);
		}
		return ConfiguredMethod();
	}

	public static HotSwapMethod ConfiguredMethod()
	{
		if (TestVolumeRoot != null)
		{
			return HotSwapMethod.AgentSameFolder;
		}
		try
		{
			return HotSwapPlan.Normalize(HotSwapModeStore.Read().Method);
		}
		catch
		{
			return HotSwapMethod.AgentSameFolder;
		}
	}

	public static string Resolve(string gtaRoot)
	{
		HotSwapBinding hotSwapBinding = ReadBinding(gtaRoot);
		if (hotSwapBinding != null)
		{
			return hotSwapBinding.Root;
		}
		if (TestVolumeRoot != null)
		{
			return DefaultRoot(gtaRoot);
		}
		HotSwapMode hotSwapMode = HotSwapModeStore.Read();
		return RootFor(gtaRoot, HotSwapPlan.Normalize(hotSwapMode.Method), hotSwapMode.StoreRoot);
	}

	public static string Bind(string gtaRoot, HotSwapMethod method, string? storeRoot)
	{
		string text = RootFor(gtaRoot, method, storeRoot);
		string path = BindingPath(gtaRoot);
		Directory.CreateDirectory(text);
		FileSwap.WriteAllTextAtomic(path, JsonSerializer.Serialize(new HotSwapBinding
		{
			Root = text,
			Method = (int)method,
			BoundAtUtc = DateTime.UtcNow.ToString("O")
		}, new JsonSerializerOptions
		{
			WriteIndented = true
		}), 20000);
		InvalidateCache();
		HotSwapLog.Write("store", $"привязка записана: способ {(int)method}, корень образа {text}");
		return text;
	}

	public static void Unbind(string gtaRoot)
	{
		try
		{
			File.Delete(BindingPath(gtaRoot));
		}
		catch
		{
		}
		InvalidateCache();
		HotSwapLog.Write("store", "привязка снята (образа больше нет)");
	}

	public static bool IsBound(string gtaRoot)
	{
		return ReadBinding(gtaRoot) != null;
	}
}
