using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public class HntgraphCustomization
{
	public List<SelectedGunRecord> SelectedGuns { get; set; } = new List<SelectedGunRecord>();

	public DateTime? LastBuiltAt { get; set; }

	public long LastBuiltSize { get; set; }

	public string? LastBuiltSha256 { get; set; }
}
