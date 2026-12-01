using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Parser;

public static class MinimapFontLinker
{
	private const string MinimapComponentKey = "minimap";

	private const string FontContainerRpf = "scaleform_platform_pc.rpf";

	private const string FontFilePrefix = "font_lib_";

	private const string FontFileExtension = ".gfx";

	public static List<string> AttachCustomFonts(ResolvedComponentMap componentMap, IEnumerable<PatchAction> actions)
	{
		List<string> list = new List<string>();
		if (componentMap?.Components == null || !componentMap.Components.TryGetValue("minimap", out ComponentInfo value) || value == null || !value.IsFound)
		{
			return list;
		}
		if (actions == null)
		{
			return list;
		}
		foreach (PatchAction action in actions)
		{
			if (action != null && (action.Type == ActionType.Replace || action.Type == ActionType.Import))
			{
				string text = action.TargetPath?.Replace('\\', '/');
				if (!string.IsNullOrWhiteSpace(text) && IsCustomFontPath(text))
				{
					list.Add(text);
				}
			}
		}
		if (list.Count == 0)
		{
			return list;
		}
		ComponentInfo componentInfo = value;
		if (componentInfo.InternalPaths == null)
		{
			List<string> list2 = (componentInfo.InternalPaths = new List<string>());
		}
		value.InternalPaths.AddRange(list);
		value.InternalPaths = value.InternalPaths.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase).ToList();
		return list.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static bool IsCustomFontPath(string normalizedTargetPath)
	{
		if (string.IsNullOrWhiteSpace(normalizedTargetPath))
		{
			return false;
		}
		if (normalizedTargetPath.IndexOf("scaleform_platform_pc.rpf", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return false;
		}
		string text = normalizedTargetPath.Substring(normalizedTargetPath.LastIndexOf('/') + 1);
		if (text.StartsWith("font_lib_", StringComparison.OrdinalIgnoreCase))
		{
			return text.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}
}
