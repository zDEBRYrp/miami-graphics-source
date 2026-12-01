using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public class GunpackInfo
{
	public string Name { get; set; } = "";

	public DateTime ParsedAt { get; set; }

	public string SourceDlcRpfPath { get; set; } = "";

	public string WeaponsRpfName { get; set; } = "weapons.rpf";

	public long WeaponsRpfSize { get; set; }

	public int TotalFiles { get; set; }

	public int AttachmentFilesSkipped { get; set; }

	public List<string> UnrecognizedFiles { get; set; } = new List<string>();

	public List<GunCategory> Categories { get; set; } = new List<GunCategory>();
}
