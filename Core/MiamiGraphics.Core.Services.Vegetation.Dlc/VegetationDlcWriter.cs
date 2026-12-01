using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Services.Mapping;

namespace MiamiGraphics.Core.Services.Vegetation.Dlc;

public static class VegetationDlcWriter
{
	public const string MarkerName = "miami_vegetation_host.json";

	private static readonly object SealLock = new object();

	public static VegetationDlcWriteResult Write(string gtaRoot, IReadOnlyList<VegetationPayloadEntry> entries, string workDir, IProgress<(string Phase, long Done, long Total)>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(gtaRoot))
		{
			throw new ArgumentException("Нет папки игры.", "gtaRoot");
		}
		if (entries == null)
		{
			entries = Array.Empty<VegetationPayloadEntry>();
		}
		Validate(entries);
		List<string> list = VegetationDlcLayout.CheckLimits(entries.Select((VegetationPayloadEntry e) => (Name: e.Name, Size: e.Size)));
		if (list.Count > 0)
		{
			throw new VegetationDlcException("veg:too_big", "Растительность не помещается в пакеты: " + string.Join(", ", list), list);
		}
		RecoverInterrupted(gtaRoot);
		if (entries.Count > 0)
		{
			try
			{
				VanillaGameIndex.EnsureKeys();
			}
			catch (Exception ex)
			{
				throw new VegetationDlcException("veg:no_keys", "Ключи архивов игры не загрузились: " + ex.Message, null, ex);
			}
			if (!ArchiveFixer.CanFix())
			{
				throw new VegetationDlcException("veg:no_keys", "Нет ArchiveFix и ключей: пакет нельзя запечатать.");
			}
		}
		Dictionary<int, List<VegetationPayloadEntry>> byStream = (from e in entries
			group e by VegetationDlcLayout.StreamOf(e.Name)).ToDictionary((IGrouping<int, VegetationPayloadEntry> g) => g.Key, (IGrouping<int, VegetationPayloadEntry> g) => g.ToList());
		long total = entries.Sum((VegetationPayloadEntry e) => e.Size);
		long num = 0L;
		List<VegetationDlcPackOutcome> list2 = new List<VegetationDlcPackOutcome>();
		List<(VegetationDlcPack, string)> list3 = new List<(VegetationDlcPack, string)>();
		if (string.IsNullOrWhiteSpace(workDir))
		{
			throw new ArgumentException("Нет рабочей папки.", "workDir");
		}
		workDir = Path.Combine(Path.GetFullPath(workDir), "vegpack-" + Guid.NewGuid().ToString("N"));
		try
		{
			Directory.CreateDirectory(workDir);
			foreach (VegetationDlcPack pack2 in VegetationDlcLayout.Packs)
			{
				List<VegetationPayloadEntry> list4 = pack2.Streams.SelectMany((int s) => (!byStream.TryGetValue(s, out var value2)) ? new List<VegetationPayloadEntry>() : value2).ToList();
				if (list4.Count == 0)
				{
					continue;
				}
				string text = Path.Combine(workDir, pack2.Name);
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
				string text2 = Path.Combine(text, "x64");
				Directory.CreateDirectory(text2);
				List<Rpf7Entry> list5 = new List<Rpf7Entry>
				{
					Rpf7Entry.FromBytes("content.xml", ContentXml(pack2)),
					Rpf7Entry.FromBytes("setup2.xml", Setup2Xml(pack2))
				};
				foreach (int stream in pack2.Streams)
				{
					ct.ThrowIfCancellationRequested();
					string text3 = VegetationDlcLayout.StreamFileName(stream);
					string text4 = Path.Combine(text2, text3);
					List<Rpf7Entry> list6 = new List<Rpf7Entry> { Rpf7Entry.FromBytes("miami_vegetation_host.json", Marker(pack2, stream)) };
					List<VegetationPayloadEntry> value;
					foreach (VegetationPayloadEntry item2 in byStream.TryGetValue(stream, out value) ? value : new List<VegetationPayloadEntry>())
					{
						list6.Add(Rpf7Entry.FromFile(item2.Name, item2.SourcePath, string.IsNullOrEmpty(item2.Sha256) ? null : item2.Sha256));
					}
					long baseDone = num;
					Rpf7Writer.Write(text4, list6, new Progress<long>((long b) =>
					{
						progress?.Report(("pack", baseDone + b, total));
					}), ct);
					num += list6.Sum((Rpf7Entry x) => (x.Bytes != null) ? 0 : x.Size);
					progress?.Report(("pack", num, total));
					progress?.Report(("seal", stream, 8L));
					Seal(text4, text3);
					list5.Add(Rpf7Entry.FromFile("x64/" + text3, text4));
				}
				ct.ThrowIfCancellationRequested();
				string text5 = Path.Combine(text, "dlc.rpf");
				Rpf7Writer.Write(text5, list5, null, ct);
				Seal(text5, "dlc.rpf");
				TryDeleteDir(text2);
				progress?.Report(("verify", list3.Count, 2L));
				Verify(text5, pack2, list4);
				list3.Add((pack2, text5));
				list2.Add(new VegetationDlcPackOutcome(pack2, VegetationDlcLayout.DlcRpfPath(gtaRoot, pack2), Written: true, Removed: false, new FileInfo(text5).Length, list4.Count, pack2.Streams.ToList()));
			}
		}
		catch (OperationCanceledException inner)
		{
			TryDeleteDir(workDir);
			throw new VegetationDlcException("veg:cancelled", "Сборка пакета отменена.", null, inner);
		}
		catch (VegetationDlcException)
		{
			TryDeleteDir(workDir);
			throw;
		}
		catch (Exception ex3)
		{
			TryDeleteDir(workDir);
			throw new VegetationDlcException("veg:build_failed:" + ex3.Message, "Пакет растительности не собран: " + ex3.Message, null, ex3);
		}
		progress?.Report(("swap", 0L, 1L));
		List<(string, bool, bool)> list7 = new List<(string, bool, bool)>();
		try
		{
			foreach (VegetationDlcPack pack in VegetationDlcLayout.Packs)
			{
				string text6 = VegetationDlcLayout.DlcRpfPath(gtaRoot, pack);
				string item = list3.FirstOrDefault(((VegetationDlcPack Pack, string Root) b) => b.Pack == pack).Item2;
				bool flag = File.Exists(text6);
				if (item == null && !flag)
				{
					continue;
				}
				Directory.CreateDirectory(Path.GetDirectoryName(text6));
				string text7 = null;
				if (item != null)
				{
					text7 = text6 + ".mgnew";
					if (File.Exists(text7))
					{
						File.Delete(text7);
					}
					File.Move(item, text7);
				}
				if (flag)
				{
					string text8 = text6 + ".mgold";
					if (File.Exists(text8))
					{
						File.Delete(text8);
					}
					File.Move(text6, text8);
				}
				list7.Add((text6, text7 != null, flag));
				if (text7 != null)
				{
					File.Move(text7, text6);
				}
				if (item == null)
				{
					list2.Add(new VegetationDlcPackOutcome(pack, text6, Written: false, Removed: true, 0L, 0, Array.Empty<int>()));
				}
			}
		}
		catch (Exception ex4)
		{
			Undo(list7);
			TryDeleteDir(workDir);
			throw new VegetationDlcException("veg:build_failed:" + ex4.Message, "Пакет растительности не встал на место: " + ex4.Message, null, ex4);
		}
		progress?.Report(("swap", 1L, 1L));
		VegetationDlcReader.Forget(gtaRoot);
		return new VegetationDlcWriteResult(list2, list7, workDir);
	}

	public static VegetationDlcWriteResult RemoveAll(string gtaRoot, string workDir)
	{
		return Write(gtaRoot, Array.Empty<VegetationPayloadEntry>(), workDir);
	}

	public static void RecoverInterrupted(string gtaRoot)
	{
		foreach (VegetationDlcPack pack in VegetationDlcLayout.Packs)
		{
			string text = VegetationDlcLayout.DlcRpfPath(gtaRoot, pack);
			try
			{
				if (!File.Exists(text) && File.Exists(text + ".mgold"))
				{
					File.Move(text + ".mgold", text);
				}
				if (File.Exists(text + ".mgnew"))
				{
					File.Delete(text + ".mgnew");
				}
			}
			catch
			{
			}
		}
	}

	internal static void Undo(List<(string Target, bool Placed, bool HadOld)> swaps)
	{
		for (int num = swaps.Count - 1; num >= 0; num--)
		{
			var (text, flag, flag2) = swaps[num];
			try
			{
				if (flag && File.Exists(text))
				{
					File.Delete(text);
				}
				if (flag2 && File.Exists(text + ".mgold"))
				{
					File.Move(text + ".mgold", text);
				}
				string directoryName = Path.GetDirectoryName(text);
				if (!flag2 && Directory.Exists(directoryName) && !Directory.EnumerateFileSystemEntries(directoryName).Any())
				{
					Directory.Delete(directoryName);
				}
			}
			catch
			{
			}
		}
	}

	private static void Validate(IReadOnlyList<VegetationPayloadEntry> entries)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (VegetationPayloadEntry entry in entries)
		{
			if (string.IsNullOrWhiteSpace(entry.Name) || entry.Name.IndexOfAny(new char[2] { '/', '\\' }) >= 0)
			{
				throw new VegetationDlcException("veg:build_failed:name", "Имя файла пакета неверное: «" + entry.Name + "».");
			}
			if (string.Equals(entry.Name, "miami_vegetation_host.json", StringComparison.OrdinalIgnoreCase))
			{
				throw new VegetationDlcException("veg:build_failed:name", "Имя miami_vegetation_host.json занято меткой пакета.");
			}
			if (!hashSet.Add(entry.Name))
			{
				throw new VegetationDlcException("veg:build_failed:duplicate", "Файл " + entry.Name + " в пакете дважды.");
			}
			if (!File.Exists(entry.SourcePath))
			{
				throw new VegetationDlcException("veg:build_failed:missing", "Нет готового файла " + entry.Name + ".");
			}
			long length = new FileInfo(entry.SourcePath).Length;
			if (length != entry.Size)
			{
				throw new VegetationDlcException("veg:build_failed:size", $"{entry.Name}: на диске {length} байт, ждали {entry.Size}.");
			}
		}
	}

	private static void Seal(string path, string logicalName)
	{
		if (!SealArchive(path, logicalName))
		{
			throw new InvalidOperationException("ArchiveFix не запечатал " + logicalName + ".");
		}
	}

	public static bool SealArchive(string path, string logicalName)
	{
		lock (SealLock)
		{
			for (int i = 0; i < 4; i++)
			{
				if (i > 0)
				{
					Thread.Sleep(400 * i);
				}
				try
				{
					ArchiveFixer.Fix(path, logicalName);
				}
				catch
				{
				}
				if (IsSealed(path))
				{
					return true;
				}
			}
			return false;
		}
	}

	private static bool IsSealed(string path)
	{
		try
		{
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			Span<byte> span = stackalloc byte[16];
			if (fileStream.ReadAtLeast(span, 16, throwOnEndOfStream: false) < 16)
			{
				return false;
			}
			return BitConverter.ToUInt32(span) == 1380992567 && BitConverter.ToUInt32(span.Slice(12)) != 1313165391;
		}
		catch
		{
			return false;
		}
	}

	private static void Verify(string root, VegetationDlcPack pack, List<VegetationPayloadEntry> files)
	{
		RpfFile rpf = new RpfFile(root, "dlc.rpf");
		string error = null;
		rpf.ScanStructure((string _) =>
		{
		}, (string e) =>
		{
			if (error == null)
			{
				error = e;
			}
		});
		if (error != null)
		{
			throw new InvalidDataException("Проверка пакета: " + error);
		}
		List<string> source = (from e in (rpf.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
			where e.File == rpf
			select e.Path.Replace('\\', '/').ToLowerInvariant()).ToList();
		string[] array = new string[2] { "content.xml", "setup2.xml" };
		foreach (string need in array)
		{
			if (!source.Any((string p) => p.EndsWith("/" + need) || p == need))
			{
				throw new InvalidDataException("Проверка пакета: нет " + need + ".");
			}
		}
		List<RpfFile> source2 = rpf.Children ?? new List<RpfFile>();
		Dictionary<int, List<VegetationPayloadEntry>> dictionary = (from f in files
			group f by VegetationDlcLayout.StreamOf(f.Name)).ToDictionary((IGrouping<int, VegetationPayloadEntry> g) => g.Key, (IGrouping<int, VegetationPayloadEntry> g) => g.ToList());
		using VegetationDlcReader vegetationDlcReader = VegetationDlcReader.OpenPack(root);
		foreach (int stream in pack.Streams)
		{
			string name = VegetationDlcLayout.StreamFileName(stream);
			RpfFile child = source2.FirstOrDefault((RpfFile c) => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("Проверка пакета: нет потока " + name + ".");
			List<RpfFileEntry> list = (from e in (child.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
				where e.File == child
				select e).ToList();
			List<VegetationPayloadEntry> list2 = (dictionary.TryGetValue(stream, out var value) ? value : new List<VegetationPayloadEntry>());
			if (list.Count != list2.Count + 1)
			{
				throw new InvalidDataException($"Проверка пакета: в {name} {list.Count} записей, ждали {list2.Count + 1}.");
			}
			if (list2.Count != 0)
			{
				VegetationPayloadEntry probe = list2[0];
				RpfFileEntry entry = list.FirstOrDefault((RpfFileEntry e) => string.Equals(e.Name, probe.Name, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException($"Проверка пакета: в {name} нет {probe.Name}.");
				byte[] array2 = child.ExtractFile(entry);
				if (array2 == null || array2.Length == 0)
				{
					throw new InvalidDataException("Проверка пакета: " + probe.Name + " не читается.");
				}
				string a = Convert.ToHexString(SHA256.HashData(vegetationDlcReader.TryRead(probe.Name) ?? throw new InvalidDataException("Проверка пакета: " + probe.Name + " не найден читателем."))).ToLowerInvariant();
				if (!string.IsNullOrEmpty(probe.Sha256) && !string.Equals(a, probe.Sha256, StringComparison.OrdinalIgnoreCase))
				{
					throw new InvalidDataException("Проверка пакета: " + probe.Name + " в архиве не совпал с собранным.");
				}
			}
		}
	}

	public static byte[] ContentXml(VegetationDlcPack pack)
	{
		List<string> source = pack.Streams.Select(pack.StreamDataFile).ToList();
		return SerializeXml(new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement("CDataFileMgr__ContentsOfDataFileXml", new XElement("disabledFiles"), new XElement("includedXmlFiles"), new XElement("includedDataFiles"), new XElement("dataFiles", source.Select((string f) => new XElement("Item", new XElement("filename", f), new XElement("fileType", "RPF_FILE"), new XElement("overlay", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true"))))), new XElement("contentChangeSets", new XElement("Item", new XElement("changeSetName", pack.ChangeSet), new XElement("mapChangeSetData"), new XElement("filesToInvalidate"), new XElement("filesToDisable"), new XElement("filesToEnable", source.Select((string f) => new XElement("Item", f))))), new XElement("patchFiles"))));
	}

	public static byte[] Setup2Xml(VegetationDlcPack pack)
	{
		return SerializeXml(new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement("SSetupData", new XElement("deviceName", pack.Device), new XElement("datFile", "content.xml"), new XElement("timeStamp", "15/10/2026 00:00:00"), new XElement("nameHash", pack.NameHash), new XElement("contentChangeSets"), new XElement("contentChangeSetGroups", new XElement("Item", new XElement("NameHash", "GROUP_STARTUP"), new XElement("ContentChangeSets", new XElement("Item", pack.ChangeSet)))), new XElement("startupScript"), new XElement("scriptCallstackSize", new XAttribute("value", "0")), new XElement("type", "EXTRACONTENT_COMPAT_PACK"), new XElement("order", new XAttribute("value", pack.Order.ToString())), new XElement("minorOrder", new XAttribute("value", "0")), new XElement("isLevelPack", new XAttribute("value", "false")), new XElement("dependencyPackHash"), new XElement("requiredVersion"), new XElement("subPackCount", new XAttribute("value", "0")))));
	}

	private static byte[] Marker(VegetationDlcPack pack, int stream)
	{
		return Encoding.UTF8.GetBytes($"{{\"product\":\"Miami Graphics\",\"set\":\"vegetation\",\"schema\":1,\"pack\":\"{pack.Name}\",\"stream\":{stream}}}");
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

	internal static void TryDeleteDir(string dir)
	{
		try
		{
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
		}
		catch
		{
		}
	}
}
