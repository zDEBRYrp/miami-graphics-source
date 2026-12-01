using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundHostService
{
	private const string ContentXml = "content.xml";

	private const string Setup2Xml = "setup2.xml";

	public static GunSoundHostState Inspect(string gtaRoot)
	{
		return InspectStatus(GunSoundHostPaths.ForGame(gtaRoot)).State;
	}

	public static GunSoundHostStatus InspectStatus(GunSoundHostPaths paths, GunSoundTargets? targets = null, Func<string, string>? sha = null)
	{
		if (targets == null)
		{
			targets = GunSoundTargets.Load();
		}
		if (sha == null)
		{
			sha = Sha256File;
		}
		string hostPath = paths.HostPath;
		bool backupAvailable = IsVanillaFile(paths.BackupPath, targets, sha);
		if (!File.Exists(hostPath))
		{
			return new GunSoundHostStatus(GunSoundHostState.Missing, hostPath, 0L, "", backupAvailable, Array.Empty<string>());
		}
		long length = new FileInfo(hostPath).Length;
		string text = "";
		if (length == targets.Host.VanillaSize)
		{
			text = sha(hostPath);
			if (text.Equals(targets.Host.VanillaSha256, StringComparison.OrdinalIgnoreCase))
			{
				return new GunSoundHostStatus(GunSoundHostState.Vanilla, hostPath, length, text, backupAvailable, Array.Empty<string>());
			}
		}
		GunSoundKeys.Ensure();
		List<string> ourGuns = ReadOurGuns(hostPath, out var ours);
		return new GunSoundHostStatus(ours ? GunSoundHostState.Ours : GunSoundHostState.Foreign, hostPath, length, text, backupAvailable, ourGuns);
	}

	public static bool IsVanillaFile(string path, GunSoundTargets? targets = null, Func<string, string>? sha = null)
	{
		try
		{
			if (targets == null)
			{
				targets = GunSoundTargets.Load();
			}
			if (!File.Exists(path) || new FileInfo(path).Length != targets.Host.VanillaSize)
			{
				return false;
			}
			return (sha ?? new Func<string, string>(Sha256File))(path).Equals(targets.Host.VanillaSha256, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private static List<string> ReadOurGuns(string path, out bool ours)
	{
		ours = false;
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.Ordinal);
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = OpenReadAs(path, Path.GetFileName(path));
			IArchiveDirectory archiveDirectory = GunSoundArchives.Dir(rageArchiveWrapper.Root, "x64/audio");
			if (archiveDirectory != null)
			{
				if (archiveDirectory.GetFiles().Any((IArchiveFile f) => GunSoundGameIndex.IsOwnRelName(f.Name)))
				{
					ours = true;
				}
				foreach (IArchiveDirectory item in archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals("sfx", StringComparison.OrdinalIgnoreCase))?.GetDirectories().Where((IArchiveDirectory d) => GunSoundGameIndex.IsOwnWaveFolder(d.Name)) ?? Enumerable.Empty<IArchiveDirectory>())
				{
					ours = true;
					IArchiveFile[] files = item.GetFiles();
					for (int num = 0; num < files.Length; num++)
					{
						string text = GunSoundPackLayout.KeyOfAwc(files[num].Name);
						if (text != null)
						{
							sortedSet.Add(text);
						}
					}
				}
			}
		}
		catch
		{
		}
		return sortedSet.ToList();
	}

	public static GunSoundHostBase DetectBase(GunSoundHostPaths paths, GunSoundTargets? targets = null, Func<string, string>? sha = null)
	{
		if (targets == null)
		{
			targets = GunSoundTargets.Load();
		}
		if (!IsVanillaFile(paths.BackupPath, targets, sha) || !File.Exists(paths.HostPath))
		{
			return GunSoundHostBase.Foreign;
		}
		try
		{
			GunSoundKeys.Ensure();
			string fileName = Path.GetFileName(paths.HostPath);
			using RageArchiveWrapper7 rageArchiveWrapper = OpenReadAs(paths.HostPath, fileName);
			using RageArchiveWrapper7 rageArchiveWrapper2 = OpenReadAs(paths.BackupPath, fileName);
			Dictionary<string, IArchiveFile> dictionary = (from x in GunSoundArchives.List(rageArchiveWrapper.Root)
				where !GunSoundPackLayout.IsOurArchivePath(x.path)
				select x).ToDictionary(((string path, IArchiveFile file) x) => x.path.ToLowerInvariant(), ((string path, IArchiveFile file) x) => x.file);
			Dictionary<string, IArchiveFile> dictionary2 = GunSoundArchives.List(rageArchiveWrapper2.Root).ToDictionary(((string path, IArchiveFile file) x) => x.path.ToLowerInvariant(), ((string path, IArchiveFile file) x) => x.file);
			if (!dictionary.Keys.OrderBy((string x) => x, StringComparer.Ordinal).SequenceEqual(dictionary2.Keys.OrderBy((string x) => x, StringComparer.Ordinal)))
			{
				return GunSoundHostBase.Foreign;
			}
			foreach (var (text2, f) in dictionary)
			{
				bool flag = ((text2 == "content.xml" || text2 == "setup2.xml") ? true : false);
				if (!flag && !SHA256.HashData(GunSoundArchives.Read(f)).AsSpan().SequenceEqual(SHA256.HashData(GunSoundArchives.Read(dictionary2[text2]))))
				{
					return GunSoundHostBase.Foreign;
				}
			}
			if (!dictionary.ContainsKey("content.xml"))
			{
				return GunSoundHostBase.Foreign;
			}
			XDocument xDocument = ParseXml(GunSoundArchives.Read(dictionary["content.xml"]));
			RemoveOurEntries(xDocument);
			XDocument xDocument2 = ParseXml(GunSoundArchives.Read(dictionary2["content.xml"]));
			if (Canon(xDocument.Root) != Canon(xDocument2.Root))
			{
				return GunSoundHostBase.Foreign;
			}
			if (dictionary.ContainsKey("setup2.xml"))
			{
				XDocument xDocument3 = ParseXml(GunSoundArchives.Read(dictionary["setup2.xml"]));
				RemoveOurSetupEntries(xDocument3);
				XDocument xDocument4 = ParseXml(GunSoundArchives.Read(dictionary2["setup2.xml"]));
				if (Canon(xDocument3.Root) != Canon(xDocument4.Root))
				{
					return GunSoundHostBase.Foreign;
				}
			}
			return GunSoundHostBase.Vanilla;
		}
		catch
		{
			return GunSoundHostBase.Foreign;
		}
	}

	public static GunSoundHostResult Apply(string gtaRoot, GunSoundPayload payload)
	{
		return Apply(GunSoundHostPaths.ForGame(gtaRoot), payload);
	}

	public static GunSoundHostResult Apply(GunSoundHostPaths paths, GunSoundPayload payload, GunSoundTargets? targets = null, Func<string, string>? sha = null, Action<string>? log = null)
	{
		ValidatePayload(payload);
		if (targets == null)
		{
			targets = GunSoundTargets.Load();
		}
		if (sha == null)
		{
			sha = Sha256File;
		}
		GunSoundKeys.Ensure();
		RecoverInterruptedSwap(paths, log);
		GunSoundHostStatus gunSoundHostStatus = InspectStatus(paths, targets, sha);
		GunSoundHostBase gunSoundHostBase;
		string text;
		switch (gunSoundHostStatus.State)
		{
		case GunSoundHostState.Missing:
			throw new FileNotFoundException("patch2023_02/dlc.rpf не найден - проверьте файлы игры.", paths.HostPath);
		case GunSoundHostState.Vanilla:
			EnsureBackup(paths, targets, sha, log);
			gunSoundHostBase = GunSoundHostBase.Vanilla;
			text = "rebuild-from-backup";
			break;
		case GunSoundHostState.Ours:
			gunSoundHostBase = DetectBase(paths, targets, sha);
			text = ((gunSoundHostBase == GunSoundHostBase.Vanilla) ? "rebuild-from-backup" : "surgical");
			break;
		default:
			gunSoundHostBase = GunSoundHostBase.Foreign;
			text = "surgical";
			break;
		}
		log?.Invoke($"[gunsounds] хост {gunSoundHostStatus.State}, основа {gunSoundHostBase}, способ {text}");
		string source = ((text == "rebuild-from-backup") ? paths.BackupPath : paths.HostPath);
		MutateCopyAndSwap(paths.HostPath, source, (RageArchiveWrapper7 arc) =>
		{
			WriteOurs(arc, payload, targets);
		}, (string work) =>
		{
			VerifyOurs(work, Path.GetFileName(paths.HostPath), payload, targets);
		});
		GunSoundHostStatus gunSoundHostStatus2 = InspectStatus(paths, targets, sha);
		if (gunSoundHostStatus2.State != GunSoundHostState.Ours)
		{
			throw new InvalidOperationException($"После вшивки хост не распознаётся как наш ({gunSoundHostStatus2.State}).");
		}
		string hostSha = (string.IsNullOrEmpty(gunSoundHostStatus2.Sha256) ? sha(paths.HostPath) : gunSoundHostStatus2.Sha256);
		return new GunSoundHostResult(gunSoundHostStatus.State, gunSoundHostStatus2.State, gunSoundHostBase, hostSha, gunSoundHostStatus2.SizeBytes, gunSoundHostStatus2.OurGuns, text);
	}

	public static GunSoundHostResult Remove(string gtaRoot)
	{
		return Remove(GunSoundHostPaths.ForGame(gtaRoot));
	}

	public static GunSoundHostResult Remove(GunSoundHostPaths paths, GunSoundTargets? targets = null, Func<string, string>? sha = null, Action<string>? log = null)
	{
		if (targets == null)
		{
			targets = GunSoundTargets.Load();
		}
		if (sha == null)
		{
			sha = Sha256File;
		}
		GunSoundKeys.Ensure();
		RecoverInterruptedSwap(paths, log);
		GunSoundHostStatus gunSoundHostStatus = InspectStatus(paths, targets, sha);
		if (gunSoundHostStatus.State != GunSoundHostState.Ours)
		{
			return new GunSoundHostResult(gunSoundHostStatus.State, gunSoundHostStatus.State, null, gunSoundHostStatus.Sha256, gunSoundHostStatus.SizeBytes, Array.Empty<string>(), "none");
		}
		GunSoundHostBase gunSoundHostBase = DetectBase(paths, targets, sha);
		string text;
		if (gunSoundHostBase == GunSoundHostBase.Vanilla)
		{
			text = "restore-backup";
			RestoreBackup(paths, targets, sha);
		}
		else
		{
			text = "surgical";
			MutateCopyAndSwap(paths.HostPath, paths.HostPath, (RageArchiveWrapper7 arc) =>
			{
				RemoveOurs(arc);
			}, (string work) =>
			{
				VerifyNotOurs(work, Path.GetFileName(paths.HostPath));
			});
		}
		log?.Invoke($"[gunsounds] снято: основа {gunSoundHostBase}, способ {text}");
		GunSoundHostStatus gunSoundHostStatus2 = InspectStatus(paths, targets, sha);
		if (gunSoundHostStatus2.State == GunSoundHostState.Ours)
		{
			throw new InvalidOperationException(Loc.T("error.gunSounds.hostStillOurs"));
		}
		string hostSha = (string.IsNullOrEmpty(gunSoundHostStatus2.Sha256) ? sha(paths.HostPath) : gunSoundHostStatus2.Sha256);
		return new GunSoundHostResult(gunSoundHostStatus.State, gunSoundHostStatus2.State, gunSoundHostBase, hostSha, gunSoundHostStatus2.SizeBytes, Array.Empty<string>(), text);
	}

	public static bool RecoverInterruptedSwap(string gtaRoot, Action<string>? log = null)
	{
		return RecoverInterruptedSwap(GunSoundHostPaths.ForGame(gtaRoot), log);
	}

	public static bool RecoverInterruptedSwap(GunSoundHostPaths paths, Action<string>? log = null)
	{
		bool result = false;
		string text = paths.HostPath + ".mgold";
		try
		{
			if (!File.Exists(paths.HostPath) && File.Exists(text))
			{
				File.Move(text, paths.HostPath);
				result = true;
				log?.Invoke("[gunsounds] прерванная подмена: хост возвращён из .mgold");
			}
			else if (File.Exists(paths.HostPath) && File.Exists(text))
			{
				File.Delete(text);
			}
			string path = Path.Combine(Path.GetDirectoryName(paths.HostPath), ".mgmerge");
			if (Directory.Exists(path))
			{
				Directory.Delete(path, recursive: true);
			}
		}
		catch (Exception ex)
		{
			log?.Invoke("[gunsounds] уборка после прерванной подмены не удалась: " + ex.Message);
		}
		return result;
	}

	private static void ValidatePayload(GunSoundPayload payload)
	{
		if (payload == null)
		{
			throw new ArgumentNullException("payload");
		}
		if (payload.Groups == null || payload.Groups.Count == 0)
		{
			throw new ArgumentException("Пустой пак звуков оружия.", "payload");
		}
		if (payload.Groups.Any((GunSoundPayloadGroup g) => !GunSoundGroups.IsValid(g.Group)) || payload.Groups.Select((GunSoundPayloadGroup g) => g.Group).Distinct().Count() != payload.Groups.Count)
		{
			throw new ArgumentException("Группы пака: только streaming/startup, по разу.", "payload");
		}
		foreach (GunSoundPayloadGroup group in payload.Groups)
		{
			if (group.Dat151.Length == 0 || group.Dat54.Length == 0 || group.Awcs.Count == 0)
			{
				throw new ArgumentException("Пустая группа " + group.Group + " в паке звуков оружия.", "payload");
			}
			foreach (var (text2, array2) in group.Awcs)
			{
				if (!GunSoundPackLayout.IsValidAwcName(text2))
				{
					throw new ArgumentException("Чужое имя банка в паке: " + text2);
				}
				if (array2 == null || array2.Length == 0 || array2.Length > 383588)
				{
					throw new ArgumentException($"Банк {text2} пустой или больше {383588:N0} Б.");
				}
			}
		}
		IGrouping<string, string> grouping = payload.Groups.SelectMany((GunSoundPayloadGroup g) => g.Awcs.Keys).GroupBy((string k) => k, StringComparer.OrdinalIgnoreCase).FirstOrDefault((IGrouping<string, string> x) => x.Count() > 1);
		if (grouping != null)
		{
			throw new ArgumentException("Банк " + grouping.Key + " лежит в двух группах.");
		}
	}

	private static void EnsureBackup(GunSoundHostPaths paths, GunSoundTargets targets, Func<string, string> sha, Action<string>? log)
	{
		if (IsVanillaFile(paths.BackupPath, targets, sha) || !IsVanillaFile(paths.HostPath, targets, sha))
		{
			return;
		}
		Directory.CreateDirectory(Path.GetDirectoryName(paths.BackupPath));
		string text = paths.BackupPath + ".tmp";
		File.Copy(paths.HostPath, text, overwrite: true);
		if (!IsVanillaFile(text, targets, sha))
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
			throw new IOException("Копия patch2023_02 снялась с ошибкой (sha не совпал).");
		}
		File.Move(text, paths.BackupPath, overwrite: true);
		log?.Invoke("[gunsounds] снята ванильная копия хоста: " + paths.BackupPath);
	}

	private static void RestoreBackup(GunSoundHostPaths paths, GunSoundTargets targets, Func<string, string> sha)
	{
		string hostPath = paths.HostPath;
		string text = Path.Combine(Path.GetDirectoryName(hostPath), ".mgmerge");
		string text2 = Path.Combine(text, Path.GetFileName(hostPath));
		try
		{
			if (Directory.Exists(text))
			{
				Directory.Delete(text, recursive: true);
			}
			Directory.CreateDirectory(text);
			File.Copy(paths.BackupPath, text2, overwrite: true);
			if (!IsVanillaFile(text2, targets, sha))
			{
				throw new IOException(Loc.T("error.gunSounds.hostBackupCorrupt"));
			}
			Swap(hostPath, text2);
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
		}
	}

	private static void MutateCopyAndSwap(string target, string source, Action<RageArchiveWrapper7> mutate, Action<string> verify)
	{
		string text = Path.Combine(Path.GetDirectoryName(target), ".mgmerge");
		string text2 = Path.Combine(text, Path.GetFileName(target));
		try
		{
			if (Directory.Exists(text))
			{
				Directory.Delete(text, recursive: true);
			}
			Directory.CreateDirectory(text);
			File.Copy(source, text2, overwrite: true);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text2))
			{
				mutate(rageArchiveWrapper);
				rageArchiveWrapper.Flush();
			}
			if (!PatchCustomizationSupport.FixLiveArchiveChecksums(text2, Array.Empty<string>()))
			{
				throw new InvalidOperationException(Loc.T("error.gunSounds.hostNotSealed"));
			}
			if (PatchCustomizationSupport.IsOpenRootRpf(text2))
			{
				throw new InvalidOperationException(Loc.T("error.gunSounds.hostRootOpen"));
			}
			verify(text2);
			Swap(target, text2);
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
		}
	}

	private static void Swap(string target, string work)
	{
		string text = target + ".mgold";
		try
		{
			if (File.Exists(text))
			{
				File.Delete(text);
			}
		}
		catch
		{
		}
		File.Move(target, text);
		try
		{
			File.Move(work, target);
		}
		catch
		{
			try
			{
				File.Move(text, target);
			}
			catch
			{
			}
			throw;
		}
		try
		{
			File.Delete(text);
		}
		catch
		{
		}
	}

	private static void WriteOurs(RageArchiveWrapper7 arc, GunSoundPayload payload, GunSoundTargets targets)
	{
		IArchiveFile? archiveFile = arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("В patch2023_02 нет content.xml.");
		XDocument doc = ParseXml(RukzakService.ReadEntryDecoded(archiveFile));
		RemoveOurEntries(doc);
		AddOurEntries(doc, targets.Host, payload.Groups.Select((GunSoundPayloadGroup g) => g.Group));
		WriteBinary(archiveFile, SerializeXml(doc));
		IArchiveFile archiveFile2 = arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("setup2.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile2 == null)
		{
			if (payload.HasStartup)
			{
				throw new InvalidOperationException("В patch2023_02 нет setup2.xml - стартовую группу не зарегистрировать.");
			}
		}
		else
		{
			XDocument xDocument = ParseXml(RukzakService.ReadEntryDecoded(archiveFile2));
			bool flag = RemoveOurSetupEntries(xDocument);
			if (payload.HasStartup)
			{
				AddOurSetupEntries(xDocument, targets.Host);
				flag = true;
			}
			if (flag)
			{
				WriteBinary(archiveFile2, SerializeXml(xDocument));
			}
		}
		HashSet<string> keepWaveFolders = payload.Groups.Select((GunSoundPayloadGroup g) => g.Layout.WaveFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
		RemoveOurFiles(arc.Root, keepWaveFolders, removeEmptyDirs: false);
		foreach (GunSoundPayloadFile item in payload.Files())
		{
			AddFile(arc.Root, item.Path, item.Bytes);
		}
	}

	private static void RemoveOurs(RageArchiveWrapper7 arc)
	{
		IArchiveFile archiveFile = arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile != null)
		{
			XDocument doc = ParseXml(RukzakService.ReadEntryDecoded(archiveFile));
			if (RemoveOurEntries(doc))
			{
				WriteBinary(archiveFile, SerializeXml(doc));
			}
		}
		IArchiveFile archiveFile2 = arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("setup2.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile2 != null)
		{
			XDocument xDocument = ParseXml(RukzakService.ReadEntryDecoded(archiveFile2));
			if (RemoveOurSetupEntries(xDocument))
			{
				WriteBinary(archiveFile2, SerializeXml(xDocument));
			}
		}
		RemoveOurFiles(arc.Root, null, removeEmptyDirs: true);
	}

	private static void VerifyOurs(string work, string logicalName, GunSoundPayload payload, GunSoundTargets targets)
	{
		using RageArchiveWrapper7 rageArchiveWrapper = OpenReadAs(work, logicalName);
		XElement root = ParseXml(GunSoundArchives.Read(GunSoundArchives.File(rageArchiveWrapper.Root, "content.xml") ?? throw new InvalidOperationException(Loc.T("error.gunSounds.hostContentLost")))).Root;
		GunSoundHostTarget host = targets.Host;
		int num = 0;
		foreach (GunSoundPayloadGroup group in payload.Groups)
		{
			XElement xElement = ((group.Group == "startup") ? FindChangeSetExact(root, host.StartupChangeSet) : FindChangeSet(root, host.ChangeSet));
			if (xElement == null)
			{
				throw new InvalidOperationException("content.xml: нет changeSet для группы " + group.Group + ".");
			}
			(string, string)[] array = group.Layout.DataFiles(host.Device);
			for (int i = 0; i < array.Length; i++)
			{
				(string, string) tuple = array[i];
				string file = tuple.Item1;
				string item = tuple.Item2;
				num++;
				List<XElement> list = root.Element("dataFiles")?.Elements("Item").Where((XElement xElement2) => string.Equals(xElement2.Element("filename")?.Value.Trim(), file, StringComparison.OrdinalIgnoreCase)).ToList() ?? new List<XElement>();
				if (list.Count != 1 || list[0].Element("fileType")?.Value.Trim() != item)
				{
					throw new InvalidOperationException($"content.xml: элемент {file} записан {list.Count} раз(а).");
				}
				int num2 = xElement.Element("filesToEnable")?.Elements("Item").Count((XElement xElement2) => string.Equals(xElement2.Value.Trim(), file, StringComparison.OrdinalIgnoreCase)) ?? 0;
				int num3 = root.Descendants("filesToEnable").SelectMany((XElement x) => x.Elements("Item")).Count((XElement xElement2) => string.Equals(xElement2.Value.Trim(), file, StringComparison.OrdinalIgnoreCase));
				if (num2 != 1 || num3 != 1)
				{
					throw new InvalidOperationException($"content.xml: {file} включён в changeSet {num2} раз(а), всего {num3}.");
				}
			}
		}
		int num4 = root.Element("dataFiles")?.Elements("Item").Count((XElement xElement2) => GunSoundPackLayout.IsOurDataFile(xElement2.Element("filename")?.Value)) ?? 0;
		int num5 = root.Descendants("Item").Count((XElement xElement2) => !xElement2.HasElements && GunSoundPackLayout.IsOurDataFile(xElement2.Value));
		int num6 = root.Element("contentChangeSets")?.Elements("Item").Count((XElement xElement2) => GunSoundPackLayout.IsOurChangeSet(xElement2.Element("changeSetName")?.Value)) ?? 0;
		if (num4 != num || num5 != num || num6 != (payload.HasStartup ? 1 : 0))
		{
			throw new InvalidOperationException($"content.xml: наших записей {num4}/{num5}, changeSet'ов {num6} - ждали {num}/{num}/{(payload.HasStartup ? 1 : 0)} (остались старые?).");
		}
		IArchiveFile archiveFile = GunSoundArchives.File(rageArchiveWrapper.Root, "setup2.xml");
		List<XElement> list2 = ((archiveFile == null) ? new List<XElement>() : OurSetupRefs(ParseXml(GunSoundArchives.Read(archiveFile))));
		if (payload.HasStartup)
		{
			if (list2.Count != 1 || !string.Equals(list2[0].Value.Trim(), host.StartupChangeSet, StringComparison.Ordinal) || !string.Equals(list2[0].Parent?.Parent?.Element("NameHash")?.Value.Trim(), host.StartupGroup, StringComparison.Ordinal))
			{
				throw new InvalidOperationException($"setup2.xml: {host.StartupChangeSet} в {host.StartupGroup} записан {list2.Count} раз(а).");
			}
		}
		else if (list2.Count != 0)
		{
			throw new InvalidOperationException("setup2.xml: остались наши группы без стартовых стволов.");
		}
		HashSet<string> want = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (GunSoundPayloadFile item2 in payload.Files())
		{
			want.Add(item2.Path);
			if (!GunSoundArchives.Read(GunSoundArchives.File(rageArchiveWrapper.Root, item2.Path) ?? throw new InvalidOperationException("После правки нет " + item2.Path)).AsSpan().SequenceEqual(item2.Bytes))
			{
				throw new InvalidOperationException("После правки не совпал " + item2.Path);
			}
		}
		List<string> list3 = (from p in (from x in GunSoundArchives.List(rageArchiveWrapper.Root)
				select x.path).Where(GunSoundPackLayout.IsOurArchivePath)
			where !want.Contains(p)
			select p).ToList();
		if (list3.Count > 0)
		{
			throw new InvalidOperationException("После правки остались лишние наши файлы: " + string.Join(", ", list3));
		}
	}

	private static void VerifyNotOurs(string work, string logicalName)
	{
		using RageArchiveWrapper7 rageArchiveWrapper = OpenReadAs(work, logicalName);
		if (HasOurEntries(ParseXml(GunSoundArchives.Read(GunSoundArchives.File(rageArchiveWrapper.Root, "content.xml") ?? throw new InvalidOperationException(Loc.T("error.gunSounds.hostContentLost"))))))
		{
			throw new InvalidOperationException(Loc.T("error.gunSounds.hostContentLeft"));
		}
		IArchiveFile archiveFile = GunSoundArchives.File(rageArchiveWrapper.Root, "setup2.xml");
		if (archiveFile != null && OurSetupRefs(ParseXml(GunSoundArchives.Read(archiveFile))).Count > 0)
		{
			throw new InvalidOperationException(Loc.T("error.gunSounds.hostSetupLeft"));
		}
		if (GunSoundArchives.List(rageArchiveWrapper.Root).Any(((string path, IArchiveFile file) x) => GunSoundPackLayout.IsOurArchivePath(x.path)))
		{
			throw new InvalidOperationException(Loc.T("error.gunSounds.hostFilesLeft"));
		}
	}

	private static XDocument ParseXml(byte[] bytes)
	{
		return XDocument.Parse(GunSoundArchives.DecodeXmlText(bytes));
	}

	internal static byte[] SerializeXml(XDocument doc)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (XmlWriter writer = XmlWriter.Create(memoryStream, new XmlWriterSettings
		{
			Indent = true,
			IndentChars = "    ",
			NewLineChars = "\n",
			Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
			OmitXmlDeclaration = false
		}))
		{
			doc.Save(writer);
		}
		return memoryStream.ToArray();
	}

	internal static bool HasOurEntries(XDocument doc)
	{
		XElement root = doc.Root;
		if (root == null)
		{
			return false;
		}
		XElement? xElement = root.Element("dataFiles");
		if ((xElement == null || !xElement.Elements("Item").Any((XElement i) => GunSoundPackLayout.IsOurDataFile(i.Element("filename")?.Value))) && !root.Descendants("Item").Any((XElement i) => !i.HasElements && GunSoundPackLayout.IsOurDataFile(i.Value)))
		{
			return root.Element("contentChangeSets")?.Elements("Item").Any((XElement i) => GunSoundPackLayout.IsOurChangeSet(i.Element("changeSetName")?.Value)) ?? false;
		}
		return true;
	}

	internal static bool RemoveOurEntries(XDocument doc)
	{
		XElement root = doc.Root;
		if (root == null)
		{
			return false;
		}
		bool result = false;
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if (GunSoundPackLayout.IsOurDataFile(item.Element("filename")?.Value))
			{
				item.Remove();
				result = true;
			}
		}
		foreach (XElement item2 in root.Element("contentChangeSets")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if (GunSoundPackLayout.IsOurChangeSet(item2.Element("changeSetName")?.Value))
			{
				item2.Remove();
				result = true;
			}
		}
		foreach (XElement item3 in (from i in root.Descendants("Item")
			where !i.HasElements && GunSoundPackLayout.IsOurDataFile(i.Value)
			select i).ToList())
		{
			item3.Remove();
			result = true;
		}
		return result;
	}

	internal static void AddOurEntries(XDocument doc, GunSoundHostTarget host, IEnumerable<string> groups)
	{
		XElement xElement = doc.Root ?? throw new InvalidOperationException("content.xml без корня.");
		XElement xElement2 = xElement.Element("dataFiles");
		if (xElement2 == null)
		{
			xElement2 = new XElement("dataFiles");
			xElement.AddFirst(xElement2);
		}
		List<string> list = GunSoundGroups.All.Where(groups.Contains<string>).ToList();
		foreach (string item2 in list)
		{
			(string, string)[] array = GunSoundPackLayout.For(item2).DataFiles(host.Device);
			for (int i = 0; i < array.Length; i++)
			{
				var (content, content2) = array[i];
				xElement2.Add(new XElement("Item", new XElement("filename", content), new XElement("fileType", content2), new XElement("overlay", new XAttribute("value", "false")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "false"))));
			}
		}
		foreach (string item3 in list)
		{
			(string, string)[] array2 = GunSoundPackLayout.For(item3).DataFiles(host.Device);
			if (item3 == "streaming")
			{
				XElement xElement3 = FindChangeSet(xElement, host.ChangeSet) ?? throw new InvalidOperationException("В content.xml хоста нет changeSet " + host.ChangeSet + " - этот patch2023_02 не поддерживается.");
				XElement xElement4 = xElement3.Element("filesToEnable");
				if (xElement4 == null)
				{
					xElement4 = new XElement("filesToEnable");
					xElement3.Add(xElement4);
				}
				(string, string)[] array = array2;
				for (int i = 0; i < array.Length; i++)
				{
					string item = array[i].Item1;
					xElement4.Add(new XElement("Item", item));
				}
			}
			else
			{
				XElement xElement5 = xElement.Element("contentChangeSets");
				if (xElement5 == null)
				{
					xElement5 = new XElement("contentChangeSets");
					xElement2.AddAfterSelf(xElement5);
				}
				xElement5.Add(new XElement("Item", new XElement("changeSetName", host.StartupChangeSet), new XElement("filesToEnable", array2.Select(((string File, string Type) f) => new XElement("Item", f.File)))));
			}
		}
	}

	private static List<XElement> OurSetupRefs(XDocument sdoc)
	{
		return sdoc.Root?.Descendants("Item").Where((XElement i) => !i.HasElements && GunSoundPackLayout.IsOurChangeSet(i.Value)).ToList() ?? new List<XElement>();
	}

	internal static bool RemoveOurSetupEntries(XDocument sdoc)
	{
		bool result = false;
		foreach (XElement item in OurSetupRefs(sdoc))
		{
			XElement parent = item.Parent;
			XElement xElement = parent?.Parent;
			item.Remove();
			result = true;
			if (parent != null && parent.Name.LocalName == "ContentChangeSets" && !parent.Elements().Any() && xElement != null && xElement.Name.LocalName == "Item" && xElement.Parent?.Name.LocalName == "contentChangeSetGroups")
			{
				xElement.Remove();
			}
		}
		return result;
	}

	internal static void AddOurSetupEntries(XDocument sdoc, GunSoundHostTarget host)
	{
		XElement xElement = sdoc.Root ?? throw new InvalidOperationException("setup2.xml без корня.");
		XElement xElement2 = xElement.Element("contentChangeSetGroups");
		if (xElement2 == null)
		{
			xElement2 = new XElement("contentChangeSetGroups");
			xElement.Add(xElement2);
		}
		xElement2.Add(new XElement("Item", new XElement("NameHash", host.StartupGroup), new XElement("ContentChangeSets", new XElement("Item", host.StartupChangeSet))));
	}

	private static XElement? FindChangeSet(XElement root, string name)
	{
		XElement xElement = FindChangeSetExact(root, name);
		if (xElement != null)
		{
			return xElement;
		}
		List<XElement> list = (root.Element("contentChangeSets")?.Elements("Item").ToList() ?? new List<XElement>()).Where((XElement i) => (i.Element("changeSetName")?.Value?.Trim() ?? "").EndsWith("_STREAMING", StringComparison.OrdinalIgnoreCase) && i.Element("executionConditions") == null).ToList();
		if (list.Count != 1)
		{
			return null;
		}
		return list[0];
	}

	private static XElement? FindChangeSetExact(XElement root, string name)
	{
		return root.Element("contentChangeSets")?.Elements("Item").FirstOrDefault((XElement i) => string.Equals(i.Element("changeSetName")?.Value?.Trim(), name, StringComparison.OrdinalIgnoreCase));
	}

	private static string Canon(XElement e)
	{
		string value = string.Concat(from a in e.Attributes().OrderBy((XAttribute a) => a.Name.ToString(), StringComparer.Ordinal)
			select $" {a.Name}=\"{a.Value}\"");
		string value2 = (e.HasElements ? string.Concat(e.Elements().Select(Canon)) : e.Value.Trim());
		return $"<{e.Name}{value}>{value2}</{e.Name}>";
	}

	private static void RemoveOurFiles(IArchiveDirectory root, ISet<string>? keepWaveFolders, bool removeEmptyDirs)
	{
		IArchiveDirectory archiveDirectory = NavigateDir(root, new string[2] { "x64", "audio" }, createMissing: false);
		if (archiveDirectory == null)
		{
			return;
		}
		foreach (IArchiveFile item in archiveDirectory.GetFiles().ToList())
		{
			if (GunSoundGameIndex.IsOwnRelName(item.Name))
			{
				archiveDirectory.DeleteFile(item);
			}
		}
		IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals("sfx", StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory2 != null)
		{
			foreach (IArchiveDirectory item2 in (from d in archiveDirectory2.GetDirectories()
				where GunSoundGameIndex.IsOwnWaveFolder(d.Name)
				select d).ToList())
			{
				ClearDir(item2);
				if (keepWaveFolders == null || !keepWaveFolders.Contains(item2.Name))
				{
					archiveDirectory2.DeleteDirectory(item2);
				}
			}
		}
		if (removeEmptyDirs)
		{
			if (archiveDirectory2 != null && archiveDirectory2.GetFiles().Length == 0 && archiveDirectory2.GetDirectories().Length == 0)
			{
				archiveDirectory.DeleteDirectory(archiveDirectory2);
			}
			if (archiveDirectory.GetFiles().Length == 0 && archiveDirectory.GetDirectories().Length == 0)
			{
				NavigateDir(root, new string[1] { "x64" }, createMissing: false)?.DeleteDirectory(archiveDirectory);
			}
		}
	}

	private static void ClearDir(IArchiveDirectory dir)
	{
		foreach (IArchiveDirectory item in dir.GetDirectories().ToList())
		{
			ClearDir(item);
			dir.DeleteDirectory(item);
		}
		foreach (IArchiveFile item2 in dir.GetFiles().ToList())
		{
			dir.DeleteFile(item2);
		}
	}

	private static void AddFile(IArchiveDirectory root, string internalPath, byte[] bytes)
	{
		string[] array = internalPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = NavigateDir(root, array[..^1], createMissing: true);
		string leaf = array[^1];
		IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(leaf, StringComparison.OrdinalIgnoreCase));
		if (archiveFile != null)
		{
			WriteBinary(archiveFile, bytes);
			return;
		}
		IArchiveBinaryFile archiveBinaryFile = archiveDirectory.CreateBinaryFile();
		archiveBinaryFile.Name = leaf;
		archiveBinaryFile.Import(new MemoryStream(bytes));
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.UncompressedSize = (uint)bytes.Length;
	}

	private static void WriteBinary(IArchiveFile entry, byte[] bytes)
	{
		if (!(entry is IArchiveBinaryFile archiveBinaryFile))
		{
			throw new InvalidOperationException(Loc.T("error.gunSounds.hostEntryNotBinary", ("name", entry.Name)));
		}
		archiveBinaryFile.Import(new MemoryStream(bytes));
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.UncompressedSize = (uint)bytes.Length;
	}

	private static IArchiveDirectory? NavigateDir(IArchiveDirectory root, string[] parts, bool createMissing)
	{
		IArchiveDirectory archiveDirectory = root;
		foreach (string p in parts)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(p, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				if (!createMissing)
				{
					return null;
				}
				archiveDirectory2 = archiveDirectory.CreateDirectory();
				archiveDirectory2.Name = p;
			}
			archiveDirectory = archiveDirectory2;
		}
		return archiveDirectory;
	}

	private static RageArchiveWrapper7 OpenReadAs(string path, string logicalName)
	{
		FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		try
		{
			return RageArchiveWrapper7.Open(fileStream, logicalName);
		}
		catch
		{
			fileStream.Dispose();
			throw;
		}
	}

	public static string Sha256File(string path)
	{
		using FileStream source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1048576);
		return Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant();
	}
}
