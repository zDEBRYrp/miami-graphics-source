using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MiamiGraphics.Core.HotSwap;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Injector;

public sealed class UpdatePair : IDisposable
{
	private readonly RageArchiveWrapper7 _a;

	private readonly RageArchiveWrapper7? _b;

	private readonly bool _write;

	private static readonly ConcurrentDictionary<string, bool> PendingSeal = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

	public string UpdateRpf { get; }

	public string Update2Rpf { get; }

	public IArchiveDirectory Root { get; }

	public bool OpenedReadOnly => _a.OpenedReadOnly;

	public bool WritesUpdate2 { get; }

	public bool HasUpdate2 => _b != null;

	public int Migrated { get; private set; }

	private UpdatePair(string updateRpf, RageArchiveWrapper7 a, RageArchiveWrapper7? b, bool write)
	{
		UpdateRpf = Path.GetFullPath(updateRpf);
		Update2Rpf = Update2Places.Update2Path(UpdateRpf);
		_a = a;
		_b = b;
		_write = write;
		WritesUpdate2 = write && b != null;
		IArchiveDirectory archiveDirectory2;
		if (b != null)
		{
			IArchiveDirectory archiveDirectory = new SplitDir(this, null, "", a.Root, b.Root);
			archiveDirectory2 = archiveDirectory;
		}
		else
		{
			archiveDirectory2 = a.Root;
		}
		Root = archiveDirectory2;
	}

	public static UpdatePair OpenRead(string updateRpf)
	{
		RageArchiveWrapper7 a = RageArchiveWrapper7.OpenRead(updateRpf);
		RageArchiveWrapper7 b = null;
		string text = Update2Places.Update2Path(updateRpf);
		try
		{
			if (File.Exists(text))
			{
				b = RageArchiveWrapper7.OpenRead(text);
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[update2] {text} не прочитан ({ex.Message}) - места только из update.rpf");
			b = null;
		}
		return new UpdatePair(updateRpf, a, b, write: false);
	}

	public static UpdatePair Open(string updateRpf)
	{
		RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpf);
		RageArchiveWrapper7 rageArchiveWrapper2 = null;
		string text = Update2Places.Update2Path(updateRpf);
		if (Update2Places.Enabled && !rageArchiveWrapper.OpenedReadOnly && File.Exists(text))
		{
			try
			{
				if (RpfUndoLog.ActiveFor(updateRpf) == null && RpfUndoLog.ActiveFor(text) == null)
				{
					Update2CleanCopy.BeforeWrite(text);
				}
				BeginCompanionJournal(updateRpf, text);
				rageArchiveWrapper2 = RageArchiveWrapper7.Open(text);
				if (rageArchiveWrapper2.OpenedReadOnly)
				{
					Console.WriteLine("[update2] " + text + " занят - места этой записью в update.rpf");
					rageArchiveWrapper2.Dispose();
					rageArchiveWrapper2 = null;
				}
			}
			catch (Exception ex)
			{
				Console.WriteLine($"[update2] {text} не открыт на запись ({ex.Message}) - места этой записью в update.rpf");
				rageArchiveWrapper2?.Dispose();
				rageArchiveWrapper2 = null;
			}
		}
		return new UpdatePair(updateRpf, rageArchiveWrapper, rageArchiveWrapper2, write: true);
	}

	private static void BeginCompanionJournal(string updateRpf, string update2Rpf)
	{
		RpfUndoLog rpfUndoLog = RpfUndoLog.ActiveFor(updateRpf);
		if (rpfUndoLog != null && rpfUndoLog.Companion == null && RpfUndoLog.ActiveFor(update2Rpf) == null)
		{
			rpfUndoLog.Companion = RpfUndoLog.Begin(update2Rpf);
		}
	}

	public void Flush()
	{
		if (!_write)
		{
			throw new InvalidOperationException("UpdatePair is opened read-only");
		}
		if (_b != null)
		{
			_b.Flush();
			PendingSeal[Update2Rpf] = true;
			if (RpfUndoLog.ActiveFor(Update2Rpf) == null)
			{
				Update2CleanCopy.AfterWrite(Update2Rpf);
			}
		}
		_a.Flush();
	}

	public void Dispose()
	{
		try
		{
			_b?.Dispose();
		}
		finally
		{
			_a.Dispose();
		}
	}

	public static string? TakePendingSeal(string updateRpf)
	{
		if (!UpdateRpfLimits.IsUpdateRpf(updateRpf))
		{
			return null;
		}
		string text = Update2Places.Update2Path(updateRpf);
		if (!PendingSeal.TryRemove(text, out var _) || !File.Exists(text))
		{
			return null;
		}
		return text;
	}

	public static void ReturnPendingSeal(string update2Rpf)
	{
		PendingSeal[Path.GetFullPath(update2Rpf)] = true;
	}

	internal static void ClearPendingSealForTests()
	{
		PendingSeal.Clear();
	}

	public static string DeviceFor(IArchiveDirectory root, string dirPath)
	{
		if (!(root is SplitDir { HasUpdate2: not false }) || !Update2Places.Enabled || !Update2Places.IsRoutedDir(dirPath))
		{
			return "update:/";
		}
		return "update2:/";
	}

	public int MigrateLegacy(IReadOnlyCollection<string>? cdImagesFiles = null)
	{
		if (!WritesUpdate2 || _b == null)
		{
			return 0;
		}
		IArchiveDirectory root = _a.Root;
		IArchiveDirectory bRoot = _b.Root;
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (!(archiveFile is IArchiveBinaryFile archiveBinaryFile))
		{
			return 0;
		}
		XDocument doc = XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile)));
		HashSet<string> refs = RegisteredRelPaths(doc);
		int moved = 0;
		int dropped = 0;
		List<string> movedRel = new List<string>();
		foreach (IArchiveDirectory item in root.GetDirectories().ToList())
		{
			string text = item.Name.ToLowerInvariant();
			if (Update2Places.IsRoutedDir(text))
			{
				Walk(item, text, (string _) => true);
			}
		}
		HashSet<string> hashSet = new HashSet<string>(cdImagesFiles ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		if (hashSet.Count > 0)
		{
			IArchiveDirectory archiveDirectory = FindDir(root, "x64/models/cdimages");
			if (archiveDirectory != null)
			{
				Walk(archiveDirectory, "x64/models/cdimages", hashSet.Contains);
			}
		}
		if (movedRel.Count > 0)
		{
			foreach (string item2 in movedRel)
			{
				ToUpdate2(doc, item2);
			}
			byte[] array = ZalazyService.SerializeXml(doc);
			archiveBinaryFile.Import(new MemoryStream(array));
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)array.Length;
		}
		Migrated += moved + dropped;
		if (moved + dropped > 0)
		{
			Console.WriteLine($"[update2] места из update.rpf: перенесено {moved}, лишних удалено {dropped}");
		}
		return moved + dropped;
		void Walk(IArchiveDirectory dir, string path, Func<string, bool> mine)
		{
			foreach (IArchiveFile item3 in dir.GetFiles().ToList())
			{
				string text2 = (path + "/" + item3.Name).ToLowerInvariant();
				if (mine(item3.Name))
				{
					if (!refs.Contains(text2) || FindFile(bRoot, text2) != null)
					{
						dir.DeleteFile(item3);
						if (refs.Contains(text2))
						{
							movedRel.Add(text2);
						}
						dropped++;
					}
					else if (item3 is IArchiveBinaryFile archiveBinaryFile2)
					{
						byte[] array2;
						using (MemoryStream memoryStream = new MemoryStream())
						{
							using (Stream stream = archiveBinaryFile2.GetStream())
							{
								stream.CopyTo(memoryStream);
							}
							array2 = memoryStream.ToArray();
						}
						IArchiveBinaryFile archiveBinaryFile3 = EnsureDir(bRoot, path).CreateBinaryFile();
						archiveBinaryFile3.Name = item3.Name;
						archiveBinaryFile3.Import(new MemoryStream(array2));
						archiveBinaryFile3.IsCompressed = false;
						archiveBinaryFile3.IsEncrypted = false;
						archiveBinaryFile3.UncompressedSize = (uint)array2.Length;
						dir.DeleteFile(item3);
						movedRel.Add(text2);
						moved++;
					}
				}
			}
			IArchiveDirectory[] directories = dir.GetDirectories();
			foreach (IArchiveDirectory archiveDirectory2 in directories)
			{
				Walk(archiveDirectory2, path + "/" + archiveDirectory2.Name.ToLowerInvariant(), mine);
			}
		}
	}

	public static List<string> DropDanglingUpdate2Refs(IArchiveDirectory updateRoot, IArchiveDirectory? update2Root)
	{
		List<string> gone = new List<string>();
		IArchiveFile archiveFile = updateRoot.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (!(archiveFile is IArchiveBinaryFile archiveBinaryFile))
		{
			return gone;
		}
		XDocument xDocument = XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile)));
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (XElement item in xDocument.Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			string value = item.Element("filename")?.Value;
			if (Update2Places.IsUpdate2Value(value))
			{
				string text = Update2Places.RelPath(value);
				if (text != null)
				{
					hashSet.Add(ArchiveOf(text));
				}
			}
		}
		foreach (string item2 in hashSet)
		{
			if (update2Root == null || FindFile(update2Root, item2) == null)
			{
				gone.Add(item2);
			}
		}
		if (gone.Count == 0)
		{
			return gone;
		}
		foreach (XElement item3 in xDocument.Root?.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if (Gone(item3.Element("filename")?.Value))
			{
				item3.Remove();
			}
		}
		foreach (XElement item4 in xDocument.Root?.Descendants("filesToEnable").SelectMany((XElement f) => f.Elements("Item")).ToList() ?? new List<XElement>())
		{
			if (Gone(item4.Value))
			{
				item4.Remove();
			}
		}
		byte[] array = ZalazyService.SerializeXml(xDocument);
		archiveBinaryFile.Import(new MemoryStream(array));
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.UncompressedSize = (uint)array.Length;
		return gone;
		bool Gone(string? v)
		{
			if (Update2Places.IsUpdate2Value(v))
			{
				string text2 = Update2Places.RelPath(v);
				if (text2 != null)
				{
					return gone.Contains(ArchiveOf(text2));
				}
			}
			return false;
		}
	}

	public static List<string>? Update2Refs(string updateRpf)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpf);
			IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return new List<string>();
			}
			return (from v in (XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile))).Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>()).Select((XElement it) => it.Element("filename")?.Value).Where(Update2Places.IsUpdate2Value)
				select ArchiveOf(Update2Places.RelPath(v))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		}
		catch
		{
			return null;
		}
	}

	internal static string ArchiveOf(string rel)
	{
		int num = rel.IndexOf(".rpf/", StringComparison.OrdinalIgnoreCase);
		if (num >= 0)
		{
			return rel.Substring(0, num + 4);
		}
		return rel;
	}

	internal static void ToUpdate2(XDocument doc, string rel)
	{
		foreach (XElement item in doc.Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			XElement xElement = item.Element("filename");
			if (xElement != null && Ours(xElement.Value))
			{
				xElement.Value = Moved(xElement.Value);
			}
		}
		foreach (XElement item2 in doc.Root?.Descendants("filesToEnable").SelectMany((XElement f) => f.Elements("Item")) ?? Enumerable.Empty<XElement>())
		{
			if (Ours(item2.Value))
			{
				item2.Value = Moved(item2.Value);
			}
		}
		static string Moved(string v)
		{
			return "update2:/" + Update2Places.RelPath(v);
		}
		bool Ours(string? v)
		{
			if (v != null && !Update2Places.IsUpdate2Value(v))
			{
				string text = Update2Places.RelPath(v);
				if (text != null)
				{
					if (!(text == rel))
					{
						return text.StartsWith(rel + "/", StringComparison.Ordinal);
					}
					return true;
				}
			}
			return false;
		}
	}

	private static HashSet<string> RegisteredRelPaths(XDocument doc)
	{
		return new HashSet<string>(from it in doc.Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>()
			select Update2Places.RelPath(it.Element("filename")?.Value) into x
			where x != null
			select (x), StringComparer.OrdinalIgnoreCase);
	}

	public static IArchiveDirectory? FindDir(IArchiveDirectory root, string path)
	{
		IArchiveDirectory archiveDirectory = root;
		string[] array = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		foreach (string part in array)
		{
			archiveDirectory = archiveDirectory?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		return archiveDirectory;
	}

	public static IArchiveFile? FindFile(IArchiveDirectory root, string rel)
	{
		int num = rel.LastIndexOf('/');
		IArchiveDirectory? obj = ((num < 0) ? root : FindDir(root, rel.Substring(0, num)));
		string text;
		if (num >= 0)
		{
			int num2 = num + 1;
			text = rel.Substring(num2, rel.Length - num2);
		}
		else
		{
			text = rel;
		}
		string name = text;
		return obj?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
	}

	private static IArchiveDirectory EnsureDir(IArchiveDirectory root, string path)
	{
		IArchiveDirectory archiveDirectory = root;
		string[] array = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		foreach (string part in array)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				archiveDirectory2 = archiveDirectory.CreateDirectory();
				archiveDirectory2.Name = part;
			}
			archiveDirectory = archiveDirectory2;
		}
		return archiveDirectory;
	}
}
