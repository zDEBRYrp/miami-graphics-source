using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class PatchWorkspaceFile
{
	public string TargetPath { get; set; } = "";

	public string PhysicalPath { get; set; } = "";

	public ActionType ActionType { get; set; }

	public string? ParentRpfPhysicalPath { get; set; }

	public string? InternalPathInRpf { get; set; }
}
