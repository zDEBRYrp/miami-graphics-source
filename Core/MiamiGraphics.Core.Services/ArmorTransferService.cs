using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public sealed class ArmorTransferService
{
	private static readonly JsonSerializerOptions JsonOpts = CreateJsonOptions();

	public ArmorTransferResult Transfer(ArmorTransferRequest request)
	{
		ResolvedComponentMap resolvedComponentMap = LoadComponentMap(request.RecipientPatchRoot);
		ResolvedComponentMap resolvedComponentMap2 = LoadComponentMap(request.DonorPatchRoot);
		if (resolvedComponentMap2 == null || !resolvedComponentMap2.Components.TryGetValue("armor", out ComponentInfo value) || value == null || !value.IsFound || value.InternalPaths.Count == 0)
		{
			return Fail(Loc.T("error.donorNoArmorRegistered"));
		}
		ComponentInfo value2 = null;
		resolvedComponentMap?.Components.TryGetValue("armor", out value2);
		bool flag = value2 != null && value2.IsFound && value2.InternalPaths.Count > 0;
		string text = Path.Combine(request.RecipientPatchRoot, "patch_files");
		string text2 = Path.Combine(request.DonorPatchRoot, "components", "armor");
		string text3 = Path.Combine(request.DonorPatchRoot, "patch_files");
		string text4 = (Directory.Exists(text2) ? text2 : text3);
		Console.WriteLine($"[ArmorTransfer] A has armor: {flag}");
		if (flag)
		{
			Console.WriteLine("[ArmorTransfer] A: " + string.Join(", ", value2.InternalPaths));
		}
		Console.WriteLine("[ArmorTransfer] B: " + string.Join(", ", value.InternalPaths));
		Console.WriteLine("[ArmorTransfer] B-root: " + text4);
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (string internalPath in value.InternalPaths)
		{
			if (!SafePath.TryResolveInside(text4, internalPath, out string fullPath, out string error))
			{
				Console.WriteLine($"[ArmorTransfer] WARN: путь донора '{internalPath}' отклонён ({error}) - пропуск.");
			}
			else
			{
				if (!File.Exists(fullPath))
				{
					return Fail(Loc.T("error.donorArmorFileMissing", ("path", fullPath)));
				}
				dictionary[internalPath] = fullPath;
			}
		}
		string text5 = (flag ? GetDirectory(value2.InternalPaths[0]) : "x64/levels/gta5/_citye");
		List<(string, string, string)> list = new List<(string, string, string)>();
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (string internalPath2 in value.InternalPaths)
		{
			if (dictionary.ContainsKey(internalPath2))
			{
				string fileName = Path.GetFileName(internalPath2);
				string text6 = (string.IsNullOrEmpty(text5) ? fileName : (text5 + "/" + fileName));
				if (!SafePath.TryResolveInside(text, text6, out string fullPath2, out string error2))
				{
					Console.WriteLine($"[ArmorTransfer] WARN: путь '{text6}' в патче получателя отклонён ({error2}) - пропуск.");
				}
				else
				{
					list.Add((internalPath2, text6, fileName));
					dictionary2[internalPath2] = fullPath2;
				}
			}
		}
		if (list.Count == 0)
		{
			return Fail(Loc.T("error.armorPathsRejected"));
		}
		Console.WriteLine("[ArmorTransfer] basePrefix = '" + text5 + "'");
		foreach (var item2 in list)
		{
			Console.WriteLine("[ArmorTransfer]   B:" + item2.Item1 + " → A:" + item2.Item2);
		}
		HashSet<string> hashSet = (flag ? new HashSet<string>(value2.InternalPaths.Select(NormalizePath), StringComparer.OrdinalIgnoreCase) : new HashSet<string>(StringComparer.OrdinalIgnoreCase));
		foreach (var item3 in list)
		{
			string item = NormalizePath(item3.Item2);
			if (!hashSet.Contains(item) && File.Exists(dictionary2[item3.Item1]))
			{
				return Fail(Loc.T("error.transferCollision", ("path", item3.Item2)));
			}
		}
		DiffManifest recipientManifest = request.RecipientManifest;
		if (flag)
		{
			foreach (string aPath in value2.InternalPaths)
			{
				if (!SafePath.TryResolveInside(text, aPath, out string fullPath3, out string error3))
				{
					Console.WriteLine($"[ArmorTransfer] WARN: старый путь '{aPath}' отклонён ({error3}) - файл не удаляем.");
				}
				else if (File.Exists(fullPath3))
				{
					File.Delete(fullPath3);
					Console.WriteLine("[ArmorTransfer] Удалён старый файл: " + aPath);
				}
				int num = recipientManifest.Actions.RemoveAll((PatchAction a) => NormalizePath(a.TargetPath) == NormalizePath(aPath));
				if (num > 0)
				{
					Console.WriteLine($"[ArmorTransfer] Из manifest удалено действий: {num} (для {aPath})");
				}
			}
		}
		List<string> list2 = new List<string>();
		foreach (var item4 in list)
		{
			string sourceFileName = dictionary[item4.Item1];
			string text7 = dictionary2[item4.Item1];
			Directory.CreateDirectory(Path.GetDirectoryName(text7));
			File.Copy(sourceFileName, text7, overwrite: true);
			byte[] array = File.ReadAllBytes(text7);
			recipientManifest.Actions.Add(new PatchAction
			{
				Type = ActionType.Import,
				TargetPath = item4.Item2,
				SourcePath = "patch_files/" + item4.Item2,
				Size = array.LongLength,
				Sha256 = ComputeSha256(array),
				IsWholeReplaceNestedRpf = item4.Item2.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)
			});
			list2.Add(item4.Item2);
			Console.WriteLine($"[ArmorTransfer] Скопирован: {item4.Item1} → {item4.Item2} ({array.Length} байт)");
		}
		UpdateContentXml(text, flag ? value2.InternalPaths : new List<string>(), list, recipientManifest);
		if (resolvedComponentMap == null)
		{
			resolvedComponentMap = new ResolvedComponentMap();
		}
		resolvedComponentMap.Components["armor"] = new ComponentInfo
		{
			IsFound = true,
			SourceRpf = list[0].Item2,
			InternalPaths = list.Select(((string DonorInternalPath, string NewInternalPath, string NewFileName) np) => np.NewInternalPath).ToList(),
			Flags = new List<string> { "transferable", "clearable" }
		};
		SaveComponentMap(request.RecipientPatchRoot, resolvedComponentMap);
		Console.WriteLine("[ArmorTransfer] component_map.json обновлён: armor.InternalPaths = [" + string.Join(", ", resolvedComponentMap.Components["armor"].InternalPaths) + "]");
		PatchCustomizationSupport.RecalculateTotalPatchSize(recipientManifest);
		return new ArmorTransferResult
		{
			Success = true,
			Message = (flag ? Loc.T("misc.armorRpfReplaced", ("count", list2.Count), ("before", value2.InternalPaths.Count)) : Loc.T("misc.armorRpfAdded", ("count", list2.Count))),
			TransferredFiles = list2
		};
	}

	public static XDocument LoadXmlTolerant(string path)
	{
		byte[] array = File.ReadAllBytes(path);
		Encoding encoding;
		if (array.Length >= 2 && array[0] == byte.MaxValue && array[1] == 254)
		{
			encoding = Encoding.Unicode;
		}
		else if (array.Length >= 2 && array[0] == 254 && array[1] == byte.MaxValue)
		{
			encoding = Encoding.BigEndianUnicode;
		}
		else if (array.Length >= 3 && array[0] == 239 && array[1] == 187 && array[2] == 191)
		{
			encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
		}
		else
		{
			int num = 0;
			int num2 = Math.Min(array.Length, 512);
			for (int i = 0; i < num2; i++)
			{
				if (array[i] == 0)
				{
					num++;
				}
			}
			encoding = ((num > num2 / 4) ? Encoding.Unicode : new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}
		string text = encoding.GetString(array);
		if (text.Length > 0 && text[0] == '\ufeff')
		{
			text = text.Substring(1);
		}
		return XDocument.Parse(text);
	}

	private static void UpdateContentXml(string aPatchFiles, List<string> oldArmorInternalPaths, List<(string DonorInternalPath, string NewInternalPath, string NewFileName)> newPaths, DiffManifest manifest)
	{
		string text = Path.Combine(aPatchFiles, "content.xml");
		if (!File.Exists(text))
		{
			Console.WriteLine("[ArmorTransfer] WARN: content.xml не найден в " + aPatchFiles + " - пропуск правки XML.");
			return;
		}
		XDocument xDocument = LoadXmlTolerant(text);
		HashSet<string> oldFilenames = new HashSet<string>(oldArmorInternalPaths.Select(NormalizePath), StringComparer.OrdinalIgnoreCase);
		XElement xElement = xDocument.Root?.Element("dataFiles");
		XElement xElement2 = null;
		int num = 0;
		if (xElement != null)
		{
			if (oldFilenames.Count > 0)
			{
				List<XElement> list = xElement.Elements("Item").Where((XElement item) =>
				{
					string fn = item.Element("filename")?.Value?.Trim() ?? "";
					return oldFilenames.Contains(ContentXmlRef(fn));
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
			}
			if (xElement2 == null)
			{
				XElement xElement3 = xElement.Elements("Item").FirstOrDefault((XElement item) => (item.Element("fileType")?.Value?.Trim() ?? "").Equals("RPF_FILE", StringComparison.OrdinalIgnoreCase));
				if (xElement3 != null)
				{
					xElement2 = new XElement(xElement3);
				}
			}
			Console.WriteLine($"[ArmorTransfer] content.xml <dataFiles>: удалено {num} старых armor-Item");
		}
		int num2 = 0;
		if (oldFilenames.Count > 0)
		{
			foreach (XElement item2 in xDocument.Descendants("filesToEnable"))
			{
				foreach (XElement item3 in (from item in item2.Elements("Item")
					where oldFilenames.Contains(ContentXmlRef(item.Value?.Trim() ?? ""))
					select item).ToList())
				{
					item3.Remove();
					num2++;
				}
			}
		}
		Console.WriteLine($"[ArmorTransfer] content.xml <filesToEnable>: удалено {num2} старых armor-Item");
		if (xElement2 == null)
		{
			xElement2 = new XElement("Item", new XElement("filename", "PLACEHOLDER"), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true")));
			Console.WriteLine("[ArmorTransfer] content.xml <dataFiles>: шаблон не найден, используем дефолтный RPF_FILE-шаблон.");
		}
		if (xElement == null)
		{
			xElement = new XElement("dataFiles");
			xDocument.Root.Add(xElement);
		}
		foreach (var newPath in newPaths)
		{
			XElement xElement4 = new XElement(xElement2);
			string text2 = "update:/" + NormalizePath(newPath.NewInternalPath);
			XElement xElement5 = xElement4.Element("filename");
			if (xElement5 != null)
			{
				xElement5.Value = text2;
			}
			else
			{
				xElement4.AddFirst(new XElement("filename", text2));
			}
			xElement.Add(xElement4);
		}
		Console.WriteLine($"[ArmorTransfer] content.xml <dataFiles>: добавлено {newPaths.Count} новых Item");
		XElement xElement6 = xDocument.Descendants("contentChangeSets").Elements("Item").FirstOrDefault((XElement cs) => (cs.Element("changeSetName")?.Value?.Trim() ?? "").Equals("CCS_TITLE_UPDATE_STREAMING", StringComparison.OrdinalIgnoreCase));
		if (xElement6 != null)
		{
			XElement xElement7 = xElement6.Element("filesToEnable");
			if (xElement7 == null)
			{
				xElement7 = new XElement("filesToEnable");
				xElement6.Add(xElement7);
			}
			foreach (var newPath2 in newPaths)
			{
				xElement7.Add(new XElement("Item", "update:/" + NormalizePath(newPath2.NewInternalPath)));
			}
			Console.WriteLine($"[ArmorTransfer] content.xml STREAMING/filesToEnable: добавлено {newPaths.Count} новых Item");
		}
		else
		{
			Console.WriteLine("[ArmorTransfer] WARN: не найден CCS_TITLE_UPDATE_STREAMING - новые файлы не добавлены в filesToEnable.");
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
		Console.WriteLine($"[ArmorTransfer] content.xml сохранён ({array.Length} байт, sha256={text3.Substring(0, 12)}…)");
	}

	private static ArmorTransferResult Fail(string message)
	{
		return new ArmorTransferResult
		{
			Success = false,
			Message = message
		};
	}

	private static string NormalizePath(string p)
	{
		return (p ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
	}

	internal static string ContentXmlRef(string fn)
	{
		string text = (fn ?? "").Trim().Replace('\\', '/');
		if (!text.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
		{
			return text.ToLowerInvariant();
		}
		return NormalizePath(text.Substring("update:/".Length).Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase));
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
			Console.WriteLine("[ArmorTransfer] Ошибка чтения component_map.json (" + reduxRoot + "): " + ex.Message);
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
