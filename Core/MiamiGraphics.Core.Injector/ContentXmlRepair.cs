using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MiamiGraphics.Core.Services;

namespace MiamiGraphics.Core.Injector;

public static class ContentXmlRepair
{
	private const string ContentXmlTarget = "content.xml";

	public static ContentXmlRepairResult Run(string updateRpfPath)
	{
		try
		{
			DeclarationCheck declarationCheck = UpdateRpfDeclarationCheck.Run(updateRpfPath);
			if (declarationCheck.Error.Length > 0)
			{
				return new ContentXmlRepairResult(Changed: false, Array.Empty<string>(), Array.Empty<string>(), declarationCheck.Error);
			}
			if (declarationCheck.Missing.Count == 0)
			{
				return new ContentXmlRepairResult(Changed: false, Array.Empty<string>(), Array.Empty<string>(), "");
			}
			string text = UpdateRpfDeclarationCheck.ReadContentXml(updateRpfPath);
			if (text == null)
			{
				return new ContentXmlRepairResult(Changed: false, Array.Empty<string>(), declarationCheck.Missing, "content.xml не прочитан");
			}
			string s = RemoveDeclarations(text, declarationCheck.Missing, out List<string> removed);
			if (removed.Count == 0)
			{
				return new ContentXmlRepairResult(Changed: false, Array.Empty<string>(), declarationCheck.Missing, "строки объявлений не найдены - файл размечен иначе");
			}
			PatchCustomizationSupport.ReplaceFilesInLiveArchive(updateRpfPath, new KeyValuePair<string, byte[]>[1]
			{
				new KeyValuePair<string, byte[]>("content.xml", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(s))
			}, out int appliedCount, out List<string> _);
			if (appliedCount == 0)
			{
				return new ContentXmlRepairResult(Changed: false, Array.Empty<string>(), declarationCheck.Missing, "content.xml не переписался");
			}
			List<string> left = UpdateRpfDeclarationCheck.Run(updateRpfPath).Missing.ToList();
			return new ContentXmlRepairResult(Changed: true, removed, left, "");
		}
		catch (Exception ex)
		{
			return new ContentXmlRepairResult(Changed: false, Array.Empty<string>(), Array.Empty<string>(), ex.GetType().Name + ": " + ex.Message);
		}
	}

	internal static string RemoveDeclarations(string xml, IReadOnlyList<string> paths, out List<string> removed)
	{
		removed = new List<string>();
		string text = xml;
		foreach (string path in paths)
		{
			bool flag = false;
			foreach (string item in Needles(path))
			{
				flag |= RemoveNeedle(ref text, item);
			}
			if (flag)
			{
				removed.Add(path);
			}
		}
		return text;
	}

	private static IEnumerable<string> Needles(string path)
	{
		yield return "update:/" + path;
		if (path.StartsWith("x64/", StringComparison.OrdinalIgnoreCase))
		{
			yield return "update:/%PLATFORM%/" + path.Substring(4);
		}
	}

	private static bool RemoveNeedle(ref string text, string needle)
	{
		bool result = false;
		while (true)
		{
			int num = text.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
			if (num < 0)
			{
				break;
			}
			int num2 = text.LastIndexOf("<Item>", num, StringComparison.OrdinalIgnoreCase);
			int num3 = text.IndexOf("</Item>", num, StringComparison.OrdinalIgnoreCase);
			if (num2 < 0 || num3 < 0 || text.Substring(num2 + 6, num - num2 - 6).Contains('<'))
			{
				break;
			}
			text = CutTag(text, num2, num3 + "</Item>".Length);
			result = true;
		}
		while (true)
		{
			int num4 = text.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
			if (num4 < 0)
			{
				break;
			}
			int num5 = text.LastIndexOf("<Item>", num4, StringComparison.OrdinalIgnoreCase);
			int num6 = text.IndexOf("</Item>", num4, StringComparison.OrdinalIgnoreCase);
			if (num5 < 0 || num6 < 0 || text.Substring(num5 + 6, num6 - num5 - 6).Contains("<Item>", StringComparison.OrdinalIgnoreCase))
			{
				break;
			}
			text = CutTag(text, num5, num6 + "</Item>".Length);
			result = true;
		}
		return result;
	}

	internal static string CutTag(string text, int from, int to)
	{
		string text2 = text.Remove(from, to - from);
		if (text2.Length == 0)
		{
			return text2;
		}
		int num = text2.LastIndexOf('\n', Math.Max(0, Math.Min(from - 1, text2.Length - 1)));
		num = ((num >= 0) ? (num + 1) : 0);
		int num2 = text2.IndexOf('\n', num);
		if (num2 < 0)
		{
			num2 = text2.Length;
		}
		if (text2.Substring(num, num2 - num).Trim().Length == 0)
		{
			int num3 = ((num2 < text2.Length) ? (num2 + 1) : text2.Length);
			text2 = text2.Remove(num, num3 - num);
		}
		return text2;
	}
}
