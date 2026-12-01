using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public class SelectedGunRecord
{
	public string GunpackDir { get; set; } = "";

	public string GunpackName { get; set; } = "";

	public string BaseName { get; set; } = "";

	public string WeaponPrefix { get; set; } = "";

	public string DisplayName { get; set; } = "";

	public List<string> Files { get; set; } = new List<string>();

	public DateTime AddedAt { get; set; }
}
