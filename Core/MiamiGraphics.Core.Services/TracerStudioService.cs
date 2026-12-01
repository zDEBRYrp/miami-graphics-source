using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class TracerStudioService
{
	public sealed class ChannelTweak
	{
		public string Channel = "";

		public (byte r, byte g, byte b)[]? Gradient;

		public float Thickness = 1f;

		public float Length = 1f;

		public (byte r, byte g, byte b)? Smoke;

		public bool IsEmpty
		{
			get
			{
				if (Gradient == null && !Smoke.HasValue && Math.Abs(Thickness - 1f) < 0.001f)
				{
					return Math.Abs(Length - 1f) < 0.001f;
				}
				return false;
			}
		}
	}

	public sealed class Settings
	{
		public Dictionary<string, PerGunTracerService.GunSetting> Guns = new Dictionary<string, PerGunTracerService.GunSetting>(StringComparer.Ordinal);

		public List<ChannelTweak> Channels = new List<ChannelTweak>();

		public bool IsEmpty
		{
			get
			{
				if (Guns.Count == 0)
				{
					return Channels.All((ChannelTweak c) => c.IsEmpty);
				}
				return false;
			}
		}
	}

	public sealed class Result
	{
		public bool Success { get; init; }

		public string ErrorMessage { get; init; } = "";

		public int PatchedMetas { get; init; }

		public int PatchedCores { get; init; }

		public IReadOnlyList<string> NotFound { get; init; } = Array.Empty<string>();

		public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
	}

	public const string CodecTag = "MGTS1";

	public static string Encode(Settings s)
	{
		List<string> list = new List<string> { "MGTS1" };
		if (s.Guns.Count > 0)
		{
			list.Add("W:" + PerGunTracerCodec.Encode(s.Guns.Select((KeyValuePair<string, PerGunTracerService.GunSetting> kv) => (Key: kv.Key, kv.Value.EffectRule ?? "", kv.Value.ChanceSp ?? 1f, kv.Value.ChanceMp ?? 1f))));
		}
		foreach (ChannelTweak item in s.Channels.Where((ChannelTweak c) => !c.IsEmpty))
		{
			List<string> list2 = new List<string>();
			(byte, byte, byte)[] gradient = item.Gradient;
			if (gradient != null && gradient.Length == 3)
			{
				list2.Add("g:" + string.Join(",", item.Gradient.Select(Hex)));
			}
			if (Math.Abs(item.Thickness - 1f) >= 0.001f)
			{
				list2.Add("t:" + item.Thickness.ToString(CultureInfo.InvariantCulture));
			}
			if (Math.Abs(item.Length - 1f) >= 0.001f)
			{
				list2.Add("l:" + item.Length.ToString(CultureInfo.InvariantCulture));
			}
			if (item.Smoke.HasValue)
			{
				list2.Add("s:" + Hex(item.Smoke.Value));
			}
			list.Add("C:" + item.Channel + "=" + string.Join(";", list2));
		}
		return string.Join("|", list);
	}

	public static Settings Decode(string? packed)
	{
		Settings settings = new Settings();
		if (string.IsNullOrWhiteSpace(packed))
		{
			return settings;
		}
		string[] array = packed.Split('|');
		if (array.Length == 0 || array[0] != "MGTS1")
		{
			return settings;
		}
		foreach (string item in array.Skip(1))
		{
			if (item.StartsWith("W:", StringComparison.Ordinal))
			{
				foreach (var (key, effectRule, value, value2) in PerGunTracerCodec.Decode(item.Substring(2)))
				{
					settings.Guns[key] = new PerGunTracerService.GunSetting
					{
						EffectRule = effectRule,
						ChanceSp = value,
						ChanceMp = value2
					};
				}
			}
			else
			{
				if (!item.StartsWith("C:", StringComparison.Ordinal))
				{
					continue;
				}
				int num = item.IndexOf('=');
				if (num <= 2)
				{
					continue;
				}
				ChannelTweak channelTweak = new ChannelTweak
				{
					Channel = item.Substring(2, num - 2).Trim()
				};
				if (channelTweak.Channel.Length == 0)
				{
					continue;
				}
				string[] array2 = item.Substring(num + 1).Split(';', StringSplitOptions.RemoveEmptyEntries);
				foreach (string text in array2)
				{
					float result;
					float result2;
					if (text.StartsWith("g:", StringComparison.Ordinal))
					{
						(byte, byte, byte)?[] array3 = text.Substring(2).Split(',').Select(ParseHex)
							.ToArray();
						if (array3.Length == 3 && array3.All(((byte, byte, byte)? c) => c.HasValue))
						{
							channelTweak.Gradient = array3.Select(((byte, byte, byte)? c) => c.Value).ToArray();
						}
					}
					else if (text.StartsWith("t:", StringComparison.Ordinal) && float.TryParse(text.Substring(2), NumberStyles.Float, CultureInfo.InvariantCulture, out result))
					{
						channelTweak.Thickness = Sane(result);
					}
					else if (text.StartsWith("l:", StringComparison.Ordinal) && float.TryParse(text.Substring(2), NumberStyles.Float, CultureInfo.InvariantCulture, out result2))
					{
						channelTweak.Length = Sane(result2);
					}
					else if (text.StartsWith("s:", StringComparison.Ordinal))
					{
						(byte, byte, byte)? smoke = ParseHex(text.Substring(2));
						if (smoke.HasValue)
						{
							channelTweak.Smoke = smoke;
						}
					}
				}
				settings.Channels.Add(channelTweak);
			}
		}
		return settings;
	}

	private static float Sane(float v)
	{
		if (!float.IsFinite(v))
		{
			return 1f;
		}
		return Math.Clamp(v, 0.05f, 50f);
	}

	private static string Hex((byte r, byte g, byte b) c)
	{
		return $"{c.r:X2}{c.g:X2}{c.b:X2}";
	}

	private static (byte, byte, byte)? ParseHex(string s)
	{
		s = s.Trim().TrimStart('#');
		if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return ((byte)(result >> 16), (byte)((result >> 8) & 0xFF), (byte)(result & 0xFF));
	}

	public Result Apply(string gtaRoot, string metaCacheDir, string coreCacheDir, Settings settings, Func<string, byte[]?> liveBytesForPath, Action<int, string>? progress = null)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot))
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.gtaNotFoundShort")
			};
		}
		if (settings == null)
		{
			settings = new Settings();
		}
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "tracer_studio_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
		string text2 = Path.Combine(text, "patch_files");
		Directory.CreateDirectory(text2);
		Directory.CreateDirectory(coreCacheDir);
		DiffManifest diffManifest = new DiffManifest
		{
			ReduxName = "tracer_studio",
			ParsedAt = DateTime.Now,
			Actions = new List<PatchAction>()
		};
		PerGunTracerService perGunTracerService = new PerGunTracerService();
		try
		{
			progress?.Invoke(20, Loc.T("progress.tracerStudio.metas"));
			PerGunTracerService.Result result = ((settings.Guns.Count <= 0) ? perGunTracerService.StageRestore(gtaRoot, metaCacheDir, liveBytesForPath, (string p) => liveBytesForPath(p), diffManifest, text, text2) : perGunTracerService.StageApply(gtaRoot, metaCacheDir, settings.Guns, liveBytesForPath, diffManifest, text, text2));
			if (!result.Success)
			{
				return new Result
				{
					Success = false,
					ErrorMessage = result.ErrorMessage
				};
			}
			progress?.Invoke(40, Loc.T("progress.tracerStudio.core"));
			int num = 0;
			List<string> list = new List<string>();
			Dictionary<string, byte[]> loaded;
			foreach (string item in CoreLivePaths(gtaRoot, liveBytesForPath, out loaded))
			{
				string text3 = VariantKey(item);
				string path = Path.Combine(coreCacheDir, text3 + ".bin");
				byte[] array;
				if (File.Exists(path))
				{
					array = File.ReadAllBytes(path);
				}
				else
				{
					array = loaded[item];
					File.WriteAllBytes(path, array);
					File.WriteAllText(Path.Combine(coreCacheDir, text3 + ".path"), item);
				}
				string text4 = Path.Combine(text, text3 + ".ypt");
				File.WriteAllBytes(text4, array);
				try
				{
					List<string> list2 = (from c in settings.Channels
						where !c.IsEmpty
						select TracerChannels.ByEffectRule(c.Channel) into c
						where c != null
						select c).SelectMany((TracerChannels.Channel c) => c.Textures).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
					if (list2.Count > 0)
					{
						foreach (KeyValuePair<string, byte[]> item2 in from x in CoreYptTexturePatcher.ExtractPixelData(text4, list2)
							where x.Value.Length < 1024
							select x)
						{
							list.Add(Loc.T("warn.tracerStudio.stubbedTexture", ("texture", item2.Key)));
						}
					}
				}
				catch
				{
				}
				bool flag = false;
				foreach (ChannelTweak item3 in settings.Channels.Where((ChannelTweak c) => !c.IsEmpty))
				{
					TracerChannels.Channel channel = TracerChannels.ByEffectRule(item3.Channel);
					if (channel == null)
					{
						continue;
					}
					(byte, byte, byte)[] gradient = item3.Gradient;
					if (gradient != null && gradient.Length == 3)
					{
						flag |= TracerColorPatcher.PatchTracerGradient(text4, channel.BodyRules, item3.Gradient) > 0;
					}
					float? num2 = ((Math.Abs(item3.Thickness - 1f) >= 0.001f) ? new float?(item3.Thickness) : ((float?)null));
					float? num3 = ((Math.Abs(item3.Length - 1f) >= 0.001f) ? new float?(item3.Length) : ((float?)null));
					if (num2.HasValue || num3.HasValue)
					{
						float num4 = channel.BaseThickness;
						float num5 = channel.BaseLength;
						if (num4 <= 0f || num5 <= 0f)
						{
							(float, float)? tuple = TracerColorPatcher.TryReadSize(text4, channel.BodyRules);
							if (tuple.HasValue)
							{
								num4 = tuple.Value.Item1;
								num5 = tuple.Value.Item2;
							}
						}
						if (num4 > 0f && num5 > 0f)
						{
							flag |= TracerColorPatcher.PatchTracerSize(text4, channel.BodyRules, num2.HasValue ? new float?(Sane(num2.Value) * num4) : ((float?)null), num3.HasValue ? new float?(Sane(num3.Value) * num5) : ((float?)null)) > 0;
						}
					}
					if (item3.Smoke.HasValue && channel.SmokeRules.Count > 0)
					{
						flag |= TracerColorPatcher.PatchTracerColor(text4, item3.Smoke.Value.r, item3.Smoke.Value.g, item3.Smoke.Value.b, channel.SmokeRules) > 0;
					}
				}
				byte[] array2 = File.ReadAllBytes(text4);
				byte[] array3 = loaded[item];
				if ((flag || !array3.AsSpan().SequenceEqual(array)) && !array3.AsSpan().SequenceEqual(array2))
				{
					StageReplace(diffManifest, text, text2, item, array2);
					num++;
				}
			}
			if (result.Patched + num == 0)
			{
				CleanupCachesIfDisabled(settings, metaCacheDir, coreCacheDir);
				return new Result
				{
					Success = true,
					PatchedMetas = 0,
					PatchedCores = 0,
					NotFound = result.NotFound,
					Warnings = list
				};
			}
			progress?.Invoke(55, Loc.T("progress.tracerStudio.inject"));
			PatchCustomizationSupport.RecalculateTotalPatchSize(diffManifest);
			File.WriteAllText(Path.Combine(text, "manifest.json"), JsonSerializer.Serialize(diffManifest, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			RpfInjectEngine rpfInjectEngine = new RpfInjectEngine(gtaRoot);
			if (!rpfInjectEngine.InjectPatch(text))
			{
				return new Result
				{
					Success = false,
					ErrorMessage = (string.IsNullOrWhiteSpace(rpfInjectEngine.LastError) ? Loc.T("error.injectPatchFalseShort") : rpfInjectEngine.LastError)
				};
			}
			CleanupCachesIfDisabled(settings, metaCacheDir, coreCacheDir);
			return new Result
			{
				Success = true,
				PatchedMetas = result.Patched,
				PatchedCores = num,
				NotFound = result.NotFound,
				Warnings = list
			};
		}
		catch (Exception ex)
		{
			return new Result
			{
				Success = false,
				ErrorMessage = ex.Message
			};
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static void CleanupCachesIfDisabled(Settings s, string metaCacheDir, string coreCacheDir)
	{
		if (!s.IsEmpty)
		{
			return;
		}
		try
		{
			if (Directory.Exists(metaCacheDir))
			{
				Directory.Delete(metaCacheDir, recursive: true);
			}
		}
		catch
		{
		}
		try
		{
			if (Directory.Exists(coreCacheDir))
			{
				Directory.Delete(coreCacheDir, recursive: true);
			}
		}
		catch
		{
		}
	}

	public static void InvalidateCoreBaseline(string coreCacheDir)
	{
		try
		{
			if (Directory.Exists(coreCacheDir))
			{
				Directory.Delete(coreCacheDir, recursive: true);
			}
		}
		catch
		{
		}
	}

	private static List<string> CoreLivePaths(string gtaRoot, Func<string, byte[]?> live, out Dictionary<string, byte[]> loaded)
	{
		loaded = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		string[] coreYptTargets = SmokeInstallService.CoreYptTargets;
		foreach (string text in coreYptTargets)
		{
			byte[] array = live(text);
			if (array != null)
			{
				loaded[text] = array;
			}
		}
		if (loaded.Count > 0)
		{
			return loaded.Keys.ToList();
		}
		foreach (string item in PatchCustomizationSupport.FindInternalPathsDeepWhere(gtaRoot, (string n) => n.Equals("core.ypt", StringComparison.OrdinalIgnoreCase), 24))
		{
			byte[] array2 = live(item);
			if (array2 != null)
			{
				loaded[item] = array2;
			}
		}
		return loaded.Keys.ToList();
	}

	private static void StageReplace(DiffManifest manifest, string workDir, string patchFilesDir, string internalPath, byte[] bytes)
	{
		string text = Path.Combine(patchFilesDir, RpfDiffEngine.DiskSafePath(internalPath).Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		File.WriteAllBytes(text, bytes);
		PatchCustomizationSupport.UpsertPatchAction(manifest, workDir, new PatchWorkspaceFile
		{
			TargetPath = internalPath,
			PhysicalPath = text,
			ActionType = ActionType.Replace
		});
	}

	private static string VariantKey(string internalPath)
	{
		char[] array = internalPath.ToCharArray();
		for (int i = 0; i < array.Length; i++)
		{
			if (!char.IsLetterOrDigit(array[i]))
			{
				array[i] = '_';
			}
		}
		return new string(array);
	}
}
