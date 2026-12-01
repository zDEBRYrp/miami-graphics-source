using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.ReduxShots;

public sealed class ComponentFiles
{
	private readonly string _workDir;

	private readonly string _compDir;

	private readonly string _scratch;

	private readonly List<(string Target, string? Source)> _actions;

	private readonly string? _nestedRpf;

	private readonly string? _nestedDir;

	public string Main { get; }

	private ComponentFiles(string workDir, string compDir, string scratch, string main)
	{
		string text = main;
		_workDir = workDir;
		_compDir = compDir;
		_scratch = scratch;
		Main = text;
		_actions = ReadActions(workDir);
		string text2 = Path.GetRelativePath(compDir, main).Replace('\\', '/');
		int num = text2.LastIndexOf(".rpf/", StringComparison.OrdinalIgnoreCase);
		if (num >= 0)
		{
			string rpfRel = text2.Substring(0, num + 4);
			text = text2;
			int num2 = num + 5;
			string text3 = text.Substring(num2, text.Length - num2);
			_nestedDir = (text3.Contains('/') ? text3.Substring(0, text3.LastIndexOf('/') + 1) : "");
			_nestedRpf = Patch((string t) => t.Equals(rpfRel, StringComparison.OrdinalIgnoreCase));
		}
	}

	public static ComponentFiles? Open(string workDir, string component, string mainName, string scratch)
	{
		string text = Path.Combine(workDir, "components", component);
		if (!Directory.Exists(text))
		{
			return null;
		}
		string text2 = (from f in Directory.EnumerateFiles(text, mainName, SearchOption.AllDirectories)
			orderby f.Length
			select f).FirstOrDefault();
		if (text2 == null)
		{
			return null;
		}
		Directory.CreateDirectory(scratch);
		return new ComponentFiles(workDir, text, scratch, text2);
	}

	public string? Find(string name, string? canonical = null)
	{
		return Directory.EnumerateFiles(_compDir, name, SearchOption.AllDirectories).FirstOrDefault() ?? FromNested(name) ?? ((canonical == null) ? null : Patch((string t) => t.Equals(canonical, StringComparison.OrdinalIgnoreCase))) ?? Patch((string t) => t.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase));
	}

	private string? Patch(Func<string, bool> target)
	{
		(string, string) tuple = _actions.FirstOrDefault(((string Target, string Source) x) => target(x.Target));
		if (tuple.Item2 == null)
		{
			return null;
		}
		string text = Path.Combine(_workDir, tuple.Item2.Replace('/', Path.DirectorySeparatorChar));
		if (!File.Exists(text))
		{
			return null;
		}
		return text;
	}

	private string? FromNested(string name)
	{
		if (_nestedRpf == null)
		{
			return null;
		}
		byte[] bytesFromArchiveExactPath = PatchCustomizationSupport.GetBytesFromArchiveExactPath(_nestedRpf, _nestedDir + name);
		if (bytesFromArchiveExactPath == null || bytesFromArchiveExactPath.Length == 0)
		{
			return null;
		}
		string text = Path.Combine(_scratch, "nested_" + name);
		File.WriteAllBytes(text, bytesFromArchiveExactPath);
		return text;
	}

	private static List<(string Target, string? Source)> ReadActions(string workDir)
	{
		List<(string, string)> list = new List<(string, string)>();
		string path = Path.Combine(workDir, "manifest.json");
		if (!File.Exists(path))
		{
			return list;
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(path));
		if (!jsonDocument.RootElement.TryGetProperty("Actions", out var value))
		{
			return list;
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			string text = (item.TryGetProperty("Type", out var value2) ? value2.GetString() : null);
			if ((text == "Replace" || text == "Import") ? true : false)
			{
				string text2 = (item.TryGetProperty("TargetPath", out var value3) ? value3.GetString() : null);
				string text3 = (item.TryGetProperty("SourcePath", out var value4) ? value4.GetString() : null);
				if (text2 != null)
				{
					list.Add((text2.Replace('\\', '/'), text3?.Replace('\\', '/')));
				}
			}
		}
		return list;
	}
}
