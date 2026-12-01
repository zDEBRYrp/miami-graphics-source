using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using MiamiGraphics.Core.Services.Fx;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Hud;

public static class HudTargetHpInstaller
{
	public sealed class Io
	{
		public Func<string, string, byte[]?> Extract { get; init; } = PatchCustomizationSupport.TryExtractLiveFileBytes;

		public Func<string, IReadOnlyList<KeyValuePair<string, byte[]>>, bool> Write { get; init; } = (string rpf, IReadOnlyList<KeyValuePair<string, byte[]>> files) => PatchCustomizationSupport.ReplaceFilesInLiveArchive(rpf, files, out int _, out List<string> skippedPaths) && skippedPaths.Count == 0;

		public Func<string, List<string>> Find { get; init; } = (string rpf) => PatchCustomizationSupport.FindFilesByContentInLiveArchive(rpf, (string n) => n.Equals("mp_gamer_info.gfx", StringComparison.OrdinalIgnoreCase), HudTargetHpGfx.LooksLikeGamerInfo);

		public Func<byte[], HudTargetHpPart, Task<byte[]>>? Build { get; init; }
	}

	internal static string? DirOverride;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNameCaseInsensitive = true
	};

	public static string Root
	{
		get
		{
			string? obj = DirOverride ?? AppDataRoot.Dir("hud_elements");
			Directory.CreateDirectory(obj);
			return obj;
		}
	}

	private static string StatePath => Path.Combine(Root, "target_hp.json");

	private static string OriginalsDir => Path.Combine(Root, "originals");

	public static HudTargetHpInstalled? ReadInstalled()
	{
		try
		{
			if (!File.Exists(StatePath))
			{
				return null;
			}
			HudTargetHpInstalled hudTargetHpInstalled = JsonSerializer.Deserialize<HudTargetHpInstalled>(File.ReadAllText(StatePath), Json);
			return (hudTargetHpInstalled != null && !string.IsNullOrEmpty(hudTargetHpInstalled.Path) && !string.IsNullOrEmpty(hudTargetHpInstalled.Written)) ? hudTargetHpInstalled : null;
		}
		catch
		{
			return null;
		}
	}

	internal static void WriteInstalled(HudTargetHpInstalled? s)
	{
		if (s == null)
		{
			try
			{
				if (File.Exists(StatePath))
				{
					File.Delete(StatePath);
				}
			}
			catch
			{
			}
			try
			{
				if (Directory.Exists(OriginalsDir))
				{
					Directory.Delete(OriginalsDir, recursive: true);
				}
				return;
			}
			catch
			{
				return;
			}
		}
		File.WriteAllText(StatePath + ".tmp", JsonSerializer.Serialize(s, Json), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		File.Move(StatePath + ".tmp", StatePath, overwrite: true);
		try
		{
			foreach (string item in Directory.EnumerateFiles(OriginalsDir, "*.bin"))
			{
				if (!string.Equals(Path.GetFileNameWithoutExtension(item), s.Before, StringComparison.OrdinalIgnoreCase))
				{
					try
					{
						File.Delete(item);
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
	}

	internal static void SaveOriginal(byte[] bytes)
	{
		Directory.CreateDirectory(OriginalsDir);
		string text = Path.Combine(OriginalsDir, FxJournal.Sha(bytes) + ".bin");
		if (!File.Exists(text))
		{
			File.WriteAllBytes(text + ".tmp", bytes);
			File.Move(text + ".tmp", text, overwrite: true);
		}
	}

	internal static byte[]? LoadOriginal(string sha)
	{
		try
		{
			string path = Path.Combine(OriginalsDir, Path.GetFileName(sha) + ".bin");
			if (!File.Exists(path))
			{
				return null;
			}
			byte[] array = File.ReadAllBytes(path);
			return string.Equals(FxJournal.Sha(array), sha, StringComparison.OrdinalIgnoreCase) ? array : null;
		}
		catch
		{
			return null;
		}
	}

	public static (string Path, byte[] Bytes)? Locate(string updateRpf, Io io)
	{
		string[] defaultPaths = HudTargetHpGfx.DefaultPaths;
		foreach (string text in defaultPaths)
		{
			byte[] array = io.Extract(updateRpf, text);
			if (array != null && HudTargetHpGfx.LooksLikeGamerInfo(array))
			{
				return (text, array);
			}
		}
		foreach (string item in io.Find(updateRpf).Select(FxLiveBase.Norm))
		{
			byte[] array2 = io.Extract(updateRpf, item);
			if (array2 != null)
			{
				return (item, array2);
			}
		}
		return null;
	}

	public static HudTargetHpStatus Status(string? updateRpf, Io? io = null)
	{
		if (io == null)
		{
			io = new Io();
		}
		HudTargetHpInstalled hudTargetHpInstalled = ReadInstalled();
		HudTargetHpPart installed = ((hudTargetHpInstalled != null) ? HudTargetHpPart.Parse(hudTargetHpInstalled.Part) : null);
		if (hudTargetHpInstalled == null || string.IsNullOrEmpty(updateRpf) || !File.Exists(updateRpf))
		{
			return new HudTargetHpStatus(installed, InGame: false, Foreign: false, hudTargetHpInstalled?.Path);
		}
		byte[] array = io.Extract(updateRpf, hudTargetHpInstalled.Path);
		bool flag = array != null && string.Equals(FxJournal.Sha(array), hudTargetHpInstalled.Written, StringComparison.OrdinalIgnoreCase);
		return new HudTargetHpStatus(installed, flag, !flag, hudTargetHpInstalled.Path);
	}

	public static async Task<bool> ApplyAsync(string updateRpf, HudTargetHpPart? part, Io io)
	{
		if (part != null && part.IsStock)
		{
			part = null;
		}
		HudTargetHpInstalled hudTargetHpInstalled = ReadInstalled();
		if (part == null)
		{
			if (hudTargetHpInstalled == null)
			{
				return false;
			}
			byte[] array = io.Extract(updateRpf, hudTargetHpInstalled.Path);
			if (array == null || !string.Equals(FxJournal.Sha(array), hudTargetHpInstalled.Written, StringComparison.OrdinalIgnoreCase))
			{
				WriteInstalled(null);
				return false;
			}
			byte[] value = LoadOriginal(hudTargetHpInstalled.Before) ?? throw new HudException("noOriginal");
			if (!io.Write(updateRpf, new KeyValuePair<string, byte[]>[1]
			{
				new KeyValuePair<string, byte[]>(hudTargetHpInstalled.Path, value)
			}))
			{
				throw new HudException("writeFailed");
			}
			WriteInstalled(null);
			return true;
		}
		byte[] array2 = ((hudTargetHpInstalled != null) ? io.Extract(updateRpf, hudTargetHpInstalled.Path) : null);
		string path;
		byte[] baseGfx;
		if (hudTargetHpInstalled != null && array2 != null && string.Equals(FxJournal.Sha(array2), hudTargetHpInstalled.Written, StringComparison.OrdinalIgnoreCase))
		{
			if (hudTargetHpInstalled.Part == part.Json())
			{
				return false;
			}
			path = hudTargetHpInstalled.Path;
			baseGfx = LoadOriginal(hudTargetHpInstalled.Before) ?? throw new HudException("noOriginal");
		}
		else
		{
			(path, baseGfx) = Locate(updateRpf, io) ?? throw new HudException("notFound");
			if (HudTargetHpGfx.HasOurs(baseGfx))
			{
				throw new HudException("alreadyOurs");
			}
		}
		if (io.Build == null)
		{
			throw new HudException("tool", ("step", "java"));
		}
		byte[] array3 = await io.Build(baseGfx, part);
		SaveOriginal(baseGfx);
		if (!io.Write(updateRpf, new KeyValuePair<string, byte[]>[1]
		{
			new KeyValuePair<string, byte[]>(path, array3)
		}))
		{
			throw new HudException("writeFailed");
		}
		WriteInstalled(new HudTargetHpInstalled
		{
			Path = path,
			Before = FxJournal.Sha(baseGfx),
			Written = FxJournal.Sha(array3),
			Part = part.Json(),
			At = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
		});
		return true;
	}
}
