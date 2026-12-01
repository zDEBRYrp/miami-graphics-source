using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public sealed class ArenaTransferService
{
	private sealed record ActionSnapshot(string TargetPath, ActionType Type, long Size, string? Sha256);

	private static readonly JsonSerializerOptions JsonOpts = CreateJsonOptions();

	private static readonly string AuditLogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "arena-transfer.log");

	public ArenaTransferResult Transfer(ArenaTransferRequest request)
	{
		Audit($"=== TRANSFER START: recipient={request.RecipientPatchRoot} donor={request.DonorPatchRoot} ===");
		Dictionary<string, ActionSnapshot> dictionary = SnapshotManifest(request.RecipientManifest);
		Audit($"pre-snapshot: {dictionary.Count} manifest entries");
		ResolvedComponentMap resolvedComponentMap = LoadComponentMap(request.RecipientPatchRoot);
		ResolvedComponentMap resolvedComponentMap2 = LoadComponentMap(request.DonorPatchRoot);
		if (resolvedComponentMap2 == null || !resolvedComponentMap2.Components.TryGetValue("arena", out ComponentInfo value) || value == null || !value.IsFound || value.InternalPaths.Count == 0)
		{
			return Refuse(Loc.T("error.donorNoArenaRegistered"));
		}
		ComponentInfo value2 = null;
		resolvedComponentMap?.Components.TryGetValue("arena", out value2);
		bool flag = value2 != null && value2.IsFound && value2.InternalPaths.Count > 0;
		List<string> list = (flag ? value2.InternalPaths.ToList() : new List<string>());
		Audit(flag ? ("recipient arena paths: " + string.Join(", ", list)) : "recipient arena paths: нет - добавляю арену донора в miami_redux_arena/");
		Audit("donor arena paths:     " + string.Join(", ", value.InternalPaths));
		string text = Path.Combine(request.RecipientPatchRoot, "patch_files");
		if (!flag && !File.Exists(Path.Combine(text, "content.xml")))
		{
			return Refuse(Loc.T("error.arena.noContentXml"));
		}
		string text2 = Path.Combine(request.DonorPatchRoot, "components", "arena");
		string text3 = Path.Combine(request.DonorPatchRoot, "patch_files");
		string text4 = (Directory.Exists(text2) ? text2 : text3);
		Console.WriteLine("[ArenaTransfer] A: " + string.Join(", ", list));
		Console.WriteLine("[ArenaTransfer] B: " + string.Join(", ", value.InternalPaths));
		Console.WriteLine("[ArenaTransfer] B-root: " + text4);
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (string internalPath in value.InternalPaths)
		{
			if (!SafePath.TryResolveInside(text4, internalPath, out string fullPath, out string error))
			{
				Console.WriteLine($"[ArenaTransfer] WARN: путь донора '{internalPath}' отклонён ({error}) - пропуск.");
			}
			else
			{
				if (!File.Exists(fullPath))
				{
					return Refuse(Loc.T("error.donorArenaFileMissing", ("path", fullPath)));
				}
				dictionary2[internalPath] = fullPath;
			}
		}
		string text5 = (flag ? GetDirectory(list[0]) : "miami_redux_arena");
		List<(string, string, string)> list2 = new List<(string, string, string)>();
		Dictionary<string, string> dictionary3 = new Dictionary<string, string>(StringComparer.Ordinal);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string internalPath2 in value.InternalPaths)
		{
			if (!dictionary2.ContainsKey(internalPath2))
			{
				continue;
			}
			string text6 = Path.GetFileName(internalPath2);
			if (!flag)
			{
				string text7 = text6.ToLowerInvariant();
				text6 = text7;
				int num = 2;
				while (hashSet.Contains(text6))
				{
					text6 = $"{num}_{text7}";
					num++;
				}
				hashSet.Add(text6);
			}
			string text8 = (string.IsNullOrEmpty(text5) ? text6 : (text5 + "/" + text6));
			if (!SafePath.TryResolveInside(text, text8, out string fullPath2, out string error2))
			{
				Console.WriteLine($"[ArenaTransfer] WARN: путь '{text8}' в патче получателя отклонён ({error2}) - пропуск.");
			}
			else
			{
				list2.Add((internalPath2, text8, text6));
				dictionary3[internalPath2] = fullPath2;
			}
		}
		if (list2.Count == 0)
		{
			return Refuse(Loc.T("error.armorPathsRejected"));
		}
		Console.WriteLine("[ArenaTransfer] basePrefixA = '" + text5 + "'");
		Console.WriteLine($"[ArenaTransfer] Файлов A: {list.Count}, Файлов B: {value.InternalPaths.Count}");
		foreach (var item2 in list2)
		{
			Console.WriteLine("[ArenaTransfer]   B:" + item2.Item1 + " → A:" + item2.Item2);
		}
		HashSet<string> hashSet2 = new HashSet<string>(list.Select(NormalizePath), StringComparer.OrdinalIgnoreCase);
		foreach (var item3 in list2)
		{
			string item = NormalizePath(item3.Item2);
			if (!hashSet2.Contains(item) && File.Exists(dictionary3[item3.Item1]))
			{
				return Refuse(Loc.T("error.transferCollision", ("path", item3.Item2)));
			}
		}
		DiffManifest recipientManifest = request.RecipientManifest;
		foreach (string aPath in list)
		{
			if (!SafePath.TryResolveInside(text, aPath, out string fullPath3, out string error3))
			{
				Console.WriteLine($"[ArenaTransfer] WARN: старый путь '{aPath}' отклонён ({error3}) - файл не удаляем.");
			}
			else if (File.Exists(fullPath3))
			{
				File.Delete(fullPath3);
				Console.WriteLine("[ArenaTransfer] Удалён старый файл: " + aPath);
			}
			int num2 = recipientManifest.Actions.RemoveAll((PatchAction a) => NormalizePath(a.TargetPath) == NormalizePath(aPath));
			if (num2 > 0)
			{
				Console.WriteLine($"[ArenaTransfer] Из manifest удалено действий: {num2} (для {aPath})");
			}
		}
		List<string> list3 = new List<string>();
		foreach (var item4 in list2)
		{
			string sourceFileName = dictionary2[item4.Item1];
			string text9 = dictionary3[item4.Item1];
			Directory.CreateDirectory(Path.GetDirectoryName(text9));
			File.Copy(sourceFileName, text9, overwrite: true);
			byte[] array = File.ReadAllBytes(text9);
			recipientManifest.Actions.Add(new PatchAction
			{
				Type = ActionType.Import,
				TargetPath = item4.Item2,
				SourcePath = "patch_files/" + item4.Item2,
				Size = array.LongLength,
				Sha256 = ComputeSha256(array),
				IsWholeReplaceNestedRpf = item4.Item2.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)
			});
			list3.Add(item4.Item2);
			Console.WriteLine($"[ArenaTransfer] Скопирован: {item4.Item1} → {item4.Item2} ({array.Length} байт)");
		}
		UpdateContentXml(text, list, list2, recipientManifest);
		if (flag)
		{
			value2.InternalPaths = list2.Select(((string DonorInternalPath, string NewInternalPath, string NewFileName) np) => np.NewInternalPath).ToList();
			value2.SourceRpf = value2.InternalPaths.FirstOrDefault() ?? value2.SourceRpf;
		}
		else
		{
			if (resolvedComponentMap == null)
			{
				resolvedComponentMap = new ResolvedComponentMap();
			}
			resolvedComponentMap.Components["arena"] = new ComponentInfo
			{
				IsFound = true,
				SourceRpf = list2[0].Item2,
				InternalPaths = list2.Select(((string DonorInternalPath, string NewInternalPath, string NewFileName) np) => np.NewInternalPath).ToList(),
				Flags = new List<string> { "transferable" }
			};
		}
		SaveComponentMap(request.RecipientPatchRoot, resolvedComponentMap);
		Console.WriteLine("[ArenaTransfer] component_map.json обновлён: arena.InternalPaths = [" + string.Join(", ", resolvedComponentMap.Components["arena"].InternalPaths) + "]");
		PatchCustomizationSupport.RecalculateTotalPatchSize(recipientManifest);
		HashSet<string> expectedRemovals = new HashSet<string>(list.Select(NormalizePath), StringComparer.OrdinalIgnoreCase);
		HashSet<string> expectedAdditions = new HashSet<string>(list2.Select(((string DonorInternalPath, string NewInternalPath, string NewFileName) np) => NormalizePath(np.NewInternalPath)), StringComparer.OrdinalIgnoreCase);
		List<string> list4 = AuditManifestDiff(dictionary, recipientManifest, expectedRemovals, expectedAdditions);
		string text10 = "";
		if (list4.Count > 0)
		{
			Audit($"SANITY ISSUES ({list4.Count}):");
			foreach (string item5 in list4)
			{
				Audit("  ⚠ " + item5);
			}
			text10 = "\n" + Loc.T("warn.arenaTransfer.sanityIssues", ("count", list4.Count)) + "\n  • " + string.Join("\n  • ", list4.Take(5));
			if (list4.Count > 5)
			{
				text10 = text10 + "\n  " + Loc.T("dialog.brokenInstall.moreFiles", ("count", list4.Count - 5));
			}
			text10 = text10 + "\n" + Loc.T("warn.arenaTransfer.fullReport", ("path", AuditLogPath));
		}
		else
		{
			Audit($"sanity: чисто ({dictionary.Count} → {recipientManifest.Actions.Count} entries, тронуты только arena + content.xml)");
		}
		Audit($"=== TRANSFER END: success, transferred={list3.Count}, sanity={((list4.Count == 0) ? "clean" : (list4.Count + " issues"))} ===");
		return new ArenaTransferResult
		{
			Success = true,
			Message = Loc.T("progress.arena.transferred", ("count", list3.Count), ("count2", list.Count), ("count3", list3.Count)) + text10,
			HasWarnings = (list4.Count > 0),
			TransferredFiles = list3
		};
		static void Audit(string line)
		{
			Console.WriteLine("[ArenaTransfer] " + line);
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(AuditLogPath));
				File.AppendAllText(AuditLogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {line}{Environment.NewLine}");
			}
			catch
			{
			}
		}
		static ArenaTransferResult Refuse(string message)
		{
			Audit("=== TRANSFER FAIL: " + message + " ===");
			return Fail(message);
		}
	}

	private static Dictionary<string, ActionSnapshot> SnapshotManifest(DiffManifest manifest)
	{
		Dictionary<string, ActionSnapshot> dictionary = new Dictionary<string, ActionSnapshot>(StringComparer.OrdinalIgnoreCase);
		foreach (PatchAction action in manifest.Actions)
		{
			dictionary[NormalizePath(action.TargetPath)] = new ActionSnapshot(action.TargetPath ?? "", action.Type, action.Size, action.Sha256);
		}
		return dictionary;
	}

	private static List<string> AuditManifestDiff(Dictionary<string, ActionSnapshot> before, DiffManifest afterManifest, HashSet<string> expectedRemovals, HashSet<string> expectedAdditions)
	{
		List<string> list = new List<string>();
		Dictionary<string, ActionSnapshot> dictionary = SnapshotManifest(afterManifest);
		HashSet<string> critical = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "minimap.rpf", "scaleform_minimap.rpf", "weapons.rpf", "miami_weapon.rpf", "miami_guns_selected.rpf", "armor.rpf", "common.rpf", "common.rpf/data" };
		string key;
		ActionSnapshot value;
		foreach (KeyValuePair<string, ActionSnapshot> item in before)
		{
			item.Deconstruct(out key, out value);
			string text = key;
			ActionSnapshot actionSnapshot = value;
			if (!dictionary.ContainsKey(text) && !expectedRemovals.Contains(text))
			{
				string value2 = (IsCritical(actionSnapshot.TargetPath, critical) ? " [CRITICAL]" : "");
				list.Add($"DROPPED{value2}: {actionSnapshot.TargetPath} (Type={actionSnapshot.Type}, Size={actionSnapshot.Size})");
			}
		}
		foreach (KeyValuePair<string, ActionSnapshot> item2 in dictionary)
		{
			item2.Deconstruct(out key, out value);
			string text2 = key;
			ActionSnapshot actionSnapshot2 = value;
			if (!before.ContainsKey(text2) && !expectedAdditions.Contains(text2) && !(NormalizePath(actionSnapshot2.TargetPath) == "content.xml"))
			{
				list.Add($"ADDED unexpectedly: {actionSnapshot2.TargetPath} (Type={actionSnapshot2.Type}, Size={actionSnapshot2.Size})");
			}
		}
		foreach (KeyValuePair<string, ActionSnapshot> item3 in before)
		{
			item3.Deconstruct(out key, out value);
			string text3 = key;
			ActionSnapshot actionSnapshot3 = value;
			if (!dictionary.TryGetValue(text3, out var value3) || NormalizePath(actionSnapshot3.TargetPath) == "content.xml" || expectedRemovals.Contains(text3) || expectedAdditions.Contains(text3))
			{
				continue;
			}
			bool flag = actionSnapshot3.Size != value3.Size;
			bool flag2 = !string.Equals(actionSnapshot3.Sha256 ?? "", value3.Sha256 ?? "", StringComparison.OrdinalIgnoreCase);
			if (flag || flag2)
			{
				string value4 = (IsCritical(actionSnapshot3.TargetPath, critical) ? " [CRITICAL]" : "");
				if (value3.Size == 0L && actionSnapshot3.Size > 0)
				{
					list.Add($"ZEROED{value4}: {actionSnapshot3.TargetPath} (was {actionSnapshot3.Size}b → 0b)");
					continue;
				}
				list.Add($"MUTATED{value4}: {actionSnapshot3.TargetPath} (Size {actionSnapshot3.Size}→{value3.Size}, Sha {Short(actionSnapshot3.Sha256)}→{Short(value3.Sha256)})");
			}
		}
		return list;
		static bool IsCritical(string path, HashSet<string> hashSet)
		{
			if (string.IsNullOrEmpty(path))
			{
				return false;
			}
			string fileName = Path.GetFileName(path.Replace('/', Path.DirectorySeparatorChar));
			if (!hashSet.Contains(fileName))
			{
				return hashSet.Any((string c) => path.IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0);
			}
			return true;
		}
	}

	private static string Short(string? sha)
	{
		if (!string.IsNullOrEmpty(sha))
		{
			return sha.Substring(0, Math.Min(8, sha.Length));
		}
		return "-";
	}

	internal static void UpdateContentXml(string aPatchFiles, List<string> oldArenaInternalPaths, List<(string DonorInternalPath, string NewInternalPath, string NewFileName)> newPaths, DiffManifest manifest)
	{
		string text = Path.Combine(aPatchFiles, "content.xml");
		if (!File.Exists(text))
		{
			Console.WriteLine("[ArenaTransfer] WARN: content.xml не найден в " + aPatchFiles + " - пропуск правки XML.");
			return;
		}
		XDocument xDocument = ArmorTransferService.LoadXmlTolerant(text);
		HashSet<string> oldFilenames = new HashSet<string>(oldArenaInternalPaths.Select(NormalizePath), StringComparer.OrdinalIgnoreCase);
		XElement xElement = xDocument.Root?.Element("dataFiles");
		XElement xElement2 = null;
		int num = 0;
		if (xElement != null)
		{
			List<XElement> list = xElement.Elements("Item").Where((XElement item) =>
			{
				string fn = item.Element("filename")?.Value?.Trim() ?? "";
				return oldFilenames.Contains(ArmorTransferService.ContentXmlRef(fn));
			}).ToList();
			if (list.Count > 0)
			{
				xElement2 = new XElement(list[0]);
			}
			foreach (XElement item in list)
			{
				item.Remove();
				num++;
			}
			Console.WriteLine($"[ArenaTransfer] content.xml <dataFiles>: удалено {num} старых arena-Item");
		}
		int num2 = 0;
		foreach (XElement item2 in xDocument.Descendants("filesToEnable"))
		{
			foreach (XElement item3 in (from item in item2.Elements("Item")
				where oldFilenames.Contains(ArmorTransferService.ContentXmlRef(item.Value?.Trim() ?? ""))
				select item).ToList())
			{
				item3.Remove();
				num2++;
			}
		}
		Console.WriteLine($"[ArenaTransfer] content.xml <filesToEnable>: удалено {num2} старых arena-Item");
		if (xElement2 == null)
		{
			xElement2 = new XElement("Item", new XElement("filename", "PLACEHOLDER"), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true")));
			Console.WriteLine("[ArenaTransfer] content.xml <dataFiles>: шаблон не найден, используем дефолтный RPF_FILE-шаблон.");
		}
		if (xElement == null)
		{
			xElement = new XElement("dataFiles");
			xDocument.Root.Add(xElement);
		}
		foreach (var newPath in newPaths)
		{
			XElement xElement3 = new XElement(xElement2);
			string text2 = "update:/" + NormalizePath(newPath.NewInternalPath);
			XElement xElement4 = xElement3.Element("filename");
			if (xElement4 != null)
			{
				xElement4.Value = text2;
			}
			else
			{
				xElement3.AddFirst(new XElement("filename", text2));
			}
			xElement.Add(xElement3);
		}
		Console.WriteLine($"[ArenaTransfer] content.xml <dataFiles>: добавлено {newPaths.Count} новых Item");
		XElement xElement5 = xDocument.Descendants("contentChangeSets").Elements("Item").FirstOrDefault((XElement cs) => (cs.Element("changeSetName")?.Value?.Trim() ?? "").Equals("CCS_TITLE_UPDATE_STREAMING", StringComparison.OrdinalIgnoreCase));
		if (xElement5 != null)
		{
			XElement xElement6 = xElement5.Element("filesToEnable");
			if (xElement6 == null)
			{
				xElement6 = new XElement("filesToEnable");
				xElement5.Add(xElement6);
			}
			foreach (var newPath2 in newPaths)
			{
				xElement6.Add(new XElement("Item", "update:/" + NormalizePath(newPath2.NewInternalPath)));
			}
			Console.WriteLine($"[ArenaTransfer] content.xml STREAMING/filesToEnable: добавлено {newPaths.Count} новых Item");
		}
		else
		{
			Console.WriteLine("[ArenaTransfer] WARN: не найден CCS_TITLE_UPDATE_STREAMING - новые файлы не добавлены в filesToEnable.");
		}
		XmlWriterSettings settings = new XmlWriterSettings
		{
			Indent = true,
			IndentChars = "    ",
			OmitXmlDeclaration = false
		};
		using (XmlWriter writer = XmlWriter.Create(text, settings))
		{
			xDocument.Save(writer);
		}
		byte[] array = File.ReadAllBytes(text);
		string text3 = ComputeSha256(array);
		PatchAction patchAction = manifest.Actions.FirstOrDefault((PatchAction a) => NormalizePath(a.TargetPath) == "content.xml");
		if (patchAction != null)
		{
			patchAction.Size = array.LongLength;
			patchAction.Sha256 = text3;
		}
		else
		{
			manifest.Actions.Add(new PatchAction
			{
				Type = ActionType.Replace,
				TargetPath = "content.xml",
				SourcePath = "patch_files/content.xml",
				Size = array.LongLength,
				Sha256 = text3,
				IsWholeReplaceNestedRpf = false
			});
		}
		Console.WriteLine($"[ArenaTransfer] content.xml сохранён ({array.Length} байт, sha256={text3.Substring(0, 12)}…)");
	}

	private static ArenaTransferResult Fail(string message)
	{
		return new ArenaTransferResult
		{
			Success = false,
			Message = message
		};
	}

	private static string NormalizePath(string p)
	{
		return (p ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
	}

	private static string GetDirectory(string internalPath)
	{
		string text = NormalizePath(internalPath);
		int num = text.LastIndexOf('/');
		if (num >= 0)
		{
			return text.Substring(0, num);
		}
		return "";
	}

	private static string ComputeSha256(byte[] data)
	{
		using SHA256 sHA = SHA256.Create();
		return BitConverter.ToString(sHA.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
	}

	private static ResolvedComponentMap? LoadComponentMap(string reduxRoot)
	{
		string path = Path.Combine(reduxRoot, "component_map.json");
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			return JsonSerializer.Deserialize<ResolvedComponentMap>(File.ReadAllText(path), JsonOpts);
		}
		catch (Exception ex)
		{
			Console.WriteLine("[ArenaTransfer] Ошибка чтения component_map.json (" + reduxRoot + "): " + ex.Message);
			return null;
		}
	}

	private static void SaveComponentMap(string reduxRoot, ResolvedComponentMap map)
	{
		File.WriteAllText(Path.Combine(reduxRoot, "component_map.json"), JsonSerializer.Serialize(map, JsonOpts));
	}

	private static JsonSerializerOptions CreateJsonOptions()
	{
		return new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true,
			WriteIndented = true,
			Converters = { (JsonConverter)new JsonStringEnumConverter() }
		};
	}
}
