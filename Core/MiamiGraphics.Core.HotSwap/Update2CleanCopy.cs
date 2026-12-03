using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.System;
using MiamiGraphics.Core.System.Disk;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.HotSwap;

public static class Update2CleanCopy
{
	internal sealed class CopyState
	{
		public string? Gta { get; set; }

		public long CopyLength { get; set; }

		public string? CopySig { get; set; }

		public string? TakenAtUtc { get; set; }

		public List<string> Written { get; set; } = new List<string>();
	}

	public enum Plan
	{
		None,
		Take,
		Keep,
		Retake
	}

	public const string Rel = "update\\update2.rpf";

	private const string FileName = "update2.rpf";

	private const string StateFile = "state.json";

	private const int MaxWritten = 32;

	public const long FreeSpaceReserveBytes = 1073741824L;

	private static readonly object Gate = new object();

	public static bool Enabled { get; set; }

	public static Func<string, string?>? OursElsewhere { get; set; }

	public static Func<string, string?>? ForgetElsewhere { get; set; }

	public static Action<string>? Logger { get; set; }

	public static string DefaultRoot => AppDataRoot.BackupDir("update2");

	public static string FolderFor(string gtaRoot)
	{
		return Path.Combine(DefaultRoot, Key(gtaRoot));
	}

	internal static string Key(string gtaRoot)
	{
		string s = Path.GetFullPath(gtaRoot).TrimEnd('\\', '/').ToUpperInvariant();
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)), 0, 6).ToLowerInvariant();
	}

	public static string CopyPath(string folder)
	{
		return Path.Combine(folder, "update2.rpf");
	}

	public static string GamePath(string gtaRoot)
	{
		return HotSwapPaths.GamePath(gtaRoot, "update\\update2.rpf");
	}

	internal static string? GameRootOf(string? path)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(path))
			{
				return null;
			}
			string fullPath = Path.GetFullPath(path);
			if (!Path.GetFileName(fullPath).Equals("update2.rpf", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			string directoryName = Path.GetDirectoryName(fullPath);
			if (directoryName == null || !Path.GetFileName(directoryName).Equals("update", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			string directoryName2 = Path.GetDirectoryName(directoryName);
			if (directoryName2 == null)
			{
				return null;
			}
			return (File.Exists(Path.Combine(directoryName2, "GTA5.exe")) || File.Exists(Path.Combine(directoryName2, "GTA5_Enhanced.exe"))) ? directoryName2 : null;
		}
		catch
		{
			return null;
		}
	}

	internal static CopyState? ReadState(string folder)
	{
		try
		{
			string path = Path.Combine(folder, "state.json");
			if (!File.Exists(path))
			{
				return null;
			}
			CopyState copyState = JsonSerializer.Deserialize<CopyState>(File.ReadAllText(path));
			if (copyState != null)
			{
				CopyState copyState2 = copyState;
				if (copyState2.Written == null)
				{
					List<string> list = (copyState2.Written = new List<string>());
				}
			}
			return copyState;
		}
		catch
		{
			return null;
		}
	}

	private static void WriteState(string folder, CopyState s)
	{
		Directory.CreateDirectory(folder);
		AtomicFile.WriteAllText(Path.Combine(folder, "state.json"), JsonSerializer.Serialize(s));
	}

	public static string? Existing(string folder)
	{
		try
		{
			string text = CopyPath(folder);
			FileInfo fileInfo = new FileInfo(text);
			if (!fileInfo.Exists || fileInfo.Length == 0L)
			{
				return null;
			}
			CopyState copyState = ReadState(folder);
			return (copyState != null && copyState.CopyLength == fileInfo.Length && !string.IsNullOrEmpty(copyState.CopySig)) ? text : null;
		}
		catch
		{
			return null;
		}
	}

	public static bool LiveIsCopy(string folder, string gtaRoot)
	{
		try
		{
			string text = Existing(folder);
			if (text == null)
			{
				return false;
			}
			FileInfo fileInfo = new FileInfo(GamePath(gtaRoot));
			if (!fileInfo.Exists || fileInfo.Length != new FileInfo(text).Length)
			{
				return false;
			}
			string text2 = HotSwapFileOps.ContentSig(fileInfo.FullName);
			return text2.Length > 0 && string.Equals(text2, ReadState(folder)?.CopySig, StringComparison.Ordinal);
		}
		catch
		{
			return false;
		}
	}

	public static bool? LiveAsWeLeftIt(string folder, string gtaRoot)
	{
		CopyState copyState = ReadState(folder);
		if (copyState == null || copyState.Written.Count == 0)
		{
			return null;
		}
		string text = HotSwapFileOps.ContentSig(GamePath(gtaRoot));
		if (text.Length == 0)
		{
			return null;
		}
		return copyState.Written.Contains(text, StringComparer.Ordinal);
	}

	public static void NoteWritten(string folder, string gtaRoot)
	{
		string text = HotSwapFileOps.ContentSig(GamePath(gtaRoot));
		if (text.Length == 0)
		{
			return;
		}
		lock (Gate)
		{
			CopyState copyState = ReadState(folder) ?? new CopyState
			{
				Gta = Path.GetFullPath(gtaRoot)
			};
			copyState.Written.Remove(text);
			copyState.Written.Add(text);
			while (copyState.Written.Count > 32)
			{
				copyState.Written.RemoveAt(0);
			}
			WriteState(folder, copyState);
		}
	}

	public static string? OursInside(string update2Path)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(update2Path);
			IArchiveDirectory[] directories = rageArchiveWrapper.Root.GetDirectories();
			foreach (IArchiveDirectory archiveDirectory in directories)
			{
				if (archiveDirectory.Name.StartsWith("miami_", StringComparison.OrdinalIgnoreCase) || Update2Places.IsRoutedDir(archiveDirectory.Name))
				{
					return "папка мест " + archiveDirectory.Name;
				}
			}
			IArchiveDirectory archiveDirectory2 = UpdatePair.FindDir(rageArchiveWrapper.Root, "x64/models/cdimages");
			if (archiveDirectory2 != null)
			{
				IArchiveFile archiveFile = archiveDirectory2.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.StartsWith("miami_", StringComparison.OrdinalIgnoreCase));
				if (archiveFile != null)
				{
					return "словарь мест " + archiveFile.Name;
				}
			}
			OtherTweaksService.Tweak[] array = new OtherTweaksService.Tweak[2]
			{
				OtherTweaksService.Snow,
				OtherTweaksService.Puddles
			};
			foreach (OtherTweaksService.Tweak tweak in array)
			{
				if (tweak.Effect == null)
				{
					continue;
				}
				foreach (string path in tweak.Paths)
				{
					byte[] array2 = OtherTweaksService.ReadOne(rageArchiveWrapper.Root, path);
					if (array2 != null)
					{
						bool? flag;
						try
						{
							flag = tweak.Effect(path, array2);
						}
						catch (Exception ex)
						{
							HotSwapLog.Write("update2-copy", $"{path}: эффект «{tweak.Id}» не разобран ({ex.GetType().Name}: {ex.Message})");
							flag = null;
						}
						if (flag == true)
						{
							return "правка «" + tweak.Id + "» в " + path;
						}
					}
				}
			}
			return null;
		}
		catch (Exception ex2)
		{
			return $"update2.rpf не прочитан ({ex2.GetType().Name}: {ex2.Message})";
		}
	}

	private static string? OursAnywhere(string update2Path, string gtaRoot)
	{
		string text = OursInside(update2Path);
		if (text != null)
		{
			return text;
		}
		try
		{
			return OursElsewhere?.Invoke(gtaRoot);
		}
		catch (Exception ex)
		{
			return "журнал правок не прочитан (" + ex.GetType().Name + ")";
		}
	}

	public static Plan Decide(bool backupExists, bool oursInside, bool liveIsCopy, bool? liveAsWeLeftIt)
	{
		if (liveIsCopy)
		{
			return Plan.Keep;
		}
		Plan result = (backupExists ? Plan.Keep : Plan.None);
		if (oursInside)
		{
			return result;
		}
		if (liveAsWeLeftIt.HasValue)
		{
			if (liveAsWeLeftIt == true)
			{
				return result;
			}
			return (!backupExists) ? Plan.Take : Plan.Retake;
		}
		return (!backupExists) ? Plan.Take : Plan.Keep;
	}

	public static bool TryTake(string folder, string gtaRoot, out string why)
	{
		why = "";
		string text = GamePath(gtaRoot);
		string text2 = CopyPath(folder);
		string text3 = text2 + ".tmp";
		try
		{
			long length = new FileInfo(text).Length;
			Directory.CreateDirectory(folder);
			long num = AppDataRoot.FreeSpaceBytes(text2);
			if (num > 0 && num < length + 1073741824)
			{
				why = $"мало места: нужно {length >> 20} МБ и запас, свободно {num >> 20} МБ";
				return false;
			}
			HotSwapFileOps.DeleteQuiet(text3);
			GovernedCopy.CopyFile(text, text3, overwrite: true, "копия update2.rpf");
			string text4 = HotSwapFileOps.ContentSig(text3);
			if (new FileInfo(text3).Length != length || text4.Length == 0 || !string.Equals(text4, HotSwapFileOps.ContentSig(text), StringComparison.Ordinal))
			{
				HotSwapFileOps.DeleteQuiet(text3);
				why = "копия не сошлась с файлом игры (длина или подпись)";
				return false;
			}
			lock (Gate)
			{
				HotSwapFileOps.DeleteQuiet(Path.Combine(folder, "state.json"));
				File.Move(text3, text2, overwrite: true);
				WriteState(folder, new CopyState
				{
					Gta = Path.GetFullPath(gtaRoot),
					CopyLength = length,
					CopySig = text4,
					TakenAtUtc = DateTime.UtcNow.ToString("O")
				});
			}
			return true;
		}
		catch (Exception ex)
		{
			HotSwapFileOps.DeleteQuiet(text3);
			why = ex.GetType().Name + ": " + ex.Message;
			return false;
		}
	}

	public static string? CleanSource(string folder, string gtaRoot, out string why)
	{
		string text = Existing(folder);
		if (text == null)
		{
			why = "копии нет (места или правки ставились до неё, или она не снялась)";
			return null;
		}
		string text2 = GamePath(gtaRoot);
		if (!File.Exists(text2))
		{
			why = "update2.rpf в игре нет";
			return null;
		}
		if (LiveIsCopy(folder, gtaRoot))
		{
			why = "в игре файл как копия (" + text + ") - замораживать нечего";
			return text;
		}
		string text3 = OursAnywhere(text2, gtaRoot);
		if (text3 != null)
		{
			why = "в update2.rpf наше (" + text3 + "), источник - копия " + text;
			return text;
		}
		if (LiveAsWeLeftIt(folder, gtaRoot) == true)
		{
			why = "update2.rpf таков, каким его оставил лаунчер, источник - копия " + text;
			return text;
		}
		if (Retake(folder, gtaRoot, "включение режима", out string why2))
		{
			why = "нашего в update2.rpf нет, файл с тех пор переписан не нами (Rockstar Launcher) - копия снята с него заново (" + why2 + "), замораживать нечего";
			return text;
		}
		why = "нашего в update2.rpf нет, и файл с тех пор переписан не нами (Rockstar Launcher) - прежнюю копию не беру (устарела), новую не снял: " + why2;
		return null;
	}

	public static bool ReplacedUnderMode(string gtaRoot)
	{
		try
		{
			if (!GameFileSwapper.ReadSet(gtaRoot).Any((string r) => string.Equals(HotSwapPaths.NormalizeRel(r), "update\\update2.rpf", StringComparison.OrdinalIgnoreCase)))
			{
				return false;
			}
			if (HotSwapJournal.Read(gtaRoot).Phase != HotSwapPhase.Idle)
			{
				return false;
			}
			string folder = FolderFor(gtaRoot);
			string text = ((Existing(folder) == null) ? null : ReadState(folder)?.CopySig);
			if (string.IsNullOrEmpty(text))
			{
				return false;
			}
			string text2 = HotSwapFileOps.ContentSig(GamePath(gtaRoot));
			return text2.Length > 0 && !string.Equals(text2, text, StringComparison.Ordinal);
		}
		catch
		{
			return false;
		}
	}

	public static bool Refresh(string gtaRoot, bool rockstarReplaced, string area, out string why)
	{
		try
		{
			string folder = FolderFor(gtaRoot);
			string text = GamePath(gtaRoot);
			if (!File.Exists(text))
			{
				why = "update2.rpf в игре нет";
				return false;
			}
			bool flag = Existing(folder) != null;
			if (flag && LiveIsCopy(folder, gtaRoot))
			{
				why = "в игре файл как копия - перебирать нечего";
				return false;
			}
			if (!flag && !rockstarReplaced)
			{
				why = "копии нет, и не видно, что файл вернул Rockstar Launcher - её снимет первая наша запись";
				return false;
			}
			string text2 = OursAnywhere(text, gtaRoot);
			if (text2 != null)
			{
				why = "в update2.rpf наше (" + text2 + ") - копию с него не снимаю";
				return false;
			}
			if (!rockstarReplaced && LiveAsWeLeftIt(folder, gtaRoot) == true)
			{
				why = "update2.rpf таков, каким его оставил лаунчер (раскладка не как у Rockstar) - копию не трогаю";
				return false;
			}
			if (!Retake(folder, gtaRoot, area, out string why2))
			{
				why = "копия не снята заново: " + why2;
				return false;
			}
			why = "копия снята заново с файла игры: " + why2;
			return true;
		}
		catch (Exception ex)
		{
			why = ex.GetType().Name + ": " + ex.Message;
			return false;
		}
	}

	private static bool Retake(string folder, string gtaRoot, string area, out string why)
	{
		RpfIntegrityProbe.Verdict verdict = RpfIntegrityProbe.CheckFile(GamePath(gtaRoot));
		if (!verdict.Ok)
		{
			why = "архив не цел (" + verdict.Reason + ") - Rockstar Launcher, видно, ещё докачивает";
			Log($"{gtaRoot}: {area}: копию update2.rpf заново не снимаю - {why}");
			return false;
		}
		string text = null;
		try
		{
			text = ForgetElsewhere?.Invoke(gtaRoot);
		}
		catch (Exception ex)
		{
			Log($"{gtaRoot}: {area}: журнал правок «Прочего» не сверен ({ex.GetType().Name}: {ex.Message})");
		}
		string text2 = ((text == null) ? "" : ("; из журнала «Прочего» сняты правки, которых в файле больше нет: " + text));
		Stopwatch stopwatch = Stopwatch.StartNew();
		if (!TryTake(folder, gtaRoot, out string why2))
		{
			why = why2 + text2;
			Log($"{gtaRoot}: {area}: копия update2.rpf заново не снята ({why2}){text2}");
			return false;
		}
		why = $"{new FileInfo(CopyPath(folder)).Length >> 20} МБ, {stopwatch.ElapsedMilliseconds} мс{text2}";
		Log($"{gtaRoot}: {area}: update2.rpf переписан не нами (Rockstar Launcher) - копия снята заново ({why})" + " - режим Rockstar возьмёт её чистым файлом");
		return true;
	}

	private static void Log(string msg)
	{
		HotSwapLog.Write("update2-copy", msg);
		try
		{
			Logger?.Invoke(msg);
		}
		catch
		{
		}
	}

	public static void BeforeWrite(string path)
	{
		if (!Enabled)
		{
			return;
		}
		string text = GameRootOf(path);
		if (text == null)
		{
			return;
		}
		try
		{
			string folder = FolderFor(text);
			bool flag = Existing(folder) != null;
			bool flag2 = flag && LiveIsCopy(folder, text);
			string text2 = (flag2 ? null : OursAnywhere(GamePath(text), text));
			bool? liveAsWeLeftIt = ((flag2 || text2 != null) ? ((bool?)null) : LiveAsWeLeftIt(folder, text));
			Plan plan = Decide(flag, text2 != null, flag2, liveAsWeLeftIt);
			if (plan == Plan.None || plan == Plan.Keep)
			{
				if (text2 != null)
				{
					NoteWritten(folder, text);
				}
				if (plan == Plan.None)
				{
					Log($"{text}: копию update2.rpf не снимаю - в нём уже не файл Rockstar ({text2 ?? "наше снято на месте, Rockstar Launcher файл ещё не проверял"}). " + "Режим Rockstar update2.rpf не защитит, пока Rockstar Games Launcher не вернёт свой файл");
				}
			}
			else
			{
				Stopwatch stopwatch = Stopwatch.StartNew();
				if (TryTake(folder, text, out string why))
				{
					Log($"{text}: снята копия update2.rpf ({new FileInfo(CopyPath(folder)).Length >> 20} МБ, {stopwatch.ElapsedMilliseconds} мс)" + ((plan == Plan.Retake) ? " - прежняя заменена: Rockstar Launcher с тех пор переписал файл" : "") + " - режим Rockstar возьмёт её чистым файлом");
				}
				else
				{
					Log(text + ": копия update2.rpf не снята (" + why + ") - режим Rockstar update2.rpf не защитит");
				}
			}
		}
		catch (Exception ex)
		{
			Log($"{text}: копия update2.rpf не снята - {ex.GetType().Name}: {ex.Message}");
		}
	}

	public static void AfterWrite(string path, bool changed = true)
	{
		if (!Enabled)
		{
			return;
		}
		string text = GameRootOf(path);
		if (text == null)
		{
			return;
		}
		if (!changed)
		{
			Log(text + ": запись в update2.rpf ничего не изменила - подпись файла «нашей» не считаю");
			return;
		}
		try
		{
			NoteWritten(FolderFor(text), text);
		}
		catch (Exception ex)
		{
			Log(text + ": подпись update2.rpf не записана - " + ex.Message);
		}
	}
}
