using System;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Injector;

public class ReduxPatchInfo
{
	public string FolderPath { get; set; } = "";

	public string FolderName { get; set; } = "";

	public string ReduxName { get; set; } = "";

	public DateTime ParsedAt { get; set; }

	public string ManifestPath { get; set; } = "";

	public string ComponentMapPath { get; set; } = "";

	public ResolvedComponentMap? ComponentMap { get; set; }
}
