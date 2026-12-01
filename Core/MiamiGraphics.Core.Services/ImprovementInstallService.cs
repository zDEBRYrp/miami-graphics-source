using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services;

public sealed class ImprovementInstallService
{
	public sealed class Request
	{
		public string GtaRoot { get; set; } = "";

		public IReadOnlyList<string> ImprovementDirs { get; set; } = Array.Empty<string>();

		public Func<string, string?> CleanContainerProvider { get; set; } = (string _) => (string?)null;

		public string? CleanUpdateRpfPath { get; set; }

		public IReadOnlyList<string> ContainersToReset { get; set; } = Array.Empty<string>();

		public IReadOnlyList<string> LeavingImprovementDirs { get; set; } = Array.Empty<string>();
	}

	private sealed class VanillaLookup : IDisposable
	{
		private readonly RageArchiveWrapper7? _arc;

		private readonly Stream? _fs;

		private VanillaLookup(RageArchiveWrapper7? arc, Stream? fs)
		{
			_arc = arc;
			_fs = fs;
		}

		public static VanillaLookup Open(string? cleanUpdateRpf)
		{
			if (string.IsNullOrWhiteSpace(cleanUpdateRpf) || !File.Exists(cleanUpdateRpf))
			{
				return new VanillaLookup(null, null);
			}
			try
			{
				FileStream fileStream = new FileStream(cleanUpdateRpf, FileMode.Open, FileAccess.Read, FileShare.Read);
				return new VanillaLookup(RageArchiveWrapper7.Open(fileStream, "update.rpf", leaveOpen: true), fileStream);
			}
			catch
			{
				return new VanillaLookup(null, null);
			}
		}

		public bool IsSameAsVanilla(string target, byte[] bytes)
		{
			if (_arc == null)
			{
				return false;
			}
			try
			{
				string[] parts = Norm(target).Split('/');
				IArchiveDirectory archiveDirectory = _arc.Root;
				int i;
				for (i = 0; i < parts.Length - 1; i++)
				{
					IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
					if (archiveDirectory2 == null)
					{
						return false;
					}
					archiveDirectory = archiveDirectory2;
				}
				IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
				if (archiveFile == null)
				{
					return false;
				}
				byte[] array = RpfRealBytes.Get(archiveFile);
				return array.Length == bytes.Length && array.AsSpan().SequenceEqual(bytes);
			}
			catch
			{
				return false;
			}
		}

		public void Dispose()
		{
			try
			{
				_arc?.Dispose();
			}
			catch
			{
			}
			try
			{
				_fs?.Dispose();
			}
			catch
			{
			}
		}
	}

	private sealed class RpfSlotReader : IDisposable
	{
		private readonly RageArchiveWrapper7 _arc;

		public RpfSlotReader(string path)
		{
			_arc = RageArchiveWrapper7.OpenRead(path);
		}

		public byte[]? Read(string entryName)
		{
			IArchiveFile archiveFile = _arc.Root.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(entryName, StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return null;
			}
			using MemoryStream memoryStream = new MemoryStream();
			archiveFile.Export(memoryStream);
			return memoryStream.ToArray();
		}

		public void Dispose()
		{
			try
			{
				_arc.Dispose();
			}
			catch
			{
			}
		}
	}

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip
	};

	internal const string EntityFxTarget = "common/data/effects/entityfx.dat";

	private static readonly (string Target, string? Device, string? ChangeSet)[] PoisonedNgRegistrations = new (string, string, string)[11]
	{
		("dlc_patch/mphalloween/content.xml", null, null),
		("dlc_patch/mphalloween/setup2.xml", null, null),
		("dlc_patch/mpspecialraces/content.xml", null, null),
		("dlc_patch/mpspecialraces/setup2.xml", null, null),
		("dlc_patch/patchday5ng/content.xml", null, null),
		("dlc_patch/patchday5ng/setup2.xml", null, null),
		("dlc_patch/mpheist/setup2.xml", null, null),
		("dlc_patch/mpvalentines2/content.xml", null, null),
		("dlc_patch/mpvalentines2/setup2.xml", null, null),
		("dlc_patch/patchday17ng/content.xml", "dlc_PATCHDAY17NG", "CCS_PATCHDAY17_NG_STREAMING"),
		("dlc_patch/patchday17ng/setup2.xml", null, null)
	};

	public ImprovementApplyResult Apply(Request req, Action<string> log)
	{
		ImprovementApplyResult improvementApplyResult = new ImprovementApplyResult();
		List<ImprovementManifest> list = new List<ImprovementManifest>();
		foreach (string improvementDir in req.ImprovementDirs)
		{
			string text = Path.Combine(improvementDir, "improvement.json");
			if (!File.Exists(text))
			{
				return Fail(improvementApplyResult, Loc.T("error.improvementJsonMissing", ("dir", improvementDir)));
			}
			ImprovementManifest improvementManifest = JsonSerializer.Deserialize<ImprovementManifest>(File.ReadAllText(text), Json);
			if (improvementManifest == null)
			{
				return Fail(improvementApplyResult, Loc.T("error.improvementManifestUnreadable", ("path", text)));
			}
			improvementManifest.Dir = improvementDir;
			list.Add(improvementManifest);
			log($"[Улучшения] {improvementManifest.Name} ({improvementManifest.Id})");
		}
		List<ImprovementManifest> list2 = new List<ImprovementManifest>();
		foreach (string leavingImprovementDir in req.LeavingImprovementDirs)
		{
			try
			{
				string path = Path.Combine(leavingImprovementDir, "improvement.json");
				if (File.Exists(path))
				{
					ImprovementManifest improvementManifest2 = JsonSerializer.Deserialize<ImprovementManifest>(File.ReadAllText(path), Json);
					if (improvementManifest2 != null)
					{
						improvementManifest2.Dir = leavingImprovementDir;
						list2.Add(improvementManifest2);
					}
				}
			}
			catch (Exception ex)
			{
				log("[Улучшения] манифест уходящего в '" + leavingImprovementDir + "' не прочитался: " + ex.Message);
			}
		}
		List<IGrouping<string, ImprovementManifest>> list3 = (from g in list.Where((ImprovementManifest m) => !string.IsNullOrWhiteSpace(m.ExclusiveGroup)).GroupBy((ImprovementManifest m) => m.ExclusiveGroup, StringComparer.OrdinalIgnoreCase)
			where g.Count() > 1
			select g).ToList();
		if (list3.Count > 0)
		{
			IGrouping<string, ImprovementManifest> grouping = list3[0];
			return Fail(improvementApplyResult, Loc.T("error.improvementExclusiveGroup", ("group", grouping.Key), ("names", string.Join(", ", grouping.Select((ImprovementManifest x) => x.Name)))));
		}
		List<string> list4 = (from improvementSlot in list.SelectMany((ImprovementManifest m) => m.Slots)
			select Norm(improvementSlot.Container)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item3 in req.ContainersToReset.Select(Norm))
		{
			if (!list4.Contains(item3, StringComparer.OrdinalIgnoreCase))
			{
				list4.Add(item3);
				hashSet.Add(item3);
			}
		}
		string fullPath;
		foreach (ImprovementManifest item4 in list)
		{
			foreach (ImprovementSlot slot in item4.Slots)
			{
				if (!SafePath.TryResolveInside(req.GtaRoot, slot.Container, out fullPath, out string error))
				{
					return Fail(improvementApplyResult, Loc.T("error.improvementContainerOutsideGame", ("name", item4.Name), ("container", slot.Container), ("why", error)));
				}
				if (!SafePath.IsSafeRelative(slot.Entry) || slot.Entry.IndexOfAny(new char[2] { '/', '\\' }) >= 0)
				{
					return Fail(improvementApplyResult, Loc.T("error.improvementSlotNameBad", ("name", item4.Name), ("entry", slot.Entry)));
				}
				if (!string.IsNullOrEmpty(slot.File) && !SafePath.IsSafeRelative(slot.File))
				{
					return Fail(improvementApplyResult, Loc.T("error.improvementSlotBlobOutside", ("name", item4.Name), ("file", slot.File)));
				}
				if (!string.IsNullOrEmpty(slot.Dir) && !SafePath.IsSafeRelative(slot.Dir))
				{
					return Fail(improvementApplyResult, Loc.T("error.improvementOwnFilesOutside", ("name", item4.Name), ("dir", slot.Dir)));
				}
			}
			foreach (ImprovementUpdateFile updateFile in item4.UpdateFiles)
			{
				if (!SafePath.IsSafeRelative(updateFile.File))
				{
					return Fail(improvementApplyResult, Loc.T("error.improvementFileOutside", ("name", item4.Name), ("file", updateFile.File)));
				}
				if (!SafePath.IsSafeRelative(updateFile.Target))
				{
					return Fail(improvementApplyResult, Loc.T("error.improvementUpdateTargetBad", ("name", item4.Name), ("target", updateFile.Target)));
				}
			}
			foreach (ImprovementRegistration item5 in item4.Registration)
			{
				if (!SafePath.IsSafeRelative(item5.ContentBaseFile) || !SafePath.IsSafeRelative(item5.Setup2BaseFile))
				{
					return Fail(improvementApplyResult, Loc.T("error.improvementRegistrationBaseOutside", ("name", item4.Name)));
				}
				if (!SafePath.IsSafeRelative(item5.Pack) || item5.Pack.IndexOfAny(new char[2] { '/', '\\' }) >= 0)
				{
					return Fail(improvementApplyResult, Loc.T("error.improvementPackNameBad", ("name", item4.Name), ("pack", item5.Pack)));
				}
			}
		}
		foreach (string item6 in hashSet)
		{
			if (!SafePath.TryResolveInside(req.GtaRoot, item6, out fullPath, out string error2))
			{
				return Fail(improvementApplyResult, Loc.T("error.improvementContainerOutsideGame", ("name", item6), ("container", item6), ("why", error2)));
			}
		}
		foreach (string container in list4)
		{
			string text2 = SafePath.ResolveInside(req.GtaRoot, container, Loc.T("misc.improvementContainerPath"));
			if (!File.Exists(text2))
			{
				if (!hashSet.Contains(container))
				{
					return Fail(improvementApplyResult, Loc.T("error.containerNotFound", ("path", text2)));
				}
				continue;
			}
			string text3 = req.CleanContainerProvider(container);
			if (text3 == null || !File.Exists(text3))
			{
				if (hashSet.Contains(container))
				{
					log("[Улучшения] " + container + ": чистой копии нет - контейнер остаётся как есть");
					improvementApplyResult.Notes.Add(Loc.T("error.noCleanCopyForContainer", ("container", container)));
					continue;
				}
				return Fail(improvementApplyResult, Loc.T("error.noCleanCopyForContainer", ("container", container)));
			}
			log($"[Улучшения] {container}: восстановление чистого ({new FileInfo(text3).Length:N0} б)");
			File.Copy(text3, text2, overwrite: true);
			if (hashSet.Contains(container))
			{
				improvementApplyResult.Notes.Add(container + " - возвращён чистым");
				continue;
			}
			string text4 = NgContainer.MakeReadableCopy(text2);
			string text5 = text4 ?? text2;
			if (text4 != null)
			{
				log("[Улучшения] " + container + ": залочен, работаю на раскрытой копии");
			}
			foreach (IGrouping<string, (ImprovementManifest, ImprovementSlot)> item7 in list.SelectMany((ImprovementManifest m) => from item3 in m.Slots
				where Norm(item3.Container).Equals(container, StringComparison.OrdinalIgnoreCase)
				select (Manifest: m, Slot: item3)).GroupBy(((ImprovementManifest Manifest, ImprovementSlot Slot) x) => x.Slot.Entry, StringComparer.OrdinalIgnoreCase))
			{
				string key = item7.Key;
				List<(ImprovementManifest, ImprovementSlot)> source = item7.ToList();
				List<(ImprovementManifest, ImprovementSlot)> list5 = source.Where(((ImprovementManifest Manifest, ImprovementSlot Slot) x) => x.Slot.Mode.Equals("replace", StringComparison.OrdinalIgnoreCase)).ToList();
				List<(ImprovementManifest, ImprovementSlot)> list6 = source.Where(((ImprovementManifest Manifest, ImprovementSlot Slot) x) => x.Slot.Mode.Equals("merge", StringComparison.OrdinalIgnoreCase)).ToList();
				if (list5.Count > 1)
				{
					return Fail(improvementApplyResult, Loc.T("error.slotClaimedByMany", ("container", container), ("entry", key), ("count", list5.Count)));
				}
				if (list5.Count == 1 && list6.Count > 0)
				{
					return Fail(improvementApplyResult, Loc.T("error.slotClaimedWholeCannotMerge", ("container", container), ("entry", key), ("owner", list5[0].Item1.Name), ("others", string.Join(", ", list6.Select(((ImprovementManifest Manifest, ImprovementSlot Slot) x) => x.Manifest.Name)))));
				}
				byte[] array;
				if (list5.Count == 1)
				{
					string text6 = SafePath.ResolveInside(list5[0].Item1.Dir, list5[0].Item2.File, Loc.T("misc.improvementSlotBlob"));
					if (!File.Exists(text6))
					{
						return Fail(improvementApplyResult, Loc.T("error.slotBlobMissing", ("path", text6)));
					}
					array = File.ReadAllBytes(text6);
					log($"[Улучшения] {key}: целиком от '{list5[0].Item1.Name}' ({array.Length:N0} б)");
					array = SanitizeSlotBlob(array, key, list5[0].Item1.Name, log, out string poisoned);
					if (poisoned != null)
					{
						return Fail(improvementApplyResult, poisoned);
					}
				}
				else
				{
					List<(string, byte[])> list7 = new List<(string, byte[])>();
					foreach (var item8 in list6)
					{
						ImprovementManifest item = item8.Item1;
						ImprovementSlot item2 = item8.Item2;
						string text7 = SafePath.ResolveInside(item.Dir, item2.Dir, Loc.T("misc.improvementOwnFilesFolder"));
						if (!Directory.Exists(text7))
						{
							return Fail(improvementApplyResult, Loc.T("error.ownFilesDirMissing", ("path", text7)));
						}
						string[] files = Directory.GetFiles(text7, "*", SearchOption.AllDirectories);
						foreach (string text8 in files)
						{
							list7.Add((text8.Substring(text7.Length + 1).Replace('\\', '/'), File.ReadAllBytes(text8)));
						}
						log($"[Улучшения] {key}: + '{item.Name}', своих файлов {Directory.GetFiles(text7, "*", SearchOption.AllDirectories).Length}");
					}
					IGrouping<string, (string, byte[])> grouping2 = list7.GroupBy(((string Name, byte[] Bytes) x) => x.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault((IGrouping<string, (string Name, byte[] Bytes)> g) => g.Count() > 1);
					if (grouping2 != null)
					{
						return Fail(improvementApplyResult, Loc.T("error.slotDuplicateFile", ("entry", key), ("file", grouping2.Key)));
					}
					byte[] array2;
					using (RpfSlotReader rpfSlotReader = new RpfSlotReader(text5))
					{
						array2 = rpfSlotReader.Read(key);
					}
					if (array2 == null)
					{
						return Fail(improvementApplyResult, Loc.T("error.slotMissingInClean", ("container", container), ("entry", key)));
					}
					array = BuildMergedSlot(array2, key, list7, log);
				}
				ReplaceRootEntry(text5, key, array);
				improvementApplyResult.Notes.Add($"{container}:/{key} - {array.Length:N0} б");
			}
			string fileName = Path.GetFileName(text2);
			ArchiveFixer.FixOrThrow(text5, fileName);
			if (text4 != null)
			{
				File.Copy(text4, text2, overwrite: true);
				NgContainer.DropCopy(text4);
			}
			log($"[Улучшения] {container}: записан ({new FileInfo(text2).Length:N0} б)");
		}
		List<KeyValuePair<string, byte[]>> list8 = new List<KeyValuePair<string, byte[]>>();
		List<string> list9 = new List<string>();
		VanillaLookup vanillaLookup = VanillaLookup.Open(req.CleanUpdateRpfPath);
		using (vanillaLookup)
		{
			foreach (ImprovementManifest item9 in list)
			{
				foreach (ImprovementUpdateFile updateFile2 in item9.UpdateFiles)
				{
					string text9 = SafePath.ResolveInside(item9.Dir, updateFile2.File, Loc.T("misc.improvementUpdateRpfFile"));
					if (!File.Exists(text9))
					{
						return Fail(improvementApplyResult, Loc.T("error.improvementFileMissing", ("path", text9)));
					}
					byte[] array3 = File.ReadAllBytes(text9);
					if (vanillaLookup.IsSameAsVanilla(updateFile2.Target, array3))
					{
						list9.Add(updateFile2.Target);
					}
					else
					{
						list8.Add(new KeyValuePair<string, byte[]>(updateFile2.Target, array3));
					}
				}
			}
		}
		if (list9.Count > 0)
		{
			log($"[Улучшения] пропущено {list9.Count} целей, идентичных ванильным (перезапись только снесла бы чужие моды): {string.Join(", ", list9.Take(8))}" + ((list9.Count > 8) ? $" и ещё {list9.Count - 8}" : ""));
			improvementApplyResult.Notes.Add($"пропущено ванильных целей: {list9.Count}");
		}
		IReadOnlySet<string> improvementOwned = CollectImprovementOwnedNames(req.ImprovementDirs, list.Concat(list2).ToList());
		foreach (IGrouping<string, (ImprovementManifest, ImprovementRegistration)> item10 in list.SelectMany((ImprovementManifest m) => m.Registration.Select((ImprovementRegistration r) => (m: m, r: r))).GroupBy(((ImprovementManifest m, ImprovementRegistration r) x) => x.r.Pack, StringComparer.OrdinalIgnoreCase))
		{
			List<ImprovementRegistration> source2 = item10.Select(((ImprovementManifest m, ImprovementRegistration r) x) => x.r).ToList();
			(ImprovementManifest, ImprovementRegistration) tuple = item10.First();
			string text10 = SafePath.ResolveInside(tuple.Item1.Dir, tuple.Item2.ContentBaseFile, Loc.T("misc.contentXmlBase"));
			string text11 = SafePath.ResolveInside(tuple.Item1.Dir, tuple.Item2.Setup2BaseFile, Loc.T("misc.setup2XmlBase"));
			if (!File.Exists(text10))
			{
				return Fail(improvementApplyResult, Loc.T("error.baseContentXmlMissing", ("path", text10)));
			}
			if (!File.Exists(text11))
			{
				return Fail(improvementApplyResult, Loc.T("error.baseSetup2XmlMissing", ("path", text11)));
			}
			List<string> list10 = source2.SelectMany((ImprovementRegistration r) => r.Rpf).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			List<string> list11 = source2.SelectMany((ImprovementRegistration r) => r.Ityp).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			int num2 = SubPackIndexes(list, item10.Key).DefaultIfEmpty(0).Max();
			if (num2 == 0)
			{
				num2 = source2.Max((ImprovementRegistration r) => Math.Max(1, r.SubPackCount));
			}
			else
			{
				try
				{
					EnsureSubPackChain(req.GtaRoot, item10.Key, num2, improvementApplyResult, log);
				}
				catch (Exception ex2)
				{
					return Fail(improvementApplyResult, Loc.T("error.contentXmlBuildFailed", ("pack", item10.Key), ("reason", ex2.Message)));
				}
			}
			string s;
			try
			{
				string text12 = File.ReadAllText(text10);
				List<string> list12 = ForeignEnableItems(ReadLivePackContentXml(req.GtaRoot, item10.Key), text12, improvementOwned, tuple.Item2.Device, log);
				if (list12.Count > 0)
				{
					log($"[Улучшения] {item10.Key}: переношу чужие записи ({list12.Count}): {string.Join(", ", list12)}");
				}
				s = BuildContentXml(text12, tuple.Item2.Device, tuple.Item2.ChangeSet, list10, list11, list12);
			}
			catch (Exception ex3)
			{
				return Fail(improvementApplyResult, Loc.T("error.contentXmlBuildFailed", ("pack", item10.Key), ("reason", ex3.Message)));
			}
			string s2 = SetSubPackCount(File.ReadAllText(text11), num2);
			list8.Add(new KeyValuePair<string, byte[]>("dlc_patch/" + item10.Key + "/content.xml", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(s)));
			list8.Add(new KeyValuePair<string, byte[]>("dlc_patch/" + item10.Key + "/setup2.xml", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(s2)));
			log($"[Улучшения] регистрация {item10.Key}: rpf {string.Join(", ", list10)}; ityp {((list11.Count == 0) ? "-" : string.Join(", ", list11))}; subPackCount={num2}");
		}
		HashSet<string> hashSet2 = new HashSet<string>(from r in list.SelectMany((ImprovementManifest m) => m.Registration)
			select r.Pack, StringComparer.OrdinalIgnoreCase);
		foreach (IGrouping<string, (ImprovementManifest, ImprovementRegistration)> item11 in list2.SelectMany((ImprovementManifest m) => m.Registration.Select((ImprovementRegistration r) => (m: m, r: r))).GroupBy(((ImprovementManifest m, ImprovementRegistration r) x) => x.r.Pack, StringComparer.OrdinalIgnoreCase))
		{
			if (hashSet2.Contains(item11.Key))
			{
				continue;
			}
			(ImprovementManifest, ImprovementRegistration) tuple2 = item11.First();
			string path2;
			string path3;
			try
			{
				path2 = SafePath.ResolveInside(tuple2.Item1.Dir, tuple2.Item2.ContentBaseFile, Loc.T("misc.contentXmlBase"));
				path3 = SafePath.ResolveInside(tuple2.Item1.Dir, tuple2.Item2.Setup2BaseFile, Loc.T("misc.setup2XmlBase"));
			}
			catch (Exception ex4)
			{
				log($"[Улучшения] {item11.Key}: базы уходящего не читаются ({ex4.Message}) - регистрация остаётся как есть");
				improvementApplyResult.Notes.Add(item11.Key + ": не удалось сбросить регистрацию (нет баз)");
				continue;
			}
			if (!File.Exists(path2) || !File.Exists(path3))
			{
				log("[Улучшения] " + item11.Key + ": баз уходящего нет на диске - регистрация остаётся как есть");
				improvementApplyResult.Notes.Add(item11.Key + ": не удалось сбросить регистрацию (нет баз)");
				continue;
			}
			string text13 = ReadLivePackContentXml(req.GtaRoot, item11.Key);
			if (text13 == null)
			{
				continue;
			}
			string text15;
			try
			{
				string text14 = File.ReadAllText(path2);
				List<string> list13 = ForeignEnableItems(text13, text14, improvementOwned, tuple2.Item2.Device, log);
				if (list13.Count > 0)
				{
					log($"[Улучшения] {item11.Key}: сброс, переношу чужие записи ({list13.Count}): {string.Join(", ", list13)}");
				}
				text15 = ((list13.Count > 0) ? BuildContentXml(text14, tuple2.Item2.Device, tuple2.Item2.ChangeSet, Array.Empty<string>(), Array.Empty<string>(), list13) : text14);
			}
			catch (Exception ex5)
			{
				return Fail(improvementApplyResult, Loc.T("error.contentXmlBuildFailed", ("pack", item11.Key), ("reason", ex5.Message)));
			}
			if (!string.Equals(text13.TrimStart('\ufeff').Trim(), text15.TrimStart('\ufeff').Trim(), StringComparison.Ordinal))
			{
				list8.Add(new KeyValuePair<string, byte[]>("dlc_patch/" + item11.Key + "/content.xml", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text15)));
				list8.Add(new KeyValuePair<string, byte[]>("dlc_patch/" + item11.Key + "/setup2.xml", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(File.ReadAllText(path3))));
				log("[Улучшения] " + item11.Key + ": регистрация сброшена к ванильной базе");
				improvementApplyResult.Notes.Add(item11.Key + " - регистрация сброшена");
			}
		}
		List<string> list14 = new List<string>();
		if (!string.IsNullOrWhiteSpace(req.CleanUpdateRpfPath) && File.Exists(req.CleanUpdateRpfPath))
		{
			HashSet<string> hashSet3 = new HashSet<string>(from r in list.Concat(list2).SelectMany((ImprovementManifest m) => m.Registration)
				select r.Pack, StringComparer.OrdinalIgnoreCase);
			string rpfPath = Path.Combine(req.GtaRoot, "update", "update.rpf");
			(string, string, string)[] poisonedNgRegistrations = PoisonedNgRegistrations;
			for (int num = 0; num < poisonedNgRegistrations.Length; num++)
			{
				var (text16, text17, changeSet) = poisonedNgRegistrations[num];
				try
				{
					string text18 = text16.Split('/')[1];
					if (hashSet3.Contains(text18))
					{
						continue;
					}
					byte[] bytesFromArchiveExactPath = PatchCustomizationSupport.GetBytesFromArchiveExactPath(rpfPath, text16);
					if (bytesFromArchiveExactPath == null)
					{
						continue;
					}
					byte[] bytesFromArchiveExactPath2 = PatchCustomizationSupport.GetBytesFromArchiveExactPath(req.CleanUpdateRpfPath, text16);
					if (bytesFromArchiveExactPath2 == null)
					{
						list14.Add(text16);
						continue;
					}
					byte[] array4 = bytesFromArchiveExactPath2;
					if (text16.EndsWith("content.xml", StringComparison.OrdinalIgnoreCase) && text17 != null)
					{
						string text19 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(bytesFromArchiveExactPath2);
						List<string> list15 = ForeignEnableItems(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(bytesFromArchiveExactPath), text19, improvementOwned, text17, log);
						if (list15.Count > 0)
						{
							log($"[Улучшения] санация {text18}: переношу чужие записи ({list15.Count}): {string.Join(", ", list15)}");
							array4 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(BuildContentXml(text19, text17, changeSet, Array.Empty<string>(), Array.Empty<string>(), list15));
						}
					}
					if (!bytesFromArchiveExactPath.AsSpan().SequenceEqual(array4))
					{
						list8.Add(new KeyValuePair<string, byte[]>(text16, array4));
						log($"[Улучшения] санация: {text16} возвращён к ванильному ({bytesFromArchiveExactPath.Length:N0} → {array4.Length:N0} б)");
						improvementApplyResult.Notes.Add("санация: " + text16);
					}
				}
				catch (Exception ex6)
				{
					log($"[Улучшения] санация {text16}: пропущена ({ex6.Message})");
				}
			}
		}
		List<string> list16 = list.SelectMany((ImprovementManifest m) => m.EntityFx).ToList();
		List<string> list17 = (from t in list2.SelectMany((ImprovementManifest m) => m.EntityFx).Select(EntityFxTag)
			where t.Length > 0
			select t).Except(list16.Select(EntityFxTag), StringComparer.OrdinalIgnoreCase).ToList();
		if (list16.Count > 0 || list17.Count > 0)
		{
			try
			{
				int num3 = list8.FindLastIndex((KeyValuePair<string, byte[]> kv) => Norm(kv.Key).Equals("common/data/effects/entityfx.dat", StringComparison.OrdinalIgnoreCase));
				byte[] array5 = ((num3 >= 0) ? list8[num3].Value : PatchCustomizationSupport.GetBytesFromArchiveExactPath(Path.Combine(req.GtaRoot, "update", "update.rpf"), "common/data/effects/entityfx.dat"));
				if (array5 == null)
				{
					log("[Улучшения] common/data/effects/entityfx.dat: в update.rpf нет - теги эффектов не дописаны");
					improvementApplyResult.Notes.Add("common/data/effects/entityfx.dat: не найден, эффекты улучшений не подключены");
				}
				else
				{
					string text20 = Encoding.Latin1.GetString(array5);
					string text21 = MergeEntityFx(text20, list16, list17, out var added, out var removed);
					if (!string.Equals(text20, text21, StringComparison.Ordinal))
					{
						byte[] bytes = Encoding.Latin1.GetBytes(text21);
						if (num3 >= 0)
						{
							list8[num3] = new KeyValuePair<string, byte[]>(list8[num3].Key, bytes);
						}
						else
						{
							list8.Add(new KeyValuePair<string, byte[]>("common/data/effects/entityfx.dat", bytes));
						}
						log($"[Улучшения] {"common/data/effects/entityfx.dat"}: тегов эффектов +{added} -{removed}");
						improvementApplyResult.Notes.Add($"{"common/data/effects/entityfx.dat"}: +{added} -{removed}");
					}
				}
			}
			catch (Exception ex7)
			{
				log($"[Улучшения] {"common/data/effects/entityfx.dat"}: не удалось дописать ({ex7.Message})");
				improvementApplyResult.Notes.Add("common/data/effects/entityfx.dat: не удалось дописать (" + ex7.Message + ")");
			}
		}
		if (list8.Count > 0)
		{
			string text22 = Path.Combine(req.GtaRoot, "update", "update.rpf");
			if (!File.Exists(text22))
			{
				return Fail(improvementApplyResult, Loc.T("error.pathNotFound", ("path", text22)));
			}
			log($"[Улучшения] update.rpf: замен {list8.Count}");
			bool flag = PatchCustomizationSupport.ReplaceFilesInLiveArchive(text22, list8, out int appliedCount, out List<string> skippedPaths, addMissingPlainPaths: true);
			improvementApplyResult.Notes.Add($"update.rpf - применено {appliedCount}, пропущено {skippedPaths.Count}");
			foreach (string item12 in skippedPaths)
			{
				improvementApplyResult.Notes.Add("  пропущен (нет в архиве): " + item12);
			}
			if (!flag)
			{
				return Fail(improvementApplyResult, Loc.T("error.updateRpfReplaceFailed"));
			}
		}
		if (list14.Count > 0)
		{
			string archivePath = Path.Combine(req.GtaRoot, "update", "update.rpf");
			try
			{
				int num4 = DeletePlainPaths(archivePath, list14, log);
				if (num4 > 0)
				{
					improvementApplyResult.Notes.Add($"санация: удалено ядовитых регистраций {num4}");
				}
			}
			catch (Exception ex8)
			{
				log("[Улучшения] санация: удаление не удалось (" + ex8.Message + ") - оставлено как есть");
			}
		}
		improvementApplyResult.Success = true;
		improvementApplyResult.Message = ((list.Count == 0) ? Loc.T("misc.improvementsRemovedClean") : Loc.T("misc.improvementsApplied", ("count", list.Count)));
		log("[Улучшения] " + improvementApplyResult.Message);
		return improvementApplyResult;
	}

	private static int DeletePlainPaths(string archivePath, IReadOnlyList<string> targets, Action<string> log)
	{
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archivePath);
		int num = 0;
		foreach (string target in targets)
		{
			string[] parts = Norm(target).Split('/', StringSplitOptions.RemoveEmptyEntries);
			IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
			int i;
			for (i = 0; i < parts.Length - 1; i++)
			{
				if (archiveDirectory == null)
				{
					break;
				}
				archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			}
			IArchiveFile archiveFile = archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory != null && archiveFile != null)
			{
				try
				{
					archiveDirectory.DeleteFile(archiveFile);
					num++;
					log("[Улучшения] санация: удалён " + target + " (в ванили его нет)");
				}
				catch (Exception ex)
				{
					log($"[Улучшения] санация: {target} не удалился ({ex.Message})");
				}
			}
		}
		if (num > 0)
		{
			rageArchiveWrapper.Flush();
		}
		return num;
	}

	private static void ReplaceRootEntry(string containerPath, string entryName, byte[] bytes)
	{
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(containerPath);
		if (!(rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(entryName, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
		{
			throw new InvalidOperationException(Loc.T("error.containerEntryMissing", ("entry", entryName)));
		}
		archiveBinaryFile.Import(new MemoryStream(bytes));
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.UncompressedSize = bytes.LongLength;
		rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
		rageArchiveWrapper.Flush();
	}

	private static byte[] BuildMergedSlot(byte[] baseBlob, string entryName, IReadOnlyList<(string Name, byte[] Bytes)> own, Action<string> log)
	{
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics.Slot", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		string text2 = SafePath.ResolveLeafInside(text, entryName, Loc.T("misc.improvementSlotName"));
		try
		{
			File.WriteAllBytes(text2, baseBlob);
			string text3 = NgContainer.MakeReadableCopy(text2);
			if (text3 != null)
			{
				File.Copy(text3, text2, overwrite: true);
				NgContainer.DropCopy(text3);
			}
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text2))
			{
				DropFiller(rageArchiveWrapper.Root, entryName, log);
				foreach (var (relPath, bytes) in own)
				{
					WriteInto(rageArchiveWrapper.Root, relPath, bytes);
				}
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			ArchiveFixer.FixOrThrow(text2, entryName);
			byte[] array = File.ReadAllBytes(text2);
			log($"[Улучшения] {entryName}: собран ({baseBlob.Length:N0} → {array.Length:N0} б, добавлено {own.Count})");
			return array;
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

	private static byte[] SanitizeSlotBlob(byte[] blob, string entryName, string improvementName, Action<string> log, out string? poisoned)
	{
		poisoned = null;
		int num = 0;
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics.Slot", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		string text2 = SafePath.ResolveLeafInside(text, entryName, Loc.T("misc.improvementSlotName"));
		try
		{
			File.WriteAllBytes(text2, blob);
			string text3 = NgContainer.MakeReadableCopy(text2);
			if (text3 != null)
			{
				File.Copy(text3, text2, overwrite: true);
				NgContainer.DropCopy(text3);
			}
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text2))
			{
				num = DropFiller(rageArchiveWrapper.Root, entryName, log);
				if (num == 0)
				{
					return blob;
				}
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			ArchiveFixer.FixOrThrow(text2, entryName);
			byte[] array = File.ReadAllBytes(text2);
			log($"[Улучшения] {entryName}: блоб пересобран после санации ({blob.Length:N0} → {array.Length:N0} б, выброшено записей: {num})");
			return array;
		}
		catch (Exception ex)
		{
			if (num > 0)
			{
				poisoned = Loc.T("error.slotBlobPoisoned", ("name", improvementName), ("entry", entryName), ("count", num.ToString()), ("detail", ex.GetType().Name + ": " + ex.Message));
				log("[Улучшения] " + entryName + ": " + poisoned);
				return blob;
			}
			log($"[Улучшения] {entryName}: санация блоба не удалась ({ex.GetType().Name}: {ex.Message}) - ставим как есть");
			return blob;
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

	private static string BuildContentXml(string vanilla, string device, string changeSet, IReadOnlyList<string> rpfs, IReadOnlyList<string> ityps, IReadOnlyList<string> foreign)
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (string rpf in rpfs)
		{
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(264, 2, stringBuilder2);
			handler.AppendLiteral("\r\n        <Item>\r\n            <filename>");
			handler.AppendFormatted(device);
			handler.AppendLiteral(":/");
			handler.AppendFormatted(rpf);
			handler.AppendLiteral("</filename>\r\n            <fileType>RPF_FILE</fileType>\r\n            <locked value=\"true\"/>\r\n            <disabled value=\"true\"/>\r\n            <persistent value=\"true\"/>\r\n            <overlay value=\"true\"/>\r\n        </Item>");
			stringBuilder3.Append(ref handler);
		}
		foreach (string ityp in ityps)
		{
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(290, 2, stringBuilder2);
			handler.AppendLiteral("\r\n        <Item>\r\n            <filename>");
			handler.AppendFormatted(device);
			handler.AppendLiteral(":/");
			handler.AppendFormatted(ityp);
			handler.AppendLiteral("</filename>\r\n            <fileType>DLC_ITYP_REQUEST</fileType>\r\n            <overlay value=\"false\" />\r\n            <disabled value=\"true\" />\r\n            <persistent value=\"false\" />\r\n            <contents>CONTENTS_PROPS</contents>\r\n        </Item>");
			stringBuilder4.Append(ref handler);
		}
		int num = vanilla.LastIndexOf("</dataFiles>", StringComparison.OrdinalIgnoreCase);
		if (num < 0)
		{
			throw new InvalidOperationException(Loc.T("error.baseNoDataFiles"));
		}
		string xml = vanilla.Insert(num, stringBuilder.ToString());
		StringBuilder stringBuilder5 = new StringBuilder();
		foreach (string item in rpfs.Concat(ityps))
		{
			StringBuilder stringBuilder2 = stringBuilder5;
			StringBuilder stringBuilder6 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(32, 2, stringBuilder2);
			handler.AppendLiteral("\n                <Item>");
			handler.AppendFormatted(device);
			handler.AppendLiteral(":/");
			handler.AppendFormatted(item);
			handler.AppendLiteral("</Item>");
			stringBuilder6.Append(ref handler);
		}
		foreach (string item2 in foreign)
		{
			StringBuilder stringBuilder2 = stringBuilder5;
			StringBuilder stringBuilder7 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(30, 1, stringBuilder2);
			handler.AppendLiteral("\n                <Item>");
			handler.AppendFormatted(item2);
			handler.AppendLiteral("</Item>");
			stringBuilder7.Append(ref handler);
		}
		return AddToChangeSet(xml, changeSet, stringBuilder5.ToString());
	}

	private static List<string> ForeignEnableItems(string? live, string vanillaBase, IReadOnlySet<string> improvementOwned, string packDevice, Action<string>? log = null)
	{
		List<string> list = new List<string>();
		if (string.IsNullOrEmpty(live))
		{
			return list;
		}
		Regex regex = new Regex("<Item>\\s*([^<\\s][^<]*?)\\s*</Item>", RegexOptions.IgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (Match item2 in regex.Matches(vanillaBase))
		{
			hashSet.Add(item2.Groups[1].Value);
		}
		List<string> list2 = new List<string>();
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (Match item3 in regex.Matches(live))
		{
			string value = item3.Groups[1].Value;
			if (value.Length == 0 || value.Contains('<') || hashSet.Contains(value))
			{
				continue;
			}
			int num = value.IndexOf(":/", StringComparison.Ordinal);
			string text = ((num >= 0) ? value.Substring(0, num) : "");
			string text2;
			if (num < 0)
			{
				text2 = value;
			}
			else
			{
				string text3 = value;
				int num2 = num + 2;
				text2 = text3.Substring(num2, text3.Length - num2);
			}
			string item = text2;
			if (improvementOwned.Contains(item))
			{
				continue;
			}
			if (text.Equals(packDevice, StringComparison.OrdinalIgnoreCase))
			{
				if (list2.Count < 16)
				{
					list2.Add(value);
				}
			}
			else if (hashSet2.Add(value))
			{
				list.Add(value);
			}
		}
		if (list2.Count > 0)
		{
			log?.Invoke($"[Улучшения] выброшены осколки чужого инсталлера на устройстве {packDevice} ({list2.Count}): {string.Join(", ", list2)}");
		}
		return list;
	}

	private static IReadOnlySet<string> CollectImprovementOwnedNames(IReadOnlyList<string> dirs, IReadOnlyList<ImprovementManifest> manifests)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (ImprovementManifest manifest in manifests)
		{
			foreach (ImprovementRegistration item in manifest.Registration)
			{
				foreach (string item2 in item.Rpf)
				{
					hashSet.Add(item2);
				}
				foreach (string item3 in item.Ityp)
				{
					hashSet.Add(item3);
				}
			}
		}
		foreach (string dir in dirs)
		{
			string directoryName = Path.GetDirectoryName(dir);
			if (string.IsNullOrEmpty(directoryName) || !Directory.Exists(directoryName))
			{
				continue;
			}
			foreach (string item4 in Directory.EnumerateDirectories(directoryName))
			{
				string path = Path.Combine(item4, "improvement.json");
				if (!File.Exists(path))
				{
					continue;
				}
				try
				{
					ImprovementManifest improvementManifest = JsonSerializer.Deserialize<ImprovementManifest>(File.ReadAllText(path), Json);
					if (improvementManifest?.Registration == null)
					{
						continue;
					}
					foreach (ImprovementRegistration item5 in improvementManifest.Registration)
					{
						foreach (string item6 in item5.Rpf)
						{
							hashSet.Add(item6);
						}
						foreach (string item7 in item5.Ityp)
						{
							hashSet.Add(item7);
						}
					}
				}
				catch
				{
				}
			}
		}
		return hashSet;
	}

	private static string? ReadLivePackContentXml(string gtaRoot, string pack)
	{
		try
		{
			string path = Path.Combine(gtaRoot, "update", "update.rpf");
			if (!File.Exists(path))
			{
				return null;
			}
			using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, "update.rpf", leaveOpen: true);
			IArchiveFile archiveFile = (rageArchiveWrapper.Root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals("dlc_patch", StringComparison.OrdinalIgnoreCase))?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(pack, StringComparison.OrdinalIgnoreCase)))?.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return null;
			}
			return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(RpfRealBytes.Get(archiveFile));
		}
		catch
		{
			return null;
		}
	}

	private static string AddToChangeSet(string xml, string changeSet, string items)
	{
		int num = xml.IndexOf("<changeSetName>" + changeSet + "</changeSetName>", StringComparison.OrdinalIgnoreCase);
		if (num < 0)
		{
			throw new InvalidOperationException(Loc.T("error.noChangeSet", ("changeSet", changeSet)));
		}
		int num2 = xml.IndexOf("<filesToEnable />", num, StringComparison.OrdinalIgnoreCase);
		int num3 = xml.IndexOf("<filesToEnable>", num, StringComparison.OrdinalIgnoreCase);
		if (num2 >= 0 && (num3 < 0 || num2 < num3))
		{
			return xml.Remove(num2, "<filesToEnable />".Length).Insert(num2, "<filesToEnable>" + items + "</filesToEnable>");
		}
		if (num3 < 0)
		{
			throw new InvalidOperationException(Loc.T("error.changeSetNoFilesToEnable", ("changeSet", changeSet)));
		}
		int startIndex = xml.IndexOf("</filesToEnable>", num3, StringComparison.OrdinalIgnoreCase);
		return xml.Insert(startIndex, items);
	}

	internal static string EntityFxTag(string line)
	{
		string text = line.Trim();
		if (text.Length == 0 || text.StartsWith('#') || text.EndsWith("_START", StringComparison.Ordinal) || text.EndsWith("_END", StringComparison.Ordinal))
		{
			return "";
		}
		int num = text.IndexOfAny(new char[2] { '\t', ' ' });
		if (num >= 0)
		{
			return text.Substring(0, num);
		}
		return text;
	}

	internal static string MergeEntityFx(string text, IEnumerable<string> add, IEnumerable<string> removeTags, out int added, out int removed)
	{
		added = (removed = 0);
		string separator = (text.Contains("\r\n") ? "\r\n" : "\n");
		List<string> list = text.Replace("\r\n", "\n").Split('\n').ToList();
		int num = list.FindIndex((string l) => l.TrimStart().StartsWith("ENTITYFX_AMBIENT_PTFX_START", StringComparison.Ordinal));
		int num2 = ((num < 0) ? (-1) : list.FindIndex(num + 1, (string l) => l.TrimStart().StartsWith("ENTITYFX_AMBIENT_PTFX_END", StringComparison.Ordinal)));
		if (num < 0 || num2 < 0)
		{
			throw new InvalidDataException("entityfx.dat: ENTITYFX_AMBIENT_PTFX section not found");
		}
		HashSet<string> hashSet = new HashSet<string>(removeTags, StringComparer.OrdinalIgnoreCase);
		for (int num3 = num2 - 1; num3 > num; num3--)
		{
			if (hashSet.Contains(EntityFxTag(list[num3])))
			{
				list.RemoveAt(num3);
				num2--;
				removed++;
			}
		}
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		for (int num4 = num + 1; num4 < num2; num4++)
		{
			hashSet2.Add(EntityFxTag(list[num4]));
		}
		List<string> list2 = new List<string>();
		foreach (string item in add)
		{
			string text2 = EntityFxTag(item);
			if (text2.Length > 0 && hashSet2.Add(text2))
			{
				list2.Add(item.TrimEnd('\r', '\n'));
			}
		}
		added = list2.Count;
		if (added == 0 && removed == 0)
		{
			return text;
		}
		int num5 = list.FindIndex(num + 1, num2 - num - 1, (string l) => l.StartsWith("#COUNT=", StringComparison.Ordinal));
		list.InsertRange((num5 >= 0) ? num5 : num2, list2);
		if (num5 >= 0)
		{
			num5 += list2.Count;
			if (int.TryParse(list[num5].AsSpan(7).Trim(), out var result))
			{
				list[num5] = $"#COUNT={result + added - removed}";
			}
		}
		return string.Join(separator, list);
	}

	internal static IEnumerable<int> SubPackIndexes(IEnumerable<ImprovementManifest> manifests, string pack)
	{
		Regex re = new Regex("^update/x64/dlcpacks/(?<pack>[^/]+)/dlc(?<n>[1-9]\\d?)\\.rpf$", RegexOptions.IgnoreCase);
		foreach (ImprovementSlot item in manifests.SelectMany((ImprovementManifest m) => m.Slots))
		{
			Match match = re.Match(Norm(item.Container));
			if (match.Success && match.Groups["pack"].Value.Equals(pack, StringComparison.OrdinalIgnoreCase))
			{
				yield return int.Parse(match.Groups["n"].Value);
			}
		}
	}

	public static bool HasSubPackMismatch(IEnumerable<string> improvementDirs, string? gtaRoot = null)
	{
		List<ImprovementManifest> list = new List<ImprovementManifest>();
		foreach (string improvementDir in improvementDirs)
		{
			try
			{
				string path = Path.Combine(improvementDir, "improvement.json");
				if (File.Exists(path))
				{
					ImprovementManifest improvementManifest = JsonSerializer.Deserialize<ImprovementManifest>(File.ReadAllText(path), Json);
					if (improvementManifest != null)
					{
						list.Add(improvementManifest);
					}
				}
			}
			catch
			{
			}
		}
		foreach (IGrouping<string, ImprovementRegistration> item in list.SelectMany((ImprovementManifest m) => m.Registration).GroupBy((ImprovementRegistration r) => r.Pack, StringComparer.OrdinalIgnoreCase))
		{
			int num = SubPackIndexes(list, item.Key).DefaultIfEmpty(0).Max();
			if (num > 0 && num != item.Max((ImprovementRegistration r) => Math.Max(1, r.SubPackCount)))
			{
				return true;
			}
			if (gtaRoot == null)
			{
				continue;
			}
			for (int num2 = 1; num2 < num; num2++)
			{
				if (SafePath.TryResolveInside(gtaRoot, $"update/x64/dlcpacks/{item.Key}/dlc{num2}.rpf", out string fullPath, out string _) && !File.Exists(fullPath))
				{
					return true;
				}
			}
		}
		return false;
	}

	private static void EnsureSubPackChain(string gtaRoot, string pack, int count, ImprovementApplyResult result, Action<string> log)
	{
		for (int i = 1; i < count; i++)
		{
			string text = $"update/x64/dlcpacks/{pack}/dlc{i}.rpf";
			string text2 = SafePath.ResolveInside(gtaRoot, text, Loc.T("misc.subPackStub"));
			if (File.Exists(text2))
			{
				continue;
			}
			string text3 = $"dlc{i}.rpf";
			string text4 = Path.Combine(Path.GetTempPath(), "MiamiGraphics.SubPack", Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(text4);
			try
			{
				string text5 = Path.Combine(text4, text3);
				using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(text5))
				{
					rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
					rageArchiveWrapper.Flush();
				}
				ArchiveFixer.FixOrThrow(text5, text3);
				Directory.CreateDirectory(Path.GetDirectoryName(text2));
				File.Copy(text5, text2, overwrite: false);
			}
			finally
			{
				try
				{
					Directory.Delete(text4, recursive: true);
				}
				catch
				{
				}
			}
			log($"[Улучшения] {pack}: положил пустую заглушку {text3} - подпаки монтируются только цепочкой");
			result.Notes.Add(text + " - заглушка подпака");
		}
	}

	private static string SetSubPackCount(string setupXml, int n)
	{
		Regex regex = new Regex("<subPackCount\\s+value=\"\\d+\"\\s*/>");
		if (!regex.IsMatch(setupXml))
		{
			throw new InvalidOperationException(Loc.T("error.baseSetup2NoSubPackCount"));
		}
		return regex.Replace(setupXml, $"<subPackCount value=\"{n}\" />", 1);
	}

	private static int DropFiller(IArchiveDirectory root, string slotName, Action<string> log)
	{
		List<IArchiveFile> list = new List<IArchiveFile>();
		IArchiveFile[] files = root.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (!(archiveFile is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			string text = archiveFile.Name ?? "";
			if (RpfEntrySanity.NameIsGarbage(text) || RpfEntrySanity.NameIsNonAscii(text))
			{
				log($"[Улучшения] {slotName}: выброшен мусор обфускации (непечатное имя, {SafeLen(archiveBinaryFile):N0} б)");
				list.Add(archiveFile);
				continue;
			}
			bool flag = RpfEntrySanity.NameSaysResource(text);
			bool flag2 = RpfEntrySanity.NameSaysNestedRpf(text);
			if (!flag && !flag2)
			{
				continue;
			}
			byte[] array;
			try
			{
				using MemoryStream memoryStream = new MemoryStream();
				archiveBinaryFile.Export(memoryStream);
				array = memoryStream.ToArray();
			}
			catch
			{
				continue;
			}
			if (flag2)
			{
				if (!IsRpf7(array))
				{
					log($"[Улучшения] {slotName}: выброшен фейковый вложенный rpf '{text}' ({array.Length:N0} б, не RPF7)");
					list.Add(archiveFile);
				}
			}
			else if (!IsRsc7(array))
			{
				string value = new string((from b in array.Take(4)
					select (char)((b < 32 || b >= 127) ? 46 : b)).ToArray());
				log($"[Улучшения] {slotName}: выброшена пустышка '{archiveFile.Name}' ({array.Length:N0} б в архиве, magic='{value}' вместо RSC7)");
				list.Add(archiveFile);
			}
		}
		int num = list.Count;
		foreach (IArchiveFile item in list)
		{
			root.DeleteFile(item);
		}
		foreach (IArchiveDirectory item2 in (from d in root.GetDirectories()
			where string.IsNullOrEmpty(d.Name) || d.Name.Any((char ch) => ch < ' ' || ch > '~')
			select d).ToList())
		{
			try
			{
				root.DeleteDirectory(item2);
				num++;
				log("[Улучшения] " + slotName + ": выброшен мусорный каталог обфускации");
			}
			catch (Exception ex)
			{
				log($"[Улучшения] {slotName}: мусорный каталог не удалился ({ex.Message}) - оставлен");
			}
		}
		return num;
	}

	private static long SafeLen(IArchiveBinaryFile bin)
	{
		try
		{
			return bin.Size;
		}
		catch
		{
			return 0L;
		}
	}

	private static void WriteInto(IArchiveDirectory root, string relPath, byte[] bytes)
	{
		string[] parts = relPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				archiveDirectory2 = archiveDirectory.CreateDirectory();
				archiveDirectory2.Name = parts[i];
			}
			archiveDirectory = archiveDirectory2;
		}
		string leaf = parts[^1];
		IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(leaf, StringComparison.OrdinalIgnoreCase));
		if (archiveFile is IArchiveBinaryFile archiveBinaryFile && !IsRsc7(bytes))
		{
			archiveBinaryFile.Import(new MemoryStream(bytes));
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = bytes.LongLength;
		}
		else if (archiveFile is IArchiveResourceFile archiveResourceFile && IsRsc7(bytes))
		{
			archiveResourceFile.Import(new MemoryStream(bytes));
		}
		else if (IsRsc7(bytes))
		{
			IArchiveResourceFile archiveResourceFile2 = archiveDirectory.CreateResourceFile();
			archiveResourceFile2.Name = leaf;
			archiveResourceFile2.Import(new MemoryStream(bytes));
		}
		else
		{
			IArchiveBinaryFile archiveBinaryFile2 = archiveDirectory.CreateBinaryFile();
			archiveBinaryFile2.Name = leaf;
			archiveBinaryFile2.IsEncrypted = false;
			archiveBinaryFile2.IsCompressed = false;
			archiveBinaryFile2.UncompressedSize = bytes.LongLength;
			archiveBinaryFile2.Import(new MemoryStream(bytes));
		}
	}

	private static bool IsRsc7(byte[] d)
	{
		return RpfEntrySanity.IsRsc7(d);
	}

	private static bool IsRpf7(byte[] d)
	{
		return RpfEntrySanity.IsRpf7(d);
	}

	private static string Norm(string p)
	{
		return SafePath.NormalizeRelative(p);
	}

	private static ImprovementApplyResult Fail(ImprovementApplyResult r, string msg)
	{
		r.Success = false;
		r.Message = msg;
		return r;
	}
}
