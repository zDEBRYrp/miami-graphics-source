using System;

namespace MiamiGraphics.Shell.Admin;

public sealed class VariantUploadContext
{
	public string PackId { get; set; } = string.Empty;

	public Guid VariantId { get; set; }

	public string Name { get; set; } = "Default";

	public string? CoverImagePath { get; set; }

	public string ServiceRoleKey { get; set; } = string.Empty;
}
