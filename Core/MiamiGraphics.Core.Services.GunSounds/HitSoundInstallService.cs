using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class HitSoundInstallService
{
	public delegate bool UpdateWriter(string archive, IReadOnlyList<KeyValuePair<string, byte[]>> files);

	private const string StateFile = "state.json";

	private const string SoundsBaseFile = "sounds_base.dat54.rel";

	private const string BankPrevFile = "bank_prev.awc";

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	private const string Head = "head";

	private const string Body = "body";

	public static UpdateWriter DefaultUpdateWriter { get; } = (string archive, IReadOnlyList<KeyValuePair<string, byte[]>> files) => PatchCustomizationSupport.ReplaceFilesInLiveArchive(archive, files, out int appliedCount, out List<string> _) && appliedCount == files.Count;

	public static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	public static string SoundFile(string stateDir, string part)
	{
		return Path.Combine(stateDir, part + ".wav");
	}

	public static HitSoundState? ReadState(string stateDir)
	{
		try
		{
			string path = Path.Combine(stateDir, "state.json");
			return File.Exists(path) ? JsonSerializer.Deserialize<HitSoundState>(File.ReadAllText(path)) : null;
		}
		catch
		{
			return null;
		}
	}

	private static void WriteState(string stateDir, HitSoundState s)
	{
		Directory.CreateDirectory(stateDir);
		string text = Path.Combine(stateDir, "state.json");
		File.WriteAllText(text + ".tmp", JsonSerializer.Serialize(s, Json));
		File.Move(text + ".tmp", text, overwrite: true);
	}

	private static void WriteAtomic(string path, byte[] bytes)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		File.WriteAllBytes(path + ".tmp", bytes);
		File.Move(path + ".tmp", path, overwrite: true);
	}

	public static HitSoundStatus Status(HitSoundPaths paths)
	{
		HitSoundState hitSoundState = ReadState(paths.StateDir);
		byte[] array = GunSoundArchives.TryRead(paths.Sounds);
		if (array == null)
		{
			return new HitSoundStatus(Array.Empty<string>(), BankOurs: false, hitSoundState, Readable: false);
		}
		bool bankOurs = false;
		if (hitSoundState != null)
		{
			string bankSha = hitSoundState.BankSha;
			if (bankSha != null && bankSha.Length > 0)
			{
				byte[] array2 = GunSoundArchives.TryRead(paths.Bank);
				bankOurs = array2 != null && Sha(array2) == hitSoundState.BankSha;
			}
		}
		return new HitSoundStatus(HitSounds.PatchedParts(array), bankOurs, hitSoundState, Readable: true);
	}

	public static byte[] BaseBank(HitSoundPaths paths)
	{
		byte[] array = GunSoundArchives.TryRead(paths.Bank) ?? throw new FileNotFoundException("В RESIDENT.rpf нет банка collision.awc - проверьте файлы игры.", paths.ResidentRpf);
		HitSoundState hitSoundState = ReadState(paths.StateDir);
		string path = Path.Combine(paths.StateDir, "bank_prev.awc");
		if (hitSoundState != null)
		{
			string bankSha = hitSoundState.BankSha;
			if (bankSha != null && bankSha.Length > 0 && Sha(array) == hitSoundState.BankSha && File.Exists(path))
			{
				return File.ReadAllBytes(path);
			}
		}
		return array;
	}

	public static HitSoundState Apply(HitSoundPaths paths, IReadOnlyDictionary<string, WavPcm> sounds, IReadOnlyCollection<uint> spare, IReadOnlyDictionary<string, string>? names = null, string? design = null, UpdateWriter? updateWriter = null, Action<string>? log = null)
	{
		if (updateWriter == null)
		{
			updateWriter = DefaultUpdateWriter;
		}
		if (sounds.Count == 0)
		{
			throw new ArgumentException(Loc.T("error.hitSounds.empty"), "sounds");
		}
		GunSoundKeys.Ensure();
		HitSoundState hitSoundState = ReadState(paths.StateDir);
		byte[] array = GunSoundArchives.TryRead(paths.Sounds) ?? throw new FileNotFoundException("В update.rpf нет x64/audio/config/sounds.dat54.rel - проверьте файлы игры.", paths.UpdateRpf);
		byte[] array2 = array;
		if (HitSounds.PatchedParts(array).Count > 0)
		{
			string path = Path.Combine(paths.StateDir, "sounds_base.dat54.rel");
			if (!File.Exists(path))
			{
				throw new InvalidOperationException(Loc.T("error.hitSounds.noBase"));
			}
			array2 = HitSounds.UnpatchSounds(array, File.ReadAllBytes(path));
		}
		Func<uint, int?> categoryChain = HitSounds.CategoryChain(GunSoundArchives.TryRead(paths.Categories));
		byte[] value = HitSounds.PatchSounds(array2, sounds.Keys.ToList(), categoryChain);
		byte[] array3 = BaseBank(paths);
		byte[] array4 = HitSounds.BuildBank(array3, sounds, spare, out HitSoundBankReport report);
		log?.Invoke($"[hitsounds] банк collision {report.BytesBefore:N0} → {report.BytesAfter:N0} Б, таблица {report.Before.Header}→{report.After.Header}, служебные {report.Before.Metadata}→{report.After.Metadata}, убрано мёртвых дорожек {report.Dropped.Count}, " + string.Join(", ", report.Samples.Select((KeyValuePair<string, int> kv) => $"{kv.Key} {kv.Value} отсч.")));
		WriteAtomic(Path.Combine(paths.StateDir, "bank_prev.awc"), array3);
		WriteAtomic(Path.Combine(paths.StateDir, "sounds_base.dat54.rel"), array2);
		GunSoundSfxBuilder.ApplyAwcPatch(new GunSoundAwcPatch(paths.ResidentRpf, "x64/audio/sfx/RESIDENT.rpf", "collision.awc", array4));
		bool flag;
		try
		{
			flag = updateWriter(paths.UpdateRpf, new KeyValuePair<string, byte[]>[1]
			{
				new KeyValuePair<string, byte[]>("x64/audio/config/sounds.dat54.rel", value)
			});
		}
		catch
		{
			flag = false;
		}
		if (!flag)
		{
			try
			{
				GunSoundSfxBuilder.ApplyAwcPatch(new GunSoundAwcPatch(paths.ResidentRpf, "x64/audio/sfx/RESIDENT.rpf", "collision.awc", array3));
			}
			catch (Exception ex)
			{
				log?.Invoke("[hitsounds] банк не вернулся после неудачной записи update.rpf: " + ex.Message);
			}
			throw new IOException(Loc.T("error.hitSounds.writeFailed"));
		}
		if (Sha(GunSoundArchives.TryRead(paths.Bank) ?? throw new IOException("Банк collision не читается после записи.")) != Sha(array4))
		{
			throw new IOException("Банк collision после записи не тот, что собран.");
		}
		List<string> list = HitSounds.PatchedParts(GunSoundArchives.TryRead(paths.Sounds) ?? throw new IOException("sounds.dat54 не читается после записи."));
		if (!sounds.Keys.All(list.Contains))
		{
			throw new IOException("После записи удар в sounds.dat54 не ведёт на свой звук.");
		}
		foreach (string part in HitSounds.Parts)
		{
			string path2 = SoundFile(paths.StateDir, part);
			if (sounds.TryGetValue(part, out WavPcm value2))
			{
				WriteAtomic(path2, value2.ToBytes());
			}
			else if (File.Exists(path2))
			{
				File.Delete(path2);
			}
		}
		HitSoundState hitSoundState2 = new HitSoundState
		{
			Parts = HitSounds.Parts.Where(sounds.ContainsKey).ToList(),
			BankSha = Sha(array4),
			InstalledAt = DateTime.UtcNow,
			Names = new Dictionary<string, string>(names ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase),
			Design = (design ?? hitSoundState?.Design)
		};
		WriteState(paths.StateDir, hitSoundState2);
		return hitSoundState2;
	}

	public static HitSoundState? Reapply(HitSoundPaths paths, IReadOnlyCollection<uint> spare, UpdateWriter? updateWriter = null, Action<string>? log = null)
	{
		HitSoundState hitSoundState = ReadState(paths.StateDir);
		if (hitSoundState != null)
		{
			List<string> parts = hitSoundState.Parts;
			if (parts != null && parts.Count > 0)
			{
				Dictionary<string, WavPcm> dictionary = new Dictionary<string, WavPcm>(StringComparer.OrdinalIgnoreCase);
				foreach (string part in hitSoundState.Parts)
				{
					string path = SoundFile(paths.StateDir, part);
					if (!File.Exists(path))
					{
						return null;
					}
					dictionary[part] = WavPcm.ReadFile(path);
				}
				return Apply(paths, dictionary, spare, hitSoundState.Names, hitSoundState.Design, updateWriter, log);
			}
		}
		return null;
	}

	public static bool Remove(HitSoundPaths paths, UpdateWriter? updateWriter = null, Action<string>? log = null)
	{
		if (updateWriter == null)
		{
			updateWriter = DefaultUpdateWriter;
		}
		GunSoundKeys.Ensure();
		HitSoundState hitSoundState = ReadState(paths.StateDir);
		byte[] array = GunSoundArchives.TryRead(paths.Sounds);
		if (array != null && HitSounds.PatchedParts(array).Count > 0)
		{
			string path = Path.Combine(paths.StateDir, "sounds_base.dat54.rel");
			if (!File.Exists(path))
			{
				throw new InvalidOperationException(Loc.T("error.hitSounds.noBase"));
			}
			byte[] value = HitSounds.UnpatchSounds(array, File.ReadAllBytes(path));
			if (!updateWriter(paths.UpdateRpf, new KeyValuePair<string, byte[]>[1]
			{
				new KeyValuePair<string, byte[]>("x64/audio/config/sounds.dat54.rel", value)
			}))
			{
				throw new IOException(Loc.T("error.hitSounds.writeFailed"));
			}
		}
		string path2 = Path.Combine(paths.StateDir, "bank_prev.awc");
		byte[] array2 = GunSoundArchives.TryRead(paths.Bank);
		if (hitSoundState != null)
		{
			string bankSha = hitSoundState.BankSha;
			if (bankSha != null && bankSha.Length > 0 && array2 != null && Sha(array2) == hitSoundState.BankSha)
			{
				if (!File.Exists(path2))
				{
					throw new InvalidOperationException("Прежнего банка collision нет - дорожки попадания не снять.");
				}
				GunSoundSfxBuilder.ApplyAwcPatch(new GunSoundAwcPatch(paths.ResidentRpf, "x64/audio/sfx/RESIDENT.rpf", "collision.awc", File.ReadAllBytes(path2)));
				goto IL_013d;
			}
		}
		if (hitSoundState != null)
		{
			log?.Invoke("[hitsounds] банк collision уже не наш (звуковой пак или проверка файлов) - не трогаю");
		}
		goto IL_013d;
		IL_013d:
		string[] array3 = new string[5] { "state.json", "sounds_base.dat54.rel", "bank_prev.awc", "head.wav", "body.wav" };
		foreach (string path3 in array3)
		{
			try
			{
				File.Delete(Path.Combine(paths.StateDir, path3));
			}
			catch
			{
			}
		}
		return true;
	}
}
