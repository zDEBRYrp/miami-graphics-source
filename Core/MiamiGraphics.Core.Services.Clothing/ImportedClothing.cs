using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Clothing;

public sealed class ImportedClothing
{
	public string Folder { get; set; } = "";

	public string Ydd { get; set; } = "";

	public byte[]? YddBytes { get; set; }

	public string Kind { get; set; } = "";

	public int Index { get; set; }

	public SortedDictionary<string, (string File, byte[] Bytes)> Textures { get; } = new SortedDictionary<string, (string, byte[])>(StringComparer.Ordinal);

	public string Gender
	{
		get
		{
			if (!Folder.StartsWith("mp_f_", StringComparison.OrdinalIgnoreCase))
			{
				if (!Folder.StartsWith("mp_m_", StringComparison.OrdinalIgnoreCase))
				{
					return "";
				}
				return "male";
			}
			return "female";
		}
	}

	public string Key => $"{Folder}/{Kind}_{Index:000}";
}
