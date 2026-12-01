using System;
using System.Collections.Generic;
using System.IO;

namespace MiamiGraphics.Core.Services.OptLayers;

public static class OptLayerManifest
{
	public static IReadOnlyList<string> Validate(OptLayerBuild b)
	{
		List<string> list = new List<string>();
		OptLayerDef def = b.Def;
		if (OptLayerCatalog.Find(def.Id) != def)
		{
			list.Add("unknown layer " + def.Id);
		}
		switch (def.Kind)
		{
		case OptLayerKind.Container:
		{
			if (b.Entry != null)
			{
				list.Add("container layer carries an entry");
			}
			if (b.ContainerPath == null || !File.Exists(b.ContainerPath) || new FileInfo(b.ContainerPath).Length == 0L)
			{
				list.Add("empty container");
			}
			if (b.Files.Count == 0)
			{
				list.Add("no files");
			}
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var (text2, num2) in b.Files)
			{
				if (!hashSet.Add(text2))
				{
					list.Add("duplicate " + text2);
				}
				if (text2 != Path.GetFileName(text2) || text2.Contains('/') || text2.Contains('\\'))
				{
					list.Add("path in name " + text2);
				}
				if (def.AllowedNames == null || !def.AllowedNames.IsMatch(text2))
				{
					list.Add("name not allowed " + text2);
				}
				if (num2 <= 0 || num2 > def.MaxFileBytes)
				{
					list.Add($"size {text2} {num2}");
				}
			}
			break;
		}
		case OptLayerKind.Entry:
		{
			if (b.ContainerPath != null || b.Files.Count > 0)
			{
				list.Add("entry layer carries a container");
			}
			if (string.IsNullOrEmpty(def.EntryPath))
			{
				list.Add("no entry path");
			}
			byte[] entry = b.Entry;
			if (entry == null || entry.Length <= 0)
			{
				list.Add("empty entry");
				break;
			}
			if (b.Entry.Length > def.MaxFileBytes)
			{
				list.Add($"entry size {b.Entry.Length}");
			}
			if (def.EntryPath.EndsWith(".ymt", StringComparison.OrdinalIgnoreCase) && PsoFieldPatcher.IsPso(b.Entry) && !PsoFieldPatcher.ChecksumValid(b.Entry))
			{
				list.Add("pso checksum");
			}
			byte[] live = b.Live;
			if (live != null && def.EntryPath.EndsWith(".ymt", StringComparison.OrdinalIgnoreCase) && live.Length != b.Entry.Length)
			{
				list.Add("pso length changed");
			}
			break;
		}
		}
		return list;
	}
}
